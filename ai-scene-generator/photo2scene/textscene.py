"""Text -> low-poly training scene. Qwen (local, Ollama) writes a scene plan; this module lays it out.

The small model is good at choosing *what* belongs in a room and at writing training texts, but poor at
coordinates, so it only gives a coarse placement ("center", "around_main", "wall", "free"). The layout below
turns that into positions: the main item in the middle, its helpers in a ring around it (robots facing it,
consoles facing the operator), wall items along the walls and the rest in the largest free spots.
"""
import json
import math
import re

import numpy as np
import requests

from . import lowpoly as lp
from .vlm import DEFAULT_MODEL, OLLAMA_URL, _foreign

KINDS = [k for k in lp.SPECS if k != "other"] + ["other"]

PLAN_SCHEMA = {
    "type": "object",
    "properties": {
        "title": {"type": "string"}, "summary": {"type": "string"}, "theme": {"type": "string"},
        "width": {"type": "number"}, "depth": {"type": "number"}, "height": {"type": "number"},
        "objects": {"type": "array", "items": {"type": "object", "properties": {
            "kind": {"type": "string"}, "title": {"type": "string"}, "description": {"type": "string"},
            "placement": {"type": "string"}, "color": {"type": "string"}, "count": {"type": "integer"}},
            "required": ["kind", "title", "description", "placement"]}},
    },
    "required": ["title", "summary", "theme", "width", "depth", "height", "objects"],
}

PROMPT = (
    "You design a 3D training environment for a training simulator. The trainer's description (may be Turkish):\n"
    "\"{text}\"\n\n"
    "Return JSON with: title (English, max 5 words); summary (one English sentence); theme: one of factory, "
    "hospital, laboratory, office, other; width and depth of the room in metres (6 to 20) and height (3 to 8, "
    "factories 6 to 7); objects: up to {n} distinct items that belong in this place. For each object give: kind, "
    "exactly one of [{kinds}]; title: the professional English name (max 4 words); description: two English "
    "sentences of training information (what it is, how to use it safely); placement: center (only the single "
    "main item), around_main (smaller items working with the main item, e.g. robot arms, control panels, "
    "conveyors, screens), wall (racks, workbenches, cabinets, extinguishers, sinks), or free (elsewhere on the "
    "floor); color: one of gray, white, blue, green, yellow, orange, red, black, steel; count: 1 to 3. "
    "Include every item the description mentions. Answer only with JSON."
)

COLOURS = {"gray": (0.55, 0.58, 0.6), "grey": (0.55, 0.58, 0.6), "white": (0.86, 0.88, 0.88),
           "blue": (0.16, 0.36, 0.66), "green": (0.22, 0.52, 0.36), "yellow": (0.95, 0.74, 0.1),
           "orange": (0.95, 0.45, 0.08), "red": (0.75, 0.12, 0.1), "black": (0.12, 0.13, 0.14),
           "steel": (0.42, 0.5, 0.56), "teal": (0.1, 0.4, 0.45)}
DEFAULT_COLOUR = {"industrial_machine": (0.3, 0.46, 0.55), "robot_arm": (0.95, 0.45, 0.08),
                  "control_panel": (0.55, 0.58, 0.6), "conveyor": (0.16, 0.36, 0.66), "workbench": (0.3, 0.45, 0.38),
                  "rack": (0.16, 0.36, 0.66), "pallet": (0.16, 0.36, 0.66), "fence": (0.95, 0.74, 0.1),
                  "extinguisher": (0.75, 0.12, 0.1), "cabinet": (0.55, 0.58, 0.6), "hospital_bed": (0.1, 0.4, 0.45),
                  "operating_table": (0.1, 0.4, 0.45), "chair": (0.16, 0.3, 0.36)}

INDUSTRIAL = re.compile(r"fabrika|factory|workshop|atölye|atolye|üretim|uretim|cnc|robot|konvey|tezgah|plant|"
                        r"manufactur|assembly|montaj|depo|warehouse", re.I)

# Used when the model is unavailable or its JSON cannot be read.
FACTORY_TEMPLATE = [
    ("industrial_machine", "CNC Machining Center", "center", "steel", 1),
    ("robot_arm", "Industrial Robot Arm", "around_main", "orange", 2),
    ("control_panel", "Operator Control Panel", "around_main", "gray", 1),
    ("conveyor", "Part Conveyor", "around_main", "blue", 1),
    ("rack", "Pallet Rack", "wall", "blue", 2),
    ("workbench", "Workbench", "wall", "green", 1),
    ("extinguisher", "Fire Extinguisher", "wall", "red", 1),
    ("pallet", "Product Pallet", "free", "blue", 2),
    ("fence", "Safety Fence", "free", "yellow", 1),
]


