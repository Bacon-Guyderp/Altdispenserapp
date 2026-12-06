"""Pack Assets/SCPFoundation for Unity, two ways (no Unity needed):

  SCPFoundation.unitypackage   Assets > Import Package > Custom Package
  SCPFoundation-folder.zip     fallback: unzip into the Unity project folder (next to Assets/)

A .unitypackage is a gzipped tar with one folder per asset, named by the asset's
GUID, holding `asset` (the file), `asset.meta` and `pathname`. This writer mirrors
Unity's own exporter: a directory entry per GUID, plain ustar headers, and a
gzip stream without an embedded file name. GUIDs come from each path, so
re-importing a newer package updates files in place instead of duplicating them.
The zip carries the same .meta files, so both routes give identical GUIDs.

  python make_unitypackage.py
"""
import argparse, gzip, hashlib, io, os, sys, tarfile, time, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
SKIP = {".keep", ".DS_Store"}


def guid(path):
    return hashlib.md5(("scp-foundation:" + path).encode("utf-8")).hexdigest()


def meta(path, g, is_dir):
    head = f"fileFormatVersion: 2\nguid: {g}\n"
    tail = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
    if is_dir:
        return head + "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n" + tail
    ext = os.path.splitext(path)[1].lower()
    if ext == ".cs":
        return head + ("MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n"
                       "  executionOrder: 0\n  icon: {instanceID: 0}\n") + tail
    if ext == ".shader":
        return head + "ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n" + tail
    if ext in (".json", ".txt", ".md"):
        return head + "TextScriptImporter:\n  externalObjects: {}\n" + tail
    if ext in (".png", ".jpg"):
        return head + texture_importer(os.path.basename(path), is_normal_map(path)) + tail
    if ext in (".ogg", ".mp3", ".wav"):
        # Vorbis. Short effects are decompressed on load so they play instantly; the long ones stay compressed.
        # songs (in a folder under Audio/, e.g. Audio/012/) stay compressed too
        song = os.path.basename(os.path.dirname(path)) != "Audio"
        load = 1 if song or os.path.basename(path).startswith(("machine", "siren", "scream")) else 0
        return head + ("AudioImporter:\n  externalObjects: {}\n  serializedVersion: 7\n  defaultSettings:\n"
                       f"    serializedVersion: 2\n    loadType: {load}\n    sampleRateSetting: 0\n    sampleRateOverride: 44100\n"
                       "    compressionFormat: 1\n    quality: 0.5\n    conversionMode: 0\n    preloadAudioData: 0\n"
                       "  platformSettingOverrides: {}\n  forceToMono: 0\n  normalize: 1\n  loadInBackground: 1\n"
                       "  ambisonic: 0\n  3D: 1\n") + tail
    if ext in (".fbx", ".obj"):
        # a static model: no rig, animation, cameras or lights; materials embedded, textures found next to it
        return head + ("ModelImporter:\n  serializedVersion: 22200\n  internalIDToNameTable: []\n  externalObjects: {}\n"
                       "  materials:\n    materialImportMode: 2\n    materialName: 0\n    materialSearch: 1\n    materialLocation: 1\n"
                       "  animations:\n    importAnimation: 0\n  meshes:\n    globalScale: 1\n    meshCompression: 1\n"
                       "    addColliders: 0\n    isReadable: 0\n    importCameras: 0\n    importLights: 0\n"
                       "    importBlendShapes: 0\n    useFileScale: 1\n    optimizeMeshPolygons: 1\n    optimizeMeshVertices: 1\n"
                       "  animationType: 0\n") + tail
    if ext == ".mat":
        return head + "NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 2100000\n" + tail
    return head + "DefaultImporter:\n  externalObjects: {}\n" + tail


# Import settings baked into each texture's .meta, so the maps are right the moment Unity imports them.
#   name: (max size, mipmaps, sRGB, readable, point filter, uncompressed)
TEXTURES = {
    "FacilityMap.png":     (2048, True,  True,  False, False, False),
}
ASTC_6x6, RGBA32 = 50, 4


def is_normal_map(path):
    """A model's normal map: mostly that lavender blue, around (128, 128, 255). The models' materials use these
    as normal maps, so they must be imported as normal maps (or Unity stops the import with a "Fix now" dialog)."""
    if "/Models/" not in path.replace(os.sep, "/"):
        return False
    try:
        from PIL import Image
    except ImportError:
        sys.exit("make_unitypackage: Pillow is needed to spot the models' normal maps (pip install pillow)")
    src = os.path.join(PROJECT, path)
    with Image.open(src) as im:
        im = im.convert("RGB")
        im.thumbnail((64, 64))
        px = list(im.getdata())
    n = len(px)
    r, g, b = (sum(p[i] for p in px) / n for i in range(3))
    return b > 200 and 100 < r < 160 and 100 < g < 160


