> [Ana sayfa](Home) / Yeniden oluşturma araştırması · Bulguların belge incelemesi: 29 Kasım 2026

## Araştırma sorusu

Bir telefon videosundan çıkarılan görüntüler, Workplace Studio'da kullanılabilecek bir ortam hazırlama sürecine nasıl katkı sağlayabilir? Çalışma bu soruyu üç ayrı aşamada inceler: LingBot-Map ile geometri/kamera tahmini, COLMAP ile kamera ve seyrek yapı kurtarma, sabit kameralarla Gaussian görüntüleme karşılaştırması.

Bu sayfa daha önce yürütülen deneyleri özetler. Yeni bir eğitim, inference veya benchmark bu wiki güncellemesinde çalıştırılmamıştır. Tam sunum, izinli görseller ve deney kayıtlarının kaynak haritası [paylaşılan araştırma dalındadır](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/research/monocular-3d-reconstruction).

## Yöntemlerin rolleri

**LingBot-Map**, sıralı görüntüler için öğrenilmiş bir 3D reconstruction yaklaşımıdır. Denenen yerel adaptör kamera parametrelerini, derinlik ve güven çıktısını, kare sırasını ve nominal zamanları saklamıştır. Nokta bulutu bu inference yolunda doğrudan dünya-nokta başlığından alınmamış; derinlikten geri izdüşüm, güven filtresi ve örnekleme ile oluşturulmuştur. Kullanılan kaynak sabittir; güncel upstream sürümün bütün yetenekleri bu deneye mal edilmez. [Sabit LingBot kaynağı](https://github.com/Robbyant/lingbot-map/tree/b9dd1b1de535e6d36e777fb42b8433c781bfd783).

**COLMAP**, örtüşen görüntülerden kamera ve seyrek sahne yapısını kurtaran geometrik karşılaştırma temelidir. SfM çıktısı, yoğun yüzey veya kullanılabilir eğitim varlığıyla aynı aşama değildir. Bu çalışmada kayıt başarısı en büyük tek bağlı modeldeki kamera sayısıyla ifade edilir. [Resmî iş akışı](https://colmap.github.io/tutorial.html).

**gsplat tabanlı ortak eğitici**, kamera kaynaklarının görüntü üretimine etkisini aynı koşullarda incelemek için kullanılmıştır. Burada A, LingBot kamera tahminlerini; B, COLMAP kameralarını kullanır. Her iki kol aynı rasterizer, çözünürlük, rastgele başlangıç ve eğitim adımlarına sahiptir. Bu yerel deney, resmî bir referans eğiticiyle ulaşılabilecek en yüksek kaliteyi ölçmez. [Sabit gsplat kaynağı](https://github.com/nerfstudio-project/gsplat/tree/937e29912570c372bed6747a5c9bf85fed877bae).

## Deney ortamı ve sabitler

- Windows 11; NVIDIA RTX 4060 Ti 16 GB; yaklaşık 16 GB sistem RAM'i.
- İzole Linux konteynerleri; yaklaşık 7,56 GiB konteyner bellek sınırı.
- Python 3.11, PyTorch 2.8.0+cu128, CUDA 12.8; pycolmap 3.13.0 ve CPU üzerinde SfM.
- LingBot kaynak commit'i: `b9dd1b1de535e6d36e777fb42b8433c781bfd783`.
- Model revision'ı: `e8984048a940fbdfa19909f8cc0c0ad834c1ee5a`.
- gsplat 1.5.3 commit'i: `937e29912570c372bed6747a5c9bf85fed877bae`.

LingBot için streaming, SDPA, bf16 aggregator, mmap yükleme ve CPU prediction offload kullanılmıştır. Girdi ön işleme boyutu 518×294; Gaussian karşılaştırmasının eğitim boyutu 768×432'dir. Güven çıktısı kalibre edilmiş olasılık, sahne koordinatları da fiziksel metre olarak yorumlanmaz.

## LingBot çalıştırma sonuçları

| Kayıt ve kare sayısı | Inference süresi (s) | Toplam süre (s) | PyTorch tepe ayrılmış bellek (GiB) | Derinlikten elde edilen nokta |
| --- | ---: | ---: | ---: | ---: |
| V1 · 32 | 9,38 | 84,93 | 8,646 | 487.259 |
| V1 · 128 | 36,10 | 158,77 | 8,688 | 1.938.221 |
| V2 · 128 | 38,32 | 213,86 | 8,688 | 1.947.065 |

Toplam süre yalnız inference süresi değildir. Bellek sütunu PyTorch allocator'ın reserved değeridir; tüm ekran kartı kullanımını ölçmez. Nokta sayısındaki artış, daha doğru yüzey veya daha doğru ölçek kanıtı değildir. İlk checkpoint yüklemesinde bellek hatası yaşanmış, mmap ile modelin iç yapısı değiştirilmeden çözülmüştür.

## Eşleştirilmiş Gaussian karşılaştırması

Her kolda 4.000 adım, seed 42 ve 20.000 rastgele başlangıç Gaussian kullanılmıştır. Kameralar eğitim sırasında optimize edilmemiştir. A ve B, aynı kayıt içindeki ortak kamera kümesi üzerinde karşılaştırılmıştır; B tek bir Sim3 dönüşümüyle A koordinatlarına alınmıştır.

| Kayıt / kol | Eğitim / ayrılan görünüm | PSNR (dB) | SSIM | Eğitim süresi (s) |
| --- | --- | ---: | ---: | ---: |
| V1 / A · LingBot kameraları | 33 / 5 | 15,60 | 0,581 | 41,05 |
| V1 / B · COLMAP kameraları | 33 / 5 | 18,18 | 0,690 | 39,91 |
| V2 / A · LingBot kameraları | 32 / 6 | 12,90 | 0,542 | 39,36 |
| V2 / B · COLMAP kameraları | 32 / 6 | 14,67 | 0,605 | 38,82 |

Bu sınırlı deneylerde COLMAP kameralarıyla görüntüleme ölçümleri daha yüksek çıkmıştır. Sonuç, tüm sahnelerde veya bütün eğitim tariflerinde genel bir yöntem üstünlüğü göstermez. Kamera tahmini, ayrılan görünümlerin RGB verisini görmüş olabilir: bu **kamera tahmini destekli görüntü ayırma** düzenidir; bütün işlemlerden bağımsız bir test kümesi değildir. V1 ve V2 farklı görüntü/kamera kümelerine sahiptir; videolar arası puan farkı geometri doğruluğu karşılaştırması olarak kullanılmaz.

## Daha sık örnekleme ve kamera kaydı

V2 kaydı yaklaşık 90,78 saniyedir. Önceki 128 kare korunarak aralara kare eklenmiş ve 364 karelik bir dizi hazırlanmıştır. Ayrıca her zaman aralığında daha keskin kare seçmeyi deneyen alternatif bir dizi incelenmiştir.

| Örnekleme ve eşleştirme | En büyük bağlı model | Kayıt oranı | İlgili aşama süresi (s) |
| --- | ---: | ---: | ---: |
| 128 kare · exhaustive ek aşaması | 38 / 128 | %29,7 | 59,61 |
| 364 kare · sequential | 127 / 364 | %34,9 | 91,13 |
| 364 kare · keskinlik seçimi + sequential | 115 / 364 | %31,6 | 98,29 |
| 364 kare · exhaustive ek aşaması | 235 / 364 | %64,6 | 441,49 |

Exhaustive süreleri önceki sequential aşamaya ektir. Yoğun dizide 91,13 + 441,49 = **532,62 saniye**, ayrıca **56,45 saniye hazırlama** süresi vardır. Önceki 128 kare akışı 26,54 + 59,61 = 86,16 saniyedir; hazırlama ve eşleştirme sürelerini aynı kapsamdaymış gibi karşılaştırmamak gerekir.

Aynı 128 görüntüyle yapılan kontrol karşılaştırmasında kayıtlı kamera sayısı 38'den 82'ye çıkmıştır. Buna rağmen 235 kameralı model kaydın ilk 15,25 saniyesini içermez ve kayıtlı görünümler arasında 10,61 saniyelik boşluk vardır. Bu model üzerinde yeni Gaussian eğitimi yapılmamıştır. Keskinlik seçimi varyantının exhaustive karşılığı da denenmemiştir.

## Projeye etkisi

Yerel inference ve çıktı alma uygulanabilir bulunmuştur; ancak eğitim ortamına geçiş için aşağıdaki hazırlıklar devam etmektedir:

1. Sahne bütünlüğü, eksik bölgeler ve olası çift yapıların incelenmesi.
2. Ölçülmüş referanslarla ölçek ve eksenlerin doğrulanması.
3. Gerekli mesh/doku veya uygun görüntüleyici yolunun seçilmesi.
4. Çarpışma ve gezinme geometrisinin hazırlanması.
5. Önemli ekipmanın ayrı, izinli ve davranışı tanımlanmış varlıklarla ele alınması.
6. Unity içe aktarımı, eğitmen akışı ve gerçek gözlük performansının ayrıca sınanması.

Nokta bulutu ve Gaussian PLY; mesh, collider, navmesh veya düzenlenebilir cihaz modeli değildir. Bu deneyler GLB dönüşümünü, Unity entegrasyonunu, stereo görüntülemeyi veya VR'de 90 Hz çalışmayı doğrulamamıştır. Fiziksel kamera ground truth'u ve ölçülmüş ölçek bulunmadığından iki yöntemin anlaşması bağımsız doğruluk ölçümü sayılamaz.

## Kanıt ve paylaşım sınırı

Bu sayfada yalnız özet ölçümler ve zaten paylaşılmış araştırma belgelerine bağlantılar kullanılır. Ham video, kareler, kamera pozları, model ağırlıkları, checkpoint'ler ve özel oda geometrisi wiki'ye yüklenmez. Paylaşılan dalda bulunan izinli görsellerin açıklamaları korunmalıdır: eğitim görünümü kesitleri, bağımsız test sonucu veya kontrollü önce/sonra kanıtı olarak yeniden etiketlenmez.

Temiz bir araştırma klonu özel girdileri ve tüm yerel deney ortamını içermediğinden bu deneyleri tek başına yeniden çalıştıramaz. Sürümler ve kayıt hash'leri izlenebilirlik sağlar; birebir yeniden üretilebilirliği garanti etmez.

## Kaynaklar ve devam okuması

- [Paylaşılan deney defteri](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/research/monocular-3d-reconstruction/research/monocular-3d-reconstruction/technical/EXPERIMENTS.md)
- [Yöntem ve karşılaştırma sınırları](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/research/monocular-3d-reconstruction/research/monocular-3d-reconstruction/technical/METHODS.md)
- [Sınırlamalar ve sonraki deney](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/research/monocular-3d-reconstruction/research/monocular-3d-reconstruction/technical/LIMITATIONS_AND_NEXT.md)
- [Kayıtların kaynak/hash haritası](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/research/monocular-3d-reconstruction/research/monocular-3d-reconstruction/data/evidence-sources.json)
- [Tekrar üretim gereksinimleri](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/research/monocular-3d-reconstruction/research/monocular-3d-reconstruction/technical/REPRODUCIBILITY.md)

Teknik çıkarım: Sabit bir arka planın görsel yeniden oluşturması ile ekipmanın etkileşimli eğitim modeli ayrı hazırlanabilir. Bu, bulgulardan türetilmiş bir mimari öneridir; tamamlanmış entegrasyon değildir.
