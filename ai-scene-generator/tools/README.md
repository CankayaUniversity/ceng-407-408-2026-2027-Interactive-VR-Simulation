# tools

## Overview
Small command-line helpers. `check_project.py` is the Python copy of the Workplace Studio import rules
(`GlbFiles.cs`, `TrainingValidation.cs`); `photo2scene/pipeline.py:_check_and_export` and `web/jobs.py` import its
`check()` and refuse to export a project that fails. `draw_pins.py` draws numbered hotspot pins on the shots
`blender/report_shots.py` renders. `viewer.html` is a static viewer page (not code-scanned).

## Interface
- `check_project.py`: `python tools\check_project.py <project folder>` prints an OK summary or raises
  `AssertionError`. API: `check(folder: Path) -> (project, gltf_root)`, `validate_glb(path) -> dict`,
  `vec`, `camera`, `text`.
- `draw_pins.py`: `python tools\draw_pins.py <prefix> [out_dir]`; reads `<prefix>.json` from `report_shots.py`.

## Invariants
- GLB: suffix `.glb`, 20 B..512 MiB, magic `glTF` v2, header length = file size, JSON chunk 2 B..16 MiB,
  4-byte aligned chunks, asset version `2.0`, no external `uri`, at most 20 000 nodes, exactly one BIN chunk
  [`check_project.py:validate_glb`].
- `project.json`: `formatVersion` in `(1, 2)` (`2` for a splat room with `splatFile`, whose SHA-256 must match `splatSha256`), `editor.schemaVersion == 1`, `hierarchyVersion == 1`, at most 32 zones and
  100 hotspots, unique ids, acyclic `parentZoneId`, zone calibration `reviewed`, `navigationMode` in
  `walking|seated|spectator`, safe relative `modelFile`, `sha256(glb) == modelSha256`, camera FOV 10-120 and
  position != target [`check_project.py:check`, `camera`].
- `draw_pins.py` needs `arialbd.ttf` and `arial.ttf` under `%WINDIR%/Fonts` (or on the system font search path) [`draw_pins.py:14-16`].

## Side Effects
- WRITE: `tools/draw_pins.py:33` | pin-annotated JPEG (q88), one per shot | `<out_dir>/<basename(prefix)>_<zone_id>_pins.jpg`; `out_dir` = argv[2], default the folder of `<prefix>`
- `check_project.py` only reads (`<folder>/project.json` and the GLB); no writes, network or subprocesses.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_revise`
- Manual: `.venv\Scripts\python.exe tools\check_project.py output\<env_id>`
