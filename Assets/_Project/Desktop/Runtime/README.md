# WorkplaceStudio.Desktop (Runtime)

## Overview
Unity runtime adapter layer of the Workplace Studio desktop application. It hosts the root `DesktopBootstrap` MonoBehaviour, local glTF/GLB scene loading and coordinate conversion, first-person and spectator navigation, UI Toolkit input gating, procedural/repaired medical equipment rigs and isolated practice rooms, procedural audio and displays, hotspot video playback (local `VideoPlayer` + external WebView2 YouTube host), the 3D Piko assistant portrait (Gemini chat + Windows TTS voice host), the Python scene-engine job bridge, and scripted HUD/scene screenshot tours.
Assembly `WorkplaceStudio.Desktop` (`WorkplaceStudio.Desktop.asmdef`) targets `Editor`, `WindowsStandalone64`, and `WindowsStandalone32`, and references `WorkplaceStudio.Core`, `glTFast`, `glTFast.Export`, and `Unity.InputSystem`.
This README covers the `.cs` files directly in `Assets/_Project/Desktop/Runtime/`. The `Studio/` subfolder (home screen, scene library, iris modals, point cards, thumbnail capture, and shell chrome) is documented separately in [Studio/README.md](Studio/README.md).

## Interface
Application host and `DesktopBootstrap` partials
- `DesktopBootstrap : MonoBehaviour, ITrainingActions` (`DesktopBootstrap.cs:16`): application entry point (`Awake`, `:49`), `ReturnToOverview` (`:301`), `OpenArea` (`:307`), `ActivateHotspot` (`:370`), `AddHotspotToLibrary` (on existing hotspots in `HotspotForm` when `LibraryExport.CanAdd` is true), project save/open/import (`SaveProject`, `OpenSaved`, `OpenProject`, `ImportModel`), quit guard (`WantsToQuit`), and teardown (`OnDestroy`).
- `DesktopStudioHost.cs:18`: implements `IStudioHost` on `DesktopBootstrap` (`Scenes`, `Recent`, `Engine`, `ShowSettings`, `SaveSettings`, `Backdrop`, `BackdropProject`, `JobRunning`, `Job`, `RefreshScenes`, `ShowBackdrop`, `PointWorldPosition`, `Glide`, `AskPiko`, `EnterScene`, `GoHome`, `ShowJobScreen`, `Notice`), background source backfill (`FindOlderSources` `:99`), and overview thumbnail capture (`CaptureThumbnailSoon` `:417`).
- `DesktopScenePreview.cs:14`: preview-mode chrome (`BuildScenePreview` `:53`, `UpdatePreviewLayout` `:81`, `UpdateScenePreview` `:111`, `ToggleDrawer` `:140`, `TogglePoints` `:197`, `GlideToCluster` `:210`, `OpenSceneCard` `:286`, `GoToPoint` `:334`, `CloseCard` `:369`, `ToggleFullScreen` `:503`).
- `DesktopPhotoScene.cs:19`: scene-engine discovery, status probing, Create/Revise/Rebuild job launching, event pumping, and `--scene-tour` (`ShowCreate` `:73`, `EngineRoot` `:101`, `CheckEngine` `:104`, `RefreshEngine` `:106`, `LocateEngine` `:148`, `PickPhoto` `:163`, `OpenProjectFolder` `:171`, `StartPhotoJob` `:175`, `ShowRevise` `:182`, `StartRevision` `:199`, `StartRebuild` `:230`).
- `DesktopEquipmentUI.cs:10`, `DesktopEquipmentPractice.cs:13`, `DesktopLibraryHost.cs`: equipment inspector (`RenderSelectedEquipment`, `AddEquipmentControls`; omits practice buttons and generic controls when `PracticeTasks.For(kind) == null` and shows the takeoff prompt for the cockpit), isolated practice rooms (`DesktopEquipmentPractice.cs`), and `ILibraryHost` + editor UI (`Placer`, `Picker`, `ShowAddToScenePicker`, `AddDeviceEditing`, `SelectDeviceAt`, `UpdatePlacerHint`, stage pointer/wheel callbacks) driving `LibraryPlacer` and `ItemPicker`.
- `DesktopTrainingEditorHost.cs`: `DesktopBootstrap : ITrainingEditorHost`, `Editor`, `ToggleTrainingEditor`, `NewTrainingEditor`, `TrainingGemini` (`GeminiClient` reading `PikoAiConfig.Load()`), `HasGeminiKey`, `DropDown` (the Preview menu helper, so Escape closes a menu first); toolbar `Training` button toggles `TrainingEditor` in Editor mode (closing the picker first) while Preview's `hap-training` opens `ShowTrainingPicker`.
- `DesktopTrainingUI.cs:9`: generic training screen (`ShowTrainingPicker` from toolbar `Training` at `DesktopBootstrap.cs` and control bar `hap-training` at `DesktopScenePreview.cs`; Preview start card of the offered or default training `UpdateTrainingCards` `:62`; step/result cards and dim `RenderTrainingCards` `:122`; `StopTraining` `:35`; `Running` `:19` / `RunningExam` `:20` gates).
- `DesktopCockpitLesson.cs:14`, `CockpitLesson.cs:7,13`, `CockpitRig.cs`, `CockpitFlight.cs`: `DesktopCockpitLesson.cs` adds cockpit extras while `TrainingRunner` runs a training on the cockpit and passes `hideOthers` through `CockpitLesson.Begin` to `CockpitFlight.Begin` so a solo placed-cockpit flight hides sibling room objects until `End`. `CockpitRig` also recognizes `"Airframe"` inside a `WholeModel` library device and keeps `Forward`, `Up`, `Right`, `Eye` in local space.
- `DesktopHotspotVideo.cs:13`: hotspot video editor fields, local staging/playback, YouTube still thumbnail fetch, and enlarged YouTube playback.
- `DesktopHudTour.cs:20`: CLI-driven `--hud-tour` / `--hud-tour-only` (`thumbnails`, `scene`, `studio`, `cockpit`, `library`, `device-thumbnails`, or full tour) screenshot and library-export driver.

