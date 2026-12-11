# Workplace Studio · Görünüm, ana sayfa ve kütüphane — Uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Studio'ya yeni kimliği, canlı sahneli ana sayfayı, tek Scenes kütüphanesini, Create/Settings/Revise pencerelerini ve sahne motorunun `revise` komutunu eklemek.

**Architecture:** Unity'siz kurallar Core'a girer ve .NET'te test edilir: kütüphane, sürüm adları, çöp, kaynak dosyaları, eylem kuralları, kamera ve kart matematiği, Piko metinleri. Arayüz `Runtime/Studio/` altında ekran ekran yeni sınıflarla kurulur. `DesktopBootstrap` 3D yükleme, eğitim, kayıt ve Piko'yu tutar; ekranlara `IStudioHost` arayüzüyle açılır. Sahne motoru (Python) tek yeni komut alır: `revise`.

**Tech Stack:** Unity 6000.6.7f1, URP, UI Toolkit (arayüz C#'ta kurulur), glTFast. Core: .NET 10, C# 9, Newtonsoft.Json. Motor: Python 3 (`E:\Ders\Bitirme\ai3d\.venv`), testler `unittest`.

**Spec:** `docs/superpowers/specs/2026-12-11-studio-look-home-library-design.md`. Her görev spec'in bir bölümüne dayanır; uygulayıcı ikisini birlikte okur. Görsel referans: `.superpowers/brainstorm/1092-1796955011/content/home-v2.html` (git dışında; tarayıcıda açılır, hareketler 2D taklittir).

## Global Constraints

- **Dal ve git:**
  - Dal `feature/studio-home`, bugünkü `feature/ai-scene-generation-report` ucundan açılır.
  - Push yok; main'e hiçbir şey gitmez.
  - Commit mesajları sade İngilizce cümleler (repodaki gibi). `Co-Authored-By` ya da "Generated with Claude Code" satırı yok.
  - Yalnız görevin dosyaları stage edilir. Repodaki ilgisiz değişikliklere dokunulmaz: URP/ProjectSettings `.asset` dosyaları ve `ClearPlasticVariant.mat`.
  - Unity'nin ürettiği `.meta` dosyaları, build onları ürettikten sonra aynı görevde commit edilir.
- **Mimari:** Core'da `UnityEngine` yok. Runtime'da tarayıcı ya da yerel sunucu yok. StreamingAssets salt okunur. Her kayıt atomik yapılır (`AtomicFile`, Görev 1). Proje içindeki yollar `LocalPaths.Resolve` ile çözülür.
- **Dil:** C# 9 (`LangVersion 9.0`), `TreatWarningsAsErrors`.
- **Arayüz metni İngilizce.** Kodun yorumları repodaki gibi Türkçe ya da İngilizce olabilir.
- **İçerik dili:** Motorun log satırları ve Claude'un katman cümleleri içerik sayılır ve bu projede değişmez (spec: Hedef dışı).
- **Renkler** (spec "Kimlik · Renk"):
  - ground `#0d0c0a`, ink `#ece7dc`, headline `#f6f1e8`;
  - on-scene `rgba(246,241,232,.88)`, on-scene-2 `rgba(246,241,232,.72)`;
  - muted `#9b958a`, dim `#858075`; bu ikisi yalnız düz zeminde kullanılır;
  - amber `#f2a93b`, on-amber `#17130c`.
  - Gradyan yok; tek istisna perde.
- **Eğriler:**
  - Kamera 2.6 sn, `cubic-bezier(.65,0,.35,1)`. C#'ta `Easing.CubicBezier` ile tam eğri kullanılır.
  - Varış ve belirme `cubic-bezier(.23,1,.32,1)`.
  - USS'te en yakın hazır eğriler: kamera benzeri geçişlerde `ease-in-out-cubic`, belirmede `ease-out-cubic`.
- **Süreler** (`StudioTheme` sabitleri, Görev 9):
  - kamera 2.6 sn; nokta bekleme 5.2 sn;
  - iris 0.7 sn; pin 1.9 sn; kütüphane 0.6 sn;
  - sis en erken 1.2 sn sonra 2.6 sn'de dağılır;
  - katman adımı 420 ms; Undo 8 sn;
  - öbür arayüz geçişleri 0.2–0.8 sn; hiçbir şey anında değişmez.
- **Sabit metinler** (aynen yazılır):
  - "Out of the frame," / "into the scene."
  - "Photograph any workplace. Walk into it. Train in it."
  - "Scenes are saved on this computer. Review world scale and training content before use."
  - "Add a fire extinguisher next to the door. Make the light warmer."
  - "Creates <title>. The current version stays."
  - "Needs the scene engine on this computer"
  - "hover to see the photo it came from"
- **Hiçbir ekranda olmayacaklar:** ekip ya da okul künyesi, "Environments", "Offline", "Exit".
- **İndirme yok:** yeni paket, yazı tipi ya da dosya indirilmez; gerekirse önce kullanıcıya sorulur. Yedek yazı tipi bu yüzden sistemdeki Segoe UI'dır.
- **API anahtarları** kaynakta, loglarda ve ekranda açıkça görünmez.
- **Pencere ve ölçü:**
  - 1280×720 ile 2560×1440 arasında düzgün görünür.
  - PanelSettings `ConstantPixelSize` kullanır.
  - Pencereye bağlı ölçüler C#'ta hesaplanır, örneğin başlık `Mathf.Clamp(width * .074f, 56, 118)`.
- **Komutlar** (repo kökünden, aksi yazmıyorsa):
  - **Core:** `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .`. Son satır `Desktop core: <n> passed, 0 failed.` olmalı.
  - **Motor:** `E:\Ders\Bitirme\ai3d` içinde `.venv\Scripts\python.exe -m unittest discover -s tests -v`. Sonuç `OK` olmalı.
  - **Unity EditMode:** `powershell -ExecutionPolicy Bypass -File desktop-tools/Test-Unity.ps1`. Çıktıda `Unity test raporu:` görünmeli.
  - **Build:** `powershell -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1`. Çıktıda `Uygulama: ...\Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe` görünmeli.
  - Unity Editor bu projeyi açık tutuyorsa EditMode testleri ve build başarısız olur. O durumda kullanıcıdan Editor'ü kapatmasını iste.
  - **Tur:** `powershell -ExecutionPolicy Bypass -File desktop-tools/Run-HudTour.ps1 -Name <ad>` (Görev 9). PNG'ler `Builds/HudTour/<ad>/` altına yazılır.
  - Tur 1–3 dakika boyunca masaüstünde bir Studio penceresi açar. Çalıştırmadan önce kullanıcıya söyle.

## Review Focus

1. **Bozuk proje klasörü.** Örnekler: geçersiz JSON, 2 MB'tan büyük `project.json`, eksik GLB. Beklenen:
   - kütüphane çökmez;
   - öğe "Needs repair" ile listelenir;
   - yalnız Open ve Delete açıktır;
   - öbür sahneler etkilenmez.

   Test: Görev 2 ve 3.
2. **Bayat `recent.json`.** Silinmiş ya da taşınmış bir klasörü, ya da açılmayan bir sahneyi gösterir. Beklenen:
   - ana sayfa sessizce sıradaki sahneye geçer;
   - o da yoksa Nursing Skills Room'a döner;
   - hata kartı çıkmaz.

   Test: Görev 2 (`HomeBackdrop`); yükleme hatasında geri dönüş Görev 10'da.
3. **Uzun ve Türkçe karakterli başlıklar.** Beklenen:
   - sürüm ve "rebuilt" adı 100 karakteri aşmaz;
   - sonek her zaman görünür;
   - var olan bir adla çakışmaz;
   - motor başlığı 60 karakterde kesmez.

   Test: Görev 3; motor sınırı Görev 8.
4. **Motor kullanılamıyor.** Durumlar: motor bulunamadı, Atelier hazır değil, durum henüz kontrol ediliyor ya da bir iş zaten sürüyor. Beklenen:
   - Rebuild, Revise ve Create'in Start düğmesi devre dışıdır ve nedenini söyler;
   - ikinci bir süreç başlamaz.

   Test: Görev 3 (`SceneActions`).
5. **Ortam değişkenindeki Gemini anahtarı.** Beklenen:
   - Settings kaydedilince `piko-ai.json`'a yazılmaz;
   - alan maskelidir.

   Test: Görev 7.

---

## Dosya haritası

**Core** (`Assets/_Project/Desktop/Core/`, .NET'te test edilir)

| Dosya | Sorumluluk |
|---|---|
| `AtomicFile.cs` | Geçici dosya + değiştir ile atomik yazma |
| `StudioPaths.cs` | Uygulama verisi, Projects, ayar, son sahneler ve küçük resim yolları; ortam değişkeniyle ezilebilir |
| `StudioSettings.cs` | `studio-settings.json` |
| `RecentScenes.cs` | `recent.json` ve sahne anahtarları (`SceneKeys`) |
| `SceneSource.cs` | `source/` klasörü ve `build.json` |
| `SourceLocator.cs` | Eski projelerin kaynaklarını motor klasöründe bulma |
| `SceneLibrary.cs` | Sahne listesi, türler, sıralama, arka plan seçimi |
| `SceneVersions.cs` | "· v2" ve "· rebuilt" adları |
| `SceneActions.cs` | Hangi eylem görünür ya da açık, nedeniyle |
| `SceneTrash.cs` | `Projects\.trash\`: taşıma, geri alma, temizleme |
| `StudioCamera.cs` | `Easing`, `CloseUpPose` |
| `StudioLayout.cs` | Ekran dikdörtgenleri, `CardPlacement`, `CurtainShade` |
| `PikoText.cs` | Piko'nun iki dilli metinleri |
| `ProjectStore.cs` *(değişir)* | `Rename` eklenir |
| `TrainingData.cs` *(değişir)* | `PikoAiConfig` dosya yolu alan yöntemler, `PikoGeminiPayload` dil parametresi |
| `SceneEngine.cs` *(değişir)* | `ReviseArguments`, `CanRevise`, `SceneJob.JobFolder` ve `Dropped` |

**Arayüz** (`Assets/_Project/Desktop/Runtime/Studio/`, ad alanı `WorkplaceStudio.Desktop`)

| Dosya | Sorumluluk |
|---|---|
| `IStudioHost.cs` | Ekranların `DesktopBootstrap`'a dar erişimi |
| `StudioTheme.cs` | Renkler, yazı tipleri, süreler, ölçü yardımcıları |
| `StudioShell.cs` | Üst çubuk, katmanlar, Esc yığını, bildirim (toast) |
| `PinLogo.cs` | Amber halka ve nokta (Painter2D) |
| `Curtain.cs` | Perde dokusu (`CurtainShade`'den) |
| `FogLayer.cs` | Açılış sisi |
| `HomeScreen.cs` | Başlık bloğu, Continue, şerit, arka plan yaşam döngüsü |
| `FilmstripItem.cs` | Şerit ve kütüphane öğesi, üzerine gelince katmanlar |
| `ThumbnailCapture.cs` | Genel görünümden 640×400 JPG |
| `PinTransition.cs` | Pin biçimli geçiş |
| `HomeTour.cs` | Nokta turu durum makinesi |
| `PointCard.cs` | Nokta kartı ve bağlantı çizgisi |
| `SceneSnapshot.cs` | Kart arkası için tek kare bulanık kopya |
| `ScenesLibrary.cs` | Açılır kütüphane, arama, eylemler |
| `IrisWindow.cs` | Daire açılan pencere tabanı |
| `CreateWindow.cs`, `SettingsWindow.cs`, `ReviseWindow.cs` | Pencereler |
| `WindowsFileDrop.cs` | Windows'tan dosya sürükle-bırak (yalnız player) |

**Diğer dosyalar**

- `Runtime/DesktopStudioHost.cs` (yeni): `DesktopBootstrap`'ın `IStudioHost` uygulaması (partial).
- Değişenler: `DesktopBootstrap.cs`, `DesktopPhotoScene.cs`, `DesktopHudTour.cs`, `DesktopNavigation.cs`, `PikoPortrait.cs`.
- `Resources/Studio.uss` (yeni), `Resources/DesktopControls.uss` (yeniden renk).
- `Resources/StudioThumbnails/<environmentId>.jpg`: üç ekip sahnesinin hazır küçük resmi.
- Testler:
  - `desktop-tests/StudioCoreTests.cs` (yeni);
  - `Tests/Editor/StudioShellTests.cs` (yeni);
  - `Tests/Editor/NursingRoomTests.cs` (değişir).
- `desktop-tools/Run-HudTour.ps1` (yeni).

**Motor** (çalışma kopyası `E:\Ders\Bitirme\ai3d`; aynı dosyalar repoda `ai-scene-generator/` altına kopyalanır)

- `web/revise.py` ve `web/atelier_revise_brief.md` (yeni).
- Değişenler: `web/atelier.py`, `web/jobs.py`, `web/engine.py`, `blender/to_studio.py`, `blender/atelier.py`, `web/README.md` (yalnız repo kopyası).
- `tests/test_revise.py` (yeni).

**USS sınıfları** (testler ve tur bunlara dayanır): `studio-topbar`, `topbar-link`, `topbar-settings`, `studio-home`, `home-hero`, `headline-line`, `home-motto`, `home-new`, `home-continue`, `home-strip`, `strip-all`, `scene-item`, `scene-placeholder`, `fog`, `curtain`, `point-card`, `scenes-sheet` (açıkken `open`), `library-search`, `library-grid`, `item-actions`, `item-menu`, `iris` (açıkken `open`), `create-window`, `settings-window`, `revise-window`, `pin-transition`, `toast`.

`scene-item` öğesinin `name` değeri sahnenin `environmentId`'sidir.

---

## Aşama A · Core

### Task 0: Dal ve belgeler

**Files:** Commit: `docs/superpowers/specs/2026-12-11-studio-look-home-library-design.md`, `docs/superpowers/plans/2026-12-11-studio-look-home-library.md`, `.gitignore`

- [ ] **Step 1:** `git switch -c feature/studio-home`
- [ ] **Step 2:** `git status --short` yalnız beklenen değişiklikleri göstermeli: bu üç dosya ve ilgisiz `.asset`/`.mat` dosyaları.
- [ ] **Step 3: Commit**

```bash
git add .gitignore docs/superpowers/specs/2026-12-11-studio-look-home-library-design.md docs/superpowers/plans/2026-12-11-studio-look-home-library.md
git commit -m "Design and plan for the new Studio look, home and scene library"
```

### Task 1: Test düzeni, atomik yazma, yollar, ayarlar, son sahneler

**Files:**
- Modify: `desktop-tests/Program.cs`:
  - `static class Program` → `static partial class Program`;
  - `Main`'de sözdizimi testinden önce `StudioCoreTests();` çağrılır.
- Create: `desktop-tests/StudioCoreTests.cs`. İçinde `static partial class Program { static void StudioCoreTests() { … } }` var. Sonraki bütün Core testleri buraya eklenir; `Test`, `Check`, `Reject`, `Sample()`, `temporary` ve `model` paylaşılır.
- Create: `Core/AtomicFile.cs`, `Core/StudioPaths.cs`, `Core/StudioSettings.cs`, `Core/RecentScenes.cs`

**Interfaces:**
- Produces:
  - `AtomicFile.WriteAllText(string path, string text)`:
    - UTF-8, BOM yok;
    - geçici dosya aynı klasörde yazılır, `Flush(true)` yapılır;
    - dosya varsa `File.Replace(temp, path, null)`, yoksa `File.Move`;
    - hata olursa geçici dosya silinir.
  - `StudioPaths`:
    - `const string DataVariable = "WORKPLACE_STUDIO_DATA"`, `ProjectsVariable = "WORKPLACE_STUDIO_PROJECTS"`;
    - `DataRoot`: ortam değişkeni, yoksa `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`;
    - `Projects`: `ProjectsVariable`, yoksa `DataRoot\Projects`;
    - `SettingsFile`, `RecentFile` (`DataRoot` altında `studio-settings.json`, `recent.json`);
    - `Thumbnails` (`DataRoot\Thumbnails`);
    - `TeamThumbnail(string environmentId)`.
  - `StudioSettings`:
    - alanlar: `string defaultMode = "atelier"`, `bool playBuild = true`, `bool tourHome = true`, `bool reduceMotion = false`, `string pikoLanguage = "en"`;
    - `static StudioSettings Load(string file)`: dosya yoksa ya da bozuksa varsayılanlar; tanınmayan değer yalnız o alanı varsayılana döndürür;
    - `void Save(string file)`.
  - `RecentScenes`:
    - `const int Max = 50`;
    - `IReadOnlyList<string> Keys` (en yeni önde), `string Last`;
    - `DateTime? Opened(string key)`, `void Touch(string key, DateTime utc)`, `void Forget(string key)`;
    - `static RecentScenes Load(string file)`, `void Save(string file)`.
  - `SceneKeys`:
    - `Team(string environmentId)` → `"team:<id>"`;
    - `Folder(string path)` → `"folder:" + Path.GetFullPath(path).TrimEnd('\\', '/')`;
    - anahtarlar `StringComparer.OrdinalIgnoreCase` ile karşılaştırılır.

- [ ] **Step 1: Write the failing tests** (`StudioCoreTests.cs`)

```csharp
Test("studio settings fall back to defaults when missing, corrupt or unknown", () =>
{
    var file = Path.Combine(temporary, "settings.json");
    var s = StudioSettings.Load(file);
    Check(s.defaultMode == "atelier" && s.playBuild && s.tourHome && !s.reduceMotion && s.pikoLanguage == "en");
    File.WriteAllText(file, "{not json"); Check(StudioSettings.Load(file).pikoLanguage == "en");
    File.WriteAllText(file, "{\"defaultMode\":\"cloud\",\"pikoLanguage\":\"de\",\"reduceMotion\":true}");
    s = StudioSettings.Load(file); Check(s.defaultMode == "atelier" && s.pikoLanguage == "en" && s.reduceMotion);
    new StudioSettings { defaultMode = "fast", pikoLanguage = "tr", tourHome = false }.Save(file);
    s = StudioSettings.Load(file); Check(s.defaultMode == "fast" && s.pikoLanguage == "tr" && !s.tourHome && s.playBuild);
});
Test("recent scenes keep the newest first without duplicates, capped at 50", () =>
{
    var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc); var recent = new RecentScenes();
    recent.Touch("team:a", t); recent.Touch("folder:C:\\P\\x", t.AddMinutes(1)); recent.Touch("TEAM:A", t.AddMinutes(2));
    Check(recent.Last == "team:a" && recent.Keys.Count == 2 && recent.Opened("folder:C:\\P\\x") == t.AddMinutes(1));
    for (int i = 0; i < 60; i++) recent.Touch("team:" + i, t.AddHours(i));
    Check(recent.Keys.Count == RecentScenes.Max && recent.Last == "team:59");
    var file = Path.Combine(temporary, "recent.json"); recent.Save(file);
    Check(RecentScenes.Load(file).Keys.SequenceEqual(recent.Keys));
    File.WriteAllText(file, "[]garbage"); Check(RecentScenes.Load(file).Keys.Count == 0);
    Check(SceneKeys.Folder(temporary + "\\") == SceneKeys.Folder(temporary));
});
Test("atomic writes replace the file and leave nothing behind", () =>
{
    var folder = Path.Combine(temporary, "atomic"); Directory.CreateDirectory(folder); var file = Path.Combine(folder, "a.json");
    AtomicFile.WriteAllText(file, "one"); AtomicFile.WriteAllText(file, "two");
    Check(File.ReadAllText(file) == "two" && Directory.GetFiles(folder).Length == 1);
});
```

- [ ] **Step 2:** Run Core tests. Beklenen: derleme hatası (`StudioSettings`, `RecentScenes`, `SceneKeys`, `AtomicFile` yok).
- [ ] **Step 3:** Implement the four Core files with the signatures above. JSON için Newtonsoft kullan (`TrainingJson.Write` ile aynı ayarlar uygundur). `RecentScenes` dosyada `[{ "key": …, "openedUtc": … }]` dizisi olarak durur.
- [ ] **Step 4:** Run Core tests. Beklenen: `0 failed`.
- [ ] **Step 5: Commit** — `git add desktop-tests/Program.cs desktop-tests/StudioCoreTests.cs Assets/_Project/Desktop/Core/AtomicFile.cs Assets/_Project/Desktop/Core/StudioPaths.cs Assets/_Project/Desktop/Core/StudioSettings.cs Assets/_Project/Desktop/Core/RecentScenes.cs` · `git commit -m "Core: studio paths, settings and recent scenes with atomic writes"`

### Task 2: Kaynak dosyaları ve sahne kütüphanesi

**Files:**
- Create: `Core/SceneSource.cs`, `Core/SourceLocator.cs`, `Core/SceneLibrary.cs`
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Consumes: `AtomicFile`, `RecentScenes`, `SceneKeys` (Görev 1); `TrainingJson`, `LocalPaths`, `GlbFiles`, `SceneStage` (mevcut).
- Produces:
  - `SceneBuildRecord`:
    - `int formatVersion = 1`;
    - `string mode` (`"atelier"` | `"fast"`), `DateTime createdUtc`, `string request = ""`;
    - `List<string> photos`: proje klasörüne göre, örneğin `"source/photo.jpg"`;
    - `List<SceneStageRecord> stages`: her öğede `int number; string name, voice`;
    - `int version = 1`;
    - `string derivedFrom`: önceki projenin `id`'si;
    - `string atelierJob`.
  - `SceneJobSources`:
    - `string Mode, Request, JobId, JobFolder, DerivedFrom`;
    - `int Version = 1`;
    - `IReadOnlyList<string> Photos`;
    - `IReadOnlyList<SceneStage> Stages`.
  - `SceneSource`:
    - `const string Folder = "source"`;
    - `SceneBuildRecord Read(string projectFolder)`: yoksa ya da bozuksa `null`;
    - `void Write(string projectFolder, SceneBuildRecord r)`;
    - `string Photo(string projectFolder)`: `source/photo.(jpg|jpeg|png|webp)`, yoksa `null`;
    - `IReadOnlyList<string> Photos(string projectFolder)`: photo, photo-2, photo-3 … sırayla;
    - `IReadOnlyList<string> Stages(string projectFolder)`: var olan `stage-1..7.jpg`;
    - `string ScenePy(string projectFolder)`;
    - `void SaveFromJob(string projectFolder, SceneJobSources s)`.
  - `SourceLocator`:
    - `SceneJobSources Find(string engineRoot, TrainingProject project)`: bulamazsa `null`;
    - `bool Backfill(string projectFolder, TrainingProject project, string engineRoot)`: sonunda `source/photo.*` varsa `true`.
  - `enum SceneKind { Team, Atelier, Fast, Imported }`
  - `SceneEntry` (alanlar):
    - `string Key, Title, EnvironmentId, ProjectId`;
    - `SceneKind Kind`;
    - `string Folder`: ekip sahnesinde `null`;
    - `int Points, Areas, Version`;
    - `DateTime? LastOpenedUtc`; `DateTime ChangedUtc`;
    - `string Thumbnail, SourcePhoto`;
    - `IReadOnlyList<string> Stages`;
    - `string Problem`: okunamıyorsa dolu;
    - `bool IsUserScene => Folder != null`.
  - `SceneLibrary`:
    - `List<SceneEntry> Build(IReadOnlyList<TrainingProject> team, string projectsDirectory, RecentScenes recent, string thumbnailsDirectory)`;
    - `SceneKind KindOf(TrainingProject p, SceneBuildRecord record, ISet<string> teamIds)`;
    - `string Ago(DateTime thenUtc, DateTime nowUtc)`.
  - `HomeBackdrop.Choose(RecentScenes recent, IReadOnlyList<SceneEntry> scenes) -> SceneEntry`
  - `const string NursingKey = "team:nursing-skills-room"`

**Kurallar** (spec "Veri ve dosyalar"):

- **`SaveFromJob`:**
  - Fotoğraflar `source/photo.<uzantı>`, `photo-2.<uzantı>` … olarak kopyalanır.
  - `SceneStage.ImagePath` → `source/stage-<n>.jpg`.
  - `JobFolder/scene.py` varsa `source/scene.py`.
  - Sonra `build.json` yazılır: `createdUtc = DateTime.UtcNow`, `stages` aşamaların `Number/Name/Voice`'undan.
  - Var olan dosyanın üzerine yazılmaz.
- **`SourceLocator.Find`, Atelier projesi:**
  - `environmentId` `-atolye-([0-9a-f]{6})$` ile biter.
  - `engineRoot/output/_atelier/` içinde bu önekle başlayan klasörlere bakılır.
  - `out/scene.glb`'si varsa ve SHA-256'sı `project.modelSha256` ile eşleşiyorsa o klasör seçilir. Eşleşen yoksa ve tek aday varsa o seçilir. Birden çok aday varsa hiçbiri seçilmez.
  - Toplananlar: `photo.jpg`, `scene.py`, `request.txt` (`(boş)` ise boş istek) ve `stages/1..7.jpg`.
  - `Mode = "atelier"`, `JobId` klasör adıdır.
- **`SourceLocator.Find`, Fast projesi:**
  - `engineRoot/output/<environmentId>/ai_report.json` içindeki `photo` alanı okunur.
  - Dosya `output/_uploads/<photo>` ya da `samples/<photo>` altında aranır.
  - Ad bir yol parçası içeriyorsa (`/`, `\`, `..`) reddedilir.
  - `Mode = "fast"`.
- **`SceneLibrary.Build`:**
  - `.` ile başlayan klasörler atlanır, `.trash` dahil.
  - `project.json` olmayan klasörler atlanır.
  - Okuma: 2 MB sınırı, sonra `TrainingJson.Read`.
  - `Problem` değerleri:
    - JSON hatası → `"Needs repair: <mesaj>"`;
    - model dosyası yok → `"Needs repair: the model file is missing"`.
  - Problemli öğe yine listelenir; `Title` klasör adıdır.
  - `Thumbnail`:
    - kullanıcı sahnesinde `<klasör>/thumbnail.jpg`;
    - ekip sahnesinde `thumbnailsDirectory/<environmentId>.jpg`;
    - dosya yoksa `null`.
  - `Version = record?.version ?? SceneVersions.VersionOf(title)`. `SceneVersions` Görev 3'te gelir; o zamana kadar 1 kullanılır ve Görev 3 bunu bağlar.
  - Sıralama:
    - anahtar `max(LastOpenedUtc, kullanıcı sahnesinde ChangedUtc)`, büyükten küçüğe;
    - hiç açılmamış ekip sahneleri en sonda, katalog sırasıyla.
- **`KindOf`:**
  - `record.mode` varsa ondan.
  - Yoksa `attribution.author` "Claude" içeriyorsa → Atelier.
  - "Yerel AI" ya da "Local AI" içeriyorsa → Fast.
  - `environmentId` ekip kimliklerindense → Team (kullanıcı kopyası).
  - Hiçbiri değilse → Imported.
- **`HomeBackdrop.Choose`:**
  - `recent` sırasıyla, listede bulunan ve `Problem`'i olmayan ilk sahne;
  - yoksa `NursingKey`;
  - o da yoksa ilk ekip sahnesi.
- **`Ago`:**
  - <1 dk → "just now";
  - <60 dk → "5 min ago";
  - <24 sa → "2 h ago";
  - dün → "yesterday";
  - <7 gün → "3 days ago";
  - daha eski → "12 Dec" (`d MMM`, InvariantCulture).

- [ ] **Step 1: Write the failing tests.** Yardımcı: `static string UserProject(string projects, string name, Action<TrainingProject> edit)`. Bir `Sample()` projesini düzenler ve `ProjectStore.Save` ile `projects/name` altına yazar.

```csharp
Test("job sources are copied into source/ with a build record", () => { /* photo.jpeg + extra.png + 7 stage files + job/scene.py */
    // SaveFromJob(dir, new SceneJobSources { Mode="atelier", Request="Add a lamp", JobId="abc", JobFolder=job, Photos=new[]{p1,p2}, Stages=stages })
    Check(File.Exists(Path.Combine(dir, "source", "photo.jpeg")) && File.Exists(Path.Combine(dir, "source", "photo-2.png")));
    Check(SceneSource.Stages(dir).Count == 7 && SceneSource.ScenePy(dir) != null);
    var r = SceneSource.Read(dir); Check(r.mode == "atelier" && r.request == "Add a lamp" && r.photos.SequenceEqual(new[] { "source/photo.jpeg", "source/photo-2.png" }) && r.stages[2].voice == stages[2].Voice);
});
Test("a missing or corrupt build record reads as null and the project still opens", () => { /* write garbage build.json */
    Check(SceneSource.Read(dir) == null); ProjectStore.Open(dir);
});
Test("old atelier projects find their job folder by id suffix and model digest", () => {
    // engine/output/_atelier/40d1ab000001 (out/scene.glb = other bytes) and 40d1ab000002 (out/scene.glb = model bytes)
    var found = SourceLocator.Find(engine, ProjectWith(environmentId: "ai-oda-atolye-40d1ab", sha: GlbFiles.Sha256(model)));
    Check(found.JobId == "40d1ab000002" && found.Mode == "atelier" && found.Stages.Count == 7 && found.Request == "Make it warmer");
});
Test("old fast projects find their photo through ai_report.json and reject paths", () => {
    Check(SourceLocator.Find(engine, ProjectWith(environmentId: "ai-arena-ee3fe7")).Photos[0].EndsWith("1796748343_40721119.jpeg"));
    // ai_report.json {"photo":"..\\evil.jpg"} → null
});
Test("backfill fills an empty source folder and never overwrites", () => {
    Check(SourceLocator.Backfill(dir, project, engine) && SceneSource.Photo(dir) != null);
    File.WriteAllText(SceneSource.Photo(dir), "kept"); SourceLocator.Backfill(dir, project, engine);
    Check(File.ReadAllText(SceneSource.Photo(dir)) == "kept");
});
Test("scene library lists team and user scenes with kinds, counts and newest first", () => {
    // projects: atelier (author "Claude + Blender 5.2 (prosedürel)"), fast ("Yerel AI (Depth Anything V2)"), imported (no attribution),
    // copy (environmentId = a team id), ".trash/old", "empty" (no project.json); recent: fast opened most recently
    var list = SceneLibrary.Build(team, projects, recent, thumbs);
    Check(list[0].Kind == SceneKind.Fast);
    Check(list.Count(e => e.IsUserScene) == 4 && !list.Any(e => e.Folder != null && e.Folder.Contains(".trash")));
    Check(list.Single(e => e.Title == "Copy").Kind == SceneKind.Team && list.Single(e => e.Title == "Copy").IsUserScene);
    Check(list.Last().Kind == SceneKind.Team && list.Last().Folder == null && list.Last().LastOpenedUtc == null);
    Check(list.Single(e => e.Kind == SceneKind.Atelier).Points == Sample().editor.hotspots.Count);
});
Test("a broken project is listed as needing repair and the others still load", () => {
    // folders: invalid JSON, 3 MB project.json, model file deleted, one valid project
    var list = SceneLibrary.Build(team, projects, new RecentScenes(), thumbs);
    Check(list.Count(e => e.Problem != null && e.Problem.StartsWith("Needs repair")) == 3 && list.Any(e => e.Problem == null && e.IsUserScene));
});
Test("home backdrop skips missing and broken recent scenes, then falls back to the nursing room", () => {
    recent.Touch("folder:C:\\gone", t2); recent.Touch(SceneKeys.Folder(broken), t3);
    Check(HomeBackdrop.Choose(recent, list).Key == HomeBackdrop.NursingKey);
    recent.Touch(SceneKeys.Folder(valid), t4); Check(HomeBackdrop.Choose(recent, list).Folder == valid);
});
Test("relative times read naturally", () => {
    var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
    Check(SceneLibrary.Ago(now.AddSeconds(-20), now) == "just now" && SceneLibrary.Ago(now.AddMinutes(-5), now) == "5 min ago");
    Check(SceneLibrary.Ago(now.AddHours(-2), now) == "2 h ago" && SceneLibrary.Ago(now.AddDays(-1), now) == "yesterday");
    Check(SceneLibrary.Ago(now.AddDays(-3), now) == "3 days ago" && SceneLibrary.Ago(now.AddDays(-30), now) == "11 Nov");
});
```

- [ ] **Step 2:** Run Core tests. Beklenen: derleme hatası (tipler yok).
- [ ] **Step 3:** Implement `SceneSource.cs`, `SourceLocator.cs`, `SceneLibrary.cs` with the rules above.
- [ ] **Step 4:** Run Core tests. Beklenen: `0 failed`.
- [ ] **Step 5: Commit** — `git commit -m "Core: scene sources, old-project source lookup and the scene library"` (yalnız üç Core dosyası ve test dosyası).

### Task 3: Sürüm adları ve eylem kuralları

**Files:**
- Create: `Core/SceneVersions.cs`, `Core/SceneActions.cs`
- Modify: `Core/SceneLibrary.cs` (`Version` artık `SceneVersions.VersionOf` kullanır)
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Produces:
  - `SceneVersions`:
    - `const int MaxTitle = 100`;
    - `int VersionOf(string title)`: `"X · v3"` → 3, aksi halde 1;
    - `string BaseOf(string title)`: `" · vN"` ve `" · rebuilt( N)?"` atılır;
    - `string Next(string title, IEnumerable<string> existing)`: bu tabanla var olan en yüksek sürüm + 1;
    - `string Rebuilt(string title, IEnumerable<string> existing)`: `"X · rebuilt"`, sonra `"X · rebuilt 2"` …
    - Sonuç 100 karakteri aşarsa taban kırpılır ve sonuna "…" eklenir; sonek korunur.
  - `EngineState`: `bool Found, Checked, AtelierReady, JobRunning`.
  - `enum SceneAction { Open, WatchBuild, Revise, EditPoints, Rebuild, Rename, Delete }`
  - `ActionState`: `SceneAction Action; bool Visible, Enabled; string Reason`.
  - `SceneActions.For(SceneEntry e, EngineState engine) -> IReadOnlyList<ActionState>`: her eylem için bir öğe, enum sırasıyla.

**Kurallar** (spec "Eylemler", "Ne zaman var"):

- **Problemli öğe:** yalnız Open (açık) ve, kullanıcı sahnesiyse, Delete (açık) görünür.
- **Open, WatchBuild, EditPoints:** her zaman görünür ve açık.
- **Rename ve Delete:** yalnız `IsUserScene` iken.
- **Revise:**
  - görünür: `Kind` Atelier ya da Fast, `IsUserScene` ve `SourcePhoto != null`;
  - açık: `Found && Checked && AtelierReady && !JobRunning`.
- **Rebuild:**
  - görünür: `SourcePhoto != null && Found`;
  - açık: `Checked && !JobRunning`, ayrıca Atelier sahnesinde `AtelierReady`.
- **Neden metinleri** (ilk uyan yazılır):
  1. `!Found || (Checked && !AtelierReady)` → "Needs the scene engine on this computer";
  2. `!Checked` → "Checking the scene engine…";
  3. `JobRunning` → "Another scene is being built."

- [ ] **Step 1: Write the failing tests**

```csharp
Test("version titles count up from the highest existing version", () =>
{
    Check(SceneVersions.Next("Öğrenci Odası", new string[0]) == "Öğrenci Odası · v2");
    Check(SceneVersions.Next("Öğrenci Odası · v2", new[] { "Öğrenci Odası", "Öğrenci Odası · v2", "Öğrenci Odası · v3" }) == "Öğrenci Odası · v4");
    Check(SceneVersions.VersionOf("Arena · v12") == 12 && SceneVersions.BaseOf("Arena · v12") == "Arena" && SceneVersions.VersionOf("Arena") == 1);
    Check(SceneVersions.Rebuilt("Arena", new[] { "Arena · rebuilt" }) == "Arena · rebuilt 2");
});
Test("version titles stay within 100 characters and keep their suffix", () =>
{
    var title = new string('ş', 100);
    var next = SceneVersions.Next(title, new string[0]); var rebuilt = SceneVersions.Rebuilt(title, new string[0]);
    Check(next.Length <= 100 && next.EndsWith("… · v2") && rebuilt.Length <= 100 && rebuilt.EndsWith("… · rebuilt"));
});
Test("scene actions follow the kind, the sources and the engine", () =>
{
    ActionState A(SceneEntry e, EngineState s, SceneAction a) => SceneActions.For(e, s).Single(x => x.Action == a);
    var ready = new EngineState { Found = true, Checked = true, AtelierReady = true };
    var atelier = new SceneEntry { Kind = SceneKind.Atelier, Folder = "C:\\P\\a", SourcePhoto = "C:\\P\\a\\source\\photo.jpg" };
    var team = new SceneEntry { Kind = SceneKind.Team };
    Check(A(atelier, ready, SceneAction.Revise).Enabled && A(atelier, ready, SceneAction.Rebuild).Enabled);
    Check(!A(team, ready, SceneAction.Revise).Visible && !A(team, ready, SceneAction.Delete).Visible && A(team, ready, SceneAction.WatchBuild).Enabled);
    var off = new EngineState { Found = true, Checked = true, AtelierReady = false };
    Check(A(atelier, off, SceneAction.Revise) is var r && r.Visible && !r.Enabled && r.Reason == "Needs the scene engine on this computer");
    Check(!A(atelier, new EngineState(), SceneAction.Rebuild).Visible && A(atelier, new EngineState(), SceneAction.Revise).Reason == "Needs the scene engine on this computer");
    Check(A(atelier, new EngineState { Found = true }, SceneAction.Revise).Reason == "Checking the scene engine…");
    Check(A(atelier, new EngineState { Found = true, Checked = true, AtelierReady = true, JobRunning = true }, SceneAction.Revise).Reason == "Another scene is being built.");
    Check(!A(new SceneEntry { Kind = SceneKind.Imported, Folder = "C:\\P\\i" }, ready, SceneAction.Revise).Visible);
    var broken = new SceneEntry { Kind = SceneKind.Fast, Folder = "C:\\P\\b", Problem = "Needs repair: x" };
    Check(SceneActions.For(broken, ready).Where(x => x.Visible).Select(x => x.Action).SequenceEqual(new[] { SceneAction.Open, SceneAction.Delete }));
});
```

- [ ] **Step 2:** Run Core tests → derleme hatası.
- [ ] **Step 3:** Implement `SceneVersions.cs` and `SceneActions.cs`. Bağla: `SceneLibrary.Build` içinde `Version`.
- [ ] **Step 4:** Run Core tests → `0 failed`.
- [ ] **Step 5: Commit** — `git commit -m "Core: version titles and scene action rules"`

### Task 4: Çöp ve yeniden adlandırma

**Files:**
- Create: `Core/SceneTrash.cs`
- Modify: `Core/ProjectStore.cs` (`Rename` eklenir)
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Produces:
  - `SceneTrash`:
    - `const string FolderName = ".trash"`;
    - `string Move(string projectsDirectory, string sceneFolder, string openFolder, DateTime utc)`:
      - hedef `<projects>\.trash\<ad>@<yyyyMMddTHHmmssZ>`;
      - `sceneFolder == openFolder` ise ya da klasör `projectsDirectory`'nin doğrudan alt klasörü değilse `InvalidOperationException` atar;
    - `string Restore(string trashedFolder, string projectsDirectory)`: özgün ad doluysa `<ad>-restored`; dönen değer geri gelen klasör;
    - `int Purge(string projectsDirectory, DateTime utcNow, TimeSpan maxAge)`: yalnız soneki ayrıştırılabilen klasörlere dokunur; silinen sayısını döner.
  - `ProjectStore.Rename(string directory, string title)`:
    - `project.json`'u okur ve doğrular;
    - yalnız `title` değişir;
    - `TrainingValidation.Text(title, 100, "Project name")`;
    - bugünkü `Save` gibi geçici dosya + `File.Replace(…, project.previous.json)` ile atomik yazar.

- [ ] **Step 1: Write the failing tests**

```csharp
Test("delete moves a scene to the trash and undo brings it back", () =>
{
    var trashed = SceneTrash.Move(projects, folder, null, t);
    Check(!Directory.Exists(folder) && Path.GetDirectoryName(trashed) == Path.Combine(projects, ".trash") && trashed.EndsWith("@20261201T000000Z"));
    Check(SceneTrash.Restore(trashed, projects) == folder && File.Exists(Path.Combine(folder, "project.json")));
});
Test("the open scene and folders outside Projects cannot be deleted", () =>
{
    Reject(() => SceneTrash.Move(projects, folder, folder, t));
    Reject(() => SceneTrash.Move(projects, temporary, null, t));
    Reject(() => SceneTrash.Move(projects, Path.Combine(folder, "assets"), null, t));
});
Test("restoring next to a new folder with the same name keeps both", () =>
{
    var trashed = SceneTrash.Move(projects, folder, null, t); Directory.CreateDirectory(folder);
    Check(SceneTrash.Restore(trashed, projects) == folder + "-restored");
});
Test("purge removes only trash older than 30 days", () =>
{
    SceneTrash.Move(projects, oldFolder, null, t.AddDays(-31)); SceneTrash.Move(projects, newFolder, null, t.AddDays(-2));
    Directory.CreateDirectory(Path.Combine(projects, ".trash", "no-stamp"));
    Check(SceneTrash.Purge(projects, t, TimeSpan.FromDays(30)) == 1 && Directory.GetDirectories(Path.Combine(projects, ".trash")).Length == 2);
});
Test("rename writes only the title, atomically, and validates it", () =>
{
    var before = TrainingJson.Read<TrainingProject>(File.ReadAllText(Path.Combine(dir, "project.json")));
    ProjectStore.Rename(dir, "Yeni ad · v2"); var after = ProjectStore.Open(dir);
    Check(after.title == "Yeni ad · v2"); before.title = after.title; Check(TrainingJson.Write(before) == TrainingJson.Write(after));
    Check(File.Exists(Path.Combine(dir, "project.previous.json")));
    Reject(() => ProjectStore.Rename(dir, "  ")); Reject(() => ProjectStore.Rename(dir, new string('x', 101)));
});
```

- [ ] **Step 2:** Run → derleme hatası. **Step 3:** Implement. **Step 4:** Run → `0 failed`.
- [ ] **Step 5: Commit** — `git commit -m "Core: recoverable scene trash and atomic rename"`

### Task 5: Kamera ve yerleşim matematiği

**Files:**
- Create: `Core/StudioCamera.cs`, `Core/StudioLayout.cs`
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Produces:
  - `Easing`:
    - `float CubicBezier(float x1, float y1, float x2, float y2, float t)`: t için x'ten parametre bulunur (Newton, gerekirse ikiye bölme), y döner;
    - `float Camera(float t)` = `CubicBezier(.65f, 0, .35f, 1, t)`;
    - `float Arrive(float t)` = `CubicBezier(.23f, 1, .32f, 1, t)`.
  - `CloseUpPose`:
    - `Pose For(float[] point, Pose areaCamera, Pose fallbackEye)`;
    - `Pose Framed(Pose pose, float viewportX, float viewportY, float aspect)`;
    - `(float x, float y) Project(Pose pose, float[] point, float aspect)`.
    - Hepsi kaynak koordinatlarında çalışır: sağ elli, Y yukarı.
    - Kamera sağı `cross(forward, up)`.
    - Görüntü koordinatı (0,0) sol üst, (1,1) sağ alt.
    - `fovDegrees` dikey açıdır.
  - Yerleşim tipleri:
    - `readonly struct ScreenPoint(float X, float Y)`, `ScreenSize(float Width, float Height)`;
    - `ScreenRect(float X, float Y, float Width, float Height)`: `Right`, `Bottom`, `Intersects(ScreenRect)`, `Contains(ScreenRect)` ile;
    - `enum CardKind { Card, LabelOnly }`;
    - `readonly struct CardSlot(CardKind Kind, ScreenRect Rect)`.
  - `CardPlacement.Place(ScreenPoint point, ScreenSize card, ScreenRect screen, IReadOnlyList<ScreenRect> keepOut, float gap = 28) -> CardSlot`.
  - `CurtainShade.Alpha(float x, float y)`: x soldan, y yukarıdan, 0..1.

**Kurallar:**

- **`CloseUpPose.For`** (bugünkü `FocusHotspot` hesabı):
  - Göz: `areaCamera?.position`, yoksa `fallbackEye.position`.
  - Hedef: nokta.
  - Göz noktaya 0.2 m'den yakınsa hedef `areaCamera.target` olur; o da yoksa gözün 1 m önü.
  - `fov`: `areaCamera?.fovDegrees`, yoksa 45.
- **`Framed`:**
  - Göz aynı kalır.
  - Bakış yönü öyle döndürülür ki `pose.target` görüntüde (viewportX, viewportY)'ye düşer.
  - Açılar: `atan(ndc * tan(fov/2))`; yatayda `tan(hfov/2) = aspect * tan(vfov/2)`.
- **`Place`:**
  - Kart önce noktanın sağına konur (`x = point.X + gap`), dikeyde noktaya ortalanır ve ekrana sığacak kadar kaydırılır.
  - Ekrana sığmazsa ya da bir yasak bölgeyle kesişirse sola denenir (`x = point.X - gap - width`).
  - İkisi de olmazsa `LabelOnly`: noktanın üstünde, 260×36'lık bir dikdörtgen.
- **`CurtainShade`:** üç parçalı doğrusal katman (spec "Okunaklılık kuralı"):
  - sol `L(x)`: 0→.93, .34→.80, .56→.25, .70→0;
  - alt `B(1−y)`: 0→.98, .26→.82, .50→0;
  - üst `T(y)`: 0→.70, .14→0.
  - Sonuç `1 − (1−L)(1−B)(1−T)`.

- [ ] **Step 1: Write the failing tests**

```csharp
Test("easing curves match the spec", () =>
{
    Check(Math.Abs(Easing.Camera(.5f) - .5f) < 1e-3f && Easing.Camera(0) == 0 && Easing.Camera(1) == 1 && Easing.Camera(.25f) < .1f);
    Check(Easing.Arrive(.5f) > .9f);
    float last = 0; for (int i = 1; i <= 100; i++) { var v = Easing.Camera(i / 100f); Check(v >= last); last = v; }
});
Test("close-up pose looks at the point from its area camera", () =>
{
    var area = new Pose { position = new[] { 0f, 1.6f, 4f }, target = new[] { 0f, 1f, 0f }, fovDegrees = 55 };
    var pose = CloseUpPose.For(new[] { 1f, 1f, 0f }, area, new Pose());
    Check(pose.position.SequenceEqual(area.position) && pose.target.SequenceEqual(new[] { 1f, 1f, 0f }) && pose.fovDegrees == 55);
    Check(CloseUpPose.For(new[] { 0f, 1.6f, 4.1f }, area, new Pose()).target.SequenceEqual(area.target));
    Check(CloseUpPose.For(new[] { 1f, 1f, 0f }, null, new Pose()).fovDegrees == 45);
});
Test("framing puts the point at 58% across and 46% down", () =>
{
    var pose = new Pose { position = new[] { 0f, 1.6f, 4f }, target = new[] { 1f, 1f, 0f }, fovDegrees = 55 };
    var (x, y) = CloseUpPose.Project(CloseUpPose.Framed(pose, .58f, .46f, 16f / 9f), pose.target, 16f / 9f);
    Check(Math.Abs(x - .58f) < .005f && Math.Abs(y - .46f) < .005f);
    var front = new Pose { position = new[] { 0f, 0f, 5f }, target = new[] { 0f, 0f, 0f }, fovDegrees = 60 };
    Check(CloseUpPose.Project(front, new[] { 1f, 0f, 0f }, 1).x > .5f && CloseUpPose.Project(front, new[] { 0f, 1f, 0f }, 1).y < .5f);
});
Test("cards sit beside the point and never enter the keep-out zones", () =>
{
    var screen = new ScreenRect(0, 0, 1440, 900); var card = new ScreenSize(340, 220);
    var keepOut = new[] { new ScreenRect(0, 0, 1440, 64), new ScreenRect(0, 64, 640, 560), new ScreenRect(0, 690, 1250, 210), new ScreenRect(1250, 620, 190, 280) };
    var right = CardPlacement.Place(new ScreenPoint(835, 414), card, screen, keepOut);
    Check(right.Kind == CardKind.Card && right.Rect.X > 835 && !keepOut.Any(k => k.Intersects(right.Rect)) && screen.Contains(right.Rect));
    var left = CardPlacement.Place(new ScreenPoint(1300, 300), card, screen, keepOut);
    Check(left.Kind == CardKind.Card && left.Rect.Right < 1300);
    Check(CardPlacement.Place(new ScreenPoint(700, 600), card, new ScreenRect(0, 0, 1280, 720), keepOut).Kind == CardKind.LabelOnly);
});
Test("the curtain darkens the left and the bottom and leaves the right clear", () =>
{
    Check(Math.Abs(CurtainShade.Alpha(0, .5f) - .93f) < .01f && CurtainShade.Alpha(.9f, .5f) < .01f);
    Check(Math.Abs(CurtainShade.Alpha(.9f, 1f) - .98f) < .01f && Math.Abs(CurtainShade.Alpha(.9f, 0f) - .70f) < .01f);
    Check(CurtainShade.Alpha(.6f, .5f) < CurtainShade.Alpha(.3f, .5f));
});
```

- [ ] **Step 2:** Run → derleme hatası. **Step 3:** Implement. **Step 4:** Run → `0 failed`.
- [ ] **Step 5: Commit** — `git commit -m "Core: easing, close-up framing, card placement and curtain shade"`

### Task 6: Motor komut satırı ve iş sonucu (Studio tarafı)

**Files:**
- Modify: `Core/SceneEngine.cs`
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Produces:
  - `SceneEngine.ReviseArguments(string projectFolder, string requestFile, IReadOnlyList<string> photos, string title) -> string`:
    - sıra: `-m web.engine revise --project <dir> --request-file <f> [--photo <p>]… --title <t>`;
    - 3'ten fazla fotoğraf → `ArgumentException`;
    - tırnaklama `SceneEngine.Quote` ile.
  - `SceneEngine.CanRevise(string request, int newPhotos) -> bool`: istek boş değilse ya da fotoğraf ≥1 ise `true`.
  - `SceneJob`:
    - `string JobFolder`: sonuçtaki `job_dir`;
    - `IReadOnlyList<string> Dropped`: sonuçtaki `dropped`, yoksa boş.

- [ ] **Step 1: Write the failing tests**

```csharp
Test("revise command line quotes paths and allows at most three photos", () =>
{
    Check(SceneEngine.ReviseArguments(@"C:\P\my scene", @"C:\T\r.txt", new[] { @"C:\a b.jpg" }, "Oda · v2") ==
          "-m web.engine revise --project \"C:\\P\\my scene\" --request-file C:\\T\\r.txt --photo \"C:\\a b.jpg\" --title \"Oda · v2\"");
    Reject(() => SceneEngine.ReviseArguments(@"C:\P", @"C:\r.txt", new[] { "1", "2", "3", "4" }, "x"));
    Check(!SceneEngine.CanRevise("  ", 0) && SceneEngine.CanRevise("", 1) && SceneEngine.CanRevise("Add a lamp", 0));
});
Test("a revision result reports its job folder and dropped points", () =>
{
    var job = new SceneJob();
    job.Apply("{\"type\":\"result\",\"title\":\"Oda · v2\",\"studio_dir\":\"C:/P/y\",\"job_dir\":\"C:/E/output/_atelier/abc\",\"dropped\":[\"Bed\",\"Lamp\"]}");
    job.Exited(0);
    Check(job.Succeeded && job.JobFolder == "C:/E/output/_atelier/abc" && job.Dropped.SequenceEqual(new[] { "Bed", "Lamp" }));
    var plain = new SceneJob(); plain.Apply("{\"type\":\"result\",\"title\":\"x\",\"studio_dir\":\"C:/P/x\"}"); Check(plain.Dropped.Count == 0);
});
```

- [ ] **Step 2:** Run → derleme hatası. **Step 3:** Implement. **Step 4:** Run → `0 failed`.
- [ ] **Step 5: Commit** — `git commit -m "Core: revise command line and revision results"`

### Task 7: Piko'nun dili

**Files:**
- Create: `Core/PikoText.cs`
- Modify:
  - `Core/TrainingData.cs`: `PikoAiConfig` ve `PikoGeminiPayload`;
  - `Runtime/PikoPortrait.cs`: metinler tablodan gelir, `SetLanguage` eklenir.
- Test: `desktop-tests/StudioCoreTests.cs`

**Interfaces:**
- Produces:
  - `enum PikoLanguage { English, Turkish }`
  - `PikoText`:
    - `PikoLanguage Parse(string code)`: `"tr"` → Turkish, başka her şey → English;
    - `string Code(PikoLanguage l)`: `"en"` ya da `"tr"`;
    - `string Get(PikoLanguage l, string key)`;
    - `string Format(PikoLanguage l, string key, params object[] args)`;
    - `IReadOnlyCollection<string> Keys`.
    - Anahtarlar `PikoPortrait.cs`'teki her kullanıcı metnini karşılar: düğmeler, ipuçları, yer tutucu, selamlama, temizlendi, quiz hazır, keşif ilerlemesi, götürdüm, anahtar yok, düşünüyor, hata ve zaman aşımı satırları. Türkçe metinler bugünküyle aynıdır; İngilizceleri yeni yazılır.
  - `PikoGeminiPayload.BuildSystemInstruction(PikoLearningState state, PikoLanguage language)` ve `BuildRequestJson(PikoLearningState state, IReadOnlyList<PikoChatMessage> history, PikoLanguage language)`:
    - İngilizce talimat "Answer in English unless the user writes in another language." cümlesini içerir;
    - Türkçe talimat bugünkü metindir;
    - eski imzalar Türkçe ile çağırır, böylece mevcut testler korunur.
  - `PikoAiConfig`:
    - `Load(string file)`; `Load()` → `Load(ConfigFilePath)`;
    - `bool HasStoredKey(string file)`;
    - `void StoreKey(string file, string key)`: yalnız dosyayı okur, ortam değişkenine bakmaz; `model` korunur; `AtomicFile` ile yazar; boş anahtar kaydı siler;
    - `bool KeyFromEnvironment()`: `GEMINI_API_KEY` ya da `PIKO_API_KEY` tanımlı mı.
  - `PikoPortrait.SetLanguage(PikoLanguage language)`: görünen bütün metinleri yeniler; sonraki istekler bu dille gider.

- [ ] **Step 1: Write the failing tests**

```csharp
Test("every Piko text exists in English and Turkish", () =>
{
    Check(PikoText.Keys.Count >= 20);
    foreach (var key in PikoText.Keys)
        Check(!string.IsNullOrWhiteSpace(PikoText.Get(PikoLanguage.English, key)) && !string.IsNullOrWhiteSpace(PikoText.Get(PikoLanguage.Turkish, key)), key);
    Check(PikoText.Parse("tr") == PikoLanguage.Turkish && PikoText.Parse("de") == PikoLanguage.English && PikoText.Parse(null) == PikoLanguage.English);
});
Test("the Gemini instruction follows the chosen language", () =>
{
    var en = PikoGeminiPayload.BuildSystemInstruction(null, PikoLanguage.English);
    Check(en.Contains("Answer in English") && !en.Contains("Sen 'Piko'"));
    Check(PikoGeminiPayload.BuildSystemInstruction(null, PikoLanguage.Turkish).Contains("Sen 'Piko'"));
    Check(PikoGeminiPayload.BuildRequestJson(null, new List<PikoChatMessage>(), PikoLanguage.English).Contains("Answer in English"));
});
Test("a key from the environment is never written to piko-ai.json", () =>
{
    var file = Path.Combine(temporary, "piko-ai.json");
    Environment.SetEnvironmentVariable("GEMINI_API_KEY", "env-key-123");
    try
    {
        Check(PikoAiConfig.Load(file).apiKey == "env-key-123" && !PikoAiConfig.HasStoredKey(file) && !File.Exists(file));
        PikoAiConfig.StoreKey(file, " typed-key ");
        Check(PikoAiConfig.HasStoredKey(file) && File.ReadAllText(file).Contains("\"typed-key\"") && !File.ReadAllText(file).Contains("env-key-123"));
        PikoAiConfig.StoreKey(file, ""); Check(!PikoAiConfig.HasStoredKey(file));
    }
    finally { Environment.SetEnvironmentVariable("GEMINI_API_KEY", null); }
});
```

- [ ] **Step 2:** Run → derleme hatası.
- [ ] **Step 3:** Implement `PikoText.cs` and the `TrainingData.cs` changes. In `PikoPortrait.cs`, replace every user-facing literal with `PikoText.Get/Format(language, key)` and add `SetLanguage`. Do not change Piko's behaviour, layout or Gemini model handling.
- [ ] **Step 4:** Run Core tests → `0 failed`. Bugünkü Piko testleri de geçmeli.
- [ ] **Step 5: Commit** — `git commit -m "Piko: English and Turkish texts, chosen language for Gemini, safe key storage"`
- [ ] **Step 6:** Kullanıcıya hatırlat: spec'e göre dil seçeneği Bartu'ya haber verilerek eklenir.

---

## Aşama B · Sahne motoru

### Task 8: `revise` komutu

**Files** (önce `E:\Ders\Bitirme\ai3d` içinde):
- Create: `web/revise.py`, `web/atelier_revise_brief.md`, `tests/__init__.py`, `tests/test_revise.py`
- Modify:
  - `web/atelier.py`:
    - `run()`'ın gövdesi iki işleve bölünür: `drive_claude(work, brief_text, job, log, progress) -> dict` ve `bake_and_export(work, job, log, progress, export=True) -> dict`;
    - `run()` bu ikisiyle aynı işi yapar;
    - sonuç sözlüğüne `"job_dir": str(work)` eklenir.
  - `web/jobs.py`:
    - `run_atelier_job` içinde, `job.options.get("revise")` varsa `revise.run`, yoksa `atelier.run` çağrılır;
    - `result` olayına `job_dir=r.get("job_dir", "")` ve `dropped=r.get("dropped", [])` eklenir.
  - `web/engine.py`:
    - `revise` alt komutu;
    - `run` ve `revise` için başlık sınırı 60'tan 100'e çıkar (`options["title"][:100]`).
  - `blender/to_studio.py`:
    - `from_hotspots_json`, hotspot'larda ve `subs`'ta `id` alanını taşır;
    - `build()`, `^[A-Za-z0-9_-]{1,100}$` kalıbına uyan ve tekrarlanmayan kimlikleri kullanır; ötekilere bugünkü `hotspot-n` / `hotspot-n-k` kimliklerini verir.
  - `blender/atelier.py`: doğrulayıcının üst sınırı 16'dan 24'e çıkar. Revise taşınan noktaları ana nokta olarak tutar; yeni sahne talimatı yine 6–12 der.

**Interfaces:**
- Produces (`web/revise.py`):
  - `to_blender(p: list[float]) -> list[float]`: `to_studio.g`'nin tersi, `[a, b, c] → [a, -c, b]`.
  - `current_points(project: dict) -> dict`:
    - çıktı `hotspots.json` şemasında: `title`, `summary: ""`, `overview{eye, target}`, `hotspots[]`;
    - noktalar `zoneId`'ye göre ilk görünüş sırasıyla gruplanır;
    - grubun ilk noktası ana noktadır: `id`, `title`, `description`, `position`, `eye` (bölge kamerasının konumu; bölge yoksa ya da `overview` ise genel görünüm gözü);
    - öbürleri `subs` olur ve `id` taşır;
    - bütün koordinatlar Blender uzayındadır.
  - `source_photos(project_dir: Path) -> list[Path]`: `source/photo.*`, `photo-2.*` … sırayla.
  - `prepare(job_id: str, project_dir: Path, new_photos: list[Path], request_text: str, jobs_root: Path = atelier.JOBS) -> Path`:
    - yazdıkları: `photo.jpg`, `photo-2.jpg` …;
    - görseller 1600 px'e küçültülür ve JPEG q90 kaydedilir, `atelier.prepare` gibi;
    - önce kaynak fotoğraflar, sonra yeniler;
    - `source/scene.py` varsa aynen `scene.py`;
    - `request.txt`;
    - `current_points.json`;
    - `revise.json` (`{"project": …, "title": …}`);
    - `atelier.py` başlatıcısı, `atelier.prepare`'dekiyle aynı;
    - kaynak fotoğraf yoksa `ValueError("This scene has no source photo.")`.
  - `brief(request_text: str, has_scene: bool) -> str`: `atelier.brief(request_text)` + `"\n\n"` + `atelier_revise_brief.md`.
  - `carry_over(previous: dict, revised: dict) -> tuple[dict, list[str]]`:
    - `equipment`, `bedTrainings`, `bedExams` ve `navigationMode` öncekinden kopyalanır;
    - aynı `id`'li hotspot'lara `targetNode` ve `targetPosition` aktarılır;
    - `video` aktarılmaz; eski sürüm onu tutar;
    - `dropped`: önceki hotspot'lardan `id`'si yenide olmayanların başlıkları, önceki sırayla.
  - `run(job, log, progress) -> dict`:
    - `prepare` → `analysis` olayı → `atelier.drive_claude` → `bake_and_export(export=False)`;
    - sonra `carry_over` uygulanır: `output/<env_id>/project.json` yeniden yazılır;
    - ardından `_check_and_export` (to_studio'nun kullandığı) ile Studio'ya aktarılır;
    - dönüş: `atelier.run` ile aynı alanlar, artı `job_dir` ve `dropped`.
  - `engine.py revise` seçenekleri:
    - `--project` (zorunlu);
    - `--request`, `--request-file`;
    - `--photo` (en çok 3; `action="append"`);
    - `--title`.
    - Önce bağımsız değişkenler doğrulanır: klasörde `project.json` ve kaynak fotoğraf var mı, fotoğraflar açılıyor mu. Sonra Atelier hazır mı diye bakılır (`atelier.probe()`).
    - Hata olayları İngilizcedir, örneğin "This scene has no source photo.".
    - `started` olayı `"revise": true` taşır.
    - Çıkış kodları `run` ile aynıdır.
- `atelier_revise_brief.md` içeriği:
  - "This is a revision of an existing scene."
  - `scene.py` varsa:
    - onu oku;
    - yalnız isteğin gerektirdiğini değiştir;
    - geri kalanı olduğu gibi bırak.
  - Yoksa sahneyi bütün fotoğraflardan baştan kur.
  - Yedi katmanın hepsini sırayla yeniden çalıştır (değişmeyen katman düzenleme gerektirmez).
  - `current_points.json` bugünkü noktalardır. Onları `hotspots.json`'a aynen taşı, `"id"` değerleri dahil:
    - yalnız istek değiştiriyorsa değiştir;
    - nesnesi kaldırılan noktayı bırak ve `"removed": ["<id>", …]` listesine yaz;
    - yeni noktalar `"id"` almaz.
  - `photo-2.jpg` … aynı yerin başka açılarıdır.

- [ ] **Step 1: Write the failing tests** (`tests/test_revise.py`, `unittest`, geçici klasörlerle). Test dosyası `to_studio`'yu `atelier.run` gibi içe aktarır: `sys.path.insert(0, str(atelier.KIT))`, sonra `import to_studio`.

```python
class ReviseTests(unittest.TestCase):
    def test_points_round_trip_between_studio_and_blender(self):
        for p in ([1.0, 2.0, 3.0], [-0.5, 1.6, 4.2]):
            self.assertEqual(to_studio.g(*revise.to_blender(p)), p)

    def test_current_points_group_by_area_and_keep_ids(self):
        pts = revise.current_points(SAMPLE_PROJECT)  # 2 areas: area-1 has hotspot-1 + hotspot-1-1, area-2 has hotspot-2
        self.assertEqual([h["id"] for h in pts["hotspots"]], ["hotspot-1", "hotspot-2"])
        self.assertEqual(pts["hotspots"][0]["subs"][0]["id"], "hotspot-1-1")
        self.assertEqual(pts["hotspots"][0]["eye"], revise.to_blender(SAMPLE_PROJECT["editor"]["zones"][1]["camera"]["position"]))

    def test_prepare_seeds_the_job_folder(self):
        work = revise.prepare("abc123def456", self.project_dir, [self.extra_photo], "Add a lamp", jobs_root=self.jobs)
        for name in ("photo.jpg", "photo-2.jpg", "scene.py", "request.txt", "current_points.json", "revise.json", "atelier.py"):
            self.assertTrue((work / name).is_file(), name)
        self.assertEqual((work / "scene.py").read_bytes(), (self.project_dir / "source" / "scene.py").read_bytes())
        self.assertEqual((work / "request.txt").read_text(encoding="utf-8"), "Add a lamp")

    def test_prepare_without_scene_py_builds_from_photos(self):
        (self.project_dir / "source" / "scene.py").unlink()
        work = revise.prepare("abc123def457", self.project_dir, [], "", jobs_root=self.jobs)
        self.assertFalse((work / "scene.py").exists())
        self.assertIn("from all the photos", revise.brief("", has_scene=False))

    def test_prepare_requires_a_source_photo(self):
        shutil.rmtree(self.project_dir / "source")
        with self.assertRaisesRegex(ValueError, "no source photo"):
            revise.prepare("abc123def458", self.project_dir, [], "x", jobs_root=self.jobs)

    def test_carry_over_keeps_studio_data_and_reports_dropped_points(self):
        merged, dropped = revise.carry_over(PREVIOUS, REVISED)  # REVISED keeps h1, h2; drops h3; adds hotspot-9
        self.assertEqual(merged["equipment"], PREVIOUS["equipment"])
        self.assertEqual(merged["bedTrainings"], PREVIOUS["bedTrainings"])
        self.assertEqual(next(h for h in merged["editor"]["hotspots"] if h["id"] == "h2")["targetNode"], "Bed")
        self.assertEqual(dropped, ["Old lamp"])

    def test_studio_export_keeps_valid_ids(self):
        data = {"title": "T", "overview": {"eye": [0, -5, 2], "target": [0, 0, 1]}, "hotspots": [
            {"id": "h1", "title": "A", "description": "a", "position": [0, 0, 1], "eye": [0, -2, 1.6]},
            {"id": "bad id!", "title": "B", "description": "b", "position": [1, 0, 1], "eye": [1, -2, 1.6]},
            {"title": "C", "description": "c", "position": [2, 0, 1], "eye": [2, -2, 1.6]}]}
        ids = [h["id"] for h in to_studio.project_dict(data, "env-x")["editor"]["hotspots"]]  # see Step 3
        self.assertEqual(ids, ["h1", "hotspot-2", "hotspot-3"])

    def test_engine_rejects_a_project_without_source_photo(self):
        events = []
        with mock.patch.object(engine, "send", events.append):
            code = engine.main(["revise", "--project", str(self.empty_project)])
        self.assertEqual(code, 1)
        self.assertEqual(events[-1]["type"], "error")
```

- [ ] **Step 2:** Run engine tests → `ModuleNotFoundError: web.revise`.
- [ ] **Step 3:** Implement.
  - Testin kimlik kurallarını GLB ve kopya yapmadan sınayabilmesi için `to_studio`'dan saf bir `project_dict(data, env_id) -> dict` çıkar: `build()`'in zone/hotspot sözlüğü hesabı. `build()` onu kullanır.
  - `atelier.run` davranışı değişmez. Tek fark sonuçtaki ek `job_dir` alanı.
- [ ] **Step 4:** Run engine tests → `OK`.
- [ ] **Step 5:** Mevcut akış bozulmadı mı:
  - `.venv\Scripts\python.exe -m web.engine status` tek satır JSON basar.
  - `.venv\Scripts\python.exe -m web.engine revise --project C:\yok` `{"type": "error", …}` basar ve 1 ile çıkar.
- [ ] **Step 6:** Repo kopyasını eşitle. Değişen ve yeni dosyaları `interactive-vr-simulation/ai-scene-generator/` altına aynı yollarla kopyala; `__pycache__` hariç. `web/README.md`'ye `revise` kullanım satırını ekle (yalnız repo kopyası). `git diff --stat -- ai-scene-generator` yalnız bu dosyaları göstermeli.
- [ ] **Step 7: Commit** (repo) — `git commit -m "Scene engine: revise an existing scene with a request or new photos"`

---

## Aşama C · Görünüm

### Task 9: Tasarım sistemi, üst çubuk ve tur aracı

**Files:**
- Create:
  - `Runtime/Studio/StudioTheme.cs`, `Runtime/Studio/PinLogo.cs`, `Runtime/Studio/StudioShell.cs`;
  - `Resources/Studio.uss`;
  - `desktop-tools/Run-HudTour.ps1`.
- Modify:
  - `Runtime/DesktopBootstrap.cs`: `BuildShell` üst çubuğu `StudioShell`'den alır; `ProjectsDirectory` → `StudioPaths.Projects`; zemin rengi ground olur;
  - `Resources/DesktopControls.uss`: yeni renkler;
  - `Runtime/DesktopHudTour.cs`: `--hud-tour-only studio` seçeneği.

**Interfaces:**
- Produces:
  - `StudioTheme`:
    - renk sabitleri (`Ground`, `Ink`, `Headline`, `OnScene`, `OnScene2`, `Muted`, `Dim`, `Amber`, `OnAmber`);
    - süre sabitleri (Global Constraints);
    - `float HeadlineSize(float windowWidth)`;
    - `void LoadFonts()`;
    - `ApplyDisplay(VisualElement)`, `ApplyBody(VisualElement)`, `ApplyMono(VisualElement)`.
    - Başlık yazısı: `FontAsset.CreateFontAsset("Bahnschrift", "Bold SemiCondensed")`.
    - Bulunamazsa ya da bu aşırı yükleme yoksa sırayla `Font.CreateDynamicFontFromOSFont` ve `FontDefinition.FromFont` denenir.
    - O da olmazsa Segoe UI Bold. Gövde Segoe UI, eş aralıklı yazı Consolas.
  - `PinLogo(float size)`: `generateVisualContent` + `Painter2D`; amber halka (kalınlık `size*.14`), ortada nokta (yarıçap `size*.18`).
  - `StudioShell(VisualElement root, IStudioHost host)`. `IStudioHost` Görev 10'da tanımlanır; bu görevde kurucu yalnız `root` ve `Action` geri çağrıları alır.
    - Katmanlar sırayla: `Home`, `Windows`, `Overlay`, `TopBar`.
    - `void SetLinks(Action scenes, Action create, Action settings)`: `settings` null ise dişli gizlenir.
    - `void PushEscape(Func<bool> close)`, `void PopEscape(Func<bool> close)`.
    - `void ShowToast(string text, string actionLabel, Action action, float seconds)`.
- Üst çubuk (`studio-topbar`, spec "Üst çubuk"):
  - solda `PinLogo(22)` ve "Workplace Studio";
  - sağda "Scenes" ve "Create" (`topbar-link`). Altlarında amber çizgi var; üzerine gelince genişliği 0'dan %100'e geçer (0.3 sn, `ease-out-cubic`).
  - Dişli (`topbar-settings`) üzerine gelince 60° döner. Settings Görev 15'te geldiği için dişli o zamana kadar gizlidir.
  - "Environments", Offline çipi ve "Exit" kaldırılır.
  - Bu görevde "Scenes" bugünkü panoya, "Create" bugünkü fotoğraf ekranına gider.
- `DesktopControls.uss` renk eşlemesi:
  - `rgb(92,140,255)` ve tonları → `#f2a93b`;
  - vurgunun üstündeki yazı → `#17130c`;
  - `rgb(16,18,23)`, `rgb(18,22,29)` → `#0d0c0a`;
  - `rgb(26,31,40)` → `#1b1915`;
  - kenarlıklar `rgb(36,43,55)`, `rgb(44,52,66)` → `#2a2722`, `#34302a`;
  - açık mavi-gri yazılar → ink ya da muted;
  - C#'taki `new Color(.063f, .071f, .09f)` → `StudioTheme.Ground`.
- `Run-HudTour.ps1 -Name <ad> [-Only studio] [-Width 1440 -Height 900]`:
  - `Builds/HudTourData/` içinde temiz `Projects` ve veri klasörü kurar;
  - kullanıcının Projects klasöründen iki örneği kopyalar: `ai-roma-gladyator-arenasi-atolye-2319bb` ve `ai-arena-ee3fe7`; adları çalıştırırken `Get-ChildItem` ile doğrula;
  - `WORKPLACE_STUDIO_DATA`, `WORKPLACE_STUDIO_PROJECTS` ve `WORKPLACE_SCENE_ENGINE=E:\Ders\Bitirme\ai3d` ile exe'yi başlatır: `--hud-tour Builds/HudTour/<ad> [--hud-tour-only studio] -screen-width W -screen-height H`;
  - `done.txt`'i bekler (en çok 6 dk), süreci kapatır, PNG'leri listeler.

- [ ] **Step 1:** Implement the files above.
- [ ] **Step 2:** Run Core tests → `0 failed`. Sözdizimi testi yeni dosyaları da tarar.
- [ ] **Step 3:** Build. Beklenen: `Uygulama: …WorkplaceStudio.exe`.
- [ ] **Step 4:** `Run-HudTour.ps1 -Name t09`. `01-dashboard.png`'yi oku:
  - amber pin logosu ve "Workplace Studio" görünüyor;
  - "Environments", "Offline" ve "Exit" yok;
  - mavi yok.
  - `02-environment.png`'de sahne ekranının araç çubuğu amber vurgulu.
- [ ] **Step 5:** Run Unity EditMode tests → geçer.
- [ ] **Step 6: Commit** (yeni `.meta` dosyaları dahil) — `git commit -m "Studio look: theme, pin logo and the new top bar"`

### Task 10: Ana sayfa (canlı arka plan, sis, başlık, şerit)

**Files:**
- Create:
  - `Runtime/Studio/IStudioHost.cs`;
  - `Runtime/DesktopStudioHost.cs`;
  - `Runtime/Studio/HomeScreen.cs`, `Runtime/Studio/FogLayer.cs`, `Runtime/Studio/Curtain.cs`, `Runtime/Studio/FilmstripItem.cs`, `Runtime/Studio/ThumbnailCapture.cs`;
  - `Resources/StudioThumbnails/*.jpg` (Step 5);
  - `Tests/Editor/StudioShellTests.cs`.
- Modify:
  - `Runtime/DesktopBootstrap.cs`:
    - `Open` ikiye bölünür: `LoadEnvironment` + `EnterWorkspace`;
    - `ShowDashboard` → `ShowHome(bool openLibrary)`;
    - panonun kartları, eylemleri ve kayıtlı listesi kaldırılır;
    - `dashboard` öğesi yalnız fotoğraf iş ekranını taşır.
  - `Runtime/DesktopPhotoScene.cs`: "← Environments" → "← Home" (`ShowHome`).
  - `Runtime/DesktopHudTour.cs`: `studio-01-home`, `studio-02-scene`; `--hud-tour-only thumbnails`.
  - `Tests/Editor/NursingRoomTests.cs`: yeni kanca.

**Interfaces:**
- Consumes:
  - `StudioPaths`, `StudioSettings`, `RecentScenes`, `SceneKeys`, `SceneLibrary`, `SceneEntry`, `HomeBackdrop` (Görev 1–2);
  - `CurtainShade`, `Easing` (Görev 5);
  - `StudioShell`, `StudioTheme`, `PinLogo` (Görev 9).
- Produces:

```csharp
public enum EnterMode { Open, WatchBuild, EditPoints }
public interface IStudioHost
{
    VisualElement Root { get; }
    DesktopNavigation Navigation { get; }
    StudioShell Shell { get; }
    StudioSettings Settings { get; }
    IReadOnlyList<SceneEntry> Scenes { get; }
    void RefreshScenes();
    SceneEntry Backdrop { get; }
    TrainingProject BackdropProject { get; }
    Task<bool> ShowBackdrop(SceneEntry scene);   // loads without entering; false on failure
    Vector3 PointWorldPosition(Hotspot spot);
    Task EnterScene(SceneEntry scene, EnterMode mode);
    void GoHome(bool openLibrary);
    bool JobRunning { get; }
    SceneJob Job { get; }
    void ShowJobScreen();
    void Notice(string title, string text);
}
```

  - `DesktopBootstrap`:
    - `Task<bool> LoadEnvironment(TrainingProject next, string model, string directory, bool fit, CancellationToken token)`;
    - `void EnterWorkspace()`;
    - `void ShowHome(bool openLibrary = false)`.
  - `ThumbnailCapture.Capture(Camera like, Pose overview, string jpgPath)`:
    - geçici bir kamera kurar (`CopyFrom`) ve onu genel görünüm pozuna koyar;
    - 640×400 `RenderTexture` kullanır; önce `RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = rt })`, `SupportsRenderRequest` false ise `camera.Render()`;
    - `ReadPixels` → `EncodeToJPG(85)` → `AtomicFile` benzeri geçici dosya + taşı;
    - ana kamera hiç oynamaz.

**Davranış** (spec "Ana sayfa" 1, 2, 4, 5):

- **`LoadEnvironment`:**
  - `Open`'ın yükleme kısmıdır: doğrula, yükle, ışığı kur, genel görünümü uygula.
  - Çalışma alanını açmaz; ekipman arayüzünü bağlamaz; Piko'yu sahneye taşımaz.
  - `Open(next, model, dir, fit)` = `LoadEnvironment` + `EnterWorkspace`. Bugünkü çağıranlar değişmez.
- **`EnterWorkspace`:**
  - Çalışma alanını gösterir, ekipman arayüzünü bağlar, Piko'yu sahneye taşır.
  - `SetMode(false)`, `UpdateViewport()`.
  - Son sahneye `RecentScenes.Touch` yazar: ekip sahnesinde `SceneKeys.Team`, kayıtlı klasörde `SceneKeys.Folder`; içe aktarılmış ve kaydedilmemiş GLB yazılmaz.
- **Ana sayfa ekranı:**
  - `project == null` kalır; tur ve kart `BackdropProject`'i kullanır. Bu sayede `LateUpdate` ve eğitim yolları ana sayfada çalışmaz.
  - `environment` arka plan sahnesidir.
  - Kamera görünümü tam pencere (`View.rect = (0,0,1,1)`); `navigation.Ready = false`.
  - Piko `root`'a bağlıdır, projesi yoktur (bugünkü pano gibi).
  - Nokta pinleri (`markerLayer`) ve cihaz arayüzü gizlenir; eğitim başlamaz.
- **Sahneden ana sayfaya dönüş:**
  - Sahne kaydedilmemiş değişiklik taşımıyorsa yüklü kalır ve arka plan olur.
  - `GuardChanges` ile değişiklik atılmışsa arka plan diskten yeniden yüklenir.
- **Açılış:**
  1. Sis görünür (`fog`): iki kat Perlin bulut dokusu (256×256, `Mathf.PerlinNoise`, bir kez üretilir), ters yönlerde yavaşça kayar.
  2. `HomeBackdrop.Choose` ile seçilen sahne yüklenir. Hata olursa sıradaki denenir, sonra Nursing; hiçbiri olmazsa sis düz zemine açılır ve hata kartı çıkmaz.
  3. Üst çubuk, başlık bloğu ve şerit yaklaşık 1 sn sonra sisin üstünde belirir. Yükleme sürerken de düğmeler çalışır.
  4. Sahne hazırsa ve en az 1.2 sn geçtiyse sis 2.6 sn'de dağılır.
  5. Bu sırada kamera genel görünümün 1.5 m üstünden genel görünüme iner: `MoveTo(seconds: 2.6f, ease: Easing.Camera)`, Görev 12'de eklenir. O zamana kadar `Apply` ile anında konur.
  6. Reduce motion açıkken sis 0.4 sn'de solar ve kamera inmez.
- **Perde:** `Curtain` tam pencere bir `Image`'dir. 320×180 RGBA doku ground renginde, alfa `CurtainShade.Alpha`'dan; çift doğrusal süzgeçle gerilir.
- **Başlık bloğu** (`home-hero`):
  - İki `headline-line`; her biri `overflow:hidden` bir kabın içinde `translate`'i %100'den 0'a gelir (0.8 sn, `ease-out-cubic`, ikinci satır 0.12 sn sonra).
  - Başlık `StudioTheme.HeadlineSize`, satır aralığı 0.92.
  - Motto `home-motto`.
  - `home-new` "New scene from photo" (amber). Bir iş sürüyorsa metin "Building · <Roma rakamı> <katman adı>" olur, Fast iş için "Building · <yüzde>%". Tıklanınca iş ekranı açılır. İş yokken bu görevde bugünkü fotoğraf ekranını açar; Create Görev 14'te gelir.
  - `home-continue` "Continue → <ad> · <n> areas", küçük resimle birlikte. Son sahne yoksa gizlenir.
- **Şerit** (`home-strip`):
  - Başlık "Scenes" ve "hover to see the photo it came from".
  - Son 8 sahne ve `strip-all` "All scenes ↑". Kütüphane Görev 13'te gelir; o zamana kadar bağlantı gizlidir.
  - Şerit Piko'nun sütununda biter: sağ boşluk = Piko'nun genişliği + 32.
  - `FilmstripItem`, 232×140:
    - küçük resim; yoksa `scene-placeholder` (PinLogo ve ad);
    - kaynak fotoğraf dairesi sol altta, 38 px (`SourcePhoto` varsa);
    - ad ve "Atelier · 12 points".
  - Öğe `focusable`'dır; Enter ve tıklama `host.EnterScene(entry, Open)` çağırır.
  - Bu görevde geçiş 0.4 sn'lik düz solmadır; pin geçişi Görev 11'de.
- **`EnterScene`:**
  - Sahne arka planda zaten yüklüyse yeniden yüklenmez: `project = BackdropProject`, sonra `EnterWorkspace`.
  - Değilse `LoadEnvironment` + `EnterWorkspace`.
  - `WatchBuild` girişten sonra `PlayForge` oynatır. Sesler `SceneSource.Read(folder)?.stages`'ten gelir; ekip sahnesinde ses yoktur.
  - `EditPoints` sonra `SetMode(true)` çağırır.
- **Küçük resim:**
  - Her yüklemeden sonra (iki kare bekleyerek) çekilir: dosya yoksa ya da `project.json`'dan eskiyse.
  - Kullanıcı sahnesinde `<klasör>/thumbnail.jpg`, ekip sahnesinde `StudioPaths.TeamThumbnail`.
  - `SaveProject` başarılı olunca da yenilenir.
  - Ekip sahnesinde dosya yoksa `Resources/StudioThumbnails/<id>`'deki hazır resim gösterilir.

- [ ] **Step 1: Write the failing EditMode test** (`StudioShellTests.cs`):
  - Hazırlık `NursingRoomTests.ExerciseBedTraining` ile aynıdır: sahne yüklenir, arayüz `InputGateTestWindow`'da barındırılır.
  - Sahneden önce `WORKPLACE_STUDIO_DATA` ve `WORKPLACE_STUDIO_PROJECTS` boş geçici klasörlere ayarlanır; `TearDown` geri alır.

```csharp
[UnityTest] public IEnumerator HomeShowsTheNursingRoomBehindTheHeadline()
{
    yield return new EnterPlayMode();
    yield return LoadStudio();                       // sets temp data folders, hosts the UI
    yield return WaitUntil(() => host.Backdrop?.EnvironmentId == "nursing-skills-room" && FogGone(), 120f);
    Assert.That(ui.Query<Label>(className: "headline-line").ToList().Select(l => l.text), Is.EqualTo(new[] { "Out of the frame,", "into the scene." }));
    Assert.That(ui.Q<Label>(className: "home-motto").text, Is.EqualTo("Photograph any workplace. Walk into it. Train in it."));
    Assert.That(ui.Query(className: "scene-item").ToList().Any(e => e.name == "nursing-skills-room"), Is.True);
    var texts = ui.Query<TextElement>().ToList().Select(t => t.text).ToList();
    foreach (var gone in new[] { "Environments", "Offline", "Exit", "six students", "Çankaya" })
        Assert.That(texts.Any(t => t != null && t.Contains(gone)), Is.False, gone);
}
```

- [ ] **Step 2:** `NursingRoomTests`'te iki değişiklik:
  - `Submit(ui.Q(className: "environment-card").Q<Button>())` yerine `Submit(ui.Query(className: "scene-item").ToList().First(e => e.name == "nursing-skills-room"))`;
  - ardından `Assert.That(ui.Q(className: "workspace").style.display.value, Is.EqualTo(DisplayStyle.Flex))`.
  - Ayrıca aynı geçici `WORKPLACE_STUDIO_DATA` ayarı eklenir.
- [ ] **Step 3:** Implement the files and behaviour above.
- [ ] **Step 4:** Build → Unity EditMode tests geçer (yeni test ve `NursingRoomTests` dahil).
- [ ] **Step 5:** Ekip küçük resimlerini üret:
  - `WorkplaceStudio.exe --hud-tour Builds/HudTour/thumbs --hud-tour-only thumbnails` (aynı veri klasörü ortam değişkenleriyle).
  - Mod her ekip sahnesini arka plan olarak yükler ve küçük resmini klasöre kopyalar.
  - Üç dosyayı `Resources/StudioThumbnails/` altına koy ve yeniden build al.
- [ ] **Step 6:** `Run-HudTour.ps1 -Name t10 -Only studio` ve aynısı 1280×720 ve 2560×1440 ile. `studio-01-home.png`'de kontrol et:
  - başlık iki satır ve taşmıyor;
  - perde solu ve altı koyulaştırıyor, sağ açık;
  - şerit Piko'nun sütununda bitiyor;
  - sahne üstünde gri yazı yok.
- [ ] **Step 7: Commit** — `git commit -m "Studio home: live scene behind the headline, fog, curtain and the scene strip"`

### Task 11: Pin geçişi ve şeritte katmanlar

**Files:**
- Create: `Runtime/Studio/PinTransition.cs`
- Modify: `Runtime/Studio/FilmstripItem.cs`, `Runtime/Studio/HomeScreen.cs`, `Runtime/DesktopStudioHost.cs`, `Runtime/DesktopHudTour.cs`

**Interfaces:**
- Produces:
  - `PinTransition.Play(VisualElement overlay, Rect from, Texture thumbnail, string title, Func<bool> sceneReady, Action done)`;
  - `FilmstripItem.PlayLayers()` ve `ResetLayers()`; tur bunları doğrudan çağırabilir.

**Davranış** (spec "Pin geçişi", "Film şeridi"):

- **Pin şekli:**
  - Üç köşesi %50 yuvarlatılmış, sağ alt köşesi keskin bir kare, 45° döndürülmüş (`overflow:hidden`).
  - İçindeki küçük resim −45° döndürülmüştür.
  - İlk 0.45'lik kısımda boyut 70'ten 220 px'e çıkar ve pin öğenin merkezinden ekran merkezine gider (`Easing.Camera`).
  - Sonra boyut 220'den ekranı kaplayana kadar büyür (`t³`). Toplam 1.9 sn.
  - Ad ortada; 0.3–0.75 arasında görünür.
  - `sceneReady` false ise pin dolu ekranda bekler.
  - Hazır olunca kaplama 0.5 sn'de solar; arkasında canlı sahne genel görünümdedir.
  - Arka plandaki sahneye girerken kamera, pin dolarken genel görünüme süzülür.
- **Yedek ve azaltılmış hareket:**
  - Döndürülmüş öğede kırpma bozuk çıkarsa (hud-tour resminde köşeler taşar) pin yerine daire kullanılır ve bu kullanıcıya bildirilir.
  - Reduce motion açıkken 0.5 sn'lik çapraz solma olur.
- **Şerit katmanları:**
  - İlk üzerine gelişte kaynak fotoğraf ve `stage-1..7.jpg` yüklenir: uzun kenar en çok 512 px, yol başına önbellek.
  - Sıra:
    1. son resim solar, fotoğraf görünür ve köşede "PHOTO" yazar;
    2. her 420 ms'de bir katman alttan yukarı açılır: yüksekliği alttan 0'dan %100'e çıkan `overflow:hidden` kap;
    3. köşede sırayla "I · FORM" … "VII · CAMERA" yazar.
  - Fare ayrılınca baştan alınır.
  - Kaynağı olmayan öğede yalnız hafif büyüme var.

- [ ] **Step 1:** Implement.
- [ ] **Step 2:** Tur: öğeye tıklanınca `studio-03-pin-mid`; `PlayLayers` sonrası 2.5 sn'de `studio-04-strip-layers` (arena örneğinin kaynakları Görev 16'ya kadar yoksa yalnız pin kontrol edilir).
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t11 -Only studio`. Kontrol:
  - pin keskin kenarlı;
  - küçük resim dik;
  - kare atlaması yok: art arda iki çekimde pin büyüklüğü artıyor.
- [ ] **Step 4: Commit** — `git commit -m "Studio home: pin transition into a scene and layered strip hover"`

### Task 12: Nokta turu ve nokta kartı

**Files:**
- Create: `Runtime/Studio/HomeTour.cs`, `Runtime/Studio/PointCard.cs`, `Runtime/Studio/SceneSnapshot.cs`
- Modify:
  - `Runtime/DesktopNavigation.cs`: `MoveTo` iki yeni isteğe bağlı parametre alır;
  - `Runtime/Studio/HomeScreen.cs`, `Runtime/DesktopStudioHost.cs`;
  - `Runtime/PikoPortrait.cs`: `AskAbout` eklenir;
  - `Tests/Editor/StudioShellTests.cs`, `Runtime/DesktopHudTour.cs`.

**Interfaces:**
- Consumes: `CloseUpPose`, `Easing`, `CardPlacement`, `ScreenRect` (Görev 5); `IStudioHost` (Görev 10).
- Produces:
  - `DesktopNavigation.MoveTo(Pose pose, Action<DesktopMoveResult> completed, bool ignoreObstacles = false, float seconds = .8f, Func<float, float> ease = null)`:
    - `ease == null` iken bugünkü smoothstep kullanılır;
    - `progress += unscaledDeltaTime / seconds`.
  - `HomeTour(IStudioHost host, PointCard card)`: `Start()`, `Stop()`, `Pause(bool)`, `bool Running`.
  - `PointCard`: `Show(Hotspot spot, int index, int count, Vector2 screenPoint, Texture blurred)`, `Hide()`, `event Action AskPiko`.
  - `SceneSnapshot.CaptureBlurred(MonoBehaviour runner, Action<RenderTexture> done)`: kare sonunda `ScreenCapture.CaptureScreenshotIntoRenderTexture` alır; `Graphics.Blit` ile 1/2 → 1/4 → 1/8 → 1/16 küçültür; çağıran `Release` eder.
  - `IStudioHost` eklentileri:
    - `void Glide(Pose pose, float seconds, Action<DesktopMoveResult> done)`: içeride `Navigation.MoveTo(pose, cb, ignoreObstacles: true, seconds, Easing.Camera)` çağırır ve bugünkü revizyon kuralını kullanır: `int request = ++navigationRevision`; `done` yalnız `request == navigationRevision` iken çağrılır. Ana sayfadan çıkış ve sahneye giriş sayacı zaten artırır, böylece eski turun geri çağrısı düşer.
    - `void AskPiko(SceneEntry scene, Hotspot spot)`: sahneye girer, noktaya odaklanır (`FocusHotspot`), sonra `PikoPortrait.AskAbout(spot.title)`: sohbeti açar ve "Tell me about <title>." sorusunu gönderir.

**Davranış** (spec "Nokta turu", "Kartın giremeyeceği bölgeler"):

- **Tur adımları:** belgede ilk 6 nokta sırayla. Her nokta için:
  1. poz `CloseUpPose.Framed(CloseUpPose.For(ToSource(PointWorldPosition(spot)), area?.camera, overview), .58f, .46f, aspect)`;
  2. kamera `host.Glide(pose, 2.6f, cb)` ile süzülür;
  3. varınca anlık görüntü alınır, ardından kart belirir (0.5 sn, `ease-out-cubic`);
  4. 5.2 sn bekler;
  5. kart kaybolur ve kamera genel görünüme süzülür (2.6 sn);
  6. sonraki noktaya geçilir.
- **İptal:** hareket `Cancelled` dönerse, örneğin Esc'e basıldıysa, tur durmuyorsa aynı adım yeniden başlar.
- **Duraklama:**
  - `home-scene-hit` adlı saydam öğe başlık, şerit ve üst çubuğun altında kalan alanı kaplar.
  - Fare bu alana ya da karta girince tur durur. Süzülme sürüyorsa biter ve kart açık kalır.
  - Fare ayrılınca tur devam eder.
- **Noktasız sahne:** kamera genel görünümün çevresinde ±8°, 40 sn'lik sinüsle döner.
- **Tur yok:** `tourHome = false` ya da `reduceMotion = true` ise kamera genel görünümde sabit kalır ve kart çıkmaz.
- **Ana sayfadan çıkış:** kütüphane açılırken, bir pencere açılırken ve sahneye girerken tur durur.
- **Kart** (`point-card`, 340 px genişlik):
  - üstte amber çizgi; `POINT n OF m` (eş aralıklı, 12 px); başlık (26 px, display);
  - açıklama sözcük sınırında en çok 180 karakter + "…" (yaklaşık 3 satır);
  - "Ask Piko about this" bağlantısı → `host.AskPiko`.
- **Kart zemini:**
  - Bulanık görüntü kartın içinde pencere boyutunda bir `Image` olarak durur, kartın konumu kadar ters kaydırılır.
  - Üstünde `rgba(13,12,10,.55)` katman var.
  - Görüntü alınamazsa düz `rgba(13,12,10,.86)` kullanılır.
  - Görüntü alma ve küçültme `Stopwatch` ile ölçülür. 1 ms'yi aşarsa o oturumda bulanıklık kapanır ve kart düz dolguyla kalır (spec "Teknik notlar").
  - Kart kaybolunca dokular bırakılır.
- **Nokta işareti:** noktada 18 px'lik `PinLogo`. Her kare `WorldToViewportPoint` ile izlenir. 1 px amber çizgi noktayı kartın yakın kenarına bağlar (Painter2D).
- **Yerleşim:**
  - Yasak bölgeler: `studio-topbar`, `home-hero`, `home-strip` ve Piko'nun (`piko`) `worldBound` değerleri.
  - `CardKind.LabelOnly` çıkarsa yalnız başlık etiketi gösterilir.
  - Pencere boyutu değişince yer yeniden hesaplanır.

- [ ] **Step 1: Extend the EditMode test** (`HomeShowsTheNursingRoomBehindTheHeadline` sonuna)

```csharp
yield return WaitUntil(() => ui.Q(className: "point-card")?.resolvedStyle.opacity > .9f, 20f);
var card = ui.Q(className: "point-card");
Assert.That(card.Query<Label>().ToList().Any(l => l.text.StartsWith("POINT 1 OF ")), Is.True);
Assert.That(card.Query<Label>().ToList().Any(l => l.text == host.BackdropProject.editor.hotspots[0].title), Is.True);
foreach (var zone in new[] { "studio-topbar", "home-hero", "home-strip" })
    Assert.That(card.worldBound.Overlaps(ui.Q(className: zone).worldBound), Is.False, zone);
