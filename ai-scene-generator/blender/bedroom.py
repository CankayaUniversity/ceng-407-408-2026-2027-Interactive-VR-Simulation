"""Medium-poly bedroom / study, modelled from a phone photo (Blender 5.2, headless).

blender -b --python bedroom.py -- <out_dir>

Reuses the helpers and materials of living_room.py (imported as a kit, which also resets the scene)
and the detail kit in bedroom_detail.py (shaped outlines, cloth, cables, image screens).
Coordinates: x right, y into the room (back wall with the desk at +y), z up, metres.

Layers: 1 model, 2 colour, 3 materials, 4 light, 5 detail/wear, 6 environment, 7 camera.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import living_room as K  # noqa: E402  (resets the scene and creates the shared materials)
import bedroom_detail as D  # noqa: E402
from living_room import M, box, cyl, group, srgb  # noqa: E402

OUT = K.OUT
W, BACK_Y, FRONT_Y, CEIL = 3.5, 2.2, -2.1, 2.62
K.ROOM_W, K.BACK_Y, K.FRONT_Y, K.CEIL = W, BACK_Y, FRONT_Y, CEIL
rnd = np.random.default_rng(5)


# ---------------------------------------------------------------- layers 2+3: colour and materials
def planks(name):
    """Light natural oak planks, 1.2 m x 0.19 m, per-plank tone + stretched grain."""
    m = K.plain(name, srgb(0.80, 0.66, 0.48), rough=0.38)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    br = nt.nodes.new("ShaderNodeTexBrick")
    br.offset, br.offset_frequency = 0.37, 1
    br.inputs["Color1"].default_value = srgb(0.83, 0.69, 0.50)
    br.inputs["Color2"].default_value = srgb(0.74, 0.60, 0.42)
    br.inputs["Mortar"].default_value = srgb(0.52, 0.40, 0.27)
    br.inputs["Mortar Size"].default_value = 0.0015
    br.inputs["Brick Width"].default_value = 1.2
    br.inputs["Row Height"].default_value = 0.19
    nt.links.new(vec, br.inputs["Vector"])
    grain_vec = K._coords(nt, 1.0)
    grain_vec.node.inputs["Scale"].default_value = (1.2, 22.0, 1.0)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = 1.0
    wv.inputs["Distortion"].default_value = 4.0
    wv.inputs["Detail"].default_value = 5.0
    wv.bands_direction = "Y"
    nt.links.new(grain_vec, wv.inputs["Vector"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.22
    nt.links.new(br.outputs["Color"], mix.inputs["A"])
    nt.links.new(wv.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    K._bump(nt, b, br.outputs["Fac"], 0.2)
    return m


def abstract_rug(name):
    """Grey rug with blurred yellow / teal / blue brush areas, like the photo."""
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
    els[0].position, els[0].color = 0.25, srgb(0.36, 0.40, 0.43)
    els[1].position, els[1].color = 0.75, srgb(0.60, 0.61, 0.60)
    for pos, c in [(0.36, (0.52, 0.55, 0.56)), (0.45, (0.72, 0.62, 0.30)), (0.52, (0.45, 0.55, 0.58)),
                   (0.6, (0.25, 0.45, 0.55)), (0.68, (0.66, 0.66, 0.64))]:
        e = els.new(pos)
        e.color = srgb(*c)
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    return m


M.update({
    "wall": K.fabric("WallGrey", srgb(0.82, 0.82, 0.80), scale=40, strength=0.05),
    "ceiling": K.plain("CeilingWhite", srgb(0.93, 0.93, 0.92), 0.9),
    "floor": planks("OakPlanks"),
    "birch": K.wood("Birch", srgb(0.88, 0.84, 0.74), srgb(0.79, 0.74, 0.63), scale=12),
    "sky_blue": K.wood("WeatheredBlue", srgb(0.70, 0.77, 0.82), srgb(0.58, 0.66, 0.72), scale=9, rough=0.65),
    "navy": K.plain("NavyLacquer", srgb(0.14, 0.19, 0.31), 0.45),
    "turquoise": K.fabric("TurquoiseSheet", srgb(0.0, 0.55, 0.68), scale=180, strength=0.25),
    "white_fabric": K.fabric("WhiteFabric", srgb(0.92, 0.92, 0.90), scale=180),
    "rug_grey": abstract_rug("AbstractRug"),
    "jacket": K.fabric("GreenJacket", srgb(0.05, 0.30, 0.25), scale=160, strength=0.35),
    "chair_mesh": K.fabric("ChairMesh", srgb(0.09, 0.09, 0.10), scale=420, strength=0.5),
    "red": K.patterned("RedLattice", srgb(0.75, 0.13, 0.13), srgb(0.45, 0.06, 0.06), scale=40),
    "guitar": K.plain("GuitarGloss", srgb(0.07, 0.07, 0.07), 0.12, metal=0.1),
    "maple": K.wood("MapleNeck", srgb(0.86, 0.66, 0.36), srgb(0.76, 0.55, 0.28), scale=20),
    "rosewood": K.plain("Fretboard", srgb(0.22, 0.13, 0.08), 0.5),
    "chrome": K.plain("Chrome", srgb(0.82, 0.82, 0.84), 0.15, metal=1.0),
    "radiator": K.plain("RadiatorWhite", srgb(0.94, 0.94, 0.92), 0.35),
    "blind": K.fabric("RomanBlind", srgb(0.91, 0.90, 0.86), scale=150, strength=0.15),
    "leather": K.plain("BrownLeather", srgb(0.42, 0.22, 0.12), 0.55),
    "purple": K.plain("SnackBag", srgb(0.42, 0.18, 0.62), 0.3, metal=0.3),
    "green_bag": K.plain("GreenBag", srgb(0.18, 0.45, 0.22), 0.5),
    "slipper": K.plain("NavySlipper", srgb(0.10, 0.18, 0.40), 0.5),
    "bag_plastic": K.plain("PlasticBag", srgb(0.92, 0.90, 0.86), 0.35),
    "dark_wood": K.wood("WalnutTable", srgb(0.36, 0.22, 0.14), srgb(0.26, 0.15, 0.09), scale=14),
    "gray_bin": K.plain("GreyBin", srgb(0.55, 0.60, 0.65), 0.4),
    "rgb": K.plain("EmitRGBFan", srgb(0.15, 0.95, 0.55), 0.3, emit=5.0),
    "rgb_b": K.plain("EmitRGBBlue", srgb(0.25, 0.45, 1.0), 0.3, emit=5.0),
    "led": K.plain("EmitCeilingLED", srgb(1.0, 1.0, 0.98), 0.5, emit=8.0),
    "plastic_white": K.plain("WhitePlastic", srgb(0.93, 0.93, 0.93), 0.35),
    "diffuser": K.plain("Diffuser", srgb(0.96, 0.96, 0.96), 0.6),
})
M["screen_l"] = D.image_material("EmitScreenPhotos", D.photo_screen(), emit=1.3)
M["screen_r"] = D.image_material("EmitScreenCode", D.code_screen(), emit=1.4)
M["night"] = D.image_material("EmitNightCity", D.night_city(), emit=1.0)


# ---------------------------------------------------------------- layer 1 + 6: shell and fixtures
def build_shell():
    box("Floor", (W, BACK_Y - FRONT_Y, 0.02), (0, (BACK_Y + FRONT_Y) / 2, -0.01), M["floor"], bevel=0)
    box("Ceiling", (W, BACK_Y - FRONT_Y, 0.02), (0, (BACK_Y + FRONT_Y) / 2, CEIL + 0.01), M["ceiling"], bevel=0)
    win = (-0.75, 1.05, 0.9, 2.28)
    K.wall_with_opening("WallBack", "x", BACK_Y + K.WALL_T / 2, (-W / 2 - K.WALL_T, W / 2 + K.WALL_T))
    K.wall_with_opening("WallFront", "x", FRONT_Y - K.WALL_T / 2, (-W / 2 - K.WALL_T, W / 2 + K.WALL_T))
    K.wall_with_opening("WallLeft", "y", -W / 2 - K.WALL_T / 2, (FRONT_Y, BACK_Y))
    K.wall_with_opening("WallRight", "y", W / 2 + K.WALL_T / 2, (FRONT_Y, BACK_Y), win)
    window(win)
    blind(win)
    radiator((win[0] + win[1]) / 2 - 0.25)
    # skirting (white MDF) and a two-step cornice
    sk, sd = 0.07, 0.014
    for name, size, loc in [("SkirtBack", (W, sd, sk), (0, BACK_Y - sd / 2, sk / 2)),
                            ("SkirtLeft", (sd, BACK_Y - FRONT_Y, sk), (-W / 2 + sd / 2, (BACK_Y + FRONT_Y) / 2, sk / 2)),
                            ("SkirtRight", (sd, BACK_Y - FRONT_Y, sk), (W / 2 - sd / 2, (BACK_Y + FRONT_Y) / 2, sk / 2))]:
        box(name, size, loc, M["trim"], bevel=0.004)
    for name, axis, at in [("CorniceBack", "x", BACK_Y), ("CorniceLeft", "y", -W / 2)]:
        for k, (d, h, z) in enumerate([(0.05, 0.05, CEIL - 0.025), (0.09, 0.025, CEIL - 0.0125)]):
            size = (W, d, h) if axis == "x" else (d, BACK_Y - FRONT_Y, h)
            loc = (0, at - d / 2, z) if axis == "x" else (at + d / 2, (BACK_Y + FRONT_Y) / 2, z)
            box(f"{name}{k}", size, loc, M["trim"], bevel=0.008, seg=3)
    # sockets and light switch (layer 5)
    fx = group("Electrical")
    for i, (x, z) in enumerate([(-0.85, 0.3), (0.05, 0.3), (1.05, 0.3)]):
        box(f"Socket{i}", (0.16, 0.02, 0.085), (x, BACK_Y - 0.01, z), M["plastic_white"], fx, bevel=0.006)
        for s in (-1, 1):
            cyl(f"Socket{i}_hole{s}", 0.022, 0.006, (x + s * 0.04, BACK_Y - 0.021, z), M["black"], fx, seg=16,
                rot=(math.pi / 2, 0, 0), bevel=0)
    box("Switch", (0.02, 0.085, 0.085), (-W / 2 + 0.01, -1.9, 1.1), M["plastic_white"], fx, bevel=0.006)
    # ceiling light: slim disc + LED ring
    lg = group("CeilingLight", (0.1, 0.25, CEIL))
    cyl("CeilingLight_base", 0.27, 0.04, (0, 0, -0.025), M["plastic_white"], lg, seg=72, bevel=0.012)
    cyl("CeilingLight_diffuser", 0.22, 0.01, (0, 0, -0.05), M["diffuser"], lg, seg=72, bevel=0.004)
    ring = cyl("CeilingLight_ring", 0.255, 0.012, (0, 0, -0.05), M["led"], lg, seg=72, bevel=0, caps=False)
    ring.modifiers.new("Thick", "SOLIDIFY").thickness = 0.018


def window(win):
    o0, o1, z0, z1 = win
    g = group("Window")
    x = W / 2 + K.WALL_T / 2
    t = K.WALL_T + 0.04
    mid, ln, zc, hz = (o0 + o1) / 2, o1 - o0, (z0 + z1) / 2, z1 - z0
    split = o0 + ln * 0.42
    transom = z0 + hz * 0.36
    parts = [((t, ln + 0.14, 0.07), (x - 0.02, mid, z1 + 0.035)), ((t, 0.07, hz), (x - 0.02, o0 - 0.035, zc)),
             ((t, 0.07, hz), (x - 0.02, o1 + 0.035, zc)), ((t, 0.07, hz), (x - 0.02, split, zc)),
             ((t, split - o0, 0.07), (x - 0.02, (o0 + split) / 2, transom)), ((t, ln + 0.14, 0.06), (x - 0.02, mid, z0 - 0.03))]
    for i, (s, l) in enumerate(parts):
        box(f"Window_frame{i}", s, l, M["plastic_white"], g, bevel=0.01, seg=2)
    # inner sash beads (depth detail) and handle
    for i, (yy, zz, s) in enumerate([(o0 + 0.03, zc, (0.02, 0.02, hz - 0.06)), (split - 0.03, zc, (0.02, 0.02, hz - 0.06))]):
        box(f"Window_bead{i}", s, (x - 0.09, yy, zz), M["plastic_white"], g, bevel=0.004)
    box("Window_handlebase", (0.02, 0.03, 0.07), (x - 0.1, split - 0.06, zc), M["plastic_white"], g, bevel=0.006)
    box("Window_handle", (0.06, 0.02, 0.02), (x - 0.13, split - 0.06, zc - 0.03), M["plastic_white"], g, bevel=0.006)
    # marble-white inner sill
    box("Window_sill", (0.2, ln + 0.3, 0.025), (W / 2 - 0.1, mid, z0 - 0.07), M["trim"], g, bevel=0.006)
    D.plane_uv("Window_city", ln + 0.9, hz + 0.9, (x + 0.6, mid, zc), M["night"], g, rot=(0, 0, math.pi / 2))


def blind(win):
    o0, o1, _, _ = win
    mid, ln = (o0 + o1) / 2, o1 - o0 + 0.5
    g = group("Blind")
    xg = W / 2 - 0.09
    box("Blind_box", (0.12, ln, 0.36), (xg, mid, CEIL - 0.2), M["blind"], g, bevel=0.012)
    for i in range(4):  # folded pleats of the roman blind
        box(f"Blind_pleat{i}", (0.035, ln - 0.04, 0.05), (xg - 0.07, mid, CEIL - 0.09 - i * 0.06), M["blind"], g,
            bevel=0.018, seg=3)
    # scalloped valance cut as one wavy outline (local x = along wall, y = height)
    pts = [(-ln / 2, 0.0), (ln / 2, 0.0)]
    n = 90
    for k in range(n + 1):
        u = 1 - k / n
        yy = u * ln - ln / 2
        pts.append((yy, -0.13 - 0.06 * (0.5 + 0.5 * math.cos(u * 7 * 2 * math.pi))))
    D.slab("Blind_valance", pts, 0.012, M["blind"], g, (xg - 0.065, mid, CEIL - 0.3),
           rot=(math.pi / 2, 0, -math.pi / 2), bevel=0.003)


def radiator(yc):
    g = group("Radiator", (W / 2 - 0.08, yc, 0))
    L, H = 1.2, 0.6
    box("Radiator_back", (0.03, L, H), (0.02, 0, 0.16 + H / 2), M["radiator"], g, bevel=0.01)
    for i in range(int(L / 0.05)):
        box(f"Radiator_ridge{i}", (0.035, 0.03, H - 0.04), (-0.015, -L / 2 + 0.025 + i * 0.05, 0.16 + H / 2),
            M["radiator"], g, bevel=0.012, seg=2)
    box("Radiator_grille", (0.07, L, 0.015), (0.0, 0, 0.16 + H + 0.008), M["radiator"], g, bevel=0.004)
    for s in (-1, 1):
        cyl(f"Radiator_pipe{s}", 0.011, 0.16, (0.0, s * (L / 2 + 0.03), 0.08), M["chrome"], g, seg=12)
    cyl("Radiator_valve", 0.025, 0.07, (-0.02, L / 2 + 0.03, 0.2), M["radiator"], g, seg=20, bevel=0.006)
    cyl("Radiator_valvecap", 0.03, 0.03, (-0.02, L / 2 + 0.03, 0.25), M["plastic_white"], g, seg=24, bevel=0.006)


# ---------------------------------------------------------------- layer 1 + 5: furniture with detail
def bed(name, loc):
    g = group(name, loc)
    w, l = 0.95, 2.0
    box(f"{name}_frame", (w + 0.06, l + 0.06, 0.3), (0, 0, 0.17), M["birch"], g, bevel=0.012)
    box(f"{name}_drawer", (0.012, l * 0.7, 0.18), ((w + 0.06) / 2 + 0.004, -0.1, 0.17), M["birch"], g, bevel=0.004)
    box(f"{name}_mattress", (w, l, 0.2), (0, 0, 0.42), M["white_fabric"], g, bevel=0.045, seg=3)
    # turquoise sheet: rumpled top surface hanging over the room-side edge
    nu, nv = 18, 26
    grid = []
    for j in range(nv + 1):
        yy = -l / 2 + 0.02 + (l - 0.45) * j / nv
        row = []
        for i in range(nu + 1):
            u = i / nu
            if u < 0.85:
                xx, zz = -w / 2 - 0.02 + (w + 0.04) * u / 0.85, 0.555
            else:
                xx, zz = w / 2 + 0.03, 0.555 - (u - 0.85) / 0.15 * 0.22
            zz += 0.012 * math.sin(yy * 9 + xx * 4) + 0.008 * math.sin(yy * 23 - xx * 13) + rnd.normal(0, 0.002)
            row.append((xx, yy, zz))
        grid.append(row)
    D.sheet(f"{name}_sheet", grid, M["turquoise"], g, thickness=0.008, soft=1)
    box(f"{name}_pillow", (0.6, 0.38, 0.13), (0, l / 2 - 0.27, 0.6), M["white_fabric"], g, bevel=0.05, seg=2, soft=2)
    return g


def cabinet(name, loc, rot_z):
    """Navy wardrobe with a weathered light-blue door, leather strap, papers and a red file holder."""
    g = group(name, loc, rot_z)
    w, d, h = 0.55, 0.46, 1.55
    box(f"{name}_body", (w, d, h), (0, 0, h / 2), M["navy"], g, bevel=0.01)
    box(f"{name}_door", (w - 0.07, 0.022, h - 0.07), (0.0, -d / 2 - 0.011, h / 2), M["sky_blue"], g, bevel=0.006)
    box(f"{name}_side", (0.02, d - 0.06, h - 0.1), (w / 2 + 0.008, 0, h / 2), M["sky_blue"], g, bevel=0.004)
    D.tube(f"{name}_strap", [(w / 2 - 0.08, -d / 2 - 0.03, h * 0.72), (w / 2 - 0.07, -d / 2 - 0.035, h * 0.55),
                             (w / 2 - 0.075, -d / 2 - 0.03, h * 0.38)], 0.014, M["leather"], g, seg=6)
    box(f"{name}_buckle", (0.035, 0.012, 0.045), (w / 2 - 0.075, -d / 2 - 0.045, h * 0.44), M["chrome"], g, bevel=0.003)
    for i in range(6):
        box(f"{name}_paper{i}", (0.32, 0.24, 0.006), (rnd.uniform(-0.02, 0.02), -0.06, h + 0.003 + i * 0.007),
            M["paper"], g, rot=(0, 0, rnd.uniform(-0.08, 0.08)), bevel=0.001)
    box(f"{name}_notebook", (0.3, 0.22, 0.02), (0.0, -0.06, h + 0.055), M["plastic_white"], g, rot=(0, 0, 0.05), bevel=0.003)
    fh = group(f"{name}_fileholder", (0.0, 0.1, h))
    fh.parent = g
    for s in (-1, 1):
        D.slab(f"{name}_fileholder_side{s}", [(0, 0), (0.24, 0), (0.24, 0.3), (0.12, 0.3), (0.0, 0.12)], 0.006,
               M["red"], fh, (s * 0.075, -0.12, 0.0), rot=(math.pi / 2, 0, math.pi / 2), bevel=0.002)
    box(f"{name}_fileholder_back", (0.15, 0.006, 0.3), (0, 0.12, 0.15), M["red"], fh, bevel=0.002)
    box(f"{name}_fileholder_base", (0.15, 0.24, 0.006), (0, 0, 0.003), M["red"], fh, bevel=0.002)
    return g


def bookcase(name, loc, rot_z):
    """Birch open bookcase with the photo's contents: keyboard on top, bottle, cable coil, cone, snack bags, folders."""
    g = group(name, loc, rot_z)
    w, d, h, t = 0.62, 0.32, 1.95, 0.022
    for s in (-1, 1):
        box(f"{name}_side{s}", (t, d, h), (s * (w / 2 - t / 2), 0, h / 2), M["birch"], g, bevel=0.003)
    box(f"{name}_top", (w, d, t), (0, 0, h - t / 2), M["birch"], g, bevel=0.003)
    box(f"{name}_back", (w - 2 * t, 0.006, h), (0, d / 2 - 0.003, h / 2), M["birch"], g, bevel=0)
    levels = [0.05, 0.36, 0.66, 0.96, 1.26, 1.56]
    for i, z in enumerate(levels):
        box(f"{name}_shelf{i}", (w - 2 * t, d - 0.01, t), (0, -0.005, z), M["birch"], g, bevel=0.003)
    zt = lambda i: levels[i] + t / 2  # noqa: E731
    # contents
    box(f"{name}_keyboard", (0.45, 0.14, 0.025), (0, -0.02, h + 0.013), M["black"], g, rot=(0, 0, 0.05), bevel=0.005)
    cyl(f"{name}_bottle", 0.03, 0.15, (0.12, 0.0, zt(5) + 0.075), M["terracotta"], g, seg=16)
    box(f"{name}_label", (0.045, 0.004, 0.04), (0.12, -0.031, zt(5) + 0.07), M["paper"], g, bevel=0)
    for k in range(5):
        cyl(f"{name}_coil{k}", 0.08 - k * 0.004, 0.012, (-0.08, 0.0, zt(4) + 0.006 + k * 0.012), M["black"], g, seg=24, bevel=0.004)
    cyl(f"{name}_cone", 0.04, 0.17, (-0.05, 0.0, zt(3) + 0.085), M["terracotta"], g, r2=0.0, seg=24)
    box(f"{name}_tin", (0.09, 0.09, 0.07), (0.12, 0.0, zt(3) + 0.035), M["plastic_white"], g, bevel=0.008)
    for k in range(3):
        box(f"{name}_snack{k}", (0.2, 0.06, 0.26), (-0.12 + k * 0.1, -0.02 + k * 0.01, zt(1) + 0.12), M["purple"], g,
            rot=(0.15 * (k - 1), -0.25 + k * 0.2, 0), bevel=0.03, seg=2, soft=1)
    K.books_row(f"{name}_books2", g, -w / 2 + t + 0.01, w / 2 - t - 0.2, d / 2 - 0.12, zt(2), 0.25, depth=0.22)
    K.books_row(f"{name}_folders", g, -w / 2 + t + 0.01, w / 2 - t - 0.01, d / 2 - 0.12, zt(0), 0.28, depth=0.24)
    return g


