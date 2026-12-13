# Workplace Studio · Sahne ekranı — Uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Preview'da sahneyi pencerenin tamamına yaymak. Sahnenin üstünde yalnız şunlar kalır: kontrol hapı, Piko, küçük noktalar ve kümeler, seçilen noktanın ileri/geri'li kartı, açılır liste ve kısa bildirimler. Editor bugünkü gibi çalışır.

**Architecture:** Kümeleme, nokta sırası ve kamera kararları Core'da yazılır ve .NET'te test edilir. Sahnenin üstündeki parçalar `Runtime/Studio/` altında küçük sınıflardır: hap, noktalar, kart, liste, solan etiket. `DesktopBootstrap`'a yeni bir kısmi dosya eklenir (`Runtime/DesktopScenePreview.cs`). Bu dosya Preview düzenini açıp kapar, parçaları kurar ve her karede besler. Inspector içeriğini üreten beş metot içeriği `details` yuvasına ekler. Yuva Preview'da kartın içi, başka her yerde Inspector'dır.

**Tech Stack:** Unity 6000.6.7f1, URP, UI Toolkit (arayüz C#'ta kurulur), InputSystem. Core: .NET 10, C# 9, Newtonsoft.Json. Core testleri `desktop-tests`'in kendi koşucusuyla yazılır: `Test("…", () => { Check(…); })`. Unity testleri NUnit `[UnityTest]` ile play mode'da koşar; arayüz `InputGateTestWindow` içinde durur.

**Spec:** `docs/superpowers/specs/2026-12-13-scene-screen-design.md`. Her görev spec'in bir bölümüne dayanır; uygulayıcı ikisini birlikte okur. Kod incelemesinden çıkan kararlar bu plana işlendi.

## Global Constraints

- **Dal ve git:**
  - Kod `feature/scene-screen` dalında yazılır. Dal `feature/studio-home` ucundan açılır (Görev 0); böylece Proje 1'in dalı ayrı incelenebilir kalır.
  - Push yok; main'e hiçbir şey gitmez.
  - Commit mesajları sade İngilizce cümleler. `Co-Authored-By` ya da "Generated with Claude Code" satırı yok.
  - Yalnız görevin dosyaları stage edilir. Şu ilgisiz değişikliklere dokunulmaz: `Assets/UniversalRenderPipelineGlobalSettings.asset`, `Assets/_Project/Desktop/Resources/ClearPlasticVariant.mat`, `Assets/_Project/Desktop/Resources/DesktopPipeline.asset`, `Assets/_Project/Settings/URP_Settings.asset`, `ProjectSettings/*.asset`.
  - Yeni `.cs` dosyalarının `.meta` dosyalarını Unity üretir (test koşusu ya da build). Üretildikleri görevde commit edilirler.
- **Mimari:**
  - Core'da `UnityEngine` yok.
  - Piko'nun dosyalarına dokunulmaz (Bartu'nun işi). Sahne kodu Piko'nun öğelerini yalnız okur: `piko-avatar`, `piko-chat-panel` ve `piko-practice-help` için `worldBound` ve `resolvedStyle.display`.
- **Dil:** C# 9 (`LangVersion 9.0`), `TreatWarningsAsErrors`.
- **Arayüz metni İngilizce, aynen:**
  - Hap: "Points", "List", "Overview", "Training", "Editor", "⋯", "Home". Points ipucu: "Show or hide points (H)".
  - ⋯ menüsü: "Previous view", "Spectator", "Full screen (F11)", "Controls".
  - Training menüsünün grup başlıkları: "Training", "Exam".
  - İmleç etiketi: "Esc · release cursor".
  - Kart: "POINT {n} OF {m}", "More", "‹", "{n} / {m}", "›", "×".
  - Karta taşınan içeriğin metni değişmez: "Training", "Open on YouTube", cihaz denetimleri.
  - Yardım etiketi: `LateUpdate`'teki bugünkü dört `hint` metni. Cihazlı odada sonuna " · Left-click or E to inspect equipment" eklenir.
- **Ölçüler ve renkler** (spec'in kurucuya bıraktığı değerler; Proje 1'in renkleri):
  - Koyu yarı saydam zemin `rgba(13,12,10,.84)`; yazı ink `#ece7dc`; vurgu amber `#f2a93b`; amber üstündeki yazı `#17130c`.
  - Sahnenin üstündeki başlık `rgba(246,241,232,.88)` ve `text-shadow: 0 1px 6px rgba(0,0,0,.6)`.
  - Hap: 44 px yüksek, alttan 24 px, köşe 22 px. Points açıkken yazısı amber (`hap-button--on`).
  - Nokta: görünen 10 px amber daire, tıklama alanı 28 px.
  - Küme: 22 px amber daire, içinde sayı. Kümeleme mesafesi 28 px (`PointClusters.Radius`). Kümeye en fazla 0,35 m yaklaşılır (`ClusterApproach.MinDistance`).
  - Kart: 340 px geniş. Açıklama en çok 4 satır (80 px). Kart en çok sahne yüksekliğinin %60'ı kadar uzar.
  - Liste: soldan 16 px, üstten 16 px, alttan 84 px; 300 px geniş; köşe 12 px.
  - Başlık sol üstte (28, 24). Yardım etiketi altta ortada, hapın 16 px üstünde; koyu zeminde ink yazı, köşe 10 px.
  - `stage` içindeki sıra, alttan üste: `markerLayer`, noktalar (Görev 5), kart katmanı (Görev 6), liste (Görev 4), başlık, yardım, hap. Piko sahneye girişte en üste bağlanır.
- **Süreler ve eğriler:**
  - Bu işin kamera hareketleri bugünkü `GoTo` ile aynı süre ve eğriyi kullanır: `navigation.MoveTo`'nun varsayılanı (0,8 sn). Yakın plan ve küme yaklaşması `ignoreObstacles: true` ile gider (`FocusHotspot` gibi).
  - Başlık ve yardım etiketi 4 sn görünür, sonra 0,8 sn'de `ease-out-cubic` ile solar.
  - Bildirim 3 sn durur.
  - Hap kayması 0,4 sn `ease-in-out-cubic`. Liste 0,3 sn `ease-out-cubic`. Kart, bugünkü `PointCard`'ın belirme ve kaybolma sürelerini kullanır.
- **Pencere:** 1280×720 ile 2560×1440 arasında düzgün görünür. PanelSettings `ConstantPixelSize`; USS'te `vw` yok, pencereye bağlı ölçüler C#'ta hesaplanır.
- **Kare hızı:** `--fps-log` ile sahne yüklendikten sonraki 5 sn'lik pencerelerde ortalama kare süresi 16,7 ms'yi geçmez.
- **Bugünkü kurallar korunur:**
  - Preview'da nokta yalnız etkin alandaysa ya da kameraya 2 m'den yakınsa görünür (`PreviewHotspotDistance`).
  - Watch build sürerken işaret yok (`forge == null`).
  - Sınavda liste ve noktalar yok.
  - Noktaya tıklamak kamerayı oynatmaz: `ActivateHotspot(id, moveToArea: false)`.
  - Bugün anlık olan üç kamera geçişi değişmez: eğitim ve sınav başlangıcı (`DesktopTrainingUI.cs`), alıştırma odasından dönüş (`DesktopEquipmentPractice.cs`), `FocusHotspot`'ın yedek yolu.
  - Ana sayfadan sahneye giriş (`PinTransition`) ve dönüş değişmez.
  - Cihaz alıştırma odası (`equipmentPractice != null`) bugünkü düzeninde kalır; `Message()` orada durum çubuğuna yazar.
- **Testlerin sayısı azalmaz.** Başlangıç: Unity 30, Core 94.
- **Testler her görevin sonunda yeşildir.** Bu yüzden Preview'daki paneller adım adım kalkar: çubuklar Görev 3'te, Scene Explorer Görev 4'te (yerine liste gelir), Inspector Görev 6'da (yerine kart gelir). Bir görev bir testi kırıyorsa testi o görev günceller.
- **Klavye testlerde benzetilmez** (InputSystem test çerçevesi bağlı değil). H ve F11 için `ShortcutGuard` test edilir. Esc yerine testler `host.Shell.HandleEscape()` çağırır. Gerçek tuşlar Görev 10'da elle denenir.
- **Komutlar** (repo kökünden):
  - Core: `dotnet run --project desktop-tests/DesktopCoreTests.csproj -- .` Son satır: `Desktop core: <n> passed, 0 failed.`
  - Unity: `powershell -ExecutionPolicy Bypass -File desktop-tools/Test-Unity.ps1`. Görev 3'ten sonra `-Filter <regex>` alır ve test başına bir `Passed <tam ad>` satırı yazar. Çıktıda `Unity test raporu:` görünmeli. Tam koşu yaklaşık 4 dk sürer.
  - Build: `powershell -ExecutionPolicy Bypass -File desktop-tools/Build-Windows.ps1`. Çıktıda `Uygulama: ...\Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe` görünmeli.
  - Tur: `powershell -ExecutionPolicy Bypass -File desktop-tools/Run-HudTour.ps1 -Name <ad> -Only scene [-Width 1280 -Height 720]` (Görev 9). PNG'ler `Builds/HudTour/<ad>/` altına yazılır.
  - Unity Editor projeyi açık tutuyorsa Unity testleri ve build başarısız olur. O durumda kullanıcıdan Editor'ü kapatmasını iste.
  - Tur 1–3 dk boyunca masaüstünde bir Studio penceresi açar. Çalıştırmadan önce kullanıcıya söyle.

## Review Focus

