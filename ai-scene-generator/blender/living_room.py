"""Medium-poly living room built entirely from code (Blender 5.2, run headless).

blender -b --python living_room.py -- <out_dir>

Layers: 1 model, 2 colour, 3 materials, 4 light, 5 detail, 6 environment, 7 camera.
Coordinates: x right, y into the room (back wall at +y), z up, metres.
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

_ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if _ARGS:
    OUT = _ARGS[0]
else:
    _ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    if _ROOT not in sys.path:
        sys.path.insert(0, _ROOT)
    import paths  # noqa: E402
    OUT = str(paths.engine_dir("blender"))
os.makedirs(OUT, exist_ok=True)
rng = random.Random(7)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

ROOM_W, BACK_Y, FRONT_Y, CEIL = 5.0, 2.2, -3.2, 2.7
WALL_T = 0.12


# ---------------------------------------------------------------- helpers
def srgb(r, g, b):
    return tuple(c ** 2.2 for c in (r, g, b)) + (1.0,)


def link(ob, parent=None):
    scene.collection.objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def group(name, loc=(0, 0, 0), rot_z=0.0):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    e.rotation_euler = (0, 0, math.radians(rot_z))
    e.empty_display_size = 0.3
    return link(e)


def finish(name, bm, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.0, seg=2, soft=0, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if isinstance(mat, (list, tuple)):
        for m in mat:
            me.materials.append(m)
    else:
        me.materials.append(mat)
    ob = link(bpy.data.objects.new(name, me), parent)
    ob.location = loc
    ob.rotation_euler = rot
    if bevel > 0:
        m = ob.modifiers.new("Bevel", "BEVEL")
        m.width, m.segments, m.limit_method = bevel, seg, "ANGLE"
        m.harden_normals = soft == 0
    if soft:
        s = ob.modifiers.new("Soft", "SUBSURF")
        s.levels = s.render_levels = soft
    if smooth:
        me.shade_smooth()
    return ob


def _m(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.Translation(loc) @ Euler(rot).to_matrix().to_4x4() @ Matrix.Diagonal((*scale, 1))


def box(name, size, loc, mat, parent=None, rot=(0, 0, 0), bevel=0.008, seg=2, soft=0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((*size, 1)))
    return finish(name, bm, mat, parent, loc, rot, bevel, seg, soft)


def cyl(name, r, h, loc, mat, parent=None, r2=None, seg=32, rot=(0, 0, 0), bevel=0.004, caps=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r,
                          radius2=r if r2 is None else r2, depth=h)
    return finish(name, bm, mat, parent, loc, rot, bevel, 2)


# ---------------------------------------------------------------- layers 2+3: colour and materials
def _bsdf(m):
    nt = m.node_tree
    for n in nt.nodes:
        if n.type == "BSDF_PRINCIPLED":
            return nt, n
    return nt, nt.nodes.new("ShaderNodeBsdfPrincipled")


def _coords(nt, scale=1.0):
    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (scale, scale, scale)
    nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
    return mp.outputs["Vector"]


def _bump(nt, bsdf, height, strength):
    b = nt.nodes.new("ShaderNodeBump")
    b.inputs["Strength"].default_value = strength
    nt.links.new(height, b.inputs["Height"])
    nt.links.new(b.outputs["Normal"], bsdf.inputs["Normal"])


def plain(name, color, rough=0.5, metal=0.0, emit=0.0):
    m = bpy.data.materials.new(name)
    nt, b = _bsdf(m)
    b.inputs["Base Color"].default_value = color
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = color
        b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = color
    return m


def fabric(name, color, scale=260, strength=0.25):
    m = plain(name, color, rough=0.9)
    nt, b = _bsdf(m)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 1.0
    nz.inputs["Detail"].default_value = 3.0
    nt.links.new(_coords(nt, scale), nz.inputs["Vector"])
    _bump(nt, b, nz.outputs["Fac"], strength)
    return m


def patterned(name, c1, c2, scale=16):
    m = fabric(name, c1)
    nt, b = _bsdf(m)
    ck = nt.nodes.new("ShaderNodeTexBrick")
    ck.inputs["Color1"].default_value = c1
    ck.inputs["Color2"].default_value = c1
    ck.inputs["Mortar"].default_value = c2
    ck.inputs["Mortar Size"].default_value = 0.08
    ck.inputs["Brick Width"].default_value = 1.0
    ck.inputs["Row Height"].default_value = 0.5
    nt.links.new(_coords(nt, scale), ck.inputs["Vector"])
    nt.links.new(ck.outputs["Color"], b.inputs["Base Color"])
    return m


def wood(name, light, dark, scale=14.0, rough=0.45):
    m = plain(name, light, rough=rough)
    nt, b = _bsdf(m)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = 1.0
    wv.inputs["Distortion"].default_value = 2.5
    wv.inputs["Detail"].default_value = 4.0
    vec = _coords(nt, scale)
    vec.node.inputs["Scale"].default_value = (scale * 0.08, scale, scale)
    nt.links.new(vec, wv.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = dark
    ramp.color_ramp.elements[1].color = light
    nt.links.new(wv.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    _bump(nt, b, wv.outputs["Fac"], 0.04)
    return m


def parquet(name):
    m = plain(name, srgb(0.82, 0.62, 0.40), rough=0.35)
    nt, b = _bsdf(m)
    vec = _coords(nt, 1.0)
    br = nt.nodes.new("ShaderNodeTexBrick")
    br.offset, br.offset_frequency = 0.5, 2
    br.inputs["Color1"].default_value = srgb(0.86, 0.66, 0.43)
    br.inputs["Color2"].default_value = srgb(0.76, 0.55, 0.33)
    br.inputs["Mortar"].default_value = srgb(0.45, 0.30, 0.18)
    br.inputs["Scale"].default_value = 1.0
    br.inputs["Mortar Size"].default_value = 0.0025
    br.inputs["Brick Width"].default_value = 0.9
    br.inputs["Row Height"].default_value = 0.14
    br.inputs["Bias"].default_value = 0.0
    nt.links.new(vec, br.inputs["Vector"])
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.inputs["Scale"].default_value = 4.0
    wv.inputs["Distortion"].default_value = 8.0
    nt.links.new(vec, wv.inputs["Vector"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.18
    nt.links.new(br.outputs["Color"], mix.inputs["A"])
    nt.links.new(wv.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    _bump(nt, b, br.outputs["Fac"], 0.15)
    return m


M = {
    "wall": fabric("Wall", srgb(0.86, 0.82, 0.77), scale=40, strength=0.05),
    "ceiling": plain("Ceiling", srgb(0.93, 0.92, 0.90), 0.9),
    "trim": plain("Trim", srgb(0.95, 0.94, 0.92), 0.4),
    "floor": parquet("Parquet"),
    "oak": wood("Oak", srgb(0.84, 0.64, 0.42), srgb(0.70, 0.50, 0.30)),
    "oak_dark": wood("OakDark", srgb(0.60, 0.42, 0.26), srgb(0.48, 0.32, 0.19)),
    "sofa": fabric("SofaFabric", srgb(0.82, 0.80, 0.76)),
    "chair": fabric("ChairFabric", srgb(0.80, 0.79, 0.77)),
    "pillow_dark": fabric("PillowDark", srgb(0.42, 0.43, 0.44)),
    "pillow_pat": patterned("PillowPattern", srgb(0.80, 0.79, 0.76), srgb(0.25, 0.25, 0.26), scale=45),
    "rug": fabric("Rug", srgb(0.66, 0.62, 0.56), scale=420, strength=0.6),
    "curtain": fabric("Curtain", srgb(0.80, 0.75, 0.66), scale=120, strength=0.1),
    "black": plain("BlackMetal", srgb(0.06, 0.06, 0.07), 0.35, 0.6),
    "screen": plain("Screen", srgb(0.03, 0.035, 0.04), 0.12),
    "shade": plain("Lampshade", srgb(0.92, 0.88, 0.80), 0.8, emit=0.6),
    "ceramic": plain("Ceramic", srgb(0.93, 0.92, 0.90), 0.25),
    "terracotta": plain("Basket", srgb(0.72, 0.55, 0.32), 0.7),
    "leaf": plain("Leaf", srgb(0.30, 0.52, 0.20), 0.55),
    "leaf2": plain("Leaf2", srgb(0.42, 0.62, 0.25), 0.55),
    "soil": plain("Soil", srgb(0.20, 0.14, 0.10), 1.0),
    "paper": plain("Paper", srgb(0.95, 0.94, 0.90), 0.8),
    "art": plain("Art", srgb(0.10, 0.10, 0.11), 0.6),
    "sky": plain("Daylight", srgb(0.95, 0.97, 1.0), 1.0, emit=3.0),
    "glass": plain("Glass", srgb(0.9, 0.95, 0.95), 0.05),
}
BOOKS = [plain(f"Book{i}", srgb(*c), 0.7) for i, c in enumerate(
    [(0.90, 0.88, 0.82), (0.30, 0.36, 0.48), (0.62, 0.30, 0.26), (0.85, 0.75, 0.55), (0.22, 0.22, 0.24)])]


# ---------------------------------------------------------------- layer 1: room shell
def wall_with_opening(name, axis, coord, span, opening=None, mat=None):
    """Wall along x (axis='x', at y=coord) or along y (axis='y', at x=coord); opening=(a0, a1, z0, z1)."""
    a0, a1 = span
    parts = []
    if opening:
        o0, o1, z0, z1 = opening
        parts = [(a0, o0, 0, CEIL), (o1, a1, 0, CEIL), (o0, o1, 0, z0), (o0, o1, z1, CEIL)]
    else:
        parts = [(a0, a1, 0, CEIL)]
    for i, (p0, p1, z0, z1) in enumerate(parts):
        if p1 - p0 < 1e-3 or z1 - z0 < 1e-3:
            continue
        mid, ln, zc, hz = (p0 + p1) / 2, p1 - p0, (z0 + z1) / 2, z1 - z0
        if axis == "x":
            box(f"{name}_{i}", (ln, WALL_T, hz), (mid, coord, zc), mat or M["wall"], bevel=0)
        else:
            box(f"{name}_{i}", (WALL_T, ln, hz), (coord, mid, zc), mat or M["wall"], bevel=0)


def window(name, axis, coord, o0, o1, z0, z1):
    g = group(name)
    f, t = 0.05, WALL_T + 0.02
    mid, ln, zc, hz = (o0 + o1) / 2, o1 - o0, (z0 + z1) / 2, z1 - z0
    if axis == "x":
        pieces = [((ln + 2 * f, t, f), (mid, coord, z1 + f / 2)), ((ln + 2 * f, t, f), (mid, coord, z0 - f / 2)),
                  ((f, t, hz), (o0 - f / 2, coord, zc)), ((f, t, hz), (o1 + f / 2, coord, zc)),
                  ((0.04, 0.05, hz), (mid, coord, zc)), ((ln, 0.05, 0.04), (mid, coord, z0 + hz * 0.72))]
        sky = ((ln + 0.6, 0.02, hz + 0.6), (mid, coord + 0.45, zc))
    else:
        pieces = [((t, ln + 2 * f, f), (coord, mid, z1 + f / 2)), ((t, ln + 2 * f, f), (coord, mid, z0 - f / 2)),
                  ((t, f, hz), (coord, o0 - f / 2, zc)), ((t, f, hz), (coord, o1 + f / 2, zc)),
                  ((0.05, 0.04, hz), (coord, mid, zc)), ((0.05, ln, 0.04), (coord, mid, z0 + hz * 0.72))]
        sky = ((0.02, ln + 0.6, hz + 0.6), (coord + 0.45, mid, zc))
    for i, (s, l) in enumerate(pieces):
        box(f"{name}_frame{i}", s, l, M["trim"], g, bevel=0.006)
    box(f"{name}_daylight", sky[0], sky[1], M["sky"], g, bevel=0)


def curtain(name, width, height, loc, rot_z=0.0, folds=None):
    """Pleated curtain: a sine-folded sheet with thickness, hung from z=height (local)."""
    folds = folds or max(3, int(width / 0.12))
    nx, nz = folds * 8, 24
    bm = bmesh.new()
    rows = []
    for j in range(nz + 1):
        z = height * j / nz
        flare = 1.0 + 0.35 * (1 - j / nz)
        row = []
        for i in range(nx + 1):
            u = i / nx
            x = (u - 0.5) * width
            y = 0.045 * flare * math.sin(u * folds * 2 * math.pi)
            row.append(bm.verts.new((x, y, z)))
        rows.append(row)
    for j in range(nz):
        for i in range(nx):
            bm.faces.new((rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]))
    ob = finish(name, bm, M["curtain"], loc=loc, rot=(0, 0, math.radians(rot_z)), smooth=True)
    sol = ob.modifiers.new("Thickness", "SOLIDIFY")
    sol.thickness = 0.008
    return ob


def build_room():
    W2 = ROOM_W / 2
    box("Floor", (ROOM_W, BACK_Y - FRONT_Y, 0.02), (0, (BACK_Y + FRONT_Y) / 2, -0.01), M["floor"], bevel=0)
    box("Ceiling", (ROOM_W, BACK_Y - FRONT_Y, 0.02), (0, (BACK_Y + FRONT_Y) / 2, CEIL + 0.01), M["ceiling"], bevel=0)
    back_win = (-2.05, -1.05, 0.35, 2.4)
    right_win = (0.55, 1.95, 0.05, 2.45)
    wall_with_opening("WallBack", "x", BACK_Y + WALL_T / 2, (-W2 - WALL_T, W2 + WALL_T), back_win)
    wall_with_opening("WallRight", "y", W2 + WALL_T / 2, (FRONT_Y, BACK_Y), right_win)
    wall_with_opening("WallLeft", "y", -W2 - WALL_T / 2, (FRONT_Y, BACK_Y))
    wall_with_opening("WallFront", "x", FRONT_Y - WALL_T / 2, (-W2 - WALL_T, W2 + WALL_T))
    window("WindowBack", "x", BACK_Y + WALL_T / 2, *back_win)
    window("WindowRight", "y", W2 + WALL_T / 2, *right_win)
    # skirting and cornice (layer 5 detail)
    sk, sd = 0.09, 0.015
    for name, size, loc in [
        ("SkirtBack", (ROOM_W, sd, sk), (0, BACK_Y - sd / 2, sk / 2)),
        ("SkirtFront", (ROOM_W, sd, sk), (0, FRONT_Y + sd / 2, sk / 2)),
        ("SkirtLeft", (sd, BACK_Y - FRONT_Y, sk), (-W2 + sd / 2, (BACK_Y + FRONT_Y) / 2, sk / 2)),
        ("SkirtRight", (sd, BACK_Y - FRONT_Y, sk), (W2 - sd / 2, (BACK_Y + FRONT_Y) / 2, sk / 2)),
    ]:
        box(name, size, loc, M["trim"], bevel=0.004)
    for name, size, loc in [
        ("CorniceBack", (ROOM_W, 0.05, 0.06), (0, BACK_Y - 0.025, CEIL - 0.03)),
        ("CorniceLeft", (0.05, BACK_Y - FRONT_Y, 0.06), (-W2 + 0.025, (BACK_Y + FRONT_Y) / 2, CEIL - 0.03)),
        ("CorniceRight", (0.05, BACK_Y - FRONT_Y, 0.06), (W2 - 0.025, (BACK_Y + FRONT_Y) / 2, CEIL - 0.03)),
    ]:
        box(name, size, loc, M["trim"], bevel=0.01, seg=3)
    # curtains and rods
    cg = group("Curtains")
    for i, (w, x) in enumerate([(0.55, -2.25), (0.6, -0.72)]):
        curtain(f"CurtainBack{i}", w, 2.55, (x, BACK_Y - 0.12, 0.02)).parent = cg
    for i, (w, y) in enumerate([(0.55, 0.28), (0.45, 2.0)]):
        curtain(f"CurtainRight{i}", w, 2.55, (W2 - 0.12, y, 0.02), rot_z=90).parent = cg
    cyl("RodBack", 0.012, 2.1, (-1.5, BACK_Y - 0.12, 2.6), M["black"], cg, rot=(0, math.pi / 2, 0), seg=12)
    cyl("RodRight", 0.012, 2.1, (W2 - 0.12, 1.15, 2.6), M["black"], cg, rot=(math.pi / 2, 0, 0), seg=12)


# ---------------------------------------------------------------- layer 1: furniture (local front = -y)
def legs(name, g, w, d, h, r=0.022, inset=0.08, mat=None, splay=0.0):
    for i, (sx, sy) in enumerate([(-1, -1), (1, -1), (-1, 1), (1, 1)]):
        cyl(f"{name}_leg{i}", r, h, (sx * (w / 2 - inset), sy * (d / 2 - inset), h / 2), mat or M["oak"], g,
            r2=r * 0.65, seg=16, rot=(sy * splay, -sx * splay, 0))


def sofa(name, loc, rot_z, w=2.1, d=0.9, seats=3, mat=None, pillows=True):
    g = group(name, loc, rot_z)
    mat = mat or M["sofa"]
    lh = 0.13
    legs(name, g, w, d, lh, r=0.024, inset=0.1, splay=0.12)
    box(f"{name}_base", (w, d, 0.2), (0, 0, lh + 0.1), mat, g, bevel=0.03, seg=3)
    arm_w = 0.16
    for s in (-1, 1):
        box(f"{name}_arm{s}", (arm_w, d, 0.36), (s * (w / 2 - arm_w / 2), 0, lh + 0.38), mat, g,
            bevel=0.06, seg=2, soft=1)
    box(f"{name}_backframe", (w - 2 * arm_w, 0.18, 0.5), (0, d / 2 - 0.09, lh + 0.45), mat, g, bevel=0.05, seg=2, soft=1)
    sw = (w - 2 * arm_w) / seats
    for i in range(seats):
        x = -w / 2 + arm_w + sw * (i + 0.5)
        box(f"{name}_seat{i}", (sw - 0.01, d - 0.22, 0.15), (x, -0.08, lh + 0.27), mat, g, bevel=0.04, seg=2, soft=1)
        box(f"{name}_back{i}", (sw - 0.02, 0.2, 0.42), (x, d / 2 - 0.27, lh + 0.55), mat, g,
            rot=(math.radians(-10), 0, 0), bevel=0.05, seg=2, soft=1)
    if pillows:
        for i, (x, m) in enumerate([(-w / 2 + 0.38, M["pillow_dark"]), (-w / 2 + 0.68, M["pillow_pat"]),
                                    (w / 2 - 0.42, M["pillow_pat"])][: seats]):
            box(f"{name}_pillow{i}", (0.42, 0.13, 0.40), (x, d / 2 - 0.42, lh + 0.58), m, g,
                rot=(math.radians(-14), 0, math.radians(rng.uniform(-6, 6))), bevel=0.05, seg=2, soft=2)
    return g


def coffee_table(name, loc, r=0.58):
    g = group(name, loc)
    cyl(f"{name}_top", r, 0.045, (0, 0, 0.42), M["oak"], g, seg=64, bevel=0.012)
    cyl(f"{name}_shelf", r - 0.04, 0.035, (0, 0, 0.14), M["oak"], g, seg=64, bevel=0.01)
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        cyl(f"{name}_leg{i}", 0.014, 0.42, ((r - 0.12) * math.cos(a), (r - 0.12) * math.sin(a), 0.21), M["black"], g, seg=12)
    # layer 5: props
    for i in range(3):
        box(f"{name}_book{i}", (0.30 - i * 0.02, 0.22, 0.035), (0.0, -0.05, 0.18 + i * 0.036), BOOKS[(i + 1) % 5], g,
            rot=(0, 0, math.radians(rng.uniform(-8, 8))), bevel=0.004)
    box(f"{name}_openbook", (0.34, 0.24, 0.02), (-0.22, 0.05, 0.455), M["paper"], g, rot=(0, 0, 0.3), bevel=0.003)
    cyl(f"{name}_vase", 0.055, 0.17, (0.05, 0.12, 0.53), M["ceramic"], g, r2=0.035, seg=24)
    pot_plant(f"{name}_plant", g, (0.2, 0.05, 0.445), pot_r=0.06, pot_h=0.1, crown=0.13, leaves=45)
    box(f"{name}_tray", (0.26, 0.16, 0.025), (0.3, -0.18, 0.457), M["art"], g, bevel=0.006)
    return g


def pot_plant(name, parent, loc, pot_r=0.14, pot_h=0.28, crown=0.4, leaves=140, mat=None):
    g = group(name, loc)
    g.parent = parent
    cyl(f"{name}_pot", pot_r, pot_h, (0, 0, pot_h / 2), mat or M["terracotta"], g, r2=pot_r * 0.8, seg=28)
    cyl(f"{name}_soil", pot_r * 0.92, 0.01, (0, 0, pot_h - 0.015), M["soil"], g, seg=28, bevel=0)
    bms = [bmesh.new(), bmesh.new()]
    cz = pot_h + crown * 0.9
    for i in range(leaves):
        th, ph = rng.uniform(0, 2 * math.pi), rng.uniform(0.0, math.pi * 0.62)
        rr = crown * rng.uniform(0.35, 1.0)
        p = Vector((rr * math.sin(ph) * math.cos(th), rr * math.sin(ph) * math.sin(th), rr * math.cos(ph) * 0.9))
        s = crown * rng.uniform(0.16, 0.26)
        mat_ = _m((p.x, p.y, cz - crown * 0.45 + p.z), (rng.uniform(-0.8, 0.8), rng.uniform(-0.8, 0.8), th),
                  (s, s * 0.42, s * 0.08))
        bmesh.ops.create_icosphere(bms[i % 2], subdivisions=1, radius=1.0, matrix=mat_)
    finish(f"{name}_leaves", bms[0], M["leaf"], g)
    finish(f"{name}_leaves2", bms[1], M["leaf2"], g)
    stems = bmesh.new()
    for i in range(7):
        a = i / 7 * 2 * math.pi
        bmesh.ops.create_cone(stems, cap_ends=False, segments=6, radius1=0.006, radius2=0.004, depth=crown,
                              matrix=_m((0.3 * crown * math.cos(a) * 0.5, 0.3 * crown * math.sin(a) * 0.5, pot_h + crown * 0.4),
                                        (0.35 * math.sin(a), -0.35 * math.cos(a), 0)))
    finish(f"{name}_stems", stems, M["leaf"], g)
    return g


def books_row(name, parent, x0, x1, y, z, max_h, depth=0.2):
    bms = [bmesh.new() for _ in BOOKS]
    x = x0
    while x < x1 - 0.03:
        if rng.random() < 0.08:
            x += rng.uniform(0.04, 0.1)
            continue
        t = rng.uniform(0.018, 0.04)
        h = min(max_h, rng.uniform(0.17, 0.27))
        dd = rng.uniform(0.15, depth)
        lean = math.radians(rng.uniform(-3, 3))
        k = rng.randrange(len(BOOKS))
        bmesh.ops.create_cube(bms[k], size=1.0, matrix=_m((x + t / 2, y - (depth - dd) / 2, z + h / 2), (0, lean, 0), (t, dd, h)))
        x += t + 0.002
    for k, bm in enumerate(bms):
        if bm.verts:
            ob = finish(f"{name}_{k}", bm, BOOKS[k], parent, bevel=0.003, seg=1)
        else:
            bm.free()


def bookcase(name, loc, rot_z, w=1.0, d=0.34, h=2.3, shelves=7):
    g = group(name, loc, rot_z)
    t = 0.03
    for s in (-1, 1):
        box(f"{name}_side{s}", (t, d, h), (s * (w / 2 - t / 2), 0, h / 2), M["oak"], g)
    box(f"{name}_top", (w, d, t), (0, 0, h - t / 2), M["oak"], g)
    box(f"{name}_back", (w - 2 * t, 0.012, h), (0, d / 2 - 0.006, h / 2), M["oak_dark"], g, bevel=0)
    gap = (h - 0.08) / shelves
    for i in range(shelves):
        z = 0.06 + i * gap
        box(f"{name}_shelf{i}", (w - 2 * t, d - 0.012, t), (0, -0.006, z), M["oak"], g)
        if i < shelves - 1:
            books_row(f"{name}_books{i}", g, -w / 2 + t + 0.01, w / 2 - t - (0.15 if i % 3 == 1 else 0.01),
                      d / 2 - 0.02 - 0.1, z + t / 2, gap - 0.05, depth=0.22)
    box(f"{name}_plinth", (w - 2 * t, 0.02, 0.06), (0, -d / 2 + 0.02, 0.03), M["oak"], g, bevel=0.003)
    return g


def tv_unit(name, loc, w=1.85, d=0.45, h=0.52):
    g = group(name, loc)
    leg = 0.08
    legs(name, g, w, d, leg, r=0.018, inset=0.06)
    box(f"{name}_body", (w, d, h), (0, 0, leg + h / 2), M["oak"], g, bevel=0.01)
    # open compartment on the left, doors on the right
    cw = w * 0.5
    box(f"{name}_niche", (cw - 0.06, 0.02, 0.17), (-w / 2 + cw / 2, -d / 2 + 0.005, leg + h - 0.12), M["oak_dark"], g, bevel=0)
    box(f"{name}_divider", (cw - 0.04, 0.03, 0.02), (-w / 2 + cw / 2, -d / 2 + 0.01, leg + h - 0.22), M["oak"], g)
    box(f"{name}_player", (0.42, 0.25, 0.05), (-w / 2 + cw * 0.62, -d / 2 + 0.14, leg + h - 0.18), M["black"], g)
    door_w = (w - cw) / 2
    for i in range(2):
        x = -w / 2 + cw + door_w * (i + 0.5)
        box(f"{name}_door{i}", (door_w - 0.012, 0.02, h - 0.04), (x, -d / 2 - 0.005, leg + h / 2), M["oak"], g, bevel=0.004)
    for i in range(2):
        x = -w / 2 + cw * (i + 0.5) / 2 * 2 / 2 + cw / 4
        box(f"{name}_drawer{i}", (cw / 2 - 0.015, 0.02, 0.26), (-w / 2 + cw / 4 + i * cw / 2, -d / 2 - 0.005, leg + 0.15),
            M["oak"], g, bevel=0.004)
    return g


def tv(name, parent, loc, w=1.24, h=0.72, stand=True):
    g = group(name, loc)
    g.parent = parent
    box(f"{name}_panel", (w, 0.045, h), (0, 0, h / 2 + 0.08), M["black"], g, bevel=0.006)
    box(f"{name}_screen", (w - 0.02, 0.004, h - 0.02), (0, -0.024, h / 2 + 0.08), M["screen"], g, bevel=0)
    if stand:
        box(f"{name}_neck", (0.06, 0.04, 0.08), (0, 0.02, 0.04), M["black"], g)
        box(f"{name}_foot", (0.36, 0.2, 0.012), (0, 0.0, 0.006), M["black"], g, bevel=0.004)
    return g


def shelf_tower(name, loc, w=0.78, d=0.3, z0=0.6, h=1.35):
    g = group(name, loc)
    t = 0.028
    for s in (-1, 1):
        box(f"{name}_post{s}", (t, d, h), (s * (w / 2 - t / 2), 0, z0 + h / 2), M["oak"], g)
    levels = [0.0, 0.32, 0.62, 0.92, 1.32]
    for i, z in enumerate(levels):
        box(f"{name}_board{i}", (w, d, t), (0, 0, z0 + z), M["oak"], g)
    box(f"{name}_wing", (0.38, 0.22, t), (-w / 2 - 0.19, 0.04, z0 + 0.62), M["oak"], g)
    # layer 5 props
    box(f"{name}_frame", (0.22, 0.02, 0.26), (-0.08, d / 2 - 0.02, z0 + 1.32 + 0.14), M["black"], g)
    box(f"{name}_frameart", (0.16, 0.022, 0.2), (-0.08, d / 2 - 0.03, z0 + 1.32 + 0.14), M["paper"], g, bevel=0)
    cyl(f"{name}_vase1", 0.04, 0.12, (0.15, 0, z0 + 0.32 + 0.075), M["ceramic"], g, r2=0.025)
    cyl(f"{name}_bowl", 0.06, 0.05, (0.1, 0, z0 + 0.62 + 0.04), M["terracotta"], g, r2=0.08)
    for i, z in enumerate([0.0, 0.92]):
        books_row(f"{name}_books{i}", g, -0.1 if i else 0.05, w / 2 - t - 0.02, 0.03, z0 + z + t / 2, 0.24, depth=0.2)
    for i in range(3):
        box(f"{name}_stack{i}", (0.2, 0.15, 0.03), (-0.15, 0, z0 + 0.32 + t / 2 + 0.016 + i * 0.031), BOOKS[i], g, bevel=0.003)
    cyl(f"{name}_vase2", 0.03, 0.2, (-w / 2 - 0.25, 0.04, z0 + 0.62 + 0.11), M["ceramic"], g, r2=0.012)
    return g


def floor_lamp(name, loc):
    g = group(name, loc)
    cyl(f"{name}_base", 0.16, 0.025, (0, 0, 0.0125), M["black"], g, seg=32)
    cyl(f"{name}_pole", 0.012, 1.45, (0, 0, 0.75), M["black"], g, seg=12)
    shade = cyl(f"{name}_shade", 0.23, 0.3, (0, 0, 1.55), M["shade"], g, r2=0.21, seg=48, caps=False, bevel=0)
    sol = shade.modifiers.new("Thickness", "SOLIDIFY")
    sol.thickness = 0.006
    light = bpy.data.lights.new(f"{name}_bulb", "POINT")
    light.energy, light.color, light.shadow_soft_size = 60, (1.0, 0.82, 0.6), 0.08
    link(bpy.data.objects.new(f"{name}_bulb", light), g).location = (0, 0, 1.5)
    return g


def easel_tv(name, loc):
    g = group(name, loc)
    for i, (a, tilt) in enumerate([(0, 0.16), (2.3, 0.2), (-2.3, 0.2)]):
        cyl(f"{name}_leg{i}", 0.012, 1.75, (0.25 * math.sin(a) * tilt * 3, -0.25 * math.cos(a) * tilt * 3, 0.86),
            M["oak"], g, seg=10, rot=(tilt * math.cos(a), tilt * math.sin(a), 0))
    tv(f"{name}_tv", g, (0, -0.06, 1.2), w=1.1, h=0.62, stand=False)
    return g


def side_table(name, loc):
    g = group(name, loc)
    cyl(f"{name}_top", 0.2, 0.02, (0, 0, 0.62), M["black"], g, seg=40)
    for i in range(3):
        a = i * 2 * math.pi / 3
        cyl(f"{name}_leg{i}", 0.008, 0.62, (0.1 * math.cos(a), 0.1 * math.sin(a), 0.31), M["black"], g, seg=8,
            rot=(0.12 * math.sin(a), -0.12 * math.cos(a), 0))
    box(f"{name}_book", (0.2, 0.14, 0.03), (0, 0, 0.645), BOOKS[3], g, bevel=0.003)
    return g


def wall_art(name, loc, w=0.4, h=0.32):
    g = group(name, loc)
    box(f"{name}_frame", (w, 0.025, h), (0, 0, 0), M["black"], g, bevel=0.004)
    box(f"{name}_mat", (w - 0.04, 0.027, h - 0.04), (0, -0.001, 0), M["paper"], g, bevel=0)
    box(f"{name}_ink", (w * 0.4, 0.028, h * 0.25), (0.02, -0.002, -0.01), M["art"], g, rot=(0, 0.5, 0), bevel=0)
    return g


def build_furniture():
    W2 = ROOM_W / 2
    box("Rug", (2.9, 1.95, 0.014), (0.15, -0.65, 0.007), M["rug"], bevel=0.006)
    sofa("Sofa", (-1.75, -0.75, 0), 90)
    sofa("Armchair", (1.95, -0.45, 0), -90, w=0.95, d=0.85, seats=1, mat=M["chair"])
    coffee_table("CoffeeTable", (0.15, -0.65, 0))
    bookcase("Bookcase", (-W2 + 0.18, 1.3, 0), 90)
    tvu = tv_unit("TVUnit", (-0.35, BACK_Y - 0.25, 0))
    tv("TV", tvu, (-0.28, 0.02, 0.6))
    shelf_tower("ShelfTower", (0.95, BACK_Y - 0.17, 0))
    floor_lamp("FloorLamp", (-1.35, 1.75, 0))
    easel_tv("EaselTV", (1.75, BACK_Y - 0.45, 0))
    side_table("SideTable", (-2.2, -2.0, 0))
    pot_plant("PlantWindow", None, (W2 - 0.4, 1.45, 0), pot_r=0.17, pot_h=0.32, crown=0.5, leaves=220)
    stool = group("PlantStool", (1.38, BACK_Y - 0.35, 0))
    for i in range(3):
        a = i * 2 * math.pi / 3
        cyl(f"PlantStool_leg{i}", 0.01, 0.3, (0.08 * math.cos(a), 0.08 * math.sin(a), 0.15), M["black"], stool, seg=8)
    pot_plant("PlantStoolPot", stool, (0, 0, 0.3), pot_r=0.09, pot_h=0.14, crown=0.18, leaves=60)
    wall_art("ArtLeft", (0.55, BACK_Y - 0.02, 2.1))


# ---------------------------------------------------------------- layers 4, 6, 7: light, environment, camera
def look_at(ob, target):
    d = Vector(target) - ob.location
    ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


def build_light_and_camera():
    world = bpy.data.worlds.new("World")
    scene.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.92, 0.94, 1.0)
    bg.inputs["Strength"].default_value = 0.25
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy, sun.color, sun.angle = 3.5, (1.0, 0.93, 0.82), math.radians(3)
    so = link(bpy.data.objects.new("Sun", sun))
    so.location = (4, 6, 5)
    look_at(so, (0.5, 0, 0))
    for name, loc, size, tgt, power in [
        ("WindowFillBack", (-1.55, BACK_Y + 0.3, 1.4), (1.0, 2.0), (-1.2, 0, 0.8), 180),
        ("WindowFillRight", (ROOM_W / 2 + 0.3, 1.25, 1.3), (1.4, 2.4), (0, 0.6, 0.8), 220),
        ("RoomFill", (0.0, -1.5, CEIL - 0.05), (3.0, 3.0), (0, -1.5, 0), 60),
    ]:
        a = bpy.data.lights.new(name, "AREA")
        a.shape, a.size, a.size_y, a.energy, a.color = "RECTANGLE", size[0], size[1], power, (1.0, 0.97, 0.92)
        ao = link(bpy.data.objects.new(name, a))
        ao.location = loc
        look_at(ao, tgt)
    cam = bpy.data.cameras.new("Camera")
    cam.lens, cam.sensor_width = 19, 36
    co = link(bpy.data.objects.new("Camera", cam))
    co.location = (0.1, FRONT_Y + 0.3, 1.3)
    look_at(co, (0.0, 1.6, 1.0))
    scene.camera = co
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1280, 960
    scene.eevee.taa_render_samples = 64
    for attr, val in [("use_raytracing", True), ("use_shadows", True)]:
        if hasattr(scene.eevee, attr):
            setattr(scene.eevee, attr, val)
    scene.view_settings.view_transform = "AgX"


def stats():
    dg = bpy.context.evaluated_depsgraph_get()
    tris = 0
    for ob in scene.objects:
        if ob.type == "MESH":
            me = ob.evaluated_get(dg).to_mesh()
            me.calc_loop_triangles()
            tris += len(me.loop_triangles)
            ob.evaluated_get(dg).to_mesh_clear()
    print(f"STATS objects={len(scene.objects)} triangles={tris}")


if __name__ == "__main__":
    build_room()
    build_furniture()
    build_light_and_camera()
    stats()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "living_room.blend"))
    scene.render.filepath = os.path.join(OUT, "living_room_v2.png")
    bpy.ops.render.render(write_still=True)
    print("DONE", scene.render.filepath)
