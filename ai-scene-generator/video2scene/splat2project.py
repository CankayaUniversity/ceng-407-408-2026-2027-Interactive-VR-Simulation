"""Splat clean-up for a captured room: upright, metres, collider, project.json. From splat2project.py (numpy only).

Space of PLY and GLB: right-handed, Y up, metres, floor at y = 0. The app mirrors X for both, like glTF.
"""
from __future__ import annotations

import hashlib, json, math, re, struct
from pathlib import Path
import cv2
import numpy as np

from .tools import VideoError

SPLAT_FIELDS = ["x", "y", "z", "f_dc_0", "f_dc_1", "f_dc_2", "opacity",
                "scale_0", "scale_1", "scale_2", "rot_0", "rot_1", "rot_2", "rot_3"]
MAX_TRIANGLES = 200_000
LADDER = (0.3, 0.45, 0.7, 1.0, 1.5, 2.5, 4.0, 8.0, 16.0)  # solid thresholds, summed alpha per cube
WALK_AREA = 1.0  # m2 of floor the walker must reach from the start view: a few steps (hasan-room-4 leaves ~2 beside its bed)
GROWTH = 1.1  # the floor reached may grow this much when the threshold rises one step: more means haze is still in the way
DOORWAY, FENCE_OPEN, FENCE_REACH = 0.5, 1.0, 3.0  # m: reach of a fence that closes a doorway; extra reach where the scan is open; most
WALKED = 0.5  # m round the phone's way that counts as inside the room
MIN_ALPHA = 0.005  # Brush MCMC scenes keep ~90 % of splats below alpha 0.2: opacity adds up over many splats
NO_FLOOR = "The floor could not be found, so the size of the room is not known. Film again and keep the floor in view on the whole walk."
_NP = {"float": "<f4", "float32": "<f4", "double": "<f8", "uchar": "u1", "uint8": "u1", "char": "i1", "short": "<i2",
       "ushort": "<u2", "int": "<i4", "uint": "<u4", "int32": "<i4", "uint32": "<u4"}


def log(*a):
    pass  # the pipeline logs what it needs from the returned info


# ---------------------------------------------------------------- PLY
def read_ply(path):
    with open(path, "rb") as f:
        head = b""
        while not head.endswith(b"end_header\n"):
            line = f.readline()
            if not line:
                raise ValueError("PLY header not terminated")
            head += line
        text = head.decode("ascii", "replace")
        if "binary_little_endian" not in text:
            raise ValueError("Only binary_little_endian PLY is supported")
        n = int(re.search(r"element vertex (\d+)", text).group(1))
        vertex_part = re.split(r"element vertex \d+\n", text, 1)[1].split("element ", 1)[0].split("end_header")[0]
        props = re.findall(r"property (\w+) (\w+)", vertex_part)
        dt = np.dtype([(name, _NP[t]) for t, name in props])
        data = np.fromfile(f, dtype=dt, count=n)
    missing = [k for k in SPLAT_FIELDS if k not in dt.names]
    if missing:
        raise ValueError(f"PLY lacks Gaussian fields: {missing}")
    return {k: np.ascontiguousarray(data[k], dtype=np.float32) for k in SPLAT_FIELDS}


def write_ply(path, s):
    n = len(s["x"])
    head = ("ply\nformat binary_little_endian 1.0\nelement vertex %d\n" % n +
            "".join("property float %s\n" % k for k in SPLAT_FIELDS) + "end_header\n").encode("ascii")
    arr = np.empty((n, len(SPLAT_FIELDS)), dtype="<f4")
    for i, k in enumerate(SPLAT_FIELDS):
        arr[:, i] = s[k]
    with open(path, "wb") as f:
        f.write(head)
        f.write(arr.tobytes())


# ---------------------------------------------------------------- maths
def quat_to_mat(q):  # (n,4) w x y z -> (n,3,3)
    q = q / np.maximum(np.linalg.norm(q, axis=1, keepdims=True), 1e-12)
    w, x, y, z = q.T
    return np.stack([1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y),
                     2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x),
                     2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y)], axis=1).reshape(-1, 3, 3)


