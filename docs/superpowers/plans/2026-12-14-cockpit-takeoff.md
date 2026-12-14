# Pist 27 · Kokpitte kalkış eğitimi ve sınavı — Uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pist 27 kokpitinde öğrenci 12 adımlık kalkış öncesi listeyi gerçek kumandalara tıklayarak yapar, 55 knot'ta lövyeyi çeker, uçak kalkıp yaklaşık bir dakika uçar ve sonuç kartı süreyi ve hataları gösterir. Aynı akış yardımsız bir sınav olarak da çalışır.

**Architecture:** Kurallar Core'da ve .NET'te test edilir: kokpit yeni bir cihaz türüdür (`cockpit`), sırayı `EquipmentSession` uygular, hataları `CockpitPracticeGuide` sayar, kalkış koşusu ve rota saf bir fonksiyondur (`TakeoffRoute`), kokpit adlardan tanınır (`CockpitRecognition`). Runtime'da `CockpitRig` sahnedeki düğümleri bağlar (kumanda hareketleri, ibreler, tıklama), `CockpitFlight` uçağı ve dünyayı yönetir, `CockpitLesson` bir dersi yürütür, `DesktopCockpitLesson.cs` (DesktopBootstrap'in kısmi dosyası) kartları kurar. Model tarafında pişirme işaretli parçaları ayrı bırakır; Pist 27 Claude'suz yeniden pişirilip v2 olarak kütüphaneye girer.

**Tech Stack:** Unity 6000.6.7f1, URP 17.6, UI Toolkit (arayüz C#'ta kurulur), glTFast 6.19, Input System 1.20. Core: C# 9 (`LangVersion 9.0`, `TreatWarningsAsErrors`), `desktop-tests` koşucusu (`Test("…", () => { Check(…); })`). Unity testleri NUnit `[UnityTest]`, play mode, arayüz `InputGateTestWindow` içinde. Motor: Python (ai3d'nin `.venv`'i), Blender 5.2, `unittest`.

**Spec:** `docs/superpowers/specs/2026-12-13-cockpit-takeoff-training-design.md` (onaylandı 2026-12-14). Her görev spec'in bir bölümüne dayanır; uygulayıcı ikisini birlikte okur. Spec'in "Kurucuya bırakılanlar" bölümündeki kararlar bu planda verildi (hareket tablosu, göz yeri, ölçekler, ses, zemin, İngilizce metinler, adlar).

## Global Constraints

- **Yer ve git:**
  - Her şey worktree'de: `E:\Ders\Bitirme\ivs-takeoff`, dal `feature/cockpit-takeoff` (88cf588 + spec d692650). Komutlar bu klasörün kökünden koşar.
  - `E:\Ders\Bitirme\interactive-vr-simulation` klasörüne dokunulmaz; orada başka bir oturum `feature/scene-screen` üzerinde.
  - Push ve merge yok. Stash yok; dal değiştirme ve reset yok.
  - Commit mesajları sade İngilizce cümleler. `Co-Authored-By` ya da "Generated with Claude Code" satırı yok.
  - Yalnız görevin dosyaları stage edilir: `git add -- <yollar>`. Bunlar asla: `Assets/UniversalRenderPipelineGlobalSettings.asset`, `Assets/_Project/Desktop/Resources/ClearPlasticVariant.mat`, `Assets/_Project/Desktop/Resources/DesktopPipeline.asset`, `Assets/_Project/Settings/URP_Settings.asset`, `ProjectSettings/*.asset`.
  - Yeni `.cs` dosyalarının `.meta` dosyalarını Unity üretir; aynı görevde commit edilirler.
- **Unity:** aynı proje klasöründe iki Unity asla açık olmaz (testler sırayla). Build'den önce bu build'in Studio'su kapalıdır. Unity testleri 10–30 dakika sürer: arka planda koşturulur.
- **Mimari:**
  - Core'da `UnityEngine` yok.
  - `EquipmentAction`'a değerler yalnız sona eklenir.
  - `EquipmentSession.Kinds`'e `cockpit` eklenmez: kokpit `project.json`'da yer almaz, cihaz yalnız bellekte durur. Studio `project.json` yazmaz.
  - Proje ortak: Piko dahil gereken dosya değişebilir, kimseden izin beklenmez (kullanıcı, 2026-12-14). Piko'ya dokunan değişiklikler son raporda ayrıca yazılır.
  - Dil seçimi yalnız Settings penceresindedir; simülasyon ve ders ekranında dil öğesi yoktur (kullanıcı, 2026-12-14: simülasyon boyunca tepede görünmesin).
- **Motor:**
  - Değişiklikler yalnız `ai-scene-generator/` altında. Canlı motor `E:\Ders\Bitirme\ai3d` değişmez (kopyalamak kullanıcının onayına bağlı).
  - Atelier iş klasörü `E:\Ders\Bitirme\ai3d\output\_atelier\f237c1cb559b\` yalnız okunur. Claude çalışmaz.
  - Python: `E:\Ders\Bitirme\ai3d\.venv\Scripts\python.exe`. Blender: `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe` (`SAHNE_BLENDER` ile değişir).
- **Kamera:** near 0,02 m, far 200 m, bakış ±85°. Ders boyunca far 15 000 m; ders bitince 200 m.
- **Kaçınılacaklar (spec):** oyun gibi arayüz yok (büyük ok, yanıp sönme, puan sayacı); kart paneli ve camı kapatmaz; uçuşta zemin kenarı görünmez; ders boyunca ortalama kare ≤ 16,7 ms; başka sahneler değişmez; kumandanın sabit parçası oynamaz.
- **Metin:** Türkçe metinler spec'teki gibi; İngilizceler Görev 4'teki tablodaki gibi, aynen. Studio'nun kendi yazıları İngilizce kalır: hap, "Training"/"Exam" menü başlıkları, Settings başlıkları ("Language" dahil).
- **Renkler (Studio'nun):** amber `#f2a93b`, amber üstündeki yazı `#17130c`, ink `#ece7dc`, muted `#9b958a`, dim `#858075`, kart zemini `rgba(17,16,14,.94)`, ipucu rengi `rgb(150,228,206)`.
- **Komutlar (worktree kökünden):**
  - Core: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .` → son satır `Desktop core: N passed, 0 failed.`
  - Unity: `powershell -ExecutionPolicy Bypass -File desktop-tools/Test-Unity.ps1 [-Filter '<regex>']` → rapor `Builds/DesktopTests/editmode-results.xml` (başarısız satır numaraları yalnız orada).
  - Motor: `ai-scene-generator` klasöründen `E:\Ders\Bitirme\ai3d\.venv\Scripts\python.exe -m unittest discover -s tests -v`.
  - Build: `powershell -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1` → `Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe`.
  - Tur: `powershell -ExecutionPolicy Bypass -File desktop-tools/Run-HudTour.ps1 -Name <ad> -Only cockpit`. Turdan önce kullanıcıya bir Studio penceresinin birkaç dakika açılacağı söylenir.
  - Studio ve kopyalama betikleri `explorer.exe` üzerinden açılır (MSIX yönlendirmesi).
- **Test adları:** yeni Unity testlerinin adı `Cockpit` ile başlar (`-Filter 'Cockpit'` hepsini seçer); oturma testleri `DesktopNavigationTests` içindedir.

## Review Focus

Spec'in ima ettiği ama tek bir görevin testinin kendiliğinden yakalamayacağı beş durum. Her birinin testi sahibi olan göreve eklendi.

1. **Ders ya da uçuş sürerken sahneden çıkmak** (Home, başka sahne): düğümler eski yerine, far 200 m'ye, sis eski haline döner; zemin silinir, sesler durur. Sahne yeniden açılınca kart yine çıkar. → Görev 12, `CockpitLeavingMidFlightRestoresEverything`.
2. **Dil ayarı:** `pikoLanguage` "tr" iken kart, menü ve ders Türkçe; "en" iken İngilizce. → Görev 11, `CockpitTextsFollowTheLanguage`.
3. **Art arda tıklamak, koşuda ve uçuşta tıklamak:** kumanda daha hareket ederken aynı kumandaya gelen ikinci tıklama yok sayılır (adım atlanmaz, hata sayılmaz; park freni ve lövyede de); koşuda yapılmış bir kumandaya tıklamak "zaten yapıldı" olur; uçuşta tıklamalar yok sayılır. → Görev 3, 11 ve 12.
4. **Küçük pencere** (1200×700 test penceresi): ders kartı sahnenin içinde kalır, Piko'yla ve halkalı kumandayla çakışmaz. → Görev 11, `CockpitTrainingWalksTheChecklist`.
5. **Esc, H, sağ tuş ve WASD:** Esc dersi bitirmez; H derste Points ayarını değiştirmez; sağ tuş bırakılınca imleç serbest kalır; oturuyken yürüme tuşları kamerayı oynatmaz. → Görev 8 ve Görev 11.

Görev 16 (kadran yüzleri) için:

6. **Blender'ın ad eki:** gerçek modelde düğüm adları `.001` gibi bir ek taşıyabilir. Gösterge adı, `_face`/`_card`'dan önceki kısımdır ve sondaki `.NNN` eki yok sayılır. → Görev 16: fikstürün hız yüzü `Airspeed_face.001` adını taşır, `CockpitDialFacesAreDrawnSharp` onu bulur.
7. **Yüzün yönü:** modelin UV'si aynalı ya da dönük olursa 55 kt'taki ibre 55'in yanında durmaz. → Görev 16 Step 7: `cockpit-03b-airspeed`'de ibre 50 ile 60 arasında; başlangıçta yön kartının tepesinde W.
8. **Panel ışıkları:** Görev 15'in karartması yalnız `Emit*` malzemelerine dokunur; kadran yüzleri karartılmaz ve parlamaz. → Görev 16 Step 7: master'dan önce ve sonra yüzler aynı.

---

## Dosya haritası

| Dosya | Görev | Sorumluluk |
|---|---|---|
| `ai-scene-generator/blender/bake_parts.py` (yeni) | 1 | Ad sonuna göre parça rolü (bpy'siz) |
| `ai-scene-generator/blender/bake.py` | 1 | İşaretli parçaları ayrı bırakma |
| `ai-scene-generator/blender/glb_tree.py` (yeni) | 1 | GLB düğüm ağacını okuyan saf Python aracı |
| `ai-scene-generator/web/atelier_brief.md` | 1 | Ad sözleşmesi paragrafı |
| `ai-scene-generator/tests/bake_fixture.py`, `tests/test_bake_parts.py` (yeni) | 1 | Pişirme testleri |
| `ai-scene-generator/blender/rename_objects.py` (yeni) | 2 | Blend'de nesne adı değiştirme |
| `ai-scene-generator/tools/rebake_atelier.py`, `tests/test_rebake.py` (yeni) | 2 | Claude'suz yeniden pişirme, yeni sürüm projesi |
| `Desktop/Core/EquipmentSession.cs` | 3 | Kokpit eylemleri, durum alanları, sıra kuralı |
| `Desktop/Core/CockpitChecklist.cs` (yeni) | 3 | Adımlar, kumandalar, poz |
| `Desktop/Core/CockpitText.cs`, `CockpitPracticeGuide.cs` (yeni) | 4 | İki dilli metinler, rehber |
| `Desktop/Core/EquipmentPracticeGuide.cs` | 4 | Üç küçük kanca, `cockpit` rehberi |
| `Desktop/Core/TakeoffRoute.cs`, `CockpitDials.cs` (yeni) | 5 | Koşu ve rota, ibre açıları |
| `Desktop/Core/CockpitRecognition.cs` (yeni) | 6 | Tanıma kuralı |
| `desktop-tests/CockpitCoreTests.cs` (yeni), `desktop-tests/Program.cs` | 3–6 | Core testleri |
| `Desktop/Runtime/Studio/SettingsWindow.cs` | 7 | Language bölümü |
| `Desktop/Runtime/DesktopNavigation.cs` | 8 | Oturma modu |
| `Desktop/Runtime/CockpitRig.cs`, `CockpitControls.cs`, `CockpitGauges.cs` (yeni) | 9 | Bağlayıcı, kumanda hareketleri, göstergeler |
| `Desktop/Runtime/LocalSceneLoader.cs` | 9 | Yüklemede kokpiti tanıma |
| `Desktop/Runtime/CockpitFlight.cs` (yeni) | 10 | Uçak düğümü, rota, dünya |
| `Desktop/Runtime/CockpitLesson.cs`, `DesktopCockpitLesson.cs` (yeni) | 11–12 | Ders oturumu, kartlar |
| `Desktop/Runtime/DesktopBootstrap.cs`, `DesktopScenePreview.cs`, `DesktopTrainingUI.cs` | 11 | Bağlantılar (yükleme, tıklama, hap, noktalar, menü) |
| `Desktop/Resources/DesktopControls.uss` | 11–12 | Kart, halka, karartma stilleri |
| `Desktop/Runtime/CockpitEngine.cs` (yeni) | 13 | Motor sesi, pervane diski |
| `Desktop/Runtime/DesktopHudTour.cs`, `desktop-tools/Run-HudTour.ps1` | 14 | `-Only cockpit` turu |
| `Desktop/Tests/Editor/TestCockpitModel.cs`, `CockpitTests.cs` (yeni) | 9–13 | İlkel kokpit GLB'si, Unity testleri |
| `Desktop/Tests/Editor/StudioShellTests.cs`, `DesktopNavigationTests.cs` | 7, 8 | Settings ve oturma testleri |
| `docs/DESKTOP_ARCHITECTURE.md` | 14 | Kokpit bölümü |

(`Desktop/` = `Assets/_Project/Desktop/`.)

---

### Task 1: Pişirme işaretli parçaları ayrı bırakır

**Files:**
- Create: `ai-scene-generator/blender/bake_parts.py`, `ai-scene-generator/blender/glb_tree.py`, `ai-scene-generator/tests/bake_fixture.py`, `ai-scene-generator/tests/test_bake_parts.py`
- Modify: `ai-scene-generator/blender/bake.py`, `ai-scene-generator/web/atelier_brief.md`

**Interfaces:**
- Produces:
  - `bake_parts.base_name(name: str) -> str` — sondaki Blender `.NNN` ekini atar.
  - `bake_parts.role(name: str) -> str` — `"child"`: taban adı `_needle\d+`, `_symbol` ya da `_card` ile biter ve önünde boş olmayan bir ad var; `"root"`: `_plate`, `_slot`, `_scale`, `_boot`, `_bushing` ile biter; başka her şey `"merge"`.
  - `glb_tree.read(path) -> dict[str, dict]` — `{ad: {"parent": ad | None, "translation": [x, y, z]}}` (GLB'nin JSON parçasından, saf Python).
  - `python blender/glb_tree.py <glb> [--root AD]... [--child EBEVEYN/ÇOCUK]... [--absent AD]...` — hepsi tutarsa `GLB OK` yazar ve 0 döner; tutmayanları listeler ve 1 döner.

- [ ] **Step 1: Failing tests** — `tests/test_bake_parts.py`:

```python
class RoleTest(unittest.TestCase):
    def test_roles(self):
        for n in ("Airspeed_needle0", "Altimeter_needle1.001", "TurnCoordinator_symbol", "Heading_card"):
            self.assertEqual(role(n), "child", n)
        for n in ("FuelSelector_plate", "FlapSwitch_slot", "FlapSwitch_scale", "Yoke_Left_boot", "Throttle_bushing"):
            self.assertEqual(role(n), "root", n)
        for n in ("Airspeed_face", "Pedestal_trimslot", "Yoke_Left_shaft", "_plate", "needle0", "Airspeed_needle", "Room"):
            self.assertEqual(role(n), "merge", n)

@unittest.skipUnless(Path(atelier.BLENDER).is_file(), "Blender is not installed")
class BakeTest(unittest.TestCase):
    def test_marked_parts_stay_apart(self):
        # bake_fixture.py: empty "Gauge" at (0, 0.5, 1) with meshes Gauge_face, Gauge_hub and Gauge_needle0
        # (local location (0, -0.01, 0), rotation (pi/2, 0.6, 0)); empty "Knob" with Knob_knob and Knob_bushing;
        # empty "Dial" with Dial_bezel and Dial_card; a loose mesh "Floor".
        nodes = glb_tree.read(out_glb)   # after: blender -b fixture.blend --python blender/bake.py -- out_glb
        self.assertEqual({n for n, v in nodes.items() if v["parent"] is None}, {"Gauge", "Knob", "Knob_bushing", "Dial", "Room"})
        self.assertEqual(nodes["Gauge_needle0"]["parent"], "Gauge")
        self.assertEqual(nodes["Dial_card"]["parent"], "Dial")
        for merged in ("Gauge_face", "Gauge_hub", "Knob_knob", "Dial_bezel", "Floor"):
            self.assertNotIn(merged, nodes)
        for got, want in zip(nodes["Gauge_needle0"]["translation"], (0.0, 0.0, 0.01)):  # Blender (x, y, z) -> glTF (x, z, -y)
            self.assertAlmostEqual(got, want, places=4)
```

The Blender runs use `subprocess.run(..., timeout=600, check=True)` in a `tempfile.TemporaryDirectory()`; `bake_fixture.py` takes the target `.blend` path after `--` and saves the scene there.

- [ ] **Step 2: Run and see it fail** — `ai-scene-generator` klasöründen `E:\Ders\Bitirme\ai3d\.venv\Scripts\python.exe -m unittest -v tests.test_bake_parts` → `ModuleNotFoundError: bake_parts`.

- [ ] **Step 3: Implement**
  - `bake_parts.py` and `glb_tree.py` as in Interfaces.
  - `bake.py`: at the top `sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))` and `from bake_parts import role`. In `main()`, before grouping by `root_of(ob)`: a mesh whose `role` is `"root"` or `"child"` becomes its own group keyed by its own name, with **its own** `matrix_world` as the frame (so the mesh stays in its local space and the pivot stays where `scene.py` put it). Emissive and volume-only objects keep today's path. After the rename loop (`ob.name.split(".")[0]`), every `"child"` object is parented to the baked object named `root_of(source).name` keeping its world matrix (`world = ob.matrix_world.copy(); ob.parent = parent; ob.matrix_world = world`); if that root is the object itself, or the group has nothing left to merge, it stays a root. Everything else merges as today.
  - Update the docstring at the top of `bake.py` with one sentence about the kept parts.

- [ ] **Step 4: Run and see it pass** — same command → `OK`; then the whole engine suite (`-m unittest discover -s tests -v`) → `OK`.

- [ ] **Step 5: Brief paragraph** — `web/atelier_brief.md`, a new section right before `## Limits`:

