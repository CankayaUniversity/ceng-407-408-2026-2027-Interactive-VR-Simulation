# Fotoğraftan ve Metinden 3D Eğitim Ortamı (yerel AI modülü)

Eğitmenin **fotoğrafı**, **360° panoraması** veya **kısa bir metni** → Workplace Studio'da açılan,
hotspotlu 3D eğitim projesi (`project.json` + `assets/<sha256>.glb`). Her şey bu bilgisayarda çalışır;
modeller bir kez indirildikten sonra internet gerekmez, sunucular yalnızca `127.0.0.1` adresini dinler.

Hazırlayan: Mehmet Yiğit İnci (AI ekibi).

## Kurulum (bir kez)

1. Python 3.12 ile bu klasörde sanal ortam: `py -3.12 -m venv .venv`
2. PyTorch (CUDA 12.4): `.venv\Scripts\pip install torch torchvision --index-url https://download.pytorch.org/whl/cu124`
3. Diğer paketler: `.venv\Scripts\pip install -r requirements.txt`
4. [Ollama](https://ollama.com) Windows sürümünü `ollama\` klasörüne açın, sonra
   `set OLLAMA_MODELS=%CD%\models\ollama` ve `ollama\ollama.exe pull qwen2.5vl:3b`
5. Depth Anything V2 ve SDXL-Turbo ilk çalıştırmada `models\hf\` altına iner (internet bir kez gerekir).

`.venv`, `models`, `ollama` ve `output` klasörleri git'e girmez (yaklaşık 18 GB); çalışma alanı (workspace)
etkinken üretilen dosyalar ve modeller workspace klasörünün altında tutulur.

## Kullanım

- **Arayüz:** `Baslat_Fotograftan_3D.cmd` → tarayıcıda `http://127.0.0.1:7861`.
  Fotoğraf yükle → "3D ortam oluştur"; ya da alttaki "Metinden 3D ortam" bölümüne tarif yaz.
- **Komut satırı:**
  - Fotoğraf, low-poly: `.venv\Scripts\python.exe cli.py samples\ev_odasi_21.jpg --lowpoly`
  - Metin: `.venv\Scripts\python.exe cli.py --text "Fabrikada CNC makinesi, iki robot kol, konveyör"`
- **Studio'da açma:** proje `WORKPLACE_STUDIO_PROJECTS` (yoksa workspace altında `<workspace>\studio\Projects\<id>`,
  aksi halde `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\Projects\<id>`) klasörüne yazılır;
  Studio yeniden açılınca **Saved projects** listesinde görünür.
- **Kontrol:** `.venv\Scripts\python.exe tools\check_project.py <proje klasörü>` — Unity tarafındaki
  `GlbFiles.cs` ve `TrainingValidation.cs` kurallarının Python kopyası; geçmeyen proje dışa aktarılmaz.

## Hat

| Adım | Model / araç | Not |
|---|---|---|
| Derinlik | Depth Anything V2 Metric Indoor (transformers, GPU) | metre cinsinden; 360° için 18 görünüm |
| Nesneler | Qwen2.5-VL 3B (Ollama) | kutu + kategori + Türkçe eğitim metni |
| Metinden plan | Qwen2.5-VL 3B (Ollama), JSON şema | nesneler ve kaba yerleşim; koordinatları kural motoru hesaplar |
| Modelleme | `photo2scene/lowpoly.py`, `cockpit.py` | ~35 nesne türü için parametrik low-poly model; temalar: klinik, fabrika, kokpit, ev |
| Etkileşim | hotspot + kamera alanı her nesne için; alt parça hotspotları (acil stop, ekran, gaz kolu…) | |
| Çıktı | kendi GLB yazıcımız + `project.json` v1 | Studio kurallarıyla doğrulanır |
| Fotoğraf üretimi | SDXL-Turbo | fotoğrafı olmayan eğitmen için |

6 GB GPU için modeller sırayla yüklenip boşaltılır: önce derinlik, sonra Qwen.

## Sınırlar

- Animasyon yok; etkileşim hotspot ve kamera alanlarıyla.
- Tanınmayan nesne türü basit kutu olarak modellenir.
- Tek fotoğrafta ölçü tahminidir (±%20); oda bazen gerçekten büyük çıkar.
- Qwen 3B önerileri taslaktır; eğitmen Studio editöründe düzeltir.
