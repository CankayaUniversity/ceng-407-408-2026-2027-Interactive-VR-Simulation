"""Local web UI (127.0.0.1 only) for the photo -> 3D scene pipeline."""
import photo2scene  # noqa: F401  (sets offline/telemetry environment first)

import time
from pathlib import Path

import gradio as gr

from photo2scene import vlm
from photo2scene.pipeline import run
import paths


def generate(photo, title, outdoor, ai_hotspots, max_hotspots, walking, lowpoly, context, progress=gr.Progress()):
    if not photo:
        raise gr.Error("Önce bir fotoğraf yükleyin.")
    lines = []

    def log(msg):
        lines.append(msg)
        progress(min(0.95, len(lines) / 9), desc=msg)

    r = run(photo, title, "outdoor" if outdoor else "indoor", ai_hotspots, int(max_hotspots), None,
            "walking" if walking else "spectator", True, log, context=(context or "").strip(),
            style="lowpoly" if lowpoly else "photo")
    rows = [[h["id"], h["title"], h["description"], ", ".join(f"{v:.2f}" for v in h["position"])] for h in r["hotspots"]]
    info = (f"### {r['title']}\n{r['summary']}\n\n"
            f"**Workplace Studio'da açmak için:** Eğitim projesi aç → `{r['studio_dir'] / 'project.json'}`")
    return str(r["glb"]), str(r["preview"]), str(r["depth_preview"]), rows, info, "\n".join(lines)


FACTORY_EXAMPLE = ("Fabrika içinde ortada büyük bir CNC işleme makinesi, etrafında iki robot kol, operatör kontrol paneli "
                   "ve ekran, parça taşıyan konveyör bant. Duvarlarda palet rafları, iş tezgahı ve yangın tüpü, "
                   "yerde paletler ve güvenlik çiti.")


def generate_text(text, title, max_objects, walking, progress=gr.Progress()):
    from photo2scene.pipeline import run_text
    if not (text or "").strip():
        raise gr.Error("Önce ortamı anlatan bir metin yazın.")
    lines = []

    def log(msg):
        lines.append(msg)
        progress(min(0.95, len(lines) / 8), desc=msg)

    r = run_text(text, title, int(max_objects), "walking" if walking else "spectator", True, log)
    rows = [[h["id"], h["title"], h["description"], ", ".join(f"{v:.2f}" for v in h["position"])] for h in r["hotspots"]]
    info = (f"### {r['title']}\n{r['summary']}\n\n"
            f"**Workplace Studio'da:** Saved projects → {r['title']}  \n`{r['studio_dir'] / 'project.json'}`")
    return str(r["glb"]), rows, info, "\n".join(lines)


SAMPLE_DIR = Path(__file__).parent / "samples"
SAMPLES = [str(p) for p in sorted(SAMPLE_DIR.glob("*")) if p.suffix.lower() in (".jpg", ".jpeg", ".png")
           and not p.name.startswith("_")]
PRESETS = {
    "Ameliyathane": "modern hospital operating room with surgical table, ceiling surgical lights, anesthesia machine, "
                    "patient monitors, instrument trolley",
    "Uçak kokpiti eğitim odası": "flight training classroom with a cockpit procedure trainer, instrument panel mockup, "
                                 "pilot seats, whiteboard",
    "Fabrika atölyesi": "industrial workshop with a lathe machine, workbench with tools, control panel, "
                        "safety signs, fire extinguisher",
    "Kimya laboratuvarı": "chemistry laboratory with fume hood, lab benches, glassware, sink, safety shower",
    "Acil müdahale odası": "hospital emergency room with stretcher bed, defibrillator, oxygen tank, medicine cabinet",
}


def make_photo(preset, prompt, seed, progress=gr.Progress()):
    from photo2scene.imagegen import generate as gen
    progress(0.2, desc="Fotoğraf üretiliyor (SDXL-Turbo)...")
    image = gen(prompt.strip() or PRESETS[preset], seed=int(seed or 0))
    out_dir = paths.engine_dir("generated")
    out_dir.mkdir(parents=True, exist_ok=True)
    path = out_dir / f"uretilen_{int(time.time())}.jpg"
    image.save(path, quality=92)
    return str(path), "" if prompt.strip() else preset


