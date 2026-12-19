# WorkplaceStudio.Desktop.Tests

## Overview
Unity Test Framework suite for the Workplace Studio desktop runtime and studio UI, compiled as Editor-only assembly `WorkplaceStudio.Desktop.Tests` (`Editor/WorkplaceStudio.Desktop.Tests.asmdef`, referencing `WorkplaceStudio.Core` and `WorkplaceStudio.Desktop`).
Although these test files live under `Assets/_Project/Desktop/Tests/Editor/` and execute via Unity's **EditMode** test platform (`-testPlatform EditMode`), most `[UnityTest]` coroutines transition into and out of Play Mode via `EnterPlayMode` / `ExitPlayMode` to exercise glTFast loading, physics, and the full `WorkplaceDesktop.unity` scene hosted inside a utility `EditorWindow` (`InputGateTestWindow`).

## Interface
Test files in `Assets/_Project/Desktop/Tests/Editor/`
- `DesktopInputGateTests.cs` (`DesktopInputGateTests`, `:12-89`; helper `InputGateTestWindow : EditorWindow`, `:10`): 6 EditMode test methods (9 cases with WASD `[TestCase]`s) verifying `DesktopInputGate` blocks WASD, `NavigationMoveEvent`, and `NavigationSubmitEvent` while captured, clears button focus without disabling controls, and restores focus cleanly on release.
- `DesktopNavigationTests.cs`:
  - `DesktopNavigationTests` (`:14-83`): 6 EditMode `[Test]`s checking `Coordinates` X-mirror round-trip, `Apply`/`Capture` eye & up preservation, `CancelMove` (`Cancelled`) vs obstacle collision (`Blocked`), `charite-operating-room` standing eye grounding, and spectator-exit grounding.
  - `HospitalFloorTests` (`:84-121`): 1 PlayMode-entering `[UnityTest]` loading `StreamingAssets/WorkplaceStudio/<modelFile>` for `charite-operating-room` via `LocalSceneLoader.Load` and walking backward on the real floor mesh.
- `NursingRoomTests.cs` (`NursingRoomTests`, `:18-1213`): 4 PlayMode-entering `[UnityTest]`s:
  - `BedTrainingRunsAsTrainingAndExamAndStaysATraining` (`:46-50`, body `:90-1040`): end-to-end `WorkplaceDesktop.unity` run executing the room's bed training in `Training` and `Exam` mode through the start card (`:137-190`), saving and verifying `project.json` keeps it in `trainings` without `bedTrainings`/`bedExams` (`:173-190`), pin clearance over `BedHandsetKey` (`:192-235`), preview card/YouTube video fields (`:236-306`), all 7 isolated equipment practice rooms (`bed-01`, `pump-01`, `monitor-01`, `call-01`, `oxygen-01`, `waste-01`, `bp-01`), Piko 3D entrance/hints, and optional TTS voice assertions (`WORKPLACE_TEST_PIKO_VOICE=1`, `:830-845`). (The old `Edit task` sections are gone.)
  - `LivePikoChatDisplaysGeminiReply` (`:52-88`, `[Category("LiveGemini")]`): sends a Turkish question in Piko Chat and asserts a live Gemini reply (>10 chars, 205 s deadline); skipped unless `PIKO_TEST_LIVE_CHAT=1` (`:54-55`).
  - `LibraryDevicesStandAtTheirPlaceWorkOnTheirOwnAndOpenTrainingRooms` (`:1041-1114`): places every `DeviceLibrary.All` device on floor/wall, verifies bounds/colliders/state isolation, and opens each device's practice room.
  - `AuthoredRoomLoadsWithWorkingEquipmentAndWalkableFloor` (`:1115-1212`): loads `nursing-skills-room` GLB and verifies equipment definitions, workstation/waste repairs, handset/bed/pump/rail/call/monitor behavior, and floor walking.
