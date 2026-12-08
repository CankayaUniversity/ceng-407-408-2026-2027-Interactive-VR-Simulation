"""Render a Workplace Studio project from its own camera poses and record where each hotspot lands in the image.

blender -b --python report_shots.py -- <project_dir> <out_prefix> [zone_id ...]

For the overview pose (and any zone ids given) writes <out_prefix>_<zone>.png plus <out_prefix>.json with the
2D pixel position of every hotspot that is in front of the camera. Studio positions use the glTF frame
(x right, y up, z towards the viewer); the glTF importer maps that to Blender as (x, -z, y).
"""
import json
import math
import os
import sys

import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
proj_dir, prefix, zones_wanted = a[0], a[1], a[2:]
proj = json.load(open(os.path.join(proj_dir, "project.json"), encoding="utf-8"))
glb = os.path.join(proj_dir, proj["modelFile"]) if "modelFile" in proj else None
if not glb or not os.path.exists(glb):
    glb = next(os.path.join(proj_dir, "assets", f) for f in os.listdir(os.path.join(proj_dir, "assets")) if f.endswith(".glb"))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
sc = bpy.context.scene
w = bpy.data.worlds.new("W")
sc.world = w
bg = w.node_tree.nodes.get("Background") or w.node_tree.nodes.new("ShaderNodeBackground")
bg.inputs["Color"].default_value = (0.8, 0.85, 1.0, 1)
bg.inputs["Strength"].default_value = 0.9
sun = bpy.data.lights.new("Sun", "SUN")
sun.energy = 2.0
so = bpy.data.objects.new("Sun", sun)
sc.collection.objects.link(so)
so.rotation_euler = (math.radians(50), 0, math.radians(30))
pt = bpy.data.lights.new("Room", "POINT")
pt.energy, pt.shadow_soft_size = 250, 1.0
po = bpy.data.objects.new("Room", pt)
sc.collection.objects.link(po)
po.location = (0, 0, 2.2)

cam = bpy.data.cameras.new("C")
cam.sensor_fit = "VERTICAL"
co = bpy.data.objects.new("C", cam)
sc.collection.objects.link(co)
sc.camera = co
sc.render.engine = "BLENDER_EEVEE"
sc.eevee.taa_render_samples = 32
sc.render.resolution_x, sc.render.resolution_y = 1280, 800
sc.view_settings.view_transform = "AgX" if "AgX" in [i.identifier for i in bpy.types.ColorManagedViewSettings.bl_rna.properties["view_transform"].enum_items] else "Standard"


def b(p):
    return Vector((p[0], -p[2], p[1]))


editor = proj.get("editor", {})
poses = {"overview": proj["overview"]}
for z in editor.get("zones", []):
    if z["id"] in zones_wanted and "camera" in z:
        poses[z["id"]] = z["camera"]

result = {"title": proj["title"], "shots": {}}
for zid, pose in poses.items():
    co.location = b(pose["position"])
    co.rotation_euler = (b(pose["target"]) - co.location).to_track_quat("-Z", "Y").to_euler()
    cam.angle = math.radians(pose.get("fovDegrees", 60))
    bpy.context.view_layer.update()
    png = f"{prefix}_{zid}.png"
    sc.render.filepath = png
    bpy.ops.render.render(write_still=True)
    pins = []
    for i, h in enumerate(editor.get("hotspots", [])):
        v = world_to_camera_view(sc, co, b(h["position"]))
        if v.z > 0 and 0 <= v.x <= 1 and 0 <= v.y <= 1:
            pins.append({"n": i + 1, "id": h["id"], "title": h["title"],
                         "x": v.x * sc.render.resolution_x, "y": (1 - v.y) * sc.render.resolution_y})
    result["shots"][zid] = {"png": png, "pins": pins}
result["hotspots"] = [{"n": i + 1, "title": h["title"], "description": h.get("description", "")}
                      for i, h in enumerate(editor.get("hotspots", []))]
json.dump(result, open(prefix + ".json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("SHOTS", prefix, {k: len(v["pins"]) for k, v in result["shots"].items()})
