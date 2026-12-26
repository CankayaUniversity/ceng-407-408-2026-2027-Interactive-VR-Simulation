"""360° equirectangular photo -> metric depth sphere -> enclosed room mesh.

The panorama is split into overlapping perspective views; each view gets metric depth from
Depth Anything V2, views are scale-aligned on their overlaps and blended back onto a
latitude/longitude grid. Coordinates: glTF (right-handed, Y up); the panorama centre looks -Z."""
import math
from dataclasses import dataclass

import cv2
import numpy as np
from PIL import Image

from .depth import estimate_depth
from .mesh import _level_floor

VIEW_SIZE = 640
VIEW_FOV = 90.0
# (yaw, pitch) in degrees. Horizontal ring first so later views align to it.
VIEWS = [(y, 0) for y in range(0, 360, 45)] + [(y, 50) for y in (0, 90, 180, 270)] + \
        [(0, -50), (90, -50), (180, -50), (270, -50)] + [(0, 89.9), (0, -89.9)]


def is_panorama(image: Image.Image) -> bool:
    return abs(image.width / image.height - 2.0) < 0.05


def _axes(yaw_deg, pitch_deg):
    y, p = math.radians(yaw_deg), math.radians(pitch_deg)
    f = np.array([math.sin(y) * math.cos(p), math.sin(p), -math.cos(y) * math.cos(p)])
    r = np.array([math.cos(y), 0.0, math.sin(y)])
    u = np.cross(r, f)
    return r, u, f


def _dir_to_equirect(d, w, h):
    lon = np.arctan2(d[..., 0], -d[..., 2])
    lat = np.arcsin(np.clip(d[..., 1] / np.linalg.norm(d, axis=-1), -1, 1))
    return (lon / (2 * np.pi) + 0.5) * w - 0.5, (0.5 - lat / np.pi) * h - 0.5


def _equirect_dirs(gw, gh):
    """Unit directions for a (gh+1) x (gw+1) lat/long vertex grid (last column duplicates the seam)."""
    u = np.linspace(0, 1, gw + 1)
    v = np.linspace(0, 1, gh + 1)
    lon = (u - 0.5) * 2 * np.pi
    lat = (0.5 - v) * np.pi
    lon, lat = np.meshgrid(lon, lat)
    d = np.stack([np.sin(lon) * np.cos(lat), np.sin(lat), -np.cos(lon) * np.cos(lat)], -1)
    return d, np.stack(np.meshgrid(u, v), -1)


def render_view(pano: np.ndarray, yaw, pitch, size=VIEW_SIZE, fov=VIEW_FOV):
    h, w = pano.shape[:2]
    fl = (size / 2) / math.tan(math.radians(fov) / 2)
    c = (size - 1) / 2
    j, i = np.meshgrid(np.arange(size), np.arange(size))
    r, u, f = _axes(yaw, pitch)
    rays = ((j - c) / fl)[..., None] * r + (-(i - c) / fl)[..., None] * u + f
    mx, my = _dir_to_equirect(rays, w, h)
    return cv2.remap(pano, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_CUBIC, borderMode=cv2.BORDER_WRAP)


