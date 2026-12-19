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
