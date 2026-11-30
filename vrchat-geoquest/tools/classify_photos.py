"""Look at every photo and score how well it fits each Category, using CLIP
(openai/clip-vit-base-patch16, zero-shot: no training, just text descriptions).

  highway   interstates, freeways, multi-lane / divided highways
  town      town and city streets, neighbourhoods, shops, parking lots
  country   two-lane rural roads with fields, farms, a few houses
  remote    "middle of nowhere": deep woods, swamps, mountains, no buildings

360° photos are cut into four 90° views along the horizon and the views are averaged;
flat photos are scored whole. The result, art/photo_categories.json.gz, maps each
place's key to four probabilities. annotate_categories.py turns those (plus the map
data) into each place's categories. Needs torch + transformers (not in CI):

  pip install torch torchvision --index-url https://download.pytorch.org/whl/cpu
  pip install transformers
  python classify_photos.py --images DIR_WITH_THE_SITE_PHOTOS
"""
import argparse, gzip, json, os, sys
import numpy as np
from PIL import Image
from geo_common import DEFAULT_LOCATIONS

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "art", "photo_categories.json.gz")
CATS = ["highway", "town", "country", "remote"]
BIAS = {"highway": 0.0, "town": 0.0, "country": 0.01, "remote": 0.0}   # calibration, in cosine units
PROMPTS = {
    "highway": ["a photo of an interstate highway",
                "a photo of a divided highway with two or more lanes each way and a grass median",
                "a photo of a freeway with green highway signs and an overpass",
                "a photo of a busy four-lane highway with fast traffic",
                "a dashcam photo of driving on an interstate"],
    "town":    ["a photo of a downtown main street with shops and brick buildings",
                "a photo of a residential neighborhood street lined with houses",
                "a photo of a city street with sidewalks and traffic lights",
                "a photo of a suburban road with stores, gas stations and parking lots",
                "a photo of a small town street"],
    "country": ["a photo of a two-lane rural country road past farm fields",
                "a photo of a narrow two-lane road with a yellow center line through the countryside",
                "a photo of a country road with a few scattered houses and barns",
                "a photo of a rural road with pastures, crops and tree lines",
                "a photo of a backroad in the countryside"],
    "remote":  ["a photo of a remote road through a dense forest with no buildings",
                "a photo of an empty dirt or gravel road in the wilderness",
                "a photo of a winding mountain road deep in the woods",
                "a photo of a lonely road through swamp and marshland",
                "a photo of the middle of nowhere"],
}


def tensor(x):
    """get_*_features returns a tensor in older transformers, an output object in newer ones."""
    return x if hasattr(x, "norm") else x.pooler_output


def views(img, kind):
    if kind != "pano":
        return [img]
    w, h = img.size                       # equirectangular: keep the band around the horizon
    top, bot = int(h * 0.30), int(h * 0.62)
    return [img.crop((int(w * i / 4), top, int(w * (i + 1) / 4), bot)) for i in range(4)]


def embed(a, locs, model, proc, torch):
    """CLIP image embedding of every photo (cached in --cache, so re-scoring with new
    descriptions doesn't have to look at the photos again)."""
    keys, embs = [], []
    if a.cache and os.path.exists(a.cache):
        z = np.load(a.cache, allow_pickle=False)
        keys, embs = list(z["keys"]), list(z["embs"])
    done = set(keys)
    todo = [p for p in locs if p["key"] not in done and os.path.exists(os.path.join(a.images, p.get("file", "")))]
    print(f"{len(todo)} photos to look at ({len(done)} cached)", flush=True)

    def save():
        if a.cache:
            np.savez(a.cache, keys=np.array(keys), embs=np.array(embs, dtype=np.float16))

    batch, owners = [], []

    def flush():
        if not batch:
            return
        with torch.no_grad():
            f = tensor(model.get_image_features(**proc(images=batch, return_tensors="pt")))
            f = f / f.norm(dim=-1, keepdim=True)
        own = np.array(owners)
        for k in dict.fromkeys(owners):
            e = f[torch.from_numpy(own == k)].mean(0)
            keys.append(k); embs.append((e / e.norm()).numpy())
        batch.clear(); owners.clear()

    for i, p in enumerate(todo):
        try:
            img = Image.open(os.path.join(a.images, p["file"])).convert("RGB")
        except Exception as e:
            print("  skip", p["file"], e, file=sys.stderr)
            continue
        for v in views(img, p.get("kind", "pano")):
            batch.append(v); owners.append(p["key"])
        if len(batch) >= a.batch:
            flush()
        if (i + 1) % 500 == 0:
            flush(); save()
            print(f"{i + 1}/{len(todo)}", flush=True)
    flush(); save()
    return keys, np.array(embs, dtype=np.float32)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--images", required=True, help="folder with the photos, named like each place's 'file'")
    ap.add_argument("--file", default=DEFAULT_LOCATIONS)
    ap.add_argument("--model", default="openai/clip-vit-base-patch16")
    ap.add_argument("--batch", type=int, default=32)
    ap.add_argument("--cache", default="", help="where to keep the photo embeddings (.npz)")
    a = ap.parse_args()
    import torch
    from transformers import CLIPModel, CLIPProcessor
    torch.set_num_threads(os.cpu_count() or 4)
    model = CLIPModel.from_pretrained(a.model).eval()
    proc = CLIPProcessor.from_pretrained(a.model)
    with open(a.file, encoding="utf-8") as f:
        locs = json.load(f)["locations"]
    keys, E = embed(a, locs, model, proc, torch)

    with torch.no_grad():
        texts = [t for c in CATS for t in PROMPTS[c]]
        tf = tensor(model.get_text_features(**proc(text=texts, return_tensors="pt", padding=True)))
        tf = (tf / tf.norm(dim=-1, keepdim=True)).numpy()
        scale = model.logit_scale.exp().item()
    owner = np.array([CATS.index(c) for c in CATS for _ in PROMPTS[c]])
    sims = E @ tf.T                                                   # photo x description
    # a category's score is its best-matching description, plus a small calibration offset
    cat_s = np.stack([sims[:, owner == k].max(1) for k in range(len(CATS))], 1) + np.array([BIAS[c] for c in CATS])
    z = scale * cat_s
    pr = np.exp(z - z.max(1, keepdims=True))
    pr /= pr.sum(1, keepdims=True)
    out = {k: [round(float(x), 3) for x in row] for k, row in zip(keys, pr)}
    with gzip.open(OUT, "wt", encoding="utf-8") as f:
        json.dump({"cats": CATS, "model": a.model, "probs": out}, f)
    top = np.bincount(pr.argmax(1), minlength=len(CATS))
    print("wrote", OUT, len(out), "photos; best match:", dict(zip(CATS, top.tolist())))


if __name__ == "__main__":
    main()
