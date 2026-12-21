# Dryrun desktop architecture

Dryrun (formerly Workplace Studio) is the Unity desktop app under `Assets/_Project/Desktop`.

## Boundaries

`Assets/_Project/Desktop` holds the desktop app. Earlier Unity prototypes and `web-editor` stay as references. The runtime includes no browser window and no local web server.

- **Core:** C# data types without `UnityEngine`, v1 validation, area hierarchy, local path and GLB checks, and atomic project saving.
- **Runtime:** Unity UI Toolkit, `glTFast` local file loading, `DesktopNavigation`, source coordinate adapter, Piko portrait, and training actions.
- **Editor:** Separate scene opening, content preparation, and Windows player build.
- **Tests:** Core tests (`desktop-tests`, run by `desktop-tools/Test-Core.ps1`) use a standalone .NET build. Unity EditMode tests (`Assets/_Project/Desktop/Tests`, run by `desktop-tools/Test-Unity.ps1`) test the Unity adapters. See [DESKTOP_APP.md](DESKTOP_APP.md) for how to run them.

`ITrainingActions` is the device-independent entry point for opening an area, activating a point, and returning to overview. The first adapter uses keyboard and mouse. A future XR adapter can use these actions. No XR rig, controller, or comfort implementation exists yet. Presenting the UI Toolkit screen interface in VR needs a separate design.

## Data and coordinates

Training data contains no Unity `GameObject` references. `TrainingProject` uses `formatVersion=2`. `TrainingMigration.Upgrade` converts `formatVersion=1` files to v2 on open. `bedTrainings` and `bedExams` remain only to read v1 files and are never written. Inside it, `EditorDocument` carries `schemaVersion=1` and the optional `hierarchyVersion=1` fields. Point positions stay relative to the model root, and area camera views stay in absolute right-handed Y-up space.

`glTFast` mirrors X when importing right-handed glTF into Unity. Runtime's `Coordinates` adapter applies the same transform to cameras, targets, and points. Saving applies the inverse transform back to source space. No second scale or axis transform is written to the GLB. The catalogue holds the 10 source areas and points of the hospital scene plus seven device views and points of the nursing room. The app assumes no access to other user content saved in a browser.

## Device interactions

In the nursing room, `TrainingProject.equipment` stores stable device IDs and model part names. `EquipmentSession` manages device state and command rules without `UnityEngine`. Successful actions emit `Performed` events with a before/after state snapshot and a sequence number. Training steps can bind to these events. Runtime `EquipmentRig` manages geometry, `EquipmentDisplay` drives local screens, and `DesktopEquipmentUI` handles user input. Practice state lasts for the session, while device definitions are part of the portable save. Optional node-local point positions follow the moving part.

The nursing room's canonical source lives under `desktop-content/nursing-room`. The build prepares this local GLB into `StreamingAssets` with hash verification. The web catalogue export preserves the native catalogue entry. Source and licence details are in [`../desktop-content/nursing-room/SOURCES.md`](../desktop-content/nursing-room/SOURCES.md).

## File flow

`StreamingAssets` inside the installation acts as a read-only source. Editing operates on the cloned document. An explicit Save action writes a content-addressed GLB and manifest to the user data folder. Dryrun validates and copies the model first, then swaps the manifest atomically last. It keeps the previous manifest in a separate file. Corrupt or incompatible saves never reset silently.

GLB checks verify size, header, JSON/binary chunks, and external URIs. The model loader uses only the local `FileStream` API. `IDownloadProvider` rejects all external requests. Project paths resolve within the folder boundary and reject traversal and reparse-point targets. Importing a scene loads only meshes, while Piko loads meshes and animations. Imported cameras and lights cannot take over the app's cameras.

These checks are not device security or network-isolation certification. Verify Unity player network behaviour, file permissions, and enterprise deployment separately.

## Loading and input lifecycle

