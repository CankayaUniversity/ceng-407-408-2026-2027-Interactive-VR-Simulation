"""Bake a procedural Blender scene into a Studio-ready GLB.

blender -b <scene.blend> --python bake.py -- <out.glb> [--one] [--no-ao]

Every top-level group (a furniture empty with its children, or the loose room
shell) becomes one mesh with one material: base colour x ambient occlusion and
a tangent-space normal map, all baked with Cycles onto a fresh UV atlas.
Emissive parts (window daylight, lampshade) stay separate with their own
constant material, because glTF carries emission without a texture.
Parts whose names end in _plate/_slot/_scale/_boot/_bushing become root nodes of their own, and
<Gauge>_needle<n>/_symbol/_card stay child nodes of their gauge, so Studio can move them by name.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bake_parts import role  # noqa: E402

_ARGS = sys.argv[sys.argv.index("--") + 1:]
OUT_GLB = _ARGS[0]
ONE = "--one" in _ARGS[1:]
TEX_DIR = os.path.join(os.path.dirname(OUT_GLB), "textures")
os.makedirs(TEX_DIR, exist_ok=True)
PX_PER_M = 380
ONE_PX_PER_M = 1800
MAX_SIDE = 2048           # per object; 4096 maps cost minutes of AO baking and tens of MB in the GLB
TEXEL_BUDGET = 28_000_000  # colour pixels for the whole scene (about 7 maps of 2048 x 2048); big scenes scale down
AO_SAMPLES = 24
EMISSIVE = {"Daylight", "Lampshade"}
AO_STRENGTH = 0.0 if "--no-ao" in _ARGS[1:] else 0.85  # training_room.py bakes real light afterwards

scene = bpy.context.scene


def use_gpu():
    try:
        bpy.ops.preferences.addon_enable(module="cycles")
    except Exception:
        pass
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            gpus = [d for d in prefs.devices if d.type == kind]
            if gpus:
                for d in prefs.devices:
                    d.use = d.type == kind
                scene.cycles.device = "GPU"
                print("BAKE device", kind, gpus[0].name)
                return
        except Exception:
            continue
    scene.cycles.device = "CPU"
    print("BAKE device CPU")


def root_of(ob):
    while ob.parent is not None:
        ob = ob.parent
    return ob


def is_emissive(ob):
    return any(s.material and (s.material.name.split(".")[0] in EMISSIVE or s.material.name.startswith("Emit"))
               for s in ob.material_slots)


def is_volume_only(ob):
    """Fog / dust boxes: their material feeds only the Volume output. glTF has no volumes, and a baked opaque box
    would cover the scene (and z-fight with the floor), so such objects stay in Blender renders only."""
    mats = [s.material for s in ob.material_slots if s.material and s.material.use_nodes]
    if not mats:
        return False
    for m in mats:
        out = next((n for n in m.node_tree.nodes if n.type == "OUTPUT_MATERIAL"), None)
        if out is None or out.inputs["Surface"].is_linked or not out.inputs["Volume"].is_linked:
            return False
    return True


def merged(name, objs, frame):
    """One mesh from many evaluated objects, in the frame's local space, materials remapped."""
    dg = bpy.context.evaluated_depsgraph_get()
    inv = frame.inverted()
    bm = bmesh.new()
    mats = []
    for ob in objs:
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        me.transform(inv @ ob.matrix_world)
        remap = []
        for slot in ob.material_slots:
            if slot.material not in mats:
                mats.append(slot.material)
            remap.append(mats.index(slot.material))
        n0 = len(bm.faces)
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        for f in bm.faces[n0:]:
            f.material_index = remap[f.material_index] if remap else 0
        ev.to_mesh_clear()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m.copy())  # private copies so each bake target owns its image node
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(35))
    ob = bpy.data.objects.new(name, me)
    ob.matrix_world = frame
    return ob


def only(ob):
    for o in bpy.context.view_layer.objects:
        if o is not None:
            o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob


def unwrap(ob):
    only(ob)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004)
    bpy.ops.object.mode_set(mode="OBJECT")


def tex_size(ob, px_per_m=PX_PER_M, min_side=256):
    area = sum(p.area for p in ob.data.polygons) * max(ob.scale) ** 2
    side = math.sqrt(area) * px_per_m
    return int(min(MAX_SIDE, max(min_side, 2 ** round(math.log2(max(side, 1))))))


def plan_sizes(objs):
    """Texture side per object: PX_PER_M for normal rooms, lowered step by step until a big scene fits the budget."""
    ppm = ONE_PX_PER_M if ONE else PX_PER_M
    min_side = 512 if ONE else 256
    while True:
        sizes = {ob.name: tex_size(ob, ppm, min_side) for ob in objs}
        total = sum(v * v for v in sizes.values())
        if total <= TEXEL_BUDGET or ppm < 40:
            print(f"BAKE texel plan: {ppm:.0f} px/m, {total / 1e6:.1f} Mpx over {len(objs)} maps")
            return sizes
        ppm *= 0.8


