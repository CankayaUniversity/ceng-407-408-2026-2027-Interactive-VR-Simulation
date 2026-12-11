using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Process = System.Diagnostics.Process;

namespace WorkplaceStudio.Desktop
{
    // Create a training scene from a photo, inside Studio. The Python scene engine (ai-scene-generator, web/engine.py)
    // runs as a child process: Atelier mode lets Claude Code build the scene in Blender in seven layers, Fast mode
    // uses the local depth pipeline. The finished project is written to the Projects folder and opens here.
    public sealed partial class DesktopBootstrap
    {
        static readonly string[] StageLabels = { "Form", "Colour", "Material", "Light", "Detail", "Atmosphere", "Camera" };

        Process sceneProcess;
        SceneJob sceneJob;
        readonly ConcurrentQueue<string> sceneLines = new ConcurrentQueue<string>();
        readonly ConcurrentQueue<int> sceneExit = new ConcurrentQueue<int>();
        IVisualElementScheduledItem scenePump;
        string scenePhoto, sceneRequest = "", sceneEngineStatus, sceneRequestFile;
        bool sceneAtelier = true, sceneOpen;
        Texture2D scenePhotoTexture, sceneShotTexture;
        string sceneShotShown;
        // Elements of the running view that change while the job runs.
        Image sceneShot, sceneShotBack; Label sceneVoice, sceneStageName, sceneElapsed, sceneBannerNumber, sceneBannerName; ProgressBar sceneProgress; ScrollView sceneLog;
        VisualElement sceneTracker, sceneBanner; int sceneLogShown, sceneStagesShown = -1, sceneBannerStage = -1;
        Texture2D sceneShotPrevious;
        string sceneVoiceFull = ""; int sceneVoiceShown; IVisualElementScheduledItem sceneTypewriter;
        // The 3D reveal of a finished scene.
        SceneForge forge; VisualElement forgeOverlay; Label forgeNumber, forgeName, forgeVoice;

        string SceneSettingsFile => Path.Combine(Path.GetDirectoryName(ProjectsDirectory) ?? ProjectsDirectory, "scene-engine.json");

        string SceneEngineRoot()
        {
            string saved = null;
            try { if (File.Exists(SceneSettingsFile)) saved = (string)JObject.Parse(File.ReadAllText(SceneSettingsFile))["root"]; }
            catch (Exception) { }
            var appFolder = Directory.GetParent(Application.dataPath)?.FullName;
            return SceneEngine.Locate(Environment.GetEnvironmentVariable(SceneEngine.Variable), saved, new[] { appFolder });
        }

