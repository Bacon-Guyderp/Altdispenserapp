"""Rebuild the scan's architecture as clean geometry, at real-world scale (1 unit = 1 m).

  python rebuild_geometry.py scan.glb out_dir

Steps:
 1. Square up: the walls' dominant direction (from the normals of vertical triangles) is turned
    onto the X/Z axes, and the ground floor is moved to y = 0. Gravity (Y) comes from the phone,
    so it is already true.
 2. Planes: for each of the six axis directions, triangles facing that way are histogrammed by
    their offset along it. Every peak holding enough area is a floor, ceiling or wall plane.
 3. Each plane's triangles are drawn into a 2 cm mask. Cracks are closed, specks dropped, and a
    hole is filled when it is small or when scanned objects stand in front of it (the wall behind a
    shelf, the floor under a bed). Holes with nothing in front of them stay open: windows, doorways,
    stairwells. The mask's outline becomes flat polygons, exactly on the plane.
 4. Everything that isn't part of a plane (furniture, stairs, clutter) is kept as scanned, minus
    loose specks, so it can be decimated and re-textured with the rest.

Writes out_dir/architecture_{Floors,Ceilings,WallsX,WallsZ}.obj (clean planes), out_dir/objects.obj (scanned objects, original UVs),
out_dir/scan_full.obj and scan_texture.jpg (the whole scan in the new frame, the bake source),
out_dir/world.json (bounds, and a spawn point inside on the ground floor),
out_dir/transform.json (the rotation and offset applied) and out_dir/planes.json (what was found).
"""
import json, os, sys
import numpy as np
import cv2
from shapely.geometry import Polygon
from shapely.ops import unary_union
import trimesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scan_glb import read_glb

CELL = 0.02          # mask resolution, m
BAND = 0.04          # triangles within this distance of a plane belong to it
MIN_PLANE = 0.8      # m2 of scanned surface for a plane to count
MIN_PIECE = 0.08     # m2; smaller pieces of a plane are dropped
SMALL_HOLE = 0.12    # m2; holes up to this size are always filled
FRONT = 1.2          # m in front of a plane searched for objects hiding an enclosed hole
NEAR = 0.35          # m; object parts this close to a plane hide it, and it may grow behind them
GROW = 0.6           # m; how far a plane may grow behind such objects
AXES = [(0, 1), (0, -1), (1, 1), (1, -1), (2, 1), (2, -1)]
NAMES = ["+X", "-X", "+Y", "-Y", "+Z", "-Z"]


def face_frame(P, F):
    a, b, c = P[F[:, 0]], P[F[:, 1]], P[F[:, 2]]
    n = np.cross(b - a, c - a); ar = np.linalg.norm(n, axis=1) / 2
    n /= np.maximum(ar[:, None] * 2, 1e-12)
    return n, ar, (a + b + c) / 3


def square_up(P, F):
    n, ar, _ = face_frame(P, F)
    vert = np.abs(n[:, 1]) < 0.2
    ang = np.degrees(np.arctan2(n[:, 2], n[:, 0])) % 90
    h, e = np.histogram(ang[vert], bins=180, range=(0, 90), weights=ar[vert])
    peak = e[np.argmax(h)] + 0.25
    d = ((ang - peak + 45) % 90) - 45
    m = vert & (np.abs(d) < 3)
    yaw = peak + np.average(d[m], weights=ar[m])
    t = np.radians(yaw)
    R = np.array([[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]])
    Pr = P @ R.T
    n, ar, cen = face_frame(Pr, F)
    up = n[:, 1] > 0.94
    h, e = np.histogram(cen[up, 1], bins=np.arange(Pr[:, 1].min(), Pr[:, 1].min() + 2, 0.01), weights=ar[up])
    ground = e[np.argmax(h)] + 0.005
    Pr[:, 1] -= ground
    return Pr, {"yaw_degrees": float(yaw), "rotation": R.tolist(), "ground_offset": float(ground)}