When switching models, a `CancellationToken` cancels the previous load. The active project does not change until the next model is ready. On error, the previous scene stays loaded. Dryrun cleans up scene, importer, token, and `RenderTexture` resources on exit.

Mouse capture starts only on right-click inside the scene. `Esc`, focus loss, and UI focus release movement. Camera moves end as `completed`, `blocked`, or `cancelled`. A revision counter prevents cancelled selections from opening a point card later. Markers update via camera projection, avoiding per-frame geometry picking for every marker.

## Studio layer

The home screen, scene library, and Create/Settings/Revise windows live under `Runtime/Studio`. Screens reach the app only through `IStudioHost`. `DesktopBootstrap` implements it in `DesktopStudioHost.cs` and `DesktopPhotoScene.cs`. `StudioShell` layers are `Home`, `TopBar`, `Windows`, and `Overlay` in that order. Iris windows (`IrisWindow`) open above the top bar, and the shell owns the `Esc` stack.

Unity-independent rules live in Core:

- `StudioSettings`, `StudioPaths`, `RecentScenes`, `AtomicFile`: settings, recent scenes, and atomic file writes.
- `SceneLibrary`, `SceneActions`, `SceneVersions`, `SceneTrash`: scene list, enabled actions with reasons, v2/rebuilt names, and reversible delete.
- `SceneSource`, `SourceLocator`: the `source/` folder beside a project (photos, stage images, `scene.py`, `build.json`) and locating older projects' sources from engine job folders.
- `SceneEngine`: the Python scene engine's `run`/`revise`/`status` commands and JSON event stream (`SceneJob`).
- `PikoText`, `StudioLayout`, `StudioCamera`: Piko texts (`en`/`tr`) and window-dependent layout metrics.

`WORKPLACE_SCENE_ENGINE` points to the scene engine folder. `WORKPLACE_TEST_ENGINE=ready` marks the engine ready in tests without starting a process.

Dryrun runs at 60 fps or the display's pace in front, and drops to 20 fps when the window is not in front. `--fps-log` writes the average and worst frame time to `Player.log` every 5 seconds. `--hud-tour <folder> --hud-tour-only studio` captures screenshots of the Studio screens (`desktop-tools/Run-HudTour.ps1 -Only studio`).

## Data folders and the workspace

`StudioPaths` (Core) answers every folder question. It checks rules in order: environment variable, workspace marker, then current location. `BITIRME_WORKSPACE` names a workspace folder. Otherwise, `StudioPaths.Configure(startFolder)` walks up from the start folder for a folder containing the empty file `.bitirme-workspace` (or a `workspace` subfolder with it). Runtime calls `Configure` first in `DesktopBootstrap`.

- **Data root:** `WORKPLACE_STUDIO_DATA`, else `<workspace>\studio`, else `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`.
- **Projects:** `WORKPLACE_STUDIO_PROJECTS`, else `<data root>\Projects`.
- **Engine output:** `StudioPaths.EngineDir(kind)` returns `<workspace>\engine\<kind>`, or `null` without a workspace.
- **Log line:** `StudioPaths.Describe()` returns `"Workspace: <folder> (rule env|marker)"` or `"Workspace: none, current locations"`.

Dryrun passes its resolved paths to every child process with `StudioPaths.PassTo`: `BITIRME_WORKSPACE` (when set), `WORKPLACE_STUDIO_DATA`, and `WORKPLACE_STUDIO_PROJECTS`. This applies to the scene engine and both helper programs, so the scene engine never computes Dryrun's folders itself.

