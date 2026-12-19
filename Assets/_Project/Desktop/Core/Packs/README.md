# Core/Packs

## Overview
Engine-free content-pack pieces of `WorkplaceStudio.Core`: the device actions each pack offers to training steps,
the cockpit takeoff training, and the pack rules that judge device actions during a `TrainingRun`.
The generic catalogue and `CompositeRules` live in `../StepCatalogue.cs`.

## Interface
- `NursingActions.All` (`NursingActions.cs`): `StepAction`s built from `PracticeTasks.For(kind)` for every `DeviceLibrary.All` kind; `Values` are the step type's settings, and `Satisfied` calls `PracticeTaskCatalogue.Satisfied`.
- `NursingRules` (`NursingActions.cs`): `Check` returns `HygieneCode` ("hygiene") when a patient device (`bed`, `monitor`, `pump`, `oxygen`, `bp`) is used before `PracticeTasks.CleanHands`; `HandsClean`, `Reset()`. `Touch` is the shared check that `EquipmentPracticeGuide` calls.
- `CockpitActions.All` (`CockpitActions.cs`): the 12 `CockpitChecklist.Steps`, kind `"cockpit"`, `Action = EquipmentAction.ToString()`, no values.
- `CockpitTraining.Default()` (`CockpitActions.cs`): ordered training `cockpit-takeoff`, 12 device steps on `CockpitChecklist.EquipmentId`, all `exam = true`, text and hint from `CockpitText` in both languages, `allowedMistakes = CockpitChecklist.MistakesToPass`; `Feedback(language, exam, code, action, current)` formats mistake text; `Nudge(language, exam, current, knots)` returns the late-pull prompt in Training mode only.
- `CockpitRules` (`CockpitActions.cs`): `Check` returns `LateCode` ("late") for `PullYoke` when the `"airspeed"` signal (`AirspeedSignal`) is at or above `CockpitChecklist.LateKnots`; `IsLate` is shared with `CockpitTraining.Nudge`.
- `NursingProjectFixes.Apply(project)` (`NursingProjectFixes.cs`): the formatVersion 1 fix-ups of the shipped nursing room (old hand-rub dispenser, hygiene point, stock waste view); called from `TrainingProject.AfterRead`.

## Invariants
- Rules never throw on a missing signal or unknown kind; they return null.
- Rule logic lives here only; the cockpit guide is gone; the equipment guides remain for the practice room.
- `NursingRules` is stateful per run; the runner calls `Reset()` at `TrainingRun.Start`. `Check` reports one `hygiene` mistake per missed hand cleaning, then stays silent until the hands are cleaned (`Touch` itself, used by the practice guides, is unchanged).

## Side Effects
None. No IO, no engine references.