def texture_importer(name, normal=False):
    size, mips, srgb, readable, point, raw = TEXTURES.get(name, (2048, True, True, False, False, False))
    if normal:
        srgb = False
    plat = lambda target, over, fmt: (
        f"  - serializedVersion: 3\n    buildTarget: {target}\n    maxTextureSize: {size}\n    resizeAlgorithm: 0\n"
        f"    textureFormat: {fmt}\n    textureCompression: {0 if raw else 1}\n    compressionQuality: 50\n"
        f"    crunchedCompression: 0\n    allowsAlphaSplitting: 0\n    overridden: {int(over)}\n"
        f"    androidETC2FallbackOverride: 0\n    forceMaximumCompressionQuality_BC6H_BC7: 0\n")
    return ("TextureImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 12\n"
            f"  mipmaps:\n    mipMapMode: 0\n    enableMipMap: {int(mips)}\n    sRGBTexture: {int(srgb)}\n"
            f"  isReadable: {int(readable)}\n"
            f"  textureSettings:\n    serializedVersion: 2\n    filterMode: {0 if point else 1}\n    aniso: 1\n"
            "    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n"
            f"  nPOTScale: 0\n  textureType: {1 if normal else 0}\n  textureShape: 1\n  maxTextureSize: {size}\n"
            f"  alphaUsage: 1\n  textureFormat: 1\n  platformSettings:\n"
            + plat("DefaultTexturePlatform", False, -1)
            + plat("Standalone", raw, RGBA32 if raw else -1)
            + plat("Android", True, RGBA32 if raw else ASTC_6x6))


def collect():
    root = os.path.join(PROJECT, "Assets", "SCPFoundation")
    entries = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = sorted(d for d in dirnames if not d.startswith("."))
        rel_dir = os.path.relpath(dirpath, PROJECT).replace(os.sep, "/")
        entries.append((rel_dir, None))
        for f in sorted(filenames):
            if f in SKIP or f.endswith(".meta"):
                continue
            entries.append((rel_dir + "/" + f, os.path.join(dirpath, f)))
    return entries


def write_unitypackage(out, entries):
    mtime = int(time.time())

    def add(tar, name, data=None):
        info = tarfile.TarInfo(name)
        info.mtime = mtime
        info.uname = info.gname = ""
        if data is None:
            info.type = tarfile.DIRTYPE
            info.mode = 0o755
            tar.addfile(info)
        else:
            info.size = len(data)
            info.mode = 0o644
            tar.addfile(info, io.BytesIO(data))

    buf = io.BytesIO()
    with tarfile.open(fileobj=buf, mode="w", format=tarfile.USTAR_FORMAT) as tar:
        for path, src in entries:
            g = guid(path)
            add(tar, g)                                   # the GUID folder itself, like Unity's exporter
            if src:
                with open(src, "rb") as fh:
                    add(tar, f"{g}/asset", fh.read())
            add(tar, f"{g}/asset.meta", meta(path, g, src is None).encode("utf-8"))
            add(tar, f"{g}/pathname", path.encode("utf-8"))
    with open(out, "wb") as f, gzip.GzipFile(filename="", mode="wb", fileobj=f, mtime=mtime) as gz:
        gz.write(buf.getvalue())


def write_zip(out, entries):
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for path, src in entries:
            g = guid(path)
            z.writestr(path + ".meta", meta(path, g, src is None))
            if src:
                z.write(src, path)
            else:
                z.writestr(path + "/", "")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.join(PROJECT, "SCPFoundation.unitypackage"))
    ap.add_argument("--zip", default=None, help="also write the folder zip here (default: next to --out)")
    a = ap.parse_args()
    entries = collect()
    write_unitypackage(a.out, entries)
    zip_out = a.zip or os.path.join(os.path.dirname(os.path.abspath(a.out)), "SCPFoundation-folder.zip")
    write_zip(zip_out, entries)
    files = sum(1 for _, s in entries if s)
    print(f"wrote {a.out} ({os.path.getsize(a.out) / 1e6:.1f} MB) and {zip_out} "
          f"({os.path.getsize(zip_out) / 1e6:.1f} MB): {files} files")


if __name__ == "__main__":
    main()
