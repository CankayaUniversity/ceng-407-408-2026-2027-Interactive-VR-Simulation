# ALIKED + LightGlue testi: laboratuvar videosunda SIFT ile karşılaştırma

27 Aralık 2026. Testi yapan: Alperen. Ölçümler 26 Aralık 2026'da alındı.

Bu test, ekibin laboratuvar sahnesi için yaptığı araç karşılaştırmasının bir parçasıdır. Soru şuydu: COLMAP'ta alışılmış SIFT eşleştirmesi yerine ALIKED + LightGlue kullanırsak daha çok video karesinin yeri bulunur mu ve ortaya çıkan 3B ortam daha iyi olur mu?

## Kısa cevap

- **ALIKED daha çok kare yerleştirdi.** 850 karede 517 (%61), SIFT'te 353 (%42).
- **Bedeli süre ve bellek.** 850 karede ALIKED 70 dakika, SIFT 10 dakika sürdü. Ekran kartı belleğindeki artış 3,2 GB'a karşı 1,4 GB oldu.
- **Görüntü benzerliğinde ALIKED ortalamada biraz önde**, ama her karede değil.
- **Hiçbir sonuç kullanılabilir bir oda vermedi.** Altı denemenin kamera yolları birbirini tutmuyor ve oda ölçüleri yanlış. Çok kare yerleştirmek, kareleri doğru yerleştirmek anlamına gelmedi.
- **Öneri:** Yöntem seçmeden önce odayı daha yavaş yeniden çekmek.

## Nasıl test edildi

| | |
|---|---|
| Video | `20261225_140125.mp4`, tavanın da göründüğü çekim: 1080×1920, 60 kare/sn, yaklaşık 200 saniye |
| Kareler | Projenin kendi kare seçicisiyle 400 ve 850 kare |
| Fotoğraflar | Ekipten Bartu ve Yusuf'un çektiği 25 oda fotoğrafı, yalnız iki ek denemede |
| Bilgisayar | GTX 1650 Ti 4 GB, 16 GB RAM, Windows 11 |
| Kamera yolu | COLMAP 4.2.1 (CUDA), `global_mapper` |
| 3B eğitim | Brush 0.3, 15.000 adım, en çok 1,2 milyon splat |

Video denemelerinde iki yöntem aynı kareleri ve aynı kare çiftlerini kullandı (850 karede 18.928, 400 karede 6.964 çift). Yöntemlerin ayarları ise tam eşit değildi:

| Ayar | ALIKED + LightGlue | SIFT |
|---|---|---|
| Nokta sınırı ayarı | 2048 | 6000 |
| Kare başına ortalama nokta (850 kare) | 1339 | 3186 |
| Ek eşleştirme turu (`guided_matching`) | kapalı | açık |

Bu yüzden sonuçlar "bu ayarlarla ALIKED" ile "bu ayarlarla SIFT" arasındaki farktır. Farkın ne kadarının yöntemden, ne kadarının ayardan geldiği ölçülmedi.

## Sonuçlar

### Yalnız video (ekip karşılaştırmasına giren sayılar)

| Deneme | Yerleşen kare | Oran | Süre | Ekran kartı belleğinde artış |
|---|---|---|---|---|
| ALIKED, 850 kare | **517** | %61 | 70 dk | 3,2 GB |
| SIFT, 850 kare | 353 | %42 | 10 dk | 1,4 GB |
| ALIKED, 400 kare | **139** | %35 | 28 dk | 3,1 GB |
| SIFT, 400 kare | 41 | %10 | 3 dk | 1,4 GB |

"Yerleşen kare", COLMAP'ın kurduğu en büyük parçadaki kare sayısıdır. Süre, nokta bulmadan kamera yolunun kurulmasına kadardır; 3B eğitim dahil değildir. Eğitim ve öncesindeki hazırlık her ortam için ayrıca 17-22 dakika sürdü.

Sürenin çoğu eşleştirmeye gitti: 850 karede ALIKED 51 dakika, SIFT 2 dakika. Kamera yolunu kurma adımında ise ALIKED daha hızlıydı: 3,8 dakikaya karşı 6,4 dakika.

### Video ve 25 fotoğraf (ek deneme)

| Deneme | Yerleşen kare | Yerleşen fotoğraf | Süre |
|---|---|---|---|
| ALIKED, 850 kare + fotoğraf | 656 (%77) | 25 / 25 | yaklaşık 93 dk |
| SIFT, 850 kare + fotoğraf | 373 (%44) | 10 / 25 | yaklaşık 11 dk |

Süreler, video denemesindeki nokta bulma ve eşleştirme ile fotoğraflar için eklenen adımların toplamıdır. Bu iki denemede bellek ölçülmedi.

### Görüntü benzerliği

Her ortam, gerçek karelerin kamera konumundan çizildi ve kareyle karşılaştırıldı (PSNR, dB; yüksek olan daha benzer).

