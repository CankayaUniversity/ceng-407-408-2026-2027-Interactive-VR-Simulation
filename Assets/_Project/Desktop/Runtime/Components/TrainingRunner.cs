using System;
using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Runs one training of the open scene in Training or Exam mode. It feeds the scene's equipment events into a
    // TrainingRun: a device action that puts a device into a step's state reports that step, any other action reports
    // its own name, and a refused action is judged by Refused. The runner is active from Start until Stop, the result
    // included; the cards and the scene's extras (the cockpit's flight) follow its events.
    public sealed class TrainingRunner : ISceneComponent
    {
        SceneContext context;
        readonly List<EquipmentSession> sessions = new List<EquipmentSession>();
        readonly HashSet<TrainingStep> done = new HashSet<TrainingStep>();
        readonly List<int> mistakeSteps = new List<int>();
        int counted;
        string lastAction;

        public bool Active => Run != null;
        public TrainingRun Run { get; private set; }
        public Training Training { get; private set; }
        public TrainingMode Mode { get; private set; }
        // The latest mistake since the last finished step (code and the action that caused it), or null.
        public (string Code, string Action)? LastMistake { get; private set; }
        // The step index of every scored mistake, in order.
        public IReadOnlyList<int> MistakeSteps => mistakeSteps;
        public event Action<TrainingRun> Started, Ended;
        // A step finished, a mistake was made or the run finished.
        public event Action Changed;

        public void Attach(SceneContext context) { this.context = context; context.Changed += ChooseAgain; }
        public void Detach()
        {
            Stop();
            if (context != null) context.Changed -= ChooseAgain;
            context = null; chosen = null;
        }

        // The project's trainings, then the ones the scene's packs bring and the scene's default, when the project does
        // not have them (an edited one is in the project under the same id).
        public IReadOnlyList<Training> Trainings
        {
            get
            {
                var all = context?.Project?.trainings?.Where(t => t != null).ToList() ?? new List<Training>();
                foreach (var more in PackDefaults.Append(Default))
                    if (more != null && all.All(t => t.id != more.id)) all.Add(more);
                return all;
            }
        }

        // The training the scene offers on entry (DefaultTraining). Asked for every frame, so it is kept until the project
        // changes (SceneContext.Changed).
        Training chosen;
        public Training Default => context == null ? null : chosen ?? (chosen = DefaultTraining.Choose(context.Project, PackDefaults));
        void ChooseAgain() => chosen = null;
        IEnumerable<Training> PackDefaults => (context?.ActivePacks ?? Array.Empty<IContentPack>())
            .Select(pack => pack.DefaultTraining(context.Project)).Where(t => t != null);

        public Training Find(string id) => Trainings.FirstOrDefault(t => t.id == id);

        // Starts the training from its first step; a running one (the same one for Again) is replaced without Ended.
        // The room devices the training uses are reset first. Throws in Exam mode without exam steps.
        public void Start(string trainingId, TrainingMode mode)
        {
            if (context == null) throw new InvalidOperationException("The runner is not attached to a scene.");
            var training = Find(trainingId) ?? throw new ArgumentException("No training " + trainingId + " in this scene.", nameof(trainingId));
            if (mode == TrainingMode.Exam && !TrainingRun.HasExamSteps(training)) throw new InvalidOperationException("This training has no exam steps.");
            // Practice teaches instead of asking; the exam runs the training as it is saved.
            if (mode == TrainingMode.Training) training = PracticeLesson.For(training, context.Project, KindOf);
            var room = context.Scene?.Equipment?.Session;
            var run = new TrainingRun(training, mode, KindOf, context.Rules);
            Release();
            Run = run; Training = training; Mode = mode;
            done.Clear(); mistakeSteps.Clear(); counted = 0; LastMistake = null;
            if (room != null)
                foreach (var id in training.steps.Where(s => s?.kind == StepKinds.Device).Select(s => s.target).Distinct())
                    if (room.Read(id) != null) room.Execute(id, EquipmentAction.Reset, out _);
            run.StepDone += OnStepDone;
            run.Mistake += OnMistake;
            run.RunFinished += OnFinished;
            run.Start();
            foreach (var session in new[] { room, context.Scene?.Cockpit?.Session }.Where(s => s != null))
            {
                session.Performed += OnPerformed;
                session.Rejected += OnRejected;
                sessions.Add(session);
            }
            Started?.Invoke(run);
        }

        public void Stop()
        {
            var run = Run;
            if (run == null) return;
            Release();
            Ended?.Invoke(run);
        }

        public void Next() => Run?.Next();
        public void Answer(int choice) => Run?.Answer(choice);
        public void Arrived(string hotspotId) => Run?.Arrived(hotspotId);
        public bool IsDone(TrainingStep step) => step != null && done.Contains(step);
        // Whether the running training has a device step on this equipment.
        public bool Uses(string equipmentId) => Active && equipmentId != null && Training.steps.Any(s => s?.kind == StepKinds.Device && s.target == equipmentId);
        // Whether the trainee may operate this room device now: the training's devices, and a hand-rub device, because
        // the hand-hygiene rule asks for clean hands before any patient device.
        public bool CanUse(string equipmentId) => Uses(equipmentId) || (Active && KindOf(equipmentId) == "hygiene");
        // The point the current step asks the trainee to reach, or null; that point stays reachable during the run.
        public string CurrentVisit => Run?.Current is TrainingStep step && step.kind == StepKinds.Visit ? step.target : null;

        // A question: its prompt, with the step text above it when both are set. Else the step text, the point's title or the action's catalogue title.
        public string Describe(TrainingStep step, PikoLanguage language)
        {
            if (step == null) return "";
            var text = step.text?.In(language);
            if (step.kind == StepKinds.Question)
            {
                var prompt = step.question?.prompt?.In(language);
                if (string.IsNullOrEmpty(prompt)) return text ?? "";
                return string.IsNullOrEmpty(text) ? prompt : text + "\n" + prompt;
            }
            if (!string.IsNullOrEmpty(text)) return text;
            if (step.kind == StepKinds.Visit) return context?.Project?.editor?.hotspots?.FirstOrDefault(s => s?.id == step.target)?.title ?? "";
            return ActionTitle(step, language);
        }

        // What an explanation practice added is about: the point's or the device's title; null for every other step.
        public string Heading(TrainingStep step) => !PracticeLesson.IsAdded(step) ? null
            : context?.Project?.editor?.hotspots?.FirstOrDefault(s => s?.id == step.target)?.title
              ?? context?.Project?.equipment?.FirstOrDefault(d => d?.id == step.target)?.title;

        // Why a device step is done, for practice; null in an exam and without a note.
        public string Note(TrainingStep step, PikoLanguage language) =>
            Mode == TrainingMode.Training && step?.kind == StepKinds.Device ? DeviceLessons.Note(step.action)?.In(language) : null;

        // The device action's catalogue title with its value ("Set the backrest · 30"), else the action's name.
        public string ActionTitle(TrainingStep step, PikoLanguage language)
        {
            var title = context?.Catalogue?.For(KindOf(step?.target)).FirstOrDefault(a => a.Action == step.action)?.Title?.In(language);
            if (string.IsNullOrEmpty(title)) return step?.action ?? "";
            return step.value != 0 ? title + " · " + step.value : title;
        }

        string KindOf(string equipmentId) =>
            context?.Scene?.Equipment?.Session.KindOf(equipmentId) ?? context?.Scene?.Cockpit?.Session.KindOf(equipmentId);

        void Release()
        {
            foreach (var session in sessions) { session.Performed -= OnPerformed; session.Rejected -= OnRejected; }
            sessions.Clear();
            if (Run != null) { Run.StepDone -= OnStepDone; Run.Mistake -= OnMistake; Run.RunFinished -= OnFinished; }
            Run = null; Training = null;
        }

        void OnPerformed(EquipmentEvent e)
        {
            // A reset is the runner's or the scene's own (Start, a cold start), never the trainee's action.
            if (Run == null || e.Action == EquipmentAction.Reset) return;
            // Using a device of the training passes over an explanation that is still open.
            if (Uses(e.EquipmentId)) while (PracticeLesson.IsAdded(Run.Current)) Run.Next();
            var kind = KindOf(e.EquipmentId);
            var current = Run.Current;
            var reached = new[] { current }.Concat(Training.steps)
                .FirstOrDefault(s => s != null && s.kind == StepKinds.Device && s.target == e.EquipmentId && !done.Contains(s)
                    && context.Catalogue != null && context.Catalogue.Satisfied(kind, s.action, s.value, e.After));
            lastAction = e.Action.ToString();
            // Not there yet: a press that changes the current step's setting reports that setting (the backrest at 30°
            // of a 45° step), so an ordered run sees an adjustment, not a stray control.
            if (reached == null && current?.kind == StepKinds.Device && current.target == e.EquipmentId && context.Catalogue != null
                && context.Catalogue.ValueOf(kind, current.action, e.After) is int setting && setting != context.Catalogue.ValueOf(kind, current.action, e.Before))
                reached = new TrainingStep { action = current.action, value = setting };
            var session = sessions.FirstOrDefault(s => s.Read(e.EquipmentId) != null);
            // The airspeed before the action is the signal the cockpit's late-pull rule reads.
            var signals = new Dictionary<string, double> { [CockpitRules.AirspeedSignal] = e.Before.AirspeedKnots };
            Run.DeviceActed(e.EquipmentId, reached?.action ?? lastAction, reached?.value ?? 0, id => session?.Read(id), signals);
        }

        void OnRejected(EquipmentRejection rejection)
        {
            if (Run == null) return;
            if (Uses(rejection.EquipmentId)) while (PracticeLesson.IsAdded(Run.Current)) Run.Next();
            lastAction = rejection.Action.ToString();
            Run.Refused(rejection.EquipmentId, lastAction);
        }

        void OnStepDone(TrainingStep step)
        {
            done.Add(step);
            LastMistake = null;
            Changed?.Invoke();
        }

        void OnMistake(TrainingStep step, string code)
        {
            LastMistake = (code, lastAction);
            if (Run.Mistakes != counted) { counted = Run.Mistakes; mistakeSteps.Add(Training.steps.IndexOf(step)); }
            Changed?.Invoke();
        }

        void OnFinished(TrainingRun run) => Changed?.Invoke();
    }
}
