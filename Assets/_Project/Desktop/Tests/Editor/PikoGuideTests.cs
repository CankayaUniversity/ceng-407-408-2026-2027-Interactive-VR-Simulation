#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // Piko says the steps of every scene's training (spec 2026-12-18-component-architecture.md, 6.3). The voice is a stub:
    // the lists keep what Piko was asked to say (null = stop) and to have ready.
    public sealed class PikoGuideTests
    {
        [Test] public void PikoStaysPutWhileTheLearnerOnlyLooksAround()
        {
            Vector3 eye = Vector3.up * 1.6f, waiting = new Vector3(.7f, 1.35f, .95f);
            bool Moves(Vector3 at, Vector3 forward, float still = 5f, float hidden = 0f, bool small = false) =>
                PikoCompanion.ShouldMove(at, forward, eye, waiting, still, hidden, small);
            for (int angle = 0; angle < 360; angle += 15)
                Assert.That(Moves(eye, new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad))), Is.False, "Turning to " + angle + " degrees moved him.");
            Assert.That(Moves(eye + Vector3.back, Vector3.forward), Is.False, "A step away moved him.");
            Assert.That(Moves(eye + Vector3.back * 2.5f, Vector3.forward), Is.True, "He was left behind.");
            Assert.That(Moves(eye + Vector3.back * 2.5f, Vector3.forward, still: 0f), Is.False, "He flew while the learner was still walking.");
            Assert.That(Moves(eye + Vector3.back * 5f, Vector3.forward, still: 0f), Is.True, "He did not catch up.");
            Assert.That(Moves(eye + new Vector3(.6f, 0, .8f), Vector3.forward), Is.True, "He did not make way.");
            Assert.That(Moves(eye + Vector3.back, Vector3.forward, hidden: 2f), Is.True, "He stayed behind a wall.");
        }

        [Test] public void PikosWindowStaysOnTheStage()
        {
            Vector2 stage = new Vector2(1280, 720), window = new Vector2(340, 90);
            Assert.That(PikoSceneGuide.OnStage(new Vector2(200, 300), window, stage), Is.EqualTo(new Vector2(200, 300)));
            Assert.That(PikoSceneGuide.OnStage(new Vector2(-50, -50), window, stage), Is.EqualTo(new Vector2(8, 8)));
            Assert.That(PikoSceneGuide.OnStage(new Vector2(5000, 5000), window, stage), Is.EqualTo(new Vector2(932, 622)));
            Assert.That(PikoSceneGuide.OnStage(new Vector2(200, 600), new Vector2(340, 420), stage), Is.EqualTo(new Vector2(200, 292)), "Opening the chat pushed the bar off the top.");
        }

        readonly List<string> spoken = new List<string>(), prepared = new List<string>();
        GameObject root;
        SceneSession session;

        [TearDown] public void TearDown()
        {
            session?.Dispose(); session = null;
            if (root != null) Object.DestroyImmediate(root);
            spoken.Clear(); prepared.Clear();
        }

        static TrainingStep Say(string en, string tr = "", string hint = null) => new TrainingStep
        {
            id = en, kind = StepKinds.Say, exam = true, text = new LocalText { en = en, tr = tr }, hint = hint == null ? null : new LocalText { en = hint }
        };

        static Training Make(params TrainingStep[] steps) => new Training { id = "t", title = new LocalText { en = "T" }, ordered = true, steps = steps.ToList() };

        // A plain scene without devices, with the runner and Piko attached as the host does.
        TrainingRunner Open(Training training, PikoLanguage language = PikoLanguage.English)
        {
            root = new GameObject("Piko guide test root");
            var runner = new TrainingRunner();
            session = SceneSession.Open(
                new SceneContext { Scene = new LoadedScene(root, new Bounds()), Project = new TrainingProject { trainings = new List<Training> { training } } },
                new ISceneComponent[] { runner, new PikoGuide(runner, () => language, spoken.Add, prepared.Add) });
            return runner;
        }

        [Test] public void SpeaksEveryStepInTraining()
        {
            var runner = Open(Make(Say("One"), Say("Two?", hint: "Look left."), Say("Three", hint: "Piko · Press it")));
            runner.Start("t", TrainingMode.Training);
            Assert.That(spoken, Is.EqualTo(new[] { "One" }));
            Assert.That(prepared, Is.EqualTo(new[] { "Two? Look left." }), "The next step is made ready.");
            runner.Next(); runner.Next();
            Assert.That(spoken, Is.EqualTo(new[] { "One", "Two? Look left.", "Three. Press it" }));
            runner.Next();
            Assert.That(runner.Run.Finished, Is.True);
            Assert.That(spoken.Last(), Is.Null, "Piko still talks on the result card.");
            runner.Start("t", TrainingMode.Training);
            Assert.That(spoken.Last(), Is.EqualTo("One"), "Again starts over.");
        }

        [Test] public void SpeaksThePikoLanguage()
        {
            var runner = Open(Make(Say("One", "Bir"), Say("Two")), PikoLanguage.Turkish);
            runner.Start("t", TrainingMode.Training);
            runner.Next();
            Assert.That(spoken, Is.EqualTo(new[] { "Bir", "Two" }), "A missing language falls back to the other.");
        }

        [Test] public void SilentInExam()
        {
            var runner = Open(Make(Say("One"), Say("Two")));
            runner.Start("t", TrainingMode.Exam);
            runner.Next();
            runner.Stop();
            Assert.That(spoken.Count + prepared.Count, Is.Zero);
        }

        [Test] public void StopsWithTheTrainingAndTheScene()
        {
            var runner = Open(Make(Say("One"), Say("Two")));
            runner.Start("t", TrainingMode.Training);
            runner.Stop();
            Assert.That(spoken, Is.EqualTo(new[] { "One", null }));
            runner.Start("t", TrainingMode.Training);
            session.Dispose();
            Assert.That(spoken, Is.EqualTo(new[] { "One", null, "One", null }));
        }

        [Test] public void AStepStartedAgainIsNotRepeated()
        {
            TrainingStep Visit(string point) => new TrainingStep { id = point, kind = StepKinds.Visit, target = point, text = new LocalText { en = "Go to " + point } };
            var training = Make(Visit("a"), Visit("b"), Visit("c"));
            training.ordered = false;
            var runner = Open(training);
            runner.Start("t", TrainingMode.Training);
            runner.Arrived("b");
            Assert.That(spoken, Is.EqualTo(new[] { "Go to a" }));
            runner.Arrived("a");
            Assert.That(spoken, Is.EqualTo(new[] { "Go to a", "Go to c" }));
        }

        [Test] public void SpeaksTheCockpitChecklist()
        {
            var runner = Open(CockpitTraining.Default());
            runner.Start(CockpitTraining.Id, TrainingMode.Training);
            Assert.That(spoken.Single(), Is.EqualTo("Set the parking brake. Pull the T-handle under the panel toward you."));
        }
    }
}
#endif
