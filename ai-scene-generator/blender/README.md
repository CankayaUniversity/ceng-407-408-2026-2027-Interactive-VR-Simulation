# blender

## Overview
Blender 5.2 scripts for medium-poly scenes. Two hand-written rooms (`living_room.py`, `bedroom.py`) double as
the shared modelling kit. `atelier.py` + `atelier_kit.py` let Claude Code (Atelier mode, see `../web/atelier.py`)
build a scene in seven layers and render each one; `atelier_model.py` + `atelier.py model` build one standalone
object and render four views. `bake.py` bakes a `.blend` into a textured GLB (`--one` for single objects), and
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
- `atelier_model.py`: imported by a generated `model.py`; run as `blender -b --python model.py -- <workdir>`.
  Exports `K`, `D`, `M`, `box`, `cyl`, `group`, `look_at`, `srgb`, `make(build)`. Saves `model.blend` with only the
  thing, prints `STATS` + `WARNING` checks, adds a neutral studio and renders four 640x480 views (`front`, `3q`,
  `side`, `back`).
- `atelier.py` (plain Python, run with the job folder as cwd): `python atelier.py stage <1-7> --voice "<line>"`
  builds layers 1..n in headless Blender and renders `stages/<n>.jpg`; `python atelier.py hotspots` validates
  `hotspots.json`; `python atelier.py model --voice "<line>"` builds `model.py` and joins the four views into
  `stages/<n>.jpg`; `python atelier.py model-check` validates `model.json`. Exit codes 0 ok, 1 failure, 2 bad args /
  missing script. Functions `event(**data)`, `stage(n, voice)`, `hotspots()`, `model(voice)`, `model_check()`,
  `validate_model_json(data)`.
- `training_room.py`: builds `scenes/training-room` and, with `lit`, bakes the room's own light into unlit textures;
  the commands are in its docstring.
- `bake.py`: `blender -b <scene.blend> --python bake.py -- <out.glb> [--one] [--no-ao]`. Cycles bake of colour (× AO) and
  normal maps under a texel budget (`TEXEL_BUDGET=28_000_000`, side 256-2048), then glTF export. `--one` joins
  all opaque meshes into one mesh (`Model`) and raises density (`1800 px/m`, min 512) for 1024-2048 px on 0.3-2 m things.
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
- `living_room.OUT` = first argv after `--` (not made absolute), else `paths.engine_dir("blender")` (`<ws>/engine/blender` or `blender/out`); under Atelier it is the job
  folder [`living_room.py:17-25`, `atelier_kit.py:31-39`].
- The seven layers are always `form, colour, material, light, detail, atmosphere, camera` [`atelier.py:NAMES`,
  `atelier_kit.py:STAGE_NAMES`]. At stage 7 the scene must have a camera, otherwise `SystemExit`
  [`atelier_kit.py:run`].
- `hotspots.json` contract: non-empty `title`; `overview.eye/target` 3-vectors; 3-24 hotspots, each with title,
  description, 3-number `position` and `eye`; subs need title and position [`atelier.py:hotspots`].
- `model.json` contract: `title_en`, `title_tr` (1-40 chars), `description_en`, `description_tr` (1-400 chars),
  `mount` (`floor`, `wall`, or `floor_or_wall`) [`atelier.py:validate_model_json`].
- `atelier_model.py` prints `WARNING` lines (non-fatal) when triangles > 60k, materials > 12, largest side outside
  0.02-8 m, lowest point off z=0 by > 1 cm (except wall things on y=0), centre off x=0/y=0 by > 5 cm (y for standing),
  or loose meshes outside root [`atelier_model.py:_report_stats`].
- `bake.py` groups meshes by root parent (loose meshes go to `Room`, or all opaque into `Model` with `--one`);
  materials `Daylight`, `Lampshade` or `Emit*` stay unbaked; volume-only meshes are dropped [`bake.py:is_emissive`, `is_volume_only`].
- `to_studio` keeps a hotspot id only if it matches `^[A-Za-z0-9_-]{1,100}\Z` and is unused; otherwise a fallback
  id with `-2`, `-3` ... [`to_studio.py:ID`, `project_dict`]. Fixed env ids: `ai-oturma-odasi-medium-poly`,
  `ai-calisma-odasi-medium-poly` [`to_studio.py:SCENES`].
- Deterministic builds: `random.Random(7)` [`living_room.py:19`], `default_rng(5)` [`bedroom.py:26`],
  `default_rng(11)` [`bedroom_detail.py:15`].

