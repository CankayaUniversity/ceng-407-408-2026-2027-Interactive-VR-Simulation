# Pist 27 · Kokpitte kalkış eğitimi ve sınavı — tasarım

2026-12-13 · Durum: onaylandı (kullanıcı, 2026-12-14)

Sahne: "Pist 27: Kalkış Öncesi Kokpit" (`ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1`). Atelier, Gemini ile üretilmiş bir eğitim uçağı kokpiti fotoğrafından yaptı. İstek metni: `E:\Ders\Bitirme\kokpit-adaylari\istek.txt`.

Nokta işaretlerini gizleyip gösteren **Points** düğmesi önce bu belgedeydi. 2026-12-13'te sahne ekranı belgesine (`2026-12-13-scene-screen-design.md`) taşındı. Kokpit eğitimi o belgedeki yeni sahne ekranının üstüne kurulur; önce sahne ekranı yapılır (`feature/scene-screen`, 88cf588).

## Neden

Kullanıcının isteği: "Uçakta doğru işleri yapınca uçağı uçurabilelim." Modeller iyi ve gerçeğe yakın görünmeli. Kullanıcı bu özelliğe "etkileşimli sınav" diyor: rehberli bir eğitimin yanında, yardımsız bir sınav da olmalı.

Bugün sahnede yalnız bilgi noktaları var (11 alan, 19 nokta). Hiçbir şey hareket etmiyor, uçak kalkmıyor.

Bitirme sunumunda görmek istediğimiz an şu:
- öğrenci sahneyi açar ve sağdaki **Başlayalım** düğmesine basar;
- kalkış öncesi kontrol listesini gerçek kumandalara tıklayarak yapar;
- gazı verir, freni bırakır, 55 knot'ta lövyeyi çeker;
- uçak havalanır ve kısa bir uçuş izlenir.

## Hedefler

- Kokpit sahnesinde, 3B görüntünün sağında bir kart. Kartta amber **Başlayalım** ve sade **Sınav** düğmeleri var. Başlayalım rehberli eğitimi, Sınav yardımsız sınavı başlatır.
- 12 adımlık kalkış öncesi kontrol listesi. Öğrenci adımları sırayla, kokpitteki kumandaya tıklayarak yapar.
- Her kumanda kendi yönünde hareket eder.
- Göstergelerin ibreleri o anki değeri gösterir; Heading'in kartı ve Attitude'un ufku da oynar. Motor çalışınca motor sesi duyulur.
- Son üç adımı öğrenci yapar: gaz tam, park freni bırak, 55 knot'ta lövyeyi çek. Ardından uçak kalkar, tırmanır ve yaklaşık 1 dakikalık hazır bir uçuş oynar (A seçeneği).
- Sonda bir sonuç kartı süreyi ve hataları gösterir. Sınavda ayrıca geçti/kaldı yazar. Kartta **Tekrar** ve **Bitir** düğmeleri var.
- Eğitim ve sınav metinleri Türkçe ve İngilizcedir. Settings'in en üstündeki yeni **Language** bölümü hangisinin görüneceğini seçer.
- Aynı kumanda adlarıyla ve yeni pişirmeyle yapılmış başka kokpit sahnelerinde de çalışır. Kokpit, Studio'da yeni bir cihaz türüdür (1. yol).
- Bütün sahnelerde nokta işaretleri bir düğmeyle gizlenip gösterilebilir (sahne ekranı belgesinde yapıldı).

## Hedef dışı

- Uçuş fiziği, öğrencinin uçağı serbestçe uçurması, iniş.
- Eğitmenin adımları Editor'de değiştirmesi. Kokpit dersleri Editor'ün Training ve Exam menülerinde görünmez.
- Kokpit modelinin yeniden tasarlanması ya da Claude ile yeniden üretilmesi. Model yalnız yerelde yeniden pişirilir (bkz. "Model: ibreler ve sabit parçalar ayrı").
- Piko'nun kodu. Konuşma, ses ve portre aynı kalır.
- Studio'nun geri kalanının çevirisi (ana sayfa, kütüphane, pencereler, çubuk, menü başlıkları, mesajlar). Bu ayrı bir iştir. O iş gelene kadar Studio'nun kendi yazıları İngilizce kalır.
- Bu adları taşımayan eski kokpit sahneleri: `ai-ucak-kokpiti-ai-463837` ve ekibin `b737-cockpit` ortamı. Eski pişirmeden gelen Pist 27 (v1) de buna dahildir. Bu sahnelerde kart çıkmaz.
- Sınav sonuçlarının kaydedilmesi.
- VR.

## Kaçınılacaklar

Bunlar olursa, çalışsa bile iş başarısız sayılır:

- Oyun gibi görünen bir arayüz: büyük oklar, yanıp sönen renkler, puan sayacı.
- Kokpiti kapatan bir kart. Göstergeler ve camdan dışarısı hep görünmeli.
- Uçuşta zeminin kenarı, boşluk ya da 200 m'de kesilen yer görünmesi.
- Takılma. Bugün Studio bir kareyi ortalama 7 ms'de çiziyor; eğitim boyunca ortalama 16,7 ms'yi (60 fps) geçmemeli.
- Başka sahnelerin değişmesi. Kart yalnız kokpit tanınan sahnede çıkar.
- Kumandanın sabit parçasının (plaka, yuva, skala, körük, burç) kumandayla birlikte oynaması.

