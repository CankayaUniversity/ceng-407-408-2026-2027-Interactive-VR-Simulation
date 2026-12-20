"""Workspace and output-folder lookup for the scene engine."""
from __future__ import annotations

import os
from pathlib import Path

START = Path(__file__).resolve().parent
_MARKER = ".bitirme-workspace"
_ENGINE_WS = {
    "scenes": ("engine", "scenes"),
    "jobs": ("engine", "jobs"),
    "uploads": ("engine", "uploads"),
    "generated": ("engine", "generated"),
    "blender": ("engine", "blender"),
}
_ENGINE_LOCAL = {
    "scenes": ("output",),
    "jobs": ("output", "_atelier"),
    "uploads": ("output", "_uploads"),
    "generated": ("samples",),
    "blender": ("blender", "out"),
}


def _env(name: str) -> Path | None:
    value = os.environ.get(name, "").strip()
    return Path(os.path.abspath(value)) if value else None


def _resolve_workspace() -> tuple[Path | None, str]:
    ws = _env("BITIRME_WORKSPACE")
    if ws is not None:
        return ws, "env"
    cur = Path(os.path.abspath(START))
    for folder in (cur, *cur.parents):
        if (folder / _MARKER).is_file():
            return folder, "marker"
        sub = folder / "workspace"
        if (sub / _MARKER).is_file():
            return sub, "marker"
    return None, "none"


def workspace() -> Path | None:
    return _resolve_workspace()[0]


def rule() -> str:
    return _resolve_workspace()[1]


def describe() -> str:
    ws, kind = _resolve_workspace()
    return f"workspace {ws} (rule {kind})" if ws is not None else "no workspace: current locations"


def studio_data() -> Path:
    env_data = _env("WORKPLACE_STUDIO_DATA")
    if env_data is not None:
        return env_data
    ws = workspace()
    if ws is not None:
        return ws / "studio"
    local = os.environ.get("LOCALAPPDATA", "").strip() or str(Path.home())
    return Path(local) / "Cengaverler" / "WorkplaceStudio"


def studio_projects() -> Path:
    return _env("WORKPLACE_STUDIO_PROJECTS") or (studio_data() / "Projects")


def engine_dir(kind: str) -> Path:
    if kind not in _ENGINE_WS:
        raise ValueError(f"Unknown engine dir kind: {kind!r}")
    ws = workspace()
    if ws is not None:
        return ws.joinpath(*_ENGINE_WS[kind])
    return Path(START).joinpath(*_ENGINE_LOCAL[kind])


def models_dir() -> Path:
    ws = workspace()
    return (ws / "models") if ws is not None else (Path(START) / "models")


def secrets_dir() -> Path:
    local = os.environ.get("LOCALAPPDATA", "").strip()
    base = Path(local) if local else (Path.home() / ".local" / "share")
    return base / "Cengaverler" / "Secrets"


def tools_dir() -> Path:
    """Downloaded programs (COLMAP, Brush); same folder as `$ToolsDir` in desktop-tools/Workspace.ps1."""
    ws = workspace()
    return (ws / "tools") if ws is not None else (START.parent.parent / ".tools")
