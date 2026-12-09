using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    // Visual refinement of the room's infusion pump, applied at runtime so the source model
    // and every part name stay as they are: soft key caps, a dark membrane panel with a
    // framed screen, a clear door window that shows the set inside, and coloured start
    // and pause keys. Parts keep their colliders and behaviour.
    public sealed class PumpDetail : MonoBehaviour
    {
        readonly List<Object> owned = new List<Object>();

        public static void Apply(Transform pump)
        {
            if (pump == null || pump.GetComponent<PumpDetail>() != null) return;
            pump.gameObject.AddComponent<PumpDetail>().Build();
        }

        void Build()
        {
            var filters = GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToList();
            MeshFilter Part(string name) => filters.FirstOrDefault(f => f.name == name);
            var housing = Part("NR_Pump_Pump_housing");
            var display = Part("NR_Pump_Display");
            if (housing == null || display == null) return; // another pump model: leave it as it is
            var template = housing.GetComponent<Renderer>().sharedMaterial;

            var housingBounds = BoundsIn(transform, housing);
            var displayBounds = BoundsIn(transform, display);
            // The front is the housing side the screen sits on.
            int front = 0; float best = -1;
            var offset = displayBounds.center - housingBounds.center;
            for (int i = 0; i < 3; i++)
            {
                float score = Mathf.Abs(offset[i]) / Mathf.Max(1e-4f, housingBounds.extents[i]);
                if (score > best) { best = score; front = i; }
            }
            float sign = Mathf.Sign(offset[front]);
            var outward = Axis(front) * sign;
            float frontFace = housingBounds.center[front] + sign * housingBounds.extents[front];

            var keys = filters.Where(f => f.name.StartsWith("Pump keypad") || f.name == "Pump start key" || f.name == "Pump pause key").ToList();
            var panel = displayBounds;
            foreach (var key in keys)
            {
                panel.Encapsulate(BoundsIn(transform, key));
                RoundKey(key);
            }
            Recolour(Part("Pump start key"), template, new Color(.13f, .62f, .32f), .35f, "Pump start key");
            Recolour(Part("Pump pause key"), template, new Color(.16f, .38f, .78f), .35f, "Pump pause key");
            foreach (var key in keys.Where(k => k.name.StartsWith("Pump keypad")))
                Recolour(key, template, new Color(.9f, .92f, .92f), .3f, "Pump key cap");

            // Membrane panel behind the screen and keys, kept inside the housing face.
            const float margin = .006f, inset = .004f;
            var min = panel.min - Vector3.one * margin; var max = panel.max + Vector3.one * margin;
            for (int i = 0; i < 3; i++)
            {
                if (i == front) continue;
                min[i] = Mathf.Max(min[i], housingBounds.min[i] + inset);
                max[i] = Mathf.Min(max[i], housingBounds.max[i] - inset);
            }
            var up = front == 1 ? Vector3.forward : Vector3.up;
            Plate("Membrane panel", min, max, front, frontFace - sign * .0002f, frontFace + sign * .001f, outward, up, .006f,
                DetailMaterials.Lit(template, new Color(.16f, .18f, .2f), .55f, owned, "Pump membrane panel"));
            // A glossy frame around the live display, just behind its surface.
            float screen = displayBounds.center[front];
            Plate("Screen frame", displayBounds.min - Vector3.one * .004f, displayBounds.max + Vector3.one * .004f, front,
                screen - sign * .0003f, screen - sign * .0001f, outward, up, .003f,
                DetailMaterials.Lit(template, new Color(.03f, .035f, .04f), .12f, owned, "Pump screen frame"));

            // Clear door window and a dark line channel, so a loaded set is visible behind it.
            var window = Part("NR_Pump_Door_window");
            if (window != null)
            {
                var renderer = window.GetComponent<Renderer>();
                renderer.sharedMaterial = DetailMaterials.Clear(renderer.sharedMaterial, new Color(.82f, .9f, .95f, .22f), .05f, owned, "Pump door window");
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var channel = Part("NR_Pump_Line_channel");
            if (channel != null)
                channel.GetComponent<Renderer>().sharedMaterial = DetailMaterials.Lit(template, new Color(.22f, .24f, .27f), .6f, owned, "Pump line channel");
        }

        void RoundKey(MeshFilter key)
        {
            var bounds = key.sharedMesh.bounds;
            float smallest = Mathf.Min(bounds.size.x, Mathf.Min(bounds.size.y, bounds.size.z));
            var mesh = ProceduralMesh.RoundedBox(bounds.size, smallest * .45f, bounds.center, 5);
            mesh.name = key.name + " cap";
            owned.Add(mesh);
            key.sharedMesh = mesh;
            var collider = key.GetComponent<MeshCollider>();
            if (collider != null) collider.sharedMesh = mesh;
        }

        void Recolour(MeshFilter part, Material template, Color colour, float roughness, string name)
        {
            if (part == null) return;
            part.GetComponent<Renderer>().sharedMaterial = DetailMaterials.Lit(template, colour, roughness, owned, name);
        }

        // A thin plate between two depths along the front axis, covering min..max on the face.
        void Plate(string name, Vector3 min, Vector3 max, int front, float back, float face, Vector3 outward, Vector3 up, float corner, Material material)
        {
            var centre = (min + max) * .5f;
            centre[front] = (back + face) * .5f;
            var rotation = Quaternion.LookRotation(outward, up);
            var right = rotation * Vector3.right;
            var size = new Vector2(Mathf.Abs(Vector3.Dot(max - min, right)), Mathf.Abs(Vector3.Dot(max - min, up)));
            var part = DetailMaterials.Part(name, transform, ProceduralMesh.RoundedPlate(size, Mathf.Abs(face - back), corner), material, owned, false);
            part.localPosition = centre;
            part.localRotation = rotation;
        }

        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        // The part's mesh bounds in the space of another transform.
        static Bounds BoundsIn(Transform space, MeshFilter filter)
        {
            var local = filter.sharedMesh.bounds;
            var matrix = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var result = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }
            return result;
        }

        void OnDestroy()
        {
            foreach (var item in owned) if (item != null) Destroy(item);
        }
    }
}
