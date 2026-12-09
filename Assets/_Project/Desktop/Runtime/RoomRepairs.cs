using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Adjustments to the imported nursing room, including for projects saved with the original GLB.
    internal sealed partial class RoomRepairs : MonoBehaviour
    {
        const float Overlap = .01f, SmallestGap = .005f;
        readonly List<Object> owned = new List<Object>();

        void OnDestroy()
        {
            foreach (var item in owned.Distinct()) if (item != null) Destroy(item);
            owned.Clear();
        }

        internal static void Apply(Transform modelRoot, bool nursingRoom)
        {
            var names = modelRoot.GetComponentsInChildren<Transform>(true).ToLookup(t => t.name, StringComparer.Ordinal);
            Transform Single(string name) { var found = names[name].Take(2).ToArray(); return found.Length == 1 ? found[0] : null; }
            if (nursingRoom)
            {
                var oldStation = Single("Hand hygiene station");
                if (oldStation != null)
                    ReplaceWashStation(modelRoot, oldStation, Single("NR_Waste"));
                if (Single("NR_Bed") != null && Single("Window daylight") != null)
                    ArrangeFurniture(modelRoot, Single("Visitor chair"), Single("Bedside cabinet"));
            }

            var wall = Single("Entrance left wall");
            var door = Single("Entrance door");
            var lintel = Single("Entrance lintel");
            if (wall == null || door == null || lintel == null) return;
            if (!LocalBounds(modelRoot, wall, out var w) || !LocalBounds(modelRoot, door, out var d) || !LocalBounds(modelRoot, lintel, out var l)) return;
            var material = wall.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
            if (material == null) return;

            // The wall runs along its longer horizontal axis; its thickness is the other one.
            int along = w.size.x >= w.size.z ? 0 : 2, across = 2 - along;
            var pieces = new List<(string Name, Bounds Box)>();
            Bounds Piece(float from, float to, float bottom, float top)
            {
                var centre = new Vector3(); var size = new Vector3();
                centre[along] = (from + to) / 2; size[along] = to - from;
                centre.y = (bottom + top) / 2; size.y = top - bottom;
                centre[across] = w.center[across]; size[across] = w.size[across];
                return new Bounds(centre, size);
            }
            // Beside the door: between the end of the wall and the door, from the floor to the lintel.
            float wallEnd = d.center[along] > w.center[along] ? w.max[along] : w.min[along];
            float doorEdge = d.center[along] > w.center[along] ? d.min[along] : d.max[along];
            if (Mathf.Abs(doorEdge - wallEnd) > SmallestGap)
                pieces.Add(("Entrance jamb", Piece(Mathf.Min(wallEnd, doorEdge) - Overlap, Mathf.Max(wallEnd, doorEdge) + Overlap, w.min.y, l.min.y + Overlap)));
            // Above the door, up to the lintel.
            if (l.min.y - d.max.y > SmallestGap)
                pieces.Add(("Entrance head", Piece(d.min[along] - Overlap, d.max[along] + Overlap, d.max.y - Overlap, l.min.y + Overlap)));
            if (pieces.Count == 0) return;

            var repairs = new GameObject("Entrance repairs").AddComponent<RoomRepairs>();
            repairs.transform.SetParent(modelRoot, false);
            foreach (var (name, box) in pieces)
            {
                var part = DetailMaterials.Part(name, repairs.transform, ProceduralMesh.RoundedBox(box.size, .004f, default, 1), material, repairs.owned);
                part.localPosition = box.center;
            }
        }

        static void ArrangeFurniture(Transform modelRoot, Transform chair, Transform cabinet)
        {
            // Model-root coordinates in metres. The bedside cabinet faces the same way as before.
            if (cabinet != null)
            {
                var floor = modelRoot.InverseTransformPoint(cabinet.position).y;
                cabinet.position = modelRoot.TransformPoint(new Vector3(2.84f, floor, -3.32f));
            }
            if (chair == null) return;

            var chairFloor = modelRoot.InverseTransformPoint(chair.position).y;
            chair.position = modelRoot.TransformPoint(new Vector3(2.87f, chairFloor, 2.88f));
            chair.rotation = Quaternion.AngleAxis(-90f, modelRoot.up) * chair.rotation;

            var oak = chair.Find("Chair leg")?.GetComponent<Renderer>()?.sharedMaterial;
            var enamel = cabinet?.Find("Cabinet top")?.GetComponent<Renderer>()?.sharedMaterial;
            if (oak == null) return;
            var table = new GameObject("Visitor table").AddComponent<RoomRepairs>();
            table.transform.SetParent(modelRoot, false);
            table.transform.localPosition = new Vector3(1.96f, chairFloor, 2.88f);

            void Add(string name, Vector3 size, float radius, Vector3 position, Material material)
            {
                var part = DetailMaterials.Part(name, table.transform, ProceduralMesh.RoundedBox(size, radius), material, table.owned);
                part.localPosition = position;
            }
            Add("Table top", new Vector3(.52f, .05f, .74f), .025f, new Vector3(0, .515f, 0), oak);
            foreach (float x in new[] { -.19f, .19f })
                foreach (float z in new[] { -.28f, .28f })
                    Add("Table leg", new Vector3(.05f, .5f, .05f), .01f, new Vector3(x, .25f, z), enamel != null ? enamel : oak);
        }

        // The bounds of a node's meshes in the model root's space (works while the model is inactive).
        static bool LocalBounds(Transform modelRoot, Transform node, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            var toRoot = modelRoot.worldToLocalMatrix;
            foreach (var filter in node.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var matrix = toRoot * filter.transform.localToWorldMatrix;
                var b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var point = matrix.MultiplyPoint3x4(corner);
                    if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                    else bounds.Encapsulate(point);
                }
            }
            return any;
        }
    }
}
