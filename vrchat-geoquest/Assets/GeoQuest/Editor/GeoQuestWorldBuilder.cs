#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UdonSharp;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

/// <summary>
/// GeoQuest > Build World. Builds the whole game into the open scene: panorama
/// sphere, map table, buttons, score boards, player objects and the location
/// table. Re-run it any time (e.g. after harvesting more places); it replaces
/// the previous "GeoQuest" root object.
/// </summary>
public class GeoQuestWorldBuilder : EditorWindow
{
    const string Root = "Assets/GeoQuest";
    const string Gen = Root + "/Generated";

    [Serializable] class Loc { public int id; public float lat, lon; public string title, country, iso, author, license, page, src, file, source, kind, town, cat; public string[] cats; public float town_km = -1f; }
    [Serializable] class Bounds { public float min_lon = -84.7f, max_lon = -75.1f, min_lat = 33.25f, max_lat = 37.15f; }
    [Serializable] class LocFile { public string region; public Bounds bounds; public float score_km; public Loc[] locations; }

    TextAsset locationsJson;
    [NonSerialized] public int lastPlaceCount;

    /// <summary>Runs Build World with the package's defaults (used by One-Click Setup).</summary>
    public static bool BuildWithDefaults(out int places)
    {
        var b = CreateInstance<GeoQuestWorldBuilder>();
        b.OnEnable();
        bool ok = b.Build(quiet: true);
        places = b.lastPlaceCount;
        DestroyImmediate(b);
        return ok;
    }
    string imageBaseUrl = "https://YOUR-GITHUB-NAME.github.io/YOUR-REPO/p/";
    bool useCommonsUrls;
    int maxPlaces = 10000;
    Texture2D worldMap, lobbyPanorama;

    [MenuItem("GeoQuest/Build World")]
    static void Open() => GetWindow<GeoQuestWorldBuilder>("GeoQuest").minSize = new Vector2(460, 360);

    void OnEnable()
    {
        imageBaseUrl = EditorPrefs.GetString("GeoQuest.baseUrl", imageBaseUrl);
        // A package built by the "GeoQuest photos" workflow carries its photo site's address.
        var site = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/photo_base_url.txt");
        if (site != null && site.text.Trim().StartsWith("https://") && imageBaseUrl.Contains("YOUR-GITHUB-NAME"))
            imageBaseUrl = site.text.Trim();
        useCommonsUrls = EditorPrefs.GetBool("GeoQuest.commons", false);
        locationsJson = locationsJson ?? AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/locations.json");
        worldMap = worldMap ?? AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/NCMap.png");
        lobbyPanorama = lobbyPanorama ?? AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/LobbyPanorama.png");
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1. Host the photos: push this repo to GitHub, enable Pages (GitHub Actions) and run the 'GeoQuest photos' workflow.\n" +
            "2. Paste your Pages URL below and press 'Download locations.json'.\n" +
            "3. Press 'Build World', then build & upload for both PC and Android (Quest).", MessageType.Info);
        imageBaseUrl = EditorGUILayout.TextField("Photo base URL", imageBaseUrl);
        useCommonsUrls = EditorGUILayout.ToggleLeft(
            "Hot-link original photo URLs (testing only; Mapillary links expire)", useCommonsUrls);
        locationsJson = (TextAsset)EditorGUILayout.ObjectField("locations.json", locationsJson, typeof(TextAsset), false);
        maxPlaces = EditorGUILayout.IntField("Max places", maxPlaces);
        worldMap = (Texture2D)EditorGUILayout.ObjectField("Map (NCMap or WorldMap)", worldMap, typeof(Texture2D), false);
        lobbyPanorama = (Texture2D)EditorGUILayout.ObjectField("Lobby panorama", lobbyPanorama, typeof(Texture2D), false);
        EditorPrefs.SetString("GeoQuest.baseUrl", imageBaseUrl);
        EditorPrefs.SetBool("GeoQuest.commons", useCommonsUrls);

