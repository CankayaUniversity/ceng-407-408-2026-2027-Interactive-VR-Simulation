"""Modelled low-poly airliner flight deck (used when a photo or a description shows a cockpit).

A depth-measured room does not work for a cockpit: it is a 3 m long, sloped, tightly packed space and a single
photo mostly shows panel faces. So the flight deck is modelled once, in world coordinates (nose towards -z,
floor y = 0), with every training-relevant control as its own object and sub-hotspot.
"""
import math
import re

import numpy as np

from .lowpoly import Palette, box, common_materials, cyl, floor_box, rot_x, _door, _place, _rot_point

COCKPIT_RE = re.compile(r"cockpit|flight deck|pilot|yoke|throttle|aircraft|airplane|airliner|kokpit|uçak|ucak|"
                        r"pilot|kumanda simidi|gaz kolu", re.I)


def is_cockpit(*texts) -> bool:
    return any(t and COCKPIT_RE.search(t) for t in texts)


def _materials():
    pal = Palette()
    common_materials(pal, np.array([0.74, 0.75, 0.74]), np.array([0.26, 0.27, 0.29]), np.array([0.8, 0.8, 0.79]))
    for name, rgb, metal, rough, emis in [
            ("panel", (0.2, 0.22, 0.24), 0.1, 0.6, None), ("panel_light", (0.4, 0.42, 0.44), 0.1, 0.55, None),
            ("leather", (0.66, 0.66, 0.63), 0, 0.6, None), ("leather_dark", (0.52, 0.52, 0.5), 0, 0.65, None),
            ("carpet", (0.2, 0.22, 0.25), 0, 0.95, None),
            ("sky", (0.55, 0.72, 0.9), 0, 1.0, (0.45, 0.62, 0.85)), ("grass", (0.33, 0.42, 0.25), 0, 1.0, (0.08, 0.1, 0.05)),
            ("runway", (0.3, 0.31, 0.32), 0, 0.9, (0.07, 0.07, 0.07)), ("paint", (0.95, 0.95, 0.95), 0, 0.8, (0.5, 0.5, 0.5)),
            ("pfd_sky", (0.1, 0.35, 0.8), 0, 0.2, (0.08, 0.3, 0.75)), ("pfd_ground", (0.45, 0.26, 0.1), 0, 0.2, (0.4, 0.22, 0.07)),
            ("magenta", (0.9, 0.2, 0.85), 0, 0.3, (0.8, 0.15, 0.75)), ("led_white", (0.95, 0.95, 0.95), 0, 0.3, (0.75, 0.75, 0.75)),
            ("door", (0.55, 0.57, 0.58), 0.2, 0.5, None)]:
        pal.add(name, rgb, metallic=metal, roughness=rough, emissive=emis)
    return pal


# ----------------------------------------------------------------------------------------------- shell

