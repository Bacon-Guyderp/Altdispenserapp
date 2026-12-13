"""Pack Assets/Cabin for Unity, two ways (no Unity needed):

  TheCabin.unitypackage   Assets > Import Package > Custom Package
  TheCabin-folder.zip     fallback: unzip into the Unity project folder (next to Assets/)

A .unitypackage is a gzipped tar with one folder per asset, named by the asset's GUID,
holding `asset` (the file), `asset.meta` and `pathname`. GUIDs come from each path, so
re-importing a newer package updates files in place instead of duplicating them.
Import settings for the scan are also applied by Assets/Cabin/Editor/CabinImportSettings.cs.

  python make_unitypackage.py [--out path/TheCabin.unitypackage]
"""
import argparse, gzip, hashlib, io, os, tarfile, time, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
SKIP = {".keep", ".DS_Store"}
TAIL = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"


def guid(path):
    return hashlib.md5(("the-cabin:" + path).encode("utf-8")).hexdigest()


def meta(path, g, is_dir):
    head = f"fileFormatVersion: 2\nguid: {g}\n"
    if is_dir:
        return head + "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n" + TAIL
    ext = os.path.splitext(path)[1].lower()
    if ext == ".cs":
        return head + ("MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n"
                       "  executionOrder: 0\n  icon: {instanceID: 0}\n") + TAIL
    if ext == ".shader":
        return head + "ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n" + TAIL
    if ext in (".json", ".txt", ".md"):
        return head + "TextScriptImporter:\n  externalObjects: {}\n" + TAIL
    if ext == ".obj":
        # Unity fills in the rest; CabinImportSettings sets materials off, 32-bit indices and so on.
        return head + "ModelImporter:\n  serializedVersion: 22200\n  externalObjects: {}\n  materials:\n    materialImportMode: 0\n" + TAIL
    if ext in (".png", ".jpg"):
        # the scan's own texture is thousands of tiny islands that blur together below 4096 on Quest;
        # the baked architecture atlases are big flat pieces and hold up at 2048
        return head + texture_importer(quest=4096 if path.endswith("ScanTexture.jpg") else 2048) + TAIL
    return head + "DefaultImporter:\n  externalObjects: {}\n" + TAIL


ASTC_6x6 = 50


def texture_importer(size=4096, quest=2048):
    plat = lambda target, over, fmt, mx: (
        f"  - serializedVersion: 3\n    buildTarget: {target}\n    maxTextureSize: {mx}\n    resizeAlgorithm: 0\n"
        f"    textureFormat: {fmt}\n    textureCompression: 2\n    compressionQuality: 50\n"
        f"    crunchedCompression: 0\n    allowsAlphaSplitting: 0\n    overridden: {int(over)}\n"
        f"    androidETC2FallbackOverride: 0\n    forceMaximumCompressionQuality_BC6H_BC7: 0\n")
    return ("TextureImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 12\n"
            "  mipmaps:\n    mipMapMode: 0\n    enableMipMap: 1\n    sRGBTexture: 1\n  isReadable: 0\n"
            "  streamingMipmaps: 1\n"
            "  textureSettings:\n    serializedVersion: 2\n    filterMode: 1\n    aniso: 4\n"
            "    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n"
            f"  nPOTScale: 1\n  textureType: 0\n  textureShape: 1\n  maxTextureSize: {size}\n"
            "  alphaUsage: 0\n  textureFormat: 1\n  platformSettings:\n"
            + plat("DefaultTexturePlatform", False, -1, size)
            + plat("Standalone", False, -1, size)
            + plat("Android", True, ASTC_6x6, quest))


def collect():
    root = os.path.join(PROJECT, "Assets", "Cabin")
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
            add(tar, g)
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
    ap.add_argument("--out", default=os.path.join(PROJECT, "TheCabin.unitypackage"))
    ap.add_argument("--zip", default=None, help="also write the folder zip here (default: next to --out)")
    a = ap.parse_args()
    entries = collect()
    write_unitypackage(a.out, entries)
    zip_out = a.zip or os.path.join(os.path.dirname(os.path.abspath(a.out)), "TheCabin-folder.zip")
    write_zip(zip_out, entries)
    files = sum(1 for _, s in entries if s)
    print(f"wrote {a.out} ({os.path.getsize(a.out) / 1e6:.1f} MB) and {zip_out} "
          f"({os.path.getsize(zip_out) / 1e6:.1f} MB): {files} files")


if __name__ == "__main__":
    main()
