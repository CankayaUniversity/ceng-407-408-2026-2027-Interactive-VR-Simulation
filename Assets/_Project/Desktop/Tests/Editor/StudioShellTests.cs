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

        // Empty data folders (set after entering play mode, which reloads the domain), then the desktop scene with its
        // interface hosted in an editor window so UI Toolkit dispatches events in batch runs.
        IEnumerator LoadStudio()
        {
            savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioShellTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dataFolder, "Projects"));
            Environment.SetEnvironmentVariable(StudioPaths.DataVariable, dataFolder);
            Environment.SetEnvironmentVariable(StudioPaths.ProjectsVariable, Path.Combine(dataFolder, "Projects"));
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

        static IEnumerator WaitUntil(Func<bool> done, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True, "Still waiting after " + seconds + " s.");
        }
    }
}
#endif