def mat_to_quat(m):  # (n,3,3) -> (n,4) w x y z
    n = len(m)
    q = np.empty((n, 4), dtype=np.float64)
    tr = m[:, 0, 0] + m[:, 1, 1] + m[:, 2, 2]
    # branch-free Shepperd: pick the largest of the four candidates per row
    cands = np.stack([1 + tr, 1 + m[:, 0, 0] - m[:, 1, 1] - m[:, 2, 2],
                      1 - m[:, 0, 0] + m[:, 1, 1] - m[:, 2, 2], 1 - m[:, 0, 0] - m[:, 1, 1] + m[:, 2, 2]], axis=1)
    k = cands.argmax(axis=1)
    for j in range(4):
        r = k == j
        if not r.any():
            continue
        mm = m[r]
        s = 2 * np.sqrt(np.maximum(cands[r, j], 1e-12))
        if j == 0:
            q[r] = np.stack([s / 4, (mm[:, 2, 1] - mm[:, 1, 2]) / s, (mm[:, 0, 2] - mm[:, 2, 0]) / s, (mm[:, 1, 0] - mm[:, 0, 1]) / s], 1)
        elif j == 1:
            q[r] = np.stack([(mm[:, 2, 1] - mm[:, 1, 2]) / s, s / 4, (mm[:, 0, 1] + mm[:, 1, 0]) / s, (mm[:, 0, 2] + mm[:, 2, 0]) / s], 1)
        elif j == 2:
            q[r] = np.stack([(mm[:, 0, 2] - mm[:, 2, 0]) / s, (mm[:, 0, 1] + mm[:, 1, 0]) / s, s / 4, (mm[:, 1, 2] + mm[:, 2, 1]) / s], 1)
        else:
            q[r] = np.stack([(mm[:, 1, 0] - mm[:, 0, 1]) / s, (mm[:, 0, 2] + mm[:, 2, 0]) / s, (mm[:, 1, 2] + mm[:, 2, 1]) / s, s / 4], 1)
    return q / np.linalg.norm(q, axis=1, keepdims=True)


