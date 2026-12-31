"""Make pictures with a base model, with or without a trained style."""

import random
import threading
from pathlib import Path
from typing import Callable

import torch
from diffusers import DPMSolverMultistepScheduler

from . import library
from .models import BASES, BaseModel, free_memory, load_pipeline, pick_device, pick_dtype


class Generator:
    """Keeps the last used model loaded, so that only the first picture is slow to start."""

    def __init__(self) -> None:
        self._pipe = None
        self._base: str | None = None
        self._style: tuple[str, int] | None = None

    def unload(self) -> None:
        self._pipe = self._base = self._style = None
        free_memory()

    def _prepare(self, base: BaseModel, style: str | None):
        if self._base != base.key:
            self.unload()
            device = pick_device()
            pipe = load_pipeline(base, pick_dtype(device))
            pipe.scheduler = DPMSolverMultistepScheduler.from_config(pipe.scheduler.config, use_karras_sigmas=True)
            if device == "cuda" and torch.cuda.get_device_properties(0).total_memory < (11 if base.xl else 5) * 2**30:
                pipe.enable_model_cpu_offload()
            else:
                pipe.to(device)
            pipe.vae.enable_slicing()
            self._pipe, self._base = pipe, base.key
        wanted = None
        if style:
            wanted = (style, (library.style_dir(style) / library.WEIGHTS).stat().st_mtime_ns)
        if self._style != wanted:
            if self._style:
                self._pipe.unload_lora_weights()
                self._style = None
            if wanted:
                self._pipe.load_lora_weights(
                    library.style_dir(style), weight_name=library.WEIGHTS, adapter_name="style"
                )
                self._style = wanted
        return self._pipe

    def generate(
        self,
        prompt: str,
        style: str | None = None,
        base_key: str = "sd15",
        strength: float = 1.0,
        negative: str = "",
        count: int = 1,
        width: int = 0,
        height: int = 0,
        steps: int = 28,
        guidance: float = 7.0,
        seed: int = -1,
        progress: Callable[[int, int], None] | None = None,
        stop: threading.Event | None = None,
    ) -> tuple[list[Path], int, bool]:
        """Returns (saved pictures, first seed, whether the safety filter blanked any)."""
        if not (prompt or "").strip():
            raise ValueError("Please describe the picture you want.")
        base = BASES[library.read_style(style)["base"] if style else base_key]
        pipe = self._prepare(base, style)
        if style:
            pipe.set_adapters("style", strength)
        seed = random.randrange(2**32) if seed is None or seed < 0 else int(seed)
        paths, blocked = [], False
        for index in range(count):
            def on_step(running, step, _timestep, values):
                if progress:
                    progress(index * steps + step + 1, count * steps)
                if stop is not None and stop.is_set():
                    running._interrupt = True
                return values

            result = pipe(
                prompt=prompt,
                negative_prompt=negative or None,
                width=int(width) or base.size,
                height=int(height) or base.size,
                num_inference_steps=int(steps),
                guidance_scale=guidance,
                generator=torch.Generator("cpu").manual_seed((seed + index) % 2**32),
                callback_on_step_end=on_step,
            )
            if stop is not None and stop.is_set():
                break
            if any(getattr(result, "nsfw_content_detected", None) or []):
                blocked = True
                continue
            paths.append(library.save_output(result.images[0], {
                "prompt": prompt, "negative": negative, "style": style, "strength": strength,
                "base": base.key, "steps": steps, "guidance": guidance, "seed": (seed + index) % 2**32,
            }))
        return paths, seed, blocked
