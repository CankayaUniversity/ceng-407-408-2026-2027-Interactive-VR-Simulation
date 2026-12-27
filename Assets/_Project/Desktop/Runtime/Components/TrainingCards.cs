using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The training and exam cards of every scene, built from a training and its runner. They are the takeoff cards
    // made generic and keep their USS classes (cockpit-card, cockpit-start, cockpit-lesson-card, cockpit-result, ...).
    // The caller places them on the stage and adds a scene's extras (the cockpit's readout and time).
    public static class TrainingCards
    {
        static readonly Dictionary<string, (string En, string Tr)> Texts = new Dictionary<string, (string, string)>
        {
            ["step"] = ("{0} step", "{0} adım"),
            ["steps"] = ("{0} steps", "{0} adım"),
            ["begin"] = ("Start training", "Eğitime başla"),
            ["exam"] = ("Exam", "Sınav"),
            ["takeExam"] = ("Take exam", "Sınava gir"),
            ["practice"] = ("Practice controls", "Kontrolleri dene"),
            ["practiceMode"] = ("Practice", "Pratik"),
            ["practiceModeNote"] = ("Learn what it does and use it step by step", "Ne işe yaradığını öğren, adım adım kullan"),
            ["examModeNote"] = ("On your own: only the task, no steps or hints", "Kendi başına: sadece görev, adım ve ipucu yok"),
            ["aboutDevice"] = ("About this device", "Cihazı tanı"),
            ["startPractice"] = ("Start practising", "Uygulamaya başla"),
            ["continue"] = ("Continue", "Devam"),
            ["close"] = ("Close", "Kapat"),
            ["progress"] = ("{0}/{1}", "{0}/{1}"),
            ["mistakes"] = ("Mistakes: {0}", "Hata: {0}"),
            ["next"] = ("Next", "Devam"),
            ["leaveTraining"] = ("Leave training", "Eğitimden çık"),
            ["leaveExam"] = ("Leave exam", "Sınavdan çık"),
            ["resultTraining"] = ("Training complete", "Eğitim tamamlandı"),
            ["resultPassed"] = ("Exam · Passed", "Sınav · Geçti"),
            ["resultFailed"] = ("Exam · Not passed", "Sınav · Kaldı"),
            ["score"] = ("Score {0}/{1}", "Puan {0}/{1}"),
            ["resultStep"] = ("Step {0} · {1}", "Adım {0} · {1}"),
            ["resultClean"] = ("No mistakes", "Hatasız"),
            ["again"] = ("Again", "Tekrar"),
            ["finish"] = ("Finish", "Bitir"),
            ["mistake-wrong"] = ("Not the control this step needs.", "Bu adımın kumandası değil."),
            ["mistake-early"] = ("Too early.", "Henüz erken."),
            ["mistake-done"] = ("Already done.", "Bu zaten yapıldı."),
            ["mistake-answer"] = ("Not the right answer.", "Doğru cevap değil."),
            ["mistake-hygiene"] = ("Clean your hands before touching the patient.", "Hastaya dokunmadan önce ellerini temizle."),
            ["mistake"] = ("That counts as a mistake.", "Bu bir hata sayılır."),
        };

        public static string Get(PikoLanguage language, string key) =>
            Texts.TryGetValue(key, out var text) ? (language == PikoLanguage.Turkish ? text.Tr : text.En) : throw new KeyNotFoundException(key);

        static string Format(PikoLanguage language, string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, Get(language, key), values);

        // A mistake in words; null for a step that was already done in the exam, which says nothing then.
        public static string MistakeText(PikoLanguage language, bool exam, string code)
        {
            if (code == null || (exam && code == "done")) return null;
            return Texts.ContainsKey("mistake-" + code) ? Get(language, "mistake-" + code) : Get(language, "mistake");
        }

        // Title, step count, Start training, and Take exam only when the training has exam steps. Close only when given.
        public static VisualElement Start(Training training, PikoLanguage language, Action<TrainingMode> begin, Action close = null)
        {
            var card = Card("cockpit-start");
            card.Add(Text(training.title?.In(language), "cockpit-title"));
            int stepCount = training.steps?.Count ?? 0;
            card.Add(Text(Format(language, stepCount == 1 ? "step" : "steps", stepCount), "cockpit-subtitle"));
            var buttons = Row(card);
            buttons.Add(Press(Get(language, "begin"), () => begin(TrainingMode.Training), "cockpit-begin"));
            if (TrainingRun.HasExamSteps(training)) buttons.Add(Press(Get(language, "takeExam"), () => begin(TrainingMode.Exam), "cockpit-plain"));
            if (close != null) { var closing = Press(Get(language, "close"), close, "cockpit-plain"); closing.style.marginLeft = 8; buttons.Add(closing); }
            return card;
        }

        const int LongList = 14, ListWindow = 9;

        // The checklist: a row per step (done, current, pending), the current step, its hint in Training mode only, the
        // mistake feedback, the mistake count in Training mode, Next or the choices when the step asks for them, Leave.
        public static VisualElement Step(TrainingRunner runner, PikoLanguage language, string feedback, Action leave)
        {
            var run = runner.Run;
            var training = runner.Training;
            bool exam = runner.Mode == TrainingMode.Exam;
            var card = Card("cockpit-lesson-card");
            var head = new VisualElement(); head.AddToClassList("cockpit-head"); card.Add(head);
            head.Add(Text(training.title?.In(language), "cockpit-title"));
            // The explanations practice adds are not counted: they belong to the step they explain.
            var steps = training.steps.Where(s => !PracticeLesson.IsAdded(s)).ToList();
            var current = run.Current;
            bool reading = PracticeLesson.IsAdded(current);
            int count = steps.Count, finished = steps.Count(runner.IsDone);
            head.Add(Text(Format(language, "progress", Math.Max(1, Math.Min(finished + (reading ? 0 : 1), count)), count), "cockpit-progress"));
            if (exam) card.Add(Text(Get(language, "exam"), "cockpit-subtitle"));
            // An explanation has the card to itself; in practice a long list shows the steps around the current one.
            int from = 0, to = reading ? 0 : count;
            if (!exam && to > LongList)
            {
                from = Math.Max(0, Math.Min(steps.IndexOf(current) - 2, count - ListWindow));
                to = from + ListWindow;
            }
            // What to do now comes first, whole; the list of the steps follows and scrolls with it when it is long.
            var list = new List<VisualElement>();
            foreach (var step in steps.Skip(from).Take(to - from))
            {
                bool done = runner.IsDone(step), now = step == current;
                var row = Text((done ? "✓ " : now ? "▶ " : "○ ") + runner.Describe(step, language).Replace('\n', ' '), "cockpit-row");
                row.AddToClassList(done ? "cockpit-row--done" : now ? "cockpit-row--current" : "cockpit-row--pending");
                list.Add(row);
            }
            if (current != null)
            {
                var heading = runner.Heading(current);
                if (!string.IsNullOrEmpty(heading)) card.Add(Text(heading, "cockpit-current"));
                // What is read is set as running text, what is done as a heading.
                card.Add(Text(runner.Describe(current, language), !exam && current.kind == StepKinds.Say ? "lesson-text" : "cockpit-current"));
                var hint = current.hint?.In(language);
                // A step with its own text (a patient's request) still names the action in Training mode.
                if (string.IsNullOrEmpty(hint) && current.kind == StepKinds.Device && !string.IsNullOrEmpty(current.text?.In(language)))
                    hint = runner.ActionTitle(current, language);
                if (run.HintsShown && !string.IsNullOrEmpty(hint)) card.Add(Text(hint, "cockpit-hint"));
                var note = runner.Note(current, language);
                if (!string.IsNullOrEmpty(note)) card.Add(Text(note, "lesson-note"));
                                if (current.kind == StepKinds.Question && current.question?.choices != null)
                {
                    var choices = Row(card);
                    choices.style.flexWrap = Wrap.Wrap;
                    for (int i = 0; i < current.question.choices.Count; i++)
                    {
                        int choice = i;
                        var answer = Press(current.question.choices[i]?.In(language), () => runner.Answer(choice), "cockpit-plain");
                        // A long answer wraps inside the card instead of running out of it.
                        answer.style.whiteSpace = WhiteSpace.Normal; answer.style.maxWidth = Length.Percent(100); answer.style.height = StyleKeyword.Auto;
                        choices.Add(answer);
                    }
                }
            }
            if (!string.IsNullOrEmpty(feedback)) card.Add(Text(feedback, "cockpit-feedback"));
            if (!exam) card.Add(Text(Format(language, "mistakes", run.Mistakes), "cockpit-subtitle"));
            foreach (var row in list) card.Add(row);
            if (list.Count > 0) list[0].AddToClassList("cockpit-row--first");
            WindowBody.Wrap(card, exam ? 2 : 1, 0);
            var buttons = Row(card);
            if (current?.kind == StepKinds.Say) buttons.Add(Press(Get(language, "next"), runner.Next, "cockpit-begin"));
            buttons.Add(Press(Get(language, exam ? "leaveExam" : "leaveTraining"), leave, "cockpit-plain"));
            return card;
        }

        // Complete, or passed / not passed with the score in Exam mode; the mistakes and their steps; Again and Finish.
        public static VisualElement Result(TrainingRunner runner, PikoLanguage language, Action again, Action finish)
        {
            var run = runner.Run;
            bool exam = runner.Mode == TrainingMode.Exam;
            var card = Card("cockpit-result");
            card.Add(Text(Get(language, !exam ? "resultTraining" : run.Passed ? "resultPassed" : "resultFailed"), "cockpit-title"));
            if (exam) card.Add(Text(Format(language, "score", run.Correct, run.Scored), "cockpit-subtitle"));
            card.Add(Text(Format(language, "mistakes", run.Mistakes), "cockpit-subtitle"));
            var steps = runner.MistakeSteps.Where(i => i >= 0).Distinct().OrderBy(i => i).ToList();
            if (steps.Count == 0) card.Add(Text(Get(language, "resultClean"), "cockpit-hint"));
            foreach (var step in steps)
                card.Add(Text(Format(language, "resultStep", runner.Training.steps.Take(step + 1).Count(s => !PracticeLesson.IsAdded(s)), runner.Describe(runner.Training.steps[step], language)), "cockpit-feedback"));
            var buttons = Row(card);
            buttons.Add(Press(Get(language, "again"), again, "cockpit-begin"));
            buttons.Add(Press(Get(language, "finish"), finish, "cockpit-plain"));
            return card;
        }

        static VisualElement Card(string kind)
        {
            var card = new VisualElement();
            card.AddToClassList("cockpit-card");
            card.AddToClassList(kind);
            return card;
        }

        static VisualElement Row(VisualElement card)
        {
            var row = new VisualElement();
            row.AddToClassList("cockpit-buttons");
            card.Add(row);
            return row;
        }

        static Label Text(string text, string className)
        {
            var label = new Label(text ?? "");
            label.AddToClassList(className);
            return label;
        }

        static Button Press(string text, Action action, string className)
        {
            var button = new Button(action) { text = text ?? "" };
            button.AddToClassList(className);
            return button;
        }
    }
}