def rot_between(a, b):
    """Proper rotation taking unit vector a to unit vector b."""
    a, b = a / np.linalg.norm(a), b / np.linalg.norm(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if c < -0.999999:
        axis = np.cross(a, [1, 0, 0] if abs(a[0]) < 0.9 else [0, 1, 0])
        axis /= np.linalg.norm(axis)
        return 2 * np.outer(axis, axis) - np.eye(3)
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx / (1 + c)


def sigmoid(x):
    return 1 / (1 + np.exp(-x))


# ---------------------------------------------------------------- alignment
def find_floor(s, up, walk):
    """(up, height of the floor along it), from a rough `up` and the places the phone was at.

    The floor is the lowest level below the phone that flat splats cover widely. The widest level can be a bed or a desk,
    and a phone video hardly shows the ceiling. The plane of the floor then corrects `up`."""
    P = np.stack([s["x"], s["y"], s["z"]], 1).astype(np.float64)
    size = np.exp(np.stack([s["scale_0"], s["scale_1"], s["scale_2"]], 1))
    normal = quat_to_mat(np.stack([s["rot_0"], s["rot_1"], s["rot_2"], s["rot_3"]], 1).astype(np.float64))[np.arange(len(P)), :, size.argmin(1)]
    size.sort(axis=1)
    flat = (size[:, 0] < 0.4 * size[:, 1]) & (sigmoid(s["opacity"]) > 0.3)
    P, normal, mid, rough = P[flat], normal[flat], np.median(walk, axis=0), up
    for _ in range(4):
        across = rot_between(up, np.array([0.0, 1.0, 0.0]))[[0, 2]]
        reach = np.quantile(np.linalg.norm((walk - mid) @ across.T, axis=1), 0.9)  # the walk gives the unit: no metres yet
        depth = np.median(walk @ up) - P @ up
        lying = (np.abs(normal @ up) > 0.9) & (depth > 0) & (depth < 20 * reach)
        if lying.sum() < 100:
            raise VideoError(NO_FLOOR)
        level = np.floor(depth[lying] / (reach / 50))
        cells = np.floor((P[lying] - mid) @ across.T / (reach / 15))
        covered = np.bincount(np.unique(np.column_stack([level, cells]), axis=0)[:, 0].astype(int))
        covered = np.convolve(covered, np.ones(3) / 3, mode="same")
        k = np.flatnonzero(covered >= 0.4 * covered.max())[-1]
        while k and covered[k - 1] > covered[k]:
            k -= 1
        floor = lying & (np.abs(depth - (k + 0.5) * reach / 50) < 1.5 * reach / 50)
        plane = np.linalg.eigh(np.cov((P[floor] - P[floor].mean(0)).T))[1][:, 0]
        plane *= np.sign(plane @ up)
        if plane @ rough < math.cos(math.radians(8)):  # a strip of floor does not say how the room stands
            break
        up = plane
    return up, float(np.median(P[floor] @ up))


def yaw_from_walls(xz, alpha):
    """Angle that makes wall directions axis-aligned: minimum entropy of both marginals, over the middle of the room.

    Weighted with alpha alone: with the area too, the big soft splats around the room drown the walls."""
    sub = xz[np.random.default_rng(1).choice(len(xz), min(len(xz), 200_000), replace=False, p=alpha / alpha.sum())]
    lo, hi = np.quantile(sub, [0.05, 0.95], axis=0)
    sub, half = sub - (lo + hi) / 2, 0.6 * (hi - lo).max()
    best, best_e = 0.0, 1e9
    for deg in range(0, 90):
        t = math.radians(deg)
        c, s = math.cos(t), math.sin(t)
        u, w = sub[:, 0] * c - sub[:, 1] * s, sub[:, 0] * s + sub[:, 1] * c
        e = 0.0
        for a in (u, w):
            hist, _ = np.histogram(a, bins=150, range=(-half, half))
            p = hist[hist > 0] / hist.sum()
            e -= float((p * np.log(p)).sum())
        if e < best_e:
            best, best_e = t, e
    return best


def align(s, up, walk, phone_height):
    """(R, scale, t, info) with world = scale * (R p + t): Y up, floor at 0, walls along X and Z, metres."""
    P = np.stack([s["x"], s["y"], s["z"]], axis=1).astype(np.float64)
    up, floor = find_floor(s, up, walk)
    scale = phone_height / (np.median(walk @ up) - floor)
    R_up = rot_between(up, np.array([0.0, 1.0, 0.0]))
    Q = P @ R_up.T
    yaw = yaw_from_walls(Q[:, [0, 2]], sigmoid(s["opacity"]))
    c, sn = math.cos(yaw), math.sin(yaw)
    R_yaw = np.array([[c, 0, -sn], [0, 1, 0], [sn, 0, c]])  # rotation about +Y
    R = R_yaw @ R_up
    Q = P @ R.T
    lo = np.quantile(Q[:, [0, 2]], 0.02, axis=0)
    hi = np.quantile(Q[:, [0, 2]], 0.98, axis=0)
    centre = (lo + hi) / 2
    t = np.array([-centre[0], -floor, -centre[1]])  # the height along up is world y: R_up preserves it
    return R, scale, t, {"scale": float(scale), "up_source": up.tolist(), "yaw_degrees": math.degrees(yaw)}


# ---------------------------------------------------------------- clean + transform
def process(s, up, walk, phone_height, room_height, max_splats):
    n0 = len(s["x"])
    alpha = sigmoid(s["opacity"])
    finite = np.ones(n0, bool)
    for k in SPLAT_FIELDS:
        finite &= np.isfinite(s[k])
    ok = finite & (alpha >= MIN_ALPHA)
    ok &= (np.exp(s["scale_0"]) < 1e3) & (np.exp(s["scale_1"]) < 1e3) & (np.exp(s["scale_2"]) < 1e3)
    s = {k: v[ok] for k, v in s.items()}
    log(f"read {n0}, kept {len(s['x'])} after finite/alpha filter")
    R, scale, t, info = align(s, up, walk, phone_height)
    P = np.stack([s["x"], s["y"], s["z"]], axis=1).astype(np.float64)
    W = scale * (P @ R.T + t)
    if (W[:, 1] < -0.3).mean() > 0.2:  # a real room has about 2 % there
        raise VideoError(NO_FLOOR)
    # far outliers: beyond the 0.5th..99.5th percentile box extended by 40 % of its size
    lo, hi = np.quantile(W, [0.005, 0.995], axis=0)
    pad = 0.4 * (hi - lo)
    inside = np.all((W >= lo - pad) & (W <= hi + pad), axis=1)
    inside &= (W[:, 1] > -0.3) & (W[:, 1] < room_height * 1.25)  # nothing below the floor or far above the ceiling
    log(f"outlier filter: {(~inside).sum()} splats outside the tidy box")
    # draw every splat (big soft splats behind walls carry the picture); the tidy set only feeds collider and start view
    draw = (np.abs(W) < 1e4).all(axis=1)
    s = {k: v[draw] for k, v in s.items()}
    W, inside = W[draw], inside[draw]
    # rotations and scales
    Rq = quat_to_mat(np.stack([s["rot_0"], s["rot_1"], s["rot_2"], s["rot_3"]], 1).astype(np.float64))
    q = mat_to_quat(R[None] @ Rq)
    s["rot_0"], s["rot_1"], s["rot_2"], s["rot_3"] = (q[:, i].astype(np.float32) for i in range(4))
    for k in ("scale_0", "scale_1", "scale_2"):
        s[k] = (s[k] + np.float32(math.log(scale))).astype(np.float32)
    s["x"], s["y"], s["z"] = (W[:, i].astype(np.float32) for i in range(3))
    # limit count: largest alpha * area first
    if len(W) > max_splats:
        sc = np.exp(np.stack([s["scale_0"], s["scale_1"], s["scale_2"]], 1))
        sc.sort(axis=1)
        score = sigmoid(s["opacity"]) * sc[:, 1] * sc[:, 2]
        top = np.argpartition(-score, max_splats - 1)[:max_splats]
        top.sort()
        s = {k: v[top] for k, v in s.items()}
        inside = inside[top]
        log(f"limited to {len(top)} splats")
    info["tidy_mask"] = inside
    info["R"], info["scale"], info["t"] = R.tolist(), float(scale), np.asarray(t).tolist()
    return s, info


# ---------------------------------------------------------------- collider
def greedy_quads(mask):
    """mask (a,b) bool -> list of (a0,b0,a1,b1) rectangles (half open) covering it."""
    mask = mask.copy()
    out = []
    A, B = mask.shape
    for a in range(A):
        b = 0
        while b < B:
            if not mask[a, b]:
                b += 1
                continue
            b1 = b
            while b1 < B and mask[a, b1]:
                b1 += 1
            a1 = a + 1
            while a1 < A and mask[a1, b:b1].all():
                a1 += 1
            mask[a:a1, b:b1] = False
            out.append((a, b, a1, b1))
            b = b1
    return out


def voxel_collider(s, voxel, room_height, view, floor_slab=True, walk=()):
    """Occupancy grid from accumulated opacity: a cell is solid when the summed alpha of the splats in it reaches a
    threshold (single Brush splats are mostly very transparent, so alpha per splat cannot be used). A phone video also
    leaves faint splats in the air that sum to a solid room at a low threshold (hasan-room-4). The threshold is the
    lowest one at which the floor the walker reaches from the start view `view` stops growing when it rises (and that
    fits MAX_TRIANGLES). Whatever the walker meets at 0.8 m or higher is a wall down to the floor, and a fence round
    the captured space keeps the walker in, also where a plain wall is marked only above the walker (marks up to 0.9 x
    room height count there; a lamp hanging above is not a pillar). The fence never cuts off a place where the phone went
    (`walk`, its positions in the order filmed). Returns (verts, idxs, view), the view moved to the free spot nearest to it when the
    walker does not fit where it was."""
    P = np.stack([s["x"], s["y"], s["z"]], 1)
    alpha = sigmoid(s["opacity"])
    inroom = (P[:, 1] > -0.05) & (P[:, 1] < room_height * 1.15)
    P, alpha = P[inroom], alpha[inroom]
    room = int(math.ceil(FENCE_REACH / voxel)) + 3  # cells of room for the fence round the splats
    pad = np.array([room, 0, room])
    lo = np.floor(P.min(axis=0) / voxel).astype(int) - 1 - pad
    idx = np.floor(P / voxel).astype(int) - lo + 1
    dims = idx.max(axis=0) + 2 + pad
    mass = np.zeros(dims, np.float64)
    np.add.at(mass, (idx[:, 0], idx[:, 1], idx[:, 2]), alpha)
    x, z = view["position"][0], view["position"][2]
    start = np.array([x, z]) / voxel - lo[[0, 2]] + 1  # in cell units
    row = lambda m: int(round(m / voxel)) - lo[1] + 1
    walked = np.zeros((dims[0], dims[2]), np.uint8)
    steps = [np.linspace(a, b, max(2, int(math.dist(a, b) / voxel) + 1)) for a, b in zip(walk, walk[1:]) if math.dist(a, b) < 1]
    for px, _, pz in np.concatenate([walk, *steps]) if len(walk) else ():  # a longer jump is a cut, not a walk
        cv2.circle(walked, (int(pz / voxel - lo[2] + 1), int(px / voxel - lo[0] + 1)), round(WALKED / voxel), 1, -1)
    levels = []
    for thr in LADDER:
        occ = mass >= thr
        nb = np.zeros(dims, np.int32)  # drop isolated cells (floaters): need a face neighbour
        for ax in range(3):
            nb += np.roll(occ, 1, ax) + np.roll(occ, -1, ax)
        occ &= nb >= 1
        occ[:, :row(0.1), :] = False  # the floor layer is replaced by the slab
        occ[:, row(0.1):row(1.8), :] |= occ[:, row(0.8):row(1.8), :].any(axis=1)[:, None, :]
        fence = _fence(occ[:, row(0.1):row(0.9 * room_height), :].any(axis=1), voxel, start, walked > 0)
        occ[:, row(0.1):row(1.8), :] |= fence[:, None, :]
        spot = _walk_spot(occ, lo, voxel, x, z)
        levels.append((occ, fence, spot))
        log(f"collider: threshold {thr}, {int(occ.sum())} cells, walker reaches {spot[2].sum() * voxel ** 2 if spot else 0:.1f} m2")
    reach = [spot[2].sum() * voxel ** 2 if spot else 0 for _, _, spot in levels]
    # the lowest threshold with room to walk after which the room stops opening up: above it the walls begin to go
    pick = next((i for i in range(len(levels)) if reach[i] >= WALK_AREA and
                 (i + 1 == len(levels) or reach[i + 1] <= GROWTH * reach[i])), None)
    if pick is None:
        log("collider: the walker fits nowhere near the start view, so the lowest threshold that fits is kept")
    for i in range(pick or 0, len(levels)):
        occ, fence, spot = levels[i]
        tris = _faces(occ, lo - 1, voxel)
        if len(tris[1]) // 3 + 12 <= MAX_TRIANGLES:
            break
    log(f"collider: threshold {LADDER[i]} kept, {len(tris[1]) // 3} triangles")
    if spot and spot[:2] != (x, z):
        log(f"collider: start view moved {math.dist(spot[:2], (x, z)):.2f} m to where the walker fits")
        (px, py, pz), (tx, ty, tz) = view["position"], view["target"]
        view = {**view, "position": [round(spot[0], 3), py, round(spot[1], 3)],
                "target": [round(tx + spot[0] - px, 3), ty, round(tz + spot[1] - pz, 3)]}
    verts, idxs = tris
    if floor_slab:  # under what the walker reaches and half a metre round it: far splats must not stretch the floor
        cols = np.argwhere(spot[2] if spot else fence)
        (x0, z0), (x1, z1) = (cols.min(axis=0) + lo[[0, 2]] - 1) * voxel - 0.5, (cols.max(axis=0) + lo[[0, 2]]) * voxel + 0.5
        base = len(verts) // 3
        v = [x0, 0, z0, x1, 0, z0, x1, 0, z1, x0, 0, z1, x0, -0.1, z0, x1, -0.1, z0, x1, -0.1, z1, x0, -0.1, z1]
        verts = np.concatenate([verts, np.array(v, np.float32)])
        top = [0, 3, 2, 0, 2, 1]  # up-facing
        bottom = [4, 5, 6, 4, 6, 7]
        sides = [0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7]
        idxs = np.concatenate([idxs, (np.array(top + bottom + sides, np.uint32) + base)])
    return verts.astype(np.float32), idxs.astype(np.uint32), view


def _fence(solid, voxel, start, walked):
    """Columns of a one-cell wall round the captured space: the solid columns `solid` (bool, x by z) grown by the least
    reach that puts the cell `start` inside, holes filled so the inside of a closed room stays open. A scan seldom closes
    its room (doorways, plain white walls leave gaps), and without the fence the walker leaves through them into nothing.
    Gaps of up to twice the reach close, and up to DOORWAY the fence then stands too near the wall to walk along. A longer
    reach means the scan is open round the start: the fence stands FENCE_OPEN farther out, so there is floor to walk.
    The columns `walked` are inside whatever the scan shows."""
    def captured(r):  # `solid` grown by r cells, holes filled
        grown = np.pad(cv2.dilate(solid.astype(np.uint8), cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1,) * 2)), 1)
        cv2.floodFill(grown, None, (0, 0), 2)  # the outside
        return (grown != 2)[1:-1, 1:-1]
    last = int(FENCE_REACH / voxel)
    reach = next((r for r in range(1, last + 1) if captured(r)[tuple(np.floor(start).astype(int))]), last)
    inside = captured(min(reach + int(FENCE_OPEN / voxel), last) if reach * voxel > DOORWAY else reach) | walked
    return cv2.dilate(inside.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool) & ~inside