def side_cabinet(name, loc):
    g = group(name, loc)
    w, d, h = 0.4, 0.42, 1.02
    box(f"{name}_body", (w, d, h), (0, 0, h / 2), M["sky_blue"], g, bevel=0.008)
    box(f"{name}_door", (w - 0.04, 0.015, h - 0.06), (0, -d / 2 - 0.008, h / 2), M["sky_blue"], g, bevel=0.004)
    box(f"{name}_knob", (0.015, 0.02, 0.05), (w / 2 - 0.05, -d / 2 - 0.02, h * 0.6), M["chrome"], g, bevel=0.004)
    # power strip with chargers, phone stand and a white speaker
    box(f"{name}_strip", (0.32, 0.07, 0.04), (-0.02, -0.05, h + 0.02), M["plastic_white"], g, bevel=0.012)
    for k in range(3):
        box(f"{name}_charger{k}", (0.05, 0.05, 0.06), (-0.12 + k * 0.08, -0.05, h + 0.07), M["plastic_white"], g, bevel=0.01)
    cyl(f"{name}_speaker", 0.035, 0.2, (0.12, 0.08, h + 0.1), M["plastic_white"], g, seg=24, bevel=0.008)
    box(f"{name}_box", (0.12, 0.08, 0.05), (-0.1, 0.1, h + 0.025), M["red"], g, bevel=0.006)
    D.tube(f"{name}_cable", [(0.1, -0.08, h + 0.02), (0.22, -0.12, h - 0.1), (0.24, -0.1, 0.5), (0.22, 0.0, 0.01),
                             (0.4, 0.15, 0.005)], 0.004, M["black"], g, seg=6)
    return g


