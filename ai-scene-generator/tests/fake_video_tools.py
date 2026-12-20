"""Fake COLMAP and Brush CLI executables plus binary model writers for tests."""
from __future__ import annotations

import math
import os
import shutil
import struct
import sys
import time
from pathlib import Path

import numpy as np
from PIL import Image


def _rotmat_to_quat(R: np.ndarray) -> np.ndarray:
    tr = float(np.trace(R))
    if tr > 0.0:
        s = 2.0 * math.sqrt(tr + 1.0)
        return np.array([
            0.25 * s,
            (R[2, 1] - R[1, 2]) / s,
            (R[0, 2] - R[2, 0]) / s,
            (R[1, 0] - R[0, 1]) / s,
        ], dtype=np.float64)
    if R[0, 0] > R[1, 1] and R[0, 0] > R[2, 2]:
        s = 2.0 * math.sqrt(1.0 + R[0, 0] - R[1, 1] - R[2, 2])
        return np.array([
            (R[2, 1] - R[1, 2]) / s,
            0.25 * s,
            (R[0, 1] + R[1, 0]) / s,
            (R[0, 2] + R[2, 0]) / s,
        ], dtype=np.float64)
    if R[1, 1] > R[2, 2]:
        s = 2.0 * math.sqrt(1.0 + R[1, 1] - R[0, 0] - R[2, 2])
        return np.array([
            (R[0, 2] - R[2, 0]) / s,
            (R[0, 1] + R[1, 0]) / s,
            0.25 * s,
            (R[1, 2] + R[2, 1]) / s,
        ], dtype=np.float64)
    s = 2.0 * math.sqrt(1.0 + R[2, 2] - R[0, 0] - R[1, 1])
    return np.array([
        (R[1, 0] - R[0, 1]) / s,
        (R[0, 2] + R[2, 0]) / s,
        (R[1, 2] + R[2, 1]) / s,
        0.25 * s,
    ], dtype=np.float64)


def write_model(out_dir: Path, cameras: dict[int, dict], images: dict[int, dict], points: list[tuple]) -> None:
    """Write a COLMAP binary sparse model (`cameras.bin`, `images.bin`, `points3D.bin`) to `out_dir`."""
    out_dir.mkdir(parents=True, exist_ok=True)

    with open(out_dir / "cameras.bin", "wb") as f:
        f.write(struct.pack("<Q", len(cameras)))
        for cid, cam in cameras.items():
            par = tuple(float(v) for v in cam["par"])
            f.write(struct.pack("<IiQQ", int(cid), int(cam["model"]), int(cam["w"]), int(cam["h"])))
            f.write(struct.pack(f"<{len(par)}d", *par))

    with open(out_dir / "images.bin", "wb") as f:
        f.write(struct.pack("<Q", len(images)))
        for iid, im in images.items():
            q = tuple(float(v) for v in im["q"])
            t = tuple(float(v) for v in im["t"])
            f.write(struct.pack("<I7dI", int(iid), *q, *t, int(im["camera"])))
            f.write(im["name"].encode("utf-8") + b"\0")
            xy = np.asarray(im["xy"], dtype=np.float64)
            pid = np.asarray(im["pid"], dtype=np.int64)
            m = len(pid)
            f.write(struct.pack("<Q", m))
            for k in range(m):
                f.write(struct.pack("<2dq", float(xy[k, 0]), float(xy[k, 1]), int(pid[k])))

    with open(out_dir / "points3D.bin", "wb") as f:
        f.write(struct.pack("<Q", len(points)))
        for pid, xyz, rgb, err, track in points:
            f.write(struct.pack(
                "<Q3d3BdQ",
                int(pid),
                float(xyz[0]), float(xyz[1]), float(xyz[2]),
                int(rgb[0]), int(rgb[1]), int(rgb[2]),
                float(err),
                len(track),
            ))
            for iid, pt_idx in track:
                f.write(struct.pack("<II", int(iid), int(pt_idx)))


def _record_call(name: str) -> int:
    state = os.environ.get("FAKE_STATE", "").strip()
    if not state:
        return 1
    state_dir = Path(state)
    state_dir.mkdir(parents=True, exist_ok=True)
    with open(state_dir / "log.txt", "a", encoding="utf-8") as f:
        f.write(f"{name} QT_PLUGIN_PATH={os.environ.get('QT_PLUGIN_PATH', '')}\n")
    count_file = state_dir / f"calls_{name}"
    count = int(count_file.read_text(encoding="utf-8")) + 1 if count_file.is_file() else 1
    count_file.write_text(str(count), encoding="utf-8")
    return count


def _maybe_sleep(name: str) -> None:
    sleep_val = os.environ.get("FAKE_SLEEP", "").strip()
    if not sleep_val:
        return
    state = os.environ.get("FAKE_STATE", "").strip()
    if state:
        state_dir = Path(state)
        state_dir.mkdir(parents=True, exist_ok=True)
        (state_dir / f"pid_{name}").write_text(str(os.getpid()), encoding="utf-8")
    time.sleep(float(sleep_val))


