"""Draw numbered hotspot pins (from blender/report_shots.py output) onto the rendered snapshots.

python tools/draw_pins.py <prefix> [<out_dir>]   ->  <out_dir>/<name>_<zone>_pins.jpg
"""
import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

prefix = sys.argv[1]
out_dir = sys.argv[2] if len(sys.argv) > 2 else os.path.dirname(prefix)
data = json.load(open(prefix + ".json", encoding="utf-8"))
_FONTS = os.path.join(os.environ.get("WINDIR", ""), "Fonts") if os.environ.get("WINDIR") else ""
font = ImageFont.truetype(os.path.join(_FONTS, "arialbd.ttf") if _FONTS else "arialbd.ttf", 17)
small = ImageFont.truetype(os.path.join(_FONTS, "arial.ttf") if _FONTS else "arial.ttf", 15)
for zid, shot in data["shots"].items():
    im = Image.open(shot["png"]).convert("RGB")
    d = ImageDraw.Draw(im, "RGBA")
    for p in shot["pins"]:
        x, y, r = p["x"], p["y"], 14
        d.ellipse([x - r - 3, y - r - 3, x + r + 3, y + r + 3], fill=(255, 255, 255, 230))
        d.ellipse([x - r, y - r, x + r, y + r], fill=(30, 64, 175, 255))
        t = str(p["n"])
        bb = d.textbbox((0, 0), t, font=font)
        d.text((x - (bb[2] - bb[0]) / 2 - bb[0], y - (bb[3] - bb[1]) / 2 - bb[1]), t, font=font, fill="white")
        lb = d.textbbox((0, 0), p["title"], font=small)
        lx, ly = x + r + 6, y - (lb[3] - lb[1]) / 2 - 3
        d.rounded_rectangle([lx - 4, ly - 2, lx + lb[2] + 4, ly + lb[3] + 4], 4, fill=(15, 23, 42, 190))
        d.text((lx, ly), p["title"], font=small, fill="white")
    name = os.path.basename(prefix)
    out = os.path.join(out_dir, f"{name}_{zid}_pins.jpg")
    im.save(out, quality=88)
    print(out, len(shot["pins"]))