def find_planes(n, ar, cen):
    planes = []
    for k, (ax, s) in enumerate(AXES):
        sel = (n[:, ax] * s) > np.cos(np.radians(20))
        co, w = cen[sel, ax], ar[sel]
        e = np.arange(co.min() - 0.05, co.max() + 0.05, 0.01)
        h, _ = np.histogram(co, bins=e, weights=w)
        sm = np.convolve(h, np.ones(2 * int(BAND / 0.01) + 1), "same")
        taken = np.zeros(len(sm), bool)
        for i in np.argsort(-sm):                 # greedy: biggest peak first, then mask its band
            if sm[i] < MIN_PLANE: break
            if taken[i]: continue
            lo, hi = max(0, i - 8), min(len(sm), i + 9)
            taken[lo:hi] = True
            # refine the offset: area-weighted median of triangles in the band
            c0 = e[i] + 0.005
            band = np.abs(co - c0) < BAND
            off = float(np.median(np.repeat(co[band], np.maximum(1, (w[band] / w[band].mean()).astype(int))))) if band.any() else c0
            planes.append({"axis": ax, "sign": s, "name": NAMES[k], "offset": round(off, 4), "area": round(float(sm[i]), 2)})
    return planes


def other_axes(ax):
    return [a for a in (0, 1, 2) if a != ax]


def plane_polygons(P, F, n, cen, ar, pl, objects_mask):
    ax, s, off = pl["axis"], pl["sign"], pl["offset"]
    u, v = other_axes(ax)
    mine = ((n[:, ax] * s) > np.cos(np.radians(25))) & (np.abs(cen[:, ax] - off) < BAND)
    if ar[mine].sum() < MIN_PLANE * 0.5:
        return [], mine
    tri = P[F[mine]][:, :, [u, v]]
    lo = tri.reshape(-1, 2).min(0) - 0.3; hi = tri.reshape(-1, 2).max(0) + 0.3
    W, H = (np.ceil((hi - lo) / CELL)).astype(int) + 1
    to_px = lambda xy: np.round((xy - lo) / CELL).astype(np.int32)
    mask = np.zeros((H, W), np.uint8)
    cv2.fillPoly(mask, list(to_px(tri)), 255)
    # Objects in front of the plane (within FRONT m), drawn the same way: where they cover a hole,
    # the hole is the plane hidden behind them, not an opening.
    d = (cen[:, ax] - off) * s
    front = objects_mask & (d > 0.03) & (d < FRONT)
    fmask = np.zeros_like(mask)
    if front.any():
        ft = P[F[front]][:, :, [u, v]]
        inside = ((ft >= lo) & (ft <= hi)).all(axis=(1, 2))
        if inside.any(): cv2.fillPoly(fmask, list(to_px(ft[inside])), 255)
        fmask = cv2.dilate(fmask, np.ones((9, 9), np.uint8))
    k = lambda r: cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * r + 1, 2 * r + 1))
    mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, k(4))           # 8 cm cracks
    mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, k(2))            # whiskers
    # Fill holes: connected regions of background not touching the border.
    inv = (mask == 0).astype(np.uint8)
    nlab, lab, stats, _ = cv2.connectedComponentsWithStats(inv, connectivity=4)
    for i in range(1, nlab):
        x, y, w_, h_, area = stats[i]
        if x == 0 or y == 0 or x + w_ >= W or y + h_ >= H: continue
        hole = lab == i
        a_m2 = area * CELL * CELL
        covered = (fmask[hole] > 0).mean()
        if a_m2 <= SMALL_HOLE or covered > 0.6:
            mask[hole] = 255
    # Grow the surface behind objects standing right against it (parts within NEAR of it), up to GROW,
    # so a floor continues under a shelf even where the hidden patch reaches the room's edge.
    near = objects_mask & (d > 0.03) & (d < NEAR)
    if near.any():
        nt = P[F[near]][:, :, [u, v]]
        inside = ((nt >= lo) & (nt <= hi)).all(axis=(1, 2))
        nmask = np.zeros_like(mask)
        if inside.any(): cv2.fillPoly(nmask, list(to_px(nt[inside])), 255)
        nmask = cv2.dilate(nmask, k(3))
        grow = mask.copy()
        for _ in range(int(GROW / CELL / 3)):
            grow = cv2.bitwise_or(grow, cv2.bitwise_and(cv2.dilate(grow, k(3)), nmask))
        mask = grow
    # Drop small pieces.
    nlab, lab, stats, _ = cv2.connectedComponentsWithStats(mask, connectivity=8)
    for i in range(1, nlab):
        if stats[i][4] * CELL * CELL < MIN_PIECE: mask[lab == i] = 0
    contours, hier = cv2.findContours(mask, cv2.RETR_CCOMP, cv2.CHAIN_APPROX_SIMPLE)
    polys = []
    if hier is None: return polys, mine
    hier = hier[0]
    px = lambda c: c.reshape(-1, 2).astype(float) * CELL + lo
    for i, c in enumerate(contours):
        if hier[i][3] != -1 or len(c) < 3: continue
        holes = []; j = hier[i][2]
        while j != -1:
            if len(contours[j]) >= 3: holes.append(px(contours[j]))
            j = hier[j][0]
        poly = Polygon(px(c), holes).buffer(0)
        poly = poly.simplify(0.025, preserve_topology=True)
        if not poly.is_empty: polys.append(poly)
    return polys, mine


