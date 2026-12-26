"""Text -> photo with SDXL-Turbo (local GPU). Used to create sample training rooms for demos."""
import torch
from PIL import Image

from . import load_model

MODEL = "stabilityai/sdxl-turbo"
STYLE = ("realistic wide-angle interior photograph, eye level, natural lighting, sharp focus, "
         "visible floor, whole room in view, high detail")
NEGATIVE = "people, text, watermark, fisheye, blurry, cartoon"

_pipe = None


def _load():
    global _pipe
    if _pipe is None:
        from diffusers import AutoPipelineForText2Image

        _pipe = load_model(AutoPipelineForText2Image.from_pretrained, MODEL, torch_dtype=torch.float16, variant="fp16")
        # 6 GB GPUs: keep only the active sub-model on the GPU.
        _pipe.enable_model_cpu_offload()
        _pipe.vae.enable_tiling()
    return _pipe


PANO_STYLE = ("360 degree equirectangular panorama, full spherical view, photorealistic interior, "
              "eye level camera in the middle of the room, natural lighting, sharp focus, high detail")


def _seamless_x(module, enable: bool):
    """Wrap every conv horizontally (circular) but not vertically, so the left and right image edges meet."""
    import types

    import torch.nn.functional as F

    for m in module.modules():
        if isinstance(m, torch.nn.Conv2d):
            if enable:
                if not hasattr(m, "_orig_padding"):
                    m._orig_padding = m.padding
                ph, pw = m._orig_padding if isinstance(m._orig_padding, tuple) else (m._orig_padding,) * 2

                def conv(self, x, weight, bias, ph=ph, pw=pw):
                    x = F.pad(x, (pw, pw, 0, 0), mode="circular")
                    x = F.pad(x, (0, 0, ph, ph), mode="constant")
                    return F.conv2d(x, weight, bias, self.stride, 0, self.dilation, self.groups)

                m._conv_forward = types.MethodType(conv, m)
            elif hasattr(m, "_orig_padding"):
                del m._conv_forward  # back to the class method


def generate_panorama(prompt: str, seed: int = 0, width: int = 2048, height: int = 1024, steps: int = 4) -> Image.Image:
    """Horizontally seamless 2:1 image for the 360° pipeline."""
    pipe = _load()
    _seamless_x(pipe.unet, True)
    _seamless_x(pipe.vae, True)
    try:
        g = torch.Generator("cpu").manual_seed(int(seed))
        image = pipe(prompt=f"{prompt}, {PANO_STYLE}", num_inference_steps=steps, guidance_scale=0.0,
                     width=width, height=height, generator=g).images[0]
    finally:
        unload()
    return image


def unload():
    global _pipe
    _pipe = None
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def generate(prompt: str, seed: int = 0, width: int = 1024, height: int = 768, steps: int = 4) -> Image.Image:
    pipe = _load()
    g = torch.Generator("cpu").manual_seed(int(seed))
    image = pipe(prompt=f"{prompt}, {STYLE}", negative_prompt=NEGATIVE, num_inference_steps=steps,
                 guidance_scale=0.0, width=width, height=height, generator=g).images[0]
    unload()  # free memory for the depth model
    return image
