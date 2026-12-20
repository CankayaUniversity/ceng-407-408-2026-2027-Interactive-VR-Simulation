"""Hotspot suggestions from a local vision-language model served by Ollama (127.0.0.1 only)."""
import base64
import io
import json
import re
import subprocess
import time
import urllib.request

import requests
from PIL import Image

OLLAMA_URL = "http://127.0.0.1:11434"
DEFAULT_MODEL = "qwen2.5vl:3b"
SIDE = 896  # Qwen2.5-VL uses 28 px patches; a fixed size keeps box coordinates predictable.

SCHEMA = {
    "type": "object",
    "properties": {
        "scene_title": {"type": "string"},
        "scene_summary": {"type": "string"},
        "objects": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "title": {"type": "string"},
                    "description": {"type": "string"},
                    "bbox_2d": {"type": "array", "items": {"type": "number"}},
                    "category": {"type": "string"},
                },
                "required": ["title", "description", "bbox_2d"],
            },
        },
    },
    "required": ["scene_title", "scene_summary", "objects"],
}

# English first: the 3B model names objects far more accurately in English; to_turkish() translates afterwards.
PROMPT = (
    "You prepare an interactive training environment from this photo.{context} "
    "Find up to {n} distinct, important physical objects or equipment a trainee should learn about "
    "(devices, controls, furniture, tools, panels). Use the standard professional name of each item. "
    "Each object must be a single item, never the whole room, a wall or the floor, and never the same "
    "item twice. For each object give: a short title in English (max 4 words), a one- or two-sentence "
    "training description in English (what it is and what it is used for), and its bounding box bbox_2d "
    "as [x1, y1, x2, y2] in pixel coordinates of this {w}x{h} image, and category: one of "
    "hospital_bed, operating_table, chair, table, counter, cabinet, shelf, surgical_light, ceiling_light, monitor, "
    "iv_pole, cart, machine, window, door, sink, wall_panel, bin, other. Also give scene_title (max 5 words) "
    "and scene_summary (one sentence). Answer only with JSON."
)


_OBJECT = re.compile(r'\{\s*"title"\s*:\s*"((?:[^"\\]|\\.)*)"\s*,\s*"description"\s*:\s*"((?:[^"\\]|\\.)*)"\s*,'
                     r'\s*"bbox_2d"\s*:\s*\[([^\]]*)\]\s*(?:,\s*"category"\s*:\s*"([^"]*)"\s*)?\}')


def _parse(text: str):
    """Parse the model's JSON; if it was cut off, keep every complete object."""
    try:
        return json.loads(text)
    except Exception:
        pass
    objects = []
    for title, desc, box, category in _OBJECT.findall(text or ""):
        try:
            objects.append({"title": json.loads(f'"{title}"'), "description": json.loads(f'"{desc}"'),
                            "bbox_2d": [float(v) for v in box.split(",")], "category": category})
        except Exception:
            continue
    st = re.search(r'"scene_title"\s*:\s*"((?:[^"\\]|\\.)*)"', text or "")
    ss = re.search(r'"scene_summary"\s*:\s*"((?:[^"\\]|\\.)*)"', text or "")
    if not objects:
        return None
    return {"scene_title": st.group(1) if st else "", "scene_summary": ss.group(1) if ss else "", "objects": objects}


def _iou(a, b):
    ix = max(0.0, min(a[2], b[2]) - max(a[0], b[0]))
    iy = max(0.0, min(a[3], b[3]) - max(a[1], b[1]))
    inter = ix * iy
    union = (a[2] - a[0]) * (a[3] - a[1]) + (b[2] - b[0]) * (b[3] - b[1]) - inter
    return inter / union if union > 0 else 0.0


def ollama_up() -> bool:
    try:
        urllib.request.urlopen(f"{OLLAMA_URL}/api/tags", timeout=2).close()
        return True
    except Exception:
        return False


def ensure_ollama() -> None:
    """Fast mode names objects with a local vision model; start the bundled Ollama when it is not running."""
    from . import ROOT
    exe = ROOT / "ollama" / "ollama.exe"
    if ollama_up() or not exe.is_file():
        return
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0) | getattr(subprocess, "DETACHED_PROCESS", 0)
    subprocess.Popen([str(exe), "serve"], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                     stderr=subprocess.DEVNULL, creationflags=flags, close_fds=True)
    for _ in range(20):
        if ollama_up():
            return
        time.sleep(0.5)


def available(model: str = DEFAULT_MODEL) -> bool:
    try:
        tags = requests.get(f"{OLLAMA_URL}/api/tags", timeout=3).json()
        return any(m.get("name", "").startswith(model) for m in tags.get("models", []))
    except Exception:
        return False


_FOREIGN = re.compile(r"[Ѐ-ӿ؀-ۿ぀-ヿ㐀-鿿가-힯豈-﫿]")


def _foreign(text: str) -> bool:
    return bool(_FOREIGN.search(text or ""))


def _clean(text: str) -> str:
    return re.sub(r"\s{2,}", " ", _FOREIGN.sub("", text or "")).strip()


