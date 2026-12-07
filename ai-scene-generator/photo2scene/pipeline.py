"""Photo -> Workplace Studio training project (project.json + assets/<sha256>.glb)."""
import datetime as dt
import hashlib
import json
import os
import re
import time
import uuid
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageOps

from . import ROOT
from . import pano
from .depth import estimate_depth, horizontal_fov
from .mesh import build_mesh, write_glb

STUDIO_PROJECTS = Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "Cengaverler" / "WorkplaceStudio" / "Projects"
OUTPUT = ROOT / "output"


def _slug(text: str) -> str:
    table = str.maketrans("çğıöşüÇĞİÖŞÜ", "cgiosuCGIOSU")
    s = re.sub(r"[^a-z0-9]+", "-", text.translate(table).lower()).strip("-")
    return s[:40] or "sahne"


def _sha256(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def _pose(position, target, fov=70.0):
    position = [float(round(v, 4)) for v in position]
    target = [float(round(v, 4)) for v in target]
    return {"position": position, "target": target, "fovDegrees": float(fov)}


def _hotspot_position(mesh, depth, box):
    """Median depth of the box's central region, projected to 3D and nudged towards the camera."""
    x1, y1, x2, y2 = box
    cx, cy = (x1 + x2) / 2, (y1 + y2) / 2
    rx, ry = max(2, (x2 - x1) * 0.2), max(2, (y2 - y1) * 0.2)
    h, w = depth.shape
    region = depth[int(max(0, cy - ry)):int(min(h, cy + ry)) + 1, int(max(0, cx - rx)):int(min(w, cx + rx)) + 1]
    d = float(np.median(region)) if region.size else float(depth[int(cy), int(cx)])
    p = mesh.project_pixel(cx, cy, d)
    toward = mesh.camera_position() - p
    n = np.linalg.norm(toward)
    return p + (toward / n * min(0.05, n * 0.1) if n > 1e-6 else 0), d


def _lowpoly_zones(env_id, room, placements, objects):
    """Overview from the best room corner, one area per object, hotspots for objects and their sub-parts."""
    hotspots, preview_boxes = [], []
    # Real geometry: cameras can stand anywhere in the room.
    ha, hb = room["half"]
    corners = [np.array([sx * (ha - 0.45), 1.7, sz * (hb - 0.45)]) for sx in (-1, 1) for sz in (-1, 1)]
    centres = [np.array([p["centre"][0], 0.9, p["centre"][1]]) for p in placements] or [np.zeros(3)]

    def score(c):
        to_mid = -c[[0, 2]] / np.linalg.norm(c[[0, 2]])
        return sum(float(np.dot(to_mid, (q - c)[[0, 2]] / max(1e-6, np.linalg.norm((q - c)[[0, 2]])))) for q in centres)

    eye0 = max(corners, key=score)
    overview = _pose(*room["overview"]) if "overview" in room else _pose(eye0, [0.0, 0.9, 0.0], 70)
    zones = [{"id": "overview", "title": "Genel bakış", "environmentId": env_id, "order": 0,
              "calibration": "reviewed", "camera": overview}]
    for n, pl in enumerate(placements, start=1):
        o = objects[pl["i"]]
        p = np.array([pl["centre"][0], pl["anchor_y"], pl["centre"][1]])
        target = np.array([p[0], min(p[1], 1.2) if pl["kind"] not in ("surgical_light", "ceiling_light") else p[1], p[2]])
        back = max(pl["w"], pl["d"]) + 1.3
        f = np.asarray(pl["facing"], float)

        def blocked(e):  # inside another object's footprint (e.g. a robot facing the machine)
            from .lowpoly import _half
            return any(np.all(np.abs(e[[0, 2]] - q["centre"]) < _half(q) + 0.2) for q in placements if q is not pl and q["kind"] != "rug")

        eye = pl.get("eye")  # hand-placed camera (modelled cockpit)
        if eye is not None:
            target = pl["target"]
        for direction in (() if eye is not None else (f, np.array([f[1], -f[0]]), np.array([-f[1], f[0]]), -f)):
            cand = np.array([p[0] + direction[0] * back, 1.6, p[2] + direction[1] * back])
            cand[0], cand[2] = np.clip(cand[0], -ha + 0.3, ha - 0.3), np.clip(cand[2], -hb + 0.3, hb - 0.3)
            if not blocked(cand) and np.linalg.norm((cand - target)[[0, 2]]) > 1.0:
                eye = cand
                break
        if eye is None or np.linalg.norm((eye - target)[[0, 2]]) < 0.5:
            eye = np.array([eye0[0] * 0.5, 1.6, eye0[2] * 0.5])
        zone_id = f"area-{n}"
        zones.append({"id": zone_id, "title": o["title"][:100], "environmentId": env_id, "parentZoneId": "overview",
                      "order": n, "calibration": "reviewed", "camera": _pose(eye, target, 55)})
        hotspots.append({"id": f"hotspot-{n}", "title": o["title"][:100], "description": o["description"],
                         "zoneId": zone_id, "position": [float(round(v, 4)) for v in p]})
        for k, (t, desc, q) in enumerate(pl.get("subs_world", []), start=1):
            hotspots.append({"id": f"hotspot-{n}-{k}", "title": t[:100], "description": desc[:2000],
                             "zoneId": zone_id, "position": [float(round(v, 4)) for v in q]})
        preview_boxes.append((n, o))
    return overview, zones, hotspots, preview_boxes


def _write_project(out_dir, env_id, title, model_file, sha, navigation, overview, zones, hotspots, author, license_):
    project = {
        "formatVersion": 1,
        "id": env_id,
        "title": title,
        "environmentId": env_id,
        "modelFile": model_file,
        "modelSha256": sha,
        "navigationMode": navigation,
        "overview": overview,
        "editor": {
            "schemaVersion": 1,
            "hierarchyVersion": 1,
            "environmentId": env_id,
            "modelUrl": model_file,
            "modelTransform": {"position": [0, 0, 0], "rotation": [0, 0, 0], "scale": [1, 1, 1]},
            "zones": zones,
            "hotspots": hotspots,
        },
        "attribution": {"author": author, "sourceUrl": "", "license": license_, "licenseUrl": ""},
    }
    (out_dir / "project.json").write_text(json.dumps(project, ensure_ascii=False, indent=2), encoding="utf-8")


def _check_and_export(out_dir, env_id, model_file, glb_path, export_to_studio, log):
    # Same rules Workplace Studio enforces (GlbFiles.cs / TrainingValidation.cs): never export a project it would reject.
    import sys
    sys.path.insert(0, str(ROOT / "tools"))
    from check_project import check
    check(out_dir)
    log("Workplace Studio uyumluluk kontrolü: geçti")

    studio_dir = None
    if export_to_studio:
        studio_dir = STUDIO_PROJECTS / env_id
        (studio_dir / "assets").mkdir(parents=True, exist_ok=True)
        (studio_dir / model_file).write_bytes(glb_path.read_bytes())
        (studio_dir / "project.json").write_text((out_dir / "project.json").read_text(encoding="utf-8"), encoding="utf-8")
        log(f"Workplace Studio proje klasörüne yazıldı: {studio_dir}")
    return studio_dir


def run_text(text: str, title: str = "", max_objects: int = 12, navigation: str = "spectator",
             export_to_studio: bool = True, log=print) -> dict:
    """Description -> low-poly training scene (no photo): Qwen plans the room, lowpoly models it."""
    from . import cockpit, lowpoly, textscene, vlm
    t0 = time.time()
    if cockpit.is_cockpit(text):  # a flight deck is modelled, not laid out from a plan
        log("Uçak kokpiti tanındı: modellenmiş kokpit kuruluyor...")
        groups, palette, room, placements, objects = cockpit.build(log)
        plan = {"title": "Uçak Kokpiti (AI)", "summary": "Yolcu uçağı kokpiti; her kontrolün ayrı hotspotu var."}
        return _finish_text(text, title, plan, groups, palette, room, placements, objects, navigation,
                            export_to_studio, log, t0)
    log(f"Sahne planı yazılıyor ({vlm.DEFAULT_MODEL}, Ollama yerel)...")
    plan = textscene.plan_scene(text, max_objects, log=log)
    objects, placements, palette, ha, hb, ceiling, theme = textscene.layout(plan, max_objects, log, text)
    log("Nesne adları ve eğitim metinleri Türkçeleştiriliyor...")
    objects = textscene.to_turkish_titles(objects)
    vlm.release()
    for p in placements:
        p["title"] = objects[p["i"]]["title"]
    log("Low-poly modeller kuruluyor...")
    groups = lowpoly.assemble(placements, palette, ha, hb, ceiling, palette.mats["wall"][0], theme, log)
    main = placements[0]["centre"]
    room = {"half": (ha, hb), "ceiling": ceiling, "camera": np.zeros(3),
            "overview": (textscene.overview_eye(ha, hb), [main[0], 0.9, main[1]], 65)}
    return _finish_text(text, title, plan, groups, palette, room, placements, objects, navigation,
                        export_to_studio, log, t0)


def _finish_text(text, title, plan, groups, palette, room, placements, objects, navigation, export_to_studio, log, t0):
    from . import lowpoly
    title = (title or plan.get("title") or "AI Eğitim Sahnesi").strip()[:100]
    env_id = f"ai-{_slug(title)}-{uuid.uuid4().hex[:6]}"
    out_dir = OUTPUT / env_id
    (out_dir / "assets").mkdir(parents=True, exist_ok=True)
    tmp_glb = out_dir / "assets" / "scene.tmp.glb"
    lowpoly.write_glb(groups, palette, str(tmp_glb), name=title)
    sha = _sha256(tmp_glb)
    model_file = f"assets/{sha}.glb"
    glb_path = out_dir / model_file
    tmp_glb.replace(glb_path)

    overview, zones, hotspots, _ = _lowpoly_zones(env_id, room, placements, objects)
    _write_project(out_dir, env_id, title, model_file, sha, navigation, overview, zones, hotspots,
                   "Yerel AI (Qwen2.5-VL sahne planı + low-poly modelleme)", "Eğitmenin metninden üretildi")
    (out_dir / "ai_report.json").write_text(json.dumps({
        "created": dt.datetime.now().isoformat(timespec="seconds"), "text": text, "plan": plan,
        "objects": objects, "seconds": round(time.time() - t0, 1)}, ensure_ascii=False, indent=2), encoding="utf-8")
    log(f"{len(hotspots)} hotspot: " + ", ".join(h["title"] for h in hotspots))
    studio_dir = _check_and_export(out_dir, env_id, model_file, glb_path, export_to_studio, log)
    log(f"Bitti ({time.time() - t0:.1f} sn).")
    return {"out_dir": out_dir, "glb": glb_path, "project": out_dir / "project.json", "studio_dir": studio_dir,
            "title": title, "summary": plan.get("summary", ""), "objects": objects, "hotspots": hotspots}


def run(photo_path: str, title: str = "", depth_kind: str = "indoor", use_ai_hotspots: bool = True,
        max_hotspots: int = 6, hfov: float | None = None, navigation: str = "spectator",
        export_to_studio: bool = True, log=print, context: str = "", style: str = "photo") -> dict:
    """style: "photo" = the photo itself on a depth mesh; "lowpoly" = a modelled low-poly room built from it."""
    t0 = time.time()
    image = ImageOps.exif_transpose(Image.open(photo_path)).convert("RGB")
    panorama = pano.is_panorama(image)
    fov = 80.0 if panorama else (hfov or horizontal_fov(Image.open(photo_path)))
    limit = 4096 if panorama else 2048
    if max(image.size) > limit:
        image.thumbnail((limit, limit), Image.LANCZOS)
    log(f"Fotoğraf: {image.width}x{image.height}, " + ("360° panorama" if panorama else f"yatay görüş açısı {fov:.1f}°"))

    if panorama:
        log(f"360° derinlik: {len(pano.VIEWS)} görünüm (Depth Anything V2, yerel GPU)...")
        mesh = pano.build_pano_mesh(image, depth_kind, log=log)
        depth = mesh.distance
    else:
        log("Derinlik tahmini (Depth Anything V2, yerel GPU)...")
        depth = estimate_depth(image, depth_kind)
        log("Mesh oluşturuluyor ve zemin hizalanıyor...")
        mesh = build_mesh(image, depth, fov)
    log(f"Derinlik aralığı: {depth.min():.2f} m - {depth.max():.2f} m")
    log(f"Mesh: {len(mesh.vertices):,} köşe, {len(mesh.faces):,} üçgen")

    from .depth import unload
    unload()  # the UI stays open between runs; do not hold the depth model on the GPU
    scene_title, summary, objects = "", "", []
    if use_ai_hotspots:
        from . import vlm
        if vlm.available():
            log(f"Hotspot önerileri ({vlm.DEFAULT_MODEL}, Ollama yerel)...")
            try:
                if panorama:
                    scene_title, summary, objects = pano.suggest_pano_hotspots(image, mesh, max_hotspots, log, context)
                else:
                    scene_title, summary, objects = vlm.suggest_hotspots(image, max_hotspots, context=context)
                from .lowpoly import classify
                for o in objects:  # categorise while the titles are still English
                    o["kind"] = classify(o.get("category", ""), o["title"], o["description"])
                    o["title_en"] = o["title"]
                log(f"{len(objects)} nesne bulundu: " + ", ".join(f"{o['title']} [{o['kind']}]" for o in objects))
                log("Metinler Türkçeleştiriliyor...")
                objects = vlm.to_turkish(objects)
                if style == "lowpoly":
                    from .lowpoly import TURKISH
                    for o in objects:
                        untranslated = o["title"] == o["title_en"]
                        o["title"] = TURKISH.get(o["kind"], "Cihaz" if untranslated and o["kind"] == "machine" else o["title"])
                seen_titles, unique = {}, []
                for o in objects:  # the same item is often found from two directions
                    key = o["title"].casefold()
                    seen_titles[key] = seen_titles.get(key, 0) + 1
                    if seen_titles[key] == 1:
                        unique.append(o)
                    elif style == "lowpoly":  # positions are already de-duplicated: a second lamp is a real lamp
                        o["title"] = f"{o['title']} {seen_titles[key]}"
                        unique.append(o)
                objects = unique
            except Exception as exc:  # the scene is still useful without hotspots
                log(f"Hotspot önerisi başarısız: {exc}")
            vlm.release()
        else:
            log("Ollama veya model hazır değil; hotspotlar atlandı.")

    user_title = (title or "").strip()
    title = (title or scene_title or "AI Fotoğraf Sahnesi").strip()[:100]
    env_id = f"ai-{_slug(title)}-{uuid.uuid4().hex[:6]}"
    out_dir = OUTPUT / env_id
    (out_dir / "assets").mkdir(parents=True, exist_ok=True)
    tmp_glb = out_dir / "assets" / "scene.tmp.glb"
    placements = None
    if style == "lowpoly":
        from . import cockpit, lowpoly
        if cockpit.is_cockpit(context, scene_title, title, *(o.get("title_en", "") for o in objects)):
            log("Uçak kokpiti tanındı: modellenmiş kokpit kuruluyor...")
            groups, palette, room, placements, objects = cockpit.build(log)
            if not user_title:  # Qwen's title is English ("Airplane Cockpit")
                title = "Uçak Kokpiti (AI)"
                env_id = f"ai-{_slug(title)}-{uuid.uuid4().hex[:6]}"
                old_dir, out_dir = out_dir, OUTPUT / env_id
                (out_dir / "assets").mkdir(parents=True, exist_ok=True)
                old_dir.joinpath("assets").rmdir()
                old_dir.rmdir()
                tmp_glb = out_dir / "assets" / "scene.tmp.glb"
            summary = ("Yolcu uçağı kokpiti: gösterge paneli, kumanda simitleri, orta konsol, üst panel ve pilot "
                       "koltukları; her kontrolün ayrı hotspotu var.")
        else:
            log("Low-poly sahne modelleniyor (oda ölçüsü + nesne modelleri)...")
            groups, palette, room, placements = lowpoly.build_scene(image, mesh, depth, objects, panorama, log)
            if room.get("theme") == "home" and not user_title:  # Qwen's title is English ("Modern Living Room")
                title = "Oturma Odası (AI)"
                env_id = f"ai-{_slug(title)}-{uuid.uuid4().hex[:6]}"
                old_dir, out_dir = out_dir, OUTPUT / env_id
                (out_dir / "assets").mkdir(parents=True, exist_ok=True)
                old_dir.joinpath("assets").rmdir()
                old_dir.rmdir()
                tmp_glb = out_dir / "assets" / "scene.tmp.glb"
        lowpoly.write_glb(groups, palette, str(tmp_glb), name=title)
    else:
        write_glb(mesh, str(tmp_glb), max_texture=limit, name=title)
    sha = _sha256(tmp_glb)
    model_file = f"assets/{sha}.glb"
    glb_path = out_dir / model_file
    tmp_glb.replace(glb_path)

    hotspots, preview_boxes = [], []
    if placements is not None:
        overview, zones, hotspots, preview_boxes = _lowpoly_zones(env_id, room, placements, objects)
    else:
        cam = mesh.camera_position()
        fwd = mesh.camera_forward()
        overview = _pose(cam, cam + fwd * 2.0, fov if fov < 100 else 70)
        zones = [{"id": "overview", "title": "Genel bakış", "environmentId": env_id, "order": 0,
                  "calibration": "reviewed", "camera": overview}]
        for i, o in enumerate(objects, start=1):
            if panorama:
                p, d = o["position"], o["distance"]
            else:
                p, d = _hotspot_position(mesh, depth, o["bbox"])
            # A photo-based scene only looks right from near where the photo was taken, so the area camera
            # stays close to that point (25 % of the way towards the object) and "zooms" with a narrower FOV.
            eye = cam + (p - cam) * 0.25
            eye[1] = cam[1]
            dist = float(np.linalg.norm(p - eye))
            zoom = float(np.clip(np.degrees(2 * np.arctan(0.9 / max(dist, 0.1))), 25, 60))
            zone_id = f"area-{i}"
            zones.append({"id": zone_id, "title": o["title"][:100], "environmentId": env_id, "parentZoneId": "overview",
                          "order": i, "calibration": "reviewed", "camera": _pose(eye, p, zoom)})
            hotspots.append({"id": f"hotspot-{i}", "title": o["title"][:100], "description": o["description"],
                             "zoneId": zone_id, "position": [float(round(v, 4)) for v in p]})
            preview_boxes.append((i, o))

    _write_project(out_dir, env_id, title, model_file, sha, navigation, overview, zones, hotspots,
                   "Yerel AI (Depth Anything V2 + Qwen2.5-VL)", "Eğitmenin kendi fotoğrafı")
    (out_dir / "ai_report.json").write_text(json.dumps({
        "created": dt.datetime.now().isoformat(timespec="seconds"), "photo": os.path.basename(photo_path),
        "summary": summary, "fov": fov, "depth_model": depth_kind, "panorama": panorama,
        "objects": [{k: (v.tolist() if isinstance(v, np.ndarray) else v) for k, v in o.items()} for o in objects],
        "seconds": round(time.time() - t0, 1)}, ensure_ascii=False, indent=2), encoding="utf-8")

    # Preview image with numbered boxes, useful for checking the AI's suggestions.
    preview = image.copy()
    draw = ImageDraw.Draw(preview)
    for i, o in preview_boxes:
        if panorama:  # mark the hotspot direction on the equirectangular photo
            local = np.linalg.inv(mesh.transform) @ np.append(o["position"], 1.0)
            mx, my = pano._dir_to_equirect(local[:3][None], image.width, image.height)
            r = max(4, image.width // 150)
            draw.ellipse([mx[0] - r, my[0] - r, mx[0] + r, my[0] + r], outline=(255, 200, 0), width=max(2, r // 3))
            draw.text((mx[0] + r + 2, my[0] - r), f"{i}. {o['title']}", fill=(255, 200, 0))
            continue
        if "bbox" not in o:  # modelled cockpit parts are not tied to a photo region
            continue
        x1, y1, x2, y2 = o["bbox"]
        draw.rectangle([x1, y1, x2, y2], outline=(255, 200, 0), width=max(2, image.width // 300))
        draw.text((x1 + 6, y1 + 4), f"{i}. {o['title']}", fill=(255, 200, 0))
    preview.save(out_dir / "hotspots_preview.jpg", quality=88)
    lo, hi = np.percentile(depth, [1, 99])
    dvis = (255 * (1 - np.clip((depth - lo) / max(1e-6, hi - lo), 0, 1))).astype(np.uint8)
    Image.fromarray(dvis).save(out_dir / "depth_preview.png")

    studio_dir = _check_and_export(out_dir, env_id, model_file, glb_path, export_to_studio, log)

    log(f"Bitti ({time.time() - t0:.1f} sn).")
    return {"out_dir": out_dir, "glb": glb_path, "project": out_dir / "project.json", "studio_dir": studio_dir,
            "title": title, "summary": summary, "objects": objects, "hotspots": hotspots,
            "preview": out_dir / "hotspots_preview.jpg", "depth_preview": out_dir / "depth_preview.png"}
