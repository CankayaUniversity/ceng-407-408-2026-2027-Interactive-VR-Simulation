"""A one-at-a-time job queue (the GPU runs one pipeline at a time) with replayable event logs for SSE."""
from __future__ import annotations

import json
import queue
import threading
import time
import traceback
import uuid
from pathlib import Path

from . import director

PROGRESS_MARKS = [
    ("Yönetmen", 0.04), ("Fotoğraf:", 0.08), ("360° derinlik", 0.12), ("Derinlik tahmini", 0.12),
    ("Mesh oluşturuluyor", 0.30), ("Derinlik aralığı", 0.36), ("Mesh:", 0.40), ("Hotspot önerileri", 0.44),
    ("nesne bulundu", 0.62), ("Türkçeleştiriliyor", 0.66), ("Low-poly sahne", 0.72), ("Uçak kokpiti", 0.72),
    ("uyumluluk", 0.88), ("proje klasörüne", 0.92), ("Hotspot metinleri", 0.95), ("Bitti", 0.97),
]
TAGS = [("Yönetmen", "YÖNETMEN"), ("erinlik", "DERİNLİK"), ("Mesh", "GEOMETRİ"), ("otspot", "NESNE"),
        ("nesne", "NESNE"), ("Türkçe", "DİL"), ("Low-poly", "MODEL"), ("kokpit", "MODEL"), ("oda", "MODEL"),
        ("uyumluluk", "DENETİM"), ("Studio", "STUDIO"), ("Bitti", "SON")]


def _tag(message: str) -> str:
    return next((tag for key, tag in TAGS if key in message), "ATÖLYE")


class Job:
    def __init__(self, photo: Path, request_text: str, options: dict):
        self.id = uuid.uuid4().hex[:12]
        self.photo = photo
        self.request_text = request_text
        self.options = options
        self.events: list[dict] = []
        self.done = False
        self.cond = threading.Condition()
        self.progress = 0.0

    def emit(self, kind: str, **data) -> None:
        with self.cond:
            self.events.append({"seq": len(self.events), "type": kind, "t": round(time.time(), 2), **data})
            self.cond.notify_all()

    def finish(self) -> None:
        with self.cond:
            self.done = True
            self.cond.notify_all()

    def stream(self, start: int = 0, heartbeat: float = 15.0):
        """Yield events from `start`, blocking until new ones arrive; ends after the job finishes."""
        index = start
        while True:
            with self.cond:
                if index >= len(self.events) and not self.done:
                    self.cond.wait(timeout=heartbeat)
                batch = self.events[index:]
                finished = self.done
            if batch:
                for event in batch:
                    yield event
                index += len(batch)
            elif finished:
                return
            else:
                yield None  # heartbeat


class JobQueue:
    def __init__(self):
        self.jobs: dict[str, Job] = {}
        self.pending: "queue.Queue[Job]" = queue.Queue()
        self.worker = threading.Thread(target=self._loop, name="pipeline-worker", daemon=True)
        self.worker.start()

    def submit(self, job: Job) -> Job:
        self.jobs[job.id] = job
        job.emit("queued", position=self.pending.qsize())
        self.pending.put(job)
        return job

    def _loop(self):
        while True:
            job = self.pending.get()
            try:
                run_job(job)
            except Exception as exc:
                traceback.print_exc()
                job.emit("error", message=str(exc) or type(exc).__name__)
            finally:
                job.finish()


def _bump(job: Job, message: str) -> None:
    mark = next((value for key, value in PROGRESS_MARKS if key in message), None)
    job.progress = max(job.progress, mark if mark is not None else min(0.96, job.progress + 0.02))
    job.emit("progress", value=round(job.progress, 3))


def _rewrite_hotspots(folder: Path, updates: dict[str, dict]) -> None:
    path = folder / "project.json"
    project = json.loads(path.read_text(encoding="utf-8"))
    titles = {}
    for h in project["editor"]["hotspots"]:
        if h["id"] in updates:
            h["title"] = updates[h["id"]]["title"]
            h["description"] = updates[h["id"]]["description"]
            titles[h.get("zoneId")] = h["title"]
    for z in project["editor"]["zones"]:  # area names follow their hotspot
        if z["id"] in titles:
            z["title"] = titles[z["id"]]
    path.write_text(json.dumps(project, ensure_ascii=False, indent=2), encoding="utf-8")


