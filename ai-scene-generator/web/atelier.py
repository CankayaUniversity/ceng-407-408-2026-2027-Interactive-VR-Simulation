"""Atelier mode: Claude Code (the user's own subscription, no API key) builds the scene in Blender, layer by layer.

The server starts `claude -p` headless inside a job folder with a strict tool allow-list. Claude writes scene.py
and runs `python atelier.py stage <n>` for each of the seven layers; every finished layer is a real Blender render
that the browser shows at once (the server follows events.jsonl). Afterwards the server bakes the scene into a GLB
and writes a validated Workplace Studio project.

Requirements on this computer: Claude Code CLI logged in once (`claude` then `/login`), Blender 5.2.
No API key is used: ANTHROPIC_* variables are removed from Claude Code's environment so it uses the subscription.
"""
from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
import threading
import time
import unicodedata
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))
import paths  # noqa: E402

KIT = ROOT / "blender"
_PF = os.environ.get("ProgramW6432") or os.environ.get("ProgramFiles")
_DEFAULT_BLENDER = str(Path(_PF) / "Blender Foundation" / "Blender 5.2" / "blender.exe") if _PF else (shutil.which("blender") or "blender")
BLENDER = os.environ.get("SAHNE_BLENDER", _DEFAULT_BLENDER)
NAMES = ["form", "colour", "material", "light", "detail", "atmosphere", "camera"]
TR = {n: n.upper() for n in NAMES}  # stage names shown in the log
TIMEOUT = int(os.environ.get("SAHNE_ATELIER_TIMEOUT", str(60 * 60)))
VOICE_TR = (
    'Run `python atelier.py stage <n> --voice "<one Turkish sentence>"`. The voice line is the painter\'s quiet\n'
    '   inner monologue for this layer, about THIS scene (name concrete things), 1-2 sentences, max 200 characters,\n'
    '   literary and slightly melancholic. Never mention AI, code or Blender in it.'
)
VOICE_EN = (
    'Run python atelier.py stage <n> --voice "<one plain English sentence>". The voice line says, in the present '
    'tense and in plain words, what this layer adds to THIS scene (name the concrete things), for example '
    '"Placing the ceiling lights above the bed and warming them a little." One sentence, at most 120 characters, '
    'no poetry, never mention AI, code or Blender.'
)


def claude_exe() -> str | None:
    """The native Claude Code binary (calling it directly avoids cmd.exe quoting of the long brief)."""
    if os.environ.get("SAHNE_CLAUDE_EXE"):
        return os.environ["SAHNE_CLAUDE_EXE"]
    found = shutil.which("claude.cmd") or shutil.which("claude")
    if found:
        native = Path(found).parent / "node_modules" / "@anthropic-ai" / "claude-code" / "bin" / "claude.exe"
        return str(native if native.is_file() else found)
    return None


def _clean_env() -> dict:
    """Claude Code's environment: no API keys (so the subscription login is used) and no parent-session markers."""
    env = {k: v for k, v in os.environ.items() if not k.startswith(("ANTHROPIC_", "CLAUDE"))}
    env["PATH"] = str(Path(sys.executable).parent) + os.pathsep + env.get("PATH", "")  # `python` = this venv
    env["PYTHONIOENCODING"] = "utf-8"
    return env


_status = {"state": "checking", "detail": ""}


def signed_in() -> tuple[bool, str]:
    """(Claude Code is installed and logged in, how it logged in or why not). Runs `claude auth status` (no model call)."""
    exe = claude_exe()
    if not exe:
        return False, "no-cli"
    try:
        out = subprocess.run([exe, "auth", "status"], capture_output=True, text=True, timeout=30, env=_clean_env(),
                             encoding="utf-8", errors="replace")
        try:
            info = json.loads(out.stdout)
        except ValueError:
            info = {}
        # authMethod tells whether this is the claude.ai subscription or a billed Console login
        return (True, str(info.get("authMethod", ""))) if info.get("loggedIn") else (False, "not-logged-in")
    except Exception as exc:  # noqa: BLE001
        return False, type(exc).__name__


def probe() -> dict:
    """Is Claude Code installed and logged in, and is Blender there? Runs `claude auth status` (no model call).
    `claude` in the result: signed in, with or without Blender (video rooms need only that)."""
    logged, why = signed_in()
    if not logged and why == "no-cli":
        _status.update(state="off", detail="no-cli", claude=False)
    elif not Path(BLENDER).is_file():
        _status.update(state="off", detail="no-blender", claude=logged)
    else:
        _status.update(state="ready" if logged else "off", detail="" if logged else why, auth=why if logged else "", claude=logged)
    return dict(_status)


def status() -> dict:
    return dict(_status)


def slug(text: str) -> str:
    text = unicodedata.normalize("NFKD", text.replace("ı", "i")).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", text).strip("-")[:40] or "sahne"


def palette(photo: Path, n: int = 5) -> list[str]:
    small = Image.open(photo).convert("RGB")
    small.thumbnail((160, 160))
    quant = small.quantize(colors=n, method=Image.Quantize.MEDIANCUT)
    pal = quant.getpalette()[: n * 3]
    counts = sorted(quant.getcolors(), reverse=True)
    return ["#%02x%02x%02x" % tuple(pal[i * 3: i * 3 + 3]) for _, i in counts][:n]


