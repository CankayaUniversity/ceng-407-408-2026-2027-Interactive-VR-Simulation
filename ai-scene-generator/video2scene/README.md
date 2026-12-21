# video2scene

## Overview
Local pipeline that builds a walkable Gaussian-splat room (`formatVersion` 2: `project.json` +
`assets/<sha256>.ply` + voxel collider `assets/<sha256>.glb`) from one phone walk-through video. Everything runs
on this computer; no video, frame or scene data leaves the machine. Entry point: `pipeline.run` (one call runs all
five steps and streams JSON events to `send`). Caller: `../web/engine.py` (`--mode video`).

## Interface
- `__init__.py`: package docstring; entry point is `pipeline.run`.
- `pipeline.py`:
  - `FRAMES = 400`, `STEPS = 15000`, `STAGES = ("choosing frames", "finding the camera path", "building the room", "cleaning up", "making the scene")`, `VOICES`, `ENDS = (0.03, 0.30, 0.90, 0.96, 1.0)`.
  - `run(video, title, send, tools=None, jobs_dir=None, projects_dir=None, steps=15000, finish=False, ask=None) -> int`: runs all five steps, emits `started` (with `finish`), `voice`, `log`, `progress`, `picture`, `stage_shot`, `stage_skip`, and `result` or `error` through `send`. Returns `0` when a room is written, `1` on error. With `finish` (engine flag `--finish`, only when Claude Code is signed in) the four Claude stages of `finish.py` run as stages 6-9 (`FINISH_ENDS`) on the room in the job folder, before it moves into Studio's projects folder.
  - Build-window pictures: `picture` events `{stage, path, caption}` (first frame at the start; live room previews during step 3) and `stage_shot` events with a `caption` (the fact after "Step n of 5 ·": `400 frames chosen`, `Camera path: 400 of 400 frames placed`, `Room built`, `Room cleaned up`, `Scene ready`). Studio shows the newest one with its caption. A preview is not a finished step, so it is a separate event.