- `SceneForgeTests.cs` (`SceneForgeTests`, `:13-119`): 3 PlayMode-entering `[UnityTest]`s on a synthetic cabin + airfield at `(-7000, 0, 7000)` checking `SceneForge` orbit camera framing, interior bounds containment, and initial `_Appear == 1` visibility.
- `SceneScreenTests.cs` (`partial class StudioShellTests`, `:17-1072`): 2 EditMode `[Test]`s (`ShortcutGuard.Allows`, `FullScreenToggle`) and 30 PlayMode-entering `[UnityTest]`s covering Preview vs Editor layout, list drawer, point clustering/unclustering, `Points` toggle persistence, point card opening/scrolling/closing/resizing/navigation, non-point device cards, home-strip hint & title layout, settings heading alignment, Escape layering (video/menu/dialog vs card), Watch Build lock, search blur, Preview toasts, hap hiding (`HapHidesWhileAJobRunsAndComesBack`, `:926-961`, now via the start card) / sliding, and fading scene title/help labels.
- `StudioShellTests.cs` (`partial class StudioShellTests`, `:19-522`): 8 PlayMode-entering `[UnityTest]`s plus `LoadStudio` (`:491-511`), `MakeWard` (`:411-434`), and `StubEngine` (`:438-467`), testing home backdrop & tour, Watch Build hiding points/chrome until skip, library search/delete/undo, Create iris modal, Settings motion & Turkish Piko language persistence, Revise gating, and end-to-end Revise & Rebuild against the stub Python engine.
- `CockpitTests.cs` (`partial class StudioShellTests`, `:17-1135`; `CockpitGaugesLightTests`, `:1138-1181`): cockpit rig binding, yoke pass-through, control motion, flight/climb/restore, start card & menu, checklist walkthrough, yoke ring sizing, exam hiding help, EN/TR texts, flight to result, exam result & `Again`/restore, engine sound & prop disc, and dial faces/failure isolation; uses `TrainingRunner` (`Runner.Run.Mistakes`, `lesson.Step`) and generic texts (`"12 steps"`, `"Training complete"`).
- `SceneSessionTests.cs`: EditMode and PlayMode tests covering `NursingPack`, `CockpitPack`, `SceneSession` lifecycle/catalogue/rules, `LibraryPlacerPlacesTurnsAndDetachesCleanly`, and `NoEnvironmentIdCompares`.
- `TrainingRunnerTests.cs`:
  - `TrainingRunnerTests`: 6 EditMode `[Test]`s (`TheDefaultIsChosenAgainAfterAChange`, `RunnerFeedsEquipmentEvents`, `HygieneCountsOnceAndTheHandRubIsUsable` (60° bed exam: one hygiene mistake without the hand rub, none with it), `OrderedPressesTowardTheAngleAreNoMistake`, `ExamHidesHints`, `ExamEntryHiddenWithoutExamSteps`).
  - `partial class StudioShellTests`: 5 PlayMode-entering `[UnityTest]`s (`ASceneWithoutTrainingsOffersATour`: the tour's start card, its Close and the Training entry; `RemovingALibraryBedDropsItsLegacyLessonsAndSaves`: a library bed named by in-memory formatVersion 1 lessons is removed with them and the project saves; `VisitStepPointStaysReachable`: only the current visit step's point is reachable and reaching it completes the step; `RemovingADeviceDropsItsTrainingStepsAndSaves`: the confirmation lists the training, its step on the device goes, the project saves; `CockpitTakeoffStillPasses`).
