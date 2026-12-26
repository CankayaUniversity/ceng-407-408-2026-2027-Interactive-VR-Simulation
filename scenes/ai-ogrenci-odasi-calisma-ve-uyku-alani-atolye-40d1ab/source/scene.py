from atelier_kit import K, D, M, CLAY, box, cyl, group, srgb, paint, look_at, run
import math

import bmesh
import bpy
import numpy as np

# Student bedroom / study at night: bed on the left, bookcase + navy cabinet, desk with two monitors,
# gaming PC on a walnut side table, window with roman blind and radiator on the right.
W, BACK_Y, FRONT_Y, CEIL = 3.5, 2.2, -2.1, 2.62
WT, RT = 0.12, 0.3                     # inner walls / thick outer wall (window wall, right)
WIN = (-0.75, 1.05, 0.85, 2.25)        # window opening in the right wall: y0, y1, z0, z1
K.ROOM_W, K.BACK_Y, K.FRONT_Y, K.CEIL = W, BACK_Y, FRONT_Y, CEIL
rnd = np.random.default_rng(5)
ROLES = {}
MAT = {}
PI = math.pi


# ---------------------------------------------------------------- helpers: every mesh gets a role, painted later
def reg(role, ob):
    ROLES.setdefault(role, []).append(ob)
    return ob


def bx(role, name, size, loc, parent=None, **kw):
    return reg(role, box(name, size, loc, MAT.get(role, CLAY), parent, **kw))


def cy(role, name, r, h, loc, parent=None, **kw):
    return reg(role, cyl(name, r, h, loc, MAT.get(role, CLAY), parent, **kw))


def sl(role, name, pts, depth, parent=None, **kw):
    return reg(role, D.slab(name, pts, depth, MAT.get(role, CLAY), parent, **kw))


def tb(role, name, pts, radius, parent=None, seg=8):
    return reg(role, D.tube(name, pts, radius, MAT.get(role, CLAY), parent, seg=seg))


def merged(role, name, items, parent=None, bevel=0.0, seg=1):
    """Many small boxes (size, loc, rot) as one mesh: frets, keys, radiator fins, blades."""
    bm = bmesh.new()
    for size, loc, rot in items:
        bmesh.ops.create_cube(bm, size=1.0, matrix=K._m(loc, rot, size))
    return reg(role, K.finish(name, bm, MAT.get(role, CLAY), parent, bevel=bevel, seg=seg))


def blob(role, name, radius, loc, parent=None, squash=0.5, noise=0.01, sub=3):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=radius)
    for v in bm.verts:
        v.co.z = max(v.co.z * squash, -radius * 0.2) + radius * 0.2
        v.co += v.normal * rnd.normal(0, noise)
    return reg(role, K.finish(name, bm, MAT.get(role, CLAY), parent, loc=loc))


# ================================================================ 1 FORM
def shell():
    g = group("Room")
    mid, L = (BACK_Y + FRONT_Y) / 2, BACK_Y - FRONT_Y
    bx("floor", "Floor", (W + 0.2, L + 0.1, 0.02), (0, mid, -0.01), g, bevel=0)
    bx("ceiling", "Ceiling", (W + 0.2, L + 0.1, 0.02), (0, mid, CEIL + 0.01), g, bevel=0)
    bx("wall", "WallBack", (W + 2 * RT, WT, CEIL), (0, BACK_Y + WT / 2, CEIL / 2), g, bevel=0)
    bx("wall", "WallFront", (W + 2 * RT, WT, CEIL), (0, FRONT_Y - WT / 2, CEIL / 2), g, bevel=0)
    bx("wall", "WallLeft", (WT, L, CEIL), (-W / 2 - WT / 2, mid, CEIL / 2), g, bevel=0)
    o0, o1, z0, z1 = WIN
    for i, (a0, a1, b0, b1) in enumerate([(FRONT_Y, o0, 0, CEIL), (o1, BACK_Y, 0, CEIL), (o0, o1, 0, z0), (o0, o1, z1, CEIL)]):
        bx("wall", f"WallRight_{i}", (RT, a1 - a0, b1 - b0), (W / 2 + RT / 2, (a0 + a1) / 2, (b0 + b1) / 2), g, bevel=0)
    # skirting and two-step cornice on all four walls
    sk, sd = 0.07, 0.014
    for name, size, loc in [("SkirtBack", (W, sd, sk), (0, BACK_Y - sd / 2, sk / 2)),
                            ("SkirtFront", (W, sd, sk), (0, FRONT_Y + sd / 2, sk / 2)),
                            ("SkirtLeft", (sd, L, sk), (-W / 2 + sd / 2, mid, sk / 2)),
                            ("SkirtRight", (sd, L, sk), (W / 2 - sd / 2, mid, sk / 2))]:
        bx("trim", name, size, loc, g, bevel=0.004)
    for k, (d, h, z) in enumerate([(0.05, 0.06, CEIL - 0.03), (0.1, 0.025, CEIL - 0.0125)]):
        bx("trim", f"CorniceBack{k}", (W, d, h), (0, BACK_Y - d / 2, z), g, bevel=0.008, seg=3)
        bx("trim", f"CorniceFront{k}", (W, d, h), (0, FRONT_Y + d / 2, z), g, bevel=0.008, seg=3)
        bx("trim", f"CorniceLeft{k}", (d, L, h), (-W / 2 + d / 2, mid, z), g, bevel=0.008, seg=3)
        bx("trim", f"CorniceRight{k}", (d, L, h), (W / 2 - d / 2, mid, z), g, bevel=0.008, seg=3)
    # entrance door on the front wall (behind the trainee)
    dg = group("Door", (0.95, FRONT_Y, 0))
    bx("door", "Door_leaf", (0.84, 0.04, 2.02), (0, 0.02, 1.01), dg, bevel=0.006)
    for s in (-1, 1):
        bx("trim", f"Door_jamb{s}", (0.07, 0.03, 2.1), (s * 0.455, 0.015, 1.05), dg, bevel=0.006)
    bx("trim", "Door_head", (0.98, 0.03, 0.07), (0, 0.015, 2.1), dg, bevel=0.006)
    for k in range(2):
        bx("door", f"Door_panel{k}", (0.6, 0.012, 0.75), (0, 0.045, 0.55 + k * 0.92), dg, bevel=0.008, seg=2)
    # ceiling light: slim disc with an LED ring
    lg = group("CeilingLight", (0.1, 0.25, CEIL))
    cy("plastic_white", "CeilingLight_base", 0.3, 0.045, (0, 0, -0.025), lg, seg=72, bevel=0.012)
    cy("diffuser", "CeilingLight_diffuser", 0.25, 0.012, (0, 0, -0.052), lg, seg=72, bevel=0.004)
    ring = cy("led", "CeilingLight_ring", 0.28, 0.014, (0, 0, -0.054), lg, seg=72, bevel=0, caps=False)
    ring.modifiers.new("Thick", "SOLIDIFY").thickness = 0.02


def window():
    o0, o1, z0, z1 = WIN
    g = group("Window")
    x = W / 2 + 0.17
    t = 0.07
    mid, ln, zc, hz = (o0 + o1) / 2, o1 - o0, (z0 + z1) / 2, z1 - z0
    split = o0 + ln * 0.45
    transom = z0 + hz * 0.3
    parts = [((t, ln, 0.07), (x, mid, z1 - 0.035)), ((t, ln, 0.07), (x, mid, z0 + 0.035)),
             ((t, 0.07, hz), (x, o0 + 0.035, zc)), ((t, 0.07, hz), (x, o1 - 0.035, zc)),
             ((t, 0.08, hz), (x, split, zc)), ((t, o1 - split, 0.07), (x, (o1 + split) / 2, transom)),
             ((t, split - o0, 0.07), (x, (o0 + split) / 2, transom))]
    for i, (s, l) in enumerate(parts):
        bx("plastic_white", f"Window_frame{i}", s, l, g, bevel=0.01, seg=2)
    # sash profiles stepping inwards (depth of a PVC window)
    for i, (y0, y1) in enumerate([(o0 + 0.07, split - 0.04), (split + 0.04, o1 - 0.07)]):
        for j, (s, l) in enumerate([((0.03, y1 - y0, 0.05), (x - 0.05, (y0 + y1) / 2, z1 - 0.095)),
                                    ((0.03, y1 - y0, 0.05), (x - 0.05, (y0 + y1) / 2, transom + 0.06)),
                                    ((0.03, 0.05, z1 - transom - 0.13), (x - 0.05, y0 + 0.025, (z1 + transom) / 2 - 0.01)),
                                    ((0.03, 0.05, z1 - transom - 0.13), (x - 0.05, y1 - 0.025, (z1 + transom) / 2 - 0.01))]):
            bx("plastic_white", f"Window_sash{i}_{j}", s, l, g, bevel=0.008)
    bx("trim", "Window_sill", (0.24, ln + 0.12, 0.03), (W / 2 + 0.045, mid, z0 - 0.015), g, bevel=0.006)
    return g


