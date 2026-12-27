#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The TrainingRunner component and the shared training cards (spec 2026-12-18-component-architecture.md, 6.2-6.3).
    public sealed class TrainingRunnerTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<SceneSession> sessions = new List<SceneSession>();

        [TearDown] public void TearDown()
        {
            foreach (var session in sessions) session.Dispose();
            sessions.Clear();
            foreach (var item in made) if (item != null) Object.DestroyImmediate(item);
            made.Clear();
        }

        static Training BedTraining(string hint = null, bool exam = true) => new Training
        {
            id = "sit-up", title = new LocalText { en = "Sit the patient up" },
            steps = new List<TrainingStep>
            {
                new TrainingStep
                {
                    id = "s1", kind = StepKinds.Device, target = "bed-01", action = BedTask.Backrest, value = 45, exam = exam,
                    text = new LocalText { en = "Help me sit up." }, hint = hint == null ? null : new LocalText { en = hint }
                }
            }
        };

        // A plain scene with one bed and its rig, a session with the runner attached.
        (TrainingRunner Runner, EquipmentSession Equipment) Open(params Training[] trainings)
        {
            var root = new GameObject("Runner test root"); made.Add(root);
            new GameObject("Bed").transform.SetParent(root.transform);
            var project = new TrainingProject { trainings = trainings.ToList() };
            project.equipment.Add(new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Bed", nodeName = "Bed" });
            new GameObject("Rub").transform.SetParent(root.transform);
            project.equipment.Add(new EquipmentDefinition { id = "rub-01", kind = "hygiene", title = "Hand rub", nodeName = "Rub" });
            var scene = new LoadedScene(root, new Bounds());
            scene.Equipment = EquipmentRig.Create(root, project.equipment, scene.Nodes);
            var runner = new TrainingRunner();
            sessions.Add(SceneSession.Open(new SceneContext { Scene = scene, Project = project }, new ISceneComponent[] { runner }));
            return (runner, scene.Equipment.Session);
        }

        [Test] public void RunnerFeedsEquipmentEvents()
        {
            var (runner, equipment) = Open(BedTraining());
            int ended = 0;
            runner.Ended += _ => ended++;
            runner.Start("sit-up", TrainingMode.Training);
            Assert.That(runner.Active && runner.Uses("bed-01"), Is.True);
            Assert.That(equipment.Read("bed-01").BackrestDegrees, Is.EqualTo(15), "Start parks the room bed (reset).");
            Assert.That(equipment.Execute("bed-01", EquipmentAction.RaiseBackrest, out var refusal), Is.True, refusal);
            Assert.That(runner.Run.Finished, Is.False, "30° is not the 45° the step asks for.");
            Assert.That(equipment.Execute("bed-01", EquipmentAction.RaiseBackrest, out refusal), Is.True, refusal);
            Assert.That(runner.Run.Finished, Is.True, "The backrest at 45° did not complete the step.");
            Assert.That(runner.IsDone(runner.Training.steps[0]), Is.True);
            Assert.That(runner.Active, Is.True, "The runner stays active on the result.");
            runner.Stop();
            Assert.That(runner.Active || ended != 1, Is.False);
        }

        // The nursing pack's hand-hygiene rule (the session brings every pack's rules): a 60° bed exam from the parked 15°
        // takes three presses; without cleaning the hands that is one mistake, not three, and with the hand rub none.
        [Test] public void HygieneCountsOnceAndTheHandRubIsUsable()
        {
            var training = BedTraining();
            training.steps[0].value = 60;
            var (runner, equipment) = Open(training);
            runner.Start("sit-up", TrainingMode.Exam);
            for (int press = 0; press < 3; press++) equipment.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(runner.Run.Finished, Is.True);
            Assert.That(runner.Run.Mistakes, Is.EqualTo(1), "Uncleaned hands are one mistake.");
            Assert.That(runner.LastMistake?.Code ?? NursingRules.HygieneCode, Is.EqualTo(NursingRules.HygieneCode));
            Assert.That(runner.Run.Passed, Is.True);
            runner.Start("sit-up", TrainingMode.Exam);
            Assert.That(runner.CanUse("rub-01") && !runner.Uses("rub-01"), Is.True, "The hand rub is usable during a run.");
            Assert.That(equipment.Execute("rub-01", EquipmentAction.DispenseHandRub, out var refusal), Is.True, refusal);
            for (int press = 0; press < 3; press++) equipment.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(runner.Run.Finished && runner.Run.Mistakes == 0 && runner.Run.Passed, Is.True, runner.Run.Mistakes + " mistakes with clean hands.");
            Assert.That(TrainingCards.Start(training, PikoLanguage.English, _ => { }).Q<Label>(className: "cockpit-subtitle").text, Is.EqualTo("1 step"));
            Assert.That(TrainingCards.Result(runner, PikoLanguage.English, () => { }, () => { }).Q<Label>(className: "cockpit-title").text, Is.EqualTo("Exam · Passed"));
        }

        // An ordered run: the presses on the way to the step's angle are adjustments, not stray controls.
        [Test] public void OrderedPressesTowardTheAngleAreNoMistake()
        {
            var training = BedTraining();
            training.ordered = true;
            training.steps[0].value = 60;
            var (runner, equipment) = Open(training);
            runner.Start("sit-up", TrainingMode.Training);
            equipment.Execute("rub-01", EquipmentAction.DispenseHandRub, out _);
            for (int press = 0; press < 3; press++) equipment.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(runner.Run.Finished && runner.Run.Mistakes == 0, Is.True, runner.Run.Mistakes + " mistakes.");
        }

        // The runner keeps the scene's default until the project changes.
        [Test] public void TheDefaultIsChosenAgainAfterAChange()
        {
            var (runner, _) = Open(BedTraining());
            Assert.That(runner.Default.id, Is.EqualTo(DefaultTraining.TourId));
            var context = sessions.Last().Context;
            context.Project.defaultTrainingId = "sit-up";
            context.RaiseChanged();
            Assert.That(runner.Default, Is.SameAs(context.Project.trainings.Single()));
            Assert.That(runner.Trainings.Count, Is.EqualTo(1), "The tour is listed beside a saved default.");
        }

        [Test] public void ExamHidesHints()
        {
            var (runner, _) = Open(BedTraining("Use the handset."));
            runner.Start("sit-up", TrainingMode.Training);
            // Practice introduces the bed first.
            Assert.That(PracticeLesson.IsAdded(runner.Run.Current), Is.True);
            Assert.That(TrainingCards.Step(runner, PikoLanguage.English, null, () => { }).Q<Label>(className: "cockpit-progress").text, Is.EqualTo("1/1"));
            runner.Next();
            var practice = TrainingCards.Step(runner, PikoLanguage.English, null, () => { });
            Assert.That(practice.Q(className: "cockpit-hint"), Is.Not.Null);
            Assert.That(practice.Q(className: "lesson-note"), Is.Not.Null);
            runner.Start("sit-up", TrainingMode.Exam);
            var card = TrainingCards.Step(runner, PikoLanguage.English, null, () => { });
            Assert.That(card.Q(className: "cockpit-hint"), Is.Null, "A hint in the exam.");
            Assert.That(card.Q(className: "lesson-note"), Is.Null, "A reason in the exam.");
            Assert.That(card.Query<Label>().ToList().Any(l => l.text.StartsWith("Mistakes")), Is.False, "A mistake count in the exam.");
        }

        // Practice explains the answer; the exam asks the question.
        [Test] public void QuestionsAreOnlyAskedInTheExam()
        {
            var training = BedTraining();
            training.steps.Insert(0, new TrainingStep
            {
                id = "q", kind = StepKinds.Question, exam = true, lesson = new LocalText { en = "Lock the brake first." },
                question = new StepQuestion
                {
                    prompt = new LocalText { en = "What comes first?" },
                    choices = new List<LocalText> { new LocalText { en = "The brake" }, new LocalText { en = "The curtain" } }
                }
            });
            var (runner, _) = Open(training);
            List<string> Buttons() => TrainingCards.Step(runner, PikoLanguage.English, null, () => { }).Query<Button>().ToList().Select(b => b.text).ToList();
            runner.Start("sit-up", TrainingMode.Training);
            Assert.That(Buttons(), Is.EqualTo(new[] { "Next", "Leave training" }));
            Assert.That(TrainingCards.Step(runner, PikoLanguage.English, null, () => { }).Q<Label>(className: "lesson-text").text, Is.EqualTo("Lock the brake first."));
            runner.Start("sit-up", TrainingMode.Exam);
            Assert.That(Buttons(), Is.EqualTo(new[] { "The brake", "The curtain", "Leave exam" }));
        }

        [Test] public void ExamEntryHiddenWithoutExamSteps()
        {
            List<string> Buttons(Training training) => TrainingCards.Start(training, PikoLanguage.English, _ => { }).Query<Button>().ToList().Select(b => b.text).ToList();
            Assert.That(Buttons(BedTraining(exam: true)), Is.EqualTo(new[] { "Start training", "Take exam" }));
            Assert.That(Buttons(BedTraining(exam: false)), Is.EqualTo(new[] { "Start training" }));
            var (runner, _) = Open(BedTraining(exam: false));
            Assert.Throws<System.InvalidOperationException>(() => runner.Start("sit-up", TrainingMode.Exam));
            Assert.That(runner.Active, Is.False);
        }
    }

    public sealed partial class StudioShellTests
    {
        TrainingRunner Runner => ((DesktopBootstrap)host).Runner;

        // During a run the points are blocked, except the one the current visit step asks for: its glide works, and
        // reaching it completes the step.
        [UnityTest] public IEnumerator VisitStepPointStaysReachable()
        {
            yield return new EnterPlayMode();
            yield return VisitStepPointStaysReachableInPlayMode();
        }

        IEnumerator VisitStepPointStaysReachableInPlayMode()
        {
            string first = null, second = null, other = null;
            yield return OpenScene(copy =>
            {
                var ids = copy.editor.hotspots.Select(h => h.id).ToList();
                first = ids[0]; second = ids[1]; other = ids[2];
                copy.trainings.Add(new Training
                {
                    id = "tour", title = new LocalText { en = "Point tour" }, ordered = true,
                    steps = new List<TrainingStep>
                    {
                        new TrainingStep { id = "v1", kind = StepKinds.Visit, target = first, text = new LocalText { en = "Go to the first point." } },
                        new TrainingStep { id = "v2", kind = StepKinds.Visit, target = second, text = new LocalText { en = "Go to the second point." } }
                    }
                });
            });
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return ChooseMenuRow("Point tour");
            Press(Visible("Start training"));
            yield return Until(() => Runner.Active, 5f, () => "The tour did not start.");
            Assert.That(Runner.CurrentVisit, Is.EqualTo(first));
            var goToPoint = typeof(DesktopBootstrap).GetMethod("GoToPoint", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var spots = ((DesktopBootstrap)host).Project.editor.hotspots;
            var eye = host.Navigation.View.transform.position;
            goToPoint.Invoke(host, new object[] { spots.First(h => h.id == other) });
            yield return Settle(.3f);
            Assert.That(host.Navigation.Moving || Vector3.Distance(host.Navigation.View.transform.position, eye) > .001f, Is.False, "A point outside the step moved the camera.");
            Assert.That(Runner.CurrentVisit, Is.EqualTo(first));
            foreach (var dot in ui.Query<Button>(className: "scene-dot").ToList().Where(UiTestHelpers.IsShown))
                Assert.That(dot.name, Is.EqualTo("dot-" + first), "Only the step's point shows a dot.");
            goToPoint.Invoke(host, new object[] { spots.First(h => h.id == first) });
            yield return Until(() => Runner.IsDone(Runner.Training.steps[0]), 10f, () => "Reaching the first point did not complete its step.");
            Assert.That(PracticeLesson.IsAdded(Runner.Run.Current), Is.True, "Practice does not explain the point.");
            Press(Visible("Next"));
            yield return Until(() => Runner.CurrentVisit == second, 5f, () => "The explanation does not lead to the next point.");
            Assert.That(Runner.IsDone(Runner.Training.steps[0]), Is.True);
            goToPoint.Invoke(host, new object[] { spots.First(h => h.id == second) });
            yield return Until(() => PracticeLesson.IsAdded(Runner.Run.Current), 10f, () => "The second point is not explained.");
            Press(Visible("Next"));
            yield return Until(() => Runner.Run.Finished, 5f, () => "The last explanation did not finish the tour.");
            Press(Visible("Finish"));
            yield return Until(() => !Runner.Active, 5f);
        }

        // Removing a library device lists the trainings that use it, drops their steps and leaves a project that saves.
        [UnityTest] public IEnumerator RemovingADeviceDropsItsTrainingStepsAndSaves()
        {
            yield return new EnterPlayMode();
            yield return RemovingADeviceDropsItsTrainingStepsAndSavesInPlayMode();
        }

        IEnumerator RemovingADeviceDropsItsTrainingStepsAndSavesInPlayMode()
        {
            string pumpId = null;
            yield return OpenScene(copy =>
            {
                var item = DeviceLibrary.All.First(i => i.Kind == "pump");
                var pump = DeviceLibrary.Create(item, copy.equipment, new DevicePlacement { position = new[] { 0f, 1.4f, .5f }, yawDegrees = 90, mount = DevicePlacement.Wall });
                pumpId = pump.id;
                copy.equipment.Add(pump);
                copy.trainings.Add(new Training
                {
                    id = "pump-drill", title = new LocalText { en = "Pump and bed" },
                    steps = new List<TrainingStep>
                    {
                        new TrainingStep { id = "p1", kind = StepKinds.Device, target = pump.id, action = PracticeTasks.PowerOn },
                        new TrainingStep { id = "b1", kind = StepKinds.Device, target = "bed-01", action = BedTask.Backrest, value = 30 }
                    }
                });
            });
            var bootstrap = (DesktopBootstrap)host;
            var device = bootstrap.Project.equipment.Single(e => e.id == pumpId);
            bootstrap.Placer.Remove(device);
            yield return Settle();
            var dialog = ui.Q(className: "modal-card");
            Assert.That(dialog.Q<Label>(className: "description").text, Does.Contain("Pump and bed"), "The confirmation does not list the training.");
            Press(dialog.Query<Button>().ToList().Single(b => b.text == "Continue"));
            yield return Settle();
            var training = bootstrap.Project.trainings.Single(t => t.id == "pump-drill");
            Assert.That(training.steps.Select(s => s.id), Is.EqualTo(new[] { "b1" }));
            typeof(DesktopBootstrap).GetMethod("SaveProject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(host, null);
            yield return Settle();
            var saved = ProjectStore.Open(Path.Combine(StudioPaths.Projects, "scene-copy"));
            Assert.That(saved.equipment.Any(e => e.id == pumpId), Is.False);
            Assert.That(saved.trainings.Single(t => t.id == "pump-drill").steps.Single().id, Is.EqualTo("b1"));
        }

        // A formatVersion 1 project keeps its bed lessons in memory after the upgrade. Removing a library bed that such a
        // lesson names must drop the lesson too, or validation refuses every later change and the save.
        [UnityTest] public IEnumerator RemovingALibraryBedDropsItsLegacyLessonsAndSaves()
        {
            yield return new EnterPlayMode();
            yield return RemovingALibraryBedDropsItsLegacyLessonsAndSavesInPlayMode();
        }

        IEnumerator RemovingALibraryBedDropsItsLegacyLessonsAndSavesInPlayMode()
        {
            string bedId = null;
            yield return OpenScene(copy =>
            {
                var item = DeviceLibrary.All.First(i => i.Kind == "bed");
                var bed = DeviceLibrary.Create(item, copy.equipment, new DevicePlacement { position = new[] { -1.2f, 0f, .5f }, yawDegrees = 90, mount = DevicePlacement.Floor });
                bedId = bed.id;
                copy.equipment.Add(bed);
            });
            var bootstrap = (DesktopBootstrap)host;
            var project = bootstrap.Project;
            // As a formatVersion 1 file leaves them: a lesson and an exam on the library bed, beside one on the room bed.
            project.bedTrainings.Add(new BedTraining { title = "Library bed lesson", patientRequest = "Sit me up.", equipmentId = bedId, targetDegrees = 30 });
            project.bedExams.Add(new BedTraining { title = "Library bed exam", patientRequest = "Sit me up.", equipmentId = bedId, targetDegrees = 45 });
            project.bedTrainings.Add(new BedTraining { title = "Room bed lesson", patientRequest = "Sit me up.", equipmentId = "bed-01", targetDegrees = 30 });
            TrainingValidation.Project(project);
            bootstrap.Placer.Remove(project.equipment.Single(e => e.id == bedId));
            yield return Settle();
            Press(ui.Q(className: "modal-card").Query<Button>().ToList().Single(b => b.text == "Continue"));
            yield return Settle();
            Assert.That(project.equipment.Any(e => e.id == bedId), Is.False);
            Assert.That(project.bedTrainings.Concat(project.bedExams).Any(l => l.equipmentId == bedId), Is.False, "A legacy lesson still names the removed bed.");
            Assert.That(project.bedTrainings.Any(l => l.equipmentId == "bed-01"), Is.True, "The room bed's lesson went too.");
            Assert.DoesNotThrow(() => TrainingValidation.Project(project));
            typeof(DesktopBootstrap).GetMethod("SaveProject", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(host, null);
            yield return Settle();
            var saved = ProjectStore.Open(Path.Combine(StudioPaths.Projects, "scene-copy"));
            Assert.That(saved.equipment.Any(e => e.id == bedId), Is.False, "The save did not go through.");
        }

        // A scene without trainings offers a tour of its points. Its card closes, and the Training entry brings it back.
        [UnityTest] public IEnumerator ASceneWithoutTrainingsOffersATour()
        {
            yield return new EnterPlayMode();
            yield return ASceneWithoutTrainingsOffersATourInPlayMode();
        }

        IEnumerator ASceneWithoutTrainingsOffersATourInPlayMode()
        {
            yield return OpenScene(copy => { copy.trainings.Clear(); copy.bedTrainings.Clear(); copy.bedExams.Clear(); });
            var project = ((DesktopBootstrap)host).Project;
            VisualElement Card() => ui.Q(className: "cockpit-start");
            Assert.That(Card(), Is.Null, "Device practice rooms wait for the learner to choose a lesson.");
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return UiTestHelpers.ChooseMenuRow(ui, "Tour of the scene");
            yield return Until(() => UiTestHelpers.IsShown(Card()), 5f, () => "The Training entry does not bring the card back.");
            Assert.That(HasText(Card(), "Tour of the scene") && HasText(Card(), project.editor.hotspots.Count + " steps"), Is.True);
            Assert.That(Visible("Take exam"), Is.Null, "A tour has no exam.");
            Press(Visible("Close"));
            yield return Settle();
            Assert.That(Card(), Is.Null, "The card does not close.");
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return UiTestHelpers.ChooseMenuRow(ui, "Tour of the scene");
            yield return Until(() => UiTestHelpers.IsShown(Card()), 5f);
            Press(Visible("Start training"));
            yield return Until(() => Runner.Active, 5f, () => "The tour did not start.");
            Assert.That(Runner.CurrentVisit, Is.EqualTo(PointOrder.For(project.editor)[0].id));
            Assert.That(project.trainings, Is.Empty, "The tour was written into the project.");
            Press(Visible("Leave training"));
            yield return Until(() => !Runner.Active, 5f, () => "The tour did not end.");
        }

        // The cockpit's default training clicked through in both modes, to the result card (port of the takeoff lesson test).
        [UnityTest] public IEnumerator CockpitTakeoffStillPasses()
        {
            yield return new EnterPlayMode();
            yield return CockpitTakeoffStillPassesInPlayMode();
        }

        IEnumerator CockpitTakeoffStillPassesInPlayMode()
        {
            yield return OpenCockpit();
            Assert.That(Runner.Default?.id, Is.EqualTo(CockpitTraining.Id));
            foreach (var (button, mode) in new[] { ("Start training", TrainingMode.Training), ("Take exam", TrainingMode.Exam) })
            {
                yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "No start card before " + mode);
                Press(Visible(button));
                yield return Settle(1.2f);
                var lesson = LessonOf();
                Assert.That(lesson, Is.Not.Null, "No flight in " + mode);
                Assert.That(Runner.Mode, Is.EqualTo(mode));
                var bubble = ui.Q(className: "piko-scene-bubble");
                var voice = UnityEngine.Object.FindObjectsByType<PikoPracticeVoice>(FindObjectsSortMode.None)
                    .Single(v => v.name == "Piko scene voice");
                Assert.That(voice.Current, Is.Null, "The lesson should wait for a request to speak.");
                Assert.That(UiTestHelpers.IsShown(bubble), Is.EqualTo(mode == TrainingMode.Training), "Piko in " + mode);
                if (mode == TrainingMode.Training)
                    Assert.That(bubble.Q<Label>(className: "piko-scene-bubble-text").text, Does.StartWith("Set the parking brake. Pull the T-handle"));
                else
                    Assert.That(UiTestHelpers.IsShown(ui.Q(className: "piko-scene-ask")), Is.False);
                Time.timeScale = 8f;
                try
                {
                    for (int step = 0; step < 11; step++)
                    {
                        yield return UseControl(lesson, lesson.Next);
                        yield return Until(() => lesson.Step == step + 1, 5f);
                    }
                    yield return Until(() => lesson.Flight.Sample.Knots >= 58, 30f, () => "The run does not speed up.");
                    yield return UseControl(lesson, "Yoke_Left");
                    yield return Until(() => lesson.Phase == CockpitPhase.Result, 90f, () => "The flight did not finish.");
                }
                finally { Time.timeScale = 1f; }
                Assert.That(Runner.Run.Finished && Runner.Run.Mistakes == 0, Is.True, mode + ": " + Runner.Run.Mistakes + " mistakes.");
                Assert.That(UiTestHelpers.IsShown(bubble), Is.False, "Piko still shows a hint on the result card.");
                var result = ui.Q(className: "cockpit-result");
                yield return Until(() => UiTestHelpers.IsShown(result = ui.Q(className: "cockpit-result")), 5f, () => "No result card in " + mode);
                Assert.That(HasText(result, mode == TrainingMode.Exam ? "Exam · Passed" : "Training complete"), Is.True);
                Press(Visible("Finish"));
                yield return Until(() => LessonOf() == null && !Runner.Active, 5f, () => "Finish did not end the " + mode);
            }
        }

        // One Escape cancels a running placement and leaves the picker; the next one closes the picker. The key event
        // and the per-frame check both call the shell's Escape entry, so two calls in one frame count once.
        [UnityTest] public IEnumerator EscapeCancelsPlacementThenClosesPicker()
        {
            yield return new EnterPlayMode();
            yield return EscapeCancelsPlacementThenClosesPickerInPlayMode();
        }

        IEnumerator EscapeCancelsPlacementThenClosesPickerInPlayMode()
        {
            yield return OpenScene();
            var bootstrap = (DesktopBootstrap)host;
            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            bootstrap.ShowAddToScenePicker();
            Assert.That(bootstrap.Picker.IsOpen, Is.True);

            for (int round = 0; round < 2; round++)
            {
                Press(ui.Q<Button>("library-pump"));
                yield return Until(() => bootstrap.Placer.Active, 10f, () => "The placement did not start.");
                int f = Time.frameCount; bool r1 = host.Shell.HandleEscape(), r2 = host.Shell.HandleEscape();
                Assert.That(bootstrap.Placer.Active, Is.False, "Escape did not cancel the placement: round " + round + ", frame " + f + ", results " + r1 + "/" + r2 + ", picker " + bootstrap.Picker.IsOpen + ", ready " + bootstrap.Placer.Ready);
                Assert.That(bootstrap.Picker.IsOpen, Is.True, "The same Escape also closed the picker.");
                yield return Settle();
            }

            // A second Escape, in a later frame, closes the picker.
            Assert.That(host.Shell.HandleEscape(), Is.True);
            Assert.That(bootstrap.Picker.IsOpen, Is.False);
        }
    }
}
#endif
