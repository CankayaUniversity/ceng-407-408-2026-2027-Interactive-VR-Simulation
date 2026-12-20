"""The "director": server-side AI calls that read the photo and write the narration.

The director does three things here, all on the server:
  * analyse(): reads the photo and the trainer's request, and returns a scene title, an English context line
    for the local hotspot detector, a colour palette for the UI, and one short "inner voice" line per stage;
  * polish_hotspots(): rewrites the detected hotspot texts as short Turkish training notes;
  * fallback text when no credential is configured, so the site works fully offline too.

Two providers are supported and chosen in the Settings panel: Google Gemini (default) and Anthropic Claude.
Their API keys come from the Settings panel (stored DPAPI-encrypted by keystore.py) or, if none is saved there,
from the environment (GEMINI_API_KEY / ANTHROPIC_API_KEY, see credentials.py). Keys never reach the browser.
"""
from __future__ import annotations

import io
import json
import os
import re
import threading

from PIL import Image

STAGES = ["perception", "form", "colour", "material", "light", "detail", "atmosphere", "camera"]

PROVIDERS = {"gemini": "Google Gemini", "claude": "Anthropic Claude"}
# Gemini models offered in Settings. Prices are Google's list prices per 1M input/output tokens (Dec 2026).
GEMINI_MODELS = {
    "gemini-3.8-flash": "Gemini 3.8 Flash — ücretsiz kotası var (önerilen)",
    "gemini-4-carbon": "Gemini 4 Carbon — en güçlü, ücretli API faturası ister ($4 / $20)",
}
GEMINI_FALLBACK = "gemini-3.8-flash"  # used for a job when the chosen model answers "quota exceeded"
CLAUDE_MODEL = os.environ.get("SAHNE_CLAUDE_MODEL", "claude-opus-5-5")
DEFAULT_PROVIDER = os.environ.get("SAHNE_PROVIDER", "gemini")
# Flash by default: Carbon has no free tier (a Gemini app subscription does not cover API use), so without
# billing every Carbon call answers 429 and the job falls back to Flash anyway.
DEFAULT_GEMINI_MODEL = os.environ.get("SAHNE_GEMINI_MODEL", "gemini-3.8-flash")
ENV_KEYS = {"gemini": ("GEMINI_API_KEY", "GOOGLE_API_KEY"), "claude": ("ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN")}

_state = {"status": "checking", "detail": "", "source": "none", "provider": DEFAULT_PROVIDER, "model": ""}
_client = None
_lock = threading.Lock()


# ------------------------------------------------------------------ provider choice
def choice() -> tuple[str, str]:
    """(provider, model) from Settings, falling back to the environment defaults."""
    from . import keystore
    prefs = keystore.load_prefs()
    provider = prefs.get("provider") if prefs.get("provider") in PROVIDERS else DEFAULT_PROVIDER
    if provider not in PROVIDERS:
        provider = "gemini"
    if provider == "claude":
        return provider, CLAUDE_MODEL
    model = prefs.get("gemini_model") if prefs.get("gemini_model") in GEMINI_MODELS else DEFAULT_GEMINI_MODEL
    return provider, model


def _env_key(provider: str) -> str | None:
    return next((os.environ[name] for name in ENV_KEYS[provider] if os.environ.get(name)), None)


def _make_client(provider: str, api_key: str | None):
    if provider == "gemini":
        from google import genai
        from google.genai import types
        # genai.Client() with no key raises ValueError, which _reason maps to "no-credentials"
        return genai.Client(api_key=api_key or None,
                            http_options=types.HttpOptions(timeout=180_000, retry_options=types.HttpRetryOptions(attempts=3)))
    import anthropic
    if api_key:
        return anthropic.Anthropic(api_key=api_key, max_retries=2, timeout=120.0)
    return anthropic.Anthropic(max_retries=2, timeout=120.0)  # also picks up an `ant auth login` profile


