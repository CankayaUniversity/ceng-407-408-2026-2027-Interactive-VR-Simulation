> [Ana sayfa](Home) / Ürün vizyonu ve kapsamı · Belge incelemesi: 29 Kasım 2026

## Ürünün amacı

Workplace Studio, eğitmenin bir 3D ortamı eğitim materyaline dönüştürmesini ve öğrencinin bu ortam içinde yönlendirilmiş etkinlikleri deneyimlemesini amaçlar. Eğitmen; alanları, önemli ekipmanları, açıklamaları ve ileride görev koşullarını düzenler. Öğrenci aynı içeriği önce masaüstünde, proje kapsamında geliştirilecek VR arayüzüyle de gözlük üzerinden kullanabilir.

Ürün vizyonu, fotoğraf veya videodan ortam hazırlama, eğitmen düzenlemesi ve etkileşimli eğitimi birbirine bağlamaktır. Bu zincirin her aşaması ayrı doğrulanır: görsel açıdan tanınan bir oda, kendiliğinden doğru ölçekli, çarpışmaları hazırlanmış ve öğretim amacı tanımlanmış bir simülasyon değildir.

## Hangi ihtiyaca odaklanıyoruz?

Bir mekânı 3D olarak göstermek ile o mekânda neyin öğretileceğini tanımlamak farklı işlerdir. Hazır bir tarama ekipmanın konumunu gösterebilir; ancak ekipmanın eğitimdeki rolünü, doğru kullanıcı eylemini veya verilecek geri bildirimi açıklamaz. Her yeni ortam için baştan özel bir sahne ve kod yazılması da eğitmenin içerik bakımını zorlaştırır.

Projenin araştırdığı fırsat, ortam hazırlama ile öğretim içeriği arasında tekrar kullanılabilir bir bağ kurmaktır. Eğitmenin açıklamaları ve etkinlikleri modelden ayrı tutulur; böylece görsel ortam değişirken eğitim mantığının daha kontrollü yönetilmesi hedeflenir. Hazırlama süresinde azalma ve öğrenme katkısı henüz ölçülmüş sonuçlar değildir.

## Kullanıcılar ve kullanım bağlamı

- **Eğitmen / konu uzmanı:** Ortamı seçer, ilgili bölgeleri işaretler, içeriği kontrol eder ve öğrenci deneyimini önizler.
- **Öğrenci / yeni başlayan kullanıcı:** Ortamı keşfeder, ekipmanı tanır ve tanımlanmış simülasyon görevlerini gerçekleştirir.
- **Kurum / teknik sorumlu:** İçerik haklarını, dosya dağıtımını, uygun donanımı ve gelecekteki işlem konumunu yönetir.
- **Danışman ve proje değerlendiricileri:** Kapsamın tutarlılığını, teknik kanıtları ve değerlendirme yöntemini inceler.

İlk pilot hemşirelikte hasta odası oryantasyonudur. Hasta monitörü, infüzyon pompası, ayarlanabilir yatak ve hemşire çağrı ünitesi, mevcut literatür raporunda önerilen pilot örnekleridir. Bu liste, tüm cihazların güncel `main` sürümünde tamamlanmış olduğu iddiasını taşımaz. Cihaz başına kabul, ilgili kod/sürüm ve eğitmen incelemesiyle yapılacaktır.

## Hedef deneyim

1. Eğitmen, izinli bir hazır GLB seçer veya planlanan yeniden oluşturma akışı için fotoğraf/video hazırlar.
2. Ortam; ölçek, yüzey bütünlüğü, görünür içerik ve kullanım hakları açısından incelenir.
3. Eğitmen alanları ve bilgi noktalarını oluşturur; planlanan görev düzenleyicisinde beklenen eylem ve geri bildirimi tanımlar.
4. Öğrenci, hazırlanan içeriği masaüstünde veya gelecekteki VR sunumunda deneyimler.
5. Eğitmen, tamamlanma ve hata kayıtları üzerinden içeriği iyileştirir; bu kayıt aşaması henüz tam uygulanmış değildir.

Bu akış ürün hedefidir. Mevcut uygulamanın durumu aşağıda ayrıca belirtilmiştir.

## Başlangıç temeli ve bitirme projesi kapsamı

### Kaynak kodunda bulunan masaüstü temel

Unity uygulamasında yerel GLB açma, alan hiyerarşisi, bilgi noktaları, kayıtlı bakışlar, klavye/fare gezinmesi ve yerel proje kaydı bulunur. Model dosyası ve eğitim belgesi ayrı sorumluluklara sahiptir. Eski web editörü referans olarak korunur.

Bu durum, güncel kaynak dosyaları ve depodaki doğrulama belgeleri incelenerek tanımlanmıştır. Bu wiki çalışmasında Unity uygulaması yeniden derlenip cihaz üzerinde sınanmış değildir.

