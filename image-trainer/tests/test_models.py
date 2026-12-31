"""Real training and generation, on miniature models (a few MB, downloaded once)."""

import threading

import pytest
from PIL import Image, ImageChops

from studio import library
from studio.generation import Generator
from studio.training import Settings, bucket, fit, train


def run(name, base, stop=None, report=None, **settings):
    folder = library.new_style_dir("Result")
    seen = []
    options = {"steps": 6, "preview_every": 3, "preview_steps": 2, "learning_rate": 1e-2, "rank": 4} | settings
    done = train(name, base, Settings(**options), folder, report or seen.append, stop or threading.Event())
    return folder, done, seen


def test_bucket_keeps_shape():
    assert bucket(100, 100, 512) == (512, 512)
    wide = bucket(3000, 2000, 512)
    assert wide[0] > wide[1] and all(side % 64 == 0 for side in wide)
    assert fit(Image.new("RGB", (333, 100)), (640, 384))[0].size == (640, 384)


@pytest.mark.parametrize("key", ["sd15", "sdxl"])
def test_train_then_generate(tiny, filled_set, key):
    folder, done, seen = run(filled_set, tiny[key])
    assert done == 6
    assert [p.preview.name for p in seen if p.preview] == ["preview-00003.png", "preview-00006.png"]
    assert library.list_styles() == ["Result"]
    assert not (folder / "partial.safetensors").exists()

    make = Generator()
    options = {"steps": 3, "seed": 7}
    plain = make.generate("zorbo dog", base_key=key, **options)[0]
    styled = make.generate("zorbo dog", style="Result", **options)[0]
    off = make.generate("zorbo dog", style="Result", strength=0.0, **options)[0]
    plain_again = make.generate("zorbo dog", base_key=key, **options)[0]
    if not (plain and styled and off and plain_again):
        pytest.fail("The safety filter blanked a test picture")
    differs = lambda a, b: ImageChops.difference(Image.open(a[0]), Image.open(b[0])).getbbox() is not None
    assert differs(plain, styled), "the style must change the picture"
    assert not differs(plain, off), "strength 0 must give the plain model"
    assert not differs(plain, plain_again), "the style must be fully removed again"


def test_stopping_keeps_what_was_learned(tiny, filled_set):
    stop = threading.Event()
    folder, done, _ = run(
        filled_set, tiny["sd15"], stop, lambda p: stop.set() if p.step == 2 else None, steps=50
    )
    assert done == 2
    assert library.read_style(folder.name)["steps"] == 2


def test_empty_set_is_refused(tiny):
    with pytest.raises(ValueError, match="empty"):
        run(library.create_set("Nothing", "x"), tiny["sd15"])
