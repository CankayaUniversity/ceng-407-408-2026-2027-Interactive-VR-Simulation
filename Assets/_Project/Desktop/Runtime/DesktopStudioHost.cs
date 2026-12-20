using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // The home screen's side of Studio (spec "Ana sayfa"): the scene library, the scene behind the home screen and
    // entering a scene. `project` is set only while a scene is open in the workspace; on the home screen the loaded
    // scene is only the backdrop (`loadedProject`), so the training paths, which all start from `project`, stay idle.
    public sealed partial class DesktopBootstrap : IStudioHost
    {
        StudioSettings settings = new StudioSettings();
        RecentScenes recent = new RecentScenes();
        List<SceneEntry> scenes = new List<SceneEntry>();
        HomeScreen home;
        SettingsWindow settingsWindow;
        // The project of the loaded scene, entered or not, and its library key (null for a model opened but not saved).
        TrainingProject loadedProject;
        string loadedKey;
        SceneEntry backdrop;
        // The scene load in progress: its key and whether the home screen asked for it (then going home lets it finish).
        Task<bool> loadTask;
        string loadKey, lastLoadError;
        bool loadForBackdrop;
        int backdropRevision, enterRevision;
        // The pin into a scene while it still covers the home screen.
        PinTransition entering;

        VisualElement IStudioHost.Root => root;
        DesktopNavigation IStudioHost.Navigation => navigation;
        StudioShell IStudioHost.Shell => shell;
        StudioSettings IStudioHost.Settings => settings;
        public IReadOnlyList<SceneEntry> Scenes => scenes;
        public RecentScenes Recent => recent;
        // Checked, AtelierReady, VideoTools and ClaudeReady come from the engine's status check (CheckEngine), for the folder found now. With
        // WORKPLACE_TEST_ENGINE=ready (tests) the engine counts as found and ready and no check runs.
        public EngineState Engine
        {
            get
            {
                if (TestEngineReady) return new EngineState { Found = true, Checked = true, AtelierReady = true, VideoTools = true, ClaudeReady = true, JobRunning = JobRunning, Root = SceneEngineRoot() };
                var found = SceneEngineRoot();
                bool checkedNow = found != null && engineChecked && engineCheckedRoot == found;
                return new EngineState { Found = found != null, Checked = checkedNow, AtelierReady = checkedNow && atelierReady,
                    VideoTools = checkedNow && videoTools, ClaudeReady = checkedNow && claudeReady, JobRunning = JobRunning, Root = found, AiDirector = checkedNow ? engineAi : null };
            }
        }

        static bool TestEngineReady => Environment.GetEnvironmentVariable("WORKPLACE_TEST_ENGINE") == "ready";

        public void ShowSettings(VisualElement from)
        {
            if (practiceLoading != null || entering != null || destroyed) return;
            if (settingsWindow == null) { settingsWindow = new SettingsWindow(this); shell.Windows.Add(settingsWindow); }
            navigation.ReleasePointer();
            settingsWindow.Open(from?.panel != null ? from.worldBound.center : root.worldBound.center);
        }

        public void SaveSettings()
        {
            try { settings.Save(StudioPaths.SettingsFile); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { ShowNotice("Could not save the settings", error.Message); }
            piko?.SetLanguage(PikoText.Parse(settings.pikoLanguage));
            piko?.ReloadKey();
            home?.ApplyMotion();
            root?.EnableInClassList("reduce-motion", settings.reduceMotion);
        }
        public SceneEntry Backdrop => backdrop;
        public TrainingProject BackdropProject => project == null && environment != null && !LoadRunning ? loadedProject : null;
        public bool JobRunning => sceneJob != null && !sceneJob.Finished;
        public SceneJob Job => sceneJob;
        bool LoadRunning => loadTask != null && !loadTask.IsCompleted;

        public void RefreshScenes()
        {
            var team = catalogue?.environments ?? new List<TrainingProject>();
            try { scenes = SceneLibrary.Build(team, ProjectsDirectory, recent, StudioPaths.Thumbnails); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                Debug.LogWarning("Could not read the saved scenes: " + error.Message);
                scenes = SceneLibrary.Build(team, null, recent, StudioPaths.Thumbnails);
            }
            FindOlderSources();
            RefreshHome();
        }

        // Scenes made before Studio kept source/ look for their photo and layers in the engine's job folders: each
        // once per session, off the main thread; when one is found the library is read again. Nothing found stays quiet.
        readonly HashSet<string> sourcesTried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool findingSources;

        void FindOlderSources()
        {
            var engine = TestEngineReady ? null : SceneEngineRoot();
            if (engine == null || findingSources || scenes == null) return;
            var folders = scenes.Where(s => s.IsUserScene && s.Problem == null && s.SourcePhoto == null && sourcesTried.Add(s.Folder))
                .Select(s => s.Folder).ToList();
            if (folders.Count == 0) return;
            findingSources = true;
            Task.Run(() =>
            {
                bool found = false;
                foreach (var folder in folders)
                {
                    try
                    {
                        var manifest = Path.Combine(folder, "project.json");
                        if (new FileInfo(manifest).Length > 2 * 1024 * 1024) continue;
                        var project = TrainingJson.Read<TrainingProject>(File.ReadAllText(manifest, System.Text.Encoding.UTF8));
                        if (SourceLocator.Backfill(folder, project, engine)) found = true;
                    }
                    catch (Exception) { }
                }
                mainThread.Enqueue(() =>
                {
                    findingSources = false;
                    if (destroyed) return;
                    if (found) RefreshScenes(); else FindOlderSources();
                });
            });
        }

        // Puts a scene behind the home screen without entering it; false when it cannot be opened (the previous
        // backdrop then stays).
        public async Task<bool> ShowBackdrop(SceneEntry scene)
        {
            if (scene == null || scene.Problem != null || project != null || destroyed) return false;
            if (environment != null && !LoadRunning && SceneKeys.Same(loadedKey, scene.Key))
            {
                backdrop = scene; CaptureThumbnailSoon(); RefreshHome();
                return true;
            }
            int revision = ++backdropRevision;
            home.ShowFog();
            bool shown = await StartLoad(scene, forBackdrop: true);
            if (destroyed || revision != backdropRevision) return false;
            if (shown) backdrop = scene;
            else if (environment == null) { Forget(LoadBackdrop()); return false; }
            else backdrop = scenes.FirstOrDefault(s => SceneKeys.Same(s.Key, loadedKey));
            if (project == null) { home.ClearFog(); RefreshHome(); }
            return shown;
        }

        public Vector3 PointWorldPosition(Hotspot spot) => environment != null ? HotspotWorldPosition(spot) : Coordinates.ToUnity(spot.position);

        public void Glide(Pose pose, float seconds, Action<DesktopMoveResult> done)
        {
            if (pose == null || destroyed) return;
            int request = ++navigationRevision;
            navigation.MoveTo(pose, result => { if (!destroyed && request == navigationRevision) done?.Invoke(result); },
                ignoreObstacles: true, seconds: seconds, ease: Easing.Camera);
        }

        public void AskPiko(SceneEntry scene, Hotspot spot) => Forget(AskAbout(scene, spot));

        // The scene behind the home screen opens where the tour left the camera, at the point, without going back to
        // the overview; the camera then turns to the point as when it is picked in the scene, and Piko is asked.
        async Task AskAbout(SceneEntry scene, Hotspot spot)
        {
            if (scene == null || spot == null || destroyed || practiceLoading != null || entering != null || scene.Problem != null) return;
            bool behind = project == null && environment != null && !LoadRunning && SceneKeys.Same(loadedKey, scene.Key);
            if (behind)
            {
                home.StopTour();
                enterRevision++;
                backdrop = scene;
                EnterWorkspace(keepView: true);
            }
            else await EnterScene(scene, EnterMode.Open);
            if (destroyed || project == null || !SceneKeys.Same(loadedKey, scene.Key)) return;
            var point = project.editor.hotspots.Find(s => s.id == spot.id);
            if (point == null) return;
            FocusHotspot(point.id);
            piko?.AskAbout(point.title);
        }

        // From the strip (and later the library): a scene that is already behind the home screen opens at once,
        // one that is still loading there is awaited, any other one loads first. With a picture to rise from, the pin
        // covers the home screen while the scene loads and the screens swap behind it once it is full; the home
        // screen holds a still of its old scene meanwhile, since loading hides that scene at once.
        public async Task EnterScene(SceneEntry scene, EnterMode mode, VisualElement from = null)
        {
            if (scene == null || destroyed || practiceLoading != null || entering != null) return;
            if (scene.Problem != null) { ShowNotice("This scene needs repair", scene.Problem); return; }
            home.StopTour();
            int revision = ++enterRevision;
            bool loadingIt = LoadRunning && SceneKeys.Same(loadKey, scene.Key);
            bool behind = environment != null && !LoadRunning && SceneKeys.Same(loadedKey, scene.Key);
            bool loaded = false, ready = false;
            PinTransition pin = null;
            if (from?.panel != null && home.Visible)
            {
                if (!loadingIt && !behind && environment != null && !LoadRunning) home.ShowStill(ThumbnailCapture.Still(navigation.View));
                // The scene behind the home screen: the camera glides back to the overview while the pin fills, so the
                // thumbnail in the pin meets the live scene in the same frame.
                else if (behind && loadedProject?.overview != null && !settings.reduceMotion) Glide(loadedProject.overview, PinTransition.Seconds, null);
                pin = entering = PinTransition.Play(root, from.worldBound, home.Picture(scene), scene.Title, () => loaded, Arrive, settings.reduceMotion);
            }
            else ShowLoading(scene.Title);
            if (loadingIt) ready = await loadTask;
            else if (behind) ready = true;
            else { backdropRevision++; ready = await StartLoad(scene, forBackdrop: false); }
            loaded = true;
            if (pin == null) Arrive();

            void Arrive()
            {
                if (entering == pin) entering = null;
                if (destroyed || revision != enterRevision) return;
                if (!ready) { OpenFailed(lastLoadError); return; }
                backdrop = scene;
                EnterWorkspace();
                if (mode == EnterMode.EditPoints) SetMode(true);
                else if (mode == EnterMode.WatchBuild) PlayForge(StageVoices(scene.Folder));
            }
        }

        public void GoHome(bool openLibrary)
        {
            if (practiceLoading != null) return;
            // Already home: nothing to leave, the library opens in place.
            if (openLibrary && project == null && home.Visible && entering == null) { home.Library.Open(); return; }
            GuardChanges(() => ShowHome(openLibrary));
        }

        // The top bar's Scenes: on the home screen it opens or closes the library; anywhere else it goes home (past the
        // unsaved changes warning) and opens it there.
        void ScenesLink()
        {
            if (project == null && home != null && home.Visible && entering == null) home.Library.Toggle();
            else GoHome(true);
        }

        public void ShowJobScreen() => ShowPhotoScene();

        public void Notice(string title, string text) => ShowNotice(title, text);

        void IStudioHost.Confirm(string title, string text, Action yes) => Confirm(title, text, yes);

        // The home screen. Coming back from a scene keeps it loaded behind the home screen, unless its changes were
        // discarded or it is not in the library (a model opened but not saved): then the backdrop loads again.
        void ShowHome(bool openLibrary = false)
        {
            // Before the scene is unloaded: the lesson's cabin lives under the aircraft node, outside the scene root.
            StopTraining();
            bool fromScene = project != null;
            entering?.Stop(); entering = null;
            sceneOpen = false; StopForge();
            ClearEquipmentPractice();
            ResetHotspotVideo(); ClearPendingVideos();
            enterRevision++;
            navigationRevision++; navigation.CancelMove(); navigation.Ready = false; navigation.ReleasePointer();
            // Entering another scene stops here; the backdrop's own load goes on under the fog.
            if (LoadRunning && !loadForBackdrop) { loading?.Cancel(); loadTask = null; loadKey = null; }
            if (fromScene && (dirty || loadedKey == null || !scenes.Any(s => SceneKeys.Same(s.Key, loadedKey) && s.Problem == null)))
                UnloadEnvironment();
            project = null; dirty = false; busy = LoadRunning; pins.Clear(); previousViews.Clear(); previewFocus = null;
            CloseDrawer(); ClearEquipmentUI(); markerLayer.Clear();
            // Out of the scene: the Studio bars come back and the control bar and the labels go.
            UpdatePreviewLayout();
            workspace.style.display = DisplayStyle.None; dashboard.style.display = DisplayStyle.None;
            root.style.backgroundColor = Color.clear;
            navigation.View.enabled = true; navigation.View.rect = new Rect(0, 0, 1, 1);
            piko?.SetProject(null);
            // Under the top bar and the windows: an iris window covers Piko too.
            piko?.Attach(shell.Home);
            bool ready = environment != null && !LoadRunning;
            if (ready)
            {
                environment.Root.SetActive(true);
                if (fromScene && loadedProject?.overview != null) navigation.Apply(loadedProject.overview);
                backdrop = scenes.FirstOrDefault(s => SceneKeys.Same(s.Key, loadedKey)) ?? backdrop;
            }
            home.Show(openLibrary);
            if (ready) home.RemoveFog();
            else
            {
                home.ShowFog();
                if (!LoadRunning) Forget(LoadBackdrop());
            }
        }

        // The opening: the most recent scene that still opens, else the nursing room, else any team scene. When none
        // opens, the fog parts to plain ground and no error is shown.
        async Task LoadBackdrop()
        {
            int revision = ++backdropRevision;
            var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                var choice = HomeBackdrop.Choose(recent, scenes.Where(s => s.Problem == null && !tried.Contains(s.Key)).ToList());
                if (choice == null) { backdrop = null; home.ClearFog(); return; }
                tried.Add(choice.Key);
                bool shown = await StartLoad(choice, forBackdrop: true);
                if (destroyed || revision != backdropRevision) return;
                if (shown) { backdrop = choice; RefreshHome(); home.ClearFog(); return; }
                Debug.LogWarning("Could not open " + choice.Title + " behind the home screen: " + lastLoadError);
            }
        }

        // Starts loading a scene in place of any other load. The previous scene stays loaded (hidden) until this one is
        // ready, and comes back if this one fails.
        Task<bool> StartLoad(SceneEntry scene, bool forBackdrop)
        {
            loading?.Cancel(); loading?.Dispose(); loading = new CancellationTokenSource();
            loadForBackdrop = forBackdrop; loadKey = scene.Key; lastLoadError = null;
            try
            {
                var (next, model, folder) = Resolve(scene);
                return loadTask = LoadEnvironment(next, model, folder, false, loading.Token);
            }
            catch (Exception error)
            {
                lastLoadError = error.Message; loadTask = null; loadKey = null;
                if (environment != null) environment.Root.SetActive(true);
                return Task.FromResult(false);
            }
        }

        (TrainingProject Project, string Model, string Folder) Resolve(SceneEntry scene)
        {
            if (scene.IsUserScene)
            {
                var saved = ProjectStore.Open(scene.Folder);
                return (saved, LocalPaths.Resolve(scene.Folder, saved.modelFile), scene.Folder);
            }
            var item = catalogue.environments.FirstOrDefault(e => e.environmentId == scene.EnvironmentId)
                ?? throw new InvalidDataException("This scene is not in the team catalogue.");
            return (TrainingJson.Clone(item), LocalPaths.Resolve(Application.streamingAssetsPath, "WorkplaceStudio/" + item.modelFile), null);
        }

        // A scene that is not loaded yet: the workspace waits on plain ground while the home screen fades away.
        void ShowLoading(string title)
        {
            home.Hide(false);
            dashboard.style.display = DisplayStyle.None; workspace.style.display = DisplayStyle.Flex;
            root.style.backgroundColor = StudioTheme.Page;
            titleLabel.text = title; SetRestingStatus("Loading environment…");
            navigation.ReleasePointer();
        }

        // Opens the loaded scene in the workspace, at its overview unless the camera should stay where it is, and
        // remembers it as the most recent one.
        void EnterWorkspace(bool keepView = false)
        {
            project = loadedProject;
            home.Hide(false);
            dashboard.style.display = DisplayStyle.None; workspace.style.display = DisplayStyle.Flex;
            environment.Root.SetActive(true);
            titleLabel.text = project.title;
            activeArea = selectedArea = selectedHotspot = null; previousViews.Clear(); editing = false; previewFocus = null;
            navigation.View.enabled = true; navigation.Spectator = project.navigationMode != "walking";
            navigation.ConfigureForEnvironment(project.environmentId, ContentPacks.WalkSpeed(environment));
            if (!keepView) navigation.Apply(project.overview);
            navigation.Ready = true; busy = false;
            BindEquipmentUI();
            root.style.backgroundColor = Color.clear;
            piko?.SetProject(project);
            piko?.Attach(stage);
            SetMode(false); SetRestingStatus(RestingStatus()); UpdateViewport();
            // The scene's name and the controls show for four seconds (Watch build hides them until it ends).
            sceneTitle.Show(project.title); ShowControls();
            if (loadedKey == null) return;
            recent.Touch(loadedKey, DateTime.UtcNow); SaveRecent();
            RefreshScenes();
        }

        void OpenFailed(string error)
        {
            if (string.IsNullOrEmpty(error)) error = "The scene could not be loaded.";
            Message("Could not open: " + error);
            ShowHome();
            ShowNotice("Could not open the scene", error);
        }

        void UnloadEnvironment()
        {
            StopTraining();
            CloseSession();
            environment?.Dispose(); environment = null;
            loadedProject = null; loadedKey = null; backdrop = null;
        }

        // Runs a task nobody waits for; a mistake in it still shows in the log.
        static async void Forget(Task task)
        {
            try { await task; }
            catch (Exception error) { Debug.LogException(error); }
        }

        // Not under the pin: the home screen is going, and rebuilding the strip could free the picture the pin shows.
        void RefreshHome()
        {
            if (home != null && home.Visible && entering == null) home.Refresh();
        }

        void SaveRecent()
        {
            try { recent.Save(StudioPaths.RecentFile); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { Debug.LogWarning("Could not save the recent scenes: " + error.Message); }
        }

        // The library key of a loaded project: its folder, or the team scene it came from. A model opened from disk
        // and not saved yet has none.
        string KeyFor(TrainingProject loaded, string folder, bool imported)
        {
            if (folder != null) return SceneKeys.Folder(folder);
            if (imported || loaded == null) return null;
            return catalogue.environments.Any(e => e.environmentId == loaded.environmentId) ? SceneKeys.Team(loaded.environmentId) : null;
        }

        // The strip's picture of a scene: taken from its overview two frames after it loads (and after a save), when
        // the picture is missing or older than the project file. The main camera is not touched.
        void CaptureThumbnailSoon()
        {
            var file = ThumbnailFile(loadedKey, loadedProject, projectDirectory);
            if (file == null || environment == null || loadedProject?.overview == null || !ThumbnailStale(file, projectDirectory)) return;
            StartCoroutine(CaptureThumbnail(environment, loadedProject.overview, file, projectDirectory));
        }

        IEnumerator CaptureThumbnail(LoadedScene scene, Pose overview, string file, string folder)
        {
            yield return null; yield return null;
            // The seven-layer reveal and the training rooms hide parts of the scene: wait for them to end.
            while (!destroyed && environment == scene && (forge != null || equipmentPractice != null || practiceLoading != null)) yield return null;
            if (destroyed || environment != scene || !scene.Root.activeInHierarchy) yield break;
            if (folder != null && !Directory.Exists(folder)) yield break;
            if (ThumbnailCapture.Capture(navigation.View, overview, file)) RefreshScenes();
        }

        static string ThumbnailFile(string key, TrainingProject loaded, string folder)
        {
            if (key == null || loaded == null) return null;
            if (folder != null) return Path.Combine(folder, "thumbnail.jpg");
            try { return StudioPaths.TeamThumbnail(loaded.environmentId); }
            catch (ArgumentException) { return null; }
        }

        static bool ThumbnailStale(string file, string folder)
        {
            try
            {
                if (!File.Exists(file)) return true;
                var manifest = folder != null ? Path.Combine(folder, "project.json") : null;
                if (ThumbnailCapture.IsSmall(file)) return true; // an old 640x400 picture is retaken at 1600x1000 so the Revise and Settings columns are sharp
                return manifest != null && File.Exists(manifest) && File.GetLastWriteTimeUtc(file) < File.GetLastWriteTimeUtc(manifest);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return false; }
        }

        // The voices of the seven layers, as the engine wrote them for this scene; team scenes have none.
        static Dictionary<int, string> StageVoices(string folder)
        {
            var voices = new Dictionary<int, string>();
            if (folder == null) return voices;
            foreach (var record in SceneSource.Read(folder)?.stages ?? new List<SceneStageRecord>())
                if (record != null && record.number >= 1) voices[record.number - 1] = record.voice;
            return voices;
        }
    }
}
