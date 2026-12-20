# ai-scene-generator

## Overview
Local AI module that turns a trainer's photo, 360° panorama or short text into a Workplace Studio training project
(`project.json` + `assets/<sha256>.glb`) and copies it to the Studio projects folder. Turkish user guide:
[`README_TR.md`](./README_TR.md). Entry points:
- `app.py`: old Gradio UI on `127.0.0.1:7861` (`Baslat_Fotograftan_3D.cmd`).
- `cli.py`: command line for photo or text scenes.
- `web/server.py`: Sahne Atölyesi web studio on `127.0.0.1:7862` (`Baslat_Sahne_Atolyesi.cmd`).
- `web/engine.py`: headless engine that Workplace Studio starts as a child process (`python -m web.engine ...`).

Folders created at run time and kept out of git: `.venv/`, `ollama/`, and (when no workspace is active)
`models/` (`hf/`, `ollama/`), `output/`, `blender/out/`. With a `BITIRME_WORKSPACE` env var or `.bitirme-workspace`
marker, generated scenes/jobs/uploads/photos/blender outputs and `models/` move under `<workspace>/engine/` and
`<workspace>/models/`.

## Interface
- `paths.py`: workspace and folder lookup (`workspace()`, `rule()`, `describe()`, `studio_data()`,
  `studio_projects()`, `engine_dir(kind)`, `models_dir()`, `secrets_dir()`, `tools_dir()`). Env vars are read at call time.
- `app.py`: `generate(...)`, `generate_text(...)`, `make_photo(preset, prompt, seed)` Gradio callbacks; `demo`
  (`gr.Blocks`); `PRESETS`, `SAMPLE_DIR = ai-scene-generator/samples`; logs `paths.describe()`, calls
  `vlm.ensure_ollama()`, and launches with `server_name="127.0.0.1"`, `server_port=7861`, `inbrowser=True`,
  `share=False`.
- `cli.py`: `python cli.py [photo] [--text T] [--title T] [--outdoor] [--no-hotspots] [--max-hotspots 6]
  [--fov F] [--walking] [--no-export] [--context C] [--lowpoly]`; prints the project.json path.
- `web/engine.py`: `python -m web.engine run --mode video --video walk.mp4 [--title ...]` (and `--photo` modes,
  `revise`, `status`; see `./web/README.md`).
- Child contracts:
  - [`./photo2scene/README.md`](./photo2scene/README.md): depth, VLM, low-poly and GLB pipeline (`run`, `run_text`).
  - [`./video2scene/README.md`](./video2scene/README.md): phone video to Gaussian-splat room (`pipeline.run`, COLMAP + Brush).
  - [`./blender/README.md`](./blender/README.md): Blender kit, Atelier stages, bake, `to_studio`.
  - [`./web/README.md`](./web/README.md): FastAPI studio, job queue, Atelier, AI director, key store, engine CLI;
    browser code in [`./web/static/js/README.md`](./web/static/js/README.md).
  - [`./tools/README.md`](./tools/README.md): `check_project.py` (Studio rules), `draw_pins.py`.

## Invariants
- `photo2scene` must be imported before transformers/gradio so `HF_HOME` points at `paths.models_dir() / "hf"`
  [`app.py:2`, `photo2scene/__init__.py:14`].
- Every exported project passes `tools/check_project.check` first [`photo2scene/pipeline.py:_check_and_export`].
- `app.py` always exports to Studio (`export_to_studio=True`); `cli.py` exports unless `--no-export`
  [`app.py:generate`, `cli.py:16,22,25`].
- `cli.py --text` asks for at least 12 objects (`max(max_hotspots, 12)`) [`cli.py:22`].
- Servers bind to `127.0.0.1` only [`app.py:127`, `web/server.py:354`].

## Side Effects
Direct writes of the files in this folder:
- WRITE: `app.py:73-76` | SDXL-Turbo photo, JPEG q92 (creates folder if missing) | `paths.engine_dir("generated") / "uretilen_<unix_time>.jpg"` (`<ws>/engine/generated/` or `ai-scene-generator/samples/`; hidden from the web sample list by `web/server.py:294`)
- WRITE: `app.py:23`, `app.py:47`, `cli.py:22`, `cli.py:25` | indirect via `pipeline.run` / `run_text` | `paths.engine_dir("scenes")/<env_id>/` and `paths.studio_projects()/<env_id>/` (see `photo2scene/README.md`)

Summary of every read/write location in this subtree (details and line numbers in the child contracts):