```

- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t12 -Only studio`. Yeni çekim `studio-05-tour-card`: varıştan sonra 1.5 sn. Kontrol:
  - nokta ekranın sağ yarısında;
  - kart cam görünümlü ve okunaklı;
  - çizgi noktaya bağlı;
  - kart Piko'ya ve başlığa girmiyor.
- [ ] **Step 4: Commit** — `git commit -m "Studio home: gliding point tour with frosted point cards"`

### Task 13: Scenes kütüphanesi

**Files:**
- Create: `Runtime/Studio/ScenesLibrary.cs`
- Modify: `Runtime/Studio/HomeScreen.cs`, `Runtime/Studio/FilmstripItem.cs`, `Runtime/DesktopStudioHost.cs`, `Runtime/DesktopBootstrap.cs` (açılışta çöp temizliği), `Tests/Editor/StudioShellTests.cs`, `Runtime/DesktopHudTour.cs`

**Interfaces:**
- Consumes:
  - `SceneActions`, `EngineState`, `SceneVersions` (Görev 3);
  - `SceneTrash`, `ProjectStore.Rename` (Görev 4);
  - `SceneLibrary.Ago` (Görev 2);
  - `StudioShell.ShowToast`, `PushEscape` (Görev 9).
- Produces:
  - `ScenesLibrary(IStudioHost host)`: `Open()`, `Close()`, `bool IsOpen`, `event Action<SceneEntry> Deleted`.
  - `IStudioHost` eklentileri:
    - `EngineState Engine { get; }`: bu görevde yalnız `Found`; `Checked` ve `AtelierReady` Görev 15'te;
    - `RecentScenes Recent { get; }`.

