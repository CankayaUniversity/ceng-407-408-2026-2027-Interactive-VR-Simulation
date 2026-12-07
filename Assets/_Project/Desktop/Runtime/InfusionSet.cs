using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;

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
        Renderer[] modelLine;
        BoxCollider grip;
        Plane dragPlane;
        Vector3 grabOffset;
        readonly List<Material> materials = new List<Material>();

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
            set.template = housing.Length > 0 ? housing[0].sharedMaterial : null;
            set.Build();

            float pumpHalfWidth = Mathf.Abs(pumpBounds.extents.x * right.x) + Mathf.Abs(pumpBounds.extents.z * right.z);
            var trayCentre = pumpBounds.center + right * (pumpHalfWidth + .1f);
            trayCentre.y = pumpBounds.min.y;
            var tray = set.Box("Infusion set tray", room, new Vector3(.12f, TrayHeight, .09f), new Color(.36f, .55f, .6f));
            tray.position = trayCentre + Vector3.up * (TrayHeight * .5f);
            tray.rotation = set.trayRotation;
            set.trayPosition = trayCentre + Vector3.up * (TrayHeight + BelowCassette + .002f);
            set.transform.SetPositionAndRotation(set.trayPosition, set.trayRotation);

            area = tray.GetComponent<Renderer>().bounds;
            foreach (var r in set.GetComponentsInChildren<Renderer>()) area.Encapsulate(r.bounds);
            set.ShowModelLine();
            return set;
        }

        const float CassetteWidth = .044f, CassetteHeight = .128f, CassetteDepth = .005f, BelowCassette = .124f, TrayHeight = .03f;

        Material template;

        void Build()
        {
            var cassette = new Color(.6f, .76f, .86f);
            var tube = new Color(.9f, .94f, .96f);
            Box("Cassette", transform, new Vector3(CassetteWidth, CassetteHeight, CassetteDepth), cassette).localPosition = Vector3.zero;
            Box("Pumping segment", transform, new Vector3(.008f, .112f, .002f), tube).localPosition = new Vector3(0, 0, -.0035f);
            Cylinder("Upper tube", .0025f, .04f, tube).localPosition = new Vector3(0, .084f, 0);
            Cylinder("Drip chamber", .008f, .03f, new Color(.76f, .88f, .94f)).localPosition = new Vector3(0, .119f, 0);
            Cylinder("Spike cap", .0045f, .01f, new Color(.96f, .97f, .97f)).localPosition = new Vector3(0, .139f, 0);
            Cylinder("Lower tube", .0025f, .05f, tube).localPosition = new Vector3(0, -.089f, 0);
            Box("Roller clamp", transform, new Vector3(.016f, .022f, .012f), new Color(.15f, .45f, .85f)).localPosition = new Vector3(0, -.094f, 0);
            Cylinder("Connector", .004f, .01f, new Color(.96f, .97f, .97f)).localPosition = new Vector3(0, -.119f, 0);
            foreach (var r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            // A thin grip box: wide enough to catch easily, shallow so the closed door stays in front of it.
            grip = gameObject.AddComponent<BoxCollider>();
            grip.center = new Vector3(0, .01f, 0);
            grip.size = new Vector3(.05f, .27f, CassetteDepth);
        }

        Material Paint(Color colour)
        {
            Material material;
            if (template != null && template.HasProperty("baseColorFactor"))
            {
                // Reuse the model's lit glTF material so the set is shaded like the pump.
                material = new Material(template);
                material.SetColor("baseColorFactor", colour);
                if (material.HasProperty("baseColorTexture")) material.SetTexture("baseColorTexture", null);
            }
            else
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", colour);
            }
            material.name = "Infusion set";
            materials.Add(material);
            return material;
        }

        Transform Box(string name, Transform parent, Vector3 size, Color colour) => Primitive(PrimitiveType.Cube, name, parent, size, colour);

        Transform Cylinder(string name, float radius, float length, Color colour) =>
            Primitive(PrimitiveType.Cylinder, name, transform, new Vector3(radius * 2, length * .5f, radius * 2), colour);

        Transform Primitive(PrimitiveType type, string name, Transform parent, Vector3 scale, Color colour)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.GetComponent<Collider>().enabled = false;
            part.transform.SetParent(parent, false);
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = Paint(colour);
            return part.transform;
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
            foreach (var material in materials) if (material != null) Destroy(material);
        }
    }
}
