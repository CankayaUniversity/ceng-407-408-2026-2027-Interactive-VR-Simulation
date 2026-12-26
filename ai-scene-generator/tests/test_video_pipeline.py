"""Tests for video2scene.pipeline with fake COLMAP/Brush. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_pipeline"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from tests.test_video_frames import _make_video  # noqa: E402
from tests.test_video_tools import _pid_alive  # noqa: E402
from tools import check_project  # noqa: E402
from video2scene import pipeline  # noqa: E402
from video2scene.tools import PathError, Tools  # noqa: E402

FAKE = str(Path(__file__).resolve().parent / "fake_video_tools.py")
FAKE_TOOLS = Tools(colmap=[sys.executable, FAKE, "colmap"], brush=[sys.executable, FAKE, "brush"])


class PipelineTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory(prefix="vid-pipe-")
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)
        self.video = self.root / "walk.avi"
        _make_video(self.video, 60)
        self.events: list[dict] = []
        env = mock.patch.dict(os.environ, {"FAKE_STATE": str(self.root / "state")})
        env.start()
        self.addCleanup(env.stop)

    def go(self, video=None, tools=FAKE_TOOLS, title="My room") -> int:
        return pipeline.run(video or self.video, title, self.events.append, tools=tools, jobs_dir=self.root / "jobs",
                            projects_dir=self.root / "projects", steps=5000)

    def kinds(self) -> list[str]:
        return [e["type"] for e in self.events]

    def test_success_events_files_and_cleanup(self):
        self.assertEqual(self.go(), 0)
        self.assertEqual(self.kinds()[0], "started")
        self.assertEqual(self.kinds()[-1], "result")
        self.assertNotIn("error", self.kinds())
        shots = [e for e in self.events if e["type"] == "stage_shot"]
        self.assertEqual([e["stage"] for e in shots], [1, 2, 3, 4, 5])
        for e in shots:
            self.assertEqual(e["voice"], "")
            self.assertTrue(Path(e["path"]).is_file(), e["path"])
        # each narration line comes at the START of its step: voice n sits before stage_shot n and after stage_shot n-1
        order = [(e["type"], e.get("stage")) for e in self.events if e["type"] in ("voice", "stage_shot")]
        self.assertEqual(order, [x for n in range(1, 6) for x in (("voice", None), ("stage_shot", n))])
        values = [e["value"] for e in self.events if e["type"] == "progress"]
        self.assertEqual(values, sorted(values))
        self.assertGreater(values[-1], 0.95)
        result = self.events[-1]
        self.assertEqual((result["mode"], result["title"]), ("video", "My room"))
        self.assertNotIn("job_dir", result)
        project = Path(result["studio_dir"])
        self.assertEqual(project.parent, self.root / "projects")
        meta = json.loads((project / "project.json").read_text(encoding="utf-8"))
        self.assertEqual(meta["formatVersion"], 2)
        self.assertTrue((project / meta["splatFile"]).is_file() and (project / meta["modelFile"]).is_file())
        check_project.check(project)
        self.assertEqual(Path(result["preview_path"]), project / "thumbnail.jpg")
        self.assertTrue((project / "thumbnail.jpg").is_file())
        work = next((self.root / "jobs").glob("video-*"))
        for part in ("frames", "colmap", "brush"):
            self.assertFalse((work / part).exists(), part)

    def test_size_comes_from_the_phone_height(self):
        # The fake room is in metres and its phone is at 1.5 m. Its bed is wider than its floor and it has no ceiling.
        self.assertEqual(self.go(), 0)
        made = json.loads((Path(self.events[-1]["studio_dir"]) / "conversion.json").read_text(encoding="utf-8"))["alignment"]
        self.assertAlmostEqual(made["scale"], 1.0, delta=0.02)
        self.assertAlmostEqual(made["t"][1], 0.0, delta=0.03)

    def test_empty_title_gets_default_name(self):
        self.assertEqual(self.go(title="  "), 0)
        self.assertEqual(self.events[-1]["title"], "Captured room")

    def test_too_few_frames_placed_gives_message_and_no_room_and_keeps_files(self):
        with mock.patch.dict(os.environ, {"FAKE_PLACED": "0.4"}):
            self.assertEqual(self.go(), 1)
        self.assertEqual(self.kinds()[-1], "error")
        self.assertIn("Only 40 %", self.events[-1]["message"])
        self.assertNotIn("result", self.kinds())
        self.assertFalse((self.root / "projects").exists() and any((self.root / "projects").iterdir()))
        work = next((self.root / "jobs").glob("video-*"))
        self.assertTrue((work / "frames").is_dir() and (work / "colmap").is_dir())

    def test_a_broken_path_is_tried_again_with_more_frames_without_asking(self):
        real, counts, runs = pipeline.choose, [], []

        def choose(video, out, count=None):
            counts.append(count)
            return real(video, out, None)

        first = pipeline.colmap.run

        def run(*args, **kwargs):
            runs.append(kwargs.get("part"))
            if len(runs) == 1:
                raise PathError("The floor could not be found.")
            return first(*args, **kwargs)

        with mock.patch.object(pipeline, "choose", choose), mock.patch.object(pipeline.colmap, "run", run):
            self.assertEqual(self.go(), 0)
        self.assertEqual(counts, [None, pipeline.MOST])
        self.assertEqual(runs, [False, True])
        self.assertEqual(self.kinds()[-1], "result")

    def test_next_build_removes_what_a_failure_left(self):
        with mock.patch.dict(os.environ, {"FAKE_PLACED": "0.4"}):
            self.go()
        self.events.clear()
        self.assertEqual(self.go(), 0)
        self.assertEqual(len(list((self.root / "jobs").glob("video-*"))), 1)

    def test_unreadable_video_and_missing_inputs(self):
        bad = self.root / "bad.mp4"
        bad.write_text("not a video", encoding="utf-8")
        self.assertEqual(self.go(bad), 1)
        self.assertIn("could not be read", self.events[-1]["message"])
        self.events.clear()
        self.assertEqual(self.go(self.root / "nothing.mp4"), 1)
        self.assertIn("not found", self.events[-1]["message"])
        self.events.clear()
        with mock.patch("video2scene.pipeline.find", return_value=None):
            self.assertEqual(self.go(tools=None), 1)
        self.assertIn("Get-VideoTools", self.events[-1]["message"])

    def test_brush_failure_is_an_error_event(self):
        with mock.patch.dict(os.environ, {"FAKE_BRUSH_FAIL": "1"}):
            self.assertEqual(self.go(), 1)
        self.assertIn("Brush stopped", self.events[-1]["message"])

    def test_killing_the_engine_tree_ends_the_child_programs(self):
        code = ("import sys; from pathlib import Path; sys.path.insert(0, sys.argv[1]); from video2scene import pipeline; "
                "from video2scene.tools import Tools; root = Path(sys.argv[2]); "
                "t = Tools(colmap=[sys.executable, sys.argv[3], 'colmap'], brush=[sys.executable, sys.argv[3], 'brush']); "
                "pipeline.run(root / 'walk.avi', 'x', lambda e: None, tools=t, jobs_dir=root / 'jobs', projects_dir=root / 'p')")
        env = {**os.environ, "FAKE_SLEEP": "60"}
        engine = subprocess.Popen([sys.executable, "-c", code, str(ROOT), str(self.root), FAKE], env=env)
        pid_file = self.root / "state" / "pid_global_mapper"
        try:
            deadline = time.monotonic() + 60
            while not pid_file.is_file() and time.monotonic() < deadline:
                time.sleep(0.2)
            self.assertTrue(pid_file.is_file(), "the fake mapper never started")
            child = int(pid_file.read_text(encoding="utf-8"))
            self.assertTrue(_pid_alive(child))
            subprocess.run(["taskkill", "/PID", str(engine.pid), "/T", "/F"], capture_output=True)  # what Studio does on Stop
            engine.wait(timeout=10)
            time.sleep(0.5)
            self.assertFalse(_pid_alive(child))
        finally:
            if engine.poll() is None:
                engine.kill()


if __name__ == "__main__":
    unittest.main()
