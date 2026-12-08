"""Render a GLB the way a runtime would see it: imported materials, one sun, flat sky light, no baked Blender lights."""
import math, sys, bpy
from mathutils import Vector
a = sys.argv[sys.argv.index("--") + 1:]
glb, png = a[:2]
pose = [float(v) for v in a[2:9]] if len(a) >= 9 else [0.1, -2.9, 1.3, 0.0, 1.6, 1.0, 19]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
sc = bpy.context.scene
w = bpy.data.worlds.new("W"); sc.world = w
bg = w.node_tree.nodes.get("Background") or w.node_tree.nodes.new("ShaderNodeBackground")
bg.inputs["Color"].default_value = (0.8, 0.85, 1.0, 1); bg.inputs["Strength"].default_value = 0.9
sun = bpy.data.lights.new("Sun", "SUN"); sun.energy = 2.5
so = bpy.data.objects.new("Sun", sun); sc.collection.objects.link(so)
so.rotation_euler = (math.radians(50), 0, math.radians(30))
pt = bpy.data.lights.new("Room", "POINT"); pt.energy = 900; pt.shadow_soft_size = 1.0
po = bpy.data.objects.new("Room", pt); sc.collection.objects.link(po); po.location = (0, 0, 2.2)
cam = bpy.data.cameras.new("C"); cam.lens = pose[6]
co = bpy.data.objects.new("C", cam); sc.collection.objects.link(co)
# glTF is y-up; the importer converts back to Blender z-up, so the original camera pose applies
co.location = tuple(pose[:3])
co.rotation_euler = (Vector(pose[3:6]) - co.location).to_track_quat("-Z", "Y").to_euler()
sc.camera = co
sc.render.engine = "BLENDER_EEVEE"; sc.eevee.taa_render_samples = 32
sc.render.resolution_x, sc.render.resolution_y = 1280, 960
sc.render.filepath = png
bpy.ops.render.render(write_still=True)
print("VERIFY", png)
