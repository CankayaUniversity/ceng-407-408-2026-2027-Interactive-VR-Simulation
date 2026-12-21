"""Sahne Atölyesi: local web app (127.0.0.1 only) for the photo -> 3D training scene pipeline.

Run from the ai-scene-generator folder:  .venv\\Scripts\\python.exe -m web.server
"""
from __future__ import annotations

import asyncio
import json
import os
import re
import struct
import sys
import threading
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import paths  # noqa: E402
import photo2scene  # noqa: E402,F401  (sets offline/telemetry environment first)
from fastapi import FastAPI, File, Form, HTTPException, Request, UploadFile  # noqa: E402
from fastapi.responses import FileResponse, JSONResponse, StreamingResponse  # noqa: E402
from fastapi.staticfiles import StaticFiles  # noqa: E402

from . import atelier, director, keystore  # noqa: E402
from .credentials import load_local_env  # noqa: E402
from .jobs import Job, JobQueue  # noqa: E402

load_local_env()
STATIC = Path(__file__).resolve().parent / "static"
ENV_ID = re.compile(r"^[a-z0-9][a-z0-9-]{0,99}$")
FILES = {"depth_preview.png", "hotspots_preview.jpg", "thumb.jpg"} | {f"stage_{n}.jpg" for n in range(1, 8)}
MAX_UPLOAD = 30 * 1024 * 1024

app = FastAPI(title="Sahne Atölyesi", docs_url=None, redoc_url=None, openapi_url=None)
app.mount("/static", StaticFiles(directory=STATIC), name="static")
queue = JobQueue()
threading.Thread(target=director.probe, daemon=True).start()
threading.Thread(target=atelier.probe, daemon=True).start()


LOCAL_HOSTS = {"127.0.0.1", "localhost", "[::1]"}


def _host_only(value: str) -> str:
    value = value.strip().lower()
    if value.startswith("["):
        return value.split("]")[0] + "]"
    return value.split(":")[0]


@app.middleware("http")
async def only_this_computer(request: Request, call_next):
    # The studio is personal: it answers only to this machine. The Host check stops DNS-rebinding pages,
    # the Origin check stops other websites open in the same browser from posting jobs or keys here.
    client = request.client.host if request.client else ""
    if client not in ("127.0.0.1", "::1") or _host_only(request.headers.get("host", "")) not in LOCAL_HOSTS:
        return JSONResponse({"error": "Bu stüdyo yalnızca bu bilgisayardan kullanılabilir."}, status_code=403)
    origin = request.headers.get("origin")
    if request.method not in ("GET", "HEAD") and origin:
        from urllib.parse import urlsplit
        if (urlsplit(origin).hostname or "") not in {"127.0.0.1", "localhost", "::1"}:
            return JSONResponse({"error": "Başka bir siteden gelen istek reddedildi."}, status_code=403)
    return await call_next(request)


@app.middleware("http")
async def no_cache_api(request: Request, call_next):
    response = await call_next(request)
    if request.url.path.startswith("/api/"):
        response.headers["Cache-Control"] = "no-store"
    response.headers["X-Content-Type-Options"] = "nosniff"
    return response


@app.get("/")
def index():
    return FileResponse(STATIC / "index.html")


def _ollama_ready() -> bool:
    try:
        from photo2scene import vlm
        return bool(vlm.available())
    except Exception:
        return False


@app.get("/api/health")
def health():
    ai = director.status()
    return {"ai": ai["status"], "provider": ai["provider"], "model": ai["model"] if ai["status"] == "ready" else "",
            "localVision": _ollama_ready(), "queue": queue.pending.qsize(), "atelier": atelier.status(),
            "outputDir": str(paths.engine_dir("scenes"))}


@app.post("/api/atelier/probe")
async def atelier_probe():
    return await asyncio.to_thread(atelier.probe)


@app.get("/api/atelier/{job_id}/stages/{n}.jpg")
def atelier_stage(job_id: str, n: int):
    if not re.fullmatch(r"[0-9a-f]{12}", job_id) or not 1 <= n <= 7:
        raise HTTPException(404)
    path = paths.engine_dir("jobs") / job_id / "stages" / f"{n}.jpg"
    if not path.is_file():
        raise HTTPException(404)
    return FileResponse(path, media_type="image/jpeg")


# ------------------------------------------------------------------ settings: provider choice and the user's own keys
KEY_SHAPE = {
    "gemini": re.compile(r"^[A-Za-z0-9_\-.]{30,200}$"),
    "claude": re.compile(r"^sk-ant-[A-Za-z0-9_\-]{20,200}$"),
}
KEY_HELP = {"gemini": "Bu bir Gemini API anahtarına benzemiyor (genelde AIza ile başlar).",
            "claude": "Bu bir Claude API anahtarına benzemiyor (sk-ant- ile başlamalı)."}
REJECT = {"invalid-key": "{name} bu anahtarı kabul etmedi.", "no-network": "{name} sunucusuna ulaşılamadı; internet bağlantısını kontrol et.",
          "no-permission": "Anahtarın bu işlem için yetkisi yok.", "quota": "{name} kota sınırı: biraz sonra yeniden dene."}


