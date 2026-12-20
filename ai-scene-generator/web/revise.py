"""Revise: change a saved Workplace Studio scene with a request, new photos, or both (Atelier mode).

The job folder starts from the saved scene: its photos (photo.jpg, photo-2.jpg ...), the scene.py that built it
and its training points with their ids (current_points.json, Blender coordinates). Claude Code changes what the
request asks for and runs the seven layers again; the server bakes the GLB, keeps what only Studio knows
(equipment, bed trainings and exams, practice targets) and saves the result as a new project. The old one stays.
"""
from __future__ import annotations

import json
import shutil
import sys
from pathlib import Path

from PIL import Image

import paths
from . import atelier

HERE = Path(__file__).resolve().parent
PHOTO_TYPES = (".jpg", ".jpeg", ".png", ".webp")
MAX_NEW_PHOTOS = 3
CARRIED = ("equipment", "bedTrainings", "bedExams", "navigationMode")
SCENE_KEPT = ("`scene.py` is the script that built the current scene. Read it first, change only what the request "
              "needs and leave the rest exactly as it is.")
SCENE_REBUILT = ("There is no `scene.py` from the earlier build: build the scene from scratch from all the photos, "
                 "as described above.")


def to_blender(p) -> list[float]:
    """Studio/glTF coordinates (y up) back to Blender (z up): the inverse of to_studio.g."""
    a, b, c = p
    return [a, -c, b]


def current_points(project: dict) -> dict:
    """The scene's training points as hotspots.json (Blender coordinates), ids kept.

    Points are grouped by area in the order they first appear; the first point of an area is the main point and
    looks from the area's camera, the rest are its subs. Points without an area look from the overview."""
    editor = project.get("editor") or {}
    zones = {z.get("id"): z for z in editor.get("zones") or []}
    overview = project.get("overview") or {}
    overview_eye = to_blender(overview.get("position", [0, 1.65, 4.5]))
    groups: dict = {}
    for spot in editor.get("hotspots") or []:
        groups.setdefault(spot.get("zoneId"), []).append(spot)
    points = []
    for zone_id, (main, *subs) in groups.items():
        zone = zones.get(zone_id)
        camera = (zone or {}).get("camera")
        eye = to_blender(camera["position"]) if camera and zone_id != "overview" else overview_eye
        points.append({"id": main["id"], "title": main["title"], "description": main.get("description") or "",
                       "position": to_blender(main["position"]), "eye": eye,
                       "subs": [{"id": s["id"], "title": s["title"], "description": s.get("description") or "",
                                 "position": to_blender(s["position"])} for s in subs]})
    return {"title": project.get("title", ""), "summary": "",
            "overview": {"eye": overview_eye, "target": to_blender(overview.get("target", [0, 1.65, 0]))},
            "hotspots": points}


def source_photos(project_dir: Path) -> list[Path]:
    """The scene's photos as Studio saves them: source/photo.*, photo-2.*, ... up to the first gap."""
    source = Path(project_dir) / "source"
    found = []
    for n in range(1, 17):
        stem = "photo" if n == 1 else f"photo-{n}"
        photo = next((source / (stem + ext) for ext in PHOTO_TYPES if (source / (stem + ext)).is_file()), None)
        if photo is None:
            break
        found.append(photo)
    return found


def _save_photo(source: Path, target: Path) -> None:
    with Image.open(source) as opened:
        image = opened.convert("RGB")
    image.thumbnail((1600, 1600), Image.LANCZOS)
    image.save(target, quality=90)


