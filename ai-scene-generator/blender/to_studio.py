"""Turn the baked living-room GLB into a Workplace Studio project (zones + hotspots).

.venv\\Scripts\\python.exe blender\\to_studio.py [--no-export]

Positions below are Blender coordinates (x right, y into the room, z up) taken from
living_room.py; glTF/Studio uses y-up, so (x, y, z) becomes (x, z, -y).
"""
import re
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import paths  # noqa: E402
from photo2scene.pipeline import _check_and_export, _pose, _sha256, _write_project  # noqa: E402



def g(x, y, z):
    return [x, z, -y]


ID = re.compile(r"^[A-Za-z0-9_-]{1,100}\Z")  # Studio hotspot ids that a revised scene keeps


# title, description, hotspot (Blender xyz), camera eye (Blender xyz), extra sub-hotspots
LIVING_ROOM = [
    ("Kanepe", "Üç kişilik kumaş kanepe. Oturma alanının ana mobilyası; önünde en az 45 cm yürüme boşluğu bırakılır.",
     (-1.75, -0.75, 0.62), (0.55, -1.9, 1.55),
     [("Kırlentler", "Desenli ve düz kırlentler; sırt desteği sağlar, kanepe kolçağına yığılmamalıdır.", (-1.6, -1.25, 0.75))]),
    ("Berjer Koltuk", "Tek kişilik berjer. Pencere ışığını alacak şekilde odanın ortasına dönük yerleştirilmiştir.",
     (1.95, -0.45, 0.62), (0.35, -1.6, 1.5), []),
    ("Orta Sehpa", "İki katlı yuvarlak meşe sehpa. Alt raf dergi ve kitaplar için; köşesiz yapısı çarpma riskini azaltır.",
     (0.15, -0.65, 0.48), (0.15, -2.35, 1.6),
     [("Alt Raf", "Kitap ve dergiler için alt raf; üst yüzeyi boş tutarak düzen sağlanır.", (0.15, -1.1, 0.2))]),
    ("Kitaplık", "Yedi raflı ahşap kitaplık. Devrilmeye karşı duvara sabitlenmelidir; ağır kitaplar alt raflara konur.",
     (-2.32, 1.3, 1.2), (-0.35, 0.35, 1.6),
     [("Duvar Bağlantısı", "Üst rafın arkasındaki sabitleme noktası; deprem güvenliği için L-bağlantı kullanılır.", (-2.38, 1.3, 2.25))]),
    ("Televizyon", "Ayaklı düz ekran televizyon. Ekranın orta noktası oturan kişinin göz hizasına yakın olmalıdır.",
     (-0.63, 1.97, 0.97), (-0.5, -0.1, 1.45),
     [("TV Ünitesi", "Meşe TV ünitesi; açık bölmede oynatıcı, kapaklı bölmede kablolar ve cihazlar durur.", (-0.35, 1.72, 0.4))]),
    ("Raf Ünitesi", "Duvara yaslanan açık raf; dekoratif objeler, çerçeveler ve kitaplar için.",
     (0.95, 2.03, 1.3), (0.85, 0.25, 1.6), []),
    ("Lambader", "Kumaş abajurlu ayaklı lamba. Kablosu yürüme yolundan geçmemeli, devrilmeyecek bir köşede durmalıdır.",
     (-1.35, 1.75, 1.55), (-0.55, 0.25, 1.6), []),
    ("Sehpalı Televizyon", "Üç ayaklı ahşap sehpa üzerindeki ikinci ekran. Ayakları yürüme alanına taşmamalıdır.",
     (1.75, 1.69, 1.6), (1.1, 0.05, 1.6), []),
    ("Saksı Bitkisi", "Pencere önündeki büyük saksı bitkisi; doğal ışık alan köşede durur, haftada bir sulanır.",
     (2.1, 1.45, 0.75), (0.85, 0.3, 1.5), []),
    ("Pencere ve Perdeler", "Arka duvardaki pencere ve tül perdeler; gün ışığını yumuşatır, akşam kapatılarak mahremiyet sağlanır.",
     (-1.55, 2.15, 1.4), (-1.3, 0.1, 1.6), []),
    ("Yan Sehpa", "Kanepe yanındaki metal yan sehpa; okuma lambası ya da kitap için kullanılır.",
     (-2.2, -2.0, 0.66), (-1.1, -2.7, 1.45), []),
]


