using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed class EquipmentTarget : MonoBehaviour { public string EquipmentId { get; internal set; } }
    public sealed class BedHandsetKey : MonoBehaviour { public EquipmentAction Action { get; internal set; } }
    public sealed class EquipmentRig : MonoBehaviour
    {
        sealed class Binding
        {
            public EquipmentDefinition Definition;
            public Transform Motion, Auxiliary;
            public Quaternion Rotation;
            public Vector3 AuxiliaryPosition;
            public EquipmentDisplay Display;
            public Renderer Indicator;
            public Material IndicatorMaterial;
            public float CallSince = -1;
            public float DoorSwing = -95;
            public BedDetail Bed;
            public EquipmentVisual Visual;
            public BenchDetail Bench;
        }
        readonly Dictionary<string, Binding> bindings = new Dictionary<string, Binding>(StringComparer.Ordinal);
        public EquipmentSession Session { get; private set; }
        public IReadOnlyList<EquipmentDefinition> Definitions { get; private set; }
        // The single-device training room: bed controls are hands-on and the bed starts unprepared.
        public bool Practice { get; private set; }
        public static EquipmentRig Create(GameObject root, List<EquipmentDefinition> definitions, IReadOnlyDictionary<string, Transform> nodes, bool practice = false)
        {
            var rig = root.AddComponent<EquipmentRig>();
            rig.Practice = practice;
            rig.Definitions = definitions.AsReadOnly();
            foreach (var d in definitions) rig.Bind(d, nodes);
            rig.Session = new EquipmentSession(definitions, practice);
            rig.StepVisuals(1);
            EquipmentAudio.Create(rig);
            return rig;
        }
        // A library device added while the room is open; its definition is already in the room's list.
        internal void Add(EquipmentDefinition d, Transform device)
        {
            Bind(d, new Dictionary<string, Transform>(StringComparer.Ordinal) { [d.nodeName] = device });
            Session.Add(d);
        }
        internal void Remove(string id)
        {
            if (bindings.TryGetValue(id, out var b) && b.IndicatorMaterial != null) Destroy(b.IndicatorMaterial);
            bindings.Remove(id);
            Session.Remove(id);
        }
        void Bind(EquipmentDefinition d, IReadOnlyDictionary<string, Transform> nodes)
        {
            Transform Node(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                if (!nodes.TryGetValue(name, out var node)) throw new InvalidDataException("Missing or ambiguous equipment part: " + name);
                return node;
            }
            var target = Node(d.nodeName).gameObject.AddComponent<EquipmentTarget>(); target.EquipmentId = d.id;
            // A part is looked up in its own device first: two devices of a kind share part names.
            Transform Part(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                var inside = target.GetComponentsInChildren<Transform>(true).Where(t => t.name == name).Take(2).ToArray();
                return inside.Length == 1 ? inside[0] : Node(name);
            }
            if (d.kind == "bed")
            {
                // Older and imported beds can still use the inspector without a handset.
                BindHandsetKey(target.transform.Find("NR_Bed_Controls/NR_Bed_Raise"), EquipmentAction.RaiseBackrest);
                BindHandsetKey(target.transform.Find("NR_Bed_Controls/NR_Bed_Lower"), EquipmentAction.LowerBackrest);
            }
            if (d.kind == "pump")
            {
                PumpDetail.Apply(target.transform);
                PumpKey.BindAll(target.transform);
            }
            if (d.kind == "monitor") MonitorKeys.BindAll(target.transform);
            var motion = Part(d.motionNode); var auxiliary = Part(d.auxiliaryNode);
            var b = new Binding { Definition = d, Motion = motion, Auxiliary = auxiliary,
                Rotation = motion != null ? motion.localRotation : Quaternion.identity,
                AuxiliaryPosition = auxiliary != null ? auxiliary.localPosition : Vector3.zero };
            if (d.kind == "bed") b.Bed = BedDetail.Create(target.transform, auxiliary, Practice);
            b.Visual = target.GetComponent<EquipmentVisual>();
            if (d.kind != "bed" && motion != null) b.DoorSwing = OutwardSwing(target.transform, motion, 95);
            if (!string.IsNullOrEmpty(d.screenNode)) b.Display = EquipmentDisplay.Create(Part(d.screenNode).gameObject, d.kind);
            if (d.kind == "call" && auxiliary != null)
            {
                b.Indicator = auxiliary.GetComponent<Renderer>();
                b.IndicatorMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Nurse-call indicator" };
                b.Indicator.sharedMaterial = b.IndicatorMaterial;
            }
            if (BenchDevices.Is(d.kind)) b.Bench = BenchDetail.Create(target.transform, d.kind);
            bindings.Add(d.id, b);
        }        static void BindHandsetKey(Transform key, EquipmentAction action)
        {
            if (key != null) key.gameObject.AddComponent<BedHandsetKey>().Action = action;
        }
        public string FindEquipment(Transform node)
        {
            var target = node != null ? node.GetComponentInParent<EquipmentTarget>() : null;
            return target != null ? target.EquipmentId : null;
        }
        // Direct use of a physical part: the pump door and keys, the monitor's touch screen, the call unit or the bed's side rail.
        public EquipmentAction? SurfaceAction(Transform hit, string id)
        {
            if (hit == null || id == null || !bindings.TryGetValue(id, out var b)) return null;
            var s = Session.Read(id);
            switch (b.Definition.kind)
            {
                case "pump":
                    var key = PumpKey.Find(hit);
                    if (key != null)
                    {
                        switch (key.Role)
                        {
                            case PumpKeyRole.IncreaseRate: return EquipmentAction.IncreaseRate;
                            case PumpKeyRole.DecreaseRate: return EquipmentAction.DecreaseRate;
                            case PumpKeyRole.Power: return EquipmentAction.TogglePower;
                            // Start only starts and pause only pauses, like the real keys.
                            case PumpKeyRole.Start: return s.Running ? (EquipmentAction?)null : EquipmentAction.ToggleRun;
                            default: return s.Running ? EquipmentAction.ToggleRun : (EquipmentAction?)null;
                        }
                    }
                    return b.Motion != null && hit.IsChildOf(b.Motion) ? EquipmentAction.ToggleDoor : (EquipmentAction?)null;
                case "monitor":
                    // The keys under the screen; touching the screen also silences an alarm.
                    var monitorKey = DeviceControl.Find(hit);
                    if (monitorKey != null) return monitorKey.Action;
                    return b.Display != null && hit.IsChildOf(b.Display.transform) && s.Alarm != null && !s.AlarmSilenced
                        ? EquipmentAction.SilenceAlarm : (EquipmentAction?)null;
                case "call":
                    return s.CallActive ? EquipmentAction.Acknowledge : (EquipmentAction?)null;
                case "bed":
                    // Training-room controls: brake pedals, bed-height keys and the curtain.
                    var control = BedControl.Find(hit);
                    if (control != null) return control.Action;
                    // Pressing the movable side rail lowers it, pressing it again raises it.
                    return b.Auxiliary != null && hit.IsChildOf(b.Auxiliary) ? EquipmentAction.ToggleRail : (EquipmentAction?)null;
                case "oxygen":
                    // While the flowmeter rests in its holder, any part of it picks it up.
                    var meter = hit.GetComponentsInParent<DeviceControl>().FirstOrDefault(c => c.Action == EquipmentAction.ToggleFlowmeter);
                    if (meter != null && !s.FlowmeterConnected) return EquipmentAction.ToggleFlowmeter;
                    return DeviceControl.Find(hit)?.Action;
                case "hygiene":
                case "waste":
                case "bp":
                case BenchDevices.Supply:
                case BenchDevices.Scope:
                    // Runtime-built devices: the flowmeter, the hand-rub lever, a container or the cuff.
                    return DeviceControl.Find(hit)?.Action;
                default:
                    return null;
            }
        }
        // True while a bed backrest or rail is still travelling, so the motor can be heard.
        public bool MotorMoving { get; private set; }
        // A hinged door opens away from the device body: of the two swing directions, use the
        // one that moves the door's centre farther from the rest of the device.
        static float OutwardSwing(Transform device, Transform door, float degrees)
        {
            // Mesh bounds, not renderer bounds: the training room is still inactive while it is bound.
            var meshes = device.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            var doorParts = meshes.Where(f => f.transform.IsChildOf(door)).ToArray();
            var body = meshes.Where(f => !f.transform.IsChildOf(door)).ToArray();
            if (doorParts.Length == 0 || body.Length == 0) return -degrees;
            Bounds Union(MeshFilter[] parts)
            {
                Bounds? bounds = null;
                foreach (var part in parts)
                {
                    var local = part.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = part.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                        if (bounds is Bounds b) { b.Encapsulate(corner); bounds = b; } else bounds = new Bounds(corner, Vector3.zero);
                    }
                }
                return bounds.Value;
            }
            var centre = Union(doorParts).center - door.position;
            var bodyCentre = Union(body).center;
            float Distance(float angle) =>
                Vector3.Distance(door.position + door.rotation * Quaternion.Euler(0, angle, 0) * Quaternion.Inverse(door.rotation) * centre, bodyCentre);
            return Distance(degrees) >= Distance(-degrees) ? degrees : -degrees;
        }

        public void StepVisuals(float dt)
        {
            if (Session == null) return;
            bool motorMoving = false;
            foreach (var b in bindings.Values)
            {
                var s = Session.Read(b.Definition.id);
                bool bed = b.Definition.kind == "bed";
                if (b.Motion != null)
                {
                    var offset = bed ? Quaternion.Euler(s.BackrestDegrees, 0, 0) : Quaternion.Euler(0, s.DoorOpen ? b.DoorSwing : 0, 0);
                    var target = b.Rotation * offset;
                    if (bed && Quaternion.Angle(b.Motion.localRotation, target) > .05f) motorMoving = true;
                    b.Motion.localRotation = Quaternion.RotateTowards(b.Motion.localRotation, target, 110 * Mathf.Max(0, dt));
                }
                if (bed && b.Bed != null && b.Bed.Step(s, dt)) motorMoving = true;
                if (bed && b.Auxiliary != null)
                {
                    // The rail rides on the lifting frame.
                    var target = b.AuxiliaryPosition + Vector3.up * (b.Bed != null ? b.Bed.Lift : 0) + Vector3.down * (s.RailLowered ? .31f : 0);
                    if ((b.Auxiliary.localPosition - target).sqrMagnitude > 1e-8f) motorMoving = true;
                    b.Auxiliary.localPosition = Vector3.MoveTowards(b.Auxiliary.localPosition, target, Mathf.Max(0, dt));
                }
                if (b.Visual != null) b.Visual.Step(s, dt);
                if (b.Bench != null) b.Bench.Step(s);
                if (b.Display != null) b.Display.SetState(s);
                if (b.Indicator != null)
                {
                    // An active call flashes, starting lit, so it is noticed across the room.
                    if (!s.CallActive) b.CallSince = -1;
                    else if (b.CallSince < 0) b.CallSince = Time.unscaledTime;
                    bool lit = s.CallActive && Mathf.Repeat(Time.unscaledTime - b.CallSince, 1f) < .65f;
                    var color = lit ? new Color(1, .44f, .05f) : s.CallActive ? new Color(.35f, .16f, .03f) : new Color(.04f, .3f, .4f);
                    b.IndicatorMaterial.SetColor("_BaseColor", color);
                }
            }
            MotorMoving = motorMoving;
        }
        void Update() => StepVisuals(Time.unscaledDeltaTime);
        void OnDestroy() { foreach (var b in bindings.Values) if (b.IndicatorMaterial != null) Destroy(b.IndicatorMaterial); }
    }
}