- `PikoGuideTests.cs` (`PikoGuideTests`): 6 EditMode `[Test]`s with a stub voice: every step and the next one's preparation in `Training` mode, the Piko language with its fallback, silence in `Exam` mode, stopping with the run and the scene, no repeated step in an unordered run, and the cockpit checklist's words.
- `LibraryExportTests.cs` (`LibraryExportTests`): 3 EditMode `[Test]`s (`ExportRefusesUnrecognized`, `ExportRefusesOversized`, `ABuiltInCodeDeviceAndALibraryDeviceAreRefused`) and 5 PlayMode-entering `[UnityTest]`s (`ExportedCockpitIsRecognized`, `FuelSelectorExportsWholeCockpit`, `ExportedBedHasActions`, `APlacedCockpitFollowsItsDevice`, `APlacedCockpitHidesTheRoomForItsFlight`) verifying `LibraryExport` GLB cutting, placing exported devices across scenes, `CockpitRig` local-space tracking, solo cockpit flight hiding siblings, `CockpitPack.Recognizes`, `NursingPack.Items`, and `GlbFiles` caps.
- `ItemPickerTests.cs` (`ItemPickerTests`): 5 EditMode tests (`PlacingShowsDevicesAndModels`, `AddStepShowsStepsWithTargets`, `OnlyOnePickerOpen`, `EscapeCloses`, `NoOtherAddMenusRemain`) covering `ItemPicker` devices/models/search/remove/limits, step targets, single-panel replacement, Escape closing, and verifying `GenericDropdownMenu` remains only in `DesktopScenePreview.cs` with no `library-grid`.
- `GeminiClientTests.cs` (`GeminiClientTests`): 5 EditMode `[UnityTest]`s with a stub `HttpMessageHandler` (no network): `PikoStillRetriesThroughClient` (503 then 200 after 1300 ms, same model and key header), `FallbackModelAnswersAfterTwoBusyReplies`, `SecondRequestWhileOneRunsIsRefused` (a second call throws at once and is not sent; the client is free again afterwards), `CancellingFreesTheClient`, `ErrorsNeverCarryTheKey` (also a blank key is refused).
- `TrainingEditorTests.cs` (`TrainingEditorTests`): EditMode `[Test]` and `[UnityTest]` suite with `InputGateTestWindow`, `HostStub`, and stub `HttpMessageHandler` covering `NothingSavedBeforeAccept` (draft then discard leaves project JSON and dirty unchanged; replace applies; tour/pack training copied only on first accepted edit), `AddMoveRemoveAndExamSwitch` (sole step removal refused, step insertion after open step, move up/down, exam switch, step removal), `DisabledWithoutKeyAndQuestionChoicesEdit`, `PikoStillRetriesThroughClient` (503 then 200 through `GeminiClient` wired into `TrainingEditor`), and `SecondRequestWhileOneRunsIsRefused` (in-flight draft disables button and refuses concurrent `GeminiClient.Generate`).
- `UiTestHelpers.cs` (`UiTestHelpers`, `:11-51`): shared `IsShown(VisualElement)` and `ChooseMenuRow(VisualElement, string, string)` picker and dropdown-navigation helper.

How tests are run
- Full suite (excluding `LiveGemini`): `powershell -File desktop-tools/Test-Unity.ps1`
- Filtered fixture/test: `powershell -File desktop-tools/Test-Unity.ps1 -Filter WorkplaceStudio.Tests.DesktopNavigationTests`
- With Piko voice checks: set `$env:WORKPLACE_TEST_PIKO_VOICE = '1'` before running `Test-Unity.ps1` (also builds `Builds\PikoVoiceHost`, `desktop-tools/Test-Unity.ps1:9-13`).
- With live Gemini chat test: set `$env:PIKO_TEST_LIVE_CHAT = '1'` (omits `-testCategory !LiveGemini`, `desktop-tools/Test-Unity.ps1:21`).

## Invariants
- All test files in `Assets/_Project/Desktop/Tests/Editor/` compile only under `#if UNITY_EDITOR` and `WorkplaceStudio.Desktop.Tests.asmdef` (`includePlatforms: ["Editor"]`).
- PlayMode tests call `UseTemporaryData()` (`NursingRoomTests.cs:39-45`) or `LoadStudio()` (`StudioShellTests.cs:491-511`) **after** `yield return new EnterPlayMode()` because entering Play Mode reloads the domain (`NursingRoomTests.cs:37-38`; `StudioShellTests.cs:128-129`).
- Every test that touches the desktop app redirects `StudioPaths.DataVariable` (`WORKPLACE_STUDIO_DATA`) and/or `StudioPaths.ProjectsVariable` (`WORKPLACE_STUDIO_PROJECTS`) to a unique `%TEMP%` directory and restores environment variables + deletes the temp directory in `[UnityTearDown] CleanUp()` (`NursingRoomTests.cs:24-36`; `StudioShellTests.cs:28-43`). Caveat: `NursingRoomTests.cs:174` overwrites `WORKPLACE_STUDIO_PROJECTS` without saving its previous value, resetting it to `null` in `finally` (`:188`), and deletes `%TEMP%\WorkplaceStudioTrainingTest-<guid>` at `:189` rather than in `CleanUp()`.
- `StudioShellTests.LoadStudio` sets `WORKPLACE_TEST_ENGINE=ready` (`StudioShellTests.cs:497`) so real scene-engine status subprocesses never spawn during shell tests; `NursingRoomTests` does not set it.
- `ReviseRunsTheEngineAndKeepsTheNewVersion` and `RebuildMakesANewSceneFromTheSourcePhoto` call `EngineVenv()` (`StudioShellTests.cs:401-407`) and `Assert.Ignore` if no real scene-engine `.venv\pyvenv.cfg` exists on the machine.
- `LivePikoChatDisplaysGeminiReply` is tagged `[Category("LiveGemini")]` and calls `Assert.Ignore` unless `PIKO_TEST_LIVE_CHAT == "1"` (`NursingRoomTests.cs:52-55`).
- Physics tests isolate synthetic geometry at distant coordinates: `(-3000, 2, 3000)` (`DesktopNavigationTests.cs:22`) and `(-7000, 0, 7000)` (`SceneForgeTests.cs:16`).
- Batch-mode UI Toolkit tests reparent `UIDocument.rootVisualElement` into `InputGateTestWindow` (`ShowUtility`) so focus and navigation events dispatch (`NursingRoomTests.cs:63-66,100-103`; `StudioShellTests.cs:508-509`).

