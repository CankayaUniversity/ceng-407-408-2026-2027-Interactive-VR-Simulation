# ai-scene-generator

## Overview
Local AI module that turns a trainer's photo, 360° panorama or short text into a Workplace Studio training project
(`project.json` + `assets/<sha256>.glb`) and copies it to the Studio projects folder. Turkish user guide:
[`README_TR.md`](./README_TR.md). Entry points:
- `app.py`: old Gradio UI on `127.0.0.1:7861` (`Baslat_Fotograftan_3D.cmd`).
- `cli.py`: command line for photo or text scenes.
- `web/server.py`: Sahne Atölyesi web studio on `127.0.0.1:7862` (`Baslat_Sahne_Atolyesi.cmd`).
- `web/engine.py`: headless engine that Workplace Studio starts as a child process (`python -m web.engine ...`).

Folders created at run time and kept out of git: `.venv/`, `models/` (`hf/`, `ollama/`), `ollama/`, `output/`,
`blender/out/`.

## Interface
- `app.py`: `generate(...)`, `generate_text(...)`, `make_photo(preset, prompt, seed)` Gradio callbacks; `demo`
  (`gr.Blocks`); `PRESETS`, `SAMPLE_DIR = ai-scene-generator/samples`; launches with `server_name="127.0.0.1"`,
  `server_port=7861`, `inbrowser=True`, `share=False`.
- `cli.py`: `python cli.py [photo] [--text T] [--title T] [--outdoor] [--no-hotspots] [--max-hotspots 6]
  [--fov F] [--walking] [--no-export] [--context C] [--lowpoly]`; prints the project.json path.
- Child contracts:
  - [`./photo2scene/README.md`](./photo2scene/README.md): depth, VLM, low-poly and GLB pipeline (`run`, `run_text`).
  - [`./blender/README.md`](./blender/README.md): Blender kit, Atelier stages, bake, `to_studio`.
  - [`./web/README.md`](./web/README.md): FastAPI studio, job queue, Atelier, AI director, key store, engine CLI;
    browser code in [`./web/static/js/README.md`](./web/static/js/README.md).
  - [`./tools/README.md`](./tools/README.md): `check_project.py` (Studio rules), `draw_pins.py`.

## Invariants
- `photo2scene` must be imported before transformers/gradio so `HF_HOME` points at `models/hf`
  [`app.py:2`, `photo2scene/__init__.py:7`].
- Every exported project passes `tools/check_project.check` first [`photo2scene/pipeline.py:_check_and_export`].
- `app.py` always exports to Studio (`export_to_studio=True`); `cli.py` exports unless `--no-export`
  [`app.py:generate`, `cli.py:16,22,25`].
- `cli.py --text` asks for at least 12 objects (`max(max_hotspots, 12)`) [`cli.py:22`].
- Servers bind to `127.0.0.1` only [`app.py:127`, `web/server.py:354`].

## Side Effects
Direct writes of the files in this folder:
- WRITE: `app.py:72` | mkdir | `ai-scene-generator/samples/`
- WRITE: `app.py:74` | SDXL-Turbo photo, JPEG q92 | `ai-scene-generator/samples/uretilen_<unix_time>.jpg` (hidden from the web sample list by `web/server.py:277`)
- WRITE: `app.py:22`, `app.py:46`, `cli.py:22`, `cli.py:25` | indirect via `pipeline.run` / `run_text` | `ai-scene-generator/output/<env_id>/` and `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/` (see `photo2scene/README.md`)

Summary of every write location in this subtree (details and line numbers in the child contracts):

| Location | Written by | What |
|---|---|---|
| `output/<env_id>/` | `photo2scene/pipeline.py`, `blender/to_studio.py` (rmtree + rebuild), `web/jobs.py`, `web/atelier.py`, `web/revise.py` | `project.json`, `assets/<sha256>.glb`, `assets/scene.tmp.glb` (renamed), `ai_report.json`, `hotspots_preview.jpg`, `depth_preview.png`, `stage_<n>.jpg`, `thumb.jpg` |
| `output/_uploads/` | `web/server.py:307-315` | uploaded photos (never cleaned) |
| `output/_atelier/<job_id>/` | `web/atelier.py`, `web/revise.py`, Claude Code subprocess, `blender/atelier.py`, `blender/atelier_kit.py`, `blender/bake.py` | `photo*.jpg`, `request.txt`, `atelier.py`, `scene.py`, `hotspots.json`, `current_points.json`, `revise.json`, `events.jsonl`, `stages/<n>.jpg`, `scene.blend`, `out/scene.glb`, `out/scene_baked.blend`, `out/textures/*.jpg` (never cleaned) |
| `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/` | `photo2scene/pipeline.py:142-144`, `web/jobs.py:189` | Studio copy: `project.json`, `assets/<sha256>.glb` (old GLBs stay) |
| `%LOCALAPPDATA%/SahneAtolyesi/` | `web/keystore.py` | `gemini_key.bin`, `claude_key.bin` (DPAPI), `settings.json` |
| `blender/out/` | `blender/living_room.py`, `blender/bedroom.py`, `blender/atelier_kit.py` (default when no argv) | `living_room.blend`, `living_room_v2.png`, `bedroom.blend`, `bedroom_v4.png`, `atelier/` |
| `samples/` | `app.py:72-74` | `uretilen_<time>.jpg` |
| `models/hf/` | HuggingFace cache (`HF_HOME`) via `photo2scene/depth.py`, `photo2scene/imagegen.py` | Depth Anything V2, SDXL-Turbo downloads |
| `models/ollama/` | Ollama (`OLLAMA_MODELS`, set by the `.cmd` files and `web/engine.py:37`) | `qwen2.5vl:3b` |
| caller paths | `blender/report_shots.py`, `blender/verify_glb.py`, `tools/draw_pins.py` | check renders and pin images |
| browser | `web/static/js` | `localStorage['atolye.sound']`, GLB download, clipboard |

Other side effects:
- Servers: Gradio `127.0.0.1:7861` (`app.py:127`), uvicorn `127.0.0.1:7862` (`web/server.py:354`).
- Network: Ollama `http://127.0.0.1:11434` (`/api/tags`, `/api/chat`, `/api/generate`); Google Gemini or
  Anthropic API from `web/director.py`; HuggingFace Hub on a model-cache miss; Google Fonts in the browser.
- Subprocesses: Blender (`blender/atelier.py:37`, `web/atelier.py:247`), Claude Code CLI (`web/atelier.py:68,166`),
  `ollama.exe serve` (`web/engine.py:86`; the `.cmd` launchers also start it).
- GPU: Depth Anything V2, SDXL-Turbo (`photo2scene`), Qwen2.5-VL inside Ollama, Cycles bake in Blender.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise`
