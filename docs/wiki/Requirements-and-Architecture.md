> [Ana sayfa](Home) / Gereksinimler ve mimari · 29 Kasım 2026

## Durumların anlamı

**Kaynakta mevcut**, ilgili uygulamanın kodunda bulunan davranışı belirtir; bu wiki çalışmasında yeniden çalıştırılarak test edildiği anlamına gelmez. **Araştırmada denendi**, uygulamadan bağımsız deney kaydına dayanır. **Hedef**, geliştirme veya kabul çalışması bekleyen gereksinimdir.

## İşlevsel gereksinimler

| Kimlik | Gereksinim | Durum | Kabul senaryosu |
| --- | --- | --- | --- |
| FR-01 | Eğitmen desteklenen yerel GLB ortamını açabilmelidir. | Unity kaynakta mevcut | Geçerli model açılır; bozuk veya dış kaynağa bağımlı dosya açıklayıcı biçimde reddedilir. |
| FR-02 | Eğitmen alanları hiyerarşik düzenleyip bakış kaydedebilmelidir. | Unity kaynakta mevcut | Ana/alt alan oluşturulur; kaydedilen görünüm tekrar açılır; silme/taşıma bağlantıları korunur. |
| FR-03 | Eğitmen yüzeye bilgi noktası, başlık ve açıklama ekleyebilmelidir. | Unity kaynakta mevcut | Nokta oluşturulur ve düzenlenir; öğrenci görünümünde kayıtlı içerik açılır. |
| FR-04 | Proje kaydedilip yeniden açılabilmelidir. | Unity kaynakta mevcut | Model hash'i ve manifest doğrulanır; alan, nokta ve ilişki verileri aynı kalır. |
| FR-05 | Gezinme ve bilgi açma, iptal edilen eski isteği sonradan uygulamamalıdır. | Unity kaynakta mevcut | Hızlı A→B seçimi, odak kaybı ve iptalde yalnız geçerli seçim sonuçlanır. |
| FR-06 | Kullanıcı izinli fotoğraf/video için reconstruction işi başlatabilmelidir. | Ayrı araştırmada denendi; uygulama akışı hedef | İlerleme, iptal, başarısızlık ve çıktı inceleme adımları uçtan uca gösterilir. |
| FR-07 | AI işi için yerel veya onaylı uzak işlem konumu açık seçilmelidir. | Hedef | Yerel iş sessizce dışarı aktarılmaz; uzak seçimde hedef ve veri kapsamı gösterilir. |
| FR-08 | İncelenmiş reconstruction çıktısı eğitim ortamına aktarılabilmelidir. | Hedef | Ölçek/eksen/doku kontrolü ardından ortam açılır; eksik bölgeler ve hazırlama işlemleri kaydedilir. |
| FR-09 | Eğitmen ekipman eylemi, koşulu ve geri bildirimiyle kısa etkinlik tanımlayabilmelidir. | Hedef | Doğru ve yanlış eylem dizileri beklenen geri bildirimi üretir. |
| FR-10 | Öğrenci denemesi ve etkinlik ilerlemesi izlenebilmelidir. | Hedef | Yeniden başlatma ve tamamlanma durumları açık, kayıtlar etkinlik sürümüne bağlıdır. |
| FR-11 | VR girdisi ortak eğitim eylemlerini kullanabilmelidir. | Hedef | Aynı alan/nokta veya cihaz eylemi seçilen gözlükte çalışır; ayrıca okunabilirlik ve konfor incelenir. |
| FR-12 | Piko, eğitmen tarafından onaylanan bağlamsal ipuçlarını sunabilmelidir. | Görsel portre kaynakta mevcut; öğretici yardım hedef | İpucu etkinliğin gerçek durumuyla uyumludur; doğrulanmamış bilgi yetkili içerik gibi sunulmaz. |

## Kalite gereksinimleri

- **NFR-01 · Veri bütünlüğü:** Bozuk veya uyumsuz kayıt sessizce sıfırlanmaz. Model doğrulama ve manifest yazma sırası veri kaybını önleyecek şekilde ele alınır.
- **NFR-02 · Yeniden kullanılabilirlik:** Her ortam için ayrı editör oluşturulmaz. Ortam, eğitim verisi ve sunum sorumlulukları ayrılır.
- **NFR-03 · İzlenebilirlik:** Deney ve kabul kayıtlarında sürüm, donanım, girdi kapsamı, süre ve başarısızlıklar belirtilir.
- **NFR-04 · Erişilebilir kullanım:** Masaüstü arayüzünde klavye, odak ve okunabilirlik; VR'de metin, erişim mesafesi ve konfor ayrı değerlendirilir.
- **NFR-05 · Performans:** Yükleme ve çalışma süreleri gerçek donanımda ölçülür. Headless rasterizer hızı VR kare hızı olarak raporlanmaz.
- **NFR-06 · Veri konumu:** Yerel ve uzak işleme seçenekleri görünür ve denetlenebilir olmalıdır. Planlanan ağsız çalışma davranışı ayrı test ister.

Sayısal performans ve kullanılabilirlik eşikleri henüz kabul edilmiş değerler değildir. Pilot öncesi cihaz, senaryo ve ölçüm yöntemiyle birlikte belirlenmelidir.

