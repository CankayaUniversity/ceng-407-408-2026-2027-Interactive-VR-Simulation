"""Single-object modelling (model_maker + atelier_model + bake --one + engine model).

Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_model_maker
"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from PIL import Image, ImageCms

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import paths  # noqa: E402
from web import atelier, engine, model_maker  # noqa: E402

sys.path.insert(0, str(atelier.KIT))
import atelier as kit_atelier  # noqa: E402


MODEL_PY = """from atelier_model import K, M, box, cyl, group, srgb, make

def build():
    root = group("PedalBin")
    body_mat = K.plain("BodySteel", srgb(0.72, 0.74, 0.76), rough=0.35, metal=0.7)
    lid_mat = K.plain("LidPlastic", srgb(0.15, 0.16, 0.18), rough=0.45)
    box("Body", (0.40, 0.30, 0.50), (0.0, 0.0, 0.25), body_mat, parent=root, bevel=0.006)
    box("Lid", (0.40, 0.30, 0.05), (0.0, 0.0, 0.525), lid_mat, parent=root, bevel=0.006)
    cyl("Pedal", 0.03, 0.05, (0.0, -0.12, 0.03), lid_mat, parent=root, bevel=0.002)
    return root

make(build)
"""

MODEL_JSON = {
    "title_en": "Pedal bin",
    "title_tr": "Pedallı çöp kovası",
    "description_en": "Stainless steel pedal bin with hinged lid. Keep the lid closed to contain odours.",
    "description_tr": "Menteşeli kapaklı paslanmaz pedallı çöp kovası. Kokuyu önlemek için kapağı kapalı tutun.",
    "mount": "floor",
}

FAKE_CLAUDE_SCRIPT = """
import json, subprocess, sys
from pathlib import Path

work = Path.cwd()
model_py, model_json = sys.argv[1], json.loads(sys.argv[2])
for n in range(1, 5):
    assert (work / f"photo_{n}.jpg").is_file(), f"missing photo_{n}.jpg"
assert (work / "request.txt").is_file()

(work / "model.py").write_text(model_py, encoding="utf-8")
(work / "model.json").write_text(json.dumps(model_json, ensure_ascii=False), encoding="utf-8")

def emit_tool(name, inp):
    print(json.dumps({"type": "assistant", "message": {"content": [{"type": "tool_use", "name": name, "input": inp}]}}), flush=True)

emit_tool("Read", {"file_path": "photo_1.jpg"})
emit_tool("Write", {"file_path": "model.py"})
emit_tool("Bash", {"command": 'python atelier.py model --voice "Shaping the bin body and lid."'})
r1 = subprocess.run([sys.executable, "atelier.py", "model", "--voice", "Shaping the bin body and lid."],
                    cwd=work, capture_output=True, text=True, check=False)
if r1.returncode != 0:
    print(json.dumps({"type": "result", "subtype": "error", "is_error": True,
                      "result": f"atelier.py model failed ({r1.returncode}): {r1.stdout} {r1.stderr}"}), flush=True)
    sys.exit(1)
emit_tool("Bash", {"command": "python atelier.py model-check"})
r2 = subprocess.run([sys.executable, "atelier.py", "model-check"], cwd=work, capture_output=True, text=True, check=False)
if r2.returncode != 0:
    print(json.dumps({"type": "result", "subtype": "error", "is_error": True,
                      "result": f"atelier.py model-check failed ({r2.returncode}): {r2.stdout} {r2.stderr}"}), flush=True)
    sys.exit(1)
