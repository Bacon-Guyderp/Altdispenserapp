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
/// Pinecrest Lodge > Build World. Builds the whole resort into the open scene from code:
/// the four-floor lodge, the indoor water park with its pools, fort and slides, the
/// seasonal outdoor lagoon, the attractions, restaurants, shops and sample suites.
/// Re-run it any time; it replaces the previous "Pinecrest Lodge" root object.
///
/// Coordinates are metres. +X is east, +Z is north (toward the water park), +Y is up.
/// The lodge front (south wall of the lobby building) is Z = 0. Level 1 (the water park
/// level, with every attraction) is Y = 0, Level 2 (lobby) is Y = 5, Levels 3 and 4 are Y = 10 and 15.
/// </summary>
public static partial class LodgeWorldBuilder
{
    public const string Root = "Assets/PinecrestLodge";
    const string Gen = Root + "/Generated";
    public const string RootName = "Pinecrest Lodge";

    public const float L1 = 0f, L2 = 5f, L3 = 10f, L4 = 15f;

    // shared while building
    static Transform root;
    static LodgeMesh S, D, G, Tb;        // structure (walk on it), decor, glow, slide tubes
    static Material mLit, mTube, mGlow, mWater, mRiver, mWave, mCurtain, mSky, fontMat;
    static List<GameObject> lateObjects;

    [MenuItem("Pinecrest Lodge/Build World", priority = 10)]
    static void BuildMenu() => Build(false);

