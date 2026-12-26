# GitHub araştırması: videodan oda ve fotoğraftan sahne için yeni araçlar

25 Aralık 2026. COLMAP ve MapAnything benzeri açık kaynak projeler tarandı. Hiçbir araç indirilmedi, kurulmadı veya çalıştırılmadı. Bilgiler projelerin kendi sayfasından, kodundan ve makalesinden okundu. Aşağıdaki sayılar, aksi yazmadıkça, **projeyi yapanların kendi ölçümü**; bizim videomuzla ölçülmüş bir sayı yok. Önceki not: `gaussian-research-2026-12-20.md`.

Bizim bilgisayar: RTX 3060 Laptop 6 GB, 16 GB RAM, Windows 11.
Bugünkü yol: 400 kare, COLMAP 4.2.1 (SIFT, 327 sn), ışık eşitleme (80 sn), Brush 0.3.0 (601 sn, en uzun 12,5 dk), kendi temizleyicimiz, Unity.

## Kısa cevap

Evet, kullanabileceğimiz yeni şeyler var. Yöntemi değiştirmek gerekmiyor; dört parçası daha iyisiyle değişebilir.

| Zayıf noktamız | Aday | Beklenen kazanç | Engel |
|---|---|---|---|
| Eğitim uzun sürüyor | PERF-GS | 10 dakika yerine 2,5-3,5 dakika | Brush ile yan yana ölçümü yok |
| Kamera yolu düz duvarda kopuyor | LoopMap (hazır Windows işçisiyle) | Kopan yerde de yol bulması | Meta'nın onayı gerekiyor, ticari kullanım yasak |
| Kamera yolu düz duvarda kopuyor | Bizdeki COLMAP'ın yapay zekâ eşleyicileri | Yeni program kurmadan daha sağlam eşleşme | Bizim sürümde ekran kartını kullanmıyor, yavaş |
| Düz duvar bulanık, havada leke var | OOOBrush | Derinlik tahminiyle daha düz duvar | Kazanç sayısı yayımlanmamış |
| Yürünen alan küçük | splat-transform | Alanı hazır araçla çıkarma | Bizimkinden iyi olacağı belli değil |

## 1. Kamera yolu

