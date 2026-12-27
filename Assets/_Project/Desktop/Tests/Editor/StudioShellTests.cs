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
    public sealed partial class StudioShellTests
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

        [UnityTest] public IEnumerator HomeShowsTheNursingRoomBehindTheHeadline()
        {
            yield return new EnterPlayMode();
            yield return LoadStudio();
            yield return WaitUntil(() => host.Backdrop?.EnvironmentId == "nursing-skills-room" && FogGone(), 120f);
            Assert.That(ui.Q<Label>(className: "home-motto").text, Is.EqualTo("Practice in a walkable copy of the real room."));
            var homeNew = ui.Q<Button>("home-new");
            Assert.That(homeNew, Is.Not.Null);
            Assert.That(homeNew.text, Is.EqualTo("Create scene"));
            Assert.That(homeNew.ClassListContains("btn") && homeNew.ClassListContains("btn--primary") && homeNew.ClassListContains("btn--home"), Is.True);
            Assert.That(homeNew.childCount, Is.EqualTo(0));
            Assert.That(StudioButtons.CurrentIcon(homeNew), Is.EqualTo(StudioIconKind.Create));
            Assert.That(ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), Is.True);
            var texts = ui.Query<TextElement>().ToList().Select(t => t.text).ToList();
            foreach (var gone in new[] { "Environments", "Offline", "Exit", "six students", "Çankaya" })
                Assert.That(texts.Any(t => t != null && t.Contains(gone)), Is.False, gone);

            // The tour glides to the first point and its card shows beside it, clear of the top bar, headline and strip.
            // The home screen's card (a scene keeps its own card under the stage).
            yield return WaitUntil(() => ui.Q(className: "home-screen")?.Q(className: "point-card")?.resolvedStyle.opacity > .9f, 20f);
            var card = ui.Q(className: "home-screen").Q(className: "point-card");
            Assert.That(card.Query<Label>().ToList().Any(l => l.text.StartsWith("POINT 1 OF ")), Is.True);
            Assert.That(card.Query<Label>().ToList().Any(l => l.text == host.BackdropProject.editor.hotspots[0].title), Is.True);
            foreach (var zone in new[] { "studio-topbar", "home-hero", "home-strip" })
                Assert.That(card.worldBound.Overlaps(ui.Q(className: zone).worldBound), Is.False, zone);
        }

        // While Watch build plays, the scene is still being made: no point marker sits on top of it. Once the build
        // ends (here by Skip), the points come back as usual. The scene is a copy of the nursing room whose overview
        // stands a metre from one of its points, as a cockpit's overview does: in preview a point shows within 2 m.
        [UnityTest] public IEnumerator WatchBuildShowsNoPointsUntilTheSceneIsBuilt()
        {
            yield return new EnterPlayMode();
            yield return WatchBuildShowsNoPointsUntilTheSceneIsBuiltInPlayMode();
        }

        // Apart from the test itself: entering play mode reloads the domain, which would drop the locals the lambdas
        // below capture.
        IEnumerator WatchBuildShowsNoPointsUntilTheSceneIsBuiltInPlayMode()
        {
            yield return LoadStudio(projects =>
            {
                var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
                var copy = TrainingJson.Clone(catalogue.environments.First(e => e.environmentId == "nursing-skills-room"));
                copy.title = "Close-up copy";
                // The first point moves to where the overview looks, and the overview steps up to a metre from it.
                var spot = copy.editor.hotspots[0];
                spot.targetNode = null; spot.targetPosition = null;
                float[] target = copy.overview.target, eye = copy.overview.position;
                var away = new Vector3(eye[0] - target[0], eye[1] - target[1], eye[2] - target[2]).normalized;
                spot.position = (float[])target.Clone();
                copy.overview = new WorkplaceStudio.Core.Pose { position = new[] { target[0] + away.x, target[1] + away.y, target[2] + away.z },
                    target = (float[])target.Clone(), fovDegrees = copy.overview.fovDegrees };
                ProjectStore.Save(Path.Combine(projects, "close-up-copy"), copy, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            });
            yield return WaitUntil(() => ui.Query<FilmstripItem>().ToList().Any(i => i.name == "close-up-copy") && FogGone(), 120f);
            var entry = ui.Query<FilmstripItem>().ToList().First(i => i.name == "close-up-copy").Entry;
            var entering = host.EnterScene(entry, EnterMode.WatchBuild);
            yield return WaitUntil(() => ui.Q(className: "forge-overlay") != null, 60f,
                () => "The build did not start" + (entering.IsFaulted ? ": " + entering.Exception : "."));
            // The Editor's numbered pins and Preview's dots and clusters.
            string Shown() => string.Join(", ", ui.Query<Button>(className: "pin").ToList()
                .Where(p => p.style.display.value == DisplayStyle.Flex).Select(p => p.text)
                .Concat(ui.Query<Button>().ToList().Where(b => (b.ClassListContains("scene-dot") || b.ClassListContains("scene-cluster")) &&
                    UiTestHelpers.IsShown(b)).Select(b => b.name)));
            for (int frame = 0; frame < 60 && ui.Q(className: "forge-overlay") != null; frame++)
            {
                Assert.That(Shown(), Is.Empty, "Points shown while the scene builds.");
                // Nor the control bar, the scene's name or the controls.
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), Is.False, "The control bar shows while the scene builds.");
                Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-screen-title")), Is.False, "The scene's name shows while the scene builds.");
                Assert.That(ui.Q(className: "scene-help").ClassListContains("fading-label--shown"), Is.False, "The controls show while the scene builds.");
                yield return null;
            }
            Assert.That(ui.Q(className: "forge-overlay"), Is.Not.Null, "The build ended before the points could be checked.");
            Press(ui.Q<Button>(className: "forge-skip"));
            yield return WaitUntil(() => ui.Q(className: "forge-overlay") == null, 20f, () => "The build did not end.");
            yield return WaitUntil(() => Shown() != "", 10f, () => "No point came back after the build.");
            yield return Until(() => UiTestHelpers.IsShown(ui.Q(className: "scene-hap")), 10f, () => "The control bar did not come back after the build.");
            Assert.That(UiTestHelpers.IsShown(ui.Q(className: "scene-screen-title")), Is.True, "The scene's name did not show after the build.");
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
            var stripTitle = ui.Q<Label>(className: "home-strip-title");
            Assert.That(stripTitle.text, Is.EqualTo("Recent scenes"));
            Assert.That(ui.ClassListContains("studio--library"), Is.False);
            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            Assert.That(sheet, Is.Not.Null, "The strip is the scenes sheet.");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open") && Shown(sheet, "scene-item").Count >= 4, 5f,
                () => "Open: " + sheet.ClassListContains("scenes-sheet--open") + ", scenes shown: " + Shown(sheet, "scene-item").Count
                    + " of " + sheet.Query(className: "scene-item").ToList().Count + ".");
            Assert.That(stripTitle.text, Is.EqualTo("All scenes"));
            Assert.That(ui.ClassListContains("studio--library"), Is.True);
            var closeLibrary = sheet.Q<Button>("library-close");
            Assert.That(closeLibrary.tooltip, Is.EqualTo("Close"));
            Assert.That(closeLibrary.Q<StudioIcon>()?.Kind, Is.EqualTo(StudioIconKind.Close));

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
            var menuButtons = ui.Q(className: "item-menu").Query<Button>().ToList();
            Assert.That(menuButtons.Select(b => b.text), Does.Contain("Watch build"), "Watch build must not be hover-only.");
            Press(menuButtons.First(b => b.text == "Delete"));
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
            Assert.That(stripTitle.text, Is.EqualTo("Recent scenes"));
            Assert.That(ui.ClassListContains("studio--library"), Is.False);
            yield return null;
            Assert.That(sheet.Q<Button>("library-close").resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "The closed strip shows no close button.");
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
            foreach (var text in new[] { "Create a scene", "Drop a photo of one room" })
                Assert.That(texts.Any(t => string.Equals(t, text, StringComparison.OrdinalIgnoreCase)), Is.True, text);
            Assert.That(window.Query<Button>().ToList().Any(b => b.text == "Import a GLB model"), Is.True, "Import a GLB model");
            Assert.That(window.Query<Button>().ToList().Any(b => b.text == "Choose photo…"), Is.True, "Choose photo…");
            Assert.That(window.Query<TextElement>().ToList().Any(t => t.text == "Open a project folder"), Is.False, "Open a project folder stayed in Create.");
            var start = window.Query<Button>().ToList().FirstOrDefault(b => b.text == "Create scene");
            Assert.That(start, Is.Not.Null, "No Create scene button.");
            Assert.That(start.enabledSelf, Is.False, "Create scene is on without a photo.");
            Assert.That(start.childCount, Is.EqualTo(0));
            Assert.That(StudioButtons.CurrentIcon(start), Is.EqualTo(StudioIconKind.Lock));
            yield return WaitUntil(() => window.worldBound.Contains(new Vector2(ui.worldBound.xMax - 2, ui.worldBound.yMax - 2))
                && window.worldBound.Contains(ui.worldBound.position + Vector2.one * 2), 3f, () => "Window " + window.worldBound + ", panel " + ui.worldBound + ".");
            Assert.That(window.panel.Pick(ui.Q<Button>("topbar-scenes").worldBound.center)?.FindCommonAncestor(window), Is.SameAs(window), "The top bar is not covered.");

            // Esc closes it back to the link.
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(window.ClassListContains("iris--open"), Is.False);

            // Open a project folder now lives in the Scenes library header.
            yield return WaitUntil(() => !host.Shell.WindowOpen, 3f);
            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            var openFolder = sheet.Q<Button>("library-open-folder");
            Assert.That(openFolder, Is.Not.Null);
            Assert.That(openFolder.text, Is.EqualTo("Open a project folder"));
            yield return WaitUntil(() => UiTestHelpers.IsShown(openFolder), 2f);
            Assert.That(UiTestHelpers.IsShown(openFolder), Is.True);
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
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

            // Piko and training language is the first section, with its lead; the old "Piko language" label is gone.
            Assert.That(window.Q<Label>(className: "iris-kicker").text, Is.EqualTo("Piko and training language"));
            Assert.That(window.Query<Label>(className: "pane-lead").ToList().Any(l => l.text == "Piko and trainings use this language."), Is.True,
                "No language note.");
            Assert.That(window.Query<Label>().ToList().Any(l => l.text == "Piko language"), Is.False, "The old Piko language label is still there.");

            // Reduce motion on and Turkish for Piko take effect at once and are saved; Esc closes the window.
            Press(window.Query<Button>().ToList().First(b => b.text == "Türkçe"));
            Press(window.Query<Button>(className: "settings-menu-item").ToList().First(b => b.Q<Label>().text == "Motion"));
            yield return null;
            Press(window.Query<Button>(className: "settings-toggle").ToList().First(b => b.Q<Label>().text == "Reduce motion"));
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

        [UnityTest] public IEnumerator SettingsSaveKeyLocksWhenEmptyAndThemeButtonFlipsTheme()
        {
            yield return new EnterPlayMode();
            yield return SettingsSaveKeyLocksWhenEmptyAndThemeButtonFlipsThemeInPlayMode();
        }

        IEnumerator SettingsSaveKeyLocksWhenEmptyAndThemeButtonFlipsThemeInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            Press(ui.Q<Button>("topbar-settings"));
            var window = ui.Q(className: "settings-window");
            Assert.That(window, Is.Not.Null, "No Settings window.");
            yield return WaitUntil(() => window.ClassListContains("iris--open"), 2f);
            var themeButton = window.Q<Button>("settings-theme");
            Assert.That(themeButton, Is.Not.Null);
            yield return WaitUntil(() => themeButton.canGrabFocus, 2f);

            Press(window.Query<Button>(className: "settings-menu-item").ToList().First(b => b.Q<Label>().text == "Piko"));
            yield return null;

            var keyField = window.Q<TextField>(className: "settings-key");
            var saveKey = window.Query<Button>().ToList().First(b => b.text == "Save key");
            Assert.That(saveKey.enabledSelf, Is.False);
            Assert.That(saveKey.childCount, Is.EqualTo(0));
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.EqualTo(StudioIconKind.Lock));
            keyField.value = "test-key";
            yield return null;
            Assert.That(saveKey.enabledSelf, Is.True);
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.Null);
            keyField.value = "";
            yield return null;
            Assert.That(saveKey.enabledSelf, Is.False);
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.EqualTo(StudioIconKind.Lock));

            bool beforeDark = StudioTheme.Dark;
            try
            {
                var beforeKind = themeButton.Q<StudioIcon>().Kind;
                Assert.That(beforeKind, Is.EqualTo(beforeDark ? StudioIconKind.Sun : StudioIconKind.Moon));
                Press(themeButton);
                yield return null;
                Assert.That(StudioTheme.Dark, Is.EqualTo(!beforeDark));
                Assert.That(host.Settings.theme, Is.EqualTo(StudioTheme.Dark ? "dark" : "light"));
                Assert.That(themeButton.Q<StudioIcon>().Kind, Is.EqualTo(StudioTheme.Dark ? StudioIconKind.Sun : StudioIconKind.Moon));
                Assert.That(themeButton.Q<StudioIcon>().Kind, Is.Not.EqualTo(beforeKind));

                Press(themeButton);
                yield return null;
                Assert.That(StudioTheme.Dark, Is.EqualTo(beforeDark));
                Assert.That(host.Settings.theme, Is.EqualTo(beforeDark ? "dark" : "light"));
                Assert.That(themeButton.Q<StudioIcon>().Kind, Is.EqualTo(beforeKind));
            }
            finally
            {
                if (!StudioTheme.Dark) StudioTheme.Apply(ui, true);
            }
        }

        [UnityTest] public IEnumerator IrisWindowsHaveATitleRowWithEscAndClose()
        {
            yield return new EnterPlayMode();
            yield return IrisWindowsHaveATitleRowWithEscAndCloseInPlayMode();
        }

        IEnumerator IrisWindowsHaveATitleRowWithEscAndCloseInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);

            Press(ui.Q<Button>("topbar-create"));
            var create = ui.Q(className: "create-window");
            Assert.That(create, Is.Not.Null, "No Create window.");
            yield return WaitUntil(() => create.ClassListContains("iris--open"), 2f);
            AssertSplitAndTitleRow(create, "create-window-close");
            Assert.That(create.Q<Label>(className: "iris-title").text, Is.EqualTo("Create a scene"));
            Assert.That(create.Query<Label>(className: "iris-kicker").ToList(), Is.Empty);
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return WaitUntil(() => !host.Shell.WindowOpen, 2f);

            Press(ui.Q<Button>("topbar-settings"));
            var settings = ui.Q(className: "settings-window");
            Assert.That(settings, Is.Not.Null, "No Settings window.");
            yield return WaitUntil(() => settings.ClassListContains("iris--open"), 2f);
            AssertSplitAndTitleRow(settings, "settings-window-close");
            Assert.That(settings.Q<Label>(className: "iris-picture-sub").text, Is.EqualTo("Current scene"));
            foreach (var kicker in settings.Query<Label>(className: "iris-kicker").ToList())
                Assert.That(kicker.text.Any(char.IsLower), Is.True, kicker.text);
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(settings.ClassListContains("iris--open"), Is.False);
        }

        static void AssertSplitAndTitleRow(VisualElement window, string closeName)
        {
            Assert.That(window.Q(className: "iris-picture"), Is.Not.Null);
            var titleRow = window.Q(className: "iris-title-row");
            Assert.That(titleRow, Is.Not.Null);
            var actions = titleRow.Q(className: "iris-title-actions");
            Assert.That(actions, Is.Not.Null);
            var keycap = actions.Q<Label>(className: "iris-keycap");
            Assert.That(keycap, Is.Not.Null);
            Assert.That(keycap.text, Is.EqualTo("Esc"));
            Assert.That(actions.Q<Button>(closeName), Is.Not.Null);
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
            Assert.That(window.Q<Label>(className: "iris-title").text, Is.EqualTo("Revise"));
            Assert.That(window.Q<Label>(className: "iris-picture-caption").text, Is.EqualTo("Ward"));
            Assert.That(window.Q<Label>(className: "iris-picture-sub").text, Is.EqualTo("Current scene"));
            var start = window.Q<Button>("revise-start");
            Assert.That(start.enabledSelf, Is.False, "Start is on with neither a request nor a photo.");
            window.Q<TextField>(className: "revise-request").value = "Add a lamp";
            yield return WaitUntil(() => start.enabledSelf, 1f, () => "Start stays off with a request: " + window.Q<Label>(className: "revise-reason").text);
            Assert.That(window.Q<Label>(className: "revise-result").text, Is.EqualTo("Creates Ward · v2. The current version stays."));
            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return null;
            Assert.That(window.ClassListContains("iris--open"), Is.False);
        }

        [UnityTest] public IEnumerator HelpButtonOpensAPopoverThatEscAndOutsideClicksClose()
        {
            yield return new EnterPlayMode();
            yield return HelpButtonOpensAPopoverThatEscAndOutsideClicksCloseInPlayMode();
        }

        IEnumerator HelpButtonOpensAPopoverThatEscAndOutsideClicksCloseInPlayMode()
        {
            yield return LoadStudio();
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);
            var help = ui.Q<Button>("topbar-help");
            Assert.That(help, Is.Not.Null);
            Assert.That(help.tooltip, Is.EqualTo("Help"));
            var topbar = ui.Q(className: "studio-topbar");
            Assert.That(topbar.IndexOf(help) + 1, Is.EqualTo(topbar.IndexOf(ui.Q<Button>("topbar-settings"))));

            Press(help);
            var popover = ui.Q(className: "help-popover");
            Assert.That(popover, Is.Not.Null);
            Assert.That(popover.Q<Label>(className: "help-title").text, Is.EqualTo("Help"));
            Assert.That(popover.Q<Label>(className: "help-lead").text, Is.EqualTo("Shortcuts work in every scene."));
            Assert.That(popover.Query(className: "settings-shortcut-row").ToList().Count, Is.EqualTo(StudioShortcuts.All.Length));
            Assert.That(host.Shell.HelpOpen, Is.True);

            Assert.That(host.Shell.HandleEscape(), Is.True);
            Assert.That(host.Shell.HelpOpen, Is.False);
            Assert.That(ui.Q(className: "help-popover"), Is.Null);

            Press(help);
            Assert.That(host.Shell.HelpOpen, Is.True);
            using (var down = PointerDownEvent.GetPooled()) { down.target = ui.Q(className: "help-catcher"); ui.Q(className: "help-catcher").SendEvent(down); }
            Assert.That(host.Shell.HelpOpen, Is.False);

            Press(help);
            Press(help);
            Assert.That(host.Shell.HelpOpen, Is.False);
        }

        [UnityTest] public IEnumerator ReviseRunsTheEngineAndKeepsTheNewVersion()
        {
            yield return new EnterPlayMode();
            yield return ReviseRunsTheEngineAndKeepsTheNewVersionInPlayMode();
        }

        // A stand-in engine (web/engine.py on the real engine's Python) answers the revise command at once: it copies the
        // scene as "<title>", reports one layer, a job folder with scene.py and a dropped point. Studio's side runs as it
        // does for a real revision: the command line, the job screen, the sources kept in the new scene and the library.
        IEnumerator ReviseRunsTheEngineAndKeepsTheNewVersionInPlayMode()
        {
            var venv = EngineVenv();
            string folder = null, newPhoto = null;
            yield return LoadStudio(projects =>
            {
                folder = MakeWard(projects, venv, null);
                newPhoto = Path.Combine(Path.GetDirectoryName(projects), "close-up.jpg");
                File.Copy(Path.Combine(folder, SceneSource.Folder, "photo.jpg"), newPhoto);
            });
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "ward"), 30f);

            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            var revise = sheet.Query(className: "scene-item").ToList().First(e => e.name == "ward").Q<Button>(className: "item-action--revise");
            yield return WaitUntil(() => revise.canGrabFocus, 5f, () => "Revise does not show.");
            Press(revise);
            var window = ui.Q<ReviseWindow>();
            yield return WaitUntil(() => window != null && window.ClassListContains("iris--open"), 2f);
            window.Q<TextField>(className: "revise-request").value = "Add a lamp";
            Assert.That(window.AddPhoto(newPhoto), Is.True, "The new photo was not taken.");
            var start = window.Q<Button>("revise-start");
            yield return WaitUntil(() => start.enabledSelf && start.canGrabFocus, 2f);
            Press(start);

            yield return WaitUntil(() => host.Job != null && host.Job.Finished, 60f,
                () => "Job: " + (host.Job == null ? "none" : string.Join(" | ", host.Job.Log)));
            Assert.That(host.Job.Succeeded, Is.True, host.Job.Error);
            Assert.That(host.Job.Log, Has.Some.EqualTo("stub · request=Add a lamp photos=1 title=Ward · v2"));

            // The new version is a scene of its own beside the old one, and keeps how it was made.
            yield return WaitUntil(() => host.Scenes.Any(e => e.Title == "Ward · v2"), 10f);
            var made = host.Scenes.First(e => e.Title == "Ward · v2");
            Assert.That(host.Scenes.Any(e => e.Title == "Ward" && e.Folder == folder), Is.True, "The old version is gone.");
            var record = SceneSource.Read(made.Folder);
            Assert.That(record, Is.Not.Null, "No source/build.json in the new version.");
            Assert.That(record.mode, Is.EqualTo("atelier"));
            Assert.That(record.request, Is.EqualTo("Add a lamp"));
            Assert.That(record.version, Is.EqualTo(2));
            Assert.That(record.derivedFrom, Is.EqualTo(host.Scenes.First(e => e.Folder == folder).ProjectId));
            Assert.That(record.photos, Is.EqualTo(new[] { "source/photo.jpg", "source/photo-2.jpg" }));
            Assert.That(File.Exists(Path.Combine(made.Folder, SceneSource.Folder, "scene.py")), Is.True, "scene.py was not kept.");
            Assert.That(File.Exists(Path.Combine(made.Folder, SceneSource.Folder, "stage-1.jpg")), Is.True, "The layer was not kept.");
            Assert.That(ui.Query<Label>().ToList().Any(l => l.text == "Points removed with their objects: Old shelf."), Is.True,
                "The result does not name the dropped point.");
        }

        [UnityTest] public IEnumerator RebuildMakesANewSceneFromTheSourcePhoto()
        {
            yield return new EnterPlayMode();
            yield return RebuildMakesANewSceneFromTheSourcePhotoInPlayMode();
        }

        // Rebuild from the ⋯ menu runs the engine's run command with the photo, request and mode the scene was made with
        // (build.json), titled "… · rebuilt"; the new scene remembers where it came from.
        IEnumerator RebuildMakesANewSceneFromTheSourcePhotoInPlayMode()
        {
            var venv = EngineVenv();
            string folder = null;
            yield return LoadStudio(projects =>
            {
                folder = MakeWard(projects, venv, new SceneBuildRecord { mode = "fast", request = "Hand hygiene", photos = { "source/photo.jpg" } });
            });
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "ward"), 30f);

            Press(ui.Q<Button>("topbar-scenes"));
            var sheet = ui.Q(className: "scenes-sheet");
            yield return WaitUntil(() => sheet.ClassListContains("scenes-sheet--open"), 5f);
            var more = sheet.Query(className: "scene-item").ToList().First(e => e.name == "ward").Q<Button>(className: "item-more");
            yield return WaitUntil(() => more.canGrabFocus, 5f, () => "The ⋯ button does not show.");
            Press(more);
            yield return WaitUntil(() => ui.Q(className: "item-menu") != null, 5f, () => "No ⋯ menu.");
            Press(ui.Q(className: "item-menu").Query<Button>().ToList().First(b => b.text == "Rebuild"));

            yield return WaitUntil(() => host.Job != null && host.Job.Finished, 60f,
                () => "Job: " + (host.Job == null ? "none" : string.Join(" | ", host.Job.Log)));
            Assert.That(host.Job.Succeeded, Is.True, host.Job.Error);
            Assert.That(host.Job.Log, Has.Some.EqualTo("stub · run mode=fast request=Hand hygiene photos=1 title=Ward · rebuilt"));
            yield return WaitUntil(() => host.Scenes.Any(e => e.Title == "Ward · rebuilt"), 10f);
            var made = host.Scenes.First(e => e.Title == "Ward · rebuilt");
            var record = SceneSource.Read(made.Folder);
            Assert.That(record, Is.Not.Null, "No source/build.json in the rebuilt scene.");
            Assert.That(record.mode, Is.EqualTo("fast"));
            Assert.That(record.request, Is.EqualTo("Hand hygiene"));
            Assert.That(record.version, Is.EqualTo(1));
            Assert.That(record.derivedFrom, Is.EqualTo(host.Scenes.First(e => e.Folder == folder).ProjectId));
            Assert.That(record.photos, Is.EqualTo(new[] { "source/photo.jpg" }));
        }

        // The real engine's venv, whose launcher the stand-in engine borrows; the test is skipped without one.
        internal static string EngineVenv()
        {
            var realEngine = SceneEngine.Locate(Environment.GetEnvironmentVariable(SceneEngine.Variable), null, new[] { Directory.GetParent(Application.dataPath).FullName });
            var venv = realEngine != null ? Path.Combine(realEngine, ".venv") : null;
            if (venv == null || !File.Exists(Path.Combine(venv, "pyvenv.cfg"))) Assert.Ignore("No scene engine with a Python venv on this computer.");
            return venv;
        }

        internal static void WriteStubEngine(string engine, string venv, string script)
        {
            Directory.CreateDirectory(Path.Combine(engine, ".venv", "Scripts"));
            Directory.CreateDirectory(Path.Combine(engine, "web"));
            File.Copy(Path.Combine(venv, "Scripts", "python.exe"), Path.Combine(engine, ".venv", "Scripts", "python.exe"));
            File.Copy(Path.Combine(venv, "pyvenv.cfg"), Path.Combine(engine, ".venv", "pyvenv.cfg"));
            File.WriteAllText(Path.Combine(engine, "web", "__init__.py"), "");
            File.WriteAllText(Path.Combine(engine, "web", "engine.py"), script);
            Environment.SetEnvironmentVariable(SceneEngine.Variable, engine);
        }

        // "Ward": an Atelier copy of the nursing room with a source photo (and `record` as its build.json), and the
        // stand-in engine next to the projects folder, which WORKPLACE_SCENE_ENGINE points at.
        static string MakeWard(string projects, string venv, SceneBuildRecord record)
        {
            var catalogue = TrainingJson.Read<Catalogue>(Resources.Load<TextAsset>("DesktopCatalogue").text);
            var copy = TrainingJson.Clone(catalogue.environments.First(e => e.environmentId == "nursing-skills-room"));
            copy.title = "Ward";
            copy.attribution = new Attribution { author = "Claude + Blender 5.2 (test)" };
            var folder = Path.Combine(projects, "ward");
            ProjectStore.Save(folder, copy, LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + copy.modelFile));
            var picture = new Texture2D(64, 64);
            Directory.CreateDirectory(Path.Combine(folder, SceneSource.Folder));
            File.WriteAllBytes(Path.Combine(folder, SceneSource.Folder, "photo.jpg"), picture.EncodeToJPG());
            Object.DestroyImmediate(picture);
            if (record != null) SceneSource.Write(folder, record);

            WriteStubEngine(Path.Combine(Path.GetDirectoryName(projects), "engine"), venv, StubEngine);
            return folder;
        }

        // The stand-in for `python -m web.engine revise|run`: the events a real job sends, at once. `run` copies the
        // project its photo sits in (source/photo.jpg), as the real engine would make one from the photo.
        const string StubEngine = @"import json, os, shutil, sys