| Ortam | Ortalama | En düşük - en yüksek | En iyi olduğu kare |
|---|---|---|---|
| ALIKED, 850 | **22,4** | 16,8 - 26,4 | 16 karenin 8'i |
| SIFT, 850 + fotoğraf | 21,0 | 15,0 - 28,2 | 5 |
| SIFT, 850 | 20,8 | 14,1 - 26,7 | 3 |
| ALIKED, 850 + fotoğraf | 18,9 | 13,0 - 24,7 | 1 |

Eşitlik nedeniyle bir kare iki ortama birden sayıldı. 400 karelik iki ortam, ortak oldukları başka 8 karede ölçüldü: ALIKED 20,0, SIFT 17,2; her biri 4 karede öndeydi. **Bu iki sayı üstteki tabloyla karşılaştırılamaz**, çünkü kareler farklı.

En çok kareyi yerleştiren deneme (ALIKED + fotoğraf) aynı zamanda gerçeğe en az benzeyen ortamı verdi.

![850 karelik dört ortamın dört gerçek kareyle karşılaştırması](img/aliked-sift-850.jpg)

*Soldan sağa: gerçek kare, ALIKED 850, SIFT 850, ALIKED 850 + fotoğraf, SIFT 850 + fotoğraf. Satırlar elle seçildi; üçüncü satırdaki cihazda SIFT daha net.*

İlk satır, puanın yanıltabildiğini de gösteriyor: ALIKED 850 bu karede en yüksek puanı aldı (22,8), çünkü duvarın parlaklığını tutturdu. Oysa askıdaki kabloları yanlış yere çizdi; SIFT 850 kabloları doğru gösterdiği hâlde 15,5 aldı.

![400 karelik iki ortamın üç gerçek kareyle karşılaştırması](img/aliked-sift-400.jpg)

*Soldan sağa: gerçek kare, ALIKED 400, SIFT 400.*

## Neden ortamlar kullanılabilir değil

Aynı video karelerinin bulunan konumları denemeler arasında karşılaştırıldı. Dört 850 karelik denemede, ikili karşılaştırmalarda **ortak kameraların yalnız %37-70'i uyuştu**. ALIKED 850 ile SIFT 850 arasında bu oran %42.

Ölçek de tutmuyor. Kameranın yürüdüğü alan ALIKED 850'de yaklaşık 1,8 × 1,5 m, SIFT 850'de 11,2 × 15,8 m çıktı; oysa ikisi de aynı yürüyüş.

En olası neden çekimin hızı: telefon hızlı döndüğünde art arda gelen kareler çok az ortak ayrıntı gösteriyor. Bu bir tahmindir; yavaş bir çekimle sınanmadı.

Dryrun'da açılan ilk sürümlerde kullanıcı hareket edemedi. İncelemede, ortamların çoğunda başlangıç noktasının çevresinde yürünebilir alan bulunmadığı görüldü. Serbest uçuşla açılan düzeltilmiş sürümler hazırlandı, ama rapor yazılırken Dryrun'da henüz denenmemişti.

## Bu sonuçların sınırları

- Tek video ve tek bilgisayar; her deneme bir kez çalıştırıldı.
- Yöntemlerin nokta sınırı ve ek eşleştirme ayarı farklıydı.
- Benzerlik, eğitimde de kullanılan karelerde ölçüldü. Yeni bir açıdan görüntünün nasıl olacağını göstermez.
- Benzerlik yalnız bütün ortamlarda yerleşmiş karelerde ölçüldü. Her ortam kendi ışık düzeltmesinden geçmiş kareyle karşılaştırıldığı için küçük farklara fazla anlam yüklenmemeli.
- Bellek, kartın toplam kullanımından saniyede bir okundu; başka programların kullanımı da etkileyebilir.
- Bu sayılar, aynı video ve kareler kullanılmadıkça ekipteki diğer araçların sonuçlarıyla doğrudan karşılaştırılamaz.

## Öneriler

1. Odayı daha yavaş yeniden çekmek. Dönüşleri ağır yapmak ve her duvarı en az iki yerden göstermek.
2. Ekipteki herkesin aynı videoyu, aynı kareleri ve aynı ekran görüntüsü açısını kullanması.
3. Yeni çekimde önce SIFT ile 10 dakikalık bir deneme yapmak, kamera yolu koparsa ALIKED + LightGlue'ya geçmek.
4. ALIKED ile SIFT'i kesin karşılaştırmak gerekirse, ikisini de nokta sayısı ve ek eşleştirme ayarı eşitken çalıştırmak.

## Depoda olmayanlar

Video, kareler, fotoğraflar, COLMAP veritabanları, altı ortam ve ölçüm betikleri depoya konmadı; Alperen'in bilgisayarında duruyor. Bu rapordaki görsellerde kişi yoktur.