BEDROOM = [
    ("Çalışma Masası", "Çift monitörlü çalışma masası. Ekranın üst kenarı göz hizasında, klavye dirsek yüksekliğinde olmalıdır.",
     (0.3, 1.87, 0.9), (-0.35, 0.95, 1.5),
     [("Monitörler", "İki monitör; mavi ışığı azaltmak için akşam saatlerinde gece moduna alınmalıdır.", (0.25, 1.99, 1.05)),
      ("Çekmeceler", "Sağdaki çekmece ünitesi; kablolar ve şarj aletleri burada toplanır.", (0.77, 1.52, 0.55))]),
    ("Masaüstü Bilgisayar", "RGB fanlı kasa, ahşap sehpa üzerinde. Havalandırma için arkada en az 10 cm boşluk bırakılır.",
     (1.22, 1.9, 0.85), (0.6, 0.55, 1.4), []),
    ("Ofis Koltuğu", "Tekerlekli ofis koltuğu. Sırtına asılan mont dengeyi bozar; ceket askısı kullanılmalıdır.",
     (0.3, 1.05, 0.7), (0.9, -0.2, 1.4), []),
    ("Elektro Gitar ve Amfi", "Stantta duran elektro gitar ve amfi. Kablosu yürüme yolundan geçmemeli, takılma riski oluşturur.",
     (-1.05, 1.95, 0.7), (-0.4, 0.6, 1.3), []),
    ("Kitaplık", "Açık raflı kitaplık. Devrilmeye karşı duvara sabitlenmeli, ağır eşyalar alt raflara konulmalıdır.",
     (-1.57, 0.85, 1.1), (-0.2, 0.4, 1.55), []),
    ("Dolap", "Lacivert gövdeli tek kapaklı dolap; üzerindeki dosya kutusu düşmeye karşı arkaya itilmelidir.",
     (-1.5, 0.2, 0.9), (-0.2, -0.4, 1.5),
     [("Dosya Kutusu", "Kırmızı dosya kutusu; dolabın üstünde, ön kenardan uzakta durmalıdır.", (-1.42, 0.2, 1.62))]),
    ("Yatak", "Tek kişilik yatak. Başucu tarafı pencereden gelen soğuk havadan uzak tutulmalıdır.",
     (-1.2, -1.15, 0.55), (0.3, -1.6, 1.5), []),
    ("Pencere ve Stor Perde", "Büyük PVC pencere ve fırfırlı stor perde. Gece perdeler kapatılarak ısı kaybı azaltılır.",
     (1.72, 0.15, 1.6), (0.0, 0.15, 1.6), []),
    ("Kalorifer Peteği", "Pencere altındaki panel petek. Önü eşya ile kapatılmamalı, üzerine çamaşır serilmemelidir.",
     (1.65, 0.15, 0.45), (0.3, -0.4, 1.2), []),
    ("Tavan Lambası", "Yuvarlak LED tavan armatürü; odanın genel aydınlatmasını sağlar.",
     (0.1, 0.1, 2.55), (0.1, -1.6, 1.6), []),
]

SCENES = {
    "living_room": dict(glb="living_room.glb", env_id="ai-oturma-odasi-medium-poly", title="Oturma Odası (Medium-poly)",
                        objects=LIVING_ROOM, overview=((0.1, -2.9, 1.45), (0.0, 1.6, 1.0))),
    "bedroom": dict(glb="bedroom.glb", env_id="ai-calisma-odasi-medium-poly", title="Çalışma ve Yatak Odası (Medium-poly)",
                    objects=BEDROOM, overview=((-0.15, -1.95, 1.55), (0.0, 1.5, 0.95))),
}


