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
    // The Studio frame in the real desktop scene, on empty data folders so the user's own scenes are never touched.
    public sealed class StudioShellTests
    {
        const string ScenePath = "Assets/_Project/Desktop/Scenes/WorkplaceDesktop.unity";
        GameObject player;
        InputGateTestWindow testWindow;
        IStudioHost host;
        VisualElement ui;
        string dataFolder, savedData, savedProjects;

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
                try { if (Directory.Exists(dataFolder)) Directory.Delete(dataFolder, true); }
                catch (IOException) { }
            }
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        [UnityTest] public IEnumerator HomeShowsTheNursingRoomBehindTheHeadline()
        {
            yield return new EnterPlayMode();
            yield return LoadStudio();
            yield return WaitUntil(() => host.Backdrop?.EnvironmentId == "nursing-skills-room" && FogGone(), 120f);
            Assert.That(ui.Query<Label>(className: "headline-line").ToList().Select(l => l.text), Is.EqualTo(new[] { "Out of the frame,", "into the scene." }));
            Assert.That(ui.Q<Label>(className: "home-motto").text, Is.EqualTo("Photograph any workplace. Walk into it. Train in it."));
            Assert.That(ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), Is.True);
            var texts = ui.Query<TextElement>().ToList().Select(t => t.text).ToList();
            foreach (var gone in new[] { "Environments", "Offline", "Exit", "six students", "Çankaya" })
                Assert.That(texts.Any(t => t != null && t.Contains(gone)), Is.False, gone);

            // The tour glides to the first point and its card shows beside it, clear of the top bar, headline and strip.
            yield return WaitUntil(() => ui.Q(className: "point-card")?.resolvedStyle.opacity > .9f, 20f);
            var card = ui.Q(className: "point-card");
            Assert.That(card.Query<Label>().ToList().Any(l => l.text.StartsWith("POINT 1 OF ")), Is.True);
            Assert.That(card.Query<Label>().ToList().Any(l => l.text == host.BackdropProject.editor.hotspots[0].title), Is.True);
            foreach (var zone in new[] { "studio-topbar", "home-hero", "home-strip" })
                Assert.That(card.worldBound.Overlaps(ui.Q(className: zone).worldBound), Is.False, zone);
        }

        [UnityTest] public IEnumerator LibraryOpensSearchesDeletesAndUndoes()
        {
            yield return new EnterPlayMode();
            yield return LibraryOpensSearchesDeletesAndUndoesInPlayMode();
        }

        // Apart from the test itself: entering play mode reloads the domain, which would drop the variables the
        // lambda below captures.
        IEnumerator LibraryOpensSearchesDeletesAndUndoesInPlayMode()
        {
            string folder = null;
            yield return LoadStudio(projects =>
            {
                // A saved copy of the nursing room, so the library has a scene of the user's own to delete.
                var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
                var copy = TrainingJson.Clone(catalogue.environments.First(e => e.environmentId == "nursing-skills-room"));
                copy.title = "Practice copy";
                folder = Path.Combine(projects, "practice-copy");
                ProjectStore.Save(folder, copy, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            });
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "practice-copy"), 30f);

            // Scenes in the top bar opens the strip into the library, where every scene shows.
            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            Assert.That(sheet, Is.Not.Null, "The strip is the scenes sheet.");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open") && Shown(sheet, "scene-item").Count >= 4, 5f,
                () => "Open: " + sheet.ClassListContains("scenes-sheet--open") + ", scenes shown: " + Shown(sheet, "scene-item").Count
                    + " of " + sheet.Query(className: "scene-item").ToList().Count + ".");

            // The scenes start at the library's left edge, none cut off by its scroll view.
            var scroll = sheet.Q<ScrollView>(className: "library-scroll");
            var firstMore = Shown(sheet, "scene-item")[0].Q<Button>(className: "item-more");
            yield return WaitUntil(() => firstMore.canGrabFocus, 5f, () => "The ⋯ button does not show.");
            yield return null;
            Assert.That(Shown(sheet, "scene-item")[0].worldBound.x, Is.EqualTo(scroll.contentViewport.worldBound.x).Within(.5f), Placement(scroll));

            // The search keeps the scenes whose name holds the text.
            sheet.Q<TextField>(className: "library-search").value = "Practice";
            yield return WaitUntil(() => Shown(sheet, "scene-item").Count == 1, 5f,
                () => "Shown: " + string.Join(", ", Shown(sheet, "scene-item").Select(i => i.name)) + ".");
            var items = Shown(sheet, "scene-item");
            Assert.That(items.Select(i => i.name), Is.EqualTo(new[] { "practice-copy" }));

            // Delete in the ⋯ menu moves the folder to the trash; Undo in the toast brings it back. A scene's display is
            // set from code and shows at once; its ⋯ shows by the open library's style, on the panel's next update.
            var more = items[0].Q<Button>(className: "item-more");
            yield return WaitUntil(() => more.canGrabFocus, 5f, () => "The ⋯ button does not show.");
            Press(more);
            yield return WaitUntil(() => ui.Q(className: "item-menu") != null, 5f, () => "No ⋯ menu.");
            Press(ui.Q(className: "item-menu").Query<Button>().ToList().First(b => b.text == "Delete"));
            yield return WaitUntil(() => !Directory.Exists(folder), 5f, () => "The folder is still there.");
            var trash = Path.Combine(Path.GetDirectoryName(folder), SceneTrash.FolderName);
            Assert.That(Directory.GetDirectories(trash).Length, Is.EqualTo(1));
            Assert.That(ui.Q(className: "item-menu"), Is.Null);
            Press(ui.Q(className: "studio-toast").Query<Button>().ToList().First(b => b.text == "Undo"));
            yield return WaitUntil(() => Directory.Exists(folder), 5f, () => "The folder did not come back.");
            Assert.That(Directory.GetDirectories(trash), Is.Empty);

            // Esc closes the library back into the strip.
            host.Shell.HandleEscape();
            yield return null;
            Assert.That(sheet.ClassListContains("scenes-sheet--open"), Is.False);
        }

        [UnityTest] public IEnumerator CreateOpensAsAnIrisAndClosesWithEscape()
        {
            yield return new EnterPlayMode();
            yield return CreateOpensAsAnIrisAndClosesWithEscapeInPlayMode();
        }

        IEnumerator CreateOpensAsAnIrisAndClosesWithEscapeInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            // Create in the top bar opens the window as a circle from the link; it covers the whole window, top bar too.
            Press(ui.Q<Button>("topbar-create"));
            var window = ui.Q(className: "create-window");
            Assert.That(window, Is.Not.Null, "No Create window.");
            yield return WaitUntil(() => window.ClassListContains("iris--open"), 2f);
            var texts = window.Query<Label>().ToList().Select(l => l.text).ToList();
            foreach (var text in new[] { "From a photo", "Import a GLB model", "Open a project folder" })
                Assert.That(texts.Any(t => string.Equals(t, text, StringComparison.OrdinalIgnoreCase)), Is.True, text);
            var start = window.Query<Button>().ToList().FirstOrDefault(b => b.text == "Start");
            Assert.That(start, Is.Not.Null, "No Start button.");
            Assert.That(start.enabledSelf, Is.False, "Start is on without a photo.");
            yield return WaitUntil(() => window.worldBound.Contains(new Vector2(ui.worldBound.xMax - 2, ui.worldBound.yMax - 2))
                && window.worldBound.Contains(ui.worldBound.position + Vector2.one * 2), 3f, () => "Window " + window.worldBound + ", panel " + ui.worldBound + ".");
            Assert.That(window.panel.Pick(ui.Q<Button>("topbar-scenes").worldBound.center)?.FindCommonAncestor(window), Is.SameAs(window), "The top bar is not covered.");

            // Esc closes it back to the link.
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(window.ClassListContains("iris--open"), Is.False);
        }

        [UnityTest] public IEnumerator SettingsSaveMotionAndPikoLanguage()
        {
            yield return new EnterPlayMode();
            yield return SettingsSaveMotionAndPikoLanguageInPlayMode();
        }

        IEnumerator SettingsSaveMotionAndPikoLanguageInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            // The gear opens Settings.
            Press(ui.Q<Button>("topbar-settings"));
            var window = ui.Q(className: "settings-window");
            Assert.That(window, Is.Not.Null, "No Settings window.");
            yield return WaitUntil(() => window.ClassListContains("iris--open"), 2f);
            yield return WaitUntil(() => window.Query<Button>().ToList().Any(b => b.canGrabFocus), 2f);

            // Reduce motion on and Turkish for Piko take effect at once and are saved; Esc closes the window.
            Press(window.Query<Button>(className: "settings-toggle").ToList().First(b => b.Q<Label>().text == "Reduce motion"));
            Press(window.Query<Button>().ToList().First(b => b.text == "Türkçe"));
            Assert.That(window.Q<TextField>(className: "settings-key").isPasswordField, Is.True);
            var texts = window.Query<TextElement>().ToList().Select(t => t.text).Where(t => t != null).ToList();
            Assert.That(texts.Any(t => t.Contains("Cloud")), Is.False);
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(window.ClassListContains("iris--open"), Is.False);

            var saved = StudioSettings.Load(StudioPaths.SettingsFile);
            Assert.That(saved.reduceMotion, Is.True);
            Assert.That(saved.pikoLanguage, Is.EqualTo("tr"));
            var turkish = PikoText.Get(PikoLanguage.Turkish, "toggleChat");
            Assert.That(ui.Query<Button>().ToList().Any(b => b.tooltip == turkish), Is.True, "Piko's chat button is not in Turkish.");
        }

        [UnityTest] public IEnumerator ReviseNeedsARequestOrAPhoto()
        {
            yield return new EnterPlayMode();
            yield return ReviseNeedsARequestOrAPhotoInPlayMode();
        }

        IEnumerator ReviseNeedsARequestOrAPhotoInPlayMode()
        {
            yield return LoadStudio(projects =>
            {
                // An Atelier scene of the user's own with its source photo, so Revise shows and is on.
                var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
                var copy = TrainingJson.Clone(catalogue.environments.First(e => e.environmentId == "nursing-skills-room"));
                copy.title = "Ward";
                copy.attribution = new Attribution { author = "Claude + Blender 5.2 (test)" };
                var folder = Path.Combine(projects, "ward");
                ProjectStore.Save(folder, copy, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
                var photo = new Texture2D(64, 64);
                Directory.CreateDirectory(Path.Combine(folder, SceneSource.Folder));
                File.WriteAllBytes(Path.Combine(folder, SceneSource.Folder, "photo.jpg"), photo.EncodeToJPG());
                Object.DestroyImmediate(photo);
            });
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "ward"), 30f);

            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            var item = sheet.Query(className: "scene-item").ToList().First(e => e.name == "ward");
            var revise = item.Query<Button>(className: "item-action").ToList().FirstOrDefault(b => b.text == "Revise");
            Assert.That(revise, Is.Not.Null, "No Revise on the scene.");
            yield return WaitUntil(() => revise.canGrabFocus, 5f, () => "Revise does not show.");
            Press(revise);

            var window = ui.Q(className: "revise-window");
            Assert.That(window, Is.Not.Null, "No Revise window.");
            yield return WaitUntil(() => window.ClassListContains("iris--open"), 2f);
            Assert.That(window.Q<Label>(className: "iris-title").text, Is.EqualTo("Revise · Ward"));
            var start = window.Q<Button>("revise-start");
            Assert.That(start.enabledSelf, Is.False, "Start is on with neither a request nor a photo.");
            window.Q<TextField>(className: "revise-request").value = "Add a lamp";
            yield return WaitUntil(() => start.enabledSelf, 1f, () => "Start stays off with a request: " + window.Q<Label>(className: "revise-reason").text);
            Assert.That(window.Q<Label>(className: "revise-result").text, Is.EqualTo("Creates Ward · v2. The current version stays."));
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(window.ClassListContains("iris--open"), Is.False);
        }

        static string Placement(ScrollView scroll) => "viewport " + scroll.contentViewport.worldBound + ", container " + scroll.contentContainer.worldBound
            + " at " + scroll.contentContainer.transform.position + ", offset " + scroll.scrollOffset + ", horizontal " + scroll.horizontalScroller.value
            + " of " + scroll.horizontalScroller.highValue + ", vertical shown " + scroll.verticalScroller.resolvedStyle.display + ", row "
            + scroll.contentContainer[0].worldBound + ", first scene " + scroll.contentContainer[0][0].worldBound + ".";

        static System.Collections.Generic.List<VisualElement> Shown(VisualElement scope, string className) =>
            scope.Query(className: className).ToList().Where(e => e.resolvedStyle.display != DisplayStyle.None).ToList();


        // Navigation events go to the focused element: a button that cannot take the keyboard yet (not shown) would
        // hand the event to whatever has it.
        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            button.Focus();
            Assert.That(button.focusController?.focusedElement, Is.SameAs(button), "The button did not take the keyboard.");
            using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
        }

        // Empty data folders (set after entering play mode, which reloads the domain), then the desktop scene with its
        // interface hosted in an editor window so UI Toolkit dispatches events in batch runs. `prepare` may put scenes in
        // the projects folder before the app reads it.
        IEnumerator LoadStudio(Action<string> prepare = null)
        {
            savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            // The engine counts as found and ready, and no status process starts.
            Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", "ready");
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioShellTest-" + Guid.NewGuid().ToString("N"));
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

        // `state` describes what was being waited for when the time runs out.
        static IEnumerator WaitUntil(Func<bool> done, float seconds, Func<string> state = null)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s." + (state != null ? " " + state() : ""));
        }
    }
}
#endif
