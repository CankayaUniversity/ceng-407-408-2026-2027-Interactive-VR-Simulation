"""Build the bake test scene. blender -b --python bake_fixture.py -- <target.blend>"""
import math
import sys

import bpy

TARGET = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.world = bpy.data.worlds.new("World")  # the AO bake reads world light settings
mat = bpy.data.materials.new("Paint")


def empty(name, loc):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    scene.collection.objects.link(e)
    return e


def mesh(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.1):
    me = bpy.data.meshes.new(name)
    h = size / 2
    me.from_pydata([(-h, -h, -h), (h, -h, -h), (h, h, -h), (-h, h, -h), (-h, -h, h), (h, -h, h), (h, h, h), (-h, h, h)], [],
                   [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    ob.parent = parent
    ob.location = loc
    ob.rotation_euler = rot
    scene.collection.objects.link(ob)
    return ob


gauge = empty("Gauge", (0, 0.5, 1))
mesh("Gauge_face", gauge)
mesh("Gauge_hub", gauge, (0.2, 0, 0))
mesh("Gauge_needle0", gauge, (0, -0.01, 0), (math.pi / 2, 0.6, 0))
knob = empty("Knob", (1, 0.5, 1))
mesh("Knob_knob", knob)
mesh("Knob_bushing", knob, (0, 0.05, 0))
dial = empty("Dial", (2, 0.5, 1))
mesh("Dial_bezel", dial)
mesh("Dial_card", dial, (0, -0.02, 0))
mesh("Floor", None, (0, 0, -0.5), size=2.0)
bpy.ops.wm.save_as_mainfile(filepath=TARGET)
