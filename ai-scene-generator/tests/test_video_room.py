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


def _bedroom(haze: bool, door: bool = False, plain: bool = False):
    """A 4 x 3 m room in metres, y up, with a 0.6 m high bed in one corner (x 2..4, z 0..1.6) and stray splats 3 m outside
    its walls; `door` leaves a 0.8 m gap in the east wall, floor to ceiling; `plain` marks the west wall only above 1.8 m for
    z 1 to 2.4, as a plain white wall is in a scan, and hangs a 0.5 x 0.5 m lamp at 2.1 m in the middle of the room. `haze` fills the air with faint splats as a
    phone video leaves them: opacities spread as in hasan-room-4 (median alpha 0.12, a tenth above 0.35), about 6 splats
    per 10 cm cube, so a cube sums to about 1 and a few to 5 or more."""
    def plane(axis, at, a, b):  # opaque splats every 2 cm on an axis-aligned rectangle
        u, v = np.meshgrid(np.arange(*a, 0.02), np.arange(*b, 0.02), indexing="ij")
        p = np.zeros((u.size, 3))
        p[:, axis], p[:, [i for i in range(3) if i != axis]] = at, np.stack([u.ravel(), v.ravel()], 1)
        return p
    east = [plane(0, 4, (0, 2.6), (0, 2)), plane(0, 4, (0, 2.6), (2.8, 3))] if door else [plane(0, 4, (0, 2.6), (0, 3))]
    west = [plane(0, 0, (0, 2.6), (0, 1)), plane(0, 0, (0, 2.6), (2.4, 3)), plane(0, 0, (1.8, 2.6), (1, 2.4))] if plain else [plane(0, 0, (0, 2.6), (0, 3))]
    lamp = [plane(1, 2.1, (0.75, 1.25), (1.45, 1.95)), plane(1, 2.2, (0.75, 1.25), (1.45, 1.95))] if plain else []
    p = np.concatenate([*west, *lamp, *east, plane(2, 0, (0, 4), (0, 2.6)),
                        plane(2, 3, (0, 4), (0, 2.6)), plane(1, 0.6, (2, 4), (0, 1.6)), plane(2, 1.6, (2, 4), (0, 0.6)),
                        plane(0, 2, (0, 0.6), (0, 1.6)),
                        np.repeat([[-3, 1.05, 1.55], [-3, 1.15, 1.55], [7, 1.05, 1.55], [7, 1.15, 1.55]], 20, axis=0)])
    opacity = np.full(len(p), 2.2)  # alpha 0.9
    if haze:
        rng = np.random.default_rng(7)
        air = rng.uniform((0.1, 0.1, 0.1), (3.9, 2.6, 2.9), (160_000, 3))
        p, opacity = np.concatenate([p, air]), np.concatenate([opacity, rng.normal(-2.0, 1.3, len(air))])
    return {"x": p[:, 0], "y": p[:, 1], "z": p[:, 2], "opacity": opacity}


def _walker(verts, idxs):
    """free(x, z): no collider triangle reaches into a walker standing at (x, z): capsule radius 0.18, from 0.22 to 1.72 m.
    Exact for the voxel faces, which lie in axis planes."""
    t = verts.reshape(-1, 3)[idxs.reshape(-1, 3)]
    lo, hi = t.min(1), t.max(1)
    reach = (lo[:, 1] < 1.72) & (hi[:, 1] > 0.22)
    lo, hi = lo[reach], hi[reach]
    return lambda x, z: not (np.hypot(np.maximum(0, np.maximum(lo[:, 0] - x, x - hi[:, 0])),
                                      np.maximum(0, np.maximum(lo[:, 2] - z, z - hi[:, 2]))) < 0.18).any()


def _reach(verts, idxs, start):
    """Cells (0.1 m apart) a walker reaches from `start` on the floor slab, and the slab (x0, x1, z0, z1)."""
    free, flat = _walker(verts, idxs), verts.reshape(-1, 3)
    floor = flat[flat[:, 1] == 0]  # the slab's corners are the only vertices at y 0
    slab = floor[:, 0].min(), floor[:, 0].max(), floor[:, 2].min(), floor[:, 2].max()
    seen, todo = set(), [(round(start[0] * 10), round(start[1] * 10))]
    while todo:
        i, k = todo.pop()
        if (i, k) in seen or not (slab[0] <= i / 10 <= slab[1] and slab[2] <= k / 10 <= slab[3]) or not free(i / 10, k / 10):
            continue
        seen.add((i, k))
        todo += [(i + 1, k), (i - 1, k), (i, k + 1), (i, k - 1)]
    return np.array(sorted(seen)) / 10, slab