def desk(name, loc):
    g = group(name, loc)
    w, d, h = 1.25, 0.62, 0.75
    box(f"{name}_top", (w, d, 0.03), (0, 0, h - 0.015), M["birch"], g, bevel=0.006)
    box(f"{name}_leg", (0.04, d - 0.04, h - 0.03), (-(w / 2 - 0.02), 0, (h - 0.03) / 2), M["navy"], g, bevel=0.006)
    box(f"{name}_modesty", (w - 0.1, 0.015, 0.3), (0, d / 2 - 0.02, h - 0.18), M["birch"], g, bevel=0.003)
    pw = 0.42
    px = w / 2 - pw / 2
    box(f"{name}_pedestal", (pw, d - 0.04, h - 0.03), (px, 0, (h - 0.03) / 2), M["birch"], g, bevel=0.006)
    box(f"{name}_drawer", (pw - 0.04, 0.02, 0.13), (px, -d / 2 - 0.005, 0.62), M["birch"], g, bevel=0.004)
    D.slab(f"{name}_drawerpull", [(-0.04, 0), (0.04, 0), (0.03, 0.02), (-0.03, 0.02)], 0.012, M["sky_blue"], g,
           (px, -d / 2 - 0.02, 0.6), rot=(math.pi / 2, 0, 0), bevel=0.002)
    box(f"{name}_shelfgap", (pw - 0.04, d - 0.1, 0.012), (px, 0.02, 0.36), M["birch"], g, bevel=0.002)
    # clutter bin with odds and ends under the drawer
    box(f"{name}_bin", (0.34, 0.3, 0.2), (px, -0.08, 0.11), M["gray_bin"], g, bevel=0.012)
    for k in range(6):
        box(f"{name}_junk{k}", tuple(rnd.uniform(0.03, 0.09, 3)), (px + rnd.uniform(-0.12, 0.12), -0.08 + rnd.uniform(-0.1, 0.1), 0.22),
            [M["red"], M["paper"], M["plastic_white"]][k % 3], g, rot=tuple(rnd.uniform(-0.6, 0.6, 3)), bevel=0.004)
    # monitors with real screen images
    for i, (x, scr, yaw) in enumerate([(-0.3, "screen_l", -0.1), (0.27, "screen_r", 0.1)]):
        mg = group(f"{name}_monitor{i}", (x, 0.12, h), yaw * 57.3)
        mg.parent = g
        box(f"{name}_monitor{i}_panel", (0.6, 0.03, 0.36), (0, 0.004, 0.3), M["black"], mg, bevel=0.006)
        box(f"{name}_monitor{i}_back", (0.36, 0.05, 0.22), (0, 0.035, 0.29), M["black"], mg, bevel=0.02, seg=2)
        D.plane_uv(f"{name}_monitor{i}_screen", 0.58, 0.335, (0, -0.0115, 0.305), M[scr], mg)
        box(f"{name}_monitor{i}_neck", (0.04, 0.025, 0.15), (0, 0.05, 0.08), M["black"], mg, bevel=0.006)
        for s in (-1, 1):
            box(f"{name}_monitor{i}_foot{s}", (0.03, 0.2, 0.012), (s * 0.08, 0.0, 0.006), M["black"], mg,
                rot=(0, 0, s * 0.5), bevel=0.004)
    box(f"{name}_mousepad", (0.82, 0.32, 0.004), (0.0, -0.13, h + 0.002), M["black"], g, bevel=0)
    kb = group(f"{name}_keyboard", (-0.1, -0.15, h + 0.004))
    kb.parent = g
    box(f"{name}_keyboard_body", (0.44, 0.14, 0.022), (0, 0, 0.011), M["black"], kb, bevel=0.005)
    keys = []
    for r in range(5):
        for c in range(16):
            keys.append((-0.2 + c * 0.026, -0.05 + r * 0.025))
    import bmesh
    bmk = bmesh.new()
    for (kx, ky) in keys:
        bmesh.ops.create_cube(bmk, size=1.0, matrix=K._m((kx, ky, 0.026), (0, 0, 0), (0.021, 0.02, 0.01)))
    K.finish(f"{name}_keyboard_keys", bmk, M["guitar"], kb, bevel=0.002, seg=1)
    box(f"{name}_keyboard_glow", (0.43, 0.13, 0.002), (0, 0, 0.022), M["rgb_b"], kb, bevel=0)
    box(f"{name}_mouse", (0.065, 0.115, 0.035), (0.27, -0.14, h + 0.02), M["black"], g, bevel=0.018, seg=3)
    box(f"{name}_phone", (0.075, 0.155, 0.008), (0.45, -0.2, h + 0.008), M["black"], g, rot=(0, 0, 0.3), bevel=0.004)
    cyl(f"{name}_bottle", 0.035, 0.24, (0.55, 0.06, h + 0.12), M["glass"], g, seg=24)
    cyl(f"{name}_bottlecap", 0.022, 0.03, (0.55, 0.06, h + 0.255), M["rgb_b"], g, seg=16)
    cyl(f"{name}_thermos", 0.038, 0.22, (0.46, 0.14, h + 0.11), M["chair_mesh"], g, seg=24, bevel=0.008)
    cyl(f"{name}_sanitizer", 0.025, 0.16, (0.6, 0.18, h + 0.08), M["plastic_white"], g, seg=16)
    return g


