"""Teach a base model from a small set of pictures by training a LoRA.

The base model stays frozen. Small extra matrices are trained inside the attention layers
of its UNet, and only those are saved.
"""

import json
import math
import random
import threading
from dataclasses import asdict, dataclass
from pathlib import Path
from typing import Callable

import torch
import torch.nn.functional as F
from diffusers import DDPMScheduler, StableDiffusionPipeline, StableDiffusionXLPipeline
from diffusers.training_utils import cast_training_params, compute_snr
from diffusers.utils import convert_state_dict_to_diffusers
from peft import LoraConfig
from peft.utils import get_peft_model_state_dict
from PIL import Image
from torchvision.transforms.functional import pil_to_tensor

from . import library
from .models import BaseModel, free_memory, load_pipeline, pick_device, pick_dtype

NEGATIVE = "blurry, low quality, distorted"


@dataclass
class Settings:
    steps: int = 0  # 0 = choose from the number of pictures
    resolution: int = 0  # 0 = the base model's own size
    learning_rate: float = 1e-4
    rank: int = 16
    accumulate: int = 1
    mirror: bool = True
    preview_every: int = 250
    preview_prompt: str = ""
    preview_steps: int = 25
    seed: int = 1234


@dataclass
class Progress:
    message: str
    step: int = 0
    steps: int = 0
    loss: float | None = None
    preview: Path | None = None


def auto_steps(images: int) -> int:
    return max(800, min(100 * images, 3000))


def bucket(width: int, height: int, resolution: int, multiple: int = 64) -> tuple[int, int]:
    """The training size for a picture: same shape, about resolution² pixels, neat multiples."""
    ratio = min(max(width / height, 0.5), 2.0)
    snap = lambda value: max(multiple, round(value / multiple) * multiple)
    return snap(resolution * math.sqrt(ratio)), snap(resolution / math.sqrt(ratio))


def fit(picture: Image.Image, size: tuple[int, int]) -> tuple[Image.Image, tuple[int, int]]:
    """Scale and centre-crop to exactly `size`. Also returns the crop's (top, left)."""
    scale = max(size[0] / picture.width, size[1] / picture.height)
    scaled = picture.resize(
        (max(size[0], round(picture.width * scale)), max(size[1], round(picture.height * scale))),
        Image.Resampling.LANCZOS,
    )
    left, top = (scaled.width - size[0]) // 2, (scaled.height - size[1]) // 2
    return scaled.crop((left, top, left + size[0], top + size[1])), (top, left)


def _encode_texts(pipe, xl: bool, device: str, texts: set[str]) -> dict[str, tuple]:
    """Text -> (embedding, pooled embedding or None), kept in main memory."""
    encoded = {}
    for text in texts:
        if xl:
            embeds, _, pooled, _ = pipe.encode_prompt(
                text, device=device, num_images_per_prompt=1, do_classifier_free_guidance=False
            )
            encoded[text] = (embeds.cpu(), pooled.cpu())
        else:
            embeds, _ = pipe.encode_prompt(text, device, 1, False)
            encoded[text] = (embeds.cpu(), None)
    return encoded


def _encode_images(vae, device: str, dtype, samples, resolution: int, mirror: bool) -> list[dict]:
    items = []
    for path, caption in samples:
        with Image.open(path) as source:
            original = source.convert("RGB")
        size = bucket(*original.size, resolution)
        picture, crop = fit(original, size)
        pixels = pil_to_tensor(picture).float()[None] / 127.5 - 1
        variants = [pixels, pixels.flip(-1)] if mirror else [pixels]
        items.append({
            "caption": caption,
            # mean and log-variance, so that each step can draw a fresh sample
            "moments": [vae.encode(v.to(device, dtype)).latent_dist.parameters.float().cpu() for v in variants],
            "time_ids": [original.height, original.width, *crop, size[1], size[0]],
        })
    return items


