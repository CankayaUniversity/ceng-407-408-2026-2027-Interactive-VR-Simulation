"""Tests for the build-window pictures of a video job. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_shots"""
from __future__ import annotations

import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from tests.test_video_frames import _make_video  # noqa: E402
from tests.test_video_pipeline import FAKE_TOOLS  # noqa: E402
from video2scene import pipeline, shots  # noqa: E402


def _splats(n=4000):
    rng = np.random.default_rng(1)
    s = {k: rng.normal(0, 1, n).astype(np.float32) for k in ("x", "y", "z", "f_dc_0", "f_dc_1", "f_dc_2")}
    s["y"] *= 0.2  # thin up axis
    s["opacity"] = np.full(n, 2.0, np.float32)
    for i in range(3):
        s[f"scale_{i}"] = np.full(n, np.log(0.02), np.float32)
    return s


class ShotsTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory(prefix="vid-shots-")
        self.addCleanup(self._tmp.cleanup)
        self.root = Path(self._tmp.name)

    def size(self, path: Path):
        return cv2.imread(str(path)).shape[:2]

    def test_pictures_are_made_from_synthetic_inputs(self):
        video = self.root / "walk.avi"
        _make_video(video, 30)
        self.assertIsNotNone(shots.middle_frame(video, self.root / "0.jpg"))
        self.assertIsNone(shots.middle_frame(self.root / "missing.avi", self.root / "x.jpg"))
        frames = []
        for i in range(20):
            frames.append(self.root / f"{i}.png")
            cv2.imwrite(str(frames[-1]), np.full((48, 64, 3), i * 10, np.uint8))
        h, w = self.size(shots.sheet(frames, self.root / "1.jpg"))
        self.assertEqual((h // 3, w // 4), (180, 240))  # 4 x 3 tiles
        pts = np.random.default_rng(2).normal(0, 1, (500, 2))
        t = np.linspace(0, 6, 60)
        shots.route(pts, np.column_stack([np.cos(t), np.sin(t)]), self.root / "2.jpg")
        self.assertEqual(self.size(self.root / "2.jpg"), (shots.H, shots.W))
        cam = {"R": np.eye(3), "t": np.array([0.0, 0.0, 5.0]), "f": 500.0, "w": 640, "h": 480}
        shots.cloud(_splats(), self.root / "3.jpg", cam)
        image = cv2.imread(str(self.root / "3.jpg"))
        self.assertEqual(image.shape[:2], (600, 800))  # the camera's 640 x 480 shape, fitted into 960 x 600
        self.assertGreater(int(image.max(axis=2).astype(int).std()), 5)  # not an empty picture

    def test_the_camera_follows_the_room_alignment(self):
        cam = {"R": np.eye(3), "t": np.array([0.0, 0.0, 5.0]), "f": 500.0, "w": 640, "h": 480}
        turn = np.array([[0.0, -1, 0], [1, 0, 0], [0, 0, 1]])  # a quarter turn about z, scale 2, shifted
        info = {"R": turn, "scale": 2.0, "t": [1.0, 2.0, 3.0]}
        near, far = shots.moved(cam, info), cam
        point = np.array([0.3, -0.2, 1.0])
        moved_point = 2.0 * (turn @ point + info["t"])
        a, b = far["R"] @ point + far["t"], near["R"] @ moved_point + near["t"]
        np.testing.assert_allclose(a[:2] / a[2], b[:2] / b[2], atol=1e-9)  # same pixel before and after

    def test_the_pipeline_sends_pictures_and_captions(self):
        video = self.root / "walk.avi"
        _make_video(video, 60)
        events: list[dict] = []

        def run_then_tick(cmd, log_path, env=None, tick=None, every=5.0):
            rc = subprocess.run(cmd, env={**os.environ, **(env or {})}).returncode
            for _ in range(2 if tick else 0):  # the real loop ticks every few seconds: the first sees a new checkpoint, the second draws it
                tick()
            return rc

        with mock.patch.dict(os.environ, {"FAKE_STATE": str(self.root / "state")}), \
                mock.patch("video2scene.tools.run", run_then_tick):
            code = pipeline.run(video, "My room", events.append, tools=FAKE_TOOLS, jobs_dir=self.root / "jobs",
                                projects_dir=self.root / "projects", steps=5000)
        self.assertEqual(code, 0)
        pictures = [e for e in events if e["type"] == "picture"]
        self.assertEqual([(e["stage"], e["caption"]) for e in pictures],
                         [(1, ""), (3, "Room preview, 2,500 of 5,000 steps")])
        shots_ = [e for e in events if e["type"] == "stage_shot"]
        self.assertTrue(shots_[0]["caption"].endswith(" frames chosen"))
        self.assertRegex(shots_[1]["caption"], r"^Camera path: \d+ of \d+ frames placed$")
        self.assertEqual([e["caption"] for e in shots_[2:]], ["Room built", "Room cleaned up", "Scene ready"])
        # a picture comes before the stage_shot of its step, and the preview file is gone after it was drawn
        kinds = [(e["type"], e.get("stage")) for e in events if e["type"] in ("picture", "stage_shot")]
        self.assertLess(kinds.index(("picture", 3)), kinds.index(("stage_shot", 3)))
        self.assertFalse(list((self.root / "jobs").glob("video-*/brush/room_2500.ply")))


if __name__ == "__main__":
    unittest.main()