def to_turkish(objects, model: str = DEFAULT_MODEL, timeout: int = 120):
    """One text-only call that rewrites titles/descriptions in Turkish (the 3B model sometimes answers in English)."""
    if not objects:
        return objects
    items = [{"i": i, "title": o["title"], "description": o["description"]} for i, o in enumerate(objects)]
    schema = {"type": "object", "properties": {"items": {"type": "array", "items": {"type": "object", "properties": {
        "i": {"type": "integer"}, "title": {"type": "string"}, "description": {"type": "string"}},
        "required": ["i", "title", "description"]}}}, "required": ["items"]}
    body = {"model": model, "stream": False, "format": schema, "options": {"temperature": 0},
            "messages": [{"role": "user", "content":
                          "Translate every title (max 4 words) and description into the Turkish language (Türkçe). "
                          "Keep the meaning "
                          "and the same i values. Answer only JSON.\n" + json.dumps({"items": items}, ensure_ascii=False)}]}
    try:
        r = requests.post(f"{OLLAMA_URL}/api/chat", json=body, timeout=timeout)
        r.raise_for_status()
        for it in json.loads(r.json()["message"]["content"]).get("items", []):
            i = it.get("i")
            if _foreign(it.get("title", "") + it.get("description", "")):
                continue  # small models sometimes drift into Chinese; keep the original
            if isinstance(i, int) and 0 <= i < len(objects) and it.get("title", "").strip():
                objects[i]["title"] = it["title"].strip()[:100]
                objects[i]["description"] = it.get("description", "").strip()[:2000] or objects[i]["description"]
    except Exception:
        pass  # keep the original wording
    return objects


def release(model: str = DEFAULT_MODEL):
    """Ask Ollama to drop the model from GPU memory now."""
    try:
        requests.post(f"{OLLAMA_URL}/api/generate", json={"model": model, "keep_alive": 0}, timeout=10)
    except Exception:
        pass


def suggest_hotspots(image: Image.Image, max_objects: int = 6, model: str = DEFAULT_MODEL, timeout: int = 300,
                     keep_alive: str | int = "2m", context: str = ""):
    """Return (scene_title, scene_summary, objects); object bboxes are in the ORIGINAL image's pixels."""
    w0, h0 = image.size
    scale = SIDE / max(w0, h0)
    w = max(28, round(w0 * scale / 28) * 28)
    h = max(28, round(h0 * scale / 28) * 28)
    small = image.convert("RGB").resize((w, h), Image.LANCZOS)
    buf = io.BytesIO()
    small.save(buf, format="JPEG", quality=90)
    body = {
        "model": model,
        "stream": False,
        "keep_alive": keep_alive,
        "format": SCHEMA,
        # Cap the answer length: small models sometimes loop and never close the JSON.
        "options": {"temperature": 0.1, "seed": 7, "num_ctx": 8192, "num_predict": 1400, "repeat_penalty": 1.15},
        "messages": [{
            "role": "user",
            "content": PROMPT.format(n=max_objects, w=w, h=h,
                                     context=f" The place is: {context}." if context else ""),
            "images": [base64.b64encode(buf.getvalue()).decode("ascii")],
        }],
    }
    data = None
    for attempt in range(2):
        r = requests.post(f"{OLLAMA_URL}/api/chat", json=body, timeout=timeout)
        r.raise_for_status()
        data = _parse(r.json()["message"]["content"])
        if data and data.get("objects"):
            break
        body["options"] = {**body["options"], "temperature": 0.4, "seed": 11 + attempt}
    if not data:
        raise ValueError("model JSON could not be read")
    objects = []
    for o in data.get("objects", [])[:max_objects]:
        box = o.get("bbox_2d") or []
        if len(box) != 4:
            continue
        x1, y1, x2, y2 = (float(v) for v in box)
        # Some answers come back normalised (0-1 or 0-1000); detect and rescale.
        if max(x1, y1, x2, y2) <= 1.0:
            x1, x2, y1, y2 = x1 * w, x2 * w, y1 * h, y2 * h
        elif max(x2, y2) > max(w, h) * 1.05 and max(x2, y2) <= 1000:
            x1, x2, y1, y2 = x1 * w / 1000, x2 * w / 1000, y1 * h / 1000, y2 * h / 1000
        x1, x2 = sorted((min(max(x1, 0), w), min(max(x2, 0), w)))
        y1, y2 = sorted((min(max(y1, 0), h), min(max(y2, 0), h)))
        if x2 - x1 < 4 or y2 - y1 < 4:
            continue
        # Skip "whole room" boxes and near-duplicates of an earlier box.
        if (x2 - x1) * (y2 - y1) > 0.5 * w * h:
            continue
        sx, sy = w0 / w, h0 / h
        if any(_iou((x1 * sx, y1 * sy, x2 * sx, y2 * sy), prev["bbox"]) > 0.6 for prev in objects):
            continue
        objects.append({
            "title": _clean(str(o.get("title", "Nesne")))[:100] or "Nesne",
            "description": _clean(str(o.get("description", "")))[:2000],
            "bbox": [x1 * sx, y1 * sy, x2 * sx, y2 * sy],
            "category": str(o.get("category", "")).strip().lower(),
        })
    return str(data.get("scene_title", "")).strip(), str(data.get("scene_summary", "")).strip(), objects