def _walk_spot(occ, lo, voxel, x, z):
    """(x, z, the floor the walker reaches there, as columns) of the spot nearest to (x, z), at most 0.5 m away, where a
    standing walker fits and reaches WALK_AREA of floor without passing a wall (anything 0.8 to 1.8 m high; beds and desks
    are lower); None when no spot does. 0.5 m keeps the view. The walker is DesktopNavigation's capsule: radius 0.18 plus 0.02 skin, from 0.2 m
    (lower things are stepped over) to 1.72 m."""
    def band(a, b):
        return occ[:, int(round(a / voxel)) - lo[1] + 1:int(round(b / voxel)) - lo[1] + 1, :].any(axis=1)
    solid, wall = band(0.2, 1.8), band(0.8, 1.8)
    c = np.array([x, z]) / voxel - lo[[0, 2]] + 1  # (x, z) in cell units
    ci = tuple(np.floor(c).astype(int))
    if wall[ci]:
        return None
    side = cv2.connectedComponents((~wall).astype(np.uint8), connectivity=4)[1]
    blocked = solid.copy()
    k = int(math.ceil(0.2 / voxel))
    for di in range(-k, k + 1):
        for dj in range(-k, k + 1):
            if math.hypot(max(abs(di) - 0.5, 0), max(abs(dj) - 0.5, 0)) * voxel < 0.2:  # cell nearer than 0.2 m to a centre
                blocked |= np.roll(solid, (di, dj), axis=(0, 1))
    labels = cv2.connectedComponents((~blocked).astype(np.uint8), connectivity=4)[1]
    area = np.bincount(labels.ravel())[labels] * voxel ** 2
    ok = ~blocked & (area >= WALK_AREA) & (side == side[ci])
    cells = np.argwhere(ok)
    d = np.hypot(*(cells + 0.5 - c).T) * voxel
    if not len(cells) or d.min() > 0.5:
        return None
    if ok[ci]:
        return x, z, labels == labels[ci]
    i, j = cells[d.argmin()]
    return float((i + lo[0] - 0.5) * voxel), float((j + lo[2] - 0.5) * voxel), labels == labels[i, j]


