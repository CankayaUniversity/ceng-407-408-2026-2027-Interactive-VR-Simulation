"""Voice instructions in Atelier briefs (Turkish on web, plain English for Studio). Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_voice"""
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from web import atelier, engine, revise  # noqa: E402

SAMPLE_PROJECT = {
    "formatVersion": 1, "id": "ai-oda-atolye-abc123", "title": "Oda", "environmentId": "ai-oda-atolye-abc123",
    "navigationMode": "spectator",
    "overview": {"position": [0.0, 1.5, 3.0], "target": [0.0, 1.0, -1.0], "fovDegrees": 70.0},
    "editor": {"zones": [], "hotspots": []},
}


class VoiceTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="voice-test-"))
        self.photo = self.tmp / "room.jpg"
        Image.new("RGB", (32, 32), (120, 140, 160)).save(self.photo)
        self.project_dir = self.tmp / "Projects" / "oda"
        (self.project_dir / "source").mkdir(parents=True)
        (self.project_dir / "project.json").write_text(json.dumps(SAMPLE_PROJECT), encoding="utf-8")
        Image.new("RGB", (32, 32), (200, 120, 40)).save(self.project_dir / "source" / "photo.jpg")

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_turkish_brief_is_default_and_unchanged(self):
        text = atelier.brief("x")
        self.assertIn("<one Turkish sentence>", text)
        self.assertIn("The voice line is the painter's quiet", text)
        self.assertIn("The voice line is the painter's quiet inner monologue", " ".join(text.split()))
        self.assertIn("literary and slightly melancholic", text)
        self.assertNotIn("plain English", text)
        self.assertIn("<one Turkish sentence>", revise.brief("x", True))
        self.assertNotIn("plain English", revise.brief("x", True))

    def test_english_brief_for_studio(self):
        text = atelier.brief("x", voice="en")
        self.assertIn("one plain English sentence", text)
        self.assertIn("present tense", text)
        self.assertIn("120", text)
        self.assertNotIn("<one Turkish sentence>", text)
        self.assertNotIn("melancholic", text)
        rev_text = revise.brief("x", True, voice="en")
        self.assertIn("plain English", rev_text)
        self.assertNotIn("melancholic", rev_text)

    def test_engine_run_sets_english_voice(self):
        with mock.patch.object(engine, "_drive", return_value=0) as drive, \
                mock.patch.object(engine, "send"), \
                mock.patch.object(engine, "ensure_ollama"):
            code = engine.main(["run", "--photo", str(self.photo), "--mode", "fast", "--no-ai"])
        self.assertEqual(code, 0)
        self.assertEqual(drive.call_args[0][0].options["voice"], "en")

    def test_engine_revise_sets_english_voice(self):
        with mock.patch.object(engine, "_drive", return_value=0) as drive, \
                mock.patch.object(engine, "send"), \
                mock.patch.object(atelier, "probe"), \
                mock.patch.object(atelier, "status", return_value={"state": "ready"}):
            code = engine.main(["revise", "--project", str(self.project_dir)])
        self.assertEqual(code, 0)
        self.assertEqual(drive.call_args[0][0].options["voice"], "en")


if __name__ == "__main__":
    unittest.main()
