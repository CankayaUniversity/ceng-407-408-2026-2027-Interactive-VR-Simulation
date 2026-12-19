# desktop-tests (DesktopCoreTests)

## Overview
Standalone .NET console test harness (`DesktopCoreTests.csproj`) that compiles `../Assets/_Project/Desktop/Core/**/*.cs` directly without Unity (`<TargetFramework>net10.0</TargetFramework>`, `<LangVersion>9.0</LangVersion>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<OutputType>Exe</OutputType>`, `DesktopCoreTests.csproj:3-8,11`) and exercises all engine-free domain, storage, simulation, practice-guide, studio-shell, scene-screen, and Piko logic. It also uses Roslyn (`Microsoft.CodeAnalysis.CSharp`, `DesktopCoreTests.csproj:13-14`) to syntax-check every Unity C# source file under `Assets/_Project/Desktop/` against C# 9 (`Program.cs:959-967`).

## Interface
Project and test sources
- `DesktopCoreTests.csproj` (`:1-16`): executable console project referencing `Newtonsoft.Json` 13.0.3 and MSBuild's Roslyn assemblies; compiles Core sources as linked `Core/*.cs`. Because `<OutputType>Exe</OutputType>` has no `Microsoft.NET.Test.Sdk` or xUnit/NUnit adapter, it is run with `dotnet run`, not `dotnet test`:
  - `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- <repoRoot>` (or `powershell -File desktop-tools/Test-Core.ps1`).
  - Returns exit code `0` when `failed == 0`, else `1` (`Program.cs:969`), printing `PASS <title>` / `FAIL <title>: <message>` and a summary line (`Program.cs:18-19,968`).
- `Program.cs` (`static partial class Program`, `:10-970`):
  - Harness helpers: `Check`, `Reject`, `Test`, `Sample`, `WriteGlb`, `Main(string[] args)` (`:14-43`).
  - GLB & storage tests (`:46-218`): GLB 2.0 header/digest, LFS pointer/truncation/external-URI rejection, JSON round-trip & validation, area hierarchy move/reparent/remove, `LocalPaths.Resolve` traversal guards, `ProjectStore.Save`/`Open` backups and corruption detection, `HotspotVideo` local staging & YouTube URL validation, `DesktopCatalogue.json` & nursing-room equipment/bed-exam migration tests.
  - Equipment & practice-guide tests (`:219-874`): `EquipmentSession` guards for pump, monitor, bed, call, oxygen, hygiene, waste, and BP; standard & custom `EquipmentPracticeGuide` / `PracticeTasks` / `BedTask` workflows; `DeviceLibrary` floor/wall placement; Piko immediate waste hints, 2-mistake hints, bed step hints, and streak reset.
  - Bundled GLB asset validation (`:875-880`): validates local GLBs under `web-editor/public/...` and `desktop-content/...` when present, printing `SKIP` if absent.
  - Piko & scene-engine tests (`:881-950`): `PikoLearningState` quiz unlock, `PikoGeminiPayload` request/response/goto parsing, `SceneEngine.Quote`/`Arguments`/`Locate`, `SceneJob` event stream parsing.
  - Roslyn C# 9 syntax gate (`:959-967`): parses every `Assets/_Project/Desktop/**/*.cs` file with `LanguageVersion.CSharp9` and symbols `UNITY_EDITOR`, `UNITY_EDITOR_WIN`, `UNITY_STANDALONE_WIN`, `UNITY_6000_0_OR_NEWER`.
- `StudioCoreTests.cs` (`StudioCoreTests`, `:10-522`):
  - Settings, recents, atomic writes, and `StudioPaths` env-var overrides (`:12-69`).
  - `SceneSourceTests` (`:127-195`): `SceneSource.SaveFromJob`/`Read` and `SourceLocator.Find`/`Backfill` for Atelier and Fast engine outputs.
  - `SceneLibraryTests` (`:197-272`): `SceneLibrary.Build`, broken-project repair reporting, `HomeBackdrop.Choose`, relative time & detail formatting.
  - `VersionAndActionTests` (`:274-338`): `SceneVersions` naming & 100-char truncation, `EngineState.Describe`, `SceneActions.For`.
  - `TrashAndRenameTests` (`:340-395`): `SceneTrash.Move`/`Restore`/`Purge` (30-day cutoff) and `ProjectStore.Rename`.
  - `CameraAndLayoutTests` (`:397-445`): `Easing`, `CloseUpPose.For`/`Framed`/`Project`, `CardPlacement.Place`, `CurtainShade.Alpha`.
  - `ReviseCommandTests` (`:447-466`): `SceneEngine.ReviseArguments`/`CanRevise` and `SceneJob` revision results.
  - `PikoLanguageTests` (`:468-522`): `PikoText` EN/TR parity, regex audit of `Assets/_Project/Desktop/Runtime/PikoPortrait.cs` (`:480-488`), language-aware Gemini prompts, and `PikoAiConfig` env-key non-persistence.