- `frames.py`: `choose(video, out_dir, count=400) -> list[Path]`: looks at about 30 frames a second (`_scan`: sharpness and movement), divides the walk into `count` shares of equal movement plus some time (`_spread`), and writes the sharpest frame of each share as `f<nnnn>.jpg` (q95); raises `VideoError` if the video is unreadable or shorter than `_MIN_FRAMES = 30` frames. Equal time is not enough: in the test video the phone turned fast past a plain wall, a door, and a curtain, and three neighbouring pairs of frames shared nothing.
- `colmap.py`: `pairs(names, key_every=7)` (local offsets `_OFFSETS` plus all keyframe pairs); `run(tools, frames_dir, work, on_progress, log) -> dict` (`model`, `dataset`, `placed`, `total`) runs `feature_extractor` (single `OPENCV` camera, max size `1440`, `--SiftExtraction.max_num_features 6000`, up to 3 attempts on crash), `matches_importer` (guided matching), `view_graph_calibrator` (replaces the guessed focal length, 1.2 x width, by one estimated from the matches; a failure only logs a line), `global_mapper`, checks `placed / total >= 0.70`, and runs `image_undistorter` (COLMAP format, max size `1440`).
- `colmapio.py`: binary readers for COLMAP `images.bin`, `cameras.bin` and `points3D.bin`: `count_images`, `read_images`, `read_camera(path, id) -> (w, h, focal)`, `read_points`, `rotation(q)`, `centres(images)`.
- `finish.py`: "Finish with Claude". `run(splats, info, room, work, ask, begin, done, log, skip=None)`: Colour (red/blue gains, exposure, saturation on `f_dc`), Light (shadow lift, contrast, brightness on `f_dc`), Detail (up to 8 training points from picture positions, placed on the nearest surface, in `editor.hotspots`), Camera (start view and a 2-6 stop tour as zones). Claude sees only `shots.cloud` pictures, never the video, and answers one JSON object per stage; every number is range-checked. A bad answer skips its stage, a failed call (`ClaudeError`) skips the rest; each skipped stage sends `stage_skip`. Training point and tour texts are Turkish, `voice` lines English. `claude_ask(work)` is the real call (`claude -p`, subscription login, Read tool for the pictures); tests use `tests/fake_claude.py`.
- `shots.py`: the build-window pictures (numpy and OpenCV, JPEG, dark ground): `middle_frame(video, path)`, `sheet(frames, path)` (4x3 frames spread over the walk), `route(points, centres, path)` (top view: soft dots, accent-colour camera path, start marked), `camera(views, cameras_bin, ids, xyz)` (a wide-view placed camera, chosen once after step 2), `moved(cam, info)` (the same camera in the frame `room.clean` made), `cloud(splats, path, cam)` (the room in perspective from `cam`: each splat a round dot as wide as the splat in its own colour, blended by opacity with a weight that favours near dots, McGuire-Bavoil weighted blended transparency, drawn at 2x and shrunk; at most `BUDGET` dot pixels, strongest first, drawn a few million at a time; about 1.5 s for 1.2 M splats).
- `light.py`: `correct(dataset, log)`: solves an IRLS (`_IRLS_ROUNDS = 8`) sparse linear system over shared COLMAP 3D points (`track_length >= 4`, `error < 1.0`, capped at `70000`) for per-frame log-brightness gain (clamped to `[-0.7, 0.7]`) and rewrites `dataset/images/*.jpg` (q97) in place.
- `brush.py`: `train(tools, dataset, out_dir, steps, on_progress, log, on_preview=None) -> Path`: runs Brush (`--sh-degree 0 --max-splats 1200000 --max-resolution 1440 --export-every 2500`), tracks progress from `room_<iter>.ply` checkpoints, hands each in-between checkpoint to `on_preview(ply, step)` once its size has stopped changing (then deletes it; a failing preview only logs), deletes earlier checkpoints, and returns `room_<steps>.ply`.
- `room.py`: `PHONE = 1.5`, `HEIGHT = 2.6`, `EYE = 1.6`, `MAX_SPLATS = 1_500_000`; `clean(ply, sparse_dir, log) -> (splats, info)` takes up from the camera x axes (a phone is held with little roll), aligns via `splat2project.process`, and maps walk poses; `write(splats, info, title, env_id, out_dir, frame) -> Path` builds the 0.1 m voxel collider and start view from the tidy subset, writes the project, runs `self_check`, and saves `thumbnail.jpg` (800x500).
- `splat2project.py`: `SPLAT_FIELDS`, `MAX_TRIANGLES = 200_000`, `MIN_ALPHA = 0.005`, `read_ply`, `write_ply`, `NO_FLOOR`, `find_floor`, `yaw_from_walls`, `align`, `process`, `voxel_collider`, `write_glb`, `start_camera`, `sha256`, `write_project`, `self_check`. Converts raw Brush PLY to right-handed Y-up metres with floor at `y = 0` and writes `formatVersion: 2` `project.json`, `<sha256>.ply`, `<sha256>.glb`, and `conversion.json`.
- `tools.py`: `VideoError`, `Tools(colmap, brush, colmap_plugins="")`, `last_line(log_path)`, `find() -> Tools | None`, `run(cmd, log_path, env=None, tick=None, every=5.0) -> int`, `kill_all()`.
- External tools: COLMAP 4.2.1 no-CUDA build (`colmap-x64-windows-nocuda.zip`, `colmap/bin/colmap.exe`, plus `colmap/plugins` when present) and Brush 0.3.0 (`brush-app-x86_64-pc-windows-msvc.zip`, `brush/brush_app.exe`), installed by `../../desktop-tools/Get-VideoTools.ps1`. `tools.find()` looks under `paths.tools_dir()` (`<workspace>/tools` when a workspace is active, else `<repo_parent>/.tools`, matching `$ToolsDir` in `desktop-tools/Workspace.ps1`) and returns `None` if either executable is missing [`tools.py:43-55`, `paths.py:92-95`].

## Invariants
- Only `pipeline.run` sends events (`started`, `voice`, `log`, `progress`, `picture`, `stage_shot`, `result`, `error`) through `send`; sub-modules receive `on_progress`/`log` callbacks or return values [`pipeline.py:67-161`].
- Each of the five steps sends one `voice` event at its start (`begin(n)`) and one `stage_shot` event (`voice=""`, `redo=False`, `caption`) at its end (`stage(n, picture, caption)`) [`pipeline.py:92-103,106-145`].
- Every external child process runs through `tools.run`, which registers each `Popen` in `_PROCS`, kills its process tree (`taskkill /PID ... /T /F` on Windows) on exception, and is cleaned up by `tools.kill_all()` in `pipeline.run`'s `finally` block so cancelling kills all child processes [`tools.py:39,60-126`, `pipeline.py:153-154`].
- Every splat (up to `MAX_SPLATS = 1_500_000`) is kept for drawing; the tidy subset (`info["tidy_mask"]`, inside the padded 0.5th..99.5th percentile box and height `-0.3 .. 1.25 * HEIGHT`) feeds only the voxel collider and start view, because cropping far splats behind walls costs about 5 dB [`room.py`, `splat2project.py` `process`].
- Size comes from the phone, not from the ceiling (a video hardly shows it): the median camera height above the floor is `PHONE = 1.5` m. `find_floor` takes the lowest level below the phone that flat splats cover widely (a bed or a desk can be wider than the floor) and corrects up with the plane of that floor. No such level, or more than 20 % of the splats under it: `VideoError(NO_FLOOR)` [`splat2project.py` `find_floor`, `align`, `process`].
- Walls stand along X and Z (the collider is made of axis-aligned voxels): `yaw_from_walls` weights splats with alpha alone and looks at the middle of the room, because big soft splats outside would drown the walls.
- Coordinates: right-handed, Y up, metres, floor at `y = 0`; the Studio app mirrors X for both PLY and GLB [`splat2project.py:3`].
- Project layout: `formatVersion == 2`, `modelFile = "assets/<glb_sha>.glb"` (`< 200_000` triangles), `splatFile = "assets/<ply_sha>.ply"`, SHA-256 hex matching both file stems and `modelSha256` / `splatSha256`, checked by `splat2project.self_check` before moving to Studio Projects [`splat2project.py` `write_project`, `self_check`].
- `colmap.run` requires `placed / total >= 0.70` and retries `feature_extractor` up to 3 times [`colmap.py:61-67,118-121`].
- `pipeline.run` removes any leftover `jobs/video-*` folders at start; on success it deletes `frames/`, `colmap/`, `brush/` inside `work`; on failure all `work` files stay until the next video build [`pipeline.py:86-88,143-152`].

