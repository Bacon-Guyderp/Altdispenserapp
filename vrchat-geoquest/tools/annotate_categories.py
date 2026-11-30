"""Sort every place into the in-game Categories (a place can be in several).

What the photo shows comes first: classify_photos.py looked at every photo and
scored it for each category (art/photo_categories.json.gz). A place gets every
category it scores at least --photo-min for, and always its best one. The map
data below then adds a category the photo also leans towards (--map-min), e.g. a
road the census calls a US highway that looks highway-ish. Places without a
photo score use the map data alone:

  highway   on an interstate, US highway or NC route (--road-types IU leaves NC routes out) (US Census TIGER/Line
            primary + secondary roads, art/nc_highways.json.gz, public domain)
  town      inside a city / town / village / CDP's limits (town_km == 0, from annotate_towns.py)
  remote    "middle of nowhere": outside towns and at least --remote-km from the nearest one
  country   everything else: country roads outside towns

Writes "cats" (all of a place's categories) and "cat" (its best one).
Run after annotate_towns.py.   python annotate_categories.py [--file locations.json]
"""
import argparse, collections, gzip, json, math, os
import numpy as np
from geo_common import DEFAULT_LOCATIONS

HERE = os.path.dirname(os.path.abspath(__file__))
KX = 111.32 * math.cos(math.radians(35.5))
KY = 110.57
CELL = 0.5   # km grid for the road index
CATS = ["highway", "town", "country", "remote"]
PHOTO_SCORES = os.path.join(HERE, "art", "photo_categories.json.gz")


def load_photo_scores():
    if not os.path.exists(PHOTO_SCORES):
        return {}
    with gzip.open(PHOTO_SCORES, "rt", encoding="utf-8") as f:
        d = json.load(f)
    order = [d["cats"].index(c) for c in CATS]
    return {k: [v[i] for i in order] for k, v in d["probs"].items()}


def load_roads(types):
    with gzip.open(os.path.join(HERE, "art", "nc_highways.json.gz"), "rt", encoding="utf-8") as f:
        lines = [ln for ln in json.load(f)["lines"] if ln["t"] in types]
    a, b = [], []
    for ln in lines:
        p = np.array(ln["p"], dtype=np.float64) * [KX, KY]
        a.append(p[:-1]); b.append(p[1:])
    a, b = np.vstack(a), np.vstack(b)
    grid = collections.defaultdict(list)
    lo = np.floor(np.minimum(a, b) / CELL).astype(int)
    hi = np.floor(np.maximum(a, b) / CELL).astype(int)
    for i in range(len(a)):
        for gx in range(lo[i, 0], hi[i, 0] + 1):
            for gy in range(lo[i, 1], hi[i, 1] + 1):
                grid[(gx, gy)].append(i)
    return a, b, grid


def road_km(x, y, a, b, grid):
    gx, gy = int(math.floor(x / CELL)), int(math.floor(y / CELL))
    idx = set()
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            idx.update(grid.get((gx + dx, gy + dy), ()))
    if not idx:
        return 99.0
    idx = np.fromiter(idx, int)
    A, B = a[idx], b[idx]
    ab = B - A
    p = np.array([x, y])
    t = np.clip(((p - A) * ab).sum(1) / np.maximum((ab * ab).sum(1), 1e-12), 0, 1)
    return float(np.sqrt((((A + ab * t[:, None]) - p) ** 2).sum(1)).min())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--file", default=DEFAULT_LOCATIONS)
    ap.add_argument("--highway-m", type=float, default=40, help="max distance from a highway's centre line")
    ap.add_argument("--road-types", default="IUS",
                    help="which roads count as highways: I = interstates, U = US highways, S = NC highways")
    ap.add_argument("--remote-km", type=float, default=8, help="min distance from any town for 'middle of nowhere'")
    ap.add_argument("--photo-min", type=float, default=0.30, help="photo score that puts a place in a category")
    ap.add_argument("--map-min", type=float, default=0.15, help="photo score a map-data category also needs")
    a = ap.parse_args()
    scores = load_photo_scores()
    ra, rb, grid = load_roads(set(a.road_types))
    with open(a.file, encoding="utf-8") as f:
        meta = json.load(f)
    counts = collections.Counter()
    multi = 0
    for p in meta["locations"]:
        d = road_km(p["lon"] * KX, p["lat"] * KY, ra, rb, grid)
        tk = p.get("town_km", -1)
        if d * 1000 <= a.highway_m:
            cat = "highway"
        elif tk == 0:
            cat = "town"
        elif tk is not None and tk >= a.remote_km:
            cat = "remote"
        else:
            cat = "country"
        pr = scores.get(p["key"])
        if pr is None:
            cats = [cat]
        else:
            best = max(range(4), key=lambda k: pr[k])
            cats = {CATS[best]} | {CATS[k] for k in range(4) if pr[k] >= a.photo_min}
            if pr[CATS.index(cat)] >= a.map_min:
                cats.add(cat)                     # the map agrees, and the photo doesn't rule it out
            cats = sorted(cats, key=lambda c: -pr[CATS.index(c)])
            cat = CATS[best]
        p["cat"], p["cats"] = cat, cats
        multi += len(cats) > 1
        for c in cats:
            counts[(c, p.get("kind", "pano"))] += 1
    with open(a.file, "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=0)
    print(f"{len(scores)} photo scores used; {multi} places are in more than one category")
    for c in CATS:
        print(f"{c:8s} {counts[(c, 'pano')]:5d} 360°  {counts[(c, 'flat')]:5d} flat")


if __name__ == "__main__":
    main()
