using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    public enum TrainingMode { Training, Exam }

    // Pack-supplied judgement of a device action. Check returns a mistake code or null; Reset clears per-run state.
    public interface IStepRules
    {
        string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals);
        void Reset();
    }

    // Engine-free run of one Training (or its Exam mode). The event that ends the run is RunFinished because
    // the bool property is already called Finished.
    public sealed class TrainingRun
    {
        readonly Training training;
        readonly TrainingMode mode;
        readonly Func<string, string> kindOf;
        readonly IStepRules rules;
        bool[] closed, right;
        bool started;
        // The latest value reported for a device and action, to tell an adjustment toward a step's value from a mistake.
        readonly Dictionary<string, int> lastValues = new Dictionary<string, int>();

        public TrainingRun(Training training, TrainingMode mode, Func<string, string> kindOf, IStepRules rules)
        {
            this.training = training ?? throw new ArgumentNullException(nameof(training));
            this.mode = mode; this.kindOf = kindOf; this.rules = rules;
        }

        public static bool HasExamSteps(Training training) => training?.steps != null && training.steps.Any(s => s != null && s.exam);

        public event Action<TrainingStep> StepStarted, StepDone;
        public event Action<TrainingStep, string> Mistake;
        public event Action<TrainingRun> RunFinished;

        public TrainingStep Current => !started || closed == null ? null : training.steps.Where((s, i) => !closed[i]).FirstOrDefault();
        public int Mistakes { get; private set; }
        public int Correct => right == null ? 0 : training.steps.Where((s, i) => right[i] && Scores(s)).Count();
        public int Scored => training.steps.Count(Scores);
        public bool Finished => started && Current == null;
        public bool Passed => Mistakes <= training.allowedMistakes;
        public bool HintsShown => mode == TrainingMode.Training;

        // Training scores every step; Exam scores only the exam-marked ones (the rest must still be done).
        bool Scores(TrainingStep step) => mode == TrainingMode.Training || step.exam;

        public void Start()
        {
            if (mode == TrainingMode.Exam && !HasExamSteps(training)) throw new InvalidOperationException("This training has no exam steps.");
            closed = new bool[training.steps.Count]; right = new bool[training.steps.Count];
            lastValues.Clear();
            Mistakes = 0; started = true;
            rules?.Reset();
            StepStarted?.Invoke(Current);
        }

        public void DeviceActed(string equipmentId, string action, int value, Func<string, EquipmentState> stateOf, IReadOnlyDictionary<string, double> signals)
        {
            var current = Current;
            if (current == null) return;
            // With only action and value reported, they are the new state; stateOf stays for rules that need more.
            bool Matches(TrainingStep s) => s.kind == StepKinds.Device && s.target == equipmentId && s.action == action && (s.value == 0 || s.value == value);
            var code = rules?.Check(current, kindOf?.Invoke(equipmentId), action, value, signals);
            if (code != null) AddMistake(current, code);
            var steps = training.steps;
            var key = equipmentId + "\n" + action;
            int? last = lastValues.TryGetValue(key, out var previous) ? previous : (int?)null;
            lastValues[key] = value;
            if (training.ordered)
            {
                if (Matches(current)) { Close(current, true); return; }
                // On the way to the step's value (15° to 30° of a 45° backrest): adjusting, not a mistake.
                if (current.kind == StepKinds.Device && current.target == equipmentId && current.action == action && current.value != 0
                    && (last == null || Math.Abs(value - current.value) < Math.Abs(last.Value - current.value))) return;
                var currentIndex = steps.IndexOf(current);
                if (steps.Where((s, i) => i > currentIndex && Matches(s)).Any()) AddMistake(current, "early");
                else if (steps.Where((s, i) => i < currentIndex && Matches(s)).Any()) AddMistake(current, "done");
                else if (current.kind == StepKinds.Device && current.target == equipmentId) AddMistake(current, "wrong");
            }
            else
            {
                var hit = steps.Where((s, i) => !closed[i] && Matches(s)).FirstOrDefault();
                if (hit != null) Close(hit, true);
            }
        }

        // The device refused the action (out of turn, too early, already used); nothing changed, so no step closes.
        // Only ordered runs judge it: "early" when it is the current step's action, "wrong" for another control, and
        // "done" (reported, not scored) for a step already closed, as the cockpit always did.
        public void Refused(string equipmentId, string action)
        {
            var current = Current;
            if (current == null || !training.ordered) return;
            bool Is(TrainingStep s) => s.kind == StepKinds.Device && s.target == equipmentId && s.action == action;
            var index = training.steps.IndexOf(current);
            if (training.steps.Where((s, i) => i < index && Is(s)).Any()) Mistake?.Invoke(current, "done");
            else AddMistake(current, Is(current) ? "early" : "wrong");
        }

        public void Arrived(string hotspotId)
        {
            var step = training.ordered ? Current : training.steps.Where((s, i) => !closed[i] && s.kind == StepKinds.Visit && s.target == hotspotId).FirstOrDefault();
            if (step != null && step.kind == StepKinds.Visit && step.target == hotspotId) Close(step, true);
        }

        public void Next()
        {
            var step = Current;
            if (step != null && step.kind == StepKinds.Say) Close(step, true);
        }

        public void Answer(int choice)
        {
            var step = Current;
            if (step == null || step.kind != StepKinds.Question) return;
            if (choice == step.question.answer) { Close(step, true); return; }
            AddMistake(step, "answer");
            if (mode == TrainingMode.Exam) Close(step, false);
        }

        void AddMistake(TrainingStep step, string code)
        {
            if (Scores(step)) Mistakes++;
            Mistake?.Invoke(step, code);
        }

        void Close(TrainingStep step, bool correct)
        {
            var index = training.steps.IndexOf(step);
            closed[index] = true; right[index] = correct;
            StepDone?.Invoke(step);
            var next = Current;
            if (next != null) StepStarted?.Invoke(next); else RunFinished?.Invoke(this);
        }
    }
}
