using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
        static readonly string[] StageLabels = SceneEngine.StageNames;

        Process sceneProcess;
        SceneJob sceneJob;
        readonly ConcurrentQueue<string> sceneLines = new ConcurrentQueue<string>();
        readonly ConcurrentQueue<int> sceneExit = new ConcurrentQueue<int>();
        IVisualElementScheduledItem scenePump;
        string scenePhoto, sceneRequest = "", sceneRequestFile, sceneJobRoot;
        bool sceneOpen;
        // What the finished job leaves in the project's source/ folder: filled in when it starts, completed at the end.
        SceneJobSources sceneSources;
        Texture2D scenePhotoTexture, sceneShotTexture;
        string sceneShotShown;
        // Elements of the running view that change while the job runs.
        Image sceneShot, sceneShotBack; Label sceneVoice, sceneStageName, sceneElapsed, sceneBannerNumber, sceneBannerName; ProgressBar sceneProgress; ScrollView sceneLog;
        VisualElement sceneTracker, sceneBanner; int sceneLogShown, sceneStagesShown = -1, sceneBannerStage = -1;
        Texture2D sceneShotPrevious;
        string sceneVoiceFull = ""; int sceneVoiceShown; IVisualElementScheduledItem sceneTypewriter;
        // The 3D reveal of a finished scene.
        SceneForge forge; VisualElement forgeOverlay; Label forgeNumber, forgeName, forgeVoice;
        // The engine's status check (python -m web.engine status), run once per engine folder; written from a worker
        // thread and read by the screens.
        volatile bool engineChecking, engineChecked, atelierReady;
        volatile string engineCheckedRoot, engineAi;
        // The status check's process while it runs; leaving play mode or quitting stops it, so its thread never waits.
        volatile Process engineStatusProcess;
        // Work a worker thread hands back to the main thread (LateUpdate runs it).
        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly List<Action> engineWaiting = new List<Action>();
        CreateWindow create;
        ReviseWindow revise;
        // The job screen's heading while the job runs ("Revising Ward"); null for a new scene from a photo.
        string sceneHeading;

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

        // Create, or the job screen while a scene is being built. The circle opens from `from` (its centre).
        public void ShowCreate(VisualElement from)
        {
            if (practiceLoading != null || entering != null || destroyed) return;
            if (JobRunning) { ShowPhotoScene(); return; }
            OpenCreate(from?.panel != null ? from.worldBound.center : root.worldBound.center);
        }

        void OpenCreate(Vector2 origin)
        {
            if (create == null) { create = new CreateWindow(this); shell.Windows.Add(create); }
            navigation.ReleasePointer();
            create.Open(origin);
        }

        // A photo dropped onto the window goes to Create while it is open.
        void FilesDropped(string[] files)
        {
            if (files == null) return;
            if (revise != null && revise.IsOpen)
            {
                foreach (var file in files) revise.AddPhoto(file);
                return;
            }
            if (create == null || !create.IsOpen) return;
            var photo = files.FirstOrDefault(f => new[] { ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(f).ToLowerInvariant())) ?? files.FirstOrDefault();
            if (photo != null) create.UsePhoto(photo);
        }

        public string EngineRoot => SceneEngineRoot();

        // Starts the status check for the engine found now, unless it ran for that folder already.
        public void CheckEngine() => CheckEngine(false, null);

        public void RefreshEngine(Action done) => CheckEngine(true, done);

        void CheckEngine(bool again, Action done)
        {
            var root = TestEngineReady ? null : SceneEngineRoot();
            if (root == null || (!again && engineChecked && engineCheckedRoot == root)) { if (done != null) mainThread.Enqueue(done); return; }
            lock (engineWaiting) { if (done != null) engineWaiting.Add(done); }
            if (engineChecking) return;
            engineChecking = true; engineChecked = false; atelierReady = false;
            var info = new ProcessStartInfo(SceneEngine.Python(root), "-m web.engine status")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
            };
            System.Threading.Tasks.Task.Run(() =>
            {
                bool ready = false; string ai = null;
                try
                {
                    using var process = new Process { StartInfo = info };
                    var output = new StringBuilder();
                    process.OutputDataReceived += (_, line) => { if (line.Data != null) lock (output) output.AppendLine(line.Data); };
                    process.ErrorDataReceived += (_, __) => { };
                    process.Start(); engineStatusProcess = process;
                    process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    if (process.WaitForExit(30000)) process.WaitForExit();
                    else try { process.Kill(); } catch (Exception) { }
                    string text; lock (output) text = output.ToString();
                    var status = JObject.Parse(text.Trim().Split('\n').Last());
                    ready = (string)status["atelier"]?["state"] == "ready";
                    if ((string)status["ai"] == "ready") ai = (string)status["model"];
                }
                catch (Exception) { }
                finally { engineStatusProcess = null; }
                atelierReady = ready; engineAi = ai; engineCheckedRoot = root; engineChecked = true; engineChecking = false;
                lock (engineWaiting) { foreach (var waiting in engineWaiting) mainThread.Enqueue(waiting); engineWaiting.Clear(); }
                // Rebuild and Revise wait on this check: the scenes' buttons follow it.
                mainThread.Enqueue(() => { if (!destroyed) home?.Library.UpdateActions(); });
            });
        }

        // "Locate scene engine…": the picked web/engine.py's folder is kept when it holds an engine.
        public bool LocateEngine()
        {
            navigation.ReleasePointer();
            try
            {
                var file = WindowsFileDialog.OpenSceneEngine(); if (file == null) return false;
                var picked = SceneEngine.RootFromEngineFile(file);
                if (!SceneEngine.IsEngine(picked)) { ShowNotice("Not a scene engine", "The folder needs web/engine.py and .venv\\Scripts\\python.exe."); return false; }
                SaveSceneEngineRoot(picked);
                CheckEngine();
                return true;
            }
            catch (Exception error) { ShowNotice("Could not use this folder", error.Message); return false; }
        }

        public string PickPhoto()
        {
            navigation.ReleasePointer();
            try { return WindowsFileDialog.OpenPhoto(); }
            catch (Exception error) { ShowNotice("Could not open the file picker", error.Message); return null; }
        }

        bool IStudioHost.ImportModel() => ImportModel();
        public bool OpenProjectFolder() => OpenProject();

        // Create's Start: the engine builds a scene from the photo; the job screen follows it. Past the unsaved
        // changes warning when a scene is open.
        public void StartPhotoJob(string photo, string request, bool atelier)
        {
            if (JobRunning || string.IsNullOrEmpty(photo)) return;
            GuardChanges(() => { sceneHeading = null; StartFromPhoto(photo, request, atelier, "", null, 1); });
        }

        // Revise opens over the library from the scene's Revise button; one window per scene, made again each time.
        public void ShowRevise(SceneEntry scene, VisualElement from)
        {
            if (scene?.Folder == null || practiceLoading != null || entering != null || destroyed) return;
            if (JobRunning) { ShowPhotoScene(); return; }
            if (revise != null)
            {
                if (revise.IsOpen) return;
                revise.Dispose(); revise.RemoveFromHierarchy();
            }
            revise = new ReviseWindow(this, scene);
            shell.Windows.Add(revise);
            navigation.ReleasePointer();
            revise.Open(from?.panel != null ? from.worldBound.center : root.worldBound.center);
        }

        // The engine's revise command (an Atelier job): the scene's folder, the request and the new photos, into a new
        // version that remembers which scene it came from and keeps every photo the scene has now.
        public void StartRevision(SceneEntry scene, string request, IReadOnlyList<string> photos)
        {
            photos = photos ?? new string[0];
            if (JobRunning || scene?.Folder == null || !SceneEngine.CanRevise(request, photos.Count) || photos.Count > SceneEngine.MaxRevisePhotos) return;
            var title = SceneVersions.Next(scene.Title, scenes?.Select(s => s.Title) ?? Enumerable.Empty<string>());
            GuardChanges(() =>
            {
                try
                {
                    sceneRequestFile = Path.Combine(Path.GetTempPath(), "workplace-scene-request-" + Guid.NewGuid().ToString("N") + ".txt");
                    File.WriteAllText(sceneRequestFile, request ?? "", new UTF8Encoding(false));
                }
                catch (Exception error) { ShowNotice("Could not start the scene engine", error.Message); return; }
                var source = SceneSource.Photo(scene.Folder) ?? photos.FirstOrDefault();
                scenePhoto = source; sceneRequest = request ?? "";
                if (scenePhotoTexture != null) Destroy(scenePhotoTexture);
                scenePhotoTexture = source != null ? ThumbnailCapture.Load(source, 1600, 1600) : null;
                sceneSources = new SceneJobSources
                {
                    Mode = "atelier", Request = sceneRequest, DerivedFrom = scene.ProjectId, Version = SceneVersions.VersionOf(title),
                    Photos = SceneSource.Photos(scene.Folder).Concat(photos).ToList()
                };
                sceneHeading = "Revising " + scene.Title;
                if (!StartSceneProcess(SceneEngine.ReviseArguments(scene.Folder, sceneRequestFile, photos, title), new SceneJob { Mode = "atelier" })) return;
                revise?.Close();
                OpenJobScreen();
            });
        }

        // Rebuild: the same photo, request and mode as the scene was made with (its kind when build.json is missing),
        // saved as a new scene titled "… · rebuilt" that remembers which scene it came from.
        public void StartRebuild(SceneEntry scene)
        {
            var photo = scene?.Folder != null ? SceneSource.Photo(scene.Folder) : null;
            if (JobRunning || photo == null) return;
            var record = SceneSource.Read(scene.Folder);
            bool atelier = record?.mode != null ? record.mode == "atelier" : scene.Kind == SceneKind.Atelier;
            var title = SceneVersions.Rebuilt(scene.Title, scenes?.Select(s => s.Title) ?? Enumerable.Empty<string>());
            GuardChanges(() => { sceneHeading = "Rebuilding " + scene.Title; StartFromPhoto(photo, record?.request ?? "", atelier, title, scene.ProjectId, 1); });
        }

        void StartFromPhoto(string photo, string request, bool atelier, string title, string derivedFrom, int version)
        {
            try
            {
                sceneRequestFile = Path.Combine(Path.GetTempPath(), "workplace-scene-request-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(sceneRequestFile, request ?? "", new UTF8Encoding(false));
            }
            catch (Exception error) { ShowNotice("Could not start the scene engine", error.Message); return; }
            scenePhoto = photo; sceneRequest = request ?? "";
            if (scenePhotoTexture != null) Destroy(scenePhotoTexture);
            scenePhotoTexture = ThumbnailCapture.Load(photo, 1600, 1600);
            sceneSources = new SceneJobSources
            {
                Mode = atelier ? "atelier" : "fast", Request = sceneRequest, Photos = new[] { photo }, DerivedFrom = derivedFrom, Version = version
            };
            if (!StartSceneProcess(SceneEngine.Arguments(photo, sceneRequestFile, atelier, title ?? ""), new SceneJob { Mode = atelier ? "atelier" : "fast" })) return;
            create?.Close();
            OpenJobScreen();
        }

        // Runs the engine with these arguments and follows its events in `job`; false (with a notice) when it cannot
        // start. Revise and Rebuild start through here too.
        bool StartSceneProcess(string arguments, SceneJob job)
        {
            if (sceneProcess != null || job == null) return false;
            var engineRoot = SceneEngineRoot();
            if (engineRoot == null) { ShowNotice("Could not start the scene engine", CreateWindow.NoEngine); return false; }
            try
            {
                var info = new ProcessStartInfo(SceneEngine.Python(engineRoot), arguments)
                {
                    WorkingDirectory = engineRoot, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                info.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
                sceneJob = job; sceneJobRoot = engineRoot;
                while (sceneLines.TryDequeue(out _)) { }
                while (sceneExit.TryDequeue(out _)) { }
                var process = new Process { StartInfo = info, EnableRaisingEvents = true };
                process.OutputDataReceived += (_, line) => { if (line.Data != null) sceneLines.Enqueue(line.Data); };
                process.ErrorDataReceived += (_, __) => { }; // Blender and model logs: not shown, the events carry what matters
                process.Exited += (_, __) => { try { sceneExit.Enqueue(process.ExitCode); } catch (Exception) { sceneExit.Enqueue(-1); } };
                process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                sceneProcess = process;
                scenePump ??= root.schedule.Execute(PumpPhotoScene).Every(250);
                return true;
            }
            catch (Exception error)
            {
                sceneJob = null; sceneProcess = null; FinishSceneProcess();
                ShowNotice("Could not start the scene engine", error.Message);
                return false;
            }
        }

        // The job screen (while a job runs or after it ended) covers the window; the scene behind the home screen
        // stays loaded and waits. Without a job, Create opens instead.
        void ShowPhotoScene()
        {
            if (practiceLoading != null) return;
            if (sceneJob == null) { ShowCreate(null); return; }
            GuardChanges(OpenJobScreen);
        }

        void OpenJobScreen()
        {
            ShowHome();
            home.Hide(true);
            workspace.style.display = DisplayStyle.None; dashboard.style.display = DisplayStyle.Flex;
            navigation.View.enabled = false; root.style.backgroundColor = StudioTheme.Page;
            sceneOpen = true; RenderPhotoScene();
        }

        void LeavePhotoScene() { sceneOpen = false; ShowHome(); }

        void RenderPhotoScene()
        {
            dashboard.Clear(); sceneShot = null; sceneLogShown = 0; sceneStagesShown = -1; sceneShotShown = null;
            if (sceneJob == null) { LeavePhotoScene(); return; }
            var top = Box("actions"); top.Add(Button("← Home", LeavePhotoScene)); dashboard.Add(top);
            var title = Label(sceneJob.Finished ? (sceneJob.Succeeded ? "Your scene is ready" : "The scene could not be made") : sceneHeading ?? "Building a scene from your photo", "hero-title");
            StudioTheme.ApplyDisplay(title); dashboard.Add(title);
            if (!sceneJob.Finished) RenderSceneRunning();
            else RenderSceneResult();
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
                if (sceneJob.Succeeded)
                {
                    SaveJobSources();
                    create?.ClearPhoto();
                    RefreshScenes();
                    Message("Scene ready: " + sceneJob.Title);
                }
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

        // The photo, the request, the layer shots and the Blender script go into the project's source/ folder, so the
        // scene can show how it was built and be revised later. The project opens without them.
        void SaveJobSources()
        {
            if (sceneJob?.Succeeded != true || string.IsNullOrEmpty(sceneJob.StudioFolder) || sceneSources == null) return;
            try
            {
                sceneSources.Mode = sceneJob.Mode ?? sceneSources.Mode;
                sceneSources.JobId = sceneJob.JobId;
                sceneSources.Stages = sceneJob.Stages.Values.ToList();
                sceneSources.JobFolder = sceneJob.JobFolder ?? (sceneJob.JobId != null && sceneJobRoot != null
                    ? Path.Combine(sceneJobRoot, "output", "_atelier", sceneJob.JobId) : null);
                SceneSource.SaveFromJob(sceneJob.StudioFolder, sceneSources);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is NotSupportedException)
            {
                UnityEngine.Debug.LogWarning("Could not keep how the scene was made: " + error.Message);
            }
        }

        // The new scene from the library, entered with its build played (Settings "Play the build when a new scene
        // opens"); a project outside the library opens as before.
        void OpenNewScene()
        {
            var folder = sceneJob?.StudioFolder;
            if (string.IsNullOrEmpty(folder)) return;
            var entry = scenes.FirstOrDefault(s => s.IsUserScene && SceneKeys.Same(s.Key, SceneKeys.Folder(folder)));
            sceneOpen = false;
            if (entry != null) Forget(EnterScene(entry, settings.playBuild ? EnterMode.WatchBuild : EnterMode.Open));
            else OpenGenerated(folder);
        }

        void RenderSceneResult()
        {
            sceneElapsed = null;
            if (sceneJob.Succeeded)
            {
                dashboard.Add(Label(sceneJob.Title ?? "Scene ready", "card-title"));
                if (!string.IsNullOrEmpty(sceneJob.Summary)) dashboard.Add(Label(sceneJob.Summary, "hero-description"));
                if (sceneJob.Dropped.Count > 0) dashboard.Add(Label("Points removed with their objects: " + string.Join(", ", sceneJob.Dropped) + ".", "hero-description"));
                var preview = sceneJob.PreviewPath;
                if (preview != null && File.Exists(preview))
                {
                    var texture = new Texture2D(2, 2);
                    if (texture.LoadImage(File.ReadAllBytes(preview))) { if (sceneShotTexture != null) Destroy(sceneShotTexture); sceneShotTexture = texture; var image = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit }; image.AddToClassList("scene-shot"); dashboard.Add(image); }
                    else Destroy(texture);
                }
                var actions = Box("actions"); dashboard.Add(actions);
                bool found = !string.IsNullOrEmpty(sceneJob.StudioFolder) && File.Exists(Path.Combine(sceneJob.StudioFolder, "project.json"));
                var open = Button(settings.playBuild ? "Open and watch it build" : "Open the scene", OpenNewScene, "primary");
                open.SetEnabled(found); actions.Add(open);
                Button another = null;
                another = Button("New photo", () => ResetPhotoScene(another));
                actions.Add(another);
                if (!found) dashboard.Add(Label("The project folder was not found: " + sceneJob.StudioFolder, "muted"));
            }
            else
            {
                dashboard.Add(Label(sceneJob.Error ?? "Unknown error.", "hero-description"));
                var log = new ScrollView(); log.AddToClassList("scene-log"); dashboard.Add(log);
                foreach (var line in sceneJob.Log.Skip(Math.Max(0, sceneJob.Log.Count - 40))) log.Add(Label(line, "scene-log-line"));
                var actions = Box("actions"); dashboard.Add(actions);
                Button again = null;
                again = Button("Try again", () => ResetPhotoScene(again), "primary");
                actions.Add(again);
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

        // "I · FORM": the stage banner slides in, holds and fades, as in the web studio.
        void ShowBanner(VisualElement banner, Label number, Label name, int index)
        {
            if (banner == null || index < 0 || index >= SceneForge.Stages.Length || index >= SceneEngine.StageNames.Length) return;
            number.text = SceneForge.Stages[index].Number; name.text = SceneEngine.StageNames[index].ToUpperInvariant();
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
            Status("Building the scene layer by layer…");
            forge = SceneForge.Play(environment.Root, navigation, project.overview, index =>
            {
                ShowBanner(banner, forgeNumber, forgeName, index);
                forgeVoice.text = voices != null && voices.TryGetValue(index, out var line) ? line : "";
            }, () =>
            {
                forge = null; forgeOverlay?.RemoveFromHierarchy(); forgeOverlay = null;
                Message("Scene ready · " + project?.title);
            });
            // The control bar and the labels leave the moment the build starts.
            UpdateScenePreview();
        }

        void StopForge()
        {
            if (forge != null) { var running = forge; forge = null; Destroy(running); }
            forgeOverlay?.RemoveFromHierarchy(); forgeOverlay = null;
        }

        // New photo / Try again: home, with Create opening from the button (it keeps the photo after a failure).
        void ResetPhotoScene(VisualElement from)
        {
            var origin = from?.panel != null ? from.worldBound.center : root.worldBound.center;
            sceneJob = null; sceneSources = null;
            LeavePhotoScene();
            OpenCreate(origin);
        }

        // Developer aid: "Dryrun.exe --scene-tour <shots> <project folder> <stage renders folder>" plays a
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
            ShowCreate(null); yield return Wait(1.2f);
            yield return Shot("02-create");
            create?.Close(true);
            sceneJob = new SceneJob { Mode = "atelier" };
            scenePump ??= root.schedule.Execute(PumpPhotoScene).Every(250);
            OpenJobScreen();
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
            try { var status = engineStatusProcess; if (status != null && !status.HasExited) status.Kill(); }
            catch (Exception) { }
            create?.Dispose();
            revise?.Dispose();
            settingsWindow?.Dispose();
            scenePump?.Pause(); scenePump = null;
            StopForge();
            if (scenePhotoTexture != null) Destroy(scenePhotoTexture);
            if (sceneShotTexture != null) Destroy(sceneShotTexture);
            if (sceneShotPrevious != null) Destroy(sceneShotPrevious);
        }
    }
}
