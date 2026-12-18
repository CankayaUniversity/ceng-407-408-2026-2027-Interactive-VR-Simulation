# photo2scene

## Overview
Local AI pipeline that turns a photo, a 360° panorama or a short text into a Workplace Studio project
(`project.json` + `assets/<sha256>.glb`). Depth comes from Depth Anything V2 (transformers, GPU). Objects are
named by Qwen2.5-VL 3B through a local Ollama server. Scenes are either a textured depth mesh (`style="photo"`) or
a parametric low-poly room (`style="lowpoly"`, including a modelled airliner cockpit). The package writes its own
GLB files (no trimesh/Blender) and validates each project with `../tools/check_project.py` before it copies the
project to the Studio projects folder. Callers: `../app.py`, `../cli.py`, `../web/jobs.py`, `../blender/to_studio.py`.

## Interface
- `__init__.py`: `ROOT` = the `ai-scene-generator` folder. Importing the package sets `HF_HOME`,
  `HF_HUB_DISABLE_TELEMETRY` and `GRADIO_ANALYTICS_ENABLED` (setdefault). Import it before transformers/gradio.
- `pipeline.py`
  - `STUDIO_PROJECTS` = `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects` (falls back to `~` when
    `LOCALAPPDATA` is unset); `OUTPUT` = `ROOT/output`.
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
- `vlm.py`: `OLLAMA_URL`, `DEFAULT_MODEL="qwen2.5vl:3b"`, `available()`, `suggest_hotspots(image, ...)`,
  `to_turkish(objects)`, `release()`.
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
File-system writes (`ROOT` = `ai-scene-generator/`):
- WRITE: `photo2scene/pipeline.py:182` | mkdir | `ai-scene-generator/output/<env_id>/assets/` (text path)
- WRITE: `photo2scene/pipeline.py:184` | temporary low-poly GLB | `output/<env_id>/assets/scene.tmp.glb`
- WRITE: `photo2scene/pipeline.py:188` | rename of the temp GLB to its hash | `output/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:128` | `project.json` (via `_write_project`, called at 190 and 336) | `output/<env_id>/project.json`
- WRITE: `photo2scene/pipeline.py:193` | `ai_report.json` (text, plan, objects, seconds) | `output/<env_id>/ai_report.json`
- WRITE: `photo2scene/pipeline.py:272` | mkdir | `output/<env_id>/assets/` (photo path)
- WRITE: `photo2scene/pipeline.py:284,297` | mkdir of a renamed folder (cockpit / home theme with no user title) | `output/ai-ucak-kokpiti-ai-<6hex>/assets/` or `output/ai-oturma-odasi-ai-<6hex>/assets/`
- DELETE: `photo2scene/pipeline.py:285-286,298-299` | `rmdir` of the first, still empty folder | `output/<old env_id>/assets/` and `output/<old env_id>/`
- WRITE: `photo2scene/pipeline.py:301` (lowpoly) or `:303` (`mesh.write_glb`, texture 2048, panorama 4096) | temporary GLB | `output/<env_id>/assets/scene.tmp.glb`
- WRITE: `photo2scene/pipeline.py:307` | rename to hash name | `output/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:338` | `ai_report.json` (photo name, summary, fov, depth model, objects) | `output/<env_id>/ai_report.json`
- WRITE: `photo2scene/pipeline.py:360` | JPEG with numbered hotspot boxes | `output/<env_id>/hotspots_preview.jpg`
- WRITE: `photo2scene/pipeline.py:363` | grayscale depth PNG | `output/<env_id>/depth_preview.png`
- WRITE: `photo2scene/pipeline.py:142` | mkdir (only when `export_to_studio`) | `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/assets/`
- WRITE: `photo2scene/pipeline.py:143` | GLB copy (old GLBs in that folder are never removed) | `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/assets/<sha256>.glb`
- WRITE: `photo2scene/pipeline.py:144` | `project.json` copy | `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/project.json`
- WRITE: `photo2scene/mesh.py:202-205` | binary GLB 2.0 | caller path (`pipeline.py` passes `scene.tmp.glb`)
- WRITE: `photo2scene/lowpoly.py:1242-1245` | binary GLB 2.0, overwrite, no mkdir | caller path (`pipeline.py` passes `scene.tmp.glb`)
- Model cache (download on a cache miss): `depth.py:22-23` `from_pretrained("depth-anything/Depth-Anything-V2-Metric-{Indoor,Outdoor}-Base-hf")` and `imagegen.py:18` `from_pretrained("stabilityai/sdxl-turbo", variant="fp16")` | `ai-scene-generator/models/hf/` (`HF_HOME` set at `__init__.py:7`). `__init__.py` does not set `HF_HUB_OFFLINE`; the `.cmd` launchers and `web/engine.py:35` do.
- No writes in `cockpit.py`, `depth.py`, `pano.py`, `vlm.py`, `textscene.py`, `imagegen.py` (in-memory JPEG buffers only).

Other side effects:
- Env: `__init__.py:7-9` sets `HF_HOME`, `HF_HUB_DISABLE_TELEMETRY=1`, `GRADIO_ANALYTICS_ENABLED=False` (setdefault); `pipeline.py:19` reads `LOCALAPPDATA`.
- Network (Ollama, loopback only): `vlm.py:85` GET `http://127.0.0.1:11434/api/tags`; `vlm.py:164` POST `/api/chat` (image + JSON schema, `keep_alive` 2m, timeout 300 s); `vlm.py:116` POST `/api/chat` (Turkish translation); `vlm.py:133` POST `/api/generate` with `keep_alive: 0` (unload); `textscene.py:80` POST `/api/chat` (scene plan).
- GPU: `depth.py:21-25` CUDA fp16 when available; `imagegen.py:20-21` CPU offload + VAE tiling; `torch.cuda.empty_cache()` in the `unload()` functions.
- Module singletons: `depth.py:_cache`, `imagegen.py:_pipe` (reset after each call), `imagegen.py:47` monkeypatches Conv2d padding for seamless panoramas.
- `sys.path`: `pipeline.py:134` inserts `ROOT/tools` to import `check_project`.
- No subprocesses and no threads.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise`
- Manual project check: `.venv\Scripts\python.exe tools\check_project.py output\<env_id>`