def prepare(job_id: str, photo: Path, request_text: str) -> Path:
    work = paths.engine_dir("jobs") / job_id
    (work / "stages").mkdir(parents=True, exist_ok=True)
    image = Image.open(photo).convert("RGB")
    image.thumbnail((1600, 1600), Image.LANCZOS)
    image.save(work / "photo.jpg", quality=90)
    (work / "request.txt").write_text(request_text.strip() or "(empty)", encoding="utf-8")
    write_launcher(work)
    return work


def write_launcher(work: Path) -> None:
    """atelier.py in the job folder: runs the kit's atelier.py, so Claude only ever runs `python atelier.py ...`."""
    real = (KIT / "atelier.py").as_posix()
    (work / "atelier.py").write_text(
        f'import runpy, sys\nsys.argv[0] = {real!r}\nrunpy.run_path({real!r}, run_name="__main__")\n', encoding="utf-8")


def brief(request_text: str, voice: str = "tr") -> str:
    text = (HERE / "atelier_brief.md").read_text(encoding="utf-8")
    return text.format(kit=KIT.as_posix(), request=request_text.strip() or "(no request: model what the photo shows)",
                       voice=VOICE_EN if voice == "en" else VOICE_TR)


def _short_tool(block: dict) -> str | None:
    name, args = block.get("name"), block.get("input") or {}
    if name == "Read":
        target = Path(str(args.get("file_path", ""))).name
        if target.startswith("photo_"):
            return f"Looking at {target}"
        return {"photo.jpg": "Looking at the photo", "atelier_kit.py": "Reading the kit",
                "atelier_model.py": "Reading the model runner", "living_room.py": "Reading the kit",
                "bedroom_detail.py": "Reading the kit", "bedroom.py": "Reading the sample scene"
                }.get(target, f"Looking at {target}" if target else None)
    if name in ("Write", "Edit"):
        return f"Writing {Path(str(args.get('file_path', ''))).name}"
    if name == "Bash":
        cmd = str(args.get("command", ""))
        m = re.search(r"stage\s+(\d)", cmd)
        if m:
            return f"Blender: building layer {m.group(1)} ({TR[NAMES[int(m.group(1)) - 1]]})"
        if "model-check" in cmd:
            return "Checking model.json"
        if re.search(r"\bmodel\b", cmd):
            return "Blender: building the model"
        if "hotspots" in cmd:
            return "Checking the training points"
    return None


def run(job, log, progress) -> dict:
    """Runs one atelier job end to end. Emits SSE events through job.emit. Returns the result payload."""
    work = prepare(job.id, job.photo, job.request_text)
    job.emit("analysis", title_tr=job.options.get("title", ""), summary_tr="", context_en="", outdoor=False,
             focus_objects_en=[], palette=palette(work / "photo.jpg"), voices={}, source="atelier", model="Claude Code")
    final = drive_claude(work, brief(job.request_text, job.options.get("voice", "tr")), job, log, progress)
    r = bake_and_export(work, job, log, progress)
    return {"env_id": r["env_id"], "title": r["title"], "summary": r["summary"], "studio_dir": r["studio_dir"],
            "turns": final.get("num_turns"), "minutes": round(final.get("duration_ms", 0) / 60000, 1),
            "job_dir": str(work)}