- `CockpitCoreTests.cs` (`CockpitCoreTests`, `:11-342`; helper `TakeoffRun`/`Takeoff` `:344-373`): cockpit checklist steps, order/already-done/airspeed guards, reset, pose, EN/TR `CockpitText`, route/dials/recognition/dial-faces, and guide tests driving `TrainingRun` with `CockpitRules` and `CockpitTraining.Feedback`/`Nudge`.
- `TrainingRunTests.cs` (`TrainingRunTests`, `:27-142`): `TrainingRun` ordered/unordered matching, adjustments toward a step's value not counted (`OrderedAdjustingTowardTheValueIsNoMistake`), exam scoring/requirements, questions, `IStepRules`, pass/fail thresholds, `Say`/`Visit` steps, and `RefusedJudgesOrderedRunsOnly` (`:125-141`).
- `StepCatalogueTests.cs` (`StepCatalogueTests`, `:28-102`): `StepCatalogue.Accepts`, `CockpitTraining.Default` validity, `CockpitRules` late rotation, `NursingRules` hygiene, `CompositeRules`, and `CatalogueSatisfiedByState` (`:88-101`, `StepCatalogue.Satisfied` and `EquipmentSession.KindOf`).
- `DefaultTrainingTests.cs` (`DefaultTrainingTests`): `DefaultTraining.Choose` order (saved default, pack default, tour, edited copies) and the tour's point order, 64-step cap and validity.
- `LibraryDeviceTests.cs` (`LibraryDeviceTests`): `ACockpitDeviceValidates`, `CockpitStepsSaveWithoutAnEquipmentEntry`, `AProjectKeepsItsOwnCopyOfALibraryModel` (cockpit library entry validation, training steps targeting `cockpit`, and `ProjectStore` device GLB copying/fallback).
- `TrainingDraftTests.cs` (`TrainingDraftTests`): `TrainingDraftPrompt` and `TrainingEditing`: `PromptListsOnlySceneVocabulary`, `DraftParseRejectsBadSteps` (non-JSON, unknown target/action, a 2001-character text, 500 steps keep 64, wrong types, deep nesting, a 3 MB reply: never throws), `DraftFillsBothLanguages`, `ARequestCannotChangeTheRules`, `AppendKeepsExisting`, `ReplaceSwaps`, `EditingAPackTrainingMakesACopy` (also the list operations and the 64-step / 32-training limits).
- `TrainingMigrationTests.cs` (`TrainingMigrationTests`): formatVersion 1 to 2 conversion of bed lessons and exams, device tasks kept on their device (`MigratesDeviceTask`), every migrated step finishable from device state (`MigratedTrainingsCanFinish`) (fixture `fixtures/v1-bed-and-task.json`), idempotence, no duplicate exam copies, and `ProjectStore.Save` writing v2 while `project.previous.json` keeps the v1 text.
- `SceneScreenCoreTests.cs` (`SceneScreenCoreTests`, `:10-98`): `showPoints` setting persistence, `PointClusters.Group`, `PointOrder.For`, `CloseUpPose.InFrame`, `PointMove.Choose`, `ClusterApproach.For`, and `CardPlacement.Dock`.
- `LibraryIndexTests.cs` (`LibraryIndexTests`): `IndexRoundTrip` (including `<sha256>.png` cleanup on `Remove`), `IndexRejectsOversizedJson`, and `IndexNeverOverwritesGlb` covering `StudioPaths.Library` and `LibraryIndex`.