## Side Effects
File-system writes (`ROOT` = `ai-scene-generator/`; `<blender_out>` = `paths.engine_dir("blender")`; `<scenes>` = `paths.engine_dir("scenes")`; `<studio_projects>` = `paths.studio_projects()`; `<work>` = the Atelier job folder `paths.engine_dir("jobs") / <job_id>` when run by `web/atelier.py`):
- WRITE: `blender/living_room.py:26` | `os.makedirs(OUT)`, also on import (bedroom, atelier_kit) | argv after `--`, default `<blender_out>/` (`<ws>/engine/blender/` or `ai-scene-generator/blender/out/`); under Atelier `<work>`
- WRITE: `blender/living_room.py:631` | `.blend` (main only) | `<OUT>/living_room.blend`, default `<blender_out>/living_room.blend`
- WRITE: `blender/living_room.py:632-633` | EEVEE render PNG (main only) | `<OUT>/living_room_v2.png`, default `<blender_out>/living_room_v2.png`
- WRITE: `blender/bedroom.py:603` | `.blend` | `<OUT>/bedroom.blend`, default `<blender_out>/bedroom.blend`
- WRITE: `blender/bedroom.py:604-605` | EEVEE render PNG | `<OUT>/bedroom_v4.png`, default `<blender_out>/bedroom_v4.png`
- WRITE: `blender/bedroom_detail.py:93-95` | in-memory packed images (`EmitScreenPhotos`, `EmitScreenCode`, `EmitNightCity`), saved only inside the `.blend` | none on its own
- WRITE: `blender/atelier.py:31-32` | append one JSON line per event (`stage`, `retry`, `hotspots`, building) | `<cwd>/events.jsonl` = `<work>/events.jsonl`
- WRITE: `blender/atelier.py:57` | stage JPEG (q88) from the PNG | `<work>/stages/<n>.jpg`
- DELETE: `blender/atelier.py:58` | `unlink` of the stage PNG | `<work>/stages/<n>.png`
- WRITE: `blender/atelier_kit.py:141` | `.blend` (stage 7 only) | `<WORKDIR>/scene.blend`; `WORKDIR` = argv after `--` (abspath), default `<blender_out>/atelier/`
- WRITE: `blender/atelier_kit.py:143` | mkdir | `<WORKDIR>/stages/`
- WRITE: `blender/atelier_kit.py:122-123` | EEVEE 960x720 PNG | `<WORKDIR>/stages/<stage>.png`
- WRITE: `blender/atelier_model.py:163-167` | `.blend` with only the thing, 4 EEVEE 640x480 PNGs | `<WORKDIR>/model.blend`, `<WORKDIR>/stages/view_*.png`
- WRITE: `blender/atelier.py:104-109` | 1280x960 2x2 JPEG (`stages/<n>.jpg`) and unlinks `view_*.png` | `<work>/stages/<n>.jpg`
- WRITE: `blender/bake.py:21` | mkdir at import | `dirname(<out.glb>)/textures/` (Atelier: `<work>/out/textures/`)
- WRITE: `blender/bake.py:179-181` | baked colour and normal JPEGs per group | `dirname(<out.glb>)/textures/<Group>_color.jpg`, `<Group>_normal.jpg`
- WRITE: `blender/bake.py:257` | baked `.blend` | `<out.glb minus .glb>_baked.blend` (Atelier: `<work>/out/scene_baked.blend`)
- WRITE: `blender/bake.py:258-260` | GLB export (tangents, no lights/cameras, JPEG q88) | `<out.glb>` (Atelier: `<work>/out/scene.glb`)
- WRITE: `blender/report_shots.py:72-73` | EEVEE 1280x800 PNG per pose | `<out_prefix>_<zone_id>.png` (relative prefix resolves against Blender's cwd)
- WRITE: `blender/report_shots.py:83` | JSON with shots, pins and hotspots | `<out_prefix>.json`
- WRITE: `blender/verify_glb.py:26-27` | EEVEE 1280x960 PNG | `<png>` (2nd argv after `--`)
- DELETE: `blender/to_studio.py:143-144` | `shutil.rmtree` of the whole existing project folder | `<scenes>/<env_id>/` (fixed ids for `main`; `ai-<slug>-atolye-<6hex>` from Atelier)
- WRITE: `blender/to_studio.py:145` | mkdir | `<scenes>/<env_id>/assets/`
- WRITE: `blender/to_studio.py:148` | `shutil.copy2` of the input GLB | `<scenes>/<env_id>/assets/<sha256>.glb` (source for `main`: `<blender_out>/living_room.glb` or `<blender_out>/bedroom.glb`)
- WRITE: `blender/to_studio.py:150` | `project.json` via `photo2scene/pipeline.py:126` | `<scenes>/<env_id>/project.json`
- WRITE: `blender/to_studio.py:152` | Studio copy via `photo2scene/pipeline.py:140-142` unless `--no-export` | `<studio_projects>/<env_id>/` (`project.json`, `assets/<sha256>.glb`)

Other side effects:
- Subprocess: `blender/atelier.py:43-45` runs `BLENDER -b --factory-startup --python-exit-code 1 --python-expr <sys.path insert> --python <cwd>/scene.py -- <cwd> <n>`, timeout 420 s. `BLENDER` = env `SAHNE_BLENDER`, else `%ProgramW6432%` or `%ProgramFiles%` `\Blender Foundation\Blender 5.2\blender.exe`, else `shutil.which("blender") or "blender"` (`atelier.py:20-25`).
- Blender state: `bake.py:34-47` enables Cycles and sets the compute device (OPTIX, CUDA, else CPU) in preferences; `bake.py:240-242` deletes every object outside the `Baked` collection; `report_shots.py:25`, `verify_glb.py:7` reset the session.
- `sys.path`: `bedroom.py:18`, `atelier_kit.py:29` insert `blender/`; `to_studio.py:14` inserts `ROOT` and imports `photo2scene.pipeline`.
- No network calls and no threads.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise tests.test_model_maker` (covers
  `to_studio` id handling, `atelier_model`, `atelier.py model/model-check`, and `bake.py --one`).
