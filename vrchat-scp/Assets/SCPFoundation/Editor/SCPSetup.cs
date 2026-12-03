#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// SCP Foundation > One-Click Setup. Imports TextMeshPro's essentials if they're missing,
/// creates "Assets/SCPFoundation/SCP Foundation.unity", builds the facility into it, saves it
/// and adds it to Build Settings. Offered automatically the first time the package is imported.
/// The steps survive the editor reload that a package import causes.
/// </summary>
[InitializeOnLoad]
public static class SCPSetup
{
    public const string ScenePath = "Assets/SCPFoundation/SCP Foundation.unity";
    const string PendingKey = "SCPFoundation.setupPending";
    const string TmpTriedKey = "SCPFoundation.tmpImportTried";
    const string WaitsKey = "SCPFoundation.setupWaits";
    const int MaxWaits = 20;
    static string AskedKey => "SCPFoundation.askedOnce." + Application.dataPath.GetHashCode();

    static SCPSetup()
    {
        EditorApplication.delayCall += OnEditorLoaded;
    }

    static void OnEditorLoaded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(PendingKey)) { Continue(); return; }
        if (File.Exists(ScenePath) || EditorPrefs.GetBool(AskedKey)) return;
        EditorPrefs.SetBool(AskedKey, true);
        if (EditorUtility.DisplayDialog("SCP Foundation",
                "Set up the SCP Foundation facility now?\n\nThis creates the scene 'SCP Foundation' with the whole site built in, " +
                "ready to test and upload. You can also run it later from SCP Foundation > One-Click Setup.",
                "Set it up", "Later"))
            Run();
    }

    [MenuItem("SCP Foundation/One-Click Setup", priority = 0)]
    public static void Run()
    {
        if (EditorSceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorPrefs.SetBool(PendingKey, true);
        EditorPrefs.DeleteKey(TmpTriedKey);
        EditorPrefs.DeleteKey(WaitsKey);
        Continue();
    }

    static void Continue()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            if (!WaitThenContinue()) Stop("Unity is still importing or compiling. Wait for the spinner in the bottom-right corner to stop, then run SCP Foundation > One-Click Setup again.");
            return;
        }

        if (FindType("VRCSceneDescriptor") == null)
        {
            Stop("This project doesn't have the VRChat Worlds SDK.\n\nCreate the project with the VRChat Creator Companion " +
                 "(Worlds, SDK 3.7 or newer), then import SCPFoundation.unitypackage again.");
            return;
        }

        if (Resources.Load("TMP Settings") == null)
        {
            if (EditorPrefs.GetBool(TmpTriedKey))
            {
                Stop("TextMeshPro's essentials didn't import.\n\nUse Window > TextMeshPro > Import TMP Essential Resources, " +
                     "then run SCP Foundation > One-Click Setup again.");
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
                     "then run SCP Foundation > One-Click Setup again.");
                return;
            }
            AssetDatabase.importPackageCompleted += OnTmpImported;
            AssetDatabase.ImportPackage(pkg, false);
            return;
        }

        if (!SCPWorldBuilder.EnsureProgramAssets(out bool created)) { Stop("An SCP Foundation script is missing. Import the package again."); return; }
        if (created)
        {
            if (!WaitThenContinue(10)) Stop("Unity is still compiling. Wait for the spinner to stop, then run SCP Foundation > One-Click Setup again.");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<TextAsset>(SCPWorldBuilder.Root + "/Data/layout.json") == null)
        {
            string path = SCPWorldBuilder.Root + "/Data/layout.json";
            if (File.Exists(path)) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(path) == null)
            {
                if (WaitThenContinue()) return;
                Stop("Data/layout.json didn't import. Import the package again, then run SCP Foundation > One-Click Setup.");
                return;
            }
        }

        EditorPrefs.DeleteKey(PendingKey);
        EditorPrefs.DeleteKey(TmpTriedKey);
        EditorPrefs.DeleteKey(WaitsKey);
        var scene = File.Exists(ScenePath)
            ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
            : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        bool ok;
        try { ok = SCPWorldBuilder.Build(true); }
        catch (Exception e) when (StillCompiling(e))
        {
            EditorPrefs.SetBool(PendingKey, true);
            if (!WaitThenContinue(10)) Stop("UdonSharp is still compiling. Wait for it to finish, then run SCP Foundation > One-Click Setup again.");
            return;
        }
        if (!ok)
        {
            // The builder bails out once while U# compiles brand-new program assets.
            EditorPrefs.SetBool(PendingKey, true);
            if (!WaitThenContinue(10)) Stop("The facility couldn't be built. Check the Console for errors, then run SCP Foundation > Build Facility.");
            return;
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.ToList();
        if (!list.Any(s => s.path == ScenePath))
        {
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
        EditorUtility.DisplayDialog("SCP Foundation is ready",
            "Built the scene 'SCP Foundation' with the whole site: Entrance Zone offices, Light and Heavy Containment, " +
            "the Class-D cell block and 10 SCPs.\n\nNext: VRChat SDK > Show Control Panel > Builder > Build & Test. " +
            "For Quest, switch the platform to Android and upload again.",
            "OK");
    }

    static bool StillCompiling(Exception e)
    {
        for (; e != null; e = e.InnerException)
            if (e is InvalidOperationException && (e.Message.Contains("outdated") || e.Message.Contains("compiled"))) return true;
        return false;
    }

    static bool WaitThenContinue(double seconds = 3)
    {
        int waits = EditorPrefs.GetInt(WaitsKey) + 1;
        if (waits > MaxWaits) { EditorPrefs.DeleteKey(WaitsKey); return false; }
        EditorPrefs.SetInt(WaitsKey, waits);
        double at = EditorApplication.timeSinceStartup + seconds;
        EditorApplication.CallbackFunction tick = null;
        tick = () =>
        {
            if (EditorApplication.timeSinceStartup < at || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= tick;
            if (EditorPrefs.GetBool(PendingKey)) Continue();
        };
        EditorApplication.update += tick;
        return true;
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
        EditorPrefs.DeleteKey(WaitsKey);
        EditorUtility.DisplayDialog("SCP Foundation setup", message, "OK");
    }

    static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
        .FirstOrDefault(t => t.Name == name);
}
#endif
