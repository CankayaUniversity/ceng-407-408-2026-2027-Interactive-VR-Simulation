# Component-based Workplace Studio Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the scene-bound bed lessons, device tasks and cockpit lesson with one scene-wide
training model. Exam becomes a mode of a training. Scene-independent components handle the runner,
Piko, the library, the picker and the editor. Content packs carry the nursing-room and cockpit code.

**Architecture:** All data, validation, migration, run rules and AI prompt/parse logic live in the
engine-free `WorkplaceStudio.Core` and are tested with `dotnet run`. Unity code under
`Desktop/Runtime/Components/` and `Desktop/Runtime/Packs/` adapts them: a `SceneSession` attaches
`ISceneComponent`s to every opened scene, and `IContentPack`s register devices, actions and rules.

**Tech Stack:** Unity 6 (URP, UI Toolkit, Input System), C# 9, Newtonsoft.Json, glTFast 6.19.0
(import and runtime export), Gemini `generateContent`, .NET console test runner (`desktop-tests`).

**Spec:** `docs/designs/2026-12-18-component-architecture.md`. Read it before any task.

## Global Constraints

- `WorkplaceStudio.Core` keeps `noEngineReferences: true`, C# 9 (`LangVersion 9.0`), `TreatWarningsAsErrors`.
- Existing `formatVersion 1` projects must open. Old fields (`bedTrainings`, `bedExams`, `EquipmentDefinition.task`) are read and never written again.
- Caps: 1..64 steps per training, at most 32 trainings per scene, text at most 2000 chars per language, 2..4 choices per question. Existing caps stay: 32 areas, 100 hotspots, 64 equipment items.
- One AI provider: Gemini through `PikoAiConfig`. No new API key or setting.
- Shared code never compares `environmentId` strings. Scene-specific code lives in a pack.
- Every runtime GLB passes `GlbFiles.Verify` (512 MB, 20000 nodes, self-contained).
- Every new or changed code folder keeps its `README.md` (Overview / Interface / Invariants / Side Effects). The README changes in the same commit as the code.
- Text is bilingual (`en`, `tr`). The Piko language picks one and falls back to the other.
- Code, comments, docs and commit messages are in English. Commits never carry a Claude co-author line. The executor asks the user before every commit.
- Bulk code and doc writing is delegated to Gemini via `agy-delegate --dir E:\Ders\Bitirme\interactive-vr-simulation`. The session reviews the diff and runs the tests itself.
- Gates: `powershell -File desktop-tools/Test-Core.ps1` (Core) and `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode). Both must pass at the end of every task.

## Review Focus

1. **Old project with auto-copied exams.** `TrainingProject.AfterRead` copies `bedTrainings` into `bedExams` when the file has no `bedExams` (`TrainingData.cs:73-76`). Migration must not produce duplicate trainings. Test: Task 2 `MigrationNoDuplicateExamCopies`.
2. **Malformed or hostile AI reply.** Non-JSON, unknown targets, unknown actions, 500 steps or text over the cap: drop the bad steps, list them, save nothing, never throw into the UI. Test: Task 11 `DraftParseRejectsBadSteps`.
3. **Deleting something steps target.** Deleting a hotspot or a device that steps use must list the affected trainings and remove those steps on confirm, as `DesktopDeviceLibrary.cs:380-390` does for bed lessons today. Test: Task 1 `RemoveTargetDropsSteps`.
4. **Exam with no exam-marked steps.** Exam entry is hidden and `TrainingRun.Start(Exam)` throws. Test: Task 3 `ExamNeedsExamSteps`.
5. **Library export of an oversized or unrecognized part.** Over 512 MB or 20000 nodes, or a node no pack recognizes: refuse with a notice and write nothing. Test: Task 9 `ExportRefusesUnrecognized` and `ExportRefusesOversized`.

---

### Task 0: Merge the cockpit branch (gate)

The user decides when. Tasks 1–3 may run before it. Task 4 and later need the cockpit code and wait for it.

- [ ] **Step 1:** Ask the user to merge `refs/heads/feature/cockpit-takeoff` into `feature/scene-screen`. Do not merge without an explicit yes.
- [ ] **Step 2:** After the merge, run both gates. Expected: all PASS.

---

### Task 1: Training model and validation (Core)

**Files:**
- Create: `Assets/_Project/Desktop/Core/Training.cs`
- Modify: `Assets/_Project/Desktop/Core/TrainingData.cs` (fields on `TrainingProject`), `Assets/_Project/Desktop/Core/TrainingValidation.cs`, `Assets/_Project/Desktop/Core/README.md`
- Test: `desktop-tests/TrainingModelTests.cs` (register `TrainingModelTests();` in `Program.cs` next to `StudioCoreTests();`)

**Interfaces:**
- Produces:
  - `[Serializable] sealed class LocalText { public string en = "", tr = ""; public string In(PikoLanguage language); }`. Falls back to the other language when empty.
  - `static class StepKinds { const string Device = "device", Visit = "visit", Say = "say", Question = "question"; }`
  - `[Serializable] sealed class StepQuestion { public LocalText prompt; public List<LocalText> choices; public int answer; }`
  - `[Serializable] sealed class TrainingStep { public string id, kind, target, action; public int value; public LocalText text, hint; public bool exam; public StepQuestion question; public TrainingStep Copy(); }`
  - `[Serializable] sealed class Training { public string id; public LocalText title; public bool ordered; public int allowedMistakes = 2; public List<TrainingStep> steps; public Training Copy(); }`
  - `TrainingProject`: `public List<Training> trainings = new(); public string defaultTrainingId;`
  - `static class TrainingLimits { const int MaximumSteps = 64, MaximumTrainings = 32, MaximumText = 2000, MinimumChoices = 2, MaximumChoices = 4; }`
  - `TrainingValidation.Training(Training training, TrainingProject project, IStepCatalogue catalogue)` throws `InvalidDataException` with a readable message.
  - `static class TrainingTargets { static IReadOnlyList<Training> Using(TrainingProject project, string targetId); static int Remove(TrainingProject project, string targetId); }`. `Remove` returns the number of removed steps and drops trainings left with no steps.
  - `interface IStepCatalogue { bool Accepts(string equipmentKind, string action, int value); }` (filled in Task 4)

- [ ] **Step 1: Write the failing tests** in `TrainingModelTests.cs`:
  - `LocalTextFallsBack`: `new LocalText{en="Hi"}.In(PikoLanguage.Turkish) == "Hi"`.
  - `ValidTrainingPasses`: one `visit` step on `"point"` from `Sample()`, `ordered = false`. No throw.
  - `RejectsUnknownTarget`: a `visit` step on `"missing"` → `Reject`.
  - `RejectsStepCaps`: 0 steps and 65 steps → `Reject`. 33 trainings in one project → `Reject` through `TrainingValidation.Project`.
  - `RejectsQuestionShape`: 1 choice, 5 choices, and `answer` out of range → `Reject`.
  - `RejectsLongText`: `text.tr` of 2001 chars → `Reject`.
  - `RemoveTargetDropsSteps`: two trainings target `"point"`, one has only that step. `Remove(project,"point") == 2`, and the one-step training is gone.
- [ ] **Step 2: Run** `powershell -File desktop-tools/Test-Core.ps1`. Expected: the new tests FAIL (do not compile).
- [ ] **Step 3: Implement** the types and `TrainingValidation.Training`, and call it for every training from `TrainingValidation.Project`. Use a stub `IStepCatalogue` in the tests that accepts everything.
- [ ] **Step 4: Run** the Core gate. Expected: all PASS.
- [ ] **Step 5:** Update the Core README (Interface and Invariants for the new caps). Ask the user, then commit.

---

### Task 2: Migration from formatVersion 1 (Core)

**Files:**
- Create: `Assets/_Project/Desktop/Core/TrainingMigration.cs`
- Modify: `TrainingData.cs` (`formatVersion` default 2; `bedTrainings`/`bedExams` and `EquipmentDefinition.task` marked `[JsonProperty]` for read and `ShouldSerialize… => false`), `ProjectStore.cs` (call `Upgrade` after read), `TrainingValidation.cs` (accept `formatVersion` 1 and 2)
- Test: `desktop-tests/TrainingMigrationTests.cs` plus fixture `desktop-tests/fixtures/v1-bed-and-task.json`

**Interfaces:**
- Consumes: Task 1 types.
- Produces: `static class TrainingMigration { static bool Upgrade(TrainingProject project); }`. Returns true when something was converted. It is idempotent.

Conversion rules (from the spec 6.1):
- `bedTrainings[i]` → `Training { title = lesson.title, ordered = false, steps = [ device step: target = lesson.equipmentId, action = BedTask.Backrest, value = lesson.targetDegrees, text = lesson.patientRequest ] }`.
- `bedExams[i]` → the same with `exam = true`. If an exam equals a training (same title, equipmentId, targetDegrees, patientRequest), mark the existing training's step `exam = true` instead of adding a training.
- `EquipmentDefinition.task` (non-null) → `Training { title = equipment.title, ordered = false, steps = task mapped to device steps on equipment.id }`.
- Text goes into the `en` field. The `tr` field stays empty and falls back.

- [ ] **Step 1: Write the failing tests:**
  - `MigratesBedLessons`: the fixture with 2 bed trainings and 1 matching exam gives 2 trainings, and exactly 1 step has `exam = true`.
  - `MigrationNoDuplicateExamCopies`: a v1 file with `bedTrainings` and no `bedExams` (auto-copy path) gives 2 trainings, both steps `exam = true`.
  - `MigratesDeviceTask`: a pump with a 3-step task gives 1 training with 3 device steps targeting the pump id.
  - `MigrationIsIdempotent`: `Upgrade` twice gives the same JSON. The second call returns false.
  - `SavedAsV2`: `ProjectStore.Save` then reading the raw JSON has `"formatVersion": 2` and no `bedTrainings`, `bedExams` or `task` keys. `project.previous.json` still has the v1 text.
- [ ] **Step 2: Run** the Core gate. Expected: FAIL.
- [ ] **Step 3: Implement** `TrainingMigration.Upgrade` and the `ProjectStore` call.
- [ ] **Step 4: Run** the Core gate. Expected: PASS. Runtime still reads `bedTrainings` until Task 6, so keep those fields populated in memory and stop only their serialization.
- [ ] **Step 5:** Update the README. Ask, then commit.

---

### Task 3: Run rules (Core)

**Files:**
- Create: `Assets/_Project/Desktop/Core/TrainingRun.cs`
- Test: `desktop-tests/TrainingRunTests.cs`

**Interfaces:**
- Consumes: Task 1 types, `IStepCatalogue`.
- Produces:
  - `enum TrainingMode { Training, Exam }`
  - `interface IStepRules { string Check(TrainingStep current, string equipmentKind, string action, int value, IReadOnlyDictionary<string, double> signals); }`. Returns a mistake code or null. `signals` carries pack values such as airspeed.
  - `sealed class TrainingRun`:
    - `TrainingRun(Training training, TrainingMode mode, Func<string,string> kindOf, IStepRules rules)`
    - `static bool HasExamSteps(Training training)`
    - `void Start()`. Throws `InvalidOperationException` in `Exam` mode without exam steps.
    - `TrainingStep Current { get; }`, `int Mistakes { get; }`, `int Scored { get; }`, `int Correct { get; }`, `bool Finished { get; }`, `bool Passed => Mistakes <= training.allowedMistakes`
    - `bool HintsShown => mode == TrainingMode.Training`
    - `void DeviceActed(string equipmentId, string action, int value, Func<string, EquipmentState> stateOf, IReadOnlyDictionary<string,double> signals)`
    - `void Arrived(string hotspotId)`, `void Next()` (say steps), `void Answer(int choice)`
    - events `StepStarted(TrainingStep)`, `StepDone(TrainingStep)`, `Mistake(TrainingStep, string code)`, `Finished(TrainingRun)`

Rules (spec 6.1, 6.2):
- `ordered = true`: only `Current` can complete. A device action that matches a later step gives mistake `"early"`; one that matches a completed step gives `"done"`; any other action on a device that the current step targets gives `"wrong"`.
- `ordered = false`: any not-yet-done device step whose target state matches completes. `Current` is the first not-done step.
- A wrong answer gives `"answer"`. In Training mode the step stays open (the hint shows). In Exam mode the step closes as wrong.
- `rules.Check` runs on every device action. A non-null code is a mistake.
- Exam mode: every step must still be done. Only `exam = true` steps add to `Scored`/`Correct`/`Mistakes`.

- [ ] **Step 1: Write the failing tests:**
  - `OrderedEarlyAndDone`: 3 ordered device steps. Acting on step 2 first gives mistake `"early"`. After step 1, acting on step 1 again gives `"done"`.
  - `UnorderedAnyOrder`: 2 unordered steps done in reverse order finish with 0 mistakes.
  - `ExamScoresOnlyMarked`: 3 steps, only step 3 `exam = true`. A wrong action on step 1 does not change `Mistakes`, and `Scored == 1`.
  - `ExamNeedsExamSteps`: `Start()` in Exam mode with no exam steps throws.
  - `QuestionTrainingVsExam`: a wrong answer in Training keeps `Current`; in Exam it advances and `Mistakes == 1`.
  - `PackRuleCountsMistake`: a stub `IStepRules` returning `"late"` adds a mistake.
  - `PassAgainstAllowed`: `allowedMistakes = 2`; 2 mistakes pass, 3 fail.
- [ ] **Step 2: Run** the Core gate. Expected: FAIL.
- [ ] **Step 3: Implement** `TrainingRun`.
- [ ] **Step 4: Run** the Core gate. Expected: PASS.
- [ ] **Step 5:** README. Ask, then commit.

---

### Task 4: Step catalogue and pack contracts (Core)

**Files:**
- Create: `Assets/_Project/Desktop/Core/StepCatalogue.cs`, `Assets/_Project/Desktop/Core/Packs/NursingActions.cs`, `Assets/_Project/Desktop/Core/Packs/CockpitActions.cs`
- Test: `desktop-tests/StepCatalogueTests.cs`

**Interfaces:**
- Consumes: `PracticeTasks.For(kind)`, `BedTask.Types`, `CockpitChecklist.Steps`.
- Produces:
  - `sealed class StepAction { public string Kind, Action; public LocalText Title; public IReadOnlyList<int> Values; }`
  - `sealed class StepCatalogue : IStepCatalogue { void Add(IEnumerable<StepAction> actions); IReadOnlyList<StepAction> For(string equipmentKind); bool Accepts(string kind, string action, int value); }`
  - `static class NursingActions { static IEnumerable<StepAction> All { get; } }` (built from `PracticeTasks.For` for every `DeviceLibrary.All` kind)
  - `static class CockpitActions { static IEnumerable<StepAction> All { get; } }` (the 12 `CockpitChecklist.Steps`, kind `"cockpit"`)
  - `static class CockpitTraining { static Training Default(); }` (12 ordered device steps on equipment `CockpitChecklist.EquipmentId`, every step `exam = true`, text from `CockpitText` in both languages, `allowedMistakes = CockpitChecklist.MistakesToPass`)
  - `sealed class NursingRules : IStepRules` (hand hygiene before patient contact, moved from `EquipmentPracticeGuide`) and `sealed class CockpitRules : IStepRules` (late rotation at `LateKnots`, signal key `"airspeed"`)
  - `sealed class CompositeRules : IStepRules { CompositeRules(IEnumerable<IStepRules> rules); }` returns the first non-null code; `SceneContext.Rules` uses it.

- [ ] **Step 1: Write the failing tests:**
  - `CatalogueAcceptsKnownAction`: `Accepts("bed", BedTask.Backrest, 30)` is true; value 31 and kind `"toaster"` are false.
  - `CockpitDefaultIsValid`: `CockpitTraining.Default()` passes `TrainingValidation.Training` against a project with equipment `cockpit`.
  - `CockpitRuleLate`: `CockpitRules.Check` on `PullYoke` with airspeed 71 returns a code; at 60 it returns null.
  - `NursingRuleHygiene`: touching the bed before `cleanHands` returns a code.
- [ ] **Step 2: Run** the Core gate. Expected: FAIL.
- [ ] **Step 3: Implement.** Move the rule logic out of the guides; do not copy it. `EquipmentPracticeGuide` and `CockpitPracticeGuide` call the rules until Task 6 deletes them.
- [ ] **Step 4: Run** the Core gate. Expected: PASS. Existing guide tests still PASS.
- [ ] **Step 5:** README (add a `Core/Packs/README.md`). Ask, then commit.

---

### Task 5: Scene session, components and packs (Runtime)

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/Components/SceneSession.cs`, `ISceneComponent.cs`, `SceneContext.cs`, `README.md`; `Assets/_Project/Desktop/Runtime/Packs/IContentPack.cs`, `ContentPacks.cs`, `NursingPack.cs`, `CockpitPack.cs`, `README.md`
- Modify: `DesktopStudioHost.cs` (`EnterScene`, `GoHome` open and dispose the session), `LocalSceneLoader.cs:75`, `DesktopEquipmentUI.cs:20-30`, `DesktopBootstrap.cs:80-82`, `TrainingData.cs:88` (the nursing hygiene fix-up moves into `NursingPack`)
- Test: `Assets/_Project/Desktop/Tests/Editor/SceneSessionTests.cs`