def pc(name, loc):
    g = group(name, loc)
    # small walnut side table with turned legs
    box(f"{name}_tabletop", (0.5, 0.5, 0.03), (0, 0, 0.56), M["dark_wood"], g, bevel=0.008)
    box(f"{name}_apron", (0.44, 0.44, 0.06), (0, 0, 0.515), M["dark_wood"], g, bevel=0.004)
    for i, (sx, sy) in enumerate([(-1, -1), (1, -1), (-1, 1), (1, 1)]):
        for k, (r, hh, z) in enumerate([(0.02, 0.18, 0.4), (0.026, 0.04, 0.29), (0.016, 0.27, 0.135)]):
            cyl(f"{name}_tleg{i}_{k}", r, hh, (sx * 0.2, sy * 0.2, z), M["dark_wood"], g, r2=r * 0.85, seg=14, bevel=0.003)
    # tower: glass side, mesh front with three RGB fans
    tw, td, th, z0 = 0.22, 0.44, 0.48, 0.575
    box(f"{name}_case", (tw, td, th), (0, 0, z0 + th / 2), M["black"], g, bevel=0.012)
    box(f"{name}_glass", (0.004, td - 0.04, th - 0.06), (-tw / 2 - 0.003, 0, z0 + th / 2), M["screen"], g, bevel=0)
    box(f"{name}_gpu", (0.004, 0.28, 0.06), (-tw / 2 + 0.03, 0.02, z0 + 0.2), M["rgb_b"], g, bevel=0)
    box(f"{name}_front", (tw - 0.02, 0.006, th - 0.03), (0, -td / 2 - 0.003, z0 + th / 2), M["chair_mesh"], g, bevel=0)
    for i in range(3):
        zf = z0 + 0.09 + i * 0.145
        ring = cyl(f"{name}_fanring{i}", 0.058, 0.008, (0, -td / 2 - 0.008, zf), M["rgb"] if i != 1 else M["rgb_b"], g,
                   seg=40, rot=(math.pi / 2, 0, 0), bevel=0, caps=False)
        ring.modifiers.new("Thick", "SOLIDIFY").thickness = 0.008
        cyl(f"{name}_fanhub{i}", 0.018, 0.01, (0, -td / 2 - 0.006, zf), M["black"], g, seg=20, rot=(math.pi / 2, 0, 0))
        for b in range(7):
            a = b * 2 * math.pi / 7
            box(f"{name}_blade{i}_{b}", (0.035, 0.002, 0.016),
                (0.03 * math.cos(a), -td / 2 - 0.006, zf + 0.03 * math.sin(a)), M["black"], g, rot=(0.4, -a, 0), bevel=0)
    for k in range(6):
        box(f"{name}_topvent{k}", (tw - 0.06, 0.012, 0.004), (0, -0.15 + k * 0.05, z0 + th + 0.001), M["chair_mesh"], g, bevel=0)
    D.tube(f"{name}_cable", [(0.05, td / 2, z0 + 0.1), (0.05, td / 2 + 0.06, z0), (0.05, td / 2 + 0.05, 0.3),
                             (0.0, td / 2 - 0.05, 0.005), (-0.6, td / 2 - 0.02, 0.005)], 0.005, M["black"], g, seg=6)
    return g


