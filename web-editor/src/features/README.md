# features

## Overview
Feature modules of the Workplace Studio web editor. Each folder owns its
components, hooks and persistence; `../app/App.tsx` composes them.

## Subdirectories & Boundaries
- environments: [./environments/README.md](./environments/README.md) - Babylon.js GLB viewer and training editor (hotspots, hierarchical zones, camera navigation); stores `SerializedEditorV1` in localStorage `workplace-studio.environment-editor.v1.<id>`.
- mascot: [./mascot/README.md](./mascot/README.md) - Piko corner mascot; loads `/guides/piko/piko.glb` and plays Idle/Wave. No persistence.
- projects: [./projects/README.md](./projects/README.md) - Dashboard, environment gallery and project-record CRUD; stores records in localStorage `workplace-studio.projects.v1`.
