"""Workspace and folder lookup tests. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_paths"""
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
REPO = ROOT.parent
sys.path.insert(0, str(ROOT))
import paths  # noqa: E402

CASES_FILE = REPO / "desktop-tests" / "workspace-lookup-cases.json"
ENV_VARS = ("BITIRME_WORKSPACE", "WORKPLACE_STUDIO_DATA", "WORKPLACE_STUDIO_PROJECTS")


def norm(path) -> str:
    return os.path.normcase(os.path.abspath(path))


def build_tree(root: Path, entries: list[str]) -> None:
    for entry in entries:
        target = root / entry.rstrip("/")
        if entry.endswith("/"):
            target.mkdir(parents=True, exist_ok=True)
        else:
            target.parent.mkdir(parents=True, exist_ok=True)
            target.touch()


class PathsTests(unittest.TestCase):
    def test_shared_lookup_cases(self):
        data = json.loads(CASES_FILE.read_text(encoding="utf-8"))
        local = os.environ.get("LOCALAPPDATA", "").strip() or str(Path.home())
        default_dir = str(Path(local) / "Cengaverler" / "WorkplaceStudio")

        for case in data["cases"]:
            with self.subTest(case=case["name"]):
                with tempfile.TemporaryDirectory(prefix="ws-lookup-") as tmp:
                    root = Path(tmp)
                    build_tree(root, case["tree"])

                    def expand(text: str) -> str:
                        return text.replace("{root}", str(root)).replace("{default}", default_dir)

                    with mock.patch.dict(os.environ, {}, clear=False), \
                            mock.patch.object(paths, "START", Path(expand(case["start"]))):
                        for var in ENV_VARS:
                            os.environ.pop(var, None)
                        for var, value in case["env"].items():
                            os.environ[var] = expand(value)

                        expect = case["expect"]
                        ws = paths.workspace()
                        if expect["workspace"] is None:
                            self.assertIsNone(ws)
                        else:
                            self.assertIsNotNone(ws)
                            self.assertEqual(norm(ws), norm(expand(expect["workspace"])))
                        self.assertEqual(norm(paths.studio_data()), norm(expand(expect["studioData"])))
                        self.assertEqual(norm(paths.studio_projects()), norm(expand(expect["studioProjects"])))
                        self.assertEqual(paths.rule(), expect["rule"])

    def test_engine_and_models_with_and_without_workspace(self):
        with tempfile.TemporaryDirectory(prefix="ws-engine-") as tmp:
            root = Path(tmp)
            start = root / "repo" / "ai-scene-generator"
            start.mkdir(parents=True)
            ws = root / "my-ws"

            with mock.patch.dict(os.environ, {}, clear=False), mock.patch.object(paths, "START", start):
                for var in ENV_VARS:
                    os.environ.pop(var, None)
                self.assertEqual(norm(paths.engine_dir("scenes")), norm(start / "output"))
                self.assertEqual(norm(paths.engine_dir("jobs")), norm(start / "output" / "_atelier"))
                self.assertEqual(norm(paths.engine_dir("uploads")), norm(start / "output" / "_uploads"))
                self.assertEqual(norm(paths.engine_dir("generated")), norm(start / "samples"))
                self.assertEqual(norm(paths.engine_dir("blender")), norm(start / "blender" / "out"))
                self.assertEqual(norm(paths.models_dir()), norm(start / "models"))
                self.assertEqual(paths.describe(), "no workspace: current locations")

                os.environ["BITIRME_WORKSPACE"] = str(ws)
                self.assertEqual(norm(paths.engine_dir("scenes")), norm(ws / "engine" / "scenes"))
                self.assertEqual(norm(paths.engine_dir("jobs")), norm(ws / "engine" / "jobs"))
                self.assertEqual(norm(paths.engine_dir("uploads")), norm(ws / "engine" / "uploads"))
                self.assertEqual(norm(paths.engine_dir("generated")), norm(ws / "engine" / "generated"))
                self.assertEqual(norm(paths.engine_dir("blender")), norm(ws / "engine" / "blender"))
                self.assertEqual(norm(paths.models_dir()), norm(ws / "models"))
                self.assertIn("(rule env)", paths.describe())

    def test_engine_dir_invalid_kind_raises(self):
        with self.assertRaises(ValueError):
            paths.engine_dir("x")

    def test_secrets_dir_never_follows_workspace(self):
        with tempfile.TemporaryDirectory(prefix="ws-secrets-") as tmp:
            with mock.patch.dict(os.environ, {"LOCALAPPDATA": tmp}, clear=False):
                os.environ.pop("BITIRME_WORKSPACE", None)
                without_ws = paths.secrets_dir()
                os.environ["BITIRME_WORKSPACE"] = str(Path(tmp) / "ws")
                with_ws = paths.secrets_dir()
            self.assertEqual(norm(without_ws), norm(Path(tmp) / "Cengaverler" / "Secrets"))
            self.assertEqual(norm(with_ws), norm(without_ws))

            with mock.patch.dict(os.environ, {}, clear=False):
                os.environ.pop("LOCALAPPDATA", None)
                self.assertEqual(norm(paths.secrets_dir()),
                                 norm(Path.home() / ".local" / "share" / "Cengaverler" / "Secrets"))


if __name__ == "__main__":
    unittest.main()
