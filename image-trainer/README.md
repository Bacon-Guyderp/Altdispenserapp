# Image Trainer

Teach an AI image generator from your own pictures, then make new ones. Everything runs on your
computer, and your pictures are never uploaded.

## Start it

1. Get this folder (`image-trainer`) onto your computer.
2. **Windows:** double-click **`start.bat`**. **Linux / Mac:** run `./start.sh`.

The first start downloads what it needs (several GB, including its own Python) into this folder.
The page then opens in your browser. Keep the black window open while you use it.

**You need:** an NVIDIA graphics card with 6 GB or more, or 12 GB or more for Stable Diffusion XL,
and about 20 GB of free disk space. It also runs without one, but training then takes many hours.

## Use it

1. **Pictures:** create a set, and give your subject a made-up word plus what it is, such as
   `zorbo dog` or `inkwave style drawing`. Add 10–30 varied, sharp pictures. If something shouldn't
   be learned as part of the subject, click the picture and describe it ("on a red sofa").
2. **Train:** press *Start training*. Previews appear as it learns. *Stop and keep* saves what it has learned so far.
3. **Create:** choose your result and use the same words in the description, such as `zorbo dog surfing a wave`.

| Problem | Try |
|---|---|
| Doesn't look like your pictures | More steps, a higher *Style strength*, or more varied pictures |
| Every picture looks like a copy of yours | Fewer steps, or a lower *Style strength* |
| Out of memory | Stable Diffusion 1.5, training size 512, and close games and other programs |

## How it works

Training a generator from nothing takes millions of pictures. This program starts from a finished one
(Stable Diffusion) and trains a small add-on, a LoRA, on yours.

Everything is kept in `data/`: `sets` (your pictures), `styles` (what you trained), `outputs`
(what you made) and `models` (downloads). To back up, copy the first three. Uninstall by deleting the folder.

The base models have their own licences: CreativeML OpenRAIL-M (1.5) and OpenRAIL++-M (XL).
Only train on pictures you have the right to use, and ask people before you train on photos of them.

## Development

`app.py` is the page and `studio/` does the work. The tests train miniature models:

    uv pip install --python .venv pytest
    .venv/bin/python -m pytest tests          (Windows: .venv\Scripts\python)