def _shell():
    """Floor, walls with side windows, sloped windshield, ceiling, back wall with door, the runway outside."""
    parts = [box("carpet", (0, -0.025, 0), (3.3, 0.05, 3.5)),
             box("ceiling", (0, 2.125, 0.65), (3.3, 0.05, 2.1))]
    for s in (-1, 1):  # side walls, window opening y 1.05-1.6 between z -1.6 and -0.7
        x = s * 1.65
        parts += [box("wall", (x, 0.525, 0), (0.1, 1.05, 3.5)), box("wall", (x, 1.85, 0), (0.1, 0.5, 3.5)),
                  box("wall", (x, 1.325, 0.5), (0.1, 0.55, 2.4)), box("wall", (x, 1.325, -1.675), (0.1, 0.55, 0.15)),
                  box("dark", (x - s * 0.04, 1.05, -1.15), (0.04, 0.05, 0.95)), box("dark", (x - s * 0.04, 1.6, -1.15), (0.04, 0.05, 0.95))]
    # Nose below the windshield, brow above it.
    parts += [box("wall", (0, 0.65, -1.8), (3.3, 1.3, 0.1)), box("wall", (0, 1.98, -1.55), (3.3, 0.25, 0.5))]
    # Sloped windshield: 4 open panes between posts (the runway is visible through them).
    pivot_y, pivot_z, ang = 1.565, -1.5, 27.8
    for x in (-1.45, -0.725, 0.0, 0.725, 1.45):
        parts.append(rot_x(box("dark", (x, pivot_y, pivot_z), (0.06, 0.66, 0.06)), ang, (x, pivot_y, pivot_z)))
    for s in (-1, 1):
        parts.append(rot_x(box("wall", (s * 1.55, pivot_y, pivot_z), (0.16, 0.66, 0.06)), ang, (s * 1.55, pivot_y, pivot_z)))
    parts += [box("dark", (0, 1.29, -1.66), (3.0, 0.04, 0.05)), box("dark", (0, 1.85, -1.36), (3.0, 0.04, 0.05))]
    # Back wall with the flight deck door, dome lights.
    parts += [box("wall", (-1.025, 1.05, 1.75), (1.25, 2.1, 0.1)), box("wall", (1.025, 1.05, 1.75), (1.25, 2.1, 0.1)),
              box("wall", (0, 2.05, 1.75), (0.8, 0.1, 0.1))]
    parts += [_place(part, math.pi, (0, 1.72)) for part in _door({}, 0.8, 0.1, 2.0, "door")]
    parts += [box("lamp", (x, 2.095, 0.9), (0.35, 0.01, 0.2)) for x in (-0.6, 0.6)]
    # Outside: the aircraft stands on a runway, 3 m above the ground.
    parts += [box("grass", (0, -3.05, -70), (320, 0.1, 160)), box("runway", (0, -2.99, -70), (45, 0.02, 160)),
              box("sky", (0, 40, -150), (420, 120, 1)), box("sky", (-150, 40, -60), (1, 120, 200)),
              box("sky", (150, 40, -60), (1, 120, 200))]
    parts += [box("paint", (0, -2.97, -8 - k * 16), (0.9, 0.02, 9)) for k in range(9)]
    parts += [box("paint", (s * 21.5, -2.97, -70), (0.6, 0.02, 160)) for s in (-1, 1)]
    parts += [box("paint", (x, -2.97, -9), (1.2, 0.02, 22)) for x in (-16, -13, -10, 10, 13, 16)]  # threshold bars
    return parts


# ----------------------------------------------------------------------------------------------- parts

def _display(x, y, z, kind, size=0.24):
    """Glass cockpit display on a panel face at depth z (facing +z)."""
    s = size
    parts = [box("dark", (x, y, z + 0.004), (s + 0.04, s + 0.04, 0.008))]
    zf = z + 0.01
    if kind == "pfd":
        parts += [box("pfd_sky", (x, y + s / 4, zf), (s * 0.62, s / 2, 0.004)),
                  box("pfd_ground", (x, y - s / 4, zf), (s * 0.62, s / 2, 0.004)),
                  box("led_white", (x, y, zf + 0.003), (s * 0.62, 0.006, 0.003)),
                  box("led_yellow", (x - 0.045, y, zf + 0.005), (0.05, 0.012, 0.003)),
                  box("led_yellow", (x + 0.045, y, zf + 0.005), (0.05, 0.012, 0.003)),
                  box("hmi", (x - s * 0.41, y, zf), (s * 0.16, s * 0.9, 0.004)),
                  box("hmi", (x + s * 0.41, y, zf), (s * 0.16, s * 0.9, 0.004))]
    else:
        parts.append(box("hmi", (x, y, zf), (s, s, 0.004)))
    if kind == "nd":
        for k in range(9):  # compass arc and route line
            a = math.radians(-60 + k * 15)
            parts.append(box("led_white", (x + 0.1 * math.sin(a), y - 0.06 + 0.1 * math.cos(a), zf + 0.003), (0.012, 0.012, 0.003)))
        parts += [box("magenta", (x + 0.01, y + 0.0, zf + 0.003), (0.006, 0.15, 0.003)),
                  box("led_green", (x - 0.05, y + 0.06, zf + 0.003), (0.012, 0.012, 0.003)),
                  box("led_yellow", (x, y - 0.075, zf + 0.004), (0.03, 0.012, 0.003))]
    if kind == "eicas":
        for gx in (-0.055, 0.055):
            parts += [cyl("led_green", (x + gx, y + 0.05, zf + 0.002), 0.045, 0.003, axis="z", seg=14),
                      cyl("hmi", (x + gx, y + 0.05, zf + 0.004), 0.037, 0.003, axis="z", seg=14),
                      box("led_white", (x + gx + 0.015, y + 0.06, zf + 0.006), (0.035, 0.006, 0.002))]
        parts += [box("led_white", (x, y - 0.04 - k * 0.025, zf + 0.003), (0.16, 0.008, 0.002)) for k in range(3)]
        parts.append(box("led_yellow", (x - 0.03, y - 0.04, zf + 0.004), (0.08, 0.008, 0.002)))
    return parts