## Invariants
- Compiles all `WorkplaceStudio.Core` sources under C# 9 with `TreatWarningsAsErrors = true` and zero Unity references (`DesktopCoreTests.csproj:5-11`).
- `Main` resolves `root = Path.GetFullPath(args.Length > 0 ? args[0] : Directory.GetCurrentDirectory())` (`Program.cs:43`), expecting `Assets/_Project/Desktop/Resources/DesktopCatalogue.json` (`:157`) and `Assets/_Project/Desktop/Runtime/PikoPortrait.cs` (`StudioCoreTests.cs:482`) under `root`.
- `PikoLanguageTests` enforces that every `T("key")` call in `PikoPortrait.cs` exists in `PikoText.Keys` and no string literal in `PikoPortrait.cs` contains Turkish diacritics (`StudioCoreTests.cs:480-488`).
- Environment variables mutated during tests (`WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` at `StudioCoreTests.cs:53-68` and `LibraryDeviceTests.cs`, and `GEMINI_API_KEY` at `StudioCoreTests.cs:503-520`) are restored in `finally` blocks.
- Temporary test workspaces created in `<repoRoot>\Builds\DesktopCoreTests\<guid>\` (`Program.cs:44`) and `%TEMP%\workplace-scene-engine-<guid>\` (`Program.cs:918-923`) are **not** deleted on exit.

## Side Effects
Concrete roots: `<temp>` = `<repoRoot>\Builds\DesktopCoreTests\<32-hex guid>` (`Program.cs:43-44`).

File-system writes:
- WRITE: `Program.cs:35-39` | `WriteGlb` creates binary GLB 2.0 fixture via `BinaryWriter(File.Create(file))` (called at `:45` for `model.glb`, `:56` for `external.glb`) | `<temp>\model.glb`, `<temp>\external.glb`
- WRITE: `Program.cs:44` | `Directory.CreateDirectory` creates per-run scratch directory (not deleted on exit) | `<temp>\`
- WRITE: `Program.cs:49-50` | `File.WriteAllText` and `File.WriteAllBytes` write invalid LFS-pointer and truncated GLB fixtures | `<temp>\pointer.glb`, `<temp>\truncated.glb`
- WRITE: `Program.cs:108` | `ProjectStore.Save` writes portable project fixture | `<temp>\saved\`
- WRITE: `Program.cs:117` | `File.WriteAllBytes` writes dummy MP4 video source | `<temp>\demo.mp4`
- WRITE: `Program.cs:120` | `HotspotVideo.StageLocal` copies dummy video into staging folder | `<temp>\video-staging\assets\video-<sha256>.mp4`
- WRITE: `Program.cs:121` | `File.Delete` removes original dummy MP4 after staging | `<temp>\demo.mp4`
- WRITE: `Program.cs:123,128` | `ProjectStore.Save` writes project with local video then YouTube update | `<temp>\with-video\`
- WRITE: `Program.cs:144` | `ProjectStore.Save` (twice) writes manifest and `project.previous.json` backup | `<temp>\backup\`
- WRITE: `Program.cs:149-150` | `ProjectStore.Save` writes project and tests rejection without overwrite | `<temp>\preserved\`
- WRITE: `Program.cs:154-155` | `ProjectStore.Save` + `File.WriteAllText` corrupts saved model asset in place | `<temp>\corrupt\`
- WRITE: `Program.cs:170,178` | `ProjectStore.Save` saves nursing-room project fixture | `<temp>\nursing\`
- WRITE: `Program.cs:194,198` | `ProjectStore.Save` saves migrated independent-exam project fixture | `<temp>\independent-exams\`
- WRITE: `Program.cs:920-921` | `Directory.CreateDirectory` creates fake engine & app directories outside repo (not deleted on exit) | `%TEMP%\workplace-scene-engine-<guid>\{ai3d\web,ai3d\.venv\Scripts,WorkplaceStudio-Windows\WorkplaceStudio-Windows}`
- WRITE: `Program.cs:923` | `File.WriteAllText` writes empty `engine.py` and `python.exe` sentinel files | `%TEMP%\workplace-scene-engine-<guid>\ai3d\{web\engine.py,.venv\Scripts\python.exe}`
- WRITE: `StudioCoreTests.cs:17-18` | `File.WriteAllText` writes corrupt/invalid settings JSON fixtures | `<temp>\settings.json`
- WRITE: `StudioCoreTests.cs:20` | `StudioSettings.Save` writes settings JSON via `AtomicFile` | `<temp>\settings.json`
- WRITE: `StudioCoreTests.cs:32` | `RecentScenes.Save` writes recent-scenes JSON via `AtomicFile` | `<temp>\recent\recent.json`
- WRITE: `StudioCoreTests.cs:35` | `File.WriteAllText` writes corrupt recent-scenes fixture | `<temp>\recent\recent.json`
- WRITE: `StudioCoreTests.cs:41-42` | `Directory.CreateDirectory` + `AtomicFile.WriteAllText` tests atomic replacement | `<temp>\atomic\a.json`
- WRITE: `StudioCoreTests.cs:83` | `UserProject` calls `ProjectStore.Save` for test projects under `sources`, `library`, `broken`, `backdrop`, `versions`, `trash-*`, `rename` | `<temp>\<suite>\Projects\<name>\`
- WRITE: `StudioCoreTests.cs:104` | `Bytes` calls `Directory.CreateDirectory` + `File.WriteAllText` for fixture photos, scripts, reports, thumbnails, and corrupt manifests | `<temp>\{sources,library,broken,backdrop}\...`
- WRITE: `StudioCoreTests.cs:111` | `AtelierJob` calls `Directory.CreateDirectory` + `File.Copy` to populate fake Atelier job model | `<temp>\sources\engine-*\output\_atelier\<id>\out\scene.glb`
- WRITE: `StudioCoreTests.cs:123` | `AtelierJob` calls `File.WriteAllLines` to write fake Atelier event log | `<temp>\sources\engine-*\output\_atelier\<id>\events.jsonl`
- WRITE: `StudioCoreTests.cs:129` | `Directory.CreateDirectory` creates `sources` suite folder | `<temp>\sources\`
- WRITE: `StudioCoreTests.cs:136,143` | `SceneSource.SaveFromJob` copies job photos, stage shots, `scene.py`, and `build.json` | `<temp>\sources\Projects\from-job\source\`
- WRITE: `StudioCoreTests.cs:189,191` | `SourceLocator.Backfill` + `File.WriteAllText` backfills and checks non-overwrite of `source\` | `<temp>\sources\Projects\backfill\source\`
- WRITE: `StudioCoreTests.cs:208,334` | `SceneSource.Write` writes `build.json` records | `<temp>\{library,versions}\Projects\recorded\source\build.json`
- WRITE: `StudioCoreTests.cs:210` | `Directory.CreateDirectory` creates empty project folder fixture | `<temp>\library\Projects\empty\`
- WRITE: `StudioCoreTests.cs:232` | `Directory.Delete(..., true)` deletes `assets\` to simulate missing model | `<temp>\broken\Projects\missing\assets\`
- WRITE: `StudioCoreTests.cs:346,364,371-372,379-380` | `SceneTrash.Move` moves test projects into `.trash\` (rejections also tested at `:353-358`) | `<temp>\trash-*\Projects\.trash\<name>@<stamp>[-n]`
- WRITE: `StudioCoreTests.cs:348,365,374` | `SceneTrash.Restore` moves trashed projects back | `<temp>\trash-*\Projects\<name>[-restored]`
- WRITE: `StudioCoreTests.cs:364,381` | `Directory.CreateDirectory` creates collision and unstamped trash fixtures | `<temp>\trash-restore\Projects\scene`, `<temp>\trash-purge\Projects\.trash\no-stamp`
- WRITE: `StudioCoreTests.cs:382` | `SceneTrash.Purge` recursively deletes expired trash entry | `<temp>\trash-purge\Projects\.trash\old@<stamp>`
- WRITE: `StudioCoreTests.cs:389` | `ProjectStore.Rename` updates `project.json` (+ `project.previous.json`; rejections tested at `:392`) | `<temp>\rename\Projects\scene\project.json`
- WRITE: `StudioCoreTests.cs:509,512,518` | `PikoAiConfig.StoreKey` writes/clears API key JSON | `<temp>\piko\piko-ai.json`
- WRITE: `StudioCoreTests.cs:513-514,517` | `File.WriteAllText` writes legacy model config + `PikoAiConfig.Load` migrates model name on disk | `<temp>\piko\piko-ai.json`
- WRITE: `SceneScreenCoreTests.cs:16` | `StudioSettings.Save` writes `showPoints = false` | `<temp>\points-settings.json`
- WRITE: `SceneScreenCoreTests.cs:18` | `File.WriteAllText` writes wrong-type `showPoints` JSON fixture | `<temp>\points-settings.json`
- WRITE: `LibraryIndexTests.cs` | `WriteGlb`, `File.WriteAllText`/`WriteAllBytes`, and `LibraryIndex.Add`/`Remove` write GLB and index fixtures | `<temp>\library-part.glb`, `<temp>\library-overwrite.glb`, `<temp>\library-*\`
- WRITE: `LibraryDeviceTests.cs` | `WriteGlb`, `LibraryIndex.Add`, `ProjectStore.Save`, and `Directory.Delete` write and clean library/project fixtures | `<temp>\library-cockpit-*.glb`, `<temp>\library-data-*\`, `<temp>\cockpit-steps-*\`, `<temp>\library-copy-*\`

Other side effects:
- Process launches: none.
- Network calls: none.
- Environment variables: temporarily sets and restores `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (`StudioCoreTests.cs:49-68`), and `GEMINI_API_KEY` (`StudioCoreTests.cs:503-520`).
- No `PlayerPrefs` or Windows Registry access.

## Verification
- Run directly: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .`
- Run via helper script: `powershell -File desktop-tools/Test-Core.ps1`
