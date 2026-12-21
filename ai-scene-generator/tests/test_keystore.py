"""Tests for the DPAPI secret store and Studio scene-engine prefs."""
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import paths  # noqa: E402
from web import keystore  # noqa: E402

ENV_VARS = ("BITIRME_WORKSPACE", "WORKPLACE_STUDIO_DATA", "WORKPLACE_STUDIO_PROJECTS")


class KeystoreTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory(prefix="ws-keystore-")
        self.addCleanup(self._tmp.cleanup)
        self.local = Path(self._tmp.name)
        patcher = mock.patch.dict(os.environ, {"LOCALAPPDATA": str(self.local)}, clear=False)
        patcher.start()
        self.addCleanup(patcher.stop)
        for var in ENV_VARS:
            os.environ.pop(var, None)
        start = mock.patch.object(paths, "START", self.local)  # never find the real workspace marker from the repo
        start.start()
        self.addCleanup(start.stop)

    def _secrets_file(self, provider: str) -> Path:
        return self.local / "Cengaverler" / "Secrets" / f"{provider}.key"

    def test_round_trip_strips_and_leaves_no_tmp(self):
        keystore.save("gemini", "  fake-gemini-key-001 \n")
        self.assertEqual(keystore.load("gemini"), "fake-gemini-key-001")

        keystore.save("claude", "fake-claude-key-002")
        self.assertEqual(keystore.load("claude"), "fake-claude-key-002")

        secrets_dir = self.local / "Cengaverler" / "Secrets"
        self.assertEqual(list(secrets_dir.glob("*.tmp")), [])

    @unittest.skipUnless(sys.platform == "win32", "DPAPI requires Windows")
    def test_dpapi_file_location_and_shared_entropy_format(self):
        fake = "fake-shared-format-key"
        keystore.save("gemini", f" {fake}\r\n")

        path = self._secrets_file("gemini")
        self.assertTrue(path.is_file())
        raw = path.read_bytes()
        self.assertNotIn(fake.encode("utf-8"), raw)

        decrypted = keystore._dpapi(raw, False, b"Cengaverler/gemini-key/v1")
        self.assertEqual(decrypted, fake.encode("utf-8"))
        self.assertEqual(list(path.parent.glob("*.tmp")), [])

    def test_temporary_name_is_per_process(self):
        seen = []
        real_replace = os.replace
        with mock.patch.object(os, "replace", side_effect=lambda a, b: (seen.append(Path(a).name), real_replace(a, b))[1]):
            keystore.save("gemini", "fake-tmp-name-key")
        self.assertEqual(len(seen), 1)
        self.assertIn(f".{os.getpid()}.", seen[0])

    def test_delete_removes_key(self):
        keystore.save("gemini", "fake-delete-key")
        self.assertEqual(keystore.load("gemini"), "fake-delete-key")

        keystore.delete("gemini")
        self.assertFalse(self._secrets_file("gemini").exists())
        self.assertIsNone(keystore.load("gemini"))

    def test_corrupt_key_file_loads_as_none(self):
        path = self._secrets_file("gemini")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"\xff\xfe\xfdnot-valid")

        self.assertIsNone(keystore.load("gemini"))

    def test_prefs_save_and_load(self):
        prefs_file = self.local / "Cengaverler" / "WorkplaceStudio" / "scene-engine-settings.json"
        self.assertEqual(keystore.load_prefs(), {})

        updated = keystore.save_prefs(provider="claude", gemini_model="gemini-3.8-flash")
        self.assertEqual(updated, {"provider": "claude", "gemini_model": "gemini-3.8-flash"})
        self.assertTrue(prefs_file.is_file())
        self.assertEqual(keystore.load_prefs(), updated)

        updated = keystore.save_prefs(provider="gemini")
        self.assertEqual(updated, {"provider": "gemini", "gemini_model": "gemini-3.8-flash"})
        self.assertEqual(json.loads(prefs_file.read_text(encoding="utf-8")), updated)
        self.assertEqual(list(prefs_file.parent.glob("*.tmp")), [])

    def test_provider_validation(self):
        with self.assertRaises(ValueError):
            keystore.load("openai")
        with self.assertRaises(ValueError):
            keystore.save("openai", "fake-key")
        with self.assertRaises(ValueError):
            keystore.delete("openai")


if __name__ == "__main__":
    unittest.main()
