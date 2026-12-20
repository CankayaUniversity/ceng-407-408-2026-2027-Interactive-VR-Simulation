"""Brush Gaussian-splat training wrapper with checkpoint-based progress tracking."""
from __future__ import annotations

import re
import time
from pathlib import Path

from . import tools as tool_runner
from .tools import Tools, VideoError

_CKPT_RE = re.compile(r"^room_(\d+)\.ply$")


def train(tools: Tools, dataset: Path, out_dir: Path, steps: int, on_progress, log) -> Path:
    """Train a Gaussian-splat room with Brush and return the final `room_<steps>.ply` path."""
    out_dir.mkdir(parents=True, exist_ok=True)
    log_path = out_dir / "brush.log"
    cmd = tools.brush + [
        str(dataset),
        "--total-steps", str(steps),
        "--sh-degree", "0",
        "--max-splats", "1200000",
        "--max-resolution", "1440",
        "--export-path", str(out_dir),
        "--export-name", "room_{iter}.ply",
        "--export-every", "2500",
        "--eval-every", "1000000",
    ]

    best = [0]

    def tick() -> None:
        highest = 0
        for p in out_dir.glob("room_*.ply"):
            m = _CKPT_RE.match(p.name)
            if m:
                highest = max(highest, int(m.group(1)))
        if highest > best[0]:
            best[0] = highest
            on_progress(min(1.0, highest / steps))

    log(f"Brush training started ({steps} steps).")
    on_progress(0.0)
    t0 = time.monotonic()
    rc = tool_runner.run(cmd, log_path, tick=tick, every=3.0)
    tick()

    final = out_dir / f"room_{steps}.ply"
    if rc != 0 or not final.is_file():
        tail = tool_runner.last_line(log_path)
        msg = f"Brush stopped before the room was ready. Details: {log_path}"
        raise VideoError(f"{msg}\n{tail}" if tail else msg)

    for p in out_dir.glob("room_*.ply"):
        if p != final:
            p.unlink(missing_ok=True)

    log(f"Brush training finished in {time.monotonic() - t0:.1f}s.")
    return final