def plan_scene(text: str, max_objects: int = 12, model: str = DEFAULT_MODEL, timeout: int = 300, log=print) -> dict:
    body = {"model": model, "stream": False, "format": PLAN_SCHEMA, "keep_alive": "2m",
            "options": {"temperature": 0.2, "seed": 5, "num_ctx": 4096, "num_predict": 2200, "repeat_penalty": 1.1},
            "messages": [{"role": "user", "content": PROMPT.format(text=text.strip(), n=max_objects, kinds=", ".join(KINDS))}]}
    plan = None
    try:
        r = requests.post(f"{OLLAMA_URL}/api/chat", json=body, timeout=timeout)
        r.raise_for_status()
        plan = json.loads(r.json()["message"]["content"])
    except Exception as exc:
        log(f"  plan could not be read ({exc}); using the template")
    industrial = bool(INDUSTRIAL.search(text))
    if not plan or not plan.get("objects"):
        plan = {"title": "Factory Training Cell" if industrial else "Training Room", "summary": text.strip()[:200],
                "theme": "factory" if industrial else "other", "width": 14, "depth": 10, "height": 6.5,
                "objects": [{"kind": k, "title": t, "description": "", "placement": pl, "color": c, "count": n}
                            for k, t, pl, c, n in (FACTORY_TEMPLATE if industrial else FACTORY_TEMPLATE[:0])]}
    if industrial:
        plan["theme"] = "factory"
    return plan


# Items the trainer named in the text (Turkish or English) must be in the scene even if the model skipped them.
MENTIONS = [
    ("industrial_machine", r"cnc|işleme merkezi|isleme merkezi|torna|freze|pres makine|enjeksiyon|machining|lathe|milling"),
    ("robot_arm", r"robot"),
    ("control_panel", r"kontrol panel|operatör panel|operator panel|kumanda|konsol|control panel|console"),
    ("conveyor", r"konvey|conveyor|taşıma band|tasima band"),
    ("rack", r"\braf|rack"),
    ("workbench", r"tezgah|workbench"),
    ("extinguisher", r"yangın tüp|yangin tup|extinguisher"),
    ("pallet", r"palet(?!\s*raf)|pallet(?!\s*rack)"),
    ("fence", r"çit|cit\b|fence|bariyer|barrier"),
    ("cabinet", r"dolap|cabinet|locker"),
    ("hospital_bed", r"hasta yata|hospital bed"),
    ("operating_table", r"ameliyat masa|operating table"),
    ("monitor", r"monitör|monitor"),
]
NUMBERS = {"iki": 2, "üç": 3, "uc": 3, "dört": 3, "two": 2, "three": 3, "2": 2, "3": 3, "birkaç": 2, "several": 2}
STRONG_DEFAULT = {"robot_arm", "fence", "extinguisher", "pallet", "conveyor"}  # keep their safety/industry colours


def _mentioned(text):
    found = {}
    low = text.lower()
    for kind, pattern in MENTIONS:
        for m in re.finditer(pattern, low):
            before = low[max(0, m.start() - 12):m.start()].split()
            n = NUMBERS.get(before[-1], 1) if before else 1
            found[kind] = max(found.get(kind, 0), n)
    return found


def _expand(plan, max_objects, text=""):
    items = []
    for o in plan.get("objects", []):
        kind = lp.classify(o.get("kind", ""), o.get("title", ""), o.get("description", ""))
        if str(o.get("kind", "")).strip().lower() in lp.SPECS and kind == "other":
            kind = str(o["kind"]).strip().lower()
        n = int(np.clip(o.get("count") or 1, 1, 3))
        items.append({"kind": kind, "n": n, "title": str(o.get("title") or kind).strip()[:60],
                      "description": str(o.get("description") or "").strip(),
                      "placement": str(o.get("placement") or "free").strip().lower(),
                      "color": "" if kind in STRONG_DEFAULT else str(o.get("color") or "").strip().lower()})
    wall_kinds = {"rack", "workbench", "extinguisher", "cabinet", "sink", "shelf", "counter"}
    for kind, n in _mentioned(text).items():
        have = next((o for o in items if o["kind"] == kind), None)
        if have:
            have["n"] = max(have["n"], n)
        else:
            items.append({"kind": kind, "n": n, "title": kind.replace("_", " ").title(), "description": "",
                          "placement": "wall" if kind in wall_kinds else (
                              "center" if kind == "industrial_machine" else
                              "around_main" if kind in ("robot_arm", "control_panel", "conveyor") else "free"),
                          "color": ""})
    out = []
    for o in items:
        for k in range(o["n"] if o["kind"] != "industrial_machine" else 1):
            out.append({**o, "title": o["title"] + (f" {k + 1}" if o["n"] > 1 and o["kind"] != "industrial_machine" else "")})
    return out[:max_objects]