def prepare(job_id: str, project_dir: Path, new_photos: list[Path], request_text: str,
            jobs_root: Path | None = None) -> Path:
    """Seeds the job folder from the saved scene; the new photos come after the scene's own."""
    project_dir = Path(project_dir).resolve()
    photos = source_photos(project_dir)
    if not photos:
        raise ValueError("This scene has no source photo.")
    project = json.loads((project_dir / "project.json").read_text(encoding="utf-8"))
    work = Path(jobs_root if jobs_root is not None else paths.engine_dir("jobs")) / job_id
    (work / "stages").mkdir(parents=True, exist_ok=True)
    for n, photo in enumerate(photos + [Path(p) for p in new_photos], start=1):
        _save_photo(photo, work / ("photo.jpg" if n == 1 else f"photo-{n}.jpg"))
    if (project_dir / "source" / "scene.py").is_file():
        shutil.copyfile(project_dir / "source" / "scene.py", work / "scene.py")
    (work / "request.txt").write_text(request_text.strip() or "(empty)", encoding="utf-8")
    (work / "current_points.json").write_text(json.dumps(current_points(project), ensure_ascii=False, indent=2),
                                              encoding="utf-8")
    (work / "revise.json").write_text(json.dumps({"project": str(project_dir), "title": project.get("title", "")},
                                                 ensure_ascii=False, indent=2), encoding="utf-8")
    atelier.write_launcher(work)
    return work


def brief(request_text: str, has_scene: bool, voice: str = "tr") -> str:
    text = (HERE / "atelier_revise_brief.md").read_text(encoding="utf-8")
    return atelier.brief(request_text, voice=voice) + "\n\n" + text.format(scene=SCENE_KEPT if has_scene else SCENE_REBUILT)


def carry_over(previous: dict, revised: dict) -> tuple[dict, list[str]]:
    """Keeps what only Studio knows and lists the points that went away with their objects.

    Equipment, bed trainings and exams and the navigation mode come from the previous version; points with the same
    id keep their practice target (targetNode, targetPosition). Videos stay with the previous version."""
    merged = json.loads(json.dumps(revised))
    for key in CARRIED:
        if key in previous:
            merged[key] = json.loads(json.dumps(previous[key]))
    before = {h["id"]: h for h in (previous.get("editor") or {}).get("hotspots") or []}
    kept = set()
    for spot in (merged.get("editor") or {}).get("hotspots") or []:
        kept.add(spot["id"])
        old = before.get(spot["id"])
        for key in ("targetNode", "targetPosition"):
            if old and old.get(key) is not None:
                spot[key] = json.loads(json.dumps(old[key]))
    dropped = [h.get("title", "") for h in before.values() if h["id"] not in kept]
    return merged, dropped


def run(job, log, progress) -> dict:
    """Runs one revision end to end: atelier.run's result fields plus job_dir and dropped."""
    project_dir = Path(job.options["project"]).resolve()
    previous = json.loads((project_dir / "project.json").read_text(encoding="utf-8"))  # before the long run
    work = prepare(job.id, project_dir, [Path(p) for p in job.options.get("photos", [])], job.request_text)
    job.emit("analysis", title_tr=job.options.get("title", ""), summary_tr="", context_en="", outdoor=False,
             focus_objects_en=[], palette=atelier.palette(work / "photo.jpg"), voices={}, source="atelier",
             model="Claude Code")
    final = atelier.drive_claude(work, brief(job.request_text, (work / "scene.py").is_file(),
                                             job.options.get("voice", "tr")), job, log, progress)
    r = atelier.bake_and_export(work, job, log, progress, export=False)
    out_dir = Path(r["out_dir"])
    merged, dropped = carry_over(previous, json.loads((out_dir / "project.json").read_text(encoding="utf-8")))
    (out_dir / "project.json").write_text(json.dumps(merged, ensure_ascii=False, indent=2), encoding="utf-8")
    sys.path.insert(0, str(atelier.KIT))
    import to_studio
    studio = to_studio._check_and_export(out_dir, r["env_id"], merged["modelFile"], out_dir / merged["modelFile"],
                                         True, lambda m: log("STUDIO", m))
    return {"env_id": r["env_id"], "title": r["title"], "summary": r["summary"],
            "studio_dir": str(studio) if studio else "", "turns": final.get("num_turns"),
            "minutes": round(final.get("duration_ms", 0) / 60000, 1), "job_dir": str(work), "dropped": dropped}