def office_chair(name, loc, rot_z):
    g = group(name, loc, rot_z)
    for i in range(5):
        a = i * 2 * math.pi / 5
        box(f"{name}_star{i}", (0.3, 0.045, 0.035), (0.15 * math.cos(a), 0.15 * math.sin(a), 0.075), M["black"], g,
            rot=(0, 0, a), bevel=0.01)
        cyl(f"{name}_caster{i}", 0.027, 0.03, (0.29 * math.cos(a), 0.29 * math.sin(a), 0.03), M["black"], g, seg=14,
            rot=(math.pi / 2, 0, a))
    cyl(f"{name}_gas", 0.025, 0.28, (0, 0, 0.23), M["chrome"], g, seg=16)
    cyl(f"{name}_gascover", 0.035, 0.12, (0, 0, 0.16), M["black"], g, seg=16)
    box(f"{name}_mech", (0.22, 0.2, 0.05), (0, 0, 0.39), M["black"], g, bevel=0.01)
    box(f"{name}_seat", (0.5, 0.48, 0.08), (0, 0, 0.45), M["chair_mesh"], g, bevel=0.03, seg=2, soft=1)
    # mesh back: frame ring + mesh panel
    bg_ = group(f"{name}_back", (0, 0.24, 0.8))
    bg_.parent = g
    bg_.rotation_euler = (-0.1, 0, 0)
    for k, (s, l) in enumerate([((0.46, 0.035, 0.035), (0, 0, 0.29)), ((0.46, 0.035, 0.035), (0, 0, -0.29)),
                                ((0.035, 0.035, 0.6), (0.23, 0, 0)), ((0.035, 0.035, 0.6), (-0.23, 0, 0))]):
        box(f"{name}_backframe{k}", s, l, M["black"], bg_, bevel=0.012)
    box(f"{name}_backmesh", (0.44, 0.01, 0.57), (0, 0, 0), M["chair_mesh"], bg_, bevel=0)
    box(f"{name}_spine", (0.05, 0.04, 0.35), (0, 0.04, -0.4), M["black"], bg_, bevel=0.01)
    for s in (-1, 1):
        box(f"{name}_arm{s}", (0.05, 0.28, 0.03), (s * 0.27, 0.02, 0.66), M["black"], g, bevel=0.01)
        box(f"{name}_armpost{s}", (0.03, 0.04, 0.2), (s * 0.27, 0.05, 0.55), M["black"], g, bevel=0.006)
    jacket(name, g)
    return g


