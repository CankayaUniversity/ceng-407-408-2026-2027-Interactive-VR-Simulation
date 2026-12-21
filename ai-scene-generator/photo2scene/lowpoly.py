"""Photo -> clean low-poly room: the AI measures the room and the objects, this module models them.

Depth Anything gives the room size (floor, ceiling, walls) and where each object stands; Qwen2.5-VL names
the objects and gives a category. Every object is then rebuilt from simple parametric parts (boxes and
cylinders) with flat shading and a colour taken from the photo, like a hand-made low-poly training room.
Output coordinates are axis-aligned to the room, the room centre is at x = z = 0 and the floor at y = 0.
"""
import colorsys
import json
import math
import re
import struct

import numpy as np
from PIL import Image

from . import pano as pano_mod

# --------------------------------------------------------------------------------------------- categories

CATEGORIES = ["hospital_bed", "operating_table", "chair", "table", "counter", "cabinet", "shelf",
              "surgical_light", "ceiling_light", "monitor", "iv_pole", "cart", "machine", "window", "door",
              "sink", "wall_panel", "bin", "other"]

# Checked in order: the first match wins. Matched against the English title, category and description.
_KEYWORDS = [
    ("robot_arm", r"robot|robotic|manipulator|mechanical arm|industrial arm|welding arm"),
    ("conveyor", r"conveyor|belt line"),
    ("control_panel", r"control panel|control console|console|\bhmi\b|operator panel|operator station|control station|"
                      r"control desk|terminal"),
    ("industrial_machine", r"\bcnc\b|lathe|milling|\bmill\b|\bpress\b|injection|machining|industrial machine|"
                           r"machine tool|production machine|turning cent|furnace|3d printer|laser cutter"),
    ("workbench", r"workbench|work bench|work table"),
    ("rack", r"pallet rack|racking|storage rack|\brack\b"),
    ("pallet", r"pallet|crate|cartons|boxes"),
    ("fence", r"fence|barrier|guard rail|safety cage|railing"),
    ("extinguisher", r"extinguisher"),
    ("operating_table", r"operating table|surgical table|surgery table|operating bed|surgical bed|exam(ination)? table"),
    ("hospital_bed", r"\bbed\b|stretcher|gurney|\bcot\b"),
    ("surgical_light", r"surgical light|operating light|surgical lamp|operating lamp|examination light|exam light"),
    ("ceiling_light", r"ceiling light|light panel|light fixture|lighting|chandelier"),
    # Home furniture (living room / bedroom).
    ("sofa", r"sofa|couch|settee|loveseat"),
    ("armchair", r"armchair|arm chair|lounge chair|accent chair|easy chair|recliner"),
    ("coffee_table", r"coffee table|side table|end table|tea table"),
    ("tv_unit", r"tv stand|tv unit|tv cabinet|media console|media unit|entertainment|sideboard|credenza"),
    ("bookcase", r"bookshel|bookcase|book shelf|book case"),
    ("rug", r"\brug\b|carpet|\bmat\b"),
    ("plant", r"plant|flower|\bpot\b|vase|houseplant|\btree\b"),
    ("floor_lamp", r"floor lamp|standing lamp|reading lamp|table lamp|\blamp\b"),
    ("iv_pole", r"\biv\b|infusion|drip|pole"),
    ("monitor", r"monitor|screen|display|\btv\b|television|computer"),
    ("machine", r"anesthe|anaesthe|ventilator|machine|workstation|device|equipment|unit|generator|analy[sz]er|"
                r"defibrillator|pump|scanner|x-ray|lathe|press|oxygen"),
    ("chair", r"chair|stool|\bseat\b|armchair|sofa"),
    ("cart", r"cart|trolley"),
    ("sink", r"sink|basin|scrub"),
    ("cabinet", r"cabinet|locker|wardrobe|cupboard|drawer|fridge|refrigerator"),
    ("shelf", r"shel(f|ves)|rack|bookcase"),
    ("counter", r"counter|worktop|workbench|bench|fume hood"),
    ("table", r"table|desk"),
    ("window", r"window"),
    ("door", r"\bdoor"),
    ("wall_panel", r"whiteboard|board|control panel|panel|sign|poster|clock|dispenser|outlet|socket"),
    ("bin", r"\bbin\b|trash|waste|basket|bucket"),
    ("surgical_light", r"\blight\b|\blamp\b"),
]


# Reliable Turkish names for well-defined kinds (the small model's translation of titles varies).
TURKISH = {"hospital_bed": "Hasta Yatağı", "operating_table": "Ameliyat Masası", "chair": "Sandalye",
           "table": "Masa", "counter": "Tezgah", "cabinet": "Dolap", "shelf": "Raf", "surgical_light": "Ameliyat Lambası",
           "ceiling_light": "Tavan Lambası", "monitor": "Monitör", "iv_pole": "Serum Askısı", "cart": "Malzeme Arabası",
           "window": "Pencere", "door": "Kapı", "sink": "Lavabo", "bin": "Atık Kutusu",
           "robot_arm": "Robot Kol", "control_panel": "Operatör Paneli", "conveyor": "Konveyör Bant",
           "workbench": "Çalışma Tezgahı", "rack": "Depolama Rafı", "pallet": "Palet", "fence": "Güvenlik Çiti",
           "extinguisher": "Yangın Tüpü",
           "sofa": "Kanepe", "armchair": "Berjer Koltuk", "coffee_table": "Orta Sehpa", "tv_unit": "TV Ünitesi",
           "bookcase": "Kitaplık", "rug": "Halı", "plant": "Saksı Bitkisi", "floor_lamp": "Lambader"}
# In a home the same kinds have everyday names.
HOME_TITLES = {"monitor": "Televizyon", "shelf": "Duvar Rafı", "cabinet": "Dolap", "chair": "Sandalye",
               "bin": "Saksı", "table": "Masa", "window": "Pencere", "door": "Kapı"}
HOME_KINDS = {"sofa", "armchair", "coffee_table", "tv_unit", "bookcase", "rug", "plant", "floor_lamp"}
# Only used when the model's own title could not be translated.
TURKISH_FALLBACK = {"industrial_machine": "CNC İşleme Merkezi", "machine": "Cihaz", "other": "Ekipman"}

# Training texts used when the model gives no description.
DESCRIPTIONS = {
    "industrial_machine": "Metal parçaları programa göre otomatik işleyen tezgah. Çalışırken koruma kapısı kapalı "
                          "olmalı; operatör yalnızca kontrol panelinden müdahale eder.",
    "robot_arm": "Parçaları makineye yükleyip boşaltan endüstriyel robot. Çalışma alanı çitle korunur, robot "
                 "hareket halindeyken hücreye girilmez.",
    "control_panel": "Hücredeki makine, robot ve konveyörün başlatıldığı, izlendiği ve durdurulduğu operatör konsolu.",
    "conveyor": "Parçaları istasyonlar arasında taşıyan bant. Bant hareket halindeyken elle müdahale edilmez.",
    "workbench": "Ölçüm, montaj ve küçük bakım işleri için çalışma tezgahı. El aletleri panoda yerinde tutulur.",
    "rack": "Hammadde ve bitmiş ürünlerin paletlerle saklandığı raf. Yük kapasitesi aşılmamalıdır.",
    "pallet": "Taşımaya hazır ürün paleti. Forklift yolu açık bırakılmalıdır.",
    "fence": "Robot ve makine hücresini çevreleyen güvenlik çiti. Kapısı açıldığında hücre durur.",
    "extinguisher": "Yangın tüpü. Pimi çek, hortumu ateşin dibine doğrult, tetiğe bas, süpürür gibi sık.",
}


def classify(category: str, title: str, description: str = "") -> str:
    cat = (category or "").strip().lower().replace(" ", "_")
    text = f"{title} {category}".lower()
    for kind, pattern in _KEYWORDS:
        if re.search(pattern, text):
            return kind
    if cat in CATEGORIES:
        return cat
    for kind, pattern in _KEYWORDS:  # last resort: the description
        if re.search(pattern, (description or "").lower()):
            return kind
    return "other"


# --------------------------------------------------------------------------------------------- primitives

_BOX_FACES = np.array([(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1),
                       (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)], np.uint32)


def box(mat, center, size):
    """Axis-aligned box; center = (x, y, z), size = (sx, sy, sz)."""
    h = np.asarray(size, float) / 2
    v = np.array([[x, y, z] for x in (-h[0], h[0]) for y in (-h[1], h[1]) for z in (-h[2], h[2])])
    return mat, v + np.asarray(center, float), _BOX_FACES


def floor_box(mat, x, z, w, d, y0, y1):
    """Box given by its footprint centre and a bottom/top height (most furniture parts)."""
    return box(mat, (x, (y0 + y1) / 2, z), (w, y1 - y0, d))


def cyl(mat, center, radius, height, axis="y", seg=10):
    a = np.linspace(0, 2 * np.pi, seg, endpoint=False)
    ring = np.stack([radius * np.cos(a), np.zeros(seg), radius * np.sin(a)], 1)
    bottom, top = ring - [0, height / 2, 0], ring + [0, height / 2, 0]
    v = np.concatenate([bottom, top, [[0, -height / 2, 0], [0, height / 2, 0]]])
    f = []
    for i in range(seg):
        j = (i + 1) % seg
        f += [(i, seg + i, seg + j), (i, seg + j, j), (2 * seg + 1, seg + j, seg + i), (2 * seg, i, j)]
    if axis == "x":  # rotations only, so the winding (outward faces) is kept
        v = np.stack([v[:, 1], -v[:, 0], v[:, 2]], 1)
    elif axis == "z":
        v = np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)
    return mat, v + np.asarray(center, float), np.array(f, np.uint32)


def caster(mat, x, z, r=0.055):
    return cyl(mat, (x, r, z), r, 0.04, axis="x", seg=8)


# --------------------------------------------------------------------------------------------- colours

def _tidy(rgb, vmin=0.2, vmax=0.92, sat=1.0):
    """Clean up a colour measured from the photo (sRGB 0-1): limit brightness, optionally (de)saturate."""
    h, s, v = colorsys.rgb_to_hsv(*np.clip(rgb, 0, 1))
    return np.array(colorsys.hsv_to_rgb(h, min(1.0, s * sat), float(np.clip(v, vmin, vmax))))


