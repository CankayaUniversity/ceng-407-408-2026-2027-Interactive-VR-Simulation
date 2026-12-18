#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
        string dataFolder, savedData;
        [UnityTearDown] public IEnumerator CleanUp()
        {
            scene?.Dispose(); if (player != null) Object.Destroy(player);
            if (testWindow != null) testWindow.Close();
            if (dataFolder != null)
            {
                yield return null;
                System.Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
                try { if (Directory.Exists(dataFolder)) Directory.Delete(dataFolder, true); }
                catch (IOException) { }
            }
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
        // Studio's settings, recent scenes and pictures go to an empty folder, never to the user's own data. Set after
        // entering play mode, which reloads the domain.
        void UseTemporaryData()
        {
            savedData = System.Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioRoomTest-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dataFolder);
            System.Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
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
            UseTemporaryData();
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
            UseTemporaryData();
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
            // A shown button first (Preview's control bar and the Editor's toolbar both have "Editor"), else the first one.
            Button FindButton(string text)
            {
                var matches = ui.Query<Button>().ToList().Where(b => b.text == text).ToList();
                return matches.FirstOrDefault(UiTestHelpers.IsShown) ?? matches.First();
            }
            // Preview hides the toolbar and shows the control bar: the other mode's buttons take the keyboard only
            // after the next style pass.
            IEnumerator SwitchTo(string mode)
            {
                float until = Time.realtimeSinceStartup + 5f;
                while (!FindButton(mode).canGrabFocus && Time.realtimeSinceStartup < until) { testWindow.Repaint(); yield return null; }
                Submit(FindButton(mode));
                for (int frame = 0; frame < 3; frame++) { testWindow.Repaint(); yield return null; }
            }
            Submit(ui.Query(className: "scene-item").ToList().First(e => e.name == "nursing-skills-room"));
            var nav = player.GetComponentInChildren<DesktopNavigation>();
            Assert.That(ui.Q(className: "pin-layer"), Is.Not.Null, "The pin rises from the scene strip");
            // The scene opens once the pin has covered the window (1.9 s) and the pin has faded (0.5 s).
            float deadline = Time.realtimeSinceStartup + 90f;
            while ((!nav.Ready || ui.Q(className: "pin-layer") != null) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(nav.Ready, Is.True, ui.Q<Label>(className: "status").text);
            Assert.That(ui.Q(className: "pin-layer"), Is.Null, "The pin fades once the room shows");
            Assert.That(ui.Q(className: "workspace").style.display.value, Is.EqualTo(DisplayStyle.Flex), "The nursing room in the scene strip");
            yield return null;
            const string backrest = "Adjust the bed backrest";
            IEnumerator SelectLesson(string title = backrest, string menuButton = "Training ▾")
            {
                // In Preview the control bar's Training opens one menu with the trainings, then the exams. The bar
                // comes back a frame after a training card closes, so the layout decides, not the bar.
                var hapTraining = ui.Q<Button>("hap-training");
                if (ui.ClassListContains("scene--immersive"))
                {
                    float until = Time.realtimeSinceStartup + 5f;
                    while (!hapTraining.canGrabFocus && Time.realtimeSinceStartup < until) { testWindow.Repaint(); yield return null; }
                    Submit(hapTraining);
                    yield return null;
                    yield return UiTestHelpers.ChooseMenuRow(ui, title, menuButton == "Exam ▾" ? "Exam" : "Training");
                    yield break;
                }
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
            yield return SwitchTo("Editor");
            Assert.That(ui.Q(className: "training-card"), Is.Null);
            yield return SelectLesson();
            var target = ui.Query<DropdownField>().ToList().First(field => field.label == "Target backrest angle");
            target.index = 2;
            Submit(FindButton("Apply training"));
            yield return SwitchTo("Preview");
            yield return SelectLesson();
            Assert.That(ui.Q<Label>(className: "training-angle").text, Does.Contain("Target  45°"));
            yield return SwitchTo("Editor");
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
            yield return SwitchTo("Preview");
            yield return SelectLesson();
            Assert.That(ui.Q<Label>(className: "training-angle").text, Does.Contain("Target  45°"));
            yield return SwitchTo("Editor");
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
            yield return SwitchTo("Preview");

            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            var monitorView = room.editor.zones.Single(z => z.id == monitor.zoneId).camera;
            // Preview draws the points as small dots (the Editor keeps the numbered pins).
            nav.Apply(new WorkplaceStudio.Core.Pose
            {
                position = new[] { monitorView.position[0], monitorView.position[1], monitorView.position[2] + 3f },
                target = monitorView.target, fovDegrees = monitorView.fovDegrees
            });
            yield return null;
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("dot-nursing-monitor-point")), Is.False);

            nav.Apply(monitorView);
            testWindow.Repaint();
            float monitorLayout = Time.realtimeSinceStartup + .35f;
            while (Time.realtimeSinceStartup < monitorLayout) yield return null;
            var monitorPin = ui.Q<Button>("dot-nursing-monitor-point");
            Assert.That(UiTestHelpers.IsShown(monitorPin), Is.True, "The monitor's dot does not show: " +
                string.Join(", ", ui.Query<Button>().ToList().Where(b => (b.ClassListContains("scene-dot") || b.ClassListContains("scene-cluster")) && UiTestHelpers.IsShown(b)).Select(b => b.name)));
            Assert.That(monitorPin.worldBound.width, Is.GreaterThan(0));
            Assert.That(testWindow.rootVisualElement.panel.Pick(monitorPin.worldBound.center), Is.EqualTo(monitorPin));
            var eyeBeforeClick = nav.View.transform.position;
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = monitorPin.worldBound.center, button = 0 });
            yield return null;
            var inspector = ui.Q(className: "inspector");
            // Preview shows the point in its card beside it; the Editor and the practice room keep the Inspector.
            var sceneCard = ui.Q(className: "point-card--scene");
            VisualElement Details() => UiTestHelpers.IsShown(sceneCard) ? sceneCard : inspector;
            string DetailsTitle() => Details() == sceneCard ? sceneCard.Q<Label>(className: "point-card-title")?.text : inspector.Q<Label>(className: "panel-title")?.text;
            Assert.That(UiTestHelpers.IsShown(sceneCard), Is.True, "Clicking the monitor's point opened no card.");
            Assert.That(UiTestHelpers.IsShown(inspector), Is.False, "The Inspector opened in Preview.");
            Assert.That(sceneCard.Q<Label>(className: "point-card-title").text, Is.EqualTo(monitor.title));
            Assert.That(sceneCard.Q<Label>(className: "point-card-text").text, Is.EqualTo(monitor.description));
            Assert.That(nav.View.transform.position, Is.EqualTo(eyeBeforeClick));
            Submit(sceneCard.Q<Button>("point-card-close"));

            yield return SwitchTo("Editor");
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
            yield return SwitchTo("Preview");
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
            // On the card a YouTube video is a still picture until it is enlarged.
            Assert.That(sceneCard.Q(className: "hotspot-video-still"), Is.Not.Null, "The card shows no still of the YouTube video.");
            Assert.That(sceneCard.Q<Label>(className: "point-card-title").text, Is.EqualTo(monitor.title));
            Assert.That(sceneCard.Query<Button>().ToList().Any(b => b.text == "Switch off"), Is.False);
            Submit(sceneCard.Q<Button>("point-card-close"));
            yield return null;
            Submit(ui.Q<Button>("dot-nursing-monitor-point"));
            Assert.That(sceneCard.Q(className: "hotspot-video-still"), Is.Not.Null);
            Submit(FindButton("Enlarge video"));
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Not.Null);
            Submit(FindButton("Close video"));
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Null);
            Assert.That(sceneCard.Q(className: "hotspot-video-still"), Is.Not.Null, "Closing the large video took the still off the card.");
            Submit(sceneCard.Q<Button>("point-card-close"));

            var hospitalRig = Object.FindAnyObjectByType<EquipmentRig>();
            var hospitalAngle = hospitalRig.Session.Read("bed-01").BackrestDegrees;
            WorkplaceStudio.Core.Pose viewBeforeHotspot = null;
            IEnumerator SelectEquipmentHotspot(string title)
            {
                var spot = room.editor.hotspots.Single(item => item.title == title);
                var closeUp = room.editor.zones.Single(zone => zone.id == spot.zoneId).camera;
                if (title != "Bed controls")
                {
                    // Approach along the saved view's line of sight so another
                    // device across the room does not block the camera transition.
                    var target = Coordinates.ToUnity(closeUp.target);
                    var eye = Coordinates.ToUnity(closeUp.position);
                    nav.Apply(new WorkplaceStudio.Core.Pose
                    {
                        position = Coordinates.ToSource(eye + (eye - target).normalized * .35f),
                        target = closeUp.target,
                        fovDegrees = 64
                    });
                }
                viewBeforeHotspot = nav.Capture();
                var pointItem = ui.Query<Button>(className: "point-item").ToList().Single(b => b.text == "• " + title);
                if (ui.ClassListContains("scene--immersive"))
                {
                    // Preview's areas and points are in the list that List on the control bar opens.
                    Submit(ui.Q<Button>("hap-list"));
                    float listOpen = Time.realtimeSinceStartup + 2f;
                    while (!pointItem.canGrabFocus && Time.realtimeSinceStartup < listOpen) { testWindow.Repaint(); yield return null; }
                }
                Submit(pointItem);
                float until = Time.realtimeSinceStartup + 5f;
                while (DetailsTitle() != title && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(DetailsTitle(), Is.EqualTo(title));
                // The card changes at once; the camera may still be on its way.
                float glide = Time.realtimeSinceStartup + 5f;
                while (nav.Moving && Time.realtimeSinceStartup < glide) yield return null;
                // Where the card has no room beside its point only a label shows; pressing it opens the card.
                for (int frame = 0; frame < 30 && !sceneCard.parent.ClassListContains("point-layer--shown"); frame++) { testWindow.Repaint(); yield return null; }
                var cardLabel = sceneCard.parent.Q(className: "point-label");
                if (UiTestHelpers.IsShown(cardLabel))
                {
                    foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                        testWindow.SendEvent(new Event { type = type, mousePosition = cardLabel.worldBound.center, button = 0 });
                    yield return null;
                }
                // The list's rule (PointMove): the camera stays while the point is on the screen and the area is the
                // active one; otherwise it opens the area's view or turns to the point from it, both at its field of view.
                bool stayed = Vector3.Distance(nav.View.transform.position, Coordinates.ToUnity(viewBeforeHotspot.position)) < .001f &&
                    Mathf.Abs(nav.View.fieldOfView - viewBeforeHotspot.fovDegrees) < .01f;
                if (stayed)
                {
                    var onScreen = nav.View.WorldToViewportPoint(player.GetComponent<DesktopBootstrap>().PointWorldPosition(spot));
                    Assert.That(onScreen.z > 0 && onScreen.x >= 0 && onScreen.x <= 1 && onScreen.y >= 0 && onScreen.y <= 1, Is.True,
                        title + " was off the screen and the camera did not move.");
                }
                else Assert.That(nav.View.fieldOfView, Is.EqualTo(closeUp.fovDegrees).Within(.01f), title + " must open its close-up.");
            }
            void ReturnFromEquipmentTraining()
            {
                Submit(FindButton("←  Back to environment"));
                Assert.That(hospitalRig.gameObject.activeInHierarchy, Is.True);
                Assert.That(ui.ClassListContains("equipment-practice-active"), Is.False);
                var eye = Coordinates.ToUnity(viewBeforeHotspot.position);
                var direction = Coordinates.ToUnity(viewBeforeHotspot.target) - eye;
                Assert.That(Vector3.Distance(nav.View.transform.position, eye), Is.LessThan(.001f));
                Assert.That(Vector3.Angle(nav.View.transform.forward, direction), Is.LessThan(.1f));
                Assert.That(nav.View.fieldOfView, Is.EqualTo(viewBeforeHotspot.fovDegrees).Within(.01f));
            }
            IEnumerator EnterEquipmentTraining(string id)
            {
                var practiceFrom = Details() == sceneCard ? sceneCard.Q(className: "point-card-details") : inspector;
                Submit(practiceFrom.Query<Button>().ToList().Single(b => b.text == "Training"));
                float until = Time.realtimeSinceStartup + 10f;
                while (!ui.ClassListContains("equipment-practice-active") && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.That(ui.ClassListContains("equipment-practice-active"), Is.True, ui.Q<Label>(className: "status").text);
                Assert.That(hospitalRig.gameObject.activeInHierarchy, Is.False);
                Assert.That(ui.Q(className: "sidebar").style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.False, "The control bar shows in the practice room.");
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
            nav.Apply(views[0]);
            yield return SelectEquipmentHotspot("Bed controls");
            yield return ClickRaiseKey(hospitalRig);
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(hospitalAngle));
            Assert.That(Details().Query<Button>().ToList().Any(b => b.text == "Raise backrest +15°"), Is.False);
            // The room bed shows the brake pedals, height keys and curtain, but none of them is a control there.
            Assert.That(hospitalRig.GetComponentsInChildren<BedDetail>(true).Length, Is.EqualTo(1));
            Assert.That(hospitalRig.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("Brake pedal ")), Is.EqualTo(4));
            Assert.That(hospitalRig.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bed height up key"), Is.True);
            Assert.That(hospitalRig.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Curtain fabric"), Is.True);
            Assert.That(hospitalRig.GetComponentsInChildren<BedControl>(true), Is.Empty);
            Assert.That(hospitalRig.Practice, Is.False);
            // The oxygen flowmeter, waste containers and blood pressure unit are built in the room, display-only.
            foreach (var node in new[] { "NR_Oxygen", "NR_Waste", "NR_BloodPressure" })
                Assert.That(hospitalRig.GetComponentsInChildren<EquipmentVisual>(true).Count(v => v.name == node), Is.EqualTo(1), node);
            Assert.That(hospitalRig.GetComponentsInChildren<DeviceControl>(true), Is.Empty);
            foreach (var replaced in new[] { "Sanitizer dispenser", "Waste bin", "Waste bin lid", "Service port.001", "Service socket.001" })
                Assert.That(hospitalRig.GetComponentsInChildren<Transform>(true).Single(t => t.name == replaced).gameObject.activeSelf, Is.False, replaced);
            Assert.That(hospitalRig.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bedside hand-rub dispenser"), Is.False);
            var roomOxygen = hospitalRig.Session.Read("oxygen-01");
            Assert.That(roomOxygen.FlowmeterConnected && !roomOxygen.CannulaConnected && roomOxygen.FlowLitresPerMinute == 0, Is.True);
            var parked = hospitalRig.Session.Read("bed-01");
            Assert.That(parked.BrakeLocked && parked.BedHeight == 0 && !parked.CurtainClosed, Is.True);
            yield return EnterEquipmentTraining("bed-01");
            var roomRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Assert.That(roomRig.Practice, Is.True);
            var pikoSpot = roomRig.transform.Find("Piko training spot");
            Assert.That(pikoSpot, Is.Not.Null);
            Assert.That(pikoSpot.GetComponentsInChildren<Renderer>(), Is.Empty, "Piko appears only when there is a hint.");
            Assert.That(inspector.Q<Label>(className: "training-heading")?.text, Is.EqualTo("Prepare the bed for a procedure"));
            var practiceStart = roomRig.Session.Read("bed-01");
            Assert.That(practiceStart.BrakeLocked || practiceStart.CurtainClosed || practiceStart.BedHeight != 0, Is.False);
            int practiceAngle = practiceStart.BackrestDegrees;
            // The task starts with hand hygiene at the stand beside the bed.
            Assert.That(roomRig.GetComponentInChildren<HandRubStand>(), Is.Not.Null);
            Submit(FindButton("Use the hand-rub stand"));
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.text, Does.StartWith("Hands cleaned"));
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 0"));
            (Vector3, Transform) Centre(Component part) => (part.GetComponent<Renderer>().bounds.center, part.transform);
            // Points on a runtime mesh: the midpoint of each pair of neighbouring vertices.
            IEnumerable<(Vector3, Transform)> Surface(string name)
            {
                var part = roomRig.GetComponentsInChildren<Transform>().Single(t => t.name == name);
                var vertices = part.GetComponent<MeshFilter>().sharedMesh.vertices;
                for (int i = 0; i + 1 < vertices.Length; i += 16) yield return (part.TransformPoint((vertices[i] + vertices[i + 1]) * .5f), part);
            }
            IEnumerable<(Vector3, Transform)> Controls(EquipmentAction action) =>
                roomRig.GetComponentsInChildren<BedControl>().Where(c => c.Action == action && c.GetComponent<Renderer>() != null).Select(Centre);
            // Clicks the first candidate point that is in view and not hidden by another part.
            IEnumerator ClickAt(IEnumerable<(Vector3 point, Transform part)> targets, string what)
            {
                testWindow.Repaint();
                float until = Time.realtimeSinceStartup + .35f;
                while (Time.realtimeSinceStartup < until) yield return null;
                var tried = new List<string>();
                foreach (var (point, part) in targets)
                {
                    var viewport = nav.View.WorldToViewportPoint(point);
                    tried.Add(part.name + " " + point.ToString("F2") + " vp " + viewport.ToString("F2"));
                    if (viewport.z <= 0 || viewport.x < .03f || viewport.x > .97f || viewport.y < .03f || viewport.y > .97f) continue;
                    bool hitSomething = Physics.Raycast(nav.View.ViewportPointToRay(viewport), out var hit, 200f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore);
                    tried[tried.Count - 1] += " hit " + (hitSomething ? hit.transform.name : "nothing");
                    if (!hitSomething || hit.transform != part) continue;
                    var click = stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, stage.contentRect.height * (1 - viewport.y)));
                    if (testWindow.rootVisualElement.panel.Pick(click) != stage) continue;
                    foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                        testWindow.SendEvent(new Event { type = type, mousePosition = click, button = 0 });
                    yield return null;
                    yield break;
                }
                Assert.Fail("No visible " + what + " to click. Camera " + nav.View.transform.position.ToString("F2") + "; " + string.Join("; ", tried));
            }
            // With the brake released the handset is refused, and the task counts it as a mistake.
            yield return ClickRaiseKey(roomRig);
            Assert.That(roomRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(practiceAngle));
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 1"));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            yield return ClickRaiseKey(roomRig);
            var brakeHighlight = stage.Q(className: "piko-control-highlight");
            Assert.That(brakeHighlight, Is.Not.Null);
            testWindow.Repaint();
            yield return null;
            Assert.That(brakeHighlight.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(brakeHighlight.pickingMode, Is.EqualTo(PickingMode.Ignore));
            bool pedalMarked = roomRig.GetComponentsInChildren<BedControl>()
                .Where(control => control.Action == EquipmentAction.ToggleBrake).Any(pedal =>
            {
                var point = nav.View.WorldToViewportPoint(pedal.GetComponent<Renderer>().bounds.center);
                var projected = stage.LocalToWorld(new Vector2(point.x * stage.contentRect.width, (1 - point.y) * stage.contentRect.height));
                return point.z > 0 && brakeHighlight.worldBound.Contains(projected);
            });
            Assert.That(pedalMarked, Is.True, "The highlight must follow a brake pedal rather than the refused handset key.");
            yield return ClickAt(Controls(EquipmentAction.ToggleBrake), "brake pedal");
            Assert.That(roomRig.Session.Read("bed-01").BrakeLocked, Is.True);
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            yield return ClickRaiseKey(roomRig);
            Assert.That(roomRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(practiceAngle + 15));
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(hospitalAngle));
            // Clicking the movable side rail lowers it, clicking it again raises it.
            IEnumerator ClickRail()
            {
                testWindow.Repaint();
                float until = Time.realtimeSinceStartup + .35f;
                while (Time.realtimeSinceStartup < until) yield return null;
                var railPart = roomRig.GetComponentsInChildren<Transform>().Single(t => t.name == "Side safety rail");
                var railViewport = nav.View.WorldToViewportPoint(railPart.GetComponent<Renderer>().bounds.center);
                Assert.That(Physics.Raycast(nav.View.ViewportPointToRay(railViewport), out var railHit, 200f,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True);
                Assert.That(railHit.transform.IsChildOf(roomRig.GetComponentsInChildren<Transform>().Single(t => t.name == "NR_Bed_Rail")), Is.True,
                    "The rail was hidden by " + railHit.transform.name);
                var railClick = stage.LocalToWorld(new Vector2(stage.contentRect.width * railViewport.x, stage.contentRect.height * (1 - railViewport.y)));
                foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                    testWindow.SendEvent(new Event { type = type, mousePosition = railClick, button = 0 });
                yield return null;
            }
            bool railLowered = roomRig.Session.Read("bed-01").RailLowered;
            yield return ClickRail();
            Assert.That(roomRig.Session.Read("bed-01").RailLowered, Is.EqualTo(!railLowered));
            Assert.That(hospitalRig.Session.Read("bed-01").RailLowered, Is.EqualTo(railLowered));
            float railSettle = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < railSettle) yield return null;
            yield return ClickRail();
            Assert.That(roomRig.Session.Read("bed-01").RailLowered, Is.EqualTo(railLowered));
            // The rail clicks were valid controls, but the task still wants the curtain.
            testWindow.Repaint();
            float cueDeadline = Time.realtimeSinceStartup + .25f;
            while (Time.realtimeSinceStartup < cueDeadline) yield return null;
            var curtainHighlight = stage.Q(className: "piko-control-highlight");
            Assert.That(curtainHighlight, Is.Not.Null);
            Assert.That(curtainHighlight.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(FindButton("Close curtain").ClassListContains("piko-practice-control"), Is.True);
            Rect CheckPikoCorner(bool roomModel = false)
            {
                var overlay = stage.Q(className: "piko-practice-help");
                Assert.That(overlay.ClassListContains("visible"), Is.True);
                var portrait = overlay.Q<Image>(className: "piko-practice-portrait");
                var card = overlay.Q(className: "piko-practice-card");
                Assert.That(portrait.image, Is.Not.Null);
                Assert.That(overlay.Q<Label>(className: "piko-practice-message").text, Is.Not.Empty);
                if (roomModel) Assert.That(portrait.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                else Assert.That(card.worldBound.xMax, Is.LessThan(portrait.worldBound.xMin));
                Assert.That(stage.worldBound.xMax - overlay.worldBound.xMax, Is.EqualTo(18).Within(2));
                Assert.That(stage.worldBound.yMax - overlay.worldBound.yMax, Is.EqualTo(22).Within(2));
                Assert.That(ui.panel.Pick(card.worldBound.center), Is.EqualTo(stage), "The speech bubble must pass clicks through to the room.");
                return overlay.worldBound;
            }

            bool OnHighlight(VisualElement highlight, Vector3 world)
            {
                var viewport = nav.View.WorldToViewportPoint(world);
                var pixel = stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, (1 - viewport.y) * stage.contentRect.height));
                return viewport.z > 0 && highlight.worldBound.Contains(pixel);
            }
            // The track mesh has long straight spans between vertices. Cast through the ring to
            // verify it marks the clickable surface even when it falls between mesh vertices.
            var curtainControls = roomRig.GetComponentsInChildren<BedControl>().Where(c => c.Action == EquipmentAction.ToggleCurtain)
                .Select(c => c.GetComponent<Collider>()).ToArray();
            var marker = curtainHighlight.worldBound;
            bool curtainMarked = false;
            for (int row = 0; row <= 6 && !curtainMarked; row++)
                for (int col = 0; col <= 6 && !curtainMarked; col++)
                {
                    var panel = new Vector2(Mathf.Lerp(marker.xMin, marker.xMax, col / 6f), Mathf.Lerp(marker.yMin, marker.yMax, row / 6f));
                    var pixel = stage.WorldToLocal(panel);
                    var ray = nav.View.ViewportPointToRay(new Vector3(pixel.x / stage.contentRect.width, 1 - pixel.y / stage.contentRect.height));
                    curtainMarked = curtainControls.Any(collider => collider.Raycast(ray, out _, 100f));
                }
            Assert.That(curtainMarked, Is.True, "The yellow highlight must mark the fabric or a clickable section of its track.");

            // The bed-height key lifts the frame, and the curtain closes when clicked.
            var platform = roomRig.GetComponentsInChildren<Transform>().Single(t => t.name == "Bed platform");
            float platformLow = platform.localPosition.y;
            yield return ClickAt(Controls(EquipmentAction.RaiseBed), "bed-height key");
            Assert.That(roomRig.Session.Read("bed-01").BedHeight, Is.EqualTo(1));
            float liftSettle = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < liftSettle) yield return null;
            Assert.That(platform.localPosition.y - platformLow, Is.EqualTo(.08f).Within(.005f));
            yield return ClickAt(Surface("Curtain fabric").Concat(Surface("Curtain track")), "curtain");
            Assert.That(roomRig.Session.Read("bed-01").CurtainClosed, Is.True);
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            Submit(FindButton("Raise backrest +15°"));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            Submit(FindButton("Lower backrest −15°"));
            testWindow.Repaint();
            yield return null;
            yield return null;
            var heightHighlight = stage.Q(className: "piko-control-highlight");
            Assert.That(heightHighlight, Is.Not.Null);
            Assert.That(heightHighlight.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            var heightKey = roomRig.GetComponentsInChildren<BedControl>().Single(c => c.Action == EquipmentAction.RaiseBed);
            Assert.That(OnHighlight(heightHighlight, heightKey.GetComponent<Renderer>().bounds.center), Is.True);
            // Piko's entrance takes .78 s (PikoPracticePresentation.ArrivalSeconds); leave room for a slow frame.
            yield return Settle(1f);
            // The entrance runs on the game's frames, which can fall behind the clock: Piko has arrived once three frames
            // pass without it moving.
            var arriving = pikoSpot.Find("Piko training model");
            int stillFrames = 0, lastFrame = Time.frameCount;
            var lastPosition = arriving != null ? arriving.position : Vector3.zero;
            for (float until = Time.realtimeSinceStartup + 5f; arriving != null && stillFrames < 3 && Time.realtimeSinceStartup < until;)
            {
                yield return null;
                if (Time.frameCount == lastFrame) continue;
                lastFrame = Time.frameCount;
                stillFrames = arriving.position == lastPosition ? stillFrames + 1 : 0;
                lastPosition = arriving.position;
            }
            var corner = CheckPikoCorner(roomModel: true);
            var roomPiko = pikoSpot.Find("Piko training model");
            Assert.That(roomPiko, Is.Not.Null);
            Assert.That(roomPiko.gameObject.activeInHierarchy, Is.True);
            Assert.That(roomPiko.GetComponentsInChildren<Collider>(), Is.Empty, "Piko cannot intercept movement or device controls.");
            var pikoRenderers = roomPiko.GetComponentsInChildren<Renderer>();
            Assert.That(pikoRenderers, Is.Not.Empty);
            Assert.That(pikoRenderers.All(renderer => (nav.View.cullingMask & (1 << renderer.gameObject.layer)) != 0), Is.True);
            var positionInRoom = roomPiko.position;
            var rotationInRoom = roomPiko.rotation;
            var pikoInView = nav.View.WorldToViewportPoint(pikoSpot.position);
            Assert.That(pikoInView.x, Is.InRange(.55f, .97f), $"Piko should be on the right of the entry view: {pikoInView}.");
            Assert.That(pikoInView.y, Is.InRange(.1f, .9f));
            Assert.That(pikoInView.z, Is.GreaterThan(0));
            Assert.That(Physics.Linecast(nav.View.transform.position, pikoSpot.position, out var obstruction,
                ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.False, $"Piko is hidden behind {obstruction.transform}.");
            var viewBeforeWalking = nav.Capture();
            var startOfWalk = nav.transform.position;
            for (int i = 0; i < 6; i++)
            {
                nav.MoveWalking(nav.transform.right, false, .05f);
                yield return null;
            }
            Assert.That(Vector3.Distance(startOfWalk, nav.transform.position), Is.GreaterThan(.15f));
            var eye = nav.View.transform.position;
            var away = eye - nav.View.transform.forward * 2;
            nav.Apply(new WorkplaceStudio.Core.Pose { position = Coordinates.ToSource(eye), target = Coordinates.ToSource(away), fovDegrees = viewBeforeWalking.fovDegrees });
            yield return Settle(.25f);
            Assert.That(CheckPikoCorner(roomModel: true), Is.EqualTo(corner), "The speech bubble stays in the same corner as the learner turns.");
            Assert.That(roomPiko.position, Is.EqualTo(positionInRoom), "Piko's position belongs to the room, not the view.");
            Assert.That(roomPiko.rotation, Is.EqualTo(rotationInRoom));
            nav.Apply(viewBeforeWalking);
            yield return null;
            Assert.That(FindButton("Raise bed ▲").ClassListContains("piko-practice-control"), Is.True);
            Submit(FindButton("Raise bed ▲"));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            Assert.That(roomPiko.gameObject.activeInHierarchy, Is.False);
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 8"));
            var roomBed = hospitalRig.Session.Read("bed-01");
            Assert.That(roomBed.BrakeLocked && roomBed.BedHeight == 0 && !roomBed.CurtainClosed, Is.True, "The room bed is unaffected.");
            // The bed room can be walked like the main room: a solid floor, walls that stop the body.
            Assert.That(ui.ClassListContains("practice-walkable"), Is.True);
            Assert.That(nav.Spectator, Is.False);
            var bedShell = roomRig.transform.Find("Training room shell");
            Assert.That(bedShell.Find("Floor").GetComponent<Collider>().enabled, Is.True);
            Assert.That(bedShell.Find("Back wall").GetComponent<Collider>().enabled, Is.True);
            Assert.That(nav.View.transform.position.y, Is.EqualTo(nav.EyeHeight).Within(.05f));
            float halfX = Mathf.Abs(bedShell.Find("Right wall").localPosition.x), halfZ = Mathf.Abs(bedShell.Find("Back wall").localPosition.z);
            var walkStart = nav.transform.position;
            for (int step = 0; step < 6; step++) { nav.MoveWalking(-nav.transform.forward, false, .05f); yield return null; }
            Assert.That(Vector3.ProjectOnPlane(nav.transform.position - walkStart, Vector3.up).magnitude, Is.GreaterThan(.2f));
            for (int step = 0; step < 300; step++) { nav.MoveWalking(-nav.transform.forward, true, .05f); if (step % 10 == 0) yield return null; }
            Assert.That(Mathf.Abs(nav.transform.position.x), Is.LessThan(halfX));
            Assert.That(Mathf.Abs(nav.transform.position.z), Is.LessThan(halfZ));
            Assert.That(nav.View.transform.position.y, Is.EqualTo(nav.EyeHeight).Within(.1f), "The body must stay on the floor.");
            ReturnFromEquipmentTraining();
            Assert.That(roomPiko == null || !roomPiko.gameObject.activeInHierarchy, Is.True);
            yield return Settle(.15f);
            Assert.That(roomPiko == null, Is.True, "Leaving the room removes its 3D Piko.");
            Assert.That(Details().Query<Button>().ToList().First(b => b.text == "Training").enabledSelf, Is.True);

            // Enter again after choosing a view manually. Only automatic close-ups
            // should be unwound when returning from training.
            nav.Apply(views[1]);
            viewBeforeHotspot = nav.Capture();
            yield return EnterEquipmentTraining("bed-01");
            // An instructor rearranges the bed task in the training room and saves it with the project.
            var savedProjects = Path.Combine(Path.GetTempPath(), "WorkplaceStudioTaskTest-" + System.Guid.NewGuid().ToString("N"));
            System.Environment.SetEnvironmentVariable("WORKPLACE_STUDIO_PROJECTS", savedProjects);
            try
            {
                Assert.That(inspector.Q(className: "practice-custom-chip"), Is.Null);
                Submit(FindButton("Edit task"));
                yield return null;
                var editor = ui.Q(className: "task-editor");
                Assert.That(editor, Is.Not.Null);
                List<VisualElement> Rows() => ui.Q(className: "task-editor").Query(className: "task-step").ToList();
                Button RowButton(int row, string text) => Rows()[row].Query<Button>().ToList().First(b => b.text == text);
                Assert.That(Rows().Count, Is.EqualTo(7));
                Assert.That(ui.Q(className: "task-editor").Query(className: "task-warning").ToList(), Is.Empty);
                // Remove both curtain steps, set the backrest to 60°, then move it before the brake.
                Submit(RowButton(6, "×"));
                Submit(RowButton(2, "×"));
                Assert.That(Rows().Count, Is.EqualTo(5));
                Submit(RowButton(3, "60°"));
                Submit(RowButton(3, "▲"));
                Submit(RowButton(2, "▲"));
                Assert.That(Rows()[1].Q<DropdownField>().value, Is.EqualTo("Set the backrest"));
                Assert.That(Rows()[1].Query<Label>(className: "task-warning-text").ToList().Any(l => l.text.Contains("brake")), Is.True,
                    "Moving the bed before the brake is locked is pointed out.");
                Submit(RowButton(1, "▼"));
                Assert.That(Rows()[2].Q<Label>(className: "task-step-preview").text, Does.Contain("60°"));
                Submit(FindButton("+  Add a step"));
                Submit(FindButton("Lower the side rail"));
                Assert.That(Rows().Count, Is.EqualTo(6));
                Submit(FindButton("Save task"));
                yield return null;
                Assert.That(ui.Q(className: "task-editor"), Is.Null);
                Assert.That(inspector.Q(className: "practice-custom-chip"), Is.Not.Null);
                var customSteps = inspector.Query<Label>(className: "practice-step").ToList();
                Assert.That(customSteps.Count, Is.EqualTo(6));
                Assert.That(customSteps[2].text, Does.Contain("60°"));
                Assert.That(customSteps[5].text, Does.Contain("side rail"));
                Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 0"));
                var savedFile = Directory.GetFiles(savedProjects, "project.json", SearchOption.AllDirectories).Single();
                var savedBed = ProjectStore.Open(Path.GetDirectoryName(savedFile)).equipment.Single(e => e.id == "bed-01");
                Assert.That(savedBed.task.Select(s => s.action), Is.EqualTo(new[] { BedTask.CleanHands, BedTask.LockBrake, BedTask.Backrest,
                    BedTask.BedHeight, BedTask.BedHeight, BedTask.LowerRail }));
                Assert.That(savedBed.task[2].value, Is.EqualTo(60));

                // Restore the standard task again.
                Submit(FindButton("Edit task"));
                yield return null;
                Submit(FindButton("Restore standard task"));
                Assert.That(Rows().Count, Is.EqualTo(7));
                Submit(FindButton("Save task"));
                yield return null;
                Assert.That(inspector.Q(className: "practice-custom-chip"), Is.Null);
                Assert.That(inspector.Query<Label>(className: "practice-step").ToList().Count, Is.EqualTo(7));
                Assert.That(ProjectStore.Open(Path.GetDirectoryName(savedFile)).equipment.Single(e => e.id == "bed-01").task, Is.Null);
            }
            finally
            {
                // The folder is removed after the nurse call task below, which saves the same project again.
                System.Environment.SetEnvironmentVariable("WORKPLACE_STUDIO_PROJECTS", null);
            }
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Infusion pump");
            Assert.That(Details().Query<Button>().ToList().Any(b => b.text == "Switch on"), Is.False);
            yield return EnterEquipmentTraining("pump-01");
            var pumpRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Assert.That(ui.ClassListContains("practice-walkable"), Is.False);
            Assert.That(inspector.Q(className: "practice-guide"), Is.Not.Null);
            // The set, the rate and start/pause are used on the pump itself, not from the panel.
            foreach (var removed in new[] { "Switch on", "Start demo", "Load infusion set", "Rate +25 mL/h", "Rate −25 mL/h", "Use the hand-rub stand" })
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
            // The set glides on the game's frames, which can fall behind the clock: wait until it is there, up to five seconds.
            IEnumerator SetAt(System.Func<Vector3> place)
            {
                for (float until = Time.realtimeSinceStartup + 5f; Vector3.Distance(infusionSet.transform.position, place()) >= .01f && Time.realtimeSinceStartup < until;) yield return null;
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

            Assert.That(pumpRig.GetComponentInChildren<HandRubStand>(), Is.Null);
            var steps = inspector.Query<Label>(className: "practice-step").ToList();
            Assert.That(steps.Count, Is.EqualTo(6));
            Assert.That(steps[0].text, Does.Contain("Switch on the pump"));
            Assert.That(steps[0].ClassListContains("current"), Is.True);
            var display = pumpRig.GetComponentInChildren<EquipmentDisplay>().GetComponent<Renderer>().bounds;
            float displayHeight = nav.View.WorldToViewportPoint(new Vector3(display.center.x, display.max.y, display.center.z)).y -
                                  nav.View.WorldToViewportPoint(new Vector3(display.center.x, display.min.y, display.center.z)).y;
            Assert.That(displayHeight, Is.GreaterThan(.12f), "The camera should frame the pump closely enough to read its display.");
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
            yield return SetAt(() => infusionSet.TrayPosition);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.TrayPosition), Is.LessThan(.01f));
            yield return DragSetTo(infusionSet.SlotPosition);
            Assert.That(FindButton("Open door").ClassListContains("piko-practice-control"), Is.True);
            yield return Settle(.5f);
            Assert.That(stage.Q(className: "piko-control-highlight").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return ClickPart(pumpRoot.Find("NR_Pump_Door"));
            Assert.That(pumpState().DoorOpen, Is.True);
            yield return Settle(1.2f);
            yield return DragSetTo(infusionSet.SlotPosition);
            Assert.That(pumpState().SetLoaded, Is.True);
            yield return SetAt(() => infusionSet.SlotPosition);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.SlotPosition), Is.LessThan(.01f));
            Submit(FindButton("Close door"));
            Assert.That(pumpState().DoorOpen, Is.False);
            foreach (int rate in new[] { 25, 50, 75, 100 })
            {
                yield return ClickPart(PumpKeyFor(PumpKeyRole.IncreaseRate).transform);
                Assert.That(pumpState().RateMlPerHour, Is.EqualTo(rate));
            }
            Assert.That(pumpState().RateMlPerHour, Is.EqualTo(100));
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Start).transform);
            Assert.That(pumpState().Running, Is.True);
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.ClassListContains("success"), Is.True);
            Assert.That(inspector.Q<Label>(className: "practice-mistakes").text, Is.EqualTo("Mistakes: 3"));
            Assert.That(hospitalRig.Session.Read("pump-01").Running, Is.False);
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Pause).transform);
            Assert.That(pumpState().Running, Is.False);
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Power).transform);
            Assert.That(pumpState().Powered, Is.False);
            Submit(FindButton("Practise again"));
            Assert.That(pumpState().Powered, Is.False);
            Assert.That(pumpState().SetLoaded, Is.False);
            yield return SetAt(() => infusionSet.TrayPosition);
            Assert.That(Vector3.Distance(infusionSet.transform.position, infusionSet.TrayPosition), Is.LessThan(.01f));
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Patient monitor");
            yield return EnterEquipmentTraining("monitor-01");
            var monitorRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Submit(FindButton("Use the hand-rub stand"));
            Submit(FindButton("Start alarm demo"));
            var monitorAlarm = monitorRig.Session.Read("monitor-01").Alarm;
            Assert.That(monitorAlarm, Is.Not.Null);
            var pikoHelp = ui.Q(className: "piko-practice-help");
            Button WrongMonitorAnswer() => inspector.Q(className: "practice-choices").Query<Button>().ToList()
                .First(b => b.text != MonitorAlarms.Title(monitorAlarm));
            Submit(WrongMonitorAnswer());
            Assert.That(pikoHelp.ClassListContains("visible"), Is.False);
            Submit(WrongMonitorAnswer());
            Assert.That(pikoHelp.ClassListContains("visible"), Is.True);
            Assert.That(ui.Q<Label>(className: "piko-practice-message").text, Does.Contain("number marked in red"));
            yield return Settle(.4f);
            Assert.That(pikoHelp.resolvedStyle.visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(pikoHelp.resolvedStyle.opacity, Is.EqualTo(1f).Within(.01f));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Not.Null);
            var practiceVoice = player.transform.Find("Piko practice voice").GetComponent<AudioSource>();
            if (System.Environment.GetEnvironmentVariable("WORKPLACE_TEST_PIKO_VOICE") == "1")
            {
                float voiceDeadline = Time.realtimeSinceStartup + 8f;
                while (practiceVoice.clip == null && Time.realtimeSinceStartup < voiceDeadline) yield return null;
                Assert.That(practiceVoice.clip, Is.Not.Null, "The installed English voice must render the actual Piko hint.");
                Assert.That(practiceVoice.clip.length, Is.GreaterThan(.5f));
                // Converted to the sound card's rate by Piko's own clean filter, not by Unity on playback.
                if (AudioSettings.outputSampleRate > 0)
                    Assert.That(practiceVoice.clip.frequency, Is.EqualTo(AudioSettings.outputSampleRate));
                Assert.That(practiceVoice.isPlaying, Is.True);
                var spokenClip = practiceVoice.clip;
                player.GetComponent<PikoPortrait>().ShowPracticeHint(ui.Q<Label>(className: "piko-practice-message").text);
                yield return Settle(.5f);
                Assert.That(practiceVoice.clip, Is.SameAs(spokenClip), "Redisplaying the same hint must not start a second utterance.");
            }
            Submit(ui.Q<Button>(className: "piko-practice-dismiss"));
            Assert.That(pikoHelp.ClassListContains("visible"), Is.False);
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            Assert.That(practiceVoice.clip, Is.Null);
            Assert.That(practiceVoice.isPlaying, Is.False);
            Submit(inspector.Q(className: "practice-choices").Query<Button>().ToList().Single(b => b.text == MonitorAlarms.Title(monitorAlarm)));
            Submit(FindButton("Silence alarm"));
            Assert.That(monitorRig.Session.Read("monitor-01").AlarmSilenced, Is.True);
            Submit(FindButton("Reset equipment"));
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.ClassListContains("success"), Is.True);
            Submit(FindButton("Switch off"));
            Assert.That(monitorRig.Session.Read("monitor-01").Powered, Is.False);
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Nurse call");
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Call nurse"), Is.False);
            yield return EnterEquipmentTraining("call-01");
            var callRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Submit(FindButton("Acknowledge call"));
            Assert.That(pikoHelp.ClassListContains("visible"), Is.False);
            Submit(FindButton("Acknowledge call"));
            Assert.That(pikoHelp.ClassListContains("visible"), Is.True);
            Assert.That(ui.Q<Label>(className: "piko-practice-message").text, Does.Contain("call light to flash"));
            Assert.That(FindButton("Start practice call").ClassListContains("piko-practice-control"), Is.True);
            Submit(FindButton("Start practice call"));
            float callDeadline = Time.realtimeSinceStartup + 8f;
            while (!callRig.Session.Read("call-01").CallActive && Time.realtimeSinceStartup < callDeadline) yield return null;
            Assert.That(callRig.Session.Read("call-01").CallActive, Is.True, "The scheduled patient call must arrive.");
            Assert.That(pikoHelp.ClassListContains("visible"), Is.False);
            Submit(FindButton("Acknowledge call"));
            Assert.That(callRig.Session.Read("call-01").CallActive, Is.False);
            Assert.That(inspector.Q<Label>(className: "practice-feedback")?.text, Does.StartWith("Call answered in"));
            // Set a 5 s limit in the call task. The step picker only offers call actions.
            // The project was saved once already, so it is written to the same folder as the bed task.
            var callProjects = savedProjects;
            try
            {
                Assert.That(callRig.GetComponentInChildren<HandRubStand>(), Is.Null);
                Submit(FindButton("Edit task"));
                yield return null;
                var callRows = ui.Q(className: "task-editor").Query(className: "task-step").ToList();
                Assert.That(callRows.Count, Is.EqualTo(2));
                Submit(callRows[1].Query<Button>().ToList().First(b => b.text == "5 s"));
                Submit(FindButton("+  Add a step"));
                Assert.That(ui.Query<Button>().ToList().Any(b => b.text == "Clean hands (hand-rub stand)"), Is.False);
                Submit(FindButton("Save task"));
                yield return null;
                Assert.That(inspector.Q(className: "practice-custom-chip"), Is.Not.Null);
                var callSteps = inspector.Query<Label>(className: "practice-step").ToList();
                Assert.That(callSteps.Count, Is.EqualTo(2));
                Assert.That(callSteps[1].text, Does.Contain("within 5 s"));
                Assert.That(callRig.GetComponentInChildren<HandRubStand>(), Is.Null);
                Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Use the hand-rub stand"), Is.False);
                Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Start practice call"), Is.True);
                var savedCall = ProjectStore.Open(Path.GetDirectoryName(Directory.GetFiles(callProjects, "project.json", SearchOption.AllDirectories).Single()))
                    .equipment.Single(e => e.id == "call-01");
                Assert.That(savedCall.task.Select(s => s.action), Is.EqualTo(new[] { PracticeTasks.WaitForCall, PracticeTasks.AnswerCall }));
                Submit(FindButton("Edit task"));
                yield return null;
                Submit(FindButton("Restore standard task"));
                Submit(FindButton("Save task"));
                yield return null;
                Assert.That(inspector.Q(className: "practice-custom-chip"), Is.Null);
                Assert.That(inspector.Query<Label>(className: "practice-step").ToList().Count, Is.EqualTo(2));
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("WORKPLACE_STUDIO_PROJECTS", null);
                if (Directory.Exists(callProjects)) Directory.Delete(callProjects, true);
            }
            ReturnFromEquipmentTraining();

            string Mistakes() => inspector.Q<Label>(className: "practice-mistakes").text;
            bool TaskDone() => inspector.Q<Label>(className: "practice-feedback")?.ClassListContains("success") == true;
            Transform PartNamed(EquipmentRig rig, string name) => rig.GetComponentsInChildren<Transform>().First(t => t.name == name);

            // Oxygen: plug in the flowmeter, connect the cannula, set 2 L/min and read the ball.
            yield return SelectEquipmentHotspot("Oxygen flowmeter");
            Assert.That(inspector.Query<Button>().ToList().Any(b => b.text == "Plug in flowmeter" || b.text == "Remove flowmeter"), Is.False);
            yield return EnterEquipmentTraining("oxygen-01");
            var oxygenRig = Object.FindObjectsByType<EquipmentRig>().Single();
            var oxygen = new System.Func<EquipmentState>(() => oxygenRig.Session.Read("oxygen-01"));
            Assert.That(oxygen().FlowmeterConnected, Is.False);
            // The device hangs on a wall at its real height: the wall is right behind the outlet, the floor about 1 m below.
            var mountingWall = oxygenRig.transform.Find("Training room mounting wall").GetComponentInChildren<Renderer>().bounds;
            var services = PartNamed(oxygenRig, "Bedhead services section").GetComponent<Renderer>().bounds;
            Assert.That(mountingWall.max.z, Is.EqualTo(services.min.z).Within(.01f));
            Assert.That(services.min.y - oxygenRig.transform.Find("Training room shell/Floor").GetComponent<Renderer>().bounds.max.y, Is.InRange(1.1f, 1.4f));
            Assert.That(oxygenRig.GetComponentInChildren<HandRubStand>(), Is.Null);
            yield return ClickPart(PartNamed(oxygenRig, "NR_Oxygen_Flowmeter"));
            Assert.That(oxygen().FlowmeterConnected, Is.True);
            yield return Settle(.8f);
            // Opening the flow before the cannula is connected is a mistake.
            yield return ClickPart(PartNamed(oxygenRig, "Flow up key"));
            Assert.That(oxygen().FlowLitresPerMinute, Is.EqualTo(1));
            Assert.That(Mistakes(), Is.EqualTo("Mistakes: 1"));
            yield return ClickPart(PartNamed(oxygenRig, "Flow up key"));
            Assert.That(FindButton("Connect cannula").ClassListContains("piko-practice-control"), Is.True);
            yield return Settle(.3f);
            Assert.That(stage.Q(className: "piko-control-highlight").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return ClickPart(PartNamed(oxygenRig, "Flow down key"));
            yield return ClickPart(PartNamed(oxygenRig, "Flow down key"));
            yield return ClickPart(PartNamed(oxygenRig, "Cannula coil"));
            Assert.That(oxygen().CannulaConnected, Is.True);
            yield return ClickPart(PartNamed(oxygenRig, "Flow up key"));
            yield return ClickPart(PartNamed(oxygenRig, "Flow up key"));
            Assert.That(oxygen().FlowLitresPerMinute, Is.EqualTo(OxygenPracticeGuide.TargetFlow));
            yield return Settle(.5f);
            yield return ClickPart(PartNamed(oxygenRig, "NR_Oxygen_Tube"));
            Assert.That(TaskDone(), Is.True, inspector.Q<Label>(className: "practice-feedback")?.text);
            Assert.That(Mistakes(), Is.EqualTo("Mistakes: 2"));
            Assert.That(hospitalRig.Session.Read("oxygen-01").CannulaConnected, Is.False);
            ReturnFromEquipmentTraining();

            // Waste: drag each item onto its container; a wrong container is refused and counted.
            yield return SelectEquipmentHotspot("Waste containers");
            yield return EnterEquipmentTraining("waste-01");
            var wasteRig = Object.FindObjectsByType<EquipmentRig>().Single();
            var tray = wasteRig.GetComponentInChildren<WasteTray>();
            var bins = wasteRig.GetComponentInChildren<WasteVisual>();
            Assert.That(tray, Is.Not.Null);
            Assert.That(wasteRig.GetComponentInChildren<HandRubStand>(), Is.Null);
            // The press lands on the item's grip, which the game's frames put back in the physics scene.
            bool GripUnderPointer()
            {
                var ray = nav.View.ViewportPointToRay(nav.View.WorldToViewportPoint(tray.Holder.position + Vector3.up * .03f));
                return Physics.Raycast(ray, out var hit, 200f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(tray.Holder);
            }
            IEnumerator DragItemTo(Vector3 world)
            {
                testWindow.Repaint();
                yield return null;
                // Those frames can fall behind the clock: wait for the grip rather than for a fixed time.
                for (float until = Time.realtimeSinceStartup + 5f; !GripUnderPointer() && Time.realtimeSinceStartup < until;) yield return null;
                var from = StagePoint(tray.Holder.position + Vector3.up * .03f);
                var to = StagePoint(world);
                Mouse(EventType.MouseMove, from);
                Mouse(EventType.MouseDown, from);
                if (!tray.Dragging)
                {
                    // Say what took the press: an element over the stage, or a part in front of the item.
                    var picked = testWindow.rootVisualElement.panel.Pick(from);
                    var ray = nav.View.ViewportPointToRay(nav.View.WorldToViewportPoint(tray.Holder.position + Vector3.up * .03f));
                    string hitName = Physics.Raycast(ray, out var hit, 200f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore) ? hit.transform.name : "nothing";
                    Assert.Fail($"The waste item was not picked up. Under the pointer: {picked?.name} ({string.Join(" ", picked?.GetClasses() ?? new string[0])}); the ray hits {hitName}; item {tray.Current?.Id}.");
                }
                for (int step = 1; step <= 6; step++) { Mouse(EventType.MouseDrag, Vector2.Lerp(from, to, step / 6f)); yield return null; }
                Mouse(EventType.MouseUp, to);
                yield return null;
                Assert.That(tray.Dragging, Is.False);
            }
            var firstItem = tray.Current;
            var round = wasteRig.Session.Read("waste-01");
            Assert.That(round.WasteTotal, Is.InRange(6, 7));
            var checkedBins = new System.Collections.Generic.HashSet<WasteBin>();
            for (int i = 0; i < round.WasteTotal; i++)
            {
                yield return Settle(.5f);
                var visibleItem = tray.Holder.Find("Item " + tray.Current.Id);
                Assert.That(visibleItem.gameObject.activeInHierarchy, Is.True);
                Assert.That(visibleItem.GetComponentsInChildren<Renderer>(), Is.Not.Empty);
                var item = tray.Current;
                if (checkedBins.Add(item.Bin))
                {
                    var wrong = item.Bin == WasteBin.General ? WasteBin.Medical : WasteBin.General;
                    if (item.Bin == WasteBin.Medical) Submit(FindButton("Put in " + WasteItems.Title(wrong).ToLowerInvariant()));
                    else yield return DragItemTo(bins.Mouth(wrong));
                    Assert.That(wasteRig.Session.Read("waste-01").WasteSorted, Is.EqualTo(i));
                    Assert.That(Mistakes(), Is.EqualTo("Mistakes: " + checkedBins.Count));
                    Assert.That(pikoHelp.ClassListContains("visible"), Is.True, "Piko should appear after the first mistake.");
                    var binName = WasteItems.Title(item.Bin).ToLowerInvariant();
                    Assert.That(ui.Q<Label>(className: "piko-practice-message").text,
                        Does.Contain(item.Title.ToLowerInvariant()).And.Contain(binName));
                    Assert.That(FindButton("Put in " + binName).ClassListContains("piko-practice-control"), Is.True);
                    yield return Settle(.3f);
                    Assert.That(OnHighlight(stage.Q(className: "piko-control-highlight"), bins.Mouth(item.Bin)), Is.True);
                    if (i == 0)
                    {
                        yield return Settle(.8f);
                        CheckPikoCorner();
                        var pikoAnimation = player.transform.Find("Piko portrait").GetComponentInChildren<Animation>();
                        Assert.That(pikoAnimation.IsPlaying("Idle"), Is.True, "Piko rests after the entrance.");
                        Assert.That(pikoAnimation.IsPlaying("Point"), Is.False, "The on-screen cue replaces the hand gesture.");
                    }
                }
                yield return DragItemTo(bins.Mouth(item.Bin));
                Assert.That(wasteRig.Session.Read("waste-01").WasteSorted, Is.EqualTo(i + 1));
                Assert.That(pikoHelp.ClassListContains("visible"), Is.False);
            }
            Assert.That(tray.Current, Is.Null);
            Assert.That(TaskDone(), Is.True);
            Assert.That(checkedBins.Count, Is.EqualTo(3));
            Assert.That(Mistakes(), Is.EqualTo("Mistakes: 3"));
            Submit(FindButton("Practise again"));
            yield return Settle(.25f);
            var newRound = wasteRig.Session.Read("waste-01");
            Assert.That(newRound.WasteSorted, Is.Zero);
            Assert.That(newRound.WasteTotal, Is.InRange(6, 7));
            Assert.That(tray.Current.Id, Is.Not.EqualTo(firstItem.Id));
            CollectionAssert.AreNotEquivalent(Enumerable.Range(0, round.WasteTotal).Select(i => WasteItems.At(round, i).Id),
                Enumerable.Range(0, newRound.WasteTotal).Select(i => WasteItems.At(newRound, i).Id));
            ReturnFromEquipmentTraining();

            // Blood pressure: wrap the cuff, start, read the range and remove the cuff.
            yield return SelectEquipmentHotspot("Blood pressure monitor");
            yield return EnterEquipmentTraining("bp-01");
            var bpRig = Object.FindObjectsByType<EquipmentRig>().Single();
            var bp = new System.Func<EquipmentState>(() => bpRig.Session.Read("bp-01"));
            Assert.That(bpRig.GetComponentInChildren<EquipmentDisplay>(), Is.Not.Null);
            Submit(FindButton("Use the hand-rub stand"));
            Submit(FindButton("Start measurement"));
            Submit(FindButton("Start measurement"));
            Assert.That(FindButton("Wrap cuff on the arm").ClassListContains("piko-practice-control"), Is.True);
            yield return Settle(.3f);
            Assert.That(stage.Q(className: "piko-control-highlight").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return ClickPart(PartNamed(bpRig, "BP cuff stored"));
            Assert.That(bp().CuffApplied, Is.True);
            yield return ClickPart(PartNamed(bpRig, "BP start key"));
            Assert.That(bp().Measurements, Is.EqualTo(1));
            Submit(inspector.Q(className: "practice-choices").Query<Button>().ToList()
                .Single(b => b.text == BloodPressureReadings.Title(BloodPressureReadings.Category(bp().Systolic, bp().Diastolic))));
            Assert.That(bp().CuffApplied, Is.True, "Answering the reading leaves the cuff on the arm.");
            var cuffOnArm = bpRig.GetComponentsInChildren<Transform>(true).Single(part => part.name == "BP cuff on arm");
            float cuffDeadline = Time.realtimeSinceStartup + 1f;
            while (!cuffOnArm.gameObject.activeInHierarchy && Time.realtimeSinceStartup < cuffDeadline) yield return null;
            Assert.That(cuffOnArm.gameObject.activeInHierarchy, Is.True, "The cuff visual is ready to be removed.");
            yield return ClickPart(cuffOnArm);
            Assert.That(bp().CuffApplied, Is.False);
            Assert.That(TaskDone(), Is.True, inspector.Q<Label>(className: "practice-feedback")?.text);
            Assert.That(Mistakes(), Is.EqualTo("Mistakes: 2"));
            ReturnFromEquipmentTraining();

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
            yield return SwitchTo("Editor");
            yield return SelectLesson();
            Submit(FindButton("Delete training…"));
            Submit(FindButton("Delete"));
            yield return SelectLesson("Independent exam", "Exam ▾");
            Submit(FindButton("Delete exam…"));
            Submit(ui.Q(className: "modal-card").Query<Button>().ToList().Single(b => b.text == "Cancel"));
            Submit(FindButton("Delete exam…"));
            Submit(FindButton("Delete"));
            yield return SwitchTo("Preview");
            Assert.That(FindButton("Training ▾").style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(FindButton("Exam ▾").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("hap-training")), Is.True, "The control bar lost Training while an exam is left.");
            yield return SwitchTo("Editor");
            yield return SelectLesson(menuButton: "Exam ▾");
            Submit(FindButton("Delete exam…"));
            Submit(FindButton("Delete"));
            yield return AddFromTemplate(true);
            Assert.That(ui.Query<TextField>().ToList().Single(f => f.label == "Exam name").value, Is.EqualTo(backrest));
            yield return AddFromTemplate(false);
            Assert.That(ui.Query<TextField>().ToList().Single(f => f.label == "Training name").value, Is.EqualTo(backrest));
        }
        [UnityTest] public IEnumerator LibraryDevicesStandAtTheirPlaceWorkOnTheirOwnAndOpenTrainingRooms()
        {
            yield return new EnterPlayMode();
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var project = TrainingJson.Clone(catalogue.environments.Find(p => p.environmentId == "nursing-skills-room"));
            var path = Path.Combine(Application.streamingAssetsPath, "WorkplaceStudio", project.modelFile);
            LibraryDevices.Configure(path, project.modelSha256);
            float x = -1.2f;
            foreach (var item in DeviceLibrary.All)
            {
                string mount = item.Allows(DevicePlacement.Floor) ? DevicePlacement.Floor : DevicePlacement.Wall;
                var placement = new DevicePlacement { position = new[] { x, mount == DevicePlacement.Floor ? 0f : 1.4f, .5f }, yawDegrees = 90, mount = mount };
                project.equipment.Add(DeviceLibrary.Create(item, project.equipment, placement));
                x += .35f;
            }
            TrainingValidation.Project(project);
            using (var cancellation = new CancellationTokenSource(90000))
            {
                var loading = LocalSceneLoader.Load(path, project, cancellation.Token);
                while (!loading.IsCompleted) yield return null;
                scene = loading.GetAwaiter().GetResult();
            }
            Assert.That(scene.Equipment.Definitions.Count, Is.EqualTo(project.equipment.Count));
            // The room's own parts keep unique names, so its hotspots still find them.
            foreach (var point in project.editor.hotspots) Assert.That(scene.Nodes.ContainsKey(point.targetNode), Is.True, point.targetNode);
            var room = scene.Root.transform;
            foreach (var d in project.equipment.Where(e => e.library != null))
            {
                Assert.That(scene.Nodes.TryGetValue(d.nodeName, out var node), Is.True, d.nodeName);
                Assert.That(node.GetComponent<EquipmentTarget>()?.EquipmentId, Is.EqualTo(d.id));
                Assert.That(scene.Equipment.FindEquipment(node.GetComponentInChildren<MeshCollider>().transform), Is.EqualTo(d.id), d.id + " must be hit by a click.");
                Assert.That(scene.Equipment.Session.Read(d.id), Is.Not.Null);
                var bounds = LibraryDevices.MeshBounds(node, room).Value;
                var anchor = Coordinates.ToUnity(d.placement.position);
                if (d.placement.mount == DevicePlacement.Floor)
                {
                    Assert.That(bounds.min.y, Is.EqualTo(anchor.y).Within(.01f), d.id + " stands on the floor.");
                    // The bed's privacy curtain is added around it afterwards and widens its bounds.
                    Assert.That(new Vector2(bounds.center.x - anchor.x, bounds.center.z - anchor.z).magnitude, Is.LessThan(d.kind == "bed" ? .3f : .01f), d.id + " is centred on its spot.");
                }
                else
                {
                    // Stored yaw 90 turns the front to -X, so the back is against a wall on +X.
                    Assert.That(bounds.max.x, Is.EqualTo(anchor.x).Within(.01f), d.id + " hangs with its back on the wall.");
                    Assert.That(bounds.center.y, Is.EqualTo(anchor.y).Within(.01f));
                }
            }
            var session = scene.Equipment.Session;
            Assert.That(session.Execute("pump-02", EquipmentAction.TogglePower, out _), Is.True);
            Assert.That(session.Read("pump-02").Powered && !session.Read("pump-01").Powered, Is.True, "Two pumps work on their own.");
            var libraryDoor = scene.Nodes["LIB_pump-02"].GetComponentsInChildren<Transform>().Single(t => t.name == "NR_Pump_Door");
            var roomDoor = scene.Nodes["NR_Pump_Door"];
            Quaternion libraryClosed = libraryDoor.localRotation, roomClosed = roomDoor.localRotation;
            Assert.That(session.Execute("pump-02", EquipmentAction.ToggleDoor, out _), Is.True);
            scene.Equipment.StepVisuals(1);
            Assert.That(Quaternion.Angle(libraryClosed, libraryDoor.localRotation), Is.EqualTo(95).Within(.1));
            Assert.That(Quaternion.Angle(roomClosed, roomDoor.localRotation), Is.LessThan(.1f));
            Assert.That(session.Execute("call-02", EquipmentAction.Call, out _), Is.True);
            // Every library device opens its training room.
            foreach (var d in project.equipment.Where(e => e.library != null))
            {
                using (var cancellation = new CancellationTokenSource(60000))
                {
                    var opening = scene.CreatePractice(d, cancellation.Token);
                    while (!opening.IsCompleted) yield return null;
                    Assert.That(opening.IsFaulted, Is.False, d.id + ": " + opening.Exception?.GetBaseException().Message);
                    var practice = opening.Result;
                    Assert.That(practice.Rig.Definitions[0].id, Is.EqualTo(d.id));
                    Assert.That(practice.Root.GetComponentsInChildren<MeshRenderer>(true).Length, Is.GreaterThan(0));
                    practice.Dispose();
                }
            }
            scene.Dispose(); scene = null;
            LibraryDevices.Release();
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
            Assert.That(scene.Equipment, Is.Not.Null); Assert.That(scene.Equipment.Definitions.Count, Is.EqualTo(7));
            Assert.That(scene.Nodes.ContainsKey("NR_HandRub"), Is.False);
            Assert.That(scene.Nodes["Sanitizer dispenser"].gameObject.activeInHierarchy, Is.False);
            Assert.That(scene.Nodes["Hand hygiene station"].gameObject.activeInHierarchy, Is.False);
            var workstation = scene.Nodes["Nursing workstation"];
            var binsAtDesk = workstation.InverseTransformPoint(scene.Nodes["NR_Waste"].position);
            Assert.That(binsAtDesk.x, Is.GreaterThan(1.2f), "The bins belong on the user's left of the desk.");
            Assert.That(binsAtDesk.z, Is.LessThan(0), "The bins are recessed toward the wall.");
            Assert.That(scene.Nodes["Workstation screen"].GetComponent<Renderer>().sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null);
            Assert.That(scene.Nodes["Workstation keyboard"].IsChildOf(workstation), Is.True);
            var wasteView = project.editor.zones.Single(a => a.id == "nursing-waste").camera;
            var wasteEye = Coordinates.ToUnity(wasteView.position);
            var medical = scene.Nodes["NR_Waste_Medical"];
            var aim = medical.TransformPoint(new Vector3(0, .36f, .15f));
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(wasteEye, aim - wasteEye, out var wasteHit, 4f), Is.True);
            Assert.That(wasteHit.transform.IsChildOf(medical), Is.True, "The saved waste view must see the moved bin past the desk.");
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
            Assert.That(scene.Equipment.GetComponents<AudioSource>().Length, Is.EqualTo(3));
            session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _); scene.Equipment.StepVisuals(.01f);
            Assert.That(scene.Equipment.MotorMoving, Is.True, "The bed motor is heard while the backrest travels.");
            scene.Equipment.StepVisuals(1);
            Assert.That(pillow.position.y, Is.GreaterThan(initialPillowHeight + .1f), "Raising the backrest must lift the head end in world space.");
            scene.Equipment.StepVisuals(0);
            Assert.That(scene.Equipment.MotorMoving, Is.False);
            session.Execute("bed-01", EquipmentAction.Reset, out _); scene.Equipment.StepVisuals(1);
            Assert.That(pillow.position.y, Is.EqualTo(initialPillowHeight).Within(.001));
            var door = scene.Nodes["NR_Pump_Door"]; var closed = door.localRotation;
            var housing = scene.Nodes["NR_Pump_Pump_housing"].GetComponent<Renderer>().bounds;
            Vector3 DoorCentre() => door.GetComponentsInChildren<Renderer>().Select(r => r.bounds.center).Aggregate(Vector3.zero, (a, c) => a + c)
                / door.GetComponentsInChildren<Renderer>().Length;
            float closedDistance = Vector3.Distance(DoorCentre(), housing.center);
            Assert.That(session.Execute("pump-01", EquipmentAction.ToggleDoor, out _), Is.True);
            scene.Equipment.StepVisuals(1); Assert.That(Quaternion.Angle(closed, door.localRotation), Is.EqualTo(95).Within(.1));
            // The door swings out, away from the pump body, not into it.
            Assert.That(Vector3.Distance(DoorCentre(), housing.center), Is.GreaterThan(closedDistance + .02f));
            Assert.That(housing.Contains(DoorCentre()), Is.False);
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
            navigation.ConfigureForEnvironment(project.environmentId, ContentPacks.WalkSpeed(scene)); navigation.Apply(project.overview); navigation.Ready = true;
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
