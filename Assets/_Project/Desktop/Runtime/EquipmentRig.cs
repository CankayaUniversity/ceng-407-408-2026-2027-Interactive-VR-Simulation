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
        }
        readonly Dictionary<string, Binding> bindings = new Dictionary<string, Binding>(StringComparer.Ordinal);
        public EquipmentSession Session { get; private set; }
        public IReadOnlyList<EquipmentDefinition> Definitions { get; private set; }
        public static EquipmentRig Create(GameObject root, List<EquipmentDefinition> definitions, IReadOnlyDictionary<string, Transform> nodes)
        {
            var rig = root.AddComponent<EquipmentRig>();
            rig.Definitions = definitions.AsReadOnly();
            Transform Node(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                if (!nodes.TryGetValue(name, out var node)) throw new InvalidDataException("Missing or ambiguous equipment part: " + name);
                return node;
            }
            foreach (var d in definitions)
            {
                var target = Node(d.nodeName).gameObject.AddComponent<EquipmentTarget>(); target.EquipmentId = d.id;
                if (d.kind == "bed")
                {
                    // Older and imported beds can still use the inspector without a handset.
                    BindHandsetKey(target.transform.Find("NR_Bed_Controls/NR_Bed_Raise"), EquipmentAction.RaiseBackrest);
                    BindHandsetKey(target.transform.Find("NR_Bed_Controls/NR_Bed_Lower"), EquipmentAction.LowerBackrest);
                }
                if (d.kind == "pump") PumpKey.BindAll(target.transform);
                var motion = Node(d.motionNode); var auxiliary = Node(d.auxiliaryNode);
                var b = new Binding { Definition = d, Motion = motion, Auxiliary = auxiliary,
                    Rotation = motion != null ? motion.localRotation : Quaternion.identity,
                    AuxiliaryPosition = auxiliary != null ? auxiliary.localPosition : Vector3.zero };
                if (!string.IsNullOrEmpty(d.screenNode)) b.Display = EquipmentDisplay.Create(Node(d.screenNode).gameObject, d.kind);
                if (d.kind == "call" && auxiliary != null)
                {
                    b.Indicator = auxiliary.GetComponent<Renderer>();
                    b.IndicatorMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Nurse-call indicator" };
                    b.Indicator.sharedMaterial = b.IndicatorMaterial;
                }
                rig.bindings.Add(d.id, b);
            }
            rig.Session = new EquipmentSession(definitions);
            rig.StepVisuals(1);
            EquipmentAudio.Create(rig);
            return rig;
        }
        static void BindHandsetKey(Transform key, EquipmentAction action)
        {
            if (key != null) key.gameObject.AddComponent<BedHandsetKey>().Action = action;
        }
        public string FindEquipment(Transform node)
        {
            var target = node != null ? node.GetComponentInParent<EquipmentTarget>() : null;
            return target != null ? target.EquipmentId : null;
        }
        // Direct use of a physical part: the pump door and keys, the monitor's touch screen or the call unit.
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
                    return b.Display != null && hit.IsChildOf(b.Display.transform) && s.Alarm != null && !s.AlarmSilenced
                        ? EquipmentAction.SilenceAlarm : (EquipmentAction?)null;
                case "call":
                    return s.CallActive ? EquipmentAction.Acknowledge : (EquipmentAction?)null;
                default:
                    return null;
            }
        }
        // True while a bed backrest or rail is still travelling, so the motor can be heard.
        public bool MotorMoving { get; private set; }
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
                    var offset = bed ? Quaternion.Euler(s.BackrestDegrees, 0, 0) : Quaternion.Euler(0, s.DoorOpen ? -95 : 0, 0);
                    var target = b.Rotation * offset;
                    if (bed && Quaternion.Angle(b.Motion.localRotation, target) > .05f) motorMoving = true;
                    b.Motion.localRotation = Quaternion.RotateTowards(b.Motion.localRotation, target, 110 * Mathf.Max(0, dt));
                }
                if (bed && b.Auxiliary != null)
                {
                    var target = b.AuxiliaryPosition + Vector3.down * (s.RailLowered ? .31f : 0);
                    if ((b.Auxiliary.localPosition - target).sqrMagnitude > 1e-8f) motorMoving = true;
                    b.Auxiliary.localPosition = Vector3.MoveTowards(b.Auxiliary.localPosition, target, Mathf.Max(0, dt));
                }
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