### LoopMap: https://github.com/facebookresearch/loopmap
- 4 Aralık 2026'da çıktı (Meta). Yazarların testinde ortalamada COLMAP'ı geçen ilk "tek seferde tahmin" modeli.
- Kapalı mekân testinde (Neural RGB-D, sentetik odalar) kamera doğruluğu AUC@5: LoopMap 94,3, COLMAP 64,6, MapAnything 40,2. Gerçek odalarda (7-Scenes) fark küçük: 66,7'ye 61,2 (https://arxiv.org/abs/2612.10865).
- **Ama splat kalitesi hâlâ COLMAP kamerasıyla biraz daha iyi**: Mip-NeRF 360'ta 28,68 dB'ye 28,40 dB. Yani COLMAP'ın yerine değil, COLMAP'ın koptuğu videoda yedek olarak anlamlı.
- **6 GB karta sığma ihtimali yüksek.** `Draftmode25/FeedForward-for-LichtFeld-Studio` (https://github.com/Draftmode25/FeedForward-for-LichtFeld-Studio, GPL-3.0) LoopMap'i Windows'ta çalıştırıyor ve COLMAP biçiminde kaydediyor. Ölçümü: 72 kare 2,65 GiB ve 45 sn, 120 kare 3,31 GiB ve 29-37 sn. Bu ölçüm 16 GB'lık bir kartta yapıldı; 6 GB'lık kartta denenmiş değil. Bu işçi LichtFeld programı olmadan da çalışıyor.
- Lisans: FAIR Noncommercial Research. Modelin **çıktısı da** yalnız ticari olmayan araştırmada kullanılabilir. Model dosyası için Hugging Face'te başvuru ve elle onay gerekiyor; bazı kişiler reddedildiğini yazmış.

### Bizdeki COLMAP'ın yeni eşleyicileri: https://github.com/colmap/colmap
- `workspace\tools\colmap` içindeki 4.2.1 sürümünde ALIKED, LoMa ve LightGlue zaten var. Yalnız model dosyaları inecek. Hiç denemedik.
- GLUEMAP makalesinin SMERF testinde (kapalı mekân, bol örtüşme) AUC@5: SIFT 19,2, ALIKED + LightGlue 46,8 (https://arxiv.org/abs/2605.26103). Karışık iç ve dış mekân testi ETH3D'de ise ikisi hemen hemen aynı: 66,7'ye 67,4.
- Bizim sürüm ekran kartını kullanmıyor. COLMAP'ın hata kayıtlarında çift başına 4-8 saniye ve iş parçacığı başına 2-11 GB bellek yazıyor (colmap/colmap konu 5055, PR 5434). 16 GB RAM'de bütün videoya değil, yalnız kopan bölüme uygulanabilir.

### FlexGlue: https://github.com/cvg/FlexGlue
- Dokusuz yüzeyde sağlam eşleştirici, birbirine benzeyen kareleri de ayırıyor. MIT; model ağırlığında DINOv3 lisansı var. COLMAP 4.3 ile gelecek, 4.3 henüz çıkmadı. "Ekran kartı şiddetle önerilir" deniyor.

### VidMap: https://github.com/cvg/vidmap
- **Fikir olarak derdimize en uygun proje.** COLMAP'ı yapan ekipten, yalnız video için. Makaledeki örneklerden biri düz duvarın önünden geçen kamera.
- Telefon videosunda (LaMAR), 10 metrelik bölümlerde konum doğruluğu (AUC): GLOMAP + LightGlue 76,4, VidMap 91,9 (https://arxiv.org/abs/2607.27194). Apache-2.0.
- Yalnız Linux'ta denenmiş, COLMAP'ı kaynaktan derlemek ve yaklaşık 9 GB model indirmek gerekiyor. Ekran kartı belleği yazmıyor. Windows sürümü çıkarsa ilk bakılacak proje.

### Diğerleri
- `colmap/gluemap` (https://github.com/colmap/gluemap): yapay zekâ yolu buluyor, klasik yöntem düzeltiyor. Çok iyi sonuçlar, ama yazarlar 24 GB'lık karttan söz ediyor.
- `ooolabdev/ooosplat-colmap` (https://github.com/ooolabdev/ooosplat-colmap): aynı COLMAP 4.2.1'in ekran kartı kullanan hazır Windows sürümü. 327 saniyelik adımı kısaltabilir; denenmedi.
- COLMAP'ın eski, adım adım çalışan eşleyicisi (`mapper`): makalelerde kapalı mekânda iyi görünüyor, ama 20 Aralık'ta kendi videomuzda denedik; daha yavaş ve daha kötüydü. Tekrar denemeye gerek yok.

## 2. Eğitim (Brush'ın yaptığı iş)

### PERF-GS: https://github.com/electronicarts/perf-gs
- Electronic Arts, BSD-3, 1.0 sürümü 25 Kasım 2026. Windows 11'de denenmiş, CUDA istemiyor, Python 3.12 yeterli (bu bilgisayarda var). İnecek paket: slangpy 78 MB ve kodun kendisi; projenin tamamı resimleriyle 175 MB, kod kısmı 2 MB'ın altında.
- **6 GB'lık dizüstü kartta (RTX 4050) ölçülmüş.** Gerçek bir odada (Mip-NeRF 360 "room", 1557×1038, yaklaşık 1,65 milyon splat):
  - Balanced: 148 sn, 31,9 dB, 2,9 GiB.
  - Quality: 204 sn, 32,4 dB, 4,8 GiB.
- Bizdeki Brush: 601 sn, 1440 piksel, 1,2 milyon splat. Sahne ve kart farklı, bu yüzden kesin karşılaştırma değil.
- COLMAP klasörünü doğrudan okuyor, PLY yazıyor. `--ppisp` seçeneği kareler arası ışık farkını eğitim sırasında düzeltiyor; bizim ayrı ışık adımımızın yerini alabilir.
- Eksikleri: düz duvar için derinlik desteği yok. Açık bir soru da var (konu 20): Inria'nın ticari kullanımı yasaklayan lisansı bu koda uzanıyor mu?

### OOOBrush: https://github.com/ooolabdev/OOOBrush
- Kullandığımız Brush'ın geliştirilmiş kopyası, Apache-2.0, hazır Windows dosyası (117 MB). MoGe-2 modelinden gelen derinlik ve yüzey yönüyle düz duvarı düzeltmeyi ve havadaki lekeleri azaltmayı hedefliyor.
- Brush'ın yerine en az değişiklikle girecek seçenek. Kaliteyi ne kadar artırdığına dair sayı yayımlamamışlar.

### Spirula Studio: https://github.com/harry7557558/spirula-studio
- Videodan bitmiş odaya tek program: kamera yolu, ışık düzeltme, derinlik desteği, temizlik. Windows için hazır (89 MB), Türkçe arayüzü var, GPL-3.0. Ayrı program olarak çağırmak gerekir. Bizim zinciri tümden değiştireceği için ilk seçenek değil, karşılaştırma için iyi.

### Aynı işi yapan bir ürün var
- `ooolabdev/ooosplat` (https://github.com/ooolabdev/ooosplat, Apache-2.0, yaklaşık 3.000 yıldız) bizimle aynı zinciri kullanıyor: COLMAP 4.2.1 ve Brush. Final raporunda benzer çalışma olarak anılabilir. Farkımız: biz odayı içinde yürünen bir eğitime çeviriyoruz.

## 3. Yürünen alan ve temizlik

- **splat-transform** (https://github.com/playcanvas/splat-transform, MIT, Node.js, 54 MB): havadaki lekeleri siler, odanın boşluğunu bir başlangıç noktasından doldurarak bulur ve çarpışma ağı üretir. Bizim `voxel_collider` adımımızın hazır karşılığı. `--decimate` splat sayısını da azaltır; gözlük için gerekecek.
  Bizimki 21 Aralık'ta düzeltildi (Hasan'ın odası 1,8 m², telefonun geçtiği yerin %94'ü yürünebilir zemine en çok 35 cm uzakta). Bu yüzden önce aynı odada ikisi yan yana ölçülmeli.
- **splat-repair** (https://github.com/NicolasDrum/splat-repair, Apache-2.0, Windows): splat için onarım fırçası. Düz duvardaki deliği işlemcide 0,3-1,5 saniyede kapatıyor. Elle kullanılan bir program; gösterilecek odayı güzelleştirmek için uygun. Kasım 2026'da çıktı, tek kişinin işi.
- **SuperSplat** (https://github.com/playcanvas/supersplat, MIT): tarayıcıda çalışan splat düzenleyici. Kurulum istemiyor. Lekeleri elle silmek için en kolay yol.

## 4. Bahar dönemi: VR gözlük

- **Bilinmesi gereken sınır:** Quest 3 tek başına yaklaşık 200.000 splat kaldırıyor, bizim odalar 1,2 milyona kadar çıkıyor. SplatXR makalesinde kapalı mekânın en yoğun noktasında 50.000 splat ile 58, 100.000 ile 46, 200.000 ile 36 kare/sn ölçülmüş (https://arxiv.org/abs/2610.26338). Bilgisayara bağlı gözlükte işi bizim ekran kartı yapar.
- **UnitySplats** (https://github.com/arloopa/UnitySplats, MIT): Unity 6, Quest 3'te denenmiş, PLY okuyor.
- **SplatXR** (https://github.com/splatxr/splatxr, MIT): Quest 3 için; oda için çarpışma ağı da üretiyor.
- **universal-gaussian-splatting-unity** (https://github.com/moholo-ai/universal-gaussian-splatting-unity, MIT): kendi sahnesinde Quest 3'te 210.000 splat ile 72 kare/sn. 18 Aralık'ta çıktı, 6 yıldız, henüz çok yeni.
- **Unity-XR-3DGS-Toolkit** (https://github.com/changruizhu96/Unity-XR-3DGS-Toolkit, MIT): Windows bilgisayar + Quest Link ile denenmiş tam Unity projesi.
- **VR Builder** (https://github.com/MindPort-GmbH/VR-Builder, Apache-2.0): adım ve koşullarla VR eğitimi kuran Unity aracı. Splat göstermiyor, ama bizim eğitim adımlarımızı gözlüğe taşırken örnek alınabilir.
- **SegmentThat** (https://github.com/FilmakademieRnd/SegmentThat, MIT): bitmiş bir splat odadan tek bir eşyayı kesip Unity'ye aktarıyor. Çekilmiş odada eşyayı ele almak için ilginç; Linux veya WSL2 istiyor.

## 5. Fotoğraftan sahne

- **Code-as-Room** (https://github.com/YxuanAr/Code-as-Room, Apache-2.0): bizim yöntemin aynısı; bir modele aşama aşama Blender kodu yazdırıyor. Aynı modelle tek seferde yazdırınca yerleşim doğruluğu %16,8, aşamalı yöntemle %73,2 (https://arxiv.org/abs/2605.18451). Koda ihtiyacımız yok, bizde de her katman çizilip fotoğrafla karşılaştırılıyor. **Final raporunda yöntemimizi destekleyen kaynak olarak değerli.**
- Hazır 3B üreten modeller kartımıza sığmıyor: SAM 3D Objects en az 32 GB, TRELLIS.2 en az 24 GB, ikisi de Linux.
- Apple SHARP tek fotoğraftan splat üretiyor, ama lisansı yalnız araştırma için ve çıkan şey içinde yürünen bir oda değil.
- Bu tarafta değiştirmeye değer bir şey bulunmadı.

## 6. Bize uymayanlar

- **MapAnything**: önceki karar aynı, geçmiyoruz. Bu kez doğrudan ölçüm de var. ETH3D'de AUC@5: SIFT + GLOMAP 66,7, MapAnything 18,3, GLUEMAP 83,6. MapAnything'in yolu klasik yöntemle düzeltilince de 59,3'te kalıyor. LoopMap makalesindeki testte: COLMAP 56,3, MapAnything 33,9, LoopMap 78,3.
- **LichtFeld Studio**: hazır Windows dosyaları ücretli.
- **LingBot-Map** ve **VGGT-Ω**: en az 8 GB ekran kartı istiyor.
- **MP-SfM**: yerini VidMap aldı. **ViPE**: Windows desteği henüz ana koda alınmamış (PR 84 açık).

## Düzeltmeler

MapAnything için daha önce varılan sonuçta iki eksik vardı:
1. Klasik yöntemle doğrudan karşılaştırma varmış: iki makalede (GLUEMAP ve LoopMap), ikisi de kararı destekliyor.
2. "Yapay zekâ yöntemleri klasik yöntemin gerisinde" cümlesi artık tam doğru değil. LoopMap, yazarların testinde ortalamada COLMAP'ı geçiyor. Splat kalitesinde ise COLMAP hâlâ biraz önde.

Gemini'nin taramasından çıkan ve kaynağında doğrulanmayan iddialar rapora alınmadı: Brush'ın yeni kodunda ışık düzeltme ve derinlik desteği (kodda yok), PERF-GS'te derinlik desteği (yok), ViPE'nin Windows'ta çalıştığı (birleştirilmemiş).

## Bilinmeyenler

- PERF-GS'in ve OOOBrush'ın bizim videomuzdaki kalitesi.
- LoopMap'in 6 GB kart ve 16 GB RAM ile gerçekten çalışıp çalışmadığı; Meta'nın onay verip vermeyeceği.
- VidMap'in ne kadar ekran kartı belleği istediği.

## Deneme sırası

21 Aralık kararı geçerli: yeni oda videosu gelene kadar motorda deneme yok. Her indirme için ayrıca onay alınacak. Denemeler `ivs-takeoff` dışında, ayrı klasörde yapılacak.

1. **PERF-GS ile Brush**: aynı kamera yolu, aynı kareler. Eğitime verilmeyen karelerde kalite, süre ve yan yana resim.
2. **splat-transform ile bizim çarpışma adımımız**: aynı PLY. Yürünen alan ve telefon yolunun yüzde kaçı yürünebilir.
3. **LoopMap ile COLMAP**: 120 kare. Kaç kare tek modelde kalıyor, düz duvar bölümü kopuyor mu.
4. **ALIKED + LightGlue**: yalnız kopan bölümde, 2048 nokta ve az iş parçacığıyla.
