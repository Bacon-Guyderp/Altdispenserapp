#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UdonSharp;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

/// <summary>
/// Rattlebone Manor: a separate world built from Fir Warning's parts (its skeletons, gags, voices and buttons), with no
/// trees in it at all. A mansion of small rooms on four floors (the basement, the ground floor, upstairs and the attic),
/// each room with a voiced skeleton host and two voiced gags, joined by a corridor on each floor and a stair tower at
/// the east end. Nine secret rooms hide behind a bookcase, a portrait, a grandfather clock, a mirror, a candlestick, a
/// fireplace, a suit of armour, a keypad and (the last one) another bookcase inside a secret room.
///
/// Everything comes from Data/mansion.txt (written by tools/mansion/gen.py from tools/mansion/rooms.py; see there for
/// the format). The n-th room's clips are Audio/Mansion/mn_{n:000}h, g0 and g1 (tools/make_voices.py --mansion).
///
/// The plan (metres; +z is north, the front door is on the south side):
///   floors at y = -5 (basement), 0 (ground), 5 (upstairs), 10 (attic); rooms are 4 m high
///   each floor: a corridor (x -26.5 to 26.5, z -2 to 2), seven 7 x 8 m rooms on each side and one 4 m secret room
///   tucked between two of them on each side; the stair tower is east of the corridor (x 26.5 to 43)
/// Every room is built in its own frame: local -z is its door to the corridor, +z its back (outside) wall.
/// </summary>
public static partial class FirCheckBuilder
{
    public const string MansionScene = "Assets/FirHorror/Rattlebone Manor.unity";
    const float RoomW = 10f, SecretW = 6f, RoomD = 11f, RoomH = 4f, TowerX = 26.5f;
    const float BZ = 2f + RoomD + 0.2f;   // half the depth of a building, outside walls included
    static float WestX = -26.5f;   // the west end of the building being built (each building's corridor is as long as its rooms need)

    class MRoom
    {
        public char kind;                       // R room, S secret room, X the secret-secret room
        public char side;                       // N or S
        public int index, after;                // index = clip number; after = (S) the room it comes after
        public char opens;                      // (S) w or e: the neighbour it opens from
        public string title, sub, style, wall, floor, accent, mech, label;
        public string host, hex, voice, line; public int act;
        public readonly List<string[]> gags = new List<string[]>();
        public readonly List<string[]> extras = new List<string[]>();   // the room's other skeletons (E lines)
        // worked out while building
        public Transform frame; public float cx, cz, y0, w; public int area = -1;
    }

    class MLevel
    {
        public string title, wall, floor; public float y; public int gi; public MBuilding b; public Transform landing;
        public readonly List<MRoom> north = new List<MRoom>(), south = new List<MRoom>();
    }

    /// <summary>A building: the house itself, or one of the wings (each with its own corridors, stair tower and roof).</summary>
    class MBuilding
    {
        public string name; public float ox, oz, west; public Transform root;
        public readonly List<MLevel> levels = new List<MLevel>();
        public float Mid { get { return (west + TowerX) / 2f; } }
    }

    static readonly List<MBuilding> mBuildings = new List<MBuilding>();
    static readonly Dictionary<Transform, MBuilding> mCulledSplit = new Dictionary<Transform, MBuilding>();

    static readonly List<MLevel> mLevels = new List<MLevel>();
    static MRoom mSuper;
    static string mCode = "1847";
    static FirSecretTally mTally;
    static readonly List<Transform> mLanding = new List<Transform>();
    static readonly List<Transform> mCulled = new List<Transform>();
    static readonly List<string> mSecretsBuilt = new List<string>();
    static Transform mSpawn;

    // =================================================================== menus

    /// <summary>For RattleboneSetup: makes any missing UdonSharp program assets; `created` says whether it had to (they compile next).</summary>
    public static bool EnsureProgramAssetsForSetup(out bool created)
    {
        created = Scripts.Any(n => AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(Root + "/Scripts/" + n + ".asset") == null);
        return EnsureProgramAssets();
    }

    /// <summary>What the last build said (the setup's final dialog shows the first lines).</summary>
    public static IEnumerable<string> LastReport { get { return report.ToArray(); } }

    [MenuItem("Rattlebone Manor/Rebuild In This Scene", priority = 1)]
    public static void MansionRebuildMenu() { BuildMansion(false); }

    // =================================================================== the build

    public static bool BuildMansion(bool quiet)
    {
        if (TMP_Settings.defaultFontAsset == null)
        {
            EditorUtility.DisplayDialog("Rattlebone Manor", "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
            return false;
        }
        if (!EnsureProgramAssets()) return false;
        if (UdonSharpHasErrors())
        {
            EditorUtility.DisplayDialog("Rattlebone Manor: UdonSharp has errors",
                "UdonSharp can't compile the scripts, so nothing in the mansion would work. Open the Console, look for the first red " +
                "UdonSharp error, and send it (or the Editor log). Nothing was built.", "OK");
            return false;
        }
        Directory.CreateDirectory(Gen);
        mats.Clear(); report.Clear(); captions = null; meshCache.Clear(); rigs.Clear(); skelParts = null; stewieParts = null; huntButtons.Clear();
        skelLite = true;   // 1,707 skeletons: the lighter one (a fifth of the vertices)
        try { return BuildMansionInner(quiet); }
        finally { skelLite = false; skelParts = null; }
    }

    static bool BuildMansionInner(bool quiet)
    {
        mLanding.Clear(); mCulled.Clear(); mCulledSplit.Clear(); mGameUse.Clear(); mGamesBuilt.Clear(); mDesignOf.Clear(); mDesignSigs.Clear(); mDesignNames.Clear(); mPuzzleCount = 0; mSecretsBuilt.Clear(); mTally = null; pendingSecrets.Clear(); pendingTally.Clear();
        BakeTextures();
        var old = GameObject.Find("RattleboneManor");
        if (old != null) Undo.DestroyObjectImmediate(old);
        if (!LoadMansion()) return false;
        var root = new GameObject("RattleboneManor").transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Rattlebone Manor");
        fontMat = FontMaterial();
        MakeMaterials();
        MansionMaterials();

        try { BuildMansionParts(root); }
        catch (Exception e)
        {
            // still leave the scene uploadable-looking parts right (a spawn point, spatial audio), then say what broke
            Debug.LogException(e);
            try { MansionUploadFixes(root); } catch (Exception) { }
            EditorUtility.DisplayDialog("Rattlebone Manor: the build stopped", "The build stopped partway with this error:\n\n" + e.GetType().Name + ": " + e.Message +
                "\n\nThe full error is in the Console (the first red line). Send it over and it can be fixed.", "OK");
            return false;
        }
        int rooms = mLevels.Sum(l => l.north.Count(r => r.kind == 'R') + l.south.Count(r => r.kind == 'R'));
        int hosts = root.GetComponentsInChildren<FirRainbowSkeleton>(true).Length, gags = root.GetComponentsInChildren<FirGag>(true).Length;
        report.Add("Games: every one different (" + mDesignSigs.Count + " rule sets, " + mDesignNames.Count + " names)");
        report.Add("Games: " + mGamesBuilt.Count + " rooms have one (" + string.Join(", ", mGameUse.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value)) + ")");
        report.Insert(0, "Rattlebone Manor: " + mBuildings.Count + " buildings, " + mLevels.Count + " floors, " + rooms + " rooms and " + mSecretsBuilt.Count + " secret rooms; " + hosts + " skeletons (at least three in every room) and " + gags + " gags");
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root.gameObject;
        foreach (var r in report) Debug.Log("Rattlebone Manor: " + r);
        if (!quiet) EditorUtility.DisplayDialog("Rattlebone Manor", "Built the mansion.\n\n" + string.Join("\n", report.Take(12)), "OK");
        return true;
    }

