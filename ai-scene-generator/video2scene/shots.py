"""The pictures Studio shows while a room is built from a video. numpy and OpenCV only, JPEG files, no GPU.

Dark ground that suits both app themes; the walk is drawn in the app's accent colour (BGR below).
"""
from __future__ import annotations

from pathlib import Path

import cv2
import numpy as np

from . import colmapio

W, H = 960, 600
GROUND = (24, 20, 18)       # BGR, dark blue-grey
ACCENT = (163, 181, 47)     # StudioTheme.DarkAccent
MAX_DOT = 16                # widest dot in pixels, drawn at twice the picture size
BUDGET = 40_000_000         # most dot pixels one picture draws (a real room needs about 27 M); the strongest dots go first
SH0 = 0.28209479177387814   # spherical-harmonic constant: colour = 0.5 + SH0 * f_dc


def _save(image: np.ndarray, path: Path) -> Path:
    cv2.imwrite(str(path), image, [cv2.IMWRITE_JPEG_QUALITY, 90])
    return path


def middle_frame(video: Path, path: Path) -> Path | None:
    """One frame from the middle of the video, or None when it cannot be read."""
    cap = cv2.VideoCapture(str(video))
    try:
        cap.set(cv2.CAP_PROP_POS_FRAMES, max(0, int(cap.get(cv2.CAP_PROP_FRAME_COUNT)) // 2))
        ok, frame = cap.read()
    finally:
        cap.release()
    return _save(frame, path) if ok else None


def sheet(frames: list[Path], path: Path, cols: int = 4, rows: int = 3) -> Path:
    """`cols` x `rows` frames spread evenly over the walk."""
    n = cols * rows
    picks = [cv2.imread(str(frames[round(i * (len(frames) - 1) / max(n - 1, 1))])) for i in range(n)]
    h0, w0 = picks[0].shape[:2]
    tile = (240, round(240 * h0 / w0)) if w0 >= h0 else (round(240 * w0 / h0), 240)
    picks = [cv2.resize(p, tile, interpolation=cv2.INTER_AREA) for p in picks]
    return _save(np.vstack([np.hstack(picks[r * cols:(r + 1) * cols]) for r in range(rows)]), path)


def route(points: np.ndarray, centres: np.ndarray, path: Path) -> Path:
    """Top view: sparse points as soft dots, the camera path as an accent line, the start marked. 2-D inputs."""
    lo = np.minimum(np.percentile(points, 5, axis=0), centres.min(0))  # stray points far outside must not shrink the room
    hi = np.maximum(np.percentile(points, 95, axis=0), centres.max(0))
    scale = min((W - 160) / max(hi[0] - lo[0], 1e-9), (H - 120) / max(hi[1] - lo[1], 1e-9))
    to_px = lambda p: ((p - (lo + hi) / 2) * scale + [W / 2, H / 2])
    heat = np.zeros((H, W), np.float32)
    px = to_px(points).astype(int)
    ok = (px >= 0).all(1) & (px < [W, H]).all(1)
    np.add.at(heat, (px[ok, 1], px[ok, 0]), 1)
    heat = cv2.GaussianBlur(heat, (0, 0), 1.3)
    heat = np.clip(heat / max(float(np.percentile(heat[heat > 0], 99)) if heat.any() else 1, 1e-6), 0, 1) ** 0.7
    image = (np.array(GROUND, np.float32) + heat[..., None] * (np.array((235, 225, 215), np.float32) - GROUND)).astype(np.uint8)
    if len(centres) > 1:
        line = np.round(to_px(centres) * 16).astype(np.int32)  # fixed-point for smooth lines
        cv2.polylines(image, [line.reshape(-1, 1, 2)], False, ACCENT, 3, cv2.LINE_AA, shift=4)
    if len(centres):
        start = tuple(int(v) for v in to_px(centres[:1])[0])
        cv2.circle(image, start, 9, GROUND, -1, cv2.LINE_AA)
        cv2.circle(image, start, 9, ACCENT, 3, cv2.LINE_AA)
    return _save(image, path)


def camera(views: dict, cameras_bin: Path, ids: np.ndarray, xyz: np.ndarray) -> dict:
    """A placed camera with a wide view of the room: of the cameras that see most sparse points, the one that sees them farthest."""
    seen = {k: v["pid"][v["pid"] >= 0] for k, v in views.items()}
    top = sorted(seen, key=lambda k: -len(seen[k]))[:max(1, len(seen) // 10)]
    where = {int(i): n for n, i in enumerate(ids)}

    def depth(k):
        rot, t = colmapio.rotation(views[k]["q"]), views[k]["t"]
        own = [where[int(i)] for i in seen[k] if int(i) in where]
        return float(np.median((xyz[own] @ rot.T + t)[:, 2])) if own else 0.0

    best = views[max(top, key=depth)]
    w, h, f = colmapio.read_camera(cameras_bin, best["camera"])
    return {"R": colmapio.rotation(best["q"]), "t": best["t"], "f": f, "w": w, "h": h}


def moved(cam: dict, info: dict) -> dict:
    """The same camera in the frame `room.clean` made (world X' = scale * (R X + t))."""
    r, t = np.array(info["R"]), np.array(info["t"])
    rot = cam["R"] @ r.T
    return {**cam, "R": rot, "t": info["scale"] * (cam["t"] - rot @ t)}


def cloud(splats: dict, path: Path, cam: dict) -> Path:
    """The room seen from `cam`: every splat a soft round dot as wide as the splat, in its own colour, blended by its
    opacity with a weight that favours near dots (McGuire and Bavoil's weighted blended transparency, so no sorting),
    drawn at twice the size and shrunk. About 1 s for a 1.2 M splat room."""
    xyz = np.stack([splats["x"], splats["y"], splats["z"]], 1).astype(np.float64) @ cam["R"].T + cam["t"]
    ahead = np.flatnonzero(xyz[:, 2] > 1e-3)
    xyz = xyz[ahead]
    alpha = np.clip(2 / (1 + np.exp(-splats["opacity"][ahead].astype(np.float64))), 0, 0.99)  # doubled: most Brush splats are faint
    fit = min(W / cam["w"], H / cam["h"])  # the picture has the shape of the camera's, at most W x H
    width, height, up = round(cam["w"] * fit), round(cam["h"] * fit), 2 * fit
    wide = np.exp(np.mean([splats[f"scale_{i}"][ahead] for i in range(3)], axis=0))  # a splat's size, in the units of xyz
    size = np.clip(np.round(2 * cam["f"] * up * wide / xyz[:, 2]), 1, MAX_DOT).astype(np.int32)
    keep = np.argsort(-(alpha * size ** 2))
    keep = keep[np.cumsum(size[keep].astype(np.int64) ** 2) <= BUDGET]
    xyz, alpha, size = xyz[keep], alpha[keep], size[keep]
    bgr = np.clip(0.5 + SH0 * np.stack([splats[f"f_dc_{i}"][ahead][keep] for i in range(3)], 1), 0, 1)[:, ::-1]
    z = xyz[:, 2]
    weight = alpha * np.clip(10 / (1e-5 + (z / 5) ** 2 + (z / 200) ** 6), 1e-2, 3e3)
    sums = (weight, np.log1p(-alpha), *(weight * bgr[:, k] for k in range(3)))  # weight, log of the light let through, colour
    w2, h2 = width * 2, height * 2
    corner = ((xyz[:, :2] / z[:, None] * cam["f"] + [cam["w"] / 2, cam["h"] / 2]) * up).astype(np.int32) - size[:, None] // 2
    acc = np.zeros((5, w2 * h2))
    held: list[tuple[np.ndarray, np.ndarray]] = []  # (pixel, splat) pairs, added up a few million at a time

    def add_up() -> None:
        pixel, who = np.concatenate([h[0] for h in held]), np.concatenate([h[1] for h in held])
        for row, values in enumerate(sums):
            acc[row] += np.bincount(pixel, values[who], w2 * h2)
        held.clear()

    for d in range(1, MAX_DOT + 1):
        at = np.flatnonzero(size == d).astype(np.int32)
        if not len(at):
            continue
        c = (d - 1) / 2
        dx, dy = (np.array(v, np.int32) for v in zip(*[(i, j) for i in range(d) for j in range(d)
                                                       if d <= 2 or (i - c) ** 2 + (j - c) ** 2 <= (d / 2) ** 2]))  # round dots
        for part in np.array_split(at, len(at) * len(dx) // 4_000_000 + 1):  # a few million dot pixels at a time
            x, y = (corner[part, 0][:, None] + dx).ravel(), (corner[part, 1][:, None] + dy).ravel()
            ok = (x >= 0) & (y >= 0) & (x < w2) & (y < h2)
            held.append(((y * w2 + x)[ok], np.repeat(part, len(dx))[ok]))
            if sum(len(h[0]) for h in held) >= 4_000_000:
                add_up()
    if held:
        add_up()
    covered = 1 - np.exp(acc[1])
    image = acc[2:] / np.maximum(acc[0], 1e-12) * covered + np.array(GROUND, np.float64)[:, None] / 255 * (1 - covered)
    image = np.clip(image.T.reshape(h2, w2, 3) * 255, 0, 255).astype(np.uint8)
    return _save(cv2.resize(image, (width, height), interpolation=cv2.INTER_AREA), path)