with gr.Blocks(title="Fotoğraftan 3D Ortam") as demo:
    gr.Markdown("# Fotoğraftan 3D Eğitim Ortamı\nTamamen yerel: Depth Anything V2 (derinlik → mesh) + "
                f"Qwen2.5-VL / Ollama (hotspot önerisi). Ollama durumu: "
                f"**{'hazır' if vlm.available() else 'hazır değil'}**")
    with gr.Row():
        with gr.Column(scale=1):
            photo = gr.Image(type="filepath", label="Ortam fotoğrafı")
            with gr.Accordion("Fotoğrafın yoksa: metinden fotoğraf üret (SDXL-Turbo, yerel)", open=False):
                preset = gr.Dropdown(list(PRESETS), value="Ameliyathane", label="Hazır ortam")
                prompt = gr.Textbox(label="Kendi tarifin (İngilizce, boşsa hazır ortam)", lines=2)
                seed = gr.Number(value=7, precision=0, label="Tohum (farklı sonuç için değiştir)")
                make = gr.Button("Fotoğraf üret")
            if SAMPLES:
                gr.Examples(SAMPLES, inputs=photo, label="Örnek fotoğraflar")
            title = gr.Textbox(label="Ortam adı (boşsa AI önerir)")
            outdoor = gr.Checkbox(label="Dış mekan", value=False)
            ai = gr.Checkbox(label="AI hotspot önerisi (Qwen2.5-VL)", value=True)
            n = gr.Slider(1, 12, value=10, step=1, label="En fazla hotspot")
            lowpoly = gr.Checkbox(label="Low-poly modellenmiş sahne (önerilen)", value=True)
            context = gr.Textbox(label="Ortamın İngilizce tarifi (hotspot doğruluğu için, ör. hospital operating room)")
            walking = gr.Checkbox(label="Yürüyüş modunda aç", value=False)
            go = gr.Button("3D ortam oluştur", variant="primary")
        with gr.Column(scale=2):
            model = gr.Model3D(label="3D önizleme (GLB)", clear_color=[0.1, 0.1, 0.12, 1])
            info = gr.Markdown()
    with gr.Row():
        preview = gr.Image(label="AI hotspot kutuları")
        depthimg = gr.Image(label="Derinlik haritası")
    table = gr.Dataframe(headers=["id", "başlık", "açıklama", "konum (m)"], label="Hotspotlar", wrap=True)
    log = gr.Textbox(label="İşlem günlüğü", lines=8)
    gr.Markdown("---\n## Metinden 3D ortam (fotoğraf gerekmez)\nQwen ortamı planlar, low-poly modeller ve "
                "hotspotlar (makine ekranı, acil stop, robot tutucu gibi alt parçalar dahil) otomatik kurulur.")
    with gr.Row():
        with gr.Column(scale=1):
            text_in = gr.Textbox(label="Ortamı Türkçe veya İngilizce anlat", lines=5, value=FACTORY_EXAMPLE)
            text_title = gr.Textbox(label="Ortam adı (boşsa AI önerir)")
            text_n = gr.Slider(4, 16, value=12, step=1, label="En fazla nesne")
            text_walk = gr.Checkbox(label="Yürüyüş modunda aç", value=False)
            text_go = gr.Button("Metinden 3D ortam oluştur", variant="primary")
        with gr.Column(scale=2):
            text_model = gr.Model3D(label="3D önizleme (GLB)", clear_color=[0.1, 0.1, 0.12, 1])
            text_info = gr.Markdown()
    text_table = gr.Dataframe(headers=["id", "başlık", "açıklama", "konum (m)"], label="Hotspotlar", wrap=True)
    text_log = gr.Textbox(label="İşlem günlüğü", lines=6)
    text_go.click(generate_text, [text_in, text_title, text_n, text_walk], [text_model, text_table, text_info, text_log])
    go.click(generate, [photo, title, outdoor, ai, n, walking, lowpoly, context], [model, preview, depthimg, table, info, log])
    make.click(make_photo, [preset, prompt, seed], [photo, title])

if __name__ == "__main__":
    print(paths.describe())
    vlm.ensure_ollama()
    demo.queue().launch(server_name="127.0.0.1", server_port=7861, inbrowser=True, share=False)
