# WorkplaceStudio.Core

## Overview
Engine-free domain core of the Dryrun desktop app. It holds the training data model
(`TrainingProject`, areas, hotspots, equipment), its validation and JSON round-trip, the on-disk
project store, scene library/trash/source bookkeeping, the equipment simulation and practice-task
guides, camera/layout math for the scene screen, and the Piko (Gemini) prompt/payload builders.
Assembly `WorkplaceStudio.Core` (`WorkplaceStudio.Core.asmdef`) has `noEngineReferences: true` and only
references `Newtonsoft.Json.dll`, so the same sources also compile in the plain .NET test project
`desktop-tests/DesktopCoreTests.csproj` (`<Compile Include="../Assets/_Project/Desktop/Core/**/*.cs" />`).
Unity adapters live in `../Runtime` (documented separately) and call into this assembly.

## Interface
Paths and storage
- `StudioPaths` (`StudioPaths.cs`): `Configure(startFolder)`, `Workspace`, `WorkspaceRule`, `DataRoot`, `Projects`, `EngineDir(kind)`, `Describe()`, `PassTo(ProcessStartInfo)`, `SettingsFile`, `RecentFile`, `Thumbnails`, `Library`, `TeamThumbnail(environmentId)`; env overrides `WorkspaceVariable = "BITIRME_WORKSPACE"`, `DataVariable = "WORKPLACE_STUDIO_DATA"`, `ProjectsVariable = "WORKPLACE_STUDIO_PROJECTS"`.
- `ISecretStore` (`ISecretStore.cs`): `Read(provider)`, `Write(provider, key)`, `Delete(provider)`.
- `AtomicFile.WriteAllText(path, text)`, `AtomicFile.WriteAllBytes(path, bytes)` (`AtomicFile.cs`).
- `LibraryIndex` (`LibraryIndex.cs`): `Load`, `Add`, `Remove` (also deletes unreferenced `<sha256>.png`), `FileOf` (`FormatVersion = 1`, `MaximumItems = 200`, `MaximumIndexBytes = 256 KB`).
- `ProjectStore.Open(directory)`, `ProjectStore.Save(directory, project, sourceModel, pendingVideos = null)`, `ProjectStore.Rename(directory, title)`, `ProjectStore.DeviceModel(sceneModel, sha256)` (`ProjectStore.cs`).
- `StudioSettings` with `Load(file)` / `Save(file)`; fields `defaultMode`, `playBuild`, `tourHome`, `reduceMotion`, `pikoLanguage`, `showPoints`, `theme` (`""` = follow Windows, else `light` or `dark`; `IsDark(windowsUsesLightTheme)` resolves it), `homeLine` (`-1` = none yet, else `0..5`) (`StudioSettings.cs`).
- `RecentScenes` (`Touch`, `Forget`, `Load`, `Save`, `Keys`, `Last`, `Opened`, `Max = 50`) and `SceneKeys` (`Team`, `Folder`, `Same`) (`RecentScenes.cs`); the nested class `RecentScenes.Entry` is one list row.
- `SceneTrash.Move / Restore / Purge`, `FolderName = ".trash"` (`SceneTrash.cs`).
- `SceneSource` (`Read`, `Write`, `Photo`, `Photos`, `Stages`, `ScenePy`, `SaveFromJob`, `Folder = "source"`, `StageCount = 7`), `SceneBuildRecord`, `SceneStageRecord`, `SceneJobSources` (`SceneSource.cs`).
- `SourceLocator.Find(engineRoot, project)`, `SourceLocator.Backfill(projectFolder, project, engineRoot)` (`SourceLocator.cs`).
- `GlbFiles.Validate / Sha256 / IsSha256 / Verify`, `MaximumBytes = 512 MB` (`GlbFiles.cs`).
- `SplatPly.Validate / Verify / Read` (`MaximumBytes = 1 GB`, `MaximumSplats = 3000000`, `MaximumHeader = 64 KB`) and `SplatCloudData` (`SplatPly.cs`).
- `HotspotVideo` (`FromYoutube`, `StageLocal`, `Validate`, `LocalFile`, `FileFilter`) (`HotspotVideo.cs`).
- `LocalPaths.ValidateRelative / Resolve`, `TrainingJson.Read / Write / Clone`, `TrainingValidation.Project / Editor / Camera / Vector / Text` (`TrainingValidation.cs`).

