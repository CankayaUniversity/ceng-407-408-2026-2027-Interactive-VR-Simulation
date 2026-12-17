# V2+V3 Brush demosu

Model, tek koordinat sisteminde birleştirilmiş 339 COLMAP kamerasıyla eğitilmiş gerçek bir 3D Gaussian Splatting sahnesidir. Kişisel oda görünümünü ve yerleşimini içerir; kaynak videolar, kareler, kamera kayıtları ve eğitim veri seti paylaşılmaz. PLY dosyası branch'in dosyaları arasında değil, GitHub Release indirmesi olarak sunulur.

## İndirip Brush'ta açma

Depoyu bu branch ile klonlayıp yayın dosyasını indirin:

```powershell
git clone --branch research/brush-v2-v3-model-demo https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation.git
cd ceng-407-408-2026-2027-Interactive-VR-Simulation
New-Item -ItemType Directory -Force .\research\monocular-3d-reconstruction\models\brush-v2-v3-339 | Out-Null
Invoke-WebRequest -Uri "https://github.com/CankayaUniversity/ceng-407-408-2026-2027-Interactive-VR-Simulation/releases/download/brush-v2-v3-339-demo/splat_12000.ply" -OutFile .\research\monocular-3d-reconstruction\models\brush-v2-v3-339\splat_12000.ply
Get-FileHash -Algorithm SHA256 .\research\monocular-3d-reconstruction\models\brush-v2-v3-339\splat_12000.ply
```

Windows'ta Brush v0.3.0 ayrıca kurulu olmalıdır. Brush klasöründeki çalıştırılabilir dosyayı PLY yolu ve `--with-viewer` seçeneğiyle açın:

```powershell
& "C:\path\to\brush_app.exe" "$PWD\research\monocular-3d-reconstruction\models\brush-v2-v3-339\splat_12000.ply" --with-viewer
```

`C:\path\to\brush_app.exe` kısmını kendi Brush kurulum yolunuzla değiştirin. İndirilen PLY için beklenen SHA-256 aşağıda verilmiştir. Brush ikilisi depoya eklenmez.

## Model kaydı

- Kaynak: mevcut V2 ve V3 çekimlerinden bir koordinat sisteminde kayıtlı 339 kamera.
- Brush: v0.3.0; 12.000 adım; 768 piksel; SH degree 3; seed 42; en fazla 1.200.000 Gaussian.
- Eğitim/değerlendirme bölümü: 305 / 34 kamera.
- Eğitim süresi: 165,6 saniye. Yaklaşık saniyelik örneklerde tüm GPU kullanımının tepesi 4.301 MiB; bu süreç belleği değil, masaüstü dahil toplam GPU ölçümüdür.
- PLY: 283.201.316 bayt; 1.199.999 Gaussian.
- SHA-256: `ee92bc9a37ce3aecc12cf94a27a7f9c2ba0f28315f3beae45d498f265a91219a`.

## Kendi videonuzla deneme

Bu PLY, videodan yeni oda üreten veya ince ayar yapılabilen genel amaçlı ağırlıklar değildir; eğitilmiş bir sahne çıktısıdır. Yeni video için kare çıkarımı, kamera kalibrasyonu/kayıt ve Brush eğitimi o videoya özel olarak yeniden yapılmalıdır.

Bu depo şu anda bu adımları uçtan uca çalıştıran eğitim kodunu ve bağımlılık ortamını içermiyor. Dolayısıyla temiz bir klonla kendi videonuzdan PLY üretmek henüz tekrarlanabilir değildir. Buradaki PLY yalnız Brush görüntüleyicisini ve 339 kameralı örnek çıktıyı denemeye yarar. Eğitim hattı depoya ayrıca eklendiğinde her katkıcı kendi videosu için kendi sahne PLY'sini üretebilir; kişisel videoları depoya yüklemek gerekmez.

## Beklenen sınırlar

Gaussian sahne, poligon mesh veya collision geometrisi değildir. Orijinal bakışlara yakın yerlerde görüntü daha tutarlı olabilir; serbest kamera hareketinde, özellikle az gözlenmiş yüzeylerde bozulmalar kalır. Bu çıktı tek başına güvenilir VR gezinmesi, çarpışma ya da etkileşimli ekipman sağlamaz.