## Side Effects
File-system reads and writes (`<jobs>` = `paths.engine_dir("jobs")`, `<work> = <jobs>/video-<job_id>`, `<projects>` = `paths.studio_projects()`, `<tools>` = `paths.tools_dir()`):
- READ: `video2scene/tools.py:45-55` | checks `colmap/bin/colmap.exe`, `colmap/plugins/`, and `brush/brush_app.exe` under `<tools>`
- READ: `video2scene/frames.py` (`_scan`, `choose`) | reads input `video` frames via `cv2.VideoCapture`
- DELETE: `video2scene/pipeline.py:86-88` | `rmtree` of any prior `<jobs>/video-*` folders
- WRITE: `video2scene/pipeline.py:89` | mkdir | `<work>/shots/`
- WRITE: `video2scene/frames.py` (`choose`) | mkdir and JPEG frames (q95) | `<work>/frames/f<nnnn>.jpg`
- WRITE: `video2scene/pipeline.py:109` | first frame `0.jpg`, 12-frame contact sheet `1.jpg` (q90) | `<work>/shots/`
- WRITE: `video2scene/colmap.py:43,51,71,74,90,98,125,127` | COLMAP database, match pairs, sparse model, undistorted dataset, logs | `<work>/colmap/` (`db.db`, `pairs.txt`, `sparse/`, `dataset/`, `*.log`)
- WRITE: `video2scene/pipeline.py:116` | top view with camera path JPEG (q90) | `<work>/shots/2.jpg`
- WRITE: `video2scene/light.py:178` | rewrites undistorted frames (q97) in place | `<work>/colmap/dataset/images/*.jpg`
- WRITE: `video2scene/brush.py:16-17,45` and DELETE `:53-55` | Brush log and `room_<iter>.ply` checkpoints (non-final checkpoints deleted) | `<work>/brush/`
- WRITE: `video2scene/pipeline.py` | room pictures from the splat centres (live previews `live-<step>.jpg`, `3.jpg`) | `<work>/shots/`
- WRITE: `video2scene/pipeline.py` | cleaned-room picture JPEG (q90) | `<work>/shots/4.jpg`
- WRITE: `video2scene/room.py` (`write`) and `video2scene/splat2project.py:421-443` | `project.json`, `conversion.json`, `assets/<ply_sha>.ply`, `assets/<glb_sha>.glb`, `thumbnail.jpg` (800x500 q90) | `<work>/project/`
- WRITE: `video2scene/pipeline.py:142` | `shutil.move` of finished project | `<projects>/<env_id>/` (`env_id = video-<slug>-<6hex>`)
- DELETE: `video2scene/pipeline.py:143-144` | `rmtree` on success | `<work>/frames/`, `<work>/colmap/`, `<work>/brush/`

Other side effects:
- Subprocesses: `tools.run` launches `colmap.exe` (`feature_extractor`, `matches_importer`, `global_mapper`, `image_undistorter` with `QT_PLUGIN_PATH` when `colmap/plugins` exists [`colmap.py:44`]) and `brush_app.exe` (`CREATE_NO_WINDOW` on Windows [`tools.py:59`]).
- No network requests, no module singletons other than `_PROCS` / `_LOCK` in `tools.py`.

## Verification
- Run (from `ai-scene-generator`): `.venv\Scripts\python.exe -m unittest -v tests.test_video_frames tests.test_video_tools tests.test_video_colmap tests.test_video_light tests.test_video_brush tests.test_video_room tests.test_video_pipeline tests.test_video_shots`
- Tests use synthetic videos and `tests/fake_video_tools.py` in place of real COLMAP and Brush binaries.
