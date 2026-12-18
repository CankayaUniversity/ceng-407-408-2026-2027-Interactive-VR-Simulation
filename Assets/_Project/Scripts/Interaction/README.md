# Simulation.Interaction

## Overview
Interaction contracts and the helicopter-cockpit inspection mode of the training-lab scene
(namespace `Simulation.Interaction`, default runtime assembly). `IInteractable` / `IGrabbable` are the
contracts the desktop ray interactor and the interactables use. `CockpitInspectionManager` drives an
orbit/zoom inspection camera over 22 Airbus H145 cockpit controls, with clickable billboard pins
(`CockpitHotspotPin`) and a screen-space overlay (`CockpitUIOverlay`).

## Interface
- `InteractorContext` struct (`InteractorObject`, `AttachmentPoint`, `IsVRMode`), `IInteractable` (`InteractionID`, `InteractionPrompt`, `CanInteract`, `OnHoverEnter`, `OnHoverExit`, `Interact`), `IGrabbable : IInteractable` (`OnGrab`, `OnRelease`, `UseEquippedItem`) (`IInteractable.cs`).
- `CockpitHotspotData` (`id`, `objectName`, `title`, `subtitle`, `description`, `cameraPosition`, `cameraLookAt`, `fieldOfView`) (`CockpitHotspotData.cs`).
- `CockpitInspectionManager` MonoBehaviour: static `Instance`; `SelectHotspot(id)`, `NextHotspot()`, `PreviousHotspot()`, `ResetToOverview(immediate)`, `FindComponentTransform(name)`, `InitializeDefaultHotspots(force)`; events `OnHotspotChanged(CockpitHotspotData)`, `OnOverviewReset`; public tuning fields (`targetCamera`, smoothing, orbit/zoom sensitivity, FOV limits, overview offsets) (`CockpitInspectionManager.cs`).
- `CockpitHotspotPin` MonoBehaviour (`hotspotId`, `hotspotName`, `visualTransform`, `TriggerSelection()`), requires a `Collider` (`CockpitHotspotPin.cs`).
- `CockpitUIOverlay` MonoBehaviour with uGUI references (bottom bar, prev/next/overview buttons, detail card, keybind hint) (`CockpitUIOverlay.cs`).

## Invariants
- `CockpitInspectionManager` is a scene singleton: a second instance destroys its own GameObject (`CockpitInspectionManager.cs:63-68`).
- `Awake` always reloads the 22 built-in hotspots (`InitializeDefaultHotspots(true)`), so inspector edits to `hotspots` are replaced at runtime (`CockpitInspectionManager.cs:83`, `:450-452`).
- The cockpit root must be named `Helicopter_Cockpit_Modular`; controls are looked up under `Interactive_Controls` by `CockpitHotspotData.objectName` (`CockpitInspectionManager.cs:88`, `:427-448`).
- Hotspot ids are 1..22; number keys 1-9 select ids 1-9 directly (`CockpitInspectionManager.cs:142-149`).
- Keyboard and mouse use the legacy `UnityEngine.Input` API; the project's `activeInputHandler: 2` (Both) must stay enabled (`CockpitInspectionManager.cs:129-187`, `ProjectSettings/ProjectSettings.asset`).
- `CockpitUIOverlay` and `CockpitHotspotPin` reach the manager only through `CockpitInspectionManager.Instance`, which must exist before their `Start` (`CockpitUIOverlay.cs:26-30`, `CockpitHotspotPin.cs:70-73`).

## Side Effects
- File-system writes: none.
- Scene/runtime state: `CockpitInspectionManager` disables any `DesktopPlayerController` or `FirstPersonController` component in the scene (`CockpitInspectionManager.cs:104-118`); forces `Cursor.lockState = None` and `Cursor.visible = true` every frame (`CockpitInspectionManager.cs:97-99`, `:155-159`); sets the camera to perspective with near 0.02 / far 200 (`CockpitInspectionManager.cs:75-80`) and moves it each frame.
- `CockpitHotspotPin` rotates and scales its visual transform every `LateUpdate` (`CockpitHotspotPin.cs:31-51`).
- Logging: `Debug.Log` (`CockpitInspectionManager.cs:115`, `CockpitHotspotPin.cs:76`).
- No network, process, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for this folder)
