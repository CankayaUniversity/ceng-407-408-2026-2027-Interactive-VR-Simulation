using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // A practice task an instructor arranged for a device (other than the bed, which has its own guide).
    // Steps are taken in order: a state step is ticked off once the device is in that state, an event
    // step when its action happens, a question step when it is answered, and a hand-hygiene step at the
    // hand-rub stand. The device's own rules and the standard task's hints still apply.
    public sealed class CustomPracticeGuide : EquipmentPracticeGuide
    {
        readonly PracticeTaskCatalogue catalogue;
        readonly PracticeTaskStep[] task;
        readonly EquipmentPracticeGuide standard;
        readonly Context context;
        int done;
        EquipmentState last;

        internal CustomPracticeGuide(string id, PracticeTaskCatalogue catalogue, IReadOnlyList<PracticeTaskStep> steps, EquipmentPracticeGuide standard)
            : base(id, HandHygiene.None, steps.Select(catalogue.Instruction).ToArray())
        {
            this.catalogue = catalogue;
            this.standard = standard;
            task = catalogue.Copy(steps).ToArray();
            context = new Context(this);
        }

        // The steps this guide follows, as saved in the project.
        public IReadOnlyList<PracticeTaskStep> Task => task;
        public string Kind => catalogue.Kind;
        // Nurse call: how long the learner took to answer the latest call.
        public double? ResponseSeconds { get; private set; }
        public override bool UsesHandRub => task.Any(step => step.action == PracticeTasks.CleanHands);
        public override bool StartsWithHandRub => task.Length > 0 && task[0].action == PracticeTasks.CleanHands;
        internal override int MistakesBeforeHint => standard.MistakesBeforeHint;
        public override string Title => standard.Title;
        public override string Goal => "Follow the steps your instructor arranged for this device, in order.";
        protected override string CompletionMessage =>
            (ResponseSeconds is double time ? "Call answered in " + time.ToString("0.0", CultureInfo.InvariantCulture) + " s. " : "") +
            (Mistakes == 0 ? "Task completed with no mistakes." : "Task completed. Mistakes: " + Mistakes + ".");

        PracticeTaskStep CurrentStepData => done < task.Length ? task[done] : null;
        PracticeStepType CurrentType => CurrentStepData == null ? null : catalogue.Type(CurrentStepData.action);

        PracticeQuestion Asked => Completed || last == null || CurrentType?.Question == null ? null
            : CurrentType.Question(last, CurrentStepData.value, done);
        public override string Question => Asked?.Prompt;
        public override IReadOnlyList<PracticeChoice> Choices => Asked?.Choices ?? base.Choices;
        protected override string CorrectChoice => Asked?.Correct;
        protected override PracticeTaskStep StepAt(int index) => index >= 0 && index < task.Length ? task[index] : null;

        protected override bool AnswerChoice(string choice, EquipmentState state)
        {
            if (state != null) last = state;
            var question = Asked;
            if (question == null) return false;
            if (choice != question.Correct)
            {
                RecordMistake(question.Wrong, question.Hint, subject: question.Subject);
                return false;
            }
            Feedback = question.Explanation;
            done++;
            Evaluate(last);
            return true;
        }

        protected override void ResetProgress()
        {
            done = 0; last = null;
            context.CalledAt = null; ResponseSeconds = null;
        }

        protected override bool CleanHandsStep(EquipmentState state)
        {
            if (CurrentStepData?.action != PracticeTasks.CleanHands)
            {
                Feedback = "Hands cleaned. This task does not ask for it at this step.";
                return false;
            }
            done++;
            Feedback = "Hands cleaned: rub all surfaces until dry (20–30 s).";
            return true;
        }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            last = evt.After;
            context.Seconds = seconds;
            if (evt.Action == EquipmentAction.Call) context.CalledAt = seconds;
            catalogue.Rules?.Invoke(evt, context);
            var type = CurrentType;
            if (type == null) return;
            if (evt.Action == EquipmentAction.Reset && !type.AcceptsReset)
            {
                // The device starts over; hand hygiene done at the start still counts.
                int keep = 0;
                while (keep < done && task[keep].action == PracticeTasks.CleanHands) keep++;
                done = keep; context.CalledAt = null;
                return;
            }
            if (type.IsHandHygiene && evt.Action != EquipmentAction.Reset)
            {
                RecordMistake(done == 0 ? "Clean your hands with hand rub before touching the equipment." : "Clean your hands with hand rub before you continue.",
                    "Look for the hand-rub stand on your left. Clean your hands there before using the device.", EquipmentAction.DispenseHandRub);
            }
            if (type.Event == null) return;
            var outcome = type.Event(evt, CurrentStepData.value, context);
            if (outcome.Mistake != null) RecordMistake(outcome.Mistake, outcome.Hint, outcome.Control);
            if (outcome.Done) done++;
        }

        protected override PracticeHint StepHint(EquipmentState state) =>
            PracticeTasks.HintForStep(catalogue, CurrentStepData, state);

        protected override PracticeHint RejectionHint(EquipmentRejection rejection) =>
            CurrentType?.IsHandHygiene == true ? StepHint(rejection.State) : standard.HintFor(rejection);

        protected override int Progress(EquipmentState s)
        {
            last = s;
            while (CurrentType is PracticeStepType type && type.State != null && type.State(s, CurrentStepData.value, context)) done++;
            return done;
        }

        sealed class Context : PracticeStepContext
        {
            readonly CustomPracticeGuide guide;
            public Context(CustomPracticeGuide guide) { this.guide = guide; }

            public override int? Latest(string type)
            {
                for (int i = guide.done - 1; i >= 0; i--) if (guide.task[i].action == type) return guide.task[i].value;
                return null;
            }
            public override int LatestIndex(string type)
            {
                for (int i = guide.done - 1; i >= 0; i--) if (guide.task[i].action == type) return i;
                return -1;
            }
            public override bool Has(string type) => guide.task.Any(step => step.action == type);
            public override void Mistake(string feedback, string hint, EquipmentAction? control = null, PracticeHintSubject subject = PracticeHintSubject.None) =>
                guide.RecordMistake(feedback, hint, control, subject);
            public override void RollBackTo(string type)
            {
                for (int i = guide.done - 1; i >= 0; i--)
                    if (guide.task[i].action == type) { guide.done = i; return; }
            }
            public override void Responded(double seconds) => guide.ResponseSeconds = seconds;
        }
    }
}