def _provider(value) -> str:
    value = str(value or "")
    if value not in director.PROVIDERS:
        raise HTTPException(400, "Bilinmeyen sağlayıcı.")
    return value


def _settings_view() -> dict:
    ai = director.status()
    keys = {}
    for name, label in director.PROVIDERS.items():
        saved = keystore.load(name)
        keys[name] = {"label": label, "hasKey": bool(saved), "keyHint": keystore.hint(saved)}
    return {"provider": ai["provider"], "model": ai["model"], "status": ai["status"],
            "reason": "" if ai["status"] == "ready" else ai["detail"], "source": ai.get("source", "none"),
            "fallback": ai.get("fallback", ""), "keys": keys,
            "geminiModels": [{"id": k, "label": v} for k, v in director.GEMINI_MODELS.items()],
            "claudeModel": director.CLAUDE_MODEL,
            "storedAt": "Windows kullanıcı hesabına şifreli (DPAPI), proje klasörünün dışında"}


@app.get("/api/settings")
def get_settings():
    return _settings_view()


@app.post("/api/settings/choice")
async def set_choice(request: Request):
    body = await request.json()
    changes = {"provider": _provider(body.get("provider"))}
    if body.get("geminiModel"):
        if body["geminiModel"] not in director.GEMINI_MODELS:
            raise HTTPException(400, "Bilinmeyen Gemini modeli.")
        changes["gemini_model"] = body["geminiModel"]
    keystore.save_prefs(**changes)
    await asyncio.to_thread(director.probe)
    return _settings_view()


@app.post("/api/settings/key")
async def set_key(request: Request):
    body = await request.json()
    provider = _provider(body.get("provider"))
    key = str(body.get("key", "")).strip()
    if not KEY_SHAPE[provider].match(key):
        raise HTTPException(400, KEY_HELP[provider])
    reason = await asyncio.to_thread(director.check_key, provider, key)
    if reason:
        name = director.PROVIDERS[provider].split()[-1]
        raise HTTPException(400, REJECT.get(reason, "Anahtar denenemedi ({reason}).").format(name=name, reason=reason))
    keystore.save(provider, key)
    keystore.save_prefs(provider=provider)  # a freshly added key becomes the active director
    await asyncio.to_thread(director.probe)
    return _settings_view()


@app.delete("/api/settings/key")
async def delete_key(provider: str):
    keystore.delete(_provider(provider))
    await asyncio.to_thread(director.probe)
    return _settings_view()


def _scene_folders():
    new = paths.engine_dir("scenes")
    yield new
    old = ROOT / "output"
    if os.path.normcase(os.path.abspath(old)) != os.path.normcase(os.path.abspath(new)):
        yield old


def _project_dir(env_id: str) -> Path:
    if not ENV_ID.match(env_id):
        raise HTTPException(404)
    for root in _scene_folders():
        folder = root / env_id
        if (folder / "project.json").is_file():
            return folder
    raise HTTPException(404)


_glb_cache: dict[str, tuple[float, int]] = {}


def _node_count(glb: Path) -> int:
    key, mtime = str(glb), glb.stat().st_mtime
    if key in _glb_cache and _glb_cache[key][0] == mtime:
        return _glb_cache[key][1]
    with glb.open("rb") as f:
        head = f.read(20)
        length = struct.unpack("<I", head[12:16])[0]
        count = len(json.loads(f.read(length)).get("nodes", []))
    _glb_cache[key] = (mtime, count)
    return count


@app.get("/api/library")
def library():
    items = []
    seen_ids = set()
    for root in _scene_folders():
        if not root.is_dir():
            continue
        for folder in root.iterdir():
            project_file = folder / "project.json"
            if not folder.is_dir() or not ENV_ID.match(folder.name) or not project_file.is_file():
                continue
            if folder.name in seen_ids:
                continue
            seen_ids.add(folder.name)
            try:
                project = json.loads(project_file.read_text(encoding="utf-8"))
                glb = folder / project["modelFile"]
                nodes = _node_count(glb)
            except Exception:
                continue
            if nodes < 3:  # photo-on-depth-mesh scenes have one node; they do not stage well
                continue
            medium = "medium-poly" in folder.name
            thumb = next((n for n in ("thumb.jpg", "hotspots_preview.jpg") if (folder / n).is_file()), "")
            items.append({
                "id": folder.name, "title": project["title"], "kind": "medium-poly" if medium else "low-poly",
                "hotspots": len(project["editor"]["hotspots"]), "zones": len(project["editor"]["zones"]),
                "nodes": nodes, "mb": round(glb.stat().st_size / 1e6, 1), "modified": project_file.stat().st_mtime,
                "thumb": f"/api/projects/{folder.name}/file/{thumb}" if thumb else "",
            })
    items.sort(key=lambda i: (i["kind"] != "medium-poly", -i["modified"]))
    seen, unique = set(), []
    for item in items:  # repeated experiments share a title: show only the newest of each
        key = item["title"].casefold()
        if key not in seen:
            seen.add(key)
            unique.append(item)
    return unique[:12]


