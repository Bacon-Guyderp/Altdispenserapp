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
/// Fluff Fight > Build World. Builds the whole world into the open scene: a boxing ring,
/// the fluffy crowned punching ball, weapons, dodgeballs, the score board and the HUD, plus the
/// playground around it (FluffFightPlayground.cs): stairs, skyscraper, blender, spikes, guns,
/// catapult, cannon and rope spinner.
/// Every mesh is generated here (fur strands, eyelids, crown), so the package has no models.
/// Re-run it any time: it replaces the previous "FluffFight" root object.
/// </summary>
public static partial class FluffFightBuilder
{
    const string Root = "Assets/FluffFight";
    const string Gen = Root + "/Generated";
    const float R = 0.45f;                       // body radius
    static readonly Vector3 HomePos = new Vector3(0f, 1.5f, 0.6f);
    const float Deck = 0.32f;                    // ring floor height

    static readonly string[] Scripts = { "FluffManager", "FluffyTarget", "FluffWeapon", "FluffButton", "FluffGun",
                                         "FluffLauncher", "FluffBlender", "FluffHazard", "FluffTeleport", "FluffSummon",
                                         "FluffShredder", "FluffBoard", "FluffWorldSettings", "FluffPit",
                                         "FluffOtherSide", "FluffBlackHole", "FluffWasher",
                                         "FluffSlots", "FluffWheel", "FluffStopGo", "FluffTrap", "FluffSkee" };

    static readonly string[] Names = { "Fluffy", "Puffy", "Fuzzy", "Muffin", "Nugget", "Biscuit" };

    static readonly string[] Lines =
    {
        "OW!", "Hey! Watch the crown!", "Not the face!", "I'm too fluffy for this!",
        "Is that all you got?", "My fur! My beautiful fur!", "Ouchie!", "I bruise like a peach!",
        "You'll pay for that... eventually!", "That tickled. Kinda.", "Why is everyone so mad at me?",
        "I'm calling my lawyer!", "Okay, okay, I'm sorry!", "I'll tell my mom!", "Mercy! MERCY!",
    };