Python (`ai-scene-generator/paths.py`) and PowerShell (`desktop-tools/Workspace.ps1`) implement the same lookup. `desktop-tests/workspace-lookup-cases.json` is the shared test table for all three. See [designs/2026-12-18-workspace-layout.md](designs/2026-12-18-workspace-layout.md) for the layout and migration plan, and [DESKTOP_APP.md#where-files-are-stored](DESKTOP_APP.md#where-files-are-stored) for the table of files.

## Key store

`ISecretStore` (Core) defines `Read`, `Write`, and `Delete` by provider (`gemini` or `claude`). `DpapiSecretStore` (Runtime) implements it with Windows DPAPI for the current user and stores keys in `%LOCALAPPDATA%\Cengaverler\Secrets\<provider>.key`. `WORKPLACE_SECRETS_DIR` overrides this folder for tests. The secrets folder never moves into a workspace.

The scene engine (`web/keystore.py`) reads and writes the same files, so Piko and the scene engine share one Gemini key. `DesktopBootstrap` sets `PikoAiConfig.Secrets` at startup. `PikoAiConfig.Load` checks the key store first, then `GEMINI_API_KEY`, then `PIKO_API_KEY`. A key from the environment stays in memory only.

`piko-ai.json` in the data folder keeps only the model name. A plain `apiKey` in an older `piko-ai.json` moves into the store once (`piko-ai.json.bak` is the backup, `piko-ai.json.migrated` is the marker). In Settings, **Remove key** deletes the stored key, `piko-ai.json.bak`, and any plain `apiKey` left in `piko-ai.json`. Core tests use an in-memory store.

## Scene engine

Dryrun starts `python -m web.engine run|revise|status` from the engine folder's own `.venv`. It reads one JSON event per line (`SceneJob`) and stops the whole process tree on Stop.

Video mode (`--mode video --video <path>`) runs in its own child process through `video2scene/pipeline.py` and emits the same JSON event stream (`started`, `voice`, `log`, `progress`, `stage_shot`, `result`, `error`) as a photo job. It runs five steps (`Choosing frames`, `Finding the camera path`, `Building the room`, `Cleaning up`, `Making the scene`) using local COLMAP and Brush binaries. The result is a project with `formatVersion` 2, a `.ply` splat file (`splatFile`), and a collider `.glb` (`modelFile`). Everything runs on this computer, so nothing leaves the machine.

`SceneEngine.Locate` checks `WORKPLACE_SCENE_ENGINE`, then the saved choice in `scene-engine.json` (next to `Projects`). Otherwise it walks up from the app folder for an `ai-scene-generator` folder containing `web/engine.py` and `.venv\Scripts\python.exe`. See [`../ai-scene-generator/README.md`](../ai-scene-generator/README.md).

## Helper programs and the Launcher

Helper programs and the Launcher live under `desktop-tools/` (see [`../desktop-tools/README.md`](../desktop-tools/README.md)):

- `PikoVoiceHost` (.NET Framework 4.8): text-to-speech helper. It uses a Kokoro voice through `sherpa-onnx` when a `PikoVoice` folder sits next to it, otherwise a Windows voice. It supports one-shot, `--wav`, and `--serve` modes, and caches voice clips in `<data>\PikoVoice`. See [`../desktop-tools/PikoVoiceHost/README.md`](../desktop-tools/PikoVoiceHost/README.md).
- `HotspotVideoHost` (.NET Framework 4.8): WebView2 YouTube player running as a child window of the app, driven over stdin and stdout. Its data folder is `<data>\YouTube`. See [`../desktop-tools/HotspotVideoHost/README.md`](../desktop-tools/HotspotVideoHost/README.md).
- `DesktopBuild` builds both helpers with the .NET SDK bundled in the Unity Editor and copies them into the build folder next to `Dryrun.exe`. The app starts them as child processes.
- The Launcher `WorkplaceStudio_EnSonSurum.exe` (`desktop-tools/Launcher`, built by `Build-Launcher.ps1`): opens the newest full build under `Builds` (or in its own folder when `repo-path.txt` sits beside it) and offers to rebuild when sources are newer. See [`../desktop-tools/Launcher/README.md`](../desktop-tools/Launcher/README.md).

## Scene screen

When entering a scene, Preview shows the scene across the whole window. It hides the top bar, Scene Explorer, Inspector, and status bar, while controls float over the scene. Parts live under `Runtime/Studio`:

- `SceneHap`: the bottom control bar (`Points`, `List`, `Overview`, `Training`, `Editor`, `⋯`, `Home`). When the mouse is captured for looking, `"Esc · release cursor"` appears in its place.
- `SceneDots`: points and clusters. Clicking a cluster moves the camera closer. If moving closer does not split the cluster, a list of points opens.
- `SceneDrawer`: the list opened by `List`. In Preview it holds Scene Explorer's search box and tree; in Editor they return to their normal place.
- `ScenePointCard`: the selected point's card (`‹ ›`, counter, `×`). It shares `PointCardFrame` with the home screen's `PointCard` for layer, pin, line, placement, and fading.
- `FadingLabel`: shows the scene's name and a short help line for a few seconds. `ShortcutGuard` blocks single-key shortcuts (`H`, `F11`) while typing.

`DesktopScenePreview.cs` builds and updates these parts. `PreviewLayout` is the state when a project is open outside Editor and device practice. A point's content (text, video, device buttons, `Training`) renders into the `details` slot. `details` is the card body in Preview, and the Inspector in Editor and the practice room.

Unity-independent rules live in Core:

- `ScenePoints.cs`: `PointClusters` clusters points on screen. `ClusterApproach` computes the approach pose for a cluster. `PointOrder` orders the list (area tree first, then points without an area). `PointMove` chooses what the camera does on `‹ ›` or list selection: area view, stay put, or close-up.
- `StudioLayout.cs`: `CardPlacement` places the card beside the point. If space is tight, it shows only the label. If the point is off-screen, it docks the card at top right.

`--hud-tour-only scene` visits this screen across two scenes (`desktop-tools/Run-HudTour.ps1 -Only scene`).

## Component architecture and shared library

Training features in a scene do not live in one class. Each opened scene creates its own `SceneSession` and attaches components through the same contract ([design](designs/2026-12-18-component-architecture.md)).

- **Session and component contract (`Runtime/Components/`):** When a scene loads, `SceneSession.Open` prepares a `SceneContext` and attaches registered `ISceneComponent` components. When the scene closes, it calls `Detach` in reverse order and releases objects owned (`Own`) by packs. Components do not touch each other's fields; they communicate through `SceneContext` and events:
  - `TrainingRunner`: runs the training (`Started`, `Ended`, `Changed`) and forwards device events to `TrainingRun`.
  - `PikoGuide`: speaks step text via `PikoPortrait.Speak` and prepares the next step in `Training` mode; stays silent in `Exam` mode.
  - `LibraryExport` and `LibraryPlacer`: export recognized devices to the library and place library devices or models on the floor or wall.
  - `ItemPicker`: single panel for adding items (`Devices`, `Models`, `Steps`, `Trainings`).
  - `TrainingEditor`: step editor on the right and Piko request box.
- **Content packs (`Runtime/Packs/`, `Core/Packs/`):** `IContentPack` implementations (`NursingPack`, `CockpitPack`) carry devices, step actions (`StepCatalogue`), rules (`IStepRules`), and scene setup (`Build`). `Actions` and `Rules` stay active in every scene. `Build` and `DefaultTraining` come only from packs where `AppliesTo(scene)` is true. Shared code never branches on a room-specific ID such as `nursing-skills-room`.
- **Training model (`Core/Training.cs`, `TrainingRun.cs`, `DefaultTraining.cs`):** `Training` is a scene-wide list of steps (`device`, `visit`, `say`, `question`; bilingual `LocalText`). Two modes exist: `Training` (with hints, Piko speaks) and `Exam` (no hints, Piko stays silent). In `Exam` mode, only `exam = true` steps count toward the score; `Exam` hides when no exam steps exist. `DefaultTraining.Choose` selects the default training: the project's `defaultTrainingId`, else the pack's default, else `Tour` in `PointOrder` order. The isolated device practice room remains on `EquipmentPracticeGuide`.
- **On-disk device library (`StudioPaths.Library` = `<DataRoot>\Library`):** `LibraryIndex` maintains the `library.json` index, verified `<sha256>.glb` files, and 480×360 `<sha256>.png` previews (`DeviceThumbnail`). When saving a scene, Dryrun copies a placed device's GLB into the project's `assets/<sha256>.glb`.
- **Piko drafts and safety boundaries (`TrainingDraftPrompt`, `TrainingEditor`, `GeminiClient`):** The request box puts only the scene's own device, action, value, and point vocabulary into the Gemini request; the request text is data only. `TrainingDraftPrompt.Parse` caps the response at 64 steps, validates each step with `TrainingValidation.Training`, and drops invalid steps while listing them in `TrainingDraft.Dropped`. The draft opens in **Now** / **Draft** columns. Nothing changes or saves until the trainer picks **Replace steps** or **Add to the end** and clicks **Save**.

## Cockpit takeoff training

In the Pist 27 cockpit, the learner completes a 12-step pre-takeoff checklist by clicking real controls. The learner pulls the yoke at 55 knots, flies for about one minute, and sees time and mistakes on a result card. The same flow also runs as an unguided exam. The scene's own cockpit needs no `equipment` entry in `project.json` (`TrainingValidation` accepts the `"cockpit"` target via `CockpitChecklist.Definition()`). A cockpit added from the library is stored in the `equipment` list (with `librarySha256`) and in the project's `assets/<sha256>.glb` copy.

Core (`Assets/_Project/Desktop/Core`, no `UnityEngine`, tested in `desktop-tests`):
- `CockpitChecklist`: 12 steps, 10 controls, and a pose per step count. The right yoke half shares the left yoke. Clicking a control describes its next use, or its last use if all are done.
- `EquipmentSession`: cockpit actions and state fields. The sequence rule lives here: wrong control, "already done", and "early" are rejection reasons. New `EquipmentAction` values are added only at the end.
- `CockpitTraining` (`Core/Packs/CockpitActions.cs`): takeoff is an ordered training with 12 device steps (`Default`). `CockpitRules` counts late rotation as a mistake. `Feedback` and `Nudge` supply card feedback. `TrainingRun` counts mistakes and score. `CockpitText` holds Turkish and English texts (language is chosen only in Settings).
- `TakeoffRoute`: takeoff roll and flight path as a pure function of time (no physics). Values: 5.5 kt/s acceleration, 55 kt rotation, 2 s liftoff rotation, 700 fpm climb, 25 s left turn (15° bank) after 20 s, and 60 s flight.
- `CockpitDials`: needle angles by step and sample.
- `CockpitRecognition`: recognizes the cockpit from node names alone.

Runtime (`Assets/_Project/Desktop/Runtime`):
- `CockpitRig`: binds scene nodes, maps clicks (`Pick`, first raycast hit) to controls, and supplies the eye position.
- `CockpitControls`: control animations (step table per action; a second click during motion is ignored). `CockpitGauges`: needles, cards, and panel lights.
- `CockpitFlight`: aircraft node (cockpit roots become its children), flight path, wide flat ground, fog, and 15,000 m far plane. `End` restores everything.
- `CockpitLesson`: drives the flight while `TrainingRunner` runs the cockpit training (`Checklist`, `Rolling`, `Flying`, `Result`), reading the step from the session's `CockpitStep`. `CockpitEngine`: synthesized engine sound and spinning propeller disc.
- Start, step, and result cards use the shared training cards (`Components/TrainingCards.cs`, same USS classes), built by `DesktopTrainingUI.cs`. `DesktopCockpitLesson.cs` (a partial file of `DesktopBootstrap`) adds cockpit-specific parts. These include the ring around the control, camera turn, speed line without gauges, flight card, and result card duration and click. `DesktopNavigation` provides seating mode.
- When training ends or the scene closes, `TrainingRunner` stops. `EndCockpitLesson` leaves the seat and restores the camera, fog, and nodes.

Recognition: when opening a scene session, `CockpitPack` looks for the cockpit via `CockpitRig.Recognizes` (`CockpitRecognition`). If found, `CockpitPack.Build` builds `CockpitRig` and adds the training entry to `SceneHap`. Required roots are `Airframe`, ten controls, and `Airspeed`, plus at least one needle or fixed part left separate by baking (older bakes are not recognized).

Dial faces: When Dryrun recognizes the cockpit, it paints each gauge face (`CockpitDialPainter`, at bind time, 1024×1024, soft edges). The gauge kind comes from its name (`CockpitDialFaces.TryKind`). Tick, arc, and number angles come from the same formulas as `CockpitDials`' needles, so at 55 kt the needle points to the tick between 50 and 60. Text rasterizes on the CPU from `Resources/Fonts/Inter-Medium.ttf`. Images apply in two ways. If the model has a `<Gauge>_face` node (ignoring a trailing `.001`) or a `Dial_<kind>` material, the texture replaces the model's image. Baked models have no such face: each gauge is one mesh, the face is an island in a shared atlas, and cards have their own UVs. Dryrun therefore places the image on a disc 0.6 mm in front of the mesh face (`DecalLift`), picking the roundest large flat island facing the pilot and aligning image top with pilot up. Cards (`Heading_card`, `Attitude_card`) get a disc that rotates with the card. Unrecognized gauges keep the model's image. Each face gets its own material copy; painted textures, discs, and material copies are released with the cockpit.

Baking name contract (`ai-scene-generator/blender/bake_parts.py`, `ai-scene-generator/web/atelier_brief.md`):
- A control's group holds only the moving part; its origin is the pivot axis or slide start.
- Fixed parts end with `_plate`, `_slot`, `_scale`, `_boot`, or `_bushing` and stay stationary while the control moves.
- Needles are named `<Gauge>_needle<n>` (longest first), banking symbols `_symbol`, and rotating dials `_card`.
- Parts stay separate by name suffix; `blender/glb_tree.py` reads the result from the GLB node tree.

Rebaking: `ai-scene-generator/tools/rebake_atelier.py --job <job folder> --project <v1 project> --out <folder> [--rename OLD=NEW]` produces a v2 project without Claude (title `"· v2"`). `blender/rename_objects.py` renames objects in the `.blend` file. The scene engine source in git is `ai-scene-generator`. The `ai3d` copy outside the repository is retired by owner decision (2026-12-18); since migration step 4 (2026-12-21) the engine runs from the repository with its own `.venv`, and `SceneEngine.FolderNames` accepts only `ai-scene-generator` ([designs/2026-12-18-workspace-layout.md](designs/2026-12-18-workspace-layout.md), section 5). Copying a rebaked project into the Dryrun library stays a manual step.

Tour: `desktop-tools/Run-HudTour.ps1 -Name cockpit-1440 -Only cockpit` opens the `ai-pist-27…-v2` scene in the library and runs the training and exam end to end (`cockpit-01-card` … `cockpit-08-exam-result`, `done.txt`). The script copies the v2 folder into tour data. Frame times are logged with `--fps-log`.

## Future modules

Photo-to-scene generation exists: the scene engine in `ai-scene-generator` (Python) runs as a child process started by Dryrun in Quick and Detailed modes (see `SceneEngine` in Core). Its output package is a local scene (`project.json` plus `assets/<sha256>.glb`, carrying mesh/GLB, textures, scale, and source metadata). The training document does not depend on the AI method. Not built yet are rooms from video, multi-user, encryption, and XR; none is presented as working.