```markdown
## Moving parts (cockpits and controls)
Workplace Studio moves parts by name, and the bake keeps some parts apart by how their names end:
- A control's group (`Throttle`, `FlapSwitch`, `FuelSelector`, `Yoke_Left`, …) holds only the part that moves. Put the group's origin on its pivot or at the start of its slide.
- Fixed parts next to a control end in `_plate`, `_slot`, `_scale`, `_boot` or `_bushing` (`FuelSelector_plate`, `FlapSwitch_slot`, `Yoke_Left_boot`, `Throttle_bushing`). They stay put when the control moves.
- Gauge needles are `<Gauge>_needle<n>`, longest first (`Altimeter_needle0` shows hundreds), with their origin at the dial centre. A symbol that tilts is `<Gauge>_symbol`. A dial face that turns (heading card, attitude horizon) is `<Gauge>_card`, built showing north up and wings level.
- Build push-pull knobs pulled out, the master switch on, the fuel selector at BOTH, the key at OFF, the parking brake pushed in and the yokes centred. Studio sets the starting positions itself.
```

- [ ] **Step 6: Commit**

```bash
git add -- ai-scene-generator/blender/bake_parts.py ai-scene-generator/blender/glb_tree.py ai-scene-generator/blender/bake.py ai-scene-generator/tests/bake_fixture.py ai-scene-generator/tests/test_bake_parts.py ai-scene-generator/web/atelier_brief.md
git commit -m "Keep needles, gauge cards and fixed control parts apart when baking a scene."
```

---

### Task 2: Pist 27'yi Claude'suz yeniden pişirip v2 olarak kütüphaneye koymak

**Files:**
- Create: `ai-scene-generator/blender/rename_objects.py`, `ai-scene-generator/tools/rebake_atelier.py`, `ai-scene-generator/tests/test_rebake.py`

