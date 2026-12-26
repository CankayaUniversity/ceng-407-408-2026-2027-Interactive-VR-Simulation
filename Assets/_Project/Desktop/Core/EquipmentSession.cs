using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    [Serializable] public sealed class EquipmentDefinition
    {
        public string id, title, kind, nodeName, screenNode, motionNode, auxiliaryNode;
        // An instructor's own arrangement of the practice room's drill (EquipmentPracticeGuide). Missing: the standard task.
        public List<PracticeTaskStep> task;
        // A device added from the device library (its kind), its GLB when it came from a scene, and where it stands. Missing: part of the room model.
        public string library, librarySha256;
        public DevicePlacement placement;
    }
    // New actions are appended so existing values keep their meaning.
    public enum EquipmentAction
    {
        TogglePower, ToggleRun, ToggleDoor, RaiseBackrest, LowerBackrest, ToggleRail, Call, Acknowledge, Reset,
        ToggleSet, IncreaseRate, DecreaseRate, StartAlarmDemo, SilenceAlarm,
        ToggleBrake, RaiseBed, LowerBed, ToggleCurtain,
        ToggleFlowmeter, ToggleCannula, IncreaseFlow, DecreaseFlow, CheckFlow,
        DispenseHandRub,
        DisposeGeneral, DisposeMedical, DisposeSharps,
        ToggleCuff, StartMeasurement,
        SetParkingBrake, MasterOn, FuelBoth, MixtureRich, CarbHeatCold, StartEngine, FlapsTakeoff, TrimTakeoff,
        CheckControls, FullThrottle, ReleaseParkingBrake, PullYoke,
        VoltageUp, VoltageDown, VoltageFineUp, VoltageFineDown, CurrentUp, CurrentDown, CurrentFineUp, CurrentFineDown, ToggleLoad,
        ToggleProbe, AutoSet, VoltsDivUp, VoltsDivDown, SecDivUp, SecDivDown, TriggerUp, TriggerDown
    }
    public enum WasteBin { General, Medical, Sharps }
    public sealed class WasteItem
    {
        public string Id { get; }
        public string Title { get; }
        public WasteBin Bin { get; }
        internal WasteItem(string id, string title, WasteBin bin) { Id = id; Title = title; Bin = bin; }
    }
    // Illustrative sorting for practice: sharps container, medical (infectious) waste and general
    // waste. Colours follow common practice (yellow sharps, red medical, black general); local
    // policy always takes precedence.
    public static class WasteItems
    {
        public const int MinimumRoundSize = 6, MaximumRoundSize = 7;
        public static readonly IReadOnlyList<WasteItem> All = Array.AsReadOnly(new[]
        {
            new WasteItem("needle", "Used needle and syringe", WasteBin.Sharps),
            new WasteItem("ampoule", "Broken glass ampoule", WasteBin.Sharps),
            new WasteItem("scalpel", "Used disposable scalpel", WasteBin.Sharps),
            new WasteItem("lancet", "Used blood sampling lancet", WasteBin.Sharps),
            new WasteItem("slide", "Broken glass slide", WasteBin.Sharps),
            new WasteItem("butterfly", "Used butterfly needle", WasteBin.Sharps),
            new WasteItem("vial", "Empty broken glass vial", WasteBin.Sharps),
            new WasteItem("suture", "Used curved suture needle", WasteBin.Sharps),

            new WasteItem("gauze", "Blood-stained gauze", WasteBin.Medical),
            new WasteItem("gloves", "Blood-stained examination gloves", WasteBin.Medical),
            new WasteItem("bandage", "Blood-stained bandage roll", WasteBin.Medical),
            new WasteItem("swab", "Blood-stained cotton swab", WasteBin.Medical),
            new WasteItem("mask", "Blood-stained surgical mask", WasteBin.Medical),
            new WasteItem("apron", "Blood-stained disposable apron", WasteBin.Medical),
            new WasteItem("pad", "Blood-stained absorbent pad", WasteBin.Medical),
            new WasteItem("tourniquet", "Blood-stained disposable tourniquet", WasteBin.Medical),

            new WasteItem("towel", "Paper towel from hand washing", WasteBin.General),
            new WasteItem("packaging", "Empty food wrapper", WasteBin.General),
            new WasteItem("cup", "Empty paper drink cup", WasteBin.General),
            new WasteItem("bottle", "Empty water bottle", WasteBin.General),
            new WasteItem("box", "Clean cardboard box", WasteBin.General),
            new WasteItem("paper", "Discarded office paper", WasteBin.General),
            new WasteItem("can", "Empty intact drink can", WasteBin.General),
            new WasteItem("bag", "Clean paper lunch bag", WasteBin.General)
        });
        static readonly WasteItem[][] ByBin = All.GroupBy(item => item.Bin).Select(items => items.ToArray()).ToArray();

        internal static IReadOnlyList<WasteItem> Draw(Random random, IReadOnlyList<PracticeTaskStep> task,
            IReadOnlyList<WasteItem> previous)
        {
            var sizes = task?.Where(step => step?.action == PracticeTasks.SortItems).Select(step => step.value).ToArray();
            int count = sizes == null || sizes.Length == 0 ? 0 : Math.Max(0, Math.Min(MaximumRoundSize, sizes.Max()));
            if (sizes == null || sizes.Length == 0 || sizes.Contains(0))
                count = Math.Max(count, random.Next(MinimumRoundSize, MaximumRoundSize + 1));

            var selection = new List<WasteItem>(count);
            // Give each category equal representation in groups of three, then draw any extra item freely.
            foreach (var group in ByBin)
            {
                var available = group.ToList();
                for (int i = 0; i < count / ByBin.Length; i++)
                {
                    int index = random.Next(available.Count);
                    selection.Add(available[index]);
                    available.RemoveAt(index);
                }
            }
            while (selection.Count < count)
            {
                var remaining = All.Where(item => !selection.Contains(item)).ToArray();
                selection.Add(remaining[random.Next(remaining.Length)]);
            }
            if (previous != null && previous.Count == count && previous.All(selection.Contains))
            {
                int slot = random.Next(selection.Count);
                var alternatives = All.Where(item => item.Bin == selection[slot].Bin && !selection.Contains(item)).ToArray();
                selection[slot] = alternatives[random.Next(alternatives.Length)];
            }
            for (int i = selection.Count - 1; i > 0; i--)
            {
                int swap = random.Next(i + 1);
                (selection[i], selection[swap]) = (selection[swap], selection[i]);
            }
            if (previous?.Count > 0 && selection.Count > 1 && selection[0] == previous[0])
            {
                int swap = random.Next(1, selection.Count);
                (selection[0], selection[swap]) = (selection[swap], selection[0]);
            }
            return selection.AsReadOnly();
        }

        public static string Title(WasteBin bin) => bin == WasteBin.Sharps ? "Sharps container" : bin == WasteBin.Medical ? "Medical waste" : "General waste";
        public static WasteItem Current(EquipmentState state) => At(state, state?.WasteSorted ?? -1);
        public static WasteItem At(EquipmentState state, int index) =>
            state != null && index >= 0 && index < state.WasteTotal ? state.WasteSelection[index] : null;
        public static WasteBin? BinFor(EquipmentAction action) =>
            action == EquipmentAction.DisposeGeneral ? WasteBin.General : action == EquipmentAction.DisposeMedical ? WasteBin.Medical
            : action == EquipmentAction.DisposeSharps ? WasteBin.Sharps : (WasteBin?)null;
        public static EquipmentAction ActionFor(WasteBin bin) =>
            bin == WasteBin.General ? EquipmentAction.DisposeGeneral : bin == WasteBin.Medical ? EquipmentAction.DisposeMedical : EquipmentAction.DisposeSharps;
    }
    // Illustrative practice readings (mmHg) and categories, not clinical decision limits.
    public static class BloodPressureReadings
    {
        public const string Normal = "normal", High = "high", Low = "low";
        static readonly (int systolic, int diastolic, int pulse)[] Cases = { (118, 76, 72), (152, 96, 84), (86, 54, 98) };
        internal static (int systolic, int diastolic, int pulse) For(int measurement) => Cases[measurement % Cases.Length];
        public static string Category(int systolic, int diastolic) =>
            systolic >= 140 || diastolic >= 90 ? High : systolic < 90 || diastolic < 60 ? Low : Normal;
        public static string Title(string category) => category == High ? "High (140/90 or above)" : category == Low ? "Low (below 90/60)" : "Normal range";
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
        // Bed: wheel brake, height above the lowest position (0 … MaximumBedHeight) and privacy curtain
        public bool BrakeLocked { get; internal set; }
        public int BedHeight { get; internal set; }
        public bool CurtainClosed { get; internal set; }
        // Oxygen flowmeter at the wall outlet
        public bool FlowmeterConnected { get; internal set; }
        public bool CannulaConnected { get; internal set; }
        public int FlowLitresPerMinute { get; internal set; }
        // Hand-rub dispenser
        public int HandRubDoses { get; internal set; }
        // Waste sorting: the chosen items are read-only and shared safely across snapshots.
        internal IReadOnlyList<WasteItem> WasteSelection { get; set; }
        public int WasteTotal => WasteSelection?.Count ?? 0;
        public int WasteSorted { get; internal set; }
        public int WasteRound { get; internal set; }
        // Blood pressure unit
        public bool CuffApplied { get; internal set; }
        public int Measurements { get; internal set; }
        public int Systolic { get; internal set; }
        public int Diastolic { get; internal set; }
        public int PulseRate { get; internal set; }
        // Cockpit: completed checklist steps (0 … 12) and the airspeed the flight reports
        public int CockpitStep { get; internal set; }
        public int AirspeedKnots { get; internal set; }
        // Bench power supply: the set voltage and current limit, and whether the 47 ohm practice circuit is connected
        public int SetMillivolts { get; internal set; }
        public int LimitMilliamps { get; internal set; }
        public bool LoadConnected { get; internal set; }
        // Oscilloscope: positions in BenchDevices.VoltsPerDivision and SecondsPerDivision
        public bool ProbeConnected { get; internal set; }
        public int VoltsDivision { get; internal set; }
        public int TimeDivision { get; internal set; }
        public int TriggerMillivolts { get; internal set; }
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
        public EquipmentState State { get; }
        internal EquipmentRejection(string id, EquipmentAction action, string reason, EquipmentState state)
        { EquipmentId = id; Action = action; Reason = reason; State = state; }
    }
    // No GameObjects, input devices or UI dependencies. Future lessons subscribe to
    // Performed and evaluate stable equipment IDs/actions rather than button labels.
    public sealed class EquipmentSession
    {
        public const int RateStep = 25, MaximumRate = 500, MaximumBedHeight = 3, MaximumFlow = 15, MaximumBackrest = 90;
        public static readonly string[] Kinds = { "monitor", "pump", "bed", "call", "oxygen", "hygiene", "waste", "bp", BenchDevices.Supply, BenchDevices.Scope };
        readonly Dictionary<string, EquipmentDefinition> definitions;
        readonly Dictionary<string, EquipmentState> states;
        readonly Dictionary<string, int> alarmDemos = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Random wasteRandom = new Random(Guid.NewGuid().GetHashCode());
        readonly bool practice;
        long sequence;
        public event Action<EquipmentEvent> Performed;
        public event Action<EquipmentRejection> Rejected;
        // A practice session (the single-device training room) starts a bed unprepared: brake
        // released, curtain open, lowest position. Room beds start parked with the brake locked.
        public EquipmentSession(IEnumerable<EquipmentDefinition> equipment, bool practice = false)
        {
            this.practice = practice;
            definitions = equipment.ToDictionary(d => d.id, StringComparer.Ordinal);
            states = definitions.ToDictionary(p => p.Key, p => Initial(p.Value), StringComparer.Ordinal);
        }
        // A device added to the room while it is open (from the device library), or taken out of it.
        public void Add(EquipmentDefinition d)
        {
            if (d == null || definitions.ContainsKey(d.id)) throw new ArgumentException("The equipment ID is already in use.");
            definitions.Add(d.id, d);
            states.Add(d.id, Initial(d));
        }
        public void Remove(string id)
        {
            definitions.Remove(id); states.Remove(id); alarmDemos.Remove(id);
        }
        EquipmentState Initial(EquipmentDefinition d, EquipmentState previous = null)
        {
            // Room equipment is parked ready for use: the flowmeter sits in its outlet. Practice starts from scratch.
            var state = new EquipmentState { Powered = d.kind == "monitor" || d.kind == "bp", BackrestDegrees = d.kind == "bed" && !practice ? 15 : 0,
                BrakeLocked = d.kind == "bed" && !practice, FlowmeterConnected = d.kind == "oxygen" && !practice };
            if (d.kind == "monitor") SetNormalVitals(state);
            BenchDevices.Initial(d.kind, state);
            if (d.kind == "waste")
            {
                state.WasteRound = (previous?.WasteRound ?? -1) + 1;
                state.WasteSelection = WasteItems.Draw(wasteRandom, d.task, previous?.WasteSelection);
            }
            return state;
        }
        static void SetNormalVitals(EquipmentState state)
        {
            state.HeartRate = MonitorAlarms.NormalHeartRate; state.SpO2 = MonitorAlarms.NormalSpO2;
            state.RespirationRate = MonitorAlarms.NormalRespiration; state.Alarm = null; state.AlarmSilenced = false;
        }
        // The flight reports its speed here; it is not a student action, so no event is raised.
        public void SetAirspeed(string id, int knots)
        {
            if (!definitions.TryGetValue(id, out var d) || d.kind != CockpitChecklist.Kind)
                throw new ArgumentException("The equipment is not a cockpit.");
            states[id].AirspeedKnots = Math.Max(0, Math.Min(200, knots));
        }
        public EquipmentState Read(string id) =>states.TryGetValue(id, out var state) ? state.Snapshot() : null;
        public string KindOf(string id) => id != null && definitions.TryGetValue(id, out var definition) ? definition.kind : null;
        public void StartBedTraining(string id)
        {
            if (!definitions.TryGetValue(id, out var bed) || bed.kind != "bed")
                throw new ArgumentException("Training requires a patient bed.", nameof(id));
            // Set the starting pose without recording it as a learner action.
            states[id].BackrestDegrees = 0;
        }
        public static bool Supports(string kind, EquipmentAction action)
        {
            if (BenchDevices.Is(kind)) return BenchDevices.Supports(kind, action);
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
                case EquipmentAction.ToggleRail:
                case EquipmentAction.ToggleBrake:
                case EquipmentAction.RaiseBed:
                case EquipmentAction.LowerBed:
                case EquipmentAction.ToggleCurtain: return kind == "bed";
                case EquipmentAction.Call:
                case EquipmentAction.Acknowledge: return kind == "call";
                case EquipmentAction.StartAlarmDemo:
                case EquipmentAction.SilenceAlarm: return kind == "monitor";
                case EquipmentAction.ToggleFlowmeter:
                case EquipmentAction.ToggleCannula:
                case EquipmentAction.IncreaseFlow:
                case EquipmentAction.DecreaseFlow:
                case EquipmentAction.CheckFlow: return kind == "oxygen";
                case EquipmentAction.DispenseHandRub: return kind == "hygiene";
                case EquipmentAction.DisposeGeneral:
                case EquipmentAction.DisposeMedical:
                case EquipmentAction.DisposeSharps: return kind == "waste";
                case EquipmentAction.ToggleCuff:
                case EquipmentAction.StartMeasurement: return kind == "bp";
                case EquipmentAction.SetParkingBrake:
                case EquipmentAction.MasterOn:
                case EquipmentAction.FuelBoth:
                case EquipmentAction.MixtureRich:
                case EquipmentAction.CarbHeatCold:
                case EquipmentAction.StartEngine:
                case EquipmentAction.FlapsTakeoff:
                case EquipmentAction.TrimTakeoff:
                case EquipmentAction.CheckControls:
                case EquipmentAction.FullThrottle:
                case EquipmentAction.ReleaseParkingBrake:
                case EquipmentAction.PullYoke: return kind == CockpitChecklist.Kind;
                case EquipmentAction.Reset: return true;
                default: return false;
            }
        }
        public bool Execute(string id, EquipmentAction action, out string feedback)
        {
            feedback = "This control is not available.";
            if (!definitions.TryGetValue(id, out var definition) || !Supports(definition.kind, action)) return false;
            var before = states[id].Snapshot();
            if (action == EquipmentAction.Reset)
            {
                states[id] = Initial(definition, before);
            }
            else
            {
                var refusal = Apply(id, definition, states[id], action);
                if (refusal != null)
                {
                    feedback = refusal;
                    Rejected?.Invoke(new EquipmentRejection(id, action, refusal, before));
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
            if (BenchDevices.Is(definition.kind)) return BenchDevices.Apply(state, action);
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
                    if (!state.BrakeLocked) return "Lock the bed brake before adjusting the bed.";
                    int angle = Math.Max(0, Math.Min(MaximumBackrest, state.BackrestDegrees + (action == EquipmentAction.RaiseBackrest ? 15 : -15)));
                    if (angle == state.BackrestDegrees) return "The backrest has reached its practice limit.";
                    state.BackrestDegrees = angle; return null;
                case EquipmentAction.ToggleRail:
                    state.RailLowered = !state.RailLowered; return null;
                case EquipmentAction.ToggleBrake:
                    state.BrakeLocked = !state.BrakeLocked; return null;
                case EquipmentAction.RaiseBed:
                case EquipmentAction.LowerBed:
                    if (!state.BrakeLocked) return "Lock the bed brake before adjusting the bed.";
                    int height = Math.Max(0, Math.Min(MaximumBedHeight, state.BedHeight + (action == EquipmentAction.RaiseBed ? 1 : -1)));
                    if (height == state.BedHeight) return action == EquipmentAction.RaiseBed ? "The bed is at its highest position." : "The bed is at its lowest position.";
                    state.BedHeight = height; return null;
                case EquipmentAction.ToggleCurtain:
                    state.CurtainClosed = !state.CurtainClosed; return null;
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
                case EquipmentAction.ToggleFlowmeter:
                    if (state.FlowmeterConnected && state.FlowLitresPerMinute > 0) return "Turn the flow off before removing the flowmeter.";
                    if (state.FlowmeterConnected && state.CannulaConnected) return "Disconnect the nasal cannula before removing the flowmeter.";
                    state.FlowmeterConnected = !state.FlowmeterConnected; return null;
                case EquipmentAction.ToggleCannula:
                    if (!state.FlowmeterConnected) return "Plug the flowmeter into the oxygen outlet first.";
                    state.CannulaConnected = !state.CannulaConnected; return null;
                case EquipmentAction.IncreaseFlow:
                case EquipmentAction.DecreaseFlow:
                    if (!state.FlowmeterConnected) return "Plug the flowmeter into the oxygen outlet first.";
                    int flow = Math.Max(0, Math.Min(MaximumFlow, state.FlowLitresPerMinute + (action == EquipmentAction.IncreaseFlow ? 1 : -1)));
                    if (flow == state.FlowLitresPerMinute) return action == EquipmentAction.IncreaseFlow ? "The flowmeter is fully open." : "The flow is already off.";
                    state.FlowLitresPerMinute = flow; return null;
                case EquipmentAction.CheckFlow:
                    if (!state.FlowmeterConnected) return "Plug the flowmeter into the oxygen outlet first.";
                    return null;
                case EquipmentAction.DispenseHandRub:
                    state.HandRubDoses++; return null;
                case EquipmentAction.DisposeGeneral:
                case EquipmentAction.DisposeMedical:
                case EquipmentAction.DisposeSharps:
                    var item = WasteItems.Current(state);
                    if (item == null) return "Every item has been sorted.";
                    var bin = WasteItems.BinFor(action).Value;
                    if (item.Bin != bin) return "The " + item.Title.ToLowerInvariant() + " does not belong in the " + WasteItems.Title(bin).ToLowerInvariant() + ".";
                    state.WasteSorted++; return null;
                case EquipmentAction.ToggleCuff:
                    state.CuffApplied = !state.CuffApplied; return null;
                case EquipmentAction.StartMeasurement:
                    if (!state.CuffApplied) return "Wrap the cuff around the upper arm first.";
                    var reading = BloodPressureReadings.For(state.Measurements);
                    state.Measurements++;
                    state.Systolic = reading.systolic; state.Diastolic = reading.diastolic; state.PulseRate = reading.pulse;
                    return null;
                case EquipmentAction.SetParkingBrake:
                case EquipmentAction.MasterOn:
                case EquipmentAction.FuelBoth:
                case EquipmentAction.MixtureRich:
                case EquipmentAction.CarbHeatCold:
                case EquipmentAction.StartEngine:
                case EquipmentAction.FlapsTakeoff:
                case EquipmentAction.TrimTakeoff:
                case EquipmentAction.CheckControls:
                case EquipmentAction.FullThrottle:
                case EquipmentAction.ReleaseParkingBrake:
                case EquipmentAction.PullYoke:
                    var step = CockpitChecklist.IndexOf(action);
                    if (step < state.CockpitStep) return CockpitChecklist.AlreadyDone;
                    if (step > state.CockpitStep) return CockpitChecklist.WrongControl;
                    if (action == EquipmentAction.PullYoke && state.AirspeedKnots < CockpitChecklist.RotateKnots) return CockpitChecklist.TooEarly;
                    state.CockpitStep++; return null;
                default: return "This control is not available.";
            }
        }
    }
}