def jacket(name, g):
    """Green puffer jacket draped over the backrest: one sheet over the top, wrinkled, plus hanging sleeves."""
    path = [(0.14, 0.48), (0.16, 0.75), (0.17, 1.02), (0.2, 1.1), (0.26, 1.13), (0.32, 1.1), (0.36, 1.0), (0.39, 0.8), (0.41, 0.58)]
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
        tvec = (pts[k + 1] - pts[k]) / seglen[k]
        nvec = np.array([-tvec[1], tvec[0]])
        hang = 1.0 - min(p[1], 1.1) / 1.1
        row = []
        for i in range(nu + 1):
            u = i / nu - 0.5
            width = 0.56 + 0.18 * hang
            puff = 0.008 * math.sin(j * 1.3) * (1 - abs(u) * 1.2) + 0.005 * math.sin(u * 19 + j * 0.7) + rnd.normal(0, 0.003)
            yy, zz = p + nvec * puff
            row.append((u * width, yy, zz))
        grid.append(row)
    D.sheet(f"{name}_jacket", grid, M["jacket"], g, thickness=0.03, soft=1)
    box(f"{name}_collar", (0.3, 0.12, 0.06), (0, 0.26, 1.15), M["jacket"], g, bevel=0.025, seg=2, soft=1)
    for s in (-1, 1):
        D.tube(f"{name}_sleeve{s}", [(s * 0.3, 0.2, 1.0), (s * 0.36, 0.12, 0.82), (s * 0.35, 0.1, 0.62), (s * 0.32, 0.14, 0.45)],
               0.065, M["jacket"], g, seg=12)


