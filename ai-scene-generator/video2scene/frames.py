"""Frame selection from a walk-through phone video.

Frames are spread by how far the picture moves, not by time: people turn fast past plain walls and doors, and two
neighbouring frames that show different things break the camera path there. Each share of the walk gives its sharpest frame.
"""
from __future__ import annotations

from pathlib import Path

import cv2
import numpy as np

from .tools import VideoError

_MIN_FRAMES = 30
_FEWEST, MOST = 400, 1200  # how many frames a video gives; more do not fit in the camera search on a 16 GB computer
_SHARE = 0.13  # picture widths the view may move between two frames; at 0.39 the path of a real 3-minute walk broke
_BAD_VIDEO = (
    "This video could not be read. Use an MP4 or MOV from the phone's normal camera mode "
    "(not HEVC or HDR video), 30 to 120 seconds long."
)


def _gray(frame: np.ndarray, width: int) -> np.ndarray:
    h, w = frame.shape[:2]
    small = cv2.resize(frame, (width, max(1, round(h * width / w))), interpolation=cv2.INTER_AREA)
    return cv2.cvtColor(small, cv2.COLOR_BGR2GRAY) if small.ndim == 3 else small


def _sharpness(frame: np.ndarray) -> float:
    return float(cv2.Laplacian(_gray(frame, 480), cv2.CV_64F).var())


def _scan(cap: cv2.VideoCapture) -> tuple[list[int], list[float], list[float], int]:
    """(frame numbers, sharpness, movement since the frame before in picture widths) of about 30 frames a second, and the total."""
    step = max(1, round((cap.get(cv2.CAP_PROP_FPS) or 30) / 30))
    numbers, sharp, moved, total, before = [], [], [], 0, None
    while cap.grab():
        if total % step == 0:
            ok, frame = cap.retrieve()
            if not ok:
                break
            gray = _gray(frame, 480)
            tiny = _gray(gray, 120).astype(np.float32)
            h, w = tiny.shape
            x, y = (0, 0) if before is None else cv2.phaseCorrelate(before, tiny, cv2.createHanningWindow((w, h), cv2.CV_32F))[0]
            numbers.append(total)
            sharp.append(float(cv2.Laplacian(gray, cv2.CV_64F).var()))
            moved.append(abs(x) / w + abs(y) / h)
            before = tiny
        total += 1
    return numbers, sharp, moved, total


def _spread(sharp: list[float], moved: list[float], count: int) -> list[int]:
    """Positions of up to `count` frames: equal shares of movement plus some time, and of each share the sharpest frame."""
    if len(sharp) <= count:
        return list(range(len(sharp)))
    way = np.cumsum(np.asarray(moved) + 0.5 * np.mean(moved) + 1e-6)
    share = np.minimum((way / way[-1] * count).astype(int), count - 1)
    return [int(k[np.argmax(np.asarray(sharp)[k])]) for k in np.split(np.arange(len(share)), np.flatnonzero(np.diff(share)) + 1)]


def needed(moved: list[float]) -> int:
    """How many frames this walk needs: long or fast videos need more, or neighbouring frames share too little."""
    return int(np.clip(np.ceil(np.sum(moved) / _SHARE), _FEWEST, MOST))


def choose(video: Path, out_dir: Path, count: int | None = None) -> list[Path]:
    """Write up to `count` frames (default: as many as the walk needs) of `video` to `out_dir` as f0000.jpg, f0001.jpg, ..."""
    cap = cv2.VideoCapture(str(video))
    numbers, sharp, moved, total = _scan(cap)
    cap.release()
    if total < _MIN_FRAMES:
        raise VideoError(_BAD_VIDEO)
    wanted = {numbers[k] for k in _spread(sharp, moved, count or needed(moved))}

    out_dir.mkdir(parents=True, exist_ok=True)
    written: list[Path] = []
    cap = cv2.VideoCapture(str(video))
    for number in range(max(wanted) + 1):
        if cap.grab() and number in wanted:
            path = out_dir / f"f{len(written):04d}.jpg"
            cv2.imwrite(str(path), cap.retrieve()[1], [cv2.IMWRITE_JPEG_QUALITY, 95])
            written.append(path)
    cap.release()
    return written
