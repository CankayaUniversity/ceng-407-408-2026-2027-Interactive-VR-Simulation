#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class ModelLibraryTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<SceneSession> sessions = new List<SceneSession>();
        readonly List<LoadedScene> scenes = new List<LoadedScene>();
        string folder, savedData;
        bool hasSavedData;

        string NewFolder() => folder = Path.Combine(Path.GetTempPath(), "model-lib-test-" + Guid.NewGuid().ToString("N"));

        void UseTempData(string dataFolder)
        {
            if (!hasSavedData) { savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable); hasSavedData = true; }
            Directory.CreateDirectory(dataFolder);
            Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in sessions) session.Dispose();
            sessions.Clear();
            foreach (var scene in scenes) scene.Dispose();
            scenes.Clear();
            LibraryDevices.Release();
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
            if (hasSavedData) { Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData); hasSavedData = false; savedData = null; }
            if (folder != null && Directory.Exists(folder)) Directory.Delete(folder, true);
            folder = null;
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            return go;
        }

        static void WriteMinimalGlb(string path)
        {
            var bytes = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"byteLength\":4}]}");
            var padded = new byte[(bytes.Length + 3) / 4 * 4];
            for (int i = 0; i < padded.Length; i++) padded[i] = i < bytes.Length ? bytes[i] : (byte)32;
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + padded.Length + 8 + 4));
                writer.Write((uint)padded.Length); writer.Write(0x4E4F534Au); writer.Write(padded); writer.Write(4u); writer.Write(0x004E4942u); writer.Write(0u);
            }
        }

        [Test] public void SceneModelsGroupsPartsLeavesRoomOutCountsAlikeAndFindsAt()
        {
            var root = new GameObject("Room root");
            made.Add(root);
            var floor = Box("Floor", root.transform, Vector3.zero, new Vector3(10f, 0.1f, 10f));
            var shellWall = Box("NR_Wall", root.transform, new Vector3(0, 1.5f, 5f), new Vector3(10f, 3f, 0.2f));
            var computer = Box("Computer", root.transform, new Vector3(-2f, 0.5f, 0f), new Vector3(0.5f, 0.4f, 0.5f));
            var fanring = Box("Computer_fanring.001", root.transform, new Vector3(-2f, 0.6f, 0.1f), new Vector3(0.2f, 0.2f, 0.05f));
            var chair1 = Box("NR_VisitorChair.001", root.transform, new Vector3(1f, 0.4f, 0f), new Vector3(0.5f, 0.8f, 0.5f));
            var chair2 = Box("NR_VisitorChair.002", root.transform, new Vector3(2f, 0.4f, 0f), new Vector3(0.5f, 0.8f, 0.5f));
            var tiny = Box("Dust", root.transform, new Vector3(0f, 0.1f, 0f), new Vector3(0.01f, 0.01f, 0.01f));
            var oxygen = Box("NR_Oxygen", root.transform, new Vector3(3f, 1.2f, 0f), new Vector3(0.2f, 0.4f, 0.2f));

            var scene = new LoadedScene(root, new Bounds(Vector3.zero, new Vector3(10f, 3f, 10f)));
            var project = new TrainingProject { title = "Lab" };
            project.editor.hotspots.Add(new Hotspot { id = "h1", title = "PC", targetNode = "Computer", description = "Workstation PC" });

            var models = SceneModels.List(scene, project);
            Assert.That(models.Count, Is.EqualTo(2));

            var pc = models.FirstOrDefault(m => m.Title == "Computer");
            Assert.That(pc, Is.Not.Null);
            Assert.That(pc.Count, Is.EqualTo(1));
            Assert.That(pc.Parts, Is.EquivalentTo(new[] { computer.transform, fanring.transform }));
            Assert.That(pc.Description?.en, Is.EqualTo("Workstation PC"));

            var chairs = models.FirstOrDefault(m => m.Title == "Visitor chair");
            Assert.That(chairs, Is.Not.Null);
            Assert.That(chairs.Count, Is.EqualTo(2));
            Assert.That(chairs.Everywhere.Count, Is.EqualTo(2));

            Assert.That(SceneModels.At(models, fanring.transform), Is.SameAs(pc));
            Assert.That(SceneModels.At(models, chair2.transform), Is.SameAs(chairs));
            Assert.That(SceneModels.At(models, floor.transform), Is.Null);
            Assert.That(SceneModels.At(models, shellWall.transform), Is.Null);
            Assert.That(SceneModels.At(models, tiny.transform), Is.Null);
            Assert.That(SceneModels.At(models, oxygen.transform), Is.Null);
        }

        [UnityTest] public IEnumerator AddSceneModelFindInLibraryPlaceInOtherProjectSaveAndLoad()
        {
            yield return new EnterPlayMode();
            yield return AddSceneModelFindInLibraryPlaceInOtherProjectSaveAndLoadInPlayMode();
        }

        IEnumerator AddSceneModelFindInLibraryPlaceInOtherProjectSaveAndLoadInPlayMode()
        {
            NewFolder();
            UseTempData(Path.Combine(folder, "data"));

            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var sourceProject = TrainingJson.Clone(catalogue.environments.Single(e => e.environmentId == "nursing-skills-room"));
            TrainingMigration.Upgrade(sourceProject);
            var nursingModel = LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + sourceProject.modelFile);
            LoadedScene sourceScene;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(nursingModel, sourceProject, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                sourceScene = loading.GetAwaiter().GetResult();
            }
            scenes.Add(sourceScene);
            var export = new LibraryExport(() => StudioPaths.Library);
            sessions.Add(SceneSession.Open(new SceneContext { Scene = sourceScene, Project = sourceProject }, new ISceneComponent[] { export }));

            var models = SceneModels.List(sourceScene, sourceProject);
            var chairModel = models.First(m => (m.Title ?? "").IndexOf("chair", StringComparison.OrdinalIgnoreCase) >= 0);
            chairModel.Description = new LocalText { en = "A chair for visitors.", tr = "Ziyaretçi sandalyesi." };
            Assert.That(SceneModels.InLibrary(chairModel, sourceProject, LibraryIndex.Load(StudioPaths.Library)), Is.Null);

            var adding = export.Add(chairModel);
            while (!adding.IsCompleted) yield return null;
            if (adding.IsFaulted) Assert.Fail("export.Add(" + chairModel.Key + ") failed: " + adding.Exception);
            var item = adding.GetAwaiter().GetResult();
            Assert.That(item, Is.Not.Null, "LibraryExport.Add returned null");
            Assert.That(item.equipmentKind, Is.EqualTo(DeviceLibrary.ModelKind));
            Assert.That(item.description?.en, Is.EqualTo("A chair for visitors."));
            Assert.That(item.description?.tr, Is.EqualTo("Ziyaretçi sandalyesi."));
            var found = SceneModels.InLibrary(chairModel, sourceProject, LibraryIndex.Load(StudioPaths.Library));
            Assert.That(found, Is.Not.Null);
            Assert.That(found.id, Is.EqualTo(item.id));

            // Place in another project, save and load that project.
            var projects = Path.Combine(folder, "projects");
            Directory.CreateDirectory(projects);
            var otherDir = Path.Combine(projects, TestCockpitModel.WriteProject(projects, TestCockpitBake.Old));
            var other = ProjectStore.Open(otherDir);
            var libDevice = DeviceLibrary.Find(item.equipmentKind);
            Assert.That(libDevice, Is.Not.Null, "DeviceLibrary.Find returned null for " + item.equipmentKind);
            var placed = DeviceLibrary.Create(libDevice, other.equipment,
                new DevicePlacement { position = new[] { 0f, 0f, 0f }, yawDegrees = 0f, mount = DevicePlacement.Floor },
                item.title.In(PikoLanguage.English), item.sha256);
            other.equipment.Add(placed);
            other.editor.hotspots.Add(new Hotspot
            {
                id = "h-chair", title = placed.title, targetNode = placed.nodeName,
                description = item.description.en, descriptionTr = item.description.tr
            });

            ProjectStore.Save(otherDir, other, LocalPaths.Resolve(otherDir, other.modelFile));
            var reopened = ProjectStore.Open(otherDir);
            Assert.That(reopened.equipment.Any(e => e.kind == DeviceLibrary.ModelKind && e.librarySha256 == item.sha256), Is.True);

            LoadedScene loaded;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var task = LocalSceneLoader.Load(LocalPaths.Resolve(otherDir, reopened.modelFile), reopened, cancellation.Token);
                while (!task.IsCompleted) yield return null;
                loaded = task.GetAwaiter().GetResult();
            }
            scenes.Add(loaded);
            Assert.That(loaded.Nodes.ContainsKey(placed.nodeName), Is.True);
            Assert.That(PracticeTasks.For(DeviceLibrary.ModelKind), Is.Null);
        }

        [Test] public void LibraryIndexKeepsDescriptionAndKind()
        {
            var lib = NewFolder();
            Directory.CreateDirectory(lib);
            var glb = Path.Combine(lib, "bin.glb");
            WriteMinimalGlb(glb);

            var added = LibraryIndex.Add(lib, glb, new LibraryItem
            {
                kind = LibraryIndex.Created,
                equipmentKind = DeviceLibrary.ModelKind,
                title = new LocalText { en = "Waste bin", tr = "Çöp kutusu" },
                description = new LocalText { en = "A white pedal waste bin.", tr = "Beyaz pedallı çöp kutusu." },
                mount = DeviceMount.Floor,
            });
            File.Delete(glb);

            var loaded = LibraryIndex.Load(lib).Single();
            Assert.That(loaded.id, Is.EqualTo(added.id));
            Assert.That(loaded.kind, Is.EqualTo(LibraryIndex.Created));
            Assert.That(loaded.description.en, Is.EqualTo("A white pedal waste bin."));
            Assert.That(loaded.description.tr, Is.EqualTo("Beyaz pedallı çöp kutusu."));
        }

        [Test] public void TrainingValidationChecksPartsBoxesAndDuplicateIds()
        {
            NewFolder();
            Directory.CreateDirectory(folder);
            var glb = Path.Combine(folder, "room.glb");
            WriteMinimalGlb(glb);
            var sha = GlbFiles.Sha256(glb);

            TrainingProject BaseProject() => new TrainingProject
            {
                id = "p1", title = "Room", environmentId = "p1", modelFile = "assets/room.glb", modelSha256 = sha,
                editor = new EditorDocument { environmentId = "p1", modelUrl = "assets/room.glb" },
                parts = new List<ScenePart>()
            };

            var valid = BaseProject();
            valid.parts.Add(new ScenePart
            {
                id = "desk", title = new LocalText { en = "Desk" },
                center = new[] { 0f, 0.5f, 0f }, size = new[] { 1.2f, 0.8f, 0.6f }, yawDegrees = 15f, mount = DeviceMount.Floor
            });
            Assert.DoesNotThrow(() => TrainingValidation.Project(valid));

            var zeroBox = BaseProject();
            zeroBox.parts.Add(new ScenePart
            {
                id = "desk", title = new LocalText { en = "Desk" },
                center = new[] { 0f, 0.5f, 0f }, size = new[] { 0f, 0.8f, 0.6f }
            });
            Assert.Throws<InvalidDataException>(() => TrainingValidation.Project(zeroBox));

            var hugeBox = BaseProject();
            hugeBox.parts.Add(new ScenePart
            {
                id = "desk", title = new LocalText { en = "Desk" },
                center = new[] { 0f, 0.5f, 0f }, size = new[] { 55f, 0.8f, 0.6f }
            });
            Assert.Throws<InvalidDataException>(() => TrainingValidation.Project(hugeBox));

            var dupId = BaseProject();
            dupId.parts.Add(new ScenePart
            {
                id = "desk", title = new LocalText { en = "Desk 1" },
                center = new[] { 0f, 0.5f, 0f }, size = new[] { 1f, 0.8f, 0.6f }
            });
            dupId.parts.Add(new ScenePart
            {
                id = "desk", title = new LocalText { en = "Desk 2" },
                center = new[] { 1f, 0.5f, 0f }, size = new[] { 1f, 0.8f, 0.6f }
            });
            Assert.Throws<InvalidDataException>(() => TrainingValidation.Project(dupId));
        }

        [Test] public void ModelJobApplyParsesResultErrorAndChatter()
        {
            var job = new ModelJob("  A white pedal bin  ", new[] { "photo.png" });
            Assert.That(job.Request, Is.EqualTo("A white pedal bin"));
            Assert.That(job.Open, Is.True);

            // Non-JSON engine chatter is ignored safely.
            Assert.DoesNotThrow(() => job.Apply("BLENDER: building mesh"));
            Assert.That(job.State, Is.EqualTo(ModelJobState.Waiting));

            job.State = ModelJobState.Working;
            job.Apply("{\"type\":\"progress\",\"value\":0.45}");
            job.Apply("{\"type\":\"voice\",\"text\":\"Shaping the lid.\"}");
            job.Apply("{\"type\":\"stage_shot\",\"path\":\"shot1.png\",\"voice\":\"Checking proportions.\"}");
            Assert.That(job.Progress, Is.EqualTo(0.45).Within(0.001));
            Assert.That(job.Rounds, Is.EqualTo(1));
            Assert.That(job.Picture, Is.EqualTo("shot1.png"));
            Assert.That(job.Message, Is.EqualTo("Checking proportions."));

            job.Apply("{\"type\":\"result\",\"mode\":\"model\",\"model\":\"engine-out/bin.glb\",\"preview\":\"engine-out/bin.jpg\",\"title\":{\"en\":\"Pedal bin\",\"tr\":\"Pedallı kova\"},\"description\":{\"en\":\"White bin.\"},\"mount\":\"floor\"}");
            Assert.That(job.ModelFile, Is.EqualTo("engine-out/bin.glb"));
            Assert.That(job.Picture, Is.EqualTo("engine-out/bin.jpg"));
            Assert.That(job.Progress, Is.EqualTo(1.0));
            Assert.That(job.Item.kind, Is.EqualTo(LibraryIndex.Created));
            Assert.That(job.Item.equipmentKind, Is.EqualTo(DeviceLibrary.ModelKind));
            Assert.That(job.Item.mount, Is.EqualTo(DeviceMount.Floor));
            Assert.That(job.Item.title.en, Is.EqualTo("Pedal bin"));
            Assert.That(job.Item.description.en, Is.EqualTo("White bin."));

            var failed = new ModelJob("Chair", null) { State = ModelJobState.Working };
            failed.Apply("{\"type\":\"error\",\"message\":\"Claude timed out\"}");
            Assert.That(failed.State, Is.EqualTo(ModelJobState.Failed));
            Assert.That(failed.Message, Is.EqualTo("Claude timed out"));
            Assert.That(failed.Open, Is.False);

            var crashed = new ModelJob("Lamp", null) { State = ModelJobState.Working };
            crashed.Exited(2);
            Assert.That(crashed.State, Is.EqualTo(ModelJobState.Failed));
            Assert.That(crashed.Message, Does.Contain("code 2"));
        }

        [Test] public void ModelJobsFakeRunnerOrdersCancelsFailsAndAddsToLibrary()
        {
            var dataDir = NewFolder();
            UseTempData(dataDir);
            var lib = StudioPaths.Library;
            Directory.CreateDirectory(lib);
            var glb = Path.Combine(lib, "stool.glb");
            WriteMinimalGlb(glb);

            var runs = new List<(string Args, ConcurrentQueue<string> Lines, ConcurrentQueue<int> Exits)>();
            var ready = new List<ModelJob>();
            using (var jobs = new ModelJobs((args, lines, exits) => { runs.Add((args, lines, exits)); return null; }, _ => { }, () => PikoLanguage.English, () => lib))
            {
                jobs.Ready += ready.Add;

                var j1 = jobs.Add("First model", null);
                var j2 = jobs.Add("Second model", null);
                var j3 = jobs.Add("Third model", null);

                // Newest first in Jobs; oldest starts first, one at a time.
                Assert.That(jobs.Jobs, Is.EqualTo(new[] { j3, j2, j1 }));
                Assert.That(j1.State, Is.EqualTo(ModelJobState.Working));
                Assert.That(j2.State, Is.EqualTo(ModelJobState.Waiting));
                Assert.That(j3.State, Is.EqualTo(ModelJobState.Waiting));
                Assert.That(runs.Count, Is.EqualTo(1));

                // Cancel a waiting job; working job continues.
                jobs.Cancel(j2);
                Assert.That(j2.State, Is.EqualTo(ModelJobState.Cancelled));
                Assert.That(j1.State, Is.EqualTo(ModelJobState.Working));
                Assert.That(runs.Count, Is.EqualTo(1));

                // Cancel the working job; next waiting job starts.
                jobs.Cancel(j1);
                Assert.That(j1.State, Is.EqualTo(ModelJobState.Cancelled));
                Assert.That(j3.State, Is.EqualTo(ModelJobState.Working));
                Assert.That(runs.Count, Is.EqualTo(2));

                // Failure on j3 advances to j4.
                var j4 = jobs.Add("Fourth model", null);
                Assert.That(j4.State, Is.EqualTo(ModelJobState.Waiting));
                runs[1].Lines.Enqueue("{\"type\":\"error\",\"message\":\"No GPU\"}");
                runs[1].Exits.Enqueue(1);
                jobs.Update();
                Assert.That(j3.State, Is.EqualTo(ModelJobState.Failed));
                Assert.That(j3.Message, Is.EqualTo("No GPU"));
                Assert.That(j4.State, Is.EqualTo(ModelJobState.Working));
                Assert.That(runs.Count, Is.EqualTo(3));

                // Completion on j4 writes to the library and raises Ready.
                runs[2].Lines.Enqueue("{\"type\":\"result\",\"mode\":\"model\",\"model\":" + TrainingJson.Write(glb) + ",\"title\":{\"en\":\"Lab stool\"},\"description\":{\"en\":\"Steel stool.\"},\"mount\":\"floor\"}");
                runs[2].Exits.Enqueue(0);
                jobs.Update();
                Assert.That(j4.State, Is.EqualTo(ModelJobState.Done));
                Assert.That(ready, Is.EqualTo(new[] { j4 }));
                Assert.That(LibraryIndex.Load(lib).Any(i => i.sha256 == j4.Item.sha256 && i.kind == LibraryIndex.Created), Is.True);

                jobs.Dismiss(j1);
                Assert.That(jobs.Jobs.Contains(j1), Is.False);
            }
        }
    }
}
#endif
