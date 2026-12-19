# Unity masaüstü mimarisi

## Sınırlar

`Assets/_Project/Desktop` yeni uygulamadır. Eski Unity denemeleri ve
`web-editor` mevcut sürüm/reference olarak korunur. Yeni runtime bir browser
penceresi veya yerel web sunucusu içermez.

- **Core:** UnityEngine'den bağımsız C# veri tipleri, v1 doğrulama, alan
  hiyerarşisi, yerel yol/GLB kontrolü ve atomik proje kaydı.
- **Runtime:** Unity UI Toolkit, glTFast yerel dosya yükleme, DesktopNavigation,
  kaynak koordinat adaptörü, Piko portresi ve eğitim eylemleri.
- **Editor:** Ayrı sahne açma, içerik hazırlama ve Windows player derlemesi.
- **Tests:** Core gerçek .NET derlemesiyle; Unity adaptörü ayrı EditMode testleriyle.

`ITrainingActions` alan açma, bilgi noktası etkinleştirme ve genel görünüme
dönüşün cihazdan bağımsız girişidir. İlk adaptör klavye/faredir. İkinci dönemde
XR adaptörü bu eylemleri kullanabilir; XR rig/kontrolcü/konfor uygulaması
henüz yoktur. UI Toolkit ekran arayüzünün VR sunumu ayrıca tasarlanmalıdır.

## Veri ve koordinat

Eğitim verisi Unity GameObject referansları içermez. `TrainingProject` artık
`formatVersion=2` kullanır (eski `formatVersion=1` dosyaları açılışta
`TrainingMigration.Upgrade` ile v2'ye geçer; `bedTrainings`/`bedExams` yalnız
v1 dosyalarını okumak için tutulur, bir daha yazılmaz). İçindeki `EditorDocument`
mevcut web `schemaVersion=1` ve isteğe bağlı `hierarchyVersion=1` alanlarını
taşır. Nokta pozisyonları model köküne göre, alan kamera bakışları mutlak sağ
el/Y-up uzayında kalır.

glTFast, sağ el glTF'yi Unity'ye aktarırken X'i yansıtır. Runtime'ın
Coordinates adaptörü kamera/hedef/noktalara aynı dönüşümü uygular. Kaydetme
ters dönüşümle kaynak uzayına döner; GLB'ye ikinci ölçek/eksen dönüşümü yazılmaz.
Katalog eski hastanenin 10 kaynak alan/noktasına ek olarak yeni hemşire
odasının yedi cihaz bakışı/noktasını içerir; kullanıcının tarayıcıya kaydettiği
diğer içeriklere erişildiği varsayılmaz.

## Cihaz etkileşimleri

Hemşire odasında `TrainingProject.equipment`, kararlı cihaz kimliklerini ve
model parça adlarını taşır. `EquipmentSession` cihaz durumunu ve komut
kurallarını UnityEngine bağımlılığı olmadan yönetir. Başarılı eylemlerin
`Performed` olayları, önce/sonra durum görüntüsü ve sıralı olay numarası içerir.
Gelecekteki eğitim adımları bu olaylara bağlanabilir. Runtime `EquipmentRig`
geometriyi, `EquipmentDisplay` yerel ekranları, `DesktopEquipmentUI` kullanıcı
girdisini yönetir. Pratik durumu oturumluk, cihaz tanımları taşınabilir kaydın
parçasıdır. İsteğe bağlı node-local hotspot konumları hareketli parçayı takip eder.

Yeni odanın canonical kaynağı `desktop-content/nursing-room` altındadır.
Build bu yerel GLB'yi hash doğrulamasıyla StreamingAssets'e hazırlar; web
katalog dışa aktarımı native katalog girdisini korur. Kaynak/lisans bilgileri
aynı klasördeki `SOURCES.md` dosyasındadır.

## Dosya akışı