## Kısıtlar

- Kod yapısı bugünkü gibi kalır: kurallar `Desktop/Core`'da (dotnet testli), görüntü `Desktop/Runtime`'da (Unity).
- `EquipmentAction`'a yeni değerler yalnız sona eklenir.
- Sahne motorunun pişirme adımı değişir ve Pist 27 yerelde yeniden pişirilir; Claude çalışmaz. Bunun dışında her şey Studio sahneyi açınca kurulur. Studio `project.json`'a bir şey yazmaz.
- Motorun repodaki kopyası `ai-scene-generator/` altındadır; değişiklikler orada yapılır ve commit'lenir. Studio'nun kullandığı canlı motor `E:\Ders\Bitirme\ai3d` git'te değildir. Değişiklikler oraya yalnız kullanıcının onayıyla kopyalanır.
- Kamera `DesktopNavigation`'dan gelir: near 0,02 m, far 200 m, bakış açısı ±85°. Uçuş için far büyütülmeli; eğitim bitince eski değer geri gelir.
- Sahnede 47 kök düğüm var, her biri tek parça. Dünya iki düğüm: `Airfield` (2400 × 3000 m, merkezi z −897) ve `HorizonHaze_far.001`. Geri kalan her şey uçağa ait.
- Kumandalar küçük: 2–8 cm. Pilot gözünden 0,6–0,8 m uzakta.
- Göstergelerin ibreleri modelde var: `scene.py` onları ayrı nesneler olarak kuruyor (`<Gösterge>_needle<i>`). Ama bugünkü pişirme her kök grubun parçalarını tek bir ağa birleştiriyor, bu yüzden ibreler oynatılamıyor.
- Aynı nedenle bazı kumandalar sabit parçalarıyla tek parça. Bugünkü haliyle oynatılırlarsa şunlar olur:
  - yakıt seçici yazılı plakasıyla döner;
  - flap kolu yuvası ve skalasıyla kayar;
  - master şalteri plakasıyla devrilir;
  - lövye körüğüyle birlikte panelden ayrılır;
  - gaz, karışım ve karbüratör ısıtma düğmeleri içeri itilince paneldeki burçları da kaybolur.
- Proje ortak: Piko dahil gereken her şey değişebilir, kimseden önceden izin istenmez; değişiklikler geliştirme bitince ekiple konuşulur (kullanıcı, 2026-12-14).
- Dil seçimi yalnız Settings penceresindedir. Simülasyon ve ders boyunca ekranda dil seçimi ya da dil düğmesi görünmez (kullanıcı, 2026-12-14).
- Commit'lerde Claude ortak yazar satırı olmaz. Push yapılmaz.

## Yaklaşımlar

1. **Kokpit, Studio'da yeni bir cihaz türü (`cockpit`).** Yatak, pompa ve oksijen eğitimlerinin ekipman sistemi kullanılır: durum, eylemler, alıştırma rehberi ve hata sayımı. Kumandalar sahnedeki adlarından bağlanır. **Seçilen yol (kullanıcı, 2026-12-12).** Nedeni: mevcut eğitimlerle aynı yapı, Core'da test edilebilir, başka kokpit sahnelerine taşınır.
2. **Sahneye özel betik.** En hızlısı ama Pist 27'ye bağlı ve testi zor. İkinci bir kokpitte baştan yazılır.
3. **Genel "hareketli parça" sistemi.** Eğitmen parçaları ve hareketlerini Editor'de tanımlar. En esnek ama en uzun yol, ve uçuşu yine çözmez.

Uçuş için **A seçeneği** seçildi (kullanıcı: "bu iyi"). Fizik yok. Son adımları öğrenci yapar, gerisi hazır bir rota.

Sınav, eğitimle aynı oturum ve rehberle yapılır; yalnız yardımlar kapalıdır ve sonda geçme kuralı uygulanır. Ayrı bir sınav sistemi kurulmaz.

## Kullanıcının kararları

- 1. yol: kokpit yeni bir cihaz türü olacak.
- Uçuş A seçeneğiyle olacak:
  - öğrenci gazı tam verir, park frenini bırakır ve 55 knot'ta lövyeyi çeker;
  - ardından yaklaşık 1 dakikalık uçuş kendiliğinden oynar;
  - fizik yok.
- Başlatma kartının yeri (2026-12-13): sağda, kokpitin üstünde. Düğmenin adı "Başlayalım". Basınca:
  - yan paneller kapanır;
  - kamera pilot koltuğuna geçer;
  - kart kontrol listesine dönüşür.
- Görünüm gerçeğe yakın olmalı.
- Nokta işaretleri (2026-12-13), kullanıcı: "sürekli açık olması iyi olmuyor".
  - Gizleme düğmesinin adı **Points**. H tuşu da aynı işi yapar. Yeri, sahne ekranı belgesindeki haptır.
  - Son seçim hatırlanır.
