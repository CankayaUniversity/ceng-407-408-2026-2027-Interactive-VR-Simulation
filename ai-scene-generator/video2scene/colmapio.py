"""Readers for COLMAP binary sparse reconstruction files (images.bin, points3D.bin).

Provides fast header-only image counting, image pose/2D-point loading, 3D point loading without full track
materialization, and camera centre computation.
"""
from __future__ import annotations

import struct
from pathlib import Path

import numpy as np

_IMAGE_PT_DTYPE = np.dtype([("x", "<f8"), ("y", "<f8"), ("pid", "<i8")])


def count_images(path: Path) -> int:
    """Read only the 8-byte image count header from `images.bin`."""
    with open(path, "rb") as f:
        return int(struct.unpack("<Q", f.read(8))[0])


def read_images(path: Path) -> dict[int, dict]:
    """Read `images.bin` into a mapping from image_id to pose, camera, name, 2D xy, and 3D point ids."""
    data = path.read_bytes()
    n = struct.unpack_from("<Q", data, 0)[0]
    offset = 8
    out: dict[int, dict] = {}
    for _ in range(n):
        iid, qw, qx, qy, qz, tx, ty, tz, cid = struct.unpack_from("<I7dI", data, offset)
        offset += 64
        end = data.index(b"\0", offset)
        name = data[offset:end].decode("utf-8")
        offset = end + 1
        m = struct.unpack_from("<Q", data, offset)[0]
        offset += 8
        if m:
            pts = np.frombuffer(data, dtype=_IMAGE_PT_DTYPE, count=m, offset=offset)
            xy = np.column_stack((pts["x"], pts["y"])).astype(np.float64, copy=True)
            pid = pts["pid"].astype(np.int64, copy=True)
        else:
            xy = np.empty((0, 2), dtype=np.float64)
            pid = np.empty((0,), dtype=np.int64)
        offset += m * 24
        out[int(iid)] = {
            "q": np.array([qw, qx, qy, qz], dtype=np.float64),
            "t": np.array([tx, ty, tz], dtype=np.float64),
            "camera": int(cid),
            "name": name,
            "xy": xy,
            "pid": pid,
        }
    return out


_CAMERA_PARAMS = {0: 3, 1: 4, 2: 4, 3: 5, 4: 8}  # COLMAP camera models SIMPLE_PINHOLE .. OPENCV


def read_camera(path: Path, camera_id: int) -> tuple[int, int, float]:
    """Read `cameras.bin` and return `(width, height, focal length in pixels)` of one camera."""
    data = path.read_bytes()
    offset = 8
    for _ in range(struct.unpack_from("<Q", data, 0)[0]):
        cid, model, w, h = struct.unpack_from("<IiQQ", data, offset)
        offset += 24
        count = _CAMERA_PARAMS[model]
        if cid == camera_id:
            return int(w), int(h), float(struct.unpack_from("<d", data, offset)[0])
        offset += 8 * count
    raise KeyError(camera_id)


def read_points(path: Path) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Read `points3D.bin` returning `(ids, xyz, error, track_length)`, skipping per-point track entries."""
    data = path.read_bytes()
    n = struct.unpack_from("<Q", data, 0)[0]
    offset = 8
    ids = np.empty(n, dtype=np.int64)
    xyz = np.empty((n, 3), dtype=np.float64)
    error = np.empty(n, dtype=np.float64)
    track_length = np.empty(n, dtype=np.int64)
    for i in range(n):
        pid, x, y, z, _r, _g, _b, err, tl = struct.unpack_from("<Q3d3BdQ", data, offset)
        offset += 51 + tl * 8
        ids[i] = pid
        xyz[i] = (x, y, z)
        error[i] = err
        track_length[i] = tl
    return ids, xyz, error, track_length


def rotation(q) -> np.ndarray:
    """Convert a `(w, x, y, z)` quaternion to a 3x3 world-to-camera rotation matrix."""
    w, x, y, z = np.asarray(q, dtype=np.float64)
    return np.array([
        [1.0 - 2.0 * (y * y + z * z), 2.0 * (x * y - z * w), 2.0 * (x * z + y * w)],
        [2.0 * (x * y + z * w), 1.0 - 2.0 * (x * x + z * z), 2.0 * (y * z - x * w)],
        [2.0 * (x * z - y * w), 2.0 * (y * z + x * w), 1.0 - 2.0 * (x * x + y * y)],
    ], dtype=np.float64)


def centres(images: dict[int, dict]) -> tuple[list[str], np.ndarray]:
    """Return sorted image names and their corresponding camera centres `-R^T t`."""
    ordered = sorted(images.values(), key=lambda im: im["name"])
    names = [im["name"] for im in ordered]
    if not ordered:
        return names, np.empty((0, 3), dtype=np.float64)
    pts = np.array([-rotation(im["q"]).T @ im["t"] for im in ordered], dtype=np.float64)
    return names, pts
