from atelier_kit import K, D, M, CLAY, box, cyl, group, srgb, paint, look_at, run
"""Roman gladiator arena: sand floor inside an elliptical podium wall with arched, grated gates,
stone seating tiers with vomitoria and a central stair, an upper arcade, and weapons, armour,
chains and spike traps scattered on the sand (the training points).

x right, y away from the viewer (far side of the arena at +y), z up, metres.
"""
import math
import random

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

rng = random.Random(23)

A, B = 15.0, 10.0      # inner face of the podium wall (ellipse semi-axes)
POD_H = 3.6            # podium wall height
WALL_T = 1.0
STEP_D, STEP_H, STEPS = 0.8, 0.45, 14
SEAT_D0 = 2.2          # walkway width behind the parapet, seats start here
SEAT_END = SEAT_D0 + STEP_D * STEPS
TOP_Z = POD_H + STEP_H * STEPS
UP_H = 5.4             # upper arcade wall height


# ---------------------------------------------------------------- geometry helpers
def mtx(loc=(0, 0, 0), rz=0.0, rx=0.0, ry=0.0, scale=(1, 1, 1)):
    return Matrix.Translation(Vector(loc)) @ Euler((rx, ry, rz)).to_matrix().to_4x4() @ Matrix.Diagonal((*scale, 1))


def add_box(bm, size, m):
    bmesh.ops.create_cube(bm, size=1.0, matrix=m @ Matrix.Diagonal((*size, 1)))


def add_cone(bm, r1, r2, h, m, seg=10, caps=True):
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r1, radius2=r2, depth=h, matrix=m)


def add_prism(bm, pts, depth, m):
    """Outline (x, z) in the local XZ plane, extruded along local y from 0 to `depth`."""
    front = [bm.verts.new(m @ Vector((x, 0, z))) for x, z in pts]
    back = [bm.verts.new(m @ Vector((x, depth, z))) for x, z in pts]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], front[j], back[j], back[i]))


def add_link(bm, m, L=0.075, W=0.045, r=0.009, seg=12, rseg=5):
    """One oval chain link lying in its local XY plane, long axis x."""
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        c = Vector(((L - W) / 2 * (1 if math.cos(a) >= 0 else -1) + W / 2 * math.cos(a) * 0.9, W / 2 * math.sin(a), 0))
        rad = Vector((math.cos(a), math.sin(a), 0))
        rings.append([bm.verts.new(m @ (c + r * (math.cos(b) * rad + Vector((0, 0, math.sin(b))))))
                      for b in np.linspace(0, 2 * math.pi, rseg, endpoint=False)])
    for i in range(seg):
        r0, r1 = rings[i], rings[(i + 1) % seg]
        for k in range(rseg):
            k2 = (k + 1) % rseg
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))


def mesh(name, bm, mat, parent=None, bevel=0.0, smooth=False, loc=(0, 0, 0), rot=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return K.finish(name, bm, mat, parent, loc, rot, bevel, 2, 0, smooth)


def ell(t, d=0.0):
    """Point on the arena ellipse at parameter t, pushed d metres outwards; plus the outward normal."""
    x, y = A * math.cos(t), B * math.sin(t)
    n = Vector((x / A ** 2, y / B ** 2, 0)).normalized()
    return Vector((x, y, 0)) + d * n, n


def ts_even(n, d=0.0):
    """n ellipse parameters spaced by equal arc length on the curve offset by d."""
    fine = np.linspace(0, 2 * math.pi, 4001)
    pts = np.array([tuple(ell(t, d)[0])[:2] for t in fine])
    cum = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
    return list(np.interp(np.linspace(0, cum[-1], n, endpoint=False), cum, fine))


def chord(ts, i, d):
    """Straight wall segment i between consecutive parameters at offset d: midpoint, angle, length, start."""
    p0 = ell(ts[i], d)[0]
    p1 = ell(ts[(i + 1) % len(ts)], d)[0]
    v = p1 - p0
    return (p0 + p1) / 2, math.atan2(v.y, v.x), v.length, p0


def arch_pts(L, H, w, s, n=12):
    """Wall face L x H with an arched opening (half width w, springing height s) open at the bottom."""
    pts = [(-L / 2, 0), (-w, 0), (-w, s)]
    for k in range(1, n):
        a = math.pi - math.pi * k / n
        pts.append((w * math.cos(a), s + w * math.sin(a)))
    pts += [(w, s), (w, 0), (L / 2, 0), (L / 2, H), (-L / 2, H)]
    return pts


def add_loft(bm, ts, profile, closed_profile=False):
    """Sweep a (d, z) profile around the ellipse."""
    rings = []
    for t in ts:
        p, n = ell(t)
        rings.append([bm.verts.new((p.x + d * n.x, p.y + d * n.y, z)) for d, z in profile])
    kk = len(profile)
    for i in range(len(rings)):
        r0, r1 = rings[i], rings[(i + 1) % len(rings)]
        for k in range(kk if closed_profile else kk - 1):
            k2 = (k + 1) % kk
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))


def seat_z(d):
    if d < SEAT_D0:
        return POD_H
    return POD_H + STEP_H * min(STEPS, math.floor((d - SEAT_D0) / STEP_D) + 1)


def facing(t, d):
    """Group placement at ellipse parameter t: local +y points outwards (away from the arena centre)."""
    p, n = ell(t, d)
    return (p.x, p.y, 0), math.degrees(math.atan2(n.y, n.x) - math.pi / 2)