**Interfaces:**
- Consumes: `bake.py` (Task 1), `blender/glb_tree.py` (Task 1), `tools/check_project.check(folder)` (Studio'nun kuralları).
- Produces:
  - `blender -b <in.blend> --python blender/rename_objects.py -- ESKİ=YENİ ...` — nesneleri ve ağlarını yeniden adlandırır, blend'i yerinde kaydeder; bir ad yoksa 1 ile çıkar.
  - `rebake_atelier.next_title(title: str, existing: Iterable[str]) -> str` — Core'daki `SceneVersions.Next` gibi: `"<ad> · v2"`; sondaki ` · v<n>` atılır, var olan başlıkların üstüne sayılır.
  - `rebake_atelier.version_project(project: dict, new_id: str, title: str, model_file: str, sha: str) -> dict` — derin kopya; yalnız `id`, `environmentId`, `title`, `modelFile`, `modelSha256` ve alanların (`editor.zones[*]`) `environmentId`'si değişir.
  - `rebake_atelier.version_build(build: dict, derived_from: str, now_utc: str) -> dict` — `version` bir artar (en az 2), `derivedFrom` ve `createdUtc` yazılır, geri kalan aynı.
  - CLI: `rebake_atelier.py --job DİZİN --project DİZİN --out DİZİN [--rename ESKİ=YENİ]... [--scene-py DOSYA] [--studio DİZİN]`. İş klasöründeki `scene.blend`'i `<out>/work/`'e kopyalar (`--out` iş klasörünün içindeyse durur), adları değiştirir, `bake.py` ile `<out>/work/scene.glb` üretir. Ardından `<out>/<eski id>-v2/` klasörünü kurar: `project.json`, `assets/<sha256>.glb`, `thumbnail.jpg`, `source/` (fotoğraf, `stage-*.jpg`, yeni `build.json`, `--scene-py` ya da eskisinin `scene.py`'si). `check_project.check` ile denetler; `--studio` verilirse klasörü oraya kopyalar ve yolunu yazar.

- [ ] **Step 1: Failing tests** — `tests/test_rebake.py`:
  - `test_next_title`: `next_title("Pist 27: Kalkış Öncesi Kokpit", [])` → `"Pist 27: Kalkış Öncesi Kokpit · v2"`; `next_title("X · v2", ["X · v2"])` → `"X · v3"`; `next_title("X", ["X · v2"])` → `"X · v3"`.
  - `test_version_project_keeps_points`: `test_revise.SAMPLE_PROJECT` (zones get `"environmentId"`) → `editor.hotspots`, `overview`, `navigationMode` equal to the input; every zone equal except `environmentId == new_id`; the input dict is unchanged.
  - `test_version_build`: `{"version": 1, "request": "r", "photos": ["source/photo.jpeg"], "stages": [...], "mode": "atelier", "atelierJob": "j"}` → `version == 2`, `derivedFrom` set, `request`/`photos`/`stages`/`atelierJob` unchanged.
  - `test_out_must_be_outside_the_job`: `main([... "--job", job, "--out", job + "/x"])` raises `SystemExit` with a non-zero code before touching anything.
- [ ] **Step 2: Run and see it fail** — `... -m unittest -v tests.test_rebake` → `ModuleNotFoundError`.
- [ ] **Step 3: Implement** `rename_objects.py` and `rebake_atelier.py` (Blender path: `atelier.BLENDER`; bake call as in `web/atelier.py:bake_and_export`).
- [ ] **Step 4: Run and see it pass** — `tests.test_rebake` and the whole engine suite → `OK`.
- [ ] **Step 5: Commit**

```bash
git add -- ai-scene-generator/blender/rename_objects.py ai-scene-generator/tools/rebake_atelier.py ai-scene-generator/tests/test_rebake.py
git commit -m "Add a script that rebakes an Atelier job into a new scene version without Claude."
```

- [ ] **Step 6: Fix the names in a copy of Pist 27's `scene.py`** — copy `$env:LOCALAPPDATA\Cengaverler\WorkplaceStudio\Projects\ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1\source\scene.py` to `Builds\rebake\pist27-scene.py` and change exactly three lines:
  - `disc(f"{name}_face", r, (0, -0.0035, 0), CLAY, g)` → `disc(f"{name}_card" if name in ("Heading", "Attitude") else f"{name}_face", r, (0, -0.0035, 0), CLAY, g)`
  - `paint(name, C["face"], only="face")` → `paint(name, C["face"], only="card" if name in ("Heading", "Attitude") else "face")`
  - `paint(name, cache[kind], only="face")` → `paint(name, cache[kind], only="card" if name in ("Heading", "Attitude") else "face")`

  Check: `git diff --no-index --stat <original> Builds\rebake\pist27-scene.py` shows 3 changed lines; `python -c "import ast,sys; ast.parse(open(sys.argv[1], encoding='utf-8').read())" Builds\rebake\pist27-scene.py` passes.

- [ ] **Step 7: Rebake (arka planda, 10–40 dk)**

```powershell
& E:\Ders\Bitirme\ai3d\.venv\Scripts\python.exe ai-scene-generator\tools\rebake_atelier.py --job E:\Ders\Bitirme\ai3d\output\_atelier\f237c1cb559b --project "$env:LOCALAPPDATA\Cengaverler\WorkplaceStudio\Projects\ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1" --out Builds\rebake\pist27 --rename Heading_face=Heading_card --rename Attitude_face=Attitude_card --scene-py Builds\rebake\pist27-scene.py --studio "$env:LOCALAPPDATA\Cengaverler\WorkplaceStudio\Projects"
```

- [ ] **Step 8: Verify the GLB and the points**
  - `E:\Ders\Bitirme\ai3d\.venv\Scripts\python.exe ai-scene-generator\blender\glb_tree.py <v2 glb> --child Airspeed/Airspeed_needle0 --child Altimeter/Altimeter_needle0 --child Altimeter/Altimeter_needle1 --child VerticalSpeed/VerticalSpeed_needle0 --child Tachometer/Tachometer_needle0 --child Heading/Heading_card --child Attitude/Attitude_card --child TurnCoordinator/TurnCoordinator_symbol --root FuelSelector_plate --root MasterSwitch_plate --root FlapSwitch_slot --root FlapSwitch_scale --root Yoke_Left_boot --root Throttle_bushing --root Mixture_bushing --root CarbHeat_bushing --absent Heading_face --absent Attitude_face` → `GLB OK`.
  - v1 and v2 `project.json`: `editor.hotspots` equal, zones equal apart from `environmentId`, title ends ` · v2`.
  - Picture from the pilot's eye: `& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --python ai-scene-generator\blender\verify_glb.py -- <v2 glb> Builds\rebake\pist27-eye.png -0.27 -0.24 1.20 -0.27 0.56 0.95 24` → needles on the dials, plates, slots and boots where they were.
- [ ] **Step 9: Into Studio's real folder** — `Start-Process explorer.exe E:\Ders\Bitirme\projeleri_studioya_kopyala.cmd`; `E:\Ders\Bitirme\projeleri_kopyala_log.txt` lists `ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1-v2`. The v1 folder stays.

---

### Task 3: Core — kokpit eylemleri, durum ve sıra kuralı

**Files:**
- Modify: `Assets/_Project/Desktop/Core/EquipmentSession.cs`
- Create: `Assets/_Project/Desktop/Core/CockpitChecklist.cs`, `desktop-tests/CockpitCoreTests.cs`
- Modify: `desktop-tests/Program.cs` (`Main`'de `SceneScreenCoreTests();`'ın ardından `CockpitCoreTests();`)

**Interfaces:**
- Produces:

```csharp
// EquipmentAction — appended after StartMeasurement, in this order:
SetParkingBrake, MasterOn, FuelBoth, MixtureRich, CarbHeatCold, StartEngine, FlapsTakeoff, TrimTakeoff,
CheckControls, FullThrottle, ReleaseParkingBrake, PullYoke
// EquipmentState
public int CockpitStep { get; internal set; }    // completed checklist steps, 0..12
public int AirspeedKnots { get; internal set; }
// EquipmentSession
public void SetAirspeed(string id, int knots);   // cockpit only (else ArgumentException); clamps 0..200; no event
// CockpitChecklist.cs (namespace WorkplaceStudio.Core)
public readonly struct CockpitChecklistStep { public string Control { get; } public EquipmentAction Action { get; } }
public sealed class CockpitPose { public bool BrakeSet, MasterOn, FuelBoth, MixtureRich, CarbHeatCold, EngineRunning,
    FlapsTakeoff, TrimTakeoff, ThrottleFull, YokePulled; }
public static class CockpitChecklist
{
    public const string EquipmentId = "cockpit", Kind = "cockpit";
    public const int StepCount = 12, MistakesToPass = 2, RotateKnots = 55, LateKnots = 70;
    public const string WrongControl = "cockpit-wrong", AlreadyDone = "cockpit-done", TooEarly = "cockpit-early";
    public static IReadOnlyList<CockpitChecklistStep> Steps { get; }   // spec table, 12 rows
    public static IReadOnlyList<string> Controls { get; }        // ParkingBrake, MasterSwitch, FuelSelector, Mixture, CarbHeat,
                                                                 // IgnitionKey, FlapSwitch, TrimWheel, Yoke_Left, Throttle
    public static int IndexOf(EquipmentAction action);           // -1 for a non-cockpit action
    public static string ControlFor(string node);                // a control → itself, "Yoke_Right" → "Yoke_Left", else null
    public static EquipmentAction? ActionFor(string control, int completedSteps);
    public static CockpitPose Pose(int completedSteps);
    public static EquipmentDefinition Definition();              // { id = EquipmentId, kind = Kind, title = "Cockpit", nodeName = "Airframe" }
}
```

  - `Steps`: 1 `ParkingBrake`/`SetParkingBrake`, 2 `MasterSwitch`/`MasterOn`, 3 `FuelSelector`/`FuelBoth`, 4 `Mixture`/`MixtureRich`, 5 `CarbHeat`/`CarbHeatCold`, 6 `IgnitionKey`/`StartEngine`, 7 `FlapSwitch`/`FlapsTakeoff`, 8 `TrimWheel`/`TrimTakeoff`, 9 `Yoke_Left`/`CheckControls`, 10 `Throttle`/`FullThrottle`, 11 `ParkingBrake`/`ReleaseParkingBrake`, 12 `Yoke_Left`/`PullYoke`.
  - `ActionFor`: `ControlFor(control)`'ün adımlarından indeksi `completedSteps`'ten küçük olmayan ilki; hepsi geçtiyse sonuncusu; bilinmeyen kumanda `null`.
  - `Pose(n)`: `BrakeSet = 1 ≤ n < 11`, `MasterOn = n ≥ 2`, `FuelBoth ≥ 3`, `MixtureRich ≥ 4`, `CarbHeatCold ≥ 5`, `EngineRunning ≥ 6`, `FlapsTakeoff ≥ 7`, `TrimTakeoff ≥ 8`, `ThrottleFull ≥ 10`, `YokePulled ≥ 12`.
  - `Supports`: the twelve actions → `kind == "cockpit"`. `Apply` for them: `i = IndexOf(action)`; `i < CockpitStep` → `AlreadyDone`; `i > CockpitStep` → `WrongControl`; `PullYoke` with `AirspeedKnots < RotateKnots` → `TooEarly`; otherwise `CockpitStep++`. `Reset` → `CockpitStep = 0`, `AirspeedKnots = 0`.

- [ ] **Step 1: Failing tests** — `desktop-tests/CockpitCoreTests.cs` (`static partial class Program { static void CockpitCoreTests() { … } }`; helper `EquipmentSession Cockpit() => new EquipmentSession(new[] { CockpitChecklist.Definition() }, practice: true);`):
  - "cockpit steps follow the checklist in order": all 12 `Steps` actions in order (with `SetAirspeed(id, 55)` before the pull) are accepted; `CockpitStep == 12`; 12 `Performed` events.
  - "a control out of turn is refused as wrong": at step 2, `MixtureRich` → `false`, one `Rejected` with `Reason == WrongControl`, `CockpitStep == 2`.
  - "a control already used is refused as done": after 4 steps, `MixtureRich` → `AlreadyDone`; after 1 step, `SetParkingBrake` again → `AlreadyDone`, `CockpitStep == 1` (Review Focus 3).
  - "brake and yoke map to their next use": `ActionFor("ParkingBrake", 0) == SetParkingBrake`; `(…, 1) == ReleaseParkingBrake`; `(…, 11) == ReleaseParkingBrake`; `ActionFor("Yoke_Right", 3) == CheckControls`; `ActionFor("Yoke_Left", 9) == PullYoke`; `ActionFor("Pedals_Left", 0) == null`; `ControlFor("Seat_Left") == null`.
  - "the pull waits for 55 knots": at step 11 with 54 kt → `TooEarly`, step stays 11; with 55 kt → accepted.
  - "reset returns the cockpit to a cold start": after `Reset`, `CockpitStep == 0` and `AirspeedKnots == 0`; `Reject(() => pumpSession.SetAirspeed("pump-01", 10))`.
  - "pose follows the steps": `Pose(0)` all false; `Pose(1).BrakeSet`; `Pose(10).BrakeSet && Pose(10).ThrottleFull`; `!Pose(11).BrakeSet`; `Pose(12).YokePulled`.
- [ ] **Step 2: Run and see it fail** — Core command → build error (`CockpitChecklist` not found).
- [ ] **Step 3: Implement** as in Interfaces. Existing actions and kinds keep their behaviour. Görev 3–6'da Unity açılmaz; her yeni Core dosyasının `.meta`'sı elle yazılır: `EquipmentSession.cs.meta` kalıbı (`fileFormatVersion: 2` ve `guid: <yeni>`), GUID `[guid]::NewGuid().ToString('N')` ile.
- [ ] **Step 4: Run and see it pass** — `Desktop core: N passed, 0 failed.`
- [ ] **Step 5: Commit** — `git add -- Assets/_Project/Desktop/Core/EquipmentSession.cs Assets/_Project/Desktop/Core/CockpitChecklist.cs Assets/_Project/Desktop/Core/CockpitChecklist.cs.meta desktop-tests/CockpitCoreTests.cs desktop-tests/Program.cs` → "Add the cockpit checklist and its order rule to the equipment session." (Görev 4–6'da da yeni dosyaların `.meta`'ları aynı commit'e girer.)

---

### Task 4: Core — iki dilli metinler ve kokpit rehberi

**Files:**
- Create: `Assets/_Project/Desktop/Core/CockpitText.cs`, `Assets/_Project/Desktop/Core/CockpitPracticeGuide.cs`
- Modify: `Assets/_Project/Desktop/Core/EquipmentPracticeGuide.cs`, `desktop-tests/CockpitCoreTests.cs`

**Interfaces:**
- Consumes: `CockpitChecklist`, `EquipmentRejection`, `PikoLanguage` (`PikoText.cs`).
- Produces:

```csharp
public static class CockpitText
{
    public static IReadOnlyList<string> Keys { get; }
    public static string Get(PikoLanguage language, string key);           // KeyNotFoundException for an unknown key
    public static string Format(PikoLanguage language, string key, params object[] args);
    public static string Step(PikoLanguage language, int index);          // 0..11
    public static string Hint(PikoLanguage language, int index);          // starts with "Piko · "
    public static string ControlName(PikoLanguage language, string control);
    public static string Duration(double seconds);                        // "m:ss", rounded down
}
public sealed class CockpitPracticeGuide : EquipmentPracticeGuide
{
    public CockpitPracticeGuide(string equipmentId, PikoLanguage language, bool exam);
    public bool Exam { get; }
    public PikoLanguage Language { get; }
    public bool Passed { get; }                      // Mistakes <= CockpitChecklist.MistakesToPass
    public IReadOnlyList<int> MistakeSteps { get; }   // 0-based step of each mistake, in order
    public string Hint { get; }                       // training: Hint(current step); exam or completed: null
    public string Nudge(EquipmentState state);        // training, current step 11, AirspeedKnots >= LateKnots → Get("pullNow"); else null
}
// EquipmentPracticeGuide (other guides behave as today):
protected virtual bool CountsAsMistake(EquipmentRejection rejection) => true;   // Reject(): false → Feedback = RejectionFeedback(r), no mistake, no hint
protected virtual string RejectionFeedback(EquipmentRejection rejection) => rejection.Reason;  // Reject() records this text
protected virtual void OnMistakeRecorded() { }                                   // called by RecordMistake after Mistakes++
// Standard(): case "cockpit": return new CockpitPracticeGuide(device.id, PikoLanguage.English, exam: false);
```

  - Rehber: `Steps` = 12 adım metni (seçilen dilde); `Title` = `"startTitle"` ya da `"examTitle"`; `Goal` = `"startSubtitle"`; `CompletionMessage` = `null`; `Progress(state) = state.CockpitStep`.
  - `RejectionFeedback`: `WrongControl` → eğitim `Format("wrongTraining", ControlName(tıklanan), ControlName(sıradaki))` (tıklanan = `CockpitChecklist.Steps[CockpitChecklist.IndexOf(r.Action)].Control`, sıradaki = `CockpitChecklist.Steps[r.State.CockpitStep].Control`), sınav `Get("wrongExam")`. `AlreadyDone` → eğitim `Format("doneTraining", ControlName(sıradaki))`, sınav `""`. `TooEarly` → `"earlyTraining"` / `"earlyExam"`. `CountsAsMistake` = `Reason != AlreadyDone`.
  - `OnEvent`: `PullYoke` ve `evt.Before.AirspeedKnots >= LateKnots` → `RecordMistake(Exam ? "" : Get("lateTraining"), Get("lateTraining"))`.
  - `OnMistakeRecorded` → `MistakeSteps`'e `CurrentStep`; `ResetProgress` listeyi boşaltır.

**Metinler** (TR spec'ten; EN aynen):

| Anahtar | Türkçe | English |
|---|---|---|
| startTitle | Kalkış eğitimi | Takeoff training |
| examTitle | Kalkış sınavı | Takeoff exam |
| startSubtitle | 12 adım · yaklaşık 4 dakika | 12 steps · about 4 minutes |
| begin | Başlayalım | Let's begin |
| exam | Sınav | Exam |
| menuTraining | Kalkış eğitimi | Takeoff training |
| menuExam | Kalkış sınavı | Takeoff exam |
| progress | {0}/{1} | {0}/{1} |
| mistakes | Hata: {0} | Mistakes: {0} |
| leaveTraining | Eğitimden çık | Leave training |
| leaveExam | Sınavdan çık | Leave exam |
| wrongTraining | Bu {0}. Sıradaki: {1}. | That is {0}. Next: {1}. |
| wrongExam | Yanlış kumanda. | Wrong control. |
| doneTraining | Bu zaten yapıldı. Sıradaki: {0}. | Already done. Next: {0}. |
| earlyTraining | Henüz erken: 55 knot'u bekle. | Too early: wait for 55 knots. |
| earlyExam | Henüz erken. | Too early. |
| pullNow | Şimdi çek! | Pull now! |
| lateTraining | Geç çekildi: 55 knot'ta çek. | Pulled late: pull at 55 knots. |
| readout | Hız {0} kt · İrtifa {1} ft | Speed {0} kt · Altitude {1} ft |
| flightLine | Kalkış · {0} kt · {1} ft | Takeoff · {0} kt · {1} ft |
| resultTraining | Kalkış tamam | Takeoff complete |
| resultPassed | Sınav · Geçti | Exam · Passed |
| resultFailed | Sınav · Kaldı | Exam · Not passed |
| resultTime | Süre {0} | Time {0} |
| resultStep | Adım {0} · {1} | Step {0} · {1} |
| resultClean | Hatasız | No mistakes |
| again | Tekrar | Again |
| finish | Bitir | Finish |

| # | Adım (TR, spec) | Step (EN) | İpucu (TR) | Hint (EN) |
|---|---|---|---|---|
| 1 | Park frenini çek | Set the parking brake | Piko · Panelin altındaki T kolu kendine doğru çek. | Piko · Pull the T-handle under the panel toward you. |
| 2 | Master şalterini aç | Switch the master on | Piko · İki yarılı master şalterine bas. | Piko · Press the split master switch on. |
| 3 | Yakıt seçiciyi BOTH yap | Set the fuel selector to BOTH | Piko · Koltukların arasındaki yakıt kolunu BOTH'a çevir. | Piko · Turn the fuel handle between the seats to BOTH. |
| 4 | Karışımı tam zengin yap | Set the mixture to full rich | Piko · Karışım düğmesini sonuna kadar içeri it. | Piko · Push the mixture knob all the way in. |
| 5 | Karbüratör ısıtmayı soğuk yap | Set the carb heat to cold | Piko · Karbüratör ısıtma düğmesini içeri it. | Piko · Push the carb heat knob in. |
| 6 | Motoru çalıştır: anahtarı START'a çevir | Start the engine: turn the key to START | Piko · Anahtarı sağa, START'a çevir. | Piko · Turn the key right to START. |
| 7 | Flapı 10°'ye indir | Set the flaps to 10° | Piko · Flap kolunu bir çentik aşağı indir. | Piko · Move the flap lever down one notch. |
| 8 | Trimi kalkış konumuna getir | Set the trim for takeoff | Piko · Koltukların arasındaki trim tekerleğini çevir. | Piko · Roll the trim wheel between the seats. |
| 9 | Lövyenin serbest olduğunu kontrol et | Check the yoke moves freely | Piko · Lövyenin ileri, geri ve iki yana tam gittiğine bak. | Piko · Check the yoke moves fully forward, back and to both sides. |
| 10 | Gazı tam ver | Apply full throttle | Piko · Büyük gaz düğmesini sonuna kadar it. | Piko · Push the large throttle knob all the way in. |
| 11 | Park frenini bırak | Release the parking brake | Piko · T kolu panele geri it; uçak yuvarlanmaya başlar. | Piko · Push the T-handle back in; the aircraft starts to roll. |
| 12 | 55 knot'ta lövyeyi çek | At 55 knots, pull the yoke | Piko · Hız ibresini izle; 55 knot'ta lövyeyi kendine çek. | Piko · Watch the airspeed; at 55 knots pull the yoke toward you. |

Kumanda adları (TR / EN): ParkingBrake park freni / the parking brake · MasterSwitch master şalteri / the master switch · FuelSelector yakıt seçici / the fuel selector · Mixture karışım / the mixture · CarbHeat karbüratör ısıtma / the carb heat · IgnitionKey marş anahtarı / the ignition key · FlapSwitch flap kolu / the flap lever · TrimWheel trim tekerleği / the trim wheel · Yoke_Left lövye / the yoke · Throttle gaz / the throttle.

- [ ] **Step 1: Failing tests** (`CockpitCoreTests`):
  - "cockpit texts exist in both languages": every key in `Keys` non-empty in both; differs between languages except `progress`; 12 steps, 12 hints and 10 control names per language; every hint starts with `"Piko · "`; `Step(Turkish, 0) == "Park frenini çek"`, `Step(Turkish, 5) == "Motoru çalıştır: anahtarı START'a çevir"`, `Step(Turkish, 11) == "55 knot'ta lövyeyi çek"`.
  - "training names the clicked control and the next one": Turkish training guide, session at step 2, `CarbHeatCold` → guide `Feedback == "Bu karbüratör ısıtma. Sıradaki: yakıt seçici."`, `Mistakes == 1`, `MistakeSteps` = `[2]`.
  - "exam says only wrong control and hides help": exam guide → `Feedback == "Yanlış kumanda."`, `Hint == null`, `Nudge(state at 70 kt, step 11) == null`.
  - "an already used control is not a mistake": after 3 steps, `MasterOn` again → `Mistakes == 0`; training `Feedback == "Bu zaten yapıldı. Sıradaki: karışım."`; exam `Feedback == ""`.
  - "early and late pulls count": English training guide, step 11 at 40 kt → `"Too early: wait for 55 knots."`, 1 mistake; at 70 kt `Nudge == "Pull now!"`; pull → accepted, `Mistakes == 2`, `MistakeSteps` = `[11, 11]`, `Completed`.
  - "exam passes with two mistakes and fails with three": `Passed` true at 2, false at 3.
  - "restart clears mistakes": `Start(state)` after `Reset` → `Mistakes == 0`, `MistakeSteps` empty, `CurrentStep == 0`.
  - "durations read as minutes and seconds": `Duration(0) == "0:00"`, `Duration(61.9) == "1:01"`, `Duration(600) == "10:00"`.
- [ ] **Step 2: Run and see it fail** — Core command → build error.
- [ ] **Step 3: Implement** as in Interfaces and the tables.
- [ ] **Step 4: Run and see it pass** — the existing guide tests still pass (other guides' rejection text is unchanged).
- [ ] **Step 5: Commit** — "Add the bilingual takeoff guide for training and exam."

---

### Task 5: Core — kalkış rotası ve gösterge açıları

**Files:**
- Create: `Assets/_Project/Desktop/Core/TakeoffRoute.cs`, `Assets/_Project/Desktop/Core/CockpitDials.cs`
- Modify: `desktop-tests/CockpitCoreTests.cs`

**Interfaces:**
- Produces:

```csharp
public readonly struct TakeoffSample
{
    public double Knots { get; } public double AltitudeFeet { get; } public double VerticalSpeedFpm { get; }
    public double PitchDegrees { get; }   // nose up +
    public double BankDegrees { get; }    // right wing down +
    public double HeadingDegrees { get; } public double TurnRate { get; }   // degrees per second, right +
    public double AlongMetres { get; } public double RightMetres { get; } public double HeightMetres { get; }
    public bool Airborne { get; } public double FlightSeconds { get; }       // -1 before lift-off
}
public static class TakeoffRoute
{
    public const double Acceleration = 5.5, RunwayHeading = 270, ClimbFpm = 700, TurnBank = 15,
        FlightLength = 60, RotationSeconds = 2, ClimbPitch = 8, MaxKnots = 70;
    public static TakeoffSample At(double sinceRelease, double? pullAt);   // pullAt: seconds after release
    public static bool Finished(double sinceRelease, double? pullAt);      // pulled and FlightSeconds >= 60
}
public readonly struct CockpitReadings
{
    public CockpitReadings(double knots, double altitudeFeet, double verticalSpeedFpm, double headingDegrees,
        double bankDegrees, double turnRate, double rpm);
    // same-named get-only properties
}
public static class CockpitDials   // degrees clockwise as seen by the pilot
{
    public static CockpitReadings Read(int completedSteps, TakeoffSample? sample);  // rpm 0, 1000 from step 6, 2300 from step 10
    public static double Airspeed(double knots);       // 30 + 1.5 · clamp(kt, 0, 200)        (needle, from 12 o'clock)
    public static double AltimeterLong(double feet);   // 0.36 · ft mod 360                    (Altimeter_needle0)
    public static double AltimeterShort(double feet);  // 0.036 · ft mod 360                   (Altimeter_needle1)
    public static double VerticalSpeed(double fpm);    // (270 + 0.09 · clamp(fpm, -1900, 1900)) mod 360
    public static double Tachometer(double rpm);       // (215 + 8.3 · rpm / 100) mod 360
    public static double HeadingCard(double heading);  // -heading      (turn from the built north-up card)
    public static double AttitudeCard(double bank);    // -bank         (turn from the built level horizon)
    public static double TurnSymbol(double turnRate);  // clamp(turnRate / 3 · 20, -25, 25)
}
```

Rota (`s(x) = 3x² − 2x³`, `s'(x) = 6x(1 − x)` on [0, 1], 0 outside; 1 kt = 0.514444 m/s; 1 ft = 0.3048 m):

```
roll:      knots(t) = min(70, 5.5 t); along = closed-form integral of knots(t)·0.514444 (cap at t = 70/5.5)
no pull:   keeps rolling at 70 kt on the ground for ever (Airborne false)
rotation:  r = t - p in [0, 2): pitch = 8·s(r/2); speed and along as in the roll
lift-off:  τ = t - p - 2 >= 0 → Airborne, FlightSeconds = τ, u = min(1, τ/3), vLo = knots(p + 2)
           knots = vLo + (70 - vLo)·s(u); VS = 700·s(u)
           feet = 700/60·3·(u³ - u⁴/2) while τ < 3, else 700/60·(τ - 1.5)
           w = clamp((τ - 20)/25, 0, 1): heading = 270 - 90·s(w); TurnRate = -90·s'(w)/25; bank = -15·s'(w)/1.5
           pitch = 8
track:     along/right integrate knots·0.514444·cos|sin(heading - 270) from lift-off in 0.05 s steps, added to the
           ground run at lift-off; HeightMetres = feet·0.3048
```

- [ ] **Step 1: Failing tests**:
  - "the roll reaches 55 knots in about 10 seconds and holds 70": `At(10, null).Knots` in [54.9, 55.1]; `At(30, null).Knots == 70` and `!Airborne`; `At(30, null).AlongMetres > At(20, null).AlongMetres`.
  - "the aircraft lifts off two seconds after the pull": `!At(11.9, 10).Airborne`, `At(11.9, 10).PitchDegrees` in [7.9, 8.0]; `At(12.1, 10).Airborne`.
  - "the route climbs to about 700 ft and turns from 270 to 180": with `p = 10`: at τ = 60 feet in [650, 720]; heading at τ = 10 is 270, at τ = 45 is 180 (±0.5); bank at τ = 32.5 is −15 (±0.5), at τ = 50 is 0; VS at τ = 10 is 700; `RightMetres` at τ = 60 below −100.
  - "the flight ends after sixty seconds": `Finished(71.9, 10)` false, `Finished(72, 10)` true, `Finished(500, null)` false.
  - "dials match the painted scales": `Airspeed(0) == 30`, `Airspeed(55) == 112.5`, `Tachometer(0) == 215`, `Tachometer(2300)` ≈ 45.9, `VerticalSpeed(0) == 270`, `VerticalSpeed(700) == 333`, `AltimeterLong(250) == 90`, `AltimeterShort(2500) == 90`, `HeadingCard(270) == -270`, `TurnSymbol(-3.6) == -24`, `TurnSymbol(-9) == -25`.
  - "readings follow the steps": `Read(5, null).Rpm == 0`, `Read(6, null).Rpm == 1000`, `Read(10, null).Rpm == 2300`, `Read(0, null).HeadingDegrees == 270`, `Read(0, null).Knots == 0`.
- [ ] **Step 2: Run and see it fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run and see it pass.**
- [ ] **Step 5: Commit** — "Add the takeoff route and the cockpit dial scales."

---

### Task 6: Core — kokpitin tanınması

**Files:**
- Create: `Assets/_Project/Desktop/Core/CockpitRecognition.cs`
- Modify: `desktop-tests/CockpitCoreTests.cs`

**Interfaces:**
- Produces:

```csharp
public static class CockpitRecognition
{
    public static IReadOnlyList<string> RequiredRoots { get; }   // Airframe, ParkingBrake, MasterSwitch, FuelSelector, Mixture,
                                                                 // CarbHeat, IgnitionKey, FlapSwitch, TrimWheel, Yoke_Left, Throttle, Airspeed
    public static IReadOnlyList<string> FixedSuffixes { get; }   // _plate, _slot, _scale, _boot, _bushing
    public static bool IsNeedle(string name);                    // ^.+_needle\d+$
    public static bool IsFixedPart(string name);                 // a non-empty prefix + a fixed suffix
    public static bool Recognize(IEnumerable<string> rootNames, IEnumerable<string> childNames);
    public static string ControlOfPart(string name);             // "FuelSelector_plate" → "FuelSelector", "Yoke_Right_boot" → "Yoke_Left", else null
}
```

`Recognize` = every required name is a root **and** (a child is a needle **or** a root is a fixed part).

- [ ] **Step 1: Failing tests**:
  - "a new bake with the cockpit names is recognized": required + `FuelSelector_plate` → true; required with child `Airspeed_needle0` → true.
  - "an old bake is not recognized": required + `Airfield`, `HorizonHaze_far.001`, no children → false (Pist 27 v1).
  - "a missing name is not recognized": required without `TrimWheel` + `FuelSelector_plate` → false.
  - "endings alone do not count": `IsFixedPart("_plate")` false; `IsNeedle("needle0")` false; `IsNeedle("Altimeter_needle12")` true.
  - "fixed parts belong to their control": `ControlOfPart("FuelSelector_plate") == "FuelSelector"`, `ControlOfPart("Yoke_Left_boot") == "Yoke_Left"`, `ControlOfPart("Yoke_Right_boot") == "Yoke_Left"`, `ControlOfPart("Panel_plate") == null`.
- [ ] **Step 2–4:** fail, implement, pass.
- [ ] **Step 5: Commit** — "Recognize a cockpit from its node names and the new bake."

---

### Task 7: Settings — en üstte Language bölümü

**Files:**
- Modify: `Assets/_Project/Desktop/Runtime/Studio/SettingsWindow.cs`, `Assets/_Project/Desktop/Tests/Editor/StudioShellTests.cs`

**Interfaces:**
- Consumes: `StudioSettings.pikoLanguage` ("en" / "tr"), `host.SaveSettings()`.
- Produces: Settings'in ilk bölümü: kicker "Language", "English" / "Türkçe" seçimi (bugünkü "Piko language" seçiminin davranışı: `pikoLanguage` yazılır, kaydedilir, Piko'nun dili hemen değişir) ve altında not "Piko and trainings use this language.". Piko bölümünde yalnız Gemini anahtarı kalır; "Piko language" etiketi kalkar.

- [ ] **Step 1: Failing test** — `SettingsSaveMotionAndPikoLanguageInPlayMode`'a ekle: pencerenin ilk `iris-kicker` yazısı `"LANGUAGE"` (`Kicker` büyük harfe çevirir); `"Piko and trainings use this language."` yazan bir `settings-note` var; `"Piko language"` yazan etiket yok. Mevcut adımlar (Türkçe → `pikoLanguage == "tr"`, Piko'nun düğmesi Türkçe) aynen kalır.
- [ ] **Step 2: Run and see it fail** — `-Filter 'SettingsSave'`.
- [ ] **Step 3: Implement** — `Kicker("Language")`, `languages` seçimi ve not `settings-note` olarak `Build`'in en başına; "Piko" bölümünde yalnız anahtar satırları kalır.
- [ ] **Step 4: Run and see it pass** — `-Filter 'SettingsSave'`; ayrıca Görev 3–6'nın elle yazılmış `.meta` dosyalarını Unity'nin değiştirmediği `git status` ile görülür.
- [ ] **Step 5: Commit** — "Move the language choice to its own Settings section at the top."

---

### Task 8: Kamera — koltukta oturma

**Files:**
- Modify: `Assets/_Project/Desktop/Runtime/DesktopNavigation.cs`, `Assets/_Project/Desktop/Tests/Editor/DesktopNavigationTests.cs`

**Interfaces:**
- Produces:

```csharp
public bool Seated { get; }
public void Seat(Transform seat, Vector3 eyeLocal, float yaw, float pitch, float seconds = 0f);
    // the rig goes under `seat`; the camera's world position becomes seat.TransformPoint(eyeLocal); yaw and pitch are
    // relative to the seat; CharacterController and walking off; a running move is cancelled. seconds > 0 glides
    // there from the current camera pose (ease-out).
public void Unseat(Pose pose);       // back to the previous parent, controller on, Apply(pose)
public void LookAt(Vector3 world, Vector2 viewport, float seconds);  // eases seated yaw/pitch so `world` lands on the
    // viewport point (x right, y up, 0..1); seconds 0 = at once; pitch stays within ±85°
public bool Looking { get; }
public void BeginHoldToLook();             // seated right-button press: the pointer is captured for looking
public void HoldToLook(bool rightPressed); // Update calls it with the right button's state; up → ReleasePointer()
public bool HoldingToLook { get; }
```

Oturuyken: `MoveWalking` ve WASD/oklar kamerayı oynatmaz; sağ tuş basılıyken fare bakışı döndürür, sağ tuş bırakılınca imleç serbest kalır; Esc bugünkü gibi imleci bırakır; sürükleme başlayınca süren `LookAt` durur.

- [ ] **Step 1: Failing tests** (edit mode, mevcut `SetUp` rig'iyle):
  - `SeatPutsTheEyeOnTheSeatAndFollowsIt`: seat at (5, 0, 5) yawed 30°; `Seat(seat, (0.3, 1.2, 0.2), 0, -8)` → camera at `seat.TransformPoint(eye)` (1e-4); move the seat by (0, 10, 100) and pitch it 8° → camera still at the eye; the angle between camera forward and seat forward is 8° (±0.1).
  - `UnseatRestoresWalkingAndThePose`: `Unseat(pose)` → rig parent is the old one, `CharacterController.enabled`, camera at the pose position (1e-3).
  - `LookAtBringsAPointFarBelowTheEyeIntoView`: a point 0.9 m from the eye, 71° below and 44° right of forward; before: viewport y < 0; after `LookAt(point, (0.4f, 0.45f), 0)` its viewport point is within 0.04 of the target and in front of the camera.
  - `SeatedPitchStaysWithinLimits`: `LookAt` a point straight below → camera pitch ≥ −85°.
  - `SeatedLookEndsWhenTheRightButtonIsUp`: `BeginHoldToLook()` → `HoldingToLook`; `HoldToLook(true)` → still true; `HoldToLook(false)` → false. `Unseat` also ends it.
  - `SeatedIgnoresWalking`: `MoveWalking(Vector3.forward, false, 1)` while seated → camera position unchanged.
- [ ] **Step 2: Run and see it fail** — `-Filter 'DesktopNavigationTests'`.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run and see it pass** — same filter; mevcut navigasyon testleri de geçer.
- [ ] **Step 5: Commit** — "Let the desktop camera sit in a seat and turn toward a point."

---

### Task 9: Kokpit bağlayıcısı

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/CockpitRig.cs`, `CockpitControls.cs`, `CockpitGauges.cs`
- Modify: `Assets/_Project/Desktop/Runtime/LocalSceneLoader.cs` (`LoadedScene.Cockpit`)
- Create: `Assets/_Project/Desktop/Tests/Editor/TestCockpitModel.cs`, `Assets/_Project/Desktop/Tests/Editor/CockpitTests.cs`

**Interfaces:**
- Consumes: `CockpitRecognition`, `CockpitChecklist`, `CockpitDials`, `EquipmentSession`.
- Produces:

```csharp
// LocalSceneLoader.cs
public CockpitRig Cockpit { get; internal set; }   // on LoadedScene; set after Equipment: CockpitRig.TryCreate(loaded)
// CockpitRig.cs
public sealed class CockpitRig : MonoBehaviour     // on the environment root
{
    public static CockpitRig TryCreate(LoadedScene scene);   // null unless recognized; roots = children of Airframe.parent;
                                                             // ends with ColdStart() (spec: needles at start values on recognition)
    public bool IsMoving(string control);                    // the control's motion is still running
    public EquipmentSession Session { get; }                // one device: CockpitChecklist.Definition()
    public Transform Airframe { get; }
    public IReadOnlyList<Transform> AircraftRoots { get; }  // Airframe and the roots whose renderer bounds lie wholly inside
                                                            // Airframe's bounds grown by 0.5 m (so the centre is inside too)
    public Vector3 Forward { get; } public Vector3 Up { get; } public Vector3 Right { get; }   // world, at creation
    public Vector3 Eye { get; }                             // world, at creation
    public bool HasNeedles { get; }                         // Airspeed_needle0 exists
    public bool Animating { get; }
    public Bounds ControlBounds(string control);            // renderers of the control (Yoke_Left includes Yoke_Right)
    public string Pick(Ray ray, Vector2 click, Func<Vector3, Vector2?> toStage, float tolerance = 24f);
    public void ColdStart();                                 // Session Reset, every control at its cold pose at once,
                                                             // Show(CockpitDials.Read(0, null)), panel lights dark
    public void Show(CockpitReadings readings);
}
// CockpitGauges.cs
public static float ClockAngle(Transform part, Vector3 eye, Vector3 up);
    // clockwise angle from 12 o'clock, as seen from `eye`, of the part's mesh vertex farthest from its origin
```

**Eksenler ve göz:** `Up` = dünya yukarısı; `Forward` = yatay(`Yoke_Left` orijini − `Yoke_Left` renderer kutusunun merkezi), normalize (kolon pilota doğru uzanır); `Right` = `Vector3.Cross(Up, Forward)`; `Eye` = `Yoke_Left` orijini − `Forward`·0,79 + `Up`·0,43 (scene.py'deki `EYE`'nin lövyeye göre yeri). Pozlar `Airframe`'e göre saklanır, böylece kumandalar her ebeveynin altında doğru durur. `T` = pilota doğru (`-Forward`). İbreler ve kartlar `-Forward` (pilota doğru) çevresinde döner: `AngleAxis(-a, Forward)` pilotun gözünden saat yönüdür; `AngleAxis(+a, Forward)` saat yönünün tersidir (Ruling 6).

**Kumanda hareketleri** (`CockpitControls.cs`; süre 0,45 s, ease-out; yalnız kumanda düğümü oynar, `_plate/_slot/_scale/_boot/_bushing` kökleri yerinde kalır):

| Kumanda | Modeldeki hali | Soğuk başlangıç | Yapılınca |
|---|---|---|---|
| ParkingBrake | içeride (bırakılmış) | model hali | çekili: `T` yönünde 0,04 m; bırakınca model hali |
| MasterSwitch | ON | `Right` ekseninde 16°, üst kısmı pilota doğru | model hali |
| FuelSelector | BOTH | plaka normali çevresinde 90°, kolun ucu pilotun soluna (iki yönden `dot(uç, Right) < 0` olanı) | model hali |
| Mixture, CarbHeat, Throttle | dışarıda | model hali | içeri: `-T` yönünde, kumandanın `T` boyunca derinliğinin 0,6'sı |
| IgnitionKey | OFF | model hali | START'a 90° (0,35 s), 0,6 s bekler, BOTH'a 60° (0,3 s); saat yönü |
| FlapSwitch | yuvanın herhangi bir yerinde | kol merkezi `FlapSwitch_slot` kutusunun üstünden 0,006 m aşağıda (UP) | UP − yuva yüksekliği/4 |
| TrimWheel | nötr | model hali | `Right` ekseninde 40°, tekerleğin üstü ileri |
| Yoke_Left (+ Yoke_Right) | ortada | model hali | kontrol (1,6 s): `T`·0,04 → `-T`·0,04 → 0, sonra `Forward` çevresinde −20° → +20° → 0; çekiş: `T` yönünde 0,05 m (0,6 s) ve orada kalır |

Plaka normali: `FuelSelector_plate` ağ kutusunun en ince ekseni. Kolun ucu: kumanda ağında orijine en uzak köşe.

**Göstergeler** (`CockpitGauges.cs`): ibreler (`Airspeed_needle0`, `Altimeter_needle0/1`, `VerticalSpeed_needle0`, `Tachometer_needle0`) kendi orijinleri çevresinde, panelin içine bakan eksende (`gösterge merkezi − Eye`) döner: `rotation = AngleAxis(hedef − ClockAngle₀, eksen) × modeldeki` (açı modeldeki ibreden ölçülür). `Heading_card`, `Attitude_card`, `TurnCoordinator_symbol` `CockpitDials`'ın verdiği açı kadar modeldeki halinden döner. Olmayan düğüm atlanır. **Panel ışıkları:** malzeme adı `Emit` ile başlayan renderer'lar; master kapalıyken `emissiveFactor` siyah, açılınca saklanan renk.

**Tıklama** (`Pick`): `Physics.SyncTransforms()`; `Physics.Raycast(ray, out hit, 5f, ~((1 << 30) | (1 << 31)), QueryTriggerInteraction.Ignore)`; vurulan düğümden köke çıkılır; ad `CockpitChecklist.ControlFor` ya da `CockpitRecognition.ControlOfPart` ile kumandaya çevrilir. Kumanda vurulmadıysa: kutu merkezi `toStage` ile `click`'e `tolerance` pikselden yakın olan en yakın kumanda; yoksa `null`.

**Oturum olayları:** `Performed` → değişen kumandanın hareketi (`CheckControls` → lövye kontrolü, `StartEngine` → anahtar dizisi); `Reset` → anında soğuk poz.

**Test kokpiti** (`TestCockpitModel.cs`): `public enum TestCockpitBake { New, NoNeedles, Old }` ve `public static string WriteProject(string projectsFolder, TestCockpitBake bake)` → bir GLB yazar (her düğüme kendi kutu ağı, ölçek 1; bir gri malzeme ve adı `EmitRadioCOM1`, `emissiveFactor` (0,2, 0,9, 0,6) olan bir malzeme) ve `ProjectStore.Save` ile projeyi kaydeder; klasör adını döndürür (`test-cockpit-new` …). Overview: konum [0, 1.3, 1.1], hedef [0, 0.8, -0.6], fov 70; iki nokta (iki alan). glTF koordinatlarında (y yukarı, −z ileri) kutular, merkez / boyut (m):

| Düğüm | Merkez | Boyut | Not |
|---|---|---|---|
| Airframe | (0, 0.35, −0.6) | (1.3, 2.3, 4.2) | kabini çevreler; alt yüzü yerde (y −0.8), tekerlekler gibi |
| Airfield | (0, −0.85, −897) | (2400, 0.1, 3000) | dünya |
| HorizonHaze_far.001 | (0, 0.2, −2390) | (4000, 200, 1) | dünya |
| Hangar | (40, 4, −60) | (20, 8, 20) | dünya, uçağın dışında |
| RunwayMark | (0, −0.79, −0.6) | (18, 0.01, 2) | dünya: merkezi Airframe kutusunda ama kendisi taşıyor |
| Panel | (0, 0.75, −0.58) | (1.1, 0.35, 0.04) | |
| Seat_Left | (−0.27, 0.3, 0.05) | (0.5, 0.12, 0.5) | |
| Airspeed, Altimeter, VerticalSpeed, Tachometer, Heading, Attitude, TurnCoordinator | x −0.31, −0.13, 0.05, 0.23, −0.31, −0.13, 0.05; y 0.92 (Tachometer 0.80); z −0.552 | (0.08, 0.08, 0.01) | `New`: ibre çocukları (kutu orijinden yerel +y'ye 0,035 m, ilk açı 50°), `Heading_card`, `Attitude_card`, `TurnCoordinator_symbol` |
| ParkingBrake | (−0.255, 0.574, −0.556) | (0.06, 0.02, 0.06), +z'ye 0,03 kayık | |
| MasterSwitch | (−0.40, 0.70, −0.552) | (0.03, 0.03, 0.015) | `New`: `MasterSwitch_plate` kökü |
| FuelSelector | (0, 0.087, −0.03) | (0.03, 0.02, 0.10) | `New`: `FuelSelector_plate` kökü (0.11, 0.004, 0.11) |
| CarbHeat, Throttle, Mixture | x −0.07, −0.01, 0.05; y 0.62; z −0.552 | (0.03, 0.03, 0.06), +z'ye 0,03 kayık | `New`: `<Ad>_bushing` kökleri |
| IgnitionKey | (−0.45, 0.62, −0.552) | (0.02, 0.03, 0.03) | |
| FlapSwitch | (0.25, 0.62, −0.552) | (0.01, 0.01, 0.03) | `New`: `FlapSwitch_slot` (0.016, 0.056, 0.004), `FlapSwitch_scale` |
| TrimWheel | (−0.035, 0.30, −0.305) | (0.016, 0.14, 0.14) | |
| Yoke_Left, Yoke_Right | (∓0.238, 0.774, −0.552) | (0.28, 0.1, 0.2), +z'ye 0,1 kayık | `New`: `Yoke_Left_boot`, `Yoke_Right_boot` |
| Avionics_COM1_face.001 | (0.12, 0.70, −0.555) | (0.15, 0.04, 0.005) | `EmitRadioCOM1` malzemesi |

`NoNeedles`: `New`'in sabit parça kökleri var, ibre/kart/simge çocukları yok. `Old`: hiçbir ekli parça yok (v1 gibi).

- [ ] **Step 1: Failing tests** (`CockpitTests.cs`, `public sealed partial class StudioShellTests`; yardımcılar: `IEnumerator OpenCockpit(TestCockpitBake bake = TestCockpitBake.New, Action<string> prepare = null)` — `LoadStudio`'nun `prepare`'ıyla projeyi yazar, girişi klasör adından bulur, `OpenScene` gibi açar; `IEnumerator ClickNode(string name)` — `NursingRoomTests`'teki `ClickPart` gibi: kutu merkezini sahne noktasına çevirip `MouseMove/Down/Up` gönderir):
  - `CockpitRigBindsTheNewBakeOnly` (iki proje aynı `prepare`'da yazılır): `New` → `FindAnyObjectByType<CockpitRig>()` var; `rig.Session.Read(CockpitChecklist.EquipmentId).CockpitStep == 0`; `ClockAngle(Airspeed_needle0)` 30 (±1,5); yakıt kolunun ucu pilotun solunda; `Avionics_COM1_face.001`'in `emissiveFactor`'ı siyah; `AircraftRoots` `Airframe`, `Panel`, `Seat_Left`, `Yoke_Left`, `FuelSelector_plate`'i içerir; `Hangar`, `Airfield`, `HorizonHaze_far.001`, `RunwayMark`'ı içermez; `Show(new CockpitReadings(100, 250, 0, 270, 0, 0, 2300))` → Airspeed 180, Altimeter_needle0 90, Altimeter_needle1 9, Tachometer 45,9 (±1,5); `Pick`: IgnitionKey merkezine ışın → `"IgnitionKey"`; Mixture kutusunun 15 px yanına tıklama (ışın paneli vurur) → `"Mixture"`; `FuelSelector_plate`'e tıklama → `"FuelSelector"`; her kumandadan 60 px uzak → `null`. Sonra `Old` açılır → `CockpitRig` yok.
  - `CockpitControlsMoveWithoutTheirFixedParts`: oturumla 12 adım sırayla (çekişten önce `SetAirspeed(55)`); her adımdan 0,7 s sonra, yer değişimi `T = -rig.Forward` boyunca ölçülür: ParkingBrake +0,04 (±0,002) m (1. adım) ve 0'a döner (11. adım); Throttle < −0,02 m (10. adım); Yoke_Left +0,05 (±0,002) m (12. adım); FlapSwitch `Up` boyunca aşağı iner (7. adım). `FuelSelector_plate`, `MasterSwitch_plate`, `Throttle_bushing`, `FlapSwitch_slot`, `FlapSwitch_scale`, `Yoke_Left_boot` dünya konumu ve dönüşü değişmez (1e-5); `emissiveFactor` master'dan sonra siyah değil.
- [ ] **Step 2: Run and see it fail** — `-Filter 'Cockpit'`.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run and see it pass** — `-Filter 'Cockpit'`, sonra `-Filter 'StudioShellTests|NursingRoom'` (diğer sahneler değişmedi).
- [ ] **Step 5: Commit** — "Bind recognized cockpits: controls, needles, panel lights and clicks."

---

### Task 10: Uçuş — uçak düğümü, koşu, rota ve dünya

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/CockpitFlight.cs`
- Modify: `Assets/_Project/Desktop/Runtime/SceneForge.cs` (yalnız `Average`'ı `internal static` yapmak gerekiyorsa), `Assets/_Project/Desktop/Tests/Editor/CockpitTests.cs`

**Interfaces:**
- Consumes: `CockpitRig` (Task 9), `TakeoffRoute` (Task 5), `DetailMaterials`.
- Produces:

```csharp
public sealed class CockpitFlight
{
    public CockpitFlight(CockpitRig rig, Camera view);
    public Transform Aircraft { get; }       // "Aircraft (lesson)": Airframe bounds' bottom centre, LookRotation(Forward, Up)
    public void Begin();                     // AircraftRoots under Aircraft (world kept); world set-up
    public void Release();                   // brake released: t = 0, rolling
    public void Pull();                      // pullAt = t
    public void Advance(float deltaTime);    // while rolling: t += dt, pose from TakeoffRoute.At(t, pullAt)
    public TakeoffSample Sample { get; }     // before Release: 0 kt, heading 270, on the ground
    public bool Rolling { get; } public bool Finished { get; }
    public float Shake { get; set; }         // metres of random tremble on the aircraft per frame (0 = none)
    public void ResetToStart();              // start pose, not rolling
    public void End();                       // roots back under their parents at their world poses; world restored; node gone
}
```

- Poz: `Aircraft.position = start + Forward·Along + Right·RightMetres + Up·HeightMetres`; dönüş = başlangıç × (`Up` çevresinde heading − 270) × (burun yukarı pitch) × (sağ kanat aşağı bank).
- Dünya (`Begin`'de kurulur, `End`'de geri alınır):
  - zemin: "Cockpit ground", 40 000 × 40 000 m bir düzlem, `Airframe` kutusunun alt yüzünün 0,03 m altında; malzeme `Airfield`'ın malzemesinin kopyası, ana dokusu yok, rengi `SceneForge.Average(Airfield'ın dokusu)` (dokusu yoksa kendi rengi);
  - sis: `RenderSettings.fog = true`, Linear, 1500–12 000 m, renk = `HorizonHaze…` malzemesinin rengi (dokusu varsa ortalaması);
  - `view.farClipPlane = 15000`; adı `HorizonHaze` ile başlayan dünya kökleri gizlenir;
  - önceki sis ayarları ve far saklanır, `End` hepsini geri koyar.

- [ ] **Step 1: Failing test** — `CockpitFlightRollsClimbsAndRestores` (`New` sahne; doğrudan `new CockpitFlight(rig, host.Navigation.View)`):
  - önce her kökün ebeveyni ve dünya pozu, sis ayarları ve far kaydedilir;
  - `Begin()` → zemin ≥ 40 km, sis açık ve bitişi ≤ far ≤ zeminin yarı genişliği; `Seat(flight.Aircraft, flight.Aircraft.InverseTransformPoint(rig.Eye), 0, -8)`;
  - `Release()`, 40 s ilerletilir (0,1 s adımlarla) → `Knots == 70`, `!Airborne`, uçak yerde (Review: çekiş yok);
  - `ResetToStart()`, `Release()`, 10,5 s → `Knots` ≈ 57,75; `Pull()`; τ = 20 olana kadar → `Airframe` başlangıçtan ≥ 60 m yukarıda; kamera `Aircraft.TransformPoint(göz)`'de (1e-3); `Hangar` ve `Airfield` yerinde;
  - `Unseat(overview)`, `End()` → her kök eski ebeveyninde ve pozunda (1e-4), sis ayarları eski, far 200, "Cockpit ground" yok, haze görünür.
- [ ] **Step 2–4:** `-Filter 'Cockpit'` ile fail, implement, pass.
- [ ] **Step 5: Commit** — "Fly the cockpit along the takeoff route over a wide ground with fog."

---

### Task 11: Ders ekranı — başlangıç kartı, kontrol listesi, sınav

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/CockpitLesson.cs`, `Assets/_Project/Desktop/Runtime/DesktopCockpitLesson.cs`
- Modify: `Runtime/DesktopBootstrap.cs` (sahne yüklenince/kalkınca, `OnStagePointer`, H), `Runtime/DesktopScenePreview.cs` (`DotsShown`, hap, `SceneKeepOut`, `TogglePoints`), `Runtime/DesktopTrainingUI.cs` (`ShowPreviewLessonMenu`, hap'in Training düğmesi), `Resources/DesktopControls.uss`, `Tests/Editor/CockpitTests.cs`

**Interfaces:**
- Consumes: Task 4, 8, 9, 10.
- Produces:

```csharp
public enum CockpitPhase { Checklist, Rolling, Flying, Result }
public sealed class CockpitLesson : MonoBehaviour   // on the rig's GameObject while a lesson runs
{
    public static CockpitLesson Begin(CockpitRig rig, DesktopNavigation navigation, PikoLanguage language, bool exam);
    public CockpitRig Rig { get; } public CockpitPracticeGuide Guide { get; } public bool Exam { get; }
    public CockpitPhase Phase { get; } public CockpitFlight Flight { get; }
    public string Next { get; }                 // control of the current step; null after the pull
    public double Seconds { get; }              // since Begin or Restart
    public double? LiftOffSeconds { get; }
    public event Action Changed; public event Action Finished;
    public bool Use(string control);            // false when ignored (null, Flying, Result, rig.IsMoving(control))
    public void Restart();                      // Task 12
    public void End();                          // Task 12; here: flight.End, rig.ColdStart, Destroy(this)
}
// DesktopBootstrap (DesktopCockpitLesson.cs)
internal bool UseCockpitControl(string control);   // the tour's click: same path as a click at the control's centre
```

Davranış:
- **Başlangıç kartı** (`cockpit-card cockpit-start`): yüklü sahnenin `LoadedScene.Cockpit`'i varken ve `PreviewLayout && forge == null` iken, ders, yatak sınavı ve yatak eğitimi kartı yokken görünür. Başlık `startTitle`, alt satır `startSubtitle`, düğmeler `begin` (`cockpit-begin`, amber) ve `exam` (`cockpit-plain`). Dil, kart her kurulduğunda ve ders başlarken `PikoText.Parse(host.Settings.pikoLanguage)`'ten okunur (Settings'te dil değişince kart yeniden kurulur). `SceneKeepOut()` kartın sınırını verir (nokta kartı üstüne binmez).
- **Menü:** hap'in Training düğmesi `bedTrainings + bedExams > 0` ya da sahnede kokpit varken görünür. `ShowPreviewLessonMenu` "Training" başlığı altına `menuTraining`, "Exam" başlığı altına `menuExam` ekler (yatak dersi yokken de).
- **Başlarken:** liste ve nokta kartı kapanır; hap gizlenir (`UpdateScenePreview`); `DotsShown` ders boyunca false; çalışma alanına `cockpit-lesson`, sınavda ayrıca `cockpit-exam` sınıfı; `rig.ColdStart()`; `Flight.Begin()`; kamera 1 s'de göze süzülür (`Seat(..., yaw 0, pitch -8, seconds 1)`).
- **Ders kartı** (`cockpit-card cockpit-lesson-card`): başlık (`startTitle`/`examTitle`) ve sağında `progress` (`min(adım + 1, 12)/12`); 12 satır (`cockpit-row`: `--done` "✓ …", `--current` "▶ …", `--pending` "○ …"); sıradaki adımın cümlesi (`cockpit-current`); eğitimde ipucu (`cockpit-hint`, `Guide.Hint`); geri bildirim (`cockpit-feedback`: `Guide.Nudge` varsa o, yoksa `Guide.Feedback`); eğitimde `mistakes`; `!rig.HasNeedles` ise `readout`; altta `leaveTraining`/`leaveExam` (`cockpit-plain`). Kart `Changed` olayında yeniden yazılır.
- **Halka** (`cockpit-ring`, yalnız eğitim, Checklist ve Rolling'de): `Next`'in kutusunun ekrandaki izdüşümünün merkezinde, çapı `max(genişlik, yükseklik) + 16` px (en az 28), 2 px amber kenar, yarıçap kodda çapın yarısı, animasyon yok; kumanda ekran dışındaysa gizli.
- **Kendiliğinden bakış** (yalnız eğitim): adım değişince (ve süzülme bitince) kumandanın merkezi görüntüde x ∈ [0,06, 0,64], y ∈ [0,08, 0,92] dışındaysa `LookAt(merkez, (0.4, 0.45), 1)`; 10.–12. adımlarda `LookAt(rig.Eye + rig.Forward·10 − rig.Up·1.76, (0.5, 0.5), 1)` (panel ve pist).
- **Tıklama:** ders sürerken `OnStagePointer` sol tuşta `lesson.Use(rig.Pick(ray, nokta, toStage))` çağırır (başka hiçbir şey yapmaz); sağ tuşta `navigation.BeginHoldToLook()`.
- **H:** `TogglePoints` ders sürerken hiçbir şey yapmaz (build sürerken olduğu gibi). **Esc** dersi bitirmez (`shell.HandleEscape()` derse dokunmaz).
- **Sınav:** halka yok, kendiliğinden bakış yok, ipucu ve hata sayısı satırı yok; `.cockpit-exam .piko { display: none; }`.
- **Çık düğmesi:** `EndCockpitLesson()` → `lesson.End()`, `navigation.Unseat(project.overview)`, sınıflar kalkar, hap ve noktalar Points ayarına göre döner, başlangıç kartı görünür. Sahne değişirken ya da Home'a dönerken de çağrılır (yatak dersinin `CloseTraining()` çağrıldığı yerler).

USS (`DesktopControls.uss`):

```css
.cockpit-card { position: absolute; top: 54px; right: 16px; width: 288px; padding: 14px 16px; border-radius: 12px; border-width: 1px; border-color: rgba(242, 169, 59, 0.35); background-color: rgba(17, 16, 14, 0.94); }
.cockpit-title { font-size: 16px; -unity-font-style: bold; color: #ece7dc; }
.cockpit-subtitle, .cockpit-progress { font-size: 12px; color: #9b958a; }
.cockpit-buttons { flex-direction: row; margin-top: 12px; }
.cockpit-begin { margin: 0 8px 0 0; padding: 8px 14px; border-width: 0; border-radius: 3px; background-color: #f2a93b; color: #17130c; -unity-font-style: bold; }
.cockpit-plain { margin: 0; padding: 8px 14px; border-width: 1px; border-radius: 3px; border-color: rgba(236, 231, 220, 0.28); background-color: rgba(0, 0, 0, 0); color: #ece7dc; }
.cockpit-row { height: 18px; font-size: 12px; color: #9b958a; }
.cockpit-row--done { color: #858075; }
.cockpit-row--current { color: #ece7dc; -unity-font-style: bold; }
.cockpit-current { margin-top: 10px; font-size: 17px; -unity-font-style: bold; color: #ece7dc; white-space: normal; }
.cockpit-hint { margin-top: 6px; color: rgb(150, 228, 206); white-space: normal; }
.cockpit-feedback { margin-top: 6px; color: #f2c38b; white-space: normal; }
.cockpit-ring { position: absolute; border-width: 2px; border-color: #f2a93b; }
.cockpit-exam .piko { display: none; }
```

- [ ] **Step 1: Failing tests:**
  - `CockpitStartCardAndMenu`: `New` → kartta "Takeoff training", "12 steps · about 4 minutes", "Let's begin", "Exam"; kart sahnenin sağ yarısında, `.piko` ile çakışmaz; Editor'de gizli, Preview'da geri; hap'in Training menüsü "Training" altında "Takeoff training", "Exam" altında "Takeoff exam" gösterir; "Takeoff exam" seçilince sınav başlar (`CockpitLesson.Exam`), çıkınca kart döner. `NoNeedles` açılır, Başlayalım → kartta "Speed 0 kt · Altitude 0 ft". `Old` → `.cockpit-start` yok, hap'te Training düğmesi yok. Hemşirelik odası (`OpenScene()`) → `.cockpit-start` yok, Training menüsünde "Takeoff training" satırı yok. Başlangıç kartında ve derste "English", "Türkçe" ya da "Language" yazan hiçbir öğe yok (dil yalnız Settings'te).
  - `CockpitTrainingWalksTheChecklist`: Başlayalım → 1,2 s sonra kamera `rig.Eye`'den ≤ 0,05 m, kabinin sol yarısında (`dot(kamera − Airframe merkezi, Right) < 0`); hap gizli; görünen `.scene-dot` yok; kartta "1/12". 1.–10. adımlar: `!navigation.Looking` beklenir; `Next`'in merkezi sahnenin içinde ve kart dikdörtgeninin dışında; halka görünür ve kartla çakışmaz; kart `.piko` ile çakışmaz ve sahnenin içinde (Review 4); `ClickNode(Next)` → ilerleme bir artar. 1. adımda `ClickNode("ParkingBrake")` beklemeden iki kez → "2/12", hata yok (Review 3). 3. adımda önce `CarbHeat` → "Mistakes: 1", "That is the carb heat. Next: the fuel selector.", halka hâlâ yakıt seçicide. `host.Shell.HandleEscape()` → ders sürüyor; `TogglePoints` yansımayla çağrılır (`PointsStayWhileTheBuildPlays` gibi) → `host.Settings.showPoints` değişmez; `navigation.Captured` false. "Leave training" → kart geri gelir, `CockpitLesson` yok, kamera Overview'da (±0,05 m), hap görünür.
  - `CockpitExamHidesTheHelp`: Sınav → `cockpit-exam` sınıfı; `.piko` gizli; `.cockpit-ring` görünmez; başlık "Takeoff exam"; ipucu ve "Mistakes" satırı yok; yanlış kumanda → "Wrong control."; doğru bir adımdan sonra kamera dönüşü değişmez (< 0,5°). "Leave exam" → Piko görünür.
  - `CockpitTextsFollowTheLanguage` (Review 2): `prepare`'da `new StudioSettings { pikoLanguage = "tr" }.Save(StudioPaths.SettingsFile)` → kartta "Kalkış eğitimi", "Başlayalım", "Sınav"; derste "Park frenini çek".
- [ ] **Step 2: Run and see it fail** — `-Filter 'Cockpit'`.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run and see it pass** — `-Filter 'Cockpit'`, sonra `-Filter 'SceneScreen|StudioShellTests'` (sahne ekranı bozulmadı).
- [ ] **Step 5: Commit** — "Add the takeoff lesson's start card, checklist card and exam mode."

---

### Task 12: Kalkış, uçuş kartı, sonuç, Tekrar ve Bitir

**Files:**
- Modify: `Assets/_Project/Desktop/Runtime/CockpitLesson.cs`, `Assets/_Project/Desktop/Runtime/DesktopCockpitLesson.cs`, `Assets/_Project/Desktop/Resources/DesktopControls.uss`, `Assets/_Project/Desktop/Tests/Editor/CockpitTests.cs`

**Interfaces:**
- Consumes: Task 11'in `CockpitLesson` ve kartları.
- Produces: `Restart()` ve `End()`'in tam hali; uçuş kartı, karartma, sonuç kartı.

Davranış:
- 10. adımdan sonra fren çekiliyken `Flight.Shake = 0.0015`; koşuda `0.0008`; havalanınca 0.
- `ReleaseParkingBrake` yapılınca `Flight.Release()`, `Phase = Rolling`. Her karede (Rolling/Flying): `Flight.Advance(Time.deltaTime)`; `Session.SetAirspeed(id, round(Knots))`; `rig.Show(CockpitDials.Read(adım, Flight.Sample))`; kart yenilenir (nudge).
- `PullYoke` yapılınca `Flight.Pull()`. `Sample.Airborne` ilk kez true olunca `LiftOffSeconds = Seconds`, `Phase = Flying`; ders kartının yerine uçuş kartı (`cockpit-card cockpit-flight-card`): `Format("flightLine", round(kt), en yakın 10'a yuvarlanmış ft)` ve çıkış düğmesi.
- `Flight.Finished` → `cockpit-dim` 0,8 s'de açılır (opaklık 0 → 1, zemin `rgba(0,0,0,.55)`), `Phase = Result`, `Finished` olayı, sonuç kartı (`cockpit-card cockpit-result`, ortada, 340 px): başlık (`resultTraining` / `resultPassed` / `resultFailed`), `Format("resultTime", Duration(LiftOffSeconds))`, `Format("mistakes", n)`, `MistakeSteps`'in sıralı ve tekil her adımı için `Format("resultStep", adım + 1, Step(dil, adım))` (yoksa `resultClean`), düğmeler `again` (`cockpit-begin`) ve `finish` (`cockpit-plain`).
- **Tekrar:** oturum Reset, `Guide.Start`, `Flight.ResetToStart()`, `rig.ColdStart()`, kamera gözde (yaw 0, pitch −8, süzülmesiz), karartma kapanır, ders kartı, süre 0. Mod aynı kalır.
- **Bitir** ve çıkış: `End()` → `Flight.End()`, `rig.ColdStart()`, `Unseat(overview)`, sınıflar kalkar, başlangıç kartı döner. Sonuç kaydedilmez.
- Uçuşta ve sonuçta `Use` false döner (tıklama yok sayılır).

USS ekleri:

```css
.cockpit-dim { position: absolute; left: 0; top: 0; right: 0; bottom: 0; background-color: rgba(0, 0, 0, 0.55); opacity: 0; transition-property: opacity; transition-duration: 0.8s; }
.cockpit-dim--shown { opacity: 1; }
.cockpit-result { top: 28%; right: auto; left: 50%; width: 340px; translate: -50% 0; }
```

- [ ] **Step 1: Failing tests** (koşu ve uçuş için `Time.timeScale = 8`, `finally`'de 1):
  - `CockpitTrainingFliesToTheResult`: 1.–11. adımlar `ClickNode` ile; koşuda `ClickNode("Mixture")` → hata sayısı değişmez, "Already done. Next: the yoke."; 40 kt'ta lövye → "Too early: wait for 55 knots."; 70 kt'ta kartta "Pull now!"; lövye → `Phase == Flying`, uçuş kartı `^Takeoff · \d+ kt · \d+ ft$`; `Airframe` yükselir, kamera gözde; uçuşta `ClickNode("Mixture")` → hata sayısı değişmez; `Finished` → "Takeoff complete", "Mistakes: 2", "Step 12 · At 55 knots, pull the yoke", "Again", "Finish".
  - `CockpitExamResultAndFinishRestore`: önce köklerin ebeveyn ve pozları, far, sis, `host.Settings.showPoints` kaydedilir. Sınavda üç yanlış kumanda ve tam akış → "Exam · Not passed", "Mistakes: 3"; "Again" → "1/12", sınav sürüyor, "Mistakes" satırı yok; "Leave exam" → her kök yerinde (1e-4), far 200, sis eski, `showPoints` aynı, hap görünür, `cockpit-lesson`/`cockpit-exam` sınıfı yok, `CockpitLesson` yok, başlangıç kartı görünür.
  - `CockpitLeavingMidFlightRestoresEverything` (Review 1): uçuşun ortasında `host.GoHome(false)` → `CockpitLesson` yok, far 200, sis eski, "Cockpit ground" yok, çalan `AudioSource` yok; sahne yeniden açılınca başlangıç kartı var ve kökler ilk açılıştaki yerlerinde.
- [ ] **Step 2–4:** `-Filter 'Cockpit'` ile fail, implement, pass.
- [ ] **Step 5: Commit** — "Finish the takeoff lesson with the flight card, the result card, Again and Finish."

---

### Task 13: Motor sesi ve pervane diski

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/CockpitEngine.cs`
- Modify: `Assets/_Project/Desktop/Runtime/CockpitLesson.cs`, `Assets/_Project/Desktop/Tests/Editor/CockpitTests.cs`

**Interfaces:**
- Produces:

```csharp
public sealed class CockpitEngine : MonoBehaviour     // added by CockpitLesson.Begin, removed by End
{
    public static CockpitEngine Attach(CockpitRig rig, Transform aircraft);
    public float Rpm { get; set; }                    // 0 = stopped: silent, disc hidden
    public void Click(); public void Friction(); public void Starter(); public void GyroSpinUp();
    public AudioSource EngineSource { get; }
    public Transform PropDisc { get; }
}
```

- Sesler `AudioClip.Create` ile (44 100 Hz, mono, `EquipmentAudio`'nun yolu), hepsi 2B (`spatialBlend = 0`, kabin içi):
  - motor döngüsü 2,0 s: 33,3 Hz temel (1000 RPM'de 4 silindir) ve 1–6. harmonikler (genlik 1/n), %10 alçak geçirgen gürültü, hafif genlik dalgası; `pitch = Rpm / 1000`; ses 0,32 (1000 RPM) → 0,55 (2300 RPM);
  - marş 0,9 s: 380 → 520 Hz uğultu ve 6 Hz tıkırtı; cayro: 3 s'de 180 → 900 Hz yükselen ıslık, sonra 0,06 seste 900 Hz döngü; tık 25 ms; sürtünme 160 ms bant sınırlı gürültü.
- Bağlantılar: `MasterOn` → tık + cayro; `StartEngine` → marş, 0,9 s sonra `Rpm = 1000`; `FullThrottle` → sürtünme, 1,5 s'de 2300; düğmeler, fren, yakıt, trim → sürtünme; flap → tık.
- Pervane diski: `Aircraft`'ın çocuğu; merkez = `Airframe` ağının `Forward` boyunca en öndeki noktasının 5 cm yakınındaki köşelerin ortalaması − `Forward`·0,05; yarıçap 0,95 m; `Forward`'a bakar; malzeme `DetailMaterials.Clear(Airframe'in malzemesi, new Color(.08f, .08f, .08f, .22f), .6f, owned, "Prop disc")` ve 128 px'lik kodda çizilmiş iki kanat izi dokusu (`baseColorTexture`); saniyede 2520° döner; `Rpm > 0` iken görünür.

- [ ] **Step 1: Failing test** — `CockpitEngineSoundAndPropDisc`: eğitimde 1.–5. adımlar → `EngineSource.isPlaying` false, disk gizli; 6. adım → 1,5 s içinde çalıyor, `pitch` 1,0 (±0,05), disk görünür; 10. adım → 2 s sonra `pitch` 2,3 (±0,05); çıkış → `CockpitEngine` yok, ortam kökünün altında çalan `AudioSource` yok.
- [ ] **Step 2–4:** `-Filter 'Cockpit'` ile fail, implement, pass.
- [ ] **Step 5: Commit** — "Add the synthesized engine sound and the spinning propeller disc."

---

### Task 14: Tur, belgeler, build, kare hızı ve kullanıcının denemesi

**Files:**
- Modify: `Assets/_Project/Desktop/Runtime/DesktopHudTour.cs`, `desktop-tools/Run-HudTour.ps1`, `docs/DESKTOP_ARCHITECTURE.md`

- [ ] **Step 1: Kokpit turu** — `Run-HudTour.ps1`'in `ValidateSet`'ine `'cockpit'`; `DesktopHudTour`'a `CockpitTour`: kütüphanede klasörü `ai-pist-27` ile başlayıp `-v2` ile biten sahneyi açar ve 1440×900'de şunları çeker:
  - `cockpit-01-card`;
  - eğitim, `UseCockpitControl` ile adımlar; 3. adımdan sonra `cockpit-02-step3`; panele bakan bir kare `cockpit-02b-gauges`;
  - frenden 5 s sonra `cockpit-03-roll`; 55 kt'ta çekiş; τ = 10'da `cockpit-04-climb`; τ = 32'de `cockpit-05-turn`; `cockpit-06-result`; Bitir;
  - sınav: bir yanlış kumanda ve iki adım → `cockpit-07-exam-step`; akışın kalanı `Time.timeScale = 4` ile → `cockpit-08-exam-result`; Bitir; `done.txt`.
- [ ] **Step 2: Belgeler** — `docs/DESKTOP_ARCHITECTURE.md`'ye "Kokpit kalkış eğitimi" bölümü: Core dosyaları ve kuralları, Runtime dosyaları, tanınma, pişirme ad sözleşmesi, yeniden pişirme betiği, tur.
- [ ] **Step 3: Testler** — Core (`0 failed`); motor (`OK`); Unity tam takım arka planda (`failed="0"`; uzun hemşirelik yatak testi bilinen kararsızlık: tek başına yeniden koşturulup geçtiği görülür).
- [ ] **Step 4: Build** — `tasklist /FI "IMAGENAME eq WorkplaceStudio.exe"` ile bu build'in Studio'su kapalı; `Build-Windows.ps1` arka planda.
- [ ] **Step 5: Tur** — kullanıcıya Studio penceresinin 3–4 dakika açılacağı söylenir; `Run-HudTour.ps1 -Name cockpit-1440 -Only cockpit`. Görüntülerde bakılacaklar:
  - kart sağ üstte, Piko'nun üstünde; panel ve cam açık;
  - 3. adımda halka yakıt seçicide; 3. adımdan önce kol LEFT'te, sonra BOTH'ta;
  - ibreler 0 kt'u, Heading kartı batıyı (W / 27) gösteriyor; panel ışıkları master'dan önce sönük;
  - koşuda pist ve zemin; tırmanış ve dönüşte zemin kenarı yok, dönüşte ufuk yatık ve Heading kartı dönüyor;
  - sonuç kartı ortada; sınav adımında halka ve Piko yok; sınav sonucu.

  Bir hareketin yönü ya da ölçeği yanlışsa düzeltme `CockpitControls`'ün tablosunda (ya da `CockpitDials`'ın ilgili satırında) yapılır, `-Filter 'Cockpit'` ve tur yeniden koşar.
- [ ] **Step 6: Kare hızı** — turun `--fps-log` satırlarında ders boyunca ortalama ≤ 16,7 ms.
- [ ] **Step 7: Commit** — "Add a cockpit tour and document the takeoff training."
- [ ] **Step 8: Kullanıcı dener** — `Start-Process explorer.exe '"E:\Ders\Bitirme\ivs-takeoff\Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe"'`; kullanıcı Pist 27 v2'de eğitimi ve sınavı baştan sona birer kez yapar.

### Task 15: Gerçek modelde tur bulguları

Kapsam: `.superpowers/sdd/2026-12-14-cockpit-takeoff/task-15-brief.md` (Ruling 10). Task 14 turu "Pist 27 · v2" gerçek modelinde çalışınca, ilkel test kokpitinin göstermediği kusurlar çıktı:
- Tıklama lövyenin içinden geçer: `Pick` lövyenin arkasındaki kumandayı seçer; arkada bir şey yoksa lövye kalır (adım bilgisi kullanılmaz, sınav ipucu vermez). Eksik düğümlü kumanda atlanır.
- Uçuşta gökyüzü sis renginde düz bir renktir (siyah gök yok); `End` kameranın temizleme ayarını geri koyar.
- 12. adımın halkası küçüktür ve lövyenin kavrama yerindedir (üst yarı), diğer halkalardan büyük olmaz.
- Panel yüzleri master'dan önce koyudur (ışığın yüz rengi de kısılır).
- Motor sesi döngüsü dikişsizdir (gürültü katmanının kuyruğu başına geçirilir); gürültü payı yaklaşık %10.
- Tur sessizce `Use`'a düşmez: bir tıklama adımı ilerletmezse `failed.txt` yazar ve çıkar.

### Task 16: Keskin ve rakamlı kadran yüzleri

Spec: `docs/superpowers/specs/2026-12-14-cockpit-dials-design.md` (onaylı 2026-12-14). Neden: kullanıcının denemesinde (Task 14 Step 8) kadranlar okunmadı, 55 kt fark edilmedi.

Not: v2'nin göstergeleri pişirilmiştir (`<Gösterge>_face` düğümü ve `Dial_*` malzemesi yoktur), bu yüzden yüzler pilotun görüşündeki disklere çizilir (Ruling 13); aşağıdaki `_face`/`Dial_*` varsayımı v2'de geçerli değildir.

**Files:**
- Create: `Assets/_Project/Desktop/Core/CockpitDialFaces.cs` — her kadran türünün yüz tarifi (çentik, yay, yazı, dolgu); açılar `CockpitDials`'tan.
- Create: `Assets/_Project/Desktop/Runtime/CockpitDialPainter.cs` — tarifleri eşzamanlı olarak dokuya çizer, yüzlere koyar, `Release()` ile bırakır.
- Modify: `Assets/_Project/Desktop/Runtime/CockpitRig.cs` (bağlarken boyar; `OnDestroy`'da `gauges?.Release()` yanında bırakır), `Assets/_Project/Desktop/Tests/Editor/TestCockpitModel.cs` (`Airspeed_face` ve tanınmayan `Hobbs_face` diskleri, 256×256 dokulu kendi malzemeleriyle), `Assets/_Project/Desktop/Runtime/DesktopHudTour.cs` (çekiş anında kare), `docs/DESKTOP_ARCHITECTURE.md` (kokpit bölümüne bir paragraf).
- Test: `desktop-tests/CockpitCoreTests.cs`, `Assets/_Project/Desktop/Tests/Editor/CockpitTests.cs`.

**Interfaces:**
- Consumes:
  - `CockpitDials`'tan açılar (derece, saat 12'den saat yönünde): `Airspeed(double knots)`, `VerticalSpeed(double fpm)`, `Tachometer(double rpm)`. `VerticalSpeed` ±1900 fpm'de kırpar.
  - `CockpitRig`'in bağlama satırı `gauges = new CockpitGauges(airframe, transform, nodes, Eye, Up);` ve `nodes` (`IReadOnlyDictionary<string, Transform>`, düğüm adı → düğüm).
- Produces:
  - `public enum DialKind { Airspeed, Altimeter, VerticalSpeed, Tachometer, Heading, Attitude, TurnCoordinator, Vor, Adf, Clock, Suction, Ammeter, Fuel }`.
  - `public static class CockpitDialFaces`:
    - `public static bool TryKind(string gauge, out DialKind kind)`. Doğrudan eşleşenler: `Airspeed`, `Altimeter`, `VerticalSpeed`, `Tachometer`, `Heading`, `Attitude`, `TurnCoordinator`, `ADF`, `Clock`, `Suction`, `Ammeter`. Ayrıca `VOR1`/`VOR2` → `Vor` ve `FuelQty_Left`/`FuelQty_Right` → `Fuel`. Başka her ad `false` döner.
    - `public static DialFace Describe(DialKind kind)`.
  - `public sealed class DialFace` şu listeleri taşır: `IReadOnlyList<DialTick> Ticks`, `IReadOnlyList<DialArc> Arcs`, `IReadOnlyList<DialText> Texts` ve `IReadOnlyList<DialFill> Fills`. Kayıtlar:
    - `DialTick(double Angle, double Inner, double Outer, double Width, DialColor Color)`;
    - `DialArc(double From, double To, double Inner, double Outer, DialColor Color)`;
    - `DialText(string Text, double Angle, double Radius, double Size, bool Turned)`.
  - Tarif kuralları:
    - Yarıçap ve boyutlar yüz yarıçapının kesridir.
    - `Turned` yazının tepesi dışa bakar (yön kartı); diğer yazılar diktir.
    - `DialColor` 0–1 RGB taşır. Adlı renkler `White`, `Green`, `Yellow`, `Red`; ufkun gök ve yer renkleri de var.
    - `DialFill` şekilleri (daire, yarım daire, dikdörtgen…) yapanın kararıdır.
  - `internal sealed class CockpitDialPainter`:
    - `internal CockpitDialPainter(IReadOnlyDictionary<string, Transform> nodes)` kurulurken çizer.
    - `internal Texture2D FaceOf(string gauge)` o göstergenin yüzüne konan dokuyu döner; Studio çizmediyse `null`.
    - `internal void Release()` çizilen dokuları ve malzeme kopyalarını yok eder.

**Değerler (spec'ten):**
- **Hız:**
  - Rakamlar 40, 50, 60, 70, 80, 90, 100, 120, 140, 160, 180, 200; her biri `Airspeed(kt)` açısında.
  - Çentikler 40–200 arası her 5 kt'ta; 10'un katlarında uzun.
  - Yaylar: beyaz 40–85, yeşil 48–129, sarı 129–163. Kırmızı çentik 163'te.
  - Yazılar: "AIRSPEED" ve "KNOTS".
- **Yön kartı:** çentik her 5°'de, 10°'lerde uzun. N, 3, 6, E, 12, 15, S, 21, 24, W, 30, 33 sırasıyla 0, 30, …, 330°'de; hepsi `Turned`.
- **İrtifa:** 0–9 rakamları k × 36°'de. Çentikler her 7,2°'de (20 ft), 36°'lerde uzun. Yazılar: "ALT" ve "100 FEET".
- **Devir:**
  - Rakamlar 0, 5, …, 35; her biri `Tachometer(v × 100)` açısında.
  - Çentikler her 100 RPM'de; 500'lerde uzun.
  - Yeşil yay 2100–2700, kırmızı çentik 2700'de.
  - Yazılar: "RPM" ve "x100".
- **Dikey hız:**
  - "0", `VerticalSpeed(0)` = 270°'de.
  - 5, 10, 15 `VerticalSpeed(±n × 100)` açılarında, iki yönde.
  - "20" tek: 90°'de.
  - Yazılar: "VERTICAL SPEED" ve "100 FT/MIN".
- **Ufuk, dönüş, VOR, ADF, saat ("12:34"), Suction, Ammeter, Fuel:** bugünkü `dial_px` çiziminin aynısı (`E:\Ders\Bitirme\ai3d\output\_atelier\f237c1cb559b\scene.py`, satır 614–712), yüksek çözünürlükte. Yazısı olmayan küçük kadranlara kısa ad yazmak yapanın kararıdır.

**Çizim kuralları:**
- **Doku:** en az 1024×1024, RGB24 ya da RGBA32, mipmap'li, trilinear, aniso 8. Kenarlar yumuşak olur (kapsama hesabı ya da üst örnekleme).
- **Piksel kuralı:** `dial_px` ile aynı, çünkü modelin yüzleri onun resmine göre UV'lenmiş.
  - y yukarı.
  - Açı = atan2(x − c, y − c), derece, saat 12'den saat yönünde.
  - Yarıçap 1 = dokunun yarı genişliği.
- **Yazı:** `Resources/Fonts/BarlowSemiCondensed-Bold.ttf`, CPU'da eşzamanlı rasterleştirilir. Örneğin TextMesh Pro `TMP_FontAsset.CreateFontAsset` + `TryAddCharacters` ile okunabilir atlası örneklemek.
  - Hem EditMode testlerinde hem Windows build'inde çalışmalı.
  - UI Toolkit'in dokuya çizimi kullanılmaz, çünkü yalnız oyun döngüsünde çizer.
- **Yüzler:**
  - Çizilen resim, modelde kadran resmini taşıyan renderer'a konur: `<Gösterge>_face`. Resim kartın üstündeyse `Heading_card` ya da `Attitude_card`; gerçek modelde malzeme adı `Dial_<tür>`'dür, ona bakılır.
  - Her renderer kendi malzeme kopyasını alır; yalnız `_BaseMap`/`_MainTex` değişir.
  - Aynı türden göstergeler dokuyu paylaşabilir.
- **Süre:** bağlarken yapılan toplam çizim süresi rapora yazılır. Hedef 300 ms altıdır.

- [ ] **Step 1: Core testleri (RED)** — `CockpitCoreTests.cs`'e, dosyanın kendi biçiminde:
  - "dial kinds come from gauge names": `TryKind("Airspeed")` → `Airspeed`, `"VOR2"` → `Vor`, `"FuelQty_Left"` → `Fuel`, `"Hobbs"` → `false`;
  - "the airspeed face has a tick at 55 knots": `Ticks` içinde `Angle == CockpitDials.Airspeed(55)` (±1e-6); `"50"` `Airspeed(50)`'de, `"60"` `Airspeed(60)`'ta;
  - "the airspeed numerals are 40 to 100 by 10, then 120 to 200 by 20": `Texts`'teki rakamlar tam olarak bu küme;
  - "the heading card reads N 3 6 E 12 15 S 21 24 W 30 33": sırayla 0…330°'de, hepsi `Turned`;
  - "the tachometer is green from 2100 to 2700 and red at 2700";
  - "vertical speed reads 0 at nine o'clock and 20 at three": `"0"` 270°'de, `"20"` 90°'de.

  Koş: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .` → derleme hatası (`CockpitDialFaces` yok).
- [ ] **Step 2: `CockpitDialFaces` ve `DialFace`** (Core). Koş → `0 failed`.
- [ ] **Step 3: Unity testleri (RED)** — fikstüre `Airspeed_face.001` ve `Hobbs_face` (256×256 dokulu kendi malzemeleriyle); `CockpitTests.cs`'e:
  - `CockpitDialFacesAreDrawnSharp`: bağlanan kokpitte hız yüzünün (`Airspeed_face.001`) dokusu `FaceOf("Airspeed")`, genişliği ≥ 1024; eski 256'lık doku üstünde değil;
  - `CockpitAirspeedFaceShowsTheFiftyFiveKnotTick`: `FaceOf("Airspeed")`'te `Airspeed(55)` açısında, o çentiğin ortasındaki yarıçapta parlaklık > 0,7; `Airspeed(57.5)`'te aynı yarıçapta < 0,2;
  - `CockpitUnknownGaugeKeepsItsFace`: `Hobbs_face`'in malzemesi ve dokusu aynı;
  - `CockpitDialFacesAreReleasedWithTheRig`: rig yok edilip bir kare geçince çizilen doku `== null`.

  Koş: `-Filter 'Cockpit'` → yeni testler kırmızı.
- [ ] **Step 4: `CockpitDialPainter` ve `CockpitRig` bağlantısı.** Koş: `-Filter 'Cockpit'` → hepsi yeşil.
- [ ] **Step 5: Tur karesi ve belge** — `CockpitTour`'da çekiş anında (55 kt) panele bakan `cockpit-03b-airspeed`; `DESKTOP_ARCHITECTURE.md`'ye bir paragraf: kadranları Studio çizer; tür adından gelir; açılar `CockpitDials`'tan; tanınmayan gösterge modelin resmini korur.
- [ ] **Step 6: Tam koşular** — Core `0 failed`; Unity tam takım `failed="0"` (yatak testi kararsızlığı için Task 14 Step 3 kuralı).
- [ ] **Step 7: Build ve tur** — `Build-Windows.ps1`, sonra `Run-HudTour.ps1 -Name cockpit-1440 -Only cockpit`. Görüntülerde bakılacaklar:
  - bütün kadranlar keskin ve rakamlı;
  - `03b`'de ibre 50 ile 60 arasında;
  - başlangıçta yön kartının tepesinde W;
  - master'dan önce panel ışıkları sönük, sonra yanık; kadran yüzleri bundan etkilenmez;
  - ders boyunca ortalama kare süresi ≤ 16,7 ms.
- [ ] **Step 8: Commit** — sade İngilizce mesajlar, örneğin "Draw sharp, numbered dial faces for recognized cockpits."
