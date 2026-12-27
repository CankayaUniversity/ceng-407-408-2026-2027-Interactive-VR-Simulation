using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // The practice form of a training. Practice teaches and never asks: a question becomes the explanation of its right
    // answer, a reached point is followed by what it is, and a device is introduced before its first step. It is made
    // when practice starts, for every training of every scene (an instructor's own too), so the saved training and its
    // exam stay as they are.
    public static class PracticeLesson
    {
        const string AboutSuffix = ":about";

        // An explanation this class added: it is read, not counted as a step of the training. Its target names the
        // point or the device it is about.
        public static bool IsAdded(TrainingStep step) =>
            step?.kind == StepKinds.Say && step.target != null && step.id != null && step.id.EndsWith(AboutSuffix, StringComparison.Ordinal);

        public static Training For(Training training, TrainingProject project, Func<string, string> kindOf)
        {
            var practice = training.Copy();
            var steps = new List<TrainingStep>();
            var explained = new HashSet<string>(StringComparer.Ordinal);
            foreach (var step in practice.steps ?? new List<TrainingStep>())
            {
                if (step == null) continue;
                if (step.kind == StepKinds.Question)
                {
                    steps.Add(new TrainingStep { id = step.id, kind = StepKinds.Say, exam = step.exam, text = Explanation(step) });
                    continue;
                }
                if (HasText(step.lesson)) step.text = step.lesson;
                if (step.kind == StepKinds.Device)
                {
                    var kind = kindOf?.Invoke(step.target);
                    if (DeviceLessons.For(kind) is DeviceLesson lesson && explained.Add("kind:" + kind)) steps.Add(About(step, lesson.AsText()));
                }
                steps.Add(step);
                if (step.kind != StepKinds.Visit) continue;
                var spot = project?.editor?.hotspots?.FirstOrDefault(h => h?.id == step.target);
                var words = new LocalText { en = spot?.description, tr = spot?.descriptionTr };
                if (HasText(words) && explained.Add("point:" + step.target)) steps.Add(About(step, words));
            }
            practice.steps = steps;
            return practice;
        }

        static TrainingStep About(TrainingStep step, LocalText text) =>
            new TrainingStep { id = step.id + AboutSuffix, kind = StepKinds.Say, target = step.target, text = text };

        // The instructor's own explanation, or one put together from the question, its right answer and the hint.
        static LocalText Explanation(TrainingStep step)
        {
            if (HasText(step.lesson)) return step.lesson;
            string In(PikoLanguage language)
            {
                var question = step.question;
                var answer = question?.choices != null && question.answer >= 0 && question.answer < question.choices.Count
                    ? question.choices[question.answer]?.In(language) : null;
                var lines = new[]
                {
                    step.text?.In(language),
                    question?.prompt?.In(language),
                    string.IsNullOrWhiteSpace(answer) ? null : (language == PikoLanguage.Turkish ? "Doğrusu: " : "Answer: ") + answer,
                    step.hint?.In(language)
                };
                return string.Join("\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));
            }
            return new LocalText { en = In(PikoLanguage.English), tr = In(PikoLanguage.Turkish) };
        }

        static bool HasText(LocalText text) => text != null && !string.IsNullOrWhiteSpace(text.en + text.tr);
    }
}