def path(ctrl, n):
    """Open Catmull-Rom curve through control points, n samples."""
    P = [Vector(p) for p in ctrl]
    P = [P[0]] + P + [P[-1]]
    out = []
    segs = len(P) - 3
    for s in range(segs):
        p0, p1, p2, p3 = P[s], P[s + 1], P[s + 2], P[s + 3]
        for k in range(n // segs):
            t = k / (n // segs)
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(P[-2])
    return out


# ---------------------------------------------------------------- layer 1: architecture
SEG_POD = 24
TS_POD = ts_even(SEG_POD)
SEG_UP = 48
TS_UP = ts_even(SEG_UP, SEAT_END)
GATES = []  # (name, centre, rz) of the podium gates, for hotspots


def arena_floor():
    g = group("Arena_Floor")
    bm = bmesh.new()
    nx, ny, W, H = 100, 70, 34.0, 24.0
    nrng = np.random.default_rng(3)
    jitter = nrng.normal(0, 0.006, (ny + 1, nx + 1))
    rows = []
    for j in range(ny + 1):
        y = -H / 2 + H * j / ny
        row = []
        for i in range(nx + 1):
            x = -W / 2 + W * i / nx
            z = (0.018 * math.sin(0.8 * x + 1.3) * math.cos(0.65 * y + 0.4) + 0.012 * math.sin(2.1 * x + 1.7 * y)
                 + jitter[j, i])
            # sand drifts up against the podium wall
            e = (x / A) ** 2 + (y / B) ** 2
            z += max(0.0, e - 0.8) * 0.35
            row.append(bm.verts.new((x, y, z)))
        rows.append(row)
    for j in range(ny):
        for i in range(nx):
            bm.faces.new((rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]))
    mesh("Arena_Floor_sand", bm, CLAY, g, smooth=True)
    return g


def podium():
    g = group("Podium_Wall")
    gg = group("Gates")
    bw, bp, bc, bpar, bgr, bdk, bvs = (bmesh.new() for _ in range(7))
    for i in range(SEG_POD):
        mid, rz, L, p0 = chord(TS_POD, i, 0.0)
        m = mtx(mid, rz)  # local x along the wall, +y into the arena, -y outwards
        if i % 2 == 0:
            big = i in (0, SEG_POD // 2)
            w, s = (1.3, 2.0) if big else (1.0, 1.55)
            add_prism(bw, arch_pts(L + 0.04, POD_H, w, s), -WALL_T, m)
            # voussoir ring standing proud of the face
            for k in range(9):
                a0, a1 = math.pi * k / 9, math.pi * (k + 1) / 9
                pts = [(w * math.cos(a0), s + w * math.sin(a0)), ((w + 0.28) * math.cos(a0), s + (w + 0.28) * math.sin(a0)),
                       ((w + 0.28) * math.cos(a1), s + (w + 0.28) * math.sin(a1)), (w * math.cos(a1), s + w * math.sin(a1))]
                add_prism(bvs, pts, 0.07, m)
            # dark tunnel end and the iron grate
            add_box(bdk, (2 * w + 0.4, 0.1, s + w + 0.4), m @ mtx((0, -WALL_T - 0.6, (s + w + 0.4) / 2)))
            for side in (-1, 1):
                add_box(bdk, (0.1, 0.7, s + w), m @ mtx((side * (w + 0.05), -WALL_T - 0.3, (s + w) / 2)))
            add_box(bdk, (2 * w + 0.2, 0.7, 0.1), m @ mtx((0, -WALL_T - 0.3, s + w + 0.05)))
            gy = -0.35
            x = -w + 0.11
            while x < w - 0.05:
                h = s + math.sqrt(max(w * w - x * x, 0.0)) - 0.02
                add_box(bgr, (0.038, 0.038, h), m @ mtx((x, gy, h / 2)))
                x += 0.2
            for z in (0.35, 1.0, s, s + 0.6 * w):
                hw = w if z <= s else math.sqrt(max(w * w - (z - s) ** 2, 0.0))
                add_box(bgr, (2 * hw - 0.02, 0.03, 0.06), m @ mtx((0, gy + 0.035, z)))
            GATES.append((f"Gate_{i:02d}", mid, rz, w, s))
        else:
            add_box(bw, (L + 0.04, WALL_T, POD_H), m @ mtx((0, -WALL_T / 2, POD_H / 2)))
        # pilaster with base and capital at the segment joint
        mj = mtx(p0, rz)
        add_box(bp, (0.5, 0.22, POD_H - 0.5), mj @ mtx((0, 0.08, 0.25 + (POD_H - 0.5) / 2)))
        add_box(bp, (0.66, 0.34, 0.25), mj @ mtx((0, 0.1, 0.125)))
        add_box(bp, (0.64, 0.32, 0.18), mj @ mtx((0, 0.1, POD_H - 0.44)))
        # cornice and parapet follow the chords
        add_box(bc, (L + 0.1, 0.42, 0.24), m @ mtx((0, 0.08, POD_H - 0.12)))
        add_box(bc, (L + 0.1, 0.3, 0.12), m @ mtx((0, 0.06, POD_H - 0.3)))
        add_box(bpar, (L + 0.06, 0.6, 0.95), m @ mtx((0, -0.22, POD_H + 0.475)))
        add_box(bpar, (L + 0.1, 0.7, 0.1), m @ mtx((0, -0.22, POD_H + 0.95)))
    mesh("Podium_wall", bw, CLAY, g)
    mesh("Podium_pilasters", bp, CLAY, g)
    mesh("Podium_voussoirs", bvs, CLAY, g)
    mesh("Podium_cornice", bc, CLAY, g)
    mesh("Podium_parapet", bpar, CLAY, g)
    mesh("Gates_grates", bgr, CLAY, gg)
    mesh("Gates_tunnels", bdk, CLAY, gg)
    return g


def tribunes():
    g = group("Tribune_Seats")
    bm = bmesh.new()
    prof = [(0.2, POD_H), (SEAT_D0, POD_H)]
    d, z = SEAT_D0, POD_H
    for k in range(STEPS):
        z += STEP_H
        prof.append((d, z))
        d += STEP_D
        prof.append((d + (0.6 if k == STEPS - 1 else 0.0), z))
    add_loft(bm, list(np.linspace(0, 2 * math.pi, 180, endpoint=False)), prof)
    mesh("Tribune_Seats_steps", bm, CLAY, g)
    # back edge (front lip) of each seat as a slightly overhanging nosing
    bn = bmesh.new()
    for k in range(STEPS):
        dd, zz = SEAT_D0 + STEP_D * k, POD_H + STEP_H * (k + 1)
        add_loft(bn, list(np.linspace(0, 2 * math.pi, 180, endpoint=False)),
                 [(dd - 0.05, zz - 0.07), (dd - 0.05, zz + 0.0), (dd + 0.12, zz + 0.0), (dd + 0.12, zz - 0.07)], True)
    mesh("Tribune_Seats_nosing", bn, CLAY, g)
    # outer facade closing the substructure, with two string courses
    bf = bmesh.new()
    ts = list(np.linspace(0, 2 * math.pi, 180, endpoint=False))
    do = SEAT_END + 1.6
    add_loft(bf, ts, [(1.0, 0.0), (do, 0.0), (do, TOP_Z + UP_H)])
    for zc in (POD_H + 0.3, TOP_Z):
        add_loft(bf, ts, [(do, zc - 0.25), (do + 0.25, zc - 0.25), (do + 0.25, zc), (do, zc)], True)
    mesh("Tribune_Outer_facade", bf, CLAY, g)
    return g


def upper_arcade():
    g = group("Upper_Arcade")
    bw, bp, bc, bdk = (bmesh.new() for _ in range(4))
    sill, w, s = 0.55, 0.78, 2.3
    for i in range(SEG_UP):
        mid, rz, L, p0 = chord(TS_UP, i, SEAT_END)
        m = mtx((mid.x, mid.y, TOP_Z), rz)
        add_box(bw, (L + 0.04, 1.2, sill), m @ mtx((0, -0.6, sill / 2)))
        add_prism(bw, arch_pts(L + 0.04, UP_H - sill, w, s), -1.2, m @ mtx((0, 0, sill)))
        add_box(bdk, (2 * w + 0.3, 0.1, s + w + 0.3), m @ mtx((0, -1.25, sill + (s + w + 0.3) / 2)))
        mj = mtx((p0.x, p0.y, TOP_Z), rz)
        add_box(bp, (0.45, 0.2, UP_H - 0.6), mj @ mtx((0, 0.08, (UP_H - 0.6) / 2)))
        add_box(bc, (L + 0.1, 0.4, 0.22), m @ mtx((0, 0.05, UP_H - 0.11)))
        add_box(bc, (L + 0.06, 0.3, 0.14), m @ mtx((0, 0.04, sill + s + w + 0.35)))
        add_box(bc, (L + 0.06, 0.26, 0.16), m @ mtx((0, 0.03, 0.08)))
    mesh("Upper_Arcade_wall", bw, CLAY, g)
    mesh("Upper_Arcade_pilasters", bp, CLAY, g)
    mesh("Upper_Arcade_cornice", bc, CLAY, g)
    mesh("Upper_Arcade_niches", bdk, CLAY, g)
    return g


def vomitorium(name, t, d=5.4):
    loc, rz = facing(t, d)
    g = group(name, loc, rz)
    zf = seat_z(d)
    zt = zf + 3.4
    wv, sv, W, depth = 0.8, 1.35, 3.0, 3.0
    bm, bdk, bs = bmesh.new(), bmesh.new(), bmesh.new()
    add_box(bm, (W, depth + 0.4, zf - POD_H + 0.02), mtx((0, depth / 2 - 0.2, (zf + POD_H) / 2)))
    add_prism(bm, arch_pts(W, zt - zf, wv, sv), depth, mtx((0, 0, zf)))
    add_box(bm, (W + 0.2, 0.35, 0.22), mtx((0, -0.05, zt)))
    for k in range(7):
        a0, a1 = math.pi * k / 7, math.pi * (k + 1) / 7
        pts = [(wv * math.cos(a0), sv + wv * math.sin(a0)), ((wv + 0.25) * math.cos(a0), sv + (wv + 0.25) * math.sin(a0)),
               ((wv + 0.25) * math.cos(a1), sv + (wv + 0.25) * math.sin(a1)), (wv * math.cos(a1), sv + wv * math.sin(a1))]
        add_prism(bm, pts, -0.06, mtx((0, 0, zf)))
    add_box(bdk, (2 * wv + 0.2, 0.1, sv + wv + 0.2), mtx((0, depth - 0.15, zf + (sv + wv + 0.2) / 2)))
    # sloping flank walls running down the seats towards the arena
    for sx in (-1, 1):
        run_ = 2.8
        pts = [(-run_, POD_H), (0.0, POD_H), (0.0, zt + 0.1), (-0.5, zt + 0.1), (-run_, seat_z(d - run_) + 0.9)]
        add_prism(bs, pts, 0.4, mtx((sx * W / 2 + (0.4 if sx > 0 else 0.0), 0, 0), rz=math.pi / 2))
    mesh(f"{name}_block", bm, CLAY, g)
    mesh(f"{name}_dark", bdk, CLAY, g)
    mesh(f"{name}_flanks", bs, CLAY, g)
    return g


def stairs(name, t):
    loc, rz = facing(t, 0.0)
    g = group(name, loc, rz)
    bm, bk = bmesh.new(), bmesh.new()
    wst = 1.5
    n = STEPS * 2
    for k in range(n):
        d0 = SEAT_D0 + STEP_D / 2 * k
        top = POD_H + STEP_H / 2 * (k + 1)
        add_box(bm, (wst, STEP_D / 2 + 0.02, top - POD_H + 0.3), mtx((0, d0 + STEP_D / 4, (top + POD_H - 0.3) / 2)))
    for sx in (-1, 1):
        pts = [(SEAT_D0 - 0.2, POD_H), (SEAT_END, POD_H), (SEAT_END, TOP_Z + 0.35), (SEAT_D0 - 0.2, POD_H + 0.5)]
        add_prism(bk, pts, 0.22, mtx((sx * wst / 2 + (0.22 if sx > 0 else 0.0), 0, 0), rz=math.pi / 2))
    mesh(f"{name}_steps", bm, CLAY, g)
    mesh(f"{name}_kerbs", bk, CLAY, g)
    return g


# ---------------------------------------------------------------- layer 1: arms, armour and traps on the sand
def sword(name, loc, rot, bl=0.58):
    g = group(name, loc)
    g.rotation_euler = rot
    bb = bmesh.new()
    pts = [(-0.028, bl), (-0.023, bl * 0.6), (-0.027, bl * 0.25), (-0.02, 0.07), (0.0, 0.0),
           (0.02, 0.07), (0.027, bl * 0.25), (0.023, bl * 0.6), (0.028, bl)]
    add_prism(bb, pts, 0.008, mtx((0, -0.004, 0)))
    add_box(bb, (0.006, 0.0105, bl * 0.8), mtx((0, 0, bl * 0.5)))  # mid rib
    mesh(f"{name}_blade", bb, CLAY, g, bevel=0.0015)
    bh = bmesh.new()
    add_box(bh, (0.1, 0.042, 0.03), mtx((0, 0, bl + 0.015)))
    add_cone(bh, 0.03, 0.024, 0.02, mtx((0, 0, bl + 0.035)), seg=12)
    bmesh.ops.create_uvsphere(bh, u_segments=14, v_segments=8, radius=0.03, matrix=mtx((0, 0, bl + 0.18), scale=(1, 1, 0.85)))
    add_cone(bh, 0.012, 0.012, 0.03, mtx((0, 0, bl + 0.21)), seg=8)
    bmesh.ops.create_uvsphere(bh, u_segments=10, v_segments=6, radius=0.014, matrix=mtx((0, 0, bl + 0.23)))
    mesh(f"{name}_hilt", bh, CLAY, g, smooth=True)
    bg = bmesh.new()
    add_cone(bg, 0.016, 0.018, 0.11, mtx((0, 0, bl + 0.1)), seg=12)
    for z in (0.065, 0.1, 0.135):
        add_cone(bg, 0.0205, 0.0205, 0.01, mtx((0, 0, bl + z)), seg=12)
    mesh(f"{name}_grip", bg, CLAY, g, smooth=True)
    return g


def helmet(name, loc, rot):
    g = group(name, loc)
    g.rotation_euler = rot
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=14, radius=0.13, matrix=mtx(scale=(1, 1.15, 1.12)))
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.002], context="VERTS")
    dome = mesh(f"{name}_dome", bm, CLAY, g, smooth=True)
    dome.modifiers.new("Thick", "SOLIDIFY").thickness = 0.006
    bb = bmesh.new()
    add_cone(bb, 0.2, 0.145, 0.045, mtx((0, 0, 0.01), scale=(1, 1.12, 1)), seg=28, caps=False)
    brim = mesh(f"{name}_brim", bb, CLAY, g, smooth=True)
    brim.modifiers.new("Thick", "SOLIDIFY").thickness = 0.006
    bc = bmesh.new()
    crest = [(-0.17, 0.06), (-0.12, 0.15), (-0.04, 0.2), (0.06, 0.2), (0.14, 0.16), (0.2, 0.08), (0.18, 0.06),
             (0.12, 0.13), (0.05, 0.15), (-0.04, 0.15), (-0.11, 0.11), (-0.15, 0.04)]
    add_prism(bc, crest, 0.018, mtx((0.009, 0, 0), rz=math.pi / 2))
    # face guard: a grilled visor plate on the front and two cheek plates
    add_box(bc, (0.17, 0.014, 0.13), mtx((0, -0.14, 0.035), rx=0.25))
    for sx in (-1, 1):
        add_box(bc, (0.012, 0.09, 0.1), mtx((sx * 0.12, -0.06, 0.0), rz=sx * 0.3))
    mesh(f"{name}_crest", bc, CLAY, g, bevel=0.003)
    return g