def _lin(c):
    c = np.asarray(c, float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


class Palette:
    def __init__(self):
        self.mats = {}

    def add(self, name, rgb, metallic=0.0, roughness=0.7, emissive=None):
        self.mats[name] = (np.clip(np.asarray(rgb, float), 0, 1), metallic, roughness, emissive)
        return name


# --------------------------------------------------------------------------------------------- object models
# Local frame: footprint centred on x = z = 0, floor y = 0, the front of the object faces +z.

def _bed(p, w, d, h, m):
    parts = [caster("rubber", sx * (w / 2 - 0.12), sz * (d / 2 - 0.15)) for sx in (-1, 1) for sz in (-1, 1)]
    parts += [floor_box("metal", 0, 0, w - 0.25, d - 0.35, 0.10, 0.22),
              floor_box("metal", 0, -0.2, 0.25, 0.3, 0.22, 0.42),
              floor_box("white", 0, 0, w - 0.06, d - 0.1, 0.42, 0.50),
              floor_box(m, 0, 0.08, w - 0.12, d - 0.32, 0.50, 0.64),           # mattress
              floor_box(m, 0, -d / 2 + 0.38, w - 0.12, 0.5, 0.64, 0.70),       # raised back section
              floor_box("white", 0, -d / 2 + 0.25, w - 0.35, 0.32, 0.70, 0.80),  # pillow
              floor_box("white", 0, -d / 2 + 0.04, w, 0.06, 0.25, 1.0),          # head board
              floor_box(m, 0, -d / 2 + 0.075, w - 0.16, 0.012, 0.55, 0.92),
              floor_box("white", 0, d / 2 - 0.04, w, 0.06, 0.25, 0.85),          # foot board
              floor_box(m, 0, d / 2 - 0.075, w - 0.16, 0.012, 0.55, 0.78)]
    for sx in (-1, 1):  # side rails with hand openings
        x = sx * (w / 2 - 0.02)
        parts += [floor_box("white", x, -d / 2 + 0.6, 0.04, 0.75, 0.66, 0.90),
                  floor_box(m, x + sx * 0.021, -d / 2 + 0.6, 0.002, 0.5, 0.74, 0.80)]
    return parts


def _operating_table(p, w, d, h, m):
    return [floor_box("metal", 0, 0, 0.55, 0.85, 0.0, 0.12),
            cyl("metal", (0, 0.45, 0), 0.12, 0.66, seg=12),
            floor_box("metal", 0, 0, w, d, 0.78, 0.84),
            floor_box(m, 0, 0, w - 0.04, d - 0.04, 0.84, 0.92),
            floor_box(m, 0, -d / 2 + 0.2, w - 0.2, 0.3, 0.92, 0.97),
            floor_box("metal", -w / 2 - 0.02, 0, 0.02, d - 0.2, 0.80, 0.84),
            floor_box("metal", w / 2 + 0.02, 0, 0.02, d - 0.2, 0.80, 0.84)]


def _chair(p, w, d, h, m):
    seat = min(0.47, h * 0.5)
    parts = [cyl("wood", (sx * (w / 2 - 0.05), seat / 2, sz * (d / 2 - 0.05)), 0.02, seat, seg=6)
             for sx in (-1, 1) for sz in (-1, 1)]
    parts += [floor_box(m, 0, 0, w, d, seat, seat + 0.07),
              floor_box(m, 0, -d / 2 + 0.035, w, 0.07, seat + 0.07, h)]
    return parts


def _table(p, w, d, h, m):
    parts = [floor_box(m, 0, 0, w, d, h - 0.04, h)]
    parts += [floor_box("metal", sx * (w / 2 - 0.05), sz * (d / 2 - 0.05), 0.05, 0.05, 0, h - 0.04)
              for sx in (-1, 1) for sz in (-1, 1)]
    return parts


def _counter(p, w, d, h, m):
    parts = [floor_box(m, 0, 0, w, d - 0.03, 0.08, h - 0.04), floor_box("dark", 0, 0.02, w - 0.06, d - 0.1, 0, 0.08),
             floor_box("white", 0, 0.015, w + 0.03, d + 0.03, h - 0.04, h)]
    n = max(1, round(w / 0.55))
    for i in range(n):  # drawer fronts and handles
        x = -w / 2 + (i + 0.5) * w / n
        parts += [floor_box(m, x, d / 2 - 0.01, w / n - 0.03, 0.02, 0.12, h - 0.08),
                  floor_box("metal", x, d / 2 + 0.01, min(0.25, w / n * 0.5), 0.02, h - 0.2, h - 0.17)]
    return parts


def _cabinet(p, w, d, h, m):
    parts = [floor_box(m, 0, 0, w, d - 0.02, 0.06, h), floor_box("dark", 0, 0.02, w - 0.04, d - 0.08, 0, 0.06)]
    n = 2 if w > 0.7 else 1
    for i in range(n):
        x = -w / 2 + (i + 0.5) * w / n
        parts += [floor_box("white", x, d / 2 - 0.005, w / n - 0.025, 0.02, 0.09, h - 0.03),
                  floor_box("metal", x + (0.5 - i) * (w / n) * 0.7 * (1 if n == 2 else -1), d / 2 + 0.015,
                            0.02, 0.02, h * 0.45, h * 0.6)]
    return parts


def _shelf(p, w, d, h, m):
    parts = [floor_box(m, sx * (w / 2 - 0.015), 0, 0.03, d, 0, h) for sx in (-1, 1)]
    parts += [floor_box(m, 0, -d / 2 + 0.01, w, 0.02, 0, h)]
    for k in range(5):
        parts.append(floor_box("white", 0, 0, w - 0.06, d, k * (h - 0.03) / 4, k * (h - 0.03) / 4 + 0.03))
    return parts


def _monitor(p, w, d, h, m, top):
    """Screen with its bottom at top - h. Wall mounted when high, otherwise on a roller stand."""
    y0 = top - h
    parts = [floor_box("dark", 0, 0, w, 0.07, y0, top), floor_box("screen", 0, 0.036, w - 0.05, 0.004, y0 + 0.03, top - 0.03)]
    if p.get("wall"):
        parts += [floor_box("metal", 0, -0.1, 0.08, 0.16, y0 + h / 2 - 0.04, y0 + h / 2 + 0.04)]
    else:
        parts += [cyl("metal", (0, (y0 - 0.02) / 2, -0.02), 0.025, y0 - 0.02, seg=8),
                  floor_box("dark", 0, -0.02, 0.5, 0.5, 0.05, 0.09)]
        parts += [caster("rubber", sx * 0.22, sz * 0.22, 0.04) for sx in (-1, 1) for sz in (-1, 1)]
    return parts


def _iv_pole(p, w, d, h, m):
    parts = [cyl("metal", (0, 1.0, 0), 0.014, 1.9, seg=8), floor_box("metal", 0, 0, 0.32, 0.02, 1.93, 1.95)]
    for k in range(5):
        a = 2 * np.pi * k / 5
        parts.append(box("metal", (0.17 * math.sin(a), 0.08, 0.17 * math.cos(a)), (0.03 + 0.3 * abs(math.sin(a)), 0.025, 0.03 + 0.3 * abs(math.cos(a)))))
        parts.append(caster("rubber", 0.32 * math.sin(a), 0.32 * math.cos(a), 0.035))
    parts += [floor_box(m, 0, 0.06, 0.22, 0.12, 1.05, 1.32), floor_box("screen", 0, 0.121, 0.13, 0.004, 1.2, 1.28),
              floor_box("dark", 0.04, 0.121, 0.07, 0.004, 1.09, 1.15)]
    return parts


def _cart(p, w, d, h, m):
    parts = [floor_box("metal", sx * (w / 2 - 0.02), sz * (d / 2 - 0.02), 0.03, 0.03, 0.1, h)
             for sx in (-1, 1) for sz in (-1, 1)]
    for y in (0.15, h * 0.55, h - 0.03):
        parts.append(floor_box(m, 0, 0, w, d, y, y + 0.03))
    parts += [caster("rubber", sx * (w / 2 - 0.04), sz * (d / 2 - 0.04)) for sx in (-1, 1) for sz in (-1, 1)]
    parts.append(cyl("metal", (0, h + 0.05, -d / 2 - 0.02), 0.012, w, axis="x", seg=6))
    return parts


def _machine(p, w, d, h, m):
    body = h * 0.62
    parts = [floor_box(m, 0, 0, w, d, 0.1, body), floor_box("white", 0, 0, w + 0.04, d + 0.04, body, body + 0.04),
             floor_box("dark", 0, 0, w * 0.85, d * 0.7, body + 0.04, h - 0.02),
             floor_box("screen", 0, d * 0.35 + 0.002, w * 0.6, 0.004, body + 0.12, h - 0.1),
             floor_box("white", 0, d / 2 + 0.003, w * 0.8, 0.006, body * 0.45, body * 0.8)]
    for k in range(3):  # knobs / gauges
        parts.append(cyl("dark", (-w * 0.25 + k * w * 0.25, body * 0.62, d / 2 + 0.02), 0.035, 0.03, axis="z", seg=10))
    parts += [caster("rubber", sx * (w / 2 - 0.08), sz * (d / 2 - 0.08)) for sx in (-1, 1) for sz in (-1, 1)]
    return parts


def _sink(p, w, d, h, m):
    parts = _cabinet(p, w, d, h - 0.04, m)
    parts += [floor_box("white", 0, 0, w + 0.03, d + 0.03, h - 0.04, h),
              floor_box("metal", 0, 0.02, min(0.5, w - 0.15), 0.35, h - 0.005, h + 0.003),
              cyl("metal", (0, h + 0.15, -d / 2 + 0.1), 0.015, 0.3, seg=8),
              cyl("metal", (0, h + 0.3, -d / 2 + 0.18), 0.015, 0.16, axis="z", seg=8)]
    return parts


def _window(p, w, d, h, m, y0):
    t = 0.06
    parts = [floor_box("frame", 0, 0, w, 0.1, y0 - t, y0), floor_box("frame", 0, 0, w, 0.1, y0 + h, y0 + h + t),
             floor_box("frame", -w / 2 + t / 2, 0, t, 0.1, y0, y0 + h), floor_box("frame", w / 2 - t / 2, 0, t, 0.1, y0, y0 + h),
             floor_box("frame", 0, 0, t * 0.7, 0.08, y0, y0 + h),
             floor_box("glass", 0, -0.02, w - t, 0.01, y0, y0 + h),
             floor_box("white", 0, 0.08, w + 0.1, 0.16, y0 - t - 0.03, y0 - t)]
    return parts


def _door(p, w, d, h, m):
    return [floor_box("frame", -w / 2 - 0.03, 0, 0.06, 0.12, 0, h + 0.06), floor_box("frame", w / 2 + 0.03, 0, 0.06, 0.12, 0, h + 0.06),
            floor_box("frame", 0, 0, w + 0.12, 0.12, h, h + 0.06), floor_box(m, 0, 0, w, 0.05, 0, h),
            floor_box("metal", w / 2 - 0.12, 0.05, 0.14, 0.03, 1.0, 1.03), floor_box("glass", 0, 0.027, w * 0.25, 0.004, 1.3, 1.8)]


def _wall_panel(p, w, d, h, m, y0):
    return [floor_box("white", 0, 0, w + 0.04, 0.03, y0 - 0.02, y0 + h + 0.02), floor_box(m, 0, 0.016, w, 0.004, y0, y0 + h)]


def _bin(p, w, d, h, m):
    return [cyl(m, (0, h / 2, 0), w / 2, h, seg=12), cyl("dark", (0, h + 0.01, 0), w / 2 + 0.01, 0.02, seg=12)]


def _generic(p, w, d, h, m):
    return [floor_box(m, 0, 0, w, d, 0.04, h - 0.03), floor_box("dark", 0, 0, w - 0.04, d - 0.04, 0, 0.04),
            floor_box("white", 0, 0, w + 0.02, d + 0.02, h - 0.03, h)]


def _surgical_light(p, w, d, h, m, ceiling, y):
    """Ceiling-mounted pendant: canopy, drop tube, arm and a round head at height y."""
    parts = [cyl("white", (0, ceiling - 0.04, 0), 0.18, 0.08, seg=12),
             cyl("metal", (0, (ceiling + y + 0.25) / 2, 0), 0.03, ceiling - y - 0.25, seg=8),
             cyl("metal", (0.25, y + 0.25, 0), 0.025, 0.5, axis="x", seg=8),
             cyl("metal", (0.5, y + 0.15, 0), 0.025, 0.2, seg=8),
             cyl("white", (0.5, y, 0), w / 2, 0.1, seg=16),
             cyl("white", (0.5, y + 0.07, 0), w / 4, 0.06, seg=12),
             cyl("lamp", (0.5, y - 0.052, 0), w / 2 - 0.05, 0.006, seg=16)]
    return parts


def _ceiling_light(p, w, d, h, m, ceiling):
    return [box("white", (0, ceiling - 0.02, 0), (w + 0.04, 0.04, d + 0.04)), box("lamp", (0, ceiling - 0.041, 0), (w, 0.004, d))]


# ---- factory / workshop models

def rot_x(part, angle_deg, pivot):
    """Rotate a part about the x axis through pivot; positive angles tip +z downwards."""
    mat, v, f = part
    a = math.radians(angle_deg)
    c, s = math.cos(a), math.sin(a)
    q = v - np.asarray(pivot, float)
    return mat, np.stack([q[:, 0], q[:, 1] * c - q[:, 2] * s, q[:, 1] * s + q[:, 2] * c], 1) + pivot, f


def _rot_point(pt, angle_deg, pivot):
    return rot_x(("", np.array([pt], float), None), angle_deg, np.asarray(pivot, float))[1][0]


def _beam(mat, start, angle_deg, length, width, thick):
    """Box from start, pointing forward (+z) at angle_deg above the horizontal."""
    start = np.asarray(start, float)
    return rot_x(box(mat, (start[0], start[1] + length / 2, start[2]), (width, length, thick)), 90 - angle_deg, start)


def _industrial_machine(p, w, d, h, m):
    """CNC machining centre: body with a lit work-area window, control cabinet with HMI, E-stop and signal tower."""
    bw = w - 0.65
    bx = -0.325
    fz = d / 2
    parts = [floor_box("dark", bx, 0, bw + 0.1, d + 0.1, 0, 0.12),
             floor_box(m, bx, 0, bw, d, 0.12, h - 0.32),
             floor_box("white", bx, 0, bw + 0.04, d + 0.04, h - 0.32, h - 0.24),
             floor_box(m, bx - bw * 0.15, -d * 0.1, bw * 0.35, d * 0.45, h - 0.24, h),
             floor_box("dark", bx - bw * 0.15, -d * 0.1 + d * 0.225 + 0.005, bw * 0.25, 0.01, h - 0.2, h - 0.05)]
    door_w, door_x = bw * 0.48, bx - bw * 0.2
    parts += [floor_box("white", door_x, fz + 0.02, door_w, 0.04, 0.3, h - 0.45),
              floor_box("window_lit", door_x, fz + 0.045, door_w - 0.16, 0.01, 0.75, h - 0.6),
              floor_box("metal", door_x + door_w / 2 - 0.08, fz + 0.07, 0.04, 0.05, 0.9, 1.5),
              floor_box("yellow", door_x - door_w / 2 + 0.18, fz + 0.042, 0.16, 0.006, 0.45, 0.6),
              floor_box("dark", door_x - bw * 0.02, fz + 0.003, door_w + 0.1, 0.006, h - 0.43, h - 0.4)]  # door rail
    vent_x = bx + bw * 0.27
    parts += [floor_box("dark", vent_x, fz + 0.01, bw * 0.3, 0.02, 0.5 + k * 0.12, 0.56 + k * 0.12) for k in range(6)]
    n = max(4, int(bw / 0.2))
    parts += [floor_box("yellow" if k % 2 == 0 else "black", bx - bw / 2 + (k + 0.5) * bw / n, fz + 0.006, bw / n, 0.012, 0.12, 0.24)
              for k in range(n)]
    # Control cabinet on the right.
    cx, cz, cd = w / 2 - 0.3, 0.05, d * 0.55
    zf = cz + cd / 2
    parts += [floor_box("white", cx, cz, 0.55, cd, 0, 1.95), floor_box("dark", cx, cz, 0.57, cd + 0.02, 1.95, 2.0),
              floor_box("dark", cx, zf + 0.01, 0.46, 0.02, 1.25, 1.7), floor_box("hmi", cx, zf + 0.022, 0.4, 0.005, 1.29, 1.66),
              floor_box("yellow", cx, zf + 0.005, 0.16, 0.01, 0.78, 0.94),
              cyl("red", (cx, 0.86, zf + 0.04), 0.05, 0.05, axis="z", seg=14), cyl("red", (cx, 0.86, zf + 0.015), 0.03, 0.03, axis="z", seg=10)]
    parts += [cyl(col, (cx - 0.14 + k * 0.14, 1.1, zf + 0.015), 0.03, 0.03, axis="z", seg=10)
              for k, col in enumerate(("green", "yellow", "black"))]
    parts += [cyl("metal", (cx, 2.1, cz), 0.02, 0.2, seg=8), cyl("led_green", (cx, 2.24, cz), 0.055, 0.08, seg=12),
              cyl("led_yellow", (cx, 2.32, cz), 0.055, 0.08, seg=12), cyl("led_red", (cx, 2.40, cz), 0.055, 0.08, seg=12),
              cyl("dark", (cx, 2.45, cz), 0.05, 0.02, seg=12)]
    # Coolant / air lines from the back of the machine up to the ceiling trays.
    parts += [cyl("green", (bx + bw * 0.35, h + 0.6, -d / 2 + 0.1), 0.04, 1.2, seg=8),
              cyl("blue", (bx + bw * 0.42, h + 0.6, -d / 2 + 0.1), 0.03, 1.2, seg=8)]
    p["subs"] = [
        ("Kontrol Ekranı (HMI)", "Makinenin operatör ekranı. İşlem programı, eksen konumları ve alarm mesajları buradan "
         "izlenir; program başlatmadan önce doğru programın seçildiğini kontrol edin.", (cx, 1.47, zf + 0.04)),
        ("Acil Durdurma Butonu", "Kırmızı mantar buton. Basıldığında makinedeki tüm hareketler anında durur. Tehlike "
         "anında ilk müdahale budur; tekrar çalıştırmak için butonu çevirerek kilidini açın.", (cx, 0.86, zf + 0.08)),
        ("Koruma Kapısı", "Çalışma alanını kapatan sürgülü kapı. Kapı açıkken makine çalışmaz (emniyet kilidi); "
         "parça bağlarken ve sökerken iş mili durmuş olmalıdır.", (door_x, 1.3, fz + 0.08)),
        ("Sinyal Kulesi", "Makinenin durumunu gösterir: yeşil çalışıyor, sarı uyarı veya bekleme, kırmızı alarm/arıza.",
         (cx, 2.32, cz + 0.08)),
    ]
    return parts


def _robot_arm(p, w, d, h, m):
    """Six-axis industrial robot on a pedestal, gripper pointing forward-down (+z)."""
    S = np.array([0.0, 0.9, 0.0])
    a1, l1, a2, l2 = 62, 0.85, -28, 0.78
    E = S + l1 * np.array([0, math.sin(math.radians(a1)), math.cos(math.radians(a1))])
    W = E + l2 * np.array([0, math.sin(math.radians(a2)), math.cos(math.radians(a2))])
    parts = [floor_box("dark", 0, 0, 0.62, 0.62, 0, 0.3), floor_box("yellow", 0, 0, 0.66, 0.66, 0.0, 0.03),
             cyl(m, (0, 0.44, 0), 0.27, 0.2, seg=16), cyl("dark", (0, 0.56, 0), 0.22, 0.04, seg=16),
             cyl(m, (0, 0.7, 0), 0.2, 0.24, seg=14), box(m, (0, 0.86, -0.05), (0.34, 0.16, 0.3)),
             cyl("dark", S, 0.15, 0.46, axis="x", seg=14), cyl(m, S + [0.25, 0, 0], 0.12, 0.08, axis="x", seg=12),
             _beam(m, S, a1, l1, 0.2, 0.22), cyl("dark", E, 0.11, 0.36, axis="x", seg=12),
             cyl(m, E + [0.2, 0, 0], 0.09, 0.06, axis="x", seg=10),
             _beam(m, E, a2, l2, 0.15, 0.16), cyl("dark", W, 0.075, 0.22, axis="x", seg=10),
             box("metal", W + [0, -0.09, 0], (0.16, 0.06, 0.1)),
             box("dark", W + [-0.055, -0.18, 0], (0.025, 0.13, 0.06)), box("dark", W + [0.055, -0.18, 0], (0.025, 0.13, 0.06)),
             cyl("led_green", (0, 0.2, 0.315), 0.03, 0.02, axis="z", seg=8),
             _beam("dark", S + [0.13, 0.05, -0.05], a1, l1 * 0.8, 0.03, 0.03)]  # cable along the upper arm
    p["subs"] = [("Robot Tutucu (Gripper)", "Robotun parçayı kavrayan pnömatik tutucusu. Robot çalışırken hücreye "
                  "girilmez; bakım için robot önce güvenli konuma alınır ve enerjisi kesilir.", W + [0, -0.22, 0])]
    p["reach"] = float(W[2])
    return parts


def _control_panel(p, w, d, h, m):
    """Operator console: tilted desk with touch screen, buttons and E-stop, plus an upright monitor."""
    pivot = np.array([0.0, 0.95, -0.05])
    parts = [floor_box(m, 0, -0.05, w, d - 0.1, 0.08, 0.95), floor_box("dark", 0, -0.05, w - 0.05, d - 0.15, 0, 0.08),
             floor_box("dark", 0, d / 2 - 0.1, w - 0.1, 0.01, 0.3, 0.7),
             rot_x(box(m, (0, 0.975, -0.05), (w + 0.04, 0.05, d)), 20, pivot),
             rot_x(box("hmi", (-w * 0.15, 1.003, -0.05), (w * 0.5, 0.008, d * 0.6)), 20, pivot)]
    for k, col in enumerate(("green", "yellow", "black", "blue")):
        parts.append(rot_x(cyl(col, (w * 0.2 + (k % 2) * 0.1, 1.01, -0.15 + (k // 2) * 0.14), 0.025, 0.025, seg=10), 20, pivot))
    parts += [rot_x(box("yellow", (w * 0.38, 1.002, 0.12), (0.13, 0.008, 0.13)), 20, pivot),
              rot_x(cyl("red", (w * 0.38, 1.03, 0.12), 0.045, 0.05, seg=14), 20, pivot),
              floor_box("dark", 0, -d / 2 + 0.05, 0.06, 0.06, 0.95, 1.25), floor_box("dark", 0, -d / 2 + 0.07, 0.66, 0.05, 1.2, 1.62),
              floor_box("hmi", 0, -d / 2 + 0.097, 0.6, 0.005, 1.23, 1.59),
              cyl("led_green", (w / 2 - 0.08, 1.7, -d / 2 + 0.07), 0.035, 0.07, seg=10),
              cyl("metal", (w / 2 - 0.08, 1.35, -d / 2 + 0.07), 0.012, 0.6, seg=6)]
    p["subs"] = [
        ("Operatör Ekranı", "Hattın genel durumunu, üretim sayısını ve alarmları gösteren ekran.", (0, 1.42, -d / 2 + 0.12)),
        ("Dokunmatik Kumanda Ekranı", "Makine ve robot programlarının seçildiği, çevrimin başlatılıp durdurulduğu "
         "dokunmatik panel.", _rot_point((-w * 0.15, 1.03, -0.05), 20, pivot)),
        ("Panel Acil Stop", "Konsoldaki acil durdurma butonu: hücredeki makine, robot ve konveyörü birlikte durdurur.",
         _rot_point((w * 0.38, 1.08, 0.12), 20, pivot)),
    ]
    return parts


def _conveyor(p, w, d, h, m):
    parts = []
    for x in np.linspace(-w / 2 + 0.15, w / 2 - 0.15, max(2, int(w / 1.0) + 1)):
        parts += [floor_box("steel", x, sz * (d / 2 - 0.06), 0.06, 0.06, 0, h - 0.12) for sz in (-1, 1)]
        parts.append(floor_box("steel", x, 0, 0.05, d - 0.12, 0.25, 0.3))
        parts += [floor_box("dark", x, sz * (d / 2 - 0.06), 0.1, 0.1, 0, 0.02) for sz in (-1, 1)]
    parts += [floor_box(m, 0, sz * (d / 2 - 0.03), w, 0.06, h - 0.16, h + 0.02) for sz in (-1, 1)]
    parts.append(floor_box("rubber", 0, 0, w - 0.12, d - 0.12, h - 0.06, h - 0.02))
    parts += [cyl("metal", (sx * (w / 2 - 0.06), h - 0.07, 0), 0.06, d - 0.12, axis="z", seg=12) for sx in (-1, 1)]
    parts += [floor_box("dark", -w / 2 + 0.4, d / 2 + 0.13, 0.32, 0.24, h - 0.5, h - 0.2),
              cyl("metal", (-w / 2 + 0.4, h - 0.35, d / 2 + 0.27), 0.06, 0.06, axis="z", seg=10)]
    for x, s in ((-0.3, 0.36), (0.02, 0.44), (0.3, 0.3)):
        parts.append(floor_box("cardboard", x * w, 0, s, s * 0.8, h - 0.02, h - 0.02 + s * 0.7))
        parts.append(floor_box("wood", x * w, 0, 0.05, s * 0.8 + 0.004, h - 0.02 + s * 0.7 - 0.005, h - 0.02 + s * 0.7 + 0.002))
    parts += [floor_box("yellow", w / 2 - 0.2, sz * (d / 2 + 0.04), 0.05, 0.05, h, h + 0.55) for sz in (-1, 1)]
    parts += [floor_box("led_red", w / 2 - 0.2, sz * (d / 2 + 0.012), 0.02, 0.006, h + 0.1, h + 0.5) for sz in (-1, 1)]
    p["subs"] = [("Güvenlik Işık Perdesi", "Konveyör çıkışındaki ışık perdesi: ışın kesilirse bant otomatik durur.",
                  (w / 2 - 0.2, h + 0.4, d / 2 + 0.1))]
    return parts


def _workbench(p, w, d, h, m):
    parts = [floor_box("steel", sx * (w / 2 - 0.04), sz * (d / 2 - 0.04), 0.05, 0.05, 0, h - 0.05)
             for sx in (-1, 1) for sz in (-1, 1)]
    parts += [floor_box("wood", 0, 0, w, d, h - 0.05, h), floor_box("steel", 0, 0, w - 0.1, d - 0.1, 0.15, 0.18),
              floor_box("steel", -w / 2 + 0.02, -d / 2 + 0.02, 0.04, 0.04, h, h + 0.95),
              floor_box("steel", w / 2 - 0.02, -d / 2 + 0.02, 0.04, 0.04, h, h + 0.95),
              floor_box(m, 0, -d / 2 + 0.03, w, 0.02, h + 0.05, h + 0.95)]
    for k in range(7):
        x = -w / 2 + 0.2 + k * (w - 0.4) / 6
        parts.append(floor_box("dark" if k % 3 else "red", x, -d / 2 + 0.05, 0.04 + 0.03 * (k % 3), 0.02,
                               h + 0.35 + 0.05 * (k % 2), h + 0.7))
    parts += [floor_box("blue", w / 2 - 0.25, 0.1, 0.16, 0.24, h, h + 0.1), floor_box("dark", w / 2 - 0.25, 0.23, 0.16, 0.03, h + 0.1, h + 0.16),
              floor_box("dark", w / 2 - 0.25, 0.17, 0.16, 0.03, h + 0.1, h + 0.16),
              floor_box("red", -w / 2 + 0.35, 0.08, 0.45, 0.22, h, h + 0.2), floor_box("metal", -w / 2 + 0.35, 0.08, 0.25, 0.03, h + 0.2, h + 0.24),
              floor_box(m, w / 2 - 0.32, 0.0, 0.55, d - 0.1, 0.2, h - 0.06)]
    parts += [floor_box("metal", w / 2 - 0.32, d / 2 - 0.04, 0.2, 0.02, 0.35 + k * 0.17, 0.37 + k * 0.17) for k in range(3)]
    return parts


def _rack(p, w, d, h, m):
    parts = [floor_box(m, sx * (w / 2 - 0.04), sz * (d / 2 - 0.04), 0.08, 0.08, 0, h) for sx in (-1, 1) for sz in (-1, 1)]
    levels = [0.0, h * 0.36, h * 0.72]
    for y in levels[1:]:
        parts += [floor_box("orange", 0, sz * (d / 2 - 0.04), w, 0.06, y - 0.12, y) for sz in (-1, 1)]
    k = 0
    for y0 in levels:
        for x in (-w / 4, w / 4):
            stack = 0.45 + 0.2 * ((k * 7) % 3)
            parts += [floor_box("wood", x, 0, min(1.1, w / 2 - 0.15), d - 0.15, y0 + 0.01, y0 + 0.14),
                      floor_box("cardboard", x, 0, min(1.0, w / 2 - 0.25), d - 0.25, y0 + 0.14, y0 + 0.14 + stack)]
            k += 1
    parts += [floor_box("yellow", sx * (w / 2 - 0.04), d / 2 + 0.05, 0.12, 0.1, 0, 0.4) for sx in (-1, 1)]  # post guards
    return parts


def _pallet(p, w, d, h, m):
    parts = [floor_box("wood", 0, 0, w, d, 0.1, 0.14)] + [floor_box("wood", x, 0, 0.1, d, 0, 0.1) for x in (-w / 2 + 0.05, 0, w / 2 - 0.05)]
    for i, (x, z) in enumerate(((-w / 4, -d / 4), (w / 4, -d / 4), (-w / 4, d / 4), (w / 4, d / 4))):
        parts.append(floor_box(m if i % 3 == 0 else "cardboard", x, z, w / 2 - 0.04, d / 2 - 0.04, 0.14, 0.14 + (h - 0.14) * (0.6 if i == 3 else 1)))
    return parts


def _fence(p, w, d, h, m):
    parts = [floor_box(m, sx * (w / 2 - 0.03), 0, 0.06, 0.06, 0, h) for sx in (-1, 1)]
    parts += [floor_box("dark", sx * (w / 2 - 0.03), 0, 0.16, 0.16, 0, 0.01) for sx in (-1, 1)]
    parts += [floor_box(m, 0, 0, w - 0.06, 0.04, y, y + 0.04) for y in (0.15, h - 0.08)]
    n = int((w - 0.1) / 0.09)
    parts += [floor_box("dark", -w / 2 + 0.06 + (k + 0.5) * (w - 0.12) / n, 0, 0.012, 0.012, 0.19, h - 0.08) for k in range(n)]
    parts += [floor_box("yellow", 0, 0.02, 0.3, 0.005, 1.2, 1.45), floor_box("black", 0, 0.024, 0.08, 0.004, 1.26, 1.4)]
    return parts


def _extinguisher(p, w, d, h, m):
    return [floor_box("dark", 0, -d / 2 + 0.02, 0.12, 0.04, 0.5, 0.7),
            cyl("red", (0, 0.4, 0), 0.1, 0.6, seg=12), cyl("red", (0, 0.72, 0), 0.06, 0.04, seg=10),
            cyl("dark", (0, 0.78, 0), 0.03, 0.08, seg=8), floor_box("dark", 0.06, 0.02, 0.12, 0.025, 0.8, 0.83),
            floor_box("dark", 0.1, 0.05, 0.025, 0.025, 0.35, 0.78),
            floor_box("red", 0, -d / 2 + 0.01, 0.26, 0.01, 1.25, 1.6), floor_box("white", 0, -d / 2 + 0.017, 0.12, 0.004, 1.33, 1.52)]


def _industrial_parts(ha, hb, ceiling, placements):
    """Workshop shell: painted wall band, steel frame, clerestory windows, high-bay lamps, floor markings,
    a roll-up door and service pipes."""
    parts = []
    band = 1.4
    parts += [box("accent", (-ha + 0.01, band / 2, 0), (0.02, band, 2 * hb)), box("accent", (ha - 0.01, band / 2, 0), (0.02, band, 2 * hb)),
              box("accent", (0, band / 2, -hb + 0.01), (2 * ha, band, 0.02)), box("accent", (0, band / 2, hb - 0.01), (2 * ha, band, 0.02))]
    parts += [box("yellow", (-ha + 0.012, band + 0.03, 0), (0.024, 0.06, 2 * hb)), box("yellow", (ha - 0.012, band + 0.03, 0), (0.024, 0.06, 2 * hb)),
              box("yellow", (0, band + 0.03, -hb + 0.012), (2 * ha, 0.06, 0.024)), box("yellow", (0, band + 0.03, hb - 0.012), (2 * ha, 0.06, 0.024))]
    xs = np.linspace(-ha + 0.15, ha - 0.15, max(2, round(2 * ha / 6) + 1))
    for x in xs:  # columns and roof girders
        parts += [box("steel", (x, ceiling / 2, sz * (hb - 0.15)), (0.3, ceiling, 0.3)) for sz in (-1, 1)]
        parts += [box("steel", (x, ceiling - 0.3, 0), (0.12, 0.5, 2 * hb)), box("steel", (x, ceiling - 0.56, 0), (0.3, 0.04, 2 * hb))]
    for z in np.linspace(-hb + 1.0, hb - 1.0, 3):
        parts.append(box("steel", (0, ceiling - 0.1, z), (2 * ha, 0.14, 0.12)))
    if ceiling > 4.0:  # clerestory windows between the columns on the long walls
        y0, y1 = ceiling - 2.0, ceiling - 0.9
        for a, b in zip(xs[:-1], xs[1:]):
            mid, span = (a + b) / 2, b - a - 0.6
            for sz in (-1, 1):
                parts += [box("window_lit", (mid, (y0 + y1) / 2, sz * (hb - 0.015)), (span, y1 - y0, 0.02)),
                          box("steel", (mid, y0 - 0.05, sz * (hb - 0.05)), (span + 0.1, 0.1, 0.1))]
                parts += [box("dark", (mid - span / 2 + k * span / 4, (y0 + y1) / 2, sz * (hb - 0.03)), (0.05, y1 - y0, 0.03)) for k in range(5)]
    lamp_y = ceiling - 1.3
    for x in np.arange(-ha + 2.0, ha - 1.0, 4.0):
        for z in np.arange(-hb + 2.0, hb - 1.0, 4.0):
            parts += [cyl("dark", (x, (ceiling + lamp_y) / 2, z), 0.01, ceiling - lamp_y, seg=6),
                      cyl("steel", (x, lamp_y + 0.12, z), 0.16, 0.14, seg=12), cyl("white", (x, lamp_y, z), 0.34, 0.12, seg=16),
                      cyl("lamp", (x, lamp_y - 0.065, z), 0.3, 0.012, seg=16)]
    # Floor: walkway lines 1.3 m inside the walls.
    inset, lw, y = 1.3, 0.08, 0.002
    parts += [box("yellow", (0, y, sz * (hb - inset)), (2 * (ha - inset) + lw, 0.004, lw)) for sz in (-1, 1)]
    parts += [box("yellow", (sx * (ha - inset), y, 0), (lw, 0.004, 2 * (hb - inset))) for sx in (-1, 1)]
    # Hazard stripes around each big machine.
    for p in placements:
        if p["kind"] != "industrial_machine":
            continue
        hx, hz = _half(p) + 0.7
        cx, cz = p["centre"]
        for side in (-1, 1):
            n = int(2 * hx / 0.3)
            parts += [box("yellow" if k % 2 == 0 else "black", (cx - hx + (k + 0.5) * 2 * hx / n, y + 0.001, cz + side * hz), (2 * hx / n, 0.004, 0.12))
                      for k in range(n)]
            n = int(2 * hz / 0.3)
            parts += [box("yellow" if k % 2 == 0 else "black", (cx + side * hx, y + 0.001, cz - hz + (k + 0.5) * 2 * hz / n), (0.12, 0.004, 2 * hz / n))
                      for k in range(n)]
    # Roll-up door with bollards on the wall with the fewest objects; pipes on the opposite wall.
    load = {k: 0 for k in ((1, 0), (-1, 0), (0, 1), (0, -1))}
    for p in placements:
        c = p["centre"]
        load[min(load, key=lambda k: (ha - k[0] * c[0]) if k[0] else (hb - k[1] * c[1]))] += 1
    n = min(load, key=load.get)
    dw_, dh_ = 3.6, min(4.0, ceiling - 1.2)
    local = [floor_box("steel", sx * (dw_ / 2 + 0.12), 0, 0.24, 0.2, 0, dh_ + 0.3) for sx in (-1, 1)]
    local += [floor_box("steel", 0, 0, dw_ + 0.48, 0.2, dh_, dh_ + 0.3), floor_box("dark", 0, -0.2, dw_ + 0.3, 0.4, dh_ + 0.3, dh_ + 0.75)]
    local += [floor_box("metal" if k % 2 == 0 else "steel", 0, 0.02, dw_, 0.03, k * dh_ / 16, (k + 1) * dh_ / 16) for k in range(16)]
    local += [floor_box("yellow" if k % 2 == 0 else "black", -dw_ / 2 + (k + 0.5) * dw_ / 12, 0.04, dw_ / 12, 0.02, 0, 0.12) for k in range(12)]
    local += [cyl("yellow", (sx * (dw_ / 2 + 0.5), 0.5, 0.5), 0.08, 1.0, seg=10) for sx in (-1, 1)]
    local += _door({}, 1.0, 0.1, 2.1, "metal")
    local[-6:] = [(mat, v + [dw_ / 2 + 1.6, 0, 0], f) for mat, v, f in local[-6:]]
    centre = np.array([n[0] * ha, n[1] * hb], float)
    parts += [_place(part, math.atan2(-n[0], -n[1]), centre) for part in local]
    far = (-n[0], -n[1])
    run = 2 * hb - 0.6 if far[0] else 2 * ha - 0.6
    for k, col in enumerate(("green", "red", "blue")):
        yk = ceiling - 1.0 - k * 0.2
        if far[0]:
            parts.append(cyl(col, (far[0] * (ha - 0.25), yk, 0), 0.06, run, axis="z", seg=10))
        else:
            parts.append(cyl(col, (0, yk, far[1] * (hb - 0.25)), 0.06, run, axis="x", seg=10))
    return parts


# ---- home / living room models

def _sofa(p, w, d, h, m, seats=None):
    n = seats or max(2, min(3, round(w / 0.75)))
    arm, leg = (0.16, 0.1) if n > 1 else (0.14, 0.12)
    parts = [cyl("wood", (sx * (w / 2 - 0.08), leg / 2, sz * (d / 2 - 0.08)), 0.025, leg, seg=6)
             for sx in (-1, 1) for sz in (-1, 1)]
    parts += [floor_box(m, 0, 0, w, d, leg, 0.42),
              floor_box(m, 0, -d / 2 + 0.11, w - 2 * arm, 0.22, 0.42, h)]
    parts += [floor_box(m, sx * (w / 2 - arm / 2), 0, arm, d, 0.42, 0.62) for sx in (-1, 1)]
    cw = (w - 2 * arm) / n
    for i in range(n):
        x = -w / 2 + arm + (i + 0.5) * cw
        parts.append(floor_box(m, x, 0.06, cw - 0.025, d - 0.26, 0.42, 0.54))
        parts.append(rot_x(floor_box(m, x, -d / 2 + 0.28, cw - 0.03, 0.12, 0.54, h - 0.04), -8, (x, 0.54, -d / 2 + 0.28)))
    for sx in ((-1, 1) if n > 1 else (0,)):
        x = sx * (w / 2 - arm - 0.24)
        parts.append(rot_x(floor_box("pillow", x, -d / 2 + 0.4, 0.38, 0.11, 0.54, 0.88), -14, (x, 0.54, -d / 2 + 0.4)))
    return parts


def _armchair(p, w, d, h, m):
    return _sofa(p, w, d, h, m, seats=1)


def _coffee_table(p, w, d, h, m):
    parts = [floor_box("oak", 0, 0, w, d, h - 0.05, h), floor_box("oak", 0, 0, w - 0.1, d - 0.1, 0.1, 0.13)]
    parts += [floor_box("oak", sx * (w / 2 - 0.05), sz * (d / 2 - 0.05), 0.05, 0.05, 0, h - 0.05) for sx in (-1, 1) for sz in (-1, 1)]
    parts += [floor_box("book1", -w * 0.2, 0.02, 0.26, 0.19, h, h + 0.03), floor_box("book3", -w * 0.2, 0.0, 0.22, 0.17, h + 0.03, h + 0.05),
              cyl("white", (w * 0.22, h + 0.09, 0), 0.05, 0.18, seg=8), floor_box("book2", 0.05, 0, 0.3, 0.2, 0.13, 0.17)]
    return parts


def _tv_unit(p, w, d, h, m):
    parts = [floor_box("oak", 0, 0, w, d, 0.08, h)]
    parts += [floor_box("dark", sx * (w / 2 - 0.08), 0, 0.04, d - 0.1, 0, 0.08) for sx in (-1, 1)]
    n = max(3, round(w / 0.55))
    for i in range(n):
        x = -w / 2 + (i + 0.5) * w / n
        if i == n // 2:  # open niche with a media player
            parts += [floor_box("dark", x, d / 2 - 0.15, w / n - 0.05, 0.3, h * 0.5, h - 0.05),
                      floor_box("black", x, d / 2 - 0.12, w / n * 0.6, 0.2, h * 0.5, h * 0.5 + 0.06),
                      cyl("led_green", (x + w / n * 0.2, h * 0.5 + 0.03, d / 2 - 0.02), 0.006, 0.005, axis="z", seg=6)]
            parts.append(floor_box("dark", x, d / 2 + 0.004, w / n - 0.03, 0.006, 0.1, h * 0.47))
        else:
            parts.append(floor_box("dark", x + w / n / 2, d / 2 + 0.002, 0.008, 0.006, 0.1, h - 0.02))
    return parts


def _bookcase(p, w, d, h, m):
    parts = [floor_box("oak", sx * (w / 2 - 0.015), 0, 0.03, d, 0, h) for sx in (-1, 1)]
    parts += [floor_box("oak", 0, -d / 2 + 0.01, w, 0.02, 0, h), floor_box("oak", 0, 0, w, d, h - 0.03, h)]
    rng = np.random.default_rng(int(w * 1000) + int(h * 100))
    levels = 5
    step = (h - 0.03) / levels
    for k in range(levels):
        y0 = k * step
        parts.append(floor_box("oak", 0, 0, w - 0.06, d, y0, y0 + 0.025))
        x = -w / 2 + 0.05
        while x < w / 2 - 0.12:
            if rng.random() < 0.12:  # gap or a small object
                x += 0.08 + rng.random() * 0.1
                continue
            bw = 0.025 + rng.random() * 0.03
            bh = step * (0.55 + rng.random() * 0.3)
            parts.append(floor_box(f"book{rng.integers(1, 5)}", x + bw / 2, 0.02, bw, d - 0.08, y0 + 0.025, y0 + 0.025 + bh))
            x += bw + 0.004
    return parts


def _rug(p, w, d, h, m):
    parts = [floor_box(m, 0, 0, w, d, 0, 0.012)]
    b = 0.08
    parts += [floor_box("rug_border", 0, sz * (d / 2 - b / 2 - 0.05), w - 0.1, b, 0.012, 0.014) for sz in (-1, 1)]
    parts += [floor_box("rug_border", sx * (w / 2 - b / 2 - 0.05), 0, b, d - 0.1, 0.012, 0.014) for sx in (-1, 1)]
    return parts


def _plant(p, w, d, h, m):
    parts = [cyl("pot", (0, 0.16, 0), 0.17, 0.32, seg=10), cyl("dark", (0, 0.325, 0), 0.15, 0.01, seg=10),
             cyl("wood", (0, (0.3 + h) / 2, 0), 0.015, h - 0.3, seg=5)]
    for dx, dy, dz, r in ((0, 0, 0, 0.2), (0.13, -0.18, 0.05, 0.15), (-0.12, -0.12, -0.06, 0.15),
                          (0.03, -0.3, -0.12, 0.13), (-0.05, 0.1, 0.08, 0.12)):
        parts.append(cyl("leaf", (dx, h - 0.12 + dy, dz), r, 0.22, seg=6))
    return parts


def _floor_lamp(p, w, d, h, m):
    return [cyl("dark", (0, 0.015, 0), 0.16, 0.03, seg=14), cyl("metal", (0, h / 2, 0), 0.014, h, seg=6),
            cyl("lampshade", (0, h - 0.13, 0), 0.21, 0.3, seg=14), cyl("lamp", (0, h - 0.22, 0), 0.05, 0.06, seg=8)]


def _curtains(w, h, y0):
    top = min(y0 + h + 0.35, 2.7)
    parts = [cyl("metal", (0, top, 0.12), 0.015, w + 0.8, axis="x", seg=6)]
    for sx in (-1, 1):
        x = sx * (w / 2 + 0.12)
        for k in range(3):  # folds
            parts.append(floor_box("curtain", x + sx * (k - 1) * 0.09, 0.12 + (k % 2) * 0.03, 0.1, 0.05, 0.03, top - 0.03))
    return parts


# category -> (default w, d, h, (w min, w max), (h min, h max), placement)
SPECS = {
    "sofa": (2.0, 0.9, 0.85, (1.5, 2.6), (0.8, 0.9), "wall_near"),
    "armchair": (0.85, 0.85, 0.85, (0.75, 1.0), (0.8, 0.9), "free"),
    "coffee_table": (1.1, 0.6, 0.42, (0.8, 1.4), (0.38, 0.48), "free"),
    "tv_unit": (1.8, 0.45, 0.6, (1.2, 2.6), (0.5, 0.75), "wall"),
    "bookcase": (0.9, 0.35, 2.0, (0.7, 1.6), (1.6, 2.2), "wall"),
    "rug": (2.4, 1.7, 0.015, (1.6, 3.2), (0.015, 0.015), "free"),
    "plant": (0.45, 0.45, 1.1, (0.35, 0.6), (0.6, 1.4), "free"),
    "floor_lamp": (0.42, 0.42, 1.65, (0.42, 0.42), (1.5, 1.8), "free"),
    "hospital_bed": (0.95, 2.05, 0.95, (0.9, 1.05), (0.9, 1.0), "wall"),
    "operating_table": (0.6, 1.95, 0.97, (0.55, 0.65), (0.97, 0.97), "free"),
    "chair": (0.5, 0.5, 0.9, (0.45, 0.6), (0.8, 1.0), "free"),
    "table": (1.2, 0.7, 0.76, (0.7, 2.2), (0.72, 0.95), "wall_near"),
    "counter": (1.6, 0.6, 0.92, (0.8, 3.0), (0.88, 0.95), "wall"),
    "cabinet": (0.9, 0.5, 1.9, (0.5, 1.8), (1.4, 2.1), "wall"),
    "shelf": (1.0, 0.4, 1.8, (0.6, 1.8), (1.2, 2.0), "wall"),
    "surgical_light": (0.7, 0.7, 0.1, (0.55, 0.8), (0.1, 0.1), "ceiling"),
    "ceiling_light": (1.2, 0.6, 0.04, (0.6, 1.2), (0.04, 0.04), "ceiling"),
    "monitor": (0.6, 0.08, 0.4, (0.4, 1.2), (0.3, 0.7), "screen"),
    "iv_pole": (0.65, 0.65, 1.95, (0.65, 0.65), (1.95, 1.95), "free"),
    "cart": (0.65, 0.45, 0.92, (0.5, 0.9), (0.85, 1.0), "free"),
    "machine": (0.75, 0.65, 1.45, (0.55, 1.1), (1.1, 1.8), "wall_near"),
    "window": (1.6, 0.1, 1.3, (0.9, 3.2), (1.0, 1.6), "on_wall"),
    "door": (1.0, 0.1, 2.1, (0.9, 1.4), (2.05, 2.2), "on_wall"),
    "sink": (0.9, 0.55, 0.9, (0.6, 1.6), (0.88, 0.92), "wall"),
    "wall_panel": (0.8, 0.04, 0.6, (0.35, 1.8), (0.3, 1.1), "on_wall"),
    "bin": (0.38, 0.38, 0.55, (0.3, 0.5), (0.4, 0.75), "free"),
    "other": (0.6, 0.5, 0.9, (0.35, 1.4), (0.4, 1.6), "free"),
    "industrial_machine": (3.8, 2.1, 2.3, (3.0, 5.0), (2.0, 2.8), "center"),
    "robot_arm": (0.7, 0.7, 1.75, (0.7, 0.7), (1.75, 1.75), "free"),
    "control_panel": (1.0, 0.65, 1.6, (0.8, 1.4), (1.6, 1.6), "free"),
    "conveyor": (3.2, 0.75, 0.85, (2.0, 6.0), (0.85, 0.85), "free"),
    "workbench": (1.8, 0.75, 0.9, (1.2, 2.4), (0.9, 0.9), "wall"),
    "rack": (2.7, 1.1, 3.0, (2.0, 3.6), (2.4, 3.6), "wall"),
    "pallet": (1.2, 1.0, 1.2, (1.0, 1.3), (0.6, 1.6), "free"),
    "fence": (2.4, 0.06, 1.9, (1.0, 4.0), (1.9, 1.9), "free"),
    "extinguisher": (0.35, 0.25, 0.95, (0.35, 0.35), (0.95, 0.95), "wall"),
}

BUILDERS = {"hospital_bed": _bed, "operating_table": _operating_table, "chair": _chair, "table": _table,
            "counter": _counter, "cabinet": _cabinet, "shelf": _shelf, "iv_pole": _iv_pole, "cart": _cart,
            "machine": _machine, "door": _door, "sink": _sink, "bin": _bin, "other": _generic,
            "industrial_machine": _industrial_machine, "robot_arm": _robot_arm, "control_panel": _control_panel,
            "conveyor": _conveyor, "workbench": _workbench, "rack": _rack, "pallet": _pallet, "fence": _fence,
            "extinguisher": _extinguisher,
            "sofa": _sofa, "armchair": _armchair, "coffee_table": _coffee_table, "tv_unit": _tv_unit,
            "bookcase": _bookcase, "rug": _rug, "plant": _plant, "floor_lamp": _floor_lamp}


# --------------------------------------------------------------------------------------------- measuring

def _texture_colours(mesh, idx):
    tex = np.asarray(mesh.texture.convert("RGB"))
    h, w = tex.shape[:2]
    uv = mesh.uvs[idx]
    return tex[np.clip((uv[:, 1] * (h - 1)).astype(int), 0, h - 1), np.clip((uv[:, 0] * (w - 1)).astype(int), 0, w - 1)] / 255.0


def _room_frame(mesh, panorama, rng):
    """Dominant wall direction and room bounds (in the rotated frame) from the reconstructed points."""
    v = mesh.vertices
    mid = np.where((v[:, 1] > 0.3) & (v[:, 1] < 2.0))[0]
    if len(mid) > 40000:
        mid = rng.choice(mid, 40000, replace=False)
    xz = v[mid][:, [0, 2]]
    best = None
    for deg in np.arange(0, 90, 1.0):
        t = math.radians(deg)
        a = xz @ np.array([math.cos(t), math.sin(t)])
        b = xz @ np.array([-math.sin(t), math.cos(t)])
        area = np.ptp(np.percentile(a, [3, 97])) * np.ptp(np.percentile(b, [3, 97]))
        if best is None or area < best[0]:
            best = (area, t)
    theta = best[1]
    ex = np.array([math.cos(theta), 0, math.sin(theta)])
    ez = np.array([-math.sin(theta), 0, math.cos(theta)])
    a, b = xz @ ex[[0, 2]], xz @ ez[[0, 2]]
    a0, a1 = np.percentile(a, [2, 98])
    b0, b1 = np.percentile(b, [2, 98])
    cam = mesh.camera_position()
    ca, cb = cam @ ex, cam @ ez
    if not panorama:  # a normal photo does not see the wall behind the camera
        a0, a1 = min(a0, ca - 1.0), max(a1, ca + 1.0)
        b0, b1 = min(b0, cb - 1.0), max(b1, cb + 1.0)
    # Keep a sensible size: 3 m minimum, 14 m maximum per side.
    def fix(lo, hi):
        c, half = (lo + hi) / 2, np.clip((hi - lo) / 2, 1.5, 7.0)
        return c - half, c + half
    a0, a1 = fix(a0, a1)
    b0, b1 = fix(b0, b1)
    top = v[:, 1][v[:, 1] > 1.8]
    ceiling = float(np.clip(np.percentile(top, 90) if len(top) > 100 else 2.9, 2.6, 4.0))
    return ex, ez, (a0 + a1) / 2, (b0 + b1) / 2, (a1 - a0) / 2, (b1 - b0) / 2, ceiling


def _object_points_persp(image, depth, mesh, box_):
    from .mesh import _unproject
    x1, y1, x2, y2 = box_
    u, v = np.meshgrid(np.linspace(x1, x2, 28), np.linspace(y1, y2, 28))
    hh, ww = depth.shape
    ui, vi = np.clip(u.astype(int), 0, ww - 1).ravel(), np.clip(v.astype(int), 0, hh - 1).ravel()
    p = _unproject(u.ravel(), v.ravel(), depth[vi, ui], mesh.camera)
    world = p @ mesh.transform[:3, :3].T + mesh.transform[:3, 3]
    img = np.asarray(image.convert("RGB").resize((ww, hh)))
    return world, img[vi, ui] / 255.0


def _object_points_pano(image, mesh, o):
    size, fov = pano_mod.VIEW_SIZE, pano_mod.VIEW_FOV
    fl = (size / 2) / math.tan(math.radians(fov) / 2)
    c = (size - 1) / 2
    pitch = o.get("view_pitch", 0)
    r, u, f = pano_mod._axes(o["view_yaw"], pitch)
    x1, y1, x2, y2 = o["bbox"]
    px, py = np.meshgrid(np.linspace(x1, x2, 28), np.linspace(y1, y2, 28))
    d = ((px - c) / fl).ravel()[:, None] * r + (-(py - c) / fl).ravel()[:, None] * u + f
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    gh, gw = mesh.distance.shape[0] - 1, mesh.distance.shape[1] - 1
    mx, my = pano_mod._dir_to_equirect(d, gw, gh)
    dist = mesh.distance[np.clip(np.round(my + 0.5).astype(int), 0, gh), np.clip(np.round(mx + 0.5).astype(int), 0, gw)]
    world = (d * dist[:, None]) @ mesh.transform[:3, :3].T + mesh.transform[:3, 3]
    view = pano_mod.render_view(np.asarray(image.convert("RGB")), o["view_yaw"], pitch, size, fov)
    cols = view[np.clip(py.astype(int).ravel(), 0, size - 1), np.clip(px.astype(int).ravel(), 0, size - 1)] / 255.0
    return world, cols


# --------------------------------------------------------------------------------------------- scene

def build_scene(image, mesh, depth, objects, panorama, log=print, theme="clinic"):
    """Return (groups, palette, room, placements). groups = [(node name, [(material, V, F), ...]), ...]."""
    rng = np.random.default_rng(3)
    ex, ez, ca, cb, ha, hb, ceiling = _room_frame(mesh, panorama, rng)
    if theme == "clinic" and sum(o.get("kind") in HOME_KINDS for o in objects) >= 2:
        theme = "home"
        ceiling = float(np.clip(ceiling, 2.6, 2.85))  # depth overestimates high ceilings; homes are ~2.7 m
        for o in objects:
            o["title"] = HOME_TITLES.get(o.get("kind"), o["title"])
            if o.get("kind") == "surgical_light":  # no surgical lamps at home
                o["kind"], o["title"] = "floor_lamp", TURKISH["floor_lamp"]
            if o.get("kind") == "shelf":  # open wooden shelving with books, not a clinic shelf
                o["kind"] = "bookcase"
        log("  home setting recognised (living room theme)")

    def to_room(p):
        p = np.asarray(p, float)
        return np.stack([p[..., 0] * ex[0] + p[..., 2] * ex[2] - ca, p[..., 1], p[..., 0] * ez[0] + p[..., 2] * ez[2] - cb], -1)

    cam = to_room(mesh.camera_position())
    log(f"  room: {2 * ha:.1f} m x {2 * hb:.1f} m, ceiling {ceiling:.2f} m")

    # Room colours from the reconstructed surface.
    v = to_room(mesh.vertices)
    sel = rng.choice(len(v), min(len(v), 60000), replace=False)
    vs = v[sel]
    near_wall = np.minimum(ha - np.abs(vs[:, 0]), hb - np.abs(vs[:, 2])) < 0.35
    cols = _texture_colours(mesh, sel)

    def median_col(mask, default):
        return np.median(cols[mask], 0) if mask.sum() > 200 else np.array(default)

    pal = Palette()
    wall = _tidy(median_col(near_wall & (vs[:, 1] > 0.4) & (vs[:, 1] < 2.2), (0.8, 0.82, 0.82)), 0.55, 0.9, 0.7)
    floor = _tidy(median_col(vs[:, 1] < 0.05, (0.7, 0.75, 0.78)), 0.35, 0.85, 0.8)
    ceil_c = _tidy(median_col(vs[:, 1] > ceiling - 0.2, (0.92, 0.92, 0.92)), 0.75, 0.95, 0.5)
    common_materials(pal, wall, floor, ceil_c)
    pal.add("floor_line", floor * 0.82, roughness=0.6)

    # Measure and place every object.
    placements = []
    for i, o in enumerate(objects):
        kind = o.get("kind") or "other"
        dw, dd, dh, (wmin, wmax), (hmin, hmax), mode = SPECS.get(kind, SPECS["other"])
        try:
            if panorama:
                pts, pc = _object_points_pano(image, mesh, o)
            else:
                pts, pc = _object_points_persp(image, depth, mesh, o["bbox"])
        except Exception as exc:
            log(f"  {o.get('title')}: could not be measured ({exc})")
            continue
        pts = to_room(pts)
        dist = np.linalg.norm(pts[:, [0, 2]] - cam[[0, 2]], axis=1)
        med = np.median(dist)
        keep = (dist <= med * 1.08) & (dist >= np.percentile(dist, 3))
        if mode == "ceiling":  # thin hanging lamps: most of their box is the wall behind them
            keep = dist <= np.percentile(dist, 20)
        if keep.sum() < 20:
            keep = np.ones(len(pts), bool)
        fp, fc = pts[keep], pc[keep]
        front = np.median(fp[:, [0, 2]], 0)
        view = front - cam[[0, 2]]
        along_a = abs(view[0]) >= abs(view[1])  # looking mostly along the room's x axis
        width_axis = 1 if along_a else 0
        meas_w = float(np.ptp(np.percentile(fp[:, [0, 2]][:, width_axis], [10, 90]))) * 1.15
        top = float(np.percentile(fp[:, 1], 95))
        bottom = float(np.percentile(fp[:, 1], 5))
        w = float(np.clip(meas_w, wmin, wmax)) if meas_w > 0.05 else dw
        h = float(np.clip(top - (0 if mode in ("wall", "wall_near", "free") else bottom), hmin, hmax))
        d = dd
        if kind in ("table", "counter", "cabinet", "shelf", "sink", "other", "machine") and w > 1.0:
            d = max(dd, min(0.9, w * 0.45)) if kind == "table" else dd
        colour = _tidy(np.median(fc, 0), 0.22, 0.88, 1.15)
        mat = pal.add(f"obj{i}", colour, roughness=0.55)

        # Position: push the visible front back by half the depth, along the view axis.
        unit = np.sign(view) if np.all(view != 0) else np.array([1.0, 1.0])
        centre = front.copy()
        if along_a:
            centre[0] += unit[0] * d / 2
        else:
            centre[1] += unit[1] * d / 2
        # Default orientation: facing the camera, aligned to the room axes.
        facing = np.array([-unit[0], 0.0]) if along_a else np.array([0.0, -unit[1]])
        if kind in ("hospital_bed", "operating_table", "iv_pole"):
            w, d = dw, dd  # standard sizes; the photo often shows the long side
        walls = {(1, 0): ha - centre[0], (-1, 0): ha + centre[0], (0, 1): hb - centre[1], (0, -1): hb + centre[1]}
        normal, gap = min(walls.items(), key=lambda kv: kv[1])
        on_wall = mode == "on_wall" or (mode == "screen" and top > 1.5 and gap < 1.0)
        back_to_wall = mode == "wall" or (mode == "wall_near" and gap < 1.1) or (kind == "hospital_bed" and gap < 1.6)
        if on_wall or back_to_wall:
            n = np.array(normal, float)
            facing = -n
            depth_here = 0.0 if on_wall else d
            if n[0]:
                centre[0] = n[0] * (ha - depth_here / 2 - (0.0 if on_wall else 0.02))
            else:
                centre[1] = n[1] * (hb - depth_here / 2 - (0.0 if on_wall else 0.02))
        placements.append({"i": i, "kind": kind, "w": w, "d": d, "h": h, "top": top, "bottom": bottom, "mat": mat,
                           "centre": centre, "facing": facing, "on_wall": on_wall, "fixed": on_wall or back_to_wall,
                           "title": o.get("title", kind)})

    placements = resolve(placements, ha, hb, log)
    groups = assemble(placements, pal, ha, hb, ceiling, wall, theme, log)
    room = {"half": (ha, hb), "ceiling": ceiling, "camera": cam, "theme": theme}
    return groups, pal, room, placements


def resolve(placements, ha, hb, log=print):
    """Merge duplicates, push overlapping floor objects apart and keep everything inside the room."""
    # The same large object is often found from two or three viewing directions at slightly different
    # depths: merge objects of the same kind whose footprints would overlap (keep the first, i.e. nearest).
    merged = []
    for p in placements:
        reach = 0.6 * max(p["w"], p["d"])
        twin = next((q for q in merged if q["kind"] == p["kind"] and (
            p["kind"] == "operating_table"  # an operating room has one table
            or np.linalg.norm(q["centre"] - p["centre"]) < reach + 0.6 * max(q["w"], q["d"]))), None)
        if twin is None:
            merged.append(p)
    if len(merged) < len(placements):
        log(f"  {len(placements) - len(merged)} repeated objects merged")
    placements = merged

    # Keep floor objects from overlapping (simple push apart of the movable ones) and inside the room.
    floor_items = [p for p in placements if p["kind"] not in ("surgical_light", "ceiling_light", "window", "door",
                                                                "wall_panel", "rug") and not p["on_wall"]]
    for p in placements:  # a rug lies under the furniture: just keep it inside the room
        if p["kind"] == "rug":
            hx, hz = _half(p)
            p["centre"][0] = np.clip(p["centre"][0], -ha + hx + 0.3, ha - hx - 0.3)
            p["centre"][1] = np.clip(p["centre"][1], -hb + hz + 0.3, hb - hz - 0.3)
    for _ in range(40):
        moved = False
        for a_i, pa in enumerate(floor_items):
            for pb in floor_items[a_i + 1:]:
                ra, rb = _half(pa), _half(pb)
                delta = pb["centre"] - pa["centre"]
                over = ra + rb - np.abs(delta)
                if np.all(over > 0):
                    k = int(np.argmin(over))
                    push = np.zeros(2)
                    push[k] = (over[k] + 0.05) * (1 if delta[k] >= 0 else -1)
                    if pb["fixed"] and not pa["fixed"]:
                        pa["centre"] -= push
                    elif pa["fixed"] and not pb["fixed"]:
                        pb["centre"] += push
                    else:
                        pa["centre"] -= push / 2
                        pb["centre"] += push / 2
                    moved = True
        for p in floor_items:
            hx, hz = _half(p)
            p["centre"][0] = np.clip(p["centre"][0], -ha + hx + 0.02, ha - hx - 0.02)
            p["centre"][1] = np.clip(p["centre"][1], -hb + hz + 0.02, hb - hz - 0.02)
        if not moved:
            break
    for p in placements:
        if p["kind"] in ("surgical_light", "ceiling_light"):
            p["centre"][0] = np.clip(p["centre"][0], -ha + 0.8, ha - 0.8)
            p["centre"][1] = np.clip(p["centre"][1], -hb + 0.8, hb - 0.8)

    return placements


def assemble(placements, pal, ha, hb, ceiling, wall, theme="clinic", log=print):
    """Room shell plus one model per placement. Returns [(node name, parts), ...]."""
    # Accent wall colour: the most saturated object colour, darkened (like a teal ward panel).
    obj_cols = [pal.mats[p["mat"]][0] for p in placements]
    sat = [colorsys.rgb_to_hsv(*c)[1] for c in obj_cols]
    accent = _tidy(obj_cols[int(np.argmax(sat))], 0.25, 0.4, 1.2) if obj_cols and max(sat) > 0.2 else (0.07, 0.29, 0.32)
    if theme == "industrial":
        accent = (0.22, 0.3, 0.36)  # painted lower wall band of a workshop
    pal.add("accent", accent, roughness=0.7)

    # Models.
    groups = [("Room", _room_parts(ha, hb, ceiling, placements, theme))]
    for p in placements:
        kind, w, d, h, m = p["kind"], p["w"], p["d"], p["h"], p["mat"]
        if kind == "surgical_light":
            local = _surgical_light(p, w, d, h, m, ceiling, float(np.clip(min(p["bottom"], 2.2), 1.7, ceiling - 0.4)))
            p["anchor_y"] = float(np.clip(min(p["bottom"], 2.2), 1.7, ceiling - 0.4))
        elif kind == "ceiling_light":
            local = _ceiling_light(p, w, d, h, m, ceiling)
            p["anchor_y"] = ceiling - 0.1
        elif kind == "monitor":
            p["wall"] = p["on_wall"]
            mtop = float(np.clip(p["top"], 1.0, ceiling - 0.3)) if p["on_wall"] else float(np.clip(p["top"], 1.1, 1.7))
            local = _monitor(p, w, d, h, m, mtop)
            p["anchor_y"] = mtop + 0.1
        elif kind == "window":
            y0 = float(np.clip(p["bottom"], 0.8, ceiling - h - 0.2))
            local = _window(p, w, d, h, m, y0)
            if theme == "home":
                local += _curtains(w, h, y0)
            p["anchor_y"] = y0 + h / 2
        elif kind == "wall_panel":
            y0 = float(np.clip(p["bottom"], 0.6, ceiling - h - 0.2))
            local = _wall_panel(p, w, d, h, m, y0)
            p["anchor_y"] = y0 + h + 0.1
        else:
            local = BUILDERS.get(kind, _generic)(p, w, d, h, m)
            p["anchor_y"] = h + 0.15
        yaw = math.atan2(p["facing"][0], p["facing"][1])
        groups.append((p["title"], [_place(part, yaw, p["centre"]) for part in local]))
        # Interactive sub-parts (screen, emergency stop, gripper ...) become their own hotspots.
        p["subs_world"] = [(t, desc, _place(("", np.array([pt], float), np.zeros((0, 3), np.uint32)), yaw, p["centre"])[1][0])
                           for t, desc, pt in p.get("subs", [])]
    if theme == "industrial":
        groups.append(("Building", _industrial_parts(ha, hb, ceiling, placements)))
    elif not any(p["kind"] == "door" for p in placements):
        # Every training room needs a way in: put a door on the wall with the fewest objects.
        load = {k: 0 for k in ((1, 0), (-1, 0), (0, 1), (0, -1))}
        for p in placements:
            c = p["centre"]
            load[min(load, key=lambda k: (ha - k[0] * c[0]) if k[0] else (hb - k[1] * c[1]))] += 10 if p["on_wall"] else 1
        n = min(load, key=load.get)
        along = hb if n[0] else ha
        offset = 0.4 * along
        centre = np.array([n[0] * ha, n[1] * hb], float) + (np.array([0, offset]) if n[0] else np.array([offset, 0]))
        groups.append(("Door", [_place(part, math.atan2(-n[0], -n[1]), centre) for part in _door({}, 1.0, 0.1, 2.1, "door")]))
        pal.add("door", _tidy(wall * 0.8, 0.4, 0.75), roughness=0.6)
    log(f"  {len(placements)} objects modelled")
    return groups




def common_materials(pal, wall, floor, ceil_c):
    pal.add("wall", wall, roughness=0.9)
    pal.add("floor", floor, roughness=0.55)
    pal.add("ceiling", ceil_c, roughness=0.9, emissive=tuple(_lin(ceil_c) * 0.35))  # lights rarely reach it
    pal.add("base", wall * 0.55, roughness=0.7)
    pal.add("white", (0.86, 0.88, 0.88), roughness=0.45)
    pal.add("metal", (0.62, 0.66, 0.69), metallic=0.6, roughness=0.35)
    pal.add("dark", (0.16, 0.18, 0.2), roughness=0.6)
    pal.add("rubber", (0.05, 0.06, 0.07), roughness=0.85)
    pal.add("wood", (0.5, 0.36, 0.22), roughness=0.6)
    pal.add("frame", (0.82, 0.84, 0.85), metallic=0.2, roughness=0.4)
    pal.add("screen", (0.03, 0.08, 0.1), roughness=0.2, emissive=(0.02, 0.16, 0.2))
    pal.add("glass", (0.55, 0.74, 0.83), roughness=0.2, emissive=(0.14, 0.19, 0.21))
    pal.add("lamp", (0.95, 0.95, 0.9), roughness=0.3, emissive=(0.9, 0.9, 0.85))
    for name, rgb, metal, rough, emis in [
            ("yellow", (0.95, 0.74, 0.08), 0, 0.5, None), ("black", (0.06, 0.06, 0.07), 0, 0.6, None),
            ("red", (0.78, 0.1, 0.08), 0, 0.45, None), ("green", (0.15, 0.62, 0.25), 0, 0.45, None),
            ("orange", (0.95, 0.42, 0.06), 0, 0.45, None), ("steel", (0.34, 0.4, 0.46), 0.5, 0.45, None),
            ("blue", (0.12, 0.3, 0.62), 0.1, 0.5, None), ("cardboard", (0.72, 0.55, 0.34), 0, 0.85, None),
            ("led_red", (0.9, 0.1, 0.05), 0, 0.3, (0.8, 0.05, 0.02)), ("led_yellow", (0.95, 0.75, 0.1), 0, 0.3, (0.8, 0.6, 0.05)),
            ("led_green", (0.1, 0.85, 0.3), 0, 0.3, (0.05, 0.7, 0.2)), ("hmi", (0.05, 0.12, 0.2), 0, 0.2, (0.08, 0.32, 0.55)),
            ("window_lit", (0.6, 0.78, 0.86), 0, 0.2, (0.3, 0.38, 0.42)), ("concrete", (0.52, 0.53, 0.52), 0, 0.85, None),
            ("oak", (0.68, 0.5, 0.32), 0, 0.6, None), ("pillow", (0.9, 0.58, 0.2), 0, 0.85, None),
            ("lampshade", (0.96, 0.9, 0.76), 0, 0.7, (0.55, 0.48, 0.32)), ("pot", (0.86, 0.83, 0.78), 0, 0.6, None),
            ("leaf", (0.22, 0.5, 0.22), 0, 0.7, None), ("rug_border", (0.5, 0.46, 0.4), 0, 0.95, None),
            ("curtain", (0.88, 0.85, 0.78), 0, 0.9, None), ("floor_line", (0.4, 0.3, 0.2), 0, 0.7, None),
            ("book1", (0.62, 0.16, 0.13), 0, 0.7, None), ("book2", (0.16, 0.3, 0.55), 0, 0.7, None),
            ("book3", (0.86, 0.76, 0.55), 0, 0.7, None), ("book4", (0.2, 0.45, 0.35), 0, 0.7, None)]:
        pal.add(name, rgb, metallic=metal, roughness=rough, emissive=emis)


def _half(p):
    """Half footprint along the room axes."""
    w, d = p["w"], p["d"]
    if abs(p["facing"][0]) > 0.5:
        w, d = d, w
    return np.array([w / 2, d / 2])


def _place(part, yaw, centre):
    mat, v, f = part
    c, s = math.cos(yaw), math.sin(yaw)
    x = v[:, 0] * c + v[:, 2] * s
    z = -v[:, 0] * s + v[:, 2] * c
    return mat, np.stack([x + centre[0], v[:, 1], z + centre[1]], 1), f


def _room_parts(ha, hb, ceiling, placements, theme="clinic"):
    t = 0.1
    parts = [box("floor", (0, -0.025, 0), (2 * ha + 2 * t, 0.05, 2 * hb + 2 * t)),
             box("ceiling", (0, ceiling + 0.025, 0), (2 * ha + 2 * t, 0.05, 2 * hb + 2 * t)),
             box("wall", (-ha - t / 2, ceiling / 2, 0), (t, ceiling, 2 * hb)), box("wall", (ha + t / 2, ceiling / 2, 0), (t, ceiling, 2 * hb)),
             box("wall", (0, ceiling / 2, -hb - t / 2), (2 * ha + 2 * t, ceiling, t)), box("wall", (0, ceiling / 2, hb + t / 2), (2 * ha + 2 * t, ceiling, t))]
    # Skirting boards.
    parts += [box("base", (-ha + 0.006, 0.05, 0), (0.012, 0.1, 2 * hb)), box("base", (ha - 0.006, 0.05, 0), (0.012, 0.1, 2 * hb)),
              box("base", (0, 0.05, -hb + 0.006), (2 * ha, 0.1, 0.012)), box("base", (0, 0.05, hb - 0.006), (2 * ha, 0.1, 0.012))]
    if theme == "industrial":
        return parts  # the rest of a workshop shell comes from _industrial_parts
    if theme == "home":
        # Parquet lines, white skirting, round recessed downlights.
        n = int(2 * ha / 0.2)
        parts += [box("floor_line", (-ha + (i + 0.5) * 2 * ha / n, 0.0005, 0), (0.008, 0.002, 2 * hb)) for i in range(1, n)]
        parts += [box("white", (-ha + 0.008, 0.06, 0), (0.016, 0.12, 2 * hb)), box("white", (ha - 0.008, 0.06, 0), (0.016, 0.12, 2 * hb)),
                  box("white", (0, 0.06, -hb + 0.008), (2 * ha, 0.12, 0.016)), box("white", (0, 0.06, hb - 0.008), (2 * ha, 0.12, 0.016))]
        nx, nz = max(2, int(2 * ha / 1.8)), max(2, int(2 * hb / 1.8))
        parts += [cyl("lamp", (-ha + (i + 0.5) * 2 * ha / nx, ceiling - 0.005, -hb + (k + 0.5) * 2 * hb / nz), 0.07, 0.01, seg=12)
                  for i in range(nx) for k in range(nz)]
        return parts
    # Wall protection rail in the accent colour, as in hospital corridors and wards.
    parts += [box("accent", (-ha + 0.015, 1.0, 0), (0.03, 0.14, 2 * hb)), box("accent", (ha - 0.015, 1.0, 0), (0.03, 0.14, 2 * hb)),
              box("accent", (0, 1.0, -hb + 0.015), (2 * ha, 0.14, 0.03)), box("accent", (0, 1.0, hb - 0.015), (2 * ha, 0.14, 0.03))]
    # Ceiling light panels on a grid, skipping places taken by detected lights.
    taken = [p["centre"] for p in placements if p["kind"] in ("surgical_light", "ceiling_light")]
    nx, nz = max(1, int(2 * ha / 2.4)), max(1, int(2 * hb / 2.4))
    for i in range(nx):
        for k in range(nz):
            x, z = -ha + (i + 0.5) * 2 * ha / nx, -hb + (k + 0.5) * 2 * hb / nz
            if any(np.hypot(x - c[0], z - c[1]) < 0.9 for c in taken):
                continue
            parts += [box("white", (x, ceiling - 0.015, z), (1.24, 0.03, 0.64)), box("lamp", (x, ceiling - 0.031, z), (1.2, 0.004, 0.6))]
    # Accent panel and a medical gas rail behind the bed, like a real ward.
    beds = [p for p in placements if p["kind"] == "hospital_bed" and p["fixed"]]
    for p in beds[:2]:
        n = -p["facing"]
        if abs(n[0]) > 0.5:
            x = n[0] * (ha - 0.004)
            parts += [box("accent", (x, 1.25, p["centre"][1]), (0.008, 2.1, 2.6)),
                      box("white", (x - n[0] * 0.04, 1.45, p["centre"][1]), (0.06, 0.16, 2.2))]
        else:
            z = n[1] * (hb - 0.004)
            parts += [box("accent", (p["centre"][0], 1.25, z), (2.6, 2.1, 0.008)),
                      box("white", (p["centre"][0], 1.45, z - n[1] * 0.04), (2.2, 0.16, 0.06))]
    return parts


# --------------------------------------------------------------------------------------------- GLB

def write_glb(groups, palette, path, name="LowPolyScene"):
    """One node per object, one primitive per material, flat normals (faceted low-poly look)."""
    if "accent" not in palette.mats:
        palette.add("accent", (0.07, 0.29, 0.32), roughness=0.7)
    mat_index = {n: i for i, n in enumerate(palette.mats)}
    blobs, views, accessors, meshes, nodes = [], [], [], [], []
    offset = 0

    def add_view(data, target):
        nonlocal offset
        views.append({"buffer": 0, "byteOffset": offset, "byteLength": len(data), "target": target})
        blobs.append(data)
        offset += len(data)
        pad = (-len(data)) % 4
        if pad:
            blobs.append(b"\x00" * pad)
            offset += pad
        return len(views) - 1

    for node_name, parts in groups:
        by_mat = {}
        for mat, v, f in parts:
            by_mat.setdefault(mat, []).append((v, f))
        prims = []
        for mat, items in by_mat.items():
            tri = np.concatenate([v[f] for v, f in items]).reshape(-1, 3, 3)  # de-indexed: flat shading
            n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
            n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
            pos = tri.reshape(-1, 3).astype("<f4")
            nor = np.repeat(n, 3, axis=0).astype("<f4")
            ind = np.arange(len(pos), dtype="<u4")
            pv, nv, iv = add_view(pos.tobytes(), 34962), add_view(nor.tobytes(), 34962), add_view(ind.tobytes(), 34963)
            accessors += [{"bufferView": pv, "componentType": 5126, "count": len(pos), "type": "VEC3",
                           "min": pos.min(0).tolist(), "max": pos.max(0).tolist()},
                          {"bufferView": nv, "componentType": 5126, "count": len(pos), "type": "VEC3"},
                          {"bufferView": iv, "componentType": 5125, "count": len(ind), "type": "SCALAR"}]
            a = len(accessors)
            prims.append({"attributes": {"POSITION": a - 3, "NORMAL": a - 2}, "indices": a - 1, "material": mat_index[mat]})
        meshes.append({"name": node_name, "primitives": prims})
        nodes.append({"name": node_name, "mesh": len(meshes) - 1})

    materials = []
    for mname, (rgb, metallic, rough, emissive) in palette.mats.items():
        m = {"name": mname, "doubleSided": True,
             "pbrMetallicRoughness": {"baseColorFactor": [*map(float, _lin(rgb)), 1.0], "metallicFactor": float(metallic),
                                      "roughnessFactor": float(rough)}}
        if emissive is not None:
            m["emissiveFactor"] = [float(x) for x in emissive]
        materials.append(m)
    root = {"asset": {"version": "2.0", "generator": "photo2scene lowpoly"},
            "scene": 0, "scenes": [{"name": name, "nodes": [len(nodes)]}],
            "nodes": nodes + [{"name": name, "children": list(range(len(nodes)))}],
            "meshes": meshes, "materials": materials, "accessors": accessors, "bufferViews": views,
            "buffers": [{"byteLength": offset}]}
    js = json.dumps(root, separators=(",", ":")).encode("utf-8")
    js += b" " * ((-len(js)) % 4)
    binary = b"".join(blobs)
    total = 12 + 8 + len(js) + 8 + len(binary)
    with open(path, "wb") as fh:
        fh.write(struct.pack("<III", 0x46546C67, 2, total))
        fh.write(struct.pack("<II", len(js), 0x4E4F534A) + js)
        fh.write(struct.pack("<II", len(binary), 0x004E4942) + binary)
