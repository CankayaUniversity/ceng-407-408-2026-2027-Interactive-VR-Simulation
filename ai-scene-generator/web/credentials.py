"""Server-side credential loading for the AI director (Gemini or Claude).

Keys never live in source code and never reach the browser. A key saved in the Settings panel (keystore.py)
wins; otherwise it is resolved, in order, from:
  1. the process environment (GEMINI_API_KEY / GOOGLE_API_KEY, or ANTHROPIC_API_KEY / ANTHROPIC_AUTH_TOKEN),
  2. for Claude, an `ant auth login` profile (picked up by the SDK itself),
  3. a local, git-ignored file `web/.env.local` with a line such as `GEMINI_API_KEY=...`.
Nothing here ever prints or returns the secret.
"""
import os
from pathlib import Path

LOCAL_ENV = Path(__file__).resolve().parent / ".env.local"
_ALLOWED = {"ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL", "SAHNE_CLAUDE_MODEL", "SAHNE_CLAUDE_EFFORT",
            "GEMINI_API_KEY", "GOOGLE_API_KEY", "SAHNE_PROVIDER", "SAHNE_GEMINI_MODEL"}


def load_local_env() -> None:
    """Copy allowed keys from web/.env.local into the environment without overriding real env vars."""
    if not LOCAL_ENV.is_file():
        return
    for raw in LOCAL_ENV.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = (part.strip() for part in line.split("=", 1))
        if key in _ALLOWED and value and key not in os.environ:
            os.environ[key] = value.strip('"').strip("'")
