"""Rattlebone Manor's own surfaces (no trees anywhere): python make_textures.py, then python ../bake_textures.py.

Writes tools/textures/mansion_*.png. They're drawn light and fairly neutral so each room can tint them its own colour:
  mansion_damask   wallpaper: a skull-and-crossbones damask between thin stripes
  mansion_stripe   wallpaper: regency stripes
  mansion_panel    wood wainscot panelling
  mansion_parquet  herringbone parquet floor
  mansion_checker  black-and-white checker tiles
  mansion_stone    big stone flags (the basement)
  mansion_roof     slate roof tiles
  mansion_carpet   the old red carpet's pattern, made neutral so it can be tinted any colour
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "textures")
rng = np.random.default_rng(7)


def noise(size, scale, octaves=4):
    acc = np.zeros((size, size))
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        n = max(2, int(size / scale * 2 ** o))
        small = rng.random((n, n))
        big = np.array(Image.fromarray((small * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)) / 255.0
        acc += big * amp; tot += amp; amp *= 0.5
    return acc / tot


def save(img, name):
    img.save(os.path.join(OUT, name + ".png"))
    print(name, img.size)


def mottle(img, strength):
    a = np.asarray(img).astype(float)
    n = noise(img.width, 96)[..., None]
    a = a * (1 - strength / 2 + n * strength)
    return Image.fromarray(a.clip(0, 255).astype(np.uint8))


def skull(d, cx, cy, s, col):
    d.ellipse([cx - s, cy - s * 1.1, cx + s, cy + s * 0.6], fill=col)                      # cranium
    d.rectangle([cx - s * 0.6, cy + s * 0.3, cx + s * 0.6, cy + s * 0.95], fill=col)        # jaw
    bg = (0, 0, 0, 0)
    d.ellipse([cx - s * 0.62, cy - s * 0.4, cx - s * 0.12, cy + s * 0.12], fill=bg)         # eyes
    d.ellipse([cx + s * 0.12, cy - s * 0.4, cx + s * 0.62, cy + s * 0.12], fill=bg)
    d.polygon([(cx, cy + s * 0.18), (cx - s * 0.14, cy + s * 0.45), (cx + s * 0.14, cy + s * 0.45)], fill=bg)
    for k in (-0.36, -0.12, 0.12, 0.36):
        d.line([(cx + s * k, cy + s * 0.62), (cx + s * k, cy + s * 0.95)], fill=bg, width=max(1, int(s * 0.07)))
    for sgn in (-1, 1):                                                                     # crossed bones behind
        x0, y0, x1, y1 = cx - s * 1.5, cy + sgn * s * 1.25, cx + s * 1.5, cy - sgn * s * 1.25
        d.line([(x0, y0), (x1, y1)], fill=col, width=int(s * 0.28))
        for (x, y) in ((x0, y0), (x1, y1)):
            for o in (-1, 1):
                d.ellipse([x - s * 0.2 + o * s * 0.12, y - s * 0.2 - o * s * 0.12 * sgn, x + s * 0.2 + o * s * 0.12, y + s * 0.2 - o * s * 0.12 * sgn], fill=col)


def damask():
    S = 1024
    base = Image.new("RGB", (S, S), (222, 214, 196))
    lay = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    col = (160, 150, 132, 255)
    for j in range(4):
        for i in range(4):
            cx = i * 256 + (128 if j % 2 else 0) + 64
            cy = j * 256 + 128
            for ox in (-S, 0, S):
                # a diamond frame of little dots, the skull in the middle
                for k in range(16):
                    t = k / 16 * 2 * np.pi
                    x, y = cx + ox + np.cos(t) * 96, cy + np.sin(t) * 112
                    d.ellipse([x - 5, y - 5, x + 5, y + 5], fill=col)
                skull(d, cx + ox, cy, 34, col)
    for x in range(0, S, 128):
        d.line([(x, 0), (x, S)], fill=(190, 180, 160, 255), width=3)
    base.paste(lay, (0, 0), lay)
    save(mottle(base, 0.18), "mansion_damask")


def stripe():
    S = 512
    img = Image.new("RGB", (S, S), (220, 220, 214))
    d = ImageDraw.Draw(img)
    for x in range(0, S, 64):
        d.rectangle([x, 0, x + 26, S], fill=(176, 176, 170))
        d.line([(x + 40, 0), (x + 40, S)], fill=(200, 200, 192), width=4)
    save(mottle(img, 0.14), "mansion_stripe")


def panel():
    S = 512
    grain = noise(S, 18, 3)
    a = np.zeros((S, S, 3))
    streak = np.sin(np.linspace(0, 60, S))[None, :] * 0.06 + grain * 0.25
    a[..., 0] = 200 * (0.8 + streak); a[..., 1] = 160 * (0.8 + streak); a[..., 2] = 120 * (0.8 + streak)
    img = Image.fromarray(a.clip(0, 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    for i in range(2):
        for j in range(2):
            x0, y0 = i * 256 + 24, j * 256 + 24
            d.rectangle([x0, y0, x0 + 208, y0 + 208], outline=(110, 80, 55), width=6)
            d.rectangle([x0 + 10, y0 + 10, x0 + 198, y0 + 198], outline=(230, 195, 150), width=3)
    save(img, "mansion_panel")


def parquet():
    S = 512
    tones = [(196, 140, 88), (176, 122, 74), (210, 156, 100), (160, 110, 66)]
    # basket-weave parquet: 64 px blocks of four boards, alternating direction
    img = Image.new("RGB", (S, S)); d = ImageDraw.Draw(img); k = 0
    for by in range(0, S, 64):
        for bx in range(0, S, 64):
            for s in range(4):
                t = tones[(k := k + 1) % 4]
                if ((bx // 64) + (by // 64)) % 2 == 0: d.rectangle([bx, by + s * 16, bx + 63, by + s * 16 + 15], fill=t, outline=(95, 64, 40))
                else: d.rectangle([bx + s * 16, by, bx + s * 16 + 15, by + 63], fill=t, outline=(95, 64, 40))
    save(mottle(img, 0.2), "mansion_parquet")


def checker():
    S = 512
    img = Image.new("RGB", (S, S))
    d = ImageDraw.Draw(img)
    for j in range(4):
        for i in range(4):
            c = (232, 228, 220) if (i + j) % 2 == 0 else (40, 38, 42)
            d.rectangle([i * 128, j * 128, i * 128 + 127, j * 128 + 127], fill=c, outline=(120, 118, 112))
    save(mottle(img, 0.12), "mansion_checker")


def stone():
    S = 512
    n = noise(S, 40)
    a = (np.stack([n, n, n], -1) * 70 + 120)
    img = Image.fromarray(a.clip(0, 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    for j in range(4):
        off = 64 if j % 2 else 0
        d.line([(0, j * 128), (S, j * 128)], fill=(70, 70, 72), width=5)
        for i in range(3):
            x = (i * 192 + off) % S
            d.line([(x, j * 128), (x, j * 128 + 128)], fill=(70, 70, 72), width=5)
    save(img, "mansion_stone")


def roof():
    S = 512
    img = Image.new("RGB", (S, S), (70, 72, 82))
    d = ImageDraw.Draw(img)
    for j in range(8):
        off = 32 if j % 2 else 0
        for i in range(9):
            x = i * 64 + off - 32
            t = 60 + (i * 7 + j * 13) % 25
            d.rounded_rectangle([x + 2, j * 64 + 2, x + 62, j * 64 + 62], 10, fill=(t, t + 2, t + 12), outline=(35, 35, 42), width=3)
    save(img, "mansion_roof")


def carpet():
    im = Image.open(os.path.join(OUT, "carpet_red.png")).convert("L")
    a = np.asarray(im).astype(float)
    a = (a - a.mean()) * 1.6 + 200
    save(Image.fromarray(np.stack([a, a, a], -1).clip(0, 255).astype(np.uint8)), "mansion_carpet")


if __name__ == "__main__":
    damask(); stripe(); panel(); parquet(); checker(); stone(); roof(); carpet()
