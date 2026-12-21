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

        void AddEquipmentPracticeButton(Hotspot spot)
        {
            var id = EquipmentForHotspot(spot);
            if (id == null) return;
            var device = environment.Equipment.Definitions.FirstOrDefault(item => item.id == id);
            if (device == null) return;
            if (PracticeTasks.For(device.kind) != null)
            {
                // Two boxes: the guided practice, and the same task as an exam.
                var modes = Box("practice-modes");
                modes.Add(ModeCard("practiceMode", "practiceModeNote", () => _ = OpenEquipmentPractice(spot, device, false), true));
                modes.Add(ModeCard("exam", "examModeNote", () => _ = OpenEquipmentPractice(spot, device, true), false));
                details.Add(modes);
            }
            else if (device.kind == CockpitChecklist.Kind)
                details.Add(Label("Use Training on the control bar to fly the takeoff.", "muted"));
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
            var areaView = project.editor.zones.Find(area => area.id == spot.zoneId)?.camera;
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
                // The monitor's keys and the sorting tray's item are small: their close view leaves the hand-rub stand
                // out (its button stays in the panel) so they show large.
                bool small = device.kind == "monitor" || prepared.WasteTray != null;
                var practiceView = FramePractice(small ? prepared.Working : prepared.Bounds, direction, device.kind == "pump" || small);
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
                piko?.SetPracticeAnchor(equipmentPractice.PikoAnchor);
                var session = equipmentPractice.Rig.Session;
                practiceGuide = EquipmentPracticeGuide.For(device);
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

                practiceBar = Box("toolbar");
                practiceBar.AddToClassList("equipment-practice-toolbar");
                var back = Button("←  Back to environment", ReturnFromEquipmentPractice, "back-button");
                back.tooltip = "Return to " + project.title;
                practiceBar.Add(back);
                practiceBar.Add(Box("toolbar-separator"));
                practiceBar.Add(Label(spot.title, "workspace-title"));
                practiceBar.Add(Label(practiceExam ? "Equipment exam" : "Equipment training", "mode-chip"));
                workspace.Insert(1, practiceBar);
                root.AddToClassList("equipment-practice-active");
                markerLayer.Clear();
                pins.Clear();
                UpdatePanels();
                RenderInspector();
                modeLabel.text = practiceExam ? "Equipment exam" : "Equipment training";
                contextLabel.text = "";
                var opening = device.kind == "bed" ? "Right-click to walk around the bed. Aim at a brake pedal, a handset key, the side rail or the curtain and press E, or click it."
                    : device.kind == "pump" ? "Use the pump itself: red power key, click the door, drag the infusion set in, ▲ ▼ and the green start key."
                    : device.kind == "monitor" ? "Use the keys under the screen: red silences, the bell starts the alarm demo, the circle arrow resets, green switches on or off. Touching the screen also silences an alarm."
                    : device.kind == "call" ? "Click the call unit to answer a call, or use the controls on the right."
                    : device.kind == "oxygen" ? "Click the flowmeter to plug it into the green O2 outlet, click the cannula to connect it, use − + to set the flow and click the clear tube to read the ball."
                    : device.kind == "hygiene" ? "Press the lever of the dispenser to take a dose of hand rub, then answer the questions on the right."
                    : device.kind == "waste" ? "Drag the item on the tray onto the container it belongs in."
                    : device.kind == "bp" ? "Click the cuff in the basket to wrap it around the arm, press the green START key and read the result."
                    : "Use the controls on the right.";
                // Tasks with a hand-hygiene step start at the hand-rub stand.
                if (equipmentPractice.HandRubStand != null && practiceGuide?.StartsWithHandRub == true)
                    opening = "Clean your hands first at the hand-rub stand on the left. " + opening;
                // The exam says only what is asked: the order and the hand hygiene are the learner's to know.
                if (practiceExam) opening = "Exam: do the task on your own. The steps are not shown and Piko does not help.";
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
        const float PracticeTopBar = 56, PracticeBar = 50, PracticeStatusBar = 28, PracticeInspector = 360;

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
            var aspect = widthInPractice / Mathf.Max(1f, heightInPractice);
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
            piko?.SetPracticeAnchor(null);
            practiceGuide = null;
            practiceExam = false;
            practiceCallAt = null;
            equipmentPractice?.Dispose();
            equipmentPractice = null;
            practiceReturnView = null;
            practiceReturnArea = null;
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
            var heading = Box("practice-guide-header");
            bool exam = practiceExam;
            heading.Add(Label(exam ? "EXAM" : "PRACTICE TASK", "eyebrow"));
            card.Add(heading);
            card.Add(Label(guide.Title, "training-heading"));
            card.Add(Label(guide.Goal, "practice-goal"));
            // How far along: the step number in practice, only a count in the exam (it does not give the steps away).
            int total = Mathf.Max(1, guide.Steps.Count), done = guide.Completed ? total : Mathf.Clamp(guide.CurrentStep, 0, total);
            if (guide.Steps.Count > 1)
            {
                var progress = Box("practice-progress");
                var fill = Box("practice-progress-fill"); fill.style.width = Length.Percent(100f * done / total);
                progress.Add(fill);
                card.Add(progress);
                card.Add(Label(guide.Completed ? "All " + total + " steps done"
                    : exam ? done + " of " + total + " steps done  ·  Mistakes allowed: " + PracticeExamMistakesAllowed
                    : "Step " + (done + 1) + " of " + total, "practice-progress-label"));
            }
            if (exam && !guide.Completed) card.Add(Label("Do it on your own, in the right order. Your mistakes are counted and shown at the end.", "practice-goal"));
            for (int i = 0; i < guide.Steps.Count && !exam; i++)
            {
                var step = Label((i + 1) + ".  " + guide.Steps[i], "practice-step");
                step.EnableInClassList("done", i < guide.CurrentStep);
                step.EnableInClassList("current", !guide.Completed && i == guide.CurrentStep);
                card.Add(step);
            }

            if (guide.Choices.Count > 0)
            {
                // A question for the current step: the abnormal monitor value, a hand hygiene moment or a reading's range.
                if (!string.IsNullOrEmpty(guide.Question)) card.Add(Label(guide.Question, "practice-goal"));
                var choices = Box("practice-choices");
                foreach (var choice in guide.Choices)
                {
                    string answer = choice.Id;
                    choices.Add(Button(choice.Label, () =>
                    {
                        guide.Answer(answer, session.Read(device.id));
                        RenderInspector();
                    }));
                }
                card.Add(choices);
            }

            // In practice the button lights up when it is time; in the exam it is always there and does not say when.
            if (guide.UsesHandRub && !guide.Completed && equipmentPractice?.HandRubStand != null)
                card.Add(exam ? Button("Use the hand-rub stand", UseHandRubStand)
                    : PracticeHintControl(Button("Use the hand-rub stand", UseHandRubStand), EquipmentAction.DispenseHandRub));

            if (device.kind == "call" && !guide.Completed)
            {
                var state = session.Read(device.id);
                if (practiceCallAt.HasValue)
                    card.Add(PracticeHintControl(Label("Waiting for the patient to call…", "practice-feedback"), EquipmentAction.Call));
                else if (state.CallActive) card.Add(Label("The call light is on. Answer it now.", "practice-feedback"));
                else card.Add(PracticeHintControl(Button("Start practice call", () =>
                {
                    // The patient calls after a short random wait, so the response time is meaningful.
                    practiceCallAt = Time.realtimeSinceStartup + UnityEngine.Random.Range(2f, 5f);
                    Message("Wait for the patient to call…");
                    RenderInspector();
                }, "primary"), EquipmentAction.Call));
            }

            if (exam)
            {
                if (guide.Completed)
                {
                    bool passed = guide.Mistakes <= PracticeExamMistakesAllowed;
                    var result = Label((passed ? "Exam · Passed" : "Exam · Not passed") + "  ·  Mistakes: " + guide.Mistakes, "practice-feedback");
                    result.EnableInClassList("success", passed);
                    card.Add(result);
                    if (!passed) card.Add(Label("Practise the steps with hints, then try the exam again.", "practice-goal"));
                }
                var examActions = Box("practice-actions");
                examActions.Add(Button(guide.Completed ? "Take the exam again" : "Restart exam", () => RestartPracticeTask(device, rig), guide.Completed ? "primary" : null));
                examActions.Add(Button("Switch to practice", () => SwitchPracticeMode(device)));
                card.Add(examActions);
                inspector.Add(card);
                return;
            }
            if (!string.IsNullOrEmpty(guide.Feedback))
            {
                var feedback = Label(guide.Feedback, "practice-feedback");
                feedback.EnableInClassList("success", guide.Completed);
                card.Add(feedback);
            }
            card.Add(Label("Mistakes: " + guide.Mistakes, "practice-mistakes"));
            var actions = Box("practice-actions");
            actions.Add(Button(guide.Completed ? "Practise again" : "Restart task", () => RestartPracticeTask(device, rig)));
            // Done with the steps: the same task as an exam is one click away.
            actions.Add(Button(guide.Completed ? "Take the exam" : "Switch to exam", () => SwitchPracticeMode(device), guide.Completed ? "primary" : null));
            card.Add(actions);
            inspector.Add(card);
        }

        // From practice to the exam of the same point, or back: the room opens again in the other mode.
        void SwitchPracticeMode(EquipmentDefinition device)
        {
            var spot = practiceSpot;
            bool toExam = !practiceExam;
            if (spot == null || busy) return;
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
            practiceGuide.CleanHands(equipmentPractice.Rig.Session.Read(device.id));
            if (practiceGuide.Completed) Message(practiceGuide.Feedback);
            else Message(string.IsNullOrEmpty(practiceGuide.Feedback) ? "Hands cleaned." : practiceGuide.Feedback);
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

        void DismissPracticeHint() => ShowPracticeHint(null);
        void PreparePracticeHint(PracticeHint hint) => piko?.PreparePracticeHint(hint?.Text);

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
            piko?.ShowPracticeHint(hint?.Text, newArrival: hint != null);
            practiceHighlight?.RemoveFromHierarchy();
            practiceHighlight = null;
            practiceHintParts = Array.Empty<(Transform, Renderer[])>();
            if (hint == null || equipmentPractice == null) return;

            practiceHintParts = equipmentPractice.HintTargets(hint)
                .Select(part => (part, part.GetComponentsInChildren<Renderer>())).ToArray();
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
            if (!practiceCallAt.HasValue || Time.realtimeSinceStartup < practiceCallAt.Value) return;
            practiceCallAt = null;
            var device = equipmentPractice.Rig.Definitions[0];
            // The learner may already have placed a call from the patient side.
            if (equipmentPractice.Rig.Session.Read(device.id).CallActive) { RenderInspector(); return; }
            if (equipmentPractice.Rig.Session.Execute(device.id, EquipmentAction.Call, out _))
                Message("The patient is calling. Answer the call at the unit.");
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
            var view = navigation.View;
            if (view.WorldToViewportPoint(above).z <= 0) { wasteTag.style.display = DisplayStyle.None; return; }
            var local = stage.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(stage.panel, above, view));
            wasteTagText.text = item.Title + "  ·  drag it to a container";
            wasteTag.style.display = DisplayStyle.Flex;
            float width = wasteTag.resolvedStyle.width > 0 ? wasteTag.resolvedStyle.width : 180;
            float height = wasteTag.resolvedStyle.height > 0 ? wasteTag.resolvedStyle.height : 28;
            var size = stage.contentRect.size;
            wasteTag.style.left = Mathf.Clamp(local.x - width / 2, 4, Mathf.Max(4, size.x - width - 4));
            wasteTag.style.top = Mathf.Clamp(local.y - height - 6, 4, Mathf.Max(4, size.y - height - 4));
        }

        // In a walkable room the learner walks with WASD like in the main room and uses
        // the part under the centre crosshair with E or a left click.
        void UpdatePracticeWalking()
        {
            bool captured = navigation.Captured;
            string hint = captured
                ? "Walking · WASD: move · Shift: faster · E or left-click: press what the dot is on · Esc: release cursor"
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
                        : kind == "bp" ? "Use the cuff, the green START key or the controls on the right."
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
