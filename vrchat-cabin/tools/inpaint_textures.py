"""Repaint the parts of the baked textures the scan never saw, with an AI inpainting model (LaMa).

  python inpaint_textures.py work_dir ../Assets/Cabin --model big-lama.pt

bake_model.py copies the scan's colours onto the rebuilt floors, walls and ceilings. Where no
scan surface was near (corners closed up, floor under a bed, wall behind a shelf) it only smears
the colours around, and it saves those texels as work_dir/holes_<part>.png. This repaints them
with LaMa ("Resolution-robust Large Mask Inpainting with Fourier Convolutions", Suvorov et al. 2022;
Apache-2.0), which continues textures such as wood grain, boards and block walls into the gap.

* The model sees only real scan pixels: everything outside the UV islands (read from the part's
  OBJ) and every unseen texel is masked, so it never copies the smeared fill.
* It works in 512 px tiles over the 4096 atlas, skipping tiles without holes. Each tile's result
  is written back before the next, so neighbouring tiles continue each other.
* Only unseen texels inside islands change; everything the scan saw stays exactly as baked.

Model weights: big-lama.pt (TorchScript, 206 MB) from
https://github.com/enesmsahin/simple-lama-inpainting/releases/download/v0.1.0/big-lama.pt
Needs: pip install torch numpy pillow opencv-python-headless   (CPU is fine: a few minutes per atlas)
"""
import argparse, os, time
import numpy as np
import cv2
from PIL import Image

PARTS = ["Floors", "Ceilings", "WallsX", "WallsZ"]
TILE, STEP = 512, 448


def island_mask(obj_path, size):
    """Texels covered by the part's UV triangles."""
    vt, faces = [], []
    with open(obj_path) as f:
        for line in f:
            if line.startswith("vt "): vt.append(line.split()[1:3])
            elif line.startswith("f "): faces.append([int(w.split("/")[1]) - 1 for w in line.split()[1:4]])
    uv = np.array(vt, np.float32)
    px = np.column_stack([uv[:, 0] * size - 0.5, (1 - uv[:, 1]) * size - 0.5])    # OBJ v runs up
    m = np.zeros((size, size), np.uint8)
    cv2.fillPoly(m, list(np.round(px[np.array(faces)]).astype(np.int32)), 255)
    return m > 0


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("work_dir"); ap.add_argument("cabin_dir")
    ap.add_argument("--model", required=True)
    ap.add_argument("--parts", nargs="*", default=PARTS)
    a = ap.parse_args()
    import torch
    torch.set_grad_enabled(False)
    model = torch.jit.load(a.model, map_location="cpu").eval()

    for part in a.parts:
        t0 = time.time()
        tex_path = os.path.join(a.cabin_dir, "Textures", part + ".jpg")
        img = np.array(Image.open(tex_path).convert("RGB"))
        n = img.shape[0]
        holes = np.array(Image.open(os.path.join(a.work_dir, f"holes_{part}.png"))) > 0
        inside = island_mask(os.path.join(a.cabin_dir, "Models", f"Cabin_{part}.obj"), n)
        holes &= inside
        known = inside & ~holes
        done = 0
        for y in range(0, n - TILE + STEP, STEP):
            for x in range(0, n - TILE + STEP, STEP):
                y0, x0 = min(y, n - TILE), min(x, n - TILE)
                h = holes[y0:y0 + TILE, x0:x0 + TILE]
                if not h.any(): continue
                k = known[y0:y0 + TILE, x0:x0 + TILE]
                if k.mean() < 0.02: continue                # nothing real to continue from
                im = torch.from_numpy(img[y0:y0 + TILE, x0:x0 + TILE]).permute(2, 0, 1)[None].float() / 255
                mk = torch.from_numpy((~k).astype(np.float32))[None, None]
                out = model(im * (1 - mk), mk)[0].permute(1, 2, 0).clamp(0, 1).numpy()
                tile = img[y0:y0 + TILE, x0:x0 + TILE]
                tile[h] = (out[h] * 255 + 0.5).astype(np.uint8)
                # what was repainted now counts as known, so the next tile continues it
                known[y0:y0 + TILE, x0:x0 + TILE] |= h
                done += 1
        left = holes & ~known
        if left.any():                                    # islands with no real pixels at all
            img = cv2.inpaint(img, left.astype(np.uint8) * 255, 5, cv2.INPAINT_TELEA)
        Image.fromarray(img).save(tex_path, quality=92, optimize=True)
        print(f"{part}: repainted {holes.sum() / max(inside.sum(), 1) * 100:.1f}% of the surface "
              f"in {done} tiles, {time.time() - t0:.0f}s", flush=True)


if __name__ == "__main__":
    main()
