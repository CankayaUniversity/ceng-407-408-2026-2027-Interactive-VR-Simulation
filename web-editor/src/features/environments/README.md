# environments

## Overview
The Babylon.js environment viewer and training-content editor. It loads one GLB
environment from `registry.ts`, drives the camera (orientation, zoom, transitions,
Spectator free-fly, flat-floor Walking), and lets an author place hotspots and save
hierarchical inspection zones ("areas"). Training content is kept in browser
`localStorage` as `SerializedEditorV1` JSON.

## Interface
- `EnvironmentWorkspace` (default export, `EnvironmentWorkspace.tsx:12`): lazy-loaded entry used by `../../app/App.tsx`; renders `BabylonViewport`.
- `BabylonViewport` (`BabylonViewport.tsx:31`): creates Engine/Scene/FreeCamera, loads `definition.modelUrl`, wires panels.
- `environments`, `EnvironmentKey` (`registry.ts:4`, `registry.ts:49`): `cockpit` (`id: 'b737-cockpit'`, seated) and `hospital` (`id: 'charite-operating-room'`, walking, with `hospitalStarterContent`).
- Types (`types.ts`): `SceneDefinition`, `CameraConfiguration`, `CameraPose`, `InteractionConfiguration`, `InspectorConfiguration`, `InspectionZone`, `Hotspot`, `SerializedEditorV1` (stored), `SerializedSceneV1` (declared only, not stored).
- Storage (`editorStorage.ts`): `editorKey`, `isCameraPose`, `emptyEditor`, `addStarterContent`, `parseEditor`, `loadEditor`, `saveEditor`.
- Editor state hook: `useEnvironmentEditor(definition, viewer)` and `EnvironmentEditorState` (`useEnvironmentEditor.ts:8`, `:208`).
- Viewer: `createViewerInteraction`, `ViewerInteraction`, `CameraMoveResult` (`'completed' | 'cancelled' | 'blocked'`), `MarkerProjection`, `defaultInteraction` (`viewerInteraction.ts`).
- Camera helpers: `pitchLimit`, `poseOrientation`, `setOrientation`, `stabilizeOrientation`, `shortestYawDelta` (`cameraOrientation.ts`); `isCameraPathClear` (`cameraPath.ts:7`); `transitionDuration` (`transitionTiming.ts:2`); `createInspectorNavigation`, `defaultInspector` (`inspectorNavigation.ts`).
- Hierarchy: `zonePath`, `childrenOf`, `validateHierarchy`, `canParent`, `moveArea`, `reorderArea`, `removeArea`, `searchAreaIds` (`zoneHierarchy.ts`).
- Navigation: `navigateAndOpenHotspot` (`hotspotNavigation.ts:5`).
- Starter data: `hospitalStarterContent` (`hospitalAnnotations.ts:217`), 10 Sketchfab annotations converted Z-up to Y-up by `toYUp`.
- UI components: `HotspotPanel`, `ZoneCalibration` (`EnvironmentEditorPanels.tsx`); `HotspotInfoCard`; `TrainingNavigation`; `TrainingTree`; `AuthoringHelp`, `SceneExplorer`, `ZoneInspector`, `EnvironmentInfo` (`WorkspacePanels.tsx`); `WorkspaceIcon`.

