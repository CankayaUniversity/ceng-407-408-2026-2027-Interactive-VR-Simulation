using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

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
        SceneSession session;
        PikoSceneGuide pikoScene;
        LibraryExport libraryExport;
        // The default light; a pack that applies to the scene changes it in Build.
        void ConfigureEnvironmentLighting()
        {
            environmentLight.transform.rotation = Quaternion.Euler(45, -35, 0);
            environmentLight.color = Color.white; environmentLight.shadows = LightShadows.None;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            environmentLight.intensity = 1.6f;
            RenderSettings.ambientLight = new Color(.5f, .53f, .6f);
        }
        // The session lives as long as the loaded scene (also while it is only the home screen's backdrop).
        void OpenSession(TrainingProject loadedProject)
        {
            CloseSession();
            trainingRunner = NewTrainingRunner();
            itemPicker = new ItemPicker(
                trainingRunner,
                () => TrainingLanguage,
                () => StudioPaths.Library,
                () => libraryPlacer?.LimitProblem(),
                Confirm,
                Message,
                () => modal == null && videoOverlay == null && shell?.WindowOpen != true && !placing && !navigation.Captured && !capturedLastFrame,
                EscapePicker,
                SceneModelsList,
                model => libraryExport.Add(model),
                () => Models,
                () => Engine,
                PickPhoto,
                MakeModel,
                this);
            itemPicker.Closed += OnPickerClosed;
            pikoScene = new PikoSceneGuide(piko, trainingRunner, () => stage, HotspotWorldPosition, () => TrainingLanguage,
                () => project == null);
            session = SceneSession.Open(new SceneContext
            {
                Scene = environment, Project = loadedProject, Navigation = navigation, Root = root, KeyLight = environmentLight,
            }, new ISceneComponent[]
            {
                trainingRunner,
                // Piko says each step from the room when he is there; the corner portrait otherwise.
                pikoScene,
                new PikoGuide(trainingRunner, () => TrainingLanguage,
                    text => { if (pikoScene?.Present == true) pikoScene.Say(text); else piko?.Speak(text); },
                    text => { if (pikoScene?.Present == true) pikoScene.Prepare(text); else piko?.PrepareToSpeak(text); }),
                libraryExport = new LibraryExport(() => StudioPaths.Library),
                libraryPlacer = new LibraryPlacer(this),
                itemPicker,
                trainingEditor = NewTrainingEditor(),
            });
            pikoScene.SetShown(project != null);
        }
        // Disposing silences Piko and detaches the runner, which stops a run (its Ended cleans up the cards and the cockpit's flight).
        void CloseSession()
        {
            if (trainingEditor != null) trainingEditor.Toggled -= UpdateTrainingButtonState;
            session?.Dispose(); session = null;
            ClearListPictures(); InvalidateSceneModels(); windowPlaces.Clear(); sceneCard?.ForgetPlace();
            if (itemPicker != null) itemPicker.Closed -= OnPickerClosed;
            itemPicker = null;
            trainingRunner = null; pikoScene = null; libraryExport = null; libraryPlacer = null; trainingEditor = null; offeredTraining = null; startCardClosed = false;
            UpdatePlacerHint(); UpdateTrainingButtonState(); UpdateLibraryButtonState();
        }
        void ClearEquipmentUI()
        {
            libraryPlacer?.Cancel(null);
            UpdatePlacerHint();
            StopTraining();
            if (boundEquipment != null) boundEquipment.Session.Performed -= OnEquipmentPerformed;
            boundEquipment = null; handsetBounds = null; selectedEquipment = null; practiceHistory.Clear();
            equipmentBadge?.RemoveFromHierarchy(); crosshair?.RemoveFromHierarchy(); equipmentBadge = null; crosshair = null;
        }
        void BindEquipmentUI()
        {
            ClearEquipmentUI(); boundEquipment = environment.Equipment;
            // Every scene has the centre dot while walking: it also presses information points.
            crosshair = Box("equipment-crosshair"); crosshair.pickingMode = PickingMode.Ignore; stage.Add(crosshair);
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
            // In Preview the controls hint carries this line instead.
            Conceal(equipmentBadge, PreviewLayout);
        }
        void AddEquipmentTree()
        {
            if (environment?.Equipment == null) return;
            tree.Add(Label("Devices", "section-title"));
            foreach (var d in environment.Equipment.Definitions)
                tree.Add(WithPicture(Button(d.title + "  ↗", () => { CloseDrawer(); if (editing) FrameEquipment(d.id); else OpenEquipment(d.id, true); }, "equipment-item"), "device-" + d.id, d, () => EquipmentView(d.id)));
            tree.Add(Label("Areas & information points", "section-title"));
        }
        void OpenEquipment(string id, bool frameEquipment = false, Vector3? inspectedPoint = null)
        {
            if (environment?.Equipment?.Session.Read(id) == null || busy || equipmentPractice != null) return;
            bool plain = environment.Equipment.Session.KindOf(id) == DeviceLibrary.ModelKind;
            if (!editing && plain)
            {
                var spot = HotspotForEquipment(id, inspectedPoint);
                if (spot == null || !PointOpen(spot.id)) return;
                if (frameEquipment) GoToPoint(spot);
                else { StopPreviewMove(); navigation.ReleasePointer(); ActivateHotspot(spot.id, moveToArea: false); }
                return;
            }
            void Show()
            {
                if (!editing && !RunningExam && !CanControlRoomDevice(id))
                {
                    var spot = HotspotForEquipment(id, inspectedPoint);
                    if (spot != null) { ActivateHotspot(spot.id, moveToArea: false); return; }
                }
                selectedEquipment = id; selectedHotspot = selectedArea = null; RenderInspector();
            }
            if (frameEquipment)
            {
                if (EquipmentView(id) is Pose view && !project.editor.hotspots.Any(p => EquipmentForHotspot(p) == id)) { GlideTo(view, Show); return; }
                var point = project.editor.hotspots.FirstOrDefault(p => EquipmentForHotspot(p) == id && project.editor.zones.Any(a => a.id == p.zoneId));
                var area = project.editor.zones.Find(a => a.id == point?.zoneId);
                if (area != null) { GoTo(area.camera, area.id, Show); return; }
            }
            StopPreviewMove(); navigation.ReleasePointer();
            Show();
        }
        // Scene Explorer in the Editor: the camera goes to the chosen area, point or device, past whatever stands between.
        void FrameArea(Area area)
        {
            if (area?.camera == null) { selectedArea = area?.id; selectedHotspot = selectedEquipment = null; RenderInspector(); return; }
            GlideTo(area.camera, () => { activeArea = selectedArea = area.id; selectedHotspot = selectedEquipment = null; RenderInspector(); UpdateContext(); });
        }
        void FrameEquipment(string id)
        {
            void Select() { selectedEquipment = id; selectedHotspot = selectedArea = null; RenderInspector(); }
            Select();
            if (EquipmentView(id) is Pose view) GlideTo(view, Select);
        }
        void GlideTo(Pose view, Action arrived)
        {
            if (busy || equipmentPractice != null || Running) return;
            navigation.ReleasePointer(); CloseClusterList();
            int request = ++navigationRevision; var origin = navigation.Capture();
            navigation.MoveTo(view, result =>
            {
                if (destroyed || request != navigationRevision || result != DesktopMoveResult.Completed) return;
                previousViews.Add(origin); if (previousViews.Count > 16) previousViews.RemoveAt(0);
                arrived?.Invoke();
            }, ignoreObstacles: true);
        }
        // A view of the whole device from a side with nothing in the way, its front first; null when it has no shape.
        Pose EquipmentView(string id)
        {
            var device = environment?.Equipment?.Definitions.FirstOrDefault(d => d.id == id);
            if (device?.nodeName == null || !environment.Nodes.TryGetValue(device.nodeName, out var node)) return null;
            if (ShapeOf(node) is not Bounds shape) return null;
            var front = Vector3.ProjectOnPlane(node.forward, Vector3.up);
            front = front.sqrMagnitude < .01f ? Vector3.forward : front.normalized;
            return FrameSubject(shape, node, (front + Vector3.up * .35f).normalized, shape.center, besideCard: false);
        }
        string EquipmentForHotspot(Hotspot spot) => environment?.Equipment != null && spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var node)
            ? environment.Equipment.FindEquipment(node) : null;

        bool CanControlRoomDevice(string id) => trainingRunner?.CanUse(id) == true || (id != null && BenchDevices.Is(environment?.Equipment?.Session.KindOf(id)));

        Hotspot HotspotForEquipment(string id, Vector3? inspectedPoint)
        {
            return project.editor.hotspots.Where(spot => EquipmentForHotspot(spot) == id)
                .OrderByDescending(spot => spot.video != null)
                .ThenBy(spot => inspectedPoint.HasValue ? (HotspotWorldPosition(spot) - inspectedPoint.Value).sqrMagnitude : 0f)
                .FirstOrDefault();
        }

        Hotspot VideoAtSurface(RaycastHit hit)
        {
            if (RunningExam || !hit.transform.IsChildOf(environment.Root.transform)) return null;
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
                    if (equipment.Session.KindOf(id) == DeviceLibrary.ModelKind)
                    {
                        var spot = HotspotForEquipment(id, hit.point);
                        if (spot != null && PointOpen(spot.id)) ActivateHotspot(spot.id, moveToArea: false);
                        return;
                    }
                    // Equipped beds reveal their panel at the physical handset during an exam.
                    if (RunningExam && trainingRunner.Uses(id))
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
            if (!RunningExam) Status("Aim at a device or select a numbered information point to inspect it.");
        }

        bool UseHandsetKey(EquipmentRig rig, RaycastHit hit, string id)
        {
            if (BenchDevices.Is(rig.Session.KindOf(id)))
            {
                if (!(rig.SurfaceAction(hit.transform, id) is EquipmentAction turn)) return false;
                bool done = rig.Session.Execute(id, turn, out var reason);
                Message(done ? BenchDevices.Describe(turn, rig.Session.Read(id)) : reason);
                if (done && selectedHotspot != null) selectedHotspot = null; else done &= selectedEquipment == id;
                if (done) RenderInspector();
                return true;
            }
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
                string hint = Running ? "Left-click to use the handset  ·  E to inspect" : "Left-click or E to inspect equipment";
                if (equipmentBadge.text != hint) equipmentBadge.text = hint;
            }
            UpdateSitting();
            UpdateBenchHint();
            if (busy || modal != null || videoOverlay != null || !navigation.Captured || ResultCardShown || placing || libraryPlacer?.Active == true) return;

            bool clicked = Mouse.current?.leftButton.wasPressedThisFrame == true;
            bool inspect = Keyboard.current?.eKey.wasPressedThisFrame == true;
            if (!clicked && !inspect) return;
            if (clicked) inputGate?.UsePress();
            if (clicked && !editing && pikoScene?.UnderCentreDot == true) return;
            var ray = navigation.View.ViewportPointToRay(new Vector3(.5f, .5f));
            if (editing) SelectAt(ray); else UseSceneAt(ray, clicked, () => dots != null && DotsShown && dots.PressAimed());
        }
        // What the centre dot (or the mouse) is on, the same in every scene: the information point drawn there
        // first (also when it sits on a device's knob or screen), then a device's own control, then the thing's own point.
        void UseSceneAt(Ray ray, bool clicked, Func<bool> pressDot = null)
        {
            if (pressDot?.Invoke() == true) return;
            bool hitSomething = Physics.Raycast(ray, out var hit, 8f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
            var id = hitSomething ? environment.Equipment?.FindEquipment(hit.transform) : null;
            bool control = clicked && id != null && CanControlRoomDevice(id)
                && (environment.Equipment.SurfaceAction(hit.transform, id) != null || hit.transform.GetComponentInParent<BedHandsetKey>() != null);
            if (clicked && id == null && hitSomething && TrySit(hit)) return;
            if (!control && id == null && PointOf(PartUnder(ray)) is Hotspot own) { ActivateHotspot(own.id, moveToArea: false); return; }
            if (!control && id == null && hitSomething && PointAtSurface(hit) is Hotspot spot) { ActivateHotspot(spot.id, moveToArea: false); return; }
            InspectEquipment(ray, pressHandsetKey: clicked);
        }

        // The information point of the thing that was hit: the nearest one that may be opened now.
        Hotspot PointAtSurface(RaycastHit hit) => project.editor.hotspots
            .Where(spot => PointOpen(spot.id) && (HotspotWorldPosition(spot) - hit.point).sqrMagnitude <= SurfacePointDistance * SurfacePointDistance)
            .OrderBy(spot => (HotspotWorldPosition(spot) - hit.point).sqrMagnitude).FirstOrDefault();
        const float SurfacePointDistance = .5f;

        // Names the bench control under the crosshair (or the pointer) and what a click on it does.
        Label benchHint;
        TrainingStep benchStep;
        void UpdateBenchHint()
        {
            // A step on a bench device needs its front in view: the information card closes when the step begins.
            var step = trainingRunner?.Run?.Current;
            if (step != benchStep)
            {
                benchStep = step;
                if (step?.kind == StepKinds.Device && selectedHotspot != null && BenchDevices.Is(environment?.Equipment?.Session.KindOf(step.target))) { selectedHotspot = null; RenderInspector(); }
            }
            string text = null;
            var bounds = stage.contentRect;
            var at = new Vector2(bounds.width / 2, bounds.height / 2);
            if (environment != null && !editing && !busy && modal == null && videoOverlay == null && !ResultCardShown && bounds.width > 0)
            {
                bool over = navigation.Captured;
                if (!over && Mouse.current != null && stage.panel != null)
                {
                    var screen = Mouse.current.position.ReadValue();
                    var panel = RuntimePanelUtils.ScreenToPanel(stage.panel, new Vector2(screen.x, Screen.height - screen.y));
                    over = stage.panel.Pick(panel) == stage;
                    at = stage.WorldToLocal(panel) - bounds.min;
                }
                if (over && Physics.Raycast(navigation.View.ViewportPointToRay(new Vector3(at.x / bounds.width, 1 - at.y / bounds.height)), out var hit, 8f,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore))
                {
                    var control = DeviceControl.Find(hit.transform);
                    var id = environment.Equipment?.FindEquipment(hit.transform);
                    if (id == null && hit.distance <= SittingReach && SeatOf(hit.transform, out _) != null) text = "Click: sit down";
                    if (control != null && id != null && BenchDevices.Is(environment.Equipment.Session.KindOf(id))) text = "Click: " + BenchDevices.Title(control.Action, environment.Equipment.Session.Read(id));
                }
            }
            if (benchHint == null || benchHint.parent != stage)
            {
                if (text == null) return;
                benchHint = Label("", "equipment-badge"); benchHint.pickingMode = PickingMode.Ignore;
                benchHint.style.position = Position.Absolute; benchHint.style.right = StyleKeyword.Auto; benchHint.style.bottom = StyleKeyword.Auto;
                stage.Add(benchHint);
            }
            benchHint.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (text == null) return;
            benchHint.text = text; benchHint.style.left = at.x + 18; benchHint.style.top = at.y + 18;
        }
        Vector3 HotspotWorldPosition(Hotspot spot)
        {
            if (spot.targetPosition != null && spot.targetNode != null && environment.Nodes.TryGetValue(spot.targetNode, out var node))
                return node.TransformPoint(Coordinates.ToUnity(spot.targetPosition));
            return environment.Root.transform.TransformPoint(Coordinates.ToUnity(spot.position));
        }
        bool TryProjectBounds(Bounds bounds, Vector2 stageSize, out Rect rect)
        {
            rect = default;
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
            rect = Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y);
            return true;
        }
        bool PlaceHandsetMarker(ref Rect pin, Vector2 stageSize, bool preferSide = false)
        {
            if (!handsetBounds.HasValue) return true;
            if (!TryProjectBounds(handsetBounds.Value, stageSize, out var handset)) return false;
            if (stageSize.x < pin.width || stageSize.y < pin.height) return false;
            pin.x = Mathf.Clamp(pin.x, 0, stageSize.x - pin.width);
            pin.y = Mathf.Clamp(pin.y, 0, stageSize.y - pin.height);
            const float gap = 8f;
            var keepClear = Rect.MinMaxRect(handset.xMin - gap, handset.yMin - gap, handset.xMax + gap, handset.yMax + gap);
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
            bool interactive = CanControlRoomDevice(d.id);
            // Preview: the device's card shows its name; its controls and Training go in the card's details.
            // A plain model never shows an empty device card in Preview.
            bool card = PreviewLayout;
            if (card && d.kind == DeviceLibrary.ModelKind) { selectedEquipment = null; return false; }
            if (card) OpenSceneCard(-1, 0, d.title, "", EquipmentAnchor(d), d.kind == "bed" && handsetBounds.HasValue);
            else
            {
                RevealInspector();
                if (!RunningExam) inspector.Add(Label(interactive ? "GUIDED TRAINING" : "DEVICE", "eyebrow"));
                inspector.Add(Label(d.title, "panel-title"));
            }
            if (interactive) AddEquipmentControls(d);
            else if (editing) AddDeviceEditing(d);
            else if (!editing && !RunningExam)
            {
                var spot = HotspotForEquipment(d.id, null);
                if (spot != null) AddEquipmentPracticeButton(spot);
                else if (PracticeTasks.For(d.kind) == null && d.kind == CockpitChecklist.Kind)
                    details.Add(Label("Use Training on the control bar to fly the takeoff.", "muted"));
            }
            if (!card) inspector.Add(Button("Close", () => { selectedEquipment = null; RenderInspector(); }));
            return true;
        }
        void AddHotspotEquipment(Hotspot spot)
        {
            var id = EquipmentForHotspot(spot);
            if (!CanControlRoomDevice(id)) return;
            var d = environment.Equipment.Definitions.FirstOrDefault(e => e.id == id);
            if (d != null) AddEquipmentControls(d);
        }
        void AddBenchControls(EquipmentDefinition d, EquipmentSession session)
        {
            var s = session.Read(d.id);
            foreach (var line in BenchDevices.Readout(d.kind, s)) details.Add(Label(line, "equipment-state"));
            foreach (var action in BenchDevices.Actions(d.kind))
            {
                var button = Button(BenchDevices.Title(action, s), () =>
                {
                    bool done = session.Execute(d.id, action, out var feedback);
                    Message(done ? BenchDevices.Describe(action, session.Read(d.id)) : feedback);
                    if (done) RenderInspector();
                });
                button.SetEnabled(s.Powered || action == EquipmentAction.TogglePower);
                details.Add(button);
            }
            if (!RunningExam) details.Add(Label("You can also click the knobs and sockets on the device: the right half of a knob turns it up, the left half turns it down. Practice values only.", "description"));
        }
        void AddEquipmentControls(EquipmentDefinition d, EquipmentRig practiceRig = null)
        {
            if (BenchDevices.Is(d.kind)) { AddBenchControls(d, (practiceRig ?? environment.Equipment).Session); return; }
            if (PracticeTasks.For(d.kind) == null)
            {
                if (d.kind == CockpitChecklist.Kind && !RunningExam)
                    details.Add(Label("Use Training on the control bar to fly the takeoff.", "muted"));
                return;
            }
            var session = (practiceRig ?? environment.Equipment).Session;
            var s = session.Read(d.id);
            if (!RunningExam) details.Add(Label("Generic equipment · introductory practice", "muted"));
            void Control(string label, EquipmentAction action, bool enabled = true)
            {
                var button = Button(label, () =>
                {
                    if (practiceRig == null && !CanControlRoomDevice(d.id)) { RenderInspector(); return; }
                    bool accepted = session.Execute(d.id, action, out var feedback);
                    Message(feedback); if (accepted) RenderInspector();
                });
                button.SetEnabled(enabled);
                if (practiceRig != null) PracticeHintControl(button, action);
                details.Add(button);
            }
            // In the single-device training room every pump control stays available, so
            // the learner can discover the safety checks and the practice task can count them.
            bool practice = practiceRig != null;
            if (d.kind == "monitor" || d.kind == "pump")
            {
                details.Add(Label(s.Powered ? "POWER  /  ON" : "POWER  /  STANDBY", "equipment-state"));
                // In the pump training room the red power key on the pump replaces this button.
                if (!(practice && d.kind == "pump")) Control(s.Powered ? "Switch off" : "Switch on", EquipmentAction.TogglePower);
            }
            if (d.kind == "monitor")
            {
                details.Add(Label(s.Alarm == null ? "ALARM  /  NONE" : s.AlarmSilenced ? "ALARM  /  SILENCED" : "ALARM  /  ACTIVE", "equipment-state"));
                Control("Start alarm demo", EquipmentAction.StartAlarmDemo, practice || (s.Powered && s.Alarm == null));
                Control("Silence alarm", EquipmentAction.SilenceAlarm, practice || (s.Alarm != null && !s.AlarmSilenced));
                if (!RunningExam) details.Add(Label("The display shows illustrative values. Start the alarm demo to see a value change and flash red. These are practice values, not clinical thresholds.", "description"));
            }
            if (d.kind == "pump")
            {
                details.Add(Label(s.DoorOpen ? "Door open" : s.Running ? "Demo running" : "Demo stopped", "equipment-state"));
                details.Add(Label((s.SetLoaded ? "Set loaded" : "No set loaded") + "  ·  Rate " + s.RateMlPerHour + " mL/h", "equipment-state"));
                if (practice)
                {
                    // The training room is hands-on: the set, rate and start/pause are on the pump itself.
                    Control(s.DoorOpen ? "Close door" : "Open door", EquipmentAction.ToggleDoor);
                    details.Add(Label("On the pump: press the red power key (top right of the keypad) to switch on or off, drag the infusion set from its tray into the open door, use ▲ ▼ to change the rate by "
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
                details.Add(Label("Practice controls only. No medication, dose or fluid delivery is simulated.", "description"));
            }
            if (d.kind == "bed")
            {
                details.Add(Label("Backrest  /  " + s.BackrestDegrees + "°", "equipment-state"));
                Control("Raise backrest +15°", EquipmentAction.RaiseBackrest, s.BackrestDegrees < EquipmentSession.MaximumBackrest);
                Control("Lower backrest −15°", EquipmentAction.LowerBackrest, s.BackrestDegrees > 0);
                Control(s.RailLowered ? "Raise side rail" : "Lower side rail", EquipmentAction.ToggleRail);
                if (practice)
                {
                    // Brake, height and curtain are hands-on in the training room only; room beds stay parked.
                    details.Add(Label((s.BrakeLocked ? "Brake locked" : "Brake released") + "  ·  Height " + s.BedHeight + " / " + EquipmentSession.MaximumBedHeight, "equipment-state"));
                    details.Add(Label(s.CurtainClosed ? "Curtain closed" : "Curtain open", "equipment-state"));
                    Control(s.BrakeLocked ? "Release brake" : "Lock brake", EquipmentAction.ToggleBrake);
                    Control("Raise bed ▲", EquipmentAction.RaiseBed, s.BedHeight < EquipmentSession.MaximumBedHeight);
                    Control("Lower bed ▼", EquipmentAction.LowerBed, s.BedHeight > 0);
                    Control(s.CurtainClosed ? "Open curtain" : "Close curtain", EquipmentAction.ToggleCurtain);
                    details.Add(Label("On the bed: press a red pedal at a wheel to lock or release the brake, use the small ▲ ▼ bed-height keys under the backrest arrows on the handset, and click the curtain or its ceiling track to draw it. Adjusting the bed with the brake released is refused.", "description"));
                }
            }
            if (d.kind == "call")
            {
                details.Add(Label(s.CallActive ? "CALL ACTIVE" : "READY", "equipment-state"));
                Control("Call nurse", EquipmentAction.Call, !s.CallActive);
                Control("Acknowledge call", EquipmentAction.Acknowledge, practice || s.CallActive);
            }
            // The newer devices are hands-on in their training rooms; every control stays available
            // there so the practice task can count unsafe or out-of-order use.
            if (d.kind == "oxygen")
            {
                details.Add(Label((s.FlowmeterConnected ? "Flowmeter in outlet" : "Flowmeter in holder") + "  ·  " + (s.CannulaConnected ? "Cannula connected" : "Cannula not connected"), "equipment-state"));
                details.Add(Label("FLOW  /  " + s.FlowLitresPerMinute + " L/min", "equipment-state"));
                if (practice)
                {
                    Control(s.FlowmeterConnected ? "Remove flowmeter" : "Plug in flowmeter", EquipmentAction.ToggleFlowmeter);
                    Control(s.CannulaConnected ? "Disconnect cannula" : "Connect cannula", EquipmentAction.ToggleCannula);
                    Control("Flow +1 L/min", EquipmentAction.IncreaseFlow);
                    Control("Flow −1 L/min", EquipmentAction.DecreaseFlow);
                    Control("Read the flowmeter", EquipmentAction.CheckFlow);
                    details.Add(Label("On the device: click the flowmeter to plug it into the green O2 outlet, click the coiled cannula to connect it to the nipple, use − and + beside the green knob, and click the clear tube to read the middle of the ball against the scale.", "description"));
                }
                details.Add(Label("Practice only: no gas is delivered and the target flow is illustrative, not a prescription.", "description"));
            }
            if (d.kind == "hygiene")
            {
                details.Add(Label("Doses taken  /  " + s.HandRubDoses, "equipment-state"));
                if (practice)
                {
                    Control("Take a dose of hand rub", EquipmentAction.DispenseHandRub);
                    details.Add(Label("Press the lever to take a palmful, then rub all surfaces of the hands until dry (20–30 s). Use soap and water when hands are visibly soiled.", "description"));
                }
            }
            if (d.kind == "waste")
            {
                var item = WasteItems.Current(s);
                details.Add(Label("Sorted  /  " + s.WasteSorted + " of " + s.WasteTotal, "equipment-state"));
                details.Add(Label(item != null ? "On the tray: " + item.Title : "All items sorted", "equipment-state"));
                if (practice && item != null)
                    foreach (WasteBin bin in System.Enum.GetValues(typeof(WasteBin)))
                        Control("Put in " + WasteItems.Title(bin).ToLowerInvariant(), WasteItems.ActionFor(bin));
                if (practice) details.Add(Label("Drag the item from the tray onto a container, or use the buttons. Yellow: sharps and broken glass. Red: items contaminated with blood or body fluids. Black: general waste. Always follow local policy.", "description"));
            }
            if (d.kind == "bp")
            {
                details.Add(Label(s.CuffApplied ? "Cuff on the arm" : "Cuff in the basket", "equipment-state"));
                // The learner reads the result on the unit's own screen.
                details.Add(Label("Measurements  /  " + s.Measurements, "equipment-state"));
                if (practice)
                {
                    Control(s.CuffApplied ? "Remove cuff" : "Wrap cuff on the arm", EquipmentAction.ToggleCuff);
                    Control("Start measurement", EquipmentAction.StartMeasurement);
                    details.Add(Label("Click the cuff in the basket to wrap it around the upper arm, press the green START key and wait for the reading. Remove the cuff when you are done.", "description"));
                }
                details.Add(Label("Illustrative values only, not clinical decision limits.", "description"));
            }
            if (RunningExam) return;
            Control("Reset equipment", EquipmentAction.Reset);
            if (practiceRig == null && practiceHistory.Count > 0)
            {
                details.Add(Label("Recent actions", "section-title"));
                foreach (var line in practiceHistory.Take(4)) details.Add(Label(line, "practice-history"));
            }
        }
        void OnEquipmentPerformed(EquipmentEvent evt)
        {
            var d = environment.Equipment.Definitions.First(e => e.id == evt.EquipmentId);
            practiceHistory.Insert(0, d.title + " · " + ActionDescription(evt.Action, evt.After));
            if (practiceHistory.Count > 12) practiceHistory.RemoveAt(practiceHistory.Count - 1);
        }
        static string ActionDescription(EquipmentAction action, EquipmentState after)
        {
            switch (action)
            {
                case var bench when bench >= EquipmentAction.VoltageUp: return BenchDevices.Describe(action, after);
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
                case EquipmentAction.ToggleBrake: return after.BrakeLocked ? "Brake locked" : "Brake released";
                case EquipmentAction.RaiseBed:
                case EquipmentAction.LowerBed: return "Bed height " + after.BedHeight + " / " + EquipmentSession.MaximumBedHeight;
                case EquipmentAction.ToggleCurtain: return after.CurtainClosed ? "Curtain closed" : "Curtain opened";
                case EquipmentAction.StartAlarmDemo: return "Alarm demo started";
                case EquipmentAction.SilenceAlarm: return "Alarm silenced";
                case EquipmentAction.ToggleFlowmeter: return after.FlowmeterConnected ? "Flowmeter plugged into the outlet" : "Flowmeter back in its holder";
                case EquipmentAction.ToggleCannula: return after.CannulaConnected ? "Nasal cannula connected" : "Nasal cannula disconnected";
                case EquipmentAction.IncreaseFlow:
                case EquipmentAction.DecreaseFlow: return "Flow " + after.FlowLitresPerMinute + " L/min";
                case EquipmentAction.CheckFlow: return "The ball reads " + after.FlowLitresPerMinute + " L/min";
                case EquipmentAction.DispenseHandRub: return "Hand rub taken: rub all surfaces until dry";
                case EquipmentAction.DisposeGeneral:
                case EquipmentAction.DisposeMedical:
                case EquipmentAction.DisposeSharps: return "Put in " + WasteItems.Title(WasteItems.BinFor(action).Value).ToLowerInvariant();
                case EquipmentAction.ToggleCuff: return after.CuffApplied ? "Cuff wrapped on the arm" : "Cuff removed";
                case EquipmentAction.StartMeasurement: return "Measuring…";
                default: return "Reset";
            }
        }
    }
}
