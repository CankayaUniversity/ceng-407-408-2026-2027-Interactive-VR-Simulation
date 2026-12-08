"""Stores the Claude API key entered in the Settings panel, encrypted for the current Windows user.

The key is kept outside the project folder (%LOCALAPPDATA%\\SahneAtolyesi\\claude_key.bin), so it never ends up
in git, a zip of the project or a screenshot of the source. On Windows it is encrypted with DPAPI
(CryptProtectData): only the same Windows account on the same machine can decrypt it. Elsewhere it falls back to
a file readable only by the owner. The key is never logged and never sent back to the browser.
"""
from __future__ import annotations

import ctypes
import os
import sys
from pathlib import Path

DIR = Path(os.environ.get("LOCALAPPDATA", str(Path.home() / ".local" / "share"))) / "SahneAtolyesi"
FILE = DIR / "claude_key.bin"
_ENTROPY = b"SahneAtolyesi/claude-key/v1"


class _Blob(ctypes.Structure):
    _fields_ = [("cbData", ctypes.c_uint32), ("pbData", ctypes.POINTER(ctypes.c_char))]


def _blob(data: bytes) -> tuple[_Blob, ctypes.Array]:
    buf = ctypes.create_string_buffer(data, len(data))  # returned too, so it outlives the call
    return _Blob(len(data), ctypes.cast(buf, ctypes.POINTER(ctypes.c_char))), buf


def _dpapi(data: bytes, protect: bool) -> bytes:
    crypt32, kernel32 = ctypes.windll.crypt32, ctypes.windll.kernel32
    (src, _src_buf), (ent, _ent_buf), out = _blob(data), _blob(_ENTROPY), _Blob()
    fn = crypt32.CryptProtectData if protect else crypt32.CryptUnprotectData
    # 0x1 = CRYPTPROTECT_UI_FORBIDDEN: never show a dialog
    if not fn(ctypes.byref(src), None, ctypes.byref(ent), None, None, 0x1, ctypes.byref(out)):
        raise OSError("DPAPI failed")
    try:
        return ctypes.string_at(out.pbData, out.cbData)
    finally:
        kernel32.LocalFree(out.pbData)


def save(key: str) -> None:
    DIR.mkdir(parents=True, exist_ok=True)
    raw = key.encode("utf-8")
    FILE.write_bytes(_dpapi(raw, True) if sys.platform == "win32" else raw)
    if sys.platform != "win32":
        FILE.chmod(0o600)


def load() -> str | None:
    if not FILE.is_file():
        return None
    try:
        raw = FILE.read_bytes()
        return (_dpapi(raw, False) if sys.platform == "win32" else raw).decode("utf-8") or None
    except Exception:  # another user's file or a corrupt one: treat as no key
        return None


def delete() -> None:
    FILE.unlink(missing_ok=True)


def hint(key: str | None) -> str:
    """A safe-to-show fragment: the prefix family and the last four characters."""
    if not key:
        return ""
    return f"{key[:7]}…{key[-4:]}" if len(key) > 14 else "…"
