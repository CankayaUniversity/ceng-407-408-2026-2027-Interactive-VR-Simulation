"""Tests for video2scene.light. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_light"""
from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from tests.fake_video_tools import write_model  # noqa: E402
from video2scene import light  # noqa: E402


def _lin_to_srgb(v: np.ndarray) -> np.ndarray:
    return np.where(v <= 0.0031308, v * 12.92, 1.055 * np.power(np.maximum(v, 1e-9), 1.0 / 2.4) - 0.055)


def _srgb_to_lin(u8: np.ndarray) -> np.ndarray:
    u = u8.astype(np.float64) / 255.0
    return np.where(u <= 0.04045, u / 12.92, ((u + 0.055) / 1.055) ** 2.4)


class LightTests(unittest.TestCase):
    def test_correct_equalizes_frame_brightness_and_white_balance(self):
        with tempfile.TemporaryDirectory(prefix="vid-light-") as tmp:
            dataset = Path(tmp) / "dataset"
            img_dir = dataset / "images"
            sparse_dir = dataset / "sparse"
            img_dir.mkdir(parents=True)

            rng = np.random.default_rng(7)
            h, w = 240, 320
            # Mid-tone textured linear image so scaling by 0.6..1.4 stays away from clipping/dark thresholds.
            base_lin = rng.uniform(0.20, 0.45, size=(h, w, 3)).astype(np.float64)
            base_lin = cv2.GaussianBlur(base_lin, (0, 0), 2.0)

            xs = rng.uniform(20, w - 20, size=250)
            ys = rng.uniform(20, h - 20, size=250)
            xy = np.column_stack((xs, ys))
            pids = np.arange(1, len(xs) + 1, dtype=np.int64)

            warm = np.linspace(1.2, 0.8, 12)  # the phone drifts from a warm to a cold picture while it gets brighter
            factors = np.linspace(0.6, 1.4, 12)[:, None] * np.stack([warm, np.ones(12), 1 / warm], axis=1)
            cameras = {1: {"model": 1, "w": w, "h": h, "par": (400.0, 400.0, w / 2.0, h / 2.0)}}
            images: dict[int, dict] = {}
            tracks: list[list[tuple[int, int]]] = [[] for _ in range(len(xs))]

            before_means = []
            for j, factor in enumerate(factors):
                iid = j + 1
                name = f"f{j:04d}.jpg"
                scaled = np.clip(base_lin * factor, 0.0, 1.0)
                u8 = np.clip(_lin_to_srgb(scaled) * 255.0 + 0.5, 0, 255).astype(np.uint8)
                cv2.imwrite(str(img_dir / name), u8[:, :, ::-1], [cv2.IMWRITE_JPEG_QUALITY, 97])
                before_means.append(float(_srgb_to_lin(cv2.imread(str(img_dir / name))[:, :, ::-1]).mean()))
                images[iid] = {
                    "q": np.array([1.0, 0.0, 0.0, 0.0]),
                    "t": np.zeros(3),
                    "camera": 1,
                    "name": name,
                    "xy": xy,
                    "pid": pids,
                }
                for p_idx in range(len(xs)):
                    tracks[p_idx].append((iid, p_idx))

            points = [
                (int(pids[i]), (float(i), 0.0, 1.0), (128, 128, 128), 0.2, tracks[i])
                for i in range(len(xs))
            ]
            write_model(sparse_dir, cameras, images, points)

            self.assertGreater(max(before_means) / min(before_means) - 1.0, 0.40)

            logs: list[str] = []
            light.correct(dataset, logs.append)
            self.assertEqual(len(logs), 1)

            after_means = []
            for j in range(len(factors)):
                img = cv2.imread(str(img_dir / f"f{j:04d}.jpg"))[:, :, ::-1]
                after_means.append(_srgb_to_lin(img).mean(axis=(0, 1)))

            spread = np.ptp(after_means, axis=0) / np.mean(after_means, axis=0)  # red, green, blue
            self.assertLess(spread.max(), 0.04)


if __name__ == "__main__":
    unittest.main()
