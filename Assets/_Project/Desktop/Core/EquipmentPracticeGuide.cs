using System;
using System.Collections.Generic;
using System.Globalization;

namespace WorkplaceStudio.Core
{
    public sealed class PracticeChoice
    {
        public string Id { get; }
        public string Label { get; }
        internal PracticeChoice(string id, string label) { Id = id; Label = label; }
    }

    // Step-by-step task for the single-device training room. It observes equipment
    // events, so the same guide works for buttons, physical clicks or a later XR adapter.
    public abstract class EquipmentPracticeGuide
    {
        static readonly PracticeChoice[] NoChoices = new PracticeChoice[0];
        readonly string[] steps;
        protected EquipmentPracticeGuide(string equipmentId, params string[] steps) { EquipmentId = equipmentId; this.steps = steps; }

        public static EquipmentPracticeGuide For(EquipmentDefinition device)
        {
            switch (device?.kind)
            {
                case "pump": return new PumpPracticeGuide(device.id);
                case "monitor": return new MonitorPracticeGuide(device.id);
                case "call": return new CallPracticeGuide(device.id);
                default: return null;
            }
        }

        public string EquipmentId { get; }
        public abstract string Title { get; }
        public abstract string Goal { get; }
        public IReadOnlyList<string> Steps => steps;
        public int CurrentStep { get; private set; }
        public bool Completed { get; private set; }
        public int Mistakes { get; protected set; }
        public string Feedback { get; protected set; }
        public virtual IReadOnlyList<PracticeChoice> Choices => NoChoices;
        protected abstract string CompletionMessage { get; }

        public void Start(EquipmentState state) { Restart(); Evaluate(state); }

        public void Restart()
        {
            CurrentStep = 0; Completed = false; Mistakes = 0; Feedback = null;
            ResetProgress();
        }

        public void Observe(EquipmentEvent evt, double seconds)
        {
            if (evt == null || evt.EquipmentId != EquipmentId || Completed) return;
            Feedback = null;
            OnEvent(evt, seconds);
            Evaluate(evt.After);
        }

        public void Reject(EquipmentRejection rejection)
        {
            if (rejection == null || rejection.EquipmentId != EquipmentId || Completed) return;
            Mistakes++;
            Feedback = rejection.Reason;
        }

        protected void Evaluate(EquipmentState state)
        {
            if (Completed || state == null) return;
            CurrentStep = Math.Max(0, Math.Min(steps.Length, Progress(state)));
            if (CurrentStep < steps.Length) return;
            Completed = true;
            Feedback = CompletionMessage;
        }

        protected virtual void ResetProgress() { }
        protected virtual void OnEvent(EquipmentEvent evt, double seconds) { }
        // The number of leading steps the current state and history satisfy.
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
                Mistakes++;
                Feedback = $"The pump is running at {evt.After.RateMlPerHour} mL/h. Pause it, set {TargetRate} mL/h and start again.";
            }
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

        internal MonitorPracticeGuide(string id) : base(id,
            "Check that the monitor is switched on.",
            "Select Start alarm demo.",
            "Find the flashing value. Which value triggered the alarm?",
            "Silence the alarm: touch the screen or select Silence alarm.",
            "Reset the monitor to return to normal values.") { }

        public override string Title => "Recognise and silence a monitor alarm";
        public override string Goal => "Start the alarm demo, identify the abnormal value and silence the alarm.";
        public override IReadOnlyList<PracticeChoice> Choices => !Completed && CurrentStep == 2 ? Options : base.Choices;
        protected override string CompletionMessage => Mistakes == 0
            ? "Alarm recognised and silenced with no mistakes."
            : $"Alarm handled. Mistakes: {Mistakes}.";

        public bool Answer(string parameter, EquipmentState state)
        {
            if (Completed || CurrentStep != 2 || alarm == null) return false;
            if (parameter != alarm)
            {
                Mistakes++;
                Feedback = "Not quite. Look for the value that flashes red on the screen.";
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
                Mistakes++;
                Feedback = "The alarm was cleared before it was silenced. Start the alarm demo again.";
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
            "Select Start practice call and wait for the patient to call.",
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
}
