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
