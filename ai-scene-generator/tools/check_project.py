"""Re-implements Workplace Studio's GlbFiles.Validate/Verify and TrainingValidation.Project checks in Python.

Usage: python tools/check_project.py <project folder>"""
import hashlib
import json
import math
import struct
import sys
from pathlib import Path


def validate_glb(path: Path):
    assert path.suffix.lower() == ".glb", "Only GLB 2.0 files are supported."
    data = path.read_bytes()
    assert 20 <= len(data) <= 512 * 1024 * 1024, "Invalid GLB size."
    magic, version, length = struct.unpack_from("<III", data, 0)
    assert magic == 0x46546C67 and version == 2 and length == len(data), "Invalid GLB header or length."
    jlen, jtype = struct.unpack_from("<II", data, 12)
    assert jtype == 0x4E4F534A and 2 <= jlen <= 16 * 1024 * 1024 and jlen % 4 == 0 and 20 + jlen <= len(data), "JSON chunk invalid."
    root = json.loads(data[20:20 + jlen].decode("utf-8").rstrip(" \0"))
    assert root["asset"]["version"] == "2.0", "Unsupported glTF version."
    for col in ("buffers", "images"):
        for item in root.get(col, []):
            assert "uri" not in item, "External URI not allowed."
    assert len(root.get("nodes", [])) <= 20000, "Too many nodes."
    pos, binary = 20 + jlen, False
    while pos < len(data):
        assert len(data) - pos >= 8, "Incomplete chunk."
        size, ctype = struct.unpack_from("<II", data, pos)
        pos += 8
        assert size % 4 == 0 and pos + size <= len(data) and ctype == 0x004E4942 and not binary, "BIN chunk invalid."
        binary = True
        pos += size
    assert binary, "BIN chunk missing."
    return root


def vec(v, field, nonzero=False):
    assert isinstance(v, list) and len(v) == 3 and all(math.isfinite(n) and abs(n) <= 100000 for n in v), field
    if nonzero:
        assert all(abs(n) >= 1e-6 for n in v), field


def camera(p):
    vec(p["position"], "camera position")
    vec(p["target"], "camera target")
    assert 10 <= p.get("fovDegrees", 70) <= 120, "fov"
    assert any(abs(a - b) > 1e-6 for a, b in zip(p["position"], p["target"])), "camera pose"


def text(v, maximum, field, required=True):
    assert (not required or (v and v.strip())) and (v is None or len(v) <= maximum), field


def check(folder: Path):
    proj = json.loads((folder / "project.json").read_text(encoding="utf-8"))
    assert proj["formatVersion"] in (1, 2)  # 2 = a splat room (splatFile)
    if "splatFile" in proj:
        splat = folder / proj["splatFile"]
        assert hashlib.sha256(splat.read_bytes()).hexdigest() == proj["splatSha256"].lower(), "splat hash mismatch"
    text(proj["id"], 100, "id")
    text(proj["title"], 100, "title")
    camera(proj["overview"])
    ed = proj["editor"]
    assert ed["schemaVersion"] == 1 and ed.get("hierarchyVersion", 1) == 1
    text(ed["environmentId"], 100, "env")
    text(ed["modelUrl"], 1000, "modelUrl")
    t = ed["modelTransform"]
    vec(t["position"], "pos"); vec(t["rotation"], "rot"); vec(t["scale"], "scale", True)
    assert len(ed["zones"]) <= 32 and len(ed["hotspots"]) <= 100
    ids = {}
    for z in ed["zones"]:
        text(z["id"], 100, "area id"); text(z["title"], 100, "area title"); camera(z["camera"])
        assert z["environmentId"] == ed["environmentId"] and z.get("calibration", "reviewed") == "reviewed"
        assert z["id"] not in ids and z.get("order", 0) >= 0
        ids[z["id"]] = z
    for z in ed["zones"]:
        seen, parent = {z["id"]}, z.get("parentZoneId")
        while parent is not None:
            assert parent in ids and parent not in seen, "hierarchy"
            seen.add(parent)
            parent = ids[parent].get("parentZoneId")
    hs = set()
    for h in ed["hotspots"]:
        text(h["id"], 100, "hotspot id"); text(h["title"], 100, "hotspot title")
        text(h.get("description", ""), 2000, "description", False); vec(h["position"], "hotspot pos")
        assert h["id"] not in hs
        hs.add(h["id"])
    assert proj["environmentId"] == ed["environmentId"]
    assert proj["navigationMode"] in ("walking", "seated", "spectator")
    rel = proj["modelFile"]
    assert ":" not in rel and not any(p in ("..", ".", "") for p in rel.replace("\\", "/").split("/"))
    glb = folder / rel
    root = validate_glb(glb)
    assert hashlib.sha256(glb.read_bytes()).hexdigest() == proj["modelSha256"].lower(), "hash mismatch"
    return proj, root


if __name__ == "__main__":
    p, r = check(Path(sys.argv[1]))
    print(f"OK: '{p['title']}' - {len(p['editor']['zones'])} alan, {len(p['editor']['hotspots'])} hotspot, "
          f"{r['accessors'][0]['count']} köşe, model {p['modelFile']}")
