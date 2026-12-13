"""Texture the rebuilt cabin from the scan and export the finished model. Runs Blender headless (bpy).

  python bake_model.py rebuild_dir ../Assets/Cabin [--atlas 4096] [--objects-tris 220000] [--quest-objects-tris 70000]

Input (from rebuild_geometry.py): architecture_*.obj, objects.obj, scan_full.obj, scan_texture.jpg.

* Architecture (the clean floors, ceilings, and walls facing X and Z) gets new UVs, one island per
  flat piece, and the scan's colour is baked onto it from the original 8192 texture (Cycles,
  selected-to-active): four 4096 atlases, the same detail as one 8192 at a quarter of the memory.
  Spots the scan never saw (filled holes) are filled from the colours around them.
* Objects (furniture, stairs and everything else kept as scanned) are decimated and keep their
  UVs into the scan's original texture, which ships unchanged.

Writes, in the Unity project's layout:
  Models/Cabin_{Floors,Ceilings,WallsX,WallsZ}.obj   the clean architecture, one OBJ per baked atlas
  Models/Cabin_Objects_PC.obj, Cabin_Objects_Quest.obj   scanned objects, UVs into ScanTexture.jpg
  Models/world.json                                  bounds and spawn point (from rebuild_geometry.py)
  Textures/{Floors,Ceilings,WallsX,WallsZ}.jpg, ScanTexture.jpg 1 unit = 1 m, Y up, ground floor at y = 0.
"""
import argparse, os, shutil, sys, time
import numpy as np

AX = dict(forward_axis="NEGATIVE_Z", up_axis="Y")
GROUPS = ["Floors", "Ceilings", "WallsX", "WallsZ"]


def log(*a): print(time.strftime("%H:%M:%S"), *a, flush=True)


def import_obj(path, name):
    import bpy
    bpy.ops.wm.obj_import(filepath=path, **AX)
    ob = bpy.context.selected_objects[0]; ob.name = name
    ob.data.materials.clear()
    return ob


