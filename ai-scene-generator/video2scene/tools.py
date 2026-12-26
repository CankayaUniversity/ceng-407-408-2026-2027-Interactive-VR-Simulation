"""External tool discovery and subprocess runner for COLMAP and Brush.

Keeps track of live child processes so an interrupt, error, or cancellation kills the entire process tree instead of
leaving orphaned GPU jobs behind.
"""
from __future__ import annotations

import os
import subprocess
import threading
import time
from dataclasses import dataclass
from pathlib import Path

import paths


class VideoError(Exception):
    """User-facing failure shown directly in Studio without a stack trace."""


class PathError(VideoError):
    """The camera path came out broken or bent. More frames of the same video can repair it."""


def last_line(log_path: Path) -> str:
    """Return the last non-empty line of a log file, or empty string if unavailable."""
    if not log_path.is_file():
        return ""
    for line in reversed(log_path.read_text(encoding="utf-8", errors="replace").splitlines()):
        stripped = line.strip()
        if stripped:
            return stripped
    return ""


@dataclass
class Tools:
    colmap: list[str]
    brush: list[str]
    colmap_plugins: str = ""


_LOCK = threading.Lock()
_PROCS: list[subprocess.Popen] = []


def find() -> Tools | None:
    """Locate bundled COLMAP and Brush executables under `paths.tools_dir()`."""
    root = paths.tools_dir()
    colmap_exe = root / "colmap" / "bin" / "colmap.exe"
    brush_exe = root / "brush" / "brush_app.exe"
    if not (colmap_exe.is_file() and brush_exe.is_file()):
        return None
    plugins = root / "colmap" / "plugins"
    return Tools(
        colmap=[str(colmap_exe)],
        brush=[str(brush_exe)],
        colmap_plugins=str(plugins) if plugins.is_dir() else "",
    )


def _no_window_flag() -> int:
    return getattr(subprocess, "CREATE_NO_WINDOW", 0) if os.name == "nt" else 0


def _kill_tree(proc: subprocess.Popen) -> None:
    if proc.poll() is not None:
        return
    if os.name == "nt":
        subprocess.run(
            ["taskkill", "/PID", str(proc.pid), "/T", "/F"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            creationflags=_no_window_flag(),
        )
    else:
        proc.kill()
    try:
        proc.wait(timeout=5)
    except subprocess.TimeoutExpired:
        proc.kill()
        proc.wait()


def run(cmd: list[str], log_path: Path, env: dict | None = None, tick=None, every: float = 5.0) -> int:
    """Run a child process, appending output to `log_path` and calling `tick()` every `every` seconds."""
    log_path.parent.mkdir(parents=True, exist_ok=True)
    merged = {**os.environ, **env} if env else None
    with open(log_path, "a", encoding="utf-8", errors="replace") as log_file:
        proc = subprocess.Popen(
            cmd,
            stdout=log_file,
            stderr=subprocess.STDOUT,
            env=merged,
            cwd=log_path.parent,  # Brush writes its tuning cache where it starts, which was the app's own code folder
            creationflags=_no_window_flag(),
        )
        with _LOCK:
            _PROCS.append(proc)
        try:
            next_tick = time.monotonic() + every
            while True:
                timeout = max(0.01, min(0.2, next_tick - time.monotonic()))
                try:
                    return proc.wait(timeout=timeout)
                except subprocess.TimeoutExpired:
                    now = time.monotonic()
                    if now >= next_tick:
                        next_tick = now + every
                        if tick is not None:
                            tick()
        except BaseException:
            _kill_tree(proc)
            raise
        finally:
            with _LOCK:
                if proc in _PROCS:
                    _PROCS.remove(proc)


def kill_all() -> None:
    """Terminate all registered running child processes and their descendants."""
    with _LOCK:
        procs = list(_PROCS)
    for proc in procs:
        _kill_tree(proc)
    with _LOCK:
        for proc in procs:
            if proc in _PROCS:
                _PROCS.remove(proc)
