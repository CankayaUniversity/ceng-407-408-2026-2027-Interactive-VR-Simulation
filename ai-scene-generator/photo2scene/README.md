# photo2scene

## Overview
Local AI pipeline that turns a photo, a 360° panorama or a short text into a Workplace Studio project
(`project.json` + `assets/<sha256>.glb`). Depth comes from Depth Anything V2 (transformers, GPU). Objects are
named by Qwen2.5-VL 3B through a local Ollama server. Scenes are either a textured depth mesh (`style="photo"`) or
a parametric low-poly room (`style="lowpoly"`, including a modelled airliner cockpit). The package writes its own
GLB files (no trimesh/Blender) and validates each project with `../tools/check_project.py` before it copies the
project to the Studio projects folder. Callers: `../app.py`, `../cli.py`, `../web/jobs.py`, `../blender/to_studio.py`.

## Interface
- `__init__.py`: `ROOT` = the `ai-scene-generator` folder. Importing the package sets `HF_HOME` (`paths.models_dir() / "hf"`),
  `HF_HUB_DISABLE_TELEMETRY`, `GRADIO_ANALYTICS_ENABLED`, `OLLAMA_MODELS` (`paths.models_dir() / "ollama"`), and
  `OLLAMA_HOST` (setdefault). Import it before transformers/gradio. `load_model(load, name, log=print, **options)` calls a
  `from_pretrained` with the copy on this computer (no network), and downloads the model only when there is none.
- `pipeline.py`
  - Uses `paths.engine_dir("scenes")` (`<ws>/engine/scenes`, else `ROOT/output`) and `paths.studio_projects()`
    (`WORKPLACE_STUDIO_PROJECTS`, else `<ws>/studio/Projects`, else `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects`).
  - `run(photo_path, title="", depth_kind="indoor", use_ai_hotspots=True, max_hotspots=6, hfov=None,
    navigation="spectator", export_to_studio=True, log=print, context="", style="photo") -> dict`
    with keys `out_dir, glb, project, studio_dir, title, summary, objects, hotspots, preview, depth_preview`.
  - `run_text(text, title="", max_objects=12, navigation="spectator", export_to_studio=True, log=print) -> dict`
    (cockpit text goes to `cockpit.build`, everything else to `textscene`).
  - Helpers also imported by `blender/to_studio.py`: `_write_project`, `_check_and_export`, `_pose`, `_sha256`.
- `depth.py`: `MODELS` (indoor/outdoor Depth-Anything-V2-Metric-*-Base-hf), `estimate_depth(image, kind) -> HxW
  metres`, `horizontal_fov(image, default_deg=70.0)`, `unload()`.
- `mesh.py`: `Camera`, `SceneMesh`, `build_mesh(image, depth, hfov_deg, ...)`, `write_glb(mesh, path,
  max_texture=2048, name=...)` (unlit, double-sided, embedded JPEG).
- `pano.py`: `is_panorama(image)` (2:1 ± 0.05), `render_view`, `PanoMesh`, `build_pano_mesh`,
  `suggest_pano_hotspots` (VLM on 4 views).
- `vlm.py`: `OLLAMA_URL`, `DEFAULT_MODEL="qwen2.5vl:3b"`, `ollama_up()`, `ensure_ollama()`, `available()`,
  `suggest_hotspots(image, ...)`, `to_turkish(objects)`, `release()`.
- `lowpoly.py`: `CATEGORIES`, `SPECS`, `BUILDERS`, `classify`, `Palette`, `box`, `cyl`, `floor_box`, `caster`,
  `rot_x`, `common_materials`, `build_scene(image, mesh, depth, objects, panorama, log, theme)`, `resolve`,
  `assemble`, `write_glb(groups, palette, path, name)`.
- `cockpit.py`: `COCKPIT_RE`, `is_cockpit(*texts)`, `OBJECTS`, `build(log) -> (groups, pal, room, placements,
  objects)`.
- `textscene.py`: `plan_scene(text, max_objects, ...)` (Ollama JSON plan with template fallback),
  `layout(plan, ...)`, `to_turkish_titles(objects)`, `overview_eye(ha, hb)`.
- `imagegen.py`: `generate(prompt, seed, ...)` and `generate_panorama(...)` with SDXL-Turbo; `unload()`.

## Invariants
- Coordinates: glTF right-handed, Y up, metres; camera looks -Z; floor at y = 0 after RANSAC levelling
  (`mesh.py:_level_floor`, fallback eye height 1.6 m) [`mesh.py:SceneMesh`, `lowpoly.py` module docstring].
- Project layout: `<dir>/project.json` + `<dir>/assets/<sha256>.glb`; the GLB file name equals its SHA-256 and
  `modelSha256` must match [`pipeline.py:_write_project`, `pipeline.py:run`].
- `env_id` = `ai-<slug(title)>-<6 hex of uuid4>`, so every run creates a new folder [`pipeline.py:180,270`].
- A project is copied to Studio only after `tools/check_project.check(out_dir)` passes; a failure raises and
  stops the export [`pipeline.py:_check_and_export`].
- Zone ids: `overview` plus `area-<n>` (parent `overview`, calibration `reviewed`); hotspot ids `hotspot-<n>` and
  `hotspot-<n>-<k>`; titles cut to 100 chars [`pipeline.py:_lowpoly_zones`].
- Every material name in a low-poly part must exist in the `Palette`, or `lowpoly.write_glb` raises `KeyError`
  [`lowpoly.py:write_glb`].
- `depth_kind` must be `indoor` or `outdoor` [`depth.py:_load`].
- Results are deterministic through fixed seeds (`lowpoly.build_scene` rng 3, `cockpit._overhead` rng 11,
  VLM seed 7) [`lowpoly.py:860`, `cockpit.py:225`, `vlm.py:suggest_hotspots`].
