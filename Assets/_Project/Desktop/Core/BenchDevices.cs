using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // The electronics bench: a 30 V / 5 A power supply and a two-channel oscilloscope. Values are for practice.
    public static class BenchDevices
    {
        public const string Supply = "supply", Scope = "scope";
        public const int MaximumMillivolts = 30000, MaximumMilliamps = 5000, LoadOhms = 50, ProbeMillivolts = 5000, ProbeHertz = 1000;
        // Millivolts and microseconds in one screen division.
        public static readonly IReadOnlyList<int> VoltsPerDivision = Array.AsReadOnly(new[] { 100, 200, 500, 1000, 2000, 5000 });
        public static readonly IReadOnlyList<int> SecondsPerDivision = Array.AsReadOnly(new[] { 10, 25, 50, 100, 250, 500, 1000, 2500 });

        static readonly EquipmentAction[] SupplyActions =
        {
            EquipmentAction.TogglePower, EquipmentAction.VoltageUp, EquipmentAction.VoltageDown, EquipmentAction.VoltageFineUp, EquipmentAction.VoltageFineDown,
            EquipmentAction.CurrentUp, EquipmentAction.CurrentDown, EquipmentAction.CurrentFineUp, EquipmentAction.CurrentFineDown, EquipmentAction.ToggleLoad
        };
        static readonly EquipmentAction[] ScopeActions =
        {
            EquipmentAction.TogglePower, EquipmentAction.ToggleProbe, EquipmentAction.AutoSet, EquipmentAction.VoltsDivUp, EquipmentAction.VoltsDivDown,
            EquipmentAction.SecDivUp, EquipmentAction.SecDivDown, EquipmentAction.TriggerUp, EquipmentAction.TriggerDown
        };

        public static bool Is(string kind) => kind == Supply || kind == Scope;
        public static IReadOnlyList<EquipmentAction> Actions(string kind) => kind == Supply ? SupplyActions : ScopeActions;
        public static bool Supports(string kind, EquipmentAction action) => action == EquipmentAction.Reset || Actions(kind).Contains(action);

        internal static void Initial(string kind, EquipmentState state)
        {
            if (kind == Supply) { state.SetMillivolts = 12000; state.LimitMilliamps = 1000; }
            if (kind == Scope) { state.VoltsDivision = 3; state.TimeDivision = 3; state.TriggerMillivolts = 6000; }
        }

        internal static string Apply(EquipmentState s, EquipmentAction action)
        {
            if (action == EquipmentAction.TogglePower) { s.Powered = !s.Powered; return null; }
            if (!s.Powered) return "Switch the device on first.";
            switch (action)
            {
                case EquipmentAction.VoltageUp: return Volts(s, 1000);
                case EquipmentAction.VoltageDown: return Volts(s, -1000);
                case EquipmentAction.VoltageFineUp: return Volts(s, 100);
                case EquipmentAction.VoltageFineDown: return Volts(s, -100);
                case EquipmentAction.CurrentUp: return Limit(s, 100);
                case EquipmentAction.CurrentDown: return Limit(s, -100);
                case EquipmentAction.CurrentFineUp: return Limit(s, 10);
                case EquipmentAction.CurrentFineDown: return Limit(s, -10);
                case EquipmentAction.ToggleLoad: s.LoadConnected = !s.LoadConnected; return null;
                case EquipmentAction.ToggleProbe: s.ProbeConnected = !s.ProbeConnected; return null;
                case EquipmentAction.AutoSet:
                    if (!s.ProbeConnected) return "Connect the probe to CH 1 first. There is no signal.";
                    s.VoltsDivision = 4; s.TimeDivision = 4; s.TriggerMillivolts = 2500; return null;
                case EquipmentAction.VoltsDivUp: case EquipmentAction.VoltsDivDown:
                    int volts = s.VoltsDivision + (action == EquipmentAction.VoltsDivUp ? 1 : -1);
                    if (volts < 0 || volts >= VoltsPerDivision.Count) return End;
                    s.VoltsDivision = volts; return null;
                case EquipmentAction.SecDivUp: case EquipmentAction.SecDivDown:
                    int time = s.TimeDivision + (action == EquipmentAction.SecDivUp ? 1 : -1);
                    if (time < 0 || time >= SecondsPerDivision.Count) return End;
                    s.TimeDivision = time; return null;
                case EquipmentAction.TriggerUp: case EquipmentAction.TriggerDown:
                    int level = s.TriggerMillivolts + (action == EquipmentAction.TriggerUp ? 500 : -500);
                    if (level < -1000 || level > 6000) return End;
                    s.TriggerMillivolts = level; return null;
                default: return "This control is not available.";
            }
        }
        const string End = "The knob is at its end.";
        static string Volts(EquipmentState s, int by)
        {
            int next = Math.Max(0, Math.Min(MaximumMillivolts, s.SetMillivolts + by));
            if (next == s.SetMillivolts) return End;
            s.SetMillivolts = next; return null;
        }
        static string Limit(EquipmentState s, int by)
        {
            int next = Math.Max(0, Math.Min(MaximumMilliamps, s.LimitMilliamps + by));
            if (next == s.LimitMilliamps) return End;
            s.LimitMilliamps = next; return null;
        }

        // What the supply's meters show. Above the current limit the supply lowers its voltage (C.C.).
        public static (int millivolts, int milliamps, bool limited) Output(EquipmentState s)
        {
            if (!s.Powered) return (0, 0, false);
            if (!s.LoadConnected) return (s.SetMillivolts, 0, false);
            int wanted = s.SetMillivolts / LoadOhms;
            return wanted > s.LimitMilliamps ? (s.LimitMilliamps * LoadOhms, s.LimitMilliamps, true) : (s.SetMillivolts, wanted, false);
        }
        // The trace stands still only while the trigger level crosses the signal.
        public static bool Triggered(EquipmentState s) => s.ProbeConnected && s.TriggerMillivolts > 0 && s.TriggerMillivolts < ProbeMillivolts;

        static string N(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
        public static string VoltsText(EquipmentState s) => Millivolts(VoltsPerDivision[s.VoltsDivision]);
        static string Millivolts(int mv) => mv < 1000 ? mv + " mV" : N(mv / 1000.0, "0.0#") + " V";
        public static string TimeText(EquipmentState s, string micro = "\u00b5s")
        {
            int us = SecondsPerDivision[s.TimeDivision];
            return us < 1000 ? us + " " + micro : N(us / 1000.0, "0.#") + " ms";
        }

        public static IEnumerable<string> Readout(string kind, EquipmentState s)
        {
            yield return s.Powered ? "POWER  /  ON" : "POWER  /  OFF";
            if (!s.Powered) yield break;
            if (kind == Supply)
            {
                var o = Output(s);
                yield return "Output  /  " + N(o.millivolts / 1000.0, "0.0") + " V  \u00b7  " + N(o.milliamps / 1000.0, "0.00") + " A" + (o.limited ? "  \u00b7  C.C." : "");
                yield return "Set  /  " + N(s.SetMillivolts / 1000.0, "0.0") + " V  \u00b7  limit " + N(s.LimitMilliamps / 1000.0, "0.00") + " A";
                yield return s.LoadConnected ? "50 \u03a9 practice circuit connected" : "Nothing connected";
            }
            else
            {
                yield return (s.ProbeConnected ? "Probe on PROBE COMP" : "No probe connected") + (s.ProbeConnected ? Triggered(s) ? "  \u00b7  triggered" : "  \u00b7  not triggered" : "");
                yield return VoltsText(s) + " / div  \u00b7  " + TimeText(s) + " / div  \u00b7  trigger " + N(s.TriggerMillivolts / 1000.0, "0.0") + " V";
            }
        }

        public static string Title(EquipmentAction action, EquipmentState s)
        {
            switch (action)
            {
                case EquipmentAction.TogglePower: return s != null && s.Powered ? "Switch off" : "Switch on";
                case EquipmentAction.VoltageUp: return "Voltage coarse +1 V";
                case EquipmentAction.VoltageDown: return "Voltage coarse \u22121 V";
                case EquipmentAction.VoltageFineUp: return "Voltage fine +0.1 V";
                case EquipmentAction.VoltageFineDown: return "Voltage fine \u22120.1 V";
                case EquipmentAction.CurrentUp: return "Current limit coarse +100 mA";
                case EquipmentAction.CurrentDown: return "Current limit coarse \u2212100 mA";
                case EquipmentAction.CurrentFineUp: return "Current limit fine +10 mA";
                case EquipmentAction.CurrentFineDown: return "Current limit fine \u221210 mA";
                case EquipmentAction.ToggleLoad: return s != null && s.LoadConnected ? "Disconnect the practice circuit" : "Connect the practice circuit";
                case EquipmentAction.ToggleProbe: return s != null && s.ProbeConnected ? "Remove the probe" : "Connect the probe to CH 1";
                case EquipmentAction.AutoSet: return "AUTOSET";
                case EquipmentAction.VoltsDivUp: return "VOLTS/DIV up (smaller picture)";
                case EquipmentAction.VoltsDivDown: return "VOLTS/DIV down (larger picture)";
                case EquipmentAction.SecDivUp: return "SEC/DIV up (longer time)";
                case EquipmentAction.SecDivDown: return "SEC/DIV down (shorter time)";
                case EquipmentAction.TriggerUp: return "Trigger level +0.5 V";
                case EquipmentAction.TriggerDown: return "Trigger level \u22120.5 V";
                default: return action.ToString();
            }
        }
        // One line after a control was used.
        public static string Describe(EquipmentAction action, EquipmentState s)
        {
            switch (action)
            {
                case EquipmentAction.TogglePower: return s.Powered ? "Power on" : "Power off";
                case EquipmentAction.VoltageUp: case EquipmentAction.VoltageDown: case EquipmentAction.VoltageFineUp: case EquipmentAction.VoltageFineDown:
                    return "Voltage " + N(s.SetMillivolts / 1000.0, "0.0") + " V";
                case EquipmentAction.CurrentUp: case EquipmentAction.CurrentDown: case EquipmentAction.CurrentFineUp: case EquipmentAction.CurrentFineDown:
                    return "Current limit " + N(s.LimitMilliamps / 1000.0, "0.00") + " A";
                case EquipmentAction.ToggleLoad: return s.LoadConnected ? (Output(s).limited ? "Circuit connected. The current limit is reached (C.C.)" : "Circuit connected") : "Circuit disconnected";
                case EquipmentAction.ToggleProbe: return s.ProbeConnected ? "Probe connected to the 5 V, 1 kHz test signal" : "Probe removed";
                case EquipmentAction.AutoSet: return "AUTOSET: " + VoltsText(s) + " and " + TimeText(s) + " per division";
                case EquipmentAction.VoltsDivUp: case EquipmentAction.VoltsDivDown: return VoltsText(s) + " per division";
                case EquipmentAction.SecDivUp: case EquipmentAction.SecDivDown: return TimeText(s) + " per division";
                case EquipmentAction.TriggerUp: case EquipmentAction.TriggerDown: return "Trigger level " + N(s.TriggerMillivolts / 1000.0, "0.0") + " V";
                default: return action.ToString();
            }
        }

        static StepAction Step(string kind, string action, string en, string tr, IEnumerable<int> values, Func<EquipmentState, int, bool> satisfied) =>
            new StepAction { Kind = kind, Action = action, Title = new LocalText { en = en, tr = tr }, Values = values?.ToArray(), Satisfied = satisfied };
        // The steps a training can ask for.
        public static IReadOnlyList<StepAction> Steps { get; } = new[]
        {
            Step(Supply, "supplyOn", "Switch the supply on", "G\u00fc\u00e7 kayna\u011f\u0131n\u0131 a\u00e7", null, (s, v) => s.Powered),
            Step(Supply, "setVoltage", "Set the voltage (tenths of a volt)", "Gerilimi ayarla (0,1 V)", Enumerable.Range(1, 300), (s, v) => s.Powered && s.SetMillivolts == v * 100),
            Step(Supply, "setLimit", "Set the current limit (mA)", "Ak\u0131m s\u0131n\u0131r\u0131n\u0131 ayarla (mA)", Enumerable.Range(1, 500).Select(i => i * 10), (s, v) => s.Powered && s.LimitMilliamps == v),
            Step(Supply, "connectLoad", "Connect the practice circuit", "Deneme devresini ba\u011fla", null, (s, v) => s.Powered && s.LoadConnected),
            Step(Scope, "scopeOn", "Switch the oscilloscope on", "Osiloskobu a\u00e7", null, (s, v) => s.Powered),
            Step(Scope, "connectProbe", "Connect the probe to CH 1", "Probu CH 1 giri\u015fine tak", null, (s, v) => s.ProbeConnected),
            Step(Scope, "autoset", "Press AUTOSET", "AUTOSET tu\u015funa bas", null, (s, v) => s.ProbeConnected && s.VoltsDivision == 4 && s.TimeDivision == 4 && s.TriggerMillivolts == 2500),
            Step(Scope, "setVoltsDiv", "Set VOLTS/DIV (mV)", "VOLTS/DIV ayarla (mV)", VoltsPerDivision, (s, v) => s.Powered && VoltsPerDivision[s.VoltsDivision] == v),
            Step(Scope, "setSecDiv", "Set SEC/DIV (\u00b5s)", "SEC/DIV ayarla (\u00b5s)", SecondsPerDivision, (s, v) => s.Powered && SecondsPerDivision[s.TimeDivision] == v)
        };
    }
}
