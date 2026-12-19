using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Step actions of the nursing-room devices, taken from the practice-task catalogues.
    public static class NursingActions
    {
        public static IEnumerable<StepAction> All { get; } = DeviceLibrary.All
            .Select(device => PracticeTasks.For(device.Kind))
            .Where(catalogue => catalogue != null)
            .SelectMany(catalogue => catalogue.Types.Select(type => new StepAction
            {
                Kind = catalogue.Kind, Action = type.Id, Title = new LocalText { en = type.Title }, Values = type.Values,
                Satisfied = (state, value) => catalogue.Satisfied(type.Id, value, state)
            }))
            .ToList();
    }

    // Hand hygiene before patient contact. Stateful per run: Reset forgets that the hands were cleaned.
    public sealed class NursingRules : IStepRules
    {
        public const string HygieneCode = "hygiene";
        static readonly string[] PatientKinds = { "bed", "monitor", "pump", "oxygen", "bp" };

        public bool HandsClean { get; set; }

        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) =>
            Touch(PatientKinds.Contains(equipmentKind), action);

        // Using the hand-rub stand cleans the hands; touching a patient device with dirty hands is a mistake.
        internal string Touch(bool patientContact, string action)
        {
            if (action == PracticeTasks.CleanHands || action == EquipmentAction.DispenseHandRub.ToString()) { HandsClean = true; return null; }
            return patientContact && !HandsClean ? HygieneCode : null;
        }

        public void Reset() => HandsClean = false;
    }
}
