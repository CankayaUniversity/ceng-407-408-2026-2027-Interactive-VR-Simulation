#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class ItemPickerTests
    {
        InputGateTestWindow window;
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<SceneSession> sessions = new List<SceneSession>();
        string tempFolder, savedData;
        bool hasSavedData;

        [SetUp] public void SetUp()
        {
            window = ScriptableObject.CreateInstance<InputGateTestWindow>();
            window.ShowUtility();
            window.position = new Rect(50, 50, 1280, 800);
        }

        [TearDown] public void TearDown()
        {
            foreach (var session in sessions) session.Dispose();
            sessions.Clear();
            foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
            if (window != null) window.Close();
            if (hasSavedData) { Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData); hasSavedData = false; savedData = null; }
            if (tempFolder != null && Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            tempFolder = null;
        }

        void UseTempData(string dataFolder)
        {
            if (!hasSavedData) { savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable); hasSavedData = true; }
            Directory.CreateDirectory(dataFolder);
            Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
        }

        string NewTempFolder() => tempFolder = Path.Combine(Path.GetTempPath(), "picker-test-" + Guid.NewGuid().ToString("N"));

        static void WriteMinimalGlb(string path, string tag = "default")
        {
            var bytes = Encoding.UTF8.GetBytes("{\"asset\":{\"version\":\"2.0\",\"generator\":" + TrainingJson.Write(tag) + "},\"buffers\":[{\"byteLength\":4}]}");
            var padded = new byte[(bytes.Length + 3) / 4 * 4];
            for (int i = 0; i < padded.Length; i++) padded[i] = i < bytes.Length ? bytes[i] : (byte)32;
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)(12 + 8 + padded.Length + 8 + 4));
                writer.Write((uint)padded.Length); writer.Write(0x4E4F534Au); writer.Write(padded); writer.Write(4u); writer.Write(0x004E4942u); writer.Write(0u);
            }
        }

        (ItemPicker Picker, SceneSession Session) OpenSession(TrainingProject project, string libraryFolder = null,
            Func<string> limit = null, Action<string, string, Action> confirm = null, TrainingRunner runner = null,
            Func<IReadOnlyList<SceneModel>> sceneModels = null, Func<SceneModel, Task<LibraryItem>> addToLibrary = null,
            Func<ModelJobs> modelJobs = null, Func<EngineState> engineState = null, Func<string> pickPhoto = null,
            Func<string, IReadOnlyList<string>, ModelJob> makeModel = null, Action<string> message = null)
        {
            var root = new GameObject("Picker test root");
            made.Add(root);
            var scene = new LoadedScene(root, new Bounds());
            var picker = new ItemPicker(runner, () => PikoLanguage.English, () => libraryFolder ?? NewTempFolder(), limit, confirm,
                message, null, null, sceneModels, addToLibrary, modelJobs, engineState, pickPhoto, makeModel);
            var session = SceneSession.Open(new SceneContext { Scene = scene, Project = project }, new ISceneComponent[] { picker });
            sessions.Add(session);
            return (picker, session);
        }

        static void Submit(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        [Test] public void PlacingShowsDevicesAndModels()
        {
            var lib = NewTempFolder();
            Directory.CreateDirectory(lib);
            var glb = Path.Combine(lib, "cockpit.glb");
            WriteMinimalGlb(glb);
            var modelItem = LibraryIndex.Add(lib, glb, new LibraryItem
            {
                equipmentKind = "cockpit",
                sourceScene = "Pist 27",
                title = new LocalText { en = "Boeing 737 cockpit" },
                mount = DeviceMount.Floor,
            });
            File.Delete(glb);

            var project = new TrainingProject();
            project.equipment.Add(new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Bed", nodeName = "NR_Bed" });
            string limitMessage = null;
            string confirmTitle = null;
            var (picker, _) = OpenSession(project, lib, () => limitMessage, (title, _, accepted) => { confirmTitle = title; accepted(); });

            var picked = new List<PickerChoice>();
            var host = window.rootVisualElement;
            picker.Open(host, "Library", new[] { PickerSection.Devices, PickerSection.Models }, picked.Add);

            var deviceButtons = host.Query<Button>().ToList().Where(b => b.name != null && b.name.StartsWith("library-") && !b.name.StartsWith("library-item-")).ToList();
            Assert.That(deviceButtons.Count, Is.EqualTo(8));
            Assert.That(host.Q<Button>("library-bed").Query<Label>().ToList().Any(l => l.text == "1 in this room"), Is.True);

            var search = host.Q<TextField>("picker-search");
            search.value = "PUMP";
            var filteredDevices = host.Query<Button>().ToList().Where(b => b.name != null && b.name.StartsWith("library-") && !b.name.StartsWith("library-item-") && UiTestHelpers.IsShown(b)).ToList();
            Assert.That(filteredDevices.Select(b => b.name), Is.EqualTo(new[] { "library-pump" }));

            search.value = "";
            Submit(host.Q<Button>("picker-tab-models"));
            var modelCard = host.Q<Button>("library-item-" + modelItem.id);
            Assert.That(modelCard, Is.Not.Null);
            Assert.That(modelCard.Query<Label>().ToList().Any(l => l.text == "From Pist 27"), Is.True);

            search.value = "none-match";
            Assert.That(host.Q<Button>("library-item-" + modelItem.id), Is.Null);
            search.value = "737";
            modelCard = host.Q<Button>("library-item-" + modelItem.id);
            Assert.That(modelCard, Is.Not.Null);

            Submit(modelCard);
            Assert.That(picked.Count, Is.EqualTo(1));
            Assert.That(picked[0].Section, Is.EqualTo(PickerSection.Models));
            Assert.That(picked[0].Item.id, Is.EqualTo(modelItem.id));
            Assert.That(picker.IsOpen, Is.True);
            Assert.That(modelCard.ClassListContains("is-selected"), Is.True);

            Submit(host.Q<Button>("remove-library-item-" + modelItem.id));
            Assert.That(confirmTitle, Is.EqualTo("Remove from the library?"));
            Assert.That(LibraryIndex.Load(lib), Is.Empty);
            Assert.That(host.Query<Label>().ToList().Any(l => l.text.Contains("Nothing here yet.")), Is.True);

            search.value = "";
            limitMessage = "A project can hold up to 64 devices.";
            Submit(host.Q<Button>("picker-tab-devices"));
            Assert.That(host.Q<Label>(className: "picker-limit")?.text, Is.EqualTo(limitMessage));
            Assert.That(host.Q<Button>("library-bed").enabledSelf, Is.False);
        }

        [Test] public void AddStepShowsStepsWithTargets()
        {
            var project = new TrainingProject();
            project.equipment.Add(new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Adjustable patient bed", nodeName = "NR_Bed" });
            project.editor.hotspots.Add(new Hotspot { id = "p1", title = "Bed controls" });
            project.editor.hotspots.Add(new Hotspot { id = "p2", title = "Patient monitor" });
            var (picker, _) = OpenSession(project);

            var picked = new List<PickerChoice>();
            var host = window.rootVisualElement;
            picker.Open(host, "Add a step", new[] { PickerSection.Steps }, picked.Add);

            var bedBtn = host.Q<Button>("picker-device-bed-01");
            var point1Btn = host.Q<Button>("picker-point-p1");
            Assert.That(UiTestHelpers.IsShown(bedBtn), Is.True);
            Assert.That(UiTestHelpers.IsShown(point1Btn), Is.False);

            Submit(bedBtn);
            Assert.That(picked.Last().Section, Is.EqualTo(PickerSection.Steps));
            Assert.That(picked.Last().StepKind, Is.EqualTo(StepKinds.Device));
            Assert.That(picked.Last().TargetId, Is.EqualTo("bed-01"));

            Submit(host.Q<Button>("picker-step-visit"));
            Assert.That(UiTestHelpers.IsShown(bedBtn), Is.False);
            Assert.That(UiTestHelpers.IsShown(point1Btn), Is.True);
            Assert.That(UiTestHelpers.IsShown(host.Q<Button>("picker-point-p2")), Is.True);

            Submit(point1Btn);
            Assert.That(picked.Last().StepKind, Is.EqualTo(StepKinds.Visit));
            Assert.That(picked.Last().TargetId, Is.EqualTo("p1"));

            Submit(host.Q<Button>("picker-step-say"));
            Assert.That(picked.Last().StepKind, Is.EqualTo(StepKinds.Say));

            Submit(host.Q<Button>("picker-step-question"));
            Assert.That(picked.Last().StepKind, Is.EqualTo(StepKinds.Question));
        }

        [Test] public void OnlyOnePickerOpen()
        {
            var project = new TrainingProject();
            var runner = new TrainingRunner();
            var root = new GameObject("Picker single test");
            made.Add(root);
            var picker = new ItemPicker(runner, () => PikoLanguage.English, () => NewTempFolder());
            sessions.Add(SceneSession.Open(new SceneContext { Scene = new LoadedScene(root, new Bounds()), Project = project },
                new ISceneComponent[] { runner, picker }));

            int closed = 0;
            picker.Closed += () => closed++;
            var host = window.rootVisualElement;
            picker.Open(host, "Library", new[] { PickerSection.Devices, PickerSection.Models }, _ => { });
            Assert.That(host.Query(className: "item-picker").ToList().Count, Is.EqualTo(1));
            Assert.That(host.Q<Button>("library-bed"), Is.Not.Null);

            picker.Open(host, "Trainings", new[] { PickerSection.Trainings }, _ => { });
            Assert.That(closed, Is.Zero);
            Assert.That(picker.IsOpen, Is.True);
            Assert.That(host.Query(className: "item-picker").ToList().Count, Is.EqualTo(1));
            Assert.That(host.Q<Label>(className: "picker-title").text, Is.EqualTo("Trainings"));
            Assert.That(host.Q<Button>("library-bed"), Is.Null);
        }

        [Test] public void EscapeCloses()
        {
            var (picker, _) = OpenSession(new TrainingProject());
            int closed = 0;
            picker.Closed += () => closed++;
            var host = window.rootVisualElement;
            picker.Open(host, "Library", new[] { PickerSection.Devices, PickerSection.Models }, _ => { });
            Assert.That(picker.IsOpen, Is.True);

            var search = host.Q<TextField>("picker-search");
            search.Focus();
            using (var evt = KeyDownEvent.GetPooled('\0', KeyCode.Escape, EventModifiers.None))
                search.SendEvent(evt);

            Assert.That(picker.IsOpen, Is.False);
            Assert.That(closed, Is.EqualTo(1));
            Assert.That(host.Q(className: "item-picker"), Is.Null);
        }

        [Test] public void NoOtherAddMenusRemain()
        {
            var runtime = Path.Combine(Application.dataPath, "_Project", "Desktop", "Runtime");
            var dropdownHits = Directory.GetFiles(runtime, "*.cs", SearchOption.AllDirectories)
                .Where(file => File.ReadAllText(file).Contains("GenericDropdownMenu"))
                .Select(Path.GetFileName)
                .ToList();
            Assert.That(dropdownHits, Is.EquivalentTo(new[] { "DesktopScenePreview.cs", "DesktopTrainingEditorHost.cs", "TrainingEditor.cs" }));

            var gridHits = Directory.GetFiles(runtime, "*.*", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Path.Combine(Application.dataPath, "_Project", "Desktop", "Resources"), "*.uss", SearchOption.AllDirectories))
                .Where(file => File.ReadAllText(file).Contains("library-grid"))
                .ToList();
            Assert.That(gridHits, Is.Empty, string.Join(", ", gridHits));
        }

        [UnityTest] public IEnumerator LibraryTabsOpenDefaultRememberLastTabAndShowSceneAndLibraryStates()
        {
            var lib = NewTempFolder();
            Directory.CreateDirectory(lib);
            var glb = Path.Combine(lib, "created.glb");
            WriteMinimalGlb(glb);
            var created = LibraryIndex.Add(lib, glb, new LibraryItem
            {
                kind = LibraryIndex.Created,
                equipmentKind = DeviceLibrary.ModelKind,
                title = new LocalText { en = "Pedal bin" },
                mount = DeviceMount.Floor,
            });
            File.Delete(glb);

            var chair = new SceneModel { Key = "Chair.001", Title = "Chair", Count = 3 };
            var desk = new SceneModel { Key = "Desk", Title = "Desk", Count = 1 };
            var models = new List<SceneModel> { chair, desk };
            var project = new TrainingProject { title = "Nursing" };
            string errorShown = null;
            var tcs = new TaskCompletionSource<LibraryItem>();
            bool failAdd = false;

            var (picker, _) = OpenSession(project, lib,
                sceneModels: () => models,
                addToLibrary: m =>
                {
                    if (failAdd) return Task.FromException<LibraryItem>(new InvalidOperationException("Export failed"));
                    if (m == chair) return tcs.Task;
                    var tmp = Path.Combine(lib, m.Key + ".glb");
                    WriteMinimalGlb(tmp);
                    var added = LibraryIndex.Add(lib, tmp, new LibraryItem
                    {
                        equipmentKind = DeviceLibrary.ModelKind,
                        sourceScene = project.title,
                        sourceNode = m.Key,
                        title = new LocalText { en = m.Title },
                    });
                    File.Delete(tmp);
                    return Task.FromResult(added);
                },
                message: msg => errorShown = msg);

            var host = window.rootVisualElement;
            var picked = new List<PickerChoice>();
            var librarySections = new[] { PickerSection.Scene, PickerSection.Models, PickerSection.Devices, PickerSection.Create };
            picker.Open(host, "Library", librarySections, picked.Add);

            Assert.That(host.Q<Button>("picker-tab-scene").ClassListContains("is-selected"), Is.True);
            var chairCard = host.Q<Button>("scene-model-Chair.001");
            Assert.That(chairCard.Query<Label>().ToList().Any(l => l.text == "3 in this scene"), Is.True);
            Assert.That(host.Q<Button>("scene-model-Desk").Query<Label>().ToList().Any(l => l.text.Contains("in this scene")), Is.False);

            Submit(chairCard);
            Assert.That(picked.Count, Is.EqualTo(1));
            Assert.That(picked[0].Section, Is.EqualTo(PickerSection.Scene));
            Assert.That(picked[0].Model, Is.SameAs(chair));
            Assert.That(chairCard.ClassListContains("is-selected"), Is.True);

            var addChair = host.Q<Button>("add-scene-model-Chair.001");
            Assert.That(addChair.text, Is.EqualTo("Add to library"));
            Submit(addChair);
            Assert.That(addChair.text, Is.EqualTo("Adding…"));
            Assert.That(addChair.enabledSelf, Is.False);

            var chairGlb = Path.Combine(lib, "chair.glb");
            WriteMinimalGlb(chairGlb, "chair");
            var chairItem = LibraryIndex.Add(lib, chairGlb, new LibraryItem
            {
                equipmentKind = DeviceLibrary.ModelKind,
                sourceScene = project.title,
                sourceNode = "Chair.001",
                title = new LocalText { en = "Chair" },
            });
            File.Delete(chairGlb);
            tcs.SetResult(chairItem);
            yield return null;
            addChair = host.Q<Button>("add-scene-model-Chair.001");
            Assert.That(addChair.Q<Label>()?.text, Is.EqualTo("In your library"));
            Assert.That(addChair.enabledSelf, Is.False);

            failAdd = true;
            Submit(host.Q<Button>("add-scene-model-Desk"));
            yield return null;
            Assert.That(errorShown, Is.EqualTo("Export failed"));
            Assert.That(host.Q<Button>("add-scene-model-Desk").text, Is.EqualTo("Add to library"));
            Assert.That(host.Q<Button>("add-scene-model-Desk").enabledSelf, Is.True);

            var search = host.Q<TextField>("picker-search");
            search.value = "Desk";
            Assert.That(host.Q<Button>("scene-model-Chair.001"), Is.Null);
            Assert.That(host.Q<Button>("scene-model-Desk"), Is.Not.Null);
            search.value = "";

            Submit(host.Q<Button>("picker-tab-models"));
            var createdCard = host.Q<Button>("library-item-" + created.id);
            Assert.That(createdCard.Query<Label>().ToList().Any(l => l.text == "Made by Claude"), Is.True);
            Assert.That(host.Q<Button>("library-item-" + chairItem.id).Query<Label>().ToList().Any(l => l.text == "From Nursing"), Is.True);

            // Remembers the last chosen tab while the same scene stays open.
            picker.Close();
            picker.Open(host, "Library", librarySections, picked.Add);
            Assert.That(host.Q<Button>("picker-tab-models").ClassListContains("is-selected"), Is.True);

            // Empty In this scene shows the one-piece message and Open my library button.
            models.Clear();
            var (emptyPicker, _) = OpenSession(new TrainingProject(), lib, sceneModels: () => models);
            emptyPicker.Open(host, "Library", librarySections, _ => { });
            Assert.That(host.Q<Button>("picker-tab-models").ClassListContains("is-selected"), Is.True);
            Submit(host.Q<Button>("picker-tab-scene"));
            Assert.That(host.Query<Label>().ToList().Any(l => l.text.Contains("This scene is one piece")), Is.True);
            Submit(host.Q<Button>("picker-open-my-library"));
            Assert.That(host.Q<Button>("picker-tab-models").ClassListContains("is-selected"), Is.True);
        }

        [Test] public void CreateTabHandlesEngineBannerDraftPersistencePhotosAndJobStates()
        {
            var dataDir = NewTempFolder();
            UseTempData(dataDir);
            var lib = StudioPaths.Library;
            Directory.CreateDirectory(lib);
            var tex = new Texture2D(8, 8);
            var png1 = Path.Combine(lib, "p1.png"); File.WriteAllBytes(png1, tex.EncodeToPNG());
            var png2 = Path.Combine(lib, "p2.png"); File.WriteAllBytes(png2, tex.EncodeToPNG());
            var png3 = Path.Combine(lib, "p3.png"); File.WriteAllBytes(png3, tex.EncodeToPNG());
            var png4 = Path.Combine(lib, "p4.png"); File.WriteAllBytes(png4, tex.EncodeToPNG());
            var modelGlb = Path.Combine(lib, "bin.glb");
            WriteMinimalGlb(modelGlb);
            Object.DestroyImmediate(tex);

            var queue = new Queue<string>(new[] { png1, png2, png3, png4 });
            var engine = new EngineState { Found = false, Checked = true, AtelierReady = false };
            ConcurrentQueue<string> activeLines = null;
            ConcurrentQueue<int> activeExits = null;
            var jobs = new ModelJobs((_, lines, exits) => { activeLines = lines; activeExits = exits; return null; }, _ => { }, () => PikoLanguage.English, () => lib);
            var project = new TrainingProject { title = "Room" };

            var (picker, _) = OpenSession(project, lib,
                sceneModels: () => Array.Empty<SceneModel>(),
                modelJobs: () => jobs,
                engineState: () => engine,
                pickPhoto: () => queue.Count > 0 ? queue.Dequeue() : null,
                makeModel: (req, photos) => jobs.Add(req, photos));

            var host = window.rootVisualElement;
            var sections = new[] { PickerSection.Scene, PickerSection.Models, PickerSection.Devices, PickerSection.Create };
            picker.Open(host, "Library", sections, _ => { }, initialTab: PickerSection.Create);

            // Missing engine shows EngineBanner instead of the field.
            Assert.That(UiTestHelpers.IsShown(host.Q(className: "engine-banner")), Is.True);
            Assert.That(UiTestHelpers.IsShown(host.Q("model-create-form")), Is.False);

            // Missing Claude / Blender also shows EngineBanner instead of the field.
            engine = new EngineState { Found = true, Checked = true, AtelierReady = false, ClaudeReady = false };
            picker.Open(host, "Library", sections, _ => { }, initialTab: PickerSection.Create);
            Assert.That(UiTestHelpers.IsShown(host.Q(className: "engine-banner")), Is.True);
            Assert.That(host.Q<Label>(className: "engine-banner-text").text, Does.Contain("Claude Code"));

            // Ready engine shows form, locked Make it until text or photo.
            engine = new EngineState { Found = true, Checked = true, AtelierReady = true, ClaudeReady = true };
            picker.Open(host, "Library", sections, _ => { }, initialTab: PickerSection.Create);
            Assert.That(UiTestHelpers.IsShown(host.Q(className: "engine-banner")), Is.False);
            Assert.That(UiTestHelpers.IsShown(host.Q("model-create-form")), Is.True);
            var field = host.Q<TextField>("model-create-request");
            var makeBtn = host.Q<Button>("model-create-submit");
            var addPhoto = host.Q<Button>("model-create-add-photo");
            Assert.That(field.maxLength, Is.EqualTo(1000));
            Assert.That(makeBtn.enabledSelf, Is.False);

            // Typed text survives closing and reopening.
            field.value = "Pedal bin";
            Assert.That(makeBtn.enabledSelf, Is.True);
            picker.Close();
            picker.Open(host, "Library", sections, _ => { }, initialTab: PickerSection.Create);
            field = host.Q<TextField>("model-create-request");
            makeBtn = host.Q<Button>("model-create-submit");
            addPhoto = host.Q<Button>("model-create-add-photo");
            Assert.That(field.value, Is.EqualTo("Pedal bin"));

            // Up to 3 pictures, then disabled; remove re-enables.
            Submit(addPhoto); Submit(addPhoto); Submit(addPhoto);
            Assert.That(host.Q("model-create-photo-2"), Is.Not.Null);
            Assert.That(addPhoto.enabledSelf, Is.False);
            Submit(host.Q<Button>("model-create-photo-remove-1"));
            Assert.That(host.Q("model-create-photo-2"), Is.Null);
            Assert.That(addPhoto.enabledSelf, Is.True);

            // Submit creates job 1 (Working) and clears field/photos; second job stays Waiting.
            Submit(makeBtn);
            Assert.That(field.value, Is.EqualTo(""));
            Assert.That(makeBtn.enabledSelf, Is.False);
            activeLines.Enqueue("{\"type\":\"progress\",\"value\":0.4}");
            activeLines.Enqueue("{\"type\":\"voice\",\"text\":\"Building the pedal.\"}");
            jobs.Update();

            field.value = "Metal stool";
            Submit(makeBtn);
            Assert.That(host.Q("model-job-0").Query<Label>().ToList().Any(l => l.text == "Waiting"), Is.True);
            Assert.That(host.Q("model-job-1").Query<Label>().ToList().Any(l => l.text == "Building the pedal."), Is.True);
            Assert.That(host.Q("model-job-1").Q(className: "model-job-progress"), Is.Not.Null);
            Assert.That(host.Q<Button>("model-job-stop-1"), Is.Not.Null);

            // Fail job 1, check Retry fills field again, then Dismiss.
            activeLines.Enqueue("{\"type\":\"error\",\"message\":\"Blender crashed\"}");
            activeExits.Enqueue(1);
            jobs.Update();
            Assert.That(host.Q("model-job-1").Query<Label>().ToList().Any(l => l.text == "Blender crashed"), Is.True);
            Submit(host.Q<Button>("model-job-retry-1"));
            Assert.That(host.Q<TextField>("model-create-request").value, Is.EqualTo("Pedal bin"));
            Assert.That(host.Q("model-create-photo-1"), Is.Not.Null);
            Submit(host.Q<Button>("model-job-dismiss-1"));
            Assert.That(jobs.Jobs.Count, Is.EqualTo(1));

            // Finish job 0 ("In your library", then "In the scene").
            activeLines.Enqueue("{\"type\":\"result\",\"mode\":\"model\",\"model\":" + TrainingJson.Write(modelGlb) + ",\"title\":{\"en\":\"Metal stool\"},\"mount\":\"floor\"}");
            activeExits.Enqueue(0);
            jobs.Update();
            Assert.That(jobs.Jobs[0].State, Is.EqualTo(ModelJobState.Done));
            Assert.That(host.Q("model-job-0").Query<Label>().ToList().Any(l => l.text == "In your library"), Is.True);
            project.equipment.Add(new EquipmentDefinition { id = "model-01", kind = DeviceLibrary.ModelKind, title = "Metal stool", nodeName = "LIB_model-01", librarySha256 = jobs.Jobs[0].Item.sha256 });
            picker.Open(host, "Library", sections, _ => { }, initialTab: PickerSection.Create);
            Assert.That(host.Q("model-job-0").Query<Label>().ToList().Any(l => l.text == "In the scene"), Is.True);
        }

        [Test] public void PlainModelIsExcludedFromDeviceStepTargets()
        {
            var project = new TrainingProject();
            project.equipment.Add(new EquipmentDefinition { id = "bed-01", kind = "bed", title = "Adjustable patient bed", nodeName = "NR_Bed" });
            project.equipment.Add(new EquipmentDefinition { id = "model-01", kind = DeviceLibrary.ModelKind, title = "Visitor chair", nodeName = "LIB_model-01", librarySha256 = "abc" });
            var (picker, _) = OpenSession(project);
            var host = window.rootVisualElement;
            picker.Open(host, "Add a step", new[] { PickerSection.Steps }, _ => { });
            Assert.That(host.Q<Button>("picker-device-bed-01"), Is.Not.Null);
            Assert.That(host.Q<Button>("picker-device-model-01"), Is.Null);
        }

        [UnityTest] public IEnumerator LibraryTabsFitWithoutClippingAt1280x720And1600x900()
        {
            var host = window.rootVisualElement;
            foreach (var name in new[] { "DesktopControls", "Studio" })
            {
                var sheet = Resources.Load<StyleSheet>(name);
                if (sheet != null) host.styleSheets.Add(sheet);
            }
            host.AddToClassList("theme-dark");
            host.style.flexDirection = FlexDirection.Row;
            host.style.justifyContent = Justify.FlexEnd;
            host.style.flexGrow = 1;

            var (picker, _) = OpenSession(new TrainingProject(), sceneModels: () => new[] { new SceneModel { Key = "Chair", Title = "Chair", Count = 1 } });
            var sections = new[] { PickerSection.Scene, PickerSection.Models, PickerSection.Devices, PickerSection.Create };
            picker.Open(host, "Library", sections, _ => { });

            foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1600, 900) })
            {
                window.position = new Rect(50, 50, size.x, size.y);
                yield return null;
                yield return null;

                var seg = host.Q(className: "picker-seg");
                Assert.That(seg, Is.Not.Null);
                Assert.That(seg.ClassListContains("picker-seg--grid"), Is.True);
                foreach (var tabName in new[] { "picker-tab-scene", "picker-tab-models", "picker-tab-devices", "picker-tab-create" })
                {
                    var tab = host.Q<Button>(tabName);
                    Assert.That(tab, Is.Not.Null, tabName);
                    var label = tab.Q<Label>(className: "picker-seg-label");
                    Assert.That(label, Is.Not.Null, tabName);
                    var measured = label.MeasureTextSize(label.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Assert.That(label.worldBound.width + 0.5f, Is.GreaterThanOrEqualTo(measured.x),
                        $"{tabName} text '{label.text}' clipped at {size.x}x{size.y}: labelW={label.worldBound.width} measuredW={measured.x}");
                    Assert.That(tab.worldBound.xMin, Is.GreaterThanOrEqualTo(seg.worldBound.xMin - 0.5f), tabName);
                    Assert.That(tab.worldBound.xMax, Is.LessThanOrEqualTo(seg.worldBound.xMax + 0.5f), tabName);
                }
            }
        }
    }
}
#endif
