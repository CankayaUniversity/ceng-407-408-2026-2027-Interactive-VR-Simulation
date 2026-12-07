"""Photo -> 3D scene (GLB) pipeline for Workplace Studio. Runs fully on the local machine."""
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
# Keep model weights inside the project folder, not in the user profile.
os.environ.setdefault("HF_HOME", str(ROOT / "models" / "hf"))
os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("GRADIO_ANALYTICS_ENABLED", "False")
