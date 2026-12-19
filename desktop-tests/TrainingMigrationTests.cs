using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static JObject V1Fixture() => JObject.Parse(File.ReadAllText(Path.Combine(root, "desktop-tests", "fixtures", "v1-bed-and-task.json")));
    static TrainingProject ReadV1(JObject json) { json["modelSha256"] = GlbFiles.Sha256(model); return TrainingJson.Read<TrainingProject>(json.ToString()); }

    static void TrainingMigrationTests()
    {
        Test("MigratesBedLessons", () =>
        {
            var project = ReadV1(V1Fixture()); Check(TrainingMigration.Upgrade(project));
            var beds = project.trainings.Where(t => t.steps[0].target == "bed-01").ToList();
            Check(beds.Count == 2 && project.formatVersion == 2);
            Check(beds.All(t => !t.ordered && t.steps.Count == 1 && t.steps[0].kind == StepKinds.Device && t.steps[0].action == BedTask.Backrest));
            var little = beds.Single(t => t.title.en == "Sit up a little").steps[0];
            Check(little.value == 30 && little.text.en == "Please raise my back a bit." && little.text.tr == "");
            Check(beds.Count(t => t.steps[0].exam) == 1 && little.exam);
            TrainingValidation.Project(project);
        });
        Test("MigrationNoDuplicateExamCopies", () =>
        {
            var json = V1Fixture(); json.Remove("bedExams");
            var project = ReadV1(json); Check(project.bedExams.Count == 2);
            TrainingMigration.Upgrade(project);
            var beds = project.trainings.Where(t => t.steps[0].target == "bed-01").ToList();
            Check(beds.Count == 2 && beds.All(t => t.steps[0].exam));
        });
        Test("MigratesDifferingExamAsOwnTraining", () =>
        {
            var json = V1Fixture(); json["bedExams"][0]["targetDegrees"] = 45;
            var project = ReadV1(json); TrainingMigration.Upgrade(project);
            var beds = project.trainings.Where(t => t.steps[0].target == "bed-01").ToList();
            Check(beds.Count == 3 && beds.Count(t => t.steps[0].exam) == 1 && beds.Single(t => t.steps[0].exam).steps[0].value == 45);
        });
        Test("MigratesDeviceTask", () =>
        {
            // A device task is the practice room's drill: it stays on the device and makes no training.
            var project = ReadV1(V1Fixture()); TrainingMigration.Upgrade(project);
            Check(project.trainings.All(t => t.steps.All(s => s.target != "pump-01")));
            var task = project.equipment.Single(e => e.id == "pump-01").task;
            Check(task.Select(s => s.action + s.value).SequenceEqual(new[] { "powerOn0", "openDoor0", "setRate100" }) && project.bedTrainings.Count == 2);
            var raw = JObject.Parse(TrainingJson.Write(project));
            Check(((JArray)raw["equipment"].Single(e => (string)e["id"] == "pump-01")["task"]).Count == 3, "The drill is saved with the device.");
        });
        Test("MigratedTrainingsCanFinish", () =>
        {
            // Every migrated step is one the runner completes from device state.
            var project = ReadV1(V1Fixture()); TrainingMigration.Upgrade(project);
            var catalogue = FullCatalogue();
            Check(project.trainings.Count > 0);
            foreach (var step in project.trainings.SelectMany(t => t.steps))
            {
                var kind = project.equipment.Single(e => e.id == step.target).kind;
                Check(step.kind == StepKinds.Device && catalogue.Satisfied(kind, step.action, step.value, new EquipmentState { BackrestDegrees = step.value }), step.action);
            }
        });
        Test("MigrationIsIdempotent", () =>
        {
            var project = ReadV1(V1Fixture()); Check(TrainingMigration.Upgrade(project));
            var first = TrainingJson.Write(project);
            Check(!TrainingMigration.Upgrade(project)); Check(TrainingJson.Write(project) == first);
            Check(!TrainingMigration.Upgrade(TrainingJson.Read<TrainingProject>(first)));
        });
        Test("SavedAsV2", () =>
        {
            var folder = Path.Combine(temporary, "v2-save"); Directory.CreateDirectory(folder);
            var json = V1Fixture(); json["modelSha256"] = GlbFiles.Sha256(model);
            var v1Text = json.ToString(); File.WriteAllText(Path.Combine(folder, "project.json"), v1Text);
            var project = TrainingJson.Read<TrainingProject>(v1Text);
            ProjectStore.Save(folder, project, model);
            var raw = JObject.Parse(File.ReadAllText(Path.Combine(folder, "project.json")));
            Check((int)raw["formatVersion"] == 2 && raw["bedTrainings"] == null && raw["bedExams"] == null);
            Check(raw["equipment"].Count(e => e["task"] != null) == 1 && ((JArray)raw["trainings"]).Count == 2);
            Check(File.ReadAllText(Path.Combine(folder, "project.previous.json")) == v1Text);
            Check(project.formatVersion == 1 && project.trainings.Count == 0);
            var reopened = ProjectStore.Open(folder); Check(reopened.trainings.Count == 2 && reopened.equipment.Single(e => e.id == "pump-01").task.Count == 3);
            Check(reopened.bedTrainings != null && reopened.bedExams != null && TrainingJson.Clone(reopened).bedTrainings != null && TrainingJson.Clone(reopened).bedExams != null);
            Check(TrainingJson.Write(ProjectStore.Open(folder)) == TrainingJson.Write(reopened));
        });
        Test("OpenUpgradesV1WithoutLosingLegacyLists", () =>
        {
            var folder = Path.Combine(temporary, "v1-open"); Directory.CreateDirectory(folder);
            var json = V1Fixture(); json["modelSha256"] = GlbFiles.Sha256(model); json["modelFile"] = "assets/" + GlbFiles.Sha256(model).ToLowerInvariant() + ".glb";
            Directory.CreateDirectory(Path.Combine(folder, "assets")); File.Copy(model, Path.Combine(folder, json["modelFile"].ToString()));
            File.WriteAllText(Path.Combine(folder, "project.json"), json.ToString());
            var project = ProjectStore.Open(folder);
            Check(project.formatVersion == 2 && project.trainings.Count == 2 && project.bedTrainings.Count == 2 && project.bedExams.Count == 1);
            var clone = TrainingJson.Clone(project);
            Check(clone.bedTrainings.Count == 2 && clone.equipment.Single(e => e.id == "pump-01").task.Count == 3);
        });
    }
}
