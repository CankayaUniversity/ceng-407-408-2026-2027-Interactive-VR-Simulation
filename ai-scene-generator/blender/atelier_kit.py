"""Layer runner for the Atelier mode: Claude Code writes a scene script, this module builds it one layer at a time.

A scene script written for the atelier looks like this (Blender coordinates: x right, y into the scene, z up, metres):

    from atelier_kit import K, D, M, CLAY, box, cyl, group, srgb, paint, look_at, run

    def form(): ...        # 1 geometry only (anything assigned here is shown as clay in the stage shot)
    def colour(): ...      # 2 flat base colours: paint(obj_or_group, K.plain(...))
    def material(): ...    # 3 real surfaces: wood, fabric, metal, patterns
    def light(): ...       # 4 lights and world strength
    def detail(): ...      # 5 small objects, wear, clutter
    def atmosphere(): ...  # 6 sky / background, emissive windows and lamps, mood
    def camera(): ...      # 7 the trainee's camera

    run(form, colour, material, light, detail, atmosphere, camera)

Run:  blender -b --python scene.py -- <workdir> <stage>
Builds layers 1..stage, renders <workdir>/stages/<stage>.png and, at stage 7, saves <workdir>/scene.blend.
Until the script's own light (4) and camera (7) exist, a neutral preview light and an automatic camera are used.
"""
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

_ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if _ARGS:
    WORKDIR = os.path.abspath(_ARGS[0])
else:
    _ROOT = os.path.dirname(HERE)
    if _ROOT not in sys.path:
        sys.path.insert(0, _ROOT)
    import paths  # noqa: E402
    WORKDIR = str(paths.engine_dir("blender") / "atelier")
STAGE = int(_ARGS[1]) if len(_ARGS) > 1 else 7
STAGE_NAMES = ["form", "colour", "material", "light", "detail", "atmosphere", "camera"]

import living_room as K  # noqa: E402  (resets the scene and creates the shared materials)
import bedroom_detail as D  # noqa: E402
from living_room import M, box, cyl, group, look_at, srgb  # noqa: E402,F401

CLAY = K.plain("Clay", srgb(0.78, 0.74, 0.68), rough=0.85)


def meshes_under(target):
    """The mesh objects of a mesh, a group empty (with all its descendants) or an object name."""
    ob = bpy.data.objects[target] if isinstance(target, str) else target
    found = [ob] if ob.type == "MESH" else []
    found += [c for c in ob.children_recursive if c.type == "MESH"]
    return found


def paint(target, material, only=None):
    """Assign `material` to every mesh of `target`. `only` filters by a substring of the mesh name."""
    for ob in meshes_under(target):
        if only and only not in ob.name:
            continue
        if ob.data.materials:
            for i in range(len(ob.data.materials)):
                ob.data.materials[i] = material
        else:
            ob.data.materials.append(material)


def _bounds():
    lo, hi = Vector((1e9, 1e9, 1e9)), Vector((-1e9, -1e9, -1e9))
    for ob in bpy.context.scene.objects:
        if ob.type != "MESH":
            continue
        for corner in ob.bound_box:
            p = ob.matrix_world @ Vector(corner)
            lo, hi = Vector(map(min, lo, p)), Vector(map(max, hi, p))
    if lo.x > hi.x:
        return Vector((-2, -2, 0)), Vector((2, 2, 2.5))
    return lo, hi


def _preview_rig(has_light, has_camera):
    scene = bpy.context.scene
    lo, hi = _bounds()
    centre, size = (lo + hi) / 2, hi - lo
    if not has_light:
        world = bpy.data.worlds.new("PreviewWorld")
        scene.world = world
        bg = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
        bg.inputs["Color"].default_value = (0.8, 0.8, 0.82, 1)
        bg.inputs["Strength"].default_value = 0.9
        for name, power, offset in [("PreviewKey", 2.2, (0.4, -0.6, 1.0)), ("PreviewFill", 0.9, (-0.6, 0.3, 0.8))]:
            sun = bpy.data.lights.new(name, "SUN")
            sun.energy, sun.angle = power, math.radians(20)
            ob = K.link(bpy.data.objects.new(name, sun))
            ob.location = centre + Vector(offset) * 5
            look_at(ob, centre)
    if not has_camera:
        cam = bpy.data.cameras.new("PreviewCamera")
        cam.lens, cam.sensor_width = 16, 36
        ob = K.link(bpy.data.objects.new("PreviewCamera", cam))
        big = max(size.x, size.y)
        if big < 12:  # a room: stand just inside the front wall at eye height
            ob.location = (centre.x, lo.y + min(0.35, size.y * 0.1), min(1.55, lo.z + size.z * 0.6))
            look_at(ob, (centre.x, centre.y + size.y * 0.2, lo.z + size.z * 0.38))
        else:  # a hall, arena or yard: stand inside the near third, raised, looking across (outer walls stay behind)
            ob.location = (centre.x, centre.y - size.y * 0.3, lo.z + max(2.5, size.z * 0.4))
            look_at(ob, (centre.x, centre.y + size.y * 0.15, lo.z + size.z * 0.12))
        scene.camera = ob


def _render(path):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 960, 720
    sc.eevee.taa_render_samples = 24
    if hasattr(sc.eevee, "use_raytracing"):
        sc.eevee.use_raytracing = STAGE >= 4
    sc.view_settings.view_transform = "AgX"
    sc.render.image_settings.file_format = "PNG"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def run(*layers):
    if len(layers) != 7:
        raise SystemExit("run() needs exactly 7 layer functions: form, colour, material, light, detail, atmosphere, camera")
    for n, fn in enumerate(layers[:STAGE], start=1):
        print(f"ATELIER layer {n} {STAGE_NAMES[n - 1]}", flush=True)
        fn()
    scene = bpy.context.scene
    has_light = STAGE >= 4 and any(o.type == "LIGHT" for o in scene.objects)
    has_camera = STAGE >= 7 and scene.camera is not None
    if STAGE == 1:
        bpy.context.view_layer.material_override = CLAY
    K.stats()
    if STAGE >= 7:
        if scene.camera is None:
            raise SystemExit("camera(): set bpy.context.scene.camera")
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(WORKDIR, "scene.blend"))
    _preview_rig(has_light, has_camera)
    os.makedirs(os.path.join(WORKDIR, "stages"), exist_ok=True)
    _render(os.path.join(WORKDIR, "stages", f"{STAGE}.png"))
    print(f"ATELIER rendered stage {STAGE}", flush=True)
