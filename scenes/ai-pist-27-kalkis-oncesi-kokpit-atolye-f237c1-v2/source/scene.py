"""Single-engine trainer cockpit (high-wing, C172 style) lined up on runway 27 - pre-takeoff checklist scene.

x right, y forward (towards the nose / runway), z up, metres. Cabin floor at z = 0, ground at z = -0.80.
"""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector

from atelier_kit import K, D, M, CLAY, box, cyl, group, srgb, paint, look_at, run

PI = math.pi
PY = 0.56          # instrument panel (black frame) face, y
GROUND = -0.80     # tarmac / grass level
EYE = (-0.27, -0.24, 1.20)   # pilot (left seat) eye
rnd = np.random.default_rng(27)
YAXIS = (PI / 2, 0, 0)        # rotation that turns a local-Z axis into the -y axis (facing the pilot)


def px2(px, py):
    """Photo pixel on the panel -> panel (x, z). Panel is ~860 px per metre in the photo."""
    return (px - 800) / 860.0, 0.85 - (py - 470) / 860.0


# ---------------------------------------------------------------- mesh helpers
def mbox(name, items, mat, parent=None, loc=(0, 0, 0), bevel=0.0):
    """Several boxes in one mesh: items = [(size, loc[, rot])]."""
    bm = bmesh.new()
    for it in items:
        size, l = it[0], it[1]
        rot = it[2] if len(it) > 2 else (0, 0, 0)
        bmesh.ops.create_cube(bm, size=1.0, matrix=K._m(l, rot, size))
    return K.finish(name, bm, mat, parent, loc, (0, 0, 0), bevel, 1)


def mcyl(name, items, mat, parent=None, seg=16, bevel=0.0):
    """Several cylinders in one mesh, axis along y: items = [(radius, depth, loc)]."""
    bm = bmesh.new()
    for r, d, l in items:
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=d,
                              matrix=K._m(l, YAXIS))
    return K.finish(name, bm, mat, parent, (0, 0, 0), (0, 0, 0), bevel, 1)


def ring(name, r_in, r_out, depth, loc, mat, parent=None, seg=40, rot=YAXIS):
    bm = bmesh.new()
    L = []
    for r, z in ((r_out, -depth / 2), (r_out, depth / 2), (r_in, depth / 2), (r_in, -depth / 2)):
        L.append([bm.verts.new((r * math.cos(2 * PI * i / seg), r * math.sin(2 * PI * i / seg), z)) for i in range(seg)])
    for k in range(4):
        A, B = L[k], L[(k + 1) % 4]
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return K.finish(name, bm, mat, parent, loc, rot, 0, 1)


