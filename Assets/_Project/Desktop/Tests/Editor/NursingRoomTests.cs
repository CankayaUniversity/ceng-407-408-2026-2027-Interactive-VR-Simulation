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
        [UnityTest] public IEnumerator BedTrainingRunsAsTrainingAndExamAndStaysATraining()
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
            Submit(ui.Q<Button>("piko-capsule"));
            yield return null;
            ui.Q<TextField>(className: "piko-input").value = "Bu odadaki hasta monitörü ile infüzyon pompasının işlevleri nasıl farklı?";
            var send = ui.Q<Button>(className: "piko-send");
            Submit(send);
            yield return null;
            var bubbles = ui.Q<ScrollView>(className: "piko-messages").contentContainer;
            Assert.That(bubbles.Query<Label>(className: "piko-msg-user").ToList(), Has.Count.EqualTo(1));
            float deadline = Time.realtimeSinceStartup + 205f;
            while (send.ClassListContains("btn--secondary") && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(send.ClassListContains("btn--secondary"), Is.False, "The request did not finish.");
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
            // A shown button first, else the first one.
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
                Button target;
                if (mode == "Editor")
                {
                    Submit(ui.Q<Button>("hap-modes"));
                    yield return null;
                    target = ui.Q<Button>("scene-mode-editor");
                }
                else target = FindButton(mode);
                while (!target.canGrabFocus && Time.realtimeSinceStartup < until) { testWindow.Repaint(); yield return null; }
                Submit(target);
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
            Submit(ui.Q<Button>("scene-mode-explore"));
            yield return null;
            // The room's bed lesson is a training now: it runs in Training mode, then as an exam, and the saved project
            // keeps it as a training (the old bed lesson lists are never written).
            var host = player.GetComponent<DesktopBootstrap>();
            var bedTraining = host.Runner.Trainings.First(t => TrainingRun.HasExamSteps(t) && t.steps.Any(s => s.target == "bed-01" && s.action == BedTask.Backrest));
            int targetAngle = bedTraining.steps.First(s => s.action == BedTask.Backrest).value;
            var session = Object.FindAnyObjectByType<EquipmentRig>().Session;
            IEnumerator StartBedTraining(string button)
            {
                var hapTraining = ui.Q<Button>("hap-training");
                float until = Time.realtimeSinceStartup + 5f;
                while (!hapTraining.canGrabFocus && Time.realtimeSinceStartup < until) { testWindow.Repaint(); yield return null; }
                Submit(hapTraining);
                yield return null;
                var start = ui.Q<Button>("scene-activity-training-" + bedTraining.id + (button == "Take exam" ? "-exam" : "-practice"));
                Assert.That(start, Is.Not.Null, "The bed lesson is missing from Training & Practice.");
                while (!start.canGrabFocus && Time.realtimeSinceStartup < until) { testWindow.Repaint(); yield return null; }
                Submit(start);
                yield return null;
                Assert.That(ui.Q(className: "cockpit-lesson-card"), Is.Not.Null, button + " did not start the bed training.");
                Assert.That(session.Read("bed-01").BackrestDegrees, Is.EqualTo(15), "The training starts with the bed parked (reset).");
            }
            string ResultTitle() => ui.Q(className: "cockpit-result")?.Q<Label>(className: "cockpit-title")?.text;
            void RaiseBackrestToTarget()
            {
                for (int angle = 30; angle <= targetAngle; angle += 15) session.Execute("bed-01", EquipmentAction.RaiseBackrest, out _);
            }
            yield return StartBedTraining("Start training");
            Assert.That(host.Runner.Mode, Is.EqualTo(TrainingMode.Training));
            RaiseBackrestToTarget();
            yield return null;
            Assert.That(ResultTitle(), Is.EqualTo("Training complete"));
            Submit(FindButton("Finish"));
            Assert.That(host.Runner.Active, Is.False);
            Assert.That(ui.Q(className: "cockpit-result"), Is.Null);
            yield return StartBedTraining("Take exam");
            Assert.That(host.Runner.Mode, Is.EqualTo(TrainingMode.Exam));
            RaiseBackrestToTarget();
            yield return null;
            // The room has no hand-rub device: the uncleaned hands are one mistake for the whole exam, within the two allowed.
            Assert.That(host.Runner.Run.Mistakes, Is.EqualTo(1));
            Assert.That(ResultTitle(), Is.EqualTo("Exam · Passed"));
            Submit(FindButton("Finish"));
            var savedLesson = Path.Combine(Path.GetTempPath(), "WorkplaceStudioTrainingTest-" + System.Guid.NewGuid().ToString("N"));
            System.Environment.SetEnvironmentVariable("WORKPLACE_STUDIO_PROJECTS", savedLesson);
            try
            {
                yield return SwitchTo("Editor");
                Submit(FindButton("Save"));
                yield return null;
                var savedFile = Directory.GetFiles(savedLesson, "project.json", SearchOption.AllDirectories).Single();
                Assert.That(File.ReadAllText(savedFile), Does.Not.Contain("bedTrainings").And.Not.Contain("bedExams"));
                var reopened = ProjectStore.Open(Path.GetDirectoryName(savedFile));
                var kept = reopened.trainings.SingleOrDefault(t => t.id == bedTraining.id);
                Assert.That(kept, Is.Not.Null, "The saved project lost the bed training.");
                Assert.That(kept.steps.Any(s => s.target == "bed-01" && s.action == BedTask.Backrest && s.value == targetAngle && s.exam), Is.True);
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("WORKPLACE_STUDIO_PROJECTS", null);
                if (Directory.Exists(savedLesson)) Directory.Delete(savedLesson, true);
            }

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
            Submit(FindButton("Save information point"));
            var formError = inspector.Q<Label>(className: "hotspot-form-error");
            Assert.That(formError.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(formError.text, Does.Contain("Choose a video file"));
            videoSource.index = 2;
            Assert.That(formError.style.display.value, Is.EqualTo(DisplayStyle.None));
            inspector.Query<TextField>().ToList().Single(field => field.label == "YouTube URL").value = "https://youtu.be/M7lc1UVf-VE";
            Submit(FindButton("Save information point"));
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
                var pointItem = ui.Query<Button>(className: "point-item").ToList().FirstOrDefault(b => b.text == "• " + title)
                    ?? ui.Query<Button>(className: "tree-item").ToList().Single(b => b.text == title);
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
                Submit(practiceFrom.Query<Button>(className: "practice-mode").ToList().Single(b => b.ClassListContains("primary")));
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
            // The monitor has its own keys. Display-only devices must not acquire practice controls.
            var controls = hospitalRig.GetComponentsInChildren<DeviceControl>(true);
            Assert.That(controls.Any(c => hospitalRig.FindEquipment(c.transform) == "monitor-01"), Is.True);
            Assert.That(controls.Any(c => new[] { "oxygen-01", "waste-01", "bp-01" }.Contains(hospitalRig.FindEquipment(c.transform))), Is.False);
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
            Vector2 StagePoint(Vector3 world)
            {
                var viewport = nav.View.WorldToViewportPoint(world);
                Assert.That(viewport.z, Is.GreaterThan(0));
                Assert.That(viewport.x, Is.InRange(0f, 1f)); Assert.That(viewport.y, Is.InRange(0f, 1f));
                return stage.LocalToWorld(new Vector2(stage.contentRect.width * viewport.x, stage.contentRect.height * (1 - viewport.y)));
            }
            void Mouse(EventType type, Vector2 position) => testWindow.SendEvent(new Event { type = type, mousePosition = position, button = 0 });
            IEnumerator ClickPart(Transform part, Transform target = null)
            {
                // The room's point card fades out (0.3 s) on the panel's own frames after the practice room opens.
                for (float until = Time.realtimeSinceStartup + 1f; sceneCard.parent.resolvedStyle.display != DisplayStyle.None && Time.realtimeSinceStartup < until;) { testWindow.Repaint(); yield return null; }
                testWindow.Repaint();
                yield return null;
                var renderers = (target ?? part).GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var centre = bounds.center;
                Assert.That(Physics.Raycast(nav.View.ViewportPointToRay(nav.View.WorldToViewportPoint(centre)), out var hit, 200f,
                    ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore), Is.True, part.name);
                Assert.That(hit.transform.IsChildOf(part), Is.True, part.name + " was hidden by " + hit.transform.name);
                var viewport = nav.View.WorldToViewportPoint(centre);
                Assert.That(viewport.x, Is.InRange(0f, 1f), part.name + " " + Progress());
                Assert.That(viewport.y, Is.InRange(0f, 1f), part.name + " " + Progress());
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
            var companion = Object.FindAnyObjectByType<PikoCompanion>();
            Assert.That(companion, Is.Not.Null);
            var pikoHelp = stage.Q(className: "piko-scene-bubble");
            var pikoMessage = pikoHelp.Q<Label>(className: "piko-scene-bubble-text");
            var practiceVoice = companion.GetComponentInChildren<AudioSource>();
            string Progress() => stage.Q<Label>(className: "practice-tasks-count").text;
            bool Done() => stage.Q<Label>(className: "practice-done-title")?.text == "Practice complete";
            void Act(EquipmentRig rig, EquipmentAction action)
            {
                Assert.That(rig.Session.Execute(rig.Definitions[0].id, action, out var feedback), Is.True, action + ": " + feedback);
            }
            void Answer(string title)
            {
                Submit(stage.Q(className: "practice-question-choices").Query<Button>().ToList().Single(b => b.text == title));
            }
            IEnumerator CleanHands(EquipmentRig rig)
            {
                var stand = Object.FindAnyObjectByType<HandRubStand>();
                Assert.That(stand, Is.Not.Null, rig.Definitions[0].id);
                var before = Progress();
                // Aim at the dispenser, not the floor stand's base.
                var dispenser = stand.transform.Find("Stand dispenser");
                Assert.That(dispenser, Is.Not.Null, rig.Definitions[0].id);
                yield return ClickPart(stand.transform, dispenser);
                Assert.That(Progress(), Is.Not.EqualTo(before), "The hand-rub stand did not advance the task.");
            }
            Assert.That(stage.Q<Label>(className: "practice-tasks-title").text, Is.EqualTo("Prepare the bed for a procedure"));
            Assert.That(stage.Q<Label>(className: "practice-tasks-mode").text, Is.EqualTo("PRACTICE"));
            Assert.That(pikoHelp.style.display.value, Is.EqualTo(DisplayStyle.None));
            var practiceStart = roomRig.Session.Read("bed-01");
            Assert.That(practiceStart.BrakeLocked || practiceStart.CurtainClosed || practiceStart.BedHeight != 0, Is.False);
            yield return CleanHands(roomRig);
            yield return ClickRaiseKey(roomRig);
            Assert.That(roomRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(practiceStart.BackrestDegrees));
            Assert.That(stage.Q<Label>(className: "practice-tasks-mistakes").text, Is.EqualTo("Mistakes: 1"));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            yield return ClickRaiseKey(roomRig);
            yield return Settle(.4f);
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Not.Null);
            Assert.That(pikoHelp.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(pikoMessage.text, Is.Not.Empty);
            Assert.That(companion.Following, Is.False);
            Assert.That(companion.GetComponentsInChildren<Collider>(), Is.Empty);
            Assert.That(companion.GetComponentsInChildren<Renderer>(), Is.Not.Empty);
            Assert.That(practiceVoice.clip, Is.Null, "A hint must wait for a request to speak.");
            Submit(ui.Q<Button>("piko-scene-dismiss"));
            Assert.That(pikoHelp.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(stage.Q(className: "piko-control-highlight"), Is.Null);
            Act(roomRig, EquipmentAction.ToggleBrake);
            Act(roomRig, EquipmentAction.ToggleCurtain);
            for (int i = 0; i < EquipmentSession.MaximumBedHeight; i++) Act(roomRig, EquipmentAction.RaiseBed);
            Act(roomRig, EquipmentAction.RaiseBackrest);
            Act(roomRig, EquipmentAction.RaiseBackrest);
            for (int i = 0; i < EquipmentSession.MaximumBedHeight; i++) Act(roomRig, EquipmentAction.LowerBed);
            Act(roomRig, EquipmentAction.ToggleCurtain);
            Assert.That(Done(), Is.True, Progress());
            Assert.That(hospitalRig.Session.Read("bed-01").BackrestDegrees, Is.EqualTo(hospitalAngle));
            Assert.That(ui.ClassListContains("practice-walkable"), Is.True);
            Assert.That(nav.Spectator, Is.False);
            var bedShell = roomRig.transform.Find("Training room shell");
            Assert.That(bedShell.Find("Floor").GetComponent<Collider>().enabled, Is.True);
            Assert.That(bedShell.Find("Back wall").GetComponent<Collider>().enabled, Is.True);
            var walkStart = nav.transform.position;
            for (int step = 0; step < 6; step++)
            {
                nav.MoveWalking(-nav.transform.forward, false, .05f);
                yield return null;
            }
            Assert.That(Vector3.ProjectOnPlane(nav.transform.position - walkStart, Vector3.up).magnitude, Is.GreaterThan(.2f));
            for (int step = 0; step < 300; step++)
            {
                nav.MoveWalking(-nav.transform.forward, true, .05f);
                if (step % 10 == 0) yield return null;
            }
            Assert.That(Mathf.Abs(nav.transform.position.x), Is.LessThan(Mathf.Abs(bedShell.Find("Right wall").localPosition.x)));
            Assert.That(Mathf.Abs(nav.transform.position.z), Is.LessThan(Mathf.Abs(bedShell.Find("Back wall").localPosition.z)));
            Assert.That(nav.View.transform.position.y, Is.EqualTo(nav.EyeHeight).Within(.1f), "The body must stay on the floor.");
            ReturnFromEquipmentTraining();
            Assert.That(companion.Following, Is.True);

            yield return SelectEquipmentHotspot("Infusion pump");
            yield return EnterEquipmentTraining("pump-01");
            var pumpRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Assert.That(ui.ClassListContains("practice-walkable"), Is.False);
            var pumpKeys = pumpRig.GetComponentsInChildren<PumpKey>();
            PumpKey PumpKeyFor(PumpKeyRole role) => pumpKeys.Single(key => key.Role == role);
            var infusionSet = pumpRig.GetComponentInChildren<InfusionSet>();
            Assert.That(infusionSet, Is.Not.Null);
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
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Start).transform);
            Assert.That(pumpRig.Session.Read("pump-01").Running, Is.False);
            Assert.That(stage.Q<Label>(className: "practice-tasks-mistakes").text, Is.EqualTo("Mistakes: 1"));
            yield return ClickPart(PumpKeyFor(PumpKeyRole.Power).transform);
            Assert.That(pumpRig.Session.Read("pump-01").Powered, Is.True);
            Act(pumpRig, EquipmentAction.ToggleDoor);
            yield return Settle(1.2f);
            yield return DragSetTo(infusionSet.SlotPosition);
            Assert.That(pumpRig.Session.Read("pump-01").SetLoaded, Is.True);
            Act(pumpRig, EquipmentAction.ToggleDoor);
            for (int i = 0; i < PumpPracticeGuide.TargetRate / EquipmentSession.RateStep; i++) Act(pumpRig, EquipmentAction.IncreaseRate);
            Act(pumpRig, EquipmentAction.ToggleRun);
            Assert.That(Done(), Is.True, Progress());
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Patient monitor");
            yield return EnterEquipmentTraining("monitor-01");
            var monitorRig = Object.FindObjectsByType<EquipmentRig>().Single();
            yield return CleanHands(monitorRig);
            Assert.That(monitorRig.Session.Read("monitor-01").Powered, Is.True);
            Act(monitorRig, EquipmentAction.StartAlarmDemo);
            var alarm = monitorRig.Session.Read("monitor-01").Alarm;
            Assert.That(alarm, Is.Not.Null);
            var correct = MonitorAlarms.Title(alarm);
            var wrongAnswer = stage.Q(className: "practice-question-choices").Query<Button>().ToList().First(b => b.text != correct).text;
            Answer(wrongAnswer);
            Assert.That(pikoHelp.style.display.value, Is.EqualTo(DisplayStyle.None));
            Answer(wrongAnswer);
            Assert.That(pikoMessage.text, Does.Contain("number marked in red"));
            if (System.Environment.GetEnvironmentVariable("WORKPLACE_TEST_PIKO_VOICE") == "1")
            {
                var intro = ui.Q<Button>("piko-room-intro");
                if (!UiTestHelpers.IsShown(intro)) Submit(ui.Q<Button>(className: "piko-scene-chat-toggle"));
                yield return Settle(.2f);
                Submit(intro);
                float deadlineVoice = Time.realtimeSinceStartup + 8f;
                while (practiceVoice.clip == null && Time.realtimeSinceStartup < deadlineVoice) yield return null;
                Assert.That(practiceVoice.clip, Is.Not.Null);
                Assert.That(practiceVoice.clip.length, Is.GreaterThan(.5f));
                Submit(ui.Q<Button>(className: "piko-scene-chat-toggle"));
            }
            Answer(correct);
            Act(monitorRig, EquipmentAction.SilenceAlarm);
            Act(monitorRig, EquipmentAction.Reset);
            Assert.That(Done(), Is.True, Progress());
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Nurse call");
            yield return EnterEquipmentTraining("call-01");
            var callRig = Object.FindObjectsByType<EquipmentRig>().Single();
            float callDeadline = Time.realtimeSinceStartup + 8f;
            while (!callRig.Session.Read("call-01").CallActive && Time.realtimeSinceStartup < callDeadline) yield return null;
            Assert.That(callRig.Session.Read("call-01").CallActive, Is.True);
            Act(callRig, EquipmentAction.Acknowledge);
            Assert.That(Done(), Is.True, Progress());
            Assert.That(stage.Q<Label>(className: "practice-done-note").text, Does.StartWith("Call answered in"));
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Oxygen flowmeter");
            yield return EnterEquipmentTraining("oxygen-01");
            var oxygenRig = Object.FindObjectsByType<EquipmentRig>().Single();
            Act(oxygenRig, EquipmentAction.ToggleFlowmeter);
            Act(oxygenRig, EquipmentAction.ToggleCannula);
            Act(oxygenRig, EquipmentAction.IncreaseFlow);
            Act(oxygenRig, EquipmentAction.IncreaseFlow);
            Act(oxygenRig, EquipmentAction.CheckFlow);
            Assert.That(Done(), Is.True, Progress());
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
                    yield return DragItemTo(bins.Mouth(wrong));
                    Assert.That(wasteRig.Session.Read("waste-01").WasteSorted, Is.EqualTo(i));
                    Assert.That(stage.Q<Label>(className: "practice-tasks-mistakes").text, Is.EqualTo("Mistakes: " + checkedBins.Count));
                    Assert.That(pikoHelp.style.display.value == DisplayStyle.Flex, Is.True, "Piko should appear after the first mistake.");
                    var binName = WasteItems.Title(item.Bin).ToLowerInvariant();
                    Assert.That(pikoMessage.text,
                        Does.Contain(item.Title.ToLowerInvariant()).And.Contain(binName));
                    yield return Settle(.3f);
                    Assert.That(stage.Q(className: "piko-control-highlight").worldBound.Contains(StagePoint(bins.Mouth(item.Bin))), Is.True);
                }
                yield return DragItemTo(bins.Mouth(item.Bin));
                Assert.That(wasteRig.Session.Read("waste-01").WasteSorted, Is.EqualTo(i + 1));
                Assert.That(pikoHelp.style.display.value == DisplayStyle.Flex, Is.False);
            }
            Assert.That(tray.Current, Is.Null);
            Assert.That(Done(), Is.True, Progress());
            Assert.That(checkedBins.Count, Is.EqualTo(3));
            Assert.That(stage.Q<Label>(className: "practice-done-note").text, Does.Contain("3"));
            ReturnFromEquipmentTraining();

            yield return SelectEquipmentHotspot("Blood pressure monitor");
            yield return EnterEquipmentTraining("bp-01");
            var bpRig = Object.FindObjectsByType<EquipmentRig>().Single();
            yield return CleanHands(bpRig);
            Act(bpRig, EquipmentAction.ToggleCuff);
            Act(bpRig, EquipmentAction.StartMeasurement);
            var reading = bpRig.Session.Read("bp-01");
            Answer(BloodPressureReadings.Title(BloodPressureReadings.Category(reading.Systolic, reading.Diastolic)));
            Act(bpRig, EquipmentAction.ToggleCuff);
            Assert.That(Done(), Is.True, Progress());
            ReturnFromEquipmentTraining();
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