- `layout` raises `ValueError` when no objects remain (non-industrial text with Ollama down)
  [`textscene.py:layout`].
- 6 GB GPU budget: depth model and VLM are loaded one after the other and unloaded (`depth.unload`,
  `vlm.release`, `imagegen.unload`).

## Side Effects
File-system writes (`ROOT` = `ai-scene-generator/`; `<scenes>` = `paths.engine_dir("scenes")`; `<studio_projects>` = `paths.studio_projects()`):
- WRITE: `photo2scene/pipeline.py:180` | mkdir | `<scenes>/<env_id>/assets/` (text path)
- WRITE: `photo2scene/pipeline.py:182` | temporary low-poly GLB | `<scenes>/<env_id>/assets/scene.tmp.glb`
- WRITE: `photo2scene/pipeline.py:186` | rename of the temp GLB to its hash | `<scenes>/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:126` | `project.json` (via `_write_project`, called at 188 and 335) | `<scenes>/<env_id>/project.json`
- WRITE: `photo2scene/pipeline.py:191` | `ai_report.json` (text, plan, objects, seconds) | `<scenes>/<env_id>/ai_report.json`
- WRITE: `photo2scene/pipeline.py:271` | mkdir | `<scenes>/<env_id>/assets/` (photo path)
- WRITE: `photo2scene/pipeline.py:283,296` | mkdir of a renamed folder (cockpit / home theme with no user title) | `<scenes>/ai-ucak-kokpiti-ai-<6hex>/assets/` or `<scenes>/ai-oturma-odasi-ai-<6hex>/assets/`
- DELETE: `photo2scene/pipeline.py:284-285,297-298` | `rmdir` of the first, still empty folder | `<scenes>/<old env_id>/assets/` and `<scenes>/<old env_id>/`
- WRITE: `photo2scene/pipeline.py:300` (lowpoly) or `:302` (`mesh.write_glb`, texture 2048, panorama 4096) | temporary GLB | `<scenes>/<env_id>/assets/scene.tmp.glb`
- WRITE: `photo2scene/pipeline.py:306` | rename to hash name | `<scenes>/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:337` | `ai_report.json` (photo name, summary, fov, depth model, objects) | `<scenes>/<env_id>/ai_report.json`
- WRITE: `photo2scene/pipeline.py:359` | JPEG with numbered hotspot boxes | `<scenes>/<env_id>/hotspots_preview.jpg`
- WRITE: `photo2scene/pipeline.py:362` | grayscale depth PNG | `<scenes>/<env_id>/depth_preview.png`
- WRITE: `photo2scene/pipeline.py:140` | mkdir (only when `export_to_studio`) | `<studio_projects>/<env_id>/assets/`
- WRITE: `photo2scene/pipeline.py:141` | GLB copy (old GLBs in that folder are never removed) | `<studio_projects>/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:142` | `project.json` copy | `<studio_projects>/<env_id>/project.json`
- WRITE: `photo2scene/mesh.py:202-205` | binary GLB 2.0 | caller path (`pipeline.py` passes `scene.tmp.glb`)
- WRITE: `photo2scene/lowpoly.py:1242-1245` | binary GLB 2.0, overwrite, no mkdir | caller path (`pipeline.py` passes `scene.tmp.glb`)
- Model cache (download on a cache miss, through `load_model`): `depth.py` `from_pretrained("depth-anything/Depth-Anything-V2-Metric-{Indoor,Outdoor}-Base-hf")` and `imagegen.py` `from_pretrained("stabilityai/sdxl-turbo", variant="fp16")` | `paths.models_dir() / "hf"` (`HF_HOME` set at `__init__.py:14`). Nothing sets `HF_HUB_OFFLINE`: it would stop the first download.
- No writes in `cockpit.py`, `depth.py`, `pano.py`, `vlm.py`, `textscene.py`, `imagegen.py` (in-memory JPEG buffers only).

Other side effects:
- Env: `__init__.py:14-18` sets `HF_HOME`, `HF_HUB_DISABLE_TELEMETRY=1`, `GRADIO_ANALYTICS_ENABLED=False`, `OLLAMA_MODELS`, `OLLAMA_HOST=127.0.0.1:11434` (setdefault); `pipeline.py` reads `BITIRME_WORKSPACE`, `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` via `paths.py`.
- Network (Ollama, loopback only): `vlm.py:88` GET `http://127.0.0.1:11434/api/tags` (`ollama_up`); `vlm.py:109` GET `/api/tags` (`available`); `vlm.py:187` POST `/api/chat` (image + JSON schema, `keep_alive` 2m, timeout 300 s); `vlm.py:139` POST `/api/chat` (Turkish translation); `vlm.py:156` POST `/api/generate` with `keep_alive: 0` (unload); `textscene.py:80` POST `/api/chat` (scene plan).
- Subprocess: `vlm.py:101` (`ensure_ollama`) starts `ROOT/ollama/ollama.exe serve` detached when Ollama is not running.
- GPU: `depth.py:21-25` CUDA fp16 when available; `imagegen.py:20-21` CPU offload + VAE tiling; `torch.cuda.empty_cache()` in the `unload()` functions.
- Module singletons: `depth.py:_cache`, `imagegen.py:_pipe` (reset after each call), `imagegen.py:47` monkeypatches Conv2d padding for seamless panoramas.
- `sys.path`: `__init__.py:8` inserts `ROOT`; `pipeline.py:132` inserts `ROOT/tools` to import `check_project`.
- No threads.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise`
- Manual project check: `.venv\Scripts\python.exe tools\check_project.py output\<env_id>`
