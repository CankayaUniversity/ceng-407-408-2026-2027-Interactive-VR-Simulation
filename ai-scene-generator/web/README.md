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
> `python -m web.engine model --request f.txt [--photo img.jpg ...] [--voice en|tr]` models one thing in Blender
> and outputs one baked GLB (`model`, `preview`, bilingual `title` and `description`, `mount`, `size`).
> Studio finds this folder next to the app or a parent folder (`ai-scene-generator`, with `.venv`),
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

1. The server makes a job folder `paths.engine_dir("jobs") / <job>` (`<ws>/engine/jobs/<job>/` or `output/_atelier/<job>/`) with `photo.jpg`, `request.txt` and a small
   `atelier.py` launcher.
2. It starts the Claude Code CLI headless in that folder: `claude -p <brief> --output-format stream-json
   --permission-mode dontAsk --setting-sources project --strict-mcp-config`, with an allow-list of tools:
   `Read`, `Glob`, `Grep`, `Edit(./**)`, `Write(./**)`, `Bash(python atelier.py:*)` and `PowerShell(python atelier.py:*)`. Anything else is denied.
   `ANTHROPIC_*` variables are removed from its environment, so Claude Code uses the subscription login and
   never an API key.
3. Claude writes `scene.py` as seven layer functions (`form`, `colour`, `material`, `light`, `detail`,
   `atmosphere`, `camera`) on top of the shared kit (`living_room.py`, `bedroom_detail.py`). After each layer it
   runs `python atelier.py stage <n> --voice "..."`, which builds layers 1..n in headless Blender and renders
   `stages/<n>.jpg` (clay override for layer 1, preview light and camera until the scene has its own). Claude reads
   the render, compares it with the photo and fixes the layer if needed. A build started by Studio (`engine.py`)
   asks for one plain English sentence (`voice="en"`), while the web page keeps Turkish (`voice="tr"`).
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
  * Keys are stored DPAPI-encrypted at `%LOCALAPPDATA%\Cengaverler\Secrets\gemini.key` / `claude.key`
    (shared with Workplace Studio). Only the same Windows account on the same machine can read them.
    `scene-engine-settings.json` under the Studio data folder holds only the provider and model choice.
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

<!-- EGM contract sections below. The text above is human-written; keep it. -->

## Interface
- `server.py`: FastAPI `app` (docs disabled), `python -m web.server` serves on `127.0.0.1:7862` (uvicorn).
  HTTP routes:
  - GET `/` (index.html), static mount `/static`
  - GET `/api/health` (includes `outputDir`), POST `/api/atelier/probe`, GET `/api/atelier/{job_id}/stages/{n}.jpg`
  - GET `/api/settings`, POST `/api/settings/choice`, POST `/api/settings/key`, DELETE `/api/settings/key?provider=`
  - GET `/api/library`, GET `/api/projects/{env_id}/project.json`, GET `/api/projects/{env_id}/model`,
    GET `/api/projects/{env_id}/file/{name}`
  - GET `/api/samples`, GET `/api/samples/{name}`
  - POST `/api/jobs` (multipart: `photo`, `request_text`, `title`, `outdoor`, `max_hotspots`, `walking`, `use_ai`,
    `mode`), GET `/api/jobs/{job_id}/events` (SSE with `id:` = event seq, `Last-Event-ID` resume, `end` event)
- `engine.py`: `python -m web.engine run|revise|model|status` (see the note at the top). `run --mode video --video <path> [--title <t>]` calls `video2scene.pipeline.run`; `status()` includes `videoTools` (`video2scene.tools.find() is not None`). API: `main(argv)`, `send`,
  `with_paths`, `status`, `run`, `revise_scene`, `model_object` (imports `ensure_ollama`, `ollama_up` from `photo2scene.vlm`). Exit 0 = project/model produced, 1 = error, 2 = bad args.
- `jobs.py`: `Job(photo, request_text, options)` with `emit`, `finish`, `stream(start)`; `JobQueue` with `submit`;
  `run_job(job)`, `run_atelier_job(job)`, `run_model_job(job)`; `PROGRESS_MARKS`, `TAGS`.
- `atelier.py`: `BLENDER` (from `SAHNE_BLENDER`, else `%ProgramW6432%`/`%ProgramFiles%` Blender 5.2, else `blender` on PATH), `TIMEOUT`, `VOICE_TR`, `VOICE_EN`, `claude_exe()`, `probe()`, `status()`, `slug`, `palette(photo)`,
  `prepare(job_id, photo, request_text)`, `write_launcher(work)`, `brief(request_text, voice="tr")`, `run(job, log, progress)`,
  `drive_claude(..., required=("scene.blend", "hotspots.json"), max_turns=150)`, `bake_and_export(work, job, log, progress, export=True)`.
