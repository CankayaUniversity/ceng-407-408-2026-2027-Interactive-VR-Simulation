> [Ana sayfa](Home) / Proje planı · 29 Kasım 2026

## Planlama yaklaşımı

Çalışma iki dönemlik bir bitirme projesi olarak ele alınır. İlk aşama masaüstü eğitim editörü ve sınırlı yeniden oluşturma deneyi, ikinci aşama seçilen entegrasyonların tamamlanması ve VR değerlendirmesidir. Aşağıdaki takvim **önerilen çalışma sırasıdır**; onaylı ders teslim tarihleri, atanmış GitHub milestone'ları veya yapılmış işler listesi değildir.

Kişi bazında sorumlu ve kesin bitiş tarihleri ekip tarafından belirlenmelidir. Altı ekip üyesinin bilgileri [ana sayfadadır](Home#proje-ekibi). Bu belge ekip adına rol atamaz ve tamamlanma yüzdesi üretmez.

## İş paketleri ve teslim ölçütleri

| Paket | Çıktı ve bağımlılık | Tamamlanma kanıtı | 29 Kasım durumu |
| --- | --- | --- | --- |
| WP1 · Kullanım senaryosu ve kapsam | Eğitmen/öğrenci akışı, pilot ekipman ve sınırlar | Danışman ve konu uzmanıyla gözden geçirilmiş kapsam | Literatür raporu ve wiki kapsamı mevcut; eğitmen kabulü ayrıca gerekli |
| WP2 · Masaüstü düzenleme temeli | Ortam, alan, bilgi noktası, gezinme, yerel kayıt | Oluşturma, önizleme, kaydetme ve yeniden açma; hata senaryoları | Kaynakta mevcut; bu wiki çalışmasında runtime yeniden sınanmadı |
| WP3 · Yeniden oluşturma araştırması | LingBot/COLMAP/gsplat deneyleri; WP1'in ortam ihtiyaçları | Sabit sürümler, ölçümler, karşılaştırma sınırları ve hata kayıtları | Ayrı deneylerde ölçümler ve paylaşılan araştırma dalı mevcut |
| WP4 · Ortam hazırlama ve aktarım | İncelenmiş geometri, dokular, ölçek ve metadata; WP3 | Hazırlanan çıktının Unity'de açılması, gezinme ve etkileşim kontrolü | Araştırma çıktısından uygulamaya uçtan uca aktarım doğrulanmadı |
| WP5 · Etkinlik ve ekipman davranışı | Kararlı cihaz kimliği, eylem, koşul, geri bildirim; WP1–2 | En az bir ekipmanla doğru/yanlış öğrenci denemesi | Tam eğitmen tarafından düzenlenebilir görev/değerlendirme akışı hedef |
| WP6 · AI iş akışı | Yerel ve açıkça seçilen uzak işleme; WP3–4 | İlerleme, iptal, hata ve çıktı doğrulama; aktarım sınırı testi | Uygulama içinde tamamlanmış değil |
| WP7 · VR sunumu | Ortak eylemler için XR adaptörü, mekânsal arayüz; WP2 ve WP5 | Seçilen gerçek cihazda giriş, okunabilirlik, konfor ve performans kaydı | Gözlük entegrasyonu ve cihaz doğrulaması bekliyor |
| WP8 · Değerlendirme ve teslim | Teknik senaryolar, eğitmen/öğrenci pilotu, rapor | Sürüm ve ortam bilgisiyle sonuçlar; kalan sınırların açıklanması | Planlama aşaması; yeni kullanıcı çalışması sonucu yok |

## İki dönemlik çalışma sırası

**Güz döneminin kalan bölümü:** Mevcut masaüstü akışını kararlı bir sürümle belgelemek; pilot görevleri netleştirmek; reconstruction ölçümlerini gözden geçirmek; eksik geometri ve manuel hazırlama ihtiyacını değerlendirmek. İlk entegrasyon denemesi WP4 ile tek bir onaylı örneğe daraltılır.

**Bahar döneminin başlangıcı:** Ortam paketinin uygulamaya aktarımını ve bir ekipmanın görev koşullarını tamamlamak. Yerel AI iş yönetimi ve izin verilmiş uzak işleme, seçilen modelin kaynak bütçesine göre uygulanır. Aynı dönemde VR giriş ve arayüz denemeleri başlatılabilir.

**Bahar döneminin değerlendirme bölümü:** Eğitmen akışı ile masaüstü/VR öğrenci akışını gerçek donanımda incelemek; ölçümleri toplamak; hataları düzeltmek; tekrar kurulabilir teslim ve sınırlar raporunu hazırlamak. Kesin tarihler akademik takvim ve danışman görüşmesiyle kayda alınır.

```mermaid
flowchart LR
  A[WP1: Pilot ve kapsam] --> B[WP2: Masaüstü temel]
  A --> C[WP3: Reconstruction araştırması]
  C --> D[WP4: Ortam hazırlama]
  B --> D
  B --> E[WP5: Etkinlik modeli]
  D --> F[WP6: AI iş akışı]
  E --> G[WP7: VR sunumu]
  D --> H[WP8: Değerlendirme]
  E --> H
  F --> H
  G --> H
```

Şema bağımlılıkları gösterir; süre veya ilerleme yüzdesi göstermez. VR'nin ilk teknik denemeleri erken yapılabilir, fakat eğitim kabulü ortak içerik ve görev modeline bağlıdır.

## Karar ve kabul kapıları

1. **Pilot kabulü:** Hangi ekipman, kullanıcı görevi ve açıklamanın gösterileceği belirlenir; konu uzmanı incelemesi kaydedilir.
2. **Reconstruction seçimi:** Süre ve bellek kadar kapsam, eksik yüzeyler, ölçek ve manuel hazırlama maliyeti değerlendirilir. Başarısız örnekler de korunur.
3. **İlk eğitim gösterimi:** Kaynak ortam → hazırlanmış varlık → eğitmen içeriği → öğrenci denemesi → yeniden açılabilen kayıt zinciri gösterilir.
4. **VR kabulü:** Masaüstü testleri gözlük testi yerine geçirilmez; gerçek cihaz ve kullanılan sürüm belirtilir.
5. **Nihai teslim:** Teknik testler ve kullanıcı gözlemleri ayrı raporlanır; yapılmayan senaryolar görünür bırakılır.

## Risklerin takibe dönüşmesi

- Kapsama veya geometri bozuksa önce çekim ve örnekleme incelenir; yalnız daha fazla frame veya daha yüksek PSNR ile kabul verilmez.
- GPU belleği yetersizse işin neden durduğu ve küçültülmüş girdinin etkisi kaydedilir; işlem politikası kendiliğinden değiştirilmez.
- VR donanımı gecikirse masaüstü değerlendirmesi ilerletilir; VR tamamlandı diye raporlanmaz.
- Eğitim içeriği incelemesi gecikirse teknik demo ile eğitim doğrulaması ayrı tutulur.
- Asset veya görüntü yayın izni yoksa yalnız izinli özetler ve mevcut araştırma bağlantıları paylaşılır.

## Ekip çalışma düzeni

Her iş için gereksinim kimliği, sorumlu, bağımlılık, kabul senaryosu ve kanıt bağlantısı içeren issue kullanılabilir. Kod değişiklikleri görev dalı ve PR üzerinden insan incelemesine sunulur. Kamera, kayıt ve veri sözleşmesi gibi ortak dosyalarda eşzamanlı işlerin kapsamı önceden belirlenir. Merge ve deployment ayrı yetkilendirilir.

İzleme bağlantıları: [Gereksinimler](Requirements-and-Architecture) · [Araştırma bulguları](Reconstruction-Research) · [Kaynak ve doğrulama haritası](Appendix).