args = sys.argv[1:]
def value(name):
    return args[args.index(name) + 1] if name in args else ''
photos = [args[i + 1] for i, a in enumerate(args) if a == '--photo']
title = value('--title')
request = open(value('--request-file'), encoding='utf-8').read() if value('--request-file') else ''
def say(event):
    print(json.dumps(event), flush=True)
if args[0] == 'run':
    project, suffix = os.path.dirname(os.path.dirname(photos[0])), '-rebuilt'
    say({'type': 'started', 'job_id': 'stub-run', 'mode': value('--mode')})
    say({'type': 'log', 'tag': 'stub', 'text': 'run mode=%s request=%s photos=%d title=%s' % (value('--mode'), request, len(photos), title)})
else:
    project, suffix = value('--project'), '-v2'
    say({'type': 'started', 'job_id': 'stub-revision', 'mode': 'atelier'})
    say({'type': 'log', 'tag': 'stub', 'text': 'request=%s photos=%d title=%s' % (request, len(photos), title)})
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
job = os.path.join(root, 'job')
os.makedirs(job, exist_ok=True)
open(os.path.join(job, 'scene.py'), 'w').write('# scene')
say({'type': 'stage_shot', 'stage': 1, 'name': 'Form', 'voice': 'The room again.', 'path': os.path.join(project, 'source', 'photo.jpg')})
target = os.path.join(os.environ['WORKPLACE_STUDIO_PROJECTS'], os.path.basename(project) + suffix)
shutil.copytree(project, target, ignore=shutil.ignore_patterns('source'))
manifest = os.path.join(target, 'project.json')
data = json.load(open(manifest, encoding='utf-8'))
data['title'] = title
json.dump(data, open(manifest, 'w', encoding='utf-8'))
say({'type': 'result', 'title': title, 'studio_dir': target, 'job_dir': job, 'dropped': ['Old shelf']})
";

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
            savedEngine = Environment.GetEnvironmentVariable(SceneEngine.Variable);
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
