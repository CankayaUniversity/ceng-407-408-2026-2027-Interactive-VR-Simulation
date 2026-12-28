"""Empty, bright, realistic Training Room built procedurally in Blender 5.2.

Run headless:
    blender -b --python training_room.py -- <out_dir> [corners] [cycles] [thumbnail=<out.jpg>]
    blender -b <scene.blend> --python bake.py -- <baked.glb> --no-ao
    blender -b <baked_baked.blend> --python training_room.py -- lit <scene.blend> <out.glb>

The last call bakes the room's own light into its textures: Studio lights every scene with one hard sun, which would
burn out one side of an empty room and leave the other dark.

Coordinates: x right, y into the room (windows on +y, accent wall on +x), z up, metres.
Interior clear bounds: x in [-4.5, 4.5] (9 m), y in [-3.5, 3.5] (7 m), z in [0.0, 3.0] (3 m).
"""
import math
import os
import sys

_ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def unlit(path):
    """Marks every material as KHR_materials_unlit: the exporter writes a shining surface as emission, which Studio's build drops."""
    import json
    import struct
    with open(path, "rb") as f:
        data = f.read()
    size = struct.unpack("<I", data[12:16])[0]
    gltf, rest = json.loads(data[20:20 + size]), data[20 + size:]
    for m in gltf["materials"]:
        pbr = {"metallicFactor": 0, "roughnessFactor": 1}
        if "emissiveTexture" in m:
            pbr["baseColorTexture"] = {"index": m.pop("emissiveTexture")["index"]}
        m.pop("emissiveFactor", None)
        m["pbrMetallicRoughness"], m["extensions"] = pbr, {"KHR_materials_unlit": {}}
    gltf["extensionsUsed"] = ["KHR_materials_unlit"]
    head = json.dumps(gltf, separators=(",", ":")).encode()
    head += b" " * (-len(head) % 4)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 20 + len(head) + len(rest)) + struct.pack("<I4s", len(head), b"JSON") + head + rest)


if _ARGS[:1] == ["lit"]:
    import re
    import bpy
    SCENE, GLB = _ARGS[1:3]
    EXPOSURE = 0.68  # Studio shows the texture as it is, without a camera curve
    sc = bpy.context.scene
    with bpy.data.libraries.load(SCENE) as (src, dst):
        dst.objects = src.objects
        dst.worlds = src.worlds
    for _ob in dst.objects:
        if _ob is not None and _ob.type == "LIGHT":
            sc.collection.objects.link(_ob)
    sc.world = next((w for w in dst.worlds if w), sc.world)
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == "OPTIX"
    sc.cycles.device = "GPU"
    sc.cycles.samples = 2048
    sc.cycles.use_adaptive_sampling = False
    sc.cycles.diffuse_bounces = 6
    tex_dir = os.path.join(os.path.dirname(GLB), "lit")
    os.makedirs(tex_dir, exist_ok=True)
    todo, lit = [ob for ob in sc.objects if ob.type == "MESH"], {}
    for ob in todo:
        mat = ob.data.materials[0]
        colour = next((n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and not n.image.name.endswith("normal")), None)
        if not mat.name.endswith("_baked"):
            lit[ob.name] = colour  # it shines by itself
            continue
        size = max(256, colour.size[0])
        img = bpy.data.images.new(f"{ob.name}_lit", size, size, float_buffer=True)
        node = mat.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = img
        mat.node_tree.nodes.active = node
        bpy.ops.object.select_all(action="DESELECT")
        ob.select_set(True)
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR", "DIRECT", "INDIRECT"}, margin=8, use_clear=True)
        lit[ob.name] = img
    import numpy as np
    for ob in todo:
        img = lit[ob.name]
        if ob.data.materials[0].name.endswith("_baked"):
            px = np.empty(len(img.pixels), dtype=np.float32)
            img.pixels.foreach_get(px)
            rgb = px.reshape(-1, 4)[:, :3] * EXPOSURE
            print(f"LIT {ob.name}: median {np.median(rgb[rgb.max(1) > 0], axis=0).round(3)} p98 {np.percentile(rgb, 98):.2f}")
            rgb = np.where(rgb > .7, .7 + .3 * (1 - np.exp(-(rgb - .7) / .3)), rgb)  # bright spots roll off instead of clipping
            out = bpy.data.images.new(f"{ob.name}_light", img.size[0], img.size[1])
            srgb = np.where(rgb <= .0031308, rgb * 12.92, 1.055 * np.maximum(rgb, 1e-8) ** (1 / 2.4) - .055)
            px = np.ones((len(rgb), 4), dtype=np.float32)
            px[:, :3] = srgb
            out.pixels.foreach_set(px.ravel())
            out.filepath_raw = os.path.join(tex_dir, f"{ob.name}.jpg")
            out.file_format = "JPEG"
            sc.render.image_settings.quality = 92
            out.save()
            img = out
        mat = bpy.data.materials.new(f"{ob.name}_lit")
        mat.use_backface_culling = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        nodes.clear()
        shine = nodes.new("ShaderNodeEmission")
        links.new(shine.outputs["Emission"], nodes.new("ShaderNodeOutputMaterial").inputs["Surface"])
        if img is None:
            shine.inputs["Color"].default_value = (1, 1, 1, 1)  # a ceiling light
        else:
            tex = nodes.new("ShaderNodeTexImage")
            tex.image = img
            links.new(tex.outputs["Color"], shine.inputs["Color"])
        ob.data.materials.clear()
        ob.data.materials.append(mat)
    for ob in todo:
        ob.name = re.sub(r"\.\d+$", "", ob.name)
        ob.data.name = ob.name
    bpy.ops.object.select_all(action="DESELECT")
    for ob in todo:
        ob.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=GLB, export_format="GLB", export_apply=True, use_selection=True,
        export_lights=False, export_cameras=False, export_image_format="JPEG", export_jpeg_quality=92,
    )
    unlit(GLB)
    print("LIT_GLB", os.path.getsize(GLB))
    raise SystemExit(0)

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import living_room as K  # noqa: E402  (resets Blender session and populates M)
import bedroom_detail as D  # noqa: E402
from living_room import M, cyl, finish, group, link, look_at, srgb  # noqa: E402

