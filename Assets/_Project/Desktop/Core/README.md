# WorkplaceStudio.Core

## Overview
Engine-free domain core of the Workplace Studio desktop app. It holds the training data model
(`TrainingProject`, areas, hotspots, equipment), its validation and JSON round-trip, the on-disk
project store, scene library/trash/source bookkeeping, the equipment simulation and practice-task
guides, camera/layout math for the scene screen, and the Piko (Gemini) prompt/payload builders.
Assembly `WorkplaceStudio.Core` (`WorkplaceStudio.Core.asmdef`) has `noEngineReferences: true` and only
references `Newtonsoft.Json.dll`, so the same sources also compile in the plain .NET test project
`desktop-tests/DesktopCoreTests.csproj` (`<Compile Include="../Assets/_Project/Desktop/Core/**/*.cs" />`).
Unity adapters live in `../Runtime` (documented separately) and call into this assembly.

## Interface
Paths and storage
- `StudioPaths` (`StudioPaths.cs`): `DataRoot`, `Projects`, `SettingsFile`, `RecentFile`, `Thumbnails`, `Library`, `TeamThumbnail(environmentId)`; env overrides `DataVariable = "WORKPLACE_STUDIO_DATA"`, `ProjectsVariable = "WORKPLACE_STUDIO_PROJECTS"`.
- `AtomicFile.WriteAllText(path, text)` (`AtomicFile.cs`).
- `LibraryIndex` (`LibraryIndex.cs`): `Load`, `Add`, `Remove` (also deletes unreferenced `<sha256>.png`), `FileOf` (`FormatVersion = 1`, `MaximumItems = 200`, `MaximumIndexBytes = 256 KB`).
- `ProjectStore.Open(directory)`, `ProjectStore.Save(directory, project, sourceModel, pendingVideos = null)`, `ProjectStore.Rename(directory, title)`, `ProjectStore.DeviceModel(sceneModel, sha256)` (`ProjectStore.cs`).
- `StudioSettings` with `Load(file)` / `Save(file)`; fields `defaultMode`, `playBuild`, `tourHome`, `reduceMotion`, `pikoLanguage`, `showPoints` (`StudioSettings.cs`).
- `RecentScenes` (`Touch`, `Forget`, `Load`, `Save`, `Keys`, `Last`, `Opened`, `Max = 50`) and `SceneKeys` (`Team`, `Folder`, `Same`) (`RecentScenes.cs`).
- `SceneTrash.Move / Restore / Purge`, `FolderName = ".trash"` (`SceneTrash.cs`).
- `SceneSource` (`Read`, `Write`, `Photo`, `Photos`, `Stages`, `ScenePy`, `SaveFromJob`, `Folder = "source"`, `StageCount = 7`), `SceneBuildRecord`, `SceneStageRecord`, `SceneJobSources` (`SceneSource.cs`).
- `SourceLocator.Find(engineRoot, project)`, `SourceLocator.Backfill(projectFolder, project, engineRoot)` (`SourceLocator.cs`).
- `GlbFiles.Validate / Sha256 / IsSha256 / Verify`, `MaximumBytes = 512 MB` (`GlbFiles.cs`).
- `HotspotVideo` (`FromYoutube`, `StageLocal`, `Validate`, `LocalFile`, `FileFilter`) (`HotspotVideo.cs`).
- `LocalPaths.ValidateRelative / Resolve`, `TrainingJson.Read / Write / Clone`, `TrainingValidation.Project / Editor / Camera / Vector / Text` (`TrainingValidation.cs`).