        void SaveSceneEngineRoot(string root)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SceneSettingsFile));
            File.WriteAllText(SceneSettingsFile, new JObject { ["root"] = root }.ToString());
        }

        // Dashboard entry: the button shows the running job's progress when one is running.
        Button PhotoSceneButton()
        {
            string text = sceneJob != null && !sceneJob.Finished ? $"Scene from photo · {Mathf.RoundToInt((float)sceneJob.Progress * 100)}%" : "Create scene from photo";
            return Button(text, ShowPhotoScene, "primary");
        }

        // The photo screen covers the window; the scene behind the home screen stays loaded and waits.
        void ShowPhotoScene()
        {
            if (practiceLoading != null) return;
            GuardChanges(() =>
            {
                ShowHome();
                home.Hide(true);
                workspace.style.display = DisplayStyle.None; dashboard.style.display = DisplayStyle.Flex;
                navigation.View.enabled = false; root.style.backgroundColor = StudioTheme.Ground;
                sceneOpen = true; RenderPhotoScene();
            });
        }

        void LeavePhotoScene() { sceneOpen = false; ShowHome(); }

        void RenderPhotoScene()
        {
            dashboard.Clear(); sceneShot = null; sceneLogShown = 0; sceneStagesShown = -1; sceneShotShown = null;
            var top = Box("actions"); top.Add(Button("← Home", LeavePhotoScene)); dashboard.Add(top);
            dashboard.Add(Label("Create a scene from a photo", "hero-title"));
            if (sceneJob == null) RenderSceneForm();
            else if (!sceneJob.Finished) RenderSceneRunning();
            else RenderSceneResult();
        }

        void RenderSceneForm()
        {
            string root = SceneEngineRoot();
            dashboard.Add(Label("Choose a photo of a workplace and say what the training should cover. The scene, its areas and information points are generated on this computer and saved as a Studio project.", "hero-description"));
            if (root == null)
            {
                dashboard.Add(Label("The scene engine (ai-scene-generator) was not found next to Studio.", "muted"));
                dashboard.Add(Button("Locate scene engine (web/engine.py)…", () =>
                {
                    navigation.ReleasePointer();
                    try
                    {
                        var file = WindowsFileDialog.OpenSceneEngine(); if (file == null) return;
                        var picked = SceneEngine.RootFromEngineFile(file);
                        if (!SceneEngine.IsEngine(picked)) { ShowNotice("Not a scene engine", "The folder needs web/engine.py and .venv\\Scripts\\python.exe."); return; }
                        SaveSceneEngineRoot(picked); RenderPhotoScene();
                    }
                    catch (Exception error) { ShowNotice("Could not use this folder", error.Message); }
                }, "primary"));
                return;
            }
            var engineLine = Label("Scene engine: " + root + (sceneEngineStatus != null ? " · " + sceneEngineStatus : " · checking…"), "muted");
            dashboard.Add(engineLine);
            if (sceneEngineStatus == null) CheckSceneEngine(root, engineLine);

            var row = Box("scene-form"); dashboard.Add(row);
            var left = Box("scene-form-photo"); row.Add(left);
            if (scenePhotoTexture != null) left.Add(new Image { image = scenePhotoTexture, scaleMode = ScaleMode.ScaleToFit });
            left.Add(Button(scenePhoto == null ? "Choose photo…" : "Change photo…", PickScenePhoto, scenePhoto == null ? "primary" : null));
            if (scenePhoto != null) left.Add(Label(Path.GetFileName(scenePhoto), "muted"));

            var right = Box("scene-form-options"); row.Add(right);
            right.Add(Label("WHAT SHOULD THE SCENE TEACH?", "section-title"));
            var request = new TextField { multiline = true, value = sceneRequest }; request.AddToClassList("scene-request");
            request.RegisterValueChangedCallback(change => sceneRequest = change.newValue); right.Add(request);
            right.Add(Label("MODE", "section-title"));
            var modes = Box("segmented"); right.Add(modes);
            Button atelier = null, fast = null;
            void Select(bool value) { sceneAtelier = value; atelier.EnableInClassList("selected", value); fast.EnableInClassList("selected", !value); }
            atelier = Button("Atelier · Claude + Blender · ~15 min", () => Select(true));
            fast = Button("Fast · local · ~1 min", () => Select(false));
            modes.Add(atelier); modes.Add(fast); Select(sceneAtelier);
            right.Add(Label("Atelier builds the scene layer by layer with your Claude subscription (no API key). Fast turns the photo into a depth mesh on this computer.", "muted"));
            var start = Button("Generate scene", () => StartPhotoScene(root), "primary"); start.SetEnabled(scenePhoto != null); right.Add(start);
        }

        void CheckSceneEngine(string root, Label line)
        {
            var info = new ProcessStartInfo(SceneEngine.Python(root), "-m web.engine status")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    using var process = Process.Start(info);
                    process.ErrorDataReceived += (_, __) => { }; process.BeginErrorReadLine();
                    string output = process.StandardOutput.ReadToEnd(); process.WaitForExit(30000);
                    var status = JObject.Parse(output.Trim().Split('\n').Last());
                    bool atelierReady = (string)status["atelier"]?["state"] == "ready";
                    return (atelierReady ? "Atelier ready" : "Atelier needs Claude Code login (run claude, then /login)") +
                           " · AI director " + ((string)status["ai"] == "ready" ? (string)status["model"] : "off");
                }
                catch (Exception error) { return "status check failed: " + error.Message; }
            }).ContinueWith(task =>
            {
                sceneEngineStatus = task.Result;
                line.schedule.Execute(() => line.text = "Scene engine: " + root + " · " + sceneEngineStatus);
            });
        }

        void PickScenePhoto()
        {
            navigation.ReleasePointer();
            try
            {
                var file = WindowsFileDialog.OpenPhoto(); if (file == null) return;
                var texture = new Texture2D(2, 2);
                if (!texture.LoadImage(File.ReadAllBytes(file))) { Destroy(texture); ShowNotice("Not a photo", "Choose a JPG, PNG or WEBP photo."); return; }
                if (scenePhotoTexture != null) Destroy(scenePhotoTexture);
                scenePhotoTexture = texture; scenePhoto = file; RenderPhotoScene();
            }
            catch (Exception error) { ShowNotice("Could not open photo", error.Message); }
        }

        void StartPhotoScene(string engineRoot)
        {
            if (sceneProcess != null || scenePhoto == null) return;
            try
            {
                sceneRequestFile = Path.Combine(Path.GetTempPath(), "workplace-scene-request-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(sceneRequestFile, sceneRequest ?? "", new UTF8Encoding(false));
                var info = new ProcessStartInfo(SceneEngine.Python(engineRoot), SceneEngine.Arguments(scenePhoto, sceneRequestFile, sceneAtelier))
                {
                    WorkingDirectory = engineRoot, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                info.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
                sceneJob = new SceneJob { Mode = sceneAtelier ? "atelier" : "fast" };
                while (sceneLines.TryDequeue(out _)) { }
                while (sceneExit.TryDequeue(out _)) { }
                var process = new Process { StartInfo = info, EnableRaisingEvents = true };
                process.OutputDataReceived += (_, line) => { if (line.Data != null) sceneLines.Enqueue(line.Data); };
                process.ErrorDataReceived += (_, __) => { }; // Blender and model logs: not shown, the events carry what matters
                process.Exited += (_, __) => { try { sceneExit.Enqueue(process.ExitCode); } catch (Exception) { sceneExit.Enqueue(-1); } };
                process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                sceneProcess = process;
                scenePump ??= root.schedule.Execute(PumpPhotoScene).Every(250);
                RenderPhotoScene();
            }
            catch (Exception error) { sceneJob = null; sceneProcess = null; ShowNotice("Could not start the scene engine", error.Message); }
        }

        // Runs on the UI thread: applies new engine lines and refreshes the open view.
        void PumpPhotoScene()
        {
            if (sceneJob == null) return;
            bool changed = false;
            while (sceneLines.TryDequeue(out var line)) { sceneJob.Apply(line); changed = true; }
            if (sceneExit.TryDequeue(out int code))
            {
                while (sceneLines.TryDequeue(out var line)) sceneJob.Apply(line);
                sceneJob.Exited(code); FinishSceneProcess(); changed = true;
                if (sceneJob.Succeeded) Message("Scene ready: " + sceneJob.Title);
            }
            if (!sceneOpen) return;
            if (sceneJob.Finished && sceneShot != null) { RenderPhotoScene(); return; }
            if (changed || sceneElapsed != null) UpdateSceneRunning();
        }

        void RenderSceneRunning()
        {
            dashboard.Add(Label(sceneJob.Mode == "atelier" ? "Claude is building the scene in Blender, one layer at a time." : "The local pipeline is turning the photo into a scene.", "hero-description"));
            var row = Box("scene-run"); dashboard.Add(row);
            var view = Box("scene-run-view"); row.Add(view);
            // Two stacked images: each new layer render fades in over the previous one and slowly drifts closer.
            var frame = Box("scene-shot"); frame.AddToClassList("scene-shot-frame"); view.Add(frame);
            sceneShotBack = new Image { scaleMode = ScaleMode.ScaleAndCrop }; sceneShotBack.AddToClassList("scene-shot-layer"); frame.Add(sceneShotBack);
            sceneShot = new Image { scaleMode = ScaleMode.ScaleAndCrop }; sceneShot.AddToClassList("scene-shot-layer"); frame.Add(sceneShot);
            if (scenePhotoTexture != null) sceneShot.image = scenePhotoTexture;
            sceneBanner = Box("scene-banner"); sceneBanner.pickingMode = PickingMode.Ignore;
            sceneBannerNumber = Label("", "scene-banner-number"); sceneBannerName = Label("", "scene-banner-name");
            sceneBanner.Add(sceneBannerNumber); sceneBanner.Add(sceneBannerName); frame.Add(sceneBanner);
            sceneBannerStage = -1; sceneVoiceFull = ""; sceneVoiceShown = 0;
            sceneStageName = Label("", "card-title"); view.Add(sceneStageName);
            sceneVoice = Label("", "scene-voice"); view.Add(sceneVoice);
            var side = Box("scene-run-side"); row.Add(side);
            sceneTracker = Box("scene-tracker"); side.Add(sceneTracker);
            sceneProgress = new ProgressBar { lowValue = 0, highValue = 100 }; side.Add(sceneProgress);
            sceneElapsed = Label("", "muted"); side.Add(sceneElapsed);
            side.Add(Label("LOG", "section-title"));
            sceneLog = new ScrollView(); sceneLog.AddToClassList("scene-log"); side.Add(sceneLog);
            side.Add(Button("Stop", () => Confirm("Stop generating?", "The engine is stopped and this scene is not saved.", StopPhotoScene), "danger"));
            UpdateSceneRunning();
        }

        void UpdateSceneRunning()
        {
            if (sceneShot == null || sceneJob == null) return;
            var latest = sceneJob.LatestStage > 0 ? sceneJob.Stages[sceneJob.LatestStage] : null;
            if (latest?.ImagePath != null && latest.ImagePath + latest.Redone + latest.Seconds != sceneShotShown && File.Exists(latest.ImagePath))
            {
                try
                {
                    var texture = new Texture2D(2, 2);
                    if (texture.LoadImage(File.ReadAllBytes(latest.ImagePath)))
                    {
                        ShowSceneShot(texture);
                        sceneShotShown = latest.ImagePath + latest.Redone + latest.Seconds;
                    }
                    else Destroy(texture);
                }
                catch (IOException) { } // the engine may still be writing it: the next tick tries again
            }
            sceneStageName.text = latest == null ? "Reading the photo…" : $"Layer {latest.Number} of 7 · {StageLabels[latest.Number - 1]}" + (latest.Redone ? " · redone" : "");
            if (latest != null && latest.Number != sceneBannerStage) { sceneBannerStage = latest.Number; ShowBanner(sceneBanner, sceneBannerNumber, sceneBannerName, latest.Number - 1); }
            TypeVoice(sceneJob.Voice ?? "");
            if (sceneStagesShown != sceneJob.LatestStage)
            {
                sceneTracker.Clear();
                for (int n = 1; n <= 7; n++)
                {
                    var step = Label($"{n}  {StageLabels[n - 1]}", "scene-step");
                    step.EnableInClassList("done", sceneJob.Stages.ContainsKey(n));
                    step.EnableInClassList("current", n == sceneJob.LatestStage);
                    sceneTracker.Add(step);
                }
                if (sceneJob.Mode != "atelier") sceneTracker.style.display = DisplayStyle.None;
                sceneStagesShown = sceneJob.LatestStage;
            }
            sceneProgress.value = (float)sceneJob.Progress * 100; sceneProgress.title = Mathf.RoundToInt((float)sceneJob.Progress * 100) + "%";
            var elapsed = DateTime.Now - sceneJob.Started; sceneElapsed.text = $"{(int)elapsed.TotalMinutes} min {elapsed.Seconds:00} s";
            for (; sceneLogShown < sceneJob.Log.Count; sceneLogShown++) sceneLog.Add(Label(sceneJob.Log[sceneLogShown], "scene-log-line"));
            if (sceneLog.childCount > SceneJob.MaxLog) sceneLog.RemoveAt(0);
            sceneLog.schedule.Execute(() => sceneLog.scrollOffset = new Vector2(0, float.MaxValue));
        }

        void RenderSceneResult()
        {
            sceneElapsed = null;
            if (sceneJob.Succeeded)
            {
                dashboard.Add(Label(sceneJob.Title ?? "Scene ready", "card-title"));
                if (!string.IsNullOrEmpty(sceneJob.Summary)) dashboard.Add(Label(sceneJob.Summary, "hero-description"));
                var preview = sceneJob.PreviewPath;
                if (preview != null && File.Exists(preview))
                {
                    var texture = new Texture2D(2, 2);
                    if (texture.LoadImage(File.ReadAllBytes(preview))) { if (sceneShotTexture != null) Destroy(sceneShotTexture); sceneShotTexture = texture; var image = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit }; image.AddToClassList("scene-shot"); dashboard.Add(image); }
                    else Destroy(texture);
                }
                var actions = Box("actions"); dashboard.Add(actions);
                bool found = !string.IsNullOrEmpty(sceneJob.StudioFolder) && File.Exists(Path.Combine(sceneJob.StudioFolder, "project.json"));
                var open = Button("Open and watch it build  ↗", () => OpenGenerated(sceneJob.StudioFolder), "primary");
                open.SetEnabled(found); actions.Add(open);
                actions.Add(Button("New photo", ResetPhotoScene));
                if (!found) dashboard.Add(Label("The project folder was not found: " + sceneJob.StudioFolder, "muted"));
            }
            else
            {
                dashboard.Add(Label("The scene could not be generated", "card-title"));
                dashboard.Add(Label(sceneJob.Error ?? "Unknown error.", "hero-description"));
                var log = new ScrollView(); log.AddToClassList("scene-log"); dashboard.Add(log);
                foreach (var line in sceneJob.Log.Skip(Math.Max(0, sceneJob.Log.Count - 40))) log.Add(Label(line, "scene-log-line"));
                var actions = Box("actions"); dashboard.Add(actions);
                actions.Add(Button("Try again", ResetPhotoScene, "primary"));
            }
        }

        // A new layer render: the previous one stays underneath while the new one fades in and slowly drifts closer.
        void ShowSceneShot(Texture2D texture)
        {
            if (sceneShotPrevious != null && sceneShotPrevious != scenePhotoTexture) Destroy(sceneShotPrevious);
            sceneShotPrevious = sceneShotTexture; sceneShotTexture = texture;
            sceneShotBack.image = sceneShot.image;
            sceneShot.RemoveFromClassList("animated");
            sceneShot.style.opacity = 0; sceneShot.style.scale = new Scale(Vector3.one);
            sceneShot.image = texture;
            sceneShot.schedule.Execute(() =>
            {
                sceneShot.AddToClassList("animated");
                sceneShot.style.opacity = 1; sceneShot.style.scale = new Scale(new Vector3(1.05f, 1.05f, 1));
            }).StartingIn(40);
        }

        // "I · BİÇİM": the stage banner slides in, holds and fades, as in the web studio.
        void ShowBanner(VisualElement banner, Label number, Label name, int index)
        {
            if (banner == null || index < 0 || index >= SceneForge.Stages.Length) return;
            number.text = SceneForge.Stages[index].Number; name.text = SceneForge.Stages[index].Name;
            banner.RemoveFromClassList("in"); banner.RemoveFromClassList("out");
            banner.schedule.Execute(() => banner.AddToClassList("in")).StartingIn(40);
            banner.schedule.Execute(() => banner.AddToClassList("out")).StartingIn(2600);
        }

        // Claude's sentence for the layer appears letter by letter.
        void TypeVoice(string text)
        {
            if (sceneVoice == null || text == sceneVoiceFull) return;
            sceneVoiceFull = text; sceneVoiceShown = 0; sceneVoice.text = "";
            sceneTypewriter?.Pause();
            sceneTypewriter = sceneVoice.schedule.Execute(() =>
            {
                if (sceneVoiceShown >= sceneVoiceFull.Length) { sceneTypewriter?.Pause(); return; }
                sceneVoiceShown = Math.Min(sceneVoiceFull.Length, sceneVoiceShown + 2);
                sceneVoice.text = sceneVoiceFull.Substring(0, sceneVoiceShown);
            }).Every(30);
        }

        // Opens the generated project and builds it in front of the viewer in seven layers.
        async void OpenGenerated(string folder)
        {
            TrainingProject saved;
            try { saved = ProjectStore.Open(folder); }
            catch (Exception error) { ShowNotice("Could not open the scene", error.Message); return; }
            sceneOpen = false;
            var voices = sceneJob?.Stages.Values.ToDictionary(s => s.Number - 1, s => s.Voice) ?? new System.Collections.Generic.Dictionary<int, string>();
            await Open(saved, LocalPaths.Resolve(folder, saved.modelFile), folder);
            if (environment == null || !ReferenceEquals(project, saved) || destroyed) return;
            PlayForge(voices);
        }

        void PlayForge(System.Collections.Generic.IDictionary<int, string> voices)
        {
            StopForge();
            forgeOverlay = Box("forge-overlay"); forgeOverlay.pickingMode = PickingMode.Ignore;
            var banner = Box("scene-banner"); banner.AddToClassList("forge-banner"); banner.pickingMode = PickingMode.Ignore;
            forgeNumber = Label("", "scene-banner-number"); forgeName = Label("", "scene-banner-name");
            banner.Add(forgeNumber); banner.Add(forgeName); forgeOverlay.Add(banner);
            forgeVoice = Label("", "forge-voice"); forgeVoice.pickingMode = PickingMode.Ignore; forgeOverlay.Add(forgeVoice);
            var skip = Button("Skip  ▸▸", () => forge?.Skip(), "forge-skip"); skip.pickingMode = PickingMode.Position; forgeOverlay.Add(skip);
            stage.Add(forgeOverlay);
            Message("Building the scene layer by layer…");
            forge = SceneForge.Play(environment.Root, navigation, project.overview, index =>
            {
                ShowBanner(banner, forgeNumber, forgeName, index);
                forgeVoice.text = voices != null && voices.TryGetValue(index, out var line) ? line : "";
            }, () =>
            {
                forge = null; forgeOverlay?.RemoveFromHierarchy(); forgeOverlay = null;
                Message("Scene ready · " + project?.title);
            });
        }

        void StopForge()
        {
            if (forge != null) { var running = forge; forge = null; Destroy(running); }
            forgeOverlay?.RemoveFromHierarchy(); forgeOverlay = null;
        }

        void ResetPhotoScene() { sceneJob = null; sceneEngineStatus = null; RenderPhotoScene(); }

        // Developer aid: "WorkplaceStudio.exe --scene-tour <shots> <project folder> <stage renders folder>" plays a
        // finished Atelier job through the photo screen (layer renders 1.jpg..7.jpg arrive as engine events), opens
        // the project with the seven-layer reveal and saves screenshots, without running Claude or Blender.
        void StartSceneTourIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--scene-tour");
            if (index >= 0 && index + 3 < args.Length) StartCoroutine(SceneTour(Path.GetFullPath(args[index + 1]), args[index + 2], args[index + 3]));
        }

        System.Collections.IEnumerator SceneTour(string shots, string projectFolder, string stagesFolder)
        {
            Directory.CreateDirectory(shots);
            System.Collections.IEnumerator Wait(float seconds, Func<bool> until = null)
            {
                float end = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < end && (until == null || !until())) yield return null;
            }
            System.Collections.IEnumerator Shot(string name)
            {
                yield return Wait(.2f);
                ScreenCapture.CaptureScreenshot(Path.Combine(shots, name + ".png"));
                yield return null; yield return null;
            }
            yield return Wait(2f);
            yield return Shot("01-dashboard");
            ShowPhotoScene(); yield return Wait(.6f);
            yield return Shot("02-form");
            sceneJob = new SceneJob { Mode = "atelier" }; sceneOpen = true;
            scenePump ??= root.schedule.Execute(PumpPhotoScene).Every(250);
            RenderPhotoScene();
            for (int n = 1; n <= 7; n++)
            {
                var shot = new JObject { ["type"] = "stage_shot", ["stage"] = n, ["name"] = StageLabels[n - 1].ToLowerInvariant(), ["redo"] = false, ["seconds"] = 20 + n,
                    ["voice"] = "Katman " + n + ": " + SceneForge.Stages[n - 1].Name.ToLowerInvariant() + " oturuyor, sahne bir adım daha belirginleşiyor.",
                    ["path"] = Path.Combine(stagesFolder, n + ".jpg") };
                sceneLines.Enqueue(new JObject { ["type"] = "log", ["tag"] = "BLENDER", ["text"] = "Katman " + n + " hazır" }.ToString(Newtonsoft.Json.Formatting.None));
                sceneLines.Enqueue(new JObject { ["type"] = "progress", ["value"] = .06 + .11 * n }.ToString(Newtonsoft.Json.Formatting.None));
                sceneLines.Enqueue(shot.ToString(Newtonsoft.Json.Formatting.None));
                yield return Wait(n == 1 ? .5f : 1.6f);
                if (n == 1 || n == 4) yield return Shot($"03-stage-{n}-fading");
                if (n == 4) { yield return Wait(1.2f); yield return Shot("03-stage-4-settled"); }
            }
            sceneLines.Enqueue(new JObject { ["type"] = "result", ["title"] = "Tour scene", ["summary"] = "Opened from " + projectFolder,
                ["studio_dir"] = projectFolder, ["preview_path"] = Path.Combine(stagesFolder, "7.jpg") }.ToString(Newtonsoft.Json.Formatting.None));
            sceneExit.Enqueue(0);
            yield return Wait(1f);
            yield return Shot("04-result");
            OpenGenerated(projectFolder);
            yield return Wait(60f, () => forge != null);
            float start = Time.realtimeSinceStartup;
            foreach (var at in new[] { 2.2f, 6f, 9.5f, 13f, 17f, 21f, 26f })
            {
                yield return Wait(at - (Time.realtimeSinceStartup - start));
                yield return Shot($"05-forge-{at:00.0}s");
            }
            yield return Wait(20f, () => forge == null);
            yield return Wait(1f);
            yield return Shot("06-ready");
            Application.Quit();
        }

        void StopPhotoScene()
        {
            KillSceneProcess();
            if (sceneJob != null) { sceneJob.Error = "Stopped. Nothing was saved."; sceneJob.Exited(-1); }
            if (sceneOpen) RenderPhotoScene();
        }

        void KillSceneProcess()
        {
            var process = sceneProcess; if (process == null) return;
            try
            {
                // The engine runs Claude Code and Blender as its own children: end the whole tree.
                if (!process.HasExited)
                    using (var kill = Process.Start(new ProcessStartInfo("taskkill", $"/PID {process.Id} /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                        kill?.WaitForExit(5000);
            }
            catch (Exception) { try { process.Kill(); } catch (Exception) { } }
            FinishSceneProcess();
        }

        void FinishSceneProcess()
        {
            try { sceneProcess?.Dispose(); } catch (Exception) { }
            sceneProcess = null;
            if (sceneRequestFile != null) { try { File.Delete(sceneRequestFile); } catch (Exception) { } sceneRequestFile = null; }
        }

        void ClosePhotoScene()
        {
            KillSceneProcess();
            scenePump?.Pause(); scenePump = null;
            StopForge();
            if (scenePhotoTexture != null) Destroy(scenePhotoTexture);
            if (sceneShotTexture != null) Destroy(sceneShotTexture);
            if (sceneShotPrevious != null) Destroy(sceneShotPrevious);
        }
    }
}