**Interfaces:**
- Consumes: Task 4 catalogues and rules.
- Produces:
  - `interface ISceneComponent { void Attach(SceneContext context); void Detach(); }`
  - `sealed class SceneContext { public LoadedScene Scene; public TrainingProject Project; public DesktopNavigation Navigation; public VisualElement Root; public StepCatalogue Catalogue; public IStepRules Rules; public IReadOnlyList<IContentPack> ActivePacks; public event Action Changed; }`
  - `interface IContentPack { string Id { get; } bool AppliesTo(LoadedScene scene); IEnumerable<LibraryItem> Items { get; } IEnumerable<StepAction> Actions { get; } IStepRules Rules { get; } void Build(SceneContext context); Training DefaultTraining(TrainingProject project); bool Recognizes(Transform node, out string equipmentKind); }`
  - `static class ContentPacks { static IReadOnlyList<IContentPack> All { get; } }` (`NursingPack`, `CockpitPack`)
  - `sealed class SceneSession : IDisposable { static SceneSession Open(SceneContext context, IEnumerable<ISceneComponent> components); void Dispose(); }`. Catalogue and rules come from all packs; `Build` and `DefaultTraining` come only from packs whose `AppliesTo` is true.
  - `LibraryItem` is defined in Task 9. Until then, `Items` returns empty.