OUT = _ARGS[0] if _ARGS and "=" not in _ARGS[0] and _ARGS[0] not in ("corners", "cycles") else K.OUT
os.makedirs(OUT, exist_ok=True)
DO_CORNERS = "corners" in _ARGS
USE_CYCLES = "cycles" in _ARGS
THUMB_PATH = next((a.split("=", 1)[1] for a in _ARGS if a.startswith("thumbnail=")), None)

ROOM_W = 9.0
ROOM_D = 7.0
ROOM_H = 3.0
WALL_T = 0.18
SLAB_T = 0.18

X0, X1 = -ROOM_W / 2, ROOM_W / 2   # -4.5 .. +4.5
Y0, Y1 = -ROOM_D / 2, ROOM_D / 2   # -3.5 .. +3.5

# Overview camera near the door (-X, -Y corner) looking diagonally across the room
OVERVIEW_EYE = (-3.75, -2.85, 1.60)
OVERVIEW_TARGET = (1.65, 1.25, 1.18)
OVERVIEW_FOV_DEG = 65.0

WINDOWS = [
    (-3.40, -1.25, 0.95, 2.48),
    (-1.00, 1.00, 0.95, 2.48),
    (1.25, 3.40, 0.95, 2.48),
]
DOOR_Y = (-2.95, -2.00)
DOOR_H = 2.12


