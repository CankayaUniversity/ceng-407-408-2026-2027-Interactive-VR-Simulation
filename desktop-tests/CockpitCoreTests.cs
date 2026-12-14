using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

// Cockpit checklist rules (actions, order, pose) that run without Unity.
static partial class Program
{
    static EquipmentSession Cockpit() => new EquipmentSession(new[] { CockpitChecklist.Definition() }, practice: true);

    static void CockpitCoreTests()
    {
        const string id = CockpitChecklist.EquipmentId;
        Test("cockpit steps follow the checklist in order", () =>
        {
            var session = Cockpit();
            var performed = new List<EquipmentEvent>();
            session.Performed += performed.Add;
            Check(CockpitChecklist.Steps.Count == CockpitChecklist.StepCount);
            foreach (var step in CockpitChecklist.Steps)
            {
                if (step.Action == EquipmentAction.PullYoke) session.SetAirspeed(id, CockpitChecklist.RotateKnots);
                Check(session.Execute(id, step.Action, out _), step.Action.ToString());
            }
            Check(session.Read(id).CockpitStep == 12);
            Check(performed.Count == 12);
        });
        Test("a control out of turn is refused as wrong", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            Check(session.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(session.Execute(id, EquipmentAction.MasterOn, out _));
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.WrongControl);
            Check(session.Read(id).CockpitStep == 2);
        });
        Test("a control already used is refused as done", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            foreach (var step in CockpitChecklist.Steps.Take(4)) Check(session.Execute(id, step.Action, out _));
            Check(!session.Execute(id, EquipmentAction.MixtureRich, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.AlreadyDone);
            var other = Cockpit();
            other.Rejected += rejected.Add;
            Check(other.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(!other.Execute(id, EquipmentAction.SetParkingBrake, out _));
            Check(rejected.Count == 2 && rejected[1].Reason == CockpitChecklist.AlreadyDone);
            Check(other.Read(id).CockpitStep == 1);
        });
        Test("brake and yoke map to their next use", () =>
        {
            Check(CockpitChecklist.ActionFor("ParkingBrake", 0) == EquipmentAction.SetParkingBrake);
            Check(CockpitChecklist.ActionFor("ParkingBrake", 1) == EquipmentAction.ReleaseParkingBrake);
            Check(CockpitChecklist.ActionFor("ParkingBrake", 11) == EquipmentAction.ReleaseParkingBrake);
            Check(CockpitChecklist.ActionFor("Yoke_Right", 3) == EquipmentAction.CheckControls);
            Check(CockpitChecklist.ActionFor("Yoke_Left", 9) == EquipmentAction.PullYoke);
            Check(CockpitChecklist.ActionFor("Pedals_Left", 0) == null);
            Check(CockpitChecklist.ControlFor("Seat_Left") == null);
        });
        Test("the pull waits for 55 knots", () =>
        {
            var session = Cockpit();
            var rejected = new List<EquipmentRejection>();
            session.Rejected += rejected.Add;
            foreach (var step in CockpitChecklist.Steps.Take(11)) Check(session.Execute(id, step.Action, out _));
            session.SetAirspeed(id, 54);
            Check(!session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(rejected.Count == 1 && rejected[0].Reason == CockpitChecklist.TooEarly);
            Check(session.Read(id).CockpitStep == 11);
            session.SetAirspeed(id, 55);
            Check(session.Execute(id, EquipmentAction.PullYoke, out _));
            Check(session.Read(id).CockpitStep == 12);
        });
        Test("reset returns the cockpit to a cold start", () =>
        {
            var session = Cockpit();
            Check(session.Execute(id, EquipmentAction.SetParkingBrake, out _));
            session.SetAirspeed(id, 300);
            Check(session.Read(id).AirspeedKnots == 200);
            Check(session.Execute(id, EquipmentAction.Reset, out _));
            Check(session.Read(id).CockpitStep == 0 && session.Read(id).AirspeedKnots == 0);
            var pump = new EquipmentSession(new[] { new EquipmentDefinition { id = "pump-01", kind = "pump" } });
            Reject(() => pump.SetAirspeed("pump-01", 10));
        });
        Test("pose follows the steps", () =>
        {
            var none = CockpitChecklist.Pose(0);
            Check(!none.BrakeSet && !none.MasterOn && !none.FuelBoth && !none.MixtureRich && !none.CarbHeatCold && !none.EngineRunning
                && !none.FlapsTakeoff && !none.TrimTakeoff && !none.ThrottleFull && !none.YokePulled);
            Check(CockpitChecklist.Pose(1).BrakeSet);
            Check(CockpitChecklist.Pose(10).BrakeSet && CockpitChecklist.Pose(10).ThrottleFull);
            Check(!CockpitChecklist.Pose(11).BrakeSet);
            Check(CockpitChecklist.Pose(12).YokePulled);
        });
    }
}
