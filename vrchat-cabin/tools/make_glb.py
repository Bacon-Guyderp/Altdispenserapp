"""Pack the rebuilt cabin into one self-contained glTF binary: Cabin.glb.

  python make_glb.py [--out Cabin.glb] [--quest]

Reads Assets/Cabin/Models/*.obj and Assets/Cabin/Textures/*.jpg (made by bake_model.py) and writes
one mesh per material with the textures embedded. Real-world scale: 1 unit = 1 metre, Y up, ground
floor at y = 0. Materials are marked unlit (KHR_materials_unlit) because the light is in the textures.
Opens in Blender, Windows 3D Viewer, https://gltf-viewer.donmccurdy.com and most 3D tools.
--quest uses the lighter objects mesh (70k instead of 220k triangles).
"""
import argparse, json, os, struct
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
CABIN = os.path.join(os.path.dirname(HERE), "Assets", "Cabin")
PARTS = [("Floors", "Floors"), ("Ceilings", "Ceilings"), ("WallsX", "WallsX"), ("WallsZ", "WallsZ")]


def read_obj(path):
    V, T, F = [], [], []
    with open(path) as f:
        for line in f:
            if line.startswith("v "): V.append(line.split()[1:4])
            elif line.startswith("vt "): T.append(line.split()[1:3])
            elif line.startswith("f "):
                c = [w.split("/") for w in line.split()[1:]]
                for k in range(1, len(c) - 1):              # fan-triangulate, just in case
                    F.append([(int(c[0][0]), int(c[0][1])), (int(c[k][0]), int(c[k][1])), (int(c[k + 1][0]), int(c[k + 1][1]))])
    V = np.array(V, np.float32); T = np.array(T, np.float32); F = np.array(F) - 1
    pairs, inv = np.unique(F.reshape(-1, 2), axis=0, return_inverse=True)
    uv = T[pairs[:, 1]].copy(); uv[:, 1] = 1 - uv[:, 1]       # OBJ v runs up, glTF v runs down
    return V[pairs[:, 0]], uv, inv.reshape(-1).astype(np.uint32)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.join(os.path.dirname(HERE), "Cabin.glb"))
    ap.add_argument("--quest", action="store_true")
    a = ap.parse_args()
    parts = PARTS + [("Objects_Quest" if a.quest else "Objects_PC", "ScanTexture")]
    doc = {"asset": {"version": "2.0", "generator": "vrchat-cabin make_glb.py"}, "scene": 0,
           "scenes": [{"name": "The Cabin", "nodes": []}], "nodes": [], "meshes": [], "materials": [],
           "textures": [], "images": [], "samplers": [{"magFilter": 9729, "minFilter": 9987, "wrapS": 33071, "wrapT": 33071}],
           "accessors": [], "bufferViews": [], "buffers": [], "extensionsUsed": ["KHR_materials_unlit"]}
    blob = bytearray()

    def view(data, target=None):
        while len(blob) % 4: blob.append(0)
        v = {"buffer": 0, "byteOffset": len(blob), "byteLength": len(data)}
        if target: v["target"] = target
        blob.extend(data); doc["bufferViews"].append(v)
        return len(doc["bufferViews"]) - 1

    def accessor(arr, ctype, typ, target, minmax=False):
        acc = {"bufferView": view(arr.tobytes(), target), "componentType": ctype, "count": len(arr), "type": typ}
        if minmax: acc["min"] = arr.min(0).tolist(); acc["max"] = arr.max(0).tolist()
        doc["accessors"].append(acc)
        return len(doc["accessors"]) - 1

    tex_index = {}
    total = 0
    for name, tex in parts:
        if tex not in tex_index:
            with open(os.path.join(CABIN, "Textures", tex + ".jpg"), "rb") as f:
                doc["images"].append({"name": tex, "mimeType": "image/jpeg", "bufferView": view(f.read())})
            doc["textures"].append({"source": len(doc["images"]) - 1, "sampler": 0})
            doc["materials"].append({"name": tex, "doubleSided": True, "extensions": {"KHR_materials_unlit": {}},
                                     "pbrMetallicRoughness": {"baseColorTexture": {"index": len(doc["textures"]) - 1},
                                                              "metallicFactor": 0, "roughnessFactor": 1}})
            tex_index[tex] = len(doc["materials"]) - 1
        P, UV, I = read_obj(os.path.join(CABIN, "Models", f"Cabin_{name}.obj"))
        prim = {"attributes": {"POSITION": accessor(P, 5126, "VEC3", 34962, True), "TEXCOORD_0": accessor(UV, 5126, "VEC2", 34962)},
                "indices": accessor(I, 5125, "SCALAR", 34963), "material": tex_index[tex]}
        doc["meshes"].append({"name": name, "primitives": [prim]})
        doc["nodes"].append({"name": name, "mesh": len(doc["meshes"]) - 1})
        doc["scenes"][0]["nodes"].append(len(doc["nodes"]) - 1)
        total += len(I) // 3
    while len(blob) % 4: blob.append(0)
    doc["buffers"].append({"byteLength": len(blob)})
    js = json.dumps(doc, separators=(",", ":")).encode(); js += b" " * (-len(js) % 4)
    with open(a.out, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(js) + 8 + len(blob)))
        f.write(struct.pack("<I4s", len(js), b"JSON")); f.write(js)
        f.write(struct.pack("<I4s", len(blob), b"BIN\0")); f.write(blob)
    print(f"wrote {a.out}: {total:,} triangles, {os.path.getsize(a.out)/1e6:.1f} MB")


if __name__ == "__main__":
    main()
