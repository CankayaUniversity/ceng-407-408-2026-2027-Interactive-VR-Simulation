"""Rebake: an Atelier job becomes a new scene version without Claude. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_rebake"""
import copy
import json
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / "tests"))
sys.path.insert(0, str(ROOT / "tools"))
import rebake_atelier  # noqa: E402
from test_revise import SAMPLE_PROJECT  # noqa: E402


class RebakeTest(unittest.TestCase):
    def test_next_title(self):
        self.assertEqual(rebake_atelier.next_title("Pist 27: Kalkış Öncesi Kokpit", []), "Pist 27: Kalkış Öncesi Kokpit · v2")
        self.assertEqual(rebake_atelier.next_title("X · v2", ["X · v2"]), "X · v3")
        self.assertEqual(rebake_atelier.next_title("X", ["X · v2"]), "X · v3")

    def test_version_project_keeps_points(self):
        project = copy.deepcopy(SAMPLE_PROJECT)
        for zone in project["editor"]["zones"]:
            zone["environmentId"] = project["environmentId"]
        project["editor"]["environmentId"] = project["environmentId"]
        project["editor"]["modelUrl"] = "assets/old.glb"
        project["modelFile"] = "assets/old.glb"
        project["modelSha256"] = "old"
        before = copy.deepcopy(project)
        new = rebake_atelier.version_project(project, "ai-oda-atolye-abc123-v2", "Oda · v2", "assets/new.glb", "new")
        self.assertEqual(project, before)
        self.assertEqual(new["editor"]["hotspots"], before["editor"]["hotspots"])
        self.assertEqual(new["overview"], before["overview"])
        self.assertEqual(new["navigationMode"], before["navigationMode"])
        self.assertEqual(len(new["editor"]["zones"]), len(before["editor"]["zones"]))
        for old_zone, new_zone in zip(before["editor"]["zones"], new["editor"]["zones"]):
            self.assertEqual(new_zone["environmentId"], "ai-oda-atolye-abc123-v2")
            self.assertEqual({**new_zone, "environmentId": None}, {**old_zone, "environmentId": None})
        self.assertEqual((new["id"], new["environmentId"], new["title"]), ("ai-oda-atolye-abc123-v2",) * 2 + ("Oda · v2",))
        self.assertEqual((new["modelFile"], new["modelSha256"]), ("assets/new.glb", "new"))
        self.assertEqual(new["editor"]["environmentId"], "ai-oda-atolye-abc123-v2")
        self.assertEqual(new["editor"]["modelUrl"], "assets/new.glb")

    def test_version_build(self):
        build = {"version": 1, "request": "r", "photos": ["source/photo.jpeg"], "stages": [{"number": 1}],
                 "mode": "atelier", "atelierJob": "j", "derivedFrom": None}
        before = copy.deepcopy(build)
        new = rebake_atelier.version_build(build, "ai-x-atolye-abc123", "2026-12-14T10:00:00Z")
        self.assertEqual(build, before)
        self.assertEqual(new["version"], 2)
        self.assertEqual(new["derivedFrom"], "ai-x-atolye-abc123")
        self.assertEqual(new["createdUtc"], "2026-12-14T10:00:00Z")
        for key in ("request", "photos", "stages", "mode", "atelierJob"):
            self.assertEqual(new[key], build[key])
        self.assertEqual(rebake_atelier.version_build({"version": 4}, "a", "t")["version"], 5)
        self.assertEqual(rebake_atelier.version_build({}, "a", "t")["version"], 2)

    def test_out_must_be_outside_the_job(self):
        with tempfile.TemporaryDirectory() as tmp:
            job = Path(tmp) / "job"
            job.mkdir()
            with self.assertRaises(SystemExit) as caught:
                rebake_atelier.main(["--job", str(job), "--project", str(Path(tmp) / "p"), "--out", str(job / "x")])
            self.assertNotEqual(caught.exception.code, 0)
            self.assertEqual(list(job.iterdir()), [])

    def _fixture(self, tmp):
        """A job, a v1 project and an --out folder, all in temp dirs; returns (job, project_dir, out, studio)."""
        tmp = Path(tmp)
        job = tmp / "job"
        job.mkdir()
        (job / "scene.blend").write_bytes(b"blend")
        project_dir = tmp / "Projects" / SAMPLE_PROJECT["id"]
        (project_dir / "source").mkdir(parents=True)
        (project_dir / "project.json").write_text(json.dumps(SAMPLE_PROJECT), encoding="utf-8")
        (project_dir / "thumbnail.jpg").write_bytes(b"jpg")
        (project_dir / "source" / "scene.py").write_text("# scene\n", encoding="utf-8")
        (project_dir / "source" / "build.json").write_text(json.dumps({"version": 1}), encoding="utf-8")
        studio = tmp / "Studio"
        studio.mkdir()
        return job, project_dir, tmp / "out", studio

    def _args(self, job, project_dir, out, studio):
        return ["--job", str(job), "--project", str(project_dir), "--out", str(out), "--studio", str(studio)]

    def _fake_run(self, args, what):
        if what == "Bake":
            Path(args[-1]).write_bytes(b"glb")

    def test_second_rebake_gets_v3_in_title_and_id(self):
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            earlier = studio / (SAMPLE_PROJECT["id"] + "-v2")
            earlier.mkdir()
            (earlier / "project.json").write_text(json.dumps({"title": "Oda · v2"}), encoding="utf-8")
            with mock.patch.object(rebake_atelier, "run", side_effect=self._fake_run), \
                    mock.patch.object(rebake_atelier.check_project, "check"):
                rebake_atelier.main(self._args(job, project_dir, out, studio))
            new_id = SAMPLE_PROJECT["id"] + "-v3"
            made = json.loads((studio / new_id / "project.json").read_text(encoding="utf-8"))
            self.assertEqual((made["id"], made["title"]), (new_id, "Oda · v3"))
            self.assertTrue((earlier / "project.json").is_file())
            self.assertFalse((studio / (SAMPLE_PROJECT["id"] + "-v2") / "assets").exists())

    def test_first_rebake_stays_v2(self):
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            with mock.patch.object(rebake_atelier, "run", side_effect=self._fake_run), \
                    mock.patch.object(rebake_atelier.check_project, "check"):
                rebake_atelier.main(self._args(job, project_dir, out, studio))
            made = json.loads((studio / (SAMPLE_PROJECT["id"] + "-v2") / "project.json").read_text(encoding="utf-8"))
            self.assertEqual((made["id"], made["title"]), (SAMPLE_PROJECT["id"] + "-v2", "Oda · v2"))

    def _refused(self, argv):
        with mock.patch.object(rebake_atelier, "run") as runner:
            with self.assertRaises(SystemExit) as caught:
                rebake_atelier.main(argv)
        self.assertNotEqual(caught.exception.code, 0)
        runner.assert_not_called()

    def test_existing_destination_is_refused_before_blender(self):
        new_id = SAMPLE_PROJECT["id"] + "-v2"
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            (studio / new_id).mkdir()
            keep = studio / new_id / "keep.txt"
            keep.write_text("mine", encoding="utf-8")
            self._refused(self._args(job, project_dir, out, studio))
            self.assertEqual(keep.read_text(encoding="utf-8"), "mine")
            self.assertEqual([p.name for p in (studio / new_id).iterdir()], ["keep.txt"])
            self.assertFalse(out.exists())
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            (out / new_id).mkdir(parents=True)
            self._refused(self._args(job, project_dir, out, studio))
            self.assertEqual(list((out / new_id).iterdir()), [])
            self.assertFalse((out / "work").exists())

    def test_missing_scene_blend_is_refused_before_blender(self):
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            (job / "scene.blend").unlink()
            self._refused(self._args(job, project_dir, out, studio))
            self.assertFalse(out.exists())

    def test_missing_job_folder_is_refused_before_blender(self):
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            self._refused(self._args(job / "nope", project_dir, out, studio))
            self.assertFalse(out.exists())

    def test_bad_studio_target_is_refused_before_blender(self):
        with tempfile.TemporaryDirectory() as tmp:
            job, project_dir, out, studio = self._fixture(tmp)
            self._refused(self._args(job, project_dir, out, Path(tmp) / "no-such-studio"))
            self.assertFalse(out.exists())


if __name__ == "__main__":
    unittest.main()
