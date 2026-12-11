# Workplace Studio · Görünüm, ana sayfa ve sahne kütüphanesi — tasarım

Proje 1/3 · 2026-12-11 · Durum: onaylandı (2026-12-11)

Studio'yu baştan ele alma işi üç projeye bölündü:

1. **Görünüm, ana sayfa ve kütüphane** (bu belge).
2. **Sahne ekranı:** noktaların yanında beliren kartlar, üst üste binen noktalar, isim ve içerik düzenleme, sol ağaç listesinin yerine ne geleceği. Bu proje yapılırken ayrıca tasarlanacak.
3. **Bulutta sahne üretimi:** API anahtarıyla, Claude Code ve Blender kurulu olmayan bilgisayarda üretim. Ayrı bir araştırma gerektiriyor.

Prototip: `.superpowers/brainstorm/1092-1796955011/content/home-v2.html`. Bu klasör git dışında. Prototipteki kamera hareketleri 2D taklittir; Studio'da gerçek 3D uçuş olur.

## Neden

Bugünkü Studio koyu bir zemin, bir üst çubuk, kartlar ve bir liste. Ekip bunu amatör ve "AI ile yapılmış herhangi bir site" gibi buluyor. Uygulamayı açan kişi ilk saniyede canlı, interaktif, yeni ve biraz sürreal bir şey hissetmeli. Uygulamanın ne yaptığı anlatılmamalı, gösterilmeli: bir kareden interaktif bir sahneye geçiş. Bu proje kimliği kurar. Proje 2 ve 3 bu temelin üstüne gelir.

## Hedefler

- Tek ve tanınır bir kimlik: tek vurgu rengi (amber), pin logo, dar ve büyük başlık yazısı, az yazı, az kutu.
- Ana sayfanın arka planı canlı bir 3D sahne. Kamera noktaları slayt gösterisi gibi süzülerek gezer, açıklama noktanın yanında çıkar.
- Tek bir **Scenes** kütüphanesi. Ekip ortamları ve kullanıcının sahneleri aynı yerde durur. Fotoğraftan yapılan sahnede hangi fotoğraftan geldiği görünür.
- Kütüphane açılıp kapanır. Her sahnede şu eylemler var: aç, yapılışını izle, değiştir (Revise), yeniden derle, noktaları düzenle, yeniden adlandır, sil.
- Eski bir sahne bir istekle ya da yeni fotoğraf eklenerek değiştirilebilir.
- **Settings** ve **Create** pencereleri.
- Bu projenin dokunduğu ekranlarda arayüz tamamen İngilizce.
- Kod ekran ekran ayrılır ve ortak bir tasarım sistemi kullanır. `DesktopBootstrap` küçülür, mevcut davranış bozulmaz.

## Hedef dışı