def _instrument_panel():
    zf = -1.12
    parts = [box("panel", (0, 0.885, -1.4), (2.75, 0.67, 0.56)),
             box("panel", (0, 1.26, -1.31), (2.85, 0.08, 0.7)), box("dark", (0, 1.24, -0.965), (2.85, 0.06, 0.03))]
    # Mode control panel (autopilot) and master caution / warning lights on the glare shield.
    parts += [box("panel_light", (0, 1.24, -0.95), (0.95, 0.11, 0.06))]
    for k, x in enumerate((-0.36, -0.14, 0.08, 0.3)):
        parts += [box("led_yellow", (x, 1.265, -0.918), (0.1, 0.03, 0.004)),
                  cyl("dark", (x, 1.215, -0.91), 0.018, 0.03, axis="z", seg=10)]
    parts += [box("led_green" if k % 2 else "led_white", (-0.42 + k * 0.12, 1.21, -0.918), (0.05, 0.015, 0.004)) for k in range(8)]
    for s in (-1, 1):
        parts += [box("led_red", (s * 0.78, 1.265, -0.97), (0.07, 0.035, 0.012)),
                  box("led_yellow", (s * 0.67, 1.265, -0.97), (0.07, 0.035, 0.012))]
    for x, kind in ((-0.82, "pfd"), (-0.52, "nd"), (0.52, "nd"), (0.82, "pfd")):
        parts += _display(x, 0.98, zf, kind)
    parts += _display(0, 1.0, zf, "eicas") + _display(0, 0.7, zf, "nd", 0.2)
    # Standby instruments, gear lever with its three green lights, clocks.
    for x in (-0.24, 0.24):
        parts += [cyl("dark", (x, 1.07, zf + 0.01), 0.05, 0.02, axis="z", seg=14),
                  cyl("led_white", (x, 1.07, zf + 0.021), 0.04, 0.003, axis="z", seg=14)]
    parts += [box("panel_light", (0.3, 0.78, zf + 0.015), (0.1, 0.18, 0.03)), box("metal", (0.3, 0.8, zf + 0.06), (0.025, 0.025, 0.09)),
              cyl("led_white", (0.3, 0.8, zf + 0.11), 0.035, 0.03, axis="z", seg=12)]
    parts += [box("led_green", (0.24 + k * 0.03, 0.9, zf + 0.005), (0.02, 0.02, 0.004)) for k in range(3)]
    parts += [cyl("dark", (s * 1.18, 1.0, zf + 0.01), 0.04, 0.02, axis="z", seg=12) for s in (-1, 1)]
    # Rudder pedals.
    for px in (-0.55, 0.55):
        for dx in (-0.11, 0.11):
            parts += [rot_x(box("dark", (px + dx, 0.22, -1.18), (0.08, 0.22, 0.03)), -20, (px + dx, 0.12, -1.18)),
                      box("metal", (px + dx, 0.08, -1.22), (0.03, 0.16, 0.03))]
    subs = [("Birincil Uçuş Ekranı (PFD)", "Uçuşun temel bilgileri: yapay ufuk (uçağın burun ve yatış açısı), solda hız "
             "bandı, sağda irtifa bandı. Pilotun en sık baktığı ekrandır.", (-0.82, 0.98, zf + 0.03)),
            ("Navigasyon Ekranı (ND)", "Uçağın rotası, sonraki yol noktaları, rüzgar ve hava radarı bilgisi. Mor çizgi "
             "uçuş yönetim bilgisayarına girilen rotadır.", (-0.52, 0.98, zf + 0.03)),
            ("Motor ve Uyarı Ekranı (EICAS)", "Motor devri, egzoz sıcaklığı, yakıt miktarı ve sistem uyarı mesajları. "
             "Sarı mesaj dikkat, kırmızı mesaj acil durum demektir.", (0, 1.0, zf + 0.03)),
            ("Otopilot Paneli (MCP)", "Otopilotun hız, yön ve irtifa değerleri buradan seçilir; düğmelerle otopilot ve "
             "oto-gaz devreye alınır.", (0, 1.3, -0.92)),
            ("Ana Uyarı Işıkları", "Kırmızı MASTER WARNING ve sarı MASTER CAUTION ışıkları. Yandığında pilot uyarı "
             "ekranını kontrol eder ve ışığa basarak uyarıyı onaylar.", (-0.72, 1.32, -0.97)),
            ("İniş Takımı Kolu", "Tekerlek biçimli kol: yukarı tekerlekleri toplar, aşağı indirir. Üç yeşil ışık üç "
             "tekerleğin indiğini ve kilitlendiğini gösterir.", (0.3, 0.8, zf + 0.15))]
    return parts, subs