SNAP = 0.30         # m; an edge this close to a perpendicular plane it meets is moved onto it


def close_corners(planes, shapes):
    """Scans are ragged where surfaces meet. Move each polygon edge that ends near a perpendicular
    plane onto that plane, so walls reach the floor and ceiling and meet each other at corners.

    Works per coordinate: a polygon vertex's u (or v) coordinate snaps to the offset of a plane along
    that axis when that plane has geometry within SNAP of the vertex. Polygons here are almost all
    axis-aligned, so snapping coordinates independently keeps their edges straight."""
    from shapely.geometry import Point
    from shapely.strtree import STRtree
    unions = [unary_union(sh) if sh else None for sh in shapes]
    out = []
    for pl, sh in zip(planes, shapes):
        ax = pl["axis"]; uv = other_axes(ax)
        # candidate planes along each in-plane axis
        cands = {a: [(i, q) for i, q in enumerate(planes) if q["axis"] == a and unions[i] is not None] for a in uv}

        def snap_xy(x, y):
            p3 = [0.0, 0.0, 0.0]; p3[ax] = pl["offset"]; p3[uv[0]] = x; p3[uv[1]] = y
            res = [x, y]
            for k, a in enumerate(uv):
                best, bd = None, SNAP
                for i, q in cands[a]:
                    d = abs(p3[a] - q["offset"])
                    if d >= bd: continue
                    qa, qb = other_axes(a)          # where is p3 in q's plane? must be near q's geometry
                    near = unions[i].distance(Point(p3[qa], p3[qb]))
                    if near < SNAP + 0.05: best, bd = q["offset"], d
                if best is not None: res[k] = best
            return res

        new = []
        for poly in sh:
            geoms = list(poly.geoms) if hasattr(poly, "geoms") else [poly]
            for g in geoms:
                ext = [snap_xy(x, y) for x, y in g.exterior.coords]
                holes = [[snap_xy(x, y) for x, y in h.coords] for h in g.interiors]
                q = Polygon(ext, [h for h in holes if len(h) >= 4])
                q = q.buffer(0)
                if q.is_empty: continue
                # snapping only ever grows a surface into the gap beside it; keep the original too
                new.append(unary_union([q, g]).buffer(0.001).buffer(-0.001).simplify(0.01, preserve_topology=True))
        out.append(new)
    return out


