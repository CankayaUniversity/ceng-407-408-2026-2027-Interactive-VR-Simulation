# Workplace Studio · Sahne ekranı — tasarım

Proje 2/3 · 2026-12-13 · Durum: taslak, kullanıcı onayı bekliyor

Proje 1'in belgesi (`2026-12-11-studio-look-home-library-design.md`) bu işi "Sahne ekranı" adıyla ayırmıştı. Konuları şunlardı:
- noktaların yanında beliren kartlar;
- üst üste binen noktalar;
- sol ağaç listesinin yerine ne geleceği;
- isim ve içerik düzenleme.

Bu belge ilk üçünü ele alır. İsim ve içerik düzenleme Editor'ün işi; bu belgenin dışında kalır (bkz. "Hedef dışı").

İlgili belge: `2026-12-13-cockpit-takeoff-training-design.md`. Onun "Ek: Points düğmesi" bölümü bu belgeye taşındı (bkz. "Points").

## Neden

Kurucu, sahneye girince 3D ortamın içindeymiş gibi hissetmek istiyor. Bugün Preview modunda ekranın büyük kısmını sahne dışı şeyler kaplıyor:
- Studio'nun üst çubuğu (Scenes, Create, ayarlar) ve hemen altında sahnenin araç çubuğu: üst üste iki çubuk;
- solda açık başlayan uzun Scene Explorer listesi;
- altta durum çubuğu ("Environment loaded · Original model materials", "Preview · Spectator · WASD · … · 11 areas / 19 points");
- sahnenin üstünde gri yardım yazısı ("Right-click: capture mouse · WASD: move · …");
- numaralı nokta işaretleri. Pist 27 kokpitinde panelin üstünde birbirinin üstüne biniyorlar (16 ile 5, 8 ile 3, 13 · 2 · 6 · 10).

Noktaları gizlemenin de bir yolu yok. Focus view yalnız sol ve sağ paneli kapatıyor; çubuklar, yazı ve noktalar kalıyor.

Proje 1'in kaçınılacaklar listesinde "üst üste üst çubuklar" ve "sahnenin üstünde okunmayan gri yazı" var. İkisi de bu ekranda duruyor, çünkü Proje 1 sahne ekranının düzenine bilerek dokunmadı.

## Hedefler

- Preview'da sahne pencerenin tamamını kaplar. Sahnenin üstünde yalnız şunlar görünür:
  - küçük bir kontrol hapı;
  - Piko;
  - o an gerekenler: seçilen noktanın kartı, açılan liste, kısa bildirimler.
- Noktalar sade görünür: küçük amber noktalar. Birbirine yakın olanlar tek noktada birleşir ve üstünde sayı yazar.
- Noktalar Points düğmesiyle ve H tuşuyla gizlenir. Seçim hatırlanır.
- Seçilen noktanın bilgisi noktanın yanındaki bir kartta çıkar. Karttaki ileri/geri ile noktalar sırayla gezilir.
- Liste gerekince sahnenin üstüne açılır.
- Editor bugünkü gibi çalışır.

## Hedef dışı

- Editor modunun yeniden tasarımı. Nokta ve alanların isim ve içerik düzenlemesi de buna dahil.
- Cihaz alıştırma odasının düzeni. Sağdaki görev paneli kalır.
- Sahnede otomatik tur. Kurucu kartta ileri/geri'yi seçti; tur sonra eklenebilir.
- Ana sayfa, kütüphane, Create ve Settings pencereleri.
- Kokpit eğitimi. Ayrı belgede; bu ekranın üstüne kurulacak.
- VR sunumu.

## Kaçınılacaklar