## Side Effects
File-system writes in `Assets/_Project/Desktop/Tests/Editor/*.cs`:
- WRITE: `NursingRoomTests.cs:32` | `Directory.Delete(..., true)` cleans up temporary `<DataRoot>` in `[UnityTearDown]` | `%TEMP%\WorkplaceStudioRoomTest-<guid>`
- WRITE: `NursingRoomTests.cs:43` | `Directory.CreateDirectory` creates temporary `<DataRoot>` (`WORKPLACE_STUDIO_DATA`, `:44`; Studio writes settings/recents/thumbnails inside it) | `%TEMP%\WorkplaceStudioRoomTest-<guid>`
- WRITE: `NursingRoomTests.cs:189` | `Directory.Delete(..., true)` cleans up temporary training-save `<Projects>` folder (written via UI `"Save"` at `:178`) | `%TEMP%\WorkplaceStudioTrainingTest-<guid>`
- WRITE: `SceneScreenTests.cs:679` | `ProjectStore.Save` writes `ward` project fixture | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\`
- WRITE: `SceneScreenTests.cs:681` | `Directory.CreateDirectory` creates `ward\source\` | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\`
- WRITE: `SceneScreenTests.cs:682` | `File.WriteAllBytes(..., photo.EncodeToJPG())` writes 64×64 test source photo | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\photo.jpg`
- WRITE: `SceneScreenTests.cs:849` | `ProjectStore.Save` writes `build-copy` project fixture | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\build-copy\`
- WRITE: `SceneScreenTests.cs:1026` | `ProjectStore.Save` writes `scene-copy` project fixture inside `OpenScene(change)` | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\scene-copy\`
- WRITE: `StudioShellTests.cs:39` | `Directory.Delete(..., true)` cleans up temporary `<DataRoot>` and `<Projects>` in `[UnityTearDown]` | `%TEMP%\WorkplaceStudioShellTest-<guid>`
- WRITE: `StudioShellTests.cs:93` | `ProjectStore.Save` writes `close-up-copy` project fixture | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\close-up-copy\`
- WRITE: `StudioShellTests.cs:140` | `ProjectStore.Save` writes `practice-copy` project fixture | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\practice-copy\`
- WRITE: `StudioShellTests.cs:270` | `ProjectStore.Save` writes `ward` project fixture (Revise gating test) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\`
- WRITE: `StudioShellTests.cs:272` | `Directory.CreateDirectory` creates `ward\source\` | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\`
- WRITE: `StudioShellTests.cs:273` | `File.WriteAllBytes(..., photo.EncodeToJPG())` writes 64×64 test source photo | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\photo.jpg`
- WRITE: `StudioShellTests.cs:318` | `File.Copy` copies extra photo for Revise test | `%TEMP%\WorkplaceStudioShellTest-<guid>\close-up.jpg`
- WRITE: `StudioShellTests.cs:418` | `ProjectStore.Save` writes `ward` project fixture (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\`
- WRITE: `StudioShellTests.cs:420` | `Directory.CreateDirectory` creates `ward\source\` (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\`
- WRITE: `StudioShellTests.cs:421` | `File.WriteAllBytes(..., picture.EncodeToJPG())` writes 64×64 test source photo (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\photo.jpg`
- WRITE: `StudioShellTests.cs:423` | `SceneSource.Write` writes `build.json` when `record != null` (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward\source\build.json`
- WRITE: `StudioShellTests.cs:426-427` | `Directory.CreateDirectory` creates stub engine `.venv\Scripts\` and `web\` folders (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\{.venv\Scripts,web}\`
- WRITE: `StudioShellTests.cs:428-429` | `File.Copy` copies `python.exe` and `pyvenv.cfg` from the real engine's `.venv` (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\.venv\{Scripts\python.exe,pyvenv.cfg}`
- WRITE: `StudioShellTests.cs:430-431` | `File.WriteAllText` writes stub Python package `__init__.py` and `engine.py` (`MakeWard`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\web\{__init__.py,engine.py}`
- WRITE: `StudioShellTests.cs:457-465` | `StubEngine` Python script (run via `Press(start)` `:334` / `Press("Rebuild")` `:383`) creates `job\scene.py`, copies project tree to `ward-v2\` or `ward-rebuilt\`, and updates `project.json` | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\job\scene.py` and `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\ward-{v2,rebuilt}\`
- WRITE: `StudioShellTests.cs:499` | `Directory.CreateDirectory` creates isolated `<Projects>` folder (`LoadStudio`) | `%TEMP%\WorkplaceStudioShellTest-<guid>\Projects\`
- WRITE: `LibraryExportTests.cs` | `LibraryExport` and `TestCockpitModel` write temporary project/library GLBs and `library.json` (deleted in `[TearDown]`) | `%TEMP%\library-export-<guid>\`

Runner and indirect runtime outputs:
- `desktop-tools/Test-Unity.ps1` creates/writes `Builds\DesktopTests\editmode-results.xml` (`:14,16,18,20`), `Logs\desktop-tests.log` (`:15,16,20`), and (when `WORKPLACE_TEST_PIKO_VOICE=1`) builds `Builds\PikoVoiceHost` (`:9-11`). Unity Test Runner also writes `<Application.persistentDataPath>\TestResults.xml`.
- No screenshots are written by any test file (`ScreenCapture` is not called in `Tests/Editor/`).
- Studio UI interactions inside `NursingRoomTests`, `SceneScreenTests`, and `StudioShellTests` indirectly write `studio-settings.json`, `recent.json`, thumbnails, `.trash\` moves/restores, and `source\` artifacts under the isolated `%TEMP%` `<DataRoot>`/`<Projects>` folders.

Process launches (indirect via Runtime):
- PROCESS: `StudioShellTests.cs:334` | launches stub engine `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\.venv\Scripts\python.exe -m web.engine revise ...` via `DesktopPhotoScene` | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine`
- PROCESS: `StudioShellTests.cs:383` | launches stub engine `%TEMP%\WorkplaceStudioShellTest-<guid>\engine\.venv\Scripts\python.exe -m web.engine run ...` via `DesktopPhotoScene` | `%TEMP%\WorkplaceStudioShellTest-<guid>\engine`
- PROCESS: `NursingRoomTests.cs:830-845` | triggers `PikoPracticeVoice` (`Builds\PikoVoiceHost\PikoVoiceHost.exe`) during monitor hints (asserted when `WORKPLACE_TEST_PIKO_VOICE=1`) | inherited

Network calls (indirect via Runtime):
- NET: `NursingRoomTests.cs:79` | live Gemini `POST https://generativelanguage.googleapis.com/v1beta/models/<modelName>:generateContent` via `PikoPortrait` (gated by `PIKO_TEST_LIVE_CHAT=1`, `:54`)
- NET: `NursingRoomTests.cs:287-292` | YouTube still fetch `GET https://i.ytimg.com/vi/M7lc1UVf-VE/hqdefault.jpg` via `DesktopHotspotVideo` when previewing/enlarging the YouTube hotspot set at `:276` (also triggered by `SceneScreenTests.cs:802`)

Environment variables:
- Reads/writes: `WORKPLACE_STUDIO_DATA` (`NursingRoomTests.cs:31,41,44`; `StudioShellTests.cs:35,493,500`; `LibraryExportTests.cs`), `WORKPLACE_STUDIO_PROJECTS` (`NursingRoomTests.cs:174,188`; `StudioShellTests.cs:36,494,501`), `WORKPLACE_SCENE_ENGINE` (`StudioShellTests.cs:38,403,432,495`), `WORKPLACE_TEST_ENGINE` (`StudioShellTests.cs:37,497`).
- Reads only: `PIKO_TEST_LIVE_CHAT` (`NursingRoomTests.cs:54`), `WORKPLACE_TEST_PIKO_VOICE` (`NursingRoomTests.cs:830`).
- No `PlayerPrefs` access.

## Verification
- Run all EditMode/PlayMode-entering tests (skipping `LiveGemini`): `powershell -File desktop-tools/Test-Unity.ps1`