def _sample_view_distance(depth, dirs, yaw, pitch, fov=VIEW_FOV):
    """Distance (m) along each grid direction according to one view, plus a blend weight."""
    size = depth.shape[0]
    fl = (size / 2) / math.tan(math.radians(fov) / 2)
    c = (size - 1) / 2
    r, u, f = _axes(yaw, pitch)
    x, y, z = dirs @ r, dirs @ u, dirs @ f
    with np.errstate(divide="ignore", invalid="ignore"):
        px = c + fl * x / z
        py = c - fl * y / z
    inside = (z > 0.2) & (px >= 0) & (px <= size - 1) & (py >= 0) & (py <= size - 1)
    zdepth = cv2.remap(depth, np.nan_to_num(px).astype(np.float32), np.nan_to_num(py).astype(np.float32),
                       cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
    dist = np.where(inside, zdepth / np.maximum(z, 1e-3), 0.0)
    # Favour each view's centre; fade to zero at the frame edge to hide seams.
    edge = np.minimum.reduce([px, py, size - 1 - px, size - 1 - py]) / (size / 2)
    weight = np.where(inside, np.clip(edge, 0, 1) ** 1.5 * np.clip(z, 0, 1) ** 4, 0.0)
    return dist, weight


@dataclass
class PanoMesh:
    vertices: np.ndarray
    uvs: np.ndarray
    faces: np.ndarray
    texture: Image.Image
    transform: np.ndarray
    distance: np.ndarray  # (gh+1, gw+1) blended metres
    dirs: np.ndarray

    def camera_position(self):
        return (self.transform @ np.array([0.0, 0.0, 0.0, 1.0]))[:3]

    def camera_forward(self):
        f = self.transform[:3, :3] @ np.array([0.0, 0.0, -1.0])
        f[1] = 0
        return f / np.linalg.norm(f)

    def point_along(self, direction, distance):
        p = np.asarray(direction) / np.linalg.norm(direction) * distance
        return (self.transform @ np.append(p, 1.0))[:3]

    def distance_for(self, direction):
        gh, gw = self.distance.shape[0] - 1, self.distance.shape[1] - 1
        mx, my = _dir_to_equirect(np.asarray(direction)[None], gw, gh)
        return float(self.distance[int(np.clip(round(my[0] + 0.5), 0, gh)), int(np.clip(round(mx[0] + 0.5), 0, gw))])


def _smooth(distance, gw, pad=24):
    """Edge-preserving smoothing of log-distance with horizontal wrap-around (removes spikes/seams)."""
    logd = np.log(distance.astype(np.float32))
    core = logd[:, :gw]  # last column duplicates the first
    wrapped = np.concatenate([core[:, -pad:], core, core[:, :pad]], axis=1)
    wrapped = cv2.medianBlur(wrapped, 5)
    for _ in range(3):
        wrapped = cv2.bilateralFilter(wrapped, d=9, sigmaColor=0.12, sigmaSpace=6)
    wrapped = cv2.GaussianBlur(wrapped, (0, 0), 1.2)
    core = wrapped[:, pad:pad + gw]
    out = np.exp(np.concatenate([core, core[:, :1]], axis=1))
    return out


def _flatten_floor_ceiling(distance, dirs, transform, gh, log):
    """Snap near-floor points to the floor plane (y=0) and near-ceiling points to one ceiling height."""
    rot, t = transform[:3, :3], transform[:3, 3]
    wd = dirs @ rot.T  # world-space ray directions
    cam_y = float(t[1])
    world_y = cam_y + wd[..., 1] * distance
    out = distance.copy()
    lat = (0.5 - np.linspace(0, 1, gh + 1))[:, None] * 180 + 0 * distance
    down = wd[..., 1] < -0.05
    floor_hit = cam_y / np.maximum(-wd[..., 1], 1e-6)  # ray length to y=0
    snap_floor = down & ((world_y < 0.12) | ((lat < -40) & (world_y < 0.35)))
    out[snap_floor] = floor_hit[snap_floor]
    up = (wd[..., 1] > 0.05) & (lat > 45)
    if up.sum() > 100:
        ceiling = float(np.percentile(world_y[up], 50))
        if ceiling > cam_y + 0.4:
            hit = (ceiling - cam_y) / np.maximum(wd[..., 1], 1e-6)
            snap_ceiling = (wd[..., 1] > 0.05) & (np.abs(world_y - ceiling) < 0.35 * (ceiling - cam_y)) & (lat > 25)
            out[snap_ceiling] = hit[snap_ceiling]
            log(f"  floor levelled, ceiling fixed at {ceiling:.2f} m")
    return out.astype(np.float32)


def build_pano_mesh(image: Image.Image, kind="indoor", grid_w=1024, edge_ratio=None, camera_height=1.5,
                    log=print) -> PanoMesh:
    pano = np.asarray(image.convert("RGB"))
    gw = min(grid_w, image.width)
    gh = gw // 2
    dirs, uv = _equirect_dirs(gw, gh)

    total = np.zeros(dirs.shape[:2])
    log_sum = np.zeros(dirs.shape[:2])
    for k, (yaw, pitch) in enumerate(VIEWS):
        view = Image.fromarray(render_view(pano, yaw, pitch))
        depth = estimate_depth(view, kind, log)
        dist, w = _sample_view_distance(depth, dirs, yaw, pitch)
        if k > 0:  # align this view's scale to what is already blended
            overlap = (w > 0.05) & (total > 0.05) & (dist > 0)
            if overlap.sum() > 50:
                current = np.exp(log_sum[overlap] / total[overlap])
                dist = dist * float(np.median(current / dist[overlap]))
        valid = dist > 0
        log_sum[valid] += w[valid] * np.log(dist[valid])
        total[valid] += w[valid]
        log(f"  view {k + 1}/{len(VIEWS)} (heading {yaw}°, pitch {pitch:.0f}°)")
    distance = np.where(total > 0, np.exp(log_sum / np.maximum(total, 1e-9)), np.nan)
    distance = np.nan_to_num(distance, nan=np.nanmedian(distance))
    # Sky through windows/skylights explodes the range; keep the room compact.
    distance = np.minimum(distance, 3.0 * float(np.median(distance)))
    distance = _smooth(distance, gw)

    # Floor: points well below the horizon. Its distance from the camera fixes the absolute scale,
    # because monocular metric depth drifts while 360 cameras are held at a known height.
    rng = np.random.default_rng(7)

    def floor(dist):
        lower = (dirs * dist[..., None])[int(gh * 0.72):].reshape(-1, 3)
        lower = lower[rng.choice(len(lower), min(len(lower), 20000), replace=False)]
        return _level_floor(lower, rng)

    transform = floor(distance)
    if transform is not None and transform[1, 3] > 0.05:
        scale = camera_height / float(transform[1, 3])
        log(f"  scale correction: camera height {transform[1, 3]:.2f} m -> {camera_height:.2f} m (x{scale:.2f})")
        distance = distance * scale
        transform = floor(distance)
    if transform is None:
        transform = np.eye(4)
        transform[1, 3] = camera_height
    distance = _flatten_floor_ceiling(distance, dirs, transform, gh, log)
    pts = dirs * distance[..., None]
    world = (np.c_[pts.reshape(-1, 3), np.ones(pts.size // 3)] @ transform.T)[:, :3]

    idx = np.arange((gh + 1) * (gw + 1)).reshape(gh + 1, gw + 1)
    a, b, c, e = idx[:-1, :-1].ravel(), idx[:-1, 1:].ravel(), idx[1:, :-1].ravel(), idx[1:, 1:].ravel()
    dflat = distance.ravel()
    faces = []
    # Winding chosen so faces point towards the centre (the viewer stands inside the room).
    # A 360 capture is seen from its centre, where a closed surface looks exactly like the photo;
    # cutting faces at depth jumps only leaves black holes, so by default every face is kept.
    for tri in (np.stack([a, b, c], 1), np.stack([b, e, c], 1)):
        td = dflat[tri]
        faces.append(tri if edge_ratio is None else tri[td.max(1) / td.min(1) < edge_ratio])
    faces = np.concatenate(faces).astype(np.uint32)
    return PanoMesh(world.astype(np.float32), uv.reshape(-1, 2).astype(np.float32), faces, image,
                    transform, distance, dirs)


# Looking slightly down: furniture right next to the camera (e.g. the table under a 360 camera) stays in view.
PITCH = -15


def suggest_pano_hotspots(image: Image.Image, mesh: PanoMesh, max_objects=6, log=print, context=""):
    """Ask the VLM about four horizontal views; map each box centre to a 3D point, de-duplicated."""
    from . import vlm

    pano = np.asarray(image.convert("RGB"))
    found, title, summary = [], "", ""
    fov, size = VIEW_FOV, VIEW_SIZE
    fl = (size / 2) / math.tan(math.radians(fov) / 2)
    c = (size - 1) / 2
    per_view = max(2, math.ceil(max_objects / 2))
    for yaw in (0, 90, 180, 270):
        view = Image.fromarray(render_view(pano, yaw, PITCH, size, fov))
        try:
            t, s, objects = vlm.suggest_hotspots(view, per_view, context=context)
        except Exception as exc:
            log(f"  heading {yaw}°: error {exc}")
            continue
        title, summary = title or t, summary or s
        r, u, f = _axes(yaw, PITCH)
        for o in objects:
            x1, y1, x2, y2 = o["bbox"]
            samples = []
            for fx in (0.4, 0.5, 0.6):
                for fy in (0.4, 0.5, 0.6):
                    px, py = x1 + (x2 - x1) * fx, y1 + (y2 - y1) * fy
                    d = (px - c) / fl * r + (-(py - c) / fl) * u + f
                    samples.append((d / np.linalg.norm(d), mesh.distance_for(d)))
            dist = float(np.median([s_[1] for s_ in samples]))
            cx, cy = (x1 + x2) / 2, (y1 + y2) / 2
            d = (cx - c) / fl * r + (-(cy - c) / fl) * u + f
            p = mesh.point_along(d, dist * 0.97)
            if any(np.linalg.norm(p - q["position"]) < 0.6 for q in found):
                continue
            found.append({**o, "position": p, "distance": dist, "view_yaw": yaw, "view_pitch": PITCH})
        log(f"  heading {yaw}°: {len(objects)} objects")
    found.sort(key=lambda o: o["distance"])
    return title, summary, found[:max_objects]
