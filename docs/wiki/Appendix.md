> [Ana sayfa](Home) / Ekler ve kaynak haritası · 29 Kasım 2026

## Terimler

| Terim | Bu projede kullanımı |
| --- | --- |
| Alan / zone | Eğitim içeriğini gruplamak ve kayıtlı bakışa gitmek için kullanılan hiyerarşik bölge |
| Bilgi noktası / hotspot | Bir yüzey konumuyla ilişkilendirilen başlık ve açıklama |
| GLB | glTF sahne/veri içeriğinin ikili dosya kabı; eğitim görevi veya değerlendirme mantığını kendiliğinden tanımlamaz |
| Reconstruction | Görüntülerden sahne/kamera/geometri veya görüntüleme temsili elde etme süreci |
| SfM | Örtüşen görüntülerden kamera ve seyrek 3D yapı kestirimi |
| Gaussian Splatting | Sahnenin Gaussian tabanlı görüntüleme temsili; polygon mesh ile aynı çıktı değildir |
| PSNR / SSIM | Görüntü karşılaştırma ölçümleri; fiziksel ölçek ve klinik doğruluk ölçümü değildir |
| Bağlı model | Aynı reconstruction bileşeninde kayıtlı kameralar; ayrı bileşenlerin toplamı değildir |
| Yerel işleme | Seçilen bilgisayarda hesaplama; bağımlılıklar ve gerçek ağ davranışı ayrıca incelenir |
| Uzak işleme | Açıkça seçilmiş kurum sunucusu veya internet hizmetinde hesaplama |
| Piko | Projedeki görsel yardımcı; animasyon/portre bulunması üretken AI desteği anlamına gelmez |

## Belge ve kaynak haritası

- **Ürün amacı ve ekip:** [Product Vision and Scope](Product-Vision-and-Scope), [Home](Home), mevcut [Literature and Technology Review](Literature-and-Technology-Review).
- **Güncel uygulama:** [Depo README](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/README.md), [masaüstü mimarisi](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_ARCHITECTURE.md), [kaynak kodu](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/main/Assets/_Project/Desktop).
- **Önceki çalışma doğrulamaları:** [14 Kasım masaüstü doğrulaması](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_VALIDATION_2026_11_14.md). Bu kayıt yeni çalıştırılmış test gibi sunulmaz.
- **Deney verisi:** [Araştırma dalı](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/research/monocular-3d-reconstruction), wiki [Reconstruction Research](Reconstruction-Research).
- **Gelecek teslimler:** [Project Plan](Project-Plan) ve [Requirements and Architecture](Requirements-and-Architecture). Tarihler ve kabul eşikleri ekip kararı bekleyen yerlerde açık bırakılmıştır.

## 29 Kasım 2026 incelemesinin kapsamı

Hedef deponun kamuya açık `main` kaynakları, mevcut wiki ve araştırma dalındaki belgeler incelendi. `TrainingData.cs`, `ProjectStore.cs`, `LocalSceneLoader.cs` ve `DesktopNavigationTests.cs` gerçek kod üzerinden kontrol edildi. Araştırma özeti yayımlanmış deney defteriyle ve yerel metrik kayıtlarıyla karşılaştırıldı.

Bu inceleme Unity derlemesi, yeni browser/VR kabul testi, yeni reconstruction deneyi veya kullanıcı araştırması içermez. Önceki rapordaki test sayıları bugün yeniden çalıştırılmış gibi yazılmamıştır. Wiki düzenlemesi uygulamanın çalışma durumunu değiştirmez.

## Belge geçmişi ve güncelleme ilkesi

15 Kasım tarihli literatür raporu tarihsel bir incelemedir. O rapordaki “henüz benchmark yapılmadı” benzeri ifadeler kendi tarihine aittir; sonradan yapılan deneyler ayrı araştırma sayfasında anlatılır. Yeni bağlantı bu ayrımı görünür kılar, raporun eski bulgularını geriye dönük değiştirmez.

Mevcut kaynakta görülen özellikler ile literatürde önerilen hedefler çeliştiğinde tarih ve sürüm belirtilir. Örneğin literatürdeki pilot cihaz örnekleri bütün cihazların güncel `main` sürümünde tamamlandığının kanıtı değildir.

Yeni sonuç eklenirken kullanılan sürüm, girdi kapsamı, donanım, ölçüm yöntemi, hata ve sınırlar birlikte kaydedilir. Kaynak dalı taşınırsa bağlantılar güncellenir; yayınlanmamış dosyalar erişilebilir kanıt gibi gösterilmez. Görsel eklenmeden önce dosyanın kendisine ait paylaşım kapsamı kontrol edilir.
