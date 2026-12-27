using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    public static class TrainingLimits
    {
        public const int MaximumSteps = 64, MaximumTrainings = 32, MaximumText = 2000, MinimumChoices = 2, MaximumChoices = 4;
    }

    public static class StepKinds
    {
        public const string Device = "device", Visit = "visit", Say = "say", Question = "question";
    }

    // Text in both languages; an empty language falls back to the other one.
    [Serializable] public sealed class LocalText
    {
        public string en = "", tr = "";
        public string In(PikoLanguage language)
        {
            var first = language == PikoLanguage.Turkish ? tr : en;
            return !string.IsNullOrEmpty(first) ? first : (language == PikoLanguage.Turkish ? en : tr) ?? "";
        }
        public LocalText Copy() => new LocalText { en = en, tr = tr };
    }

    [Serializable] public sealed class StepQuestion
    {
        public LocalText prompt = new LocalText();
        public List<LocalText> choices = new List<LocalText>();
        public int answer;
        public StepQuestion Copy() => new StepQuestion { prompt = prompt?.Copy(), choices = choices?.Select(c => c?.Copy()).ToList(), answer = answer };
    }

    [Serializable] public sealed class TrainingStep
    {
        public string id, kind, target, action;
        public int value;
        public LocalText text, hint;
        // What practice says at this step instead of its text or its question (PracticeLesson). The exam never shows it.
        public LocalText lesson;
        public bool exam;
        public StepQuestion question;
        public TrainingStep Copy() => new TrainingStep
        {
            id = id, kind = kind, target = target, action = action, value = value, exam = exam,
            text = text?.Copy(), hint = hint?.Copy(), lesson = lesson?.Copy(), question = question?.Copy()
        };
    }

    [Serializable] public sealed class Training
    {
        public string id;
        public LocalText title = new LocalText();
        public bool ordered;
        public int allowedMistakes = 2;
        public List<TrainingStep> steps = new List<TrainingStep>();
        public Training Copy() => new Training
        {
            id = id, title = title?.Copy(), ordered = ordered, allowedMistakes = allowedMistakes,
            steps = steps?.Select(s => s?.Copy()).ToList()
        };
    }

    // Decides whether a device action with a value is legal for an equipment kind (filled by the step catalogue).
    public interface IStepCatalogue { bool Accepts(string equipmentKind, string action, int value); }

    public static class TrainingTargets
    {
        public static IReadOnlyList<Training> Using(TrainingProject project, string targetId) =>
            (project.trainings ?? new List<Training>()).Where(t => t?.steps != null && t.steps.Any(s => s?.target == targetId)).ToList();

        // Drops the steps that point at the target, then the trainings left without steps. Returns the removed step count.
        public static int Remove(TrainingProject project, string targetId)
        {
            if (project.trainings == null) return 0;
            var removed = 0;
            foreach (var training in project.trainings.Where(t => t?.steps != null)) removed += training.steps.RemoveAll(s => s?.target == targetId);
            project.trainings.RemoveAll(t => t?.steps != null && t.steps.Count == 0);
            if (project.trainings.All(t => t?.id != project.defaultTrainingId)) project.defaultTrainingId = null;
            return removed;
        }
    }
}
