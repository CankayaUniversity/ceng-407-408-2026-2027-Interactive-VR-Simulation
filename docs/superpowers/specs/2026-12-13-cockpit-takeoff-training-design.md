# Pist 27 · Kokpitte kalkış eğitimi — tasarım

2026-12-13 · Durum: taslak, kullanıcı onayı bekliyor

Sahne: "Pist 27: Kalkış Öncesi Kokpit" (`ai-pist-27-kalkis-oncesi-kokpit-atolye-f237c1`). Atelier, Gemini ile üretilmiş bir eğitim uçağı kokpiti fotoğrafından yaptı. İstek metni: `E:\Ders\Bitirme\kokpit-adaylari\istek.txt`.

Belgede bütün sahneler için küçük bir ek de var: nokta işaretlerini gizleyip gösteren **Points** düğmesi (bkz. "Ek: Points düğmesi"). Ek kokpitten bağımsızdır; plan onu ilk iş olarak yapabilir.

## Neden

Kullanıcının isteği: "Uçakta doğru işleri yapınca uçağı uçurabilelim." Modeller iyi ve gerçeğe yakın görünmeli.

Bugün sahnede yalnız bilgi noktaları var (11 alan, 19 nokta). Hiçbir şey hareket etmiyor, uçak kalkmıyor.

Bitirme sunumunda görmek istediğimiz an şu:
- öğrenci sahneyi açar ve sağdaki **Başlayalım** düğmesine basar;
- kalkış öncesi kontrol listesini gerçek kumandalara tıklayarak yapar;
- gazı verir, freni bırakır, 55 knot'ta lövyeyi çeker;
- uçak havalanır ve kısa bir uçuş izlenir.

## Hedefler

- Kokpit sahnesinde, 3B görüntünün sağında bir kart ve kartta **Başlayalım** düğmesi. Düğmeye basınca eğitim başlar.
- 12 adımlık kalkış öncesi kontrol listesi. Öğrenci adımları sırayla, kokpitteki kumandaya tıklayarak yapar.
- Her kumanda kendi yönünde hareket eder.
- Göstergelerin ibreleri o anki değeri gösterir. Motor çalışınca motor sesi duyulur.
- Son üç adımı öğrenci yapar: gaz tam, park freni bırak, 55 knot'ta lövyeyi çek. Ardından uçak kalkar, tırmanır ve yaklaşık 1 dakikalık hazır bir uçuş oynar (A seçeneği).
- Sonda bir sonuç kartı süreyi ve hataları gösterir. Kartta **Tekrar** ve **Bitir** düğmeleri var.
- Aynı kumanda adlarıyla yapılmış başka kokpit sahnelerinde de çalışır. Kokpit, Studio'da yeni bir cihaz türüdür (1. yol).
- Bütün sahnelerde nokta işaretleri bir düğmeyle gizlenip gösterilebilir. Bugün hep açıklar ve sahneyi kalabalıklaştırıyorlar.

## Hedef dışı

- Uçuş fiziği, öğrencinin uçağı serbestçe uçurması, iniş.
- Sınav modu (Exam ▾) ve eğitmenin adımları Editor'de değiştirmesi.
- Kokpit modelinin yeniden tasarlanması ya da Claude ile yeniden üretilmesi. Model yalnız yerelde yeniden pişirilir (bkz. "Model: ibreler ve sabit parçalar ayrı").
- Piko'nun kodu. Konuşma, ses ve portre aynı kalır.
- Bu adları taşımayan eski kokpit sahneleri: `ai-ucak-kokpiti-ai-463837` ve ekibin `b737-cockpit` ortamı. Bu sahnelerde kart çıkmaz.
- İngilizce metinler ve VR.

## Kaçınılacaklar

Bunlar olursa, çalışsa bile iş başarısız sayılır:

