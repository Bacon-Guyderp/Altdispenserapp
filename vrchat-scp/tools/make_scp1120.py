"""SCP-1120's model: the Fir Warning skeleton, crusted in volcanic rock.

  python make_scp1120.py path/to/skeleton_parts_lite.txt path/to/skeleton.png

Takes the lighter skeleton from the Fir Warning world (vrchat-fir-horror: Models/skeleton_parts_lite.txt and
tools/textures/skeleton.png) and writes:
  * Assets/SCPFoundation/Models/SCP-1120.obj: one static mesh (the parts put back together at their pivots,
    arms hanging), 1.74 m tall, feet at 0, facing +z, in metres. OBJ is right-handed, so x is mirrored here
    and Unity's importer mirrors it back.
  * Assets/SCPFoundation/Models/SCP-1120.png: Fir Warning's own skeleton texture, unchanged.
Add --rock to turn the texture into grey, pitted volcanic rock instead (patches of bone showing through).
Only the model and its texture are reused, none of Fir Warning's skeleton behaviour.
"""
import math, os, random, shutil, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.join(os.path.dirname(HERE), "Assets", "SCPFoundation", "Models")


def load_parts(path):
    parts, order = {}, []
    cur = None
    for line in open(path, encoding="utf-8"):
        p = line.split()
        if not p or p[0].startswith("#"):
            continue
        if p[0] == "part":
            cur = dict(parent=None if p[2] == "-" else p[2], pivot=tuple(map(float, p[3:6])), v=[], t=[])
            parts[p[1]] = cur
            order.append(p[1])
        elif p[0] == "v":
            cur["v"].append(tuple(map(float, p[1:6])))
        elif p[0] == "t":
            cur["t"].append(tuple(map(int, p[1:4])))
    return parts, order


def world_pivot(parts, name):
    x = y = z = 0.0
    while name is not None:
        px, py, pz = parts[name]["pivot"]
        x, y, z = x + px, y + py, z + pz
        name = parts[name]["parent"]
    return x, y, z


def write_obj(parts, order, path):
    lines = ["# SCP-1120: the Fir Warning skeleton (see tools/make_scp1120.py)", "mtllib SCP-1120.mtl", "o SCP-1120", "usemtl Rock"]
    base = 0
    minY = min(world_pivot(parts, n)[1] + v[1] for n in order for v in parts[n]["v"])
    for n in order:
        ox, oy, oz = world_pivot(parts, n)
        for (x, y, z, u, v) in parts[n]["v"]:
            lines.append(f"v {-(x + ox):.5f} {y + oy - minY:.5f} {z + oz:.5f}")
            lines.append(f"vt {u:.5f} {v:.5f}")
    for n in order:
        for (a, b, c) in parts[n]["t"]:
            ia, ib, ic = base + a + 1, base + b + 1, base + c + 1
            lines.append(f"f {ia}/{ia} {ib}/{ib} {ic}/{ic}")
        base += len(parts[n]["v"])
    open(path, "w").write("\n".join(lines) + "\n")
    open(os.path.join(os.path.dirname(path), "SCP-1120.mtl"), "w").write(
        "newmtl Rock\nKd 1.0 1.0 1.0\nmap_Kd SCP-1120.png\n")


def value_noise(w, h, cell, seed):
    rnd = random.Random(seed)
    gw, gh = w // cell + 2, h // cell + 2
    g = [[rnd.random() for _ in range(gw)] for _ in range(gh)]
    out = [[0.0] * w for _ in range(h)]
    for y in range(h):
        fy = y / cell
        y0 = int(fy); ty = fy - y0
        ty = ty * ty * (3 - 2 * ty)
        for x in range(w):
            fx = x / cell
            x0 = int(fx); tx = fx - x0
            tx = tx * tx * (3 - 2 * tx)
            a = g[y0][x0] + (g[y0][x0 + 1] - g[y0][x0]) * tx
            b = g[y0 + 1][x0] + (g[y0 + 1][x0 + 1] - g[y0 + 1][x0]) * tx
            out[y][x] = a + (b - a) * ty
    return out


def rock_texture(src, path, size=512):
    im = Image.open(src).convert("RGB").resize((size, size), Image.BILINEAR)
    px = im.load()
    big = value_noise(size, size, 64, 1)       # where bone shows through
    mid = value_noise(size, size, 12, 2)       # lumpy crust
    rnd = random.Random(3)
    out = Image.new("RGB", (size, size))
    op = out.load()
    for y in range(size):
        for x in range(size):
            r, g, b = px[x, y]
            lum = (0.3 * r + 0.59 * g + 0.11 * b) / 255.0
            m = mid[y][x]
            # basalt grey with a little warmth, lumpy, and with the bone's own shading underneath
            k = 0.16 + 0.22 * m + 0.18 * lum
            rock = (k * 255 * 1.04, k * 255 * 1.0, k * 255 * 0.95)
            if rnd.random() < 0.06:              # vesicles: small dark pits
                rock = tuple(c * 0.45 for c in rock)
            t = max(0.0, min(1.0, (big[y][x] - 0.72) / 0.08))     # broken crust: the bone underneath
            op[x, y] = tuple(int(max(0, min(255, rock[i] * (1 - t) + (r, g, b)[i] * 0.85 * t))) for i in range(3))
    out.save(path, optimize=True)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--rock"]
    if len(args) != 2:
        sys.exit(__doc__)
    parts, order = load_parts(args[0])
    os.makedirs(MODELS, exist_ok=True)
    write_obj(parts, order, os.path.join(MODELS, "SCP-1120.obj"))
    tex = os.path.join(MODELS, "SCP-1120.png")
    if "--rock" in sys.argv:
        rock_texture(args[1], tex)
    else:
        shutil.copyfile(args[1], tex)
    nv = sum(len(p["v"]) for p in parts.values())
    nt = sum(len(p["t"]) for p in parts.values())
    print(f"wrote SCP-1120.obj ({nv} vertices, {nt} triangles) and SCP-1120.png")