print(json.dumps({"type": "result", "subtype": "success", "is_error": False, "num_turns": 4, "duration_ms": 12000}), flush=True)
"""


def _snapshot(folder: Path) -> set[str]:
    if not folder.exists():
        return set()
    return {p.relative_to(folder).as_posix() for p in folder.rglob("*")}


class ModelMakerTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="model-maker-test-"))
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        self.photos = []
        for i, color in enumerate(((180, 60, 60), (60, 180, 60), (60, 60, 180), (180, 180, 60), (120, 120, 120))):
            p = self.tmp / f"src_{i}.jpg"
            Image.new("RGB", (64, 48), color).save(p, quality=90)
            self.photos.append(p)
        self.req = self.tmp / "request.txt"
        self.req.write_text("Stainless steel pedal bin with hinged lid", encoding="utf-8")

    def test_brief_has_no_unfilled_braces_with_and_without_photos(self):
        for n in (0, 1, 4):
            for req in ("", "A small fire extinguisher"):
                text = model_maker.brief(req, n_photos=n)
                for token in ("{photos}", "{kit}", "{request}", "{{", "}}"):
                    self.assertNotIn(token, text)
                self.assertIn(atelier.KIT.as_posix(), text)
                if n == 0:
                    self.assertIn("No reference pictures", text)
                    self.assertNotIn("photo_1.jpg", text)
                else:
                    for i in range(1, n + 1):
                        self.assertIn(f"photo_{i}.jpg", text)
                    self.assertNotIn(f"photo_{n + 1}.jpg", text)

    def test_prepare_caps_photos_sizes_and_strips_metadata(self):
        rich = self.tmp / "rich.jpg"
        img = Image.new("RGB", (2400, 1800), (90, 130, 170))
        exif = Image.Exif()
        exif[271] = "TestCamera"
        exif[274] = 6  # 90 deg rotation -> transposed size should be 1200x1600
        icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
        img.save(rich, format="JPEG", exif=exif.tobytes(), icc_profile=icc, comment=b"secret metadata")

        work = model_maker.prepare("job123", [rich] + self.photos, "  Model a bin  ", jobs_root=self.tmp / "jobs")
        self.assertEqual((work / "request.txt").read_text(encoding="utf-8"), "Model a bin")
        self.assertTrue((work / "atelier.py").is_file())
        self.assertTrue((work / "stages").is_dir())
        for n in range(1, 5):
            self.assertTrue((work / f"photo_{n}.jpg").is_file())
        self.assertFalse((work / "photo_5.jpg").exists())

        with Image.open(work / "photo_1.jpg") as out:
            self.assertEqual(out.size, (1200, 1600))
            self.assertEqual(len(out.getexif()), 0)
            for key in ("exif", "icc_profile", "comment", "xmp"):
                self.assertNotIn(key, out.info)

    def test_model_check_validation_and_errors(self):
        work = self.tmp / "check_work"
        work.mkdir()
        with mock.patch.object(kit_atelier, "WORK", work):
            self.assertEqual(kit_atelier.model_check(), 1)  # missing model.json

            def check_bad(mutator):
                bad = dict(MODEL_JSON)
                mutator(bad)
                (work / "model.json").write_text(json.dumps(bad), encoding="utf-8")
                self.assertEqual(kit_atelier.model_check(), 1)

            for key in MODEL_JSON:
                check_bad(lambda d, k=key: d.pop(k))
            check_bad(lambda d: d.update(title_en=""))
            check_bad(lambda d: d.update(title_en="x" * 41))
            check_bad(lambda d: d.update(title_tr="x" * 41))
            check_bad(lambda d: d.update(description_en="   "))
            check_bad(lambda d: d.update(description_en="x" * 401))
            check_bad(lambda d: d.update(description_tr="x" * 401))
            check_bad(lambda d: d.update(mount="ceiling"))

            (work / "model.json").write_text(json.dumps(MODEL_JSON, ensure_ascii=False), encoding="utf-8")
            self.assertEqual(kit_atelier.model_check(), 0)
            events = [json.loads(line) for line in (work / "events.jsonl").read_text(encoding="utf-8").splitlines()]
            self.assertEqual(events[-1]["type"], "model")
            self.assertEqual(events[-1]["title"], "Pedal bin")

    def test_engine_model_arguments_and_missing_tools(self):
        # Empty request with no photo is an error.
        events = []
        with mock.patch.object(engine, "send", events.append), mock.patch.object(atelier, "probe") as probe:
            self.assertEqual(engine.main(["model"]), 1)
        self.assertEqual(events[-1]["type"], "error")
        probe.assert_not_called()

        blank = self.tmp / "blank.txt"
        blank.write_text("   \n", encoding="utf-8")
        events = []
        with mock.patch.object(engine, "send", events.append), mock.patch.object(atelier, "probe") as probe:
            self.assertEqual(engine.main(["model", "--request", str(blank)]), 1)
        self.assertEqual(events[-1]["type"], "error")
        probe.assert_not_called()

        # Missing request file.
        events = []
        with mock.patch.object(engine, "send", events.append):
            self.assertEqual(engine.main(["model", "--request", str(self.tmp / "missing.txt")]), 1)
        self.assertEqual(events[-1]["type"], "error")

        # Bad photo, missing photo, > 4 photos checked before probe.
        bad_img = self.tmp / "bad.jpg"
        bad_img.write_text("not an image", encoding="utf-8")
        for argv in (
            ["model", "--photo", str(bad_img)],
            ["model", "--photo", str(self.tmp / "missing.jpg")],
            ["model", *[arg for p in self.photos for arg in ("--photo", str(p))]],
        ):
            events = []
            with mock.patch.object(engine, "send", events.append), mock.patch.object(atelier, "probe") as probe:
                self.assertEqual(engine.main(argv), 1)
            self.assertEqual(events[-1]["type"], "error")
            probe.assert_not_called()

        # Invalid --voice fails argument parsing with exit code 2.
        self.assertEqual(engine.main(["model", "--request", str(self.req), "--voice", "de"]), 2)

        # Missing Claude Code or Blender uses the same handling as atelier.
        for state in ({"state": "off", "detail": "no-cli"}, {"state": "off", "detail": "no-blender"}):
            events = []
            with mock.patch.object(engine, "send", events.append), \
                    mock.patch.object(atelier, "probe"), \
                    mock.patch.object(atelier, "status", return_value=state):
                self.assertEqual(engine.main(["model", "--request", str(self.req)]), 1)
            self.assertEqual(events[-1]["type"], "error")
            self.assertIn("Atelier is not ready", events[-1]["message"])

    @unittest.skipUnless(Path(atelier.BLENDER).is_file(), "Blender 5.2 not installed")
    def test_full_model_run_with_fake_claude_and_real_blender(self):
        ws = self.tmp / "ws"
        output_root = ROOT / "output"
        before_output = _snapshot(output_root)

        events = []
        seen_brief = {}
        seen_max_turns = {}
        real_popen = subprocess.Popen
        fake_exe = "fake-claude.exe"

        def popen_wrapper(args, **kwargs):
            if args and args[0] == fake_exe:
                seen_brief["text"] = args[args.index("-p") + 1]
                seen_brief["tools"] = args
                seen_max_turns["n"] = args[args.index("--max-turns") + 1]
                return real_popen(
                    [sys.executable, "-c", FAKE_CLAUDE_SCRIPT, MODEL_PY, json.dumps(MODEL_JSON, ensure_ascii=False)],
                    cwd=kwargs.get("cwd"),
                    env=kwargs.get("env"),
                    stdin=kwargs.get("stdin"),
                    stdout=kwargs.get("stdout"),
                    stderr=kwargs.get("stderr"),
                    text=kwargs.get("text"),
                    encoding=kwargs.get("encoding"),
                    errors=kwargs.get("errors"),
                )
            return real_popen(args, **kwargs)

        with mock.patch.dict(os.environ, {"BITIRME_WORKSPACE": str(ws)}, clear=False):
            os.environ.pop("WORKPLACE_STUDIO_DATA", None)
            os.environ.pop("WORKPLACE_STUDIO_PROJECTS", None)
            with mock.patch.object(engine, "send", events.append), \
                    mock.patch.object(atelier, "probe"), \
                    mock.patch.object(atelier, "status", return_value={"state": "ready", "claude": True}), \
                    mock.patch.object(atelier, "claude_exe", return_value=fake_exe), \
                    mock.patch.object(atelier.subprocess, "Popen", side_effect=popen_wrapper):
                code = engine.main([
                    "model", "--request", str(self.req),
                    "--photo", str(self.photos[0]), "--photo", str(self.photos[1]),
                    "--photo", str(self.photos[2]), "--photo", str(self.photos[3]),
                    "--voice", "en",
                ])

        self.assertEqual(code, 0, events)
        self.assertEqual(_snapshot(output_root), before_output)
        self.assertEqual(seen_max_turns["n"], "60")
        for shell in ("Bash", "PowerShell"):  # Claude Code picks either one on Windows
            self.assertIn(f"{shell}(python atelier.py:*)", seen_brief["tools"])
        for i in range(1, 5):
            self.assertIn(f"photo_{i}.jpg", seen_brief["text"])

        self.assertEqual(events[0]["type"], "started")
        self.assertEqual(events[0]["mode"], "model")
        stage_shots = [e for e in events if e["type"] == "stage_shot"]
        self.assertEqual(len(stage_shots), 1)
        self.assertTrue(Path(stage_shots[0]["path"]).is_file())
        log_texts = [e["text"] for e in events if e["type"] == "log"]
        self.assertIn("Blender: building the model", log_texts)
        self.assertIn("Checking model.json", log_texts)

        result = events[-1]
        self.assertEqual(result["type"], "result")
        self.assertEqual(result["mode"], "model")
        self.assertEqual(result["title"], {"en": MODEL_JSON["title_en"], "tr": MODEL_JSON["title_tr"]})
        self.assertEqual(result["description"], {"en": MODEL_JSON["description_en"], "tr": MODEL_JSON["description_tr"]})
        self.assertEqual(result["mount"], "floor")
        self.assertEqual(result["turns"], 4)
        self.assertEqual(result["minutes"], 0.2)

        glb = Path(result["model"])
        preview = Path(result["preview"])
        self.assertTrue(glb.is_file() and glb.suffix == ".glb")
        self.assertTrue(preview.is_file() and preview.suffix == ".jpg")
        self.assertLessEqual(glb.stat().st_size, 30 * 1024 * 1024)
        self.assertIn(ws.resolve(), glb.resolve().parents)

        # Bin bounds: 0.40 x 0.30 x 0.55 m (within 2%).
        for got, exp in zip(result["size"], (0.40, 0.30, 0.55)):
            self.assertAlmostEqual(got, exp, delta=0.02 * exp)

        # Baked texture map for a 0.3-2 m thing should be 1024-2048 px, joined into one mesh.
        tex_files = list((glb.parent / "textures").glob("*_color.jpg"))
        self.assertEqual(len(tex_files), 1)
        with Image.open(tex_files[0]) as tex:
            self.assertIn(tex.size, ((1024, 1024), (2048, 2048)))


if __name__ == "__main__":
    unittest.main()
