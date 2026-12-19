# WorkplaceStudio.Desktop (Runtime/Packs)

## Overview
Content packs: the only place for code that knows one kind of room. A pack lists its step actions and rules, says
whether it applies to a loaded scene, and prepares the scene in `Build`. Engine-free parts live in `../../Core/Packs`.

## Interface
- `IContentPack` (`IContentPack.cs`): `Id`, `AppliesTo(LoadedScene)`, `Items` (library parts), `Actions`, `Rules` (new instance per get), `Build(SceneContext)`, `DefaultTraining(project)`, `Recognizes(node, out equipmentKind)`.
- `ContentPacks.All` (`ContentPacks.cs`): `NursingPack`, `CockpitPack`; `WalkSpeed(scene)` is the pack's walking speed or null.
- `NursingPack` (`NursingPack.cs`): applies when the scene has a unique `NR_Bed` node; `Items` yields one `"builtin"` `LibraryItem` per `DeviceLibrary.All` entry; `DefaultTraining` is the project's first training with steps; `Build` sets the room light and starts `NursingDaylight` (owned by the session); `IsRoom(root)` is used by `LocalSceneLoader` for `RoomRepairs`; `ConfigureLibrary` points the device library at the shipped nursing room model; `Recognizes` maps `DeviceLibrary.All` source nodes to kinds.
- `CockpitPack` (`CockpitPack.cs`): applies when `CockpitRig.Recognizes(scene)`; `Build` keeps a living `scene.Cockpit` or binds the rig via `CockpitRig.TryCreate`; `DefaultTraining` is `CockpitTraining.Default()`; `Recognizes` accepts a node in or below `CockpitRig.AircraftRoots` (via `GetComponentInParent<CockpitRig>(true)`) as kind `"cockpit"`.

## Invariants
- Only files here (and `../../Core/Packs`) may use the literal `"nursing-skills-room"`; `SceneSessionTests.NoEnvironmentIdCompares` scans `Runtime` and `Core` for it (`DesktopHudTour.cs` is exempt). `DesktopNavigation` also compares one other id (`"charite-operating-room"`) for walking.
- `RoomRepairs` stays in `LocalSceneLoader` (it must run before colliders are added); the pack only decides whether the room is a nursing room.
- `Build` must not throw for a plain model; the session also catches and logs.

## Side Effects
`NursingPack.Build` changes `KeyLight` intensity and `RenderSettings.ambientLight`. `NursingDaylight` also sets the key light's colour, angle and shadows, the ambient colours and the camera background, hides the window pane and adds a bounce light, a courtyard view and a glass pane as children of the room; the session's dispose restores the shadow distance and the camera and destroys the generated meshes and materials. `CockpitPack.Build` adds `CockpitRig` to the parent of the `Airframe` node (the scene root, or the placed device root for a whole-cockpit library device). `ConfigureLibrary` sets the static `LibraryDevices` source path and hash. No file or network access.
