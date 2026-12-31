"""Image Trainer: teach an image generator from your own pictures. Run start.bat or start.sh."""

import argparse
import functools
import os
import threading
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
os.environ.setdefault("HF_HOME", str(HERE / "data" / "models"))  # keep downloads inside this folder
os.environ.setdefault("HF_HUB_DISABLE_SYMLINKS_WARNING", "1")
os.environ.setdefault("GRADIO_ANALYTICS_ENABLED", "False")

import gradio as gr  # noqa: E402
import torch  # noqa: E402

from studio import library, training  # noqa: E402
from studio.generation import Generator  # noqa: E402
from studio.models import BASES, describe_device, free_memory  # noqa: E402

PLAIN = "(none – plain base model)"
FILE_TYPES = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".heif"]
SHAPES = {"Square": (1, 1), "Portrait": (3, 4), "Landscape": (4, 3), "Wide": (16, 9)}

generator = Generator()
gpu = threading.Lock()  # training and generating never run together
stop_generating = threading.Event()


def explain(error: Exception) -> str:
    if isinstance(error, torch.cuda.OutOfMemoryError):
        return (
            "Your graphics card ran out of memory. Close other programs that use it, "
            "pick Stable Diffusion 1.5, or choose a smaller picture size."
        )
    if isinstance(error, (ValueError, RuntimeError)):
        return str(error)
    return f"{type(error).__name__}: {error}"


class TrainingJob:
    """Runs in its own thread, so closing the browser tab doesn't interrupt it."""

    def __init__(self) -> None:
        self.thread: threading.Thread | None = None
        self.stop = threading.Event()
        self.progress = training.Progress("Nothing is being trained right now.")
        self.previews: list[tuple[str, str]] = []

    @property
    def running(self) -> bool:
        return self.thread is not None and self.thread.is_alive()

    def start(self, set_name: str, base_key: str, style_name: str, settings: training.Settings) -> None:
        if not library.set_images(set_name):
            raise ValueError("This picture set is empty. Add some pictures first.")
        library.clean_name(style_name)
        if not gpu.acquire(blocking=False):
            raise ValueError("Please wait until the current training or picture has finished.")
        try:
            folder = library.new_style_dir(style_name)
            self.stop.clear()
            self.previews = []
            self.progress = training.Progress("Starting…")
            self.thread = threading.Thread(target=self._run, args=(set_name, base_key, folder, settings), daemon=True)
            self.thread.start()
        except BaseException:
            gpu.release()
            raise

    def _report(self, progress: training.Progress) -> None:
        self.progress = progress
        if progress.preview:
            self.previews = [*self.previews, (str(progress.preview), f"Step {progress.step}")]

    def _run(self, set_name, base_key, folder, settings) -> None:
        try:
            generator.unload()
            done = training.train(set_name, BASES[base_key], settings, folder, self._report, self.stop)
            if done:
                text = f'✅ "{folder.name}" is ready after {done} steps. Try it in the Create tab.'
            else:
                text = "Stopped before anything was learned."
            self.progress = training.Progress(text)
        except Exception as error:
            traceback.print_exc()
            text = f"❌ Training failed: {explain(error)}"
            if (folder / library.WEIGHTS).exists():
                text += f' The last saved version of "{folder.name}" can still be used.'
            self.progress = training.Progress(text)
        finally:
            library.discard_style_dir(folder)
            free_memory()
            gpu.release()


job = TrainingJob()


def guarded(function):
    """Show expected problems as a message in the page."""

    @functools.wraps(function)  # Gradio reads the signature to pass events and progress
    def wrapper(*args):
        try:
            return function(*args)
        except gr.Error:
            raise
        except Exception as error:
            if not isinstance(error, ValueError):
                traceback.print_exc()
            raise gr.Error(explain(error), print_exception=False) from error

    return wrapper


# ---------- pictures tab ----------

def show_set(name):
    if not name:
        return [], "Create a picture set to begin.", None, gr.update(value="", label="Extra details")
    samples = library.captions(name)
    count = len(samples)
    hint = f"**{count} picture{'' if count == 1 else 's'}**, all known as **“{library.read_set(name)['phrase']}”**."
    if count < 10:
        hint += " 10–30 varied pictures usually work best."
    return (
        [(str(path), caption) for path, caption in samples], hint, None,
        gr.update(value="", label="Extra details (click a picture first)"),
    )


@guarded
def create_set(name, phrase):
    created = library.create_set(name, phrase)
    return gr.update(choices=library.list_sets(), value=created), "", ""


@guarded
def add_images(name, files):
    if not name:
        raise ValueError("Create or choose a picture set first.")
    if files:
        added, failed = library.add_images(name, files)
        if added:
            gr.Info(f"Added {added} picture{'' if added == 1 else 's'}.")
        if failed:
            gr.Warning("Could not read: " + ", ".join(failed))
    return None, *show_set(name)


@guarded
def pick_image(name, event: gr.SelectData):
    image = library.set_images(name)[event.index].name
    details = library.read_set(name)["details"].get(image, "")
    return image, gr.update(value=details, label=f"Extra details for picture {event.index + 1}")


