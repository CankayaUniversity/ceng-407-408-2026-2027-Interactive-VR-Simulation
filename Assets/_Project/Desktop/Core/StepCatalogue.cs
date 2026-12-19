using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // One device action an instructor can put in a step. Values is empty when the action has no setting.
    public sealed class StepAction
    {
        public string Kind, Action;
        public LocalText Title;
        public IReadOnlyList<int> Values;
        // Whether a device state completes this action with a value; null when only the event itself completes it.
        public Func<EquipmentState, int, bool> Satisfied;
    }

    // The device actions packs offer, by equipment kind. TrainingValidation asks it whether a step is legal.
    public sealed class StepCatalogue : IStepCatalogue
    {
        readonly List<StepAction> actions = new List<StepAction>();

        public void Add(IEnumerable<StepAction> more) => actions.AddRange(more);

        public IReadOnlyList<StepAction> For(string equipmentKind) => actions.Where(a => a.Kind == equipmentKind).ToList();

        // Without Values the only legal value is 0.
        public bool Accepts(string kind, string action, int value) =>
            actions.Any(a => a.Kind == kind && a.Action == action && (a.Values == null || a.Values.Count == 0 ? value == 0 : a.Values.Contains(value)));

        // True when the device's state already is what the step asks for (state-checked steps only).
        public bool Satisfied(string kind, string action, int value, EquipmentState state) =>
            state != null && actions.Any(a => a.Kind == kind && a.Action == action && a.Satisfied != null && a.Satisfied(state, value));

        // The setting the device is at for an action with settings (the backrest's angle), or null.
        public int? ValueOf(string kind, string action, EquipmentState state)
        {
            var known = actions.FirstOrDefault(a => a.Kind == kind && a.Action == action && a.Satisfied != null && a.Values != null && a.Values.Count > 0);
            if (known == null || state == null) return null;
            foreach (var value in known.Values) if (known.Satisfied(state, value)) return value;
            return null;
        }
    }

    // Asks each set of rules in turn; the first mistake code wins. Every set sees every action so stateful rules stay current.
    public sealed class CompositeRules : IStepRules
    {
        readonly IReadOnlyList<IStepRules> rules;
        public CompositeRules(IEnumerable<IStepRules> rules) { this.rules = rules.ToList(); }

        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals)
        {
            string first = null;
            foreach (var rule in rules)
            {
                var code = rule.Check(current, equipmentKind, action, value, signals);
                if (first == null) first = code;
            }
            return first;
        }

        public void Reset() { foreach (var rule in rules) rule.Reset(); }
    }
}