- Model (2026-12-13): pişirme adımı ibreleri ve sabit parçaları ayrı bıraksın; Pist 27 yerelde yeniden pişirilsin. Studio açılışta modeli kesmez, kusurlar da kabul edilmez.
- Görüş dışındaki kumandalar (2026-12-13): kamera her adımda sıradaki kumandaya kendisi bakar. Öğrenci isterse sağ tuşla sürükleyerek etrafa bakar.
- 2026-12-14 (bu belgenin onayı):
  - **Eğitim ve sınav ikisi de olacak.** Sınavda amber halka, Piko ipucu ve kameranın sıradaki kumandaya kendiliğinden dönmesi yok; öğrenci kumandayı kendisi bulur.
  - Sınav kartında 12 adımın listesi eğitimdeki gibi görünür. Sınav kumandaların yerini ve kullanılışını ölçer.
  - Sınavda yanlış kumanda hareket etmez ve hata sayılır; kart doğrusunu söylemez.
  - Sınavı geçme kuralı: en çok 2 hata. Puan yok, yalnız geçti/kaldı.
  - Sınav, kartta Başlayalım'ın yanındaki sade **Sınav** düğmesinden başlar. İkisi alttaki çubuğun Training menüsünde de görünür: Training başlığı altında "Kalkış eğitimi", Exam başlığı altında "Kalkış sınavı".
  - Dil: kokpit eğitimi ve sınavı iki dilli. Settings'teki "Piko language" tek bir **Language** ayarı olur, Settings'in en üstünde ayrı bir bölümde durur ve hem Piko'yu hem kokpiti yönetir. Studio'nun geri kalanının çevirisi ayrı bir iştir.
  - Uçuş rotası spec'teki gibi: düz tırmanış, sonra 15° yatışla sola dönüş.
  - Sıradaki kumandanın işareti ince, sabit, amber bir halka; yazısız.
  - Eski pişirmeden gelen sahnede (Pist 27 v1) kart çıkmaz.
  - "Benim kararlarım" ve "Kurucuya bırakılanlar" bölümlerinin hepsi onaylandı.

## Eğitim akışı

### Başlamadan önce: kart

- **Ne zaman görünür:** üç koşulun hepsi tutunca:
  - Studio Preview modunda;
  - sahne yüklenmiş ve Watch build bitmiş;
  - sahnede kokpit tanınmış (bkz. "Kokpitin tanınması").
- Editor modunda kart görünmez.
- **Yeri:** 3B görüntünün sağ üst kısmı, Piko'nun üstü. Yatak eğitiminin kartıyla (`training-card`) aynı aile. Seçili noktanın kartı (`ScenePointCard`) bu kartın üstüne binmez.
- **İçeriği:**
  - başlık "Kalkış eğitimi";
  - alt satır "12 adım · yaklaşık 4 dakika";
  - amber renkli **Başlayalım** düğmesi ve yanında sade **Sınav** düğmesi.
- Alttaki çubuğun **Training** menüsü kokpit derslerini de gösterir: Training başlığı altında "Kalkış eğitimi", Exam başlığı altında "Kalkış sınavı". Menü başlıkları Studio'nun kendi yazılarıdır, İngilizce kalır.

### Başlayınca (eğitim)

- Preview'da Scene Explorer ve Inspector zaten görünmez (sahne ekranı belgesi). Eğitim boyunca hap da gizlenir; eğitim bitince geri gelir.
- Kamera yaklaşık 1 saniyede pilot gözüne süzülür: sol koltuk, göz hizası. Panel ve pist birlikte görünür.
- Nokta işaretleri (numaralı halkalar) Points düğmesinin durumu ne olursa olsun gizlenir. Eğitim bitince kullanıcının Points seçimi geri gelir. Sıradaki kumandanın çevresinde ince, sabit, amber bir halka durur.
- **Kamera her adımda sıradaki kumandaya kendisi bakar.** Gerekirse yaklaşık 1 saniyede döner, böylece halka hep ekranda kalır. Bu en çok iki kumanda için gerekli, çünkü ikisi de pilot gözünden görünmüyor:
  - yakıt seçici: göz hizasının yaklaşık 71° altında, 44° sağında; sol koltuk bir kısmını örtüyor;
  - trim tekerleği: göz hizasının yaklaşık 57° altında, yarısı konsolun içinde.
- Son üç adımda (gaz, fren, lövye) kamera panel ve pisti birlikte gösterir.
- WASD kapalıdır, çünkü öğrenci oturuyor.
- Sağ tuş basılıyken sürüklemek etrafa baktırır; tuş bırakılınca imleç geri gelir. Eğitimde Esc ile fare bırakmaya gerek kalmaz. Kumandalara imleçle tıklanır.
- Hap gizli olduğu için eğitim boyunca Training menüsüne ulaşılamaz; başka bir eğitim ya da sınav başlatılamaz.
- Kartta şunlar görünür:
  - ilerleme, örneğin "3/12";
  - 12 satırlık liste: ✓ biten, ▶ sıradaki, ○ bekleyen adım;
  - sıradaki adımın cümlesi, büyük harfle;
  - altında kısa bir ipucu satırı, "Piko · …" diye başlar;
  - hata sayısı;
  - **Eğitimden çık** düğmesi.

