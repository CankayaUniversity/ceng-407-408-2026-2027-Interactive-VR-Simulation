using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // The training a scene offers when it opens: the one the instructor chose, else a pack's, else a tour of its points.
    public static class DefaultTraining
    {
        public const string TourId = "tour";

        public static Training Choose(TrainingProject project, IEnumerable<Training> packDefaults)
        {
            var own = project?.trainings?.Where(t => t?.id != null).ToList() ?? new List<Training>();
            var offered = own.FirstOrDefault(t => t.id == project.defaultTrainingId) ?? packDefaults?.FirstOrDefault(t => t != null) ?? Tour(project);
            // A pack's training or the tour, once edited, is saved in the project under the same id.
            return own.FirstOrDefault(t => t.id == offered.id) ?? offered;
        }

        // A visit to every point in the scene list's order (the first 64). It is built from the points each time and enters
        // the project only when it is edited. A scene without points gets it empty, for the instructor to fill.
        public static Training Tour(TrainingProject project) => new Training
        {
            id = TourId, title = new LocalText { en = "Tour of the scene", tr = "Sahne turu" }, ordered = true,
            steps = PointOrder.For(project?.editor).Take(TrainingLimits.MaximumSteps).Select((spot, i) => new TrainingStep
            {
                id = "visit-" + (i + 1), kind = StepKinds.Visit, target = spot.id,
                text = new LocalText { en = "Go to " + spot.title, tr = spot.title + " noktasına git" }
            }).ToList()
        };
    }
}