def _reason(provider: str, exc: Exception) -> str:
    # anthropic raises TypeError and genai raises ValueError("No API key was provided") when there is no key
    if isinstance(exc, TypeError) or (isinstance(exc, ValueError) and "api key" in str(exc).lower()):
        return "no-credentials"
    if "connect" in type(exc).__name__.lower() or "timeout" in type(exc).__name__.lower():
        return "no-network"
    if provider == "gemini":
        from google.genai import errors
        if isinstance(exc, errors.APIError):
            text = f"{exc.status} {exc.message}".lower()
            if exc.code in (400, 401) and ("api key" in text or "api_key" in text or exc.code == 401):
                return "invalid-key"
            if exc.code == 403:
                return "no-permission"
            if exc.code == 404:
                return "no-model"
            if exc.code == 429:
                return "quota"
        return type(exc).__name__
    import anthropic
    if isinstance(exc, anthropic.AuthenticationError):
        return "invalid-key"
    if isinstance(exc, anthropic.PermissionDeniedError):
        return "no-permission"
    if isinstance(exc, anthropic.NotFoundError):
        return "no-model"
    if isinstance(exc, anthropic.RateLimitError):
        return "quota"
    if isinstance(exc, anthropic.APIConnectionError):
        return "no-network"
    return type(exc).__name__


def _touch(provider: str, client, model: str | None = None) -> None:
    """A request that proves the key works without spending tokens: read the model's card / list models."""
    if provider == "gemini":
        if model:
            client.models.get(model=model)
        else:
            client.models.list(config={"page_size": 1})
    else:
        client.models.list(limit=1)


def check_key(provider: str, api_key: str) -> str | None:
    """Try a key without storing it. Returns None when it works, else a short reason. Costs no tokens."""
    try:
        _touch(provider, _make_client(provider, api_key))
        return None
    except Exception as exc:
        return _reason(provider, exc)


def probe() -> None:
    """(Re)connect with the provider chosen in Settings: the key saved there wins, then the environment.
    Costs no tokens (reads the model card / lists models)."""
    global _client
    from . import keystore
    provider, model = choice()
    saved = keystore.load(provider)
    key = saved or _env_key(provider)
    source = "settings" if saved else ("environment" if key or provider == "claude" else "none")
    with _lock:
        _state.update(status="checking", detail="", source=source, provider=provider, model=model, fallback="")
    try:
        client = _make_client(provider, key)
        _touch(provider, client, model)
        with _lock:
            _client = client
            _state.update(status="ready", detail=model)
    except Exception as exc:  # no key, no network, no permission: the site falls back to local text
        reason = _reason(provider, exc)
        with _lock:
            _client = None
            _state.update(status="off", detail=reason, source=source if reason != "no-credentials" else "none")


def status() -> dict:
    with _lock:
        return dict(_state)


def available() -> bool:
    return status()["status"] == "ready"


def _effort() -> str:
    value = os.environ.get("SAHNE_CLAUDE_EFFORT", "medium")
    return value if value in ("low", "medium", "high", "xhigh", "max") else "medium"


def _jpeg(path: str, longest: int = 1568) -> bytes:
    image = Image.open(path).convert("RGB")
    image.thumbnail((longest, longest), Image.LANCZOS)
    buf = io.BytesIO()
    image.save(buf, format="JPEG", quality=88)
    return buf.getvalue()


def _strip_closed(schema):
    """Gemini's response schema does not need additionalProperties; drop it so every model accepts the schema."""
    if isinstance(schema, dict):
        return {k: _strip_closed(v) for k, v in schema.items() if k != "additionalProperties"}
    if isinstance(schema, list):
        return [_strip_closed(v) for v in schema]
    return schema


def _call_gemini(client, model: str, system: str, text: str, schema: dict, image: bytes | None,
                 max_tokens: int, effort: str) -> dict:
    from google.genai import errors, types
    parts = ([types.Part.from_bytes(data=image, mime_type="image/jpeg")] if image else []) + [text]

    def config(thinking: bool):
        return types.GenerateContentConfig(
            system_instruction=system,
            response_mime_type="application/json",
            response_json_schema=_strip_closed(schema),
            max_output_tokens=max_tokens + 8000,  # thinking tokens count against this limit
            thinking_config=types.ThinkingConfig(thinking_level=effort) if thinking else None,
        )

    try:
        response = client.models.generate_content(model=model, contents=parts, config=config(True))
    except errors.ClientError as exc:  # a model without this thinking level: retry with its default thinking
        if exc.code != 400 or "think" not in f"{exc.message}".lower():
            raise
        response = client.models.generate_content(model=model, contents=parts, config=config(False))
    candidate = (response.candidates or [None])[0]
    finish = getattr(getattr(candidate, "finish_reason", None), "name", "") if candidate else "NO_CANDIDATE"
    if finish == "MAX_TOKENS":
        raise RuntimeError("Gemini response was cut off")
    if finish not in ("STOP", ""):
        raise RuntimeError(f"Gemini declined this request ({finish})")
    return json.loads(response.text)


