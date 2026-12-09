"""Headless scene engine for Workplace Studio.

Studio starts this as a child process for one photo; there is no browser and no port. Every job event (phase, log,
progress, stage_shot, analysis, voice, result, error) is written to stdout as one JSON line. The *_url fields the web
page used are kept, and each one also gets a matching *_path field with the absolute file path Studio can load.

    python -m web.engine run --photo room.jpg --mode atelier --request "..." [--title ...] [--max-hotspots 8]
                             [--request-file request.txt] [--walking] [--no-ai] [--outdoor auto|true|false]
    python -m web.engine status        # one JSON line: what is ready (Atelier login, AI director, local vision)

Anything else the pipeline prints (Blender, model loading) goes to stderr, so stdout stays clean JSON lines.
Exit code: 0 when the job produced a project, 1 on error, 2 on bad arguments.
"""
from __future__ import annotations

import argparse
import io
import json
import os
import subprocess
import sys
import threading
import time
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUTPUT = ROOT / "output"

# The same environment Baslat_Sahne_Atolyesi.cmd sets: local models only, no telemetry.
os.environ.setdefault("HF_HOME", str(ROOT / "models" / "hf"))
os.environ.setdefault("HF_HUB_OFFLINE", "1")
os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("OLLAMA_MODELS", str(ROOT / "models" / "ollama"))
os.environ.setdefault("OLLAMA_HOST", "127.0.0.1:11434")

_out = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8", newline="\n")  # UTF-8 whatever the console code page
sys.stdout = sys.stderr  # pipeline prints must not mix with the event stream
_lock = threading.Lock()


def send(event: dict) -> None:
    with _lock:
        _out.write(json.dumps(event, ensure_ascii=False) + "\n")
        _out.flush()


def with_paths(event: dict) -> dict:
    """Add a file path next to every URL the web page used."""
    extra = {}
    for key, value in event.items():
        if not (key.endswith("url") and isinstance(value, str)):
            continue
        parts = value.split("?")[0].strip("/").split("/")
        path = None
        if parts[:2] == ["api", "projects"] and len(parts) >= 4:
            env_id = parts[2]
            if parts[3] == "file" and len(parts) == 5:
                path = OUTPUT / env_id / parts[4]
            elif parts[3] == "project.json":
                path = OUTPUT / env_id / "project.json"
        elif parts[:2] == ["api", "atelier"] and len(parts) == 5 and parts[3] == "stages":
            path = OUTPUT / "_atelier" / parts[2] / "stages" / parts[4]
        if path is not None:
            extra[key[:-3] + "path"] = str(path)
    return {**event, **extra}


def _ollama_up() -> bool:
    try:
        urllib.request.urlopen("http://127.0.0.1:11434/api/tags", timeout=2).close()
        return True
    except Exception:
        return False


def ensure_ollama() -> None:
    """Fast mode names objects with a local vision model; start the bundled Ollama when it is not running."""
    exe = ROOT / "ollama" / "ollama.exe"
    if _ollama_up() or not exe.is_file():
        return
    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0) | getattr(subprocess, "DETACHED_PROCESS", 0)
    subprocess.Popen([str(exe), "serve"], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                     stderr=subprocess.DEVNULL, creationflags=flags, close_fds=True)
    for _ in range(20):
        if _ollama_up():
            return
        time.sleep(0.5)


def status() -> dict:
    from . import atelier, director
    atelier.probe()
    director.probe()
    ai = director.status()
    return {"type": "status", "atelier": atelier.status(), "ai": ai["status"], "provider": ai["provider"],
            "model": ai["model"], "localVision": _ollama_up()}


def run(args) -> int:
    from . import jobs

    photo = Path(args.photo).resolve()
    if not photo.is_file():
        send({"type": "error", "message": f"Fotoğraf bulunamadı: {photo}"})
        return 1
    if args.mode == "atelier":
        from . import atelier
        atelier.probe()
        if atelier.status().get("state") != "ready":
            send({"type": "error", "message": "Atölye modu hazır değil: Claude Code oturumu açık olmalı "
                                              "(terminalde `claude` → /login)."})
            return 1
    else:
        ensure_ollama()
        if not args.no_ai:  # connect the AI director (Settings key) before the job asks whether it is ready
            from . import director
            director.probe()
    options = {"title": (args.title or "").strip()[:60], "max_hotspots": max(1, min(12, args.max_hotspots)),
               "walking": args.walking, "use_ai": not args.no_ai, "mode": args.mode,
               "outdoor": None if args.outdoor == "auto" else args.outdoor == "true"}
    request = args.request or ""
    if args.request_file:
        request = Path(args.request_file).read_text(encoding="utf-8-sig")
    job = jobs.Job(photo, request.strip()[:1200], options)
    produced = False
    original = job.emit

    def emit(kind: str, **data) -> None:
        nonlocal produced
        original(kind, **data)
        produced = produced or kind == "result"
        send(with_paths(job.events[-1]))

    job.emit = emit
    send({"type": "started", "job_id": job.id, "mode": args.mode, "photo": str(photo), "t": round(time.time(), 2)})
    try:
        jobs.run_job(job)
    except Exception as exc:
        import traceback
        traceback.print_exc()
        job.emit("error", message=str(exc) or type(exc).__name__)
    return 0 if produced else 1


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m web.engine")
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("status")
    r = sub.add_parser("run")
    r.add_argument("--photo", required=True)
    r.add_argument("--mode", choices=("fast", "atelier"), default="atelier")
    r.add_argument("--request", default="")
    r.add_argument("--request-file", default="", help="UTF-8 text file with the request (avoids command-line quoting)")
    r.add_argument("--title", default="")
    r.add_argument("--max-hotspots", type=int, default=8)
    r.add_argument("--walking", action="store_true")
    r.add_argument("--no-ai", action="store_true")
    r.add_argument("--outdoor", choices=("auto", "true", "false"), default="auto")
    try:
        args = parser.parse_args(argv)
    except SystemExit as exc:
        return 2 if exc.code else 0
    if args.command == "status":
        send(status())
        return 0
    return run(args)


if __name__ == "__main__":
    sys.exit(main())
