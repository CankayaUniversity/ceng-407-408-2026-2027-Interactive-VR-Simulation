using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Step actions of the cockpit: the twelve checklist actions, named after their EquipmentAction.
    public static class CockpitActions
    {
        public static IEnumerable<StepAction> All { get; } = CockpitChecklist.Steps
            .Select((step, i) => new StepAction
            {
                Kind = CockpitChecklist.Kind, Action = step.Action.ToString(), Values = new int[0],
                Title = new LocalText { en = CockpitText.Step(PikoLanguage.English, i), tr = CockpitText.Step(PikoLanguage.Turkish, i) }
            })
            .ToList();
    }

    // The takeoff checklist as one ordered, fully scored training.
    public static class CockpitTraining
    {
        public const string Id = "cockpit-takeoff";

        public static Training Default() => new Training
        {
            id = Id,
            title = new LocalText { en = CockpitText.Get(PikoLanguage.English, "startTitle"), tr = CockpitText.Get(PikoLanguage.Turkish, "startTitle") },
            ordered = true,
            allowedMistakes = CockpitChecklist.MistakesToPass,
            steps = CockpitChecklist.Steps.Select((step, i) => new TrainingStep
            {
                id = "cockpit-" + (i + 1), kind = StepKinds.Device, target = CockpitChecklist.EquipmentId, action = step.Action.ToString(), exam = true,
                text = new LocalText { en = CockpitText.Step(PikoLanguage.English, i), tr = CockpitText.Step(PikoLanguage.Turkish, i) },
                hint = new LocalText { en = CockpitText.Hint(PikoLanguage.English, i), tr = CockpitText.Hint(PikoLanguage.Turkish, i) }
            }).ToList()
        };

        // What the card says about a mistake (TrainingRun codes): in training the clicked control and the next one, in
        // the exam only the kind of mistake. Null for a code the cockpit does not explain.
        public static string Feedback(PikoLanguage language, bool exam, string code, string action, TrainingStep current)
        {
            string Control(string name)
            {
                var index = Enum.TryParse<EquipmentAction>(name, out var parsed) ? CockpitChecklist.IndexOf(parsed) : -1;
                return index < 0 ? "" : CockpitText.ControlName(language, CockpitChecklist.Steps[index].Control);
            }
            switch (code)
            {
                case "wrong": return exam ? CockpitText.Get(language, "wrongExam") : CockpitText.Format(language, "wrongTraining", Control(action), Control(current?.action));
                case "done": return exam ? "" : CockpitText.Format(language, "doneTraining", Control(current?.action));
                case "early": return CockpitText.Get(language, exam ? "earlyExam" : "earlyTraining");
                case CockpitRules.LateCode: return exam ? "" : CockpitText.Get(language, "lateTraining");
                default: return null;
            }
        }

        // Training only: the pull is due and the speed is already past the late mark.
        public static string Nudge(PikoLanguage language, bool exam, TrainingStep current, double knots) =>
            !exam && CockpitRules.IsLate(current?.action, knots) ? CockpitText.Get(language, "pullNow") : null;
    }

    // Pulling the yoke at or past the late speed is a mistake. The airspeed comes in as the "airspeed" signal.
    public sealed class CockpitRules : IStepRules
    {
        public const string LateCode = "late", AirspeedSignal = "airspeed";

        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) =>
            equipmentKind == CockpitChecklist.Kind && signals != null && signals.TryGetValue(AirspeedSignal, out var knots) && IsLate(action, knots) ? LateCode : null;

        internal static bool IsLate(string action, double knots) => action == EquipmentAction.PullYoke.ToString() && knots >= CockpitChecklist.LateKnots;

        public void Reset() { }
    }
}
