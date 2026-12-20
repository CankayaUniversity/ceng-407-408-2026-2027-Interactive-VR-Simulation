"""Tests for video2scene.frames. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_frames"""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from video2scene import frames  # noqa: E402
from video2scene.tools import VideoError  # noqa: E402


def _make_video(path: Path, count: int, every_sharp: int = 3) -> list[np.ndarray]:
    rng = np.random.default_rng(123)
    w, h = 160, 120
    writer = cv2.VideoWriter(str(path), cv2.VideoWriter_fourcc(*"MJPG"), 30.0, (w, h))
    if not writer.isOpened():
        raise RuntimeError("Could not open VideoWriter")
    generated: list[np.ndarray] = []
    try:
        for i in range(count):
            # 4x4 blocks survive MJPG cleanly while giving high Laplacian variance on sharp frames.
            blocks = rng.integers(30, 225, size=(h // 4, w // 4, 3), dtype=np.uint8)
            base = np.repeat(np.repeat(blocks, 4, axis=0), 4, axis=1)
            base[:, :24, 0] = 30 + (2 * i) % 200  # frame index tag that survives blur and MJPG
            if i % every_sharp != 0:
                img = cv2.GaussianBlur(base, (21, 21), 8.0)
            else:
                img = base
            writer.write(img)
            generated.append(img)
    finally:
        writer.release()
    return generated


class FramesTests(unittest.TestCase):
    def test_takes_the_sharpest_frame_and_more_frames_where_the_phone_turns_fast(self):
        # A wide wall filmed for 4 s: the phone stands almost still, then turns past most of the wall in the third second.
        rng = np.random.default_rng(4)
        wall = cv2.resize(rng.integers(30, 225, (30, 400, 3), dtype=np.uint8), (1600, 120), interpolation=cv2.INTER_NEAREST)
        left = np.cumsum(np.where((np.arange(120) >= 60) & (np.arange(120) < 90), 40, 1))
        with tempfile.TemporaryDirectory(prefix="vid-frames-") as tmp:
            video = Path(tmp) / "walk.avi"
            writer = cv2.VideoWriter(str(video), cv2.VideoWriter_fourcc(*"MJPG"), 30.0, (160, 120))
            for i, x in enumerate(left):
                view = wall[:, x:x + 160]
                writer.write(view if i % 2 == 0 else cv2.GaussianBlur(view, (21, 21), 8.0))
            writer.release()
            picked = frames.choose(video, Path(tmp) / "out", count=30)
            self.assertEqual([p.name for p in picked], [f"f{i:04d}.jpg" for i in range(len(picked))])
            self.assertGreaterEqual(len(picked), 20)
            at = []
            for path in picked:
                image = cv2.imread(str(path)).astype(np.float32)
                at.append(int(np.argmin([np.mean((image - wall[:, x:x + 160]) ** 2) for x in left])))
            self.assertTrue(all(i % 2 == 0 for i in at), at)
            fast = sum(60 <= i < 90 for i in at)
            self.assertGreater(fast, len(at) / 3, at)  # a quarter of the time
            self.assertLess(at[0], 30)
            self.assertGreater(at[-1], 89)

    def test_fewer_frames_than_count_keeps_all(self):
        with tempfile.TemporaryDirectory(prefix="vid-short-") as tmp:
            root = Path(tmp)
            video = root / "short.avi"
            _make_video(video, 40, every_sharp=1)
            picked = frames.choose(video, root / "out", count=60)
            self.assertEqual(len(picked), 40)
            self.assertEqual([p.name for p in picked], [f"f{i:04d}.jpg" for i in range(40)])

    def test_unreadable_and_too_short_videos_raise_video_error(self):
        expected = (
            "This video could not be read. Use an MP4 or MOV from the phone's normal camera mode "
            "(not HEVC or HDR video), 30 to 120 seconds long."
        )
        with tempfile.TemporaryDirectory(prefix="vid-bad-") as tmp:
            root = Path(tmp)
            fake_mp4 = root / "not_a_video.mp4"
            fake_mp4.write_text("just some plain text", encoding="utf-8")
            with self.assertRaises(VideoError) as ctx:
                frames.choose(fake_mp4, root / "out1", count=30)
            self.assertEqual(str(ctx.exception), expected)

            short_vid = root / "tiny.avi"
            _make_video(short_vid, 15, every_sharp=1)
            with self.assertRaises(VideoError) as ctx2:
                frames.choose(short_vid, root / "out2", count=30)
            self.assertEqual(str(ctx2.exception), expected)


if __name__ == "__main__":
    unittest.main()