- Oyun gibi görünen bir arayüz: büyük oklar, yanıp sönen renkler, puan sayacı.
- Kokpiti kapatan bir kart. Göstergeler ve camdan dışarısı hep görünmeli.
- Uçuşta zeminin kenarı, boşluk ya da 200 m'de kesilen yer görünmesi.
- Takılma. Bugün Studio bir kareyi ortalama 7 ms'de çiziyor; eğitim boyunca ortalama 16,7 ms'yi (60 fps) geçmemeli.
- Başka sahnelerin değişmesi. Kart yalnız kokpit tanınan sahnede çıkar.

## Kısıtlar

- Kod yapısı bugünkü gibi kalır: kurallar `Desktop/Core`'da (dotnet testli), görüntü `Desktop/Runtime`'da (Unity).
- `EquipmentAction`'a yeni değerler yalnız sona eklenir.
- Sahne motorunun pişirme adımı (`ai3d/blender/bake.py`) değişir ve Pist 27 yerelde yeniden pişirilir; Claude çalışmaz. Bunun dışında her şey Studio sahneyi açınca kurulur. Studio `project.json`'a bir şey yazmaz.
- Kamera `DesktopNavigation`'dan gelir: near 0,02 m, far 200 m. Uçuş için far büyütülmeli; eğitim bitince eski değer geri gelir.
- Sahnede 47 kök düğüm var. Dünya iki düğüm: `Airfield` (2400 × 3000 m, merkezi z −897) ve `HorizonHaze_far.001`. Geri kalan her şey uçağa ait.
- Kumandalar küçük: 2–8 cm. Pilot gözünden 0,6–0,8 m uzakta.
- Göstergelerin ibreleri modelde var: `scene.py` onları ayrı nesneler olarak kuruyor (`<Gösterge>_needle<i>`). Ama bugünkü pişirme her kök grubun parçalarını tek bir ağa birleştiriyor, bu yüzden ibreler oynatılamıyor.
- Aynı nedenle bazı kumandalar sabit parçalarıyla tek parça. Bugünkü haliyle oynatılırlarsa şunlar olur:
  - yakıt seçici yazılı plakasıyla döner;
  - flap kolu yuvası ve skalasıyla kayar;
  - master şalteri plakasıyla devrilir;
  - lövye körüğüyle birlikte panelden ayrılır.
- Piko, Bartu'nun alanı. Piko koduna dokunulmaz; dokunmak gerekirse önce kullanıcı Bartu'ya haber verir.
- Commit'lerde Claude ortak yazar satırı olmaz. Push yapılmaz.

## Yaklaşımlar

1. **Kokpit, Studio'da yeni bir cihaz türü (`cockpit`).** Yatak, pompa ve oksijen eğitimlerinin ekipman sistemi kullanılır: durum, eylemler, alıştırma rehberi ve hata sayımı. Kumandalar sahnedeki adlarından bağlanır. **Seçilen yol (kullanıcı, 2026-12-12).** Nedeni: mevcut eğitimlerle aynı yapı, Core'da test edilebilir, başka kokpit sahnelerine taşınır.
2. **Sahneye özel betik.** En hızlısı ama Pist 27'ye bağlı ve testi zor. İkinci bir kokpitte baştan yazılır.
3. **Genel "hareketli parça" sistemi.** Eğitmen parçaları ve hareketlerini Editor'de tanımlar. En esnek ama en uzun yol, ve uçuşu yine çözmez.

Uçuş için **A seçeneği** seçildi (kullanıcı: "bu iyi"). Fizik yok. Son adımları öğrenci yapar, gerisi hazır bir rota.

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
  - Gizleme düğmesi üst çubukta durur, adı **Points**. H tuşu da aynı işi yapar.
  - Son seçim hatırlanır.
- Model (2026-12-13): pişirme adımı ibreleri ve sabit parçaları ayrı bıraksın; Pist 27 yerelde yeniden pişirilsin. Studio açılışta modeli kesmez, kusurlar da kabul edilmez.
- Görüş dışındaki kumandalar (2026-12-13): kamera her adımda sıradaki kumandaya kendisi bakar. Öğrenci istersen sağ tuşla sürükleyerek etrafa bakar.