## Mevcut Unity mimarisi

```mermaid
flowchart TB
  UI[Masaüstü arayüzü: Unity UI Toolkit] --> RT[Runtime: gezinme ve eğitim eylemleri]
  RT --> CORE[Core: veri ve doğrulama]
  RT --> LOAD[LocalSceneLoader ve glTFast]
  CORE --> STORE[ProjectStore: yerel kayıt]
  STORE --> DATA[project.json ve hash ile adlandırılmış GLB]
  LOAD --> MODEL[Doğrulanmış yerel GLB]
```

`Assets/_Project/Desktop/Core` içindeki `TrainingData`, `TrainingValidation`, `AreaHierarchy`, `GlbFiles` ve `ProjectStore` veri, hiyerarşi, dosya denetimi ve kayıt işlemlerini ayırır. `Runtime` katmanı Unity arayüzünü, modeli, gezinmeyi ve Piko portresini yönetir. `Editor` derleme/hazırlama araçlarını, `Tests` Unity adaptör testlerini içerir.

`ITrainingActions` alan açma, bilgi noktası etkinleştirme ve genel görünüme dönüş için ortak giriş sağlar. Gelecek XR adaptörü bu eylemlere bağlanabilir; mevcut arayüzün varlığı XR rig veya kontrolcü uygulamasının tamamlandığını göstermez.

### Model yükleme ve yaşam döngüsü

`LocalSceneLoader`, GLB doğrulamasından sonra glTFast ile yerel dosyayı yükler. Harici kaynak istekleri `NoExternalDownloads` tarafından reddedilir. Ortama mesh alınır; model kameraları/ışıkları uygulama kamerasını devralmaz. Model değişiminde iptal ve kaynak temizliği uygulanır. MeshCollider ve masaüstü CharacterController davranışı Unity sürümüne aittir; web sürümünün düz zemin hareketiyle aynı kabul edilmez.

### Veri ve koordinatlar

`TrainingProject.formatVersion=1`, içindeki `EditorDocument.schemaVersion=1` ve isteğe bağlı `hierarchyVersion` mevcut sözleşmenin parçalarıdır. Eğitim belgesi GameObject referansı tutmaz. Alan bakışları sağ el/Y-up sahne uzayında; bilgi noktaları model köküne göre saklanır. Unity adaptörü X eksenini yansıtır, kayıt sırasında kaynak koordinatına döner.

`ProjectStore` önce doğrulama ve model kopyasını tamamlar; manifest en son atomik olarak yazılır/değiştirilir. GLB dosyası içerik hash'iyle adlandırılır ve önceki manifest ayrı tutulur. Bu yapı çevrimiçi eşzamanlı düzenleme veya otomatik web→Unity senkronizasyonu değildir.

## Korunan web prototipi

`web-editor/` altında React, strict TypeScript, Vite ve ortak Babylon.js editörü bulunur. `SceneDefinition` ve registry ortam tanımlarını ortak editöre bağlar. Web proje kayıtlarıyla ortam kayıtları ayrı localStorage anahtarlarını kullanır; tarayıcı origin'ine bağlıdır. Unity dosya kaydıyla aynı depolama mekanizması değildir. Bu wiki herhangi bir şema değişikliği veya migration uygulamaz.

## Planlanan reconstruction sınırı

```mermaid
flowchart LR
  C[İzinli fotoğraf veya video] --> P[İnceleme ve işlem konumu]
  P --> L[Yerel AI işi]
  P --> R[Onaylı uzak AI işi]
  L --> O[Araştırma çıktısı]
  R --> O
  O --> V[Geometri, ölçek ve varlık hazırlama]
  V --> A[İncelenmiş ortam paketi]
  A --> T[Eğitmen içeriği]
  T --> D[Masaüstü sunumu]
  T --> X[VR sunumu]
```

Bu şema hedef entegrasyonu gösterir. LingBot nokta bulutu ve Gaussian PLY, mevcut GLB loader'ına doğrudan uygun mesh kabul edilmez. Paketleme aşamasında geometri, doku, eksen/ölçek, kaynak/lisans ve doğrulama bilgileri tanımlanmalıdır. Çarpışma, navigasyon ve ayrı ekipman davranışları ayrıca hazırlanır.

## Gereksinimden kanıta

FR-01–05 için mevcut kaynak ve test kayıtları başlangıç kanıtıdır; yeni sürümün kabulü yeniden yürütülmelidir. FR-06 için ayrı araştırma sonuçları vardır, fakat uygulama kabulü yoktur. FR-07–12 için [proje planındaki](Project-Plan) ilgili paketlerin senaryoları tamamlanmalıdır.

İncelenen kaynaklar: [TrainingData.cs](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/Assets/_Project/Desktop/Core/TrainingData.cs), [ProjectStore.cs](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/Assets/_Project/Desktop/Core/ProjectStore.cs), [LocalSceneLoader.cs](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/Assets/_Project/Desktop/Runtime/LocalSceneLoader.cs), [DesktopNavigationTests.cs](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/Assets/_Project/Desktop/Tests/Editor/DesktopNavigationTests.cs) ve [mimari belgesi](https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/blob/main/docs/DESKTOP_ARCHITECTURE.md).
