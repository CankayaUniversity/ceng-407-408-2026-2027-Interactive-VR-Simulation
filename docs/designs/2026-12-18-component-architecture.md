# Component-based Workplace Studio: one training model, one library, one picker

Date: 2026-12-18. Status: draft, awaiting the user's approval.
Scope: the Unity desktop app (`Assets/_Project/Desktop`). The Python scene engine is out of scope.

## 1. Intent

The user's rule: anything that works in one scene must be usable in any other scene. Features are
components. They are not bolted onto one room. Concretely:

- Piko's voice works in every scene and in every training, not only in the equipment practice room.
- "Add to exam" works everywhere. Exams are not a bed-only or cockpit-only feature.
- One general library holds everything that can be added. One consistent picker chooses from it.
- A meaningful part at a hotspot point (a device that can carry a training, such as a bed or a cockpit)
  can be added to that library. Unrelated parts cannot.
- Trainings can be edited: add steps and content freely, and revise existing trainings.
- Documentation stays clean in every project.

The instructor's picture of it: you enter a scene and a default training is there. You change it the
way you want, in two ways that work together:
1. **Request box.** Write a request ("put the patient to bed, set the pump to 50 ml/h, then ask about
   hand hygiene"). The AI prepares a draft training for this scene.
2. **Library.** Pick an item from the library and add it to a training.

## 2. What exists today (2026-12-18)

| Feature | Where it lives | Coupling |
|---|---|---|
| Piko voice (`PikoPracticeVoice`) | `PikoPortrait` component, called from `DesktopEquipmentPractice.cs:123` and `DesktopTaskEditor.cs:352` | Speaks only practice-room hints. The cockpit guide never sends hints (commit `ca77d7c` on `feature/cockpit-takeoff`). |
| Exam | `TrainingProject.bedExams` (`TrainingData.cs:69`), `Exam ▾` menu (`DesktopTrainingUI.cs:25`); cockpit has its own exam in `CockpitLesson` | Two unrelated exam systems. Bed exams are a target angle and a patient request. |
| Training | `bedTrainings` (bed only); per-device `EquipmentDefinition.task` (`List<PracticeTaskStep>`, 1..12 steps, one device); cockpit takeoff hard-coded in `CockpitChecklist` | Every training is bound to one device. |
| Library | `DeviceLibrary.All`: 8 devices fixed in code, looks taken from the nursing-room GLB (`DesktopBootstrap.cs:80-82`) | No user models. `Hotspot` has no model field (`TrainingData.cs:33-39`). |
| Pickers | `Training ▾` / `Exam ▾` menus, library device menu (`DesktopDeviceLibrary.cs`), Preview `⋯` menu (`DesktopScenePreview.cs:473`), Preview Training menu | Each feature has its own menu. |
| Scene-specific code | `environmentId == "nursing-skills-room"` checks in `TrainingData.cs:88`, `DesktopEquipmentUI.cs:22`, `LocalSceneLoader.cs:75`; cockpit recognized by node names (`CockpitRecognition`) | Scene identity is checked by string compares in shared code. |
| Host | `DesktopBootstrap`: one MonoBehaviour split into about 12 partial files | Every feature reads and writes the shared fields of this class (`activeExam`, `equipmentPractice`, `editing`, ...). |

Note: the cockpit takeoff lives on `feature/cockpit-takeoff` (worktree `ivs-takeoff`, HEAD `1ebe157`).
It is not merged into `feature/scene-screen`. This design covers it.

## 3. Goals, non-goals, anti-goals

Goals
- G1. One training model: a training is an ordered list of steps over the whole scene. A step may
  target any device, any point, Piko or a question. One training can use several devices.
- G2. Each scene has a default training. Any training can be edited by hand and through the AI
  request box. Both edit the same step list.
- G3. Exam is a mode of a training. It uses the same steps with no hints, and it gives a score. "Add to
  exam" marks a step as asked in exam mode.
- G4. Scene-independent components: Piko voice, training runner, library placement and the picker
  attach to every scene in the same way.
- G5. One library: built-in devices and recognized devices cut out of users' scenes, stored once,
  usable in every scene.
- G6. One picker UI for "what to add", used for placing items, adding training steps and adding exam
  steps.
- G7. Scene-specific code (nursing room, cockpit) moves into content packs. A pack registers devices and
  step actions. Shared code never compares environment ids.
- G8. Every component folder keeps a README in the existing format (Overview / Interface / Invariants
  / Side Effects). The README changes in the same commit as the code.

Non-goals
- AI that generates 3D models or new device behaviour. The AI only arranges steps from what the scene
  already has.
- Sharing the library between machines or users.
- VR, multiplayer, Unity ECS/DOTS.
- Changes to the Python scene engine.

Anti-goals (a failure even if it technically works)
- A feature that works in only one scene.
- A second picker or a feature-private menu for "add".
- The AI changing a training without the instructor seeing and accepting the draft.
- `Core` depending on `UnityEngine`.
- Saved projects that no longer open.

## 4. Constraints

- `WorkplaceStudio.Core` keeps `noEngineReferences: true`, C# 9, warnings as errors. It is tested by
  `desktop-tests` (`dotnet run`). All new data, validation, migration and prompt logic goes there.
- Existing `project.json` files (`formatVersion 1`) must open. Old fields are read and converted on load.
- Existing caps stay where they apply: at most 32 areas, 100 hotspots, 64 equipment items per scene.
- Only one AI provider: Gemini through the existing `PikoAiConfig` key. There is no second API key.
- Data paths go through `StudioPaths`. A separate session is redesigning the folder layout
  (`docs/designs/2026-12-18-workspace-layout.md`). The new library folder follows whatever that
  design decides.
- The cockpit branch must be merged before the migration of the cockpit takeoff (see Section 9).

## 5. Approaches considered

1. **Data-driven steps and scene-independent components (chosen).** Trainings are JSON step lists
   defined in `Core`. Runtime features are Unity components that attach to every scene. Scene-specific
   code becomes content packs.
   Trade-off: existing bed lessons, device tasks and the cockpit takeoff must be migrated once.
2. **Unity-native prefabs and ScriptableObjects.** Each feature is a prefab and the library is a set of
   ScriptableObject assets.
   Rejected: an instructor cannot create ScriptableObjects inside the built app, and generated scenes
   are runtime GLBs. It would also pull `Core` logic into Unity and break the `dotnet` tests.
3. **Generalize in place.** Keep `DesktopBootstrap` and generalize features one by one.
   Rejected: cheapest, but the god class stays and features drift back into scene-specific code. It
   does not guarantee "anything in one scene works in every scene".

The user chose approach 1 on 2026-12-18.

## 6. Design

### 6.1 Training model (Core)

```
TrainingProject
  trainings: List<Training>          // new
  defaultTrainingId: string          // new; the training shown on entering the scene

Training
  id, title
  allowedMistakes: int = 2           // exam pass rule; the cockpit's existing MistakesToPass
  steps: List<TrainingStep>

TrainingStep
  id
  kind: "device" | "visit" | "say" | "question"
  target: string                     // equipment id (device) or hotspot id (visit); empty otherwise
  action: string, value: int         // device: the same action/value pair as PracticeTaskStep today
  text: string                       // instruction shown to the trainee, spoken by Piko in training mode
  hint: string                       // optional extra help; never shown in exam mode
  exam: bool                         // asked in exam mode ("Add to exam")
  question: { prompt, choices[2..4], answer }   // kind == question only
```

Step kinds:
- `device`: done when the target device's state matches the action and value. This reuses the
  state-checked rule that `BedTask` and `PracticeTasks` use today, so steps may come in any order the
  instructor chooses. Which actions a device accepts comes from its pack's catalogue.
- `visit`: done when the trainee reaches the hotspot (the same arrival as `GoToPoint`).
- `say`: Piko says `text`. The trainee continues with Next.
- `question`: multiple choice. In training mode a wrong answer shows the hint. In exam mode it counts
  as a mistake.

Validation (`TrainingValidation.Training`): 1..64 steps per training, at most 32 trainings per scene,
every target exists in the scene, every device action is in that device's catalogue, text 2000 chars
at most. (64 and 32 are my call; the old 12-step cap was per device.)

Migration on load (formatVersion 1 → 2, written as 2 on the next save):
- each `bedTrainings` entry → a training with one `device` step (backrest angle) and its patient
  request as `text`;
- each `bedExams` entry → the same, with `exam = true`;
- each `EquipmentDefinition.task` → a training named after the device with its steps;
- the cockpit takeoff → a built-in default training provided by the cockpit pack (its 12 checklist
  steps as `device` steps on the `cockpit` equipment).
Old fields are read only and never written again. Migration is tested in `desktop-tests` on real
formatVersion 1 fixtures.

Default training: if a scene has no `defaultTrainingId`, it gets one on first open. A pack may provide
it (the cockpit takeoff, the nursing room's existing task). Otherwise it is a tour that visits every
point in `PointOrder`. (My call: a scene without points gets an empty training the instructor fills.)

Text is bilingual, like the cockpit and Piko today: `text`, `hint`, `question.prompt` and choices are
`{ en, tr }` pairs. The runner shows the Piko language and falls back to the other language when one is
empty. A pack's default training is not copied into `project.json` until the instructor edits it, so
pack text stays resolved from code. A request-box draft fills the current language and copies it into
the other. (Builder check; my call.)

Order and mistakes (builder check; my call, keeping today's behaviour):
- `Training.ordered: bool`. With `true`, steps must be done in order (cockpit takeoff). With `false`,
  device steps are checked against state in any order (bed and device tasks today).
- A mistake is: a wrong answer to a question; a device action that the current step does not expect
  (wrong control, too early, already done); or a pack rule. Packs keep their own rules through
  `IContentPack.Rules` (6.4): the cockpit's late-rotation and airspeed nudge, the nursing room's
  "hands not cleaned before touching the patient".

### 6.2 Modes

One runner, two modes:
- **Training:** steps in the training's order rule, hints on, Piko speaks every step's `text` and hint.
- **Exam:** every step still has to be done, so dependent steps (start the engine before takeoff) keep
  working. Only steps with `exam = true` are scored. No hints and Piko stays silent. The result card
  shows the score and pass/fail against `allowedMistakes`. (Builder check; my call.)
The cockpit's start, checklist and result cards become the shared training/exam cards.

### 6.3 Scene-independent components (Runtime)

A `SceneSession` is created when a scene opens and disposed when it closes. It owns a
`SceneContext` (loaded scene, project, navigation, UI root, active mode) and attaches every
registered component:

```
interface ISceneComponent { void Attach(SceneContext context); void Detach(); }
```

Components (each in its own folder under `Desktop/Runtime/Components/`, each with a README):
- `TrainingRunner`: runs a training in either mode and raises `StepStarted`, `StepDone`,
  `Mistake` and `Finished`. It replaces `activeExam`, `activeTraining`, the practice guide wiring and
  `DesktopCockpitLesson`'s flow.
- `PikoGuide`: listens to `TrainingRunner` and speaks step text through the existing
  `PikoPracticeVoice`. It works in every scene. The cockpit now sends its steps to Piko, which
  reverses the `ca77d7c` choice on purpose.
- `LibraryPlacer`: places library items (devices and models) on floor or wall, as
  `DesktopDeviceLibrary` does today.
- `ItemPicker`: the one picker (6.5).
- `TrainingEditor`: the step-list editor and the request box (6.6). It replaces `DesktopTaskEditor`
  and the bed lesson editor.
- `LibraryExport`: offers "Add to library" on hotspots of recognized devices and exports the part (6.5).

`DesktopBootstrap` keeps the app shell (home, open/save, settings, navigation). Feature fields move
out of it into the components. Components talk through `SceneContext` and runner events, not through
each other's fields.

Known exception: the isolated equipment practice room stays a per-device drill on EquipmentPracticeGuide; scene trainings use TrainingRunner.

### 6.4 Content packs

```
interface IContentPack
{
    bool AppliesTo(LoadedScene scene);          // by node names or equipment kinds, never by environmentId
    IEnumerable<LibraryItem> Items { get; }     // devices this pack adds to the library
    IEnumerable<StepActionCatalogue> Actions { get; } // device actions a step may use
    void Build(SceneContext context);            // rigs, repairs, lighting
    IStepRules Rules { get; }                    // extra mistakes and nudges (timing, hygiene); optional
    Training DefaultTraining(TrainingProject project); // optional
}
```

`Items`, `Actions` and `Rules` are always registered, in every scene: a pump can be placed in the
cockpit and used in a training there (G5). Only `Build` and `DefaultTraining` depend on `AppliesTo`.
The catalogue sent to the request box is built the same way.

- `NursingPack`: the 8 library devices, `EquipmentRig`, `RoomRepairs`, `NursingDaylight`, practice props.
- `CockpitPack`: `CockpitRecognition`, `CockpitRig`, the engine, flight and dials, the takeoff default
  training.

Packs are plain registrations in code. Adding a pack means adding a class and registering it, with no
edits in shared code. The `environmentId == "nursing-skills-room"` checks move into `NursingPack.AppliesTo`.

### 6.5 One library, one picker

Library = pack items plus devices users added from their scenes:
- `LibraryItem { id, title, kind: device | model, mount, source }`.
- User models are stored once as content-addressed GLBs, with a `library.json` index, in
  `StudioPaths.Library` = `<DataRoot>\Library` (new). If the workspace-layout design moves the data
  root, the library moves with it. Nothing waits on that design. (Builder check; my call.) GLBs pass
  `GlbFiles.Verify` as every runtime GLB does today.
- **Add to library cuts a part out of the scene** (the user chose this on 2026-12-18). Only parts that
  can carry a training qualify:
  1. The "Add to library" button appears only on a hotspot whose `targetNode` a pack recognizes as a
     device: bed, monitor, pump, cockpit and so on. It does not appear on a cabinet or a wall corner.
  2. The unit is the whole device, never one control. A fuel selector alone cannot be added. The
     cockpit is added whole, with its fuel selector, throttle, yoke and gauges, so the takeoff training
     still works wherever it is placed.
  3. Studio exports the recognized node and its subtree from the loaded scene to a new GLB with
     glTFast's runtime export (`GLTFast.Export`, already in `com.unity.cloud.gltfast` 6.19.0). Node
     names are kept, so the pack recognizes the device again in any scene and its step actions work.
     The export passes `GlbFiles.Verify` like every other GLB.
  4. The library entry stores the GLB, the device kind (which pack's actions apply) and the source
     scene.
- A library device from a user's scene behaves exactly like a built-in pack device: it can be placed
  in any scene and used by `device` steps.
- Limit: a device no pack recognizes (a new ultrasound machine, for example) cannot be added until a
  pack for it exists. Without behaviour there is nothing to train on.
- No `Hotspot` schema change is needed: the part is found through the existing `targetNode`. The points of a
  generated scene name no node; for them it is the smallest part within 10 cm of the point.

`ItemPicker` is one panel with sections: **Devices**, **Models**, **Steps** (the four step kinds) and
**Trainings**. Every "add" entry point opens it, filtered to what fits there:
- placing in the scene → Devices and Models;
- adding to a training → Steps, plus Devices and points as targets;
- "Add to exam" → a toggle on a step, not a separate picker.
It replaces the `Training ▾` / `Exam ▾` menus, the library device menu and the add items in the Preview
`⋯` menu. The area dropdown (`AreaPicker`) stays: it chooses a parent, not what to add.
The picker's look is a visible design call: it is decided with the user on mockups before it is built.

### 6.6 Editing trainings and the request box

`TrainingEditor` shows the step list. You can add (through `ItemPicker`), reorder, delete, edit text,
hint and value, and toggle "In exam". You can also duplicate a training, rename it and set it as the
scene default.

Request box:
1. The instructor writes a request.
2. `Core.TrainingDraftPrompt` builds a Gemini request. The scene's catalogue goes in as the only
   allowed vocabulary: equipment ids and their actions, hotspot ids and titles, and the current
   training if it is being revised.
3. The reply must be JSON steps. `TrainingDraftPrompt.Parse` reads it and `TrainingValidation`
   checks every step. Invalid steps are dropped and listed in the draft.
4. The draft opens in the editor as a preview, next to the current list. **Accept** replaces or appends.
   **Discard** throws it away. Nothing is saved before Accept.
The HTTP call reuses Piko's Gemini client. Extract it from `PikoPortrait` into a shared `GeminiClient`
in Runtime, keeping the one-request-at-a-time rule, the retry and the fallback model.

### 6.7 Documentation rule

- Every new or changed folder keeps its README in the existing four-part format. The README changes in
  the same commit as the code.
- `docs/DESKTOP_ARCHITECTURE.md` gets one section on sessions, components, packs and the training model.
  It links to this design.
- Old docs that describe the removed per-feature systems (bed lessons, device-task editor) are updated
  or deleted in the commit that removes the code. No stale doc stays behind.

## 7. Side effects introduced

- WRITE: the library folder (`library.json` and `<sha256>.glb` files), path from the workspace-layout design.
- WRITE: `project.json` written as `formatVersion 2` after the first save of a migrated project. The old
  file stays as `project.previous.json` (existing `ProjectStore` behaviour).
- NET: Gemini `generateContent` for training drafts, the same endpoint and key as Piko.

## 8. Left to the builder

- File and class layout inside `Runtime/Components/` and the pack folders.
- How `SceneSession` replaces the open/close paths in `DesktopStudioHost.EnterScene` and `GoHome`.
- Gemini prompt wording and the JSON schema text for drafts.
- Test split between `desktop-tests` (model, validation, migration, prompt/parse) and Unity EditMode
  tests (runner, components, packs).

## 9. Order of work (input to the plan)

0. Merge `feature/cockpit-takeoff` into `feature/scene-screen` (the user decides when).
1. Core: training model, validation, migration with fixtures.
2. Runtime: `SceneSession`, `ISceneComponent`, `IContentPack`; move the nursing and cockpit code into packs.
3. `TrainingRunner` with both modes and the shared cards; retire the old lesson, exam and practice flows.
4. `PikoGuide` in every scene.
5. Library: `StudioPaths.Library`, `library.json`, runtime GLB export of recognized devices, "Add to library".
6. `ItemPicker` (after mockups approved by the user), replacing the old menus.
7. `TrainingEditor` and the request box.
8. Docs pass: READMEs, `DESKTOP_ARCHITECTURE.md`, removal of stale docs.