**Davranış** (spec "Scenes kütüphanesi"):

- **Açma ve kapama:**
  - Şerit ve kütüphane tek bir öğedir: `scenes-sheet`.
  - "Scenes" ya da "All scenes ↑" ile `top` değeri şeridin yerinden üst çubuğun altına çıkar (0.6 sn, `ease-in-out-cubic`, `open` sınıfı). Ground renginde %75'lik bir katman sahneyi koyulaştırır.
  - "Scenes", Esc ya da "↓" ile kapanır.
  - Sahne ekranındaki "Scenes" → `host.GoHome(openLibrary: true)` (bugünkü değişiklik uyarısıyla).
- **Izgara** (`library-grid`):
  - `FilmstripItem`'lar sarılarak dizilir.
  - Meta 1. satır: "<tür>[ · v<n>] · <n> points · <n> areas".
  - Türler: Team, Atelier, Fast, Imported. Ekip kopyasında "Team · copy"; bozuk öğede "Needs repair".
  - Meta 2. satır: "opened <Ago>" ya da "never opened".
- **Arama** (`library-search`): başlıkta `CurrentCultureIgnoreCase` ile içerir.
- **Üzerine gelince** (`item-actions`):
  - Watch build ve Revise düğmeleri. Revise bağlantısı Görev 17'de; o zamana kadar gizli.
  - "⋯" (`item-menu`) menüsünde Edit points, Rebuild, Rename ve Delete. Rebuild Görev 16'da; o zamana kadar gizli.
  - Görünürlük, açıklık ve neden `SceneActions.For(entry, host.Engine)`'den gelir.
  - Kapalı öğede neden hem araç ipucu hem menü öğesinin altında küçük satır olarak görünür.
