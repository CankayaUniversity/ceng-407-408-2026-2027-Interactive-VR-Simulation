# Simulation.UI

## Overview
Screen-space information panel for the operating-room devices in the training-lab scene
(namespace `Simulation.UI`, default runtime assembly). `OperatingRoomSetupUtility` in
[Editor](../Editor/README.md) builds the panel and wires its fields.

## Interface
- `MedicalDeviceUIController : MonoBehaviour`: static `Instance`; `ShowInfo(header, modeBadge, description, footer = null)`, `HideInfo()`, `IsOpen`; serialized TMP fields `deviceInfoPanel`, `headerText`, `modeBadgeText`, `descriptionText`, `instructionFooterText` (`MedicalDeviceUIController.cs`).

## Invariants
- Scene singleton: a second instance destroys its GameObject (`MedicalDeviceUIController.cs:20-30`).
- The panel starts hidden and closes on Q (new Input System) (`MedicalDeviceUIController.cs:32-35`, `:38-45`).
- An empty footer shows `[Q] Close Panel` (`MedicalDeviceUIController.cs:71-73`).
- The serialized field names are set by name from `OperatingRoomSetupUtility.cs:337-343`; renaming them breaks the setup menu.

## Side Effects
- File-system writes: none.
- Scene state: activates/deactivates the panel and sets TMP texts.
- No network, process, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for this folder)