- `revise.py`: `MAX_NEW_PHOTOS=3`, `CARRIED`, `to_blender`, `current_points(project)`, `source_photos(project_dir)`,
  `prepare(job_id, project_dir, new_photos, request_text, jobs_root=None)` (`jobs_root` defaults to `paths.engine_dir("jobs")`), `brief(request_text, has_scene, voice="tr")`, `carry_over(previous,
  revised) -> (merged, dropped)`, `run(job, log, progress)`.
- `model_maker.py`: `MAX_PHOTOS=4`, `MAX_GLB_BYTES=30 MiB`, `prepare(job_id, photos, request_text, jobs_root=None)`,
  `brief(request_text, n_photos=0)`, `check_glb(glb, expected_size=None)`, `run(job, log, progress)` (drives Claude
  with `max_turns=60`, bakes with `bake.py --one`, returns `mode="model"` result payload).
- `director.py`: `PROVIDERS`, `GEMINI_MODELS`, `CLAUDE_MODEL`, `choice()`, `check_key(provider, key)`, `probe()`,
  `status()`, `available()`, `analyse(photo_path, request_text)`, `polish_hotspots(...)`, `local_plan(...)`,
  `LOCAL_VOICES`.
- `keystore.py`: `save(provider, key)`, `load(provider)`, `delete(provider)`, `load_prefs()`,
  `save_prefs(**changes)`, `hint(key)` (uses `paths.secrets_dir()` and `paths.studio_data()`).
- `credentials.py`: `load_local_env()` (allow-listed keys from `web/.env.local`, never overrides real env vars).
- `atelier_brief.md`, `atelier_revise_brief.md`, `model_brief.md`: prompt templates read by `atelier.brief` / `revise.brief` / `model_maker.brief`.
- Browser code: [`./static/js/README.md`](./static/js/README.md).

## Invariants
- The server answers only clients `127.0.0.1`/`::1` with a local `Host`; state-changing requests from a foreign
  `Origin` get 403 [`server.py:only_this_computer`].
- `env_id` must match `^[a-z0-9][a-z0-9-]{0,99}$` and the folder must hold `project.json` under `paths.engine_dir("scenes")`; only the files in
  `FILES` (`depth_preview.png`, `hotspots_preview.jpg`, `thumb.jpg`, `stage_1..7.jpg`) are served; the model path
  must stay inside the project folder [`server.py:_project_dir`, `FILES`, `project_model`].
- Uploads: suffix `.jpg/.jpeg/.png/.webp`, at most 30 MB, must pass `PIL.Image.verify` [`server.py:create_job`].
- One job runs at a time (single worker thread) [`jobs.py:JobQueue`]. Event `seq` = index in `job.events`.
- Atelier needs `atelier.status()["state"] == "ready"` (Claude Code logged in, Blender at `BLENDER`)
  [`server.py:create_job`, `engine.py:run`].
- Claude Code runs with `ANTHROPIC_*` and `CLAUDE*` env vars removed, tools limited to `Read`, `Glob`, `Grep`,
  `Edit(./**)`, `Write(./**)`, `Bash(python atelier.py:*)`, `PowerShell(python atelier.py:*)`, `--max-turns 150`, killed after `TIMEOUT`
  [`atelier.py:_clean_env`, `drive_claude`].
- An Atelier job must leave `scene.blend` and `hotspots.json` in its folder; a single-object `model` job must leave
  `model.blend` and `model.json` (`--max-turns 60`) [`atelier.py:drive_claude`, `model_maker.py:run`].
- `model` accepts at most 4 photos (resized to 1600 px JPEG without metadata) and rejects an empty request with no
  photo; the baked GLB must be <= 30 MB, have >= 1 mesh, and match the model bounds within 2 % [`model_maker.py`, `engine.py:model_object`].
- Atelier env id: `ai-<slug(title)>-atolye-<job id[:6]>` [`atelier.py:bake_and_export`].
- Revise never overwrites the old project; it carries `equipment`, `bedTrainings`, `bedExams`, `navigationMode`
  and per-hotspot `targetNode`/`targetPosition` [`revise.py:CARRIED`, `carry_over`].