Scene loading, navigation, and input
- `Coordinates` (`LocalSceneLoader.cs:15`): `ToUnity`, `ToSource`, `Rotation`; `LoadedScene` (`:30`) with `Root`, `Bounds`, `ModelFile`, `Nodes`, `Equipment`, `Cockpit`, `CreatePractice`, `Pristine`, `Dispose`; `LocalSceneLoader.Load(path, project, cancellation)` (`:57`).
- `DesktopNavigation : MonoBehaviour` (`DesktopNavigation.cs:10`) and `DesktopMoveResult` (`:9`): `View`, `Captured`, `Moving`, `Spectator`, `Ready`, `Released`, `EyeHeight`, `MovementSpeed`, `Initialize`, `ConfigureForEnvironment`, `Capture`, `CaptureBeforeMove`, `Apply`, `CapturePointer`, `ReleasePointer`, `MoveTo`, `CancelMove`, `MoveWalking`.
- `DesktopInputGate : IDisposable` (`DesktopInputGate.cs:9`): `SyncCapture` (`:32`), `Dispose` (`:70`).
- `SceneForge : MonoBehaviour` (`SceneForge.cs:15`): 7-stage reveal shader driver (`Stages` `:17`, `Stage` `:47`, `Play` `:49`, `Skip` `:190`).
- `NursingDaylight : IDisposable` (`NursingDaylight.cs:11`): `Apply(sun, camera)` (`:18`), `Dispose` (`:167`).
- `RoomRepairs : MonoBehaviour` (`RoomRepairs.cs:10`, `NursingWorkstation.cs:5`): `Apply(modelRoot, nursingRoom)` (`RoomRepairs.cs:21`).
- Scene session (`Components/`, `Packs/`, see their READMEs): `SceneSession.Open(context, components)` is opened by `DesktopBootstrap.OpenSession` (`DesktopEquipmentUI.cs`) with `TrainingRunner`, `PikoGuide`, `LibraryExport`, `LibraryPlacer`, `ItemPicker`, and `TrainingEditor` right after a scene loads and closed by `CloseSession` (`DesktopEquipmentUI.cs`) when it unloads; `ContentPacks.All` = `NursingPack`, `CockpitPack`. `NursingPack.IsRoom` (node `NR_Bed`) drives `RoomRepairs.Apply` in `LocalSceneLoader`; the cockpit rig is now created by `CockpitPack.Build`, not by the loader.

