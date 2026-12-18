# app

## Overview
Top-level React shell. `App` switches between four views: the Dashboard, a placeholder
project workspace, a 10-second breathing preparation screen, and the lazy-loaded
environment workspace inside an error boundary. Piko is shown except during preparation.

## Interface
- `App` (default export, `App.tsx:15`): uses `useProjects`, `environments`, `Dashboard`, `ProjectDialog`; lazy-imports `EnvironmentWorkspace` and `PikoMascot` (`App.tsx:10-11`).
- `EnvironmentBoundary` (`EnvironmentBoundary.tsx:3`): class error boundary; props `children, onBack`.
- `SimulationPreparation` (`SimulationPreparation.tsx:6`): props `definition: SceneDefinition, onComplete, onCancel`.

## Invariants
- Project mutations build the full next array and call `save(next)`. The UI notice changes only if the save succeeds (`App.tsx:48-62`).
- New project ids use `crypto.randomUUID()`; timestamps are `new Date().toISOString()` (`App.tsx:50-53`).
- Preparation: "Breathe in" for 4 s, then "Slowly exhale"; `onComplete` fires at 10 s; Escape calls `onCancel` (`SimulationPreparation.tsx:15-28`). Reduced motion disables the pointer parallax (`:33`, `:46-47`).

## Side Effects
- Persistence goes through `useProjects().save` (see [../features/projects/README.md](../features/projects/README.md)); no direct storage calls here.
- `SimulationPreparation` loads the background image `/previews/environments/<id>.jpg` (`SimulationPreparation.tsx:61`) and adds `keydown`, `pointermove` and `pointerleave` listeners plus an animation-frame loop, all removed on unmount (`:22-26`, `:50-57`).
- `EnvironmentBoundary` can call `window.location.reload()` (`EnvironmentBoundary.tsx:13`).

## Verification
- Run (from `web-editor/`): `npm run build` and `npm run lint`.
