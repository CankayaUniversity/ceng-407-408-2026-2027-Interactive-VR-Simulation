using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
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
        string practiceReturnArea;
        EquipmentPracticeGuide practiceGuide;
        VisualElement practiceHighlight;
        PracticeHint activePracticeHint;
        BedDetail curtainHint;
        const string PracticeHintControlClass = "piko-practice-control";
        (Transform Part, Renderer[] Renderers)[] practiceHintParts = Array.Empty<(Transform, Renderer[])>();
        float? practiceCallAt;
        bool practiceSpectatorBefore;
        // The same room and task as the practice, as an exam: only what is asked, no steps, no Piko hints, no feedback
        // until the task is done; then a result with the mistakes.
        bool practiceExam;
        Hotspot practiceSpot;
        // Practice starts with the device's lesson in place of the task list; the first action on the device closes it.
        bool practiceLessonOpen;
        // At most this many mistakes passes the equipment exam.
        const int PracticeExamMistakesAllowed = 1;

        // Training rooms use soft shadows and sky/floor ambient light; the main room keeps its own lighting.
        struct LightingState
        {
            public UnityEngine.Rendering.AmbientMode Mode;
            public Color Flat, Sky, Equator, Ground;
            public LightShadows Shadows;
            public float Strength;
        }
        LightingState? lightingBeforePractice;

        void UsePracticeLighting(bool practice)
        {
            if (practice && lightingBeforePractice == null)
            {
                lightingBeforePractice = new LightingState
                {
                    Mode = RenderSettings.ambientMode, Flat = RenderSettings.ambientLight, Sky = RenderSettings.ambientSkyColor,
                    Equator = RenderSettings.ambientEquatorColor, Ground = RenderSettings.ambientGroundColor,
                    Shadows = environmentLight != null ? environmentLight.shadows : LightShadows.None,
                    Strength = environmentLight != null ? environmentLight.shadowStrength : 1
                };
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(.6f, .64f, .7f);
                RenderSettings.ambientEquatorColor = new Color(.5f, .52f, .55f);
                RenderSettings.ambientGroundColor = new Color(.33f, .32f, .31f);
                if (environmentLight != null) { environmentLight.shadows = LightShadows.Soft; environmentLight.shadowStrength = .75f; }
            }
            else if (!practice && lightingBeforePractice is LightingState before)
            {
                RenderSettings.ambientMode = before.Mode; RenderSettings.ambientLight = before.Flat;
                RenderSettings.ambientSkyColor = before.Sky; RenderSettings.ambientEquatorColor = before.Equator; RenderSettings.ambientGroundColor = before.Ground;
                if (environmentLight != null) { environmentLight.shadows = before.Shadows; environmentLight.shadowStrength = before.Strength; }
                lightingBeforePractice = null;
            }
        }

        bool AddEquipmentPracticeButton(Hotspot spot)
        {
            var id = EquipmentForHotspot(spot);
            if (id == null) return false;
            var device = environment.Equipment.Definitions.FirstOrDefault(item => item.id == id);
            if (device == null) return false;
            if (PracticeTasks.For(device.kind) != null)
            {
                // Two boxes: the guided practice, and the same task as an exam.
                var modes = Box("practice-modes");
                modes.Add(ModeCard("practiceMode", "practiceModeNote", () => _ = OpenEquipmentPractice(spot, device, false), true));
                modes.Add(ModeCard("exam", "examModeNote", () => _ = OpenEquipmentPractice(spot, device, true), false));
                details.Add(modes);
            }
            else if (device.kind == CockpitChecklist.Kind)
                details.Add(Label("Use Training at the top to fly the takeoff.", "muted"));
            else return false;
            return true;
        }

        // A point whose device is taught by one of the scene's lessons (the electronics lab) gets the same two boxes.
        void AddLessonButtons(Hotspot spot)
        {
            var training = TrainingForPoint(spot);
            if (training == null) return;
            var modes = Box("practice-modes");
            modes.Add(ModeCard("practiceMode", "practiceModeNote", () => BeginTraining(training.id, TrainingMode.Training), true));
            if (TrainingRun.HasExamSteps(training)) modes.Add(ModeCard("exam", "examModeNote", () => BeginTraining(training.id, TrainingMode.Exam), false));
            details.Add(modes);
        }

        // A box with the mode's name and one line on what it is like.
        Button ModeCard(string title, string note, Action open, bool primary)
        {
            var card = new Button(open);
            card.AddToClassList("practice-mode");
            if (primary) card.AddToClassList("primary");
            var name = new Label(TrainingCards.Get(TrainingLanguage, title)); name.AddToClassList("practice-mode-title");
            var line = new Label(TrainingCards.Get(TrainingLanguage, note)); line.AddToClassList("practice-mode-note");
            card.Add(name); card.Add(line);
            return card;
        }

        async Task OpenEquipmentPractice(Hotspot spot, EquipmentDefinition device, bool exam)
        {
            if (busy || editing || Running || equipmentPractice != null) return;
            practiceExam = exam;
            practiceSpot = spot;
            var areaView = spot == null ? null : project.editor.zones.Find(area => area.id == spot.zoneId)?.camera;
            var (returnView, returnArea) = CaptureTrainingReturn();

            var cancellation = new CancellationTokenSource();
            practiceLoading = cancellation;
            busy = true;
            StopPreviewMove(); navigation.ReleasePointer();
            Message("Opening equipment training…");
            EquipmentPracticeScene prepared = null;
            try
            {
                prepared = await environment.CreatePractice(device, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                practiceReturnView = returnView;
                practiceReturnArea = returnArea;
                var reference = areaView ?? returnView;
                // A library device faces +Z in its training room whatever its turn in the room, and the
                // instructor's saved view may show it from any side: look at it from the front instead.
                if (device.library != null)
                {
                    var centre = prepared.Bounds.center;
                    reference = new Pose { position = Coordinates.ToSource(centre + new Vector3(.45f, .5f, 1.6f)), target = Coordinates.ToSource(centre), fovDegrees = reference.fovDegrees };
                }
                var direction = Coordinates.ToUnity(reference.position) - Coordinates.ToUnity(reference.target);
                prepared.AddProps(direction);
                // Show the bin labels and the surface of the sorting tray in the same close view.
                if (prepared.WasteTray != null)
                    direction = prepared.WasteTray.transform.forward + Vector3.up * .95f;
                // Everything the task uses is in view, the hand-rub stand too: small devices still get a close view.
                bool small = device.kind == "monitor" || prepared.WasteTray != null;
                var practiceView = FramePractice(prepared.Bounds, direction, !prepared.Walkable || small);
                if (prepared.WasteTray != null)
                {
                    // The tray is the rightmost thing of the view: move everything left, clear of the task card.
                    Vector3 from = Coordinates.ToUnity(practiceView.position), to = Coordinates.ToUnity(practiceView.target);
                    var stageSize = stage.contentRect.size;
                    float wide = 2 * (to - from).magnitude * Mathf.Tan(practiceView.fovDegrees * Mathf.Deg2Rad / 2) * (stageSize.y > 0 ? stageSize.x / stageSize.y : 1.6f);
                    var shift = Vector3.Cross(Vector3.up, (to - from).normalized).normalized * (wide * .1f);
                    practiceView.position = Coordinates.ToSource(from + shift); practiceView.target = Coordinates.ToSource(to + shift);
                }
                if (prepared.Walkable)
                {
                    // Start at standing eye height, so capturing the mouse to walk does not jump the view.
                    var eye = Coordinates.ToUnity(practiceView.position);
                    eye.y = navigation.EyeHeight;
                    practiceView.position = Coordinates.ToSource(eye);
                }
                prepared.BuildRoom(Coordinates.ToUnity(practiceView.position));
                ResetHotspotVideo();
                equipmentPractice = prepared;
                prepared = null;
                // Piko flies along into the room; the old standing model is only for when he is not in the scene.
                bool pikoFlies = pikoScene != null && pikoScene.Present;
                piko?.SetPracticeAnchor(pikoFlies ? null : equipmentPractice.PikoAnchor);
                var session = equipmentPractice.Rig.Session;
                practiceGuide = EquipmentPracticeGuide.For(device, teach: !practiceExam);
                practiceLessonOpen = !practiceExam && practiceGuide != null && DeviceLessons.For(device.kind) != null;
                if (practiceGuide != null && practiceExam) practiceGuide.Start(session.Read(device.id));
                else if (practiceGuide != null)
                {
                    practiceGuide.Start(session.Read(device.id));
                    practiceGuide.PikoHintChanged += ShowPracticeHint;
                    practiceGuide.PikoHintLikely += PreparePracticeHint;
                    piko?.WarmPracticeVoice();
                    if (piko != null) piko.PracticeHintDismissed += DismissPracticeHint;
                }
                session.Performed += OnPracticePerformed;
                session.Rejected += OnPracticeRejected;
                environment.Root.SetActive(false);
                equipmentPractice.Root.SetActive(true);
                UsePracticeLighting(true);
                practiceSpectatorBefore = navigation.Spectator;
                if (equipmentPractice.Walkable)
                {
                    navigation.Spectator = false;
                    root.AddToClassList("practice-walkable");
                }
                navigation.Apply(practiceView);
                if (pikoFlies) pikoScene.EnterPractice(equipmentPractice.RoomBounds, equipmentPractice.Working,
                    Coordinates.ToUnity(practiceView.target) - Coordinates.ToUnity(practiceView.position), practiceExam);

                practiceBar = Box("toolbar");
                practiceBar.AddToClassList("equipment-practice-toolbar");
                var back = Button("←  Back to environment", ReturnFromEquipmentPractice, "back-button");
                back.tooltip = "Return to " + project.title;
                practiceBar.Add(back);
                practiceBar.Add(Box("toolbar-separator"));
                practiceBar.Add(Label(spot?.title ?? device.title, "workspace-title"));
                practiceBar.Add(Label(practiceExam ? "Equipment exam" : "Equipment training", "mode-chip"));
                if (practiceLessonOpen)
                {
                    var about = Button(TrainingCards.Get(TrainingLanguage, "aboutDevice"), () => ShowPracticeLesson(!practiceLessonOpen));
                    about.name = "practice-about";
                    practiceBar.Add(about);
                }
                workspace.Insert(1, practiceBar);
                root.AddToClassList("equipment-practice-active");
                markerLayer.Clear();
                pins.Clear();
                UpdatePanels();
                RenderInspector();
                modeLabel.text = practiceExam ? "Equipment exam" : "Equipment training";
                contextLabel.text = "";
                var opening = device.kind == "bed" ? "Right-click to walk. Click a pedal, a handset key, the rail or the curtain."
                    : device.kind == "pump" ? "Use the pump itself: power, door, set, ▲ ▼, start."
                    : device.kind == "monitor" ? "Use the keys under the screen."
                    : device.kind == "call" ? "Wait for the call light, then press the unit."
                    : device.kind == "oxygen" ? "Click the flowmeter, the cannula, − + and the clear tube."
                    : device.kind == "hygiene" ? "Press the lever of the dispenser."
                    : device.kind == "waste" ? "Drag the item on the tray onto its container."
                    : device.kind == "bp" ? "Wrap the cuff on the arm, then press START."
                    : "Use the equipment in the room.";
                if (equipmentPractice.HandRubStand != null && practiceGuide?.StartsWithHandRub == true)
                    opening = "Clean your hands at the hand-rub stand first. " + opening;
                if (practiceExam) opening = "Exam: do the task on your own.";
                Message(opening);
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

        // The practice room's layout around its stage (Studio.uss .studio-below-bar, DesktopControls.uss .toolbar,
        // .statusbar and .inspector): Studio's top bar, the room's own bar and the status bar; the inspector beside it.
        const float PracticeTopBar = 56, PracticeBar = 50, PracticeStatusBar = 28, PracticeInspector = 0;

        Pose FramePractice(Bounds bounds, Vector3 towardViewer, bool closeUp)
        {
            const float fov = 42f;
            var direction = towardViewer.normalized;
            float widthInPractice = stage.contentRect.width, heightInPractice = stage.contentRect.height;
            if (PreviewLayout)
            {
                // Preview fills the window; the practice room brings the bars and the inspector back.
                widthInPractice = root.contentRect.width - PracticeInspector;
                heightInPractice = root.contentRect.height - PracticeTopBar - PracticeBar - PracticeStatusBar;
            }
            // The explorer closes during training and the open inspector stays in place.
            else if (closeUp && sidebar.resolvedStyle.display != DisplayStyle.None)
                widthInPractice += sidebar.layout.width;
            // The camera can be narrower than the UI (e.g. an editor Game view with a different aspect).
            // Fit the props to the narrower view so the hand-rub stand stays reachable.
            var aspect = Mathf.Min(widthInPractice / Mathf.Max(1f, heightInPractice), navigation.View.aspect);
            float vertical = fov * .5f * Mathf.Deg2Rad;
            float horizontal = Mathf.Atan(Mathf.Tan(vertical) * Mathf.Max(.25f, aspect));
            float angle = Mathf.Min(vertical, horizontal);
            float distance = Mathf.Max(.3f, bounds.extents.magnitude) / Mathf.Sin(angle) * 1.06f;
            if (closeUp)
            {
                // Fit the equipment and its tray in the view. Leave a margin for dragging items and open lids.
                var toView = Quaternion.Inverse(Quaternion.LookRotation(-direction, Vector3.up));
                float height = Mathf.Tan(vertical) * .88f;
                float width = Mathf.Tan(horizontal) * .88f;
                distance = .38f;
                for (int i = 0; i < 8; i++)
                {
                    var extents = bounds.extents;
                    var corner = toView * new Vector3((i & 1) == 0 ? -extents.x : extents.x,
                        (i & 2) == 0 ? -extents.y : extents.y, (i & 4) == 0 ? -extents.z : extents.z);
                    distance = Mathf.Max(distance, Mathf.Max(Mathf.Abs(corner.x) / width, Mathf.Abs(corner.y) / height) - corner.z);
                }
            }
            return new Pose
            {
                position = Coordinates.ToSource(bounds.center + direction * distance),
                target = Coordinates.ToSource(bounds.center),
                fovDegrees = fov
            };
        }

        void ReturnFromEquipmentPractice()
        {
            if (equipmentPractice == null) return;
            var returnView = practiceReturnView;
            var returnArea = practiceReturnArea;
            ClearEquipmentPractice();
            environment.Root.SetActive(true);
            previewFocus = null;
            activeArea = returnArea;
            piko?.SetActiveArea(activeArea);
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
                navigation.ReleasePointer();
                navigation.Spectator = practiceSpectatorBefore;
                if (crosshair != null) crosshair.style.display = DisplayStyle.None;
            }
            root?.RemoveFromClassList("practice-walkable");
            wasteTag?.RemoveFromHierarchy();
            UsePracticeLighting(false);
            if (practiceGuide != null && !practiceExam)
            {
                practiceGuide.PikoHintChanged -= ShowPracticeHint;
                practiceGuide.PikoHintLikely -= PreparePracticeHint;
                if (piko != null) piko.PracticeHintDismissed -= DismissPracticeHint;
            }
            DismissPracticeHint();
            pikoScene?.LeavePractice();
            piko?.SetPracticeAnchor(null);
            practiceGuide = null;
            practiceExam = false;
            practiceLessonOpen = false;
            practiceCallAt = null;
            equipmentPractice?.Dispose();
            equipmentPractice = null;
            practiceReturnView = null;
            practiceReturnArea = null;
            practiceBar?.RemoveFromHierarchy();
            practiceBar = null;
            practiceOverlay?.RemoveFromHierarchy();
            practiceOverlay = null;
            root?.RemoveFromClassList("equipment-practice-active");
        }

        // The practice room has no side panel: like a headset view, everything is in the room. A see-through task list
        // in the corner of the view, a question card when the step asks one, and the result card in the middle at the
        // end. The equipment itself is used for every step.
        VisualElement practiceOverlay;

        void RenderEquipmentPractice()
        {
            var rig = equipmentPractice.Rig;
            var device = rig.Definitions[0];
            inspector.Clear();
            if (practiceOverlay == null)
            {
                practiceOverlay = Box("practice-overlay");
                practiceOverlay.pickingMode = PickingMode.Ignore;
            }
            if (practiceOverlay.parent != stage) stage.Add(practiceOverlay);
            practiceOverlay.Clear();
            if (practiceGuide != null) AddPracticeGuide(device, rig);
        }

        void AddPracticeGuide(EquipmentDefinition device, EquipmentRig rig)
        {
            var guide = practiceGuide;
            var session = rig.Session;
            bool exam = practiceExam;
            int total = Mathf.Max(1, guide.Steps.Count), done = guide.Completed ? total : Mathf.Clamp(guide.CurrentStep, 0, total);

            // The task list: what to do, how far along, and (in practice) each step ticked off.
            var card = Box("practice-tasks");
            card.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            var head = Box("practice-tasks-head"); head.pickingMode = PickingMode.Ignore;
            var mode = Label(exam ? "EXAM" : "PRACTICE", "practice-tasks-mode"); mode.pickingMode = PickingMode.Ignore;
            var count = Label(done + " / " + total, "practice-tasks-count"); count.pickingMode = PickingMode.Ignore;
            head.Add(mode); head.Add(count);
            card.Add(head);
            var title = Label(guide.Title, "practice-tasks-title"); title.pickingMode = PickingMode.Ignore;
            card.Add(title);
            var progress = Box("practice-tasks-bar"); progress.pickingMode = PickingMode.Ignore;
            var fill = Box("practice-tasks-fill"); fill.pickingMode = PickingMode.Ignore;
            fill.style.width = Length.Percent(100f * done / total);
            progress.Add(fill);
            card.Add(progress);
            var lesson = !exam && practiceLessonOpen && !guide.Completed ? DeviceLessons.For(device.kind) : null;
            if (lesson != null) AddPracticeLesson(card, lesson);
            else if (!exam)
            {
                // A window of the list around the current step: the last one done, the current one, the next few.
                int from = guide.Completed ? Mathf.Max(0, guide.Steps.Count - 5) : Mathf.Max(0, guide.CurrentStep - 1);
                int to = Mathf.Min(guide.Steps.Count, from + 5);
                for (int i = from; i < to; i++)
                {
                    bool finished = i < guide.CurrentStep || guide.Completed, current = !guide.Completed && i == guide.CurrentStep;
                    var row = Label((finished ? "✓  " : current ? "›  " : "    ") + guide.Steps[i], "practice-task");
                    row.pickingMode = PickingMode.Ignore;
                    row.EnableInClassList("done", finished);
                    row.EnableInClassList("current", current);
                    card.Add(row);
                    var why = current ? guide.Note?.In(TrainingLanguage) : null;
                    if (string.IsNullOrEmpty(why)) continue;
                    var reason = Label(why, "practice-task-note"); reason.pickingMode = PickingMode.Ignore;
                    card.Add(reason);
                }
            }
            else if (!guide.Completed)
            {
                var goal = Label(guide.Goal, "practice-task"); goal.pickingMode = PickingMode.Ignore;
                goal.AddToClassList("current");
                card.Add(goal);
            }
            if (guide.Mistakes > 0 && !guide.Completed)
            {
                var mistakes = Label((exam ? "Mistakes: " + guide.Mistakes + " (allowed " + PracticeExamMistakesAllowed + ")" : "Mistakes: " + guide.Mistakes), "practice-tasks-mistakes");
                mistakes.pickingMode = PickingMode.Ignore;
                card.Add(mistakes);
            }
            WindowBody.Wrap(card, 3, lesson != null ? 1 : 0);
            practiceOverlay.Add(card);
            Movable(card, "practice-tasks");

            // Practice explains where the exam asks: the text to read, and Continue.
            if (guide.Teaching && lesson == null && guide.Reading(session.Read(device.id)) is LocalText reading)
            {
                var read = Box("practice-question"); read.AddToClassList("practice-reading");
                read.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
                read.Add(Label(reading.In(TrainingLanguage), "practice-reading-text"));
                var go = Button(TrainingCards.Get(TrainingLanguage, "continue"), () =>
                {
                    guide.Continue(session.Read(device.id));
                    RenderInspector();
                }, "primary");
                go.name = "practice-continue";
                read.Add(go);
                WindowBody.Wrap(read, 0, 1);
                practiceOverlay.Add(read);
                Movable(read, "practice-question");
            }

            // A question for the current step (the abnormal monitor value, a hand hygiene moment, a reading's range).
            if (!guide.Teaching && guide.Choices.Count > 0 && !guide.Completed)
            {
                var ask = Box("practice-question");
                ask.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
                var prompt = !string.IsNullOrEmpty(guide.Question) ? guide.Question
                    : guide.CurrentStep < guide.Steps.Count ? guide.Steps[guide.CurrentStep] : null;
                if (!string.IsNullOrEmpty(prompt)) ask.Add(Label(prompt, "practice-question-text"));
                var choices = Box("practice-question-choices");
                foreach (var choice in guide.Choices)
                {
                    string answer = choice.Id;
                    choices.Add(Button(choice.Label, () =>
                    {
                        guide.Answer(answer, session.Read(device.id));
                        RenderInspector();
                    }));
                }
                ask.Add(choices);
                WindowBody.Wrap(ask, 0, 0);
                practiceOverlay.Add(ask);
                Movable(ask, "practice-question");
            }

            if (!guide.Completed) return;
            // The end, in the middle of the view: the result and what to do next.
            var end = Box("practice-done");
            end.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            bool passed = !exam || guide.Mistakes <= PracticeExamMistakesAllowed;
            var verdict = Label(exam ? (passed ? "Exam passed" : "Exam not passed") : "Practice complete", "practice-done-title");
            verdict.EnableInClassList("passed", passed);
            end.Add(verdict);
            var note = guide.Mistakes == 0 ? "No mistakes." : guide.Mistakes == 1 ? "1 mistake." : guide.Mistakes + " mistakes.";
            // The task's own result line (a response time, a reading) comes first when it has one.
            if (!string.IsNullOrWhiteSpace(guide.Feedback) && guide.Feedback.Length < 120)
                note = guide.Feedback.IndexOf("mistake", StringComparison.OrdinalIgnoreCase) >= 0 ? guide.Feedback.Trim() : guide.Feedback.Trim() + "  ·  " + note;
            end.Add(Label(note, "practice-done-note"));
            var next = Box("practice-done-actions");
            if (exam)
            {
                next.Add(Button("Try again", () => RestartPracticeTask(device, rig), passed ? null : "primary"));
                next.Add(Button("Practise", () => SwitchPracticeMode(device)));
            }
            else
            {
                next.Add(Button("Practise again", () => RestartPracticeTask(device, rig)));
                next.Add(Button("Take the exam", () => SwitchPracticeMode(device), "primary"));
            }
            next.Add(Button("Back to the scene", ReturnFromEquipmentPractice, exam && passed ? "primary" : null));
            end.Add(next);
            practiceOverlay.Add(end);
            Movable(end, "practice-done");
        }

        // What the device is for, how it works and how it is used, then the button that shows the steps.
        void AddPracticeLesson(VisualElement card, DeviceLesson lesson)
        {
            foreach (var (title, text) in lesson.Parts)
            {
                var heading = Label(title.In(TrainingLanguage), "practice-lesson-title"); heading.pickingMode = PickingMode.Ignore;
                var words = Label(text.In(TrainingLanguage), "practice-lesson-text"); words.pickingMode = PickingMode.Ignore;
                card.Add(heading); card.Add(words);
            }
            var start = Button(TrainingCards.Get(TrainingLanguage, "startPractice"), () => ShowPracticeLesson(false), "primary");
            start.name = "practice-start";
            card.Add(start);
        }

        void ShowPracticeLesson(bool open)
        {
            if (equipmentPractice == null || practiceGuide == null) return;
            practiceLessonOpen = open && !practiceGuide.Completed;
            RenderInspector();
        }

        // From practice to the exam of the same point, or back: the room opens again in the other mode.
        void SwitchPracticeMode(EquipmentDefinition device)
        {
            var spot = practiceSpot;
            bool toExam = !practiceExam;
            if (busy) return;
            ReturnFromEquipmentPractice();
            _ = OpenEquipmentPractice(spot, device, toExam);
        }

        void RestartPracticeTask(EquipmentDefinition device, EquipmentRig rig)
        {
            practiceCallAt = null;
            // Reset first, then start the guide again so the reset itself is not scored.
            rig.Session.Execute(device.id, EquipmentAction.Reset, out _);
            practiceGuide?.Start(rig.Session.Read(device.id));
            Message(practiceExam ? "Exam restarted." : "Practice task restarted.");
            RenderInspector();
        }

        // Hand hygiene at the stand beside the device. It is not a device control, so it is not scored by the session.
        void UseHandRubStand()
        {
            if (equipmentPractice == null || practiceGuide == null) return;
            equipmentPractice.HandRubStand?.Pump();
            equipmentPractice.Rig.GetComponent<EquipmentAudio>()?.PlayHandRub();
            var device = equipmentPractice.Rig.Definitions[0];
            practiceLessonOpen = false;
            practiceGuide.CleanHands(equipmentPractice.Rig.Session.Read(device.id));
            if (practiceGuide.Completed) Message(practiceGuide.Feedback);
            else Message(string.IsNullOrEmpty(practiceGuide.Feedback) ? "Hands cleaned." : practiceGuide.Feedback);
            RenderInspector();
        }

        void OnPracticePerformed(EquipmentEvent evt)
        {
            practiceLessonOpen = false;
            practiceGuide?.Observe(evt, Time.realtimeSinceStartupAsDouble);
            if (practiceGuide?.Completed == true) Message(practiceGuide.Feedback);
            RenderInspector();
        }

        void OnPracticeRejected(EquipmentRejection rejection)
        {
            practiceLessonOpen = false;
            practiceGuide?.Reject(rejection);
            RenderInspector();
        }

        void DismissPracticeHint() => ShowPracticeHint(null);
        void PreparePracticeHint(PracticeHint hint)
        {
            if (pikoScene != null && pikoScene.Present) pikoScene.Prepare(hint?.Text);
            else piko?.PreparePracticeHint(hint?.Text);
        }

        T PracticeHintControl<T>(T control, EquipmentAction action) where T : VisualElement
        {
            control.EnableInClassList(PracticeHintControlClass, activePracticeHint?.Control == action);
            return control;
        }

        void ShowPracticeHint(PracticeHint hint)
        {
            activePracticeHint = hint;
            curtainHint = null;
            inspector?.Query(className: PracticeHintControlClass).ForEach(control => control.RemoveFromClassList(PracticeHintControlClass));
            bool pikoFlies = pikoScene != null && pikoScene.Present && equipmentPractice != null;
            if (!pikoFlies) piko?.ShowPracticeHint(hint?.Text, newArrival: hint != null);
            practiceHighlight?.RemoveFromHierarchy();
            practiceHighlight = null;
            practiceHintParts = Array.Empty<(Transform, Renderer[])>();
            if (hint == null || equipmentPractice == null) { if (pikoFlies) pikoScene.PracticeHint(null, null); return; }

            practiceHintParts = equipmentPractice.HintTargets(hint)
                .Select(part => (part, part.GetComponentsInChildren<Renderer>())).ToArray();
            if (pikoFlies)
            {
                Bounds? where = null;
                foreach (var (_, renderers) in practiceHintParts)
                    foreach (var r in renderers)
                        if (where is Bounds b) { b.Encapsulate(r.bounds); where = b; } else where = r.bounds;
                pikoScene.PracticeHint(hint.Text, where);
            }
            if (practiceHintParts.Length == 0) return;
            if (hint.Control == EquipmentAction.ToggleCurtain)
                curtainHint = equipmentPractice.Root.GetComponentInChildren<BedDetail>();

            practiceHighlight = Box("piko-control-highlight");
            practiceHighlight.pickingMode = PickingMode.Ignore;
            var rim = Box("piko-control-highlight-rim");
            rim.pickingMode = PickingMode.Ignore;
            practiceHighlight.Add(rim);
            markerLayer.Add(practiceHighlight);
            UpdatePracticeHighlight();
        }

        void UpdatePracticeHighlight()
        {
            if (practiceHighlight == null) return;
            var camera = navigation.View;
            var size = markerLayer.contentRect.size;
            if (size.x <= 0 || size.y <= 0) return;
            var eye = camera.transform.position;
            var viewport = new Rect(Vector2.zero, size);
            float bestScore = float.PositiveInfinity;
            Rect best = default;

            void Consider(Transform part, Bounds target, float preference = 0)
            {
                if (!TryProjectBounds(target, size, out var projected) || !viewport.Overlaps(projected)) return;
                var offset = target.center - eye;
                float distance = offset.magnitude;
                bool blocked = Physics.Raycast(eye, offset, out var hit, distance, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) &&
                    !hit.transform.IsChildOf(part) && !part.IsChildOf(hit.transform);
                // A partly hidden surface can still be the right control. Prefer a clear projection when possible.
                float score = distance + preference + (blocked ? camera.farClipPlane : 0);
                if (score >= bestScore) return;
                bestScore = score;
                best = Rect.MinMaxRect(Mathf.Max(0, projected.xMin), Mathf.Max(0, projected.yMin),
                    Mathf.Min(size.x, projected.xMax), Mathf.Min(size.y, projected.yMax));
            }

            foreach (var (part, renderers) in practiceHintParts)
            {
                if (curtainHint != null)
                {
                    bool track = part.name == "Curtain track";
                    foreach (var section in curtainHint.CurtainHintBounds(track))
                        Consider(part, section, track ? 2f : 0f);
                    continue;
                }
                Bounds? bounds = null;
                foreach (var renderer in renderers)
                {
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    if (bounds is Bounds current) { current.Encapsulate(renderer.bounds); bounds = current; }
                    else bounds = renderer.bounds;
                }
                if (bounds is Bounds target) Consider(part, target);
            }
            bool visible = bestScore < float.PositiveInfinity;
            practiceHighlight.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;

            float pulse = .5f + .5f * Mathf.Cos(Time.unscaledTime * 2 * Mathf.PI / .9f);
            float horizontal = Mathf.Max(22, best.width + 16) + pulse * 10;
            float vertical = Mathf.Max(22, best.height + 16) + pulse * 10;
            practiceHighlight.style.left = Mathf.Clamp(best.center.x - horizontal / 2, 0, Mathf.Max(0, size.x - horizontal));
            practiceHighlight.style.top = Mathf.Clamp(best.center.y - vertical / 2, 0, Mathf.Max(0, size.y - vertical));
            practiceHighlight.style.width = horizontal;
            practiceHighlight.style.height = vertical;
            practiceHighlight.style.opacity = .4f + pulse * .6f;
        }

        void UpdateEquipmentPractice()
        {
            if (equipmentPractice.Walkable) UpdatePracticeWalking();
            UpdatePracticeHighlight();
            UpdateWasteTag();
            StartPracticeCall();
            if (!practiceCallAt.HasValue || Time.realtimeSinceStartup < practiceCallAt.Value) return;
            practiceCallAt = null;
            var device = equipmentPractice.Rig.Definitions[0];
            // The learner may already have placed a call from the patient side.
            if (equipmentPractice.Rig.Session.Read(device.id).CallActive) { RenderInspector(); return; }
            if (equipmentPractice.Rig.Session.Execute(device.id, EquipmentAction.Call, out _))
                Message("The patient is calling. Answer the call at the unit.");
        }

        // The patient calls by themselves after a short random wait (a real call does not wait for a button), once
        // the hands are clean when the task starts with hand hygiene; the response time is measured from the call.
        void StartPracticeCall()
        {
            // The patient does not call while the learner still reads the lesson.
            if (practiceLessonOpen || practiceCallAt.HasValue || practiceGuide == null || practiceGuide.Completed) return;
            var device = equipmentPractice.Rig.Definitions[0];
            if (device.kind != "call") return;
            if (practiceGuide.StartsWithHandRub && !practiceGuide.HandsClean) return;
            if (equipmentPractice.Rig.Session.Read(device.id).CallActive) return;
            if (practiceGuide.CurrentStep > 0 && !practiceGuide.StartsWithHandRub) return;
            practiceCallAt = Time.realtimeSinceStartup + UnityEngine.Random.Range(2.5f, 5f);
        }

        // The name of the item on the sorting tray, just above it: the item is small in the view, so it says what it is.
        VisualElement wasteTag;
        Label wasteTagText;
        void UpdateWasteTag()
        {
            var tray = equipmentPractice?.WasteTray;
            var item = tray != null && !tray.Dragging ? tray.Current : null;
            if (item == null || stage.panel == null)
            {
                if (wasteTag != null) wasteTag.style.display = DisplayStyle.None;
                return;
            }
            if (wasteTag == null)
            {
                wasteTag = Box("waste-tag"); wasteTag.pickingMode = PickingMode.Ignore;
                wasteTagText = Label("", "waste-tag-text"); wasteTagText.pickingMode = PickingMode.Ignore;
                wasteTag.Add(wasteTagText);
            }
            if (wasteTag.parent != stage) stage.Add(wasteTag);
            var above = tray.Holder.position + Vector3.up * .12f;
            // The stage displays the camera texture, including in the editor's test window.
            var viewport = navigation.View.WorldToViewportPoint(above);
            if (viewport.z <= 0) { wasteTag.style.display = DisplayStyle.None; return; }
            var size = stage.contentRect.size;
            var local = new Vector2(viewport.x * size.x, (1 - viewport.y) * size.y);
            wasteTagText.text = item.Title + "  ·  drag it to a container";
            wasteTag.style.display = DisplayStyle.Flex;
            float width = wasteTag.resolvedStyle.width > 0 ? wasteTag.resolvedStyle.width : 180;
            float height = wasteTag.resolvedStyle.height > 0 ? wasteTag.resolvedStyle.height : 28;
            wasteTag.style.left = Mathf.Clamp(local.x - width / 2, 4, Mathf.Max(4, size.x - width - 4));
            wasteTag.style.top = Mathf.Clamp(local.y - height - 6, 4, Mathf.Max(4, size.y - height - 4));
        }

        // In a walkable room the learner walks with WASD like in the main room and uses
        // the part under the centre crosshair with E or a left click.
        void UpdatePracticeWalking()
        {
            bool captured = navigation.Captured;
            string hint = captured
                ? "Walking · WASD: move · Shift: faster · E or left-click: press what the dot is on · Right-click or Esc: free the mouse"
                : "Right-click: walk around the bed · Click a brake pedal, handset key, the side rail or the curtain to use it";
            if (movementHelp.text != hint) movementHelp.text = hint;
            if (crosshair != null && (crosshair.style.display == DisplayStyle.Flex) != captured)
            {
                crosshair.style.display = captured ? DisplayStyle.Flex : DisplayStyle.None;
                if (captured) crosshair.BringToFront();
            }
            if (!captured || busy || modal != null) return;
            bool clicked = Mouse.current?.leftButton.wasPressedThisFrame == true;
            bool use = Keyboard.current?.eKey.wasPressedThisFrame == true;
            if (clicked || use) UsePracticeSurface(navigation.View.ViewportPointToRay(new Vector3(.5f, .5f)), -1);
        }

        // The first thing under the pointer, except that the curtain gives way to a bed control right behind it
        // (a handset key, a pedal, the rail): seen through the closed curtain, those are what the learner aims at.
        bool PracticeRaycast(EquipmentRig rig, Ray ray, out RaycastHit hit)
        {
            var hits = Physics.RaycastAll(ray, navigation.View.farClipPlane, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
            hit = default;
            if (hits.Length == 0) return false;
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            hit = hits[0];
            if (BedControl.Find(hit.transform)?.Action != EquipmentAction.ToggleCurtain || hit.transform.name != "Curtain fabric") return true;
            for (int i = 1; i < hits.Length; i++)
            {
                var behind = hits[i].transform;
                if (behind.name == "Curtain fabric") continue;
                var id = rig.FindEquipment(behind);
                if (id == null) break;
                bool control = behind.GetComponentInParent<BedHandsetKey>() != null
                    || (BedControl.Find(behind) is BedControl c && c.Action != EquipmentAction.ToggleCurtain)
                    || rig.SurfaceAction(behind, id) is EquipmentAction a && a != EquipmentAction.ToggleCurtain;
                if (control) { hit = hits[i]; return true; }
            }
            return true;
        }

        void UsePracticeSurface(Ray ray, int pointerId)
        {
            var rig = equipmentPractice.Rig;
            if (PracticeRaycast(rig, ray, out var hit) && hit.transform.IsChildOf(equipmentPractice.Root.transform))
            {
                var set = equipmentPractice.InfusionSet;
                if (set != null && hit.transform == set.transform && pointerId >= 0)
                {
                    set.BeginDrag(ray, navigation.View);
                    practiceDragPointer = pointerId;
                    stage.CapturePointer(pointerId);
                    Message("Drag the infusion set into the open pump and release it.");
                    return;
                }
                var tray = equipmentPractice.WasteTray;
                if (tray != null && hit.transform.IsChildOf(tray.Holder) && tray.Current != null && pointerId >= 0)
                {
                    tray.BeginDrag(ray, navigation.View);
                    practiceDragPointer = pointerId;
                    stage.CapturePointer(pointerId);
                    Message("Drag the " + tray.Current.Title.ToLowerInvariant() + " onto the right container and release it.");
                    return;
                }
                if (HandRubStand.Find(hit.transform) != null) { UseHandRubStand(); return; }
                var id = rig.FindEquipment(hit.transform);
                if (id == null || UseHandsetKey(rig, hit, id)) return;
                var key = PumpKey.Find(hit.transform);
                key?.Press();
                BedControl.Find(hit.transform)?.Press();
                DeviceControl.Find(hit.transform)?.Press();
                var kind = rig.Definitions[0].kind;
                var action = kind == "call" ? EquipmentAction.Acknowledge : rig.SurfaceAction(hit.transform, id);
                if (action == null)
                {
                    practiceGuide?.MissedControl(rig.Session.Read(id));
                    RenderInspector();
                    Message(key != null ? key.Role == PumpKeyRole.Start ? "The infusion demo is already running." :
                            key.Role == PumpKeyRole.Pause ? "The infusion demo is not running." : "Use the ▲ ▼ keys to set the rate."
                        : kind == "pump" ? "Use the red power key, the door, the set, ▲ ▼ or the green start key."
                        : kind == "monitor" ? "Keys under the screen: red silences the alarm, the bell starts the alarm demo, the circle arrow resets, green switches on or off."
                        : kind == "bed" ? "Aim at a red brake pedal, a key on the handset at the footboard, the movable side rail or the curtain."
                        : kind == "oxygen" ? "Use the flowmeter, its − + keys, the clear tube or the nasal cannula."
                        : kind == "hygiene" ? "Press the lever under the dispenser."
                        : kind == "waste" ? "Drag the item on the tray onto a container."
                        : kind == "bp" ? "Use the cuff or the green START key."
                        : "Use the equipment in the room.");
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
            if (evt.pointerId != practiceDragPointer) return;
            var tray = equipmentPractice?.WasteTray;
            if (tray != null && tray.Dragging) { tray.DragTo(StageRay(evt.position)); evt.StopPropagation(); return; }
            var set = equipmentPractice?.InfusionSet;
            if (set == null || !set.Dragging) return;
            set.DragTo(StageRay(evt.position));
            evt.StopPropagation();
        }

        void OnStagePointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != practiceDragPointer) return;
            var tray = equipmentPractice?.WasteTray;
            if (tray != null && tray.Dragging)
            {
                EndPracticeDrag();
                evt.StopPropagation();
                DropWaste(tray, tray.EndDrag(StageRay(evt.position)));
                return;
            }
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

        // A waste item released over a container goes in if it belongs there; a wrong container is refused and scored.
        void DropWaste(WasteTray tray, WasteBin? bin)
        {
            var rig = equipmentPractice.Rig;
            var id = rig.Definitions[0].id;
            if (bin == null) { Message("The item went back to the tray. Release it over a container."); return; }
            var item = tray.Current;
            bool accepted = rig.Session.Execute(id, WasteItems.ActionFor(bin.Value), out var feedback);
            Message(accepted ? item.Title + " → " + WasteItems.Title(bin.Value) : feedback);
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
            equipmentPractice?.WasteTray?.CancelDrag();
        }
    }
}
