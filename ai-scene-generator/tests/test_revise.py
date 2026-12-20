"""Revise: change a saved scene with a request or new photos. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_revise"""
import json
import os
import shutil
import struct
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import paths  # noqa: E402
from web import atelier, engine, jobs, revise  # noqa: E402

sys.path.insert(0, str(atelier.KIT))  # the same way atelier.run imports it
import to_studio  # noqa: E402


def pose(position, target, fov=55.0):
    return {"position": position, "target": target, "fovDegrees": fov}


SAMPLE_PROJECT = {
    "formatVersion": 1, "id": "ai-oda-atolye-abc123", "title": "Oda", "environmentId": "ai-oda-atolye-abc123",
    "navigationMode": "spectator", "overview": pose([0.0, 1.5, 3.0], [0.0, 1.0, -1.0], 70.0),
    "editor": {
        "zones": [
            {"id": "overview", "title": "Genel bakış", "camera": pose([0.0, 1.5, 3.0], [0.0, 1.0, -1.0], 70.0)},
            {"id": "area-1", "title": "Bed", "parentZoneId": "overview", "camera": pose([1.0, 1.6, 2.0], [1.0, 0.5, 0.0])},
            {"id": "area-2", "title": "Lamp", "parentZoneId": "overview", "camera": pose([-1.0, 1.6, 2.0], [-1.0, 1.0, 0.0])},
        ],
        "hotspots": [
            {"id": "hotspot-1", "title": "Bed", "description": "A bed.", "zoneId": "area-1", "position": [1.0, 0.5, 0.0]},
            {"id": "hotspot-2", "title": "Lamp", "description": "A lamp.", "zoneId": "area-2", "position": [-1.0, 1.0, 0.0]},
            {"id": "hotspot-1-1", "title": "Pillow", "description": "", "zoneId": "area-1", "position": [1.2, 0.7, 0.1]},
        ],
    },
}

PREVIOUS = {
    "navigationMode": "walking",
    "equipment": [{"id": "bed-01", "kind": "bed", "nodeName": "Bed"}],
    "bedTrainings": [{"title": "Raise the head", "patientRequest": "Please", "equipmentId": "bed-01", "targetDegrees": 30}],
    "bedExams": [],
    "editor": {"hotspots": [
        {"id": "h1", "title": "Bed", "targetNode": "Bed", "targetPosition": [0.0, 0.5, 0.0], "video": {"file": "v.mp4"}},
        {"id": "h2", "title": "Monitor", "targetNode": "Bed", "position": [0.0, 0.0, 0.0]},
        {"id": "h3", "title": "Old lamp"},
    ]},
}

REVISED = {
    "navigationMode": "spectator", "equipment": [], "bedTrainings": [],
    "editor": {"hotspots": [
        {"id": "h1", "title": "Bed"}, {"id": "h2", "title": "Monitor"}, {"id": "hotspot-9", "title": "New lamp"},
    ]},
}


class ReviseTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="revise-test-"))
        self.project_dir = self.tmp / "Projects" / "oda"
        (self.project_dir / "source").mkdir(parents=True)
        (self.project_dir / "project.json").write_text(json.dumps(SAMPLE_PROJECT), encoding="utf-8")
        Image.new("RGB", (64, 48), (200, 120, 40)).save(self.project_dir / "source" / "photo.jpg")
        (self.project_dir / "source" / "scene.py").write_text("# the scene\n", encoding="utf-8")
        self.extra_photo = self.tmp / "close-up.png"
        Image.new("RGB", (40, 40), (10, 20, 30)).save(self.extra_photo)
        self.jobs = self.tmp / "jobs"
        self.empty_project = self.tmp / "Projects" / "empty"
        self.empty_project.mkdir(parents=True)
        (self.empty_project / "project.json").write_text(json.dumps(SAMPLE_PROJECT), encoding="utf-8")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_points_round_trip_between_studio_and_blender(self):
        for p in ([1.0, 2.0, 3.0], [-0.5, 1.6, 4.2]):
            self.assertEqual(to_studio.g(*revise.to_blender(p)), p)

    def test_current_points_group_by_area_and_keep_ids(self):
        pts = revise.current_points(SAMPLE_PROJECT)
        self.assertEqual([h["id"] for h in pts["hotspots"]], ["hotspot-1", "hotspot-2"])
        self.assertEqual(pts["hotspots"][0]["subs"][0]["id"], "hotspot-1-1")
        self.assertEqual(pts["hotspots"][0]["eye"], revise.to_blender(SAMPLE_PROJECT["editor"]["zones"][1]["camera"]["position"]))
        self.assertEqual(pts["hotspots"][0]["position"], revise.to_blender([1.0, 0.5, 0.0]))
        self.assertEqual(pts["overview"]["eye"], revise.to_blender(SAMPLE_PROJECT["overview"]["position"]))
        self.assertEqual((pts["title"], pts["summary"]), ("Oda", ""))

    def test_points_keep_their_text_as_corrected_in_studio(self):
        # Text fixed by hand in Studio goes to Claude as it is, and the brief says to keep it unless asked.
        project = json.loads(json.dumps(SAMPLE_PROJECT))
        project["editor"]["hotspots"][0].update(title="Hasta yatağı", description="Yatak başı 30° kalkık olmalı.")
        project["editor"]["hotspots"][2]["description"] = "Yastık kılıfı her hastada değişir."
        main = revise.current_points(project)["hotspots"][0]
        self.assertEqual((main["title"], main["description"]), ("Hasta yatağı", "Yatak başı 30° kalkık olmalı."))
        self.assertEqual(main["subs"][0]["description"], "Yastık kılıfı her hastada değişir.")
        (self.project_dir / "project.json").write_text(json.dumps(project, ensure_ascii=False), encoding="utf-8")
        work = revise.prepare("abc123def460", self.project_dir, [], "", jobs_root=self.jobs)
        sent = json.loads((work / "current_points.json").read_text(encoding="utf-8"))["hotspots"][0]
        self.assertEqual(sent["title"], "Hasta yatağı")
        self.assertIn("change a point only when the request asks for it", revise.brief("", has_scene=True))

    def test_points_without_an_area_look_from_the_overview(self):
        project = json.loads(json.dumps(SAMPLE_PROJECT))
        project["editor"]["hotspots"][1]["zoneId"] = None
        pts = revise.current_points(project)
        self.assertEqual(pts["hotspots"][1]["eye"], revise.to_blender(project["overview"]["position"]))

    def test_source_photos_in_order_and_stop_at_a_gap(self):
        source = self.project_dir / "source"
        Image.new("RGB", (8, 8)).save(source / "photo-2.png")
        Image.new("RGB", (8, 8)).save(source / "photo-4.jpg")
        self.assertEqual([p.name for p in revise.source_photos(self.project_dir)], ["photo.jpg", "photo-2.png"])

    def test_prepare_seeds_the_job_folder(self):
        work = revise.prepare("abc123def456", self.project_dir, [self.extra_photo], "Add a lamp", jobs_root=self.jobs)
        for name in ("photo.jpg", "photo-2.jpg", "scene.py", "request.txt", "current_points.json", "revise.json", "atelier.py"):
            self.assertTrue((work / name).is_file(), name)
        self.assertTrue((work / "stages").is_dir())
        self.assertEqual((work / "scene.py").read_bytes(), (self.project_dir / "source" / "scene.py").read_bytes())
        self.assertEqual((work / "request.txt").read_text(encoding="utf-8"), "Add a lamp")
        with Image.open(work / "photo-2.jpg") as photo:
            self.assertEqual(photo.size, (40, 40))
        self.assertEqual(json.loads((work / "current_points.json").read_text(encoding="utf-8")), revise.current_points(SAMPLE_PROJECT))
        record = json.loads((work / "revise.json").read_text(encoding="utf-8"))
        self.assertEqual((record["project"], record["title"]), (str(self.project_dir.resolve()), "Oda"))

    def test_prepare_without_scene_py_builds_from_photos(self):
        (self.project_dir / "source" / "scene.py").unlink()
        work = revise.prepare("abc123def457", self.project_dir, [], "", jobs_root=self.jobs)
        self.assertFalse((work / "scene.py").exists())
        self.assertIn("from all the photos", revise.brief("", has_scene=False))
        self.assertNotIn("from all the photos", revise.brief("", has_scene=True))
        self.assertIn("current_points.json", revise.brief("Add a lamp", has_scene=True))

    def test_prepare_requires_a_source_photo(self):
        shutil.rmtree(self.project_dir / "source")
        with self.assertRaisesRegex(ValueError, "no source photo"):
            revise.prepare("abc123def458", self.project_dir, [], "x", jobs_root=self.jobs)

    def test_carry_over_keeps_studio_data_and_reports_dropped_points(self):
        merged, dropped = revise.carry_over(PREVIOUS, REVISED)
        self.assertEqual(merged["equipment"], PREVIOUS["equipment"])
        self.assertEqual(merged["bedTrainings"], PREVIOUS["bedTrainings"])
        self.assertEqual(merged["bedExams"], [])
        self.assertEqual(merged["navigationMode"], "walking")
        h1 = next(h for h in merged["editor"]["hotspots"] if h["id"] == "h1")
        self.assertEqual((h1["targetNode"], h1["targetPosition"]), ("Bed", [0.0, 0.5, 0.0]))
        self.assertNotIn("video", h1)
        self.assertEqual(next(h for h in merged["editor"]["hotspots"] if h["id"] == "h2")["targetNode"], "Bed")
        self.assertNotIn("targetNode", next(h for h in merged["editor"]["hotspots"] if h["id"] == "hotspot-9"))
        self.assertEqual(dropped, ["Old lamp"])
        self.assertNotIn("targetNode", REVISED["editor"]["hotspots"][0])  # the input is not changed

    def test_studio_export_keeps_valid_ids(self):
        data = {"title": "T", "overview": {"eye": [0, -5, 2], "target": [0, 0, 1]}, "hotspots": [
            {"id": "h1", "title": "A", "description": "a", "position": [0, 0, 1], "eye": [0, -2, 1.6]},
            {"id": "bad id!", "title": "B", "description": "b", "position": [1, 0, 1], "eye": [1, -2, 1.6]},
            {"title": "C", "description": "c", "position": [2, 0, 1], "eye": [2, -2, 1.6]}]}
        ids = [h["id"] for h in to_studio.project_dict(data, "env-x")["editor"]["hotspots"]]
        self.assertEqual(ids, ["h1", "hotspot-2", "hotspot-3"])

    def test_studio_export_never_repeats_an_id(self):
        data = {"title": "T", "overview": {"eye": [0, -5, 2], "target": [0, 0, 1]}, "hotspots": [
            {"title": "A", "description": "a", "position": [0, 0, 1], "eye": [0, -2, 1.6],
             "subs": [{"id": "h1", "title": "A1", "position": [0, 0, 1.2]}]},
            {"id": "hotspot-1", "title": "B", "description": "b", "position": [1, 0, 1], "eye": [1, -2, 1.6],
             "subs": [{"id": "h1", "title": "B1", "position": [1, 0, 1.2]}]}]}
        result = to_studio.project_dict(data, "env-x")
        ids = [h["id"] for h in result["editor"]["hotspots"]]
        self.assertEqual(len(ids), len(set(ids)))
        self.assertEqual(ids[1:3], ["h1", "hotspot-1"])
        self.assertTrue(all(to_studio.ID.match(i) for i in ids))
        zones = {z["id"]: z for z in result["editor"]["zones"]}
        self.assertEqual(zones["area-2"]["title"], "B")
        self.assertEqual(result["overview"], zones["overview"]["camera"])

    def test_engine_rejects_a_project_without_source_photo(self):
        events = []
        with mock.patch.object(engine, "send", events.append):
            code = engine.main(["revise", "--project", str(self.empty_project)])
        self.assertEqual(code, 1)
        self.assertEqual(events[-1]["type"], "error")
        self.assertEqual(events[-1]["message"], "This scene has no source photo.")

    def test_engine_checks_the_new_photos_before_atelier(self):
        bad = self.tmp / "notes.jpg"
        bad.write_text("not a photo", encoding="utf-8")
        for photos, message in (([str(bad)], "is not a photo"), ([str(self.tmp / "missing.jpg")], "Photo not found"),
                                ([str(self.extra_photo)] * 4, "At most three")):
            events = []
            with mock.patch.object(engine, "send", events.append), mock.patch.object(atelier, "probe") as probe:
                args = ["revise", "--project", str(self.project_dir)]
                for p in photos:
                    args += ["--photo", p]
                code = engine.main(args)
            self.assertEqual((code, events[-1]["type"]), (1, "error"))
            self.assertIn(message, events[-1]["message"])
            probe.assert_not_called()

    def test_revise_writes_only_inside_workspace(self):
        ws = self.tmp / "ws"
        output_root = ROOT / "output"

        def snapshot(folder: Path) -> set[str]:
            if not folder.exists():
                return set()
            return {p.relative_to(folder).as_posix() for p in folder.rglob("*")}

        def minimal_glb() -> bytes:
            payload = json.dumps({"asset": {"version": "2.0"}, "nodes": []}).encode("utf-8")
            payload += b" " * ((4 - len(payload) % 4) % 4)
            header = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(payload) + 8)
            return header + struct.pack("<II", len(payload), 0x4E4F534A) + payload + struct.pack("<II", 0, 0x004E4942)

        before_output = snapshot(output_root)
        before_project = snapshot(self.project_dir)

        def fake_drive(work: Path, _brief, _job, _log, _progress):
            (work / "scene.blend").write_bytes(b"blend")
            Image.new("RGB", (32, 24), (80, 90, 100)).save(work / "stages" / "7.jpg")
            (work / "hotspots.json").write_text(json.dumps({
                "title": "Oda",
                "summary": "",
                "overview": {"eye": [0.0, -3.0, 1.5], "target": [0.0, 0.0, 1.0]},
                "hotspots": [{"id": "hotspot-1", "title": "Bed", "description": "A bed.",
                              "position": [1.0, 0.0, 0.5], "eye": [1.0, -2.0, 1.6]}],
            }), encoding="utf-8")
            return {"num_turns": 1, "duration_ms": 1000}

        def fake_bake(cmd, **_kwargs):
            Path(cmd[-1]).write_bytes(minimal_glb())
            return mock.Mock(returncode=0, stdout="", stderr="")

        with mock.patch.dict(os.environ, {"BITIRME_WORKSPACE": str(ws)}, clear=False):
            os.environ.pop("WORKPLACE_STUDIO_DATA", None)
            os.environ.pop("WORKPLACE_STUDIO_PROJECTS", None)

            prep_dir = revise.prepare("prep12345678", self.project_dir, [self.extra_photo], "Add a chair")
            self.assertEqual(prep_dir, paths.engine_dir("jobs") / "prep12345678")
            self.assertIn(ws.resolve(), prep_dir.resolve().parents)

            job = jobs.Job(self.project_dir / "source" / "photo.jpg", "Add a lamp",
                           {"mode": "atelier", "revise": True, "project": str(self.project_dir),
                            "photos": [str(self.extra_photo)]})
            with mock.patch.object(atelier, "drive_claude", side_effect=fake_drive), \
                    mock.patch.object(atelier.subprocess, "run", side_effect=fake_bake):
                result = revise.run(job, lambda *_args: None, lambda *_args: None)

        self.assertEqual(snapshot(output_root), before_output)
        self.assertEqual(snapshot(self.project_dir), before_project)
        self.assertIn(ws.resolve(), Path(result["job_dir"]).resolve().parents)
        self.assertIn(ws.resolve(), Path(result["studio_dir"]).resolve().parents)
        self.assertTrue((ws / "engine" / "scenes" / result["env_id"] / "project.json").is_file())
        self.assertTrue((ws / "studio" / "Projects" / result["env_id"] / "project.json").is_file())
        ws_files = [p for p in ws.rglob("*") if p.is_file()]
        self.assertTrue(ws_files)
        allowed = (ws / "engine" / "jobs", ws / "engine" / "scenes", ws / "studio" / "Projects")
        for f in ws_files:
            self.assertTrue(any(root in f.parents for root in allowed), f)


if __name__ == "__main__":
    unittest.main()
