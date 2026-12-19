using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Binds the nodes of a recognized cockpit scene: the controls move when the checklist session says so, the needles
    // show what the flight reports, and a click can be traced to a control. It lives on the environment root and exists
    // only for a scene the node names recognize (CockpitRecognition); every other scene has none.
    public sealed class CockpitRig : MonoBehaviour
    {
        // The airframe's box grown by 0.5 m on every side (Bounds.Expand adds to the whole size).
        const float AircraftMargin = 1f;
        const string Yoke = "Yoke_Left";
        CockpitControls controls;
        CockpitGauges gauges;
        CockpitDialPainter dials;
        // A test hook: called inside the painter once a first picture is on, to make it fail.
        internal static Action DialFault;
        // A test hook: called first inside the binding, to make it fail.
        internal static Action BindFault;
        readonly List<Transform> aircraft = new List<Transform>();
        Vector3 localForward, localUp, localRight, localEye;

        public EquipmentSession Session { get; private set; }
        public Transform Airframe { get; private set; }
        // The airframe and the roots lying wholly inside it: the cabin, the panel, the controls and their fixed parts,
        // not the airfield, the hangar or a runway mark that merely has its centre there.
        public IReadOnlyList<Transform> AircraftRoots => aircraft;
        // World axes and the pilot's eye, kept in the rig's local space so they follow a moved or turned device.
        public Vector3 Forward => transform.TransformDirection(localForward);
        public Vector3 Up => transform.TransformDirection(localUp);
        public Vector3 Right => transform.TransformDirection(localRight);
        public Vector3 Eye => transform.TransformPoint(localEye);
        public bool HasNeedles => gauges.HasNeedles;
        public bool Animating => controls.Animating;
        // The face Studio drew for the gauge (null for a gauge it does not draw) and how long the drawing took.
        public Texture2D DialFaceOf(string gauge) => dials?.FaceOf(gauge);
        public double DialPaintMilliseconds => dials != null ? dials.Milliseconds : 0;

        // True when the node names say the scene is the cockpit (CockpitRecognition).
        public static bool Recognizes(LoadedScene scene) => Recognizes(scene, out _, out _);
        static bool Recognizes(LoadedScene scene, out Transform airframe, out List<Transform> roots)
        {
            airframe = null; roots = null;
            if (scene == null) return false;
            if (scene.Nodes.TryGetValue("Airframe", out airframe) && airframe.parent != null && IsCockpit(airframe, out roots))
                return true;
            if (scene.Root != null)
                foreach (var marker in scene.Root.GetComponentsInChildren<LibraryDeviceMarker>(true))
                {
                    if (marker.Item == null || !marker.Item.WholeModel) continue;
                    var found = marker.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Airframe" && t.parent != null);
                    if (found != null && IsCockpit(found, out roots)) { airframe = found; return true; }
                }
            airframe = null; roots = null;
            return false;
        }

        static bool IsCockpit(Transform airframe, out List<Transform> roots)
        {
            roots = airframe.parent.Cast<Transform>().ToList();
            var below = roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true).Where(t => t != r)).Select(t => t.name);
            return CockpitRecognition.Recognize(roots.Select(r => r.name), below);
        }

        // Null unless the scene is a cockpit. Ends with the cold start: needles at their start values.
        public static CockpitRig TryCreate(LoadedScene scene)
        {
            if (!Recognizes(scene, out var airframe, out var roots)) return null;
            var environment = airframe.parent;
            // The first node of a name; a node deep in the model may repeat one.
            var nodes = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var node in environment.GetComponentsInChildren<Transform>(true))
                if (node != environment && !nodes.ContainsKey(node.name)) nodes.Add(node.name, node);
            if (!nodes.TryGetValue("Yoke_Left", out var yoke) || yoke.GetComponentInChildren<Renderer>(true) == null) return null;
            var rig = environment.gameObject.AddComponent<CockpitRig>();
            // An unusual cockpit must not stop the scene from opening: without the lesson it is a plain model.
            try
            {
                BindFault?.Invoke();
                rig.Bind(airframe, roots, nodes, yoke);
                rig.ColdStart();
            }
            catch (Exception problem)
            {
                Debug.LogError("Cockpit binding failed, the scene opens without the lesson: " + problem);
                rig.enabled = false;
                UnityEngine.Object.Destroy(rig);
                return null;
            }
            return rig;
        }

        void Bind(Transform airframe, List<Transform> roots, IReadOnlyDictionary<string, Transform> nodes, Transform yoke)
        {
            Airframe = airframe;
            var up = Vector3.up;
            // The column reaches toward the pilot: from the middle of its box to its origin is forward.
            var toNose = yoke.position - BoxOf(yoke).center;
            toNose.y = 0;
            if (toNose.sqrMagnitude < 1e-8f) toNose = Vector3.ProjectOnPlane(airframe.forward, up);
            var forward = toNose.sqrMagnitude < 1e-8f ? Vector3.forward : toNose.normalized;
            var right = Vector3.Cross(up, forward);
            var eye = yoke.position - forward * .79f + up * .43f;
            localForward = transform.InverseTransformDirection(forward);
            localUp = transform.InverseTransformDirection(up);
            localRight = transform.InverseTransformDirection(right);
            localEye = transform.InverseTransformPoint(eye);

            aircraft.Add(airframe);
            var hull = BoxOf(airframe);
            hull.Expand(AircraftMargin);
            foreach (var root in roots)
            {
                if (root == airframe || root.GetComponentInChildren<Renderer>(true) == null) continue;
                var box = BoxOf(root);
                if (hull.Contains(box.min) && hull.Contains(box.max)) aircraft.Add(root);
            }

            controls = new CockpitControls(airframe, nodes, forward, up, right);
            gauges = new CockpitGauges(airframe, transform, nodes, eye, up);
            // The drawing is cosmetic: whatever it does, the cockpit binds (and the painter undoes its own work).
            try { dials = new CockpitDialPainter(nodes, eye, up, DialFault); }
            catch (Exception problem) { Debug.LogError("Cockpit dial faces failed, the model's own faces stay: " + problem); dials = null; }
            if (dials != null && !dials.Failed) Debug.Log("Cockpit dial faces drawn in " + dials.Milliseconds.ToString("0") + " ms");
            Session = new EquipmentSession(new[] { CockpitChecklist.Definition() });
            Session.Performed += OnPerformed;
        }

        static Bounds BoxOf(Transform node)
        {
            var renderers = node.GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds(node.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (i == 0) bounds = renderers[0].bounds; else bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
        }

        void OnPerformed(EquipmentEvent e)
        {
            if (e.EquipmentId != CockpitChecklist.EquipmentId) return;
            if (e.Action == EquipmentAction.Reset)
            {
                controls.ColdStart();
                gauges.SetLights(false);
                return;
            }
            controls.Perform(e.Action, Time.unscaledTime);
            if (e.Action == EquipmentAction.MasterOn) gauges.SetLights(true);
        }

        void Update() => controls.Tick(Time.unscaledTime);

        void OnDestroy()
        {
            if (Session != null) Session.Performed -= OnPerformed;
            gauges?.Release();
            dials?.Release();
        }

        // The control's motion is still running.
        public bool IsMoving(string control) => controls.IsMoving(control);

        // The renderers of the control (Yoke_Left includes Yoke_Right).
        public Bounds ControlBounds(string control) => controls.ControlBounds(control);

        // The box the lesson's ring is drawn around.
        public Bounds RingBounds(string control) => controls.RingBounds(control);

        // The scene has a node for the control.
        public bool HasControl(string control) => controls.Has(control);

        // The control under the ray, else the one whose box centre is nearest the click within `tolerance` pixels
        // (`toStage` puts a world point on the stage, or null behind the camera); null when none. The yoke hides the
        // brake, the master switch and the carb heat from the pilot's eye, so a ray that meets a yoke picks the next
        // control it meets behind it, and the yoke only when the next thing behind is no control. No step comes into it.
        public string Pick(Ray ray, Vector2 click, Func<Vector3, Vector2?> toStage, float tolerance = 24f)
        {
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(ray, 5f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
            if (hits.Length > 0)
            {
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                var first = ControlOf(hits[0].transform);
                if (first == Yoke)
                {
                    for (int i = 1; i < hits.Length; i++)
                    {
                        var behind = ControlOf(hits[i].transform);
                        if (behind == Yoke) continue;
                        return behind ?? Yoke;
                    }
                    return Yoke;
                }
                if (first != null) return first;
            }
            string nearest = null;
            float best = tolerance;
            foreach (var control in CockpitChecklist.Controls)
            {
                // A control the scene has no node for has no box to point at.
                if (!controls.Has(control)) continue;
                var point = toStage(ControlBounds(control).center);
                if (!point.HasValue) continue;
                float distance = Vector2.Distance(point.Value, click);
                if (distance >= best) continue;
                best = distance; nearest = control;
            }
            return nearest;
        }

        // The control a hit part belongs to (itself, a fixed part of it, or a node above it), else null.
        string ControlOf(Transform part)
        {
            for (var node = part; node != null && node != transform; node = node.parent)
            {
                var control = CockpitChecklist.ControlFor(node.name) ?? CockpitRecognition.ControlOfPart(node.name);
                if (control != null) return control;
            }
            return null;
        }

        // The session back to its start, every control at its cold pose at once, the needles at their start values and
        // the panel lights dark.
        public void ColdStart()
        {
            Session.Execute(CockpitChecklist.EquipmentId, EquipmentAction.Reset, out _);
            controls.ColdStart();
            gauges.SetLights(false);
            Show(CockpitDials.Read(0, null));
        }

        public void Show(CockpitReadings readings)
        {
            gauges.Show(readings);
            dials?.Show(readings);
        }
    }
}
