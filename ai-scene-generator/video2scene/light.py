"""Per-frame exposure equalization using shared COLMAP 3D point observations.

Phone auto-exposure and auto white balance shift brightness and colour across frames, causing blotchy walls in Gaussian
splats. Solves a robust IRLS least squares system for one log-gain per frame and colour, and rewrites the undistorted
images in place.
"""
from __future__ import annotations

from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import cv2
import numpy as np
from scipy.sparse import coo_matrix, diags

from . import colmapio

_MAX_POINTS = 70000
_MIN_FRAME_SAMPLES = 20
_IRLS_ROUNDS = 8
_SMOOTH_WEIGHT = 20.0
_PRIOR_WEIGHT = 3.0
_WORKERS = 6  # frames at a time; each needs about 60 MB


def _srgb_lut() -> np.ndarray:
    u = np.arange(256, dtype=np.float64) / 255.0
    return np.where(u <= 0.04045, u / 12.92, ((u + 0.055) / 1.055) ** 2.4).astype(np.float32)


def _linear_to_srgb(v: np.ndarray) -> np.ndarray:
    return np.where(v <= 0.0031308, v * 12.92, 1.055 * np.power(np.maximum(v, 1e-9), 1.0 / 2.4) - 0.055)


def _solve_gains(pt_idx: np.ndarray, frame_idx: np.ndarray, obs_log: np.ndarray, n_pts: int,
                 n_frames: int) -> np.ndarray:
    """Robust least squares of obs = gain[frame] + colour[point]. The point colours are eliminated first (each is a
    weighted mean), so only a small dense system over the frames is left."""
    prior = _PRIOR_WEIGHT * np.eye(n_frames)
    if n_frames > 2:
        bend = np.diff(np.eye(n_frames), 2, axis=0)
        prior += _SMOOTH_WEIGHT * bend.T @ bend

    w = np.ones(len(obs_log))
    g = np.zeros(n_frames)
    for round_idx in range(_IRLS_ROUNDS + 1):
        per_point = np.bincount(pt_idx, w, n_pts)
        W = coo_matrix((w, (frame_idx, pt_idx)), shape=(n_frames, n_pts)).tocsr()
        colour = np.bincount(pt_idx, w * obs_log, n_pts) / per_point
        left = np.diag(np.bincount(frame_idx, w, n_frames)) - (W @ diags(1.0 / per_point) @ W.T).toarray() + prior
        g = np.linalg.solve(left, np.bincount(frame_idx, w * obs_log, n_frames) - W @ colour)
        if round_idx == _IRLS_ROUNDS:
            break
        colour = np.bincount(pt_idx, w * (obs_log - g[frame_idx]), n_pts) / per_point
        res = np.abs(g[frame_idx] + colour[pt_idx] - obs_log)
        s = max(1e-6, 1.4826 * float(np.median(res)))
        w = np.minimum(1.0, 1.5 * s / np.maximum(res, 1e-12))
    return g


def correct(dataset: Path, log) -> None:
    """Estimate per-frame log gains for red, green and blue and rewrite `dataset/images/*.jpg` in place."""
    sparse = dataset / "sparse"
    images = colmapio.read_images(sparse / "images.bin")
    ids, _xyz, err, tl = colmapio.read_points(sparse / "points3D.bin")

    good_ids = ids[(tl >= 4) & (err < 1.0)]
    if len(good_ids) > _MAX_POINTS:
        good_ids = np.random.default_rng(0).choice(good_ids, _MAX_POINTS, replace=False)
    pid2row = {int(pid): idx for idx, pid in enumerate(good_ids)}

    ordered = sorted(images.values(), key=lambda im: im["name"])
    n_frames = len(ordered)
    if not pid2row or n_frames == 0:
        log("Light correction: 0 points, g in [0.000, 0.000].")
        return

    lut = _srgb_lut()
    images_dir = dataset / "images"
    usable_frame = np.zeros(n_frames, dtype=bool)
    obs_p: list[np.ndarray] = []
    obs_j: list[np.ndarray] = []
    obs_y: list[np.ndarray] = []

    def sample(im: dict) -> tuple[np.ndarray, np.ndarray] | None:
        """(point rows, their log colour in this frame), or None when the frame shows too few of the points."""
        mapped = np.array([pid2row.get(int(p), -1) for p in im["pid"]], dtype=np.int64)
        keep = mapped >= 0
        if int(keep.sum()) < _MIN_FRAME_SAMPLES:
            return None
        bgr = cv2.imread(str(images_dir / im["name"]))
        if bgr is None:
            return None
        h, w = bgr.shape[:2]
        lin = lut[bgr[:, :, ::-1]]
        sigma = 9.0 * (min(h, w) / 1080.0)
        blurred = cv2.GaussianBlur(lin, (0, 0), sigma) if sigma > 0.05 else lin
        xy = im["xy"][keep]
        xs = np.clip(np.rint(xy[:, 0]).astype(int), 0, w - 1)
        ys = np.clip(np.rint(xy[:, 1]).astype(int), 0, h - 1)
        samples = blurred[ys, xs]
        ok = (samples.max(axis=1) <= 0.93) & (samples.min(axis=1) >= 0.002)
        if int(ok.sum()) < _MIN_FRAME_SAMPLES:
            return None
        return mapped[keep][ok], np.log(samples[ok]).astype(np.float64)

    with ThreadPoolExecutor(_WORKERS) as pool:
        for j, got in enumerate(pool.map(sample, ordered)):
            if got:
                usable_frame[j] = True
                obs_p.append(got[0])
                obs_j.append(np.full(len(got[0]), j, dtype=np.int32))
                obs_y.append(got[1])

    if not obs_p:
        log("Light correction: 0 points, g in [0.000, 0.000].")
        return

    raw_p = np.concatenate(obs_p)
    frame_idx = np.concatenate(obs_j)
    obs_log = np.concatenate(obs_y)

    # Points seen in only one frame cannot constrain per-frame gains; drop them before solving.
    uniq_p, inv_p, counts_p = np.unique(raw_p, return_inverse=True, return_counts=True)
    multi = counts_p[inv_p] >= 2
    if not multi.any():
        log("Light correction: 0 points, g in [0.000, 0.000].")
        return
    raw_p = raw_p[multi]
    frame_idx = frame_idx[multi]
    obs_log = obs_log[multi]
    uniq_p, pt_idx = np.unique(raw_p, return_inverse=True)
    n_pts = len(uniq_p)

    g = np.stack([_solve_gains(pt_idx, frame_idx, obs_log[:, c], n_pts, n_frames) for c in range(3)], axis=1)
    if usable_frame.any():
        g = g - np.median(g[usable_frame], axis=0)
    g[~usable_frame] = 0.0
    g = np.clip(g, -0.7, 0.7)

    def rewrite(j: int) -> None:
        path = str(images_dir / ordered[j]["name"])
        scaled = lut[cv2.imread(path)[:, :, ::-1]] * np.exp(-g[j]).astype(np.float32)
        soft = np.where(scaled < 0.8, scaled, 0.8 + 0.2 * np.tanh((scaled - 0.8) / 0.2))
        out_bgr = np.clip(_linear_to_srgb(soft) * 255.0 + 0.5, 0, 255).astype(np.uint8)[:, :, ::-1]
        cv2.imwrite(path, out_bgr, [cv2.IMWRITE_JPEG_QUALITY, 97])

    with ThreadPoolExecutor(_WORKERS) as pool:
        list(pool.map(rewrite, np.flatnonzero(usable_frame)))

    log(f"Light correction: {n_pts} points, g in [{g.min():.3f}, {g.max():.3f}].")
