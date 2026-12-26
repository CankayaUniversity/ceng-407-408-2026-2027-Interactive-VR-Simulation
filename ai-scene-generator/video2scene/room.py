"""Turns Brush's raw room into a Studio project: upright, metres, start view from the walk, collider, picture.

Every splat is kept for drawing (the big soft ones far behind the walls carry much of the picture, cropping them
costs about 5 dB); a tidy subset feeds only the collider and the start view. See splat2project.py.
"""
from __future__ import annotations

from pathlib import Path

import cv2
import numpy as np

from . import colmapio, splat2project as s2p

PHONE = 1.5       # how high people hold a phone when they film, metres: gives the room its size (1.52 in a measured room)
HEIGHT = 2.6      # usual ceiling: splats far above it count as stray
EYE = 1.6
MAX_SPLATS = 1_200_000  # owner's choice on a real room: looks the same as 1.5 M (42 dB apart), ~57 fps instead of ~44; Brush stops at 1.2 M too


def clean(ply: Path, sparse_dir: Path, log) -> tuple[dict, dict]:
    """Returns (splats in world space, info). `info` holds the transform and the walk (positions, directions)."""
    images = colmapio.read_images(sparse_dir / "images.bin")
    centres = colmapio.centres(images)[1]
    rot = np.stack([colmapio.rotation(images[i]["q"]) for n, i in sorted((v["name"], k) for k, v in images.items())])
    # A phone is held with little roll, so up is at right angles to every camera's x axis. The camera y axes (COLMAP's point
    # down) are several degrees off, because people look down more than up: they only decide where the x axes leave it open.
    x, down = rot[:, 0], rot[:, 1].mean(0) / np.linalg.norm(rot[:, 1].mean(0))
    up = np.linalg.eigh(x.T @ x / len(x) + 0.01 * (np.eye(3) - np.outer(down, down)))[1][:, 0]
    up *= -np.sign(up @ down)
    splats, info = s2p.process(s2p.read_ply(ply), up, centres, PHONE, HEIGHT, MAX_SPLATS)
    log(f"Room: {len(splats['x'])} splats, {int(info['tidy_mask'].sum())} of them tidy, scale {info['scale']:.3f}.")
    r, scale, t = np.array(info["R"]), info["scale"], np.array(info["t"])
    info["walk"] = [(scale * (r @ c + t), r @ rot[k][2]) for k, c in enumerate(centres)]  # camera z axis = view direction
    return splats, info


def _view(info: dict, tidy: dict) -> dict:
    """Start view = the camera nearest to the middle of the walk, at standing height; falls back to a free spot."""
    walk = info["walk"]
    xz = np.array([p[[0, 2]] for p, _ in walk])
    pos, look = walk[int(np.linalg.norm(xz - np.median(xz, 0), axis=1).argmin())]
    look = np.array([look[0], 0, look[2]])
    lo, hi = np.quantile(np.stack([tidy["x"], tidy["z"]], 1), [0.02, 0.98], axis=0)
    if np.linalg.norm(look) < 0.3 or not (lo[0] < pos[0] < hi[0] and lo[1] < pos[2] < hi[1]):
        return s2p.start_camera(tidy, EYE)
    look /= np.linalg.norm(look)
    y = float(np.clip(pos[1], 1.2, 1.8))
    return {"position": [round(float(pos[0]), 3), y, round(float(pos[2]), 3)],
            "target": [round(float(pos[0] + 2 * look[0]), 3), round(y - 0.25, 3), round(float(pos[2] + 2 * look[2]), 3)],
            "fovDegrees": 68}


def write(splats: dict, info: dict, title: str, env_id: str, out_dir: Path, frame: Path) -> Path:
    """Writes the project folder `out_dir` (project.json, assets, thumbnail.jpg) and checks it. Returns `out_dir`."""
    tidy = {k: v[info["tidy_mask"]] for k, v in splats.items()}
    *collider, view = s2p.voxel_collider(tidy, 0.1, HEIGHT, _view(info, tidy), walk=np.array([p for p, _ in info["walk"]]))
    extra = {"alignment": {k: v for k, v in info.items() if k not in ("tidy_mask", "walk")}, "phone_height": PHONE,
             "sh_degree": 0}
    s2p.write_project(out_dir, title, env_id, splats, collider, view, extra)
    s2p.self_check(out_dir, len(splats["x"]), MAX_SPLATS)
    picture = cv2.imread(str(frame))
    h, w = picture.shape[:2]
    kh, kw = min(h, round(w * 0.625)), min(w, round(h * 1.6))  # the thumbnail is 16:10
    top, left = (h - kh) // 2, (w - kw) // 2
    cv2.imwrite(str(out_dir / "thumbnail.jpg"), cv2.resize(picture[top:top + kh, left:left + kw], (800, 500), interpolation=cv2.INTER_AREA),
                [cv2.IMWRITE_JPEG_QUALITY, 90])
    return out_dir
