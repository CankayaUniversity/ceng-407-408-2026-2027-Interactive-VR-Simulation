# Sahne Atölyesi — web studio for photo-to-scene generation

Sahne Atölyesi ("scene atelier") replaces the old Gradio page with a custom web app. The trainer uploads a
photo and writes what they want, in plain Turkish. The server builds the Workplace Studio project. The
browser then shows the scene **forming in seven layers**, the same layers the Blender pipeline works in.

Run it from the `ai-scene-generator` folder with `Baslat_Sahne_Atolyesi.cmd`, or with:

```powershell
.venv\Scripts\python.exe -m web.server   # http://127.0.0.1:7862
```

The server listens on `127.0.0.1` only. The old Gradio UI (`app.py`, port 7861) still works.

## Architecture

```
browser (static HTML/CSS/JS, three.js)                 server (FastAPI, 127.0.0.1:7862)
───────────────────────────────────────                 ─────────────────────────────────────────────
compose screen ── POST /api/jobs (photo + request) ──▶ JobQueue (one GPU worker thread)
                                                         │ 1. director.analyse()  ── Gemini or Claude (server-side)
forge screen  ◀── GET /api/jobs/{id}/events (SSE) ──────┤ 2. photo2scene.pipeline.run()  (local GPU:
  perception: live log, progress, found objects          │    Depth Anything V2 → Qwen2.5-VL → low-poly)
  7-stage reveal of the finished GLB                     │ 3. director.polish_hotspots() ── Gemini or Claude
  hotspot pins, zone flights, dossier                    │ 4. check_project + copy to Studio Projects
              ◀── /api/projects/{id}/model | project.json┘
archive cards ◀── GET /api/library  (earlier scenes, replayed through the same seven stages)
```

| File | Role |
|---|---|
| `server.py` | FastAPI app, static files, project/sample/library endpoints, SSE stream with `Last-Event-ID` resume |
| `jobs.py` | Single-worker queue (the GPU runs one pipeline at a time), event log per job, progress mapping, hotspot rewrite + re-validation |
| `director.py` | The only place that talks to an AI provider (Gemini or Claude): photo analysis and hotspot notes, with structured JSON output. Local fallback text when no credential is set |
| `keystore.py` | Stores the keys entered in **Ayarlar** (Settings), one per provider, DPAPI-encrypted for the Windows user, outside the project folder; plus the non-secret provider/model choice |
| `credentials.py` | Loads `web/.env.local` (git-ignored) into the process environment. Never logs or returns the key |
| `static/js/forge.js` | three.js scene, shader patches for the 7 stages, camera path, pins, zone flights |
| `static/js/paint.js` | Post-process "oil sketch": 4-sector Kuwahara filter, Sobel ink contours, split-tone grade, canvas weave |
| `static/js/audio.js` | All sounds synthesised with Web Audio: typewriter keys, brush sweep, stage chords, detail plucks, drone |
| `static/js/backdrop.js` | Flow-field brush-stroke background, re-tinted with the photo palette the director returns |
| `static/js/app.js` | Screens, form, SSE handling, narration typewriter, dossier |

### SSE events

`queued`, `phase`, `log {tag, text}`, `progress {value}`, `analysis {title_tr, summary_tr, context_en,
focus_objects_en, palette, voices, source}`, `voice {stage, text}`, `result {env_id, model_url,
project_url, depth_url, preview_url, studio_dir}`, `error {message}`. Events are kept per job, so a
reconnecting browser replays from where it stopped.

## The seven stages in the browser

Every effect is a patch on the scene's own glTF materials (`onBeforeCompile`), so any Studio GLB can be
replayed: low-poly pipeline output, the medium-poly Blender rooms and future scenes.

| # | Stage | What the viewer sees |
|---|---|---|
| 0 | GÖZ (perception) | The photo under a scanning light while the server works; live log, progress and detected objects |
| I | BİÇİM (form) | Clay-coloured geometry rises from the floor behind a glowing cut line (world-space noise edge) |
| II | RENK (colour) | Each object fades from clay to its flat base colour (texture average or factor colour) |
| III | MALZEME (material) | Real textures dissolve in through a noise threshold with a burning edge |
| IV | IŞIK (light) | Key light sweeps up and casts shadows, fill and image-based light come in, hemisphere light drops |
| V | AYRINTI (detail) | Small objects appear one by one, bottom to top, each with a plucked note |
| VI | ATMOSFER (atmosphere) | Painted sky dome, light fog, emissive screens and lamps, floating dust |
| VII | KAMERA (camera) | The camera flies to the project's overview pose; hotspot pins drop in |

Structure, large objects and details are classified from node names and bounding boxes. The camera stays
inside the room shell during the reveal. After stage VII the scene is interactive: orbit controls, pins
with occlusion dimming, and a click on a pin or list item flies to that hotspot's zone camera.

## The AI director and the API keys

* The director runs **only on the server** (`director.py`). Two providers can be chosen in Settings:

  | Provider | SDK | Models | Notes |
  |---|---|---|---|
  | Google Gemini (default) | `google-genai` | `gemini-4-carbon` (default, strongest), `gemini-3.8-flash` | JSON schema output, thinking level `medium` for analysis and `low` for hotspot notes. Carbon has no free tier; if it answers 429 (quota), that call is retried on Flash, which has one |
  | Anthropic Claude | `anthropic` | `claude-opus-5-5` | Structured outputs, effort `medium` / `low` |

  Both receive the same system prompts and JSON schemas, so the rest of the pipeline does not care which
  one answered. The browser never sees a key; `/api/health` reports only the status, provider and model.
* **Ayarlar (Settings) panel:** the gear icon, or a click on the YÖNETMEN chip, opens it. Pick the provider
  (and the Gemini model), then paste your own key.
  * The server first tries the key with a request that costs no tokens (Gemini: `models.list`; Claude:
    `models.list`), and saves it only if it works. A newly saved key makes its provider the active one.
  * Keys are stored DPAPI-encrypted at `%LOCALAPPDATA%\SahneAtolyesi\gemini_key.bin` / `claude_key.bin`.
    Only the same Windows account on the same machine can read them. `settings.json` next to them holds
    only the provider and model choice.
  * The panel shows only a hint (`AIzaSy…abcd`), and each key can be deleted from there.
* Credentials, in order:
  1. the key saved in Settings
  2. the `GEMINI_API_KEY` / `GOOGLE_API_KEY` or `ANTHROPIC_API_KEY` environment variable (Claude also
     accepts an `ant auth login` profile)
  3. a git-ignored `web/.env.local` (copy `web/.env.example`)

  Nothing is hard-coded.
* **Only this computer.** The server listens on `127.0.0.1` and refuses requests:
  * from any other client address
  * with a `Host` header that is not local (stops DNS rebinding)
  * that change state from a foreign `Origin` (stops other websites open in the same browser)
* With no credential the site still works end to end: the local pipeline builds the scene and the
  narration uses built-in Turkish text.
* The director's analysis feeds the local pipeline. The scene title and an English context line go to the
  hotspot detector, and the objects the trainer asked for are added to that context. The director then
  rewrites the detected hotspot texts as short Turkish training notes, and `check_project` validates the
  project again before it is copied to Studio.

## Visual style

The look borrows from post-impressionism and expressionism: swirling stroke fields, thick contours, a
teal / rust / ochre / violet palette, condensed display type and an "inner voice" narration log. Every asset
is original: no images, fonts, names, music or UI elements were taken from existing games or artworks.
Fonts are Oswald, Spectral and IBM Plex Mono (Google Fonts, OFL). three.js r187 is vendored under
`static/vendor/three` (MIT licence included).
