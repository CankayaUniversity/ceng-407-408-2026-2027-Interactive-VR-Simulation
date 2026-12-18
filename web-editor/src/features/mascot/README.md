# mascot

## Overview
Piko, the corner mascot. A small transparent Babylon.js canvas plays the `Idle`
animation of `piko.glb`; a click (or Enter/Space on the button) plays `Wave` once
and returns to Idle. The panel can be minimized. Piko has no speech or guidance here.

## Interface
- `PikoMascot` (default export, `PikoMascot.tsx:168`): `<aside>` with minimize/show buttons; lazy-loaded by `../../app/App.tsx` and hidden during the preparation screen.
- `PikoPortrait` (internal, `PikoMascot.tsx:13`): the canvas button that triggers the wave.

## Invariants
- The GLB must contain animation groups named `Idle` and `Wave`, or the portrait goes to the `error` state (`PikoMascot.tsx:56-58`).
- Engine creation is deferred one microtask so React StrictMode's first cleanup does not create a second engine (`PikoMascot.tsx:27-29`).
- The camera is fitted once to the union of the Idle bounds and 11 sampled Wave poses, so the raised hand stays in frame (`PikoMascot.tsx:65-81`).
- With `prefers-reduced-motion`, Idle is frozen on its first frame; Wave still plays on request (`PikoMascot.tsx:103-109`). Rendering stops while `document.hidden` (`:102`).
- Render loop is capped at 30 FPS (`PikoMascot.tsx:35`).

## Side Effects
- Network GET `/guides/piko/piko.glb` from the same origin, served from `web-editor/public/guides/piko/` (`PikoMascot.tsx:49`).
- Creates a WebGL Engine (`alpha`, `preserveDrawingBuffer`, `powerPreference: 'low-power'`) (`PikoMascot.tsx:31-34`).
- Adds `visibilitychange` and reduced-motion `change` listeners and a `ResizeObserver`; all are removed on unmount (`PikoMascot.tsx:128-135`, `:151-158`).
- DEV-only `console.warn` on load failure (`PikoMascot.tsx:147`).
- No file, localStorage or IndexedDB writes.

## Verification
- Run (from `web-editor/`): `npm run build` and `npm run lint`. No unit test covers this component.
