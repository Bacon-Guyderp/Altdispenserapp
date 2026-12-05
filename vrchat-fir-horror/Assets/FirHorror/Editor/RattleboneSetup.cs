#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Rattlebone Manor > One-Click Setup. Waits for Unity to finish importing and compiling, imports TextMeshPro's
/// essentials if they're missing, creates "Assets/FirHorror/Rattlebone Manor.unity", builds the whole mansion into it,
/// saves it and adds it to Build Settings. Offered automatically the first time RattleboneManor.unitypackage is
/// imported (in the full Fir Warning package, Fir Warning's own first dialog offers it instead). Every step survives
/// the editor reloads that importing a package causes.
/// </summary>
[InitializeOnLoad]
public static class RattleboneSetup
{
    const string PendingKey = "Rattlebone.setupPending";
    const string TmpTriedKey = "Rattlebone.tmpImportTried";
    const string WaitsKey = "Rattlebone.setupWaits";
    const int MaxWaits = 20;   // about a minute of waiting for Unity to finish importing and compiling
    static string AskedKey => "Rattlebone.askedOnce." + Application.dataPath.GetHashCode();

    /// <summary>True when only the mansion was imported (RattleboneManor.unitypackage), not the whole of Fir Warning.</summary>
    public static bool MansionOnly => !AssetDatabase.IsValidFolder("Assets/FirHorror/Audio/Rooms");

    static RattleboneSetup()
    {
        EditorApplication.delayCall += OnEditorLoaded;
        EditorApplication.delayCall += AutoFixSounds;
        EditorSceneManager.sceneOpened += (scene, mode) => EditorApplication.delayCall += AutoFixSounds;
    }

