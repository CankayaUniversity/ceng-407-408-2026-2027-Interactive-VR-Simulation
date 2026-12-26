"""Metric monocular depth with Depth Anything V2 (runs locally on the GPU)."""
import math

import numpy as np
import torch
from PIL import Image, ExifTags

from . import load_model

MODELS = {
    "indoor": "depth-anything/Depth-Anything-V2-Metric-Indoor-Base-hf",
    "outdoor": "depth-anything/Depth-Anything-V2-Metric-Outdoor-Base-hf",
}

_cache = {}


def _load(kind, log):
    if kind not in _cache:
        from transformers import AutoImageProcessor, AutoModelForDepthEstimation

        name = MODELS[kind]
        device = "cuda" if torch.cuda.is_available() else "cpu"
        processor = load_model(AutoImageProcessor.from_pretrained, name)
        model = load_model(
            AutoModelForDepthEstimation.from_pretrained, name, log, dtype=torch.float16 if device == "cuda" else torch.float32
        ).to(device).eval()
        _cache[kind] = (processor, model, device)
    return _cache[kind]


def unload():
    """Free GPU memory before the vision-language model runs (6 GB laptop GPUs cannot hold both)."""
    _cache.clear()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def estimate_depth(image: Image.Image, kind: str = "indoor", log=print) -> np.ndarray:
    """Return an HxW float32 array of distances in metres, same size as `image`."""
    processor, model, device = _load(kind, log)
    inputs = processor(images=image, return_tensors="pt").to(device)
    inputs = {k: v.to(model.dtype) if v.is_floating_point() else v for k, v in inputs.items()}
    with torch.no_grad():
        predicted = model(**inputs).predicted_depth  # (1, h, w)
    depth = torch.nn.functional.interpolate(
        predicted.unsqueeze(1).float(), size=(image.height, image.width), mode="bicubic", align_corners=False
    )[0, 0]
    return depth.clamp(min=0.05).cpu().numpy().astype(np.float32)


def horizontal_fov(image: Image.Image, default_deg: float = 70.0) -> float:
    """Horizontal field of view from EXIF 35 mm focal length when the photo has it."""
    try:
        exif = image.getexif()
        ifd = exif.get_ifd(ExifTags.IFD.Exif)
        f35 = ifd.get(41989) or exif.get(41989)  # FocalLengthIn35mmFilm
        if f35:
            fov = math.degrees(2 * math.atan(36.0 / (2.0 * float(f35))))
            # 36 mm is the long side; convert when the photo is portrait.
            if image.height > image.width:
                fov = math.degrees(2 * math.atan(math.tan(math.radians(fov) / 2) * image.width / image.height))
            if 20 < fov < 120:
                return fov
    except Exception:
        pass
    return default_deg