def scutum(name, loc, rot):
    """Curved rectangular legionary shield; origin at the middle of its bottom edge."""
    g = group(name, loc)
    g.rotation_euler = rot
    R, W, Hs = 0.42, 0.66, 1.04

    def S(u, v, off=0.0):
        a = u / R
        return Vector(((R - off) * math.sin(a), R - (R - off) * math.cos(a) - 0.0, v)) - Vector((0, 0, 0))

    grid = [[tuple(S(-W / 2 + W * i / 14, Hs * j / 8)) for i in range(15)] for j in range(9)]
    D.sheet(f"{name}_board", grid, CLAY, g, thickness=0.022, soft=0)
    rim = [S(-W / 2, 0), S(-W / 2, Hs)] + [S(-W / 2 + W * i / 10, Hs) for i in range(1, 10)] + [S(W / 2, Hs), S(W / 2, 0)] + \
          [S(W / 2 - W * i / 10, 0) for i in range(1, 10)] + [S(-W / 2, 0)]
    D.tube(f"{name}_rim", [tuple(p) for p in rim], 0.013, CLAY, g, seg=6)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=10, radius=0.085, matrix=mtx((0, -0.005, Hs / 2), scale=(1, 0.55, 1)))
    add_box(bm, (0.17, 0.012, 0.12), mtx((0, -0.004, Hs / 2)))
    add_box(bm, (0.035, 0.014, Hs - 0.06), mtx((0, -0.006, Hs / 2)))
    mesh(f"{name}_boss", bm, CLAY, g, smooth=True)
    return g


def parma(name, loc, rot, Rr=0.46):
    """Round convex shield; origin at its lowest rim point."""
    g = group(name, loc)
    g.rotation_euler = rot
    Rs = 0.75
    cap0 = math.sqrt(Rs * Rs - Rr * Rr)
    angs = np.linspace(0, 2 * math.pi, 37)
    rows = []
    for j in range(1, 11):
        r = Rr * j / 10
        h = math.sqrt(Rs * Rs - r * r) - cap0
        rows.append([(r * math.cos(a), -h, Rr + r * math.sin(a)) for a in angs])
    D.sheet(f"{name}_board", rows, CLAY, g, thickness=0.014, soft=0)
    D.tube(f"{name}_rim", [(Rr * math.cos(a), 0, Rr + Rr * math.sin(a)) for a in angs], 0.016, CLAY, g, seg=6)
    hb = Rs - cap0
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=10, radius=0.1, matrix=mtx((0, -hb + 0.01, Rr), scale=(1, 0.6, 1)))
    add_cone(bm, 0.16, 0.16, 0.012, mtx((0, -hb + 0.012, Rr), rx=math.pi / 2), seg=24)
    mesh(f"{name}_boss", bm, CLAY, g, smooth=True)
    return g


def manica(name, loc, rz):
    """Segmented arm guard lying on the sand."""
    g = group(name, loc, rz)
    bm = bmesh.new()
    for k in range(7):
        r = 0.05 + 0.006 * k
        add_cone(bm, r, r * 0.93, 0.06, mtx((k * 0.05, 0, r), ry=math.pi / 2), seg=16, caps=False)
    ob = mesh(f"{name}_bands", bm, CLAY, g, smooth=True)
    ob.modifiers.new("Thick", "SOLIDIFY").thickness = 0.004
    return g


def greave(name, loc, rot):
    g = group(name, loc)
    g.rotation_euler = rot
    rows = []
    for j in range(9):
        z = 0.42 * j / 8
        r = 0.065 + 0.02 * math.sin(math.pi * j / 8) - 0.012 * (j / 8)
        rows.append([(r * math.cos(a), -r * math.sin(a), z) for a in np.linspace(0.15 * math.pi, 0.85 * math.pi, 11)])
    D.sheet(f"{name}_plate", rows, CLAY, g, thickness=0.004, soft=1)
    return g


def chain(name, ctrl, link=0.075):
    g = group(name)
    pts = path(ctrl, 200)
    # resample to link spacing
    out, acc = [pts[0]], 0.0
    for a, b in zip(pts, pts[1:]):
        acc += (b - a).length
        if acc >= link * 0.72:
            out.append(b)
            acc = 0.0
    bm = bmesh.new()
    for i in range(len(out) - 1):
        p, q = out[i], out[i + 1]
        d = (q - p).normalized()
        c = (p + q) / 2
        up = i % 2
        c.z = (0.022 if up else 0.009) + c.z
        m = Matrix.Translation(c) @ d.to_track_quat("X", "Z").to_matrix().to_4x4() @ \
            Matrix.Rotation(math.pi / 2 * up + rng.uniform(-0.25, 0.25), 4, "X")
        add_link(bm, m, L=link, W=link * 0.6, r=0.008)
    mesh(f"{name}_links", bm, CLAY, g, smooth=True)
    return g


def spike_board(name, loc, rz):
    g = group(name, loc, rz)
    box(f"{name}_plate", (1.6, 0.5, 0.05), (0, 0, 0.04), CLAY, g, bevel=0.01)
    for sy in (-1, 1):
        box(f"{name}_rail{sy}", (1.66, 0.06, 0.08), (0, sy * 0.25, 0.04), CLAY, g, bevel=0.008)
    bm = bmesh.new()
    for i in range(8):
        for j in range(3):
            x, y = -0.7 + 0.2 * i + rng.uniform(-0.02, 0.02), -0.16 + 0.16 * j + (0.06 if i % 2 else 0) - 0.03
            h = rng.uniform(0.16, 0.24)
            add_cone(bm, 0.024, 0.002, h, mtx((x, y, 0.065 + h / 2), rx=rng.uniform(-0.12, 0.12), ry=rng.uniform(-0.12, 0.12)), seg=8)
    mesh(f"{name}_spikes", bm, CLAY, g, smooth=True)
    return g