- Keys: Settings key wins over env vars; keys match `KEY_SHAPE` and pass a token-free `models.list` check before
  saving; keys are never returned to the browser (only `hint`) [`server.py:set_key`, `director.probe`].
- `engine.py` keeps stdout for JSON event lines only (`sys.stdout = sys.stderr`) [`engine.py:40-41`].

## Side Effects
File-system writes (`ROOT` = `ai-scene-generator/`; `<scenes>` = `paths.engine_dir("scenes")`; `<uploads>` = `paths.engine_dir("uploads")`; `<work>` = `paths.engine_dir("jobs") / <job_id>`, `job_id` = 12 hex; `<studio_data>` = `paths.studio_data()`; `<studio_projects>` = `paths.studio_projects()`):
- WRITE: `web/server.py:325` | mkdir | `<uploads>/`
- WRITE: `web/server.py:326` | uploaded photo bytes (never cleaned up) | `<uploads>/<unix_time>_<hash % 1e8><suffix>`
- DELETE: `web/server.py:332` | `unlink` of an upload that is not a valid image | `<uploads>/<file>`
- WRITE: `web/keystore.py:85-91` | mkdir + atomic `.tmp` replace | `%LOCALAPPDATA%/Cengaverler/Secrets/` (fallback `~/.local/share/Cengaverler/Secrets/`)
- WRITE: `web/keystore.py:101,127` | API key, DPAPI-encrypted on Windows (plain + chmod 600 elsewhere; entropy `Cengaverler/<provider>-key/v1`) | `%LOCALAPPDATA%/Cengaverler/Secrets/gemini.key` or `claude.key`
- DELETE: `web/keystore.py:133` | `unlink` of a saved key | `%LOCALAPPDATA%/Cengaverler/Secrets/<provider>.key`
- WRITE: `web/keystore.py:148,166` | provider/model choice JSON (atomic write) | `<studio_data>/scene-engine-settings.json`
- WRITE: `web/jobs.py:112` | `project.json` with polished hotspot texts | `<scenes>/<env_id>/project.json`
- WRITE: `web/jobs.py:189-190` | `project.json` copy after re-validation | `<studio_projects>/<env_id>/project.json`
- WRITE: `web/jobs.py:175` | indirect: `photo2scene.pipeline.run(..., style="lowpoly", export=True)` writes `<scenes>/<env_id>/` and the Studio copy | see `../photo2scene/README.md`
- WRITE: `web/atelier.py:108` | mkdir | `<work>/stages/`
- WRITE: `web/atelier.py:111` | photo resized to 1600 px, JPEG q90 | `<work>/photo.jpg`
- WRITE: `web/atelier.py:112` | request text | `<work>/request.txt`
- WRITE: `web/atelier.py:120` | launcher that runs `blender/atelier.py` | `<work>/atelier.py`
- WRITE: `web/atelier.py:171` (subprocess) | Claude Code writes `scene.py`, `hotspots.json` and any file under `./**`; `python atelier.py stage` writes `events.jsonl`, `stages/<n>.jpg`, `scene.blend` | `<work>/` (see `../blender/README.md`)
- WRITE: `web/atelier.py:251` | mkdir | `<work>/out/`
- WRITE: `web/atelier.py:252` (Blender bake subprocess) | `scene.glb`, `scene_baked.blend`, `textures/<Group>_color.jpg`, `textures/<Group>_normal.jpg` | `<work>/out/`
- WRITE: `web/atelier.py:266` | `hotspots.json` rewritten with the final title | `<work>/hotspots.json`
- WRITE: `web/atelier.py:268` | indirect: `to_studio.from_hotspots_json` rmtree + rebuild of `<scenes>/<env_id>/` (GLB, `project.json`) and the Studio copy when `export` | `<scenes>/ai-<slug>-atolye-<6hex>/`, `<studio_projects>/<env_id>/`
- WRITE: `web/atelier.py:273` | stage shots copy | `<scenes>/<env_id>/stage_<n>.jpg`
- WRITE: `web/atelier.py:275` | thumbnail (stage 7) | `<scenes>/<env_id>/thumb.jpg`
- WRITE: `web/revise.py:91` | mkdir | `<work>/stages/`
- WRITE: `web/revise.py:79` (called at 93) | scene photos + new photos, 1600 px JPEG q90 | `<work>/photo.jpg`, `<work>/photo-<n>.jpg`
- WRITE: `web/revise.py:95` | copy of the scene script | `<work>/scene.py` (from `<project>/source/scene.py`)
- WRITE: `web/revise.py:96` | request text | `<work>/request.txt`
- WRITE: `web/revise.py:97` | current points in Blender coordinates | `<work>/current_points.json`
- WRITE: `web/revise.py:99` | source project path and title | `<work>/revise.json`
- WRITE: `web/revise.py:101` | launcher | `<work>/atelier.py`
- WRITE: `web/revise.py:140` | indirect: `atelier.bake_and_export(export=False)` | `<work>/out/`, `<scenes>/<new env_id>/`
- WRITE: `web/revise.py:143` | merged `project.json` | `<scenes>/<new env_id>/project.json`
- WRITE: `web/revise.py:146` | Studio copy via `pipeline._check_and_export` | `<studio_projects>/<new env_id>/`
- WRITE: `web/model_maker.py:42-51` | up to 4 metadata-free 1600 px JPEGs, `request.txt`, launcher `atelier.py` | `<work>/photo_1..4.jpg`, `<work>/request.txt`, `<work>/atelier.py`, `<work>/stages/`
- WRITE: `web/model_maker.py:182` (Blender bake `--one` subprocess) | `model.glb`, `model_baked.blend`, `textures/Model_*.jpg` | `<work>/out/`
- Job folders `<work>` and uploads `<uploads>/` are never deleted by code.
- Reads: `credentials.py:22` reads `web/.env.local`; `server.py` lists `<scenes>` and `samples/`; `revise.py` reads `<project>/source/photo*.{jpg,jpeg,png,webp}`.

