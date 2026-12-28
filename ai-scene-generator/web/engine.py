"""Headless scene engine for Workplace Studio.

Studio starts this as a child process for one photo; there is no browser and no port. Every job event (phase, log,
progress, stage_shot, analysis, voice, result, error) is written to stdout as one JSON line. The *_url fields the web
page used are kept, and each one also gets a matching *_path field with the absolute file path Studio can load.

    python -m web.engine run --photo room.jpg --mode atelier --request "..." [--title ...] [--max-hotspots 8]
                             [--request-file request.txt] [--walking] [--no-ai] [--outdoor auto|true|false]
    python -m web.engine run --mode video --video walk.mp4 [--title ...]   # a room from a phone video (video2scene)
    python -m web.engine revise --project <Studio scene folder> [--request "..."] [--request-file request.txt]
                                [--photo extra.jpg (up to 3)] [--title ...]
                                    # changes a saved Atelier scene; the result is a new project, the old one stays
    python -m web.engine model --request <utf-8 text file> [--photo <image>]... [--voice en|tr]
                                    # models one thing in Blender and outputs one baked GLB
    python -m web.engine status        # one JSON line: what is ready (Atelier login, AI director, local vision)

Anything else the pipeline prints (Blender, model loading) goes to stderr, so stdout stays clean JSON lines.
Exit code: 0 when the job produced a project, 1 on error, 2 on bad arguments.
"""
from __future__ import annotations

import argparse
import io
import json
import os
import sys
import threading
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import paths  # noqa: E402

_models = paths.models_dir()
# Model weights stay in the models folder; no telemetry.
os.environ.setdefault("HF_HOME", str(_models / "hf"))
os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("OLLAMA_MODELS", str(_models / "ollama"))
os.environ.setdefault("OLLAMA_HOST", "127.0.0.1:11434")

from photo2scene.vlm import ensure_ollama, ollama_up  # noqa: E402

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
                path = paths.engine_dir("scenes") / env_id / parts[4]
            elif parts[3] == "project.json":
                path = paths.engine_dir("scenes") / env_id / "project.json"
        elif parts[:2] == ["api", "atelier"] and len(parts) == 5 and parts[3] == "stages":
            path = paths.engine_dir("jobs") / parts[2] / "stages" / parts[4]
        if path is not None:
            extra[key[:-3] + "path"] = str(path)
    return {**event, **extra}


def status() -> dict:
    from . import atelier, director
    atelier.probe()
    director.probe()
    ai = director.status()
    return {"type": "status", "atelier": atelier.status(), "claudeReady": atelier.status().get("claude", False), "ai": ai["status"], "provider": ai["provider"],
            "model": ai["model"], "localVision": ollama_up(), "videoTools": _video_tools()}


def _video_tools() -> bool:
    from video2scene.tools import find
    return find() is not None


def _request(args) -> str | None:
    """The request text (--request or --request-file); None after an error event."""
    try:
        request = Path(args.request_file).read_text(encoding="utf-8-sig") if args.request_file else args.request or ""
    except OSError as exc:
        send({"type": "error", "message": f"The request file could not be read: {exc}"})
        return None
    return request.strip()[:1200]


def _drive(job, started: dict) -> int:
    """Runs a job, writing every event to stdout. Exit code 0 when it produced a project."""
    from . import jobs

    produced = False
    original = job.emit

    def emit(kind: str, **data) -> None:
        nonlocal produced
        original(kind, **data)
        produced = produced or kind == "result"
        send(with_paths(job.events[-1]))

    job.emit = emit
    send(started)
    try:
        jobs.run_job(job)
    except Exception as exc:
        import traceback
        traceback.print_exc()
        job.emit("error", message=str(exc) or type(exc).__name__)
    return 0 if produced else 1


def _require_atelier() -> bool:
    from . import atelier
    atelier.probe()
    if atelier.status().get("state") != "ready":
        send({"type": "error", "message": "Atelier is not ready: Claude Code must be logged in "
                                          "(run `claude` in a terminal, then /login)."})
        return False
    return True


def run(args) -> int:
    if args.mode == "video":
        from video2scene import pipeline
        finish = args.finish
        if finish:
            from . import atelier
            finish, why = atelier.signed_in()
            if not finish:
                send({"type": "log", "tag": "CLAUDE", "text": f"Claude Code is not signed in ({why}): the room stays as built."})
        return pipeline.run(Path(args.video).resolve(), args.title or "", send, finish=finish)
    from . import jobs

    photo = Path(args.photo).resolve()
    if not photo.is_file():
        send({"type": "error", "message": f"Photo not found: {photo}"})
        return 1
    if args.mode == "atelier":
        if not _require_atelier():
            return 1
    else:
        ensure_ollama()
        if not args.no_ai:  # connect the AI director (Settings key) before the job asks whether it is ready
            from . import director
            director.probe()
    options = {"title": (args.title or "").strip()[:100], "max_hotspots": max(1, min(12, args.max_hotspots)),
               "walking": args.walking, "use_ai": not args.no_ai, "mode": args.mode,
               "outdoor": None if args.outdoor == "auto" else args.outdoor == "true", "voice": "en"}
    request = _request(args)
    if request is None:
        return 1
    job = jobs.Job(photo, request, options)
    return _drive(job, {"type": "started", "job_id": job.id, "mode": args.mode, "photo": str(photo),
                        "t": round(time.time(), 2)})


