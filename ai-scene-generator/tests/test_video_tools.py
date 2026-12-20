"""Tests for video2scene.tools. Run: .venv\\Scripts\\python.exe -m unittest -v tests.test_video_tools"""
from __future__ import annotations

import os
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

import paths  # noqa: E402
from video2scene import tools  # noqa: E402

FAKE = str(Path(__file__).resolve().parent / "fake_video_tools.py")


def _pid_alive(pid: int) -> bool:
    if os.name == "nt":
        res = subprocess.run(
            ["tasklist", "/FI", f"PID eq {pid}", "/NH"],
            capture_output=True,
            text=True,
            check=False,
        )
        return str(pid) in res.stdout
    try:
        os.kill(pid, 0)
        return True
    except OSError:
        return False


class ToolsTests(unittest.TestCase):
    def test_find_checks_both_executables(self):
        with tempfile.TemporaryDirectory(prefix="vid-find-") as tmp:
            tdir = Path(tmp)
            with mock.patch.object(paths, "tools_dir", return_value=tdir):
                self.assertIsNone(tools.find())
                colmap_exe = tdir / "colmap" / "bin" / "colmap.exe"
                brush_exe = tdir / "brush" / "brush_app.exe"
                colmap_exe.parent.mkdir(parents=True)
                brush_exe.parent.mkdir(parents=True)
                colmap_exe.write_bytes(b"")
                self.assertIsNone(tools.find())
                brush_exe.write_bytes(b"")
                plugins = tdir / "colmap" / "plugins"
                plugins.mkdir(parents=True)
                found = tools.find()
                self.assertIsNotNone(found)
                self.assertEqual(found.colmap, [str(colmap_exe)])
                self.assertEqual(found.brush, [str(brush_exe)])
                self.assertEqual(found.colmap_plugins, str(plugins))

    def test_run_returns_exit_code_and_appends_log(self):
        with tempfile.TemporaryDirectory(prefix="vid-run-") as tmp:
            log_path = Path(tmp) / "out.log"
            rc1 = tools.run([sys.executable, "-c", "print('first')"], log_path)
            rc2 = tools.run([sys.executable, "-c", "import sys; print('second'); sys.exit(7)"], log_path)
            self.assertEqual(rc1, 0)
            self.assertEqual(rc2, 7)
            text = log_path.read_text(encoding="utf-8")
            self.assertIn("first", text)
            self.assertIn("second", text)

    def test_tick_exception_kills_child_and_propagates(self):
        with tempfile.TemporaryDirectory(prefix="vid-tick-") as tmp:
            root = Path(tmp)
            state_dir = root / "state"
            log_path = root / "sleep.log"

            def boom() -> None:
                raise RuntimeError("tick failed")

            with mock.patch.dict(os.environ, {"FAKE_STATE": str(state_dir), "FAKE_SLEEP": "30"}, clear=False):
                with self.assertRaises(RuntimeError) as ctx:
                    tools.run(
                        [sys.executable, FAKE, "brush", str(root), "--total-steps", "10", "--export-path", str(root),
                         "--export-name", "r_{iter}.ply", "--export-every", "10"],
                        log_path,
                        tick=boom,
                        every=0.05,
                    )
            self.assertIn("tick failed", str(ctx.exception))
            pid_file = state_dir / "pid_brush"
            if pid_file.is_file():
                pid = int(pid_file.read_text(encoding="utf-8"))
                self.assertFalse(_pid_alive(pid))

    def test_kill_all_kills_sleeping_fake(self):
        with tempfile.TemporaryDirectory(prefix="vid-kill-") as tmp:
            root = Path(tmp)
            state_dir = root / "state"
            log_path = root / "brush.log"
            done = threading.Event()

            def runner() -> None:
                try:
                    tools.run(
                        [sys.executable, FAKE, "brush", str(root), "--total-steps", "10", "--export-path", str(root),
                         "--export-name", "r_{iter}.ply", "--export-every", "10"],
                        log_path,
                    )
                finally:
                    done.set()

            with mock.patch.dict(os.environ, {"FAKE_STATE": str(state_dir), "FAKE_SLEEP": "30"}, clear=False):
                thread = threading.Thread(target=runner, daemon=True)
                thread.start()
                pid_file = state_dir / "pid_brush"
                deadline = time.monotonic() + 5.0
                while not pid_file.is_file() and time.monotonic() < deadline:
                    time.sleep(0.02)
                self.assertTrue(pid_file.is_file(), "Fake brush did not write pid file in time")
                pid = int(pid_file.read_text(encoding="utf-8"))
                self.assertTrue(_pid_alive(pid))

                tools.kill_all()
                self.assertTrue(done.wait(timeout=5.0))
                self.assertFalse(_pid_alive(pid))


if __name__ == "__main__":
    unittest.main()
