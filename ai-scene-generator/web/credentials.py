"""Server-side credential loading for the Claude API.

The key never lives in source code and never reaches the browser. It is resolved, in order, from:
  1. the process environment (ANTHROPIC_API_KEY or ANTHROPIC_AUTH_TOKEN),
  2. an `ant auth login` profile (picked up by the SDK itself),
  3. a local, git-ignored file `web/.env.local` with a line `ANTHROPIC_API_KEY=...`.
Nothing here ever prints or returns the secret.
"""
import os
from pathlib import Path

LOCAL_ENV = Path(__file__).resolve().parent / ".env.local"
_ALLOWED = {"ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_BASE_URL", "SAHNE_CLAUDE_MODEL", "SAHNE_CLAUDE_EFFORT"}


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
