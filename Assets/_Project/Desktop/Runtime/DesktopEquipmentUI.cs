using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap
    {
        string selectedEquipment;
        Label equipmentBadge;
        VisualElement crosshair;
        readonly List<string> practiceHistory = new List<string>();
        const float SurfaceHotspotDistance = .5f;
        EquipmentRig boundEquipment;
        Bounds? handsetBounds;
        void ConfigureEnvironmentLighting(string environmentId)
        {
            bool nursing = environmentId == "nursing-skills-room";
            environmentLight.intensity = nursing ? .7f : 1.6f;
            RenderSettings.ambientLight = nursing ? new Color(.45f, .48f, .52f) : new Color(.5f, .53f, .6f);
        }
        void ClearEquipmentUI()
        {
            CloseLessonMenu();
            CloseExam();
            CloseTraining();
            if (boundEquipment != null) boundEquipment.Session.Performed -= OnEquipmentPerformed;
            boundEquipment = null; handsetBounds = null; selectedEquipment = null; practiceHistory.Clear();
            equipmentBadge?.RemoveFromHierarchy(); crosshair?.RemoveFromHierarchy(); equipmentBadge = null; crosshair = null;
        }
        void BindEquipmentUI()
        {
            ClearEquipmentUI(); boundEquipment = environment.Equipment;
            if (boundEquipment == null) return;
            if (environment.Nodes.TryGetValue("NR_Bed_Controls", out var handset))
            {
                // The handset is docked on the fixed footboard. Cache its full silhouette,
                // including the raised arrow faces, after the room transform is applied.
                foreach (var part in handset.GetComponentsInChildren<Renderer>())
                {
                    var bounds = handsetBounds ?? part.bounds;
                    bounds.Encapsulate(part.bounds);
                    handsetBounds = bounds;
                }
            }
            boundEquipment.Session.Performed += OnEquipmentPerformed;
            equipmentBadge = Label("Left-click or E to inspect equipment", "equipment-badge"); equipmentBadge.pickingMode = PickingMode.Ignore; stage.Add(equipmentBadge);
            crosshair = Box("equipment-crosshair"); crosshair.pickingMode = PickingMode.Ignore; stage.Add(crosshair);
        }
        void AddEquipmentTree()
        {
            if (environment?.Equipment == null) return;
            tree.Add(Label("Equipment", "section-title"));
            foreach (var d in environment.Equipment.Definitions)
                tree.Add(Button(d.title + "  ↗", () => OpenEquipment(d.id, true), "equipment-item"));
            tree.Add(Label("Saved views & hotspots", "section-title"));
        }
        void OpenEquipment(string id, bool frameEquipment = false, Vector3? inspectedPoint = null)
        {
            if (environment?.Equipment?.Session.Read(id) == null || busy || equipmentPractice != null) return;
            void Show()
            {
                if (!editing && activeExam == null && !CanControlRoomDevice(id))
                {
                    var spot = HotspotForEquipment(id, inspectedPoint);
                    if (spot != null) { ActivateHotspot(spot.id, moveToArea: false); return; }
                }
                selectedEquipment = id; selectedHotspot = selectedArea = null; RenderInspector();
            }
            if (frameEquipment)
            {
                var point = project.editor.hotspots.FirstOrDefault(p => EquipmentForHotspot(p) == id && project.editor.zones.Any(a => a.id == p.zoneId));
                var area = project.editor.zones.Find(a => a.id == point?.zoneId);
                if (area != null) { GoTo(area.camera, area.id, Show); return; }
            }
            navigationRevision++; navigation.CancelMove(); navigation.ReleasePointer();
            Show();
        }
        string EquipmentForHotspot(Hotspot spot) => environment?.Equipment != null && spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var node)
            ? environment.Equipment.FindEquipment(node) : null;

        bool CanControlRoomDevice(string id) => id != null &&
            (activeExam?.equipmentId == id || activeTraining?.equipmentId == id);

        Hotspot HotspotForEquipment(string id, Vector3? inspectedPoint)
        {
            return project.editor.hotspots.Where(spot => EquipmentForHotspot(spot) == id)
                .OrderByDescending(spot => spot.video != null)
                .ThenBy(spot => inspectedPoint.HasValue ? (HotspotWorldPosition(spot) - inspectedPoint.Value).sqrMagnitude : 0f)
                .FirstOrDefault();
        }

        Hotspot VideoAtSurface(RaycastHit hit)
        {
            if (activeExam != null || !hit.transform.IsChildOf(environment.Root.transform)) return null;
            bool Matches(Hotspot spot)
            {
                if (spot.video == null) return false;
                if (spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var node))
                    return hit.transform.IsChildOf(node);
                return (HotspotWorldPosition(spot) - hit.point).sqrMagnitude <= SurfaceHotspotDistance * SurfaceHotspotDistance;
            }
            return project.editor.hotspots.Where(Matches)
                .OrderBy(spot => (HotspotWorldPosition(spot) - hit.point).sqrMagnitude).FirstOrDefault();
        }

        void InspectEquipment(Ray ray, bool pressHandsetKey = false)
        {
            if (environment == null) return;
            var equipment = environment.Equipment;
            if (equipment == null && !project.editor.hotspots.Any(spot => spot.video != null)) return;
            if (Physics.Raycast(ray, out var hit, equipment == null ? 200f : 8f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
            {
                var id = equipment?.FindEquipment(hit.transform);
                if (pressHandsetKey && CanControlRoomDevice(id) && UseHandsetKey(equipment, hit, id)) return;
                if (id != null)
                {
                    // Equipped beds reveal their panel at the physical handset during an exam.
                    if (activeExam != null && id == activeExam.equipmentId)
                    {
                        var bed = hit.transform.GetComponentInParent<EquipmentTarget>().transform;
                        var handset = bed.Find("NR_Bed_Controls");
                        if (handset != null && !hit.transform.IsChildOf(handset)) return;
                    }
                    OpenEquipment(id, inspectedPoint: hit.point); return;
                }
                var video = VideoAtSurface(hit);
                if (video != null) { ActivateHotspot(video.id, moveToArea: false); return; }
            }
            if (activeExam == null) Message("Aim at equipment or select a numbered hotspot to inspect it.");
        }

        bool UseHandsetKey(EquipmentRig rig, RaycastHit hit, string id)
        {
            var key = hit.transform.GetComponentInParent<BedHandsetKey>();
            if (key == null) return false;
            bool accepted = rig.Session.Execute(id, key.Action, out var feedback);
            if (accepted && (equipmentPractice != null || selectedEquipment == id)) RenderInspector();
            Message(accepted ? "Backrest " + rig.Session.Read(id).BackrestDegrees + "°" : feedback);
            return true;
        }

        void UpdateEquipmentInput()
        {
            if (crosshair != null) crosshair.style.display = navigation.Captured ? DisplayStyle.Flex : DisplayStyle.None;
            if (equipmentBadge != null)
            {
                string hint = activeTraining != null ? "Left-click to use the handset  ·  E to inspect" : "Left-click or E to inspect equipment";
                if (equipmentBadge.text != hint) equipmentBadge.text = hint;
            }
            if (editing || busy || modal != null || videoOverlay != null || !navigation.Captured) return;

            bool clicked = Mouse.current?.leftButton.wasPressedThisFrame == true;
            bool inspect = Keyboard.current?.eKey.wasPressedThisFrame == true;
            if (clicked || inspect)
                InspectEquipment(navigation.View.ViewportPointToRay(new Vector3(.5f, .5f)), pressHandsetKey: clicked);
        }
        Vector3 HotspotWorldPosition(Hotspot spot)
        {
            if (spot.targetPosition != null && spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var node))
                return node.TransformPoint(Coordinates.ToUnity(spot.targetPosition));
            return environment.Root.transform.TransformPoint(Coordinates.ToUnity(spot.position));
        }
        bool PlaceHandsetMarker(ref Rect pin, Vector2 stageSize, bool preferSide = false)
        {
            if (!handsetBounds.HasValue) return true;
            var bounds = handsetBounds.Value;
            var min = bounds.min;
            var max = bounds.max;
            Vector2 topLeft = Vector2.positiveInfinity, bottomRight = Vector2.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                var point = navigation.View.WorldToViewportPoint(corner);
                if (point.z <= navigation.View.nearClipPlane) return false;
                var pixel = new Vector2(point.x * stageSize.x, (1 - point.y) * stageSize.y);
                topLeft = Vector2.Min(topLeft, pixel); bottomRight = Vector2.Max(bottomRight, pixel);
            }
            if (stageSize.x < pin.width || stageSize.y < pin.height) return false;
            pin.x = Mathf.Clamp(pin.x, 0, stageSize.x - pin.width);
            pin.y = Mathf.Clamp(pin.y, 0, stageSize.y - pin.height);
            const float gap = 8f;
            var keepClear = Rect.MinMaxRect(topLeft.x - gap, topLeft.y - gap, bottomRight.x + gap, bottomRight.y + gap);
            if (!pin.Overlaps(keepClear)) return true;
            if (!preferSide && keepClear.yMin >= pin.height) pin.y = keepClear.yMin - pin.height;
            else if (keepClear.xMax + pin.width <= stageSize.x) pin.x = keepClear.xMax;
            else if (keepClear.xMin >= pin.width) pin.x = keepClear.xMin - pin.width;
            else if (keepClear.yMin >= pin.height) pin.y = keepClear.yMin - pin.height;
            else if (keepClear.yMax + pin.height <= stageSize.y) pin.y = keepClear.yMax;
            else return false;
            return true;
        }
        bool RenderSelectedEquipment()
        {
            if (selectedEquipment == null || environment?.Equipment == null) return false;
            var d = environment.Equipment.Definitions.FirstOrDefault(e => e.id == selectedEquipment);
            if (d == null) { selectedEquipment = null; return false; }
            RevealInspector();
            bool interactive = CanControlRoomDevice(d.id);
            if (activeExam == null) inspector.Add(Label(interactive ? "GUIDED TRAINING" : "EQUIPMENT", "eyebrow"));
            inspector.Add(Label(d.title, "panel-title"));
            if (interactive) AddEquipmentControls(d);
            else if (!editing && activeExam == null)
            {
                var spot = HotspotForEquipment(d.id, null);
                if (spot != null) AddEquipmentPracticeButton(spot);
            }
            inspector.Add(Button("Close", () => { selectedEquipment = null; RenderInspector(); }));
            return true;
        }
        void AddHotspotEquipment(Hotspot spot)
        {
            var id = EquipmentForHotspot(spot);
            if (!CanControlRoomDevice(id)) return;
            var d = environment.Equipment.Definitions.FirstOrDefault(e => e.id == id);
            if (d != null) AddEquipmentControls(d);
        }
        void AddEquipmentControls(EquipmentDefinition d, EquipmentRig practiceRig = null)
        {
            var session = (practiceRig ?? environment.Equipment).Session;
            var s = session.Read(d.id);
            if (activeExam == null) inspector.Add(Label("Generic equipment · introductory practice", "muted"));
            void Control(string label, EquipmentAction action, bool enabled = true)
            {
                var button = Button(label, () =>
                {
                    if (practiceRig == null && !CanControlRoomDevice(d.id)) { RenderInspector(); return; }
                    bool accepted = session.Execute(d.id, action, out var feedback);
                    Message(feedback); if (accepted) RenderInspector();
                });
                button.SetEnabled(enabled); inspector.Add(button);
            }
            // In the single-device training room every pump control stays available, so
            // the learner can discover the safety checks and the practice task can count them.
            bool practice = practiceRig != null;
            if (d.kind == "monitor" || d.kind == "pump")
            {
                inspector.Add(Label(s.Powered ? "POWER  /  ON" : "POWER  /  STANDBY", "equipment-state"));
                // In the pump training room the red power key on the pump replaces this button.
                if (!(practice && d.kind == "pump")) Control(s.Powered ? "Switch off" : "Switch on", EquipmentAction.TogglePower);
            }
            if (d.kind == "monitor")
            {
                inspector.Add(Label(s.Alarm == null ? "ALARM  /  NONE" : s.AlarmSilenced ? "ALARM  /  SILENCED" : "ALARM  /  ACTIVE", "equipment-state"));
                Control("Start alarm demo", EquipmentAction.StartAlarmDemo, practice || (s.Powered && s.Alarm == null));
                Control("Silence alarm", EquipmentAction.SilenceAlarm, practice || (s.Alarm != null && !s.AlarmSilenced));
                if (activeExam == null) inspector.Add(Label("The display shows illustrative values. Start the alarm demo to see a value change and flash red. These are practice values, not clinical thresholds.", "description"));
            }
            if (d.kind == "pump")
            {
                inspector.Add(Label(s.DoorOpen ? "Door open" : s.Running ? "Demo running" : "Demo stopped", "equipment-state"));
                inspector.Add(Label((s.SetLoaded ? "Set loaded" : "No set loaded") + "  ·  Rate " + s.RateMlPerHour + " mL/h", "equipment-state"));
                if (practice)
                {
                    // The training room is hands-on: the set, rate and start/pause are on the pump itself.
                    Control(s.DoorOpen ? "Close door" : "Open door", EquipmentAction.ToggleDoor);
                    inspector.Add(Label("On the pump: press the red power key (top right of the keypad) to switch on or off, drag the infusion set from its tray into the open door, use ▲ ▼ to change the rate by "
                        + EquipmentSession.RateStep + " mL/h, press the green key to start and the blue key to pause.", "description"));
                }
                else
                {
                    Control(s.Running ? "Pause demo" : "Start demo", EquipmentAction.ToggleRun, s.Powered && !s.DoorOpen && s.SetLoaded && s.RateMlPerHour > 0);
                    Control(s.DoorOpen ? "Close door" : "Open door", EquipmentAction.ToggleDoor, !s.Running);
                    Control(s.SetLoaded ? "Remove infusion set" : "Load infusion set", EquipmentAction.ToggleSet, s.DoorOpen);
                    Control("Rate +" + EquipmentSession.RateStep + " mL/h", EquipmentAction.IncreaseRate, s.Powered && !s.Running);
                    Control("Rate −" + EquipmentSession.RateStep + " mL/h", EquipmentAction.DecreaseRate, s.Powered && !s.Running && s.RateMlPerHour > 0);
                }
                inspector.Add(Label("Practice controls only. No medication, dose or fluid delivery is simulated.", "description"));
            }
            if (d.kind == "bed")
            {
                inspector.Add(Label("Backrest  /  " + s.BackrestDegrees + "°", "equipment-state"));
                Control("Raise backrest +15°", EquipmentAction.RaiseBackrest, s.BackrestDegrees < 60);
                Control("Lower backrest −15°", EquipmentAction.LowerBackrest, s.BackrestDegrees > 0);
                Control(s.RailLowered ? "Raise side rail" : "Lower side rail", EquipmentAction.ToggleRail);
            }
            if (d.kind == "call")
            {
                inspector.Add(Label(s.CallActive ? "CALL ACTIVE" : "READY", "equipment-state"));
                Control("Call nurse", EquipmentAction.Call, !s.CallActive); Control("Acknowledge call", EquipmentAction.Acknowledge, s.CallActive);
            }
            if (activeExam != null) return;
            Control("Reset equipment", EquipmentAction.Reset);
            if (practiceRig == null && practiceHistory.Count > 0)
            {
                inspector.Add(Label("Recent actions", "section-title"));
                foreach (var line in practiceHistory.Take(4)) inspector.Add(Label(line, "practice-history"));
            }
        }
        void OnEquipmentPerformed(EquipmentEvent evt)
        {
            TrackTrainingAction(evt);
            var d = environment.Equipment.Definitions.First(e => e.id == evt.EquipmentId);
            practiceHistory.Insert(0, d.title + " · " + ActionDescription(evt.Action, evt.After));
            if (practiceHistory.Count > 12) practiceHistory.RemoveAt(practiceHistory.Count - 1);
        }
        static string ActionDescription(EquipmentAction action, EquipmentState after)
        {
            switch (action)
            {
                case EquipmentAction.TogglePower: return after.Powered ? "Power on" : "Power off";
                case EquipmentAction.ToggleRun: return after.Running ? "Demo started" : "Demo paused";
                case EquipmentAction.ToggleDoor: return after.DoorOpen ? "Door opened" : "Door closed";
                case EquipmentAction.ToggleRail: return after.RailLowered ? "Rail lowered" : "Rail raised";
                case EquipmentAction.RaiseBackrest:
                case EquipmentAction.LowerBackrest: return "Backrest " + after.BackrestDegrees + "°";
                case EquipmentAction.Call: return "Call placed";
                case EquipmentAction.Acknowledge: return "Call acknowledged";
                case EquipmentAction.ToggleSet: return after.SetLoaded ? "Infusion set loaded" : "Infusion set removed";
                case EquipmentAction.IncreaseRate:
                case EquipmentAction.DecreaseRate: return "Rate " + after.RateMlPerHour + " mL/h";
                case EquipmentAction.StartAlarmDemo: return "Alarm demo started";
                case EquipmentAction.SilenceAlarm: return "Alarm silenced";
                default: return "Reset";
            }
        }
    }
}
