# WorkplaceStudio.Desktop (Runtime/Components)

## Overview
The scene session and the component contract. Every opened scene gets one `SceneSession`; scene-independent
components (runner, Piko, library, picker, editor; added by later tasks) attach to it, and content packs
(`../Packs`) contribute the scene-specific parts.

## Interface
- `ISceneComponent` (`ISceneComponent.cs`): `Attach(SceneContext)`, `Detach()`.
- `SceneContext` (`SceneContext.cs`): `Scene`, `Project`, `Navigation`, `Root`, `KeyLight`, `Catalogue`, `Rules`, `ActivePacks`, event `Changed` (`RaiseChanged()`), `Own(IDisposable)`.
- `SceneSession` (`SceneSession.cs`): `Open(context, components)` fills `Catalogue`, `Rules`, `ActivePacks`, runs `Build` of the applying packs, attaches the components; `Dispose()` detaches them in reverse order and disposes what packs handed to `Own`.

## Invariants
- Catalogue and rules come from all packs; `Build` and `ActivePacks` only from packs whose `AppliesTo(scene)` is true.
- Rules are stateful, so every session builds a fresh `CompositeRules` from new pack rule instances (`IContentPack.Rules` returns a new instance per get).
- A pack whose `Build` throws is logged and skipped; the scene still opens (`SceneSession.cs`).
- `Dispose` is idempotent; each component gets exactly one `Detach`.
- The host opens the session when a scene finishes loading and closes it when the scene unloads, so a scene behind the home screen keeps its session.

## Side Effects
None of its own. Packs' `Build` may change lights and scene objects (see `../Packs/README.md`).