    /// <summary>
    /// What the SDK's upload checks want: one scene descriptor with the front-lawn spawn point in its list, and every
    /// sound in the scene (not only the mansion's) with VRChat's spatial audio component.
    /// </summary>
    static void MansionUploadFixes(Transform root)
    {
        if (mSpawn == null) mSpawn = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spawn");
        if (mSpawn == null) mSpawn = Group(root, "Spawn", V(0, 0.05f, 0));
        if (mSpawn.parent != root) mSpawn.SetParent(root, true);   // straight under the root: never inside a culled area
        mSpawn.gameObject.SetActive(true);
        MansionSpatialAudio(root);
        SetupDescriptor(mSpawn);
        var desc = Object.FindObjectOfType<VRCSceneDescriptor>();
        if (desc != null && desc.ReferenceCamera != null)
        {
            var cam = desc.ReferenceCamera.GetComponent<Camera>();
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.05f, 0.06f, 0.14f); cam.farClipPlane = 220f; }
        }
        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
    }

    [MenuItem("Rattlebone Manor/Fix Upload Alerts", priority = 2)]
    public static void FixUploadAlertsMenu()
    {
        if (GameObject.Find("RattleboneManor") == null)
        {
            EditorUtility.DisplayDialog("Rattlebone Manor", "The mansion isn't in this scene. Open the scene 'Rattlebone Manor' (in Assets/FirHorror), " +
                "or run Rattlebone Manor > One-Click Setup.", "OK");
            return;
        }
        FixUploadAlerts(true);
        EditorUtility.DisplayDialog("Rattlebone Manor", "Fixed and saved the scene:\n\n- the spawn point (the front lawn) is in the scene descriptor\n- " +
            report.LastOrDefault() + "\n\nThe two 'unsupported shader' notes are only advice and don't stop an upload.", "OK");
    }

    /// <summary>
    /// True when the open scene has the mansion and something the SDK would flag: a sound without VRChat's spatial audio
    /// component, or no spawn point in the scene descriptor.
    /// </summary>
    public static bool NeedsUploadFixes()
    {
        var root = GameObject.Find("RattleboneManor");
        if (root == null) return false;
        mSpatialLooked = false;
        var sas = SpatialAudioType();
        if (sas != null && Object.FindObjectsOfType<AudioSource>(true).Any(a => a.gameObject.scene == root.scene && a.gameObject.GetComponent(sas) == null)) return true;
        var descs = Object.FindObjectsOfType<VRCSceneDescriptor>(true);
        return descs.Length != 1 || descs[0].spawns == null || descs[0].spawns.Length == 0 || descs[0].spawns.Any(t => t == null);
    }

    /// <summary>Applies the upload fixes to the mansion in the open scene and saves it (force: even if nothing looks wrong).</summary>
    public static bool FixUploadAlerts(bool force)
    {
        var root = GameObject.Find("RattleboneManor");
        if (root == null || (!force && !NeedsUploadFixes())) return false;
        report.Clear(); mSpawn = null; mSpatialLooked = false;
        MansionUploadFixes(root.transform);
        if (!string.IsNullOrEmpty(root.scene.path)) EditorSceneManager.SaveScene(root.scene);   // an unsaved scene: left marked as changed
        foreach (var r in report) Debug.Log("Rattlebone Manor: " + r);
        return true;
    }

    static void BuildMansionParts(Transform root)
    {
        WestX = mBuildings[0].west;                           // the grounds line up with the house's front door
        BuildGrounds(root);                                   // the lawn, the path, the gate, the front of the house
        foreach (var b in mBuildings)
        {
            WestX = b.west;
            b.root = Group(root, b == mBuildings[0] ? "Mansion" : b.name, V(b.ox, 0, b.oz));
            foreach (var lv in b.levels) BuildLevel(b.root, lv.gi);
            BuildTower(b.root, b.levels);
            BuildMansionRoof(b.root, b.levels);
        }
        foreach (var b in mBuildings) { WestX = b.west; BuildDirectories(b); }
        WestX = mBuildings[0].west;
        // faster running, and jumping on
        var move = Add<FirMovement>(Group(root, "Player movement", Vector3.zero).gameObject);
        report.Add("Movement: walk " + move.walkSpeed + ", run " + move.runSpeed + " m/s, jumping on (impulse " + move.jumpImpulse + ")");
        MansionOptimize(root);

        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true)) Sync(b);
        MansionUploadFixes(root);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.3f);
    }

    static bool LoadMansion()
    {
        mLevels.Clear(); mBuildings.Clear(); mSuper = null;
        MBuilding bld = null;
        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/mansion.txt");
        if (ta == null) { EditorUtility.DisplayDialog("Rattlebone Manor", "Data/mansion.txt is missing. Re-import the package.", "OK"); return false; }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        MLevel lv = null; MRoom cur = null; int n = -1;
        foreach (var raw in ta.text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim() == "" || line.StartsWith("#")) continue;
            var p = line.Split('|');
            switch (p[0])
            {
                case "B": bld = new MBuilding { name = p[1], ox = float.Parse(p[2], inv), oz = float.Parse(p[3], inv) }; mBuildings.Add(bld); break;
                case "L":
                    if (bld == null) { bld = new MBuilding { name = "THE HOUSE" }; mBuildings.Add(bld); }
                    lv = new MLevel { title = p[1], y = float.Parse(p[2], inv), wall = p[3], floor = p[4], gi = mLevels.Count, b = bld };
                    mLevels.Add(lv); bld.levels.Add(lv); break;
                case "R":
                    cur = new MRoom { kind = 'R', side = p[1][0], index = ++n, title = p[2], sub = p[3], style = p[4], wall = p[5], floor = p[6], accent = p[7] };
                    (cur.side == 'N' ? lv.north : lv.south).Add(cur); break;
                case "S":
                    cur = new MRoom { kind = 'S', side = p[1][0], after = int.Parse(p[2]), opens = p[3][0], index = ++n, title = p[4], sub = p[5], style = p[6], wall = p[7], floor = p[8], accent = p[9], mech = p[10], label = p[11] };
                    var list = cur.side == 'N' ? lv.north : lv.south;
                    list.Insert(Math.Min(list.Count, cur.after + 1), cur); break;
                case "X":
                    cur = new MRoom { kind = 'X', side = 'N', index = ++n, title = p[1], sub = p[2], style = p[3], wall = p[4], floor = p[5], accent = p[6], mech = p[7], label = p[8] };
                    mSuper = cur; break;
                case "H": cur.host = p[1]; cur.hex = p[2]; cur.act = int.Parse(p[3]); cur.voice = p[4]; cur.line = p[5]; break;
                case "G": cur.gags.Add(p); break;
                case "E": cur.extras.Add(p); break;
                case "C": mCode = p[1]; break;
            }
        }
        // each building's west end: its corridor is as long as a side's rooms
        foreach (var b in mBuildings)
        {
            var first = b.levels.FirstOrDefault();
            float len = first == null ? 53f : first.north.Sum(r => r.kind == 'S' ? SecretW : RoomW);
            b.west = TowerX - len;
        }
        return mLevels.Count > 0;
    }

    // =================================================================== materials

    static readonly Dictionary<string, string> MTex = new Dictionary<string, string>
    {
        { "damask", "mansion_damask" }, { "stripe", "mansion_stripe" }, { "panel", "mansion_panel" }, { "parquet", "mansion_parquet" },
        { "checker", "mansion_checker" }, { "stone", "mansion_stone" }, { "roof", "mansion_roof" }, { "carpet", "mansion_carpet" },
        { "wood", "wood_floor" }, { "brick", "brick" }, { "concrete", "concrete" }, { "metal", "metal" },
    };

    static void MansionMaterials()
    {
        AddMat("MansionCeiling", "ceiling", new Color(0.95f, 0.93f, 0.88f), 1, Color.black);
        AddMat("MansionClad", "brick", new Color(0.75f, 0.68f, 0.7f), 1, Color.black);
        AddMat("MansionStone", "mansion_stone", new Color(0.85f, 0.83f, 0.8f), 1, Color.black);
        AddMat("MansionRoof", "mansion_roof", Color.white, 1, Color.black);
        AddMat("MansionWindow", null, new Color(1f, 0.8f, 0.45f), 1, new Color(0.9f, 0.6f, 0.25f));
        AddMat("MansionNight", null, new Color(0.08f, 0.1f, 0.25f), 1, new Color(0.02f, 0.03f, 0.08f));
        AddMat("MansionLawn", null, new Color(0.18f, 0.32f, 0.16f), 1, Color.black);
        AddMat("MansionPath", "mansion_stone", new Color(0.7f, 0.68f, 0.62f), 1, Color.black);
        AddMat("MansionRunner", "mansion_carpet", new Color(0.55f, 0.12f, 0.14f), 1, Color.black);
        AddMat("MansionIron", "metal", new Color(0.18f, 0.18f, 0.2f), 1, Color.black);
        AddMat("MansionStair", "wood_floor", new Color(0.7f, 0.55f, 0.42f), 1, Color.black);
        AddMat("MansionMoon", null, new Color(1f, 0.97f, 0.85f), 1, new Color(0.9f, 0.88f, 0.75f));
        AddMat("MansionCanvas", null, new Color(0.16f, 0.12f, 0.1f), 1, Color.black);
    }

    /// <summary>A material for a surface written as "texture:#tint" (made once, then shared).</summary>
    static Material Surf(string spec)
    {
        string key = "MS_" + spec.Replace(":", "_").Replace("#", "");
        if (mats.ContainsKey(key)) return M(key);
        var parts = spec.Split(':');
        Color c = parts.Length < 2 ? Color.white : Hex(parts[1]);
        string tex;
        if (!MTex.TryGetValue(parts[0], out tex)) { report.Add("problem: no surface called " + parts[0]); tex = "concrete"; }
        AddMat(key, tex, c, 1, Color.black);
        return M(key);
    }

    // =================================================================== walls with holes in them

    struct Gap { public float c, w, h; public Gap(float c, float w, float h) { this.c = c; this.w = w; this.h = h; } }

    /// <summary>A 0.1 m wall along z at x, from z0 to z1, h high, with doorways cut in it (each as centre, width, height).</summary>
    static void WallAlongZ(Transform p, string name, float x, float z0, float z1, float y0, float h, Material m, params Gap[] gaps)
    {
        float at = z0; int k = 0;
        foreach (var g in gaps.OrderBy(g => g.c))
        {
            float a = g.c - g.w / 2f, b = g.c + g.w / 2f;
            if (a - at > 0.01f) Box(p, name + " " + k++, V(x, y0 + h / 2f, (at + a) / 2f), V(0.1f, h, a - at), m);
            if (h - g.h > 0.01f) Box(p, name + " lintel " + k++, V(x, y0 + (g.h + h) / 2f, g.c), V(0.1f, h - g.h, g.w), m);
            at = b;
        }
        if (z1 - at > 0.01f) Box(p, name + " " + k, V(x, y0 + h / 2f, (at + z1) / 2f), V(0.1f, h, z1 - at), m);
    }

    /// <summary>A 0.1 m wall along x at z, from x0 to x1, h high, with doorways cut in it.</summary>
    static void WallAlongX(Transform p, string name, float z, float x0, float x1, float y0, float h, Material m, params Gap[] gaps)
    {
        float at = x0; int k = 0;
        foreach (var g in gaps.OrderBy(g => g.c))
        {
            float a = g.c - g.w / 2f, b = g.c + g.w / 2f;
            if (a - at > 0.01f) Box(p, name + " " + k++, V((at + a) / 2f, y0 + h / 2f, z), V(a - at, h, 0.1f), m);
            if (h - g.h > 0.01f) Box(p, name + " lintel " + k++, V(g.c, y0 + (g.h + h) / 2f, z), V(g.w, h - g.h, 0.1f), m);
            at = b;
        }
        if (x1 - at > 0.01f) Box(p, name + " " + k, V((at + x1) / 2f, y0 + h / 2f, z), V(x1 - at, h, 0.1f), m);
    }

    // =================================================================== a floor of the mansion

    static void BuildLevel(Transform house, int l)
    {
        var lv = mLevels[l];
        var bld = lv.b;
        var g = Group(house, lv.title, V(0, lv.y, 0));
        float y = lv.y;
        // place the rooms along each side, west to east
        foreach (var side in new[] { lv.north, lv.south })
        {
            float x = WestX;
            foreach (var r in side)
            {
                r.w = r.kind == 'S' ? SecretW : RoomW;
                r.cx = x + r.w / 2f; r.cz = r.side == 'N' ? 2f + RoomD / 2f : -2f - RoomD / 2f; r.y0 = y;
                r.area = l * 2 + (r.cx < bld.Mid ? 0 : 1);
                x += r.w;
            }
            if (Mathf.Abs(x - TowerX) > 0.01f) report.Add("problem: " + lv.title + " side ends at x " + x + ", not " + TowerX);
        }
        // ---- the corridor
        var cor = Group(g, "Corridor", Vector3.zero);
        float len = TowerX - WestX, mid = (TowerX + WestX) / 2f;
        Material cw = Surf(lv.wall), cf = Surf(lv.floor);
        Box(cor, "Floor", V(mid, -0.1f, 0), V(len, 0.2f, 4f), cf);
        Box(cor, "Ceiling", V(mid, RoomH + 0.1f, 0), V(len, 0.2f, 4f), M("MansionCeiling"));
        var nGaps = lv.north.Where(r => r.kind == 'R').Select(r => new Gap(r.cx, 2f, 2.8f)).ToArray();
        var sGaps = lv.south.Where(r => r.kind == 'R').Select(r => new Gap(r.cx, 2f, 2.8f)).ToArray();
        WallAlongX(cor, "Wall N", 1.95f, WestX, TowerX, 0, RoomH, cw, nGaps);
        WallAlongX(cor, "Wall S", -1.95f, WestX, TowerX, 0, RoomH, cw, sGaps);
        bool garden = Mathf.Abs(lv.y) < 0.01f;   // the ground floor: a garden door at the west end, out to the other buildings
        if (garden)
        {
            WallAlongZ(cor, "Wall W", WestX + 0.05f, -1.9f, 1.9f, 0, RoomH, cw, new Gap(0, 1.8f, 2.8f));
            Box(cor, "Floor garden door", V(WestX - 0.1f, -0.1f, 0), V(0.25f, 0.2f, 2.4f), M("MansionStone"));
            Text("Floor name", cor, V(WestX + 0.12f, 3.45f, 0), Face(Vector3.right), V2(3.6f, 0.6f), 0.36f, "<b>" + (bld == mBuildings[0] ? "" : bld.name + ": ") + lv.title + "</b>").color = new Color(1f, 0.85f, 0.45f);
            Text("Floor help", cor, V(WestX + 0.12f, 2.05f, 1.75f), Face(Vector3.right), V2(1.4f, 0.8f), 0.13f, "the garden door: out to " + (mBuildings.Count > 1 ? "the wings and " : "") + "the lawn.\nthe stairs are at the far (east) end").color = Color.white;
        }
        else
        {
            WallAlongZ(cor, "Wall W", WestX + 0.05f, -1.9f, 1.9f, 0, RoomH, cw);
            Text("Floor name", cor, V(WestX + 0.12f, 2.9f, 0), Face(Vector3.right), V2(3.6f, 0.7f), 0.42f, "<b>" + (bld == mBuildings[0] ? "" : bld.name + ": ") + lv.title + "</b>").color = new Color(1f, 0.85f, 0.45f);
            Text("Floor help", cor, V(WestX + 0.12f, 2.35f, 0), Face(Vector3.right), V2(3.6f, 0.4f), 0.15f, "the stairs are at the far (east) end of the corridor").color = Color.white;
        }
        var deco = Group(cor, "Corridor details", Vector3.zero);
        mCulled.Add(deco); mCulledSplit[deco] = bld;
        Box(deco, "Runner", V(mid - 0.5f, 0.012f, 0), V(len - 3f, 0.02f, 1.6f), M("MansionRunner"), false);
        for (float lx = WestX + 3.5f; lx < TowerX; lx += 7f)
        {
            DPrim(PrimitiveType.Cylinder, "Lamp rod", deco, V(lx, RoomH - 0.25f, 0), V(0.04f, 0.25f, 0.04f), M("Brass"));
            DPrim(PrimitiveType.Sphere, "Lamp", deco, V(lx, RoomH - 0.6f, 0), Vector3.one * 0.38f, M("GlowWarm"));
        }
        // doorframes and the room names over every door, framed pictures between doors
        foreach (var r in lv.north.Concat(lv.south))
        {
            float sgn = r.side == 'N' ? 1f : -1f, wz = sgn * 1.9f;
            var n = new Vector3(0, 0, -sgn);
            if (r.kind == 'R')
            {
                foreach (float dx in new[] { -1.06f, 1.06f }) Box(deco, "Doorframe", V(r.cx + dx, 1.45f, wz - sgn * 0.02f), V(0.14f, 2.9f, 0.08f), M("DoorWood"), false);
                Box(deco, "Doorframe top", V(r.cx, 2.86f, wz - sgn * 0.02f), V(2.26f, 0.14f, 0.08f), M("DoorWood"), false);
                Box(deco, "Name plate", V(r.cx, 3.35f, wz - sgn * 0.01f), V(2.9f, 0.55f, 0.02f), M("Board"), false);
                Text("Door sign", deco, V(r.cx, 3.35f, wz - sgn * 0.03f), Face(n), V2(2.8f, 0.5f), 0.22f, "<b>" + r.title + "</b>").color = new Color(1f, 0.88f, 0.55f);
            }
            float px = r.cx + r.w / 2f;
            if (px < TowerX - 1f)
            {
                Box(deco, "Picture frame", V(px, 2.0f, wz - sgn * 0.03f), V(0.9f, 1.1f, 0.05f), M("GiftGold"), false);
                Box(deco, "Picture", V(px, 2.0f, wz - sgn * 0.06f), V(0.72f, 0.92f, 0.02f), M("MansionCanvas"), false);
                DPrim(PrimitiveType.Sphere, "Picture skull", deco, V(px, 2.05f, wz - sgn * 0.075f), V(0.26f, 0.3f, 0.02f), M("BoneWhite"));
            }
        }
        // ---- the rooms
        foreach (var r in lv.north.Concat(lv.south)) BuildMRoom(g, lv, r);
        // ---- the outside walls of this floor (cladding) and its windows: only above ground
        if (y >= -0.01f) Cladding(house, bld, y, lv == bld.levels[bld.levels.Count - 1]);
    }

    /// <summary>The house's outside skin for one floor: brick, with lit windows; the front door is cut out on the ground floor.</summary>
    static void Cladding(Transform house, MBuilding bld, float y, bool top)
    {
        var g = Group(house, "Outside " + y, V(0, y, 0));
        float h = top ? RoomH + 0.4f : 5f;
        var clad = M("MansionClad");
        var foyer = bld.levels.SelectMany(l => l.south).FirstOrDefault(r => r.title == "THE FOYER" && Mathf.Abs(r.y0 - y) < 0.1f);
        float len = TowerX - WestX + 0.4f, mid = (TowerX + WestX) / 2f;
        if (foyer != null)
        {
            float a = foyer.cx - 1.3f, b = foyer.cx + 1.3f;
            Box(g, "Wall front W", V((WestX - 0.2f + a) / 2f, h / 2f, -(BZ - 0.1f)), V(a - WestX + 0.2f, h, 0.2f), clad);
            Box(g, "Wall front E", V((b + TowerX + 0.2f) / 2f, h / 2f, -(BZ - 0.1f)), V(TowerX + 0.2f - b, h, 0.2f), clad);
            Box(g, "Wall front lintel", V(foyer.cx, (3.1f + h) / 2f, -(BZ - 0.1f)), V(2.6f, h - 3.1f, 0.2f), clad);
            Box(g, "Floor threshold", V(foyer.cx, -0.1f, -(BZ - 0.1f)), V(2.6f, 0.2f, 0.26f), M("MansionStone"));
        }
        else Box(g, "Wall front", V(mid, h / 2f, -(BZ - 0.1f)), V(len, h, 0.2f), clad);
        if (top && bld == mBuildings[0] && mSuper != null && mSuper.frame != null)
        {
            float a = mSuper.cx - mSuper.w / 2f - 0.2f, b = mSuper.cx + mSuper.w / 2f + 0.2f;
            Box(g, "Wall back W", V((WestX - 0.2f + a) / 2f, h / 2f, (BZ - 0.1f)), V(a - WestX + 0.2f, h, 0.2f), clad);
            Box(g, "Wall back E", V((b + TowerX + 0.2f) / 2f, h / 2f, (BZ - 0.1f)), V(TowerX + 0.2f - b, h, 0.2f), clad);
        }
        else Box(g, "Wall back", V(mid, h / 2f, (BZ - 0.1f)), V(len, h, 0.2f), clad);
        if (Mathf.Abs(y) < 0.01f)
        {
            // the garden door
            Box(g, "Wall west S", V(WestX - 0.1f, h / 2f, -(BZ + 1.3f) / 2f), V(0.2f, h, BZ - 1.3f), clad);
            Box(g, "Wall west N", V(WestX - 0.1f, h / 2f, (BZ + 1.3f) / 2f), V(0.2f, h, BZ - 1.3f), clad);
            Box(g, "Wall west lintel", V(WestX - 0.1f, (2.8f + h) / 2f, 0), V(0.2f, h - 2.8f, 2.6f), clad);
            Text("Garden door sign", g, V(WestX - 0.22f, 3.3f, 0), Face(Vector3.left), V2(3.4f, 0.5f), 0.24f, "<b>" + (bld == mBuildings[0] ? "RATTLEBONE MANOR" : bld.name) + "</b>").color = new Color(1f, 0.85f, 0.45f);
        }
        else Box(g, "Wall west", V(WestX - 0.1f, h / 2f, 0), V(0.2f, h, 2f * BZ), clad);
        Box(g, "Wall east N", V(TowerX + 0.1f, h / 2f, (4.9f + BZ) / 2f), V(0.2f, h, BZ - 4.9f), clad);
        Box(g, "Wall east S", V(TowerX + 0.1f, h / 2f, (-3.9f - BZ) / 2f), V(0.2f, h, BZ - 3.9f), clad);
        foreach (var r in bld.levels.SelectMany(l => l.north.Concat(l.south)).Where(r => Mathf.Abs(r.y0 - y) < 0.1f && r.kind == 'R' && r != foyer))
        {
            float sz = r.side == 'N' ? BZ + 0.01f : -(BZ + 0.01f);
            Box(g, "Window glow", V(r.cx, 2.1f, sz), V(1.3f, 1.7f, 0.02f), M("MansionWindow"), false);
            Box(g, "Window bar", V(r.cx, 2.1f, sz + Mathf.Sign(sz) * 0.02f), V(0.08f, 1.7f, 0.02f), M("MansionIron"), false);
            Box(g, "Window bar", V(r.cx, 2.1f, sz + Mathf.Sign(sz) * 0.02f), V(1.3f, 0.08f, 0.02f), M("MansionIron"), false);
            Box(g, "Window sill", V(r.cx, 1.2f, sz + Mathf.Sign(sz) * 0.08f), V(1.6f, 0.12f, 0.16f), M("MansionStone"), false);
        }
        Box(g, "Band", V(mid, h - 0.2f, -(BZ + 0.05f)), V(len, 0.25f, 0.1f), M("MansionStone"), false);
        Box(g, "Band", V(mid, h - 0.2f, (BZ + 0.05f)), V(len, 0.25f, 0.1f), M("MansionStone"), false);
    }

    // =================================================================== a room

    static void BuildMRoom(Transform level, MLevel lv, MRoom r)
    {
        bool south = r.side == 'S';
        var f = Group(level, r.title, V(r.cx, 0, r.cz));
        if (south) f.localRotation = Quaternion.Euler(0, 180f, 0);
        r.frame = f;
        float w = r.w, hw = w / 2f, hd = RoomD / 2f;
        Material wall = Surf(r.wall), floor = Surf(r.floor);
        // which of my side walls has a secret door in it (local +x = 1, -x = -1, 0 = none), and where my own entrance is (secret rooms)
        int doorSide = 0, entrySide = 0;
        MRoom secret = null;
        var row = south ? lv.south : lv.north;
        int i = row.IndexOf(r);
        if (r.kind == 'R')
        {
            // a secret room right next to me that opens from my side?
            if (i + 1 < row.Count && row[i + 1].kind == 'S' && row[i + 1].opens == 'w') { secret = row[i + 1]; doorSide = WorldEastIsLocal(south); }
            if (i - 1 >= 0 && row[i - 1].kind == 'S' && row[i - 1].opens == 'e') { secret = row[i - 1]; doorSide = -WorldEastIsLocal(south); }
        }
        else if (r.kind == 'S') entrySide = r.opens == 'w' ? -WorldEastIsLocal(south) : WorldEastIsLocal(south);
        bool hasSuper = mSuper != null && r.kind == 'S' && r.side == 'N' && lv == mBuildings[0].levels[mBuildings[0].levels.Count - 1];
        bool foyer = r.title == "THE FOYER";

        // furniture positions were laid out for a 7 x 8 m room (4 x 8 for the secret ones): spread them to fill this one
        bool secretRoom = r.kind != 'R';
        float sx = secretRoom ? w / 4f : w / 7f, sz = RoomD / 8f;
        Func<float, float, Vector3> P = (x, z) => V(x * sx, 0, z * sz);
        string game = r.kind == 'R' && !foyer ? GameFor(r) : null;   // a game only where one suits the room (never the foyer or a secret room)
        int g = doorSide == 1 ? -1 : 1;                     // the games go along the side away from any secret door
        int gs = game != null ? g : 0;

        // ---- the shell: floor, ceiling and four walls (each room has its own inner wall faces, so neighbours never fight)
        Box(f, "Floor", V(0, -0.1f, 0), V(w, 0.2f, RoomD), floor);
        Box(f, "Ceiling", V(0, RoomH + 0.1f, 0), V(w, 0.2f, RoomD), M("MansionCeiling"));
        var sideGap = new Gap(2f * sz, 1.7f, 2.4f);
        WallAlongZ(f, "Wall L", -hw + 0.05f, -hd, hd, 0, RoomH, wall, (doorSide == -1 || entrySide == -1) ? new[] { sideGap } : new Gap[0]);
        WallAlongZ(f, "Wall R", hw - 0.05f, -hd, hd, 0, RoomH, wall, (doorSide == 1 || entrySide == 1) ? new[] { sideGap } : new Gap[0]);
        var backGaps = new List<Gap>();
        if (foyer) backGaps.Add(new Gap(0, 2.6f, 3.1f));
        if (hasSuper) backGaps.Add(new Gap(0, 1.7f, 2.4f));
        WallAlongX(f, "Wall back", hd - 0.05f, -hw + 0.1f, hw - 0.1f, 0, RoomH, wall, backGaps.ToArray());
        var frontGaps = new List<Gap>();
        if (r.kind == 'R') frontGaps.Add(new Gap(0, 2f, 2.8f));
        if (r.kind == 'X') frontGaps.Add(new Gap(0, 1.7f, 2.4f));
        WallAlongX(f, "Wall front", -hd + 0.05f, -hw + 0.1f, hw - 0.1f, 0, RoomH, wall, frontGaps.ToArray());

        // ---- the contents (asleep while you're on another floor)
        var c = Group(f, "Contents", Vector3.zero);
        mCulled.Add(c);
        r.area = r.area < 0 ? mLevels.Count * 2 - 1 : r.area;
        // trim, a rug, lights
        foreach (var s in new[] { -1f, 1f }) Box(c, "Skirting", V(s * (hw - 0.11f), 0.08f, 0), V(0.02f, 0.16f, RoomD - 0.2f), M("TrimDark"), false);
        Box(c, "Skirting", V(0, 0.08f, hd - 0.11f), V(w - 0.2f, 0.16f, 0.02f), M("TrimDark"), false);
        foreach (var s in new[] { -1f, 1f }) Box(c, "Rail", V(s * (hw - 0.11f), 1.0f, 0), V(0.02f, 0.06f, RoomD - 0.2f), M("TrimDark"), false);
        Box(c, "Rail", V(0, 1.0f, hd - 0.11f), V(w - 0.2f, 0.06f, 0.02f), M("TrimDark"), false);
        Box(c, "Rug", V(-gs * 0.6f, 0.012f, 0.2f * sz), V(Mathf.Min(w - 2.4f, 6f) - (gs != 0 ? 1.2f : 0f), 0.02f, 4.6f * sz), Surf("carpet:" + RugTint(r.accent)), false);
        Chandelier(c, V(0, RoomH, -RoomD / 6f), secretRoom ? "GlowGold" : "GlowWarm");
        Chandelier(c, V(0, RoomH, RoomD / 6f), secretRoom ? "GlowGold" : "GlowWarm");
        // the window (not in the foyer, the secret rooms or the basement), and the room's title over it
        if (!secretRoom && !foyer && r.y0 >= -0.01f)
        {
            Box(c, "Window", V(0, 2.2f, hd - 0.105f), V(1.3f, 1.5f, 0.01f), M("MansionNight"), false);
            Box(c, "Window frame", V(0, 2.2f, hd - 0.11f), V(1.5f, 1.7f, 0.005f), M("DoorWood"), false);
            Box(c, "Window bar", V(0, 2.2f, hd - 0.115f), V(0.06f, 1.5f, 0.01f), M("DoorWood"), false);
            Box(c, "Window bar", V(0, 2.2f, hd - 0.115f), V(1.3f, 0.06f, 0.01f), M("DoorWood"), false);
            foreach (var s in new[] { -1f, 1f }) Box(c, "Curtain", V(s * 0.95f, 2.3f, hd - 0.16f), V(0.4f, 2.4f, 0.06f), M(r.accent == "Curtain" ? "CaneRed" : "Curtain"), false);
        }
        var tcol = secretRoom ? new Color(1f, 0.82f, 0.3f) : new Color(1f, 0.9f, 0.65f);
        string head = r.kind == 'R' ? "" : "<size=60%><color=#ffd040>A SECRET ROOM</color></size>\n";
        Text("Title", c, V(0, foyer ? 3.72f : 3.55f, hd - 0.13f), Face(Vector3.back), V2(Mathf.Min(w - 0.4f, 7.5f), 0.75f), 0.36f, head + "<b>" + r.title + "</b>").color = tcol;
        Text("Sub", c, V(0, foyer ? 3.32f : 3.12f, hd - 0.13f), Face(Vector3.back), V2(Mathf.Min(w - 0.4f, 7.5f), 0.3f), 0.13f, r.sub).color = Color.white;
        // pictures on the side walls (towards the front; not where a puzzle's clue or a game's scoreboard goes)
        foreach (var s in new[] { -1, 1 })
        {
            if ((secret != null && s == doorSide) || s == gs) continue;
            Box(c, "Picture frame", V(s * (hw - 0.13f), 2.0f, -2.4f * sz), V(0.04f, 0.9f, 0.75f), M("GiftGold"), false);
            Box(c, "Picture", V(s * (hw - 0.16f), 2.0f, -2.4f * sz), V(0.02f, 0.74f, 0.6f), Surf("damask:" + RugTint(r.accent)), false);
        }

        // ---- the furniture: two units along the back (one along the side for the narrow rooms), never where a door or a game is
        if (!foyer && !hasSuper)
        {
            if (w > 7f)
            {
                if (doorSide != -1 && gs != -1) MDecor(c, r.style, V(-1.95f * sx, 0, StyleZ(r.style, hd)), r.accent, 0);
                if (doorSide != 1 && gs != 1) MDecor(c, r.style, V(1.95f * sx, 0, StyleZ(r.style, hd)), r.accent, 1);
            }
            else MDecor(c, r.style, V(0, 0, StyleZ(r.style, hd)), r.accent, 0);
        }

        // ---- the host, the other two skeletons and the gags
        string clip = "Mansion/mn_" + r.index.ToString("000");
        Vector3 hostAt = foyer ? P(-2.3f, 1.2f) : secretRoom ? P(entrySide == 0 ? 0 : -entrySide * 0.4f, 0.6f) : P(0, 1.7f);
        float hostYaw = secretRoom && entrySide != 0 ? (entrySide > 0 ? 60f : -60f) : 180f;
        if (r.host != null) Folk(c, r.host, r.hex, r.act, hostAt, hostYaw, clip + "h");
        for (int k = 0; k < r.extras.Count && k < 2; k++)
        {
            var e = r.extras[k];
            float side = k == 0 ? -1f : 1f;
            Vector3 at = foyer ? P(side * 1.35f, -0.2f) : secretRoom ? P(side * 1.05f, -0.75f) : P(side * 1.45f, 0.35f);
            float yaw = secretRoom ? (k == 0 ? 150f : 210f) : (k == 0 ? 160f : 200f);
            Folk(c, e[1], e[2], int.Parse(e[3]), at, yaw, clip + "x" + k, secretRoom ? 0.85f : 0.92f);
        }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float gx = secretRoom ? 0.95f : 2.25f;
        for (int k = 0; k < r.gags.Count && k < 2; k++)
        {
            var p = r.gags[k];
            var sz3 = p[4].Split(',').Select(x => float.Parse(x, inv)).ToArray();
            var shape = p[3] == "cube" ? PrimitiveType.Cube : p[3] == "cyl" ? PrimitiveType.Cylinder : p[3] == "cap" ? PrimitiveType.Capsule : PrimitiveType.Sphere;
            int gside = k == 0 ? -1 : 1;
            var at = P(gside * gx, secretRoom ? -2.3f : -1.5f);
            if (gs != 0 && gside == gs) at = V(-gs * (hw - 2.0f), 0, -hd + 1.9f);   // the game has that side: this gag moves to the other front corner
            var gag = Gk(c, p[1], at, 180f, clip + "g" + k, p[2], shape, V(sz3[0], sz3[1], sz3[2]), p[5], float.Parse(p[6], inv));
            float lift = float.Parse(p[7], inv);
            if (lift > 0.001f) gag.target.localPosition = V(0, lift, 0);
            if (lift > 0.001f) DPrim(PrimitiveType.Cylinder, "Plinth", c, at + V(0, 0.48f, 0), V(0.7f, 0.48f, 0.7f), M("TrimDark"));
        }

        // ---- the foyer's extras, the room's game
        if (foyer) FoyerExtras(f, c, r);
        if (game != null) BuildGame(f, r, game, g, hw, hd);
        // ---- a secret door in one of my side walls (or, in the attic's north secret room, in my back wall), and its puzzle
        if (secret != null)
        {
            string kind = PuzzleFor(secret);
            var door = SecretDoor(f, r, secret, V(doorSide * (hw - 0.1f), 0, 2f * sz), V(-doorSide, 0, 0), V(0, 0, -1.9f), wall, kind != null);
            if (kind != null) BuildPuzzle(f, r, secret, kind, doorSide, hw, hd, door.Key, door.Value);
        }
        if (hasSuper)
        {
            var door = SecretDoor(f, r, mSuper, V(0, 0, hd - 0.1f), V(0, 0, -1), V(0, 2.45f, 0), wall, true);
            BuildPuzzle(f, r, mSuper, "books", entrySide != 0 ? -entrySide : 1, hw, hd, door.Key, door.Value);
        }
        if (secretRoom)
        {
            mSecretsBuilt.Add(r.title);
            Box(c, "Plaque", V(0, 2.2f, -hd + 0.12f), V(1.6f, 0.5f, 0.02f), M("GlowGold"), false);
            Text("Plaque text", c, V(0, 2.2f, -hd + 0.14f), Face(Vector3.forward), V2(1.5f, 0.45f), 0.12f, "<b>YOU FOUND A SECRET</b>\n<size=75%>" + (r.kind == 'X' ? "the last one" : "secret room " + mSecretsBuilt.Count) + "</size>").color = new Color(0.25f, 0.12f, 0.02f);
        }
        // the secret-secret room is out behind this one, over the roof
        if (hasSuper) BuildSuper(level, r);
    }

    /// <summary>Which puzzle opens this secret room: the Bone Vault keeps its founder's-year keypad; the others take turns.</summary>
    static string PuzzleFor(MRoom secret)
    {
        if (secret.title == "THE BONE VAULT") return null;
        if (secret.mech == "keypad") return "digits";
        var kinds = PuzzleKinds.Where(k => k != "digits").ToArray();
        return kinds[mPuzzleCount % kinds.Length];
    }

    /// <summary>In a room's own frame, which local x side faces world east: north rooms aren't turned, south rooms are.</summary>
    static int WorldEastIsLocal(bool south) { return south ? -1 : 1; }

    static float StyleZ(string style, float hd)
    {
        switch (style) { case "dining": case "water": case "beach": case "party": case "bedroom": case "garden": case "stage": return hd - 1.3f; default: return hd - 0.55f; }
    }

    /// <summary>A rug colour for a room, picked from its accent's name (so neighbouring rooms differ).</summary>
    static string RugTint(string accent)
    {
        string[] pal = { "#8a3a3a", "#3a5a8a", "#4a7a4a", "#7a4a8a", "#8a6a3a", "#3a7a7a", "#8a4a6a", "#5a5a7a", "#7a7a4a", "#6a4a3a" };
        int k = 0;
        foreach (char ch in accent) k = (k * 31 + ch) & 0xffff;
        return pal[k % pal.Length];
    }

    /// <summary>An invisible wall (a collider and nothing else).</summary>
    static GameObject Solid(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }

    static void Chandelier(Transform p, Vector3 top, string glow)
    {
        DPrim(PrimitiveType.Cylinder, "Chandelier chain", p, top + V(0, -0.25f, 0), V(0.03f, 0.25f, 0.03f), M("Brass"));
        DPrim(PrimitiveType.Cylinder, "Chandelier", p, top + V(0, -0.55f, 0), V(0.9f, 0.04f, 0.9f), M("Brass"));
        for (int k = 0; k < 6; k++)
            DPrim(PrimitiveType.Sphere, "Candle", p, top + V(Mathf.Cos(k * 1.047f) * 0.42f, -0.45f, Mathf.Sin(k * 1.047f) * 0.42f), Vector3.one * 0.13f, M(glow));
    }

    /// <summary>The mansion's own furniture styles; everything else is the wings' (DecorUnit).</summary>
    static void MDecor(Transform g, string style, Vector3 p, string accent, int i)
    {
        if (style == "bedroom")
        {
            Box(g, "Bed frame", p + V(0, 0.25f, 0), V(1.6f, 0.5f, 2.1f), M("DoorWood"), false);
            Box(g, "Headboard", p + V(0, 0.75f, 1.0f), V(1.6f, 1.5f, 0.1f), M("DoorWood"), false);
            Box(g, "Mattress", p + V(0, 0.56f, -0.05f), V(1.5f, 0.14f, 1.95f), M("LabWhite"), false);
            Box(g, "Blanket", p + V(0, 0.65f, -0.35f), V(1.56f, 0.06f, 1.35f), M(accent), false);
            Box(g, "Pillow", p + V(0, 0.7f, 0.7f), V(1.1f, 0.14f, 0.38f), M("LabWhite"), false);
            foreach (float s in new[] { -1f, 1f }) DPrim(PrimitiveType.Cylinder, "Bedpost", g, p + V(s * 0.76f, 1.1f, 1.0f), V(0.1f, 1.1f, 0.1f), M("BoneWhite"));
            return;
        }
        DecorUnit(g, style, p, accent, i, true, RoomH);
    }

    // =================================================================== the foyer

    static void FoyerExtras(Transform f, Transform c, MRoom r)
    {
        float hw = r.w / 2f;
        // the founder's portrait on one side wall: the vault's code is on it
        var pg = Group(c, "Founder portrait", V(hw - 0.12f, 0, 0.6f));
        pg.localRotation = Face(Vector3.left);
        Box(pg, "Frame", V(0, 2.1f, 0), V(1.5f, 1.9f, 0.08f), M("GiftGold"), false);
        Box(pg, "Canvas", V(0, 2.15f, -0.05f), V(1.25f, 1.45f, 0.02f), M("MansionCanvas"), false);
        Prim(PrimitiveType.Sphere, "Skull", pg, V(0, 2.35f, -0.07f), V(0.5f, 0.55f, 0.05f), M("BoneWhite"));
        foreach (float s in new[] { -0.1f, 0.1f }) Prim(PrimitiveType.Sphere, "Eye", pg, V(s, 2.4f, -0.1f), V(0.11f, 0.13f, 0.02f), M("Black"));
        Prim(PrimitiveType.Cylinder, "Top hat", pg, V(0, 2.72f, -0.07f), V(0.36f, 0.16f, 0.03f), M("Black"));
        Box(pg, "Collar", V(0, 1.85f, -0.07f), V(0.8f, 0.32f, 0.02f), M("Black"), false);
        Text("Plate", pg, V(0, 1.0f, -0.05f), Quaternion.identity, V2(1.5f, 0.42f), 0.13f, "<b>LORD RATTLEBONE</b>\nfounder of the manor, " + mCode).color = new Color(1f, 0.85f, 0.45f);
        // the secret-room count, on the other side wall
        var tg = Group(f, "Secret tally", V(-hw + 0.12f, 0, 0.2f));
        tg.localRotation = Face(Vector3.right);
        Box(tg, "Board", V(0, 2.0f, 0.02f), V(1.9f, 0.95f, 0.03f), M("Board"), false);
        var t = Text("Count", tg, V(0, 2.0f, -0.01f), Quaternion.identity, V2(1.8f, 0.85f), 0.2f, "<b>SECRET ROOMS FOUND</b>\n<color=#ff6060>script not running</color>");
        t.color = Color.white;
        mTally = Add<FirSecretTally>(tg.gameObject);
        mTally.board = t; mTally.total = 1 + mLevels.Sum(l => l.north.Count(x => x.kind == 'S') + l.south.Count(x => x.kind == 'S'));
        mTally.fanfare = Src(tg, Vector3.zero, Clip("ending"), false, 0f, 0.7f, 10f, false);
        Text("Tally note", tg, V(0, 1.38f, -0.01f), Quaternion.identity, V2(1.8f, 0.25f), 0.09f, "a bookcase, a portrait, a clock, a mirror, a candlestick, a fireplace, a suit of armour, a keypad... and one more").color = new Color(0.8f, 0.8f, 0.8f);
        // the front doors stand open in the back (outside) wall
        float hd = RoomD / 2f;
        foreach (float s in new[] { -1f, 1f })
        {
            Box(c, "Front door", V(s * 1.62f, 1.5f, hd - 0.75f), V(0.08f, 3.0f, 1.25f), M("DoorWood"), false);
            DPrim(PrimitiveType.Sphere, "Door knob", c, V(s * 1.54f, 1.2f, hd - 1.2f), Vector3.one * 0.1f, M("Brass"));
        }
    }

    // =================================================================== secret doors

    /// <summary>
    /// The door into `secret`, in the wall of room `r` at `at` (room frame, on the wall, at floor level), facing into the
    /// room along `normal`. Built in its own frame: x along the wall, -z out into the room. `slide` is how it gets out of
    /// the way (room frame); the portrait and the candlestick's panel go up into the ceiling instead.
    /// </summary>
    /// <summary>Returns the door's opener (FirSecret; none for the Bone Vault's keypad) and the door itself.
    /// With `puzzle`, the giveaway prop is only decoration: the room's puzzle opens the door.</summary>
    static KeyValuePair<FirSecret, Transform> SecretDoor(Transform f, MRoom r, MRoom secret, Vector3 at, Vector3 normal, Vector3 slide, Material wall, bool puzzle)
    {
        var door = Group(f, "Secret door to " + secret.title, at);
        mCulled.Add(door);   // asleep with the rest of its half-floor (you can't reach it from anywhere else)
        door.localRotation = Face(normal);
        string mech = secret.mech;
        bool flat = mech == "painting" || mech == "mirror" || mech == "candlestick" || mech == "suit of armour" || mech == "keypad";
        var col = door.gameObject.AddComponent<BoxCollider>(); col.center = flat ? V(0, 1.25f, -0.07f) : V(0, 1.3f, -0.18f); col.size = flat ? V(1.95f, 2.5f, 0.14f) : V(1.95f, 2.6f, 0.36f);
        Transform trigger = null; Vector3 wiggle = Vector3.zero; Vector3 move = slide; Vector3 trigSize = V(0.3f, 0.3f, 0.2f);
        Func<Transform, string, Vector3, Transform> Trig = (parent, name, pos) => Group(parent, name, pos);
        if (mech == "bookcase")
        {
            Box(door, "Bookcase", V(0, 1.3f, -0.2f), V(1.9f, 2.6f, 0.4f), M("DoorWood"), false);
            for (int s = 0; s < 4; s++) Box(door, "Shelf", V(0, 0.15f + s * 0.62f, -0.36f), V(1.8f, 0.04f, 0.1f), M("TrimDark"), false);
            for (int s = 0; s < 4; s++) for (int b = 0; b < 8; b++)
            {
                if (s == 2 && b == 6) continue;
                Prim(PrimitiveType.Cube, "Book", door, V(-0.78f + b * 0.21f, 0.4f + s * 0.62f, -0.41f), V(0.16f, 0.42f + (b % 3) * 0.04f, 0.06f), M("Book" + (1 + (b + s) % 3)));
            }
            trigger = Trig(door, "Odd book", V(-0.78f + 6 * 0.21f, 0.4f + 2 * 0.62f, -0.46f));
            Prim(PrimitiveType.Cube, "Red book", trigger, Vector3.zero, V(0.16f, 0.46f, 0.12f), M("CaneRed"));
            wiggle = V(-28f, 0, 0); trigSize = V(0.22f, 0.5f, 0.2f);
        }
        else if (mech == "painting")
        {
            Box(door, "Panel", V(0, 1.25f, -0.06f), V(1.9f, 2.5f, 0.12f), wall, false);
            Box(door, "Frame", V(0, 1.45f, -0.15f), V(1.3f, 1.7f, 0.06f), M("GiftGold"), false);
            Box(door, "Canvas", V(0, 1.45f, -0.19f), V(1.08f, 1.45f, 0.02f), M("MansionCanvas"), false);
            Prim(PrimitiveType.Sphere, "Skull", door, V(0, 1.62f, -0.2f), V(0.46f, 0.52f, 0.04f), M("BoneSilver"));
            Prim(PrimitiveType.Cylinder, "Body", door, V(0, 1.05f, -0.2f), V(0.6f, 0.3f, 0.02f), M("Black"));
            trigger = Trig(door, "Eyes", V(0, 1.68f, -0.23f));
            foreach (float s in new[] { -0.09f, 0.09f }) Prim(PrimitiveType.Sphere, "Eye", trigger, V(s, 0, 0), V(0.1f, 0.1f, 0.03f), M("GlowRedEye"));
            move = V(0, 2.45f, 0); trigSize = V(0.36f, 0.18f, 0.12f);
        }
        else if (mech == "grandfather clock")
        {
            foreach (float s in new[] { -1f, 1f }) Box(door, "Panel", V(s * 0.66f, 1.25f, -0.06f), V(0.6f, 2.5f, 0.12f), wall, false);
            Box(door, "Clock case", V(0, 1.2f, -0.25f), V(0.72f, 2.4f, 0.4f), M("DoorWood"), false);
            Box(door, "Clock top", V(0, 2.48f, -0.25f), V(0.86f, 0.16f, 0.46f), M("TrimDark"), false);
            Box(door, "Pendulum window", V(0, 0.95f, -0.46f), V(0.42f, 0.9f, 0.02f), M("Glass"), false);
            DPrim(PrimitiveType.Cylinder, "Pendulum", door, V(0, 0.75f, -0.45f), V(0.2f, 0.01f, 0.2f), M("Brass"), Quaternion.Euler(90, 0, 0));
            trigger = Trig(door, "Clock face", V(0, 1.95f, -0.47f));
            Prim(PrimitiveType.Cylinder, "Face", trigger, Vector3.zero, V(0.5f, 0.02f, 0.5f), M("Porcelain")).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Prim(PrimitiveType.Cube, "Hand", trigger, V(0, 0.1f, -0.02f), V(0.03f, 0.2f, 0.01f), M("Black"));
            Text("XII", trigger, V(0, 0.17f, -0.025f), Quaternion.identity, V2(0.2f, 0.08f), 0.06f, "XII").color = Color.black;
            wiggle = V(0, 0, 360f); trigSize = V(0.5f, 0.5f, 0.1f);
        }
        else if (mech == "mirror")
        {
            Box(door, "Panel", V(0, 1.25f, -0.06f), V(1.9f, 2.5f, 0.12f), wall, false);
            Box(door, "Mirror frame", V(0, 1.4f, -0.14f), V(1.1f, 2.0f, 0.05f), M("GiftGold"), false);
            Box(door, "Mirror", V(0, 1.4f, -0.17f), V(0.95f, 1.84f, 0.01f), M("GemWhite"), false);
            trigger = Trig(door, "Smudge", V(0.22f, 1.55f, -0.18f));
            Prim(PrimitiveType.Sphere, "Smudge", trigger, Vector3.zero, V(0.16f, 0.12f, 0.01f), M("Mist"));
            trigSize = V(0.22f, 0.2f, 0.06f);
        }
        else if (mech == "candlestick")
        {
            Box(door, "Panel", V(0, 1.25f, -0.06f), V(1.9f, 2.5f, 0.12f), wall, false);
            Box(door, "Panel trim", V(0, 1.0f, -0.13f), V(1.9f, 0.06f, 0.02f), M("TrimDark"), false);
            move = V(0, 2.45f, 0);
            // the candlestick stands on a little table in front of the room, beside the panel
            var tbl = Group(f, "Candle table", at + normal * 0.45f + V(0, 0, -1.5f));
            mCulled.Add(tbl);
            DPrim(PrimitiveType.Cylinder, "Table top", tbl, V(0, 0.8f, 0), V(0.6f, 0.02f, 0.6f), M("DoorWood"));
            DPrim(PrimitiveType.Cylinder, "Table leg", tbl, V(0, 0.4f, 0), V(0.08f, 0.4f, 0.08f), M("DoorWood"));
            trigger = Trig(tbl, "Candlestick", V(0, 0.82f, 0));
            Prim(PrimitiveType.Cylinder, "Stick", trigger, V(0, 0.2f, 0), V(0.08f, 0.2f, 0.08f), M("Brass"));
            Prim(PrimitiveType.Cylinder, "Candle", trigger, V(0, 0.5f, 0), V(0.06f, 0.1f, 0.06f), M("Wax"));
            Prim(PrimitiveType.Sphere, "Flame", trigger, V(0, 0.65f, 0), V(0.05f, 0.08f, 0.05f), M("GlowFlame"));
            trigger.localRotation = Quaternion.Euler(0, 0, 8f);
            wiggle = V(0, 0, -24f); trigSize = V(0.2f, 0.75f, 0.2f);
        }
        else if (mech == "fireplace")
        {
            Box(door, "Chimney breast", V(0, 1.3f, -0.28f), V(1.9f, 2.6f, 0.56f), M("Brick"), false);
            Box(door, "Firebox", V(0, 0.45f, -0.57f), V(0.9f, 0.75f, 0.02f), M("Black"), false);
            Prim(PrimitiveType.Sphere, "Embers", door, V(0, 0.15f, -0.5f), V(0.6f, 0.12f, 0.2f), M("GlowFlame"));
            Box(door, "Mantel", V(0, 0.95f, -0.62f), V(1.7f, 0.1f, 0.2f), M("TrimDark"), false);
            trigger = Trig(door, "Loose brick", V(-0.48f, 1.75f, -0.6f));
            Prim(PrimitiveType.Cube, "Brick", trigger, Vector3.zero, V(0.26f, 0.1f, 0.08f), M("BoneRed"));
            move = slide; wiggle = V(0, 0, 0); trigSize = V(0.3f, 0.16f, 0.12f);
        }
        else if (mech == "suit of armour")
        {
            Box(door, "Panel", V(0, 1.25f, -0.06f), V(1.9f, 2.5f, 0.12f), wall, false);
            var arm = Group(door, "Armour", V(0, 0, -0.45f));
            Prim(PrimitiveType.Cube, "Plinth", arm, V(0, 0.1f, 0), V(0.7f, 0.2f, 0.5f), M("MansionStone"));
            foreach (float s in new[] { -0.12f, 0.12f }) Prim(PrimitiveType.Cylinder, "Leg", arm, V(s, 0.6f, 0), V(0.14f, 0.4f, 0.14f), M("Metal"));
            Prim(PrimitiveType.Capsule, "Body", arm, V(0, 1.3f, 0), V(0.5f, 0.42f, 0.32f), M("Metal"));
            foreach (float s in new[] { -0.32f, 0.32f }) Prim(PrimitiveType.Capsule, "Arm", arm, V(s, 1.25f, 0), V(0.13f, 0.36f, 0.13f), M("Metal"));
            Prim(PrimitiveType.Sphere, "Helmet", arm, V(0, 1.86f, 0), V(0.34f, 0.38f, 0.34f), M("Metal"));
            Prim(PrimitiveType.Cylinder, "Plume", arm, V(0, 2.1f, 0), V(0.06f, 0.12f, 0.2f), M("CaneRed"));
            trigger = Trig(arm, "Visor", V(0, 1.98f, -0.16f));
            Prim(PrimitiveType.Cube, "Visor", trigger, Vector3.zero, V(0.26f, 0.08f, 0.05f), M("MansionIron"));
            wiggle = V(-70f, 0, 0); trigSize = V(0.3f, 0.14f, 0.1f);
        }
        else   // keypad: an iron vault door; the keypad on the wall beside it
        {
            Box(door, "Vault door", V(0, 1.25f, -0.08f), V(1.9f, 2.5f, 0.16f), M("Metal"), false);
            DPrim(PrimitiveType.Cylinder, "Vault wheel", door, V(0, 1.3f, -0.2f), V(0.6f, 0.03f, 0.6f), M("Brass"), Quaternion.Euler(90, 0, 0));
            for (int k = 0; k < 4; k++) DPrim(PrimitiveType.Cylinder, "Spoke", door, V(0, 1.3f, -0.22f), V(0.04f, 0.3f, 0.04f), M("Brass"), Quaternion.Euler(0, 0, k * 45f));
            if (puzzle) return new KeyValuePair<FirSecret, Transform>(null, door);   // the room's own coloured-digits keypad opens it
            var kp = Group(f, "Vault keypad", at + normal * 0.03f + V(0, 1.3f, -1.4f));
            mCulled.Add(kp);
            kp.localRotation = Face(normal);
            Box(kp, "Backing", V(0, 0.05f, 0.02f), V(0.72f, 1.1f, 0.03f), M("Board"), false);
            var disp = Text("Display", kp, V(0, 0.45f, -0.01f), Quaternion.identity, V2(0.6f, 0.14f), 0.1f, "");
            disp.color = new Color(0.5f, 1f, 0.6f);
            Text("Keypad note", kp, V(0, 0.75f, -0.01f), Quaternion.identity, V2(1.2f, 0.3f), 0.07f, "<b>THE BONE VAULT</b>\nthe code: " + secret.label).color = new Color(1f, 0.85f, 0.45f);
            var cl = Add<FirCodeLock>(kp.gameObject);
            cl.code = mCode; cl.door = door.gameObject; cl.display = disp;
            cl.sfx = Src(kp, Vector3.zero, null, false, 1f, 1f, 10f, false);
            cl.keyClip = Clip("switch"); cl.openClip = Clip("unlock"); cl.wrongClip = Clip("wrong");
            pendingTally.Add(cl);
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };
            int[] vals = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0, 11 };
            for (int i = 0; i < 12; i++)
            {
                var kb = HB(kp, "Key " + keys[i], V(-0.2f + (i % 3) * 0.2f, 0.22f - (i / 3) * 0.2f, 0f), Vector3.back, V(0.16f, 0.16f, 0.05f), M(i == 11 ? "ButtonGold" : "Button"), 61, vals[i], i == 9 ? "Clear" : i == 11 ? "Enter" : "Press " + keys[i], "<b>" + keys[i] + "</b>", 0.08f, true);
                kb.hunt = UB(cl);
            }
            return new KeyValuePair<FirSecret, Transform>(null, door);
        }
        if (puzzle)
        {
            // a puzzle opens it: the opener has no collider, so nothing here can be pressed
            var op = new GameObject("Opener");
            op.transform.SetParent(door, false);
            var fo = Add<FirSecret>(op);
            fo.door = door; fo.moveBy = move; fo.pressable = false;
            fo.sfx = Src(op.transform, V(0, 1.2f, 0), Clip("creak"), false, 1f, 1f, 12f, false);
            pendingSecrets.Add(fo);
            return new KeyValuePair<FirSecret, Transform>(fo, door);
        }
        // the giveaway prop gets the script: press it and the door gets out of the way
        var tc = trigger.gameObject.AddComponent<BoxCollider>(); tc.size = trigSize;
        var fs = Add<FirSecret>(trigger.gameObject);
        fs.door = door; fs.moveBy = move; fs.wiggle = trigger; fs.wiggleBy = wiggle;
        fs.sfx = Src(trigger, Vector3.zero, Clip("creak"), false, 1f, 1f, 12f, false);
        pendingSecrets.Add(fs);
        SetInteract(fs, "Hmm... " + secret.label + "?", 2.5f);
        return new KeyValuePair<FirSecret, Transform>(fs, door);
    }

    static readonly List<FirSecret> pendingSecrets = new List<FirSecret>();
    static readonly List<FirCodeLock> pendingTally = new List<FirCodeLock>();

    /// <summary>The secret-secret room, behind the back wall of the attic's north secret room: out over the roof.</summary>
    static void BuildSuper(Transform level, MRoom under)
    {
        var r = mSuper;
        r.w = SecretW; r.cx = under.cx; r.cz = under.cz + RoomD; r.y0 = under.y0; r.area = under.area;
        var dummy = new MLevel();
        dummy.north.Add(r);
        BuildMRoom(level, dummy, r);
        // its outside skin (it sticks out of the roof at the back)
        var g = Group(level, "Outside the secret secret room", Vector3.zero);
        float x0 = r.cx - r.w / 2f - 0.2f, x1 = r.cx + r.w / 2f + 0.2f, z0 = BZ, z1 = r.cz + RoomD / 2f + 0.2f;
        foreach (float x in new[] { x0 + 0.1f, x1 - 0.1f }) Box(g, "Wall outside", V(x, RoomH / 2f + 0.2f, (z0 + z1) / 2f), V(0.2f, RoomH + 0.4f, z1 - z0), M("MansionClad"));
        Box(g, "Wall outside back", V(r.cx, RoomH / 2f + 0.2f, z1 - 0.1f), V(x1 - x0, RoomH + 0.4f, 0.2f), M("MansionClad"));
        Box(g, "Roof", V(r.cx, RoomH + 0.35f, (z0 + z1) / 2f), V(x1 - x0 + 0.4f, 0.3f, z1 - z0 + 0.4f), M("MansionRoof"));
        Box(g, "Floor under", V(r.cx, -0.35f, (z0 + z1) / 2f), V(x1 - x0, 0.3f, z1 - z0), M("MansionClad"));
    }

    // =================================================================== the stair tower

    /// <summary>
    /// East of the corridor: on every floor a landing (x 26.5 to 30.5), a walkway along the south half and a platform at
    /// the east end. The flight up from each floor runs east along the north half to the next floor's platform; walk back
    /// along that floor's walkway to its landing. A wall between the halves keeps you off the flights.
    /// </summary>
    static void BuildTower(Transform house, List<MLevel> mLevels)
    {
        var g = Group(house, "Stair tower", Vector3.zero);
        float x0 = TowerX, xl = 30.5f, xp = 40.5f, x1 = 43f, zs = -3.8f, zn = 4.8f, zd = 0.5f;
        float yb = mLevels[0].y, yt = mLevels[mLevels.Count - 1].y + 5f;
        var stone = M("MansionStone");
        Box(g, "Floor bottom", V((x0 + x1) / 2f, yb - 0.3f, (zs + zn) / 2f), V(x1 - x0, 0.2f, zn - zs), stone);
        Box(g, "Wall S", V((x0 + x1 + 0.2f) / 2f, (yb + yt) / 2f, zs - 0.1f), V(x1 - x0 + 0.2f, yt - yb + 0.6f, 0.2f), M("MansionClad"));
        Box(g, "Wall N", V((x0 + x1 + 0.2f) / 2f, (yb + yt) / 2f, zn + 0.1f), V(x1 - x0 + 0.2f, yt - yb + 0.6f, 0.2f), M("MansionClad"));
        Box(g, "Wall E", V(x1 + 0.1f, (yb + yt) / 2f, (zs + zn) / 2f), V(0.2f, yt - yb + 0.6f, zn - zs), M("MansionClad"));
        Box(g, "Wall divider", V((xl + xp) / 2f, (yb + yt) / 2f, zd), V(xp - xl, yt - yb + 0.6f, 0.2f), stone);
        Box(g, "Roof", V((x0 + x1) / 2f, yt + 0.3f, (zs + zn) / 2f), V(x1 - x0 + 0.6f, 0.4f, zn - zs + 0.6f), M("MansionRoof"));
        for (int k = 0; k < 6; k++) Box(g, "Battlement", V(x0 + 1f + k * 3.2f, yt + 0.85f, zs), V(1.2f, 0.7f, 0.3f), M("MansionClad"), false);
        for (int k = 0; k < 6; k++) Box(g, "Battlement", V(x0 + 1f + k * 3.2f, yt + 0.85f, zn), V(1.2f, 0.7f, 0.3f), M("MansionClad"), false);
        // the tower's inner walls between the house and the tower: only where the corridor isn't
        for (int l = 0; l < mLevels.Count; l++)
        {
            float y = mLevels[l].y;
            var lg = Group(g, mLevels[l].title + " landing", V(0, y, 0));
            var lf = Surf(mLevels[l].floor);
            Box(lg, "Floor landing", V((x0 + xl) / 2f, -0.1f, (zs + zn) / 2f), V(xl - x0, 0.2f, zn - zs), lf);
            Box(lg, "Floor walkway", V((xl + xp) / 2f, -0.1f, (zs + zd - 0.1f) / 2f), V(xp - xl, 0.2f, zd - 0.1f - zs), lf);
            Box(lg, "Floor platform", V((xp + x1) / 2f, -0.1f, (zs + zn) / 2f), V(x1 - xp, 0.2f, zn - zs), lf);
            foreach (float zz in new[] { -1f, 1f })
            {
                float za = zz < 0 ? zs : 2f, zb = zz < 0 ? -2f : zn;
                Box(lg, "Wall house side", V(x0 + 0.05f, 2.5f, (za + zb) / 2f), V(0.1f, 5f, zb - za), Surf(mLevels[l].wall));
            }
            if (l < mLevels.Count - 1)
            {
                // the flight up: a ramp you walk on, and the steps you see
                float rise = mLevels[l + 1].y - y, run = xp - xl, ang = Mathf.Atan2(rise, run) * Mathf.Rad2Deg, slen = Mathf.Sqrt(rise * rise + run * run);
                var ramp = new GameObject("Stairs up");
                ramp.transform.SetParent(lg, false);
                var nrm = new Vector3(-Mathf.Sin(ang * Mathf.Deg2Rad), Mathf.Cos(ang * Mathf.Deg2Rad), 0);
                ramp.transform.localPosition = V((xl + xp) / 2f, rise / 2f, (zd + 0.1f + zn) / 2f) - nrm * 0.12f;
                ramp.transform.localRotation = Quaternion.Euler(0, 0, ang);
                ramp.AddComponent<BoxCollider>().size = V(slen, 0.24f, zn - zd - 0.1f);
                Box(lg, "Stairs underside", V((xl + xp) / 2f, rise / 2f - 0.3f, (zd + 0.1f + zn) / 2f), V(slen, 0.1f, zn - zd - 0.1f), M("MansionStone"), false).transform.localRotation = Quaternion.Euler(0, 0, ang);
                int steps = Mathf.RoundToInt(rise / 0.2f);
                var stepMat = M("MansionStair");
                for (int s = 0; s < steps; s++)
                {
                    float sx = xl + (s + 0.5f) * run / steps, sy = (s + 1) * rise / steps;
                    Box(lg, "Step", V(sx, sy - 0.12f, (zd + 0.1f + zn) / 2f), V(run / steps + 0.02f, 0.24f, zn - zd - 0.1f), stepMat, false);
                }
                Box(lg, "Handrail", V((xl + xp) / 2f, rise / 2f + 0.95f, zn - 0.08f), V(slen, 0.06f, 0.06f), M("Brass"), false).transform.localRotation = Quaternion.Euler(0, 0, ang);
            }
            else
            {
                // the top floor: nothing goes up from here, so a rail stops you stepping off the landing into the stairwell
                Box(lg, "Rail", V(xl + 0.05f, 0.55f, (zd + zn) / 2f), V(0.1f, 1.1f, zn - zd), M("MansionIron"));
            }
            // a rail along the walkway's open edge? (there isn't one: the divider wall is the edge.) Lamps:
            DPrim(PrimitiveType.Sphere, "Lamp", lg, V(28.5f, 4.3f, 0.5f), Vector3.one * 0.4f, M("GlowWarm"));
            DPrim(PrimitiveType.Sphere, "Lamp", lg, V(41.7f, 4.3f, 0.5f), Vector3.one * 0.4f, M("GlowWarm"));
            DPrim(PrimitiveType.Sphere, "Lamp", lg, V(35.5f, 4.3f, -1.6f), Vector3.one * 0.35f, M("GlowWarm"));
            // signs: where the flights go
            string up = l < mLevels.Count - 1 ? "UP to " + mLevels[l + 1].title + "  >" : "the top of the house";
            string down = l > 0 ? "DOWN to " + mLevels[l - 1].title + "  >\n<size=60%>along the walkway, then round the far end</size>" : "the bottom of the house";
            Text("Sign up", lg, V(xl - 0.05f, 3.1f, (zd + zn) / 2f + 0.3f), Face(Vector3.left), V2(3.8f, 0.4f), 0.2f, "<b>" + up + "</b>").color = new Color(1f, 0.85f, 0.45f);
            Text("Sign down", lg, V(xl - 0.05f, 3.25f, (zs + zd) / 2f), Face(Vector3.left), V2(3.8f, 0.7f), 0.2f, "<b>" + down + "</b>").color = Color.white;
            Box(lg, "Sign wall", V(xl, 3.6f, (zs + zn) / 2f), V(0.1f, 1.4f, zn - zs), M("MansionClad"), false);
            Text("Here", lg, V(x0 + 0.12f, 3.5f, -2.9f), Face(Vector3.right), V2(1.6f, 0.4f), 0.2f, "<b>" + mLevels[l].title + "</b>").color = new Color(1f, 0.85f, 0.45f);
            mLevels[l].landing = Marker(lg, "Arrive", V(28.6f, 0.05f, -1.2f), -90f);
            mLanding.Add(mLevels[l].landing);
        }
    }

    // =================================================================== the roof

    static void BuildMansionRoof(Transform house, List<MLevel> mLevels)
    {
        var top = mLevels[mLevels.Count - 1];
        float y = top.y + RoomH + 0.2f, mid = (TowerX + WestX) / 2f, len = TowerX - WestX + 0.4f;
        var g = Group(house, "Roof", Vector3.zero);
        Box(g, "Roof slab", V(mid, y + 0.1f, 0), V(len, 0.2f, 2f * BZ), M("MansionRoof"));
        Box(g, "Mansard", V(mid, y + 1.1f, 0), V(len - 1.2f, 1.8f, 2f * BZ - 1.2f), M("MansionRoof"));
        Box(g, "Mansard top", V(mid, y + 2.05f, 0), V(len - 2.4f, 0.2f, 2f * BZ - 2.4f), M("MansionIron"));
        foreach (float cf in new[] { -0.38f, -0.13f, 0.13f, 0.38f })
        {
            float cx = mid + cf * len;
            Box(g, "Chimney", V(cx, y + 3.2f, 3.5f), V(1.2f, 4f, 1.2f), M("MansionClad"));
            Box(g, "Chimney cap", V(cx, y + 5.25f, 3.5f), V(1.5f, 0.2f, 1.5f), M("MansionStone"), false);
        }
        foreach (float cf in new[] { -0.3f, 0f, 0.3f })
            foreach (float sz in new[] { -1f, 1f })
            {
                float cx = mid + cf * len;
                Box(g, "Dormer", V(cx, y + 1.2f, sz * (BZ - 0.8f)), V(2f, 1.6f, 1.2f), M("MansionClad"), false);
                Box(g, "Dormer window", V(cx, y + 1.2f, sz * (BZ - 0.19f)), V(1.1f, 1f, 0.02f), M("MansionWindow"), false);
                Box(g, "Dormer roof", V(cx, y + 2.1f, sz * (BZ - 0.8f)), V(2.3f, 0.2f, 1.5f), M("MansionRoof"), false);
            }
    }

    // =================================================================== outside

    static void BuildGrounds(Transform root)
    {
        var g = Group(root, "Grounds", Vector3.zero);
        var lawn = M("MansionLawn");
        // every building's footprint (its body, and its stair tower), and the lawn everywhere else
        var holes = new List<MRect>();
        foreach (var bd in mBuildings)
        {
            holes.Add(new MRect(bd.ox + bd.west - 0.2f, bd.oz - BZ, bd.ox + TowerX + 0.2f, bd.oz + BZ));
            holes.Add(new MRect(bd.ox + TowerX + 0.2f, bd.oz - 3.9f, bd.ox + 43.2f, bd.oz + 4.9f));
        }
        float gx0 = -70f, gx1 = 90f, gz0 = -60f, gz1 = Mathf.Max(60f, mBuildings.Max(bd => bd.oz) + 30f);
        foreach (var bd in mBuildings) gx0 = Mathf.Min(gx0, bd.ox + bd.west - 30f);
        Lawn(g, lawn, gx0, gx1, gz0, gz1, holes);
        // the edge of the world: a low wall all round, far out
        float gmx = (gx0 + gx1) / 2f, gmz = (gz0 + gz1) / 2f;
        foreach (var e in new[] { new { p = V(gmx, 0.5f, gz0), s = V(gx1 - gx0, 1f, 0.4f) }, new { p = V(gmx, 0.5f, gz1), s = V(gx1 - gx0, 1f, 0.4f) },
                                  new { p = V(gx0, 0.5f, gmz), s = V(0.4f, 1f, gz1 - gz0) }, new { p = V(gx1, 0.5f, gmz), s = V(0.4f, 1f, gz1 - gz0) } })
        {
            Box(g, "Wall boundary", e.p, e.s, M("MansionStone"));
            Solid(g, "Wall boundary (invisible)", e.p + V(0, 2.5f, 0), V(e.s.x, 4f, e.s.z));
        }
        // the garden path: out of each building's garden door (the west end of its ground floor), joined up along the west
        if (mBuildings.Count > 1)
        {
            float px = mBuildings.Min(bd => bd.ox + bd.west) - 6f;
            float pz0 = mBuildings.Min(bd => bd.oz), pz1 = mBuildings.Max(bd => bd.oz);
            Box(g, "Garden path", V(px, 0.012f, (pz0 + pz1) / 2f), V(2.4f, 0.02f, pz1 - pz0 + 2.4f), M("MansionPath"), false);
            foreach (var bd in mBuildings)
            {
                float dx = bd.ox + bd.west - 0.2f;
                Box(g, "Garden path", V((px + dx) / 2f, 0.012f, bd.oz), V(dx - px, 0.02f, 2.4f), M("MansionPath"), false);
                foreach (float s2 in new[] { -1.6f, 1.6f })
                {
                    DPrim(PrimitiveType.Cylinder, "Lamp post", g, V(dx - 2.5f, 1.4f, bd.oz + s2), V(0.12f, 1.4f, 0.12f), M("MansionIron"));
                    DPrim(PrimitiveType.Sphere, "Lamp", g, V(dx - 2.5f, 2.95f, bd.oz + s2), Vector3.one * 0.45f, M("GlowWarm"));
                }
                var sg = Group(g, "Wing sign " + bd.name, V(px - 1.8f, 0, bd.oz + 2.2f));
                sg.localRotation = Quaternion.Euler(0, 90f, 0);
                DPrim(PrimitiveType.Cylinder, "Sign post", sg, V(0, 0.8f, 0.05f), V(0.1f, 0.8f, 0.1f), M("DeskWood"));
                Box(sg, "Sign board", V(0, 1.75f, 0.05f), V(2.2f, 0.6f, 0.06f), M("Board"), false);
                Text("Sign text", sg, V(0, 1.75f, -0.01f), Quaternion.identity, V2(2.1f, 0.55f), 0.2f, "<b>" + (bd == mBuildings[0] ? "THE MAIN HOUSE" : bd.name) + "</b>  >").color = new Color(1f, 0.85f, 0.45f);
            }
        }
        // the path to the front door, the porch, the gate, lamp posts, the sign, the moon
        var foyer = mLevels.SelectMany(l => l.south).FirstOrDefault(r => r.title == "THE FOYER");
        float fx = foyer != null ? WestX + mLevels.First(l => l.south.Contains(foyer)).south.TakeWhile(r => r != foyer).Sum(r => r.kind == 'S' ? SecretW : RoomW) + RoomW / 2f : 0f;
        Box(g, "Path", V(fx, 0.012f, (-BZ - 37.8f) / 2f), V(3f, 0.02f, 37.8f - BZ), M("MansionPath"), false);
        Box(g, "Porch", V(fx, 0.06f, -(BZ + 1.2f)), V(6f, 0.12f, 2.4f), M("MansionStone"));
        foreach (float s in new[] { -1f, 1f })
        {
            DPrim(PrimitiveType.Cylinder, "Porch pillar", g, V(fx + s * 2.6f, 1.8f, -(BZ + 2.0f)), V(0.4f, 1.8f, 0.4f), M("MansionStone"));
            DPrim(PrimitiveType.Cylinder, "Lamp post", g, V(fx + s * 2.6f, 1.4f, -26f), V(0.12f, 1.4f, 0.12f), M("MansionIron"));
            DPrim(PrimitiveType.Sphere, "Lamp", g, V(fx + s * 2.6f, 2.95f, -26f), Vector3.one * 0.45f, M("GlowWarm"));
            DPrim(PrimitiveType.Cylinder, "Lamp post", g, V(fx + s * 2.6f, 1.4f, -18f), V(0.12f, 1.4f, 0.12f), M("MansionIron"));
            DPrim(PrimitiveType.Sphere, "Lamp", g, V(fx + s * 2.6f, 2.95f, -18f), Vector3.one * 0.45f, M("GlowWarm"));
            Box(g, "Gate post", V(fx + s * 2.2f, 1.2f, -38f), V(0.6f, 2.4f, 0.6f), M("MansionStone"));
            DPrim(PrimitiveType.Sphere, "Gate post skull", g, V(fx + s * 2.2f, 2.65f, -38f), V(0.45f, 0.5f, 0.45f), M("BoneWhite"));
            // the iron fence either side of the gate
            float fa = fx + s * 2.5f, fb = s < 0 ? -69.5f : 89.5f;
            Box(g, "Fence rail", V((fa + fb) / 2f, 1.5f, -38f), V(Mathf.Abs(fb - fa), 0.08f, 0.08f), M("MansionIron"), false);
            Box(g, "Fence rail", V((fa + fb) / 2f, 0.3f, -38f), V(Mathf.Abs(fb - fa), 0.08f, 0.08f), M("MansionIron"), false);
            Solid(g, "Fence (solid)", V((fa + fb) / 2f, 0.9f, -38f), V(Mathf.Abs(fb - fa), 1.8f, 0.1f));
            for (float px = fa; s < 0 ? px > fb : px < fb; px += s * 0.6f)
                DPrim(PrimitiveType.Cylinder, "Fence bar", g, V(px, 0.9f, -38f), V(0.05f, 0.9f, 0.05f), M("MansionIron"));
        }
        Box(g, "Porch roof", V(fx, 3.75f, -(BZ + 1.4f)), V(6.4f, 0.25f, 3.2f), M("MansionRoof"), false);
        Text("Porch sign", g, V(fx, 3.4f, -(BZ + 3.01f)), Face(Vector3.back), V2(6f, 0.4f), 0.26f, "<b>RATTLEBONE MANOR</b>").color = new Color(1f, 0.85f, 0.45f);
        var sign = Group(g, "Welcome sign", V(fx + 4.5f, 0, -31f));
        sign.localRotation = Quaternion.Euler(0, -20f, 0);
        DPrim(PrimitiveType.Cylinder, "Sign post", sign, V(-1.1f, 0.8f, 0.05f), V(0.12f, 0.8f, 0.12f), M("DeskWood"));
        DPrim(PrimitiveType.Cylinder, "Sign post", sign, V(1.1f, 0.8f, 0.05f), V(0.12f, 0.8f, 0.12f), M("DeskWood"));
        Box(sign, "Sign board", V(0, 1.9f, 0.05f), V(2.8f, 1.3f, 0.08f), M("Board"), false);
        Text("Sign text", sign, V(0, 1.9f, -0.01f), Quaternion.identity, V2(2.6f, 1.2f), 0.2f,
             "<b>RATTLEBONE MANOR</b>\n<size=70%>est. " + mCode + "\na gag behind every door, and a few doors that aren't doors.\nfour floors. one host per room. press everything.</size>").color = Color.white;
        DPrim(PrimitiveType.Sphere, "Moon", g, V(-80f, 70f, 140f), Vector3.one * 18f, M("MansionMoon"));
        for (int k = 0; k < 40; k++)
        {
            float a = k * 2.39996f, e = 0.25f + Mathf.Repeat(k * 0.618f, 1f) * 0.6f;
            DPrim(PrimitiveType.Sphere, "Star", g, V(Mathf.Cos(a) * Mathf.Cos(e) * 200f, 15f + Mathf.Sin(e) * 160f, Mathf.Sin(a) * Mathf.Cos(e) * 200f), Vector3.one * (0.8f + (k % 3) * 0.4f), M("GlowYellow"));
        }
        // gravestones are a bit much; gnomes are fine. A row of skull-topped bollards and a skeleton gardener's barrow instead.
        for (int k = 0; k < 6; k++)
        {
            float bz = -(BZ + 4.3f) - k * (33f - BZ - 4.3f) / 5f;
            foreach (float s in new[] { -1f, 1f }) Box(g, "Flower bed", V(fx + s * 4.6f, 0.15f, bz), V(1.6f, 0.3f, 2.6f), M("Dirt"), false);
            foreach (float s in new[] { -1f, 1f }) for (int q = 0; q < 3; q++) DPrim(PrimitiveType.Sphere, "Flower", g, V(fx + s * (4.2f + q * 0.4f), 0.45f, bz - 0.8f + q * 0.8f), Vector3.one * 0.3f, M(q % 2 == 0 ? "GemPink" : "GlowYellow"));
        }
        mSpawn = Marker(g, "Spawn", V(fx, 0.05f, -44f), 0f);
        Text("Welcome", g, V(fx, 2.3f, -37.6f), Face(Vector3.back), V2(4f, 0.35f), 0.22f, "<b>WELCOME</b>  <size=70%>(the gate is open)</size>").color = new Color(1f, 0.85f, 0.45f);
    }

    struct MRect { public float x0, z0, x1, z1; public MRect(float a, float b, float c, float d) { x0 = a; z0 = b; x1 = c; z1 = d; } }

    /// <summary>Lawn over the rectangle x0..x1, z0..z1, leaving out the holes: cut into a grid along every hole's edges.</summary>
    static void Lawn(Transform g, Material lawn, float x0, float x1, float z0, float z1, List<MRect> holes)
    {
        var xs = new SortedSet<float> { x0, x1 }; var zs = new SortedSet<float> { z0, z1 };
        foreach (var h in holes) { xs.Add(h.x0); xs.Add(h.x1); zs.Add(h.z0); zs.Add(h.z1); }
        var X = xs.Where(v => v >= x0 && v <= x1).ToList(); var Z = zs.Where(v => v >= z0 && v <= z1).ToList();
        int n = 0;
        for (int j = 0; j + 1 < Z.Count; j++)
        {
            int i = 0;
            while (i + 1 < X.Count)
            {
                // run along the row while the cells are lawn, and lay one box for the run
                Func<int, bool> Free = k => { float cx = (X[k] + X[k + 1]) / 2f, cz = (Z[j] + Z[j + 1]) / 2f; return !holes.Any(h => cx > h.x0 && cx < h.x1 && cz > h.z0 && cz < h.z1); };
                if (!Free(i)) { i++; continue; }
                int k2 = i; while (k2 + 1 < X.Count - 1 && Free(k2 + 1)) k2++;
                float a = X[i], b = X[k2 + 1];
                Box(g, "Floor lawn " + n++, V((a + b) / 2f, -0.1f, (Z[j] + Z[j + 1]) / 2f), V(b - a, 0.2f, Z[j + 1] - Z[j]), lawn);
                i = k2 + 1;
            }
        }
    }

    // =================================================================== the directories: teleports to every floor

    static void BuildDirectories(MBuilding bld)
    {
        // the lawn, the other buildings (their ground floors), and every floor of this one
        var dests = new List<KeyValuePair<string, Transform>> { new KeyValuePair<string, Transform>("THE FRONT LAWN", mSpawn) };
        foreach (var o in mBuildings)
        {
            if (o == bld) continue;
            var ground = o.levels.FirstOrDefault(l => Mathf.Abs(l.y) < 0.01f) ?? o.levels[0];
            if (ground.landing != null) dests.Add(new KeyValuePair<string, Transform>(o == mBuildings[0] ? "THE MAIN HOUSE" : o.name, ground.landing));
        }
        foreach (var l in bld.levels) if (l.landing != null) dests.Add(new KeyValuePair<string, Transform>(l.title, l.landing));
        // on every landing (on the tower's south wall) and in the foyer (on its front wall, beside the door)
        foreach (var l in bld.levels) MDirectory(bld.root, "Directory " + l.title, V(28.5f, l.y, -3.68f), Vector3.forward, dests);
        // at the far (west) end of every corridor: a button back to the start of it, by the stairs
        foreach (var l in bld.levels)
        {
            if (l.landing == null) continue;
            bool garden = Mathf.Abs(l.y) < 0.01f;   // (beside the garden door, which is in the middle of the wall)
            var tb = TeleportButton(bld.root, "BACK TO THE STAIRS", V(bld.west + 0.14f, l.y + 1.35f, garden ? -1.4f : 0f), Vector3.right, l.landing, garden ? V(0.85f, 0.32f, 0.08f) : V(1.4f, 0.3f, 0.08f));
            tb.name = "Back to the stairs " + l.title;
            Text("Back help", tb.transform, V(0, 0.3f, -0.045f), Quaternion.identity, V2(garden ? 0.85f : 1.4f, 0.2f), 0.09f, "end of the hall: back to the start").color = Color.white;
        }
        var foyer = bld.levels.SelectMany(lv => lv.south).FirstOrDefault(r => r.title == "THE FOYER");
        if (foyer != null && foyer.frame != null)
        {
            var d = Group(foyer.frame, "Directory", V(3.3f, 0, -RoomD / 2f + 0.12f));
            MDirectory(d, "Directory foyer", Vector3.zero, Vector3.forward, dests);
        }
    }

    static void MDirectory(Transform parent, string name, Vector3 at, Vector3 normal, List<KeyValuePair<string, Transform>> dests)
    {
        var g = Group(parent, name, at);
        g.localRotation = Face(normal);
        Box(g, "Board", V(0, 1.75f, 0.02f), V(1.7f, 1.8f, 0.03f), M("Board"), false);
        Text("Title", g, V(0, 2.5f, -0.01f), Quaternion.identity, V2(1.6f, 0.25f), 0.15f, "<b>THE MANOR DIRECTORY</b>").color = new Color(1f, 0.85f, 0.45f);
        Text("Sub", g, V(0, 2.32f, -0.01f), Quaternion.identity, V2(1.6f, 0.15f), 0.07f, "press to go straight there (or take the stairs)").color = new Color(0.8f, 0.8f, 0.8f);
        if (dests.Count > 14)
        {
            // a lot of places (the tall tribute wing): three columns of smaller buttons on a taller, wider board that
            // still fits the landing's south wall (x 26.6 to 30.4: past that is the sign wall over the walkway)
            int cols = 3, rows = (dests.Count + cols - 1) / cols;
            float dy = Mathf.Min(0.22f, 2.2f / rows);
            var board = g.Find("Board");
            board.localPosition = V(0, 1.6f, 0.02f); board.localScale = new Vector3(3.7f / 1.7f, 2.9f / 1.8f, 1f);
            g.Find("Title").localPosition = V(0, 2.92f, -0.01f); g.Find("Sub").localPosition = V(0, 2.77f, -0.01f);
            for (int i = 0; i < dests.Count; i++)
            {
                int col = i / rows, row = i % rows;
                TeleportButton(g, dests[i].Key, V((col - 1) * 1.22f, 2.6f - row * dy, -0.03f), Vector3.back, dests[i].Value, V(1.15f, dy - 0.03f, 0.06f));
            }
            return;
        }
        bool two = dests.Count > 7;   // two columns when there are a lot of places
        if (two) { g.Find("Board").localScale = new Vector3(1.75f, 1f, 1f); }
        for (int i = 0; i < dests.Count; i++)
        {
            int col = two ? i / ((dests.Count + 1) / 2) : 0, row = two ? i % ((dests.Count + 1) / 2) : i;
            float x = two ? (col == 0 ? -0.75f : 0.75f) : 0f;
            TeleportButton(g, dests[i].Key, V(x, 2.1f - row * 0.26f, -0.03f), Vector3.back, dests[i].Value, V(1.4f, 0.21f, 0.06f));
        }
    }

    // =================================================================== keeping it quick (Quest)

    /// <summary>
    /// Every sound in the manor is 3D (it comes from where it is, fading with distance) and has VRChat's spatial audio
    /// component, which keeps each source's own fade (its volume curve, near and far) so nothing gets louder or reaches
    /// further than it was set to. The few that need to reach you wherever you are (the teleport whoosh, the secret-room
    /// fanfare) are moved to you before they play.
    /// </summary>
    static void MansionSpatialAudio(Transform root)
    {
        var sas = SpatialAudioType();
        int n = 0, made2D = 0;
        var all = Object.FindObjectsOfType<AudioSource>(true).Where(a => a.gameObject.scene == root.gameObject.scene).ToArray();
        foreach (var a in all)
        {
            if (a.spatialBlend < 0.99f) made2D++;
            a.spatialBlend = 1f;
            a.spatialize = true;     // the Spatialize box, on every one
            if (a.maxDistance < 8f) a.maxDistance = 8f;
            if (sas == null) continue;
            var c = a.gameObject.GetComponent(sas);
            if (c == null) c = a.gameObject.AddComponent(sas);
            SetF(c, "EnableSpatialization", true); SetF(c, "UseAudioSourceVolumeCurve", true);
            SetF(c, "Gain", 0f); SetF(c, "Near", a.minDistance); SetF(c, "Far", a.maxDistance); SetF(c, "VolumetricRadius", 0f);
            n++;
        }
        if (sas == null) report.Add("problem: couldn't find VRChat's spatial audio component (is the VRChat SDK imported?): the sounds are 3D, but without it");
        report.Add("Sound: all " + all.Length + " sources are 3D with Spatialize on (" + made2D + " were 2D), " + n + " with VRChat spatial audio");
    }

    static Type mSpatialType; static bool mSpatialLooked;
    /// <summary>VRChat's spatial audio component, found by name (it has lived in different SDK assemblies).</summary>
    static Type SpatialAudioType()
    {
        if (mSpatialLooked) return mSpatialType;
        mSpatialLooked = true;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] ts;
            try { ts = asm.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { ts = e.Types.Where(t => t != null).ToArray(); } catch (Exception) { continue; }
            foreach (var t in ts)
                if (!t.IsAbstract && typeof(Component).IsAssignableFrom(t) && IsSpatialAudioType(t))
                {
                    // a world's one: never the avatar SDK's, and SDK3's over older ones
                    string ns = t.Namespace ?? "";
                    if (ns.Contains("Avatars")) continue;
                    if (mSpatialType == null || (ns.Contains("SDK3") && !(mSpatialType.Namespace ?? "").Contains("SDK3"))) mSpatialType = t;
                }
        }
        return mSpatialType;
    }

    /// <summary>VRChat's spatial audio component, or anything built on its base (VRC_SpatialAudioSource), which is what the SDK checks for.</summary>
    static bool IsSpatialAudioType(Type t)
    {
        if (t.Name == "VRCSpatialAudioSource") return true;
        for (var b = t.BaseType; b != null; b = b.BaseType) if (b.Name == "VRC_SpatialAudioSource") return true;
        return false;
    }

    static void SetF(object o, string field, object v)
    {
        var f = o.GetType().GetField(field, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (f != null) f.SetValue(o, v);
    }

    static void MansionOptimize(Transform root)
    {
        // the secret doors and the vault keypad count towards the foyer's tally
        if (mTally != null)
        {
            foreach (var s in pendingSecrets) s.tally = UB(mTally);
            foreach (var c in pendingTally) c.tally = UB(mTally);
        }
        else report.Add("problem: there's no foyer, so nothing counts the secret rooms");
        pendingSecrets.Clear(); pendingTally.Clear();

        // no static batching: it copies every static mesh's vertices into combined meshes saved with the world, which
        // for tens of thousands of room props is a large share of the download. Only the room you're in (and the
        // corridor) is awake and drawn, and the materials use GPU instancing, so the draw calls stay low without it.
        var dyn = new HashSet<Transform>();
        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true))
        {
            dyn.Add(b.transform);
            foreach (var fi in b.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                var v = fi.GetValue(b);
                if (v is Transform) dyn.Add((Transform)v);
                else if (v is GameObject) dyn.Add(((GameObject)v).transform);
                else if (v is Transform[]) foreach (var t in (Transform[])v) { if (t != null) dyn.Add(t); }
                else if (v is GameObject[]) foreach (var o in (GameObject[])v) { if (o != null) dyn.Add(o.transform); }
            }
        }
        int made = 0, kept = 0;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            bool moving = false;
            for (var t = r.transform; t != null; t = t.parent) if (dyn.Contains(t)) { moving = true; break; }
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, (StaticEditorFlags)0);
            if (moving) kept++; else made++;
        }

        // the culler: every room sleeps (its skeletons, gags, furniture, puzzle, game and secret door) unless you're in it,
        // or within a few metres of it on the same floor (so the rooms either side of the corridor wake as you pass)
        var allRooms = mLevels.SelectMany(lv => lv.north.Concat(lv.south)).Concat(mSuper != null ? new[] { mSuper } : new MRoom[0]).Where(r => r.frame != null).ToList();
        int areas = allRooms.Count;
        var ax0 = new float[areas]; var ax1 = new float[areas]; var az0 = new float[areas]; var az1 = new float[areas]; var ay0 = new float[areas]; var ay1 = new float[areas];
        for (int a = 0; a < areas; a++)
        {
            var r = allRooms[a]; r.area = a;
            var c = r.frame.position;
            float hw = r.w / 2f + 3f, hd = RoomD / 2f;
            ax0[a] = c.x - hw; ax1[a] = c.x + hw;
            var lvB = mLevels.FirstOrDefault(lv => lv.north.Contains(r) || lv.south.Contains(r));
            float oz = lvB != null ? lvB.b.oz : mBuildings[0].oz;
            if (r.kind == 'X') { az0[a] = c.z - hd - 3f; az1[a] = c.z + hd + 0.5f; }
            else if (r.side == 'N') { az0[a] = oz - 2.3f; az1[a] = c.z + hd + 0.5f; }   // the room and the whole corridor in front of it
            else { az0[a] = c.z - hd - 0.5f; az1[a] = oz + 2.3f; }
            ay0[a] = c.y - 0.8f; ay1[a] = c.y + RoomH + 0.6f;
        }
        var byArea = new List<KeyValuePair<int, GameObject>>();
        foreach (var t in mCulled)
        {
            if (t == null) continue;
            var room = allRooms.FirstOrDefault(r => t.IsChildOf(r.frame));
            if (room != null) { byArea.Add(new KeyValuePair<int, GameObject>(room.area, t.gameObject)); continue; }
            if (!mCulledSplit.ContainsKey(t)) continue;
            // a corridor's details: each one goes with the nearest room on its floor (either side of the corridor)
            var kids = new List<Transform>();
            for (int k = 0; k < t.childCount; k++) kids.Add(t.GetChild(k));
            var groups = new Dictionary<int, Transform>();
            foreach (var k in kids)
            {
                var p = k.position;
                var near = allRooms.Where(r => Mathf.Abs(r.frame.position.y - t.position.y) < 0.5f && Mathf.Abs(r.frame.position.z - p.z) < 30f)
                                   .OrderBy(r => Mathf.Abs(r.frame.position.x - p.x) + Mathf.Abs(r.frame.position.z - p.z) * 0.01f).FirstOrDefault();
                if (near == null) continue;
                Transform gp;
                if (!groups.TryGetValue(near.area, out gp)) { gp = Group(t, "By " + near.title, Vector3.zero); groups[near.area] = gp; }
                k.SetParent(gp, true);
            }
            foreach (var kv in groups) byArea.Add(new KeyValuePair<int, GameObject>(kv.Key, kv.Value.gameObject));
        }
        byArea = byArea.OrderBy(kv => kv.Key).ToList();
        var first = new int[areas + 1];
        for (int a = 0, i = 0; a <= areas; a++) { while (i < byArea.Count && byArea[i].Key < a) i++; first[a] = i; }
        var go = new GameObject("Culler");
        go.transform.SetParent(root, false);
        var cu = Add<FirCuller>(go);
        foreach (var tp in root.GetComponentsInChildren<FirTeleport>(true)) tp.culler = cu;
        cu.parts = byArea.Select(kv => kv.Value).ToArray(); cu.partArea = byArea.Select(kv => kv.Key).ToArray(); cu.areaFirst = first;
        cu.ax0 = ax0; cu.az0 = az0; cu.ax1 = ax1; cu.az1 = az1; cu.ay0 = ay0; cu.ay1 = ay1;
        cu.interval = 0.25f;
        report.Add("Optimised: " + (made + kept) + " meshes, none static-batched (it would add their vertices to the download), " + made + " that never move; each of the " + areas + " rooms sleeps unless you're in it or passing it (" + byArea.Count + " switchable groups)");
    }
}
#endif
