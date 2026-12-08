"""The "director": server-side Claude calls that read the photo and write the narration.

Claude does three things here, all on the server:
  * analyse(): reads the photo and the trainer's request, and returns a scene title, an English context line
    for the local hotspot detector, a colour palette for the UI, and one short "inner voice" line per stage;
  * polish_hotspots(): rewrites the detected hotspot texts as short Turkish training notes;
  * fallback text when no credential is configured, so the site works fully offline too.
The API key comes from the Settings panel (stored DPAPI-encrypted by keystore.py) or, if none is saved there,
from the environment or an `ant auth login` profile (see credentials.py). It never reaches the browser.
"""
from __future__ import annotations

import base64
import io
import json
import os
import re
import threading

from PIL import Image

MODEL = os.environ.get("SAHNE_CLAUDE_MODEL", "claude-opus-5-5")
STAGES = ["perception", "form", "colour", "material", "light", "detail", "atmosphere", "camera"]

_state = {"status": "checking", "detail": ""}
_client = None
_lock = threading.Lock()


def _make_client(api_key: str | None = None):
    import anthropic
    if api_key:
        return anthropic.Anthropic(api_key=api_key, max_retries=2, timeout=120.0)
    return anthropic.Anthropic(max_retries=2, timeout=120.0)


def _reason(exc: Exception) -> str:
    import anthropic
    if isinstance(exc, TypeError):
        return "no-credentials"
    if isinstance(exc, anthropic.AuthenticationError):
        return "invalid-key"
    if isinstance(exc, anthropic.PermissionDeniedError):
        return "no-permission"
    if isinstance(exc, anthropic.APIConnectionError):
        return "no-network"
    return type(exc).__name__


def check_key(api_key: str) -> str | None:
    """Try a key without storing it. Returns None when it works, else a short reason. Costs no tokens."""
    try:
        _make_client(api_key).models.list(limit=1)
        return None
    except Exception as exc:
        return _reason(exc)


def probe() -> None:
    """(Re)connect: the key saved in Settings wins, then the environment / `ant auth login` profile.
    Costs no tokens (lists models)."""
    global _client
    from . import keystore
    saved = keystore.load()
    source = "settings" if saved else "environment"
    with _lock:
        _state.update(status="checking", detail="", source=source)
    try:
        client = _make_client(saved)
        client.models.list(limit=1)
        with _lock:
            _client = client
            _state.update(status="ready", detail=MODEL, source=source)
    except Exception as exc:  # no key, no network, no permission: the site falls back to local text
        with _lock:
            _client = None
            _state.update(status="off", detail=_reason(exc), source=source if saved else "none")


def status() -> dict:
    with _lock:
        return dict(_state)


def available() -> bool:
    return status()["status"] == "ready"


def _effort() -> str:
    value = os.environ.get("SAHNE_CLAUDE_EFFORT", "medium")
    return value if value in ("low", "medium", "high", "xhigh", "max") else "medium"


def _jpeg_b64(path: str, longest: int = 1568) -> str:
    image = Image.open(path).convert("RGB")
    image.thumbnail((longest, longest), Image.LANCZOS)
    buf = io.BytesIO()
    image.save(buf, format="JPEG", quality=88)
    return base64.standard_b64encode(buf.getvalue()).decode("ascii")


def _call_json(system: str, content: list, schema: dict, max_tokens: int = 4000, effort: str | None = None) -> dict:
    response = _client.messages.create(
        model=MODEL,
        max_tokens=max_tokens,
        system=system,
        output_config={"effort": effort or _effort(), "format": {"type": "json_schema", "schema": schema}},
        messages=[{"role": "user", "content": content}],
    )
    if response.stop_reason == "refusal":
        raise RuntimeError("Claude declined this request")
    if response.stop_reason == "max_tokens":
        raise RuntimeError("Claude response was cut off")
    text = next(block.text for block in response.content if block.type == "text")
    return json.loads(text)


ANALYSE_SYSTEM = """You are the art director of "Sahne Atölyesi", a tool that turns a trainer's photo into an
interactive 3D training scene for Workplace Studio (a Unity desktop training app).
You look at the photo and the trainer's request and plan the scene. Write all Turkish fields in natural, correct
Turkish. The "voices" are short inner-monologue lines, one per build stage, in a literary, slightly melancholic,
expressionist tone, like a painter quietly talking to themselves while working. Each line must be about THIS photo
(name concrete things you see), 1-2 sentences, at most 220 characters. Never mention AI, models or prompts in voices.
Stages: perception = first look at the photo; form = blocking out shapes; colour = base colours;
material = textures and surfaces; light = lighting and shadow; detail = small objects; atmosphere = air, mood,
background; camera = choosing the viewpoint for the trainee."""

