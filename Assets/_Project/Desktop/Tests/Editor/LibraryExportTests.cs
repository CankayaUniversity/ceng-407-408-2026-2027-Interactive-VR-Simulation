#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class LibraryExportTests
    {
        [Serializable] sealed class GlbDocument { public List<GlbNode> nodes; }
        [Serializable] sealed class GlbNode { public string name; }

        readonly List<GameObject> made = new List<GameObject>();
        readonly List<SceneSession> sessions = new List<SceneSession>();
        readonly List<LoadedScene> scenes = new List<LoadedScene>();
        string folder, savedData;
        bool hasSavedData;

        string NewFolder() => folder = Path.Combine(Path.GetTempPath(), "library-export-" + Guid.NewGuid().ToString("N"));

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
            foreach (var item in made) if (item != null) Object.DestroyImmediate(item);
            made.Clear();
            if (hasSavedData) { Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData); hasSavedData = false; savedData = null; }
            if (folder != null && Directory.Exists(folder)) Directory.Delete(folder, true);
            folder = null;
        }

        (LoadedScene Scene, LibraryExport Export) OpenPlain(string libraryFolder, Func<IReadOnlyList<GameObject>, string, Task<bool>> writer, params GameObject[] nodes)
        {
            var root = new GameObject("Export test root");
            made.Add(root);
            foreach (var node in nodes) node.transform.SetParent(root.transform, false);
            // Its root goes with `made`: LoadedScene.Dispose is for play mode.
            var scene = new LoadedScene(root, new Bounds());
            var export = new LibraryExport(() => libraryFolder, writer);
            sessions.Add(SceneSession.Open(new SceneContext { Scene = scene, Project = new TrainingProject { title = "Plain" } }, new ISceneComponent[] { export }));
            return (scene, export);
        }

        static void WriteGlb(string file, string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            var padded = new byte[(bytes.Length + 3) / 4 * 4];
            for (int i = 0; i < padded.Length; i++) padded[i] = i < bytes.Length ? bytes[i] : (byte)32;
            using (var writer = new BinaryWriter(File.Create(file)))
            {
                writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + padded.Length + 8 + 4));
                writer.Write((uint)padded.Length); writer.Write(0x4E4F534Au); writer.Write(padded); writer.Write(4u); writer.Write(0x004E4942u); writer.Write(0u);
            }
        }

        static List<string> ReadGlbNodeNames(string glbPath)
        {
            using (var stream = File.OpenRead(glbPath))
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                reader.ReadUInt32(); reader.ReadUInt32(); reader.ReadUInt32();
                uint jsonLength = reader.ReadUInt32();
                uint chunkType = reader.ReadUInt32();
                Assert.That(chunkType, Is.EqualTo(0x4E4F534Au));
                var json = Encoding.UTF8.GetString(reader.ReadBytes((int)jsonLength)).TrimEnd(' ', '\0');
                return TrainingJson.Read<GlbDocument>(json).nodes.Select(n => n.name).ToList();
            }
        }

        // In play mode. A test enters it first and goes on in a nested enumerator: entering reloads the code, and what a
        // lambda captured before is lost.
        IEnumerator OpenTestCockpit(Action<LoadedScene, LibraryExport, string> onReady)
        {
            NewFolder();
            var projects = Path.Combine(folder, "projects");
            var library = Path.Combine(folder, "library");
            Directory.CreateDirectory(projects);
            var projectFolder = Path.Combine(projects, TestCockpitModel.WriteProject(projects, TestCockpitBake.New));
            var project = ProjectStore.Open(projectFolder);
            LoadedScene scene;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(LocalPaths.Resolve(projectFolder, project.modelFile), project, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                scene = loading.GetAwaiter().GetResult();
            }
            scenes.Add(scene);
            var export = new LibraryExport(() => library);
            sessions.Add(SceneSession.Open(new SceneContext { Scene = scene, Project = project }, new ISceneComponent[] { export }));
            onReady(scene, export, library);
        }

        [Test] public void ExportRefusesUnrecognized()
        {
            var lib = NewFolder();
            Directory.CreateDirectory(lib);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Cube";
            var (_, export) = OpenPlain(lib, null, cube);
            var spot = new Hotspot { id = "h1", title = "Cube", targetNode = "Cube" };

            Assert.That(export.CanAdd(spot, out var kind), Is.False);
            Assert.That(kind, Is.Null);
            Assert.Throws<InvalidOperationException>(() => export.Add(spot).GetAwaiter().GetResult());
            Assert.That(Directory.GetFiles(lib), Is.Empty);
        }

        [Test] public void ExportRefusesOversized()
        {
            var lib = NewFolder();
            Directory.CreateDirectory(lib);
            var bed = new GameObject("NR_Bed");
            var (_, export) = OpenPlain(lib, (_, path) =>
            {
                WriteGlb(path, "{\"asset\":{\"version\":\"2.0\"},\"nodes\":[" + string.Join(",", Enumerable.Repeat("{}", 20001)) + "]}");
                return Task.FromResult(true);
            }, bed);
            var spot = new Hotspot { id = "h1", title = "Bed", targetNode = "NR_Bed" };

            Assert.That(export.CanAdd(spot, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo("bed"));
            Assert.Throws<InvalidDataException>(() => export.Add(spot).GetAwaiter().GetResult());
            Assert.That(Directory.GetFiles(lib, "*.glb"), Is.Empty);
            Assert.That(File.Exists(Path.Combine(lib, "library.json")), Is.False);
        }

        [UnityTest] public IEnumerator ExportedCockpitIsRecognized()
        {
            yield return new EnterPlayMode();
            yield return ExportedCockpitIsRecognizedInPlayMode();
        }

        IEnumerator ExportedCockpitIsRecognizedInPlayMode()
        {
            LoadedScene cockpit = null;
            LibraryExport export = null;
            string library = null;
            yield return OpenTestCockpit((s, e, l) => { cockpit = s; export = e; library = l; });

            var spot = new Hotspot { id = "c1", title = "Throttle", targetNode = "Throttle" };
            Assert.That(export.CanAdd(spot, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo("cockpit"));
            var adding = export.Add(spot);
            while (!adding.IsCompleted) yield return null;
            var item = adding.GetAwaiter().GetResult();
            Assert.That(item.equipmentKind, Is.EqualTo("cockpit"));
            Assert.That(item.mount, Is.EqualTo(DeviceMount.Floor));
            Assert.That(item.title.en, Is.EqualTo("Cockpit"));
            Assert.That(item.title.tr, Is.EqualTo("Kokpit"));

            var glb = LibraryIndex.FileOf(library, item.sha256);
            var exportedProject = new TrainingProject
            {
                id = "exported", title = "Exported", environmentId = "exported", modelFile = item.file, modelSha256 = item.sha256,
                editor = new EditorDocument { environmentId = "exported", modelUrl = item.file }
            };
            LoadedScene loaded;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(glb, exportedProject, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                loaded = loading.GetAwaiter().GetResult();
            }
            scenes.Add(loaded);
            Assert.That(ContentPacks.All.Single(p => p.Id == "cockpit").AppliesTo(loaded), Is.True);
        }

        [UnityTest] public IEnumerator FuelSelectorExportsWholeCockpit()
        {
            yield return new EnterPlayMode();
            yield return FuelSelectorExportsWholeCockpitInPlayMode();
        }

        IEnumerator FuelSelectorExportsWholeCockpitInPlayMode()
        {
            LoadedScene cockpit = null;
            LibraryExport export = null;
            string library = null;
            yield return OpenTestCockpit((s, e, l) => { cockpit = s; export = e; library = l; });

            // Like a point of a generated scene: a place, no part name.
            var fuel = cockpit.Nodes["FuelSelector"].GetComponentInChildren<Renderer>().bounds.center;
            var spot = new Hotspot { id = "fuel", title = "Fuel selector", position = Coordinates.ToSource(cockpit.Root.transform.InverseTransformPoint(fuel)) };
            Assert.That(export.CanAdd(spot, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo("cockpit"));
            var adding = export.Add(spot);
            while (!adding.IsCompleted) yield return null;
            var item = adding.GetAwaiter().GetResult();

            var nodeNames = new HashSet<string>(ReadGlbNodeNames(LibraryIndex.FileOf(library, item.sha256)), StringComparer.Ordinal);
            foreach (var root in cockpit.Cockpit.AircraftRoots)
                Assert.That(nodeNames, Does.Contain(root.name), root.name);
            foreach (var scenery in new[] { "Airfield", "Hangar", "HorizonHaze_far.001", "RunwayMark" })
                Assert.That(nodeNames, Does.Not.Contain(scenery), scenery);
            Assert.That(nodeNames.Any(n => n.StartsWith("Dial face (", StringComparison.Ordinal)), Is.False);
        }

        [Test] public void ABuiltInCodeDeviceAndALibraryDeviceAreRefused()
        {
            var lib = NewFolder();
            Directory.CreateDirectory(lib);
            var oxygen = new GameObject("NR_Oxygen");
            new GameObject("NR_Oxygen_Tube").transform.SetParent(oxygen.transform, false);
            var libraryPump = new GameObject("LIB_pump-02");
            libraryPump.AddComponent<LibraryDeviceMarker>();
            var innerPump = new GameObject("NR_Pump");
            innerPump.transform.SetParent(libraryPump.transform, false);
            var strayFuel = new GameObject("FuelSelector");

            var (scene, export) = OpenPlain(lib, null, oxygen, libraryPump, strayFuel);
            Assert.That(export.CanAdd(new Hotspot { targetNode = "NR_Oxygen" }, out _), Is.False);
            Assert.That(export.CanAdd(new Hotspot { targetNode = "NR_Oxygen_Tube" }, out _), Is.False);
            Assert.That(export.CanAdd(new Hotspot { targetNode = "LIB_pump-02" }, out _), Is.False);
            scene.AddNode(innerPump.transform);
            Assert.That(export.CanAdd(new Hotspot { targetNode = "NR_Pump" }, out _), Is.False);
            Assert.That(export.CanAdd(new Hotspot { targetNode = "FuelSelector" }, out _), Is.False);

            var nursingItems = ContentPacks.All.Single(p => p.Id == "nursing").Items.ToList();
            Assert.That(nursingItems.Count, Is.EqualTo(DeviceLibrary.All.Count));
            Assert.That(nursingItems.All(i => i.kind == "builtin" && i.id == i.equipmentKind && i.title?.en != null), Is.True);
        }

        [UnityTest] public IEnumerator ExportedBedHasActions()
        {
            yield return new EnterPlayMode();
            NewFolder();
            UseTempData(Path.Combine(folder, "data"));

            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var nursing = TrainingJson.Clone(catalogue.environments.Single(e => e.environmentId == "nursing-skills-room"));
            TrainingMigration.Upgrade(nursing);
            var nursingModel = LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + nursing.modelFile);
            LoadedScene nursingScene;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(nursingModel, nursing, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                nursingScene = loading.GetAwaiter().GetResult();
            }
            scenes.Add(nursingScene);
            var export = new LibraryExport(() => StudioPaths.Library);
            sessions.Add(SceneSession.Open(new SceneContext { Scene = nursingScene, Project = nursing }, new ISceneComponent[] { export }));
            var bedSpot = nursing.editor.hotspots.First(h => h.targetNode != null && h.targetNode.StartsWith("NR_Bed", StringComparison.Ordinal));
            Assert.That(export.CanAdd(bedSpot, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo("bed"));
            var adding = export.Add(bedSpot);
            while (!adding.IsCompleted) yield return null;
            var bedItem = adding.GetAwaiter().GetResult();

            var projects = Path.Combine(folder, "projects");
            Directory.CreateDirectory(projects);
            var oldFolder = Path.Combine(projects, TestCockpitModel.WriteProject(projects, TestCockpitBake.Old));
            var oldProject = ProjectStore.Open(oldFolder);
            var bed = DeviceLibrary.Create(DeviceLibrary.Find(bedItem.equipmentKind), oldProject.equipment,
                new DevicePlacement { position = new[] { 0f, 0f, 0f }, yawDegrees = 0f, mount = DevicePlacement.Floor },
                bedItem.title.In(PikoLanguage.English), bedItem.sha256);
            oldProject.equipment.Add(bed);
            oldProject.trainings.Add(new Training
            {
                id = "bed-45",
                title = new LocalText { en = "Raise backrest" },
                steps = new List<TrainingStep>
                {
                    new TrainingStep { id = "s1", kind = StepKinds.Device, target = bed.id, action = BedTask.Backrest, value = 45 }
                }
            });
            ProjectStore.Save(oldFolder, oldProject, LocalPaths.Resolve(oldFolder, oldProject.modelFile));
            oldProject = ProjectStore.Open(oldFolder);

            LoadedScene loadedOld;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(LocalPaths.Resolve(oldFolder, oldProject.modelFile), oldProject, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                loadedOld = loading.GetAwaiter().GetResult();
            }
            scenes.Add(loadedOld);
            var runner = new TrainingRunner();
            sessions.Add(SceneSession.Open(new SceneContext { Scene = loadedOld, Project = oldProject }, new ISceneComponent[] { runner }));
            runner.Start("bed-45", TrainingMode.Training);
            while (!runner.Run.Finished)
                Assert.That(loadedOld.Equipment.Session.Execute(bed.id, EquipmentAction.RaiseBackrest, out _), Is.True);
            Assert.That(loadedOld.Equipment.Session.Read(bed.id).BackrestDegrees, Is.EqualTo(45));
        }

        [UnityTest] public IEnumerator APlacedCockpitFollowsItsDevice()
        {
            yield return new EnterPlayMode();
            yield return APlacedCockpitFollowsItsDeviceInPlayMode();
        }

        IEnumerator APlacedCockpitFollowsItsDeviceInPlayMode()
        {
            LoadedScene cockpit = null;
            LibraryExport export = null;
            yield return OpenTestCockpit((s, e, _) => { cockpit = s; export = e; });
            UseTempData(Path.Combine(folder, "data"));

            var adding = export.Add(new Hotspot { id = "c1", title = "Throttle", targetNode = "Throttle" });
            while (!adding.IsCompleted) yield return null;
            var item = adding.GetAwaiter().GetResult();
            var registered = LibraryIndex.Add(StudioPaths.Library, Path.Combine(folder, "library", item.file), item);

            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var nursing = TrainingJson.Clone(catalogue.environments.Single(e => e.environmentId == "nursing-skills-room"));
            TrainingMigration.Upgrade(nursing);
            var nursingModel = LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + nursing.modelFile);
            var placed = DeviceLibrary.Create(DeviceLibrary.Find(registered.equipmentKind), nursing.equipment,
                new DevicePlacement { position = new[] { 0f, 0f, 0f }, yawDegrees = 0f, mount = DevicePlacement.Floor },
                registered.title.In(PikoLanguage.English), registered.sha256);
            nursing.equipment.Add(placed);

            LoadedScene loaded;
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(nursingModel, nursing, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                loaded = loading.GetAwaiter().GetResult();
            }
            scenes.Add(loaded);
            var runner = new TrainingRunner();
            sessions.Add(SceneSession.Open(new SceneContext { Scene = loaded, Project = nursing }, new ISceneComponent[] { runner }));

            Assert.That(loaded.Cockpit, Is.Not.Null);
            Assert.That(runner.Trainings.Any(t => t.id == CockpitTraining.Id), Is.True);
            runner.Start(CockpitTraining.Id, TrainingMode.Training);
            Assert.That(loaded.Cockpit.Session.Execute(CockpitChecklist.EquipmentId, CockpitChecklist.Steps[0].Action, out _), Is.True);
            Assert.That(runner.IsDone(runner.Training.steps[0]), Is.True);

            var device = loaded.Nodes[placed.nodeName];
            var pivot = device.position;
            var forwardBefore = loaded.Cockpit.Forward;
            var eyeBefore = loaded.Cockpit.Eye;
            var turn = Quaternion.Euler(0, 90f, 0);
            var move = new Vector3(2f, 0f, 0f);
            device.rotation = turn * device.rotation;
            device.position = pivot + move;

            Assert.That(Vector3.Distance(loaded.Cockpit.Forward, turn * forwardBefore), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(loaded.Cockpit.Eye, pivot + move + turn * (eyeBefore - pivot)), Is.LessThan(0.01f));
        }

        [UnityTest] public IEnumerator APlacedCockpitHidesTheRoomForItsFlight()
        {
            yield return new EnterPlayMode();
            var sceneRoot = new GameObject("Room root");
            made.Add(sceneRoot);
            var sibling = new GameObject("Bed");
            sibling.transform.SetParent(sceneRoot.transform, false);
            var inactiveSibling = new GameObject("Hidden prop");
            inactiveSibling.SetActive(false);
            inactiveSibling.transform.SetParent(sceneRoot.transform, false);

            var device = new GameObject("LIB_cockpit");
            device.transform.SetParent(sceneRoot.transform, false);
            var marker = device.AddComponent<LibraryDeviceMarker>();
            marker.Item = DeviceLibrary.Find(CockpitChecklist.Kind);
            // glTFast puts a model with several root nodes under one "Scene" node.
            var model = new GameObject("Scene").transform;
            model.SetParent(device.transform, false);
            foreach (var name in CockpitRecognition.RequiredRoots)
                new GameObject(name).transform.SetParent(model, false);
            new GameObject("Airspeed_needle0").transform.SetParent(model.Find("Airspeed"), false);
            var yoke = model.Find("Yoke_Left").gameObject;
            yoke.AddComponent<MeshFilter>();
            yoke.AddComponent<MeshRenderer>();

            var loaded = new LoadedScene(sceneRoot, new Bounds());
            var rig = CockpitRig.TryCreate(loaded);
            Assert.That(rig, Is.Not.Null);

            var cameraGo = new GameObject("Flight camera");
            made.Add(cameraGo);
            var flight = new CockpitFlight(rig, cameraGo.AddComponent<Camera>());
            flight.Begin(hideOthers: true);
            Assert.That(sibling.activeSelf, Is.False);
            Assert.That(inactiveSibling.activeSelf, Is.False);
            Assert.That(device.activeSelf, Is.True);

            flight.End();
            Assert.That(sibling.activeSelf, Is.True);
            Assert.That(inactiveSibling.activeSelf, Is.False);
        }
    }
}
#endif