### Sınav

Sınav eğitimle aynı akıştır: aynı başlangıç durumu, aynı 12 adım, aynı kalkış ve uçuş. Farkları şunlar:

- Kartın başlığı "Kalkış sınavı". 12 adımın listesi ve sıradaki adımın cümlesi eğitimdeki gibi görünür.
- Amber halka yok. Kamera sıradaki kumandaya kendiliğinden dönmez; öğrenci sağ tuşla sürükleyerek bakar ve kumandayı kendisi bulur.
- Piko ipucu satırı yok. Piko da sınav boyunca gizlenir (yatak sınavında olduğu gibi).
- Hata sayısı sınav sürerken gösterilmez; sonuç kartında görünür.
- Yanlış kumanda hareket etmez ve hata sayılır. Kart yalnız kısa bir "Yanlış kumanda." satırı gösterir; neye tıklandığını ve doğrusunu söylemez.
- Erken çekişte kart "Henüz erken." der ve hata sayılır. 70 kt'ta "Şimdi çek!" uyarısı çıkmaz; hız yine 70 kt'ta durur ve uçak lövye çekilene kadar kalkmaz.
- Çıkış düğmesinin adı **Sınavdan çık**.
- **Geçme kuralı:** en çok 2 hata geçer, 3 ve üstü kalır.

### Başlangıç durumu

Kokpit soğuk başlar:
- park freni bırakılmış;
- master şalteri kapalı; panel ışıkları ve telsiz ekranları sönük;
- yakıt seçici LEFT konumunda;
- karışım dışarıda (kapalı);
- karbüratör ısıtma çekili (sıcak);
- anahtar OFF konumunda;
- flap 0°, trim nötr;
- gaz rölantide, motor durmuş.

### 12 adım

| # | Kartta yazan | Kumanda düğümü | Tıklayınca |
|---|---|---|---|
| 1 | Park frenini çek | `ParkingBrake` | T kol birkaç cm dışarı çekilir. |
| 2 | Master şalterini aç | `MasterSwitch` | İki yarı da devrilir. Panel ışıkları (`Emit…` düğümleri) ve telsiz ekranları yanar, cayro sesi başlar. |
| 3 | Yakıt seçiciyi BOTH yap | `FuelSelector` | Kol LEFT'ten BOTH'a döner. |
| 4 | Karışımı tam zengin yap | `Mixture` | Düğme içeri itilir. |
| 5 | Karbüratör ısıtmayı soğuk yap | `CarbHeat` | Düğme içeri itilir. |
| 6 | Motoru çalıştır: anahtarı START'a çevir | `IgnitionKey` | Anahtar START'a döner. Motor çalışır, anahtar BOTH'a geri gelir. Devir yaklaşık 1000 RPM, motor sesi başlar. |
| 7 | Flapı 10°'ye indir | `FlapSwitch` | Kol bir çentik aşağı iner. |
| 8 | Trimi kalkış konumuna getir | `TrimWheel` | Tekerlek döner. |
| 9 | Lövyenin serbest olduğunu kontrol et | `Yoke_Left` (`Yoke_Right` onunla birlikte) | Lövye ileri-geri ve sağa-sola tam gidip ortaya döner. |
| 10 | Gazı tam ver | `Throttle` | Düğme sonuna kadar içeri itilir. Devir 2300'e, ses yükselir; uçak frende hafifçe titrer. |
| 11 | Park frenini bırak | `ParkingBrake` | Kol içeri itilir, uçak pistte hızlanmaya başlar. |
| 12 | 55 knot'ta lövyeyi çek | `Yoke_Left` | Lövye geri gelir, burun kalkar, uçak havalanır. |

Pedallar bu eğitimde kullanılmaz.

### Hatalar

- **Yanlış kumanda:** kumanda hareket etmez. Hata sayısı bir artar.
  - Eğitimde kart neye tıklandığını ve sıradaki adımı söyler, örneğin "Bu karbüratör ısıtma. Sıradaki: yakıt seçici."
  - Sınavda kart yalnız "Yanlış kumanda." der.