def blind():
    o0, o1, _, _ = WIN
    mid, ln = (o0 + o1) / 2, o1 - o0 + 0.6
    g = group("Blind")
    xg = W / 2 - 0.1
    bx("blind", "Blind_box", (0.12, ln, 0.34), (xg, mid, CEIL - 0.2), g, bevel=0.012)
    for i in range(4):  # folded pleats of the roman blind
        bx("blind", f"Blind_pleat{i}", (0.04, ln - 0.05, 0.055), (xg - 0.07, mid, CEIL - 0.1 - i * 0.065), g,
           bevel=0.02, seg=3)
    pts = [(-ln / 2, 0.0), (ln / 2, 0.0)]
    n = 120
    for k in range(n + 1):
        u = 1 - k / n
        pts.append((u * ln - ln / 2, -0.12 - 0.07 * (0.5 + 0.5 * math.cos(u * 6 * 2 * PI))))
    sl("blind", "Blind_valance", pts, 0.014, g, loc=(xg - 0.07, mid, CEIL - 0.32), rot=(PI / 2, 0, -PI / 2), bevel=0.003)
    return g


def radiator():
    yc = (WIN[0] + WIN[1]) / 2 - 0.15
    g = group("Radiator", (W / 2 - 0.07, yc, 0))
    L, H = 1.3, 0.6
    bx("radiator", "Radiator_back", (0.03, L, H), (0.025, 0, 0.16 + H / 2), g, bevel=0.01)
    merged("radiator", "Radiator_fins", [((0.04, 0.032, H - 0.03), (-0.01, -L / 2 + 0.025 + i * 0.05, 0.16 + H / 2), (0, 0, 0))
                                         for i in range(int(L / 0.05))], g, bevel=0.012, seg=2)
    bx("radiator", "Radiator_grille", (0.075, L, 0.015), (0.005, 0, 0.16 + H + 0.008), g, bevel=0.004)
    for s in (-1, 1):
        bx("radiator", f"Radiator_cap{s}", (0.075, 0.015, H), (0.005, s * (L / 2 + 0.007), 0.16 + H / 2), g, bevel=0.004)
    return g


def bed():
    g = group("Bed", (-1.2, -1.1, 0))
    w, l = 0.95, 2.0
    bx("birch", "Bed_frame", (w + 0.06, l + 0.06, 0.3), (0, 0, 0.17), g, bevel=0.012)
    bx("birch", "Bed_plinth", (w - 0.04, l - 0.04, 0.03), (0, 0, 0.015), g, bevel=0.004)
    bx("white_fabric", "Bed_mattress", (w, l, 0.2), (0, 0, 0.42), g, bevel=0.045, seg=3)
    # turquoise fitted sheet: rumpled on top, hanging over the room side (+x) and the foot (+y)
    nu, nv, hang, top = 22, 30, 0.22, 0.54
    grid = []
    for j in range(nv + 1):
        t = -l / 2 - 0.02 + (l + 0.04 + hang) * j / nv
        row = []
        for i in range(nu + 1):
            s = -w / 2 - 0.02 + (w + 0.04 + hang) * i / nu
            ox, oy = max(0.0, s - w / 2 - 0.02), max(0.0, t - l / 2 - 0.02)
            xx = min(s, w / 2 + 0.045) + 0.12 * ox * ox
            yy = min(t, l / 2 + 0.045) + 0.12 * oy * oy
            zz = top - max(ox, oy) - 0.3 * min(ox, oy)
            zz += 0.012 * math.sin(yy * 9 + xx * 4) + 0.008 * math.sin(yy * 23 - xx * 13) + rnd.normal(0, 0.002)
            xx += 0.01 * math.sin(yy * 17) * (ox > 0)
            yy += 0.012 * math.sin(xx * 19) * (oy > 0)
            row.append((xx, yy, zz))
        grid.append(row)
    reg("turquoise", D.sheet("Bed_sheet", grid, CLAY, g, thickness=0.008, soft=1))
    bx("white_fabric", "Bed_pillow", (0.62, 0.4, 0.13), (0, -l / 2 + 0.27, 0.6), g, bevel=0.05, seg=2, soft=2)
    return g


def cabinet():
    """Navy wardrobe; its weathered light-blue door faces the room (+x)."""
    g = group("Cabinet", (-W / 2 + 0.25, 0.2, 0), 90)
    w, d, h = 0.55, 0.46, 1.55
    bx("navy", "Cabinet_body", (w, d, h), (0, 0, h / 2), g, bevel=0.01)
    bx("navy", "Cabinet_plinth", (w - 0.04, d - 0.04, 0.06), (0, 0.0, 0.03), g, bevel=0.004)
    bx("sky_blue", "Cabinet_door", (w - 0.06, 0.022, h - 0.08), (0.0, -d / 2 - 0.011, h / 2 + 0.01), g, bevel=0.006)
    bx("sky_blue", "Cabinet_edge", (0.02, d - 0.04, h - 0.1), (w / 2 + 0.008, 0, h / 2), g, bevel=0.004)
    return g


def bookcase():
    """Birch bookcase on the left wall, front facing the room, shelves with a curved front lip."""
    g = group("Bookcase", (-W / 2 + 0.17, 0.85, 0), 90)
    w, d, h, t = 0.62, 0.32, 1.95, 0.022
    for s in (-1, 1):
        bx("birch", f"Bookcase_side{s}", (t, d, h), (s * (w / 2 - t / 2), 0, h / 2), g, bevel=0.003)
    bx("birch", "Bookcase_top", (w, d, t), (0, 0, h - t / 2), g, bevel=0.003)
    bx("birch", "Bookcase_back", (w - 2 * t, 0.006, h), (0, d / 2 - 0.003, h / 2), g, bevel=0)
    bx("birch", "Bookcase_kick", (w - 2 * t, 0.02, 0.05), (0, -d / 2 + 0.02, 0.025), g, bevel=0.002)
    iw = w - 2 * t
    front = [(iw / 2 - k * iw / 16, -d / 2 + 0.01 - 0.035 * (1 - ((iw / 2 - k * iw / 16) / (iw / 2)) ** 2)) for k in range(17)]
    outline = [(-iw / 2, d / 2 - 0.006), (iw / 2, d / 2 - 0.006)] + front
    for i, z in enumerate([0.05, 0.36, 0.66, 0.96, 1.26, 1.56]):
        sl("birch", f"Bookcase_shelf{i}", outline[::-1], t, g, loc=(0, 0, z), bevel=0.003)
    return g


def side_cabinet():
    g = group("SideCabinet", (-0.5, BACK_Y - 0.23, 0))
    w, d, h = 0.4, 0.42, 1.02
    bx("sky_blue", "SideCabinet_body", (w, d, h), (0, 0, h / 2), g, bevel=0.008)
    bx("sky_blue", "SideCabinet_door", (w - 0.04, 0.015, h - 0.07), (0, -d / 2 - 0.008, h / 2 + 0.01), g, bevel=0.004)
    bx("sky_blue", "SideCabinet_top", (w + 0.02, d + 0.02, 0.02), (0, 0, h + 0.01), g, bevel=0.004)
    return g