def _call_claude(client, model: str, system: str, text: str, schema: dict, image: bytes | None,
                 max_tokens: int, effort: str) -> dict:
    import base64
    content = ([{"type": "image", "source": {"type": "base64", "media_type": "image/jpeg",
                                             "data": base64.standard_b64encode(image).decode("ascii")}}] if image else [])
    content.append({"type": "text", "text": text})
    response = client.messages.create(
        model=model,
        max_tokens=max_tokens,
        system=system,
        output_config={"effort": effort, "format": {"type": "json_schema", "schema": schema}},
        messages=[{"role": "user", "content": content}],
    )
    if response.stop_reason == "refusal":
        raise RuntimeError("Claude declined this request")
    if response.stop_reason == "max_tokens":
        raise RuntimeError("Claude response was cut off")
    return json.loads(next(block.text for block in response.content if block.type == "text"))


def _call_json(system: str, text: str, schema: dict, image: bytes | None = None,
               max_tokens: int = 4000, effort: str | None = None) -> dict:
    with _lock:
        client, provider, model = _client, _state["provider"], _state["model"]
    if client is None:
        raise RuntimeError("AI director is not connected")
    if provider == "claude":
        return _call_claude(client, model, system, text, schema, image, max_tokens, effort or _effort())
    from google.genai import errors
    try:
        return _call_gemini(client, model, system, text, schema, image, max_tokens, effort or _effort())
    except errors.ClientError as exc:
        # e.g. Gemini 4 Carbon on a key without billing: no free tier, so 429. Flash has one; use it for this call.
        if exc.code != 429 or model == GEMINI_FALLBACK:
            raise
        with _lock:
            _state["fallback"] = GEMINI_FALLBACK
        return _call_gemini(client, GEMINI_FALLBACK, system, text, schema, image, max_tokens, effort or _effort())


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
    text = "Trainer's request (may be empty):\n" + (request_text.strip() or "(none)")
    data = _call_json(ANALYSE_SYSTEM, text, ANALYSE_SCHEMA, image=_jpeg(photo_path))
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
    data = _call_json(POLISH_SYSTEM, json.dumps(payload, ensure_ascii=False), POLISH_SCHEMA,
                      max_tokens=4000, effort="low")
    known = {h["id"] for h in hotspots}
    out = {}
    for h in data.get("hotspots", []):
        if h.get("id") in known and h.get("title", "").strip():
            out[h["id"]] = {"title": h["title"].strip()[:100], "description": h.get("description", "").strip()[:2000]}
    return out


# Offline narration: used when no AI provider is configured, and for the archive replays.
LOCAL_VOICES = {
    "perception": "One photo. Light comes in from somewhere, shadows run off somewhere. First I only look.",
    "form": "Like clay, colourless. Walls, floor, big masses: first the skeleton, then the soul.",
    "colour": "Flat colours go on. No texture yet, only intent.",
    "material": "Wood learns to act like wood, cloth like cloth. Surfaces get their memory back.",
    "light": "The light has come. Shadows tie objects to the floor; the room breathes for the first time.",
    "detail": "Small things. Nobody notices them, but everyone feels it when they are missing.",
    "atmosphere": "The air thickens, dust hangs in the light. A place is not a place without its air.",
    "camera": "And the view. The student's eye will start here; the rest is up to their curiosity.",
}


def local_plan(request_text: str, title: str = "") -> dict:
    return {"title_tr": title.strip()[:60], "summary_tr": "", "context_en": "", "outdoor": False,
            "focus_objects_en": [], "palette": [], "voices": dict(LOCAL_VOICES), "source": "local"}
