using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    public readonly struct CockpitChecklistStep
    {
        public string Control { get; }
        public EquipmentAction Action { get; }
        public CockpitChecklistStep(string control, EquipmentAction action) { Control = control; Action = action; }
    }
    // Which parts of the cockpit have moved after a number of completed steps.
    public sealed class CockpitPose
    {
        public bool BrakeSet, MasterOn, FuelBoth, MixtureRich, CarbHeatCold, EngineRunning,
            FlapsTakeoff, TrimTakeoff, ThrottleFull, YokePulled;
    }
    // The twelve pre-takeoff steps, the cockpit controls they use and the pose each step leaves behind.
    public static class CockpitChecklist
    {
        public const string EquipmentId = "cockpit", Kind = "cockpit";
        public const int StepCount = 12, MistakesToPass = 2, RotateKnots = 55, LateKnots = 70;
        public const string WrongControl = "cockpit-wrong", AlreadyDone = "cockpit-done", TooEarly = "cockpit-early";
        public static IReadOnlyList<CockpitChecklistStep> Steps { get; } = new[]
        {
            new CockpitChecklistStep("ParkingBrake", EquipmentAction.SetParkingBrake),
            new CockpitChecklistStep("MasterSwitch", EquipmentAction.MasterOn),
            new CockpitChecklistStep("FuelSelector", EquipmentAction.FuelBoth),
            new CockpitChecklistStep("Mixture", EquipmentAction.MixtureRich),
            new CockpitChecklistStep("CarbHeat", EquipmentAction.CarbHeatCold),
            new CockpitChecklistStep("IgnitionKey", EquipmentAction.StartEngine),
            new CockpitChecklistStep("FlapSwitch", EquipmentAction.FlapsTakeoff),
            new CockpitChecklistStep("TrimWheel", EquipmentAction.TrimTakeoff),
            new CockpitChecklistStep("Yoke_Left", EquipmentAction.CheckControls),
            new CockpitChecklistStep("Throttle", EquipmentAction.FullThrottle),
            new CockpitChecklistStep("ParkingBrake", EquipmentAction.ReleaseParkingBrake),
            new CockpitChecklistStep("Yoke_Left", EquipmentAction.PullYoke),
        };
        public static IReadOnlyList<string> Controls { get; } = new[]
        {
            "ParkingBrake", "MasterSwitch", "FuelSelector", "Mixture", "CarbHeat", "IgnitionKey", "FlapSwitch", "TrimWheel", "Yoke_Left", "Throttle",
        };
        public static int IndexOf(EquipmentAction action)
        {
            for (var i = 0; i < Steps.Count; i++) if (Steps[i].Action == action) return i;
            return -1;
        }
        // The control a scene node stands for: a control itself, the right yoke half is the left one, anything else none.
        public static string ControlFor(string node)
        {
            if (node == "Yoke_Right") return "Yoke_Left";
            return node != null && Controls.Contains(node) ? node : null;
        }
        // The action a click on the control means now: its next use, or its last one once all uses are past.
        public static EquipmentAction? ActionFor(string control, int completedSteps)
        {
            control = ControlFor(control);
            if (control == null) return null;
            EquipmentAction? last = null;
            for (var i = 0; i < Steps.Count; i++)
            {
                if (Steps[i].Control != control) continue;
                if (i >= completedSteps) return Steps[i].Action;
                last = Steps[i].Action;
            }
            return last;
        }
        public static CockpitPose Pose(int n) => new CockpitPose
        {
            BrakeSet = n >= 1 && n < 11, MasterOn = n >= 2, FuelBoth = n >= 3, MixtureRich = n >= 4, CarbHeatCold = n >= 5,
            EngineRunning = n >= 6, FlapsTakeoff = n >= 7, TrimTakeoff = n >= 8, ThrottleFull = n >= 10, YokePulled = n >= 12,
        };
        public static EquipmentDefinition Definition() =>
            new EquipmentDefinition { id = EquipmentId, kind = Kind, title = "Cockpit", nodeName = "Airframe" };
    }
}