Equipment, practice props, and procedural geometry
- `EquipmentRig : MonoBehaviour` (`EquipmentRig.cs:12`), `EquipmentTarget` (`:10`), `BedHandsetKey` (`:11`): `Session`, `Definitions`, `Practice`, `MotorMoving`, `Create`, `FindEquipment`, `SurfaceAction`, `StepVisuals`.
- `EquipmentPracticeScene : IDisposable` (`EquipmentPracticeScene.cs:15`): isolated single-device practice room (`Root`, `Rig`, `Bounds`, `InfusionSet`, `Walkable`, `HandRubStand`, `WasteTray`, `Create`, `BuildRoom`, `Dispose`).
- `LibraryDevices` (`LibraryDevices.cs`) and `LibraryDeviceMarker`: `Configure`, `Release`, `MeshBounds`, plus internal `Create`/`Build`/`UnityYaw`/`StoredYaw`; caches per-hash GLB sources beside the built-in one and supports `WholeModel` scene devices.
- `ProceduralEquipment` (`ProceduralEquipment.cs:525`), `EquipmentVisual` (`:121`), `DeviceControl` (`:11`), `OxygenVisual` (`:203`), `HandRubVisual` (`:323`), `DecorativeDispenser` (`:344`), `WasteVisual` (`:358`), `BloodPressureVisual` (`:435`); `ProceduralMesh` (`ProceduralMesh.cs:10`) and `DetailMaterials` (`:229`).
- `BedDetail` (`BedDetail.cs:32`) & `BedControl` (`:10`); `PumpDetail` (`PumpDetail.cs:11`); `PumpKey` & `PumpKeyRole` (`PumpKey.cs:6,10`); `InfusionSet` (`InfusionSet.cs:11`); `HandRubStand` (`PracticeProps.cs:10`), `WasteTray` (`:44`), `TrainingArm` (`:173`); `WasteItemProps` (`WasteItemProps.cs:7`).
- `EquipmentAudio : MonoBehaviour` (`EquipmentAudio.cs:11`): `Create` (`:23`), `PlayHandRub` (`:52`); `EquipmentDisplay : MonoBehaviour` (`EquipmentDisplay.cs:9`): `Create` (`:32`), `SetState` (`:43`).