@guarded
def save_details(name, image, details):
    if not image:
        raise ValueError("Click a picture first.")
    library.set_details(name, image, details)
    gr.Info("Saved.")
    return show_set(name)


@guarded
def remove_image(name, image):
    if not image:
        raise ValueError("Click a picture first.")
    library.remove_image(name, image)
    return show_set(name)


# ---------- train tab ----------

@guarded
def start_training(name, base, style, steps, size, rate, rank, accumulate, mirror, every, prompt):
    if not name:
        raise ValueError("Create a picture set in the first tab.")
    job.start(name, base, style or name, training.Settings(
        steps=int(steps or 0), resolution=int(size), learning_rate=float(rate), rank=int(rank),
        accumulate=int(accumulate), mirror=mirror, preview_every=int(every), preview_prompt=prompt or "",
    ))
    return training_view()


def stop_training():
    if job.running:
        job.stop.set()
        gr.Info("Stopping. What was learned so far is kept.")


def training_view():
    now = job.progress
    text = f"### {now.message}"
    if now.step:
        text += f"\nStep **{now.step} of {now.steps}** ({now.step / now.steps:.0%})"
        text += f' <progress value="{now.step}" max="{now.steps}" style="width:100%"></progress>'
    if now.loss is not None:
        text += f"\n\nAverage error: {now.loss:.4f} (it jumps around; judge by the previews)"
    return text, job.previews, gr.update(interactive=not job.running), gr.update(interactive=job.running)


# ---------- create tab ----------

def style_info(style):
    if not style or style == PLAIN:
        return "Using the base model without your training.", gr.update(interactive=True)
    info = library.read_style(style)
    return (
        f"Write **“{info['phrase']}”** in your description to get what you trained. "
        f"({BASES[info['base']].label.split(' (')[0]}, {info['steps']} steps, {info['images']} pictures)",
        gr.update(value=info["base"], interactive=False),
    )


@guarded
def generate(style, prompt, negative, base, strength, count, shape, size, steps, guidance, seed, bar=gr.Progress()):
    if not gpu.acquire(blocking=False):
        raise ValueError("A training run or another picture is in progress. Please wait for it or stop it first.")
    try:
        stop_generating.clear()
        style = None if style in (None, PLAIN) else style
        key = library.read_style(style)["base"] if style else base
        width, height = training.bucket(*SHAPES[shape], int(size) or BASES[key].size)
        bar(0, desc="Loading the model (the first time, it downloads several GB)")
        paths, used, blocked = generator.generate(
            prompt, style, base, strength, negative, int(count), width, height, int(steps), guidance,
            int(seed if seed is not None else -1),
            lambda now, total: bar((now, total), desc="Drawing"), stop_generating,
        )
    except Exception:
        generator.unload()  # a failed load or a full card must not affect the next try
        raise
    finally:
        gpu.release()
    if blocked:
        gr.Warning("The model's safety filter held back at least one picture. Try another description or seed.")
    return [str(p) for p in paths], f"Seed: {used}. Saved in `{library.DATA / 'outputs'}`" if paths else ""


def refresh(set_name, style):
    sets, styles = library.list_sets(), [PLAIN, *library.list_styles()]
    set_name = set_name if set_name in sets else (sets[0] if sets else None)
    if style not in styles:  # None until something has been trained, so the first result gets chosen
        style = styles[-1] if len(styles) > 1 else None
    return gr.update(choices=sets, value=set_name), gr.update(choices=styles, value=style)