Bunlar olursa, çalışsa bile iş başarısız sayılır:
- Preview'da sahnenin üstünde bir çubuk ya da kenara yapışık bir panel kalması.
- Sahnenin üstünde okunmayan gri yazı.
- Fare hareketiyle durmadan açılıp kapanan arayüz. Bu sahnede fare etrafa bakmak için kullanılıyor.
- Tak diye geçen kamera. Bu işin getirdiği bütün kamera hareketleri süzülerek olur: ileri/geri, kümeye tıklama, listeden seçme, haptaki Overview. Bugün anlık olan üç geçiş bu işte değişmez (bkz. "Öteki durumlar").
- Başka noktaların, hapın ya da Piko'nun altında kalan, okunmayan bir kart.
- Editor'de bugün çalışan bir şeyin bozulması.
- Points kapalıyken sahnede nokta işareti kalması. Seçilen noktanın kendi kart işareti hariç.

## Kısıtlar

- **Teknoloji:**
  - Unity 6000.6.7f1, URP ve UI Toolkit.
  - Arayüz kodla kuruluyor. Üç stil dosyası var, hepsi `Resources/` altında: `DesktopControls.uss` (sahne ekranı), `Studio.uss` (Proje 1'in görünümü: üst çubuk, nokta kartı, bildirim kutusu `studio-toast`) ve tema dosyası `DesktopRuntimeTheme.tss`.
  - PanelSettings `ConstantPixelSize` kullanıyor; USS'te `vw` birimi yok.
  - USS geçişleri yalnız hazır eğrilerle çalışır.
- **Pencere:** Windowed ve yeniden boyutlanabilir, varsayılan 1440×900. 1280×720 ile 2560×1440 arasında düzgün görünmeli.
- **Kare hızı:** 60 fps tutmalı. `--fps-log` ile ölçülen kare süresi 16,7 ms'yi geçmemeli.
- **Mimari:** Core UnityEngine'e bağlı değil ve .NET ile test edilir (`desktop-tools/Test-Core.ps1`).
- **Dil:** Studio'nun arayüzü İngilizce (Proje 1 kuralı). Hap, kart ve liste metinleri İngilizce.
- **Piko:** Piko'yu Bartu geliştirdi. Yeri ve davranışı değişmez. Sohbet penceresi (356×430 px) avatarın solunda açılır; açıkken Piko sağ altta yaklaşık 520 px yer kaplar. Hap buna göre yer değiştirir (bkz. "Hap").
- **Bugünkü kurallar korunur:**
  - Preview'da bir nokta yalnız etkin alandaysa ya da kameraya 2 m'den yakınsa görünür (`PreviewHotspotDistance`).
  - Watch build sürerken nokta işareti görünmez (`forge == null`, 2026-12-13'te yapıldı).
  - Sınav sırasında liste ve noktalar görünmez.
- **Testler bugünkü ekrana bağlı:**
  - `NursingRoomTests`, Editor'de "1", Preview'da "2" numaralı `pin` düğmesine üstündeki sayıyla basıyor.
  - `--hud-tour`, Scene Explorer satırlarına (`point-item`) ve Inspector'daki Training düğmesine basıyor.
  - Testler ayrıca `sidebar`, `status` ve `panel-title` sınıflarına bakıyor.
  - Bu testler yeni kancalarla güncellenir. Testlerin sayısı azalmaz: bugün Unity'de 30, Core'da 94 test geçiyor (`Test-Core.ps1`'in bildirdiği sayı).

## Yaklaşımlar

1. **Preview için sahnenin üstüne yeni bir katman (seçilen).**
   - Sahne ekranı tek parça kalır.
   - Preview'da Studio'nun üst çubuğu, araç çubuğu, Scene Explorer, Inspector ve durum çubuğu gizlenir; sahne pencereyi doldurur.
   - Hap, açılır liste, nokta kartı ve küçük noktalar ayrı küçük parçalar olur. Proje 1'deki ekran parçaları gibi `Runtime/Studio/` altında dururlar.
   - Kart, ana sayfadaki `PointCard` ile `CardPlacement`'ı kullanır.
   - Kümeleme ve nokta sırası hesabı Core'da olur ve .NET ile test edilir.
   - Editor'e geçince bugünkü düzen geri gelir.
   - Artısı: Editor'e dokunulmaz, ana sayfadaki kart yeniden kullanılır.
   - Eksisi: Inspector'daki video önizlemesi, cihaz denetimleri ve Training düğmesi karta da konabilmeli.
2. **Sahne ekranını Preview ve Editor diye iki ekrana bölmek.**
   - Uzun vadede en temiz yol bu; `DesktopBootstrap` çok küçülür.
   - Ama sınav, yatak eğitimi, cihaz alıştırması, video ve cihaz yerleştirme baştan bağlanır. Bugünkü testlerin çoğu da kırılır. Bu iş için fazla büyük.
3. **Çubukları sahnenin üstüne saydam koymak.**
   - En az iş bu.
   - Ama "yalnız sahne ve hap" düzenini vermiyor, o yüzden elendi.

Kurucu nasıl yapılacağını bana bıraktı. Ben 1. yolu seçtim.

## Kurucunun kararları (2026-12-13)

- Preview'da yalnız sahne ve küçük bir hap kalır.
- Noktalar küçük noktalar olur; birbirine yakın olanlar tek noktada birleşir.
- Noktalar arasında liste ve karttaki ileri/geri ile dolaşılır.
- Piko'nun sohbeti açılınca, yer kalmazsa hap süzülerek sola kayar; sohbet kapanınca ortaya döner.
- Points için kokpit belgesinde verilen kararlar geçerli:
  - noktalar bir düğmeyle ve H tuşuyla gizlenir;
  - son seçim hatırlanır.

## Preview düzeni

```
+------------------------------------------------------------+
| Pist 27: Kalkış Öncesi Kokpit       (4 sn sonra kaybolur)  |
|                                                            |
|                  3D sahne, kenardan kenara                 |
|                                                            |
|        .     (4)                                           |
|                    (.)---+  POINT 3 OF 19                  |
|         .                |  Throttle                       |
|                          |  Motor gücünü ayarlar. …  More  |
|                          |  [Training]                     |
|                          |  ‹    3 / 19    ›        ×      |
|                          +---------------------------      |
|                                                            |
|                                                     Piko   |
|    ( Points | List | Overview | Training | Editor | ⋯ | Home ) |
+------------------------------------------------------------+
```

### Sahne

- Preview'da çalışma alanı pencerenin tamamını kaplar. Studio'nun üst çubuğu, araç çubuğu, Scene Explorer, Inspector ve durum çubuğu görünmez.
- Kamera görüntüsü pencerenin tamamıdır: viewport tam pencere olur.
- Sol üstte sahnenin adı durur. Sahneye girince görünür, 4 saniye sonra yavaşça kaybolur.

### Hap

- Altta ortada, sahnenin üstünde tek satırlık bir çubuk.
  - Koyu ve yarı saydam, köşeleri yuvarlak.
  - Proje 1'in tasarım dilini kullanır: amber vurgu, az yazı.
- Düğmeler soldan sağa:
  - **Points:** noktaları açar ve kapar; açıkken amber görünür. İpucu metni: "Show or hide points (H)".
  - **List:** açılır listeyi açar ve kapatır.
  - **Overview:** kamerayı genel bakışa süzer, bugünkü Overview gibi.
  - **Training:** yalnız sahnede yatak eğitimi ya da sınavı varsa görünür. Açılan menüde iki grup var: Training ve Exam.
  - **Editor:** Editor moduna geçer.
  - **⋯ menüsü:** Previous view, Spectator (aç/kapa), Full screen (F11) ve Controls. Controls yardım yazısını yeniden gösterir.
  - **Home:** ana sayfaya döner. Kaydedilmemiş değişiklik varsa bugünkü uyarı çıkar.
- **Etrafa bakarken** (sağ tıkla fare yakalanınca) imleç gizlenir ve arayüze tıklanamaz. Bu sırada hap kaybolur; yerinde küçük bir "Esc · release cursor" etiketi durur. Esc ile fare bırakılınca hap geri gelir.
- **Piko'nun sohbeti açılınca** hap, sohbet penceresiyle çakışacaksa süzülerek sola, çakışmayacağı yere kayar. Sohbet kapanınca ortaya döner. Geniş pencerede yer varsa kaymaz.
- Şu işlerden biri sürerken hap gizlenir:
  - yatak eğitimi;
  - sınav;
  - cihaz alıştırması;
  - Watch build.

  O işin kendi çıkış düğmesi kullanılır: Leave training, Finish exam, Back to environment, Skip.

### Noktalar

- Preview'da numaralı yuvarlakların yerine küçük amber noktalar çizilir. Görünen çap yaklaşık 10 px, tıklama alanı yaklaşık 28 px.
- Fare bir noktanın üstüne gelince noktanın başlığı küçük bir etikette noktanın üstünde çıkar.
- **Kümeler:**
  - Ekranda birbirine 28 px'ten yakın noktalar tek noktada birleşir. Birleşen nokta biraz büyüktür ve üstünde nokta sayısı yazar.
  - Kümeye tıklayınca kamera kümenin ortasına doğru süzülür. Noktalar ekranda ayrılana kadar yaklaşır, ama kümeye 0,35 m'den fazla yaklaşmaz.
  - O yakınlıkta hâlâ ayrılmıyorlarsa kümenin yanında küçük bir liste açılır; listede o noktaların adları vardır.
- Kümeler her karede ekrandaki konumlara göre yeniden hesaplanır. Kamera yaklaştıkça kümeler kendiliğinden ayrılır.
- Hangi noktaların görüneceği bugünkü kurala bağlı kalır: etkin alanın noktaları ya da kameraya 2 m'den yakın olanlar. Ekran dışındakiler çizilmez.
- Seçilen nokta kümeden çıkar. Kartın işareti olur ve karta ince amber bir çizgiyle bağlanır.
- Points kapalıyken bütün noktalar ve kümeler gizlenir. Seçilen noktanın kartı ve kart işareti görünür kalır.
- Editor'de bugünkü numaralı işaretler kalır; Points Editor'ü etkilemez.

### Nokta kartı

- Ana sayfadaki `PointCard` (`Runtime/Studio/PointCard.cs`) ve `CardPlacement` (`Core/StudioLayout.cs`) kullanılır. `CardPlacement` bugün kartı yalnız noktanın sağına ya da soluna koymayı deniyor.
  - Kart noktanın yanında, hapa, Piko'ya, açık listeye ve öteki kartlara binmeyen bir yere konur.
  - İnce amber bir çizgi kartı noktaya bağlar.
  - Yer yoksa ana sayfadaki gibi yalnız başlık etiketi gösterilir. Kart, bu etikete tıklanınca açılır.
- Kartın içeriği, yukarıdan aşağı:
  - üst yazı "POINT 3 OF 19";
  - başlık;
  - açıklama. Uzunsa ilk 4 satır görünür; "More" kart içinde gerisini açar. Kart en fazla pencere yüksekliğinin %60'ı kadar uzar; daha uzun içerik kartın içinde kaydırılır;
  - video varsa önizlemesi:
    - dosya videosu kartta küçük oynar, tıklayınca bugünkü gibi büyür;
    - YouTube videosu kartta durgun bir resim olarak görünür ve ancak büyütülünce oynar. Sebep: YouTube ayrı bir pencerede (WebView2) bütün arayüzün üstünde çiziliyor ve hareket eden kartı izleyemez. "Open on YouTube" kalır;
  - nokta bir cihaza bağlıysa Training düğmesi (cihaz alıştırması). Bugün Preview'da Inspector'da ne varsa kartta da o olur;
  - en altta "‹  3 / 19  ›" ve kapatma düğmesi (×).
- **Sıra:** listedeki sıra kullanılır.
  - Alanlar ağaç sırasıyla gelir; her alanın noktaları dosyadaki sırayla dizilir.
  - En sonda alanı olmayan noktalar gelir.
- **İleri/geri:** "›" ve "‹" sıradaki noktaya gider ve kart orada açılır. Kamera şu sırayla karar verir:
  1. Nokta başka bir alandaysa ve o alanın kayıtlı görünümünün karesine düşüyorsa, kamera o görünüme süzülür.
  2. Değilse ve nokta zaten ekrandaysa kamera oynamaz; yalnız kart yeni noktaya geçer.
  3. Öteki durumlarda kamera noktanın yakın plan pozuna süzülür (`CloseUpPose.For`, ana sayfa turunun kullandığı). Örnekler: noktanın alanı yok; nokta alan görünümünün karesine düşmüyor; kullanıcı aynı alanda başka bir yere yürümüş.
- Listeden bir noktaya tıklamak da aynı kuralı kullanır.
- İlk noktada "‹", son noktada "›" pasiftir. Sıra başa sarmaz.
- Kartı Esc ya da × kapatır.
- Kamera hareket ederken kart noktayı izler. Kullanıcı kamerayı kendisi oynatır ve nokta ekrandan çıkarsa kart kapanır. Kameranın kendi süzülmesi sırasında kart kapanmaz.
- **Cihazlar:** bugünkü kurallar korunur.
  - Preview'da listeden ya da sahnede bir cihaz seçmek, cihaza bağlı noktanın kartını açar.
  - Bağlı noktası olmayan bir cihazın kartında yalnız cihazın adı ve kapatma düğmesi olur.
  - Cihaz denetimleri bugünkü gibi yalnız yatak eğitimi ya da sınav sırasında, yatak için çıkar. Inspector yerine yatağın yanında açılan kartta görünürler. El ünitesi olmayan yataklarda denetimlere ulaşmanın tek yolu bu kart.
- Kartın zemini koyu ve yarı saydamdır. Ana sayfadaki buzlu cam kullanılmaz, çünkü sahnede kamera hareket ettiği için buzlu cam arkadaki görüntüyle uyuşmaz.

### Açılır liste (List)

- Soldan sahnenin üstüne kayarak açılır.
  - Genişliği yaklaşık 300 px.
  - Koyu ve yarı saydam; sahne arkasında görünmeye devam eder.
- İçeriği bugünkü Scene Explorer'ın Preview hâlidir, aynı sırayla:
  - arama kutusu;
  - cihazlar;
  - "Environment overview";
  - alanlar ve altlarındaki noktalar;
  - alanı olmayan noktalar;
  - kaynak bilgisi.
- Bir noktaya tıklayınca liste kapanır, kamera süzülür ve kart açılır. Bir alana tıklayınca liste kapanır ve kamera alanın görünümüne süzülür.
- Esc ya da listenin dışına tıklamak listeyi kapatır.

### Yardım yazısı

- Okunur bir etiket olur: koyu zemin üstünde beyaz yazı. Altta ortada, hapın üstünde durur.
- Sahneye girince ve Spectator açılıp kapanınca 4 saniye görünür, sonra yavaşça kaybolur.
- ⋯ → Controls onu yeniden gösterir.
- Cihazlı odalarda bugün sol altta kalıcı duran "Left-click or E to inspect equipment" yazısı da bu etikete katılır; sahnede ayrıca durmaz.

### Bildirimler

- Preview'da yalnız kullanıcının kendi işinin sonucu ve hatalar bildirim olur. Bildirim üst ortada, Proje 1'in bildirim kutusunun (`studio-toast`) görünümüyle 3 saniye durur, sonra kaybolur.
- Sık tekrarlanan durum yazıları Preview'da gösterilmez:
  - "Saved view opened." (her alan süzülmesinden sonra);
  - "Environment loaded · Original model materials" (her girişte);
  - "Aim at equipment or select a numbered hotspot…" (boş sahneye her sol tıkta).
- Editor'de bütün yazılar bugünkü gibi durum çubuğunda kalır.

### Tam ekran

- F11 ve ⋯ → Full screen pencereyi tam ekran yapar ve geri alır (`FullScreenWindow` ↔ `Windowed`).
- Her ekranda çalışır. Seçim hatırlanmaz.

### Piko

- Yeri ve davranışı aynı kalır: sağ altta.
- Hap ortada olduğu için Piko ile çakışmaz. 1280 px genişlikte de çakışmamalı.

## Editor düzeni

- Bugünkü gibi kalır:
  - Studio üst çubuğu;
  - araç çubuğu: Preview/Editor, Overview, Previous view, Spectator, Explorer, Inspector, Focus view, Training ▾, Exam ▾, Save;
  - Scene Explorer, Inspector ve durum çubuğu;
  - numaralı işaretler.
- Araç çubuğundan Preview'a geçince Preview düzeni gelir.

## Öteki durumlar

- **Watch build:** hap, sahnenin adı ve yardım yazısı gizlidir. Build bitince ya da Skip'e basılınca görünür. Noktalar zaten gizli.
- **Yatak eğitimi:**
  - Eğitim kartı bugünkü yerinde durur; hap gizlidir.
  - Eğitimden "Leave training" ile çıkılır.
  - Eğitimin kendi işaretleri (`training-marker`) bugünkü gibi çalışır.
- **Sınav:** hap gizlidir; liste ve noktalar bugünkü gibi görünmez. "Finish exam" ile çıkılır.
- **Cihaz alıştırma odası:** bugünkü düzeni olduğu gibi kalır.
  - Studio üst çubuğu, odanın kendi çubuğu ("← Back to environment" burada), sağdaki görev paneli ve durum çubuğu görünür.
  - Oda uzun yönergeleri durum çubuğuna yazar (`Message()`). Orada bildirime çevrilmez.
- **Bugün anlık olan kamera geçişleri** bu işte değişmez:
  - yatak eğitimi ya da sınav başlarken genel bakışa geçiş (`DesktopTrainingUI.cs`);
  - alıştırma odasından dönüş (`DesktopEquipmentPractice.cs`; `NursingRoomTests` dönüşten hemen sonraki pozu denetliyor);
  - `FocusHotspot`'ın yedek yolu (`DesktopBootstrap.cs`).
- **Kokpit eğitimi (sonra yapılacak):**
  - Kart sağ üstte, Piko'nun üstünde durur. Eğitim boyunca hap gizlidir.
  - İşaretler Points'in durumundan bağımsız olarak gizlidir.
  - Kokpit belgesi bu belgeye göre güncellendi.
- **Geçişler:** Ana sayfadan sahneye giriş (`PinTransition`) ve geri dönüş değişmez. Giriş, pencereyi dolduran sahneye iner.

## Points

Bu bölüm kokpit belgesinden taşındı ve hapa uyarlandı.
- **Yeri:** haptaki "Points" düğmesi. İpucu metni: "Show or hide points (H)".
- **H tuşu** düğmeyle aynı işi yapar. Bir yazı alanı odaktayken çalışmaz: liste araması ve Piko sohbeti.
- **Kapalıyken** noktalar ve kümeler gizlenir. Bunlar etkilenmez:
  - liste ve nokta kartı;
  - yatak eğitiminin işaretleri;
  - cihaz alıştırmasının vurgusu;
  - kokpitteki halka.
- **Listeden nokta seçmek** kapalıyken de çalışır: kart açılır, noktanın kart işareti görünür.
- **Editor'de** noktalar hep görünür. Hap Editor'de yok, H orada etkisizdir.
- **Watch build** sürerken işaretler her durumda gizlidir (2026-12-13'te yapıldı).
- **Hatırlama:**
  - Seçim Studio ayarlarına (`StudioSettings`) kaydedilir.
  - İlk açılışta noktalar açıktır.
  - Kapatılınca sonraki sahnelerde ve Studio yeniden açıldığında da kapalı gelir.
  - Settings penceresinde ayrı bir satır yok.

## Kod yapısı (öneri)

- **Core** (UnityEngine'e bağlı değil):
  - `StudioSettings`'e Points seçimi eklenir; ilk değeri açık.
  - Kümeleme: ekrandaki konumları ve yarıçapı alır, kümeleri verir. Aynı girdiye her zaman aynı sonucu verir.
  - Nokta sırası: projenin alan ağacına göre noktaların sırasını verir; listeyle aynı sıradır.
- **Runtime** (Proje 1'deki gibi `Runtime/Studio/` altında ekran parçaları):
  - hap ve ⋯ menüsü;
  - açılır liste. Bugünkü `RenderTree` içeriğini kullanır ya da onu iki yerin paylaşacağı hâle getirir;
  - noktalar ve kümeler: çizim, fare üstü etiketi, küme tıklaması;
  - nokta kartı. `PointCard` genişletilir ya da sahne için ondan bir tür yazılır: ileri/geri, açıklamanın uzaması, video, cihaz denetimleri;
  - bildirim kutusu ve yardım etiketi.
- **`DesktopBootstrap`:**
  - Preview/Editor düzen değişimi (`UpdatePanels`, `SetMode`);
  - viewport'un tam pencere olması;
  - `Message()` metinlerinin bildirime gitmesi;
  - H ve F11 tuşları.
- **Inspector içeriğini üreten kod** bugün doğrudan `inspector`'a ekliyor: video önizlemesi, cihaz denetimleri, Training düğmesi. Bu kod, içeriği eklediği yeri parametre olarak alacak şekilde değişir; böylece kartta da kullanılır. İş yalnız bundan ibaret değil:
  - videonun oynatma ve görünürlük denetimi Inspector'ın açık olmasına bağlı (`DesktopHotspotVideo.cs`);
  - bugün yalnız dosya videoları tıklayınca büyüyor;
  - `FramePractice`, Training düğmesinin açık bir Inspector'da durduğunu varsayıyor (`DesktopEquipmentPractice.cs`).
- Sınıf ve dosya adları kurucuya bırakılır.

## Test ve doğrulama

**Core (.NET):**
- Points seçimi kaydedilir ve geri okunur; ilk değer açık.
- Kümeleme:
  - uzak noktalar ayrı kalır;
  - yakın noktalar tek küme olur;
  - tam sınırdaki mesafe doğru sonuç verir;
  - sonuçların sırası kararlıdır;
  - boş girdi boş sonuç verir.
- Nokta sırası: iç içe alanlarda, alanı olmayan noktalarda ve boş projede doğru; listeyle aynı sırada.

**Unity play mode:**
- Preview'a girince Studio üst çubuğu, araç çubuğu, Scene Explorer, Inspector ve durum çubuğu görünmez. Viewport tam penceredir ve hap görünür.
- Editor'e geçince bugünkü düzen gelir, Preview'a dönünce gider.
- Points ve H noktaları gizler ve gösterir. Bir yazı alanı odaktayken H etkisizdir. Seçim, Studio yeniden açılınca korunur.
- Ekranda yakın duran iki nokta tek küme olur. Kümeye tıklayınca kamera yaklaşır ve noktalar ayrılır.
- Noktaya tıklayınca kart açılır.
  - "›" kamerayı sıradaki noktaya götürür ve kart orada açılır.
  - İlk ve son noktada ilgili ok pasiftir.
- List açılır. Listeden bir noktaya tıklayınca liste kapanır ve kart açılır.
- Yardım etiketi 4 saniye sonra kaybolur.
- Watch build, yatak eğitimi ve sınav sırasında hap gizlidir; iş bitince geri gelir.
- `NursingRoomTests` ve `StudioShellTests` yeni kancalarla geçer.

**Ekran turu:**
- Pist 27 ve hemşirelik odasında, 1440×900 ve 1280×720 boyutlarında şu anların görüntüsü alınır:
  - sahneye giriş;
  - nokta kartı;
  - küme;
  - liste açık;
  - Points kapalı;
  - Editor.
- Bugün `Run-HudTour.ps1` temiz veriyle yalnız iki örnek sahne kullanıyor; Pist 27 tura eklenir.
- `--fps-log` ile kare süresi 16,7 ms'yi geçmemeli.

**Elle kabul:** kurucuyla birlikte yapılır.

## Benim kararlarım

Kurucu bunları okurken itiraz edebilir:
- **Kapsam:**
  - Editor ve isim/içerik düzenleme bu işte yok.
  - Cihaz alıştırma odası bugünkü düzenini korur.
  - Otomatik tur yok.
- **Hap:**
  - Hapta şu düğmeler var: Points, List, Overview, Training (varsa), Editor, ⋯, Home.
  - Previous view ve Spectator ⋯ menüsünde.
  - Etrafa bakarken hap kaybolur, yerinde "Esc · release cursor" etiketi durur.
  - Bir iş (eğitim, sınav, alıştırma, Watch build) sürerken hap gizlenir.
- **Sahnenin üstündeki yazılar:**
  - Sahnenin adı ve yardım yazısı 4 saniye sonra kaybolur.
  - Preview'da durum çubuğunun yerine 3 saniyelik bildirimler var.
- **Noktalar ve kümeler:**
  - Ölçüler: nokta yaklaşık 10 px, tıklama alanı 28 px, kümeleme mesafesi 28 px, kümeye en fazla 0,35 m yaklaşılır.
  - Ayrılmayan küme küçük bir listeye açılır.
- **Kart:**
  - Kart koyu, yarı saydam bir zemin kullanır, buzlu cam değil.
  - İleri/geri başa sarmaz.
  - Kullanıcı kamerayı oynatıp nokta ekrandan çıkınca kart kapanır.
- **Tam ekran:** F11 ile açılır, seçim hatırlanmaz.
- **Dil:** hap, kart ve liste metinleri İngilizce.
- **Sıra:** Önce bu iş, sonra kokpit eğitimi.
- **Okuyucunun sorularına verdiğim cevaplar:**
  - İleri/geri ve listeden seçmede kamera alan görünümüne yalnız nokta o karedeyse gider; yoksa yakın plan pozuna süzülür.
  - Cihazlarda bugünkü kurallar korunur. Denetimler yatak eğitimi ve sınavda yatağın yanındaki kartta çıkar.
  - Bugün anlık olan üç kamera geçişi bu işte değişmez.
  - Alıştırma odası çubukları ve durum çubuğuyla bugünkü gibi kalır.
  - YouTube videosu kartta durgun resimdir; büyütülünce oynar.
  - Sık tekrarlanan durum yazıları Preview'da gösterilmez.
  - "Left-click or E to inspect equipment" yazısı yardım etiketine katılır.

## Kurucuya bırakılanlar

- Hapın, noktaların ve kartın tam ölçüleri, renk tonları ve geçiş süreleri. Bunlar Proje 1'in tasarım sistemi içinde kalır.
- Kümeleme mesafesi ve kümeye en fazla yaklaşma mesafesi. 28 px ve 0,35 m yalnız başlangıç değerleri.
- Kartın yerleşim kuralları. `CardPlacement`'ın kaçındığı alanlara hap, Piko ve açık liste eklenir.
- `RenderTree`'nin liste ve Scene Explorer arasında nasıl paylaşılacağı.
- Sınıf ve dosya adları.
