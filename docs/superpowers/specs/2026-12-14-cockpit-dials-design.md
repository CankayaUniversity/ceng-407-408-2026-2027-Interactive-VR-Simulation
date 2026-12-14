# Kokpit kadranları: keskin ve rakamlı çizim (kısa tasarım)

Durum: kullanıcı onayladı (2026-12-14). Kokpit kalkış eğitiminin (spec `2026-12-14-cockpit-takeoff-design.md`) ek işi.

## Neden

Kullanıcı kendi denemesinde (eğitim ve sınav, Pist 27 · v2) kadranları okuyamadı: hızın 55 knot'a gelip gelmediği görünmüyor, bu yüzden lövyenin ne zaman çekileceği anlaşılmıyor. Kadran yüzleri Pist 27'yi üreten betikte (`scene.py`, `dial_px`) 256×256 piksel çiziliyor ve rakam yok: hız göstergesinde 20 knot'ta bir nokta ve 5 knot'ta bir çentik var, yön kartında harf yok.

## Hedefler

- Kokpitteki bütün kadranlar keskin ve rakamlı olur. 55 knot okunur: 50 ile 60 arasındaki çentik.
- Pist 27 · v2 yerinde düzelir; yeni bir v3 yapılmaz, model dosyası değişmez.
- Bundan sonra üretilen ve Studio'nun tanıdığı her kokpit aynı kadranları kendiliğinden alır.

## Hedef dışı

- Hız imi (55'te turuncu im) ya da eğitimde canlı hız yazısı: kullanıcı "yalnız gerçekçi kadran" seçti.
- Modelin, üretim motorunun ya da Atelier talimatının değişmesi; yeniden pişirme.
- ComfyUI ya da başka bir yapay zekâ resim aracı: rakamları ve çentikleri kesin açılara koyamaz.
- İbrelerin görünüşü: bugünkü gibi kalır.

## Yaklaşımlar

1. **Studio çizer (seçilen).** Studio kokpiti tanıyınca her kadranın resmini kendisi çizer ve modelin resminin yerine koyar. Çentik açıları ibreleri döndüren formüllerin aynısından gelir; v2 yerinde düzelir ve tanınan her yeni kokpit aynı kadranları alır.
2. Modelin betiğinde çizim ve yeniden pişirme. Elendi, çünkü formüller iki yerde yaşar ve kayabilir. Betiğe yazı tipi desteği de gerekir. Ayrıca her yeni kokpit kendi betiğini yazdığı için düzeltme onlara geçmez.
3. ComfyUI. Elendi, çünkü rakamlar bozulur ve açılar kesin olmaz.

## Tasarım

- **Ne zaman:** Studio bir kokpiti tanıdığında (Görev 9'daki bağlama), modelin kadran resmini taşıyan her yüzeye kendi çizdiği resmi koyar. Bu yüzeyler `<Gösterge>_face` ve dönen kartlar `Heading_card` ile `Attitude_card`. Çözünürlük en az 1024×1024, kenarlar yumuşak.
- **Hangi gösterge:** tür, göstergenin adından okunur: `Airspeed`, `Altimeter`, `VerticalSpeed`, `Tachometer`, `Heading`, `Attitude`, `TurnCoordinator`, `VOR1`/`VOR2`, `ADF`, `Clock`, `Suction`, `Ammeter`, `FuelQty_Left`/`FuelQty_Right`. Studio'nun tanımadığı bir göstergede modelin kendi resmi kalır.
- **Ölçek:** çentiklerin ve rakamların açıları `CockpitDials`'taki ibre formüllerinin aynısından gelir: hız 30° + 1,5 × kt; devir 215° + 8,3 × RPM/100; dikey hız 270° + 9 × fpm/100; irtifa 36°/100 ft (uzun ibre). Açılar saat yönünde, saat 12'den ölçülür. Böylece ibre 55 knot'ta 50 ile 60 arasındaki çentiği gösterir.
- **Görünüş (onaylı örnek: gerçek bir Cessna 172):**
  - Genel: siyah yüz; beyaz rakam ve çentikler; kalın, sade bir yazı.
  - Hız: 40–100 arası her 10 knot'ta, sonra her 20 knot'ta (120…200) bir rakam. Her 5 knot'ta bir çentik, 10'larda uzun. Beyaz yay 40–85, yeşil 48–129, sarı 129–163, 163'te kırmızı çizgi. "AIRSPEED" ve "KNOTS" yazıları.
  - Yön kartı: her 5°'de bir çentik, 10'larda uzun. N, 3, 6, E, 12, 15, S, 21, 24, W, 30, 33; yazıların tepesi dışa bakar.
  - İrtifa: 0–9 rakamları; her 20 ft'te bir çentik, 100'lerde uzun. "ALT" ve "100 FEET".
  - Devir: 0–35 (×100 RPM); her 100'de bir çentik, 500'lerde uzun ve rakamlı. Yeşil yay 2100–2700, 2700'de kırmızı çizgi. "RPM" ve "x100".
  - Dikey hız: 0 saat 9'da; 5, 10, 15, 20 yukarı ve aşağı. "VERTICAL SPEED" ve "100 FT/MIN".
  - Ufuk, dönüş, VOR, ADF, saat ve küçük göstergeler: bugünkü çizimin aynısı, yüksek çözünürlükte ve okunur yazılarla.
- **Kaynaklar:** çizilen dokular ve malzemeler kokpitle birlikte serbest bırakılır (`CockpitGauges.Release` gibi).
- Eğitim ve sınav aynı kadranları görür.

## Doğrulama

- Cockpit testleri:
  - kadran yüzlerinin resmi Studio'nunkiyle değişir ve en az 1024 pikseldir;
  - hız resminde 55 knot açısında çentik vardır;
  - tanınmayan bir göstergenin resmi değişmez;
  - çizilen kaynaklar kokpitle birlikte serbest bırakılır.
- Yeni build ve kokpit turu: kadranlar okunur, ve ibre kalkışta 50 ile 60 arasından geçer.
- Dersin ortalama kare süresi 16,7 ms'yi aşmaz.

## Yapana kalanlar

- Çizim yöntemi. Örnek: UI Toolkit `Painter2D` ve `Label` ile bir `RenderTexture`'a ya da doğrudan piksel çizimi.
- Yazı tipi: projenin kendi fontu.
- Küçük göstergelerin yazıları.
- Bunlar onaylı görünüşe uyduğu sürece yapanın kararıdır.
