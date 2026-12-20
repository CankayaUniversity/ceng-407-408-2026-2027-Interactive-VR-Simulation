# desktop-tests (DesktopCoreTests)

## Overview
Standalone .NET console test harness (`DesktopCoreTests.csproj`) that compiles `../Assets/_Project/Desktop/Core/**/*.cs` directly without Unity (`<TargetFramework>net10.0</TargetFramework>`, `<LangVersion>9.0</LangVersion>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<OutputType>Exe</OutputType>`, `DesktopCoreTests.csproj:3-8,11`) and exercises all engine-free domain, storage, simulation, practice-guide, studio-shell, scene-screen, and Piko logic. It also uses Roslyn (`Microsoft.CodeAnalysis.CSharp`, `DesktopCoreTests.csproj:13-14`) to syntax-check every Unity C# source file under `Assets/_Project/Desktop/` against C# 9 (`Program.cs`).

## Interface
Project and test sources
- `DesktopCoreTests.csproj`: executable console project referencing `Newtonsoft.Json` 13.0.3 and MSBuild's Roslyn assemblies; compiles Core sources as linked `Core/*.cs`. Because `<OutputType>Exe</OutputType>` has no `Microsoft.NET.Test.Sdk` or xUnit/NUnit adapter, it is run with `dotnet run`, not `dotnet test`:
  - `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- <repoRoot> [<tempBase>]` (or `powershell -File desktop-tools/Test-Core.ps1`). `<tempBase>` defaults to `<repoRoot>\Builds\DesktopCoreTests`.
  - Returns exit code `0` when `failed == 0`, else `1` (`Program.cs`), printing `PASS <title>` / `FAIL <title>: <message>` and a summary line (`Program.cs`).
- `Program.cs` (`static partial class Program`):
  - Harness helpers: `Check`, `Reject`, `Test`, `Sample`, `WriteGlb`, `Main(string[] args)`.
  - GLB & storage tests (`WriteGlb`, `GlbFiles`, `ProjectStore`, `HotspotVideo`, `TrainingValidation`, `AreaHierarchy`, nursing-room equipment/v1 migration): GLB 2.0 header/digest, LFS pointer/truncation/external-URI rejection, JSON round-trip & validation, area hierarchy move/reparent/remove, `LocalPaths.Resolve` traversal guards, `ProjectStore.Save`/`Open` backups and corruption detection, `HotspotVideo` local staging & YouTube URL validation, `DesktopCatalogue.json` & nursing-room equipment/bed-exam migration tests.
  - Equipment & practice-guide tests: `EquipmentSession` guards for pump, monitor, bed, call, oxygen, hygiene, waste, and BP; standard & custom `EquipmentPracticeGuide` / `PracticeTasks` / `BedTask` workflows; `DeviceLibrary` floor/wall placement; Piko immediate waste hints, 2-mistake hints, bed step hints, and streak reset.
  - Bundled GLB asset validation: validates local GLBs under `web-editor/public/...` and `desktop-content/...` when present, printing `SKIP` if absent.
  - Piko & scene-engine tests: `PikoLearningState` quiz unlock, `PikoGeminiPayload` request/response/goto parsing, `SceneEngine.Quote`/`Arguments`/`Locate`, `SceneJob` event stream parsing.
  - Roslyn C# 9 syntax gate: parses every `Assets/_Project/Desktop/**/*.cs` file with `LanguageVersion.CSharp9` and symbols `UNITY_EDITOR`, `UNITY_EDITOR_WIN`, `UNITY_STANDALONE_WIN`, `UNITY_6000_0_OR_NEWER`.
