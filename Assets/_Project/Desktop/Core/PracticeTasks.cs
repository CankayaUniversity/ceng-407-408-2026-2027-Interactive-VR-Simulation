using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // A kind of step an instructor can put in a practice task, for example "Set the rate" with its
    // choice of rates. The hooks describe how a custom task checks it; standard tasks keep their own guides.
    public sealed class PracticeStepType
    {
        public string Id { get; }
        // Short name for the editor's step list, for example "Set the backrest".
        public string Title { get; }
        // Settings the instructor can choose for this step; empty when the step has none.
        public IReadOnlyList<int> Values { get; }
        public int DefaultValue { get; }
        // What the setting is called in the editor, for example "Angle".
        public string ValueName { get; }
        public bool HasValue => Values.Count > 0;
        public bool IsHandHygiene => Id == PracticeTasks.CleanHands;
        readonly Func<int, string> instruction, label;

        internal PracticeStepType(string id, string title, Func<int, string> instruction, int[] values = null, int defaultValue = 0,
            string valueName = null, Func<int, string> label = null)
        {
            Id = id; Title = title; this.instruction = instruction; Values = values ?? new int[0];
            DefaultValue = defaultValue; ValueName = valueName ?? "Setting"; this.label = label;
        }
        internal PracticeStepType(string id, string title, string instruction) : this(id, title, _ => instruction) { }

        public string Instruction(int value) => instruction(value);
        public string ValueLabel(int value) => label?.Invoke(value) ?? value.ToString(CultureInfo.InvariantCulture);

        // Completed once the device is in this state while the step is current.
        internal Func<EquipmentState, int, PracticeStepContext, bool> State;
        // Completed by an event while the step is current (it may also be scored as a mistake).
        internal Func<EquipmentEvent, int, PracticeStepContext, StepOutcome> Event;
        // Completed by answering a question; null while the question cannot be asked yet.
        internal Func<EquipmentState, int, int, PracticeQuestion> Question;
        // For the editor's notes: applies the step to a simulated device and returns why it cannot happen there, if so.
        internal Func<EquipmentState, int, PracticeStepContext, string> Simulate;
        // The equipment reset is part of this step rather than a restart of the task.
        internal bool AcceptsReset;
        // A check of something that may well be true already (the monitor is on); not worth a note in the editor.
        internal bool Confirms;
    }

    internal struct StepOutcome
    {
        public bool Done;
        public string Mistake, Hint;
        public EquipmentAction? Control;
        public static StepOutcome Complete => new StepOutcome { Done = true };
        public static StepOutcome None => default;
    }

    internal sealed class PracticeQuestion
    {
        public string Prompt, Correct, Explanation, Wrong, Hint;
        public IReadOnlyList<PracticeChoice> Choices;
        public PracticeHintSubject Subject;
    }

    // What a step or a device rule can ask about the running task.
    internal abstract class PracticeStepContext
    {
        public double Seconds;
        public double? CalledAt;
        // The setting of the latest completed step of this type, if there is one.
        public abstract int? Latest(string type);
        // The position of the latest completed step of this type, or -1.
        public abstract int LatestIndex(string type);
        // Whether the task contains a step of this type anywhere.
        public abstract bool Has(string type);
        public abstract void Mistake(string feedback, string hint, EquipmentAction? control = null, PracticeHintSubject subject = PracticeHintSubject.None);
        // Makes the latest completed step of this type current again.
        public abstract void RollBackTo(string type);
        public abstract void Responded(double seconds);
    }

    // The step types of one device kind, its standard task and checks for the editor.
    public sealed class PracticeTaskCatalogue
    {
        public string Kind { get; }
        public IReadOnlyList<PracticeStepType> Types { get; }
        // Tasks of this device normally include hand hygiene, so the editor notes when it is missing.
        public bool ExpectsHandHygiene { get; }
        readonly Func<List<PracticeTaskStep>> standard;
        readonly Func<IReadOnlyList<PracticeTaskStep>, List<(int Step, string Text)>> warnings;
        internal Action<EquipmentEvent, PracticeStepContext> Rules;

        internal PracticeTaskCatalogue(string kind, PracticeStepType[] types, Func<List<PracticeTaskStep>> standard,
            Func<IReadOnlyList<PracticeTaskStep>, List<(int, string)>> warnings = null)
        {
            Kind = kind; Types = types; this.standard = standard; this.warnings = warnings;
            ExpectsHandHygiene = standard().Any(step => step.action == PracticeTasks.CleanHands);
        }

        public PracticeStepType Type(string id) => Types.FirstOrDefault(type => type.Id == id);
        public List<PracticeTaskStep> Default() => standard();
        public List<PracticeTaskStep> Copy(IEnumerable<PracticeTaskStep> steps) => steps?.Select(step => step?.Copy()).ToList() ?? Default();

        public bool IsDefault(IReadOnlyList<PracticeTaskStep> steps)
        {
            var normal = Default();
            return steps == null || (steps.Count == normal.Count &&
                steps.Zip(normal, (a, b) => a?.action == b.action && a.value == b.value).All(same => same));
        }

        // Whether the device is in the state a step of this type asks for; false for steps an event or a question completes.
        public bool Satisfied(string action, int value, EquipmentState state)
        {
            if (state == null) return false;
            if (Kind == BedTask.Catalogue.Kind) return BedTask.Satisfied(new PracticeTaskStep(action, value), state);
            var type = Type(action);
            return type?.State != null && type.State(state, value, new SimulationContext(Array.Empty<PracticeTaskStep>()));
        }

        public string Instruction(PracticeTaskStep step) => Type(step?.action)?.Instruction(step.value) ?? "Unknown step.";
        public string ValueLabel(string action, int value) => Type(action)?.ValueLabel(value) ?? "";

        public void Validate(IReadOnlyList<PracticeTaskStep> steps)
        {
            if (steps == null) return;
            if (steps.Count == 0 || steps.Count > PracticeTasks.MaximumSteps)
                throw new InvalidDataException("A practice task needs between 1 and " + PracticeTasks.MaximumSteps + " steps.");
            foreach (var step in steps)
            {
                var type = step == null ? null : Type(step.action);
                if (type == null) throw new InvalidDataException("The practice task contains a step this device does not have.");
                if (type.HasValue ? !type.Values.Contains(step.value) : step.value != 0)
                    throw new InvalidDataException("The setting of \"" + type.Title + "\" is not available.");
            }
        }

        // Advice for the editor: steps that are already done when reached, or that the device cannot do at that
        // point. Each entry is the step index (0-based, -1 for the whole task) and the message. Saving is not blocked.
        public List<(int Step, string Text)> Warnings(IReadOnlyList<PracticeTaskStep> steps)
        {
            if (warnings != null) return warnings(steps);
            var result = new List<(int, string)>();
            if (steps == null) return result;
            var probe = new EquipmentDefinition { id = "probe", title = "Probe", kind = Kind, nodeName = "probe" };
            if (Kind == "waste") probe.task = Copy(steps);
            var state = new EquipmentSession(new[] { probe }, practice: true).Read(probe.id);
            var simulation = new SimulationContext(steps);
            bool cleaned = false;
            for (int i = 0; i < steps.Count; i++)
            {
                simulation.Done = i;
                var step = steps[i];
                var type = step == null ? null : Type(step.action);
                if (type == null) continue;
                if (type.IsHandHygiene)
                {
                    if (i > 0 && steps[i - 1].action == PracticeTasks.CleanHands) result.Add((i, "Hands were just cleaned in the previous step."));
                    cleaned = true;
                    continue;
                }
                if (type.State != null && !type.Confirms && type.State(state, step.value, simulation))
                    result.Add((i, i == 0 || steps.Take(i).All(p => p.action == PracticeTasks.CleanHands)
                        ? "The device already starts like this, so this step is ticked off straight away."
                        : "The device is already like this after the steps above, so this step is ticked off straight away."));
                var problem = type.Simulate?.Invoke(state, step.value, simulation);
                if (problem != null) result.Add((i, problem));
            }
            if (ExpectsHandHygiene && !cleaned) result.Add((-1, "This task has no hand-hygiene step."));
            return result;
        }

        sealed class SimulationContext : PracticeStepContext
        {
            readonly IReadOnlyList<PracticeTaskStep> steps;
            public int Done;
            public SimulationContext(IReadOnlyList<PracticeTaskStep> steps) { this.steps = steps; }
            public override int? Latest(string type)
            {
                for (int i = Done - 1; i >= 0; i--) if (steps[i]?.action == type) return steps[i].value;
                return null;
            }
            public override int LatestIndex(string type)
            {
                for (int i = Done - 1; i >= 0; i--) if (steps[i]?.action == type) return i;
                return -1;
            }
            public override bool Has(string type) => steps.Any(step => step?.action == type);
            public override void Mistake(string feedback, string hint, EquipmentAction? control = null, PracticeHintSubject subject = PracticeHintSubject.None) { }
            public override void RollBackTo(string type) { }
            public override void Responded(double seconds) { }
        }
    }

    // The five moments for hand hygiene, as short questions. The standard hand-rub task asks the first three.
    public static class HandHygieneMoments
    {
        internal sealed class Quiz
        {
            public string Topic, Prompt, Correct, Explanation, Hint;
            public string[] Wrong;
        }
        internal static readonly Quiz[] All =
        {
            new Quiz { Topic = "Before patient contact",
                Prompt = "You are about to measure a patient's blood pressure. When do you clean your hands?",
                Correct = "Before touching the patient", Wrong = new[] { "Only after the measurement", "Only if my hands look dirty" },
                Explanation = "Correct: before touching a patient.",
                Hint = "Think about what you can do before your hands first touch the patient or the cuff." },
            new Quiz { Topic = "After body-fluid exposure",
                Prompt = "You have just emptied a urinary drainage bag while wearing gloves. What next?",
                Correct = "Remove the gloves and clean my hands straight away", Wrong = new[] { "Go to the next patient and clean my hands later", "Nothing, because I wore gloves" },
                Explanation = "Correct: after a risk of body-fluid exposure, even when gloves were worn.",
                Hint = "Think about what can happen to your hands when you take the gloves off." },
            new Quiz { Topic = "After touching surroundings",
                Prompt = "You adjusted the infusion pump beside the bed but did not touch the patient. Before you leave:",
                Correct = "Clean my hands: I touched the patient's surroundings", Wrong = new[] { "No hand hygiene is needed", "Wash my hands only at the end of the shift" },
                Explanation = "Correct: after touching a patient's surroundings.",
                Hint = "You touched the pump beside the patient. Think about what your hands might carry when you leave that space." },
            new Quiz { Topic = "Before a clean procedure",
                Prompt = "You cleaned your hands when you greeted the patient. Now you are about to change a sterile dressing. What do you do?",
                Correct = "Clean my hands again right before the procedure", Wrong = new[] { "Nothing, my hands were already cleaned", "Put on gloves without cleaning my hands" },
                Explanation = "Correct: immediately before a clean or aseptic procedure.",
                Hint = "Think about what your hands touched since you last cleaned them, and what you are about to touch." },
            new Quiz { Topic = "After patient contact",
                Prompt = "You helped a patient sit up in bed and are walking away. What next?",
                Correct = "Clean my hands after touching the patient", Wrong = new[] { "Only if I touched body fluids", "Only before the next patient" },
                Explanation = "Correct: after touching a patient.",
                Hint = "Think about what your hands may have picked up from the patient's skin and clothes." }
        };
        public static int Count => All.Length;
        public static string Topic(int index) => All[index].Topic;

        // The correct answer moves between positions so it is not always in the same place.
        internal static IReadOnlyList<PracticeChoice> Choices(int index, int position)
        {
            var quiz = All[index];
            var options = new List<PracticeChoice> { new PracticeChoice("wrong-0", quiz.Wrong[0]), new PracticeChoice("wrong-1", quiz.Wrong[1]) };
            options.Insert(position % (options.Count + 1), new PracticeChoice("correct", quiz.Correct));
            return options;
        }
    }

    // The step catalogues of every device kind. The bed's lives in BedTask.
    public static class PracticeTasks
    {
        public const string CleanHands = "cleanHands";
        public const int MaximumSteps = 12;

        public static PracticeTaskCatalogue For(string kind)
        {
            switch (kind)
            {
                case "bed": return BedTask.Catalogue;
                case "pump": return Pump;
                case "monitor": return Monitor;
                case "call": return Call;
                case "oxygen": return Oxygen;
                case "hygiene": return Hygiene;
                case "waste": return Waste;
                case "bp": return BloodPressure;
                default: return null;
            }
        }

        internal static PracticeHint HintForStep(PracticeTaskCatalogue catalogue, PracticeTaskStep step, EquipmentState state)
        {
            if (step == null || state == null) return null;
            string instruction = catalogue.Instruction(step);
            switch (step.action)
            {
                case CleanHands: return new PracticeHint(instruction, EquipmentAction.DispenseHandRub);
                case TakeDose: return new PracticeHint(instruction, EquipmentAction.DispenseHandRub);
                case PowerOn: case PowerOff: case MonitorOn: case MonitorOff:
                    return new PracticeHint(instruction, EquipmentAction.TogglePower);
                case OpenDoor: case CloseDoor:
                    return new PracticeHint(instruction, EquipmentAction.ToggleDoor);
                case LoadSet: case RemoveSet:
                    return state.DoorOpen
                        ? new PracticeHint(instruction, EquipmentAction.ToggleSet)
                        : new PracticeHint("Open the infusion pump door first.", EquipmentAction.ToggleDoor);
                case SetRate:
                    return state.Running ? new PracticeHint("Press the blue pause key before setting the rate.", EquipmentAction.ToggleRun)
                        : new PracticeHint(instruction, state.RateMlPerHour < step.value ? EquipmentAction.IncreaseRate : EquipmentAction.DecreaseRate);
                case StartInfusion: case PauseInfusion:
                    return new PracticeHint(instruction, EquipmentAction.ToggleRun);
                case StartAlarm:
                    return new PracticeHint(instruction, EquipmentAction.StartAlarmDemo);
                case IdentifyAlarm: case ReadRange:
                    return new PracticeHint(instruction, subject: PracticeHintSubject.Display);
                case SilenceAlarm:
                    return new PracticeHint(instruction, EquipmentAction.SilenceAlarm);
                case ResetMonitor:
                    return new PracticeHint(instruction, EquipmentAction.Reset);
                case WaitForCall:
                    return new PracticeHint(instruction, EquipmentAction.Call);
                case AnswerCall:
                    return new PracticeHint(instruction, EquipmentAction.Acknowledge);
                case PlugIn: case Unplug:
                    return new PracticeHint(instruction, EquipmentAction.ToggleFlowmeter);
                case ConnectCannula: case DisconnectCannula:
                    return new PracticeHint(instruction, EquipmentAction.ToggleCannula);
                case SetFlow:
                    return new PracticeHint(instruction, state.FlowLitresPerMinute < step.value ? EquipmentAction.IncreaseFlow : EquipmentAction.DecreaseFlow);
                case FlowOff:
                    return new PracticeHint(instruction, EquipmentAction.DecreaseFlow);
                case CheckFlow:
                    return new PracticeHint(instruction, EquipmentAction.CheckFlow);
                case SortItems:
                    return WasteItems.Current(state) is WasteItem item
                        ? new PracticeHint("Put the " + item.Title.ToLowerInvariant() + " in the " + WasteItems.Title(item.Bin).ToLowerInvariant() + ".",
                            WasteItems.ActionFor(item.Bin), PracticeHintSubject.WasteItem)
                        : null;
                case ApplyCuff: case RemoveCuff:
                    return new PracticeHint(instruction, EquipmentAction.ToggleCuff);
                case Measure:
                    return new PracticeHint(instruction, EquipmentAction.StartMeasurement);
                default: return null;
            }
        }

        static PracticeStepType HandRub() => new PracticeStepType(CleanHands, "Clean hands (hand-rub stand)", "Clean your hands at the hand-rub stand.");
        static List<PracticeTaskStep> Steps(params (string action, int value)[] steps) =>
            steps.Select(step => new PracticeTaskStep(step.action, step.value)).ToList();

        // ---------------------------------------------------------------- Infusion pump
        public const string PowerOn = "powerOn", PowerOff = "powerOff", OpenDoor = "openDoor", CloseDoor = "closeDoor",
            LoadSet = "loadSet", RemoveSet = "removeSet", SetRate = "setRate", StartInfusion = "start", PauseInfusion = "pause";
        static readonly int[] Rates = { 25, 50, 75, 100, 125, 150, 200, 250, 300, 400, 500 };

        static readonly PracticeTaskCatalogue Pump = new PracticeTaskCatalogue("pump", new[]
        {
            new PracticeStepType(PowerOn, "Switch the pump on", "Switch on the pump with the red power key.")
                { State = (s, v, c) => s.Powered, Simulate = (s, v, c) => { s.Powered = true; return null; } },
            new PracticeStepType(OpenDoor, "Open the door", "Open the pump door (click the door).")
            {
                State = (s, v, c) => s.DoorOpen,
                Simulate = (s, v, c) => { if (s.Running) return "The door cannot open while the infusion runs. Pause it first."; s.DoorOpen = true; return null; }
            },
            new PracticeStepType(LoadSet, "Load the infusion set", "Drag the infusion set from its tray into the pump.")
            {
                State = (s, v, c) => s.SetLoaded,
                Simulate = (s, v, c) => { if (!s.DoorOpen) return "The set can only be loaded with the door open. Add \"Open the door\" before this step."; s.SetLoaded = true; return null; }
            },
            new PracticeStepType(CloseDoor, "Close the door", "Close the door.")
                { State = (s, v, c) => !s.DoorOpen, Simulate = (s, v, c) => { s.DoorOpen = false; return null; } },
            new PracticeStepType(SetRate, "Set the rate", v => "Set the rate to " + v + " mL/h with the ▲ ▼ keys.", Rates, 100, "Rate", v => v + " mL/h")
            {
                State = (s, v, c) => s.RateMlPerHour == v,
                Simulate = (s, v, c) =>
                {
                    if (!s.Powered) return "The rate can only be set with the pump switched on.";
                    if (s.Running) return "Pause the infusion before changing the rate.";
                    s.RateMlPerHour = v; return null;
                }
            },
            new PracticeStepType(StartInfusion, "Start the infusion", "Press the green start key.")
            {
                // Started at the rate the task set, if it set one.
                State = (s, v, c) => s.Running && (!(c.Latest(SetRate) is int rate) || s.RateMlPerHour == rate),
                Simulate = (s, v, c) =>
                {
                    string missing = !s.Powered ? "switched on" : s.DoorOpen ? "a closed door" : !s.SetLoaded ? "a loaded set" : s.RateMlPerHour == 0 ? "a rate" : null;
                    if (missing != null) return "The pump cannot start here: it needs " + missing + " first.";
                    s.Running = true; return null;
                }
            },
            new PracticeStepType(PauseInfusion, "Pause the infusion", "Press the blue pause key.")
                { State = (s, v, c) => !s.Running, Simulate = (s, v, c) => { s.Running = false; return null; } },
            new PracticeStepType(RemoveSet, "Remove the infusion set", "Open the door and drag the infusion set back to its tray.")
            {
                State = (s, v, c) => !s.SetLoaded,
                Simulate = (s, v, c) => { if (!s.DoorOpen) return "The set can only be removed with the door open. Add \"Open the door\" before this step."; s.SetLoaded = false; return null; }
            },
            new PracticeStepType(PowerOff, "Switch the pump off", "Switch off the pump with the red power key.")
                { State = (s, v, c) => !s.Powered, Simulate = (s, v, c) => { s.Powered = false; s.Running = false; return null; } },
        }, () => Steps((PowerOn, 0), (OpenDoor, 0), (LoadSet, 0), (CloseDoor, 0), (SetRate, PumpPracticeGuide.TargetRate), (StartInfusion, 0)))
        {
            Rules = (evt, c) =>
            {
                if (evt.Action == EquipmentAction.ToggleRun && evt.After.Running && c.Latest(SetRate) is int rate && evt.After.RateMlPerHour != rate)
                    c.Mistake($"The pump is running at {evt.After.RateMlPerHour} mL/h. Pause it, set {rate} mL/h and start again.",
                        $"Press the blue pause key, then use the arrow keys to reach this task's target of {rate} mL/h.", EquipmentAction.ToggleRun);
            }
        };

        // ---------------------------------------------------------------- Patient monitor
        public const string MonitorOn = "monitorOn", MonitorOff = "monitorOff", StartAlarm = "startAlarm", IdentifyAlarm = "identifyAlarm",
            SilenceAlarm = "silenceAlarm", ResetMonitor = "resetMonitor";

        // Why there is no alarm at a step: none was started, or a later step cleared it.
        static string NoAlarm(string what, PracticeStepContext c)
        {
            int started = c.LatestIndex(StartAlarm);
            if (started < 0) return "There is no alarm to " + what + " here. Add \"Start the alarm demo\" before this step.";
            int reset = c.LatestIndex(ResetMonitor), off = c.LatestIndex(MonitorOff);
            int cleared = Math.Max(reset, off);
            if (cleared > started)
                return "Step " + (cleared + 1) + " (" + (cleared == reset ? "Reset the monitor" : "Switch the monitor off") + ") clears the alarm before this step. " +
                    "Move this step above it, or start the alarm demo again after it.";
            return "The alarm is no longer on at this step. Start the alarm demo again before it.";
        }

        static readonly PracticeTaskCatalogue Monitor = new PracticeTaskCatalogue("monitor", new[]
        {
            HandRub(),
            new PracticeStepType(MonitorOn, "Check the monitor is on", "Check that the monitor is switched on.")
                { Confirms = true, State = (s, v, c) => s.Powered, Simulate = (s, v, c) => { s.Powered = true; return null; } },
            new PracticeStepType(StartAlarm, "Start the alarm demo", "Press the bell key under the screen, or select Start alarm demo.")
            {
                Event = (e, v, c) => e.Action == EquipmentAction.StartAlarmDemo ? StepOutcome.Complete : StepOutcome.None,
                Simulate = (s, v, c) =>
                {
                    if (!s.Powered) return "The monitor must be switched on first.";
                    if (s.Alarm != null) return "An alarm is already running here. Add \"Reset the monitor\" before starting another.";
                    s.Alarm = MonitorAlarms.SpO2; s.AlarmSilenced = false; return null;
                }
            },
            new PracticeStepType(IdentifyAlarm, "Name the alarm value", "Find the flashing value. Which value triggered the alarm?")
            {
                Question = (s, v, index) => s.Alarm == null ? null : new PracticeQuestion
                {
                    Prompt = "Which value triggered the alarm?",
                    Choices = MonitorAlarms.All.Select(id => new PracticeChoice(id, MonitorAlarms.Title(id))).ToList(),
                    Correct = s.Alarm, Explanation = "Correct: " + MonitorAlarms.Description(s.Alarm) + ".",
                    Wrong = "Not quite. Look for the value that flashes red on the screen.",
                    Hint = "Look for the number marked in red. Read the label on the same row before choosing again.", Subject = PracticeHintSubject.Display
                },
                Simulate = (s, v, c) => s.Alarm == null ? NoAlarm("name", c) : null
            },
            new PracticeStepType(SilenceAlarm, "Silence the alarm", "Silence the alarm: press the red key under the screen, touch the screen or select Silence alarm.")
            {
                State = (s, v, c) => s.Alarm != null && s.AlarmSilenced,
                Simulate = (s, v, c) => { if (s.Alarm == null) return NoAlarm("silence", c); s.AlarmSilenced = true; return null; }
            },
            new PracticeStepType(ResetMonitor, "Reset the monitor", "Reset the monitor to return to normal values: press the circle-arrow key under the screen.")
            {
                AcceptsReset = true,
                Event = (e, v, c) => e.Action == EquipmentAction.Reset ? StepOutcome.Complete : StepOutcome.None,
                Simulate = (s, v, c) => { s.Alarm = null; s.AlarmSilenced = false; s.Powered = true; return null; }
            },
            new PracticeStepType(MonitorOff, "Switch the monitor off", "Switch off the monitor.")
                { State = (s, v, c) => !s.Powered, Simulate = (s, v, c) => { s.Powered = false; return null; } }
        }, () => Steps((CleanHands, 0), (MonitorOn, 0), (StartAlarm, 0), (IdentifyAlarm, 0), (SilenceAlarm, 0), (ResetMonitor, 0)))
        {
            Rules = (evt, c) =>
            {
                // The alarm disappeared before the learner silenced it: begin again from the alarm demo.
                if (evt.Before.Alarm != null && evt.After.Alarm == null && !evt.Before.AlarmSilenced)
                {
                    c.Mistake("The alarm was cleared before it was silenced. Start the alarm demo again.",
                        "Start the alarm demo again, find the flashing value and silence the alarm before you reset the monitor.", EquipmentAction.StartAlarmDemo);
                    c.RollBackTo(StartAlarm);
                }
            }
        };

        // ---------------------------------------------------------------- Nurse call
        public const string WaitForCall = "waitCall", AnswerCall = "answerCall";

        static readonly PracticeTaskCatalogue Call = new PracticeTaskCatalogue("call", new[]
        {
            new PracticeStepType(WaitForCall, "Wait for the patient's call", "Select Start practice call and wait for the patient to call.")
                { State = (s, v, c) => s.CallActive, Simulate = (s, v, c) => { s.CallActive = true; return null; } },
            new PracticeStepType(AnswerCall, "Answer the call", v => "The call light is on. Answer the call at the unit within " + v + " s.",
                new[] { 5, 10, 15, 20, 30 }, 10, "Time limit", v => v + " s")
            {
                Event = (e, limit, c) =>
                {
                    if (e.Action != EquipmentAction.Acknowledge) return StepOutcome.None;
                    double time = Math.Max(0, c.Seconds - (c.CalledAt ?? c.Seconds));
                    c.Responded(time);
                    var outcome = StepOutcome.Complete;
                    if (time > limit)
                    {
                        outcome.Mistake = "Call answered in " + time.ToString("0.0", CultureInfo.InvariantCulture) + " s. Aim to answer within " + limit + " s.";
                        outcome.Hint = "Keep an eye on the call light and answer as soon as it flashes.";
                    }
                    return outcome;
                },
                Simulate = (s, v, c) => { if (!s.CallActive) return "There is no call to answer here. Add \"Wait for the patient's call\" before this step."; s.CallActive = false; return null; }
            },
        }, () => Steps((WaitForCall, 0), (AnswerCall, 10)));

        // ---------------------------------------------------------------- Oxygen flowmeter
        public const string PlugIn = "plugIn", ConnectCannula = "connectCannula", SetFlow = "setFlow", CheckFlow = "checkFlow",
            FlowOff = "flowOff", DisconnectCannula = "disconnectCannula", Unplug = "unplug";

        static readonly PracticeTaskCatalogue Oxygen = new PracticeTaskCatalogue("oxygen", new[]
        {
            new PracticeStepType(PlugIn, "Plug in the flowmeter", "Plug the flowmeter into the oxygen wall outlet (click the flowmeter).")
                { State = (s, v, c) => s.FlowmeterConnected, Simulate = (s, v, c) => { s.FlowmeterConnected = true; return null; } },
            new PracticeStepType(ConnectCannula, "Connect the nasal cannula", "Connect the nasal cannula tubing to the flowmeter outlet (click the cannula).")
            {
                State = (s, v, c) => s.CannulaConnected,
                Simulate = (s, v, c) => { if (!s.FlowmeterConnected) return "The flowmeter must be plugged in first."; s.CannulaConnected = true; return null; }
            },
            new PracticeStepType(SetFlow, "Set the flow", v => "Turn the knob to set the flow to " + v + " L/min (click + or − beside the knob).",
                new[] { 1, 2, 3, 4, 5, 6, 8, 10, 12, 15 }, OxygenPracticeGuide.TargetFlow, "Flow", v => v + " L/min")
            {
                State = (s, v, c) => s.FlowLitresPerMinute == v,
                Simulate = (s, v, c) => { if (!s.FlowmeterConnected) return "The flow can only be set with the flowmeter plugged in."; s.FlowLitresPerMinute = v; return null; }
            },
            new PracticeStepType(CheckFlow, "Read the flow", "Check the flow: click the flow tube and read the centre of the ball.")
            {
                Event = (e, v, c) =>
                {
                    if (e.Action != EquipmentAction.CheckFlow) return StepOutcome.None;
                    int flow = e.After.FlowLitresPerMinute;
                    if (!(c.Latest(SetFlow) is int target) || flow == target) return StepOutcome.Complete;
                    return new StepOutcome
                    {
                        Mistake = "The ball shows " + flow + " L/min. Set " + target + " L/min and check again.",
                        Hint = $"Use the + or − keys to reach {target} L/min, then read the centre of the ball in the clear tube.",
                        Control = flow < target ? EquipmentAction.IncreaseFlow : EquipmentAction.DecreaseFlow
                    };
                },
                Simulate = (s, v, c) => s.FlowmeterConnected ? null : "The flowmeter must be plugged in first."
            },
            new PracticeStepType(FlowOff, "Turn the flow off", "Turn the flow off: click − until the ball rests at 0.")
                { State = (s, v, c) => s.FlowLitresPerMinute == 0, Simulate = (s, v, c) => { s.FlowLitresPerMinute = 0; return null; } },
            new PracticeStepType(DisconnectCannula, "Disconnect the cannula", "Disconnect the nasal cannula (click the cannula).")
                { State = (s, v, c) => !s.CannulaConnected, Simulate = (s, v, c) => { s.CannulaConnected = false; return null; } },
            new PracticeStepType(Unplug, "Remove the flowmeter", "Remove the flowmeter from the outlet (click the flowmeter).")
            {
                State = (s, v, c) => !s.FlowmeterConnected,
                Simulate = (s, v, c) =>
                {
                    if (s.FlowLitresPerMinute > 0) return "The flowmeter can only be removed with the flow off. Add \"Turn the flow off\" before this step.";
                    if (s.CannulaConnected) return "Disconnect the cannula before removing the flowmeter.";
                    s.FlowmeterConnected = false; return null;
                }
            }
        }, () => Steps((PlugIn, 0), (ConnectCannula, 0), (SetFlow, OxygenPracticeGuide.TargetFlow), (CheckFlow, 0)))
        {
            Rules = (evt, c) =>
            {
                if (evt.Action == EquipmentAction.IncreaseFlow && !evt.After.CannulaConnected && c.Has(ConnectCannula))
                    c.Mistake("Connect the nasal cannula before opening the flow.",
                        "Look for the coiled nasal cannula on the hook. Connect it to the flowmeter before turning the flow on.", EquipmentAction.ToggleCannula);
            }
        };

        // ---------------------------------------------------------------- Hand-rub dispenser
        public const string TakeDose = "takeDose", MomentQuestion = "moment";

        static readonly PracticeTaskCatalogue Hygiene = new PracticeTaskCatalogue("hygiene", new[]
        {
            new PracticeStepType(TakeDose, "Take a dose of hand rub",
                "Press the dispenser to take a palmful of hand rub, then rub all surfaces of your hands until dry.")
                { Event = (e, v, c) => e.Action == EquipmentAction.DispenseHandRub ? StepOutcome.Complete : StepOutcome.None },
            new PracticeStepType(MomentQuestion, "Moment question", _ => "Moment check: answer the question below.",
                Enumerable.Range(0, HandHygieneMoments.Count).ToArray(), 0, "Question", HandHygieneMoments.Topic)
            {
                Question = (s, v, index) =>
                {
                    var quiz = HandHygieneMoments.All[v];
                    return new PracticeQuestion
                    {
                        Prompt = quiz.Prompt, Choices = HandHygieneMoments.Choices(v, index), Correct = "correct", Explanation = quiz.Explanation,
                        Wrong = "Not quite. Think of the five moments: before and after patient contact, before a clean procedure, after body-fluid exposure and after touching the surroundings.",
                        Hint = quiz.Hint
                    };
                }
            }
        }, () => Steps((TakeDose, 0), (MomentQuestion, 0), (MomentQuestion, 1), (MomentQuestion, 2)));

        // ---------------------------------------------------------------- Waste containers
        public const string SortItems = "sortItems";

        static readonly PracticeTaskCatalogue Waste = new PracticeTaskCatalogue("waste", new[]
        {
            new PracticeStepType(SortItems, "Sort the used items",
                v => v == 0
                    ? "Sort every item on the tray: drag it onto the yellow sharps container, the red medical waste bin or the black general waste bin."
                    : "Sort " + v + (v == 1 ? " item" : " items") + " from the tray: drag each onto the container it belongs in.",
                Enumerable.Range(0, WasteItems.MaximumRoundSize + 1).ToArray(), 0, "Items",
                v => v == 0 ? "Random 6–7" : v.ToString(CultureInfo.InvariantCulture))
            {
                State = (s, v, c) => s.WasteTotal > 0 && s.WasteSorted >= (v == 0 ? s.WasteTotal : v),
                Simulate = (s, v, c) => { s.WasteSorted = Math.Max(s.WasteSorted, v == 0 ? s.WasteTotal : v); return null; }
            },
        }, () => Steps((SortItems, 0)));

        // ---------------------------------------------------------------- Blood pressure unit
        public const string ApplyCuff = "applyCuff", Measure = "measure", ReadRange = "readRange", RemoveCuff = "removeCuff";

        static readonly PracticeTaskCatalogue BloodPressure = new PracticeTaskCatalogue("bp", new[]
        {
            HandRub(),
            new PracticeStepType(ApplyCuff, "Wrap the cuff", "Wrap the cuff around the training arm (click the cuff).")
                { State = (s, v, c) => s.CuffApplied, Simulate = (s, v, c) => { s.CuffApplied = true; return null; } },
            new PracticeStepType(Measure, "Take a reading", "Press the green start button on the unit and wait for the reading.")
            {
                Event = (e, v, c) => e.Action == EquipmentAction.StartMeasurement ? StepOutcome.Complete : StepOutcome.None,
                Simulate = (s, v, c) => { if (!s.CuffApplied) return "The cuff must be on the arm first. Add \"Wrap the cuff\" before this step."; s.Measurements++; return null; }
            },
            new PracticeStepType(ReadRange, "Name the range", "Read the result. Which range is it in?")
            {
                Question = (s, v, index) =>
                {
                    if (s.Measurements == 0) return null;
                    string category = BloodPressureReadings.Category(s.Systolic, s.Diastolic);
                    return new PracticeQuestion
                    {
                        Prompt = "Which range is the reading in?",
                        Choices = new[] { BloodPressureReadings.Low, BloodPressureReadings.Normal, BloodPressureReadings.High }
                            .Select(id => new PracticeChoice(id, BloodPressureReadings.Title(id))).ToList(),
                        Correct = category,
                        Explanation = "Correct: " + s.Systolic + "/" + s.Diastolic + " mmHg is " + BloodPressureReadings.Title(category).ToLowerInvariant() + ".",
                        Wrong = "Not quite. Compare both numbers: high is 140/90 or above, low is below 90/60.",
                        Hint = "Read the SYS and DIA numbers together, then compare them with the ranges listed in this task.", Subject = PracticeHintSubject.Display
                    };
                },
                Simulate = (s, v, c) => s.Measurements == 0 ? "There is no reading to name here. Add \"Take a reading\" before this step." : null
            },
            new PracticeStepType(RemoveCuff, "Remove the cuff", "Remove the cuff from the arm.")
                { State = (s, v, c) => !s.CuffApplied, Simulate = (s, v, c) => { s.CuffApplied = false; return null; } }
        }, () => Steps((CleanHands, 0), (ApplyCuff, 0), (Measure, 0), (ReadRange, 0), (RemoveCuff, 0)));
    }
}
