#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: two deadly games.
///   STOP &amp; GO (far west): a walled field with a start and a finish line, a giant wind-up robot
///   Watcher on a tower at the far end, a traffic light and two turrets (see FluffStopGo).
///   THE TRIAL ROOM (far east): a grimy tiled room with a chair, a saw blade on a pendulum, an old
///   TV and four coloured buttons (see FluffTrap).
/// </summary>
public static partial class FluffFightBuilder
{
    // ------------------------------------------------------------------ STOP & GO

    static void BuildStopGo(Transform pg)
    {
        var g = Group("Stop and Go", pg, new Vector3(-76f, 0f, -15f), -90f);   // local +Z (start to finish) runs west
        Shader toon = Shader.Find("FluffFight/Toon");
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var sand = Mat("Field Sand", toon, new Color(0.86f, 0.76f, 0.55f));
        var wallMat = Mat("Field Wall", toon, new Color(0.92f, 0.92f, 0.95f));
        var trim = Mat("Field Trim", toon, new Color(0.2f, 0.55f, 0.75f));
        var rust = Mat("Robot Rust", toon, new Color(0.78f, 0.42f, 0.2f));
        var tin = Mat("Robot Tin", toon, new Color(0.62f, 0.66f, 0.7f));
        const float HW = 10f, HL = 24f, finish = 20f, start = -21f;

        Prim(PrimitiveType.Cube, "Field", g, new Vector3(0, 0.015f, 0), new Vector3(2 * HW, 0.03f, 2 * HL), sand, false);
        Prim(PrimitiveType.Cube, "Start Line", g, new Vector3(0, 0.035f, start), new Vector3(2 * HW, 0.01f, 0.35f), _white, false);
        for (int i = 0; i < 20; i++)   // a chequered finish line
            for (int r = 0; r < 2; r++)
                Prim(PrimitiveType.Cube, "Finish", g, new Vector3(-HW + 0.5f + i, 0.035f, finish + 0.25f + r * 0.5f), new Vector3(1f, 0.01f, 0.5f),
                     (i + r) % 2 == 0 ? _white : _dark, false);
        for (int k = 0; k < 2; k++)
        {
            string word = k == 0 ? "START" : "FINISH";
            var t = Text(word, g, new Vector3(0, 0.05f, k == 0 ? start - 1.2f : finish + 2f), new Vector2(8f, 1.6f), 1.5f, _popFont, "<b>" + word + "</b>");
            t.transform.localRotation = Quaternion.Euler(90, 0, 0);   // painted on the ground
            t.color = k == 0 ? Color.white : new Color(0.9f, 0.15f, 0.15f);
        }
        foreach (float x in new[] { -HW - 0.2f, HW + 0.2f })
        {
            Prim(PrimitiveType.Cube, "Side Wall", g, new Vector3(x, 0.7f, 0), new Vector3(0.4f, 1.4f, 2 * HL), wallMat, true);
            Prim(PrimitiveType.Cube, "Side Trim", g, new Vector3(x, 1.42f, 0), new Vector3(0.45f, 0.06f, 2 * HL), trim, false);
        }
        Prim(PrimitiveType.Cube, "End Wall", g, new Vector3(0, 1.5f, HL + 0.2f), new Vector3(2 * HW + 0.8f, 3f, 0.4f), wallMat, true);

        // the Watcher: a giant wind-up tin robot on a tower, with one big camera eye
        var tower = Point("Watcher Tower", g, new Vector3(0, 0, HL + 3f), 0);
        foreach (float x in new[] { -1.6f, 1.6f })
            foreach (float z in new[] { -1.6f, 1.6f })
                Prim(PrimitiveType.Cube, "Leg", tower, new Vector3(x, 3.5f, z), new Vector3(0.3f, 7f, 0.3f), _metal, false);
        Prim(PrimitiveType.Cube, "Platform", tower, new Vector3(0, 7.1f, 0), new Vector3(4f, 0.2f, 4f), _metal, false);
        Prim(PrimitiveType.Cube, "Body", tower, new Vector3(0, 8.8f, 0), new Vector3(3f, 3.2f, 2.2f), rust, false);
        Prim(PrimitiveType.Cube, "Belly Plate", tower, new Vector3(0, 8.6f, -1.11f), new Vector3(1.8f, 1.6f, 0.05f), tin, false);
        for (int k = 0; k < 3; k++)
            Prim(PrimitiveType.Sphere, "Rivet", tower, new Vector3(-0.5f + k * 0.5f, 9.8f, -1.12f), Vector3.one * 0.15f, tin, false);
        foreach (float x in new[] { -1.8f, 1.8f })
            Prim(PrimitiveType.Cylinder, "Arm", tower, new Vector3(x, 8.6f, 0), new Vector3(0.45f, 1.3f, 0.45f), tin, false);
        var head = Point("Head", tower, new Vector3(0, 10.4f, 0), 180f);
        Prim(PrimitiveType.Cube, "Skull", head, new Vector3(0, 1f, 0), new Vector3(2.6f, 2f, 2.2f), tin, false);
        Prim(PrimitiveType.Cylinder, "Eye Ring", head, new Vector3(0, 1.05f, -1.12f), new Vector3(1.4f, 0.06f, 1.4f), rust, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        Prim(PrimitiveType.Cylinder, "Lens", head, new Vector3(0, 1.05f, -1.16f), new Vector3(1.1f, 0.04f, 1.1f), _dark, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        var eye = Prim(PrimitiveType.Sphere, "Eye Glow", head, new Vector3(0, 1.05f, -1.2f), new Vector3(0.6f, 0.6f, 0.12f),
                       Mat("Glow Red", unlit, new Color(1f, 0.2f, 0.15f)), false);
        eye.SetActive(false);
        Prim(PrimitiveType.Cube, "Mouth Grille", head, new Vector3(0, 0.3f, -1.11f), new Vector3(1.4f, 0.3f, 0.05f), _dark, false);
        Prim(PrimitiveType.Cylinder, "Antenna", head, new Vector3(0, 2.5f, 0), new Vector3(0.06f, 0.5f, 0.06f), _metal, false);
        Prim(PrimitiveType.Sphere, "Antenna Ball", head, new Vector3(0, 3.05f, 0), Vector3.one * 0.25f, _red, false);
        var key = Point("Wind-up Key", head, new Vector3(0, 1f, 1.1f), 0);   // on the back: you see it on GREEN
        Prim(PrimitiveType.Cylinder, "Shaft", key, new Vector3(0, 0, 0.3f), new Vector3(0.15f, 0.3f, 0.15f), GoldMat(), false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        foreach (float x in new[] { -0.45f, 0.45f })
            Prim(PrimitiveType.Sphere, "Key Lobe", key, new Vector3(x, 0, 0.62f), new Vector3(0.6f, 0.5f, 0.1f), GoldMat(), false);

        // traffic light
        var tl = Point("Traffic Light", g, new Vector3(6.5f, 0, HL - 1f), 0);
        Prim(PrimitiveType.Cylinder, "Pole", tl, new Vector3(0, 2.5f, 0), new Vector3(0.18f, 2.5f, 0.18f), _metal, false);
        Prim(PrimitiveType.Cube, "Box", tl, new Vector3(0, 5.6f, 0), new Vector3(0.8f, 1.6f, 0.6f), _dark, false);
        Prim(PrimitiveType.Sphere, "Red Off", tl, new Vector3(0, 6f, -0.28f), Vector3.one * 0.5f, Mat("Light Off Red", toon, new Color(0.3f, 0.05f, 0.05f)), false);
        Prim(PrimitiveType.Sphere, "Green Off", tl, new Vector3(0, 5.2f, -0.28f), Vector3.one * 0.5f, Mat("Light Off Green", toon, new Color(0.05f, 0.25f, 0.08f)), false);
        var red = Prim(PrimitiveType.Sphere, "Red On", tl, new Vector3(0, 6f, -0.3f), Vector3.one * 0.52f, Mat("Glow Red", unlit, new Color(1f, 0.2f, 0.15f)), false);
        var green = Prim(PrimitiveType.Sphere, "Green On", tl, new Vector3(0, 5.2f, -0.3f), Vector3.one * 0.52f, Mat("Glow Green", unlit, new Color(0.3f, 1f, 0.4f)), false);
        red.SetActive(false);
        green.SetActive(false);

        // the turrets, either side of the finish, aimed back down the field
        var tracerMat = Mat("Tracer", unlit, new Color(1f, 0.9f, 0.4f));
        var muzzles = new Transform[2];
        var tracers = new LineRenderer[2];
        for (int k = 0; k < 2; k++)
        {
            float x = k == 0 ? -HW - 1.5f : HW + 1.5f;
            var tr = Point("Turret", g, new Vector3(x, 0, finish + 2f), 0);
            Prim(PrimitiveType.Cylinder, "Post", tr, new Vector3(0, 1.75f, 0), new Vector3(0.3f, 1.75f, 0.3f), _metal, false);
            Prim(PrimitiveType.Sphere, "Dome", tr, new Vector3(0, 3.7f, 0), new Vector3(0.9f, 0.7f, 0.9f), _dark, false);
            Prim(PrimitiveType.Cylinder, "Barrel", tr, new Vector3(0, 3.7f, -0.7f), new Vector3(0.14f, 0.45f, 0.14f), _metal, false)
                .transform.localRotation = Quaternion.Euler(90, 0, 0);
            muzzles[k] = Point("Muzzle", tr, new Vector3(0, 3.7f, -1.2f), 0);
            tracers[k] = Line("Tracer", tr, tracerMat, 0.06f);
        }

        // the board, the rules and the buttons at the start
        Prim(PrimitiveType.Quad, "Board Back", g, new Vector3(-6f, 4.6f, HL - 0.03f), new Vector3(7f, 1.8f, 1f), _dark, false);
        var board = Text("Board", g, new Vector3(-6f, 4.6f, HL - 0.05f), new Vector2(6.8f, 1.7f), 0.6f, _popFont, "PRESS START");
        Sign(g, "STOP & GO", new Vector3(-6f, 0, start - 3.5f), Vector3.back);
        var rules = Text("Rules", g, new Vector3(-6f, 2.1f, start - 3.52f), new Vector2(3.2f, 1.2f), 0.2f, _font,
                         "Get the Fluffys over the finish line.\n<color=#40ff60>GREEN</color>: move.  <color=#ff3030>RED</color>: FREEZE.\n" +
                         "Anything moving on red gets shot.\nYou too.");
        rules.color = new Color(1f, 1f, 1f);
        var startSpot = Point("Start Spot", g, new Vector3(0, 0.1f, start - 1.5f), 0);
        var game = g.gameObject.AddComponent<FluffStopGo>();
        Setup(game);
        Button2("START", g, new Vector3(5f, 1.2f, start - 3.2f), Vector3.back, _green, game, nameof(FluffStopGo.StartGame));
        Summon(g, new Vector3(6f, 1.2f, start - 3.2f), Vector3.back, new Vector3(5.5f, 1.5f, start - 1.5f));

        var snd = Src(head, new Vector3(0, 1f, 0), 15f, 140f);
        var tune = Src(head, new Vector3(0, 1f, 0), 15f, 140f);
        tune.clip = Clip("MusicBox");
        tune.loop = true;

        game.fluffies = _fluffies;
        game.field = g;
        game.fieldHalf = new Vector3(HW, 6f, HL);
        game.finishZ = finish;
        game.startSpot = startSpot;
        game.watcherHead = head;
        game.eyeGlow = eye;
        game.redLight = red;
        game.greenLight = green;
        game.muzzles = muzzles;
        game.tracers = tracers;
        game.sound = snd;
        game.tune = tune;
        game.shotClip = Clip("Gunshot");
        game.buzzClip = Clip("Buzzer");
        game.startClip = Clip("Ding");
        game.board = board;
        Sync(game);
    }

    static Material GoldMat() => Mat("Gold", Shader.Find("FluffFight/Toon"), new Color(1f, 0.78f, 0.25f));

    // ------------------------------------------------------------------ THE TRIAL ROOM

    static readonly string[] TrapColorNames = { "RED", "BLUE", "GREEN", "YELLOW" };
    static readonly string[] TrapColorHex = { "ff3030", "4080ff", "40d060", "ffd030" };

    static void BuildTrapRoom(Transform pg)
    {
        var g = Group("The Trial Room", pg, new Vector3(64f, 0f, -14f), 90f);   // the door (local -Z) faces west
        Shader toon = Shader.Find("FluffFight/Toon");
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var grime = Mat("Grimy Tile", toon, new Color(0.55f, 0.6f, 0.52f));
        var floorMat = Mat("Grimy Floor", toon, new Color(0.28f, 0.27f, 0.25f));
        var rustMat = Mat("Rusty Pipe", toon, new Color(0.45f, 0.25f, 0.15f));
        const float W = 5f, D = 4f, H = 3.6f, T = 0.3f;

        Prim(PrimitiveType.Cube, "Floor", g, new Vector3(0, 0.05f, 0), new Vector3(2 * W, 0.1f, 2 * D), floorMat, true);
        Prim(PrimitiveType.Cube, "Back Wall", g, new Vector3(0, H / 2, D), new Vector3(2 * W + T, H, T), grime, true);
        Prim(PrimitiveType.Cube, "Left Wall", g, new Vector3(-W, H / 2, 0), new Vector3(T, H, 2 * D), grime, true);
        Prim(PrimitiveType.Cube, "Right Wall", g, new Vector3(W, H / 2, 0), new Vector3(T, H, 2 * D), grime, true);
        foreach (float side in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Front Wall", g, new Vector3(side * (W + 0.8f) / 2f, H / 2, -D), new Vector3(W - 0.8f, H, T), grime, true);
        Prim(PrimitiveType.Cube, "Over Door", g, new Vector3(0, (2.4f + H) / 2f, -D), new Vector3(1.8f, H - 2.4f, T), grime, true);
        Prim(PrimitiveType.Cube, "Ceiling", g, new Vector3(0, H + 0.4f, 0), new Vector3(2 * W + 0.6f, 0.8f, 2 * D + 0.6f), floorMat, true);
        for (int i = 0; i < 7; i++)   // tile grout lines, and a few stains
            Prim(PrimitiveType.Cube, "Grout", g, new Vector3(0, 0.4f + i * 0.45f, D - 0.16f), new Vector3(2 * W, 0.02f, 0.01f), floorMat, false);
        var rng = new System.Random(9);
        for (int i = 0; i < 6; i++)
        {
            var sp = MeshObj("Old Blood", g, _fm.splatMeshes[i % _fm.splatMeshes.Length], _fm.blood);
            sp.transform.localPosition = new Vector3((float)rng.NextDouble() * 6f - 3f, 0.11f, (float)rng.NextDouble() * 5f - 2.5f);
            sp.transform.localRotation = Quaternion.Euler(-90, (float)rng.NextDouble() * 360f, 0);
            sp.transform.localScale = Vector3.one * (0.6f + (float)rng.NextDouble() * 1.2f);
        }
        Prim(PrimitiveType.Cylinder, "Drain", g, new Vector3(0.8f, 0.105f, 1.6f), new Vector3(0.4f, 0.005f, 0.4f), _dark, false);
        Prim(PrimitiveType.Cylinder, "Pipe", g, new Vector3(-W + 0.3f, H - 0.4f, 0), new Vector3(0.18f, D, 0.18f), rustMat, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        Prim(PrimitiveType.Cylinder, "Pipe", g, new Vector3(W - 0.3f, 1.8f, D - 0.3f), new Vector3(0.18f, 1.8f, 0.18f), rustMat, false);
        for (int k = 0; k < 6; k++)   // a chain hanging off the pipe
            Prim(PrimitiveType.Sphere, "Chain Link", g, new Vector3(-W + 0.35f, H - 0.6f - k * 0.18f, -1.5f), new Vector3(0.08f, 0.14f, 0.04f), _metal, false);
        // a single bare bulb
        Prim(PrimitiveType.Cylinder, "Flex", g, new Vector3(1.8f, H - 0.4f, -1.5f), new Vector3(0.02f, 0.4f, 0.02f), _dark, false);
        Prim(PrimitiveType.Sphere, "Bulb", g, new Vector3(1.8f, H - 0.85f, -1.5f), Vector3.one * 0.18f, Mat("Bulb", unlit, new Color(1f, 0.92f, 0.6f)), false);

        // the chair
        var chair = Point("Chair", g, new Vector3(0, 0.1f, 0.5f), 0);
        Prim(PrimitiveType.Cube, "Seat", chair, new Vector3(0, 0.45f, 0), new Vector3(0.8f, 0.1f, 0.8f), _wood, true);
        Prim(PrimitiveType.Cube, "Back", chair, new Vector3(0, 1f, 0.38f), new Vector3(0.8f, 1.1f, 0.08f), _wood, true);
        foreach (float x in new[] { -0.35f, 0.35f })
            foreach (float z in new[] { -0.35f, 0.35f })
                Prim(PrimitiveType.Cube, "Leg", chair, new Vector3(x, 0.2f, z), new Vector3(0.07f, 0.4f, 0.07f), _wood, false);
        var straps = new GameObject[2];
        for (int k = 0; k < 2; k++)
        {
            straps[k] = Prim(PrimitiveType.Cube, "Strap", chair, new Vector3(0, 0.75f + k * 0.4f, 0), new Vector3(1f, 0.08f, 1f), _dark, false);
            straps[k].SetActive(false);
        }
        var seat = Point("Seat Point", chair, new Vector3(0, 0.98f, -0.02f), 0);
        var zone = Point("Chair Zone", chair, new Vector3(0, 0.98f, 0), 0);
        var exit = Point("Exit", chair, new Vector3(0, 0.9f, -0.9f), 180f);

        // the pendulum: a pivot in the ceiling, an arm that lowers, a spinning blade on the end
        var pend = Point("Pendulum", g, new Vector3(0, H, 0.5f), 0);
        Prim(PrimitiveType.Cube, "Mount", pend, new Vector3(0, 0.05f, 0), new Vector3(0.5f, 0.1f, 0.5f), _metal, false);
        var arm = Point("Arm", pend, Vector3.zero, 0);
        Prim(PrimitiveType.Cylinder, "Rod", arm, new Vector3(0, 0.1f, 0), new Vector3(0.06f, 1.05f, 0.06f), _metal, false);
        var blade = Point("Blade", arm, new Vector3(0, -0.95f, 0), 0);
        blade.localRotation = Quaternion.Euler(90, 0, 0);    // spins round local Y = the room's front-back axis: the disc swings across
        var steel = Mat("Saw Steel", toon, new Color(0.8f, 0.82f, 0.85f));
        Prim(PrimitiveType.Cylinder, "Disc", blade, Vector3.zero, new Vector3(0.84f, 0.01f, 0.84f), steel, false);
        Prim(PrimitiveType.Cylinder, "Hub", blade, Vector3.zero, new Vector3(0.16f, 0.03f, 0.16f), _dark, false);
        for (int k = 0; k < 18; k++)
        {
            float a = k * 20f;
            var tooth = Prim(PrimitiveType.Cube, "Tooth", blade, Quaternion.Euler(0, a, 0) * new Vector3(0, 0, 0.44f), new Vector3(0.05f, 0.012f, 0.09f), steel, false);
            tooth.transform.localRotation = Quaternion.Euler(0, a + 30f, 0);
        }
        Prim(PrimitiveType.Sphere, "Old Blood", blade, new Vector3(0.2f, 0.008f, 0.25f), new Vector3(0.15f, 0.005f, 0.1f), _fm.blood, false);
        var sawSound = Src(blade, Vector3.zero, 2f, 30f);
        sawSound.clip = Clip("SawLoop");
        sawSound.loop = true;

        // the TV with the clues, and the clock over the door
        Prim(PrimitiveType.Cube, "TV Stand", g, new Vector3(2.8f, 0.5f, -3.2f), new Vector3(1.1f, 0.8f, 0.6f), _wood, true);
        Prim(PrimitiveType.Cube, "TV", g, new Vector3(2.8f, 1.35f, -3.25f), new Vector3(1.1f, 0.85f, 0.7f), _dark, false);
        Prim(PrimitiveType.Quad, "Screen", g, new Vector3(2.8f, 1.38f, -2.89f), new Vector3(0.9f, 0.65f, 1f), Mat("TV Screen", unlit, new Color(0.05f, 0.07f, 0.06f)), false)
            .transform.localRotation = Quaternion.Euler(0, 180, 0);
        var tv = Text("TV Text", g, new Vector3(2.8f, 1.38f, -2.88f), new Vector2(0.86f, 0.6f), 0.18f, _font, "NO SIGNAL");
        tv.transform.localRotation = Quaternion.Euler(0, 180, 0);   // faces into the room
        var clock = Text("Clock", g, new Vector3(0, 2.95f, -D + 0.17f), new Vector2(1.6f, 0.45f), 0.4f, _popFont, "--:--");
        clock.transform.localRotation = Quaternion.Euler(0, 180, 0);
        clock.color = new Color(1f, 0.15f, 0.1f);
        Prim(PrimitiveType.Cube, "Crate", g, new Vector3(-3.6f, 0.4f, -2.8f), new Vector3(0.8f, 0.6f, 0.8f), _wood, true);
        Prim(PrimitiveType.Cube, "Tape Recorder", g, new Vector3(-3.6f, 0.78f, -2.8f), new Vector3(0.4f, 0.14f, 0.28f), _dark, false);

        var trap = g.gameObject.AddComponent<FluffTrap>();
        Setup(trap);
        // the four buttons, one per wall section
        var btnMats = new[] { _red, _blue, _green, _yellow };
        var btnPos = new[] { new Vector3(-W + 0.2f, 1.3f, 1.5f), new Vector3(W - 0.2f, 1.3f, 1.5f), new Vector3(-2.5f, 1.3f, D - 0.2f), new Vector3(2.5f, 1.3f, D - 0.2f) };
        var btnFace = new[] { Vector3.right, Vector3.left, Vector3.back, Vector3.back };
        for (int b = 0; b < 4; b++)
            Button2(TrapColorNames[b], g, btnPos[b], btnFace[b], btnMats[b], trap, "Press" + b);

        Sign(g, "THE TRIAL ROOM", new Vector3(-2.6f, 0, -D - 1.5f), Vector3.back);
        Summon(g, new Vector3(2.4f, 1.2f, -D - 1.2f), Vector3.back, new Vector3(2.4f, 1.5f, -D - 2.4f));
        var snd = Src(g, new Vector3(2.8f, 1.4f, -3f), 3f, 30f);

        trap.fluffies = _fluffies;
        trap.zone = zone;
        trap.zoneHalf = new Vector3(0.55f, 0.6f, 0.55f);
        trap.seat = seat;
        trap.exitPoint = exit;
        trap.pendulum = pend;
        trap.arm = arm;
        trap.armHigh = 0f;
        trap.armLow = -1.1f;
        trap.blade = blade;
        trap.straps = straps;
        trap.tv = tv;
        trap.clock = clock;
        trap.saw = sawSound;
        trap.sound = snd;
        trap.buzzClip = Clip("Buzzer");
        trap.goodClip = Clip("Ding");
        trap.freeClip = Clip("Fanfare");
        trap.staticClip = Clip("Zap");
        trap.seconds = 40f;
        trap.penalty = 8f;
        trap.colorNames = TrapColorNames;
        trap.colorHex = TrapColorHex;
        Sync(trap);
    }
}
#endif