1. **Pencere boyu değişirken açık parçalar** (kenardan sürükleme, F11, 1280×720 ↔ 2560×1440): kart, liste, hap ve noktalar yeni boyda yerini bulur; kart hapın ve Piko'nun altına girmez. Test: Görev 6 `CardFollowsAWindowResize`.
2. **Noktası ya da alanı olmayan sahne** (yeni Atelier sahnesi, boş ithal model): liste yalnız "Environment overview" gösterir, hap çalışır, hata çıkmaz. Test: Görev 4 `ListOfAnEmptySceneShowsOnlyTheOverview` ve Görev 1'de boş proje.
3. **Çok uzun ya da boşluksuz metin** (uzun açıklama, tek parça uzun başlık): kart %60'ı aşmaz, içi kayar, başlık kartın dışına taşmaz. Test: Görev 6 `LongTextScrollsInsideTheCard`.
4. **Kamera süzülürken art arda basmak** (› üç kez üst üste): son istek kazanır, kart son noktada açılır, kamera takılı kalmaz. Test: Görev 7 `QuickPressesEndOnTheLastPoint`.
5. **Kart ya da liste açıkken mod değişimi** (Editor'e geçmek, Home): Preview parçaları kapanır, Preview'a dönünce temiz gelir. Test: Görev 6 `EditorClosesTheCardAndTheList`.

## Dosya haritası

Yollar `Assets/_Project/Desktop/` altındadır; `desktop-tests/`, `desktop-tools/` ve `docs/` repo kökündedir.

| Dosya | Görev | Sorumluluk |
|---|---|---|
| `Core/StudioSettings.cs` | 1 | `showPoints` ayarı |
| `Core/ScenePoints.cs` (yeni) | 1, 2 | `MarkerCluster`, `PointClusters`, `PointOrder`, `PointMove`, `ClusterApproach` |
| `Core/StudioCamera.cs` | 2 | `CloseUpPose.InFrame` |
| `Core/StudioLayout.cs` | 2 | `CardPlacement.Dock` |
| `desktop-tests/SceneScreenCoreTests.cs` (yeni), `desktop-tests/Program.cs` | 1, 2 | Core testleri |
| `desktop-tools/Test-Unity.ps1` | 3 | `-Filter`, test başına sonuç satırı |
| `Runtime/DesktopScenePreview.cs` (yeni) | 3–8 | Preview düzeni, parçaların kurulumu ve her kare beslenmesi, Points, kart ve kamera kararları |
| `Runtime/Studio/SceneHap.cs` (yeni) | 3 | hap, ⋯ menüsü, imleç etiketi, Piko'dan kayma |
| `Runtime/Studio/FadingLabel.cs` (yeni) | 3 | 4 sn sonra solan etiket (başlık, yardım) |
| `Runtime/Studio/ShortcutGuard.cs` (yeni) | 3 | yazı alanı odaktayken H ve F11'i durdurur |
| `Runtime/Studio/SceneDrawer.cs` (yeni) | 4 | soldan açılan liste |
| `Runtime/Studio/SceneDots.cs` (yeni) | 5 | noktalar, kümeler, fare üstü etiketi, küme listesi |
| `Runtime/Studio/PointCardFrame.cs` (yeni), `Runtime/Studio/PointCard.cs` | 6 | iki kartın ortak çerçevesi; ana sayfa kartı bunun üstüne kurulur |
| `Runtime/Studio/ScenePointCard.cs` (yeni) | 6, 7 | sahne kartı: içerik yuvası, More, ileri/geri |
| `Runtime/DesktopBootstrap.cs` | 3–8 | düzen değişimi, işaretler, tuşlar, Inspector yönlendirmesi, `Message`/`Status` |
| `Runtime/DesktopStudioHost.cs` | 3, 8 | sahneye giriş, ana sayfaya dönüş |
| `Runtime/DesktopTrainingUI.cs` | 3 | haptan açılan Training menüsü |
| `Runtime/DesktopEquipmentUI.cs` | 3, 4, 6, 8 | cihaz ipucu, listedeki cihazlar, cihaz içeriği `details`'e |
| `Runtime/DesktopEquipmentPractice.cs` | 6 | Training düğmesi `details`'e, `FramePractice` |
| `Runtime/DesktopHotspotVideo.cs` | 6 | video kartta: görünürlük, kırpma, YouTube'un durgun resmi |
| `Runtime/Studio/StudioShell.cs` | 8 | üstte bildirim |
| `Resources/Studio.uss` | 3–8 | yeni parçaların stilleri |
| `Runtime/DesktopHudTour.cs`, `desktop-tools/Run-HudTour.ps1` | 9 | sahne turu, Pist 27 |
| `Tests/Editor/SceneScreenTests.cs` (yeni), `StudioShellTests.cs` (`partial`), `UiTestHelpers.cs` (yeni), `NursingRoomTests.cs` | 3–8 | Unity testleri |
| `docs/DESKTOP_ARCHITECTURE.md` | 10 | "Sahne ekranı" notu |

---

### Görev 0: Başlangıç

Kod yazılmaz. Çalışma ağacında Watch build'le ilgili, commit edilmemiş iki düzeltme var. Bu planın görevleri aynı dosyalara dokunduğu için önce onlar kendi commit'lerine girer.

- [ ] **Adım 1: Kullanıcıya sor.** İki commit önerilir; kullanıcı onaylamadan devam edilmez.
  - "Watch build frames the place being built, not the airfield around it": `Assets/_Project/Desktop/Runtime/SceneForge.cs`, `Assets/_Project/Desktop/Tests/Editor/SceneForgeTests.cs`, `SceneForgeTests.cs.meta`.
  - "No point markers while Watch build plays": `Assets/_Project/Desktop/Runtime/DesktopBootstrap.cs`, `Assets/_Project/Desktop/Tests/Editor/StudioShellTests.cs`.
- [ ] **Adım 2: Dalı aç.** `git switch -c feature/scene-screen`. `git log -2 --oneline` iki yeni commit'i göstermeli.
- [ ] **Adım 3: Başlangıç sayıları.** Core: `Desktop core: 94 passed, 0 failed.` Unity: rapor `Passed`, 30 test.

### Görev 1: Core — Points ayarı, kümeler ve nokta sırası

Spec: "Points", "Noktalar" (kümeler), "Nokta kartı" (sıra), "Kod yapısı" (Core).

**Files:**
- Modify: `Assets/_Project/Desktop/Core/StudioSettings.cs`
- Create: `Assets/_Project/Desktop/Core/ScenePoints.cs`
- Create: `desktop-tests/SceneScreenCoreTests.cs`
- Modify: `desktop-tests/Program.cs:951` (`StudioCoreTests();` satırının altına `SceneScreenCoreTests();`)

**Interfaces:**
- Produces:
  - `StudioSettings.showPoints` (`bool`, ilk değer `true`, JSON alanı `showPoints`).
  - `public sealed class MarkerCluster { public IReadOnlyList<int> Members { get; } public ScreenPoint Center { get; } }`. `Members` girdideki sıra numaralarıdır, artan sırada. `Center` üyelerin ortalamasıdır.
  - `public static class PointClusters { public const float Radius = 28; public static IReadOnlyList<MarkerCluster> Group(IReadOnlyList<ScreenPoint> points, float radius = Radius); }`
  - `public static class PointOrder { public static IReadOnlyList<Hotspot> For(EditorDocument document); }`

- [ ] **Adım 1: Testleri yaz.** Dosya `desktop-tests/SceneScreenCoreTests.cs`; içinde `static partial class Program` ve `static void SceneScreenCoreTests()`.

```csharp
Test("points setting starts on, saves, reads back and ignores a wrong type", () =>
{
    var file = Path.Combine(temporary, "points-settings.json");
    Check(StudioSettings.Load(file).showPoints);
    new StudioSettings { showPoints = false }.Save(file);
    Check(!StudioSettings.Load(file).showPoints);
    File.WriteAllText(file, "{\"showPoints\":\"no\"}");
    Check(StudioSettings.Load(file).showPoints);
});
Test("clusters join points closer than the radius and keep a stable order", () =>
{
    ScreenPoint P(float x, float y) => new ScreenPoint(x, y);
    string Shape(IReadOnlyList<MarkerCluster> c) => string.Join(" | ", c.Select(k => string.Join(",", k.Members)));
    Check(PointClusters.Group(new ScreenPoint[0]).Count == 0);
    Check(Shape(PointClusters.Group(new[] { P(0, 0), P(100, 0) })) == "0 | 1");
    var near = PointClusters.Group(new[] { P(0, 0), P(20, 0) });
    Check(Shape(near) == "0,1" && near[0].Center.X == 10 && near[0].Center.Y == 0);
    Check(Shape(PointClusters.Group(new[] { P(0, 0), P(28, 0) })) == "0 | 1");          // exactly the radius: apart
    Check(Shape(PointClusters.Group(new[] { P(0, 0), P(27.99f, 0) })) == "0,1");
    Check(Shape(PointClusters.Group(new[] { P(0, 0), P(20, 0), P(40, 0) })) == "0,1,2"); // a chain is one cluster
    var points = new[] { P(500, 0), P(0, 0), P(10, 0), P(505, 3) };
    Check(Shape(PointClusters.Group(points)) == "0,3 | 1,2");
    Check(Shape(PointClusters.Group(points)) == Shape(PointClusters.Group(points)));
});
Test("point order follows the area tree, then points without an area", () =>
{
    var doc = new EditorDocument();
    doc.zones.Add(new Area { id = "b", title = "B", order = 1 });
    doc.zones.Add(new Area { id = "a1", title = "A1", parentZoneId = "a" });
    doc.zones.Add(new Area { id = "a", title = "A", order = 0 });
    foreach (var (id, zone) in new[] { ("p1", "b"), ("p2", "a1"), ("p3", "a"), ("p4", (string)null), ("p5", "missing"), ("p6", "a") })
        doc.hotspots.Add(new Hotspot { id = id, title = id, zoneId = zone });
    Check(string.Join(",", PointOrder.For(doc).Select(s => s.id)) == "p3,p6,p2,p1,p4,p5");
    Check(PointOrder.For(new EditorDocument()).Count == 0);
});
```

- [ ] **Adım 2: Çalıştır, kırıldığını gör.** Core komutu. Beklenen: derleme hatası, `'StudioSettings' does not contain a definition for 'showPoints'`.
- [ ] **Adım 3: Uygula.**
  - `StudioSettings`: alan `public bool showPoints = true;`. `Load` içinde `settings.showPoints = Flag(json, "showPoints", settings.showPoints);`.
  - `PointClusters.Group`: aralarındaki uzaklık `radius`'tan **küçük** olan her çift aynı kümeye girer (birleşim-bul; O(n²) yeter). Kümeler en küçük üyelerine göre, üyeler artan sırada dizilir.
  - `PointOrder.For`: `RenderTree` ile aynı sıra. Kökten başlayıp derinlik önce `AreaHierarchy.Children(document, parent)` gezilir: önce alanın kendi noktaları dosya sırasıyla, sonra alt alanları. En sonda ağaçta yer almamış bütün noktalar gelir, dosya sırasıyla: `zoneId`'si boş olanlar ve var olmayan bir alanı gösterenler (`RenderTree`'nin "Unassigned points" bölümü). Böylece her nokta sırada tam bir kez bulunur. Döngü olmadığı varsayılır (`TrainingValidation` yüklemede reddeder).