Data model
- `Pose`, `ModelTransform`, `Area`, `Hotspot`, `EditorDocument`, `Attribution`, `BedTraining`, `TrainingProject`, `Catalogue`, `ITrainingActions` (`TrainingData.cs`).
- Scene-wide training model (`Training.cs`): `LocalText` (`In(PikoLanguage)` falls back to the other language), `StepKinds`, `StepQuestion`, `TrainingStep`, `Training`, `TrainingLimits`, `IStepCatalogue`, `TrainingTargets.Using / Remove`; `TrainingProject.trainings` / `defaultTrainingId` (`TrainingData.cs`); `TrainingValidation.Training(training, project, catalogue)` (`TrainingValidation.cs`).
- `DefaultTraining` (`DefaultTraining.cs`): `Choose(project, packDefaults)` picks the training a scene offers: the project's `defaultTrainingId`, else the first pack default, else `Tour(project)`; a copy saved in the project under the same id wins. `Tour` (id `tour`) visits the first 64 points in `PointOrder`; it is empty without points and is never written into the project by these methods.
- `TrainingDraftPrompt` (`TrainingDraftPrompt.cs`): `BuildRequestJson(request, project, catalogue, revising, language)` is the Gemini body for the instructor's training request (JSON mode, temperature 0.2): a fixed English instruction that never holds the request, then one JSON text with the request (cut at 2000 characters, only a string value), the scene's vocabulary (devices with their catalogue actions and values, points), the training being revised and the limits. `Parse(responseText, project, catalogue, language)` never throws: it reads the JSON between the first `{` and the last `}`, checks every step alone (the scene's ids, the catalogue, `TrainingValidation.Training`), drops bad ones with a plain line ("Step 3 left out: ...") in `TrainingDraft.Dropped`, keeps the first 64 and lists the cut, puts every text in both languages and gives new step ids. `TrainingDraft` holds the `Training` and the `Dropped` lines.
- `TrainingEditing` (`TrainingEditing.cs`): the list operations of the training editor, engine-free: `Editable(project, training)` (the project's own copy under the same id; a pack's training or the tour is copied into `project.trainings` and the original is never touched), `NewStep(project, catalogue, kind, target)` (a device step starts with the first action of the device's kind and its first value), `Add`, `Move`, `Remove`, `Duplicate`, `DuplicateTraining`, `Create` (one starter `say` step so it validates), `Replace(training, draft)` and `Append(training, draft)` (cut at 64 steps), `NewStepId`. Limits (64 steps, 32 trainings) throw `InvalidDataException`; bad indexes change nothing.
- Step catalogue (`StepCatalogue.cs`): `StepAction` (with `Satisfied` delegate, `:14`), `StepCatalogue` (`Add`, `For(kind)`, `Accepts`, `Satisfied(kind, action, value, state)` `:31`; a step without settings accepts only value 0), `CompositeRules` (first non-null mistake code, every set sees every action). Pack content and rules are in `Packs/` (see `Packs/README.md`).
- `TrainingMigration.Upgrade(project)` (`TrainingMigration.cs`): converts formatVersion 1 `bedTrainings` and `bedExams` into `trainings` (`EquipmentDefinition.task` stays on its device: it is the practice room's drill), sets `formatVersion = 2`, returns true only when it converted; `ProjectStore.Open`, `Save` and `Rename` call it. A bed exam equal to a lesson (title, bed, degrees, request) marks that lesson's step `exam = true` instead of adding a training. Text goes into `en`.
- `TrainingRun` (`TrainingRun.cs`): engine-free run of one `Training` in `TrainingMode.Training` or `Exam`; `IStepRules.Check / Reset` lets a pack judge device actions. Ordered runs report `early`, `done`, `wrong`; `Refused(equipmentId, action)` (`:85`) judges refused device actions in ordered runs only (early/wrong scored, done reported via `Mistake` without scoring); wrong answers report `answer`; pack codes pass through. Exam mode scores only `exam = true` steps and `Start()` throws without them. The end event is `RunFinished` (the bool property is `Finished`).
- `TrainingRun.DeviceActed` in ordered runs: a report on the current step's device and action whose value moves toward the step's value (or is the first one) is an adjustment, not `wrong`. `StepCatalogue.ValueOf(kind, action, state)` gives the setting a device is at (`StepCatalogue.cs`).
- `LibraryItem` (`LibraryItem.cs`): serializable index entry of a shared library part (`id`, `kind`, `equipmentKind`, `file`, `sha256`, `sourceScene`, `title`, `mount`); content packs return these.
- `AreaHierarchy.Children / Path / Move / Reorder / Remove` (`AreaHierarchy.cs`).
- `EquipmentDefinition` (`librarySha256` for scene-cut devices), `EquipmentAction`, `EquipmentState`, `EquipmentEvent`, `EquipmentRejection`, `EquipmentSession` (`Execute`, `Read`, `KindOf(id)` `:257`, `Add`, `Remove`, `StartBedTraining`, `Supports`, events `Performed` / `Rejected`), `WasteItems`, `BloodPressureReadings`, `MonitorAlarms` (`EquipmentSession.cs`).
- `DeviceLibrary` (`All`, `FromScenes`, `Find`, `Create`, `Validate`, `NodeName`, `NodePrefix = "LIB_"`), `LibraryDevice` (`WholeModel`), `DevicePlacement`, `DeviceMount` (`DeviceLibrary.cs`).

Practice tasks
- `EquipmentPracticeGuide.For(device)` and subclasses `PumpPracticeGuide`, `BedPracticeGuide`, `MonitorPracticeGuide`, `CallPracticeGuide`, `OxygenPracticeGuide`, `HygienePracticeGuide`, `WastePracticeGuide`, `BloodPressurePracticeGuide`; `PracticeChoice`, `PracticeHint`, `HandHygiene`, `PracticeHintSubject` (`EquipmentPracticeGuide.cs`).
- `CustomPracticeGuide` (`CustomPracticeGuide.cs`); `BedTask`, `PracticeTaskStep` (`BedTask.cs`).
- `PracticeTasks.For(kind)`, `PracticeTaskCatalogue` (with `Satisfied(action, value, state)` `:116`), `PracticeStepType`, `HandHygieneMoments`, `PracticeTasks.CleanHands`, `PracticeTasks.MaximumSteps = 12` (`PracticeTasks.cs`). (`CockpitPracticeGuide.cs` is deleted.)

Scene screen / Studio UI logic
- `SceneEngine` (`Locate`, `IsEngine`, `Python`, `Arguments`, `ReviseArguments`, `CanRevise`, `Quote`, `Variable = "WORKPLACE_SCENE_ENGINE"`), `SceneJob` (`Apply`, `Exited`), `SceneStage` (`SceneEngine.cs`).
- `SceneLibrary.Build / KindOf / Details / Opened / KindText / Ago`, `SceneEntry`, `SceneKind`, `HomeBackdrop.Choose` (`SceneLibrary.cs`).
- `SceneActions.For`, `EngineState`, `SceneAction`, `ActionState` (`SceneActions.cs`).
- `SceneVersions.Next / Rebuilt / BaseOf / VersionOf` (`SceneVersions.cs`).
- `PointClusters.Group`, `MarkerCluster`, `PointMove.Choose`, `ClusterApproach.For`, `PointOrder.For` (`ScenePoints.cs`).
- `Easing`, `CloseUpPose` (`For`, `Framed`, `Project`, `InFrame`) (`StudioCamera.cs`).
- `ScreenPoint`, `ScreenSize`, `ScreenRect`, `CardPlacement.Place / Dock`, `CurtainShade.Alpha` (`StudioLayout.cs`).

Piko assistant
- `PikoAiConfig` (`Load`, `StoreKey`, `HasStoredKey`, `KeyFromEnvironment`, `NormalizeModel`, `ConfigFilePath`, `DefaultModel = "gemini-3.5-flash"`, `FallbackModel`), `PikoLearningState`, `PikoGeminiPayload` (`BuildSystemInstruction`, `BuildRequestJson`, `ParseResponseText`, `ExtractGotoHotspot`, `IsQuizIntent`, `ReadErrorMessage`), `PikoChatMessage` (`TrainingData.cs`).
- `PikoText.Get / Format / Parse / Code`, `PikoLanguage` (`PikoText.cs`).

## Invariants
- Core must stay free of `UnityEngine` (`WorkplaceStudio.Core.asmdef: noEngineReferences`) and compile under C# 9 with warnings as errors (`desktop-tests/DesktopCoreTests.csproj: LangVersion 9.0, TreatWarningsAsErrors`).
- Saved coordinates are right-handed, Y-up; only the Unity adapter mirrors X (`TrainingData.cs:12-13`).
- `ProjectStore.Save` validates and copies the scene model, each distinct `librarySha256` device GLB (via `ProjectStore.DeviceModel`), and every hotspot video first; `project.json` is published last (`ProjectStore.cs`).
- Model files are content-addressed as `assets/<sha256>.glb` (`ProjectStore.cs:23`); local videos as `assets/video-<sha256><ext>` (`HotspotVideo.cs:15`). An existing file is verified, never overwritten. `LibraryIndex` follows the same rule for `<Library>\<sha256>.glb`, keeps at most 200 items, and validates every `LibraryItem` (`id`, `title`, `equipmentKind`, `sha256`, `file`, `sourceScene`, `mount`).
- Every project-relative path goes through `LocalPaths.Resolve`: no rooted paths, `:`, `..`, `.`, empty segments, NUL, paths escaping the root, or reparse points (`TrainingValidation.cs:138-157`).
- GLB files must be GLB 2.0, at most 512 MB, self-contained (no `uri` in `buffers`/`images`), at most 20000 nodes, and match `modelSha256` (`GlbFiles.cs:14-58`).
- Size caps on reads: `project.json` 2 MB (`ProjectStore.cs:12`, `TrainingValidation.cs:20`), `studio-settings.json` 64 KB (`StudioSettings.cs:25`), `recent.json` 256 KB (`RecentScenes.cs:48`), `library.json` 256 KB (`LibraryIndex.cs`), `source/build.json` 256 KB (`SceneSource.cs:50`), `piko-ai.json` 64 KB (`TrainingData.cs:192`).
- `formatVersion` is 1 or 2 (new projects are 2) and `schemaVersion == 1`; `bedTrainings` and `bedExams` are read but never written (`ShouldSerialize… => false`); `EquipmentDefinition.task` (drill data) is read and written, and `TrainingJson.Clone` copies them by hand so Runtime keeps them in memory until it moves to `trainings`; at most 32 areas, 100 hotspots, 64 equipment items; area hierarchy has no cycles (`TrainingValidation.cs:47-118`).
- Settings, recent list, build record and Piko config loaders fall back to defaults on IO/JSON errors instead of throwing (`StudioSettings.cs:28`, `RecentScenes.cs:59`, `SceneSource.cs:53`, `TrainingData.cs:198`).
- An API key taken from `GEMINI_API_KEY` / `PIKO_API_KEY` is kept in memory only and never written (`TrainingData.cs:151-165`).
- `SceneSource.SaveFromJob` never overwrites an existing photo, stage shot, `scene.py` or `build.json` (`SceneSource.cs:82-115`).
- `SceneTrash.Move` accepts only direct, non-dot children of the Projects folder and refuses the open scene (`SceneTrash.cs:20-23`).
- `EquipmentAction` values are append-only so saved/compared values keep their meaning (`EquipmentSession.cs:16`).
- `RecentScenes` keeps at most 50 entries, keys compare case-insensitively (`RecentScenes.cs:12`, `:78`).
- A scene has at most 32 trainings with unique ids; a training has 1..64 steps with unique ids, text at most 2000 chars per language, 2..4 choices per question with an in-range answer; `visit` steps target a hotspot id, `device` steps an equipment id or `CockpitChecklist.EquipmentId` (using `CockpitChecklist.Definition()` when absent); `kind == "cockpit"` in `equipment` is allowed for library devices only (`TrainingValidation.cs`). `TrainingValidation.Project` passes no catalogue, so action/value rules are skipped there. Old `bedTrainings`/`bedExams` are untouched.
- Practice tasks have 1..12 steps and only step types/values from the device catalogue (`PracticeTasks.cs:124-136`, `BedTask.cs:125-137`).
- (Documentation incomplete: per-device step rules read at declaration level only: `EquipmentPracticeGuide.cs:260-775`, `PracticeTasks.cs:131-235`, `PracticeTasks.cs:261-612`. These ranges contain no file, process or network calls.)

## Side Effects
File-system writes (format: `WRITE: file:line | what | destination`). Concrete roots:
`DataRoot` = `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio` unless `WORKPLACE_STUDIO_DATA` is set;
`Projects` = `<DataRoot>\Projects` unless `WORKPLACE_STUDIO_PROJECTS` is set (`StudioPaths.cs:15-17`).
Callers named below are in `../Runtime`.

- WRITE: `AtomicFile.cs:15` | creates the parent folder | folder of the target file
- WRITE: `AtomicFile.cs:19` | temporary file `.<name>.<guid>.tmp`, flushed to disk | same folder as the target
- WRITE: `AtomicFile.cs:24-25,32-39` | `File.Replace` (no backup; retried up to 20 times 100 ms apart while another process holds the old file) or `File.Move` onto the target | target path
- WRITE: `AtomicFile.cs:27` | deletes a leftover temporary file | same folder as the target
- WRITE: `StudioSettings.cs:38` | `studio-settings.json` via `AtomicFile` | `<DataRoot>\studio-settings.json` (`StudioPaths.SettingsFile`; callers `DesktopStudioHost.cs:69`, `DesktopScenePreview.cs:204`)
- WRITE: `RecentScenes.cs:62` | `recent.json` via `AtomicFile` | `<DataRoot>\recent.json` (`StudioPaths.RecentFile`; callers `DesktopStudioHost.cs:401`, `Studio/ScenesLibrary.cs:461`)
- WRITE: `TrainingData.cs:159` | rewrites `piko-ai.json` when an old model name is migrated on load | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json`
- WRITE: `TrainingData.cs:176` | `StoreKey` saves (or clears) the Gemini API key in plain text | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json` (caller `Studio/SettingsWindow.cs:109`)
- WRITE: `TrainingData.cs:204-206` | creates the folder, then writes `{apiKey, model}` via `AtomicFile` | `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\piko-ai.json`. Note: `PikoAiConfig.ConfigFilePath` (`TrainingData.cs:136-138`) is hard-coded and ignores `WORKPLACE_STUDIO_DATA`, unlike every `StudioPaths` file.
- WRITE: `ProjectStore.cs:24` | creates the project folder | `<Projects>\<32-hex guid>\` for a new project (caller `DesktopBootstrap.cs:706`) or the open project's folder
- WRITE: `ProjectStore.cs:26` | creates `assets\` | `<project>\assets\`
- WRITE: `ProjectStore.cs` (`CopyGlb`) | copies the scene model and each distinct `librarySha256` device GLB to a temporary file, verifies, and moves into place | `<project>\assets\<sha256>.glb` (via `<project>\assets\<sha256>.glb.<guid>.tmp.glb`, temporary deleted in `finally`)
- WRITE: `ProjectStore.cs:46` | copies each pending hotspot video (via `HotspotVideo.CopyToProject`) | from `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>` (staging dir chosen at `DesktopHotspotVideo.cs:49`) to `<project>\assets\video-<sha256><ext>`
- WRITE: `ProjectStore.cs:71` | temporary manifest, flushed to disk | `<project>\project-<guid>.tmp`
- WRITE: `ProjectStore.cs:75` | `File.Replace` onto `project.json`, keeping the old manifest as a backup | `<project>\project.json`, backup `<project>\project.previous.json`
- WRITE: `ProjectStore.cs:76` | first save: moves the temporary manifest into place | `<project>\project.json`
- WRITE: `ProjectStore.cs:78` | deletes a leftover temporary manifest | `<project>\project-<guid>.tmp`
- WRITE: `ProjectStore.cs:63` | `Rename` rewrites the manifest with the new title (same path as above, same backup) | `<project>\project.json`, `<project>\project.previous.json` (caller `Studio/ScenesLibrary.cs:402`)
- WRITE: `HotspotVideo.cs:66` | `StageLocal` copies a chosen video into the staging folder | `%TEMP%\WorkplaceStudio-video-<guid>\assets\video-<sha256><ext>` (caller `DesktopHotspotVideo.cs:50`)
- WRITE: `HotspotVideo.cs:79` | creates the target folder | parent of the video target
- WRITE: `HotspotVideo.cs:83` | copies the video to a temporary file | `<target>.<guid>.tmp`
- WRITE: `HotspotVideo.cs:85` | moves the verified copy into place | `...\assets\video-<sha256><ext>` (staging or project)
- WRITE: `HotspotVideo.cs:88` | deletes the temporary copy | `<target>.<guid>.tmp`
- WRITE: `SceneSource.cs:57` | `build.json` (mode, request, photos, stages, version, derivedFrom, atelierJob) via `AtomicFile` | `<project>\source\build.json`
- WRITE: `SceneSource.cs:87` | creates `source\` | `<project>\source\`
- WRITE: `SceneSource.cs:99` | copies job photos (`.jpg/.jpeg/.png/.webp`) | `<project>\source\photo<ext>`, `photo-2<ext>`, ... (caller `DesktopPhotoScene.cs:430` with the engine's `studio_dir`)
- WRITE: `SceneSource.cs:107` | copies stage shots 1..7 | `<project>\source\stage-<n>.jpg`
- WRITE: `SceneSource.cs:113` | copies the Blender script from the engine job folder | `<project>\source\scene.py`
- WRITE: `SceneSource.cs:116` | writes `build.json` only if it is missing | `<project>\source\build.json`
- WRITE: `SourceLocator.cs:41` | `Backfill` copies sources of older scenes found in the engine's output into the project via `SceneSource.SaveFromJob` | `<project>\source\...` (caller `DesktopStudioHost.cs:117`); read from `<engineRoot>\output\_atelier\<job>\{photo.jpg, request.txt, events.jsonl, stages\<n>.jpg, scene.py, out\scene.glb}`, `<engineRoot>\output\<environmentId>\ai_report.json`, `<engineRoot>\output\_uploads\<photo>`, `<engineRoot>\samples\<photo>`
- WRITE: `SceneTrash.cs:25` | creates the trash folder | `<Projects>\.trash\`
- WRITE: `SceneTrash.cs:29` | moves a deleted scene folder into the trash | `<Projects>\.trash\<name>@<yyyyMMddTHHmmssZ>[-n]` (caller `Studio/ScenesLibrary.cs:431`)
- WRITE: `SceneTrash.cs:44` | moves a trashed folder back (Undo) | `<Projects>\<name>`, or `<name>-restored[-n]` on collision (caller `Studio/ScenesLibrary.cs:448`)
- WRITE: `SceneTrash.cs:59` | recursively deletes trashed scenes older than `maxAge` | `<Projects>\.trash\<name>@<stamp>` (caller `DesktopBootstrap.cs:87` passes 30 days, on a background task)
- WRITE: `LibraryIndex.cs` | `Add` copies verified GLB via temporary file and writes `library.json` via `AtomicFile` | `<Library>\<sha256>.glb` (via `.<sha256>.glb.<guid>.tmp.glb`) and `<Library>\library.json`
- WRITE: `LibraryIndex.cs` | `Remove` updates `library.json` via `AtomicFile` and deletes unreferenced GLB and PNG | `<Library>\library.json`, `<Library>\<sha256>.glb`, `<Library>\<sha256>.png`
- Path only, written elsewhere: `StudioPaths.Thumbnails` / `TeamThumbnail(id)` = `<DataRoot>\Thumbnails\<environmentId>.jpg` (`StudioPaths.cs:20-26`), `StudioPaths.Library` = `<DataRoot>\Library` (`StudioPaths.cs`); `SceneLibrary` reads `<project>\thumbnail.jpg` (`SceneLibrary.cs:111`). Core never writes thumbnails.
- Environment reads: `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (`StudioPaths.cs:30`), `GEMINI_API_KEY`, `PIKO_API_KEY` (`TrainingData.cs:183-184`). `SceneEngine.Variable` names `WORKPLACE_SCENE_ENGINE`, but the caller reads it.
- Process launch: none in Core. `SceneEngine.Arguments` / `ReviseArguments` build the `python -m web.engine run|revise ...` command line for `<engineRoot>\.venv\Scripts\python.exe` (`SceneEngine.cs:19`, `:52-73`); the launch is in `../Runtime`.
- Network: none in Core. `PikoGeminiPayload.BuildRequestJson` and `TrainingDraftPrompt.BuildRequestJson` build the Gemini request bodies; the HTTP call is `GeminiClient` in `../Runtime`.
- No registry or PlayerPrefs access.
- MSIX note: when the app runs packaged, Windows may redirect `%LOCALAPPDATA%` writes into the package's private `LocalCache`, so the concrete `DataRoot` can differ from the path above.

## Verification
- Run: `powershell -File desktop-tools/Test-Core.ps1` (runs `dotnet run --project desktop-tests/DesktopCoreTests.csproj`)
- Unity EditMode tests: `powershell -File desktop-tools/Test-Unity.ps1`
