"""Detail kit for the bedroom: shaped outlines, draped cloth, cables, image screens.

Imported by bedroom.py after living_room (the shared kit) is loaded.
"""
import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector

import living_room as K
from living_room import M, finish, group, srgb

rng = np.random.default_rng(11)


def smooth_closed(pts, n=6):
    """Catmull-Rom through a closed outline."""
    out = []
    P = [Vector((x, y)) for x, y in pts]
    for i in range(len(P)):
        p0, p1, p2, p3 = P[i - 1], P[i], P[(i + 1) % len(P)], P[(i + 2) % len(P)]
        for k in range(n):
            t = k / n
            t2, t3 = t * t, t * t * t
            v = 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)
            out.append((v.x, v.y))
    return out


def slab(name, pts, depth, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), bevel=0.004, seg=2):
    """Extrude a 2D outline (local XY) by depth along local Z, centred."""
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, -depth / 2)) for x, y in pts]
    f = bm.faces.new(vs)
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    top = [e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0, 0, depth), verts=top)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish(name, bm, mat, parent, loc, rot, bevel, seg)


def sheet(name, grid, mat, parent=None, thickness=0.01, soft=1):
    """Quad sheet from a 2D array of 3D points (rows x cols x 3), solidified."""
    bm = bmesh.new()
    rows = [[bm.verts.new(tuple(p)) for p in row] for row in grid]
    for j in range(len(rows) - 1):
        for i in range(len(rows[0]) - 1):
            bm.faces.new((rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]))
    ob = finish(name, bm, mat, parent)
    s = ob.modifiers.new("Thickness", "SOLIDIFY")
    s.thickness = thickness
    if soft:
        sub = ob.modifiers.new("Soft", "SUBSURF")
        sub.levels = sub.render_levels = soft
    return ob


def tube(name, pts, radius, mat, parent=None, seg=8):
    """Mesh tube along a polyline (cables, straps)."""
    bm = bmesh.new()
    pts = [Vector(p) for p in pts]
    rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        a = d.orthogonal().normalized()
        b = d.cross(a)
        rings.append([bm.verts.new(p + radius * (math.cos(t) * a + math.sin(t) * b))
                      for t in np.linspace(0, 2 * math.pi, seg, endpoint=False)])
    for j in range(len(rings) - 1):
        for i in range(seg):
            bm.faces.new((rings[j][i], rings[j][(i + 1) % seg], rings[j + 1][(i + 1) % seg], rings[j + 1][i]))
    return finish(name, bm, mat, parent)


def plane_uv(name, w, h, loc, mat, parent=None, rot=(0, 0, 0)):
    """A UV-mapped rectangle in local XZ (faces -Y), for image textures."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new(v) for v in ((-w / 2, 0, -h / 2), (w / 2, 0, -h / 2), (w / 2, 0, h / 2), (-w / 2, 0, h / 2))]
    f = bm.faces.new(vs)
    for loop, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop[uv].uv = c
    f.normal_update()
    if f.normal.y > 0:
        f.normal_flip()
    return finish(name, bm, mat, parent, loc, rot, 0, 1, smooth=False)


def image_material(name, pixels, emit=1.0):
    h, w, _ = pixels.shape
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(np.concatenate([pixels, np.ones((h, w, 1))], axis=2).astype(np.float32).ravel())
    img.pack()
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = img
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    nt.links.new(t.outputs["Color"], b.inputs["Emission Color"])
    b.inputs["Emission Strength"].default_value = emit
    b.inputs["Roughness"].default_value = 0.2
    return m


def code_screen(w=512, h=300):
    """Dark editor with coloured code lines (right monitor)."""
    px = np.zeros((h, w, 3)) + np.array([0.02, 0.025, 0.035])
    cols = [np.array(c) ** 2.2 for c in ((0.8, 0.8, 0.8), (0.45, 0.7, 1.0), (0.9, 0.6, 0.3), (0.5, 0.85, 0.5), (0.85, 0.5, 0.8))]
    y = h - 14
    while y > 8:
        x = 18 + 12 * int(rng.integers(0, 4))
        for _ in range(int(rng.integers(1, 5))):
            ln = int(rng.integers(10, 70))
            px[y - 3:y, x:min(w - 4, x + ln)] = cols[int(rng.integers(0, len(cols)))]
            x += ln + 6
        y -= 9
    px[:, :10] = np.array([0.05, 0.06, 0.08])
    return px


def photo_screen(w=512, h=300):
    """Warm photo-grid UI (left monitor)."""
    px = np.zeros((h, w, 3)) + np.array([0.12, 0.05, 0.03])
    for gy in range(5):
        for gx in range(8):
            c = np.array([rng.uniform(0.6, 1.0), rng.uniform(0.2, 0.55), rng.uniform(0.05, 0.25)]) ** 2.2
            px[gy * 58 + 8: gy * 58 + 52, gx * 62 + 8: gx * 62 + 58] = c
    px[:, w // 2 + 40:] = px[:, w // 2 + 40:] * 0.6 + np.array([0.9, 0.35, 0.15]) ** 2.2 * 0.4
    return px


def night_city(w=512, h=256):
    px = np.zeros((h, w, 3))
    grad = np.linspace(0.02, 0.06, h)[:, None]
    px[:] = np.stack([grad * 0.6, grad * 0.7, grad * 1.4], axis=2)
    for _ in range(140):
        x, y = int(rng.integers(0, w)), int(rng.integers(0, int(h * 0.45)))
        c = np.array([1.0, rng.uniform(0.55, 0.85), rng.uniform(0.2, 0.5)])
        px[y:y + 2, x:x + 2] = c * rng.uniform(0.4, 1.0)
    px[: int(h * 0.12)] *= 0.4
    return px