def bake_pass(ob, size, kind, label, colorspace="sRGB"):
    img = bpy.data.images.new(f"{ob.name}_{label}", size, size, alpha=False, float_buffer=False)
    img.colorspace_settings.name = colorspace
    for m in ob.data.materials:
        nt = m.node_tree
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        nt.nodes.active = node
    only(ob)
    if kind == "COLOR":
        scene.cycles.samples = 1
        for m in ob.data.materials:  # a metal has no diffuse colour: baked as it is, chrome and brass come out black
            for n in m.node_tree.nodes:
                if n.type == "BSDF_PRINCIPLED":
                    for link in list(n.inputs["Metallic"].links):
                        m.node_tree.links.remove(link)
                    n.inputs["Metallic"].default_value = 0.0
        bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, margin=8, use_clear=True)
    elif kind == "AO":
        scene.cycles.samples = AO_SAMPLES
        if scene.world is None:  # model.blend saves without a studio world
            scene.world = bpy.data.worlds.new("BakeWorld")
        scene.world.light_settings.distance = 0.45  # contact shadows only; a closed room must not read as fully occluded
        bpy.ops.object.bake(type="AO", margin=8, use_clear=True)
    else:
        scene.cycles.samples = 1
        bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", margin=8, use_clear=True)
    return img


def finalize(ob, color, ao, normal):
    c = np.empty(len(color.pixels), dtype=np.float32)
    a = np.empty(len(ao.pixels), dtype=np.float32)
    color.pixels.foreach_get(c)
    ao.pixels.foreach_get(a)
    c = c.reshape(-1, 4)
    shade = 1.0 - AO_STRENGTH * (1.0 - a.reshape(-1, 4)[:, :1])
    c[:, :3] *= shade
    color.pixels.foreach_set(c.ravel())
    scene.render.image_settings.quality = 90
    for img in (color, normal):
        img.filepath_raw = os.path.join(TEX_DIR, f"{img.name}.jpg")
        img.file_format = "JPEG"
        img.save()
    bpy.data.images.remove(ao)
    m = bpy.data.materials.new(f"{ob.name}_baked")
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.6
    t_col = nt.nodes.new("ShaderNodeTexImage")
    t_col.image = color
    nt.links.new(t_col.outputs["Color"], bsdf.inputs["Base Color"])
    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = normal
    normal.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    old = list(ob.data.materials)
    ob.data.materials.clear()
    ob.data.materials.append(m)
    for p in ob.data.polygons:
        p.material_index = 0
    for mm in old:
        bpy.data.materials.remove(mm)


def main():
    use_gpu()
    groups = {}
    keep = []
    parts = []  # marked parts: each its own mesh in its own local space
    for ob in list(scene.objects):
        if ob.type != "MESH":
            continue
        if is_volume_only(ob):
            print(f"BAKE skip volume-only {ob.name}")
            continue
        if is_emissive(ob):
            keep.append(ob)
            continue
        if ONE:
            groups.setdefault("Model", []).append(ob)
            continue
        if role(ob.name) != "merge":
            parts.append(ob)
            continue
        r = root_of(ob)
        key = r.name if r is not ob else ("Rug" if ob.name == "Rug" else "Room")
        groups.setdefault(key, []).append(ob)

    out = bpy.data.collections.new("Baked")
    scene.collection.children.link(out)
    built = []
    for key, objs in groups.items():
        frame = (bpy.data.objects[key].matrix_world.copy()
                 if not ONE and key in bpy.data.objects and bpy.data.objects[key].type == "EMPTY"
                 else __import__("mathutils").Matrix.Identity(4))
        ob = merged(key, objs, frame)
        out.objects.link(ob)
        built.append(ob)
    attach = []  # (child part, name of the group root it hangs under)
    for src in parts:
        ob = merged(src.name, [src], src.matrix_world.copy())
        out.objects.link(ob)
        built.append(ob)
        if role(src.name) == "child":
            top = root_of(src)
            if top is not src:
                attach.append((ob, top.name))
    dg = bpy.context.evaluated_depsgraph_get()
    for src in keep:
        ev = src.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev)
        cp = bpy.data.objects.new(src.name, me)
        cp.matrix_world = src.matrix_world.copy()
        out.objects.link(cp)

    # drop everything that is not in the baked collection (old meshes, empties, lights, camera)
    for ob in list(scene.objects):
        if ob.users_collection and out not in ob.users_collection:
            bpy.data.objects.remove(ob, do_unlink=True)
    bpy.context.view_layer.update()

    for ob in built:
        ob.name = ob.name.split(".")[0]
        ob.data.name = ob.name
    for ob, top in attach:
        parent = bpy.data.objects.get(top.split(".")[0])
        if parent is not None and parent is not ob and parent.type == "MESH" and parent in built:
            world = ob.matrix_world.copy()
            ob.parent = parent
            ob.matrix_world = world
    sizes = plan_sizes(built)
    for ob in built:
        size = sizes[ob.name]
        unwrap(ob)
        col = bake_pass(ob, size, "COLOR", "color")
        ao = bake_pass(ob, size, "AO", "ao", "Non-Color")
        nrm = bake_pass(ob, max(256, size // 2), "NORMAL", "normal", "Non-Color")  # normals read fine at half size
        finalize(ob, col, ao, nrm)
        print(f"BAKE {ob.name}: {len(ob.data.polygons)} faces, {size}px")

    bpy.ops.wm.save_as_mainfile(filepath=os.path.splitext(OUT_GLB)[0] + "_baked.blend")
    bpy.ops.export_scene.gltf(filepath=OUT_GLB, export_format="GLB", export_apply=True,
                              export_lights=False, export_cameras=False, export_tangents=True,
                              export_image_format="AUTO", export_jpeg_quality=88)
    print("BAKE done", OUT_GLB, os.path.getsize(OUT_GLB))


main()
