# Workplace Studio

**Interactive VR Simulation · Çankaya Üniversitesi · CENG 407–408 · 2026–2027**

Gerçek bir ortamı incelemek, eğitim içeriğini o ortamın içine yerleştirmek ve hazırlanan etkinliği tekrar deneyimlemek: Workplace Studio bu üç adımı aynı eğitim akışında birleştirmeyi hedefler. İlk odak, hemşirelikte hasta odası ve ekipman tanıtımıdır. Farklı işyerlerine uyarlanabilen bir platform hedeflenirken bitirme projesinin değerlendirmesi bu sınırlı kullanım senaryosu üzerinden yürütülecektir.

## Projeyi keşfedin

- **[Product Vision and Scope](Product-Vision-and-Scope)** — Kullanıcılar, çözülmek istenen problem, ürün hedefleri ve kapsam sınırları.
- **[Project Plan](Project-Plan)** — İş paketleri, teslim ölçütleri, bağımlılıklar ve iki dönemlik önerilen yol haritası.
- **[Requirements and Architecture](Requirements-and-Architecture)** — İzlenebilir gereksinimler, mevcut yazılımın yapısı ve planlanan entegrasyon sınırları.
- **[Literature and Technology Review](Literature-and-Technology-Review)** — 15 Kasım 2026 tarihli mevcut akademik literatür ve teknoloji raporu.
- **[Reconstruction Research](Reconstruction-Research)** — LingBot-Map, COLMAP ve Gaussian Splatting ile yapılan yerel deneylerin özeti.
- **[Appendix](Appendix)** — Terimler, kaynak haritası ve doğrulama notları.

## Bugünkü durum

29 Kasım 2026 belge incelemesinde, hedef deponun ana geliştirme temeli **Unity masaüstü uygulamasıdır**. Yerel GLB yükleme, alan/bilgi noktası düzenleme, klavye/fare ile gezinme ve yerel proje kaydı kaynak kodunda bulunmaktadır. Önceki React/Babylon.js web prototipi `web-editor/` altında korunmaktadır. İki uygulamanın özellikleri ve kayıt yolları birbirinin yerine değerlendirilmez.

Fotoğraf/video tabanlı yeniden oluşturma için ayrıca gerçek yerel deneyler yapılmıştır. Bu araştırmanın çalışması, uygulamada uçtan uca fotoğraf yükleme ve hazır eğitim ortamı üretme özelliğinin tamamlandığı anlamına gelmez. VR gözlük desteği, yerel/uzak AI işlerinin uygulamadan yönetimi ve tam etkinlik değerlendirmesi proje hedefleri arasındadır; tamamlanmış özellik olarak sunulmaz.

## Proje ekibi

| Adı soyadı | Öğrenci numarası |
| --- | --- |
| Hasan DURMUŞOĞLU | 202111052 |
| Alperen KAHVECİ | 201911032 |
| Erdinç Bartu GÖKER | 202111054 |
| Arif Kaan YILMAZ | 202011027 |
| Yusuf ÇAĞLAYAN | 202211016 |
| Mehmet Yiğit İNCİ | 202111067 |

**Danışman:** Gül Tokdemir

Ekip ve danışman bilgileri mevcut literatür raporundaki kayıtla aynıdır. Kişisel görev dağılımı bu wiki tarafından atanmaz; iş paketleri ekipçe paylaşılır.

## Kaynak ve geliştirme kayıtları

- [Proje deposu](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation)
- [Masaüstü kullanım ve kurulum rehberi](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_APP.md)
- [Masaüstü mimarisi](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_ARCHITECTURE.md)
- [Reconstruction araştırmasının paylaşılan dalı](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/tree/research/monocular-3d-reconstruction)

Wiki, uygulanan özellikleri, araştırma sonuçlarını ve önerilen çalışmaları ayrı belirtir. Yeni bir sürümde kaynak kodu veya deney değiştiğinde ilgili sayfanın doğrulama tarihi de güncellenmelidir.