def project_dict(data, env_id):
    """Overview, zones and hotspots for hotspots.json-shaped data (Blender coordinates, see atelier.py).

    One area per hotspot, its subs in the same area. A hotspot keeps its "id" when the id is valid and not taken
    yet (a revised scene keeps its points); the others get hotspot-n / hotspot-n-k, never an id already in use."""
    pose = _pose(g(*data["overview"]["eye"]), g(*data["overview"]["target"]), 70)
    zones = [{"id": "overview", "title": "Genel bakış", "environmentId": env_id, "order": 0,
              "calibration": "reviewed", "camera": pose}]
    spots = []  # (hotspot without id, wanted id, fallback id)
    for n, h in enumerate(data["hotspots"], start=1):
        zid = f"area-{n}"
        name = h["title"].strip()
        zones.append({"id": zid, "title": name[:100], "environmentId": env_id, "parentZoneId": "overview", "order": n,
                      "calibration": "reviewed", "camera": _pose(g(*h["eye"]), g(*h["position"]), 55)})
        spots.append(({"title": name[:100], "description": h.get("description", "").strip()[:2000], "zoneId": zid,
                       "position": [round(v, 4) for v in g(*h["position"])]}, h.get("id"), f"hotspot-{n}"))
        for k, s in enumerate(h.get("subs", []), start=1):
            spots.append(({"title": s["title"].strip()[:100], "description": s.get("description", "").strip()[:2000],
                           "zoneId": zid, "position": [round(v, 4) for v in g(*s["position"])]},
                          s.get("id"), f"hotspot-{n}-{k}"))
    kept = []
    for _, wanted, _ in spots:
        keep = isinstance(wanted, str) and ID.match(wanted) is not None and wanted not in kept
        kept.append(wanted if keep else None)
    used = {i for i in kept if i}
    hotspots = []
    for (spot, _, fallback), chosen in zip(spots, kept):
        if chosen is None:
            chosen, n = fallback, 2
            while chosen in used:
                chosen, n = f"{fallback}-{n}", n + 1
            used.add(chosen)
        hotspots.append({"id": chosen, **spot})
    return {"title": data["title"].strip()[:100], "overview": pose, "editor": {"zones": zones, "hotspots": hotspots}}


def build(glb, env_id, title, objects, overview, export=True, log=print,
          author="Claude + Blender 5.2 (prosedürel, medium-poly)"):
    """Write output/<env_id>/project.json + the GLB, validate it, and copy it to Studio Projects.

    objects: [(title, description, hotspot xyz, camera eye xyz, [(sub title, sub description, sub xyz), ...]), ...]
    or hotspots.json hotspot dicts (whose ids are kept, see project_dict).
    overview: (eye xyz, target xyz). All coordinates in Blender space (x right, y forward, z up)."""
    spots = [o if isinstance(o, dict) else
             {"title": o[0], "description": o[1], "position": list(o[2]), "eye": list(o[3]),
              "subs": [{"title": t, "description": d, "position": list(q)} for t, d, q in o[4]]} for o in objects]
    scene = project_dict({"title": title, "overview": {"eye": list(overview[0]), "target": list(overview[1])},
                          "hotspots": spots}, env_id)
    zones, hotspots = scene["editor"]["zones"], scene["editor"]["hotspots"]
    glb = Path(glb)
    out_dir = paths.engine_dir("scenes") / env_id
    if out_dir.exists():
        shutil.rmtree(out_dir)
    (out_dir / "assets").mkdir(parents=True)
    sha = _sha256(glb)
    model_file = f"assets/{sha}.glb"
    shutil.copy2(glb, out_dir / model_file)

    _write_project(out_dir, env_id, title, model_file, sha, "spectator", scene["overview"], zones, hotspots,
                   author, "Proje ekibi, CC0 benzeri iç kullanım")
    studio = _check_and_export(out_dir, env_id, model_file, out_dir / model_file, export, log)
    log(f"OK {len(zones)} zones, {len(hotspots)} hotspots -> {studio or out_dir}")
    return out_dir, studio


def from_hotspots_json(path, glb, env_id, export=True, log=print):
    """Build a project from an Atelier job's hotspots.json (see atelier.py); hotspot and sub ids are kept."""
    import json
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    out_dir, studio = build(glb, env_id, data["title"].strip()[:100], data["hotspots"],
                            (data["overview"]["eye"], data["overview"]["target"]), export, log)
    return data, out_dir, studio


def main(scene="living_room", export=True):
    cfg = SCENES[scene]
    build(paths.engine_dir("blender") / cfg["glb"], cfg["env_id"], cfg["title"], cfg["objects"], cfg["overview"], export)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    main(args[0] if args else "living_room", export="--no-export" not in sys.argv)
