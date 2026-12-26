"""One call builds a room from a phone video: frames, camera path, light, Brush, clean-up, project.

Sends the events Studio already reads from a photo job (started, log, progress, stage_shot, result, error) through
`send`. Five steps, one stage_shot each: choosing frames, finding the camera path, building the room, cleaning up,
making the scene. Frames and camera files are deleted when the room is ready; after a failure they stay in the job
folder until the next video build.
"""
from __future__ import annotations

import re
import shutil
import time
import traceback
import unicodedata
import uuid
from pathlib import Path

import numpy as np

import paths

from . import brush, colmap, colmapio, finish as finish_, light, room
from . import shots as shots_
from .splat2project import read_ply
from .frames import MOST, choose
from .tools import PathError, Tools, VideoError, find, kill_all

STEPS = 15000
STAGES = ("choosing frames", "finding the camera path", "building the room", "cleaning up", "making the scene")
VOICES = ("Picking the sharpest frame from every part of the walk.",
          "Working out where the phone was for every frame.",
          "Building the room from the frames. This is the long step.",
          "Straightening the room and giving it real size.",
          "Writing the scene and checking that Studio can open it.")
ENDS = (0.03, 0.30, 0.90, 0.96, 1.0)  # progress at the end of each step; the room takes most of the time
FINISH_ENDS = (0.03, 0.27, 0.80, 0.86, 0.90, 0.93, 0.96, 0.98, 1.0)  # the same with Claude's four stages after the room
MISSING = "COLMAP and Brush are not installed. Run desktop-tools\\Get-VideoTools.ps1 first."


def _slug(text: str) -> str:
    text = unicodedata.normalize("NFKD", text.replace("ı", "i")).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", text).strip("-")[:40] or "room"


