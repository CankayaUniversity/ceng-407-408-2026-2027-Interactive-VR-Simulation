# blender

## Overview
Blender 5.2 scripts for medium-poly scenes. Two hand-written rooms (`living_room.py`, `bedroom.py`) double as
the shared modelling kit. `atelier.py` + `atelier_kit.py` let Claude Code (Atelier mode, see `../web/atelier.py`)
build a scene in seven layers and render each one. `bake.py` bakes a `.blend` into a textured GLB, and
`to_studio.py` turns a GLB plus hotspots into a validated Workplace Studio project. `report_shots.py` and
`verify_glb.py` render check images. Every script except `to_studio.py` and `atelier.py` runs inside Blender
(`bpy`).

## Interface
- `living_room.py`: `blender -b --python living_room.py -- <out_dir>`. Run as main, it builds the living room
  and saves/renders it. Imported, it is the kit: `srgb`, `link`, `group`, `finish`, `box`, `cyl`, `look_at`,
  material helpers (`plain`, `fabric`, `patterned`, `wood`, `parquet`), shared dict `M`, `stats()`, room
  constants `ROOM_W`, `BACK_Y`, `FRONT_Y`, `CEIL`, `WALL_T`, and `OUT`.
- `bedroom.py`: `blender -b --python bedroom.py -- <out_dir>`. Module-level build (no `__main__` guard) on top
  of `living_room` and `bedroom_detail`.
- `bedroom_detail.py`: import-only helpers `smooth_closed`, `slab`, `sheet`, `tube`, `plane_uv`,
  `image_material`, `code_screen`, `photo_screen`, `night_city`.
- `atelier_kit.py`: imported by a generated `scene.py`; run as `blender -b --python scene.py -- <workdir> <stage>`.
  Exports `K` (living_room), `D` (bedroom_detail), `M`, `box`, `cyl`, `group`, `look_at`, `srgb`, `CLAY`,
  `meshes_under(target)`, `paint(target, material, only=None)`, `run(*layers)` (exactly 7 layer functions).
- `atelier.py` (plain Python, run with the job folder as cwd): `python atelier.py stage <1-7> --voice "<line>"`
  builds layers 1..n in headless Blender and renders `stages/<n>.jpg`; `python atelier.py hotspots` validates
  `hotspots.json`. Exit codes 0 ok, 1 failure, 2 bad args / missing `scene.py`. Functions `event(**data)`,
  `stage(n, voice)`, `hotspots()`.
- `bake.py`: `blender -b <scene.blend> --python bake.py -- <out.glb>`. Cycles bake of colour (× AO) and normal
  maps under a texel budget (`TEXEL_BUDGET=28_000_000`, side 256-2048), then glTF export.
- `to_studio.py`: `.venv\Scripts\python.exe blender\to_studio.py [living_room|bedroom] [--no-export]`.
  API: `g(x,y,z)` (Blender to Studio), `project_dict`, `build(glb, env_id, title, objects, overview, export=True,
  log=print, author=...) -> (out_dir, studio_dir|None)`, `from_hotspots_json(path, glb, env_id, export, log)`,
  `main(scene, export)`. Re-exports `photo2scene.pipeline._check_and_export` (used by `web/revise.py`).
- `report_shots.py`: `blender -b --python report_shots.py -- <project_dir> <out_prefix> [zone_id ...]`.
- `verify_glb.py`: `blender -b --python verify_glb.py -- <glb> <png> [ex ey ez tx ty tz lens_mm]`.

## Invariants
- Blender frame: x right, y into the room, z up, metres. Studio/glTF = Blender `(x, z, -y)` [`to_studio.py:g`];
  the inverse is `(x, -z, y)` [`report_shots.py:b`, `web/revise.py:to_blender`].
- Importing `living_room` wipes the Blender session (`read_factory_settings(use_empty=True)`) and creates `M`
  [`living_room.py:21`]; every importer starts from an empty scene.
- `living_room.OUT` = first argv after `--` (not made absolute), else `blender/out`; under Atelier it is the job
  folder [`living_room.py:17`, `atelier_kit.py:31-36`].
- The seven layers are always `form, colour, material, light, detail, atmosphere, camera` [`atelier.py:NAMES`,
  `atelier_kit.py:STAGE_NAMES`]. At stage 7 the scene must have a camera, otherwise `SystemExit`
  [`atelier_kit.py:run`].
- `hotspots.json` contract: non-empty `title`; `overview.eye/target` 3-vectors; 3-24 hotspots, each with title,
  description, 3-number `position` and `eye`; subs need title and position [`atelier.py:hotspots`].
- `bake.py` groups meshes by root parent (loose meshes go to `Room`); materials `Daylight`, `Lampshade` or
  `Emit*` stay unbaked; volume-only meshes are dropped [`bake.py:is_emissive`, `is_volume_only`].
- `to_studio` keeps a hotspot id only if it matches `^[A-Za-z0-9_-]{1,100}\Z` and is unused; otherwise a fallback
  id with `-2`, `-3` ... [`to_studio.py:ID`, `project_dict`]. Fixed env ids: `ai-oturma-odasi-medium-poly`,
  `ai-calisma-odasi-medium-poly` [`to_studio.py:SCENES`].