def _parse_kv(argv: list[str]) -> dict[str, str]:
    opts: dict[str, str] = {}
    i = 0
    while i < len(argv):
        tok = argv[i]
        if tok.startswith("--"):
            if i + 1 < len(argv):
                opts[tok] = argv[i + 1]
                i += 2
                continue
        i += 1
    return opts


def _require(opts: dict[str, str], keys: tuple[str, ...]) -> None:
    missing = [k for k in keys if k not in opts]
    if missing:
        print(f"Missing required options: {', '.join(missing)}", file=sys.stderr)
        sys.exit(2)


def _box_points(n_points: int, rng: np.random.Generator) -> np.ndarray:
    """Sample `n_points` on the six faces of a 4 x 2.6 x 3 m room centred at (0, 0, 1.3)."""
    faces = rng.integers(0, 6, size=n_points)
    pts = np.empty((n_points, 3), dtype=np.float64)
    pts[:, 0] = rng.uniform(-2.0, 2.0, size=n_points)
    pts[:, 1] = rng.uniform(-1.5, 1.5, size=n_points)
    pts[:, 2] = rng.uniform(0.0, 2.6, size=n_points)
    pts[faces == 0, 0] = -2.0
    pts[faces == 1, 0] = 2.0
    pts[faces == 2, 1] = -1.5
    pts[faces == 3, 1] = 1.5
    pts[faces == 4, 2] = 0.0
    pts[faces == 5, 2] = 2.6
    return pts


def _run_global_mapper(opts: dict[str, str]) -> int:
    _require(opts, ("--database_path", "--image_path", "--output_path"))
    _maybe_sleep("global_mapper")
    image_dir = Path(opts["--image_path"])
    names = sorted(p.name for p in image_dir.iterdir() if p.is_file() and p.suffix.lower() in {".jpg", ".jpeg", ".png"})
    if not names:
        return 1
    with Image.open(image_dir / names[0]) as im0:
        w, h = im0.size
    if w <= 0 or h <= 0:
        w, h = 640, 480

    placed_frac = float(os.environ.get("FAKE_PLACED", "1.0"))
    n_placed = max(0, min(len(names), round(len(names) * placed_frac)))
    chosen = names[:n_placed]

    fx = fy = 800.0
    cx, cy = w / 2.0, h / 2.0
    cameras = {1: {"model": 4, "w": w, "h": h, "par": (fx, fy, cx, cy, 0.0, 0.0, 0.0, 0.0)}}

    rng = np.random.default_rng(42)
    pts_xyz = _box_points(400, rng)
    tracks: list[list[tuple[int, int]]] = [[] for _ in range(len(pts_xyz))]
    images: dict[int, dict] = {}
    centre = np.array([0.0, 0.0, 1.3], dtype=np.float64)
    up = np.array([0.0, 0.0, 1.0], dtype=np.float64)

    for idx, name in enumerate(chosen):
        iid = idx + 1
        theta = 2.0 * math.pi * idx / max(1, n_placed)
        pos = np.array([1.5 * math.cos(theta), 1.5 * math.sin(theta), 1.5], dtype=np.float64)
        fwd = centre - pos
        fwd /= np.linalg.norm(fwd)
        right = np.cross(fwd, up)
        right /= np.linalg.norm(right)
        down = np.cross(fwd, right)
        R = np.vstack((right, down, fwd))
        t = -R @ pos
        q = _rotmat_to_quat(R)

        cam_pts = (R @ pts_xyz.T).T + t
        uvs: list[tuple[float, float]] = []
        pids: list[int] = []
        for pidx, cp in enumerate(cam_pts):
            if cp[2] <= 0.1:
                continue
            u = fx * cp[0] / cp[2] + cx
            v = fy * cp[1] / cp[2] + cy
            if 0.0 <= u < w and 0.0 <= v < h:
                pt2d_idx = len(uvs)
                uvs.append((u, v))
                pids.append(pidx + 1)
                tracks[pidx].append((iid, pt2d_idx))

        images[iid] = {
            "q": q,
            "t": t,
            "camera": 1,
            "name": name,
            "xy": np.array(uvs, dtype=np.float64) if uvs else np.empty((0, 2), dtype=np.float64),
            "pid": np.array(pids, dtype=np.int64) if pids else np.empty((0,), dtype=np.int64),
        }

    points = [
        (pidx + 1, tuple(pts_xyz[pidx]), (180, 180, 180), 0.3, tracks[pidx])
        for pidx in range(len(pts_xyz))
        if tracks[pidx]
    ]
    write_model(Path(opts["--output_path"]) / "0", cameras, images, points)
    return 0


