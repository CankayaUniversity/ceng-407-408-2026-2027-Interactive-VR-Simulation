"""Depth map -> textured, floor-levelled triangle mesh -> self-contained GLB 2.0."""
import io
import json
import math
import struct
from dataclasses import dataclass

import numpy as np
from PIL import Image


@dataclass
class Camera:
    width: int
    height: int
    focal: float  # pixels

    @property
    def cx(self):
        return (self.width - 1) / 2.0

    @property
    def cy(self):
        return (self.height - 1) / 2.0


@dataclass
class SceneMesh:
    vertices: np.ndarray  # (N,3) glTF coords: right-handed, Y up, metres
    uvs: np.ndarray  # (N,2)
    faces: np.ndarray  # (M,3) uint32
    texture: Image.Image
    transform: np.ndarray  # 4x4, camera space -> scene space
    camera: Camera
    grid_step: int

    def project_pixel(self, u: float, v: float, depth: float) -> np.ndarray:
        """Camera pixel + metric depth -> scene position (same space as the vertices)."""
        p = _unproject(np.array([u]), np.array([v]), np.array([depth]), self.camera)[0]
        return (self.transform @ np.append(p, 1.0))[:3]

    def camera_position(self) -> np.ndarray:
        return (self.transform @ np.array([0.0, 0.0, 0.0, 1.0]))[:3]

    def camera_forward(self) -> np.ndarray:
        f = self.transform[:3, :3] @ np.array([0.0, 0.0, -1.0])
        return f / np.linalg.norm(f)


def _unproject(u, v, d, cam: Camera):
    x = (u - cam.cx) / cam.focal * d
    y = -(v - cam.cy) / cam.focal * d
    z = -d
    return np.stack([x, y, z], axis=-1)


def _level_floor(points_bottom: np.ndarray, rng: np.random.Generator):
    """RANSAC a floor plane among points from the lower part of the photo.

    Returns a 4x4 transform that makes the floor y=0 with +Y up, or None."""
    if len(points_bottom) < 200:
        return None
    best, best_count = None, 0
    up = np.array([0.0, 1.0, 0.0])
    for _ in range(400):
        sample = points_bottom[rng.choice(len(points_bottom), 3, replace=False)]
        n = np.cross(sample[1] - sample[0], sample[2] - sample[0])
        norm = np.linalg.norm(n)
        if norm < 1e-9:
            continue
        n /= norm
        if n[1] < 0:
            n = -n
        if np.degrees(np.arccos(np.clip(n @ up, -1, 1))) > 35:  # must be roughly horizontal
            continue
        dist = (points_bottom - sample[0]) @ n
        count = int((np.abs(dist) < 0.04).sum())
        if count > best_count:
            best, best_count = (n, sample[0]), count
    if best is None or best_count < 0.15 * len(points_bottom):
        return None
    n, p0 = best
    inliers = points_bottom[np.abs((points_bottom - p0) @ n) < 0.04]
    centroid = inliers.mean(axis=0)
    _, _, vt = np.linalg.svd(inliers - centroid)
    n = vt[2] if vt[2][1] > 0 else -vt[2]
    # Rotation taking n to +Y (Rodrigues).
    axis = np.cross(n, up)
    s, c = np.linalg.norm(axis), n @ up
    if s < 1e-9:
        rot = np.eye(3)
    else:
        k = axis / s
        kx = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
        rot = np.eye(3) + math.sin(math.atan2(s, c)) * kx + (1 - c) * (kx @ kx)
    t = np.eye(4)
    t[:3, :3] = rot
    t[:3, 3] = -np.array([0.0, (rot @ centroid)[1], 0.0])
    return t


