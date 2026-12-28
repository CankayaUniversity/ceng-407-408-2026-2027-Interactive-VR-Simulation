"""Model one thing: Claude Code builds one real object in Blender, baked into a single GLB.

Prepares the job folder (`request.txt`, up to 4 metadata-free `photo_*.jpg`, the `atelier.py` launcher),
formats `model_brief.md`, drives Claude Code with `atelier.drive_claude(..., max_turns=60)`, bakes
`model.blend` with `bake.py --one`, validates the GLB (<= 30 MB, >= 1 mesh, bounds within 2 %), and
returns the contract dictionary for `engine.py`.
"""
from __future__ import annotations

import json
import re
import struct
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageOps

import paths
from . import atelier

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
MAX_PHOTOS = 4
MAX_GLB_BYTES = 30 * 1024 * 1024
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))
from tools.check_project import validate_glb  # noqa: E402

sys.path.insert(0, str(atelier.KIT))
from atelier import validate_model_json  # noqa: E402


def _save_photo(source: Path, target: Path) -> None:
    """Re-save up to 1600 px JPEG with orientation applied and all metadata stripped."""
    with Image.open(source) as opened:
        image = ImageOps.exif_transpose(opened).convert("RGB")
    image.thumbnail((1600, 1600), Image.LANCZOS)
    image.info.clear()
    image.save(target, format="JPEG", quality=90, exif=b"")


def prepare(job_id: str, photos: list[Path], request_text: str, jobs_root: Path | None = None) -> Path:
    work = Path(jobs_root if jobs_root is not None else paths.engine_dir("jobs")) / job_id
    (work / "stages").mkdir(parents=True, exist_ok=True)
    for n, photo in enumerate(photos[:MAX_PHOTOS], start=1):
        _save_photo(Path(photo), work / f"photo_{n}.jpg")
    (work / "request.txt").write_text(request_text.strip() or "(empty)", encoding="utf-8")
    atelier.write_launcher(work)
    return work


def brief(request_text: str, n_photos: int = 0) -> str:
    text = (HERE / "model_brief.md").read_text(encoding="utf-8")
    if n_photos > 0:
        photos = "\n".join(f"- `photo_{i}.jpg`: reference picture {i}. Read it closely." for i in range(1, n_photos + 1))
    else:
        photos = "- No reference pictures: model from `request.txt` alone."
    req = request_text.strip() or "(empty: model what the pictures show)"
    return text.format(kit=atelier.KIT.as_posix(), photos=photos, request=req)


def _node_matrix(node: dict) -> np.ndarray:
    if "matrix" in node:
        return np.array(node["matrix"], dtype=np.float64).reshape(4, 4).T
    t = node.get("translation", [0.0, 0.0, 0.0])
    x, y, z, w = node.get("rotation", [0.0, 0.0, 0.0, 1.0])
    sx, sy, sz = node.get("scale", [1.0, 1.0, 1.0])
    rot = np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)],
    ], dtype=np.float64)
    mat = np.eye(4, dtype=np.float64)
    mat[:3, :3] = rot * np.array([sx, sy, sz], dtype=np.float64)
    mat[:3, 3] = t
    return mat


def _bin_chunk(glb: Path) -> bytes:
    data = glb.read_bytes()
    jlen, _ = struct.unpack_from("<II", data, 12)
    pos = 20 + jlen
    blen, _ = struct.unpack_from("<II", data, pos)
    return data[pos + 8: pos + 8 + blen]


def _accessor_minmax(root: dict, acc_idx: int, bin_data: bytes) -> tuple[list[float], list[float]]:
    acc = root["accessors"][acc_idx]
    if "min" in acc and "max" in acc:
        return acc["min"][:3], acc["max"][:3]
    bv = root["bufferViews"][acc["bufferView"]]
    offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    stride = bv.get("byteStride") or 12
    pts = np.array([struct.unpack_from("<3f", bin_data, offset + i * stride)
                    for i in range(acc["count"])], dtype=np.float64)
    return pts.min(axis=0).tolist(), pts.max(axis=0).tolist()