ANALYSE_SCHEMA = {
    "type": "object",
    "properties": {
        "title_tr": {"type": "string", "description": "Short Turkish scene title, max 40 characters"},
        "summary_tr": {"type": "string", "description": "One Turkish sentence describing the scene for trainers"},
        "context_en": {"type": "string", "description": "One English line describing the place, e.g. 'hospital operating room'"},
        "outdoor": {"type": "boolean"},
        "focus_objects_en": {"type": "array", "items": {"type": "string"},
                             "description": "Up to 8 visible objects worth a training hotspot, English, most important first"},
        "palette": {"type": "array", "items": {"type": "string"},
                    "description": "5 dominant colours of the photo as #rrggbb hex"},
        "voices": {
            "type": "object",
            "properties": {k: {"type": "string"} for k in STAGES},
            "required": STAGES,
            "additionalProperties": False,
        },
    },
    "required": ["title_tr", "summary_tr", "context_en", "outdoor", "focus_objects_en", "palette", "voices"],
    "additionalProperties": False,
}

HEX = re.compile(r"^#[0-9a-fA-F]{6}$")


def analyse(photo_path: str, request_text: str) -> dict:
    content = [
        {"type": "image", "source": {"type": "base64", "media_type": "image/jpeg", "data": _jpeg_b64(photo_path)}},
        {"type": "text", "text": "Trainer's request (may be empty):\n" + (request_text.strip() or "(none)")},
    ]
    data = _call_json(ANALYSE_SYSTEM, content, ANALYSE_SCHEMA)
    data["palette"] = [c for c in data.get("palette", []) if HEX.match(c)][:5]
    data["focus_objects_en"] = [o.strip() for o in data.get("focus_objects_en", []) if o.strip()][:8]
    data["title_tr"] = data.get("title_tr", "").strip()[:60]
    data["voices"] = {k: data["voices"].get(k, "").strip()[:320] for k in STAGES}
    return data


POLISH_SYSTEM = """You write hotspot texts for a Turkish workplace-training scene. For each hotspot you get its
current title and description (machine-written, may be rough). Return a better Turkish title (max 40 characters,
title case, no numbering) and a short training note (1-2 sentences, max 220 characters) that tells the trainee
what the object is and one practical safety or usage point. Keep the same ids and the same order. Do not invent
objects that are not in the list."""

POLISH_SCHEMA = {
    "type": "object",
    "properties": {
        "hotspots": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {"id": {"type": "string"}, "title": {"type": "string"}, "description": {"type": "string"}},
                "required": ["id", "title", "description"],
                "additionalProperties": False,
            },
        }
    },
    "required": ["hotspots"],
    "additionalProperties": False,
}


def polish_hotspots(scene_title: str, summary: str, request_text: str, hotspots: list[dict]) -> dict[str, dict]:
    payload = {"scene": scene_title, "summary": summary, "trainer_request": request_text,
               "hotspots": [{"id": h["id"], "title": h["title"], "description": h.get("description", "")} for h in hotspots]}
    data = _call_json(POLISH_SYSTEM, [{"type": "text", "text": json.dumps(payload, ensure_ascii=False)}],
                      POLISH_SCHEMA, max_tokens=4000, effort="low")
    known = {h["id"] for h in hotspots}
    out = {}
    for h in data.get("hotspots", []):
        if h.get("id") in known and h.get("title", "").strip():
            out[h["id"]] = {"title": h["title"].strip()[:100], "description": h.get("description", "").strip()[:2000]}
    return out


# Offline narration: used when Claude is not configured, and for the archive replays.
LOCAL_VOICES = {
    "perception": "Bir fotoğraf. Işık bir yerden giriyor, gölgeler bir yere kaçıyor. Önce yalnızca bakıyorum.",
    "form": "Kil gibi, renksiz. Duvarlar, zemin, büyük kütleler: önce iskelet, sonra ruh.",
    "colour": "Düz renkler sürülüyor. Henüz doku yok, yalnızca niyet var.",
    "material": "Ahşap ahşap gibi, kumaş kumaş gibi davranmayı öğreniyor. Yüzeyler hafızasını geri alıyor.",
    "light": "Işık geldi. Gölgeler nesneleri yere bağlıyor; oda ilk kez nefes alıyor.",
    "detail": "Küçük şeyler. Kimse onları fark etmez ama yokluklarını herkes hisseder.",
    "atmosphere": "Hava kalınlaşıyor, toz ışıkta asılı. Bir yerin havası olmadan o yer yoktur.",
    "camera": "Ve bakış. Öğrencinin gözü buradan başlayacak; gerisi onun merakına kalmış.",
}


def local_plan(request_text: str, title: str = "") -> dict:
    return {"title_tr": title.strip()[:60], "summary_tr": "", "context_en": "", "outdoor": False,
            "focus_objects_en": [], "palette": [], "voices": dict(LOCAL_VOICES), "source": "local"}
