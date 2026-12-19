using System;
using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static StepCatalogue FullCatalogue()
    {
        var catalogue = new StepCatalogue();
        catalogue.Add(NursingActions.All);
        catalogue.Add(CockpitActions.All);
        return catalogue;
    }

    sealed class AlwaysCode : IStepRules
    {
        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) => "first";
        public void Reset() { }
    }

    sealed class CountingRules : IStepRules
    {
        public int Calls;
        public string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals) { Calls++; return "second"; }
        public void Reset() { }
    }

    static void StepCatalogueTests()
    {
        var noSignals = new Dictionary<string, double>();

        Test("CatalogueAcceptsKnownAction", () =>
        {
            var catalogue = FullCatalogue();
            Check(catalogue.Accepts("bed", BedTask.Backrest, 30));
            Check(!catalogue.Accepts("bed", BedTask.Backrest, 31));
            Check(!catalogue.Accepts("toaster", BedTask.Backrest, 30));
            Check(catalogue.Accepts("bed", BedTask.LockBrake, 0));
            Check(!catalogue.Accepts("bed", BedTask.LockBrake, 5));
            Check(catalogue.For("cockpit").Count == CockpitChecklist.StepCount);
            Check(catalogue.Accepts("cockpit", EquipmentAction.PullYoke.ToString(), 0));
            Check(catalogue.For("toaster").Count == 0);
        });
        Test("CockpitDefaultIsValid", () =>
        {
            var project = Sample();
            project.equipment.Add(new EquipmentDefinition { id = CockpitChecklist.EquipmentId, title = "Cockpit", kind = CockpitChecklist.Kind });
            var training = CockpitTraining.Default();
            TrainingValidation.Training(training, project, FullCatalogue());
            Check(training.steps.Count == 12 && training.steps.All(s => s.exam && s.target == CockpitChecklist.EquipmentId));
            Check(training.ordered && training.allowedMistakes == CockpitChecklist.MistakesToPass);
            Check(training.steps[0].text.In(PikoLanguage.Turkish) == CockpitText.Step(PikoLanguage.Turkish, 0));
            Check(training.steps[11].text.In(PikoLanguage.English) == CockpitText.Step(PikoLanguage.English, 11));
        });
        Test("CockpitRuleLate", () =>
        {
            var rules = new CockpitRules();
            var step = CockpitTraining.Default().steps[11];
            Check(rules.Check(step, "cockpit", EquipmentAction.PullYoke.ToString(), 0, new Dictionary<string, double> { ["airspeed"] = 71 }) != null);
            Check(rules.Check(step, "cockpit", EquipmentAction.PullYoke.ToString(), 0, new Dictionary<string, double> { ["airspeed"] = 60 }) == null);
            Check(rules.Check(step, "cockpit", EquipmentAction.PullYoke.ToString(), 0, noSignals) == null);
            Check(rules.Check(step, "bed", EquipmentAction.PullYoke.ToString(), 0, new Dictionary<string, double> { ["airspeed"] = 90 }) == null);
        });
        Test("NursingRuleHygiene", () =>
        {
            var rules = new NursingRules();
            Check(rules.Check(null, "bed", BedTask.LockBrake, 0, noSignals) != null);
            Check(rules.Check(null, "bed", BedTask.Backrest, 30, noSignals) == null, "One missed hand cleaning is one mistake.");
            Check(rules.Check(null, "hygiene", PracticeTasks.CleanHands, 0, noSignals) == null);
            Check(rules.Check(null, "bed", BedTask.LockBrake, 0, noSignals) == null);
            rules.Reset();
            Check(rules.Check(null, "bed", BedTask.LockBrake, 0, noSignals) != null);
            Check(rules.Check(null, "waste", "x", 0, noSignals) == null);
        });
        Test("CompositeCallsEveryRuleAfterACode", () =>
        {
            var spy = new CountingRules();
            var composite = new CompositeRules(new IStepRules[] { new AlwaysCode(), spy });
            Check(composite.Check(null, "bed", "x", 0, noSignals) == "first");
            Check(composite.Check(null, "bed", "x", 0, noSignals) == "first");
            Check(spy.Calls == 2);
        });
        Test("CompositeReturnsFirstCode", () =>
        {
            var composite = new CompositeRules(new IStepRules[] { new NursingRules(), new CockpitRules() });
            Check(composite.Check(null, "bed", BedTask.LockBrake, 0, noSignals) != null);
            Check(composite.Check(null, "cockpit", EquipmentAction.PullYoke.ToString(), 0, new Dictionary<string, double> { ["airspeed"] = 80 }) != null);
            Check(composite.Check(null, "cockpit", EquipmentAction.MasterOn.ToString(), 0, noSignals) == null);
            composite.Reset();
        });
        Test("CatalogueSatisfiedByState", () =>
        {
            var catalogue = FullCatalogue();
            Check(catalogue.Satisfied("bed", BedTask.Backrest, 30, new EquipmentState { BackrestDegrees = 30 }));
            Check(!catalogue.Satisfied("bed", BedTask.Backrest, 45, new EquipmentState { BackrestDegrees = 30 }));
            Check(catalogue.Satisfied("pump", PracticeTasks.PowerOn, 0, new EquipmentState { Powered = true }));
            Check(!catalogue.Satisfied("cockpit", EquipmentAction.MasterOn.ToString(), 0, new EquipmentState()));
            Check(!catalogue.Satisfied("bed", BedTask.Backrest, 30, null));
            Check(catalogue.ValueOf("bed", BedTask.Backrest, new EquipmentState { BackrestDegrees = 45 }) == 45);
            Check(catalogue.ValueOf("bed", BedTask.LockBrake, new EquipmentState()) == null);
            var session = new EquipmentSession(new[] { new EquipmentDefinition { id = "b", kind = "bed", title = "Bed", nodeName = "b" } });
            Check(session.KindOf("b") == "bed" && session.KindOf("x") == null);
        });
    }
}
