using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // A practice infusion set beside the pump in the training room. The learner drags it
    // into the open pump; the drop asks the session to load or remove the set, and the set
    // then follows the session state (in the pump's line channel or back on its tray).
    public sealed class InfusionSet : MonoBehaviour
    {
        const float SnapDistance = .07f;
        EquipmentRig rig;
        string equipmentId;
        Transform pump;
        Vector3 trayPosition, slotPosition;
        Quaternion trayRotation, slotRotation;
        Renderer[] modelLine, belowCassette;
        BoxCollider grip;
        Plane dragPlane;
        Vector3 grabOffset;
        readonly List<Object> owned = new List<Object>();

        public bool Dragging { get; private set; }
        public Vector3 TrayPosition => trayPosition;
        public Vector3 SlotPosition => slotPosition;
        bool Loaded => rig.Session.Read(equipmentId).SetLoaded;

        // Builds the tray and the set to the viewer's right of the pump. Returns the area
        // they use, so the training camera can frame them with the pump.
        internal static InfusionSet Create(Transform room, EquipmentRig rig, EquipmentDefinition definition,
            Transform pump, Bounds pumpBounds, Vector3 towardViewer, out Bounds area)
        {
            var set = new GameObject("Infusion set").AddComponent<InfusionSet>();
            set.transform.SetParent(room, true);
            set.rig = rig;
            set.equipmentId = definition.id;
            set.pump = pump;
            set.modelLine = FindRenderers(pump, "NR_Pump_Infusion_line");

            var toViewer = Vector3.ProjectOnPlane(towardViewer, Vector3.up);
            if (toViewer.sqrMagnitude < 1e-6f) toViewer = Vector3.back;
            toViewer.Normalize();
            var right = Vector3.Cross(Vector3.up, -toViewer);
            set.trayRotation = Quaternion.LookRotation(-toViewer, Vector3.up);

            // The pump's front is the side its screen faces.
            var front = toViewer;
            var screen = FindRenderers(pump, definition.screenNode);
            if (screen.Length > 0)
            {
                var size = screen[0].bounds.size;
                var axis = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
                front = Vector3.Dot(screen[0].bounds.center - pumpBounds.center, axis) >= 0 ? axis : -axis;
            }
            set.slotRotation = Quaternion.LookRotation(-front, Vector3.up);
            var channel = FindRenderers(pump, "NR_Pump_Line_channel");
            if (channel.Length > 0)
            {
                // Sit the cassette at the back of the channel so the closed door covers it.
                var b = channel[0].bounds;
                float depth = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(front.x), Mathf.Abs(front.y), Mathf.Abs(front.z))));
                set.slotPosition = b.center - front * (depth - CassetteDepth * .5f);
            }
            else set.slotPosition = pumpBounds.center + front * pumpBounds.extents.magnitude * .5f;

            var housing = FindRenderers(pump, "NR_Pump_Pump_housing");
            set.template = housing.Length > 0 ? housing[0].sharedMaterial : DetailMaterials.FindTemplate(pump);
            set.Build();

            float pumpHalfWidth = Mathf.Abs(pumpBounds.extents.x * right.x) + Mathf.Abs(pumpBounds.extents.z * right.z);
            var trayCentre = pumpBounds.center + right * (pumpHalfWidth + .1f);
            trayCentre.y = pumpBounds.min.y;
            var tray = set.BuildTray(room);
            tray.SetPositionAndRotation(trayCentre, set.trayRotation);
            set.trayPosition = trayCentre + Vector3.up * (TrayHeight + BelowCassette + .002f);
            set.transform.SetPositionAndRotation(set.trayPosition, set.trayRotation);

            var parts = tray.GetComponentsInChildren<Renderer>();
            area = parts[0].bounds;
            foreach (var r in parts) area.Encapsulate(r.bounds);
            foreach (var r in set.GetComponentsInChildren<Renderer>()) area.Encapsulate(r.bounds);
            set.ShowModelLine();
            return set;
        }

        const float CassetteWidth = .044f, CassetteHeight = .128f, CassetteDepth = .005f, BelowCassette = .124f, TrayHeight = .008f;

        Material template;
        static readonly Color White = new Color(.94f, .95f, .95f), Blue = new Color(.16f, .42f, .82f);

        // The set in its own space: cassette centre at the origin, front (toward the viewer) along −Z.
        void Build()
        {
            var white = DetailMaterials.Lit(template, White, .35f, owned, "Infusion set plastic");
            var blue = DetailMaterials.Lit(template, Blue, .35f, owned, "Infusion set clamp");
            var tubing = DetailMaterials.Clear(template, new Color(.86f, .93f, .97f, .42f), .08f, owned, "Infusion set tubing");
            var chamber = DetailMaterials.Clear(template, new Color(.9f, .95f, .98f, .26f), .05f, owned, "Drip chamber");
            var fluid = DetailMaterials.Clear(template, new Color(.58f, .8f, .94f, .55f), .05f, owned, "Infusion fluid");
            chamber.renderQueue = fluid.renderQueue + 1; // the chamber wall is drawn over the fluid inside it

            void Add(string name, Mesh mesh, Material material, Vector3 position, Quaternion? rotation = null)
            {
                bool clear = material.renderQueue >= 3000;
                var part = DetailMaterials.Part(name, transform, mesh, material, owned, !clear);
                part.localPosition = position;
                part.localRotation = rotation ?? Quaternion.identity;
            }
            Mesh Turned(params float[] radiusHeight)
            {
                var profile = new List<Vector2>();
                for (int i = 0; i + 1 < radiusHeight.Length; i += 2) profile.Add(new Vector2(radiusHeight[i], radiusHeight[i + 1]));
                return ProceduralMesh.Lathe(profile, 28);
            }

            // Cassette with its clips and the soft pumping segment across its front.
            Add("Cassette", ProceduralMesh.RoundedBox(new Vector3(CassetteWidth, CassetteHeight, CassetteDepth), .0018f), white, Vector3.zero);
            foreach (float y in new[] { .058f, -.058f })
                Add("Cassette clip", ProceduralMesh.RoundedBox(new Vector3(.048f, .009f, .006f), .0016f), blue, new Vector3(0, y, 0));
            Add("Pumping segment", ProceduralMesh.Tube(new[] { new Vector3(0, .056f, -.0028f), new Vector3(0, -.056f, -.0028f) }, .0024f), tubing, Vector3.zero);

            // Drip chamber with fluid, a vented cap and the protected spike above it.
            Add("Upper tube", ProceduralMesh.Tube(new[] { new Vector3(0, .062f, 0), new Vector3(0, .102f, 0) }, .0019f), tubing, Vector3.zero);
            Add("Drip chamber fluid", Turned(0, .1015f, .0066f, .1015f, .0066f, .1015f, .0067f, .112f, .0067f, .112f, 0, .112f), fluid, Vector3.zero);
            Add("Drip chamber", Turned(0, .1f, .0042f, .1f, .0072f, .1045f, .0076f, .108f, .0076f, .129f, .0074f, .131f, 0, .131f), chamber, Vector3.zero);
            Add("Chamber cap", Turned(0, .1305f, .008f, .1305f, .008f, .1305f, .0082f, .1335f, .0082f, .137f, .0062f, .139f, .0046f, .1395f, .0046f, .1395f, 0, .1395f), white, Vector3.zero);
            Add("Spike cover", Turned(0, .139f, .0052f, .139f, .0052f, .139f, .0052f, .160f, .0044f, .1645f, .0026f, .166f, 0, .1662f), white, Vector3.zero);

            // Tubing below the cassette, the roller clamp and the Luer connector.
            Add("Lower tube", ProceduralMesh.Tube(ProceduralMesh.Curve(new[]
            {
                new Vector3(0, -.062f, 0), new Vector3(.0035f, -.072f, -.0012f), new Vector3(.001f, -.083f, 0),
                new Vector3(0, -.094f, 0), new Vector3(-.0015f, -.104f, 0), new Vector3(0, -.111f, 0)
            }), .0019f), tubing, Vector3.zero);
            Add("Roller clamp", ProceduralMesh.RoundedBox(new Vector3(.0125f, .024f, .0095f), .0022f), white, new Vector3(0, -.094f, 0));
            Add("Roller wheel", Turned(0, -.0018f, .0062f, -.0018f, .0062f, -.0018f, .0066f, 0, .0062f, .0018f, .0062f, .0018f, 0, .0018f),
                blue, new Vector3(0, -.091f, -.0042f), Quaternion.Euler(0, 0, 90));
            Add("Luer connector", Turned(0, -.124f, .0043f, -.124f, .0043f, -.124f, .0046f, -.1215f, .0046f, -.1165f, .0034f, -.1135f,
                .0026f, -.1115f, .002f, -.1095f, 0, -.1095f), blue, Vector3.zero);
            // In the pump, the model's own line continues below the cassette instead (these would reach under the pump).
            var below = new List<Renderer>();
            foreach (var name in new[] { "Lower tube", "Roller clamp", "Roller wheel", "Luer connector" })
                below.Add(transform.Find(name).GetComponent<Renderer>());
            belowCassette = below.ToArray();

            // A thin grip box: wide enough to catch easily, shallow so the closed door stays in front of it.
            grip = gameObject.AddComponent<BoxCollider>();
            grip.center = new Vector3(0, .021f, 0);
            grip.size = new Vector3(.05f, .29f, CassetteDepth);
        }

        // A shallow tray with a slim post and clip that hold the set upright (tray space: front along −Z).
        Transform BuildTray(Transform room)
        {
            var tray = new GameObject("Infusion set tray").transform;
            tray.SetParent(room, false);
            var plastic = DetailMaterials.Lit(template, new Color(.9f, .92f, .93f), .4f, owned, "Set tray");
            var post = DetailMaterials.Lit(template, new Color(.8f, .82f, .84f), .3f, owned, "Set holder");
            void Add(string name, Mesh mesh, Material material, Vector3 position)
            {
                var part = DetailMaterials.Part(name, tray, mesh, material, owned);
                part.localPosition = position;
            }
            const float width = .13f, depth = .1f, rim = .02f, wall = .004f;
            Add("Tray base", ProceduralMesh.RoundedBox(new Vector3(width, TrayHeight, depth), .003f), plastic, new Vector3(0, TrayHeight * .5f, 0));
            foreach (float z in new[] { -1f, 1f })
                Add("Tray rim", ProceduralMesh.RoundedBox(new Vector3(width, rim, wall), .0018f), plastic, new Vector3(0, rim * .5f, z * (depth - wall) * .5f));
            foreach (float x in new[] { -1f, 1f })
                Add("Tray rim", ProceduralMesh.RoundedBox(new Vector3(wall, rim, depth), .0018f), plastic, new Vector3(x * (width - wall) * .5f, rim * .5f, 0));
            float cassetteTop = TrayHeight + .002f + BelowCassette + CassetteHeight * .5f;
            Add("Holder post", ProceduralMesh.Lathe(new[] { new Vector2(0, 0), new Vector2(.0045f, 0), new Vector2(.0045f, 0),
                new Vector2(.0045f, cassetteTop + .004f), new Vector2(.0035f, cassetteTop + .008f), new Vector2(0, cassetteTop + .0085f) }, 20),
                post, new Vector3(0, TrayHeight, .014f));
            Add("Holder clip", ProceduralMesh.RoundedBox(new Vector3(.018f, .012f, .012f), .002f), post, new Vector3(0, cassetteTop - .004f, .0085f));
            return tray;
        }

        static Renderer[] FindRenderers(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return new Renderer[0];
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
                if (node.name == name) return node.GetComponentsInChildren<Renderer>(true);
            return new Renderer[0];
        }

        public bool Hit(Ray ray, out RaycastHit hit) => grip.Raycast(ray, out hit, 100f);

        public void BeginDrag(Ray ray, Camera view)
        {
            Dragging = true;
            grip.enabled = false;
            dragPlane = new Plane(-view.transform.forward, transform.position);
            grabOffset = dragPlane.Raycast(ray, out float enter) ? ray.GetPoint(enter) - transform.position : Vector3.zero;
            ShowModelLine();
        }

        public void DragTo(Ray ray)
        {
            if (!Dragging || !dragPlane.Raycast(ray, out float enter)) return;
            var position = ray.GetPoint(enter) - grabOffset;
            position.y = Mathf.Max(position.y, BelowCassette);
            transform.position = position;
        }

        // Ends the drag and says whether the drop should load or remove the set.
        public bool EndDrag(Ray ray)
        {
            if (!Dragging) return false;
            Dragging = false;
            bool overPump = (transform.position - slotPosition).magnitude < SnapDistance;
            if (!overPump && Physics.Raycast(ray, out var hit, 100f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
                overPump = pump != null && hit.transform.IsChildOf(pump);
            grip.enabled = true;
            return overPump != Loaded;
        }

        public void CancelDrag()
        {
            Dragging = false;
            if (grip != null) grip.enabled = true;
        }

        void ShowModelLine()
        {
            bool visible = Loaded && !Dragging;
            foreach (var line in modelLine) if (line != null) line.enabled = visible;
            if (belowCassette != null) foreach (var part in belowCassette) part.enabled = !visible;
        }

        void Update()
        {
            if (rig == null || rig.Session == null) return;
            ShowModelLine();
            if (Dragging)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, trayRotation, 1 - Mathf.Exp(-10 * Time.unscaledDeltaTime));
                return;
            }
            bool loaded = Loaded;
            var position = loaded ? slotPosition : trayPosition;
            var rotation = loaded ? slotRotation : trayRotation;
            float blend = 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, blend), Quaternion.Slerp(transform.rotation, rotation, blend));
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item != null) Destroy(item);
        }
    }
}
