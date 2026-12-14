"""Bake keeps marked parts apart. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_bake_parts"""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / "blender"))
from web import atelier  # noqa: E402
import glb_tree  # noqa: E402
from bake_parts import base_name, role  # noqa: E402


class RoleTest(unittest.TestCase):
    def test_base_name(self):
        self.assertEqual(base_name("Altimeter_needle1.001"), "Altimeter_needle1")
        self.assertEqual(base_name("Room"), "Room")

    def test_roles(self):
        for n in ("Airspeed_needle0", "Altimeter_needle1.001", "TurnCoordinator_symbol", "Heading_card"):
            self.assertEqual(role(n), "child", n)
        for n in ("FuelSelector_plate", "FlapSwitch_slot", "FlapSwitch_scale", "Yoke_Left_boot", "Throttle_bushing"):
            self.assertEqual(role(n), "root", n)
        for n in ("Airspeed_face", "Pedestal_trimslot", "Yoke_Left_shaft", "_plate", "needle0", "Airspeed_needle", "Room"):
            self.assertEqual(role(n), "merge", n)


@unittest.skipUnless(Path(atelier.BLENDER).is_file(), "Blender is not installed")
class BakeTest(unittest.TestCase):
    def test_marked_parts_stay_apart(self):
        with tempfile.TemporaryDirectory() as tmp:
            blend = str(Path(tmp) / "fixture.blend")
            out_glb = str(Path(tmp) / "out.glb")
            subprocess.run([atelier.BLENDER, "-b", "--python", str(ROOT / "tests" / "bake_fixture.py"), "--", blend],
                           timeout=600, check=True)
            subprocess.run([atelier.BLENDER, "-b", blend, "--python-exit-code", "1", "--python",
                            str(ROOT / "blender" / "bake.py"), "--", out_glb], timeout=600, check=True)
            nodes = glb_tree.read(out_glb)
        self.assertEqual({n for n, v in nodes.items() if v["parent"] is None},
                         {"Gauge", "Knob", "Knob_bushing", "Dial", "Room"})
        self.assertEqual(nodes["Gauge_needle0"]["parent"], "Gauge")
        self.assertEqual(nodes["Dial_card"]["parent"], "Dial")
        for merged in ("Gauge_face", "Gauge_hub", "Knob_knob", "Dial_bezel", "Floor"):
            self.assertNotIn(merged, nodes)
        # Blender (x, y, z) -> glTF (x, z, -y)
        for got, want in zip(nodes["Gauge_needle0"]["translation"], (0.0, 0.0, 0.01)):
            self.assertAlmostEqual(got, want, places=4)


if __name__ == "__main__":
    unittest.main()
