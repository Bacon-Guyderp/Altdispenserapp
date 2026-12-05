#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// The world's textures are baked for one platform at a time (DXT1 on PC; half size, ASTC 8x8 on Quest). Switching
/// the build platform re-bakes them in place, so every material keeps its texture and an Android upload never carries
/// PC-format textures (which Quest can't use and would have to unpack).
/// </summary>
public class FirPlatformTextures : IActiveBuildTargetChanged
{
    public int callbackOrder { get { return 0; } }

    public void OnActiveBuildTargetChanged(BuildTarget previous, BuildTarget now)
    {
        if (AssetDatabase.FindAssets("Tex_", new[] { "Assets/FirHorror/Generated" }).Length == 0) return;   // nothing baked yet
        int n = FirCheckBuilder.BakeTextures();
        Debug.Log("Fir Warning: re-baked " + n + " textures for " + now);
    }
}
#endif