def desk():
    g = group("Desk", (0.35, BACK_Y - 0.33, 0))
    w, d, h = 1.25, 0.62, 0.75
    bx("birch", "Desk_top", (w, d, 0.03), (0, 0, h - 0.015), g, bevel=0.006)
    bx("navy", "Desk_leg", (0.04, d - 0.04, h - 0.03), (-(w / 2 - 0.02), 0, (h - 0.03) / 2), g, bevel=0.006)
    bx("birch", "Desk_modesty", (w - 0.1, 0.015, 0.3), (0, d / 2 - 0.02, h - 0.18), g, bevel=0.003)
    pw = 0.42
    px = w / 2 - pw / 2
    for s in (-1, 1):
        bx("birch", f"Desk_pedside{s}", (0.02, d - 0.04, h - 0.03), (px + s * (pw / 2 - 0.01), 0, (h - 0.03) / 2), g, bevel=0.003)
    bx("birch", "Desk_pedback", (pw, 0.015, h - 0.03), (px, d / 2 - 0.03, (h - 0.03) / 2), g, bevel=0.003)
    bx("birch", "Desk_pedbase", (pw, d - 0.04, 0.02), (px, 0, 0.03), g, bevel=0.003)
    bx("birch", "Desk_drawer", (pw - 0.04, 0.02, 0.13), (px, -d / 2 - 0.005, 0.62), g, bevel=0.004)
    sl("sky_blue", "Desk_drawerpull", [(-0.04, 0), (0.04, 0), (0.03, 0.02), (-0.03, 0.02)], 0.012, g,
       loc=(px, -d / 2 - 0.02, 0.6), rot=(PI / 2, 0, 0), bevel=0.002)
    bx("birch", "Desk_shelf", (pw - 0.04, d - 0.1, 0.015), (px, 0.02, 0.36), g, bevel=0.002)
    # two monitors, slightly angled towards the chair
    for i, (x, yaw) in enumerate([(-0.3, -6), (0.27, 6)]):
        mg = group(f"Desk_monitor{i}", (x, 0.12, h), yaw)
        mg.parent = g
        bx("black", f"Desk_monitor{i}_panel", (0.6, 0.03, 0.36), (0, 0.004, 0.3), mg, bevel=0.006)
        bx("black", f"Desk_monitor{i}_back", (0.36, 0.05, 0.22), (0, 0.035, 0.29), mg, bevel=0.02, seg=2)
        reg("screen_l" if i == 0 else "screen_r",
            D.plane_uv(f"Desk_monitor{i}_screen", 0.58, 0.335, (0, -0.0115, 0.305), CLAY, mg))
        bx("black", f"Desk_monitor{i}_neck", (0.04, 0.025, 0.16), (0, 0.05, 0.08), mg, bevel=0.006)
        for s in (-1, 1):
            bx("black", f"Desk_monitor{i}_foot{s}", (0.03, 0.2, 0.012), (s * 0.08, 0.0, 0.006), mg,
               rot=(0, 0, s * 0.5), bevel=0.004)
    return g


def computer():
    g = group("Computer", (1.3, BACK_Y - 0.3, 0))
    # small walnut side table with turned legs
    bx("dark_wood", "Computer_tabletop", (0.5, 0.5, 0.03), (0, 0, 0.56), g, bevel=0.008)
    bx("dark_wood", "Computer_apron", (0.44, 0.44, 0.06), (0, 0, 0.515), g, bevel=0.004)
    for i, (sx, sy) in enumerate([(-1, -1), (1, -1), (-1, 1), (1, 1)]):
        for k, (r, hh, z) in enumerate([(0.02, 0.18, 0.4), (0.027, 0.04, 0.29), (0.016, 0.27, 0.135)]):
            cy("dark_wood", f"Computer_tleg{i}_{k}", r, hh, (sx * 0.2, sy * 0.2, z), g, r2=r * 0.85, seg=14, bevel=0.003)
    # tower case with glass side and a mesh front
    tw, td, th, z0 = 0.22, 0.44, 0.48, 0.575
    bx("black", "Computer_case", (tw, td, th), (0, 0, z0 + th / 2), g, bevel=0.012)
    bx("screen", "Computer_glass", (0.004, td - 0.04, th - 0.06), (-tw / 2 - 0.003, 0, z0 + th / 2), g, bevel=0)
    bx("chair_mesh", "Computer_front", (tw - 0.02, 0.006, th - 0.03), (0, -td / 2 - 0.003, z0 + th / 2), g, bevel=0)
    for k in range(2):
        cy("black", f"Computer_foot{k}", 0.012, 0.012, (0, (k - 0.5) * 0.3, z0 - 0.003), g, seg=10)
    return g


def office_chair():
    g = group("OfficeChair", (0.35, 1.08, 0), 180)
    for i in range(5):
        a = i * 2 * PI / 5 + 0.3
        bx("black", f"OfficeChair_star{i}", (0.3, 0.045, 0.035), (0.15 * math.cos(a), 0.15 * math.sin(a), 0.075), g,
           rot=(0, 0, a), bevel=0.01)
        cy("black", f"OfficeChair_caster{i}", 0.027, 0.03, (0.29 * math.cos(a), 0.29 * math.sin(a), 0.03), g, seg=14,
           rot=(PI / 2, 0, a + PI / 2))
    cy("chrome", "OfficeChair_gas", 0.025, 0.28, (0, 0, 0.23), g, seg=16)
    cy("black", "OfficeChair_gascover", 0.035, 0.12, (0, 0, 0.16), g, seg=16)
    bx("black", "OfficeChair_mech", (0.22, 0.2, 0.05), (0, 0, 0.39), g, bevel=0.01)
    bx("chair_mesh", "OfficeChair_seat", (0.5, 0.48, 0.08), (0, 0, 0.45), g, bevel=0.03, seg=2, soft=1)
    bg_ = group("OfficeChair_back", (0, 0.24, 0.8))
    bg_.parent = g
    bg_.rotation_euler = (-0.1, 0, 0)
    for k, (s, l) in enumerate([((0.46, 0.035, 0.035), (0, 0, 0.29)), ((0.46, 0.035, 0.035), (0, 0, -0.29)),
                                ((0.035, 0.035, 0.6), (0.23, 0, 0)), ((0.035, 0.035, 0.6), (-0.23, 0, 0))]):
        bx("black", f"OfficeChair_backframe{k}", s, l, bg_, bevel=0.012)
    bx("chair_mesh", "OfficeChair_backmesh", (0.44, 0.01, 0.57), (0, 0, 0), bg_, bevel=0)
    bx("black", "OfficeChair_spine", (0.05, 0.04, 0.35), (0, 0.04, -0.4), bg_, bevel=0.01)
    for s in (-1, 1):
        bx("black", f"OfficeChair_arm{s}", (0.05, 0.28, 0.03), (s * 0.27, 0.02, 0.66), g, bevel=0.01)
        bx("black", f"OfficeChair_armpost{s}", (0.03, 0.04, 0.2), (s * 0.27, 0.05, 0.55), g, bevel=0.006)
    jacket(g)
    return g