def drive_claude(work: Path, brief_text: str, job, log, progress,
                 required: tuple[str, ...] = ("scene.blend", "hotspots.json"), max_turns: int = 150) -> dict:
    """Runs Claude Code headless in the job folder until `required` files exist; returns its result."""
    exe = claude_exe()
    if not exe:
        raise RuntimeError("Claude Code was not found. Install it with npm i -g @anthropic-ai/claude-code, then run `claude` and /login.")
    args = [exe, "-p", brief_text, "--output-format", "stream-json", "--verbose",
            "--setting-sources", "project", "--strict-mcp-config", "--permission-mode", "dontAsk",
            "--allowedTools", "Read", "Glob", "Grep", "Edit(./**)", "Write(./**)", "Bash(python atelier.py:*)",
            "PowerShell(python atelier.py:*)",  # the shell newer Claude Code versions use on Windows
            "--max-turns", str(max_turns)]
    if os.environ.get("SAHNE_ATELIER_MODEL"):
        args += ["--model", os.environ["SAHNE_ATELIER_MODEL"]]
    log("CLAUDE", "Claude Code is entering the workshop (subscription login, no API key)...")
    proc = subprocess.Popen(args, cwd=work, env=_clean_env(), stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace",
                            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    final = {}
    stop = threading.Event()

    def follow_events():
        path, offset, seen = work / "events.jsonl", 0, set()
        while not stop.is_set() or (path.is_file() and path.stat().st_size > offset):
            if path.is_file() and path.stat().st_size > offset:
                with open(path, encoding="utf-8") as f:
                    f.seek(offset)
                    chunk = f.read()
                    offset = f.tell()
                for line in chunk.splitlines():
                    try:
                        ev = json.loads(line)
                    except ValueError:
                        continue
                    if ev.get("type") == "stage":
                        n = int(ev["stage"])
                        first = n not in seen
                        seen.add(n)
                        job.emit("stage_shot", stage=n, name=ev["name"], voice=ev.get("voice", ""),
                                 url=f"/api/atelier/{job.id}/stages/{n}.jpg?v={int(ev['t'])}", redo=not first,
                                 stats=ev.get("stats", ""), seconds=ev.get("seconds"))
                        if ev["name"] == "model":
                            log("BLENDER", f"Model pass {n} ready ({ev.get('seconds')} s · {ev.get('stats', '')})")
                            progress(min(0.82, 0.12 + 0.12 * n))
                        else:
                            log("BLENDER", f"Layer {n} · {TR[ev['name']]} ready ({ev.get('seconds')} s · {ev.get('stats', '')})")
                            progress(0.06 + 0.11 * n)
                    elif ev.get("type") == "retry":
                        if ev.get("name") == "model":
                            log("BLENDER", f"Model pass {ev['stage']} failed; Claude is fixing it.")
                        else:
                            log("BLENDER", f"Layer {ev['stage']} failed; Claude is fixing it.")
                    elif ev.get("type") == "hotspots":
                        log("OBJECTS", f"{ev['count']} training points written: {ev['title']}")
                    elif ev.get("type") == "model":
                        log("MODEL", f"Model details checked: {ev['title']}")
            time.sleep(0.5)

    follower = threading.Thread(target=follow_events, daemon=True)
    follower.start()
    watchdog = threading.Timer(TIMEOUT, proc.kill)  # a stuck run must not block the queue forever
    watchdog.start()
    try:
        for raw in proc.stdout:
            try:
                msg = json.loads(raw)
            except ValueError:
                continue
            if msg.get("type") == "assistant":
                for block in msg.get("message", {}).get("content", []):
                    if block.get("type") == "tool_use":
                        text = _short_tool(block)
                        if text:
                            log("CLAUDE", text)
                    elif block.get("type") == "text" and block.get("text", "").strip():
                        log("CLAUDE", block["text"].strip().splitlines()[0][:200])
            elif msg.get("type") == "result":
                final = msg
        proc.wait(timeout=60)
    finally:
        watchdog.cancel()
        stop.set()
        follower.join(timeout=5)
        if proc.poll() is None:
            proc.kill()

    if final.get("is_error") or final.get("subtype", "success") != "success":
        reason = str(final.get("result") or final.get("subtype") or "unknown error")
        if "login" in reason.lower():
            reason = "Claude Code is not logged in. Run `claude` in a terminal, then /login."
        raise RuntimeError(f"Claude Code could not finish the job: {reason}")
    denied = final.get("permission_denials") or []
    if denied:
        log("CLAUDE", f"{len(denied)} disallowed actions were blocked.")
    missing = [name for name in required if not (work / name).is_file()]
    if missing:
        raise RuntimeError(f"Claude Code did not complete the job ({' or '.join(missing)} is missing).")
    return final


def bake_and_export(work: Path, job, log, progress, export: bool = True) -> dict:
    """Bakes scene.blend into a GLB and writes output/<env_id> (copied to Studio Projects when export is set)."""
    log("MODEL", "Baking the scene to GLB (colour, ambient occlusion, normals; Cycles)...")
    progress(0.86)
    glb = work / "out" / "scene.glb"
    glb.parent.mkdir(exist_ok=True)
    bake = subprocess.run([BLENDER, "-b", str(work / "scene.blend"), "--python-exit-code", "1", "--python",
                           str(KIT / "bake.py"), "--", str(glb)], capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=45 * 60, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    if bake.returncode != 0 or not glb.is_file():
        tail = "\n".join((bake.stdout + bake.stderr).strip().splitlines()[-8:])
        raise RuntimeError(f"Baking failed: {tail[-400:]}")
    log("MODEL", f"GLB ready: {glb.stat().st_size / 1e6:.1f} MB")
    progress(0.94)

    sys.path.insert(0, str(KIT))
    import to_studio
    data = json.loads((work / "hotspots.json").read_text(encoding="utf-8"))
    title = (job.options.get("title") or data["title"]).strip()[:100]
    data["title"] = title
    (work / "hotspots.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    env_id = f"ai-{slug(title)}-atolye-{job.id[:6]}"
    _, out_dir, studio = to_studio.from_hotspots_json(work / "hotspots.json", glb, env_id, export,
                                                     lambda m: log("STUDIO", m))
    for n in range(1, 8):
        shot = work / "stages" / f"{n}.jpg"
        if shot.is_file():
            shutil.copy2(shot, out_dir / f"stage_{n}.jpg")
    if (work / "stages" / "7.jpg").is_file():
        shutil.copy2(work / "stages" / "7.jpg", out_dir / "thumb.jpg")
    return {"env_id": env_id, "title": title, "summary": data.get("summary", ""),
            "studio_dir": str(studio) if studio else "", "out_dir": str(out_dir)}