def _pedestal():
    parts = [box("panel", (0, 0.36, -0.48), (0.5, 0.72, 1.24)), box("panel_light", (0, 0.73, -0.48), (0.52, 0.02, 1.26)),
             box("panel", (0, 0.78, -0.55), (0.36, 0.1, 0.5))]
    for x in (-0.07, 0.07):  # throttle levers, tilted forward
        parts += [rot_x(box("metal", (x, 0.9, -0.55), (0.02, 0.2, 0.025)), -20, (x, 0.82, -0.55)),
                  rot_x(box("black", (x, 1.0, -0.55), (0.08, 0.035, 0.04)), -20, (x, 0.82, -0.55))]
    parts += [box("dark", (x, 0.832, -0.55), (0.012, 0.005, 0.4)) for x in (-0.07, 0.07, -0.16, 0.16)]
    parts += [box("metal", (0.16, 0.89, -0.62), (0.015, 0.13, 0.015)), box("led_white", (0.16, 0.96, -0.62), (0.05, 0.03, 0.04)),
              box("metal", (-0.16, 0.89, -0.45), (0.015, 0.13, 0.015)), box("led_white", (-0.16, 0.96, -0.45), (0.05, 0.02, 0.05))]
    for s in (-1, 1):  # trim wheels on the sides
        parts += [cyl("black", (s * 0.265, 0.6, -0.55), 0.12, 0.03, axis="x", seg=16),
                  box("led_white", (s * 0.282, 0.68, -0.55), (0.004, 0.04, 0.02))]
    # Two flight management units (CDU) at the front, tilted towards the pilots.
    for x in (-0.12, 0.12):
        piv = (x, 0.76, -0.93)
        parts += [rot_x(box("dark", (x, 0.76, -0.93), (0.2, 0.03, 0.24)), -30, piv),
                  rot_x(box("hmi", (x, 0.777, -0.97), (0.15, 0.004, 0.1)), -30, piv)]
        parts += [rot_x(box("led_white", (x - 0.06 + (k % 4) * 0.04, 0.777, -0.885 + (k // 4) * 0.025), (0.025, 0.006, 0.015)),
                        -30, piv) for k in range(12)]
    # Radio panels at the aft end.
    for k, z in enumerate((-0.2, -0.02)):
        parts += [box("dark", (0, 0.745, z), (0.44, 0.01, 0.14)),
                  box("led_yellow", (-0.1, 0.752, z), (0.12, 0.004, 0.035)), box("led_yellow", (0.1, 0.752, z), (0.12, 0.004, 0.035)),
                  cyl("black", (-0.18, 0.765, z), 0.018, 0.03, seg=10), cyl("black", (0.18, 0.765, z), 0.018, 0.03, seg=10)]
    subs = [("Gaz Kolları", "Motorların itki ayarı. İleri itildikçe itki artar; kalkışta tam güce alınır, inişte "
             "rölantiye çekilir. Otomatik gaz açıkken kollar kendiliğinden hareket eder.", (0, 1.06, -0.52)),
            ("Flap Kolu", "Kanat flaplarının konumunu seçer. Kalkış ve inişte flaplar açılarak düşük hızda "
             "taşıma artırılır.", (0.16, 1.0, -0.62)),
            ("Hız Freni Kolu", "Kanat üstündeki spoiler'ları açarak uçağı yavaşlatır; inişte yerde otomatik açılacak "
             "şekilde kurulur.", (-0.16, 1.0, -0.45)),
            ("Uçuş Yönetim Ünitesi (FMS/CDU)", "Rota, yakıt, ağırlık ve performans verilerinin girildiği tuş takımlı "
             "ekran. Uçuş planı buradan yüklenir.", (-0.12, 0.84, -0.93)),
            ("Telsiz Paneli", "Kule ve yaklaşma kontrolüyle konuşmak için kullanılan frekanslar buradan ayarlanır.",
             (0, 0.8, -0.11))]
    return parts, subs


def _yoke(px, captain):
    parts = [rot_x(box("panel", (px, 0.45, -1.02), (0.08, 0.9, 0.08)), 12, (px, 0.0, -1.02)),
             cyl("dark", (px, 0.88, -0.88), 0.05, 0.08, axis="z", seg=12),
             box("black", (px, 0.9, -0.84), (0.36, 0.045, 0.045)), box("metal", (px, 0.9, -0.815), (0.08, 0.04, 0.006))]
    for s in (-1, 1):
        parts += [box("black", (px + s * 0.18, 0.96, -0.84), (0.045, 0.16, 0.05)),
                  box("led_red" if s == (-1 if captain else 1) else "dark", (px + s * 0.18, 1.045, -0.84), (0.03, 0.012, 0.03))]
    subs = [("Otopilot Ayırma Butonu", "Kumanda simidindeki kırmızı buton. Basıldığında otopilot ayrılır ve "
             "uçağın kontrolü elle pilota geçer.", (px + (-0.18 if captain else 0.18), 1.07, -0.84)),
            ("Dümen Pedalları", "Ayakla kullanılan pedallar: yerde burun tekerleğini ve havada dümeni yönetir; uçları "
             "basılınca tekerlek frenleri çalışır.", (px, 0.3, -1.18))] if captain else []
    return parts, subs


def _seat(px, captain):
    zc = 0.4
    parts = [box("dark", (px - 0.12, 0.02, zc - 0.3), (0.04, 0.04, 1.0)), box("dark", (px + 0.12, 0.02, zc - 0.3), (0.04, 0.04, 1.0)),
             box("metal", (px, 0.17, zc), (0.3, 0.3, 0.4)), box("leather_dark", (px, 0.34, zc), (0.54, 0.06, 0.52)),
             box("leather", (px, 0.4, zc + 0.01), (0.5, 0.08, 0.48))]
    pivot = (px, 0.42, zc + 0.26)
    back = [box("leather_dark", (px, 0.8, zc + 0.27), (0.54, 0.76, 0.1)), box("leather", (px, 0.8, zc + 0.215), (0.44, 0.7, 0.04)),
            box("leather_dark", (px, 1.27, zc + 0.27), (0.3, 0.18, 0.12)), box("leather", (px, 1.27, zc + 0.205), (0.26, 0.14, 0.02)),
            box("black", (px - 0.1, 0.85, zc + 0.19), (0.05, 0.6, 0.01)), box("black", (px + 0.1, 0.85, zc + 0.19), (0.05, 0.6, 0.01)),
            box("metal", (px, 0.6, zc + 0.185), (0.08, 0.08, 0.01))]
    parts += [rot_x(p, 12, pivot) for p in back]
    for s in (-1, 1):  # armrests
        parts += [box("panel", (px + s * 0.29, 0.62, zc + 0.05), (0.06, 0.05, 0.38)),
                  box("panel", (px + s * 0.29, 0.52, zc + 0.2), (0.04, 0.18, 0.04))]
    parts += [box("black", (px, 0.45, zc - 0.05), (0.06, 0.01, 0.35))]  # crotch strap
    subs = [("Emniyet Kemeri (5 Nokta)", "Omuz, bel ve bacak kayışlarından oluşan pilot kemeri. Kalkış, iniş ve "
             "türbülansta tam bağlı olmalıdır; ortadaki döner toka hepsini birden açar.", (px, 0.7, zc + 0.05))] if captain else []
    return parts, subs


def _overhead():
    C = np.array([0.0, 1.98, -0.62])
    ang = -8
    rng = np.random.default_rng(11)
    flat = [box("panel", tuple(C), (1.3, 0.08, 1.28))]
    y = C[1] - 0.045
    for k in range(7):  # module separators
        flat.append(box("dark", (0, y, C[2] - 0.6 + k * 0.2), (1.3, 0.008, 0.008)))
    for r in range(12):
        z = C[2] - 0.56 + r * 0.1
        for c in range(14):
            x = -0.58 + c * 0.0892
            u = rng.random()
            if u < 0.45:
                flat.append(box("led_white", (x, y - 0.015, z), (0.012, 0.03, 0.012)))
            elif u < 0.62:
                flat.append(cyl("black", (x, y - 0.012, z), 0.018, 0.024, seg=8))
            elif u < 0.78:
                flat.append(box("led_yellow" if u < 0.72 else "led_green", (x, y - 0.004, z), (0.05, 0.008, 0.03)))
            elif u < 0.8:
                flat.append(box("led_red", (x, y - 0.004, z), (0.05, 0.008, 0.03)))
    parts = [rot_x(p, ang, tuple(C)) for p in flat]
    parts += [box("metal", (s * 0.6, 2.06, -0.62), (0.03, 0.08, 1.2)) for s in (-1, 1)]

    def at(x, z):
        return tuple(_rot_point((x, y - 0.06, C[2] + z), ang, C))

    subs = [("Yakıt Pompaları", "Her yakıt deposundaki pompaların anahtarları. Motor çalıştırmadan önce açılır; "
             "sarı ışık pompa basıncının düşük olduğunu gösterir.", at(-0.35, -0.3)),
            ("Hidrolik Sistem", "Uçuş kumandalarını, flapları ve iniş takımını hareket ettiren hidrolik pompaların "
             "kontrolü.", at(0.35, -0.3)),
            ("Dış Aydınlatma", "İniş, taksi, seyir ve çarpışma önleme (beacon) ışıkları. Motor çalışmadan önce beacon "
             "yakılır.", at(-0.35, 0.35)),
            ("Motor Çalıştırma (Start)", "Motor marş anahtarları. APU havası ile motor döndürülür, uygun devirde yakıt "
             "verilerek motor ateşlenir.", at(0.35, 0.35))]
    return parts, subs


def _side_consoles():
    parts = []
    for s in (-1, 1):
        x = s * 1.3
        parts += [box("panel", (x, 0.35, -0.25), (0.6, 0.7, 1.5)), box("panel_light", (x, 0.71, -0.25), (0.62, 0.02, 1.52)),
                  box("dark", (x, 0.72, 0.2), (0.3, 0.02, 0.3)), box("yellow", (x, 0.735, 0.2), (0.26, 0.012, 0.26)),
                  box("dark", (x - s * 0.05, 0.725, -0.85), (0.35, 0.01, 0.25)),
                  box("led_white", (x - s * 0.05, 0.731, -0.85), (0.3, 0.003, 0.2))]  # document holder
    parts += [cyl("black", (-1.12, 0.76, -0.45), 0.07, 0.03, seg=14), cyl("metal", (-1.12, 0.73, -0.45), 0.02, 0.04, seg=8),
              cyl("led_white", (-1.07, 0.8, -0.45), 0.012, 0.06, seg=8)]
    subs = [("Burun Tekerleği Direksiyonu (Tiller)", "Yerde taksi yaparken burun tekerleğini döndürmek için kullanılan "
             "küçük direksiyon; keskin dönüşlerde dümen pedalı yerine kullanılır.", (-1.12, 0.85, -0.45)),
            ("Oksijen Maskesi", "Sarı kapaklı kutuda hızlı takılan oksijen maskesi. Kabin basıncı kaybında veya duman "
             "durumunda pilot birkaç saniyede takar.", (-1.3, 0.8, 0.2))]
    return parts, subs


OBJECTS = [
    ("panel", "Ana Gösterge Paneli", "Pilotların önündeki ana panel. Her pilotun önünde uçuş ve navigasyon ekranları, "
     "ortada motor ve uyarı ekranı, üstte otopilot paneli bulunur.", _instrument_panel,
     (0, 1.35, 0.35), (0, 1.0, -1.12), (0, 1.15, -1.05)),
    ("pedestal", "Orta Konsol ve Gaz Kolları", "İki pilotun arasındaki konsol: gaz kolları, flap ve hız freni kolları, "
     "uçuş yönetim üniteleri ve telsizler.", _pedestal, (0.35, 1.55, 0.4), (0, 0.75, -0.5), (0, 0.85, -0.3)),
    ("yoke_c", "Kaptan Kumanda Simidi", "Uçağın burnunu yukarı-aşağı (yunuslama) ve sağa-sola yatış hareketini "
     "kontrol eden simit. Kaptan sol koltukta oturur.", lambda: _yoke(-0.55, True),
     (-0.55, 1.2, 0.25), (-0.55, 0.9, -0.9), (-0.55, 1.1, -0.84)),
    ("yoke_f", "İkinci Pilot Kumanda Simidi", "Sağ koltuktaki ikinci pilotun simidi. İki simit mekanik olarak "
     "bağlıdır, biri hareket edince diğeri de hareket eder.", lambda: _yoke(0.55, False),
     (0.55, 1.2, 0.25), (0.55, 0.9, -0.9), (0.55, 1.1, -0.84)),
    ("seat_c", "Kaptan Koltuğu", "Sol koltuk. Pedallara ve ekranlara göre ileri-geri ve yukarı-aşağı ayarlanır; doğru "
     "oturuş göz hizasının ekranlara ve dışarıya uygun olmasını sağlar.", lambda: _seat(-0.55, True),
     (0.15, 1.5, -0.55), (-0.55, 0.7, 0.45), (-0.55, 1.5, 0.5)),
    ("seat_f", "İkinci Pilot Koltuğu", "Sağ koltuk. İkinci pilot (first officer) burada oturur; uçuşu kaptanla "
     "paylaşır ve kontrol listelerini okur.", lambda: _seat(0.55, False),
     (-0.15, 1.5, -0.55), (0.55, 0.7, 0.45), (0.55, 1.5, 0.5)),
    ("overhead", "Üst Panel (Overhead)", "Tavandaki panel: yakıt, hidrolik, elektrik, aydınlatma ve motor çalıştırma "
     "sistemlerinin anahtarları. Uçuş öncesi kontrol buradan başlar.", _overhead,
     (0, 1.3, 0.7), (0, 1.95, -0.6), (0, 1.9, -0.3)),
    ("side", "Yan Konsol", "Pilotların yanındaki konsollar: burun tekerleği direksiyonu, oksijen maskesi ve doküman "
     "tutucu.", _side_consoles, (-0.35, 1.45, 0.6), (-1.25, 0.7, -0.3), (-1.3, 0.9, -0.25)),
]


def build(log=print):
    """Returns (groups, palette, room, placements, objects) like lowpoly.build_scene, plus fixed cameras."""
    pal = _materials()
    groups = [("Kokpit", _shell())]
    placements, objects = [], []
    for i, (key, title, desc, builder, eye, target, anchor) in enumerate(OBJECTS):
        parts, subs = builder()
        groups.append((title, parts))
        objects.append({"title": title, "description": desc, "kind": "cockpit_" + key})
        placements.append({"i": i, "kind": "cockpit_" + key, "title": title, "w": 0.5, "d": 0.5,
                           "centre": np.array([anchor[0], anchor[2]]), "anchor_y": anchor[1], "facing": np.array([0.0, 1.0]),
                           "eye": np.array(eye, float), "target": np.array(target, float),
                           "subs_world": [(t, d, np.array(p, float)) for t, d, p in subs]})
    log(f"  cockpit modelled: {len(placements)} sections, "
        f"{sum(len(p['subs_world']) for p in placements)} sub-parts")
    room = {"half": (1.6, 1.7), "ceiling": 2.1, "camera": np.array([0.0, 1.5, 1.2]),
            "overview": ((0.0, 1.62, 1.45), (0.0, 1.05, -1.3), 75)}
    return groups, pal, room, placements, objects
