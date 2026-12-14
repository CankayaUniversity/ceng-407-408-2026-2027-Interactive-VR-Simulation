using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // The takeoff checklist as a practice task: training explains each mistake and shows hints,
    // the exam only counts. Wrong controls and early or late pulls are mistakes; repeating a
    // control that is already done is not.
    public sealed class CockpitPracticeGuide : EquipmentPracticeGuide
    {
        readonly List<int> mistakeSteps = new List<int>();

        public CockpitPracticeGuide(string equipmentId, PikoLanguage language, bool exam)
            : base(equipmentId, StepTexts(language))
        {
            Language = language;
            Exam = exam;
        }

        public bool Exam { get; }
        public PikoLanguage Language { get; }
        public bool Passed => Mistakes <= CockpitChecklist.MistakesToPass;
        // The 0-based step each mistake was made at, in order.
        public IReadOnlyList<int> MistakeSteps => mistakeSteps;
        public override string Title => CockpitText.Get(Language, Exam ? "examTitle" : "startTitle");
        public override string Goal => CockpitText.Get(Language, "startSubtitle");
        // The card shows Hint itself; Piko stays silent in training and exam.
        protected override bool RaisesPikoHints => false;
        protected override string CompletionMessage => null;

        public string Hint => Exam || Completed || CurrentStep >= CockpitChecklist.StepCount ? null : CockpitText.Hint(Language, CurrentStep);

        // Training only: the learner is at the pull and already past the late speed.
        public string Nudge(EquipmentState state) =>
            !Exam && !Completed && CurrentStep == CockpitChecklist.StepCount - 1 && state != null && state.AirspeedKnots >= CockpitChecklist.LateKnots
                ? CockpitText.Get(Language, "pullNow")
                : null;

        static string[] StepTexts(PikoLanguage language) =>
            Enumerable.Range(0, CockpitChecklist.StepCount).Select(i => CockpitText.Step(language, i)).ToArray();

        protected override int Progress(EquipmentState state) => state.CockpitStep;

        protected override bool CountsAsMistake(EquipmentRejection rejection) => rejection.Reason != CockpitChecklist.AlreadyDone;

        protected override string RejectionFeedback(EquipmentRejection rejection)
        {
            string Next() => CockpitText.ControlName(Language,
                CockpitChecklist.Steps[Math.Min(rejection.State.CockpitStep, CockpitChecklist.StepCount - 1)].Control);
            switch (rejection.Reason)
            {
                case CockpitChecklist.WrongControl:
                    if (Exam) return CockpitText.Get(Language, "wrongExam");
                    var clicked = CockpitChecklist.Steps[Math.Max(0, CockpitChecklist.IndexOf(rejection.Action))].Control;
                    return CockpitText.Format(Language, "wrongTraining", CockpitText.ControlName(Language, clicked), Next());
                case CockpitChecklist.AlreadyDone:
                    return Exam ? "" : CockpitText.Format(Language, "doneTraining", Next());
                case CockpitChecklist.TooEarly:
                    return CockpitText.Get(Language, Exam ? "earlyExam" : "earlyTraining");
                default:
                    return base.RejectionFeedback(rejection);
            }
        }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.Action == EquipmentAction.PullYoke && evt.Before.AirspeedKnots >= CockpitChecklist.LateKnots)
                RecordMistake(Exam ? "" : CockpitText.Get(Language, "lateTraining"), CockpitText.Get(Language, "lateTraining"));
        }

        protected override void OnMistakeRecorded() => mistakeSteps.Add(CurrentStep);

        protected override void ResetProgress() => mistakeSteps.Clear();
    }
}
