"""Turn a 3D Scanner App .glb into Unity-ready assets for the cabin world.

  python prepare_scan.py path/to/scan.glb

Writes into ../Assets/Cabin/:
  Models/Cabin_PC.obj        textured mesh for PC (default 300k triangles)
  Models/Cabin_Quest.obj     textured mesh for Quest (default 90k triangles); also the walkable collider
  Models/world.json          scan bounds and the spawn point (inside, on the ground floor)
  Textures/CabinTexture.jpg  the baked colour texture (max 4096 px, on Quest too: at 2048 its tiny islands blur together)

The scan is one unlit mesh in metres, Y up, with lighting baked into a single texture.
Decimation uses Blender's collapse decimator (run headless through the `bpy` module), which
keeps UVs and copes with a scan's holes and loose bits far better than other tools tried here.

Needs: pip install bpy numpy pillow trimesh rtree   (bpy is Blender as a Python module, ~400 MB)
Takes about two minutes.
"""
import argparse, json, os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "Assets", "Cabin")
Image.MAX_IMAGE_PIXELS = None


def load_scan(glb):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in bpy.context.scene.objects: o.select_set(o in meshes)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1: bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0001)          # the scan splits vertices along UV seams
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.delete_loose(use_verts=True, use_edges=True, use_faces=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    img = next(i for i in bpy.data.images if i.size[0] > 0)
    return ob, img


def decimate(ob, tris, path):
    import bpy
    c = ob.copy(); c.data = ob.data.copy(); bpy.context.collection.objects.link(c)
    m = c.modifiers.new("decimate", "DECIMATE")
    m.ratio = min(1.0, tris / len(ob.data.polygons))
    m.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = c
    bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.ops.object.mode_set(mode="EDIT")                   # collapsing can strand edges; OBJ would write them as lines
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.delete_loose(use_verts=True, use_edges=True, use_faces=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in bpy.context.scene.objects: o.select_set(o == c)
    bpy.ops.wm.obj_export(filepath=path, export_selected_objects=True, export_uv=True, export_normals=False,
                          export_materials=False, export_triangulated_mesh=True, forward_axis="NEGATIVE_Z", up_axis="Y")
    with open(path) as f: body = f.read()                   # point it at the shared material file
    with open(path, "w", newline="\n") as f: f.write("mtllib Cabin.mtl\nusemtl Cabin\n" + body)
    print(f"  {os.path.basename(path)}: {len(c.data.polygons):,} triangles, {os.path.getsize(path)/1e6:.1f} MB")
    return path


def find_spawn(mesh):
    """A spot inside the cabin on the ground floor, as far from walls as possible.

    The ground floor is the most common height of upward-facing triangles in the lower third.
    A candidate counts as inside when rays cast in 12 horizontal directions at chest height all
    hit the scan within 8 m and a ray straight up hits a ceiling. Of those, the one farthest from
    the nearest wall wins, and the spawn faces the longest open view."""
    P = mesh.vertices
    n, area, cen = mesh.face_normals, mesh.area_faces, mesh.triangles_center
    up = n[:, 1] > 0.9
    hist, edges = np.histogram(cen[up, 1], bins=np.arange(P[:, 1].min(), P[:, 1].max() + 0.1, 0.1), weights=area[up])
    ground = float(edges[np.argmax(hist[: max(1, len(hist) // 3)])] + 0.05)
    on_floor = np.nonzero(up & (np.abs(cen[:, 1] - ground) < 0.15) & (area > 1e-4))[0]
    rng = np.random.default_rng(1)
    pick = rng.choice(on_floor, size=min(600, len(on_floor)), replace=False, p=area[on_floor] / area[on_floor].sum())
    cand = cen[pick].copy(); cand[:, 1] = ground + 1.2                 # chest height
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
    if not inside.any():
        raise SystemExit("couldn't find an enclosed spot on the ground floor; set the spawn by hand in world.json")
    i = int(np.argmax(np.where(inside, hit.min(axis=1), -1)))
    yaw = float(np.degrees(ang[int(np.argmax(hit[i]))]))
    print(f"  spawn: {inside.sum()} enclosed candidates; best is {hit[i].min():.2f} m from the nearest wall")
    return [round(float(cand[i][0]), 3), round(ground, 3), round(float(cand[i][2]), 3)], round(yaw, 1)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("glb")
    ap.add_argument("--pc-tris", type=int, default=300_000)
    ap.add_argument("--quest-tris", type=int, default=90_000)
    ap.add_argument("--texture", type=int, default=4096)
    a = ap.parse_args()
    models, textures = os.path.join(OUT, "Models"), os.path.join(OUT, "Textures")
    os.makedirs(models, exist_ok=True); os.makedirs(textures, exist_ok=True)

    ob, img = load_scan(os.path.abspath(a.glb))
    print(f"scan: {len(ob.data.polygons):,} triangles, texture {img.size[0]}x{img.size[1]}")
    decimate(ob, a.pc_tris, os.path.join(models, "Cabin_PC.obj"))
    quest = decimate(ob, a.quest_tris, os.path.join(models, "Cabin_Quest.obj"))
    with open(os.path.join(models, "Cabin.mtl"), "w", newline="\n") as f:
        f.write("newmtl Cabin\nKa 1 1 1\nKd 1 1 1\nmap_Kd ../Textures/CabinTexture.jpg\n")

    tmp = os.path.join(textures, "_scan_texture.png")
    img.filepath_raw = tmp; img.file_format = "PNG"; img.save()
    tex = Image.open(tmp).convert("RGB"); os.remove(tmp)
    if max(tex.size) > a.texture: tex.thumbnail((a.texture, a.texture), Image.LANCZOS)
    tex.save(os.path.join(textures, "CabinTexture.jpg"), quality=90, optimize=True)

    import trimesh
    mesh = trimesh.load(quest, force="mesh")
    spawn, yaw = find_spawn(mesh)
    lo, hi = mesh.bounds
    with open(os.path.join(models, "world.json"), "w", newline="\n") as f:
        json.dump({"min": lo.round(3).tolist(), "max": hi.round(3).tolist(), "spawn": spawn, "spawnYaw": yaw}, f, indent=1)
    print("texture:", tex.size, "bounds:", lo.round(2), hi.round(2), "spawn:", spawn, "facing", yaw)


if __name__ == "__main__":
    main()