- Sahne ekranının yeniden tasarımı (Proje 2). Bu projede sahne ekranı yalnız yeni renkleri, yazıyı ve üst çubuğu alır; düzeni ve işlevi değişmez.
- Bulutta üretim (Proje 3). Settings'teki "Cloud" seçeneği o projeye kadar görünmez.
- Ürün kimliği: exe adı, şirket adı, sürüm numarası.
- VR sunumu.
- Yeni sahnelerin içerik dili (Atelier'in ürettiği başlık ve açıklamalar). Proje 3 ile ele alınacak.

## Kaçınılacaklar

Bunlar olursa, çalışsa bile proje başarısız sayılır:

- Mor ya da çok renkli gradyan, her şeyin kutu içinde olması, üst üste üst çubuklar.
- "Good evening Mehmet" gibi bir selamlama, yeşil "Offline" çipi.
- Sahnenin üstünde okunmayan gri yazı.
- Bir kareden ötekine tak diye geçen kamera. Bütün hareketler süzülerek olur.
- Çalışmayan bir özelliği çalışıyormuş gibi gösteren ekran (mimari kuralı).
- Kullanıcının verisini habersiz silen ya da üzerine yazan bir eylem.

## Kısıtlar

- **Teknoloji:** Unity 6000.6.7f1, URP, UI Toolkit ve glTFast. Arayüz kodla kuruluyor, tek stil dosyası var: `Resources/DesktopControls.uss`.
- **Mimari** (`docs/DESKTOP_ARCHITECTURE.md`):
  - runtime'da tarayıcı ya da yerel web sunucusu yok;
  - Core UnityEngine'den bağımsız ve .NET ile test edilir;
  - StreamingAssets salt okunur;
  - kayıt atomik yapılır;
  - proje yolları klasör sınırında çözülür.
- **Pencere:** Windowed ve yeniden boyutlanabilir, varsayılan 1440×900. 1280×720 ile 2560×1440 arasında düzgün görünmeli. PanelSettings `ConstantPixelSize` kullanıyor, USS'te `vw` birimi yok; pencereye göre değişen ölçüler C#'ta hesaplanır.
- **Kare hızı:** canlı sahneyle de 60 fps tutmalı (`Application.targetFrameRate = 60`, ekibin dizüstü bilgisayarları). Pencere odakta değilken kare hızı düşürülür.
- **Geçiş eğrileri:** USS geçişleri yalnız hazır eğrileri destekler, `cubic-bezier` yok. USS'te en yakın hazır eğri kullanılır. Kamera uçuşları C#'ta tam eğriyle yapılır.
- **Piko:** Piko'yu Bartu geliştirdi. Ekrandaki yeri değişebilir, ama özellikleri ve davranışı korunur. Dil seçeneği (aşağıda) Bartu'ya haber verilerek eklenir.
- **Testler:** `NursingRoomTests` ile `--hud-tour`, bugünkü `environment-card` sınıfına basıyor; yeni kancalarla güncellenecek. Core testleri (`desktop-tests`, 58 test) geçmeye devam etmeli.
- **Klavye:** bütün eylemlere Tab, Enter ve Esc ile ulaşılabilir.
- **Mevcut projeler:** kullanıcının 20 kayıtlı projesi var. Hiçbirinde kaynak fotoğraf, katman görüntüsü ya da küçük resim yok. Hepsi açılmaya devam etmeli.

## Yaklaşımlar

1. **Yerinde yeniden boyamak:** `DesktopControls.uss` ve `ShowDashboard` yeniden yazılır. En hızlısı bu. Ama arayüzün tamamı 9 dosyaya yayılmış, yaklaşık 4100 satırlık tek bir sınıfta (`DesktopBootstrap`). Yeni ekranlar da oraya eklenince her değişiklik zorlaşır.
2. **Ekran ekran yeni katman: SEÇİLDİ.** Ortak bir tasarım sistemi kurulur, her ekran kendi sınıfıyla gelir, 3D ve eğitim mantığı yerinde kalır. Her adımdan sonra uygulama çalışır. Kullanıcı bu yolu "en toplu, genel olan bu" diye onayladı.
3. **Web arayüzü:** gömülü Chromium ile prototip HTML'i gösterilir. Reddedildi: mimari kural runtime'da tarayıcıyı yasaklıyor. Ayrıca ağır; 3D sahnenin üstünde şeffaflık ve fare/klavyenin ikisi arasında paylaşılması kırılgan.

## Kimlik

### Renk

| Ad | Değer | Nerede |
|---|---|---|
| ground | `#0d0c0a` | zemin, pencereler, perde |
| ink | `#ece7dc` | düz zemin üstündeki yazı |
| headline | `#f6f1e8` | büyük başlıklar |
| on-scene | `rgba(246,241,232,.88)` | sahne üstündeki ikincil yazı |
| on-scene-2 | `rgba(246,241,232,.72)` | sahne üstündeki üçüncül yazı |
| muted | `#9b958a` | yalnız düz zeminde |
| dim | `#858075` | yalnız düz zeminde |
| amber | `#f2a93b` | tek vurgu: ana düğme, seçili, çizgi, logo |
| on-amber | `#17130c` | amber üstündeki yazı |

Sahnenin üstünde gri yazı kullanılmaz. Gradyan yok; tek istisna perdedir, o da renk değil koyuluk taşır.

### Yazı

- **Başlık:** Barlow Semi Condensed Bold, kalın ve dar. OFL lisanslıdır; uygulamayla gelir (`Resources/Fonts`, lisansı yanında `OFL.txt`).
  - İlk tercih Bahnschrift Bold SemiCondensed idi. Unity'nin metin sistemi değişken fontun bu adlı örneğini çizemiyor (yazı görünmez oluyor), bu yüzden Barlow seçildi.
  - Barlow yüklenemezse Bahnschrift (Unity kalınlaştırır), o da yoksa Segoe UI Bold kullanılır.
  - Yazı çalışma anında yüklendiği için USS'te adıyla anılamaz. C# ilgili sınıflara `-unity-font-definition` atar.
- **Gövde:** Segoe UI, işletim sisteminden yüklenir. Yoksa bugünkü tema yazısı kullanılır.
- **Ölçek:**
  - ana sayfa başlığı: pencere genişliğinin %7.4'ü, en az 56 px, en çok 118 px; satır aralığı 0.92;
  - kart başlığı: 26 px;
  - gövde: 15–17 px;
  - etiketler (`POINT 1 OF 6`, `I · FORM`): 12–13 px, eş aralıklı yazı.

### Hareket

- **Kamera:** 2.6 sn, yavaş başlayıp yavaş biten eğri (`cubic-bezier(.65,0,.35,1)`).
- **Varış ve belirme:** hızlı başlayıp yumuşak oturan eğri (`cubic-bezier(.23,1,.32,1)`).
- **Arayüz geçişleri:** 0.2–0.8 sn. Hiçbir şey tak diye değişmez.
- **Reduce motion açıkken:**
  - sis yerine kısa bir solma;
  - kamera turu yok, genel görünüm sabit, kart yok;
  - pin geçişi ve iris yerine çapraz solma.

### Okunaklılık kuralı (A · Perde, kullanıcı seçti)

Sahne ile arayüz arasında, ground renginde bir perde durur. Üç kattan oluşur:

- **Soldan:** %0'da 0.93, %34'te 0.80, %56'da 0.25, %70'te 0.
- **Alttan:** %0'da 0.98, %26'da 0.82, %50'de 0.
- **Üstten:** %0'da 0.70, %14'te 0.

USS gradyan desteklemediği için perde bir dokuyla çizilir.

### Bileşenler

- **Pin logo:** amber halka ve ortasında nokta. Hem logo hem "nokta" simgesi.
- **Nokta kartı:**
  - üstte amber çizgi, altında `POINT n OF m`, başlık, en çok 3 satır açıklama ve "Ask Piko about this";
  - zemin isli cam görünümünde: yarı saydam ground ve arkasında 3D görüntünün bulanık kopyası;
  - ince bir amber çizgi noktayı karta bağlar.
- **Iris pencere:** tıklanan noktadan daire olarak 0.7 sn'de açılır; Esc ya da ✕ ile aynı noktaya kapanır. İçerik düz ground üstünde, büyük başlıkla, kutusuz satırlarla.
- **Pin geçişi:** pin şeklinde bir pencere ekranı doldurana kadar büyür. Aşağıda anlatılıyor.
- **Sis:** iki kat bulut dokusu, uygulama açılırken.
- **Film şeridi öğesi:** küçük resim. Fotoğraftan yapıldıysa sol altta kaynak fotoğraf dairesi (prototipteki gibi); altında ad, türü ve nokta sayısı.

## Ekranlar

### Üst çubuk

Her ekranda aynı üst çubuk durur:

- **Solda:** pin logo ve "Workplace Studio".
- **Sağda:**
  - "Scenes" ve "Create" bağlantıları; üzerine gelince amber alt çizgi soldan sağa çizilir;
  - dişli simgesi; üzerine gelince 60° döner, tıklanınca Settings açılır.
- **Kaldırılanlar:**
  - "Environments", "Offline" çipi ve "Exit";
  - Exit'e gerek yok, çünkü pencerenin kendi kapatma düğmesi var; kaydedilmemiş değişiklik uyarısı `wantsToQuit` ile korunur;
  - prototipteki "Training" bağlantısı da yok, çünkü eğitim her sahnenin içinde.
- **Sahne ekranında:** "Scenes" kaydedilmemiş değişiklik uyarısından geçip ana sayfaya döner ve kütüphaneyi açar.

### Ana sayfa

**1. Açılış (sisten iniş)**

- Arka plan sahnesi yüklenirken ekranı sis kaplar. Kamera genel görünümün üstünden aşağı iner.
- Sahne hazır olunca, en erken 1.2 sn sonra, sis 2.6 sn'de dağılır.
- Sis aynı zamanda yükleme perdesidir: yükleme uzarsa sis bekler.
- Üst çubuk, başlık ve film şeridi yaklaşık 1 sn sonra sisin üstünde belirir. Kullanıcı yükleme bitmeden de çalışabilir.

**2. Canlı sahne**

- Arka planda son açılan sahne durur. İlk açılışta Nursing Skills Room kullanılır.
- Son sahne açılamazsa sessizce Nursing Skills Room'a dönülür.
- Ana sayfada sahne yalnız görüntüdür:
  - nokta pinleri, cihaz arayüzü ve eğitim gösterilmez;
  - yürüme girişi kapalıdır.
- Ortamın kendi ışığı (`ConfigureEnvironmentLighting`) kullanılır.

**3. Nokta turu**

- Kamera sahnenin ilk 6 noktasını belge sırasıyla gezer. Her nokta için:
  1. kamera noktaya süzülür (2.6 sn);
  2. kart belirir;
  3. 5.2 sn bekler;
  4. kamera genel görünüme geri çekilir;
  5. sonraki noktaya süzülür.
- Nokta ekranın sağ yarısında karşılanır (yaklaşık x %58, y %46), böylece başlıkla çakışmaz.
- Yakın plan pozu, bugün `ActivateHotspot`'ın kullandığı hesaptan gelir.
- Fare sahneye ya da karta gelince tur durur; fare ayrılınca devam eder.
- Noktası olmayan sahnede kamera genel görünümün çevresinde yavaşça döner.

**4. Başlık bloğu (solda)**

- İki satırlık başlık; her satır maskenin altından yükselir: **"Out of the frame, / into the scene."**
- Altında motto: **"Photograph any workplace. Walk into it. Train in it."**
- Altında iki eylem:
  - **"New scene from photo":** amber düğme. Create penceresini iris ile açar.
    Arka planda bir fotoğraf işi sürüyorsa düğme işin ilerlemesini gösterir (örneğin "Building · III Material"); tıklanınca iş ekranı açılır. Bugünkü davranış budur.
  - **"Continue → <son sahne> · <n> areas":** küçük resimle birlikte, sahneye pin geçişiyle girer. Son sahne yoksa gizlenir. Sahne zaten arka planda yüklüyse yeniden yüklenmez; pin dolunca kamera genel görünüme süzülür.

**5. Film şeridi**

- Ekranın altında durur. Başlığı "Scenes", yanında "hover to see the photo it came from".
- Son 8 sahneyi ve "All scenes ↑" bağlantısını gösterir.
- Fotoğraftan yapılmış bir sahnenin üzerine gelince:
  - önce kaynak fotoğraf görünür;
  - sonra 7 katman 420 ms arayla alttan yukarı silinerek üst üste biner;
  - köşede I · FORM … VII · CAMERA yazar.
- Fotoğraftan yapılmış sahnede sağ altta küçük bir "Revise" düğmesi de belirir (prototipteki gibi).
- Tıklayınca pin geçişiyle sahne açılır.

**6. Piko**

- Sağ altta kalır. Film şeridi Piko'nun sütununda biter, kartlar Piko'nun alanına girmez.

**Kartın giremeyeceği bölgeler**

- Kart üst çubuğa, başlık bloğuna, film şeridine ve Piko'ya giremez.
- Noktanın bir yanına sığmazsa öbür yanına konur.
- İki yana da sığmazsa o nokta için kart yerine yalnız başlık etiketi gösterilir.

### Pin geçişi

1. Tıklanan küçük resimden pin şeklinde bir pencere ortaya yükselir; içinde sahnenin küçük resmi var.
2. Pencere 1.9 sn'de ekranı dolduracak kadar büyür. Bu sırada sahne arkada yüklenir.
3. Küçük resim genel görünüm pozundan çekildiği için 3D sahne aynı kareden belirir; küçük resim canlı sahneye yumuşakça geçer.
4. Yükleme uzarsa pin dolu ekranda bekler, sahne adı ortada durur.

### Scenes kütüphanesi

**Açma, kapama ve görünüm**

- Üst çubuktaki "Scenes" ya da "All scenes ↑", film şeridini yukarı doğru tam sayfa kütüphaneye açar (0.6 sn). Arkadaki canlı sahne perdeyle kararır.
- "Scenes", Esc ya da ↓ ile kütüphane tekrar şeride kapanır.
- Kütüphane bir ızgaradır. Her öğede şunlar var:
  - küçük resim ve ad;
  - tür: "Team", "Atelier", "Fast" ya da "Imported";
  - nokta ve alan sayısı;
  - son açılış zamanı.
- Sıra: son açılan ya da değişen önce gelir; hiç açılmamış ekip sahneleri sonda.
- Ada göre arama kutusu var.

**Eylemler**

Öğenin üzerine gelince Open (tıklama), Watch build ve Revise görünür. Edit points, Rebuild, Rename ve Delete "⋯" menüsündedir.

- **Open:** pin geçişiyle açar.
- **Watch build:** sahneyi açar ve 7 katmanlı yapılışı oynatır. `SceneForge` her GLB'de çalışır, yani ekip sahnelerinde de vardır. Kaydedilmiş Claude cümleleri varsa gösterilir.
- **Revise:** sahneyi bir istekle ya da yeni fotoğraflarla değiştirir; Revise penceresini açar (aşağıda).
- **Rebuild:**
  - yalnız kaynak fotoğraf saklıysa ve sahne motoru bulunuyorsa görünür;
  - motor aynı fotoğraf ve aynı modla yeniden çalışır;
  - sonuç **yeni bir sahne** olur ("<ad> · rebuilt"); eskisine dokunulmaz.
- **Edit points:** sahneyi bugünkü editörde, Editor modunda açar. Ekip sahnesinde kaydetme bir kullanıcı kopyası oluşturur; bu bugünkü davranış.
- **Rename:** ad yerinde düzenlenir. `project.json` içindeki `title` atomik kaydedilir.
- **Delete:**
  - yalnız kullanıcı sahnelerinde var;
  - klasör `Projects\.trash\` içine taşınır ve 8 sn boyunca "Undo" bildirimi görünür;
  - çöpteki 30 günden eski klasörler açılışta temizlenir;
  - açık olan sahne silinemez;
  - ana sayfanın arka planındaki sahne silinirse arka plan bir sonraki son sahneye geçer.

### Revise penceresi (eski sahneyi değiştirme)

Kütüphanedeki "Revise" ile iris olarak açılır. Başlığı "Revise · <sahne adı>".

- **"What should change?"**: serbest istek metni. Yer tutucu örneği: "Add a fire extinguisher next to the door. Make the light warmer."
- **"Add photos"**: aynı yerin en çok 3 yeni fotoğrafı (başka bir açı, bir yakın plan). Asıl fotoğrafın yanında küçük resim olarak görünürler.
- İstek ya da fotoğraftan en az biri gerekir.
- Pencerenin altında sonuç yazar: "Creates <ad> · v2. The current version stays."
- "Start" bugünkü fotoğraf iş ekranını açar; katmanlar yeniden kurulurken Claude'un cümleleri görünür. İş bitince yeni sürüme pin geçişi ve yapılış gösterisiyle girilir.

**Sonuç**

- Yeni sürüm ayrı bir sahne olur: "<ad> · v2", sonra v3 … Eskisine dokunulmaz.
- Kütüphanede yeni sürüm önde durur, meta satırında "v2" yazar.
- Sahnenin bugünkü noktaları ve metinleri, Studio'da elle yapılan düzeltmeler dahil, korunur; istek aksini söylemedikçe değişmez.
- Kaldırılan bir nesnenin üstündeki nokta düşer. İş bitince hangi noktaların düştüğü bildirilir.

**Motor ne yapar**

- **Atelier sahnesi** (`scene.py` var): yeni iş klasörü eski `scene.py`, fotoğraflar, bugünkü noktalar ve istekle başlar. Claude Code `scene.py`'yi isteğe göre değiştirir ve gereken katmanları yeniden kurar. Blender GLB'yi pişirir, yeni Studio projesi yazılır.
- **Fast sahnesi** ya da `scene.py`'si bulunmayan Atelier sahnesi: asıl fotoğraf, yeni fotoğraflar ve istekle sıfırdan bir Atelier işi başlar; bugünkü noktalar yol gösterir.
- Motor tek bir yeni komut alır: `python -m web.engine revise --project <Studio proje klasörü> --request-file <dosya> [--photo <yeni fotoğraf>]…`, yanında yeni bir talimat dosyası (`atelier_revise_brief.md`).
- Komut `run` ile aynı olayları yayar; Studio'nun iş ekranı değişmeden çalışır.
- Aynı değişiklik repodaki `ai-scene-generator/` kopyasına da girer.

**Ne zaman var**

- Kaynak fotoğrafı bulunan kullanıcı sahnelerinde.
- Ekip sahnelerinde ve içe aktarılan GLB'lerde yok.
- Atelier'in çalışmadığı bir bilgisayarda (Claude Code girişi ya da Blender yok) düğme görünür ama devre dışıdır ve nedenini söyler ("Needs the scene engine on this computer"). Proje 3 bunu buluta taşıyacak.

### Create penceresi

Iris ile açılır. Kutusuz üç satır var:

- **"From a photo":**
  - fotoğraf seçilir ya da sürüklenir;
  - istek metni yazılabilir (isteğe bağlı);
  - mod seçilir: Atelier ~15 min ya da Fast ~1 min;
  - "Start" ile bugünkü fotoğraf iş ekranı açılır;
  - iş bitince yeni sahneye pin geçişi ve yapılış gösterisiyle girilir.
  
  Sahne motoru bulunamazsa satır nedenini söyler ve Settings'e götürür.
- **"Import a GLB model":** bugünkü `ImportModel`.
- **"Open a project folder":** bugünkü `OpenProject`.

### Settings penceresi

- **"Where scenes are made":**
  - Atelier ya da Fast; bu, varsayılan moddur;
  - sahne motoru klasörü; bugünkü ayar dosyası kullanılır;
  - bir durum satırı: "Engine found · AI director ready" ya da "off".
- **"Piko":**
  - "Piko language": English (varsayılan) ya da Türkçe. Piko'nun düğmeleri, hazır cevapları, uyarıları ve Gemini'ye giden talimat bu seçime uyar. Bunun için Piko'nun metinleri iki dilli küçük bir tabloya taşınır;
  - Gemini API anahtarı, maskeli olarak girilir;
  - bugünkü `piko-ai.json` dosyasına yazılır;
  - `GEMINI_API_KEY` ortam değişkeni tanımlıysa onun kullanıldığı söylenir;
  - anahtar loglara yazılmaz, ekranda açıkça gösterilmez.
- **"Motion":**
  - "Play the build when a new scene opens" (açık);
  - "Tour the points on the home screen" (açık);
  - "Reduce motion" (kapalı).
- **"About":** bugün ana sayfadaki uyarı buraya taşınır: "Scenes are saved on this computer. Review world scale and training content before use."
- "Cloud" seçeneği Proje 3'e kadar yok.

### Fotoğraftan sahne iş ekranı

Düzeni aynı kalır: katman afişleri, katman görüntüleri ve Claude'un harf harf yazılan cümlesi. Yeni renkleri ve yazıyı alır, İngilizce olur. İş başarıyla bitince kaynaklar proje klasörüne kaydedilir (aşağıda).

### Sahne ekranı (Proje 2'ye kadar)

Düzen ve işlev değişmez. Yeni üst çubuğu ve yeni renk/yazıyı alır: mavi (`rgb(92,140,255)`) yerine amber, gri-mavi zeminler yerine ground tonları.

## Veri ve dosyalar

**Proje klasörüne eklenenler**

Bu dosyaları Studio yazar:

- `source/photo.<uzantı>`: kaynak fotoğraf.
- `source/photo-2.<uzantı>` …: Revise ile eklenen fotoğraflar.
- `source/scene.py`: Atelier'in sahneyi kuran Blender betiği (yaklaşık 50 KB). Revise buradan devam eder. Fast modda yok.
- `source/stage-1.jpg` … `stage-7.jpg`: Atelier'in katman görüntüleri. Fast modda yok.
- `source/build.json`: mod, tarih, istek metni, katman adları, Claude'un katman cümleleri, sürüm numarası ve hangi sahneden türediği.
- `thumbnail.jpg`: genel görünüm pozundan 640×400 render. Sahne ilk açıldığında ya da kaydedildiğinde çekilir, genel görünüm değişince yenilenir.

Bu dosyalar `project.json`'a bağlı değildir. Hiçbiri olmasa da sahne sorunsuz açılır.

**Uygulama verisi** (`%LOCALAPPDATA%\Cengaverler\WorkplaceStudio\`)

- `studio-settings.json`: varsayılan mod, hareket ayarları ve Piko'nun dili. Motor klasörü bugünkü ayar dosyasında kalır.
- `recent.json`: son açılan sahneler (tür, kimlik ya da klasör, zaman).
- `Thumbnails\<environmentId>.jpg`: ekip sahnelerinin küçük resimleri; StreamingAssets salt okunur olduğu için burada durur. Build, üç ekip sahnesi için hazır küçük resim de koyar ki ilk açılış boş görünmesin.
- `Projects\.trash\`: silinen sahneler.

**Eski projeler**

- Projede `source/` yoksa Studio sahne motoru klasöründe arar ve bulduklarını `source/` içine kopyalar:
  - **Atelier projesi:** `output/_atelier/<iş kimliği>/` klasöründen `photo.jpg`, `scene.py`, `request.txt` ve `stages/1..7.jpg`. İş kimliği, proje kimliğinin son 6 karakteriyle başlar (bugünkü iki Atelier projesinde doğrulandı).
  - **Fast projesi:** `output/<proje kimliği>/ai_report.json` içindeki `photo` alanı, `output/_uploads/<dosya>` dosyasını gösterir.
- Kaynak bulunamazsa şeritte yalnız küçük resim görünür; Rebuild ve Revise gizlenir.
- Küçük resim ilk açılışta çekilene kadar pin işaretli bir yazı kartı kullanılır.

## Kod yapısı

**Yeni ekranlar ve bileşenler** (`Runtime/Studio/`)

- `StudioShell`: üst çubuk ve ekranlar arası geçiş.
- Ekranlar: `HomeScreen`, `ScenesLibrary` (şerit ve açılır kütüphane), `CreateWindow`, `SettingsWindow`.
- Bileşenler: `PinLogo`, `PointCard`, `IrisWindow`, `PinTransition`, `FogLayer`, `Curtain`, `FilmstripItem`, `HomeTour`.

**Stiller**

- `Resources/Studio.uss`: tasarım değişkenleri (renk, ölçek, süre) ve bileşen stilleri.
- `DesktopControls.uss` yeni renklere çekilir.

**Core** (Unity'siz, .NET ile test edilir)

- `SceneLibrary`: ekip ve kullanıcı sahnelerini listeler, türünü belirler, sıralar.
- `RecentScenes`, `StudioSettings`, `SceneTrash`.
- `CardPlacement`: nokta, ekran ve girilmeyecek bölgelerden kartın yerini hesaplar.
- `CloseUpPose`: noktanın yakın plan pozu; bugün `ActivateHotspot` içinde.
- `SourceLocator`: eski bir projenin kaynaklarını motor klasöründe bulur.
- `SceneVersions`: "<ad> · v2" adlandırması ve sürüm zinciri.
- Piko'nun iki dilli metin tablosu ve `PikoGeminiPayload`'ın dil parametresi; ikisi de testli.

**Sahne motoru** (`ai3d`; repoda `ai-scene-generator/`)

- Yeni `revise` komutu ve `atelier_revise_brief.md` (Revise penceresi bölümünde).
- `run` gibi JSON satırları yayar; iş klasörü `output/_atelier/<yeni iş kimliği>/`.

**`DesktopBootstrap`**

- 3D yükleme, eğitim, Piko, cihaz kütüphanesi ve kayıt burada kalır.
- Ekranlar ona dar bir arayüzle erişir: sahne aç, yapılışı izle, düzenle, kamera, durum.
- `ShowDashboard` kaldırılır.

**Teknik notlar**

- Kamera turu, `DesktopNavigation.MoveTo(..., ignoreObstacles: true)` üstüne ya da ayrı bir sinematik sürücüye (süre ve eğri alan) kurulur. Hareket bittiğinde ya da iptal edildiğinde bugünkü revizyon kuralı korunur.
- Pin ve iris maskeleri keskin kenarlı olmalı ve 60 fps'te çalışmalı.
- Kart arkasındaki bulanıklık için 3D görüntünün çeyrek çözünürlükte bulanık bir kopyası kullanılır. Kare başına yaklaşık 1 ms'yi aşarsa bulanıklık kapanır, kart daha koyu bir dolguyla kalır.

## Test ve doğrulama

- **Core:** yeni sınıflar için .NET testleri yazılır. Mevcut 58 test geçmeye devam eder.
- **Motor:** `revise` komutunun iş klasörü hazırlığı (eski `scene.py`, fotoğraflar, noktalar, istek) için Python testi. Claude ve Blender'lı gerçek çalıştırma elle yapılır.
- **EditMode:** `NursingRoomTests` ve `--hud-tour` yeni kancaları kullanır: kütüphane öğesinde `scene-item` sınıfı ve ortam kimliği adı. Diğer testler geçer.
- **`--hud-tour`** yeni ekranları çeker:
  - sis sonrası ana sayfa;
  - tur kartı;
  - açık kütüphane;
  - Create ve Settings pencereleri;
  - sahne ekranı.
- **Elle:**
  - ana sayfa 1280×720, 1440×900 ve 2560×1440'ta;
  - Reduce motion açıkken ve kapalıyken;
  - 20 eski projenin hepsi açılıyor mu;
  - Delete ve Undo;
  - Rebuild yeni bir sahne üretiyor mu;
  - Revise yalnız istekle, yalnız fotoğrafla ve ikisiyle; eski bir Atelier projesinde ve eski bir Fast projesinde; elle düzeltilmiş noktalar korunuyor mu;
  - kare hızı.
- **Kabul:** kullanıcıyla birlikte uygulama açılıp gezilir.

## Kararlar

**Kullanıcının kararları**

- Kimlik C · Glass.
- Tek vurgu rengi amber, gradyan yok, pin logo.
- Büyük başlık, az yazı, az kutu.
- Offline çipi ve selamlama yok.
- Canlı sahneli arka plan; noktalar süzülerek gezilir.
- Kaynak fotoğrafı gösteren film şeridi.
- Tek Scenes kütüphanesi.
- Referanslar 1, 2, 4, 6 ve 9 (5'ten yalnız kartın yumuşak geçişi).
- Okunaklılık için A · Perde.
- Arayüz İngilizce.
- Settings penceresi olacak.
- Kütüphane açılıp kapanır, eylemleri var.
- Ekran ekran yeni katman.
- Sıra: önce bu proje.
- Ekip/okul künyesi hiçbir ekranda yok (kullanıcı kaldırdı).
- Eski bir sahne bir istekle ya da yeni fotoğraf eklenerek değiştirilebilir (Revise).
- Başlık ve motto: A ("Out of the frame, / into the scene." · "Photograph any workplace. Walk into it. Train in it.").
- Piko'nun dili Settings'ten seçilir: English ya da Türkçe.

**Benim kararlarım (itiraz edilebilir)**

- Üst çubukta "Training" ve "Exit" yok.
- Arka plan sahnesi son açılan sahne, yoksa Nursing Skills Room.
- Rebuild üzerine yazmaz, yeni sahne üretir.
- Revise yeni bir sürüm üretir (v2, v3 …), eskisi kalır; noktaları ve elle yapılan düzeltmeleri korur.
- Revise ekip sahnelerinde ve içe aktarılan GLB'lerde yok.
- Revise en çok 3 yeni fotoğraf alır.
- Eski projelerin kaynakları motor klasöründe bulunursa projeye kopyalanır.
- Delete geri alınabilir: çöp klasörü ve 30 gün.
- Cloud seçeneği Proje 3'e kadar gizli.
- Piko'nun Gemini anahtarı Settings'ten girilir.
- Kart arkası bulanıklığı, kare bütçesini aşarsa kapanır.
- Revise düğmesi film şeridinde de var; kaynak fotoğraf dairesi sol altta (ikisi de prototipteki gibi).

## Kurucuya bırakılanlar

- Yedek yazı tipinin seçimi.
- Pin ve iris maskesinin mekanizması: UI Toolkit'te özel malzeme ya da URP tam ekran geçişi.
- Bulanıklık tekniği.
- Kamera sürücüsü.
- USS sınıf adları ve dosya düzeni.
- Pencere odakta değilken kullanılacak kare hızı.
