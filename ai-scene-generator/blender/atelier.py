"""Command-line tool Claude Code uses inside an Atelier job folder (the current directory).

    python atelier.py stage <1-7> --voice "<one Turkish inner-voice sentence>"
        Builds scene.py up to that layer in headless Blender and renders stages/<n>.jpg.
        On success the web studio shows the picture and the sentence at once.
    python atelier.py hotspots
        Validates hotspots.json (training points in Blender coordinates).

Every successful step is appended to events.jsonl, which the web server follows.
"""
import json
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
_PF = os.environ.get("ProgramW6432") or os.environ.get("ProgramFiles")
_DEFAULT_BLENDER = (
    str(Path(_PF) / "Blender Foundation" / "Blender 5.2" / "blender.exe") if _PF
    else (shutil.which("blender") or "blender")
)
BLENDER = os.environ.get("SAHNE_BLENDER", _DEFAULT_BLENDER)
NAMES = ["form", "colour", "material", "light", "detail", "atmosphere", "camera"]
WORK = Path.cwd()


def event(**data):
    with open(WORK / "events.jsonl", "a", encoding="utf-8") as f:
        f.write(json.dumps({"t": round(time.time(), 2), **data}, ensure_ascii=False) + "\n")


def stage(n: int, voice: str) -> int:
    if not (WORK / "scene.py").is_file():
        print("ERROR: write scene.py first")
        return 2
    event(type="building", stage=n, name=NAMES[n - 1])
    started = time.time()
    # Blender's Python ignores PYTHONPATH, so put the kit folder on sys.path before scene.py runs
    boot = f"import sys; sys.path.insert(0, {str(HERE)!r})"
    proc = subprocess.run([BLENDER, "-b", "--factory-startup", "--python-exit-code", "1", "--python-expr", boot,
                           "--python", str(WORK / "scene.py"), "--", str(WORK), str(n)],
                          capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=420)
    out = proc.stdout + proc.stderr
    png = WORK / "stages" / f"{n}.png"
    if proc.returncode != 0 or not png.is_file():
        lines = [line for line in out.splitlines() if line.strip()]
        start = next((i for i, line in enumerate(lines) if line.startswith("Traceback")), max(0, len(lines) - 40))
        print("BLENDER FAILED (exit %s). Fix scene.py and run the same stage again.\n" % proc.returncode)
        print("\n".join(lines[start:start + 60]))
        event(type="retry", stage=n, name=NAMES[n - 1])
        return 1
    from PIL import Image
    jpg = WORK / "stages" / f"{n}.jpg"
    Image.open(png).convert("RGB").save(jpg, quality=88)
    png.unlink()
    stats = next((line for line in out.splitlines() if line.startswith("STATS")), "")
    event(type="stage", stage=n, name=NAMES[n - 1], image=f"stages/{n}.jpg", voice=voice.strip()[:320],
          stats=stats.replace("STATS ", ""), seconds=round(time.time() - started, 1))
    print(f"OK stage {n} ({NAMES[n - 1]}) rendered to stages/{n}.jpg in {time.time() - started:.0f}s. {stats}")
    print(f"Look at stages/{n}.jpg (Read it) and compare with photo.jpg before the next stage.")
    return 0


def _vec(v, what):
    if not (isinstance(v, list) and len(v) == 3 and all(isinstance(x, (int, float)) for x in v)):
        raise ValueError(f"{what}: needs [x, y, z] numbers")


def hotspots() -> int:
    try:
        data = json.loads((WORK / "hotspots.json").read_text(encoding="utf-8"))
        assert isinstance(data.get("title"), str) and data["title"].strip(), "title missing"
        _vec(data["overview"]["eye"], "overview.eye")
        _vec(data["overview"]["target"], "overview.target")
        spots = data["hotspots"]
        assert 3 <= len(spots) <= 24, "use 3-24 hotspots"
        for i, h in enumerate(spots, 1):
            assert h.get("title", "").strip() and h.get("description", "").strip(), f"hotspot {i}: title/description"
            _vec(h["position"], f"hotspot {i}.position")
            _vec(h["eye"], f"hotspot {i}.eye")
            for k, s in enumerate(h.get("subs", []), 1):
                assert s.get("title", "").strip(), f"hotspot {i} sub {k}: title"
                _vec(s["position"], f"hotspot {i} sub {k}.position")
    except Exception as exc:  # noqa: BLE001  (the message is for Claude to fix the file)
        print(f"hotspots.json INVALID: {type(exc).__name__}: {exc}")
        return 1
    event(type="hotspots", count=len(spots), title=data["title"])
    print(f"OK hotspots.json: {len(spots)} hotspots")
    return 0


if __name__ == "__main__":
    args = sys.argv[1:]
    if args[:1] == ["stage"] and len(args) >= 2 and args[1].isdigit() and 1 <= int(args[1]) <= 7:
        voice = args[args.index("--voice") + 1] if "--voice" in args else ""
        sys.exit(stage(int(args[1]), voice))
    if args[:1] == ["hotspots"]:
        sys.exit(hotspots())
    print(__doc__)
    sys.exit(2)
