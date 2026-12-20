"""Tests for video2scene.brush. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_brush"""
from __future__ import annotations

import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from video2scene import brush  # noqa: E402
from video2scene.tools import Tools, VideoError  # noqa: E402

FAKE = str(Path(__file__).resolve().parent / "fake_video_tools.py")


def _tools() -> Tools:
    return Tools(
        colmap=[sys.executable, FAKE, "colmap"],
        brush=[sys.executable, FAKE, "brush"],
    )


class BrushTests(unittest.TestCase):
    def test_train_returns_final_ply_and_cleans_checkpoints(self):
        with tempfile.TemporaryDirectory(prefix="vid-brush-") as tmp:
            root = Path(tmp)
            dataset = root / "dataset"
            dataset.mkdir()
            out_dir = root / "brush_out"
            progress: list[float] = []
            logs: list[str] = []

            with mock.patch.dict(os.environ, {"FAKE_STATE": str(root / "state")}, clear=False):
                ply = brush.train(_tools(), dataset, out_dir, steps=10000, on_progress=progress.append, log=logs.append)

            self.assertEqual(ply, out_dir / "room_10000.ply")
            self.assertTrue(ply.is_file())
            self.assertEqual([p.name for p in out_dir.glob("room_*.ply")], ["room_10000.ply"])
            self.assertTrue(progress)
            self.assertEqual(progress[-1], 1.0)
            self.assertEqual(progress, sorted(progress))
            self.assertEqual(len(logs), 2)

    def test_train_failure_raises_video_error(self):
        with tempfile.TemporaryDirectory(prefix="vid-brush-fail-") as tmp:
            root = Path(tmp)
            dataset = root / "dataset"
            dataset.mkdir()
            with mock.patch.dict(
                os.environ,
                {"FAKE_STATE": str(root / "state"), "FAKE_BRUSH_FAIL": "1"},
                clear=False,
            ):
                with self.assertRaises(VideoError) as ctx:
                    brush.train(_tools(), dataset, root / "out", steps=10000, on_progress=lambda _p: None, log=lambda _m: None)
            self.assertIn("Brush stopped before the room was ready", str(ctx.exception))


if __name__ == "__main__":
    unittest.main()