Subprocesses and processes:
- `atelier.py:73` runs `<claude> auth status` (timeout 30 s) on probe.
- `atelier.py:171` runs `<claude> -p <brief> --output-format stream-json --verbose --setting-sources project --strict-mcp-config --permission-mode dontAsk --allowedTools ... --max-turns 150 [--model $SAHNE_ATELIER_MODEL]`, cwd `<work>`, killed after `SAHNE_ATELIER_TIMEOUT` (default 3600 s). `claude` = `SAHNE_CLAUDE_EXE`, else the native `claude.exe` next to `claude.cmd` on PATH.
- `atelier.py:252` runs `BLENDER -b <work>/scene.blend --python-exit-code 1 --python blender/bake.py -- <work>/out/scene.glb`, timeout 45 min.
- `engine.py:124` and `server.py:373` call `photo2scene.vlm.ensure_ollama()`, which starts `ROOT/ollama/ollama.exe serve` detached when Ollama is down; it inherits `OLLAMA_MODELS=paths.models_dir() / "ollama"`.

Network:
- `director.py`: Google Gemini (`google-genai`: `models.get`, `models.list`, `generate_content`, timeout 180 s, 3 attempts) or Anthropic (`models.list`, `messages.create`, timeout 120 s, 2 retries). Only for analysis, hotspot polish and key checks.
- `engine.py:83` (`status`) and `server.py:87` call `photo2scene.vlm.ollama_up()` / `available()` (`http://127.0.0.1:11434/api/tags`).
- Claude Code subprocess uses the user's Claude subscription login.

Threads: `server.py:40-41` daemon threads for `director.probe` and `atelier.probe` at import; `jobs.py:73` daemon `pipeline-worker`; `atelier.py:205` daemon `follow_events` (polls `<work>/events.jsonl` every 0.5 s); `atelier.py:207` `threading.Timer` watchdog.

Env vars: `engine.py:36-40` setdefault `HF_HOME=<models_dir>/hf`, `HF_HUB_DISABLE_TELEMETRY=1`, `OLLAMA_MODELS=<models_dir>/ollama`, `OLLAMA_HOST=127.0.0.1:11434`. Read: `BITIRME_WORKSPACE`, `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` (via `paths.py`), `SAHNE_BLENDER`, `SAHNE_ATELIER_TIMEOUT`, `SAHNE_ATELIER_MODEL`, `SAHNE_CLAUDE_EXE`, `SAHNE_CLAUDE_MODEL`, `SAHNE_CLAUDE_EFFORT`, `SAHNE_PROVIDER`, `SAHNE_GEMINI_MODEL`, `GEMINI_API_KEY`, `GOOGLE_API_KEY`, `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN`, `LOCALAPPDATA`, `ProgramW6432`, `ProgramFiles`. `credentials.py:28` copies allow-listed keys from `web/.env.local` into `os.environ`.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise tests.test_model_maker tests.test_keystore tests.test_paths`
