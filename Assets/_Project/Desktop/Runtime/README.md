# WorkplaceStudio.Desktop (Runtime)

## Overview
Unity runtime adapter layer of the Dryrun desktop application. It hosts the root `DesktopBootstrap` MonoBehaviour, local glTF/GLB scene loading and coordinate conversion, first-person and spectator navigation, UI Toolkit input gating, procedural/repaired medical equipment rigs and isolated practice rooms, procedural audio and displays, hotspot video playback (local `VideoPlayer` + external WebView2 YouTube host), the 3D Piko assistant portrait (Gemini chat + Windows TTS voice host), the Python scene-engine job bridge, and scripted HUD/scene screenshot tours.
Assembly `WorkplaceStudio.Desktop` (`WorkplaceStudio.Desktop.asmdef`) targets `Editor`, `WindowsStandalone64`, and `WindowsStandalone32`, and references `WorkplaceStudio.Core`, `glTFast`, `glTFast.Export`, and `Unity.InputSystem`.
This README covers the `.cs` files directly in `Assets/_Project/Desktop/Runtime/`. The `Studio/` subfolder (home screen, scene library, iris modals, point cards, thumbnail capture, and shell chrome) is documented separately in [Studio/README.md](Studio/README.md).

## Interface
Application host and `DesktopBootstrap` partials
- `DesktopBootstrap : MonoBehaviour, ITrainingActions` (`DesktopBootstrap.cs`): application entry point (`Awake`), `ReturnToOverview`, `OpenArea`, `ActivateHotspot`, `AddHotspotToLibrary` (on existing hotspots in `HotspotForm` when `LibraryExport.CanAdd` is true), global `Ctrl+N` shortcut (`LateUpdate` and root `KeyDownEvent` `OnRootKeyDown`) opening `CreateWindow` from `topbar-create` when no iris window or modal is open and no text field is focused, project save/open/import (`SaveProject`, `OpenSaved`, `OpenProject`, `ImportModel`), quit guard (`WantsToQuit`), and teardown (`OnDestroy`). When the stage is narrower than 420 px (the training editor's `Now | Draft` view at 900 px) it gets the `stage--narrow` class, which hides the equipment badge (`DesktopControls.uss`).
- `DesktopStudioHost.cs`: implements `IStudioHost` on `DesktopBootstrap` (`Scenes`, `Recent`, `Engine`, `ShowSettings`, `SaveSettings`, `Backdrop`, `BackdropProject`, `JobRunning`, `Job`, `JobPhoto`, `JobHeading`, `StopPhotoJob`, `Confirm`, `RefreshScenes`, `ShowBackdrop`, `PointWorldPosition`, `Glide`, `AskPiko`, `EnterScene`, `GoHome`, `ShowJobScreen`, `Notice`), background source backfill (`FindOlderSources`), and overview thumbnail capture (`CaptureThumbnailSoon`).
- `DesktopScenePreview.cs`: preview-mode chrome (`BuildScenePreview`, `UpdatePreviewLayout`, `UpdateScenePreview`, `ToggleDrawer`, `TogglePoints`, `GlideToCluster`, `OpenSceneCard`, `GoToPoint`, `CloseCard`, `ToggleFullScreen`).
- `DesktopPhotoScene.cs`: scene-engine discovery, status probing, Create/Revise/Rebuild job launching, event pumping, and `--scene-tour` (`ShowCreate`, `EngineRoot`, `CheckEngine`, `RefreshEngine`, `LocateEngine`, `PickPhoto`, `OpenProjectFolder`, `StartPhotoJob`, `StopPhotoJob`, `ShowRevise`, `StartRevision`, `StartRebuild`); the running job renders inside `CreateWindow`'s building view and `OpenJobScreen` renders only the finished result or failure screen (switching automatically in `PumpPhotoScene` when a job finishes while `CreateWindow` is open).
- `DesktopEquipmentUI.cs`, `DesktopEquipmentPractice.cs`, `DesktopLibraryHost.cs`: equipment inspector (`RenderSelectedEquipment`, `AddEquipmentControls`; omits practice buttons and generic controls when `PracticeTasks.For(kind) == null` and shows the takeoff prompt for the cockpit), isolated practice rooms (`DesktopEquipmentPractice.cs`), and `ILibraryHost` + editor UI (`Placer`, `Picker`, `ShowAddToScenePicker`, `AddDeviceEditing`, `SelectDeviceAt`, `UpdatePlacerHint`, stage pointer/wheel callbacks) driving `LibraryPlacer` and `ItemPicker`.
- `DesktopTrainingEditorHost.cs`: `DesktopBootstrap : ITrainingEditorHost`, `Editor`, `ToggleTrainingEditor`, `NewTrainingEditor`, `TrainingGemini` (`GeminiClient` reading `PikoAiConfig.Load()`), `HasGeminiKey`, `DropDown` (the Preview menu helper, so Escape closes a menu first); toolbar `Training` button toggles `TrainingEditor` in Editor mode (closing the picker first) while Preview's `hap-training` opens `ShowTrainingPicker`.
- `DesktopTrainingUI.cs`: generic training screen (`ShowTrainingPicker` from toolbar `Training` in `DesktopBootstrap.cs` and control bar `hap-training` in `DesktopScenePreview.cs`; Preview start card of the offered or default training `UpdateTrainingCards`; step/result cards and dim `RenderTrainingCards`; `StopTraining`; `Running` / `RunningExam` gates).
- `DesktopCockpitLesson.cs`: `DesktopBootstrap` cockpit extras (`UpdateCockpitLesson`, `UpdateCockpitRing`, `UpdateCockpitLook`, flight/result cards) while `TrainingRunner` runs a training on the cockpit and passes `hideOthers` through `CockpitLesson.Begin` to `CockpitFlight.Begin` so a solo placed-cockpit flight hides sibling room objects until `End`.
- `CockpitPhase` & `CockpitLesson : MonoBehaviour` (`CockpitLesson.cs`): `Rig`, `Exam`, `Phase` (`Checklist`, `Rolling`, `Flying`, `Result`), `Flight`, `Engine`, `Step`, `Next`, `Seconds`, `LiftOffSeconds`, `Begin`, `Changed`, `Finished`.
- `CockpitRig : MonoBehaviour` (`CockpitRig.cs`): `Session`, `Airframe`, `AircraftRoots`, `Forward`, `Up`, `Right`, `Eye`, `HasNeedles`, `Animating`, `DialFaceOf`, `DialPaintMilliseconds`, `Recognizes`, `TryCreate`; recognizes `"Airframe"` inside a `WholeModel` library device and keeps `Forward`, `Up`, `Right`, `Eye` in local space. (`CockpitDialPainter` in `CockpitDialPainter.cs` is `internal`.)
- `CockpitFlight` (`CockpitFlight.cs`): `Aircraft`, `Sample`, `Finished`, `Rolling`, `Shake`, `Begin`.
- `CockpitEngine : MonoBehaviour` (`CockpitEngine.cs`): `EngineSource`, `PropDisc`, `Rpm`, `Attach`, `Click`, `Friction`, `Starter`, `GyroSpinUp`, `Silence`.
- `CockpitGauges` (`CockpitGauges.cs`): `HasNeedles`.
- `DesktopHotspotVideo.cs`: hotspot video editor fields, local staging/playback, YouTube still thumbnail fetch, and enlarged YouTube playback.
- `DesktopHudTour.cs`: CLI-driven `--hud-tour` / `--hud-tour-only` (`thumbnails`, `scene`, `studio`, `cockpit`, `library`, `device-thumbnails`, `panels`, `splat`, or full tour) screenshot and library-export driver (`ThumbnailTour`, `SceneTour`, `CockpitTour`, `LibraryTour`, `DeviceThumbnailTour`, `PanelsTour`, `SplatTour`, `HudTour`).

Scene loading, navigation, and input
- `Coordinates` (`LocalSceneLoader.cs`): `ToUnity`, `ToSource`, `Rotation`; `LoadedScene` with `Root`, `Bounds`, `ModelFile`, `Nodes`, `Equipment`, `Splat`, `Cockpit`, `CreatePractice`, `Pristine`, `Dispose`; `LocalSceneLoader.Load(path, project, cancellation)` (for a project with `splatFile`, the PLY is verified and read on a worker and the model's renderers are switched off after the bounds are taken so devices made later stay visible).
- `SplatCloud : MonoBehaviour` (`SplatCloud.cs`): `Create`, `ToUnity`, `SortCamera`, `SortNow`, `Count`, `LoadMilliseconds`, `SortMilliseconds`, `HasOrder`, `LiveBuffers` (renders Gaussian splats via `Resources/SplatCloud.shader`).
- `DesktopNavigation : MonoBehaviour` (`DesktopNavigation.cs`) and `DesktopMoveResult`: `View`, `Captured`, `Moving`, `Spectator`, `Ready`, `Released`, `EyeHeight`, `MovementSpeed`, `Initialize`, `ConfigureForEnvironment`, `Capture`, `CaptureBeforeMove`, `Apply`, `CapturePointer`, `ReleasePointer`, `MoveTo`, `CancelMove`, `MoveWalking`.
- `DesktopInputGate : IDisposable` (`DesktopInputGate.cs`): `SyncCapture`, `Dispose`.
- `SceneForge : MonoBehaviour` (`SceneForge.cs`): 7-stage reveal shader driver (`Stages` `:17`, `Stage` `:47`, `Play` `:49`, `Skip` `:190`).
- Internal scene helpers: `NursingDaylight` (`NursingDaylight.cs`, `internal`), `RoomRepairs : MonoBehaviour` (`RoomRepairs.cs` and `NursingWorkstation.cs`, `internal`).
- Scene session (`Components/`, `Packs/`, see their READMEs): `SceneSession.Open(context, components)` is opened by `DesktopBootstrap.OpenSession` (`DesktopEquipmentUI.cs`) with `TrainingRunner`, `PikoGuide`, `LibraryExport`, `LibraryPlacer`, `ItemPicker`, and `TrainingEditor` right after a scene loads and closed by `CloseSession` (`DesktopEquipmentUI.cs`) when it unloads; `ContentPacks.All` = `NursingPack`, `CockpitPack`. `NursingPack.IsRoom` (node `NR_Bed`) drives `RoomRepairs.Apply` in `LocalSceneLoader`; the cockpit rig is now created by `CockpitPack.Build`, not by the loader.

Equipment, practice props, and procedural geometry
- `EquipmentRig : MonoBehaviour` (`EquipmentRig.cs`), `EquipmentTarget`, `BedHandsetKey`: `Session`, `Definitions`, `Practice`, `MotorMoving`, `Create`, `FindEquipment`, `SurfaceAction`, `StepVisuals`.
- `EquipmentPracticeScene : IDisposable` (`EquipmentPracticeScene.cs`): isolated single-device practice room (`Root`, `Rig`, `Bounds`, `InfusionSet`, `Walkable`, `HandRubStand`, `WasteTray`, `Create`, `BuildRoom`, `Dispose`).
- `LibraryDevices` (`LibraryDevices.cs`) and `LibraryDeviceMarker`: `Configure`, `Release`, `MeshBounds`, plus internal `Create`/`Build`/`UnityYaw`/`StoredYaw`; caches per-hash GLB sources beside the built-in one and supports `WholeModel` scene devices.
- `ProceduralEquipment` (`ProceduralEquipment.cs`), `EquipmentVisual`, `DeviceControl`, `OxygenVisual`, `HandRubVisual`, `DecorativeDispenser`, `WasteVisual`, `BloodPressureVisual`; the internal geometry helper `ProceduralMesh` (`ProceduralMesh.cs`) and the public `DetailMaterials`.
- `BedDetail` (`BedDetail.cs`) & `BedControl`; `PumpDetail` (`PumpDetail.cs`); `PumpKey` & `PumpKeyRole` (`PumpKey.cs`); `InfusionSet` (`InfusionSet.cs`); `HandRubStand` (`PracticeProps.cs`), `WasteTray`, and internal `TrainingArm`; internal `WasteItemProps` (`WasteItemProps.cs`).
- `EquipmentAudio : MonoBehaviour` (`EquipmentAudio.cs`): `Create`, `PlayHandRub`; `EquipmentDisplay : MonoBehaviour` (`EquipmentDisplay.cs`): `Create`, `SetState`.

Piko assistant and Windows native adapters
- `PikoPortrait : MonoBehaviour` (`PikoPortrait.cs`, `PikoPracticePresentation.cs`): `Initialize` (closed: the `piko-capsule` button with Piko's face and `"Ask Piko"`; open, `.piko--open`: the full portrait beside the chat), `PreparePracticeHint`, `WarmPracticeVoice`, `ShowPracticeHint`, `Speak` / `PrepareToSpeak` (a training step in the scene: voice and entrance, no bubble; silent while Piko's language is Turkish, the voice is English), `ReloadKey`, `SetLanguage`, `SetProject`, `SetActiveArea`, `NotifyHotspotVisited`, `AskAbout`, `Attach`, event `PracticeHintDismissed`.
- `GeminiClient` (`GeminiClient.cs`): `GeminiClient(Func<PikoAiConfig> config, Func<PikoLanguage> language, Action<string> status = null, HttpMessageHandler handler = null)`; `Task<string> Generate(requestJson, token)` posts one `generateContent` body and returns the reply text; `Busy`. `PikoPortrait` and the training request box use it; the key and model come from `PikoAiConfig`, the handler is for tests.
- `PikoPracticeVoice : MonoBehaviour` (`PikoPracticeVoice.cs`): `SetHint`, `Prepare`, `Warm`, `Resample`.
- `WindowsFileDialog` (`WindowsFileDialog.cs`): `Open`, `OpenPhoto`, `OpenSceneEngine`, `OpenVideo`.
- `YoutubeVideoHost : IDisposable` (`YoutubeVideoHost.cs`): `TryRead`, `Update`, `Dispose`.

## Invariants
- Shared Runtime and Core code never use the literal `"nursing-skills-room"`: room-specific code lives under `Packs/` (guarded by `SceneSessionTests.NoEnvironmentIdCompares`; `DesktopHudTour.cs` is exempt). `DesktopNavigation.ConfigureForEnvironment` still compares `"charite-operating-room"`.
- Coordinate handedness mirrors X between stored glTF space and Unity in `Coordinates.ToUnity` / `ToSource` (`LocalSceneLoader.cs`), and yaw mirrors sign in `LibraryDevices.UnityYaw` / `StoredYaw` (`LibraryDevices.cs`).
- Every GLB loaded at runtime passes `GlbFiles.Verify` before `glTFast` import, and `NoExternalDownloads` blocks all glTF external URIs/textures (`LocalSceneLoader.cs`; `LibraryDevices.cs`; `PikoPortrait.cs`). `piko.glb` is pinned to SHA-256 `fd2338c12af77d767f769fdf0c06beba1b3279df78ceb6c36dbda2c5f82383ac` (`PikoPortrait.cs`). For a project with `splatFile`, `LocalSceneLoader` verifies (`SplatPly.Verify`) and reads the PLY on a worker and switches off the model's renderers after the bounds are taken (devices made later stay visible).
- `SplatCloud` draws in `RenderPipelineManager.beginCameraRendering` per camera honoring its culling mask; `SortCamera` (default `Camera.main`) decides the order for every camera; the worker thread owns `pending`/`keys`; the first sort is synchronous; X is mirrored in `ToUnity` (applied by `LocalSceneLoader` on the read thread); MSAA and the render pipeline are left untouched; `Resources/SplatCloud.shader` is loaded by name and must stay in a `Resources` folder (`SplatCloud.cs`; `LocalSceneLoader.cs`).
- Layer reservations: layer `1` (`TransparentFX`, `Studio/HomeTitle.cs`) holds the 3D home title and is culled by thumbnail/framing cameras (`Studio/ThumbnailCapture.cs`; `Studio/HomeFraming.cs`); layer `29` holds interactive bed controls ignoring collisions with walking layer `31` (`BedDetail.cs`); layer `30` renders the isolated Piko portrait camera (`PikoPortrait.cs`) and is culled by the main camera (`DesktopNavigation.cs`) and directional light (`DesktopBootstrap.cs`); layer `31` holds the navigation rig (`DesktopNavigation.cs`). Gameplay raycasts mask out layers `30` and `31` (`DesktopNavigation.cs`; `BedDetail.cs`; `InfusionSet.cs`; `PracticeProps.cs`; `SceneForge.cs`).
- `DesktopInputGate` stops propagation of 9 UI Toolkit key/navigation/pointer/wheel events during `TrickleDown` and clears `focusable` on non-viewport controls while navigation is captured, restoring them on release or `Dispose` (`DesktopInputGate.cs`).
- Project authoring caps enforced in UI: at most 32 areas, 100 hotspots, 64 equipment items, 100-char titles, 2000-char descriptions (`DesktopBootstrap.cs`; `Components/LibraryPlacer.cs`).
- Removing a library device (`LibraryPlacer.Remove`) lists the trainings with steps on it or its hotspots, removes those steps (`TrainingTargets.Remove`) and also drops in-memory formatVersion 1 `bedTrainings`/`bedExams` on that bed, so validation and saving keep working; "Delete information point" removes the steps that visit it and its confirmation says how many (`DesktopTrainingUI.StepsDropped`).
- Room devices are controllable only while the running training uses them, plus any `hygiene` (hand-rub) device (`CanControlRoomDevice` -> `TrainingRunner.CanUse`, `DesktopEquipmentUI.cs`), and procedural `DeviceControl` / `BedControl` components are attached only when `practice == true` (`ProceduralEquipment.cs`; `BedDetail.cs`).
- `EquipmentAudio` synthesizes all 24 `AudioClip`s in memory at 44100 Hz using fixed seed `7` with no audio files (`EquipmentAudio.cs`). `EquipmentDisplay` renders 512×320 displays locally with an embedded 5×7 font (`EquipmentDisplay.cs`).
- At most one scene-engine build/revise process runs at a time (`DesktopPhotoScene.cs`); `CheckEngine` times out after 30 s (`DesktopPhotoScene.cs`); `WORKPLACE_TEST_ENGINE=ready` skips engine probing and source backfill (`DesktopStudioHost.cs`; `DesktopPhotoScene.cs`).
- `PikoPortrait` allows only one in-flight chat request (its `sending` flag, switching the Send button to an enabled `btn--secondary` Stop button with `.piko-stop-square` that cancels the request, removes the thinking bubble, and keeps the user question); `GeminiClient` refuses a second call while one runs (`InvalidOperationException`, thrown at once, released on every path), retries once after 1300 ms on HTTP 503/429/500, and falls back to `PikoAiConfig.FallbackModel` after 1200 ms on 429/500/502/503/504/404. A call without a key throws `InvalidOperationException` before any request; the key goes only into the `x-goog-api-key` header and into no text.
- `PikoPracticeVoice` is Windows-only, caps WAV responses from `VoiceServer` at 64 MiB, caches at most 16 prepared clips, and falls back to one-shot `SpeakOnce` if `--serve` fails.
- `DesktopBootstrap.WantsToQuit` blocks quit while `dirty && !allowQuit` (`DesktopBootstrap.cs`), and `OnDestroy` restores render pipelines, ambient lighting, and `WindowsFileDrop`, and disposes temporary staging/processes (`DesktopBootstrap.cs`).
- `SceneForge` always restores original renderer materials and `_ForgeCut = 1e6f` in `Restore()`/`OnDestroy()` (`SceneForge.cs`). `NursingDaylight` restores URP `shadowDistance` and camera clear flags in `Dispose()` (`NursingDaylight.cs`).

## Side Effects
Concrete roots: `DataRoot` = `StudioPaths.DataRoot` (`%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` or `WORKPLACE_STUDIO_DATA`), `Projects` = `StudioPaths.Projects` (`<DataRoot>\Projects` or `WORKPLACE_STUDIO_PROJECTS`).

File-system writes:
- WRITE: `DesktopBootstrap.cs` | `SceneTrash.Purge` deletes trashed scenes older than 30 days on a background task | `<Projects>\.trash\<name>@<stamp>`
- WRITE: `DesktopBootstrap.cs` | `ProjectStore.Save` writes `project.json` (+ `project.previous.json`), `assets\<sha256>.glb`, and staged videos (also called by `DesktopHudTour.cs`) | open `<project>` or `<Projects>\<32-hex guid>\`
- WRITE: `DesktopHotspotVideo.cs` | `HotspotVideo.StageLocal` creates temp staging folder and copies chosen local video | `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>`
- WRITE: `DesktopHotspotVideo.cs` | `Directory.Delete(..., true)` removes local video staging folder | `%TEMP%\WorkplaceStudio-video-<guid>`
- WRITE: `DesktopHudTour.cs` | `File.Delete` removes cached team thumbnail before recapture (`--hud-tour-only thumbnails`) | `<DataRoot>\Thumbnails\<environmentId>.jpg`
- WRITE: `DesktopHudTour.cs` | `File.Copy` copies captured team thumbnail into tour folder | `<--hud-tour folder>\<environmentId>.jpg`
- WRITE: `DesktopHudTour.cs` | `File.WriteAllText` writes completion timestamp (`ThumbnailTour`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopHudTour.cs` | `File.WriteAllText` writes completion timestamp (`SceneTour`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopHudTour.cs` (`HudTour` / `PanelsTour` / `CockpitTour` / `LibraryTour` / `DeviceThumbnailTour` / `SplatTour`) | `Directory.CreateDirectory`, `ScreenCapture.CaptureScreenshot`, `File.WriteAllText` | `<--hud-tour folder>\<name>.png`, `done.txt` (and `failed.txt` on cockpit tour failure)
- WRITE: `DesktopPhotoScene.cs` | `Directory.CreateDirectory` creates parent folder for engine root config | `<ParentOfProjects>` (default `<DataRoot>`)
- WRITE: `DesktopPhotoScene.cs` | `File.WriteAllText` writes `{"root": "<engineRoot>"}` | `<ParentOfProjects>\scene-engine.json` (default `<DataRoot>\scene-engine.json`)
- WRITE: `DesktopPhotoScene.cs` | `File.WriteAllText` writes UTF-8 revision prompt text | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopPhotoScene.cs` | `File.WriteAllText` writes UTF-8 build/rebuild prompt text | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopPhotoScene.cs` | `process.Start()` launches Python scene engine (`run`/`revise`), which writes job artifacts and a new project folder | `<engineRoot>\output\...` and `<Projects>\<generated-id>\`
- WRITE: `DesktopPhotoScene.cs` | `SceneSource.SaveFromJob` copies job photos, stage shots 1..7, `scene.py`, and writes `build.json` | `<sceneJob.StudioFolder>\source\`
- WRITE: `DesktopPhotoScene.cs` | `Directory.CreateDirectory` creates `--scene-tour` output folder | `<--scene-tour shots>`
- WRITE: `DesktopPhotoScene.cs` | `ScreenCapture.CaptureScreenshot` saves scene-tour PNG screenshots | `<--scene-tour shots>\<name>.png`
- WRITE: `DesktopPhotoScene.cs` | `File.Delete` removes temporary engine prompt text file | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopScenePreview.cs` | `settings.Save` writes `showPoints` change via Core `StudioSettings.Save` | `<DataRoot>\studio-settings.json`
- WRITE: `DesktopStudioHost.cs` | `settings.Save` writes `studio-settings.json` via Core `StudioSettings.Save` | `<DataRoot>\studio-settings.json`
- WRITE: `DesktopStudioHost.cs` | `SourceLocator.Backfill` (background task) copies missing source files from `<engineRoot>\output\...` | `<Projects>\<id>\source\`
- WRITE: `DesktopStudioHost.cs` | `recent.Save` writes `recent.json` via Core `RecentScenes.Save` | `<DataRoot>\recent.json`
- WRITE: `DesktopStudioHost.cs` | `ThumbnailCapture.Capture` encodes and atomically writes 1600×1000 JPEG thumbnail (`Studio/ThumbnailCapture.cs`) | `<project>\thumbnail.jpg` or `<DataRoot>\Thumbnails\<environmentId>.jpg`
- WRITE: `DesktopBootstrap.cs`, `DesktopHudTour.cs` | `LibraryExport.Add` exports a recognized device GLB and thumbnail PNG via `Core.LibraryIndex.Add` and `DeviceThumbnail.Render`; `DeviceThumbnailTour` writes `<kind>.png` | `<DataRoot>\Library\<sha256>.glb`, `<sha256>.png` and `<DataRoot>\Library\library.json` (plus `done.txt` / `<kind>.png` in HUD tours)

Process launches:
- PROCESS: `DesktopPhotoScene.cs` | `<engineRoot>\.venv\Scripts\python.exe -m web.engine status` | `<engineRoot>`
- PROCESS: `DesktopPhotoScene.cs` | `<engineRoot>\.venv\Scripts\python.exe -m web.engine run|revise ...` (env `PYTHONIOENCODING=utf-8`, `PYTHONUNBUFFERED=1`) | `<engineRoot>`
- PROCESS: `DesktopPhotoScene.cs` | `taskkill /PID <pid> /T /F` (kills engine process tree on cancel/close) | inherited
- PROCESS: `PikoPracticeVoice.cs` | `<repo>\Builds\PikoVoiceHost\PikoVoiceHost.exe` (Editor) or `<appDir>\PikoVoiceHost.exe` (Standalone), one-shot TTS via stdin/stdout | inherited
- PROCESS: `PikoPracticeVoice.cs` | `<PikoVoiceHost.exe> --serve`, persistent TTS server | inherited
- PROCESS: `YoutubeVideoHost.cs` | `<Application.dataPath>\..\HotspotVideoHost\HotspotVideoHost.exe <parentHWND> <videoId> <Application.identifier>` | inherited
- PROCESS: `DesktopHotspotVideo.cs` | `Application.OpenURL("https://www.youtube.com/watch?v=" + id)` (opens system browser) | OS default

Network calls:
- NET: `DesktopHotspotVideo.cs` | `GET https://i.ytimg.com/vi/<id>/hqdefault.jpg` (`UnityWebRequestTexture.GetTexture`)
- NET: `GeminiClient.cs` (`Post`; callers `PikoPortrait` chat and the training request box) | `POST https://generativelanguage.googleapis.com/v1beta/models/<modelName>:generateContent` (`HttpClient`, `x-goog-api-key`, 90 s timeout, `AllowAutoRedirect = false`)
- Delegated network: `YoutubeVideoHost.cs` delegates YouTube playback traffic to the external WebView2 `HotspotVideoHost.exe`.

Other external interactions:
- Environment reads: `WORKPLACE_SCENE_ENGINE` (`DesktopPhotoScene.cs`), `WORKPLACE_TEST_ENGINE` (`DesktopStudioHost.cs`), plus `StudioPaths` (`WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS`) via `DesktopBootstrap.cs`.
- CLI flags read: `--fps-log` (`DesktopBootstrap.cs`), `--hud-tour` / `--hud-tour-only` / `--splat-project` (`DesktopHudTour.cs`), `--scene-tour` (`DesktopPhotoScene.cs`), `--theme light|dark` (`Studio/StudioTheme.cs`).
- Background thread & GPU resources: `SplatCloud` (`SplatCloud.cs`) runs a background thread named `"Splat sort"`, allocates four `GraphicsBuffer`s freed in `OnDestroy` (counted in `LiveBuffers`), and logs one summary line.
- Win32 P/Invoke: `WindowsFileDialog.cs` (`comdlg32.dll` `GetOpenFileNameW`/`CommDlgExtendedError`, `user32.dll` `GetActiveWindow`); `YoutubeVideoHost.cs` (`user32.dll` `GetActiveWindow`/`GetClientRect`); `Studio/StudioTheme.cs` (`advapi32.dll` `RegGetValueW`).
- Windows Registry (read-only): `StudioTheme.WindowsUsesLightTheme` reads `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`. No `PlayerPrefs` access.

## Verification
- Syntax check (C# 9 over all `Assets/_Project/Desktop/**/*.cs`): `powershell -File desktop-tools/Test-Core.ps1`
- Unity tests (input gate, navigation, nursing room, SceneForge, preview/shell): `powershell -File desktop-tools/Test-Unity.ps1`