## Eğitim akışı

### Başlamadan önce: kart

- **Ne zaman görünür:** üç koşulun hepsi tutunca:
  - Studio Preview modunda;
  - sahne yüklenmiş ve Watch build bitmiş;
  - sahnede kokpit tanınmış.
- Editor modunda kart görünmez.
- **Yeri:** 3B görüntünün sağ üst kısmı, Piko'nun üstü. Yatak eğitiminin kartıyla (`training-card`) aynı aile.
- **İçeriği:**
  - başlık "Kalkış eğitimi";
  - alt satır "12 adım · yaklaşık 4 dakika";
  - amber renkli **Başlayalım** düğmesi.

### Başlayınca

- Scene Explorer ve Inspector kapanır, Focus view gibi. Eğitim bitince eski hallerine döner.
- Kamera yaklaşık 1 saniyede pilot gözüne süzülür: sol koltuk, göz hizası. Panel ve pist birlikte görünür.
- Nokta işaretleri (numaralı halkalar) Points düğmesinin durumu ne olursa olsun gizlenir. Eğitim bitince kullanıcının Points seçimi geri gelir. Sıradaki kumandanın çevresinde ince, amber bir halka durur.
- **Kamera her adımda sıradaki kumandaya kendisi bakar.** Gerekirse yaklaşık 1 saniyede döner, böylece halka hep ekranda kalır. Bu en çok iki kumanda için gerekli, çünkü ikisi de pilot gözünden görünmüyor:
  - yakıt seçici: göz hizasının yaklaşık 71° altında, 44° sağında; sol koltuk bir kısmını örtüyor;
  - trim tekerleği: göz hizasının yaklaşık 57° altında, yarısı konsolun içinde.
- Son üç adımda (gaz, fren, lövye) kamera panel ve pisti birlikte gösterir.
- WASD kapalıdır, çünkü öğrenci oturuyor.
- Sağ tuş basılıyken sürüklemek etrafa baktırır; tuş bırakılınca imleç geri gelir. Eğitimde Esc ile fare bırakmaya gerek kalmaz. Kumandalara imleçle tıklanır.
- Toolbar'daki Training ▾ ve Exam ▾ düğmeleri eğitim boyunca kapalıdır.
- Kartta şunlar görünür:
  - ilerleme, örneğin "3/12";
  - 12 satırlık liste: ✓ biten, ▶ sıradaki, ○ bekleyen adım;
  - sıradaki adımın cümlesi, büyük harfle;
  - altında kısa bir ipucu satırı, "Piko · …" diye başlar;
  - hata sayısı;
  - **Eğitimden çık** düğmesi.

### Başlangıç durumu

Kokpit soğuk başlar:
- park freni bırakılmış;
- master şalteri kapalı;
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
| 2 | Master şalterini aç | `MasterSwitch` | İki yarı da devrilir. Panel ışıkları (`Emit…` düğümleri) yanar, cayro sesi başlar. |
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