def guitar_corner(name, loc):
    g = group(name, loc)
    # A-frame stand with a neck yoke
    for i, a in enumerate((-1, 1)):
        D.tube(f"{name}_standleg{i}", [(a * 0.2, -0.12, 0.0), (0.0, 0.05, 0.35)], 0.008, M["black"], g, seg=8)
    D.tube(f"{name}_standpost", [(0.0, 0.05, 0.3), (0.0, 0.1, 0.95)], 0.009, M["black"], g, seg=8)
    D.tube(f"{name}_standback", [(0.0, 0.05, 0.3), (0.0, 0.3, 0.0)], 0.008, M["black"], g, seg=8)
    D.tube(f"{name}_yoke", [(-0.04, 0.08, 0.98), (-0.03, 0.1, 0.95), (0.03, 0.1, 0.95), (0.04, 0.08, 0.98)], 0.006, M["black"], g, seg=6)
    gg = group(f"{name}_guitar", (0, -0.02, 0.0))
    gg.parent = g
    gg.rotation_euler = (-0.2, 0, 0)
    # offset double-cutaway body outline (local x across, y along the guitar)
    body = D.smooth_closed([(0.0, 0.0), (0.12, 0.01), (0.165, 0.08), (0.15, 0.18), (0.12, 0.25), (0.15, 0.33), (0.15, 0.42),
                            (0.11, 0.44), (0.06, 0.37), (0.03, 0.33), (-0.03, 0.33), (-0.07, 0.41), (-0.12, 0.43),
                            (-0.135, 0.35), (-0.12, 0.26), (-0.155, 0.17), (-0.16, 0.07), (-0.11, 0.01)], 5)
    D.slab(f"{name}_body", body, 0.045, M["guitar"], gg, (0, 0, 0.12), rot=(math.pi / 2, 0, 0), bevel=0.012, seg=3)
    guard = D.smooth_closed([(0.02, 0.1), (0.1, 0.12), (0.11, 0.2), (0.08, 0.3), (0.03, 0.32), (-0.04, 0.32), (-0.09, 0.27),
                             (-0.08, 0.16), (-0.03, 0.1)], 4)
    D.slab(f"{name}_pickguard", guard, 0.003, M["plastic_white"], gg, (0, -0.024, 0.12), rot=(math.pi / 2, 0, 0), bevel=0.001)
    for k, zz in enumerate((0.25, 0.32, 0.39)):
        box(f"{name}_pickup{k}", (0.07, 0.006, 0.018), (0.0, -0.028, zz), M["plastic_white"], gg, bevel=0.004)
    for k in range(3):
        cyl(f"{name}_knob{k}", 0.012, 0.014, (0.07 + k * 0.012, -0.03, 0.18 + k * 0.035), M["plastic_white"], gg, seg=16,
            rot=(math.pi / 2, 0, 0), bevel=0.003)
    box(f"{name}_bridge", (0.08, 0.01, 0.03), (0.0, -0.027, 0.2), M["chrome"], gg, bevel=0.003)
    box(f"{name}_neck", (0.048, 0.022, 0.62), (0, 0.0, 0.47 + 0.31), M["maple"], gg, bevel=0.006)
    box(f"{name}_fretboard", (0.046, 0.006, 0.6), (0, -0.013, 0.47 + 0.31), M["maple"], gg, bevel=0.002)
    for k in range(21):
        zz = 0.5 + 0.6 * (1 - 0.5 ** (k / 12)) * 1.6
        if zz < 1.08:
            box(f"{name}_fret{k}", (0.046, 0.003, 0.002), (0, -0.017, zz), M["chrome"], gg, bevel=0)
    head = D.smooth_closed([(-0.025, 0.0), (0.03, 0.0), (0.045, 0.06), (0.03, 0.16), (0.0, 0.19), (-0.02, 0.15), (-0.03, 0.05)], 4)
    D.slab(f"{name}_head", head, 0.015, M["maple"], gg, (0.005, 0.0, 1.08), rot=(math.pi / 2, 0, 0), bevel=0.003)
    for k in range(6):
        cyl(f"{name}_tuner{k}", 0.005, 0.02, (-0.03 + 0.0 * k, 0.01, 1.1 + k * 0.022), M["chrome"], gg, seg=10,
            rot=(0, math.pi / 2, 0), bevel=0)
    for k in range(6):
        D.tube(f"{name}_string{k}", [(-0.012 + k * 0.005, -0.02, 0.2), (-0.012 + k * 0.004, -0.018, 1.09)], 0.0007, M["chrome"], gg, seg=4)
    # amp with grille cloth, corners and control panel
    ag = group(f"{name}_amp", (0.36, -0.04, 0))
    ag.parent = g
    box(f"{name}_amp_cab", (0.36, 0.24, 0.42), (0, 0, 0.21), M["black"], ag, bevel=0.018, seg=2)
    box(f"{name}_amp_grill", (0.3, 0.01, 0.28), (0, -0.121, 0.18), M["chair_mesh"], ag, bevel=0.004)
    box(f"{name}_amp_panel", (0.32, 0.01, 0.06), (0, -0.121, 0.375), M["chrome"], ag, bevel=0.003)
    for k in range(6):
        cyl(f"{name}_amp_knob{k}", 0.008, 0.012, (-0.12 + k * 0.045, -0.128, 0.375), M["black"], ag, seg=12,
            rot=(math.pi / 2, 0, 0), bevel=0.002)
    box(f"{name}_amp_handle", (0.12, 0.03, 0.015), (0, 0, 0.43), M["black"], ag, bevel=0.007)
    D.tube(f"{name}_cord", [(0.06, -0.02, 0.18), (0.12, -0.1, 0.02), (0.3, -0.35, 0.005), (0.55, -0.4, 0.005),
                            (0.6, -0.15, 0.005), (0.38, 0.05, 0.01)], 0.004, M["black"], g, seg=6)
    # motorbike helmet and a green cloth bag
    hg = group(f"{name}_helmet", (-0.42, 0.0, 0))
    hg.parent = g
    import bmesh
    bmh = bmesh.new()
    bmesh.ops.create_uvsphere(bmh, u_segments=32, v_segments=16, radius=0.16)
    bmesh.ops.delete(bmh, geom=[v for v in bmh.verts if v.co.z < -0.06], context="VERTS")
    K.finish(f"{name}_helmet_shell", bmh, M["guitar"], hg, loc=(0, 0, 0.16), rot=(0, 0, 0))
    box(f"{name}_helmet_visor", (0.2, 0.02, 0.08), (0, -0.15, 0.2), M["screen"], hg, rot=(0.25, 0, 0), bevel=0.02, seg=2)
    bmb = bmesh.new()
    bmesh.ops.create_icosphere(bmb, subdivisions=3, radius=0.12)
    for v in bmb.verts:
        v.co.z = max(v.co.z * 0.5, -0.04) + 0.04
        v.co += v.normal * rnd.normal(0, 0.008)
    K.finish(f"{name}_greenbag", bmb, M["green_bag"], g, loc=(-0.2, -0.18, 0.0))
    return g