- **Rename:** ad `TextField` olur. Enter kaydeder (`ProjectStore.Rename`), Esc vazgeçer. Hata olursa `Notice` ve eski ad kalır.
- **Delete:**
  - `SceneTrash.Move(StudioPaths.Projects, folder, null, DateTime.UtcNow)` ve `Recent.Forget(key)`.
  - Toast: "Deleted <ad>. It stays in the trash for 30 days." + "Undo" (8 sn). Undo `SceneTrash.Restore` çağırır.
  - Silinen sahne arka plansa, `HomeScreen` yeni seçimle arka planı değiştirir.
- **Açılışta çöp temizliği:** `Awake`'te arka plan iş parçacığında `SceneTrash.Purge(StudioPaths.Projects, DateTime.UtcNow, TimeSpan.FromDays(30))`.
- **Klavye:**
  - Tab: arama → öğeler → öğenin düğmeleri.
  - Enter açar.
  - Esc önce menüyü, sonra kütüphaneyi kapatır (`PushEscape`).

- [ ] **Step 1: Write the failing EditMode test** `LibraryOpensSearchesDeletesAndUndoes`:
  - Hazırlık: geçici `WORKPLACE_STUDIO_PROJECTS` içinde Nursing katalog projesinin bir kopyası. `ProjectStore.Save`, model StreamingAssets'ten; başlık "Practice copy".
  - Adımlar:
    1. "Scenes"e bas → `scenes-sheet` `open` sınıfını alır ve en az 4 `scene-item` vardır.
    2. Aramaya "Practice" yaz → 1 öğe görünür.
    3. Öğenin "⋯" → "Delete" → klasör `Projects\.trash` altına taşındı.
    4. Toast'taki "Undo"ya bas → klasör geri geldi.
    5. Esc → `open` sınıfı kalktı.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t13 -Only studio`:
  - `studio-06-library`: kütüphane açık;
  - `studio-07-item-menu`: menü açık; Revise ve Rebuild'in kapalı ya da gizli durumu kurallara uygun.
- [ ] **Step 4: Commit** — `git commit -m "Scenes library: one place for team and user scenes, with rename and recoverable delete"`

### Task 14: Iris pencere, Create ve iş ekranı

**Files:**
- Create: `Runtime/Studio/IrisWindow.cs`, `Runtime/Studio/CreateWindow.cs`, `Runtime/Studio/WindowsFileDrop.cs`
- Modify:
  - `Runtime/DesktopPhotoScene.cs`:
    - `StartPhotoScene` → `StartSceneProcess(string arguments, SceneJob job)`;
    - iş ekranı İngilizce ve yeni görünümde;
    - başarıda `SceneSource.SaveFromJob`;
    - `PhotoSceneButton` kaldırılır.
  - `Runtime/Studio/HomeScreen.cs`, `Runtime/Studio/StudioShell.cs`, `Runtime/DesktopStudioHost.cs`, `Tests/Editor/StudioShellTests.cs`, `Runtime/DesktopHudTour.cs`.

**Interfaces:**
- Produces:
  - `IrisWindow` (soyut, `VisualElement`): `Open(Vector2 origin)`, `Close()`, `bool IsOpen`, `protected abstract void Build(VisualElement content)`, `protected virtual void OnOpened()`.
  - `CreateWindow(IStudioHost host)`.
  - `WindowsFileDrop`: `static event Action<string[]> Dropped`, `static void Enable()`, `static void Disable()`.
  - `IStudioHost` eklentileri:
    - `string EngineRoot { get; }`;
    - `string PickPhoto()`;
    - `void ImportModel()`, `void OpenProjectFolder()`;
    - `void StartPhotoJob(string photo, string request, bool atelier)`.

**Davranış** (spec "Iris pencere", "Create penceresi", "Fotoğraftan sahne iş ekranı"):

- **Iris:**
  - Tam pencere bir kap, tıklanan noktada daire biçiminde bir maske ile açılır: `overflow:hidden`, `border-radius` = yarıçap.
  - Maske 0.7 sn'de yarıçapı 0'dan pencereyi kaplayana kadar büyür (`ease-in-out-cubic`, C#'ta kare kare). Kapanırken aynı noktaya döner.
  - İçerik 0.3 sn sonra belirir. Zemin düz ground; başlık 64 px display; satırlar kutusuz.
  - ✕ ve Esc kapatır.
  - Açılınca ilk denetim odak alır; kapanınca odak açan öğeye döner.
  - Reduce motion açıkken 0.3 sn'lik solma olur.
- **Create** (`create-window`), kutusuz üç satır:
  1. **"From a photo":**
     - "Choose photo…" ya da bırakılan dosya; önizleme küçük resmi;
     - "What should the scene teach? (optional)" çok satırlı alan;
     - mod seçimi "Atelier · ~15 min" / "Fast · ~1 min"; varsayılan `Settings.defaultMode`;
     - "Start" (amber).
     - Start'ın açık olma koşulu: fotoğraf var, motor var, iş sürmüyor, Atelier seçiliyse Atelier hazır. Kapalıysa nedeni altında yazar (`SceneActions` metinleri).
     - Motor yoksa satır "The scene engine was not found on this computer." der. Altında "Locate scene engine…" düğmesi bugünkü dosya seçiciyi açar; Görev 15'ten sonra bu düğme "Open Settings" olur.
  2. **"Import a GLB model"** → `host.ImportModel()`.
  3. **"Open a project folder"** → `host.OpenProjectFolder()`.
- **Pencereyi açanlar:** "New scene from photo" düğmesi ve üst çubuktaki "Create" açar, kendi merkezlerinden. İş sürüyorsa ikisi de iş ekranını açar.
- **Sürükle-bırak:**
  - `WindowsFileDrop` yalnız player'da çalışır (`#if !UNITY_EDITOR`).
  - `DragAcceptFiles` + `SetWindowLongPtr(GWLP_WNDPROC)` ile `WM_DROPFILES` (0x0233) alınır; `DragQueryFile` ve `DragFinish` kullanılır.
  - Bırakılan dosyalar ana iş parçacığına sıraya konur.
  - Kanca klavye ya da fare girişini bozarsa, yani sahnede WASD veya sağ tık çalışmıyorsa, özellik kaldırılır ve kullanıcıya bildirilir.