    static void OnEditorLoaded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(PendingKey)) { Continue(); return; }
        if (!MansionOnly) return;   // the full package: Fir Warning's first dialog offers the mansion
        if (File.Exists(FirCheckBuilder.MansionScene) || EditorPrefs.GetBool(AskedKey)) return;
        EditorPrefs.SetBool(AskedKey, true);
        if (EditorUtility.DisplayDialog("Rattlebone Manor",
                "Set up Rattlebone Manor now?\n\nThis creates the scene 'Rattlebone Manor' with the whole mansion built in " +
                "(608 rooms and 561 secret rooms), ready to test and upload. It takes a few minutes.\n\n" +
                "You can also run it later from Rattlebone Manor > One-Click Setup.",
                "Set it up", "Later"))
            Run();
    }

    /// <summary>
    /// Whenever the mansion's scene is open (after Unity loads or the scene is opened), gives any sound without VRChat's
    /// spatial audio component one, puts the spawn point back in the scene descriptor if it's missing, and saves the
    /// scene, so the SDK's Review Any Alerts doesn't flag them. Does nothing when nothing needs it.
    /// </summary>
    static void AutoFixSounds()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        try
        {
            if (FirCheckBuilder.FixUploadAlerts(false))
                Debug.Log("Rattlebone Manor: gave every sound VRChat's spatial audio component and checked the spawn point (scene saved)");
        }
        catch (Exception e) { Debug.LogWarning("Rattlebone Manor: couldn't check the sounds: " + e.Message); }
    }

    [MenuItem("Rattlebone Manor/One-Click Setup", priority = 0)]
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
        // 0. On a first import Unity is still importing files and compiling scripts for a while. Building before that
        //    finishes leaves UdonSharp behaviours unset, so wait.
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            if (!WaitThenContinue()) Stop("Unity is still importing or compiling. Wait for the spinner in the bottom-right corner to stop, then run Rattlebone Manor > One-Click Setup again.");
            return;
        }

        // 1. The VRChat Worlds SDK and UdonSharp?
        if (FindType("VRCSceneDescriptor") == null || FindType("UdonSharpProgramAsset") == null)
        {
            Stop("This project doesn't have the VRChat Worlds SDK (with UdonSharp).\n\nCreate the project with the VRChat Creator " +
                 "Companion (Worlds, SDK 3.5 or newer), then import RattleboneManor.unitypackage again.");
            return;
        }

        // 2. TextMeshPro's essentials (fonts and settings)? If not, import them and carry on after the reload.
        if (Resources.Load("TMP Settings") == null)
        {
            if (EditorPrefs.GetBool(TmpTriedKey))
            {
                Stop("TextMeshPro's essentials didn't import.\n\nUse Window > TextMeshPro > Import TMP Essential Resources, " +
                     "then run Rattlebone Manor > One-Click Setup again.");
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
                     "then run Rattlebone Manor > One-Click Setup again.");
                return;
            }
            AssetDatabase.importPackageCompleted += OnTmpImported;
            AssetDatabase.ImportPackage(pkg, false);
            return;   // carries on in OnTmpImported, or after the reload (PendingKey)
        }

        // 3. The UdonSharp program assets: made (and compiled) before anything is built with them.
        bool created;
        if (!FirCheckBuilder.EnsureProgramAssetsForSetup(out created)) { Stop("A Rattlebone Manor script is missing. Import RattleboneManor.unitypackage again."); return; }
        if (created)
        {
            if (!WaitThenContinue(10)) Stop("UdonSharp is still compiling. Wait for the spinner in the bottom-right corner to stop, then run Rattlebone Manor > One-Click Setup again.");
            return;
        }

        // 4. Make the scene and build the mansion into it.
        EditorPrefs.DeleteKey(PendingKey);
        EditorPrefs.DeleteKey(TmpTriedKey);
        EditorPrefs.DeleteKey(WaitsKey);
        string path = FirCheckBuilder.MansionScene;
        var scene = File.Exists(path)
            ? EditorSceneManager.OpenScene(path, OpenSceneMode.Single)
            : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSceneManager.SaveScene(scene, path);
        EditorUtility.DisplayProgressBar("Rattlebone Manor", "Building the mansion (608 rooms, 561 secret rooms)... this takes a few minutes", 0.5f);
        bool ok;
        try { ok = FirCheckBuilder.BuildMansion(true); }
        catch (Exception e) when (StillCompiling(e))
        {
            // UdonSharp hadn't finished compiling after all: wait, and build again
            EditorUtility.ClearProgressBar();
            EditorPrefs.SetBool(PendingKey, true);
            if (!WaitThenContinue(10)) Stop("UdonSharp is still compiling. Wait for it to finish, then run Rattlebone Manor > One-Click Setup again.");
            return;
        }
        finally { EditorUtility.ClearProgressBar(); }
        if (!ok) return;   // the builder already said what was wrong

        EditorSceneManager.SaveScene(scene, path);
        var list = EditorBuildSettings.scenes.ToList();
        if (!list.Any(s => s.path == path))
        {
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
        var root = GameObject.Find("RattleboneManor");
        if (root != null) { Selection.activeGameObject = root; EditorGUIUtility.PingObject(root); }
        EditorUtility.DisplayDialog("Rattlebone Manor is ready",
            "Built the mansion into the scene 'Rattlebone Manor'.\n\n" + string.Join("\n", FirCheckBuilder.LastReport.Take(3)) +
            "\n\nNext: VRChat SDK > Show Control Panel > Builder, then Build & Test (PC). You start on the front lawn. " +
            "To publish for Quest, switch the platform to Android and upload again.", "OK");
    }

    /// <summary>UdonSharp's "wait until the program assets have compiled" error, possibly wrapped by a reflection call.</summary>
    static bool StillCompiling(Exception e)
    {
        for (; e != null; e = e.InnerException)
            if (e is InvalidOperationException && (e.Message.Contains("outdated") || e.Message.Contains("compiled"))) return true;
        return false;
    }

    /// <summary>Runs Continue again after a few seconds, once Unity is idle. False when we've waited too long.</summary>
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
        EditorUtility.DisplayDialog("Rattlebone Manor setup", message, "OK");
    }

    static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
        .FirstOrDefault(t => t.Name == name);
}
#endif
