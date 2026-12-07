using System.Collections.Generic;
using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    public enum PumpKeyRole { IncreaseRate, DecreaseRate, Start, Pause, Power }

    // A physical pump key. The room model has plain keys, so a small symbol is drawn on
    // each working key at runtime and the key moves in briefly when pressed.
    public sealed class PumpKey : MonoBehaviour
    {
        const float PressDepth = .0015f, PressTime = .12f;
        public PumpKeyRole Role { get; private set; }
        Vector3 rest, inward;
        float pressedAt = -10;
        Mesh glyphMesh;
        Material glyphMaterial;

        // Model node names from desktop-tools/create-nursing-room.py.
        public static readonly Dictionary<string, PumpKeyRole> Nodes = new Dictionary<string, PumpKeyRole>
        {
            ["Pump keypad.002"] = PumpKeyRole.Power, // top-right key
            ["Pump keypad.001"] = PumpKeyRole.IncreaseRate,
            ["Pump keypad.007"] = PumpKeyRole.DecreaseRate,
            ["Pump start key"] = PumpKeyRole.Start,
            ["Pump pause key"] = PumpKeyRole.Pause
        };

        public static void BindAll(Transform pump)
        {
            var renderers = pump.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var housing = renderers[0].bounds;
            foreach (var r in renderers) housing.Encapsulate(r.bounds);
            foreach (var node in pump.GetComponentsInChildren<Transform>(true))
            {
                if (!Nodes.TryGetValue(node.name, out var role) || node.GetComponent<PumpKey>() != null) continue;
                var filter = node.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                    node.gameObject.AddComponent<PumpKey>().Initialize(role, filter.sharedMesh.bounds, housing.center);
            }
        }

        public static PumpKey Find(Transform hit) => hit != null ? hit.GetComponentInParent<PumpKey>() : null;

        void Initialize(PumpKeyRole role, Bounds bounds, Vector3 housingCenter)
        {
            Role = role;
            // The thinnest side of the key box is its depth; the front faces away from the housing.
            var world = new Vector3[3];
            for (int i = 0; i < 3; i++) world[i] = transform.TransformVector(Axis(i) * bounds.extents[i]);
            int depthAxis = 0;
            for (int i = 1; i < 3; i++) if (world[i].sqrMagnitude < world[depthAxis].sqrMagnitude) depthAxis = i;
            var centre = transform.TransformPoint(bounds.center);
            var normal = transform.TransformDirection(Axis(depthAxis)).normalized;
            if (Vector3.Dot(centre - housingCenter, normal) < 0) normal = -normal;
            float halfDepth = world[depthAxis].magnitude;
            var up = Vector3.ProjectOnPlane(Vector3.up, normal);
            up = up.sqrMagnitude < 1e-6f ? transform.up : up.normalized;
            var right = Vector3.Cross(up, -normal); // as seen by someone facing the key

            float halfHeight = 0;
            for (int i = 0; i < 3; i++)
                if (i != depthAxis) halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(world[i], up)));

            rest = transform.localPosition;
            inward = transform.parent != null ? transform.parent.InverseTransformVector(-normal * PressDepth) : -normal * PressDepth;
            BuildGlyph(centre + normal * (halfDepth + .0005f), right, up, halfHeight * .6f);
        }

        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        void BuildGlyph(Vector3 face, Vector3 right, Vector3 up, float scale)
        {
            var shapes = new List<Vector2[]>();
            switch (Role)
            {
                case PumpKeyRole.IncreaseRate: shapes.Add(new[] { new Vector2(-1, -.7f), new Vector2(1, -.7f), new Vector2(0, .8f) }); break;
                case PumpKeyRole.DecreaseRate: shapes.Add(new[] { new Vector2(-1, .7f), new Vector2(1, .7f), new Vector2(0, -.8f) }); break;
                case PumpKeyRole.Start: shapes.Add(new[] { new Vector2(-.7f, -1), new Vector2(-.7f, 1), new Vector2(.9f, 0) }); break;
                case PumpKeyRole.Pause:
                    shapes.Add(new[] { new Vector2(-.8f, -.9f), new Vector2(-.25f, -.9f), new Vector2(-.25f, .9f), new Vector2(-.8f, .9f) });
                    shapes.Add(new[] { new Vector2(.25f, -.9f), new Vector2(.8f, -.9f), new Vector2(.8f, .9f), new Vector2(.25f, .9f) });
                    break;
                case PumpKeyRole.Power:
                    // The standby symbol: a ring open at the top with a bar through the gap.
                    const float outer = 1.05f, inner = .78f, gap = 50f;
                    const int segments = 16;
                    for (int i = 0; i < segments; i++)
                    {
                        float a0 = (90 + gap + (360 - 2 * gap) * i / segments) * Mathf.Deg2Rad;
                        float a1 = (90 + gap + (360 - 2 * gap) * (i + 1) / segments) * Mathf.Deg2Rad;
                        var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                        var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                        shapes.Add(new[] { d0 * inner, d0 * outer, d1 * outer, d1 * inner });
                    }
                    shapes.Add(new[] { new Vector2(-.14f, -.05f), new Vector2(.14f, -.05f), new Vector2(.14f, 1.15f), new Vector2(-.14f, 1.15f) });
                    break;
            }
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var shape in shapes)
            {
                int first = vertices.Count;
                foreach (var p in shape) vertices.Add(transform.InverseTransformPoint(face + right * (p.x * scale) + up * (p.y * scale)));
                for (int i = 1; i + 1 < shape.Length; i++)
                {
                    // Both windings, so the symbol is visible regardless of the model's handedness.
                    triangles.AddRange(new[] { first, first + i, first + i + 1, first, first + i + 1, first + i });
                }
            }
            glyphMesh = new Mesh { name = "Pump key symbol" };
            glyphMesh.SetVertices(vertices); glyphMesh.SetTriangles(triangles, 0); glyphMesh.RecalculateBounds();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            bool coloured = Role == PumpKeyRole.Start || Role == PumpKeyRole.Pause;
            glyphMaterial = new Material(shader) { name = "Pump key symbol" };
            glyphMaterial.SetColor("_BaseColor", Role == PumpKeyRole.Power ? new Color(.86f, .08f, .07f)
                : coloured ? new Color(.95f, .97f, .97f) : new Color(.06f, .09f, .11f));
            var glyph = new GameObject("Key symbol");
            glyph.transform.SetParent(transform, false);
            glyph.AddComponent<MeshFilter>().sharedMesh = glyphMesh;
            var renderer = glyph.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glyphMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Press() => pressedAt = Time.unscaledTime;

        void Update()
        {
            bool down = Time.unscaledTime - pressedAt < PressTime;
            transform.localPosition = down ? rest + inward : rest;
        }

        void OnDestroy()
        {
            if (glyphMesh != null) Destroy(glyphMesh);
            if (glyphMaterial != null) Destroy(glyphMaterial);
        }
    }
}
