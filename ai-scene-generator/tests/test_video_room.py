"""Size, floor and wall direction of a captured room (video2scene/splat2project.py)."""
from __future__ import annotations

import math
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from video2scene import splat2project as s2p  # noqa: E402
from video2scene.tools import VideoError  # noqa: E402

UNIT = 3.0  # COLMAP's unit is arbitrary: here it is a third of a metre


def _room(floor: bool = True):
    """A 4 x 3 m room whose walls stand 20 degrees from the axes, inside a cloud of big soft splats. Z is up."""
    rng = np.random.default_rng(5)
    n, soft = 240_000, 60_000
    side = rng.integers(0 if floor else 1, 5, n)
    p = rng.uniform((-2, -1.5, 0), (2, 1.5, 2.5), (n, 3))
    for k, (axis, at) in enumerate(((2, 0), (0, -2), (0, 2), (1, -1.5), (1, 1.5))):
        p[side == k, axis] = at
    size = np.full((n + soft, 3), 0.03)
    size[np.arange(n), np.array([2, 0, 0, 1, 1])[side]] = 0.003
    size[n:] = 1.0
    turn = math.radians(20)
    p = p @ np.array([[math.cos(turn), math.sin(turn), 0], [-math.sin(turn), math.cos(turn), 0], [0, 0, 1]])
    p = np.concatenate([p, rng.uniform((-60, -60, 0), (60, 60, 60), (soft, 3))]) * UNIT
    size = np.log(size * UNIT)
    ones = np.ones(n + soft)
    splats = dict(zip(("x", "y", "z", "scale_0", "scale_1", "scale_2"), np.concatenate([p, size], 1).T))
    splats |= {"opacity": np.where(np.arange(n + soft) < n, 2.0, -2.0), "rot_0": ones * math.cos(turn / 2), "rot_1": ones * 0,
               "rot_2": ones * 0, "rot_3": ones * math.sin(turn / 2)}
    angle = np.linspace(0, 2 * math.pi, 100)
    walk = np.stack([np.cos(angle), 0.6 * np.sin(angle), np.full(100, 1.5)], 1) * UNIT
    return splats, side, walk


class AlignTests(unittest.TestCase):
    rough_up = np.array([math.sin(math.radians(4)), 0, math.cos(math.radians(4))])  # what the cameras give is some degrees off

    def test_metres_level_floor_and_walls_along_the_axes(self):
        splats, side, walk = _room()
        r, scale, t, _ = s2p.align(splats, self.rough_up, walk, 1.5)
        self.assertAlmostEqual(scale * UNIT, 1.0, delta=0.01)
        world = scale * (np.stack([splats["x"], splats["y"], splats["z"]], 1)[: len(side)] @ r.T + t)
        self.assertLess(np.abs(world[side == 0, 1]).max(), 0.02)
        for wall in (1, 2, 3, 4):
            self.assertLess(np.ptp(world[side == wall], axis=0)[[0, 2]].min(), 0.12, wall)

    def test_a_video_without_the_floor_says_so(self):
        splats, _, walk = _room(floor=False)
        with self.assertRaisesRegex(VideoError, "floor"):
            s2p.align(splats, self.rough_up, walk, 1.5)


if __name__ == "__main__":
    unittest.main()