def _faces(occ, origin_idx, voxel):
    verts, idxs = [], []
    vcount = 0
    dims = occ.shape
    for axis in range(3):
        for sign in (-1, 1):
            nbr = np.roll(occ, -sign, axis)
            sl = [slice(None)] * 3
            edge = 0 if sign == -1 else dims[axis] - 1
            # faces exist where occ and the neighbour in direction `sign` is empty
            face = occ & ~nbr
            # cells at the grid border: roll wraps, but the border layer is always empty by construction
            for layer in range(dims[axis]):
                sl[axis] = layer
                m = face[tuple(sl)]
                if not m.any():
                    continue
                for (a0, b0, a1, b1) in greedy_quads(m):
                    plane = (layer + (1 if sign == 1 else 0))
                    u, w = [i for i in range(3) if i != axis]
                    corners = []
                    for (ca, cb) in ((a0, b0), (a1, b0), (a1, b1), (a0, b1)):
                        p = [0, 0, 0]
                        p[axis], p[u], p[w] = plane, ca, cb
                        corners.append([(p[i] + origin_idx[i]) * voxel for i in range(3)])
                    c = np.array(corners, np.float32)
                    # winding: normal must point along sign*axis
                    e1, e2 = c[1] - c[0], c[2] - c[0]
                    nrm = np.cross(e1, e2)
                    if nrm[axis] * sign < 0:
                        c = c[::-1]
                    verts.append(c.reshape(-1))
                    idxs.append(np.array([0, 1, 2, 0, 2, 3], np.uint32) + vcount)
                    vcount += 4
    if not verts:
        raise ValueError("collider is empty: no opaque cells")
    return np.concatenate(verts).astype(np.float32), np.concatenate(idxs)


