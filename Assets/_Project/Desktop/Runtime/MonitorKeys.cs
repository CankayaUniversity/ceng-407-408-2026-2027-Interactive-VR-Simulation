using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The row of keys under the patient monitor's screen. The model has them as one mesh (red, three grey, green), so
    // each key gets its own click box and a small symbol, and pressing it does what the key means:
    // red silences the alarm, the bell starts the alarm demo, the circle arrow resets, the green key switches on/off.
    static class MonitorKeys
    {
        const string KeysNode = "NR_Monitor_Hard_keys", Gap = "gap";
        const float KeyGap = .01f;

        internal static readonly (string symbol, EquipmentAction? action, string title)[] Layout =
        {
            ("silence", EquipmentAction.SilenceAlarm, "Silence alarm"),
            ("bell", EquipmentAction.StartAlarmDemo, "Start alarm demo"),
            ("reset", EquipmentAction.Reset, "Reset the monitor"),
            (Gap, null, null),
            ("power", EquipmentAction.TogglePower, "Switch on or off"),
        };

        public static void BindAll(Transform monitor)
        {
            foreach (var node in monitor.GetComponentsInChildren<Transform>(true).Where(t => t.name == KeysNode).ToArray())
                Bind(node);
        }

        static void Bind(Transform node)
        {
            if (node.Find("Monitor key 0") != null) return;
            var filter = node.GetComponent<MeshFilter>(); var renderer = node.GetComponent<MeshRenderer>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || renderer == null) return;
            // The keys' boxes, from the submesh of each colour; the grey one holds three keys side by side.
            var boxes = new List<Bounds>();
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var b = mesh.GetSubMesh(i).bounds;
                string name = i < materials.Length && materials[i] != null ? materials[i].name.ToLowerInvariant() : "";
                if (name.Contains("grey") || name.Contains("gray"))
                {
                    bool alongX = b.size.x >= b.size.y;
                    float length = alongX ? b.size.x : b.size.y, key = (length - 2 * KeyGap) / 3;
                    if (key <= 0) { boxes.Add(b); continue; }
                    for (int k = 0; k < 3; k++)
                    {
                        float offset = -length / 2 + key / 2 + k * (key + KeyGap);
                        var size = alongX ? new Vector3(key, b.size.y, b.size.z) : new Vector3(b.size.x, key, b.size.z);
                        boxes.Add(new Bounds(b.center + (alongX ? Vector3.right : Vector3.up) * offset, size));
                    }
                }
                else boxes.Add(b);
            }
            if (boxes.Count != Layout.Length) return;
            // Front: the thinnest side, pointing away from the monitor housing. Order the keys as the learner sees them.
            var whole = mesh.bounds;
            int depthAxis = whole.size.z <= whole.size.x && whole.size.z <= whole.size.y ? 2 : whole.size.x <= whole.size.y ? 0 : 1;
            var normal = depthAxis == 0 ? Vector3.right : depthAxis == 1 ? Vector3.up : Vector3.forward;
            var housing = node.parent != null ? node.InverseTransformPoint(node.parent.position) : Vector3.zero;
            if (Vector3.Dot(whole.center - housing, normal) < 0) normal = -normal;
            var up = Vector3.ProjectOnPlane(node.InverseTransformDirection(Vector3.up), normal).normalized;
            if (up.sqrMagnitude < .5f) up = Vector3.up;
            var right = Vector3.Cross(up, -normal);
            boxes = boxes.OrderBy(b => Vector3.Dot(b.center, right)).ToList();

            var symbolMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Monitor key symbol" };
            symbolMaterial.SetColor("_BaseColor", new Color(.97f, .98f, .98f));
            var owner = node.gameObject.AddComponent<MonitorKeyOwner>();
            owner.Owned.Add(symbolMaterial);
            for (int i = 0; i < boxes.Count; i++)
            {
                var (symbol, action, _) = Layout[i];
                var b = boxes[i];
                var key = new GameObject("Monitor key " + i);
                key.transform.SetParent(node, false);
                key.layer = node.gameObject.layer;
                // A little proud of the face, so the click finds the key before the shared mesh behind it.
                var box = key.AddComponent<BoxCollider>();
                box.center = b.center + normal * .003f;
                box.size = b.size + Abs(normal) * .006f + (Vector3.one - Abs(normal)) * .002f;
                if (action == null) continue;
                key.AddComponent<DeviceControl>().Action = action.Value;
                float height = Mathf.Abs(Vector3.Dot(b.size, up)), depth = Mathf.Abs(Vector3.Dot(b.extents, normal));
                var glyph = Symbol(symbol, b.center + normal * (depth + .0004f), right, up, height * .32f);
                if (glyph == null) continue;
                owner.Owned.Add(glyph);
                var shown = new GameObject("Key symbol");
                shown.transform.SetParent(key.transform, false);
                shown.layer = key.layer;
                shown.AddComponent<MeshFilter>().sharedMesh = glyph;
                var r = shown.AddComponent<MeshRenderer>();
                r.sharedMaterial = symbolMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Mesh Symbol(string symbol, Vector3 face, Vector3 right, Vector3 up, float scale)
        {
            var shapes = new List<Vector2[]>();
            void Bar(Vector2 a, Vector2 b, float width)
            {
                var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * width / 2;
                shapes.Add(new[] { a - n, b - n, b + n, a + n });
            }
            void Arc(float from, float to, float inner, float outer)
            {
                const int segments = 14;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = Mathf.Lerp(from, to, i / (float)segments) * Mathf.Deg2Rad, a1 = Mathf.Lerp(from, to, (i + 1) / (float)segments) * Mathf.Deg2Rad;
                    var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)); var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                    shapes.Add(new[] { d0 * inner, d0 * outer, d1 * outer, d1 * inner });
                }
            }
            switch (symbol)
            {
                case "bell":
                    shapes.Add(new[] { new Vector2(-.75f, -.55f), new Vector2(.75f, -.55f), new Vector2(.45f, .55f), new Vector2(-.45f, .55f) });
                    Arc(0, 180, 0, .45f);
                    shapes.Add(new[] { new Vector2(-.18f, -.95f), new Vector2(.18f, -.95f), new Vector2(.18f, -.65f), new Vector2(-.18f, -.65f) });
                    break;
                case "silence":
                    shapes.Add(new[] { new Vector2(-.75f, -.55f), new Vector2(.75f, -.55f), new Vector2(.45f, .55f), new Vector2(-.45f, .55f) });
                    Arc(0, 180, 0, .45f);
                    Bar(new Vector2(-1f, -1f), new Vector2(1f, 1f), .28f);
                    break;
                case "reset":
                    Arc(60, 380, .62f, .92f);
                    shapes.Add(new[] { new Vector2(.15f, .55f), new Vector2(.75f, 1.05f), new Vector2(.75f, .25f) });
                    break;
                case "power":
                    Arc(140, 400, .72f, 1f);
                    shapes.Add(new[] { new Vector2(-.14f, -.05f), new Vector2(.14f, -.05f), new Vector2(.14f, 1.1f), new Vector2(-.14f, 1.1f) });
                    break;
                default: return null;
            }
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            foreach (var shape in shapes)
            {
                int first = vertices.Count;
                foreach (var p in shape) vertices.Add(face + right * (p.x * scale) + up * (p.y * scale));
                for (int i = 1; i + 1 < shape.Length; i++)
                    triangles.AddRange(new[] { first, first + i, first + i + 1, first, first + i + 1, first + i });
            }
            var mesh = new Mesh { name = "Monitor key symbol" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            return mesh;
        }

        sealed class MonitorKeyOwner : MonoBehaviour
        {
            public readonly List<Object> Owned = new List<Object>();
            void OnDestroy() { foreach (var o in Owned) if (o != null) Destroy(o); }
        }
    }
}
