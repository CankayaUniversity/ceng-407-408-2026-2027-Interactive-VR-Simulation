# Wiki içerik paketi — insan incelemesi

Bu klasör canlı GitHub wiki için hazırlanmış Markdown kaynaklarını içerir. Henüz wiki'ye yayımlanmamıştır. Bu PR'ın merge edilmesi wiki'yi otomatik güncellemez.

## İnceleme sırası

1. [Ana sayfa ve altı kişilik ekip](Home.md)
2. [Ürün vizyonu ve kapsamı](Product-Vision-and-Scope.md)
3. [Proje planı](Project-Plan.md)
4. [Gereksinimler ve mimari](Requirements-and-Architecture.md)
5. [LingBot/COLMAP/Gaussian araştırması](Reconstruction-Research.md)
6. [Ekler ve kaynak haritası](Appendix.md)
7. [Korunan literatür raporu ve ek yönlendirme](Literature-and-Technology-Review.md)

Sayfaların kendi içindeki uzantısız bağlantılar GitHub wiki sayfa adlarıdır; yeni sayfalar canlı wiki'ye aktarılana kadar depo önizlemesinde bu bağlantılar açılmayabilir. İnceleme için yukarıdaki .md bağlantılarını kullanın. _Sidebar.md ve _Footer.md wiki gezinme dosyalarıdır.

## Değişiklik sınırı

Mevcut Home yenilenir; mevcut literatür raporuna yalnız 29 Kasım tarihli yönlendirme paragrafı eklenir. Akademik raporun geri kalanı ve altı ekip üyesinin bilgileri korunur. Yeni belgeler Türkçedir. Kişisel görev dağılımı, kesin akademik teslim tarihleri veya tamamlanma yüzdeleri atanmaz. Araştırmada denenen sonuçlar uygulama özelliklerinden ayrılır.

Uygulama/Unity kodu, modeller, özel medya, model ağırlıkları ve ham kamera verisi bu pakete dahil değildir.

## Kontrol kaydı — 29 Kasım 2026

- İncelenen main: 1b6cde3934e660685bb85df6ce767c9890f6da7b.
- Wiki başlangıcı: ab3156f8947c26e591947fd3adcb079878fd113d.
- 9 wiki Markdown dosyası; 36 yeni/yenilenen yerel sayfa bağlantısı; fenced block dengesi ve git diff --check başarılı.
- Özgün Workplace-Studio web checkout'unda npm run build ve npm run lint başarılı; Node testleri 38/38 başarılı. Build büyük chunk uyarısı sürüyor.
- Bu komutlar hedef Unity uygulamasının kabul testi değildir. Yeni Unity/VR/browser matrisi veya reconstruction deneyi çalıştırılmadı.

## Yayın kapısı

Proje talimatındaki görev dalı + PR + insan incelemesi nedeniyle canlı wiki değişikliği bekletilir. İçerik incelenip wiki yayını açıkça onaylandıktan sonra yalnız 9 wiki Markdown dosyası ayrı wiki deposuna aktarılır; bu README wiki sayfası değildir. Yayın öncesi uzak wiki HEAD karşılaştırılır, eşzamanlı ekip değişiklikleri korunur. Force push, otomatik merge ve deployment yapılmaz.