def write_glb(path, verts, idxs, name="Collider"):
    pos = np.asarray(verts, "<f4").reshape(-1, 3)
    ind = np.asarray(idxs, "<u4")
    pb, ib = pos.tobytes(), ind.tobytes()
    blob = pb + ib
    doc = {"asset": {"version": "2.0", "generator": "splat2project"}, "scene": 0, "scenes": [{"nodes": [0]}],
           "nodes": [{"name": name, "mesh": 0}],
           "materials": [{"name": "collider", "pbrMetallicRoughness": {"baseColorFactor": [0.5, 0.5, 0.5, 1], "metallicFactor": 0, "roughnessFactor": 1}, "doubleSided": True}],
           "meshes": [{"name": name, "primitives": [{"attributes": {"POSITION": 0}, "indices": 1, "material": 0}]}],
           "accessors": [{"bufferView": 0, "componentType": 5126, "count": len(pos), "type": "VEC3",
                          "min": pos.min(axis=0).tolist(), "max": pos.max(axis=0).tolist()},
                         {"bufferView": 1, "componentType": 5125, "count": len(ind), "type": "SCALAR"}],
           "bufferViews": [{"buffer": 0, "byteOffset": 0, "byteLength": len(pb), "target": 34962},
                           {"buffer": 0, "byteOffset": len(pb), "byteLength": len(ib), "target": 34963}],
           "buffers": [{"byteLength": len(blob)}]}
    js = json.dumps(doc, separators=(",", ":")).encode()
    js += b" " * (-len(js) % 4)
    blob += b"\0" * (-len(blob) % 4)
    total = 12 + 8 + len(js) + 8 + len(blob)
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total))
        f.write(struct.pack("<II", len(js), 0x4E4F534A) + js)
        f.write(struct.pack("<II", len(blob), 0x004E4942) + blob)


