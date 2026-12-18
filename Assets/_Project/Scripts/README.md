# Scripts

## Overview
Scripts of the original Unity training lab (`Assets/_Project/Scenes/02_TrainingLab.unity`): a
first-person desktop player, an `IInteractable` contract with operating-room device hotspots, a
helicopter-cockpit inspection mode, a WebGL-to-page bridge, and editor menus that rebuild the scene
and build WebGL. They use the `Simulation.*` namespaces and compile into Unity's default assemblies
(no `.asmdef`). They are separate from the Workplace Studio desktop app in `../Desktop`.
`Core/` and `ScenarioSystem/` are empty.

## Subdirectories & Boundaries
- Editor: [./Editor/README.md](./Editor/README.md) - menus that rebuild `02_TrainingLab.unity` for the cockpit or operating room and build WebGL to `Builds/WebGL`. Saves the scene, creates `.mat` assets, reimports `OP_Mitte.fbx`.
- Interaction: [./Interaction/README.md](./Interaction/README.md) - `IInteractable` / `IGrabbable` contracts and the 22-hotspot cockpit inspection camera, pins and overlay.
- Interactables: [./Interactables/README.md](./Interactables/README.md) - emergency button and two-stage medical-device hotspots; report step progress through WebBridge.
- Player: [./Player/README.md](./Player/README.md) - WASD/mouse-look controller and centre-screen interaction ray (new Input System).
- UI: [./UI/README.md](./UI/README.md) - singleton device information panel.
- WebBridge: [./WebBridge/README.md](./WebBridge/README.md) - WebGL `DllImport("__Internal")` calls to the host page and `SendMessage` receivers.

## Boundary notes
- Only `Editor/` writes files; all writes stay in this repository (`Assets/_Project/Scenes/02_TrainingLab.unity`, `Assets/_Project/Art/Models/OperatingRoom/...`, `Builds/WebGL/`).
- Runtime scripts touch only scene state, `Cursor` state and, in WebGL players, the page through `Assets/Plugins/WebGL/WebBridge.jslib`.
- Two input stacks are in use: `Player/` and `UI/` use the new Input System, `Interaction/CockpitInspectionManager` uses legacy `Input`; the project runs both (`activeInputHandler: 2`).
- Verification: `powershell -File desktop-tools/Test-Unity.ps1` (no tests target these folders under the default filter).
