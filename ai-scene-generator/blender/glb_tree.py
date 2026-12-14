"""Read the node tree of a GLB (pure Python).

python glb_tree.py <glb> [--root NAME]... [--child PARENT/CHILD]... [--absent NAME]...
Prints "GLB OK" and exits 0 when every check holds; otherwise lists the failures and exits 1.
"""
import argparse
import json
import struct
import sys


def read(path):
    """{name: {"parent": name | None, "translation": [x, y, z]}} from the GLB's JSON chunk."""
    with open(path, "rb") as f:
        magic, _version, _length = struct.unpack("<4sII", f.read(12))
        if magic != b"glTF":
            raise ValueError(f"{path} is not a GLB")
        size, kind = struct.unpack("<I4s", f.read(8))
        if kind != b"JSON":
            raise ValueError(f"{path}: first chunk is not JSON")
        doc = json.loads(f.read(size).decode("utf-8"))
    nodes = doc.get("nodes", [])
    parent = {}
    for i, n in enumerate(nodes):
        for c in n.get("children", []):
            parent[c] = i
    out = {}
    for i, n in enumerate(nodes):
        name = n.get("name", f"node{i}")
        out[name] = {"parent": nodes[parent[i]].get("name", f"node{parent[i]}") if i in parent else None,
                     "translation": list(n.get("translation", [0.0, 0.0, 0.0]))}
    return out


def check(nodes, roots=(), children=(), absent=()):
    problems = []
    for name in roots:
        if name not in nodes:
            problems.append(f"missing root {name}")
        elif nodes[name]["parent"] is not None:
            problems.append(f"{name} is not a root (parent {nodes[name]['parent']})")
    for pair in children:
        parent, _, child = pair.partition("/")
        if child not in nodes:
            problems.append(f"missing child {child}")
        elif nodes[child]["parent"] != parent:
            problems.append(f"{child} has parent {nodes[child]['parent']}, expected {parent}")
    for name in absent:
        if name in nodes:
            problems.append(f"{name} should be absent")
    return problems


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("glb")
    ap.add_argument("--root", action="append", default=[])
    ap.add_argument("--child", action="append", default=[])
    ap.add_argument("--absent", action="append", default=[])
    a = ap.parse_args(argv)
    problems = check(read(a.glb), a.root, a.child, a.absent)
    if problems:
        print("\n".join(problems))
        return 1
    print("GLB OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
