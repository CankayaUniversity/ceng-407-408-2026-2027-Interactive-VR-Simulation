"""The first run downloads a model; a computer that has it never asks the network."""
import os
import subprocess
import sys
import unittest
from pathlib import Path

from photo2scene import load_model

ROOT = Path(__file__).resolve().parents[1]


class ModelDownloadTest(unittest.TestCase):
    def _run(self, on_disk: bool, online: bool):
        calls, lines = [], []

        def load(name, local_files_only=False, **options):
            calls.append("disk" if local_files_only else "network")
            if not (on_disk if local_files_only else online):
                raise OSError("not there")
            return name, options

        try:
            return load_model(load, "team/model", lines.append, dtype="half"), calls, lines
        except RuntimeError as exc:
            return str(exc), calls, lines

    def test_a_downloaded_model_never_asks_the_network(self):
        self.assertEqual(self._run(on_disk=True, online=True), (("team/model", {"dtype": "half"}), ["disk"], []))

    def test_the_first_run_downloads_and_says_so(self):
        result, calls, lines = self._run(on_disk=False, online=True)
        self.assertEqual((result, calls), (("team/model", {"dtype": "half"}), ["disk", "network"]))
        self.assertIn("team/model", lines[0])

    def test_without_internet_the_error_says_what_to_do(self):
        message, _, _ = self._run(on_disk=False, online=False)
        self.assertIn("internet connection", message)

    def test_the_engine_does_not_block_the_download(self):
        env = {k: v for k, v in os.environ.items() if k != "HF_HUB_OFFLINE"}
        code = "import web.engine, os, sys; sys.stderr.write(str(os.environ.get('HF_HUB_OFFLINE')))"
        out = subprocess.run([sys.executable, "-c", code], cwd=ROOT, env=env, capture_output=True, text=True, timeout=120)
        self.assertTrue(out.stderr.strip().endswith("None"), out.stderr[-300:])
        for launcher in ROOT.glob("*.cmd"):
            self.assertNotIn("HF_HUB_OFFLINE", launcher.read_text(encoding="utf-8", errors="replace"), launcher.name)


if __name__ == "__main__":
    unittest.main()
