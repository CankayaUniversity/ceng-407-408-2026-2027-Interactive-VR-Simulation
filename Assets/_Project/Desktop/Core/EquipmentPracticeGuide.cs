using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorkplaceStudio.Core
{
    public sealed class PracticeChoice
    {
        public string Id { get; }
        public string Label { get; }
        internal PracticeChoice(string id, string label) { Id = id; Label = label; }
    }

    // Whether the standard task starts with hand hygiene before using patient equipment.
    public enum HandHygiene { None, Before }

    public enum PracticeHintSubject { None, Display, WasteItem }

    public sealed class PracticeHint
    {
        public string Text { get; }
        public EquipmentAction? Control { get; }
        public PracticeHintSubject Subject { get; }

        internal PracticeHint(string text, EquipmentAction? control = null, PracticeHintSubject subject = PracticeHintSubject.None)
        {
            Text = text;
            Control = control;
            Subject = subject;
        }
    }

    // Step-by-step task for the single-device training room. It observes equipment
    // events, so the same guide works for buttons, physical clicks or a later XR adapter.
    public abstract class EquipmentPracticeGuide
    {
        internal virtual int MistakesBeforeHint => 2;
        public const string HygieneBeforeStep = "Clean your hands at the hand-rub stand before touching the equipment.";
        static readonly PracticeChoice[] NoChoices = new PracticeChoice[0];
        readonly string[] steps;
        readonly int taskSteps;
        PracticeTaskCatalogue standardCatalogue;
        IReadOnlyList<PracticeTaskStep> standardSteps;
        int consecutiveMistakes;
        PracticeHint mistakeHint;
        bool hintShown;

        protected EquipmentPracticeGuide(string equipmentId, params string[] steps) : this(equipmentId, HandHygiene.None, steps) { }

        protected EquipmentPracticeGuide(string equipmentId, HandHygiene hygiene, params string[] steps)
        {
            EquipmentId = equipmentId;
            Hygiene = hygiene;
            taskSteps = steps.Length;
            var all = new List<string>(steps);
            if (hygiene == HandHygiene.Before) all.Insert(0, HygieneBeforeStep);
            this.steps = all.ToArray();
        }

        // The device's practice task: its standard guide, or the instructor's own steps when the project has them.
        // With teach the guide is for practice and asks no questions; without it, for the exam.
        public static EquipmentPracticeGuide For(EquipmentDefinition device, bool teach)
        {
            var guide = For(device);
            if (teach) guide?.Teach();
            return guide;
        }

        public static EquipmentPracticeGuide For(EquipmentDefinition device)
        {
            var standard = Standard(device);
            if (standard == null || device.kind == "bed") return standard;
            var catalogue = PracticeTasks.For(device.kind);
            if (catalogue == null) return standard;
            if (device.task != null) return new CustomPracticeGuide(device.id, catalogue, device.task, standard);
            standard.standardCatalogue = catalogue;
            standard.standardSteps = catalogue.Default();
            return standard;
        }

        static EquipmentPracticeGuide Standard(EquipmentDefinition device)
        {
            switch (device?.kind)
            {
                case "pump": return new PumpPracticeGuide(device.id);
                case "monitor": return new MonitorPracticeGuide(device.id);
                case "call": return new CallPracticeGuide(device.id);
                case "bed": return new BedPracticeGuide(device.id, device.task);
                case "oxygen": return new OxygenPracticeGuide(device.id);
                case "hygiene": return new HygienePracticeGuide(device.id);
                case "waste": return new WastePracticeGuide(device.id);
                case "bp": return new BloodPressurePracticeGuide(device.id);
                default: return null;
            }
        }

        public string EquipmentId { get; }
        public HandHygiene Hygiene { get; }
        // Whether the training room offers the hand-rub stand, and whether the task begins there.
        public virtual bool UsesHandRub => Hygiene != HandHygiene.None;
        public virtual bool StartsWithHandRub => Hygiene == HandHygiene.Before;
        readonly NursingRules hygieneRules = new NursingRules();
        public bool HandsClean => hygieneRules.HandsClean;
        public abstract string Title { get; }
        public abstract string Goal { get; }
        public IReadOnlyList<string> Steps => steps;
        public int CurrentStep { get; private set; }
        public bool Completed { get; private set; }
        public int Mistakes { get; private set; }
        public string Feedback { get; protected set; }
        public event Action<PracticeHint> PikoHintChanged;
        // A mistake that is not yet enough for a hint: the hint Piko would give if the next attempt
        // fails too, so its voice can be prepared ahead of time.
        public event Action<PracticeHint> PikoHintLikely;
        // A question for the current step, answered with one of Choices.
        public virtual string Question => null;
        public virtual IReadOnlyList<PracticeChoice> Choices => NoChoices;
        // Practice teaches: where the exam asks, the learner reads the answer explained and goes on with Continue.
        public bool Teaching { get; private set; }
        bool AtReading => Teaching && !Completed && Choices.Count > 0;
        // The explanation to read at the current step; null when the step is done on the device.
        public LocalText Reading(EquipmentState state)
        {
            if (!AtReading) return null;
            var step = StepAt(CurrentStep);
            var right = Choices.FirstOrDefault(choice => choice.Id == CorrectChoice)?.Label ?? "";
            return DeviceLessons.Reading(step?.action, step?.value ?? 0, CorrectChoice, state) ?? new LocalText { en = right };
        }
        // Why the current step is done; null without a note.
        public LocalText Note => Completed || AtReading ? null : DeviceLessons.Note(StepAt(CurrentStep)?.action);
        public void Continue(EquipmentState state)
        {
            if (!AtReading || !Answer(CorrectChoice, state)) return;
            if (!Completed) Feedback = null;
        }
        // The Id of the right one of Choices.
        protected virtual string CorrectChoice => null;
        // The task step behind a line of Steps.
        protected virtual PracticeTaskStep StepAt(int index) =>
            standardSteps != null && index >= 0 && index < standardSteps.Count ? standardSteps[index] : null;

        void Teach()
        {
            Teaching = true;
            for (int i = 0; i < steps.Length; i++)
                if (StepAt(i) is PracticeTaskStep step) steps[i] = DeviceLessons.ReadingInstruction(step.action, step.value) ?? steps[i];
        }
        public bool Answer(string choice, EquipmentState state)
        {
            int previousMistakes = Mistakes;
            bool correct = AnswerChoice(choice, state);
            if (correct || Mistakes != previousMistakes) UpdateHint(previousMistakes, state);
            return correct;
        }

        protected virtual bool AnswerChoice(string choice, EquipmentState state) => false;
        protected abstract string CompletionMessage { get; }
        // The current step counted within the device task, without a leading hand-hygiene step.
        protected int TaskStep => Hygiene == HandHygiene.Before ? CurrentStep - 1 : CurrentStep;

        public void Start(EquipmentState state) { Restart(); Evaluate(state); }

        public void Restart()
        {
            CurrentStep = 0; Completed = false; Mistakes = 0; Feedback = null;
            hygieneRules.Reset();
            ResetProgress();
            ClearHint();
        }

        public void Observe(EquipmentEvent evt, double seconds)
        {
            if (evt == null || evt.EquipmentId != EquipmentId || Completed) return;
            int previousMistakes = Mistakes;
            Feedback = null;
            if (Hygiene == HandHygiene.Before && evt.Action != EquipmentAction.Reset && hygieneRules.Touch(true, evt.Action.ToString()) != null)
            {
                RecordMistake("Clean your hands with hand rub before touching the equipment.",
                    "Look for the hand-rub stand on your left. Clean your hands there before using the device.", EquipmentAction.DispenseHandRub);
            }
            OnEvent(evt, seconds);
            Evaluate(evt.After);
            UpdateHint(previousMistakes, evt.After);
        }

        public void Reject(EquipmentRejection rejection)
        {
            if (rejection == null || rejection.EquipmentId != EquipmentId || Completed) return;
            int previousMistakes = Mistakes;
            var hint = Hygiene == HandHygiene.Before && !HandsClean
                ? StepHint(rejection.State)
                : RejectionHint(rejection);
            if (!CountsAsMistake(rejection))
            {
                Feedback = RejectionFeedback(rejection);
                return;
            }
            RecordMistake(RejectionFeedback(rejection), hint);
            UpdateHint(previousMistakes, rejection.State);
        }

        // The learner clicked the device but did not activate a control for this step.
        public void MissedControl(EquipmentState state)
        {
            if (Completed || AtReading || StepHint(state) is not PracticeHint hint) return;
            int previousMistakes = Mistakes;
            RecordMistake(hint.Text, hint);
            UpdateHint(previousMistakes, state);
        }

        protected virtual PracticeHint StepHint(EquipmentState state) =>
            standardSteps != null && CurrentStep < standardSteps.Count
                ? PracticeTasks.HintForStep(standardCatalogue, standardSteps[CurrentStep], state)
                : null;

        protected virtual PracticeHint RejectionHint(EquipmentRejection rejection) => new PracticeHint(rejection.Reason);
        // Lets a custom task reuse the standard task's advice for refused actions.
        internal PracticeHint HintFor(EquipmentRejection rejection) => RejectionHint(rejection);

        protected void RecordMistake(string feedback, string hint = null, EquipmentAction? control = null,
            PracticeHintSubject subject = PracticeHintSubject.None) =>
            RecordMistake(feedback, new PracticeHint(hint ?? feedback, control, subject));

        protected void RecordMistake(string feedback, PracticeHint hint)
        {
            Mistakes++;
            Feedback = feedback;
            mistakeHint = hint ?? new PracticeHint(feedback);
            OnMistakeRecorded();
        }

        void UpdateHint(int previousMistakes, EquipmentState state)
        {
            if (Completed || Mistakes == previousMistakes)
            {
                ClearHint();
                return;
            }
            // Some rules only report what went wrong. Use the current step to say where to act.
            if (!mistakeHint.Control.HasValue && mistakeHint.Subject == PracticeHintSubject.None)
                mistakeHint = (AtReading ? null : StepHint(state)) ?? mistakeHint;
            if (!RaisesPikoHints) return;
            // A single action may add more than one scoring mistake, but it is one attempt.
            if (++consecutiveMistakes < MistakesBeforeHint) { PikoHintLikely?.Invoke(mistakeHint); return; }
            consecutiveMistakes = 0;
            hintShown = true;
            PikoHintChanged?.Invoke(mistakeHint);
        }

        void ClearHint()
        {
            consecutiveMistakes = 0;
            if (!hintShown) return;
            hintShown = false;
            PikoHintChanged?.Invoke(null);
        }

        // The learner used the hand-rub stand. Returns whether it counted for the task.
        public bool CleanHands(EquipmentState state)
        {
            if (Completed || !UsesHandRub) return false;
            if (Hygiene == HandHygiene.None)
            {
                // The task places its own hand-hygiene steps.
                if (!CleanHandsStep(state)) return false;
                hygieneRules.HandsClean = true;
                Evaluate(state);
                ClearHint();
                return true;
            }
            hygieneRules.HandsClean = true;
            Feedback = "Hands cleaned: rub all surfaces until dry (20–30 s).";
            Evaluate(state);
            ClearHint();
            return true;
        }

        protected void Evaluate(EquipmentState state)
        {
            if (Completed || state == null) return;
            int task = Math.Max(0, Math.Min(taskSteps, Progress(state)));
            CurrentStep = Hygiene == HandHygiene.Before ? (HandsClean ? 1 + task : 0) : task;
            if (CurrentStep < steps.Length) return;
            Completed = true;
            Feedback = CompletionMessage;
        }

        protected virtual void ResetProgress() { }
        // Whether mistakes make Piko speak; a guide with its own hint line turns this off.
        protected virtual bool RaisesPikoHints => true;
        // Whether a refused action counts as a mistake; if not, only its feedback text is shown.
        protected virtual bool CountsAsMistake(EquipmentRejection rejection) => true;
        protected virtual string RejectionFeedback(EquipmentRejection rejection) => rejection.Reason;
        // Called by RecordMistake right after Mistakes goes up.
        protected virtual void OnMistakeRecorded() { }
        // For tasks with their own hand-hygiene steps: whether using the stand now completes one.
        protected virtual bool CleanHandsStep(EquipmentState state) => false;
        protected virtual void OnEvent(EquipmentEvent evt, double seconds) { }
        // The number of leading device-task steps the current state and history satisfy.
        protected abstract int Progress(EquipmentState state);
    }

    public sealed class PumpPracticeGuide : EquipmentPracticeGuide
    {
        public const int TargetRate = 100;
        internal PumpPracticeGuide(string id) : base(id,
            "Switch on the pump with the red power key.",
            "Open the pump door (click the door).",
            "Drag the infusion set from its tray into the pump.",
            "Close the door.",
            "Set the rate to " + TargetRate + " mL/h with the ▲ ▼ keys.",
            "Press the green start key.") { }

        public override string Title => "Start the infusion pump safely";
        public override string Goal => "Prepare the pump in the correct order and start the practice infusion at " + TargetRate + " mL/h.";
        protected override string CompletionMessage => Mistakes == 0
            ? "Pump started safely in the correct order with no mistakes."
            : "Pump started. Mistakes: " + Mistakes + ".";

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.Action == EquipmentAction.ToggleRun && evt.After.Running && evt.After.RateMlPerHour != TargetRate)
            {
                RecordMistake($"The pump is running at {evt.After.RateMlPerHour} mL/h. Pause it, set {TargetRate} mL/h and start again.",
                    $"Press the blue pause key, then use the arrow keys to reach this task's target of {TargetRate} mL/h.", EquipmentAction.ToggleRun);
            }
        }

        protected override PracticeHint RejectionHint(EquipmentRejection rejection)
        {
            var state = rejection.State;
            if (rejection.Action == EquipmentAction.ToggleRun)
            {
                if (!state.Powered)
                    return new PracticeHint("Press the red power key to turn on the pump.", EquipmentAction.TogglePower);
                if (!state.SetLoaded)
                    return new PracticeHint("The set is still in its tray. Open the pump door and drag the set inside before you press Start.",
                        state.DoorOpen ? EquipmentAction.ToggleSet : EquipmentAction.ToggleDoor);
                if (state.DoorOpen)
                    return new PracticeHint(rejection.Reason, EquipmentAction.ToggleDoor);
                return new PracticeHint("Use the up arrow to set the practice rate before you press Start.", EquipmentAction.IncreaseRate);
            }
            if (rejection.Action == EquipmentAction.ToggleSet && !state.DoorOpen)
                return new PracticeHint("Click the pump door to swing it open, then try moving the set again.", EquipmentAction.ToggleDoor);
            if (state.Running)
                return new PracticeHint(rejection.Reason, EquipmentAction.ToggleRun);
            if (!state.Powered)
                return new PracticeHint(rejection.Reason, EquipmentAction.TogglePower);
            return base.RejectionHint(rejection);
        }

        protected override int Progress(EquipmentState s)
        {
            if (!s.Powered) return 0;
            if (!s.DoorOpen && !s.SetLoaded) return 1;
            if (!s.SetLoaded) return 2;
            if (s.DoorOpen) return 3;
            if (s.RateMlPerHour != TargetRate) return 4;
            if (!s.Running) return 5;
            return 6;
        }
    }

    // The bed task: by default, preparing the bed for a bedside procedure and leaving it safe afterwards.
    // An instructor may rearrange the steps and change their settings (BedTask); the guide follows that
    // order. Steps are ticked off in order as soon as the bed reaches the state they ask for.
    // Adjusting the bed with the brake released is refused by the session and counted; so is opening the
    // curtain, or releasing the brake, while a completed step still needs it closed or locked.
    public sealed class BedPracticeGuide : EquipmentPracticeGuide
    {
        public const int TargetBackrest = 30;
        readonly PracticeTaskStep[] task;
        int done;

        internal BedPracticeGuide(string id, IReadOnlyList<PracticeTaskStep> steps = null) : this(id, BedTask.Copy(steps)) { }

        BedPracticeGuide(string id, List<PracticeTaskStep> steps) : base(id, HandHygiene.None, steps.Select(BedTask.Instruction).ToArray())
        {
            task = steps.ToArray();
            Custom = !BedTask.IsDefault(task);
        }

        // The steps this guide follows, as saved in the project (or the standard task).
        public IReadOnlyList<PracticeTaskStep> Task => task;
        public bool Custom { get; }
        public override bool UsesHandRub => task.Any(step => step.action == BedTask.CleanHands);
        public override bool StartsWithHandRub => task.Length > 0 && task[0].action == BedTask.CleanHands;
        public override string Title => "Prepare the bed for a procedure";
        public override string Goal => Custom
            ? "Follow the steps your instructor arranged for this bed, in order."
            : "Make the bed safe and private, set a working height for the procedure, then leave it low.";
        protected override string CompletionMessage => Mistakes == 0
            ? "Bed task completed with no mistakes."
            : "Bed task completed. Mistakes: " + Mistakes + ".";

        PracticeTaskStep Current => done < task.Length ? task[done] : null;
        protected override PracticeTaskStep StepAt(int index) => index >= 0 && index < task.Length ? task[index] : null;

        protected override void ResetProgress() => done = 0;

        protected override bool CleanHandsStep(EquipmentState state)
        {
            if (Current?.action != BedTask.CleanHands)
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
            var s = evt.After;
            if (evt.Action == EquipmentAction.Reset)
            {
                // Hand hygiene done at the start still counts; the bed itself starts over.
                int keep = 0;
                while (keep < done && task[keep].action == BedTask.CleanHands) keep++;
                done = keep;
                return;
            }
            var expected = StepHint(evt.Before);
            if (expected == null || evt.Action == expected.Control) return;

            // Closing the curtain or locking the brake again fixes an earlier mistake.
            if (evt.Action == EquipmentAction.ToggleCurtain && Holding(BedTask.CloseCurtain, BedTask.OpenCurtain))
            {
                if (!s.CurtainClosed)
                    RecordMistake("Keep the curtain closed until the task asks you to open it.",
                        "Close the privacy curtain again. Leave it closed until the step that asks you to open it.", EquipmentAction.ToggleCurtain);
                return;
            }
            if (evt.Action == EquipmentAction.ToggleBrake && Holding(BedTask.LockBrake, BedTask.ReleaseBrake))
            {
                if (!s.BrakeLocked)
                    RecordMistake("Keep the brake locked while you work with the bed.",
                        "Lock the brake again with the red pedal at a wheel. Keep it locked until the task says otherwise.", EquipmentAction.ToggleBrake);
                return;
            }
            RecordMistake(expected.Text, expected);
        }

        protected override PracticeHint StepHint(EquipmentState state)
        {
            var step = Current;
            if (step == null) return null;
            var action = step.action switch
            {
                BedTask.CleanHands => EquipmentAction.DispenseHandRub,
                BedTask.LockBrake or BedTask.ReleaseBrake => EquipmentAction.ToggleBrake,
                BedTask.CloseCurtain or BedTask.OpenCurtain => EquipmentAction.ToggleCurtain,
                BedTask.LowerRail or BedTask.RaiseRail => EquipmentAction.ToggleRail,
                BedTask.BedHeight => state.BedHeight < step.value ? EquipmentAction.RaiseBed : EquipmentAction.LowerBed,
                BedTask.Backrest => state.BackrestDegrees < step.value ? EquipmentAction.RaiseBackrest : EquipmentAction.LowerBackrest,
                _ => (EquipmentAction?)null
            };
            string text = action switch
            {
                EquipmentAction.RaiseBed => "Use the small bed-height ▲ key on the handset. " + BedTask.Instruction(step),
                EquipmentAction.LowerBed => "Use the small bed-height ▼ key on the handset. " + BedTask.Instruction(step),
                EquipmentAction.RaiseBackrest => "Use the upper backrest arrow on the handset. " + BedTask.Instruction(step),
                EquipmentAction.LowerBackrest => "Use the lower backrest arrow on the handset. " + BedTask.Instruction(step),
                _ => BedTask.Instruction(step)
            };
            return new PracticeHint(text, action);
        }

        // Whether a completed step still requires its state (a closed curtain, a locked brake): the latest
        // completed step about it set that state, and the current step does not ask to undo it.
        bool Holding(string set, string undo)
        {
            if (Current?.action == undo) return false;
            for (int i = done - 1; i >= 0; i--)
            {
                if (task[i].action == set) return true;
                if (task[i].action == undo) return false;
            }
            return false;
        }

        protected override PracticeHint RejectionHint(EquipmentRejection rejection)
        {
            if (!rejection.State.BrakeLocked &&
                (rejection.Action == EquipmentAction.RaiseBed || rejection.Action == EquipmentAction.LowerBed ||
                 rejection.Action == EquipmentAction.RaiseBackrest || rejection.Action == EquipmentAction.LowerBackrest))
                return new PracticeHint("Secure the bed before moving it. Look for a red brake pedal beside one of the wheels.", EquipmentAction.ToggleBrake);
            return base.RejectionHint(rejection);
        }

        protected override int Progress(EquipmentState s)
        {
            while (Current != null && Current.action != BedTask.CleanHands && BedTask.Satisfied(Current, s)) done++;
            return done;
        }
    }

    public sealed class MonitorPracticeGuide : EquipmentPracticeGuide
    {
        static readonly PracticeChoice[] Options =
        {
            new PracticeChoice(MonitorAlarms.HeartRate, MonitorAlarms.Title(MonitorAlarms.HeartRate)),
            new PracticeChoice(MonitorAlarms.SpO2, MonitorAlarms.Title(MonitorAlarms.SpO2)),
            new PracticeChoice(MonitorAlarms.Respiration, MonitorAlarms.Title(MonitorAlarms.Respiration))
        };
        string alarm;
        bool identified, silenced;

        internal MonitorPracticeGuide(string id) : base(id, HandHygiene.Before,
            "Check that the monitor is switched on.",
            "Press the bell key under the screen.",
            "Find the flashing value. Which value triggered the alarm?",
            "Silence the alarm: press the red key under the screen or touch the screen.",
            "Reset the monitor to return to normal values: press the circle-arrow key under the screen.") { }

        public override string Title => "Recognise and silence a monitor alarm";
        public override string Goal => "Start the alarm demo, identify the abnormal value and silence the alarm.";
        public override IReadOnlyList<PracticeChoice> Choices => !Completed && TaskStep == 2 ? Options : base.Choices;
        protected override string CorrectChoice => alarm;
        protected override string CompletionMessage => Mistakes == 0
            ? "Alarm recognised and silenced with no mistakes."
            : $"Alarm handled. Mistakes: {Mistakes}.";

        protected override bool AnswerChoice(string parameter, EquipmentState state)
        {
            if (Completed || TaskStep != 2 || alarm == null) return false;
            if (parameter != alarm)
            {
                RecordMistake("Not quite. Look for the value that flashes red on the screen.",
                    "Look for the number marked in red. Read the label on the same row before choosing again.", subject: PracticeHintSubject.Display);
                return false;
            }
            identified = true;
            Feedback = "Correct: " + MonitorAlarms.Description(alarm) + ".";
            Evaluate(state);
            return true;
        }

        protected override void ResetProgress() { alarm = null; identified = silenced = false; }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.After.Alarm != null) alarm = evt.After.Alarm;
            if (evt.Action == EquipmentAction.SilenceAlarm) silenced = true;
            if (alarm != null && evt.After.Alarm == null && !silenced)
            {
                // The alarm disappeared before the learner silenced it: begin again.
                alarm = null; identified = false;
                RecordMistake("The alarm was cleared before it was silenced. Start the alarm demo again.",
                    "Press the bell key under the screen to bring back the alarm.", EquipmentAction.StartAlarmDemo);
            }
        }

        protected override int Progress(EquipmentState s)
        {
            if (alarm == null) return s.Powered ? 1 : 0;
            if (!identified) return 2;
            if (!silenced) return 3;
            if (s.Alarm != null) return 4;
            return 5;
        }
    }

    public sealed class CallPracticeGuide : EquipmentPracticeGuide
    {
        double? calledAt;

        internal CallPracticeGuide(string id) : base(id,
            "Wait for the patient to call.",
            "The call light is on. Answer the call at the unit.") { }

        public override string Title => "Answer a patient call";
        public override string Goal => "Respond to the call light as quickly as you can.";
        public double? ResponseSeconds { get; private set; }
        protected override string CompletionMessage
        {
            get
            {
                double time = ResponseSeconds ?? 0;
                string rating = time <= 5 ? "Excellent response." : time <= 10 ? "Good response." : "Try to respond faster next time.";
                return "Call answered in " + time.ToString("0.0", CultureInfo.InvariantCulture) + " s. " + rating;
            }
        }

        protected override void ResetProgress() { calledAt = null; ResponseSeconds = null; }

        protected override PracticeHint RejectionHint(EquipmentRejection rejection) =>
            rejection.Action == EquipmentAction.Acknowledge
                ? new PracticeHint("Wait for the call light to flash, then press the unit.", EquipmentAction.Call)
                : new PracticeHint("The patient is already calling. Look for the flashing light and acknowledge the call.", EquipmentAction.Acknowledge);

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.Action == EquipmentAction.Call) calledAt = seconds;
            else if (evt.Action == EquipmentAction.Acknowledge && calledAt.HasValue) ResponseSeconds = Math.Max(0, seconds - calledAt.Value);
            else if (evt.Action == EquipmentAction.Reset) calledAt = null;
        }

        protected override int Progress(EquipmentState s)
        {
            if (ResponseSeconds.HasValue) return 2;
            return calledAt.HasValue && s.CallActive ? 1 : 0;
        }
    }

    // Starting oxygen through a wall flowmeter: plug in, connect the cannula, set the flow, read it.
    // Opening the flow before the cannula is connected, or checking at another flow, counts as a mistake.
    public sealed class OxygenPracticeGuide : EquipmentPracticeGuide
    {
        public const int TargetFlow = 2;
        bool checkedFlow;

        internal OxygenPracticeGuide(string id) : base(id,
            "Plug the flowmeter into the oxygen wall outlet (click the flowmeter).",
            "Connect the nasal cannula tubing to the flowmeter outlet (click the cannula).",
            "Turn the knob to set the flow to " + TargetFlow + " L/min (click + or − beside the knob).",
            "Check the flow: click the flow tube and read the centre of the ball.") { }

        public override string Title => "Start oxygen at " + TargetFlow + " L/min";
        public override string Goal => "Connect the flowmeter and nasal cannula, set " + TargetFlow + " L/min and check the reading. Practice only: no gas is delivered.";
        protected override string CompletionMessage => Mistakes == 0
            ? "Oxygen set up at " + TargetFlow + " L/min with no mistakes."
            : "Oxygen set up at " + TargetFlow + " L/min. Mistakes: " + Mistakes + ".";

        protected override void ResetProgress() { checkedFlow = false; }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            var s = evt.After;
            switch (evt.Action)
            {
                case EquipmentAction.Reset: ResetProgress(); break;
                case EquipmentAction.IncreaseFlow:
                case EquipmentAction.DecreaseFlow:
                    checkedFlow = false;
                    if (evt.Action == EquipmentAction.IncreaseFlow && !s.CannulaConnected)
                    {
                        RecordMistake("Connect the nasal cannula before opening the flow.",
                            "Look for the coiled nasal cannula on the hook. Connect it to the flowmeter before turning the flow on.", EquipmentAction.ToggleCannula);
                    }
                    break;
                case EquipmentAction.CheckFlow:
                    if (s.FlowLitresPerMinute != TargetFlow)
                    {
                        RecordMistake("The ball shows " + s.FlowLitresPerMinute + " L/min. Set " + TargetFlow + " L/min and check again.",
                            $"Use the + or − keys to reach {TargetFlow} L/min, then read the centre of the ball in the clear tube.",
                            s.FlowLitresPerMinute < TargetFlow ? EquipmentAction.IncreaseFlow : EquipmentAction.DecreaseFlow);
                    }
                    else checkedFlow = s.CannulaConnected;
                    break;
                case EquipmentAction.ToggleCannula:
                case EquipmentAction.ToggleFlowmeter:
                    checkedFlow = false; break;
            }
        }

        protected override PracticeHint RejectionHint(EquipmentRejection rejection)
        {
            var state = rejection.State;
            if (!state.FlowmeterConnected) return new PracticeHint(rejection.Reason, EquipmentAction.ToggleFlowmeter);
            if (rejection.Action == EquipmentAction.ToggleFlowmeter)
                return new PracticeHint(rejection.Reason, state.FlowLitresPerMinute > 0 ? EquipmentAction.DecreaseFlow : EquipmentAction.ToggleCannula);
            return base.RejectionHint(rejection);
        }

        protected override int Progress(EquipmentState s)
        {
            if (!s.FlowmeterConnected) return 0;
            if (!s.CannulaConnected) return 1;
            if (s.FlowLitresPerMinute != TargetFlow) return 2;
            if (!checkedFlow) return 3;
            return 4;
        }
    }

    // The hand-rub dispenser itself: take a dose, then three short questions on when hand hygiene is needed.
    public sealed class HygienePracticeGuide : EquipmentPracticeGuide
    {
        // The standard task asks the first three of the five moments.
        static readonly HandHygieneMoments.Quiz[] Questions = HandHygieneMoments.All.Take(3).ToArray();
        int answered;

        internal HygienePracticeGuide(string id) : base(id,
            "Press the dispenser to take a palmful of hand rub, then rub all surfaces of your hands until dry.",
            "Moment check 1: answer the question below.",
            "Moment check 2: answer the question below.",
            "Moment check 3: answer the question below.") { }

        public override string Title => "Hand hygiene with hand rub";
        public override string Goal => "Take a dose of hand rub and recognise moments that call for hand hygiene.";
        public override string Question => !Completed && CurrentStep >= 1 && answered < Questions.Length ? Questions[answered].Prompt : null;
        public override IReadOnlyList<PracticeChoice> Choices
        {
            get
            {
                if (Question == null) return base.Choices;
                // The correct answer moves between questions.
                return HandHygieneMoments.Choices(answered, answered);

            }
        }
        protected override string CorrectChoice => "correct";
        protected override string CompletionMessage => Teaching ? "Hand rub used and the moments for hand hygiene read." : Mistakes == 0
            ? "Hand rub used and all moments recognised with no mistakes."
            : "Hand hygiene practice finished. Mistakes: " + Mistakes + ".";

        protected override bool AnswerChoice(string choice, EquipmentState state)
        {
            if (Question == null) return false;
            if (choice != "correct")
            {
                RecordMistake("Not quite. Think of the five moments: before and after patient contact, before a clean procedure, after body-fluid exposure and after touching the surroundings.",
                    Questions[answered].Hint);
                return false;
            }
            Feedback = Questions[answered].Explanation;
            answered++;
            Evaluate(state);
            return true;
        }

        protected override void ResetProgress() { answered = 0; }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.Action == EquipmentAction.Reset) ResetProgress();
        }

        protected override int Progress(EquipmentState s) => s.HandRubDoses == 0 ? 0 : 1 + answered;
    }

    // Sorting used items into sharps, medical and general waste.
    public sealed class WastePracticeGuide : EquipmentPracticeGuide
    {
        internal WastePracticeGuide(string id) : base(id,
            "Sort every used item on the tray: drag it onto the yellow sharps container, the red medical waste bin or the black general waste bin.") { }

        internal override int MistakesBeforeHint => 1;
        public override string Title => "Sort clinical waste";
        public override string Goal => "Put each used item in the correct container. Colours are illustrative; always follow local policy.";
        protected override string CompletionMessage => Mistakes == 0
            ? "All waste sorted correctly, with no mistakes."
            : "All waste sorted. Mistakes: " + Mistakes + ".";

        protected override PracticeHint RejectionHint(EquipmentRejection rejection)
        {
            var item = WasteItems.Current(rejection.State);
            if (item == null) return base.RejectionHint(rejection);
            string title = item.Title.ToLowerInvariant();
            var (bin, explanation) = item.Bin switch
            {
                WasteBin.Sharps => ("yellow sharps container", "Its tip or edge can cut or puncture someone."),
                WasteBin.Medical => ("red medical waste bin", "Items contaminated with blood go in this bin for this exercise."),
                WasteBin.General => ("black general waste bin", "It is uncontaminated and has no sharp parts in this exercise."),
                _ => (WasteItems.Title(item.Bin).ToLowerInvariant(), rejection.Reason)
            };
            return new PracticeHint($"Put the {title} in the {bin}. {explanation}",
                WasteItems.ActionFor(item.Bin), PracticeHintSubject.WasteItem);
        }

        protected override int Progress(EquipmentState s) => s.WasteTotal > 0 && s.WasteSorted >= s.WasteTotal ? 1 : 0;
    }

    // Measuring blood pressure with an automatic wall unit and reading the result.
    public sealed class BloodPressurePracticeGuide : EquipmentPracticeGuide
    {
        static readonly PracticeChoice[] Options =
        {
            new PracticeChoice(BloodPressureReadings.Low, BloodPressureReadings.Title(BloodPressureReadings.Low)),
            new PracticeChoice(BloodPressureReadings.Normal, BloodPressureReadings.Title(BloodPressureReadings.Normal)),
            new PracticeChoice(BloodPressureReadings.High, BloodPressureReadings.Title(BloodPressureReadings.High))
        };
        string category;
        bool answered;

        internal BloodPressurePracticeGuide(string id) : base(id, HandHygiene.Before,
            "Wrap the cuff around the training arm (click the cuff).",
            "Press the green start button on the unit and wait for the reading.",
            "Read the result. Which range is it in?",
            "Remove the cuff from the arm.") { }

        public override string Title => "Measure blood pressure";
        public override string Goal => "Apply the cuff, take an automatic reading and recognise its range. Illustrative values only.";
        public override string Question => !Completed && TaskStep == 2 ? "Which range is the reading in?" : null;
        public override IReadOnlyList<PracticeChoice> Choices => Question != null ? Options : base.Choices;
        protected override string CorrectChoice => category;
        protected override string CompletionMessage => Mistakes == 0
            ? "Blood pressure measured and read correctly with no mistakes."
            : "Blood pressure measured. Mistakes: " + Mistakes + ".";

        protected override bool AnswerChoice(string choice, EquipmentState state)
        {
            if (Question == null || category == null) return false;
            if (choice != category)
            {
                RecordMistake("Not quite. Compare both numbers: high is 140/90 or above, low is below 90/60.",
                    "Read the SYS and DIA numbers together, then compare them with the ranges listed in this task.", subject: PracticeHintSubject.Display);
                return false;
            }
            answered = true;
            Feedback = "Correct: " + state.Systolic + "/" + state.Diastolic + " mmHg is " + BloodPressureReadings.Title(category).ToLowerInvariant() + ".";
            Evaluate(state);
            return true;
        }

        protected override PracticeHint RejectionHint(EquipmentRejection rejection) =>
            rejection.Action == EquipmentAction.StartMeasurement
                ? new PracticeHint("Find the cuff in the basket. Click it to wrap it around the training arm, then press the green START key.", EquipmentAction.ToggleCuff)
                : base.RejectionHint(rejection);

        protected override void ResetProgress() { category = null; answered = false; }

        protected override void OnEvent(EquipmentEvent evt, double seconds)
        {
            if (evt.Action == EquipmentAction.Reset) ResetProgress();
            else if (evt.Action == EquipmentAction.StartMeasurement)
            {
                category = BloodPressureReadings.Category(evt.After.Systolic, evt.After.Diastolic);
                answered = false;
            }
        }

        protected override int Progress(EquipmentState s)
        {
            if (category == null) return s.CuffApplied ? 1 : 0;
            if (!answered) return 2;
            return s.CuffApplied ? 3 : 4;
        }
    }
}
