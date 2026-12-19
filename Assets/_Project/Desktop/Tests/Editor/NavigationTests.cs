#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using WorkplaceStudio.Desktop;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Tests
{
    public sealed class NavigationTests
    {
        const string ScenePath = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";
        GameObject player;
        InputGateTestWindow testWindow;
        IStudioHost host;
        VisualElement ui;
        string dataFolder, savedData, savedProjects, savedEngine;

        [UnityTearDown] public IEnumerator CleanUp()
        {
            if (player != null) Object.Destroy(player);
            if (testWindow != null) testWindow.Close();
            yield return null;
            if (dataFolder != null)
            {
                Environment.SetEnvironmentVariable(StudioPaths.DataVariable, savedData);
                Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, savedProjects);
                Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", null);
                Environment.SetEnvironmentVariable(SceneEngine.Variable, savedEngine);
                try { if (Directory.Exists(dataFolder)) Directory.Delete(dataFolder, true); }
                catch (IOException) { }
            }
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest] public IEnumerator PillHoldsScenesAndCreateAndGearFollows()
        {
            yield return new EnterPlayMode();
            yield return PillHoldsScenesAndCreateAndGearFollowsInPlayMode();
        }

        IEnumerator PillHoldsScenesAndCreateAndGearFollowsInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            var topbar = ui.Q(className: "studio-topbar");
            var pill = topbar.Q(className: "nav-pill");
            var scenes = ui.Q<Button>("topbar-scenes");
            var create = ui.Q<Button>("topbar-create");
            var gear = ui.Q<Button>("topbar-settings");

            Assert.That(pill, Is.Not.Null);
            Assert.That(scenes, Is.Not.Null);
            Assert.That(create, Is.Not.Null);
            Assert.That(gear, Is.Not.Null);
            Assert.That(scenes.parent, Is.SameAs(pill));
            Assert.That(create.parent, Is.SameAs(pill));
            Assert.That(gear.parent, Is.SameAs(topbar));
            Assert.That(pill.IndexOf(scenes), Is.LessThan(pill.IndexOf(create)));
            Assert.That(topbar.IndexOf(pill), Is.LessThan(topbar.IndexOf(gear)));
            Assert.That(topbar.Q(className: "topbar-brand").focusable, Is.False);
            Assert.That(scenes.ClassListContains("btn") && scenes.ClassListContains("btn--tertiary") && scenes.ClassListContains("btn--nav"), Is.True);
            Assert.That(create.ClassListContains("btn") && create.ClassListContains("btn--tertiary") && create.ClassListContains("btn--nav"), Is.True);
            Assert.That(StudioButtons.CurrentIcon(scenes), Is.EqualTo(StudioIconKind.Scenes));
            Assert.That(StudioButtons.CurrentIcon(create), Is.EqualTo(StudioIconKind.Create));
            Assert.That(gear.Q<StudioIcon>()?.Kind, Is.EqualTo(StudioIconKind.Settings));
            Assert.That(scenes.ClassListContains("is-current"), Is.False);
            Assert.That(create.ClassListContains("is-current"), Is.False);
        }

        [UnityTest] public IEnumerator CurrentItemFollowsTheOpenPage()
        {
            yield return new EnterPlayMode();
            yield return CurrentItemFollowsTheOpenPageInPlayMode();
        }

        IEnumerator CurrentItemFollowsTheOpenPageInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            var scenes = ui.Q<Button>("topbar-scenes");
            var create = ui.Q<Button>("topbar-create");
            Assert.That(scenes.ClassListContains("is-current"), Is.False);
            Assert.That(create.ClassListContains("is-current"), Is.False);

            Press(create);
            yield return WaitUntil(() => ui.Q<CreateWindow>()?.IsOpen == true && !ui.Q<CreateWindow>().Moving, 3f);
            Assert.That(create.ClassListContains("is-current"), Is.True);
            Assert.That(scenes.ClassListContains("is-current"), Is.False);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return WaitUntil(() => !host.Shell.WindowOpen, 3f);
            Assert.That(create.ClassListContains("is-current"), Is.False);
            Assert.That(scenes.ClassListContains("is-current"), Is.False);

            Press(scenes);
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            Assert.That(scenes.ClassListContains("is-current"), Is.True);
            Assert.That(create.ClassListContains("is-current"), Is.False);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(scenes.ClassListContains("is-current"), Is.False);
            Assert.That(create.ClassListContains("is-current"), Is.False);
        }

        [UnityTest] public IEnumerator AllScenesTileEndsTheStripAndOpensTheLibrary()
        {
            yield return new EnterPlayMode();
            yield return AllScenesTileEndsTheStripAndOpensTheLibraryInPlayMode();
        }

        IEnumerator AllScenesTileEndsTheStripAndOpensTheLibraryInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => FogGone() && ui.Query(className: "scene-item").ToList().Any(UiTestHelpers.IsShown), 60f);
            yield return null;

            Assert.That(ui.Q("strip-all"), Is.Null);
            Assert.That(ui.Q<Label>(className: "home-strip-title").text, Is.EqualTo("Recent scenes"));

            var row = ui.Q(className: "home-strip-row");
            var tile = row.Q<Button>("scenes-all-tile");
            Assert.That(tile, Is.Not.Null);
            Assert.That(UiTestHelpers.IsShown(tile), Is.True);
            Assert.That(tile.focusable, Is.True);
            Assert.That(row[row.childCount - 1], Is.SameAs(tile));
            Assert.That(tile.Q<StudioIcon>()?.Kind, Is.EqualTo(StudioIconKind.Scenes));
            Assert.That(tile.Q<Label>(className: "scenes-all-title").text, Is.EqualTo("All scenes"));
            string expectedCount = host.Scenes.Count == 1 ? "1 scene" : host.Scenes.Count + " scenes";
            Assert.That(tile.Q<Label>(className: "scenes-all-count").text, Is.EqualTo(expectedCount));

            Press(tile);
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            Assert.That(UiTestHelpers.IsShown(tile), Is.False);
            Assert.That(ui.Q<Button>("topbar-scenes").ClassListContains("is-current"), Is.True);

            var firstItem = sheet.Query<FilmstripItem>().ToList().First(UiTestHelpers.IsShown);
            firstItem.Focus();
            using (var evt = KeyDownEvent.GetPooled('/', KeyCode.Slash, EventModifiers.None)) firstItem.SendEvent(evt);
            yield return null;
            Assert.That(ShortcutGuard.Allows(ui.focusController?.focusedElement), Is.False);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(sheet.ClassListContains("scenes-sheet--open"), Is.False);
        }

        // The panel sends a key event to the focused element (or above the root when nothing has focus), so give a button the focus first.
        void SendFromFocus(KeyDownEvent evt)
        {
            var anchor = ui.Q<Button>("topbar-settings");
            anchor.Focus();
            anchor.SendEvent(evt);
        }

        [UnityTest] public IEnumerator CtrlNOpensCreate()
        {
            yield return new EnterPlayMode();
            yield return CtrlNOpensCreateInPlayMode();
        }

        IEnumerator CtrlNOpensCreateInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            using (var evt = KeyDownEvent.GetPooled('n', KeyCode.N, EventModifiers.Control)) SendFromFocus(evt);
            yield return WaitUntil(() => ui.Q<CreateWindow>()?.IsOpen == true && !ui.Q<CreateWindow>().Moving, 3f, () => "line 173");
            Assert.That(ui.Q<Button>("topbar-create").ClassListContains("is-current"), Is.True);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return WaitUntil(() => !host.Shell.WindowOpen, 3f, () => "line 177");

            Press(ui.Q<Button>("topbar-settings"));
            yield return WaitUntil(() => ui.Q<SettingsWindow>()?.IsOpen == true && !ui.Q<SettingsWindow>().Moving, 3f, () => "line 180");
            using (var evt = KeyDownEvent.GetPooled('n', KeyCode.N, EventModifiers.Control)) SendFromFocus(evt);
            yield return null;
            Assert.That(ui.Q<CreateWindow>()?.IsOpen == true, Is.False);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return WaitUntil(() => !host.Shell.WindowOpen, 3f, () => "line 186");

            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f, () => "line 190");
            var search = sheet.Q<TextField>("library-search");
            yield return WaitUntil(() => UiTestHelpers.IsShown(search), 2f, () => "line 192");
            search.Focus();
            yield return WaitUntil(() => !ShortcutGuard.Allows(ui.focusController?.focusedElement), 2f, () => "line 194");
            var target = (VisualElement)search;
            using (var evt = KeyDownEvent.GetPooled('n', KeyCode.N, EventModifiers.Control)) target.SendEvent(evt);
            yield return null;
            Assert.That(ui.Q<CreateWindow>()?.IsOpen == true, Is.False);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
        }

        [UnityTest] public IEnumerator HomeHeadlineAndButtons()
        {
            yield return new EnterPlayMode();
            yield return HomeHeadlineAndButtonsInPlayMode();
        }

        IEnumerator HomeHeadlineAndButtonsInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room") && FogGone(), 60f);

            var lines = ui.Query<Label>(className: "headline-line").ToList();
            Assert.That(lines.Select(l => l.text).ToArray(), Is.EqualTo(new[] { "Rehearse the shift", "before the shift" }));
            Assert.That(StudioTheme.HeadlineSize(800f), Is.EqualTo(56f));
            Assert.That(StudioTheme.HeadlineSize(1920f), Is.EqualTo(56f));
            Assert.That(lines[0].resolvedStyle.fontSize, Is.EqualTo(56f).Within(.5f));
            Assert.That(ui.Q(className: "home-hero").resolvedStyle.left, Is.EqualTo(64f).Within(.5f));
            Assert.That(ui.Q<Label>(className: "home-motto").text, Is.EqualTo("Build a walkable training room from photos of the real one"));

            var createButton = ui.Q<Button>("home-new");
            Assert.That(createButton, Is.Not.Null);
            Assert.That(createButton.text, Is.EqualTo("Create scene"));
            Assert.That(createButton.ClassListContains("btn") && createButton.ClassListContains("btn--primary") && createButton.ClassListContains("btn--home"), Is.True);
            Assert.That(StudioButtons.CurrentIcon(createButton), Is.EqualTo(StudioIconKind.Create));

            var openButton = ui.Q<Button>("home-open");
            Assert.That(openButton, Is.Not.Null);
            Assert.That(openButton.text, Is.EqualTo("Open scene"));
            Assert.That(openButton.ClassListContains("btn") && openButton.ClassListContains("btn--tertiary") && openButton.ClassListContains("btn--home"), Is.True);
            Assert.That(StudioButtons.CurrentIcon(openButton), Is.Null);

            Press(openButton);
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            Assert.That(ui.Q<Button>("topbar-scenes").ClassListContains("is-current"), Is.True);
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
        }

        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            button.Focus();
            Assert.That(button.focusController?.focusedElement, Is.SameAs(button), "The button did not take the keyboard.");
            using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
        }

        IEnumerator LoadStudio(Action<string> prepare = null)
        {
            savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            savedEngine = Environment.GetEnvironmentVariable(SceneEngine.Variable);
            Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", "ready");
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioNavTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dataFolder, "Projects"));
            Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
            Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, Path.Combine(dataFolder, "Projects"));
            prepare?.Invoke(Path.Combine(dataFolder, "Projects"));
            var opening = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!opening.isDone) yield return null;
            player = SceneManager.GetSceneByPath(ScenePath).GetRootGameObjects().First(o => o.GetComponent<DesktopBootstrap>() != null);
            host = player.GetComponent<DesktopBootstrap>();
            ui = player.GetComponent<UIDocument>().rootVisualElement;
            testWindow = ScriptableObject.CreateInstance<InputGateTestWindow>();
            testWindow.ShowUtility(); testWindow.position = new Rect(50, 50, 1200, 700); testWindow.rootVisualElement.Add(ui);
            yield return null;
        }

        bool FogGone() => ui.Q(className: "home-fog") == null;

        static IEnumerator WaitUntil(Func<bool> done, float seconds, Func<string> state = null)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s." + (state != null ? " " + state() : ""));
        }
    }
}
#endif