def triangulate(polys, pl):
    ax, s, off = pl["axis"], pl["sign"], pl["offset"]
    u, v = other_axes(ax)
    V, Fs = [], []
    geoms = []
    for p in polys:
        geoms += list(p.geoms) if hasattr(p, "geoms") else [p]
    for g in geoms:
        if g.area < MIN_PIECE: continue
        verts2, faces = trimesh.creation.triangulate_polygon(g, engine="earcut")
        v3 = np.zeros((len(verts2), 3)); v3[:, u] = verts2[:, 0]; v3[:, v] = verts2[:, 1]; v3[:, ax] = off
        # wind so the face normal points along the plane's normal
        if len(faces):
            nn = np.cross(v3[faces[0][1]] - v3[faces[0][0]], v3[faces[0][2]] - v3[faces[0][0]])
            if nn[ax] * s < 0: faces = faces[:, ::-1]
        Fs.append(faces + sum(len(x) for x in V)); V.append(v3)
    if not V: return np.zeros((0, 3)), np.zeros((0, 3), int)
    return np.concatenate(V), np.concatenate(Fs)


# The architecture is written in four parts, each later baked to its own atlas.
GROUPS = ["Floors", "Ceilings", "WallsX", "WallsZ"]


def group_of(pl):
    if pl["axis"] == 1: return "Floors" if pl["sign"] > 0 else "Ceilings"
    return "WallsX" if pl["axis"] == 0 else "WallsZ"


def write_obj(path, V, Fc, UV=None):
    with open(path, "w", newline="\n") as f:
        f.write("".join(f"v {x:.5f} {y:.5f} {z:.5f}\n" for x, y, z in V))
        if UV is not None:
            f.write("".join(f"vt {a:.6f} {b:.6f}\n" for a, b in UV))
            f.write("".join(f"f {a+1}/{a+1} {b+1}/{b+1} {c+1}/{c+1}\n" for a, b, c in Fc))
        else:
            f.write("".join(f"f {a+1} {b+1} {c+1}\n" for a, b, c in Fc))


def find_spawn(mesh):
    """A spot inside on the ground floor (y = 0), as far from walls as possible.

    A candidate counts as inside when rays cast in 12 horizontal directions at chest height all
    hit something within 8 m and a ray straight up hits a ceiling. Of those, the one farthest from
    the nearest wall wins, facing the longest open view."""
    n, area, cen = mesh.face_normals, mesh.area_faces, mesh.triangles_center
    on_floor = np.nonzero((n[:, 1] > 0.9) & (np.abs(cen[:, 1]) < 0.1) & (area > 1e-4))[0]
    rng = np.random.default_rng(1)
    pick = rng.choice(on_floor, size=min(800, len(on_floor)), replace=False, p=area[on_floor] / area[on_floor].sum())
    cand = cen[pick].copy(); cand[:, 1] = 1.2
    ang = np.radians(np.arange(0, 360, 30))
    dirs = np.column_stack([np.sin(ang), np.zeros_like(ang), np.cos(ang)])
    O = np.repeat(cand, len(dirs), axis=0); D = np.tile(dirs, (len(cand), 1))
    hit = np.full(len(O), np.inf)
    loc, ray, _ = mesh.ray.intersects_location(O, D, multiple_hits=False)
    hit[ray] = np.linalg.norm(loc - O[ray], axis=1)
    hit = hit.reshape(len(cand), len(dirs))
    roof = np.zeros(len(cand), bool)
    _, ray, _ = mesh.ray.intersects_location(cand, np.tile([0, 1, 0], (len(cand), 1)), multiple_hits=False)
    roof[ray] = True
    inside = (hit < 8).all(axis=1) & roof & (hit.min(axis=1) > 0.5)
    if not inside.any(): raise SystemExit("no enclosed spot on the ground floor; set the spawn by hand in world.json")
    i = int(np.argmax(np.where(inside, hit.min(axis=1), -1)))
    return [round(float(cand[i][0]), 3), 0.0, round(float(cand[i][2]), 3)], round(float(np.degrees(ang[int(np.argmax(hit[i]))])), 1)


