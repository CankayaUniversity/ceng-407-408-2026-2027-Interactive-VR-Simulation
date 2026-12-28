#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;

namespace WorkplaceStudio.Tests
{
    // The scene screen (spec 2026-12-13-scene-screen-design.md): in Preview the scene fills the window and a small
    // control bar (the hap) sits over it; the Editor keeps its panels.
    public sealed partial class StudioShellTests
    {
        SceneEntry openedScene;
        // When the opened scene became ready: its title and controls show from then.
        float sceneReadyAt;

        [Test] public void ShortcutsIgnoreKeysWhileTyping()
        {
            Assert.That(ShortcutGuard.Allows(null), Is.True);
            Assert.That(ShortcutGuard.Allows(new Button()), Is.True);
            var field = new TextField();
            Assert.That(ShortcutGuard.Allows(field), Is.False);
            Assert.That(ShortcutGuard.Allows(field.Q(className: TextField.inputUssClassName)), Is.False);
        }

        // A maximized window is still a window (Windows reports it as MaximizedWindow): F11 takes it to the whole
        // display and the next F11 brings it back maximized (real-key check).
        [Test] public void FullScreenTreatsAMaximizedWindowAsAWindow()
        {
            Assert.That(FullScreenToggle.IsFullScreen(FullScreenMode.MaximizedWindow), Is.False);
            Assert.That(FullScreenToggle.Next(FullScreenMode.MaximizedWindow, FullScreenMode.Windowed), Is.EqualTo(FullScreenMode.FullScreenWindow));
            Assert.That(FullScreenToggle.Next(FullScreenMode.FullScreenWindow, FullScreenMode.MaximizedWindow), Is.EqualTo(FullScreenMode.MaximizedWindow));
            Assert.That(FullScreenToggle.Next(FullScreenMode.Windowed, FullScreenMode.Windowed), Is.EqualTo(FullScreenMode.FullScreenWindow));
            Assert.That(FullScreenToggle.Next(FullScreenMode.FullScreenWindow, FullScreenMode.Windowed), Is.EqualTo(FullScreenMode.Windowed));
            Assert.That(FullScreenToggle.IsFullScreen(FullScreenMode.FullScreenWindow), Is.True);
        }

        [UnityTest] public IEnumerator SceneModesOfferDeviceTrainingAndKeepPointPractice()
        {
            yield return new EnterPlayMode();
            yield return SceneModesInPlayMode();
        }

