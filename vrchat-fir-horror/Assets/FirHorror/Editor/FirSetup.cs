#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Fir Warning > One-Click Setup. Imports TextMeshPro's essentials if they're missing, creates
/// "Assets/FirHorror/Fir Warning.unity", builds the systems check into it, saves
/// it and adds it to Build Settings. Offered automatically the first time the package is imported.
/// </summary>
[InitializeOnLoad]
public static class FirSetup
{
    public const string ScenePath = "Assets/FirHorror/Fir Warning.unity";
    const string PendingKey = "FirWarning.setupPending";
    const string TmpTriedKey = "FirWarning.tmpImportTried";
    const string WorldKey = "FirWarning.setupWorld";   // "mansion" sets up Rattlebone Manor instead
    static bool Mansion => EditorPrefs.GetString(WorldKey, "") == "mansion";
    static string AskedKey => "FirWarning.askedOnce." + Application.dataPath.GetHashCode();

    static FirSetup()
    {
        EditorApplication.delayCall += OnEditorLoaded;
    }

    static void OnEditorLoaded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(PendingKey)) { Continue(); return; }
        if (File.Exists(ScenePath) || File.Exists(FirCheckBuilder.MansionScene) || EditorPrefs.GetBool(AskedKey)) return;
        EditorPrefs.SetBool(AskedKey, true);
        int pick = EditorUtility.DisplayDialogComplex("Fir Warning",
                "Set up a world now?\n\nFir Warning: the scene 'Fir Warning' with the whole horror world built in.\n\n" +
                "Rattlebone Manor: a separate world, a mansion of gags (308 rooms and 261 secret rooms, each with a skeleton host).\n\n" +
                "Either is ready to test and upload. You can also run them later from Fir Warning > One-Click Setup or Rattlebone Manor > One-Click Setup.",
                "Fir Warning", "Later", "Rattlebone Manor");
        if (pick == 0) Run();
        else if (pick == 2) RunMansion();
    }

    [MenuItem("Rattlebone Manor/One-Click Setup", priority = 0)]
    public static void RunMansion()
    {
        if (EditorSceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorPrefs.SetString(WorldKey, "mansion");
        EditorPrefs.SetBool(PendingKey, true);
        EditorPrefs.DeleteKey(TmpTriedKey);
        Continue();
    }

    [MenuItem("Fir Warning/One-Click Setup", priority = 0)]
    public static void Run()
    {
        if (EditorSceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorPrefs.SetString(WorldKey, "fir");
        EditorPrefs.SetBool(PendingKey, true);
        EditorPrefs.DeleteKey(TmpTriedKey);
        Continue();
    }

    static void Continue()
    {
        if (FindType("VRCSceneDescriptor") == null)
        {
            Stop("This project doesn't have the VRChat Worlds SDK.\n\nCreate the project with the VRChat Creator Companion " +
                 "(Worlds, SDK 3.5 or newer), then import FirWarning.unitypackage again.");
            return;
        }
        if (Resources.Load("TMP Settings") == null)
        {
            if (EditorPrefs.GetBool(TmpTriedKey))
            {
                Stop("TextMeshPro's essentials didn't import.\n\nUse Window > TextMeshPro > Import TMP Essential Resources, " +
                     "then run Fir Warning > One-Click Setup again.");
                return;
            }
            EditorPrefs.SetBool(TmpTriedKey, true);
            string pkg = new[]
            {
                "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage",
                "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage",
            }.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
            if (pkg == null)
            {
                Stop("Couldn't find TextMeshPro's essentials package.\n\nUse Window > TextMeshPro > Import TMP Essential Resources, " +
                     "then run Fir Warning > One-Click Setup again.");
                return;
            }
            AssetDatabase.importPackageCompleted += OnTmpImported;
            AssetDatabase.ImportPackage(pkg, false);
            return;
        }

        EditorPrefs.DeleteKey(PendingKey);
        EditorPrefs.DeleteKey(TmpTriedKey);
        if (Mansion) { EditorPrefs.DeleteKey(WorldKey); FirCheckBuilder.MansionSetup(); return; }
        var scene = File.Exists(ScenePath)
            ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
            : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorUtility.DisplayProgressBar("Fir Warning", "Building the world...", 0.5f);
        bool ok;
        try { ok = FirCheckBuilder.Build(true); }
        finally { EditorUtility.ClearProgressBar(); }
        if (!ok) return;

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.ToList();
        if (!list.Any(s => s.path == ScenePath))
        {
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
        EditorUtility.DisplayDialog("Fir Warning is ready",
            "Built the systems check into the scene 'Fir Warning'.\n\nNext: VRChat SDK > Show Control Panel > Builder, then Build & Test, " +
            "and press every button in the lobby. Each says PASS or FAIL on itself.",
            "OK");
    }

    static void OnTmpImported(string packageName)
    {
        AssetDatabase.importPackageCompleted -= OnTmpImported;
        EditorApplication.delayCall += Continue;
    }

    static void Stop(string message)
    {
        EditorPrefs.DeleteKey(PendingKey);
        EditorPrefs.DeleteKey(TmpTriedKey);
        EditorUtility.DisplayDialog("Fir Warning setup", message, "OK");
    }

    static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
        .FirstOrDefault(t => t.Name == name);
}
/// <summary>Re-bakes the textures in the right compression when you switch between PC and Android (Quest).</summary>
public class FirPlatformWatcher : UnityEditor.Build.IActiveBuildTargetChanged
{
    public int callbackOrder => 0;

    public void OnActiveBuildTargetChanged(BuildTarget previousTarget, BuildTarget newTarget)
    {
        if (AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/FirHorror/Data/textures_baked.txt") == null) return;
        FirCheckBuilder.BakeTextures();
    }
}
#endif