- [ ] **Adım 4: Çalıştır.** Beklenen: `Desktop core: 97 passed, 0 failed.`
- [ ] **Adım 5: Commit.**

```bash
git add Assets/_Project/Desktop/Core/StudioSettings.cs Assets/_Project/Desktop/Core/ScenePoints.cs desktop-tests/SceneScreenCoreTests.cs desktop-tests/Program.cs
git commit -m "Core: points setting, marker clusters and the order of a scene's points"
```

`ScenePoints.cs.meta` Unity'nin ilk koşusunda üretilir; Görev 3'te commit edilir.

### Görev 2: Core — kadraj, ileri/geri kararı, küme yaklaşması, köşedeki kart

Spec: "Nokta kartı" (ileri/geri, yer yoksa etiket), "Noktalar" (kümeler).

**Files:**
- Modify: `Assets/_Project/Desktop/Core/StudioCamera.cs` (`CloseUpPose`)
- Modify: `Assets/_Project/Desktop/Core/ScenePoints.cs`
- Modify: `Assets/_Project/Desktop/Core/StudioLayout.cs` (`CardPlacement`)
- Modify: `desktop-tests/SceneScreenCoreTests.cs`

**Interfaces:**
- Consumes: `CloseUpPose.Project`, `PointClusters.Radius` (Görev 1).
- Produces:
  - `CloseUpPose.InFrame(Pose pose, float[] point, float aspect, float margin = 0) → bool`
  - `public enum PointMoveKind { AreaView, Stay, CloseUp }`
  - `PointMove.Choose(float[] point, Area area, string activeArea, Pose current, float aspect) → PointMoveKind`
  - `ClusterApproach.MinDistance = .35f` ve `ClusterApproach.For(Pose current, IReadOnlyList<float[]> members, ScreenSize screen, float radius = PointClusters.Radius, float minDistance = MinDistance) → (Pose Pose, bool Separated)`
  - `CardPlacement.Dock(ScreenSize card, ScreenRect screen, IReadOnlyList<ScreenRect> keepOut, float inset = 24) → ScreenRect`

- [ ] **Adım 1: Testleri yaz.**

```csharp
static double Distance(float[] a, float[] b) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => (a[i] - b[i]) * (double)(a[i] - b[i])));

Test("a point is in frame only in front of the camera and inside the margin", () =>
{
    var pose = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
    float aspect = 16f / 9;
    Check(CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, 3f }, aspect));
    Check(!CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, -3f }, aspect));   // behind: Project alone puts it mid-screen
    Check(!CloseUpPose.InFrame(pose, new[] { 0f, 1.6f, 0f }, aspect));    // at the eye
    var nearTop = new[] { 0f, 1.6f + 1.732f * .97f, 3f };                 // 1.5 % of the height below the top edge
    Check(CloseUpPose.InFrame(pose, nearTop, aspect) && !CloseUpPose.InFrame(pose, nearTop, aspect, .05f));
});
Test("the next point moves the camera only when it must", () =>
{
    float aspect = 16f / 9;
    var here = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
    var ward = new Area { id = "ward", camera = new Pose { position = new[] { 10f, 1.6f, 0f }, target = new[] { 10f, 1.6f, 5f }, fovDegrees = 60 } };
    var onScreen = new[] { .5f, 1.5f, 3f };
    Check(PointMove.Choose(new[] { 10f, 1.4f, 3f }, ward, "desk", here, aspect) == PointMoveKind.AreaView);
    Check(PointMove.Choose(onScreen, null, "desk", here, aspect) == PointMoveKind.Stay);
    Check(PointMove.Choose(onScreen, ward, "ward", here, aspect) == PointMoveKind.Stay);                 // its own area: no view change
    Check(PointMove.Choose(new[] { 0f, 1.6f, -3f }, ward, "ward", here, aspect) == PointMoveKind.CloseUp);
    Check(PointMove.Choose(new[] { 10f, 1.6f, -4f }, ward, "desk", here, aspect) == PointMoveKind.CloseUp); // the ward view does not frame it
    Check(PointMove.Choose(new[] { 0f, 1.6f, -3f }, null, null, here, aspect) == PointMoveKind.CloseUp);
});
Test("the cluster approach stops where the points part, and never nearer than 0.35 m", () =>
{
    var screen = new ScreenSize(1440, 900);
    var far = new Pose { position = new[] { 0f, 1.6f, 0f }, target = new[] { 0f, 1.6f, 5f }, fovDegrees = 60 };
    var center = new[] { 0f, 1.6f, 5f };
    var pair = new[] { new[] { -.05f, 1.6f, 5f }, new[] { .05f, 1.6f, 5f } };
    var (pose, separated) = ClusterApproach.For(far, pair, screen);
    Check(separated && Distance(pose.target, center) < 1e-4 && pose.fovDegrees == 60);
    Check(Distance(pose.position, center) < 5 && Distance(pose.position, center) >= .35 - 1e-4);
    var a = CloseUpPose.Project(pose, pair[0], 1.6f); var b = CloseUpPose.Project(pose, pair[1], 1.6f);
    Check(Math.Abs(a.x - b.x) * 1440 >= 28 * 1.3 - .5);
    var (tight, apart) = ClusterApproach.For(far, new[] { new[] { 0f, 1.6f, 5f }, new[] { .0005f, 1.6f, 5f } }, screen);
    Check(!apart && Math.Abs(Distance(tight.position, new[] { .00025f, 1.6f, 5f }) - .35) < 1e-3);
    var close = new Pose { position = new[] { 0f, 1.6f, 4.8f }, target = center, fovDegrees = 60 };
    Check(Distance(ClusterApproach.For(close, pair, screen).Pose.position, close.position) < 1e-4); // already nearer: no step back
});
Test("a docked card sits top right and ends above what it must not cover", () =>
{
    var screen = new ScreenRect(0, 0, 1440, 900);
    var free = CardPlacement.Dock(new ScreenSize(340, 200), screen, null);
    Check(free.X == 1076 && free.Y == 24 && free.Width == 340 && free.Height == 200);
    var clipped = CardPlacement.Dock(new ScreenSize(340, 600), screen, new[] { new ScreenRect(1000, 500, 440, 400) });
    Check(clipped.X == 1076 && clipped.Y == 24 && clipped.Height == 452);
    Check(CardPlacement.Dock(new ScreenSize(340, 200), new ScreenRect(0, 0, 300, 400), null).X == 0);
});
```

- [ ] **Adım 2: Çalıştır, kırıldığını gör.** Beklenen: derleme hatası, `'CloseUpPose' does not contain a definition for 'InFrame'`.
- [ ] **Adım 3: Uygula.**
  - `InFrame`: `Project` ile aynı taban (ileri, sağ, yukarı). Nokta kameranın 5 cm'den fazla önünde olmalı; `Project`'in verdiği x ve y `[margin, 1 − margin]` aralığında olmalı.
  - `PointMove.Choose`, sırayla:
    1. `area != null && area.id != activeArea && InFrame(area.camera, point, aspect, .05f)` ise `AreaView`;
    2. değilse ve `InFrame(current, point, aspect)` ise `Stay`;
    3. değilse `CloseUp`. Yakın planı çağıran kurar (Görev 7).
  - `ClusterApproach.For`: aşağıdaki yol.
  - `CardPlacement.Dock`:
    - `x = max(screen.X, screen.Right − inset − card.Width)`, `y = screen.Y + inset`.
    - Kartın sütunuyla (`x … x + card.Width`) kesişen ve `y`'nin altında başlayan bölgelerden en üstte olanın üst kenarına bakılır. Kart o kenarın `inset` px üstünde biter.
    - Yükseklik hiçbir zaman `card.Height`'ı geçmez.

```text
ClusterApproach.For:
  center = üyelerin ortalaması; aspect = screen.Width / screen.Height
  d0 = |göz − center|; yön = (göz − center) / d0   (d0 < 1e-6 ise yön = kameranın arkası)
  Parted(p) = her üye InFrame(p) ve her çiftin piksel uzaklığı (Project × ekran boyu) ≥ radius × 1.3
  d0 ≤ minDistance ise: göz yerinde kalır, hedef center olur → (o poz, Parted(o poz))
  k = 0 … 24 için: d = d0 × (minDistance / d0)^(k / 24); p = { göz = center + yön × d, hedef = center, fov aynı }
      Parted(p) olan ilk p → (p, true)
  hiçbiri değilse → (minDistance'taki p, false)
```

- [ ] **Adım 4: Çalıştır.** Beklenen: `Desktop core: 101 passed, 0 failed.`
- [ ] **Adım 5: Commit.**

```bash
git add Assets/_Project/Desktop/Core/StudioCamera.cs Assets/_Project/Desktop/Core/ScenePoints.cs Assets/_Project/Desktop/Core/StudioLayout.cs desktop-tests/SceneScreenCoreTests.cs
git commit -m "Core: framing check, next-point camera rule, cluster approach and docked cards"
```

### Görev 3: Preview düzeni ve hap

Spec: "Preview düzeni" (Sahne, Hap, Yardım yazısı, Tam ekran), "Editor düzeni", "Öteki durumlar".

Bu görevin sonunda Preview'da Studio'nun üst çubuğu, araç çubuğu ve durum çubuğu gizlidir; hapta Overview, Training, Editor, ⋯ ve Home vardır. Scene Explorer ve Inspector bugünkü kurallarıyla durur. Liste Görev 4'te, Points Görev 5'te, kart Görev 6'da gelir.

**Files:**
- Modify: `desktop-tools/Test-Unity.ps1`
- Create: `Assets/_Project/Desktop/Runtime/DesktopScenePreview.cs`
- Create: `Assets/_Project/Desktop/Runtime/Studio/SceneHap.cs`, `FadingLabel.cs`, `ShortcutGuard.cs`
- Modify: `Assets/_Project/Desktop/Runtime/DesktopBootstrap.cs` (`BuildShell`, `UpdatePanels`, `LateUpdate`, `UpdateContext`)
- Modify: `Assets/_Project/Desktop/Runtime/DesktopStudioHost.cs` (`EnterWorkspace`, `ShowHome`)
- Modify: `Assets/_Project/Desktop/Runtime/DesktopTrainingUI.cs`
- Modify: `Assets/_Project/Desktop/Runtime/DesktopEquipmentUI.cs` (`equipmentBadge`)
- Modify: `Assets/_Project/Desktop/Resources/Studio.uss`
- Modify: `Assets/_Project/Desktop/Tests/Editor/StudioShellTests.cs`
- Create: `Assets/_Project/Desktop/Tests/Editor/SceneScreenTests.cs`, `UiTestHelpers.cs`
- Modify: `Assets/_Project/Desktop/Tests/Editor/NursingRoomTests.cs`

