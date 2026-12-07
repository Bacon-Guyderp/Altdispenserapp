#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UdonSharp;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

/// <summary>
/// SCP Foundation > Build Facility. Builds the whole site into the open scene from
/// Data/layout.json (made by tools/make_layout.py): every room, wall, door, checkpoint,
/// observation window, ceiling light, prop, keycard, item, console, board, the SCPs
/// themselves, the Class-D cell block, SCP-106's pocket dimension and the VRChat world
/// descriptor. Re-run it any time; it replaces the previous "SCP Foundation" object.
/// </summary>
public static class SCPWorldBuilder
{
    public const string Root = "Assets/SCPFoundation";
    const string Gen = Root + "/Generated";
    const string RootName = "SCP Foundation";
    const float WallT = 0.2f;
    const int LayerEnvironment = 11;   // VRChat "Environment": blocks players, ignored by the SCPs' line of sight (glass)
    const int LayerPickup = 13;

    // ------------------------------------------------------------------ layout.json

    [Serializable] public class Room { public string id, name, zone, style; public float x0, z0, x1, z1, h, y, cut; }
    [Serializable] public class Opening { public int id; public float x, y, z, width, height; public string kind, scp, name, axis; public int level, a, b; }
    [Serializable] public class Btn { public string label, target, evt; public int level; }
    [Serializable] public class Prop { public string type, text, item, scp, effect, shape, color, next; public float x, y, z, rot, w, h, d; public int level; public Btn[] buttons; }
    [Serializable] public class Part { public string s, tag; public float x, y, z, sx, sy, sz, r, g, b, rx, ry, rz; public int m; }
    [Serializable] public class Scp
    {
        public string id, cls, title, room, desc, proc, url; public int kind; public float x, y, z, yaw; public bool breach;
        // east-wing SCPs: model, and behaviour (generic SCPEntity) or lines (SCPObject)
        public Part[] model; public string press, weapon, touchText, death, followText, voice, toyEffect; public string[] lines;
        public int mode, ai, recon, hp; public bool lethal, regen, sight, infects, behind; public float chase, wander, sense, touchRange;
        public bool retaliates, killReset, freeRoam, lightFlee, auraGrows, invisible, stare, warns, touchHeals, petrifies; public float lullTime, auraDps, auraRange; public int touchDamage;
        // in-cell SCPs (SCPObject): what they do
        public string video, fx;
        public int omode, maxTakes; public bool swap; public float hrange; public float[] tray, hazard, outside;
        public Prop[] pool; public Prop pickup;
    }
    [Serializable] public class ModelCredit { public string id, name, author, user, license, url; }
    [Serializable] public class ModelCredits { public ModelCredit[] models; }
    [Serializable] public class Layout
    {
        public Room[] rooms; public Opening[] openings; public Prop[] props; public Scp[] scps;
        public float[] navX, navZ, navY; public int[] navRoom, navStart, navAdj, navLift;
    }

    // ------------------------------------------------------------------ build state

    static Layout L;
    static Transform root, env;
    static Material fontMat, hudFontMat, lampMat, glassMat;
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static SCPFacility facility;
    static SCPPlayer player;
    static SCPNav nav;
    static SCP914 scp914;
    static SCP038 tree038;
    static bool buildingSpares;
    static readonly Dictionary<string, (Prop, string)> cloneKinds = new Dictionary<string, (Prop, string)>();
    static readonly List<SCPItem> spares038 = new List<SCPItem>();
    static readonly List<SCPItem> pool914 = new List<SCPItem>();
    static readonly List<string> pool914Key = new List<string>();
    static readonly Dictionary<string, SCPEntity> entities = new Dictionary<string, SCPEntity>();
    static readonly Dictionary<string, List<TextMeshPro>> scpLabels = new Dictionary<string, List<TextMeshPro>>();
    static readonly List<SCPDoor> doors = new List<SCPDoor>();
    static readonly List<SCPDoor> cellBlockDoors = new List<SCPDoor>();
    // the main elevator: its landing doors (by lift id) and call buttons, wired once everything is built
    static readonly Dictionary<string, List<SCPDoor>> liftDoors = new Dictionary<string, List<SCPDoor>>();
    static readonly Dictionary<string, SCPMainLift> mainLifts = new Dictionary<string, SCPMainLift>();
    static readonly List<(SCPButton b, string lift, TextMeshPro display)> liftCalls = new List<(SCPButton, string, TextMeshPro)>();
    static readonly List<SCPKeycard> cards = new List<SCPKeycard>();
    static readonly List<SCPItem> items = new List<SCPItem>();
    static readonly List<SCPObject> objects = new List<SCPObject>();
    static readonly List<SCPItem> cameras = new List<SCPItem>();
    static readonly List<SCPGun> guns = new List<SCPGun>();
    static readonly List<TextMeshPro> boards = new List<TextMeshPro>();
    static readonly List<TextMeshPro> powerScreens = new List<TextMeshPro>();
    static readonly List<(SCPJob job, string id, string next)> jobs = new List<(SCPJob, string, string)>();
    static SCPDuty duty;
    static readonly List<Transform> classDSpawns = new List<Transform>();
    static readonly List<(SCPButton b, string target)> pendingButtons = new List<(SCPButton, string)>();
    static Transform lobbySpawn, medicalSpawn, pocketArrive, pocketEscape, maskArrive, livingArrive, cookoutArrive;
    // same order as SCPPlayer's ROLE_ constants
    static readonly string[] RoleOrder = { "", "classd", "scientist", "security", "mtf", "medical", "engineer", "director", "scp" };
    static Transform[] roleSpawns = new Transform[9];
    static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

    [MenuItem("SCP Foundation/Build Facility", priority = 10)]
    static void BuildMenu()
    {
        if (!Build(false)) return;
        EditorUtility.DisplayDialog("SCP Foundation", "The facility is built. Save the scene, then Build & Test from the VRChat SDK panel.", "OK");
    }

    /// <summary>Builds the facility into the open scene. False if something it needs is missing.</summary>
    public static bool Build(bool quiet)
    {
        if (TMP_Settings.defaultFontAsset == null)
        {
            EditorUtility.DisplayDialog("SCP Foundation", "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
            return false;
        }
        if (!EnsureProgramAssets(out bool created)) return false;
        if (created)
        {
            if (!quiet) EditorUtility.DisplayDialog("SCP Foundation", "UdonSharp is compiling the scripts for the first time. Wait for it to finish, then press Build Facility again.", "OK");
            return false;
        }
        var json = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/layout.json");
        if (json == null) { EditorUtility.DisplayDialog("SCP Foundation", "Missing " + Root + "/Data/layout.json", "OK"); return false; }
        L = JsonUtility.FromJson<Layout>(json.text);

        if (!AssetDatabase.IsValidFolder(Gen)) AssetDatabase.CreateFolder(Root, "Generated");
        Reset();
        var old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        root = new GameObject(RootName).transform;
        env = Child(root, "Environment");

        try
        {
            EditorUtility.DisplayProgressBar("SCP Foundation", "Materials", 0.05f);
            MakeMaterials();
            LoadClips();
            EditorUtility.DisplayProgressBar("SCP Foundation", "Systems", 0.1f);
            BuildSystems();
            EditorUtility.DisplayProgressBar("SCP Foundation", "Rooms", 0.2f);
            PlanTextZones();
            foreach (var r in L.rooms) { BuildRoom(r); DressRoom(r); }
            EditorUtility.DisplayProgressBar("SCP Foundation", "Doors", 0.4f);
            foreach (var o in L.openings) BuildOpening(o);
            EditorUtility.DisplayProgressBar("SCP Foundation", "SCPs", 0.55f);
            foreach (var s in L.scps)
            {
                if (s.breach) BuildEntity(s);
                else if (s.kind == KObject) BuildObject(s);
            }
            EditorUtility.DisplayProgressBar("SCP Foundation", "Props", 0.7f);
            foreach (var p in L.props) BuildProp(p);
            BuildCloneStash();
            EditorUtility.DisplayProgressBar("SCP Foundation", "Wiring", 0.9f);
            Wire();
            SetupScene();
        }
        finally { EditorUtility.ClearProgressBar(); }

        EditorUtility.DisplayProgressBar("SCP Foundation", "Merging meshes", 0.95f);
        try
        {
            MakeBands();
            CombineStatic(env);
            CombineLoose(ScriptRefs());
            BuildCuller();
        }
        finally { EditorUtility.ClearProgressBar(); }
        MarkStatic(env);
        MarkStatic(culledRoot);
        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true)) Sync(b);
        AssetDatabase.SaveAssets();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        return true;
    }

    static void Reset()
    {
        mats.Clear(); entities.Clear(); scpLabels.Clear(); doors.Clear(); cellBlockDoors.Clear();
        cards.Clear(); items.Clear(); objects.Clear(); cameras.Clear(); guns.Clear(); lifts.Clear(); boards.Clear(); classDSpawns.Clear(); pendingButtons.Clear(); clips.Clear(); keypads.Clear(); powerScreens.Clear(); jobs.Clear(); duty = null;
        cellDoorsByScp.Clear(); pocketExits.Clear(); tethers.Clear(); liftDoors.Clear(); mainLifts.Clear(); liftCalls.Clear();
        facility = null; player = null; nav = null; scp914 = null; pool914.Clear(); pool914Key.Clear(); tree038 = null; cloneKinds.Clear(); spares038.Clear(); buildingSpares = false; props = null; doorsRoot = null;
        pdExitIndex = 0;
        lobbySpawn = medicalSpawn = pocketArrive = pocketEscape = maskArrive = livingArrive = cookoutArrive = null;
        roleSpawns = new Transform[RoleOrder.Length];
    }

    // ------------------------------------------------------------------ materials, sounds

    static Shader Surface => Shader.Find("SCP/Surface") ?? Shader.Find("Unlit/Color");
    static Shader UnlitShader => Shader.Find("SCP/Unlit") ?? Shader.Find("Unlit/Color");

    static Material Mat(string name, Color c, float grid = 0f, float gridStrength = 0.25f)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        var m = MakeMat(name, Surface, c);
        if (m.HasProperty("_Grid")) m.SetFloat("_Grid", grid);
        if (m.HasProperty("_GridStrength")) m.SetFloat("_GridStrength", gridStrength);
        mats[name] = m;
        return m;
    }

    /// <summary>A concrete wall material: tall panels with vertical seams and a faint mottling.</summary>
    static Material WallMat(string name, Color c, float panel)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        var m = MakeMat(name, Surface, c);
        if (m.HasProperty("_Grid")) m.SetFloat("_Grid", 0f);
        if (m.HasProperty("_GridStrength")) m.SetFloat("_GridStrength", 0.2f);
        if (m.HasProperty("_Panel")) m.SetFloat("_Panel", panel);
        if (m.HasProperty("_Noise")) m.SetFloat("_Noise", 0.05f);
        mats[name] = m;
        return m;
    }

    static Material Unlit(string name, Color c, Texture tex = null)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        var m = MakeMat(name, UnlitShader, c);
        if (tex != null) m.mainTexture = tex;
        mats[name] = m;
        return m;
    }

    static Material MakeMat(string name, Shader shader, Color c)
    {
        string path = Gen + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(shader);
        m.shader = shader;
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Levels"))
        {
            // the floors the site is built on, so the shading is measured from the floor you're on
            // (each zone's main floor: where most of its floor area is, not the stair-linked rooms below it or the lift shaft)
            var lv = L.rooms.Where(r => r.style != "SHAFT").GroupBy(r => r.zone)
                            .Select(g => g.GroupBy(r => Mathf.Round(r.y * 10f) / 10f).OrderByDescending(h => h.Sum(r => (r.x1 - r.x0) * (r.z1 - r.z0))).First().Key)
                            .Distinct().OrderByDescending(y => y).Take(5).ToList();
            while (lv.Count < 5) lv.Add(lv.Count > 0 ? lv[0] : 0f);
            m.SetVector("_Levels", new Vector4(lv[0], lv[1], lv[2], lv[3]));
            m.SetFloat("_Level4", lv[4]);
        }
        m.enableInstancing = true;
        if (isNew) AssetDatabase.CreateAsset(m, path);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void MakeMaterials()
    {
        lampMat = Unlit("Lamp", new Color(1f, 0.97f, 0.9f));
        var glassShader = Shader.Find("SCP/Glass");
        glassMat = MakeMat("Glass", glassShader != null ? glassShader : UnlitShader, new Color(0.6f, 0.8f, 0.9f, 0.18f));

        string fontPath = Gen + "/Font.mat", hudPath = Gen + "/FontHUD.mat";
        var font = TMP_Settings.defaultFontAsset;
        fontMat = AssetDatabase.LoadAssetAtPath<Material>(fontPath);
        if (fontMat == null) { fontMat = new Material(font.material); AssetDatabase.CreateAsset(fontMat, fontPath); }
        fontMat.CopyPropertiesFromMaterial(font.material);
        var mobile = Shader.Find("TextMeshPro/Mobile/Distance Field");
        if (mobile != null) fontMat.shader = mobile;
        EditorUtility.SetDirty(fontMat);
        hudFontMat = AssetDatabase.LoadAssetAtPath<Material>(hudPath);
        if (hudFontMat == null) { hudFontMat = new Material(font.material); AssetDatabase.CreateAsset(hudFontMat, hudPath); }
        hudFontMat.CopyPropertiesFromMaterial(font.material);
        var overlay = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay") ?? Shader.Find("TextMeshPro/Distance Field Overlay");
        if (overlay != null) hudFontMat.shader = overlay;
        EditorUtility.SetDirty(hudFontMat);
    }

    struct Style { public Color floor, wall, ceil; public float floorGrid, wallGrid, panel, ceilGrid; }

    /// <summary>The site's concrete look: pale panelled walls, grey floor tiles, big ceiling tiles.</summary>
    static Style Concrete(float wall, float floor, Color tint)
    {
        return new Style { wall = new Color(wall * tint.r, wall * tint.g, wall * tint.b), floor = C(floor, floor + 0.01f, floor + 0.02f),
                           ceil = C(0.84f, 0.84f, 0.85f), floorGrid = 0.6f, wallGrid = 0f, panel = 0.8f, ceilGrid = 1.5f };
    }

    /// <summary>Everywhere except the Class-D zone, the pocket dimension and SCP-1499-1 gets the concrete look and ceiling details.</summary>
    /// <summary>The Class-D zone: bare industrial concrete, steel trusses, chain-link and jersey barriers.</summary>
    static bool Industrial(Room r) => r.zone == "PRISON" && r.style != "LIFT" && r.style != "CAFE";

    static Material NoiseMat(string name, Color c, float grid, float gridStrength, float noise)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        var m = MakeMat(name, Surface, c);
        if (m.HasProperty("_Grid")) m.SetFloat("_Grid", grid);
        if (m.HasProperty("_GridStrength")) m.SetFloat("_GridStrength", gridStrength);
        if (m.HasProperty("_Noise")) m.SetFloat("_Noise", noise);
        mats[name] = m;
        return m;
    }

    static Material FenceMat()
    {
        if (mats.TryGetValue("Fence", out var cached)) return cached;
        var sh = Shader.Find("SCP/Fence");
        var m = MakeMat("Fence", sh != null ? sh : UnlitShader, C(0.58f, 0.59f, 0.6f));
        mats["Fence"] = m;
        return m;
    }

    static bool Modern(Room r) => r.zone == "EZ" || r.zone == "LCZ" || r.zone == "HCZ" || r.zone == "SHCZ" || r.zone == "UHCZ" || r.zone == "INTAKE";

    static Style StyleOf(string s)
    {
        switch (s)
        {
            case "EZ":         return Concrete(0.84f, 0.7f, C(1f, 0.99f, 0.97f));
            case "LCZ":        return Concrete(0.86f, 0.72f, C(1f, 1f, 1f));
            case "HCZ":        return Concrete(0.76f, 0.62f, C(1f, 1f, 1f));
            case "SHCZ":       return Concrete(0.64f, 0.5f, C(1f, 0.97f, 0.97f));
            case "UHCZ":       return Concrete(0.58f, 0.46f, C(0.97f, 0.95f, 1.03f));
            case "CELL":       return Concrete(0.7f, 0.56f, C(1f, 1f, 1f));
            case "CHECKPOINT": return Concrete(0.74f, 0.6f, C(1f, 1f, 1f));
            case "OFFICE":     return new Style { floor = C(0.3f, 0.34f, 0.43f), wall = C(0.86f, 0.84f, 0.78f), ceil = C(0.85f, 0.85f, 0.83f), floorGrid = 0.5f, wallGrid = 0f };
            case "CELL106":    return new Style { floor = C(0.12f, 0.12f, 0.11f), wall = C(0.26f, 0.24f, 0.22f), ceil = C(0.18f, 0.17f, 0.16f), floorGrid = 2f, wallGrid = 1f };
            case "SOFT":       return new Style { floor = C(0.7f, 0.75f, 0.82f), wall = C(0.92f, 0.9f, 0.95f), ceil = C(0.88f, 0.88f, 0.92f), floorGrid = 1f, wallGrid = 0f };
            case "PRISON":     return new Style { floor = C(0.42f, 0.4f, 0.36f), wall = C(0.74f, 0.6f, 0.46f), ceil = C(0.5f, 0.48f, 0.45f), floorGrid = 2f, wallGrid = 0.5f };
            case "DCELL":      return new Style { floor = C(0.4f, 0.4f, 0.4f), wall = C(0.64f, 0.6f, 0.55f), ceil = C(0.5f, 0.5f, 0.5f), floorGrid = 1f, wallGrid = 0.5f };
            case "GYM":        return new Style { floor = C(0.62f, 0.45f, 0.26f), wall = C(0.78f, 0.72f, 0.62f), ceil = C(0.6f, 0.6f, 0.6f), floorGrid = 0.25f, wallGrid = 0.5f };
            case "CAFE":       return new Style { floor = C(0.75f, 0.74f, 0.7f), wall = C(0.84f, 0.78f, 0.62f), ceil = C(0.82f, 0.82f, 0.8f), floorGrid = 0.5f, wallGrid = 0f };
            case "D002":       return new Style { floor = C(0.3f, 0.06f, 0.06f), wall = C(0.48f, 0.13f, 0.12f), ceil = C(0.34f, 0.08f, 0.08f), floorGrid = 0f, wallGrid = 0f };
            case "D1499":      return new Style { floor = C(0.1f, 0.1f, 0.12f), wall = C(0.05f, 0.05f, 0.07f), ceil = C(0.18f, 0.02f, 0.02f), floorGrid = 4f, wallGrid = 0f };
            case "BRICK":      return new Style { floor = C(0.36f, 0.35f, 0.33f), wall = C(0.5f, 0.36f, 0.26f), ceil = C(0.3f, 0.29f, 0.28f), floorGrid = 1f, wallGrid = 0f, panel = 0.5f };
            case "SHAFT":      return new Style { floor = C(0.25f, 0.25f, 0.27f), wall = C(0.45f, 0.46f, 0.48f), ceil = C(0.3f, 0.3f, 0.32f), floorGrid = 0f, wallGrid = 1f };
            case "LIFT":       return new Style { floor = C(0.3f, 0.31f, 0.33f), wall = C(0.66f, 0.68f, 0.7f), ceil = C(0.55f, 0.56f, 0.58f), floorGrid = 0.5f, wallGrid = 0.5f };
            case "LAWN":       return new Style { floor = C(0.28f, 0.55f, 0.2f), wall = C(0.55f, 0.75f, 0.95f), ceil = C(0.62f, 0.8f, 1f), floorGrid = 0f, wallGrid = 0f };
            case "PD":         return new Style { floor = C(0.09f, 0.06f, 0.05f), wall = C(0.14f, 0.1f, 0.08f), ceil = C(0.05f, 0.04f, 0.04f), floorGrid = 3f, wallGrid = 3f };
        }
        return new Style { floor = C(0.5f, 0.5f, 0.5f), wall = C(0.8f, 0.8f, 0.8f), ceil = C(0.7f, 0.7f, 0.7f), floorGrid = 1f };
    }

    static Color C(float r, float g, float b) => new Color(r, g, b);

    /// <summary>Old brick for the Medium Risk cell block: block courses short enough to read as bricks.</summary>
    static Material BrickMat()
    {
        if (mats.TryGetValue("Brick", out var cached)) return cached;
        var m = MakeMat("Brick", Surface, C(0.5f, 0.36f, 0.26f));
        if (m.HasProperty("_Grid")) m.SetFloat("_Grid", 0f);
        if (m.HasProperty("_GridStrength")) m.SetFloat("_GridStrength", 0.5f);
        if (m.HasProperty("_Panel")) m.SetFloat("_Panel", 0.45f);
        if (m.HasProperty("_Noise")) m.SetFloat("_Noise", 0.14f);
        mats["Brick"] = m;
        return m;
    }

    /// <summary>Octagonal rooms (the plans' hubs and chambers): a 45 degree wall across each corner.</summary>
    static void OctagonCorners(Transform t, Room r, Material wallMat)
    {
        float c = r.cut, len = c * Mathf.Sqrt(2f) + WallT;
        var corners = new[] { (r.x0, r.z0, 1f, 1f, 45f), (r.x1, r.z0, -1f, 1f, -45f), (r.x0, r.z1, 1f, -1f, -45f), (r.x1, r.z1, -1f, -1f, 45f) };
        foreach (var cn in corners)
        {
            float cx = cn.Item1, cz = cn.Item2, sx = cn.Item3, sz = cn.Item4, yaw = cn.Item5;
            var g = Box("Corner", t, new Vector3(cx + sx * c / 2f, r.y + r.h / 2f, cz + sz * c / 2f), new Vector3(len, r.h, WallT), wallMat);
            g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        }
    }

    static void LoadClips()
    {
        foreach (var n in new[] { "siren", "door", "zap", "beep", "click", "machine", "scream", "growl", "death", "sting", "scrape", "laugh" })
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/" + n + ".wav");
            if (c != null) clips[n] = c;
        }
    }

    /// <summary>Every sound in the world is spatialised: it comes from where it happens and fades with distance,
    /// through VRChat's spatial audio (head-related, so you can tell which way it is). Don't add 2D sounds.</summary>
    static AudioSource Audio(GameObject go, string clip, float volume, float maxDist, bool loop = false)
    {
        var a = go.AddComponent<AudioSource>();
        clips.TryGetValue(clip, out var c);
        a.clip = c;
        a.volume = volume;
        a.loop = loop;
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.spatialize = true;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = Mathf.Min(1f, maxDist * 0.5f);
        a.maxDistance = maxDist;
        a.dopplerLevel = 0f;
        var sp = go.GetComponent<VRCSpatialAudioSource>() ?? go.AddComponent<VRCSpatialAudioSource>();
        sp.EnableSpatialization = true;
        sp.UseAudioSourceVolumeCurve = true;      // keep the linear fall-off and range set here
        sp.Gain = 0f;                             // volumes are already balanced; no extra boost
        sp.Near = a.minDistance;
        sp.Far = maxDist;
        sp.VolumetricRadius = 0f;
        return a;
    }

    // ------------------------------------------------------------------ primitives

    static Transform Child(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider = true)
        => Prim(PrimitiveType.Cube, name, parent, pos, size, mat, collider);

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go;
    }

    static TextMeshPro Text(string name, Transform parent, Vector3 pos, Vector2 size, float fontMax, string text, Material mat = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        go.transform.localPosition = pos;
        t.fontSharedMaterial = mat ?? fontMat;
        t.text = text;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = true;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.overflowMode = TextOverflowModes.Ellipsis;     // never spill past the plate or screen it's on
        t.fontSizeMax = fontMax;
        t.richText = true;
        t.color = Color.white;
        return t;
    }

    /// <summary>A placed object: position on the floor plan, facing = the way you look at it.</summary>
    static Transform Place(string name, Transform parent, float x, float y, float z, float rot)
    {
        var t = Child(parent, name);
        t.position = new Vector3(x, y, z);
        t.rotation = Quaternion.Euler(0f, rot, 0f);
        return t;
    }

    static T Add<T>(GameObject go) where T : UdonSharpBehaviour
    {
        var b = go.AddComponent<T>();
        Setup(b);
        return b;
    }

    static void InteractText(UdonSharpBehaviour b, string text, float proximity = 3f)
    {
        var u = Backing(b);
        if (u == null) return;
        u.interactText = text;
        u.proximity = proximity;
    }

    // ------------------------------------------------------------------ rooms

    // ------------------------------------------------------------------ the brick cell-block look (every zone)
    // After the reference: old brick walls with a stone plinth, a heavy cornice where the brick barrel vault
    // springs, ribs over brick piers, warm caged lamps along the walls, strip lights hung down the crown and
    // the room's name stencilled big on the brickwork. All of it is boxes in a few shared materials (merged per
    // room), lit by the fake lighting in SCP/Surface, so it costs Quest nothing extra.

    /// <summary>Rooms that get the brick look: the whole site (not the pocket dimension, SCP-1499-1's world,
    /// SCP-002's living room, the padded cells, SCP-106's chamber or the lift cars).</summary>
    static bool Bricked(Room r) =>
        r.zone != "PD" && r.zone != "D1499" && r.zone != "D002" && r.zone != "D106J" && r.style != "SOFT" && r.style != "CELL106" && r.style != "LIFT";

    static Color ZoneBrick(string zone)
    {
        switch (zone)
        {
            case "EZ": case "INTAKE": return C(0.5f, 0.38f, 0.29f);
            case "LCZ": return C(0.48f, 0.36f, 0.28f);
            case "HCZ": return C(0.41f, 0.3f, 0.23f);
            case "SHCZ": return C(0.35f, 0.26f, 0.21f);
            case "UHCZ": return C(0.31f, 0.25f, 0.26f);
        }
        return C(0.47f, 0.35f, 0.27f);     // the Class-D block
    }

    static Material BrickMat(string name, Color c, float mode)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        var m = MakeMat(name, Surface, c);
        if (m.HasProperty("_Grid")) m.SetFloat("_Grid", 0f);
        if (m.HasProperty("_Panel")) m.SetFloat("_Panel", 0f);
        if (m.HasProperty("_Noise")) m.SetFloat("_Noise", 0.035f);
        if (m.HasProperty("_Brick")) m.SetFloat("_Brick", mode);
        mats[name] = m;
        return m;
    }

    /// <summary>The brick of a room's walls: the zone's brick, whitewashed in offices, cream in the cafes.</summary>
    static Material BrickFor(Room r)
    {
        switch (r.style)
        {
            case "OFFICE": return BrickMat("BrickOffice", C(0.74f, 0.7f, 0.62f), 1f);
            case "CAFE": return BrickMat("BrickCafe", C(0.72f, 0.62f, 0.48f), 1f);
            case "GYM": return BrickMat("BrickGym", C(0.62f, 0.45f, 0.32f), 1f);
        }
        float k = r.style == "CELL" || r.style == "DCELL" ? 0.88f : r.style == "CHECKPOINT" ? 0.94f : 1f;
        return BrickMat("Brick" + r.zone + (k < 1f ? (k < 0.9f ? "Cell" : "Chk") : ""), ZoneBrick(r.zone) * k, 1f);
    }

    static readonly string[] WallHung = { "tether", "sign", "status", "map", "credits", "plaque", "scpstatus", "paint", "keypad", "console" };

    /// <summary>How high things reach on one wall of a room: doors and windows, signs and anything standing against it.</summary>
    static float WallClear(Room r, string axis, float at)
    {
        float top = Mathf.Max(r.y + 2.2f, OpeningTop(r, axis, at, at));
        foreach (var p in L.props)
        {
            if (p.y < r.y - 0.2f || p.y > r.y + r.h || p.x < r.x0 - 0.01f || p.x > r.x1 + 0.01f || p.z < r.z0 - 0.01f || p.z > r.z1 + 0.01f) continue;
            float dist = axis == "x" ? Mathf.Abs(p.z - at) : Mathf.Abs(p.x - at);
            bool hung = Array.IndexOf(WallHung, p.type) >= 0;
            float reach = hung ? 0.6f : p.type == "stairs" || p.type == "platform" || p.type == "railing" ? 1.4f : 0.9f;
            if (dist > reach) continue;
            float pt = hung ? p.y + Mathf.Max(p.h, 0.4f) / 2f + 0.05f
                     : p.type == "stairs" ? p.y + p.h + 2.2f
                     : p.type == "platform" ? p.y + 2.3f
                     : p.type == "railing" ? p.y + p.h + 1.1f
                     : p.y + (p.h > 0f ? p.h : 2.1f);
            top = Mathf.Max(top, pt);
        }
        return top;
    }

    /// <summary>Is a spot on a wall free for a lamp: no opening and nothing hung or standing there.</summary>
    /// <summary>A patch of wall with lettering on it (a sign, a screen, a door label). Nothing else is built over it:
    /// no lining, frame posts, piers, pipes or lamps, so the text can always be seen.</summary>
    class TextZone { public string axis; public float c, a0, a1, y0, y1; public int inward; }
    static readonly List<TextZone> textZones = new List<TextZone>();
    static readonly Dictionary<Opening, float> cellLabelX = new Dictionary<Opening, float>();

    /// <summary>The zone covered by a rectangle on a wall-hung object at <paramref name="o"/> facing yaw (+z into the wall).</summary>
    static TextZone ZoneAt(Vector3 o, float yaw, float lx0, float lx1, float ly0, float ly1)
    {
        var q = Quaternion.Euler(0f, yaw, 0f);
        Vector3 ax = q * Vector3.right, fz = q * Vector3.forward;
        bool alongX = Mathf.Abs(ax.x) > 0.5f;
        Vector3 p0 = o + ax * lx0, p1 = o + ax * lx1;
        float a0 = alongX ? p0.x : p0.z, a1 = alongX ? p1.x : p1.z;
        return new TextZone
        {
            axis = alongX ? "x" : "z", c = alongX ? o.z : o.x, a0 = Mathf.Min(a0, a1), a1 = Mathf.Max(a0, a1),
            y0 = o.y + ly0, y1 = o.y + ly1, inward = (alongX ? fz.z : fz.x) > 0f ? -1 : 1
        };
    }

    /// <summary>Is there lettering on this wall (axis/at as WallOpenings; inward: +1 if the room is on the high side)
    /// between a0..a1 along it and y0..y1?</summary>
    static bool TextOn(string axis, float at, int inward, float a0, float a1, float y0, float y1)
    {
        foreach (var z in textZones)
            if (z.axis == axis && z.inward == inward && Mathf.Abs(z.c - (at + inward * WallT)) < 0.35f
                && z.a1 > a0 - 0.05f && z.a0 < a1 + 0.05f && z.y1 > y0 && z.y0 < y1) return true;
        return false;
    }

    /// <summary>Is there lettering on a wall within 0.7 m of this point (and within half along the wall, y0..y1)?</summary>
    static bool TextNear(Vector3 p, float half, float y0, float y1)
    {
        foreach (var z in textZones)
        {
            float across = z.axis == "x" ? p.z : p.x, along = z.axis == "x" ? p.x : p.z;
            if (Mathf.Abs(z.c - across) < 0.7f && along > z.a0 - half && along < z.a1 + half && z.y1 > y0 && z.y0 < y1) return true;
        }
        return false;
    }

    static bool ZoneFree(TextZone z, TextZone skip = null)
    {
        foreach (var o in textZones)
            if (o != skip && o.axis == z.axis && o.inward == z.inward && Mathf.Abs(o.c - z.c) < 0.35f
                && o.a1 > z.a0 - 0.05f && o.a0 < z.a1 + 0.05f && o.y1 > z.y0 && o.y0 < z.y1) return false;
        return true;
    }

    /// <summary>Before anything is built: where every sign, screen and door label goes.</summary>
    static void PlanTextZones()
    {
        textZones.Clear();
        cellLabelX.Clear();
        foreach (var p in L.props)
        {
            if (Array.IndexOf(WallHung, p.type) < 0 || p.type == "tether") continue;
            float w = Mathf.Max(p.w, 0.4f), h = Mathf.Max(p.h, 0.4f);
            textZones.Add(ZoneAt(new Vector3(p.x, p.y, p.z), p.rot, -w / 2f - 0.05f, w / 2f + 0.05f, -h / 2f - 0.05f, h / 2f + 0.05f));
        }
        foreach (var o in L.openings) DoorPlaque(o, true);
        foreach (var o in L.openings) if (o.kind == "cell") CellLabel(o, true);
    }

    static bool WallSpotFree(Room r, Vector3 c, string axis, float halfAlong, float y0, float y1)
    {
        if (BlockedByOpening(c)) return false;
        {
            bool low = axis == "x" ? c.z - r.z0 < r.z1 - c.z : c.x - r.x0 < r.x1 - c.x;
            float wat = axis == "x" ? (low ? r.z0 : r.z1) : (low ? r.x0 : r.x1), al = axis == "x" ? c.x : c.z;
            if (TextOn(axis, wat, low ? 1 : -1, al - halfAlong, al + halfAlong, y0, y1)) return false;
        }
        foreach (var o in L.openings)
        {
            if (o.axis != axis) continue;
            float along = axis == "x" ? c.x - o.x : c.z - o.z, across = axis == "x" ? c.z - o.z : c.x - o.x;
            if (Mathf.Abs(across) < 0.5f && Mathf.Abs(along) < o.width / 2f + halfAlong + 0.2f) return false;
        }
        foreach (var p in L.props)
        {
            if (p.y < r.y - 0.2f || p.y > r.y + r.h) continue;
            float along = axis == "x" ? p.x - c.x : p.z - c.z, across = axis == "x" ? p.z - c.z : p.x - c.x;
            if (Mathf.Abs(across) > 1.0f || Mathf.Abs(along) > halfAlong + Mathf.Max(p.w, 0.6f) / 2f + 0.15f) continue;
            float top = Array.IndexOf(WallHung, p.type) >= 0 ? p.y + Mathf.Max(p.h, 0.4f) / 2f : p.y + (p.h > 0f ? p.h : 2.1f);
            float bot = Array.IndexOf(WallHung, p.type) >= 0 ? p.y - Mathf.Max(p.h, 0.4f) / 2f : p.y;
            if (top > y0 && bot < y1) return false;
        }
        return true;
    }

    static string Stencil(string name)
    {
        int k = name.IndexOf('(');
        if (k > 0) name = name.Substring(0, k);
        return name.Trim().ToUpperInvariant();
    }

    static void BrickHall(Transform t, Room r, float w, float d)
    {
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        float top = r.y + r.h;
        string side = alongX ? "x" : "z";
        float at0 = alongX ? r.z0 : r.x0, at1 = alongX ? r.z1 : r.x1;
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        Func<float, float, float, Vector3> S = (su, sy, sv) => alongX ? new Vector3(su, sy, sv) : new Vector3(sv, sy, su);

        var brick = BrickFor(r);
        var vault = BrickMat("BrickVault" + r.zone + (alongX ? "X" : "Z"), ZoneBrick(r.zone) * 0.9f, alongX ? 1f : 2f);
        var stone = NoiseMat("CorniceStone", C(0.42f, 0.4f, 0.37f), 0f, 0f, 0.09f);
        var iron = Mat("Ironwork", C(0.16f, 0.16f, 0.17f), 0f);
        var bulb = Unlit("CageBulb", C(1f, 0.8f, 0.5f));

        // ---- how high the walls must stay plain: openings, signs, things against the long walls
        float clear = Mathf.Max(WallClear(r, side, at0), WallClear(r, side, at1));
        // (not where something is already painted on a long wall)
        bool painted = len >= 14f && r.h >= 4.4f && !L.props.Any(p => p.type == "paint" && p.x >= r.x0 - 0.01f && p.x <= r.x1 + 0.01f && p.z >= r.z0 - 0.01f && p.z <= r.z1 + 0.01f
                                                                    && p.y >= r.y && p.y <= top && Mathf.Min(Mathf.Abs((alongX ? p.z : p.x) - at0), Mathf.Abs((alongX ? p.z : p.x) - at1)) < 0.6f);
        float span = wid - 2f * WallT;
        float paintLo = clear + 0.2f, paintH = Mathf.Min(Mathf.Min(1.5f, wid * 0.16f + 0.6f), top - 0.03f - 0.3f - 0.37f - paintLo);
        Func<float, float> RiseFrom = springMin => Mathf.Min(span / 2f - 0.05f, Mathf.Min(top - 0.03f - springMin, span * 0.42f));
        float riseBare = RiseFrom(clear + 0.32f);
        // the lettering only goes up where there's room for it and it doesn't flatten the vault too much
        if (painted && (paintH < 0.9f || RiseFrom(paintLo + paintH + 0.37f) < Mathf.Min(1.0f, riseBare))) painted = false;
        float rise = painted ? RiseFrom(paintLo + paintH + 0.37f) : riseBare;
        bool vaulted = rise >= 0.3f;
        float spring = vaulted ? top - 0.03f - rise : top;

        // the vault's height above a point across the room (v from the wall)
        float R = vaulted ? (span * span / 4f + rise * rise) / (2f * rise) : 0f;
        float cy = top - 0.03f - R, cv = wid / 2f;
        Func<float, float> VaultY = v => vaulted ? cy + Mathf.Sqrt(Mathf.Max(0f, R * R - (v - cv) * (v - cv))) : top;

        // ---- ribs (and brick piers under them) every 4.5 m or so
        int nr = Mathf.Max(1, Mathf.RoundToInt(len / 4.5f));
        float bay = len / nr;
        if (vaulted)
        {
            float th0 = Mathf.Asin(Mathf.Clamp(span / 2f / R, -1f, 1f));
            int ns = Mathf.Clamp(Mathf.RoundToInt(span * 1.1f), 6, 16);
            for (int k = 0; k < ns; k++)
            {
                float a0 = -th0 + 2f * th0 * k / ns, a1 = -th0 + 2f * th0 * (k + 1) / ns;
                float v0 = cv + R * Mathf.Sin(a0), y0 = cy + R * Mathf.Cos(a0);
                float v1 = cv + R * Mathf.Sin(a1), y1 = cy + R * Mathf.Cos(a1);
                float chord = Mathf.Sqrt((v1 - v0) * (v1 - v0) + (y1 - y0) * (y1 - y0)) + 0.02f;
                float ang = Mathf.Atan2(y1 - y0, v1 - v0) * Mathf.Rad2Deg;
                var rot = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
                float am = (a0 + a1) / 2f, ov = Mathf.Sin(am) * 0.06f, oy = Mathf.Cos(am) * 0.06f;
                Box("Vault", t, P(len / 2f, (y0 + y1) / 2f + oy, (v0 + v1) / 2f + ov), S(len, 0.12f, chord), vault, false).transform.rotation = rot;
                if (len < 5f) continue;
                for (int i = 1; i < nr; i++)
                    Box("Rib", t, P(bay * i, (y0 + y1) / 2f - Mathf.Cos(am) * 0.1f, (v0 + v1) / 2f - Mathf.Sin(am) * 0.1f), S(0.38f, 0.2f, chord), stone, false).transform.rotation = rot;
            }
            // the cornice the vault springs from, along both long walls
            for (int sd = 0; sd < 2; sd++)
            {
                float v = sd == 0 ? WallT + 0.09f : wid - WallT - 0.09f;
                Box("Cornice", t, P(len / 2f, spring - 0.11f, v), S(len, 0.22f, 0.18f), stone, false);
                Box("CorniceLip", t, P(len / 2f, spring + 0.02f, sd == 0 ? v + 0.04f : v - 0.04f), S(len, 0.06f, 0.26f), stone, false);
            }
            // brick piers under the ribs, wherever the wall is clear all the way up
            bool stairs = L.props.Any(p => (p.type == "stairs" || p.type == "platform") && p.x >= r.x0 && p.x <= r.x1 && p.z >= r.z0 && p.z <= r.z1 && p.y >= r.y - 0.1f && p.y <= top);
            if (len >= 5f && !stairs)
                for (int i = 1; i < nr; i++)
                    for (int sd = 0; sd < 2; sd++)
                    {
                        float at = sd == 0 ? at0 : at1, v = sd == 0 ? WallT + 0.13f : wid - WallT - 0.13f;
                        var c = P(bay * i, r.y, v);
                        var cw = P(bay * i, r.y, sd == 0 ? WallT : wid - WallT);
                        if (!WallSpotFree(r, cw, side, 0.35f, r.y, spring)) continue;
                        float ph = spring - 0.22f - r.y;
                        Box("Pier", t, c + Vector3.up * (ph / 2f), S(0.55f, ph, 0.26f), brick, true);
                        Box("PierBase", t, c + Vector3.up * 0.2f, S(0.68f, 0.4f, 0.34f), stone, false);
                    }
        }
        else
        {
            // too low for a vault: a flat ceiling on steel beams
            for (int i = 0; i <= nr; i++)
                Box("Beam", t, P(Mathf.Clamp(bay * i, 0.15f, len - 0.15f), top - 0.12f, wid / 2f), S(0.16f, 0.24f, wid), iron, false);
        }

        // ---- strip lights hung down the crown (two rows in wide rooms)
        int rows = wid > 10f ? 2 : 1;
        int nl = Mathf.Max(1, Mathf.RoundToInt(len / 6f));
        for (int k = 0; k < rows; k++)
        {
            float v = rows == 1 ? wid / 2f : wid * (k == 0 ? 0.3f : 0.7f);
            float vy = VaultY(v) - 0.02f;
            float hang = Mathf.Max(r.y + 2.45f, Mathf.Min(vy - 0.25f, top - (rise > 2.5f ? 1.6f : 0.55f)));
            if (hang >= vy - 0.05f) hang = vy - 0.08f;
            for (int i = 0; i < nl; i++)
            {
                float u = (i + 0.5f) * len / nl;
                if (vy - hang > 0.12f)
                    Box("LampRod", t, P(u, (vy + hang) / 2f, v), new Vector3(0.025f, vy - hang, 0.025f), iron, false);
                Box("LampHousing", t, P(u, hang, v), S(1.3f, 0.08f, 0.2f), iron, false);
                Box("LampTube", t, P(u, hang - 0.055f, v), S(1.2f, 0.035f, 0.09f), lampMat, false);
            }
        }

        // ---- caged lamps on every wall, on the 6 m grid the shader's light pools use
        // (stairwells get a row over every landing too)
        var lampRows = new List<float> { r.y + Mathf.Min(2.7f, r.h - 0.45f) };
        foreach (var lp in L.props)
            if (lp.type == "platform" && lp.x >= r.x0 && lp.x <= r.x1 && lp.z >= r.z0 && lp.z <= r.z1 && lp.y > r.y + 1f && lp.y + 2.2f < top - 0.4f)
                if (!lampRows.Any(y => Mathf.Abs(y - (lp.y + 2.2f)) < 1.5f)) lampRows.Add(lp.y + 2.2f);
        foreach (float ly in lampRows)
        for (int wi = 0; wi < 4; wi++)
        {
            string axis = wi < 2 ? "x" : "z";
            float at = wi == 0 ? r.z0 : wi == 1 ? r.z1 : wi == 2 ? r.x0 : r.x1;
            int inward = wi % 2 == 0 ? 1 : -1;
            float from = axis == "x" ? r.x0 : r.z0, to = axis == "x" ? r.x1 : r.z1;
            bool longWall = axis == side;
            float lyy = longWall && vaulted ? Mathf.Min(ly, spring - 0.45f) : ly;
            if (lyy < r.y + 2.0f) continue;
            for (float g = Mathf.Ceil((from + 0.6f - 3f) / 6f) * 6f + 3f; g < to - 0.6f; g += 6f)
            {
                var cw = axis == "x" ? new Vector3(g, lyy, at) : new Vector3(at, lyy, g);
                if (!WallSpotFree(r, cw, axis, 0.3f, lyy - 0.4f, lyy + 0.4f)) continue;
                Func<float, Vector3> In = off => axis == "x" ? new Vector3(g, lyy, at + inward * (WallT + off)) : new Vector3(at + inward * (WallT + off), lyy, g);
                Func<float, float, float, Vector3> sz = (along, hh, across) => axis == "x" ? new Vector3(along, hh, across) : new Vector3(across, hh, along);
                Box("LampPlate", t, In(0.02f), sz(0.2f, 0.26f, 0.04f), iron, false);
                Box("LampArm", t, In(0.09f) + Vector3.up * 0.06f, sz(0.04f, 0.04f, 0.12f), iron, false);
                Box("LampBulb", t, In(0.17f), sz(0.12f, 0.16f, 0.12f), bulb, false);
                Box("LampCage", t, In(0.17f), sz(0.16f, 0.02f, 0.16f), iron, false);
                Box("LampCageV", t, In(0.17f), sz(0.02f, 0.2f, 0.17f), iron, false);
                Box("LampCap", t, In(0.17f) + Vector3.up * 0.1f, sz(0.16f, 0.03f, 0.16f), iron, false);
            }
        }

        // ---- the room's name stencilled on both long walls, above everything else on them
        if (painted)
        {
            string text = "<b>" + Stencil(r.name) + "</b>";
            float pw = Mathf.Min(len * 0.45f, 9f);
            for (int sd = 0; sd < 2; sd++)
            {
                float at = sd == 0 ? at0 : at1;
                int inward = sd == 0 ? 1 : -1;
                float yaw = alongX ? (sd == 0 ? 180f : 0f) : (sd == 0 ? -90f : 90f);
                var pos = alongX ? new Vector3(r.x0 + len / 2f, paintLo + paintH / 2f, at + inward * (WallT + 0.005f))
                                 : new Vector3(at + inward * (WallT + 0.005f), paintLo + paintH / 2f, r.z0 + len / 2f);
                var pt = Child(t, "Stencil");
                pt.position = pos;
                pt.rotation = Quaternion.Euler(0, yaw, 0);
                Text("Stencil", pt, new Vector3(0, 0, -0.004f), new Vector2(pw, paintH), 7f, "<color=#8a6c44c8>" + text + "</color>");
            }
        }

        // ---- big halls: brick piers along the walls; corridors: the usual pipes and crates
        bool corridor = wid <= 8.5f && len >= 2.8f * wid;
        if (corridor && r.h >= 3.0f && wid >= 3.5f) HallClutter(t, r, (vaulted ? spring : top) - 0.15f, bay);
    }

    static void BuildRoom(Room r)
    {
        var st = StyleOf(r.style);
        var t = Child(env, r.name);
        float w = r.x1 - r.x0, d = r.z1 - r.z0;
        bool modern = Modern(r);
        bool ind = Industrial(r);
        var center = new Vector3((r.x0 + r.x1) / 2f, r.y, (r.z0 + r.z1) / 2f);
        Material floorMat, ceilMat, wallMat;
        if (ind)
        {
            // the Class-D zone: a grey industrial block. Worn dark concrete, two-tone walls, a dark open ceiling
            float big = Mathf.Min(w, d) >= 6.5f && r.h >= 3.3f ? 1f : 0f;
            floorMat = r.style == "GYM" ? Mat(r.style + "Floor", st.floor, st.floorGrid, 0.3f) : NoiseMat("IndFloor", C(0.3f, 0.3f, 0.31f), 3f, 0.12f, 0.09f);
            ceilMat = big > 0f ? Mat("IndCeilingOpen", C(0.17f, 0.17f, 0.18f), 0f) : Mat("IndCeiling", C(0.46f, 0.46f, 0.47f), 1.2f, 0.25f);
            wallMat = r.style == "BRICK" ? BrickMat()
                    : WallMat(r.style == "DCELL" ? "IndCellBlock" : "IndBlock", r.style == "DCELL" ? C(0.5f, 0.5f, 0.5f) : C(0.6f, 0.6f, 0.61f), 0.8f);
        }
        else
        {
            floorMat = Mat(r.style + "Floor", st.floor, st.floorGrid, modern ? 0.22f : 0.3f);
            ceilMat = Mat(r.style + "Ceiling", st.ceil, st.ceilGrid > 0f ? st.ceilGrid : 1f, st.ceilGrid > 0f ? 0.3f : 0.15f);
            wallMat = st.panel > 0f ? WallMat(r.style + "Wall", st.wall, st.panel) : Mat(r.style + "Wall", st.wall, st.wallGrid, 0.18f);
        }
        if (Bricked(r))
        {
            wallMat = BrickFor(r);
            ceilMat = Mat("VaultBack", C(0.14f, 0.13f, 0.12f), 0f);
            if (r.style != "GYM" && r.style != "OFFICE" && r.style != "CAFE")
                floorMat = NoiseMat("BrickFloor" + r.zone, r.zone == "PRISON" ? C(0.31f, 0.3f, 0.28f) : C(0.35f, 0.34f, 0.32f), 2.4f, 0.1f, 0.1f);
        }
        Box("Floor", t, center + new Vector3(0, -0.05f, 0), new Vector3(w, 0.1f, d), floorMat);
        Box("Ceiling", t, center + new Vector3(0, r.h + 0.05f, 0), new Vector3(w, 0.1f, d), ceilMat);
        var trimMat = Mat(r.zone + "Trim", ZoneTrim(r.zone), 0f);

        // four walls, each cut around the openings on it
        Wall(t, r, "x", r.z0, r.x0, r.x1, +1, wallMat, trimMat);   // south edge, room is on +z
        Wall(t, r, "x", r.z1, r.x0, r.x1, -1, wallMat, trimMat);   // north edge
        Wall(t, r, "z", r.x0, r.z0, r.z1, +1, wallMat, trimMat);   // west edge, room is on +x
        Wall(t, r, "z", r.x1, r.z0, r.z1, -1, wallMat, trimMat);   // east edge
        if (r.cut > 0.05f) OctagonCorners(t, r, wallMat);
        if (r.style == "SHAFT") return;                            // the main elevator's shaft: bare walls
        if (Bricked(r)) { BrickHall(t, r, w, d); return; }

        if (r.zone == "PD")
        {
            // the pocket dimension: dim red glow, rough "corroded" pillars
            var glow = Unlit("PDGlow", new Color(0.35f, 0.05f, 0.03f));
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI * 2f / 10f + 0.3f;
                var p = center + new Vector3(Mathf.Sin(a) * 5.5f, 0, Mathf.Cos(a) * 5.5f);
                Prim(PrimitiveType.Cylinder, "Pillar", t, p + Vector3.up * 3f, new Vector3(0.6f + 0.3f * (i % 3), 3f, 0.6f + 0.2f * (i % 2)), Mat("PDPillar", C(0.1f, 0.08f, 0.06f)), true);
            }
            Box("Glow", t, center + new Vector3(0, 0.01f, 0), new Vector3(3f, 0.02f, 3f), glow, false);
            return;
        }
        if (ind) { IndustrialRoom(t, r, w, d); return; }
        if (r.zone == "D002") { LivingRoom002(t, r); return; }
        if (!modern)
        {
            // ceiling lights on a grid (the Class-D zone keeps its simple lights)
            int nx0 = Mathf.Max(1, Mathf.RoundToInt(w / 4f)), nz0 = Mathf.Max(1, Mathf.RoundToInt(d / 4f));
            for (int i = 0; i < nx0; i++)
                for (int k = 0; k < nz0; k++)
                {
                    float x = r.x0 + w * (i + 0.5f) / nx0, z = r.z0 + d * (k + 0.5f) / nz0;
                    Box("Light", t, new Vector3(x, r.y + r.h - 0.03f, z), w >= d ? new Vector3(1.4f, 0.05f, 0.3f) : new Vector3(0.3f, 0.05f, 1.4f), lampMat, false);
                }
            return;
        }
        if (IsBriefing(r)) { BriefingRoom(t, r, w, d); return; }
        ModernCeiling(t, r, w, d);
    }

    /// <summary>Openings in one wall: their centre along the wall and half width.</summary>
    static List<Vector2> WallOpenings(string axis, float at, Room r)
    {
        return L.openings.Where(o => o.axis == axis && Mathf.Abs((axis == "x" ? o.z : o.x) - at) < 0.01f &&
                                     o.y < r.y + r.h - 0.1f && o.y + o.height > r.y + 0.1f)
                         .Select(o => new Vector2(axis == "x" ? o.x : o.z, o.width / 2f)).ToList();
    }

    /// <summary>Is there a prop (on this room's floor) within a box on the floor?</summary>
    static bool PropIn(Room r, float xa, float xb, float za, float zb)
    {
        float x0 = Mathf.Min(xa, xb), x1 = Mathf.Max(xa, xb), z0 = Mathf.Min(za, zb), z1 = Mathf.Max(za, zb);
        return L.props.Any(p => p.x > x0 && p.x < x1 && p.z > z0 && p.z < z1 && p.y > r.y - 0.2f && p.y < r.y + 3.3f) ||
               L.scps.Any(s => s.x > x0 && s.x < x1 && s.z > z0 && s.z < z1 && Mathf.Abs(s.y - r.y) < 0.5f);
    }

    /// <summary>Square concrete pillars (with a wider base and cap) along the long walls of a big hall,
    /// every 6 m or so, wherever there's no doorway, prop or SCP in the way. Returns where they went.</summary>
    static List<Vector3> WallPillars(Transform t, Room r, float w, float d, Material concrete)
    {
        var pillars = new List<Vector3>();
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        if (wid < 11f || len < 6f) return pillars;
        int np = Mathf.Max(1, Mathf.RoundToInt((len - 4f) / 6f));
        for (int side = 0; side < 2; side++)
        {
            float v = side == 0 ? WallT + 0.3f : wid - WallT - 0.3f;
            string axis = alongX ? "x" : "z";
            float at = alongX ? (side == 0 ? r.z0 : r.z1) : (side == 0 ? r.x0 : r.x1);
            var ops = WallOpenings(axis, at, r);
            for (int i = 0; i < np; i++)
            {
                float u = np == 1 ? len / 2f : 2f + (len - 4f) * i / (np - 1);
                float along = (alongX ? r.x0 : r.z0) + u;
                if (ops.Any(o => Mathf.Abs(o.x - along) < o.y + 0.9f)) continue;
                var c = alongX ? new Vector3(r.x0 + u, r.y, r.z0 + v) : new Vector3(r.x0 + v, r.y, r.z0 + u);
                if (PropIn(r, c.x - 0.8f, c.x + 0.8f, c.z - 0.8f, c.z + 0.8f) || TextNear(c, 0.5f, r.y, r.y + r.h)) continue;
                Box("Pillar", t, c + Vector3.up * (r.h / 2f), new Vector3(0.7f, r.h, 0.7f), concrete);
                Box("PillarBase", t, c + Vector3.up * 0.25f, new Vector3(0.92f, 0.5f, 0.92f), concrete, false);
                Box("PillarCap", t, c + Vector3.up * (r.h - 0.15f), new Vector3(0.86f, 0.3f, 0.86f), concrete, false);
                // a diagonal brace from the pillar up to the ceiling beam
                float top = r.y + r.h, bv = side == 0 ? 1f : -1f, dv = 1.2f, dy = Mathf.Min(1.3f, r.h * 0.3f);
                float ang = Mathf.Atan2(dy, dv * bv) * Mathf.Rad2Deg, bl = Mathf.Sqrt(dv * dv + dy * dy);
                var bpos = alongX ? new Vector3(r.x0 + u, top - 0.5f - dy / 2f, r.z0 + v + bv * (0.35f + dv / 2f))
                                  : new Vector3(r.x0 + v + bv * (0.35f + dv / 2f), top - 0.5f - dy / 2f, r.z0 + u);
                var brace = Box("PillarBrace", t, bpos, alongX ? new Vector3(0.3f, 0.22f, bl) : new Vector3(bl, 0.22f, 0.3f), concrete, false);
                brace.transform.rotation = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
                if (side == 0)
                    Box("Beam", t, alongX ? new Vector3(r.x0 + u, top - 0.25f, r.z0 + wid / 2f) : new Vector3(r.x0 + wid / 2f, top - 0.25f, r.z0 + u),
                        alongX ? new Vector3(0.4f, 0.5f, wid) : new Vector3(wid, 0.5f, 0.4f), concrete, false);
                pillars.Add(c);
            }
        }
        return pillars;
    }

    /// <summary>The top of the highest door or window in a room's walls along one axis (the corridor's sides).</summary>
    static float OpeningTop(Room r, string axis, float at0, float at1)
    {
        float top = r.y;
        foreach (var o in L.openings)
        {
            if (o.axis != axis) continue;
            float at = axis == "x" ? o.z : o.x, along = axis == "x" ? o.x : o.z;
            float a0 = axis == "x" ? r.x0 : r.z0, a1 = axis == "x" ? r.x1 : r.z1;
            if ((Mathf.Abs(at - at0) > 0.01f && Mathf.Abs(at - at1) > 0.01f) || along < a0 - 0.01f || along > a1 + 0.01f) continue;
            float lo = o.kind == "window" ? o.y + 1.0f : o.y;
            if (lo > r.y + r.h - 0.1f || lo + o.height < r.y + 0.1f) continue;
            top = Mathf.Max(top, lo + o.height);
        }
        return top;
    }

    /// <summary>Inside SCP-002: a small, ordinary-looking living room where everything is made of flesh. Dark red,
    /// lit by a glowing window and a lamp; veins over the walls, lumps in the corners, tendrils hanging from the ceiling.</summary>
    static void LivingRoom002(Transform t, Room r)
    {
        float w = r.x1 - r.x0, d = r.z1 - r.z0, y = r.y, top = r.y + r.h;
        var flesh = Mat("Flesh", C(0.5f, 0.12f, 0.11f), 0f);
        var fleshDark = Mat("FleshDark", C(0.3f, 0.05f, 0.05f), 0f);
        var fleshPale = Mat("FleshPale", C(0.68f, 0.32f, 0.3f), 0f);
        var vein = Mat("FleshVein", C(0.22f, 0.03f, 0.06f), 0f);
        var glow = Unlit("FleshGlow", C(0.9f, 0.35f, 0.28f));
        var dim = Unlit("FleshDim", C(0.35f, 0.06f, 0.05f));
        float wt = WallT;
        Func<float, float, Vector3> F = (x, z) => new Vector3(r.x0 + x, y, r.z0 + z);

        // a rug, a sofa against the back wall, two armchairs, a coffee table
        Box("Rug", t, F(w / 2f, d / 2f + 0.3f) + Vector3.up * 0.01f, new Vector3(4.2f, 0.02f, 3.0f), fleshDark, false);
        var sofa = Child(t, "Sofa");
        sofa.position = F(w / 2f, d - wt - 0.5f);
        Box("Seat", sofa, new Vector3(0, 0.25f, 0), new Vector3(2.4f, 0.5f, 0.9f), flesh);
        Box("Back", sofa, new Vector3(0, 0.65f, 0.35f), new Vector3(2.4f, 0.7f, 0.25f), flesh, false);
        for (int e = -1; e <= 1; e += 2) Box("Arm", sofa, new Vector3(e * 1.15f, 0.45f, 0), new Vector3(0.25f, 0.5f, 0.9f), flesh, false);
        for (int k = -1; k <= 1; k++) Prim(PrimitiveType.Sphere, "Cushion", sofa, new Vector3(k * 0.72f, 0.56f, -0.05f), new Vector3(0.68f, 0.18f, 0.66f), fleshPale, false);
        for (int e = -1; e <= 1; e += 2)
        {
            var ch = Child(t, "Armchair");
            ch.position = F(w / 2f + e * 2.6f, d / 2f + 0.3f);
            ch.rotation = Quaternion.Euler(0, e * -90f, 0);    // facing the middle of the room
            Box("Seat", ch, new Vector3(0, 0.25f, 0), new Vector3(0.9f, 0.5f, 0.85f), flesh);
            Box("Back", ch, new Vector3(0, 0.7f, -0.35f), new Vector3(0.9f, 0.9f, 0.2f), flesh, false);
            for (int a = -1; a <= 1; a += 2) Box("Arm", ch, new Vector3(a * 0.4f, 0.45f, 0), new Vector3(0.18f, 0.45f, 0.85f), flesh, false);
            Prim(PrimitiveType.Sphere, "Cushion", ch, new Vector3(0, 0.55f, 0.05f), new Vector3(0.65f, 0.16f, 0.6f), fleshPale, false);
        }
        var table = Child(t, "Coffee Table");
        table.position = F(w / 2f, d / 2f + 0.3f);
        Box("Top", table, new Vector3(0, 0.42f, 0), new Vector3(1.3f, 0.07f, 0.7f), fleshPale);
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2)
            Prim(PrimitiveType.Cylinder, "Leg", table, new Vector3(a * 0.55f, 0.2f, b * 0.27f), new Vector3(0.07f, 0.2f, 0.07f), fleshDark, false);
        Prim(PrimitiveType.Sphere, "Bowl", table, new Vector3(0.25f, 0.5f, 0), new Vector3(0.3f, 0.1f, 0.3f), vein, false);

        // a floor lamp in a corner and a TV cabinet facing the sofa
        var lamp = Child(t, "Floor Lamp");
        lamp.position = F(wt + 1.1f, d - wt - 0.5f);
        Prim(PrimitiveType.Cylinder, "Base", lamp, new Vector3(0, 0.03f, 0), new Vector3(0.35f, 0.03f, 0.35f), fleshDark, false);
        Prim(PrimitiveType.Cylinder, "Stem", lamp, new Vector3(0, 0.8f, 0), new Vector3(0.05f, 0.8f, 0.05f), vein, false);
        Prim(PrimitiveType.Cylinder, "Shade", lamp, new Vector3(0, 1.72f, 0), new Vector3(0.5f, 0.2f, 0.5f), glow, false);
        var tv = Child(t, "TV Cabinet");
        tv.position = F(w / 2f, wt + 0.35f);
        Box("Cabinet", tv, new Vector3(0, 0.3f, 0), new Vector3(1.8f, 0.6f, 0.5f), flesh);
        Box("TV", tv, new Vector3(0, 0.95f, 0), new Vector3(1.1f, 0.7f, 0.12f), fleshDark, false);
        Box("Screen", tv, new Vector3(0, 0.95f, 0.065f), new Vector3(0.95f, 0.56f, 0.01f), dim, false);

        // a bookshelf on a side wall, books of flesh
        var shelf = Child(t, "Bookshelf");
        shelf.position = F(w - wt - 0.2f, d - wt - 1.6f);
        Box("Frame", shelf, new Vector3(0, 1.0f, 0), new Vector3(0.35f, 2.0f, 1.2f), fleshDark);
        for (int k = 0; k < 4; k++)
            for (int b = 0; b < 6; b++)
                Box("Book", shelf, new Vector3(-0.04f, 0.25f + k * 0.45f, -0.5f + b * 0.19f), new Vector3(0.28f, 0.3f + 0.05f * ((k + b) % 3), 0.14f), (k + b) % 2 == 0 ? flesh : fleshPale, false);

        // a window glowing red on the far wall, like the reference footage
        var win = Child(t, "Window");
        win.position = F(wt + 0.02f, d / 2f - 1.0f) + Vector3.up * 1.7f;
        win.rotation = Quaternion.Euler(0, 90f, 0);
        Box("Panes", win, Vector3.zero, new Vector3(1.0f, 1.3f, 0.02f), glow, false);
        Box("Bar", win, new Vector3(0, 0, -0.02f), new Vector3(0.06f, 1.3f, 0.03f), vein, false);
        Box("Bar", win, new Vector3(0, 0, -0.02f), new Vector3(1.0f, 0.06f, 0.03f), vein, false);
        Box("Frame", win, new Vector3(0, 0, -0.01f), new Vector3(1.15f, 1.45f, 0.02f), fleshDark, false);
        // a picture frame over the sofa
        Box("Picture", t, F(w / 2f, d - wt - 0.02f) + Vector3.up * 1.9f, new Vector3(0.9f, 0.6f, 0.03f), fleshPale, false);

        // veins over the walls, lumps in the corners, tendrils hanging from the ceiling
        var rnd = new System.Random(2);
        for (int i = 0; i < 26; i++)
        {
            int wall = i % 4;
            float u = (float)rnd.NextDouble(), h = 0.2f + (float)rnd.NextDouble() * (r.h - 0.4f);
            var c = wall == 0 ? F(u * w, wt + 0.02f) : wall == 1 ? F(u * w, d - wt - 0.02f) : wall == 2 ? F(wt + 0.02f, u * d) : F(w - wt - 0.02f, u * d);
            var v = Prim(PrimitiveType.Cylinder, "Vein", t, c + Vector3.up * h, new Vector3(0.06f, 0.5f + (float)rnd.NextDouble() * 0.6f, 0.06f), vein, false);
            v.transform.rotation = Quaternion.Euler(wall < 2 ? 0f : (float)rnd.NextDouble() * 80f - 40f, 0, wall < 2 ? (float)rnd.NextDouble() * 80f - 40f : 0f);
        }
        for (int k = 0; k < 4; k++)
        {
            var c = F(k % 2 == 0 ? wt + 0.3f : w - wt - 0.3f, k < 2 ? wt + 0.3f : d - wt - 0.3f);
            Prim(PrimitiveType.Sphere, "Lump", t, c + Vector3.up * 0.35f, new Vector3(0.9f, 0.9f, 0.9f), fleshDark, false);
            Prim(PrimitiveType.Sphere, "Lump", t, c + Vector3.up * (r.h - 0.3f), new Vector3(1.0f, 0.7f, 1.0f), flesh, false);
        }
        for (int i = 0; i < 9; i++)
        {
            float x = 0.8f + (float)rnd.NextDouble() * (w - 1.6f), z = 0.8f + (float)rnd.NextDouble() * (d - 1.6f);
            float l = 0.3f + (float)rnd.NextDouble() * 0.5f;
            Prim(PrimitiveType.Cylinder, "Tendril", t, F(x, z) + Vector3.up * (top - l), new Vector3(0.07f, l, 0.07f), vein, false);
            Prim(PrimitiveType.Sphere, "Drip", t, F(x, z) + Vector3.up * (top - 2f * l), new Vector3(0.12f, 0.16f, 0.12f), flesh, false);
        }
        // a dim red glow from the ceiling
        Box("CeilingGlow", t, F(w / 2f, d / 2f) + Vector3.up * (top - 0.02f), new Vector3(1.2f, 0.02f, 1.2f), dim, false);
    }

    /// <summary>A briefing room: where a role spawns (and Personnel Intake).</summary>
    static bool IsBriefing(Room r) =>
        L.props.Any(p => (p.type == "role_spawn" || p.type == "spawn") && p.x > r.x0 && p.x < r.x1 && p.z > r.z0 && p.z < r.z1 && Mathf.Abs(p.y - r.y) < 1f);

    /// <summary>The briefing rooms, after the Site Phoenix security hall: a flat ceiling chamfered down to the walls,
    /// long fluorescent tubes set at angles across it, a row of square pillars down the middle of a big hall,
    /// and a water cooler (and benches in the intake hall).</summary>
    static void BriefingRoom(Transform t, Room r, float w, float d)
    {
        float top = r.y + r.h;
        // how far down the chamfer can come: clear of door tops and anything hung on the walls
        float high = Mathf.Max(OpeningTop(r, "x", r.z0, r.z1), OpeningTop(r, "z", r.x0, r.x1));
        foreach (var p in L.props)
            if (p.x >= r.x0 - 0.3f && p.x <= r.x1 + 0.3f && p.z >= r.z0 - 0.3f && p.z <= r.z1 + 0.3f && p.y > r.y + 0.5f && p.y < top)
                high = Mathf.Max(high, p.y + p.h / 2f);
        float c = Mathf.Min(0.6f, top - high - 0.1f);
        var wallCol = StyleOf(r.zone).wall;
        var chamferMat = NoiseMat(r.zone + "Chamfer", wallCol * 0.93f, 0f, 0f, 0.05f);
        if (c >= 0.3f)
        {
            float diag = c * 1.4142f + 0.06f, o = 0.035f;
            // south/north (run along x), west/east (run along z)
            Box("Chamfer", t, new Vector3((r.x0 + r.x1) / 2f, top - c / 2f + o, r.z0 + WallT + c / 2f - o), new Vector3(w, 0.1f, diag), chamferMat, false).transform.rotation = Quaternion.Euler(-45f, 0, 0);
            Box("Chamfer", t, new Vector3((r.x0 + r.x1) / 2f, top - c / 2f + o, r.z1 - WallT - c / 2f + o), new Vector3(w, 0.1f, diag), chamferMat, false).transform.rotation = Quaternion.Euler(45f, 0, 0);
            Box("Chamfer", t, new Vector3(r.x0 + WallT + c / 2f - o, top - c / 2f + o, (r.z0 + r.z1) / 2f), new Vector3(diag, 0.1f, d), chamferMat, false).transform.rotation = Quaternion.Euler(0, 0, 45f);
            Box("Chamfer", t, new Vector3(r.x1 - WallT - c / 2f + o, top - c / 2f + o, (r.z0 + r.z1) / 2f), new Vector3(diag, 0.1f, d), chamferMat, false).transform.rotation = Quaternion.Euler(0, 0, -45f);
        }
        else c = 0f;

        // long tubes, alternately angled across the ceiling
        var housing = Mat("TubeHousing", C(0.24f, 0.24f, 0.25f), 0f);
        float iw = w - 2f * (WallT + c) - 1f, id = d - 2f * (WallT + c) - 1f;
        int nx = Mathf.Max(1, Mathf.RoundToInt(iw / 3.2f)), nz = Mathf.Max(1, Mathf.RoundToInt(id / 3.2f));
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                var tc = new Vector3((r.x0 + r.x1) / 2f - iw / 2f + iw * (i + 0.5f) / nx, top, (r.z0 + r.z1) / 2f - id / 2f + id * (k + 0.5f) / nz);
                var tube = Child(t, "Tube Light");
                tube.position = tc;
                tube.rotation = Quaternion.Euler(0, ((i + k) % 2 == 0 ? 30f : -30f) + (w >= d ? 90f : 0f), 0);
                Box("Housing", tube, new Vector3(0, -0.03f, 0), new Vector3(0.16f, 0.06f, 2.3f), housing, false);
                Box("Tube", tube, new Vector3(0, -0.07f, 0), new Vector3(0.07f, 0.03f, 2.2f), lampMat, false);
            }

        // a row of square pillars down the middle of a big hall
        if (Mathf.Min(w, d) >= 10f)
        {
            bool alongX = w >= d;
            float len = alongX ? w : d;
            var pillarMat = NoiseMat(r.zone + "Pillar", wallCol * 0.92f, 0f, 0f, 0.06f);
            int np = Mathf.Max(2, Mathf.RoundToInt(len / 5f));
            for (int i = 1; i < np; i++)
            {
                float u = len * i / np;
                var pc = alongX ? new Vector3(r.x0 + u, r.y, (r.z0 + r.z1) / 2f) : new Vector3((r.x0 + r.x1) / 2f, r.y, r.z0 + u);
                if (PropIn(r, pc.x - 0.8f, pc.x + 0.8f, pc.z - 0.8f, pc.z + 0.8f)) continue;
                Box("Pillar", t, pc + Vector3.up * (r.h / 2f), new Vector3(0.55f, r.h, 0.55f), pillarMat);
                Box("PillarBase", t, pc + Vector3.up * 0.06f, new Vector3(0.66f, 0.12f, 0.66f), pillarMat, false);
            }
            // benches along the wall the room's sign hangs over
            if (r.zone == "INTAKE")
                for (int e = -1; e <= 1; e += 2)
                {
                    var bc = new Vector3((r.x0 + r.x1) / 2f + e * w * 0.25f, r.y, r.z0 + WallT + 0.45f);
                    if (!PropIn(r, bc.x - 1.8f, bc.x + 1.8f, bc.z - 0.6f, bc.z + 0.6f)) Bench(t, bc, 3.0f, true);
                }
        }

        // a water cooler in the first clear corner (the security office places its own)
        if (r.id != "security") CornerCooler(t, r);
    }

    /// <summary>Light Containment's hallways, after the Site Phoenix footage: a flat ceiling with 45-degree chamfers
    /// where it meets the walls, square concrete pilasters along both walls, long fluorescent tubes across the
    /// ceiling, and a segmental arch portal at each end.</summary>
    static void ChamferCorridor(Transform t, Room r, float w, float d)
    {
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        float top = r.y + r.h;
        string side = alongX ? "x" : "z", endAxis = alongX ? "z" : "x";
        float doors = OpeningTop(r, side, alongX ? r.z0 : r.x0, alongX ? r.z1 : r.x1);
        // keep the chamfer clear of signs and anything else hung on the long walls
        foreach (var p in L.props)
        {
            if (p.x < r.x0 - 0.3f || p.x > r.x1 + 0.3f || p.z < r.z0 - 0.3f || p.z > r.z1 + 0.3f || p.y <= r.y + 0.5f || p.y >= top) continue;
            float pv = alongX ? p.z - r.z0 : p.x - r.x0;
            if (pv < 0.8f || pv > wid - 0.8f) doors = Mathf.Max(doors, p.y + p.h / 2f);
        }
        float c = Mathf.Clamp(top - Mathf.Max(doors, r.y + 2.4f) - 0.15f, 0.3f, 0.75f);
        var wallCol = StyleOf(r.zone).wall;
        var chamferMat = NoiseMat(r.zone + "Chamfer", wallCol * 0.93f, 0f, 0f, 0.05f);
        var pierMat = NoiseMat(r.zone + "Pier", wallCol * 0.88f, 0f, 0f, 0.05f);
        var housing = Mat("TubeHousing", C(0.24f, 0.24f, 0.25f), 0f);
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        Func<float, float, float, Vector3> S = (su, sy, sv) => alongX ? new Vector3(su, sy, sv) : new Vector3(sv, sy, su);
        Func<float, Quaternion> Rot = ang => alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);

        // the chamfers along both long walls
        float diag = c * 1.4142f + 0.06f;
        for (int sd = 0; sd < 2; sd++)
        {
            float v = sd == 0 ? WallT + c / 2f - 0.035f : wid - WallT - c / 2f + 0.035f;
            var g = Box("Chamfer", t, P(len / 2f, top - c / 2f + 0.035f, v), S(len, 0.1f, diag), chamferMat, false);
            g.transform.rotation = Rot(sd == 0 ? 45f : -45f);
        }

        // square pilasters every 4 m or so up to the chamfer, where the wall is clear
        int np = Mathf.Max(2, Mathf.RoundToInt(len / 4f));
        for (int i = 1; i < np; i++)
        {
            float u = len * i / np;
            for (int sd = 0; sd < 2; sd++)
            {
                float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
                float along = (alongX ? r.x0 : r.z0) + u;
                if (WallOpenings(side, at, r).Any(o => Mathf.Abs(o.x - along) < o.y + 0.5f)) continue;
                float v = sd == 0 ? WallT + 0.17f : wid - WallT - 0.17f;
                var pc = P(u, r.y, v);
                if (PropIn(r, pc.x - 0.5f, pc.x + 0.5f, pc.z - 0.5f, pc.z + 0.5f) || TextNear(pc, 1.3f, r.y, top)) continue;
                float ph = top - c - r.y;
                Box("Pilaster", t, pc + Vector3.up * (ph / 2f), S(0.42f, ph, 0.34f), pierMat);
                Box("PilasterCap", t, pc + Vector3.up * (ph - 0.08f), S(0.52f, 0.16f, 0.4f), pierMat, false);
                Box("PilasterBase", t, pc + Vector3.up * 0.06f, S(0.5f, 0.12f, 0.4f), pierMat, false);
                // diagonal braces in the wall plane, from the pilaster up to the chamfer either side
                float bl = Mathf.Min(1.0f, ph * 0.3f);
                for (int e = -1; e <= 1; e += 2)
                {
                    var b = Box("Brace", t, pc + Vector3.up * (ph - bl / 2f) + (alongX ? Vector3.right : Vector3.forward) * (e * bl / 2f),
                                S(0.16f, bl * 1.4142f, 0.24f), pierMat, false);
                    b.transform.rotation = alongX ? Quaternion.Euler(0, 0, -e * 45f) : Quaternion.Euler(e * 45f, 0, 0);
                }
            }
            // a beam across the ceiling over each pair of pilasters
            Box("CeilingBeam", t, P(u, top - 0.16f, wid / 2f), S(0.32f, 0.32f, wid - 2f * WallT), pierMat, false);
        }

        // the SCP emblem on the side walls near each end, where the wall is clear
        for (int e = 0; e < 2; e++)
        {
            float u = e == 0 ? 1.4f : len - 1.4f;
            int sd = (e + Mathf.Abs(r.id.GetHashCode())) % 2;
            float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
            float along = (alongX ? r.x0 : r.z0) + u;
            if (len < 8f || WallOpenings(side, at, r).Any(o => Mathf.Abs(o.x - along) < o.y + 0.6f)) continue;
            var ec = P(u, r.y + 1.9f, sd == 0 ? WallT + 0.02f : wid - WallT - 0.02f);
            if (PropIn(r, ec.x - 0.6f, ec.x + 0.6f, ec.z - 0.6f, ec.z + 0.6f) || TextNear(ec, 0.35f, ec.y - 0.35f, ec.y + 0.35f)) continue;
            var em = Child(t, "SCP Emblem");
            em.position = ec;
            // +z into the wall
            em.rotation = Quaternion.Euler(0, alongX ? (sd == 0 ? 180f : 0f) : (sd == 0 ? -90f : 90f), 0);
            Emblem(em, 0.55f);
        }

        // long fluorescent tubes across the ceiling, in a housing
        int nl = np;                          // one between each pair of ceiling beams
        float tl = Mathf.Min(2.2f, wid - 2f * c - 0.6f);
        for (int i = 0; i < nl; i++)
        {
            float u = len * (i + 0.5f) / nl;
            Box("TubeHousing", t, P(u, top - 0.03f, wid / 2f), S(0.16f, 0.06f, tl + 0.1f), housing, false);
            Box("Tube", t, P(u, top - 0.07f, wid / 2f), S(0.07f, 0.03f, tl), lampMat, false);
        }

        // a segmental arch portal at each end
        float endTop = OpeningTop(r, endAxis, alongX ? r.x0 : r.z0, alongX ? r.x1 : r.z1);
        float spring = Mathf.Max(endTop + 0.08f, r.y + 2.6f);
        float rise = top - spring - 0.02f;
        float pier = 0.45f, depth = 0.5f;
        float v0 = WallT + pier, v1 = wid - WallT - pier, span = v1 - v0, cv = wid / 2f;
        for (int e = 0; e < 2; e++)
        {
            float u = e == 0 ? depth / 2f : len - depth / 2f;
            for (int sd = 0; sd < 2; sd++)
                Box("PortalPier", t, P(u, (spring + r.y) / 2f, sd == 0 ? WallT + pier / 2f : wid - WallT - pier / 2f), S(depth, spring - r.y, pier), pierMat, false);
            if (rise < 0.2f || span < 1f)
            {
                Box("PortalLintel", t, P(u, (spring + top) / 2f, cv), S(depth, top - spring, span), pierMat, false);
                continue;
            }
            float R = (span * span / 4f + rise * rise) / (2f * rise);
            Func<float, float> Y = vv => spring + Mathf.Sqrt(Mathf.Max(0f, R * R - (vv - cv) * (vv - cv))) - (R - rise);
            const int ns = 20;
            for (int k = 0; k < ns; k++)
            {
                float va = v0 + span * k / ns, vb = v0 + span * (k + 1) / ns;
                float ya = Y(va), yb = Y(vb), lo = Mathf.Max(ya, yb);
                if (top - lo > 0.02f)
                    Box("Spandrel", t, P(u, (lo + top) / 2f, (va + vb) / 2f), S(depth, top - lo, vb - va + 0.01f), pierMat, false);
                float ch = Mathf.Sqrt((vb - va) * (vb - va) + (yb - ya) * (yb - ya)) + 0.02f;
                float ang = Mathf.Atan2(yb - ya, vb - va) * Mathf.Rad2Deg;
                var g = Box("ArchRib", t, P(u, (ya + yb) / 2f + 0.14f, (va + vb) / 2f), S(depth + 0.04f, 0.28f, ch), pierMat, false);
                g.transform.rotation = Rot(ang);
            }
        }

        HallClutter(t, r, top - c - 0.1f, len / np);
    }

    /// <summary>A hallway roofed with a concrete barrel vault, after the reference footage: ribs (and pilasters
    /// under them) every few metres, a strip light along the crown and small lamps where the vault springs.</summary>
    static void VaultedCorridor(Transform t, Room r, float w, float d)
    {
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        float top = r.y + r.h;
        string side = alongX ? "x" : "z";
        float doors = OpeningTop(r, side, alongX ? r.z0 : r.x0, alongX ? r.z1 : r.x1);
        float span0 = wid - 2f * WallT;
        float rise = Mathf.Min(span0 / 2f - 0.05f, top - 0.03f - Mathf.Max(doors + 0.15f, r.y + 2.2f));
        float spring = top - 0.03f - rise;
        var vaultMat = NoiseMat(r.zone + "Vault", StyleOf(r.zone).wall * 0.97f, 0f, 0f, 0.05f);
        var ribMat = NoiseMat(r.zone + "Rib", StyleOf(r.zone).wall * 0.86f, 0f, 0f, 0.05f);
        var wallLamp = Unlit("WallLamp", C(1f, 0.98f, 0.92f));
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        Func<float, float, float, Vector3> S = (su, sy, sv) => alongX ? new Vector3(su, sy, sv) : new Vector3(sv, sy, su);

        // the ribs (and the pilasters under them) every 4 m or so
        int nr = Mathf.Max(2, Mathf.RoundToInt(len / 4f));
        var ribs = new List<float>();
        for (int i = 0; i <= nr; i++) ribs.Add(Mathf.Clamp(len * i / nr, 0.15f, len - 0.15f));

        if (rise > 0.35f)
        {
            float span = wid - 2f * WallT;
            float R = (span * span / 4f + rise * rise) / (2f * rise);
            float th0 = Mathf.Asin(Mathf.Clamp(span / 2f / R, -1f, 1f));
            float cy = top - 0.03f - R, cv = wid / 2f;
            int ns = 12;
            for (int k = 0; k < ns; k++)
            {
                float a0 = -th0 + 2f * th0 * k / ns, a1 = -th0 + 2f * th0 * (k + 1) / ns;
                float v0 = cv + R * Mathf.Sin(a0), y0 = cy + R * Mathf.Cos(a0);
                float v1 = cv + R * Mathf.Sin(a1), y1 = cy + R * Mathf.Cos(a1);
                float chord = Mathf.Sqrt((v1 - v0) * (v1 - v0) + (y1 - y0) * (y1 - y0)) + 0.02f;
                float ang = Mathf.Atan2(y1 - y0, v1 - v0) * Mathf.Rad2Deg;
                var rot = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
                // the shell, offset outward a little so its inner face sits on the arc
                float am = (a0 + a1) / 2f;
                float ov = Mathf.Sin(am) * 0.06f, oy = Mathf.Cos(am) * 0.06f;
                Box("Vault", t, P(len / 2f, (y0 + y1) / 2f + oy, (v0 + v1) / 2f + ov), S(len, 0.12f, chord), vaultMat, false).transform.rotation = rot;
                foreach (float u in ribs)
                {
                    bool end = u < 0.5f || u > len - 0.5f;          // the portal arches at each end are heavier
                    float rt = end ? 0.32f : 0.14f, rd = end ? 0.7f : 0.32f;
                    float uu = end ? (u < 0.5f ? rd / 2f : len - rd / 2f) : u;
                    Box("Rib", t, P(uu, (y0 + y1) / 2f - Mathf.Cos(am) * (rt / 2f), (v0 + v1) / 2f - Mathf.Sin(am) * (rt / 2f)), S(rd, rt, chord), ribMat, false).transform.rotation = rot;
                }
            }
        }
        // a strip light along the crown, and lamps at the springing line
        Box("CrownLight", t, P(len / 2f, top - 0.09f - (rise > 0.35f ? 0f : 0f), wid / 2f), S(Mathf.Max(0.5f, len - 1f), 0.04f, 0.16f), lampMat, false);
        int nwl = Mathf.Max(1, Mathf.RoundToInt(len / 6f));
        for (int i = 0; i < nwl; i++)
        {
            float u = (i + 0.5f) / nwl * len;
            for (int sd = 0; sd < 2; sd++)
            {
                float v = sd == 0 ? WallT + 0.04f : wid - WallT - 0.04f;
                var lc = P(u, spring - 0.3f, v);
                if (BlockedByOpening(lc) || TextNear(lc, 0.12f, lc.y - 0.1f, lc.y + 0.1f)) continue;
                Box("WallLamp", t, lc, new Vector3(0.14f, 0.08f, 0.14f), wallLamp, false);
            }
        }
        // yellow lines painted along both sides, arrows near the ends, and bollards beside every side door
        var yellow = Mat("FloorPaintYellow", C(0.8f, 0.63f, 0.12f), 0f);
        float fy = r.y + 0.004f;
        if (wid >= 6f)
        {
            for (int sd = 0; sd < 2; sd++)
                Box("FloorLine", t, P(len / 2f, fy, sd == 0 ? 1.1f : wid - 1.1f), S(Mathf.Max(0.5f, len - 1.6f), 0.008f, 0.12f), yellow, false);
            if (len >= 9f)
                for (int e = 0; e < 2; e++)
                {
                    float dir = e == 0 ? -1f : 1f;                                    // pointing out of each end
                    float u = e == 0 ? 3.0f : len - 3.0f, v = e == 0 ? wid * 0.32f : wid * 0.68f;
                    Box("Arrow", t, P(u - dir * 0.4f, fy, v), S(1.6f, 0.008f, 0.32f), yellow, false);
                    for (int hd = -1; hd <= 1; hd += 2)
                    {
                        var head = Box("ArrowHead", t, P(u + dir * 0.55f - dir * 0.32f, fy + 0.001f, v + hd * 0.3f), S(0.95f, 0.008f, 0.26f), yellow, false);
                        float a = (alongX ? 1f : -1f) * dir * hd * 38f;
                        head.transform.rotation = Quaternion.Euler(0, a, 0);
                    }
                }
        }
        var bollard = Mat("Bollard", C(0.85f, 0.68f, 0.1f), 0f);
        var bollardBand = Mat("BollardBand", C(0.1f, 0.1f, 0.1f), 0f);
        for (int sd = 0; sd < 2; sd++)
        {
            float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
            float v = sd == 0 ? WallT + 0.45f : wid - WallT - 0.45f;
            foreach (var o in WallOpenings(side, at, r))
                for (int e = -1; e <= 1; e += 2)
                {
                    float u = o.x + e * (o.y + 0.35f) - (alongX ? r.x0 : r.z0);
                    if (u < 0.4f || u > len - 0.4f) continue;
                    var c = P(u, r.y, v);
                    if (PropIn(r, c.x - 0.3f, c.x + 0.3f, c.z - 0.3f, c.z + 0.3f)) continue;
                    Prim(PrimitiveType.Cylinder, "Bollard", t, c + Vector3.up * 0.45f, new Vector3(0.24f, 0.45f, 0.24f), bollard, true);
                    Prim(PrimitiveType.Cylinder, "BollardBand", t, c + Vector3.up * 0.72f, new Vector3(0.245f, 0.05f, 0.245f), bollardBand, false);
                }
        }

        HallClutter(t, r, spring - 0.1f, len / nr);

        // pilasters under the ribs, where the wall is clear
        foreach (float u in ribs)
            for (int sd = 0; sd < 2; sd++)
            {
                float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
                float along = (alongX ? r.x0 : r.z0) + u;
                if (WallOpenings(side, at, r).Any(o => Mathf.Abs(o.x - along) < o.y + 0.45f)) continue;
                if (TextOn(side, at, sd == 0 ? 1 : -1, along - 0.25f, along + 0.25f, r.y, spring)) continue;
                float v = sd == 0 ? WallT + 0.14f : wid - WallT - 0.14f;
                var c = P(u, r.y, v);
                if (PropIn(r, c.x - 0.5f, c.x + 0.5f, c.z - 0.5f, c.z + 0.5f)) continue;
                Box("Pilaster", t, c + Vector3.up * ((spring - r.y) / 2f), S(0.32f, spring - r.y, 0.28f), ribMat);
            }
    }

    /// <summary>A yellow hazard plate: a black warning triangle and, if given, a title and a red subtitle beside it.
    /// The plate faces away from +z of <paramref name="t"/> (like signs: +z points into the wall).</summary>
    static void HazardPlate(Transform t, Vector3 c, float size, string title, string sub)
    {
        var yellow = Unlit("HazardYellow", C(0.95f, 0.78f, 0.1f));
        var black = Unlit("HazardBlack", C(0.05f, 0.05f, 0.05f));
        Box("Plate", t, c, new Vector3(size, size, 0.02f), yellow, false);
        float tri = size * 0.62f, cy = c.y - size * 0.06f;
        Box("TriBase", t, new Vector3(c.x, cy - tri * 0.29f, c.z - 0.012f), new Vector3(tri, size * 0.07f, 0.005f), black, false);
        for (int s2 = -1; s2 <= 1; s2 += 2)
        {
            var e = Box("TriSide", t, new Vector3(c.x + s2 * tri * 0.25f, cy + tri * 0.14f, c.z - 0.012f), new Vector3(tri, size * 0.07f, 0.005f), black, false);
            e.transform.localRotation = Quaternion.Euler(0, 0, -s2 * 60f);
        }
        Box("TriMark", t, new Vector3(c.x, cy + tri * 0.02f, c.z - 0.013f), new Vector3(size * 0.06f, tri * 0.3f, 0.005f), black, false);
        if (string.IsNullOrEmpty(title)) return;
        var tx = Text("Title", t, new Vector3(c.x + size * 1.15f, c.y + size * 0.15f, c.z - 0.01f), new Vector2(size * 1.6f, size * 0.45f), 4f, "<b>" + title + "</b>");
        tx.color = new Color(0.12f, 0.12f, 0.13f);
        if (!string.IsNullOrEmpty(sub))
        {
            var st = Text("Class", t, new Vector3(c.x + size * 1.15f, c.y - size * 0.25f, c.z - 0.01f), new Vector2(size * 1.6f, size * 0.35f), 3f, "<b>" + sub + "</b>");
            st.color = new Color(0.75f, 0.08f, 0.06f);
        }
        Box("LabelBack", t, new Vector3(c.x + size * 1.15f, c.y, c.z + 0.002f), new Vector3(size * 1.7f, size, 0.015f), Mat("LabelBack", C(0.82f, 0.82f, 0.8f), 0f), false);
    }

    /// <summary>Beside every SCP cell door, on the outside: "SCP-xxx" and its class next to a hazard sign.</summary>
    static void CellLabel(Opening o, bool plan = false)
    {
        var s = L.scps.FirstOrDefault(x => x.id == o.scp);
        if (s == null || o.a < 0 || o.b < 0) return;
        var cell = L.rooms.FirstOrDefault(r => r.id == s.room);
        var ra = L.rooms[o.a]; var rb = L.rooms[o.b];
        var outside = ra == cell ? rb : rb == cell ? ra : null;
        if (outside == null) return;
        float ox = (outside.x0 + outside.x1) / 2f, oz = (outside.z0 + outside.z1) / 2f;
        // +z of the label points into the wall, i.e. away from the outside room
        float yaw = o.axis == "x" ? (oz > o.z ? 180f : 0f) : (ox > o.x ? -90f : 90f);
        float size = 0.42f;
        if (plan)
        {
            // the plate and its label take about 2.5 plate-widths of wall beside the door: on the left if that's clear
            // (of the wall's ends, other doors and other signs), else on the right, else on the left over whatever is there
            var q = Quaternion.Euler(0f, yaw, 0f);
            var origin = new Vector3(o.x, o.y, o.z) + q * new Vector3(0f, 0f, -(WallT + 0.02f));
            string axis = o.axis;
            float at = axis == "x" ? o.z : o.x;
            int inward = axis == "x" ? (oz > o.z ? 1 : -1) : (ox > o.x ? 1 : -1);
            float wa = axis == "x" ? outside.x0 : outside.z0, wb = axis == "x" ? outside.x1 : outside.z1;
            var ops = WallOpenings(axis, at, outside);
            float best = -(o.width / 2f + 0.35f + size * 2.3f);
            foreach (float lx in new[] { best, o.width / 2f + 0.35f + size * 0.5f })
            {
                var z = ZoneAt(origin, yaw, lx - size / 2f - 0.05f, lx + size * 2f + 0.05f, 1.75f - size / 2f - 0.05f, 1.75f + size / 2f + 0.05f);
                bool inWall = z.a0 >= wa + WallT + 0.1f && z.a1 <= wb - WallT - 0.1f;
                bool overDoor = ops.Any(v => v.x + v.y > z.a0 && v.x - v.y < z.a1);
                if (inWall && !overDoor && ZoneFree(z)) { best = lx; break; }
            }
            cellLabelX[o] = best;
            textZones.Add(ZoneAt(origin, yaw, best - size / 2f - 0.05f, best + size * 2f + 0.05f, 1.75f - size / 2f - 0.05f, 1.75f + size / 2f + 0.05f));
            return;
        }
        var t = Place("SCP-" + s.id + " Label", env, o.x, o.y, o.z, yaw);
        float px = cellLabelX.TryGetValue(o, out var cx) ? cx : -(o.width / 2f + 0.35f + size * 2.3f);
        HazardPlate(t, new Vector3(px, 1.75f, -(WallT + 0.02f)), size, "SCP-" + s.id, (s.cls ?? "").ToUpperInvariant());
    }

    /// <summary>A room counts as a corridor when it's long and narrow, or named like one.</summary>
    static bool CorridorLike(Room r)
    {
        float w = r.x1 - r.x0, d = r.z1 - r.z0, mn = Mathf.Min(w, d), mx = Mathf.Max(w, d);
        return (mn <= 6.5f && mx >= mn * 2.5f) || r.name.Contains("Corridor") || r.name.Contains("Hallway");
    }

    /// <summary>A dark rounded name plaque over a door, on the corridor side, naming the room behind it
    /// (LABORATORY, PERSONNEL, JANITOR CLOSET...), as in the reference footage.</summary>
    static void DoorPlaque(Opening o, bool plan = false)
    {
        if (o.kind != "door" || o.a < 0 || o.b < 0) return;
        var ra = L.rooms[o.a]; var rb = L.rooms[o.b];
        for (int k = 0; k < 2; k++)
        {
            var hall = k == 0 ? ra : rb;
            var behind = k == 0 ? rb : ra;
            if (!CorridorLike(hall) || CorridorLike(behind) || behind.style == "LIFT" || behind.style == "CELL") continue;
            if (o.y + o.height + 0.5f > hall.y + hall.h) continue;
            // an existing department sign over this door already does the job
            if (L.props.Any(p => p.type == "sign" && Mathf.Abs(p.x - o.x) < 1.2f && Mathf.Abs(p.z - o.z) < 1.2f && p.y > o.y + 1.5f && p.y < o.y + 4f)) continue;
            string name = behind.name;
            int cut = name.IndexOf(" / ");
            if (cut > 0) name = name.Substring(0, cut);
            name = name.ToUpperInvariant();
            float hx = (hall.x0 + hall.x1) / 2f, hz = (hall.z0 + hall.z1) / 2f;
            float yaw = o.axis == "x" ? (hz > o.z ? 180f : 0f) : (hx > o.x ? -90f : 90f);
            float pw = Mathf.Clamp(0.22f + name.Length * 0.085f, 0.9f, 1.9f), ph = 0.28f;
            float cy = o.height + 0.3f, cz = -(WallT + 0.035f);
            if (plan)
            {
                var org = new Vector3(o.x, o.y, o.z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, cz);
                textZones.Add(ZoneAt(org, yaw, -pw / 2f - 0.08f, pw / 2f + 0.08f, cy - ph / 2f - 0.08f, cy + ph / 2f + 0.08f));
                continue;
            }
            var t = Place(behind.name + " Plaque", env, o.x, o.y, o.z, yaw);
            var body = Mat("PlaqueDark", C(0.2f, 0.2f, 0.21f), 0f);
            var rim = Mat("PlaqueRim", C(0.32f, 0.32f, 0.33f), 0f);
            Box("Back", t, new Vector3(0, cy, cz + 0.012f), new Vector3(pw + 0.06f, ph + 0.06f, 0.02f), rim, false);
            Box("Body", t, new Vector3(0, cy, cz), new Vector3(pw - ph, ph, 0.04f), body, false);
            for (int e = -1; e <= 1; e += 2)
            {
                var cap = Prim(PrimitiveType.Cylinder, "Cap", t, new Vector3(e * (pw - ph) / 2f, cy, cz), new Vector3(ph, 0.02f, ph), body, false);
                cap.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            }
            var tx = Text("Name", t, new Vector3(0, cy, cz - 0.025f), new Vector2(pw - 0.12f, ph * 0.62f), 1.6f, "<b>" + name + "</b>");
            tx.color = new Color(0.68f, 0.68f, 0.66f);
        }
    }

    /// <summary>Heavy Containment's hallways, after the reference footage: a dark steel tunnel. Heavy portal frames with
    /// cut corners every few metres, dark ribbed wall lining with an amber line, a dark ceiling with small lights,
    /// a grated walkway down the middle, amber lamps over the doors at the ends and hazard plates by the side doors.</summary>
    static void SteelTunnel(Transform t, Room r, float w, float d)
    {
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        float top = r.y + r.h;
        string side = alongX ? "x" : "z", endAxis = alongX ? "z" : "x";
        float dark = r.zone == "HCZ" ? 1f : r.zone == "SHCZ" ? 0.85f : 0.75f;
        var frame = Mat(r.zone + "TunnelFrame", C(0.23f, 0.235f, 0.25f) * dark, 0f);
        var flange = Mat(r.zone + "TunnelFlange", C(0.36f, 0.37f, 0.39f) * dark, 0f);
        var lining = Mat(r.zone + "TunnelLining", C(0.3f, 0.3f, 0.31f) * dark, 0.55f, 0.3f);
        var kick = Mat(r.zone + "TunnelKick", C(0.19f, 0.19f, 0.2f) * dark, 0f);
        var amber = Unlit("TunnelAmber", C(0.85f, 0.55f, 0.12f));
        var amberLine = Mat("TunnelAmberLine", C(0.62f, 0.45f, 0.14f), 0f);
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        Func<float, float, float, Vector3> S = (su, sy, sv) => alongX ? new Vector3(su, sy, sv) : new Vector3(sv, sy, su);
        float c = Mathf.Min(1.0f, (r.h - 3.0f) * 0.8f + 0.4f);              // the cut corners
        float fy = top - c;

        // a dark ceiling under the room's own
        Box("TunnelCeiling", t, P(len / 2f, top - 0.01f, wid / 2f), S(len, 0.02f, wid), kick, false);

        // the lining, bay by bay, left off where a door is
        int nb = Mathf.Max(1, Mathf.RoundToInt(len / 3.2f));
        float bay = len / nb;
        for (int sd = 0; sd < 2; sd++)
        {
            float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
            var ops = WallOpenings(side, at, r);
            float v = sd == 0 ? WallT + 0.035f : wid - WallT - 0.035f;
            for (int i = 0; i < nb; i++)
            {
                float a0 = i * bay, a1 = a0 + bay, base0 = alongX ? r.x0 : r.z0;
                int inw = sd == 0 ? 1 : -1;
                if (ops.Any(o => o.x + o.y > base0 + a0 - 0.1f && o.x - o.y < base0 + a1 + 0.1f))
                {
                    // a door in this bay: just a hazard plate beside it (whichever side isn't lettered already)
                    var o = ops.First(o2 => o2.x + o2.y > base0 + a0 - 0.1f && o2.x - o2.y < base0 + a1 + 0.1f);
                    float dir = o.x - base0 + o.y + 0.9f < len ? 1f : -1f;
                    float pu = o.x - base0 + (o.y + 0.55f) * dir;
                    if (TextOn(side, at, inw, base0 + pu - 0.25f, base0 + pu + 0.25f, r.y + 1.4f, r.y + 1.9f))
                    {
                        pu = o.x - base0 - (o.y + 0.55f) * dir;
                        if (pu < 0.4f || pu > len - 0.4f || TextOn(side, at, inw, base0 + pu - 0.25f, base0 + pu + 0.25f, r.y + 1.4f, r.y + 1.9f)
                            || ops.Any(o2 => Mathf.Abs(o2.x - (base0 + pu)) < o2.y + 0.25f)) continue;
                    }
                    var hp = Child(t, "Hazard");
                    hp.position = P(pu, r.y + 1.65f, sd == 0 ? WallT : wid - WallT);
                    hp.rotation = Quaternion.LookRotation(alongX ? new Vector3(0, 0, sd == 0 ? -1f : 1f) : new Vector3(sd == 0 ? -1f : 1f, 0, 0));
                    HazardPlate(hp, new Vector3(0, 0, -0.03f), 0.38f, null, null);
                    continue;
                }
                // lettering in this bay: leave the lining (and its kick plate and amber line) off, or it'd cover the text
                if (TextOn(side, at, inw, base0 + a0, base0 + a1, r.y, fy)) continue;
                float hgt = fy - r.y;
                Box("Lining", t, P((a0 + a1) / 2f, r.y + hgt / 2f, v), S(bay - 0.02f, hgt, 0.03f), lining, false);
                Box("Kick", t, P((a0 + a1) / 2f, r.y + 0.3f, v + (sd == 0 ? 0.02f : -0.02f)), S(bay - 0.02f, 0.6f, 0.03f), kick, false);
                Box("AmberLine", t, P((a0 + a1) / 2f, r.y + 1.95f, v + (sd == 0 ? 0.02f : -0.02f)), S(bay - 0.02f, 0.06f, 0.03f), amberLine, false);
            }
        }

        // the portal frames
        for (int i = 0; i <= nb; i++)
        {
            float u = Mathf.Clamp(i * bay, 0.2f, len - 0.2f);
            for (int sd = 0; sd < 2; sd++)
            {
                float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
                float along = (alongX ? r.x0 : r.z0) + u;
                float sgn = sd == 0 ? 1f : -1f, wv = sd == 0 ? WallT : wid - WallT;
                bool door = WallOpenings(side, at, r).Any(o => Mathf.Abs(o.x - along) < o.y + 0.25f)
                            || TextOn(side, at, sd == 0 ? 1 : -1, along - 0.3f, along + 0.3f, r.y, fy);
                if (!door)
                {
                    Box("FramePost", t, P(u, r.y + (fy - r.y) / 2f, wv + sgn * 0.17f), S(0.42f, fy - r.y, 0.34f), frame);
                    Box("FrameFlange", t, P(u, r.y + (fy - r.y) / 2f, wv + sgn * 0.35f), S(0.5f, fy - r.y, 0.04f), flange, false);
                }
                float cl = c * 1.414f, ang = Mathf.Atan2(c, sgn * c) * Mathf.Rad2Deg;
                var ch = Box("FrameCorner", t, P(u, fy + c / 2f, wv + sgn * (c / 2f + 0.17f)), S(0.42f, 0.34f, cl + 0.2f), frame, false);
                ch.transform.rotation = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
            }
            float bw = wid - 2f * (WallT + c);
            if (bw > 0.2f) Box("FrameBeam", t, P(u, top - 0.17f, wid / 2f), S(0.42f, 0.34f, bw + 0.3f), frame, false);
        }

        // small ceiling lights in every other bay, and a grated walkway down the middle
        for (int i = 0; i < nb; i += 2)
        {
            float u = (i + 0.5f) * bay;
            Box("LampHousing", t, P(u, top - 0.05f, wid / 2f), S(0.5f, 0.06f, 1.0f), kick, false);
            Box("Lamp", t, P(u, top - 0.085f, wid / 2f), S(0.32f, 0.02f, 0.85f), lampMat, false);
        }
        float gw = Mathf.Min(2.6f, wid - 2.4f);
        Box("Walkway", t, P(len / 2f, r.y + 0.012f, wid / 2f), S(len - 0.4f, 0.02f, gw), Mat("Grating", C(0.24f, 0.25f, 0.27f), 0.08f, 0.6f), false);
        for (int e = -1; e <= 1; e += 2)
            Box("WalkwayEdge", t, P(len / 2f, r.y + 0.018f, wid / 2f + e * (gw / 2f + 0.04f)), S(len - 0.4f, 0.03f, 0.08f), flange, false);

        HallClutter(t, r, fy, bay);

        // amber lamps over the doors at each end
        for (int e = 0; e < 2; e++)
        {
            float at = alongX ? (e == 0 ? r.x0 : r.x1) : (e == 0 ? r.z0 : r.z1);
            float inward = e == 0 ? 1f : -1f;
            foreach (var o in L.openings.Where(o => o.axis == endAxis && Mathf.Abs((endAxis == "x" ? o.z : o.x) - at) < 0.01f &&
                                                   (endAxis == "x" ? o.x : o.z) > (alongX ? r.z0 : r.x0) && (endAxis == "x" ? o.x : o.z) < (alongX ? r.z1 : r.x1) &&
                                                   o.y < r.y + r.h - 0.1f && o.y + o.height > r.y + 0.1f && o.kind != "window"))
            {
                float y = Mathf.Min(o.y + o.height + 0.3f, top - 0.3f);
                var pos = alongX ? new Vector3(at + inward * (WallT + 0.05f), y, o.z) : new Vector3(o.x, y, at + inward * (WallT + 0.05f));
                // a name plaque over the door: the lamp goes above it, or not at all
                if (TextNear(pos, 0.45f, y - 0.11f, y + 0.11f))
                {
                    pos.y = y = o.y + o.height + 0.75f;
                    if (y > top - 0.2f || TextNear(pos, 0.45f, y - 0.11f, y + 0.11f)) continue;
                }
                Box("DoorLamp", t, pos, alongX ? new Vector3(0.1f, 0.22f, 0.9f) : new Vector3(0.9f, 0.22f, 0.1f), amber, false);
            }
        }
    }

    // ------------------------------------------------------------------ dressing (after the reference footage)

    /// <summary>A transit case: a ribbed body, a darker lid band, corner guards and latches. size = footprint x height x depth.</summary>
    static void Case(Transform t, Vector3 c, Vector3 size, bool green, bool collider)
    {
        var body = Mat(green ? "CaseGreen" : "CaseBlue", green ? C(0.2f, 0.36f, 0.24f) : C(0.2f, 0.26f, 0.36f), 0f);
        var trim = Mat(green ? "CaseGreenTrim" : "CaseBlueTrim", green ? C(0.13f, 0.24f, 0.16f) : C(0.13f, 0.17f, 0.25f), 0f);
        var metal = Mat("CaseLatch", C(0.55f, 0.56f, 0.58f), 0f);
        Box("Case", t, c + Vector3.up * (size.y / 2f), size, body, collider);
        Box("Lid", t, c + Vector3.up * (size.y - 0.07f), new Vector3(size.x + 0.02f, 0.1f, size.z + 0.02f), trim, false);
        Box("Rib", t, c + Vector3.up * (size.y * 0.45f), new Vector3(size.x + 0.03f, 0.06f, size.z + 0.03f), trim, false);
        for (int i = -1; i <= 1; i += 2)
            for (int k = -1; k <= 1; k += 2)
                Box("Corner", t, c + new Vector3(i * (size.x / 2f - 0.03f), size.y / 2f, k * (size.z / 2f - 0.03f)), new Vector3(0.08f, size.y + 0.02f, 0.08f), trim, false);
        for (int i = -1; i <= 1; i += 2)
            Box("Latch", t, c + new Vector3(i * size.x * 0.25f, size.y - 0.18f, size.z / 2f + 0.015f), new Vector3(0.12f, 0.1f, 0.03f), metal, false);
    }

    static void Pallet(Transform t, Vector3 c, float w, float d)
    {
        var wood = Mat("Pallet", C(0.52f, 0.42f, 0.3f), 0f);
        for (int i = 0; i < 3; i++)
            Box("Stringer", t, c + new Vector3(-w / 2f + 0.05f + (w - 0.1f) * i / 2f, 0.05f, 0), new Vector3(0.09f, 0.1f, d), wood, false);
        int nb = Mathf.Max(3, Mathf.RoundToInt(d / 0.16f));
        for (int k = 0; k < nb; k++)
            Box("Board", t, c + new Vector3(0, 0.12f, -d / 2f + 0.05f + (d - 0.1f) * k / (nb - 1)), new Vector3(w, 0.025f, 0.1f), wood, false);
        Box("PalletSolid", t, c + Vector3.up * 0.07f, new Vector3(w, 0.14f, d), wood, true).GetComponent<Renderer>().enabled = false;
    }

    static void Sandbags(Transform t, Vector3 c, float w, int rows)
    {
        var bag = Mat("Sandbag", C(0.6f, 0.55f, 0.43f), 0f);
        int per = Mathf.Max(1, Mathf.RoundToInt(w / 0.55f));
        for (int r = 0; r < rows; r++)
            for (int i = 0; i < per - (r % 2); i++)
            {
                float x = -w / 2f + 0.28f + i * 0.55f + (r % 2) * 0.27f;
                Prim(PrimitiveType.Sphere, "Sandbag", t, c + new Vector3(x, 0.08f + r * 0.15f, 0), new Vector3(0.56f, 0.17f, 0.38f), bag, false);
            }
        Box("SandbagsSolid", t, c + Vector3.up * (rows * 0.075f + 0.02f), new Vector3(w, rows * 0.15f + 0.04f, 0.4f), bag, true).GetComponent<Renderer>().enabled = false;
    }

    /// <summary>A run of chain-link fence on steel posts from a to b (axis-aligned), with an optional gate gap
    /// [gap0, gap1] measured along the run. The panels block walking.</summary>
    static void FenceRun(Transform t, Vector3 a, Vector3 b, float h, float gap0 = -1f, float gap1 = -1f)
    {
        var fence = FenceMat();
        var post = Mat("IndSteelPale", C(0.52f, 0.53f, 0.55f), 0f);
        bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.z - a.z);
        float len = alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.z - a.z);
        Vector3 dir = (b - a).normalized;
        var cuts = new List<Vector2>();
        if (gap0 >= 0f && gap1 > gap0) { cuts.Add(new Vector2(0f, gap0)); cuts.Add(new Vector2(gap1, len)); }
        else cuts.Add(new Vector2(0f, len));
        foreach (var seg in cuts)
        {
            float sl = seg.y - seg.x;
            if (sl < 0.2f) continue;
            var mid = a + dir * ((seg.x + seg.y) / 2f);
            var panel = Box("ChainLink", t, mid + Vector3.up * (0.05f + h / 2f), alongX ? new Vector3(sl, h, 0.01f) : new Vector3(0.01f, h, sl), fence, false);
            var col = panel.AddComponent<BoxCollider>();
            col.size = alongX ? new Vector3(1f, 1f, 6f) : new Vector3(6f, 1f, 1f);       // a thicker collider than the panel (local scale is 0.01 thick)
            int np = Mathf.Max(1, Mathf.CeilToInt(sl / 2.2f));
            for (int i = 0; i <= np; i++)
                Prim(PrimitiveType.Cylinder, "FencePost", t, a + dir * (seg.x + sl * i / np) + Vector3.up * (h / 2f + 0.06f), new Vector3(0.07f, h / 2f + 0.06f, 0.07f), post, false);
            foreach (float ry in new[] { 0.06f, h + 0.08f })
                Prim(PrimitiveType.Cylinder, "FenceRail", t, mid + Vector3.up * ry, new Vector3(0.05f, sl / 2f, 0.05f), post, false)
                    .transform.localRotation = alongX ? Quaternion.Euler(0, 0, 90f) : Quaternion.Euler(90f, 0, 0);
        }
    }

    static void Locker(Transform t, Vector3 c, float yaw)
    {
        var body = Mat("Locker", C(0.44f, 0.47f, 0.5f), 0f);
        var dark = Mat("LockerSlot", C(0.12f, 0.12f, 0.13f), 0f);
        var l = Child(t, "Locker");
        l.position = c; l.rotation = Quaternion.Euler(0, yaw, 0);
        Box("Body", l, new Vector3(0, 0.95f, 0), new Vector3(0.5f, 1.9f, 0.5f), body);
        Box("Seam", l, new Vector3(0.22f, 0.95f, 0.252f), new Vector3(0.012f, 1.8f, 0.005f), dark, false);
        for (int i = 0; i < 4; i++)
            Box("Vent", l, new Vector3(0, 1.7f - i * 0.05f, 0.252f), new Vector3(0.26f, 0.015f, 0.005f), dark, false);
        Box("Handle", l, new Vector3(0.15f, 1.05f, 0.26f), new Vector3(0.03f, 0.14f, 0.025f), Mat("CaseLatch", C(0.55f, 0.56f, 0.58f), 0f), false);
    }

    /// <summary>The Foundation emblem on a wall: a pale disc, a dark ring and three arrows pointing in.
    /// Faces away from +z of <paramref name="t"/>.</summary>
    static void Emblem(Transform t, float size)
    {
        var pale = Mat("EmblemPale", C(0.78f, 0.78f, 0.77f), 0f);
        var dark = Mat("EmblemDark", C(0.16f, 0.16f, 0.17f), 0f);
        var disc = Prim(PrimitiveType.Cylinder, "Disc", t, new Vector3(0, 0, 0f), new Vector3(size, 0.01f, size), pale, false);
        disc.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var ring = Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0, 0, -0.012f), new Vector3(size * 0.72f, 0.003f, size * 0.72f), dark, false);
        ring.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var hole = Prim(PrimitiveType.Cylinder, "Inner", t, new Vector3(0, 0, -0.016f), new Vector3(size * 0.56f, 0.003f, size * 0.56f), pale, false);
        hole.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        Prim(PrimitiveType.Sphere, "Hub", t, new Vector3(0, 0, -0.02f), new Vector3(size * 0.16f, size * 0.16f, 0.01f), dark, false);
        for (int k = 0; k < 3; k++)
        {
            float a = (90f + k * 120f) * Mathf.Deg2Rad;
            var arm = Box("Arrow", t, new Vector3(Mathf.Cos(a) * size * 0.36f, Mathf.Sin(a) * size * 0.36f, -0.022f), new Vector3(size * 0.08f, size * 0.36f, 0.006f), dark, false);
            arm.transform.localRotation = Quaternion.Euler(0, 0, k * 120f);
        }
    }

    /// <summary>A water cooler in the first clear corner of a room (none if every corner is taken).</summary>
    static void CornerCooler(Transform t, Room r)
    {
        for (int k = 0; k < 4; k++)
        {
            float x = k % 2 == 0 ? r.x0 + WallT + 0.35f : r.x1 - WallT - 0.35f;
            float z = k < 2 ? r.z0 + WallT + 0.35f : r.z1 - WallT - 0.35f;
            if (PropIn(r, x - 0.9f, x + 0.9f, z - 0.9f, z + 0.9f)) continue;
            if (L.openings.Any(o => Mathf.Abs(o.y - r.y) < 1f && Mathf.Abs(o.x - x) < o.width / 2f + 1.2f && Mathf.Abs(o.z - z) < o.width / 2f + 1.2f)) continue;
            WaterCooler(t, new Vector3(x, r.y, z));
            return;
        }
    }

    static void WaterCooler(Transform t, Vector3 c)
    {
        var w = Child(t, "Water Cooler");
        w.position = c;
        var body = Mat("CoolerBody", C(0.15f, 0.15f, 0.16f), 0f);
        Box("Body", w, new Vector3(0, 0.5f, 0), new Vector3(0.32f, 1.0f, 0.32f), body);
        Box("Tray", w, new Vector3(0, 0.78f, 0.17f), new Vector3(0.2f, 0.03f, 0.06f), Mat("IndSteel", C(0.3f, 0.31f, 0.33f), 0f), false);
        var jug = Unlit("CoolerJug", C(0.45f, 0.62f, 0.9f));
        Prim(PrimitiveType.Cylinder, "Jug", w, new Vector3(0, 1.2f, 0), new Vector3(0.28f, 0.19f, 0.28f), jug, false);
        Prim(PrimitiveType.Cylinder, "Neck", w, new Vector3(0, 1.02f, 0), new Vector3(0.1f, 0.03f, 0.1f), jug, false);
    }

    static void Bench(Transform t, Vector3 c, float len, bool alongX)
    {
        var top = Mat("BenchTop", C(0.5f, 0.4f, 0.3f), 0f);
        var leg = Mat("IndSteel", C(0.3f, 0.31f, 0.33f), 0f);
        Box("Seat", t, c + Vector3.up * 0.43f, alongX ? new Vector3(len, 0.05f, 0.4f) : new Vector3(0.4f, 0.05f, len), top);
        for (int e = -1; e <= 1; e += 2)
            Box("Leg", t, c + (alongX ? new Vector3(e * (len / 2f - 0.15f), 0.2f, 0) : new Vector3(0, 0.2f, e * (len / 2f - 0.15f))), new Vector3(0.06f, 0.4f, 0.06f) + (alongX ? new Vector3(0, 0, 0.3f) : new Vector3(0.3f, 0, 0)), leg, false);
    }

    /// <summary>Room-specific dressing from the reference footage: fenced storage pens in Heavy Containment, and the
    /// Entrance Zone break room doubling as the locker room (lockers, benches, a red-tinted window strip).</summary>
    static void DressRoom(Room r)
    {
        float wt = WallT;
        var host = L.scps.FirstOrDefault(x => x.room == r.id);
        if (host != null && host.id == "002") Chamber002(r, host);
        // offices everywhere have a water cooler (the briefing rooms place their own)
        if (r.style == "OFFICE" && r.zone != "PRISON" && r.id != "security" && !IsBriefing(r)) CornerCooler(Child(env, r.name + " Cooler"), r);
        switch (r.id)
        {
            case "hcz_store":
            {
                var t = Child(env, r.name + " Pen");
                float z = r.z0 + 3.4f, mid = (r.x0 + r.x1) / 2f - (r.x0 + wt);
                FenceRun(t, new Vector3(r.x0 + wt, r.y, z), new Vector3(r.x1 - wt, r.y, z), 2.6f, mid - 0.7f, mid + 0.7f);
                Pallet(t, new Vector3(r.x1 - 1.0f, r.y, r.z0 + 2.6f), 1.2f, 1.0f);
                Case(t, new Vector3(r.x1 - 1.0f, r.y + 0.14f, r.z0 + 2.6f), new Vector3(0.9f, 0.6f, 0.7f), false, false);
                break;
            }
            case "hcz_maint":
            {
                var t = Child(env, r.name + " Pen");
                float z = r.z0 + 4.3f, x = r.x0 + 5.2f;
                FenceRun(t, new Vector3(r.x0 + wt, r.y, z), new Vector3(x, r.y, z), 2.6f, 2.0f, 3.4f);
                FenceRun(t, new Vector3(x, r.y, r.z0 + wt), new Vector3(x, r.y, z), 2.6f);
                Pallet(t, new Vector3(r.x0 + 3.6f, r.y, r.z0 + 1.2f), 1.2f, 1.0f);
                Sandbags(t, new Vector3(r.x0 + 3.6f, r.y + 0.14f, r.z0 + 1.2f), 1.1f, 3);
                break;
            }
            case "lcz_storage":
            {
                var t = Child(env, r.name + " Stock");
                Pallet(t, new Vector3(r.x0 + 1.2f, r.y, r.z0 + 1.0f), 1.2f, 1.0f);
                Case(t, new Vector3(r.x0 + 1.2f, r.y + 0.14f, r.z0 + 1.0f), new Vector3(1.0f, 0.7f, 0.8f), true, false);
                Case(t, new Vector3(r.x0 + 1.2f, r.y + 0.84f, r.z0 + 1.0f), new Vector3(0.8f, 0.5f, 0.6f), false, false);
                break;
            }
            case "security":
            {
                // the security office: a bench along the back wall and a water cooler in the corner (glass partitions come from the layout's windows)
                var t = Child(env, r.name + " Fittings");
                Bench(t, new Vector3((r.x0 + r.x1) / 2f + 0.5f, r.y, r.z0 + wt + 0.35f), 3.0f, true);
                WaterCooler(t, new Vector3(r.x0 + 1.0f, r.y, r.z0 + wt + 0.3f));
                break;
            }
            case "ez_break":
            {
                // the locker room: lockers down both side walls, benches in front, a red-tinted window strip on the back wall
                var t = Child(env, r.name + " Lockers");
                for (int sd = 0; sd < 2; sd++)
                {
                    float x = sd == 0 ? r.x0 + wt + 0.26f : r.x1 - wt - 0.26f;
                    float z0 = r.z0 + 1.8f, z1 = r.z1 - 2.3f;
                    int n = Mathf.FloorToInt((z1 - z0) / 0.52f);
                    for (int i = 0; i < n; i++)
                        Locker(t, new Vector3(x, r.y, z0 + 0.26f + i * 0.52f), sd == 0 ? 90f : -90f);
                    Bench(t, new Vector3(sd == 0 ? r.x0 + 1.5f : r.x1 - 1.5f, r.y, (z0 + z1) / 2f), Mathf.Min(3.2f, z1 - z0 - 1f), false);
                }
                var wnd = Child(t, "Window Strip");
                wnd.position = new Vector3((r.x0 + r.x1) / 2f, r.y + 1.45f, r.z0 + wt);
                BuildWindowWall(wnd, Mathf.Min(8f, r.x1 - r.x0 - 3f), Mathf.Min(1.0f, r.h - 1.9f), C(0.62f, 0.12f, 0.1f));
                break;
            }
        }
    }

    /// <summary>SCP-002's chamber, after the reference footage: a dark hall spanned by rust-brown arched ribs,
    /// round ring lamps in the ceiling, a dark pad under the thing, and orange equipment units along the walls.</summary>
    static void Chamber002(Room r, Scp s)
    {
        var t = Child(env, r.name + " Chamber");
        float w = r.x1 - r.x0, d = r.z1 - r.z0;
        bool alongX = w >= d;                       // the ribs span the short way
        float span = (alongX ? d : w) - WallT * 2f, len = alongX ? w : d;
        float a = span / 2f, b = r.h - 0.12f;
        var rib = Mat("Rib002", C(0.42f, 0.24f, 0.13f), 0f);
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + WallT + v) : new Vector3(r.x0 + WallT + v, y, r.z0 + u);
        int nr = Mathf.Max(2, Mathf.RoundToInt(len / 3.2f));
        for (int i = 0; i < nr; i++)
        {
            float u = len * (i + 0.5f) / nr;
            const int seg = 14;
            for (int k = 0; k < seg; k++)
            {
                float t0 = Mathf.PI * k / seg, t1 = Mathf.PI * (k + 1) / seg;
                float v0 = a - a * Mathf.Cos(t0), y0 = b * Mathf.Sin(t0), v1 = a - a * Mathf.Cos(t1), y1 = b * Mathf.Sin(t1);
                float dv = v1 - v0, dy = y1 - y0, l = Mathf.Sqrt(dv * dv + dy * dy), ang = Mathf.Atan2(dy, dv) * Mathf.Rad2Deg;
                var c = P(u, r.y + (y0 + y1) / 2f, (v0 + v1) / 2f);
                var g = alongX ? Box("Rib", t, c, new Vector3(0.22f, 0.18f, l + 0.06f), rib, false)
                               : Box("Rib", t, c, new Vector3(l + 0.06f, 0.18f, 0.22f), rib, false);
                g.transform.localRotation = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
            }
        }
        // ring lamps in the ceiling, between the ribs
        var housing = Mat("RingHousing", C(0.16f, 0.16f, 0.17f), 0f);
        var ring = Unlit("RingLamp", C(0.95f, 0.95f, 0.92f));
        for (int i = 0; i < nr - 1; i++)
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var c = P(len * (i + 1f) / nr, r.y + r.h - 0.08f, span / 2f + sd * span * 0.28f);
                Prim(PrimitiveType.Cylinder, "RingLamp", t, c, new Vector3(0.75f, 0.06f, 0.75f), housing, false);
                Prim(PrimitiveType.Cylinder, "RingGlow", t, c - Vector3.up * 0.05f, new Vector3(0.6f, 0.012f, 0.6f), ring, false);
                Prim(PrimitiveType.Cylinder, "RingCore", t, c - Vector3.up * 0.065f, new Vector3(0.42f, 0.012f, 0.42f), housing, false);
            }
        // a dark pad under SCP-002
        Prim(PrimitiveType.Cylinder, "Pad", t, new Vector3(s.x, r.y + 0.01f, s.z), new Vector3(5.2f, 0.01f, 5.2f), Mat("Pad002", C(0.1f, 0.1f, 0.11f), 0f), false);
        // orange equipment units against the side walls, clear of doors and of the thing itself
        var orange = Mat("Equip002", C(0.82f, 0.42f, 0.1f), 0f);
        var dark = Mat("EquipDark", C(0.12f, 0.12f, 0.13f), 0f);
        var screen = Unlit("EquipScreen", C(0.2f, 0.85f, 0.75f));
        for (int sd = 0; sd < 2; sd++)
            for (int e = 0; e < 2; e++)
            {
                float u = e == 0 ? 1.4f : len - 1.4f, v = sd == 0 ? 0.45f : span - 0.45f;
                var c = P(u, r.y, v);
                if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(s.x, s.z)) < 3.2f) continue;
                if (L.openings.Any(o => o.kind != "window" && Mathf.Abs(o.x - c.x) < o.width / 2f + 1.2f && Mathf.Abs(o.z - c.z) < o.width / 2f + 1.2f && Mathf.Abs(o.y - r.y) < 1f)) continue;
                if (PropIn(r, c.x - 0.7f, c.x + 0.7f, c.z - 0.7f, c.z + 0.7f)) continue;
                var u3 = Child(t, "Equipment");
                u3.position = c;
                u3.rotation = Quaternion.Euler(0, alongX ? (sd == 0 ? 0f : 180f) : (sd == 0 ? 90f : -90f), 0);
                Box("Body", u3, new Vector3(0, 0.4f, 0), new Vector3(1.1f, 0.8f, 0.6f), orange);
                Box("Top", u3, new Vector3(0, 0.82f, 0), new Vector3(1.12f, 0.04f, 0.62f), dark, false);
                Box("Panel", u3, new Vector3(0, 0.5f, 0.301f), new Vector3(0.8f, 0.3f, 0.01f), dark, false);
                Box("Screen", u3, new Vector3(-0.15f, 0.55f, 0.307f), new Vector3(0.36f, 0.12f, 0.005f), screen, false);
                Box("Vent", u3, new Vector3(0, 0.15f, 0.301f), new Vector3(0.9f, 0.1f, 0.01f), dark, false);
            }
        // the observation room: orange chevrons painted on the floor in front of the window
        var obs = L.rooms.FirstOrDefault(x => x.id == r.id + "_obs");
        var win = L.openings.FirstOrDefault(o => o.kind == "window" && o.a >= 0 && o.b >= 0 && (L.rooms[o.a] == obs || L.rooms[o.b] == obs) && (L.rooms[o.a] == r || L.rooms[o.b] == r));
        if (obs != null && win != null)
        {
            var paint = Mat("FloorPaintOrange", C(0.85f, 0.45f, 0.1f), 0f);
            float ox = (obs.x0 + obs.x1) / 2f, oz = (obs.z0 + obs.z1) / 2f;
            float yaw = win.axis == "x" ? (oz > win.z ? 0f : 180f) : (ox > win.x ? 90f : -90f);   // +z: away from the window
            var pt = Place("Chevrons", t, win.x, obs.y + 0.004f, win.z, yaw);
            for (int k = 0; k < 2; k++)
                for (int e = -1; e <= 1; e += 2)
                {
                    var g = Box("Chevron", pt, new Vector3(e * 0.55f, 0, WallT + 0.9f + k * 0.45f), new Vector3(1.3f, 0.008f, 0.14f), paint, false);
                    g.transform.localRotation = Quaternion.Euler(0, e * 32f, 0);
                }
        }
    }

    /// <summary>Hallway clutter: every so often against a wall, a pallet of sandbags or a stack of transit cases,
    /// and red pipes running up the walls. Kept clear of doors, props and SCPs.</summary>
    static void HallClutter(Transform t, Room r, float pipeTop, float bay)
    {
        bool alongX = (r.x1 - r.x0) >= (r.z1 - r.z0);
        float len = alongX ? r.x1 - r.x0 : r.z1 - r.z0, wid = alongX ? r.z1 - r.z0 : r.x1 - r.x0;
        string side = alongX ? "x" : "z";
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        var pipe = Mat("RedPipe", C(0.55f, 0.08f, 0.06f), 0f);
        var bracket = Mat("IndSteel", C(0.3f, 0.31f, 0.33f), 0f);
        int seed = Mathf.Abs(r.id.GetHashCode());
        int n = Mathf.FloorToInt(len / 7.5f);
        for (int i = 1; i < n; i++)
        {
            float u = (Mathf.Floor((len * i / n) / bay) + 0.5f) * bay;     // midway between ribs / frames
            if (u < 1.5f || u > len - 1.5f) continue;
            int k = (seed + i * 7) % 5;
            int sd = (seed + i) % 2;
            float at = alongX ? (sd == 0 ? r.z0 : r.z1) : (sd == 0 ? r.x0 : r.x1);
            float along = (alongX ? r.x0 : r.z0) + u;
            if (WallOpenings(side, at, r).Any(o => Mathf.Abs(o.x - along) < o.y + 1.3f)) continue;
            if (TextOn(side, at, sd == 0 ? 1 : -1, along - 0.8f, along + 0.8f, r.y, pipeTop)) continue;
            float v = sd == 0 ? WallT + 0.62f : wid - WallT - 0.62f;
            var c = P(u, r.y, v);
            if (PropIn(r, c.x - 1.0f, c.x + 1.0f, c.z - 1.0f, c.z + 1.0f)) continue;
            if (k == 0 || k == 3)
            {
                // a red pipe up the wall, with brackets
                var pc = P(u, r.y, sd == 0 ? WallT + 0.14f : wid - WallT - 0.14f);
                float ph = pipeTop - r.y;
                Prim(PrimitiveType.Cylinder, "RedPipe", t, pc + Vector3.up * (ph / 2f), new Vector3(0.2f, ph / 2f, 0.2f), pipe, false);
                for (int b = 1; b <= 3; b++)
                    Box("PipeBracket", t, pc + Vector3.up * (ph * b / 4f), new Vector3(0.28f, 0.05f, 0.28f), bracket, false);
                continue;
            }
            var g = Child(t, "Clutter");
            g.position = c;
            g.rotation = Quaternion.Euler(0, alongX ? 0f : 90f, 0);
            if (k == 1)
            {
                Pallet(g, Vector3.zero, 1.2f, 1.0f);
                Sandbags(g, new Vector3(0, 0.14f, 0), 1.1f, 3);
            }
            else if (k == 2)
            {
                Case(g, new Vector3(-0.35f, 0, 0), new Vector3(1.1f, 0.8f, 0.9f), true, true);
                Case(g, new Vector3(0.75f, 0, 0), new Vector3(0.8f, 0.7f, 0.8f), false, true);
            }
            else
            {
                Pallet(g, Vector3.zero, 1.2f, 1.0f);
                Case(g, new Vector3(0, 0.14f, 0), new Vector3(1.1f, 0.75f, 0.85f), false, false);
                Case(g, new Vector3(0, 0.89f, 0), new Vector3(0.9f, 0.55f, 0.7f), true, false);
            }
        }
    }

    /// <summary>A white tree in a concrete planter (the cafes, after the reference footage).</summary>
    static void BuildTree(Transform t, Prop p)
    {
        var rnd = new System.Random((int)(p.x * 31f + p.z * 17f));
        Func<float, float, float> Rn = (a, b) => a + (float)rnd.NextDouble() * (b - a);
        var bark = Mat("TreeBark", C(0.9f, 0.9f, 0.88f), 0f);
        var leaves = Mat("TreeCanopy", C(0.97f, 0.97f, 0.96f), 0f);
        var concrete = NoiseMat("Planter", C(0.55f, 0.55f, 0.56f), 0f, 0f, 0.08f);
        float H = p.h > 0f ? p.h : 3.3f;
        Box("Planter", t, new Vector3(0, 0.25f, 0), new Vector3(2.2f, 0.5f, 2.2f), concrete);
        Box("PlanterLedge", t, new Vector3(0, 0.52f, 0), new Vector3(2.4f, 0.05f, 2.4f), concrete, false);
        Box("Soil", t, new Vector3(0, 0.53f, 0), new Vector3(1.9f, 0.02f, 1.9f), Mat("Soil", C(0.16f, 0.14f, 0.13f), 0f), false);
        // the trunk, tapering, in three pieces
        float th = H * 0.5f;
        Vector3 basePt = new Vector3(0, 0.5f, 0);
        Vector3 lean = new Vector3(Rn(-0.08f, 0.08f), 1f, Rn(-0.08f, 0.08f)).normalized;
        float seg = (th - 0.5f) / 3f;
        Vector3 cur = basePt;
        for (int i = 0; i < 3; i++)
        {
            float rad = Mathf.Lerp(0.3f, 0.16f, i / 2f);
            var tr = Prim(PrimitiveType.Cylinder, "Trunk", t, cur + lean * seg / 2f, new Vector3(rad, seg / 2f + 0.03f, rad), bark, i == 0);
            tr.transform.localRotation = Quaternion.FromToRotation(Vector3.up, lean);
            cur += lean * seg;
        }
        // branches spreading up and out, each ending in a cloud of white leaves
        int nb = 5;
        float reach = Mathf.Min(H * 0.32f, 1.5f);
        for (int b = 0; b < nb; b++)
        {
            float yaw = b * 360f / nb + Rn(-20f, 20f);
            float tilt = Rn(32f, 55f);
            Vector3 dir = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(tilt, 0, 0) * Vector3.up;
            Vector3 from = basePt + lean * Rn(th * 0.55f, th - 0.3f);
            float bl = reach * Rn(0.85f, 1.15f);
            var br = Prim(PrimitiveType.Cylinder, "Branch", t, from + dir * bl / 2f, new Vector3(0.09f, bl / 2f, 0.09f), bark, false);
            br.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            Vector3 tip = from + dir * bl;
            float cs = Rn(1.1f, 1.5f) * Mathf.Min(1f, H / 3.6f);
            tip.y = Mathf.Min(tip.y, H - cs * 0.4f);
            Prim(PrimitiveType.Sphere, "Leaves", t, tip, new Vector3(cs, cs * 0.75f, cs), leaves, false);
        }
        float crown = Mathf.Min(1.9f, H * 0.5f);
        Prim(PrimitiveType.Sphere, "Crown", t, basePt + lean * (th - 0.4f) + Vector3.up * (H - 0.5f - crown * 0.38f - (th - 0.4f)) * 0.55f,
             new Vector3(crown, crown * 0.75f, crown), leaves, false);
        Prim(PrimitiveType.Sphere, "Crown", t, new Vector3(0, H - crown * 0.36f, 0), new Vector3(crown * 0.9f, crown * 0.7f, crown * 0.9f), leaves, false);
    }

    /// <summary>A tall window wall with a dark mullion grid in front of a pale, lit glazing.</summary>
    static void BuildWindowWall(Transform t, float W, float Hh, Color tint)
    {
        var glow = Unlit("WindowGlow" + ColorUtility.ToHtmlStringRGB(tint), tint);
        var frame = Mat("WindowFrame", C(0.18f, 0.19f, 0.2f), 0f);
        Box("Glazing", t, new Vector3(0, Hh / 2f, 0.015f), new Vector3(W, Hh, 0.02f), glow, false);
        int nv = Mathf.Max(1, Mathf.RoundToInt(W / 1.2f)), nh = Mathf.Max(1, Mathf.RoundToInt(Hh / 1.0f));
        for (int i = 0; i <= nv; i++)
            Box("Mullion", t, new Vector3(-W / 2f + W * i / nv, Hh / 2f, 0.05f), new Vector3(0.07f, Hh + 0.07f, 0.06f), frame, false);
        for (int k = 0; k <= nh; k++)
            Box("Transom", t, new Vector3(0, Hh * k / nh, 0.05f), new Vector3(W + 0.07f, 0.06f, 0.06f), frame, false);
        Box("Sill", t, new Vector3(0, -0.04f, 0.12f), new Vector3(W + 0.2f, 0.06f, 0.24f), frame, false);
    }

    /// <summary>The Class-D zone, after the reference footage: big halls with an open dark ceiling of steel trusses,
    /// purlins and ductwork, hanging industrial lamps, square concrete pillars, chain-link fencing on steel posts
    /// above concrete jersey barriers along the walls, and yellow lines painted on the floor.
    /// Small rooms and corridors get plain ceiling lights and exposed pipes.</summary>
    static void IndustrialRoom(Transform t, Room r, float w, float d)
    {
        var steel = Mat("IndSteel", C(0.3f, 0.31f, 0.33f), 0f);
        var steelPale = Mat("IndSteelPale", C(0.52f, 0.53f, 0.55f), 0f);
        var concrete = NoiseMat("IndPillar", C(0.64f, 0.64f, 0.65f), 0f, 0f, 0.07f);
        var barrierMat = NoiseMat("IndBarrier", C(0.58f, 0.58f, 0.57f), 0f, 0f, 0.1f);
        var paint = Mat("IndFloorPaint", C(0.78f, 0.62f, 0.12f), 0f);
        var shade = Mat("IndLampShade", C(0.2f, 0.21f, 0.22f), 0f);
        float top = r.y + r.h;
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        bool big = wid >= 6.5f && r.h >= 3.3f;
        Func<float, float, float, Vector3> P = (u, y, v) => alongX ? new Vector3(r.x0 + u, y, r.z0 + v) : new Vector3(r.x0 + v, y, r.z0 + u);
        Func<float, float, float, Vector3> S = (su, sy, sv) => alongX ? new Vector3(su, sy, sv) : new Vector3(sv, sy, su);
        Quaternion AlongU = alongX ? Quaternion.Euler(0, 0, 90f) : Quaternion.Euler(90f, 0, 0);

        if (!big)
        {
            int nx0 = Mathf.Max(1, Mathf.RoundToInt(w / 4f)), nz0 = Mathf.Max(1, Mathf.RoundToInt(d / 4f));
            for (int i = 0; i < nx0; i++)
                for (int k = 0; k < nz0; k++)
                {
                    float x = r.x0 + w * (i + 0.5f) / nx0, z = r.z0 + d * (k + 0.5f) / nz0;
                    Box("LightFrame", t, new Vector3(x, top - 0.02f, z), w >= d ? new Vector3(1.3f, 0.04f, 0.36f) : new Vector3(0.36f, 0.04f, 1.3f), shade, false);
                    Box("Light", t, new Vector3(x, top - 0.045f, z), w >= d ? new Vector3(1.2f, 0.02f, 0.22f) : new Vector3(0.22f, 0.02f, 1.2f), lampMat, false);
                }
            if (len >= 4f && r.style != "DCELL")
                for (int k = 0; k < 2; k++)
                    Prim(PrimitiveType.Cylinder, "Pipe", t, P(len / 2f, top - 0.16f - k * 0.02f, WallT + 0.16f + k * 0.2f), new Vector3(0.1f + k * 0.04f, len / 2f, 0.1f + k * 0.04f), k == 0 ? steelPale : steel, false)
                        .transform.rotation = AlongU;
            return;
        }

        // ---- the open ceiling: trusses across the short span, purlins and a duct along the long one
        bool tall = r.h >= 5.5f;
        int nt = Mathf.Max(1, Mathf.RoundToInt(len / 3.6f));
        for (int i = 0; i < nt; i++)
        {
            float u = len * (i + 0.5f) / nt;
            Box("Truss", t, P(u, top - 0.12f, wid / 2f), S(0.16f, 0.24f, wid), steel, false);
            if (tall)
            {
                float lo = top - 1.0f, span = 0.76f;
                Box("TrussChord", t, P(u, lo, wid / 2f), S(0.12f, 0.12f, wid - 0.4f), steel, false);
                int nv = Mathf.Max(2, Mathf.RoundToInt((wid - 0.4f) / 1.6f));
                float step = (wid - 0.4f) / nv;
                for (int k = 0; k <= nv; k++)
                {
                    float v = 0.2f + k * step;
                    Box("TrussPost", t, P(u, lo + span / 2f + 0.06f, v), S(0.07f, span, 0.07f), steel, false);
                    if (k == nv) break;
                    float dl = Mathf.Sqrt(step * step + span * span), ang = Mathf.Atan2(span, step) * Mathf.Rad2Deg * (k % 2 == 0 ? 1f : -1f);
                    var dg = Box("TrussBrace", t, P(u, lo + span / 2f + 0.06f, v + step / 2f), S(0.05f, 0.05f, dl), steel, false);
                    dg.transform.rotation = alongX ? Quaternion.Euler(-ang, 0, 0) : Quaternion.Euler(0, 0, ang);
                }
            }
            // hanging lamps under each truss
            int nk = Mathf.Max(1, Mathf.RoundToInt(wid / 5f));
            float hang = top - (tall ? 1.6f : Mathf.Min(0.9f, r.h * 0.22f));
            for (int k = 0; k < nk; k++)
            {
                float v = wid * (k + 0.5f) / nk;
                Box("LampCord", t, P(u, (top + hang) / 2f, v), new Vector3(0.02f, top - hang, 0.02f), steel, false);
                Prim(PrimitiveType.Cylinder, "LampShade", t, P(u, hang, v), new Vector3(0.75f, 0.07f, 0.75f), shade, false);
                Prim(PrimitiveType.Cylinder, "Lamp", t, P(u, hang - 0.075f, v), new Vector3(0.55f, 0.01f, 0.55f), lampMat, false);
            }
        }
        for (int k = 1; k <= 3; k++)
            Box("Purlin", t, P(len / 2f, top - 0.3f, wid * k / 4f), S(len, 0.1f, 0.1f), steelPale, false);
        if (r.h >= 4.5f)
        {
            float dv = wid * 0.3f, dy = top - 0.75f;
            Prim(PrimitiveType.Cylinder, "Duct", t, P(len / 2f, dy, dv), new Vector3(0.6f, len / 2f, 0.6f), Mat("IndDuct", C(0.6f, 0.61f, 0.63f), 0f), false)
                .transform.rotation = AlongU;
            int nb = Mathf.Max(1, Mathf.RoundToInt(len / 2.4f));
            for (int i = 1; i < nb; i++)
                Prim(PrimitiveType.Cylinder, "DuctBand", t, P(len * i / nb, dy, dv), new Vector3(0.64f, 0.03f, 0.64f), steel, false)
                    .transform.rotation = AlongU;
        }

        // ---- pillars along the long walls of the biggest halls
        var pillars = WallPillars(t, r, w, d, concrete);

        if (r.style != "PRISON") return;

        // ---- jersey barriers with chain-link above them, along every wall where there's room
        var fence = FenceMat();
        float fenceTop = r.y + Mathf.Min(r.h - 0.3f, 3.1f);
        bool fenced = r.h >= 3.3f;
        for (int wi = 0; wi < 4; wi++)
        {
            string axis = wi < 2 ? "x" : "z";
            float at = wi == 0 ? r.z0 : wi == 1 ? r.z1 : wi == 2 ? r.x0 : r.x1;
            int inward = wi % 2 == 0 ? 1 : -1;
            float from = axis == "x" ? r.x0 : r.z0, to = axis == "x" ? r.x1 : r.z1;
            float L0 = to - from - 1.6f;
            if (L0 < 2f) continue;
            int nb = Mathf.Max(1, Mathf.FloorToInt(L0 / 2.4f));
            float bay = L0 / nb;
            var ops = WallOpenings(axis, at, r);
            Func<float, float, float, Vector3> W = (along, y, across) => axis == "x" ? new Vector3(along, y, at + inward * across) : new Vector3(at + inward * across, y, along);
            Func<float, float, float, Vector3> WS = (sl, sy, sa) => axis == "x" ? new Vector3(sl, sy, sa) : new Vector3(sa, sy, sl);
            for (int b = 0; b < nb; b++)
            {
                float a0 = from + 0.8f + b * bay, a1 = a0 + bay, mid = (a0 + a1) / 2f;
                if (ops.Any(o => o.x + o.y > a0 - 0.6f && o.x - o.y < a1 + 0.6f)) continue;
                var near0 = W(a0 - 0.2f, r.y, WallT);
                var near1 = W(a1 + 0.2f, r.y, WallT + 1.3f);
                if (PropIn(r, near0.x, near1.x, near0.z, near1.z)) continue;
                if (pillars.Any(pc => Mathf.Abs((axis == "x" ? pc.x : pc.z) - mid) < bay / 2f + 0.6f &&
                                      Mathf.Abs((axis == "x" ? pc.z : pc.x) - at) < 1.2f)) continue;
                float l = bay - 0.06f;
                Box("Barrier", t, W(mid, r.y + 0.16f, WallT + 0.32f), WS(l, 0.32f, 0.62f), barrierMat);
                Box("BarrierTop", t, W(mid, r.y + 0.57f, WallT + 0.32f), WS(l, 0.5f, 0.26f), barrierMat);
                Box("BarrierCap", t, W(mid, r.y + 0.84f, WallT + 0.32f), WS(l, 0.05f, 0.3f), barrierMat, false);
                if (!fenced) continue;
                float fy0 = r.y + 0.87f;
                Box("ChainLink", t, W(mid, (fy0 + fenceTop) / 2f, WallT + 0.32f), WS(l, fenceTop - fy0, 0.01f), fence, false);
                for (int e = 0; e < 2; e++)
                {
                    float pa = e == 0 ? a0 + 0.03f : a1 - 0.03f;
                    Prim(PrimitiveType.Cylinder, "FencePost", t, W(pa, (fy0 + fenceTop + 0.08f) / 2f, WallT + 0.32f), new Vector3(0.07f, (fenceTop + 0.08f - fy0) / 2f, 0.07f), steelPale, false);
                }
                Prim(PrimitiveType.Cylinder, "FenceRail", t, W(mid, fenceTop, WallT + 0.32f), new Vector3(0.05f, l / 2f, 0.05f), steelPale, false)
                    .transform.rotation = axis == "x" ? Quaternion.Euler(0, 0, 90f) : Quaternion.Euler(90f, 0, 0);
            }
        }

        // ---- yellow lines painted on the floor, in front of the barriers
        float ins = 1.45f;
        if (w > 2f * ins + 1f && d > 2f * ins + 1f)
        {
            float y = r.y + 0.004f, lw = 0.09f;
            Box("FloorLine", t, new Vector3((r.x0 + r.x1) / 2f, y, r.z0 + ins), new Vector3(w - 2f * ins, 0.008f, lw), paint, false);
            Box("FloorLine", t, new Vector3((r.x0 + r.x1) / 2f, y, r.z1 - ins), new Vector3(w - 2f * ins, 0.008f, lw), paint, false);
            Box("FloorLine", t, new Vector3(r.x0 + ins, y, (r.z0 + r.z1) / 2f), new Vector3(lw, 0.008f, d - 2f * ins), paint, false);
            Box("FloorLine", t, new Vector3(r.x1 - ins, y, (r.z0 + r.z1) / 2f), new Vector3(lw, 0.008f, d - 2f * ins), paint, false);
        }
    }

    /// <summary>Fluorescent fixtures, and in corridors a run of ductwork, a pipe and small wall lamps.</summary>
    static void ModernCeiling(Transform t, Room r, float w, float d)
    {
        var frame = Mat("LightFrame", C(0.3f, 0.31f, 0.33f));
        var duct = Mat("Duct", C(0.62f, 0.63f, 0.65f), 1.2f, 0.25f);
        var pipe = Mat("Pipe", C(0.45f, 0.46f, 0.48f));
        var vent = Mat("Vent", C(0.2f, 0.21f, 0.22f), 0.08f, 0.5f);
        var wallLamp = Unlit("WallLamp", C(1f, 0.98f, 0.92f));
        bool alongX = w >= d;
        float len = alongX ? w : d, wid = alongX ? d : w;
        bool corridor = wid <= 8.5f && len >= 2.8f * wid;     // long and narrow (hallways, observation rooms)
        float top = r.y + r.h;
        if (corridor && wid >= 4f && r.style != "CHECKPOINT")
        {
            // every zone's hallways after the Site Phoenix purge footage (VaultedCorridor and SteelTunnel are the older looks)
            ChamferCorridor(t, r, w, d);
            return;
        }
        if (!corridor && Mathf.Min(w, d) >= 11f && r.style != "CELL")
            WallPillars(t, r, w, d, NoiseMat(r.zone + "Pillar", StyleOf(r.zone).wall * 0.92f, 0f, 0f, 0.06f));

        // fixtures: a frame with three tubes, along the long axis
        int nl = Mathf.Max(1, Mathf.RoundToInt(len / (corridor ? 3.2f : 4f)));
        int nw = corridor ? 1 : Mathf.Max(1, Mathf.RoundToInt(wid / 4f));
        float lightOff = corridor ? -wid * 0.12f : 0f;                // corridors: lights to one side, ducts to the other
        for (int i = 0; i < nl; i++)
            for (int k = 0; k < nw; k++)
            {
                float u = (i + 0.5f) / nl * len, v = corridor ? wid / 2f + lightOff : (k + 0.5f) / nw * wid;
                var c = alongX ? new Vector3(r.x0 + u, top, r.z0 + v) : new Vector3(r.x0 + v, top, r.z0 + u);
                var fs = alongX ? new Vector3(1.3f, 0.06f, 0.55f) : new Vector3(0.55f, 0.06f, 1.3f);
                Box("LightFrame", t, c + Vector3.down * 0.03f, fs, frame, false);
                for (int tb = -1; tb <= 1; tb++)
                {
                    var o = alongX ? new Vector3(0, -0.065f, tb * 0.15f) : new Vector3(tb * 0.15f, -0.065f, 0);
                    Box("Tube", t, c + o, alongX ? new Vector3(1.2f, 0.03f, 0.07f) : new Vector3(0.07f, 0.03f, 1.2f), lampMat, false);
                }
                if (corridor && i % 2 == 1)
                {
                    // a ceiling vent between the lights
                    float vu = u - len / nl / 2f;
                    var vc = alongX ? new Vector3(r.x0 + vu, top - 0.02f, r.z0 + wid / 2f + lightOff) : new Vector3(r.x0 + wid / 2f + lightOff, top - 0.02f, r.z0 + vu);
                    Box("Vent", t, vc, new Vector3(0.6f, 0.04f, 0.6f), vent, false);
                }
            }
        if (!corridor || r.h < 3.0f) return;

        // ductwork: a big rectangular duct and a pipe running the length of the corridor
        float dv = wid / 2f + wid * 0.22f, pv = 0.35f;
        float dy = top - 0.3f;
        var dcen = alongX ? new Vector3(r.x0 + len / 2f, dy, r.z0 + dv) : new Vector3(r.x0 + dv, dy, r.z0 + len / 2f);
        var dsize = alongX ? new Vector3(len, 0.45f, 0.75f) : new Vector3(0.75f, 0.45f, len);
        Box("Duct", t, dcen, dsize, duct, false);
        int nb = Mathf.Max(1, Mathf.RoundToInt(len / 2.5f));
        for (int i = 1; i < nb; i++)
        {
            float u = len * i / nb;
            var bc = alongX ? new Vector3(r.x0 + u, dy, r.z0 + dv) : new Vector3(r.x0 + dv, dy, r.z0 + u);
            Box("DuctBand", t, bc, alongX ? new Vector3(0.06f, 0.49f, 0.79f) : new Vector3(0.79f, 0.49f, 0.06f), frame, false);
        }
        var pc = alongX ? new Vector3(r.x0 + len / 2f, top - 0.18f, r.z1 - pv) : new Vector3(r.x1 - pv, top - 0.18f, r.z0 + len / 2f);
        Prim(PrimitiveType.Cylinder, "Pipe", t, pc, new Vector3(0.14f, len / 2f, 0.14f), pipe, false)
            .transform.localRotation = alongX ? Quaternion.Euler(0, 0, 90f) : Quaternion.Euler(90f, 0, 0);

        // small lamps high on both walls
        int nwl = Mathf.Max(1, Mathf.RoundToInt(len / 6f));
        for (int i = 0; i < nwl; i++)
        {
            float u = (i + 0.5f) / nwl * len;
            for (int sd = 0; sd < 2; sd++)
            {
                float v = sd == 0 ? WallT + 0.04f : wid - WallT - 0.04f;
                var lc = alongX ? new Vector3(r.x0 + u, top - 0.55f, r.z0 + v) : new Vector3(r.x0 + v, top - 0.55f, r.z0 + u);
                if (BlockedByOpening(lc) || TextNear(lc, 0.12f, lc.y - 0.1f, lc.y + 0.1f)) continue;
                Box("WallLamp", t, lc, new Vector3(0.12f, 0.08f, 0.12f), wallLamp, false);
            }
        }
    }

    /// <summary>Is a point on a wall inside a door or window opening?</summary>
    static bool BlockedByOpening(Vector3 p)
    {
        foreach (var o in L.openings)
        {
            float along = o.axis == "x" ? p.x - o.x : p.z - o.z;
            float across = o.axis == "x" ? p.z - o.z : p.x - o.x;
            if (Mathf.Abs(across) < 0.5f && Mathf.Abs(along) < o.width / 2f + 0.3f) return true;
        }
        return false;
    }

    static Color ZoneTrim(string zone)
    {
        switch (zone)
        {
            case "EZ": return C(0.2f, 0.5f, 0.25f);
            case "LCZ": return C(0.85f, 0.7f, 0.1f);
            case "HCZ": return C(0.6f, 0.05f, 0.05f);
            case "INTAKE": return C(0.2f, 0.5f, 0.25f);
            case "PRISON": return C(0.85f, 0.45f, 0.1f);
            case "SHCZ": return C(0.9f, 0.05f, 0.05f);
            case "UHCZ": return C(0.55f, 0.2f, 0.85f);
        }
        return C(0.2f, 0.2f, 0.2f);
    }

    /// <summary>One wall of a room along an edge. axis "x": the wall runs along x at z = at; "z": along z at x = at.
    /// inward: which side the room is on (+1 = towards larger coordinates). Openings on the edge are cut out
    /// at their own heights, so one wall can have a ground-floor doorway and an upstairs window above it.</summary>
    static void Wall(Transform parent, Room r, string axis, float at, float from, float to, int inward, Material mat, Material trim)
    {
        const float eps = 0.001f;
        float y0 = r.y, y1 = r.y + r.h;
        var ops = L.openings.Where(o => o.axis == axis && Mathf.Abs((axis == "x" ? o.z : o.x) - at) < eps &&
                                        (axis == "x" ? o.x : o.z) > from - eps && (axis == "x" ? o.x : o.z) < to + eps)
                            .Select(o => new { c = axis == "x" ? o.x : o.z, hw = o.width / 2f,
                                               lo = o.kind == "window" ? o.y + 1.0f : o.y,
                                               hi = (o.kind == "window" ? o.y + 1.0f : o.y) + o.height })
                            .Where(g => g.hi > y0 + eps && g.lo < y1 - eps)
                            .ToList();
        float offset = at + inward * WallT / 2f;
        bool trimmed = r.zone != "PD" && r.style != "CELL106";
        var cuts = new List<float> { from, to };
        foreach (var g in ops) { cuts.Add(Mathf.Clamp(g.c - g.hw, from, to)); cuts.Add(Mathf.Clamp(g.c + g.hw, from, to)); }
        cuts = cuts.Distinct().OrderBy(v => v).ToList();
        for (int i = 0; i + 1 < cuts.Count; i++)
        {
            float a = cuts[i], b = cuts[i + 1];
            if (b - a < 0.005f) continue;
            float m = (a + b) / 2f;
            var gaps = ops.Where(g => m > g.c - g.hw && m < g.c + g.hw)
                          .Select(g => new Vector2(Mathf.Max(g.lo, y0), Mathf.Min(g.hi, y1))).OrderBy(g => g.x).ToList();
            float y = y0;
            foreach (var g in gaps)
            {
                if (g.x > y) Seg(parent, r, axis, at, inward, offset, trimmed, mat, trim, a, b, y, g.x);
                y = Mathf.Max(y, g.y);
            }
            if (y < y1) Seg(parent, r, axis, at, inward, offset, trimmed, mat, trim, a, b, y, y1);
        }
    }

    static void Seg(Transform parent, Room r, string axis, float at, int inward, float offset, bool trimmed, Material mat, Material trim,
                    float a, float b, float y0, float y1)
    {
        if (b - a < 0.01f || y1 - y0 < 0.01f) return;
        float mid = (a + b) / 2f, len = b - a;
        var pos = axis == "x" ? new Vector3(mid, (y0 + y1) / 2f, offset) : new Vector3(offset, (y0 + y1) / 2f, mid);
        var size = axis == "x" ? new Vector3(len, y1 - y0, WallT) : new Vector3(WallT, y1 - y0, len);
        Box("Wall", parent, pos, size, mat);
        if (trimmed && y0 < r.y + 0.01f)
        {
            float ti = at + inward * (WallT + 0.01f);
            if (Bricked(r) && y1 > r.y + 0.5f)
            {
                // a dark stone plinth along the bottom of the brickwork, with the zone's colour as a thin worn line on it
                Band(parent, axis, mid, len, ti + inward * 0.02f, r.y + 0.17f, 0.34f, NoiseMat("Plinth", C(0.27f, 0.26f, 0.25f), 0f, 0f, 0.1f));
                Band(parent, axis, mid, len, ti + inward * 0.035f, r.y + 0.3f, 0.045f, Mat(r.zone + "TrimWorn", ZoneTrim(r.zone) * 0.65f, 0f));
            }
            else if (Industrial(r) && y1 > r.y + 1.3f)
            {
                Band(parent, axis, mid, len, ti, r.y + 0.6f, 1.2f, Mat("IndWainscot", C(0.36f, 0.36f, 0.37f), 0f));
                Band(parent, axis, mid, len, ti + inward * 0.01f, r.y + 1.22f, 0.05f, Mat("IndWainscotLine", C(0.22f, 0.22f, 0.23f), 0f));
            }
            else if (Modern(r) && y1 > r.y + 0.5f)
            {
                // a darker lower band of wall (painted block), the zone's colour as a thin line on top, and a skirting
                float dado = Mathf.Min(1.1f, y1 - r.y - 0.1f);
                Band(parent, axis, mid, len, ti, r.y + dado / 2f, dado, WallMat(r.style + "Dado", StyleOf(r.style).wall * 0.68f, 0.8f));
                Band(parent, axis, mid, len, ti + inward * 0.005f, r.y + dado + 0.035f, 0.07f, trim);
                Band(parent, axis, mid, len, ti + inward * 0.005f, r.y + 0.05f, 0.1f, Mat("Skirting", C(0.22f, 0.22f, 0.23f)));
            }
            else Band(parent, axis, mid, len, ti, r.y + 0.12f, 0.24f, trim);     // coloured zone stripe along the bottom of the wall
        }
    }

    static void Band(Transform parent, string axis, float mid, float len, float at, float y, float h, Material m)
    {
        var tp = axis == "x" ? new Vector3(mid, y, at) : new Vector3(at, y, mid);
        var ts = axis == "x" ? new Vector3(len, h, 0.02f) : new Vector3(0.02f, h, len);
        Box("Trim", parent, tp, ts, m, false);
    }

    // ------------------------------------------------------------------ doors and windows

    static void BuildOpening(Opening o)
    {
        if (o.kind == "arch") return;
        if (doorsRoot == null) doorsRoot = Child(root, "Doors");
        var parent = doorsRoot;
        float yaw = o.axis == "x" ? 0f : 90f;
        if (o.kind == "window")
        {
            var gw = Place("Window", env, o.x, o.y, o.z, yaw);
            var g = Box("Glass", gw, new Vector3(0, 1.0f + o.height / 2f, 0), new Vector3(o.width, o.height, 0.05f), glassMat);
            g.layer = LayerEnvironment;
            Box("Frame", gw, new Vector3(0, 1.0f, 0), new Vector3(o.width + 0.1f, 0.06f, 0.45f), Mat("Frame", C(0.25f, 0.25f, 0.27f)), false);
            Box("Frame", gw, new Vector3(0, 1.0f + o.height, 0), new Vector3(o.width + 0.1f, 0.06f, 0.45f), Mat("Frame", C(0.25f, 0.25f, 0.27f)), false);
            // dark posts at the ends and mullions every metre or so: the glass partitions of the reference offices
            int nm = Mathf.Max(1, Mathf.RoundToInt(o.width / 1.2f));
            for (int i = 0; i <= nm; i++)
                Box("Mullion", gw, new Vector3(-o.width / 2f + o.width * i / nm, 1.0f + o.height / 2f, 0), new Vector3(i == 0 || i == nm ? 0.1f : 0.06f, o.height, 0.45f), Mat("Frame", C(0.25f, 0.25f, 0.27f)), false);
            return;
        }

        string liftId = null;
        if (o.kind == "liftdoor") { liftId = o.scp; o.kind = "door"; o.level = 0; if (o.name == "") o.name = "Elevator"; }
        string title = o.kind == "cell" ? "SCP-" + o.scp + " Cell Door" : (o.kind == "bars" ? o.name : (o.name == "" ? "Door" : o.name));
        var t = Place(title, parent, o.x, o.y, o.z, yaw);
        var door = Add<SCPDoor>(t.gameObject);
        door.facility = null;   // wired later
        door.doorName = title;
        door.kind = o.kind == "checkpoint" ? SCPDoor.KIND_CHECKPOINT : o.kind == "cell" ? SCPDoor.KIND_CELL : o.kind == "bars" ? SCPDoor.KIND_BARS : SCPDoor.KIND_DOOR;
        door.level = o.level;
        var trig = t.gameObject.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.size = new Vector3(o.width, o.height, 0.7f);
        trig.center = new Vector3(0, o.height / 2f, 0);
        InteractText(door, (door.kind == SCPDoor.KIND_BARS ? "Cell door" : "Open / close") + (o.level > 0 ? "  (Level " + o.level + ")" : ""));

        // Entrance Zone offices get plain grey double doors with a narrow window in each leaf; the rest of the site heavy X-braced ones
        bool officeDoor = o.kind == "door" && NearZone(o, "EZ") && !NearZone(o, "LCZ");
        bool xDoor = !officeDoor && (o.kind == "door" || o.kind == "cell") && !NearZone(o, "PRISON") && !NearZone(o, "PD") && !NearZone(o, "D1499") && !NearZone(o, "D106J");
        Material panelMat;
        if (officeDoor) panelMat = Mat("DoorOfficeGrey", C(0.6f, 0.61f, 0.62f), 0f);
        else if (xDoor) panelMat = Mat("DoorGrey", C(0.5f, 0.51f, 0.52f), 0f);
        else switch (o.kind)
        {
            case "checkpoint": panelMat = Mat("GateWhite", C(0.8f, 0.8f, 0.78f), 0f); break;
            case "cell": panelMat = Mat("DoorCell", C(0.32f, 0.33f, 0.35f), 0.5f, 0.3f); break;
            case "bars": panelMat = Mat("Bars", C(0.2f, 0.2f, 0.22f)); break;
            default: panelMat = Mat("DoorOffice", C(0.42f, 0.47f, 0.55f), 0f); break;
        }
        var panels = new List<Transform>();
        var closed = new List<Vector3>();
        var open = new List<Vector3>();
        if (o.kind == "bars")
        {
            var p = Child(t, "Bars");
            var col = p.gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(o.width, o.height, 0.12f);
            col.center = new Vector3(0, o.height / 2f, 0);
            int n = Mathf.RoundToInt(o.width / 0.18f);
            for (int i = 0; i <= n; i++)
                Prim(PrimitiveType.Cylinder, "Bar", p, new Vector3(-o.width / 2f + o.width * i / n, o.height / 2f, 0), new Vector3(0.04f, o.height / 2f, 0.04f), panelMat, false);
            Box("Rail", p, new Vector3(0, o.height - 0.05f, 0), new Vector3(o.width, 0.08f, 0.08f), panelMat, false);
            Box("Rail", p, new Vector3(0, 1.0f, 0), new Vector3(o.width, 0.06f, 0.06f), panelMat, false);
            AddPanel(p, door, panels, closed, open, Vector3.zero, new Vector3(o.width - 0.1f, 0, 0));
        }
        else
        {
            float thick = o.kind == "door" ? 0.1f : 0.22f;
            for (int s = -1; s <= 1; s += 2)
            {
                var p = Child(t, s < 0 ? "Left" : "Right");
                Box("Panel", p, new Vector3(0, o.height / 2f, 0), new Vector3(o.width / 2f, o.height, thick), panelMat);
                if (xDoor)
                {
                    // a heavy X-braced leaf: a raised border and two crossing braces on both faces
                    var brace = Mat("DoorBrace", C(0.4f, 0.41f, 0.42f));
                    float lw = o.width / 2f, bt = thick + 0.06f;
                    float diag = Mathf.Sqrt(lw * lw + o.height * o.height) - 0.2f;
                    float ang = Mathf.Atan2(o.height, lw) * Mathf.Rad2Deg;
                    for (int k = -1; k <= 1; k += 2)
                        Box("Brace", p, new Vector3(0, o.height / 2f, 0), new Vector3(diag, 0.12f, bt), brace, false)
                            .transform.localRotation = Quaternion.Euler(0, 0, k * ang);
                    Box("Edge", p, new Vector3(0, o.height - 0.06f, 0), new Vector3(lw, 0.12f, bt), brace, false);
                    Box("Edge", p, new Vector3(0, 0.06f, 0), new Vector3(lw, 0.12f, bt), brace, false);
                    Box("Edge", p, new Vector3(-s * (lw / 2f - 0.06f), o.height / 2f, 0), new Vector3(0.12f, o.height, bt), brace, false);
                }
                else if (officeDoor)
                {
                    // a narrow tall window near the meeting edge, a push bar and a kick plate, both faces
                    float lw = o.width / 2f, bt = thick + 0.03f;
                    var frame = Mat("DoorWindowFrame", C(0.28f, 0.29f, 0.3f), 0f);
                    var glass = Mat("DoorWindow", C(0.08f, 0.09f, 0.1f), 0f);
                    float wx = -s * lw * 0.2f, wy = o.height * 0.66f, wh = o.height * 0.36f;
                    Box("WindowFrame", p, new Vector3(wx, wy, 0), new Vector3(0.2f, wh + 0.06f, bt), frame, false);
                    Box("Window", p, new Vector3(wx, wy, 0), new Vector3(0.12f, wh, bt + 0.006f), glass, false);
                    Box("PushBar", p, new Vector3(0, 1.0f, 0), new Vector3(lw * 0.72f, 0.05f, thick + 0.09f), frame, false);
                    Box("KickPlate", p, new Vector3(0, 0.13f, 0), new Vector3(lw - 0.06f, 0.24f, bt), Mat("DoorKick", C(0.45f, 0.46f, 0.47f), 0f), false);
                }
                else if (o.kind == "checkpoint")
                {
                    // a white riveted blast gate leaf: raised ribs and rows of rivets on both faces
                    var rib = Mat("GateRib", C(0.7f, 0.7f, 0.68f), 0f);
                    var rivet = Mat("GateRivet", C(0.5f, 0.5f, 0.5f), 0f);
                    float lw = o.width / 2f, bt = thick + 0.05f;
                    for (int k = 0; k < 4; k++)
                        Box("Rib", p, new Vector3(0, o.height * (0.12f + 0.25f * k), 0), new Vector3(lw - 0.06f, 0.1f, bt), rib, false);
                    Box("Edge", p, new Vector3(-s * (lw / 2f - 0.05f), o.height / 2f, 0), new Vector3(0.1f, o.height, bt), rib, false);
                    for (int k = 0; k < 4; k++)
                        for (int j = 0; j < 5; j++)
                            Box("Rivet", p, new Vector3(-lw / 2f + 0.12f + (lw - 0.24f) * j / 4f, o.height * (0.245f + 0.25f * k), 0), new Vector3(0.04f, 0.04f, bt + 0.02f), rivet, false);
                    Box("Hazard", p, new Vector3(0, o.height - 0.08f, 0), new Vector3(lw, 0.1f, bt + 0.01f), Unlit("HazardYellow", C(0.95f, 0.78f, 0.1f)), false);
                }
                else if (o.kind != "door")
                    Box("Stripe", p, new Vector3(0, o.height * 0.5f, 0), new Vector3(o.width / 2f + 0.001f, 0.12f, thick + 0.01f),
                        Mat("DoorStripe", o.kind == "cell" ? C(0.7f, 0.1f, 0.08f) : C(0.1f, 0.1f, 0.1f)), false);
                var c = new Vector3(s * o.width / 4f, 0, 0);
                AddPanel(p, door, panels, closed, open, c, c + new Vector3(s * (o.width / 2f - 0.08f), 0, 0));
            }
        }
        if (xDoor || officeDoor || o.kind == "checkpoint")
        {
            // a dark steel frame round the opening, on both faces of the wall
            var fm = Mat("DoorFrame", C(0.22f, 0.22f, 0.24f));
            float fd = WallT * 2f + 0.12f;
            Box("FrameTop", t, new Vector3(0, o.height + 0.1f, 0), new Vector3(o.width + 0.4f, 0.2f, fd), fm, false);
            Box("FrameL", t, new Vector3(-o.width / 2f - 0.1f, o.height / 2f, 0), new Vector3(0.2f, o.height, fd), fm, false);
            Box("FrameR", t, new Vector3(o.width / 2f + 0.1f, o.height / 2f, 0), new Vector3(0.2f, o.height, fd), fm, false);
        }
        door.panels = panels.ToArray();
        door.closedPos = closed.ToArray();
        door.openPos = open.ToArray();
        door.speed = o.kind == "door" ? 2.5f : 1.3f;

        // keycard readers on both sides with a status light
        var lights = new List<Renderer>();
        var readerMat = Mat("Reader", C(0.15f, 0.15f, 0.17f));
        for (int side = -1; side <= 1; side += 2)
        {
            var rd = Child(t, "Reader");
            rd.localPosition = new Vector3(o.width / 2f + 0.3f, 1.3f, side * (WallT + 0.03f));
            rd.localRotation = Quaternion.Euler(0, side < 0 ? 0f : 180f, 0);
            Box("Body", rd, Vector3.zero, new Vector3(0.18f, 0.28f, 0.05f), readerMat, false);
            lights.Add(Box("Light", rd, new Vector3(0, 0.09f, -0.03f), new Vector3(0.12f, 0.04f, 0.01f), Unlit("LightClosed", C(0.9f, 0.1f, 0.05f)), false).GetComponent<Renderer>());
            var lt = Text("Level", rd, new Vector3(0, -0.04f, -0.03f), new Vector2(0.16f, 0.12f), 0.6f, o.level > 0 ? "L" + o.level : "--");
            lt.color = o.level >= 4 ? new Color(1f, 0.4f, 0.3f) : Color.white;
        }
        door.lights = lights.ToArray();
        door.lightOpen = Unlit("LightOpen", C(0.15f, 0.9f, 0.2f));
        door.lightClosed = Unlit("LightClosed", C(0.9f, 0.1f, 0.05f));
        door.lightLocked = Unlit("LightLocked", C(1f, 0.55f, 0f));
        door.sound = Audio(t.gameObject, "door", 0.6f, 14f);
        doors.Add(door);
        if (liftId != null)
        {
            if (!liftDoors.TryGetValue(liftId, out var ld)) liftDoors[liftId] = ld = new List<SCPDoor>();
            ld.Add(door);
            InteractText(door, "Elevator doors");
        }
        if (o.kind == "bars" && o.name.StartsWith("Cell ")) cellBlockDoors.Add(door);   // Class-D cells (not Class-E / solitary)
        if (o.kind == "cell")
        {
            if (!cellDoorsByScp.TryGetValue(o.scp, out var list)) cellDoorsByScp[o.scp] = list = new List<SCPDoor>();
            list.Add(door);
            CellLabel(o);
        }
        DoorPlaque(o);
    }

    /// <summary>Does the room on either side of this opening belong to a zone?</summary>
    static bool NearZone(Opening o, string zone)
    {
        foreach (var r in L.rooms)
        {
            if (r.zone != zone) continue;
            if (o.x >= r.x0 - 0.6f && o.x <= r.x1 + 0.6f && o.z >= r.z0 - 0.6f && o.z <= r.z1 + 0.6f && Mathf.Abs(o.y - r.y) < 1f) return true;
        }
        return false;
    }

    static Transform doorsRoot;
    static readonly Dictionary<string, List<SCPDoor>> cellDoorsByScp = new Dictionary<string, List<SCPDoor>>();

    static void AddPanel(Transform p, SCPDoor door, List<Transform> panels, List<Vector3> closed, List<Vector3> open, Vector3 c, Vector3 o)
    {
        p.localPosition = c;
        panels.Add(p);
        closed.Add(c);
        open.Add(o);
        // pressing the panel itself works too
        foreach (var col in p.GetComponentsInChildren<Collider>())
        {
            var b = Add<SCPButton>(col.gameObject);
            b.target = door;
            b.eventName = "Press";
            InteractText(b, door.doorName + (door.level > 0 ? "  (Level " + door.level + ")" : ""));
        }
    }

    // ------------------------------------------------------------------ the SCPs

    const int KObject = 11;     // an SCP that stays in its cell (SCPObject)

    static void BuildEntity(Scp s)
    {
        var room = L.rooms.First(r => r.id == s.room);
        float yaw = s.yaw;
        var t = Place("SCP-" + s.id, root, s.x, room.y, s.z, yaw);
        var e = Add<SCPEntity>(t.gameObject);
        e.scpId = s.id;
        e.kind = s.kind;
        e.objectClass = s.cls;
        e.title = s.title;
        e.homePos = new Vector3(s.x, room.y, s.z);
        e.homeYaw = yaw;
        e.cellMin = new Vector3(room.x0 + 0.4f, room.y, room.z0 + 0.4f);
        e.cellMax = new Vector3(room.x1 - 0.4f, room.y + room.h, room.z1 - 0.4f);
        e.homeZone = room.zone;
        var vis = Child(t, "Visual");
        e.visual = vis;
        bool generic = s.kind == SCPEntity.KGEN;
        float modelTop;
        var imported = ImportedModel(s, vis, t, out modelTop);
        e.face = imported ?? (generic ? BuildModel(s, vis, t) : BuildVisual(s.kind, vis, t));
        if (!string.IsNullOrEmpty(s.fx)) e.fx = BuildFx(vis, s.fx, modelTop > 0 ? modelTop : ModelTop(s));
        if (generic)
        {
            e.aiMode = s.ai;
            e.reconMode = s.recon;
            e.lethal = s.lethal;
            e.infects = s.infects;
            e.appearsBehind = s.behind;
            e.regenerates = s.regen;
            e.needsSight = s.sight;
            e.genHp = s.hp;
            e.chaseSpeed = s.chase;
            e.wanderSpeed = s.wander;
            e.senseRange = s.sense;
            e.touchRange = s.touchRange;
            e.weapon = s.weapon;
            e.touchText = s.touchText;
            e.deathCause = s.death;
            e.followText = s.followText;
        }
        // canon behaviours (any kind)
        e.retaliates = s.retaliates;
        e.killReset = s.killReset;
        e.freeRoam = s.freeRoam;
        e.lightFlee = s.lightFlee;
        e.jokeLines = s.lines ?? new string[0];
        e.petrifies = s.petrifies;
        e.lullTime = s.lullTime;
        e.touchDamage = s.touchDamage;
        e.auraDps = s.auraDps;
        e.auraRange = s.auraRange;
        e.auraGrows = s.auraGrows;
        e.invisible = s.invisible;
        e.stare = s.stare;
        e.warns = s.warns;
        e.touchHeals = s.touchHeals;
        // SCP-939's lures: the voices in Audio/939/, with what each one says
        string voiceDir = Root + "/Audio/" + s.id;
        if (s.kind == SCPEntity.K939 && Directory.Exists(voiceDir))
        {
            var voices = Directory.GetFiles(voiceDir).Where(f => f.EndsWith(".ogg") || f.EndsWith(".wav") || f.EndsWith(".mp3")).OrderBy(f => f)
                .Select(f => AssetDatabase.LoadAssetAtPath<AudioClip>(f.Replace('\\', '/'))).Where(c => c != null).ToArray();
            if (voices.Length > 0)
            {
                e.mimic = Audio(Child(t, "Mimic").gameObject, "", 1f, 30f);
                e.mimicClips = voices;
                e.mimicLines = MimicLines.Take(voices.Length).ToArray();
            }
        }
        if (generic)
        {
            float top = imported != null ? modelTop : ModelTop(s);
            var cc = t.gameObject.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            cc.height = Mathf.Max(0.8f, top);
            cc.radius = Mathf.Clamp(top * 0.3f, 0.35f, 0.55f);
            cc.center = new Vector3(0, cc.height / 2f, 0);
            e.bodyRadius = Mathf.Clamp(cc.radius * 0.7f, 0.25f, 0.35f);      // solid against walls, but fits doorways
        }
        else if (s.kind == SCPEntity.K682)
        {
            var bc = t.gameObject.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(2.2f, 2.4f, 5.5f);
            bc.center = new Vector3(0, 1.2f, 0.3f);
            e.bodyRadius = 0.45f;
        }
        else
        {
            var cc = t.gameObject.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            bool small = s.kind == SCPEntity.K999 || s.kind == SCPEntity.K131;
            cc.radius = small ? 0.6f : 0.5f;
            cc.height = small ? 1.2f : 2.3f;
            cc.center = new Vector3(0, cc.height / 2f, 0);
            e.bodyRadius = small ? 0.28f : 0.3f;
        }
        string voice = generic ? (string.IsNullOrEmpty(s.voice) ? "sting" : s.voice) : s.kind == SCPEntity.K096 ? "scream" : s.kind == SCPEntity.K682 || s.kind == SCPEntity.K939 ? "growl"
                     : s.kind == SCPEntity.K173 ? "scrape" : s.kind == SCPEntity.K106 ? "laugh" : "sting";
        e.voice = Audio(t.gameObject, voice, s.kind == SCPEntity.K096 ? 1f : 0.8f, s.kind == SCPEntity.K096 ? 40f : 25f);
        string it = s.kind == SCPEntity.K173 ? "Restrain (while someone watches it)" : s.kind == SCPEntity.K096 ? "Bag (hold the Head Bag)"
                  : s.kind == SCPEntity.K049 ? "Escort (while sedated)" : s.kind == SCPEntity.K999 ? "Give Candy"
                  : s.kind == SCPEntity.K131 ? "Call" : generic && !string.IsNullOrEmpty(s.press) ? s.press : "Inspect";
        InteractText(e, it, 2.5f);
        entities[s.id] = e;
    }

    /// <summary>An SCP that never leaves its cell: its model, a collider and something to press.</summary>
    static void BuildObject(Scp s)
    {
        if (props == null) props = Child(root, "Props");
        var t = Place("SCP-" + s.id, root, s.x, s.y, s.z, s.yaw);
        var vis = Child(t, "Visual");
        if (ImportedModel(s, vis, t, out _) == null) BuildModel(s, vis, t);
        var rends = vis.GetComponentsInChildren<Renderer>();
        var bounds = rends.Length > 0 ? rends[0].bounds : new Bounds(t.position + Vector3.up * 0.5f, Vector3.one * 0.5f);
        foreach (var r in rends) bounds.Encapsulate(r.bounds);
        var bc = t.gameObject.AddComponent<BoxCollider>();
        bc.center = t.InverseTransformPoint(bounds.center);
        bc.size = Quaternion.Inverse(t.rotation) * bounds.size;
        bc.size = new Vector3(Mathf.Abs(bc.size.x), Mathf.Abs(bc.size.y), Mathf.Abs(bc.size.z));
        var o = Add<SCPObject>(t.gameObject);
        o.scpId = s.id;
        o.objectClass = s.cls;
        o.title = s.title;
        o.lines = s.lines ?? new string[0];
        o.mode = s.omode;
        o.orb = vis.Find("orb");
        o.toyEffect = s.toyEffect ?? "";
        o.deathCause = s.death;
        o.maxTakes = s.maxTakes;
        o.swap = s.swap;
        o.hazardRange = s.hrange;
        o.sound = Audio(t.gameObject, s.omode == SCPObject.AI || s.omode == SCPObject.FEED ? "beep" : "click", 0.5f, 8f);
        InteractText(o, string.IsNullOrEmpty(s.press) ? "Inspect" : s.press, 3f);
        // songs in Audio/<id>/ play when someone comes near
        string musicDir = Root + "/Audio/" + s.id;
        if (Directory.Exists(musicDir))
        {
            var songs = Directory.GetFiles(musicDir).Where(f => f.EndsWith(".mp3") || f.EndsWith(".ogg") || f.EndsWith(".wav")).OrderBy(f => f)
                .Select(f => AssetDatabase.LoadAssetAtPath<AudioClip>(f.Replace('\\', '/'))).Where(c => c != null).ToArray();
            if (songs.Length > 0)
            {
                var mgo = Child(t, "Music").gameObject;
                o.music = Audio(mgo, "", 0.8f, 12f);
                o.musicClips = songs;
            }
        }

        if (s.tray != null && s.tray.Length == 3)
        {
            var tray = Child(t, "Tray");
            tray.localPosition = new Vector3(s.tray[0], s.tray[1], s.tray[2]);
            o.tray = tray;
        }
        if (s.hazard != null && s.hazard.Length == 3)
        {
            var hz = Child(t, "Hazard");
            hz.localPosition = new Vector3(s.hazard[0], s.hazard[1], s.hazard[2]);
            o.hazard = hz;
        }
        if (s.outside != null && s.outside.Length == 3)
            o.outside = Place("SCP-" + s.id + " Exit", root, s.outside[0], s.y, s.outside[1], s.outside[2]);
        var screen = vis.Find("screen");
        if (screen != null)
        {
            o.screen = screen.GetComponent<Renderer>();
            o.screenOff = o.screen.sharedMaterial;
            o.screenA = Unlit("TapeA", C(0.55f, 0.6f, 0.7f));
            o.screenB = Unlit("TapeB", C(0.5f, 0.12f, 0.1f));
            if (!string.IsNullOrEmpty(s.video)) BuildVideo(o, t, s);
        }

        // a dispenser's stock waits on a hidden shelf under the cell floor
        if (s.pool != null && s.pool.Length > 0)
        {
            float stashFloor = s.y - 3f;
            Box("Stash Shelf", env, new Vector3(s.x, stashFloor - 0.1f, s.z), new Vector3(4f, 0.2f, 4f), Mat("Metal", C(0.45f, 0.47f, 0.5f)));
            var stock = new List<Transform>();
            var tags = new List<string>();
            for (int i = 0; i < s.pool.Length; i++)
            {
                var sp = s.pool[i];
                float x = s.x - 1.5f + 0.6f * (i % 6), z = s.z - 1.5f + 0.6f * (i / 6);
                var st = Place("SCP-" + s.id + " stock", props, x, stashFloor + 0.05f, z, 0);
                if (sp.type == "keycard")
                {
                    sp.x = x; sp.z = z; sp.y = stashFloor + 0.05f;
                    BuildKeycard(st, sp);
                }
                else if (BuildItem(st, sp.item, stashFloor + 0.05f, sp) == null) continue;
                stock.Add(st);
                tags.Add(sp.scp ?? "");
            }
            o.pool = stock.ToArray();
            o.poolTag = tags.ToArray();
            o.stashY = stashFloor + 1f;
        }

        // SCP-005, 978, 662 and 714 are items: they sit on the pedestal, ready to be picked up
        if (s.pickup != null && !string.IsNullOrEmpty(s.pickup.item))
        {
            var pt = Place("SCP-" + s.id + " (item)", props, s.pickup.x, s.pickup.y, s.pickup.z, s.pickup.rot);
            var it = BuildItem(pt, s.pickup.item, s.pickup.y, s.pickup);
            if (it != null && it.itemType == "camera") cameras.Add(it);
        }
        if (s.id == "038") BuildEverythingTree(t, vis, o);
        objects.Add(o);
        if (o.orb != null) o.orb.SetParent(t, true);       // SCP-1960-J's sphere moves, so it can't be static
        MarkStatic(vis);
    }

    // ------------------------------------------------------------------ SCP-038, the Everything Tree

    /// <summary>The tree on its planter bed, the mister over it, and everything SCP038 needs: buds on the branches,
    /// the pod and the copy of a person, and the camera that photographs them.</summary>
    static void BuildEverythingTree(Transform t, Transform vis, SCPObject o)
    {
        var bark = NoiseMat("Bark038", C(0.33f, 0.24f, 0.17f), 0f, 0f, 0.15f);
        var leaves = Mat("Leaves038", C(0.22f, 0.42f, 0.16f), 0f);
        var leaves2 = Mat("Leaves038b", C(0.28f, 0.5f, 0.2f), 0f);
        var apple = Mat("Apple038", C(0.72f, 0.12f, 0.1f), 0f);
        var pipe = Mat("MisterPipe", C(0.55f, 0.57f, 0.6f), 0f);
        float H = 4.6f;
        // the trunk (in two leaning pieces) and the boughs
        Prim(PrimitiveType.Cylinder, "Trunk", vis, new Vector3(0, 0.9f, 0), new Vector3(0.42f, 0.9f, 0.42f), bark, false);
        Prim(PrimitiveType.Cylinder, "TrunkUpper", vis, new Vector3(0.05f, 2.2f, 0.03f), new Vector3(0.32f, 0.5f, 0.32f), bark, false)
            .transform.localRotation = Quaternion.Euler(4f, 0, -5f);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 72f + 20f, r = Mathf.Deg2Rad * a;
            var b = Prim(PrimitiveType.Cylinder, "Bough", vis, new Vector3(Mathf.Sin(r) * 0.55f, 2.55f + 0.1f * (i % 2), Mathf.Cos(r) * 0.55f), new Vector3(0.14f, 0.6f, 0.14f), bark, false);
            b.transform.localRotation = Quaternion.Euler(Mathf.Cos(r) * 55f, 0, -Mathf.Sin(r) * 55f);
        }
        // the crown: overlapping clumps of leaves, with apples (and, here and there, things that aren't apples)
        var rnd = new System.Random(38);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 40f * Mathf.Deg2Rad, rr = i == 0 ? 0f : 1.0f + 0.25f * (i % 3);
            var c = new Vector3(Mathf.Sin(a) * rr, (i == 0 ? 3.6f : 3.0f + 0.3f * (i % 2)), Mathf.Cos(a) * rr);
            float sz = i == 0 ? 2.2f : 1.5f + 0.2f * (i % 2);
            Prim(PrimitiveType.Sphere, "Leaves", vis, c, new Vector3(sz, sz * 0.75f, sz), i % 2 == 0 ? leaves : leaves2, false);
        }
        for (int i = 0; i < 14; i++)
        {
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f, rr = 1.3f + 0.6f * (float)rnd.NextDouble();
            var pos = new Vector3(Mathf.Sin(a) * rr, 2.45f + 0.9f * (float)rnd.NextDouble(), Mathf.Cos(a) * rr);
            if (i == 5) Box("Wristwatch", vis, pos, new Vector3(0.05f, 0.07f, 0.02f), Mat("PartB08A40", C(0.69f, 0.54f, 0.25f)), false);
            else if (i == 11) Box("Paperback", vis, pos, new Vector3(0.12f, 0.17f, 0.03f), Mat("Book038", C(0.2f, 0.3f, 0.55f)), false);
            else Prim(PrimitiveType.Sphere, "Apple", vis, pos, Vector3.one * 0.09f, apple, false);
        }
        // the overhead mister (it waters the tree twice a day)
        var room = L.rooms.FirstOrDefault(r => r.id == "cell_038");
        float ceil = room != null ? room.y + room.h - t.position.y - 0.25f : H + 1.2f;
        Box("MisterPipe", vis, new Vector3(0, ceil, 0), new Vector3(3.2f, 0.08f, 0.08f), pipe, false);
        Box("MisterPipe", vis, new Vector3(0, ceil, 0), new Vector3(0.08f, 0.08f, 3.2f), pipe, false);
        for (int i = -1; i <= 1; i += 2)
            for (int k = 0; k < 2; k++)
                Prim(PrimitiveType.Cylinder, "Nozzle", vis, k == 0 ? new Vector3(i * 1.4f, ceil - 0.08f, 0) : new Vector3(0, ceil - 0.08f, i * 1.4f),
                     new Vector3(0.05f, 0.06f, 0.05f), pipe, false);
        // its collider: just the trunk, so you (and the things you're holding) can reach the bark
        var bc = t.GetComponent<BoxCollider>();
        if (bc != null) { bc.center = new Vector3(0, 1.3f, 0); bc.size = new Vector3(0.6f, 2.6f, 0.6f); }
        var bed = Box("PlanterBed", t, new Vector3(0, 0.06f, 0), new Vector3(3.0f, 0.12f, 3.0f), Mat("Invisible", C(0f, 0f, 0f)), true);
        bed.GetComponent<Renderer>().enabled = false;

        var g = Child(t, "Everything Tree");
        var tr = Add<SCP038>(g.gameObject);
        tree038 = tr;
        var foot = Child(g, "Trunk Foot");
        foot.localPosition = new Vector3(0, 0.12f, 0);
        tr.trunk = foot;
        tr.sound = Audio(g.gameObject, "click", 0.6f, 10f);
        // the buds: low on the branches, where a copy can drop clear of the trunk
        var spots = new List<Transform>();
        var buds = new List<Transform>();
        var budMat = Mat("Bud038", C(0.45f, 0.7f, 0.25f), 0f);
        for (int i = 0; i < 6; i++)
        {
            float a = (i * 60f + 30f) * Mathf.Deg2Rad;
            var sp = Child(g, "Bud Spot " + i);
            sp.localPosition = new Vector3(Mathf.Sin(a) * 1.5f, 2.5f, Mathf.Cos(a) * 1.5f);
            spots.Add(sp);
            var bud = Prim(PrimitiveType.Sphere, "Bud", sp, Vector3.zero, Vector3.one, budMat, false).transform;
            bud.gameObject.SetActive(false);
            buds.Add(bud);
        }
        tr.spots = spots.ToArray();
        tr.buds = buds.ToArray();
        // the pod a person's copy grows in, beside the trunk
        var pod = Child(g, "Pod");
        pod.localPosition = new Vector3(0.95f, 0.12f, -0.6f);
        Prim(PrimitiveType.Sphere, "PodShell", pod, new Vector3(0, 0.55f, 0), new Vector3(0.7f, 1.1f, 0.7f), Mat("Pod038", C(0.42f, 0.55f, 0.22f), 0f), false);
        pod.gameObject.SetActive(false);
        tr.pod = pod;
        // the copy itself: the photograph of their avatar on a cut-out, or a pale figure
        var cr = Child(g, "Copy");
        cr.localPosition = new Vector3(0.95f, 0.12f, -0.6f);
        tr.cloneRoot = cr;
        string rtPath = Gen + "/SCP038_Copy.renderTexture";
        var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
        if (rt == null) { rt = new RenderTexture(512, 1024, 24); AssetDatabase.CreateAsset(rt, rtPath); }
        var cutShader = Shader.Find("SCP/Cutout") ?? Shader.Find("Unlit/Transparent Cutout");
        string mPath = Gen + "/SCP038_Copy.mat";
        var cm = AssetDatabase.LoadAssetAtPath<Material>(mPath);
        if (cm == null) { cm = new Material(cutShader); AssetDatabase.CreateAsset(cm, mPath); }
        cm.shader = cutShader;
        cm.mainTexture = rt;
        cm.SetFloat("_Cutoff", 0.25f);
        var quad = Prim(PrimitiveType.Quad, "Photo", cr, new Vector3(0, 1f, 0), new Vector3(1f, 2f, 1f), cm, false);
        tr.snapMat = cm;
        tr.snapQuadT = quad.transform;
        quad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var fig = Child(cr, "Pale Figure");
        var pale = Mat("Clone038", C(0.86f, 0.8f, 0.72f), 0f);
        Prim(PrimitiveType.Capsule, "Body", fig, new Vector3(0, 0.9f, 0), new Vector3(0.42f, 0.55f, 0.28f), pale, false);
        Prim(PrimitiveType.Sphere, "Head", fig, new Vector3(0, 1.6f, 0), new Vector3(0.24f, 0.28f, 0.24f), pale, false);
        Prim(PrimitiveType.Capsule, "LegL", fig, new Vector3(-0.1f, 0.4f, 0), new Vector3(0.15f, 0.42f, 0.15f), pale, false);
        Prim(PrimitiveType.Capsule, "LegR", fig, new Vector3(0.1f, 0.4f, 0), new Vector3(0.15f, 0.42f, 0.15f), pale, false);
        tr.fallbackFigure = fig.gameObject;
        tr.cloneLabel = Text("Label", cr, new Vector3(0, 2.2f, 0), new Vector2(1.6f, 0.35f), 1.2f, "");
        tr.cloneLabelT = tr.cloneLabel.transform;
        cr.gameObject.SetActive(false);
        // the camera that photographs a person as they're copied: players only, on a clear background
        var cg = Child(g, "Copy Camera");
        var cam = cg.gameObject.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = (1 << 9) | (1 << 10) | (1 << 18);     // Player, PlayerLocal, MirrorReflection (your own avatar, head and all)
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 12f;
        cam.targetTexture = rt;
        tr.snapCam = cg;
        tr.snapHalfTan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        cg.gameObject.SetActive(false);
    }

    /// <summary>One spare of every kind of object in the facility, on a hidden shelf under SCP-038's cell: the tree
    /// "grows" a copy by bringing the spare of that kind out. A spare is a real object of its own (a spare stun gun
    /// fires, a spare SCP-005 opens doors); once used up it comes back here.</summary>
    static void BuildCloneStash()
    {
        if (tree038 == null) return;
        var room = L.rooms.FirstOrDefault(r => r.id == "cell_038");
        if (room == null) return;
        float y = room.y - 3.5f;
        float x0 = room.x0 + 0.5f, z0 = room.z0 + 0.5f;
        int perRow = Mathf.Max(1, Mathf.FloorToInt((room.x1 - room.x0 - 1f) / 0.55f));
        buildingSpares = true;
        var keys = new List<string>();
        int n = 0;
        foreach (var kv in cloneKinds)
        {
            var src = kv.Value.Item1;
            float x = x0 + 0.55f * (n % perRow), z = z0 + 0.55f * (n / perRow);
            var st = Place("SCP-038 spare: " + src.item + (src.text != "" ? " (" + Cap(src.text.Split('|')[0]) + ")" : ""), props, x, y, z, 0);
            var it = BuildItem(st, src.item, y, src);
            if (it == null) { Object.DestroyImmediate(st.gameObject); continue; }
            it.refineKey = kv.Value.Item2;
            it.cloneKey = kv.Key;
            if (it.itemType == "camera") cameras.Add(it);
            spares038.Add(it);
            keys.Add(kv.Key);
            n++;
        }
        buildingSpares = false;
        float zEnd = z0 + 0.55f * ((n - 1) / perRow) + 0.5f;
        var shelf = Mat("Metal", C(0.45f, 0.47f, 0.5f));
        Box("038 Stash Shelf", env, new Vector3((room.x0 + room.x1) / 2f, y - 0.1f, (z0 - 0.5f + zEnd) / 2f), new Vector3(room.x1 - room.x0, 0.2f, zEnd - z0 + 1f), shelf);
        foreach (int e in new[] { -1, 1 })
        {
            Box("038 Stash Rim", env, new Vector3((room.x0 + room.x1) / 2f, y + 0.2f, e < 0 ? z0 - 0.5f : zEnd), new Vector3(room.x1 - room.x0, 0.6f, 0.1f), shelf);
            Box("038 Stash Rim", env, new Vector3(e < 0 ? room.x0 : room.x1, y + 0.2f, (z0 - 0.5f + zEnd) / 2f), new Vector3(0.1f, 0.6f, zEnd - z0 + 1f), shelf);
        }
        tree038.pool = spares038.ToArray();
        tree038.poolKey = keys.ToArray();
        tree038.stashY = y + 1f;
        Debug.Log("SCP Foundation: SCP-038 has spares of " + n + " kinds of object");
    }

    // ------------------------------------------------------------------ downloaded models

    /// <summary>
    /// Uses Models/SCP-&lt;id&gt;.fbx (or .obj) when it exists (a downloaded, credited model, already scaled to metres
    /// with its front on +z and its feet at 0). Returns its eye point, or null to fall back to primitives.
    /// </summary>
    static Transform ImportedModel(Scp s, Transform v, Transform rootT, out float top)
    {
        top = 0f;
        string path = Root + "/Models/SCP-" + s.id + ".fbx";
        if (!File.Exists(path)) path = Root + "/Models/SCP-" + s.id + ".obj";
        if (!File.Exists(path)) return null;
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi != null && !string.IsNullOrEmpty(s.fx) && !mi.isReadable)
        {
            mi.isReadable = true;                  // the particles are emitted from its mesh
            mi.SaveAndReimport();
        }
        if (mi != null && (mi.importAnimation || mi.animationType != ModelImporterAnimationType.None || mi.importCameras || mi.importLights))
        {
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = mi.importLights = false;
            mi.SaveAndReimport();
        }
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (src == null) return null;
        // parts tagged "base" in layout.json (a desk, a pedestal) stay, and the model stands on them;
        // a "screen" part stays too, where it is (SCP-1981's tape plays on it)
        float lift = 0f;
        if (s.model != null && s.model.Any(p => p.tag == "base" || p.tag == "screen"))
        {
            var saved = s.model;
            s.model = saved.Where(p => p.tag == "base").ToArray();
            lift = s.model.Length > 0 ? ModelTop(s) : 0f;
            s.model = saved.Where(p => p.tag == "base" || p.tag == "screen").ToArray();
            BuildModel(s, v, rootT);
            s.model = saved;
            var eyes = rootT.Find("Eyes");
            if (eyes != null) Object.DestroyImmediate(eyes.gameObject);
        }
        var go = Object.Instantiate(src, v, false);
        go.name = "Model";
        go.transform.localPosition = new Vector3(0, lift, 0);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var an in go.GetComponentsInChildren<Animator>()) Object.DestroyImmediate(an);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = r.sharedMaterials.Select(m => ModelMat(s.id, m)).ToArray();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
        // its size in the SCP's own space, from the meshes' corners
        var b = new Bounds(Vector3.up * 0.5f, Vector3.zero);
        bool any = false;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = rootT.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        top = Mathf.Max(0.5f, b.max.y);
        var face = Child(rootT, "Eyes");
        face.localPosition = new Vector3(0, Mathf.Max(0.4f, top - 0.15f), Mathf.Clamp(b.max.z - 0.1f, 0.1f, 1.5f));
        return face;
    }

    /// <summary>
    /// Fire or black smoke rising off an SCP's body. Emitted from its downloaded mesh when it has one
    /// (else from a body-sized box), in world space so it trails behind as it walks. Mobile particle
    /// shaders and a 64 px soft dot keep it cheap enough for Quest.
    /// </summary>
    static ParticleSystem BuildFx(Transform vis, string fx, float height)
    {
        bool fire = fx == "fire";
        var go = new GameObject(fire ? "Fire" : "Smoke");
        go.transform.SetParent(vis, false);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = fire ? 220 : 160;
        main.startLifetime = fire ? new ParticleSystem.MinMaxCurve(0.45f, 1.0f) : new ParticleSystem.MinMaxCurve(1.6f, 3.0f);
        main.startSpeed = fire ? new ParticleSystem.MinMaxCurve(0.1f, 0.4f) : new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
        main.startSize = fire ? new ParticleSystem.MinMaxCurve(0.12f, 0.38f) : new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.startColor = fire ? new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.5f, 0.1f))
                               : new ParticleSystem.MinMaxGradient(new Color(0.02f, 0.02f, 0.025f, 0.85f), new Color(0.08f, 0.08f, 0.09f, 0.7f));
        var em = ps.emission;
        em.rateOverTime = fire ? 140f : 45f;
        var shape = ps.shape;
        var mr = vis.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name != "Fire" && r.GetComponent<MeshFilter>() != null
                                                                              && r.GetComponent<MeshFilter>().sharedMesh != null && r.GetComponent<MeshFilter>().sharedMesh.isReadable);
        if (mr != null)
        {
            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
            shape.meshRenderer = mr;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.45f, height * 0.9f, 0.3f);
            shape.position = new Vector3(0, height * 0.5f, 0);
        }
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
        vel.y = fire ? new ParticleSystem.MinMaxCurve(0.9f, 1.6f) : new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        if (fire)
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.08f), 0.4f), new GradientColorKey(new Color(0.6f, 0.08f, 0.02f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
        else
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, fire ? new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f))
                                                         : new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 1.8f)));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        string mname = fire ? "FxFire" : "FxSmoke";
        if (!mats.TryGetValue(mname, out var m))
        {
            var sh = Shader.Find(fire ? "Mobile/Particles/Additive" : "Mobile/Particles/Alpha Blended")
                     ?? Shader.Find(fire ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended");
            m = MakeMat(mname, sh, Color.white);
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/ParticleSoft.png");
            mats[mname] = m;
        }
        pr.sharedMaterial = m;
        return ps;
    }

    static void SetObj(SerializedObject so, string n, Object v) { var p = so.FindProperty(n); if (p != null) p.objectReferenceValue = v; }
    static void SetInt(SerializedObject so, string n, int v) { var p = so.FindProperty(n); if (p != null) p.intValue = v; }
    static void SetBool(SerializedObject so, string n, bool v) { var p = so.FindProperty(n); if (p != null) p.boolValue = v; }

    /// <summary>
    /// A video player on the SCP (so its OnVideoEnd/OnVideoError reach SCPObject) that renders into a
    /// texture shown on the screen while the tape plays, with its sound coming from the TV.
    /// </summary>
    static void BuildVideo(SCPObject o, Transform t, Scp s)
    {
        string rtPath = Gen + "/SCP" + s.id + "_Video.renderTexture";
        var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
        if (rt == null) { rt = new RenderTexture(640, 480, 0); AssetDatabase.CreateAsset(rt, rtPath); }
        var vp = t.gameObject.AddComponent<VRC.SDK3.Video.Components.VRCUnityVideoPlayer>();
        var speaker = Child(t, "TV Speaker");
        speaker.position = o.screen.transform.position;
        var audio = Audio(speaker.gameObject, "", 1f, 15f);
        var so = new SerializedObject(vp);
        SetInt(so, "renderMode", 0);                       // render texture
        SetObj(so, "targetTexture", rt);
        SetBool(so, "autoPlay", false);
        SetBool(so, "loop", false);
        SetInt(so, "maximumResolution", 480);
        var srcs = so.FindProperty("targetAudioSources");
        if (srcs != null) { srcs.arraySize = 1; srcs.GetArrayElementAtIndex(0).objectReferenceValue = audio; }
        so.ApplyModifiedPropertiesWithoutUndo();
        var sh = Shader.Find("Unlit/Texture") ?? UnlitShader;
        var m = MakeMat("SCP" + s.id + "_Video", sh, Color.white);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", rt);
        o.video = vp;
        o.videoUrl = new VRC.SDKBase.VRCUrl(s.video);
        o.screenVideo = m;
    }

    /// <summary>Uses Models/Item-&lt;name&gt;.fbx for a pickup's look when it exists. Size is its bounding box.</summary>
    static bool ItemModel(Transform t, string name, out Vector3 size)
    {
        size = Vector3.zero;
        string path = Root + "/Models/Item-" + name + ".fbx";
        if (!File.Exists(path)) return false;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (src == null) return false;
        var go = Object.Instantiate(src, t, false);
        go.name = "Model";
        go.transform.localPosition = Vector3.zero;
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        foreach (var an in go.GetComponentsInChildren<Animator>()) Object.DestroyImmediate(an);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = r.sharedMaterials.Select(m => ModelMat("Item" + name, m)).ToArray();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        var b = new Bounds(Vector3.zero, Vector3.zero);
        bool any = false;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = t.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        size = any ? new Vector3(Mathf.Max(0.03f, b.size.x), Mathf.Max(0.03f, b.size.y), Mathf.Max(0.03f, b.size.z)) : new Vector3(0.1f, 0.1f, 0.1f);
        return true;
    }

    /// <summary>An imported material, redone with SCP/Model so it is lit like the rest of the facility.</summary>
    static Material ModelMat(string id, Material src)
    {
        if (src == null && !File.Exists(Root + "/Models/SCP-" + id + ".png")) return Mat("ModelGrey", C(0.5f, 0.5f, 0.5f));
        string name = "SCP" + id + "_" + new string((src != null ? src.name : "Tex").Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        if (mats.TryGetValue(name, out var cached)) return cached;
        var shader = Shader.Find("SCP/Model") ?? Shader.Find("Unlit/Texture");
        Texture tex = null;
        foreach (var prop in new[] { "_MainTex", "_BaseMap", "_BaseColorMap" })
            if (tex == null && src != null && src.HasProperty(prop)) tex = src.GetTexture(prop);
        if (tex == null) tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Models/SCP-" + id + ".png");   // an OBJ's texture
        var col = src == null ? Color.white : src.HasProperty("_Color") ? src.GetColor("_Color") : src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
        col.a = 1f;
        var m = MakeMat(name, shader, col);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        mats[name] = m;
        return m;
    }

    /// <summary>The highest point of a data-driven model.</summary>
    static float ModelTop(Scp s)
    {
        float top = 0.5f;
        if (s.model != null)
            foreach (var p in s.model)
                top = Mathf.Max(top, p.y + (p.s == "capsule" || p.s == "cylinder" ? p.sy : p.sy / 2f));
        return top;
    }

    /// <summary>Builds a model from the primitives listed in layout.json. Returns its eye point.</summary>
    static Transform BuildModel(Scp s, Transform v, Transform rootT)
    {
        if (s.model != null)
            foreach (var p in s.model)
            {
                var col = new Color(p.r, p.g, p.b);
                string key = ColorUtility.ToHtmlStringRGB(col);
                Material mat;
                if (p.m == 2)
                {
                    string name = "Ghost" + key;
                    if (!mats.TryGetValue(name, out mat))
                    {
                        var gs = Shader.Find("SCP/Glass");
                        mat = MakeMat(name, gs != null ? gs : UnlitShader, new Color(p.r, p.g, p.b, 0.16f));
                        mats[name] = mat;
                    }
                }
                else mat = p.m == 1 ? Unlit("Glow" + key, col) : Mat("Model" + key, col);
                var type = p.s == "sphere" ? PrimitiveType.Sphere : p.s == "capsule" ? PrimitiveType.Capsule
                         : p.s == "cylinder" ? PrimitiveType.Cylinder : PrimitiveType.Cube;
                var go = Prim(type, string.IsNullOrEmpty(p.tag) ? p.s : p.tag, v, new Vector3(p.x, p.y, p.z), new Vector3(p.sx, p.sy, p.sz), mat, false);
                go.transform.localRotation = Quaternion.Euler(p.rx, p.ry, p.rz);
            }
        var face = Child(rootT, "Eyes");
        face.localPosition = new Vector3(0, Mathf.Max(0.4f, ModelTop(s) - 0.15f), 0.2f);
        return face;
    }

    /// <summary>Builds an SCP's model out of primitives (+z = its front). Returns its face/eye point.</summary>
    static Transform BuildVisual(int kind, Transform v, Transform rootT)
    {
        Transform face = null;
        switch (kind)
        {
            case SCPEntity.K173:
            {
                var concrete = Mat("SCP173", C(0.62f, 0.6f, 0.54f), 0.15f, 0.12f);
                var paint = Unlit("SCP173Paint", C(0.55f, 0.2f, 0.12f));
                var paint2 = Unlit("SCP173Paint2", C(0.25f, 0.45f, 0.2f));
                Prim(PrimitiveType.Capsule, "Body", v, new Vector3(0, 1.0f, 0), new Vector3(0.62f, 0.85f, 0.48f), concrete, false);
                Prim(PrimitiveType.Sphere, "Head", v, new Vector3(0, 2.05f, 0.02f), new Vector3(0.46f, 0.5f, 0.44f), concrete, false);
                Prim(PrimitiveType.Capsule, "ArmL", v, new Vector3(-0.38f, 1.25f, 0), new Vector3(0.16f, 0.45f, 0.16f), concrete, false);
                Prim(PrimitiveType.Capsule, "ArmR", v, new Vector3(0.38f, 1.25f, 0), new Vector3(0.16f, 0.45f, 0.16f), concrete, false);
                Box("EyeL", v, new Vector3(-0.1f, 2.1f, 0.22f), new Vector3(0.09f, 0.06f, 0.02f), paint, false);
                Box("EyeR", v, new Vector3(0.1f, 2.1f, 0.22f), new Vector3(0.09f, 0.06f, 0.02f), paint, false);
                Box("Mouth", v, new Vector3(0, 1.95f, 0.22f), new Vector3(0.2f, 0.04f, 0.02f), paint, false);
                Box("Smear", v, new Vector3(0.1f, 1.2f, 0.25f), new Vector3(0.25f, 0.35f, 0.02f), paint2, false);
                face = Child(rootT, "Eyes"); face.localPosition = new Vector3(0, 2.05f, 0.2f);
                break;
            }
            case SCPEntity.K096:
            {
                var skin = Mat("SCP096", C(0.88f, 0.86f, 0.82f));
                var black = Unlit("Black", C(0.02f, 0.02f, 0.02f));
                Prim(PrimitiveType.Capsule, "Torso", v, new Vector3(0, 1.65f, 0), new Vector3(0.42f, 0.55f, 0.28f), skin, false);
                Prim(PrimitiveType.Capsule, "LegL", v, new Vector3(-0.12f, 0.6f, 0), new Vector3(0.13f, 0.62f, 0.13f), skin, false);
                Prim(PrimitiveType.Capsule, "LegR", v, new Vector3(0.12f, 0.6f, 0), new Vector3(0.13f, 0.62f, 0.13f), skin, false);
                Prim(PrimitiveType.Capsule, "ArmL", v, new Vector3(-0.32f, 1.2f, 0.05f), new Vector3(0.1f, 0.85f, 0.1f), skin, false);
                Prim(PrimitiveType.Capsule, "ArmR", v, new Vector3(0.32f, 1.2f, 0.05f), new Vector3(0.1f, 0.85f, 0.1f), skin, false);
                Prim(PrimitiveType.Sphere, "Head", v, new Vector3(0, 2.4f, 0.04f), new Vector3(0.3f, 0.4f, 0.3f), skin, false);
                Prim(PrimitiveType.Sphere, "EyeL", v, new Vector3(-0.07f, 2.48f, 0.17f), new Vector3(0.07f, 0.09f, 0.04f), black, false);
                Prim(PrimitiveType.Sphere, "EyeR", v, new Vector3(0.07f, 2.48f, 0.17f), new Vector3(0.07f, 0.09f, 0.04f), black, false);
                Box("Mouth", v, new Vector3(0, 2.3f, 0.17f), new Vector3(0.12f, 0.16f, 0.03f), black, false);
                face = Child(rootT, "Face"); face.localPosition = new Vector3(0, 2.4f, 0.2f);
                break;
            }
            case SCPEntity.K049:
            {
                var robe = Mat("SCP049Robe", C(0.08f, 0.08f, 0.09f));
                var mask = Mat("SCP049Mask", C(0.85f, 0.82f, 0.72f));
                var lens = Unlit("SCP049Lens", C(0.1f, 0.12f, 0.1f));
                Prim(PrimitiveType.Capsule, "Robe", v, new Vector3(0, 0.95f, 0), new Vector3(0.65f, 0.95f, 0.5f), robe, false);
                Prim(PrimitiveType.Sphere, "Hood", v, new Vector3(0, 1.85f, 0), new Vector3(0.38f, 0.4f, 0.38f), robe, false);
                Prim(PrimitiveType.Sphere, "Mask", v, new Vector3(0, 1.85f, 0.1f), new Vector3(0.3f, 0.3f, 0.25f), mask, false);
                var beak = Box("Beak", v, new Vector3(0, 1.76f, 0.33f), new Vector3(0.1f, 0.1f, 0.38f), mask, false);
                beak.transform.localRotation = Quaternion.Euler(25f, 0, 0);
                Prim(PrimitiveType.Sphere, "LensL", v, new Vector3(-0.07f, 1.9f, 0.22f), new Vector3(0.07f, 0.07f, 0.03f), lens, false);
                Prim(PrimitiveType.Sphere, "LensR", v, new Vector3(0.07f, 1.9f, 0.22f), new Vector3(0.07f, 0.07f, 0.03f), lens, false);
                Prim(PrimitiveType.Cylinder, "Brim", v, new Vector3(0, 2.07f, 0), new Vector3(0.6f, 0.01f, 0.6f), robe, false);
                Prim(PrimitiveType.Cylinder, "Crown", v, new Vector3(0, 2.2f, 0), new Vector3(0.3f, 0.13f, 0.3f), robe, false);
                Prim(PrimitiveType.Capsule, "ArmL", v, new Vector3(-0.35f, 1.15f, 0.1f), new Vector3(0.14f, 0.4f, 0.14f), robe, false);
                Prim(PrimitiveType.Capsule, "ArmR", v, new Vector3(0.35f, 1.15f, 0.1f), new Vector3(0.14f, 0.4f, 0.14f), robe, false);
                break;
            }
            case SCPEntity.K106:
            {
                var tar = Mat("SCP106", C(0.09f, 0.08f, 0.07f));
                var eye = Unlit("SCP106Eye", C(0.6f, 0.55f, 0.4f));
                Prim(PrimitiveType.Cylinder, "Corrosion", rootT, new Vector3(0, 0.012f, 0), new Vector3(1.6f, 0.01f, 1.6f), Unlit("SCP106Corrosion", C(0.03f, 0.025f, 0.02f)), false);
                Prim(PrimitiveType.Capsule, "Torso", v, new Vector3(0, 1.35f, 0), new Vector3(0.48f, 0.55f, 0.32f), tar, false);
                Prim(PrimitiveType.Capsule, "LegL", v, new Vector3(-0.13f, 0.45f, 0), new Vector3(0.16f, 0.48f, 0.16f), tar, false);
                Prim(PrimitiveType.Capsule, "LegR", v, new Vector3(0.13f, 0.45f, 0), new Vector3(0.16f, 0.48f, 0.16f), tar, false);
                Prim(PrimitiveType.Capsule, "ArmL", v, new Vector3(-0.34f, 1.25f, 0.12f), new Vector3(0.13f, 0.5f, 0.13f), tar, false);
                Prim(PrimitiveType.Capsule, "ArmR", v, new Vector3(0.34f, 1.25f, 0.12f), new Vector3(0.13f, 0.5f, 0.13f), tar, false);
                Prim(PrimitiveType.Sphere, "Head", v, new Vector3(0, 2.0f, 0.06f), new Vector3(0.3f, 0.34f, 0.3f), tar, false);
                Prim(PrimitiveType.Sphere, "EyeL", v, new Vector3(-0.07f, 2.05f, 0.19f), new Vector3(0.05f, 0.04f, 0.02f), eye, false);
                Prim(PrimitiveType.Sphere, "EyeR", v, new Vector3(0.07f, 2.05f, 0.19f), new Vector3(0.05f, 0.04f, 0.02f), eye, false);
                break;
            }
            case SCPEntity.K682:
            {
                var hide = Mat("SCP682", C(0.27f, 0.3f, 0.17f), 0.3f, 0.2f);
                var eye = Unlit("RedEye", C(1f, 0.2f, 0.05f));
                var tooth = Mat("Tooth", C(0.85f, 0.82f, 0.7f));
                Box("Body", v, new Vector3(0, 1.1f, 0), new Vector3(1.5f, 1.1f, 3.0f), hide, false);
                Box("Neck", v, new Vector3(0, 1.3f, 1.7f), new Vector3(0.9f, 0.8f, 0.8f), hide, false);
                Box("Head", v, new Vector3(0, 1.4f, 2.4f), new Vector3(1.0f, 0.7f, 1.0f), hide, false);
                Box("Jaw", v, new Vector3(0, 1.0f, 2.45f), new Vector3(0.9f, 0.25f, 1.0f), hide, false);
                for (int i = 0; i < 5; i++) Box("Tooth", v, new Vector3(-0.36f + 0.18f * i, 1.17f, 2.9f), new Vector3(0.06f, 0.14f, 0.06f), tooth, false);
                Prim(PrimitiveType.Sphere, "EyeL", v, new Vector3(-0.42f, 1.55f, 2.6f), Vector3.one * 0.12f, eye, false);
                Prim(PrimitiveType.Sphere, "EyeR", v, new Vector3(0.42f, 1.55f, 2.6f), Vector3.one * 0.12f, eye, false);
                for (int i = 0; i < 4; i++)
                    Box("Leg", v, new Vector3(i % 2 == 0 ? -0.75f : 0.75f, 0.35f, i < 2 ? 1.0f : -0.9f), new Vector3(0.35f, 0.75f, 0.4f), hide, false);
                for (int i = 0; i < 4; i++)
                    Box("Tail", v, new Vector3(0, 1.0f - 0.12f * i, -1.9f - 0.8f * i), new Vector3(0.8f - 0.17f * i, 0.6f - 0.12f * i, 0.9f), hide, false);
                break;
            }
            case SCPEntity.K939:
            {
                var flesh = Mat("SCP939", C(0.62f, 0.09f, 0.07f), 0.2f, 0.15f);
                var tooth = Mat("Tooth", C(0.85f, 0.82f, 0.7f));
                Box("Body", v, new Vector3(0, 1.05f, -0.1f), new Vector3(0.7f, 0.65f, 1.8f), flesh, false);
                Box("Head", v, new Vector3(0, 1.15f, 1.1f), new Vector3(0.55f, 0.45f, 0.7f), flesh, false);
                Box("Jaw", v, new Vector3(0, 0.85f, 1.15f), new Vector3(0.5f, 0.15f, 0.7f), flesh, false);
                for (int i = 0; i < 6; i++) Box("Tooth", v, new Vector3(-0.2f + 0.08f * i, 0.98f, 1.45f), new Vector3(0.04f, 0.12f, 0.04f), tooth, false);
                for (int i = 0; i < 4; i++)
                    Box("Leg", v, new Vector3(i % 2 == 0 ? -0.36f : 0.36f, 0.45f, i < 2 ? 0.55f : -0.7f), new Vector3(0.16f, 0.95f, 0.18f), flesh, false);
                Box("Tail", v, new Vector3(0, 1.0f, -1.35f), new Vector3(0.18f, 0.18f, 0.9f), flesh, false);
                break;
            }
            case SCPEntity.K999:
            {
                var goo = Unlit("SCP999", C(1f, 0.55f, 0.1f));
                var goo2 = Mat("SCP999Shade", C(0.95f, 0.45f, 0.05f));
                Prim(PrimitiveType.Sphere, "Blob", v, new Vector3(0, 0.38f, 0), new Vector3(1.1f, 0.76f, 1.1f), goo2, false);
                Prim(PrimitiveType.Sphere, "Top", v, new Vector3(0, 0.62f, 0), new Vector3(0.7f, 0.45f, 0.7f), goo, false);
                break;
            }
            case SCPEntity.K131:
            {
                var a = Mat("SCP131A", C(0.92f, 0.55f, 0.12f));
                var b = Mat("SCP131B", C(0.95f, 0.85f, 0.2f));
                var white = Unlit("EyeWhite", C(0.95f, 0.95f, 0.95f));
                var black = Unlit("Black", C(0.02f, 0.02f, 0.02f));
                for (int i = 0; i < 2; i++)
                {
                    float x = i == 0 ? -0.35f : 0.35f;
                    Prim(PrimitiveType.Capsule, "Pod", v, new Vector3(x, 0.38f, 0), new Vector3(0.36f, 0.3f, 0.36f), i == 0 ? a : b, false);
                    Prim(PrimitiveType.Sphere, "Eye", v, new Vector3(x, 0.45f, 0.15f), new Vector3(0.2f, 0.2f, 0.1f), white, false);
                    Prim(PrimitiveType.Sphere, "Pupil", v, new Vector3(x, 0.45f, 0.2f), new Vector3(0.09f, 0.09f, 0.04f), black, false);
                    Prim(PrimitiveType.Cylinder, "Wheel", v, new Vector3(x, 0.08f, 0), new Vector3(0.2f, 0.04f, 0.2f), Mat("Rubber", C(0.12f, 0.12f, 0.12f)), false)
                        .transform.localRotation = Quaternion.Euler(0, 0, 90f);
                }
                break;
            }
        }
        if (face == null) { face = Child(rootT, "Eyes"); face.localPosition = new Vector3(0, 1.8f, 0.2f); }
        return face;
    }

    // ------------------------------------------------------------------ props

    static Transform props;

    static void BuildProp(Prop p)
    {
        if (props == null) props = Child(root, "Props");
        var wood = Mat("Desk", C(0.45f, 0.33f, 0.22f));
        var desk2 = Mat("DeskBody", C(0.35f, 0.37f, 0.4f));
        var metal = Mat("Metal", C(0.45f, 0.47f, 0.5f));
        switch (p.type)
        {
            case "spawn": lobbySpawn = Place("Spawn", root, p.x, p.y, p.z, p.rot); return;
            case "respawn": medicalSpawn = Place("Medical Respawn", root, p.x, p.y, p.z, p.rot); return;
            case "classd_spawn": classDSpawns.Add(Place("Class-D Spawn", root, p.x, p.y, p.z, p.rot)); return;
            case "pd_arrive": pocketArrive = Place("Pocket Arrival", root, p.x, p.y, p.z, p.rot); return;
            case "pd_escape": pocketEscape = Place("Pocket Escape", root, p.x, p.y, p.z, p.rot); return;
            case "role_spawn":
            {
                int ri = Array.IndexOf(RoleOrder, p.item);
                if (ri > 0) roleSpawns[ri] = Place("Role Spawn " + p.item, root, p.x, p.y, p.z, p.rot);
                return;
            }
            case "mask_arrive": maskArrive = Place("SCP-1499 Arrival", root, p.x, p.y, p.z, p.rot); return;
            case "living_arrive": livingArrive = Place("SCP-002 Arrival", root, p.x, p.y, p.z, p.rot); return;
            case "cookout_arrive": cookoutArrive = Place("SCP-106-J Cookout Arrival", root, p.x, p.y, p.z, p.rot); return;
        }
        bool dynamic = p.type == "keycard" || p.type == "item" || p.type == "console" || p.type == "status" || p.type == "plaque" || p.type == "scpstatus" ||
                       p.type == "scp914" || p.type == "scp500" || p.type == "pd_exit" || p.type == "gun" || p.type == "ammo" ||
                       p.type == "mainlift" || p.type == "liftcall" || p.type == "liftfix" || p.type == "breaker" || p.type == "powerscreen" || p.type == "job";
        var t = Place(p.type, dynamic ? props : env, p.x, p.y, p.z, p.rot);
        switch (p.type)
        {
            case "desk":
            case "table":
                Box("Top", t, new Vector3(0, 0.73f, 0), new Vector3(p.w, 0.05f, p.d), p.type == "desk" ? wood : Mat("Table", C(0.6f, 0.6f, 0.62f)));
                Box("Body", t, new Vector3(0, 0.35f, 0), new Vector3(p.w - 0.1f, 0.7f, p.d - 0.1f), desk2);
                if (p.type == "desk")
                {
                    Box("Monitor", t, new Vector3(0, 1.0f, 0.15f), new Vector3(0.5f, 0.32f, 0.04f), Mat("Plastic", C(0.1f, 0.1f, 0.11f)), false);
                    Box("Screen", t, new Vector3(0, 1.0f, 0.128f), new Vector3(0.46f, 0.28f, 0.005f), Unlit("Screen", C(0.15f, 0.35f, 0.5f)), false);
                    if (p.text != "") Text("Label", t, new Vector3(0, 0.45f, -p.d / 2f - 0.01f), new Vector2(p.w, 0.3f), 1.2f, p.text);
                }
                break;
            case "chair":
                Box("Seat", t, new Vector3(0, 0.45f, 0), new Vector3(0.48f, 0.08f, 0.48f), Mat("Chair", C(0.15f, 0.15f, 0.17f)));
                Box("Back", t, new Vector3(0, 0.8f, -0.22f), new Vector3(0.48f, 0.6f, 0.06f), Mat("Chair", C(0.15f, 0.15f, 0.17f)), false);
                Prim(PrimitiveType.Cylinder, "Post", t, new Vector3(0, 0.22f, 0), new Vector3(0.06f, 0.22f, 0.06f), metal, false);
                break;
            case "cabinet":
                Box("Cabinet", t, new Vector3(0, 0.65f, 0), new Vector3(0.6f, 1.3f, 0.5f), Mat("Cabinet", C(0.5f, 0.52f, 0.5f), 0.33f, 0.3f));
                break;
            case "locker":
                Box("Locker", t, new Vector3(0, 0.95f, 0), new Vector3(0.6f, 1.9f, 0.5f), Mat("Locker", C(0.3f, 0.38f, 0.45f), 0.3f, 0.2f));
                break;
            case "shelf":
                Box("Shelf", t, new Vector3(0, 1.0f, 0), new Vector3(1.6f, 2.0f, 0.4f), Mat("Shelf", C(0.35f, 0.3f, 0.25f)));
                for (int row = 0; row < 4; row++)
                    Box("Files", t, new Vector3(0, 0.3f + 0.45f * row, -0.18f), new Vector3(1.4f, 0.3f, 0.06f),
                        Mat("Files" + row % 3, row % 3 == 0 ? C(0.6f, 0.15f, 0.1f) : row % 3 == 1 ? C(0.2f, 0.3f, 0.55f) : C(0.75f, 0.7f, 0.55f), 0.06f, 0.4f), false);
                break;
            case "bed":
                Box("Frame", t, new Vector3(0, 0.25f, 0), new Vector3(2.0f, 0.4f, 0.9f), metal);
                Box("Mattress", t, new Vector3(0, 0.5f, 0), new Vector3(1.9f, 0.14f, 0.85f), Mat("Mattress", C(0.8f, 0.8f, 0.75f)), false);
                Box("Pillow", t, new Vector3(0.75f, 0.62f, 0), new Vector3(0.35f, 0.1f, 0.6f), Mat("Pillow", C(0.95f, 0.95f, 0.95f)), false);
                break;
            case "bench":
                Box("Seat", t, new Vector3(0, 0.45f, 0), new Vector3(p.w, 0.08f, 0.42f), wood);
                Box("Legs", t, new Vector3(0, 0.21f, 0), new Vector3(p.w - 0.2f, 0.42f, 0.1f), metal, false);
                break;
            case "plant":
                Prim(PrimitiveType.Cylinder, "Pot", t, new Vector3(0, 0.25f, 0), new Vector3(0.5f, 0.25f, 0.5f), Mat("Pot", C(0.5f, 0.3f, 0.2f)), true);
                Prim(PrimitiveType.Sphere, "Leaves", t, new Vector3(0, 0.95f, 0), new Vector3(0.8f, 1.0f, 0.8f), Mat("Leaves", C(0.18f, 0.42f, 0.2f)), false);
                break;
            case "barrier":
            {
                // a concrete jersey-style block
                var conc = Mat("Barrier", C(0.62f, 0.62f, 0.6f), 0f);
                Box("Base", t, new Vector3(0, 0.2f, 0), new Vector3(p.w > 0f ? p.w : 1.2f, 0.4f, 0.8f), conc);
                Box("Top", t, new Vector3(0, 0.65f, 0), new Vector3(p.w > 0f ? p.w : 1.2f, 0.5f, 0.35f), conc);
                break;
            }
            case "pillar":
                Box("Pillar", t, new Vector3(0, p.h / 2f, 0), new Vector3(p.w, p.h, p.w), Mat("Pillar", C(0.16f, 0.16f, 0.18f), 0.5f, 0.2f));
                break;
            case "couch":
            {
                var fabric = Mat("Couch", C(0.32f, 0.22f, 0.18f));
                Box("Seat", t, new Vector3(0, 0.22f, 0), new Vector3(p.w, 0.44f, 0.85f), fabric);
                Box("Back", t, new Vector3(0, 0.62f, 0.34f), new Vector3(p.w, 0.5f, 0.18f), fabric, false);
                Box("ArmL", t, new Vector3(-p.w / 2f + 0.1f, 0.55f, 0), new Vector3(0.2f, 0.3f, 0.85f), fabric, false);
                Box("ArmR", t, new Vector3(p.w / 2f - 0.1f, 0.55f, 0), new Vector3(0.2f, 0.3f, 0.85f), fabric, false);
                break;
            }
            case "counter":
                Box("Counter", t, new Vector3(0, 0.5f, 0), new Vector3(p.w, 1.0f, 0.6f), Mat("CounterBody", C(0.4f, 0.36f, 0.32f), 0.5f, 0.2f));
                Box("Top", t, new Vector3(0, 1.03f, 0), new Vector3(p.w + 0.05f, 0.06f, 0.7f), Mat("CounterTop", C(0.7f, 0.7f, 0.72f)));
                break;
            case "mat":
                Box("Mat", t, new Vector3(0, 0.025f, 0), new Vector3(p.w, 0.05f, p.d), Mat("GymMat", C(0.15f, 0.3f, 0.6f), 0.5f, 0.3f), false);
                break;
            case "stairs":
            {
                // steps for looks; one smooth invisible ramp to walk on
                var stepMat = Mat("Steps", C(0.42f, 0.42f, 0.44f), 0f);
                int n = Mathf.Max(2, Mathf.CeilToInt(p.h / 0.22f));
                for (int i = 0; i < n; i++)
                {
                    float top = p.h * (i + 1) / n;
                    Box("Step", t, new Vector3(0, top / 2f, p.d * (i + 0.5f) / n), new Vector3(p.w, top, p.d / n), stepMat, false);
                }
                float len = Mathf.Sqrt(p.d * p.d + p.h * p.h), ang = Mathf.Atan2(p.h, p.d) * Mathf.Rad2Deg;
                var ramp = Box("Ramp", t, new Vector3(0, p.h / 2f - 0.06f, p.d / 2f), new Vector3(p.w, 0.1f, len), stepMat);
                ramp.transform.localRotation = Quaternion.Euler(-ang, 0, 0);
                Object.DestroyImmediate(ramp.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(ramp.GetComponent<MeshFilter>());
                break;
            }
            case "platform":
                Box("Platform", t, new Vector3(0, -0.1f, 0), new Vector3(p.w, 0.2f, p.d), Mat("Steps", C(0.42f, 0.42f, 0.44f), 0f));
                break;
            case "railing":
            {
                // runs along local x; rises by h towards +x (h = 0: level)
                // old brass handrails on dark iron posts, after the reference cell block
                var rail = Mat("Railing", C(0.62f, 0.48f, 0.2f));
                var post = Mat("Ironwork", C(0.16f, 0.16f, 0.17f), 0f);
                float len = Mathf.Sqrt(p.w * p.w + p.h * p.h), ang = Mathf.Atan2(p.h, p.w) * Mathf.Rad2Deg;
                var top = Box("Rail", t, new Vector3(0, p.h / 2f + 1.0f, 0), new Vector3(len, 0.05f, 0.05f), rail, false);
                top.transform.localRotation = Quaternion.Euler(0, 0, ang);
                var midRail = Box("MidRail", t, new Vector3(0, p.h / 2f + 0.5f, 0), new Vector3(len, 0.035f, 0.035f), rail, false);
                midRail.transform.localRotation = Quaternion.Euler(0, 0, ang);
                int np = Mathf.Max(1, Mathf.RoundToInt(p.w / 1.2f));
                for (int i = 0; i <= np; i++)
                {
                    float x = -p.w / 2f + p.w * i / np;
                    float y = p.h * (x / p.w + 0.5f);
                    Box("Post", t, new Vector3(x, y + 0.5f, 0), new Vector3(0.045f, 1.0f, 0.045f), post, false);
                }
                var panel = Box("Panel", t, new Vector3(0, p.h / 2f + 0.5f, 0), new Vector3(len, 1.0f, 0.04f), glassMat);
                panel.transform.localRotation = Quaternion.Euler(0, 0, ang);
                panel.layer = LayerEnvironment;
                Object.DestroyImmediate(panel.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(panel.GetComponent<MeshFilter>());
                break;
            }
            case "server":
            {
                // a server rack with rows of blinking lights on the front (-z)
                Box("Rack", t, new Vector3(0, 1.0f, 0), new Vector3(0.7f, 2.0f, 1.0f), Mat("Rack", C(0.12f, 0.12f, 0.14f), 0.1f, 0.35f));
                for (int i = 0; i < 8; i++)
                    Box("Led", t, new Vector3(-0.2f + 0.13f * (i % 4), 0.4f + 0.2f * i, -0.505f), new Vector3(0.04f, 0.02f, 0.01f),
                        Unlit(i % 3 == 0 ? "LedAmber" : "LedGreen", i % 3 == 0 ? C(1f, 0.6f, 0.1f) : C(0.2f, 1f, 0.3f)), false);
                break;
            }
            case "warhead":
            {
                // the Alpha Warhead: a big dark silo-mounted shell with yellow-black hazard bands (decoration)
                var shell = Mat("Warhead", C(0.25f, 0.27f, 0.25f));
                var hazard = Mat("Hazard", C(0.9f, 0.75f, 0.05f), 0.25f, 0.9f);
                Prim(PrimitiveType.Cylinder, "Shell", t, new Vector3(0, 2.2f, 0), new Vector3(1.6f, 1.8f, 1.6f), shell, true);
                Prim(PrimitiveType.Sphere, "Nose", t, new Vector3(0, 4.0f, 0), new Vector3(1.6f, 1.6f, 1.6f), shell, false);
                Prim(PrimitiveType.Cylinder, "Band", t, new Vector3(0, 1.0f, 0), new Vector3(1.65f, 0.15f, 1.65f), hazard, false);
                Prim(PrimitiveType.Cylinder, "Band", t, new Vector3(0, 3.3f, 0), new Vector3(1.65f, 0.15f, 1.65f), hazard, false);
                Prim(PrimitiveType.Cylinder, "Base", t, new Vector3(0, 0.2f, 0), new Vector3(2.6f, 0.2f, 2.6f), Mat("Steps", C(0.42f, 0.42f, 0.44f), 0f), true);
                break;
            }
            case "gate":
            {
                // a closed blast gate set into a wall (decoration; local x along the wall)
                var steel = Mat("GateSteel", C(0.4f, 0.41f, 0.43f), 0.5f, 0.3f);
                var hazard = Mat("Hazard", C(0.9f, 0.75f, 0.05f), 0.25f, 0.9f);
                Box("Gate", t, new Vector3(0, p.h / 2f, 0), new Vector3(p.w, p.h, 0.5f), steel);
                Box("Seam", t, new Vector3(0, p.h / 2f, 0), new Vector3(0.05f, p.h, 0.52f), Mat("Plastic", C(0.1f, 0.1f, 0.11f)), false);
                Box("Hazard", t, new Vector3(0, 0.25f, 0), new Vector3(p.w, 0.5f, 0.54f), hazard, false);
                if (p.text != "") Text("Label", t, new Vector3(0, p.h + 0.35f, -0.3f), new Vector2(p.w, 0.5f), 4f, p.text);
                break;
            }
            case "target":
                Box("Post", t, new Vector3(0, 0.6f, 0.05f), new Vector3(0.08f, 1.2f, 0.08f), Mat("Metal", C(0.45f, 0.47f, 0.5f)), false);
                Box("Board", t, new Vector3(0, 1.4f, 0), new Vector3(0.6f, 0.9f, 0.03f), Mat("Target", C(0.9f, 0.88f, 0.8f), 0.15f, 0.6f));
                Prim(PrimitiveType.Cylinder, "Bull", t, new Vector3(0, 1.45f, -0.02f), new Vector3(0.2f, 0.005f, 0.2f), Mat("Bull", C(0.8f, 0.1f, 0.1f)), false)
                    .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                break;
            case "crate":
                // a green or blue-grey transit case (alternating by position), as in the reference footage
                Case(t, new Vector3(0, 0, 0), new Vector3(1.0f, 0.9f, 1.0f), ((int)Mathf.Abs(p.x * 3f + p.z * 7f)) % 2 == 0, true);
                break;
            case "generator":
                Box("Generator", t, new Vector3(0, 0.9f, 0), new Vector3(1.2f, 1.8f, 2.2f), Mat("Generator", C(0.55f, 0.48f, 0.15f), 0.4f, 0.25f));
                Box("Light", t, new Vector3(0.61f, 1.5f, 0), new Vector3(0.02f, 0.1f, 0.3f), Unlit("LightOpen", C(0.15f, 0.9f, 0.2f)), false);
                break;
            case "sign":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                if (p.h <= 0.6f && !p.text.Contains("\n") && p.w > p.h * 1.5f)
                {
                    // a name plaque as in the reference footage: dark grey with rounded ends and a lighter rim, grey lettering
                    var body = Mat("PlaqueDark", C(0.2f, 0.2f, 0.21f), 0f);
                    float ph = Mathf.Min(p.h, 0.42f), pw = p.w;
                    Box("Rim", t, new Vector3(0, 0, 0.022f), new Vector3(pw - ph + 0.05f, ph + 0.05f, 0.012f), Mat("PlaqueRim", C(0.34f, 0.34f, 0.35f), 0f), false);
                    Box("Plate", t, new Vector3(0, 0, 0f), new Vector3(pw - ph, ph, 0.035f), body, false);
                    for (int e = -1; e <= 1; e += 2)
                    {
                        var cap = Prim(PrimitiveType.Cylinder, "Cap", t, new Vector3(e * (pw - ph) / 2f, 0, 0f), new Vector3(ph, 0.0175f, ph), body, false);
                        cap.transform.localRotation = Quaternion.Euler(90f, 0, 0);
                    }
                    var st = Text("Text", t, new Vector3(0, 0, -0.022f), new Vector2(pw - ph * 0.6f, ph * 0.7f), 3f, p.text.ToUpperInvariant().Replace("<SIZE=", "<size=").Replace("<B>", "<b>").Replace("</B>", "</b>").Replace("</SIZE>", "</size>"));
                    st.color = new Color(0.72f, 0.72f, 0.7f);
                }
                else
                {
                    Box("Plate", t, new Vector3(0, 0, 0.01f), new Vector3(p.w, p.h, 0.02f), Mat("SignPlate", C(0.1f, 0.11f, 0.13f)), false);
                    Text("Text", t, new Vector3(0, 0, -0.005f), new Vector2(p.w * 0.95f, p.h * 0.85f), 3f, p.text);
                }
                break;
            }
            case "scpstatus":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                Box("Screen", t, new Vector3(0, 0, 0.01f), new Vector3(p.w, p.h, 0.03f), Unlit("StatusScreen", C(0.03f, 0.05f, 0.07f)), false);
                var tx = Text("Status", t, new Vector3(0, 0, -0.01f), new Vector2(p.w * 0.92f, p.h * 0.85f), 1.2f, "SCP-" + p.scp);
                RegisterLabel(p.scp, tx);
                break;
            }
            case "status":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                Box("Screen", t, new Vector3(0, 0, 0.01f), new Vector3(p.w, p.h, 0.03f), Unlit("StatusScreen", C(0.03f, 0.05f, 0.07f)), false);
                var tx = Text("Status", t, new Vector3(0, 0, -0.01f), new Vector2(p.w * 0.92f, p.h * 0.9f), 2.0f, "SITE STATUS");
                tx.alignment = TextAlignmentOptions.TopLeft;
                boards.Add(tx);
                break;
            }
            case "map":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/FacilityMap.png");
                float aspect = tex != null ? (float)tex.width / tex.height : 0.66f;
                float mh = p.h - 0.4f, mw = Mathf.Min(p.w, mh * aspect);
                mh = mw / aspect;
                Box("Frame", t, new Vector3(0, 0, 0.015f), new Vector3(mw + 0.1f, mh + 0.5f, 0.03f), Mat("SignPlate", C(0.1f, 0.11f, 0.13f)), false);
                Prim(PrimitiveType.Quad, "Map", t, new Vector3(0, -0.15f, -0.005f), new Vector3(mw, mh, 1), Unlit("FacilityMap", Color.white, tex), false);
                Text("Title", t, new Vector3(0, mh / 2f + 0.05f, -0.01f), new Vector2(mw, 0.25f), 2f, "<b>SITE MAP</b>");
                break;
            }
            case "credits":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                Box("Plate", t, new Vector3(0, 0, 0.01f), new Vector3(p.w, p.h, 0.02f), Mat("SignPlate", C(0.1f, 0.11f, 0.13f)), false);
                var tx = Text("Credits", t, new Vector3(0, 0, -0.01f), new Vector2(p.w * 0.94f, p.h * 0.9f), 1.2f, CreditsText());
                tx.alignment = TextAlignmentOptions.TopLeft;
                break;
            }
            case "plaque":
            {
                t.position = new Vector3(p.x, p.y, p.z);
                var s = L.scps.First(x => x.id == p.scp);
                Box("Plate", t, new Vector3(0, 0, 0.01f), new Vector3(p.w, p.h, 0.02f), Mat("Plaque", C(0.9f, 0.9f, 0.87f)), false);
                Box("Header", t, new Vector3(0, p.h / 2f - 0.15f, -0.001f), new Vector3(p.w, 0.3f, 0.005f), Unlit("Class" + s.cls, ClassColor(s.cls)), false);
                var head = Text("Title", t, new Vector3(0, p.h / 2f - 0.15f, -0.01f), new Vector2(p.w * 0.9f, 0.26f), 1.5f, "<b>SCP-" + s.id + "</b>  " + s.cls.ToUpper());
                var body = Text("Body", t, new Vector3(0, -0.12f, -0.01f), new Vector2(p.w * 0.9f, p.h - 0.5f), 0.9f,
                    "<b>" + s.title + "</b>\n" + s.desc + "\n\n<b>Procedure:</b> " + s.proc);
                body.color = new Color(0.1f, 0.1f, 0.1f);
                body.alignment = TextAlignmentOptions.TopLeft;
                break;
            }
            case "console": BuildConsole(t, p); break;
            case "keypad": BuildKeypad(t, p); break;
            case "lift": BuildLift(t, p); break;
            case "liftfix": BuildFixPanel(t, p, "RepairLift" + p.level, "Repair the lift", false); break;
            case "breaker": BuildFixPanel(t, p, "RestartGen" + p.level, "Restart the generator", true); break;
            case "powerscreen": BuildPowerScreen(t, p); break;
            case "job": BuildJob(t, p); break;
            case "mainlift": BuildMainLift(t, p); break;
            case "liftcall": BuildLiftCall(t, p); break;
            case "tree": BuildTree(t, p); break;
            case "paint":
                // big lettering painted straight onto the wall
                t.position = new Vector3(p.x, p.y, p.z);
                Text("Paint", t, new Vector3(0, 0, -0.004f), new Vector2(p.w, p.h), 8f, "<color=#8a6c44c8>" + p.text + "</color>");    // faded stencil paint
                break;
            case "windowwall": BuildWindowWall(t, p.w, p.h, C(0.74f, 0.77f, 0.8f)); break;
            case "keycard": BuildKeycard(t, p); break;
            case "item": BuildItem(t, p.item, p.y, p); break;
            case "gun": BuildGun(t, p.item, p.y); break;
            case "ammo": BuildAmmo(t); break;
            case "figure":      // SCP-1499-1: tall, thin, black figures
            {
                var black = Mat("Figure1499", C(0.02f, 0.02f, 0.03f));
                float h = p.h > 0f ? p.h : 2.6f;
                Prim(PrimitiveType.Capsule, "Body", t, new Vector3(0, h * 0.42f, 0), new Vector3(0.45f, h * 0.42f, 0.35f), black, true);
                Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, h * 0.9f, 0), new Vector3(0.32f, 0.38f, 0.32f), black, false);
                Prim(PrimitiveType.Capsule, "ArmL", t, new Vector3(-0.32f, h * 0.55f, 0), new Vector3(0.1f, h * 0.28f, 0.1f), black, false);
                Prim(PrimitiveType.Capsule, "ArmR", t, new Vector3(0.32f, h * 0.55f, 0), new Vector3(0.1f, h * 0.28f, 0.1f), black, false);
                break;
            }
            case "monolith":    // SCP-1499-1's huge black buildings
                Box("Monolith", t, new Vector3(0, p.h / 2f, 0), new Vector3(p.w, p.h, p.d), Mat("Monolith", C(0.03f, 0.03f, 0.04f)));
                break;
            case "scp914": Build914(t, p); break;
            case "scp500": Build500(t); break;
            case "acidvat":
            {
                var wall = Mat("VatWall", C(0.35f, 0.37f, 0.35f), 1f, 0.3f);
                float w = p.w, d = p.d, hh = 0.7f;
                Box("WallS", t, new Vector3(0, hh / 2f, -d / 2f), new Vector3(w, hh, 0.3f), wall);
                Box("WallN", t, new Vector3(0, hh / 2f, d / 2f), new Vector3(w, hh, 0.3f), wall);
                Box("WallW", t, new Vector3(-w / 2f, hh / 2f, 0), new Vector3(0.3f, hh, d), wall);
                Box("WallE", t, new Vector3(w / 2f, hh / 2f, 0), new Vector3(0.3f, hh, d), wall);
                Box("Acid", t, new Vector3(0, 0.45f, 0), new Vector3(w - 0.3f, 0.02f, d - 0.3f), Unlit("Acid", C(0.35f, 0.75f, 0.15f)), false);
                break;
            }
            case "tether":
                t.position = new Vector3(p.x, p.y, p.z);
                BuildTether(t, p);
                break;
            case "pd_exit":
            {
                var frame = Mat("PDFrame", C(0.16f, 0.12f, 0.09f));
                Box("PostL", t, new Vector3(-0.8f, 1.3f, 0), new Vector3(0.3f, 2.6f, 0.3f), frame);
                Box("PostR", t, new Vector3(0.8f, 1.3f, 0), new Vector3(0.3f, 2.6f, 0.3f), frame);
                Box("Top", t, new Vector3(0, 2.7f, 0), new Vector3(1.9f, 0.3f, 0.3f), frame);
                Box("Void", t, new Vector3(0, 1.3f, 0.05f), new Vector3(1.3f, 2.5f, 0.02f), Unlit("PDVoid", C(0.01f, 0.01f, 0.01f)), false);
                var trig = t.gameObject.AddComponent<BoxCollider>();
                trig.isTrigger = true;
                trig.size = new Vector3(1.3f, 2.4f, 0.6f);
                trig.center = new Vector3(0, 1.2f, 0);
                var ex = Add<SCPPocketExit>(t.gameObject);
                ex.index = pdExitIndex++;
                pocketExits.Add(ex);
                InteractText(ex, "Step through");
                break;
            }
            default:
                Debug.LogWarning("SCP Foundation: unknown prop type " + p.type);
                break;
        }
    }

    static int pdExitIndex;
    static readonly List<SCPPocketExit> pocketExits = new List<SCPPocketExit>();
    static readonly List<SCPTether> tethers = new List<SCPTether>();

    /// <summary>A safety tether anchor on the wall: a steel plate, an eye bolt and a coiled line with a harness clip.</summary>
    static void BuildTether(Transform t, Prop p)
    {
        var steel = Mat("TetherSteel", C(0.55f, 0.57f, 0.6f), 0.4f, 0.4f);
        var yellow = Mat("TetherLine", C(0.95f, 0.75f, 0.1f));
        Box("Plate", t, new Vector3(0, 0, 0.02f), new Vector3(0.3f, 0.4f, 0.04f), steel, false);
        Prim(PrimitiveType.Cylinder, "Eye", t, new Vector3(0, 0.08f, -0.04f), new Vector3(0.1f, 0.015f, 0.1f), steel, false).transform.localRotation = Quaternion.Euler(90f, 0, 0);
        for (int k = 0; k < 3; k++)
            Prim(PrimitiveType.Cylinder, "Coil", t, new Vector3(0, -0.12f - 0.03f * k, -0.07f), new Vector3(0.22f - 0.02f * k, 0.012f, 0.22f - 0.02f * k), yellow, false)
                .transform.localRotation = Quaternion.Euler(90f, 0, 0);
        Box("Clip", t, new Vector3(0.12f, -0.2f, -0.08f), new Vector3(0.04f, 0.1f, 0.03f), steel, false);
        Text("Label", t, new Vector3(0, 0.3f, -0.01f), new Vector2(0.5f, 0.1f), 0.7f, "SAFETY TETHER");
        var col = t.gameObject.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.center = new Vector3(0, -0.05f, -0.05f);
        col.size = new Vector3(0.45f, 0.6f, 0.2f);
        var te = Add<SCPTether>(t.gameObject);
        InteractText(te, "Clip in / unclip (safety tether)", 2.5f);
        tethers.Add(te);
    }

    static Color ClassColor(string cls) => cls == "Apollyon" ? C(0.25f, 0.02f, 0.02f) : cls == "Thaumiel" ? C(0.35f, 0.15f, 0.55f) :
                                           cls == "Keter" ? C(0.7f, 0.08f, 0.06f) : cls == "Euclid" ? C(0.85f, 0.6f, 0.05f) : C(0.15f, 0.55f, 0.2f);

    static void BuildConsole(Transform t, Prop p)
    {
        var buttons = p.buttons ?? new Btn[0];
        bool scpScreen = p.scp != "";
        float panelW = p.w > 0f ? p.w : 1.6f, rowH = 0.2f;
        int cols = Mathf.Max(2, Mathf.FloorToInt((panelW - 0.1f) / 0.75f));
        int rows = (buttons.Length + cols - 1) / cols;
        float screenH = scpScreen ? 0.55f : 0f;
        float panelH = 0.35f + screenH + rows * rowH + 0.1f;
        var bodyMat = Mat("Console", C(0.2f, 0.22f, 0.25f), 0.25f, 0.2f);
        Box("Base", t, new Vector3(0, 0.45f, 0.1f), new Vector3(panelW, 0.9f, 0.5f), bodyMat);
        Box("Panel", t, new Vector3(0, 0.9f + panelH / 2f, 0.3f), new Vector3(panelW, panelH, 0.08f), bodyMat);
        float top = 0.9f + panelH;
        Text("Title", t, new Vector3(0, top - 0.17f, 0.25f), new Vector2(panelW - 0.1f, 0.25f), 1.4f, "<b>" + p.text + "</b>");
        float y = top - 0.35f;
        if (scpScreen)
        {
            Box("Screen", t, new Vector3(0, y - screenH / 2f, 0.255f), new Vector3(panelW - 0.1f, screenH - 0.05f, 0.01f), Unlit("StatusScreen", C(0.03f, 0.05f, 0.07f)), false);
            var st = Text("Status", t, new Vector3(0, y - screenH / 2f, 0.245f), new Vector2(panelW - 0.2f, screenH - 0.1f), 1.2f, "SCP-" + p.scp);
            RegisterLabel(p.scp, st);
            y -= screenH;
        }
        var btnMat = Mat("Button", C(0.15f, 0.35f, 0.6f));
        var redMat = Mat("ButtonRed", C(0.65f, 0.12f, 0.1f));
        for (int i = 0; i < buttons.Length; i++)
        {
            var b = buttons[i];
            int row = i / cols, colIdx = i % cols;
            bool alone = cols == 2 && i == buttons.Length - 1 && buttons.Length % 2 == 1;
            float cell = (panelW - 0.1f) / cols;
            float x = alone ? 0f : -panelW / 2f + 0.05f + cell * (colIdx + 0.5f);
            float w = alone ? panelW - 0.1f : cell - 0.04f;
            var go = new GameObject("Button " + b.label);
            go.transform.SetParent(t, false);
            go.transform.localPosition = new Vector3(x, y - rowH * row - rowH / 2f, 0.23f);
            go.AddComponent<BoxCollider>().size = new Vector3(w, rowH - 0.03f, 0.06f);
            bool red = b.evt.Contains("Breach") || b.evt == "ToggleLockdown";
            Box("Visual", go.transform, Vector3.zero, new Vector3(w, rowH - 0.03f, 0.05f), red ? redMat : btnMat, false);
            Text("Label", go.transform, new Vector3(0, 0, -0.03f), new Vector2(w * 0.95f, rowH * 0.8f), 0.9f, b.label);
            var sb = Add<SCPButton>(go);
            sb.eventName = b.evt;
            sb.click = Audio(go, "click", 0.5f, 6f);
            pendingButtons.Add((sb, b.target));
            InteractText(sb, b.label);
        }
    }

    static void RegisterLabel(string scp, TextMeshPro t)
    {
        if (!scpLabels.TryGetValue(scp, out var list)) scpLabels[scp] = list = new List<TextMeshPro>();
        list.Add(t);
    }

    /// <param name="physical">false: no gravity and no collisions (a trigger collider, kinematic body). It can
    /// still be grabbed, and stays exactly where it's let go: it never falls, bounces, gets knocked about
    /// or bumps into players.</param>
    static GameObject MakePickup(Transform t, Vector3 colliderSize, Vector3 colliderCenter, string text, bool physical = true)
    {
        var go = t.gameObject;
        go.layer = LayerPickup;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = colliderSize;
        bc.center = colliderCenter;
        bc.isTrigger = !physical;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.3f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        if (physical) rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        else { rb.isKinematic = true; rb.useGravity = false; }
        var pk = go.AddComponent<VRCPickup>();
        pk.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        pk.InteractionText = text;
        pk.UseText = "Use";
        go.AddComponent<VRCObjectSync>();
        foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = LayerPickup;
        return go;
    }

    static readonly Color[] CardColors =
    {
        C(0.3f, 0.3f, 0.3f), C(0.3f, 0.48f, 0.7f), C(0.75f, 0.58f, 0.05f), C(0.82f, 0.4f, 0.05f), C(0.7f, 0.1f, 0.08f), C(0.06f, 0.06f, 0.07f),
    };

    static void BuildKeycard(Transform t, Prop p)
    {
        t.position = new Vector3(p.x, p.y + 0.01f, p.z);
        t.rotation = Quaternion.Euler(0, p.rot + UnityEngine.Random.Range(-15f, 15f), 0);
        var body = Box("Card", t, Vector3.zero, new Vector3(0.12f, 0.006f, 0.08f), Mat("Card" + Mathf.Clamp(p.level, 0, 5), CardColors[Mathf.Clamp(p.level, 0, 5)]), false);
        var stripe = Box("Stripe", t, new Vector3(0, 0.0035f, 0.022f), new Vector3(0.12f, 0.002f, 0.015f), Mat("CardStripe", C(0.9f, 0.9f, 0.9f)), false);
        var top = Text("LabelTop", t, new Vector3(0, 0.0045f, -0.012f), new Vector2(0.11f, 0.04f), 0.5f, "LEVEL " + p.level);
        top.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var bottom = Text("LabelBottom", t, new Vector3(0, -0.0045f, -0.012f), new Vector2(0.11f, 0.04f), 0.5f, "LEVEL " + p.level);
        bottom.transform.localRotation = Quaternion.Euler(-90f, 180f, 0);
        MakePickup(t, new Vector3(0.14f, 0.03f, 0.1f), Vector3.zero, "Keycard", physical: false);   // keycards are non-physical
        var k = Add<SCPKeycard>(t.gameObject);
        k.homeLevel = p.level;
        k.level = p.level;
        k.body = body.GetComponent<Renderer>();
        k.levelMaterials = Enumerable.Range(0, 6).Select(i => Mat("Card" + i, CardColors[i])).ToArray();
        k.labels = new[] { top, bottom };
        cards.Add(k);
    }

    static Color Hex(string hex, Color fallback) => !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;

    static SCPItem BuildItem(Transform t, string type, float y, Prop p = null)
    {
        t.position = new Vector3(t.position.x, y + 0.02f, t.position.z);
        SCPItem it;
        switch (type)
        {
            case "stungun":
            {
                var body = Mat("StunGun", C(0.18f, 0.18f, 0.2f));
                var accent = Mat("StunAccent", C(0.95f, 0.75f, 0.1f));
                Box("Body", t, new Vector3(0, 0.03f, 0), new Vector3(0.05f, 0.06f, 0.22f), body, false);
                Box("Grip", t, new Vector3(0, -0.04f, -0.07f), new Vector3(0.04f, 0.1f, 0.05f), body, false).transform.localRotation = Quaternion.Euler(-15f, 0, 0);
                Box("Stripe", t, new Vector3(0, 0.061f, 0), new Vector3(0.051f, 0.005f, 0.16f), accent, false);
                Prim(PrimitiveType.Cylinder, "Barrel", t, new Vector3(0, 0.03f, 0.14f), new Vector3(0.03f, 0.03f, 0.03f), accent, false)
                    .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                MakePickup(t, new Vector3(0.06f, 0.16f, 0.26f), new Vector3(0, 0, 0.01f), "Stun gun");
                GunHold(t, new Vector3(0, -0.03f, -0.07f));
                it = Add<SCPItem>(t.gameObject);
                var muzzle = Child(t, "Muzzle");
                muzzle.localPosition = new Vector3(0, 0.03f, 0.17f);
                it.muzzle = muzzle;
                var beamGo = new GameObject("Beam");
                beamGo.transform.SetParent(t, false);
                var lr = beamGo.AddComponent<LineRenderer>();
                lr.sharedMaterial = Unlit("Beam", C(0.4f, 0.9f, 1f));
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = lr.endWidth = 0.025f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                it.beam = lr;
                it.sound = Audio(t.gameObject, "zap", 0.6f, 15f);
                break;
            }
            case "extinguisher":
            {
                var red = Mat("Extinguisher", C(0.75f, 0.08f, 0.06f));
                var black = Mat("Plastic", C(0.1f, 0.1f, 0.11f));
                Prim(PrimitiveType.Cylinder, "Tank", t, new Vector3(0, 0.2f, 0), new Vector3(0.12f, 0.2f, 0.12f), red, false);
                Box("Head", t, new Vector3(0, 0.43f, 0.02f), new Vector3(0.04f, 0.06f, 0.08f), black, false);
                Box("Nozzle", t, new Vector3(0, 0.44f, 0.09f), new Vector3(0.025f, 0.025f, 0.1f), black, false);
                Text("Label", t, new Vector3(0, 0.2f, 0.061f), new Vector2(0.1f, 0.06f), 0.4f, "FIRE").transform.localRotation = Quaternion.Euler(0, 180f, 0);
                MakePickup(t, new Vector3(0.13f, 0.48f, 0.13f), new Vector3(0, 0.24f, 0.01f), "Fire extinguisher (SCP-457)");
                GunHold(t, new Vector3(0, 0.43f, 0.0f));      // carried by the handle, tank hanging below, nozzle forward
                it = Add<SCPItem>(t.gameObject);
                var muzzle = Child(t, "Muzzle");
                muzzle.localPosition = new Vector3(0, 0.44f, 0.15f);
                it.muzzle = muzzle;
                var beamGo = new GameObject("Spray");
                beamGo.transform.SetParent(t, false);
                var lr = beamGo.AddComponent<LineRenderer>();
                lr.sharedMaterial = Unlit("Spray", C(0.92f, 0.95f, 0.97f));
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.04f;
                lr.endWidth = 0.35f;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                it.beam = lr;
                it.sound = Audio(t.gameObject, "spray", 0.6f, 15f);
                break;
            }
            case "food":
            {
                var col = Hex(p?.color, C(0.8f, 0.6f, 0.3f));
                string shape = p?.shape ?? "";
                var m = Mat("Food" + ColorUtility.ToHtmlStringRGB(col), col);
                Vector3 size;
                if (!string.IsNullOrEmpty(shape) && ItemModel(t, shape, out size)) { }
                else if (shape == "apple")
                {
                    Prim(PrimitiveType.Sphere, "Apple", t, new Vector3(0, 0.04f, 0), new Vector3(0.085f, 0.078f, 0.085f), m, false);
                    Prim(PrimitiveType.Cylinder, "Stem", t, new Vector3(0, 0.085f, 0), new Vector3(0.006f, 0.012f, 0.006f), Mat("Wood", C(0.3f, 0.2f, 0.12f)), false);
                    Box("Leaf", t, new Vector3(0.012f, 0.09f, 0), new Vector3(0.025f, 0.002f, 0.012f), Mat("Leaf038", C(0.25f, 0.5f, 0.18f)), false);
                    size = new Vector3(0.09f, 0.09f, 0.09f);
                }
                else if (shape == "cup")
                {
                    Prim(PrimitiveType.Cylinder, "Cup", t, new Vector3(0, 0.06f, 0), new Vector3(0.08f, 0.06f, 0.08f), Mat("Paper", C(0.95f, 0.95f, 0.92f)), false);
                    Prim(PrimitiveType.Cylinder, "Drink", t, new Vector3(0, 0.115f, 0), new Vector3(0.07f, 0.004f, 0.07f), Unlit("Drink" + ColorUtility.ToHtmlStringRGB(col), col), false);
                    size = new Vector3(0.09f, 0.12f, 0.09f);
                }
                else if (shape == "bottle")
                {
                    Prim(PrimitiveType.Cylinder, "Bottle", t, new Vector3(0, 0.07f, 0), new Vector3(0.065f, 0.07f, 0.065f), m, false);
                    Prim(PrimitiveType.Cylinder, "Neck", t, new Vector3(0, 0.19f, 0), new Vector3(0.025f, 0.05f, 0.025f), m, false);
                    size = new Vector3(0.07f, 0.24f, 0.07f);
                }
                else if (shape == "can")
                {
                    Prim(PrimitiveType.Cylinder, "Can", t, new Vector3(0, 0.06f, 0), new Vector3(0.065f, 0.06f, 0.065f), m, false);
                    size = new Vector3(0.07f, 0.12f, 0.07f);
                }
                else if (shape == "bag")
                {
                    Box("Bag", t, new Vector3(0, 0.09f, 0), new Vector3(0.14f, 0.18f, 0.05f), m, false);
                    size = new Vector3(0.14f, 0.18f, 0.06f);
                }
                else if (shape == "riceball")
                {
                    Prim(PrimitiveType.Sphere, "Rice", t, new Vector3(0, 0.05f, 0), new Vector3(0.1f, 0.09f, 0.06f), m, false);
                    Box("Wrap", t, new Vector3(0, 0.025f, 0), new Vector3(0.08f, 0.05f, 0.065f), Mat("Newspaper", C(0.75f, 0.74f, 0.7f)), false);
                    size = new Vector3(0.1f, 0.1f, 0.07f);
                }
                else if (shape == "slice")
                {
                    Box("Slice", t, new Vector3(0, 0.01f, 0), new Vector3(0.12f, 0.02f, 0.18f), m, false);
                    Box("Sauce", t, new Vector3(0, 0.021f, 0.01f), new Vector3(0.1f, 0.003f, 0.14f), Mat("Pepperoni", C(0.7f, 0.15f, 0.1f)), false);
                    size = new Vector3(0.12f, 0.03f, 0.18f);
                }
                else
                {
                    Box("Toast", t, new Vector3(0, 0.06f, 0), new Vector3(0.11f, 0.12f, 0.02f), m, false);
                    size = new Vector3(0.11f, 0.12f, 0.03f);
                }
                MakePickup(t, size, new Vector3(0, size.y / 2f, 0), p != null && p.text != "" ? Cap(p.text) : "Food");
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "click", 0.5f, 6f);
                break;
            }
            case "junk":
            {
                var col = Hex(p?.color, C(0.7f, 0.7f, 0.7f));
                string shape = p?.shape ?? "";
                var m = Mat("Junk" + ColorUtility.ToHtmlStringRGB(col), col);
                if (shape == "duck")
                {
                    Prim(PrimitiveType.Sphere, "Body", t, new Vector3(0, 0.04f, 0), new Vector3(0.1f, 0.08f, 0.12f), m, false);
                    Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, 0.1f, 0.04f), new Vector3(0.06f, 0.06f, 0.06f), m, false);
                    Box("Beak", t, new Vector3(0, 0.1f, 0.08f), new Vector3(0.03f, 0.01f, 0.03f), Mat("Beak", C(1f, 0.5f, 0.1f)), false);
                }
                else if (shape == "globe")
                {
                    Prim(PrimitiveType.Cylinder, "Base", t, new Vector3(0, 0.02f, 0), new Vector3(0.1f, 0.02f, 0.1f), Mat("Desk", C(0.45f, 0.33f, 0.22f)), false);
                    Prim(PrimitiveType.Sphere, "Glass", t, new Vector3(0, 0.09f, 0), Vector3.one * 0.1f, glassMat, false);
                }
                else if (shape == "stick") Box("Stick", t, new Vector3(0, 0.01f, 0), new Vector3(0.02f, 0.02f, 0.18f), m, false);
                else Prim(PrimitiveType.Cylinder, "Jar", t, new Vector3(0, 0.06f, 0), new Vector3(0.09f, 0.06f, 0.09f), m, false);
                MakePickup(t, new Vector3(0.12f, 0.14f, 0.18f), new Vector3(0, 0.06f, 0), "Something from SCP-1162");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "key":
            {
                var gold = Mat("Gold", C(0.8f, 0.63f, 0.15f));
                Prim(PrimitiveType.Cylinder, "Bow", t, new Vector3(0, 0.005f, -0.07f), new Vector3(0.06f, 0.004f, 0.06f), gold, false);
                Box("Shaft", t, new Vector3(0, 0.005f, 0.03f), new Vector3(0.012f, 0.008f, 0.14f), gold, false);
                Box("Bit", t, new Vector3(0.012f, 0.005f, 0.09f), new Vector3(0.03f, 0.008f, 0.025f), gold, false);
                MakePickup(t, new Vector3(0.07f, 0.03f, 0.2f), new Vector3(0, 0.01f, 0), "SCP-005 (skeleton key)");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "camera":
            {
                Box("Body", t, new Vector3(0, 0.07f, 0), new Vector3(0.2f, 0.12f, 0.09f), Mat("Plastic", C(0.1f, 0.1f, 0.11f)), false);
                Prim(PrimitiveType.Cylinder, "Lens", t, new Vector3(0, 0.07f, 0.07f), new Vector3(0.07f, 0.025f, 0.07f), Mat("Metal", C(0.45f, 0.47f, 0.5f)), false)
                    .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                Box("Flash", t, new Vector3(0.06f, 0.14f, 0), new Vector3(0.05f, 0.025f, 0.035f), Mat("Paper", C(0.95f, 0.95f, 0.92f)), false);
                MakePickup(t, new Vector3(0.2f, 0.16f, 0.14f), new Vector3(0, 0.07f, 0.02f), "SCP-978 (desire camera)");
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "click", 0.7f, 10f);
                break;
            }
            case "bell":
            {
                var gold = Mat("Gold", C(0.8f, 0.63f, 0.15f));
                Prim(PrimitiveType.Sphere, "Bell", t, new Vector3(0, 0.06f, 0), new Vector3(0.12f, 0.11f, 0.12f), gold, false);
                Prim(PrimitiveType.Cylinder, "Handle", t, new Vector3(0, 0.15f, 0), new Vector3(0.03f, 0.05f, 0.03f), Mat("Wood", C(0.3f, 0.2f, 0.12f)), false);
                MakePickup(t, new Vector3(0.12f, 0.2f, 0.12f), new Vector3(0, 0.1f, 0), "SCP-662 (butler's bell)");
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "beep", 0.6f, 20f);
                break;
            }
            case "ring":
                Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0, 0.005f, 0), new Vector3(0.05f, 0.005f, 0.05f), Mat("Jade", C(0.25f, 0.65f, 0.42f)), false);
                MakePickup(t, new Vector3(0.06f, 0.03f, 0.06f), new Vector3(0, 0.01f, 0), "SCP-714 (jaded ring)");
                it = Add<SCPItem>(t.gameObject);
                break;
            case "medkit":
            {
                Box("Case", t, new Vector3(0, 0.06f, 0), new Vector3(0.24f, 0.12f, 0.16f), Mat("Medkit", C(0.92f, 0.92f, 0.9f)), false);
                var red = Unlit("MedCross", C(0.85f, 0.08f, 0.08f));
                Box("CrossA", t, new Vector3(0, 0.121f, 0), new Vector3(0.1f, 0.004f, 0.03f), red, false);
                Box("CrossB", t, new Vector3(0, 0.121f, 0), new Vector3(0.03f, 0.004f, 0.1f), red, false);
                MakePickup(t, new Vector3(0.24f, 0.13f, 0.16f), new Vector3(0, 0.06f, 0), "Medkit");
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "click", 0.6f, 8f);
                break;
            }
            case "cap":
            {
                var m = Mat("Cap268", C(0.28f, 0.22f, 0.18f));
                Prim(PrimitiveType.Sphere, "Crown", t, new Vector3(0, 0.05f, 0), new Vector3(0.2f, 0.12f, 0.22f), m, false);
                Box("Brim", t, new Vector3(0, 0.02f, 0.12f), new Vector3(0.2f, 0.01f, 0.08f), m, false);
                MakePickup(t, new Vector3(0.22f, 0.1f, 0.3f), new Vector3(0, 0.04f, 0.04f), "SCP-268 (Cap of Neglect)");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "ball":
            {
                Prim(PrimitiveType.Sphere, "Ball", t, new Vector3(0, 0.05f, 0), Vector3.one * 0.1f, Unlit("Ball018", C(1f, 0.15f, 0.15f)), false);
                MakePickup(t, Vector3.one * 0.1f, new Vector3(0, 0.05f, 0), "SCP-018 (Super Ball)");
                Object.DestroyImmediate(t.GetComponent<BoxCollider>());
                var sc = t.gameObject.AddComponent<SphereCollider>();
                sc.radius = 0.05f;
                sc.center = new Vector3(0, 0.05f, 0);
                var bounce = new PhysicMaterial("SuperBall") { bounciness = 1f, dynamicFriction = 0.05f, staticFriction = 0.05f,
                                                              bounceCombine = PhysicMaterialCombine.Maximum, frictionCombine = PhysicMaterialCombine.Minimum };
                sc.sharedMaterial = bounce;
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "click", 0.8f, 20f);
                break;
            }
            case "mask":
            {
                var m = Mat("GasMask", C(0.2f, 0.22f, 0.2f));
                Prim(PrimitiveType.Sphere, "Face", t, new Vector3(0, 0.07f, 0), new Vector3(0.18f, 0.14f, 0.2f), m, false);
                var lens = Mat("Lens", C(0.35f, 0.4f, 0.45f));
                Prim(PrimitiveType.Cylinder, "LensL", t, new Vector3(-0.045f, 0.1f, 0.09f), new Vector3(0.05f, 0.01f, 0.05f), lens, false).transform.localRotation = Quaternion.Euler(90f, 0, 0);
                Prim(PrimitiveType.Cylinder, "LensR", t, new Vector3(0.045f, 0.1f, 0.09f), new Vector3(0.05f, 0.01f, 0.05f), lens, false).transform.localRotation = Quaternion.Euler(90f, 0, 0);
                Prim(PrimitiveType.Cylinder, "Filter", t, new Vector3(0, 0.03f, 0.11f), new Vector3(0.07f, 0.03f, 0.07f), m, false).transform.localRotation = Quaternion.Euler(90f, 0, 0);
                MakePickup(t, new Vector3(0.18f, 0.16f, 0.24f), new Vector3(0, 0.07f, 0.02f), "SCP-1499 (gas mask)");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "coat":
            {
                // SCP-018-J: a plain brown trench coat, folded over the pedestal
                var m = Mat("TrenchCoat", C(0.45f, 0.33f, 0.2f));
                Box("Coat", t, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.1f, 0.5f), m, false);
                Box("Collar", t, new Vector3(0, 0.11f, 0.2f), new Vector3(0.3f, 0.04f, 0.08f), m, false);
                Box("Belt", t, new Vector3(0, 0.101f, -0.05f), new Vector3(0.37f, 0.01f, 0.05f), Mat("CoatBelt", C(0.3f, 0.22f, 0.12f)), false);
                MakePickup(t, new Vector3(0.36f, 0.14f, 0.5f), new Vector3(0, 0.06f, 0), "SCP-018-J (a normal trench coat)");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "telekill":
            {
                var m = Mat("Telekill", C(0.5f, 0.52f, 0.55f), 0.1f, 0.15f);
                Prim(PrimitiveType.Sphere, "Helmet", t, new Vector3(0, 0.06f, 0), new Vector3(0.22f, 0.14f, 0.26f), m, false);
                MakePickup(t, new Vector3(0.22f, 0.12f, 0.26f), new Vector3(0, 0.06f, 0), "SCP-148 (Telekill helmet)");
                it = Add<SCPItem>(t.gameObject);
                break;
            }
            case "cowbell":
            {
                var m = Mat("Cowbell", C(0.42f, 0.32f, 0.2f));
                Box("Bell", t, new Vector3(0, 0.07f, 0), new Vector3(0.1f, 0.14f, 0.08f), m, false);
                Prim(PrimitiveType.Cylinder, "Loop", t, new Vector3(0, 0.15f, 0), new Vector3(0.05f, 0.01f, 0.05f), m, false);
                MakePickup(t, new Vector3(0.1f, 0.17f, 0.08f), new Vector3(0, 0.08f, 0), "SCP-513 (a cowbell)");
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "beep", 0.8f, 25f);
                break;
            }
            case "bag":
                Prim(PrimitiveType.Sphere, "Bag", t, new Vector3(0, 0.12f, 0), new Vector3(0.3f, 0.24f, 0.3f), Mat("Burlap", C(0.55f, 0.45f, 0.3f), 0.03f, 0.3f), false);
                Prim(PrimitiveType.Cylinder, "Cord", t, new Vector3(0, 0.02f, 0), new Vector3(0.22f, 0.01f, 0.22f), Mat("Cord", C(0.3f, 0.22f, 0.15f)), false);
                MakePickup(t, new Vector3(0.3f, 0.24f, 0.3f), new Vector3(0, 0.12f, 0), "Head bag (SCP-096)");
                it = Add<SCPItem>(t.gameObject);
                break;
            case "candy":
                Prim(PrimitiveType.Sphere, "Candy", t, new Vector3(0, 0.04f, 0), Vector3.one * 0.07f, Unlit("Candy", C(1f, 0.35f, 0.6f)), false);
                Prim(PrimitiveType.Sphere, "WrapL", t, new Vector3(-0.05f, 0.04f, 0), new Vector3(0.04f, 0.05f, 0.05f), Mat("Wrapper", C(0.95f, 0.95f, 0.5f)), false);
                Prim(PrimitiveType.Sphere, "WrapR", t, new Vector3(0.05f, 0.04f, 0), new Vector3(0.04f, 0.05f, 0.05f), Mat("Wrapper", C(0.95f, 0.95f, 0.5f)), false);
                MakePickup(t, new Vector3(0.15f, 0.08f, 0.08f), new Vector3(0, 0.04f, 0), "Candy (SCP-999)");
                it = Add<SCPItem>(t.gameObject);
                break;
            case "decoy":
            {
                Box("Box", t, new Vector3(0, 0.06f, 0), new Vector3(0.12f, 0.12f, 0.12f), Mat("Decoy", C(0.25f, 0.3f, 0.25f)), false);
                Prim(PrimitiveType.Cylinder, "Speaker", t, new Vector3(0, 0.06f, 0.061f), new Vector3(0.08f, 0.005f, 0.08f), Mat("Plastic", C(0.1f, 0.1f, 0.11f)), false)
                    .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                var ind = Box("Indicator", t, new Vector3(0, 0.125f, 0), new Vector3(0.04f, 0.015f, 0.04f), Unlit("DecoyOff", C(0.15f, 0.05f, 0.05f)), false);
                Text("Label", t, new Vector3(0, 0.06f, -0.062f), new Vector2(0.11f, 0.05f), 0.4f, "DECOY");
                MakePickup(t, new Vector3(0.12f, 0.13f, 0.12f), new Vector3(0, 0.06f, 0), "Sound decoy (SCP-939)");
                it = Add<SCPItem>(t.gameObject);
                it.indicator = ind.GetComponent<Renderer>();
                it.indicatorOn = Unlit("DecoyOn", C(1f, 0.15f, 0.1f));
                it.indicatorOff = Unlit("DecoyOff", C(0.15f, 0.05f, 0.05f));
                it.sound = Audio(t.gameObject, "beep", 1f, 30f);
                break;
            }
            case "pill":
                Prim(PrimitiveType.Capsule, "Pill", t, new Vector3(0, 0.02f, 0), new Vector3(0.025f, 0.02f, 0.025f), Unlit("Pill", C(0.85f, 0.08f, 0.08f)), false)
                    .transform.localRotation = Quaternion.Euler(0, 0, 90f);
                MakePickup(t, new Vector3(0.06f, 0.04f, 0.04f), new Vector3(0, 0.02f, 0), "SCP-500 pill");
                it = Add<SCPItem>(t.gameObject);
                break;
            case "part":
            {
                // everyday things to put in SCP-914, and what it makes of them
                var col = Hex(p?.color, C(0.6f, 0.6f, 0.62f));
                string shape = p?.shape ?? "";
                var m = Mat("Part" + ColorUtility.ToHtmlStringRGB(col), col, 0f, 0.3f);
                var steel = Mat("PartSteel", C(0.55f, 0.57f, 0.6f), 0f, 0.4f);
                Vector3 size;
                switch (shape)
                {
                    case "wrench":
                        Box("Handle", t, new Vector3(0, 0.012f, 0), new Vector3(0.035f, 0.016f, 0.2f), m, false);
                        Prim(PrimitiveType.Cylinder, "Jaw", t, new Vector3(0, 0.012f, 0.115f), new Vector3(0.065f, 0.008f, 0.065f), m, false);
                        Box("Gap", t, new Vector3(0, 0.013f, 0.135f), new Vector3(0.025f, 0.018f, 0.04f), Mat("PartDark", C(0.08f, 0.08f, 0.09f)), false);
                        size = new Vector3(0.07f, 0.03f, 0.26f);
                        break;
                    case "multitool":
                        Box("Body", t, new Vector3(0, 0.015f, 0), new Vector3(0.04f, 0.022f, 0.12f), m, false);
                        for (int k = -1; k <= 1; k++)
                            Box("Tool", t, new Vector3(0, 0.015f + k * 0.006f, 0.07f + Mathf.Abs(k) * 0.015f), new Vector3(0.012f, 0.004f, 0.06f), steel, false)
                                .transform.localRotation = Quaternion.Euler(0, k * 25f, 0);
                        size = new Vector3(0.07f, 0.03f, 0.2f);
                        break;
                    case "watch":
                        Prim(PrimitiveType.Cylinder, "Case", t, new Vector3(0, 0.01f, 0), new Vector3(0.06f, 0.01f, 0.06f), m, false);
                        Prim(PrimitiveType.Cylinder, "Face", t, new Vector3(0, 0.021f, 0), new Vector3(0.05f, 0.001f, 0.05f), Mat("Paper", C(0.95f, 0.95f, 0.92f)), false);
                        Box("Hand", t, new Vector3(0, 0.023f, 0.008f), new Vector3(0.003f, 0.001f, 0.02f), Mat("PartDark", C(0.08f, 0.08f, 0.09f)), false);
                        Prim(PrimitiveType.Cylinder, "Crown", t, new Vector3(0, 0.01f, 0.034f), new Vector3(0.012f, 0.008f, 0.012f), m, false)
                            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                        size = new Vector3(0.07f, 0.03f, 0.08f);
                        break;
                    case "coin":
                        Prim(PrimitiveType.Cylinder, "Coin", t, new Vector3(0, 0.003f, 0), new Vector3(0.03f, 0.003f, 0.03f), Mat("PartCoin" + ColorUtility.ToHtmlStringRGB(col), col, 0f, 0.6f), false);
                        size = new Vector3(0.05f, 0.03f, 0.05f);
                        break;
                    case "battery":
                        Prim(PrimitiveType.Cylinder, "Cell", t, new Vector3(0, 0.03f, 0), new Vector3(0.035f, 0.03f, 0.035f), m, false)
                            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                        Prim(PrimitiveType.Cylinder, "Band", t, new Vector3(0, 0.03f, 0.02f), new Vector3(0.036f, 0.012f, 0.036f), Mat("PartCopper", C(0.75f, 0.45f, 0.2f)), false)
                            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
                        size = new Vector3(0.05f, 0.05f, 0.08f);
                        break;
                    case "mug":
                        Prim(PrimitiveType.Cylinder, "Mug", t, new Vector3(0, 0.05f, 0), new Vector3(0.08f, 0.05f, 0.08f), m, false);
                        Box("Handle", t, new Vector3(0.05f, 0.05f, 0), new Vector3(0.02f, 0.06f, 0.012f), m, false);
                        Box("Logo", t, new Vector3(0, 0.055f, -0.041f), new Vector3(0.03f, 0.03f, 0.002f), Unlit("MugLogo", C(0.15f, 0.15f, 0.18f)), false);
                        size = new Vector3(0.11f, 0.1f, 0.09f);
                        break;
                    case "bandage":
                        Prim(PrimitiveType.Cylinder, "Roll", t, new Vector3(0, 0.035f, 0), new Vector3(0.07f, 0.035f, 0.07f), m, false);
                        Prim(PrimitiveType.Cylinder, "Core", t, new Vector3(0, 0.036f, 0), new Vector3(0.025f, 0.036f, 0.025f), Mat("PartDark", C(0.08f, 0.08f, 0.09f)), false);
                        size = new Vector3(0.08f, 0.07f, 0.08f);
                        break;
                    case "radio":
                        Box("Body", t, new Vector3(0, 0.07f, 0), new Vector3(0.07f, 0.14f, 0.035f), m, false);
                        Box("Grille", t, new Vector3(0, 0.05f, -0.018f), new Vector3(0.05f, 0.05f, 0.002f), Mat("PartDark", C(0.08f, 0.08f, 0.09f)), false);
                        Prim(PrimitiveType.Cylinder, "Aerial", t, new Vector3(0.022f, 0.19f, 0), new Vector3(0.008f, 0.05f, 0.008f), steel, false);
                        size = new Vector3(0.07f, 0.24f, 0.04f);
                        break;
                    case "duck":
                        Prim(PrimitiveType.Sphere, "Body", t, new Vector3(0, 0.04f, 0), new Vector3(0.1f, 0.08f, 0.12f), m, false);
                        Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, 0.1f, 0.04f), new Vector3(0.06f, 0.06f, 0.06f), m, false);
                        Box("Beak", t, new Vector3(0, 0.1f, 0.075f), new Vector3(0.03f, 0.01f, 0.03f), Mat("Beak", C(1f, 0.5f, 0.1f)), false);
                        size = new Vector3(0.1f, 0.13f, 0.13f);
                        break;
                    case "shards":
                        for (int k = 0; k < 4; k++)
                            Box("Shard", t, new Vector3((k - 1.5f) * 0.025f, 0.008f, (k % 2) * 0.02f), new Vector3(0.03f, 0.012f, 0.02f + k * 0.005f), m, false)
                                .transform.localRotation = Quaternion.Euler(0, k * 37f, 0);
                        size = new Vector3(0.12f, 0.03f, 0.08f);
                        break;
                    case "parts":
                        for (int k = 0; k < 5; k++)
                            Prim(k % 2 == 0 ? PrimitiveType.Cylinder : PrimitiveType.Cube, "Part", t, new Vector3((k - 2) * 0.022f, 0.008f, (k % 3 - 1) * 0.02f),
                                 new Vector3(0.018f, 0.008f, 0.018f), k % 2 == 0 ? m : steel, false);
                        size = new Vector3(0.12f, 0.03f, 0.08f);
                        break;
                    case "fibers":
                        Prim(PrimitiveType.Sphere, "Fluff", t, new Vector3(0, 0.03f, 0), new Vector3(0.12f, 0.06f, 0.1f), m, false);
                        size = new Vector3(0.12f, 0.06f, 0.1f);
                        break;
                    case "goo":
                        Prim(PrimitiveType.Sphere, "Lump", t, new Vector3(0, 0.025f, 0), new Vector3(0.09f, 0.05f, 0.08f), m, false);
                        size = new Vector3(0.09f, 0.05f, 0.08f);
                        break;
                    default:        // filings, dust: a little heap
                        Prim(PrimitiveType.Sphere, "Heap", t, new Vector3(0, 0.01f, 0), new Vector3(0.1f, 0.035f, 0.1f), m, false);
                        size = new Vector3(0.1f, 0.03f, 0.1f);
                        break;
                }
                string nm = p != null && p.text != "" ? p.text.Split('|')[0] : "Object";
                MakePickup(t, size, new Vector3(0, size.y / 2f, 0), nm);
                it = Add<SCPItem>(t.gameObject);
                it.sound = Audio(t.gameObject, "click", 0.5f, 6f);
                break;
            }
            default:
                Debug.LogWarning("SCP Foundation: unknown item " + type);
                return null;
        }
        // a downloaded model (Models/Item-<type>.fbx) replaces the primitive stand-in shapes
        if ((type == "bell" || type == "mask" || type == "cowbell") && File.Exists(Root + "/Models/Item-" + type + ".fbx"))
        {
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                if (mf.transform != t) Object.DestroyImmediate(mf.gameObject);
            Vector3 size;
            if (ItemModel(t, type, out size))
            {
                var bc = t.GetComponent<BoxCollider>();
                if (bc != null) { bc.size = size; bc.center = new Vector3(0, size.y / 2, 0); }
            }
        }
        it.itemType = type;
        if (p != null)
        {
            it.effect = p.effect ?? "";
            it.label = p.text ?? "";
            string tag = p.scp ?? "";
            if (tag.StartsWith("914in:") || tag.StartsWith("914out:")) it.refineKey = type == "part" ? tag.Substring(tag.IndexOf(':') + 1) : "";
            if (tag.StartsWith("914out:")) { pool914.Add(it); pool914Key.Add(tag.Substring(7)); }
        }
        // what kind of object it is exactly: SCP-038 grows a copy of the same kind (one spare of each is made later)
        it.cloneKey = type + "|" + (p?.shape ?? "") + "|" + (p?.color ?? "") + "|" + (p?.text ?? "") + "|" + (p?.effect ?? "");
        if (!buildingSpares && !cloneKinds.ContainsKey(it.cloneKey))
            cloneKinds[it.cloneKey] = (new Prop { type = "item", item = type, text = p?.text ?? "", effect = p?.effect ?? "", shape = p?.shape ?? "",
                                                  color = p?.color ?? "", scp = "", buttons = new Btn[0] }, it.refineKey);
        items.Add(it);
        return it;
    }

    // ------------------------------------------------------------------ guns

    /// <summary>Held like a gun: the hand closes on <paramref name="palm"/> and the barrel (the model's +z) points where
    /// the player aims. VRChat lines up Exact Gun's +X with the aim and its +Z with up, so the grip point is turned
    /// to put +X down the barrel (model +z) and +Z on the model's up (+y).</summary>
    static void GunHold(Transform t, Vector3 palm)
    {
        var pk = t.GetComponent<VRCPickup>();
        pk.orientation = VRC_Pickup.PickupOrientation.Gun;
        pk.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        var gripPoint = Child(t, "GunGrip");
        gripPoint.localPosition = palm;
        gripPoint.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.right);   // +X = barrel, +Z = up, +Y = right
        pk.ExactGun = gripPoint;
    }

    static void BuildGun(Transform t, string kind, float y)
    {
        t.position = new Vector3(t.position.x, y + 0.04f, t.position.z);
        var dark = Mat("GunMetal", C(0.12f, 0.12f, 0.13f));
        var grip = Mat("GunGrip", C(0.2f, 0.18f, 0.16f));
        string name; int dmg, hits, mag, res, pellets = 1; float delay, reload, spread, len, range = 60f; bool auto = false; string snd = "shot";
        switch (kind)
        {
            case "smg": name = "SMG"; dmg = 12; hits = 1; mag = 30; res = 120; delay = 0.09f; reload = 1.8f; spread = 2f; len = 0.38f; auto = true; break;
            case "rifle": name = "Assault rifle"; dmg = 25; hits = 2; mag = 30; res = 90; delay = 0.12f; reload = 2.2f; spread = 1f; len = 0.75f; auto = true; snd = "heavyshot"; break;
            case "shotgun": name = "Shotgun"; dmg = 12; hits = 3; mag = 6; res = 24; pellets = 8; delay = 0.8f; reload = 2.6f; spread = 6f; len = 0.8f; range = 30f; snd = "heavyshot"; break;
            default: name = "Pistol"; dmg = 20; hits = 1; mag = 12; res = 48; delay = 0.2f; reload = 1.5f; spread = 0.8f; len = 0.2f; break;
        }
        // model: +z is the barrel
        Box("Receiver", t, new Vector3(0, 0.04f, len * 0.35f - 0.05f), new Vector3(0.045f, 0.07f, len * 0.7f), dark, false);
        Prim(PrimitiveType.Cylinder, "Barrel", t, new Vector3(0, 0.055f, len * 0.75f - 0.05f), new Vector3(0.025f, len * 0.2f, 0.025f), dark, false)
            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
        Box("Grip", t, new Vector3(0, -0.04f, 0), new Vector3(0.04f, 0.11f, 0.05f), grip, false).transform.localRotation = Quaternion.Euler(-15f, 0, 0);
        if (kind != "pistol") Box("Mag", t, new Vector3(0, -0.04f, 0.1f), new Vector3(0.03f, kind == "shotgun" ? 0.03f : 0.12f, 0.05f), dark, false);
        if (kind == "rifle" || kind == "shotgun") Box("Stock", t, new Vector3(0, 0.02f, -0.15f), new Vector3(0.04f, 0.08f, 0.2f), grip, false);
        if (kind == "shotgun") Box("Pump", t, new Vector3(0, 0.02f, len * 0.5f), new Vector3(0.05f, 0.04f, 0.15f), grip, false);
        float zMin = kind == "rifle" || kind == "shotgun" ? -0.25f : -0.04f, zMax = len * 0.95f;
        MakePickup(t, new Vector3(0.06f, 0.18f, zMax - zMin), new Vector3(0, 0.01f, (zMin + zMax) / 2f), name);
        GunHold(t, new Vector3(0, -0.03f, 0));
        var rb = t.GetComponent<Rigidbody>();
        rb.mass = 1.2f;
        var g = Add<SCPGun>(t.gameObject);
        g.gunName = name; g.damage = dmg; g.scpHits = hits; g.magSize = mag; g.reserveMax = res; g.ammo = mag; g.reserve = res;
        g.fireDelay = delay; g.reloadTime = reload; g.spread = spread; g.pellets = pellets; g.automatic = auto; g.range = range;
        var muzzle = Child(t, "Muzzle");
        muzzle.localPosition = new Vector3(0, 0.055f, zMax + 0.02f);
        g.muzzle = muzzle;
        var tracerMat = Unlit("Tracer", C(1f, 0.85f, 0.45f));
        var tracers = new LineRenderer[pellets];
        for (int i = 0; i < pellets; i++)
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(t, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = tracerMat;
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = 0.012f;
            lr.endWidth = 0.006f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            tracers[i] = lr;
        }
        g.tracers = tracers;
        var flash = Prim(PrimitiveType.Sphere, "Flash", muzzle, Vector3.zero, Vector3.one * 0.08f, Unlit("MuzzleFlash", C(1f, 0.8f, 0.3f)), false);
        var light = flash.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.75f, 0.4f);
        light.range = 4f;
        light.intensity = 2f;
        flash.SetActive(false);
        g.flash = flash;
        g.shotSound = Audio(t.gameObject, snd, 0.9f, 60f);
        g.reloadSound = Audio(t.gameObject, "reload", 0.6f, 10f);
        g.drySound = Audio(t.gameObject, "dry", 0.6f, 8f);
        var txt = Text("Ammo", t, new Vector3(0.03f, 0.06f, 0f), new Vector2(0.08f, 0.03f), 0.25f, mag + " / " + res);
        txt.transform.localRotation = Quaternion.Euler(0, -90f, 0);
        g.ammoText = txt;
        var netGo = new GameObject("Net");
        netGo.transform.SetParent(t, false);
        var net = Add<SCPGunNet>(netGo);
        net.gun = g;
        g.net = net;
        guns.Add(g);
    }

    static readonly string[] MimicLines = { "Help me... please.", "Is anyone there?", "Over here. I'm hurt.",
                                            "Hello? Can you hear me?", "Don't leave me here.", "I can't see. Where are you?" };

    static readonly List<SCPKeypad> keypads = new List<SCPKeypad>();
    static readonly Dictionary<string, Tuple<SCPLift, string>> lifts = new Dictionary<string, Tuple<SCPLift, string>>();

    /// <summary>An elevator car (the room it stands in): rails, a light strip and a call panel on the back wall.
    /// The prop faces the door; p.scp is the car at the other end.</summary>
    static void BuildLift(Transform t, Prop p)
    {
        var car = L.rooms.FirstOrDefault(r => r.id.StartsWith("lift_") && Mathf.Abs(r.y - p.y) < 0.1f &&
                                              p.x > r.x0 && p.x < r.x1 && p.z > r.z0 && p.z < r.z1);
        if (car == null) { Debug.LogWarning("lift with no car at " + p.x + "," + p.z); return; }
        float sx = car.x1 - car.x0, sz = car.z1 - car.z0;
        bool turned = Mathf.Abs(Mathf.Sin(p.rot * Mathf.Deg2Rad)) > 0.5f;
        float width = turned ? sz : sx, depth = turned ? sx : sz;
        var lift = Add<SCPLift>(t.gameObject);
        lift.liftId = p.level;
        lift.labelText = p.text;
        lift.halfSize = new Vector3(width / 2f - 0.05f, car.h / 2f, depth / 2f + 0.1f);
        lift.hum = Audio(t.gameObject, "machine", 0.5f, 8f);
        lift.ding = Audio(t.gameObject, "beep", 0.6f, 10f);
        var steel = Mat("LiftSteel", C(0.62f, 0.64f, 0.66f), 0.5f, 0.2f);
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        var grillYellow = Mat("LiftYellow", C(0.72f, 0.58f, 0.16f), 0f);
        var bars = Mat("LiftBars", C(0.28f, 0.29f, 0.31f), 0f);
        Box("Grating", t, new Vector3(0, 0.012f, 0), new Vector3(width - 0.1f, 0.02f, depth - 0.1f), Mat("Grating", C(0.24f, 0.25f, 0.27f), 0.08f, 0.6f), false);
        for (int side = -1; side <= 1; side += 2)
        {
            // yellow backing behind a grille of bars, on both side walls
            float wx = side * (width / 2f - 0.03f);
            Box("Backing", t, new Vector3(wx, car.h / 2f, 0), new Vector3(0.02f, car.h - 0.1f, depth - 0.2f), grillYellow, false);
            int nbars = Mathf.Max(2, Mathf.RoundToInt((depth - 0.3f) / 0.22f));
            for (int b2 = 0; b2 <= nbars; b2++)
                Box("Bar", t, new Vector3(wx - side * 0.07f, car.h / 2f, -depth / 2f + 0.15f + (depth - 0.3f) * b2 / nbars), new Vector3(0.04f, car.h - 0.1f, 0.04f), bars, false);
            for (int h2 = 0; h2 < 3; h2++)
                Box("Rail", t, new Vector3(wx - side * 0.09f, 0.4f + h2 * (car.h - 0.8f) / 2f, 0), new Vector3(0.05f, 0.07f, depth - 0.2f), bars, false);
        }
        Box("Light Strip", t, new Vector3(0, car.h - 0.04f, 0), new Vector3(width * 0.6f, 0.03f, 0.2f), Unlit("LiftLight", C(1f, 0.97f, 0.88f)), false);
        // the panel, on the back wall, facing the door
        float back = -depth / 2f + 0.05f;
        Box("Panel", t, new Vector3(0, 1.35f, back), new Vector3(0.5f, 0.7f, 0.04f), dark, false);
        var label = Text("Destination", t, new Vector3(0, 1.58f, back + 0.025f), new Vector2(0.46f, 0.16f), 1.0f, p.text);
        label.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        lift.label = label;
        var b = new GameObject("Call Button");
        b.transform.SetParent(t, false);
        b.transform.localPosition = new Vector3(0, 1.3f, back + 0.04f);
        var size = new Vector3(0.18f, 0.18f, 0.04f);
        b.AddComponent<BoxCollider>().size = size;
        Prim(PrimitiveType.Cylinder, "Visual", b.transform, Vector3.zero, new Vector3(0.14f, 0.02f, 0.14f), Unlit("LiftButton", C(1f, 0.75f, 0.2f)), false)
            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var sb = Add<SCPButton>(b);
        sb.target = lift;
        sb.eventName = "Call";
        sb.click = Audio(b, "click", 0.4f, 4f);
        InteractText(sb, p.text.StartsWith("DOWN") ? "Go down" : "Go up");
        lifts[car.id] = Tuple.Create(lift, p.scp);
    }

    /// <summary>The main elevator: a car that really travels up and down its shaft (p.h = the rise), facing its door
    /// (local +z). p.scp is its id; its landing doors are the "liftdoor" openings with the same id.</summary>
    static void BuildMainLift(Transform t, Prop p)
    {
        var lift = Add<SCPMainLift>(t.gameObject);
        mainLifts[p.scp] = lift;
        float w = p.w - 0.35f, d = p.d - 0.35f, h = 3.0f;
        var car = Child(t, "Car");
        lift.car = car;
        lift.yLow = p.y;
        lift.yHigh = p.y + p.h;
        lift.halfSize = new Vector3(w / 2f, 1.5f, d / 2f);
        lift.hum = Audio(car.gameObject, "machine", 0.45f, 10f, true);
        lift.ding = Audio(car.gameObject, "beep", 0.7f, 14f);
        var steel = Mat("LiftSteel", C(0.62f, 0.64f, 0.66f), 0.5f, 0.2f);
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        Box("Floor", car, new Vector3(0, -0.06f, 0), new Vector3(w, 0.12f, d), Mat("Grating", C(0.24f, 0.25f, 0.27f), 0.08f, 0.6f));
        Box("Roof", car, new Vector3(0, h + 0.05f, 0), new Vector3(w, 0.1f, d), steel);
        Box("Back", car, new Vector3(0, h / 2f, -d / 2f + 0.04f), new Vector3(w, h, 0.08f), steel);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            Box("Side", car, new Vector3(sd * (w / 2f - 0.04f), h / 2f, 0), new Vector3(0.08f, h, d), steel);
            Box("Handrail", car, new Vector3(sd * (w / 2f - 0.12f), 0.95f, 0), new Vector3(0.05f, 0.05f, d - 0.4f), dark, false);
        }
        // a sill that rises with the car so nobody steps into the gap, and a light
        Box("Light", car, new Vector3(0, h - 0.03f, 0), new Vector3(w * 0.7f, 0.03f, 0.3f), Unlit("LiftLight", C(1f, 0.97f, 0.88f)), false);
        Box("Panel", car, new Vector3(w / 2f - 0.13f, 1.35f, d / 2f - 0.5f), new Vector3(0.04f, 0.7f, 0.4f), dark, false);
        var disp = Text("Display", car, new Vector3(0, h - 0.35f, -d / 2f + 0.1f), new Vector2(w * 0.8f, 0.3f), 1.6f, "ENTRANCE ZONE");
        disp.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var b = new GameObject("Floor Button");
        b.transform.SetParent(car, false);
        b.transform.localPosition = new Vector3(w / 2f - 0.16f, 1.3f, d / 2f - 0.5f);
        b.AddComponent<BoxCollider>().size = new Vector3(0.06f, 0.25f, 0.25f);
        Prim(PrimitiveType.Cylinder, "Visual", b.transform, Vector3.zero, new Vector3(0.16f, 0.02f, 0.16f), Unlit("LiftButton", C(1f, 0.75f, 0.2f)), false)
            .transform.localRotation = Quaternion.Euler(0, 0, 90f);
        var sb = Add<SCPButton>(b);
        sb.target = lift;
        sb.eventName = "Toggle";
        sb.click = Audio(b, "click", 0.4f, 4f);
        InteractText(sb, "Up / down");
        liftCalls.Add((null, p.scp, disp));
    }

    /// <summary>The call button and floor display beside a landing door of the main elevator (item: "low" or "high").</summary>
    static void BuildLiftCall(Transform t, Prop p)
    {
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        Box("Plate", t, new Vector3(0, 1.3f, 0.02f), new Vector3(0.22f, 0.4f, 0.04f), dark, false);
        var disp = Text("Display", t, new Vector3(0, 2.75f, 0.0f), new Vector2(1.6f, 0.25f), 1.4f, "");
        disp.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var b = new GameObject("Call Button");
        b.transform.SetParent(t, false);
        b.transform.localPosition = new Vector3(0, 1.3f, -0.01f);
        b.AddComponent<BoxCollider>().size = new Vector3(0.18f, 0.18f, 0.06f);
        Prim(PrimitiveType.Cylinder, "Visual", b.transform, Vector3.zero, new Vector3(0.12f, 0.02f, 0.12f), Unlit("LiftButton", C(1f, 0.75f, 0.2f)), false)
            .transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var sb = Add<SCPButton>(b);
        sb.eventName = p.item == "low" ? "CallLow" : "CallHigh";
        sb.click = Audio(b, "click", 0.4f, 4f);
        InteractText(sb, "Call the elevator");
        liftCalls.Add((sb, p.scp, disp));
    }

    /// <summary>A grey maintenance cabinet against the wall: a lift's (button "Repair the lift") or a generator's
    /// breaker panel (big, with a lever). Press it a few times to fix what's broken (SCPFacility.Repair).</summary>
    static void BuildFixPanel(Transform t, Prop p, string evt, string label, bool big)
    {
        var grey = Mat("JobMaintPanel", C(0.42f, 0.44f, 0.42f));
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        var yellow = Mat("JobHazard", C(0.85f, 0.68f, 0.1f));
        float w = big ? 0.9f : 0.55f, h = big ? 1.5f : 0.8f, y0 = big ? 0.3f : 1.0f, back = 0.25f;
        Box("Cabinet", t, new Vector3(0, y0 + h / 2f, back - 0.15f), new Vector3(w, h, 0.3f), grey);
        Box("Stripe", t, new Vector3(0, y0 + h - 0.06f, back - 0.305f), new Vector3(w, 0.08f, 0.01f), yellow, false);
        if (big)
        {
            Box("Legs", t, new Vector3(0, 0.15f, back - 0.15f), new Vector3(w - 0.1f, 0.3f, 0.25f), dark);
            for (int k = 0; k < 6; k++)
                Box("Breaker", t, new Vector3(-0.3f + 0.12f * k, y0 + h - 0.35f, back - 0.31f), new Vector3(0.07f, 0.16f, 0.03f), dark, false);
        }
        var title = Text("Title", t, new Vector3(0, y0 + h - 0.18f, back - 0.315f), new Vector2(w - 0.06f, 0.12f), 0.6f, "<b>" + p.text + "</b>");
        var b = new GameObject(label);
        b.transform.SetParent(t, false);
        b.transform.localPosition = new Vector3(0, y0 + (big ? 0.55f : 0.35f), back - 0.33f);
        b.AddComponent<BoxCollider>().size = big ? new Vector3(0.3f, 0.4f, 0.12f) : new Vector3(0.22f, 0.22f, 0.08f);
        if (big)
        {
            Box("Lever Base", b.transform, Vector3.zero, new Vector3(0.2f, 0.12f, 0.06f), dark, false);
            Box("Lever", b.transform, new Vector3(0, 0.12f, -0.05f), new Vector3(0.05f, 0.3f, 0.05f), Mat("ButtonRed", C(0.65f, 0.12f, 0.1f)), false)
                .transform.localRotation = Quaternion.Euler(-25f, 0, 0);
        }
        else
            Prim(PrimitiveType.Cylinder, "Visual", b.transform, Vector3.zero, new Vector3(0.14f, 0.02f, 0.14f), Unlit("RepairButton", C(1f, 0.5f, 0.1f)), false)
                .transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var sb = Add<SCPButton>(b);
        sb.eventName = evt;
        sb.click = Audio(b, big ? "machine" : "click", 0.5f, 6f);
        pendingButtons.Add((sb, "facility"));
        InteractText(sb, label);
    }

    /// <summary>A screen on a stand: which generators are running and which lifts are in service.</summary>
    static void BuildPowerScreen(Transform t, Prop p)
    {
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        float w = p.w > 0f ? p.w : 1.6f;
        for (int sd = -1; sd <= 1; sd += 2)
            Box("Leg", t, new Vector3(sd * (w / 2f - 0.1f), 0.65f, 0.1f), new Vector3(0.06f, 1.3f, 0.06f), dark);
        Box("Frame", t, new Vector3(0, 1.75f, 0.1f), new Vector3(w, 1.0f, 0.06f), dark);
        Box("Screen", t, new Vector3(0, 1.75f, 0.065f), new Vector3(w - 0.08f, 0.92f, 0.01f), Unlit("StatusScreen", C(0.03f, 0.05f, 0.07f)), false);
        var tx = Text("Status", t, new Vector3(0, 1.75f, 0.055f), new Vector2(w - 0.16f, 0.86f), 1.0f, "<b>POWER AND LIFTS</b>");
        tx.alignment = TextAlignmentOptions.TopLeft;
        powerScreens.Add(tx);
    }

    static Color RoleColor(string role)
    {
        switch (role)
        {
            case "classd": return C(1f, 0.5f, 0.1f);
            case "scientist": return C(0.65f, 0.4f, 1f);
            case "security": return C(0.3f, 0.85f, 0.35f);
            case "mtf": return C(0.3f, 0.55f, 1f);
            case "medical": return C(0.2f, 0.85f, 0.8f);
            case "engineer": return C(1f, 0.85f, 0.2f);
            default: return C(1f, 0.25f, 0.2f);
        }
    }

    /// <summary>A department job station (SCPJob): what it looks like depends on the job (p.shape).</summary>
    static void BuildJob(Transform t, Prop p)
    {
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        var wood = Mat("JobCrate", C(0.5f, 0.38f, 0.22f));
        Color rc = RoleColor(p.item);
        var roleMat = Unlit("Job_" + p.item, rc);
        var job = Add<SCPJob>(t.gameObject);
        job.role = Math.Max(0, Array.IndexOf(RoleOrder, p.item));
        job.title = p.text;
        job.verb = p.effect;
        job.presses = Math.Max(1, p.level);
        var room = L.rooms.FirstOrDefault(r => p.x >= r.x0 && p.x <= r.x1 && p.z >= r.z0 && p.z <= r.z1 && p.y >= r.y - 0.1f && p.y <= r.y + r.h);
        job.roomName = room != null ? room.name : "";
        var col = t.gameObject.AddComponent<BoxCollider>();
        float markerY = 2.2f;
        switch (p.shape)
        {
            case "puddle":
                Prim(PrimitiveType.Cylinder, "JobPuddle", t, new Vector3(0, 0.004f, -0.6f), new Vector3(1.3f, 0.002f, 0.9f), Mat("JobPuddle", C(0.08f, 0.1f, 0.12f)), false);
                Prim(PrimitiveType.Cylinder, "Bucket", t, new Vector3(0.1f, 0.18f, 0f), new Vector3(0.34f, 0.18f, 0.34f), Mat("JobBucket", C(0.9f, 0.75f, 0.1f)), false);
                Box("Mop", t, new Vector3(0.1f, 0.75f, 0.05f), new Vector3(0.03f, 1.3f, 0.03f), wood, false).transform.localRotation = Quaternion.Euler(0, 0, 12f);
                col.center = new Vector3(0.1f, 0.5f, 0f); col.size = new Vector3(0.5f, 1.0f, 0.5f);
                markerY = 1.8f;
                break;
            case "crate":
                Box("JobCrate", t, new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0.6f, 0.55f), wood, false);
                Box("Band", t, new Vector3(0, 0.3f, -0.28f), new Vector3(0.72f, 0.08f, 0.01f), roleMat, false);
                col.center = new Vector3(0, 0.3f, 0); col.size = new Vector3(0.7f, 0.6f, 0.55f);
                markerY = 1.6f;
                break;
            case "toolbox":
                Box("JobToolbox", t, new Vector3(0, 0.13f, 0), new Vector3(0.55f, 0.26f, 0.26f), Mat("JobToolbox", C(0.7f, 0.12f, 0.1f)), false);
                Box("Handle", t, new Vector3(0, 0.3f, 0), new Vector3(0.3f, 0.04f, 0.04f), dark, false);
                col.center = new Vector3(0, 0.15f, 0); col.size = new Vector3(0.55f, 0.32f, 0.3f);
                markerY = 1.4f;
                break;
            case "bag":
                Box("Bracket", t, new Vector3(0, 2.2f, 0.2f), new Vector3(0.06f, 0.06f, 0.5f), dark, false);
                Prim(PrimitiveType.Cylinder, "Bag", t, new Vector3(0, 1.3f, -0.05f), new Vector3(0.38f, 0.5f, 0.38f), Mat("JobBag", C(0.55f, 0.12f, 0.1f)), false);
                Box("Chain", t, new Vector3(0, 1.98f, -0.05f), new Vector3(0.02f, 0.4f, 0.02f), dark, false);
                col.center = new Vector3(0, 1.3f, -0.05f); col.size = new Vector3(0.4f, 1.0f, 0.4f);
                markerY = 2.6f;
                break;
            case "sink":
                Box("Counter", t, new Vector3(0, 0.45f, 0), new Vector3(1.1f, 0.9f, 0.55f), Mat("JobSinkSteel", C(0.7f, 0.72f, 0.74f)));
                Box("Basin", t, new Vector3(0, 0.88f, -0.02f), new Vector3(0.6f, 0.04f, 0.4f), Mat("JobPuddle", C(0.08f, 0.1f, 0.12f)), false);
                Box("Tap", t, new Vector3(0, 1.05f, 0.2f), new Vector3(0.04f, 0.3f, 0.04f), dark, false);
                for (int k = 0; k < 3; k++)
                    Box("JobPlate", t, new Vector3(0.4f, 0.92f + 0.02f * k, -0.05f), new Vector3(0.22f, 0.015f, 0.22f), Mat("JobPlate", C(0.92f, 0.92f, 0.9f)), false);
                col.center = new Vector3(0, 0.6f, 0); col.size = new Vector3(1.1f, 1.2f, 0.55f);
                break;
            case "clipboard":
                Box("Lectern", t, new Vector3(0, 0.5f, 0), new Vector3(0.4f, 1.0f, 0.3f), dark, false);
                Box("Board", t, new Vector3(0, 1.08f, -0.02f), new Vector3(0.36f, 0.02f, 0.3f), wood, false).transform.localRotation = Quaternion.Euler(-20f, 0, 0);
                Box("JobPaper", t, new Vector3(0, 1.095f, -0.025f), new Vector3(0.28f, 0.01f, 0.24f), Mat("JobPaper", C(0.95f, 0.95f, 0.92f)), false).transform.localRotation = Quaternion.Euler(-20f, 0, 0);
                Box("Clip", t, new Vector3(0, 1.13f, 0.08f), new Vector3(0.12f, 0.02f, 0.03f), roleMat, false);
                col.center = new Vector3(0, 0.6f, 0); col.size = new Vector3(0.42f, 1.2f, 0.34f);
                break;
            default:    // a terminal on a stand, its screen in the department's colour
                Box("Stand", t, new Vector3(0, 0.5f, 0.05f), new Vector3(0.12f, 1.0f, 0.12f), dark, false);
                Box("Body", t, new Vector3(0, 1.2f, 0.02f), new Vector3(0.55f, 0.4f, 0.08f), dark, false).transform.localRotation = Quaternion.Euler(-15f, 0, 0);
                Box("Screen", t, new Vector3(0, 1.21f, -0.025f), new Vector3(0.47f, 0.3f, 0.01f), Unlit("JobScreen_" + p.item, rc * 0.55f), false).transform.localRotation = Quaternion.Euler(-15f, 0, 0);
                col.center = new Vector3(0, 0.75f, 0.02f); col.size = new Vector3(0.56f, 1.5f, 0.3f);
                break;
        }
        // the marker: a glowing diamond over it, in the department's colour (only shown to whoever has the job)
        var marker = Child(t, "Task Marker");
        marker.localPosition = new Vector3(0, markerY, 0);
        Box("Diamond", marker, Vector3.zero, new Vector3(0.22f, 0.22f, 0.22f), roleMat, false).transform.localRotation = Quaternion.Euler(45f, 0, 45f);
        Box("Beam", marker, new Vector3(0, 0.9f, 0), new Vector3(0.03f, 1.6f, 0.03f), roleMat, false);
        marker.gameObject.SetActive(false);
        job.marker = marker.gameObject;
        InteractText(job, p.text);
        jobs.Add((job, p.scp, p.next));
    }

    /// <summary>An incident terminal with a number pad. Typing SCP-2521's number summons it.</summary>
    static void BuildKeypad(Transform t, Prop p)
    {
        var dark = Mat("KeypadBody", C(0.16f, 0.17f, 0.19f));
        var key = Mat("KeypadKey", C(0.55f, 0.57f, 0.6f));
        var go = t.gameObject;
        Box("Stand", t, new Vector3(0, 0.5f, -0.06f), new Vector3(0.12f, 1.0f, 0.12f), dark);
        Box("Body", t, new Vector3(0, 1.3f, -0.03f), new Vector3(0.42f, 0.62f, 0.06f), dark);
        var kp = Add<SCPKeypad>(go);
        kp.display = Text("Display", t, new Vector3(0, 1.53f, 0.005f), new Vector2(0.38f, 0.12f), 0.9f, "ENTER SCP NUMBER");
        kp.display.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var title = Text("Title", t, new Vector3(0, 1.66f, 0.005f), new Vector2(0.4f, 0.05f), 0.5f, string.IsNullOrEmpty(p.text) ? "INCIDENT TERMINAL" : p.text);
        title.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        string[] labels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "ENT" };
        string[] events = { "K1", "K2", "K3", "K4", "K5", "K6", "K7", "K8", "K9", "Clear", "K0", "Enter" };
        for (int i = 0; i < 12; i++)
        {
            float x = (1 - i % 3) * 0.11f, y = 1.4f - (i / 3) * 0.1f;
            var b = new GameObject("Key " + labels[i]);
            b.transform.SetParent(t, false);
            b.transform.localPosition = new Vector3(x, y, 0.015f);
            var size = new Vector3(0.09f, 0.08f, 0.03f);
            b.AddComponent<BoxCollider>().size = size;
            Box("Visual", b.transform, Vector3.zero, size, key, false);
            var lab = Text("Label", b.transform, new Vector3(0, 0, 0.016f), new Vector2(0.08f, 0.06f), 0.6f, "<color=#101010>" + labels[i] + "</color>");
            lab.transform.localRotation = Quaternion.Euler(0, 180f, 0);
            var sb = Add<SCPButton>(b);
            sb.target = kp;
            sb.eventName = events[i];
            sb.click = Audio(b, "beep", 0.25f, 4f);
            InteractText(sb, labels[i]);
        }
        keypads.Add(kp);
    }

    static void BuildAmmo(Transform t)
    {
        var green = Mat("AmmoCrate", C(0.25f, 0.3f, 0.2f), 0.25f, 0.3f);
        Box("Crate", t, new Vector3(0, 0.3f, 0), new Vector3(1.0f, 0.6f, 0.6f), green);
        Box("Lid", t, new Vector3(0, 0.62f, 0), new Vector3(1.02f, 0.04f, 0.62f), Mat("GunMetal", C(0.12f, 0.12f, 0.13f)));
        Text("Label", t, new Vector3(0, 0.35f, 0.31f), new Vector2(0.9f, 0.3f), 1.2f, "<b>AMMO</b>").transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var go = new GameObject("Refill");
        go.transform.SetParent(t, false);
        go.transform.localPosition = new Vector3(0, 0.66f, 0);
        go.AddComponent<BoxCollider>().size = new Vector3(1.0f, 0.1f, 0.6f);
        var sb = Add<SCPButton>(go);
        sb.eventName = "RefillAmmo";
        sb.click = Audio(go, "reload", 0.5f, 6f);
        pendingButtons.Add((sb, "player"));
        InteractText(sb, "Refill the gun in your hand");
    }

    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

    static void Build914(Transform t, Prop prop)
    {
        var brass = Mat("914Brass", C(0.6f, 0.45f, 0.2f), 0.5f, 0.25f);
        var iron = Mat("914Iron", C(0.25f, 0.24f, 0.22f), 0.5f, 0.2f);
        var gearMat = Mat("914Gear", C(0.7f, 0.55f, 0.25f));
        var go = t.gameObject;
        Box("Body", t, new Vector3(0, 1.9f, 0.4f), new Vector3(6f, 3.8f, 1.6f), iron);
        var gears = new List<Transform>();
        for (int i = 0; i < 7; i++)
        {
            float gx = -2.4f + 0.8f * i, gy = 2.2f + 0.6f * Mathf.Sin(i * 1.7f);
            var g = Prim(PrimitiveType.Cylinder, "Gear", t, new Vector3(gx, gy, -0.42f), new Vector3(0.7f + 0.2f * (i % 3), 0.04f, 0.7f + 0.2f * (i % 3)), gearMat, false).transform;
            g.localRotation = Quaternion.Euler(90f, 0, 0);
            for (int k = 0; k < 6; k++)
            {
                var tooth = Box("Tooth", g, new Vector3(Mathf.Sin(k * Mathf.PI / 3f) * 0.55f, 0, Mathf.Cos(k * Mathf.PI / 3f) * 0.55f), new Vector3(0.12f, 1f, 0.12f), gearMat, false);
                tooth.transform.localRotation = Quaternion.Euler(0, k * 60f, 0);
            }
            gears.Add(g);
        }
        Text("Name", t, new Vector3(0, 3.55f, -0.41f), new Vector2(4f, 0.4f), 3f, "<b>SCP-914</b>");
        Vector3 intakeC = new Vector3(-4.6f, 0, 0.4f), outputC = new Vector3(4.6f, 0, 0.4f);
        foreach (var booth in new[] { (intakeC, "INTAKE"), (outputC, "OUTPUT") })
        {
            Vector3 c = booth.Item1;
            string label = booth.Item2;
            Box("Floor", t, c + new Vector3(0, 0.05f, 0), new Vector3(2.0f, 0.1f, 2.0f), iron);
            Box("Back", t, c + new Vector3(0, 1.3f, 1.0f), new Vector3(2.0f, 2.6f, 0.15f), brass);
            Box("SideL", t, c + new Vector3(-1.0f, 1.3f, 0), new Vector3(0.15f, 2.6f, 2.0f), brass);
            Box("SideR", t, c + new Vector3(1.0f, 1.3f, 0), new Vector3(0.15f, 2.6f, 2.0f), brass);
            Box("Roof", t, c + new Vector3(0, 2.65f, 0), new Vector3(2.15f, 0.1f, 2.15f), brass);
            Box("Sign", t, c + new Vector3(0, 2.95f, -0.9f), new Vector3(1.6f, 0.4f, 0.05f), Mat("SignPlate", C(0.1f, 0.11f, 0.13f)), false);
            Text("Label", t, c + new Vector3(0, 2.95f, -0.93f), new Vector2(1.5f, 0.35f), 2f, label);
        }
        var s = Add<SCP914>(go);
        scp914 = s;
        var wc = t.TransformPoint(intakeC);
        s.intakeMin = new Vector3(wc.x - 0.9f, wc.y - 0.5f, wc.z - 0.9f);
        s.intakeMax = new Vector3(wc.x + 0.9f, wc.y + 2.5f, wc.z + 0.9f);
        var outT = Child(t, "Output");
        outT.localPosition = outputC + new Vector3(0, 0.6f, 0);
        s.output = outT;
        s.gears = gears.ToArray();
        s.sound = Audio(go, "machine", 0.9f, 30f);
        s.recipes = (prop.text ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        // the results wait on a hidden shelf under the chamber floor (the items themselves are wired up in Wire)
        var stash = L.props.Where(q => (q.scp ?? "").StartsWith("914out:")).ToList();
        if (stash.Count > 0)
        {
            float sx0 = stash.Min(q => q.x) - 0.6f, sx1 = stash.Max(q => q.x) + 0.6f, sz0 = stash.Min(q => q.z) - 0.6f, sz1 = stash.Max(q => q.z) + 0.6f;
            float sy = stash.Min(q => q.y);
            var shelfMat = Mat("Metal", C(0.45f, 0.47f, 0.5f));
            Box("914 Stash Shelf", env, new Vector3((sx0 + sx1) / 2f, sy - 0.1f, (sz0 + sz1) / 2f), new Vector3(sx1 - sx0, 0.2f, sz1 - sz0), shelfMat);
            // a low wall round it, so nothing rolls off
            Box("914 Stash Rim", env, new Vector3((sx0 + sx1) / 2f, sy + 0.2f, sz0), new Vector3(sx1 - sx0, 0.6f, 0.1f), shelfMat);
            Box("914 Stash Rim", env, new Vector3((sx0 + sx1) / 2f, sy + 0.2f, sz1), new Vector3(sx1 - sx0, 0.6f, 0.1f), shelfMat);
            Box("914 Stash Rim", env, new Vector3(sx0, sy + 0.2f, (sz0 + sz1) / 2f), new Vector3(0.1f, 0.6f, sz1 - sz0), shelfMat);
            Box("914 Stash Rim", env, new Vector3(sx1, sy + 0.2f, (sz0 + sz1) / 2f), new Vector3(0.1f, 0.6f, sz1 - sz0), shelfMat);
            s.stashY = sy + 1f;
        }

        // control panel: dial and buttons
        var panel = Child(t, "Controls");
        panel.localPosition = new Vector3(0, 0, -1.4f);
        Box("Stand", panel, new Vector3(0, 0.55f, 0), new Vector3(1.8f, 1.1f, 0.5f), iron);
        Box("Face", panel, new Vector3(0, 1.45f, 0.1f), new Vector3(1.8f, 0.8f, 0.1f), brass);
        Text("Settings", panel, new Vector3(0, 1.75f, 0.04f), new Vector2(1.7f, 0.15f), 0.6f, "ROUGH   COARSE   1:1   FINE   VERY FINE");
        var dial = Prim(PrimitiveType.Cylinder, "Dial", panel, new Vector3(0, 1.45f, 0.04f), new Vector3(0.35f, 0.02f, 0.35f), iron, false).transform;
        dial.localRotation = Quaternion.Euler(90f, 0, 0);
        var needlePivot = Child(panel, "Needle");
        needlePivot.localPosition = new Vector3(0, 1.45f, 0.02f);
        Box("Pointer", needlePivot, new Vector3(0, 0.12f, 0), new Vector3(0.03f, 0.24f, 0.01f), Unlit("Needle", C(0.9f, 0.1f, 0.05f)), false);
        s.dialNeedle = needlePivot;
        s.dialLabel = Text("Setting", panel, new Vector3(0, 1.2f, 0.04f), new Vector2(1f, 0.15f), 0.9f, "1:1");
        var btn = Mat("Button", C(0.15f, 0.35f, 0.6f));
        foreach (var ctl in new[] { ("<", "DialLeft", -0.65f), (">", "DialRight", 0.65f), ("REFINE", "Run", 0f) })
        {
            string label = ctl.Item1, evt = ctl.Item2;
            float x = ctl.Item3;
            var b = new GameObject("Button " + evt);
            b.transform.SetParent(panel, false);
            b.transform.localPosition = evt == "Run" ? new Vector3(0, 0.95f, 0.02f) : new Vector3(x, 1.45f, 0.02f);
            var size = evt == "Run" ? new Vector3(0.6f, 0.16f, 0.06f) : new Vector3(0.25f, 0.25f, 0.06f);
            b.AddComponent<BoxCollider>().size = size;
            Box("Visual", b.transform, Vector3.zero, size, evt == "Run" ? Mat("ButtonRed", C(0.65f, 0.12f, 0.1f)) : btn, false);
            Text("Label", b.transform, new Vector3(0, 0, -0.035f), new Vector2(size.x * 0.9f, size.y * 0.8f), 1f, label);
            var sb = Add<SCPButton>(b);
            sb.target = s;
            sb.eventName = evt;
            sb.click = Audio(b, "click", 0.5f, 6f);
            InteractText(sb, evt == "Run" ? "Refine" : (evt == "DialLeft" ? "Turn dial left" : "Turn dial right"));
        }
        Text("HowTo", panel, new Vector3(0, 0.62f, -0.26f), new Vector2(1.7f, 0.5f), 0.55f,
             "1. Put something in the <b>INTAKE</b> booth (left)\n2. Pick a setting with < and >\n3. Press <b>ACTIVATE</b>\n4. Collect it from <b>OUTPUT</b> (right)");

        // the big red ACTIVATE button, on its own post beside the controls
        var post = Child(t, "Activate Button");
        post.localPosition = new Vector3(1.55f, 0, -1.45f);
        var stripe = Mat("HazardYellow", C(0.95f, 0.78f, 0.1f));
        Box("Post", post, new Vector3(0, 0.5f, 0), new Vector3(0.36f, 1.0f, 0.36f), iron);
        Box("PostBand", post, new Vector3(0, 0.85f, 0), new Vector3(0.37f, 0.08f, 0.37f), stripe, false);
        Box("Top", post, new Vector3(0, 1.02f, 0), new Vector3(0.46f, 0.04f, 0.46f), stripe, false);
        var big = new GameObject("Button Run");
        big.transform.SetParent(post, false);
        big.transform.localPosition = new Vector3(0, 1.1f, 0);
        big.AddComponent<BoxCollider>().size = new Vector3(0.34f, 0.16f, 0.34f);
        Prim(PrimitiveType.Cylinder, "Mushroom", big.transform, new Vector3(0, 0.02f, 0), new Vector3(0.3f, 0.05f, 0.3f), Unlit("ButtonRedGlow", C(0.85f, 0.1f, 0.08f)), false);
        Prim(PrimitiveType.Cylinder, "Stem", big.transform, new Vector3(0, -0.04f, 0), new Vector3(0.14f, 0.04f, 0.14f), iron, false);
        var lab = Text("Label", post, new Vector3(0, 0.7f, -0.19f), new Vector2(0.34f, 0.12f), 0.6f, "<b>ACTIVATE</b>");
        lab.color = new Color(0.95f, 0.78f, 0.1f);
        var bb = Add<SCPButton>(big);
        bb.target = s;
        bb.eventName = "Run";
        bb.click = Audio(big, "click", 0.7f, 8f);
        InteractText(bb, "Activate SCP-914");
    }

    static void Build500(Transform t)
    {
        Prim(PrimitiveType.Cylinder, "Pedestal", t, new Vector3(0, 0.5f, 0), new Vector3(0.6f, 0.5f, 0.6f), Mat("Pedestal", C(0.75f, 0.75f, 0.78f)), true);
        var jar = Child(t, "Pill Bottle");
        jar.localPosition = new Vector3(0.12f, 1.0f, 0.1f);
        Vector3 jarSize;
        if (!ItemModel(jar, "pillbottle", out jarSize))
        {
            Object.DestroyImmediate(jar.gameObject);
            Prim(PrimitiveType.Cylinder, "Jar", t, new Vector3(0.12f, 1.1f, 0.1f), new Vector3(0.16f, 0.1f, 0.16f), glassMat, false);
            Prim(PrimitiveType.Cylinder, "Lid", t, new Vector3(0.12f, 1.21f, 0.1f), new Vector3(0.17f, 0.012f, 0.17f), Mat("Lid", C(0.8f, 0.1f, 0.1f)), false);
            for (int i = 0; i < 6; i++)
                Prim(PrimitiveType.Capsule, "Pill", t, new Vector3(0.08f + 0.02f * i, 1.03f, 0.08f + 0.01f * (i % 3)), new Vector3(0.025f, 0.02f, 0.025f), Unlit("Pill", C(0.85f, 0.08f, 0.08f)), false);
        }
        var pt = Place("SCP-500 Pill", props, t.position.x - 0.12f, t.position.y, t.position.z - 0.08f, 0);
        BuildItem(pt, "pill", t.position.y + 1.0f);
    }

    static string CreditsText()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<b>SCP FOUNDATION - SITE PHOENIX (fan-made)</b>\n<size=70%>");
        sb.Append("Report as staff or Class-D at the console. Your role is your door clearance. SCPs breach at random; ");
        sb.Append("outside each chamber you only get the SCP's number and class: work out the rest. Running gets you heard by SCP-939. Don't look at SCP-096's face.\n\n");
        sb.Append("Based on the SCP Foundation (scpwiki.com), licensed CC BY-SA 3.0:\n");
        sb.Append(string.Join(",  ", L.scps.OrderBy(s => s.id.EndsWith("-J") ? 1 : 0).ThenBy(s => int.TryParse(s.id.Replace("-J", ""), out int n) ? n : 99999).Select(s => "SCP-" + s.id + " \"" + s.title + "\"")));
        sb.Append("\nEach one's article: scp-wiki.wikidot.com/scp-<number> (e.g. scp-wiki.wikidot.com/scp-173).\n");
        sb.Append("Authors of each article are listed on its page. This world and its derived content are shared under CC BY-SA 3.0.");
        var mc = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/model_credits.json");
        if (mc != null)
        {
            var list = JsonUtility.FromJson<ModelCredits>(mc.text);
            if (list?.models != null && list.models.Length > 0)
            {
                sb.Append("\n\n3D models from Sketchfab (sketchfab.com), used under their Creative Commons licences, rescaled and reduced for Quest:\n");
                sb.Append(string.Join(";  ", list.models.Select(m => "SCP-" + m.id + ": \"" + m.name + "\" by " + m.author + " (" + m.license + ")")));
            }
        }
        sb.Append("</size>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ systems

    /// <summary>The breach siren plays from ceiling speakers spread through the site (about one every 18 m on
    /// each floor), so you hear it from the nearest speaker, not inside your head.</summary>
    static AudioSource[] BuildSirenSpeakers(Transform parent)
    {
        var picked = new List<Vector3>();
        foreach (var r in L.rooms.OrderByDescending(r => (r.x1 - r.x0) * (r.z1 - r.z0)))
        {
            if (r.zone == "PD" || r.zone == "INTAKE" || r.zone == "D1499" || r.zone == "D002" || r.zone == "D106J") continue;   // other dimensions
            var c = new Vector3((r.x0 + r.x1) / 2f, r.y + r.h - 0.3f, (r.z0 + r.z1) / 2f);
            bool near = false;
            foreach (var q in picked)
                if (Mathf.Abs(q.y - c.y) < 3f && new Vector2(q.x - c.x, q.z - c.z).magnitude < 18f) { near = true; break; }
            if (!near) picked.Add(c);
        }
        var list = new List<AudioSource>();
        var grille = Mat("SirenGrille", C(0.15f, 0.15f, 0.16f));
        for (int i = 0; i < picked.Count; i++)
        {
            var sp = Child(parent, "Siren " + i);
            sp.position = picked[i];
            Box("Grille", sp, new Vector3(0, 0.27f, 0), new Vector3(0.3f, 0.04f, 0.3f), grille, false);
            var a = Audio(sp.gameObject, "siren", 0.35f, 22f, true);
            a.priority = 200;      // the SCPs' own sounds win if too many voices play at once
            list.Add(a);
        }
        return list.ToArray();
    }

    static void BuildSystems()
    {
        var sys = Child(root, "Systems");
        var fgo = Child(sys, "Facility").gameObject;
        facility = Add<SCPFacility>(fgo);
        facility.lampMaterial = lampMat;
        facility.sirens = BuildSirenSpeakers(Child(fgo.transform, "Siren Speakers"));

        nav = Add<SCPNav>(Child(sys, "Nav").gameObject);
        nav.roomX0 = L.rooms.Select(r => r.x0).ToArray();
        nav.roomZ0 = L.rooms.Select(r => r.z0).ToArray();
        nav.roomX1 = L.rooms.Select(r => r.x1).ToArray();
        nav.roomZ1 = L.rooms.Select(r => r.z1).ToArray();
        nav.roomY0 = L.rooms.Select(r => r.y).ToArray();
        nav.roomY1 = L.rooms.Select(r => r.y + r.h).ToArray();
        nav.roomName = L.rooms.Select(r => r.name).ToArray();
        nav.roomZone = L.rooms.Select(r => r.zone).ToArray();
        nav.nodeX = L.navX;
        nav.nodeZ = L.navZ;
        nav.nodeY = L.navY;
        nav.nodeRoom = L.navRoom;
        nav.adjStart = L.navStart;
        nav.adj = L.navAdj;

        var pgo = Child(sys, "Local Player").gameObject;
        player = Add<SCPPlayer>(pgo);
        player.nav = nav;
        var hud = Child(pgo.transform, "HUD");
        player.hud = hud;
        // your own sounds come from right in front of your face (the HUD follows your head)
        player.deathSound = Audio(hud.gameObject, "death", 0.7f, 5f);
        player.stingSound = Audio(Child(hud, "Sting").gameObject, "sting", 0.7f, 5f);
        player.hudText = Text("Message", hud, Vector3.zero, new Vector2(0.55f, 0.22f), 0.16f, "", hudFontMat);
        player.hudStatus = Text("Status", hud, new Vector3(0, -0.14f, 0), new Vector2(0.55f, 0.05f), 0.12f, "", hudFontMat);
        var tl = Child(pgo.transform, "Tether Line").gameObject.AddComponent<LineRenderer>();
        tl.sharedMaterial = Unlit("TetherLineLit", C(0.95f, 0.75f, 0.1f));
        tl.useWorldSpace = true;
        tl.positionCount = 3;
        tl.startWidth = tl.endWidth = 0.025f;
        tl.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tl.receiveShadows = false;
        tl.enabled = false;
        player.tetherLine = tl;
        player.hudTask = Text("Task", hud, new Vector3(0, -0.205f, 0), new Vector2(0.6f, 0.07f), 0.09f, "", hudFontMat);
        var dgo = Child(sys, "Duty").gameObject;
        duty = Add<SCPDuty>(dgo);
        duty.doneSound = Audio(Child(hud, "Task Beep").gameObject, "beep", 0.5f, 5f);
        foreach (var tx in new[] { player.hudText, player.hudStatus, player.hudTask })
        {
            tx.fontSizeMin = 0.01f;
            tx.outlineWidth = 0.2f;
        }
        hud.gameObject.SetActive(false);
    }

    static void Wire()
    {
        facility.player = player;
        facility.entities = entities.Values.OrderBy(e => e.scpId).ToArray();
        facility.doors = doors.ToArray();
        facility.cellBlockDoors = cellBlockDoors.ToArray();
        facility.cards = cards.ToArray();
        facility.items = items.ToArray();
        facility.guns = guns.ToArray();
        facility.cap = items.FirstOrDefault(i => i.itemType == "cap");
        // the SCP role's roster: one slot per player who chose it (VRChat instances hold up to 80 or so)
        var badgeRoot = Child(facility.transform, "SCP Role Roster");
        var badges = new List<SCPBadge>();
        for (int i = 0; i < 40; i++)
        {
            var b = Add<SCPBadge>(Child(badgeRoot, "Slot " + i).gameObject);
            b.facility = facility;
            badges.Add(b);
        }
        facility.badges = badges.ToArray();
        foreach (var g in guns) { g.facility = facility; g.net.facility = facility; }
        player.maskArrive = maskArrive;
        player.livingArrive = livingArrive;
        player.cookoutArrive = cookoutArrive;
        facility.boards = boards.ToArray();
        player.facility = facility;
        player.lobbySpawn = lobbySpawn;
        player.roleSpawns = roleSpawns;
        player.medicalSpawn = medicalSpawn;
        player.classDSpawns = classDSpawns.ToArray();
        player.pocketArrive = pocketArrive;
        player.pocketEscape = pocketEscape;
        foreach (var d in doors) d.facility = facility;
        foreach (var c in cards) c.facility = facility;
        foreach (var i in items) i.facility = facility;
        foreach (var o in objects)
        {
            o.facility = facility;
            o.cellDoor = cellDoorsByScp.TryGetValue(o.scpId, out var od) && od.Count > 0 ? od[0] : null;
        }
        var feed = objects.FirstOrDefault(o => o.scpId == "895");
        foreach (var c in cameras) c.hazard = feed != null ? feed.transform : null;
        foreach (var x in pocketExits) x.player = player;
        foreach (var x in tethers) x.player = player;
        if (scp914 != null)
        {
            scp914.facility = facility;
            scp914.pool = pool914.ToArray();
            scp914.poolKey = pool914Key.ToArray();
        }
        if (tree038 != null) tree038.facility = facility;
        foreach (var kv in entities)
        {
            var e = kv.Value;
            e.facility = facility;
            e.nav = nav;
            e.cellDoors = cellDoorsByScp.TryGetValue(kv.Key, out var cd) ? cd.ToArray() : new SCPDoor[0];
            e.statusLabels = scpLabels.TryGetValue(kv.Key, out var labels) ? labels.ToArray() : new TextMeshPro[0];
        }
        foreach (var kv in lifts)
        {
            kv.Value.Item1.dest = lifts.TryGetValue(kv.Value.Item2, out var other) ? other.Item1 : null;
            kv.Value.Item1.facility = facility;
        }
        facility.lifts = lifts.Values.Select(v => v.Item1).ToArray();
        facility.mainLift = mainLifts.Values.FirstOrDefault();
        facility.powerScreens = powerScreens.ToArray();
        facility.duty = duty;
        nav.facility = facility;
        nav.nodeLift = L.navLift;
        duty.player = player;
        duty.facility = facility;
        duty.jobs = jobs.Select(j => j.job).ToArray();
        var nextIds = new HashSet<string>(jobs.Where(j => !string.IsNullOrEmpty(j.next)).Select(j => j.next));
        foreach (var j in jobs)
        {
            j.job.duty = duty;
            j.job.firstStep = !nextIds.Contains(j.id);
            j.job.next = string.IsNullOrEmpty(j.next) ? null : jobs.First(o => o.id == j.next).job;
        }
        foreach (var kv in mainLifts)
        {
            var ml = kv.Value;
            ml.facility = facility;
            var ld = liftDoors.TryGetValue(kv.Key, out var l) ? l.OrderBy(d => d.transform.position.y).ToList() : new List<SCPDoor>();
            if (ld.Count > 0) { ml.doorLow = ld[0]; ld[0].lift = ml; ld[0].liftFloor = 0; }
            if (ld.Count > 1) { ml.doorHigh = ld[ld.Count - 1]; ld[ld.Count - 1].lift = ml; ld[ld.Count - 1].liftFloor = 1; ml.doorHigh.isOpen = true; }
            var disps = new List<TextMeshPro>();
            foreach (var lc in liftCalls)
            {
                SCPButton b = lc.b; string id = lc.lift; TextMeshPro disp = lc.display;
                if (id != kv.Key) continue;
                if (b != null) b.target = ml;
                if (disp != null) disps.Add(disp);
            }
            ml.displays = disps.ToArray();
        }
        foreach (var kp in keypads)
        {
            kp.facility = facility;
            kp.summon = entities.TryGetValue("2521", out var e2521) ? e2521 : null;
        }
        foreach (var pb in pendingButtons)
        {
            SCPButton b = pb.Item1;
            string target = pb.Item2;
            if (target == "facility" || target == "prison") b.target = facility;
            else if (target == "player") b.target = player;
            else if (target == "duty") b.target = duty;
            else if (target.StartsWith("scp:") && entities.TryGetValue(target.Substring(4), out var e)) b.target = e;
            else if (target.StartsWith("obj:") && objects.Any(o => o.scpId == target.Substring(4))) b.target = objects.First(o => o.scpId == target.Substring(4));
            else Debug.LogWarning("SCP Foundation: button target not found: " + target);
        }
    }

    static void SetupScene()
    {
        var desc = Object.FindObjectOfType<VRCSceneDescriptor>();
        if (desc == null) desc = new GameObject("VRCWorld").AddComponent<VRCSceneDescriptor>();
        desc.spawns = new[] { lobbySpawn };
        desc.RespawnHeightY = -150f;   // the deepest sub-level is far below the surface
        var camGo = new GameObject("ReferenceCamera");
        camGo.transform.SetParent(root, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 66f;      // the fog is solid by 62 m: nothing past it needs drawing
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.035f, 0.03f, 0.026f);
        cam.enabled = false;
        desc.ReferenceCamera = camGo;
        EditorUtility.SetDirty(desc);

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.035f, 0.03f, 0.026f);     // a dim, dusty, warm haze
        RenderSettings.fogStartDistance = 15f;
        RenderSettings.fogEndDistance = 62f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.6f, 0.6f, 0.6f);
        RenderSettings.skybox = null;
        foreach (var l in Object.FindObjectsOfType<Light>()) if (l.type == LightType.Directional) l.enabled = false;
    }

    static void MarkStatic(Transform t)
    {
        foreach (var tr in t.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic |
                                                                  StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
    }

    /// <summary>
    /// Performance: the building is made of tens of thousands of little boxes, each its own renderer, which is far too
    /// many to cull and draw. Each room (and each other piece of the environment) gets its renderers merged into one
    /// mesh per material. Colliders stay where they were; only the drawing moves into the merged meshes.
    /// </summary>
    static void CombineStatic(Transform envRoot)
    {
        int before = 0, after = 0;
        foreach (Transform group in envRoot.Cast<Transform>().ToList())
        {
            var byMat = new Dictionary<Material, List<MeshFilter>>();
            foreach (var mf in group.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mf.sharedMesh == null || mr.sharedMaterials.Length != 1 || mr.sharedMaterial == null) continue;
                if (mf.GetComponent<TMP_Text>() != null || mf.GetComponentInParent<UdonSharpBehaviour>() != null) continue;
                if (!byMat.TryGetValue(mr.sharedMaterial, out var list)) byMat[mr.sharedMaterial] = list = new List<MeshFilter>();
                list.Add(mf);
            }
            foreach (var kv in byMat)
            {
                var list = kv.Value;
                before += list.Count;
                if (list.Count < 2) { after += list.Count; continue; }
                // chunks small enough for 16-bit indices (works everywhere, Quest included)
                int start = 0;
                while (start < list.Count)
                {
                    var ci = new List<CombineInstance>();
                    int verts = 0, i = start;
                    for (; i < list.Count; i++)
                    {
                        int v = list[i].sharedMesh.vertexCount;
                        if (ci.Count > 0 && verts + v > 64000) break;
                        verts += v;
                        ci.Add(new CombineInstance { mesh = list[i].sharedMesh, subMeshIndex = 0, transform = group.worldToLocalMatrix * list[i].transform.localToWorldMatrix });
                    }
                    var mesh = new Mesh { name = group.name + " " + kv.Key.name };
                    mesh.CombineMeshes(ci.ToArray(), true, true);
                    var go = new GameObject("Merged " + kv.Key.name);
                    go.transform.SetParent(group, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = kv.Key;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    var band = BandAt(r.bounds.center);
                    if (band != null) go.transform.SetParent(band.t, true);       // culled with its floor (SCPCuller)
                    after++;
                    for (int k = start; k < i; k++)
                    {
                        var src = list[k].gameObject;
                        Object.DestroyImmediate(src.GetComponent<MeshRenderer>());
                        Object.DestroyImmediate(src.GetComponent<MeshFilter>());
                        // nothing left on it (no collider, no children): remove it altogether
                        if (src.transform.childCount == 0 && src.GetComponents<Component>().Length == 1) Object.DestroyImmediate(src);
                    }
                    start = i;
                }
            }
        }
        Debug.Log("SCP Foundation: merged " + before + " environment renderers into " + after + ".");
    }

    // ------------------------------------------------------------------ floor bands (SCPCuller) and merging the loose props

    class FloorBand { public string key; public float y0 = 1e9f, y1 = -1e9f, x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f; public Transform t; }
    static Dictionary<string, FloorBand> bands;
    static Transform culledRoot;

    /// <summary>A storey of a zone; the tall rooms (stair towers, the main lift shaft) are bands of their own.</summary>
    static string BandKey(Room r) => r.h > 9f ? "Tall " + r.id : r.zone + " " + Mathf.RoundToInt(r.y);

    static void MakeBands()
    {
        bands = new Dictionary<string, FloorBand>();
        culledRoot = Child(root, "Culled By Floor");
        foreach (var r in L.rooms)
        {
            string k = BandKey(r);
            if (!bands.TryGetValue(k, out var b)) bands[k] = b = new FloorBand { key = k, t = Child(culledRoot, k) };
            b.y0 = Mathf.Min(b.y0, r.y); b.y1 = Mathf.Max(b.y1, r.y + r.h);
            b.x0 = Mathf.Min(b.x0, r.x0); b.z0 = Mathf.Min(b.z0, r.z0); b.x1 = Mathf.Max(b.x1, r.x1); b.z1 = Mathf.Max(b.z1, r.z1);
        }
    }

    /// <summary>The band of the smallest room holding a point (null: outside every room, so never culled).</summary>
    static FloorBand BandAt(Vector3 p)
    {
        Room best = null;
        float bestV = float.MaxValue;
        foreach (var r in L.rooms)
        {
            if (p.x < r.x0 - 0.3f || p.x > r.x1 + 0.3f || p.z < r.z0 - 0.3f || p.z > r.z1 + 0.3f) continue;
            if (p.y < r.y - 0.6f || p.y > r.y + r.h + 0.6f) continue;
            float v = (r.x1 - r.x0) * (r.z1 - r.z0) * r.h;
            if (v < bestV) { bestV = v; best = r; }
        }
        return best == null ? null : bands[BandKey(best)];
    }

    /// <summary>Every Transform, GameObject and Renderer a script holds: those it moves, shows, hides or recolours.</summary>
    static HashSet<Object> ScriptRefs()
    {
        var set = new HashSet<Object>();
        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true))
        {
            var it = new SerializedObject(b).GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.name.StartsWith("m_") || it.name.StartsWith("_udonSharp")) continue;
                var o = it.objectReferenceValue;
                if (o is Transform || o is GameObject || o is Renderer || o is MeshFilter) set.Add(o);
            }
        }
        return set;
    }

    /// <summary>True if a renderer must stay its own object: a script holds it or one of its parents, or it's part of
    /// something that moves (an SCP, an item, a gun, a pickup, a physics object).</summary>
    static bool Pinned(Transform t, HashSet<Object> refs)
    {
        if (t.GetComponent<UdonSharpBehaviour>() != null || t.GetComponent<TMP_Text>() != null) return true;
        for (var x = t; x != null && x != root; x = x.parent)
        {
            if (refs.Contains(x) || refs.Contains(x.gameObject)) return true;
            foreach (var c in x.GetComponents<Component>())
                if (c != null && (refs.Contains(c) || c is Rigidbody || c is Animator || c is VRC_Pickup || c is VRCObjectSync
                                  || c is SCPEntity || c is SCPItem || c is SCPKeycard || c is SCPGun || c is SCPGunNet)) return true;
        }
        return false;
    }

    /// <summary>
    /// Performance: the props (furniture, signs' backing plates, door frames, the contained SCPs' models...) are each
    /// made of several little boxes, all separate renderers. Everything no script touches is merged, per floor band,
    /// 24 m square and material, into one mesh. Colliders and scripts stay where they were.
    /// </summary>
    static void CombineLoose(HashSet<Object> refs)
    {
        var groups = new Dictionary<string, List<MeshFilter>>();
        var mats = new Dictionary<string, Material>();
        var where = new Dictionary<string, FloorBand>();
        foreach (Transform top in root.Cast<Transform>().ToList())
        {
            if (top == env || top == culledRoot) continue;
            foreach (var mf in top.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mf.sharedMesh == null || !mf.sharedMesh.isReadable || mr.sharedMaterials.Length != 1 || mr.sharedMaterial == null) continue;
                if (!mf.gameObject.activeInHierarchy || Pinned(mf.transform, refs)) continue;
                if (mr.sharedMaterial.renderQueue >= 2450) continue;      // see-through: merged, it couldn't be sorted back to front
                var c = mr.bounds.center;
                var band = BandAt(c);
                string key = (band != null ? band.key : "-") + "|" + Mathf.FloorToInt(c.x / 24f) + "," + Mathf.FloorToInt(c.z / 24f) + "|" + mr.sharedMaterial.GetInstanceID();
                if (!groups.TryGetValue(key, out var list)) { groups[key] = list = new List<MeshFilter>(); mats[key] = mr.sharedMaterial; where[key] = band; }
                list.Add(mf);
            }
        }
        var always = Child(culledRoot, "Always Shown");
        int before = 0, after = 0;
        foreach (var kv in groups)
        {
            var list = kv.Value;
            before += list.Count;
            if (list.Count < 2) { after += list.Count; continue; }
            var parent = where[kv.Key] != null ? where[kv.Key].t : always;
            int start = 0;
            while (start < list.Count)
            {
                var ci = new List<CombineInstance>();
                int verts = 0, i = start;
                for (; i < list.Count; i++)
                {
                    int v = list[i].sharedMesh.vertexCount;
                    if (ci.Count > 0 && verts + v > 64000) break;
                    verts += v;
                    ci.Add(new CombineInstance { mesh = list[i].sharedMesh, subMeshIndex = 0, transform = parent.worldToLocalMatrix * list[i].transform.localToWorldMatrix });
                }
                var mesh = new Mesh { name = "Props " + kv.Key };
                mesh.CombineMeshes(ci.ToArray(), true, true);
                var go = new GameObject("Merged Props " + mats[kv.Key].name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mats[kv.Key];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                after++;
                for (int k = start; k < i; k++)
                {
                    var src = list[k].gameObject;
                    Object.DestroyImmediate(src.GetComponent<MeshRenderer>());
                    Object.DestroyImmediate(src.GetComponent<MeshFilter>());
                    if (src.transform.childCount == 0 && src.GetComponents<Component>().Length == 1) Object.DestroyImmediate(src);
                }
                start = i;
            }
        }
        Debug.Log("SCP Foundation: merged " + before + " prop renderers into " + after + ".");
    }

    /// <summary>The floor-band culler (SCPCuller): one entry per band that ended up with something in it.</summary>
    /// <summary>Renderers that stay their own objects but never leave their floor: the culler hides them with it.</summary>
    static Dictionary<FloorBand, List<Renderer>> LooseByBand(HashSet<Object> refs)
    {
        var res = new Dictionary<FloorBand, List<Renderer>>();
        foreach (Transform top in root.Cast<Transform>().ToList())
        {
            if (top == env || top == culledRoot || top.name == "Systems") continue;
            foreach (var r in top.GetComponentsInChildren<Renderer>(true))
            {
                if (r is LineRenderer || r.GetType().Name == "TrailRenderer" || refs.Contains(r)) continue;     // a script switches it on and off
                bool moves = false;
                for (var x = r.transform; x != null && x != root && !moves; x = x.parent)
                    foreach (var c in x.GetComponents<Component>())
                        if (c != null && (c is Rigidbody || c is VRC_Pickup || c is VRCObjectSync || c is SCPEntity || c is SCPItem
                                          || c is SCPKeycard || c is SCPGun || c is SCPGunNet || c is SCPPlayer || c is SCPMainLift || c is SCPLift)) { moves = true; break; }
                if (moves) continue;
                var band = BandAt(r.bounds.center);
                if (band == null) continue;
                if (!res.TryGetValue(band, out var list)) res[band] = list = new List<Renderer>();
                list.Add(r);
            }
        }
        return res;
    }

    static void BuildCuller()
    {
        var loose = LooseByBand(ScriptRefs());
        var used = bands.Values.Where(b => b.t.childCount > 0 || loose.ContainsKey(b)).ToList();
        foreach (var b in bands.Values.Where(b => !used.Contains(b)).ToList()) Object.DestroyImmediate(b.t.gameObject);
        var c = Add<SCPCuller>(Child(root.Find("Systems"), "Floor Culler").gameObject);
        var rl = new List<Renderer>();
        var rs = new List<int>();
        var re = new List<int>();
        foreach (var b in used)
        {
            rs.Add(rl.Count);
            if (loose.TryGetValue(b, out var list)) rl.AddRange(list);
            re.Add(rl.Count);
        }
        c.rends = rl.ToArray();
        c.rStart = rs.ToArray();
        c.rEnd = re.ToArray();
        Debug.Log("SCP Foundation: the culler also hides " + rl.Count + " loose renderers with their floors.");
        c.groups = used.Select(b => b.t.gameObject).ToArray();
        c.y0 = used.Select(b => b.y0).ToArray();
        c.y1 = used.Select(b => b.y1).ToArray();
        c.x0 = used.Select(b => b.x0).ToArray();
        c.z0 = used.Select(b => b.z0).ToArray();
        c.x1 = used.Select(b => b.x1).ToArray();
        c.z1 = used.Select(b => b.z1).ToArray();
        Debug.Log("SCP Foundation: " + used.Count + " floor bands for the culler.");
    }

    [MenuItem("SCP Foundation/Bake Occlusion Culling (optional, faster world)", priority = 20)]
    static void BakeOcclusion()
    {
        if (GameObject.Find(RootName) == null)
        {
            EditorUtility.DisplayDialog("SCP Foundation", "Build the facility first (SCP Foundation > Build Facility).", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("SCP Foundation", "Bake occlusion culling? Unity then skips drawing whatever is behind walls and " +
                                         "on other floors. It can take several minutes. Rebake after every rebuild of the facility.", "Bake", "Cancel")) return;
        StaticOcclusionCulling.smallestOccluder = 2f;
        StaticOcclusionCulling.smallestHole = 0.25f;
        StaticOcclusionCulling.backfaceThreshold = 100f;
        StaticOcclusionCulling.Compute();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("SCP Foundation", "Occlusion culling is baked. Save the scene before you upload.", "OK");
    }

    // ------------------------------------------------------------------ UdonSharp glue (reflection keeps this working across U# versions)

    internal static readonly string[] Scripts = { "SCPFacility", "SCPEntity", "SCPDoor", "SCPKeycard", "SCPItem", "SCPPlayer",
                                                  "SCPNav", "SCPButton", "SCPKeypad", "SCPLift", "SCPMainLift", "SCP914", "SCP038", "SCPBadge", "SCPPocketExit", "SCPTether", "SCPCuller", "SCPObject", "SCPGun", "SCPGunNet", "SCPDuty", "SCPJob" };

    /// <summary>Makes the U# program asset for each script. created = true when any were new (they compile first).</summary>
    internal static bool EnsureProgramAssets(out bool created)
    {
        created = false;
        foreach (var s in Scripts)
        {
            string asset = Root + "/Scripts/" + s + ".asset";
            if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(asset) != null) continue;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/Scripts/" + s + ".cs");
            if (script == null) { Debug.LogError("SCP Foundation: missing script " + s); return false; }
            var pa = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            pa.sourceCsScript = script;
            AssetDatabase.CreateAsset(pa, asset);
            created = true;
        }
        if (created)
        {
            AssetDatabase.SaveAssets();
            var m = typeof(UdonSharpProgramAsset).GetMethod("CompileAllCsPrograms", BindingFlags.Public | BindingFlags.Static);
            if (m != null) m.Invoke(null, m.GetParameters().Select(p => p.ParameterType == typeof(bool) ? (object)true : p.DefaultValue).ToArray());
        }
        return true;
    }

    static Type EditorUtil => FindAnyType("UdonSharpEditor.UdonSharpEditorUtility");

    static Type FindAnyType(string full) => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType(full)).FirstOrDefault(t => t != null);

    static void Setup(UdonSharpBehaviour b)
    {
        var m = EditorUtil?.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(x => x.Name == "RunBehaviourSetup");
        if (m == null) return;
        var ps = m.GetParameters();
        var args = new object[ps.Length];
        args[0] = b;
        for (int i = 1; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
        m.Invoke(null, args);
    }

    static VRC.Udon.UdonBehaviour Backing(UdonSharpBehaviour b)
    {
        var m = EditorUtil?.GetMethod("GetBackingUdonBehaviour", BindingFlags.Public | BindingFlags.Static);
        return m?.Invoke(null, new object[] { b }) as VRC.Udon.UdonBehaviour;
    }

    static void Sync(UdonSharpBehaviour b)
    {
        var m = EditorUtil?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(x => x.Name == "CopyProxyToUdon" && x.GetParameters().Length >= 1);
        if (m != null)
        {
            var ps = m.GetParameters();
            var args = new object[ps.Length];
            args[0] = b;
            for (int i = 1; i < ps.Length; i++) args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
            m.Invoke(null, args);
        }
        EditorUtility.SetDirty(b);
        var u = Backing(b);
        if (u != null) EditorUtility.SetDirty(u);
    }
}
#endif
