"""Frame selection from a walk-through phone video.

Reads the video sequentially, splits the frame stream into equal consecutive segments, and saves the sharpest frame
from each segment so the resulting image set spans the whole walk evenly.
"""
from __future__ import annotations

from pathlib import Path

import cv2
import numpy as np

from .tools import VideoError

_MIN_FRAMES = 30
_BAD_VIDEO = (
    "This video could not be read. Use an MP4 or MOV from the phone's normal camera mode "
    "(not HEVC or HDR video), 30 to 120 seconds long."
)


def _sharpness(frame: np.ndarray) -> float:
    h, w = frame.shape[:2]
    gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
    small = cv2.resize(gray, (480, max(1, round(h * 480 / w))))
    return float(cv2.Laplacian(small, cv2.CV_64F).var())


def _count_frames(video: Path) -> int:
    cap = cv2.VideoCapture(str(video))
    if not cap.isOpened():
        raise VideoError(_BAD_VIDEO)
    try:
        n = 0
        while cap.read()[0]:
            n += 1
        return n
    finally:
        cap.release()


def _select(cap: cv2.VideoCapture, out_dir: Path, count: int, total: int) -> tuple[list[Path], int, bool]:
    written: list[Path] = []
    idx = 0

    if total <= count:
        while True:
            ok, frame = cap.read()
            if not ok:
                return written, idx, False
            if idx >= total:
                idx += 1
                while cap.read()[0]:
                    idx += 1
                return written, idx, True
            path = out_dir / f"f{idx:04d}.jpg"
            cv2.imwrite(str(path), frame, [cv2.IMWRITE_JPEG_QUALITY, 95])
            written.append(path)
            idx += 1

    seg = 0
    seg_end = ((seg + 1) * total) // count
    best_score = -1.0
    best_frame: np.ndarray | None = None

    while True:
        ok, frame = cap.read()
        if not ok:
            break
        if idx >= total:
            best_frame = None
            idx += 1
            while cap.read()[0]:
                idx += 1
            return written, idx, True
        score = _sharpness(frame)
        if best_frame is None or score > best_score:
            best_score = score
            best_frame = frame
        idx += 1
        if idx == seg_end:
            path = out_dir / f"f{len(written):04d}.jpg"
            cv2.imwrite(str(path), best_frame, [cv2.IMWRITE_JPEG_QUALITY, 95])
            written.append(path)
            best_frame = None
            best_score = -1.0
            seg += 1
            seg_end = ((seg + 1) * total) // count

    if best_frame is not None:
        path = out_dir / f"f{len(written):04d}.jpg"
        cv2.imwrite(str(path), best_frame, [cv2.IMWRITE_JPEG_QUALITY, 95])
        written.append(path)

    needs_recount = len(written) < min(count, idx)
    return written, idx, needs_recount


def choose(video: Path, out_dir: Path, count: int = 300) -> list[Path]:
    """Pick up to `count` evenly spaced sharpest frames from `video` into `out_dir`."""
    cap = cv2.VideoCapture(str(video))
    if not cap.isOpened():
        raise VideoError(_BAD_VIDEO)

    out_dir.mkdir(parents=True, exist_ok=True)
    reported = int(round(cap.get(cv2.CAP_PROP_FRAME_COUNT) or 0))
    if reported <= 0:
        cap.release()
        total = _count_frames(video)
        if total < _MIN_FRAMES:
            raise VideoError(_BAD_VIDEO)
        cap = cv2.VideoCapture(str(video))
        if not cap.isOpened():
            raise VideoError(_BAD_VIDEO)
    else:
        total = reported

    try:
        written, actual, needs_recount = _select(cap, out_dir, count, total)
    finally:
        cap.release()

    if needs_recount:
        for p in written:
            p.unlink(missing_ok=True)
        if actual < _MIN_FRAMES:
            raise VideoError(_BAD_VIDEO)
        cap = cv2.VideoCapture(str(video))
        if not cap.isOpened():
            raise VideoError(_BAD_VIDEO)
        try:
            written, actual, _ = _select(cap, out_dir, count, actual)
        finally:
            cap.release()

    if actual < _MIN_FRAMES:
        for p in written:
            p.unlink(missing_ok=True)
        raise VideoError(_BAD_VIDEO)

    return written
