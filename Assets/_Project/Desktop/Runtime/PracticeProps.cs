using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // A floor-standing hand-rub dispenser beside the device in a training room. Using it cleans
    // the learner's hands for the practice task (the WHO moments before and after patient contact).
    public sealed class HandRubStand : MonoBehaviour
    {
        readonly List<Object> owned = new List<Object>();
        Dispenser dispenser;

        public static HandRubStand Find(Transform hit) => hit != null ? hit.GetComponentInParent<HandRubStand>() : null;

        internal static HandRubStand Create(Transform room, Material template, Vector3 floorPoint, Vector3 front, out Bounds head)
        {
            var stand = new GameObject("Hand-rub stand").AddComponent<HandRubStand>();
            var t = stand.transform;
            t.SetParent(room, false);
            t.SetPositionAndRotation(floorPoint, Quaternion.LookRotation(front, Vector3.up));
            var kit = new PartKit(template, stand.owned);
            var metal = kit.Lit(new Color(.74f, .76f, .78f), .3f, "Stand metal");
            kit.Cylinder("Stand base", t, .17f, .03f, metal, new Vector3(0, .015f, 0), null, 32);
            kit.Cylinder("Stand pole", t, .016f, 1.0f, metal, new Vector3(0, .53f, -.014f));
            stand.dispenser = Dispenser.Build(kit, t, "Stand dispenser", "Stand dispenser lever", new Vector3(0, 1.1f, 0), Quaternion.identity);
            kit.Box("Stand sign plate", t, new Vector3(.15f, .045f, .006f), .004f, kit.Lit(new Color(.11f, .45f, .5f), .45f, "Stand sign"), new Vector3(0, 1.28f, .003f));
            kit.Text("Stand sign", t, "HAND HYGIENE", .016f, new Color32(28, 115, 128, 255), new Color32(255, 255, 255, 255), new Vector3(0, 1.28f, .0065f));
            var grip = stand.gameObject.AddComponent<BoxCollider>();
            grip.center = new Vector3(0, .66f, .03f);
            grip.size = new Vector3(.22f, 1.32f, .16f);
            head = new Bounds(t.TransformPoint(new Vector3(0, 1.1f, .05f)), new Vector3(.24f, .44f, .24f));
            return stand;
        }

        public void Pump() => dispenser.Pump();
        void Update() => dispenser?.Tick();
        void OnDestroy() { foreach (var item in owned.Distinct()) if (item != null) Destroy(item); }
    }

    // A trolley in front of the waste containers with the next used item on a tray. The learner
    // drags the item over the container it belongs in.
    public sealed class WasteTray : MonoBehaviour
    {
        const float TopHeight = .78f;
        readonly List<Object> owned = new List<Object>();
        readonly Dictionary<string, GameObject> items = new Dictionary<string, GameObject>();
        EquipmentRig rig;
        PartKit itemKit;
        GameObject shownItem;
        string equipmentId, shown;
        WasteVisual bins;
        Transform holder;
        BoxCollider grip;
        Vector3 home;
        Plane dragPlane;
        Vector3 grabOffset;
        float floor;

        const float ItemScale = 1.8f;
        public bool Dragging { get; private set; }
        public Transform Holder => holder;
        public WasteItem Current => WasteItems.Current(rig.Session.Read(equipmentId));

        internal static WasteTray Create(Transform room, EquipmentRig rig, EquipmentDefinition definition, WasteVisual bins, Material template, out Bounds area)
        {
            var tray = new GameObject("Waste tray").AddComponent<WasteTray>();
            tray.rig = rig; tray.equipmentId = definition.id; tray.bins = bins;
            var t = tray.transform;
            t.SetParent(room, false);
            var front = bins.transform.forward;
            tray.floor = bins.transform.position.y;
            // Beside the sharps container (the viewer's right) and a step nearer the learner, so the trolley hides none
            // of the containers and the item on it shows large.
            t.SetPositionAndRotation(bins.transform.position + front * .62f - bins.transform.right * (WasteVisual.Spacing + .42f), Quaternion.LookRotation(front, Vector3.up));
            var kit = new PartKit(template, tray.owned);
            var laminate = kit.Lit(new Color(.9f, .91f, .9f), .45f, "Waste trolley top");
            var frame = kit.Lit(new Color(.66f, .69f, .72f), .3f, "Waste trolley frame");
            // A light tray, so the item on it stands out.
            var steel = kit.Lit(new Color(.78f, .82f, .85f), .4f, "Waste tray");
            kit.Box("Trolley top", t, new Vector3(.5f, .025f, .36f), .006f, laminate, new Vector3(0, TopHeight - .0125f, 0));
            kit.Box("Trolley shelf", t, new Vector3(.46f, .018f, .32f), .006f, laminate, new Vector3(0, .2f, 0));
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    kit.Cylinder("Trolley leg", t, .012f, TopHeight - .06f, frame, new Vector3(sx * .22f, (TopHeight - .06f) * .5f + .04f, sz * .155f));
                    kit.Cylinder("Trolley castor", t, .03f, .02f, kit.Lit(new Color(.12f, .13f, .14f), .8f, "Castor"), new Vector3(sx * .22f, .03f, sz * .155f), PartKit.AlongX);
                }
            kit.Box("Kidney tray", t, new Vector3(.36f, .016f, .26f), .006f, steel, new Vector3(0, TopHeight + .008f, 0));
            tray.home = t.TransformPoint(new Vector3(0, TopHeight + .016f, 0));
            tray.holder = kit.Group("Waste item", t, Vector3.zero);
            tray.holder.position = tray.home;
            // Shown larger than life on the tray, so it is easy to tell what it is from the practice view.
            tray.holder.localScale = Vector3.one * ItemScale;
            tray.grip = tray.holder.gameObject.AddComponent<BoxCollider>();
            tray.grip.center = new Vector3(0, .03f, 0);
            tray.grip.size = new Vector3(.2f, .07f, .15f);
            tray.itemKit = kit;
            area = new Bounds(t.TransformPoint(new Vector3(0, TopHeight * .5f, 0)), new Vector3(.55f, TopHeight + .1f, .55f));
            return tray;
        }

        public void BeginDrag(Ray ray, Camera view)
        {
            Dragging = true;
            grip.enabled = false;
            dragPlane = new Plane(-view.transform.forward, holder.position);
            grabOffset = dragPlane.Raycast(ray, out float enter) ? ray.GetPoint(enter) - holder.position : Vector3.zero;
        }

        public void DragTo(Ray ray)
        {
            if (!Dragging || !dragPlane.Raycast(ray, out float enter)) return;
            var position = ray.GetPoint(enter) - grabOffset;
            position.y = Mathf.Max(position.y, floor + .05f);
            holder.position = position;
        }

        // Ends the drag: the container the item was dropped on, if any.
        public WasteBin? EndDrag(Ray ray)
        {
            if (!Dragging) return null;
            Dragging = false;
            grip.enabled = true;
            if (Physics.Raycast(ray, out var hit, 100f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
            {
                var control = DeviceControl.Find(hit.transform);
                var bin = control != null ? WasteItems.BinFor(control.Action) : null;
                if (bin != null) return bin;
            }
            // Otherwise the container whose opening is nearest to the pointer's line of sight.
            WasteBin? nearest = null;
            float best = .2f;
            foreach (WasteBin kind in System.Enum.GetValues(typeof(WasteBin)))
            {
                var mouth = bins.Mouth(kind);
                float distance = Vector3.Cross(ray.direction.normalized, mouth - ray.origin).magnitude;
                if (distance < best) { best = distance; nearest = kind; }
            }
            return nearest;
        }

        public void CancelDrag()
        {
            Dragging = false;
            if (grip != null) grip.enabled = true;
        }

        void Update()
        {
            if (rig == null || rig.Session == null) return;
            var current = Current?.Id;
            if (current != shown)
            {
                if (shownItem != null) shownItem.SetActive(false);
                shown = current;
                shownItem = null;
                if (current != null)
                {
                    if (!items.TryGetValue(current, out shownItem))
                    {
                        shownItem = WasteItemProps.Build(itemKit, holder, current);
                        items.Add(current, shownItem);
                    }
                    shownItem.SetActive(true);
                }
                if (!Dragging) holder.position = home;
            }
            if (grip.enabled != (current != null && !Dragging)) grip.enabled = current != null && !Dragging;
            if (!Dragging) holder.position = Vector3.Lerp(holder.position, home, 1 - Mathf.Exp(-12 * Time.unscaledDeltaTime));
            // Turns slowly on the tray while it waits, so its shape reads from every side.
            if (shownItem != null) shownItem.transform.localRotation = Dragging ? shownItem.transform.localRotation
                : Quaternion.Euler(0, Mathf.Sin(Time.unscaledTime * .6f) * 35f, 0);
        }

        void OnDestroy() { foreach (var item in owned.Distinct()) if (item != null) Destroy(item); }
    }

    // A training arm on a wall armrest below the blood pressure unit, for wrapping the cuff.
    internal static class TrainingArm
    {
        internal static Bounds Create(Transform room, Material template, List<Object> owned, BloodPressureVisual unit, float floorY)
        {
            var device = unit.transform;
            var front = Vector3.ProjectOnPlane(device.forward, Vector3.up).normalized;
            var origin = device.position + front * .22f;
            origin.y = floorY + 1.0f;
            var kit = new PartKit(template, owned);
            var t = kit.Group("Training arm", room, Vector3.zero);
            t.SetPositionAndRotation(origin, Quaternion.LookRotation(front, Vector3.up));
            var vinyl = kit.Lit(new Color(.24f, .3f, .36f), .7f, "Armrest vinyl");
            var metal = kit.Lit(new Color(.72f, .74f, .76f), .3f, "Armrest bracket");
            var skin = kit.Lit(new Color(.86f, .71f, .6f), .65f, "Training arm skin");
            var end = kit.Lit(new Color(.55f, .57f, .6f), .5f, "Training arm end");
            kit.Box("Armrest pad", t, new Vector3(.66f, .05f, .2f), .02f, vinyl, Vector3.zero);
            foreach (float x in new[] { -.25f, .25f })
                kit.Box("Armrest bracket", t, new Vector3(.03f, .04f, .24f), .004f, metal, new Vector3(x, -.045f, -.1f));
            float y = .025f + .042f;
            // The shoulder end is on the device's left-hand side (local +X), the hand on the right.
            kit.Cylinder("Upper arm", t, .042f, .27f, skin, new Vector3(.17f, y, 0), PartKit.AlongX);
            kit.Cylinder("Arm end cap", t, .044f, .01f, end, new Vector3(.305f, y, 0), PartKit.AlongX);
            kit.Sphere("Elbow", t, .042f, skin, new Vector3(.035f, y, 0));
            kit.Part("Forearm", t, ProceduralMesh.Lathe(new[] { new Vector2(0, -.12f), new Vector2(.04f, -.12f), new Vector2(.04f, -.12f),
                new Vector2(.029f, .12f), new Vector2(.029f, .12f), new Vector2(0, .12f) }, 24), skin, new Vector3(-.085f, y - .006f, 0), PartKit.AlongX);
            kit.Box("Hand", t, new Vector3(.09f, .026f, .07f), .012f, skin, new Vector3(-.25f, y - .014f, 0));
            unit.PlaceArm(t.TransformPoint(new Vector3(.17f, y, 0)), t.right, .042f);
            var bounds = new Bounds(origin, Vector3.zero);
            foreach (float x in new[] { -.34f, .34f })
                foreach (float z in new[] { -.12f, .12f })
                    foreach (float h in new[] { -.07f, .12f })
                        bounds.Encapsulate(t.TransformPoint(new Vector3(x, h, z)));
            return bounds;
        }
    }
}
