# Sahne Atölyesi — web studio for photo-to-scene generation

Sahne Atölyesi ("scene atelier") replaces the old Gradio page with a custom web app. The trainer uploads a
photo and writes what they want, in plain Turkish. The server builds the Workplace Studio project. The
browser then shows the scene **forming in seven layers**, the same layers the Blender pipeline works in.

Run it from the `ai-scene-generator` folder with `Baslat_Sahne_Atolyesi.cmd`, or with:

```powershell
.venv\Scripts\python.exe -m web.server   # http://127.0.0.1:7862
```

The server listens on `127.0.0.1` only. The old Gradio UI (`app.py`, port 7861) still works.

> **Moving into Workplace Studio (December 2026).** Photo-to-scene now runs inside the Studio desktop app:
> Dashboard → **Create scene from photo**. Studio starts `python -m web.engine run ...` from this folder as a
> child process (no browser, no port) and reads one JSON event per line: `started`, `phase`, `log`, `progress`,
> `stage_shot`, `analysis`, `voice`, `result`, `error`. Every `*_url` field also comes as a `*_path` file path.
> `python -m web.engine status` reports whether Atelier (Claude Code login) and the AI director are ready.
> `python -m web.engine revise --project <scene folder> [--request-file f.txt] [--photo extra.jpg]` changes a saved
> Atelier scene (a request, up to 3 new photos, or both) and saves the result as a new project; the old one stays.
> Its `result` event adds `job_dir` and `dropped` (titles of points removed with their objects).
> Studio finds this folder next to the app or a parent folder (`ai-scene-generator` or `ai3d`, with `.venv`),
> through `WORKPLACE_SCENE_ENGINE`, or from the folder picked once in the app. The web pages below are no
> longer the main way in; the engine modules (`jobs`, `atelier`, `director`, `keystore`) are shared.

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

`queued`, `phase`, `log {tag, text}`, `progress {value}`, `stage_shot {stage, name, voice, url}` (atelier), `analysis {title_tr, summary_tr, context_en,
focus_objects_en, palette, voices, source}`, `voice {stage, text}`, `result {env_id, model_url,
project_url, depth_url, preview_url, studio_dir}`, `error {message}`. Events are kept per job, so a
reconnecting browser replays from where it stopped.

## Atelier mode: Claude Code + Blender, no API key

The compose screen has two production modes:

| Mode | Who models | Time | Cost |
|---|---|---|---|
| **Hızlı** (fast) | local pipeline: Depth Anything V2 + Qwen2.5-VL + parametric low-poly | about 1 min | free, offline |
| **Atölye** (atelier) | Claude Code writes Blender Python, Blender 5.2 builds a medium-poly scene | about 15-25 min | the user's Claude subscription (no API key) |

How an atelier job runs (`atelier.py`, `atelier_brief.md`, `blender/atelier.py`, `blender/atelier_kit.py`):

1. The server makes a job folder `output/_atelier/<job>/` with `photo.jpg`, `request.txt` and a small
   `atelier.py` launcher.
2. It starts the Claude Code CLI headless in that folder: `claude -p <brief> --output-format stream-json
   --permission-mode dontAsk --setting-sources project --strict-mcp-config`, with an allow-list of tools:
   `Read`, `Glob`, `Grep`, `Edit(./**)`, `Write(./**)` and `Bash(python atelier.py:*)`. Anything else is denied.
   `ANTHROPIC_*` variables are removed from its environment, so Claude Code uses the subscription login and
   never an API key.
3. Claude writes `scene.py` as seven layer functions (`form`, `colour`, `material`, `light`, `detail`,
   `atmosphere`, `camera`) on top of the shared kit (`living_room.py`, `bedroom_detail.py`). After each layer it
   runs `python atelier.py stage <n> --voice "..."`, which builds layers 1..n in headless Blender and renders
   `stages/<n>.jpg` (clay override for layer 1, preview light and camera until the scene has its own). Claude reads
   the render, compares it with the photo and fixes the layer if needed.
4. The server follows `events.jsonl`: each finished layer reaches the browser as a `stage_shot {stage, name,
   voice, url}` event, so the trainer watches the real Blender render of every layer with Claude's line for it.
5. Claude writes `hotspots.json` (title, summary, overview camera, 6-12 hotspots with zone cameras), validated by
   `python atelier.py hotspots`.
6. The server bakes the scene with `blender/bake.py` (Cycles colour, AO, normal -> GLB; a scene-wide texel
   budget keeps big scenes to about 2 min and ~10 MB; fog/dust volumes are left out of the GLB), writes the Studio project
   with `to_studio.from_hotspots_json`, runs `check_project`, copies it to Studio Projects, and the browser replays
   the GLB through the seven stages.

One-time setup: install Claude Code (`npm i -g @anthropic-ai/claude-code`), run `claude` once in a terminal and
log in with `/login` (Claude subscription). `/api/health` reports the atelier state (`ready`, or `off` with
`no-cli`, `no-blender`, `not-logged-in`); the Atölye button is disabled until it is ready. Optional settings:
`SAHNE_BLENDER` (blender.exe path), `SAHNE_ATELIER_MODEL`, `SAHNE_ATELIER_TIMEOUT` (seconds, default 3600).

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
