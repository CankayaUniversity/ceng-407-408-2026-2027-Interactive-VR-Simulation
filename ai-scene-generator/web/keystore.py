"""Stores the API keys (Gemini, Claude) entered in the Settings panel, encrypted for the current Windows user.

Each key is kept outside the workspace (%LOCALAPPDATA%\\Cengaverler\\Secrets\\<provider>.key), so it never ends
up in git, a zip of the project or a screenshot of the source. The non-secret choices (which provider, which model)
sit in scene-engine-settings.json under the Studio data folder. On Windows it is encrypted with DPAPI
(CryptProtectData): only the same Windows account on the same machine can decrypt it. Elsewhere it falls back to
a file readable only by the owner. The key is never logged and never sent back to the browser.
"""
from __future__ import annotations

import ctypes
import json
import os
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import paths  # noqa: E402

PROVIDERS = ("gemini", "claude")


def _check_provider(provider: str) -> str:
    if provider not in PROVIDERS:
        raise ValueError(provider)
    return provider


def _file(provider: str) -> Path:
    return paths.secrets_dir() / f"{_check_provider(provider)}.key"


def _entropy(provider: str) -> bytes:
    return f"Cengaverler/{_check_provider(provider)}-key/v1".encode("utf-8")


def _legacy_dir() -> Path:
    local = os.environ.get("LOCALAPPDATA", "").strip()
    base = Path(local) if local else (Path.home() / ".local" / "share")
    return base / "SahneAtolyesi"


def _legacy_file(provider: str) -> Path:
    return _legacy_dir() / f"{_check_provider(provider)}_key.bin"


def _legacy_entropy(provider: str) -> bytes:
    return f"SahneAtolyesi/{_check_provider(provider)}-key/v1".encode("utf-8")


def _migrated_marker(legacy: Path) -> Path:
    return legacy.with_name(legacy.name + ".migrated")


def _prefs_file() -> Path:
    return paths.studio_data() / "scene-engine-settings.json"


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


def _write_atomic(path: Path, data: bytes, private: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(f"{path.name}.{os.getpid()}.tmp")  # one name per process: two migrating at once must not share it
    try:
        tmp.write_bytes(data)
        if private and sys.platform != "win32":
            tmp.chmod(0o600)
        os.replace(tmp, path)
    except BaseException:
        tmp.unlink(missing_ok=True)
        raise


def save(provider: str, key: str) -> None:
    file = _file(provider)
    raw = key.strip().encode("utf-8")
    payload = _dpapi(raw, True, _entropy(provider)) if sys.platform == "win32" else raw
    _write_atomic(file, payload, private=True)


def _decrypt(raw: bytes, entropy: bytes) -> str | None:
    data = _dpapi(raw, False, entropy) if sys.platform == "win32" else raw
    return data.decode("utf-8") or None


def load(provider: str) -> str | None:
    file = _file(provider)
    if file.is_file():
        try:
            return _decrypt(file.read_bytes(), _entropy(provider))
        except Exception:  # another user's file or a corrupt one: treat as no key
            return None
    legacy = _legacy_file(provider)
    marker = _migrated_marker(legacy)
    if not legacy.is_file() or marker.exists():
        return None
    try:
        key = _decrypt(legacy.read_bytes(), _legacy_entropy(provider))
    except Exception:
        return None
    if not key or not key.strip():
        return None
    cleaned = key.strip()
    try:
        save(provider, cleaned)
        marker.touch()
    except OSError:  # the key still works this time; migration is tried again on the next load
        pass
    return cleaned


def delete(provider: str) -> None:
    _file(provider).unlink(missing_ok=True)
    legacy = _legacy_file(provider)
    if legacy.is_file():
        _migrated_marker(legacy).touch()


def _migrate_prefs() -> None:
    new = _prefs_file()
    if new.is_file():
        return
    legacy = _legacy_dir() / "settings.json"
    marker = _migrated_marker(legacy)
    if not legacy.is_file() or marker.exists():
        return
    try:
        _write_atomic(new, legacy.read_bytes())
    except Exception:
        return
    marker.touch()


def load_prefs() -> dict:
    _migrate_prefs()
    try:
        data = json.loads(_prefs_file().read_text(encoding="utf-8"))
        return data if isinstance(data, dict) else {}
    except Exception:
        return {}


def save_prefs(**changes) -> dict:
    _migrate_prefs()
    prefs = {**load_prefs(), **changes}
    _write_atomic(_prefs_file(), json.dumps(prefs, ensure_ascii=False).encode("utf-8"))
    return prefs


def hint(key: str | None) -> str:
    """A safe-to-show fragment: the prefix family and the last four characters."""
    if not key:
        return ""
    return f"{key[:6]}…{key[-4:]}" if len(key) > 14 else "…"
