#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
            var scene = new LoadedScene(root, new Bounds());
            var project = new TrainingProject { trainings = trainings.ToList() };
            project.equipment.Add(new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Bed", nodeName = "Bed" });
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

        [Test] public void ExamHidesHints()
        {
            var (runner, _) = Open(BedTraining("Use the handset."));
            runner.Start("sit-up", TrainingMode.Training);
            Assert.That(TrainingCards.Step(runner, PikoLanguage.English, null, () => { }).Q(className: "cockpit-hint"), Is.Not.Null);
            runner.Start("sit-up", TrainingMode.Exam);
            var card = TrainingCards.Step(runner, PikoLanguage.English, null, () => { });
            Assert.That(card.Q(className: "cockpit-hint"), Is.Null, "A hint in the exam.");
            Assert.That(card.Query<Label>().ToList().Any(l => l.text.StartsWith("Mistakes")), Is.False, "A mistake count in the exam.");
        }

        [Test] public void ExamEntryHiddenWithoutExamSteps()
        {
            List<string> Buttons(Training training) => TrainingCards.Start(training, PikoLanguage.English, _ => { }).Query<Button>().ToList().Select(b => b.text).ToList();
            Assert.That(Buttons(BedTraining(exam: true)), Is.EqualTo(new[] { "Let's begin", "Exam" }));
            Assert.That(Buttons(BedTraining(exam: false)), Is.EqualTo(new[] { "Let's begin" }));
            var (runner, _) = Open(BedTraining(exam: false));
            Assert.Throws<System.InvalidOperationException>(() => runner.Start("sit-up", TrainingMode.Exam));
            Assert.That(runner.Active, Is.False);
        }
    }

    public sealed partial class StudioShellTests
    {
        TrainingRunner Runner => ((DesktopBootstrap)host).Runner;

        // While a training runs the preview's dots and the point glide are blocked (they were blocked by the old exam).
        [UnityTest] public IEnumerator RunnerBlocksPoints()
        {
            yield return new EnterPlayMode();
            yield return RunnerBlocksPointsInPlayMode();
        }

        IEnumerator RunnerBlocksPointsInPlayMode()
        {
            yield return OpenScene();
            var training = Runner.Trainings.First(t => t.steps.Any(s => s.target == "bed-01"));
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            yield return ChooseMenuRow(training.title.en);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "No start card for the chosen training.");
            Press(Visible("Let's begin"));
            yield return Until(() => Runner.Active && UiTestHelpers.IsShown(ui.Q(className: "cockpit-lesson-card")), 5f, () => "The training did not start.");
            yield return Settle();
            Assert.That(ui.Query(className: "scene-dot").ToList().Any(UiTestHelpers.IsShown), Is.False, "Dots show during the training.");
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.False, "The control bar shows during the training.");
            var eye = host.Navigation.View.transform.position;
            var spot = NursingRoom().editor.hotspots.First(s => s.id == "nursing-monitor-point");
            typeof(DesktopBootstrap).GetMethod("GoToPoint", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(host, new object[] { spot });
            yield return Settle(.5f);
            Assert.That(host.Navigation.Moving, Is.False, "GoToPoint moved the camera during the training.");
            Assert.That(Vector3.Distance(host.Navigation.View.transform.position, eye), Is.LessThan(.001f));
            Press(Visible("Leave training"));
            yield return Until(() => !Runner.Active && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 5f, () => "The control bar did not come back.");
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
            foreach (var (button, mode) in new[] { ("Let's begin", TrainingMode.Training), ("Exam", TrainingMode.Exam) })
            {
                yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "cockpit-start")), 5f, () => "No start card before " + mode);
                Press(Visible(button));
                yield return Settle(1.2f);
                var lesson = LessonOf();
                Assert.That(lesson, Is.Not.Null, "No flight in " + mode);
                Assert.That(Runner.Mode, Is.EqualTo(mode));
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
                var result = ui.Q(className: "cockpit-result");
                yield return Until(() => UiTestHelpers.IsShown(result = ui.Q(className: "cockpit-result")), 5f, () => "No result card in " + mode);
                Assert.That(HasText(result, mode == TrainingMode.Exam ? "Exam · Passed" : "Training complete"), Is.True);
                Press(Visible("Finish"));
                yield return Until(() => LessonOf() == null && !Runner.Active, 5f, () => "Finish did not end the " + mode);
            }
        }
    }
}
#endif
