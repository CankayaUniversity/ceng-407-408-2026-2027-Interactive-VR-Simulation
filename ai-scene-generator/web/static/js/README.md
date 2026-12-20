# web/static/js

## Overview
Browser side of Sahne Atölyesi, loaded by `../index.html` as one ES module (`app.js`) with an import map that
points `three` at the vendored copy in `../vendor/three` (no CDN). `app.js` drives the screens and talks to
`web/server.py`; `forge.js` replays a GLB through the seven stages; `paint.js` is the oil-paint post-process;
`backdrop.js` paints the brush-stroke background; `audio.js` synthesises every sound with Web Audio.

## Interface
- `app.js`: entry module, no exports. Owns `state`; compose screen, archive cards, forge screen (tracker, voice
  log, dossier, hotspot card, tools) and the Settings drawer. Sets `window.__forge` for console inspection.
  Requires the DOM ids in `../index.html` (`#gl`, `#pins`, `#tracker`, `#voice-log`, `#settings`, `#key-input`, ...).
- `forge.js`: `export const STAGES` (7 entries `form..camera`, `num`, `name`, `dur`), `export class Forge(canvas,
  pinsEl, hooks)` with `load(modelUrl, project, onProgress)`, `play`, `next`, `skip`, `finish`, `applyStage`,
  `flyTo`, `flyToZone`, `flyHome`, `setPalette`, `clear`; `export function escapeHtml(s)`.
- `paint.js`: `export class PaintPass(renderer)` with `setSize`, `render(scene, camera, time)`, `strength`.
- `backdrop.js`: `export class Backdrop(canvas)` with `setPalette(hexes)`, `paint(animated)`.
- `audio.js`: `export const sound` (singleton `Sound`): `ensure`, `setEnabled`, `hover`, `key`, `click`,
  `toggle`, `brush`, `carriage`, `stage(i)`, `pluck(i)`, `pin(i)`, `success`, `error`, `startDrone`, `stopDrone`.

## Invariants
- SSE `/api/jobs/{id}/events` messages carry JSON with `type` in `queued, log, phase, stage_shot, progress,
  analysis, voice, result, error`; a named `end` event closes the stream [`app.js:handle`, `app.js:follow`].
- `stage_shot.stage` must be 1..7 (`STAGES[stage-1]` is not guarded) [`app.js:handle`].
- Palette colours must be `#rrggbb`; at least 3 are needed for the backdrop [`backdrop.js:setPalette`].
- Archive and replay URLs are fixed: `/api/projects/{id}/model`, `/api/projects/{id}/project.json`
  [`app.js:openArchived`].
- The settings UI knows only providers `gemini` and `claude` [`app.js:KEY_UI`].
- Forge treats a GLB child as structure when its name matches `room|floor|wall|ceil|zemin|duvar|tavan|...` or it
  is larger than 0.62 × the scene diagonal [`forge.js:STRUCTURE`].
- Stage shader patches depend on three.js chunk names (`#include <common>`, `<color_fragment>`, ...); a vendored
  three.js upgrade that renames them breaks the effects silently [`forge.js:patchMaterial`, `paint.js:FRAG`].

## Side Effects
Browser storage and downloads (nothing is written to the server's disk from here, except the uploaded photo
that `server.py` saves):
- WRITE: `web/static/js/audio.js:58` | sound on/off (`'on'`/`'off'`) | browser `localStorage` key `atolye.sound` (read at `audio.js:11`)
- WRITE: `web/static/js/app.js:593` | GLB download link `<a href="/api/projects/{id}/model" download>` | user's Downloads folder, file name `<env_id>.glb` from the server
- WRITE: `web/static/js/app.js:602` | Studio project path (`studio_dir`, else `<outputDir>/{id}` from `/api/health`, or `{id}`) | system clipboard (`navigator.clipboard.writeText`)

HTTP calls to `web/server.py` (all same origin, `127.0.0.1:7862`):
- GET `/api/health` `app.js:108` (re-polled every 2.5 s while `checking`, 4 s after an error)
- GET `/api/samples` `app.js:174`, then each sample `url` as a blob `app.js:187`
- GET `/api/library` `app.js:224`
- POST `/api/jobs` multipart (`photo`, `request_text`, `title`, `outdoor`, `max_hotspots`, `walking`, `use_ai`, `mode`) `app.js:380-392`
- EventSource GET `/api/jobs/{jobId}/events` `app.js:425-429`
- GET `project_url` / `/api/projects/{id}/project.json` `app.js:520`
- GET `/api/projects/{id}/model` through three `GLTFLoader` `forge.js:197`
- GET `/api/settings` `app.js:749`; POST `/api/settings/choice` `app.js:773`; POST `/api/settings/key` (the raw key goes to the local server only) `app.js:836`; DELETE `/api/settings/key?provider=` `app.js:854-857`
- Image GETs: sample urls, library `thumb`, `stage_shot.url` (`/api/atelier/{job}/stages/{n}.jpg`), `depth_url`, `preview_url`
- External: Google Fonts CSS and font files from `fonts.googleapis.com` / `fonts.gstatic.com` (`../index.html:7-9`)

Runtime resources:
- WebGL renderer on `#gl` with `setAnimationLoop` running from construction and never stopped (`forge.js:118,159`); 2048² shadow map; HalfFloat MSAA target (`paint.js:94`).
- One lazily created `AudioContext`; the drone runs from `startDrone` to `stopDrone` (`audio.js:22,167-208`).
- `URL.createObjectURL` for the chosen photo is never revoked (`app.js:152`).
- Timers and `requestAnimationFrame` loops in `app.js` and `backdrop.js`; global `resize`, `pointermove`, `keydown` listeners.

## Verification
- No automated JS tests. Manual: run `Baslat_Sahne_Atolyesi.cmd` and open `http://127.0.0.1:7862`.
