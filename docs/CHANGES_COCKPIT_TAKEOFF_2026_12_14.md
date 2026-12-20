# Workplace Studio: yeni arayüz ve Pist 27 kokpitinde kalkış eğitimi

Tarih: 14 Aralık 2026. Okul deposundaki dal: `release/workplace-studio-2026-12-14`
(yerel dal `feature/cockpit-takeoff`). Taban: `release/workplace-studio-2026-12-07`
(`9948e27`). Bu dal onun üzerine 97 commit ekler: yeni Studio arayüzü ve kokpit
eğitimi. `main` ile birleştirilmedi.

## Ekran görüntüleri

Görüntüler 1920×1080 pencereden alındı ve kırpılmadı. Hepsi Studio'nun kendi ekran
turundan (`desktop-tools/Run-HudTour.ps1`) geliyor.

**Studio ana ekranı:** sahne arkada canlı oynar; altta sahne şeridi var.

![Studio ana ekranı](assets/release-2026-12-14/01-studio-home.jpg)

**Pist 27 · v2, başlangıç kartı:** Start training eğitimi, Take exam düğmesi sınavı açar.

![Kokpitte başlangıç kartı](assets/release-2026-12-14/02-cockpit-start.jpg)

**Eğitim:** kontrol listesi, Piko'nun ipucu satırı ve sıradaki kumandanın halkası.

![Kalkış eğitimi, kontrol listesi](assets/release-2026-12-14/03-cockpit-training.jpg)

**Yeni kadranlar:** keskin ve rakamlı. Hız ibresi 55 knot'ta 50 ile 60 arasında.

![Studio'nun çizdiği kadranlar](assets/release-2026-12-14/04-cockpit-dials.jpg)

**Sınav ekranı:** aynı 12 adım, ipucusuz.

![Kalkış sınavı](assets/release-2026-12-14/05-cockpit-exam.jpg)

**Sınav sonucu:** süre, hata sayısı ve hatalı adımlar; Again ve Finish düğmeleri.

![Sınav sonucu](assets/release-2026-12-14/06-cockpit-exam-result.jpg)

## Neler yeni

- **Studio arayüzü:** yeni ana ekran, sahne kitaplığı, Create penceresi ve Settings.
  Settings'te dil artık en üstteki ayrı Language bölümünde. Sahne ekranı tüm pencereyi
  kaplar; noktalar, kartlar ve sahne listesi sahnenin üstünde açılır. Revise ve Rebuild
  mevcut bir sahneyi bir istekle ya da yeni fotoğraflarla yeniler.
- **Kokpitte kalkış eğitimi (Pist 27 · v2):** 12 adımlı kontrol listesi, İngilizce ve
  Türkçe. Her adımda Piko'nun kısa bir ipucu satırı var. Kumandalar tıklanınca hareket
  eder; ibreler ve panel ışıkları canlıdır. Kamera pilot koltuğuna oturur. Uçak pistte
  hızlanır, 55 knot'ta lövye çekilince kalkıp tırmanır. Ardından uçuş kartı, sonuç kartı ve
  Again/Finish düğmeleri gelir. Motor sesi ve pervane diski Studio'da üretilir.
- **Sınav:** aynı 12 adım ipucusuz yapılır. Hatalar sayılır ve sonuç kartında
  listelenir.
- **Kadranlar:** Studio tanıdığı her kokpitin kadran yüzlerini kendisi çizer. Yüzler
  keskin ve rakamlıdır; hız göstergesinde 55 knot, 50 ile 60 arasındaki çentikten
  okunur. Pist 27 · v2'nin model dosyası değişmedi.
- **Piko'ya dokunan değişiklikler:** dil seçimi Settings'in Piko bölümünden yeni
  Language bölümüne taşındı. Sınavda Piko gizlenir
  (`.cockpit-exam .piko { display: none; }`). Kokpit rehberi Piko'ya ipucu olayı
  göndermez; yatak rehberleri değişmedi.

## Kontroller

- Çekirdek testleri: 137 geçti, 0 kaldı. Unity testleri: 97 geçti, 0 kaldı.
- Windows build'i ve kokpit turu: 15 kadranın 15'i çizildi (249 ms). Ders boyunca
  ortalama kare süresi yaklaşık 7 ms (sınır 16,7 ms).
- Son genel inceleme (dalın tamamı): birleşmeye hazır, kritik ya da önemli bulgu yok.
  Açık kalan küçük işler: geç çekiş satırının gösterimi, dersin "Reduce motion"
  ayarına uyması, ders sırasındaki küçük bellek ayırmaları, çizilen dokuların CPU
  kopyası ve doku ortalaması önbelleğinin temizlenmesi.

## Denemek için

1. `desktop-tools/Build-Windows.ps1` ile build alın.
2. `Builds\WorkplaceStudio-Windows\WorkplaceStudio.exe` uygulamasını açın.
3. Pist 27 · v2 sahnesini açıp Start training (eğitim) ya da Take exam (sınav) düğmesine
   basın.

Kokpit dersi için Studio'nun tanıdığı bir kokpit sahnesi gerekir. Pist 27 · v2 yerel
Projects klasöründedir.