- `StudioCoreTests.cs` (`StudioCoreTests`):
  - Settings (including the `theme` value and `StudioSettings.IsDark`), recents, atomic writes, and `StudioPaths` env-var overrides.
  - `SceneSourceTests`: `SceneSource.SaveFromJob`/`Read` and `SourceLocator.Find`/`Backfill` for Atelier and Fast engine outputs.
  - `SceneLibraryTests`: `SceneLibrary.Build`, broken-project repair reporting, `HomeBackdrop.Choose`, relative time & detail formatting.
  - `VersionAndActionTests`: `SceneVersions` naming & 100-char truncation, `EngineState.Describe`, `SceneActions.For`.
  - `TrashAndRenameTests`: `SceneTrash.Move`/`Restore`/`Purge` (30-day cutoff) and `ProjectStore.Rename`.
  - `CameraAndLayoutTests`: `Easing`, `CloseUpPose.For`/`Framed`/`Project`, `CardPlacement.Place`.
  - `ReviseCommandTests`: `SceneEngine.ReviseArguments`/`CanRevise` and `SceneJob` revision results.
  - `PikoLanguageTests`: `PikoText` EN/TR parity, regex audit of `Assets/_Project/Desktop/Runtime/PikoPortrait.cs`, language-aware Gemini prompts, and `PikoAiConfig` env-key non-persistence, `ISecretStore` (`MemorySecrets`), and one-time `piko-ai.json` migration/delete persistence tests.
- `WorkspaceLookupTests.cs` (`WorkspaceLookupTests`) & `workspace-lookup-cases.json`: shared lookup fixture tests for `StudioPaths.Configure`, `Workspace`, `WorkspaceRule`, `DataRoot`, `Projects`, `EngineDir`, `Describe`, `PikoAiConfig.ConfigFilePath`, and `SourceLocator` workspace-first / `output\_atelier` fallback.
- `CockpitCoreTests.cs` (`CockpitCoreTests`; helpers `TakeoffRun`/`Takeoff`): cockpit checklist steps, order/already-done/airspeed guards, reset, pose, EN/TR `CockpitText`, route/dials/recognition/dial-faces, and guide tests driving `TrainingRun` with `CockpitRules` and `CockpitTraining.Feedback`/`Nudge`.
- `TrainingModelTests.cs` (`TrainingModelTests`): `LocalText` fallback, `TrainingValidation.Training` (unknown targets, 0/65-step caps, question shape, 2000-character limit), `TrainingValidation.Project` (33-training cap), and `TrainingTargets.Using` / `Remove` (including clearing `defaultTrainingId` when removed).
- `TrainingRunTests.cs` (`TrainingRunTests`): `TrainingRun` ordered/unordered matching, adjustments toward a step's value not counted (`OrderedAdjustingTowardTheValueIsNoMistake`), exam scoring/requirements, questions, `IStepRules`, pass/fail thresholds, `Say`/`Visit` steps, and `RefusedJudgesOrderedRunsOnly`.
- `StepCatalogueTests.cs` (`StepCatalogueTests`): `StepCatalogue.Accepts`, `CockpitTraining.Default` validity, `CockpitRules` late rotation, `NursingRules` hygiene, `CompositeRules`, and `CatalogueSatisfiedByState` (`StepCatalogue.Satisfied` and `EquipmentSession.KindOf`).
- `DefaultTrainingTests.cs` (`DefaultTrainingTests`): `DefaultTraining.Choose` order (saved default, pack default, tour, edited copies) and the tour's point order, 64-step cap and validity.
- `SplatPlyTests.cs` (`SplatPlyTests`): `SplatPly` header/size/math/importance-cut checks, `TrainingValidation` & JSON omission for splat fields, `ProjectStore.Save`/`Open`/`Rename`, `SceneTrash.Move`/`Restore`, and `SceneLibrary` missing-splat repair detection.
- `LibraryDeviceTests.cs` (`LibraryDeviceTests`): `ACockpitDeviceValidates`, `CockpitStepsSaveWithoutAnEquipmentEntry`, `AProjectKeepsItsOwnCopyOfALibraryModel` (cockpit library entry validation, training steps targeting `cockpit`, and `ProjectStore` device GLB copying/fallback).
- `TrainingDraftTests.cs` (`TrainingDraftTests`): `TrainingDraftPrompt` and `TrainingEditing`: `PromptListsOnlySceneVocabulary`, `DraftParseRejectsBadSteps` (non-JSON, unknown target/action, a 2001-character text, 500 steps keep 64, wrong types, deep nesting, a 3 MB reply: never throws), `DraftFillsBothLanguages`, `ARequestCannotChangeTheRules`, `AppendKeepsExisting`, `ReplaceSwaps`, `EditingAPackTrainingMakesACopy` (also the list operations and the 64-step / 32-training limits).
- `TrainingMigrationTests.cs` (`TrainingMigrationTests`): formatVersion 1 to 2 conversion of bed lessons and exams, device tasks kept on their device (`MigratesDeviceTask`), every migrated step finishable from device state (`MigratedTrainingsCanFinish`) (fixture `fixtures/v1-bed-and-task.json`), idempotence, no duplicate exam copies, and `ProjectStore.Save` writing v2 while `project.previous.json` keeps the v1 text.
- `SceneScreenCoreTests.cs` (`SceneScreenCoreTests`): `showPoints` setting persistence, `PointClusters.Group`, `PointOrder.For`, `CloseUpPose.InFrame`, `PointMove.Choose`, `ClusterApproach.For`, and `CardPlacement.Dock`.
- `LibraryIndexTests.cs` (`LibraryIndexTests`): `IndexRoundTrip` (including `<sha256>.png` cleanup on `Remove`), `IndexRejectsOversizedJson`, and `IndexNeverOverwritesGlb` covering `StudioPaths.Library` and `LibraryIndex`.

