using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // A physical bed control added at runtime: a brake pedal, a bed-height key or the privacy
    // curtain. Only the single-bed training room adds these, so room beds stay display-only.
    public sealed class BedControl : MonoBehaviour
    {
        const float PressTime = .12f;
        public EquipmentAction Action { get; internal set; }
        Vector3 rest, inward;
        bool pressable;
        float pressedAt = -10;

        public static BedControl Find(Transform hit) => hit != null ? hit.GetComponentInParent<BedControl>() : null;

        internal void MakePressable(Vector3 inwardLocal) { rest = transform.localPosition; inward = inwardLocal; pressable = true; }
        public void Press() => pressedAt = Time.unscaledTime;

        void Update()
        {
            if (pressable) transform.localPosition = Time.unscaledTime - pressedAt < PressTime ? rest + inward : rest;
        }
    }

    // Brake pedals at the wheels, two bed-height keys on the handset, a lifting bed frame and a
    // privacy curtain on a ceiling track. Built in both rooms from the bed's own geometry; node
    // names are unchanged and nothing is reparented, so handset lookups keep working.
    public sealed class BedDetail : MonoBehaviour
    {
        public const int ControlLayer = 29;
        const float LiftPerStep = .08f, LiftSpeed = .12f, BrakeTilt = 16f, PedalSpeed = 160f;
        const float TrackHeight = 2.25f, CurtainBottom = .3f, MeshBand = .42f, Gathered = .45f, CurtainSpeed = 4f;
        const float SideClearance = 1.1f, FootClearance = .55f, HeadOverlap = .3f, CornerRadius = .35f, Fullness = 1.5f, PleatSpacing = .02f, PleatWave = 8;
        static readonly string[] Fixed = { "Bed chassis", "Bed lifting column", "Bed caster", "Caster support" };

        readonly List<Object> owned = new List<Object>();
        readonly List<(Transform part, Vector3 rest)> lifted = new List<(Transform, Vector3)>();
        readonly List<(Transform pivot, Quaternion released, Quaternion locked)> pedals = new List<(Transform, Quaternion, Quaternion)>();
        readonly List<Vector3> track = new List<Vector3>();
        readonly List<float> arc = new List<float>();
        Transform column;
        Vector3 columnPosition, columnScale;
        float columnBottom, columnHeight, floor, trackLength, covered = -1, lift;
        bool initialized;
        Cloth fabric, band;
        MeshCollider curtainCollider;
        // The closed curtain seen from outside: see-through, so a learner standing outside it still sees the bed.
        Renderer fabricRenderer;
        Material solidCloth, sheerCloth;
        Vector3 enclosureCentre, enclosureWidth, enclosureFoot;
        float enclosureSide, enclosureHead, enclosureFootEnd;
        bool sheer;

        // Current lift of the bed frame above its lowest position, in the bed's local units.
        public float Lift => lift;
        public Transform Curtain { get; private set; }

        sealed class Cloth
        {
            public Mesh Mesh;
            public float Bottom, Top;
            public readonly List<Vector3> Vertices = new List<Vector3>(), Normals = new List<Vector3>();
        }

        public static BedDetail Create(Transform bed, Transform rail, bool practice)
        {
            var detail = bed.gameObject.AddComponent<BedDetail>();
            detail.Build(bed, rail, practice);
            return detail;
        }

        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        // Mesh bounds in the bed's local space (renderer bounds are empty while a room is inactive).
        static Bounds? LocalBounds(Transform bed, Transform part)
        {
            Bounds? bounds = null;
            foreach (var filter in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = bed.InverseTransformPoint(filter.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                    if (bounds is Bounds b) { b.Encapsulate(corner); bounds = b; } else bounds = new Bounds(corner, Vector3.zero);
                }
            }
            return bounds;
        }

        void Build(Transform bed, Transform rail, bool practice)
        {
            var whole = LocalBounds(bed, bed);
            if (whole == null) return;
            var bounds = whole.Value;
            floor = bounds.min.y;
            var handset = bed.Find("NR_Bed_Controls");
            // The bed's long side is its length; the handset hangs on the footboard.
            int widthAxis = bounds.extents.x <= bounds.extents.z ? 0 : 2, lengthAxis = 2 - widthAxis;
            var width = Axis(widthAxis);
            float footSign = handset != null && handset.localPosition[lengthAxis] < bounds.center[lengthAxis] ? -1 : 1;
            var foot = Axis(lengthAxis) * footSign;

            var template = DetailMaterials.FindTemplate(bed);
            foreach (Transform child in bed)
            {
                if (child == rail) continue;
                if (child.name.StartsWith("Bed lifting column")) column = child;
                bool fixedPart = false;
                foreach (var name in Fixed) fixedPart |= child.name.StartsWith(name);
                if (!fixedPart) lifted.Add((child, child.localPosition));
            }
            if (column != null && LocalBounds(bed, column) is Bounds columnBounds)
            {
                columnPosition = column.localPosition; columnScale = column.localScale;
                columnBottom = columnBounds.min.y; columnHeight = Mathf.Max(.01f, columnBounds.size.y);
            }

            BuildPedals(bed, bounds.center, width, foot, template, practice);
            if (handset != null) BuildHeightKeys(handset, template, practice);
            BuildCurtain(bed, bounds, width, foot, rail, template, practice);
        }

        void BuildPedals(Transform bed, Vector3 centre, Vector3 width, Vector3 foot, Material template, bool practice)
        {
            var red = DetailMaterials.Lit(template, new Color(.78f, .1f, .08f), .45f, owned, "Brake pedal");
            var mesh = ProceduralMesh.RoundedBox(new Vector3(.13f, .022f, .06f), .008f);
            owned.Add(mesh);
            int index = 0;
            foreach (Transform child in bed)
            {
                if (!child.name.StartsWith("Bed caster") || !(LocalBounds(bed, child) is Bounds caster)) continue;
                var outward = width * Mathf.Sign(Vector3.Dot(caster.center - centre, width) + 1e-6f);
                var pivot = new GameObject("Brake pedal " + ++index).transform;
                pivot.SetParent(bed, false);
                pivot.localPosition = new Vector3(caster.center.x, floor + .19f, caster.center.z) + outward * .03f;
                var released = Quaternion.LookRotation(foot, Vector3.up);
                float side = Mathf.Sign(Vector3.Dot(released * Vector3.right, outward));
                var locked = released * Quaternion.AngleAxis(-side * BrakeTilt, Vector3.forward);
                pivot.localRotation = released;
                var pedal = DetailMaterials.Part("Brake pedal", pivot, mesh, red, null);
                pedal.localPosition = Vector3.right * side * .065f;
                pedal.gameObject.layer = ControlLayer;
                // A generous collider, so the low pedal is easy to aim at.
                pedal.gameObject.AddComponent<BoxCollider>().size = new Vector3(.15f, .06f, .09f);
                if (practice) pedal.gameObject.AddComponent<BedControl>().Action = EquipmentAction.ToggleBrake;
                pedals.Add((pivot, released, locked));
            }
        }

        void BuildHeightKeys(Transform handset, Material template, bool practice)
        {
            var raise = handset.Find("NR_Bed_Raise");
            var lower = handset.Find("NR_Bed_Lower");
            if (raise == null || lower == null) return;
            // Handset axes from its own keys: up along the handset, out of its face, and across it.
            var up = (raise.localPosition - lower.localPosition).normalized;
            var face = Vector3.ProjectOnPlane(raise.localPosition, up);
            var normal = face.sqrMagnitude > 1e-8f ? face.normalized : Vector3.back;
            var across = Vector3.Cross(up, normal).normalized;
            var keyColour = DetailMaterials.Lit(template, new Color(.26f, .36f, .42f), .5f, owned, "Bed height key");
            var size = new Vector3(.05f, .026f, .02f);
            var keyMesh = ProceduralMesh.RoundedBox(size, .006f);
            owned.Add(keyMesh);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material symbol = null;
            if (shader != null)
            {
                symbol = new Material(shader) { name = "Bed height symbol" };
                symbol.SetColor("_BaseColor", new Color(.95f, .97f, .97f));
                owned.Add(symbol);
            }
            var row = lower.localPosition - up * .058f;
            foreach (var (action, side) in new[] { (EquipmentAction.RaiseBed, -1f), (EquipmentAction.LowerBed, 1f) })
            {
                var key = DetailMaterials.Part(action == EquipmentAction.RaiseBed ? "Bed height up key" : "Bed height down key", handset, keyMesh, keyColour, null, false);
                key.localPosition = row + across * (side * .03f);
                key.localRotation = Quaternion.LookRotation(normal, up);
                key.gameObject.AddComponent<BoxCollider>().size = size * 1.3f;
                if (symbol != null) BuildSymbol(key, action == EquipmentAction.RaiseBed, size.z * .5f + .0006f, symbol);
                if (!practice) continue;
                var control = key.gameObject.AddComponent<BedControl>();
                control.Action = action;
                control.MakePressable(-normal * .0015f);
            }
        }

        // A triangle with a bar, the usual "bed height" mark: bar below for up, above for down.
        void BuildSymbol(Transform key, bool raise, float depth, Material material)
        {
            const float s = .0085f;
            float d = raise ? 1 : -1;
            var shapes = new[]
            {
                new[] { new Vector2(-1, -.15f * d), new Vector2(1, -.15f * d), new Vector2(0, 1.05f * d) },
                new[] { new Vector2(-1, -.75f * d), new Vector2(1, -.75f * d), new Vector2(1, -.45f * d), new Vector2(-1, -.45f * d) }
            };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var shape in shapes)
            {
                int first = vertices.Count;
                foreach (var p in shape) vertices.Add(new Vector3(p.x * s, p.y * s, depth));
                for (int i = 1; i + 1 < shape.Length; i++)
                    triangles.AddRange(new[] { first, first + i, first + i + 1, first, first + i + 1, first + i });
            }
            var mesh = new Mesh { name = "Bed height symbol" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            DetailMaterials.Part("Key symbol", key, mesh, material, owned, false);
        }

        void BuildCurtain(Transform bed, Bounds bounds, Vector3 width, Vector3 foot, Transform rail, Material template, bool practice)
        {
            // A U-shaped track around the foot and both sides, open towards the headwall. The curtain
            // gathers at the head end of the side opposite the movable rail.
            float halfWidth = Mathf.Abs(Vector3.Dot(bounds.extents, width)), halfLength = Mathf.Abs(Vector3.Dot(bounds.extents, foot));
            // The training room's curtain hangs wider, so the handset and the pedals are not crowded behind it.
            float sideW = halfWidth + SideClearance + (practice ? .3f : 0), footL = halfLength + FootClearance + (practice ? .45f : 0),
                headL = -(halfLength + HeadOverlap), r = CornerRadius;
            float start = rail != null && Vector3.Dot(rail.localPosition - bounds.center, width) > 0 ? -1 : 1;
            var plan = new List<Vector2> { new Vector2(start * sideW, headL) };
            for (int k = 0; k <= 8; k++)
            {
                float a = Mathf.PI * .5f * k / 8;
                plan.Add(new Vector2(start * (sideW - r + Mathf.Cos(a) * r), footL - r + Mathf.Sin(a) * r));
            }
            for (int k = 0; k <= 8; k++)
            {
                float a = Mathf.PI * .5f * k / 8;
                plan.Add(new Vector2(-start * (sideW - r + Mathf.Sin(a) * r), footL - r + Mathf.Cos(a) * r));
            }
            plan.Add(new Vector2(-start * sideW, headL));
            var centre = new Vector3(bounds.center.x, 0, bounds.center.z);
            foreach (var p in plan)
            {
                var point = centre + width * p.x + foot * p.y;
                if (track.Count > 0 && (track[track.Count - 1] - point).sqrMagnitude < 1e-8f) continue;
                arc.Add(track.Count == 0 ? 0 : arc[arc.Count - 1] + Vector3.Distance(track[track.Count - 1], point));
                track.Add(point);
            }
            trackLength = arc[arc.Count - 1];

            Curtain = new GameObject("Privacy curtain").transform;
            Curtain.SetParent(bed, false);
            float top = floor + TrackHeight;
            var metal = DetailMaterials.Lit(template, new Color(.78f, .8f, .82f), .3f, owned, "Curtain track");
            var rail3d = new List<Vector3>();
            foreach (var p in track) rail3d.Add(p + Vector3.up * top);
            var trackPart = DetailMaterials.Part("Curtain track", Curtain, ProceduralMesh.Tube(rail3d, .014f, 10), metal, owned, false);
            // Drop rods up to the ceiling: found by a ray in the room, the training room's own ceiling otherwise.
            int rods = Mathf.Max(2, Mathf.CeilToInt(trackLength / 1.7f) + 1);
            if (!practice) Physics.SyncTransforms();
            for (int i = 0; i < rods; i++)
            {
                var p = TrackPoint(trackLength * i / (rods - 1), out _) + Vector3.up * top;
                float ceiling = floor + 2.72f;
                if (!practice && Physics.Raycast(bed.TransformPoint(p), bed.TransformDirection(Vector3.up), out var hit, 3f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
                    ceiling = bed.InverseTransformPoint(hit.point).y + .02f;
                if (ceiling <= top) continue;
                DetailMaterials.Part("Curtain rod", Curtain, ProceduralMesh.Tube(new[] { p, new Vector3(p.x, ceiling, p.z) }, .007f, 8), metal, owned, false);
            }

            float bandBottom = top - MeshBand;
            var cloth = DetailMaterials.Lit(template, new Color(.74f, .87f, .89f), .9f, owned, "Curtain fabric");
            fabric = NewCloth("Curtain fabric", floor + CurtainBottom, bandBottom, cloth);
            solidCloth = cloth;
            sheerCloth = DetailMaterials.Clear(template, new Color(.74f, .87f, .89f, .28f), .9f, owned, "Curtain fabric (seen through)");
            fabricRenderer = Curtain.Find("Curtain fabric").GetComponent<Renderer>();
            enclosureCentre = centre; enclosureWidth = width; enclosureFoot = foot;
            enclosureSide = sideW; enclosureHead = headL; enclosureFootEnd = footL;
            band = NewCloth("Curtain mesh band", bandBottom, top - .035f,
                DetailMaterials.Clear(template, new Color(.94f, .96f, .96f, .5f), .8f, owned, "Curtain mesh band"));
            if (!practice) return;
            // Clickable in training, but the walking body passes through it like real fabric.
            Physics.IgnoreLayerCollision(ControlLayer, 31, true);
            var fabricObject = Curtain.Find("Curtain fabric").gameObject;
            fabricObject.layer = ControlLayer;
            curtainCollider = fabricObject.AddComponent<MeshCollider>();
            fabricObject.AddComponent<BedControl>().Action = EquipmentAction.ToggleCurtain;
            trackPart.gameObject.layer = ControlLayer;
            trackPart.gameObject.AddComponent<MeshCollider>().sharedMesh = trackPart.GetComponent<MeshFilter>().sharedMesh;
            trackPart.gameObject.AddComponent<BedControl>().Action = EquipmentAction.ToggleCurtain;
        }

        Cloth NewCloth(string name, float bottom, float top, Material material)
        {
            int columns = Mathf.Max(8, Mathf.CeilToInt(trackLength * Fullness / PleatSpacing));
            var cloth = new Cloth { Bottom = bottom, Top = top, Mesh = new Mesh { name = name } };
            cloth.Mesh.MarkDynamic();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int i = 0; i < columns; i++)
            {
                for (int k = 0; k < 4; k++) { cloth.Vertices.Add(Vector3.zero); cloth.Normals.Add(Vector3.up); uvs.Add(new Vector2((float)i / (columns - 1), k & 1)); }
                if (i + 1 == columns) continue;
                int a = 4 * i, b = 4 * (i + 1);
                // Front faces (a, b, b+1, a+1) follow the column normal; the back faces mirror them.
                triangles.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                triangles.AddRange(new[] { a + 2, b + 3, b + 2, a + 2, a + 3, b + 3 });
            }
            cloth.Mesh.SetVertices(cloth.Vertices); cloth.Mesh.SetNormals(cloth.Normals); cloth.Mesh.SetUVs(0, uvs);
            cloth.Mesh.SetTriangles(triangles, 0);
            DetailMaterials.Part(name, Curtain, cloth.Mesh, material, owned, false);
            return cloth;
        }

        Vector3 TrackPoint(float s, out Vector3 tangent)
        {
            s = Mathf.Clamp(s, 0, trackLength);
            int i = 1;
            while (i < arc.Count - 1 && arc[i] < s) i++;
            float span = Mathf.Max(1e-6f, arc[i] - arc[i - 1]);
            tangent = (track[i] - track[i - 1]).normalized;
            return Vector3.Lerp(track[i - 1], track[i], (s - arc[i - 1]) / span);
        }

        // Mark a visible stretch of fabric or track rather than the empty middle of the U.
        internal IEnumerable<Bounds> CurtainHintBounds(bool ceilingTrack)
        {
            var size = ceilingTrack ? new Vector3(.15f, .08f, .15f) : new Vector3(.16f, .32f, .16f);
            for (int i = 0; i <= 6; i++)
            {
                float fraction = .05f + .9f * i / 6f;
                Vector3 point;
                if (ceilingTrack)
                    point = TrackPoint(trackLength * fraction, out _) + Vector3.up * (floor + TrackHeight);
                else
                {
                    int column = Mathf.RoundToInt((fabric.Vertices.Count / 4 - 1) * fraction) * 4;
                    point = (fabric.Vertices[column] + fabric.Vertices[column + 1]) * .5f;
                }
                yield return new Bounds(transform.TransformPoint(point), size);
            }
        }

        // Pleats: the fabric is longer than the track it covers, so it folds in a sine wave that
        // deepens as the curtain gathers.
        void Shape(Cloth cloth, float length)
        {
            int columns = cloth.Vertices.Count / 4;
            float spacing = length / (columns - 1);
            // A sine of depth A and wavelength L is about L(1 + (πA/L)²) long: solve for the fabric's extra length.
            float wave = PleatWave * spacing;
            float depth = Mathf.Min(.05f, wave / Mathf.PI * Mathf.Sqrt(Mathf.Max(0, PleatSpacing / Mathf.Max(1e-6f, spacing) - 1)));
            var points = new Vector3[columns];
            var phase = new float[columns];
            for (int i = 0; i < columns; i++)
            {
                var p = TrackPoint(i * spacing, out var tangent);
                phase[i] = Mathf.Sin(i * 2 * Mathf.PI / PleatWave);
                points[i] = p + Vector3.Cross(tangent, Vector3.up).normalized * (depth * phase[i]);
            }
            for (int i = 0; i < columns; i++)
            {
                var along = points[Mathf.Min(columns - 1, i + 1)] - points[Mathf.Max(0, i - 1)];
                var n = Vector3.Cross(along, Vector3.up).normalized;
                // Room ambient light depends on how far a surface faces up, so a slight tilt that varies
                // with the fold keeps the pleats readable on the side the key light does not reach.
                var tilt = Vector3.up * (.3f + .2f * phase[i]);
                var bottom = points[i] + Vector3.up * cloth.Bottom; var top = points[i] + Vector3.up * cloth.Top;
                cloth.Vertices[4 * i] = bottom; cloth.Vertices[4 * i + 1] = top;
                cloth.Vertices[4 * i + 2] = bottom; cloth.Vertices[4 * i + 3] = top;
                cloth.Normals[4 * i] = cloth.Normals[4 * i + 1] = (n + tilt).normalized;
                cloth.Normals[4 * i + 2] = cloth.Normals[4 * i + 3] = (-n + tilt).normalized;
            }
            cloth.Mesh.SetVertices(cloth.Vertices); cloth.Mesh.SetNormals(cloth.Normals); cloth.Mesh.RecalculateBounds();
        }

        // Moves the frame, pedals and curtain toward the state. Returns true while the bed frame
        // is still travelling, so the rig can play the motor sound.
        public bool Step(EquipmentState state, float dt)
        {
            dt = Mathf.Max(0, dt);
            float target = state.BedHeight * LiftPerStep;
            bool moving = initialized && Mathf.Abs(lift - target) > 1e-5f;
            float next = initialized ? Mathf.MoveTowards(lift, target, LiftSpeed * dt) : target;
            if (!initialized || next != lift)
            {
                lift = next;
                foreach (var (part, rest) in lifted) part.localPosition = rest + Vector3.up * lift;
                if (column != null)
                {
                    // The lifting column extends from its base.
                    float k = (columnHeight + lift) / columnHeight;
                    column.localScale = new Vector3(columnScale.x, columnScale.y * k, columnScale.z);
                    column.localPosition = new Vector3(columnPosition.x, columnBottom + (columnPosition.y - columnBottom) * k, columnPosition.z);
                }
            }
            foreach (var (pivot, released, locked) in pedals)
            {
                var goal = state.BrakeLocked ? locked : released;
                pivot.localRotation = initialized ? Quaternion.RotateTowards(pivot.localRotation, goal, PedalSpeed * dt) : goal;
            }
            if (fabric != null)
            {
                float goal = state.CurtainClosed ? trackLength : Gathered;
                if (covered != goal)
                {
                    covered = initialized ? Mathf.MoveTowards(covered, goal, CurtainSpeed * dt) : goal;
                    Shape(fabric, covered); Shape(band, covered);
                    if (curtainCollider != null) { curtainCollider.sharedMesh = null; curtainCollider.sharedMesh = fabric.Mesh; }
                }
            }
            initialized = true;
            return moving;
        }

        void LateUpdate()
        {
            if (fabricRenderer == null || sheerCloth == null) return;
            var view = Camera.main;
            bool closed = covered > Gathered + .3f;
            bool outside = false;
            if (closed && view != null)
            {
                var local = transform.InverseTransformPoint(view.transform.position) - enclosureCentre;
                float across = Vector3.Dot(local, enclosureWidth), along = Vector3.Dot(local, enclosureFoot);
                outside = Mathf.Abs(across) > enclosureSide - .05f || along > enclosureFootEnd - .05f || along < enclosureHead;
            }
            bool want = closed && outside;
            if (want == sheer) return;
            sheer = want;
            fabricRenderer.sharedMaterial = sheer ? sheerCloth : solidCloth;
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item != null) Destroy(item);
            owned.Clear();
        }
    }
}
