#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

/// <summary>
/// Cabin > Build World. Creates "Assets/Cabin/The Cabin.unity" with the scanned cabin, an invisible
/// walkable collider, a spawn point and the VRChat scene descriptor, then saves it and adds it to
/// Build Settings. Offered automatically the first time the package is imported.
///
/// The scene holds two copies of the scan: a 300k-triangle one for PC and a lighter one for Quest.
/// Whichever doesn't match the current build target is hidden and tagged EditorOnly, so it is
/// left out of the upload. Switching platform (File > Build Settings) swaps them automatically.
/// </summary>
[InitializeOnLoad]
public static class CabinWorldBuilder
{
    public const string ScenePath = "Assets/Cabin/The Cabin.unity";
    const string Models = "Assets/Cabin/Models/";
    const string MatPath = "Assets/Cabin/Materials/CabinScan.mat";
    const string TexPath = "Assets/Cabin/Textures/CabinTexture.jpg";
    const string WorldJson = "Assets/Cabin/Models/world.json";
    public const string PcName = "Cabin (PC)", QuestName = "Cabin (Quest)";
    static string AskedKey => "Cabin.askedOnce." + Application.dataPath.GetHashCode();

    [System.Serializable] class WorldInfo { public float[] min, max, spawn; public float spawnYaw; }

    static CabinWorldBuilder() { EditorApplication.delayCall += OnEditorLoaded; }

    static void OnEditorLoaded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(ScenePath) || EditorPrefs.GetBool(AskedKey)) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += OnEditorLoaded; return; }
        EditorPrefs.SetBool(AskedKey, true);
        if (EditorUtility.DisplayDialog("The Cabin",
                "Build the cabin world now?\n\nThis creates the scene 'The Cabin' with the scan, its collider, a spawn point " +
                "and the VRChat world descriptor, ready to test and upload. You can also run it later from Cabin > Build World.",
                "Build it", "Later"))
            Build();
    }

    [MenuItem("Cabin/Build World", priority = 0)]
    public static void Build()
    {
        if (EditorSceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        // If the package's import settings didn't apply on the first import (the settings script compiles
        // in the same import), import the scan files again now that it exists.
        foreach (var path in new[] { Models + "Cabin_PC.obj", Models + "Cabin_Quest.obj", TexPath })
        {
            var imp = AssetImporter.GetAtPath(path);
            if ((imp is ModelImporter mi && mi.materialImportMode != ModelImporterMaterialImportMode.None) ||
                (imp is TextureImporter ti && !ti.GetPlatformTextureSettings("Android").overridden))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
        var pcMesh = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "Cabin_PC.obj");
        var questMesh = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "Cabin_Quest.obj");
        if (pcMesh == null || questMesh == null || !File.Exists(WorldJson))
        {
            EditorUtility.DisplayDialog("The Cabin", "The cabin's model files are missing from Assets/Cabin/Models. Re-import the package.", "OK");
            return;
        }
        var info = JsonUtility.FromJson<WorldInfo>(File.ReadAllText(WorldJson));

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Unlit world: the scan carries its own lighting, so switch off everything Unity would bake or light.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;
        RenderSettings.fog = false;

        var root = new GameObject("Cabin").transform;
        var mat = ScanMaterial();
        Place(pcMesh, PcName, root, mat);
        Place(questMesh, QuestName, root, mat);

        // Invisible copy of the lighter (Quest) mesh that players walk on and bump into, on both platforms.
        var col = (GameObject)PrefabUtility.InstantiatePrefab(questMesh);
        PrefabUtility.UnpackPrefabInstance(col, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        col.name = "Cabin Collider";
        col.transform.SetParent(root, false);
        foreach (var mf in col.GetComponentsInChildren<MeshFilter>())
        {
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            Object.DestroyImmediate(mf.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(mf);
        }
        GameObjectUtility.SetStaticEditorFlags(col, StaticEditorFlags.BatchingStatic);

        // Safety floor just under the ground floor, in case the scan has a hole someone steps into.
        var min = V(info.min); var max = V(info.max);
        var floor = new GameObject("Safety Floor").AddComponent<BoxCollider>();
        floor.transform.SetParent(root, false);
        // OBJ import mirrors X (right-handed to left-handed), so the scan's x range is flipped in Unity.
        floor.center = new Vector3(-(min.x + max.x) / 2f, min.y - 0.25f, (min.z + max.z) / 2f);
        floor.size = new Vector3(max.x - min.x + 4f, 0.5f, max.z - min.z + 4f);

        var spawn = new GameObject("Spawn").transform;
        spawn.SetParent(root, false);
        spawn.localPosition = new Vector3(-info.spawn[0], info.spawn[1], info.spawn[2]);
        spawn.localRotation = Quaternion.Euler(0, -info.spawnYaw, 0);

        var desc = new GameObject("VRCWorld").AddComponent<VRCSceneDescriptor>();
        desc.spawns = new[] { spawn };
        desc.RespawnHeightY = min.y - 10f;
        var camGo = new GameObject("ReferenceCamera");
        camGo.transform.SetParent(desc.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 300f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.68f, 0.8f);
        cam.enabled = false;
        desc.ReferenceCamera = camGo;

        CabinPlatform.Apply(EditorUserBuildSettings.activeBuildTarget);
        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        Selection.activeTransform = spawn;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
        Debug.Log("[Cabin] Built " + ScenePath + ". Open VRChat SDK > Show Control Panel to test or upload.");
    }

    static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

    static void Place(GameObject model, string name, Transform parent, Material mat)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = name;
        go.transform.SetParent(parent, false);
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
    }

    static Material ScanMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null)
        {
            Directory.CreateDirectory("Assets/Cabin/Materials");
            mat = new Material(Shader.Find("Cabin/Unlit Scan"));
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        mat.shader = Shader.Find("Cabin/Unlit Scan");
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }
}

/// <summary>Shows the PC or Quest copy of the scan to match the build target, and keeps the other out of the build.</summary>
public class CabinPlatform : IActiveBuildTargetChanged, IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnActiveBuildTargetChanged(BuildTarget previous, BuildTarget now) => Apply(now);
    public void OnProcessScene(Scene scene, BuildReport report) => Apply(EditorUserBuildSettings.activeBuildTarget);

    public static void Apply(BuildTarget target)
    {
        bool quest = target == BuildTarget.Android || target == BuildTarget.iOS;
        Set(CabinWorldBuilder.PcName, !quest);
        Set(CabinWorldBuilder.QuestName, quest);
    }

    static void Set(string name, bool on)
    {
        var go = Resources.FindObjectsOfTypeAll<GameObject>()
            .FirstOrDefault(g => g.name == name && g.scene.IsValid() && g.scene.isLoaded);
        if (go == null) return;
        go.SetActive(on);
        go.tag = on ? "Untagged" : "EditorOnly";
        if (!Application.isPlaying && !BuildPipeline.isBuildingPlayer) EditorSceneManager.MarkSceneDirty(go.scene);
    }
}
#endif