def run(video: Path, title: str, send, tools: Tools | None = None, jobs_dir: Path | None = None,
        projects_dir: Path | None = None, steps: int = STEPS, finish: bool = False, ask=None) -> int:
    """Exit code: 0 when a room was made (a result event was sent), 1 after an error event.

    `finish`: after the room is made, Claude judges pictures of it (finish.py) and sets colour, light, training points and
    the camera; `ask` is how it is asked (default: Claude Code with the user's login). The room never fails because of it."""
    tools = tools or find()
    jobs_dir = jobs_dir or paths.engine_dir("jobs")
    projects_dir = projects_dir or paths.studio_projects()
    job_id = uuid.uuid4().hex[:12]
    title = title.strip()[:100] or "Captured room"
    send({"type": "started", "job_id": job_id, "mode": "video", "video": str(video), "finish": finish, "t": round(time.time(), 2)})
    if not video.is_file():
        send({"type": "error", "message": f"Video not found: {video}"})
        return 1
    if tools is None:
        send({"type": "error", "message": MISSING})
        return 1

    last = [0.0]
    ends, names = (FINISH_ENDS, STAGES + finish_.NAMES) if finish else (ENDS, STAGES)

    def progress(value: float) -> None:
        if value >= last[0] + 0.002:
            last[0] = min(value, 1.0)
            send({"type": "progress", "value": round(last[0], 3)})

    def log(text: str, tag: str = "VIDEO") -> None:
        send({"type": "log", "tag": tag, "text": text})

    work = jobs_dir / f"video-{job_id}"
    for old in jobs_dir.glob("video-*"):  # what a failed build left behind
        shutil.rmtree(old, ignore_errors=True)
    shots = work / "shots"
    shots.mkdir(parents=True)
    spent, began = [], [time.monotonic()]

    def begin(n: int) -> None:
        send({"type": "voice", "text": (VOICES + finish_.VOICES)[n - 1]})

    def picture(n: int, path: Path | None, caption: str = "") -> None:
        """A picture for the build window that is not the end of a step; `caption` is the fact after "Step n of 5 ·"."""
        if path:
            send({"type": "picture", "stage": n, "path": str(path), "caption": caption})

    def skip(n: int) -> None:
        began[0] = time.monotonic()
        spent.append("skipped")
        send({"type": "stage_skip", "stage": n, "name": names[n - 1]})

    def stage(n: int, picture: Path, caption: str = "", voice: str = "") -> None:
        seconds = round(time.monotonic() - began[0], 1)
        began[0] = time.monotonic()
        spent.append(seconds)
        progress(ends[n - 1])
        send({"type": "stage_shot", "stage": n, "name": names[n - 1], "voice": voice, "redo": False,
              "seconds": seconds, "path": str(picture), "caption": caption})

    try:
        for count in (None, MOST):  # a broken path gets a second try with every frame that fits, without asking anyone
            frames = []
            try:
                begin(1)
                picture(1, shots_.middle_frame(video, shots / "0.jpg"))
                frames = choose(video, work / "frames", count)
                stage(1, shots_.sheet(frames, shots / "1.jpg"), f"{len(frames)} frames chosen")

                begin(2)
                found = colmap.run(tools, work / "frames", work / "colmap", lambda f: progress(ends[0] + (ends[1] - ends[0]) * f), log,
                                   part=len(frames) > 0.9 * MOST or count is not None)
                ids, points = colmapio.read_points(found["dataset"] / "sparse" / "points3D.bin")[:2]
                views = colmapio.read_images(found["dataset"] / "sparse" / "images.bin")
                centres = colmapio.centres(views)[1]
                flat = np.linalg.svd(points - points.mean(0), full_matrices=False)[2][:2]  # the two widest directions
                stage(2, shots_.route(points @ flat.T, centres @ flat.T, shots / "2.jpg"),
                      f"Camera path: {found['placed']} of {found['total']} frames placed")

                begin(3)
                light.correct(found["dataset"], log)
                view = shots_.camera(views, found["dataset"] / "sparse" / "cameras.bin", ids, points)  # one viewpoint for every room picture
                live = lambda ply, step: picture(3, shots_.cloud(read_ply(ply), shots / f"live-{step}.jpg", view),
                                                 f"Room preview, {step:,} of {steps:,} steps")
                ply = brush.train(tools, found["dataset"], work / "brush", steps, lambda f: progress(ends[1] + (ends[2] - ends[1]) * f), log, live)
                images = sorted((found["dataset"] / "images").glob("*.jpg"))
                stage(3, shots_.cloud(read_ply(ply), shots / "3.jpg", view), "Room built")

                begin(4)
                splats, info = room.clean(ply, found["dataset"] / "sparse", log)
                stage(4, shots_.cloud(splats, shots / "4.jpg", shots_.moved(view, info)), "Room cleaned up")
                break
            except PathError as exc:
                if count or len(frames) > 0.9 * MOST:
                    raise
                log(f"{exc} Trying again with more frames of the same video.")
                del spent[:]
                for part in ("frames", "colmap", "brush"):
                    shutil.rmtree(work / part, ignore_errors=True)

        begin(5)
        env_id = f"video-{_slug(title)}-{job_id[:6]}"
        made = room.write(splats, info, title, env_id, work / "project", images[len(images) // 2])
        for part in ("frames", "colmap", "brush"):
            shutil.rmtree(work / part, ignore_errors=True)
        stage(5, Path(shutil.copy(made / "thumbnail.jpg", shots / "5.jpg")), "Scene ready")  # the room folder moves below
        if finish:  # in the job folder, so Studio never lists a half-finished room
            finish_.run(splats, info, made, work / "claude", ask or finish_.claude_ask(work / "claude"), begin,
                        lambda n, shot, caption, voice: stage(n, shot, caption, voice), log, skip)
        final = projects_dir / env_id
        projects_dir.mkdir(parents=True, exist_ok=True)
        shutil.move(str(made), str(final))
    except VideoError as exc:
        log(f"The files stay in {work} until the next video build.", "ERROR")
        send({"type": "error", "message": str(exc)})
        return 1
    except Exception as exc:  # noqa: BLE001  (anything else is a bug: show it, keep the files)
        traceback.print_exc()
        log(f"The files stay in {work} until the next video build.", "ERROR")
        send({"type": "error", "message": f"The room could not be built: {str(exc) or type(exc).__name__}"})
        return 1
    finally:
        kill_all()

    log("Times in seconds: " + ", ".join(f"{name} {s}" for name, s in zip(names, spent)), "TIME")
    send({"type": "result", "env_id": env_id, "title": title, "mode": "video",
          "summary": f"A room captured from a video: {len(splats['x'])} splats.", "studio_dir": str(final),
          "preview_path": str(final / "thumbnail.jpg")})
    return 0