# Preferred angles (degrees, 0 = in front of the main item) for helpers around it.
RING_SLOTS = {"robot_arm": [90, -90, 150, -150], "control_panel": [35, -35], "monitor": [-35, 35],
              "conveyor": [180, -90, 90], "cart": [-60, 60], "other": [-150, 150, 0, 180, -60, 60]}
RING_GAP = {"robot_arm": 0.25, "conveyor": 0.45, "control_panel": 0.7}


def overview_eye(ha, hb):
    """Raised view from the front-left of the main item, like a visitor walking in."""
    return np.array([-ha * 0.35, 2.8, hb - 0.8])


def layout(plan, max_objects=12, log=print, text=""):
    """Return (objects, placements, palette, ha, hb, ceiling, theme)."""
    theme = "industrial" if plan.get("theme") == "factory" else "clinic"
    width = float(np.clip(plan.get("width") or (14 if theme == "industrial" else 7), 6, 20))
    depth = float(np.clip(plan.get("depth") or (10 if theme == "industrial" else 6), 6, 20))
    height = float(np.clip(plan.get("height") or (6.5 if theme == "industrial" else 3.0), 3, 8))
    if theme == "industrial":
        width, depth, height = max(width, 12.0), max(depth, 9.0), max(height, 5.5)
    ha, hb = width / 2, depth / 2
    items = _expand(plan, max_objects, text)
    if not items:
        raise ValueError("sahne planında nesne yok")

    pal = lp.Palette()
    if theme == "industrial":
        lp.common_materials(pal, np.array([0.8, 0.81, 0.79]), np.array([0.56, 0.57, 0.56]), np.array([0.62, 0.65, 0.68]))
    else:
        lp.common_materials(pal, np.array([0.85, 0.87, 0.86]), np.array([0.72, 0.78, 0.8]), np.array([0.93, 0.93, 0.93]))

    # The main item: the one marked "center", else the biggest-looking machine.
    main_i = next((i for i, o in enumerate(items) if o["placement"] == "center"), None)
    if main_i is None:
        prio = ["industrial_machine", "operating_table", "hospital_bed", "machine", "conveyor", "table"]
        main_i = min(range(len(items)), key=lambda i: prio.index(items[i]["kind"]) if items[i]["kind"] in prio else 99)
    for i, o in enumerate(items):
        if i != main_i and o["placement"] == "center":
            o["placement"] = "around_main"
        if i != main_i and o["kind"] in ("robot_arm", "control_panel") and o["placement"] == "free":
            o["placement"] = "around_main"  # helpers belong next to the machine

    placements = []

    def add(i, centre, facing, on_wall=False):
        o = items[i]
        dw, dd, dh, (wmin, wmax), (hmin, hmax), mode = lp.SPECS.get(o["kind"], lp.SPECS["other"])
        colour = COLOURS.get(o["color"]) or DEFAULT_COLOUR.get(o["kind"], (0.55, 0.58, 0.6))
        mat = pal.add(f"obj{i}", colour, roughness=0.5)
        bottom = {"window": 1.0, "wall_panel": 1.2, "surgical_light": 2.0}.get(o["kind"], 0.0)
        top = {"monitor": 1.6}.get(o["kind"], dh)
        p = {"i": i, "kind": o["kind"], "w": dw, "d": dd, "h": dh, "top": top, "bottom": bottom, "mat": mat,
             "centre": np.array(centre, float), "facing": np.array(facing, float) / np.linalg.norm(facing),
             "on_wall": on_wall, "fixed": True, "title": o["title"]}
        placements.append(p)
        return p

    main = add(main_i, (0.0, -0.3), (0.0, 1.0))

    # Ring around the main item.
    used = []
    for i, o in enumerate(items):
        if i == main_i or o["placement"] != "around_main":
            continue
        slots = RING_SLOTS.get(o["kind"], RING_SLOTS["other"]) + RING_SLOTS["other"] + list(range(-170, 180, 20))
        ang = next((a for a in slots if all(abs((a - u + 180) % 360 - 180) > 34 for u in used)), None)
        if ang is None:
            o["placement"] = "free"
            continue
        used.append(ang)
        a = math.radians(ang)
        direction = np.array([math.sin(a), math.cos(a)])
        t = min(main["w"] / 2 / max(abs(direction[0]), 1e-6), main["d"] / 2 / max(abs(direction[1]), 1e-6))
        dw, dd = lp.SPECS[o["kind"]][:2] if o["kind"] in lp.SPECS else lp.SPECS["other"][:2]
        r = t + RING_GAP.get(o["kind"], 0.6) + dd / 2
        centre = main["centre"] + direction * r
        facing = direction if o["kind"] in ("control_panel", "monitor", "conveyor") else -direction
        add(i, centre, facing)

    # Along the walls: back wall first, then the side walls; the front wall stays open for the camera/door side.
    walls = [(0, -1), (-1, 0), (1, 0), (0, 1)]
    cursor = {wl: -(ha if wl[1] else hb) + 1.0 for wl in walls}
    for i, o in enumerate(items):
        if i == main_i or o["placement"] != "wall":
            continue
        dw, dd = lp.SPECS.get(o["kind"], lp.SPECS["other"])[:2]
        for wl in sorted(walls, key=lambda wl: cursor[wl] + (5 if wl == (0, 1) and o["kind"] != "extinguisher" else 0)):
            length = 2 * (ha if wl[1] else hb)
            if cursor[wl] + dw > length / 2 - 1.0:
                continue
            t = cursor[wl] + dw / 2
            cursor[wl] += dw + 0.8
            n = np.array(wl, float)
            if wl[1]:
                centre = (t, n[1] * (hb - dd / 2 - 0.05))
            else:
                centre = (n[0] * (ha - dd / 2 - 0.05), t)
            add(i, centre, -n)
            break
        else:
            o["placement"] = "free"

    # Everything else: the free spot farthest from what is already placed, away from walkways.
    xs = np.arange(-ha + 1.8, ha - 1.7, 0.5)
    zs = np.arange(-hb + 1.8, hb - 1.7, 0.5)
    grid = np.array([(x, z) for x in xs for z in zs]) if len(xs) and len(zs) else np.zeros((1, 2))
    eye = overview_eye(ha, hb)[[0, 2]]
    keep = np.linalg.norm(grid - eye, axis=1) > 3.5  # do not block the overview camera
    grid = grid[keep] if keep.any() else grid
    for i, o in enumerate(items):
        if any(p["i"] == i for p in placements):
            continue
        dw, dd = lp.SPECS.get(o["kind"], lp.SPECS["other"])[:2]

        def clearance(c):
            gaps = []
            for p in placements:
                half = lp._half(p)
                dx = max(0.0, abs(c[0] - p["centre"][0]) - half[0] - dw / 2)
                dz = max(0.0, abs(c[1] - p["centre"][1]) - half[1] - dd / 2)
                gaps.append(math.hypot(dx, dz))
            return min(gaps) if gaps else 9.0

        best = max(grid, key=clearance)
        facing = (0.0, 1.0) if abs(best[1]) < abs(best[0]) else (0.0, -np.sign(best[1]) or 1.0)
        add(i, best, facing)

    objects = []
    for o in items:
        desc = o["description"] or lp.DESCRIPTIONS.get(o["kind"], "")
        objects.append({"title": o["title"], "title_en": o["title"], "description": desc, "kind": o["kind"]})
    log(f"  layout: {2 * ha:.0f} m x {2 * hb:.0f} m, ceiling {height:.1f} m, {len(placements)} objects ({theme})")
    return objects, placements, pal, ha, hb, height, theme


def to_turkish_titles(objects):
    """Translate with the shared helper, then fall back to fixed Turkish names where needed."""
    from .vlm import to_turkish
    objects = to_turkish(objects)
    for o in objects:
        num = re.search(r" (\d)$", o["title_en"])
        if o["kind"] in lp.TURKISH:
            o["title"] = lp.TURKISH[o["kind"]] + (f" {num.group(1)}" if num else "")
        elif o["kind"] == "industrial_machine" and not re.search(r"lathe|press|mill|inject|laser|printer|furnace", o["title_en"], re.I):
            o["title"] = lp.TURKISH_FALLBACK["industrial_machine"]
        elif o["title"] == o["title_en"] or _foreign(o["title"]):
            o["title"] = lp.TURKISH_FALLBACK.get(o["kind"], o["title"]) + (f" {num.group(1)}" if num else "")
        if not o["description"] or o["description"] == "" or _foreign(o["description"]):
            o["description"] = lp.DESCRIPTIONS.get(o["kind"], o["description"])
    return objects