def build_mesh(image: Image.Image, depth: np.ndarray, hfov_deg: float, max_vertices_x: int = 512,
               edge_ratio: float = 1.06, max_depth: float = 30.0, fallback_eye_height: float = 1.6) -> SceneMesh:
    w, h = image.width, image.height
    cam = Camera(w, h, focal=(w / 2.0) / math.tan(math.radians(hfov_deg) / 2.0))
    step = max(1, int(math.ceil(w / max_vertices_x)))
    us = np.arange(0, w, step, dtype=np.float64)
    vs = np.arange(0, h, step, dtype=np.float64)
    if us[-1] != w - 1:
        us = np.append(us, w - 1)
    if vs[-1] != h - 1:
        vs = np.append(vs, h - 1)
    uu, vv = np.meshgrid(us, vs)
    d = depth[vv.astype(int), uu.astype(int)].astype(np.float64)
    gh, gw = d.shape
    pts = _unproject(uu.ravel(), vv.ravel(), d.ravel(), cam)

    # Faces: two triangles per grid cell, dropped where depth jumps (object silhouettes).
    idx = np.arange(gh * gw).reshape(gh, gw)
    a, b = idx[:-1, :-1].ravel(), idx[:-1, 1:].ravel()
    c, e = idx[1:, :-1].ravel(), idx[1:, 1:].ravel()
    dflat = d.ravel()
    faces = []
    for tri in (np.stack([a, c, b], 1), np.stack([b, c, e], 1)):
        td = dflat[tri]
        ok = (td.max(1) / td.min(1) < edge_ratio ** step ** 0.5) & (td.max(1) < max_depth)
        faces.append(tri[ok])
    faces = np.concatenate(faces).astype(np.uint32)

    # Level the floor using the bottom 35 % of the photo.
    rng = np.random.default_rng(7)
    bottom = pts.reshape(gh, gw, 3)[int(gh * 0.65):].reshape(-1, 3)
    bottom = bottom[rng.choice(len(bottom), min(len(bottom), 20000), replace=False)]
    transform = _level_floor(bottom, rng)
    if transform is None:
        transform = np.eye(4)
        transform[1, 3] = fallback_eye_height  # assume a hand-held photo at eye height
    world = (np.c_[pts, np.ones(len(pts))] @ transform.T)[:, :3]

    uvs = np.stack([uu.ravel() / (w - 1), vv.ravel() / (h - 1)], 1)  # glTF UV origin is top-left
    # Drop vertices that no face uses.
    used = np.zeros(len(world), bool)
    used[faces.ravel()] = True
    remap = -np.ones(len(world), np.int64)
    remap[used] = np.arange(used.sum())
    return SceneMesh(world[used].astype(np.float32), uvs[used].astype(np.float32),
                     remap[faces].astype(np.uint32), image, transform, cam, step)


def _pad4(b: bytes, pad: bytes = b"\x00") -> bytes:
    return b + pad * ((4 - len(b) % 4) % 4)


def write_glb(mesh: SceneMesh, path: str, max_texture: int = 2048, name: str = "PhotoScene") -> None:
    """Write a self-contained, unlit, double-sided GLB 2.0 (no external URIs)."""
    tex = mesh.texture.convert("RGB")
    if max(tex.size) > max_texture:
        tex.thumbnail((max_texture, max_texture), Image.LANCZOS)
    jpg = io.BytesIO()
    tex.save(jpg, format="JPEG", quality=90)

    pos = mesh.vertices.astype("<f4").tobytes()
    uv = mesh.uvs.astype("<f4").tobytes()
    ind = mesh.faces.astype("<u4").tobytes()
    img = jpg.getvalue()
    chunks, views, offset = [], [], 0
    for data, target in ((pos, 34962), (uv, 34962), (ind, 34963), (img, None)):
        view = {"buffer": 0, "byteOffset": offset, "byteLength": len(data)}
        if target:
            view["target"] = target
        views.append(view)
        padded = _pad4(data)
        chunks.append(padded)
        offset += len(padded)
    binary = b"".join(chunks)
    vmin, vmax = mesh.vertices.min(0).tolist(), mesh.vertices.max(0).tolist()
    gltf = {
        "asset": {"version": "2.0", "generator": "photo2scene (local Depth Anything V2)"},
        "extensionsUsed": ["KHR_materials_unlit"],
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": name}],
        "meshes": [{"name": name, "primitives": [{
            "attributes": {"POSITION": 0, "TEXCOORD_0": 1}, "indices": 2, "material": 0, "mode": 4}]}],
        "materials": [{
            "name": "PhotoUnlit", "doubleSided": True,
            "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "metallicFactor": 0.0, "roughnessFactor": 1.0},
            "extensions": {"KHR_materials_unlit": {}}}],
        "textures": [{"source": 0, "sampler": 0}],
        "samplers": [{"magFilter": 9729, "minFilter": 9987, "wrapS": 33071, "wrapT": 33071}],
        "images": [{"bufferView": 3, "mimeType": "image/jpeg"}],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": len(mesh.vertices), "type": "VEC3", "min": vmin, "max": vmax},
            {"bufferView": 1, "componentType": 5126, "count": len(mesh.uvs), "type": "VEC2"},
            {"bufferView": 2, "componentType": 5125, "count": int(mesh.faces.size), "type": "SCALAR"},
        ],
        "bufferViews": views,
        "buffers": [{"byteLength": len(binary)}],
    }
    js = _pad4(json.dumps(gltf, separators=(",", ":")).encode("utf-8"), b" ")
    total = 12 + 8 + len(js) + 8 + len(binary)
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total))
        f.write(struct.pack("<II", len(js), 0x4E4F534A) + js)
        f.write(struct.pack("<II", len(binary), 0x004E4942) + binary)