def save_weights(unet, folder: Path, xl: bool, info: dict) -> None:
    """Replace the saved style only once the new files are complete."""
    layers = convert_state_dict_to_diffusers(get_peft_model_state_dict(unet))
    layers = {k: v.detach().cpu().contiguous() for k, v in layers.items()}
    kind = StableDiffusionXLPipeline if xl else StableDiffusionPipeline
    partial = "partial.safetensors"
    kind.save_lora_weights(folder, unet_lora_layers=layers, weight_name=partial)
    (folder / "info.json").write_text(json.dumps(info, indent=2, ensure_ascii=False), "utf-8")
    (folder / partial).replace(folder / library.WEIGHTS)


def train(
    set_name: str,
    base: BaseModel,
    settings: Settings,
    folder: Path,
    report: Callable[[Progress], None],
    stop: threading.Event,
) -> int:
    """Train a style into `folder`. Returns the steps done; 0 means nothing was saved."""
    samples = library.captions(set_name)
    if not samples:
        raise ValueError("This picture set is empty. Add some pictures first.")
    phrase = library.read_set(set_name)["phrase"]
    steps = int(settings.steps) or auto_steps(len(samples))
    resolution = int(settings.resolution) or base.size
    preview_prompt = settings.preview_prompt.strip() or phrase
    device = pick_device()
    dtype = pick_dtype(device)
    torch.manual_seed(settings.seed)
    rng = random.Random(settings.seed)
    say = lambda text: report(Progress(text, 0, steps))

    say("Loading the base model (the first time, it has to download several GB)…")
    pipe = load_pipeline(base, dtype, for_training=True)
    unet, vae = pipe.unet, pipe.vae
    noise_scheduler = DDPMScheduler.from_config(pipe.scheduler.config)
    for part in (unet, vae, pipe.text_encoder, getattr(pipe, "text_encoder_2", None)):
        if part is not None:
            part.requires_grad_(False)

    # Texts and pictures are encoded once up front, so that only the UNet needs video memory later.
    say("Reading your pictures…")
    with torch.no_grad():
        encoders = [e for e in (pipe.text_encoder, getattr(pipe, "text_encoder_2", None)) if e is not None]
        for encoder in encoders:
            encoder.to(device)
        texts = _encode_texts(
            pipe, base.xl, device, {caption for _, caption in samples} | {"", preview_prompt, NEGATIVE}
        )
        del encoders, encoder
        parts = {"text_encoder": None, "tokenizer": None}
        if base.xl:
            parts |= {"text_encoder_2": None, "tokenizer_2": None}
        pipe.register_modules(**parts)
        free_memory()
        vae.to(device)
        items = _encode_images(vae, device, dtype, samples, resolution, settings.mirror)
        vae.to("cpu")
        free_memory()
    if stop.is_set():
        return 0

    unet.to(device)
    unet.add_adapter(LoraConfig(
        r=settings.rank,
        lora_alpha=settings.rank,
        init_lora_weights="gaussian",
        target_modules=["to_k", "to_q", "to_v", "to_out.0"],
    ))
    cast_training_params(unet, dtype=torch.float32)
    unet.enable_gradient_checkpointing()
    unet.train()
    weights = [p for p in unet.parameters() if p.requires_grad]
    optimizer = torch.optim.AdamW(weights, lr=settings.learning_rate, weight_decay=1e-2)
    warmup = min(50, max(1, steps // 10))
    schedule = torch.optim.lr_scheduler.LambdaLR(
        optimizer,
        lambda s: min((s + 1) / warmup, 0.1 + 0.9 * (1 + math.cos(math.pi * min(s / steps, 1))) / 2),
    )
    scaler = torch.amp.GradScaler(device, enabled=dtype == torch.float16)
    autocast = lambda: torch.autocast(device, dtype=dtype, enabled=dtype != torch.float32)
    scaling = vae.config.scaling_factor
    epochs: list[int] = []

    def loss_for(item: dict) -> torch.Tensor:
        moments = rng.choice(item["moments"]).to(device)
        mean, logvar = moments.chunk(2, dim=1)
        latents = (mean + torch.exp(0.5 * logvar.clamp(-30, 20)) * torch.randn_like(mean)) * scaling
        noise = torch.randn_like(latents)
        t = torch.randint(0, noise_scheduler.config.num_train_timesteps, (1,), device=device)
        noisy = noise_scheduler.add_noise(latents, noise, t)
        # Now and then train without a caption, which keeps "guidance" working.
        embeds, pooled = texts["" if rng.random() < 0.05 else item["caption"]]
        extra = {}
        if base.xl:
            extra["added_cond_kwargs"] = {
                "text_embeds": pooled.to(device, dtype),
                "time_ids": torch.tensor([item["time_ids"]], device=device, dtype=dtype),
            }
        with autocast():
            predicted = unet(noisy.to(dtype), t, embeds.to(device, dtype), **extra).sample
        # Min-SNR weighting evens out easy and hard noise levels.
        snr = compute_snr(noise_scheduler, t).float()
        if noise_scheduler.config.prediction_type == "v_prediction":
            target, weight = noise_scheduler.get_velocity(latents, noise, t), snr.clamp(max=5) / (snr + 1)
        else:
            target, weight = noise, snr.clamp(max=5) / snr.clamp(min=1e-8)
        return (F.mse_loss(predicted.float(), target.float()) * weight).mean()

    @torch.no_grad()
    def preview(step: int) -> Path:
        unet.eval()
        unet.disable_gradient_checkpointing()
        vae.to(device)
        (embeds, pooled), (neg_embeds, neg_pooled) = texts[preview_prompt], texts[NEGATIVE]
        extra = {}
        if base.xl:
            extra = {
                "pooled_prompt_embeds": pooled.to(device, dtype),
                "negative_pooled_prompt_embeds": neg_pooled.to(device, dtype),
            }
        pipe.set_progress_bar_config(disable=True)
        side = bucket(1, 1, resolution)[0]
        with autocast(), torch.random.fork_rng(devices=[0] if device == "cuda" else []):
            picture = pipe(
                prompt_embeds=embeds.to(device, dtype),
                negative_prompt_embeds=neg_embeds.to(device, dtype),
                width=side, height=side,
                num_inference_steps=settings.preview_steps,
                generator=torch.Generator("cpu").manual_seed(settings.seed),
                **extra,
            ).images[0]
        vae.to("cpu")
        free_memory()
        unet.enable_gradient_checkpointing()
        unet.train()
        path = folder / f"preview-{step:05}.png"
        picture.save(path)
        return path

    def save(step: int) -> None:
        save_weights(unet, folder, base.xl, {
            "base": base.key, "phrase": phrase, "set": set_name, "steps": step,
            "images": len(items), "settings": asdict(settings) | {"resolution": resolution},
        })

    average, done, saved = None, 0, 0
    say("Training has started…")
    while done < steps and not stop.is_set():
        total = 0.0
        for _ in range(settings.accumulate):
            if not epochs:  # every picture once, in a new order each time round
                epochs = rng.sample(range(len(items)), len(items))
            loss = loss_for(items[epochs.pop()]) / settings.accumulate
            scaler.scale(loss).backward()
            total += loss.item()
        if not math.isfinite(total):
            raise RuntimeError("Training became unstable. Try again with a lower learning rate.")
        scaler.unscale_(optimizer)
        torch.nn.utils.clip_grad_norm_(weights, 1.0)
        scaler.step(optimizer)
        scaler.update()
        schedule.step()
        optimizer.zero_grad(set_to_none=True)
        done += 1
        average = total if average is None else 0.95 * average + 0.05 * total
        report(Progress("Training…", done, steps, average))
        if settings.preview_every and done % settings.preview_every == 0 and done < steps:
            save(done)
            saved = done
            report(Progress("Making a preview…", done, steps, average))
            report(Progress("Training…", done, steps, average, preview(done)))
    if done > saved:
        save(done)
    if done and not stop.is_set():
        report(Progress("Making the last preview…", done, steps, average))
        report(Progress("Finishing…", done, steps, average, preview(done)))
    return done