def spike_rake(name, loc, rz):
    g = group(name, loc, rz)
    bm = bmesh.new()
    add_box(bm, (1.0, 0.06, 0.05), mtx((0, 0, 0.16)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_cone(bm, 0.015, 0.012, 0.24, mtx((sx * 0.42, sy * 0.08, 0.08), rx=sy * 0.7), seg=8)
    mesh(f"{name}_frame", bm, CLAY, g, bevel=0.004)
    bs = bmesh.new()
    for i in range(9):
        h = rng.uniform(0.2, 0.3)
        add_cone(bs, 0.02, 0.002, h, mtx((-0.44 + 0.11 * i, 0, 0.18 + h / 2), rx=rng.uniform(-0.15, 0.15), ry=rng.uniform(-0.1, 0.1)), seg=8)
    mesh(f"{name}_spikes", bs, CLAY, g, smooth=True)
    return g


TETRA = [Vector((0, 0, 1)), Vector((0.943, 0, -0.333)), Vector((-0.471, 0.816, -0.333)), Vector((-0.471, -0.816, -0.333))]


def add_caltrop(bm, c, size, rz):
    for d in TETRA:
        d = Matrix.Rotation(rz, 3, "Z") @ d
        q = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
        add_cone(bm, size * 0.13, size * 0.01, size, Matrix.Translation(c + d * size / 2) @ q, seg=8)


def caltrops(name, loc, items):
    g = group(name, loc)
    bm = bmesh.new()
    for (x, y, s) in items:
        add_caltrop(bm, Vector((x, y, s * 0.33)), s, rng.uniform(0, 6.28))
    mesh(f"{name}_iron", bm, CLAY, g, smooth=True)
    return g


def add_ell_loft(bm, secs, seg=16):
    """Body loft along local x: sections (x, zc, half_width, half_height[, y]), both ends capped."""
    rings = []
    for s in secs:
        x, zc, w, h = s[:4]
        y = s[4] if len(s) > 4 else 0.0
        rings.append([bm.verts.new((x, y + w * math.cos(a), zc + h * math.sin(a)))
                      for a in np.linspace(0, 2 * math.pi, seg, endpoint=False)])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(seg):
            k2 = (k + 1) % seg
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def add_limb(bm, pts, radii, seg=10, flat=1.0):
    """Tapered tube through points with per-point radius, capped (legs, tail)."""
    pts = [Vector(p) for p in path(pts, 4 * (len(pts) - 1))] if len(pts) > 2 else [Vector(p) for p in pts]
    rr = [float(r) for r in np.interp(np.linspace(0, 1, len(pts)), np.linspace(0, 1, len(radii)), radii)]
    rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = d.cross(Vector((0, 1, 0)))
        a = (a if a.length > 1e-3 else d.orthogonal()).normalized()
        b = d.cross(a).normalized()
        rings.append([bm.verts.new(p + rr[i] * (math.cos(t) * a * flat + math.sin(t) * b))
                      for t in (2 * math.pi * j / seg for j in range(seg))])
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(seg):
            k2 = (k + 1) % seg
            bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def panther(name, loc, rz):
    """A black panther stalking low over the sand, right fore paw lifted mid-step; local +x is where it looks."""
    g = group(name, loc, rz)
    bm = bmesh.new()
    # torso: rump high and round, waist drawn in, deep chest, shoulders hunched up
    add_ell_loft(bm, [(-0.66, 0.50, 0.05, 0.06), (-0.6, 0.50, 0.12, 0.14), (-0.48, 0.50, 0.16, 0.18),
                      (-0.32, 0.48, 0.155, 0.17), (-0.12, 0.45, 0.14, 0.15), (0.08, 0.46, 0.15, 0.17),
                      (0.26, 0.49, 0.165, 0.21), (0.40, 0.51, 0.15, 0.19), (0.50, 0.53, 0.11, 0.13),
                      (0.56, 0.54, 0.07, 0.08)], seg=18)
    # neck stretched forward and down
    add_limb(bm, [(0.40, 0, 0.56), (0.56, 0, 0.57), (0.72, 0, 0.575)], [0.15, 0.12, 0.095], seg=14, flat=0.9)
    # legs: shoulder/hip -> elbow/knee -> wrist/hock -> foot
    add_limb(bm, [(0.32, 0.10, 0.46), (0.27, 0.11, 0.25), (0.35, 0.11, 0.09), (0.41, 0.11, 0.04)],
             [0.11, 0.07, 0.045, 0.042], seg=12)
    add_limb(bm, [(0.32, -0.10, 0.46), (0.40, -0.13, 0.30), (0.55, -0.13, 0.27), (0.63, -0.13, 0.22)],
             [0.11, 0.068, 0.045, 0.042], seg=12)
    for sy in (-1, 1):
        add_limb(bm, [(-0.44, sy * 0.11, 0.47), (-0.24, sy * 0.13, 0.27), (-0.5, sy * 0.12, 0.13), (-0.42, sy * 0.12, 0.04)],
                 [0.125, 0.075, 0.045, 0.04], seg=12)
    # paws: broad and soft
    for (px, py, pz, ry) in [(0.45, 0.11, 0.035, 0.0), (0.68, -0.13, 0.21, -0.6), (-0.36, 0.12, 0.035, 0.0), (-0.36, -0.12, 0.035, 0.0)]:
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=7, radius=1.0, matrix=mtx((px, py, pz), ry=ry, scale=(0.075, 0.055, 0.035)))
    # tail sweeping low behind, tip curling up
    add_limb(bm, [(-0.6, 0, 0.53), (-0.8, 0.03, 0.40), (-1.0, 0.08, 0.24), (-1.2, 0.15, 0.13), (-1.4, 0.18, 0.12), (-1.55, 0.15, 0.2)],
             [0.045, 0.04, 0.035, 0.03, 0.027, 0.022], seg=10)
    K.finish(f"{name}_body", bm, CLAY, g, (0, 0, 0), (0, 0, 0), 0.0, 2, 1, True)
    # head: broad skull narrowing to the muzzle, carried low
    bh = bmesh.new()
    add_ell_loft(bh, [(0.66, 0.57, 0.08, 0.085), (0.72, 0.585, 0.12, 0.11), (0.79, 0.585, 0.125, 0.105),
                      (0.86, 0.565, 0.10, 0.085), (0.92, 0.545, 0.078, 0.066), (0.96, 0.535, 0.056, 0.05),
                      (0.985, 0.535, 0.03, 0.03)], seg=16)
    for sy in (-1, 1):  # whisker pads and jaw
        bmesh.ops.create_uvsphere(bh, u_segments=10, v_segments=6, radius=1.0, matrix=mtx((0.945, sy * 0.03, 0.515), scale=(0.04, 0.035, 0.032)))
    bmesh.ops.create_uvsphere(bh, u_segments=10, v_segments=6, radius=1.0, matrix=mtx((0.89, 0, 0.49), scale=(0.07, 0.055, 0.03)))
    for sy in (-1, 1):  # rounded ears, turned forward
        add_cone(bh, 0.055, 0.016, 0.07, mtx((0.74, sy * 0.09, 0.68), rx=-sy * 0.45, ry=-0.15, scale=(0.55, 1, 1)), seg=10)
    K.finish(f"{name}_head", bh, CLAY, g, (0, 0, 0), (0, 0, 0), 0.0, 2, 1, True)
    be = bmesh.new()
    for sy in (-1, 1):
        bmesh.ops.create_uvsphere(be, u_segments=10, v_segments=6, radius=0.016, matrix=mtx((0.912, sy * 0.05, 0.598), scale=(0.8, 1, 0.75)))
    mesh(f"{name}_eyes", be, CLAY, g, smooth=True)
    bn = bmesh.new()
    bmesh.ops.create_uvsphere(bn, u_segments=10, v_segments=6, radius=1.0, matrix=mtx((0.99, 0, 0.55), scale=(0.02, 0.03, 0.016)))
    mesh(f"{name}_nose", bn, CLAY, g, smooth=True)
    return g


PANTHER_LOC, PANTHER_RZ = (0.2, 3.5, 0.01), -25


def form():
    arena_floor()
    podium()
    tribunes()
    upper_arcade()
    for i, t in enumerate([math.pi / 2 - 0.42, math.pi / 2 + 0.42, -math.pi / 2 - 0.42, -math.pi / 2 + 0.42, 0.0, math.pi]):
        vomitorium(f"Vomitorium_{i + 1}", t)
    stairs("Stairs_North", math.pi / 2)
    stairs("Stairs_South", -math.pi / 2)
    # training points on the sand (viewer stands at -y looking at the far side)
    scutum("Shield_Scutum", (-2.7, 1.5, 0.04), (-1.0, 0.28, 0.32))
    helmet("Helmet_West", (-3.75, 1.05, 0.03), (0.25, -0.45, 0.6))
    manica("Manica_West", (-4.4, 0.55, 0.0), 20)
    parma("Shield_Parma", (2.3, 1.75, 0.0), (-1.0, 0.12, -0.25))
    helmet("Helmet_East", (3.55, 1.2, 0.03), (0.2, 0.5, -0.4))
    greave("Greave_East", (3.2, 2.15, 0.07), (math.pi / 2, 0, 1.1))
    sword("Sword_1", (-1.7, -0.6, -0.13), (0.12, 0.38, 0.3))
    sword("Sword_2", (0.55, 0.75, -0.14), (0.04, -0.06, 0.1))
    sword("Sword_3", (4.7, 1.6, -0.13), (0.1, 0.3, -0.2))
    sword("Sword_4", (6.0, 2.8, -0.12), (0.05, 0.42, 0.4))
    sword("Sword_5", (-5.3, 2.4, -0.12), (0.1, -0.22, 0.2))
    sword("Sword_6", (-1.2, -2.4, 0.03), (math.pi / 2, 0, -1.25))
    sword("Sword_7", (4.4, -1.7, 0.03), (math.pi / 2, 0, 1.45))
    spike_board("Trap_SpikeBoard", (4.7, -0.3, 0.0), -8)
    spike_rake("Trap_SpikeRake", (-0.6, 2.5, 0.0), 6)
    caltrops("Trap_Caltrops", (-5.4, -0.6, 0.0), [(0, 0, 0.32), (0.6, 0.35, 0.12), (-0.45, 0.5, 0.11), (0.3, -0.55, 0.12),
                                                 (-0.7, -0.3, 0.1)])
    chain("Chain_1", [(-6.2, -1.9, 0), (-5.2, -1.6, 0), (-4.2, -2.2, 0), (-3.2, -1.9, 0)])
    chain("Chain_2", [(3.0, -0.6, 0), (3.6, -0.2, 0), (4.0, -0.9, 0), (3.85, -1.3, 0)])
    chain("Chain_3", [(-3.6, 0.35, 0), (-3.0, 0.6, 0), (-2.4, 0.4, 0), (-1.9, 0.65, 0)])
    chain("Chain_4", [(-0.6, 1.7, 0), (0.0, 1.95, 0), (0.5, 1.65, 0), (1.2, 1.9, 0)])
    panther("Panther", PANTHER_LOC, PANTHER_RZ)


WEAPONS = [f"Sword_{i}" for i in range(1, 8)]
HELMETS = ["Helmet_West", "Helmet_East"]
CHAINS = [f"Chain_{i}" for i in range(1, 5)]
TRAPS = ["Trap_SpikeBoard", "Trap_SpikeRake", "Trap_Caltrops"]
VOMS = [f"Vomitorium_{i}" for i in range(1, 7)]


def colour():
    sand = K.plain("SandFlat", srgb(0.80, 0.68, 0.52), 0.95)
    stone = K.plain("StoneFlat", srgb(0.68, 0.60, 0.49), 0.85)
    stone_dk = K.plain("StoneDarkFlat", srgb(0.60, 0.52, 0.42), 0.85)
    seat = K.plain("SeatFlat", srgb(0.64, 0.57, 0.47), 0.85)
    void = K.plain("VoidFlat", srgb(0.06, 0.05, 0.045), 1.0)
    rust = K.plain("RustFlat", srgb(0.30, 0.20, 0.14), 0.7, metal=0.4)
    steel = K.plain("SteelFlat", srgb(0.62, 0.60, 0.57), 0.4, metal=0.9)
    iron = K.plain("IronFlat", srgb(0.28, 0.24, 0.21), 0.55, metal=0.8)
    grip = K.plain("GripFlat", srgb(0.36, 0.23, 0.14), 0.7)
    paint("Arena_Floor", sand)
    paint("Podium_Wall", stone)
    paint("Podium_Wall", stone_dk, only="pilasters")
    paint("Podium_Wall", stone_dk, only="cornice")
    paint("Gates", rust, only="grates")
    paint("Gates", void, only="tunnels")
    paint("Tribune_Seats", seat)
    paint("Tribune_Seats", stone, only="facade")
    paint("Upper_Arcade", stone)
    paint("Upper_Arcade", stone_dk, only="pilasters")
    paint("Upper_Arcade", void, only="niches")
    for v in VOMS:
        paint(v, stone)
        paint(v, void, only="dark")
    for s in ("Stairs_North", "Stairs_South"):
        paint(s, seat)
        paint(s, stone_dk, only="kerbs")
    for s in WEAPONS:
        paint(s, steel, only="blade")
        paint(s, iron, only="hilt")
        paint(s, grip, only="grip")
    paint("Shield_Scutum", K.plain("ScutumFlat", srgb(0.55, 0.50, 0.46), 0.5, metal=0.7))
    paint("Shield_Scutum", iron, only="rim")
    paint("Shield_Parma", K.plain("ParmaFlat", srgb(0.58, 0.58, 0.58), 0.45, metal=0.85))
    paint("Shield_Parma", iron, only="rim")
    for h in HELMETS + ["Manica_West", "Greave_East"]:
        paint(h, steel)
    for c in CHAINS + TRAPS:
        paint(c, rust)
    paint("Panther", K.plain("PantherFlat", srgb(0.09, 0.08, 0.10), 0.6))
    paint("Panther", K.plain("PantherEyeFlat", srgb(0.85, 0.62, 0.18), 0.2), only="eyes")
    paint("Panther", K.plain("PantherNoseFlat", srgb(0.04, 0.035, 0.04), 0.4), only="nose")


def panther_fur(name):
    """Black panther coat: near-black with plum, slate-blue and rust glints, ghost rosettes, soft sheen."""
    m = K.plain(name, srgb(0.08, 0.07, 0.09), rough=0.55)
    nt, b = K._bsdf(m)
    co = K._coords(nt, 1.0)
    nz = _node(nt, "ShaderNodeTexNoise", Scale=9.0, Detail=6.0, Roughness=0.6)
    nt.links.new(co, nz.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.3, srgb(0.025, 0.022, 0.03)
    els[1].position, els[1].color = 0.72, srgb(0.15, 0.11, 0.15)
    e = els.new(0.5)
    e.color = srgb(0.07, 0.075, 0.10)
    e = els.new(0.62)
    e.color = srgb(0.13, 0.07, 0.05)
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    vor = _node(nt, "ShaderNodeTexVoronoi", Scale=14.0)
    vor.feature = "DISTANCE_TO_EDGE"
    nt.links.new(co, vor.inputs["Vector"])
    ros = nt.nodes.new("ShaderNodeMapRange")
    ros.inputs["From Min"].default_value, ros.inputs["From Max"].default_value = 0.0, 0.06
    ros.inputs["To Min"].default_value, ros.inputs["To Max"].default_value = 0.55, 1.0
    nt.links.new(vor.outputs["Distance"], ros.inputs["Value"])
    mix = _node(nt, "ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    nt.links.new(ramp.outputs["Color"], mix.inputs["A"])
    nt.links.new(ros.outputs["Result"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    for sock, val in (("Sheen Weight", 0.15), ("Sheen Roughness", 0.5), ("Coat Weight", 0.05)):
        if sock in b.inputs:
            b.inputs[sock].default_value = val
    if "Sheen Tint" in b.inputs:
        b.inputs["Sheen Tint"].default_value = srgb(0.55, 0.55, 0.7)
    fine = _node(nt, "ShaderNodeTexNoise", Scale=180.0, Detail=2.0)
    fine.inputs["Distortion"].default_value = 2.0
    nt.links.new(co, fine.inputs["Vector"])
    K._bump(nt, b, fine.outputs["Fac"], 0.25)
    return m


def _node(nt, kind, **inputs):
    n = nt.nodes.new(kind)
    for k, v in inputs.items():
        n.inputs[k].default_value = v
    return n


def _math(nt, op, a, b):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    for i, v in enumerate((a, b)):
        if isinstance(v, (int, float)):
            n.inputs[i].default_value = v
        else:
            nt.links.new(v, n.inputs[i])
    return n.outputs[0]


def ashlar(name, c1, c2, mortar, row=0.6, width=1.2, dirt=0.45):
    """Large weathered stone blocks laid around the ellipse (world position -> arc length x height)."""
    m = K.plain(name, c1, rough=0.9)
    nt, b = K._bsdf(m)
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geo.outputs["Position"], sep.inputs[0])
    ang = _math(nt, "ARCTAN2", _math(nt, "DIVIDE", sep.outputs[1], B), _math(nt, "DIVIDE", sep.outputs[0], A))
    comb = nt.nodes.new("ShaderNodeCombineXYZ")
    nt.links.new(_math(nt, "MULTIPLY", ang, 14.0), comb.inputs[0])
    nt.links.new(sep.outputs[2], comb.inputs[1])
    br = _node(nt, "ShaderNodeTexBrick", Color1=c1, Color2=c2, Mortar=mortar, Scale=1.0, **{
        "Mortar Size": 0.018, "Mortar Smooth": 0.3, "Bias": 0.0, "Brick Width": width, "Row Height": row})
    br.offset, br.offset_frequency = 0.5, 2
    nt.links.new(comb.outputs[0], br.inputs["Vector"])
    nz = _node(nt, "ShaderNodeTexNoise", Scale=2.5, Detail=8.0, Roughness=0.6)
    nt.links.new(geo.outputs["Position"], nz.inputs["Vector"])
    big = _node(nt, "ShaderNodeTexNoise", Scale=0.25, Detail=3.0)
    nt.links.new(geo.outputs["Position"], big.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = srgb(0.45, 0.40, 0.33)
    ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
    ramp.color_ramp.elements[0].position = 0.3
    ramp.color_ramp.elements[1].position = 0.65
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    mix = _node(nt, "ShaderNodeMix", Factor=dirt)
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    nt.links.new(br.outputs["Color"], mix.inputs["A"])
    nt.links.new(ramp.outputs["Color"], mix.inputs["B"])
    mix2 = _node(nt, "ShaderNodeMix")
    mix2.data_type, mix2.blend_type = "RGBA", "OVERLAY"
    nt.links.new(big.outputs["Fac"], mix2.inputs["Factor"])
    nt.links.new(mix.outputs["Result"], mix2.inputs["A"])
    mix2.inputs["B"].default_value = srgb(0.55, 0.47, 0.37)
    nt.links.new(mix2.outputs["Result"], b.inputs["Base Color"])
    h = _math(nt, "ADD", _math(nt, "MULTIPLY", _math(nt, "SUBTRACT", 1.0, br.outputs["Fac"]), 0.7),
              _math(nt, "MULTIPLY", nz.outputs["Fac"], 0.5))
    K._bump(nt, b, h, 0.55)
    return m


def sand(name):
    m = K.plain(name, srgb(0.80, 0.68, 0.52), rough=0.97)
    nt, b = K._bsdf(m)
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    nz = _node(nt, "ShaderNodeTexNoise", Scale=0.35, Detail=6.0, Roughness=0.55)
    nt.links.new(geo.outputs["Position"], nz.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.3, srgb(0.56, 0.44, 0.31)
    els[1].position, els[1].color = 0.7, srgb(0.74, 0.62, 0.46)
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    fine = _node(nt, "ShaderNodeTexNoise", Scale=60.0, Detail=4.0)
    nt.links.new(geo.outputs["Position"], fine.inputs["Vector"])
    vor = _node(nt, "ShaderNodeTexVoronoi", Scale=2.2)
    nt.links.new(geo.outputs["Position"], vor.inputs["Vector"])
    mix = _node(nt, "ShaderNodeMix", Factor=0.25)
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    nt.links.new(ramp.outputs["Color"], mix.inputs["A"])
    nt.links.new(fine.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    h = _math(nt, "ADD", fine.outputs["Fac"], _math(nt, "MULTIPLY", vor.outputs["Distance"], 1.6))
    K._bump(nt, b, h, 0.45)
    return m


def aged_metal(name, clean, rusty, amount=0.5, scale=14.0, rough=(0.3, 0.85), metal=0.9):
    """Metal with patches of rust/patina: noise picks between clean and rusty colour, roughness and metalness."""
    m = K.plain(name, clean, rough=rough[0], metal=metal)
    nt, b = K._bsdf(m)
    nz = _node(nt, "ShaderNodeTexNoise", Scale=1.0, Detail=10.0, Roughness=0.65)
    nt.links.new(K._coords(nt, scale), nz.inputs["Vector"])
    lo = 0.62 - 0.25 * amount
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = lo, clean
    els[1].position, els[1].color = lo + 0.12, rusty
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    for socket, (a, c) in (("Roughness", rough), ("Metallic", (metal, 0.25))):
        mr = _node(nt, "ShaderNodeMapRange", **{"From Min": lo, "From Max": lo + 0.12, "To Min": a, "To Max": c})
        nt.links.new(nz.outputs["Fac"], mr.inputs["Value"])
        nt.links.new(mr.outputs["Result"], b.inputs[socket])
    K._bump(nt, b, nz.outputs["Fac"], 0.25)
    return m


def scutum_surface(u, v, off):
    R = 0.42
    a = u / R
    return Vector(((R + off) * math.sin(a), R - (R + off) * math.cos(a), v))


def material():
    stone = ashlar("Ashlar", srgb(0.70, 0.62, 0.50), srgb(0.62, 0.54, 0.43), srgb(0.42, 0.36, 0.29), 0.6, 1.25)
    stone_dk = ashlar("AshlarDark", srgb(0.62, 0.54, 0.43), srgb(0.55, 0.48, 0.38), srgb(0.36, 0.31, 0.25), 0.6, 0.9, 0.6)
    seat = ashlar("SeatStone", srgb(0.66, 0.59, 0.48), srgb(0.58, 0.51, 0.41), srgb(0.38, 0.33, 0.27), STEP_H, 1.6)
    void = aged_metal("TunnelGloom", srgb(0.05, 0.045, 0.04), srgb(0.09, 0.075, 0.06), 0.5, 3.0, (0.95, 1.0), 0.0)
    rust = aged_metal("RustyIron", srgb(0.20, 0.17, 0.15), srgb(0.38, 0.20, 0.10), 0.7, 18.0, (0.5, 0.95), 0.8)
    steel = aged_metal("BladeSteel", srgb(0.66, 0.65, 0.62), srgb(0.42, 0.30, 0.20), 0.25, 9.0, (0.22, 0.8), 1.0)
    iron = aged_metal("HiltIron", srgb(0.30, 0.27, 0.24), srgb(0.36, 0.22, 0.13), 0.45, 25.0, (0.4, 0.9), 0.85)
    armour = aged_metal("ArmourSteel", srgb(0.52, 0.52, 0.52), srgb(0.36, 0.27, 0.20), 0.35, 7.0, (0.28, 0.8), 1.0)
    scut = aged_metal("ScutumPlate", srgb(0.56, 0.50, 0.46), srgb(0.40, 0.26, 0.18), 0.35, 5.0, (0.32, 0.8), 0.9)
    bronze = aged_metal("Bronze", srgb(0.62, 0.45, 0.26), srgb(0.33, 0.38, 0.30), 0.3, 12.0, (0.3, 0.7), 1.0)
    grip = K.wood("GripWood", srgb(0.42, 0.27, 0.15), srgb(0.24, 0.14, 0.08), scale=40, rough=0.6)
    M.update({"stone": stone, "stone_dk": stone_dk, "seat": seat, "void": void, "rust": rust, "steel": steel,
              "iron": iron, "armour": armour, "bronze": bronze, "grip": grip})
    paint("Arena_Floor", sand("ArenaSand"))
    paint("Podium_Wall", stone)
    for part in ("pilasters", "cornice", "voussoirs"):
        paint("Podium_Wall", stone_dk, only=part)
    paint("Gates", rust, only="grates")
    paint("Gates", void, only="tunnels")
    paint("Tribune_Seats", seat)
    paint("Tribune_Seats", stone, only="facade")
    paint("Tribune_Seats", stone_dk, only="nosing")
    paint("Upper_Arcade", stone)
    paint("Upper_Arcade", stone_dk, only="pilasters")
    paint("Upper_Arcade", stone_dk, only="cornice")
    paint("Upper_Arcade", void, only="niches")
    for v in VOMS:
        paint(v, stone)
        paint(v, void, only="dark")
        paint(v, stone_dk, only="flanks")
    for s in ("Stairs_North", "Stairs_South"):
        paint(s, seat)
        paint(s, stone_dk, only="kerbs")
    for s in WEAPONS:
        paint(s, steel, only="blade")
        paint(s, iron, only="hilt")
        paint(s, grip, only="grip")
    paint("Shield_Scutum", scut)
    paint("Shield_Scutum", iron, only="rim")
    paint("Shield_Scutum", armour, only="boss")
    paint("Shield_Parma", armour)
    paint("Shield_Parma", iron, only="rim")
    paint("Shield_Parma", bronze, only="boss")
    for h in HELMETS:
        paint(h, armour)
        paint(h, iron, only="crest")
    paint("Manica_West", armour)
    paint("Greave_East", bronze)
    for c in CHAINS + TRAPS:
        paint(c, rust)
    # scutum emblem: an eagle's spread wings and four thunderbolts, raised in darker metal
    sg = bpy.data.objects["Shield_Scutum"]
    emb = aged_metal("EmblemMetal", srgb(0.70, 0.66, 0.60), srgb(0.45, 0.36, 0.28), 0.2, 10.0, (0.25, 0.6), 1.0)
    Hs = 1.04
    for sx in (-1, 1):
        for f in range(7):
            a = math.radians(15 + f * 11)
            ln = 0.2 - 0.016 * f
            pts = [scutum_surface(sx * (0.09 + ln * k / 5 * math.cos(a)), Hs / 2 + 0.03 + ln * k / 5 * math.sin(a) - 0.04 * (k / 5) ** 2, 0.026)
                   for k in range(6)]
            D.tube(f"Shield_Scutum_wing{sx}_{f}", [tuple(p) for p in pts], 0.007, emb, sg, seg=5)
        for sz in (-1, 1):
            zig = [(0.06, 0.12), (0.12, 0.17), (0.1, 0.22), (0.18, 0.3), (0.16, 0.34), (0.25, 0.42)]
            pts = [scutum_surface(sx * u, Hs / 2 + sz * v, 0.026) for u, v in zig]
            D.tube(f"Shield_Scutum_bolt{sx}{sz}", [tuple(p) for p in pts], 0.006, emb, sg, seg=5)
    fur = panther_fur("PantherFur")
    paint("Panther", fur)
    eye = K.plain("PantherEye", srgb(0.88, 0.64, 0.16), 0.08)
    nt, b = K._bsdf(eye)
    if "Coat Weight" in b.inputs:
        b.inputs["Coat Weight"].default_value = 1.0
    paint("Panther", eye, only="eyes")
    paint("Panther", K.plain("PantherNose", srgb(0.05, 0.04, 0.045), 0.35), only="nose")
    pg = bpy.data.objects["Shield_Parma"]
    Rr, Rs = 0.46, 0.75
    cap0 = math.sqrt(Rs * Rs - Rr * Rr)
    for i, r in enumerate((0.21, 0.38)):
        h = math.sqrt(Rs * Rs - r * r) - cap0 + 0.012
        D.tube(f"Shield_Parma_ring{i}", [(r * math.cos(a), -h, Rr + r * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 41)],
               0.008, emb, pg, seg=5)


def light():
    scene = bpy.context.scene
    world = bpy.data.worlds.new("ArenaWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.78, 0.80, 0.84)
    bg.inputs["Strength"].default_value = 0.9
    # hot afternoon sun from behind the far right stands: long shadows fall towards the viewer's left
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy, sun.color, sun.angle = 5.0, (1.0, 0.86, 0.66), math.radians(1.2)
    so = K.link(bpy.data.objects.new("Sun", sun))
    so.location = (32, 6, 38)
    look_at(so, (0, 0, 0))
    # warm bounce from the sunlit sand onto the shaded podium wall and the weapons
    for name, loc, size, tgt, power in [
        ("SandBounceNorth", (0, 2, 0.4), (22, 10), (0, 9, 2.5), 900),
        ("SandBounceSouth", (0, -2, 0.4), (22, 10), (0, -9, 2.5), 700),
    ]:
        a = bpy.data.lights.new(name, "AREA")
        a.shape, a.size, a.size_y, a.energy, a.color = "RECTANGLE", size[0], size[1], power, (1.0, 0.82, 0.62)
        ao = K.link(bpy.data.objects.new(name, a))
        ao.location = loc
        look_at(ao, tgt)
        ao.visible_camera = False
    # soft fill from the open sky above the arena
    sky = bpy.data.lights.new("SkyFill", "AREA")
    sky.shape, sky.size, sky.size_y, sky.energy, sky.color = "ELLIPSE", 28, 20, 1500, (0.85, 0.9, 1.0)
    ko = K.link(bpy.data.objects.new("SkyFill", sky))
    ko.location = (0, 0, 22)
    look_at(ko, (0, 0, 0))


STUCK = [("Sword_1", -1.7, -0.6), ("Sword_2", 0.55, 0.75), ("Sword_3", 4.7, 1.6), ("Sword_4", 6.0, 2.8), ("Sword_5", -5.3, 2.4)]


def rocks(name, count, rmin, rmax, mat, area=(-12, 12, -8, 8), avoid=()):
    g = group(name)
    bm = bmesh.new()
    nr = np.random.default_rng(len(name) * 7 + count)
    placed = 0
    while placed < count:
        x, y = nr.uniform(area[0], area[1]), nr.uniform(area[2], area[3])
        if (x / A) ** 2 + (y / B) ** 2 > 0.85 or any((x - ax) ** 2 + (y - ay) ** 2 < ar ** 2 for ax, ay, ar in avoid):
            continue
        r = nr.uniform(rmin, rmax)
        res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0, matrix=mtx(
            (x, y, r * 0.25), rz=nr.uniform(0, 6.3), rx=nr.uniform(-0.3, 0.3),
            scale=(r * nr.uniform(0.9, 1.4), r * nr.uniform(0.7, 1.1), r * nr.uniform(0.45, 0.75))))
        for v in res["verts"]:
            v.co += Vector(nr.normal(0, r * 0.13, 3))
        placed += 1
    mesh(f"{name}_mesh", bm, mat, g, smooth=False)
    return g


def detail():
    rock = aged_metal("RockLimestone", srgb(0.70, 0.62, 0.52), srgb(0.52, 0.45, 0.36), 0.5, 6.0, (0.85, 0.95), 0.0)
    dark = aged_metal("Grit", srgb(0.10, 0.08, 0.07), srgb(0.14, 0.11, 0.09), 0.5, 6.0, (0.9, 1.0), 0.0)
    sandm = bpy.data.materials["ArenaSand"]
    keep = [(x, y, 0.5) for _, x, y in STUCK] + [(-2.7, 1.7, 0.8), (2.3, 1.9, 0.8), (4.7, -0.3, 1.0), (-0.6, 2.5, 0.7)]
    rocks("Rocks_Large", 26, 0.09, 0.2, rock, avoid=keep)
    rocks("Rocks_Small", 140, 0.02, 0.06, rock, avoid=keep)
    rocks("Rocks_Dark", 60, 0.015, 0.04, dark)
    # sand heaped around the blades driven into the ground
    bm = bmesh.new()
    for _, x, y in STUCK:
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=6, radius=1.0,
                                  matrix=mtx((x, y, -0.01), scale=(0.16, 0.14, 0.04)))
    mesh("Sand_Mounds", bm, sandm, bpy.data.objects["Arena_Floor"], smooth=True)
    # rivets around the round shield, holes in the helmet visors
    pg = bpy.data.objects["Shield_Parma"]
    Rr, Rs = 0.46, 0.75
    cap0 = math.sqrt(Rs * Rs - Rr * Rr)
    bm = bmesh.new()
    for k in range(18):
        a = 2 * math.pi * k / 18
        r = 0.425
        h = math.sqrt(Rs * Rs - r * r) - cap0 + 0.008
        bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=4, radius=0.011, matrix=mtx((r * math.cos(a), -h, Rr + r * math.sin(a))))
    for k in range(8):
        a = 2 * math.pi * k / 8
        bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=4, radius=0.01,
                                  matrix=mtx((0.135 * math.cos(a), -(Rs - cap0) + 0.005, Rr + 0.135 * math.sin(a))))
    mesh("Shield_Parma_rivets", bm, M["bronze"], pg, smooth=True)
    for h in HELMETS:
        hg = bpy.data.objects[h]
        bm = bmesh.new()
        vm = mtx((0, -0.14, 0.035), rx=0.25)
        for i in range(5):
            for j in range(4):
                add_box(bm, (0.016, 0.006, 0.016), vm @ mtx((-0.056 + 0.028 * i, -0.006, -0.042 + 0.028 * j)))
        mesh(f"{h}_visorholes", bm, dark, hg)
        bm = bmesh.new()
        for i in range(10):
            a = math.pi * (0.1 + 0.8 * i / 9)
            bmesh.ops.create_uvsphere(bm, u_segments=6, v_segments=4, radius=0.007,
                                      matrix=mtx((0.19 * math.cos(a), -0.19 * 1.12 * math.sin(a), 0.03)))
        mesh(f"{h}_rivets", bm, M["bronze"], hg, smooth=True)
    # a broken spear, a dagger, scattered caltrops and a chain stake
    sp = group("Spear_Broken", (-3.4, -1.0, 0.025), -30)
    cyl("Spear_Broken_shaft", 0.016, 1.3, (0, 0, 0), K.wood("SpearAsh", srgb(0.55, 0.42, 0.28), srgb(0.40, 0.29, 0.18), 30),
        sp, rot=(0, math.pi / 2, 0), seg=10)
    cyl("Spear_Broken_socket", 0.022, 0.1, (0.68, 0, 0), M["iron"], sp, r2=0.017, rot=(0, math.pi / 2, 0), seg=10)
    bm = bmesh.new()
    add_prism(bm, [(0, -0.03), (0.06, -0.035), (0.26, 0), (0.06, 0.035), (0, 0.03)], 0.01, mtx((0.73, 0.005, 0), rx=math.pi / 2))
    mesh("Spear_Broken_head", bm, M["steel"], sp, bevel=0.002)
    sword("Dagger_Pugio", (1.6, -1.2, 0.03), (math.pi / 2, 0, 0.6), bl=0.22)
    paint("Dagger_Pugio", M["steel"], only="blade")
    paint("Dagger_Pugio", M["bronze"], only="hilt")
    paint("Dagger_Pugio", M["grip"], only="grip")
    caltrops("Caltrops_Scatter", (0, 0, 0), [(3.4, -1.1, 0.1), (5.8, 0.4, 0.11), (2.1, 0.2, 0.09), (-1.1, 1.1, 0.1),
                                             (-4.2, -0.2, 0.1), (5.4, -1.2, 0.09), (0.2, -1.4, 0.1)])
    paint("Caltrops_Scatter", M["rust"])
    st = group("Chain_Stake", (-6.3, -1.95, 0))
    cyl("Chain_Stake_post", 0.05, 0.6, (0, 0, 0.2), K.wood("StakeOak", srgb(0.42, 0.30, 0.20), srgb(0.28, 0.19, 0.12), 20),
        st, r2=0.04, seg=12)
    bm = bmesh.new()
    add_link(bm, mtx((0.06, 0, 0.42), rx=math.pi / 2), L=0.13, W=0.13, r=0.012)
    add_cone(bm, 0.056, 0.056, 0.05, mtx((0, 0, 0.42)), seg=12)
    mesh("Chain_Stake_ring", bm, M["rust"], st, smooth=True)
    # iron torch brackets on the far podium wall between the gates
    tb = group("Torch_Brackets")
    bm, bw_ = bmesh.new(), bmesh.new()
    for i in range(1, SEG_POD, 2):
        mid, rz, L, p0 = chord(TS_POD, i, 0.0)
        if mid.y < 4:
            continue
        m = mtx(mid, rz)
        add_box(bm, (0.12, 0.04, 0.2), m @ mtx((0, 0.02, 2.6)))
        add_box(bm, (0.03, 0.22, 0.03), m @ mtx((0, 0.13, 2.55)))
        add_cone(bm, 0.07, 0.04, 0.12, m @ mtx((0, 0.25, 2.62)), seg=10)
        add_cone(bw_, 0.03, 0.035, 0.3, m @ mtx((0, 0.25, 2.75)), seg=8)
    mesh("Torch_Brackets_iron", bm, M["rust"], tb)
    mesh("Torch_Brackets_wood", bw_, dark, tb, smooth=True)
    # the panther: whiskers fanning from the muzzle, claws out on the lifted paw, a trail of paw prints
    pn = bpy.data.objects["Panther"]
    bm = bmesh.new()
    for sy in (-1, 1):
        for k in range(5):
            p0 = Vector((0.96, sy * 0.055, 0.51 + 0.006 * k))
            tip = p0 + Vector((-0.03 + 0.015 * k, sy * 0.09, -0.02 + 0.012 * k))
            add_cone(bm, 0.0015, 0.0003, (tip - p0).length,
                     Matrix.Translation((p0 + tip) / 2) @ (tip - p0).to_track_quat("Z", "Y").to_matrix().to_4x4(), seg=4)
    mesh("Panther_whiskers", bm, K.plain("PantherWhisker", srgb(0.52, 0.50, 0.48), 0.5), pn)
    bm = bmesh.new()
    pm = mtx((0.68, -0.13, 0.21), ry=-0.6)
    for k in range(4):
        y = -0.033 + 0.022 * k
        add_cone(bm, 0.007, 0.0008, 0.035, pm @ mtx((0.075, y, -0.006), ry=math.pi / 2 + 0.5), seg=6)
    mesh("Panther_claws", bm, K.plain("PantherClaw", srgb(0.78, 0.74, 0.66), 0.35), pn, smooth=True)
    prints = aged_metal("PawPrintSand", srgb(0.47, 0.36, 0.25), srgb(0.42, 0.32, 0.22), 0.5, 20.0, (0.97, 1.0), 0.0)
    bm = bmesh.new()
    for k in range(6):
        x = -1.0 - 0.42 * k
        y = (0.11 if k % 2 else -0.11) + 0.05 * k
        wx, wy = 0.2 + x * math.cos(math.radians(PANTHER_RZ)) - y * math.sin(math.radians(PANTHER_RZ)), \
            3.5 + x * math.sin(math.radians(PANTHER_RZ)) + y * math.cos(math.radians(PANTHER_RZ))
        zf = 0.018 * math.sin(0.8 * wx + 1.3) * math.cos(0.65 * wy + 0.4) + 0.012 * math.sin(2.1 * wx + 1.7 * wy)
        add_cone(bm, 0.05, 0.04, 0.016, mtx((wx, wy, zf), rz=math.radians(PANTHER_RZ), scale=(1.2, 1, 1)), seg=12)
        for j in range(4):
            a = math.radians(PANTHER_RZ) + (-0.7 + 0.47 * j)
            add_cone(bm, 0.017, 0.014, 0.016, mtx((wx + 0.075 * math.cos(a), wy + 0.075 * math.sin(a), zf)), seg=8)
    mesh("Panther_pawprints", bm, prints, bpy.data.objects["Arena_Floor"], smooth=True)


def atmosphere():
    # a pale, dust-bleached sky: warm haze at the rim of the stands, faded blue overhead
    world = bpy.context.scene.world
    nt = world.node_tree
    bg = nt.nodes.get("Background")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Generated"], sep.inputs[0])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.0, srgb(0.88, 0.80, 0.66)
    els[1].position, els[1].color = 0.55, srgb(0.55, 0.66, 0.82)
    e = els.new(0.12)
    e.color = srgb(0.86, 0.80, 0.70)
    nt.links.new(sep.outputs[2], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.0
    # dust hanging over the sand, thicker near the far walls
    dm = bpy.data.materials.new("DustVolume")
    dnt = dm.node_tree
    for n in list(dnt.nodes):
        if n.type != "OUTPUT_MATERIAL":
            dnt.nodes.remove(n)
    out = next(n for n in dnt.nodes if n.type == "OUTPUT_MATERIAL")
    vol = dnt.nodes.new("ShaderNodeVolumePrincipled")
    vol.inputs["Color"].default_value = srgb(0.86, 0.74, 0.56)
    vol.inputs["Anisotropy"].default_value = 0.35
    nz = dnt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 0.18
    nz.inputs["Detail"].default_value = 3.0
    geo = dnt.nodes.new("ShaderNodeNewGeometry")
    dnt.links.new(geo.outputs["Position"], nz.inputs["Vector"])
    sepd = dnt.nodes.new("ShaderNodeSeparateXYZ")
    dnt.links.new(geo.outputs["Position"], sepd.inputs[0])
    # density = noise * fade with height * more towards +y (the far side)
    fall = _math(dnt, "SUBTRACT", 1.0, _math(dnt, "DIVIDE", sepd.outputs[2], 3.2))
    far = _math(dnt, "ADD", 0.35, _math(dnt, "MULTIPLY", _math(dnt, "ADD", sepd.outputs[1], 10.0), 0.06))
    noisy = _math(dnt, "MULTIPLY", _math(dnt, "SUBTRACT", nz.outputs["Fac"], 0.3), 0.07)
    dens = _math(dnt, "MULTIPLY", _math(dnt, "MULTIPLY", _math(dnt, "MAXIMUM", noisy, 0.0), _math(dnt, "MAXIMUM", fall, 0.0)), far)
    dnt.links.new(dens, vol.inputs["Density"])
    dnt.links.new(vol.outputs["Volume"], out.inputs["Volume"])
    dg = group("Dust_Haze")
    box("Dust_Haze_volume", (2 * A + 1, 2 * B + 1, 3.4), (0, 0, 1.7), dm, dg, bevel=0)
    # torches burning low in their brackets
    flame = K.plain("EmitTorchFlame", srgb(1.0, 0.55, 0.18), 0.6, emit=6.0)
    tb = bpy.data.objects["Torch_Brackets"]
    bm = bmesh.new()
    for i in range(1, SEG_POD, 2):
        mid, rz, L, p0 = chord(TS_POD, i, 0.0)
        if mid.y < 4:
            continue
        m = mtx(mid, rz)
        bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=6, radius=1.0, matrix=m @ mtx((0, 0.25, 3.0), scale=(0.05, 0.05, 0.13)))
        pl = bpy.data.lights.new(f"TorchGlow{i}", "POINT")
        pl.energy, pl.color, pl.shadow_soft_size = 40, (1.0, 0.6, 0.3), 0.1
        K.link(bpy.data.objects.new(f"TorchGlow{i}", pl), tb).location = m @ Vector((0, 0.35, 3.05))
    mesh("Torch_Brackets_flames", bm, flame, tb, smooth=True)
    # the panther's eyes catch the light like two embers
    paint("Panther", K.plain("EmitPantherEyes", srgb(0.95, 0.68, 0.2), 0.1, emit=1.5), only="eyes")


def camera():
    cam = bpy.data.cameras.new("TraineeCamera")
    cam.lens, cam.sensor_width = 22, 36
    co = K.link(bpy.data.objects.new("TraineeCamera", cam))
    co.location = (0.0, -5.8, 2.0)
    look_at(co, (0.0, 2.0, 0.7))
    bpy.context.scene.camera = co


run(form, colour, material, light, detail, atmosphere, camera)