Piko assistant and Windows native adapters
- `PikoPortrait : MonoBehaviour` (`PikoPortrait.cs:16`, `PikoPracticePresentation.cs:6`): `Initialize`, `PreparePracticeHint`, `WarmPracticeVoice`, `ShowPracticeHint`, `Speak` / `PrepareToSpeak` (a training step in the scene: voice and entrance, no bubble; silent while Piko's language is Turkish, the voice is English), `ReloadKey`, `SetLanguage`, `SetProject`, `SetActiveArea`, `NotifyHotspotVisited`, `AskAbout`, `Attach`, event `PracticeHintDismissed`.
- `PikoPortrait : MonoBehaviour` (`PikoPortrait.cs:16`, `PikoPracticePresentation.cs:6`): `Initialize`, `PreparePracticeHint`, `WarmPracticeVoice`, `ShowPracticeHint`, `Speak` (a training step in the scene: voice and entrance, no bubble), `ReloadKey`, `SetLanguage`, `SetProject`, `SetActiveArea`, `NotifyHotspotVisited`, `AskAbout`, `Attach`, event `PracticeHintDismissed`.
- `GeminiClient` (`GeminiClient.cs`): `GeminiClient(Func<PikoAiConfig> config, Func<PikoLanguage> language, Action<string> status = null, HttpMessageHandler handler = null)`; `Task<string> Generate(requestJson, token)` posts one `generateContent` body and returns the reply text; `Busy`. `PikoPortrait` and the training request box use it; the key and model come from `PikoAiConfig`, the handler is for tests.
- `PikoPracticeVoice : MonoBehaviour` (`PikoPracticeVoice.cs:14`): `SetHint`, `Prepare`, `Warm`, `Resample`.
- `WindowsFileDialog` (`WindowsFileDialog.cs:7`): `Open`, `OpenPhoto`, `OpenSceneEngine`, `OpenVideo`.
- `YoutubeVideoHost : IDisposable` (`YoutubeVideoHost.cs:13`): `TryRead`, `Update`, `Dispose`.

## Invariants
- Shared Runtime and Core code never compare `environmentId` strings: room-specific code lives under `Packs/` (guarded by `SceneSessionTests.NoEnvironmentIdCompares`; `DesktopHudTour.cs` is exempt).
- Coordinate handedness mirrors X between stored glTF space and Unity in `Coordinates.ToUnity` / `ToSource` (`LocalSceneLoader.cs:18-19`), and yaw mirrors sign in `LibraryDevices.UnityYaw` / `StoredYaw` (`LibraryDevices.cs:46-47`).
- Every GLB loaded at runtime passes `GlbFiles.Verify` before `glTFast` import, and `NoExternalDownloads` blocks all glTF external URIs/textures (`LocalSceneLoader.cs:24-28,59,64`; `LibraryDevices.cs:58-59`; `PikoPortrait.cs:484,486`). `piko.glb` is pinned to SHA-256 `fd2338c12af77d767f769fdf0c06beba1b3279df78ceb6c36dbda2c5f82383ac` (`PikoPortrait.cs:17,484`).
- Layer reservations: layer `29` holds interactive bed controls ignoring collisions with walking layer `31` (`BedDetail.cs:34,267`); layer `30` renders the isolated Piko portrait camera (`PikoPortrait.cs:490,507`) and is culled by the main camera (`DesktopNavigation.cs:43`) and directional light (`DesktopBootstrap.cs:64`); layer `31` holds the navigation rig (`DesktopNavigation.cs:36`). Gameplay raycasts mask out layers `30` and `31` (`DesktopNavigation.cs:97,151`; `BedDetail.cs:254`; `InfusionSet.cs:212`; `PracticeProps.cs:121`; `SceneForge.cs:131`).
- `DesktopInputGate` stops propagation of 9 UI Toolkit key/navigation/pointer/wheel events during `TrickleDown` and clears `focusable` on non-viewport controls while navigation is captured, restoring them on release or `Dispose` (`DesktopInputGate.cs:20-28,39-67,70-82`).
- Project authoring caps enforced in UI: at most 32 areas, 100 hotspots, 64 equipment items, 100-char titles, 2000-char descriptions (`DesktopBootstrap.cs:524,536,569-570`; `Components/LibraryPlacer.cs`).
- Removing a library device (`LibraryPlacer.Remove`) lists the trainings with steps on it or its hotspots, removes those steps (`TrainingTargets.Remove`) and also drops in-memory formatVersion 1 `bedTrainings`/`bedExams` on that bed, so validation and saving keep working; "Delete hotspot" removes the steps that visit it and its confirmation says how many (`DesktopTrainingUI.StepsDropped`).
- Room devices are controllable only while the running training uses them, plus any `hygiene` (hand-rub) device (`CanControlRoomDevice` -> `TrainingRunner.CanUse`, `DesktopEquipmentUI.cs:89,75,177`), and procedural `DeviceControl` / `BedControl` components are attached only when `practice == true` (`ProceduralEquipment.cs:145`; `BedDetail.cs:145,180-183`).
- `EquipmentAudio` synthesizes all 24 `AudioClip`s in memory at 44100 Hz using fixed seed `7` with no audio files (`EquipmentAudio.cs:8-13,146-230`). `EquipmentDisplay` renders 512×320 displays locally with an embedded 5×7 font (`EquipmentDisplay.cs:35-36,104`).
- At most one scene-engine build/revise process runs at a time (`DesktopPhotoScene.cs:177,202,233,264`); `CheckEngine` times out after 30 s (`:131-132`); `WORKPLACE_TEST_ENGINE=ready` skips engine probing and source backfill (`DesktopStudioHost.cs:49,57,101`; `DesktopPhotoScene.cs:110`).
- `PikoPortrait` allows only one in-flight chat request (its `sending` flag); `GeminiClient` refuses a second call while one runs (`InvalidOperationException`, thrown at once, released on every path), retries once after 1300 ms on HTTP 503/429/500, and falls back to `PikoAiConfig.FallbackModel` after 1200 ms on 429/500/502/503/504/404. A call without a key throws `InvalidOperationException` before any request; the key goes only into the `x-goog-api-key` header and into no text.
- `PikoPracticeVoice` is Windows-only (`:151-160`), caps WAV responses from `VoiceServer` at 64 MiB (`:249`), caches at most 16 prepared clips (`:57`), and falls back to one-shot `SpeakOnce` if `--serve` fails (`:80,87,171`).
- `DesktopBootstrap.WantsToQuit` blocks quit while `dirty && !allowQuit` (`DesktopBootstrap.cs:101,776-780`), and `OnDestroy` restores render pipelines, ambient lighting, and `WindowsFileDrop`, and disposes temporary staging/processes (`DesktopBootstrap.cs:781-797`).
- `SceneForge` always restores original renderer materials and `_ForgeCut = 1e6f` in `Restore()`/`OnDestroy()` (`SceneForge.cs:255-264`). `NursingDaylight` restores URP `shadowDistance` and camera clear flags in `Dispose()` (`NursingDaylight.cs:167-172`).

## Side Effects
Concrete roots: `DataRoot` = `StudioPaths.DataRoot` (`%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` or `WORKPLACE_STUDIO_DATA`), `Projects` = `StudioPaths.Projects` (`<DataRoot>\Projects` or `WORKPLACE_STUDIO_PROJECTS`).

File-system writes:
- WRITE: `DesktopBootstrap.cs:84` | `SceneTrash.Purge` deletes trashed scenes older than 30 days on a background task | `<Projects>\.trash\<name>@<stamp>`
- WRITE: `DesktopBootstrap.cs:705` | `ProjectStore.Save` writes `project.json` (+ `project.previous.json`), `assets\<sha256>.glb`, and staged videos (also called by `DesktopHudTour.cs:730`) | open `<project>` or `<Projects>\<32-hex guid>\`
- WRITE: `DesktopHotspotVideo.cs:49-50` | `HotspotVideo.StageLocal` creates temp staging folder and copies chosen local video | `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>`
- WRITE: `DesktopHotspotVideo.cs:421` | `Directory.Delete(..., true)` removes local video staging folder | `%TEMP%\WorkplaceStudio-video-<guid>`
- WRITE: `DesktopHudTour.cs:50` | `File.Delete` removes cached team thumbnail before recapture (`--hud-tour-only thumbnails`) | `<DataRoot>\Thumbnails\<environmentId>.jpg`
- WRITE: `DesktopHudTour.cs:54` | `File.Copy` copies captured team thumbnail into tour folder | `<--hud-tour folder>\<environmentId>.jpg`
- WRITE: `DesktopHudTour.cs:57` | `File.WriteAllText` writes completion timestamp (`ThumbnailTour`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopHudTour.cs:123` | `File.WriteAllText` writes completion timestamp (`SceneTour`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopHudTour.cs:128` | `Directory.CreateDirectory` creates HUD tour output folder | `<--hud-tour folder>`
- WRITE: `DesktopHudTour.cs:137` | `ScreenCapture.CaptureScreenshot` saves tour PNG screenshots | `<--hud-tour folder>\<name>.png`
- WRITE: `DesktopHudTour.cs:189` | `ScreenCapture.CaptureScreenshot` saves glass-blur same-frame check PNG | `<--hud-tour folder>\studio-05b-same-frame.png`
- WRITE: `DesktopHudTour.cs:298` | `ScreenCapture.CaptureScreenshot` saves closing-iris check PNG | `<--hud-tour folder>\studio-09-create-closing.png`
- WRITE: `DesktopHudTour.cs:340` | `File.WriteAllText` writes completion timestamp (`--hud-tour-only studio`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopHudTour.cs:632` | `File.WriteAllText` writes completion timestamp (full `HudTour`) | `<--hud-tour folder>\done.txt`
- WRITE: `DesktopPhotoScene.cs:68` | `Directory.CreateDirectory` creates parent folder for engine root config | `<ParentOfProjects>` (default `<DataRoot>`)
- WRITE: `DesktopPhotoScene.cs:69` | `File.WriteAllText` writes `{"root": "<engineRoot>"}` | `<ParentOfProjects>\scene-engine.json` (default `<DataRoot>\scene-engine.json`)
- WRITE: `DesktopPhotoScene.cs:209` | `File.WriteAllText` writes UTF-8 revision prompt text | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopPhotoScene.cs:245` | `File.WriteAllText` writes UTF-8 build/rebuild prompt text | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopPhotoScene.cs:284` | `process.Start()` launches Python scene engine (`run`/`revise`), which writes job artifacts and a new project folder | `<engineRoot>\output\...` and `<Projects>\<generated-id>\`
- WRITE: `DesktopPhotoScene.cs:430` | `SceneSource.SaveFromJob` copies job photos, stage shots 1..7, `scene.py`, and writes `build.json` | `<sceneJob.StudioFolder>\source\`
- WRITE: `DesktopPhotoScene.cs:590` | `Directory.CreateDirectory` creates `--scene-tour` output folder | `<--scene-tour shots>`
- WRITE: `DesktopPhotoScene.cs:599` | `ScreenCapture.CaptureScreenshot` saves scene-tour PNG screenshots | `<--scene-tour shots>\<name>.png`
- WRITE: `DesktopPhotoScene.cs:666` | `File.Delete` removes temporary engine prompt text file | `%TEMP%\workplace-scene-request-<guid>.txt`
- WRITE: `DesktopScenePreview.cs:204` | `settings.Save` writes `showPoints` change via Core `StudioSettings.Save` | `<DataRoot>\studio-settings.json`
- WRITE: `DesktopStudioHost.cs:69` | `settings.Save` writes `studio-settings.json` via Core `StudioSettings.Save` | `<DataRoot>\studio-settings.json`
- WRITE: `DesktopStudioHost.cs:117` | `SourceLocator.Backfill` (background task) copies missing source files from `<engineRoot>\output\...` | `<Projects>\<id>\source\`
- WRITE: `DesktopStudioHost.cs:401` | `recent.Save` writes `recent.json` via Core `RecentScenes.Save` | `<DataRoot>\recent.json`
- WRITE: `DesktopStudioHost.cs:431` | `ThumbnailCapture.Capture` encodes and atomically writes 640×400 JPEG thumbnail (`Studio/ThumbnailCapture.cs`) | `<project>\thumbnail.jpg` (`:437`) or `<DataRoot>\Thumbnails\<environmentId>.jpg` (`:438`)
- WRITE: `DesktopBootstrap.cs`, `DesktopHudTour.cs` | `LibraryExport.Add` exports a recognized device GLB and thumbnail PNG via `Core.LibraryIndex.Add` and `DeviceThumbnail.Render`; `DeviceThumbnailTour` writes `<kind>.png` | `<DataRoot>\Library\<sha256>.glb`, `<sha256>.png` and `<DataRoot>\Library\library.json` (plus `done.txt` / `<kind>.png` in HUD tours)

Process launches:
- PROCESS: `DesktopPhotoScene.cs:129` | `<engineRoot>\.venv\Scripts\python.exe -m web.engine status` | `<engineRoot>`
- PROCESS: `DesktopPhotoScene.cs:284` | `<engineRoot>\.venv\Scripts\python.exe -m web.engine run|revise ...` (env `PYTHONIOENCODING=utf-8`, `PYTHONUNBUFFERED=1`) | `<engineRoot>`
- PROCESS: `DesktopPhotoScene.cs:655` | `taskkill /PID <pid> /T /F` (kills engine process tree on cancel/close) | inherited
- PROCESS: `PikoPracticeVoice.cs:188` | `<repo>\Builds\PikoVoiceHost\PikoVoiceHost.exe` (Editor) or `<appDir>\PikoVoiceHost.exe` (Standalone), one-shot TTS via stdin/stdout | inherited
- PROCESS: `PikoPracticeVoice.cs:219` | `<PikoVoiceHost.exe> --serve`, persistent TTS server | inherited
- PROCESS: `YoutubeVideoHost.cs:36` | `<Application.dataPath>\..\HotspotVideoHost\HotspotVideoHost.exe <parentHWND> <videoId> <Application.identifier>` | inherited
- PROCESS: `DesktopHotspotVideo.cs:97` | `Application.OpenURL("https://www.youtube.com/watch?v=" + id)` (opens system browser) | OS default

Network calls:
- NET: `DesktopHotspotVideo.cs:125-126` | `GET https://i.ytimg.com/vi/<id>/hqdefault.jpg` (`UnityWebRequestTexture.GetTexture`)
- NET: `GeminiClient.cs` (`Post`; callers `PikoPortrait` chat and the training request box) | `POST https://generativelanguage.googleapis.com/v1beta/models/<modelName>:generateContent` (`HttpClient`, `x-goog-api-key`, 90 s timeout, `AllowAutoRedirect = false`)
- Delegated network: `YoutubeVideoHost.cs:36` delegates YouTube playback traffic to the external WebView2 `HotspotVideoHost.exe`.

Other external interactions:
- Environment reads: `WORKPLACE_SCENE_ENGINE` (`DesktopPhotoScene.cs:63`), `WORKPLACE_TEST_ENGINE` (`DesktopStudioHost.cs:57`), plus `StudioPaths` (`WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS`) via `DesktopBootstrap.cs:47`.
- CLI flags read: `--fps-log` (`DesktopBootstrap.cs:55`), `--hud-tour` / `--hud-tour-only` (`DesktopHudTour.cs:24,31`), `--scene-tour` (`DesktopPhotoScene.cs:583`).
- Win32 P/Invoke: `WindowsFileDialog.cs:60-64` (`comdlg32.dll` `GetOpenFileNameW`/`CommDlgExtendedError`, `user32.dll` `GetActiveWindow`); `YoutubeVideoHost.cs:71-74` (`user32.dll` `GetActiveWindow`/`GetClientRect`).
- No `PlayerPrefs` or Windows Registry access.

## Verification
- Syntax check (C# 9 over all `Assets/_Project/Desktop/**/*.cs`): `powershell -File desktop-tools/Test-Core.ps1`
- Unity tests (input gate, navigation, nursing room, SceneForge, preview/shell): `powershell -File desktop-tools/Test-Unity.ps1`