        IEnumerator SceneModesInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => FogGone() && host.Scenes.Any(e => e.EnvironmentId == "nursing-skills-room"), 120f);
            var entry = host.Scenes.First(e => e.EnvironmentId == "nursing-skills-room");
            var tile = ui.Query<FilmstripItem>().ToList().First(item => item.Entry.Key == entry.Key);
            var opening = host.EnterScene(entry, EnterMode.Choose, tile.Frame);
            var pin = ui.Q(className: "pin-window");
            Assert.That(pin, Is.Not.Null);
            yield return Until(() => pin.layout.width > 0, 2f);
            Assert.That(pin.layout.width, Is.LessThan(ui.layout.width), "The pin should grow from the scene card.");
            yield return Until(() => ui.Q(className: "pin-layer") == null, 60f);
            yield return Until(() => UiTestHelpers.IsShown(ui.Q<Button>("scene-mode-explore")), 60f,
                () => "The mode window did not open. " + opening.Exception);
            yield return Settle(1f);
            var editor = ui.Q<Button>("scene-mode-editor");
            var explore = ui.Q<Button>("scene-mode-explore");
            var training = ui.Q<Button>("scene-mode-training");
            Assert.That(editor.worldBound.xMax, Is.LessThan(explore.worldBound.xMin));
            Assert.That(explore.worldBound.xMax, Is.LessThan(training.worldBound.xMin));
            Press(training);
            yield return Settle();
            // The room stays in view beside the list, without the points and their bar.
            Assert.That(UiTestHelpers.IsShown(ui.Q("scene-trainings")), Is.True);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.False);
            yield return Settle(2f);
            var pictures = ui.Query<Image>(className: "scene-activity-image").ToList();
            Assert.That(pictures.Count, Is.GreaterThanOrEqualTo(7));
            Assert.That(pictures.All(p => p.image != null), Is.True);
            Assert.That(ui.Q("scene-activity-device-monitor-01").Q<Image>().image,
                Is.SameAs(Resources.Load<Texture2D>("DeviceThumbnails/monitor")));
            var monitor = ui.Q<Button>("scene-activity-device-monitor-01-practice");
            Assert.That(UiTestHelpers.IsShown(monitor), Is.True);
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("scene-activity-device-monitor-01-exam")), Is.True);
            Press(ui.Q<Button>("hap-explore"));
            yield return Settle();
            Assert.That(UiTestHelpers.IsShown(ui.Q("scene-trainings")), Is.False);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.True);
            yield return ClickMonitorPoint(NursingRoom());
            Assert.That(ShownOf("practice-mode").Count, Is.EqualTo(2));
            Press(ui.Q<Button>("point-card-close"));
            Press(ui.Q<Button>("hap-training"));
            yield return Settle(1f);
            Press(ui.Q<Button>("scene-activity-device-monitor-01-practice"));
            yield return Until(() => ui.ClassListContains("equipment-practice-active"), 30f, () => "Practice did not start.");
            Press(ui.Q(className: "equipment-practice-toolbar").Q<Button>(className: "back-button"));
            yield return Settle();
            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "sidebar")), Is.True);
        }

        [UnityTest] public IEnumerator PreviewFillsTheWindowAndEditorBringsThePanelsBack()
        {
            yield return new EnterPlayMode();
            yield return PreviewFillsTheWindowAndEditorBringsThePanelsBackInPlayMode();
        }

        IEnumerator PreviewFillsTheWindowAndEditorBringsThePanelsBackInPlayMode()
        {
            yield return OpenScene();
            var bars = new[] { "studio-topbar", "toolbar", "statusbar" };
            foreach (var bar in bars) Assert.That(UiTestHelpers.IsShown(ui.Q(className: bar)), Is.False, bar + " shows in Preview.");
            var stage = ui.Q(className: "stage");
            var window = testWindow.rootVisualElement.worldBound;
            Assert.That(stage.worldBound.yMin, Is.EqualTo(window.yMin).Within(1f), "The scene does not reach the top.");
            Assert.That(stage.worldBound.yMax, Is.EqualTo(window.yMax).Within(1f), "The scene does not reach the bottom.");
            Assert.That(host.Navigation.View.rect.y, Is.EqualTo(0f).Within(.01f));
            Assert.That(host.Navigation.View.rect.height, Is.EqualTo(1f).Within(.01f));
            var hap = ui.Q(className: "scene-hap");
            Assert.That(hap.Query<Button>(className: "hap-button").ToList().Where(UiTestHelpers.IsShown).Select(b => b.text),
                Is.EqualTo(new[] { "", "‹", "›", "Practice" }));
            foreach (var name in new[] { "hap-home", "hap-explore", "hap-training", "hap-editor", "hap-library", "hap-help", "hap-full", "hap-list", "hap-overview", "hap-back", "hap-spectator" })
                Assert.That(UiTestHelpers.IsShown(ui.Q<Button>(name)), Is.True, name + " is missing.");

            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            foreach (var part in new[] { "studio-topbar", "toolbar", "sidebar", "inspector", "statusbar" })
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: part)), Is.True, part + " is missing in the Editor.");
            Assert.That(UiTestHelpers.IsShown(hap), Is.False, "The hap shows in the Editor.");

            Press(Visible("Exploration"));
            yield return Settle();
            foreach (var bar in bars) Assert.That(UiTestHelpers.IsShown(ui.Q(className: bar)), Is.False, bar + " came back in Preview.");
            Assert.That(UiTestHelpers.IsShown(hap), Is.True, "The hap did not come back in Preview.");
        }

        [UnityTest] public IEnumerator ListOpensFromTheHapAndClosesOnChoice()
        {
            yield return new EnterPlayMode();
            yield return ListOpensFromTheHapAndClosesOnChoiceInPlayMode();
        }

        IEnumerator ListOpensFromTheHapAndClosesOnChoiceInPlayMode()
        {
            yield return OpenScene();
            var room = NursingRoom();
            var stage = ui.Q(className: "stage");
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "sidebar")), Is.False, "Scene Explorer shows in Preview.");
            Assert.That(stage.worldBound.width, Is.EqualTo(testWindow.rootVisualElement.worldBound.width).Within(1f));
            Assert.That(host.Navigation.View.rect.width, Is.EqualTo(1f).Within(.01f));

            var drawer = ui.Q(className: "scene-drawer");
            var list = ui.Q<Button>("hap-list");
            Press(list);
            yield return Settle();
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.True, "List did not open the list.");
            Assert.That(list.ClassListContains("hap-button--on"), Is.True);
            Assert.That(drawer.Query<TextField>().ToList().Any(f => f.label == "Find an area or point"), Is.True, "The list has no search.");
            Assert.That(drawer.Query<Button>().ToList().Any(b => b.text == "Environment overview"), Is.True);
            Assert.That(drawer.Query<Button>(className: "point-item").ToList().Count, Is.EqualTo(0), "Single same-named points collapse into their area row in the scene list.");
            Assert.That(drawer.Query<Button>(className: "tree-item").ToList().Count, Is.EqualTo(1 + room.editor.zones.Count));

            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            var eye = Coordinates.ToUnity(room.editor.zones.Single(z => z.id == monitor.zoneId).camera.position);
            Press(drawer.Query<Button>(className: "tree-item").ToList().Single(b => b.text == monitor.title));
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.False, "A choice did not close the list.");
            Assert.That(list.ClassListContains("hap-button--on"), Is.False);
            yield return Until(() => Vector3.Distance(host.Navigation.View.transform.position, eye) <= .05f, 2f,
                () => $"camera {host.Navigation.View.transform.position}, area view {eye}");
            // The point's card opened beside it; Esc closes it, so the clicks below land on the scene.
            yield return Until(CardOpen, 2f, () => "The chosen point opened no card.");
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return Settle(.4f);

            Press(list);
            yield return Settle();
            Assert.That(host.Shell.HandleEscape(), Is.True);
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.False, "Esc did not close the list.");

            Press(list);
            yield return Settle();
            var outside = new Vector2(stage.worldBound.xMin + stage.worldBound.width * .75f, stage.worldBound.center.y);
            Assert.That(testWindow.rootVisualElement.panel.Pick(outside), Is.SameAs(stage));
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = outside, button = 0 });
            yield return null;
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.False, "A click on the scene did not close the list.");

            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            var sidebar = ui.Q(className: "sidebar");
            Assert.That(sidebar.Query<TextField>().ToList().Any(f => f.label == "Find an area or point"), Is.True, "The search did not go back to Scene Explorer.");
            Assert.That(sidebar.Query<Button>(className: "point-item").ToList().Count, Is.EqualTo(room.editor.hotspots.Count), "Scene Explorer keeps all point rows separately for editing.");
            Assert.That(sidebar.Q(className: "tree"), Is.Not.Null, "The tree did not go back to Scene Explorer.");
        }

        [UnityTest] public IEnumerator ListOfAnEmptySceneShowsOnlyTheOverview()
        {
            yield return new EnterPlayMode();
            yield return ListOfAnEmptySceneShowsOnlyTheOverviewInPlayMode();
        }

        IEnumerator ListOfAnEmptySceneShowsOnlyTheOverviewInPlayMode()
        {
            yield return OpenScene(p =>
            {
                p.editor.hotspots.Clear(); p.editor.zones.Clear();
                p.bedTrainings.Clear(); p.bedExams.Clear(); p.trainings.Clear(); p.equipment.Clear();
            });
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            var drawer = ui.Q(className: "scene-drawer");
            Assert.That(drawer.Query<Button>().ToList().Any(b => b.text == "Environment overview"), Is.True);
            Assert.That(drawer.Q(className: "point-item"), Is.Null);
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("hap-training")), Is.False, "Training shows for a scene without lessons.");
            // An error or an exception logged on the way fails the test (Unity's LogAssert default). Warnings are left
            // alone: the batch run warns about fonts it cannot load, which says nothing about the empty scene.
        }

        [UnityTest] public IEnumerator NearPointsJoinAndPartWhenTheCameraComesClose()
        {
            yield return new EnterPlayMode();
            yield return NearPointsJoinAndPartWhenTheCameraComesCloseInPlayMode();
        }

        IEnumerator NearPointsJoinAndPartWhenTheCameraComesCloseInPlayMode()
        {
            yield return OpenPairScene(.05f);
            var clusters = ShownOf("scene-cluster");
            Assert.That(clusters.Count, Is.EqualTo(1), "The two points did not join.");
            Assert.That(clusters[0].Q<Label>(className: "scene-cluster-count").text, Is.EqualTo("2"));
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("dot-pair-a")), Is.False);
            Press(clusters[0]);
            yield return Until(() => !host.Navigation.Moving, 5f, () => "The camera is still gliding.");
            yield return Settle();
            Assert.That(UiTestHelpers.IsShown(ui.Q<Button>("dot-pair-a")) && UiTestHelpers.IsShown(ui.Q<Button>("dot-pair-b")), Is.True,
                "The points did not part: " + string.Join(", ", ShownOf("scene-cluster").Concat(ShownOf("scene-dot")).Select(b => b.name)));
            Assert.That(ShownOf("scene-cluster"), Is.Empty);
            Assert.That(Vector3.Distance(host.Navigation.View.transform.position, pairCentre), Is.GreaterThanOrEqualTo(.35f - 1e-3f));

            testWindow.SendEvent(new Event { type = EventType.MouseMove, mousePosition = ui.Q<Button>("dot-pair-a").worldBound.center });
            yield return Settle(.1f);
            var label = ui.Q<Label>(className: "scene-dot-label");
            Assert.That(UiTestHelpers.IsShown(label), Is.True, "Hovering a point shows no title.");
            Assert.That(label.text, Is.EqualTo("Pair A"));
        }

        [UnityTest] public IEnumerator ClusterThatCannotPartOpensAList()
        {
            yield return new EnterPlayMode();
            yield return ClusterThatCannotPartOpensAListInPlayMode();
        }

        IEnumerator ClusterThatCannotPartOpensAListInPlayMode()
        {
            yield return OpenPairScene(.0005f);
            Press(ShownOf("scene-cluster").Single());
            yield return Until(() => !host.Navigation.Moving, 5f, () => "The camera is still gliding.");
            yield return Settle();
            var list = ui.Q(className: "scene-cluster-list");
            Assert.That(UiTestHelpers.IsShown(list), Is.True, "No list opened for points that cannot part.");
            Assert.That(list.Query<Button>().ToList().Select(b => b.text), Is.EqualTo(new[] { "Pair A", "Pair B" }));
            Press(list.Query<Button>().ToList().First(b => b.text == "Pair A"));
            yield return Settle(.05f);
            Assert.That(UiTestHelpers.IsShown(list), Is.False, "Choosing a point did not close the list.");
        }

        [UnityTest] public IEnumerator PointsHidesTheDotsAndTheChoiceIsSaved()
        {
            yield return new EnterPlayMode();
            yield return PointsHidesTheDotsAndTheChoiceIsSavedInPlayMode();
        }

        IEnumerator PointsHidesTheDotsAndTheChoiceIsSavedInPlayMode()
        {
            yield return OpenPairScene(1f);
            Assert.That(ShownOf("scene-dot").Count, Is.EqualTo(2), "The two points do not show as dots.");
            var points = ui.Q<Button>("hap-points");
            Assert.That(points.ClassListContains("hap-button--on"), Is.True);
            Press(points);
            yield return Settle();
            Assert.That(ShownOf("scene-dot").Concat(ShownOf("scene-cluster")), Is.Empty, "Points did not hide the dots.");
            Assert.That(points.ClassListContains("hap-button--on"), Is.False);
            Assert.That(StudioSettings.Load(StudioPaths.SettingsFile).showPoints, Is.False, "The choice was not saved.");

            Press(ui.Q<Button>("hap-editor"));
            yield return Settle();
            Assert.That(ui.Query<Button>(className: "pin").ToList().Any(UiTestHelpers.IsShown), Is.True, "The Editor lost its points.");
            Press(Visible("Exploration"));
            yield return Settle();
            Assert.That(ShownOf("scene-dot"), Is.Empty);

            Press(ui.Q<Button>("hap-home"));
            yield return Until(() => !UiTestHelpers.IsShown(ui.Q(className: "scene-hap")) && FogGone(), 30f, () => "Home did not open.");
            yield return Settle(1f);
            var entering = host.EnterScene(openedScene, EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The scene did not open again" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            yield return Settle();
            Assert.That(ShownOf("scene-dot"), Is.Empty, "The dots came back on the next visit.");
            Assert.That(ui.Q<Button>("hap-points").ClassListContains("hap-button--on"), Is.False);
            Press(ui.Q<Button>("hap-points"));
            yield return Settle();
            Assert.That(ShownOf("scene-dot").Count, Is.EqualTo(2), "Points did not bring the dots back.");
        }

        Vector3 pairCentre;

        // The team's room without its points, lessons or areas' points, and with two points of no area where the
        // overview looks, `gap` metres apart across the view: "Pair A" and "Pair B". Points of no area show in the
        // overview (their area and the active one are both none).
        IEnumerator OpenPairScene(float gap)
        {
            yield return OpenScene(copy =>
            {
                copy.editor.hotspots.Clear(); copy.bedTrainings.Clear(); copy.bedExams.Clear(); copy.trainings.Clear();
                var eye = Coordinates.ToUnity(copy.overview.position);
                pairCentre = Coordinates.ToUnity(copy.overview.target);
                var across = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(pairCentre - eye, Vector3.up)).normalized;
                copy.editor.hotspots.Add(new Hotspot { id = "pair-a", title = "Pair A", position = Coordinates.ToSource(pairCentre - across * gap / 2) });
                copy.editor.hotspots.Add(new Hotspot { id = "pair-b", title = "Pair B", position = Coordinates.ToSource(pairCentre + across * gap / 2) });
            });
            yield return Settle();
        }

        System.Collections.Generic.List<Button> ShownOf(string className) =>
            ui.Query<Button>(className: className).ToList().Where(UiTestHelpers.IsShown).ToList();

        [UnityTest] public IEnumerator PikoNarratesOnlyOnRequest()
        {
            yield return new EnterPlayMode();
            yield return OpenScene();
            var voice = UnityEngine.Object.FindObjectsByType<PikoPracticeVoice>(FindObjectsSortMode.None)
                .Single(v => v.name == "Piko scene voice");
            Assert.That(voice.Current, Is.Null, "Entering a room should be silent.");
            var chat = ui.Q<Button>(className: "piko-scene-chat-toggle");
            var intro = ui.Q<Button>("piko-room-intro");
            if (!UiTestHelpers.IsShown(intro)) Press(chat);
            yield return Settle();
            Assert.That(voice.Current, Is.Null, "Opening chat should be silent.");
            Press(intro);
            Assert.That(voice.Current, Does.Contain(NursingRoom().title));
            Press(intro);
            Assert.That(voice.Current, Is.Null);
            Press(chat);
            yield return Settle();
            var room = NursingRoom();
            yield return ClickMonitorPoint(room);
            Assert.That(voice.Current, Is.Null, "Opening a point should be silent.");
            var listen = ui.Q<Button>("point-card-listen");
            Assert.That(UiTestHelpers.IsShown(listen), Is.True);
            Press(listen);
            Assert.That(voice.Current, Does.Contain(room.editor.hotspots.Single(p => p.id == "nursing-monitor-point").title));
            Press(listen);
            Assert.That(voice.Current, Is.Null);
            Press(listen);
            Assert.That(voice.Current, Is.Not.Null, "The same point can be replayed.");
            Press(ui.Q<Button>("point-card-close"));
            Assert.That(voice.Current, Is.Null, "Closing the point stops narration.");
        }

        [UnityTest] public IEnumerator ClickingAPointOpensItsCard()
        {
            yield return new EnterPlayMode();
            yield return ClickingAPointOpensItsCardInPlayMode();
        }

        IEnumerator ClickingAPointOpensItsCardInPlayMode()
        {
            yield return OpenScene();
            var room = NursingRoom();
            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            yield return ClickMonitorPoint(room);
            var card = ui.Q(className: "point-card--scene");
            Assert.That(CardOpen(), Is.True, "Clicking the point opened no card.");
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "inspector")), Is.False, "The Inspector opened in Preview.");
            var order = PointOrder.For(room.editor).Select(p => p.id).ToList();
            int i = order.IndexOf(monitor.id) + 1, n = order.Count;
            Assert.That(card.Q<Label>(className: "point-card-kicker").text, Is.EqualTo($"POINT {i} OF {n}"));
            Assert.That(card.Q<Label>(className: "point-card-title").text, Is.EqualTo(monitor.title));
            Assert.That(card.Q<Label>(className: "point-card-text").text, Is.EqualTo(monitor.description));
            Assert.That(ui.Q<Label>("hap-point-count").text, Is.EqualTo($"{i} of {n}"));
            Assert.That(Vector3.Distance(host.Navigation.View.transform.position, eyeAtClick), Is.LessThan(.001f), "Clicking a point moved the camera.");
            Assert.That(card.worldBound.Overlaps(ui.Q(className: "scene-hap").worldBound), Is.False, "The card covers the control bar.");
            var piko = ui.Q(className: "piko-avatar");
            if (UiTestHelpers.IsShown(piko)) Assert.That(card.worldBound.Overlaps(piko.worldBound), Is.False, "The card covers Piko.");
            var marker = card.parent.Q(className: "point-marker");
            // Within 3 px: both are placed on whole pixels.
            Assert.That(Vector2.Distance(marker.worldBound.center, dotCentre), Is.LessThan(3f), "The card's pin is not where the point was.");

            Press(card.Q<Button>("point-card-close"));
            yield return Until(() => !CardOpen(), 1f, () => "× did not close the card.");
            yield return ClickMonitorPoint(room);
            Assert.That(CardOpen(), Is.True, "The point did not open its card again.");
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return Until(() => !CardOpen(), 1f, () => "Esc did not close the card.");
        }

        [UnityTest] public IEnumerator LongTextScrollsInsideTheCard()
        {
            yield return new EnterPlayMode();
            yield return LongTextScrollsInsideTheCardInPlayMode();
        }

        IEnumerator LongTextScrollsInsideTheCardInPlayMode()
        {
            yield return OpenScene(copy =>
            {
                var spot = copy.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
                spot.description = string.Join(" ", Enumerable.Repeat("The monitor shows practice values that change during the alarm demonstration.", 20));
                spot.title = new string('M', 100);
            });
            yield return ClickMonitorPoint(NursingRoom());
            Assert.That(CardOpen(), Is.True, "Clicking the point opened no card.");
            var stage = ui.Q(className: "stage");
            var card = ui.Q(className: "point-card--scene");
            float tallest = stage.worldBound.height - 16;
            yield return Settle(.3f);
            var words = card.Q<Label>(className: "point-card-text");
            float needed = words.MeasureTextSize(words.text, words.contentRect.width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y;
            Assert.That(words.contentRect.height, Is.GreaterThanOrEqualTo(needed - 1), "The text is cut.");
            var body = card.Q<ScrollView>("point-card-body");
            Assert.That(body.verticalScroller.highValue, Is.GreaterThan(0), "The long text does not scroll inside the card.");
            Assert.That(card.worldBound.height, Is.LessThanOrEqualTo(tallest));
            var title = card.Q<Label>(className: "point-card-title").worldBound;
            var box = card.worldBound;
            Assert.That(title.xMin >= box.xMin - .5f && title.xMax <= box.xMax + .5f && title.yMin >= box.yMin - .5f && title.yMax <= box.yMax + .5f, Is.True,
                $"The title runs out of the card: title {title}, card {box}");
        }

        [UnityTest] public IEnumerator PikoFocusRestoresRoomFieldOfView()
        {
            yield return new EnterPlayMode();
            yield return PikoFocusRestoresRoomFieldOfViewInPlayMode();
        }

        IEnumerator PikoFocusRestoresRoomFieldOfViewInPlayMode()
        {
            yield return OpenScene();
            var camera = host.Navigation.View;
            var piko = player.GetComponent<PikoPortrait>();
            camera.fieldOfView = 71f;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(piko.Ask("Take me to the patient monitor"), Is.True);
                yield return Until(() => CardOpen() && !host.Navigation.Moving, 5f);
                Assert.That(camera.fieldOfView, Is.LessThan(71f));
                var eye = camera.transform.position;
                var rotation = camera.transform.rotation;
                if (attempt == 0) Press(ui.Q<Button>("point-card-close"));
                else
                {
                    host.Navigation.Spectator = true;
                    var stage = ui.Q(className: "stage");
                    var position = stage.worldBound.min + new Vector2(60, 140);
                    testWindow.SendEvent(new Event { type = EventType.MouseDown, mousePosition = position, button = 1 });
                    host.Navigation.ReleasePointer();
                }
                Assert.That(camera.fieldOfView, Is.EqualTo(71f).Within(.01f));
                Assert.That(camera.transform.position, Is.EqualTo(eye));
                Assert.That(camera.transform.rotation, Is.EqualTo(rotation));
            }
        }

        [UnityTest] public IEnumerator CardClosesWhenTheUserLooksAway()
        {
            yield return new EnterPlayMode();
            yield return CardClosesWhenTheUserLooksAwayInPlayMode();
        }

        IEnumerator CardClosesWhenTheUserLooksAwayInPlayMode()
        {
            yield return OpenScene();
            yield return ClickMonitorPoint(NursingRoom());
            Assert.That(CardOpen(), Is.True, "Clicking the point opened no card.");
            var view = host.Navigation.View;
            var eye = view.transform.position;
            host.Navigation.Apply(new WorkplaceStudio.Core.Pose
            {
                position = Coordinates.ToSource(eye), target = Coordinates.ToSource(eye - view.transform.forward * 2f), fovDegrees = view.fieldOfView
            });
            var pin = ui.Q(className: "point-card--scene").parent.Q(className: "point-marker");
            bool pinnedBefore = UiTestHelpers.IsShown(pin);
            // A second, not a count of steps: a test step in play mode is not always one frame of the player.
            yield return Until(() => !CardOpen(), 1f, () =>
                $"The card stayed open after the point left the screen: pinned before {pinnedBefore}, " +
                $"point at {view.WorldToViewportPoint(host.PointWorldPosition(NursingRoom().editor.hotspots.Single(p => p.id == "nursing-monitor-point")))}, " +
                $"camera moving {host.Navigation.Moving}, title {ui.Q(className: "point-card--scene").Q<Label>(className: "point-card-title").text}.");
        }

        [UnityTest] public IEnumerator ListenGoesOnWhenTheUserTurnsAway()
        {
            yield return new EnterPlayMode();
            yield return ListenGoesOnWhenTheUserTurnsAwayInPlayMode();
        }

        IEnumerator ListenGoesOnWhenTheUserTurnsAwayInPlayMode()
        {
            yield return OpenScene();
            yield return ClickMonitorPoint(NursingRoom());
            var voice = UnityEngine.Object.FindObjectsByType<PikoPracticeVoice>(FindObjectsSortMode.None).Single(v => v.name == "Piko scene voice");
            Press(ui.Q<Button>("point-card-listen"));
            Assert.That(voice.Current, Is.Not.Null);
            var view = host.Navigation.View;
            var eye = view.transform.position;
            host.Navigation.Apply(new WorkplaceStudio.Core.Pose
            {
                position = Coordinates.ToSource(eye), target = Coordinates.ToSource(eye - view.transform.forward * 2f), fovDegrees = view.fieldOfView
            });
            yield return Settle(.8f);
            Assert.That(voice.Current, Is.Not.Null, "Turning away stopped Piko.");
            Assert.That(CardOpen(), Is.True, "Turning away closed the card he is reading.");
            Press(ui.Q<Button>("point-card-close"));
            Assert.That(voice.Current, Is.Null, "Closing the card did not stop Piko.");
        }

        [Test] public void ADraggedWindowStaysOnTheScreen()
        {
            var area = new Vector2(1280, 720); var size = new Vector2(340, 400);
            Assert.That(WindowDrag.Inside(new Vector2(300, 90), size, area), Is.EqualTo(new Vector2(300, 90)));
            Assert.That(WindowDrag.Inside(new Vector2(-900, -50), size, area), Is.EqualTo(new Vector2(8, 8)));
            Assert.That(WindowDrag.Inside(new Vector2(5000, 5000), size, area), Is.EqualTo(new Vector2(932, 312)));
        }

        [UnityTest] public IEnumerator CardFollowsAWindowResize()
        {
            yield return new EnterPlayMode();
            yield return CardFollowsAWindowResizeInPlayMode();
        }

        IEnumerator CardFollowsAWindowResizeInPlayMode()
        {
            yield return OpenScene();
            yield return ClickMonitorPoint(NursingRoom());
            Assert.That(CardOpen(), Is.True, "Clicking the point opened no card.");
            testWindow.position = new Rect(50, 50, 1000, 640);
            yield return Settle(.5f);
            var stage = ui.Q(className: "stage").worldBound;
            var card = ui.Q(className: "point-card--scene");
            var label = card.parent.Q(className: "point-label");
            var shown = (UiTestHelpers.IsShown(label) ? label : card).worldBound;
            Assert.That(shown.xMin >= stage.xMin - .5f && shown.xMax <= stage.xMax + .5f && shown.yMin >= stage.yMin - .5f && shown.yMax <= stage.yMax + .5f, Is.True,
                $"The card left the scene after the window changed size: card {shown}, scene {stage}");
            Assert.That(shown.Overlaps(ui.Q(className: "scene-hap").worldBound), Is.False, "The card covers the control bar after the window changed size.");
        }

        [UnityTest] public IEnumerator DeviceWithoutAPointShowsItsName()
        {
            yield return new EnterPlayMode();
            yield return DeviceWithoutAPointShowsItsNameInPlayMode();
        }

        IEnumerator DeviceWithoutAPointShowsItsNameInPlayMode()
        {
            EquipmentDefinition device = null;
            yield return OpenScene(copy =>
            {
                device = copy.equipment.First(d => d.kind != "bed");
                copy.editor.hotspots.RemoveAll(p => p.targetNode != null && p.targetNode.StartsWith(device.nodeName, StringComparison.Ordinal));
            });
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            Press(ui.Q(className: "scene-drawer").Query<Button>(className: "equipment-item").ToList().Single(b => b.text.StartsWith(device.title, StringComparison.Ordinal)));
            yield return Until(CardOpen, 2f, () => "Choosing the device opened no card.");
            var card = ui.Q(className: "point-card--scene");
            Assert.That(card.Q<Label>(className: "point-card-title").text, Is.EqualTo(device.title));
            foreach (var part in new[] { "point-card-kicker", "point-card-prev", "point-card-count", "point-card-next" })
                Assert.That(UiTestHelpers.IsShown(card.Q(className: part)), Is.False, part + " shows on the card of a device with no point.");
            Assert.That(UiTestHelpers.IsShown(card.Q<Button>("point-card-close")), Is.True);
        }

        [UnityTest] public IEnumerator EditorClosesTheCardAndTheList()
        {
            yield return new EnterPlayMode();
            yield return EditorClosesTheCardAndTheListInPlayMode();
        }

        IEnumerator EditorClosesTheCardAndTheListInPlayMode()
        {
            yield return OpenScene();
            yield return ClickMonitorPoint(NursingRoom());
            Assert.That(CardOpen(), Is.True, "Clicking the point opened no card.");
            var drawer = ui.Q(className: "scene-drawer");
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.True);
            Press(ui.Q<Button>("hap-editor"));
            yield return Settle(.5f);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "point-card--scene")), Is.False, "The card stays in the Editor.");
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.False, "The list stays open in the Editor.");
            Press(Visible("Exploration"));
            yield return Settle(.5f);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.True);
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "point-card--scene")), Is.False, "The card came back with Preview.");
            Assert.That(drawer.ClassListContains("scene-drawer--open"), Is.False, "The list came back with Preview.");
        }

        [UnityTest] public IEnumerator PointsOffStillOpensTheCardFromTheList()
        {
            yield return new EnterPlayMode();
            yield return PointsOffStillOpensTheCardFromTheListInPlayMode();
        }

        IEnumerator PointsOffStillOpensTheCardFromTheListInPlayMode()
        {
            yield return OpenScene();
            Press(ui.Q<Button>("hap-points"));
            yield return Settle();
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            var monitor = NursingRoom().editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            var drawer = ui.Q(className: "scene-drawer");
            Press(drawer.Query<Button>(className: "point-item").ToList().FirstOrDefault(b => b.text == "• " + monitor.title)
                ?? drawer.Query<Button>(className: "tree-item").ToList().Single(b => b.text == monitor.title));
            yield return Until(CardOpen, 4f, () => "Choosing a point with Points off opened no card.");
            var card = ui.Q(className: "point-card--scene");
            Assert.That(UiTestHelpers.IsShown(card.parent.Q(className: "point-marker")), Is.True, "The chosen point has no pin.");
            Assert.That(ui.Query<Button>(className: "scene-dot").ToList().Any(UiTestHelpers.IsShown), Is.False, "Dots show with Points off.");
        }

        Vector2 dotCentre;
        Vector3 eyeAtClick;

        // Turns to the monitor's saved view and clicks its point's dot, then lets the card settle in.
        IEnumerator ClickMonitorPoint(TrainingProject room)
        {
            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            yield return Until(() => !host.Navigation.Moving, 5f, () => "The camera is still moving.");
            host.Navigation.Apply(room.editor.zones.Single(z => z.id == monitor.zoneId).camera);
            yield return ClickDot(monitor.id);
        }

        // Clicks a point's dot where it shows now, then lets the card settle in.
        IEnumerator ClickDot(string id)
        {
            yield return Until(() => UiTestHelpers.IsShown(ui.Q<Button>("dot-" + id)), 3f, () => "The point " + id + " does not show.");
            yield return Settle(.1f);
            var dot = ui.Q<Button>("dot-" + id);
            dotCentre = dot.worldBound.center;
            eyeAtClick = host.Navigation.View.transform.position;
            var picked = testWindow.rootVisualElement.panel.Pick(dotCentre);
            string Chain(VisualElement e)
            {
                var parts = new System.Collections.Generic.List<string>();
                for (; e != null; e = e.parent)
                    parts.Add($"{e.name}[{string.Join(".", e.GetClasses())}] d={e.resolvedStyle.display} o={e.resolvedStyle.opacity} inline={e.style.display.keyword}/{e.style.display.value}");
                return string.Join(" < ", parts);
            }
            Assert.That(picked == dot || picked?.parent == dot, Is.True, "The click on the point lands on " + Chain(picked));
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = dotCentre, button = 0 });
            yield return Settle(.6f);
        }

        // The scene's card is open and has faded in (its layer drops the class at once when it closes).
        bool CardOpen() => ui.Q(className: "point-card--scene")?.parent?.ClassListContains("point-layer--shown") == true;

        [UnityTest] public IEnumerator NextGoesToTheFollowingPointAndStopsAtTheEnds()
        {
            yield return new EnterPlayMode();
            yield return NextGoesToTheFollowingPointAndStopsAtTheEndsInPlayMode();
        }

        IEnumerator NextGoesToTheFollowingPointAndStopsAtTheEndsInPlayMode()
        {
            yield return OpenScene();
            var order = PointOrder.For(NursingRoom().editor);
            int n = order.Count;
            var card = ui.Q(className: "point-card--scene");
            yield return ChooseFromList(order[0]);
            Assert.That(ui.Q<Button>("hap-prev").enabledSelf, Is.False, "‹ works on the first point.");
            Assert.That(ui.Q<Label>("hap-point-count").text, Is.EqualTo($"1 of {n}"));
            Submit(ui.Q<Button>("hap-next"));
            yield return UntilCardShows(order[1].title);
            Assert.That(ui.Q<Label>("hap-point-count").text, Is.EqualTo($"2 of {n}"));
            yield return ChooseFromList(order[n - 1]);
            Assert.That(ui.Q<Label>("hap-point-count").text, Is.EqualTo($"{n} of {n}"));
            Assert.That(ui.Q<Button>("hap-next").enabledSelf, Is.False, "› works on the last point.");
        }

        // A ‹ or › with nowhere to go shows dimmed, not nearly gone: 40 % of its colour, from Button:disabled alone
        // (final review Minor 6: it showed at 10 %; the user chose 40 % on 2026-12-14).
        [UnityTest] public IEnumerator ADisabledArrowShowsAtFortyPercent()
        {
            yield return new EnterPlayMode();
            yield return ADisabledArrowShowsAtFortyPercentInPlayMode();
        }

        IEnumerator ADisabledArrowShowsAtFortyPercentInPlayMode()
        {
            yield return OpenScene();
            var order = PointOrder.For(NursingRoom().editor);
            var card = ui.Q(className: "point-card--scene");
            yield return ChooseFromList(order[0]);
            var previous = ui.Q<Button>("hap-prev");
            Assert.That(previous.enabledSelf, Is.False, "‹ works on the first point.");
            yield return Settle();
            float shown = previous.resolvedStyle.opacity * previous.resolvedStyle.color.a;
            Assert.That(shown, Is.EqualTo(.4f).Within(.02f), $"The disabled ‹ shows at {shown * 100f:0} % of its colour.");
        }

        [UnityTest] public IEnumerator NextStaysOnScreenOrGlides()
        {
            yield return new EnterPlayMode();
            yield return NextStaysOnScreenOrGlidesInPlayMode();
        }

        IEnumerator NextStaysOnScreenOrGlidesInPlayMode()
        {
            Hotspot farC = null;
            yield return OpenScene(copy =>
            {
                copy.editor.hotspots.Clear(); copy.bedTrainings.Clear(); copy.bedExams.Clear(); copy.trainings.Clear();
                var eye = Coordinates.ToUnity(copy.overview.position);
                var centre = Coordinates.ToUnity(copy.overview.target);
                var forward = (centre - eye).normalized;
                var across = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(forward, Vector3.up)).normalized;
                copy.editor.hotspots.Add(new Hotspot { id = "near-a", title = "Near A", position = Coordinates.ToSource(centre - across * .5f) });
                copy.editor.hotspots.Add(new Hotspot { id = "near-b", title = "Near B", position = Coordinates.ToSource(centre + across * .5f) });
                farC = new Hotspot { id = "far-c", title = "Far C", position = Coordinates.ToSource(eye - forward * 3f) };
                copy.editor.hotspots.Add(farC);
            });
            yield return ClickDot("near-a");
            yield return UntilCardShows("Near A");
            var card = ui.Q(className: "point-card--scene");
            var eye = host.Navigation.View.transform.position;
            Submit(ui.Q<Button>("hap-next"));
            yield return Settle(1f);
            Assert.That(Vector3.Distance(host.Navigation.View.transform.position, eye), Is.LessThan(.001f), "Next moved the camera to a point already on the screen.");
            Assert.That(card.Q<Label>(className: "point-card-title").text, Is.EqualTo("Near B"));
            Submit(ui.Q<Button>("hap-next"));
            yield return UntilCardShows("Far C");
            var viewport = host.Navigation.View.WorldToViewportPoint(Coordinates.ToUnity(farC.position));
            Assert.That(viewport.z, Is.GreaterThan(0), "Far C is behind the camera.");
            Assert.That(viewport.x, Is.InRange(.45f, .55f));
            Assert.That(viewport.y, Is.InRange(.45f, .55f));
        }

        [UnityTest] public IEnumerator QuickPressesEndOnTheLastPoint()
        {
            yield return new EnterPlayMode();
            yield return QuickPressesEndOnTheLastPointInPlayMode();
        }

        IEnumerator QuickPressesEndOnTheLastPointInPlayMode()
        {
            yield return OpenScene();
            var order = PointOrder.For(NursingRoom().editor);
            Assert.That(order.Count, Is.GreaterThanOrEqualTo(4));
            yield return ChooseFromList(order[0]);
            var card = ui.Q(className: "point-card--scene");
            for (int press = 0; press < 3; press++)
            {
                Submit(ui.Q<Button>("hap-next"));
                testWindow.Repaint();
                yield return null;
            }
            yield return UntilCardShows(order[3].title);
            Assert.That(ui.Q<Label>("hap-point-count").text, Is.EqualTo($"4 of {order.Count}"));
        }

        // A point from the list (List on the control bar), then its card once the camera has stopped.
        IEnumerator ChooseFromList(Hotspot spot)
        {
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            var drawer = ui.Q(className: "scene-drawer");
            Press(drawer.Query<Button>(className: "point-item").ToList().FirstOrDefault(b => b.text == "• " + spot.title)
                ?? drawer.Query<Button>(className: "tree-item").ToList().First(b => b.text == spot.title));
            yield return UntilCardShows(spot.title);
        }

        // The camera has stopped and the card shows this title; a card with no room beside its point is opened from its
        // label.
        IEnumerator UntilCardShows(string title)
        {
            var card = ui.Q(className: "point-card--scene");
            string Shown() => card.Q<Label>(className: "point-card-title").text;
            yield return Until(() => !host.Navigation.Moving && CardOpen() && Shown() == title, 6f,
                () => $"card {(CardOpen() ? Shown() : "closed")}, camera moving {host.Navigation.Moving}");
            var label = card.parent.Q(className: "point-label");
            if (!UiTestHelpers.IsShown(label)) { yield return Settle(.1f); yield break; }
            foreach (var type in new[] { EventType.MouseMove, EventType.MouseDown, EventType.MouseUp })
                testWindow.SendEvent(new Event { type = type, mousePosition = label.worldBound.center, button = 0 });
            yield return Settle(.4f);
        }

        // A button's action without the keyboard focus: the card's buttons change under quick presses. A navigation event
        // goes to the focused element (or the panel) unless it names its target.
        static void Submit(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        // The home screen fades out over the scene for 0.4 s; the scene takes clicks from the start (home review).
        [UnityTest] public IEnumerator LeavingHomeLetsTheSceneTakeClicks()
        {
            yield return new EnterPlayMode();
            yield return LeavingHomeLetsTheSceneTakeClicksInPlayMode();
        }

        IEnumerator LeavingHomeLetsTheSceneTakeClicksInPlayMode()
        {
            yield return LoadStudio();
            SceneEntry Room() => host.Scenes.FirstOrDefault(e => e.Kind == SceneKind.Team && e.EnvironmentId == "nursing-skills-room");
            yield return WaitUntil(() => Room() != null && FogGone(), 120f, () => "The scene is not in the library.");
            var entering = host.EnterScene(Room(), EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The scene did not open" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            var home = ui.Q(className: "home-screen");
            Assert.That(UiTestHelpers.IsShown(home) && home.ClassListContains("home-screen--leaving"), Is.True, "The home screen was already gone.");
            testWindow.Repaint();
            yield return null;
            var picked = ui.panel.Pick(ui.Q(className: "stage").worldBound.center);
            for (var element = picked; element != null; element = element.parent)
                Assert.That(element, Is.Not.SameAs(home), "The fading home screen takes the click (" + picked?.name + ").");
        }

        // The strip's hint to hover for the source photo shows only while a scene on the strip has one (home review).
        [UnityTest] public IEnumerator StripHintShowsOnlyWithAPhotoOnTheStrip()
        {
            yield return new EnterPlayMode();
            yield return StripHintShowsOnlyWithAPhotoOnTheStripInPlayMode();
        }

        IEnumerator StripHintShowsOnlyWithAPhotoOnTheStripInPlayMode()
        {
            string projects = null;
            yield return LoadStudio(folder => projects = folder);
            yield return WaitUntil(() => FogGone() && ui.Query(className: "scene-item").ToList().Any(UiTestHelpers.IsShown), 60f,
                () => "The strip did not fill.");
            yield return Settle();
            var hint = ui.Q(className: "home-strip-hint");
            Assert.That(hint, Is.Not.Null);
            Assert.That(UiTestHelpers.IsShown(hint), Is.False, "The strip says to hover for a photo, but none of its scenes has one.");

            // A scene of the user's own with its source photo.
            var copy = NursingRoom();
            copy.title = "Ward";
            var ward = Path.Combine(projects, "ward");
            ProjectStore.Save(ward, copy, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            var photo = new Texture2D(64, 64);
            Directory.CreateDirectory(Path.Combine(ward, SceneSource.Folder));
            File.WriteAllBytes(Path.Combine(ward, SceneSource.Folder, "photo.jpg"), photo.EncodeToJPG());
            UnityEngine.Object.DestroyImmediate(photo);
            host.RefreshScenes();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "ward" && UiTestHelpers.IsShown(e)), 30f,
                () => "The photo scene is not on the strip.");
            yield return Settle();
            Assert.That(UiTestHelpers.IsShown(hint), Is.True, "A scene on the strip has a photo, but the hint is gone.");
        }

        // The strip's names sit above their line: the scene screen's own title rule does not reach them (home review).
        [UnityTest] public IEnumerator StripNamesSitAboveTheirLine()
        {
            yield return new EnterPlayMode();
            yield return StripNamesSitAboveTheirLineInPlayMode();
        }

        IEnumerator StripNamesSitAboveTheirLineInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => FogGone() && ui.Query(className: "scene-item").ToList().Any(UiTestHelpers.IsShown), 60f,
                () => "The strip did not fill.");
            yield return Settle();
            var shown = ui.Query(className: "scene-item").ToList().Where(UiTestHelpers.IsShown).ToList();
            Assert.That(shown, Is.Not.Empty);
            foreach (var item in shown)
            {
                var name = item.Q(className: "scene-heading").Q<Label>();
                var line = item.Q<Label>(className: "scene-meta--strip");
                Assert.That(name.worldBound.yMax, Is.LessThanOrEqualTo(line.worldBound.yMin + 0.5f), item.name + "'s name covers its line.");
            }
        }

        // Each Settings section starts the same distance under its heading: a label right under a heading adds no space
        // of its own (home review: Piko's first row sat 40 px under its heading, the other sections' rows 12 px).
        [UnityTest] public IEnumerator SettingsSectionsStartTheSameDistanceUnderTheirHeadings()
        {
            yield return new EnterPlayMode();
            yield return SettingsSectionsStartTheSameDistanceUnderTheirHeadingsInPlayMode();
        }

        IEnumerator SettingsSectionsStartTheSameDistanceUnderTheirHeadingsInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);
            Press(ui.Q<Button>("topbar-settings"));
            var window = ui.Q(className: "settings-window");
            Assert.That(window, Is.Not.Null, "No Settings window.");
            yield return WaitUntil(() => window.ClassListContains("iris--open"), 2f);
            yield return Settle();
            var items = window.Query<Button>(className: "settings-menu-item").ToList();
            Assert.That(items.Count, Is.EqualTo(5), "Settings has fewer sections than expected.");
            var gaps = new System.Collections.Generic.List<(string name, float gap)>();
            foreach (var item in items)
            {
                Press(item);
                yield return Settle();
                var heading = window.Query<Label>(className: "iris-kicker").ToList().Single(UiTestHelpers.IsShown);
                var row = heading.parent[heading.parent.IndexOf(heading) + 1];
                gaps.Add((heading.text, row.worldBound.yMin - heading.worldBound.yMax));
            }
            foreach (var (name, gap) in gaps)
                Assert.That(gap, Is.EqualTo(gaps[0].gap).Within(1f),
                    $"The row under {name} starts {gap} px under it, the row under {gaps[0].name} {gaps[0].gap} px.");
        }

        // Esc closes only what is on top: the large video, a menu or a dialog over the card, never the card behind it
        // (final review).
        [UnityTest] public IEnumerator EscClosesTheLargeVideoAndKeepsTheCard()
        {
            yield return new EnterPlayMode();
            yield return EscClosesTheLargeVideoAndKeepsTheCardInPlayMode();
        }

        IEnumerator EscClosesTheLargeVideoAndKeepsTheCardInPlayMode()
        {
            yield return OpenMonitorCard();
            Button Enlarge() => ui.Query<Button>().ToList().FirstOrDefault(b => b.text == "Enlarge video");
            yield return Until(() => Enlarge() != null, 5f, () => "The monitor's card has no Enlarge video.");
            Submit(Enlarge());
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Not.Null, "The video did not enlarge.");
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return Settle();
            Assert.That(ui.Q(className: "hotspot-video-large"), Is.Null, "Esc left the large video open.");
            Assert.That(CardOpen(), Is.True, "Esc on the large video also closed the card.");
        }

        [UnityTest] public IEnumerator EscCancelsADialogAndKeepsTheCard()
        {
            yield return new EnterPlayMode();
            yield return EscCancelsADialogAndKeepsTheCardInPlayMode();
        }

        IEnumerator EscCancelsADialogAndKeepsTheCardInPlayMode()
        {
            yield return OpenMonitorCard();
            bool accepted = false;
            typeof(DesktopBootstrap).GetMethod("ShowModal", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(host, new object[] { "Unsaved changes", "Test", "Discard", (Action)(() => accepted = true), true });
            Assert.That(ui.Q(className: "modal-card"), Is.Not.Null, "The dialog did not open.");
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return Settle();
            Assert.That(CardOpen(), Is.True, "Esc on a dialog closed the card behind it.");
            Assert.That(ui.Q(className: "modal-card"), Is.Null, "Esc did not cancel the dialog.");
            Assert.That(accepted, Is.False, "Esc accepted the dialog.");
        }

        IEnumerator OpenMonitorCard()
        {
            // The monitor's point with a YouTube video (a still on the card), in a copy of the room.
            yield return OpenScene(copy => copy.editor.hotspots.First(h => h.id == "nursing-monitor-point").video = new HotspotVideo { youtubeId = "M7lc1UVf-VE" });
            // From the list: at the start view the monitor's point may sit in a cluster.
            var title = NursingRoom().editor.hotspots.First(h => h.id == "nursing-monitor-point").title;
            Submit(ui.Q<Button>("hap-list"));
            yield return Settle();
            Submit(ui.Query<Button>(className: "point-item").ToList().FirstOrDefault(b => b.text == "• " + title)
                ?? ui.Query<Button>(className: "tree-item").ToList().FirstOrDefault(b => b.text == title));
            yield return Until(() => CardOpen(), 10f, () => "The monitor's card did not open.");
            yield return Settle();
        }

        // × during the camera's glide to a close-up keeps the card closed when the camera stops (final review).
        [UnityTest] public IEnumerator CloseDuringAGlideKeepsTheCardClosed()
        {
            yield return new EnterPlayMode();
            yield return CloseDuringAGlideKeepsTheCardClosedInPlayMode();
        }

        IEnumerator CloseDuringAGlideKeepsTheCardClosedInPlayMode()
        {
            yield return OpenScene(copy =>
            {
                copy.editor.hotspots.Clear(); copy.bedTrainings.Clear(); copy.bedExams.Clear(); copy.trainings.Clear();
                var eye = Coordinates.ToUnity(copy.overview.position);
                var centre = Coordinates.ToUnity(copy.overview.target);
                var forward = (centre - eye).normalized;
                copy.editor.hotspots.Add(new Hotspot { id = "near-a", title = "Near A", position = Coordinates.ToSource(centre) });
                copy.editor.hotspots.Add(new Hotspot { id = "far-c", title = "Far C", position = Coordinates.ToSource(eye - forward * 3f) });
            });
            yield return ClickDot("near-a");
            yield return UntilCardShows("Near A");
            Submit(ui.Q<Button>("hap-next"));
            yield return Until(() => host.Navigation.Moving, 2f, () => "Next did not glide to the point behind the camera.");
            Submit(ui.Q(className: "point-card--scene").Q<Button>("point-card-close"));
            yield return Until(() => !host.Navigation.Moving, 5f, () => "The glide did not end.");
            yield return Settle(1f);
            Assert.That(CardOpen(), Is.False, "The card closed with × came back when the camera stopped.");
        }

        // H and Points change nothing while Watch build hides the points (final review).
        [UnityTest] public IEnumerator PointsStayWhileTheBuildPlays()
        {
            yield return new EnterPlayMode();
            yield return PointsStayWhileTheBuildPlaysInPlayMode();
        }

        IEnumerator PointsStayWhileTheBuildPlaysInPlayMode()
        {
            yield return LoadStudio(projects => ProjectStore.Save(Path.Combine(projects, "build-copy"), NursingRoom(),
                LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + NursingRoom().modelFile)));
            yield return WaitUntil(() => ui.Query<FilmstripItem>().ToList().Any(i => i.name == "build-copy") && FogGone(), 120f);
            var entry = ui.Query<FilmstripItem>().ToList().First(i => i.name == "build-copy").Entry;
            var entering = host.EnterScene(entry, EnterMode.WatchBuild);
            yield return WaitUntil(() => ui.Q(className: "forge-overlay") != null, 60f,
                () => "The build did not start" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            bool before = host.Settings.showPoints;
            typeof(DesktopBootstrap).GetMethod("TogglePoints", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(host, null);
            Assert.That(host.Settings.showPoints, Is.EqualTo(before), "Points changed while the build hid the points.");
        }

        // Closing the list lets go of its search, so H and F11 work again (final review).
        [UnityTest] public IEnumerator ClosingTheListLetsGoOfItsSearch()
        {
            yield return new EnterPlayMode();
            yield return ClosingTheListLetsGoOfItsSearchInPlayMode();
        }

        IEnumerator ClosingTheListLetsGoOfItsSearchInPlayMode()
        {
            yield return OpenScene();
            Submit(ui.Q<Button>("hap-list"));
            yield return Settle();
            var search = ui.Q(className: "scene-drawer")?.Q<TextField>();
            Assert.That(search, Is.Not.Null, "The list has no search field.");
            search.Focus();
            yield return null;
            Assert.That(ShortcutGuard.Allows(ui.panel.focusController.focusedElement), Is.False, "The search did not take the keyboard.");
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return Settle(.5f);
            Assert.That(ShortcutGuard.Allows(ui.panel.focusController.focusedElement), Is.True,
                "The closed list's search keeps the keyboard: H would type into it.");
        }

        [UnityTest] public IEnumerator PreviewShowsResultsAsToastsOnly()
        {
            yield return new EnterPlayMode();
            yield return PreviewShowsResultsAsToastsOnlyInPlayMode();
        }

        IEnumerator PreviewShowsResultsAsToastsOnlyInPlayMode()
        {
            yield return OpenScene();
            Assert.That(ShownToasts(), Is.Empty, "Entering the scene showed a toast.");
            var room = NursingRoom();
            var monitor = room.editor.hotspots.Single(p => p.id == "nursing-monitor-point");
            var area = room.editor.zones.Single(z => z.id == monitor.zoneId);
            Press(ui.Q<Button>("hap-list"));
            yield return Settle();
            Press(ui.Q(className: "scene-drawer").Query<Button>(className: "tree-item").ToList().First(b => b.text == area.title));
            yield return Until(() => !host.Navigation.Moving, 5f, () => "The camera did not stop.");
            yield return Settle(.5f);
            Assert.That(ShownToasts(), Is.Empty, "Opening a saved view showed a toast.");
            Assert.That(ui.Q<Label>(className: "status").text, Is.EqualTo("Saved view opened."));

            var message = typeof(DesktopBootstrap).GetMethod("Message", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            message.Invoke(host, new object[] { "Saved: test" });
            yield return Settle(.3f);
            var row = ui.Q(className: "studio-toast-row--top");
            Assert.That(row, Is.Not.Null, "A result in Preview showed no toast at the top.");
            Assert.That(row.Q<Label>(className: "studio-toast-text").text, Is.EqualTo("Saved: test"));
            yield return Settle(3.6f);
            Assert.That(ui.Q(className: "studio-toast-row--top"), Is.Null, "The toast stayed.");

            Press(ui.Q<Button>("hap-editor"));
            yield return Settle(.5f);
            message.Invoke(host, new object[] { "Editor note" });
            yield return Settle(.3f);
            Assert.That(ShownToasts(), Is.Empty, "The Editor showed a toast.");
            Assert.That(ui.Q<Label>(className: "status").text, Is.EqualTo("Editor note"));
        }

        System.Collections.Generic.List<VisualElement> ShownToasts() =>
            ui.Query(className: "studio-toast").ToList().Where(UiTestHelpers.IsShown).ToList();

        [UnityTest] public IEnumerator HapHidesWhileAJobRunsAndComesBack()
        {
            yield return new EnterPlayMode();
            yield return HapHidesWhileAJobRunsAndComesBackInPlayMode();
        }

        IEnumerator HapHidesWhileAJobRunsAndComesBackInPlayMode()
        {
            yield return OpenScene();
            var room = NursingRoom();
            var hap = ui.Q(className: "scene-hap");

            var lesson = room.trainings.First(TrainingRun.HasExamSteps);
            Press(ui.Q<Button>("hap-training"));
            yield return null;
            Press(ActivityButton(lesson.title.en, "practice"));
            yield return Until(() => !UiTestHelpers.IsShown(hap), 5f, () => "The hap stays during the training.");
            yield return Until(() => Visible("Leave training") != null, 5f, () => "The training did not start.");
            Press(Visible("Leave training"));
            yield return Until(() => UiTestHelpers.IsShown(hap), 5f, () => "The hap did not come back after the training.");

            Press(ui.Q<Button>("hap-training"));
            yield return null;
            Press(ActivityButton(lesson.title.en, "exam"));
            yield return Until(() => !UiTestHelpers.IsShown(hap), 5f, () => "The hap stays during the exam.");
            yield return Until(() => Visible("Leave exam") != null, 5f, () => "The exam did not start.");
            Press(Visible("Leave exam"));
            yield return Settle();
            yield return Until(() => UiTestHelpers.IsShown(hap), 5f, () => "The hap did not come back after the exam.");
        }

        [UnityTest] public IEnumerator PikoChatLeavesTheBarAlone()
        {
            yield return new EnterPlayMode();
            yield return PikoChatLeavesTheBarAloneInPlayMode();
        }

        IEnumerator PikoChatLeavesTheBarAloneInPlayMode()
        {
            yield return OpenScene();
            var chat = ui.Q(className: "piko-scene-chat");
            var toggle = ui.Q<Button>(className: "piko-scene-chat-toggle");
            var hap = ui.Q(className: "scene-hap");
            if (UiTestHelpers.IsShown(chat)) Press(toggle);
            yield return Settle(.5f);
            var centred = hap.worldBound;
            Press(toggle);
            yield return Settle(.5f);
            Assert.That(UiTestHelpers.IsShown(chat), Is.True);
            Assert.That(hap.worldBound.Overlaps(ui.Q("piko-scene-window").worldBound), Is.False, "Piko's window covers the bar.");
            Assert.That(Mathf.Abs(hap.worldBound.center.x - centred.center.x), Is.LessThanOrEqualTo(2), "The bar moved.");
            Press(toggle);
        }

        [UnityTest] public IEnumerator SceneTitleAndHelpFadeAfterFourSeconds()
        {
            yield return new EnterPlayMode();
            yield return SceneTitleAndHelpFadeAfterFourSecondsInPlayMode();
        }

        IEnumerator SceneTitleAndHelpFadeAfterFourSecondsInPlayMode()
        {
            yield return OpenScene();
            // The title and the controls show from the moment the scene is ready; the home screen fades out after that.
            float entered = sceneReadyAt;
            var title = ui.Q<Label>(className: "scene-screen-title");
            var help = ui.Q<Label>(className: "scene-help");
            Assert.That(title.text, Is.EqualTo(openedScene.Title));
            Assert.That(help.text, Does.Contain("WASD"));
            Assert.That(UiTestHelpers.IsShown(title), Is.True, "The scene's name does not show.");
            Assert.That(help.ClassListContains("fading-label--shown"), Is.True, "The controls do not show on entering.");
            yield return Settle();
            foreach (var old in new[] { "stage-help", "equipment-badge" })
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: old)), Is.False, old + " shows in Preview.");

            // Still there after three seconds, gone by four and a half.
            yield return Settle(3f - (Time.realtimeSinceStartup - entered));
            Assert.That(help.ClassListContains("fading-label--shown"), Is.True,
                "The controls went before four seconds.");
            yield return Until(() => !help.ClassListContains("fading-label--shown"),
                4.5f - (Time.realtimeSinceStartup - entered), () => "The controls still show after 4.5 s.");

            Press(ui.Q<Button>("hap-help"));
            Assert.That(help.ClassListContains("fading-label--shown"), Is.True, "Controls did not show the controls again.");
        }

        // Opens the team's nursing room, or (with `change`) a copy of it changed by `change` and saved as "Scene copy",
        // and waits until the scene shows with its control bar.
        IEnumerator OpenScene(Action<TrainingProject> change = null)
        {
            yield return LoadStudio(change == null ? null : (Action<string>)(projects =>
            {
                var copy = NursingRoom();
                copy.title = "Scene copy";
                change(copy);
                ProjectStore.Save(Path.Combine(projects, "scene-copy"), copy,
                    LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            }));
            Func<SceneEntry> find = change == null
                ? (Func<SceneEntry>)(() => host.Scenes.FirstOrDefault(e => e.Kind == SceneKind.Team && e.EnvironmentId == "nursing-skills-room"))
                : () => host.Scenes.FirstOrDefault(e => e.Folder != null && Path.GetFileName(e.Folder) == "scene-copy");
            yield return WaitUntil(() => find() != null && FogGone(), 120f, () => "The scene is not in the library.");
            openedScene = find();
            var entering = host.EnterScene(openedScene, EnterMode.Open);
            yield return Until(() => host.Navigation.Ready && UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 60f,
                () => "The scene did not open" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            sceneReadyAt = Time.realtimeSinceStartup;
            // The home screen fades out over the scene (0.4 s) and takes the pointer until it is gone.
            yield return Until(() => !UiTestHelpers.IsShown(ui.Q(className: "home-screen")), 2f, () => "The home screen did not go.");
            // The styles that follow the layout change (the hidden bars) resolve on the next passes.
            yield return Settle();
        }

        // The shipped room as the app holds it: its formatVersion 1 bed lessons converted into trainings.
        static TrainingProject NursingRoom()
        {
            var room = TrainingJson.Clone(TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text)
                .environments.First(e => e.environmentId == "nursing-skills-room"));
            TrainingMigration.Upgrade(room);
            return room;
        }

        // The first shown button with this text.
        Button Visible(string text) => ui.Query<Button>().ToList().FirstOrDefault(b => b.text == text && UiTestHelpers.IsShown(b));

        IEnumerator ChooseMenuRow(string text, string after = null)
        {
            yield return UiTestHelpers.ChooseMenuRow(ui, text, after);
            yield return Settle(.05f);
        }

        // The test window's panel lays out and resolves styles when it repaints.
        IEnumerator Settle(float seconds = .25f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do { testWindow.Repaint(); yield return null; } while (Time.realtimeSinceStartup < until);
        }

        IEnumerator Until(Func<bool> done, float seconds, Func<string> state = null)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) { testWindow.Repaint(); yield return null; }
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s." + (state != null ? " " + state() : ""));
        }
    }
}
#endif
