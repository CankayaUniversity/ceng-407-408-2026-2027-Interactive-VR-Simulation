using System;
using System.Collections.Generic;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // Converts the formatVersion 1 bed lessons and bed exams into scene-wide trainings. Equipment tasks stay on their
    // device: they are the practice room's drill data, not scene trainings.
    // The old lists stay in memory (Runtime still reads them until it moves to trainings); they are no longer saved.
    public static class TrainingMigration
    {
        // True when the project was converted. Version 2 projects are left alone, so a second call does nothing.
        public static bool Upgrade(TrainingProject project)
        {
            if (project == null || project.formatVersion != 1) return false;
            project.trainings ??= new List<Training>();
            var lessons = new List<(BedTraining Lesson, Training Training)>();
            foreach (var lesson in project.bedTrainings ?? new List<BedTraining>())
            {
                if (lesson == null) continue;
                var training = FromLesson(lesson, false);
                lessons.Add((lesson, training)); project.trainings.Add(training);
            }
            foreach (var exam in project.bedExams ?? new List<BedTraining>())
            {
                if (exam == null) continue;
                var twin = lessons.FirstOrDefault(l => !l.Training.steps[0].exam && Same(l.Lesson, exam)).Training;
                if (twin != null) twin.steps[0].exam = true;
                else project.trainings.Add(FromLesson(exam, true));
            }
            project.formatVersion = 2;
            return true;
        }

        static bool Same(BedTraining a, BedTraining b) =>
            a.title == b.title && a.equipmentId == b.equipmentId && a.targetDegrees == b.targetDegrees && a.patientRequest == b.patientRequest;

        static Training FromLesson(BedTraining lesson, bool exam) => new Training
        {
            id = NewId(), title = new LocalText { en = lesson.title }, ordered = false,
            steps = new List<TrainingStep> { Step(lesson.equipmentId, BedTask.Backrest, lesson.targetDegrees, lesson.patientRequest, exam) }
        };

        static TrainingStep Step(string target, string action, int value, string text, bool exam) => new TrainingStep
        {
            id = NewId(), kind = StepKinds.Device, target = target, action = action, value = value, exam = exam,
            text = text == null ? null : new LocalText { en = text }
        };

        static string NewId() => Guid.NewGuid().ToString("N");
    }
}