def build() -> gr.Blocks:
    bases = [(b.label, b.key) for b in BASES.values()]
    with gr.Blocks(title="Image Trainer") as page:
        gr.Markdown("# Image Trainer\nTeach an image generator from your own pictures, on your own computer.")
        gr.Markdown(describe_device())
        set_name = gr.Dropdown(label="Picture set", choices=[], interactive=True)

        with gr.Tab("1. Pictures"):
            with gr.Accordion("New picture set", open=True), gr.Row():
                new_name = gr.Textbox(label="Name", placeholder="My dog")
                new_phrase = gr.Textbox(
                    label="What to call it", placeholder="zorbo dog", scale=2,
                    info="A made-up word plus what it is: “zorbo dog”, “inkwave style drawing”.",
                )
                create = gr.Button("Create set", variant="primary")
            files = gr.File(label="Add pictures", file_count="multiple", file_types=FILE_TYPES, height=140)
            set_hint = gr.Markdown()
            gallery = gr.Gallery(label="Pictures", columns=6, height="auto", allow_preview=False, interactive=False)
            selected = gr.State()
            with gr.Row(equal_height=True):
                details = gr.Textbox(
                    label="Extra details", scale=3, placeholder="lying on a red sofa, side view",
                    info="Optional: describe what differs in this picture, so it isn't learned as part of your subject.",
                )
                save_button = gr.Button("Save details")
                remove_button = gr.Button("Remove picture", variant="stop")

        with gr.Tab("2. Train"):
            with gr.Row():
                base = gr.Dropdown(label="Base model", choices=bases, value="sd15")
                style_name = gr.Textbox(label="Name for the result", placeholder="Same as the picture set")
                preview_prompt = gr.Textbox(label="Preview description", placeholder="What you called your pictures")
            with gr.Accordion("Advanced settings", open=False):
                with gr.Row():
                    steps = gr.Number(label="Steps", value=0, minimum=0, precision=0, info="0 = automatic")
                    size = gr.Dropdown(label="Training size", value=0, choices=[
                        ("Automatic", 0), ("512 (less memory)", 512), ("768", 768), ("1024", 1024)])
                    preview_every = gr.Number(
                        label="Preview and save every", value=250, minimum=0, precision=0, info="steps; 0 = only at the end")
                with gr.Row():
                    rate = gr.Number(label="Learning rate", value=1e-4, minimum=1e-6, maximum=1e-2, step=1e-5)
                    rank = gr.Slider(label="Detail (LoRA rank)", minimum=4, maximum=128, step=4, value=16)
                    accumulate = gr.Slider(label="Pictures per step", minimum=1, maximum=8, step=1, value=1)
                mirror = gr.Checkbox(
                    label="Also learn from mirrored pictures", value=True,
                    info="Turn off if left and right matter, for example for text or logos.")
            with gr.Row():
                train_button = gr.Button("Start training", variant="primary")
                stop_button = gr.Button("Stop and keep", variant="stop", interactive=False)
            status = gr.Markdown()
            previews = gr.Gallery(label="Previews", columns=4, interactive=False)

        with gr.Tab("3. Create") as create_tab:
            with gr.Row():
                with gr.Column():
                    style = gr.Dropdown(label="Trained style", choices=[PLAIN], value=None)
                    style_hint = gr.Markdown()
                    prompt = gr.Textbox(label="Describe the picture", lines=3, placeholder="zorbo dog surfing a wave")
                    negative = gr.Textbox(label="Avoid", value=training.NEGATIVE)
                    with gr.Row():
                        count = gr.Slider(label="How many", minimum=1, maximum=8, step=1, value=1)
                        strength = gr.Slider(label="Style strength", minimum=0, maximum=1.5, step=0.05, value=1)
                    shape = gr.Radio(label="Shape", choices=list(SHAPES), value="Square")
                    with gr.Accordion("Advanced settings", open=False):
                        plain_base = gr.Dropdown(label="Base model (when no style is chosen)", choices=bases, value="sd15")
                        picture_size = gr.Dropdown(label="Size", value=0, choices=[
                            ("Automatic", 0), ("512", 512), ("768", 768), ("1024", 1024)])
                        draw_steps = gr.Slider(label="Quality steps", minimum=5, maximum=60, step=1, value=28)
                        guidance = gr.Slider(label="How closely to follow the words", minimum=1, maximum=15, step=0.5, value=7)
                        seed = gr.Number(label="Seed", value=-1, precision=0, info="-1 = random; reuse a seed to repeat a picture")
                    with gr.Row():
                        go = gr.Button("Create", variant="primary")
                        halt = gr.Button("Stop")
                with gr.Column():
                    results = gr.Gallery(label="Result", columns=2, height=560, interactive=False)
                    result_note = gr.Markdown()

        set_view = [gallery, set_hint, selected, details]
        train_view = [status, previews, train_button, stop_button]
        page.load(refresh, [set_name, style], [set_name, style]).then(show_set, set_name, set_view)
        create.click(create_set, [new_name, new_phrase], [set_name, new_name, new_phrase])
        set_name.change(show_set, set_name, set_view)
        files.upload(add_images, [set_name, files], [files, *set_view])
        gallery.select(pick_image, set_name, [selected, details])
        gr.on([save_button.click, details.submit], save_details, [set_name, selected, details], set_view)
        remove_button.click(remove_image, [set_name, selected], set_view)

        train_button.click(start_training, [
            set_name, base, style_name, steps, size, rate, rank, accumulate, mirror, preview_every, preview_prompt,
        ], train_view)
        stop_button.click(stop_training)
        gr.Timer(2).tick(training_view, None, train_view, show_progress="hidden")

        create_tab.select(refresh, [set_name, style], [set_name, style]).then(
            style_info, style, [style_hint, plain_base])
        style.change(style_info, style, [style_hint, plain_base])
        gr.on([go.click, prompt.submit], generate, [
            style, prompt, negative, plain_base, strength, count, shape, picture_size, draw_steps, guidance, seed,
        ], [results, result_note])
        halt.click(stop_generating.set, queue=False)
    return page


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=None)
    parser.add_argument("--no-browser", action="store_true")
    parser.add_argument("--check", action="store_true", help="check that everything is installed, then exit")
    options = parser.parse_args()
    page = build()
    if options.check:
        print(describe_device())
        return
    library.DATA.mkdir(parents=True, exist_ok=True)
    # 127.0.0.1: only this computer can open the page.
    page.launch(
        server_name="127.0.0.1", server_port=options.port, inbrowser=not options.no_browser,
        allowed_paths=[str(library.DATA / name) for name in ("sets", "styles", "outputs")],
        theme=gr.themes.Soft(),
    )


if __name__ == "__main__":
    main()
