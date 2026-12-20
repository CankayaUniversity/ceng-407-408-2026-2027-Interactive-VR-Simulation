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

import cv2
import numpy as np

import paths

from . import brush, colmap, colmapio, light, room
from .frames import choose
from .tools import Tools, VideoError, find, kill_all

FRAMES, STEPS = 300, 15000
STAGES = ("choosing frames", "finding the camera path", "building the room", "cleaning up", "making the scene")
VOICES = ("Picking the sharpest frame from every part of the walk.",
          "Working out where the phone was for every frame.",
          "Building the room from the frames. This is the long step.",
          "Straightening the room and giving it real size.",
          "Writing the scene and checking that Studio can open it.")
ENDS = (0.03, 0.30, 0.90, 0.96, 1.0)  # progress at the end of each step; the room takes most of the time
MISSING = "COLMAP and Brush are not installed. Run desktop-tools\\Get-VideoTools.ps1 first."


def _slug(text: str) -> str:
    text = unicodedata.normalize("NFKD", text.replace("ı", "i")).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", text).strip("-")[:40] or "room"


def topdown(xy: np.ndarray, path: Path, line: np.ndarray | None = None, size: int = 640) -> Path:
    """Picture of points seen from above (or from the thinnest direction); `line` is the walk drawn on top."""
    mid = np.median(xy, axis=0)
    span = max(float(np.percentile(np.abs(xy - mid), 98)), 1e-6)
    to_px = lambda p: ((p - mid) / span * (size * 0.45) + size / 2).astype(int)
    image = np.zeros((size, size), np.float32)
    px = to_px(xy)
    ok = (px >= 0).all(1) & (px < size).all(1)
    np.add.at(image, (px[ok, 1], px[ok, 0]), 1)
    image = cv2.GaussianBlur(image, (0, 0), 1.2)
    image = np.clip(image / max(float(np.percentile(image[image > 0], 99)) if image.any() else 1, 1e-6), 0, 1)
    picture = cv2.applyColorMap((image ** 0.6 * 255).astype(np.uint8), cv2.COLORMAP_VIRIDIS)
    if line is not None and len(line) > 1:
        cv2.polylines(picture, [to_px(line).reshape(-1, 1, 2)], False, (255, 255, 255), 2, cv2.LINE_AA)
    cv2.imwrite(str(path), picture, [cv2.IMWRITE_JPEG_QUALITY, 90])
    return path


def _sheet(frames: list[Path], path: Path) -> Path:
    """Six frames spread over the walk, three by two."""
    picks = [cv2.resize(cv2.imread(str(frames[round(i * (len(frames) - 1) / 5)])), (270, 480)) for i in range(6)]
    cv2.imwrite(str(path), np.vstack([np.hstack(picks[:3]), np.hstack(picks[3:])]), [cv2.IMWRITE_JPEG_QUALITY, 90])
    return path


def run(video: Path, title: str, send, tools: Tools | None = None, jobs_dir: Path | None = None,
        projects_dir: Path | None = None, steps: int = STEPS) -> int:
    """Exit code: 0 when a room was made (a result event was sent), 1 after an error event."""
    tools = tools or find()
    jobs_dir = jobs_dir or paths.engine_dir("jobs")
    projects_dir = projects_dir or paths.studio_projects()
    job_id = uuid.uuid4().hex[:12]
    title = title.strip()[:100] or "Captured room"
    send({"type": "started", "job_id": job_id, "mode": "video", "video": str(video), "t": round(time.time(), 2)})
    if not video.is_file():
        send({"type": "error", "message": f"Video not found: {video}"})
        return 1
    if tools is None:
        send({"type": "error", "message": MISSING})
        return 1

    last = [0.0]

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
        send({"type": "voice", "text": VOICES[n - 1]})

    def stage(n: int, picture: Path) -> None:
        seconds = round(time.monotonic() - began[0], 1)
        began[0] = time.monotonic()
        spent.append(seconds)
        progress(ENDS[n - 1])
        send({"type": "stage_shot", "stage": n, "name": STAGES[n - 1], "voice": "", "redo": False,
              "seconds": seconds, "path": str(picture)})

    try:
        begin(1)
        frames = choose(video, work / "frames", FRAMES)
        stage(1, _sheet(frames, shots / "1.jpg"))

        begin(2)
        found = colmap.run(tools, work / "frames", work / "colmap", lambda f: progress(ENDS[0] + (ENDS[1] - ENDS[0]) * f), log)
        points = colmapio.read_points(found["dataset"] / "sparse" / "points3D.bin")[1]
        _, centres = colmapio.centres(colmapio.read_images(found["dataset"] / "sparse" / "images.bin"))
        flat = np.linalg.svd(points - points.mean(0), full_matrices=False)[2][:2]  # the two widest directions
        stage(2, topdown(points @ flat.T, shots / "2.jpg", centres @ flat.T))

        begin(3)
        light.correct(found["dataset"], log)
        ply = brush.train(tools, found["dataset"], work / "brush", steps, lambda f: progress(ENDS[1] + (ENDS[2] - ENDS[1]) * f), log)
        images = sorted((found["dataset"] / "images").glob("*.jpg"))
        picture = shots / "3.jpg"
        shutil.copy(images[len(images) // 2], picture)
        stage(3, picture)

        begin(4)
        splats, info = room.clean(ply, found["dataset"] / "sparse", log)
        stage(4, topdown(np.stack([splats["x"], splats["z"]], 1), shots / "4.jpg"))

        begin(5)
        env_id = f"video-{_slug(title)}-{job_id[:6]}"
        made = room.write(splats, info, title, env_id, work / "project", images[len(images) // 2])
        final = projects_dir / env_id
        projects_dir.mkdir(parents=True, exist_ok=True)
        shutil.move(str(made), str(final))
        for part in ("frames", "colmap", "brush"):
            shutil.rmtree(work / part, ignore_errors=True)
        stage(5, final / "thumbnail.jpg")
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

    log("Times in seconds: " + ", ".join(f"{name} {s}" for name, s in zip(STAGES, spent)), "TIME")
    send({"type": "result", "env_id": env_id, "title": title, "mode": "video",
          "summary": f"A room captured from a video: {len(splats['x'])} splats.", "studio_dir": str(final),
          "preview_path": str(final / "thumbnail.jpg")})
    return 0
