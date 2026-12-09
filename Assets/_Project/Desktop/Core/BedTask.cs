using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // One step of a practice task an instructor arranged. Saved in the project with its equipment.
    [Serializable] public sealed class PracticeTaskStep
    {
        // Stable identifier of the step type (see BedTask.Types); value is its setting, if any.
        public string action;
        public int value;

        public PracticeTaskStep() { }
        public PracticeTaskStep(string action, int value = 0) { this.action = action; this.value = value; }
        public PracticeTaskStep Copy() => new PracticeTaskStep(action, value);
    }

    // The editable bed task: the steps, their order and their settings (backrest angle, bed height).
    // The task is checked against device state, so any order the instructor chooses can be practised.
    public static class BedTask
    {
        public const string CleanHands = PracticeTasks.CleanHands, LockBrake = "lockBrake", ReleaseBrake = "releaseBrake",
            CloseCurtain = "closeCurtain", OpenCurtain = "openCurtain", BedHeight = "bedHeight", Backrest = "backrest",
            LowerRail = "lowerRail", RaiseRail = "raiseRail";
        public const int MaximumSteps = PracticeTasks.MaximumSteps;

        static readonly int[] Angles = Enumerable.Range(0, EquipmentSession.MaximumBackrest / 15 + 1).Select(i => i * 15).ToArray();
        static readonly int[] Heights = Enumerable.Range(0, EquipmentSession.MaximumBedHeight + 1).ToArray();

        public static readonly IReadOnlyList<PracticeStepType> Types = new[]
        {
            Step(CleanHands, "Clean hands (hand-rub stand)"),
            Step(LockBrake, "Lock the brake"),
            Step(ReleaseBrake, "Release the brake"),
            Step(CloseCurtain, "Close the curtain"),
            Step(OpenCurtain, "Open the curtain"),
            Step(BedHeight, "Set the bed height", Heights, EquipmentSession.MaximumBedHeight, "Height"),
            Step(Backrest, "Set the backrest", Angles, 30, "Angle"),
            Step(LowerRail, "Lower the side rail"),
            Step(RaiseRail, "Raise the side rail")
        };

        static PracticeStepType Step(string id, string title, int[] values = null, int defaultValue = 0, string valueName = null) =>
            new PracticeStepType(id, title, v => Instruction(new PracticeTaskStep(id, v)), values, defaultValue, valueName,
                values == null ? (Func<int, string>)null : v => ValueLabel(id, v));

        // The bed in the shared editor; BedPracticeGuide follows it for both standard and custom tasks.
        public static readonly PracticeTaskCatalogue Catalogue = new PracticeTaskCatalogue("bed", Types.ToArray(), Default, Warnings);
        public static PracticeStepType Type(string id) => Types.FirstOrDefault(type => type.Id == id);

        // The original bed task: clean hands, make the bed safe and private, raise it for the procedure,
        // sit the patient up, then leave the bed low and open the curtain.
        public static List<PracticeTaskStep> Default() => new List<PracticeTaskStep>
        {
            new PracticeTaskStep(CleanHands),
            new PracticeTaskStep(LockBrake),
            new PracticeTaskStep(CloseCurtain),
            new PracticeTaskStep(BedHeight, EquipmentSession.MaximumBedHeight),
            new PracticeTaskStep(Backrest, 30),
            new PracticeTaskStep(BedHeight, 0),
            new PracticeTaskStep(OpenCurtain)
        };

        public static List<PracticeTaskStep> Copy(IEnumerable<PracticeTaskStep> steps) =>
            steps?.Select(step => step?.Copy()).ToList() ?? Default();

        public static bool IsDefault(IReadOnlyList<PracticeTaskStep> steps)
        {
            var standard = Default();
            return steps == null || (steps.Count == standard.Count &&
                steps.Zip(standard, (a, b) => a.action == b.action && a.value == b.value).All(same => same));
        }

        public static string ValueLabel(string action, int value)
        {
            if (action == Backrest) return value == 0 ? "0° (flat)" : value + "°";
            if (action != BedHeight) return "";
            if (value == 0) return "Lowest";
            if (value == EquipmentSession.MaximumBedHeight) return "Highest";
            return "Level " + value + " (+" + value * 8 + " cm)";
        }

        // What the learner reads in the task card.
        public static string Instruction(PracticeTaskStep step)
        {
            switch (step?.action)
            {
                case CleanHands: return "Clean your hands at the hand-rub stand.";
                case LockBrake: return "Lock the brake: press the red pedal at a wheel.";
                case ReleaseBrake: return "Release the brake: press the red pedal again.";
                case CloseCurtain: return "Close the privacy curtain (click the curtain).";
                case OpenCurtain: return "Open the curtain again.";
                case LowerRail: return "Lower the side rail (click the rail).";
                case RaiseRail: return "Raise the side rail (click the rail).";
                case BedHeight:
                    if (step.value == EquipmentSession.MaximumBedHeight) return "Raise the bed to its highest position with the bed-height ▲ key on the handset.";
                    if (step.value == 0) return "Lower the bed to its lowest position with the bed-height ▼ key on the handset.";
                    return "Set the bed height to level " + step.value + " with the bed-height ▲ ▼ keys on the handset.";
                case Backrest:
                    return step.value == 0 ? "Lower the backrest flat (0°) with the handset."
                        : "Set the backrest to " + step.value + "° with the handset.";
                default: return "Unknown step.";
            }
        }

        // Whether the bed is in the state the step asks for. Hand hygiene is not a bed state.
        public static bool Satisfied(PracticeTaskStep step, EquipmentState s)
        {
            switch (step.action)
            {
                case LockBrake: return s.BrakeLocked;
                case ReleaseBrake: return !s.BrakeLocked;
                case CloseCurtain: return s.CurtainClosed;
                case OpenCurtain: return !s.CurtainClosed;
                case LowerRail: return s.RailLowered;
                case RaiseRail: return !s.RailLowered;
                case BedHeight: return s.BedHeight == step.value;
                case Backrest: return s.BackrestDegrees == step.value;
                default: return false;
            }
        }

        public static void Validate(IReadOnlyList<PracticeTaskStep> steps)
        {
            if (steps == null) return;
            if (steps.Count == 0 || steps.Count > MaximumSteps)
                throw new InvalidDataException("A bed task needs between 1 and " + MaximumSteps + " steps.");
            foreach (var step in steps)
            {
                var type = step == null ? null : Type(step.action);
                if (type == null) throw new InvalidDataException("The bed task contains an unknown step.");
                if (type.HasValue ? !type.Values.Contains(step.value) : step.value != 0)
                    throw new InvalidDataException("The setting of \"" + type.Title + "\" is not available.");
            }
        }

        // Advice for the editor. The task stays usable; these only point out steps that may surprise the learner.
        // Each entry is the step index (0-based) and the message.
        public static List<(int Step, string Text)> Warnings(IReadOnlyList<PracticeTaskStep> steps)
        {
            var warnings = new List<(int, string)>();
            if (steps == null) return warnings;
            // The practice bed starts unprepared: brake released, lowest, curtain open, backrest flat, rail up.
            var s = new EquipmentState();
            bool cleaned = false;
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step?.action == CleanHands)
                {
                    if (cleaned && i > 0 && steps[i - 1].action == CleanHands) warnings.Add((i, "Hands were just cleaned in the previous step."));
                    cleaned = true;
                    continue;
                }
                if (step == null || Type(step.action) == null) continue;
                if (Satisfied(step, s))
                    warnings.Add((i, i == 0 || steps.Take(i).All(p => p.action == CleanHands)
                        ? "The bed already starts like this, so this step is ticked off straight away."
                        : "The bed is already like this after the steps above, so this step is ticked off straight away."));
                if ((step.action == BedHeight || step.action == Backrest) && !s.BrakeLocked)
                    warnings.Add((i, "The bed only moves with the brake locked. Add \"Lock the brake\" before this step."));
                Apply(step, s);
            }
            if (!cleaned) warnings.Add((-1, "This task has no hand-hygiene step."));
            return warnings;
        }

        static void Apply(PracticeTaskStep step, EquipmentState s)
        {
            switch (step.action)
            {
                case LockBrake: s.BrakeLocked = true; break;
                case ReleaseBrake: s.BrakeLocked = false; break;
                case CloseCurtain: s.CurtainClosed = true; break;
                case OpenCurtain: s.CurtainClosed = false; break;
                case LowerRail: s.RailLowered = true; break;
                case RaiseRail: s.RailLowered = false; break;
                case BedHeight: if (s.BrakeLocked) s.BedHeight = step.value; break;
                case Backrest: if (s.BrakeLocked) s.BackrestDegrees = step.value; break;
            }
        }
    }
}
