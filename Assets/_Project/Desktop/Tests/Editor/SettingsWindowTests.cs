#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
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
    public sealed class SettingsWindowTests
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

        [UnityTest] public IEnumerator MenuHasTheFiveSectionsAndShowsOneAtATime()
        {
            yield return new EnterPlayMode();
            yield return MenuHasTheFiveSectionsAndShowsOneAtATimeInPlayMode();
        }

        IEnumerator MenuHasTheFiveSectionsAndShowsOneAtATimeInPlayMode()
        {
            yield return LoadStudio();
            var window = default(SettingsWindow);
            yield return OpenSettings(w => window = w);

            var expected = new[] { "Piko and training language", "Default mode for new scenes", "Piko", "Motion", "About" };
            var items = window.Query<Button>(className: "settings-menu-item").ToList();
            var sections = window.Query(className: "settings-section").ToList();
            Assert.That(items.Count, Is.EqualTo(5));
            Assert.That(sections.Count, Is.EqualTo(5));
            Assert.That(items.Select(i => i.Q<Label>(className: "settings-menu-label").text).ToArray(), Is.EqualTo(expected));
            Assert.That(sections.Select(s => s.Q<Label>(className: "iris-kicker").text).ToArray(), Is.EqualTo(expected));

            AssertOnlyShown(items, sections, 0);
            for (int i = 0; i < items.Count; i++)
            {
                Press(items[i]);
                yield return null;
                AssertOnlyShown(items, sections, i);
            }

            items[0].Focus();
            using (var evt = NavigationMoveEvent.GetPooled(Vector2.down)) items[0].SendEvent(evt);
            yield return null;
            AssertOnlyShown(items, sections, 1);
            Assert.That(items[1].focusController?.focusedElement, Is.SameAs(items[1]));

            using (var evt = NavigationMoveEvent.GetPooled(Vector2.up)) items[1].SendEvent(evt);
            yield return null;
            AssertOnlyShown(items, sections, 0);
            Assert.That(items[0].focusController?.focusedElement, Is.SameAs(items[0]));
        }

        [UnityTest] public IEnumerator KeyFieldStaysMaskedAndSaveKeyWaitsForText()
        {
            yield return new EnterPlayMode();
            yield return KeyFieldStaysMaskedAndSaveKeyWaitsForTextInPlayMode();
        }

        IEnumerator KeyFieldStaysMaskedAndSaveKeyWaitsForTextInPlayMode()
        {
            yield return LoadStudio();
            var window = default(SettingsWindow);
            yield return OpenSettings(w => window = w);

            SelectMenu(window, "Piko");
            yield return null;

            var keyField = window.Q<TextField>(className: "settings-key");
            var saveKey = window.Query<Button>().ToList().First(b => b.text == "Save key");
            Assert.That(keyField.isPasswordField, Is.True);
            Assert.That(keyField.value, Is.Empty);
            Assert.That(saveKey.enabledSelf, Is.False);
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.EqualTo(StudioIconKind.Lock));

            keyField.value = "test-key";
            yield return null;
            Assert.That(saveKey.enabledSelf, Is.True);
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.Null);
            Assert.That(window.Q<Label>(className: "settings-key-status").text, Is.EqualTo("Not saved yet"));

            Assert.That(host.Shell.HandleEscape(), Is.True);
            yield return WaitUntil(() => !host.Shell.WindowOpen, 3f);

            Press(ui.Q<Button>("topbar-settings"));
            yield return WaitUntil(() => window.ClassListContains("iris--open") && !window.Moving, 3f);
            SelectMenu(window, "Piko");
            yield return null;

            Assert.That(keyField.value, Is.Empty);
            Assert.That(saveKey.enabledSelf, Is.False);
            Assert.That(StudioButtons.CurrentIcon(saveKey), Is.EqualTo(StudioIconKind.Lock));
        }

        sealed class AnswerHandler : HttpMessageHandler
        {
            public HttpStatusCode Status;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                await Task.Delay(200, token);
                return new HttpResponseMessage(Status) { Content = new StringContent("{}") };
            }
        }

        [UnityTest] public IEnumerator SaveKeyAsksGoogleFirst()
        {
            yield return new EnterPlayMode();
            yield return SaveKeyAsksGoogleFirstInPlayMode();
        }

        IEnumerator SaveKeyAsksGoogleFirstInPlayMode()
        {
            yield return LoadStudio();
            var window = default(SettingsWindow);
            yield return OpenSettings(w => window = w);
            SelectMenu(window, "Piko");
            yield return null;
            var answer = new AnswerHandler { Status = HttpStatusCode.BadRequest };
            window.KeyCheckHandler = answer;
            var keyField = window.Q<TextField>(className: "settings-key");
            var saveKey = window.Query<Button>().ToList().First(b => b.text == "Save key");
            string Result() => window.Q<Label>(className: "settings-key-result-text")?.text;
            PikoAiConfig.StoreKey("");

            keyField.value = "fake-rejected-key";
            yield return null;
            Press(saveKey);
            Assert.That(saveKey.text, Is.EqualTo("Checking…"));
            Assert.That(saveKey.enabledSelf || keyField.enabledSelf, Is.False);
            yield return WaitUntil(() => saveKey.text == "Save key", 5f);
            Assert.That(Result(), Is.EqualTo(SettingsWindow.KeyRejected));
            Assert.That(keyField.value, Is.EqualTo("fake-rejected-key"), "A refused key must stay in the field so it can be corrected.");
            Assert.That(PikoAiConfig.HasStoredKey(), Is.False);

            keyField.value = "fake-good-key";
            yield return null;
            Assert.That(Result(), Is.Null);
            answer.Status = HttpStatusCode.OK;
            Press(saveKey);
            yield return WaitUntil(() => saveKey.text == "Save key", 5f);
            Assert.That(Result(), Is.EqualTo(SettingsWindow.KeyWorks));
            Assert.That(PikoAiConfig.StoredKey(), Is.EqualTo("fake-good-key"));
            Assert.That(keyField.value, Is.Empty);

            keyField.value = "fake-other-key";
            yield return null;
            answer.Status = HttpStatusCode.ServiceUnavailable;
            Press(saveKey);
            yield return WaitUntil(() => saveKey.text == "Save key", 5f);
            Assert.That(Result(), Is.EqualTo(SettingsWindow.KeyUnchecked));
            Assert.That(PikoAiConfig.StoredKey(), Is.EqualTo("fake-other-key"));
            PikoAiConfig.StoreKey("");
        }

        [UnityTest] public IEnumerator ModeAndLanguageChoicesPersist()
        {
            yield return new EnterPlayMode();
            yield return ModeAndLanguageChoicesPersistInPlayMode();
        }

        IEnumerator ModeAndLanguageChoicesPersistInPlayMode()
        {
            yield return LoadStudio();
            var window = default(SettingsWindow);
            yield return OpenSettings(w => window = w);

            string prevMode = host.Settings.defaultMode;
            string prevLang = host.Settings.pikoLanguage;

            Press(window.Query<Button>().ToList().First(b => b.text == "Türkçe"));
            SelectMenu(window, "Default mode for new scenes");
            yield return null;
            Press(window.Query<Button>().ToList().First(b => b.text == "Quick · about 1 min"));
            yield return null;

            Assert.That(host.Settings.defaultMode, Is.EqualTo("fast"));
            Assert.That(host.Settings.pikoLanguage, Is.EqualTo("tr"));
            var saved = StudioSettings.Load(StudioPaths.SettingsFile);
            Assert.That(saved.defaultMode, Is.EqualTo("fast"));
            Assert.That(saved.pikoLanguage, Is.EqualTo("tr"));

            SelectMenu(window, "Piko and training language");
            yield return null;
            Press(window.Query<Button>().ToList().First(b => b.text == (prevLang == "tr" ? "Türkçe" : "English")));
            SelectMenu(window, "Default mode for new scenes");
            yield return null;
            Press(window.Query<Button>().ToList().First(b => b.text == (prevMode == "fast" ? "Quick · about 1 min" : "Detailed · about 15 min")));
            yield return null;

            var restored = StudioSettings.Load(StudioPaths.SettingsFile);
            Assert.That(restored.defaultMode, Is.EqualTo(prevMode));
            Assert.That(restored.pikoLanguage, Is.EqualTo(prevLang));
        }

        [UnityTest] public IEnumerator AboutHasVersionDataFolderAndShortcuts()
        {
            yield return new EnterPlayMode();
            yield return AboutHasVersionDataFolderAndShortcutsInPlayMode();
        }

        IEnumerator AboutHasVersionDataFolderAndShortcutsInPlayMode()
        {
            yield return LoadStudio();
            var window = default(SettingsWindow);
            yield return OpenSettings(w => window = w);

            SelectMenu(window, "About");
            yield return null;

            var section = window.Query(className: "settings-section").ToList().Single(UiTestHelpers.IsShown);
            Assert.That(section.Q<Label>(className: "settings-about").text, Is.EqualTo(SettingsWindow.About));

            var rows = section.Query(className: "settings-info-row").ToList().Where(UiTestHelpers.IsShown).ToList();
            var versionRow = rows.FirstOrDefault(r => r.Q<Label>(className: "settings-info-label").text == "Version");
            Assert.That(versionRow, Is.Not.Null);
            Assert.That(versionRow.Q<Label>(className: "settings-info-value").text, Is.EqualTo(Application.version));
            Assert.That(rows.Any(r => r.Q<Label>(className: "settings-info-label").text == "Engine"), Is.True);

            var dataButton = section.Query<Button>().ToList().FirstOrDefault(b => b.text == "Open data folder");
            Assert.That(dataButton, Is.Not.Null);
            Assert.That(UiTestHelpers.IsShown(dataButton), Is.True);
            Assert.That(StudioButtons.CurrentIcon(dataButton), Is.EqualTo(StudioIconKind.Folder));

            var shortcuts = section.Query(className: "settings-shortcut-row").ToList()
                .Select(r => r.Q<Label>(className: "iris-keycap").text).ToList();
            foreach (var key in new[] { "Ctrl+N", "Esc", "H", "WASD", "Shift", "Right-click", "E" })
                Assert.That(shortcuts, Has.Member(key));
        }

        static void AssertOnlyShown(System.Collections.Generic.List<Button> items, System.Collections.Generic.List<VisualElement> sections, int active)
        {
            for (int i = 0; i < items.Count; i++)
            {
                Assert.That(items[i].ClassListContains("is-selected"), Is.EqualTo(i == active), items[i].Q<Label>().text);
                Assert.That(UiTestHelpers.IsShown(sections[i]), Is.EqualTo(i == active), sections[i].Q<Label>(className: "iris-kicker").text);
            }
        }

        static void SelectMenu(SettingsWindow window, string title) =>
            Press(window.Query<Button>(className: "settings-menu-item").ToList().First(b => b.Q<Label>(className: "settings-menu-label").text == title));

        IEnumerator OpenSettings(Action<SettingsWindow> got)
        {
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);
            Press(ui.Q<Button>("topbar-settings"));
            var window = ui.Q<SettingsWindow>();
            Assert.That(window, Is.Not.Null);
            yield return WaitUntil(() => window.ClassListContains("iris--open") && !window.Moving, 3f);
            yield return WaitUntil(() => window.Query<Button>(className: "settings-menu-item").ToList().All(b => b.canGrabFocus), 2f);
            got(window);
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
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioSettingsTest-" + Guid.NewGuid().ToString("N"));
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

        static IEnumerator WaitUntil(Func<bool> done, float seconds, Func<string> state = null)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s." + (state != null ? " " + state() : ""));
        }
    }
}
#endif