def _run_colmap(argv: list[str]) -> int:
    if not argv:
        return 2
    sub, rest = argv[0], argv[1:]
    call_num = _record_call(sub)
    opts = _parse_kv(rest)

    if sub == "feature_extractor":
        _require(opts, (
            "--database_path",
            "--image_path",
            "--ImageReader.single_camera",
            "--ImageReader.camera_model",
            "--FeatureExtraction.max_image_size",
            "--SiftExtraction.max_num_features",
        ))
        db = Path(opts["--database_path"])
        db.parent.mkdir(parents=True, exist_ok=True)
        if not db.is_file():
            db.write_bytes(b"FAKE_DB\x00")
        crashes = int(os.environ.get("FAKE_CRASH_FEATURES", "0") or "0")
        if call_num <= crashes:
            print("Fake feature_extractor crash", file=sys.stderr)
            return 139
        return 0

    if sub == "matches_importer":
        _require(opts, (
            "--database_path",
            "--match_list_path",
            "--match_type",
            "--FeatureMatching.guided_matching",
        ))
        if not Path(opts["--match_list_path"]).is_file():
            print("Missing match list", file=sys.stderr)
            return 1
        Path(opts["--database_path"]).touch()
        return 0

    if sub == "view_graph_calibrator":
        _require(opts, ("--database_path",))
        return int(os.environ.get("FAKE_CALIBRATOR_RC", "0") or "0")

    if sub == "global_mapper":
        return _run_global_mapper(opts)

    if sub == "image_undistorter":
        _require(opts, ("--image_path", "--input_path", "--output_path", "--output_type", "--max_image_size"))
        in_imgs = Path(opts["--image_path"])
        in_model = Path(opts["--input_path"])
        out_dir = Path(opts["--output_path"])
        out_imgs = out_dir / "images"
        out_sparse = out_dir / "sparse"
        out_imgs.mkdir(parents=True, exist_ok=True)
        out_sparse.mkdir(parents=True, exist_ok=True)
        for jpg in in_imgs.glob("*.jpg"):
            shutil.copy2(jpg, out_imgs / jpg.name)
        for bin_file in in_model.glob("*.bin"):
            shutil.copy2(bin_file, out_sparse / bin_file.name)
        return 0

    print(f"Unknown COLMAP subcommand: {sub}", file=sys.stderr)
    return 2


def _write_splat_ply(path: Path, splats: np.ndarray) -> None:
    fields = (
        "x", "y", "z",
        "f_dc_0", "f_dc_1", "f_dc_2",
        "opacity",
        "scale_0", "scale_1", "scale_2",
        "rot_0", "rot_1", "rot_2", "rot_3",
    )
    header = (
        "ply\nformat binary_little_endian 1.0\n"
        f"element vertex {len(splats)}\n"
        + "".join(f"property float {name}\n" for name in fields)
        + "end_header\n"
    )
    path.write_bytes(header.encode("ascii") + splats.astype("<f4").tobytes())


def _run_brush(argv: list[str]) -> int:
    _record_call("brush")
    if not argv:
        return 2
    opts = _parse_kv(argv[1:])
    _require(opts, ("--total-steps", "--export-path", "--export-name", "--export-every"))
    _maybe_sleep("brush")
    if os.environ.get("FAKE_BRUSH_FAIL", "") not in ("", "0"):
        print("Fake brush failure", file=sys.stderr)
        return 1

    total_steps = int(opts["--total-steps"])
    export_every = int(opts["--export-every"])
    export_dir = Path(opts["--export-path"])
    export_dir.mkdir(parents=True, exist_ok=True)
    export_name = opts["--export-name"]

    rng = np.random.default_rng(7)
    xyz = _box_points(3000, rng)
    thin = np.where(np.isin(np.abs(xyz[:, 0]), 2.0), 0, np.where(np.isin(np.abs(xyz[:, 1]), 1.5), 1, 2))
    # What real videos do: hardly any ceiling, a bed that covers more than the floor does, soft splats far above the room.
    ceiling = np.flatnonzero(xyz[:, 2] == 2.6)
    bed, far = ceiling[: len(ceiling) // 2], ceiling[len(ceiling) // 2:]
    bed = np.concatenate([bed, np.flatnonzero(thin == 1)])
    xyz[bed], thin[bed] = np.column_stack([rng.uniform(-1.9, 1.0, len(bed)), rng.uniform(-1.4, 1.4, len(bed)), np.full(len(bed), 0.6)]), 2
    xyz[far, 2] = rng.uniform(4.0, 12.0, len(far))
    splats = np.zeros((3000, 14), dtype=np.float32)
    splats[:, :3] = xyz.astype(np.float32)
    splats[:, 6] = 2.0
    splats[:, 7:10] = math.log(0.03)
    splats[np.arange(3000), 7 + thin] = math.log(0.003)
    splats[:, 10] = 1.0

    steps_to_write = list(range(export_every, total_steps + 1, export_every))
    if not steps_to_write or steps_to_write[-1] != total_steps:
        steps_to_write.append(total_steps)
    for idx, step in enumerate(steps_to_write):
        if idx:
            time.sleep(0.05)
        _write_splat_ply(export_dir / export_name.replace("{iter}", str(step)), splats)
    return 0


def main(argv: list[str]) -> int:
    if len(argv) < 2:
        return 2
    tool, rest = argv[0], argv[1:]
    if tool == "colmap":
        return _run_colmap(rest)
    if tool == "brush":
        return _run_brush(rest)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