## Invariants
- `parseEditor` (`editorStorage.ts:32-43`) rejects data unless `schemaVersion === 1`, `environmentId` and `modelUrl` match the definition, `modelTransform` matches exactly, zones <= 32, hotspots <= 100, ids are unique, and `hierarchyVersion` is absent or `1`. `validateHierarchy` rejects missing parents, cycles and negative or non-integer `order`.
- Text limits: id/title <= 100 chars, description <= 2000, `targetNode` <= 500; vector components finite with `|n| <= 100000`; camera FOV 10-120 and position different from target (`editorStorage.ts:7-15`).
- Unreadable stored data is never overwritten: `loadEditor` returns `writable: false`, and every commit is refused (`editorStorage.ts:51-53`, `useEnvironmentEditor.ts:46`).
- Nothing is written on load or mount. Writes happen only from explicit editor actions through `commit` (`useEnvironmentEditor.ts:45-54`), which always sets `hierarchyVersion: 1`.
- `addStarterContent` only adds starter zone and hotspot ids that are missing; existing user edits and their order are kept (`editorStorage.ts:21-30`).
- `removeArea` moves direct children and hotspots of the removed zone up one level; it deletes no hotspot (`zoneHierarchy.ts:53-63`).
- Hotspot `position` is GLB-root-local; zone camera poses are absolute scene coordinates (`types.ts:59`, `:73`). The scene is right-handed (`BabylonViewport.tsx:98`).
- Pitch is clamped to 1-89 degrees (default 85) (`cameraOrientation.ts:7-9`). `setTarget` must not be used for orientation (`cameraOrientation.ts:25`).
- A camera transition is refused (`'blocked'`) when a 5-ray path check hits model geometry; no automatic detour (`viewerInteraction.ts:92-95`, `cameraPath.ts:7-15`).
- Walking requires `interaction.walking` config, or loading fails (`BabylonViewport.tsx:95`). Walking clamps Y to `groundHeight + eyeHeight` and ignores Q/E (`inspectorNavigation.ts:28`, `:73`).
- Camera history keeps at most 16 entries (`useEnvironmentEditor.ts:115`).

## Side Effects
- WRITE: web-editor/src/features/environments/editorStorage.ts:70 | serialized `SerializedEditorV1` JSON (via `saveEditor`, called from `useEnvironmentEditor.ts:48`) | browser localStorage key `workplace-studio.environment-editor.v1.<encodeURIComponent(environmentId)>`, concretely `workplace-studio.environment-editor.v1.b737-cockpit` and `workplace-studio.environment-editor.v1.charite-operating-room`
- WRITE: web-editor/src/features/environments/editorStorage.ts:67 | one-time raw copy of the previous non-hierarchy record, written only if that backup key is absent | browser localStorage key `workplace-studio.environment-editor.v1.<id>.before-hierarchy.v1`
- Reads localStorage on mount (`useEnvironmentEditor.ts:10`, `editorStorage.ts:47`).
- Network GET of the GLB model through Babylon `LoadAssetContainerAsync` (`BabylonViewport.tsx:125`) from the same origin: `/environments/cockpit/boeing_737-800_cockpit.glb` (`registry.ts:8`) or `/environments/charite_university_hospital_-_operating_room.glb` (`registry.ts:27`), served from `web-editor/public/`. `Scene.dispose` aborts in-flight loads (`BabylonViewport.tsx:185-186`).
- Creates a WebGL Engine on the canvas and runs a render loop (`BabylonViewport.tsx:96`, `:156`). Requests pointer lock (`:205`) and fullscreen (`:256`).
- Registers document/window listeners (keydown, keyup, focusin, visibilitychange, pointerlockchange, blur, fullscreenchange) and canvas listeners (wheel non-passive, pointerdown/up/cancel). All are removed on dispose (`BabylonViewport.tsx:85-87`, `:173-189`; `inspectorNavigation.ts:42-47`, `:76-85`; `viewerInteraction.ts:132-135`, `:177-190`).
- Mutates hotspot marker DOM styles every frame (`viewerInteraction.ts:166-167`).
- DEV-only `console.info` logs (`BabylonViewport.tsx:158`, `:188`).
- Opens external links (Sketchfab source, CC license) in new tabs (`WorkspacePanels.tsx:30-31`, `:88-89`).

## Verification
- Run (from `web-editor/`): `node --experimental-strip-types --test tests/*.test.ts` (covers cameraOrientation, cameraPath, editorStorage, hotspotNavigation, inspectorNavigation, starterContent, viewerTransition, zoneHierarchy).
- Run: `npm run build` and `npm run lint`.
