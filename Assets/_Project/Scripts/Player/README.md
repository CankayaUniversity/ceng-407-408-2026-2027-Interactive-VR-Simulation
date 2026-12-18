# Simulation.Player

## Overview
First-person desktop player for the training-lab scene (namespace `Simulation.Player`, default runtime
assembly): WASD movement with mouse look on a `CharacterController`, and a centre-screen ray that
hovers and activates `IInteractable` objects.

## Interface
- `DesktopPlayerController : MonoBehaviour` (requires `CharacterController`; serialized `moveSpeed`, `gravity`, `cameraTransform`, `mouseSensitivity`, `maxLookAngle`; `LockCursor(bool)`) (`DesktopPlayerController.cs`).
- `DesktopRayInteractor : MonoBehaviour` (serialized `playerCamera`, `interactionDistance = 3.0`, `interactableLayer`, `promptText`) (`DesktopRayInteractor.cs`).
- Contracts used: `IInteractable`, `InteractorContext` from [Interaction](../Interaction/README.md).

## Invariants
- Input uses the new Input System (`UnityEngine.InputSystem.Keyboard` / `Mouse`) (`DesktopPlayerController.cs:2`, `DesktopRayInteractor.cs:2`).
- Movement and look run only while the cursor is locked: left click locks, Esc releases (`DesktopPlayerController.cs:32-47`).
- Interaction fires on E, or on left click only while the cursor is locked, and only if `CanInteract` is true (`DesktopRayInteractor.cs:39-48`).
- The ray starts at the viewport centre `(0.5, 0.5)` and needs a collider with an `IInteractable` component (`DesktopRayInteractor.cs:53-57`).
- `CockpitInspectionManager` disables `DesktopPlayerController` by type name, so the class name must not change (`../Interaction/CockpitInspectionManager.cs:110-113`).

## Side Effects
- File-system writes: none.
- Global state: `Cursor.lockState` and `Cursor.visible` (`DesktopPlayerController.cs:90-95`).
- Scene state: moves the player through `CharacterController.Move` and rotates the camera (`DesktopPlayerController.cs:65-88`); updates the TMP prompt text (`DesktopRayInteractor.cs:30`, `:64`, `:79`).
- No network, process, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for this folder)
