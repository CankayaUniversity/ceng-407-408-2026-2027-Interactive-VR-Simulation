"""Check that code under scanned folders contains no hardcoded drive or user paths."""
import os
import re
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
SCAN_DIRS = ("ai-scene-generator", "Assets/_Project", "Assets/Models", "desktop-tools", "desktop-tests")
EXTENSIONS = {".py", ".cs", ".ps1", ".cmd"}
SKIP_DIRS = {".venv", "node_modules", "bin", "obj", "__pycache__"}
EXCLUDED = {Path(__file__).resolve(), (REPO / "desktop-tests" / "workspace-lookup-cases.json").resolve()}
PATTERN = re.compile(r"(?i)\b[c-z]:[\\/]|[\\/]users[\\/]")


class NoAbsolutePathsTest(unittest.TestCase):
    def test_no_absolute_paths(self):
        hits = []
        for rel in SCAN_DIRS:
            base = REPO / rel
            if not base.is_dir():
                continue
            for root, dirs, files in os.walk(base):
                dirs[:] = sorted(d for d in dirs if d not in SKIP_DIRS)
                for name in sorted(files):
                    path = Path(root) / name
                    if path.suffix.lower() not in EXTENSIONS or path.resolve() in EXCLUDED:
                        continue
                    rel_path = path.relative_to(REPO).as_posix()
                    for lineno, line in enumerate(path.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                        if PATTERN.search(line):
                            hits.append(f"{rel_path}:{lineno}: {line.strip()}")
        if hits:
            self.fail("Hardcoded absolute paths found:\n" + "\n".join(hits))


if __name__ == "__main__":
    unittest.main()
