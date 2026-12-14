using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Moves the cockpit's controls. Every pose is kept in the airframe's frame, so a control stands right under any
    // parent; only the control's own node moves, never the fixed part (plate, slot, scale, boot, bushing) beside it.
    sealed class CockpitControls
    {
        // How far a control is from its model pose: a move and a turn, both in the airframe's frame.
        struct Delta
        {
            public Vector3 Move;
            public Quaternion Turn;
            public Delta(Vector3 move, Quaternion turn) { Move = move; Turn = turn; }
            public static readonly Delta None = new Delta(Vector3.zero, Quaternion.identity);
            public static Delta Lerp(Delta a, Delta b, float t) => new Delta(Vector3.Lerp(a.Move, b.Move, t), Quaternion.Slerp(a.Turn, b.Turn, t));
        }
        readonly struct Step
        {
            public readonly float Seconds;
            public readonly Delta To;
            public Step(float seconds, Delta to) { Seconds = seconds; To = to; }
        }
        sealed class Part
        {
            public Transform Node;
            public Vector3 Position;
            public Quaternion Rotation;
        }
        sealed class Control
        {
            public readonly List<Part> Parts = new List<Part>();
            public Delta Cold = Delta.None, Current = Delta.None, From = Delta.None;
            public Step[] Steps;
            public int Index;
            public float StepStart;
        }

        const float Quick = .45f;
        readonly Transform airframe;
        readonly Vector3 forward, up, right;
        readonly Dictionary<string, Control> controls = new Dictionary<string, Control>();
        readonly Dictionary<EquipmentAction, (string Control, Step[] Steps)> plans = new Dictionary<EquipmentAction, (string, Step[])>();

        public bool Animating => controls.Values.Any(c => c.Steps != null);

        public CockpitControls(Transform airframe, IReadOnlyDictionary<string, Transform> nodes, Vector3 forward, Vector3 up, Vector3 right)
        {
            this.airframe = airframe; this.forward = forward; this.up = up; this.right = right;
            foreach (var name in CockpitChecklist.Controls)
            {
                if (!nodes.TryGetValue(name, out var node)) continue;
                var control = new Control();
                control.Parts.Add(Capture(node));
                if (name == "Yoke_Left" && nodes.TryGetValue("Yoke_Right", out var other)) control.Parts.Add(Capture(other));
                controls[name] = control;
            }
            Plan(nodes);
        }

        Part Capture(Transform node) => new Part
        {
            Node = node, Position = airframe.InverseTransformPoint(node.position), Rotation = Quaternion.Inverse(airframe.rotation) * node.rotation,
        };

        // A vector or an axis given in the world, in the airframe's frame.
        Vector3 Local(Vector3 world) => airframe.InverseTransformVector(world);
        // A turn of `degrees` clockwise as the pilot sees it (the pilot looks along `forward`; a positive turn about
        // an axis is clockwise for a viewer the axis points at).
        Quaternion Clockwise(float degrees) => Quaternion.AngleAxis(degrees, airframe.InverseTransformDirection(-forward));
        Quaternion Turn(float degrees, Vector3 worldAxis) => Quaternion.AngleAxis(degrees, airframe.InverseTransformDirection(worldAxis));
        static Step[] Once(Delta to, float seconds = Quick) => new[] { new Step(seconds, to) };

        void Plan(IReadOnlyDictionary<string, Transform> nodes)
        {
            var toPilot = -forward;
            void Cold(string name, Delta cold) { if (controls.TryGetValue(name, out var c)) c.Cold = cold; }
            void On(EquipmentAction action, string name, params Step[] steps) { if (controls.ContainsKey(name)) plans[action] = (name, steps); }

            On(EquipmentAction.SetParkingBrake, "ParkingBrake", Once(new Delta(Local(toPilot * .04f), Quaternion.identity)));
            On(EquipmentAction.ReleaseParkingBrake, "ParkingBrake", Once(Delta.None));

            // The master switch starts off, its top tipped toward the pilot; on is the model's pose.
            float tip = Vector3.Dot(Quaternion.AngleAxis(16f, right) * up, forward) > 0 ? -16f : 16f;
            Cold("MasterSwitch", new Delta(Vector3.zero, Turn(tip, right)));
            On(EquipmentAction.MasterOn, "MasterSwitch", Once(Delta.None));

            // The fuel lever starts a quarter turn about the plate's normal, its tip to the pilot's left.
            if (nodes.TryGetValue("FuelSelector", out var fuel))
            {
                var normal = nodes.TryGetValue("FuelSelector_plate", out var plate) ? ThinnestAxis(plate) : up;
                float quarter = 90f;
                if (CockpitGauges.Farthest(fuel, out var arm))
                    quarter = Vector3.Dot(Quaternion.AngleAxis(90f, normal) * arm, right) < Vector3.Dot(Quaternion.AngleAxis(-90f, normal) * arm, right) ? 90f : -90f;
                Cold("FuelSelector", new Delta(Vector3.zero, Turn(quarter, normal)));
            }
            On(EquipmentAction.FuelBoth, "FuelSelector", Once(Delta.None));

            // Mixture, carb heat and throttle start out and go in by 0.6 of their own depth.
            foreach (var (action, name) in new[] { (EquipmentAction.MixtureRich, "Mixture"), (EquipmentAction.CarbHeatCold, "CarbHeat"), (EquipmentAction.FullThrottle, "Throttle") })
                if (controls.TryGetValue(name, out var knob))
                    On(action, name, Once(new Delta(Local(forward * Extent(BoundsOf(knob), toPilot) * .6f), Quaternion.identity)));

            // The key goes to START, waits, and falls back to BOTH.
            On(EquipmentAction.StartEngine, "IgnitionKey",
                new Step(.35f, new Delta(Vector3.zero, Clockwise(90))), new Step(.6f, new Delta(Vector3.zero, Clockwise(90))),
                new Step(.3f, new Delta(Vector3.zero, Clockwise(60))));

            // The flap lever starts at UP, 6 mm under the top of its slot, and drops a quarter of the slot's height.
            if (controls.TryGetValue("FlapSwitch", out var flap))
            {
                float drop = .01f, startUp = 0f;
                if (nodes.TryGetValue("FlapSwitch_slot", out var slot))
                {
                    var slotBounds = BoundsOf(slot);
                    float height = Extent(slotBounds, up);
                    float top = Vector3.Dot(slotBounds.center, up) + height / 2;
                    startUp = top - .006f - Vector3.Dot(BoundsOf(flap).center, up);
                    drop = height / 4;
                }
                var raised = Local(up * startUp);
                Cold("FlapSwitch", new Delta(raised, Quaternion.identity));
                On(EquipmentAction.FlapsTakeoff, "FlapSwitch", Once(new Delta(Local(up * (startUp - drop)), Quaternion.identity)));
            }

            float trim = Vector3.Dot(Quaternion.AngleAxis(40f, right) * up, forward) > 0 ? 40f : -40f;
            On(EquipmentAction.TrimTakeoff, "TrimWheel", Once(new Delta(Vector3.zero, Turn(trim, right))));

            // The control check: pull in and out, then roll each way, 1.6 s in all. The pull stays.
            Delta Move(float metres) => new Delta(Local(toPilot * metres), Quaternion.identity);
            Delta Roll(float degrees) => new Delta(Vector3.zero, Clockwise(degrees));
            On(EquipmentAction.CheckControls, "Yoke_Left",
                new Step(.2f, Move(.04f)), new Step(.4f, Move(-.04f)), new Step(.2f, Delta.None),
                new Step(.2f, Roll(-20)), new Step(.4f, Roll(20)), new Step(.2f, Delta.None));
            On(EquipmentAction.PullYoke, "Yoke_Left", Once(Move(.05f), .6f));
        }

        // The world direction of the thinnest side of the part's mesh box.
        static Vector3 ThinnestAxis(Transform part)
        {
            var filter = part.GetComponent<MeshFilter>() ?? part.GetComponentInChildren<MeshFilter>(true);
            if (filter == null || filter.sharedMesh == null) return Vector3.up;
            var size = filter.sharedMesh.bounds.size;
            var axis = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
            return filter.transform.TransformDirection(axis).normalized;
        }

        // How long the box is along a direction.
        static float Extent(Bounds bounds, Vector3 direction) =>
            2f * (Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.y) * bounds.extents.y + Mathf.Abs(direction.z) * bounds.extents.z);

        static Bounds BoundsOf(params Transform[] nodes)
        {
            var renderers = nodes.SelectMany(n => n.GetComponentsInChildren<Renderer>()).ToList();
            if (renderers.Count == 0) return new Bounds(nodes[0].position, Vector3.zero);
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }
        Bounds BoundsOf(Control control) => BoundsOf(control.Parts.Select(p => p.Node).ToArray());

        // The renderers of the control (the left yoke's include the right one's); an empty box for a name that is none.
        public Bounds ControlBounds(string control)
        {
            control = CockpitChecklist.ControlFor(control);
            return control != null && controls.TryGetValue(control, out var c) ? BoundsOf(c) : default;
        }

        // The control has a node in this scene.
        public bool Has(string control)
        {
            control = CockpitChecklist.ControlFor(control);
            return control != null && controls.ContainsKey(control);
        }

        // How wide the yoke's grip spot is: a hand's width, about the size of the master switch's plate or the brake handle.
        const float GripSize = .06f;

        // The box a ring is drawn around: the control's own box, except the yoke: a hand-sized spot at the middle of the
        // upper half of the pilot's (left) half, where the horns are, not the whole wheel and not the other seat's half.
        public Bounds RingBounds(string control)
        {
            control = CockpitChecklist.ControlFor(control);
            if (control == null || !controls.TryGetValue(control, out var c)) return default;
            if (control != "Yoke_Left") return BoundsOf(c);
            var box = BoundsOf(c.Parts[0].Node);
            var centre = new Vector3(box.center.x, box.center.y + box.extents.y / 2, box.center.z);
            return new Bounds(centre, Vector3.Min(new Vector3(box.size.x, box.extents.y, box.size.z), Vector3.one * GripSize));
        }

        public bool IsMoving(string control)
        {
            control = CockpitChecklist.ControlFor(control);
            return control != null && controls.TryGetValue(control, out var c) && c.Steps != null;
        }

        // Starts the motion an action means; actions with no motion are ignored.
        public void Perform(EquipmentAction action, float now)
        {
            if (!plans.TryGetValue(action, out var plan)) return;
            var control = controls[plan.Control];
            control.From = control.Current; control.Steps = plan.Steps; control.Index = 0; control.StepStart = now;
        }

        // Every control at its cold pose at once.
        public void ColdStart()
        {
            foreach (var control in controls.Values)
            {
                control.Steps = null; control.Current = control.Cold; Apply(control);
            }
        }

        public void Tick(float now)
        {
            foreach (var control in controls.Values)
            {
                if (control.Steps == null) continue;
                while (control.Steps != null)
                {
                    var step = control.Steps[control.Index];
                    float t = Mathf.Max(0f, (now - control.StepStart) / step.Seconds);
                    if (t < 1f)
                    {
                        // Ease-out.
                        control.Current = Delta.Lerp(control.From, step.To, 1f - (1f - t) * (1f - t));
                        break;
                    }
                    control.From = control.Current = step.To;
                    control.StepStart += step.Seconds;
                    if (++control.Index >= control.Steps.Length) control.Steps = null;
                }
                Apply(control);
            }
        }

        void Apply(Control control)
        {
            foreach (var part in control.Parts)
                part.Node.SetPositionAndRotation(airframe.TransformPoint(part.Position + control.Current.Move),
                    airframe.rotation * (control.Current.Turn * part.Rotation));
        }
    }
}
