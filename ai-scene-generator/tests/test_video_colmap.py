"""Tests for video2scene.colmap. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_colmap"""
from __future__ import annotations

import os
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from unittest import mock

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from video2scene import colmap  # noqa: E402
from video2scene.tools import Tools, VideoError  # noqa: E402

FAKE = str(Path(__file__).resolve().parent / "fake_video_tools.py")


def _write_frames(frames_dir: Path, count: int) -> None:
    frames_dir.mkdir(parents=True, exist_ok=True)
    img = Image.new("RGB", (320, 240), (120, 140, 160))
    for i in range(count):
        img.save(frames_dir / f"f{i:04d}.jpg", quality=90)


def _tools(plugins: str = "") -> Tools:
    return Tools(
        colmap=[sys.executable, FAKE, "colmap"],
        brush=[sys.executable, FAKE, "brush"],
        colmap_plugins=plugins,
    )


class ColmapTests(unittest.TestCase):
    def test_pairs_count_sorted_unique_and_keyframes(self):
        names = [f"f{i:04d}.jpg" for i in range(300)]
        result = colmap.pairs(names)
        self.assertEqual(len(result), 4829)
        self.assertEqual(result, sorted(set(result)))
        pair_set = set(result)
        keys = [names[i] for i in range(0, 300, 7)]
        for idx_a, a in enumerate(keys):
            for b in keys[idx_a + 1:]:
                self.assertIn((a, b), pair_set)

    def test_run_success_and_qt_plugin_path(self):
        with tempfile.TemporaryDirectory(prefix="vid-colmap-") as tmp:
            root = Path(tmp)
            frames_dir = root / "frames"
            _write_frames(frames_dir, 30)
            state_dir = root / "state"
            plugins_dir = str(root / "qt_plugins")
            progress: list[float] = []
            logs: list[str] = []

            with mock.patch.dict(os.environ, {"FAKE_STATE": str(state_dir)}, clear=False):
                out = colmap.run(_tools(plugins_dir), frames_dir, root / "work", progress.append, logs.append)

            self.assertEqual(out["placed"], 30)
            self.assertEqual(out["total"], 30)
            dataset = out["dataset"]
            self.assertEqual(len(list((dataset / "images").glob("*.jpg"))), 30)
            for bin_name in ("cameras.bin", "images.bin", "points3D.bin"):
                self.assertTrue((dataset / "sparse" / bin_name).is_file())
            log_text = (state_dir / "log.txt").read_text(encoding="utf-8")
            self.assertIn(f"QT_PLUGIN_PATH={plugins_dir}", log_text)
            self.assertEqual(progress[0], 0.0)
            self.assertEqual(progress[-1], 1.0)
            self.assertEqual(progress, sorted(progress))

    def test_feature_extractor_retry_and_exhaustion(self):
        with tempfile.TemporaryDirectory(prefix="vid-colmap-retry-") as tmp:
            root = Path(tmp)
            frames_dir = root / "frames"
            _write_frames(frames_dir, 30)

            state1 = root / "state1"
            with mock.patch.dict(
                os.environ,
                {"FAKE_STATE": str(state1), "FAKE_CRASH_FEATURES": "1"},
                clear=False,
            ):
                out = colmap.run(_tools(), frames_dir, root / "work1", lambda _p: None, lambda _m: None)
            self.assertEqual(out["placed"], 30)
            self.assertEqual(int((state1 / "calls_feature_extractor").read_text(encoding="utf-8")), 2)

            state3 = root / "state3"
            with mock.patch.dict(
                os.environ,
                {"FAKE_STATE": str(state3), "FAKE_CRASH_FEATURES": "3"},
                clear=False,
            ):
                with self.assertRaises(VideoError):
                    colmap.run(_tools(), frames_dir, root / "work3", lambda _p: None, lambda _m: None)
            self.assertEqual(int((state3 / "calls_feature_extractor").read_text(encoding="utf-8")), 3)

    def test_focal_calibration_runs_before_mapper_and_may_fail(self):
        for rc in ("0", "1"):
            with tempfile.TemporaryDirectory(prefix="vid-colmap-calib-") as tmp:
                root = Path(tmp)
                frames_dir = root / "frames"
                _write_frames(frames_dir, 30)
                state = root / "state"
                logs: list[str] = []
                with mock.patch.dict(os.environ, {"FAKE_STATE": str(state), "FAKE_CALIBRATOR_RC": rc}, clear=False):
                    out = colmap.run(_tools(), frames_dir, root / "work", lambda _p: None, logs.append)
                self.assertEqual(out["placed"], 30)
                calls = [line.split()[0] for line in (state / "log.txt").read_text(encoding="utf-8").splitlines()]
                self.assertEqual(calls.index("view_graph_calibrator") + 1, calls.index("global_mapper"))
                self.assertEqual(any("view_graph_calibrator failed" in m for m in logs), rc == "1")

    def test_a_part_that_jumps_away_from_the_walk_is_left_out(self):
        at = np.array([[0.02 * k, 0.0, 0.0] for k in range(100)])
        at[60:70] += [0, 0, 5]  # placed on a second, wrong spot
        images = {k: {"q": np.array([1.0, 0, 0, 0]), "t": -c, "name": f"f{k:04d}.jpg"} for k, c in enumerate(at)}
        self.assertEqual(colmap.steady(images), [f"f{k:04d}.jpg" for k in range(100) if not 60 <= k < 70])

    def test_low_placed_ratio_raises(self):
        with tempfile.TemporaryDirectory(prefix="vid-colmap-low-") as tmp:
            root = Path(tmp)
            frames_dir = root / "frames"
            _write_frames(frames_dir, 30)
            with mock.patch.dict(
                os.environ,
                {"FAKE_STATE": str(root / "state"), "FAKE_PLACED": "0.4"},
                clear=False,
            ):
                with self.assertRaises(VideoError) as ctx:
                    colmap.run(_tools(), frames_dir, root / "work", lambda _p: None, lambda _m: None)
            self.assertIn("Only 40 %", str(ctx.exception))
            self.assertIn("Film again", str(ctx.exception))


if __name__ == "__main__":
    unittest.main()
