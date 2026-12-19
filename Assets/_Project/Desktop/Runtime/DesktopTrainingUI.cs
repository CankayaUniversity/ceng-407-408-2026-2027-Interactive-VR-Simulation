using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The training screen of every scene: the Training entry (toolbar and control bar), the start card of the offered
    // training, and the step and result cards of the run the TrainingRunner component drives. The cockpit's flight,
    // ring and look are added in DesktopCockpitLesson.cs.
    public sealed partial class DesktopBootstrap
    {
        TrainingRunner trainingRunner;
        Button trainingButton;
        VisualElement trainingStartCard, trainingStepCard, trainingResultCard, trainingDim;
        // The training whose start card shows; null offers the scene's default. A closed card comes back from the Training entry.
        string offeredTraining, startCardFor;
        bool startCardClosed;
        PikoLanguage startCardLanguage;

        bool Running => trainingRunner?.Active == true;
        bool RunningExam => Running && trainingRunner.Mode == TrainingMode.Exam;
        internal TrainingRunner Runner => trainingRunner;
        internal TrainingProject Project => project;
        PikoLanguage TrainingLanguage => PikoText.Parse(settings.pikoLanguage);
        Training OfferedTraining => trainingRunner == null ? null : offeredTraining != null ? trainingRunner.Find(offeredTraining) : trainingRunner.Default;
        // A training without steps (the default of a scene without points) is for the editor, not for a trainee.
        static bool CanRun(Training training) => training?.steps?.Count > 0;
        bool HasTrainings => trainingRunner != null && trainingRunner.Trainings.Any(CanRun);

        TrainingRunner NewTrainingRunner()
        {
            var runner = new TrainingRunner();
            runner.Started += OnTrainingStarted;
            runner.Ended += OnTrainingEnded;
            runner.Changed += RenderTrainingCards;
            return runner;
        }

        void StopTraining() => trainingRunner?.Stop();

        // Outside a run every point is open; during one only the current visit step's point, whose arrival completes it.
        bool PointOpen(string id) => !Running || (id != null && id == trainingRunner.CurrentVisit);
        void ReachedPoint(string id) { if (Running) trainingRunner.Arrived(id); }

        // For a delete confirmation: how many training steps point at the target and go with it.
        string StepsDropped(string targetId)
        {
            int steps = TrainingTargets.Using(project, targetId).Sum(t => t.steps.Count(s => s?.target == targetId));
            return steps == 0 ? "" : "\n" + steps + " training step" + (steps == 1 ? "" : "s") + " that use" + (steps == 1 ? "s" : "") + " it will be removed.";
        }

        // The scene's trainings; choosing one shows its start card (in Preview).
        void ShowTrainingMenu(VisualElement anchor)
        {
            if (project == null || busy || Running || anchor == null || !HasTrainings) return;
            var menu = new GenericDropdownMenu();
            var names = new HashSet<string>();
            var offered = OfferedTraining;
            foreach (var training in trainingRunner.Trainings.Where(CanRun))
            {
                var name = training.title?.In(TrainingLanguage);
                if (string.IsNullOrEmpty(name)) name = "Untitled";
                // The menu keeps only the first of rows that share a name: a repeated name gets trailing no-break spaces.
                while (!names.Add(name)) name += "\u00a0";
                var id = training.id;
                menu.AddItem(name, offered?.id == id, () => OfferTraining(id));
            }
            DropDown(menu, anchor);
        }

        void OfferTraining(string id)
        {
            if (editing) SetMode(false);
            offeredTraining = id; startCardFor = null; startCardClosed = false;
            UpdateTrainingCards();
        }

        // Every frame: the start card comes and goes with Preview; the cockpit's extras follow the run.
        void UpdateTrainingCards()
        {
            var offered = OfferedTraining;
            bool offer = CanRun(offered) && !startCardClosed && !Running && project != null && PreviewLayout && !busy && forge == null;
            if (!offer) { trainingStartCard?.RemoveFromHierarchy(); trainingStartCard = null; startCardFor = null; }
            else if (trainingStartCard == null || startCardFor != offered.id || startCardLanguage != TrainingLanguage)
            {
                trainingStartCard?.RemoveFromHierarchy();
                startCardFor = offered.id; startCardLanguage = TrainingLanguage;
                var id = offered.id;
                trainingStartCard = TrainingCards.Start(offered, startCardLanguage, mode => BeginTraining(id, mode),
                    () => { startCardClosed = true; offeredTraining = null; UpdateTrainingCards(); });
                stage.Add(trainingStartCard);
            }
            UpdateCockpitLesson();
        }

        void BeginTraining(string id, TrainingMode mode)
        {
            if (trainingRunner == null || project == null || busy || Running) return;
            CloseDrawer(); CloseClusterList(); CloseCard();
            navigationRevision++; navigation.ReleasePointer();
            trainingRunner.Start(id, mode);
        }

        // Also for Again: the runner starts the same training over and the cards follow.
        void OnTrainingStarted(TrainingRun run)
        {
            workspace.AddToClassList("cockpit-lesson");
            workspace.EnableInClassList("cockpit-exam", RunningExam);
            trainingStartCard?.RemoveFromHierarchy(); trainingStartCard = null; startCardFor = null;
            trainingDim?.RemoveFromClassList("cockpit-dim--shown");
            RemoveTrainingCards();
            selectedHotspot = selectedEquipment = null;
            StartCockpitFlight();
            RenderTrainingCards();
            RenderInspector(); RenderMarkers(); UpdateContext(); UpdatePanels();
            UpdateScenePreview();
        }

        void OnTrainingEnded(TrainingRun run)
        {
            EndCockpitLesson();
            workspace?.RemoveFromClassList("cockpit-lesson"); workspace?.RemoveFromClassList("cockpit-exam");
            RemoveTrainingCards();
            trainingDim?.RemoveFromHierarchy(); trainingDim = null;
            if (destroyed || hap == null) return;
            if (project != null) { RenderInspector(); RenderMarkers(); UpdateContext(); UpdatePanels(); }
            UpdateScenePreview(); UpdateTrainingCards();
        }

        void RemoveTrainingCards()
        {
            trainingStepCard?.RemoveFromHierarchy(); trainingStepCard = null;
            trainingResultCard?.RemoveFromHierarchy(); trainingResultCard = null;
            RemoveCockpitCards();
        }

        // The card the run is at: the step card, the cockpit's flight card while it flies, the result card (under the dim)
        // once the run is finished and the cockpit, if any, has landed its flight.
        void RenderTrainingCards()
        {
            if (!Running || stage == null) return;
            var language = TrainingLanguage;
            var lesson = cockpitLesson;
            if (lesson != null && lesson.Phase == CockpitPhase.Flying)
            {
                if (cockpitFlightCard == null) { RemoveTrainingCards(); BuildCockpitFlightCard(); }
                return;
            }
            if (trainingRunner.Run.Finished && (lesson == null || lesson.Phase == CockpitPhase.Result))
            {
                if (trainingResultCard != null) return;
                RemoveTrainingCards();
                if (trainingDim == null) { trainingDim = Box("cockpit-dim"); trainingDim.pickingMode = PickingMode.Ignore; stage.Add(trainingDim); }
                var dim = trainingDim;
                // The class comes on the next tick, so the opacity transition has a start to run from.
                dim.schedule.Execute(() => dim.AddToClassList("cockpit-dim--shown"));
                trainingResultCard = TrainingCards.Result(trainingRunner, language, AgainTraining, StopTraining);
                AddCockpitTime(trainingResultCard);
                stage.Add(trainingResultCard);
                return;
            }
            if (trainingResultCard != null || cockpitFlightCard != null) RemoveTrainingCards();
            var card = TrainingCards.Step(trainingRunner, language, TrainingFeedback(), StopTraining);
            AddCockpitReadout(card);
            if (trainingStepCard?.parent == stage) { stage.Insert(stage.IndexOf(trainingStepCard), card); trainingStepCard.RemoveFromHierarchy(); }
            else stage.Add(card);
            trainingStepCard = card;
        }

        void AgainTraining()
        {
            if (Running) trainingRunner.Start(trainingRunner.Training.id, trainingRunner.Mode);
        }

        // The cockpit's nudge first, then the latest mistake in the cockpit's words or the generic ones.
        string TrainingFeedback()
        {
            var language = TrainingLanguage;
            bool exam = RunningExam;
            var current = trainingRunner.Run.Current;
            cockpitNudge = cockpitLesson == null ? null
                : CockpitTraining.Nudge(language, exam, current, cockpitLesson.Rig.Session.Read(CockpitChecklist.EquipmentId).AirspeedKnots);
            if (cockpitNudge != null) return cockpitNudge;
            var mistake = trainingRunner.LastMistake;
            if (mistake == null) return null;
            var (code, action) = mistake.Value;
            return (cockpitLesson != null ? CockpitTraining.Feedback(language, exam, code, action, current) : null)
                ?? TrainingCards.MistakeText(language, exam, code);
        }
    }
}