def jacket(g):
    """Green puffer jacket draped over the backrest, sleeves hanging down."""
    path = [(0.14, 0.42), (0.16, 0.72), (0.17, 1.02), (0.2, 1.1), (0.26, 1.13), (0.32, 1.1), (0.37, 1.0), (0.4, 0.78), (0.43, 0.5)]
    pts = [np.array(p) for p in path]
    seglen = [np.linalg.norm(pts[i + 1] - pts[i]) for i in range(len(pts) - 1)]
    total = sum(seglen)
    nv, nu = 34, 16
    grid = []
    for j in range(nv + 1):
        s = total * j / nv
        k = 0
        while k < len(seglen) - 1 and s > seglen[k]:
            s -= seglen[k]
            k += 1
        p = pts[k] + (pts[k + 1] - pts[k]) * (s / seglen[k])
        tv = (pts[k + 1] - pts[k]) / seglen[k]
        nvec = np.array([-tv[1], tv[0]])
        hang = 1.0 - min(p[1], 1.1) / 1.1
        row = []
        for i in range(nu + 1):
            u = i / nu - 0.5
            width = 0.58 + 0.22 * hang
            puff = 0.01 * math.sin(j * 1.3) * (1 - abs(u) * 1.2) + 0.006 * math.sin(u * 19 + j * 0.7) + rnd.normal(0, 0.003)
            yy, zz = p + nvec * puff
            row.append((u * width, yy, zz))
        grid.append(row)
    reg("jacket", D.sheet("OfficeChair_jacket", grid, CLAY, g, thickness=0.035, soft=1))
    bx("jacket", "OfficeChair_collar", (0.32, 0.13, 0.07), (0, 0.26, 1.15), g, bevel=0.03, seg=2, soft=1)
    for s in (-1, 1):
        tb("jacket", f"OfficeChair_sleeve{s}", [(s * 0.3, 0.22, 1.0), (s * 0.37, 0.14, 0.82), (s * 0.36, 0.12, 0.6),
                                                (s * 0.33, 0.16, 0.42)], 0.07, g, seg=12)


def guitar_corner():
    g = group("GuitarCorner", (-1.2, BACK_Y - 0.22, 0))
    for i, a in enumerate((-1, 1)):
        tb("metal_black", f"GuitarCorner_standleg{i}", [(a * 0.2, -0.12, 0.0), (0.0, 0.05, 0.35)], 0.008, g)
    tb("metal_black", "GuitarCorner_standpost", [(0.0, 0.05, 0.3), (0.0, 0.1, 0.95)], 0.009, g)
    tb("metal_black", "GuitarCorner_standback", [(0.0, 0.05, 0.3), (0.0, 0.3, 0.0)], 0.008, g)
    tb("metal_black", "GuitarCorner_yoke", [(-0.04, 0.08, 0.98), (-0.03, 0.1, 0.95), (0.03, 0.1, 0.95), (0.04, 0.08, 0.98)], 0.006, g, seg=6)
    gg = group("Guitar", (0, -0.02, 0.0))
    gg.parent = g
    gg.rotation_euler = (-0.2, 0, 0)
    body = D.smooth_closed([(0.0, 0.0), (0.12, 0.01), (0.165, 0.08), (0.15, 0.18), (0.12, 0.25), (0.15, 0.33), (0.15, 0.42),
                            (0.11, 0.44), (0.06, 0.37), (0.03, 0.33), (-0.03, 0.33), (-0.07, 0.41), (-0.12, 0.43),
                            (-0.135, 0.35), (-0.12, 0.26), (-0.155, 0.17), (-0.16, 0.07), (-0.11, 0.01)], 5)
    sl("gloss", "Guitar_body", body, 0.045, gg, loc=(0, 0, 0.12), rot=(PI / 2, 0, 0), bevel=0.012, seg=3)
    reg("maple", box("Guitar_neck", (0.048, 0.022, 0.62), (0, 0.0, 0.78), CLAY, gg, bevel=0.006))
    head = D.smooth_closed([(-0.025, 0.0), (0.03, 0.0), (0.045, 0.06), (0.03, 0.16), (0.0, 0.19), (-0.02, 0.15), (-0.03, 0.05)], 4)
    sl("maple", "Guitar_head", head, 0.015, gg, loc=(0.005, 0.0, 1.08), rot=(PI / 2, 0, 0), bevel=0.003)
    # amp cabinet
    ag = group("Amp", (0.33, -0.04, 0))
    ag.parent = g
    bx("black", "Amp_cab", (0.36, 0.24, 0.42), (0, 0, 0.21), ag, bevel=0.018, seg=2)
    bx("chair_mesh", "Amp_grill", (0.3, 0.01, 0.28), (0, -0.121, 0.18), ag, bevel=0.004)
    bx("chrome", "Amp_panel", (0.32, 0.01, 0.06), (0, -0.121, 0.375), ag, bevel=0.003)
    bx("black", "Amp_handle", (0.12, 0.03, 0.015), (0, 0, 0.43), ag, bevel=0.007)
    return g


def backpack():
    g = group("Backpack", (1.38, -0.95, 0), 200)
    bx("black", "Backpack_body", (0.32, 0.18, 0.46), (0, 0, 0.23), g, rot=(0.15, 0, 0), bevel=0.06, seg=2, soft=1)
    bx("chair_mesh", "Backpack_pocket", (0.24, 0.06, 0.2), (0, -0.11, 0.17), g, rot=(0.15, 0, 0), bevel=0.03, seg=2, soft=1)
    for s in (-1, 1):
        tb("black", f"Backpack_strap{s}", [(s * 0.09, 0.1, 0.45), (s * 0.12, 0.16, 0.3), (s * 0.1, 0.12, 0.05)], 0.018, g, seg=6)
    return g


def form():
    shell()
    window()
    blind()
    radiator()
    rg = group("Rug", (0.5, -0.35, 0))
    bx("rug", "Rug_body", (1.75, 2.6, 0.012), (0, 0, 0.006), rg, bevel=0.005)
    bed()
    cabinet()
    bookcase()
    side_cabinet()
    desk()
    computer()
    office_chair()
    guitar_corner()
    backpack()


# ================================================================ 2 COLOUR
FLAT = {
    "floor": ((0.80, 0.65, 0.47), 0.4), "wall": ((0.82, 0.82, 0.80), 0.9), "ceiling": ((0.93, 0.93, 0.92), 0.9),
    "trim": ((0.95, 0.94, 0.92), 0.4), "door": ((0.93, 0.92, 0.89), 0.4), "birch": ((0.88, 0.84, 0.74), 0.5),
    "sky_blue": ((0.68, 0.76, 0.82), 0.6), "navy": ((0.14, 0.19, 0.31), 0.45), "turquoise": ((0.0, 0.62, 0.74), 0.9),
    "white_fabric": ((0.92, 0.92, 0.90), 0.9), "rug": ((0.62, 0.63, 0.62), 0.95), "jacket": ((0.05, 0.30, 0.25), 0.8),
    "chair_mesh": ((0.09, 0.09, 0.10), 0.9), "black": ((0.05, 0.05, 0.055), 0.45), "metal_black": ((0.06, 0.06, 0.07), 0.4),
    "gloss": ((0.07, 0.07, 0.07), 0.15), "maple": ((0.86, 0.66, 0.36), 0.4), "chrome": ((0.82, 0.82, 0.84), 0.2),
    "radiator": ((0.94, 0.94, 0.92), 0.35), "blind": ((0.91, 0.90, 0.86), 0.9), "dark_wood": ((0.36, 0.22, 0.14), 0.5),
    "plastic_white": ((0.93, 0.93, 0.93), 0.35), "diffuser": ((0.96, 0.96, 0.96), 0.6), "screen": ((0.03, 0.035, 0.04), 0.1),
    "screen_l": ((0.10, 0.06, 0.05), 0.2), "screen_r": ((0.03, 0.03, 0.04), 0.2), "led": ((0.95, 0.95, 0.95), 0.4),
}


def colour():
    for role, objs in ROLES.items():
        c, r = FLAT.get(role, ((0.7, 0.7, 0.7), 0.6))
        mat = K.plain(f"Flat_{role}", srgb(*c), r)
        for ob in objs:
            paint(ob, mat)


