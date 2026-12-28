"""Command-line tool Claude Code uses inside an Atelier job folder (the current directory).

    python atelier.py stage <1-7> --voice "<one Turkish inner-voice sentence>"
        Builds scene.py up to that layer in headless Blender and renders stages/<n>.jpg.
        On success the web studio shows the picture and the sentence at once.
    python atelier.py hotspots
        Validates hotspots.json (training points in Blender coordinates).
    python atelier.py model --voice "<one plain English sentence>"
        Builds model.py in headless Blender and joins four views into stages/<n>.jpg.
    python atelier.py model-check
        Validates model.json (titles, descriptions, mount).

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
MOUNTS = ("floor", "wall", "floor_or_wall")
MODEL_VIEWS = [("Front", "view_front.png"), ("3/4", "view_3q.png"), ("Side", "view_side.png"), ("Back", "view_back.png")]
WORK = Path.cwd()


def event(**data):
    with open(WORK / "events.jsonl", "a", encoding="utf-8") as f:
        f.write(json.dumps({"t": round(time.time(), 2), **data}, ensure_ascii=False) + "\n")


def _run_blender(script: str, extra_args: list[str]) -> tuple[subprocess.CompletedProcess, str]:
    # Blender's Python ignores PYTHONPATH, so put the kit folder on sys.path before the script runs.
    boot = f"import sys; sys.path.insert(0, {str(HERE)!r})"
    proc = subprocess.run([BLENDER, "-b", "--factory-startup", "--python-exit-code", "1", "--python-expr", boot,
                           "--python", str(WORK / script), "--", str(WORK), *extra_args],
                          capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=420)
    return proc, proc.stdout + proc.stderr


def _fail_blender(proc: subprocess.CompletedProcess, out: str, script: str, stage_n: int, name: str) -> int:
    lines = [line for line in out.splitlines() if line.strip()]
    start = next((i for i, line in enumerate(lines) if line.startswith("Traceback")), max(0, len(lines) - 40))
    print(f"BLENDER FAILED (exit {proc.returncode}). Fix {script} and run it again.\n")
    print("\n".join(lines[start:start + 60]))
    event(type="retry", stage=stage_n, name=name)
    return 1


def _voice_arg(args: list[str]) -> str:
    if "--voice" in args:
        idx = args.index("--voice")
        if idx + 1 < len(args):
            return args[idx + 1]
    return ""


def stage(n: int, voice: str) -> int:
    if not (WORK / "scene.py").is_file():
        print("ERROR: write scene.py first")
        return 2
    event(type="building", stage=n, name=NAMES[n - 1])
    started = time.time()
    proc, out = _run_blender("scene.py", [str(n)])
    png = WORK / "stages" / f"{n}.png"
    if proc.returncode != 0 or not png.is_file():
        return _fail_blender(proc, out, "scene.py", n, NAMES[n - 1])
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


def model(voice: str) -> int:
    if not (WORK / "model.py").is_file():
        print("ERROR: write model.py first")
        return 2
    stages_dir = WORK / "stages"
    stages_dir.mkdir(exist_ok=True)
    n = max([int(p.stem) for p in stages_dir.glob("*.jpg") if p.stem.isdigit()], default=0) + 1
    event(type="building", stage=n, name="model")
    started = time.time()
    proc, out = _run_blender("model.py", [])
    pngs = [(label, stages_dir / fname) for label, fname in MODEL_VIEWS]
    if proc.returncode != 0 or not all(p.is_file() for _, p in pngs):
        return _fail_blender(proc, out, "model.py", n, "model")
    from PIL import Image, ImageDraw
    sheet = Image.new("RGB", (1280, 960))
    draw = ImageDraw.Draw(sheet)
    for idx, (label, png) in enumerate(pngs):
        x, y = (idx % 2) * 640, (idx // 2) * 480
        with Image.open(png) as img:
            sheet.paste(img.convert("RGB"), (x, y))
        draw.text((x + 10, y + 8), label, fill=(40, 40, 40))
        png.unlink()
    jpg = stages_dir / f"{n}.jpg"
    sheet.save(jpg, quality=88)
    lines = out.splitlines()
    stats = next((line for line in lines if line.startswith("STATS")), "")
    warnings = [line for line in lines if line.startswith("WARNING")]
    seconds = round(time.time() - started, 1)
    event(type="stage", stage=n, name="model", image=f"stages/{n}.jpg", voice=voice.strip()[:320],
          stats=stats.replace("STATS ", ""), seconds=seconds)
    print(f"OK model {n} rendered to stages/{n}.jpg in {seconds:.0f}s. {stats}")
    for w in warnings:
        print(w)
    print(f"Look at stages/{n}.jpg (Read it) and compare with your reference.")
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


def validate_model_json(data: dict) -> dict:
    assert isinstance(data, dict), "root must be a JSON object"
    for field in ("title_en", "title_tr"):
        val = data.get(field)
        assert isinstance(val, str) and 1 <= len(val.strip()) <= 40 and len(val) <= 40, f"{field}: 1-40 characters"
    for field in ("description_en", "description_tr"):
        val = data.get(field)
        assert isinstance(val, str) and 1 <= len(val.strip()) <= 400 and len(val) <= 400, f"{field}: 1-400 characters"
    assert data.get("mount") in MOUNTS, f"mount must be one of {MOUNTS}"
    return data


def model_check() -> int:
    try:
        data = validate_model_json(json.loads((WORK / "model.json").read_text(encoding="utf-8")))
    except Exception as exc:  # noqa: BLE001  (the message is for Claude to fix the file)
        print(f"model.json INVALID: {type(exc).__name__}: {exc}")
        return 1
    title_en = data["title_en"].strip()
    event(type="model", title=title_en)
    print(f"OK model.json: {title_en}")
    return 0


if __name__ == "__main__":
    args = sys.argv[1:]
    if args[:1] == ["stage"] and len(args) >= 2 and args[1].isdigit() and 1 <= int(args[1]) <= 7:
        sys.exit(stage(int(args[1]), _voice_arg(args)))
    if args[:1] == ["hotspots"]:
        sys.exit(hotspots())
    if args[:1] == ["model"]:
        sys.exit(model(_voice_arg(args)))
    if args[:1] == ["model-check"]:
        sys.exit(model_check())
    print(__doc__)
    sys.exit(2)
