using System;
using System.IO;
using System.Linq;
using WorkplaceStudio.Core;

static partial class Program
{
    static void LibraryDeviceTests()
    {
        Test("ADeviceFromTheLibraryIsNumbered", () =>
        {
            var p = Sample();
            var floor = new DevicePlacement { position = new[] { 1f, 0f, 2f }, mount = DevicePlacement.Floor };
            for (int i = 0; i < 3; i++) p.equipment.Add(DeviceLibrary.Create(DeviceLibrary.Find("bed"), p.equipment, floor, "Ward bed", new string('a', 64)));
            Check(p.equipment.Select(d => d.title).SequenceEqual(new[] { "Ward bed", "Ward bed 2", "Ward bed 3" }));
            TrainingValidation.Project(p);
        });

        Test("ACockpitDeviceValidates", () =>
        {
            var cockpit = DeviceLibrary.Find(CockpitChecklist.Kind);
            Check(cockpit != null && cockpit.WholeModel && DeviceLibrary.FromScenes.Contains(cockpit) && !DeviceLibrary.All.Contains(cockpit));
            var sha = GlbFiles.Sha256(model);
            var floor = new DevicePlacement { position = new[] { 1f, 0f, 2f }, yawDegrees = 90f, mount = DevicePlacement.Floor };
            var p = Sample();
            var created = DeviceLibrary.Create(cockpit, p.equipment, floor, "Flight deck", sha);
            Check(created.id == CockpitChecklist.EquipmentId && created.kind == CockpitChecklist.Kind && created.library == CockpitChecklist.Kind);
            Check(created.title == "Flight deck" && created.librarySha256 == sha && created.nodeName == DeviceLibrary.NodeName(CockpitChecklist.EquipmentId));
            DeviceLibrary.Validate(created);
            p.equipment.Add(created);
            TrainingValidation.Project(p);

            bool threwInvalidOperation = false;
            try { DeviceLibrary.Create(cockpit, p.equipment, floor, "Second", sha); }
            catch (InvalidOperationException) { threwInvalidOperation = true; }
            Check(threwInvalidOperation, "A second cockpit must be refused.");

            var missingHash = DeviceLibrary.Create(cockpit, new EquipmentDefinition[0], floor, "Cockpit", null);
            Reject(() => DeviceLibrary.Validate(missingHash));

            var invalidHash = DeviceLibrary.Create(cockpit, new EquipmentDefinition[0], floor, "Cockpit", "not-a-hash");
            Reject(() => DeviceLibrary.Validate(invalidHash));

            var wrongId = DeviceLibrary.Create(cockpit, new EquipmentDefinition[0], floor, "Cockpit", sha);
            wrongId.id = "cockpit-02"; wrongId.nodeName = DeviceLibrary.NodeName(wrongId.id);
            Reject(() => DeviceLibrary.Validate(wrongId));

            var nonLibraryCockpit = Sample();
            nonLibraryCockpit.equipment.Add(CockpitChecklist.Definition());
            Reject(() => TrainingValidation.Project(nonLibraryCockpit));
        });

        Test("CockpitStepsSaveWithoutAnEquipmentEntry", () =>
        {
            var p = Sample();
            p.trainings.Add(CockpitTraining.Default());
            TrainingValidation.Project(p);
            var catalogue = new StepCatalogue();
            catalogue.Add(CockpitActions.All);
            TrainingValidation.Training(p.trainings[0], p, catalogue);

            var folder = Path.Combine(temporary, "cockpit-steps-" + Guid.NewGuid().ToString("N"));
            ProjectStore.Save(folder, p, model);
            var opened = ProjectStore.Open(folder);
            Check(opened.equipment.Count == 0 && opened.trainings.Count == 1 && opened.trainings[0].id == CockpitTraining.Id);
        });

        Test("AProjectKeepsItsOwnCopyOfALibraryModel", () =>
        {
            var savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            var dataRoot = Path.Combine(temporary, "library-data-" + Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataRoot);
                var libGlb = Path.Combine(temporary, "library-cockpit-" + Guid.NewGuid().ToString("N") + ".glb");
                WriteGlb(libGlb, "{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}]}");
                var item = LibraryIndex.Add(StudioPaths.Library, libGlb, new LibraryItem
                {
                    equipmentKind = CockpitChecklist.Kind,
                    title = new LocalText { en = "Cockpit", tr = "Kokpit" },
                    mount = DeviceMount.Floor,
                });

                var p = Sample();
                var floor = new DevicePlacement { position = new[] { 0f, 0f, 0f }, yawDegrees = 0f, mount = DevicePlacement.Floor };
                p.equipment.Add(DeviceLibrary.Create(DeviceLibrary.Find(item.equipmentKind), p.equipment, floor, item.title.en, item.sha256));

                var first = Path.Combine(temporary, "library-copy-1-" + Guid.NewGuid().ToString("N"));
                ProjectStore.Save(first, p, model);
                var firstCopy = LocalPaths.Resolve(first, "assets/" + item.sha256 + ".glb");
                Check(File.Exists(firstCopy) && GlbFiles.Sha256(firstCopy) == item.sha256);

                Directory.Delete(StudioPaths.Library, true);
                var reopened = ProjectStore.Open(first);
                Check(reopened.equipment.Single().librarySha256 == item.sha256);

                var second = Path.Combine(temporary, "library-copy-2-" + Guid.NewGuid().ToString("N"));
                ProjectStore.Save(second, reopened, LocalPaths.Resolve(first, reopened.modelFile));
                var secondCopy = LocalPaths.Resolve(second, "assets/" + item.sha256 + ".glb");
                Check(File.Exists(secondCopy) && GlbFiles.Sha256(secondCopy) == item.sha256);

                Reject(() => ProjectStore.DeviceModel(model, item.sha256));
            }
            finally
            {
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
            }
        });
    }
}