def read_glb_counts(path):
    b = Path(path).read_bytes()
    magic, ver, total = struct.unpack_from("<III", b, 0)
    assert magic == 0x46546C67 and ver == 2 and total == len(b), "not a valid GLB"
    n, t = struct.unpack_from("<II", b, 12)
    doc = json.loads(b[20:20 + n])
    verts = doc["accessors"][0]["count"]
    tris = doc["accessors"][1]["count"] // 3
    return verts, tris, doc["accessors"][0]["min"], doc["accessors"][0]["max"]


# ---------------------------------------------------------------- start camera
def start_camera(s, eye, voxel=0.1):
    P = np.stack([s["x"], s["y"], s["z"]], 1)
    band = P[(P[:, 1] > 0.25) & (P[:, 1] < 1.9) & (sigmoid(s["opacity"]) > 0.5)]
    lo = band[:, [0, 2]].min(axis=0)
    ij = np.floor((band[:, [0, 2]] - lo) / voxel).astype(int)
    dims = ij.max(axis=0) + 1
    g = np.zeros(dims, np.int32)
    np.add.at(g, (ij[:, 0], ij[:, 1]), 1)
    occ = g >= 2
    free = ~occ
    # clearance: iterative erosion (chebyshev distance), capped
    dist = np.zeros(dims, np.int32)
    cur = free.copy()
    for k in range(1, 60):
        if not cur.any():
            break
        dist[cur] = k
        n = cur.copy()
        for ax in (0, 1):
            n &= np.roll(cur, 1, ax) & np.roll(cur, -1, ax)
        n[0, :] = n[-1, :] = n[:, 0] = n[:, -1] = False
        cur = n
    # prefer the centre: score = clearance minus a small pull toward the footprint centre
    cx, cz = (dims - 1) / 2
    ii, jj = np.meshgrid(np.arange(dims[0]), np.arange(dims[1]), indexing="ij")
    score = dist - 0.02 * np.hypot(ii - cx, jj - cz)
    score[~free] = -1e9
    a, b = np.unravel_index(score.argmax(), dims)
    px, pz = lo[0] + (a + 0.5) * voxel, lo[1] + (b + 0.5) * voxel
    best, best_len = None, -1
    for deg in range(0, 360, 15):  # look toward the longest free ray
        d = np.array([math.cos(math.radians(deg)), math.sin(math.radians(deg))])
        ln = 0
        for step in range(1, 120):
            qa = int(a + d[0] * step)
            qb = int(b + d[1] * step)
            if not (0 <= qa < dims[0] and 0 <= qb < dims[1]) or occ[qa, qb]:
                break
            ln = step
        if ln > best_len:
            best, best_len = d, ln
    tx, tz = px + best[0] * 2.0, pz + best[1] * 2.0
    return {"position": [round(float(px), 3), float(eye), round(float(pz), 3)],
            "target": [round(float(tx), 3), round(float(eye) - 0.25, 3), round(float(tz), 3)], "fovDegrees": 68}