Kurulum içindeki StreamingAssets salt okunur kaynak kabul edilir. Düzenleme
klonlanmış belge üzerindedir. Açık Kaydet eylemi kullanıcı veri klasörüne
content-addressed GLB ve manifest yazar. Önce model doğrulanıp kopyalanır;
manifest en son atomik değiştirilir. Eski manifest ayrı dosyada tutulur.
Bozuk/uyumsuz kayıt kendiliğinden sıfırlanmaz.

GLB'ler boyut/başlık/JSON/binary bölümleri ve harici URI bakımından kontrol
edilir. Model yükleyicisi yalnız yerel FileStream API'sini kullanır;
IDownloadProvider tüm harici istekleri reddeder. Proje yolları klasör
sınırında çözülür, traversal ve reparse-point başvuruları reddedilir.
Yeni kaynakta sahneye yalnız mesh, Piko'da mesh/animasyon alınır; ithal
kamera ve ışıkların uygulama kameralarını ele geçirmesine izin verilmez.

Bu kontroller cihaz güvenliği veya ağsızlık sertifikasyonu değildir. Unity
player ağ davranışı, dosya yetkileri ve kurumsal dağıtım ayrıca doğrulanmalıdır.

## Yükleme ve giriş yaşam döngüsü

Model değişiminde önceki yükleme CancellationToken ile iptal edilir. Yeni
model tamamen hazır olmadan etkin proje değişmez; hata önceki ortamı korur.
Scene/importer/token/RenderTexture kaynakları çıkışta temizlenir.

Fare yakalama yalnız sahnedeki sağ tıklamayla başlar. Esc, odak kaybı ve UI
odağı hareketi bırakır. Kamera taşıma completed/blocked/cancelled olarak
ayrılır; revizyon eski seçimlerin sonradan bilgi kartı açmasını önler.
Markerlar kamera projeksiyonuyla güncellenir; her marker için her kare
geometri picking yapılmaz.

## Studio katmanı

Ana sayfa, sahne kütüphanesi ve Create/Settings/Revise pencereleri
`Runtime/Studio` altındadır. Ekranlar uygulamaya yalnız `IStudioHost`
üzerinden ulaşır; `DesktopBootstrap` bunu `DesktopStudioHost.cs` ve
`DesktopPhotoScene.cs` içinde uygular. `StudioShell` katmanları sırasıyla
Home, TopBar, Windows ve Overlay'dir; iris pencereler (`IrisWindow`) üst
çubuğun da üstünde açılır ve Esc yığını kabuktadır.

Unity'den bağımsız kurallar Core'dadır:

- `StudioSettings`, `StudioPaths`, `RecentScenes`, `AtomicFile`: ayarlar ve
  son açılanlar, atomik yazma;
- `SceneLibrary`, `SceneActions`, `SceneVersions`, `SceneTrash`: sahne listesi,
  hangi eylemin açık olduğu ve nedeni, v2/rebuilt adları, geri alınabilir silme;
- `SceneSource`, `SourceLocator`: projenin yanındaki `source/` klasörü
  (fotoğraflar, katman görüntüleri, `scene.py`, `build.json`) ve eski
  projelerin kaynaklarını motorun iş klasörlerinden bulma;
- `SceneEngine`: Python sahne motorunun `run`/`revise`/`status` komutları ve
  JSON olay akışı (`SceneJob`);
- `PikoText`, `StudioLayout`, `StudioCamera`: Piko metinleri (en/tr) ve
  pencereye bağlı ölçüler.

Veri klasörü varsayılan olarak `%LOCALAPPDATA%\Cengaverler\WorkplaceStudio`
altındadır. `WORKPLACE_STUDIO_DATA` ayarları ve küçük resimleri,
`WORKPLACE_STUDIO_PROJECTS` projeleri başka bir klasöre taşır (testler ve HUD
turu bunu kullanır). `WORKPLACE_SCENE_ENGINE` motor klasörünü gösterir;
`WORKPLACE_TEST_ENGINE=ready` testlerde motoru hazır sayar ve süreç başlatmaz.