# ---------------------------------------------------------------- geometry helper (sharp planar shading)
def flat_box(name, size, loc, mat, parent=None, rot=(0, 0, 0), bevel=0.0, seg=2):
    """Box with crisp planar face normals (no smooth-shading banding across flat walls/frames)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((*size, 1)))
    ob = finish(name, bm, mat, parent, loc, rot, bevel=bevel, seg=seg, smooth=False)
    return ob


# ---------------------------------------------------------------- materials
def _single_sided(mat):
    mat.use_backface_culling = True
    return mat


def plaster_wall(name, base_rgb, rough=0.88):
    """Matte painted drywall with very fine roller-paint micro-variation and subtle bump."""
    col_a = srgb(*base_rgb)
    col_b = srgb(*(max(0.0, c - 0.012) for c in base_rgb))
    m = K.plain(name, col_a, rough=rough)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 38.0
    nz.inputs["Detail"].default_value = 5.0
    nz.inputs["Roughness"].default_value = 0.65
    nt.links.new(vec, nz.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.25
    ramp.color_ramp.elements[0].color = col_b
    ramp.color_ramp.elements[1].position = 0.75
    ramp.color_ramp.elements[1].color = col_a
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    K._bump(nt, b, nz.outputs["Fac"], 0.015)
    return _single_sided(m)


def vinyl_floor(name):
    """Light warm-grey commercial sheet vinyl with fine mineral speckle and subtle 2 m seams."""
    m = K.plain(name, srgb(0.56, 0.55, 0.52), rough=0.36)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    # Fine multi-scale mineral speckle (millimetre/centimetre scale, no large cloudy patches)
    nz_micro = nt.nodes.new("ShaderNodeTexNoise")
    nz_micro.inputs["Scale"].default_value = 180.0
    nz_micro.inputs["Detail"].default_value = 6.0
    nz_micro.inputs["Roughness"].default_value = 0.72
    nt.links.new(vec, nz_micro.inputs["Vector"])

    ramp_micro = nt.nodes.new("ShaderNodeValToRGB")
    ramp_micro.color_ramp.elements[0].position = 0.34
    ramp_micro.color_ramp.elements[0].color = srgb(0.50, 0.49, 0.46)
    ramp_micro.color_ramp.elements[1].position = 0.68
    ramp_micro.color_ramp.elements[1].color = srgb(0.61, 0.60, 0.57)
    nt.links.new(nz_micro.outputs["Fac"], ramp_micro.inputs["Fac"])

    # Subtle 2 m welded sheet vinyl seam lines
    br = nt.nodes.new("ShaderNodeTexBrick")
    br.offset = 0.0
    br.inputs["Color1"].default_value = (1.0, 1.0, 1.0, 1.0)
    br.inputs["Color2"].default_value = (0.985, 0.985, 0.985, 1.0)
    br.inputs["Mortar"].default_value = srgb(0.42, 0.41, 0.39)
    br.inputs["Scale"].default_value = 1.0
    br.inputs["Mortar Size"].default_value = 0.002
    br.inputs["Brick Width"].default_value = 2.0
    br.inputs["Row Height"].default_value = 7.0
    nt.links.new(vec, br.inputs["Vector"])

    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.50
    nt.links.new(ramp_micro.outputs["Color"], mix.inputs["A"])
    nt.links.new(br.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    K._bump(nt, b, nz_micro.outputs["Fac"], 0.015)
    return _single_sided(m)


def vertical_wood(name, light, dark, scale=12.0, rough=0.40):
    """Vertical wood veneer grain along Z (for doors)."""
    m = K.plain(name, light, rough=rough)
    nt, b = K._bsdf(m)
    wv = nt.nodes.new("ShaderNodeTexWave")
    wv.bands_direction = "Y"
    wv.inputs["Scale"].default_value = 1.6
    wv.inputs["Distortion"].default_value = 5.2
    wv.inputs["Detail"].default_value = 6.0
    vec = K._coords(nt, scale)
    vec.node.inputs["Scale"].default_value = (scale, scale, scale * 0.06)
    nt.links.new(vec, wv.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = dark
    ramp.color_ramp.elements[1].color = light
    nt.links.new(wv.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    K._bump(nt, b, wv.outputs["Fac"], 0.020)
    return _single_sided(m)


def acoustic_tile(name):
    """Fine stippled mineral-fiber ceiling tile material."""
    m = K.plain(name, srgb(0.92, 0.92, 0.90), rough=0.90)
    nt, b = K._bsdf(m)
    vec = K._coords(nt, 1.0)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 95.0
    nz.inputs["Detail"].default_value = 6.0
    nt.links.new(vec, nz.inputs["Vector"])
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.28
    ramp.color_ramp.elements[0].color = srgb(0.87, 0.87, 0.85)
    ramp.color_ramp.elements[1].position = 0.68
    ramp.color_ramp.elements[1].color = srgb(0.94, 0.94, 0.92)
    nt.links.new(nz.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    K._bump(nt, b, nz.outputs["Fac"], 0.04)
    return _single_sided(m)


def sky_gradient_pixels(w=256, h=256):
    """Soft, calm daylight gradient (pale warm horizon -> gentle sky blue)."""
    px = np.zeros((h, w, 3), dtype=np.float32)
    v = np.linspace(0.0, 1.0, h)[:, None]
    horizon = np.array([0.94, 0.96, 0.98]) ** 2.2
    zenith = np.array([0.56, 0.76, 0.94]) ** 2.2
    grad = horizon * (1.0 - v ** 0.72) + zenith * (v ** 0.72)
    px[:] = grad[:, None, :]
    return px


def setup_materials():
    M.update({
        "floor_vinyl": vinyl_floor("VinylFloor"),
        "wall_offwhite": plaster_wall("WallOffWhite", (0.89, 0.88, 0.84), rough=0.88),
        "wall_teal": plaster_wall("WallTeal", (0.22, 0.39, 0.41), rough=0.86),
        "skirt": _single_sided(K.plain("Skirting", srgb(0.95, 0.94, 0.92), rough=0.40)),
        "ceil_grid": _single_sided(K.plain("CeilingGrid", srgb(0.93, 0.93, 0.92), rough=0.38)),
        "ceil_tile": acoustic_tile("CeilingTile"),
        "ceil_slab": _single_sided(K.plain("CeilingSlab", srgb(0.85, 0.85, 0.84), rough=0.90)),
        "led_panel": _single_sided(K.plain("EmitCeilingLED", srgb(1.0, 0.985, 0.96), rough=0.35, emit=6.5)),
        "led_frame": _single_sided(K.plain("LEDFrame", srgb(0.93, 0.93, 0.92), rough=0.35)),
        "win_frame": _single_sided(K.plain("WindowFrame", srgb(0.94, 0.94, 0.93), rough=0.32)),
        "win_gasket": _single_sided(K.plain("WindowGasket", srgb(0.18, 0.19, 0.20), rough=0.60)),
        "win_sill": _single_sided(K.plain("WindowSill", srgb(0.93, 0.92, 0.89), rough=0.32)),
        "door_leaf": vertical_wood("DoorOak", srgb(0.64, 0.49, 0.34), srgb(0.56, 0.41, 0.27), scale=12.0, rough=0.40),
        "door_frame": _single_sided(K.plain("DoorFrame", srgb(0.86, 0.86, 0.84), rough=0.36)),
        "metal_handle": _single_sided(K.plain("BrushedSteel", srgb(0.58, 0.59, 0.61), rough=0.28, metal=0.88)),
        "plastic_elec": _single_sided(K.plain("ElectricalWhite", srgb(0.95, 0.95, 0.93), rough=0.32)),
        "elec_bezel": _single_sided(K.plain("ElectricalBezel", srgb(0.76, 0.76, 0.74), rough=0.45)),
        "elec_dark": _single_sided(K.plain("ElectricalDark", srgb(0.12, 0.12, 0.13), rough=0.65)),
    })
    sky_mat = D.image_material("EmitDaylightSky", sky_gradient_pixels(), emit=2.1)
    M["sky_grad"] = _single_sided(sky_mat)


# ---------------------------------------------------------------- geometry builders
def _wall_spans(name, axis, coord, span, openings, mat, parent):
    """Create one manifold, closed wall solid with rectangular cutouts and zero internal faces."""
    a0, a1 = span
    u_pts = sorted({a0, a1, *(o[0] for o in openings), *(o[1] for o in openings)})
    z_pts = sorted({0.0, ROOM_H, *(o[2] for o in openings), *(o[3] for o in openings)})
    nu, nz = len(u_pts) - 1, len(z_pts) - 1

    def is_open(iu, iz):
        um = 0.5 * (u_pts[iu] + u_pts[iu + 1])
        zm = 0.5 * (z_pts[iz] + z_pts[iz + 1])
        return any(o0 < um < o1 and z0 < zm < z1 for o0, o1, z0, z1 in openings)

    filled = [[not is_open(iu, iz) for iz in range(nz)] for iu in range(nu)]
    half_t = WALL_T / 2
    c0, c1 = coord - half_t, coord + half_t

    bm = bmesh.new()
    verts = {}

    def v(iu, iz, side):
        key = (iu, iz, side)
        if key not in verts:
            u, z, c = u_pts[iu], z_pts[iz], (c0 if side == 0 else c1)
            verts[key] = bm.verts.new((u, c, z) if axis == "x" else (c, u, z))
        return verts[key]

    for iu in range(nu):
        for iz in range(nz):
            if not filled[iu][iz]:
                continue
            # Side 0 (c0) and Side 1 (c1) faces
            bm.faces.new((v(iu, iz, 0), v(iu + 1, iz, 0), v(iu + 1, iz + 1, 0), v(iu, iz + 1, 0)))
            bm.faces.new((v(iu, iz, 1), v(iu, iz + 1, 1), v(iu + 1, iz + 1, 1), v(iu + 1, iz, 1)))
            # Perimeter / cutout reveal faces
            if iu == 0 or not filled[iu - 1][iz]:
                bm.faces.new((v(iu, iz, 0), v(iu, iz + 1, 0), v(iu, iz + 1, 1), v(iu, iz, 1)))
            if iu == nu - 1 or not filled[iu + 1][iz]:
                bm.faces.new((v(iu + 1, iz, 0), v(iu + 1, iz, 1), v(iu + 1, iz + 1, 1), v(iu + 1, iz + 1, 0)))
            if iz == 0 or not filled[iu][iz - 1]:
                bm.faces.new((v(iu, iz, 0), v(iu, iz, 1), v(iu + 1, iz, 1), v(iu + 1, iz, 0)))
            if iz == nz - 1 or not filled[iu][iz + 1]:
                bm.faces.new((v(iu, iz + 1, 0), v(iu + 1, iz + 1, 0), v(iu + 1, iz + 1, 1), v(iu, iz + 1, 1)))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    finish(name, bm, mat, parent=parent, smooth=False)


def build_floor():
    g = group("Floor")
    flat_box("Floor_slab", (ROOM_W + 2 * WALL_T, ROOM_D + 2 * WALL_T, SLAB_T),
             (0.0, 0.0, -SLAB_T / 2), M["floor_vinyl"], g)


def build_walls():
    g = group("Walls")
    _wall_spans("WallBack", "x", Y1 + WALL_T / 2, (X0 - WALL_T, X1 + WALL_T), WINDOWS, M["wall_offwhite"], g)
    _wall_spans("WallFront", "x", Y0 - WALL_T / 2, (X0 - WALL_T, X1 + WALL_T), [], M["wall_offwhite"], g)
    _wall_spans("WallLeft", "y", X0 - WALL_T / 2, (Y0, Y1), [(DOOR_Y[0], DOOR_Y[1], 0.0, DOOR_H)], M["wall_offwhite"], g)
    _wall_spans("WallRight", "y", X1 + WALL_T / 2, (Y0, Y1), [], M["wall_teal"], g)


def build_skirting():
    g = group("Skirting")
    sk_h, sk_d = 0.09, 0.016
    flat_box("Skirt_back", (ROOM_W, sk_d, sk_h), (0.0, Y1 - sk_d / 2, sk_h / 2), M["skirt"], g, bevel=0.002)
    flat_box("Skirt_front", (ROOM_W, sk_d, sk_h), (0.0, Y0 + sk_d / 2, sk_h / 2), M["skirt"], g, bevel=0.002)
    flat_box("Skirt_right", (sk_d, ROOM_D, sk_h), (X1 - sk_d / 2, 0.0, sk_h / 2), M["skirt"], g, bevel=0.002)
    d0, d1 = DOOR_Y[0] - 0.055, DOOR_Y[1] + 0.055
    for tag, a, b in [("a", Y0, d0), ("b", d1, Y1)]:
        if b - a > 0.02:
            flat_box(f"Skirt_left_{tag}", (sk_d, b - a, sk_h), (X0 + sk_d / 2, (a + b) / 2, sk_h / 2), M["skirt"], g, bevel=0.002)


def build_ceiling():
    g = group("Ceiling")
    flat_box("Ceiling_backing", (ROOM_W + 2 * WALL_T, ROOM_D + 2 * WALL_T, SLAB_T),
             (0.0, 0.0, ROOM_H + 0.025 + SLAB_T / 2), M["ceil_slab"], g)

    x_edges = [X0 + i * 0.60 for i in range(16)]
    y_edges = [Y0] + [-3.0 + j * 0.60 for j in range(11)] + [Y1]
    led_cells = {(2, 3), (7, 3), (12, 3), (2, 8), (7, 8), (12, 8)}

    # T-bar grid (24 mm wide flange, bottom at z = 2.990)
    bm_grid = bmesh.new()
    bar_w, bar_h = 0.024, 0.030
    bar_zc = ROOM_H - 0.010 + bar_h / 2
    for xe in x_edges:
        cx = max(X0 + bar_w / 2, min(X1 - bar_w / 2, xe))
        w = bar_w if (X0 < xe < X1) else bar_w * 0.9
        bmesh.ops.create_cube(bm_grid, size=1.0,
                              matrix=Matrix.Translation((cx, 0.0, bar_zc)) @ Matrix.Diagonal((w, ROOM_D, bar_h, 1.0)))
    for ye in y_edges:
        cy = max(Y0 + bar_w / 2, min(Y1 - bar_w / 2, ye))
        w = bar_w if (Y0 < ye < Y1) else bar_w * 0.9
        bmesh.ops.create_cube(bm_grid, size=1.0,
                              matrix=Matrix.Translation((0.0, cy, bar_zc)) @ Matrix.Diagonal((ROOM_W, w, bar_h, 1.0)))
    bmesh.ops.recalc_face_normals(bm_grid, faces=bm_grid.faces)
    finish("Ceiling_grid", bm_grid, M["ceil_grid"], parent=g, smooth=False)

    # Acoustic tiles (bottom face at z = 3.000)
    bm_tiles = bmesh.new()
    tile_h, tile_zc, gap = 0.020, ROOM_H + 0.010, 0.018
    for ix in range(len(x_edges) - 1):
        for iy in range(len(y_edges) - 1):
            if (ix, iy) in led_cells:
                continue
            xa, xb = x_edges[ix], x_edges[ix + 1]
            ya, yb = y_edges[iy], y_edges[iy + 1]
            bmesh.ops.create_cube(bm_tiles, size=1.0,
                                  matrix=Matrix.Translation(((xa + xb) / 2, (ya + yb) / 2, tile_zc))
                                  @ Matrix.Diagonal(((xb - xa) - gap, (yb - ya) - gap, tile_h, 1.0)))
    bmesh.ops.recalc_face_normals(bm_tiles, faces=bm_tiles.faces)
    finish("Ceiling_tiles", bm_tiles, M["ceil_tile"], parent=g, bevel=0.002, smooth=False)

    # Six flat 60x60 cm LED panels
    for k, (ix, iy) in enumerate(sorted(led_cells)):
        cx = (x_edges[ix] + x_edges[ix + 1]) / 2
        cy = (y_edges[iy] + y_edges[iy + 1]) / 2
        fr_w, diff_w = 0.585, 0.535
        rim = (fr_w - diff_w) / 2
        off = diff_w / 2 + rim / 2
        for tag, sz, loc in [
            ("n", (fr_w, rim, 0.022), (cx, cy + off, ROOM_H + 0.005)),
            ("s", (fr_w, rim, 0.022), (cx, cy - off, ROOM_H + 0.005)),
            ("e", (rim, diff_w, 0.022), (cx + off, cy, ROOM_H + 0.005)),
            ("w", (rim, diff_w, 0.022), (cx - off, cy, ROOM_H + 0.005)),
        ]:
            flat_box(f"Ceiling_LED_frame{k}_{tag}", sz, loc, M["led_frame"], g, bevel=0.002)
        flat_box(f"Ceiling_LED_back{k}", (fr_w, fr_w, 0.015), (cx, cy, ROOM_H + 0.015), M["led_frame"], g)
        flat_box(f"CeilingLED_{k}", (diff_w, diff_w, 0.010), (cx, cy, ROOM_H - 0.001), M["led_panel"])


def build_windows():
    g = group("Windows")
    # Frame spans almost the full outer half of the 18 cm wall (y = Y1 + 0.04 .. Y1 + 0.18),
    # and the sky panel sits immediately at y = Y1 + 0.182 so oblique angles never see dark reveals.
    wy = Y1 + 0.115
    fd = 0.13
    fw = 0.058

    for idx, (o0, o1, z0, z1) in enumerate(WINDOWS):
        mid = (o0 + o1) / 2
        ln = o1 - o0
        zc = (z0 + z1) / 2
        hz = z1 - z0

        # Outer uPVC frame + center mullion + transom
        parts = [
            ((ln, fd, fw), (mid, wy, z1 - fw / 2)),
            ((ln, fd, fw), (mid, wy, z0 + fw / 2)),
            ((fw, fd, hz - 2 * fw), (o0 + fw / 2, wy, zc)),
            ((fw, fd, hz - 2 * fw), (o1 - fw / 2, wy, zc)),
            ((0.050, fd, hz - 2 * fw), (mid, wy, zc)),
            ((ln / 2 - fw, fd * 0.85, 0.044), (mid + ln / 4 - fw / 4, wy, z0 + hz * 0.72)),
        ]
        for pi, (sz, loc) in enumerate(parts):
            flat_box(f"Window{idx}_frame_{pi}", sz, loc, M["win_frame"], g, bevel=0.004)

        # Dark EPDM gaskets around the 3 panes
        for gi, (gx0, gx1, gz0, gz1) in enumerate([
            (o0 + fw, mid - 0.025, z0 + fw, z1 - fw),
            (mid + 0.025, o1 - fw, z0 + fw, z0 + hz * 0.72 - 0.022),
            (mid + 0.025, o1 - fw, z0 + hz * 0.72 + 0.022, z1 - fw),
        ]):
            gw, gh = gx1 - gx0, gz1 - gz0
            gxc, gzc = (gx0 + gx1) / 2, (gz0 + gz1) / 2
            gt = 0.009
            for side, sz, loc in [
                ("t", (gw, 0.015, gt), (gxc, wy + 0.02, gz1 - gt / 2)),
                ("b", (gw, 0.015, gt), (gxc, wy + 0.02, gz0 + gt / 2)),
                ("l", (gt, 0.015, gh), (gx0 + gt / 2, wy + 0.02, gzc)),
                ("r", (gt, 0.015, gh), (gx1 - gt / 2, wy + 0.02, gzc)),
            ]:
                flat_box(f"Window{idx}_gasket{gi}_{side}", sz, loc, M["win_gasket"], g)

        # Window handle on the mullion
        flat_box(f"Window{idx}_hplate", (0.024, 0.014, 0.068), (mid - 0.046, wy - fd / 2 - 0.005, zc - 0.05),
                 M["win_frame"], g, bevel=0.003)
        flat_box(f"Window{idx}_handle", (0.018, 0.032, 0.105), (mid - 0.046, wy - fd / 2 - 0.022, zc - 0.092),
                 M["metal_handle"], g, bevel=0.003)

        # Interior windowsill projecting 3.5 cm into the room
        flat_box(f"Window{idx}_sill", (ln + 0.08, WALL_T + 0.05, 0.028),
                 (mid, Y1 + WALL_T / 2 - 0.025, z0 - 0.014), M["win_sill"], g, bevel=0.004)

        # Solid exterior backing behind the sky panel so nothing sees through from outside
        sb = flat_box(f"Window{idx}_skyback", (ln + 0.50, 0.06, hz + 0.50),
                      (mid, Y1 + WALL_T + 0.045, zc), M["wall_offwhite"], g)
        sb.visible_shadow = False

        # Wide soft sky gradient panel placed cleanly flush behind the outer wall plane
        sp = D.plane_uv(f"WindowSky_{idx}", ln + 0.40, hz + 0.40, (mid, Y1 + WALL_T + 0.003, zc), M["sky_grad"])
        sp.visible_shadow = False


def build_door():
    g = group("Door")
    y0, y1 = DOOR_Y
    yc = (y0 + y1) / 2
    dw = y1 - y0
    wx = X0 - WALL_T / 2

    jw = 0.045
    jd = WALL_T + 0.024
    flat_box("Door_jamb_a", (jd, jw, DOOR_H), (wx, y0 + jw / 2, DOOR_H / 2), M["door_frame"], g, bevel=0.003)
    flat_box("Door_jamb_b", (jd, jw, DOOR_H), (wx, y1 - jw / 2, DOOR_H / 2), M["door_frame"], g, bevel=0.003)
    flat_box("Door_head", (jd, dw, jw), (wx, yc, DOOR_H - jw / 2), M["door_frame"], g, bevel=0.003)

    cw, ct = 0.062, 0.016
    cx = X0 + ct / 2
    flat_box("Door_trim_a", (ct, cw, DOOR_H + cw), (cx, y0 - cw / 2 + 0.01, (DOOR_H + cw) / 2), M["door_frame"], g, bevel=0.003)
    flat_box("Door_trim_b", (ct, cw, DOOR_H + cw), (cx, y1 + cw / 2 - 0.01, (DOOR_H + cw) / 2), M["door_frame"], g, bevel=0.003)
    flat_box("Door_trim_top", (ct, dw + 2 * cw - 0.02, cw), (cx, yc, DOOR_H + cw / 2), M["door_frame"], g, bevel=0.003)

    # Closed solid wood door leaf + brushed steel bottom kickplate
    leaf_w = dw - 2 * jw - 0.004
    leaf_h = DOOR_H - jw - 0.006
    leaf_x = X0 - 0.052
    flat_box("Door_leaf", (0.044, leaf_w, leaf_h), (leaf_x, yc, leaf_h / 2 + 0.004), M["door_leaf"], g, bevel=0.002)
    flat_box("Door_kickplate", (0.004, leaf_w - 0.04, 0.18), (leaf_x + 0.023, yc, 0.098), M["metal_handle"], g, bevel=0.001)
    flat_box("Door_threshold", (0.07, leaf_w + 0.02, 0.006), (X0 - 0.035, yc, 0.003), M["metal_handle"], g, bevel=0.002)

    # Lever handle & escutcheon
    hy = y1 - jw - 0.08
    hz = 1.04
    hx = leaf_x + 0.022
    cyl("Door_rosette", 0.026, 0.008, (hx + 0.004, hy, hz), M["metal_handle"], g, rot=(0, math.pi / 2, 0), seg=24, bevel=0.002)
    cyl("Door_keyhole_ros", 0.022, 0.007, (hx + 0.004, hy, hz - 0.085), M["metal_handle"], g, rot=(0, math.pi / 2, 0), seg=24, bevel=0.002)
    cyl("Door_stem", 0.009, 0.045, (hx + 0.026, hy, hz), M["metal_handle"], g, rot=(0, math.pi / 2, 0), seg=16, bevel=0.002)
    cyl("Door_lever", 0.009, 0.125, (hx + 0.046, hy - 0.052, hz), M["metal_handle"], g, rot=(math.pi / 2, 0, 0), seg=16, bevel=0.003)
    for hh in (0.35, 1.75):
        cyl(f"Door_hinge_{hh:.1f}", 0.008, 0.085, (leaf_x + 0.024, y0 + jw + 0.004, hh), M["metal_handle"], g, seg=14, bevel=0.002)


def build_electrical():
    """Twin power outlets and a double-rocker light switch beside the door."""
    og = group("Outlets")
    outlet_locs = [
        ("back", (0.0, Y1, 0.35), (0, 0, 0)),
        ("teal", (X1, -1.2, 0.35), (0, 0, -math.pi / 2)),
        ("front", (1.6, Y0, 0.35), (0, 0, math.pi)),
    ]
    for tag, (ox, oy, oz), rot in outlet_locs:
        sub = bpy.data.objects.new(f"Outlet_{tag}", None)
        sub.location = (ox, oy, oz)
        sub.rotation_euler = rot
        link(sub, og)
        flat_box(f"Outlet_{tag}_bezel", (0.162, 0.006, 0.090), (0, -0.003, 0), M["elec_bezel"], sub, bevel=0.002)
        flat_box(f"Outlet_{tag}_face", (0.154, 0.012, 0.082), (0, -0.007, 0), M["plastic_elec"], sub, bevel=0.003)
        for sx in (-0.036, 0.036):
            cyl(f"Outlet_{tag}_rim_{sx:.2f}", 0.023, 0.004, (sx, -0.013, 0), M["plastic_elec"], sub,
                rot=(math.pi / 2, 0, 0), seg=24, bevel=0.001)
            cyl(f"Outlet_{tag}_well_{sx:.2f}", 0.018, 0.003, (sx, -0.015, 0), M["elec_dark"], sub,
                rot=(math.pi / 2, 0, 0), seg=24, bevel=0)

    sg = group("LightSwitch")
    sx, sy, sz = X0, DOOR_Y[1] + 0.18, 1.15
    flat_box("Switch_bezel", (0.006, 0.092, 0.092), (sx + 0.003, sy, sz), M["elec_bezel"], sg, bevel=0.002)
    flat_box("Switch_face", (0.012, 0.084, 0.084), (sx + 0.008, sy, sz), M["plastic_elec"], sg, bevel=0.003)
    for dy in (-0.014, 0.014):
        flat_box(f"Switch_rocker_{dy:.2f}", (0.009, 0.024, 0.050), (sx + 0.015, sy + dy, sz), M["plastic_elec"], sg,
                 rot=(0, math.radians(-6), 0), bevel=0.002)


# ---------------------------------------------------------------- lighting & cameras
def setup_lighting():
    world = bpy.data.worlds.new("World")
    bpy.context.scene.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.88, 0.92, 0.97)
    bg.inputs["Strength"].default_value = 0.25

    # Soft daylight area lights entering from the 3 window bays
    for i, (o0, o1, z0, z1) in enumerate(WINDOWS):
        a = bpy.data.lights.new(f"WindowLight_{i}", "AREA")
        a.shape = "RECTANGLE"
        a.size = (o1 - o0) * 0.9
        a.size_y = (z1 - z0) * 0.85
        a.energy = 135.0
        a.color = (0.97, 0.99, 1.0)
        ao = link(bpy.data.objects.new(f"WindowLight_{i}", a))
        ao.location = ((o0 + o1) / 2, Y1 - 0.04, (z0 + z1) / 2)
        look_at(ao, ((o0 + o1) / 2, -0.5, 0.85))

    # Crisp soft morning sun angling across the floor and teal wall
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 3.4
    sun.color = (1.0, 0.95, 0.88)
    sun.angle = math.radians(5.0)
    so = link(bpy.data.objects.new("Sun", sun))
    so.location = (-2.2, 6.0, 4.2)
    look_at(so, (1.4, -0.8, 0.0))

    # Six subtle downward fill lights matching the 6 flat ceiling LED panels
    for idx, (lx, ly) in enumerate((x, y) for x in (-3.0, 0.0, 3.0) for y in (-1.5, 1.5)):
        a = bpy.data.lights.new(f"CeilingFill_{idx}", "AREA")
        a.shape = "SQUARE"
        a.size = 0.54
        a.energy = 45.0
        a.color = (1.0, 0.985, 0.96)
        ao = link(bpy.data.objects.new(f"CeilingFill_{idx}", a))
        ao.location = (lx, ly, ROOM_H - 0.03)
        look_at(ao, (lx, ly, 0.0))


def make_camera(name, eye, target, fov_deg=OVERVIEW_FOV_DEG):
    cam = bpy.data.cameras.new(name)
    cam.sensor_fit = "VERTICAL"
    cam.angle = math.radians(fov_deg)
    cam.clip_start = 0.05
    cam.clip_end = 100.0
    co = link(bpy.data.objects.new(name, cam))
    co.location = eye
    look_at(co, target)
    return co


def configure_render(engine="BLENDER_EEVEE", width=1280, height=800, samples=48):
    sc = bpy.context.scene
    sc.render.engine = engine
    sc.render.resolution_x = width
    sc.render.resolution_y = height
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = "AgX"
    sc.view_settings.look = "None"
    sc.view_settings.exposure = -0.35
    if engine == "CYCLES":
        try:
            bpy.ops.preferences.addon_enable(module="cycles")
        except Exception:
            pass
        prefs = bpy.context.preferences.addons["cycles"].preferences
        sc.cycles.device = "CPU"
        for kind in ("OPTIX", "CUDA"):
            try:
                prefs.compute_device_type = kind
                prefs.get_devices()
                gpus = [d for d in prefs.devices if d.type == kind]
                if gpus:
                    for d in prefs.devices:
                        d.use = d.type == kind
                    sc.cycles.device = "GPU"
                    break
            except Exception:
                continue
        sc.cycles.samples = samples
        sc.cycles.use_denoising = True
        sc.cycles.max_bounces = 8
        sc.cycles.diffuse_bounces = 4
        sc.cycles.glossy_bounces = 4
    else:
        sc.eevee.taa_render_samples = samples
        for attr, val in [("use_raytracing", True), ("use_shadows", True)]:
            if hasattr(sc.eevee, attr):
                setattr(sc.eevee, attr, val)


def render_view(cam_obj, path, fmt="PNG"):
    sc = bpy.context.scene
    sc.camera = cam_obj
    sc.render.image_settings.file_format = fmt
    if fmt == "JPEG":
        sc.render.image_settings.quality = 92
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    setup_materials()
    build_floor()
    build_walls()
    build_skirting()
    build_ceiling()
    build_windows()
    build_door()
    build_electrical()
    setup_lighting()

    overview_cam = make_camera("OverviewCamera", OVERVIEW_EYE, OVERVIEW_TARGET, OVERVIEW_FOV_DEG)
    bpy.context.scene.camera = overview_cam

    K.stats()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "scene.blend"))

    if THUMB_PATH:
        configure_render("CYCLES", 1600, 1000, samples=96)
        render_view(overview_cam, THUMB_PATH, fmt="JPEG")
        print("THUMBNAIL", THUMB_PATH)
        return

    if USE_CYCLES:
        configure_render("CYCLES", 1120, 700, samples=48)
    else:
        configure_render("BLENDER_EEVEE", 1280, 800, samples=48)
    render_view(overview_cam, os.path.join(OUT, "shot_overview.png"))

    if DO_CORNERS:
        corners = [
            ("corner_ne", (3.85, 2.85, 1.60), (-2.20, -1.80, 1.15)),
            ("corner_nw", (-3.85, 2.85, 1.60), (2.20, -1.80, 1.15)),
            ("corner_se", (3.85, -2.85, 1.60), (-1.80, 1.80, 1.25)),
        ]
        for label, eye, tgt in corners:
            c = make_camera(f"Cam_{label}", eye, tgt, OVERVIEW_FOV_DEG)
            render_view(c, os.path.join(OUT, f"shot_{label}.png"))
    print("DONE", OUT)


if __name__ == "__main__":
    main()