# ---------------------------------------------------------------- project
def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_project(out, title, env_id, s, collider, overview, extra):
    out = Path(out)
    assets = out / "assets"
    assets.mkdir(parents=True, exist_ok=True)
    tmp_ply = assets / "_tmp.ply"
    write_ply(tmp_ply, s)
    ply_sha = sha256(tmp_ply)
    tmp_ply.replace(assets / f"{ply_sha}.ply")
    tmp_glb = assets / "_tmp.glb"
    write_glb(tmp_glb, *collider)
    glb_sha = sha256(tmp_glb)
    tmp_glb.replace(assets / f"{glb_sha}.glb")
    project = {
        "formatVersion": 2, "id": env_id, "title": title, "environmentId": env_id,
        "modelFile": f"assets/{glb_sha}.glb", "modelSha256": glb_sha,
        "splatFile": f"assets/{ply_sha}.ply", "splatSha256": ply_sha,
        "navigationMode": "walking", "overview": overview,
        "editor": {"schemaVersion": 1, "hierarchyVersion": 1, "environmentId": env_id, "modelUrl": f"assets/{glb_sha}.glb",
                   "modelTransform": {"position": [0, 0, 0], "rotation": [0, 0, 0], "scale": [1, 1, 1]}, "zones": [], "hotspots": []},
        "attribution": {"author": "", "sourceUrl": "", "license": "", "licenseUrl": ""},
        "equipment": [], "trainings": [],
    }
    (out / "project.json").write_text(json.dumps(project, ensure_ascii=False, indent=2), encoding="utf-8")
    (out / "conversion.json").write_text(json.dumps(extra, indent=2), encoding="utf-8")
    return project


def self_check(out, expect_count, max_splats):
    out = Path(out)
    p = json.loads((out / "project.json").read_text(encoding="utf-8"))
    ply, glb = out / p["splatFile"], out / p["modelFile"]
    assert sha256(ply) == p["splatSha256"] == Path(p["splatFile"]).stem, "PLY hash"
    assert sha256(glb) == p["modelSha256"] == Path(p["modelFile"]).stem, "GLB hash"
    s = read_ply(ply)
    n = len(s["x"])
    assert n == expect_count and 0 < n <= max_splats, f"splat count {n}"
    for k in SPLAT_FIELDS:
        assert np.isfinite(s[k]).all(), f"non-finite {k}"
    q = np.stack([s["rot_0"], s["rot_1"], s["rot_2"], s["rot_3"]], 1)
    assert np.allclose(np.linalg.norm(q, axis=1), 1, atol=1e-3), "quaternions not unit"
    verts, tris, gmin, gmax = read_glb_counts(glb)
    assert 0 < tris < MAX_TRIANGLES, f"triangles {tris}"
    ov = p["overview"]
    assert ov["position"][0] > gmin[0] and ov["position"][0] < gmax[0] and ov["position"][2] > gmin[2] and ov["position"][2] < gmax[2], "start camera outside the room"
    return {"splats": n, "triangles": tris, "ply_bytes": ply.stat().st_size, "glb_bytes": glb.stat().st_size,
            "bounds_xz": [[float(s['x'].min()), float(s['x'].max())], [float(s['z'].min()), float(s['z'].max())]]}
