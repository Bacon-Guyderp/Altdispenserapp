import os
import sys
from pathlib import Path

import pytest
from PIL import Image

os.environ.setdefault("GRADIO_ANALYTICS_ENABLED", "False")
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from studio import library, models  # noqa: E402

TINY = {
    "sd15": models.BaseModel("sd15", "tiny", "hf-internal-testing/tiny-stable-diffusion-torch", 64, variant=None),
    "sdxl": models.BaseModel(
        "sdxl", "tiny xl", "hf-internal-testing/tiny-stable-diffusion-xl-pipe", 64, xl=True, variant=None
    ),
}


@pytest.fixture(autouse=True)
def data(tmp_path, monkeypatch):
    monkeypatch.setattr(library, "DATA", tmp_path / "data")
    return tmp_path / "data"


@pytest.fixture
def tiny(monkeypatch):
    for key, base in TINY.items():
        monkeypatch.setitem(models.BASES, key, base)
    return TINY


@pytest.fixture
def pictures(tmp_path):
    files = []
    for i, (size, colour) in enumerate([((90, 60), "red"), ((60, 90), "blue"), ((70, 70), "green")]):
        path = tmp_path / f"in{i}.jpg"
        Image.new("RGB", size, colour).save(path)
        files.append(str(path))
    return files


@pytest.fixture
def filled_set(pictures):
    name = library.create_set("My dog", "zorbo dog")
    library.add_images(name, pictures)
    return name
