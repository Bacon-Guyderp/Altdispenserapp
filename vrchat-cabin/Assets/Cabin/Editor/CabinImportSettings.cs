#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the scan, applied whenever Unity imports these files, so nothing needs
/// setting by hand: the meshes come in without materials, animation or normals (the shader is
/// unlit), and textures are 4096 on PC; on Quest (ASTC 6x6) the scan's texture stays 4096 and the
/// baked architecture atlases are 2048.
/// </summary>
public class CabinImportSettings : AssetPostprocessor
{
    const string Root = "Assets/Cabin/";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Root)) return;
        var m = (ModelImporter)assetImporter;
        m.globalScale = 1f;
        m.useFileScale = true;
        m.materialImportMode = ModelImporterMaterialImportMode.None;
        m.importAnimation = false;
        m.animationType = ModelImporterAnimationType.None;
        m.importBlendShapes = false;
        m.importCameras = false;
        m.importLights = false;
        m.addCollider = false;
        m.isReadable = !assetPath.Contains("_PC");           // the others double as MeshColliders
        m.meshCompression = ModelImporterMeshCompression.Off;
        m.optimizeMeshPolygons = true;
        m.optimizeMeshVertices = true;
        m.indexFormat = ModelImporterIndexFormat.UInt32;   // the scan has far more than 65k vertices
        m.importNormals = ModelImporterNormals.None;
        m.importTangents = ModelImporterTangents.None;
        m.generateSecondaryUV = false;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Root + "Textures/")) return;
        var t = (TextureImporter)assetImporter;
        t.textureType = TextureImporterType.Default;
        t.sRGBTexture = true;
        t.mipmapEnabled = true;
        t.streamingMipmaps = true;
        t.anisoLevel = 4;
        t.wrapMode = TextureWrapMode.Clamp;
        t.maxTextureSize = 4096;
        t.textureCompression = TextureImporterCompression.CompressedHQ;
        t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Android", overridden = true,
            // the scan's own texture is thousands of tiny islands that blur together below 4096;
            // the baked atlases are big flat pieces and hold up at 2048
            maxTextureSize = assetPath.EndsWith("ScanTexture.jpg") ? 4096 : 2048,
            format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50,
        });
    }
}
#endif