## Invariants
- Compiles all `WorkplaceStudio.Core` sources under C# 9 with `TreatWarningsAsErrors = true` and zero Unity references (`DesktopCoreTests.csproj`).
- `Main` resolves `root = Path.GetFullPath(args.Length > 0 ? args[0] : Directory.GetCurrentDirectory())` (`Program.cs`), expecting `Assets/_Project/Desktop/Resources/DesktopCatalogue.json` and `Assets/_Project/Desktop/Runtime/PikoPortrait.cs` under `root`.
- `PikoLanguageTests` enforces that every `T("key")` call in `PikoPortrait.cs` exists in `PikoText.Keys` and no string literal in `PikoPortrait.cs` contains Turkish diacritics (`StudioCoreTests.cs`).
- Environment variables mutated during tests (`BITIRME_WORKSPACE` in `WorkspaceLookupTests.cs`, `WORKPLACE_STUDIO_DATA` in `StudioCoreTests.cs`, `LibraryDeviceTests.cs`, and `WorkspaceLookupTests.cs`, `WORKPLACE_STUDIO_PROJECTS` in `StudioCoreTests.cs` and `WorkspaceLookupTests.cs`, `GEMINI_API_KEY` and `PIKO_API_KEY` in `StudioCoreTests.cs`) are restored in `finally` blocks.
- Temporary test workspaces created in `<tempBase>\<guid>\` (passed as second CLI arg, e.g. `<workspace>\test-results\desktop-core\` via `Test-Core.ps1`, else `<repoRoot>\Builds\DesktopCoreTests\<guid>\`) and `%TEMP%\workplace-scene-engine-<guid>\` are **not** deleted on exit.

## Side Effects
Concrete roots: `<temp>` = `<tempBase>\<32-hex guid>` (`args[1]`, defaulting to `<repoRoot>\Builds\DesktopCoreTests`; `Program.cs`).

File-system writes:
- WRITE: `Program.cs` | `WriteGlb` creates binary GLB 2.0 fixture via `BinaryWriter(File.Create(file))` (`model.glb`, `external.glb`) | `<temp>\model.glb`, `<temp>\external.glb`
- WRITE: `Program.cs` | `Directory.CreateDirectory` creates per-run scratch directory (not deleted on exit) | `<temp>\`
- WRITE: `Program.cs` | `File.WriteAllText` and `File.WriteAllBytes` write invalid LFS-pointer and truncated GLB fixtures | `<temp>\pointer.glb`, `<temp>\truncated.glb`
- WRITE: `Program.cs` | `ProjectStore.Save`, `File.WriteAllBytes`, `HotspotVideo.StageLocal`, `File.Delete`, `File.WriteAllText` write project, video staging, backup, corrupt-model, nursing, and migrated-exam fixtures | `<temp>\saved\`, `<temp>\video-staging\`, `<temp>\with-video\`, `<temp>\backup\`, `<temp>\preserved\`, `<temp>\corrupt\`, `<temp>\nursing\`, `<temp>\independent-exams\`, `<temp>\demo.mp4`
- WRITE: `Program.cs` | `Directory.CreateDirectory` and `File.WriteAllText` create fake engine & app sentinel directories/files outside repo (not deleted on exit) | `%TEMP%\workplace-scene-engine-<guid>\`
- WRITE: `StudioCoreTests.cs` | `File.WriteAllText`, `StudioSettings.Save`, `RecentScenes.Save`, `AtomicFile.WriteAllText`/`WriteAllBytes`, `ProjectStore.Save`, `SceneSource.SaveFromJob`/`Write`, `SourceLocator.Backfill`, `SceneTrash.Move`/`Restore`/`Purge`, `ProjectStore.Rename`, `PikoAiConfig.Load` (`Migrate` writes `.bak`, `.migrated`, and strips `apiKey` while keys go to `MemorySecrets`) | `<temp>\settings.json`, `<temp>\recent\`, `<temp>\atomic\`, `<temp>\sources\`, `<temp>\library\`, `<temp>\broken\`, `<temp>\backdrop\`, `<temp>\versions\`, `<temp>\trash-*\`, `<temp>\rename\`, `<temp>\piko*\`
- WRITE: `WorkspaceLookupTests.cs` | `Directory.CreateDirectory`, `File.WriteAllText`, `File.WriteAllBytes`, `Directory.Move` create temporary marker trees, workspace folders, stub `project.json`, `ai_report.json`, and `out\scene.glb` fixtures | `<temp>\unconfigured\`, `<temp>\lookup-*\`, `<temp>\engine-ws\`, `<temp>\piko-ws\`, `<temp>\locator-ws\`
- WRITE: `SceneScreenCoreTests.cs` | `StudioSettings.Save` and `File.WriteAllText` write points-setting fixtures | `<temp>\points-settings.json`
- WRITE: `TrainingMigrationTests.cs` (`SavedAsV2`, `OpenUpgradesV1WithoutLosingLegacyLists`) | `Directory.CreateDirectory`, `File.WriteAllText`, `File.Copy`, `ProjectStore.Save` write formatVersion 1 and upgraded v2 project fixtures (plus `project.previous.json`) | `<temp>\v2-save\`, `<temp>\v1-open\`
- WRITE: `LibraryIndexTests.cs` | `WriteGlb`, `File.WriteAllText`/`WriteAllBytes`, and `LibraryIndex.Add`/`Remove` write GLB and index fixtures | `<temp>\library-part.glb`, `<temp>\library-overwrite.glb`, `<temp>\library-*\`
- WRITE: `LibraryDeviceTests.cs` | `WriteGlb`, `LibraryIndex.Add`, `ProjectStore.Save`, and `Directory.Delete` write and clean library/project fixtures | `<temp>\library-cockpit-*.glb`, `<temp>\library-data-*\`, `<temp>\cockpit-steps-*\`, `<temp>\library-copy-*\`
- WRITE: `SplatPlyTests.cs` | `WritePly`, `File.Copy`, `File.WriteAllBytes`, `ProjectStore.Save`/`Rename`, and `SceneTrash.Move`/`Restore` write PLY and splat-project fixtures | `<temp>\splat\*`

Other side effects:
- Process launches: none.
- Network calls: none.
- Environment variables: temporarily sets and restores `BITIRME_WORKSPACE` (`WorkspaceLookupTests.cs`), `WORKPLACE_STUDIO_DATA` and `WORKPLACE_STUDIO_PROJECTS` (`StudioCoreTests.cs`, `WorkspaceLookupTests.cs`), `GEMINI_API_KEY` and `PIKO_API_KEY` (`StudioCoreTests.cs`), and `WORKPLACE_STUDIO_DATA` (`LibraryDeviceTests.cs`).
- No `PlayerPrefs` or Windows Registry access.

## Verification
- Run directly: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .`
- Run via helper script: `powershell -File desktop-tools/Test-Core.ps1`
