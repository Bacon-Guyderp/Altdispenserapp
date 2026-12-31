"""Everything kept on disk: picture sets, trained styles and generated pictures.

data/sets/<name>/       set.json (phrase + per-picture details) and the pictures
data/styles/<name>/     style.safetensors, info.json and preview pictures
data/outputs/           generated pictures
"""

import json
import os
import re
import shutil
from datetime import datetime
from pathlib import Path

from PIL import Image, ImageOps

try:
    from pillow_heif import register_heif_opener

    register_heif_opener()  # iPhone photos
except ImportError:
    pass

DATA = Path(os.environ.get("IMAGE_TRAINER_DATA", Path(__file__).resolve().parent.parent / "data"))
WEIGHTS = "style.safetensors"
MAX_SIDE = 2048


def clean_name(text: str) -> str:
    """Turn what the user typed into a safe folder name."""
    name = re.sub(r"[^\w -]+", "", text or "").strip()[:60].strip()
    if not name:
        raise ValueError("Please enter a name (letters and numbers).")
    if re.fullmatch(r"(?i)con|prn|aux|nul|com\d|lpt\d", name):
        raise ValueError(f'Windows does not allow "{name}" as a name. Please pick another.')
    return name


def _folders(parent: Path, marker: str) -> list[str]:
    return sorted((p.parent.name for p in parent.glob(f"*/{marker}")), key=str.lower)


# ---------- picture sets ----------

def set_dir(name: str) -> Path:
    return DATA / "sets" / clean_name(name)


def list_sets() -> list[str]:
    return _folders(DATA / "sets", "set.json")


def read_set(name: str) -> dict:
    return json.loads((set_dir(name) / "set.json").read_text("utf-8"))


def _write_set(name: str, info: dict) -> None:
    path = set_dir(name) / "set.json"
    temp = path.with_suffix(".tmp")
    temp.write_text(json.dumps(info, indent=2, ensure_ascii=False), "utf-8")
    temp.replace(path)


def create_set(name: str, phrase: str) -> str:
    folder = set_dir(name)
    phrase = " ".join((phrase or "").split())
    if not phrase:
        raise ValueError("Please enter the words that will stand for your pictures.")
    if folder.exists():
        raise ValueError(f'There is already a picture set called "{folder.name}".')
    folder.mkdir(parents=True)
    _write_set(folder.name, {"phrase": phrase, "details": {}})
    return folder.name


def set_images(name: str) -> list[Path]:
    return sorted(set_dir(name).glob("*.png"))


def add_images(name: str, files: list[str]) -> tuple[int, list[str]]:
    """Copy pictures into a set as upright RGB PNGs. Returns (added, names that failed)."""
    folder, added, failed = set_dir(name), 0, []
    number = max((int(p.stem) for p in set_images(name) if p.stem.isdigit()), default=0)
    for file in files:
        try:
            with Image.open(file) as source:
                picture = ImageOps.exif_transpose(source)
                if picture.mode in ("RGBA", "LA", "PA") or "transparency" in picture.info:
                    picture = picture.convert("RGBA")
                    white = Image.new("RGBA", picture.size, "white")
                    picture = Image.alpha_composite(white, picture)
                picture = picture.convert("RGB")
        except Exception:  # Pillow raises many different types for damaged files
            failed.append(Path(file).name)
            continue
        picture.thumbnail((MAX_SIDE, MAX_SIDE), Image.Resampling.LANCZOS)
        number += 1
        picture.save(folder / f"{number:04}.png")
        added += 1
    return added, failed


def remove_image(name: str, image: str) -> None:
    info = read_set(name)
    info["details"].pop(image, None)
    (set_dir(name) / Path(image).name).unlink(missing_ok=True)
    _write_set(name, info)


def set_details(name: str, image: str, details: str) -> None:
    info = read_set(name)
    info["details"][image] = " ".join((details or "").split())
    _write_set(name, info)


def captions(name: str) -> list[tuple[Path, str]]:
    """Each picture with the full description it is trained on."""
    info = read_set(name)
    result = []
    for path in set_images(name):
        details = info["details"].get(path.name)
        result.append((path, f"{info['phrase']}, {details}" if details else info["phrase"]))
    return result


# ---------- styles ----------

def style_dir(name: str) -> Path:
    return DATA / "styles" / clean_name(name)


def list_styles() -> list[str]:
    return _folders(DATA / "styles", WEIGHTS)


def read_style(name: str) -> dict:
    return json.loads((style_dir(name) / "info.json").read_text("utf-8"))


def new_style_dir(name: str) -> Path:
    """Create the folder for a new style, numbering it if the name is taken."""
    wanted = clean_name(name)
    number = 1
    while True:
        folder = style_dir(wanted if number == 1 else f"{wanted} {number}")
        try:
            folder.mkdir(parents=True)
            return folder
        except FileExistsError:
            number += 1


def discard_style_dir(folder: Path) -> None:
    """Remove the folder of a run that ended before any weights were saved."""
    if not (folder / WEIGHTS).exists():
        shutil.rmtree(folder, ignore_errors=True)


# ---------- generated pictures ----------

def save_output(picture: Image.Image, settings: dict) -> Path:
    from PIL.PngImagePlugin import PngInfo

    folder = DATA / "outputs"
    folder.mkdir(parents=True, exist_ok=True)
    notes = PngInfo()
    notes.add_itxt("settings", json.dumps(settings, ensure_ascii=False))
    path = folder / f"{datetime.now():%Y%m%d-%H%M%S-%f}.png"
    picture.save(path, pnginfo=notes)
    return path
