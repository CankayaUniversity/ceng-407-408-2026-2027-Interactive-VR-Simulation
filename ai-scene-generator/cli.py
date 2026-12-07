"""Command line: python cli.py foto.jpg --title "Ameliyathane" """
import argparse

from photo2scene.pipeline import run

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description="Fotoğraftan Workplace Studio 3D eğitim ortamı üretir (tamamen yerel).")
    ap.add_argument("photo", nargs="?", default="")
    ap.add_argument("--text", default="", help="Fotoğraf yerine metinden sahne (ör. 'fabrikada CNC makinesi ve robot kollar')")
    ap.add_argument("--title", default="")
    ap.add_argument("--outdoor", action="store_true", help="Dış mekan derinlik modeli")
    ap.add_argument("--no-hotspots", action="store_true", help="Qwen hotspot önerisini atla")
    ap.add_argument("--max-hotspots", type=int, default=6)
    ap.add_argument("--fov", type=float, default=None, help="Yatay görüş açısı (derece); yoksa EXIF/70")
    ap.add_argument("--walking", action="store_true", help="Yürüyüş modunda aç (varsayılan: spectator)")
    ap.add_argument("--no-export", action="store_true", help="Workplace Studio proje klasörüne kopyalama")
    ap.add_argument("--context", default="", help="Ortamın İngilizce tarifi, hotspot doğruluğu için (ör. 'hospital operating room')")
    ap.add_argument("--lowpoly", action="store_true", help="Fotoğraftan modellenmiş low-poly oda üret")
    a = ap.parse_args()
    if a.text:
        from photo2scene.pipeline import run_text
        r = run_text(a.text, a.title, max(a.max_hotspots, 12), "walking" if a.walking else "spectator", not a.no_export)
        print("project.json:", r["studio_dir"] / "project.json" if r["studio_dir"] else r["project"])
        raise SystemExit
    r = run(a.photo, a.title, "outdoor" if a.outdoor else "indoor", not a.no_hotspots, a.max_hotspots, a.fov,
            "walking" if a.walking else "spectator", not a.no_export, context=a.context,
            style="lowpoly" if a.lowpoly else "photo")
    print("project.json:", r["studio_dir"] / "project.json" if r["studio_dir"] else r["project"])
