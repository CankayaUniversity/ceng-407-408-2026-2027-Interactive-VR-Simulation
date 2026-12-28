"""Single-object runner for Dryrun: Claude Code writes model.py, this module builds it and renders four check views.

A script written for this runner looks like this (Blender coordinates: x right, y away, z up, metres):

    from atelier_model import K, D, M, box, cyl, group, srgb, make

    def build():
        root = group("Bin")
        ...
        return root

    make(build)

Run:  blender -b --python model.py -- <workdir>
Empties the scene, calls `build()`, checks bounds/budget and prints STATS + WARNING lines, saves
`<workdir>/model.blend` with ONLY the thing in it (no lights, cameras or ground), then adds a neutral
studio and renders four 640x480 views (front, three-quarter, side, back) to `<workdir>/stages/view_*.png`.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

_ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
WORKDIR = os.path.abspath(_ARGS[0]) if _ARGS else os.getcwd()

import living_room as K  # noqa: E402  (resets the scene and creates the shared materials)
import bedroom_detail as D  # noqa: E402
from living_room import M, box, cyl, group, look_at, srgb  # noqa: E402,F401

_VIEWS = [
    ("front", (0.0, -1.0, 0.08)),
    ("3q", (-0.75, -0.85, 0.45)),
    ("side", (1.0, 0.0, 0.08)),
    ("back", (0.0, 1.0, 0.08)),
]


def _clear_objects():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)


def _measure(root):
    scene = bpy.context.scene
    meshes = [ob for ob in scene.objects if ob.type == "MESH"]
    if not meshes:
        raise SystemExit("make(build): build() created no mesh objects")
    under = {ob for ob in ([root] + list(root.children_recursive)) if ob.type == "MESH"}
    loose = [ob for ob in meshes if ob not in under]

    dg = bpy.context.evaluated_depsgraph_get()
    tris = 0
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    used_mats = set()
    for ob in meshes:
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        tris += len(me.loop_triangles)
        mw = ob.matrix_world
        for v in me.vertices:
            p = mw @ v.co
            lo.x = min(lo.x, p.x)
            lo.y = min(lo.y, p.y)
            lo.z = min(lo.z, p.z)
            hi.x = max(hi.x, p.x)
            hi.y = max(hi.y, p.y)
            hi.z = max(hi.z, p.z)
        ev.to_mesh_clear()
        for slot in ob.material_slots:
            if slot.material is not None:
                used_mats.add(slot.material)
    if lo.x > hi.x:
        raise SystemExit("make(build): all meshes have zero vertices")
    return meshes, loose, tris, len(used_mats), lo, hi


def _report_stats(meshes, loose, tris, mat_count, lo, hi, root):
    size = hi - lo
    centre = (lo + hi) / 2
    print(f"STATS objects={len(meshes)} triangles={tris} materials={mat_count} "
          f"size={size.x:.4f}x{size.y:.4f}x{size.z:.4f} m", flush=True)
    if tris > 60_000:
        print(f"WARNING too many triangles: {tris} (limit 60,000)", flush=True)
    if mat_count > 12:
        print(f"WARNING too many materials: {mat_count} (limit 12)", flush=True)
    max_side = max(size.x, size.y, size.z)
    if max_side > 8.0 or max_side < 0.02:
        print(f"WARNING largest side {max_side:.4f} m outside 0.02-8 m", flush=True)
    # A wall thing has its back on y=0 and hangs above the floor; standing things sit on z=0 centred on x=0, y=0.
    is_wall = abs(hi.y) <= 0.02 and lo.y < -0.02
    if not is_wall and abs(lo.z) > 0.01:
        print(f"WARNING lowest point at z={lo.z:.4f} m (expected z=0 for a standing thing)", flush=True)
    if abs(centre.x) > 0.05:
        print(f"WARNING centre x={centre.x:.4f} m (expected 0)", flush=True)
    if not is_wall and abs(centre.y) > 0.05:
        print(f"WARNING centre y={centre.y:.4f} m (expected 0 for a standing thing)", flush=True)
    if loose:
        names = ", ".join(o.name for o in loose[:5])
        print(f"WARNING {len(loose)} mesh object(s) not under root {root.name}: {names}", flush=True)


def _frame_distance(lo, hi, view_dir, lens=50.0, sensor_w=36.0, aspect=640 / 480, fill=0.78):
    centre = (lo + hi) / 2
    vdir = Vector(view_dir).normalized()
    fwd = -vdir
    right = fwd.cross(Vector((0.0, 0.0, 1.0))).normalized()
    up = right.cross(fwd).normalized()
    tan_hx = (sensor_w / 2.0) / lens
    tan_hy = tan_hx / aspect
    corners = [Vector((x, y, z)) for x in (lo.x, hi.x) for y in (lo.y, hi.y) for z in (lo.z, hi.z)]
    dist = 0.05
    for c in corners:
        rel = c - centre
        rx = abs(rel.dot(right))
        ry = abs(rel.dot(up))
        rz = rel.dot(vdir)
        dist = max(dist, rz + rx / (tan_hx * fill), rz + ry / (tan_hy * fill))
    return dist


def _add_studio(lo, hi, max_d):
    scene = bpy.context.scene
    centre = (lo + hi) / 2
    ground_z = min(0.0, lo.z) - 0.0005

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = srgb(0.76, 0.77, 0.79)
    bg.inputs["Strength"].default_value = 0.55

    g_mat = K.plain("StudioGround", srgb(0.68, 0.69, 0.71), rough=0.9)
    b_mat = K.plain("StudioBackdrop", srgb(0.74, 0.75, 0.77), rough=0.95)

    # Wide disc ground and surrounding backdrop cylinder outside every camera radius so no view is blocked.
    r = max(6.0, max_d * 6.0)
    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, radius=r, segments=48)
    me_g = bpy.data.meshes.new("StudioGround")
    bm.to_mesh(me_g)
    bm.free()
    me_g.materials.append(g_mat)
    ob_g = K.link(bpy.data.objects.new("StudioGround", me_g))
    ob_g.location = (centre.x, centre.y, ground_z)

    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=False, cap_tris=False, segments=48, radius1=r, radius2=r, depth=r * 1.5)
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    me_b = bpy.data.meshes.new("StudioBackdrop")
    bm.to_mesh(me_b)
    bm.free()
    me_b.shade_smooth()
    me_b.materials.append(b_mat)
    ob_b = K.link(bpy.data.objects.new("StudioBackdrop", me_b))
    ob_b.location = (centre.x, centre.y, ground_z + r * 0.75)

    L = max(0.8, max_d * 1.4)
    scale_e = (L / 2.0) ** 2
    for name, offset, size_fac, energy, color in [
        ("StudioKey", (0.7, -0.8, 0.9), 0.9, 150.0, (1.0, 0.98, 0.95)),
        ("StudioFill", (-0.9, -0.5, 0.4), 1.3, 65.0, (0.94, 0.97, 1.0)),
        ("StudioRim", (0.3, 0.9, 0.7), 0.9, 120.0, (0.98, 0.99, 1.0)),
    ]:
        light = bpy.data.lights.new(name, "AREA")
        light.shape = "DISK"
        light.size = L * size_fac
        light.energy = energy * scale_e
        light.color = color
        lo_ob = K.link(bpy.data.objects.new(name, light))
        lo_ob.location = centre + Vector(offset).normalized() * L
        look_at(lo_ob, centre)


def _render_views(lo, hi, distances):
    scene = bpy.context.scene
    centre = (lo + hi) / 2
    max_d = max(distances.values())
    cam = bpy.data.cameras.new("StudioCamera")
    cam.lens, cam.sensor_width = 50.0, 36.0
    cam.clip_start = max(0.005, max_d * 0.01)
    cam.clip_end = max(100.0, max_d * 20.0)
    cam_ob = K.link(bpy.data.objects.new("StudioCamera", cam))
    scene.camera = cam_ob

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 640, 480
    scene.eevee.taa_render_samples = 24
    if hasattr(scene.eevee, "use_raytracing"):
        scene.eevee.use_raytracing = True
    scene.view_settings.view_transform = "AgX"
    scene.render.image_settings.file_format = "PNG"

    stages = os.path.join(WORKDIR, "stages")
    os.makedirs(stages, exist_ok=True)
    for label, vdir in _VIEWS:
        cam_ob.location = centre + Vector(vdir).normalized() * distances[label]
        look_at(cam_ob, centre)
        scene.render.filepath = os.path.join(stages, f"view_{label}.png")
        bpy.ops.render.render(write_still=True)


def make(build):
    """Empty the scene, call build(), validate/save model.blend (only the thing), then render four views."""
    _clear_objects()
    root = build()
    if root is None or not isinstance(root, bpy.types.Object) or root.name not in bpy.context.scene.objects:
        raise SystemExit("make(build): build() must return the root object (e.g. group(...))")
    for ob in list(bpy.context.scene.objects):
        if ob.type in ("LIGHT", "CAMERA"):
            bpy.data.objects.remove(ob, do_unlink=True)

    meshes, loose, tris, mat_count, lo, hi = _measure(root)
    _report_stats(meshes, loose, tris, mat_count, lo, hi, root)
    os.makedirs(WORKDIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORKDIR, "model.blend"))

    distances = {label: _frame_distance(lo, hi, vdir) for label, vdir in _VIEWS}
    _add_studio(lo, hi, max(distances.values()))
    _render_views(lo, hi, distances)
    print(f"ATELIER rendered model views to {os.path.join(WORKDIR, 'stages')}", flush=True)