**Interfaces:**
- Consumes: `IStudioHost.Scenes`, `IStudioHost.EnterScene(SceneEntry, EnterMode.Open)`, `SceneKind.Team`, `IStudioHost.Shell.HandleEscape()`.
- Produces:
  - `DesktopBootstrap.PreviewLayout => project != null && !editing && equipmentPractice == null`
  - `void UpdatePreviewLayout()` (`UpdatePanels`'in sonunda çağrılır), `void UpdateScenePreview()` (her kare), `void ShowControls()`, `void ToggleFullScreen()`.
  - Araç çubuğundaki iki lambda metot olur: `void GoToPreviousView()`, `void ToggleSpectator()`.
  - `public sealed class SceneHap`:
    - `SceneHap(VisualElement parent)`
    - `Button AddButton(string name, string text, Action click, string tooltip = null, int index = -1)`
    - `void SetOn(string name, bool on)`, `void SetShown(string name, bool shown)`
    - `void Update(bool visible, bool captured, Rect avoid)`
    - `Rect Bounds` — görünen hap ya da imleç etiketinin `worldBound`'u.
  - `public sealed class FadingLabel` — `FadingLabel(VisualElement parent, string className)`; `void Show(string text, float seconds = 4)`; `void SetText(string text)`; `void Hide()`. Sınıflar: `fading-label`, gösterilirken ayrıca `fading-label--shown`.
  - `public static class ShortcutGuard { public static bool Allows(Focusable focused); }` — odak bir `TextField`'da ya da onun içindeyse `false`.
  - Testler: `StudioShellTests` artık `partial`. Yeni yardımcılar: `IEnumerator OpenScene(Action<TrainingProject> change = null)`, `Button Visible(string text)`, `IEnumerator ChooseMenuRow(string text)`, `UiTestHelpers.IsShown(VisualElement)`.

- [ ] **Adım 1: Test aracını genişlet.** `Test-Unity.ps1`:
  - yeni parametre `[string]$Filter = 'WorkplaceStudio.Tests'`; `-testFilter` bu değeri tırnak içinde alır;
  - rapor okunduktan sonra, sonuç denetiminden önce her `//test-case` için `"{result} {fullname}"` satırı yazılır.

- [ ] **Adım 2: Testleri yaz.**
  - `StudioShellTests` `partial` olur; yeni testler `SceneScreenTests.cs`'te, aynı sınıfın ikinci parçasındadır.
  - Her `[UnityTest]`, bugünkü testler gibi `EnterPlayMode`'dan sonra ayrı bir `…InPlayMode()` metodunu çağırır.
  - `OpenScene(change)`:
    - `LoadStudio` çağırır.
    - `change` yoksa ekibin hemşirelik odasına girer: `host.Scenes.First(e => e.Kind == SceneKind.Team && e.EnvironmentId == "nursing-skills-room")`.
    - `change` varsa odanın kopyasını, `change` uygulanmış olarak `Projects/scene-copy` klasörüne kaydeder ("Scene copy" başlığıyla, `WatchBuildShowsNoPointsUntilTheSceneIsBuilt`'teki gibi) ve ona girer.
    - `EnterMode.Open` kullanır; `scene-hap` görünene ve `DesktopNavigation.Ready` olana kadar bekler (60 sn).
  - `UiTestHelpers.IsShown(e)`: öğe ve bütün ataları `resolvedStyle.display != None` ise `true`.
  - `ChooseMenuRow(text)`: açık `GenericDropdownMenu`'de metni `text` olan satırı seçer. Yol, `NursingRoomTests.SelectLesson`'ın `GenericDropdownMenu` dalındaki yoldur: menüye odak, ok tuşu, Submit.
    - Training menüsündeki grup başlıkları devre dışı satırlardır. Ok tuşunun onları atlayıp atlamadığı ilk koşuda görülür; adım sayısı buna göre ya yalnız seçilebilir satırlarla ya da bütün satırlarla hesaplanır.
    - `SelectLesson`'ın Preview yolu aynı sayımı kullanır.

```csharp
[Test] public void ShortcutsIgnoreKeysWhileTyping()
{
    Assert.That(ShortcutGuard.Allows(null), Is.True);
    Assert.That(ShortcutGuard.Allows(new Button()), Is.True);
    var field = new TextField();
    Assert.That(ShortcutGuard.Allows(field), Is.False);
    Assert.That(ShortcutGuard.Allows(field.Q(className: TextField.inputUssClassName)), Is.False);
}
// PreviewFillsTheWindowAndEditorBringsThePanelsBack
//   OpenScene() →
//   "studio-topbar", "toolbar", "statusbar" sınıflı öğeler IsShown değil;
//   stage.worldBound'un üstü 0, altı pencerenin altı (±1 px); navigation.View.rect.y 0 ve height 1 (±.01);
//   hapın düğme metinleri sırayla { "Overview", "Training", "Editor", "⋯", "Home" }.
//   Press(hap-editor) → üst çubuk, araç çubuğu, sidebar, inspector, statusbar IsShown; scene-hap değil.
//   Press(Visible("Preview")) → üç çubuk yeniden gizli, hap görünür.
// HapHidesWhileAJobRunsAndComesBack
//   OpenScene() → Press(hap-training), ChooseMenuRow(odanın ilk bedTrainings başlığı) → hap gizli;
//   Press(Visible("Leave training")) → hap görünür.
//   Press(hap-training), ChooseMenuRow(ilk bedExams başlığı) → hap gizli;
//   Press(Visible("Finish exam")) → (sonuç penceresi çıkarsa kapat) → hap görünür.
// HapSlidesAwayFromPikoChatAndComesBack
//   OpenScene() (pencere bugünkü gibi 1200×700) → piko-chat-panel var (önkoşul); ortadaki hap dikdörtgenini kaydet;
//   piko-chat-panel.style.display = Flex (Piko'nun kodu değişmez) → bir kare sonra
//   kaydedilen dikdörtgen sohbet paneliyle kesişiyor (önkoşul);
//   3 sn içinde hap sohbetle kesişmiyor ve merkezi sola kaymış;
//   display = None → 3 sn içinde merkez yeniden ortada (±2 px).
// SceneTitleAndHelpFadeAfterFourSeconds
//   OpenScene() → scene-title'ın metni odanın title'ı, scene-help'in metni "WASD" içeriyor; ikisinde de fading-label--shown;
//   stage-help ve equipment-badge IsShown değil;
//   4,5 sn sonra ikisinde de fading-label--shown yok;
//   Press(hap-more), ChooseMenuRow("Controls") → scene-help yeniden fading-label--shown.
```

  - `WatchBuildShowsNoPointsUntilTheSceneIsBuilt`'e eklenir: build sürerken `scene-hap`, `scene-title` ve `scene-help` gösterilmiyor; Skip'ten sonra hap görünür.
  - `NursingRoomTests`:
    - `FindButton(text)` önce görünen (`IsShown`) düğmeler arasında arar; görünen yoksa bugünkü gibi ilk eşleşeni döner. Böylece Preview'da "Editor" hapın düğmesini bulur. Gizli araç çubuğundaki düğmelerin kendi `style.display`'ine bakan `NursingRoomTests.cs:1141-1142` de çalışmaya devam eder.
    - `NursingRoomTests.cs:1141-1142`'nin yanına: Preview'da `hap-training` gösteriliyor (sınav kaldı).
    - `SelectLesson` Preview'dayken (`hap-training` gösteriliyorsa) `menuButton` yerine `hap-training`'e basar; Training ve Exam aynı menüde. Editor'de bugünkü gibi çalışır.
    - `FindButton("Training")` artık hapın Training düğmesini bulur. Alıştırma düğmesine bakan `NursingRoomTests.cs:656` bu yüzden düğmeyi açıkça Inspector'da arar.
    - Ek assert: alıştırma odasındayken `scene-hap` gösterilmiyor.

- [ ] **Adım 3: Çalıştır, kırıldığını gör.** `Test-Unity.ps1 -Filter 'StudioShellTests\.(Preview|Hap|SceneTitle|Shortcuts|WatchBuild)'`. Beklenen: derleme hatası, `The name 'ShortcutGuard' does not exist in the current context`.

- [ ] **Adım 4: Uygula.**
  - **Düzen.**
    - `BuildShell`: yereldeki `toolbar` ve `bottom` alan olur (`toolbar`, `statusbar`). Sonunda `BuildScenePreview()` çağrılır; hap, başlık (`scene-title`) ve yardım (`scene-help`) `stage`'e eklenir. Piko sahneye girişte `stage`'e sonradan bağlandığı için onların üstünde kalır.
    - `UpdatePreviewLayout`:
      - kökte `scene--immersive` sınıfı `PreviewLayout` ile açılıp kapanır;
      - Preview'da `toolbar` ve `statusbar` `DisplayStyle.None` olur;
      - Preview'da `movementHelp` ve `equipmentBadge` gizlenir; Editor'de bugünkü gibi görünürler.
    - USS: `.scene--immersive .studio-topbar { display: none; }` ve `.scene--immersive .studio-below-bar { margin-top: 0; }`.
    - `UpdateViewport` değişmez: sahne alanı büyüyünce kamera da büyür.
    - `ShowHome` `scene--immersive`'i kaldırır; hapı ve iki etiketi gizler.
  - **Hap.**
    - Düğmeler: `hap-overview` → `ReturnToOverview`; `hap-training` → `ShowPreviewLessonMenu(button)`; `hap-editor` → `SetMode(true)`; `hap-more` → ⋯ menüsü; `hap-home` → `GuardChanges(() => ShowHome())`.
    - Training düğmesi yalnız `project.bedTrainings.Count + project.bedExams.Count > 0` iken görünür (`UpdateContext`).
    - ⋯ menüsü bir `GenericDropdownMenu`:
      - "Previous view": `previousViews` boşsa devre dışı;
      - "Spectator": `navigation.Spectator` iken işaretli; `ToggleSpectator()` sonunda `ShowControls()` çağırır;
      - "Full screen (F11)": tam ekrandayken işaretli;
      - "Controls": `ShowControls()`.
    - `ShowPreviewLessonMenu(VisualElement anchor)` tek bir `GenericDropdownMenu` açar. İçinde sırayla devre dışı "Training" başlığı ve eğitimler (`BeginBedTraining`), ayraç, devre dışı "Exam" başlığı ve sınavlar (`BeginBedExam`). Boş grup yazılmaz.
    - Görünürlük her karede hesaplanır: `PreviewLayout && forge == null && activeExam == null && activeTraining == null`. Fare yakalıyken (`navigation.Captured`) hap gizlenir; yerinde `scene-cursor-chip` ("Esc · release cursor") durur.
    - Piko'dan kayma: `piko-chat-panel` görünüyorsa ve ortadaki hap dikdörtgeni (16 px payla) sohbetin `worldBound`'uyla kesişiyorsa `left = max(24, sohbet.xMin − 16 − hapGenişliği)`. Değilse hap ortadadır. `left` geçişi 0,4 sn sürer. Stil yalnız değer değişince yazılır.
  - **Başlık ve yardım.**
    - `EnterWorkspace`: `sceneTitle.Show(project.title)` ve `ShowControls()`.
    - Watch build sürerken ikisi de gizli. Build bitince (önceki karede `forge != null`, bu karede `null`) ikisi yeniden 4 sn gösterilir.
    - `ShowControls()`: yardım etiketi o anki `hint` metniyle 4 sn görünür. Cihazlı odada (`boundEquipment != null`) sonuna " · Left-click or E to inspect equipment" eklenir. `LateUpdate` metin değişince `SetText` çağırır.
  - **Tam ekran.**
    - `LateUpdate`'in en başında, bütün erken dönüşlerden önce: F11 basıldıysa ve `ShortcutGuard.Allows(root.focusController?.focusedElement)` ise `ToggleFullScreen()`. Böylece ana sayfada da çalışır.
    - `ToggleFullScreen`: pencere modundaysa boyutu saklar (ilk değer 1440×900) ve `Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow)` çağırır. Değilse saklanan boyutla `FullScreenMode.Windowed`'a döner.

- [ ] **Adım 5: Çalıştır.** Önce filtreyle, sonra tam koşu. Beklenen: `Passed` satırlarında yeni beş test; rapor `Passed`; test sayısı ≥ 35.
- [ ] **Adım 6: Commit.** Görevin dosyaları ve Unity'nin ürettiği `.meta`'lar: `ScenePoints.cs.meta`, `DesktopScenePreview.cs.meta`, `SceneHap.cs.meta`, `FadingLabel.cs.meta`, `ShortcutGuard.cs.meta`, `SceneScreenTests.cs.meta`, `UiTestHelpers.cs.meta`. Mesaj: "Preview fills the window with a small control bar; Editor keeps its panels".

### Görev 4: Açılır liste

Spec: "Açılır liste (List)".

Bu görev Preview'da Scene Explorer'ı kaldırır; yerine hapın List düğmesiyle açılan liste gelir.

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/Studio/SceneDrawer.cs`
- Modify: `Runtime/DesktopScenePreview.cs`
- Modify: `Runtime/DesktopBootstrap.cs` (`BuildShell`, `UpdatePanels`, `OnStagePointer`, `ReturnToOverview`, `OpenArea`, `ActivateHotspot(string)`, `SetMode`)
- Modify: `Runtime/DesktopEquipmentUI.cs` (`AddEquipmentTree`), `Resources/Studio.uss`
- Modify: `Tests/Editor/SceneScreenTests.cs`, `NursingRoomTests.cs`

**Interfaces:**
- Consumes: `SceneHap.AddButton`, `SceneHap.SetOn` (Görev 3).
- Produces:
  - `public sealed class SceneDrawer` — `SceneDrawer(VisualElement parent)`; `VisualElement Content`; `bool IsOpen`; `void Open()`; `void Close()`; `Rect Bounds`. Açıkken sınıf `scene-drawer--open`.
  - `DesktopBootstrap.ToggleDrawer()` ve `bool CloseDrawer()` (açıksa kapatıp `true` döner; `Shell.PushEscape` ile kullanılır).

- [ ] **Adım 1: Testleri yaz.**

```csharp
// ListOpensFromTheHapAndClosesOnChoice
//   OpenScene() → sidebar IsShown değil; stage.worldBound.width pencere genişliği (±1 px); navigation.View.rect.width 1 (±.01).
//   Press(hap-list) → drawer'da scene-drawer--open; hap-list'te hap-button--on;
//   drawer içinde label'ı "Find an area or point" olan TextField, "Environment overview" düğmesi
//   ve room.editor.hotspots.Count kadar point-item.
//   Press(metni "• " + monitor.title olan point-item) → liste kapalı; kamera 2 sn içinde monitörün alan görünümünde (±5 cm).
//   Press(hap-list); host.Shell.HandleEscape() → kapalı.
//   Press(hap-list); sahnenin sağ yarısına MouseDown/MouseUp → kapalı.
//   Press(hap-editor) → arama alanı ve tree "sidebar"ın içinde.
// ListOfAnEmptySceneShowsOnlyTheOverview
//   OpenScene(p => { p.editor.hotspots.Clear(); p.editor.zones.Clear(); p.bedTrainings.Clear(); p.bedExams.Clear(); p.equipment.Clear(); })
//   → Press(hap-list) → "Environment overview" var, point-item yok; hap-training gösterilmiyor;
//   LogAssert.NoUnexpectedReceived().
```

  - `PreviewFillsTheWindow…` testindeki hap listesi `{ "List", "Overview", "Training", "Editor", "⋯", "Home" }` olur.
  - `NursingRoomTests`: Preview'dayken `point-item`'a basan adım (`NursingRoomTests.cs:353`) önce `hap-list`'e basar.
- [ ] **Adım 2: Çalıştır, kırıldığını gör.** `-Filter 'StudioShellTests\.(List|Preview)'`. Beklenen: FAIL, `hap-list` bulunamıyor (`Expected: not null`).
- [ ] **Adım 3: Uygula.**
  - `BuildShell`: arama alanı ve `tree`, `explorerContent` adlı bir kapsayıcıya girer. "Scene Explorer" başlığı sidebar'da kalır.
  - `UpdatePreviewLayout`:
    - Preview'da `sidebar` `DisplayStyle.None` olur;
    - `explorerContent` Preview'da `drawer.Content`'e, Editor'de `sidebar`'a taşınır (yalnız ebeveyn değişince).
    - `RenderTree` değişmez.
  - `hap-list` ("List") hapın ilk düğmesi olur (Görev 5 Points'i onun önüne koyar). Liste açıkken `hap-button--on`.
  - Liste açılınca `Shell.PushEscape(CloseDrawer)`, kapanınca `PopEscape` çağrılır.
  - Liste şu durumlarda kapanır:
    - listeden seçimde: `ActivateHotspot(string)`, `OpenArea`, `ReturnToOverview` ve listedeki cihaz düğmesinin işi `CloseDrawer()` ile başlar;
    - dışarı tıklamada: `OnStagePointer`'ın başında, liste açıksa ve olayın hedefi listenin içinde değilse liste kapanır ve olay orada biter;
    - `SetMode` ve `ShowHome`'da.
  - Görünüm: soldan 16, üstten 16, alttan 84 px; 300 px geniş. Kapalıyken `translate: -316px 0`, açıkken 0; geçiş 0,3 sn `ease-out-cubic`.
- [ ] **Adım 4: Çalıştır.** Filtreli, sonra tam koşu. Beklenen: rapor `Passed`; sayı ≥ 37.
- [ ] **Adım 5: Commit.** Mesaj: "Scene list opens over the scene from the control bar".

### Görev 5: Noktalar ve kümeler

Spec: "Noktalar", "Points".

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/Studio/SceneDots.cs`
- Modify: `Runtime/DesktopScenePreview.cs`
- Modify: `Runtime/DesktopBootstrap.cs` (`LateUpdate`: pinler yalnız Editor'de; H tuşu), `Resources/Studio.uss`
- Modify: `Tests/Editor/SceneScreenTests.cs`, `StudioShellTests.cs` (`WatchBuild…`'ın `Shown()`'u), `NursingRoomTests.cs`

**Interfaces:**
- Consumes: `PointClusters.Group`, `PointClusters.Radius`, `ClusterApproach.For`, `StudioSettings.showPoints`, `SceneHap`.
- Produces:
  - `public sealed class SceneDots`:
    - `SceneDots(VisualElement parent)`
    - `event Action<string> PointClicked`; `event Action<IReadOnlyList<string>> ClusterClicked`
    - `void Render(IReadOnlyList<(string Id, string Title, Vector2 Screen)> points)`
    - `void ShowList(IReadOnlyList<(string Id, string Title)> members, Vector2 at)`; `void HideList()`; `bool ListOpen`; `Rect ListBounds`
    - `void Clear()`
  - `DesktopBootstrap.TogglePoints()` ve `GlideToCluster(IReadOnlyList<string> ids)`.

- [ ] **Adım 1: Testleri yaz.** Ortak kopya: odanın noktaları silinir, alanı olmayan iki nokta eklenir. Alanı olmayan noktalar genel bakışta görünür (`zoneId == activeArea`, ikisi de `null`).
  - İkili, genel bakışın hedefinde, kameranın yatay dik yönünde ±gap/2 aralıkla durur. Konum hesabı `WatchBuildShowsNoPointsUntilTheSceneIsBuilt`'teki `copy.overview` hesabı gibidir.
  - Kimlikler `pair-a` ve `pair-b`, başlıklar "Pair A" ve "Pair B".

```csharp
// NearPointsJoinAndPartWhenTheCameraComesClose   (gap = 0.05 m)
//   → tek görünen scene-cluster, sayısı "2"; dot-pair-a görünmüyor.
//   Press(cluster) → !nav.Moving olana kadar bekle → dot-pair-a ve dot-pair-b görünür, küme yok;
//   kameranın ikilinin ortasına uzaklığı ≥ 0.35 − 1e-3.
//   dot-pair-a'nın ortasına MouseMove → scene-dot-label görünür, metni "Pair A".
// ClusterThatCannotPartOpensAList   (gap = 0.0005 m)
//   Press(cluster) → bekle → scene-cluster-list görünür, düğmeleri "Pair A" ve "Pair B"; Press("Pair A") → liste kapalı.
// PointsHidesTheDotsAndTheChoiceIsSaved   (gap = 1 m)
//   iki dot görünür; hap-points'te hap-button--on.
//   Press(hap-points) → görünen scene-dot ve scene-cluster yok; hap-button--on yok;
//   StudioSettings.Load(StudioPaths.SettingsFile).showPoints == false.
//   Press(hap-editor) → en az bir pin görünür (Editor'de Points etkisiz); Press(Visible("Preview")) → dot yok.
//   Press(hap-home), sahneye yeniden gir → dot yok, hap-points kapalı.
//   Press(hap-points) → dotlar geri.
```

  - Hap listesi `{ "Points", "List", "Overview", "Training", "Editor", "⋯", "Home" }` olur.
  - `WatchBuild…`'ın `Shown()`'u görünen `scene-dot` ve `scene-cluster`'ları da sayar.
  - `NursingRoomTests`: Preview'daki "2" numaralı pin yerine `ui.Q<Button>("dot-nursing-monitor-point")` kullanılır. Görünürlük `IsShown` ile denetlenir. `panel.Pick` noktanın kendisini döner (iç daire `PickingMode.Ignore`).
- [ ] **Adım 2: Çalıştır, kırıldığını gör.** `-Filter 'StudioShellTests\.(NearPoints|ClusterThat|PointsHides|Preview)'`. Beklenen: FAIL, `scene-cluster` yok.
- [ ] **Adım 3: Uygula.**
  - **Hangi noktalar.** `LateUpdate`'teki bugünkü kural Preview'da `SceneDots`'a gider. Nokta şu koşulların hepsi tutunca çizilir:
    - `settings.showPoints`, `forge == null` ve `activeExam == null`;
    - nokta menzilde (etkin alanda ya da 2 m içinde);
    - seçili nokta ya da seçili cihazın noktası değil;
    - kameranın önünde ve ekranda.

    Ekran konumu sahne alanına göre pikseldir. El ünitesi noktası (`targetNode == "NR_Bed_Controls"`) için `PlaceHandsetMarker` 28 px'lik dikdörtgenle kullanılır. Pinler (`pin`) yalnız Editor'de görünür; Editor'de Points etkisizdir.
  - **Çizim.**
    - `Render`, noktaları `PointClusters.Group` ile gruplar.
    - Tek nokta bir `Button` olur: `scene-dot`, `name = "dot-" + id`, 28×28; içinde `scene-dot-core` (10 px, `PickingMode.Ignore`).
    - Küme bir `Button` olur: `scene-cluster`, `name = "cluster-" + ilk üyenin id'si`, 22 px; içinde sayıyı yazan `scene-cluster-count`.
    - Öğeler ada göre yeniden kullanılır, kullanılmayanlar gizlenir. Böylece her karede yeni öğe yaratılmaz ve fare üstü durumu korunur.
    - Fare bir noktanın üstüne gelince `scene-dot-label` başlığı noktanın 8 px üstünde gösterir.
  - **Tıklama.**
    - Nokta: `ActivateHotspot(id, moveToArea: false)`.
    - Küme: `GlideToCluster(ids)`.
      - Hesap: `ClusterApproach.For(navigation.Capture(), üyelerin kaynak koordinatları, new ScreenSize(sahne genişliği, yüksekliği))`. Kaynak koordinatı `Coordinates.ToSource(HotspotWorldPosition(spot))`.
      - Kamera `MoveTo(pose, …, ignoreObstacles: true)` ile gider. `navigationRevision` ve `FinishPreviewMove` bugünkü gibi kullanılır; başlangıç pozu `previousViews`'a eklenir.
      - Varışta `separated == false` ise `ShowList` kümenin o anki ekran ortasında açılır.
  - **Küme listesi.** Satıra basınca liste kapanır ve `ActivateHotspot(id, moveToArea: false)` çağrılır. Esc listeyi kapatır (`PushEscape`). Mod değişince de kapanır.
  - **Points.** `hap-points` ("Points", ipucu "Show or hide points (H)") hapın başına girer. `TogglePoints`:
    - `settings.showPoints`'i çevirir;
    - `settings.Save(StudioPaths.SettingsFile)` çağırır; IO hatasında `Message("Could not save the settings: " + hata)`;
    - `hap-button--on`'u günceller.

    `host.SaveSettings()` kullanılmaz, çünkü o Piko'nun dilini ve anahtarını da yeniden yükler.
  - **H.** `LateUpdate`'te: `PreviewLayout` ise, H basıldıysa ve `ShortcutGuard.Allows(odak)` ise `TogglePoints()`.
- [ ] **Adım 4: Çalıştır.** Filtreli, sonra tam koşu. Beklenen: rapor `Passed`; sayı ≥ 40.
- [ ] **Adım 5: Commit.** Mesaj: "Points become small dots that join into clusters; Points and H hide them".

### Görev 6: Sahne kartı

Spec: "Nokta kartı" (ileri/geri hariç), "Kod yapısı" (Inspector içeriği).

Bu görev Preview'da Inspector'ı kaldırır; yerine noktanın yanındaki kart gelir.

**Files:**
- Create: `Assets/_Project/Desktop/Runtime/Studio/PointCardFrame.cs`, `ScenePointCard.cs`
- Modify: `Runtime/Studio/PointCard.cs`
- Modify: `Runtime/DesktopScenePreview.cs`
- Modify: `Runtime/DesktopBootstrap.cs` (`UpdatePanels`, `RenderInspector`, `LateUpdate`'te Esc)
- Modify: `Runtime/DesktopEquipmentUI.cs` (`RenderSelectedEquipment`, `AddHotspotEquipment`, `AddEquipmentControls`)
- Modify: `Runtime/DesktopEquipmentPractice.cs` (`AddEquipmentPracticeButton`, `FramePractice`)
- Modify: `Runtime/DesktopHotspotVideo.cs` (`AddHotspotVideoPreview`, `UpdateHotspotVideo`)
- Modify: `Resources/Studio.uss`
- Modify: `Tests/Editor/SceneScreenTests.cs`, `NursingRoomTests.cs`

**Interfaces:**
- Consumes: `CardPlacement.Place`, `CardPlacement.Dock`, `PointOrder.For`, `SceneHap.Bounds`, `SceneDrawer.Bounds`, `SceneDots.ListBounds`.
- Produces:
  - `public abstract class PointCardFrame`. Bugünkü `PointCard`'ın ortak mekaniği buraya taşınır: katman, işaret (`PinLogo`), çizgi, etiket, `CardPlacement.Place` ile yerleşim, belirme ve kaybolma, `Track`.
    - `protected PointCardFrame(VisualElement parent, Func<IEnumerable<Rect>> keepOut, float width)`
    - `protected VisualElement Card`; `protected void SetLabel(string title)`; `protected void Open(Vector2 screenPoint)`; `protected void Dock()`
    - `public void Track(Vector2 screenPoint)`; `public void Hide()`; `public bool Shown`, `Hovered`, `AsLabel`; `public Vector2 Area`
    - `protected virtual void Placed(CardSlot slot)` (ana sayfa kartı buzlu resmi burada kaydırır)
    - `protected virtual void Released()` (resmi burada bırakır)
    - `protected virtual void LabelPressed()` (varsayılanı boş)
  - `PointCard : PointCardFrame` — bugünkü public API'si aynen kalır.
  - `public sealed class ScenePointCard : PointCardFrame`:
    - `const float Width = 340`; `event Action Previous, Next, Closed`
    - `VisualElement Details` (içerik yuvası); `VisualElement BodyViewport` (videonun kırpma alanı)
    - `void Show(int index, int count, string title, string text, Vector2? screenPoint)` — `index < 0` ise üst yazı, ‹, sayı ve › gizli; × kalır (cihaz kartı). `screenPoint` null ise kart sağ üstte açılır (`Dock`).
    - `void Follow(Vector2? screenPoint, bool gliding)` — nokta ekrandaysa kart yanında durur ve çizgi çizilir. Nokta ekran dışındaysa: `gliding` iken kart solar ama `Shown` kalır; değilse kart sağ üstte (`Dock`) çizgisiz durur.
    - `void SetMaxHeight(float pixels)`; `LabelPressed` → `Dock()`
  - `DesktopBootstrap`:
    - `VisualElement details => PreviewLayout ? sceneCard.Details : inspector`
    - `bool CloseCard()` — açıksa seçimi temizler ve `true` döner; `Shell.PushEscape` ile kullanılır.
    - `IEnumerable<Rect> SceneKeepOut()` — şunların `worldBound`'u: hap ya da imleç etiketi; görünen `piko-avatar`, `piko-chat-panel` ve `piko-practice-help`; açık liste; açık küme listesi; görünen `training-card`.

- [ ] **Adım 1: Testleri yaz.**

```csharp
// ClickingAPointOpensItsCard
//   OpenScene(); nav.Apply(monitörün alan görünümü); bekle; dot-nursing-monitor-point'e MouseDown/Up →
//   point-card--scene görünür; inspector IsShown değil;
//   i = PointOrder.For(room.editor) içinde monitörün sırası + 1, n = nokta sayısı;
//   point-card-kicker "POINT {i} OF {n}", point-card-title monitor.title, point-card-text monitor.description,
//   point-card-count "{i} / {n}"; kamera oynamadı (göz konumu ±1 mm);
//   kartın worldBound'u hapla ve piko-avatar'la kesişmiyor; point-marker dotun eski yerinde (±2 px).
//   Press(point-card-close) → kart kapalı. Yeniden aç; host.Shell.HandleEscape() → kapalı.
// LongTextScrollsInsideTheCard
//   OpenScene(monitörün açıklaması 3000 karakter, başlığı boşluksuz 120 karakter) → kartı aç →
//   point-card-more görünür; kartın yüksekliği ≤ stage yüksekliği × 0.6 + 1;
//   Press(More) → point-card-body'nin verticalScroller.highValue > 0; yükseklik hâlâ ≤ %60 + 1;
//   başlık etiketinin worldBound'u kartın içinde.
// CardClosesWhenTheUserLooksAway
//   kart açık; nav.Apply(aynı göz, ters yöne bakan hedef) → 10 kare içinde kart kapalı.
// CardFollowsAWindowResize
//   kart açık; testWindow.position = (50, 50, 1000, 640); 0,5 sn bekle →
//   görünen kart ya da etiketi sahnenin içinde ve hapla kesişmiyor.
// DeviceWithoutAPointShowsItsName
//   OpenScene(kind'i "bed" olmayan ilk cihaza bağlı noktalar silinir: targetNode o cihazın düğümü) →
//   Press(hap-list), listede o cihazın düğmesi → kart açık, başlığı cihazın adı;
//   point-card-kicker, point-card-prev, point-card-count ve point-card-next gösterilmiyor; point-card-close görünür.
// EditorClosesTheCardAndTheList
//   kart açık ve liste açık → Press(hap-editor) → görünen point-card--scene yok, liste kapalı →
//   Press(Visible("Preview")) → hap görünür, kart ve liste kapalı.
// PointsOffStillOpensTheCardFromTheList
//   Press(hap-points) → Press(hap-list), bir point-item → kart açık ve point-marker görünür; görünen scene-dot yok.
```

  - `NursingRoomTests`: dosyada `inspector` üzerinden 53 sorgu var. Editor formlarındakiler ve alıştırma odasındakiler değişmez. Preview'dakiler karta taşınır:
    - Yardımcı `VisualElement Details()`: Preview'da kart açıksa kartın kendisini, değilse `inspector`'ı döner. Başlık kartta `point-card-title`, Inspector'da `panel-title`'dır.
    - Monitör adımları (`NursingRoomTests.cs:285-321`): başlık `point-card-title`, açıklama `point-card-text`, "Close" yerine `point-card-close`.
    - YouTube videosu kurulunca kartta `hotspot-video-still` var; kartta "Switch off" düğmesi yok.
    - Alıştırma düğmesi (`NursingRoomTests.cs:373` ve `:656`) kartın `point-card-details`'inde aranır.
    - Eğitim sırasındaki yatak denetimleri ("Raise bed ▲" ve benzerleri) `FindButton` ile kartta bulunur. Kart yerine etiket çıkarsa test önce `point-label`'a basar.
    - Listeden nokta seçen adımın beklediği başlık (`NursingRoomTests.cs:355`) kartın başlığına bakar.
    - Ek assert: alıştırma açıldıktan sonra cihazın ekrandaki sınırları sahne alanının içinde.
- [ ] **Adım 2: Çalıştır, kırıldığını gör.** `-Filter 'StudioShellTests\.(Clicking|LongText|CardCloses|CardFollows|Device|EditorCloses|PointsOff)'`. Beklenen: FAIL, `point-card--scene` yok.
- [ ] **Adım 3: Çerçeveyi ayır.** `PointCard`'ın mekaniği `PointCardFrame`'e taşınır. `PointCard` yalnız kendi içeriğini kurar: buzlu cam ve "Ask Piko about this". Ardından ana sayfa testleri: `-Filter 'StudioShellTests\.Home'`. Beklenen: `Passed`.
- [ ] **Adım 4: Sahne kartını yaz.**
  - **İçerik**, yukarıdan aşağı: amber çizgi; `point-card-kicker`; `point-card-title`; kaydırılan gövde `point-card-body` (`ScrollView`). Gövdenin içinde açıklama `point-card-text` (en çok 80 px, taşan kısım gizli), `point-card-more` ("More") ve `point-card-details` yuvası var.
  - **Alt satır** (`point-card-nav`): `point-card-prev` "‹", `point-card-count`, `point-card-next` "›", `point-card-close` "×".
    - İleri ve geri düğmeleri `Previous` ve `Next` olaylarını çağırır; bağlantıyı Görev 7 yapar.
    - İlk noktada geri, son noktada ileri `SetEnabled(false)`.
  - **More**: açıklamanın gereken yüksekliği `text.MeasureTextSize(text.text, genişlik, MeasureMode.Exactly, 0, MeasureMode.Undefined).y > 80` ise görünür. Basınca sınır kalkar (`point-card-text--full`) ve düğme gizlenir.
  - **En çok yükseklik**: sahne yüksekliği × 0,6. `UpdateScenePreview` sahne boyu değişince `SetMaxHeight` çağırır.
  - **Zemin**: `point-card--scene`, düz koyu zemin `rgba(13,12,10,.84)`. Buzlu cam ve "Ask Piko about this" yok.
- [ ] **Adım 5: Bağla.**
  - **Inspector Preview'da açılmaz.** `UpdatePreviewLayout`'ta Preview'da `inspector` `DisplayStyle.None` olur.
  - **`RenderInspector`**, Preview'da:
    - Nokta seçiliyse kart açılır: `sceneCard.Show(sıra, sayı, başlık, açıklama, ekran konumu)`; `Details` temizlenir. Sonra `AddEquipmentPracticeButton(spot)` (sınavda değilse), `AddHotspotVideoPreview(spot)` ve `AddHotspotEquipment(spot)` çağrılır. "Close" düğmesi eklenmez.
    - Cihaz seçiliyse `RenderSelectedEquipment` kartı `Show(-1, 0, d.title, "", çapa)` ile açar. Eyebrow, başlık ve "Close" yalnız Inspector'a yazılır; denetimler ve Training düğmesi `details`'e gider.
    - Hiçbiri seçili değilse kart kapanır.
  - **İçerik yönlendirmesi.** Şu beş yerde `inspector.Add` → `details.Add`: `AddEquipmentPracticeButton`, `AddHotspotVideoPreview`, `AddHotspotEquipment`, `AddEquipmentControls` ve `RenderSelectedEquipment`'in içerik satırları. Editor formları ve alıştırma odası Inspector'da kalır; orada `details == inspector`.
  - **Çapa.** Nokta için `HotspotWorldPosition`. Cihaz için cihazın `Renderer` sınırlarının ortası; yatakta `NR_Bed_Controls` varsa onun sınırlarının ortası. Her kare çapanın ekran konumu hesaplanır (kameranın arkasında ya da sahne alanının dışındaysa `null`) ve `Follow(konum, navigation.Moving)` çağrılır.
  - **Kapanma.**
    - Kullanıcı kamerayı kendisi oynatınca çapa ekrandan çıkarsa kart kapanır. Koşul: çapa önceki karede ekrandaydı, bu karede değil, kamera pozu değişti ve `navigation.Moving` false.
    - Kameranın kendi süzülmesinde kart kapanmaz: çapa ekran dışındayken kart solar, ekrana girince yeniden belirir.
    - Çapa açılışta zaten ekran dışındaysa kart sağ üstte çizgisiz durur. Örnek: listeden açılan, noktası olmayan bir cihaz.
    - `SetMode`, `ShowHome` ve eğitim ya da sınav başlangıcı kartı kapatır. Alıştırma başlarken `PreviewLayout` false olur ve kart gizlenir.
  - **Esc.**
    - Kart açılınca `Shell.PushEscape(CloseCard)` çağrılır.
    - Fare yakalıyken Esc yalnız fareyi bırakır. `LateUpdate`'in başında `bool wasCaptured = capturedLastFrame; capturedLastFrame = navigation.Captured;` yazılır; Esc koşulu `!wasCaptured && !navigation.Captured` olur.
  - **Etiket.** Kartın yeri yoksa başlık etiketi gösterilir. Etikete basınca kart `CardPlacement.Dock(kart, sahne, SceneKeepOut())` yerinde açılır; çizgi noktadan karta gider.
  - **Video** (`DesktopHotspotVideo`).
    - Görünürlükte `inspectorOpen` yerine `detailsOpen` kullanılır: `PreviewLayout ? sceneCard.Shown && !sceneCard.AsLabel : inspectorOpen`.
    - Kırpma alanı Preview'da `sceneCard.BodyViewport.worldBound`'dur.
    - Dosya videosu kartta küçük oynar. Yüzeye ya da "Enlarge video"ya basınca bugünkü gibi büyür (`ExpandHotspotVideo`).
    - YouTube için kartta yüzey yerine `hotspot-video-still` durur: `https://i.ytimg.com/vi/<id>/hqdefault.jpg` resmi ve üstünde ▶. Resim `UnityWebRequestTexture` ile alınır ve kimliğe göre bellekte saklanır; alınamazsa koyu zemin üstünde ▶ kalır.
    - Resme ya da "Enlarge video"ya basınca `ExpandHotspotVideo()` bugünkü büyük görünümü açar. Preview'da YouTube yalnız bu görünümde gösterilir ve oynar: `UpdateYoutubeVideo`'nun `visible`'ı Preview'da `expanded` ister. "Close video" ile kartta yeniden resim görünür. "Open on YouTube" kalır.
  - **`FramePractice`.** Preview'dan açılırken alıştırma düzeninin sahne boyunu kullanır. Genişlikten Inspector'ın 360 px'i düşülür. Yükseklikten üst çubuk (56 px), araç çubuğu ve durum çubuğunun USS'teki yükseklikleri düşülür. Sidebar genişliği yalnız sidebar görünürken eklenir (bugünkü gibi).
- [ ] **Adım 6: Çalıştır.** Filtreli; sonra `-Filter 'NursingRoomTests'`; sonra tam koşu. Beklenen: rapor `Passed`; sayı ≥ 47.
- [ ] **Adım 7: Commit.** Mesaj: "The selected point opens a card beside it, with video, devices and Training".

### Görev 7: İleri/geri ve kamera kuralı

Spec: "Nokta kartı" (sıra, ileri/geri), "Açılır liste" (noktaya tıklama).

**Files:**
- Modify: `Runtime/DesktopScenePreview.cs`
- Modify: `Runtime/DesktopBootstrap.cs` (`RenderTree`'deki `point-item` işi)
- Modify: `Tests/Editor/SceneScreenTests.cs`, `NursingRoomTests.cs`

**Interfaces:**
- Consumes: `PointOrder.For`, `PointMove.Choose`, `ScenePointCard.Previous`, `ScenePointCard.Next`; bugünkü `GoTo`, `FocusHotspot`, `StopPreviewMove`.
- Produces: `void StepPoint(int delta)`, `void GoToPoint(Hotspot spot)`.

- [ ] **Adım 1: Testleri yaz.**

```csharp
// NextGoesToTheFollowingPointAndStopsAtTheEnds
//   order = PointOrder.For(room.editor); listeden order[0] → !nav.Moving olana kadar bekle →
//   point-card-prev devre dışı, point-card-count "1 / n".
//   Press(point-card-next) → bekle → başlık order[1].title, sayı "2 / n".
//   Listeden order[n-1] → point-card-next devre dışı.
// NextStaysOnScreenOrGlides
//   OpenScene(noktalar silinir; alanı olmayan üç nokta: "Near A" ve "Near B" genel bakışın hedefinde ±0,5 m,
//   "Far C" gözün 3 m arkasında) → dot-near-a → Press(next) → 1 sn sonra göz yerinde (±1 mm), başlık "Near B".
//   Press(next) → bekle → başlık "Far C";
//   nav.View.WorldToViewportPoint(Coordinates.ToUnity(farC.position)): z > 0, x ve y .45–.55.
// QuickPressesEndOnTheLastPoint
//   order en az 4 nokta; order[0]'ın kartı açık; üç ardışık karede Press(next) → !nav.Moving olana kadar bekle →
//   başlık order[3].title, sayı "4 / n".
```

  - `NursingRoomTests`: listeden nokta seçen adımda (`NursingRoomTests.cs:352-356`) kameranın nereye gideceği yeni kurala göre beklenir. Nokta ekrandaysa kamera oynamaz. Alan etkin değilse ve alanın görünümü noktayı kadrajlıyorsa kamera o görünüme gider. İkisi de değilse yakın plana gider.
- [ ] **Adım 2: Çalıştır, kırıldığını gör.** `-Filter 'StudioShellTests\.(Next|Quick)'`. Beklenen: FAIL, başlık değişmiyor.
- [ ] **Adım 3: Uygula.**
  - Sıra `PointOrder.For(project.editor)` ile hesaplanır. Sahneye girişte ve Preview'a dönüşte yeniden hesaplanır, çünkü Editor sırayı değiştirebilir.
  - `StepPoint(delta)`: seçili noktanın sırasına `delta` eklenir; sıranın dışına çıkılmaz.
  - `GoToPoint(spot)`:
    - **Karar:** `PointMove.Choose(Coordinates.ToSource(HotspotWorldPosition(spot)), alan, activeArea, navigation.Capture(), sahnenin en/boy oranı)`. Alan, noktanın `zoneId`'sinin gösterdiği alandır; yoksa `null`.
    - **Seçim hemen değişir.** `select`, `ActivateHotspot`'taki `show` ile aynı işi yapar: seçim, `NotifyHotspotVisited`, `RenderInspector`. Kart yeni noktanın içeriğine geçer ve süzülme boyunca noktayı izler.
    - `AreaView` → `select()`, sonra `GoTo(area.camera, area.id, select)`. `GoTo` varışta seçimi temizleyip `after`'ı çağırdığı için seçim yeniden kurulur.
    - `Stay` → `StopPreviewMove()`, `select()`; kamera oynamaz.
    - `CloseUp` → `FocusHotspot(spot.id)`. Bugünkü yakın plan yolu istenen işi zaten yapar:
      - seçimi hemen kurar ve `ignoreObstacles: true` ile süzülür;
      - göz alanın kamerasıdır, alan yoksa o anki kamera (`CloseUpPose.For` ile aynı kural);
      - varışta etkin alanı, `previousViews`'ı ve eğitim dönüş pozunu (`previewFocus`) günceller.
    - `GoTo`, `FocusHotspot` ve `StopPreviewMove` her istekte `navigationRevision`'ı artırır; eski isteğin geri dönüşü `FinishPreviewMove`'da düşer. Böylece art arda basışta son istek kazanır.
  - Kartın `Previous` ve `Next` olayları `StepPoint(-1)` ve `StepPoint(1)`'e bağlanır.
  - Listedeki `point-item` Preview'da listeyi kapatıp `GoToPoint(spot)` çağırır. Editor'de bugünkü `ActivateHotspot(id)` kalır.
- [ ] **Adım 4: Çalıştır.** Filtreli, sonra tam koşu. Beklenen: rapor `Passed`; sayı ≥ 50. `ListOpensFromTheHap…` hâlâ geçer: monitörün alan görünümü onu kadrajlıyor, kural `AreaView` verir.
- [ ] **Adım 5: Commit.** Mesaj: "Previous and next walk the points in list order and move the camera only when needed".

### Görev 8: Bildirimler

Spec: "Bildirimler".

**Files:**
- Modify: `Runtime/Studio/StudioShell.cs` (`ShowToast`)
- Modify: `Runtime/DesktopBootstrap.cs` (`Message`, yeni `Status`, `GoTo`, `FocusHotspot`)
- Modify: `Runtime/DesktopStudioHost.cs` (`EnterWorkspace`), `Runtime/DesktopEquipmentUI.cs` (`InspectEquipment`), `Resources/Studio.uss`
- Modify: `Tests/Editor/SceneScreenTests.cs`

**Interfaces:**
- Produces:
  - `StudioShell.ShowToast(string text, string actionLabel, Action action, float seconds, bool top = false)`. `top` satıra `studio-toast-row--top` sınıfını ekler. Bugünkü çağrılar değişmez.
  - `DesktopBootstrap.Status(string text)`: yalnız durum çubuğuna yazar.

- [ ] **Adım 1: Testi yaz.**

```csharp
// PreviewShowsResultsAsToastsOnly
//   OpenScene() → görünen studio-toast yok (giriş yazısı bildirim olmadı).
//   Press(hap-list), monitörün alanının tree-item'ı → varıştan 0,5 sn sonra studio-toast yok;
//   status etiketinin metni "Saved view opened.".
//   Message'ı yansımayla çağır: typeof(DesktopBootstrap).GetMethod("Message", BindingFlags.NonPublic | BindingFlags.Instance)
//     .Invoke(host, new object[] { "Saved: test" })
//   → studio-toast-row--top sınıflı satır, metni "Saved: test"; 3,6 sn sonra yok.
//   Press(hap-editor); Message("Editor note") → bildirim yok; status metni "Editor note".
```

- [ ] **Adım 2: Çalıştır, kırıldığını gör.** `-Filter 'StudioShellTests\.PreviewShows'`. Beklenen: FAIL, `studio-toast-row--top` yok.
- [ ] **Adım 3: Uygula.**
  - `Message(text)`: `status.text = text`; `PreviewLayout` ise ve metin boş değilse ayrıca `shell.ShowToast(text, null, null, 3f, top: true)`. Boş metin bildirim olmaz: `BeginBedExam` `Message("")` ile durum çubuğunu temizliyor.
  - Şu dört yazı `Status` ile yazılır:
    - "Saved view opened." (`GoTo`);
    - "Environment loaded · Original model materials" (`EnterWorkspace`);
    - "Aim at equipment or select a numbered hotspot to inspect it." (`InspectEquipment`);
    - "Focused hotspot: …" (`FocusHotspot`).
  - USS: `.studio-toast-row--top { top: 24px; bottom: auto; }`.
  - Alıştırma odası `PreviewLayout` olmadığından yazıları durum çubuğunda kalır.
- [ ] **Adım 4: Çalıştır.** Filtreli, sonra tam koşu. Beklenen: rapor `Passed`; sayı ≥ 51.
- [ ] **Adım 5: Commit.** Mesaj: "Preview shows results and errors as short toasts, routine status stays in Editor".

### Görev 9: Ekran turu

Spec: "Test ve doğrulama" (ekran turu).

**Files:**
- Modify: `desktop-tools/Run-HudTour.ps1`, `Assets/_Project/Desktop/Runtime/DesktopHudTour.cs`

- [ ] **Adım 1: Betik.**
  - Örnek listesine `ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1` eklenir.
  - `-Only`'nin `ValidateSet`'ine `scene` eklenir.
  - Her koşuya `--fps-log` geçer. Koşu bitince `player.log`'daki `Frame time:` satırları yazdırılır.
- [ ] **Adım 2: Tur.**
  - `--hud-tour-only scene` iki sahneyi gezer: ekibin hemşirelik odası (`nursing`) ve kopyalanan Pist 27 (`pist27`). Her sahnede şu anların görüntüsü alınır:
    - `scene-<ad>-01-enter` (girişten 1 sn sonra; başlık ve yardım görünür);
    - `scene-<ad>-02-card` (`PointOrder`'daki ilk noktanın kartı);
    - `scene-<ad>-03-cluster` (genel bakış; Pist 27'de noktalar kümelenir);
    - `scene-<ad>-04-list`;
    - `scene-<ad>-05-points-off` (sonra Points yeniden açılır);
    - `scene-<ad>-06-editor`.
  - Bugünkü tur adımları Scene Explorer'daki `point-item`'a ve Inspector'daki "Training" düğmesine basıyor. Bunlar `hap-list` → `point-item` ve kartın `details`'indeki "Training" düğmesiyle değiştirilir.
- [ ] **Adım 3: Koş.** Önce kullanıcıya tur penceresinin açılacağını söyle. `Build-Windows.ps1`, sonra:
  - `Run-HudTour.ps1 -Name scene-1440 -Only scene`;
  - `Run-HudTour.ps1 -Name scene-1280 -Only scene -Width 1280 -Height 720`.

  Beklenen: her iki klasörde 12 PNG.
- [ ] **Adım 4: Görüntüleri incele.** Spec'in "Kaçınılacaklar" listesine göre:
  - çubuk ya da kenara yapışık panel yok;
  - gri yazı yok;
  - kart hapın ya da Piko'nun altında değil;
  - `points-off` görüntüsünde nokta yok;
  - 1280'de hap Piko'yla çakışmıyor.

  `Frame time:` satırlarında, sahne yüklendikten sonraki ortalamalar ≤ 16,7 ms.
- [ ] **Adım 5: Commit.** Mesaj: "Screen tour covers the scene screen in two scenes and two window sizes".

### Görev 10: Son doğrulama ve kabul

- [ ] **Adım 1: Bütün testler ve build.** Core: `Desktop core: 101 passed, 0 failed.` Unity tam koşu: rapor `Passed`, sayı ≥ 51 (başlangıçta 30). Build: `Uygulama: …`.
- [ ] **Adım 2: Gerçek tuşlarla dene.** Kullanıcıya haber verilerek, yeni build'de:
  - H noktaları gizler ve gösterir; liste aramasına ya da Piko'nun sohbetine "h" yazmak noktaları gizlemez;
  - F11 ana sayfada ve sahnede tam ekran yapar ve geri alır;
  - sağ tıkla bakarken hap kaybolur, "Esc · release cursor" görünür; Esc yalnız fareyi bırakır, kartı kapatmaz;
  - sonraki Esc'ler önce kartı, sonra listeyi kapatır.
- [ ] **Adım 3: Mimari notu.** `docs/DESKTOP_ARCHITECTURE.md`'ye kısa bir "Sahne ekranı" bölümü: hangi parça nerede (`Runtime/Studio/Scene*`, `DesktopScenePreview.cs`, Core'daki `ScenePoints`), `details` yuvası ve `PreviewLayout`. Commit: "Architecture notes: the scene screen".
- [ ] **Adım 4: Kabul.** Kurucuya Görev 9'un görüntüleri gösterilir ve uygulama birlikte denenir. Bulunanlar düzeltilir.
- [ ] **Adım 5: Dalı bitir.** superpowers:finishing-a-development-branch. Push yalnız kullanıcı isterse.
