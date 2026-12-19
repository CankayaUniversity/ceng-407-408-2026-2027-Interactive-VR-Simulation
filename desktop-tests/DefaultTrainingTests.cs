using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static void DefaultTrainingTests()
    {
        Training Named(string id) => new Training { id = id, title = new LocalText { en = id }, steps = { new TrainingStep { id = "s", kind = StepKinds.Visit, target = "point" } } };
        Test("PrefersSavedDefault", () =>
        {
            var project = Sample(); project.trainings.Add(Named("one")); project.trainings.Add(Named("two")); project.defaultTrainingId = "two";
            Check(DefaultTraining.Choose(project, new[] { Named("pack") }) == project.trainings[1]);
        });
        Test("PackDefaultBeforeTour", () =>
        {
            var project = Sample(); project.trainings.Add(Named("one"));
            var pack = Named("pack");
            Check(DefaultTraining.Choose(project, new[] { null, pack }) == pack);
            Check(DefaultTraining.Choose(project, null).id == DefaultTraining.TourId, "A training the instructor did not choose became the default.");
            // The instructor edited the pack's training: the project's copy is offered.
            project.trainings.Add(Named("pack"));
            Check(DefaultTraining.Choose(project, new[] { pack }) == project.trainings[1]);
        });
        Test("TourFollowsPointOrder", () =>
        {
            var project = Sample();
            project.editor.hotspots.Insert(0, new Hotspot { id = "loose", title = "Loose", position = new[] { 0f, 0f, 0f } });
            project.editor.hotspots.Add(new Hotspot { id = "first", title = "First", zoneId = "root", position = new[] { 0f, 0f, 0f } });
            var tour = DefaultTraining.Choose(project, new Training[0]);
            Check(tour.ordered && tour.steps.Select(s => s.target).SequenceEqual(PointOrder.For(project.editor).Select(p => p.id)));
            Check(tour.steps.Select(s => s.target).SequenceEqual(new[] { "first", "point", "loose" }));
            Check(tour.steps.All(s => s.kind == StepKinds.Visit && !s.exam) && tour.steps[0].text.en == "Go to First" && tour.steps[0].text.tr.StartsWith("First "));
            TrainingValidation.Training(tour, project, null);
            for (int i = 0; i < 80; i++) project.editor.hotspots.Add(new Hotspot { id = new string('x', 90) + i, title = "P" + i, position = new[] { 0f, 0f, 0f } });
            var capped = DefaultTraining.Tour(project);
            Check(capped.steps.Count == TrainingLimits.MaximumSteps);
            TrainingValidation.Training(capped, project, null);
        });
        Test("NoPointsGivesEmptyUnsaved", () =>
        {
            var project = Sample(); project.editor.hotspots.Clear();
            Check(DefaultTraining.Choose(project, null).steps.Count == 0 && project.trainings.Count == 0 && project.defaultTrainingId == null);
            Check(DefaultTraining.Choose(null, null).steps.Count == 0);
        });
    }
}
