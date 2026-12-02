"""Writes Assets/FirHorror/Models/skeleton_parts_lite.txt: the skeleton with about a quarter of the triangles, for
Rattlebone Manor (1,707 skeletons; Quest). Same parts, pivots and look from across a room.

  pip install pyfqmr numpy ; python make_lite_skeleton.py
"""
import os
import numpy as np
import pyfqmr

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "..", "..", "Assets", "FirHorror", "Models", "skeleton_parts.txt")
OUT = os.path.join(HERE, "..", "..", "Assets", "FirHorror", "Models", "skeleton_parts_lite.txt")
KEEP = 0.25


def main():
    parts, cur = [], None
    for line in open(SRC):
        p = line.split()
        if not p or p[0] == "#":
            continue
        if p[0] == "part":
            cur = {"head": line.strip(), "v": [], "uv": [], "t": []}; parts.append(cur)
        elif p[0] == "v":
            cur["v"].append([float(x) for x in p[1:4]]); cur["uv"].append([float(x) for x in p[4:6]])
        elif p[0] == "t":
            cur["t"].append([int(x) for x in p[1:4]])
    out = ["# The skeleton, lighter (tools/mansion/make_lite_skeleton.py from skeleton_parts.txt, about a quarter of the triangles)."]
    tv = tt = 0
    for part in parts:
        v = np.array(part["v"], dtype=np.float64); uv = np.array(part["uv"]); t = np.array(part["t"], dtype=np.int32)
        target = max(40, int(len(t) * KEEP))
        if len(t) > 80:
            # weld vertices that sit in the same place (the source repeats them along its seams), then simplify
            key = np.round(v, 4)
            _, first, inverse = np.unique(key, axis=0, return_index=True, return_inverse=True)
            wv, wt = v[first], inverse.reshape(-1)[t]
            wt = wt[(wt[:, 0] != wt[:, 1]) & (wt[:, 1] != wt[:, 2]) & (wt[:, 0] != wt[:, 2])]
            s = pyfqmr.Simplify()
            s.setMesh(wv, wt.astype(np.int32))
            s.simplify_mesh(target_count=target, aggressiveness=5, preserve_border=False, verbose=0)
            nv, nt, _ = s.getMesh()
            # each new vertex takes the UV of the nearest old one
            d = ((nv[:, None, :] - v[None, :, :]) ** 2).sum(-1)
            nuv = uv[d.argmin(1)]
        else:
            nv, nt, nuv = v, t, uv
        out.append(part["head"])
        out += ["v %.5f %.5f %.5f %.5f %.5f" % (a[0], a[1], a[2], b[0], b[1]) for a, b in zip(nv, nuv)]
        out += ["t %d %d %d" % tuple(x) for x in nt]
        tv += len(nv); tt += len(nt)
        print(part["head"].split()[1], len(v), "->", len(nv), "vertices,", len(t), "->", len(nt), "triangles")
    open(OUT, "w").write("\n".join(out) + "\n")
    print("total", tv, "vertices,", tt, "triangles ->", os.path.relpath(OUT))


if __name__ == "__main__":
    main()
