"""Photo -> 3D scene (GLB) pipeline for Workplace Studio. Runs fully on the local machine."""
import os
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import paths  # noqa: E402

_models = paths.models_dir()
# Keep model weights in the configured models folder, not in the user profile.
os.environ.setdefault("HF_HOME", str(_models / "hf"))
os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("GRADIO_ANALYTICS_ENABLED", "False")
os.environ.setdefault("OLLAMA_MODELS", str(_models / "ollama"))
os.environ.setdefault("OLLAMA_HOST", "127.0.0.1:11434")


def load_model(load, name, log=print, **options):
    """Load with `load` (a from_pretrained): the copy on this computer without asking the network, else download it once."""
    try:
        return load(name, local_files_only=True, **options)
    except OSError:
        log(f"Downloading the model {name}. This happens only once...")
    try:
        return load(name, **options)
    except OSError as exc:
        raise RuntimeError(f"The model {name} could not be downloaded. Check the internet connection and start again.") from exc
