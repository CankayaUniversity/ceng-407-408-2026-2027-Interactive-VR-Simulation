"""Stores the API keys (Gemini, Claude) entered in the Settings panel, encrypted for the current Windows user.

Each key is kept outside the project folder (%LOCALAPPDATA%\\SahneAtolyesi\\<provider>_key.bin), so it never ends
up in git, a zip of the project or a screenshot of the source. The non-secret choices (which provider, which model)
sit next to them in settings.json. On Windows it is encrypted with DPAPI
(CryptProtectData): only the same Windows account on the same machine can decrypt it. Elsewhere it falls back to
a file readable only by the owner. The key is never logged and never sent back to the browser.
"""
from __future__ import annotations

import ctypes
import json
import os
import sys
from pathlib import Path

DIR = Path(os.environ.get("LOCALAPPDATA", str(Path.home() / ".local" / "share"))) / "SahneAtolyesi"
PROVIDERS = ("gemini", "claude")
PREFS = DIR / "settings.json"  # non-secret choices only: provider and model


def _file(provider: str) -> Path:
    if provider not in PROVIDERS:
        raise ValueError(provider)
    return DIR / f"{provider}_key.bin"


def _entropy(provider: str) -> bytes:
    return f"SahneAtolyesi/{provider}-key/v1".encode()


class _Blob(ctypes.Structure):
    _fields_ = [("cbData", ctypes.c_uint32), ("pbData", ctypes.POINTER(ctypes.c_char))]


def _blob(data: bytes) -> tuple[_Blob, ctypes.Array]:
    buf = ctypes.create_string_buffer(data, len(data))  # returned too, so it outlives the call
    return _Blob(len(data), ctypes.cast(buf, ctypes.POINTER(ctypes.c_char))), buf


def _dpapi(data: bytes, protect: bool, entropy: bytes) -> bytes:
    crypt32, kernel32 = ctypes.windll.crypt32, ctypes.windll.kernel32
    (src, _src_buf), (ent, _ent_buf), out = _blob(data), _blob(entropy), _Blob()
    fn = crypt32.CryptProtectData if protect else crypt32.CryptUnprotectData
    # 0x1 = CRYPTPROTECT_UI_FORBIDDEN: never show a dialog
    if not fn(ctypes.byref(src), None, ctypes.byref(ent), None, None, 0x1, ctypes.byref(out)):
        raise OSError("DPAPI failed")
    try:
        return ctypes.string_at(out.pbData, out.cbData)
    finally:
        kernel32.LocalFree(out.pbData)


def save(provider: str, key: str) -> None:
    DIR.mkdir(parents=True, exist_ok=True)
    raw, file = key.encode("utf-8"), _file(provider)
    file.write_bytes(_dpapi(raw, True, _entropy(provider)) if sys.platform == "win32" else raw)
    if sys.platform != "win32":
        file.chmod(0o600)


def load(provider: str) -> str | None:
    file = _file(provider)
    if not file.is_file():
        return None
    try:
        raw = file.read_bytes()
        return (_dpapi(raw, False, _entropy(provider)) if sys.platform == "win32" else raw).decode("utf-8") or None
    except Exception:  # another user's file or a corrupt one: treat as no key
        return None


def delete(provider: str) -> None:
    _file(provider).unlink(missing_ok=True)


def load_prefs() -> dict:
    try:
        data = json.loads(PREFS.read_text(encoding="utf-8"))
        return data if isinstance(data, dict) else {}
    except Exception:
        return {}


def save_prefs(**changes) -> dict:
    prefs = {**load_prefs(), **changes}
    DIR.mkdir(parents=True, exist_ok=True)
    PREFS.write_text(json.dumps(prefs, ensure_ascii=False), encoding="utf-8")
    return prefs


def hint(key: str | None) -> str:
    """A safe-to-show fragment: the prefix family and the last four characters."""
    if not key:
        return ""
    return f"{key[:6]}…{key[-4:]}" if len(key) > 14 else "…"