def revise_scene(args) -> int:
    """Checks the scene and the new photos first, then whether Atelier is ready; then runs the revision."""
    from . import jobs, revise

    project = Path(args.project).resolve()
    if not (project / "project.json").is_file():
        send({"type": "error", "message": f"This folder is not a Workplace Studio scene: {project}"})
        return 1
    sources = revise.source_photos(project)
    if not sources:
        send({"type": "error", "message": "This scene has no source photo."})
        return 1
    photos = _validate_photos(args.photo, revise.MAX_NEW_PHOTOS, extra=sources)
    if photos is None:
        return 1
    request = _request(args)
    if request is None:
        return 1
    if not _require_atelier():
        return 1
    options = {"title": (args.title or "").strip()[:100], "mode": "atelier", "revise": True,
               "project": str(project), "photos": [str(p) for p in photos], "voice": "en"}
    job = jobs.Job(sources[0], request, options)
    return _drive(job, {"type": "started", "job_id": job.id, "mode": "atelier", "revise": True,
                        "project": str(project), "photo": str(sources[0]), "t": round(time.time(), 2)})


def _validate_photos(paths_in: list[str], max_photos: int, extra: list[Path] = ()) -> list[Path] | None:
    from PIL import Image

    photos = [Path(p).resolve() for p in paths_in]
    if len(photos) > max_photos:
        words = {3: "three", 4: "four"}
        send({"type": "error", "message": f"At most {words.get(max_photos, max_photos)} photos can be added."})
        return None
    for photo in [*extra, *photos]:
        if not photo.is_file():
            send({"type": "error", "message": f"Photo not found: {photo}"})
            return None
        try:
            with Image.open(photo) as image:
                image.verify()
        except Exception:  # noqa: BLE001  (any decoder error means it is not a usable photo)
            send({"type": "error", "message": f"This file is not a photo: {photo.name}"})
            return None
    return photos


def model_object(args) -> int:
    from . import jobs, model_maker

    photos = _validate_photos(args.photo, model_maker.MAX_PHOTOS)
    if photos is None:
        return 1
    request = ""
    if args.request:
        try:
            request = Path(args.request).read_text(encoding="utf-8-sig").strip()[:1200]
        except OSError as exc:
            send({"type": "error", "message": f"The request file could not be read: {exc}"})
            return 1
    if not request and not photos:
        send({"type": "error", "message": "Provide a request or at least one photo."})
        return 1
    if not _require_atelier():
        return 1
    options = {"mode": "model", "photos": [str(p) for p in photos], "voice": args.voice}
    job = jobs.Job(photos[0] if photos else None, request, options)
    return _drive(job, {"type": "started", "job_id": job.id, "mode": "model", "t": round(time.time(), 2)})


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m web.engine")
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("status")
    r = sub.add_parser("run")
    r.add_argument("--photo", default="")
    r.add_argument("--video", default="", help="with --mode video: one phone video of a walk around a room")
    r.add_argument("--mode", choices=("fast", "atelier", "video"), default="atelier")
    r.add_argument("--finish", action="store_true", help="with --mode video: Claude sets colour, light, points and camera when the room is built")
    r.add_argument("--request", default="")
    r.add_argument("--request-file", default="", help="UTF-8 text file with the request (avoids command-line quoting)")
    r.add_argument("--title", default="")
    r.add_argument("--max-hotspots", type=int, default=8)
    r.add_argument("--walking", action="store_true")
    r.add_argument("--no-ai", action="store_true")
    r.add_argument("--outdoor", choices=("auto", "true", "false"), default="auto")
    v = sub.add_parser("revise")
    v.add_argument("--project", required=True, help="the Studio scene folder (project.json and source/photo.*)")
    v.add_argument("--request", default="")
    v.add_argument("--request-file", default="", help="UTF-8 text file with the request")
    v.add_argument("--photo", action="append", default=[], help="a new photo of the same place (up to 3)")
    v.add_argument("--title", default="")
    m = sub.add_parser("model")
    m.add_argument("--request", default="", help="UTF-8 text file describing the thing to model")
    m.add_argument("--photo", action="append", default=[], help="a reference photo (up to 4)")
    m.add_argument("--voice", choices=("en", "tr"), default="en")
    try:
        args = parser.parse_args(argv)
    except SystemExit as exc:
        return 2 if exc.code else 0
    print(paths.describe(), file=sys.stderr)
    if args.command == "status":
        send(status())
        return 0
    if args.command == "revise":
        return revise_scene(args)
    if args.command == "model":
        return model_object(args)
    return run(args)


if __name__ == "__main__":
    sys.exit(main())