### İlk uçtan uca teslim hedefi

İzinli bir oda kaydından başlayan, gözden geçirilmiş bir ortam içeren, en az bir ayrı etkileşimli ekipmana ve eğitmen tarafından tanımlanan kısa bir etkinliğe ulaşan gösterim hedeflenir. Başarı yalnız yeniden oluşturma ekran görüntüsüyle değerlendirilmez; öğrenci akışı ve kaydetme/yeniden açma da gösterilir.

### İkinci dönem genişlemesi

Ortak eğitim eylemlerine bağlanan VR girdisi, gözlükte okunabilir arayüz, konforlu gezinme ve gerçek cihaz testi hedeflenir. Yerel ve izin verilmiş uzak AI işleme seçenekleri, seçilen yöntemin kaynak gereksinimlerine göre tamamlanacaktır. Kurum içi sunucu seçeneği uygulanabilirlik değerlendirmesine bağlıdır.

Piko'nun görsel varlığı ile bağlama uygun öğretici yardım ayrı teslimlerdir. Eğitmen tarafından yazılmış ipuçları temel alınabilir; üretken konuşma desteği için ayrı kapsam ve doğruluk değerlendirmesi gerekir.

## Başarıyı hangi kanıtlarla değerlendireceğiz?

| Hedef | Önerilen kabul kanıtı |
| --- | --- |
| Eğitmenin içerik oluşturabilmesi | Ortam açma → alan oluşturma → bilgi noktası ekleme → önizleme → kaydetme/yeniden açma senaryosunun gözlemlenmesi |
| İçeriğin korunması | Kaydetme/yeniden açmada kimlik, açıklama, bağlantı ve bakış verilerinin karşılaştırılması; bozuk dosyada mevcut verinin korunması |
| Yeniden oluşturmanın kullanılabilirliği | Kaynak kapsamı, eksik bölgeler, ölçek kontrolü, hazırlama süresi ve manuel düzeltmenin belgelenmesi |
| Öğrenci etkinliğinin izlenebilmesi | Tanımlı eylem/koşul/geri bildirim dizisinin doğru ve yanlış denemelerde gözlemlenmesi |
| İşlem konumunun anlaşılır olması | Yerel seçimde izinsiz dış aktarım olmaması; uzak seçimde hedefin ve gönderilecek verinin görünmesi |
| VR sunumunun çalışması | Seçilen gerçek gözlükte giriş, metin okunabilirliği, gezinme ve kare sürelerinin ölçülmesi |

Bunlar kabul planıdır. Kullanıcı sayısı, süre eşiği, performans bütçesi ve başarı yüzdesi henüz ekipçe kararlaştırılmış ölçümler gibi yazılmaz. Deney planı bu değerleri veri toplamadan önce sabitlemelidir.

## Kapsam dışında kalanlar

Proje; klinik yeterlilik sertifikası, tıbbi karar desteği veya üreticiye özel gerçek cihaz işletim yetkisi sağlamaz. Herhangi bir tek görüntüden eksiksiz oda çıkarma, tam otomatik cihaz davranışı üretme, her VR gözlüğünü destekleme ve yeni bir temel reconstruction algoritması geliştirme minimum teslimin parçası değildir. Çok kullanıcılı eşzamanlı düzenleme ve kurumsal üretim sistemi kurulumu mevcut tamamlanmış kapsam olarak sunulmaz.

## Varsayımlar, riskler ve öncelikler

Uygun görüntü örtüşmesi ve paralaks, izinli varlıklar, yeterli GPU belleği, eğitmen incelemesi ve VR test donanımı temel bağımlılıklardır. Eksik tarama veya yanlış ölçek, eğitimde önemli bir kontrolün görünmesini engelleyebilir. Görsel kalite ölçümleri bu eksikleri tek başına belirlemez.

Öncelik, veriyi koruyan masaüstü akışı ve sınırlı pilotun tamamlanmasıdır. Ardından reconstruction çıktısının hazırlanması ve görev modeli gelir; VR sunumu aynı içerik üzerinden ayrıca doğrulanır. Kaynak yetersizliğinde yerel işin sessizce uzak servise gönderilmesi yerine kullanıcıya açık bir seçim sunulması hedeflenir.

## Dayanaklar

[Mevcut literatür raporu](Literature-and-Technology-Review), [masaüstü mimarisi](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_ARCHITECTURE.md), [yerel yeniden oluşturma deneyleri](Reconstruction-Research) ve [gereksinimler](Requirements-and-Architecture). Öğrenme yararı ve kullanım kolaylığı için yeni bir kullanıcı çalışması bu belgede raporlanmaz.
