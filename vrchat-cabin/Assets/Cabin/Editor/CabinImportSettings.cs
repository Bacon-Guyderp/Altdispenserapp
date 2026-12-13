#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the scan, applied whenever Unity imports these files, so nothing needs
/// setting by hand: the meshes come in without materials, animation or normals (the shader is
/// unlit), and the texture is 4096 on PC and 4096 ASTC 6x6 on Quest. The scan's texture is thousands
/// of tiny islands, and at 2048 they blur into each other.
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
        m.isReadable = assetPath.Contains("Quest");          // the Quest mesh doubles as the MeshCollider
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
            name = "Android", overridden = true, maxTextureSize = 4096,
            format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50,
        });
    }
}
#endif