@app.get("/api/projects/{env_id}/project.json")
def project_json(env_id: str):
    return FileResponse(_project_dir(env_id) / "project.json", media_type="application/json")


@app.get("/api/projects/{env_id}/model")
def project_model(env_id: str):
    folder = _project_dir(env_id)
    project = json.loads((folder / "project.json").read_text(encoding="utf-8"))
    glb = (folder / project["modelFile"]).resolve()
    if folder.resolve() not in glb.parents or not glb.is_file():
        raise HTTPException(404)
    return FileResponse(glb, media_type="model/gltf-binary", filename=f"{env_id}.glb")


@app.get("/api/projects/{env_id}/file/{name}")
def project_file(env_id: str, name: str):
    if name not in FILES:
        raise HTTPException(404)
    path = _project_dir(env_id) / name
    if not path.is_file():
        raise HTTPException(404)
    return FileResponse(path)


SAMPLES = ROOT / "samples"
SAMPLE_NAME = re.compile(r"^[A-Za-z0-9_.-]{1,80}\.(jpg|jpeg|png|webp)$")


def _samples() -> list[Path]:
    if not SAMPLES.is_dir():
        return []
    return sorted(p for p in SAMPLES.iterdir() if p.is_file() and SAMPLE_NAME.match(p.name)
                  and not p.name.startswith(("_", "uretilen_")))


@app.get("/api/samples")
def samples():
    return [{"name": p.name, "url": f"/api/samples/{p.name}"} for p in _samples()]


@app.get("/api/samples/{name}")
def sample(name: str):
    match = next((p for p in _samples() if p.name == name), None)
    if match is None:
        raise HTTPException(404)
    return FileResponse(match)


@app.post("/api/jobs")
async def create_job(photo: UploadFile = File(...), request_text: str = Form(""), title: str = Form(""),
                     outdoor: str = Form("auto"), max_hotspots: int = Form(8), walking: bool = Form(False),
                     use_ai: bool = Form(True), mode: str = Form("fast")):
    if mode not in ("fast", "atelier"):
        raise HTTPException(400, "Bilinmeyen üretim modu.")
    if mode == "atelier" and atelier.status().get("state") != "ready":
        raise HTTPException(409, "Atölye modu hazır değil: Claude Code oturumu açık olmalı (terminalde `claude` → /login).")
    suffix = Path(photo.filename or "").suffix.lower()
    if suffix not in (".jpg", ".jpeg", ".png", ".webp"):
        raise HTTPException(415, "Yalnızca JPG, PNG veya WEBP fotoğraf yükleyin.")
    data = await photo.read()
    if len(data) > MAX_UPLOAD:
        raise HTTPException(413, "Fotoğraf 30 MB'tan büyük olamaz.")
    uploads = paths.engine_dir("uploads")
    uploads.mkdir(parents=True, exist_ok=True)
    path = uploads / f"{int(time.time())}_{abs(hash(data)) % 10**8}{suffix}"
    path.write_bytes(data)
    try:  # reject files that are not really images before they reach the GPU
        from PIL import Image
        with Image.open(path) as image:
            image.verify()
    except Exception:
        path.unlink(missing_ok=True)
        raise HTTPException(415, "Dosya okunabilir bir fotoğraf değil.")
    options = {"title": title.strip()[:60], "max_hotspots": max(1, min(12, max_hotspots)), "walking": walking,
               "use_ai": use_ai, "mode": mode, "outdoor": None if outdoor == "auto" else outdoor == "true"}
    job = queue.submit(Job(path, request_text.strip()[:1200], options))
    return {"jobId": job.id}


@app.get("/api/jobs/{job_id}/events")
def job_events(job_id: str, request: Request):
    job = queue.jobs.get(job_id)
    if job is None:
        raise HTTPException(404)
    try:
        start = int(request.headers.get("last-event-id", "-1")) + 1
    except ValueError:
        start = 0

    def stream():
        yield "retry: 2000\n\n"
        for event in job.stream(start):
            if event is None:
                yield ": keep-alive\n\n"
                continue
            yield f"id: {event['seq']}\ndata: {json.dumps(event, ensure_ascii=False)}\n\n"
        yield "event: end\ndata: {}\n\n"

    return StreamingResponse(stream(), media_type="text/event-stream",
                             headers={"Cache-Control": "no-store", "X-Accel-Buffering": "no"})


@app.exception_handler(HTTPException)
async def http_error(_request: Request, exc: HTTPException):
    return JSONResponse({"error": exc.detail or "Bulunamadı"}, status_code=exc.status_code)


if __name__ == "__main__":
    import uvicorn
    from photo2scene.vlm import ensure_ollama
    print(paths.describe())
    ensure_ollama()
    print("Sahne Atölyesi: http://127.0.0.1:7862")
    uvicorn.run(app, host="127.0.0.1", port=7862, log_level="warning")
