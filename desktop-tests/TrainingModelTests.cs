using System;
using System.Collections.Generic;
using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    sealed class AcceptAll : IStepCatalogue { public bool Accepts(string equipmentKind, string action, int value) => true; }

    static TrainingStep VisitStep(string target) => new TrainingStep { id = Guid.NewGuid().ToString("N"), kind = StepKinds.Visit, target = target };
    static Training OneStep(string id, string target) => new Training { id = id, title = new LocalText { en = id }, steps = new List<TrainingStep> { VisitStep(target) } };

    static void TrainingModelTests()
    {
        Test("LocalTextFallsBack", () =>
        {
            Check(new LocalText { en = "Hi" }.In(PikoLanguage.Turkish) == "Hi");
            Check(new LocalText { tr = "Selam" }.In(PikoLanguage.English) == "Selam");
            Check(new LocalText { en = "Hi", tr = "Selam" }.In(PikoLanguage.Turkish) == "Selam");
        });
        Test("ValidTrainingPasses", () =>
        {
            var training = OneStep("t1", "point"); training.ordered = false;
            TrainingValidation.Training(training, Sample(), new AcceptAll());
        });
        Test("RejectsUnknownTarget", () => Reject(() => TrainingValidation.Training(OneStep("t1", "missing"), Sample(), new AcceptAll())));
        Test("RejectsStepCaps", () =>
        {
            var project = Sample();
            var none = OneStep("t1", "point"); none.steps.Clear();
            Reject(() => TrainingValidation.Training(none, project, new AcceptAll()));
            var many = OneStep("t1", "point"); many.steps = Enumerable.Range(0, 65).Select(_ => VisitStep("point")).ToList();
            Reject(() => TrainingValidation.Training(many, project, new AcceptAll()));
            project.trainings = Enumerable.Range(0, 33).Select(i => OneStep("t" + i, "point")).ToList();
            Reject(() => TrainingValidation.Project(project));
        });
        Test("RejectsQuestionShape", () =>
        {
            Training Ask(int choices, int answer)
            {
                var t = OneStep("t1", "point");
                t.steps[0] = new TrainingStep
                {
                    id = "q", kind = StepKinds.Question,
                    question = new StepQuestion { prompt = new LocalText { en = "?" }, answer = answer, choices = Enumerable.Range(0, choices).Select(i => new LocalText { en = "c" + i }).ToList() }
                };
                return t;
            }
            var project = Sample();
            TrainingValidation.Training(Ask(2, 1), project, new AcceptAll());
            Reject(() => TrainingValidation.Training(Ask(1, 0), project, new AcceptAll()));
            Reject(() => TrainingValidation.Training(Ask(5, 0), project, new AcceptAll()));
            Reject(() => TrainingValidation.Training(Ask(3, 3), project, new AcceptAll()));
            Reject(() => TrainingValidation.Training(Ask(3, -1), project, new AcceptAll()));
        });
        Test("RejectsLongText", () =>
        {
            var training = OneStep("t1", "point");
            training.steps[0].text = new LocalText { tr = new string('a', 2001) };
            Reject(() => TrainingValidation.Training(training, Sample(), new AcceptAll()));
            training.steps[0].text = new LocalText { tr = new string('a', 2000) };
            TrainingValidation.Training(training, Sample(), new AcceptAll());
        });
        Test("RemoveTargetDropsSteps", () =>
        {
            var project = Sample();
            var both = OneStep("both", "point"); both.steps.Add(VisitStep("child"));
            project.trainings = new List<Training> { OneStep("only", "point"), both };
            Check(TrainingTargets.Using(project, "point").Count == 2);
            Check(TrainingTargets.Remove(project, "point") == 2);
            Check(project.trainings.Count == 1 && project.trainings[0].id == "both" && project.trainings[0].steps.Count == 1);
            Check(TrainingTargets.Using(project, "point").Count == 0);
        });
        Test("RemoveTargetClearsDefault", () =>
        {
            var project = Sample();
            project.editor.hotspots.Add(new Hotspot { id = "other", title = "Other", position = new[] { 0f, 0f, 0f } });
            project.trainings = new List<Training> { OneStep("only", "point"), OneStep("keep", "other") };
            project.defaultTrainingId = "only";
            TrainingTargets.Remove(project, "point");
            Check(project.defaultTrainingId == null);
            TrainingValidation.Project(project);
            project.defaultTrainingId = "keep";
            TrainingTargets.Remove(project, "point");
            Check(project.defaultTrainingId == "keep");
        });
    }
}