def _glb_size(glb: Path, root: dict) -> list[float]:
    """[w, d, h] in Blender metres (glTF X, Z, Y extents) across all mesh nodes."""
    nodes = root.get("nodes") or []
    meshes = root.get("meshes") or []
    bin_data = _bin_chunk(glb)
    if root.get("scenes"):
        roots = root["scenes"][root.get("scene", 0)].get("nodes", [])
    else:
        children = {c for n in nodes for c in n.get("children", [])}
        roots = [i for i in range(len(nodes)) if i not in children]

    lo = np.array([1e9, 1e9, 1e9], dtype=np.float64)
    hi = np.array([-1e9, -1e9, -1e9], dtype=np.float64)

    def visit(idx: int, parent_mat: np.ndarray) -> None:
        nonlocal lo, hi
        node = nodes[idx]
        world = parent_mat @ _node_matrix(node)
        if "mesh" in node:
            for prim in meshes[node["mesh"]].get("primitives", []):
                pos_idx = prim.get("attributes", {}).get("POSITION")
                if pos_idx is None:
                    continue
                p_min, p_max = _accessor_minmax(root, pos_idx, bin_data)
                corners = np.array([[x, y, z, 1.0]
                                    for x in (p_min[0], p_max[0])
                                    for y in (p_min[1], p_max[1])
                                    for z in (p_min[2], p_max[2])], dtype=np.float64)
                world_pts = (corners @ world.T)[:, :3]
                lo = np.minimum(lo, world_pts.min(axis=0))
                hi = np.maximum(hi, world_pts.max(axis=0))
        for child in node.get("children", []):
            visit(child, world)

    eye = np.eye(4, dtype=np.float64)
    for r in roots:
        visit(r, eye)
    if lo[0] > hi[0]:
        raise RuntimeError("GLB has no vertex positions.")
    ext = hi - lo
    # glTF is y-up (X, Y, Z) = Blender (X, Z, -Y), so (w, d, h) = (ext.x, ext.z, ext.y).
    return [round(float(ext[0]), 4), round(float(ext[2]), 4), round(float(ext[1]), 4)]


def check_glb(glb: Path, expected_size: list[float] | None = None) -> list[float]:
    if not glb.is_file():
        raise RuntimeError(f"GLB not found: {glb}")
    if glb.stat().st_size > MAX_GLB_BYTES:
        raise RuntimeError(f"GLB is too large ({glb.stat().st_size / 1e6:.1f} MB, max 30 MB).")
    root = validate_glb(glb)
    if not (root.get("meshes") or []):
        raise RuntimeError("GLB contains no mesh.")
    size = _glb_size(glb, root)
    if expected_size is not None:
        for actual, expected, axis in zip(size, expected_size, ("width", "depth", "height")):
            if abs(actual - expected) > 0.02 * max(expected, 1e-4):
                raise RuntimeError(
                    f"GLB {axis} {actual:.4f} m does not match model size {expected:.4f} m (> 2% difference)."
                )
    return size


def _last_model_size(work: Path) -> list[float] | None:
    events = work / "events.jsonl"
    if not events.is_file():
        return None
    size = None
    for line in events.read_text(encoding="utf-8").splitlines():
        try:
            ev = json.loads(line)
        except ValueError:
            continue
        if ev.get("type") == "stage" and ev.get("name") == "model":
            m = re.search(r"size=([0-9.]+)x([0-9.]+)x([0-9.]+)", str(ev.get("stats", "")))
            if m:
                size = [float(m.group(1)), float(m.group(2)), float(m.group(3))]
    return size


def _last_stage_jpg(work: Path) -> Path:
    shots = sorted((p for p in (work / "stages").glob("*.jpg") if p.stem.isdigit()), key=lambda p: int(p.stem))
    if not shots:
        raise RuntimeError("No model preview image was produced.")
    return shots[-1]


def run(job, log, progress) -> dict:
    """Runs one single-object modelling job end to end and returns the engine result payload."""
    photos = [Path(p) for p in job.options.get("photos", [])]
    if "photos" not in job.options and job.photo is not None:
        photos = [Path(job.photo)]
    photos = photos[:MAX_PHOTOS]

    work = prepare(job.id, photos, job.request_text)
    progress(0.03)
    final = atelier.drive_claude(
        work, brief(job.request_text, len(photos)), job, log, progress,
        required=("model.blend", "model.json"), max_turns=60,
    )
    data = validate_model_json(json.loads((work / "model.json").read_text(encoding="utf-8")))

    log("MODEL", "Baking the model to GLB (colour, ambient occlusion, normals; Cycles)...")
    progress(0.86)
    glb = work / "out" / "model.glb"
    glb.parent.mkdir(exist_ok=True)
    bake = subprocess.run(
        [atelier.BLENDER, "-b", str(work / "model.blend"), "--python-exit-code", "1",
         "--python", str(atelier.KIT / "bake.py"), "--", str(glb), "--one"],
        capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=45 * 60,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    if bake.returncode != 0 or not glb.is_file():
        tail = "\n".join((bake.stdout + bake.stderr).strip().splitlines()[-8:])
        raise RuntimeError(f"Baking failed: {tail[-400:]}")
    log("MODEL", f"GLB ready: {glb.stat().st_size / 1e6:.1f} MB")
    progress(0.95)

    size = check_glb(glb, _last_model_size(work))
    preview = _last_stage_jpg(work)
    return {
        "mode": "model",
        "model": str(glb.resolve()),
        "preview": str(preview.resolve()),
        "title": {"en": data["title_en"].strip(), "tr": data["title_tr"].strip()},
        "description": {"en": data["description_en"].strip(), "tr": data["description_tr"].strip()},
        "mount": data["mount"],
        "size": size,
        "turns": final.get("num_turns"),
        "minutes": round(final.get("duration_ms", 0) / 60000, 1),
    }
