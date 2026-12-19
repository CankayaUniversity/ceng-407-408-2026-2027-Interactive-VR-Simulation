#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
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
        string tempFolder;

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
            if (tempFolder != null && Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            tempFolder = null;
        }

        string NewTempFolder() => tempFolder = Path.Combine(Path.GetTempPath(), "picker-test-" + Guid.NewGuid().ToString("N"));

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

        (ItemPicker Picker, SceneSession Session) OpenSession(TrainingProject project, string libraryFolder = null,
            Func<string> limit = null, Action<string, string, Action> confirm = null, TrainingRunner runner = null)
        {
            var root = new GameObject("Picker test root");
            made.Add(root);
            var scene = new LoadedScene(root, new Bounds());
            var picker = new ItemPicker(runner, () => PikoLanguage.English, () => libraryFolder ?? NewTempFolder(), limit, confirm);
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
            picker.Open(host, "Add to scene", new[] { PickerSection.Devices, PickerSection.Models }, picked.Add);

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
            Assert.That(host.Query<Label>().ToList().Any(l => l.text.Contains("Devices you add from your scenes appear here.")), Is.True);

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
            picker.Open(host, "Add to scene", new[] { PickerSection.Devices, PickerSection.Models }, _ => { });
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
            picker.Open(host, "Add to scene", new[] { PickerSection.Devices, PickerSection.Models }, _ => { });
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
    }
}
#endif
