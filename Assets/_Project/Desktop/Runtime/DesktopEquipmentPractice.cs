using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    public sealed partial class DesktopBootstrap
    {
        EquipmentPracticeScene equipmentPractice;
        CancellationTokenSource practiceLoading;
        VisualElement practiceBar;
        Pose practiceReturnView;
        EquipmentPracticeGuide practiceGuide;
        float? practiceCallAt;

        void AddEquipmentPracticeButton(Hotspot spot)
        {
            var id = EquipmentForHotspot(spot);
            if (id == null) return;
            var device = environment.Equipment.Definitions.FirstOrDefault(item => item.id == id);
            if (device != null)
                inspector.Add(Button("Training", () => _ = OpenEquipmentPractice(spot, device), "primary"));
        }

        async Task OpenEquipmentPractice(Hotspot spot, EquipmentDefinition device)
        {
            if (busy || editing || activeExam != null || equipmentPractice != null) return;
            var cancellation = new CancellationTokenSource();
            practiceLoading = cancellation;
            busy = true;
            navigationRevision++; navigation.CancelMove(); navigation.ReleasePointer();
            Message("Opening equipment training…");
            EquipmentPracticeScene prepared = null;
            try
            {
                prepared = await environment.CreatePractice(device, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                practiceReturnView = navigation.Capture();
                var reference = project.editor.zones.Find(area => area.id == spot.zoneId)?.camera ?? practiceReturnView;
                prepared.AddProps(Coordinates.ToUnity(reference.position) - Coordinates.ToUnity(reference.target));
                var practiceView = FramePractice(prepared.Bounds, reference);
                prepared.BuildRoom(Coordinates.ToUnity(practiceView.position));
                ResetHotspotVideo();
                equipmentPractice = prepared;
                prepared = null;
                var session = equipmentPractice.Rig.Session;
                practiceGuide = EquipmentPracticeGuide.For(device);
                practiceGuide?.Start(session.Read(device.id));
                session.Performed += OnPracticePerformed;
                session.Rejected += OnPracticeRejected;
                environment.Root.SetActive(false);
                equipmentPractice.Root.SetActive(true);
                navigation.Apply(practiceView);

                practiceBar = Box("toolbar");
                practiceBar.AddToClassList("equipment-practice-toolbar");
                var back = Button("←  Back to environment", ReturnFromEquipmentPractice, "back-button");
                back.tooltip = "Return to " + project.title;
                practiceBar.Add(back);
                practiceBar.Add(Box("toolbar-separator"));
                practiceBar.Add(Label(spot.title, "workspace-title"));
                practiceBar.Add(Label("Equipment training", "mode-chip"));
                workspace.Insert(1, practiceBar);
                root.AddToClassList("equipment-practice-active");
                markerLayer.Clear();
                pins.Clear();
                UpdatePanels();
                RenderInspector();
                modeLabel.text = "Equipment training";
                contextLabel.text = "";
                Message(device.kind == "bed" ? "Use the arrows on the handset or the controls on the right."
                    : device.kind == "pump" ? "Use the pump itself: red power key, click the door, drag the infusion set in, ▲ ▼ and the green start key."
                    : device.kind == "monitor" ? "Touch the monitor screen to silence an alarm, or use the controls on the right."
                    : device.kind == "call" ? "Click the call unit to answer a call, or use the controls on the right."
                    : "Use the controls on the right.");
                back.Focus();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!destroyed && !cancellation.IsCancellationRequested)
                {
                    if (equipmentPractice != null) ReturnFromEquipmentPractice();
                    ShowNotice("Could not open training", error.Message);
                }
            }
            finally
            {
                prepared?.Dispose();
                if (practiceLoading == cancellation) { practiceLoading = null; busy = false; }
                cancellation.Dispose();
            }
        }

        Pose FramePractice(Bounds bounds, Pose reference)
        {
            const float fov = 42f;
            var direction = Coordinates.ToUnity(reference.position) - Coordinates.ToUnity(reference.target);
            var aspect = stage.contentRect.width / Mathf.Max(1f, stage.contentRect.height);
            float vertical = fov * .5f * Mathf.Deg2Rad;
            float angle = Mathf.Min(vertical, Mathf.Atan(Mathf.Tan(vertical) * Mathf.Max(.25f, aspect)));
            float distance = Mathf.Max(.3f, bounds.extents.magnitude) / Mathf.Sin(angle) * 1.06f;
            return new Pose
            {
                position = Coordinates.ToSource(bounds.center + direction.normalized * distance),
                target = Coordinates.ToSource(bounds.center),
                fovDegrees = fov
            };
        }

        void ReturnFromEquipmentPractice()
        {
            if (equipmentPractice == null) return;
            var returnView = practiceReturnView;
            ClearEquipmentPractice();
            environment.Root.SetActive(true);
            navigation.Apply(returnView);
            UpdatePanels();
            RenderInspector();
            RenderMarkers();
            UpdateContext();
            Message("Returned to the environment.");
        }

        void ClearEquipmentPractice()
        {
            practiceLoading?.Cancel();
            EndPracticeDrag();
            if (equipmentPractice != null)
            {
                equipmentPractice.Rig.Session.Performed -= OnPracticePerformed;
                equipmentPractice.Rig.Session.Rejected -= OnPracticeRejected;
            }
            practiceGuide = null;
            practiceCallAt = null;
            equipmentPractice?.Dispose();
            equipmentPractice = null;
            practiceReturnView = null;
            practiceBar?.RemoveFromHierarchy();
            practiceBar = null;
            root?.RemoveFromClassList("equipment-practice-active");
        }

        void RenderEquipmentPractice()
        {
            var rig = equipmentPractice.Rig;
            var device = rig.Definitions[0];
            inspector.Clear();
            inspector.Add(Label(device.title, "panel-title"));
            if (practiceGuide != null) AddPracticeGuide(device, rig);
            AddEquipmentControls(device, rig);
        }

        void AddPracticeGuide(EquipmentDefinition device, EquipmentRig rig)
        {
            var guide = practiceGuide;
            var session = rig.Session;
            var card = Box("practice-guide");
            card.Add(Label("PRACTICE TASK", "eyebrow"));
            card.Add(Label(guide.Title, "training-heading"));
            card.Add(Label(guide.Goal, "practice-goal"));
            for (int i = 0; i < guide.Steps.Count; i++)
            {
                var step = Label((i + 1) + ".  " + guide.Steps[i], "practice-step");
                step.EnableInClassList("done", i < guide.CurrentStep);
                step.EnableInClassList("current", !guide.Completed && i == guide.CurrentStep);
                card.Add(step);
            }

            if (guide is MonitorPracticeGuide monitor && monitor.Choices.Count > 0)
            {
                var choices = Box("practice-choices");
                foreach (var choice in monitor.Choices)
                {
                    string answer = choice.Id;
                    choices.Add(Button(choice.Label, () =>
                    {
                        monitor.Answer(answer, session.Read(device.id));
                        RenderInspector();
                    }));
                }
                card.Add(choices);
            }

            if (guide is CallPracticeGuide && !guide.Completed)
            {
                var state = session.Read(device.id);
                if (practiceCallAt.HasValue) card.Add(Label("Waiting for the patient to call…", "practice-feedback"));
                else if (state.CallActive) card.Add(Label("The call light is on. Answer it now.", "practice-feedback"));
                else card.Add(Button("Start practice call", () =>
                {
                    // The patient calls after a short random wait, so the response time is meaningful.
                    practiceCallAt = Time.realtimeSinceStartup + UnityEngine.Random.Range(2f, 5f);
                    Message("Wait for the patient to call…");
                    RenderInspector();
                }, "primary"));
            }

            if (!string.IsNullOrEmpty(guide.Feedback))
            {
                var feedback = Label(guide.Feedback, "practice-feedback");
                feedback.EnableInClassList("success", guide.Completed);
                card.Add(feedback);
            }
            card.Add(Label("Mistakes: " + guide.Mistakes, "practice-mistakes"));
            card.Add(Button(guide.Completed ? "Practise again" : "Restart task", () => RestartPracticeTask(device, rig)));
            inspector.Add(card);
        }

        void RestartPracticeTask(EquipmentDefinition device, EquipmentRig rig)
        {
            practiceCallAt = null;
            // Reset first, then start the guide again so the reset itself is not scored.
            rig.Session.Execute(device.id, EquipmentAction.Reset, out _);
            practiceGuide?.Start(rig.Session.Read(device.id));
            Message("Practice task restarted.");
            RenderInspector();
        }

        void OnPracticePerformed(EquipmentEvent evt)
        {
            practiceGuide?.Observe(evt, Time.realtimeSinceStartupAsDouble);
            if (practiceGuide?.Completed == true) Message(practiceGuide.Feedback);
            RenderInspector();
        }

        void OnPracticeRejected(EquipmentRejection rejection)
        {
            practiceGuide?.Reject(rejection);
            RenderInspector();
        }

        void UpdateEquipmentPractice()
        {
            if (!practiceCallAt.HasValue || Time.realtimeSinceStartup < practiceCallAt.Value) return;
            practiceCallAt = null;
            var device = equipmentPractice.Rig.Definitions[0];
            // The learner may already have placed a call from the patient side.
            if (equipmentPractice.Rig.Session.Read(device.id).CallActive) { RenderInspector(); return; }
            if (equipmentPractice.Rig.Session.Execute(device.id, EquipmentAction.Call, out _))
                Message("The patient is calling. Answer the call at the unit.");
        }

        void UsePracticeSurface(Ray ray, int pointerId)
        {
            var rig = equipmentPractice.Rig;
            if (Physics.Raycast(ray, out var hit, navigation.View.farClipPlane,
                ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) &&
                hit.transform.IsChildOf(equipmentPractice.Root.transform))
            {
                var set = equipmentPractice.InfusionSet;
                if (set != null && hit.transform == set.transform)
                {
                    set.BeginDrag(ray, navigation.View);
                    practiceDragPointer = pointerId;
                    stage.CapturePointer(pointerId);
                    Message("Drag the infusion set into the open pump and release it.");
                    return;
                }
                var id = rig.FindEquipment(hit.transform);
                if (id == null || UseHandsetKey(rig, hit, id)) return;
                var key = PumpKey.Find(hit.transform);
                key?.Press();
                var action = rig.SurfaceAction(hit.transform, id);
                if (action == null)
                {
                    Message(key != null ? key.Role == PumpKeyRole.Start ? "The infusion demo is already running." :
                            key.Role == PumpKeyRole.Pause ? "The infusion demo is not running." : "Use the ▲ ▼ keys to set the rate."
                        : rig.Definitions[0].kind == "call" ? "There is no active call to answer."
                        : rig.Definitions[0].kind == "pump" ? "Use the red power key, the door, the set, ▲ ▼ or the green start key."
                        : "Use the controls on the right.");
                    return;
                }
                bool accepted = rig.Session.Execute(id, action.Value, out var feedback);
                Message(accepted ? ActionDescription(action.Value, rig.Session.Read(id)) : feedback);
            }
        }

        int? practiceDragPointer;

        Ray StageRay(Vector2 panelPosition)
        {
            var bounds = stage.contentRect;
            var point = stage.WorldToLocal(panelPosition) - bounds.min;
            return navigation.View.ViewportPointToRay(new Vector3(point.x / Mathf.Max(1f, bounds.width), 1 - point.y / Mathf.Max(1f, bounds.height)));
        }

        void OnStagePointerMove(PointerMoveEvent evt)
        {
            var set = equipmentPractice?.InfusionSet;
            if (set == null || !set.Dragging || evt.pointerId != practiceDragPointer) return;
            set.DragTo(StageRay(evt.position));
            evt.StopPropagation();
        }

        void OnStagePointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != practiceDragPointer) return;
            var set = equipmentPractice?.InfusionSet;
            EndPracticeDrag();
            if (set == null || !set.Dragging) return;
            evt.StopPropagation();
            var rig = equipmentPractice.Rig;
            var id = rig.Definitions[0].id;
            if (!set.EndDrag(StageRay(evt.position)))
            {
                Message(rig.Session.Read(id).SetLoaded ? "The infusion set stays in the pump."
                    : "The set went back to its tray. Open the pump door and drop the set onto the pump.");
                return;
            }
            bool accepted = rig.Session.Execute(id, EquipmentAction.ToggleSet, out var feedback);
            Message(accepted ? ActionDescription(EquipmentAction.ToggleSet, rig.Session.Read(id)) : feedback);
        }

        // Clear the drag first: releasing the capture raises a capture-out event, which must not cancel the drop.
        void EndPracticeDrag()
        {
            var pointer = practiceDragPointer;
            practiceDragPointer = null;
            if (pointer is int id && stage.HasPointerCapture(id)) stage.ReleasePointer(id);
        }

        void OnStagePointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (practiceDragPointer == null) return;
            practiceDragPointer = null;
            var set = equipmentPractice?.InfusionSet;
            if (set != null) set.CancelDrag();
        }
    }
}