def run_atelier_job(job: Job) -> None:
    from . import atelier, revise

    job.emit("phase", phase="perception", mode="atelier")

    def log(tag: str, text: str) -> None:
        job.emit("log", tag=tag, text=text)

    def progress(value: float) -> None:
        job.progress = max(job.progress, value)
        job.emit("progress", value=round(job.progress, 3))

    progress(0.03)
    r = (revise if job.options.get("revise") else atelier).run(job, log, progress)
    env_id = r["env_id"]
    log("SON", f"Bitti: {r['minutes']} dk, {r['turns']} adım. Studio'da: {r['title']}")
    job.progress = 1.0
    job.emit("progress", value=1.0)
    job.emit("result", env_id=env_id, title=r["title"], summary=r["summary"], studio_dir=r["studio_dir"],
             project_url=f"/api/projects/{env_id}/project.json", model_url=f"/api/projects/{env_id}/model",
             depth_url=f"/api/projects/{env_id}/file/stage_1.jpg", preview_url=f"/api/projects/{env_id}/file/stage_7.jpg",
             mode="atelier", job_dir=r.get("job_dir", ""), dropped=r.get("dropped", []))
    job.emit("phase", phase="built")


def run_job(job: Job) -> None:
    if job.options.get("mode") == "atelier":  # no local models needed: skip the heavy imports
        return run_atelier_job(job)
    import sys
    from photo2scene.pipeline import ROOT, run

    opts = job.options
    job.emit("phase", phase="perception")
    use_ai = opts.get("use_ai", True) and director.available()
    plan = director.local_plan(job.request_text, opts.get("title", ""))
    ai = director.status()
    name = director.PROVIDERS.get(ai["provider"], "AI").split()[-1]
    if use_ai:
        job.emit("log", tag="YÖNETMEN", text=f"Yönetmen ({name} · {ai['model']}) fotoğrafı ve isteğini okuyor...")
        _bump(job, "Yönetmen")
        try:
            plan = {**director.analyse(str(job.photo), job.request_text), "source": ai["provider"], "model": ai["model"]}
        except Exception as exc:
            job.emit("log", tag="YÖNETMEN", text=f"{name} yanıt veremedi, yerel anlatıma geçildi ({type(exc).__name__}: {str(exc)[:120]}).")
            use_ai = False
    job.emit("analysis", **plan)
    job.emit("voice", stage="perception", text=plan["voices"]["perception"], source=plan["source"])

    title = (opts.get("title") or plan.get("title_tr") or "").strip()
    context = plan.get("context_en", "")
    if plan.get("focus_objects_en"):
        context = (context + ". Important objects: " + ", ".join(plan["focus_objects_en"])).strip(". ")
    if not context and job.request_text.strip():
        context = job.request_text.strip()[:300]
    outdoor = opts.get("outdoor") if opts.get("outdoor") is not None else plan.get("outdoor", False)

    def log(message: str) -> None:
        job.emit("log", tag=_tag(message), text=message)
        _bump(job, message)

    result = run(str(job.photo), title, "outdoor" if outdoor else "indoor", True, int(opts.get("max_hotspots", 8)),
                 None, "walking" if opts.get("walking") else "spectator", True, log, context=context, style="lowpoly")

    if use_ai and result["hotspots"]:
        log(f"Yönetmen hotspot metinlerini {name} ile eğitim notuna çeviriyor...")
        try:
            updates = director.polish_hotspots(result["title"], plan.get("summary_tr") or result["summary"],
                                               job.request_text, result["hotspots"])
            if updates:
                _rewrite_hotspots(result["out_dir"], updates)
                sys.path.insert(0, str(ROOT / "tools"))
                from check_project import check
                check(result["out_dir"])
                if result["studio_dir"]:
                    (result["studio_dir"] / "project.json").write_text(
                        (result["out_dir"] / "project.json").read_text(encoding="utf-8"), encoding="utf-8")
                job.emit("log", tag="YÖNETMEN", text=f"{len(updates)} hotspot metni yenilendi ve tekrar denetlendi.")
        except Exception as exc:
            job.emit("log", tag="YÖNETMEN", text=f"Hotspot metinleri olduğu gibi bırakıldı ({type(exc).__name__}).")

    env_id = result["out_dir"].name
    job.progress = 1.0
    job.emit("progress", value=1.0)
    job.emit("result", env_id=env_id, title=result["title"],
             summary=plan.get("summary_tr") or result["summary"],
             studio_dir=str(result["studio_dir"]) if result["studio_dir"] else "",
             project_url=f"/api/projects/{env_id}/project.json", model_url=f"/api/projects/{env_id}/model",
             depth_url=f"/api/projects/{env_id}/file/depth_preview.png",
             preview_url=f"/api/projects/{env_id}/file/hotspots_preview.jpg")
    job.emit("phase", phase="built")