Data model
- `Pose`, `ModelTransform`, `Area`, `Hotspot`, `EditorDocument`, `Attribution`, `BedTraining`, `TrainingProject`, `Catalogue`, `ITrainingActions` (`TrainingData.cs`).
- Scene-wide training model (`Training.cs`): `LocalText` (`In(PikoLanguage)` falls back to the other language), `StepKinds`, `StepQuestion`, `TrainingStep`, `Training`, `TrainingLimits`, `IStepCatalogue`, `TrainingTargets.Using / Remove`; `TrainingProject.trainings` / `defaultTrainingId` (`TrainingData.cs`); `TrainingValidation.Training(training, project, catalogue)` (`TrainingValidation.cs`).
- `DefaultTraining` (`DefaultTraining.cs`): `Choose(project, packDefaults)` picks the training a scene offers: the project's `defaultTrainingId`, else the first pack default, else `Tour(project)`; a copy saved in the project under the same id wins. `Tour` (id `tour`) visits the first 64 points in `PointOrder`; it is empty without points and is never written into the project by these methods.
- `TrainingDraftPrompt` (`TrainingDraftPrompt.cs`): `BuildRequestJson(request, project, catalogue, revising, language)` is the Gemini body for the instructor's training request (JSON mode, temperature 0.2): a fixed English instruction that never holds the request, then one JSON text with the request (cut at 2000 characters, only a string value), the scene's vocabulary (devices with their catalogue actions and values, points), the training being revised and the limits. `Parse(responseText, project, catalogue, language)` never throws: it reads the JSON between the first `{` and the last `}`, checks every step alone (the scene's ids, the catalogue, `TrainingValidation.Training`), drops bad ones with a plain line ("Step 3 left out: ...") in `TrainingDraft.Dropped`, keeps the first 64 and lists the cut, puts every text in both languages and gives new step ids. `TrainingDraft` holds the `Training` and the `Dropped` lines.
- `TrainingEditing` (`TrainingEditing.cs`): the list operations of the training editor, engine-free: `Editable(project, training)` (the project's own copy under the same id; a pack's training or the tour is copied into `project.trainings` and the original is never touched), `NewStep(project, catalogue, kind, target)` (a device step starts with the first action of the device's kind and its first value), `Add`, `Move`, `Remove`, `Duplicate`, `DuplicateTraining`, `Create` (one starter `say` step so it validates), `Replace(training, draft)` and `Append(training, draft)` (cut at 64 steps), `NewStepId`. Limits (64 steps, 32 trainings) throw `InvalidDataException`; bad indexes change nothing.
- Step catalogue (`StepCatalogue.cs`): `StepAction` (with `Satisfied` delegate), `StepCatalogue` (`Add`, `For(kind)`, `Accepts`, `Satisfied(kind, action, value, state)`; a step without settings accepts only value 0), `CompositeRules` (first non-null mistake code, every set sees every action). Pack content and rules are in `Packs/` (see `Packs/README.md`).
- `TrainingMigration.Upgrade(project)` (`TrainingMigration.cs`): converts formatVersion 1 `bedTrainings` and `bedExams` into `trainings` (`EquipmentDefinition.task` stays on its device: it is the practice room's drill), sets `formatVersion = 2`, returns true only when it converted; `ProjectStore.Open`, `Save` and `Rename` call it. A bed exam equal to a lesson (title, bed, degrees, request) marks that lesson's step `exam = true` instead of adding a training. Text goes into `en`.
- `TrainingRun` (`TrainingRun.cs`): engine-free run of one `Training` in `TrainingMode.Training` or `Exam`; `IStepRules.Check / Reset` lets a pack judge device actions. Ordered runs report `early`, `done`, `wrong`; `Refused(equipmentId, action)` judges refused device actions in ordered runs only (early/wrong scored, done reported via `Mistake` without scoring); wrong answers report `answer`; pack codes pass through. Exam mode scores only `exam = true` steps and `Start()` throws without them. The end event is `RunFinished` (the bool property is `Finished`).
- `TrainingRun.DeviceActed` in ordered runs: a report on the current step's device and action whose value moves toward the step's value (or is the first one) is an adjustment, not `wrong`. `StepCatalogue.ValueOf(kind, action, state)` gives the setting a device is at (`StepCatalogue.cs`).
- `LibraryItem` (`LibraryItem.cs`): serializable index entry of a shared library part (`id`, `kind`, `equipmentKind`, `file`, `sha256`, `sourceScene`, `title`, `mount`); content packs return these.
- `AreaHierarchy.Children / Path / Move / Reorder / Remove` (`AreaHierarchy.cs`).
- `EquipmentDefinition` (`librarySha256` for scene-cut devices), `EquipmentAction`, `EquipmentState`, `EquipmentEvent`, `EquipmentRejection`, `EquipmentSession` (`Execute`, `Read`, `KindOf(id)`, `Add`, `Remove`, `StartBedTraining`, `Supports`, events `Performed` / `Rejected`), `WasteBin`, `WasteItem`, `WasteItems`, `BloodPressureReadings`, `MonitorAlarms` (`EquipmentSession.cs`).
- `DeviceLibrary` (`All`, `FromScenes`, `Find`, `Create`, `Validate`, `NodeName`, `NodePrefix = "LIB_"`), `LibraryDevice` (`WholeModel`), `DevicePlacement`, `DeviceMount` (`DeviceLibrary.cs`).

Practice tasks
- `EquipmentPracticeGuide.For(device)` and subclasses `PumpPracticeGuide`, `BedPracticeGuide`, `MonitorPracticeGuide`, `CallPracticeGuide`, `OxygenPracticeGuide`, `HygienePracticeGuide`, `WastePracticeGuide`, `BloodPressurePracticeGuide`; `PracticeChoice`, `PracticeHint`, `HandHygiene`, `PracticeHintSubject` (`EquipmentPracticeGuide.cs`).
- `CustomPracticeGuide` (`CustomPracticeGuide.cs`); `BedTask`, `PracticeTaskStep` (`BedTask.cs`).
- `PracticeTasks.For(kind)`, `PracticeTaskCatalogue` (with `Satisfied(action, value, state)`), `PracticeStepType`, `HandHygieneMoments`, `PracticeTasks.CleanHands`, `PracticeTasks.MaximumSteps = 12` (`PracticeTasks.cs`).

Cockpit model and dial geometry
- `CockpitChecklistStep`, `CockpitPose`, `CockpitChecklist` (`CockpitChecklist.cs`).
- `CockpitReadings`, `CockpitDials` (`CockpitDials.cs`).
- `DialKind`, `DialColor`, `DialTick`, `DialArc`, `DialText`, `DialFillShape`, `DialFill`, `DialFace`, `CockpitDialFaces` (`CockpitDialFaces.cs`).
- `CockpitRecognition` (`CockpitRecognition.cs`).
- `CockpitText` (`CockpitText.cs`).
- `TakeoffSample`, `TakeoffRoute` (`TakeoffRoute.cs`).

Scene screen / Studio UI logic
- `HomeLines` (`All`, `Next(saved)`) (`HomeLines.cs`).
- `SceneEngine` (`Locate`, `IsEngine`, `Python`, `Arguments`, `VideoArguments`, `ReviseArguments`, `CanRevise`, `Quote`, `VideoStageNames`, `VideoStageEnds`, `VideoExtensions`, `Variable = "WORKPLACE_SCENE_ENGINE"`), `SceneJob` (`Apply`, `Exited`), `SceneStage` (`SceneEngine.cs`).
- `SceneLibrary.Build / KindOf / Details / Opened / KindText / Ago`, `SceneEntry`, `SceneKind`, `HomeBackdrop.Choose` (`SceneLibrary.cs`).
- `SceneActions.For`, `EngineState` (with `VideoTools`; `SceneKind.Captured` offers only `Open`, `EditPoints`, `Rename`, `Delete`), `SceneAction`, `ActionState` (`SceneActions.cs`).
- `SceneVersions.Next / Rebuilt / BaseOf / VersionOf` (`SceneVersions.cs`).
- `PointClusters.Group`, `MarkerCluster`, `PointMoveKind`, `PointMove.Choose`, `ClusterApproach.For`, `PointOrder.For` (`ScenePoints.cs`).
- `Easing`, `CloseUpPose` (`For`, `Framed`, `Project`, `InFrame`) (`StudioCamera.cs`).
- `ScreenPoint`, `ScreenSize`, `ScreenRect`, `CardKind`, `CardSlot`, `CardPlacement.Place / Dock` (`StudioLayout.cs`).

Piko assistant
- `PikoAiConfig` (`Secrets`, `Load`, `StoreKey`, `StoredKey`, `HasStoredKey`, `KeyFromEnvironment`, `Migrate`, `NormalizeModel`, `ConfigFilePath`, `DefaultModel = "gemini-3.5-flash"`, `FallbackModel`), `PikoLearningState`, `PikoGeminiPayload` (`BuildSystemInstruction`, `BuildRequestJson`, `ParseResponseText`, `ExtractGotoHotspot`, `IsQuizIntent`, `ReadErrorMessage`), `PikoChatMessage` (`TrainingData.cs`).
- `PikoText.Get / Format / Parse / Code`, `PikoLanguage` (`PikoText.cs`).

## Invariants
- Core must stay free of `UnityEngine` (`WorkplaceStudio.Core.asmdef: noEngineReferences`) and compile under C# 9 with warnings as errors (`desktop-tests/DesktopCoreTests.csproj: LangVersion 9.0, TreatWarningsAsErrors`).
- Saved coordinates are right-handed, Y-up; only the Unity adapter mirrors X (`TrainingData.cs`).
- `ProjectStore.Save` validates and copies the scene model, optional splat PLY, each distinct `librarySha256` device GLB (via `ProjectStore.DeviceModel`), and every hotspot video first; `project.json` is published last (`ProjectStore.cs`).
- Model files are content-addressed as `assets/<sha256>.glb`, splats as `assets/<sha256>.ply` (`ProjectStore.cs`); local videos as `assets/video-<sha256><ext>` (`HotspotVideo.cs`). An existing file is verified, never overwritten. `LibraryIndex` follows the same rule for `<Library>\<sha256>.glb`, keeps at most 200 items, and validates every `LibraryItem` (`id`, `title`, `equipmentKind`, `sha256`, `file`, `sourceScene`, `mount`).
- Every project-relative path goes through `LocalPaths.Resolve`: no rooted paths, `:`, `..`, `.`, empty segments, NUL, paths escaping the root, or reparse points (`TrainingValidation.cs`).
- GLB files must be GLB 2.0, at most 512 MB, self-contained (no `uri` in `buffers`/`images`), at most 20000 nodes, and match `modelSha256` (`GlbFiles.cs`).
- Splat PLY files must be `binary_little_endian 1.0`, header within 64 KB, one `vertex` element (`1..3,000,000`), `float`/`float32` properties only, exact size `headerBytes + N * stride` (at most 1 GB), and at least one visible splat (`SplatPly.cs`). `TrainingProject.splatFile` and `splatSha256` must be both null or both present with a `.ply` extension, valid SHA-256, and valid relative path (`TrainingValidation.cs`); `ProjectStore.Open` checks only the header and size, while `Save` and scene load verify the hash.
- Size caps on reads: `project.json` 2 MB (`ProjectStore.cs`, `TrainingValidation.cs`), `studio-settings.json` 64 KB (`StudioSettings.cs`), `recent.json` 256 KB (`RecentScenes.cs`), `library.json` 256 KB (`LibraryIndex.cs`), `source/build.json` 256 KB (`SceneSource.cs`), `piko-ai.json` 64 KB (`TrainingData.cs`).
- `formatVersion` is 1 or 2 (new projects are 2) and `schemaVersion == 1`; `bedTrainings` and `bedExams` are read but never written (`ShouldSerialize… => false`); `EquipmentDefinition.task` (drill data) is read and written, and `TrainingJson.Clone` copies them by hand so Runtime keeps them in memory until it moves to `trainings`; at most 32 areas, 100 hotspots, 64 equipment items; area hierarchy has no cycles (`TrainingValidation.cs`).
- Settings, recent list, build record and Piko config loaders fall back to defaults on IO/JSON errors instead of throwing (`StudioSettings.cs`, `RecentScenes.cs`, `SceneSource.cs`, `TrainingData.cs`).
- Before `StudioPaths.Configure(startFolder)` is called (e.g. unit tests), marker lookup is skipped; `BITIRME_WORKSPACE` and the Studio env overrides are still read at call time (`StudioPaths.cs`).
- `piko-ai.json` under `StudioPaths.DataRoot` stores only `model`; Gemini keys live in `PikoAiConfig.Secrets` (and `GEMINI_API_KEY` / `PIKO_API_KEY` remain memory-only and are never written). On load, `PikoAiConfig.Migrate` moves any plain-text `apiKey` in `piko-ai.json` into `Secrets` once (writing `.bak` and `.migrated` files); an existing stored key wins; `PikoAiConfig.StoreKey("")` (Settings, "Remove key") also deletes `piko-ai.json.bak` and clears a plain `apiKey`, and returns false when that fails (`TrainingData.cs`).
- `SceneSource.SaveFromJob` never overwrites an existing photo, stage shot, `scene.py` or `build.json` (`SceneSource.cs`).
- `SceneTrash.Move` accepts only direct, non-dot children of the Projects folder and refuses the open scene (`SceneTrash.cs`).
- `EquipmentAction` values are append-only so saved/compared values keep their meaning (`EquipmentSession.cs`).
- `RecentScenes` keeps at most 50 entries, keys compare case-insensitively (`RecentScenes.cs`).
- A scene has at most 32 trainings with unique ids; a training has 1..64 steps with unique ids, text at most 2000 chars per language, 2..4 choices per question with an in-range answer; `visit` steps target a hotspot id, `device` steps an equipment id or `CockpitChecklist.EquipmentId` (using `CockpitChecklist.Definition()` when absent); `kind == "cockpit"` in `equipment` is allowed for library devices only (`TrainingValidation.cs`). `TrainingValidation.Project` passes no catalogue, so action/value rules are skipped there. Old `bedTrainings`/`bedExams` are untouched.
- Practice tasks have 1..12 steps and only step types/values from the device catalogue (`PracticeTasks.cs`, `BedTask.cs`).
- (Documentation incomplete: per-device step rules read at declaration level only in `EquipmentPracticeGuide.cs` and `PracticeTasks.cs`. These contain no file, process or network calls.)

## Side Effects
File-system writes (format: `WRITE: file:line | what | destination`). Concrete roots:
`Workspace` = `BITIRME_WORKSPACE`, else `.bitirme-workspace` (or `workspace\.bitirme-workspace`) found walking up from `Configure`'s start folder, else null;
`DataRoot` = `WORKPLACE_STUDIO_DATA`, else `<Workspace>\studio` when a workspace exists, else `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`;
`Projects` = `WORKPLACE_STUDIO_PROJECTS`, else `<DataRoot>\Projects` (`StudioPaths.cs`).
Callers named below are in `../Runtime`.

- WRITE: `AtomicFile.cs` | creates the parent folder | folder of the target file
- WRITE: `AtomicFile.cs` | temporary file `.<name>.<guid>.tmp`, flushed to disk | same folder as the target
- WRITE: `AtomicFile.cs` | `File.Replace` (no backup; up to 20 attempts, 100 ms apart while another process holds the old file) or `File.Move` onto the target | target path
- WRITE: `AtomicFile.cs` | deletes a leftover temporary file | same folder as the target
- WRITE: `StudioSettings.cs` (`Save`) | `studio-settings.json` via `AtomicFile` | `<DataRoot>\studio-settings.json` (`StudioPaths.SettingsFile`; callers `DesktopStudioHost.cs`, `DesktopScenePreview.cs`)
- WRITE: `RecentScenes.cs` (`Save`) | `recent.json` via `AtomicFile` | `<DataRoot>\recent.json` (`StudioPaths.RecentFile`; callers `DesktopStudioHost.cs`, `Studio/ScenesLibrary.cs`)
- WRITE: `TrainingData.cs` (`PikoAiConfig.Load`) | rewrites `piko-ai.json` (model only) when an old model name is migrated on load | `<DataRoot>\piko-ai.json`
- WRITE: `TrainingData.cs` (`PikoAiConfig.Migrate`) | moves a plain-text `apiKey` into `Secrets`, writes `<file>.migrated` and `<file>.bak`, and rewrites `piko-ai.json` without `apiKey` via `AtomicFile` | `<DataRoot>\piko-ai.json`, `piko-ai.json.bak`, `piko-ai.json.migrated`
- WRITE: `TrainingData.cs` (`PikoAiConfig.StoreKey`) | delegates saving or deleting the Gemini key to `PikoAiConfig.Secrets` (caller `Studio/SettingsWindow.cs`) | `ISecretStore` implementation (`DpapiSecretStore` in Runtime)
- WRITE: `TrainingData.cs` (`PikoAiConfig.WriteModel`) | creates the folder, then writes `{model}` via `AtomicFile` | `<DataRoot>\piko-ai.json` (`StudioPaths.DataRoot`)
- WRITE: `ProjectStore.cs` (`Save`) | creates the project folder | `<Projects>\<32-hex guid>\` for a new project (caller `DesktopBootstrap.cs`) or the open project's folder
- WRITE: `ProjectStore.cs` (`Save`) | creates `assets\` | `<project>\assets\`
- WRITE: `ProjectStore.cs` (`CopyAsset`) | copies the scene model and each distinct `librarySha256` device GLB to a temporary file, verifies, and moves into place | `<project>\assets\<sha256>.glb` (via `<project>\assets\<sha256>.glb.<guid>.tmp.glb`, temporary deleted in `finally`)
- WRITE: `ProjectStore.cs` (`CopyAsset`) | copies the optional scene splat PLY to a temporary file, verifies, and moves into place | `<project>\assets\<sha256>.ply` (via `<project>\assets\<sha256>.ply.<guid>.tmp.ply`, temporary deleted in `finally`)
- WRITE: `ProjectStore.cs` (`Save`) | copies each pending hotspot video (via `HotspotVideo.CopyToProject`) | from `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>` (staging dir chosen in `DesktopHotspotVideo.cs`) to `<project>\assets\video-<sha256><ext>`
- WRITE: `ProjectStore.cs` (`WriteManifest`) | temporary manifest, flushed to disk | `<project>\project-<guid>.tmp`
- WRITE: `ProjectStore.cs` (`WriteManifest`) | `File.Replace` onto `project.json`, keeping the old manifest as a backup | `<project>\project.json`, backup `<project>\project.previous.json`
- WRITE: `ProjectStore.cs` (`WriteManifest`) | first save: moves the temporary manifest into place | `<project>\project.json`
- WRITE: `ProjectStore.cs` (`WriteManifest`) | deletes a leftover temporary manifest | `<project>\project-<guid>.tmp`
- WRITE: `ProjectStore.cs` (`Rename`) | `Rename` rewrites the manifest with the new title (same path as above, same backup) | `<project>\project.json`, `<project>\project.previous.json` (caller `Studio/ScenesLibrary.cs`)
- WRITE: `HotspotVideo.cs` (`StageLocal`) | `StageLocal` copies a chosen video into the staging folder | `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>` (caller `DesktopHotspotVideo.cs`)
- WRITE: `HotspotVideo.cs` (`CopyToProject`) | creates the target folder | parent of the video target
- WRITE: `HotspotVideo.cs` (`CopyToProject`) | copies the video to a temporary file | `<target>.<guid>.tmp`
- WRITE: `HotspotVideo.cs` (`CopyToProject`) | moves the verified copy into place | `...\assets\video-<sha256><ext>` (staging or project)
- WRITE: `HotspotVideo.cs` (`CopyToProject`) | deletes the temporary copy | `<target>.<guid>.tmp`
- WRITE: `SceneSource.cs` (`Write`) | `build.json` (mode, request, photos, stages, version, derivedFrom, atelierJob) via `AtomicFile` | `<project>\source\build.json`
- WRITE: `SceneSource.cs` (`SaveFromJob`) | creates `source\` | `<project>\source\`
- WRITE: `SceneSource.cs` (`SaveFromJob`) | copies job photos (`.jpg/.jpeg/.png/.webp`) | `<project>\source\photo<ext>`, `photo-2<ext>`, ... (caller `DesktopPhotoScene.cs` with the engine's `studio_dir`)
- WRITE: `SceneSource.cs` (`SaveFromJob`) | copies stage shots 1..7 | `<project>\source\stage-<n>.jpg`
- WRITE: `SceneSource.cs` (`SaveFromJob`) | copies the Blender script from the engine job folder | `<project>\source\scene.py`
- WRITE: `SceneSource.cs` (`SaveFromJob`) | writes `build.json` only if it is missing | `<project>\source\build.json`
- WRITE: `SourceLocator.cs` (`Backfill`) | `Backfill` copies sources of older scenes found in the engine's output into the project via `SceneSource.SaveFromJob` | `<project>\source\...` (caller `DesktopStudioHost.cs`); read from `StudioPaths.EngineDir("jobs" / "scenes" / "uploads")` first when a workspace exists, then `<engineRoot>\output\_atelier\<job>\{photo.jpg, request.txt, events.jsonl, stages\<n>.jpg, scene.py, out\scene.glb}`, `<engineRoot>\output\<environmentId>\ai_report.json`, `<engineRoot>\output\_uploads\<photo>`, `<engineRoot>\samples\<photo>`
- WRITE: `SceneTrash.cs` (`Move`) | creates the trash folder | `<Projects>\.trash\`
- WRITE: `SceneTrash.cs` (`Move`) | moves a deleted scene folder into the trash | `<Projects>\.trash\<name>@<yyyyMMddTHHmmssZ>[-n]` (caller `Studio/ScenesLibrary.cs`)
- WRITE: `SceneTrash.cs` (`Restore`) | moves a trashed folder back (Undo) | `<Projects>\<name>`, or `<name>-restored[-n]` on collision (caller `Studio/ScenesLibrary.cs`)
- WRITE: `SceneTrash.cs` (`Purge`) | recursively deletes trashed scenes older than `maxAge` | `<Projects>\.trash\<name>@<stamp>` (caller `DesktopBootstrap.cs` passes 30 days, on a background task)
- WRITE: `LibraryIndex.cs` | `Add` copies verified GLB via temporary file and writes `library.json` via `AtomicFile` | `<Library>\<sha256>.glb` (via `<sha256>.glb.<guid>.tmp.glb`) and `<Library>\library.json`
- WRITE: `LibraryIndex.cs` | `Remove` updates `library.json` via `AtomicFile` and deletes unreferenced GLB and PNG | `<Library>\library.json`, `<Library>\<sha256>.glb`, `<Library>\<sha256>.png`
- Path only, written elsewhere: `StudioPaths.Thumbnails` / `TeamThumbnail(id)` = `<DataRoot>\Thumbnails\<environmentId>.jpg` (`StudioPaths.cs`), `StudioPaths.Library` = `<DataRoot>\Library` (`StudioPaths.cs`); `SceneLibrary` reads `<project>\thumbnail.jpg` (`SceneLibrary.cs`). Core never writes thumbnails.
- Environment reads: `BITIRME_WORKSPACE`, `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (`StudioPaths.cs`), `GEMINI_API_KEY`, `PIKO_API_KEY` (`TrainingData.cs`). `SceneEngine.Variable` names `WORKPLACE_SCENE_ENGINE`, but the caller reads it. `StudioPaths.PassTo` populates `BITIRME_WORKSPACE`, `WORKPLACE_STUDIO_DATA`, and `WORKPLACE_STUDIO_PROJECTS` on child `ProcessStartInfo` instances (`StudioPaths.cs`).
- Process launch: none in Core. `SceneEngine.Arguments` / `ReviseArguments` build the `python -m web.engine run|revise ...` command line for `<engineRoot>\.venv\Scripts\python.exe` (`SceneEngine.cs`, `:52-73`); the launch is in `../Runtime`.
- Network: none in Core. `PikoGeminiPayload.BuildRequestJson` and `TrainingDraftPrompt.BuildRequestJson` build the Gemini request bodies; the HTTP call is `GeminiClient` in `../Runtime`.
- No registry or PlayerPrefs access.
- MSIX note: when the app runs packaged, Windows may redirect `%LOCALAPPDATA%` writes into the package's private `LocalCache`, so the concrete `DataRoot` can differ from the path above.

## Verification
- Run: `powershell -File desktop-tools/Test-Core.ps1` (runs `dotnet run --project desktop-tests/DesktopCoreTests.csproj`)
- Unity EditMode tests: `powershell -File desktop-tools/Test-Unity.ps1`