    [MenuItem("Fluff Fight/Build World", priority = 10)]
    static void Menu()
    {
        bool ok;
        try { ok = Build(); }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Fluff Fight", "The build stopped with an error:\n\n" + e.Message +
                "\n\nIf the Console shows red [UdonSharp] errors, those come first: the scripts must compile before the world can be built.", "OK");
            return;
        }
        if (!ok) return;
        if (_failed.Count > 0)
            EditorUtility.DisplayDialog("Fluff Fight", "Built, but these parts failed (details in the Console):\n\n" + string.Join("\n", _failed), "OK");
        else
            EditorUtility.DisplayDialog("Fluff Fight", "Built. Save the scene, then Build & Test from the VRChat SDK panel.", "OK");
    }

    static readonly List<string> _failed = new List<string>();
    internal static IReadOnlyList<string> Failed => _failed;

    /// <summary>Build one part; if it throws, log it, remember it and carry on with the rest.</summary>
    static void Try(string part, Action build)
    {
        try { build(); }
        catch (Exception e)
        {
            Debug.LogError("Fluff Fight: building the " + part + " failed: " + e);
            _failed.Add(part + ": " + e.Message);
        }
    }

    public static bool Build()
    {
        if (TMP_Settings.defaultFontAsset == null)
        {
            EditorUtility.DisplayDialog("Fluff Fight", "Import TextMeshPro first:\nWindow > TextMeshPro > Import TMP Essential Resources", "OK");
            return false;
        }
        if (!EnsureProgramAssets(out _)) return false;
        _failed.Clear();
        Directory.CreateDirectory(Gen);

        var old = GameObject.Find("FluffFight");
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject("FluffFight");
        Undo.RegisterCreatedObjectUndo(root, "Build Fluff Fight");

        int walkthrough = Layer("Walkthrough", 17), pickupLayer = Layer("Pickup", 13);

        // ---- materials
        Shader toon = Shader.Find("FluffFight/Toon");
        Material M(string n, float r, float g, float b) => Mat(n, toon, new Color(r, g, b));
        var floorMat = M("Floor", 0.13f, 0.13f, 0.18f);
        var wallMat = M("Wall", 0.22f, 0.13f, 0.32f);
        var ceilMat = M("Ceiling", 0.08f, 0.07f, 0.12f);
        var canvasMat = M("Canvas", 0.24f, 0.42f, 0.82f);
        var skirtMat = M("Skirt", 0.1f, 0.1f, 0.16f);
        var postMat = M("Post", 0.85f, 0.85f, 0.9f);
        var redMat = M("Red", 0.88f, 0.16f, 0.14f);
        var blueMat = M("Blue", 0.16f, 0.32f, 0.9f);
        var whiteMat = M("White", 0.97f, 0.97f, 0.97f);
        var darkMat = M("Dark", 0.07f, 0.06f, 0.07f);
        var woodMat = M("Wood", 0.55f, 0.36f, 0.2f);
        var furBaseMat = M("FurBase", 0.85f, 0.6f, 0.04f);
        var lidMat = M("Lid", 0.98f, 0.78f, 0.1f);
        var irisMat = M("Iris", 0.27f, 0.62f, 0.95f);
        var irisDarkMat = M("IrisRing", 0.12f, 0.36f, 0.66f);
        var irisLightMat = M("IrisLight", 0.5f, 0.8f, 1f);
        var mouthMat = M("Mouth", 0.33f, 0.04f, 0.08f);
        var tongueMat = M("Tongue", 0.95f, 0.4f, 0.5f);
        var crownMat = M("Crown", 0.36f, 0.66f, 0.58f);
        var crownDarkMat = M("CrownBand", 0.26f, 0.5f, 0.45f);
        var starMat = M("Star", 1f, 0.92f, 0.35f);
        var foamMat = M("Foam", 1f, 0.45f, 0.7f);
        var panMat = M("Pan", 0.22f, 0.22f, 0.25f);
        var chickenMat = M("Chicken", 1f, 0.93f, 0.55f);
        var orangeMat = M("Orange", 1f, 0.55f, 0.1f);
        var ballMat = M("Dodgeball", 0.92f, 0.2f, 0.25f);
        var greenMat = M("Button", 0.15f, 0.65f, 0.3f);
        var barBackMat = Mat("BarBack", Shader.Find("FluffFight/Toon"), new Color(0.1f, 0.1f, 0.1f));
        var barFillMat = Mat("BarFill", Shader.Find("FluffFight/Toon"), new Color(0.2f, 0.85f, 0.25f));
        barBackMat.SetFloat("_Shade", 0f); barBackMat.SetFloat("_Rim", 0f);
        barFillMat.SetFloat("_Shade", 0f); barFillMat.SetFloat("_Rim", 0f);
        var furMat = Mat("Fur", Shader.Find("FluffFight/Fur"), new Color(1f, 0.86f, 0.12f));
        furMat.SetColor("_Root", new Color(0.78f, 0.5f, 0.02f));
        var puffMat = Mat("Puff", Shader.Find("FluffFight/Particle"), Color.white);
        var bloodMat = Mat("Blood", Shader.Find("FluffFight/Blood"), new Color(0.78f, 0.02f, 0.05f));
        var fontMat = FontMaterial("FontMobile", 0f);
        var popFontMat = FontMaterial("FontOutline", 0.28f);
        var bouncy = PhysMat("Bouncy", 0.65f, 0.3f);
        var ballPhys = PhysMat("Rubber", 0.75f, 0.5f);

        // ---- outdoors: a big field under a procedural sky
        var room = new GameObject("Outdoors").transform;
        room.SetParent(root.transform, false);
        GroundWithHole(room, M("Grass", 0.36f, 0.62f, 0.3f));   // with a hole for the bottomless pit
        Prim(PrimitiveType.Cube, "Plaza", room, new Vector3(0, 0.005f, 0), new Vector3(24, 0.01f, 24), floorMat, false);
        var signPost = Prim(PrimitiveType.Cube, "Sign", room, new Vector3(0, 6.5f, 10f), new Vector3(14, 3.4f, 0.3f), skirtMat, true);
        Prim(PrimitiveType.Cube, "Sign Leg", room, new Vector3(-5.5f, 2.5f, 10.1f), new Vector3(0.3f, 5f, 0.3f), darkMat, true);
        Prim(PrimitiveType.Cube, "Sign Leg", room, new Vector3(5.5f, 2.5f, 10.1f), new Vector3(0.3f, 5f, 0.3f), darkMat, true);
        var banner = Text("Banner", room, new Vector3(0, 6.5f, 9.8f), new Vector2(13, 3), 30, popFontMat, "<b>FLUFF FIGHT</b>");
        banner.color = new Color(1f, 0.85f, 0.2f);
        var bannerS = Text("Banner S", room, new Vector3(0, 6.5f, 10.2f), new Vector2(13, 3), 30, popFontMat, "<b>FLUFF FIGHT</b>");
        bannerS.color = new Color(1f, 0.85f, 0.2f);
        bannerS.transform.localRotation = Quaternion.Euler(0, 180, 0);

        // ---- ring
        var ring = new GameObject("Ring").transform;
        ring.SetParent(root.transform, false);
        Prim(PrimitiveType.Cube, "Base", ring, new Vector3(0, (Deck - 0.04f) / 2, 0), new Vector3(8.4f, Deck - 0.04f, 8.4f), skirtMat, true);
        Prim(PrimitiveType.Cube, "Canvas", ring, new Vector3(0, Deck - 0.02f, 0), new Vector3(8.1f, 0.04f, 8.1f), canvasMat, true);
        var ramp = Prim(PrimitiveType.Cube, "Ramp", ring, new Vector3(0, Deck / 2 - 0.03f, -4.95f), new Vector3(1.8f, 0.1f, 1.75f), skirtMat, true);
        ramp.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(Deck, 1.7f) * Mathf.Rad2Deg, 0, 0);
        const float P = 3.85f;
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -P : P, z = i < 2 ? -P : P;
            Prim(PrimitiveType.Cylinder, "Post", ring, new Vector3(x, Deck + 0.8f, z), new Vector3(0.16f, 0.8f, 0.16f), postMat, false);
            Prim(PrimitiveType.Cube, "Pad", ring, new Vector3(x, Deck + 1.0f, z), new Vector3(0.24f, 1.2f, 0.24f),
                 i == 0 ? blueMat : i == 3 ? redMat : whiteMat, false);
        }
        float[] ropeY = { 0.75f, 1.15f, 1.55f };
        Material[] ropeMat = { redMat, whiteMat, blueMat };
        for (int k = 0; k < 3; k++)
            for (int s = 0; s < 4; s++)
            {
                bool alongX = s < 2;
                float off = s % 2 == 0 ? -P : P;
                var rope = Prim(PrimitiveType.Cylinder, "Rope", ring,
                    alongX ? new Vector3(0, Deck + ropeY[k], off) : new Vector3(off, Deck + ropeY[k], 0),
                    new Vector3(0.05f, P, 0.05f), ropeMat[k], false);
                rope.transform.localRotation = alongX ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(90, 0, 0);
            }
        // No walls: a big enough hit knocks Fluffy out of the ring. Out there it's a normal tumbling ball.

        // ---- the Fluffys and their house
        var ringFloat = new GameObject("Ring Float Point").transform;   // they hover at this height in the ring
        ringFloat.SetParent(root.transform, false);
        ringFloat.localPosition = HomePos;
        var fm = new FluffMats
        {
            furBase = furBaseMat, fur = furMat, white = whiteMat, iris = irisMat, irisDark = irisDarkMat, irisLight = irisLightMat,
            dark = darkMat, lid = lidMat, mouth = mouthMat, tongue = tongueMat, crown = crownMat, crownBand = crownDarkMat,
            star = starMat, barBack = barBackMat, barFill = barFillMat, puff = puffMat, font = fontMat, popFont = popFontMat, bouncy = bouncy,
            furMesh = BuildFur(), starMesh = SaveMesh(StarMesh(), "Star"), blood = bloodMat, haloMesh = TorusMesh(),
            ghost = Mat("Ghost", Shader.Find("FluffFight/Glass"), new Color(0.95f, 0.97f, 1f, 0.55f)),
            splatMeshes = new[] { SplatMesh(1), SplatMesh(2), SplatMesh(3) },
            woundMeshes = new Mesh[WoundDirs.Length],
        };
        for (int w = 0; w < WoundDirs.Length; w++) fm.woundMeshes[w] = WoundMesh(w);
        var beds = BuildHouse(root.transform, fm, out var houseSpawn);
        _fm = fm;                    // for the fake Fluffys on the Other Side
        _houseSpawn = houseSpawn;
        TextMeshPro[] graves = null;
        Try("Graveyard", () => graves = BuildGraveyard(root.transform, fm));
        var fluffyRoot = new GameObject("Fluffys").transform;
        fluffyRoot.SetParent(root.transform, false);
        var fluffies = new FluffyTarget[Names.Length];
        var managers = new FluffManager[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            int k = i;
            Try(Names[k], () => fluffies[k] = BuildFluffy(k, Names[k], fluffyRoot, beds[k], ringFloat, fm, out managers[k]));
        }
        if (fluffies.Any(f => f == null))
        {
            var ok = Enumerable.Range(0, fluffies.Length).Where(k => fluffies[k] != null && managers[k] != null).ToArray();
            fluffies = ok.Select(k => fluffies[k]).ToArray();
            managers = ok.Select(k => managers[k]).ToArray();
            if (fluffies.Length == 0)
                throw new Exception("No Fluffy could be built: " + string.Join(" / ", _failed));
        }

        // ---- score board (above the back of the ring)
        var boardHolder = new GameObject("Score Board").transform;
        boardHolder.SetParent(root.transform, false);
        boardHolder.localPosition = new Vector3(0, 3.55f, P + 0.6f);
        Prim(PrimitiveType.Quad, "Back", boardHolder, new Vector3(0, 0, 0.02f), new Vector3(5f, 2.5f, 1), skirtMat, false);
        Prim(PrimitiveType.Quad, "Frame", boardHolder, new Vector3(0, 0, 0.03f), new Vector3(5.15f, 2.65f, 1), crownMat, false);
        var boardText = Text("Text", boardHolder, Vector3.zero, new Vector2(4.7f, 2.3f), 0.3f, fontMat, "FLUFF FIGHT");
        var boardGo = new GameObject("Board");
        boardGo.transform.SetParent(boardHolder, false);
        var board = boardGo.AddComponent<FluffBoard>();
        Setup(board);

        var howTo = new GameObject("How To Play").transform;
        howTo.SetParent(root.transform, false);
        howTo.localPosition = new Vector3(-P - 0.7f, 2.3f, -0.6f);
        howTo.localRotation = Quaternion.Euler(0, -90, 0);
        Prim(PrimitiveType.Quad, "Back", howTo, new Vector3(0, 0, 0.02f), new Vector3(2.6f, 1.7f, 1), skirtMat, false);
        var howT = Text("Text", howTo, Vector3.zero, new Vector2(2.4f, 1.55f), 0.2f, fontMat,
            "<b><size=130%>HOW TO FIGHT</size></b>\n" +
            "Six Fluffys live in the <b>Fluffy House</b>. Grab one each!\n" +
            "<b>VR:</b> punch them. <b>Desktop:</b> grab a weapon and click.\n" +
            "Out there: stairs, a skyscraper, a blender, a shredder,\n" +
            "spikes, guns, a catapult, a cannon, a rope spinner and a bottomless pit.\n" +
            "<b>Summon Fluffy</b> brings back the one you last played with.\n" +
            "At 0 health it <b>dies</b>. A fresh one respawns in 20 seconds.");
        howT.alignment = TextAlignmentOptions.Left;

        // ---- weapons and balls
        var gear = new GameObject("Gear").transform;
        gear.SetParent(root.transform, false);
        Prim(PrimitiveType.Cube, "Weapon Table", gear, new Vector3(-3.0f, Deck + 0.42f, 2.1f), new Vector3(1.0f, 0.84f, 2.1f), woodMat, true);
        float tableTop = Deck + 0.84f;
        var items = new List<GameObject>();
        items.Add(Bat(gear, new Vector3(-3.4f, tableTop + 0.07f, 1.3f), fluffies, foamMat, darkMat, pickupLayer));
        items.Add(Pan(gear, new Vector3(-3.3f, tableTop + 0.05f, 1.85f), fluffies, panMat, darkMat, pickupLayer));
        items.Add(Chicken(gear, new Vector3(-3.2f, tableTop + 0.07f, 2.4f), fluffies, chickenMat, redMat, orangeMat, pickupLayer));
        items.Add(Glove(gear, "Boxing Glove L", new Vector3(-3.0f, tableTop + 0.1f, 2.8f), fluffies, redMat, whiteMat, pickupLayer));
        items.Add(Glove(gear, "Boxing Glove R", new Vector3(-3.0f, tableTop + 0.1f, 3.15f), fluffies, redMat, whiteMat, pickupLayer));

        var bin = new GameObject("Ball Bin").transform;
        bin.SetParent(gear, false);
        bin.localPosition = new Vector3(3.0f, Deck, 2.6f);
        Prim(PrimitiveType.Cube, "Bottom", bin, new Vector3(0, 0.02f, 0), new Vector3(1.0f, 0.04f, 1.0f), woodMat, true);
        Prim(PrimitiveType.Cube, "Side", bin, new Vector3(0, 0.2f, 0.5f), new Vector3(1.04f, 0.4f, 0.04f), woodMat, true);
        Prim(PrimitiveType.Cube, "Side", bin, new Vector3(0, 0.2f, -0.5f), new Vector3(1.04f, 0.4f, 0.04f), woodMat, true);
        Prim(PrimitiveType.Cube, "Side", bin, new Vector3(0.5f, 0.2f, 0), new Vector3(0.04f, 0.4f, 1.04f), woodMat, true);
        Prim(PrimitiveType.Cube, "Side", bin, new Vector3(-0.5f, 0.2f, 0), new Vector3(0.04f, 0.4f, 1.04f), woodMat, true);
        for (int i = 0; i < 8; i++)
        {
            var pos = bin.localPosition + new Vector3((i % 3 - 1) * 0.29f, 0.16f, (i / 3 - 1) * 0.29f);
            items.Add(Dodgeball(gear, i, pos, ballMat, ballPhys, pickupLayer));
        }

        // ---- reset button (inside the ring by the spawn side)
        var btn = Button("Reset all Fluffys", root.transform, new Vector3(2.6f, Deck + 1.05f, -3.3f), new Vector3(0.8f, 0.3f, 0.12f),
                         greenMat, fontMat, board, nameof(FluffBoard.ResetAll));
        Prim(PrimitiveType.Cylinder, "Stand", btn.transform, new Vector3(0, -0.55f, 0.03f), new Vector3(0.08f, 0.4f, 0.08f), darkMat, false);

        // ---- Blood on/off (each player chooses for themselves): one in the ring, one by the house door
        var bloodBtnMat = M("Blood Button", 0.6f, 0.05f, 0.08f);
        var bloodRing = Button("Blood: ON", root.transform, new Vector3(1.6f, Deck + 1.05f, -3.3f), new Vector3(0.8f, 0.3f, 0.12f),
                               bloodBtnMat, fontMat, board, nameof(FluffBoard.ToggleBlood));
        Prim(PrimitiveType.Cylinder, "Stand", bloodRing.transform, new Vector3(0, -0.55f, 0.03f), new Vector3(0.08f, 0.4f, 0.08f), darkMat, false);
        var bloodHouse = Button("Blood: ON", houseSpawn.parent, new Vector3(2.3f, 1.4f, -4.68f), new Vector3(0.8f, 0.3f, 0.12f),
                                bloodBtnMat, fontMat, board, nameof(FluffBoard.ToggleBlood));
        bloodHouse.transform.localRotation = Quaternion.Euler(0, 180, 0);   // on the inside of the front wall, facing in
        foreach (var bb in new[] { bloodRing, bloodHouse })
        {
            var u = Backing(bb.GetComponent<FluffButton>());
            if (u != null) u.interactText = "Blood on/off (just for you)";
        }

        // ---- the playground around the ring
        items.AddRange(BuildPlayground(root.transform, fluffies, fontMat, popFontMat, puffMat, pickupLayer));

        board.managers = managers;
        board.fluffies = fluffies;
        board.board = boardText;
        board.resettable = items.ToArray();
        Try("Bottomless Pit items", () => GivePitItems(items));
        board.graveTexts = graves;
        board.bloodLabels = new[] { bloodRing.GetComponentInChildren<TMPro.TextMeshPro>(), bloodHouse.GetComponentInChildren<TMPro.TextMeshPro>() };
        Sync(board);

        // ---- spawn, light, world descriptor
        var spawn = houseSpawn;   // everyone starts in the Fluffy House
        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localRotation = Quaternion.Euler(55, -30, 0);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 0.9f;
        light.shadows = LightShadows.None;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.52f, 0.6f);
        var sky = Mat("Sky", Shader.Find("Skybox/Procedural"), Color.white);
        if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", new Color(0.45f, 0.6f, 0.95f));
        if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", 0.8f);
        RenderSettings.skybox = sky;
        RenderSettings.fog = false;
        SetupDescriptor(root.transform, spawn);
        Try("World Settings (jumping, speeds)", () =>
        {
            var ws = new GameObject("World Settings");
            ws.transform.SetParent(root.transform, false);
            var settings = ws.AddComponent<FluffWorldSettings>();
            Setup(settings);
            Sync(settings);
        });

        AssetDatabase.SaveAssets();
        if (fluffies.Length > 0) Selection.activeGameObject = fluffies[0].gameObject;
        return true;
    }

    // ------------------------------------------------------------------ the fluff's face, crown and fur

    static readonly Vector3 EyeDirL = new Vector3(-0.3f, 0.2f, 0.93f).normalized;
    static readonly Vector3 EyeDirR = new Vector3(0.3f, 0.2f, 0.93f).normalized;
    static readonly Vector3 MouthDir = new Vector3(0f, -0.34f, 0.94f).normalized;
    const float EyeR = 0.1f;

    static Transform BuildFace(Transform visual, Material white, Material iris, Material irisDark, Material irisLight,
                               Material dark, Material lid, Material mouth, Material tongue,
                               out Transform lidL, out Transform lidR, out GameObject eyesOpen, out GameObject eyesKO,
                               out GameObject smile, out GameObject ouch)
    {
        var face = new GameObject("Face").transform;
        face.SetParent(visual, false);
        eyesOpen = new GameObject("Eyes Open").gameObject;
        eyesOpen.transform.SetParent(face, false);
        eyesKO = new GameObject("Eyes KO").gameObject;
        eyesKO.transform.SetParent(face, false);
        var dome = SaveMesh(DomeMesh(), "Lid");
        lidL = lidR = null;
        foreach (int side in new[] { -1, 1 })
        {
            Vector3 dir = side < 0 ? EyeDirL : EyeDirR;
            Vector3 pos = dir * (R - 0.005f);
            Quaternion rot = Quaternion.LookRotation(Vector3.Lerp(Vector3.forward, dir, 0.45f).normalized, Vector3.up);
            string n = side < 0 ? " L" : " R";

            var eye = new GameObject("Eye" + n).transform;
            eye.SetParent(face, false);
            eye.localPosition = pos;
            eye.localRotation = rot;
            Prim(PrimitiveType.Sphere, "White", eye, Vector3.zero, Vector3.one * (EyeR * 2), white, false);

            var lidPivot = new GameObject("Lid" + n).transform;
            lidPivot.SetParent(eye, false);
            lidPivot.localRotation = Quaternion.Euler(-22, 0, 0);
            var lidObj = MeshObj("Lid", lidPivot, dome, lid);
            lidObj.transform.localScale = Vector3.one * (EyeR * 1.08f);
            if (side < 0) lidL = lidPivot; else lidR = lidPivot;

            var open = new GameObject("Iris" + n).transform;
            open.SetParent(eyesOpen.transform, false);
            open.localPosition = pos;
            open.localRotation = rot;
            float look = 0.012f * side;   // a slight cross-eyed stare
            Prim(PrimitiveType.Sphere, "Ring", open, new Vector3(-look, 0, 0.079f), new Vector3(0.135f, 0.135f, 0.04f), irisDark, false);
            Prim(PrimitiveType.Sphere, "Iris", open, new Vector3(-look, 0, 0.083f), new Vector3(0.118f, 0.118f, 0.04f), iris, false);
            Prim(PrimitiveType.Sphere, "Iris Light", open, new Vector3(-look, -0.018f, 0.088f), new Vector3(0.07f, 0.05f, 0.03f), irisLight, false);
            Prim(PrimitiveType.Sphere, "Pupil", open, new Vector3(-look, 0, 0.096f), new Vector3(0.05f, 0.05f, 0.02f), dark, false);
            Prim(PrimitiveType.Sphere, "Shine", open, new Vector3(-look - 0.02f, 0.022f, 0.104f), new Vector3(0.024f, 0.024f, 0.01f), white, false);

            var x = new GameObject("X" + n).transform;
            x.SetParent(eyesKO.transform, false);
            x.localPosition = pos;
            x.localRotation = rot;
            Prim(PrimitiveType.Cube, "Bar", x, new Vector3(0, 0, 0.1f), new Vector3(0.15f, 0.028f, 0.02f), dark, false).transform.localRotation = Quaternion.Euler(0, 0, 45);
            Prim(PrimitiveType.Cube, "Bar", x, new Vector3(0, 0, 0.1f), new Vector3(0.15f, 0.028f, 0.02f), dark, false).transform.localRotation = Quaternion.Euler(0, 0, -45);
        }
        eyesKO.SetActive(false);

        var m = new GameObject("Mouth").transform;
        m.SetParent(face, false);
        m.localPosition = MouthDir * (R + 0.005f);
        m.localRotation = Quaternion.LookRotation(MouthDir, Vector3.up);
        smile = new GameObject("Smile");
        smile.transform.SetParent(m, false);
        Prim(PrimitiveType.Sphere, "Inside", smile.transform, Vector3.zero, new Vector3(0.32f, 0.11f, 0.05f), mouth, false);
        foreach (int side in new[] { -1, 1 })
            Prim(PrimitiveType.Sphere, "Corner", smile.transform, new Vector3(0.14f * side, 0.025f, -0.005f), new Vector3(0.09f, 0.04f, 0.06f), mouth, false)
                .transform.localRotation = Quaternion.Euler(0, 0, 25 * side);
        Prim(PrimitiveType.Sphere, "Teeth", smile.transform, new Vector3(0, 0.022f, 0.016f), new Vector3(0.26f, 0.05f, 0.036f), white, false);
        ouch = new GameObject("Ouch");
        ouch.transform.SetParent(m, false);
        Prim(PrimitiveType.Sphere, "O", ouch.transform, new Vector3(0, -0.01f, 0), new Vector3(0.13f, 0.16f, 0.07f), mouth, false);
        Prim(PrimitiveType.Sphere, "Tongue", ouch.transform, new Vector3(0, -0.05f, 0.02f), new Vector3(0.08f, 0.05f, 0.04f), tongue, false);
        ouch.SetActive(false);
        return face;
    }

    static void BuildCrown(Transform visual, Material crown, Material band)
    {
        var c = new GameObject("Crown").transform;
        c.SetParent(visual, false);
        c.localPosition = new Vector3(0, R * 0.8f, -0.02f);
        c.localRotation = Quaternion.Euler(-8, 0, 0);
        var ring = SaveMesh(BandMesh(), "CrownBand");
        var cone = SaveMesh(ConeMesh(), "Spike");
        MeshObj("Band", c, ring, band).transform.localScale = new Vector3(0.265f, 0.09f, 0.265f);
        var trim = MeshObj("Trim", c, ring, crown);
        trim.transform.localPosition = new Vector3(0, 0.085f, 0);
        trim.transform.localScale = new Vector3(0.29f, 0.025f, 0.29f);
        for (int i = 0; i < 7; i++)
        {
            float th = (-90f + i * 30f) * Mathf.Deg2Rad;
            var basePt = new Vector3(Mathf.Sin(th) * 0.27f, 0.09f, Mathf.Cos(th) * 0.27f);
            float tilt = 35f * Mathf.Deg2Rad;
            var d = new Vector3(Mathf.Sin(th) * Mathf.Sin(tilt), Mathf.Cos(tilt), Mathf.Cos(th) * Mathf.Sin(tilt));
            var sp = MeshObj("Spike", c, cone, crown);
            sp.transform.localPosition = basePt;
            sp.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d);
            float len = i == 3 ? 0.27f : 0.22f;
            sp.transform.localScale = new Vector3(0.038f, len, 0.038f);
        }
    }

    /// <summary>How much fur grows at a point on the body: 0 on the eyes and mouth, 1 elsewhere.</summary>
    static float FurAmount(Vector3 dir)
    {
        float f = 1f;
        foreach (var eyeDir in new[] { EyeDirL, EyeDirR })
            f = Mathf.Min(f, Mathf.InverseLerp(13f, 25f, Vector3.Angle(dir, eyeDir)));
        var mrot = Quaternion.LookRotation(MouthDir, Vector3.up);
        var local = Quaternion.Inverse(mrot) * (dir * R - MouthDir * R);
        if (local.z > -0.15f)
        {
            float e = Mathf.Sqrt(Mathf.Pow(local.x / 0.175f, 2) + Mathf.Pow(local.y / 0.085f, 2));
            f = Mathf.Min(f, Mathf.InverseLerp(1f, 1.7f, e));
        }
        return f;
    }

    /// <summary>About 7,000 strands (14,000 triangles), each two crossed tapered cards. Vertex alpha 0 at the root, 1 at the tip.</summary>
    static Mesh BuildFur()
    {
        var rnd = new System.Random(1234);
        float Rand() => (float)rnd.NextDouble();
        Vector3 RandDir()
        {
            float z = Rand() * 2 - 1, a = Rand() * Mathf.PI * 2, r = Mathf.Sqrt(1 - z * z);
            return new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), z);
        }
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var col = new List<Color>();
        var tris = new List<int>();
        void Strand(float lenMin, float lenMax, float width, float droop)
        {
            Vector3 dir = RandDir();
            float amt = FurAmount(dir);
            if (amt < 0.12f) return;
            float len = R * Mathf.Lerp(lenMin, lenMax, Rand()) * Mathf.Lerp(0.35f, 1f, amt);
            Vector3 root = dir * (R * 0.96f);
            Vector3 tipDir = (dir + RandDir() * 0.4f + Vector3.down * droop).normalized;
            if (Vector3.Dot(tipDir, dir) < 0.3f) tipDir = (tipDir + dir).normalized;
            Vector3 tip = root + tipDir * len;
            Vector3 s1 = Vector3.Cross(tipDir, Mathf.Abs(tipDir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 s2 = Vector3.Cross(tipDir, s1).normalized;
            float b = Mathf.Lerp(0.82f, 1f, Rand());
            var shade = new Color(b, b * Mathf.Lerp(0.95f, 1f, Rand()), b, 0f);
            var tipShade = new Color(shade.r, shade.g, shade.b, 1f);
            foreach (var s in new[] { s1, s2 })
            {
                int i0 = v.Count;
                v.Add(root - s * width); v.Add(root + s * width); v.Add(tip);
                n.Add(dir); n.Add(dir); n.Add(tipDir);
                col.Add(shade); col.Add(shade); col.Add(tipShade);
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            }
        }
        for (int i = 0; i < 4200; i++) Strand(0.2f, 0.36f, 0.011f, 0.3f);    // long shaggy layer
        for (int i = 0; i < 3000; i++) Strand(0.08f, 0.17f, 0.01f, 0.08f);   // short undercoat
        var m = new Mesh { name = "Fur" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetColors(col);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return SaveMesh(m, "Fur");
    }

    // ------------------------------------------------------------------ generated meshes

    static Mesh DomeMesh()   // upper hemisphere, radius 1, outside and inside faces
    {
        const int rings = 8, segs = 18;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float phi = r / (float)rings * Mathf.PI / 2f;     // 0 at the pole
            for (int s = 0; s <= segs; s++)
            {
                float th = s / (float)segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th)));
            }
        }
        int count = v.Count;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                int a = r * (segs + 1) + s, b = a + segs + 1;
                t.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
            }
        var outside = new List<int>(t);
        // inside: same vertices again with flipped winding
        var vin = new List<Vector3>(v);
        v.AddRange(vin.Select(p => p * 0.98f));
        for (int i = 0; i < outside.Count; i += 3)
            t.AddRange(new[] { outside[i] + count, outside[i + 2] + count, outside[i + 1] + count });
        var m = new Mesh { name = "Lid" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        var normals = m.normals;
        for (int i = 0; i < count; i++) normals[i] = v[i].normalized;
        for (int i = count; i < normals.Length; i++) normals[i] = -v[i].normalized;
        m.normals = normals;
        m.RecalculateBounds();
        return m;
    }

    static Mesh ConeMesh()   // base radius 1 at y=0, point at y=1, faceted
    {
        const int segs = 8;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int s = 0; s < segs; s++)
        {
            float a0 = s * Mathf.PI * 2 / segs, a1 = (s + 1) * Mathf.PI * 2 / segs;
            var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0));
            var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
            int i = v.Count;
            v.Add(p0); v.Add(Vector3.up); v.Add(p1);
            t.AddRange(new[] { i, i + 1, i + 2 });
            i = v.Count;
            v.Add(p0); v.Add(p1); v.Add(Vector3.zero);
            t.AddRange(new[] { i, i + 1, i + 2 });
        }
        var m = new Mesh { name = "Spike" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Mesh BandMesh()   // open frustum, radius 1 at the bottom, 1.08 at the top, height 1, both faces
    {
        const int segs = 32;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int s = 0; s <= segs; s++)
        {
            float a = s * Mathf.PI * 2 / segs;
            v.Add(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)));
            v.Add(new Vector3(Mathf.Cos(a) * 1.08f, 1, Mathf.Sin(a) * 1.08f));
        }
        int c = v.Count;
        v.AddRange(v.Take(c).Select(p => new Vector3(p.x * 0.97f, p.y, p.z * 0.97f)).ToList());
        for (int s = 0; s < segs; s++)
        {
            int a = s * 2;
            t.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            t.AddRange(new[] { c + a, c + a + 2, c + a + 1, c + a + 1, c + a + 2, c + a + 3 });
        }
        var m = new Mesh { name = "CrownBand" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        var nrm = new Vector3[v.Count];
        for (int i = 0; i < v.Count; i++) { var p = new Vector3(v[i].x, 0, v[i].z).normalized; nrm[i] = i < c ? p : -p; }
        m.normals = nrm;
        m.RecalculateBounds();
        return m;
    }

    static Mesh StarMesh()   // five-pointed star in the XY plane, radius 1, 0.3 thick
    {
        var outline = new List<Vector3>();
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.PI / 2 + i * Mathf.PI / 5;
            float r = i % 2 == 0 ? 1f : 0.45f;
            outline.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0));
        }
        var v = new List<Vector3>();
        var t = new List<int>();
        foreach (float z in new[] { -0.15f, 0.15f })
        {
            int c = v.Count;
            v.Add(new Vector3(0, 0, z));
            foreach (var p in outline) v.Add(p + new Vector3(0, 0, z));
            for (int i = 0; i < 10; i++)
            {
                int a = c + 1 + i, b = c + 1 + (i + 1) % 10;
                if (z < 0) t.AddRange(new[] { c, b, a }); else t.AddRange(new[] { c, a, b });
            }
        }
        for (int i = 0; i < 10; i++)
        {
            Vector3 a = outline[i], b = outline[(i + 1) % 10];
            int k = v.Count;
            v.Add(a + Vector3.back * 0.15f); v.Add(b + Vector3.back * 0.15f); v.Add(b + Vector3.forward * 0.15f); v.Add(a + Vector3.forward * 0.15f);
            t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        var m = new Mesh { name = "Star" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Mesh SaveMesh(Mesh m, string name)
    {
        string path = Gen + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == m) return m;
        if (existing != null)
        {
            existing.Clear();
            EditorUtility.CopySerialized(m, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ------------------------------------------------------------------ weapons and balls

    static GameObject PickupBase(string name, Transform parent, Vector3 pos, Quaternion rot, float mass, int layer, string useText)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.drag = 0.2f;
        rb.angularDrag = 0.5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var p = go.AddComponent<VRCPickup>();
        p.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        p.orientation = VRC_Pickup.PickupOrientation.Any;
        p.InteractionText = name;
        p.UseText = useText;
        p.proximity = 2f;
        go.AddComponent<VRCObjectSync>();
        return go;
    }

    static void Arm(GameObject go, FluffyTarget[] targets, Transform tip, float hitRadius, float mult, int kind)
    {
        var w = go.AddComponent<FluffWeapon>();
        Setup(w);
        w.targets = targets;
        w.tip = tip;
        w.hitRadius = hitRadius;
        w.mult = mult;
        w.kind = kind;
        Sync(w);
    }

    static Transform Tip(Transform parent, Vector3 pos)
    {
        var t = new GameObject("Tip").transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        return t;
    }

    static GameObject Bat(Transform parent, Vector3 pos, FluffyTarget[] target, Material foam, Material grip, int layer)
    {
        // long axis is local +Y; lying on the table along X
        var go = PickupBase("Foam Bat", parent, pos, Quaternion.Euler(0, 0, -90), 0.6f, layer, "Swing");
        Prim(PrimitiveType.Cylinder, "Grip", go.transform, new Vector3(0, 0.16f, 0), new Vector3(0.05f, 0.16f, 0.05f), grip, false);
        Prim(PrimitiveType.Cylinder, "Foam", go.transform, new Vector3(0, 0.56f, 0), new Vector3(0.13f, 0.25f, 0.13f), foam, false);
        Prim(PrimitiveType.Sphere, "End", go.transform, new Vector3(0, 0.8f, 0), new Vector3(0.13f, 0.06f, 0.13f), foam, false);
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; cap.radius = 0.065f; cap.height = 0.84f; cap.center = new Vector3(0, 0.42f, 0);
        Arm(go, target, Tip(go.transform, new Vector3(0, 0.72f, 0)), 0.08f, 1.5f, FluffyTarget.KindBat);
        return go;
    }

    static GameObject Pan(Transform parent, Vector3 pos, FluffyTarget[] target, Material metal, Material handle, int layer)
    {
        var go = PickupBase("Frying Pan", parent, pos, Quaternion.Euler(90, 0, 90), 1.0f, layer, "Bonk");
        Prim(PrimitiveType.Cube, "Handle", go.transform, new Vector3(0, 0.14f, 0), new Vector3(0.035f, 0.28f, 0.02f), handle, false);
        var disc = Prim(PrimitiveType.Cylinder, "Pan", go.transform, new Vector3(0, 0.43f, 0), new Vector3(0.32f, 0.015f, 0.32f), metal, false);
        disc.transform.localRotation = Quaternion.Euler(90, 0, 0);
        var rim = Prim(PrimitiveType.Cylinder, "Rim", go.transform, new Vector3(0, 0.43f, 0.015f), new Vector3(0.33f, 0.02f, 0.33f), handle, false);
        rim.transform.localRotation = Quaternion.Euler(90, 0, 0);
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(0.32f, 0.6f, 0.05f); box.center = new Vector3(0, 0.3f, 0);
        Arm(go, target, Tip(go.transform, new Vector3(0, 0.43f, 0)), 0.16f, 2.2f, FluffyTarget.KindBonk);
        return go;
    }

    static GameObject Chicken(Transform parent, Vector3 pos, FluffyTarget[] target, Material body, Material comb, Material beak, int layer)
    {
        var go = PickupBase("Rubber Chicken", parent, pos, Quaternion.Euler(0, 0, -90), 0.3f, layer, "Squeak");
        Prim(PrimitiveType.Capsule, "Body", go.transform, new Vector3(0, 0.22f, 0), new Vector3(0.09f, 0.18f, 0.08f), body, false);
        Prim(PrimitiveType.Cylinder, "Neck", go.transform, new Vector3(0, 0.45f, 0), new Vector3(0.04f, 0.07f, 0.04f), body, false);
        Prim(PrimitiveType.Sphere, "Head", go.transform, new Vector3(0, 0.54f, 0), new Vector3(0.08f, 0.08f, 0.08f), body, false);
        Prim(PrimitiveType.Cube, "Comb", go.transform, new Vector3(0, 0.59f, 0), new Vector3(0.015f, 0.04f, 0.06f), comb, false);
        Prim(PrimitiveType.Sphere, "Beak", go.transform, new Vector3(0, 0.54f, 0.05f), new Vector3(0.03f, 0.025f, 0.05f), beak, false);
        foreach (int s in new[] { -1, 1 })
            Prim(PrimitiveType.Cylinder, "Leg", go.transform, new Vector3(0.025f * s, 0.02f, 0), new Vector3(0.015f, 0.05f, 0.015f), beak, false);
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; cap.radius = 0.05f; cap.height = 0.62f; cap.center = new Vector3(0, 0.3f, 0);
        Arm(go, target, Tip(go.transform, new Vector3(0, 0.5f, 0)), 0.07f, 0.7f, FluffyTarget.KindSqueak);
        return go;
    }

    static GameObject Glove(Transform parent, string name, Vector3 pos, FluffyTarget[] target, Material glove, Material cuff, int layer)
    {
        var go = PickupBase(name, parent, pos, Quaternion.Euler(0, 90, 0), 0.4f, layer, "Punch");
        Prim(PrimitiveType.Sphere, "Fist", go.transform, new Vector3(0, 0, 0.05f), new Vector3(0.14f, 0.12f, 0.17f), glove, false);
        Prim(PrimitiveType.Sphere, "Thumb", go.transform, new Vector3(0.06f, 0.0f, 0.03f), new Vector3(0.05f, 0.05f, 0.09f), glove, false);
        var c = Prim(PrimitiveType.Cylinder, "Cuff", go.transform, new Vector3(0, 0, -0.06f), new Vector3(0.1f, 0.04f, 0.1f), cuff, false);
        c.transform.localRotation = Quaternion.Euler(90, 0, 0);
        var sc = go.AddComponent<SphereCollider>();
        sc.radius = 0.08f; sc.center = new Vector3(0, 0, 0.03f);
        Arm(go, target, Tip(go.transform, new Vector3(0, 0, 0.08f)), 0.09f, 1.3f, FluffyTarget.KindGlove);
        return go;
    }

    static GameObject Dodgeball(Transform parent, int i, Vector3 pos, Material mat, PhysicMaterial phys, int layer)
    {
        var go = PickupBase("Dodgeball " + (i + 1), parent, pos, Quaternion.identity, 0.35f, layer, "Throw");
        var r = go.GetComponent<Rigidbody>();
        r.drag = 0.05f;
        go.GetComponent<VRCPickup>().InteractionText = "Dodgeball";
        Prim(PrimitiveType.Sphere, "Ball", go.transform, Vector3.zero, Vector3.one * 0.22f, mat, false);
        var sc = go.AddComponent<SphereCollider>();
        sc.radius = 0.11f;
        sc.sharedMaterial = phys;
        return go;
    }

    // ------------------------------------------------------------------ effects

    static ParticleSystem BuildFluffParticles(Transform parent, Material mat)
    {
        var go = new GameObject("Fluff FX");
        go.transform.SetParent(parent, false);   // FluffyTarget moves it to each hit
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.88f, 0.2f), new Color(1f, 0.74f, 0.05f));
        main.gravityModifier = 0.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 250;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 55f;
        shape.radius = 0.08f;
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.dampen = 0.15f;
        limit.limit = 0.6f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        return ps;
    }

    // ------------------------------------------------------------------ helpers

    static int Layer(string name, int fallback)
    {
        int l = LayerMask.NameToLayer(name);
        return l >= 0 ? l : fallback;
    }

    static AudioClip Clip(string name)
    {
        var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/" + name + ".wav");
        if (c == null) Debug.LogWarning("Fluff Fight: missing sound " + name);
        return c;
    }

    static Material Mat(string name, Shader shader, Color c)
    {
        if (shader == null) shader = Shader.Find("Unlit/Color");
        string path = Gen + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(shader);
        m.shader = shader;
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        m.enableInstancing = true;
        if (isNew) AssetDatabase.CreateAsset(m, path);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material FontMaterial(string name, float outline)
    {
        string path = Gen + "/" + name + ".mat";
        var font = TMP_Settings.defaultFontAsset;
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(font.material); AssetDatabase.CreateAsset(m, path); }
        m.CopyPropertiesFromMaterial(font.material);
        var mobile = Shader.Find("TextMeshPro/Mobile/Distance Field");
        if (mobile != null) m.shader = mobile;
        if (outline > 0f)
        {
            m.SetFloat("_OutlineWidth", outline);
            m.SetColor("_OutlineColor", new Color(0.1f, 0.03f, 0.05f));
            m.SetFloat("_FaceDilate", 0.15f);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static PhysicMaterial PhysMat(string name, float bounce, float friction)
    {
        string path = Gen + "/" + name + ".physicMaterial";
        var m = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(path);
        if (m == null) { m = new PhysicMaterial(name); AssetDatabase.CreateAsset(m, path); }
        m.bounciness = bounce;
        m.bounceCombine = PhysicMaterialCombine.Maximum;
        m.dynamicFriction = friction;
        m.staticFriction = friction;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        Quiet(go.GetComponent<MeshRenderer>(), mat);
        return go;
    }

    static GameObject MeshObj(string name, Transform parent, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        Quiet(go.AddComponent<MeshRenderer>(), mat);
        return go;
    }

    static void Quiet(Renderer r, Material mat)
    {
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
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
        // TextMeshPro sizes are about 10 per metre: a font size of 0.3 is 3 cm tall. So let the text grow to
        // fill its box (one line about as tall as the box) and only shrink when there's a lot of it.
        t.fontSizeMin = 0.1f;
        t.fontSizeMax = Mathf.Max(fontMax, size.y * 8f);
        t.richText = true;
        return t;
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
        var b = go.AddComponent<FluffButton>();
        Setup(b);
        b.target = target;
        b.eventName = evt;
        Sync(b);
        var udon = Backing(b);
        if (udon != null) { udon.interactText = label; udon.proximity = 3f; }
        return go;
    }

    static void SetupDescriptor(Transform parent, Transform spawn)
    {
        var desc = Object.FindObjectOfType<VRCSceneDescriptor>();
        if (desc == null)
        {
            var go = new GameObject("VRCWorld");
            desc = go.AddComponent<VRCSceneDescriptor>();
        }
        desc.spawns = new[] { spawn };
        desc.RespawnHeightY = -(PitDepth + 30f);   // below the bottomless pit, so you fall the whole way
        var camGo = new GameObject("ReferenceCamera");
        camGo.transform.SetParent(parent, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 1000f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.enabled = false;
        desc.ReferenceCamera = camGo;
        EditorUtility.SetDirty(desc);
    }

    // ------------------------------------------------------------------ UdonSharp glue (reflection keeps this working across U# versions)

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
            if (script == null) { Debug.LogError("Fluff Fight: missing script " + s); return false; }
            var pa = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            pa.sourceCsScript = script;
            AssetDatabase.CreateAsset(pa, asset);
            created = true;
        }
        if (created)
        {
            AssetDatabase.SaveAssets();
            var m = typeof(UdonSharpProgramAsset).GetMethod("CompileAllCsPrograms", BindingFlags.Public | BindingFlags.Static);
            if (m != null) m.Invoke(null, m.GetParameters().Select(p => p.ParameterType == typeof(bool) ? (object)true : DefaultArg(p)).ToArray());
        }
        return true;
    }

    static Type EditorUtil => FindAnyType("UdonSharpEditor.UdonSharpEditorUtility");

    static Type FindAnyType(string full) => AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType(full)).FirstOrDefault(t => t != null);

    static void Setup(UdonSharpBehaviour b) => CallUdonSharp("RunBehaviourSetup", b);

    /// <summary>Call a static UdonSharpEditorUtility method that takes the behaviour first. Picks the overload
    /// with the fewest parameters and fills any extra ones with real defaults (never null: UdonSharp uses
    /// some of them, like the proxy serialization policy, as dictionary keys).</summary>
    static object CallUdonSharp(string name, UdonSharpBehaviour b)
    {
        // RunBehaviourSetup is internal in UdonSharp 1.x, so look at non-public methods too
        var m = EditorUtil?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(x => x.Name == name)
            .Where(x => { var ps = x.GetParameters(); return ps.Length >= 1 && ps[0].ParameterType.IsAssignableFrom(b.GetType()); })
            .OrderBy(x => x.GetParameters().Length)
            .FirstOrDefault();
        if (m == null)
        {
            if (EditorUtil == null) throw new Exception("UdonSharp's editor tools weren't found. Is this a VRChat world project (Creator Companion) with the Worlds SDK?");
            throw new Exception("UdonSharp has no " + name + ". Please tell the Fluff Fight author which VRChat Worlds SDK version you have.");
        }
        var ps2 = m.GetParameters();
        var args = new object[ps2.Length];
        args[0] = b;
        for (int i = 1; i < ps2.Length; i++) args[i] = DefaultArg(ps2[i]);
        return m.Invoke(null, args);
    }

    static object DefaultArg(ParameterInfo p)
    {
        if (p.HasDefaultValue && p.DefaultValue != null) return p.DefaultValue;
        var t = p.ParameterType;
        if (t == typeof(bool)) return false;
        if (t.IsEnum) return Enum.GetValues(t).GetValue(0);
        if (t.IsValueType) return Activator.CreateInstance(t);
        foreach (var n in new[] { "Default", "All" })   // e.g. ProxySerializationPolicy.Default
        {
            var f = t.GetField(n, BindingFlags.Public | BindingFlags.Static);
            if (f != null && t.IsAssignableFrom(f.FieldType)) return f.GetValue(null);
            var pr = t.GetProperty(n, BindingFlags.Public | BindingFlags.Static);
            if (pr != null && t.IsAssignableFrom(pr.PropertyType)) return pr.GetValue(null);
        }
        return p.HasDefaultValue ? p.DefaultValue : null;
    }
    static VRC.Udon.UdonBehaviour Backing(UdonSharpBehaviour b)
    {
        var m = EditorUtil?.GetMethod("GetBackingUdonBehaviour", BindingFlags.Public | BindingFlags.Static);
        return m?.Invoke(null, new object[] { b }) as VRC.Udon.UdonBehaviour;
    }

    static void Sync(UdonSharpBehaviour b)
    {
        CallUdonSharp("CopyProxyToUdon", b);
        EditorUtility.SetDirty(b);
        var u = Backing(b);
        if (u != null) EditorUtility.SetDirty(u);
    }
}
#endif