def backpack(name, loc, rot_z):
    g = group(name, loc, rot_z)
    box(f"{name}_body", (0.32, 0.18, 0.46), (0, 0, 0.23), M["black"], g, rot=(0.15, 0, 0), bevel=0.06, seg=2, soft=1)
    box(f"{name}_pocket", (0.24, 0.06, 0.2), (0, -0.11, 0.17), M["chair_mesh"], g, rot=(0.15, 0, 0), bevel=0.03, seg=2, soft=1)
    for s in (-1, 1):
        D.tube(f"{name}_strap{s}", [(s * 0.09, 0.1, 0.45), (s * 0.12, 0.16, 0.3), (s * 0.1, 0.12, 0.05)], 0.018, M["black"], g, seg=6)
    D.tube(f"{name}_zip", [(-0.14, -0.09, 0.42), (0.0, -0.12, 0.47), (0.14, -0.09, 0.42)], 0.004, M["chrome"], g, seg=5)
    return g


def floor_clutter():
    lg = group("Laptop", (0.98, -0.15, 0), 22)
    box("Laptop_base", (0.36, 0.25, 0.022), (0, 0, 0.012), M["black"], lg, bevel=0.007)
    box("Laptop_logo", (0.045, 0.045, 0.002), (0, 0.03, 0.024), M["rgb"], lg, bevel=0)
    box("Laptop_charger", (0.06, 0.12, 0.03), (0.28, -0.12, 0.015), M["black"], lg, bevel=0.008)
    import bmesh
    bmp = bmesh.new()
    bmesh.ops.create_icosphere(bmp, subdivisions=3, radius=0.2)
    for v in bmp.verts:
        v.co.z = max(v.co.z * 0.55, -0.03) + 0.03
        v.co += v.normal * rnd.normal(0, 0.018)
    K.finish("PlasticBag", bmp, M["bag_plastic"], None, loc=(0.85, 0.5, 0.0))
    box("PlasticBag_print", (0.12, 0.004, 0.06), (0.85, 0.32, 0.13), M["red"], None, rot=(0.3, 0, 0), bevel=0)
    for k, (x, y, r) in enumerate([(-0.05, -0.85, 20), (0.15, -0.95, 35), (0.55, -2.0, -15)]):
        sg = group(f"Slipper{k}", (x, y, 0), r)
        sole = D.smooth_closed([(-0.045, -0.13), (0.045, -0.13), (0.05, 0.0), (0.04, 0.12), (0.0, 0.14), (-0.04, 0.12), (-0.05, 0.0)], 4)
        D.slab(f"Slipper{k}_sole", sole, 0.025, M["slipper"], sg, (0, 0, 0.0125), bevel=0.006)
        D.tube(f"Slipper{k}_strap", [(-0.05, 0.0, 0.02), (-0.04, 0.0, 0.06), (0.0, 0.0, 0.075), (0.04, 0.0, 0.06), (0.05, 0.0, 0.02)],
               0.022, M["slipper"], sg, seg=6)


def build_furniture():
    box("Rug", (1.75, 2.45, 0.012), (0.55, -0.3, 0.006), M["rug_grey"], bevel=0.005)
    bed("Bed", (-1.2, -1.15, 0))
    bookcase("Bookcase", (-W / 2 + 0.17, 0.85, 0), 90)
    cabinet("Cabinet", (-W / 2 + 0.25, 0.22, 0), 90)
    side_cabinet("SideCabinet", (-0.55, BACK_Y - 0.24, 0))
    desk("Desk", (0.35, BACK_Y - 0.33, 0))
    pc("Computer", (1.3, BACK_Y - 0.3, 0))
    office_chair("OfficeChair", (0.35, 1.08, 0), 180)
    guitar_corner("Guitar", (-1.12, BACK_Y - 0.22, 0))
    backpack("Backpack", (1.38, -0.95, 0), 200)
    floor_clutter()


# ---------------------------------------------------------------- layers 4, 7: light and camera
def build_light_and_camera():
    world = bpy.data.worlds.new("World")
    bpy.context.scene.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.85, 0.88, 0.95)
    bg.inputs["Strength"].default_value = 0.2
    for name, loc, size, power in [("CeilingPanel", (0.1, 0.25, CEIL - 0.07), (0.45, 0.45), 300),
                                   ("Fill", (0.0, -1.2, CEIL - 0.05), (2.5, 2.0), 60)]:
        a = bpy.data.lights.new(name, "AREA")
        a.shape, a.size, a.size_y, a.energy, a.color = "RECTANGLE", size[0], size[1], power, (1.0, 0.98, 0.95)
        K.link(bpy.data.objects.new(name, a)).location = loc
    cam = bpy.data.cameras.new("Camera")
    cam.lens, cam.sensor_width = 15, 36
    co = K.link(bpy.data.objects.new("Camera", cam))
    co.location = (-0.15, FRONT_Y + 0.15, 1.5)
    K.look_at(co, (0.0, 1.5, 0.95))
    sc = bpy.context.scene
    sc.camera = co
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 1200, 900
    sc.eevee.taa_render_samples = 64
    if hasattr(sc.eevee, "use_raytracing"):
        sc.eevee.use_raytracing = True
    sc.view_settings.view_transform = "AgX"


build_shell()
build_furniture()
build_light_and_camera()
K.stats()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "bedroom.blend"))
bpy.context.scene.render.filepath = os.path.join(OUT, "bedroom_v4.png")
bpy.ops.render.render(write_still=True)
print("DONE", bpy.context.scene.render.filepath)