def edit(ob, fn):
    import bpy
    for o in bpy.context.scene.objects: o.select_set(o == ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    fn(bpy.ops.mesh)
    bpy.ops.object.mode_set(mode="OBJECT")


def fill_unbaked(px, miss):
    """Push-pull fill: replace missed pixels with a blur of the baked pixels around them,
    so filled patches of wall take the colour of the wall beside them."""
    import cv2
    levels, w, c = [], (~miss).astype(np.float32), px.astype(np.float32)
    c = c * w[..., None]
    while min(w.shape) > 4:
        levels.append((c, w))
        c = cv2.resize(c, (c.shape[1] // 2, c.shape[0] // 2), interpolation=cv2.INTER_AREA) * 4
        w = cv2.resize(w, (w.shape[1] // 2, w.shape[0] // 2), interpolation=cv2.INTER_AREA) * 4
    fill = c / np.maximum(w, 1e-6)[..., None]
    for c, w in reversed(levels):
        up = cv2.resize(fill, (c.shape[1], c.shape[0]), interpolation=cv2.INTER_LINEAR)
        a = np.clip(w, 0, 1)[..., None]
        fill = (c / np.maximum(w, 1e-6)[..., None]) * a + up * (1 - a)
    out = px.astype(np.float32).copy()
    out[miss] = fill[miss]
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rebuild_dir"); ap.add_argument("out_dir")
    ap.add_argument("--atlas", type=int, default=4096)
    ap.add_argument("--objects-tris", type=int, default=220_000)
    ap.add_argument("--quest-objects-tris", type=int, default=70_000)
    a = ap.parse_args()
    import bpy
    src, out = os.path.abspath(a.rebuild_dir), os.path.abspath(a.out_dir)
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)

    objs = import_obj(os.path.join(src, "objects.obj"), "Objects")
    scan = import_obj(os.path.join(src, "scan_full.obj"), "Scan")
    log("imported objects", len(objs.data.polygons), "and scan", len(scan.data.polygons))

    # Objects: weld, decimate (UVs are kept), tidy.
    edit(objs, lambda m: (m.remove_doubles(threshold=0.0005), m.select_all(action="SELECT"),
                          m.delete_loose(use_verts=True, use_edges=True, use_faces=False)))
    d = objs.modifiers.new("dec", "DECIMATE"); d.ratio = min(1.0, a.objects_tris / len(objs.data.polygons))
    d.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = objs; bpy.ops.object.modifier_apply(modifier=d.name)
    edit(objs, lambda m: m.delete_loose(use_verts=True, use_edges=True, use_faces=False))
    log("objects decimated to", len(objs.data.polygons))

    # Materials. The scan's texture drives the bake source and the objects.
    scan_img = bpy.data.images.load(os.path.join(src, "scan_texture.jpg"))
    def textured(name, img):
        m = bpy.data.materials.new(name)
        if not m.node_tree: m.use_nodes = True
        nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        return m, t
    scan_mat, _ = textured("ScanSource", scan_img); scan.data.materials.append(scan_mat)
    obj_mat, _ = textured("Objects", scan_img); objs.data.materials.append(obj_mat)

    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 1
    sc.render.bake.use_selected_to_active = True
    sc.render.bake.use_cage = False
    sc.render.bake.cage_extrusion = 0.06
    sc.render.bake.max_ray_distance = 0.16
    sc.render.bake.margin = 0
    sc.render.bake.use_pass_direct = False; sc.render.bake.use_pass_indirect = False
    sc.render.bake.use_pass_color = True
    from PIL import Image

    parts = []
    for g in GROUPS:
        arch = import_obj(os.path.join(src, f"architecture_{g}.obj"), g)
        # Weld each piece's shared edges, then one UV island per flat piece.
        edit(arch, lambda m: m.remove_doubles(threshold=0.001))
        for uvl in list(arch.data.uv_layers): arch.data.uv_layers.remove(uvl)
        arch.data.uv_layers.new(name="UVMap")
        edit(arch, lambda m: __import__("bpy").ops.uv.smart_project(angle_limit=np.radians(30), island_margin=0.0015, area_weight=0.0,
                                                 correct_aspect=True, scale_to_bounds=False))
        atlas = bpy.data.images.new(g, a.atlas, a.atlas, alpha=False)
        mat, tex = textured(g, atlas); arch.data.materials.append(mat); mat.node_tree.nodes.active = tex
        for o in sc.objects: o.select_set(o in (scan, arch))
        bpy.context.view_layer.objects.active = arch
        t0 = time.time()
        bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"})
        px = np.empty(a.atlas * a.atlas * 4, np.float32); atlas.pixels.foreach_get(px)
        px = px.reshape(a.atlas, a.atlas, 4)[..., :3]
        miss = px.max(axis=2) < 1 / 512                       # Blender leaves texels no ray reached pure black
        # Texels inside UV islands that no ray reached: what the scan never saw. Saved for
        # inpaint_textures.py, which repaints them; until then they get the colours around them.
        import cv2
        arch.data.calc_loop_triangles()
        uvd = arch.data.uv_layers.active.data
        tris = np.array([[uvd[l].uv[:] for l in t.loops] for t in arch.data.loop_triangles], np.float32)
        inside = np.zeros((a.atlas, a.atlas), np.uint8)
        cv2.fillPoly(inside, list(np.round(tris * a.atlas - 0.5).astype(np.int32)), 255)
        inside = cv2.erode(inside, np.ones((3, 3), np.uint8))   # island edges are half-covered texels
        holes = (miss & (inside > 0)).astype(np.uint8) * 255
        Image.fromarray(np.flipud(holes)).save(os.path.join(src, f"holes_{g}.png"))
        log(f"{g}: {holes.mean() / 255 / max(inside.mean() / 255, 1e-9) * 100:.1f}% of the surface was never seen by the scan")
        px = fill_unbaked(px, miss)
        Image.fromarray((np.flipud(np.clip(px, 0, 1)) * 255 + 0.5).astype(np.uint8)).save(os.path.join(out, f"{g}.png"), optimize=True)
        del px, miss
        tex.image = bpy.data.images.load(os.path.join(out, f"{g}.png"))
        bpy.data.images.remove(atlas)
        log(f"{g}: {len(arch.data.polygons):,} triangles, baked {a.atlas}px in {time.time()-t0:.0f}s")
        parts.append(arch)
    shutil.copy(os.path.join(src, "scan_texture.jpg"), os.path.join(out, "ScanTexture.jpg"))

    # Export in the Unity project's layout: one OBJ per material, so each gets its own texture without
    # relying on submesh order. Objects also get a lighter copy for Quest.
    bpy.data.objects.remove(scan)
    models, textures = os.path.join(out, "Models"), os.path.join(out, "Textures")
    os.makedirs(models, exist_ok=True); os.makedirs(textures, exist_ok=True)
    def export(ob, name, tex):
        for o in sc.objects: o.select_set(o == ob)
        path = os.path.join(models, name + ".obj")
        bpy.ops.wm.obj_export(filepath=path, export_selected_objects=True, export_uv=True, export_normals=False,
                              export_materials=False, export_triangulated_mesh=True, **AX)
        with open(path) as f: body = f.read()
        with open(path, "w", newline="\n") as f: f.write(f"mtllib {name}.mtl\nusemtl {name}\n" + body)
        with open(os.path.join(models, name + ".mtl"), "w", newline="\n") as f:
            f.write(f"newmtl {name}\nKd 1 1 1\nmap_Kd ../Textures/{tex}\n")
        log(f"  {name}.obj: {len(ob.data.polygons):,} triangles, {os.path.getsize(path)/1e6:.1f} MB")
    for ob, g in zip(parts, GROUPS):
        export(ob, f"Cabin_{g}", f"{g}.jpg")
        Image.open(os.path.join(out, f"{g}.png")).save(os.path.join(textures, f"{g}.jpg"), quality=92, optimize=True)
        os.remove(os.path.join(out, f"{g}.png"))
    export(objs, "Cabin_Objects_PC", "ScanTexture.jpg")
    d = objs.modifiers.new("dec", "DECIMATE"); d.ratio = min(1.0, a.quest_objects_tris / len(objs.data.polygons))
    d.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = objs; bpy.ops.object.modifier_apply(modifier=d.name)
    edit(objs, lambda m: m.delete_loose(use_verts=True, use_edges=True, use_faces=False))
    export(objs, "Cabin_Objects_Quest", "ScanTexture.jpg")
    os.replace(os.path.join(out, "ScanTexture.jpg"), os.path.join(textures, "ScanTexture.jpg"))
    shutil.copy(os.path.join(src, "world.json"), os.path.join(models, "world.json"))
    log("done")

if __name__ == "__main__":
    main()
