using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    [Serializable] public sealed class EquipmentDefinition
    {
        public string id, title, kind, nodeName, screenNode, motionNode, auxiliaryNode;
    }
    // New actions are appended so existing values keep their meaning.
    public enum EquipmentAction
    {
        TogglePower, ToggleRun, ToggleDoor, RaiseBackrest, LowerBackrest, ToggleRail, Call, Acknowledge, Reset,
        ToggleSet, IncreaseRate, DecreaseRate, StartAlarmDemo, SilenceAlarm
    }
    // Illustrative practice values only. They are not clinical thresholds or dosing.
    public static class MonitorAlarms
    {
        public const string SpO2 = "spo2", HeartRate = "heart-rate", Respiration = "respiration";
        public static readonly string[] All = { SpO2, HeartRate, Respiration };
        public const int NormalHeartRate = 72, NormalSpO2 = 98, NormalRespiration = 16;
        public static string Title(string parameter) => parameter == SpO2 ? "SpO2" : parameter == HeartRate ? "Heart rate" : parameter == Respiration ? "Respiration" : "";
        public static string Description(string parameter) => parameter == SpO2 ? "SpO2 low" : parameter == HeartRate ? "Heart rate high" : parameter == Respiration ? "Respiration high" : "";
    }
    public sealed class EquipmentState
    {
        public bool Powered { get; internal set; }
        public bool Running { get; internal set; }
        public bool DoorOpen { get; internal set; }
        public bool RailLowered { get; internal set; }
        public bool CallActive { get; internal set; }
        public int BackrestDegrees { get; internal set; }
        // Infusion pump practice
        public bool SetLoaded { get; internal set; }
        public int RateMlPerHour { get; internal set; }
        // Patient monitor practice
        public int HeartRate { get; internal set; }
        public int SpO2 { get; internal set; }
        public int RespirationRate { get; internal set; }
        public string Alarm { get; internal set; }
        public bool AlarmSilenced { get; internal set; }
        public EquipmentState Snapshot() => (EquipmentState)MemberwiseClone();
    }
    public sealed class EquipmentEvent
    {
        public string EquipmentId { get; }
        public EquipmentAction Action { get; }
        public EquipmentState Before { get; }
        public EquipmentState After { get; }
        public long Sequence { get; }
        internal EquipmentEvent(string id, EquipmentAction action, EquipmentState before, EquipmentState after, long sequence)
        { EquipmentId = id; Action = action; Before = before; After = after; Sequence = sequence; }
    }
    // A supported control that the current device state does not allow, such as
    // starting the pump with its door open. Lessons can count these as mistakes.
    public sealed class EquipmentRejection
    {
        public string EquipmentId { get; }
        public EquipmentAction Action { get; }
        public string Reason { get; }
        internal EquipmentRejection(string id, EquipmentAction action, string reason) { EquipmentId = id; Action = action; Reason = reason; }
    }
    // No GameObjects, input devices or UI dependencies. Future lessons subscribe to
    // Performed and evaluate stable equipment IDs/actions rather than button labels.
    public sealed class EquipmentSession
    {
        public const int RateStep = 25, MaximumRate = 500;
        readonly Dictionary<string, EquipmentDefinition> definitions;
        readonly Dictionary<string, EquipmentState> states;
        readonly Dictionary<string, int> alarmDemos = new Dictionary<string, int>(StringComparer.Ordinal);
        long sequence;
        public event Action<EquipmentEvent> Performed;
        public event Action<EquipmentRejection> Rejected;
        public EquipmentSession(IEnumerable<EquipmentDefinition> equipment)
        {
            definitions = equipment.ToDictionary(d => d.id, StringComparer.Ordinal);
            states = definitions.ToDictionary(p => p.Key, p => Initial(p.Value), StringComparer.Ordinal);
        }
        static EquipmentState Initial(EquipmentDefinition d)
        {
            var state = new EquipmentState { Powered = d.kind == "monitor", BackrestDegrees = d.kind == "bed" ? 15 : 0 };
            if (d.kind == "monitor") SetNormalVitals(state);
            return state;
        }
        static void SetNormalVitals(EquipmentState state)
        {
            state.HeartRate = MonitorAlarms.NormalHeartRate; state.SpO2 = MonitorAlarms.NormalSpO2;
            state.RespirationRate = MonitorAlarms.NormalRespiration; state.Alarm = null; state.AlarmSilenced = false;
        }
        public EquipmentState Read(string id) => states.TryGetValue(id, out var state) ? state.Snapshot() : null;
        public void StartBedTraining(string id)
        {
            if (!definitions.TryGetValue(id, out var bed) || bed.kind != "bed")
                throw new ArgumentException("Training requires a patient bed.", nameof(id));
            // Set the starting pose without recording it as a learner action.
            states[id].BackrestDegrees = 0;
        }
        public static bool Supports(string kind, EquipmentAction action)
        {
            switch (action)
            {
                case EquipmentAction.TogglePower: return kind == "monitor" || kind == "pump";
                case EquipmentAction.ToggleRun:
                case EquipmentAction.ToggleDoor:
                case EquipmentAction.ToggleSet:
                case EquipmentAction.IncreaseRate:
                case EquipmentAction.DecreaseRate: return kind == "pump";
                case EquipmentAction.RaiseBackrest:
                case EquipmentAction.LowerBackrest:
                case EquipmentAction.ToggleRail: return kind == "bed";
                case EquipmentAction.Call:
                case EquipmentAction.Acknowledge: return kind == "call";
                case EquipmentAction.StartAlarmDemo:
                case EquipmentAction.SilenceAlarm: return kind == "monitor";
                case EquipmentAction.Reset: return true;
                default: return false;
            }
        }
        public bool Execute(string id, EquipmentAction action, out string feedback)
        {
            feedback = "This control is not available.";
            if (!definitions.TryGetValue(id, out var definition) || !Supports(definition.kind, action)) return false;
            var before = states[id].Snapshot();
            if (action == EquipmentAction.Reset) states[id] = Initial(definition);
            else
            {
                var refusal = Apply(id, definition, states[id], action);
                if (refusal != null)
                {
                    feedback = refusal;
                    Rejected?.Invoke(new EquipmentRejection(id, action, refusal));
                    return false;
                }
            }
            feedback = definition.title + " updated.";
            Performed?.Invoke(new EquipmentEvent(id, action, before, states[id].Snapshot(), ++sequence));
            return true;
        }
        // Returns null when the action was applied, otherwise the reason it was refused.
        string Apply(string id, EquipmentDefinition definition, EquipmentState state, EquipmentAction action)
        {
            switch (action)
            {
                case EquipmentAction.TogglePower:
                    state.Powered = !state.Powered; if (!state.Powered) state.Running = false; return null;
                case EquipmentAction.ToggleRun:
                    if (state.Running) { state.Running = false; return null; }
                    if (!state.Powered) return "Switch on the pump first.";
                    if (state.DoorOpen) return "Close the pump door before starting the demo.";
                    if (!state.SetLoaded) return "Load the infusion set before starting the demo.";
                    if (state.RateMlPerHour == 0) return "Set an infusion rate before starting the demo.";
                    state.Running = true; return null;
                case EquipmentAction.ToggleDoor:
                    if (state.Running) return "Pause the demo before opening the door.";
                    state.DoorOpen = !state.DoorOpen; return null;
                case EquipmentAction.ToggleSet:
                    if (!state.DoorOpen) return "Open the pump door to load or remove the infusion set.";
                    state.SetLoaded = !state.SetLoaded; return null;
                case EquipmentAction.IncreaseRate:
                case EquipmentAction.DecreaseRate:
                    if (!state.Powered) return "Switch on the pump first.";
                    if (state.Running) return "Pause the demo before changing the rate.";
                    int rate = Math.Max(0, Math.Min(MaximumRate, state.RateMlPerHour + (action == EquipmentAction.IncreaseRate ? RateStep : -RateStep)));
                    if (rate == state.RateMlPerHour) return "The rate has reached its practice limit.";
                    state.RateMlPerHour = rate; return null;
                case EquipmentAction.RaiseBackrest:
                case EquipmentAction.LowerBackrest:
                    int angle = Math.Max(0, Math.Min(60, state.BackrestDegrees + (action == EquipmentAction.RaiseBackrest ? 15 : -15)));
                    if (angle == state.BackrestDegrees) return "The backrest has reached its practice limit.";
                    state.BackrestDegrees = angle; return null;
                case EquipmentAction.ToggleRail:
                    state.RailLowered = !state.RailLowered; return null;
                case EquipmentAction.Call:
                case EquipmentAction.Acknowledge:
                    bool active = action == EquipmentAction.Call;
                    if (state.CallActive == active) return active ? "The call is already active." : "There is no active call.";
                    state.CallActive = active; return null;
                case EquipmentAction.StartAlarmDemo:
                    if (!state.Powered) return "Switch on the monitor first.";
                    if (state.Alarm != null) return "An alarm demo is already running. Reset the monitor to start another.";
                    // Rotate through the parameters so repeated practice is not always the same answer.
                    alarmDemos.TryGetValue(id, out int count); alarmDemos[id] = count + 1;
                    SetNormalVitals(state);
                    state.Alarm = MonitorAlarms.All[count % MonitorAlarms.All.Length];
                    if (state.Alarm == MonitorAlarms.SpO2) state.SpO2 = 88;
                    else if (state.Alarm == MonitorAlarms.HeartRate) state.HeartRate = 132;
                    else state.RespirationRate = 28;
                    return null;
                case EquipmentAction.SilenceAlarm:
                    if (!state.Powered) return "Switch on the monitor first.";
                    if (state.Alarm == null) return "There is no active alarm.";
                    if (state.AlarmSilenced) return "The alarm is already silenced.";
                    state.AlarmSilenced = true; return null;
                default: return "This control is not available.";
            }
        }
    }
}
