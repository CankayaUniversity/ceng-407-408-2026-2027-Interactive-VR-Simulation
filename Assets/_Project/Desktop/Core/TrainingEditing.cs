using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorkplaceStudio.Core
{
    public static class TrainingEditing
    {
        public static string NewStepId(Training training)
        {
            var steps = training?.steps;
            while (true)
            {
                var id = "step-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                if (steps == null || steps.All(s => s == null || s.id != id)) return id;
            }
        }

        public static Training Editable(TrainingProject project, Training training)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            if (training == null) throw new ArgumentNullException(nameof(training));
            var existing = project.trainings?.FirstOrDefault(t => t != null && t.id == training.id);
            if (existing != null) return existing;
            EnsureTrainingSlot(project);
            var copy = training.Copy();
            project.trainings.Add(copy);
            return copy;
        }

        public static TrainingStep NewStep(TrainingProject project, StepCatalogue catalogue, string kind, string target)
        {
            switch (kind)
            {
                case StepKinds.Device:
                    var device = project?.equipment?.FirstOrDefault(e => e != null && e.id == target)
                        ?? throw new InvalidDataException("There is no such device in this scene.");
                    var first = catalogue?.For(device.kind)?.FirstOrDefault()
                        ?? throw new InvalidDataException("This device has no actions to choose from.");
                    return new TrainingStep
                    {
                        id = "new", kind = StepKinds.Device, target = device.id, action = first.Action,
                        value = first.Values != null && first.Values.Count > 0 ? first.Values[0] : 0
                    };
                case StepKinds.Visit:
                    if (project?.editor?.hotspots?.Any(h => h != null && h.id == target) != true)
                        throw new InvalidDataException("There is no such point in this scene.");
                    return new TrainingStep { id = "new", kind = StepKinds.Visit, target = target };
                case StepKinds.Say:
                    return new TrainingStep
                    {
                        id = "new", kind = StepKinds.Say,
                        text = new LocalText { en = "Say something to the trainee.", tr = "Kursiyere bir şey söyle." }
                    };
                case StepKinds.Question:
                    return new TrainingStep
                    {
                        id = "new", kind = StepKinds.Question,
                        question = new StepQuestion
                        {
                            prompt = new LocalText { en = "Ask a question.", tr = "Bir soru sor." },
                            choices = new List<LocalText>
                            {
                                new LocalText { en = "Choice 1", tr = "Seçenek 1" },
                                new LocalText { en = "Choice 2", tr = "Seçenek 2" }
                            },
                            answer = 0
                        }
                    };
                default: throw new InvalidDataException("Unknown step kind.");
            }
        }

        public static void Add(Training training, TrainingStep step, int index = -1)
        {
            if (training == null) throw new ArgumentNullException(nameof(training));
            if (step == null) throw new ArgumentNullException(nameof(step));
            training.steps ??= new List<TrainingStep>();
            if (training.steps.Count >= TrainingLimits.MaximumSteps)
                throw new InvalidDataException($"A training holds {TrainingLimits.MaximumSteps} steps at most.");
            step.id = NewStepId(training);
            if (index == -1 || index >= training.steps.Count) training.steps.Add(step);
            else training.steps.Insert(Math.Max(0, index), step);
        }

        public static bool Move(Training training, int from, int to)
        {
            if (training?.steps == null || from < 0 || from >= training.steps.Count || to < 0 || to >= training.steps.Count || from == to)
                return false;
            var step = training.steps[from];
            training.steps.RemoveAt(from);
            training.steps.Insert(to, step);
            return true;
        }

        public static bool Remove(Training training, int index)
        {
            if (training?.steps == null || index < 0 || index >= training.steps.Count) return false;
            training.steps.RemoveAt(index);
            return true;
        }

        public static TrainingStep Duplicate(Training training, int index)
        {
            if (training?.steps == null || index < 0 || index >= training.steps.Count) return null;
            if (training.steps.Count >= TrainingLimits.MaximumSteps)
                throw new InvalidDataException($"A training holds {TrainingLimits.MaximumSteps} steps at most.");
            var copy = training.steps[index]?.Copy() ?? new TrainingStep();
            copy.id = NewStepId(training);
            training.steps.Insert(index + 1, copy);
            return copy;
        }

        public static Training DuplicateTraining(TrainingProject project, Training training)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            if (training == null) throw new ArgumentNullException(nameof(training));
            EnsureTrainingSlot(project);
            var copy = training.Copy();
            copy.id = NewTrainingId(project);
            copy.title ??= new LocalText();
            if (!string.IsNullOrEmpty(copy.title.en)) copy.title.en += " (copy)";
            if (!string.IsNullOrEmpty(copy.title.tr)) copy.title.tr += " (kopya)";
            project.trainings.Add(copy);
            return copy;
        }

        public static Training Create(TrainingProject project)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            EnsureTrainingSlot(project);
            var training = new Training
            {
                id = NewTrainingId(project),
                title = new LocalText { en = "New training", tr = "Yeni eğitim" },
                ordered = true
            };
            Add(training, NewStep(project, null, StepKinds.Say, null));
            project.trainings.Add(training);
            return training;
        }

        public static void Replace(Training training, TrainingDraft draft)
        {
            if (training == null) throw new ArgumentNullException(nameof(training));
            var steps = draft?.Training?.steps?.Where(s => s != null).Take(TrainingLimits.MaximumSteps).Select(s => s.Copy()).ToList();
            if (steps == null || steps.Count == 0) throw new InvalidDataException("The draft has no steps.");
            training.steps = steps;
            training.ordered = draft.Training.ordered;
        }

        public static int Append(Training training, TrainingDraft draft)
        {
            if (training == null) throw new ArgumentNullException(nameof(training));
            if (draft?.Training?.steps == null || draft.Training.steps.Count == 0) return 0;
            training.steps ??= new List<TrainingStep>();
            int added = 0;
            foreach (var step in draft.Training.steps)
            {
                if (step == null) continue;
                if (training.steps.Count >= TrainingLimits.MaximumSteps) break;
                var copy = step.Copy();
                copy.id = NewStepId(training);
                training.steps.Add(copy);
                added++;
            }
            return added;
        }

        static void EnsureTrainingSlot(TrainingProject project)
        {
            project.trainings ??= new List<Training>();
            if (project.trainings.Count >= TrainingLimits.MaximumTrainings)
                throw new InvalidDataException($"A scene supports up to {TrainingLimits.MaximumTrainings} trainings.");
        }

        static string NewTrainingId(TrainingProject project)
        {
            var existing = project.trainings;
            while (true)
            {
                var id = "training-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                if (id != DefaultTraining.TourId && (existing == null || existing.All(t => t == null || t.id != id))) return id;
            }
        }
    }
}