    /// <summary>Builds the world into the open scene. Returns false if a prerequisite is missing.</summary>
    public static bool Build(bool quiet)
    {
        if (TMP_Settings.defaultFontAsset == null)
        {
            EditorUtility.DisplayDialog(RootName, "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
            return false;
        }
        if (!EnsureProgramAssets(out _)) return false;

        Directory.CreateDirectory(Gen);
        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build " + RootName);

        S = new LodgeMesh(); D = new LodgeMesh(); G = new LodgeMesh(); Tb = new LodgeMesh();
        groups.Clear();
        sharedMeshes.Clear();
        slideCount = venueCount = suiteCount = 0;
        lateObjects = new List<GameObject>();
        MakeMaterials();

        try
        {
            EditorUtility.DisplayProgressBar(RootName, "Grounds and lodge building", 0.1f);
            BuildGrounds();
            BuildLodge();
            EditorUtility.DisplayProgressBar(RootName, "Restaurants, shops and attractions", 0.3f);
            BuildVenues();
            BuildSuites();
            EditorUtility.DisplayProgressBar(RootName, "Water park", 0.5f);
            BuildWaterPark();
            EditorUtility.DisplayProgressBar(RootName, "Slides", 0.7f);
            BuildSlides();
            EditorUtility.DisplayProgressBar(RootName, "Lantern Quest and signs", 0.85f);
            BuildQuest();
            BuildDirectories();

            Emit("Structure", S, mLit, true);
            Emit("Decor", D, mLit, false);
            Emit("Glow", G, mGlow, false);
            Emit("SlideTubes", Tb, mTube, false);
            if (useClearWater) SetupWaterLighting();

            var spawn = new GameObject("Spawn").transform;
            spawn.SetParent(root, false);
            spawn.position = new Vector3(-5.5f, L2 + 0.05f, -5f);
            spawn.rotation = Quaternion.identity;
            SetupDescriptor(spawn);
            RenderSettings.skybox = mSky;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.75f, 0.75f, 0.75f);
            RenderSettings.fog = false;
        }
        finally { EditorUtility.ClearProgressBar(); }

        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true)) Sync(b);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        AssetDatabase.SaveAssets();
        if (!quiet)
            EditorUtility.DisplayDialog(RootName, "Built the lodge: " + slideCount + " rideable slides, " + venueCount +
                " restaurants, shops and attractions, and " + suiteCount + " sample suites.\n\nBuild & Test from the VRChat SDK panel to walk round it.", "OK");
        return true;
    }

    // ------------------------------------------------------------------ colours and materials

    public static Color Hex(string h)
    {
        ColorUtility.TryParseHtmlString(h.StartsWith("#") ? h : "#" + h, out var c);
        return c;
    }

    // palette
    static readonly Color cWood = Hex("8a5a33"), cWoodDark = Hex("5f3b1f"), cLog = Hex("9b6a3e"), cTimber = Hex("b98a52"),
        cStone = Hex("9a988e"), cStoneDark = Hex("6f6d66"), cWall = Hex("e9dcc3"), cWallWarm = Hex("d9c3a0"), cCarpet = Hex("6b2f2a"),
        cCarpet2 = Hex("2f4a3a"), cTile = Hex("d8cdb6"), cDeck = Hex("cdb894"), cPoolTile = Hex("8fd3ea"), cGrass = Hex("4f7d3a"),
        cAsphalt = Hex("3b3d40"), cConcrete = Hex("bdb7ab"), cRoof = Hex("4a3a2e"), cRoofGreen = Hex("2f4f3a"), cGlass = Hex("a8d3e6"),
        cWhite = Hex("f4f1ea"), cBlack = Hex("1b1d1f"), cRed = Hex("c8321f"), cOrange = Hex("ef6a1f"), cYellow = Hex("f2c230"),
        cGreen = Hex("2f8f45"), cBlue = Hex("1f6fb8"), cSky = Hex("4b8fd6"), cPurple = Hex("8a7a96"), cSlate = Hex("8d9aa6"),
        cPine = Hex("2c6e49"), cPineDark = Hex("1f5538"), cBark = Hex("6b4423"), cFabric = Hex("3d6b8f"), cSheet = Hex("f7f4ee"),
        cPillow = Hex("efe8da"), cSofa = Hex("5a6e4b"), cMetal = Hex("b7bec3");

    static void MakeMaterials()
    {
        var lit = Shader.Find("Pinecrest/Lit") ?? Shader.Find("VRChat/Mobile/Diffuse");
        mLit = Mat("Lit", lit, Color.white);
        mTube = Mat("Tube", lit, Color.white);
        if (mTube.HasProperty("_Cull")) mTube.SetFloat("_Cull", 0f);
        mGlow = Mat("Glow", lit, Color.white);
        if (mGlow.HasProperty("_Glow")) mGlow.SetFloat("_Glow", 1f);
        var water = Shader.Find("Pinecrest/Water");
        mWater = Mat("Water", water, new Color(0.12f, 0.55f, 0.85f, 0.55f));
        mRiver = Mat("River", water, new Color(0.1f, 0.5f, 0.8f, 0.6f));
        if (mRiver.HasProperty("_Flow")) mRiver.SetVector("_Flow", new Vector4(0.4f, 0.2f, 0, 0));
        mWave = Mat("WavePool", water, new Color(0.1f, 0.5f, 0.82f, 0.6f));
        if (mWave.HasProperty("_Wave")) mWave.SetFloat("_Wave", 0.35f);
        // Silent's Clear Water 2 (bundled in ThirdParty) on PC. Quest can't afford its grab pass and depth reads,
        // so an Android build keeps the light Pinecrest water: switch platform, then Build World again.
        var cw = Shader.Find(ClearWaterShader);
        useClearWater = cw != null && EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android;
        if (useClearWater)
        {
            mWater = ClearWater("ClearWater Pools", cw, 0.09f, new Vector2(0.22f, 0.52f), 0.6f, new Color(0.13f, 0.5f, 0.6f));
            mRiver = ClearWater("ClearWater River", cw, 0.1f, new Vector2(0.9f, 0.2f), 1.4f, new Color(0.12f, 0.46f, 0.58f));
            mWave = ClearWater("ClearWater Wave Pool", cw, 0.22f, new Vector2(0.05f, -0.9f), 1.2f, new Color(0.12f, 0.45f, 0.6f));
        }
        mCurtain = Mat("Curtain", Shader.Find("Pinecrest/Curtain"), new Color(0.9f, 0.97f, 1f, 0.75f));
        mSky = Mat("Sky", Shader.Find("Pinecrest/Sky"), Color.white);
        fontMat = FontMaterial();
        foreach (var m in new[] { mLit, mTube, mGlow, mWater, mRiver, mWave, mCurtain, mSky }) EditorUtility.SetDirty(m);
    }

    static Material Mat(string name, Shader shader, Color c)
    {
        string path = Gen + "/" + name + ".mat";
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(shader);
        m.shader = shader;
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        m.enableInstancing = true;
        if (isNew) AssetDatabase.CreateAsset(m, path);
        return m;
    }

    public const string ClearWaterShader = "Silent/Clear Water 2 Refractive E";
    static bool useClearWater;

    /// <summary>A Clear Water 2 material: two scrolling wave normal maps, shoreline foam and depth tint.</summary>
    static Material ClearWater(string name, Shader shader, float strength, Vector2 scroll, float speed, Color depthColour)
    {
        string dir = Root + "/ThirdParty/Clear Water/Assets/";
        var m = Mat(name, shader, Color.white);
        m.SetTexture("_Wave", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Water_N_A.png"));
        m.SetTexture("_Wave2", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Water_N_B.png"));
        m.SetTexture("_Foam", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Foam.png"));
        m.SetTextureScale("_Wave", new Vector2(0.1f, 0.1f));
        m.SetTextureScale("_Wave2", new Vector2(0.1f, 0.1f));
        m.SetColor("_Tint", new Color(0f, 0f, 0f, 0f));
        m.SetFloat("_Glossiness", 1f);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_IgnoreUVs", 1f);
        m.SetFloat("_IgnoreVertexColour", 1f);
        m.SetFloat("_IgnoreDepthBuffer", 0f);
        m.SetFloat("_WaveStrength", strength);
        m.SetFloat("_WaveScrollX", scroll.x);
        m.SetFloat("_WaveScrollY", scroll.y);
        m.SetFloat("_WaveScrollSpeed", speed);
        m.SetFloat("_Wave2Strength", strength * 1.1f);
        m.SetFloat("_Wave2ScrollX", -scroll.y * 0.6f + scroll.x * 0.5f);
        m.SetFloat("_Wave2ScrollY", scroll.x * 0.3f);
        m.SetFloat("_Wave2ScrollSpeed", speed * 0.3f);
        m.SetFloat("_WaveReflectionDistortion", 0.25f);
        m.SetColor("_FoamColour", Color.white);
        m.SetFloat("_FoamDensity", 1f);
        m.SetFloat("_FoamMax", 0.17f);
        m.SetFloat("_FoamMin", 1.08f);
        m.SetFloat("_FoamDistortion", 0.5f);
        m.SetFloat("_FoamScrollSpeed", 1f);
        m.SetFloat("_DepthNear", -80f);
        m.SetFloat("_DepthFar", 100f);
        m.SetColor("_DepthColour", depthColour);
        m.SetFloat("_DepthMultiply", 1f);
        m.SetFloat("_CullMode", 0f);   // seen from above and from under the water
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A water surface: tangents for the normal maps, the Water layer, and reflections.</summary>
    static GameObject EmitWater(string name, LodgeMesh mb, Material mat, Transform parent)
    {
        if (mb.VertexCount == 0) return null;
        var mesh = mb.ToMesh(name, true);
        string path = Gen + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = 4;   // Water
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        Quiet(r);
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
        go.isStatic = true;
        return go;
    }

    /// <summary>Clear Water reads the camera depth texture, which VRChat only renders when a directional light
    /// casts shadows. This sun lights only the Water layer, so it costs almost nothing and doesn't change
    /// the look of the vertex-lit lodge. A reflection probe over the water park gives the water something to reflect.</summary>
    static void SetupWaterLighting()
    {
        var sun = new GameObject("Sun (for water depth)");
        sun.transform.SetParent(root, false);
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        var l = sun.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = new Color(1f, 0.96f, 0.88f);
        l.intensity = 0.8f;
        l.shadows = LightShadows.Hard;
        l.cullingMask = 1 << 4;
        var probeGo = new GameObject("Water park reflections");
        probeGo.transform.SetParent(root, false);
        probeGo.transform.position = new Vector3(7f, 7f, 66f);
        var probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
        probe.size = new Vector3(100f, 28f, 84f);   // the main hall and its annex
        probe.boxProjection = true;
    }

    static Material FontMaterial()
    {
        string path = Gen + "/FontMobile.mat";
        var font = TMP_Settings.defaultFontAsset;
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(font.material); AssetDatabase.CreateAsset(m, path); }
        m.CopyPropertiesFromMaterial(font.material);
        var mobile = Shader.Find("TextMeshPro/Mobile/Distance Field");
        if (mobile != null) m.shader = mobile;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ objects

    static GameObject Emit(string name, LodgeMesh mb, Material mat, bool collide, Transform parent = null)
    {
        if (mb.VertexCount == 0) return null;
        var mesh = mb.ToMesh(name);
        string path = Gen + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var go = new GameObject(name);
        go.transform.SetParent(parent ?? root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        Quiet(r);
        if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        go.isStatic = true;
        return go;
    }

    static void Quiet(Renderer r)
    {
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    static readonly Dictionary<string, Transform> groups = new Dictionary<string, Transform>();

    /// <summary>An empty parent object. Top-level groups with the same name are shared.</summary>
    static Transform Group(string name, Transform parent = null)
    {
        if (parent == null && groups.TryGetValue(name, out var g) && g != null) return g;
        var t = new GameObject(name).transform;
        t.SetParent(parent ?? root, false);
        if (parent == null) groups[name] = t;
        return t;
    }

    /// <summary>A small mesh object of its own (moving parts, pickups, things that switch on and off).</summary>
    static GameObject Part(string name, Transform parent, Vector3 pos, LodgeMesh mb, Material mat, string meshName = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var mesh = mb.ToMesh(meshName ?? name);
        string path = Gen + "/" + (meshName ?? name).Replace(" ", "") + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null && meshName != null && sharedMeshes.Contains(path)) mesh = existing;
        else
        {
            if (existing != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            sharedMeshes.Add(path);
        }
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        Quiet(r);
        return go;
    }
    static readonly HashSet<string> sharedMeshes = new HashSet<string>();

    static TextMeshPro Text(string name, Transform parent, Vector3 pos, Vector3 facing, Vector2 size, float fontMax, string text, Color col)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent ?? root, false);
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(-facing, Vector3.up);
        t.fontSharedMaterial = fontMat;
        t.text = text;
        t.color = col;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = true;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.05f;
        t.fontSizeMax = fontMax;
        t.richText = true;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) Quiet(r);
        return t;
    }

    /// <summary>A wooden sign: a board at <paramref name="at"/> facing <paramref name="facing"/>, with a title and smaller text.</summary>
    static TextMeshPro Sign(Vector3 at, Vector3 facing, float w, float h, string title, string body, Color board, Color ink, float postFrom = float.NaN)
    {
        facing.y = 0;
        facing.Normalize();
        var rot = Quaternion.LookRotation(facing);
        D.Box(at, new Vector3(w + 0.15f, h + 0.15f, 0.08f), cWoodDark, rot);
        D.Box(at + facing * 0.03f, new Vector3(w, h, 0.04f), board, rot);
        if (!float.IsNaN(postFrom))
        {
            Vector3 side = Vector3.Cross(Vector3.up, facing) * (w * 0.5f - 0.1f);
            float bottom = at.y - h * 0.5f;
            Vector3 foot = new Vector3(at.x, (postFrom + bottom) * 0.5f, at.z);
            var size = new Vector3(0.12f, Mathf.Max(0.05f, bottom - postFrom), 0.12f);
            D.Box(foot + side, size, cWoodDark, rot);
            D.Box(foot - side, size, cWoodDark, rot);
        }
        string text = string.IsNullOrEmpty(body) ? "<b>" + title + "</b>" : "<b>" + title + "</b>\n<size=55%>" + body + "</size>";
        return Text("Sign " + title, Group("Signs"), at + facing * 0.06f, facing, new Vector2(w * 0.92f, h * 0.88f), h * 0.5f, text, ink);
    }

    static Transform Marker(string name, Vector3 pos, Vector3 facing, Transform parent = null)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent ?? root, false);
        t.position = pos;
        t.rotation = Quaternion.LookRotation(facing, Vector3.up);
        return t;
    }

    static T Behaviour<T>(GameObject go, string interactText = null, float proximity = 3f) where T : UdonSharpBehaviour
    {
        var b = go.AddComponent<T>();
        Setup(b);
        var udon = Backing(b);
        if (udon != null && interactText != null) { udon.interactText = interactText; udon.proximity = proximity; }
        return b;
    }

    /// <summary>A pressable button (a coloured block with a label) that runs a teleport.</summary>
    static GameObject TeleportButton(string label, Vector3 pos, Vector3 facing, Transform destination, Color col, Transform parent)
    {
        var go = new GameObject("Button " + label);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(-facing, Vector3.up);
        go.AddComponent<BoxCollider>().size = new Vector3(0.5f, 0.22f, 0.08f);
        D.Box(pos, new Vector3(0.5f, 0.22f, 0.08f), col, Quaternion.LookRotation(facing));
        Text("Label", go.transform, pos + facing * 0.05f, facing, new Vector2(0.48f, 0.2f), 0.12f, label, Color.white);
        var tp = Behaviour<LodgeTeleport>(go, label, 2.5f);
        tp.destination = destination;
        return go;
    }

    /// <summary>A throwable, synced pickup made from its own little mesh.</summary>
    static GameObject Pickup(string name, Transform parent, Vector3 pos, LodgeMesh mb, string meshName, Collider shape, float mass, string useText)
    {
        var go = Part(name, parent, pos, mb, mLit, meshName);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var p = go.AddComponent<VRCPickup>();
        p.InteractionText = useText;
        p.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        go.AddComponent<VRCObjectSync>();
        return go;
    }

    // ------------------------------------------------------------------ rides

    static int slideCount;
    public static int SlideCount => slideCount;

    /// <summary>Catmull-Rom spline through the points, resampled every <paramref name="step"/> metres.</summary>
    public static Vector3[] Spline(Vector3[] ctrl, float step = 0.5f)
    {
        var dense = new List<Vector3>();
        for (int i = 0; i < ctrl.Length - 1; i++)
        {
            Vector3 p0 = ctrl[Mathf.Max(i - 1, 0)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Mathf.Min(i + 2, ctrl.Length - 1)];
            int segs = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / (step * 0.5f)));
            for (int k = 0; k < segs; k++)
            {
                float t = k / (float)segs, t2 = t * t, t3 = t2 * t;
                dense.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        dense.Add(ctrl[ctrl.Length - 1]);
        return Resample(dense, step);
    }

    static Vector3[] Resample(List<Vector3> pts, float step)
    {
        var outp = new List<Vector3> { pts[0] };
        float carry = 0f;
        for (int i = 1; i < pts.Count; i++)
        {
            Vector3 a = pts[i - 1], b = pts[i];
            float seg = Vector3.Distance(a, b);
            while (carry + seg >= step)
            {
                float f = (step - carry) / seg;
                a = Vector3.Lerp(a, b, f);
                outp.Add(a);
                seg = Vector3.Distance(a, b);
                carry = 0f;
            }
            carry += seg;
        }
        if (Vector3.Distance(outp[outp.Count - 1], pts[pts.Count - 1]) > step * 0.3f) outp.Add(pts[pts.Count - 1]);
        return outp.ToArray();
    }

    /// <summary>A helix round (cx, cz): <paramref name="turns"/> turns from y0 down to y1.</summary>
    public static Vector3[] Helix(float cx, float cz, float r, float y0, float y1, float turns, float startDeg, bool clockwise)
    {
        int n = Mathf.Max(8, Mathf.CeilToInt(turns * 2f * Mathf.PI * r / 0.5f));
        var p = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float f = i / (float)n;
            float a = (startDeg * Mathf.Deg2Rad) + (clockwise ? -1f : 1f) * f * turns * 2f * Mathf.PI;
            p[i] = new Vector3(cx + Mathf.Cos(a) * r, Mathf.Lerp(y0, y1, f), cz + Mathf.Sin(a) * r);
        }
        return p;
    }

    public static Vector3[] Join(params Vector3[][] parts)
    {
        var l = new List<Vector3>();
        foreach (var p in parts)
            foreach (var q in p)
                if (l.Count == 0 || Vector3.Distance(l[l.Count - 1], q) > 0.05f) l.Add(q);
        return Resample(l, 0.5f);
    }

    /// <summary>A rideable slide or tube: draws the tube, its supports, and the moving seat.</summary>
    static LodgeRide Ride(string name, Vector3[] centre, float radius, Color col, Color? stripe, float arc, float speed,
                          Vector3 exitAt, Color seatCol, bool loop = false, float loopOffset = 0f, bool drawTube = true, bool supports = true)
    {
        if (drawTube)
        {
            Tb.Tube(centre, radius, col, 14, arc, stripe);
            if (supports)
                for (int i = 6; i < centre.Length; i += 14)
                {
                    Vector3 p = centre[i] + Vector3.down * radius;
                    float floor = p.y > L1 + 0.5f ? L1 : p.y;
                    if (p.y - floor > 1.2f) D.Cylinder(new Vector3(p.x, floor, p.z), 0.14f, p.y - floor, cWhite, 6, false);
                }
        }
        // riders sit low in the tube
        var ridePath = new Vector3[centre.Length];
        var along = new float[centre.Length];
        for (int i = 0; i < centre.Length; i++)
        {
            ridePath[i] = centre[i] + Vector3.down * (radius * 0.55f);
            if (i > 0) along[i] = along[i - 1] + Vector3.Distance(ridePath[i - 1], ridePath[i]);
        }

        var go = new GameObject(name);
        go.transform.SetParent(Group("Rides"), false);
        go.transform.position = ridePath[0];
        go.layer = 17;   // Walkthrough: you can press it, but it never shoves anyone
        go.AddComponent<BoxCollider>().size = new Vector3(1.1f, 0.6f, 1.4f);
        var seat = new LodgeMesh();
        seat.Lathe(Vector3.zero, new[] { 0.55f, 0.6f, 0.4f }, new[] { 0.25f, 0.05f, -0.1f }, seatCol, 14, false);
        seat.Disc(new Vector3(0, -0.05f, 0), 0.4f, seatCol * 0.8f, 12);
        var vis = Part("Tube", go.transform, go.transform.position, seat, mLit, "RideSeat" + ColorUtility.ToHtmlStringRGB(seatCol));
        vis.transform.localPosition = Vector3.zero;
        var enter = new GameObject("Seat").transform;
        enter.SetParent(go.transform, false);
        enter.localPosition = new Vector3(0, -0.05f, 0);
        var exit = Marker(name + " exit", exitAt, Vector3.forward, go.transform.parent);
        var st = go.AddComponent<VRCStation>();
        st.PlayerMobility = VRCStation.Mobility.ImmobilizeForVehicle;
        st.canUseStationFromStation = false;
        st.disableStationExit = !loop;
        st.seated = true;
        st.stationEnterPlayerLocation = enter;
        st.stationExitPlayerLocation = exit;
        var ride = Behaviour<LodgeRide>(go, loop ? "Hop in (jump to get out)" : "Ride " + name, 3f);
        ride.path = ridePath;
        ride.along = along;
        ride.speed = speed;
        ride.loop = loop;
        ride.loopOffset = loopOffset;
        ride.station = st;
        if (!loop) slideCount++;
        return ride;
    }

    // ------------------------------------------------------------------ scene descriptor

    static void SetupDescriptor(Transform spawn)
    {
        var desc = Object.FindObjectOfType<VRCSceneDescriptor>();
        if (desc == null)
        {
            var go = new GameObject("VRCWorld");
            desc = go.AddComponent<VRCSceneDescriptor>();
        }
        desc.spawns = new[] { spawn };
        desc.RespawnHeightY = -30f;
        var camGo = new GameObject("ReferenceCamera");
        camGo.transform.SetParent(root, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 900f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.enabled = false;
        desc.ReferenceCamera = camGo;
        EditorUtility.SetDirty(desc);
    }

    // ------------------------------------------------------------------ UdonSharp glue (reflection keeps this working across U# versions)

    static readonly string[] Scripts = { "LodgeRide", "LodgeSwim", "LodgeBucket", "LodgeTeleport", "LodgeQuest", "LodgeRune",
        "LodgeSluice", "LodgeSkee", "LodgeTickets", "LodgeReset", "LodgeToggle", "LodgeSchedule" };

    /// <summary>Makes the U# program asset for each script. <paramref name="created"/> is true when any were new:
    /// they then need compiling before behaviours that use them can be set up.</summary>
    internal static bool EnsureProgramAssets(out bool created)
    {
        created = false;
        foreach (var s in Scripts)
        {
            string asset = Root + "/Scripts/" + s + ".asset";
            if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(asset) != null) continue;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/Scripts/" + s + ".cs");
            if (script == null) { Debug.LogError(RootName + ": missing script " + s); return false; }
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