- **İş ekranı:**
  - Düzen aynı kalır. Metinler İngilizce, renkler yeni.
  - Geri düğmesi "← Home".
  - Sonuç düğmesi "Open and watch it build" → `host.EnterScene(newEntry, Settings.playBuild ? WatchBuild : Open)`.
  - Başarı anında `SceneSource.SaveFromJob(job.StudioFolder, …)`:
    - fotoğraf;
    - istek;
    - `job.Stages.Values.ToList()` (`SceneJob.Stages` bir `SortedDictionary<int, SceneStage>`);
    - `JobId`;
    - `JobFolder` (Atelier'de `job.JobFolder`, yoksa `engineRoot/output/_atelier/<JobId>`).

- [ ] **Step 1: Write the failing EditMode test** `CreateOpensAsAnIrisAndClosesWithEscape`:
  1. Üst çubuktaki "Create"e bas → `create-window` `open` sınıfını alır.
  2. "From a photo", "Import a GLB model", "Open a project folder" etiketleri var.
  3. Fotoğraf yokken "Start" kapalı.
  4. Esc → `open` sınıfı kalktı.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t14 -Only studio`. `studio-08-create` ve `studio-09-create-closing` (0.35 sn'de; daire yarıda) kontrol edilir.
- [ ] **Step 4:** Elle: build'de bir fotoğrafı Create penceresine sürükle. Önizleme görünmeli; sonra sahnede WASD ve sağ tık çalışmalı.
- [ ] **Step 5: Commit** — `git commit -m "Create window and the restyled photo job screen"`

### Task 15: Settings

**Files:**
- Create: `Runtime/Studio/SettingsWindow.cs`
- Modify: `Runtime/Studio/StudioShell.cs` (dişli görünür), `Runtime/DesktopStudioHost.cs`, `Runtime/DesktopPhotoScene.cs` (durum kontrolü `EngineState` yazar), `Tests/Editor/StudioShellTests.cs`, `Runtime/DesktopHudTour.cs`

**Interfaces:**
- Consumes: `StudioSettings` (Görev 1); `PikoText`, `PikoAiConfig.StoreKey/HasStoredKey/KeyFromEnvironment`, `PikoPortrait.SetLanguage` (Görev 7).
- Produces:
  - `SettingsWindow(IStudioHost host)`.
  - `IStudioHost` eklentileri:
    - `void SaveSettings()`: `StudioSettings.Save(StudioPaths.SettingsFile)`, Piko diline uygular;
    - `void LocateEngine()`;
    - `void RefreshEngine(Action done)`: `web.engine status`'u arka planda çalıştırır ve `EngineState`'i doldurur. Açılışta motor bulunursa bir kez çalışır.
  - Test kancası: `WORKPLACE_TEST_ENGINE=ready` iken `RefreshEngine` süreç başlatmaz; `EngineState { Found = Checked = AtelierReady = true }` olur.

**Davranış** (spec "Settings penceresi"):

- **WHERE SCENES ARE MADE:**
  - Atelier/Fast seçimi → `defaultMode`.
  - "Engine folder: <yol>" ve "Change…" (`LocateEngine`).
  - Durum satırı:
    - "Engine found · Atelier ready · AI director <model>";
    - ya da "Atelier off: run claude, then /login";
    - ya da "Engine not found".
- **PIKO:**
  - "Piko language": English / Türkçe → `pikoLanguage`, hemen uygulanır.
  - "Gemini API key": maskeli alan (`isPasswordField = true`), "Save key" ve "Remove key".
  - Durum satırı:
    - "Saved on this computer";
    - ya da "Using GEMINI_API_KEY from the environment";
    - ya da "No key: Piko uses its built-in answers".
  - Anahtar kaydedildikten sonra alan boşaltılır. Anahtar hiçbir `Label`'a ya da loga yazılmaz.
- **MOTION**, üç anahtar:
  - "Play the build when a new scene opens" (açık);
  - "Tour the points on the home screen" (açık);
  - "Reduce motion" (kapalı).
  - Değişiklikler hemen uygulanır.
- **ABOUT:** "Scenes are saved on this computer. Review world scale and training content before use."
- **Cloud** seçeneği yok.
- **Ek değişiklik:** Create penceresindeki "Locate scene engine…" düğmesi artık "Open Settings" olur.

- [ ] **Step 1: Write the failing EditMode test** `SettingsSaveMotionAndPikoLanguage`:
  1. Dişliye bas → `settings-window` açıldı.
  2. "Reduce motion"u aç, "Türkçe"yi seç, Esc.
  3. `StudioSettings.Load(<geçici veri>/studio-settings.json)`: `reduceMotion == true`, `pikoLanguage == "tr"`.
  4. Piko düğmesinin `tooltip`'i `PikoText.Get(PikoLanguage.Turkish, <düğme anahtarı>)` ile eşit.
  5. Anahtar alanı `isPasswordField == true`.
  6. Metinlerde "Cloud" geçmiyor.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t15 -Only studio`. `studio-10-settings` kontrol edilir.
- [ ] **Step 4: Commit** — `git commit -m "Settings: where scenes are made, Piko language and key, motion"`

### Task 16: Eski projelerin kaynakları ve Rebuild

**Files:**
- Modify: `Runtime/DesktopStudioHost.cs`, `Runtime/DesktopPhotoScene.cs`, `Runtime/Studio/ScenesLibrary.cs` (Rebuild görünür), `Runtime/DesktopHudTour.cs`

**Interfaces:**
- Consumes: `SourceLocator.Backfill` (Görev 2); `SceneVersions.Rebuilt` (Görev 3); `SceneEngine.Arguments` (mevcut; `title` parametresi).
- Produces: `IStudioHost.StartRebuild(SceneEntry scene)`.

**Davranış:**

- **Kaynak tamamlama:**
  - `RefreshScenes` her kullanıcı sahnesine bakar: `SourcePhoto == null` ise, `EngineRoot != null` ise ve bu oturumda denenmediyse sahne sıraya alınır.
  - Sıradakiler arka plan iş parçacığında `SourceLocator.Backfill` ile tamamlanır. Biri değişince ana iş parçacığında bir kez daha `RefreshScenes` çalışır.
  - Bulunamayanlar sessiz geçilir.
- **Rebuild:**
  - Fotoğraf `SceneSource.Photo(folder)`.
  - Mod `record?.mode`, yoksa türden.
  - İstek `record?.request ?? ""`.
  - Başlık `SceneVersions.Rebuilt(entry.Title, Scenes.Select(s => s.Title))`.
  - Komut `SceneEngine.Arguments(photo, requestFile, atelier, title)` → iş ekranı.
  - Sonuçta `SaveFromJob`: `DerivedFrom = eski project id`, `Version = 1`.

- [ ] **Step 1:** Implement.
- [ ] **Step 2:** Build → `Run-HudTour.ps1 -Name t16 -Only studio`. Turun veri klasörü motoru gösterdiği için iki örnek proje kaynaklarını bulmalı. Kontrol:
  - `studio-04-strip-layers`'ta arena fotoğrafı ve katmanlar var;
  - `source/` klasörleri `Builds/HudTourData/Projects/*/source/` altında oluştu.
- [ ] **Step 3:** Unity EditMode tests geçer.
- [ ] **Step 4: Commit** — `git commit -m "Older scenes find their source photo; rebuild makes a new scene"`

### Task 17: Revise

**Files:**
- Create: `Runtime/Studio/ReviseWindow.cs`
- Modify: `Runtime/DesktopStudioHost.cs`, `Runtime/DesktopPhotoScene.cs` (revizyon sonucu), `Runtime/Studio/ScenesLibrary.cs` ve `Runtime/Studio/FilmstripItem.cs` (Revise düğmesi), `Tests/Editor/StudioShellTests.cs`, `Runtime/DesktopHudTour.cs`

**Interfaces:**
- Consumes:
  - `SceneEngine.ReviseArguments`, `CanRevise`, `SceneJob.JobFolder/Dropped` (Görev 6);
  - `SceneVersions.Next` (Görev 3);
  - `SceneSource.Photos`, `SaveFromJob` (Görev 2);
  - motorun `revise` komutu (Görev 8).
- Produces:
  - `ReviseWindow(IStudioHost host, SceneEntry scene)`;
  - `IStudioHost.StartRevision(SceneEntry scene, string request, IReadOnlyList<string> photos)`.

**Davranış** (spec "Revise penceresi"):

- **Pencere** (`revise-window`, iris, Revise düğmesinin merkezinden):
  - Başlık "Revise · <ad>".
  - "WHAT SHOULD CHANGE?": çok satırlı alan; yer tutucu Global Constraints'teki metin.
  - "ADD PHOTOS":
    - asıl fotoğraf amber çerçeveli;
    - en çok 3 yeni fotoğraf, seçilerek ya da bırakılarak; her birinde üzerine gelince ✕ var;
    - sınırda "+ Add photo" gizlenir.
  - İpucu: "Another angle or a close-up of the same place. Up to 3."
  - Alt satır: "Start" ve "Creates <SceneVersions.Next(...)>. The current version stays."
  - Start'ın açık olma koşulu: `SceneEngine.CanRevise(...)` ve Revise eylemi açık.
- **Revise düğmesi:**
  - Kütüphane öğesinde üzerine gelince ve şerit öğesinde sağ altta görünür.
  - Görünürlüğü ve açıklığı `SceneActions`'tan gelir. Kapalıyken nedeni araç ipucunda yazar.
- **Start:**
  - İstek geçici bir UTF-8 dosyaya yazılır.
  - Komut `SceneEngine.ReviseArguments(entry.Folder, file, photos, nextTitle)`.
  - Atelier modunda bir `SceneJob` başlar → iş ekranı.
- **Başarıda:**
  - `SaveFromJob(job.StudioFolder, …)`:
    - `Mode "atelier"`;
    - `Request`;
    - `JobId`, `JobFolder = job.JobFolder`;
    - `DerivedFrom = eski project id`;
    - `Version = SceneVersions.VersionOf(nextTitle)`;
    - `Photos = SceneSource.Photos(eski klasör) + yeni fotoğraflar`;
    - `Stages = job.Stages.Values.ToList()`.
  - `job.Dropped` boş değilse sonuç ekranında bir satır: "Points removed with their objects: a, b."
  - Açılış "Open and watch it build" ile olur.

- [ ] **Step 1: Write the failing EditMode test** `ReviseNeedsARequestOrAPhoto`:
  - Hazırlık:
    - `WORKPLACE_TEST_ENGINE=ready`;
    - geçici Projects'te Nursing kopyası, `attribution.author = "Claude + Blender 5.2 (test)"`;
    - `source/photo.jpg` (64×64 `EncodeToJPG`).
  - Adımlar:
    1. Kütüphaneyi aç.
    2. Öğenin "Revise" düğmesine bas → `revise-window` açıldı; başlık "Revise · <ad>".
    3. Start kapalı.
    4. İstek alanına "Add a lamp" yaz → Start açık.
    5. Not metni "Creates <ad> · v2. The current version stays." ile eşit.
    6. Esc kapatır.
  - Start'a basılmaz.
- [ ] **Step 2:** Implement.
- [ ] **Step 3:** Build → Unity EditMode tests geçer → `Run-HudTour.ps1 -Name t17 -Only studio`. `studio-11-revise` kontrol edilir.
- [ ] **Step 4: Commit** — `git commit -m "Revise an existing scene with a request or new photos"`

### Task 18: Son kontroller ve belgeler

**Files:**
- Modify:
  - `Runtime/DesktopBootstrap.cs`: odakta değilken kare hızı; `--fps-log`;
  - `Runtime/DesktopHudTour.cs`: tam liste;
  - `docs/DESKTOP_ARCHITECTURE.md`: kısa "Studio katmanı" bölümü (`Runtime/Studio`, `IStudioHost`, yeni Core sınıfları, `WORKPLACE_STUDIO_DATA`).

**Davranış:**

- **Kare hızı:** `OnApplicationFocus(bool focused)` → `Application.targetFrameRate = focused ? 60 : 20`.
- **`--fps-log`:** 5 sn'de bir ortalama ve en kötü kare süresini `Player.log`'a yazar.
- **`--hud-tour-only studio` sırası:** 01 home → 03 pin → 04 strip layers → 05 tour card → 06 library → 07 item menu → 08 create → 10 settings → 11 revise → 02 scene.

- [ ] **Step 1:** Implement.
- [ ] **Step 2:** Bütün otomatik kontroller:
  - Core tests → `0 failed`;
  - engine tests → `OK`;
  - Unity EditMode tests → geçer;
  - build;
  - `Run-HudTour.ps1 -Name final` (tam tur) ve `-Only studio` (üç pencere boyutu).
- [ ] **Step 3:** Kare hızı: `--fps-log` ile ana sayfada tur 60 sn çalışır. Ortalama ≤ 16.7 ms olmalı. Değilse ilk şüpheli kart arkası görüntüsü; o da sorun değilse ölçümü kullanıcıya bildir.
- [ ] **Step 4:** Elle kontrol listesi (spec "Test ve doğrulama · Elle"):
  - 20 eski projenin hepsi açılıyor;
  - Reduce motion açık ve kapalı;
  - Delete ve Undo;
  - Rebuild yeni sahne üretiyor;
  - Revise üç biçimde: yalnız istekle, yalnız fotoğrafla, ikisiyle; bir eski Atelier ve bir eski Fast projesinde; elle düzeltilmiş bir noktanın metni korunuyor mu.
  - Revise ve Rebuild gerçek Claude + Blender işidir: kullanıcının aboneliğini kullanır ve ~15 dk sürer. Kullanıcıyla birlikte, onun onayıyla çalıştırılır.
- [ ] **Step 5: Commit** — `git commit -m "Studio: frame rate when unfocused, full HUD tour and architecture notes"`
- [ ] **Step 6:** Kabul: uygulama kullanıcıyla birlikte açılıp gezilir (spec "Kabul"). Push sorulmadan yapılmaz.
