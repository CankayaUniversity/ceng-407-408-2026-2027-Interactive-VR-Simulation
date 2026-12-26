using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using WorkplaceStudio.Core;
using Pose = WorkplaceStudio.Core.Pose;

namespace WorkplaceStudio.Desktop
{
    // How a scene is entered: opened, opened with its seven-layer build played, or opened in the editor.
    public enum EnterMode { Open, WatchBuild, EditPoints, Choose }

    // What the Studio screens (home, library, windows) need from the app. DesktopBootstrap implements it
    // (DesktopStudioHost.cs), so the screens never reach into its fields.
    public interface IStudioHost
    {
        VisualElement Root { get; }
        DesktopNavigation Navigation { get; }
        StudioShell Shell { get; }
        StudioSettings Settings { get; }
        // The team scenes and the user's scenes, most recent first (SceneLibrary).
        IReadOnlyList<SceneEntry> Scenes { get; }
        void RefreshScenes();
        // The scenes opened most recently: the library forgets a deleted scene and remembers it again on Undo.
        RecentScenes Recent { get; }
        // What the scene engine allows now (SceneActions): whether it is on this computer and whether a job runs.
        EngineState Engine { get; }
        // The scene behind the home screen and its project; null while none is loaded.
        SceneEntry Backdrop { get; }
        TrainingProject BackdropProject { get; }
        // Loads a scene behind the home screen without entering it; false when it cannot be opened.
        Task<bool> ShowBackdrop(SceneEntry scene);
        Vector3 PointWorldPosition(Hotspot spot);
        // Glides the camera to a pose along the camera curve, through anything in the way. `done` comes only for the
        // latest move: a newer one, going home or entering a scene drops it.
        void Glide(Pose pose, float seconds, Action<DesktopMoveResult> done);
        // A point card's "Ask Piko about this": enters the scene, turns to the point and asks Piko about it.
        void AskPiko(SceneEntry scene, Hotspot spot);
        // Enters a scene. The pin rises from `from` (a picture on the home screen); without it the scene opens with a
        // plain fade.
        Task EnterScene(SceneEntry scene, EnterMode mode, VisualElement from = null);
        void GoHome(bool openLibrary);
        // The photo job running in the background, if any.
        bool JobRunning { get; }
        SceneJob Job { get; }
        string JobPhoto { get; }
        string JobHeading { get; }
        void ShowJobScreen();
        void StopPhotoJob();
        // Create opens as a circle from `from` (its centre); while a scene is being built it opens in the building view.
        void ShowCreate(VisualElement from);
        // The scene engine's folder (null when it is not on this computer); CheckEngine starts the engine's status check,
        // whose result shows in Engine (Checked, AtelierReady).
        string EngineRoot { get; }
        void CheckEngine();
        // Runs the status check again (Settings); `done` comes on the main thread when it has finished.
        void RefreshEngine(Action done);
        // Settings opens as a circle from `from`; SaveSettings writes Settings and applies them (Piko's language and
        // key, the home screen's motion).
        void ShowSettings(VisualElement from);
        void SaveSettings();
        // "Locate scene engine…": true when the picked folder holds an engine and was kept.
        bool LocateEngine();
        // The file pickers: null, false when nothing was chosen or it could not be opened (the user is told why).
        string PickPhoto();
        string PickVideo();
        bool ImportModel();
        bool OpenProjectFolder();
        void StartPhotoJob(string photo, string request, bool atelier);
        // Builds a captured room on this computer from one video (no source/ is kept; title is optional).
        void StartVideoJob(string video, string title, bool finish);
        // Builds the scene again from its source photo, request and mode as a new scene ("… · rebuilt"); the old one stays.
        void StartRebuild(SceneEntry scene);
        // Revise opens as a circle from `from`; StartRevision runs the engine's revise command into a new version
        // ("… · v2"), keeping the scene revised as it is.
        void ShowRevise(SceneEntry scene, VisualElement from);
        void StartRevision(SceneEntry scene, string request, IReadOnlyList<string> photos);
        void Notice(string title, string text);
        void Confirm(string title, string text, Action yes);
    }
}