- [ ] **Step 1: Write the failing EditMode tests:**
  - `NursingPackAppliesByNodes`: a scene root with `NR_Bed` applies; one without it does not.
  - `CockpitPackAppliesByRecognition`: `TestCockpitModel` applies.
  - `CatalogueHasAllPacksEverywhere`: in a scene where only `NursingPack` applies, `Catalogue.For("cockpit")` is not empty.
  - `SessionDetachesAll`: two stub components both get `Attach` once and `Detach` once after `Dispose`.
  - `NoEnvironmentIdCompares`: a source scan of `Desktop/Runtime` and `Desktop/Core` outside `Packs/` finds no `"nursing-skills-room"` literal.
- [ ] **Step 2: Run** `powershell -File desktop-tools/Test-Unity.ps1`. Expected: FAIL.
- [ ] **Step 3: Implement.** Move the lighting, room repairs and library model configuration into `NursingPack.Build`, and the cockpit binding into `CockpitPack.Build`.
- [ ] **Step 4: Run** both gates. Expected: PASS, including the existing `NursingRoomTests` and `CockpitTests`.
- [ ] **Step 5:** READMEs for both new folders; update the Runtime README. Ask, then commit.

---

### Task 6: Training runner component and shared cards (Runtime)

**Files:**
- Create: `Runtime/Components/TrainingRunner.cs`, `Runtime/Components/TrainingCards.cs`
- Modify: `DesktopBootstrap.cs` (remove `activeExam`, `activeTraining` and the `Training ▾`/`Exam ▾` buttons; add a single `Training` entry), `DesktopScenePreview.cs` (gates read `TrainingRunner.Active`), `DesktopEquipmentUI.cs`, `DesktopEquipmentPractice.cs` (practice room runs a `Training` built from the device's steps)
- Delete: `DesktopTrainingUI.cs` lesson flows, `DesktopCockpitLesson.cs` flow (cockpit visuals stay in the pack), `EquipmentPracticeGuide` and `CockpitPracticeGuide` step tracking (rules already moved)
- Test: `Tests/Editor/TrainingRunnerTests.cs`; update `CockpitTests.cs`, `SceneScreenTests.cs`

**Interfaces:**
- Consumes: `TrainingRun`, `SceneContext`, `EquipmentSession.Performed`.
- Produces: `sealed class TrainingRunner : ISceneComponent { bool Active { get; } TrainingRun Run { get; } void Start(string trainingId, TrainingMode mode); void Stop(); event Action<TrainingRun> Started, Ended; }`. Cards: start card (title, mode, step count), step card (text, hint in Training mode), result card (score, pass/fail, **Again**, **Finish**). These are the cockpit's cards made generic, with the same USS classes.

- [ ] **Step 1: Write the failing tests:**
  - `RunnerFeedsEquipmentEvents`: an `EquipmentSession.Performed` on the bed completes a backrest step.
  - `ExamHidesHints`: in Exam mode, the step card has no hint element.
  - `ExamEntryHiddenWithoutExamSteps`: the Exam choice is hidden on the start card when `HasExamSteps` is false.
  - `CockpitTakeoffStillPasses`: the cockpit tour clicks through the default training in both modes (port of the existing cockpit lesson test).
  - `RunnerBlocksPoints`: while `Active`, the preview dots and `GoToPoint` are blocked (replaces the `activeExam` checks).
- [ ] **Step 2: Run** the Unity gate. Expected: FAIL.
- [ ] **Step 3: Implement**, then delete the replaced flows.
- [ ] **Step 4: Run** both gates and `powershell -File desktop-tools/Run-HudTour.ps1`. Expected: PASS, and the cockpit tour reaches its result card.
- [ ] **Step 5:** READMEs; delete or update docs that describe bed lessons (`docs/NURSING_ROOM.md` sections, `docs/DESKTOP_APP.md`). Ask, then commit.

---

### Task 7: Piko in every training (Runtime)

**Files:**
- Create: `Runtime/Components/PikoGuide.cs`
- Modify: `PikoPortrait.cs` (expose `Speak(string text)` over the existing `PreparePracticeHint`/`ShowPracticeHint`), remove the `DesktopEquipmentPractice.cs:123-125` and `DesktopTaskEditor.cs:352-354` wiring
- Test: `Tests/Editor/PikoGuideTests.cs`

**Interfaces:**
- Consumes: `TrainingRunner.Started/Ended`, `TrainingRun.StepStarted`, `LocalText.In`, `StudioSettings.pikoLanguage`.
- Produces: `sealed class PikoGuide : ISceneComponent`. In Training mode it prepares the next step's text (`PreparePracticeHint`) and speaks the current one. In Exam mode it says nothing.

- [ ] **Step 1: Write the failing tests** (with a stub voice):
  - `SpeaksEveryStepInTraining`: 3 steps give 3 `Speak` calls in order, in the Piko language.
  - `SilentInExam`: 0 calls.
  - `WorksInCockpit`: the cockpit default training gives `Speak` calls.
- [ ] **Step 2–4:** Run the Unity gate (FAIL), implement, run both gates (PASS).
- [ ] **Step 5:** README. Ask, then commit.

---

### Task 8: Default training per scene (Runtime + Core)

**Files:**
- Create: `Core/DefaultTraining.cs`
- Modify: `SceneSession.Open` (choose the default)
- Test: `desktop-tests/DefaultTrainingTests.cs`

**Interfaces:**
- Produces: `static class DefaultTraining { static Training Tour(TrainingProject project); static Training Choose(TrainingProject project, IEnumerable<Training> packDefaults); }`.
  - `Choose`: the project's `defaultTrainingId` if it exists; else the first pack default; else `Tour`.
  - `Tour`: a `visit` step per hotspot in `PointOrder.For` order. With no hotspots, an empty training that is shown but not saved.
  - A pack default is not written into the project until edited (spec 6.1).

- [ ] **Step 1: Write the failing tests:** `PrefersSavedDefault`, `PackDefaultBeforeTour`, `TourFollowsPointOrder`, `NoPointsGivesEmptyUnsaved`.
- [ ] **Step 2–4:** Run (FAIL), implement, run (PASS).
- [ ] **Step 5:** README. Ask, then commit.

---

### Task 9: One library and Add to library (Core + Runtime)

**Files:**
- Create: `Core/LibraryIndex.cs`; `Runtime/Components/LibraryPlacer.cs` (moved from `DesktopDeviceLibrary.cs`), `Runtime/Components/LibraryExport.cs`
- Modify: `Core/StudioPaths.cs` (`Library` = `<DataRoot>\Library`), `Core/DeviceLibrary.cs` (items move into `NursingPack.Items`), `LibraryDevices.cs` (load a user device GLB from the library)
- Test: `desktop-tests/LibraryIndexTests.cs`, `Tests/Editor/LibraryExportTests.cs`

**Interfaces:**
- Produces:
  - `[Serializable] sealed class LibraryItem { public string id, kind, equipmentKind, file, sha256, sourceScene; public LocalText title; public DeviceMount mount; }`. `kind` is `"builtin"` or `"scene"`.
  - `static class LibraryIndex { static IReadOnlyList<LibraryItem> Load(string folder); static LibraryItem Add(string folder, string glbFile, LibraryItem item); static void Remove(string folder, string id); }`. `library.json` is written through `AtomicFile`, at most 256 KB on read. GLBs go to `<sha256>.glb`, verified and never overwritten (the same rule as `ProjectStore`).
  - `sealed class LibraryExport : ISceneComponent { bool CanAdd(Hotspot spot, out string equipmentKind); Task<LibraryItem> Add(Hotspot spot); }`. `CanAdd` is true only when a pack's `Recognizes` matches the hotspot's `targetNode` or one of its ancestors. The export unit is the recognized device root (for the cockpit, the `Airframe` root found by `CockpitRecognition`). It uses `GLTFast.Export.GameObjectExport` and keeps node names.

- [ ] **Step 1: Write the failing tests:**
  - `IndexRoundTrip`, `IndexRejectsOversizedJson`, `IndexNeverOverwritesGlb` (Core).
  - `ExportRefusesUnrecognized`: a hotspot on a plain cube → `CanAdd` false, nothing written.
  - `ExportRefusesOversized`: a stub exporter that reports more than 20000 nodes → notice, nothing written.
  - `ExportedCockpitIsRecognized`: export `TestCockpitModel`, reload the GLB, and `CockpitPack.AppliesTo` is true.
  - `ExportedBedHasActions`: place the exported bed in an empty scene, and a backrest step completes.
  - `FuelSelectorExportsWholeCockpit`: a hotspot on `FuelSelector` exports the whole cockpit root.
- [ ] **Step 2: Run** both gates. Expected: FAIL.
- [ ] **Step 3: Implement.** First check that `GameObjectExport` works in a Windows player build: `powershell -File desktop-tools/Build-Windows.ps1` plus a `--hud-tour` step that exports. If it does not work, stop and report; do not write a GLB exporter.
- [ ] **Step 4: Run** both gates. Expected: PASS.
- [ ] **Step 5:** READMEs (new WRITE side effects for `<DataRoot>\Library`). Ask, then commit.

---

### Task 10: ItemPicker (Runtime)

Gate: the user approves picker mockups first (the spec's visible design call). Show 2 or 3 layouts in
the browser companion or as screenshots, and build the chosen one.

**Files:**
- Create: `Runtime/Components/ItemPicker.cs`, USS in `Desktop/Resources/DesktopControls.uss`
- Modify: remove the library device menu (`DesktopDeviceLibrary.cs`), the lesson menus, and the add items in the Preview `⋯` menu (`DesktopScenePreview.cs:473`)
- Test: `Tests/Editor/ItemPickerTests.cs`

**Interfaces:**
- Produces: `enum PickerSection { Devices, Models, Steps, Trainings }`; `sealed class ItemPicker : ISceneComponent { void Open(VisualElement anchor, PickerSection[] sections, Action<PickerChoice> chosen); void Close(); }`; `sealed class PickerChoice { public PickerSection Section; public LibraryItem Item; public string StepKind, TargetId, TrainingId; }`.

- [ ] **Step 1: Write the failing tests:** `PlacingShowsDevicesAndModels`, `AddStepShowsStepsWithTargets`, `OnlyOnePickerOpen`, `EscapeCloses`, `NoOtherAddMenusRemain` (source scan for `GenericDropdownMenu` used for adding).
- [ ] **Step 2–4:** Run (FAIL), implement, run both gates (PASS).
- [ ] **Step 5:** README. Ask, then commit.

---

### Task 11: Training editor and request box (Core + Runtime)

**Files:**
- Create: `Core/TrainingDraftPrompt.cs`; `Runtime/GeminiClient.cs` (extracted from `PikoPortrait.cs:399-510`); `Runtime/Components/TrainingEditor.cs`
- Delete: `DesktopTaskEditor.cs`, the bed lesson editor in `DesktopTrainingUI.cs`
- Test: `desktop-tests/TrainingDraftTests.cs`, `Tests/Editor/TrainingEditorTests.cs`

**Interfaces:**
- Produces:
  - `static class TrainingDraftPrompt { static string BuildRequestJson(string request, TrainingProject project, StepCatalogue catalogue, Training revising, PikoLanguage language, string model); static TrainingDraft Parse(string responseText, TrainingProject project, StepCatalogue catalogue); }`
  - `sealed class TrainingDraft { public Training Training; public IReadOnlyList<string> Dropped; }`
  - `sealed class GeminiClient { Task<string> Generate(string requestJson, CancellationToken token); }`. It keeps one request at a time, the single retry after 1300 ms on 503/429/500, and the fallback model after 1200 ms. `PikoPortrait` uses it too.
  - `sealed class TrainingEditor : ISceneComponent`: list, add (`ItemPicker` Steps), reorder, delete, edit text/hint/value, an "In exam" toggle, duplicate, rename, set as default; a request box with **Generate**, then the draft shown next to the current list, then **Replace**, **Append** or **Discard**.
- Prompt rules: the request JSON uses `responseMimeType: application/json`. The scene vocabulary (equipment ids and kinds, their `StepAction`s, hotspot ids and titles) is the only allowed set. A draft fills the current language and copies it into the other.

- [ ] **Step 1: Write the failing tests:**
  - `PromptListsOnlySceneVocabulary`: the request JSON contains every hotspot id and no ids outside the project.
  - `DraftParseRejectsBadSteps`: a reply with non-JSON text gives an empty draft and one `Dropped` entry. A reply with an unknown target, an unknown action and a 2001-char text keeps the valid steps and lists 3 dropped. A reply with 500 steps keeps 64 and reports the cut.
  - `DraftFillsBothLanguages`.
  - `NothingSavedBeforeAccept` (EditMode): Generate, then Discard leaves `project.json` unchanged and `dirty` false.
  - `AppendKeepsExisting`, `ReplaceSwaps`.
  - `PikoStillRetriesThroughClient`: an existing Piko retry test runs through `GeminiClient`.
- [ ] **Step 2–4:** Run (FAIL), implement, run both gates (PASS).
- [ ] **Step 5:** READMEs (NET side effect for drafts). Ask, then commit.

---

### Task 12: Docs pass

**Files:**
- Modify: `docs/DESKTOP_ARCHITECTURE.md` (one section: session, components, packs, training model; link the spec), `docs/README.md` (index), every README touched in Tasks 1–11 (verify only)
- Delete: docs describing removed systems, unless a task already removed them

- [ ] **Step 1:** `rg -n "bedTrainings|bedExams|DesktopTaskEditor|DesktopCockpitLesson|Training ▾|Exam ▾" docs Assets/_Project/Desktop -g '*.md'`. Expected: no hits outside the spec, this plan and `CHANGES_*` history files.
- [ ] **Step 2:** Each README's Interface section names only files that exist (`rg` every cited `File.cs:` against disk).
- [ ] **Step 3:** Run `graphify update .` from `E:\Ders\Bitirme`.
- [ ] **Step 4:** Run both gates once more. Expected: PASS. Ask, then commit.
