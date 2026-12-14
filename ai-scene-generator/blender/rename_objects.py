"""Renames objects (and their meshes) in a .blend and saves it in place.

blender -b <in.blend> --python blender/rename_objects.py -- OLD=NEW [OLD=NEW ...]

Exits with 1 when a name is missing or the new name is taken, and saves nothing.
"""
import sys

import bpy

pairs = [a.split("=", 1) for a in sys.argv[sys.argv.index("--") + 1:]]
problems = []
for old, new in pairs:
    obj = bpy.data.objects.get(old)
    if obj is None:
        problems.append(f"no object named {old}")
        continue
    if new in bpy.data.objects:
        problems.append(f"{new} already exists")
        continue
    obj.name = new
    if obj.data is not None and obj.data.users == 1 and obj.data.name == old:
        obj.data.name = new
    print(f"renamed {old} -> {obj.name}")
if problems:
    print("RENAME FAILED: " + "; ".join(problems))
    sys.exit(1)
bpy.ops.wm.save_mainfile()