# ================================================================ 3 MATERIAL
def planks(name):
    """Light natural oak laminate, 1.2 m x 0.19 m planks running into the room."""
    m = K.plain(name, srgb(0.80, 0.66, 0.48), rough=0.38)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    vec.node.inputs["Rotation"].default_value = (0, 0, PI / 2)
    br = nt.nodes.new("ShaderNodeTexBrick")
    br.offset, br.offset_frequency = 0.37, 1
    br.inputs["Color1"].default_value = srgb(0.83, 0.68, 0.49)
    br.inputs["Color2"].default_value = srgb(0.74, 0.59, 0.41)
    br.inputs["Mortar"].default_value = srgb(0.52, 0.40, 0.27)
    br.inputs["Mortar Size"].default_value = 0.0015
    br.inputs["Brick Width"].default_value = 1.2
    br.inputs["Row Height"].default_value = 0.19
    nt.links.new(vec, br.inputs["Vector"])
    gv = K._coords(nt, 1.0)
    gv.node.inputs["Scale"].default_value = (22.0, 1.2, 1.0)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = 1.0
    wv.inputs["Distortion"].default_value = 4.0
    wv.inputs["Detail"].default_value = 5.0
    wv.bands_direction = "X"
    nt.links.new(gv, wv.inputs["Vector"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.22
    nt.links.new(br.outputs["Color"], mix.inputs["A"])
    nt.links.new(wv.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    K._bump(nt, b, br.outputs["Fac"], 0.2)
    return m


def abstract_rug(name):
    """Grey rug with blurred yellow / teal / blue brush areas and pale blocks."""
    m = K.fabric(name, srgb(0.62, 0.64, 0.64), scale=380, strength=0.6)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    vec.node.inputs["Scale"].default_value = (0.9, 2.2, 1.0)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 1.6
    nz.inputs["Detail"].default_value = 3.0
    nz.inputs["Distortion"].default_value = 1.5
    nt.links.new(vec, nz.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position, els[0].color = 0.2, srgb(0.44, 0.46, 0.47)
    els[1].position, els[1].color = 0.8, srgb(0.58, 0.59, 0.58)
    for pos, c in [(0.36, (0.60, 0.61, 0.61)), (0.44, (0.68, 0.64, 0.46)), (0.49, (0.62, 0.62, 0.60)),
                   (0.56, (0.47, 0.54, 0.58)), (0.63, (0.74, 0.74, 0.72))]:
        e = els.new(pos)
        e.color = srgb(*c)
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    # pale rectangular brush blocks over the cloud pattern
    br = nt.nodes.new("ShaderNodeTexBrick")
    br.inputs["Scale"].default_value = 1.0
    br.inputs["Brick Width"].default_value = 0.7
    br.inputs["Row Height"].default_value = 0.45
    br.inputs["Mortar Size"].default_value = 0.0
    br.inputs["Color1"].default_value = (0, 0, 0, 1)
    br.inputs["Color2"].default_value = (0.3, 0.3, 0.3, 1)
    br.inputs["Mortar"].default_value = (0, 0, 0, 1)
    nt.links.new(K._coords(nt, 1.0), br.inputs["Vector"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "SCREEN"
    nt.links.new(br.outputs["Color"], mix.inputs["Factor"])
    nt.links.new(ramp.outputs["Color"], mix.inputs["A"])
    mix.inputs["B"].default_value = srgb(0.80, 0.80, 0.78)
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    return m


def material():
    MAT.update({
        "floor": planks("OakPlanks"),
        "wall": K.fabric("WallGrey", srgb(0.82, 0.82, 0.80), scale=40, strength=0.05),
        "ceiling": K.plain("CeilingWhite", srgb(0.93, 0.93, 0.92), 0.9),
        "trim": K.plain("TrimWhite", srgb(0.95, 0.94, 0.92), 0.4),
        "door": K.wood("DoorLacquer", srgb(0.93, 0.92, 0.89), srgb(0.89, 0.88, 0.85), scale=6, rough=0.35),
        "birch": K.wood("Birch", srgb(0.88, 0.84, 0.74), srgb(0.79, 0.74, 0.63), scale=12),
        "sky_blue": K.wood("WeatheredBlue", srgb(0.70, 0.77, 0.82), srgb(0.56, 0.64, 0.71), scale=9, rough=0.65),
        "navy": K.plain("NavyLacquer", srgb(0.14, 0.19, 0.31), 0.4),
        "turquoise": K.fabric("TurquoiseSheet", srgb(0.0, 0.50, 0.64), scale=180, strength=0.25),
        "white_fabric": K.fabric("WhiteFabric", srgb(0.92, 0.92, 0.90), scale=180),
        "rug": abstract_rug("AbstractRug"),
        "jacket": K.fabric("GreenJacket", srgb(0.04, 0.30, 0.25), scale=160, strength=0.35),
        "chair_mesh": K.fabric("ChairMesh", srgb(0.09, 0.09, 0.10), scale=420, strength=0.5),
        "black": K.plain("BlackPlastic", srgb(0.05, 0.05, 0.055), 0.4),
        "metal_black": K.plain("BlackMetal", srgb(0.06, 0.06, 0.07), 0.35, 0.6),
        "gloss": K.plain("GuitarGloss", srgb(0.07, 0.07, 0.07), 0.12, metal=0.1),
        "maple": K.wood("MapleNeck", srgb(0.86, 0.66, 0.36), srgb(0.76, 0.55, 0.28), scale=20),
        "chrome": K.plain("Chrome", srgb(0.82, 0.82, 0.84), 0.15, metal=1.0),
        "radiator": K.plain("RadiatorWhite", srgb(0.94, 0.94, 0.92), 0.3),
        "blind": K.fabric("RomanBlind", srgb(0.91, 0.90, 0.86), scale=150, strength=0.15),
        "dark_wood": K.wood("WalnutTable", srgb(0.36, 0.22, 0.14), srgb(0.24, 0.14, 0.08), scale=14),
        "plastic_white": K.plain("WhitePlastic", srgb(0.93, 0.93, 0.93), 0.35),
        "diffuser": K.plain("Diffuser", srgb(0.96, 0.96, 0.96), 0.6),
        "screen": K.plain("DarkGlass", srgb(0.03, 0.035, 0.04), 0.08),
        # props used by the detail layer
        "paper": K.plain("Paper", srgb(0.95, 0.94, 0.90), 0.8),
        "red": K.patterned("RedLattice", srgb(0.75, 0.13, 0.13), srgb(0.45, 0.06, 0.06), scale=40),
        "red_plain": K.plain("RedPlastic", srgb(0.72, 0.10, 0.10), 0.4),
        "leather": K.plain("BrownLeather", srgb(0.42, 0.22, 0.12), 0.55),
        "purple": K.plain("SnackBag", srgb(0.42, 0.18, 0.62), 0.3, metal=0.3),
        "green_bag": K.fabric("GreenBag", srgb(0.18, 0.45, 0.22)),
        "slipper": K.plain("NavySlipper", srgb(0.10, 0.18, 0.40), 0.5),
        "bag_plastic": K.plain("PlasticBag", srgb(0.92, 0.90, 0.86), 0.35),
        "gray_bin": K.plain("GreyBin", srgb(0.55, 0.60, 0.65), 0.4),
        "glass": K.plain("BottleGlass", srgb(0.85, 0.92, 0.95), 0.05),
        "amber": K.plain("AmberBottle", srgb(0.85, 0.55, 0.15), 0.3),
        "yellow": K.plain("YellowLabel", srgb(0.95, 0.75, 0.1), 0.5),
        "rosewood": K.plain("Fretboard", srgb(0.22, 0.13, 0.08), 0.5),
    })
    for role, objs in ROLES.items():
        if role in MAT:
            for ob in objs:
                paint(ob, MAT[role])
    # emissive surfaces stay dark until the atmosphere layer switches them on


# ================================================================ 4 LIGHT
def light():
    sc = bpy.context.scene
    world = bpy.data.worlds.new("World")
    sc.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.30, 0.33, 0.40)
    bg.inputs["Strength"].default_value = 0.15
    # the cool-white LED ceiling disc is the main light of the night photo (~6000 K)
    a = bpy.data.lights.new("CeilingDisc", "AREA")
    a.shape, a.size, a.energy, a.color = "DISK", 0.55, 260, (0.93, 0.96, 1.0)
    K.link(bpy.data.objects.new("CeilingDisc", a)).location = (0.1, 0.25, CEIL - 0.07)
    # the LED also washes the ceiling around itself
    u = bpy.data.lights.new("CeilingWash", "AREA")
    u.shape, u.size, u.energy, u.color = "DISK", 1.2, 45, (0.93, 0.96, 1.0)
    uo = K.link(bpy.data.objects.new("CeilingWash", u))
    uo.location, uo.rotation_euler = (0.1, 0.25, CEIL - 0.5), (PI, 0, 0)
    # soft bounce from the bright ceiling and walls
    for name, loc, size, power in [("BounceNear", (-0.2, -1.2, CEIL - 0.03), (2.6, 1.6), 18),
                                   ("BounceFar", (0.1, 1.4, CEIL - 0.03), (2.6, 1.2), 25)]:
        f = bpy.data.lights.new(name, "AREA")
        f.shape, f.size, f.size_y, f.energy, f.color = "RECTANGLE", size[0], size[1], power, (0.95, 0.97, 1.0)
        K.link(bpy.data.objects.new(name, f)).location = loc
    # warm-orange glow of the photo monitor and cool spill of the code monitor
    for name, loc, col, power in [("ScreenGlowL", (0.05, 1.55, 1.05), (1.0, 0.55, 0.3), 6),
                                  ("ScreenGlowR", (0.62, 1.55, 1.05), (0.6, 0.75, 1.0), 4),
                                  ("PCGlow", (1.12, 1.9, 0.85), (0.3, 1.0, 0.7), 3)]:
        p = bpy.data.lights.new(name, "POINT")
        p.energy, p.color, p.shadow_soft_size = power, col, 0.15
        K.link(bpy.data.objects.new(name, p)).location = loc


# ================================================================ 5 DETAIL
def detail():
    m = MAT
    # sockets and light switch
    fx = group("Electrical")
    for i, (x, z) in enumerate([(-0.85, 0.3), (0.05, 0.3), (1.05, 0.3)]):
        bx("plastic_white", f"Socket{i}", (0.16, 0.02, 0.085), (x, BACK_Y - 0.01, z), fx, bevel=0.006)
        for s in (-1, 1):
            cy("black", f"Socket{i}_hole{s}", 0.022, 0.006, (x + s * 0.04, BACK_Y - 0.021, z), fx, seg=16,
               rot=(PI / 2, 0, 0), bevel=0)
    bx("plastic_white", "Switch", (0.085, 0.02, 0.085), (0.3, FRONT_Y + 0.01, 1.1), fx, bevel=0.006)
    # window hardware, radiator valve and pipes
    wg = bpy.data.objects["Window"]
    split = WIN[0] + (WIN[1] - WIN[0]) * 0.45
    zc = (WIN[2] + WIN[3]) / 2
    bx("plastic_white", "Window_handlebase", (0.02, 0.03, 0.07), (W / 2 + 0.115, split + 0.07, zc), wg, bevel=0.006)
    bx("plastic_white", "Window_handle", (0.06, 0.02, 0.02), (W / 2 + 0.085, split + 0.07, zc - 0.03), wg, bevel=0.006)
    rg = bpy.data.objects["Radiator"]
    for s in (-1, 1):
        cy("chrome", f"Radiator_pipe{s}", 0.011, 0.16, (0.0, s * 0.68, 0.08), rg, seg=12)
    cy("radiator", "Radiator_valve", 0.025, 0.07, (-0.02, 0.68, 0.2), rg, seg=20, bevel=0.006)
    cy("plastic_white", "Radiator_valvecap", 0.03, 0.03, (-0.02, 0.68, 0.25), rg, seg=24, bevel=0.006)
    # cabinet: leather strap, papers, red file holder
    g = bpy.data.objects["Cabinet"]
    w, d, h = 0.55, 0.46, 1.55
    tb("leather", "Cabinet_strap", [(w / 2 - 0.08, -d / 2 - 0.03, h * 0.72), (w / 2 - 0.07, -d / 2 - 0.035, h * 0.55),
                                    (w / 2 - 0.075, -d / 2 - 0.03, h * 0.38)], 0.014, g, seg=6)
    bx("chrome", "Cabinet_buckle", (0.035, 0.012, 0.045), (w / 2 - 0.075, -d / 2 - 0.045, h * 0.44), g, bevel=0.003)
    merged("paper", "Cabinet_papers", [((0.32, 0.24, 0.006), (rnd.uniform(-0.02, 0.02), -0.06, h + 0.003 + i * 0.007),
                                        (0, 0, rnd.uniform(-0.08, 0.08))) for i in range(6)], g, bevel=0.001)
    bx("plastic_white", "Cabinet_notebook", (0.3, 0.22, 0.02), (0.0, -0.06, h + 0.055), g, rot=(0, 0, 0.05), bevel=0.003)
    fh = group("Cabinet_fileholder", (0.0, 0.1, h))
    fh.parent = g
    for s in (-1, 1):
        sl("red", f"Cabinet_fileholder_side{s}", [(0, 0), (0.24, 0), (0.24, 0.3), (0.12, 0.3), (0.0, 0.12)], 0.006, fh,
           loc=(s * 0.075, -0.12, 0.0), rot=(PI / 2, 0, PI / 2), bevel=0.002)
    bx("red", "Cabinet_fileholder_back", (0.15, 0.006, 0.3), (0, 0.12, 0.15), fh, bevel=0.002)
    bx("red", "Cabinet_fileholder_base", (0.15, 0.24, 0.006), (0, 0, 0.003), fh, bevel=0.002)
    bx("plastic_white", "Cabinet_label", (0.05, 0.004, 0.035), (0.0, -0.123, 0.03), fh, bevel=0)
    # bookcase contents
    g = bpy.data.objects["Bookcase"]
    w, d, h, t = 0.62, 0.32, 1.95, 0.022
    levels = [0.05, 0.36, 0.66, 0.96, 1.26, 1.56]
    zt = lambda i: levels[i] + t / 2  # noqa: E731
    bx("black", "Bookcase_keyboard", (0.45, 0.14, 0.025), (0, -0.02, h + 0.013), g, rot=(0, 0, 0.05), bevel=0.005)
    cy("amber", "Bookcase_bottle", 0.03, 0.15, (0.12, 0.0, zt(5) + 0.075), g, seg=16)
    bx("yellow", "Bookcase_label", (0.045, 0.004, 0.05), (0.12, -0.031, zt(5) + 0.07), g, bevel=0)
    merged("black", "Bookcase_coil", [((0.16 - k * 0.008, 0.16 - k * 0.008, 0.012), (-0.08, 0.0, zt(4) + 0.006 + k * 0.012), (0, 0, k * 0.3))
                                      for k in range(4)], g, bevel=0.004)
    cy("black", "Bookcase_router", 0.09, 0.03, (-0.08, 0.0, zt(4) + 0.065), g, seg=24, bevel=0.006)
    cy("dark_wood", "Bookcase_cone", 0.04, 0.17, (-0.05, 0.0, zt(3) + 0.085), g, r2=0.004, seg=24)
    bx("plastic_white", "Bookcase_tin", (0.09, 0.09, 0.07), (0.12, 0.0, zt(3) + 0.035), g, bevel=0.008)
    for k in range(3):
        bx("purple", f"Bookcase_snack{k}", (0.2, 0.06, 0.26), (-0.12 + k * 0.1, -0.02 + k * 0.01, zt(1) + 0.12), g,
           rot=(0.15 * (k - 1), -0.25 + k * 0.2, 0), bevel=0.03, seg=2, soft=1)
        bx("yellow", f"Bookcase_snacklogo{k}", (0.08, 0.004, 0.05), (-0.12 + k * 0.1, -0.052 + k * 0.01, zt(1) + 0.14), g,
           rot=(0.15 * (k - 1), -0.25 + k * 0.2, 0), bevel=0)
    for row, (z, x1, depth) in enumerate([(zt(2), w / 2 - t - 0.2, 0.22), (zt(0), w / 2 - t - 0.01, 0.24)]):
        K.books_row(f"Bookcase_books{row}", g, -w / 2 + t + 0.01, x1, d / 2 - 0.12, z, 0.25, depth=depth)
    # side cabinet: power strip, chargers, speaker, box, cable
    g = bpy.data.objects["SideCabinet"]
    h = 1.02
    bx("plastic_white", "SideCabinet_strip", (0.32, 0.07, 0.04), (-0.02, -0.05, h + 0.04), g, bevel=0.012)
    merged("plastic_white", "SideCabinet_chargers", [((0.05, 0.05, 0.06), (-0.12 + k * 0.08, -0.05, h + 0.09), (0, 0, 0))
                                                     for k in range(3)], g, bevel=0.01)
    cy("plastic_white", "SideCabinet_speaker", 0.035, 0.22, (0.12, 0.08, h + 0.13), g, seg=24, bevel=0.008)
    bx("red_plain", "SideCabinet_box", (0.12, 0.08, 0.05), (-0.1, 0.1, h + 0.045), g, bevel=0.006)
    tb("black", "SideCabinet_cable", [(0.1, -0.08, h + 0.03), (0.22, -0.12, h - 0.1), (0.24, -0.1, 0.5), (0.22, 0.0, 0.01),
                                      (0.4, 0.15, 0.005)], 0.004, g, seg=6)
    knob = bx("chrome", "SideCabinet_knob", (0.015, 0.02, 0.05), (0.15, -0.23, 0.62), g, bevel=0.004)
    # desk: keyboard, mouse, pad, phone, bottles, clutter bin under the drawer
    g = bpy.data.objects["Desk"]
    h, px = 0.75, 1.25 / 2 - 0.21
    bx("black", "Desk_mousepad", (0.82, 0.32, 0.004), (0.0, -0.13, h + 0.002), g, bevel=0)
    kb = group("Desk_keyboard", (-0.1, -0.15, h + 0.004))
    kb.parent = g
    bx("black", "Desk_keyboard_body", (0.44, 0.14, 0.022), (0, 0, 0.011), kb, bevel=0.005)
    merged("gloss", "Desk_keyboard_keys", [((0.021, 0.02, 0.01), (-0.2 + c * 0.026, -0.05 + r * 0.025, 0.026), (0, 0, 0))
                                          for r in range(5) for c in range(16)], kb, bevel=0.002)
    bx("rgb_b", "Desk_keyboard_glow", (0.43, 0.13, 0.002), (0, 0, 0.022), kb, bevel=0)
    bx("black", "Desk_mouse", (0.065, 0.115, 0.035), (0.27, -0.14, h + 0.02), g, bevel=0.018, seg=3)
    bx("black", "Desk_phone", (0.075, 0.155, 0.008), (0.45, -0.2, h + 0.008), g, rot=(0, 0, 0.3), bevel=0.004)
    cy("glass", "Desk_bottle", 0.035, 0.24, (0.55, 0.06, h + 0.12), g, seg=24)
    cy("rgb_b", "Desk_bottlecap", 0.022, 0.03, (0.55, 0.06, h + 0.255), g, seg=16)
    cy("chair_mesh", "Desk_thermos", 0.038, 0.22, (0.46, 0.14, h + 0.11), g, seg=24, bevel=0.008)
    cy("plastic_white", "Desk_sanitizer", 0.025, 0.16, (0.6, 0.2, h + 0.08), g, seg=16)
    cy("black", "Desk_webcamstand", 0.01, 0.12, (-0.62, 0.1, h + 0.06), g, seg=10)
    bx("black", "Desk_webcam", (0.08, 0.03, 0.03), (-0.62, 0.1, h + 0.13), g, bevel=0.01)
    tb("black", "Desk_cables", [(-0.3, 0.2, h), (-0.4, 0.3, h - 0.05), (-0.45, 0.3, 0.4), (-0.5, 0.25, 0.005), (-0.9, 0.2, 0.005)],
       0.005, g, seg=6)
    bx("gray_bin", "Desk_bin", (0.34, 0.3, 0.2), (px, -0.1, 0.13), g, bevel=0.012)
    for k in range(6):
        bx(["red_plain", "paper", "plastic_white"][k % 3], f"Desk_junk{k}", tuple(rnd.uniform(0.03, 0.09, 3)),
           (px + rnd.uniform(-0.12, 0.12), -0.1 + rnd.uniform(-0.1, 0.1), 0.24), g, rot=tuple(rnd.uniform(-0.6, 0.6, 3)), bevel=0.004)
    # computer: three RGB fans behind the mesh front, GPU strip, vents, cable
    g = bpy.data.objects["Computer"]
    tw, td, th, z0 = 0.22, 0.44, 0.48, 0.575
    bx("rgb_b", "Computer_gpu", (0.004, 0.28, 0.06), (-tw / 2 + 0.03, 0.02, z0 + 0.2), g, bevel=0)
    blades = []
    for i in range(3):
        zf = z0 + 0.09 + i * 0.145
        ring = cy("rgb" if i != 1 else "rgb_b", f"Computer_fanring{i}", 0.058, 0.008, (0, -td / 2 - 0.008, zf), g,
                  seg=40, rot=(PI / 2, 0, 0), bevel=0, caps=False)
        ring.modifiers.new("Thick", "SOLIDIFY").thickness = 0.008
        cy("black", f"Computer_fanhub{i}", 0.018, 0.01, (0, -td / 2 - 0.006, zf), g, seg=20, rot=(PI / 2, 0, 0))
        for b in range(7):
            a = b * 2 * PI / 7
            blades.append(((0.035, 0.002, 0.016), (0.03 * math.cos(a), -td / 2 - 0.006, zf + 0.03 * math.sin(a)), (0.4, -a, 0)))
    merged("black", "Computer_blades", blades, g)
    merged("chair_mesh", "Computer_topvents", [((tw - 0.06, 0.012, 0.004), (0, -0.15 + k * 0.05, z0 + th + 0.001), (0, 0, 0))
                                               for k in range(6)], g)
    cy("chrome", "Computer_power", 0.008, 0.004, (0.06, -td / 2 - 0.007, z0 + th - 0.02), g, seg=12, rot=(PI / 2, 0, 0))
    tb("black", "Computer_cable", [(0.05, td / 2, z0 + 0.1), (0.05, td / 2 + 0.06, z0), (0.05, td / 2 + 0.05, 0.3),
                                   (0.0, td / 2 - 0.05, 0.005), (-0.6, td / 2 - 0.02, 0.005)], 0.005, g, seg=6)
    # guitar: pickguard, pickups, knobs, frets, tuners, strings; amp knobs and cord
    gg = bpy.data.objects["Guitar"]
    guard = D.smooth_closed([(0.02, 0.1), (0.1, 0.12), (0.11, 0.2), (0.08, 0.3), (0.03, 0.32), (-0.04, 0.32), (-0.09, 0.27),
                             (-0.08, 0.16), (-0.03, 0.1)], 4)
    sl("plastic_white", "Guitar_pickguard", guard, 0.003, gg, loc=(0, -0.024, 0.12), rot=(PI / 2, 0, 0), bevel=0.001)
    merged("plastic_white", "Guitar_pickups", [((0.07, 0.006, 0.018), (0.0, -0.028, zz), (0, 0, 0)) for zz in (0.25, 0.32, 0.39)], gg,
           bevel=0.004)
    for k in range(3):
        cy("plastic_white", f"Guitar_knob{k}", 0.012, 0.014, (0.07 + k * 0.012, -0.03, 0.18 + k * 0.035), gg, seg=16,
           rot=(PI / 2, 0, 0), bevel=0.003)
    bx("chrome", "Guitar_bridge", (0.08, 0.01, 0.03), (0.0, -0.027, 0.2), gg, bevel=0.003)
    bx("rosewood", "Guitar_fretboard", (0.046, 0.006, 0.6), (0, -0.013, 0.78), gg, bevel=0.002)
    frets = [((0.046, 0.003, 0.002), (0, -0.017, 0.5 + 0.6 * (1 - 0.5 ** (k / 12)) * 1.6), (0, 0, 0)) for k in range(21)]
    merged("chrome", "Guitar_frets", [f for f in frets if f[1][2] < 1.08], gg)
    merged("chrome", "Guitar_tuners", [((0.02, 0.01, 0.01), (-0.035, 0.01, 1.1 + k * 0.022), (0, 0, 0)) for k in range(6)], gg,
           bevel=0.003)
    for k in range(6):
        tb("chrome", f"Guitar_string{k}", [(-0.012 + k * 0.005, -0.02, 0.2), (-0.012 + k * 0.004, -0.018, 1.09)], 0.0007, gg, seg=4)
    ag = bpy.data.objects["Amp"]
    merged("black", "Amp_knobs", [((0.016, 0.012, 0.016), (-0.12 + k * 0.045, -0.128, 0.375), (0, 0, 0)) for k in range(6)], ag,
           bevel=0.006, seg=2)
    bx("chrome", "Amp_logo", (0.08, 0.004, 0.02), (0.08, -0.127, 0.3), ag, bevel=0)
    g = bpy.data.objects["GuitarCorner"]
    tb("black", "GuitarCorner_cord", [(0.39, -0.16, 0.18), (0.45, -0.24, 0.02), (0.55, -0.55, 0.005), (0.8, -0.62, 0.005),
                                      (0.9, -0.35, 0.005), (0.7, -0.1, 0.01)], 0.004, g, seg=6)
    # motorbike helmet and a green cloth bag
    hg = group("Helmet", (-0.4, 0.0, 0))
    hg.parent = g
    bmh = bmesh.new()
    bmesh.ops.create_uvsphere(bmh, u_segments=32, v_segments=16, radius=0.16)
    bmesh.ops.delete(bmh, geom=[v for v in bmh.verts if v.co.z < -0.06], context="VERTS")
    reg("gloss", K.finish("Helmet_shell", bmh, m["gloss"], hg, loc=(0, 0, 0.16)))
    bx("screen", "Helmet_visor", (0.2, 0.02, 0.08), (0, -0.15, 0.2), hg, rot=(0.25, 0, 0), bevel=0.02, seg=2)
    blob("green_bag", "GreenBag", 0.12, (-0.2, -0.2, 0.0), g, noise=0.008)
    # cabinet-side wear: scuffs on the weathered blue panels are in the wood material; floor clutter here
    lg = group("Laptop", (0.98, -0.15, 0), 22)
    bx("black", "Laptop_base", (0.36, 0.25, 0.022), (0, 0, 0.012), lg, bevel=0.007)
    bx("rgb", "Laptop_logo", (0.045, 0.045, 0.002), (0, 0.03, 0.024), lg, bevel=0)
    bx("black", "Laptop_charger", (0.06, 0.12, 0.03), (0.28, -0.12, 0.015), lg, bevel=0.008)
    tb("black", "Laptop_cord", [(0.28, -0.06, 0.015), (0.3, 0.1, 0.006), (0.45, 0.3, 0.006), (0.4, 0.6, 0.006)], 0.003, lg, seg=5)
    bg_ = group("PlasticBag", (0.85, 0.5, 0))
    blob("bag_plastic", "PlasticBag_body", 0.2, (0, 0, 0), bg_, squash=0.55, noise=0.018)
    bx("red_plain", "PlasticBag_print", (0.12, 0.004, 0.06), (0, -0.18, 0.13), bg_, rot=(0.3, 0, 0), bevel=0)
    bx("red_plain", "RedPouch", (0.14, 0.2, 0.06), (0.72, -0.05, 0.03), None, rot=(0, 0, 0.4), bevel=0.02, seg=2)
    for k, (x, y, r) in enumerate([(-0.05, -0.85, 20), (0.15, -0.95, 35), (0.55, -2.0, -15)]):
        sg = group(f"Slipper{k}", (x, y, 0), r)
        sole = D.smooth_closed([(-0.045, -0.13), (0.045, -0.13), (0.05, 0.0), (0.04, 0.12), (0.0, 0.14), (-0.04, 0.12), (-0.05, 0.0)], 4)
        sl("slipper", f"Slipper{k}_sole", sole, 0.025, sg, loc=(0, 0, 0.0125), bevel=0.006)
        tb("slipper", f"Slipper{k}_strap", [(-0.05, 0.0, 0.02), (-0.04, 0.0, 0.06), (0.0, 0.0, 0.075), (0.04, 0.0, 0.06),
                                            (0.05, 0.0, 0.02)], 0.022, sg, seg=6)
    g = bpy.data.objects["Backpack"]
    tb("chrome", "Backpack_zip", [(-0.14, -0.09, 0.42), (0.0, -0.12, 0.47), (0.14, -0.09, 0.42)], 0.004, g, seg=5)
    bx("chair_mesh", "Backpack_handle", (0.1, 0.03, 0.02), (0, 0.02, 0.48), g, bevel=0.008)
    # under-bed drawer front and pull
    g = bpy.data.objects["Bed"]
    bx("birch", "Bed_drawer", (0.012, 1.4, 0.18), (0.95 / 2 + 0.036, -0.1, 0.17), g, bevel=0.004)
    bx("chrome", "Bed_pull", (0.01, 0.12, 0.015), (0.95 / 2 + 0.046, -0.1, 0.23), g, bevel=0.004)
    # emissive roles not yet lit: dark stand-ins
    dark = K.plain("UnlitDark", srgb(0.05, 0.05, 0.06), 0.3)
    for role in ("rgb", "rgb_b"):
        for ob in ROLES.get(role, []):
            paint(ob, dark)


# ================================================================ 6 ATMOSPHERE
def atmosphere():
    sc = bpy.context.scene
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = srgb(0.10, 0.12, 0.20)
    bg.inputs["Strength"].default_value = 0.2
    emit = {
        "screen_l": D.image_material("EmitScreenPhotos", D.photo_screen(), emit=1.3),
        "screen_r": D.image_material("EmitScreenCode", D.code_screen(), emit=1.4),
        "led": K.plain("EmitCeilingLED", srgb(1.0, 1.0, 0.98), 0.5, emit=8.0),
        "rgb": K.plain("EmitRGBFan", srgb(0.15, 0.95, 0.55), 0.3, emit=5.0),
        "rgb_b": K.plain("EmitRGBBlue", srgb(0.25, 0.45, 1.0), 0.3, emit=5.0),
    }
    for role, mat in emit.items():
        for ob in ROLES.get(role, []):
            paint(ob, mat)
    paint(bpy.data.objects["CeilingLight_diffuser"], K.plain("EmitDiffuser", srgb(0.96, 0.97, 1.0), 0.6, emit=2.5))
    # night city behind the window
    o0, o1, z0, z1 = WIN
    D.plane_uv("Window_city", o1 - o0 + 2.0, z1 - z0 + 1.6, (W / 2 + RT + 1.2, (o0 + o1) / 2, (z0 + z1) / 2),
               D.image_material("EmitNightCity", D.night_city(), emit=1.0), bpy.data.objects["Window"], rot=(0, 0, PI / 2))
    # faint reflections of the screens in the dark glass
    gl = K.plain("WindowGlass", srgb(0.02, 0.025, 0.035), 0.03)
    gl.surface_render_method = "BLENDED"
    nt, b = K._bsdf(gl)
    b.inputs["Alpha"].default_value = 0.25
    bx_glass = box("Window_glass", (0.006, o1 - o0 - 0.1, z1 - z0 - 0.1), (W / 2 + 0.17, (o0 + o1) / 2, (z0 + z1) / 2), gl,
                   bpy.data.objects["Window"], bevel=0)
    sc.view_settings.look = "AgX - Base Contrast" if "AgX - Base Contrast" in [i.identifier for i in
                                                                                type(sc.view_settings).bl_rna.properties["look"].enum_items] else sc.view_settings.look
    sc.view_settings.exposure = 0.15


# ================================================================ 7 CAMERA
def camera():
    cam = bpy.data.cameras.new("Camera")
    cam.lens, cam.sensor_width = 15, 36
    co = K.link(bpy.data.objects.new("Camera", cam))
    co.location = (-0.15, FRONT_Y + 0.2, 1.55)
    look_at(co, (0.05, 1.5, 0.95))
    bpy.context.scene.camera = co


run(form, colour, material, light, detail, atmosphere, camera)