- **Daha önce yapılmış bir kumanda:** hareket etmez, hata sayılmaz. Park freni ve lövye iki adımda kullanılır; sırası gelmeden ikinci kez tıklanmaları yanlış kumanda sayılır.
- **Erken çekiş (55 kt'tan önce):** eğitimde kart "Henüz erken: 55 knot'u bekle." der, sınavda "Henüz erken.". Hata sayısı bir artar.
- **Geç çekiş:**
  - eğitimde 70 kt'u geçince kart "Şimdi çek!" der; sınavda demez;
  - hız 70 kt'ta sabit kalır ve uçak lövye çekilene kadar kalkmaz;
  - 70 kt'tan sonra çekmek hata sayılır.
- Adımlar arasında süre sınırı yok.

### Kalkış koşusu ve uçuş (A seçeneği)

- Fren bırakılınca hız yaklaşık 10 saniyede 0'dan 55 kt'a çıkar. Hız ibresi bunu izler.
- Lövye çekilince burun 2 saniyede yaklaşık 8° kalkar ve uçak yerden kesilir.
- Ardından yaklaşık 60 saniyelik hazır rota oynar:
  - **0–20 sn:** düz tırmanış, 70 kt, dakikada yaklaşık 700 ft.
  - **20–45 sn:** hafif sola dönüş, 15° yatış. Burun yönü 270'ten 180'e gelir.
  - **45–60 sn:** kanatlar düzelir, tırmanış sürer. Uçak yaklaşık 700 ft'e çıkar.
  - Sonra ekran kararır ve sonuç kartı açılır.
- Bütün göstergeler rotayı izler: hız, irtifa, dikey hız, yön (`Heading`), yapay ufuk (`Attitude`), dönüş göstergesi (`TurnCoordinator`), devir (`Tachometer`).
- Uçuş sırasında kart küçülür. Yalnız "Kalkış · 68 kt · 420 ft" gibi bir satır ve çıkış düğmesi kalır.

### Sonuç

- Eğitimde kart "Kalkış tamam" der. Sınavda "Sınav · Geçti" ya da "Sınav · Kaldı" der. Altında üç şey var:
  - süre: Başlayalım'dan (ya da Sınav'dan) tekerleklerin yerden kesildiği ana kadar;
  - hata sayısı;
  - hataların hangi adımlarda olduğu.
- **Tekrar:** uçak piste, kumandalar başlangıç durumuna döner; aynı mod 1. adımdan başlar.
- **Bitir:** aynı sıfırlama yapılır, ayrıca kamera Overview'a, paneller eski haline döner. Kart yine Başlayalım ve Sınav düğmeleriyle görünür.
- **Eğitimden çık** ve **Sınavdan çık** her an Bitir gibi çalışır, ama sonuç kartı göstermez.
- Sonuçlar kaydedilmez.

## Dil

- Settings'in en üstünde yeni bir **Language** bölümü: English / Türkçe seçimi ve altında kısa bir not ("Piko and trainings use this language."). Piko bölümünde yalnız Gemini anahtarı kalır.
- Bu ayar bugünkü "Piko language" ayarının yerini alır ve Piko'yu da yönetir. Ayar dosyasındaki anahtar `pikoLanguage` olarak kalır, böylece mevcut ayarlar geçerli kalır.
- Kokpit eğitimindeki ve sınavındaki her metin iki dillidir: başlangıç kartı, Training menüsündeki ders adları, adımlar, ipuçları, hata satırları, uçuş satırı, sonuç kartı ve düğmeler. Türkçe metinler bu belgedeki gibidir; İngilizceleri kurucu yazar.
- Studio'nun kendi yazıları (Points, List, Training, Exam başlıkları, Settings'in başlıkları) tam çeviri işi gelene kadar İngilizce kalır.
- Dil, kart ya da ders kurulurken okunur. Settings Studio'nun ana sayfasından açıldığı için değişiklik, sahne yeniden açılınca görünür.

## Görünüm ve gerçekçilik

### Kumandaların hareketi

- Atelier her kumandayı ayrı bir düğüm yaptı ve pivotunu doğru koydu.
- Her kumanda ya kendi pivotunun çevresinde döner ya da kendi ekseninde kayar. Yeniden pişirmeden sonra yalnız hareket eden kısmı oynar; sabit parçası yerinde kalır.
- Hareketler 0,3–0,6 saniye sürer ve yumuşak biter. Şalterlerde tık, kollarda sürtünme sesi duyulur.

### Göstergeler

Studio modelin kendi ibrelerini döndürür. Yeni ibre eklenmez. Yeniden pişirme sonrası ibreler ayrı düğümlerdir.
- `Airspeed`: bir ibre (hız);
- `Altimeter`: iki ibre (uzun yüzlük, kısa binlik);
- `VerticalSpeed`: bir ibre;
- `Tachometer`: bir ibre (devir);
- `TurnCoordinator`: uçak simgesi (`TurnCoordinator_symbol`) dönüşte yatar;
- `Heading`: kadran kartı (`Heading_card`) yönle döner; üstündeki uçak simgesi sabit kalır;
- `Attitude`: ufuk kartı (`Attitude_card`) yatışla döner; üstündeki simge sabit kalır. Yunuslama gösterilmez, çünkü kart yalnız dönebilir.
- Diğer göstergeler (VOR1/2, ADF, Suction, Ammeter, FuelQty, Clock) donuk kalır.

İbre ölçekleri `scene.py`'deki kadran çiziminden okunur, örneğin hız ibresi için açı = 30° + kt × 1,5 ve devir ibresi için açı = 215° + (RPM / 100) × 8,3.

Kokpit tanınınca ibreler ve kartlar başlangıç değerine konur: motor durmuş, uçak yerde, yön 270. Bugün modelde rastgele açılarda duruyorlar.

### Motor