- **Yanlış kumanda:** kumanda hareket etmez. Kart neye tıklandığını ve sıradaki adımı söyler, örneğin "Bu karbüratör ısıtma. Sıradaki: yakıt seçici." Hata sayısı bir artar.
- **Daha önce yapılmış bir kumanda:** hareket etmez, hata sayılmaz.
- **Erken çekiş (55 kt'tan önce):** kart "Henüz erken: 55 knot'u bekle." der. Hata sayısı bir artar.
- **Geç çekiş:**
  - 70 kt'u geçince kart "Şimdi çek!" der;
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
- Uçuş sırasında kart küçülür. Yalnız "Kalkış · 68 kt · 420 ft" gibi bir satır ve **Eğitimden çık** kalır.

### Sonuç

- Kart "Kalkış tamam" der. Altında üç şey var:
  - süre: Başlayalım'dan tekerleklerin yerden kesildiği ana kadar;
  - hata sayısı;
  - hataların hangi adımlarda olduğu.
- **Tekrar:** uçak piste, kumandalar başlangıç durumuna döner; eğitim 1. adımdan başlar.
- **Bitir:** aynı sıfırlama yapılır, ayrıca kamera Overview'a, paneller eski haline döner. Kart yine "Başlayalım" olur.
- **Eğitimden çık** her an Bitir gibi çalışır, ama sonuç kartı göstermez.

## Görünüm ve gerçekçilik

### Kumandaların hareketi

- Atelier her kumandayı ayrı bir düğüm yaptı ve pivotunu doğru koydu.
- Her kumanda ya kendi pivotunun çevresinde döner ya da kendi ekseninde kayar.
- Hareketler 0,3–0,6 saniye sürer ve yumuşak biter. Şalterlerde tık, kollarda sürtünme sesi duyulur.

### Göstergeler

Studio modelin kendi ibrelerini döndürür. Yeni ibre eklenmez. Yeniden pişirme sonrası ibreler ayrı düğümlerdir.
- `Airspeed`: bir ibre (hız);
- `Altimeter`: iki ibre (uzun yüzlük, kısa binlik);
- `VerticalSpeed`: bir ibre;
- `Tachometer`: bir ibre (devir);
- `TurnCoordinator`: uçak simgesi (`TurnCoordinator_symbol`) dönüşte yatar.
- `Heading` ve `Attitude`:
  - kadranları ayrı parça olarak çıkabiliyorsa Heading kartı yönle döner, Attitude ufku yatışla döner;
  - çıkamıyorsa ikisi bu sürümde donuk kalır.
- Diğer göstergeler (VOR1/2, ADF, Suction, Ammeter, FuelQty, Clock) donuk kalır.

Kokpit tanınınca ibreler başlangıç değerine konur: motor durmuş, uçak yerde. Bugün modelde rastgele açılarda duruyorlar.

### Motor

- Motor sesi rölantide derin, tam gazda yüksek bir uğultudur ve devre göre değişir. Ses kabin içinden duyulur gibidir.
- Sahnede ayrı bir pervane yok. Motor çalışırken burnun önüne yarı saydam, dönen bir pervane diski konur.

### Dünya

- Havaalanı (2,4 × 3 km) bir dakikalık uçuş için küçük. Eğitim başlayınca Studio altına büyük, düz bir zemin koyar (yaklaşık 40 × 40 km). Zeminin rengi havaalanının çimenine uyar.
- Kenarları gizleyen hafif bir sis eklenir. Sisin rengi ufuktaki pusla aynıdır.
- Kameranın uzak düzlemi eğitimde 200 m'den yaklaşık 15 km'ye çıkar; eğitim bitince 200 m'ye döner.
- Bugünkü açık gri gökyüzü yeterli.

### Ne hareket eder

- Uçuşta uçak hareket eder, dünya yerinde durur.
- Eğitim başlarken uçağa ait kök düğümler, çalışma sırasında kurulan tek bir uçak düğümünün altına alınır. Kamera da bu düğümün altında, pilot gözündedir.
- Eğitim bitince her düğüm eski yerine döner.

## Model: ibreler ve sabit parçalar ayrı

**Bugün:** `scene.py` parçaları ayrı nesneler olarak kuruyor:
- ibreler: `Airspeed_needle0`, `Altimeter_needle0`, `Altimeter_needle1` …;
- sabit parçalar: `FuelSelector_plate`, `MasterSwitch_plate`, `FlapSwitch_slot`, `FlapSwitch_scale`, `Yoke_Left_boot` …;
- gösterge simgeleri: `TurnCoordinator_symbol` ….

Pişirme (`ai3d/blender/bake.py`) her kök grubu tek ağa birleştirdiği için bu ayrım GLB'de kayboluyor.

**Değişiklik:** pişirme, adının sonu şu eklerden biri olan parçaları birleştirmeden bırakır:
- `_needle<n>` ve `_symbol`: grubun **çocuğu** olarak ayrı düğüm. Grupla birlikte taşınırlar ama kendi başlarına dönebilirler.
  - Pivot gösterge yüzünün merkezindedir.
  - Dönme ekseni yüzün normalidir.
- `_plate`, `_slot`, `_scale`, `_boot`: **ayrı kök düğüm**. Böylece kumanda hareket edince yerinde kalırlar.

Kalan parçalar bugünkü gibi birleşir. Kumandanın adı (örneğin `FlapSwitch`) yalnız hareket eden kısmı taşır: kol ve topuz.

**Pist 27'yi yeniden pişirme:**
- Atelier işinin klasöründeki `scene.blend` yeni pişirmeyle yerelde, yalnız Blender ile yeniden pişirilir: `ai3d/output/_atelier/f237c1cb559b/`. Claude çalışmaz.
- Sonuç Studio'ya kütüphanede yeni bir sürüm olarak gelir: "Pist 27 … · v2". Noktalar ve metinler Revise'daki gibi aynen taşınır. Eski sürüm kütüphanede kalır.
- Gerekirse bu sahnenin `scene.py`'sinde yalnız ad düzeltmesi yapılır. Model değişmez.

**Gelecek kokpitler:** Atelier'in talimatına bu ad sözleşmesini anlatan kısa bir paragraf eklenir: hareket eden kısım, sabit plaka ve skala, ibreler. Böylece yeni üretilen kokpitler de aynı şekilde çıkar.

## Kokpitin tanınması

- Sahne yüklenince Studio şu adlı kök düğümleri arar:
  `Airframe`, `ParkingBrake`, `MasterSwitch`, `FuelSelector`, `Mixture`, `CarbHeat`, `IgnitionKey`, `FlapSwitch`, `TrimWheel`, `Yoke_Left`, `Throttle`, `Airspeed`.
- Hepsi varsa sahneye bir `cockpit` cihazı eklenir ve kart görünür. Cihaz yalnız bellekte durur, `project.json` değişmez.
- Biri bile yoksa kart çıkmaz.
- Şu düğümler isteğe bağlıdır, varsa kullanılır: `Yoke_Right`, `Altimeter`, `VerticalSpeed`, `Heading`, `Attitude`, `TurnCoordinator`, `Tachometer`, `Emit…`, `…_needle<n>`, `…_symbol`.
- İbre düğümleri yoksa, yani sahne eski pişirmeden geliyorsa, eğitim yine çalışır. Bu durumda ibreler donuk kalır; hız ve irtifa kartta yazı olarak görünür.
- Hangi düğüm uçağa ait: merkezi `Airframe`'in kutusunun içinde kalan kök düğümler. Kalanlar dünyadır: bu sahnede `Airfield` ve `HorizonHaze_far.001`. Bu kural hangarlı bir sahnede de doğru çalışır, çünkü hangar uçakla birlikte hareket etmez.

## Ek: Points düğmesi (bütün sahneler)

- **Yeri:** sahne ekranının üst çubuğunda, Explorer · Inspector · Focus view grubunda, aynı görünümde bir aç/kapa düğmesi. Adı "Points".
  - Seçili olduğunda noktalar görünür.
  - İpucu metni: "Show or hide points (H)".
- **H tuşu** düğmeyle aynı işi yapar. Bir yazı alanı odaktayken çalışmaz: Explorer araması ve Piko sohbeti.
- **Kapalıyken:** yalnız numaralı nokta işaretleri gizlenir. Bunlar etkilenmez:
  - Scene Explorer listesi ve Inspector;
  - durum çubuğundaki "11 areas / 19 points" yazısı;
  - ekipman alıştırmasının vurgusu ve kokpitteki halka.
- **Listeden nokta seçmek** kapalıyken de çalışır: kamera noktaya gider, Inspector açılır, işaret görünmez.
- **Editor modunda** noktalar hep görünür, çünkü düzenlemek için gerekiyorlar. Düğme pasiftir; ipucu metni bunu söyler.
- **Hatırlama:** seçim Studio ayarlarına (`StudioSettings`) kaydedilir. İlk açılışta noktalar açıktır, bugünkü gibi. Kapatılınca sonraki sahnelerde ve Studio yeniden açıldığında da kapalı gelir. Settings penceresinde ayrı bir satır yok.
- Bugün nokta işaretleri ve ekipman alıştırmasının vurgusu aynı katmanda (`markerLayer`) çiziliyor. Gizleme bütün katmanı değil, yalnız nokta işaretlerini kapsar.

## Kod yapısı (öneri)

**Motor (`E:\Ders\Bitirme\ai3d`):**
- `blender/bake.py`: yukarıdaki eklere göre ayrı bırakma.
- Bir Atelier işini Claude'suz yeniden pişirip Studio'ya yeni sürüm olarak çıkaran bir yol. Ayrı bir motor komutu olabilir ya da elle çalıştırılan bir betik.
- Atelier talimatına ad sözleşmesi paragrafı.

**Core:**
- `EquipmentAction`'ın sonuna kokpit eylemleri eklenir; her adıma bir eylem.
- `EquipmentState`'e kokpit alanları eklenir. `EquipmentSession.Supports` ve `Apply`, `cockpit` türünü öğrenir.
- Kontrol listesi verisi: başlangıç durumu, adım sırası, kumanda adı ile eylem eşleşmesi, kart metinleri.
- `EquipmentPracticeGuide.For`, `cockpit` için bir rehber döndürür. Rehber adımları izler ve hataları sayar.
- Kalkış rotası saf bir fonksiyondur: saniyeden hız, irtifa, dikey hız, yunuslama, yatış, yön ve konum hesaplar. 55 kt kuralı ve 70 kt sınırı da burada.

**Runtime:**
- Kokpit bağlayıcısı:
  - düğümleri adlarından bulur;
  - kumandaları hareket ettirir, ibreleri koyar ve sürer;
  - halkayı gösterir;
  - tıklamayı tanır. Küçük kumandalar için tolerans var: ışın ıskalarsa ışına en yakın kumanda seçilir.
- Uçuş:
  - uçak düğümünü kurar;
  - koşuyu ve rotayı oynatır, kamerayı taşır;
  - zemini, sisi ve uzak düzlemi ayarlar, sonra hepsini geri alır.
- Eğitim ekranı (`DesktopBootstrap`'in bir parçası, yatak eğitimi gibi):
  - kart ve sonuç kartı;
  - başlatma ve bitirme;
  - panellerin kapanıp açılması;
  - oturumun olaylarını dinlemek.
- Motor sesi.

Sınıf ve dosya adları kurucuya kalır.

## Test ve doğrulama

**Core (dotnet):**
- adım sırası;
- yanlış kumanda ve daha önce yapılmış kumanda;
- erken ve geç çekiş;
- rota: 55 kt'a yaklaşık 10 sn'de ulaşılır, 60. saniyede yaklaşık 700 ft, yön 270'ten 180'e;
- sıfırlama.

**Unity EditMode (oyun modunda):** `SceneForgeTests` gibi, ilkel küplerle kurulmuş bir kokpitle şunlar denenir:
- Kart yalnız gerekli adlar varken çıkar.
- Başlayalım kamerayı kabinin sol yarısına koyar.
- Her adımda sıradaki kumanda ekranın içindedir. Kumandalardan biri koltuğun altında, biri göz hizasının çok altında olsa da.
- Sıradaki kumandaya tıklamak adımı ilerletir.
- Yanlış kumanda hata sayar.
- Çekişten sonra uçak yükselir, kamera pilot gözünde kalır.
- Bitir her şeyi geri koyar: düğüm yerleri, uzak düzlem, sis ve paneller.

**Motor:**
- Pişirme, ekli parçaları ayrı düğüm olarak bırakır, kalanları birleştirir. Bu, küçük bir Blender sahnesiyle denenir.
- Yeniden pişirilmiş Pist 27 GLB'sinde şunlar bulunur (`blender/verify_glb.py` ile):
  - `Airspeed`, `Altimeter`, `VerticalSpeed` ve `Tachometer` altında ibre düğümleri;
  - `FuelSelector_plate`, `FlapSwitch_scale` ve `Yoke_Left_boot` kök düğüm olarak.
- Yeni sürümün noktaları ve metinleri eskisiyle aynıdır.
- Bugünkü motor testleri geçer.

**Points düğmesi:**
- Core'da: ayar kaydedilir ve geri okunur; ilk değer açık.
- Unity'de:
  - düğme ve H tuşu işaretleri gizler ve gösterir;
  - Editor modunda işaretler görünür kalır;
  - seçim başka bir sahneye geçince korunur;
  - alıştırma vurgusu gizlenmez.

**Ekran turu:** gerçek Pist 27 sahnesinde, 1440×900'de şu anların görüntüsü alınır:
- kart;
- 3. adım;
- kalkış koşusu;
- tırmanış;
- dönüş;
- sonuç kartı.

**Kare hızı:** eğitim boyunca `--fps-log` ortalaması 16,7 ms'yi geçmez.

**Elle:** kullanıcı eğitimi baştan sona bir kez yapar.

## Benim kararlarım (itiraz edilebilir)

- Kart ve eğitim metinleri Türkçe, çünkü sahnenin içeriği de "Başlayalım" da Türkçe. Studio'nun İngilizce düğmeleri değişmez.
- Kokpit soğuk başlar ve motoru çalıştırma adımı da listede. Böylece toplam 12 adım olur.
- Adımlar sırayla yapılır. Yanlış kumanda hareket etmez ve hata sayılır. Süre sınırı yok.
- Lövyeyi 55 kt'tan önce çekmek "henüz erken" uyarısı verir. Hız 70 kt'ta sabitlenir; lövye çekilmeden uçak kalkmaz.
- Uçuş rotası düz tırmanış ve 15° sola dönüş; 60 saniye, yaklaşık 700 ft.
- Eğitimde WASD kapalı. Etrafa bakmak sağ tuşla sürükleyerek serbest.
- Nokta işaretleri eğitimde gizli; sıradaki kumandada amber bir halka var.
- Kokpit tanınınca ibreler başlangıç değerine konur.
- Pişirmenin ayrı bıraktığı ekler: `_needle<n>`, `_symbol` (çocuk düğüm); `_plate`, `_slot`, `_scale`, `_boot` (kök düğüm).
- Yeniden pişirilmiş Pist 27 kütüphaneye yeni sürüm (v2) olarak gelir; eski sürüm silinmez.
- Heading ve Attitude kadranları ayrılamazsa bu sürümde donuk kalırlar.
- Kokpit adlarından tanınır, `project.json`'a yazılmaz.
- Piko'ya dokunulmaz; ipuçları kartta "Piko · …" satırı olarak görünür.
- Points düğmesinin adı İngilizce, çünkü üst çubuğun bütün düğmeleri İngilizce.
- Points kapalıyken listeden seçilen noktanın işareti de görünmez.
- Editor modunda noktalar hep görünür ve Points düğmesi pasiftir.
- Points seçimi Settings penceresinde ayrı bir satır olarak görünmez.

## Kurucuya bırakılanlar

- Kumandaların hareket miktarları ve eksenleri. Atelier'in pivotlarına bakarak belirlenir.
- Pilot gözünün tam yeri ve bakış yönü.
- İbre ölçekleri: hangi açı hangi değere denk geliyor. Gösterge yüzlerinin baskısına bakarak belirlenir.
- Yeniden pişirmenin motor komutu mu yoksa betik mi olacağı.
- Motor sesinin nasıl üretileceği; pervane diskinin pilot gözünden görünüp görünmediği.
- Zeminin rengi, sisin yoğunluğu, gökyüzü.
- Sınıf ve dosya adları, Core ile Runtime ayrımı yukarıdaki öneriye uyduğu sürece.
