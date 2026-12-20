#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Tests
{
    public sealed class CreateWindowTests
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

        [UnityTest] public IEnumerator EmptyCreateShowsDropAreaAndLockedButton()
        {
            yield return new EnterPlayMode();
            yield return EmptyCreateShowsDropAreaAndLockedButtonInPlayMode();
        }

        IEnumerator EmptyCreateShowsDropAreaAndLockedButtonInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "create-drop-area")), Is.True);
            var start = window.Q<Button>("create-start");
            Assert.That(start.enabledSelf, Is.False);
            Assert.That(StudioButtons.CurrentIcon(start), Is.EqualTo(StudioIconKind.Lock));
            Assert.That(window.Q<Label>(className: "create-reason").text, Is.EqualTo("Add at least one photo to start."));
            var placeholder = window.Q<Label>(className: "iris-picture-placeholder-text");
            Assert.That(UiTestHelpers.IsShown(placeholder), Is.True);
            Assert.That(placeholder.text, Is.EqualTo("Your room will appear here"));
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "iris-picture-caption")), Is.False);
            Assert.That(window.Query<TextElement>().ToList().Any(t => t.text == "Open a project folder"), Is.False);
        }

        [UnityTest] public IEnumerator OnePhotoFillsTheTrayAndASecondReplacesIt()
        {
            yield return new EnterPlayMode();
            yield return OnePhotoFillsTheTrayAndASecondReplacesItInPlayMode();
        }

        IEnumerator OnePhotoFillsTheTrayAndASecondReplacesItInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var first = WriteTestJpg("first.jpg");
            var second = WriteTestJpg("second.jpg");

            Assert.That(window.UsePhoto(first), Is.True);
            yield return null;
            var tray = window.Q(className: "create-media-tray");
            Assert.That(UiTestHelpers.IsShown(tray), Is.True);
            var thumbs = tray.Query(className: "media-thumb").ToList().Where(UiTestHelpers.IsShown).ToList();
            Assert.That(thumbs.Count, Is.EqualTo(1));
            Assert.That(tray.Query<TextElement>().ToList().Any(t => t.text == "Add more"), Is.False);
            Assert.That(window.Q<Label>(className: "create-count").text, Is.EqualTo("1 of 1"));
            Assert.That(window.Q<Button>("create-start").enabledSelf, Is.True);

            Assert.That(window.UsePhoto(second), Is.True);
            yield return null;
            thumbs = tray.Query(className: "media-thumb").ToList().Where(UiTestHelpers.IsShown).ToList();
            Assert.That(thumbs.Count, Is.EqualTo(1));
            Assert.That(window.Photo, Is.EqualTo(second));
        }

        [UnityTest] public IEnumerator UnsupportedFileShowsTheErrorRowAndKeepsCreateUsable()
        {
            yield return new EnterPlayMode();
            yield return UnsupportedFileShowsTheErrorRowAndKeepsCreateUsableInPlayMode();
        }

        IEnumerator UnsupportedFileShowsTheErrorRowAndKeepsCreateUsableInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var good = WriteTestJpg("room.jpg");
            var bad = Path.Combine(dataFolder, "x.webp");
            File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4 });

            Assert.That(window.UsePhoto(good), Is.True);
            Assert.That(window.UsePhoto(bad), Is.False);
            yield return null;

            var errorRow = window.Q(className: "create-error-row");
            Assert.That(UiTestHelpers.IsShown(errorRow), Is.True);
            Assert.That(errorRow.Q<Label>(className: "create-error-text").text, Does.Contain("isn't supported"));
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "media-thumb--invalid")), Is.True);
            Assert.That(window.Q<Label>(className: "media-thumb-caption").text, Is.EqualTo("x.webp · Not supported"));
            Assert.That(window.Q<Label>(className: "create-count").text, Is.EqualTo("1 of 1 usable"));
            Assert.That(window.Q<Button>("create-start").enabledSelf, Is.True);
            Assert.That(ui.Q(className: "modal-card"), Is.Null);

            Press(errorRow.Query<Button>().ToList().First(b => b.text == "Remove it"));
            yield return null;
            Assert.That(UiTestHelpers.IsShown(errorRow), Is.False);
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "media-thumb--invalid")), Is.False);
            Assert.That(window.Q<Label>(className: "create-count").text, Is.EqualTo("1 of 1"));
            Assert.That(window.Q<Button>("create-start").enabledSelf, Is.True);
        }

        [UnityTest] public IEnumerator ModeLabelsAndDot()
        {
            yield return new EnterPlayMode();
            yield return ModeLabelsAndDotInPlayMode();
        }

        IEnumerator ModeLabelsAndDotInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var segments = window.Query(className: "iris-segments").ToList().Last().Query<Button>(className: "iris-segment").ToList();
            Assert.That(segments.Select(s => s.text).ToArray(), Is.EqualTo(new[] { "Detailed · about 15 min", "Quick · about 1 min" }));
            Assert.That(segments[0].ClassListContains("iris-segment--on"), Is.True);
            Assert.That(segments[1].ClassListContains("iris-segment--on"), Is.False);
            Assert.That(segments[0].resolvedStyle.backgroundImage.texture, Is.Not.Null);

            Press(segments[1]);
            yield return null;
            Assert.That(segments[1].ClassListContains("iris-segment--on"), Is.True);
            Assert.That(segments[0].ClassListContains("iris-segment--on"), Is.False);
            Assert.That(window.Q<Label>(className: "create-mode-hint").text, Is.EqualTo("Quick gives a rough room in a minute, made on this computer."));

            Press(segments[0]);
            yield return null;
            Assert.That(segments[0].ClassListContains("iris-segment--on"), Is.True);
            Assert.That(segments[1].ClassListContains("iris-segment--on"), Is.False);
        }

        [UnityTest] public IEnumerator PinnedFooterKeepsCreateVisibleAtSmallHeight()
        {
            yield return new EnterPlayMode();
            yield return PinnedFooterKeepsCreateVisibleAtSmallHeightInPlayMode();
        }

        IEnumerator PinnedFooterKeepsCreateVisibleAtSmallHeightInPlayMode()
        {
            yield return LoadStudio();
            testWindow.position = new Rect(50, 50, 1366, 768);
            yield return null;
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var footSlot = window.Q(className: "iris-foot");
            yield return WaitUntil(() => UiTestHelpers.IsShown(footSlot), 2f, () => "Pinned footer did not show under 800 px.");
            var start = window.Q<Button>("create-start");
            Assert.That(start.worldBound.yMax, Is.LessThanOrEqualTo(testWindow.rootVisualElement.worldBound.yMax + 0.5f));
        }

        [Test] public void BuildingStateShowsLayersAndStopsOnConfirm()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                stub.Job = new SceneJob
                {
                    Mode = "atelier", Title = "Nursing room", Progress = 0.52,
                    Started = new DateTime(2026, 12, 19, 14, 2, 0), LatestStage = 3
                };
                stub.Job.Stages[1] = new SceneStage { Number = 1, Name = "Form", Seconds = 100 };
                stub.Job.Stages[2] = new SceneStage { Number = 2, Name = "Colour", Seconds = 125 };
                stub.Job.Stages[3] = new SceneStage { Number = 3, Name = "Material", Seconds = 150 };
                stub.JobRunning = true;

                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                Assert.That(window.ShowingBuilding, Is.True);
                Assert.That(window.Q<Label>(className: "iris-title").text, Is.EqualTo("Building Nursing room"));
                stub.Job.Started = DateTime.Now.AddMinutes(-20);
                typeof(CreateWindow).GetMethod("UpdateBuilding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(window, new object[] { stub.Job });
                Assert.That(window.Q<Label>(className: "create-build-sub").text, Does.EndWith("taking longer than usual"));
                var rows = window.Query(className: "create-layer-row").ToList().Where(r => r.style.display != DisplayStyle.None).ToList();
                Assert.That(rows.Count, Is.EqualTo(7));
                Assert.That(rows[0].ClassListContains("create-layer-row--done"), Is.True);
                Assert.That(rows[0].Q<Label>(className: "create-layer-time").text, Is.EqualTo("1:40"));
                Assert.That(rows[2].ClassListContains("create-layer-row--done"), Is.True);
                Assert.That(rows[2].Q<Label>(className: "create-layer-time").text, Is.EqualTo("2:30"));
                Assert.That(rows[3].ClassListContains("create-layer-row--current"), Is.True);
                Assert.That(rows[3].Q<Label>(className: "create-layer-name").text, Is.EqualTo("Light"));
                Assert.That(rows[4].ClassListContains("create-layer-row--done") || rows[4].ClassListContains("create-layer-row--current"), Is.False);

                PressButton(window.Query<Button>().ToList().First(b => b.text == "Hide"));
                Assert.That(window.IsOpen, Is.False);
                Assert.That(stub.Stopped, Is.False);

                window.Open(Vector2.zero);
                PressButton(window.Query<Button>().ToList().First(b => b.text == "Stop building"));
                Assert.That(stub.ConfirmTitle, Is.EqualTo("Stop and lose this build?"));
                Assert.That(stub.Stopped, Is.False);
                stub.ConfirmYes();
                Assert.That(stub.Stopped, Is.True);
            }
            finally
            {
                editorWin.Close();
            }
        }

        [Test] public void HowToInstallShowsTheRealSteps()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1280, 720);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                var banner = EngineBanner.Build(stub);
                stub.Shell.Windows.Add(banner);

                var howToInstall = banner.Query<Button>().ToList().First(b => b.text == "How to install");
                howToInstall.Focus();
                PressButton(howToInstall);

                var overlay = stub.Shell.Overlay.Q(className: "install-overlay");
                Assert.That(overlay, Is.Not.Null);
                Assert.That(overlay.Q<Label>(className: "install-title")?.text, Is.EqualTo("Install the scene engine"));

                var steps = overlay.Query(className: "install-step").ToList();
                Assert.That(steps.Count, Is.EqualTo(5));
                var stepTexts = steps.Select(s => s.Query<Label>().ToList().Last().text).ToList();
                Assert.That(stepTexts[0], Does.StartWith("Open a terminal in the ai-scene-generator folder and run:"));
                Assert.That(stepTexts[1], Does.StartWith("Quick mode:").And.Contain("qwen2.5vl:3b"));
                Assert.That(stepTexts[2], Does.StartWith("Detailed mode:").And.Contain("Blender 5.2"));
                Assert.That(stepTexts[3], Does.StartWith("In Settings, under Default mode for new scenes,").And.Contain(@"web\engine.py"));
                Assert.That(stepTexts[4], Does.StartWith("Rooms from a video:").And.Contain(@"desktop-tools\Get-VideoTools.ps1"));

                var commands = overlay.Query<TextField>(className: "install-command").ToList();
                Assert.That(commands.Count, Is.EqualTo(3));
                Assert.That(commands.All(c => c.isReadOnly && c.multiline), Is.True);
                Assert.That(commands.Select(c => c.value).ToArray(), Is.EqualTo(EngineInstallGuide.Commands));

                Assert.That(EngineInstallGuide.Show(stub), Is.SameAs(overlay));
                Assert.That(stub.Shell.Overlay.Query(className: "install-overlay").ToList().Count, Is.EqualTo(1));

                Assert.That(stub.Shell.HandleEscape(), Is.True);
                Assert.That(stub.Shell.Overlay.Q(className: "install-overlay"), Is.Null);
                Assert.That(stub.Shell.HandleEscape(), Is.False);
                Assert.That(editorWin.rootVisualElement.panel.focusController?.focusedElement, Is.SameAs(howToInstall));
            }
            finally
            {
                editorWin.Close();
            }
        }

        [Test] public void BuildingVoiceLineShowsForDetailedAndHidesWhenEmptyOrQuick()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                const string line = "Placing the ceiling lights above the bed and warming them a little.";
                var stub = new StubHost(editorWin.rootVisualElement);
                stub.Job = new SceneJob
                {
                    Mode = "atelier", Title = "Nursing room", Progress = 0.25,
                    Started = DateTime.Now, LatestStage = 1, Voice = line
                };
                stub.JobRunning = true;

                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                var updateBuilding = typeof(CreateWindow).GetMethod("UpdateBuilding", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var voiceRow = window.Q(className: "create-voice");
                var voiceDot = window.Q(className: "create-voice-dot");
                var voiceText = window.Q<Label>(className: "create-voice-text");

                Assert.That(voiceRow.style.display != DisplayStyle.None, Is.True);
                Assert.That(voiceDot.style.display != DisplayStyle.None, Is.True);
                Assert.That(voiceText.text, Is.EqualTo(line));

                stub.Job.Voice = "";
                updateBuilding.Invoke(window, new object[] { stub.Job });
                Assert.That(voiceDot.style.display == DisplayStyle.None, Is.True);
                Assert.That(voiceText.text, Is.Empty);

                stub.Job.Mode = "fast";
                stub.Job.Voice = line;
                updateBuilding.Invoke(window, new object[] { stub.Job });
                Assert.That(voiceRow.style.display == DisplayStyle.None, Is.True);
            }
            finally
            {
                editorWin.Close();
            }
        }

        [UnityTest] public IEnumerator VideoTabSwapsTheFieldsAndKeepsThePhoto()
        {
            yield return new EnterPlayMode();
            yield return VideoTabSwapsTheFieldsAndKeepsThePhotoInPlayMode();
        }

        IEnumerator VideoTabSwapsTheFieldsAndKeepsThePhotoInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var jpg = WriteTestJpg("room.jpg");
            Assert.That(window.UsePhoto(jpg), Is.True);
            yield return null;

            var tabs = window.Query<Button>(className: "iris-segment").ToList();
            Press(tabs.First(b => b.text == "Video"));
            yield return null;

            Assert.That(window.VideoMode, Is.True);
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "create-name")), Is.True);
            Assert.That(UiTestHelpers.IsShown(window.Query<Label>().ToList().First(l => l.text == "Built on this computer")), Is.True);
            Assert.That(UiTestHelpers.IsShown(window.Query(className: "iris-segments").ToList()[1]), Is.False);
            Assert.That(UiTestHelpers.IsShown(window.Query<TextField>(className: "create-request").ToList().First(f => !f.ClassListContains("create-name"))), Is.False);
            var start = window.Q<Button>("create-start");
            Assert.That(start.enabledSelf, Is.False);
            Assert.That(window.Q<Label>(className: "create-reason").text, Is.EqualTo("Add a video to start."));

            Press(tabs.First(b => b.text == "Photo"));
            yield return null;
            Assert.That(window.VideoMode, Is.False);
            Assert.That(window.Photo, Is.EqualTo(jpg));
            Assert.That(UiTestHelpers.IsShown(window.Q(className: "create-media-tray")), Is.True);
            Assert.That(start.enabledSelf, Is.True);
        }

        [UnityTest] public IEnumerator DroppedVideoOpensTheVideoTab()
        {
            yield return new EnterPlayMode();
            yield return DroppedVideoOpensTheVideoTabInPlayMode();
        }

        IEnumerator DroppedVideoOpensTheVideoTabInPlayMode()
        {
            yield return LoadStudio();
            yield return OpenCreateWindow();
            var window = ui.Q<CreateWindow>();
            var mp4 = Path.Combine(dataFolder, "walk.mp4");
            File.WriteAllBytes(mp4, new byte[] { 1, 2, 3, 4 });
            window.UseFiles(new[] { mp4 });
            yield return null;

            Assert.That(window.VideoMode, Is.True);
            var caption = window.Q<Label>(className: "media-thumb-name");
            Assert.That(UiTestHelpers.IsShown(caption), Is.True);
            Assert.That(caption.text, Is.EqualTo("walk.mp4"));
            Assert.That(window.Q<Button>("create-start").enabledSelf, Is.True);

            var bad = Path.Combine(dataFolder, "bad.webp");
            File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4 });
            window.UseFiles(new[] { bad });
            yield return null;
            Assert.That(window.VideoMode, Is.True);
            Assert.That(window.Q<Label>(className: "create-error-text").text, Does.Contain("Use MP4 or MOV."));

            var jpg = WriteTestJpg("back.jpg");
            window.UseFiles(new[] { jpg });
            yield return null;
            Assert.That(window.VideoMode, Is.False);
            Assert.That(window.Photo, Is.EqualTo(jpg));
        }

        [Test] public void MissingVideoToolsLockTheStart()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                stub.Engine.VideoTools = false;
                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                PressButton(window.Query<Button>(className: "iris-segment").ToList().First(b => b.text == "Video"));
                Assert.That(window.VideoMode, Is.True);
                Assert.That(window.Q<Button>("create-start").enabledSelf, Is.False);
                Assert.That(window.Q<Label>(className: "create-reason").text, Is.EqualTo("The video tools are not installed."));
                var banner = window.Q(className: "engine-banner");
                Assert.That(banner.style.display != DisplayStyle.None, Is.True);
                Assert.That(banner.Q<Label>(className: "engine-banner-text").text, Is.EqualTo("The video tools were not found."));
            }
            finally
            {
                editorWin.Close();
            }
        }

        [Test] public void VideoPictureEventsKeepTheNewestPictureAndItsCaption()
        {
            var job = new SceneJob();
            job.Apply("{\"type\":\"started\",\"job_id\":\"a\",\"mode\":\"video\"}");
            job.Apply("{\"type\":\"picture\",\"stage\":3,\"path\":\"live.jpg\",\"caption\":\"Room preview, 6,000 of 15,000 steps\"}");
            Assert.That(job.Picture.Caption, Is.EqualTo("Room preview, 6,000 of 15,000 steps"));
            Assert.That(job.Stages.Count, Is.EqualTo(0), "a preview must not finish the step");
            job.Apply("{\"type\":\"stage_shot\",\"stage\":3,\"path\":\"built.jpg\",\"caption\":\"Room built\"}");
            Assert.That((job.Picture.ImagePath, job.Picture.Caption), Is.EqualTo(("built.jpg", "Room built")));
            Assert.That(job.Stages.ContainsKey(3), Is.True);
        }

        [Test] public void VideoJobShowsFiveSteps()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                stub.Job = new SceneJob
                {
                    Mode = "video", Title = "Student room", Progress = 0.5,
                    Started = new DateTime(2026, 12, 19, 14, 2, 0), LatestStage = 2
                };
                stub.Job.Stages[1] = new SceneStage { Number = 1, Name = "Choosing frames", Seconds = 12 };
                stub.Job.Stages[2] = new SceneStage { Number = 2, Name = "Finding the camera path", Seconds = 341 };
                stub.JobRunning = true;

                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                Assert.That(window.ShowingBuilding, Is.True);
                Assert.That(window.Q<Label>(className: "iris-title").text, Is.EqualTo("Building Student room"));
                Assert.That(window.Q<Label>(className: "create-build-sub").text, Does.StartWith("Video · started"));
                Assert.That(window.Q<Label>(className: "iris-picture-caption").text, Is.EqualTo("Step 2 of 5 · Finding the camera path"));
                Assert.That(HomeScreen.NewSceneText(stub.Job), Is.EqualTo("Building · step 3 of 5"));
                var rows = window.Query(className: "create-layer-row").ToList().Where(r => r.style.display != DisplayStyle.None).ToList();
                Assert.That(rows.Count, Is.EqualTo(5));
                Assert.That(rows.Select(r => r.Q<Label>(className: "create-layer-name").text).ToArray(), Is.EqualTo(SceneEngine.VideoStageNames));
                Assert.That(rows[0].ClassListContains("create-layer-row--done"), Is.True);
                Assert.That(rows[1].ClassListContains("create-layer-row--done"), Is.True);
                Assert.That(rows[2].ClassListContains("create-layer-row--current"), Is.True);
            }
            finally
            {
                editorWin.Close();
            }
        }

        [Test] public void VideoJobWithClaudeShowsNineSteps()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                var names = SceneEngine.VideoNames(true);
                stub.Job = new SceneJob
                {
                    Mode = "video", Finish = true, Title = "Student room", Progress = 0.9,
                    Started = new DateTime(2026, 12, 19, 14, 2, 0), LatestStage = 6
                };
                for (int n = 1; n <= 6; n++)
                    stub.Job.Stages[n] = new SceneStage { Number = n, Name = names[n - 1], Seconds = n * 10 };
                stub.JobRunning = true;

                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                Assert.That(window.ShowingBuilding, Is.True);
                Assert.That(window.Q<Label>(className: "iris-picture-caption").text, Is.EqualTo("Step 6 of 9 · Colour"));
                Assert.That(HomeScreen.NewSceneText(stub.Job), Is.EqualTo("Building · step 7 of 9"));
                var rows = window.Query(className: "create-layer-row").ToList().Where(r => r.style.display != DisplayStyle.None).ToList();
                Assert.That(rows.Count, Is.EqualTo(9));
                Assert.That(rows.Select(r => r.Q<Label>(className: "create-layer-name").text).ToArray(), Is.EqualTo(names));
                Assert.That(rows[5].ClassListContains("create-layer-row--done"), Is.True);
                Assert.That(rows[6].ClassListContains("create-layer-row--current"), Is.True);
            }
            finally
            {
                editorWin.Close();
            }
        }

        [Test] public void FinishWithClaudeSwitchToggles()
        {
            var editorWin = ScriptableObject.CreateInstance<InputGateTestWindow>();
            editorWin.ShowUtility();
            editorWin.position = new Rect(50, 50, 1200, 800);
            try
            {
                var stub = new StubHost(editorWin.rootVisualElement);
                var window = new CreateWindow(stub);
                stub.Shell.Windows.Add(window);
                window.Open(Vector2.zero);

                PressButton(window.Query<Button>(className: "iris-segment").ToList().First(b => b.text == "Video"));
                var toggle = window.Q<Button>("create-finish");
                Assert.That(toggle, Is.Not.Null);
                Assert.That(toggle.ClassListContains("settings-toggle--on"), Is.True);

                PressButton(toggle);
                Assert.That(toggle.ClassListContains("settings-toggle--on"), Is.False);

                PressButton(toggle);
                Assert.That(toggle.ClassListContains("settings-toggle--on"), Is.True);
            }
            finally
            {
                editorWin.Close();
            }
        }

        string WriteTestJpg(string name)
        {
            var path = Path.Combine(dataFolder, name);
            var tex = new Texture2D(64, 64);
            File.WriteAllBytes(path, tex.EncodeToJPG());
            Object.DestroyImmediate(tex);
            return path;
        }

        IEnumerator OpenCreateWindow()
        {
            yield return WaitUntil(() => ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), 30f);
            Press(ui.Q<Button>("topbar-create"));
            var window = ui.Q<CreateWindow>();
            Assert.That(window, Is.Not.Null);
            yield return WaitUntil(() => window.ClassListContains("iris--open") && !window.Moving, 3f);
            yield return null;
        }

        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            button.Focus();
            Assert.That(button.focusController?.focusedElement, Is.SameAs(button), "The button did not take the keyboard.");
            using (var evt = NavigationSubmitEvent.GetPooled()) button.SendEvent(evt);
        }

        static void PressButton(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using (var evt = NavigationSubmitEvent.GetPooled()) { evt.target = button; button.SendEvent(evt); }
        }

        IEnumerator LoadStudio(Action<string> prepare = null)
        {
            savedData = Environment.GetEnvironmentVariable(StudioPaths.DataVariable);
            savedProjects = Environment.GetEnvironmentVariable(StudioPaths.ProjectsVariable);
            savedEngine = Environment.GetEnvironmentVariable(SceneEngine.Variable);
            Environment.SetEnvironmentVariable("WORKPLACE_TEST_ENGINE", "ready");
            dataFolder = Path.Combine(Path.GetTempPath(), "WorkplaceStudioCreateTest-" + Guid.NewGuid().ToString("N"));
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

        sealed class StubHost : IStudioHost
        {
            public VisualElement Root { get; }
            public DesktopNavigation Navigation => null;
            public StudioShell Shell { get; }
            public StudioSettings Settings { get; } = new StudioSettings { reduceMotion = true };
            public IReadOnlyList<SceneEntry> Scenes { get; } = Array.Empty<SceneEntry>();
            public RecentScenes Recent { get; } = new RecentScenes();
            public EngineState Engine { get; } = new EngineState { Found = true, Checked = true, AtelierReady = true, VideoTools = true, ClaudeReady = true };
            public SceneEntry Backdrop => null;
            public TrainingProject BackdropProject => null;
            public bool JobRunning { get; set; }
            public SceneJob Job { get; set; }
            public string JobPhoto => null;
            public string JobHeading => null;
            public string EngineRoot => "engine";
            public bool Stopped;
            public string ConfirmTitle;
            public Action ConfirmYes;

            public StubHost(VisualElement root) { Root = root; Shell = new StudioShell(Root); }
            public void RefreshScenes() { }
            public Task<bool> ShowBackdrop(SceneEntry scene) => Task.FromResult(false);
            public Vector3 PointWorldPosition(Hotspot spot) => Vector3.zero;
            public void Glide(Pose pose, float seconds, Action<DesktopMoveResult> done) { }
            public void AskPiko(SceneEntry scene, Hotspot spot) { }
            public Task EnterScene(SceneEntry scene, EnterMode mode, VisualElement from = null) => Task.CompletedTask;
            public void GoHome(bool openLibrary) { }
            public void ShowJobScreen() { }
            public void StopPhotoJob() { Stopped = true; JobRunning = false; }
            public void ShowCreate(VisualElement from) { }
            public void CheckEngine() { }
            public void RefreshEngine(Action done) => done?.Invoke();
            public void ShowSettings(VisualElement from) { }
            public void SaveSettings() { }
            public bool LocateEngine() => false;
            public string PickPhoto() => null;
            public string PickVideo() => null;
            public bool ImportModel() => false;
            public bool OpenProjectFolder() => false;
            public void StartPhotoJob(string photo, string request, bool atelier) { }
            public void StartVideoJob(string video, string title, bool finish) { }
            public void StartRebuild(SceneEntry scene) { }
            public void ShowRevise(SceneEntry scene, VisualElement from) { }
            public void StartRevision(SceneEntry scene, string request, IReadOnlyList<string> photos) { }
            public void Notice(string title, string text) { }
            public void Confirm(string title, string text, Action yes) { ConfirmTitle = title; ConfirmYes = yes; }
        }
    }
}
#endif
