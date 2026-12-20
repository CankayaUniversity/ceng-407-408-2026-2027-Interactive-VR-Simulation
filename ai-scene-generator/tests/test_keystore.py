"""Tests for the DPAPI secret store and legacy SahneAtolyesi migration."""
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

    def _legacy_dir(self) -> Path:
        return self.local / "SahneAtolyesi"

    def _write_legacy_key(self, provider: str, key: str) -> Path:
        legacy = self._legacy_dir() / f"{provider}_key.bin"
        legacy.parent.mkdir(parents=True, exist_ok=True)
        raw = key.encode("utf-8")
        entropy = f"SahneAtolyesi/{provider}-key/v1".encode("utf-8")
        legacy.write_bytes(keystore._dpapi(raw, True, entropy) if sys.platform == "win32" else raw)
        return legacy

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

    def test_migration_from_legacy_key(self):
        fake = "fake-legacy-gemini-key"
        legacy = self._write_legacy_key("gemini", fake)
        legacy_bytes = legacy.read_bytes()
        marker = self._legacy_dir() / "gemini_key.bin.migrated"

        self.assertEqual(keystore.load("gemini"), fake)
        self.assertTrue(self._secrets_file("gemini").is_file())
        self.assertTrue(marker.is_file())
        self.assertEqual(marker.read_bytes(), b"")
        self.assertEqual(legacy.read_bytes(), legacy_bytes)

        if sys.platform == "win32":
            raw = self._secrets_file("gemini").read_bytes()
            self.assertEqual(keystore._dpapi(raw, False, b"Cengaverler/gemini-key/v1"), fake.encode("utf-8"))

    def test_failed_migration_write_still_returns_key_and_retries_later(self):
        fake = "fake-legacy-retry-key"
        self._write_legacy_key("gemini", fake)
        marker = self._legacy_dir() / "gemini_key.bin.migrated"

        with mock.patch.object(keystore, "save", side_effect=OSError("disk full")):
            self.assertEqual(keystore.load("gemini"), fake)
        self.assertFalse(marker.exists())
        self.assertFalse(self._secrets_file("gemini").exists())

        self.assertEqual(keystore.load("gemini"), fake)
        self.assertTrue(marker.is_file())
        self.assertTrue(self._secrets_file("gemini").is_file())

    def test_temporary_name_is_per_process(self):
        seen = []
        real_replace = os.replace
        with mock.patch.object(os, "replace", side_effect=lambda a, b: (seen.append(Path(a).name), real_replace(a, b))[1]):
            keystore.save("gemini", "fake-tmp-name-key")
        self.assertEqual(len(seen), 1)
        self.assertIn(f".{os.getpid()}.", seen[0])

    def test_corrupt_legacy_key_does_not_migrate(self):
        legacy = self._legacy_dir() / "gemini_key.bin"
        legacy.parent.mkdir(parents=True, exist_ok=True)
        legacy.write_bytes(b"\x00\x01corrupt-legacy-bytes")
        marker = self._legacy_dir() / "gemini_key.bin.migrated"

        if sys.platform == "win32":
            self.assertIsNone(keystore.load("gemini"))
            self.assertFalse(self._secrets_file("gemini").exists())
            self.assertFalse(marker.exists())

    def test_delete_prevents_legacy_resurrection(self):
        self._write_legacy_key("gemini", "fake-legacy-key")
        self.assertEqual(keystore.load("gemini"), "fake-legacy-key")

        keystore.delete("gemini")
        self.assertFalse(self._secrets_file("gemini").exists())
        self.assertTrue((self._legacy_dir() / "gemini_key.bin.migrated").is_file())
        self.assertIsNone(keystore.load("gemini"))

    def test_delete_before_migration_marks_legacy_migrated(self):
        self._write_legacy_key("claude", "fake-legacy-claude")
        keystore.delete("claude")
        self.assertTrue((self._legacy_dir() / "claude_key.bin.migrated").is_file())
        self.assertIsNone(keystore.load("claude"))
        self.assertFalse(self._secrets_file("claude").exists())

    def test_store_wins_when_both_exist(self):
        legacy = self._write_legacy_key("gemini", "fake-old-key")
        legacy_bytes = legacy.read_bytes()
        keystore.save("gemini", "fake-new-key")

        self.assertEqual(keystore.load("gemini"), "fake-new-key")
        self.assertEqual(legacy.read_bytes(), legacy_bytes)
        self.assertFalse((self._legacy_dir() / "gemini_key.bin.migrated").exists())

    def test_corrupt_key_file_loads_as_none(self):
        self._write_legacy_key("gemini", "fake-legacy-key")
        path = self._secrets_file("gemini")
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(b"\xff\xfe\xfdnot-valid")

        self.assertIsNone(keystore.load("gemini"))
        self.assertFalse((self._legacy_dir() / "gemini_key.bin.migrated").exists())

    def test_prefs_migration_and_save_location(self):
        legacy = self._legacy_dir() / "settings.json"
        legacy.parent.mkdir(parents=True, exist_ok=True)
        legacy_payload = json.dumps({"provider": "claude", "gemini_model": "gemini-3.8-flash"})
        legacy.write_text(legacy_payload, encoding="utf-8")

        new_prefs = self.local / "Cengaverler" / "WorkplaceStudio" / "scene-engine-settings.json"
        marker = self._legacy_dir() / "settings.json.migrated"

        loaded = keystore.load_prefs()
        self.assertEqual(loaded, {"provider": "claude", "gemini_model": "gemini-3.8-flash"})
        self.assertTrue(new_prefs.is_file())
        self.assertTrue(marker.is_file())
        self.assertEqual(legacy.read_text(encoding="utf-8"), legacy_payload)

        updated = keystore.save_prefs(provider="gemini")
        self.assertEqual(updated, {"provider": "gemini", "gemini_model": "gemini-3.8-flash"})
        self.assertEqual(json.loads(new_prefs.read_text(encoding="utf-8")), updated)
        self.assertEqual(legacy.read_text(encoding="utf-8"), legacy_payload)
        self.assertEqual(list(new_prefs.parent.glob("*.tmp")), [])

    def test_save_prefs_migrates_first_and_writes_only_new_file(self):
        legacy = self._legacy_dir() / "settings.json"
        legacy.parent.mkdir(parents=True, exist_ok=True)
        legacy_payload = json.dumps({"provider": "claude", "gemini_model": "gemini-3.8-flash"})
        legacy.write_text(legacy_payload, encoding="utf-8")

        new_prefs = self.local / "Cengaverler" / "WorkplaceStudio" / "scene-engine-settings.json"
        updated = keystore.save_prefs(provider="gemini")
        self.assertEqual(updated, {"provider": "gemini", "gemini_model": "gemini-3.8-flash"})
        self.assertTrue(new_prefs.is_file())
        self.assertTrue((self._legacy_dir() / "settings.json.migrated").is_file())
        self.assertEqual(legacy.read_text(encoding="utf-8"), legacy_payload)

    def test_provider_validation(self):
        with self.assertRaises(ValueError):
            keystore.load("openai")
        with self.assertRaises(ValueError):
            keystore.save("openai", "fake-key")
        with self.assertRaises(ValueError):
            keystore.delete("openai")


if __name__ == "__main__":
    unittest.main()