def main(glb, out):
    os.makedirs(out, exist_ok=True)
    P, UV, F, img = read_glb(glb)
    P, xf = square_up(P, F)
    n, ar, cen = face_frame(P, F)
    planes = find_planes(n, ar, cen)
    print(f"square-up: turned {xf['yaw_degrees']:.2f} deg, ground floor moved by {-xf['ground_offset']:+.3f} m; {len(planes)} planes")
    # First pass: which triangles belong to any plane (so the rest are "objects").
    in_plane = np.zeros(len(F), bool)
    for pl in planes:
        ax, s = pl["axis"], pl["sign"]
        in_plane |= ((n[:, ax] * s) > np.cos(np.radians(25))) & (np.abs(cen[:, ax] - pl["offset"]) < BAND)
    objects = ~in_plane
    shapes = [plane_polygons(P, F, n, cen, ar, pl, objects)[0] for pl in planes]
    shapes = close_corners(planes, shapes)
    groups = {g: ([], []) for g in GROUPS}
    for pl, polys in zip(planes, shapes):
        V, Fc = triangulate(polys, pl)
        pl["rebuilt_m2"] = round(float(sum(p.area for p in polys)), 2)
        AV, AF = groups[group_of(pl)]
        if len(Fc):
            AF.append(Fc + sum(len(x) for x in AV)); AV.append(V)
        print(f"  {pl['name']} at {pl['offset']:+.3f} m: scanned {pl['area']:.1f} m2 -> rebuilt {pl['rebuilt_m2']:.1f} m2, {len(Fc)} triangles")
    ntri = 0
    for g, (AV, AF) in groups.items():
        write_obj(os.path.join(out, f"architecture_{g}.obj"), np.concatenate(AV), np.concatenate(AF))
        ntri += sum(len(f) for f in AF)
    AF = range(ntri)
    # Objects: the scan's other triangles, with their original UVs, minus loose specks.
    m = trimesh.Trimesh(P, F[objects], process=False)
    comps = trimesh.graph.connected_component_labels(m.face_adjacency, node_count=len(m.faces))
    area_c = np.bincount(comps, weights=m.area_faces)
    keep = area_c[comps] > 0.01
    OF = F[objects][keep]
    used, inv = np.unique(OF.reshape(-1), return_inverse=True)
    write_obj(os.path.join(out, "objects.obj"), P[used], inv.reshape(-1, 3),
              np.column_stack([UV[used, 0], 1 - UV[used, 1]]))
    # The whole scan in the same frame, for baking its texture onto the new model.
    write_obj(os.path.join(out, "scan_full.obj"), P, F, np.column_stack([UV[:, 0], 1 - UV[:, 1]]))
    with open(os.path.join(out, "scan_texture.jpg"), "wb") as f: f.write(img)
    json.dump(xf, open(os.path.join(out, "transform.json"), "w"), indent=1)
    allV = [np.concatenate(groups[g][0]) for g in GROUPS]
    allF, base = [], 0
    for g, V in zip(GROUPS, allV):
        allF.append(np.concatenate(groups[g][1]) + base); base += len(V)
    allF.append(inv.reshape(-1, 3) + base); allV.append(P[used])
    walk = trimesh.Trimesh(np.concatenate(allV), np.concatenate(allF), process=False)
    spawn, yaw = find_spawn(walk)
    lo, hi = walk.bounds
    json.dump({"min": lo.round(3).tolist(), "max": hi.round(3).tolist(), "spawn": spawn, "spawnYaw": yaw},
              open(os.path.join(out, "world.json"), "w"), indent=1)
    print("spawn", spawn, "facing", yaw)
    json.dump(planes, open(os.path.join(out, "planes.json"), "w"), indent=1)
    print(f"architecture: {len(AF):,} triangles, {sum(p['rebuilt_m2'] for p in planes):.0f} m2; "
          f"objects: {len(OF):,} scanned triangles kept ({(~keep).sum():,} in loose specks dropped)")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
