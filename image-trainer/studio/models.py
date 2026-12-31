"""The base models a style can be trained on, and how to load them."""

from dataclasses import dataclass

import torch
from diffusers import AutoencoderKL, StableDiffusionPipeline, StableDiffusionXLPipeline


@dataclass(frozen=True)
class BaseModel:
    key: str
    label: str
    repo: str
    size: int  # native image size in pixels
    xl: bool = False
    variant: str | None = "fp16"
    vae: str | None = None  # replacement VAE, if the original one breaks in half precision


BASES = {
    b.key: b
    for b in (
        BaseModel(
            "sd15",
            "Stable Diffusion 1.5 (fast, 6 GB+ graphics card)",
            "stable-diffusion-v1-5/stable-diffusion-v1-5",
            512,
        ),
        BaseModel(
            "sdxl",
            "Stable Diffusion XL (better quality, 12 GB+ graphics card)",
            "stabilityai/stable-diffusion-xl-base-1.0",
            1024,
            xl=True,
            vae="madebyollin/sdxl-vae-fp16-fix",
        ),
    )
}


def pick_device() -> str:
    if torch.cuda.is_available():
        return "cuda"
    if torch.backends.mps.is_available():
        return "mps"
    return "cpu"


def pick_dtype(device: str) -> torch.dtype:
    if device != "cuda":
        return torch.float32
    return torch.bfloat16 if torch.cuda.is_bf16_supported(including_emulation=False) else torch.float16


def describe_device() -> str:
    device = pick_device()
    if device == "cuda":
        card = torch.cuda.get_device_properties(0)
        return f"Using your graphics card: {card.name} ({card.total_memory / 2**30:.0f} GB)."
    if device == "mps":
        return "Using the Apple graphics chip."
    return (
        "**No supported graphics card found, so this is running on the processor.** "
        "It works, but training will take many hours and each picture several minutes. "
        "An NVIDIA card with 6 GB or more is recommended."
    )


def load_pipeline(base: BaseModel, dtype: torch.dtype, for_training: bool = False):
    """Load a base model into main memory. The first call downloads it."""
    options = {"dtype": dtype, "variant": base.variant}
    if base.vae:
        options["vae"] = AutoencoderKL.from_pretrained(base.vae, dtype=dtype)
    if base.xl:
        return StableDiffusionXLPipeline.from_pretrained(base.repo, **options)
    if for_training:  # training never shows the user a finished picture that needs checking
        options.update(safety_checker=None, feature_extractor=None, requires_safety_checker=False)
    return StableDiffusionPipeline.from_pretrained(base.repo, **options)


def free_memory() -> None:
    import gc

    gc.collect()
    if torch.cuda.is_available():
        torch.cuda.empty_cache()