- Motor sesi rölantide derin, tam gazda yüksek bir uğultudur ve devre göre değişir. Ses kabin içinden duyulur gibidir.
- Ses Studio'daki diğer cihaz sesleri gibi kodda üretilir (`EquipmentAudio`'nun yolu). Ses dosyası ya da indirme yok.
- Sahnede ayrı bir pervane yok; pervane `Airframe`'in içinde birleşik. Motor çalışırken burnun önüne yarı saydam, dönen bir pervane diski konur. Pilot gözünden görünüp görünmediğine build'de bakılır.

### Dünya

- Havaalanı (2,4 × 3 km) bir dakikalık uçuş için küçük. Eğitim başlayınca Studio altına büyük, düz bir zemin koyar (yaklaşık 40 × 40 km). Zeminin rengi havaalanının çimenine uyar.
- Kenarları gizleyen hafif bir sis eklenir. Sisin rengi ufuktaki pusla aynıdır.
- Kameranın uzak düzlemi eğitimde 200 m'den yaklaşık 15 km'ye çıkar; eğitim bitince 200 m'ye döner.
- Bugünkü açık gri gökyüzü yeterli.
- Öğrenci lövyeyi hiç çekmezse uçak pist bittikten sonra 70 kt'ta zeminde ilerlemeyi sürdürür. Çarpma ya da kaza yoktur.

### Ne hareket eder

- Uçuşta uçak hareket eder, dünya yerinde durur.
- Eğitim başlarken uçağa ait kök düğümler, çalışma sırasında kurulan tek bir uçak düğümünün altına alınır. Kamera da bu düğümün altında, pilot gözündedir.
- Eğitim bitince her düğüm eski yerine döner.

## Model: ibreler ve sabit parçalar ayrı

**Bugün:** `scene.py` parçaları ayrı nesneler olarak kuruyor:
- ibreler: `Airspeed_needle0`, `Altimeter_needle0`, `Altimeter_needle1` …;
- sabit parçalar: `FuelSelector_plate`, `MasterSwitch_plate`, `FlapSwitch_slot`, `FlapSwitch_scale`, `Yoke_Left_boot`, `Throttle_bushing` …;
- gösterge simgeleri: `TurnCoordinator_symbol`, `Attitude_symbol`, `Heading_symbol`;
- gösterge yüzleri: `<Gösterge>_face`.

Pişirme (`ai-scene-generator/blender/bake.py`) her kök grubu tek ağa birleştirdiği için bu ayrım GLB'de kayboluyor.

**Değişiklik:** pişirme, adının sonu şu eklerden biri olan parçaları birleştirmeden bırakır:
- `_needle<n>`, `_symbol` ve `_card`: grubun **çocuğu** olarak ayrı düğüm. Grupla birlikte taşınırlar ama kendi başlarına dönebilirler.
  - Düğüm, `scene.py`'deki kendi konumunu ve dönüşünü taşır; ağı kendi yerel uzayındadır. Böylece pivot gösterge yüzünün merkezinde kalır.
  - Dönme ekseni yüzün normalidir.
- `_plate`, `_slot`, `_scale`, `_boot`, `_bushing`: **ayrı kök düğüm**. Böylece kumanda hareket edince yerinde kalırlar.

Kalan parçalar bugünkü gibi birleşir. Kumandanın adı (örneğin `FlapSwitch`) yalnız hareket eden kısmı taşır: kol ve topuz.

**Pist 27'nin `scene.py`'sinde ad düzeltmesi:** Heading ve Attitude'un yüzleri `Heading_card` ve `Attitude_card` olur. Bu iki parçanın boyandığı satır da yeni adı bulacak şekilde düzeltilir. Başka bir şey değişmez; model aynı kalır. Diğer göstergelerin `_face` parçaları birleşmeye devam eder.

