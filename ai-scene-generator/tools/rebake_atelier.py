"""Rebakes an Atelier job into a new version of its Studio project, without Claude.

python tools/rebake_atelier.py --job <job dir> --project <v1 project dir> --out <dir> [--rename OLD=NEW]...
                               [--scene-py FILE] [--studio <Projects dir>]
"""
import argparse
import copy
import datetime
import hashlib
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / "tools"))
from web import atelier  # noqa: E402
import check_project  # noqa: E402

VERSION_SUFFIX = re.compile(r"\s·\sv(\d+)\Z")


def next_version(title, existing):
    """The new version number: one above the highest ' · v<n>' of this title among the existing titles (at least 2)."""
    base = VERSION_SUFFIX.sub("", title)
    highest = 1
    for other in list(existing) + [title]:
        found = VERSION_SUFFIX.search(other)
        if found and VERSION_SUFFIX.sub("", other) == base:
            highest = max(highest, int(found.group(1)))
        elif other == base:
            highest = max(highest, 1)
    return highest + 1


def next_title(title, existing):
    """'<name> · v<n>'; a trailing ' · v<n>' is dropped and the number counts above the existing titles."""
    return f"{VERSION_SUFFIX.sub('', title)} · v{next_version(title, existing)}"


def version_project(project, new_id, title, model_file, sha):
    new = copy.deepcopy(project)
    new.update(id=new_id, environmentId=new_id, title=title, modelFile=model_file, modelSha256=sha)
    editor = new["editor"]
    editor["environmentId"] = new_id
    editor["modelUrl"] = model_file
    for zone in editor["zones"]:
        zone["environmentId"] = new_id
    return new


def version_build(build, derived_from, now_utc):
    new = copy.deepcopy(build)
    new["version"] = max(2, int(build.get("version", 1)) + 1)
    new["derivedFrom"] = derived_from
    new["createdUtc"] = now_utc
    return new


def run(args, what):
    result = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=45 * 60)
    if result.returncode != 0:
        tail = "\n".join((result.stdout + result.stderr).strip().splitlines()[-8:])
        raise SystemExit(f"{what} failed:\n{tail}")


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--job", required=True)
    ap.add_argument("--project", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--rename", action="append", default=[], metavar="OLD=NEW")
    ap.add_argument("--scene-py")
    ap.add_argument("--studio")
    args = ap.parse_args(argv)

    job, project_dir, out = Path(args.job).resolve(), Path(args.project).resolve(), Path(args.out).resolve()
    if out == job or job in out.parents:
        raise SystemExit("--out must be outside the job folder; the job folder is read-only.")
    if any("=" not in r for r in args.rename):
        raise SystemExit("--rename takes OLD=NEW.")

    # Every precondition is checked here, before the first Blender call.
    if not job.is_dir():
        raise SystemExit(f"Job folder {job} does not exist.")
    if not (job / "scene.blend").is_file():
        raise SystemExit(f"{job / 'scene.blend'} is missing; the job has no scene to rebake.")
    studio = Path(args.studio).resolve() if args.studio else None
    if studio and not studio.is_dir():
        raise SystemExit(f"--studio {studio} is not an existing folder.")
    if not (project_dir / "project.json").is_file():
        raise SystemExit(f"{project_dir / 'project.json'} is missing; --project must be the v1 project folder.")
    old = json.loads((project_dir / "project.json").read_text(encoding="utf-8"))
    existing = []
    for folder in ([studio] if studio else []) + [project_dir.parent]:
        for pj in folder.glob("*/project.json"):
            try:
                existing.append(json.loads(pj.read_text(encoding="utf-8"))["title"])
            except (ValueError, KeyError, OSError):
                pass
    number = next_version(old["title"], existing)
    title = f"{VERSION_SUFFIX.sub('', old['title'])} · v{number}"
    new_id = f"{old['id']}-v{number}"
    dest = out / new_id
    for taken in [dest] + ([studio / new_id] if studio else []):
        if taken.exists():
            raise SystemExit(f"{taken} already exists; remove it or pick another --out.")

    work = out / "work"
    work.mkdir(parents=True, exist_ok=True)
    blend = work / "scene.blend"
    shutil.copy2(job / "scene.blend", blend)
    if args.rename:
        run([atelier.BLENDER, "-b", str(blend), "--python-exit-code", "1", "--python",
             str(ROOT / "blender" / "rename_objects.py"), "--"] + args.rename, "Rename")
    glb = work / "scene.glb"
    glb.unlink(missing_ok=True)
    run([atelier.BLENDER, "-b", str(blend), "--python-exit-code", "1", "--python",
         str(ROOT / "blender" / "bake.py"), "--", str(glb)], "Bake")
    if not glb.is_file():
        raise SystemExit("Bake produced no GLB.")

    sha = hashlib.sha256(glb.read_bytes()).hexdigest()
    model_file = f"assets/{sha}.glb"
    (dest / "assets").mkdir(parents=True)
    shutil.copy2(glb, dest / model_file)
    (dest / "project.json").write_text(
        json.dumps(version_project(old, new_id, title, model_file, sha), ensure_ascii=False, indent=2), encoding="utf-8")
    shutil.copy2(project_dir / "thumbnail.jpg", dest / "thumbnail.jpg")
    source = dest / "source"
    source.mkdir()
    for item in (project_dir / "source").iterdir():
        if item.name not in ("build.json", "scene.py"):
            shutil.copy2(item, source / item.name)
    shutil.copy2(args.scene_py or project_dir / "source" / "scene.py", source / "scene.py")
    build = json.loads((project_dir / "source" / "build.json").read_text(encoding="utf-8"))
    now = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    (source / "build.json").write_text(json.dumps(version_build(build, old["id"], now), ensure_ascii=False, indent=2),
                                       encoding="utf-8")

    check_project.check(dest)
    print(f"Project checked: {dest}")
    if studio:
        target = studio / new_id
        shutil.copytree(dest, target)
        print(f"Copied to Studio: {target}")


if __name__ == "__main__":
    main()