        GUILayout.Space(8);
        if (GUILayout.Button("Download locations.json from the photo site", GUILayout.Height(26))) DownloadLocations();
        if (GUILayout.Button("Build World", GUILayout.Height(40))) Build();
    }

    // ------------------------------------------------------------------ data

    string SiteRoot()
    {
        string u = imageBaseUrl.Trim();
        if (!u.EndsWith("/")) u += "/";
        return u.EndsWith("/p/") ? u.Substring(0, u.Length - 2) : u;
    }

    void DownloadLocations()
    {
        string url = SiteRoot() + "locations.json";
        using (var req = UnityWebRequest.Get(url))
        {
            var op = req.SendWebRequest();
            while (!op.isDone) EditorUtility.DisplayProgressBar("GeoQuest", "Downloading " + url, req.downloadProgress);
            EditorUtility.ClearProgressBar();
            if (req.result != UnityWebRequest.Result.Success)
            {
                EditorUtility.DisplayDialog("GeoQuest", "Couldn't download " + url + "\n" + req.error, "OK");
                return;
            }
            Directory.CreateDirectory(Root + "/Data");
            File.WriteAllText(Root + "/Data/locations.json", req.downloadHandler.text);
        }
        AssetDatabase.ImportAsset(Root + "/Data/locations.json");
        locationsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "/Data/locations.json");
        EditorUtility.DisplayDialog("GeoQuest", "Got " + LoadLocs().Length + " places.", "OK");
    }

    LocFile LoadFile()
    {
        string text = locationsJson != null ? locationsJson.text : ReadData("locations.json");
        return string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<LocFile>(text);
    }

    Loc[] LoadLocs()
    {
        if (locationsJson == null && ReadData("locations.json") == null) return new Loc[0];
        var f = LoadFile();
        return (f?.locations ?? new Loc[0]).Where(l => l != null && !string.IsNullOrEmpty(l.src)).Take(maxPlaces).ToArray();
    }

    // ------------------------------------------------------------------ build

    /// <summary>Builds the world into the open scene. Returns false if a prerequisite is missing.</summary>
    public bool Build(bool quiet = false)
    {
        if (TMP_Settings.defaultFontAsset == null)
        {
            EditorUtility.DisplayDialog("GeoQuest", "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
            return false;
        }
        if (FindType("VRCPlayerObject") == null)
        {
            EditorUtility.DisplayDialog("GeoQuest", "This world needs VRChat Worlds SDK 3.7.0 or newer (Player Objects). Update it in the VRChat Creator Companion.", "OK");
            return false;
        }
        if (!EnsureProgramAssets(out _)) return false;
        string missing = ImportMissingAssets();
        if (missing != null)
        {
            EditorUtility.DisplayDialog("GeoQuest", "These GeoQuest files haven't finished importing yet:\n\n" + missing +
                "\n\nWait for Unity to finish importing (the spinner in the bottom-right corner), then try again.", "OK");
            return false;
        }

        var locs = LoadLocs();
        if (locs.Length == 0 && !EditorUtility.DisplayDialog("GeoQuest",
                "No places found in locations.json. Build an empty world anyway?", "Build", "Cancel")) return false;

        Directory.CreateDirectory(Gen);
        // The textures' import settings ship in their .meta files; this only reimports one whose settings were changed.
        // Re-load after configuring: a reimport can leave the old in-memory texture invalid.
        worldMap = ConfigureTexture(worldMap ? worldMap : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/NCMap.png"), 4096, true);
        lobbyPanorama = ConfigureTexture(lobbyPanorama ? lobbyPanorama : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/LobbyPanorama.png"), 2048, false);
        if (worldMap == null) Debug.LogError("GeoQuest: couldn't find the map texture at " + Root + "/Textures/NCMap.png");

        var old = GameObject.Find("GeoQuest");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject("GeoQuest");
        Undo.RegisterCreatedObjectUndo(root, "Build GeoQuest");

        // ---- materials
        // The map and panorama materials ship ready-made in Materials/ with their textures assigned.
        // County picker data: an id per pixel, and a 128x1 texture the game repaints as counties are switched.
        var idTex = ConfigureDataTexture(Root + "/Textures/CountyIds.png");
        var selTex = ConfigureDataTexture(Root + "/Textures/CountySelection.png");
        var panoMat = BakedMat("Panorama", Shader.Find("GeoQuest/Panorama"), ("_MainTex", lobbyPanorama));
        var mapMat = BakedMat("Map", Shader.Find("GeoQuest/Map") ?? Shader.Find("Unlit/Texture"),
                              ("_MainTex", worldMap), ("_IdTex", idTex), ("_SelTex", selTex));
        var screenMat = Mat("PhotoScreen", Shader.Find("Unlit/Texture"), Color.white);
        var cMine = Mat("PinMine", ColorShader(), new Color(0.2f, 0.9f, 0.3f));
        var cAnswer = Mat("PinAnswer", ColorShader(), new Color(1f, 0.2f, 0.2f));
        var cOther = Mat("PinOther", ColorShader(), new Color(0.3f, 0.6f, 1f));
        var cHover = Mat("Hover", ColorShader(), Color.white);
        var cLine = Mat("Line", ColorShader(), new Color(1f, 0.95f, 0.3f));
        var cLaser = Mat("Laser", ColorShader(), new Color(0.6f, 0.9f, 1f));
        var cFloor = Mat("Floor", ColorShader(), new Color(0.12f, 0.13f, 0.15f));
        var cFrame = Mat("Frame", ColorShader(), new Color(0.32f, 0.22f, 0.14f));
        var cBoard = Mat("Board", ColorShader(), new Color(0.06f, 0.07f, 0.1f));
        var cBtn = Mat("Button", ColorShader(), new Color(0.22f, 0.28f, 0.38f));
        var cGo = Mat("ButtonGo", ColorShader(), new Color(0.15f, 0.6f, 0.25f));
        var cWarn = Mat("ButtonWarn", ColorShader(), new Color(0.6f, 0.3f, 0.15f));
        var fontMat = FontMaterial();

        // ---- panorama sphere (radius 100 m, sampled by view direction so it behaves like a skybox)
        var sphere = Prim(PrimitiveType.Sphere, "PanoramaSphere", root.transform, Vector3.zero, Vector3.one * 200f, panoMat, false);

        // ---- big screen for flat (non-360) photos, straight ahead above the map
        var screen = Prim(PrimitiveType.Quad, "PhotoScreen", root.transform, new Vector3(0, 4.1f, 6.2f), new Vector3(7.2f, 5.4f, 1f), screenMat, false);
        screen.SetActive(false);

        // ---- floor: invisible walkable area plus a small visible disc
        var floor = new GameObject("Floor");
        floor.transform.SetParent(root.transform, false);
        // Play area: z from about -5.6 (behind the floor map) to +2 (the map table).
        floor.transform.localPosition = new Vector3(0, -0.05f, -1.8f);
        floor.AddComponent<BoxCollider>().size = new Vector3(9f, 0.1f, 8f);
        Prim(PrimitiveType.Cylinder, "FloorDisc", root.transform, new Vector3(0, -0.005f, 0f), new Vector3(2.4f, 0.005f, 2.4f), cFloor, false);
        // invisible walls so nobody walks off into the photo
        for (int i = 0; i < 4; i++)
        {
            var w = new GameObject("Wall" + i);
            w.transform.SetParent(root.transform, false);
            w.transform.localRotation = Quaternion.Euler(0, i * 90, 0);
            float half = i % 2 == 0 ? 3.9f : 4.4f;
            w.transform.localPosition = w.transform.localRotation * new Vector3(0, 1.5f, half) + new Vector3(0, 0, -1.8f);
            w.AddComponent<BoxCollider>().size = new Vector3(i % 2 == 0 ? 9f : 8f, 3f, 0.1f);
        }

        var spawn = new GameObject("Spawn").transform;
        spawn.SetParent(root.transform, false);
        spawn.localPosition = new Vector3(0, 0, -0.7f);

        // ---- map table
        var mapRoot = new GameObject("MapTable").transform;
        mapRoot.SetParent(root.transform, false);
        mapRoot.localPosition = new Vector3(0, 1.05f, 0.75f);
        mapRoot.localRotation = Quaternion.Euler(35f, 0, 0);
        const float W = 2f, H = 1f;
        var quad = Prim(PrimitiveType.Quad, "Map", mapRoot, Vector3.zero, new Vector3(W, H, 1), mapMat, false);
        var mapCol = quad.AddComponent<BoxCollider>();
        mapCol.size = new Vector3(1, 1, 0.02f);
        Prim(PrimitiveType.Cube, "Frame", mapRoot, new Vector3(0, -0.28f, 0.025f), new Vector3(W + 0.08f, H + 0.76f, 0.03f), cFrame, false);
        Prim(PrimitiveType.Cylinder, "Leg", root.transform, new Vector3(0, 0.45f, 0.95f), new Vector3(0.08f, 0.45f, 0.08f), cFrame, false);
        var pinRoot = new GameObject("Pins").transform;
        pinRoot.SetParent(mapRoot, false);

        var myPin = Prim(PrimitiveType.Sphere, "MyPin", pinRoot, Vector3.zero, Vector3.one * 0.035f, cMine, false);
        var answerPin = Prim(PrimitiveType.Sphere, "AnswerPin", pinRoot, Vector3.zero, Vector3.one * 0.05f, cAnswer, false);
        var hover = Prim(PrimitiveType.Sphere, "Hover", pinRoot, Vector3.zero, Vector3.one * 0.018f, cHover, false);
        var myLine = MakeLine("MyLine", pinRoot, cLine, 0.006f, false);
        const int Others = 16;
        var otherPins = new Transform[Others];
        var otherLabels = new TextMeshPro[Others];
        var otherLines = new LineRenderer[Others];
        for (int i = 0; i < Others; i++)
        {
            var holder = new GameObject("OtherPin" + i).transform;
            holder.SetParent(pinRoot, false);
            otherPins[i] = holder;
            Prim(PrimitiveType.Sphere, "Dot", holder, Vector3.zero, Vector3.one * 0.03f, cOther, false);
            var lab = Text("Label", holder, new Vector3(0, 0.035f, -0.01f), new Vector2(0.5f, 0.05f), 0.25f, fontMat, "");
            lab.enableAutoSizing = false;
            lab.fontSize = 0.25f;
            lab.enableWordWrapping = false;
            otherLabels[i] = lab;
            otherLines[i] = MakeLine("OtherLine" + i, pinRoot, cOther, 0.004f, false);
            otherPins[i].gameObject.SetActive(false);
        }
        var laser = MakeLine("Laser", root.transform, cLaser, 0.004f, true);

        // ---- text boards
        // Status sits above the scores on the left so the photo screen ahead stays clear.
        var status = Board("StatusBoard", root.transform, new Vector3(-1.75f, 2.85f, 1.15f), new Vector2(1.6f, 0.75f), cBoard, fontMat, out _);
        var score = Board("ScoreBoard", root.transform, new Vector3(-1.75f, 1.55f, 1.15f), new Vector2(1.3f, 1.6f), cBoard, fontMat, out _);
        score.alignment = TextAlignmentOptions.TopLeft;
        var info = Board("InfoBoard", root.transform, new Vector3(1.75f, 1.55f, 1.15f), new Vector2(1.3f, 1.2f), cBoard, fontMat, out _);
        info.text = "";

        // ---- manager + map behaviours
        var mgrGo = new GameObject("GeoGameManager");
        mgrGo.transform.SetParent(root.transform, false);
        var mgr = mgrGo.AddComponent<GeoGameManager>();
        Setup(mgr);
        var map = quad.AddComponent<MapBoard>();
        Setup(map);

        // ---- buttons (laid out under the map, in map-local space)
        float by = -H / 2 - 0.1f;
        Vector3 Bp(float x, float y = 0) => new Vector3(x, by + y, -0.04f);
        var bs = new Vector3(0.16f, 0.1f, 0.05f);
        Button("Zoom +", mapRoot, Bp(-0.9f), bs, cBtn, fontMat, map, nameof(MapBoard.ZoomIn));
        Button("Zoom -", mapRoot, Bp(-0.72f), bs, cBtn, fontMat, map, nameof(MapBoard.ZoomOut));
        Button("<", mapRoot, Bp(-0.52f), bs, cBtn, fontMat, map, nameof(MapBoard.PanLeft));
        Button(">", mapRoot, Bp(-0.34f), bs, cBtn, fontMat, map, nameof(MapBoard.PanRight));
        Button("^", mapRoot, Bp(-0.16f), bs, cBtn, fontMat, map, nameof(MapBoard.PanUp));
        Button("v", mapRoot, Bp(0.02f), bs, cBtn, fontMat, map, nameof(MapBoard.PanDown));
        Button("Boards", mapRoot, Bp(-0.75f, -0.26f), new Vector3(0.4f, 0.1f, 0.05f), cBtn, fontMat, mgr, nameof(GeoGameManager.ToggleBoards));
        mgr.boardObjects = new[] { status.transform.parent.gameObject, score.transform.parent.gameObject, info.transform.parent.gameObject };
        Button("Music on/off", mapRoot, Bp(-0.75f, -0.39f), new Vector3(0.4f, 0.1f, 0.05f), cBtn, fontMat, mgr, nameof(GeoGameManager.ToggleMusic));
        Button("Units: km / miles", mapRoot, Bp(-0.25f, -0.26f), new Vector3(0.5f, 0.1f, 0.05f), cBtn, fontMat, mgr, nameof(GeoGameManager.ToggleUnits));
        Button("Fix laser aim", mapRoot, Bp(-0.25f, -0.13f), new Vector3(0.5f, 0.1f, 0.05f), cBtn, fontMat, map, nameof(MapBoard.StartCalibration));
        var calib = new GameObject("AimTarget");
        calib.transform.SetParent(pinRoot, false);
        calib.transform.localPosition = new Vector3(0, 0, -0.03f);
        Prim(PrimitiveType.Sphere, "Dot", calib.transform, Vector3.zero, Vector3.one * 0.07f, cAnswer, false);
        Text("Hint", calib.transform, new Vector3(0, 0.13f, -0.01f), new Vector2(1.6f, 0.14f), 0.7f, fontMat,
            "<b>Point your controller at the red dot and pull the trigger</b>").color = new Color(0.75f, 0.1f, 0.1f);
        map.calibrationTarget = calib;
        map.aimReadout = Text("AimReadout", mapRoot, Bp(-0.25f, -0.2f), new Vector2(0.5f, 0.035f), 0.22f, fontMat, "aim 0, 0, 0");
        var zoomText = Text("ZoomText", mapRoot, Bp(-0.81f, -0.1f), new Vector2(0.4f, 0.08f), 0.5f, fontMat, "x1");

        var big = new Vector3(0.3f, 0.1f, 0.05f);
        var guessBtn = Button("GUESS!", mapRoot, Bp(0.42f), big, cGo, fontMat, mgr, nameof(GeoGameManager.SubmitGuess));
        var skipBtn = Button("Skip photo", mapRoot, Bp(0.75f), big, cWarn, fontMat, mgr, nameof(GeoGameManager.Reroll));
        var endBtn = Button("End round", mapRoot, Bp(0.75f, -0.13f), big, cWarn, fontMat, mgr, nameof(GeoGameManager.EndRoundNow));
        var startBtn = Button("START", mapRoot, Bp(0.42f), big, cGo, fontMat, mgr, nameof(GeoGameManager.StartGame));
        var roundsBtn = Button("Rounds", mapRoot, Bp(0.75f), big, cBtn, fontMat, mgr, nameof(GeoGameManager.CycleRounds));
        var timerBtn = Button("Timer", mapRoot, Bp(0.75f, -0.13f), big, cBtn, fontMat, mgr, nameof(GeoGameManager.CycleTimer));
        var modeBtn = Button("Photo type", mapRoot, Bp(0.42f, -0.13f), big, cBtn, fontMat, mgr, nameof(GeoGameManager.CycleMode));
        // ---- county sub-menu: A-Z pages of 20, opened by the Counties button
        var menuRoot = new GameObject("CountyMenu").transform;
        menuRoot.SetParent(root.transform, false);
        // Straight ahead, above the map table (the flat-photo screen is hidden in the lobby).
        menuRoot.localPosition = new Vector3(0, 2.55f, 1.6f);
        menuRoot.localRotation = Quaternion.LookRotation(new Vector3(0, 0, 1f));
        var menu = menuRoot.gameObject.AddComponent<GeoCountyMenu>();
        Setup(menu);
        var panel = new GameObject("Panel").transform;
        panel.SetParent(menuRoot, false);
        Prim(PrimitiveType.Quad, "Background", panel, new Vector3(0, 0, 0.02f), new Vector3(1.6f, 1.85f, 1), cBoard, false);
        var menuTitle = Text("Title", panel, new Vector3(0, 0.8f, 0), new Vector2(1.5f, 0.14f), 0.7f, fontMat, "COUNTIES");
        var cRowOn = Mat("CountyOn", ColorShader(), new Color(0.15f, 0.6f, 0.25f));
        var cRowOff = Mat("CountyOff", ColorShader(), new Color(0.16f, 0.18f, 0.22f));
        var rowSize = new Vector3(0.72f, 0.105f, 0.04f);
        var rowLabels = new TextMeshPro[20];
        var rowVisuals = new Renderer[20];
        var rowObjects = new GameObject[20];
        for (int i = 0; i < 20; i++)
        {
            // two columns of ten, reading down the left column first
            var rp = new Vector3(i < 10 ? -0.38f : 0.38f, 0.62f - (i % 10) * 0.125f, -0.03f);
            var row = Button("County " + i, panel, rp, rowSize, cRowOn, fontMat, menu, "Row" + i);
            var rowUdon = Backing(row.GetComponent<GeoButton>());
            if (rowUdon != null) rowUdon.interactText = "On / off";
            rowObjects[i] = row;
            rowVisuals[i] = row.transform.Find("Visual").GetComponent<Renderer>();
            rowLabels[i] = row.GetComponentInChildren<TextMeshPro>();
        }
        var fs = new Vector3(0.27f, 0.11f, 0.04f);
        Button("< Prev", panel, new Vector3(-0.6f, -0.75f, -0.03f), fs, cBtn, fontMat, menu, nameof(GeoCountyMenu.PrevPage));
        Button("Next >", panel, new Vector3(-0.3f, -0.75f, -0.03f), fs, cBtn, fontMat, menu, nameof(GeoCountyMenu.NextPage));
        Button("All", panel, new Vector3(0f, -0.75f, -0.03f), fs, cGo, fontMat, menu, nameof(GeoCountyMenu.All));
        Button("Clear", panel, new Vector3(0.3f, -0.75f, -0.03f), fs, cWarn, fontMat, menu, nameof(GeoCountyMenu.Clear));
        Button("Close", panel, new Vector3(0.6f, -0.75f, -0.03f), fs, cBtn, fontMat, menu, nameof(GeoCountyMenu.Close));
        menu.game = mgr;
        menu.panel = panel.gameObject;
        menu.titleText = menuTitle;
        menu.rowLabels = rowLabels;
        menu.rowVisuals = rowVisuals;
        menu.rowObjects = rowObjects;
        menu.onMaterial = cRowOn;
        menu.offMaterial = cRowOff;
        mgr.countyMenu = menu;
        var countiesBtn = Button("Counties", mapRoot, Bp(0.585f, -0.26f), new Vector3(0.63f, 0.1f, 0.05f), cGo, fontMat, menu, nameof(GeoCountyMenu.ToggleOpen));

        // ---- categories menu (same spot as the county menu; opening one closes the other)
        var catRoot = new GameObject("CategoryMenu").transform;
        catRoot.SetParent(root.transform, false);
        catRoot.localPosition = menuRoot.localPosition;
        catRoot.localRotation = menuRoot.localRotation;
        var catMenu = catRoot.gameObject.AddComponent<GeoCategoryMenu>();
        Setup(catMenu);
        var catPanel = new GameObject("Panel").transform;
        catPanel.SetParent(catRoot, false);
        Prim(PrimitiveType.Quad, "Background", catPanel, new Vector3(0, 0, 0.02f), new Vector3(1.2f, 1.0f, 1), cBoard, false);
        var catTitle = Text("Title", catPanel, new Vector3(0, 0.38f, 0), new Vector2(1.1f, 0.13f), 0.65f, fontMat, "CATEGORIES");
        var catLabels = new TextMeshPro[4];
        var catVisuals = new Renderer[4];
        for (int k = 0; k < 4; k++)
        {
            var row = Button("Category " + k, catPanel, new Vector3(0, 0.2f - k * 0.13f, -0.03f), new Vector3(1.05f, 0.11f, 0.04f), cRowOn, fontMat, catMenu, "Row" + k);
            var rowUdon = Backing(row.GetComponent<GeoButton>());
            if (rowUdon != null) rowUdon.interactText = "On / off";
            catVisuals[k] = row.transform.Find("Visual").GetComponent<Renderer>();
            catLabels[k] = row.GetComponentInChildren<TextMeshPro>();
        }
        Button("All", catPanel, new Vector3(-0.27f, -0.38f, -0.03f), new Vector3(0.4f, 0.11f, 0.04f), cGo, fontMat, catMenu, nameof(GeoCategoryMenu.All));
        Button("Close", catPanel, new Vector3(0.27f, -0.38f, -0.03f), new Vector3(0.4f, 0.11f, 0.04f), cBtn, fontMat, catMenu, nameof(GeoCategoryMenu.Close));
        catMenu.game = mgr;
        catMenu.panel = catPanel.gameObject;
        catMenu.countyMenu = menu;
        catMenu.titleText = catTitle;
        catMenu.rowLabels = catLabels;
        catMenu.rowVisuals = catVisuals;
        catMenu.onMaterial = cRowOn;
        catMenu.offMaterial = cRowOff;
        menu.categoryMenu = catMenu;
        mgr.categoryMenu = catMenu;
        mgr.categoryNames = new[] { "Interstates & highways", "Towns & cities", "Country roads", "Middle of nowhere" };
        var categoriesBtn = Button("Categories", mapRoot, Bp(0.585f, -0.39f), new Vector3(0.63f, 0.1f, 0.05f), cGo, fontMat, catMenu, nameof(GeoCategoryMenu.ToggleOpen));
        var nextBtn = Button("Next round", mapRoot, Bp(0.42f), big, cGo, fontMat, mgr, nameof(GeoGameManager.NextRound));
        var lobbyBtn = Button("Quit to lobby", mapRoot, Bp(0.75f), big, cWarn, fontMat, mgr, nameof(GeoGameManager.BackToLobby));

        // ---- big NC floor map behind the spawn, with grabbable pins
        const float FW = 6f, FH = 3f;
        var floorMap = new GameObject("FloorMap").transform;
        floorMap.SetParent(root.transform, false);
        floorMap.localPosition = new Vector3(0, 0.004f, -3.9f);   // local x = east, local z = north
        var fm = Prim(PrimitiveType.Quad, "MapSurface", floorMap, Vector3.zero, new Vector3(FW, FH, 1f), mapMat, false);
        fm.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        Prim(PrimitiveType.Cube, "Border", floorMap, new Vector3(0, -0.006f, 0), new Vector3(FW + 0.2f, 0.004f, FH + 0.2f), cFrame, false);
        var floorLabel = Text("Hint", floorMap, new Vector3(0, 0.01f, -FH / 2 - 0.25f), new Vector2(4f, 0.3f), 1.2f, fontMat,
            "Grab a pin from the rack and drop it on the map to guess");
        floorLabel.transform.localRotation = Quaternion.Euler(90f, 0, 0);
        var cBeam = Mat("AnswerBeam", ColorShader(), new Color(1f, 0.15f, 0.15f));
        var beam = new GameObject("AnswerBeam").transform;
        beam.SetParent(root.transform, false);
        Prim(PrimitiveType.Cylinder, "Beam", beam, new Vector3(0, 1.2f, 0), new Vector3(0.05f, 1.2f, 0.05f), cBeam, false);
        Prim(PrimitiveType.Sphere, "Spot", beam, Vector3.zero, new Vector3(0.18f, 0.02f, 0.18f), cBeam, false);
        beam.gameObject.SetActive(false);
        mgr.floorMap = floorMap;
        mgr.floorMapWidth = FW;
        mgr.floorMapHeight = FH;
        mgr.floorAnswerBeam = beam;
        mgr.gameArea = spawn;

        // ---- round music (2D, quiet for players away from the game area; the game handles that)
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/RoundMusic.ogg");
        if (clip != null)
        {
            var musicGo = new GameObject("RoundMusic");
            musicGo.transform.SetParent(root.transform, false);
            musicGo.transform.position = spawn.position;
            var music = musicGo.AddComponent<AudioSource>();
            music.clip = clip;
            music.playOnAwake = false;
            music.loop = true;
            music.volume = 0.35f;
            music.spatialBlend = 0f;
            music.dopplerLevel = 0f;
            mgr.roundMusic = music;
        }
        else Debug.LogWarning("GeoQuest: no round music at " + Root + "/Audio/RoundMusic.ogg");

        var rackRoot = new GameObject("PinRack").transform;
        rackRoot.SetParent(root.transform, false);
        rackRoot.localPosition = new Vector3(3.7f, 0, -3.9f);
        rackRoot.localRotation = Quaternion.Euler(0, -90f, 0);
        Prim(PrimitiveType.Cube, "Table", rackRoot, new Vector3(0, 0.42f, 0), new Vector3(1.4f, 0.84f, 0.45f), cFrame, false)
            .AddComponent<BoxCollider>();
        var rack = rackRoot.gameObject.AddComponent<GeoPinRack>();
        Setup(rack);
        Color[] pinColors = { new Color(0.95f, 0.25f, 0.25f), new Color(0.25f, 0.55f, 1f), new Color(0.3f, 0.85f, 0.35f),
                              new Color(1f, 0.8f, 0.2f), new Color(0.75f, 0.4f, 0.95f), new Color(1f, 0.5f, 0.15f) };
        var cNeedle = Mat("PinNeedle", ColorShader(), new Color(0.8f, 0.8f, 0.85f));
        const int PinCount = 12;
        var syncs = new VRCObjectSync[PinCount];
        for (int i = 0; i < PinCount; i++)
        {
            var pin = new GameObject("FloorPin" + i);
            pin.transform.SetParent(rackRoot, false);
            pin.transform.localPosition = new Vector3(-0.6f + i * 0.11f, 0.86f, 0);
            var cHead = Mat("PinHead" + (i % pinColors.Length), ColorShader(), pinColors[i % pinColors.Length]);
            Prim(PrimitiveType.Cylinder, "Needle", pin.transform, new Vector3(0, 0.07f, 0), new Vector3(0.012f, 0.07f, 0.012f), cNeedle, false);
            Prim(PrimitiveType.Sphere, "Head", pin.transform, new Vector3(0, 0.17f, 0), Vector3.one * 0.07f, cHead, false);
            var col = pin.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.1f, 0);
            col.size = new Vector3(0.07f, 0.2f, 0.07f);
            var rb = pin.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.FreezeRotation;   // pins land standing up
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var pickup = pin.AddComponent<VRCPickup>();
            pickup.InteractionText = "Pin";
            pickup.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.No;
            syncs[i] = pin.AddComponent<VRCObjectSync>();
            var fp = pin.AddComponent<GeoFloorPin>();
            Setup(fp);
            fp.game = mgr;
            fp.floorMap = floorMap;
            fp.width = FW;
            fp.height = FH;
        }
        rack.pins = syncs;
        Button("Reset pins", rackRoot, new Vector3(0, 1.15f, 0.1f), new Vector3(0.36f, 0.12f, 0.05f), cWarn, fontMat, rack, nameof(GeoPinRack.ResetPins))
            .transform.localRotation = Quaternion.Euler(0, 180f, 0);

        // ---- hangout room, far away (beyond the 500 m view distance) so neither area can see the other
        var hangSpawn = BuildHangout(root.transform, new Vector3(2000f, 0, 0), spawn, mapMat, fontMat, cBtn, cGo, cWarn);
        var toHang = Button("Hangout", root.transform, new Vector3(-2.6f, 1.1f, -0.6f), new Vector3(0.45f, 0.18f, 0.06f), cBtn, fontMat, null, "");
        toHang.transform.localRotation = Quaternion.Euler(0, -60f, 0);
        TeleportButton(toHang, hangSpawn);

        // ---- player objects (one PlayerGuess per player)
        var tmplGo = new GameObject("PlayerGuess (per player)");
        tmplGo.transform.SetParent(root.transform, false);
        tmplGo.AddComponent(FindType("VRCPlayerObject"));
        var tmpl = tmplGo.AddComponent<PlayerGuess>();
        Setup(tmpl);

        // ---- wire everything
        map.game = mgr;
        map.mapRenderer = quad.GetComponent<Renderer>();
        map.mapCollider = mapCol;
        map.pinRoot = pinRoot;
        map.width = W; map.height = H;
        var file = LoadFile();
        bool world = file != null && file.region == "world";
        var bounds = world ? new Bounds { min_lon = -180, max_lon = 180, min_lat = -90, max_lat = 90 }
                           : (file?.bounds != null && file.bounds.max_lon > file.bounds.min_lon ? file.bounds : new Bounds());
        map.minLon = bounds.min_lon; map.maxLon = bounds.max_lon;
        map.minLat = bounds.min_lat; map.maxLat = bounds.max_lat;
        mgr.scoreScaleKm = file != null && file.score_km > 0 ? file.score_km : (world ? 1500f : 90f);
        mgr.gameTitle = world ? "GEOQUEST" : "GEOQUEST: NORTH CAROLINA";
        map.myPin = myPin.transform;
        map.answerPin = answerPin.transform;
        map.hoverDot = hover.transform;
        map.otherPins = otherPins;
        map.otherLabels = otherLabels;
        map.myLine = myLine;
        map.otherLines = otherLines;
        map.laser = laser;
        map.zoomText = zoomText;

        mgr.panoramaMaterial = panoMat;
        mgr.lobbyPanorama = lobbyPanorama;
        mgr.map = map;
        mgr.guessTemplate = tmpl;
        mgr.statusText = status;
        mgr.scoreboardText = score;
        mgr.infoText = info;
        mgr.lobbyObjects = new[] { startBtn, roundsBtn, timerBtn, modeBtn, countiesBtn, categoriesBtn };
        mgr.photoScreen = screen.transform;
        mgr.screenMaterial = screenMat;
        mgr.screenHeight = 5.4f;
        mgr.screenMaxWidth = 10.8f;
        mgr.guessObjects = new[] { guessBtn, skipBtn, endBtn };
        mgr.revealObjects = new[] { nextBtn, lobbyBtn };

        mgr.urls = new VRCUrl[locs.Length];
        mgr.lats = new float[locs.Length];
        mgr.lons = new float[locs.Length];
        mgr.titles = new string[locs.Length];
        mgr.countries = new string[locs.Length];
        mgr.credits = new string[locs.Length];
        mgr.kinds = new int[locs.Length];
        mgr.townKm = new float[locs.Length];
        mgr.locCatBits = new int[locs.Length];
        string baseUrl = imageBaseUrl.Trim();
        if (!baseUrl.EndsWith("/")) baseUrl += "/";
        for (int i = 0; i < locs.Length; i++)
        {
            var l = locs[i];
            mgr.urls[i] = new VRCUrl(useCommonsUrls ? l.src : baseUrl + (string.IsNullOrEmpty(l.file) ? l.id.ToString("D5") + ".jpg" : l.file));
            mgr.lats[i] = l.lat;
            mgr.lons[i] = l.lon;
            bool hasTown = !string.IsNullOrEmpty(l.town) && l.town_km >= 0f;
            mgr.titles[i] = hasTown ? l.town : (l.title ?? "");
            mgr.townKm[i] = hasTown ? l.town_km : -1f;
            mgr.locCatBits[i] = CategoryBits(l.cats != null && l.cats.Length > 0 ? l.cats : new[] { l.cat });
            mgr.countries[i] = l.country ?? "";
            mgr.kinds[i] = l.kind == "flat" ? 1 : 0;
            mgr.credits[i] = (l.author ?? "Unknown") + " (" + l.license + "), " + (string.IsNullOrEmpty(l.source) ? "Wikimedia Commons" : l.source);
        }
        if (world) { mgr.countyNames = new string[0]; mgr.locCounty = new int[locs.Length]; }
        else FillCounties(mgr, locs, idTex, selTex, bounds);

        foreach (var b in new UdonSharpBehaviour[] { mgr, map, tmpl }) Sync(b);
        foreach (var b in root.GetComponentsInChildren<UdonSharpBehaviour>(true)) Sync(b);

        // start states
        foreach (var g in mgr.guessObjects.Concat(mgr.revealObjects)) g.SetActive(false);
        myPin.SetActive(false); answerPin.SetActive(false); hover.SetActive(false);

        SetupDescriptor(hangSpawn);  // people arrive in the hangout; a button takes them to the game
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;
        RenderSettings.fog = false;

        AssetDatabase.SaveAssets();  // write the materials' textures/colours to disk, not just memory
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        if (!quiet)
            EditorUtility.DisplayDialog("GeoQuest", "Built with " + locs.Length + " places.\n\nSave the scene, then build & test / upload for PC and for Android (Quest).", "Nice");
        lastPlaceCount = locs.Length;
        return true;
    }

    // ------------------------------------------------------------------ helpers

    static readonly string[] CategoryKeys = { "highway", "town", "country", "remote" };

    /// <summary>["country", "remote"] -> bits for GeoGameManager.locCatBits.</summary>
    static int CategoryBits(string[] cats)
    {
        int bits = 0;
        foreach (var c in cats)
        {
            int k = Array.IndexOf(CategoryKeys, c);
            if (k >= 0) bits |= 1 << k;
        }
        return bits;
    }

    static Type FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
        .FirstOrDefault(t => t.Name == name && typeof(Component).IsAssignableFrom(t));

    static Shader ColorShader() => Shader.Find("GeoQuest/UnlitColor");

    static Material Mat(string name, Shader shader, Color c, Texture tex = null)
    {
        string path = Gen + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(shader);
        m.shader = shader;
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (tex != null) m.mainTexture = tex;
        m.enableInstancing = true;
        if (isNew) AssetDatabase.CreateAsset(m, path);  // created with its colour + texture already set
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A material shipped in Materials/ (made by tools/make_materials.py), checked so every texture
    /// slot holds the right texture; made under Generated/ if it isn't there.</summary>
    static Material BakedMat(string name, Shader shader, params (string prop, Texture tex)[] texs)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/" + name + ".mat") ?? Mat(name, shader, Color.white);
        if (shader != null && m.shader != shader) m.shader = shader;
        bool changed = false;
        foreach (var (prop, tex) in texs)
            if (tex != null && m.HasProperty(prop) && m.GetTexture(prop) != tex) { m.SetTexture(prop, tex); changed = true; }
        if (changed) { EditorUtility.SetDirty(m); AssetDatabase.SaveAssets(); }
        return m;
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

    static Texture2D ConfigureTexture(Texture2D t, int max, bool mips)
    {
        if (t == null) return null;
        string path = AssetDatabase.GetAssetPath(t);
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return t;
        var android = imp.GetPlatformTextureSettings("Android");
        if (imp.textureType == TextureImporterType.Default && imp.mipmapEnabled == mips && imp.wrapMode == TextureWrapMode.Clamp &&
            imp.maxTextureSize == max && imp.npotScale == TextureImporterNPOTScale.None && android.overridden &&
            android.maxTextureSize == max && android.format == TextureImporterFormat.ASTC_6x6)
            return t;  // already set up (the shipped .meta has these settings)
        imp.textureType = TextureImporterType.Default;
        imp.mipmapEnabled = mips;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.maxTextureSize = max;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        { name = "Android", overridden = true, maxTextureSize = max, format = TextureImporterFormat.ASTC_6x6 });
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Exact-value lookup texture: readable, uncompressed, linear, point sampled, no mipmaps.</summary>
    static Texture2D ConfigureDataTexture(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) { Debug.LogError("GeoQuest: missing " + path); return null; }
        if (imp.textureType == TextureImporterType.Default && !imp.sRGBTexture && imp.isReadable && !imp.mipmapEnabled &&
            imp.filterMode == FilterMode.Point && imp.textureCompression == TextureImporterCompression.Uncompressed)
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);  // already set up
        imp.textureType = TextureImporterType.Default;
        imp.sRGBTexture = false;
        imp.isReadable = true;
        imp.mipmapEnabled = false;
        imp.filterMode = FilterMode.Point;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.maxTextureSize = 2048;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        foreach (var platform in new[] { "Standalone", "Android" })
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            { name = platform, overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.RGBA32 });
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    [Serializable] class CountyFile { public string[] names; public int gridW, gridH; public string grid; }

    /// <summary>A data file's text, straight from disk if Unity hasn't imported it as a TextAsset yet.</summary>
    static string ReadData(string file)
    {
        string path = Root + "/Data/" + file;
        var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        if (asset != null) return asset.text;
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>County names, the click lookup grid and each place's county, for the in-game county picker.</summary>
    static void FillCounties(GeoGameManager mgr, Loc[] locs, Texture2D idTex, Texture2D selTex, Bounds bounds)
    {
        string text = ReadData("counties.json");
        var file = text != null ? JsonUtility.FromJson<CountyFile>(text) : null;
        var names = file?.names;
        mgr.locCounty = new int[locs.Length];
        for (int i = 0; i < locs.Length; i++) mgr.locCounty[i] = -1;

        // The lookup grid is baked into counties.json (tools/make_county_data.py); older files need the id texture.
        int GW = 512, GH = 256;
        byte[] grid = null;
        if (names != null && !string.IsNullOrEmpty(file.grid) && file.gridW > 0 && file.gridH > 0)
        {
            try { grid = Convert.FromBase64String(file.grid); GW = file.gridW; GH = file.gridH; }
            catch (FormatException) { grid = null; }
            if (grid != null && grid.Length != GW * GH) grid = null;
        }
        if (grid == null && names != null && idTex != null && idTex.isReadable)
        {
            GW = 512; GH = 256;
            var px = idTex.GetPixels32();
            grid = new byte[GW * GH];
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < GW; x++)
                    grid[y * GW + x] = px[(y * idTex.height / GH) * idTex.width + (x * idTex.width / GW)].r;
        }
        mgr.selectionTexture = selTex;
        if (names == null || grid == null)
        {
            // No counties.json or grid: use the game's built-in county list and match places by their label.
            mgr.countyNames = mgr.BuiltInCounties();
            mgr.countyGrid = new byte[0];
            mgr.gridW = 0;
            mgr.gridH = 0;
            for (int i = 0; i < locs.Length; i++) mgr.locCounty[i] = mgr.CountyIndex(locs[i].country);
            Debug.Log("GeoQuest: county lookup grid not found, so places are matched to counties by name.");
            return;
        }
        mgr.countyNames = names;
        mgr.countyGrid = grid;
        mgr.gridW = GW;
        mgr.gridH = GH;
        mgr.selectionTexture = selTex;

        var byName = new System.Collections.Generic.Dictionary<string, int>();
        for (int i = 0; i < names.Length; i++) byName[names[i] + " County, NC"] = i;
        for (int i = 0; i < locs.Length; i++)
        {
            if (byName.TryGetValue(locs[i].country ?? "", out int c)) { mgr.locCounty[i] = c; continue; }
            // Coastal spots the county outlines miss: use the nearest county on the grid.
            int gx = Mathf.Clamp((int)((locs[i].lon - bounds.min_lon) / (bounds.max_lon - bounds.min_lon) * GW), 0, GW - 1);
            int gy = Mathf.Clamp((int)((locs[i].lat - bounds.min_lat) / (bounds.max_lat - bounds.min_lat) * GH), 0, GH - 1);
            int best = -1;
            for (int r = 0; r <= 12 && best < 0; r++)
                for (int dy = -r; dy <= r && best < 0; dy++)
                    for (int dx = -r; dx <= r && best < 0; dx++)
                    {
                        int x = gx + dx, y = gy + dy;
                        if (x < 0 || y < 0 || x >= GW || y >= GH) continue;
                        if (grid[y * GW + x] < names.Length) best = grid[y * GW + x];
                    }
            mgr.locCounty[i] = best;
        }
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return go;
    }

    static LineRenderer MakeLine(string name, Transform parent, Material mat, float width, bool world)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<LineRenderer>();
        l.sharedMaterial = mat;
        l.useWorldSpace = world;
        l.positionCount = 2;
        l.startWidth = l.endWidth = width;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.enabled = false;
        return l;
    }

    static TextMeshPro Text(string name, Transform parent, Vector3 pos, Vector2 size, float fontMax, Material fontMat, string text)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshPro>();
        t.rectTransform.sizeDelta = size;
        go.transform.localPosition = pos;
        t.fontSharedMaterial = fontMat;
        t.text = text;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = true;
        t.enableAutoSizing = true;
        t.fontSizeMin = 0.1f;
        t.fontSizeMax = fontMax;
        t.richText = true;
        return t;
    }

    static TextMeshPro Board(string name, Transform parent, Vector3 pos, Vector2 size, Material bg, Material fontMat, out GameObject back)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(parent, false);
        holder.localPosition = pos;
        var look = pos - new Vector3(0, pos.y, -0.7f);
        holder.localRotation = Quaternion.LookRotation(new Vector3(look.x, 0, look.z));
        back = Prim(PrimitiveType.Quad, "Background", holder, new Vector3(0, 0, 0.01f), new Vector3(size.x + 0.1f, size.y + 0.1f, 1), bg, false);
        return Text("Text", holder, Vector3.zero, size, 1.2f, fontMat, "GeoQuest");
    }

    static GameObject Button(string label, Transform parent, Vector3 pos, Vector3 size, Material mat, Material fontMat, UdonSharpBehaviour target, string evt)
    {
        var go = new GameObject("Button " + label);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.AddComponent<BoxCollider>().size = size;
        Prim(PrimitiveType.Cube, "Visual", go.transform, Vector3.zero, size, mat, false);
        var t = Text("Label", go.transform, new Vector3(0, 0, -size.z / 2 - 0.002f), new Vector2(size.x * 0.95f, size.y * 0.9f), 0.45f, fontMat, label);
        t.color = Color.white;
        if (target == null) return go;  // caller adds its own behaviour
        var b = go.AddComponent<GeoButton>();
        Setup(b);
        b.target = target;
        b.eventName = evt;
        var udon = Backing(b);
        if (udon != null)
        {
            udon.interactText = label;
            udon.proximity = 4f;
        }
        return go;
    }

    static void TeleportButton(GameObject button, Transform destination)
    {
        var t = button.AddComponent<GeoTeleporter>();
        Setup(t);
        t.destination = destination;
        var udon = Backing(t);
        if (udon != null) { udon.interactText = "Go"; udon.proximity = 4f; }
    }

    /// <summary>Cozy enclosed room with a synced TV. Returns its spawn point.</summary>
    static Transform BuildHangout(Transform parent, Vector3 at, Transform gameSpawn, Material mapMat, Material fontMat,
                                  Material cBtn, Material cGo, Material cWarn)
    {
        var room = new GameObject("Hangout").transform;
        room.SetParent(parent, false);
        room.localPosition = at;
        var cWall = Mat("HangWall", ColorShader(), new Color(0.82f, 0.74f, 0.62f));
        var cWood = Mat("HangFloor", ColorShader(), new Color(0.42f, 0.28f, 0.18f));
        var cCeil = Mat("HangCeiling", ColorShader(), new Color(0.9f, 0.88f, 0.84f));
        var cRug = Mat("HangRug", ColorShader(), new Color(0.2f, 0.32f, 0.5f));
        var cCouch = Mat("HangCouch", ColorShader(), new Color(0.18f, 0.36f, 0.3f));
        var cDark = Mat("HangDark", ColorShader(), new Color(0.04f, 0.04f, 0.05f));
        const float RW = 12f, RD = 10f, RH = 3.6f;

        Prim(PrimitiveType.Cube, "Floor", room, new Vector3(0, -0.1f, 0), new Vector3(RW, 0.2f, RD), cWood, true);
        Prim(PrimitiveType.Cube, "Ceiling", room, new Vector3(0, RH + 0.1f, 0), new Vector3(RW, 0.2f, RD), cCeil, true);
        Prim(PrimitiveType.Cube, "WallN", room, new Vector3(0, RH / 2, RD / 2 + 0.1f), new Vector3(RW, RH, 0.2f), cWall, true);
        Prim(PrimitiveType.Cube, "WallS", room, new Vector3(0, RH / 2, -RD / 2 - 0.1f), new Vector3(RW, RH, 0.2f), cWall, true);
        Prim(PrimitiveType.Cube, "WallE", room, new Vector3(RW / 2 + 0.1f, RH / 2, 0), new Vector3(0.2f, RH, RD), cWall, true);
        Prim(PrimitiveType.Cube, "WallW", room, new Vector3(-RW / 2 - 0.1f, RH / 2, 0), new Vector3(0.2f, RH, RD), cWall, true);
        Prim(PrimitiveType.Cube, "Rug", room, new Vector3(0, 0.005f, 0.5f), new Vector3(5f, 0.01f, 4f), cRug, false);

        // couches facing the TV (north wall)
        foreach (var x in new[] { -2.2f, 2.2f })
        {
            var c = new GameObject("Couch").transform;
            c.SetParent(room, false);
            c.localPosition = new Vector3(x, 0, -1.2f);
            Prim(PrimitiveType.Cube, "Seat", c, new Vector3(0, 0.22f, 0), new Vector3(2.2f, 0.44f, 0.9f), cCouch, true);
            Prim(PrimitiveType.Cube, "Back", c, new Vector3(0, 0.6f, -0.38f), new Vector3(2.2f, 0.8f, 0.2f), cCouch, true);
        }

        // decorative NC map on the west wall
        var wallMap = Prim(PrimitiveType.Quad, "WallMap", room, new Vector3(-RW / 2 + 0.02f, 1.8f, 0), new Vector3(4f, 2f, 1f), mapMat, false);
        wallMap.transform.localRotation = Quaternion.Euler(0, -90f, 0);

        // ---- TV
        var tvRoot = new GameObject("TV").transform;
        tvRoot.SetParent(room, false);
        tvRoot.localPosition = new Vector3(0, 1.75f, RD / 2 - 0.05f);
        Prim(PrimitiveType.Cube, "Bezel", tvRoot, new Vector3(0, 0, 0.02f), new Vector3(3.4f, 1.95f, 0.06f), cDark, false);
        var screenMat = Mat("TVScreen", Shader.Find("Unlit/Texture"), Color.white);
        var tvScreen = Prim(PrimitiveType.Quad, "Screen", tvRoot, new Vector3(0, 0, -0.015f), new Vector3(3.2f, 1.8f, 1f), screenMat, false);
        var off = Prim(PrimitiveType.Quad, "OffScreen", tvRoot, new Vector3(0, 0, -0.02f), new Vector3(3.2f, 1.8f, 1f), cDark, false);
        Text("Logo", off.transform, new Vector3(0, 0, -0.01f), new Vector2(0.9f, 0.3f), 0.12f, fontMat, "GeoQuest TV")
            .transform.localScale = new Vector3(1f / 3.2f, 1f / 1.8f, 1f);

        var playerGo = new GameObject("VideoPlayer");
        playerGo.transform.SetParent(tvRoot, false);
        var player = playerGo.AddComponent<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoPlayer>();
        SetRefs(player, "autoplay", false);
        var screenComp = tvScreen.AddComponent<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoScreen>();
        SetObjectRefs(screenComp, player);
        var speakers = new AudioSource[2];
        for (int i = 0; i < 2; i++)
        {
            var sp = new GameObject(i == 0 ? "SpeakerL" : "SpeakerR");
            sp.transform.SetParent(tvRoot, false);
            sp.transform.localPosition = new Vector3(i == 0 ? -1.9f : 1.9f, 0, 0);
            var a = sp.AddComponent<AudioSource>();
            a.spatialBlend = 1f;
            a.minDistance = 6f;
            a.maxDistance = 20f;
            a.rolloffMode = AudioRolloffMode.Linear;
            a.playOnAwake = false;
            a.volume = 0.6f;
            speakers[i] = a;
            var vs = sp.AddComponent<VRC.SDK3.Video.Components.AVPro.VRCAVProVideoSpeaker>();
            SetObjectRefs(vs, player);
            Prim(PrimitiveType.Cube, "Box", sp.transform, Vector3.zero, new Vector3(0.3f, 0.6f, 0.25f), cDark, false);
        }
        var tvStatus = Text("Status", tvRoot, new Vector3(0, -1.1f, -0.05f), new Vector2(3.2f, 0.18f), 0.9f, fontMat, "Paste a video link below");

        var tv = tvRoot.gameObject.AddComponent<GeoTV>();
        Setup(tv);
        tv.player = player;
        tv.speakers = speakers;
        tv.statusText = tvStatus;
        tv.screenOff = off;

        // URL box + controls on a little stand in front of the couches
        var stand = new GameObject("TVControls").transform;
        stand.SetParent(room, false);
        stand.localPosition = new Vector3(0, 0, 1.6f);
        Prim(PrimitiveType.Cube, "Stand", stand, new Vector3(0, 0.42f, 0.05f), new Vector3(1.6f, 0.84f, 0.1f), cDark, true);
        tv.urlField = UrlBox(stand, new Vector3(0, 0.95f, -0.02f), tv);
        var bs = new Vector3(0.34f, 0.12f, 0.05f);
        Button("Play/Pause", stand, new Vector3(-0.58f, 0.7f, -0.03f), bs, cGo, fontMat, tv, nameof(GeoTV.TogglePause));
        Button("Stop", stand, new Vector3(-0.2f, 0.7f, -0.03f), bs, cWarn, fontMat, tv, nameof(GeoTV.StopVideo));
        Button("Vol -", stand, new Vector3(0.2f, 0.7f, -0.03f), bs, cBtn, fontMat, tv, nameof(GeoTV.VolumeDown));
        Button("Vol +", stand, new Vector3(0.58f, 0.7f, -0.03f), bs, cBtn, fontMat, tv, nameof(GeoTV.VolumeUp));

        // spawn + door to the game
        var spawn = new GameObject("HangoutSpawn").transform;
        spawn.SetParent(room, false);
        spawn.localPosition = new Vector3(0, 0, -3.6f);
        var play = Button("Play GeoQuest", room, new Vector3(-RW / 2 + 0.06f, 1.3f, -2.5f), new Vector3(0.9f, 0.3f, 0.08f), cGo, fontMat, null, "");
        play.transform.localRotation = Quaternion.Euler(0, -90f, 0);
        TeleportButton(play, gameSpawn);
        return spawn;
    }

    /// <summary>World-space canvas with VRChat's URL input field, wired to GeoTV.OnUrlEntered.</summary>
    static VRCUrlInputField UrlBox(Transform parent, Vector3 pos, GeoTV tv)
    {
        var canvasGo = new GameObject("UrlCanvas", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.GraphicRaycaster));
        canvasGo.transform.SetParent(parent, false);
        var crt = (RectTransform)canvasGo.transform;
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        crt.sizeDelta = new Vector2(750, 70);
        crt.localPosition = pos;
        crt.localScale = Vector3.one * 0.002f;
        var shape = FindType("VRCUiShape");
        if (shape != null) canvasGo.AddComponent(shape);

        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var fieldGo = new GameObject("UrlField", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        fieldGo.transform.SetParent(canvasGo.transform, false);
        var frt = (RectTransform)fieldGo.transform;
        frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = frt.offsetMax = Vector2.zero;
        fieldGo.GetComponent<UnityEngine.UI.Image>().color = new Color(0.95f, 0.95f, 0.95f);
        UnityEngine.UI.Text MakeText(string name, string s, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Text));
            go.transform.SetParent(fieldGo.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(14, 6); rt.offsetMax = new Vector2(-14, -6);
            var t = go.GetComponent<UnityEngine.UI.Text>();
            t.font = font; t.fontSize = 34; t.color = c; t.text = s;
            t.alignment = TextAnchor.MiddleLeft; t.supportRichText = false;
            return t;
        }
        var placeholder = MakeText("Placeholder", "Paste a video URL here, then press Enter", new Color(0.4f, 0.4f, 0.4f));
        var text = MakeText("Text", "", Color.black);
        var field = fieldGo.AddComponent<VRCUrlInputField>();
        if ((field as Component) is UnityEngine.UI.InputField input)
        {
            input.textComponent = text;
            input.placeholder = placeholder;
            input.lineType = UnityEngine.UI.InputField.LineType.SingleLine;
            var udon = Backing(tv);
            if (udon != null)
                UnityEditor.Events.UnityEventTools.AddStringPersistentListener(input.onEndEdit, udon.SendCustomEvent, nameof(GeoTV.OnUrlEntered));
        }
        else
        {
            var so = new SerializedObject(field);
            var p1 = so.FindProperty("m_TextComponent"); if (p1 != null) p1.objectReferenceValue = text;
            var p2 = so.FindProperty("m_Placeholder"); if (p2 != null) p2.objectReferenceValue = placeholder;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.LogWarning("GeoQuest: hook the URL field's 'On End Edit' to GeoTV > SendCustomEvent(\"OnUrlEntered\") by hand.");
        }
        return field;
    }

    /// <summary>Points every video-player reference on an SDK component at the given player.</summary>
    static void SetObjectRefs(Component c, Object player)
    {
        var so = new SerializedObject(c);
        var it = so.GetIterator();
        while (it.NextVisible(true))
            if (it.propertyType == SerializedPropertyType.ObjectReference && it.name.ToLower().Contains("videoplayer"))
                it.objectReferenceValue = player;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetRefs(Component c, string boolName, bool value)
    {
        var so = new SerializedObject(c);
        var it = so.GetIterator();
        while (it.NextVisible(true))
            if (it.propertyType == SerializedPropertyType.Boolean && it.name.ToLower().Contains(boolName))
                it.boolValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    void SetupDescriptor(Transform spawn)
    {
        var desc = Object.FindObjectOfType<VRCSceneDescriptor>();
        if (desc == null)
        {
            var go = new GameObject("VRCWorld");
            desc = go.AddComponent<VRCSceneDescriptor>();
        }
        desc.spawns = new[] { spawn };
        desc.RespawnHeightY = -20f;
        var camGo = new GameObject("ReferenceCamera");
        camGo.transform.SetParent(spawn.parent, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 500f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.enabled = false;
        desc.ReferenceCamera = camGo;
        EditorUtility.SetDirty(desc);
    }

    // ------------------------------------------------------------------ UdonSharp glue (reflection keeps this working across U# versions)

    static readonly string[] Scripts = { "GeoGameManager", "MapBoard", "PlayerGuess", "GeoButton",
                                         "GeoTeleporter", "GeoFloorPin", "GeoPinRack", "GeoTV", "GeoCountyMenu", "GeoCategoryMenu" };

    /// <summary>The files the world is built from. On a first import Unity can still be importing them when
    /// setup starts, so import any that are on disk but not in the asset database yet.
    /// Returns null when all are ready, else a list of the missing ones.</summary>
    internal static string ImportMissingAssets()
    {
        var need = new[] { "/Textures/NCMap.png", "/Textures/LobbyPanorama.png", "/Textures/CountyIds.png",
                           "/Textures/CountySelection.png", "/Data/locations.json", "/Data/counties.json" };
        string missing = null;
        foreach (var n in need)
        {
            string path = Root + n;
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) continue;
            if (File.Exists(path)) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.LoadAssetAtPath<Object>(path) == null) missing = (missing == null ? "" : missing + "\n") + path;
        }
        // The ready-made materials (optional: the builder makes its own if they're absent).
        foreach (var mat in new[] { "/Materials/Map.mat", "/Materials/Panorama.mat", "/Audio/RoundMusic.ogg" })
            if (File.Exists(Root + mat) && AssetDatabase.LoadAssetAtPath<Object>(Root + mat) == null)
                AssetDatabase.ImportAsset(Root + mat, ImportAssetOptions.ForceSynchronousImport);
        return missing;
    }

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
            if (script == null) { Debug.LogError("GeoQuest: missing script " + s); return false; }
            var pa = CreateInstance<UdonSharpProgramAsset>();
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