| Location | Written by | What |
|---|---|---|
| `<ws>/engine/scenes/<env_id>/` (else `output/<env_id>/`) | `photo2scene/pipeline.py`, `blender/to_studio.py` (rmtree + rebuild), `web/jobs.py`, `web/atelier.py`, `web/revise.py` | `project.json`, `assets/<sha256>.glb`, `assets/scene.tmp.glb` (renamed), `ai_report.json`, `hotspots_preview.jpg`, `depth_preview.png`, `stage_<n>.jpg`, `thumb.jpg` |
| `<ws>/engine/uploads/` (else `output/_uploads/`) | `web/server.py:324-332` | uploaded photos (never cleaned) |
| `<ws>/engine/jobs/<job_id>/` (else `output/_atelier/<job_id>/`) | `web/atelier.py`, `web/revise.py`, Claude Code subprocess, `blender/atelier.py`, `blender/atelier_kit.py`, `blender/bake.py` | `photo*.jpg`, `request.txt`, `atelier.py`, `scene.py`, `hotspots.json`, `current_points.json`, `revise.json`, `events.jsonl`, `stages/<n>.jpg`, `scene.blend`, `out/scene.glb`, `out/scene_baked.blend`, `out/textures/*.jpg` (never cleaned) |
| `<ws>/engine/jobs/video-<job_id>/` (else `output/_atelier/video-<job_id>/`) | `video2scene/pipeline.py`, `frames.py`, `colmap.py`, `light.py`, `brush.py`, `room.py` | `shots/<1..4>.jpg`; `frames/`, `colmap/`, `brush/`, `project/` (removed on success; kept on failure until the next video build) |
| `WORKPLACE_STUDIO_PROJECTS` (else `<ws>/studio/Projects/` or `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/`)`<env_id>/` | `photo2scene/pipeline.py:139-143`, `web/jobs.py:189`, `video2scene/pipeline.py:142` | Studio copy: `project.json`, `assets/<sha256>.glb` (old GLBs stay); video rooms also write `assets/<sha256>.ply`, `conversion.json`, `thumbnail.jpg` |
| `<ws>/tools/colmap/`, `<ws>/tools/brush/` (else `../.tools/colmap/`, `../.tools/brush/`) | read and run by `video2scene/tools.py:45-55` (installed by `../desktop-tools/Get-VideoTools.ps1`) | `colmap/bin/colmap.exe`, `colmap/plugins/`, `brush/brush_app.exe` |
| `%LOCALAPPDATA%/Cengaverler/Secrets/` + `<studio_data>/scene-engine-settings.json` | `web/keystore.py` | `gemini.key`, `claude.key` (DPAPI), `scene-engine-settings.json`; one-time `.migrated` markers in `%LOCALAPPDATA%/SahneAtolyesi/` |
| `<ws>/engine/blender/` (else `blender/out/`) | `blender/living_room.py`, `blender/bedroom.py`, `blender/atelier_kit.py` (default when no argv) | `living_room.blend`, `living_room_v2.png`, `bedroom.blend`, `bedroom_v4.png`, `atelier/` |
| `<ws>/engine/generated/` (else `samples/`) | `app.py:73-76` | `uretilen_<time>.jpg` |
| `<ws>/models/hf/` (else `models/hf/`) | HuggingFace cache (`HF_HOME`) via `photo2scene/depth.py`, `photo2scene/imagegen.py` | Depth Anything V2, SDXL-Turbo downloads |
| `<ws>/models/ollama/` (else `models/ollama/`) | Ollama (`OLLAMA_MODELS`, set by `photo2scene/__init__.py:17` and `web/engine.py:39`) | `qwen2.5vl:3b` |
| caller paths | `blender/report_shots.py`, `blender/verify_glb.py`, `tools/draw_pins.py` | check renders and pin images |
| browser | `web/static/js` | `localStorage['atolye.sound']`, GLB download, clipboard |

Other side effects:
- Servers: Gradio `127.0.0.1:7861` (`app.py:131`), uvicorn `127.0.0.1:7862` (`web/server.py:375`).
- Network: Ollama `http://127.0.0.1:11434` (`/api/tags`, `/api/chat`, `/api/generate`); Google Gemini or
  Anthropic API from `web/director.py`; HuggingFace Hub on a model-cache miss; Google Fonts in the browser.
- Subprocesses: Blender (`blender/atelier.py:42`, `web/atelier.py:252`), Claude Code CLI (`web/atelier.py:73,171`),
  `ollama.exe serve` (`photo2scene/vlm.py:94-106`, called at startup by `app.py:130`, `web/server.py:373`, and `web/engine.py:124`),
  COLMAP (`colmap.exe`) and Brush (`brush_app.exe`) (`video2scene/tools.py:85`).
- GPU: Depth Anything V2, SDXL-Turbo (`photo2scene`), Qwen2.5-VL inside Ollama, Cycles bake in Blender, Brush (`video2scene`).

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest discover -s tests -t .` (`test_paths`, `test_keystore`, `test_no_absolute_paths`, `test_revise`, `test_video_frames`, `test_video_tools`, `test_video_colmap`, `test_video_light`, `test_video_brush`, `test_video_pipeline`)
