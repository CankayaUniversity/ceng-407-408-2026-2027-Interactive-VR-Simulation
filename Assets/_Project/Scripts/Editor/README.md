# Simulation.Editor

## Overview
Editor menu utilities for the original training-lab scene `Assets/_Project/Scenes/02_TrainingLab.unity`
(namespace `Simulation.Editor`, compiled into the default editor assembly; no `.asmdef` here). They
rebuild the scene contents for the helicopter cockpit or the operating room and make a WebGL development
build. Both setup classes carry `[InitializeOnLoad]`, but their auto-run hooks are commented out, so
nothing runs until a menu item is chosen.

## Interface
- `CockpitSetupUtility.ReplacePlaceholder()`: menu `Simulation/Replace Placeholder With Modular Cockpit` (`CockpitSetupUtility.cs:23-220`).
- `OperatingRoomSetupUtility.SetupOperatingRoomScene()`: menu `Simulation/Setup Operating Room Environment` (`OperatingRoomSetupUtility.cs:35-181`).
- `WebGLBuildTool.BuildWebGLDevelopment()`: menu `Simulation/Build WebGL (Development)`; batch-mode argument `-workplaceWebGLFolder <path>` overrides the default `Builds/WebGL` output folder (`WebGLBuildTool.cs:15-55`).
- Uses: `CockpitInspectionManager`, `CockpitHotspotPin`, `CockpitUIOverlay` from [Interaction](../Interaction/README.md); `MedicalDeviceHotspot`, `DeviceHowItWorksOrb` from [Interactables](../Interactables/README.md); `MedicalDeviceUIController` from [UI](../UI/README.md); `DesktopPlayerController`, `DesktopRayInteractor` from [Player](../Player/README.md).

## Invariants
- Both setup utilities target `Assets/_Project/Scenes/02_TrainingLab.unity` and open it if it is not active (`CockpitSetupUtility.cs:16`, `:28-31`; `OperatingRoomSetupUtility.cs:20`, `:40-43`).
- Scene objects are found by name: `EmergencyButton`, `Cube`, `Helicopter_Cockpit_Modular`, `Cockpit_Hotspot_Pins`, `CockpitInspectionManager`, `Cockpit_UI_Canvas`, `Floor`, `OperatingRoom_Environment`, `Medical_Devices_Root`, `Canvas`, `Player`, `PromptText`. Renaming them breaks re-runs (`CockpitSetupUtility.cs:36-66`; `OperatingRoomSetupUtility.cs:101-122`, `:194`, `:490`, `:529`).
- The cockpit FBX is loaded from `Assets/_Project/Art/Models/Cockpit/Helicopter_Cockpit_Modular.fbx`, else `Assets/Models/Cockpit/Helicopter_Cockpit_Modular.fbx` (`CockpitSetupUtility.cs:14-15`, `:69-73`). It must have 22 controls under `Interactive_Controls` named as in `CockpitInspectionManager.hotspots` (`CockpitSetupUtility.cs:147-153`).
- Pin textures are expected at `Assets/_Project/Art/Textures/Cockpit/Pins/Pin_01.png` .. `Pin_22.png` (`CockpitSetupUtility.cs:17`, `:183`).
- Operating-room textures `Volumetric_OR_Room1..4.jpg` and the FBX `OP_Mitte.fbx` live in `Assets/_Project/Art/Models/OperatingRoom` (`OperatingRoomSetupUtility.cs:17-19`, `:67-72`).
- Every scene object removal and creation is registered with `Undo` in the cockpit utility (`CockpitSetupUtility.cs:41-65`, `:87`, `:131`, `:136`, `:232`).

## Side Effects
`<root>` = Unity project root `E:\Ders\Bitirme\interactive-vr-simulation`.

- WRITE: `CockpitSetupUtility.cs:216` | saves the rebuilt scene (cockpit instance, 22 pins, manager, UI canvas, camera pose) | `<root>\Assets\_Project\Scenes\02_TrainingLab.unity`
- WRITE: `CockpitSetupUtility.cs:217` | `AssetDatabase.SaveAssets` (pin materials are created in memory, not as `.mat` assets) | dirty assets under `<root>\Assets\`
- WRITE: `OperatingRoomSetupUtility.cs:50` | creates the materials folder if missing | `<root>\Assets\_Project\Art\Models\OperatingRoom\Materials\`
- WRITE: `OperatingRoomSetupUtility.cs:57-58` | sets `addCollider = true` and reimports the model (writes its import settings) | `<root>\Assets\_Project\Art\Models\OperatingRoom\OP_Mitte.fbx.meta`
- WRITE: `OperatingRoomSetupUtility.cs:81` | creates URP materials that do not exist yet | `<root>\Assets\_Project\Art\Models\OperatingRoom\Materials\Mat_OP_Room1.mat` .. `Mat_OP_Room4.mat`
- WRITE: `OperatingRoomSetupUtility.cs:95`, `:98` | updates shader/texture/smoothness and saves | the same four `.mat` files
- WRITE: `OperatingRoomSetupUtility.cs:177` | saves the rebuilt scene (room instance with mesh colliders, device hotspots and orbs, UI panel, player pose) | `<root>\Assets\_Project\Scenes\02_TrainingLab.unity`
- WRITE: `OperatingRoomSetupUtility.cs:178` | `AssetDatabase.SaveAssets` | dirty assets under `<root>\Assets\`
- WRITE: `WebGLBuildTool.cs:28` | creates the build folder (`<root>\Builds\WebGL\` by default, or full path from `-workplaceWebGLFolder`) | `<buildPath>`
- WRITE: `WebGLBuildTool.cs:43` | `BuildPipeline.BuildPlayer` WebGL with `BuildOptions.Development` | `<buildPath>`
- Process launch: `EditorUtility.RevealInFinder(buildPath)` opens Explorer on success (`WebGLBuildTool.cs:49`).
- Scene mutation: destroys and recreates named GameObjects in the open scene (`CockpitSetupUtility.cs:36-66`; `OperatingRoomSetupUtility.cs:114-122`); disables and re-enables the player's `CharacterController` to move it (`OperatingRoomSetupUtility.cs:497-509`).
- Logging: `Debug.Log` / `LogWarning` / `LogError` to the Editor log.
- No network, registry or PlayerPrefs access.

## Verification
- Run: `powershell -File desktop-tools/Test-Unity.ps1` (Unity EditMode tests; the default filter `WorkplaceStudio.Tests` has no tests for these menus)
