"""Per-frame exposure equalization using shared COLMAP 3D point observations.

Phone auto-exposure shifts brightness across frames, causing blotchy walls in Gaussian splats. Solves a robust IRLS
sparse linear system for one log-gain per frame and rewrites the undistorted images in place.
"""
from __future__ import annotations

from pathlib import Path

import cv2
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.linalg import lsqr

from . import colmapio

_MAX_POINTS = 70000
_MIN_FRAME_SAMPLES = 20
_IRLS_ROUNDS = 8
_SMOOTH_WEIGHT = 20.0
_PRIOR_WEIGHT = 3.0


def _srgb_lut() -> np.ndarray:
    u = np.arange(256, dtype=np.float64) / 255.0
    return np.where(u <= 0.04045, u / 12.92, ((u + 0.055) / 1.055) ** 2.4).astype(np.float32)


def _linear_to_srgb(v: np.ndarray) -> np.ndarray:
    return np.where(v <= 0.0031308, v * 12.92, 1.055 * np.power(np.maximum(v, 1e-9), 1.0 / 2.4) - 0.055)


def _solve_gains(pt_idx: np.ndarray, frame_idx: np.ndarray, obs_log: np.ndarray, n_pts: int,
                 n_frames: int) -> np.ndarray:
    n_obs = len(obs_log)
    n_smooth = max(0, n_frames - 2)
    n_rows = n_obs + n_smooth + n_frames
    n_cols = n_frames + n_pts

    rows_obs = np.arange(n_obs, dtype=np.int32)
    r_list = [rows_obs, rows_obs]
    c_list = [frame_idx.astype(np.int32), (n_frames + pt_idx).astype(np.int32)]
    v_list = [np.ones(n_obs, dtype=np.float64), np.ones(n_obs, dtype=np.float64)]

    if n_smooth:
        rows_sm = n_obs + np.arange(n_smooth, dtype=np.int32)
        j = np.arange(1, n_frames - 1, dtype=np.int32)
        r_list.extend([rows_sm, rows_sm, rows_sm])
        c_list.extend([j - 1, j, j + 1])
        v_list.extend([
            np.ones(n_smooth, dtype=np.float64),
            np.full(n_smooth, -2.0, dtype=np.float64),
            np.ones(n_smooth, dtype=np.float64),
        ])

    rows_pr = n_obs + n_smooth + np.arange(n_frames, dtype=np.int32)
    r_list.append(rows_pr)
    c_list.append(np.arange(n_frames, dtype=np.int32))
    v_list.append(np.ones(n_frames, dtype=np.float64))

    A = coo_matrix(
        (np.concatenate(v_list), (np.concatenate(r_list), np.concatenate(c_list))),
        shape=(n_rows, n_cols),
    ).tocsr()
    A_obs = A[:n_obs]

    b = np.zeros(n_rows, dtype=np.float64)
    b[:n_obs] = obs_log

    row_scale = np.ones(n_rows, dtype=np.float64)
    if n_smooth:
        row_scale[n_obs:n_obs + n_smooth] = np.sqrt(_SMOOTH_WEIGHT)
    row_scale[n_obs + n_smooth:] = np.sqrt(_PRIOR_WEIGHT)

    w_obs = np.ones(n_obs, dtype=np.float64)
    x = np.zeros(n_cols, dtype=np.float64)
    for round_idx in range(_IRLS_ROUNDS + 1):
        row_scale[:n_obs] = np.sqrt(w_obs)
        Aw = A.multiply(row_scale[:, None])
        bw = b * row_scale
        x = lsqr(Aw, bw, atol=1e-6, btol=1e-6)[0]
        if round_idx == _IRLS_ROUNDS:
            break
        res = np.abs(A_obs @ x - obs_log)
        s = max(1e-6, 1.4826 * float(np.median(res)))
        w_obs = np.minimum(1.0, 1.5 * s / np.maximum(res, 1e-12))

    return x[:n_frames]


def correct(dataset: Path, log) -> None:
    """Estimate per-frame log-brightness gain and rewrite `dataset/images/*.jpg` in place."""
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

    for j, im in enumerate(ordered):
        pids = im["pid"]
        mapped = np.array([pid2row.get(int(p), -1) for p in pids], dtype=np.int64)
        keep = mapped >= 0
        if int(keep.sum()) < _MIN_FRAME_SAMPLES:
            continue
        img_path = images_dir / im["name"]
        bgr = cv2.imread(str(img_path))
        if bgr is None:
            continue
        h, w = bgr.shape[:2]
        lin = lut[bgr[:, :, ::-1]]
        sigma = 9.0 * (min(h, w) / 1080.0)
        blurred = cv2.GaussianBlur(lin, (0, 0), sigma) if sigma > 0.05 else lin
        xy = im["xy"][keep]
        xs = np.clip(np.rint(xy[:, 0]).astype(int), 0, w - 1)
        ys = np.clip(np.rint(xy[:, 1]).astype(int), 0, h - 1)
        samples = blurred[ys, xs]
        ok = (samples.max(axis=1) <= 0.93) & (samples.mean(axis=1) >= 0.002)
        if int(ok.sum()) < _MIN_FRAME_SAMPLES:
            continue
        usable_frame[j] = True
        obs_p.append(mapped[keep][ok])
        obs_j.append(np.full(int(ok.sum()), j, dtype=np.int32))
        obs_y.append(np.log(samples[ok].mean(axis=1)).astype(np.float64))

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

    g = _solve_gains(pt_idx, frame_idx, obs_log, n_pts, n_frames)
    if usable_frame.any():
        g = g - float(np.median(g[usable_frame]))
    g[~usable_frame] = 0.0
    g = np.clip(g, -0.7, 0.7)

    for j, im in enumerate(ordered):
        if not usable_frame[j]:
            continue
        img_path = images_dir / im["name"]
        bgr = cv2.imread(str(img_path))
        if bgr is None:
            continue
        scaled = lut[bgr[:, :, ::-1]] * np.float32(np.exp(-g[j]))
        soft = np.where(scaled < 0.8, scaled, 0.8 + 0.2 * np.tanh((scaled - 0.8) / 0.2))
        srgb = _linear_to_srgb(soft)
        out_bgr = np.clip(srgb * 255.0 + 0.5, 0, 255).astype(np.uint8)[:, :, ::-1]
        cv2.imwrite(str(img_path), out_bgr, [cv2.IMWRITE_JPEG_QUALITY, 97])

    log(f"Light correction: {n_pts} points, g in [{g.min():.3f}, {g.max():.3f}].")