- Deterministic builds: `random.Random(7)` [`living_room.py:19`], `default_rng(5)` [`bedroom.py:26`],
  `default_rng(11)` [`bedroom_detail.py:15`].

## Side Effects
File-system writes (`ROOT` = `ai-scene-generator/`; `<work>` = the Atelier job folder
`output/_atelier/<job_id>/` when run by `web/atelier.py`):
- WRITE: `blender/living_room.py:18` | `os.makedirs(OUT)`, also on import (bedroom, atelier_kit) | argv after `--`, default `ai-scene-generator/blender/out/`; under Atelier `<work>`
- WRITE: `blender/living_room.py:623` | `.blend` (main only) | `<OUT>/living_room.blend`, default `blender/out/living_room.blend`
- WRITE: `blender/living_room.py:624-625` | EEVEE render PNG (main only) | `<OUT>/living_room_v2.png`, default `blender/out/living_room_v2.png`
- WRITE: `blender/bedroom.py:603` | `.blend` | `<OUT>/bedroom.blend`, default `blender/out/bedroom.blend`
- WRITE: `blender/bedroom.py:604-605` | EEVEE render PNG | `<OUT>/bedroom_v4.png`, default `blender/out/bedroom_v4.png`
- WRITE: `blender/bedroom_detail.py:93-95` | in-memory packed images (`EmitScreenPhotos`, `EmitScreenCode`, `EmitNightCity`), saved only inside the `.blend` | none on its own
- WRITE: `blender/atelier.py:25-26` | append one JSON line per event (`stage`, `retry`, `hotspots`, building) | `<cwd>/events.jsonl` = `<work>/events.jsonl`
- WRITE: `blender/atelier.py:51` | stage JPEG (q88) from the PNG | `<work>/stages/<n>.jpg`
- DELETE: `blender/atelier.py:52` | `unlink` of the stage PNG | `<work>/stages/<n>.png`
- WRITE: `blender/atelier_kit.py:134` | `.blend` (stage 7 only) | `<WORKDIR>/scene.blend`; `WORKDIR` = argv after `--` (abspath), default `ai-scene-generator/blender/out/atelier/`
- WRITE: `blender/atelier_kit.py:136` | mkdir | `<WORKDIR>/stages/`
- WRITE: `blender/atelier_kit.py:115-116` | EEVEE 960x720 PNG | `<WORKDIR>/stages/<stage>.png`
- WRITE: `blender/bake.py:21` | mkdir at import | `dirname(<out.glb>)/textures/` (Atelier: `<work>/out/textures/`)
- WRITE: `blender/bake.py:179-181` | baked colour and normal JPEGs per group | `dirname(<out.glb>)/textures/<Group>_color.jpg`, `<Group>_normal.jpg`
- WRITE: `blender/bake.py:257` | baked `.blend` | `<out.glb minus .glb>_baked.blend` (Atelier: `<work>/out/scene_baked.blend`)
- WRITE: `blender/bake.py:258-260` | GLB export (tangents, no lights/cameras, JPEG q88) | `<out.glb>` (Atelier: `<work>/out/scene.glb`)
- WRITE: `blender/report_shots.py:72-73` | EEVEE 1280x800 PNG per pose | `<out_prefix>_<zone_id>.png` (relative prefix resolves against Blender's cwd)
- WRITE: `blender/report_shots.py:83` | JSON with shots, pins and hotspots | `<out_prefix>.json`
- WRITE: `blender/verify_glb.py:26-27` | EEVEE 1280x960 PNG | `<png>` (2nd argv after `--`)
- DELETE: `blender/to_studio.py:142-143` | `shutil.rmtree` of the whole existing project folder | `ai-scene-generator/output/<env_id>/` (fixed ids for `main`; `ai-<slug>-atolye-<6hex>` from Atelier)
- WRITE: `blender/to_studio.py:144` | mkdir | `output/<env_id>/assets/`
- WRITE: `blender/to_studio.py:147` | `shutil.copy2` of the input GLB | `output/<env_id>/assets/<sha256>.glb` (source for `main`: `blender/out/living_room.glb` or `blender/out/bedroom.glb`)
- WRITE: `blender/to_studio.py:149` | `project.json` via `photo2scene/pipeline.py:128` | `output/<env_id>/project.json`
- WRITE: `blender/to_studio.py:151` | Studio copy via `photo2scene/pipeline.py:142-144` unless `--no-export` | `%LOCALAPPDATA%/Cengaverler/WorkplaceStudio/Projects/<env_id>/` (`project.json`, `assets/<sha256>.glb`)

Other side effects:
- Subprocess: `blender/atelier.py:37-39` runs `BLENDER -b --factory-startup --python-exit-code 1 --python-expr <sys.path insert> --python <cwd>/scene.py -- <cwd> <n>`, timeout 420 s. `BLENDER` = env `SAHNE_BLENDER`, default `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`.
- Blender state: `bake.py:34-47` enables Cycles and sets the compute device (OPTIX, CUDA, else CPU) in preferences; `bake.py:240-242` deletes every object outside the `Baked` collection; `report_shots.py:25`, `verify_glb.py:7` reset the session.
- `sys.path`: `bedroom.py:18`, `atelier_kit.py:29` insert `blender/`; `to_studio.py:14` inserts `ROOT` and imports `photo2scene.pipeline`.
- No network calls and no threads.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise` (covers
  `to_studio` id handling).
