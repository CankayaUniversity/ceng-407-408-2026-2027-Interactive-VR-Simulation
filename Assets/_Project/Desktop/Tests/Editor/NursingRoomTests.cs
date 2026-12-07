#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    public sealed class NursingRoomTests
    {
        LoadedScene scene;
        GameObject player;
        InputGateTestWindow testWindow;
        [UnityTearDown] public IEnumerator CleanUp()
        {
            scene?.Dispose(); if (player != null) Object.Destroy(player);
            if (testWindow != null) testWindow.Close();
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        [UnityTest] public IEnumerator BedLessonCanBeEditedPractisedAndSubmittedAsAnExam()
        {
            yield return new EnterPlayMode();
            yield return ExerciseBedTraining();
        }

        [UnityTest, Category("LiveGemini")] public IEnumerator LivePikoChatDisplaysGeminiReply()
        {
            if (System.Environment.GetEnvironmentVariable("PIKO_TEST_LIVE_CHAT") != "1")
                Assert.Ignore("Set PIKO_TEST_LIVE_CHAT=1 to send a sample question to Gemini.");
            yield return new EnterPlayMode();
            const string path = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone) yield return null;
            player = SceneManager.GetSceneByPath(path).GetRootGameObjects().First(o => o.GetComponent<DesktopBootstrap>());
            var ui = player.GetComponent<UIDocument>().rootVisualElement;
            testWindow = ScriptableObject.CreateInstance<InputGateTestWindow>();
            testWindow.ShowUtility();
            testWindow.position = new Rect(50, 50, 1200, 700);
            testWindow.rootVisualElement.Add(ui);
            yield return null;
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            player.GetComponent<PikoPortrait>().SetProject(catalogue.environments.Single(p => p.id == "nursing-skills-room"));
            void Submit(Button target)
            {
                target.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) target.SendEvent(evt);
            }
            Submit(ui.Query<Button>().ToList().Single(b => b.text == "Chat"));
            yield return null;
            ui.Q<TextField>(className: "piko-input").value = "Bu odadaki hasta monitörü ile infüzyon pompasının işlevleri nasıl farklı?";
            var send = ui.Q<Button>(className: "piko-send");
            Submit(send);
            yield return null;
            var bubbles = ui.Q<ScrollView>(className: "piko-messages").contentContainer;
            Assert.That(bubbles.Query<Label>(className: "piko-msg-user").ToList(), Has.Count.EqualTo(1));
            float deadline = Time.realtimeSinceStartup + 205f;
            while (!send.enabledSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(send.enabledSelf, Is.True, "The request did not finish.");
            var last = bubbles.Children().OfType<Label>().Last();
            Assert.That(last.ClassListContains("piko-msg-assistant"), Is.True, last.text);
            Assert.That(last.text.Trim().Length, Is.GreaterThan(10));
        }

        IEnumerator ExerciseBedTraining()
        {
            const string scenePath = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";
            var opening = EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!opening.isDone) yield return null;
            player = SceneManager.GetSceneByPath(scenePath).GetRootGameObjects().First(o => o.GetComponent<DesktopBootstrap>() != null);
            Assert.That(player.GetComponent<UIDocument>(), Is.Not.Null, "The desktop scene must initialize its dashboard.");
            var ui = player.GetComponent<UIDocument>().rootVisualElement;
            // Batch tests have no interactive Game view. Host the real dashboard
            // on an attached panel so UI Toolkit dispatches navigation events.
            testWindow = ScriptableObject.CreateInstance<InputGateTestWindow>();
            testWindow.ShowUtility(); testWindow.position = new Rect(50, 50, 1200, 700); testWindow.rootVisualElement.Add(ui);
            yield return null;
            void Submit(VisualElement element)
            {
                element.Focus();
                using (var evt = NavigationSubmitEvent.GetPooled()) element.SendEvent(evt);
            }
            Button FindButton(string text) => ui.Query<Button>().ToList().First(b => b.text == text);
            Submit(ui.Q(className: "environment-card").Q<Button>());
            var nav = player.GetComponentInChildren<DesktopNavigation>();
            Assert.That(ui.Q(className: "dashboard").style.display.value, Is.EqualTo(DisplayStyle.None), "Open environment button");
            float deadline = Time.realtimeSinceStartup + 90f;
            while (!nav.Ready && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(nav.Ready, Is.True, ui.Q<Label>(className: "status").text);
            yield return null;
            const string backrest = "Adjust the bed backrest";
            IEnumerator SelectLesson(string title = backrest, string menuButton = "Training ▾")
            {
                Submit(FindButton(menuButton));
                yield return null;
                var editorMenu = ui.Q(className: "lesson-menu-layer");
                if (editorMenu != null)
                {
                    var rows = editorMenu.Q<ScrollView>().contentContainer.Query<Button>().ToList();
                    Submit(rows.Single(b => b.text == title));
                    yield return null;
                    yield break;
                }
                var menu = ui.panel.visualTree.Query<Label>().ToList()
                    .Where(l => l.text == title).Select(l => l.GetFirstAncestorOfType<ScrollView>())
                    .First(scroll => scroll != null).contentContainer;
                menu.Focus();
                int moves = menu.Query<Label>(className: GenericDropdownMenu.labelUssClassName).ToList()
                    .FindIndex(l => l.text == title) + 1;
                Assert.That(moves, Is.Positive);
                for (int i = 0; i < moves; i++)
                    using (var evt = NavigationMoveEvent.GetPooled(Vector2.down)) menu.SendEvent(evt);
                Submit(menu);
                yield return null;
            }
            IEnumerator AddFromTemplate(bool exam)
            {
                var opener = FindButton(exam ? "Exam ▾" : "Training ▾");
                testWindow.SendEvent(new Event { type = EventType.MouseMove, mousePosition = opener.worldBound.center });
                Submit(opener);
                yield return null;
                var menus = ui.Q(className: "lesson-menu-layer").Query<ScrollView>().ToList();
                var add = menus[0].contentContainer.Q<Button>(className: "add-default");
                Assert.That(add.text, Is.EqualTo(exam ? "Add default exam" : "Add default training"));
                Assert.That(menus[1].style.display.value, Is.EqualTo(DisplayStyle.None));
                testWindow.Repaint();
                float layoutTime = Time.realtimeSinceStartup + .2f;
                while (Time.realtimeSinceStartup < layoutTime) yield return null;
                Assert.That(add.worldBound.height, Is.GreaterThan(0));
                testWindow.SendEvent(new Event { type = EventType.MouseMove, mousePosition = add.worldBound.center });
                testWindow.Repaint();
                float until = Time.realtimeSinceStartup + .25f;
                while (Time.realtimeSinceStartup < until) yield return null;
                Assert.That(menus[1].resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(menus[1].worldBound.width, Is.GreaterThan(0));
                Assert.That(menus[1].worldBound.Overlaps(menus[0].worldBound), Is.False);
                var choice = menus[1].contentContainer.Query<Button>().ToList().Single(b => b.text == backrest);
                Assert.That(choice.worldBound.height, Is.GreaterThan(0));
                Assert.That(testWindow.rootVisualElement.panel.Pick(choice.worldBound.center), Is.EqualTo(choice));
                foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                    testWindow.SendEvent(new Event { type = type, mousePosition = choice.worldBound.center, button = 0 });
                yield return null;
            }
            yield return SelectLesson();
            Assert.That(ui.Q(className: "training-card"), Is.Not.Null);
            var session = Object.FindAnyObjectByType<EquipmentRig>().Session;
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.Zero);
            session.Execute("monitor-01", EquipmentAction.TogglePower, out _);
            session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(ui.Q(className: "training-marker"), Is.Not.Null);
            session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(ui.Q<Label>(className: "training-guidance").text, Does.Contain("Training complete"));
            Assert.That(ui.Q(className: "training-marker"), Is.Null);
            Submit(FindButton("Finish training"));
            Assert.That(ui.Q(className: "training-card"), Is.Null);
            yield return SelectLesson();
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.Zero);
            Submit(FindButton("Editor"));
            Assert.That(ui.Q(className: "training-card"), Is.Null);
            yield return SelectLesson();
            var target = ui.Query<DropdownField>().ToList().First(field => field.label == "Target backrest angle");
            target.index = 2;
            Submit(FindButton("Apply training"));
            Submit(FindButton("Preview"));
            yield return SelectLesson();
            Assert.That(ui.Q<Label>(className: "training-angle").text, Does.Contain("Target  45°"));
            Submit(FindButton("Editor"));
            yield return AddFromTemplate(false);
            Assert.That(ui.Query<TextField>().ToList().First(f => f.label == "Training name").value, Is.EqualTo(backrest + " (2)"));
            ui.Query<TextField>().ToList().First(f => f.label == "Training name").value = "Practice attempt";
            ui.Query<TextField>().ToList().First(f => f.label == "Patient request").value = "Help me sit up.";
            Submit(FindButton("Apply training"));
            yield return SelectLesson("Practice attempt");
            Submit(FindButton("Delete training…"));
            var dialog = ui.Q(className: "modal-card");
            Submit(dialog.Query<Button>().ToList().First(b => b.text == "Cancel"));
            Submit(FindButton("Delete training…"));
            Submit(FindButton("Delete"));
            Submit(FindButton("Preview"));
            yield return SelectLesson();
            Assert.That(ui.Q<Label>(className: "training-angle").text, Does.Contain("Target  45°"));
            Submit(FindButton("Editor"));
            Submit(FindButton("Training ▾"));
            yield return null;
            var editorMenu = ui.Q(className: "lesson-menu-layer");
            Assert.That(editorMenu.Query<Button>().ToList().Any(b => b.text == "Practice attempt"), Is.False);
            using (var cancel = NavigationCancelEvent.GetPooled()) editorMenu.SendEvent(cancel);

            yield return SelectLesson(menuButton: "Exam ▾");
            Assert.That(ui.Query<DropdownField>().ToList().Single(f => f.label == "Target backrest angle").value, Is.EqualTo("30°"));
            yield return AddFromTemplate(true);
            ui.Query<TextField>().ToList().Single(f => f.label == "Exam name").value = "Independent exam";
            ui.Query<DropdownField>().ToList().Single(f => f.label == "Target backrest angle").index = 2;
            Submit(FindButton("Apply exam"));

            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var room = catalogue.environments.First(p => p.environmentId == "nursing-skills-room");
            var stage = ui.Q(className: "stage");
            var keys = Object.FindObjectsByType<BedHandsetKey>();
            Assert.That(keys.Length, Is.EqualTo(2));
            IEnumerator VerifyMarkerClear(VisualElement marker, WorkplaceStudio.Core.Pose pose)
            {
                nav.Apply(pose);
                // The UI layout pass is driven by the editor panel's repaint,
                // independently of the Play Mode camera update.
                testWindow.Repaint();
                var layoutTime = Time.realtimeSinceStartup + .35f;
                while (Time.realtimeSinceStartup < layoutTime) yield return null;
                Assert.That(marker.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(marker.resolvedStyle.visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(marker.worldBound.width, Is.GreaterThan(0));
                foreach (var key in keys)
                {
                    var bounds = key.GetComponent<Renderer>().bounds;
                    var min = Vector2.positiveInfinity; var max = Vector2.negativeInfinity;
                    for (var i = 0; i < 8; i++)
                    {
                        var v = nav.View.WorldToViewportPoint(new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                            (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z));
                        var pixel = stage.LocalToWorld(new Vector2(v.x * stage.contentRect.width, (1 - v.y) * stage.contentRect.height));
                        min = Vector2.Min(min, pixel); max = Vector2.Max(max, pixel);
                    }
                    var keyRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    Assert.That(marker.worldBound.Overlaps(keyRect), Is.False,
                        $"{key.name}: marker {marker.worldBound}, key {keyRect}, stage {stage.worldBound}");
                }
            }
            var views = new[] { room.overview, room.editor.zones.First(z => z.id == "nursing-bed").camera };
            var pin = ui.Query<Button>(className: "pin").ToList().Single(b => b.text == "1");
            foreach (var view in views) yield return VerifyMarkerClear(pin, view);
            Submit(FindButton("Preview"));

            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            var monitorView = room.editor.zones.Single(z => z.id == monitor.zoneId).camera;
            var monitorPin = ui.Query<Button>(className: "pin").ToList().Single(b => b.text == "2");
            nav.Apply(new WorkplaceStudio.Core.Pose
            {
                position = new[] { monitorView.position[0], monitorView.position[1], monitorView.position[2] + 3f },
                target = monitorView.target, fovDegrees = monitorView.fovDegrees
            });
            yield return null;
            Assert.That(monitorPin.style.display.value, Is.EqualTo(DisplayStyle.None));

            nav.Apply(monitorView);
            testWindow.Repaint();
            float monitorLayout = Time.realtimeSinceStartup + .35f;
            while (Time.realtimeSinceStartup < monitorLayout) yield return null;
            Assert.That(monitorPin.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(monitorPin.worldBound.width, Is.GreaterThan(0));
            Assert.That(testWindow.rootVisualElement.panel.Pick(monitorPin.worldBound.center), Is.EqualTo(monitorPin));
            var eyeBeforeClick = nav.View.transform.position;
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = monitorPin.worldBound.center, button = 0 });
            yield return null;
            var inspector = ui.Q(className: "inspector");
            Assert.That(inspector.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(inspector.Q<Label>(className: "panel-title").text, Is.EqualTo(monitor.title));
            Assert.That(inspector.Q<Label>(className: "description").text, Is.EqualTo(monitor.description));
            Assert.That(nav.View.transform.position, Is.EqualTo(eyeBeforeClick));
            Submit(inspector.Query<Button>().ToList().Single(b => b.text == "Close"));

            Submit(FindButton("Editor"));
            Submit(ui.Query<Button>(className: "point-item").ToList().Single(b => b.text.EndsWith(monitor.title)));
            var videoSource = inspector.Query<DropdownField>().ToList().Single(field => field.label == "Video source");
            videoSource.index = 1;
            Submit(FindButton("Save hotspot"));
            var formError = inspector.Q<Label>(className: "hotspot-form-error");
            Assert.That(formError.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(formError.text, Does.Contain("Choose a video file"));
            videoSource.index = 2;
            Assert.That(formError.style.display.value, Is.EqualTo(DisplayStyle.None));
            inspector.Query<TextField>().ToList().Single(field => field.label == "YouTube URL").value = "https://youtu.be/M7lc1UVf-VE";
            Submit(FindButton("Save hotspot"));
            Submit(FindButton("Preview"));
            nav.Apply(monitorView);
            testWindow.Repaint();
            monitorLayout = Time.realtimeSinceStartup + .35f;
            while (Time.realtimeSinceStartup < monitorLayout) yield return null;
            var surfacePoint = new Vector2(.5f, .42f);
            var surfaceClick = stage.LocalToWorld(new Vector2(stage.contentRect.width * surfacePoint.x,
                stage.contentRect.height * (1 - surfacePoint.y)));
            Assert.That(testWindow.rootVisualElement.panel.Pick(surfaceClick), Is.EqualTo(stage));
            Assert.That(Physics.Raycast(nav.View.ViewportPointToRay(surfacePoint), out var monitorHit, 8f,
                ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(Object.FindAnyObjectByType<EquipmentRig>().FindEquipment(monitorHit.transform), Is.EqualTo("monitor-01"));
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = surfaceClick, button = 0 });
            yield return null;
            Assert.That(inspector.Q(className: "hotspot-video-surface"), Is.Not.Null);
            Assert.That(inspector.Q<Label>(className: "panel-title").text, Is.EqualTo(monitor.title));
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Switch off"), Is.False);
            Submit(inspector.Query<Button>().ToList().Single(b => b.text == "Close"));
            yield return null;
            Submit(ui.Query<Button>(className: "pin").ToList().Single(b => b.text == "2"));
            Assert.That(inspector.Q(className: "hotspot-video-surface"), Is.Not.Null);
            Submit(FindButton("Enlarge video"));
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Not.Null);
            Submit(FindButton("Close video"));
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Null);
            Submit(inspector.Query<Button>().ToList().Single(b => b.text == "Close"));

            var hospitalRig = Object.FindAnyObjectByType<EquipmentRig>();
            var hospitalAngle = hospitalRig.Session.Read("bed-01").BackrestDegrees;
            IEnumerator SelectEquipmentHotspot(string title)
            {
                Submit(ui.Query<Button>(className: "point-item").ToList().Single(b => b.text == "• " + title));
                float until = Time.realtimeSinceStartup + 5f;
                while (inspector.Q<Label>(className: "panel-title")?.text != title && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(inspector.Q<Label>(className: "panel-title")?.text, Is.EqualTo(title));
            }
            IEnumerator EnterEquipmentTraining(string id)
            {
                Submit(inspector.Query<Button>().ToList().Single(b => b.text == "Training"));
                float until = Time.realtimeSinceStartup + 10f;
                while (!ui.ClassListContains("equipment-practice-active") && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(ui.ClassListContains("equipment-practice-active"), Is.True, ui.Q<Label>(className: "status").text);
                Assert.That(hospitalRig.gameObject.activeInHierarchy, Is.False);
                Assert.That(ui.Q(className: "sidebar").style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(ui.Q(className: "pin"), Is.Null);
                var rig = Object.FindObjectsByType<EquipmentRig>().Single();
                Assert.That(rig.Definitions.Select(device => device.id), Is.EqualTo(new[] { id }));
                Assert.That(rig.GetComponentsInChildren<EquipmentTarget>().Select(device => device.EquipmentId), Is.EqualTo(new[] { id }));
                var roomShell = rig.transform.Find("Training room shell");
                Assert.That(roomShell, Is.Not.Null);
                Assert.That(roomShell.childCount, Is.EqualTo(6));
            }
            IEnumerator ClickRaiseKey(EquipmentRig rig)
            {
                testWindow.Repaint();
                float until = Time.realtimeSinceStartup + .35f;
                while (Time.realtimeSinceStartup < until) yield return null;
                var raiseKey = rig.GetComponentsInChildren<BedHandsetKey>().Single(key => key.Action == EquipmentAction.RaiseBackrest);
                var keyViewport = nav.View.WorldToViewportPoint(raiseKey.GetComponent<Renderer>().bounds.center);
                Assert.That(Physics.Raycast(nav.View.ViewportPointToRay(keyViewport), out var hit, 200f,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(hit.transform.GetComponentInParent<BedHandsetKey>(), Is.EqualTo(raiseKey));
                var keyClick = stage.LocalToWorld(new Vector2(stage.contentRect.width * keyViewport.x,
                    stage.contentRect.height * (1 - keyViewport.y)));
                Assert.That(testWindow.rootVisualElement.panel.Pick(keyClick), Is.EqualTo(stage));
                foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                    testWindow.SendEvent(new Event { type = type, mousePosition = keyClick, button = 0 });
                yield return null;
            }
            yield return SelectEquipmentHotspot("Bed controls");
            nav.Apply(views[1]);
            yield return ClickRaiseKey(hospitalRig);
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(hospitalAngle));
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Raise backrest +15°"), Is.False);
            var returnEye = nav.View.transform.position;
            yield return EnterEquipmentTraining("bed-01");
            var roomRig = Object.FindObjectsByType<EquipmentRig>().Single();
            int practiceAngle = roomRig.Session.Read("bed-01").BackrestDegrees;
            yield return ClickRaiseKey(roomRig);
            Assert.That(roomRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(practiceAngle + 15));
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(hospitalAngle));
            Submit(FindButton("←  Back to environment"));
            Assert.That(hospitalRig.gameObject.activeInHierarchy, Is.True);
            Assert.That(ui.ClassListContains("equipment-practice-active"), Is.False);
            Assert.That(nav.View.transform.position, Is.EqualTo(returnEye));
            Assert.That(FindButton("Training").enabledSelf, Is.True);

            yield return SelectEquipmentHotspot("Infusion pump");
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Switch on"), Is.False);
            yield return EnterEquipmentTraining("pump-01");
            var pumpRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Assert.That(inspector.Q(className: "practice-guide"), Is.Not.Null);
            // The set, the rate and start/pause are used on the pump itself, not from the panel.
            foreach (var removed in new[] { "Switch on", "Start demo", "Load infusion set", "Rate +25 mL/h", "Rate −25 mL/h" })
                Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == removed), Is.False, removed);
            var pumpState = new System.Func<EquipmentState>(() => pumpRig.Session.Read("pump-01"));
            var pumpKeys = pumpRig.GetComponentsInChildren<PumpKey>();
            Assert.That(pumpKeys.Select(key => key.Role).OrderBy(role => role), Is.EqualTo(new[]
                { PumpKeyRole.IncreaseRate, PumpKeyRole.DecreaseRate, PumpKeyRole.Start, PumpKeyRole.Pause, PumpKeyRole.Power }));
            PumpKey PumpKeyFor(PumpKeyRole role) => pumpKeys.Single(key => key.Role == role);
            var infusionSet = pumpRig.GetComponentInChildren<InfusionSet>();
            Assert.That(infusionSet, Is.Not.Null);
            var pumpRoot = pumpRig.GetComponentInChildren<EquipmentTarget>().transform;
            Vector2 StagePoint(Vector3 world)
            {
                var viewport = nav.View.WorldToViewportPoint(world);
                Assert.That(viewport.z, Is.GreaterThan(0));
                Assert.That(viewport.x, Is.InRange(0f, 1f)); Assert.That(viewport.y, Is.InRange(0f, 1f));
                return stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, stage.contentRect.height * (1 - viewport.y)));
            }
            void Mouse(EventType type, Vector2 position) => testWindow.SendEvent(new Event { type = type, mousePosition = position, button = 0 });
            IEnumerator ClickPart(Transform part)
            {
                testWindow.Repaint();
                yield return null;
                var renderers = part.GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var centre = bounds.center;
                Assert.That(Physics.Raycast(nav.View.ViewportPointToRay(nav.View.WorldToViewportPoint(centre)), out var hit, 200f,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True, part.name);
                Assert.That(hit.transform.IsChildOf(part), Is.True, part.name + " was hidden by " + hit.transform.name);
                var click = StagePoint(centre);
                Assert.That(testWindow.rootVisualElement.panel.Pick(click), Is.EqualTo(stage));
                foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp }) Mouse(type, click);
                yield return null;
            }
            IEnumerator Settle(float seconds)
            {
                float until = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < until) yield return null;
            }
            IEnumerator DragSetTo(Vector3 world)
            {
                testWindow.Repaint();
                yield return null;
                var from = StagePoint(infusionSet.transform.position);
                var to = StagePoint(world);
                Mouse(EventType.MouseMove, from);
                Mouse(EventType.MouseDown, from);
                Assert.That(infusionSet.Dragging, Is.True, "The infusion set was not picked up.");
                for (int step = 1; step <= 6; step++) { Mouse(EventType.MouseDrag, Vector2.Lerp(from, to, step / 6f)); yield return null; }
                Mouse(EventType.MouseUp, to);
                yield return null;
                Assert.That(infusionSet.Dragging, Is.False);
            }

            // Starting too early with the green key is refused and counted by the practice task.
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Start).transform);
            Assert.That(pumpState().Running, Is.False);
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 1"));
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Power).transform);
            Assert.That(pumpState().Powered, Is.True);
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Switch off"), Is.False);
            // Dropping the set on the closed pump is refused; the set goes back to its tray.
            yield return DragSetTo(infusionSet.SlotPosition);
            Assert.That(pumpState().SetLoaded, Is.False);
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 2"));
            yield return Settle(.6f);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.TrayPosition), Is.LessThan(.01f));
            yield return ClickPart(pumpRoot.Find("NR_Pump_Door"));
            Assert.That(pumpState().DoorOpen, Is.True);
            yield return Settle(1.2f);
            yield return DragSetTo(infusionSet.SlotPosition);
            Assert.That(pumpState().SetLoaded, Is.True);
            yield return Settle(.6f);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.SlotPosition), Is.LessThan(.01f));
            Submit(FindButton("Close door"));
            Assert.That(pumpState().DoorOpen, Is.False);
            for (int i = 0; i < 5; i++) yield return ClickPart(PumpKeyFor(PumpKeyRole.IncreaseRate).transform);
            yield return ClickPart(PumpKeyFor(PumpKeyRole.DecreaseRate).transform);
            Assert.That(pumpState().RateMlPerHour, Is.EqualTo(100));
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Start).transform);
            Assert.That(pumpState().Running, Is.True);
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.ClassListContains("success"), Is.True);
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 2"));
            Assert.That(hospitalRig.Session.Read("pump-01").Running, Is.False);
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Pause).transform);
            Assert.That(pumpState().Running, Is.False);
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Power).transform);
            Assert.That(pumpState().Powered, Is.False);
            Submit(FindButton("Practise again"));
            Assert.That(pumpState().Powered, Is.False);
            Assert.That(pumpState().SetLoaded, Is.False);
            yield return Settle(.6f);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.TrayPosition), Is.LessThan(.01f));
            Submit(FindButton("←  Back to environment"));
            Assert.That(hospitalRig.gameObject.activeInHierarchy, Is.True);

            yield return SelectEquipmentHotspot("Patient monitor");
            yield return EnterEquipmentTraining("monitor-01");
            var monitorRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Submit(FindButton("Start alarm demo"));
            var monitorAlarm = monitorRig.Session.Read("monitor-01").Alarm;
            Assert.That(monitorAlarm, Is.Not.Null);
            Submit(inspector.Q(className: "practice-choices").Query<Button>().ToList().Single(b => b.text == MonitorAlarms.Title(monitorAlarm)));
            Submit(FindButton("Silence alarm"));
            Assert.That(monitorRig.Session.Read("monitor-01").AlarmSilenced, Is.True);
            Submit(FindButton("Reset equipment"));
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.ClassListContains("success"), Is.True);
            Submit(FindButton("Switch off"));
            Assert.That(monitorRig.Session.Read("monitor-01").Powered, Is.False);
            Submit(FindButton("←  Back to environment"));

            yield return SelectEquipmentHotspot("Nurse call");
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Call nurse"), Is.False);
            yield return EnterEquipmentTraining("call-01");
            var callRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Submit(FindButton("Start practice call"));
            float callDeadline = Time.realtimeSinceStartup + 8f;
            while (!callRig.Session.Read("call-01").CallActive && Time.realtimeSinceStartup < callDeadline) yield return null;
            Assert.That(callRig.Session.Read("call-01").CallActive, Is.True, "The scheduled patient call must arrive.");
            Submit(FindButton("Acknowledge call"));
            Assert.That(callRig.Session.Read("call-01").CallActive, Is.False);
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.text, Does.StartWith("Call answered in"));
            Submit(FindButton("←  Back to environment"));

            yield return SelectLesson();
            var label = ui.Q<Label>(className: "training-marker");
            Assert.That(label.text, Is.EqualTo("Bed handset"));
            Assert.That(label.pickingMode, Is.EqualTo(PickingMode.Ignore));
            foreach (var view in views) yield return VerifyMarkerClear(label, view);
            yield return ClickRaiseKey(hospitalRig);
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(15));

            // Use the independently authored exam and grade only the submitted angle.
            nav.Spectator = true;
            yield return SelectLesson("Independent exam", "Exam ▾");
            var exam = ui.Q(className: "exam-card");
            Assert.That(exam, Is.Not.Null);
            Assert.That(nav.Spectator, Is.False);
            Assert.That(exam.Q<Label>(className: "training-angle").text, Does.Contain("45°"));
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.Zero);
            Assert.That(ui.Q(className: "training-marker"), Is.Null);
            Assert.That(ui.Q(className: "training-guidance"), Is.Null);
            Assert.That(ui.Q(className: "equipment-item"), Is.Null);
            Assert.That(ui.Q(className: "pin"), Is.Null);
            Assert.That(ui.Q(className: "sidebar").style.display.value, Is.EqualTo(DisplayStyle.None));
            for (int press = 0; press < 3; press++) session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            Assert.That(ui.Q(className: "modal-card"), Is.Null);
            session.Execute("bed-01", EquipmentAction.LowerBackrest, out _);
            Submit(FindButton("Finish exam"));
            Assert.That(ui.Q(className: "modal-card").Q<Label>(className: "panel-title").text, Is.EqualTo("Exam not passed"));
            Assert.That(ui.Q(className: "modal-card").Q<Label>(className: "description").text, Does.Contain("Submitted backrest angle: 30°"));
            Submit(FindButton("OK"));
            Assert.That(ui.Q(className: "equipment-item"), Is.Not.Null);
            yield return SelectLesson("Independent exam", "Exam ▾");
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.Zero);
            for (int press = 0; press < 4; press++) session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            session.Execute("bed-01", EquipmentAction.LowerBackrest, out _);
            Submit(FindButton("Finish exam"));
            Assert.That(ui.Q(className: "modal-card").Q<Label>(className: "panel-title").text, Is.EqualTo("Exam passed"));
            Submit(FindButton("OK"));
            Submit(FindButton("Editor"));
            yield return SelectLesson();
            Submit(FindButton("Delete training…"));
            Submit(FindButton("Delete"));
            yield return SelectLesson("Independent exam", "Exam ▾");
            Submit(FindButton("Delete exam…"));
            Submit(ui.Q(className: "modal-card").Query<Button>().ToList().Single(b => b.text == "Cancel"));
            Submit(FindButton("Delete exam…"));
            Submit(FindButton("Delete"));
            Submit(FindButton("Preview"));
            Assert.That(FindButton("Training ▾").style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(FindButton("Exam ▾").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Submit(FindButton("Editor"));
            yield return SelectLesson(menuButton: "Exam ▾");
            Submit(FindButton("Delete exam…"));
            Submit(FindButton("Delete"));
            yield return AddFromTemplate(true);
            Assert.That(ui.Query<TextField>().ToList().Single(f => f.label == "Exam name").value, Is.EqualTo(backrest));
            yield return AddFromTemplate(false);
            Assert.That(ui.Query<TextField>().ToList().Single(f => f.label == "Training name").value, Is.EqualTo(backrest));
        }
        [UnityTest] public IEnumerator AuthoredRoomLoadsWithWorkingEquipmentAndWalkableFloor()
        {
            yield return new EnterPlayMode();
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var project = catalogue.environments.Find(p => p.environmentId == "nursing-skills-room");
            TrainingValidation.Project(project);
            using (var cancellation = new CancellationTokenSource(60000))
            {
                var loading = LocalSceneLoader.Load(Path.Combine(Application.streamingAssetsPath, "WorkplaceStudio", project.modelFile), project, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                scene = loading.GetAwaiter().GetResult();
            }
            Assert.That(scene.Equipment, Is.Not.Null); Assert.That(scene.Equipment.Definitions.Count, Is.EqualTo(4));
            foreach (var point in project.editor.hotspots) Assert.That(scene.Nodes.ContainsKey(point.targetNode), Is.True, point.targetNode);
            var session = scene.Equipment.Session;
            var bedView = project.editor.zones.Find(z => z.id == "nursing-bed").camera;
            var eye = Coordinates.ToUnity(bedView.position);
            Physics.SyncTransforms();
            void PressHandsetKey(string node, EquipmentAction action)
            {
                var centre = scene.Nodes[node].GetComponent<Renderer>().bounds.center;
                Assert.That(Physics.Raycast(eye, centre - eye, out var hit, 8f), Is.True, node);
                var key = hit.transform.GetComponentInParent<BedHandsetKey>();
                Assert.That(key, Is.Not.Null, "The saved bed view must have a clear line of sight to " + node);
                Assert.That(key.Action, Is.EqualTo(action));
                Assert.That(session.Execute(scene.Equipment.FindEquipment(hit.transform), key.Action, out _), Is.True);
            }
            PressHandsetKey("NR_Bed_Raise", EquipmentAction.RaiseBackrest);
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.EqualTo(30));
            PressHandsetKey("NR_Bed_Lower", EquipmentAction.LowerBackrest);
            Assert.That(session.Read("bed-01").BackrestDegrees, Is.EqualTo(15));
            var pillow = scene.Nodes["Pillow"]; float initialPillowHeight = pillow.position.y;
            Assert.That(scene.Equipment.GetComponent<EquipmentAudio>(), Is.Not.Null);
            Assert.That(scene.Equipment.GetComponents<AudioSource>().Length, Is.EqualTo(2));
            session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _); scene.Equipment.StepVisuals(.01f);
            Assert.That(scene.Equipment.MotorMoving, Is.True, "The bed motor is heard while the backrest travels.");
            scene.Equipment.StepVisuals(1);
            Assert.That(pillow.position.y, Is.GreaterThan(initialPillowHeight + .1f), "Raising the backrest must lift the head end in world space.");
            scene.Equipment.StepVisuals(0);
            Assert.That(scene.Equipment.MotorMoving, Is.False);
            session.Execute("bed-01", EquipmentAction.Reset, out _); scene.Equipment.StepVisuals(1);
            Assert.That(pillow.position.y, Is.EqualTo(initialPillowHeight).Within(.001));
            var door = scene.Nodes["NR_Pump_Door"]; var closed = door.localRotation;
            Assert.That(session.Execute("pump-01", EquipmentAction.ToggleDoor, out _), Is.True);
            scene.Equipment.StepVisuals(1); Assert.That(Quaternion.Angle(closed, door.localRotation), Is.EqualTo(95).Within(.1));
            Assert.That(session.Execute("pump-01", EquipmentAction.TogglePower, out _), Is.True);
            Assert.That(session.Execute("pump-01", EquipmentAction.ToggleRun, out _), Is.False);
            Assert.That(session.Execute("pump-01", EquipmentAction.ToggleSet, out _), Is.True);
            session.Execute("pump-01", EquipmentAction.ToggleDoor, out _);
            for (int i = 0; i < 4; i++) session.Execute("pump-01", EquipmentAction.IncreaseRate, out _);
            session.Execute("pump-01", EquipmentAction.ToggleRun, out _);
            Assert.That(session.Read("pump-01").Running, Is.True);
            var rail = scene.Nodes["NR_Bed_Rail"]; var raised = rail.position;
            session.Execute("bed-01", EquipmentAction.ToggleRail, out _); scene.Equipment.StepVisuals(1);
            Assert.That(raised.y - rail.position.y, Is.EqualTo(.31f).Within(.001));
            var callLight = scene.Nodes["NR_Call_Light"].GetComponent<Renderer>();
            session.Execute("call-01", EquipmentAction.Call, out _); scene.Equipment.StepVisuals(1);
            Assert.That(session.Read("call-01").CallActive, Is.True);
            Assert.That(callLight.sharedMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Unlit"));
            Assert.That(callLight.sharedMaterial.GetColor("_BaseColor").r, Is.GreaterThan(.9f), "Active call must visibly illuminate amber.");
            session.Execute("call-01", EquipmentAction.Acknowledge, out _); scene.Equipment.StepVisuals(1);
            Assert.That(session.Read("call-01").CallActive, Is.False);
            Assert.That(callLight.sharedMaterial.GetColor("_BaseColor").r, Is.LessThan(.1f));
            Assert.That(scene.Equipment.FindEquipment(scene.Nodes["NR_Monitor_Display"]), Is.EqualTo("monitor-01"));
            player = new GameObject("Nursing walking test"); var navigation = player.AddComponent<DesktopNavigation>(); navigation.Initialize();
            navigation.ConfigureForEnvironment(project.environmentId); navigation.Apply(project.overview); navigation.Ready = true;
            for (int i = 0; i < 300; i++) navigation.MoveWalking(Vector3.zero, false, .02f);
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(1.65).Within(.08));
            for (int i = 0; i < 100; i++) navigation.MoveWalking(Vector3.back, false, .01f);
            Assert.That(navigation.View.transform.position.z, Is.LessThan(project.overview.position[2] - 1));
            Assert.That(navigation.View.transform.position.y, Is.EqualTo(1.65).Within(.08));
            yield return null;
            var renderer = scene.Nodes["NR_Monitor_Display"].GetComponent<Renderer>();
            Assert.That(renderer.sharedMaterial.GetTexture("_BaseMap"), Is.TypeOf<Texture2D>());
        }
    }
}
#endif