Uygulama odakta değilken 20 fps'e iner. `--fps-log` 5 saniyede bir ortalama
ve en kötü kare süresini Player.log'a yazar. `--hud-tour <klasör>
--hud-tour-only studio` Studio ekranlarının görüntülerini alır
(`desktop-tools/Run-HudTour.ps1 -Only studio`).

## Sahne ekranı

Bir sahneye girince Preview, sahneyi pencerenin tamamında gösterir. Üst
çubuk, Scene Explorer, Inspector ve durum çubuğu gizlenir; denetimler sahnenin
üstünde yüzer. Parçalar `Runtime/Studio` altındadır:

- `SceneHap`: alttaki denetim çubuğu (Points, List, Overview, Training,
  Editor, ⋯, Home). Fare bakış için yakalanınca yerinde "Esc · release cursor"
  görünür.
- `SceneDots`: noktalar ve kümeler. Kümeye tıklayınca kamera yaklaşır;
  yaklaşmak kümeyi ayırmıyorsa noktaların listesi açılır.
- `SceneDrawer`: List'in açtığı liste. Preview'da Scene Explorer'ın arama
  kutusunu ve ağacını taşır; Editor'de bunlar yerine döner.
- `ScenePointCard`: seçili noktanın kartı (‹ ›, sayaç, ×). Ana sayfanın
  `PointCard`'ı ile ortak çerçeve `PointCardFrame`'dir: katman, iğne, çizgi,
  yerleşim ve solma.
- `FadingLabel` sahnenin adını ve kısa yardımı birkaç saniye gösterir.
  `ShortcutGuard`, yazı yazılırken tek tuşlu kısayolları (H, F11) durdurur.

Bunları `DesktopScenePreview.cs` kurar ve günceller. `PreviewLayout`, proje
açıkken Editor ve cihaz eğitimi dışındaki hâldir. Bir noktanın içeriği
(metin, video, cihaz düğmeleri, Training) `details` yuvasına yazılır.
`details`, Preview'da kartın gövdesi, Editor'de ve eğitim odasında
Inspector'dır.

Unity'den bağımsız kurallar Core'dadır:

- `ScenePoints.cs`: `PointClusters` noktaları ekranda kümeler.
  `ClusterApproach` kümeye yaklaşma pozunu hesaplar. `PointOrder` listenin
  sırasını verir (alan ağacı, sonra alanı olmayan noktalar). `PointMove`
  ‹ › ve listeden seçimde kameranın ne yapacağını seçer: alan görünümü,
  yerinde kalma ya da yakın plan.
- `StudioLayout.cs` içindeki `CardPlacement`, kartı noktanın yanına koyar.
  Yer yoksa yalnız etiket gösterir; nokta ekranda değilse kartı sağ üste
  yaslar.

`--hud-tour-only scene` bu ekranı iki sahnede gezer
(`desktop-tools/Run-HudTour.ps1 -Only scene`).

## Bileşen mimarisi ve ortak kütüphane

Sahnede çalışan eğitim özellikleri tek bir sınıfta toplanmaz; açılan her sahne
kendi `SceneSession` oturumunu kurar ve bileşenleri aynı sözleşmeyle bağlar
([tasarım](designs/2026-12-18-component-architecture.md)).

- **Oturum ve bileşen sözleşmesi (`Runtime/Components/`):** Sahne yüklenince
  `SceneSession.Open` bir `SceneContext` hazırlar ve kayıtlı `ISceneComponent`
  bileşenlerini bağlar; sahne kapanınca ters sırada `Detach` eder ve paketlerin
  `Own` ettiği nesneleri serbest bırakır. Bileşenler birbirinin alanına
  dokunmaz, `SceneContext` ve olaylar üzerinden konuşur:
  - `TrainingRunner`: eğitimi yürütür (`Started`, `Ended`, `Changed`), cihaz
    olaylarını `TrainingRun`'a aktarır.
  - `PikoGuide`: `Training` modunda adım metnini `PikoPortrait.Speak` ile
    okutur, sonraki adımı hazırlar; `Exam` modunda susar.
  - `LibraryExport` ve `LibraryPlacer`: tanınan cihazları kütüphaneye aktarır
    ve kütüphanedeki cihaz/modelleri zemine ya da duvara yerleştirir.
  - `ItemPicker`: ekleme işleri için tek panel (`Devices`, `Models`, `Steps`,
    `Trainings`).
  - `TrainingEditor`: sağdaki adım düzenleyicisi ve Piko istek kutusu.
- **İçerik paketleri (`Runtime/Packs/`, `Core/Packs/`):** `IContentPack`
  uygulamaları (`NursingPack`, `CockpitPack`) cihazları, adım eylemlerini
  (`StepCatalogue`), kuralları (`IStepRules`) ve sahne kurulumunu (`Build`)
  taşır. `Actions` ve `Rules` her sahnede aktiftir; `Build` ve
  `DefaultTraining` yalnız `AppliesTo(scene)` doğru olan paketlerden gelir.
  Paylaşılan kod `nursing-skills-room` gibi odaya özel bir kimlikle dallanmaz.
- **Eğitim modeli (`Core/Training.cs`, `TrainingRun.cs`, `DefaultTraining.cs`):**
  `Training`, sahne geneli adım listesidir (`device`, `visit`, `say`, `question`;
  iki dilli `LocalText`). İki mod vardır: `Training` (ipuçlu, Piko konuşur) ve
  `Exam` (ipucusuz, Piko susar, yalnız `exam = true` adımları puanlar; hiç sınav
  adımı yoksa gizlenir). Varsayılan eğitimi `DefaultTraining.Choose` seçer:
  projenin `defaultTrainingId` değeri, yoksa paketin varsayılanı, yoksa
  `PointOrder` sırasıyla `Tour`. (İzole cihaz alıştırma odası ayrıca
  `EquipmentPracticeGuide` üzerinde kalır.)
- **Diskteki cihaz kütüphanesi (`StudioPaths.Library` = `<DataRoot>\Library`):**
  `LibraryIndex`, `library.json` dizinini, doğrulanmış `<sha256>.glb`
  dosyalarını ve 480×360 `<sha256>.png` önizlemelerini (`DeviceThumbnail`)
  tutar. Sahneye yerleştirilen cihazın GLB'si proje kaydedilirken projenin
  kendi `assets/<sha256>.glb` klasörüne kopyalanır.
- **Piko taslakları ve güvenlik sınırları (`TrainingDraftPrompt`,
  `TrainingEditor`, `GeminiClient`):** İstek kutusu Gemini isteğine yalnız
  sahnenin kendi cihaz, eylem, değer ve nokta sözlüğünü koyar; istek metni
  yalnız veri alanıdır. `TrainingDraftPrompt.Parse`, yanıtı en fazla 64 adıma
  keser, her adımı `TrainingValidation.Training` ile denetler ve geçersiz
  adımları `TrainingDraft.Dropped` içinde listeleyip düşürür. Taslak **Now** /
  **Draft** sütunlarında açılır; eğitmen **Replace steps** veya **Add to the
  end** seçip **Save** yapmadan hiçbir şey değişmez ve kaydedilmez.

## Kokpit kalkış eğitimi

Pist 27 kokpitinde öğrenci 12 adımlık kalkış öncesi listeyi gerçek kumandalara
tıklayarak yapar, 55 knot'ta lövyeyi çeker, uçak kalkıp yaklaşık bir dakika uçar
ve sonuç kartı süreyi ve hataları gösterir. Aynı akış yardımsız bir sınav olarak
da çalışır. Sahnenin kendi kokpiti için `project.json`'da `equipment` kaydı
gerekmez (`TrainingValidation`, `"cockpit"` hedefini `CockpitChecklist.Definition()`
ile kabul eder); kütüphaneden sahneye eklenen kokpit ise `equipment` listesinde
(`librarySha256` ile) ve projenin `assets/<sha256>.glb` kopyasında saklanır.

Core (`Assets/_Project/Desktop/Core`, UnityEngine yok, `desktop-tests` içinde test edilir):
- `CockpitChecklist`: 12 adım, 10 kumanda, adım sayısına göre poz. Sağ lövye yarısı sol lövyedir. Bir kumandaya tıklamak sıradaki kullanımını, hepsi geçmişse son kullanımını anlatır.
- `EquipmentSession`: kokpit eylemleri ve durum alanları. Sıra kuralı burada: yanlış kumanda, "zaten yapıldı" ve "erken" ret nedenleridir. `EquipmentAction`'a değerler yalnız sona eklenir.
- `CockpitTraining` (`Core/Packs/CockpitActions.cs`): kalkış, 12 cihaz adımlı sıralı bir eğitimdir (`Default`); `CockpitRules` geç çekişi hata sayar; `Feedback` ve `Nudge` kartın geri bildirimini verir. Hataları ve puanı `TrainingRun` sayar. `CockpitText`: Türkçe ve İngilizce metinler (dil yalnız Settings'te seçilir).
- `TakeoffRoute`: koşu ve rota, zamanın saf fonksiyonu (fizik yok). 5,5 kt/s hızlanma, 55 kt'ta çekiş, 2 s kalkış dönüşü, 700 fpm tırmanış, 20. saniyeden sonra 25 s'lik 15° bankla sola dönüş, 60 s uçuş.
- `CockpitDials`: adıma ve örneğe göre ibre açıları.
- `CockpitRecognition`: kokpiti yalnız düğüm adlarından tanır.

Runtime (`Assets/_Project/Desktop/Runtime`):
- `CockpitRig`: sahnedeki düğümleri bağlar, tıklamayı (`Pick`, ilk ışın isabeti) kumandaya çevirir, göz yerini verir.
- `CockpitControls`: kumanda hareketleri (eylem başına adım tablosu, hareket sürerken ikinci tıklama yok sayılır). `CockpitGauges`: ibreler, kartlar, panel ışıkları.
- `CockpitFlight`: uçak düğümü (kabinin kökleri bu düğümün çocuğu olur), rota, geniş düz zemin, sis, far 15 000 m. `End` her şeyi eski haline getirir.
- `CockpitLesson`: `TrainingRunner` kokpit eğitimini yürütürken uçuşu taşır (Checklist, Rolling, Flying, Result); adımı oturumun `CockpitStep`'inden okur. `CockpitEngine`: sentezlenmiş motor sesi ve dönen pervane diski.
- Başlangıç, adım ve sonuç kartları her sahnenin ortak eğitim kartlarıdır (`Components/TrainingCards.cs`, aynı USS sınıfları); ekranı `DesktopTrainingUI.cs` kurar. `DesktopCockpitLesson.cs` (`DesktopBootstrap`'in kısmi dosyası) yalnız kokpitin eklerini verir: kumanda çevresindeki halka, kameranın dönüşü, göstergesiz kokpitte hız satırı, uçuş kartı, sonuç kartındaki süre ve tıklama. `DesktopNavigation` oturma modunu sağlar.
- Eğitim biter ya da sahne kapanırken `TrainingRunner` durur; `EndCockpitLesson` oturağı bırakır ve kamerayı, sisi, düğümleri eski haline getirir.

Tanıma: `CockpitPack` sahne oturumu açılırken `CockpitRig.Recognizes`
(`CockpitRecognition`) ile kokpiti arar; bulursa `CockpitPack.Build` `CockpitRig`'i
kurar ve hapta eğitim girişi açılır. Gerekli kökler `Airframe`, on kumanda ve
`Airspeed`dir; ayrıca pişirmenin ayrı bıraktığı bir ibre ya da sabit parça gerekir
(eski pişirme tanınmaz).

Kadran yüzleri: Studio kokpiti tanıyınca her göstergenin yüzünü kendisi çizer (`CockpitDialPainter`, bağlama anında, 1024×1024, kenarları yumuşak). Tür, göstergenin adından gelir (`CockpitDialFaces.TryKind`). Çentik, yay ve rakam açıları `CockpitDials`'taki ibre formüllerinin aynısından gelir, bu yüzden 55 kt'ta ibre 50 ile 60 arasındaki çentiği gösterir; yazı `Resources/Fonts/BarlowSemiCondensed-Bold.ttf`'ten CPU'da rasterleştirilir. Resim iki yoldan konur: modelde `<Gösterge>_face` düğümü (sondaki `.001` eki sayılmaz) ya da `Dial_<tür>` malzemesi varsa modelin resmi yerine geçer; pişirilmiş modelde böyle bir yüz yoktur (gösterge tek bir mesh, yüz ortak atlasın bir adası, kartların UV'si kendi yönündedir), bu yüzden resim, mesh'teki yüze (pilota bakan büyük düz adaların en yuvarlağı) 0,6 mm önünde duran (`DecalLift`) bir diske konur ve pilotun görüşünde yerleştirilir (resmin tepesi pilotun yukarısı). Kartlar (`Heading_card`, `Attitude_card`) kartla birlikte dönen bir disk alır. Tanınmayan gösterge modelin kendi resmini korur; her yüz kendi malzeme kopyasını alır ve çizilen dokular, diskler ve kopyalar kokpitle birlikte serbest bırakılır.

Pişirme ad sözleşmesi (`ai-scene-generator/blender/bake_parts.py`, `ai-scene-generator/web/atelier_brief.md`):
- Kumandanın grubu yalnız oynayan parçayı taşır; başlangıç noktası eksen ya da kayma başlangıcıdır.
- Sabit parçalar `_plate`, `_slot`, `_scale`, `_boot`, `_bushing` ile biter ve kumanda oynarken yerinde kalır.
- İbreler `<Gösterge>_needle<n>` (en uzun önce), eğilen simge `_symbol`, dönen kadran `_card` olarak adlandırılır.
- Parçalar ad sonuna göre ayrı bırakılır; `blender/glb_tree.py` sonucu GLB düğüm ağacından okur.

Yeniden pişirme: `ai-scene-generator/tools/rebake_atelier.py --job <iş klasörü> --project <v1 projesi> --out <klasör> [--rename ESKİ=YENİ]` Claude'suz yeni sürüm projesi üretir (başlık "· v2"). `blender/rename_objects.py` blend'de nesne adlarını değiştirir. Canlı motor `ai3d` değişmez; Studio'nun kütüphanesine kopyalamak elle yapılır.

Tur: `desktop-tools/Run-HudTour.ps1 -Name cockpit-1440 -Only cockpit` kütüphanedeki
`ai-pist-27…-v2` sahnesini açar, eğitimi ve sınavı uçtan uca yapar
(`cockpit-01-card` … `cockpit-08-exam-result`, `done.txt`). Betik v2 klasörünü
tur verisine kopyalar. Kare süreleri `--fps-log` ile günlüğe yazılır.

## Gelecek modüller

Yerel AI üretimi bu dilimde yoktur. Gelecekteki modülün ilk sınırı yerel
mesh/GLB + doku + ölçek/kaynak metadata'sı taşıyan ortam paketidir. Eğitim
belgesi AI yöntemine bağlı tutulmaz. Çok kullanıcı, şifreleme ve XR için
bugün çalışıyormuş gibi API/ekran sunulmaz.