class WalkerStartTest(unittest.TestCase):
    """The walker must be free to move at the start view (hasan-room-4: the faint splats of a phone video filled the air)."""

    def test_hazy_room_frees_the_start_and_keeps_where_it_looks(self):
        view = {"position": [2.5, 1.6, 1.65], "target": [0.5, 1.35, 1.65], "fovDegrees": 68}  # touching the bed
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True), 0.1, 2.6, view)
        x, y, z = got["position"]
        free = _walker(verts, idxs)
        self.assertTrue(free(x, z))
        self.assertLessEqual(math.dist((x, z), (2.5, 1.65)), 0.5)
        self.assertEqual(y, 1.6)
        self.assertEqual(np.round(np.subtract(got["target"], got["position"]), 3).tolist(), [-2.0, -0.25, 0.0])
        self.assertTrue(free(1.0, 2.2))  # open floor is free
        self.assertFalse(free(0.1, 1.5))  # walls stay solid
        self.assertFalse(free(3.0, 0.8))  # so does the bed

    def test_hazy_room_never_moves_the_start_through_a_wall(self):
        view = {"position": [0.45, 1.6, 1.5], "target": [2.45, 1.35, 1.5], "fovDegrees": 68}  # 0.35 m from a wall
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True), 0.1, 2.6, view)
        x, _, z = got["position"]
        self.assertGreater(x, 0.1)
        self.assertTrue(_walker(verts, idxs)(x, z))

    def test_clean_room_keeps_its_start(self):
        view = {"position": [1.0, 1.6, 2.2], "target": [1.0, 1.35, 0.2], "fovDegrees": 68}
        self.assertEqual(s2p.voxel_collider(_bedroom(haze=False), 0.1, 2.6, view)[2], view)


class WalkerStaysInTest(unittest.TestCase):
    """The walker walks the open floor, never into the walls or off the floor slab, and the slab does not run out to
    stray splats."""
    view = {"position": [1.0, 1.6, 2.2], "target": [1.0, 1.35, 0.2], "fovDegrees": 68}

    def test_hazy_room_is_walkable_and_closed(self):
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True), 0.1, 2.6, self.view)
        cells, slab = _reach(verts, idxs, (got["position"][0], got["position"][2]))
        self.assertGreater(len(cells) * 0.01, 4)  # m2: the open floor, not a pocket
        self.assertTrue(((cells >= 0.1) & (cells <= (3.9, 2.9))).all())  # inside the walls
        self.assertGreater(len(cells[cells[:, 0] > 3]), 0)  # next to the bed, where the walls leave room
        self.assertTrue(slab[0] > -1 and slab[1] < 5 and slab[2] > -1 and slab[3] < 4, slab)  # not out to the strays

    def test_a_lamp_is_no_pillar_and_a_wall_marked_high_up_still_closes(self):
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True, plain=True), 0.1, 2.6, self.view)
        cells, _ = _reach(verts, idxs, (got["position"][0], got["position"][2]))
        self.assertTrue((np.abs(cells - (1.0, 1.7)) < 0.15).all(axis=1).any())  # the walker stands under the lamp
        self.assertTrue(((cells >= 0.1) & (cells <= (3.9, 2.9))).all())  # and the west wall, marked above 1.8 m only, holds

    def test_a_doorway_does_not_let_the_walker_out(self):
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True, door=True), 0.1, 2.6, self.view)
        cells, slab = _reach(verts, idxs, (got["position"][0], got["position"][2]))
        self.assertGreater(cells[:, 0].max(), 3.9)  # the gap is open: the walker reaches it
        self.assertLess(cells[:, 0].max(), 4.5)  # and the fence stands just outside it
        self.assertTrue(((cells[:, 0] >= 0.1) & (cells[:, 1] >= 0.1) & (cells[:, 1] <= 2.9)).all())  # nowhere else out

    def test_the_walker_can_go_where_the_phone_went(self):
        phone = np.array([[x, 1.5, 2.4] for x in np.arange(1.0, 6.01, 0.25)])  # out through the door into a hall with no marks
        verts, idxs, got = s2p.voxel_collider(_bedroom(haze=True, door=True), 0.1, 2.6, self.view, walk=phone)
        cells, slab = _reach(verts, idxs, (got["position"][0], got["position"][2]))
        self.assertGreater(cells[:, 0].max(), 5.9)
        hall = cells[cells[:, 0] > 4.3]  # beyond the wall and its fence only a lane along the phone's way is open
        self.assertTrue((abs(hall[:, 1] - 2.4) < 0.6).all())
        self.assertTrue(((cells[:, 0] >= 0.1) & (cells[:, 1] >= 0.1) & (cells[:, 0] < 6.5)).all())


if __name__ == "__main__":
    unittest.main()
