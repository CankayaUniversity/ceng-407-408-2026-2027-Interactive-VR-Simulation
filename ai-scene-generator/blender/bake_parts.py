"""Part roles by name suffix, shared by the bake and its tests (no bpy)."""
import re

_CHILD = re.compile(r".+_(needle\d+|symbol|card)$")
_ROOT = re.compile(r".+_(plate|slot|scale|boot|bushing)$")


def base_name(name):
    """Drop a trailing Blender duplicate suffix (.001)."""
    return re.sub(r"\.\d+$", "", name)


def role(name):
    """'child' (stays under its group), 'root' (own top-level node) or 'merge' (baked into the group)."""
    n = base_name(name)
    if _CHILD.match(n):
        return "child"
    if _ROOT.match(n):
        return "root"
    return "merge"