**Pist 27'yi yeniden pişirme:**
- Atelier işinin `scene.blend` dosyası (`E:\Ders\Bitirme\ai3d\output\_atelier\f237c1cb559b\`), ad düzeltmesi uygulanarak yeni pişirmeyle yerelde, yalnız Blender ile yeniden pişirilir. Claude çalışmaz. Atelier işinin klasörüne yazılmaz; çıktı başka bir klasöre gider.
- Bu iş repoda elle bir kez çalıştırılan bir betikle yapılır (motor komutu değil).
- Sonuç Studio'ya kütüphanede yeni bir sürüm olarak gelir: "Pist 27 … · v2". Noktalar ve metinler Revise'daki gibi aynen taşınır. Eski sürüm kütüphanede kalır.
- Yeni proje Studio'nun gerçek proje klasörüne, MSIX yönlendirmesini aşan yolla (explorer üzerinden çalışan kopya) taşınır.

**Gelecek kokpitler:** Atelier'in talimatına (`ai-scene-generator/web/atelier_brief.md`) bu ad sözleşmesini anlatan kısa bir paragraf eklenir: hareket eden kısım, sabit plaka, yuva, skala, körük ve burç, ibreler, simgeler ve dönen kadran kartları. Böylece yeni üretilen kokpitler de aynı şekilde çıkar.

## Kokpitin tanınması

- Sahne yüklenince Studio şu adlı kök düğümleri arar:
  `Airframe`, `ParkingBrake`, `MasterSwitch`, `FuelSelector`, `Mixture`, `CarbHeat`, `IgnitionKey`, `FlapSwitch`, `TrimWheel`, `Yoke_Left`, `Throttle`, `Airspeed`.
- Ayrıca sahnenin yeni pişirmeden geldiği görülmeli: en az bir `…_needle<n>` çocuk düğümü ya da `_plate`, `_slot`, `_scale`, `_boot`, `_bushing` eklerinden biriyle biten bir kök düğüm bulunmalı.
- İkisi de tutarsa sahneye bir `cockpit` cihazı eklenir ve kart görünür. Cihaz yalnız bellekte durur, `project.json` değişmez.
- Biri bile tutmazsa kart çıkmaz. Pist 27 v1 bu yüzden kartsız kalır.
- Şu düğümler isteğe bağlıdır, varsa kullanılır: `Yoke_Right`, `Altimeter`, `VerticalSpeed`, `Heading`, `Attitude`, `TurnCoordinator`, `Tachometer`, `Emit…`, `…_needle<n>`, `…_symbol`, `…_card`.
- İbre düğümleri yoksa eğitim yine çalışır. Bu durumda ibreler donuk kalır; hız ve irtifa kartta yazı olarak görünür.
- Hangi düğüm uçağa ait: merkezi `Airframe`'in kutusunun içinde kalan kök düğümler. Kalanlar dünyadır: bu sahnede `Airfield` ve `HorizonHaze_far.001`. Bu kural hangarlı bir sahnede de doğru çalışır, çünkü hangar uçakla birlikte hareket etmez.

## Ek: Points düğmesi — taşındı

Bu bölüm 2026-12-13'te `2026-12-13-scene-screen-design.md` belgesinin "Points" bölümüne taşındı. Kokpit eğitimi ve sınavı için geçerli tek kural şu: ders boyunca işaretler Points'in durumundan bağımsız olarak gizlidir (bkz. "Başlayınca").

## Kod yapısı (öneri)

**Motor (repoda `ai-scene-generator/`):**
- `blender/bake.py`: yukarıdaki eklere göre ayrı bırakma.
- Bir Atelier işini Claude'suz yeniden pişirip Studio'ya yeni sürüm olarak çıkaran, elle çalıştırılan bir betik.
- Atelier talimatına ad sözleşmesi paragrafı.

**Core:**
- `EquipmentAction`'ın sonuna kokpit eylemleri eklenir; her adıma bir eylem.
- `EquipmentState`'e kokpit alanları eklenir. `EquipmentSession.Supports` ve `Apply`, `cockpit` türünü öğrenir.
- Kontrol listesi verisi: başlangıç durumu, adım sırası, kumanda adı ile eylem eşleşmesi, iki dilde kart metinleri.
- `EquipmentPracticeGuide.For`, `cockpit` için bir rehber döndürür. Rehber adımları izler ve hataları sayar. Sınav, aynı rehberin yardımları kapalı ve geçme kuralı açık hâlidir.
- Kalkış rotası saf bir fonksiyondur: saniyeden hız, irtifa, dikey hız, yunuslama, yatış, yön ve konum hesaplar. 55 kt kuralı ve 70 kt sınırı da burada.
- Kokpitin tanınması (adlar ve yeni pişirmenin izi) Unity'siz bir kuraldır.

**Runtime:**
- Kokpit bağlayıcısı:
  - düğümleri adlarından bulur;
  - kumandaları hareket ettirir, ibreleri ve kartları koyar ve sürer;
  - halkayı gösterir;
  - tıklamayı tanır. Küçük kumandalar için tolerans var: ışın ıskalarsa ışına en yakın kumanda seçilir.
- Uçuş:
  - uçak düğümünü kurar;
  - koşuyu ve rotayı oynatır, kamerayı taşır;
  - zemini, sisi ve uzak düzlemi ayarlar, sonra hepsini geri alır.
- Eğitim ekranı (`DesktopBootstrap`'in bir parçası, yatak eğitimi gibi):
  - başlangıç kartı, ders kartı ve sonuç kartı;
  - Training menüsündeki kokpit dersleri;
  - başlatma ve bitirme;
  - panellerin kapanıp açılması;
  - oturumun olaylarını dinlemek.
- Motor sesi.
- Settings'teki Language bölümü.

Sınıf ve dosya adları kurucuya kalır.

## Test ve doğrulama

**Core (dotnet):**
- adım sırası;
- yanlış kumanda ve daha önce yapılmış kumanda;
- erken ve geç çekiş;
- sınav: yardımlar kapalı, hata sayısı aynı, geçme kuralı (2 hata geçer, 3 hata kalır);
- iki dilde metinler: her adımın ve kartın Türkçe ve İngilizce metni var;
- tanınma: zorunlu adlar ve yeni pişirmenin izi; v1 gibi bir sahne tanınmaz;
- rota: 55 kt'a yaklaşık 10 sn'de ulaşılır, 60. saniyede yaklaşık 700 ft, yön 270'ten 180'e;
- sıfırlama.

**Unity EditMode (oyun modunda):** `SceneForgeTests` gibi, ilkel küplerle kurulmuş bir kokpitle şunlar denenir:
- Kart yalnız gerekli adlar ve yeni pişirmenin izi varken çıkar.
- Başlayalım kamerayı kabinin sol yarısına koyar.
- Her adımda sıradaki kumanda ekranın içindedir. Kumandalardan biri koltuğun altında, biri göz hizasının çok altında olsa da.
- Sıradaki kumandaya tıklamak adımı ilerletir.
- Yanlış kumanda hata sayar.
- Sınavda halka yok, kamera kendiliğinden dönmez, Piko gizli.
- Çekişten sonra uçak yükselir, kamera pilot gözünde kalır.
- Bitir her şeyi geri koyar: düğüm yerleri, uzak düzlem, sis ve paneller.
- Settings'te Language bölümü en üstte ve `pikoLanguage`'ı yazar.

**Motor:**
- Pişirme, ekli parçaları ayrı düğüm olarak bırakır, kalanları birleştirir. Bu, küçük bir Blender sahnesiyle denenir.
- Yeniden pişirilmiş Pist 27 GLB'sinde şunlar bulunur (`blender/verify_glb.py` ile):
  - `Airspeed`, `Altimeter`, `VerticalSpeed` ve `Tachometer` altında ibre düğümleri;
  - `Heading` ve `Attitude` altında `_card` düğümleri;
  - `FuelSelector_plate`, `FlapSwitch_scale`, `Yoke_Left_boot` ve `Throttle_bushing` kök düğüm olarak.
- Yeni sürümün noktaları ve metinleri eskisiyle aynıdır.
- Bugünkü motor testleri geçer.

**Points düğmesi:** testleri sahne ekranı belgesinde.

**Ekran turu:** gerçek Pist 27 v2 sahnesinde, 1440×900'de şu anların görüntüsü alınır:
- kart;
- 3. adım;
- kalkış koşusu;
- tırmanış;
- dönüş;
- sonuç kartı;
- sınavın bir adımı ve sınav sonucu.

**Kare hızı:** eğitim boyunca `--fps-log` ortalaması 16,7 ms'yi geçmez.

**Elle:** kullanıcı eğitimi ve sınavı baştan sona birer kez yapar.

## Benim kararlarım (onaylandı)

- Kart ve eğitim metinleri iki dilli; Settings'in Language ayarı seçer. Studio'nun İngilizce düğmeleri tam çeviri işine kadar değişmez.
- Kokpit soğuk başlar ve motoru çalıştırma adımı da listede. Böylece toplam 12 adım olur.
- Adımlar sırayla yapılır. Yanlış kumanda hareket etmez ve hata sayılır. Süre sınırı yok.
- Lövyeyi 55 kt'tan önce çekmek "henüz erken" uyarısı verir. Hız 70 kt'ta sabitlenir; lövye çekilmeden uçak kalkmaz.
- Uçuş rotası düz tırmanış ve 15° sola dönüş; 60 saniye, yaklaşık 700 ft.
- Eğitimde ve sınavda WASD kapalı. Etrafa bakmak sağ tuşla sürükleyerek serbest.
- Nokta işaretleri derste gizli; eğitimde sıradaki kumandada amber bir halka var.
- Kokpit tanınınca ibreler başlangıç değerine konur.
- Pişirmenin ayrı bıraktığı ekler: `_needle<n>`, `_symbol`, `_card` (çocuk düğüm); `_plate`, `_slot`, `_scale`, `_boot`, `_bushing` (kök düğüm).
- Heading ve Attitude'un yüzleri Pist 27'de `_card` adını alır ve döner.
- Yeniden pişirilmiş Pist 27 kütüphaneye yeni sürüm (v2) olarak gelir; eski sürüm silinmez.
- Kokpit adlarından ve yeni pişirmenin izinden tanınır, `project.json`'a yazılmaz.
- Piko'ya dokunulmaz; ipuçları kartta "Piko · …" satırı olarak görünür. Sınavda Piko gizlenir.
- Sınavda hata sayısı ancak sonuçta görünür; yanlış kumandada yalnız "Yanlış kumanda." yazar.
- Esc dersi bitirmez; ders yalnız kartın düğmeleriyle biter.
- Motor sesi kodda üretilir.
- Points ile ilgili kararlar sahne ekranı belgesine taşındı.

## Kurucuya bırakılanlar

- Kumandaların hareket miktarları ve eksenleri. Atelier'in pivotlarına bakarak belirlenir.
- Pilot gözünün tam yeri ve bakış yönü (`scene.py`'deki `EYE` bir başlangıç noktasıdır).
- İbre ölçeklerinin ayrıntısı (kadran çiziminden).
- Motor sesinin nasıl sentezleneceği; pervane diskinin pilot gözünden görünüp görünmediği.
- Zeminin rengi, sisin yoğunluğu, gökyüzü.
- İngilizce metinlerin yazımı.
- Sınıf ve dosya adları, Core ile Runtime ayrımı yukarıdaki öneriye uyduğu sürece.
