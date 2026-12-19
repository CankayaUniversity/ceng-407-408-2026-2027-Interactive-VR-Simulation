# WorkplaceStudio.Desktop (Runtime/Components)

## Overview
The scene session and the component contract. Every opened scene gets one `SceneSession`; scene-independent
components (`TrainingRunner`, `PikoGuide`, `LibraryExport`, and `LibraryPlacer` now; picker and editor in later tasks) attach to it, and content packs
(`../Packs`) contribute the scene-specific parts.

## Interface
- `ISceneComponent` (`ISceneComponent.cs:5`): `Attach(SceneContext)`, `Detach()`.
- `SceneContext` (`SceneContext.cs:8`): `Scene`, `Project`, `Navigation`, `Root`, `KeyLight`, `Catalogue`, `Rules`, `ActivePacks`, event `Changed` (`RaiseChanged()`), `Own(IDisposable)`.
- `SceneSession` (`SceneSession.cs:10`): `Open(context, components)` fills `Catalogue`, `Rules`, `ActivePacks`, runs `Build` of the applying packs, attaches the components; `Dispose()` detaches them in reverse order and disposes what packs handed to `Own`.
- `TrainingRunner : ISceneComponent` (`TrainingRunner.cs:12`): `Active` (`:21`), `Run` (`:22`), `Training` (`:23`), `Mode` (`:24`), `LastMistake` (`:26`), `MistakeSteps` (`:28`), `Trainings` (project `trainings`, then the active packs' defaults and `Default` when the project has none with that `id`), `Default` (`DefaultTraining.Choose`, kept until `SceneContext.Changed`), `Find` (`:60`), `Start(trainingId, mode)` (`:64-88`), `Stop` (`:90-96`), `Next` (`:98`), `Answer` (`:99`), `Arrived` (`:100`), `IsDone` (`:101`), `Uses(equipmentId)` (`:103`), `Describe` (`:106-113`), `ActionTitle` (`:116-121`); events `Started`, `Ended` (`:29`), `Changed` (`:31`).
- `TrainingCards` (`TrainingCards.cs:12`): static `Start(training, language, begin, close)` (`:54-64`, `Exam` button only when `TrainingRun.HasExamSteps`), `Step(runner, language, feedback, leave)` (`:68-107`, rows, current step, hint and mistake count in `Training` mode only, `Next` for `say` steps, choices for `question` steps), `Result(runner, language, again, finish)` (`:110-126`), `MistakeText` (`:47-51`), `Get` (`:41-42`) backed by bilingual `Texts` (`:14-39`); uses `cockpit-card`, `cockpit-start`, `cockpit-lesson-card`, `cockpit-result`, `cockpit-hint`, `cockpit-feedback` USS classes.
- `PikoGuide : ISceneComponent` (`PikoGuide.cs:10`): `PikoGuide(runner, language, speak, prepare)`. In `Training` mode it says each step as it starts (`TrainingRunner.Describe`, then the step's hint without a leading "Piko · ") and prepares the next unfinished step's sentence. The host passes `PikoPortrait.Speak` and `PikoPortrait.PrepareToSpeak` (`DesktopEquipmentUI.OpenSession`).
- `LibraryExport : ISceneComponent` (`LibraryExport.cs`): `CanAdd(spot, out equipmentKind)` checks recognized `FromModel` devices and `CockpitRig.AircraftRoots` outside `LibraryDeviceMarker`; `Add(spot, cancellation)` exports the cockpit (`Cockpit.AircraftRoots`) or single-node device (`Scene.Pristine` or live clones) with `GLTFast.Export.GameObjectExport` (loading `Resources/GltfExportShaders` once) into `LibraryIndex`.
- `ILibraryHost` (`LibraryPlacer.cs`): host contract for `LibraryPlacer` (`CanPlace`, `BeginPlacing`, `PointerRay`, `Message`, `Confirm`, `Changed`, `SelectDevice`, `ActiveArea`, `BindEquipmentUI`, `ReopenSession`, `Language`).
- `LibraryPlacer : ISceneComponent` (`LibraryPlacer.cs`): `Active`, `Start(LibraryItem)`, `Start(EquipmentDefinition)`, `Update()`, `Commit()`, `Cancel(string)`, `Turn(float)`, `Turn(EquipmentDefinition, float)`, `Remove(EquipmentDefinition)`; places floor/wall library devices with a live ghost preview, moves/turns/removes them, keeps hotspots and views following via `FollowDevice`/`DeviceView`/`DeviceAreas`, and enforces device/hotspot/view caps (`64`/`100`/`32`).

- `TrainingRunner.CanUse(id)`: the training's devices plus any `hygiene` (hand-rub) device; `CurrentVisit`: the point the current visit step asks for (it stays reachable during a run; `Arrived` completes the step). A press that changes the current step's setting without reaching it reports that setting (`StepCatalogue.ValueOf`), so ordered runs see an adjustment.

## Invariants
- Catalogue and rules come from all packs; `Build` and `ActivePacks` only from packs whose `AppliesTo(scene)` is true.
- Rules are stateful, so every session builds a fresh `CompositeRules` from new pack rule instances (`IContentPack.Rules` returns a new instance per get).
- A pack whose `Build` throws is logged and skipped; the scene still opens (`SceneSession.cs`).
- `Dispose` is idempotent; each component gets exactly one `Detach`.
- The host calls `SceneContext.RaiseChanged()` after every accepted project change (`DesktopBootstrap.Changed`).
- The host opens the session when a scene finishes loading and closes it when the scene unloads, so a scene behind the home screen keeps its session.
- `TrainingRunner.Start` throws in `Exam` mode without exam steps (`TrainingRunner.cs:68`), resets the room devices the training uses with `EquipmentAction.Reset` (`:73-75`), and replaces a running run (used by `Again`) without raising `Ended` (`:71,86`); `Stop` and `Detach` stop a run and raise `Ended` (`:34,90-96`).
- `TrainingRunner` subscribes to the room `EquipmentRig` and cockpit rig sessions only while running (`TrainingRunner.cs:79-84,126-132`): `Performed` reports the step whose state `StepCatalogue.Satisfied` says the device reached, else the action name, passing pre-action airspeed as `CockpitRules.AirspeedSignal` (`:134-147`); `Reset` events are ignored (`:137`); `Rejected` events go to `TrainingRun.Refused` (`:149-154`).
- `PikoGuide` says and prepares nothing in `Exam` mode, does not repeat a step that an unordered run starts again, and stops Piko (`speak(null)`) when the run finishes, ends or is replaced and when it is detached.
- `LibraryPlacer.Detach` cancels an active placement without a message (`Cancel(null)`); placing or removing a cockpit reopens the `SceneSession` while keeping the captured `SceneContext` to finish creating its view and hotspot.

## Side Effects
`PikoGuide` makes Piko talk, which runs the voice process (PROCESS in `../README.md`). `LibraryExport.Add` writes a temporary `.glb` in the library folder and publishes `<sha256>.glb` and `library.json` via `Core.LibraryIndex.Add`, deleting the temporary file and temporary Unity objects in `finally`. Packs' `Build` may change lights and scene objects (see `../Packs/README.md`).