def disc(name, r, loc, mat, parent=None, seg=48, rot=(0, 0, 0)):
    """UV-mapped disc in local XZ facing -y (image fills the disc)."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new((r * math.cos(2 * PI * i / seg), 0, r * math.sin(2 * PI * i / seg))) for i in range(seg)]
    f = bm.faces.new(vs)
    f.normal_update()
    if f.normal.y > 0:
        f.normal_flip()
    for lp in f.loops:
        lp[uv].uv = (0.5 + 0.5 * lp.vert.co.x / r, 0.5 + 0.5 * lp.vert.co.z / r)
    return K.finish(name, bm, mat, parent, loc, rot, 0, 1, smooth=False)


def needle(name, L, ang, parent, y=-0.006, w=0.0022, tail=0.008):
    pts = [(-w, -tail), (w, -tail), (w * 0.7, L * 0.8), (0, L), (-w * 0.7, L * 0.8)]
    return D.slab(name, pts, 0.0012, CLAY, parent, loc=(0, y, 0), rot=(PI / 2, math.radians(ang), 0), bevel=0)


def strut(name, p0, p1, thick, mat, parent=None, bevel=0.01, round_=False):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    rot = d.to_track_quat("Y", "Z").to_euler()
    if round_:
        ob = cyl(name, thick, d.length, (p0 + p1) / 2, mat, parent, seg=12, bevel=0)
        ob.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
        return ob
    return box(name, (thick[0], d.length, thick[1]), (p0 + p1) / 2, mat, parent, rot=rot, bevel=bevel)


def arch(W, T, R, B, n=8):
    """Rounded arch outline (x, z) from (-W, B) over the top to (W, B)."""
    pts = [(-W, B)]
    for i in range(n + 1):
        a = PI - (PI / 2) * i / n
        pts.append((-W + R + R * math.cos(a), T - R + R * math.sin(a)))
    for i in range(n + 1):
        a = PI / 2 - (PI / 2) * i / n
        pts.append((W - R + R * math.cos(a), T - R + R * math.sin(a)))
    pts.append((W, B))
    return pts


def rrect(x0, x1, z0, z1, r_tl=0.0, r_tr=0.0, n=6):
    pts = [(x0, z0), (x1, z0)]
    if r_tr:
        for i in range(n + 1):
            a = (PI / 2) * i / n
            pts.append((x1 - r_tr + r_tr * math.cos(a), z1 - r_tr + r_tr * math.sin(a)))
    else:
        pts.append((x1, z1))
    if r_tl:
        for i in range(n + 1):
            a = PI / 2 + (PI / 2) * i / n
            pts.append((x0 + r_tl + r_tl * math.cos(a), z1 - r_tl + r_tl * math.sin(a)))
    else:
        pts.append((x0, z1))
    return pts


def front_slab(name, pts, depth, y_front, mat, parent=None, bevel=0.003):
    """Outline drawn in (x, z) seen by the pilot, extruded backwards (+y) from y_front."""
    return D.slab(name, pts, depth, mat, parent, loc=(0, y_front + depth / 2, 0), rot=(PI / 2, 0, 0), bevel=bevel)


def side_slab(name, pts_yz, width, x, mat, parent=None, bevel=0.004):
    """Profile drawn in (y, z), extruded along x (centred on x)."""
    return D.slab(name, [(-z, y) for y, z in pts_yz], width, mat, parent, loc=(x, 0, 0), rot=(0, PI / 2, 0), bevel=bevel)


def loft(name, sections, mat, parent=None, n=20, p=3.0):
    """Superellipse sections (y, half_width, z_bottom, z_top) joined into a closed body."""
    bm = bmesh.new()
    rings = []
    for y, hw, zb, zt in sections:
        zc, hz = (zb + zt) / 2, (zt - zb) / 2
        rr = []
        for i in range(n):
            a = 2 * PI * i / n
            c, s = math.cos(a), math.sin(a)
            rr.append(bm.verts.new((hw * math.copysign(abs(c) ** (2 / p), c), y,
                                    zc + hz * math.copysign(abs(s) ** (2 / p), s))))
        rings.append(rr)
    for j in range(len(rings) - 1):
        for i in range(n):
            k = (i + 1) % n
            bm.faces.new((rings[j][i], rings[j][k], rings[j + 1][k], rings[j + 1][i]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return K.finish(name, bm, mat, parent)


SEG = {"0": "abcdef", "1": "bc", "2": "abged", "3": "abgcd", "4": "fgbc", "5": "afgcd", "6": "afgedc",
       "7": "abc", "8": "abcdefg", "9": "abcdfg"}


def seg_rects(ch, x, y, w, h, t):
    r = {"a": (x, y + h - t, x + w, y + h), "d": (x, y, x + w, y + t), "g": (x, y + h / 2 - t / 2, x + w, y + h / 2 + t / 2),
         "f": (x, y + h / 2, x + t, y + h), "b": (x + w - t, y + h / 2, x + w, y + h), "e": (x, y, x + t, y + h / 2),
         "c": (x + w - t, y, x + w, y + h / 2)}
    return [r[s] for s in SEG.get(ch, "")]


# ---------------------------------------------------------------- layer 1: form
INSTR = {}  # name -> (px, py, r, kind)


def gauge(name, px, py, r, needles=(), kind="plain"):
    x, z = px2(px, py)
    INSTR[name] = (px, py, r, kind)
    g = group(name, (x, PY - 0.008, z))
    ring(f"{name}_bezel", r, r + 0.0055, 0.012, (0, -0.006, 0), CLAY, g)
    disc(f"{name}_card" if name in ("Heading", "Attitude") else f"{name}_face", r, (0, -0.0035, 0), CLAY, g)
    for i, (L, a) in enumerate(needles):
        needle(f"{name}_needle{i}", L * r, a, g)
    cyl(f"{name}_hub", 0.0035, 0.003, (0, -0.0075, 0), CLAY, g, rot=YAXIS, seg=12, bevel=0)
    return g


def build_cabin():
    g = group("Cabin")
    box("Cabin_Floor", (1.16, 2.25, 0.03), (0, -0.175, -0.015), CLAY, g, bevel=0)
    box("Cabin_ToeBoard", (1.12, 0.32, 0.02), (0, 0.80, 0.08), CLAY, g, rot=(math.radians(32), 0, 0), bevel=0)
    box("Cabin_Firewall", (1.12, 0.02, 0.62), (0, 0.95, 0.31), CLAY, g, bevel=0)
    box("Cabin_RearWall", (1.2, 0.03, 1.44), (0, -1.315, 0.72), CLAY, g, bevel=0)
    box("Cabin_Headliner", (1.2, 1.57, 0.04), (0, -0.515, 1.42), CLAY, g, bevel=0)
    box("Cabin_Header", (1.2, 0.12, 0.07), (0, 0.27, 1.385), CLAY, g, bevel=0.015)
    box("Cabin_Overhead", (0.26, 0.26, 0.06), (0, 0.11, 1.37), CLAY, g, bevel=0.012)
    for s, side in ((-1, "L"), (1, "R")):
        x = s * 0.58
        box(f"Cabin_Door{side}_lower", (0.04, 2.22, 0.76), (x, -0.19, 0.38), CLAY, g, bevel=0.01)
        box(f"Cabin_Door{side}_top", (0.04, 1.6, 0.1), (x, -0.5, 1.35), CLAY, g, bevel=0.01)
        box(f"Cabin_Door{side}_rearpost", (0.04, 0.55, 0.54), (x, -1.025, 1.03), CLAY, g, bevel=0.01)
        box(f"Cabin_Door{side}_frontpost", (0.05, 0.13, 0.62), (x, 0.365, 1.09), CLAY, g, bevel=0.012)
        box(f"Cabin_Door{side}_kick", (0.04, 0.48, 0.27), (x, 0.68, 0.895), CLAY, g, bevel=0.01)
        # door window frame (inner trim around the opening)
        mbox(f"Cabin_Door{side}_trim", [((0.03, 1.05, 0.035), (s * 0.555, -0.225, 0.775)),
                                         ((0.03, 1.05, 0.03), (s * 0.555, -0.225, 1.29)),
                                         ((0.03, 0.035, 0.52), (s * 0.555, -0.74, 1.03))], CLAY, g, bevel=0.008)
        strut(f"Cabin_APillar{side}", (s * 0.555, 0.90, 1.02), (s * 0.575, 0.27, 1.40), (0.06, 0.07), CLAY, g, bevel=0.015)
        # armrest
        box(f"Cabin_Door{side}_armrest", (0.07, 0.42, 0.06), (s * 0.53, -0.35, 0.62), CLAY, g, bevel=0.02, seg=3)
    return g


def build_panel():
    g = group("Panel")
    outer = arch(0.555, 1.03, 0.15, 0.85)
    inner = arch(0.525, 0.998, 0.125, 0.85)
    front_slab("Panel_Glareshield", outer + list(reversed(inner)), 0.42, PY - 0.08, CLAY, g, bevel=0.008)
    front_slab("Panel_GlareshieldDeck", arch(0.53, 1.0, 0.13, 0.86), 0.36, PY + 0.02, CLAY, g, bevel=0)
    front_slab("Panel_Frame", arch(0.525, 0.998, 0.125, 0.585), 0.03, PY, CLAY, g, bevel=0.006)
    front_slab("Panel_Left", rrect(-0.488, 0.006, 0.71, 0.984, r_tl=0.085), 0.008, PY - 0.008, CLAY, g, bevel=0.002)
    front_slab("Panel_Right", rrect(0.184, 0.488, 0.71, 0.984, r_tr=0.085), 0.008, PY - 0.008, CLAY, g, bevel=0.002)
    front_slab("Panel_Stack", rrect(0.010, 0.182, 0.708, 0.986), 0.006, PY - 0.006, CLAY, g, bevel=0.002)
    box("Panel_Bottom", (1.05, 0.36, 0.022), (0, PY + 0.17, 0.585), CLAY, g, bevel=0.008)
    box("Panel_BottomLip", (1.04, 0.03, 0.03), (0, PY - 0.005, 0.59), CLAY, g, bevel=0.01, seg=3)
    # glovebox door and right-panel circuit breaker plate
    x0, z0 = px2(1040, 590)
    x1, z1 = px2(1195, 460)
    box("Panel_Glovebox", (x1 - x0, 0.006, z1 - z0), ((x0 + x1) / 2, PY - 0.011, (z0 + z1) / 2), CLAY, g, bevel=0.003)
    hx, hz = px2(1120, 478)
    box("Panel_GloveboxLatch", (0.04, 0.012, 0.01), (hx, PY - 0.018, hz), CLAY, g, bevel=0.003)
    cx, cz = px2(1077, 406)
    box("Panel_BreakerPlate", (0.072, 0.004, 0.058), (cx, PY - 0.010, cz), CLAY, g, bevel=0.002)
    mcyl("Panel_Breakers", [(0.0055, 0.012, (px2(1053 + 16 * i, 393 + 25 * j)[0], PY - 0.016, px2(0, 393 + 25 * j)[1]))
                            for i in range(4) for j in range(2)], CLAY, g, seg=12)
    # lower strip: rocker switches and breakers
    sw, cb = [], []
    for i in range(8):
        x, z = px2(520 + 28 * i, 634)
        sw.append(((0.011, 0.012, 0.02), (x, PY - 0.006, z), (math.radians(10), 0, 0)))
        cb.append((0.0045, 0.01, (x, PY - 0.005, px2(0, 610)[1])))
    mbox("Panel_Switches", sw, CLAY, g, bevel=0.002)
    mcyl("Panel_LowerBreakers", cb, CLAY, g, seg=10)
    return g


def build_instruments():
    gauge("Airspeed", 530, 410, 0.036, [(0.82, 120)])
    att = gauge("Attitude", 605, 408, 0.036)
    gauge("Altimeter", 680, 410, 0.036, [(0.85, 40), (0.55, 300)])
    tc = gauge("TurnCoordinator", 532, 482, 0.036)
    hdg = gauge("Heading", 605, 482, 0.036)
    gauge("VerticalSpeed", 682, 482, 0.036, [(0.82, 270)])
    gauge("VOR1", 755, 410, 0.034, [(0.85, 0)])
    gauge("VOR2", 755, 482, 0.034, [(0.85, 0)])
    gauge("ADF", 755, 550, 0.034, [(0.85, 15)])
    gauge("Tachometer", 1003, 407, 0.029, [(0.85, 200)])
    gauge("Clock", 465, 418, 0.026)
    gauge("Suction", 418, 476, 0.022, [(0.8, 10)])
    gauge("Ammeter", 467, 476, 0.022, [(0.8, 0)])
    gauge("FuelQty_Left", 420, 527, 0.022, [(0.8, 25)])
    gauge("FuelQty_Right", 467, 527, 0.022, [(0.8, 30)])
    # fixed symbols
    mbox("Attitude_symbol", [((0.030, 0.003, 0.0035), (0, -0.0075, -0.002)), ((0.006, 0.003, 0.006), (0, -0.0075, 0.0))],
         CLAY, att, bevel=0)
    mbox("TurnCoordinator_symbol", [((0.044, 0.003, 0.004), (0, -0.0075, 0.004)), ((0.004, 0.003, 0.012), (0, -0.0075, 0.009))],
         CLAY, tc, bevel=0)
    D.slab("Heading_symbol", [(-0.002, -0.012), (0.002, -0.012), (0.002, 0.008), (0.012, 0.0), (0.012, 0.004),
                              (0.002, 0.014), (0.0, 0.02), (-0.002, 0.014), (-0.012, 0.004), (-0.012, 0.0), (-0.002, 0.008)],
           0.0012, CLAY, hdg, loc=(0, -0.0075, 0), rot=(PI / 2, 0, 0), bevel=0)
    # magnetic compass on top of the glareshield
    cg = group("Compass", (0, PY + 0.03, 1.03))
    box("Compass_foot", (0.05, 0.05, 0.012), (0, 0, 0.006), CLAY, cg, bevel=0.003)
    box("Compass_stem", (0.016, 0.02, 0.025), (0, 0.005, 0.022), CLAY, cg, bevel=0.003)
    box("Compass_housing", (0.066, 0.056, 0.058), (0, 0.0, 0.062), CLAY, cg, bevel=0.009, seg=3)
    D.plane_uv("Compass_card", 0.042, 0.024, (0, -0.0285, 0.064), CLAY, cg)
    box("Compass_cap", (0.05, 0.04, 0.008), (0, 0.004, 0.094), CLAY, cg, bevel=0.003)


def build_avionics():
    g = group("Avionics")
    xc = 0.096
    units = [("Audio", 382, 0.034), ("Com1", 412, 0.05), ("Com2", 470, 0.054), ("Xpdr", 507, 0.026), ("GPS", 552, 0.066)]
    knobs = []
    for name, py, h in units:
        z = px2(0, py)[1]
        box(f"Avionics_{name}", (0.158, 0.02, h - 0.003), (xc, PY - 0.012, z), CLAY, g, bevel=0.002)
        D.plane_uv(f"Avionics_{name}_face", 0.150, h - 0.009, (xc, PY - 0.0225, z), CLAY, g)
        if name in ("Com1", "Com2", "GPS"):
            for kx in (0.032, 0.163):
                knobs += [(0.009, 0.010, (kx, PY - 0.027, z - h * 0.18)), (0.006, 0.016, (kx, PY - 0.030, z - h * 0.18))]
        if name == "Xpdr":
            knobs += [(0.005, 0.01, (0.03, PY - 0.027, z))]
    mcyl("Avionics_knobs", knobs, CLAY, g, seg=16)


def control_knob(name, px, py, knob, shaft_len=0.05):
    """Push-pull engine control: chrome shaft and a knob; origin on the panel so it can slide along -y."""
    x, z = px2(px, py)
    g = group(name, (x, PY - 0.008, z))
    cyl(f"{name}_bushing", 0.008, 0.006, (0, -0.003, 0), CLAY, g, rot=YAXIS, seg=16, bevel=0.001)
    cyl(f"{name}_shaft", 0.0038, shaft_len, (0, -shaft_len / 2, 0), CLAY, g, rot=YAXIS, seg=10, bevel=0)
    knob(g, -shaft_len)
    return g


def build_controls():
    # yokes: column out of the panel, hub and ram-horn grips; origin at the column exit so they slide along y
    horn = [(-0.145, 0.085), (-0.118, 0.09), (-0.108, 0.03), (-0.098, -0.004), (-0.06, -0.016), (0.06, -0.016),
            (0.098, -0.004), (0.108, 0.03), (0.118, 0.09), (0.145, 0.085), (0.152, 0.03), (0.14, -0.032),
            (0.11, -0.056), (0.0, -0.062), (-0.11, -0.056), (-0.14, -0.032), (-0.152, 0.03)]
    for name, px in (("Yoke_Left", 595), ("Yoke_Right", 1022)):
        x, z = px2(px, 535)
        g = group(name, (x, PY - 0.008, z))
        cyl(f"{name}_boot", 0.03, 0.02, (0, -0.01, 0), CLAY, g, rot=YAXIS, seg=20, bevel=0.004)
        cyl(f"{name}_shaft", 0.0155, 0.16, (0, -0.09, 0), CLAY, g, rot=YAXIS, seg=16, bevel=0)
        box(f"{name}_hub", (0.105, 0.06, 0.07), (0, -0.17, -0.012), CLAY, g, bevel=0.02, seg=3)
        D.slab(f"{name}_horns", horn, 0.034, CLAY, g, loc=(0, -0.175, -0.03), rot=(PI / 2, 0, 0), bevel=0.012, seg=3)
        box(f"{name}_cap", (0.07, 0.008, 0.035), (0, -0.202, -0.005), CLAY, g, bevel=0.004)
        mbox(f"{name}_buttons", [((0.012, 0.012, 0.008), (-0.131, -0.175, 0.061)),
                                 ((0.01, 0.01, 0.007), (0.131, -0.175, 0.061))], CLAY, g, bevel=0.002)

    control_knob("Throttle", 800, 623, lambda g, y: (
        cyl("Throttle_knob", 0.017, 0.022, (0, y - 0.011, 0), CLAY, g, rot=YAXIS, seg=28, bevel=0.004),
        cyl("Throttle_cap", 0.012, 0.004, (0, y - 0.023, 0), CLAY, g, rot=YAXIS, seg=20, bevel=0.001)), 0.055)
    control_knob("Mixture", 850, 632, lambda g, y: (
        cyl("Mixture_knob", 0.0135, 0.02, (0, y - 0.01, 0), CLAY, g, rot=YAXIS, seg=18, bevel=0.002),
        cyl("Mixture_cap", 0.009, 0.004, (0, y - 0.021, 0), CLAY, g, rot=YAXIS, seg=16, bevel=0.001)), 0.05)
    control_knob("CarbHeat", 750, 620, lambda g, y: (
        box("CarbHeat_knob", (0.022, 0.018, 0.016), (0, y - 0.009, 0), CLAY, g, bevel=0.005),), 0.035)

    x, z = px2(475, 625)
    g = group("MasterSwitch", (x, PY - 0.008, z))
    box("MasterSwitch_plate", (0.034, 0.004, 0.04), (0, -0.002, 0), CLAY, g, bevel=0.002)
    box("MasterSwitch_BAT", (0.0135, 0.014, 0.03), (-0.0075, -0.009, 0), CLAY, g, rot=(math.radians(-8), 0, 0), bevel=0.003)
    box("MasterSwitch_ALT", (0.0115, 0.014, 0.03), (0.0075, -0.009, 0), CLAY, g, rot=(math.radians(-8), 0, 0), bevel=0.003)

    x, z = px2(428, 625)
    g = group("IgnitionKey", (x, PY - 0.008, z))
    ring("IgnitionKey_bezel", 0.008, 0.0135, 0.006, (0, -0.003, 0), CLAY, g, seg=24)
    cyl("IgnitionKey_barrel", 0.008, 0.008, (0, -0.002, 0), CLAY, g, rot=YAXIS, seg=20, bevel=0.001)
    box("IgnitionKey_blade", (0.0025, 0.012, 0.007), (0, -0.01, 0), CLAY, g, bevel=0)
    box("IgnitionKey_head", (0.004, 0.022, 0.022), (0, -0.026, 0.0), CLAY, g, bevel=0.003)

    x, z = px2(918, 630)
    g = group("FlapSwitch", (x, PY - 0.008, z))
    box("FlapSwitch_slot", (0.016, 0.004, 0.056), (0, -0.002, 0), CLAY, g, bevel=0.002)
    cyl("FlapSwitch_lever", 0.0028, 0.03, (0, -0.016, 0), CLAY, g, rot=YAXIS, seg=8, bevel=0)
    D.slab("FlapSwitch_knob", [(-0.013, -0.003), (0.008, -0.004), (0.013, -0.001), (0.013, 0.002), (0.004, 0.005), (-0.013, 0.003)],
           0.012, CLAY, g, loc=(0, -0.034, 0), rot=(PI / 2, 0, 0), bevel=0.002)
    mbox("FlapSwitch_scale", [((0.012, 0.003, 0.064), (0.018, -0.002, -0.004))] +
         [((0.007, 0.004, 0.002), (0.016, -0.004, 0.022 - 0.016 * i)) for i in range(4)], CLAY, g)

    g = group("ParkingBrake", (-0.255, PY - 0.004, 0.574))
    cyl("ParkingBrake_shaft", 0.004, 0.05, (0, -0.025, 0), CLAY, g, rot=YAXIS, seg=10, bevel=0)
    box("ParkingBrake_handle", (0.062, 0.014, 0.02), (0, -0.056, -0.004), CLAY, g, bevel=0.006, seg=3)

    # pedestal with the elevator trim wheel and the floor-mounted fuel selector
    pg = group("Pedestal")
    side_slab("Pedestal_body", [(0.95, 0.585), (0.56, 0.585), (0.40, 0.50), (0.17, 0.10), (0.17, 0.085),
                                (-0.08, 0.085), (-0.08, 0.0), (0.95, 0.0)], 0.13, 0.0, CLAY, pg, bevel=0.01)
    box("Pedestal_trimslot", (0.018, 0.16, 0.012), (-0.035, 0.29, 0.30), CLAY, pg, rot=(math.radians(-60), 0, 0), bevel=0.002)
    box("Pedestal_trimindicator", (0.012, 0.14, 0.008), (0.02, 0.29, 0.305), CLAY, pg, rot=(math.radians(-60), 0, 0), bevel=0.002)
    g = group("TrimWheel", (-0.035, 0.305, 0.30))
    cyl("TrimWheel_wheel", 0.07, 0.016, (0, 0, 0), CLAY, g, rot=(0, PI / 2, 0), seg=40, bevel=0.003)
    g = group("FuelSelector", (0, 0.03, 0.087))
    disc("FuelSelector_plate", 0.055, (0, 0, 0.001), CLAY, g, rot=(-PI / 2, 0, 0))
    D.slab("FuelSelector_handle", [(-0.013, -0.04), (0.013, -0.04), (0.013, 0.03), (0.004, 0.058), (-0.004, 0.058), (-0.013, 0.03)],
           0.012, CLAY, g, loc=(0, 0, 0.008), bevel=0.003)
    box("FuelSelector_grip", (0.008, 0.07, 0.026), (0, 0.0, 0.026), CLAY, g, bevel=0.003)

    # rudder pedals (each pair one group, toe brakes on top)
    for name, xc in (("Pedals_Left", -0.22), ("Pedals_Right", 0.215)):
        g = group(name, (xc, 0.66, 0.0))
        cyl(f"{name}_crossbar", 0.012, 0.2, (0, 0.12, 0.06), CLAY, g, rot=(0, PI / 2, 0), seg=12, bevel=0)
        for s in (-1, 1):
            x = s * 0.07
            box(f"{name}_arm{s}", (0.02, 0.02, 0.2), (x, 0.06, 0.12), CLAY, g, rot=(math.radians(-30), 0, 0), bevel=0.004)
            box(f"{name}_pedal{s}", (0.08, 0.018, 0.12), (x, 0.0, 0.2), CLAY, g, rot=(math.radians(-18), 0, 0), bevel=0.006)
            box(f"{name}_toe{s}", (0.08, 0.02, 0.05), (x, 0.03, 0.29), CLAY, g, rot=(math.radians(-25), 0, 0), bevel=0.006)
            mbox(f"{name}_ribs{s}", [((0.072, 0.006, 0.006), (x, -0.008 + 0.005 * k, 0.16 + 0.016 * k),
                                      (math.radians(-18), 0, 0)) for k in range(5)], CLAY, g)


def build_seats():
    for name, x in (("Seat_Left", -0.27), ("Seat_Right", 0.27)):
        g = group(name, (x, 0, 0))
        mbox(f"{name}_rails", [((0.03, 0.75, 0.03), (s * 0.18, -0.3, 0.015)) for s in (-1, 1)], CLAY, g, bevel=0.004)
        box(f"{name}_pan", (0.42, 0.46, 0.2), (0, -0.3, 0.17), CLAY, g, bevel=0.02)
        box(f"{name}_cushion", (0.48, 0.52, 0.12), (0, -0.28, 0.33), CLAY, g, bevel=0.04, seg=2, soft=1)
        box(f"{name}_back", (0.48, 0.15, 0.5), (0, -0.6, 0.64), CLAY, g, rot=(math.radians(12), 0, 0), bevel=0.05, soft=1)
        box(f"{name}_bolster", (0.47, 0.19, 0.14), (0, -0.66, 0.9), CLAY, g, rot=(math.radians(12), 0, 0), bevel=0.06, soft=2)
        for s in (-1, 1):
            box(f"{name}_wing{s}", (0.06, 0.16, 0.42), (s * 0.23, -0.58, 0.63), CLAY, g, rot=(math.radians(12), 0, 0),
                bevel=0.025, soft=1)


def build_airframe():
    g = group("Airframe")
    box("Airframe_Belly", (1.2, 2.25, 0.27), (0, -0.19, -0.165), CLAY, g, bevel=0.06)
    loft("Airframe_Cowling", [(0.92, 0.6, -0.30, 1.02), (1.5, 0.56, -0.26, 0.97), (2.1, 0.48, -0.16, 0.87),
                              (2.5, 0.36, -0.02, 0.74)], CLAY, g)
    cyl("Airframe_Spinner", 0.17, 0.32, (0, 2.66, 0.36), CLAY, g, r2=0.02, rot=(-PI / 2, 0, 0), seg=24)
    box("Airframe_Prop", (3.6, 0.03, 0.14), (0, 2.6, 0.36), CLAY, g, rot=(0, 0.05, 0), bevel=0.02)
    loft("Airframe_Tailcone", [(-1.32, 0.6, -0.30, 1.42), (-2.5, 0.46, -0.08, 1.28), (-4.0, 0.26, 0.32, 1.06),
                               (-5.7, 0.07, 0.75, 0.95)], CLAY, g)
    side_slab("Airframe_Fin", [(-4.4, 1.0), (-5.2, 2.3), (-5.75, 2.3), (-5.85, 0.95)], 0.07, 0, CLAY, g, bevel=0.02)
    box("Airframe_Stabilizer", (3.4, 0.85, 0.06), (0, -5.35, 0.9), CLAY, g, bevel=0.02)
    foil = []
    for i in range(13):
        u = i / 12
        foil.append((0.6 - 1.6 * u, 0.09 * (1 - u) ** 1.2 * math.sqrt(max(u, 0.0)) * 2.2 + 0.0))
    lower = [(y, -0.35 * z) for y, z in reversed(foil[1:-1])]
    prof = [(y, z) for y, z in foil] + lower
    side_slab("Airframe_Wing", [(y, z + 1.50) for y, z in prof], 11.0, 0, CLAY, g, bevel=0.0)
    for s in (-1, 1):
        strut(f"Airframe_Strut{s}", (s * 0.6, -0.25, 0.05), (s * 2.6, -0.25, 1.47), (0.09, 0.03), CLAY, g)
        strut(f"Airframe_GearLeg{s}", (s * 0.55, -0.42, -0.25), (s * 1.12, -0.42, -0.55), (0.06, 0.02), CLAY, g)
        cyl(f"Airframe_Wheel{s}", 0.24, 0.13, (s * 1.18, -0.42, -0.56), CLAY, g, rot=(0, PI / 2, 0), seg=28, bevel=0.03)
    strut("Airframe_NoseLeg", (0, 1.85, -0.22), (0, 2.02, -0.62), (0.05, 0.05), CLAY, g)
    cyl("Airframe_NoseWheel", 0.18, 0.11, (0, 2.02, -0.62), CLAY, g, rot=(0, PI / 2, 0), seg=24, bevel=0.025)


def tree_band(name, n, xr, yr, seed):
    r = np.random.default_rng(seed)
    bms = [bmesh.new(), bmesh.new()]
    for i in range(n):
        x = r.uniform(*xr)
        if abs(x) < 60:
            continue
        y = r.uniform(*yr)
        h = r.uniform(3.4, 5.2)
        w = r.uniform(3.0, 7.0)
        bmesh.ops.create_icosphere(bms[i % 2], subdivisions=1, radius=1.0,
                                   matrix=K._m((x, y, GROUND + 0.2 + h / 2), (0, 0, r.uniform(0, 6)), (w, w * 0.9, h / 2)))
    return [K.finish(f"{name}_{k}", bm, CLAY, G["Airfield"], smooth=True) for k, bm in enumerate(bms)]


G = {}


def build_airfield():
    a = G["Airfield"] = group("Airfield")
    # ground slab: its extent is chosen so that the automatic stage camera lands behind the seats at eye height
    box("Ground", (2400, 2993.75, 0.5), (0, 896.875, -1.05), CLAY, a, bevel=0)
    box("Runway", (30, 1830, 0.02), (0, 895, GROUND), CLAY, a, bevel=0)
    box("Taxiway", (15, 120, 0.02), (40, 140, GROUND), CLAY, a, rot=(0, 0, math.radians(-60)), bevel=0)
    for name, loc, size in (("Hangar_A", (235, 560), (34, 44)), ("Hangar_B", (300, 470), (30, 50)),
                            ("Hangar_C", (205, 660), (26, 36))):
        h = group(name, (loc[0], loc[1], GROUND))
        h.parent = a
        h.location = (loc[0], loc[1], GROUND)
        w, d = size
        box(f"{name}_body", (w, d, 4.0), (0, 0, 2.0), CLAY, h, bevel=0.1)
        rise = 1.2
        roof = [(-w / 2 - 0.4, 4.0)] + [(-w / 2 - 0.4 + (w + 0.8) * i / 10,
                                         4.0 + rise * math.sin(PI * i / 10)) for i in range(1, 10)] + [(w / 2 + 0.4, 4.0),
                                                                                                       (w / 2 + 0.4, 3.9), (-w / 2 - 0.4, 3.9)]
        D.slab(f"{name}_roof", roof, d + 0.6, CLAY, h, loc=(0, 0, 0), rot=(PI / 2, 0, 0), bevel=0.05)
        box(f"{name}_door", (0.3, d * 0.8, 3.4), (-w / 2 - 0.1, 0, 1.7), CLAY, h, bevel=0.05)
    t = group("Terminal", (-175, 470, GROUND))
    t.parent = a
    t.location = (-175, 470, GROUND)
    box("Terminal_body", (42, 14, 3.6), (0, 0, 1.8), CLAY, t, bevel=0.1)
    box("Terminal_roof", (43, 15, 0.4), (0, 0, 3.8), CLAY, t, bevel=0.05)
    box("Terminal_shed", (12, 10, 3.0), (-32, 6, 1.5), CLAY, t, bevel=0.1)
    tree_band("Trees_West", 110, (-1100, -70), (620, 800), 1)
    tree_band("Trees_East", 110, (70, 1100), (720, 880), 2)
    tree_band("Trees_Far", 140, (-1100, 1100), (1950, 2300), 3)


def form():
    build_airfield()
    build_cabin()
    build_panel()
    build_instruments()
    build_avionics()
    build_controls()
    build_seats()
    build_airframe()


# ---------------------------------------------------------------- later layers
C = {}


def colour():
    P = K.plain
    C.update({
        "plastic": P("CabinPlastic", srgb(0.72, 0.71, 0.68), 0.6),
        "headliner": P("Headliner", srgb(0.80, 0.79, 0.76), 0.85),
        "carpet": P("CarpetFlat", srgb(0.17, 0.17, 0.17), 0.95),
        "black": P("PanelBlack", srgb(0.07, 0.07, 0.075), 0.5),
        "glare": P("GlareshieldFlat", srgb(0.05, 0.05, 0.055), 0.8),
        "grey": P("PanelGrey", srgb(0.52, 0.53, 0.54), 0.45),
        "face": P("GaugeFace", srgb(0.03, 0.03, 0.03), 0.4),
        "white": P("NeedleWhite", srgb(0.93, 0.93, 0.9), 0.4),
        "orange": P("SymbolOrange", srgb(0.95, 0.55, 0.1), 0.4),
        "red": P("KnobRed", srgb(0.78, 0.07, 0.05), 0.35),
        "chrome": P("ChromeFlat", srgb(0.75, 0.75, 0.76), 0.25, 1.0),
        "seat": P("SeatGrey", srgb(0.50, 0.50, 0.49), 0.9),
        "white_paint": P("AirframeWhite", srgb(0.92, 0.92, 0.9), 0.35),
        "dark": P("DarkGrey", srgb(0.16, 0.16, 0.17), 0.5),
        "grass": P("GrassFlat", srgb(0.42, 0.52, 0.26), 0.9),
        "asphalt": P("AsphaltFlat", srgb(0.42, 0.42, 0.40), 0.85),
        "hangar": P("HangarWall", srgb(0.82, 0.82, 0.80), 0.5),
        "roof": P("HangarRoof", srgb(0.62, 0.63, 0.64), 0.4),
        "tree": P("TreeDark", srgb(0.17, 0.27, 0.11), 0.9),
        "tree2": P("TreeLight", srgb(0.26, 0.36, 0.15), 0.9),
    })
    paint("Cabin", C["plastic"])
    paint("Cabin", C["headliner"], only="Headliner")
    paint("Cabin", C["headliner"], only="Overhead")
    for part in ("Floor", "ToeBoard", "Firewall"):
        paint("Cabin", C["carpet"], only=part)
    paint("Cabin", C["dark"], only="armrest")
    paint("Panel", C["black"])
    paint("Panel", C["glare"], only="Glareshield")
    for part in ("Panel_Left", "Panel_Right", "Glovebox", "BreakerPlate"):
        paint("Panel", C["grey"], only=part)
    paint("Panel", C["white"], only="Switches")
    for name in INSTR:
        paint(name, C["black"])
        paint(name, C["face"], only="card" if name in ("Heading", "Attitude") else "face")
        paint(name, C["white"], only="needle")
    paint("Attitude", C["orange"], only="symbol")
    paint("TurnCoordinator", C["white"], only="symbol")
    paint("Heading", C["orange"], only="symbol")
    paint("Compass", C["black"])
    paint("Compass", C["white"], only="card")
    paint("Avionics", C["dark"])
    paint("Avionics", C["black"], only="knobs")
    for y in ("Yoke_Left", "Yoke_Right"):
        paint(y, C["black"])
        paint(y, C["chrome"], only="shaft")
        paint(y, C["dark"], only="cap")
        paint(y, C["red"], only="buttons")
    for name in ("Throttle", "Mixture", "CarbHeat"):
        paint(name, C["chrome"])
        paint(name, C["black"], only="knob")
        paint(name, C["black"], only="cap")
    paint("Mixture", C["red"], only="knob")
    paint("CarbHeat", C["dark"], only="knob")
    paint("MasterSwitch", C["black"])
    paint("MasterSwitch", C["red"], only="BAT")
    paint("MasterSwitch", C["red"], only="ALT")
    paint("IgnitionKey", C["chrome"])
    paint("IgnitionKey", C["black"], only="bezel")
    paint("FlapSwitch", C["black"])
    paint("FlapSwitch", C["white"], only="knob")
    paint("FlapSwitch", C["chrome"], only="lever")
    paint("ParkingBrake", C["chrome"])
    paint("ParkingBrake", C["white"], only="handle")
    paint("Pedestal", C["dark"])
    paint("Pedestal", C["black"], only="slot")
    paint("TrimWheel", C["black"])
    paint("FuelSelector", C["black"])
    paint("FuelSelector", C["red"], only="handle")
    paint("FuelSelector", C["red"], only="grip")
    for p in ("Pedals_Left", "Pedals_Right"):
        paint(p, C["black"])
        paint(p, C["chrome"], only="arm")
        paint(p, C["chrome"], only="crossbar")
    for s in ("Seat_Left", "Seat_Right"):
        paint(s, C["seat"])
        paint(s, C["dark"], only="rails")
        paint(s, C["dark"], only="pan")
    paint("Airframe", C["white_paint"])
    for part in ("Prop", "Wheel", "GearLeg", "NoseLeg"):
        paint("Airframe", C["dark"], only=part)
    paint("Airfield", C["grass"])
    paint("Airfield", C["asphalt"], only="Runway")
    paint("Airfield", C["asphalt"], only="Taxiway")
    for h in ("Hangar_A", "Hangar_B", "Hangar_C", "Terminal"):
        paint(h, C["hangar"])
        paint(h, C["roof"], only="roof")
        paint(h, C["roof"], only="door")
    paint("Airfield", C["tree"], only="Trees_West_0")
    paint("Airfield", C["tree2"], only="_1")
    paint("Airfield", C["tree"], only="Trees_East_0")
    paint("Airfield", C["tree"], only="Trees_Far_0")


def img_mat(name, px, rough=0.45, emit=0.0, metal=0.0):
    h, w, _ = px.shape
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(np.concatenate([np.clip(px, 0, 1), np.ones((h, w, 1))], axis=2).astype(np.float32).ravel())
    img.pack()
    m = K.plain(name, (0.5, 0.5, 0.5, 1), rough, metal)
    nt, b = K._bsdf(m)
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = img
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    if emit:
        nt.links.new(t.outputs["Color"], b.inputs["Emission Color"])
        b.inputs["Emission Strength"].default_value = emit
    return m


def draw_text(px, s, x, y, w, h, col):
    """7-segment style digits into an image (x, y in pixels, y up)."""
    t = max(1, int(round(w * 0.22)))
    for ch in s:
        if ch == ".":
            px[y:y + t, x:x + t] = col
            x += t * 3
            continue
        if ch == ":":
            px[y + h // 4:y + h // 4 + t, x:x + t] = col
            px[y + 3 * h // 4 - t:y + 3 * h // 4, x:x + t] = col
            x += t * 3
            continue
        if ch == "-":
            px[y + h // 2 - t // 2:y + h // 2 + t - t // 2, x:x + w] = col
        for x0, y0, x1, y1 in seg_rects(ch, x, y, w, h, t):
            px[int(y0):int(y1), int(x0):int(x1)] = col
        x += int(w * 1.45)
    return x


def dial_px(kind, n=256):
    c = (np.arange(n) + 0.5) / n * 2 - 1
    X, Y = np.meshgrid(c, c)
    R, T = np.hypot(X, Y), np.degrees(np.arctan2(X, Y)) % 360
    px = np.zeros((n, n, 3)) + 0.035
    WH = np.array([0.93, 0.93, 0.9])

    def inang(a0, a1):
        return ((T - a0) % 360) <= ((a1 - a0) % 360)

    def arc(a0, a1, r0, r1, col):
        px[(R > r0) & (R < r1) & inang(a0, a1)] = col

    def ticks(a0, a1, step, r0, r1, wdeg, col=WH):
        d = np.abs(((T - a0 + step / 2) % step) - step / 2)
        px[(R > r0) & (R < r1) & inang(a0 - wdeg, a1 + wdeg) & (d < wdeg / 2)] = col

    def dot(ang, r, s=0.035, col=WH):
        x0, y0 = r * math.sin(math.radians(ang)), r * math.cos(math.radians(ang))
        px[(np.abs(X - x0) < s) & (np.abs(Y - y0) < s * 1.4)] = col

    def rose(r1=0.93):
        ticks(0, 355, 5, r1 - 0.08, r1, 1.3)
        ticks(0, 350, 10, r1 - 0.15, r1, 1.6)
        for a in range(0, 360, 30):
            dot(a, r1 - 0.27, 0.04)
        px[(np.abs(X) < 0.05) & (Y > 0.55) & (Y < 0.72)] = WH

    GREEN, YEL, RED = np.array([0.1, 0.75, 0.2]), np.array([0.95, 0.8, 0.1]), np.array([0.9, 0.1, 0.08])
    if kind == "asi":
        a = lambda kt: 30 + kt * 1.5
        arc(a(40), a(85), 0.62, 0.72, WH)
        arc(a(48), a(129), 0.72, 0.82, GREEN)
        arc(a(129), a(163), 0.72, 0.82, YEL)
        ticks(a(163), a(163), 360, 0.62, 0.92, 2.6, RED)
        ticks(a(40), a(200), 10 * 1.5, 0.80, 0.93, 2.2)
        ticks(a(40), a(200), 5 * 1.5, 0.86, 0.93, 1.2)
        for kt in range(40, 201, 20):
            dot(a(kt), 0.5, 0.035)
    elif kind == "alt":
        ticks(0, 324, 36, 0.78, 0.93, 3.0)
        ticks(0, 352.8, 7.2, 0.86, 0.93, 1.4)
        for k in range(10):
            dot(k * 36, 0.62, 0.045)
        px[(X > 0.42) & (X < 0.66) & (np.abs(Y) < 0.08)] = 0.75
    elif kind == "vsi":
        ticks(105, 75, 18, 0.80, 0.93, 2.6)
        ticks(105, 75, 6, 0.87, 0.93, 1.2)
        for ang in (300, 0, 60, 120, 180, 240):
            dot(ang, 0.62, 0.04)
    elif kind == "att":
        sky, ground = np.array([0.22, 0.52, 0.88]), np.array([0.50, 0.30, 0.12])
        px[(R < 1.0) & (Y >= 0)] = sky * 0.8
        px[(R < 1.0) & (Y < 0)] = ground * 0.6
        inner = R < 0.72
        px[inner & (Y >= 0)] = sky
        px[inner & (Y < 0)] = ground
        px[inner & (np.abs(Y) < 0.018)] = WH
        for k, wd in ((1, 0.12), (2, 0.22), (-1, 0.12), (-2, 0.22)):
            px[inner & (np.abs(Y - k * 0.15) < 0.012) & (np.abs(X) < wd)] = WH
        for ang in (10, 20, 30, 350, 340, 330):
            ticks(ang, ang, 360, 0.78, 0.9, 2.2)
        for ang in (60, 300, 45, 315):
            ticks(ang, ang, 360, 0.74, 0.95, 2.6)
        px[(Y > 0.76) & (Y < 0.95) & (np.abs(X) < (0.95 - Y) * 0.5)] = WH
    elif kind == "tc":
        for ang in (90, 270, 110, 250):
            ticks(ang, ang, 360, 0.70, 0.92, 4.0)
        arc(140, 220, 0.50, 0.63, np.array([0.78, 0.78, 0.74]))
        px[np.hypot(X, Y + 0.565) < 0.06] = 0.02
        px[(np.abs(X) < 0.012) & (Y < -0.48) & (Y > -0.65)] = 0.1
        px[(np.abs(Y + 0.3) < 0.04) & (np.abs(X) < 0.3)] = WH * 0.6
    elif kind in ("hdg", "adf"):
        rose()
    elif kind == "vor":
        rose(0.95)
        for xx in (-0.3, -0.15, 0.15, 0.3):
            px[np.hypot(X - xx, Y) < 0.03] = WH
        px[(np.abs(X) < 0.1) & (Y > -0.42) & (Y < -0.3)] = 0.6
    elif kind == "tach":
        a = lambda v: (215 + v * 8.3) % 360
        arc(a(21), a(27), 0.74, 0.84, GREEN)
        ticks(a(27), a(27), 360, 0.66, 0.93, 3.0, RED)
        ticks(a(0), a(35), 5 * 8.3, 0.80, 0.93, 2.5)
        ticks(a(0), a(35), 8.3, 0.87, 0.93, 1.3)
        for v in range(0, 36, 5):
            dot(a(v), 0.6, 0.04)
    elif kind == "small":
        arc(300, 60, 0.70, 0.86, GREEN)
        arc(225, 240, 0.70, 0.86, RED)
        arc(120, 135, 0.70, 0.86, RED)
        ticks(225, 135, 45, 0.70, 0.93, 4.0)
        px[(np.abs(Y + 0.45) < 0.05) & (np.abs(X) < 0.3)] = WH * 0.7
    elif kind == "clock":
        px[(np.abs(X) < 0.62) & (np.abs(Y) < 0.26)] = np.array([0.55, 0.6, 0.5])
        draw_text(px, "12:34", int(n * 0.25), int(n * 0.41), int(n * 0.08), int(n * 0.18), np.array([0.08, 0.1, 0.08]))
        ticks(0, 330, 30, 0.84, 0.95, 3.0)
    elif kind == "fuel":
        px[:] = 0.06
        for ang, w_ in ((0, 0.16), (270, 0.14), (90, 0.14)):
            dot(ang, 0.62, 0.05)
        px[(np.abs(X) < 0.22) & (Y > 0.7) & (Y < 0.86)] = WH
        px[(np.abs(X) < 0.15) & (Y < -0.66) & (Y > -0.8)] = RED
        arc(0, 360, 0.93, 1.0, WH * 0.6)
    px[R > 0.995] = 0.02
    return px


def radio_px(kind, w=300, h=80):
    px = np.zeros((h, w, 3)) + 0.11
    px[:2] = px[-2:] = 0.2
    RED, WH = np.array([1.0, 0.18, 0.08]), np.array([0.8, 0.8, 0.78])
    if kind in ("Com1", "Com2", "GPS", "Xpdr"):
        txt = {"Com1": ("121.00", "123.00"), "Com2": ("131.00", "121.00"), "GPS": ("--273", "1550"), "Xpdr": ("1200", "")}[kind]
        for k, s in enumerate(txt):
            if not s:
                continue
            x0 = int(w * (0.12 + 0.44 * k))
            px[int(h * 0.38):int(h * 0.9), x0 - 4:x0 + int(w * 0.33)] = 0.015
            draw_text(px, s, x0, int(h * 0.48), int(w * 0.035), int(h * 0.32), RED)
        for i in range(6):
            px[int(h * 0.1):int(h * 0.24), int(w * (0.2 + 0.1 * i)):int(w * (0.2 + 0.1 * i) + 10)] = WH * 0.7
    else:  # audio panel: rows of push buttons
        for i in range(12):
            for j in range(2):
                x0, y0 = int(w * (0.08 + 0.07 * i)), int(h * (0.2 + 0.4 * j))
                px[y0:y0 + int(h * 0.22), x0:x0 + int(w * 0.045)] = WH * (0.9 if (i + j) % 3 else 0.5)
    return px


def card_px(w=256, h=128):
    px = np.zeros((h, w, 3)) + 0.03
    for i in range(0, w, 8):
        px[int(h * 0.55):int(h * (0.85 if i % 32 == 0 else 0.7)), i:i + 2] = 0.9
    for i in range(16, w, 64):
        draw_text(px, "33" if i < 64 else ("3" if i > 150 else "0"), i, int(h * 0.12), 12, 32, np.array([0.9, 0.9, 0.88]))
    px[:, w // 2 - 1:w // 2 + 1] = np.array([0.9, 0.4, 0.1])
    return px


def noisy(name, color, rough, scale, strength, metal=0.0, var=0.0, dark=None):
    """Plain surface with a noise bump and optional colour variation."""
    m = K.plain(name, color, rough, metal)
    nt, b = K._bsdf(m)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 1.0
    nz.inputs["Detail"].default_value = 6.0
    nt.links.new(K._coords(nt, scale), nz.inputs["Vector"])
    K._bump(nt, b, nz.outputs["Fac"], strength)
    if var:
        nz2 = nt.nodes.new("ShaderNodeTexNoise")
        nz2.inputs["Scale"].default_value = 1.0
        nz2.inputs["Detail"].default_value = 4.0
        nt.links.new(K._coords(nt, scale * var), nz2.inputs["Vector"])
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.35
        ramp.color_ramp.elements[0].color = dark or tuple(c * 0.7 for c in color[:3]) + (1,)
        ramp.color_ramp.elements[1].position = 0.65
        ramp.color_ramp.elements[1].color = color
        nt.links.new(nz2.outputs["Fac"], ramp.inputs["Fac"])
        nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    return m


def corrugated(name, color, pitch=6.0):
    m = K.plain(name, color, 0.4, 0.6)
    nt, b = K._bsdf(m)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = pitch
    wv.bands_direction = "X"
    nt.links.new(K._coords(nt, 1.0), wv.inputs["Vector"])
    K._bump(nt, b, wv.outputs["Fac"], 0.25)
    return m


def material():
    F = {
        "seat": K.fabric("SeatCloth", srgb(0.50, 0.50, 0.49), scale=420, strength=0.45),
        "carpet": K.fabric("Carpet", srgb(0.17, 0.17, 0.17), scale=500, strength=0.6),
        "plastic": noisy("CabinPlasticGrain", srgb(0.73, 0.72, 0.69), 0.55, 220, 0.08),
        "headliner": K.fabric("HeadlinerCloth", srgb(0.80, 0.79, 0.76), scale=300, strength=0.12),
        "glare": K.fabric("GlareshieldVinyl", srgb(0.05, 0.05, 0.055), scale=600, strength=0.3),
        "grey": noisy("PanelPaint", srgb(0.52, 0.53, 0.54), 0.5, 400, 0.05),
        "black": noisy("PanelBlackTexture", srgb(0.07, 0.07, 0.075), 0.55, 500, 0.08),
        "rubber": noisy("Rubber", srgb(0.05, 0.05, 0.05), 0.8, 300, 0.2),
        "chrome": K.plain("Chrome", srgb(0.82, 0.82, 0.84), 0.18, 1.0),
        "paint": K.plain("AirframeGloss", srgb(0.93, 0.93, 0.91), 0.22),
        "grass": noisy("Grass", srgb(0.44, 0.55, 0.26), 0.95, 0.08, 0.3, var=0.4, dark=srgb(0.36, 0.46, 0.20)),
        "asphalt": noisy("Asphalt", srgb(0.43, 0.43, 0.41), 0.85, 1.5, 0.2, var=0.06, dark=srgb(0.33, 0.33, 0.32)),
        "marking": noisy("RunwayPaint", srgb(0.90, 0.90, 0.88), 0.7, 0.5, 0.05, var=0.3, dark=srgb(0.74, 0.74, 0.72)),
        "hangar": corrugated("HangarCladding", srgb(0.84, 0.84, 0.82)),
        "hdoor": corrugated("HangarDoor", srgb(0.58, 0.60, 0.62), 2.0),
        "trees": K.fabric("Foliage", srgb(0.17, 0.27, 0.11), scale=0.6, strength=0.8),
        "trees2": K.fabric("Foliage2", srgb(0.27, 0.37, 0.15), scale=0.6, strength=0.8),
    }
    paint("Cabin", F["plastic"])
    paint("Cabin", F["headliner"], only="Headliner")
    paint("Cabin", F["headliner"], only="Overhead")
    for part in ("Floor", "ToeBoard", "Firewall"):
        paint("Cabin", F["carpet"], only=part)
    paint("Cabin", F["rubber"], only="armrest")
    paint("Panel", F["black"])
    paint("Panel", F["glare"], only="Glareshield")
    for part in ("Panel_Left", "Panel_Right", "Glovebox", "BreakerPlate"):
        paint("Panel", F["grey"], only=part)
    paint("Panel", F["chrome"], only="Latch")
    for s in ("Seat_Left", "Seat_Right"):
        paint(s, F["seat"])
        paint(s, C["dark"], only="rails")
        paint(s, C["dark"], only="pan")
    for name in ("Yoke_Left", "Yoke_Right", "Pedals_Left", "Pedals_Right", "TrimWheel"):
        paint(name, F["rubber"], only="horns")
        paint(name, F["rubber"], only="pedal")
        paint(name, F["rubber"], only="toe")
        paint(name, F["rubber"], only="wheel")
        paint(name, F["chrome"], only="shaft")
    paint("Airframe", F["paint"])
    for part in ("Prop", "Wheel", "GearLeg", "NoseLeg"):
        paint("Airframe", C["dark"], only=part)
    paint("Airframe", F["rubber"], only="Wheel")
    paint("Airfield", F["grass"], only="Ground")
    paint("Airfield", F["asphalt"], only="Runway")
    paint("Airfield", F["asphalt"], only="Taxiway")
    for h in ("Hangar_A", "Hangar_B", "Hangar_C"):
        paint(h, F["hangar"], only="body")
        paint(h, F["hdoor"], only="door")
    paint("Airfield", F["trees"], only="_0")
    paint("Airfield", F["trees2"], only="_1")
    # instrument faces
    kinds = {"Airspeed": "asi", "Attitude": "att", "Altimeter": "alt", "TurnCoordinator": "tc", "Heading": "hdg",
             "VerticalSpeed": "vsi", "VOR1": "vor", "VOR2": "vor", "ADF": "adf", "Tachometer": "tach", "Clock": "clock",
             "Suction": "small", "Ammeter": "small", "FuelQty_Left": "small", "FuelQty_Right": "small"}
    cache = {}
    for name, kind in kinds.items():
        if kind not in cache:
            cache[kind] = img_mat(f"Dial_{kind}", dial_px(kind), rough=0.3)
        paint(name, cache[kind], only="card" if name in ("Heading", "Attitude") else "face")
        paint(name, F["black"], only="bezel")
    paint("FuelSelector", img_mat("Dial_fuel", dial_px("fuel", 128), rough=0.5), only="plate")
    paint("Compass", img_mat("CompassCard", card_px(), rough=0.3), only="card")
    for name in ("Audio", "Com1", "Com2", "Xpdr", "GPS"):
        paint("Avionics", img_mat(f"EmitRadio{name}", radio_px(name), rough=0.35, emit=0.9), only=f"{name}_face")
    # runway markings: threshold piano keys, designator 27, centreline, edges, aiming points
    a = bpy.data.objects["Airfield"]
    zc, t = GROUND + 0.013, 0.006
    items = []
    for s in (-1, 1):
        for i in range(4):
            items.append(((1.8, 24, t), (s * (2.7 + 3.6 * i), 18, zc)))
        items.append(((0.9, 1820, t), (s * 14.4, 895, zc)))
        items.append(((4.0, 45, t), (s * 7.5, 322, zc)))
    items.append(((28.8, 1.2, t), (0, 4.0, zc)))
    for k in range(29):
        items.append(((0.9, 36, t), (0, 78 + 60 * k, zc)))
    for ch, x0 in (("2", -7.6), ("7", 2.6)):
        for x0_, y0, x1, y1 in seg_rects(ch, x0, 36, 5.0, 18.0, 1.5):
            items.append(((x1 - x0_, y1 - y0, t), ((x0_ + x1) / 2, (y0 + y1) / 2, zc)))
    mbox("RunwayMarkings", items, F["marking"], a)


def area(name, loc, size, target, power, color=(1.0, 0.98, 0.95)):
    a = bpy.data.lights.new(name, "AREA")
    a.shape, a.size, a.size_y, a.energy, a.color = "RECTANGLE", size[0], size[1], power, color
    ob = K.link(bpy.data.objects.new(name, a))
    ob.location = loc
    look_at(ob, target)
    return ob


def light():
    sc = bpy.context.scene
    world = bpy.data.worlds.new("AirfieldSky")
    sc.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.80, 0.84, 0.90)
    bg.inputs["Strength"].default_value = 0.8
    # morning sun, high behind-left of the aircraft (heading west on 27)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy, sun.color, sun.angle = 4.0, (1.0, 0.94, 0.86), math.radians(1.5)
    so = K.link(bpy.data.objects.new("Sun", sun))
    so.location = (-30, -40, 50)
    look_at(so, (0, 0, 0))
    # soft daylight entering through the windscreen and door windows
    area("CabinSkyFill", (0, -0.45, 1.28), (0.7, 0.5), (0, 0.56, 0.8), 18, (1.0, 0.98, 0.95))
    area("WindscreenBounce", (0, 0.92, 1.28), (1.0, 0.35), (0, -0.7, 0.8), 18, (1.0, 0.98, 0.96))
    area("DoorFill_L", (-0.78, -0.15, 1.05), (0.9, 0.5), (0.0, 0.35, 0.7), 30, (1.0, 0.96, 0.9))
    area("DoorFill_R", (0.78, -0.15, 1.05), (0.9, 0.5), (0.0, 0.35, 0.7), 22, (0.98, 0.98, 1.0))
    area("PedalWell", (0, 0.25, 0.5), (0.6, 0.3), (0, 0.8, 0.1), 2.5, (1.0, 0.98, 0.95))


def placard_px(w=256, h=128, bg=0.92, ink=0.12, rows=7, seed=0, title=True):
    r = np.random.default_rng(seed)
    px = np.zeros((h, w, 3)) + bg
    px[:3] = px[-3:] = ink
    px[:, :3] = px[:, -3:] = ink
    y = h - 18
    for k in range(rows):
        x = 12
        if k == 0 and title:
            px[y - 8:y, w // 4:3 * w // 4] = ink
            y -= int(h * 0.8 / rows)
            continue
        while x < w - 20:
            ln = int(r.integers(8, 40))
            px[y - 4:y, x:min(w - 12, x + ln)] = ink
            x += ln + 6
        y -= int(h * 0.8 / rows)
        if y < 10:
            break
    return px


def detail():
    dm = {
        "placard": img_mat("PlacardWhite", placard_px(seed=1), rough=0.6),
        "placard_b": img_mat("PlacardBlack", placard_px(bg=0.06, ink=0.85, seed=2, rows=9), rough=0.5),
        "label": img_mat("LabelStrip", placard_px(512, 32, bg=0.07, ink=0.8, rows=2, seed=3, title=False), rough=0.5),
        "chrome": K.plain("ChromeDetail", srgb(0.8, 0.8, 0.82), 0.2, 1.0),
        "black": K.plain("DetailBlack", srgb(0.04, 0.04, 0.045), 0.45),
        "belt": K.fabric("SeatBelt", srgb(0.22, 0.22, 0.24), scale=600, strength=0.3),
        "orange": K.plain("WindsockOrange", srgb(0.95, 0.42, 0.08), 0.7),
        "white": K.plain("WindsockWhite", srgb(0.92, 0.92, 0.9), 0.7),
        "yellow": K.plain("SignYellow", srgb(0.95, 0.78, 0.1), 0.5),
        "lightcap": K.plain("EdgeLightCap", srgb(0.95, 0.85, 0.55), 0.3),
        "green": K.plain("ThresholdGreen", srgb(0.2, 0.75, 0.3), 0.3),
        "tyre": K.plain("TyreRubber", srgb(0.25, 0.25, 0.25), 0.9),
        "metal": K.plain("PoleMetal", srgb(0.55, 0.56, 0.57), 0.4, 0.8),
        "paper": K.plain("ChecklistCard", srgb(0.95, 0.93, 0.86), 0.5),
    }
    g = group("Details")
    # panel placards and switch labels
    for i, (pxx, pyy, w, h) in enumerate(((415, 425, 0.055, 0.04), (1160, 437, 0.05, 0.03), (545, 549, 0.06, 0.012))):
        x, z = px2(pxx, pyy)
        D.plane_uv(f"Placard_panel{i}", w, h, (x, PY - 0.0125, z), dm["placard"], g)
    x, z = px2(620, 648)
    D.plane_uv("Label_switches", 0.27, 0.010, (x, PY - 0.0015, z), dm["label"], g)
    x, z = px2(880, 650)
    D.plane_uv("Label_engine", 0.16, 0.010, (x, PY - 0.0015, z), dm["label"], g)
    x, z = px2(1000, 368)
    D.plane_uv("Placard_hobbs", 0.05, 0.012, (x, PY - 0.0125, z), dm["placard"], g)
    # panel screws
    screws = []
    for x0, x1, z0, z1 in ((-0.48, -0.002, 0.715, 0.975), (0.192, 0.48, 0.715, 0.975)):
        for x in (x0, x1):
            for z in (z0, z1):
                screws.append((0.0025, 0.003, (x, PY - 0.0095, z)))
    mcyl("Panel_screws", screws, dm["chrome"], g, seg=8)
    # door placards (black with white print, like the photo)
    for s in (-1, 1):
        D.plane_uv(f"Placard_door{s}", 0.07, 0.10, (s * 0.556, 0.18, 0.62), dm["placard_b"], g, rot=(0, 0, -s * PI / 2))
        D.plane_uv(f"Placard_post{s}", 0.03, 0.05, (s * 0.553, 0.42, 0.95), dm["placard"], g, rot=(0, 0, -s * PI / 2))
        # door handle and window latch
        box(f"DoorHandle{s}", (0.03, 0.12, 0.025), (s * 0.545, 0.05, 0.70), dm["chrome"], g, bevel=0.008)
        box(f"WindowLatch{s}", (0.02, 0.05, 0.02), (s * 0.545, -0.5, 0.79), dm["black"], g, bevel=0.005)
        # fresh-air eyeball vents in the upper corners
        cyl(f"Vent{s}_ring", 0.035, 0.03, (s * 0.50, 0.32, 1.33), dm["chrome"], g, rot=(math.radians(60), 0, s * 0.5), seg=20)
        cyl(f"Vent{s}_nozzle", 0.022, 0.05, (s * 0.495, 0.30, 1.31), dm["black"], g, rot=(math.radians(60), 0, s * 0.5), seg=16)
        # shoulder harness from the rear door post down to the seat side
        x = s * 0.5
        D.tube(f"Harness{s}", [(s * 0.55, -0.85, 1.32), (s * 0.52, -0.72, 1.0), (s * 0.46, -0.62, 0.7), (s * 0.12, -0.36, 0.42)],
               0.012, dm["belt"], g, seg=6)
        D.tube(f"LapBelt{s}", [(s * 0.50, -0.55, 0.30), (s * 0.48, -0.30, 0.41), (s * 0.30, -0.20, 0.42)], 0.012, dm["belt"], g, seg=6)
        # seat back buttons (headrest posts) as in the photo
        for k in (-1, 1):
            cyl(f"SeatButton{s}{k}", 0.018, 0.012, (s * 0.27 + k * 0.12, -0.68, 0.985), dm["black"], g, seg=16,
                rot=(math.radians(12), 0, 0))
    # microphone and jacks on the left kick panel
    box("MicHolder", (0.02, 0.05, 0.06), (-0.545, 0.62, 0.84), dm["black"], g, bevel=0.006)
    mcyl("HeadsetJacks", [(0.006, 0.02, (-0.46 + 0.02 * i, PY - 0.01, 0.6)) for i in range(4)], dm["chrome"], g, seg=10)
    # key ring and tag hanging from the ignition key
    x, z = px2(428, 625)
    ring("KeyRing", 0.009, 0.011, 0.002, (x, PY - 0.045, z - 0.012), dm["chrome"], g, seg=16, rot=(0, PI / 2, 0))
    box("KeyTag", (0.004, 0.028, 0.045), (x, PY - 0.05, z - 0.045), dm["orange"], g, bevel=0.003)
    # dome light / speaker in the overhead console
    box("DomeLight", (0.08, 0.05, 0.006), (0, 0.06, 1.338), dm["white"], g, bevel=0.002)
    mcyl("Speaker", [(0.035, 0.004, (0, 0.18, 1.338))], dm["black"], g, seg=24)
    # laminated checklist on the right seat
    box("Checklist", (0.16, 0.24, 0.004), (0.25, -0.25, 0.395), dm["paper"], g, rot=(0, 0, math.radians(-12)), bevel=0.001)
    D.plane_uv("Checklist_print", 0.15, 0.23, (0.25, -0.25, 0.398), dm["placard"], g, rot=(-PI / 2, 0, math.radians(-12)))
    # compass deviation card
    D.plane_uv("Compass_devcard", 0.04, 0.02, (0.05, PY + 0.0, 1.045), dm["placard"], g)

    # ----- airfield furniture
    a = bpy.data.objects["Airfield"]
    ws = group("Windsock", (-85, 150, GROUND))
    ws.parent = a
    ws.location = (-85, 150, GROUND)
    cyl("Windsock_pole", 0.06, 4.5, (0, 0, 2.25), dm["metal"], ws, seg=10)
    for k in range(5):
        r0, r1 = 0.45 - 0.06 * k, 0.45 - 0.06 * (k + 1)
        cyl(f"Windsock_band{k}", r0, 0.5, (0.27 + 0.5 * k, 0.12 * k, 4.3 - 0.05 * k), dm["orange"] if k % 2 == 0 else dm["white"],
            ws, r2=r1, rot=(0, PI / 2 + 0.08, 0.22), seg=16, caps=False, bevel=0)
    bm = bmesh.new()
    bmg = bmesh.new()
    for s in (-1, 1):
        for k in range(31):
            bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=0.08, radius2=0.06, depth=0.35,
                                  matrix=K._m((s * 15.8, 2 + 60 * k, GROUND + 0.175)))
    for xk in (-15.8, -14.6, -13.4, 13.4, 14.6, 15.8):
        bmesh.ops.create_cone(bmg, cap_ends=True, segments=8, radius1=0.08, radius2=0.06, depth=0.3,
                              matrix=K._m((xk, 3.0, GROUND + 0.15)))
    K.finish("RunwayEdgeLights", bm, dm["lightcap"], a)
    K.finish("ThresholdLights", bmg, dm["green"], a)
    sign = group("TaxiSign", (26, 115, GROUND))
    sign.parent = a
    sign.location = (26, 115, GROUND)
    box("TaxiSign_board", (2.2, 0.25, 0.75), (0, 0, 0.75), dm["yellow"], sign, bevel=0.03, rot=(0, 0, math.radians(-20)))
    mbox("TaxiSign_legs", [((0.06, 0.06, 0.4), (sx, 0, 0.2)) for sx in (-0.8, 0.8)], dm["metal"], sign)
    marks = []
    for k in range(14):
        y = rnd.uniform(240, 720)
        marks.append(((rnd.uniform(0.3, 0.6), rnd.uniform(15, 55), 0.004),
                      (rnd.choice([-1, 1]) * rnd.uniform(1.8, 4.0), y, GROUND + 0.011), (0, 0, rnd.uniform(-0.01, 0.01))))
    mbox("TyreMarks", marks, dm["tyre"], a)


def atmosphere():
    world = bpy.context.scene.world
    nt = world.node_tree
    bg = nt.nodes.get("Background")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(tc.outputs["Generated"], sep.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.0, srgb(0.86, 0.88, 0.89)
    els[1].position, els[1].color = 0.5, srgb(0.42, 0.60, 0.86)
    e = els.new(0.08)
    e.color = srgb(0.70, 0.79, 0.90)
    nt.links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    # thin high cloud streaks
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (1.5, 4.0, 9.0)
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"])
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 2.2
    nz.inputs["Detail"].default_value = 8.0
    nz.inputs["Roughness"].default_value = 0.62
    nt.links.new(mp.outputs["Vector"], nz.inputs["Vector"])
    cr = nt.nodes.new("ShaderNodeValToRGB")
    cr.color_ramp.elements[0].position, cr.color_ramp.elements[0].color = 0.52, (0, 0, 0, 1)
    cr.color_ramp.elements[1].position, cr.color_ramp.elements[1].color = 0.78, (0.85, 0.85, 0.85, 1)
    nt.links.new(nz.outputs["Fac"], cr.inputs["Fac"])
    mask = nt.nodes.new("ShaderNodeMapRange")
    mask.inputs["From Min"].default_value, mask.inputs["From Max"].default_value = 0.03, 0.25
    nt.links.new(sep.outputs["Z"], mask.inputs["Value"])
    mul = nt.nodes.new("ShaderNodeMath")
    mul.operation = "MULTIPLY"
    nt.links.new(cr.outputs["Color"], mul.inputs[0])
    nt.links.new(mask.outputs["Result"], mul.inputs[1])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    nt.links.new(mul.outputs["Value"], mix.inputs["Factor"])
    nt.links.new(ramp.outputs["Color"], mix.inputs["A"])
    mix.inputs["B"].default_value = srgb(0.96, 0.96, 0.97)
    nt.links.new(mix.outputs["Result"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = 1.0
    # small glowing indicators on the panel (low-voltage annunciator, transponder reply, GPS message)
    g = bpy.data.objects["Details"]
    leds = [("EmitLowVolt", (1.0, 0.25, 0.1), px2(560, 365)), ("EmitXpdrReply", (1.0, 0.65, 0.1), px2(820, 505)),
            ("EmitGPSMsg", (0.3, 1.0, 0.4), px2(935, 545))]
    for name, col, (x, z) in leds:
        m = K.plain(name, srgb(*col), 0.3, emit=4.0)
        cyl(name, 0.0028, 0.004, (x, PY - 0.024 if "LowVolt" not in name else PY - 0.012, z), m, g, rot=YAXIS, seg=10, bevel=0)
    # distant haze band over the tree line so the horizon softens like the photo
    hz = K.plain("EmitHorizonHaze", srgb(0.86, 0.88, 0.89), 0.9, emit=0.25)
    a = bpy.data.objects["Airfield"]
    box("HorizonHaze_far", (2300, 2, 2.0), (0, 2390, GROUND + 1.0), hz, a, bevel=0)


def camera():
    cam = bpy.data.cameras.new("PilotEye")
    cam.lens, cam.sensor_width = 19, 36
    co = K.link(bpy.data.objects.new("PilotEye", cam))
    co.location = EYE
    look_at(co, (-0.10, 1.6, 0.92))
    bpy.context.scene.camera = co


run(form, colour, material, light, detail, atmosphere, camera)
