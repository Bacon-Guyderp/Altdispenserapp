#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Lucky Fluff Casino, north of the bottomless pit. Red carpet,
/// gold trim, a row of slot machines (FluffSlots), card tables and a bar for show, and on the stage
/// the Wheel of Misfortune (FluffWheel), which you strap a Fluffy to.
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly string[] SlotSymbols =
    {
        "<color=#ff3030>7</color>", "<color=#ffd040>CROWN</color>", "<color=#ffe060>FLUFF</color>",
        "<color=#d08040>BAT</color>", "<color=#e0e0e0>SKULL</color>", "<color=#60c0ff>BAR</color>"
    };
    static readonly int[] SlotWeights = { 1, 2, 3, 3, 2, 4 };
    static readonly int[] SlotPays = { 500, 200, 100, 60, 0, 40 };   // 0: the house wins (three skulls)

    static readonly string[] WheelNames = { "FREE PASS", "SPIKES", "LAUNCH", "ZAP", "BURN", "SPIN AGAIN", "SHREDDER", "JACKPOT" };
    static readonly int[] WheelOutcomes =
    {
        FluffWheel.Free, FluffWheel.Spikes, FluffWheel.Launch, FluffWheel.Zap,
        FluffWheel.Burn, FluffWheel.Again, FluffWheel.Shred, FluffWheel.Jackpot
    };

    static void BuildCasino(Transform pg)
    {
        var c = Group("Lucky Fluff Casino", pg, new Vector3(-10f, 0f, 62f), 0f);   // the front (local -Z) faces south
        Shader toon = Shader.Find("FluffFight/Toon");
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var carpet = Mat("Casino Carpet", toon, new Color(0.55f, 0.06f, 0.1f));
        var wallMat = Mat("Casino Wall", toon, new Color(0.18f, 0.08f, 0.22f));
        var gold = Mat("Gold", toon, new Color(1f, 0.78f, 0.25f));
        var felt = Mat("Felt", toon, new Color(0.08f, 0.45f, 0.2f));
        var neonPink = Mat("Neon Pink", unlit, new Color(1f, 0.35f, 0.75f));
        var neonGold = Mat("Neon Gold", unlit, new Color(1f, 0.85f, 0.3f));
        const float W = 12f, D = 8f, H = 6f, T = 0.3f;

        // the building
        Prim(PrimitiveType.Cube, "Floor", c, new Vector3(0, 0.05f, 0), new Vector3(2 * W, 0.1f, 2 * D), carpet, true);
        Prim(PrimitiveType.Cube, "Back Wall", c, new Vector3(0, H / 2, D), new Vector3(2 * W + T, H, T), wallMat, true);
        Prim(PrimitiveType.Cube, "Left Wall", c, new Vector3(-W, H / 2, 0), new Vector3(T, H, 2 * D), wallMat, true);
        Prim(PrimitiveType.Cube, "Right Wall", c, new Vector3(W, H / 2, 0), new Vector3(T, H, 2 * D), wallMat, true);
        foreach (float side in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Front Wall", c, new Vector3(side * (W + 2f) / 2f, H / 2, -D), new Vector3(W - 2f, H, T), wallMat, true);
        Prim(PrimitiveType.Cube, "Over Door", c, new Vector3(0, (3.5f + H) / 2f, -D), new Vector3(4.2f, H - 3.5f, T), wallMat, true);
        Prim(PrimitiveType.Cube, "Roof", c, new Vector3(0, H + 0.15f, 0), new Vector3(2 * W + 0.6f, 0.3f, 2 * D + 0.6f), wallMat, true);
        foreach (float y in new[] { 0.15f, H - 0.15f })   // gold trim round the inside
        {
            Prim(PrimitiveType.Cube, "Trim", c, new Vector3(0, y, D - 0.17f), new Vector3(2 * W, 0.12f, 0.05f), gold, false);
            Prim(PrimitiveType.Cube, "Trim", c, new Vector3(-W + 0.17f, y, 0), new Vector3(0.05f, 0.12f, 2 * D), gold, false);
            Prim(PrimitiveType.Cube, "Trim", c, new Vector3(W - 0.17f, y, 0), new Vector3(0.05f, 0.12f, 2 * D), gold, false);
        }
        // the sign, with a ring of bulbs
        Prim(PrimitiveType.Cube, "Sign Board", c, new Vector3(0, H + 1.4f, -D + 0.2f), new Vector3(12f, 2.2f, 0.3f), _dark, false);
        var sign = Text("Sign", c, new Vector3(0, H + 1.4f, -D + 0.03f), new Vector2(11.5f, 2f), 1.6f, _popFont,
                        "<b>LUCKY FLUFF</b>\n<size=50%>CASINO  -  THE HOUSE ALWAYS WINS</size>");
        sign.color = new Color(1f, 0.85f, 0.3f);
        for (int i = 0; i < 30; i++)
        {
            float per = 2f * (12f + 2.2f), d = i / 30f * per;   // walk round the board's edge
            Vector3 p;
            if (d < 12f) p = new Vector3(-6f + d, H + 0.3f, 0);
            else if (d < 14.2f) p = new Vector3(6f, H + 0.3f + (d - 12f), 0);
            else if (d < 26.2f) p = new Vector3(6f - (d - 14.2f), H + 2.5f, 0);
            else p = new Vector3(-6f, H + 2.5f - (d - 26.2f), 0);
            p.z = -D + 0.02f;
            Prim(PrimitiveType.Sphere, "Bulb", c, p, Vector3.one * 0.16f, i % 2 == 0 ? neonGold : neonPink, false);
        }
        foreach (float x in new[] { -2.1f, 2.1f })   // gold columns by the door
            Prim(PrimitiveType.Cylinder, "Column", c, new Vector3(x, 1.75f, -D - 0.3f), new Vector3(0.4f, 1.75f, 0.4f), gold, true);

        // chandeliers
        foreach (float x in new[] { -6f, 0f, 6f })
        {
            var ch = Point("Chandelier", c, new Vector3(x, H - 1.2f, -1f), 0);
            Prim(PrimitiveType.Cylinder, "Chain", ch, new Vector3(0, 0.6f, 0), new Vector3(0.04f, 0.6f, 0.04f), gold, false);
            Prim(PrimitiveType.Sphere, "Body", ch, Vector3.zero, new Vector3(0.7f, 0.35f, 0.7f), gold, false);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                Prim(PrimitiveType.Sphere, "Crystal", ch, new Vector3(Mathf.Cos(a) * 0.55f, -0.15f, Mathf.Sin(a) * 0.55f), Vector3.one * 0.14f, neonGold, false);
            }
        }

        // slot machines down the left wall
        for (int i = 0; i < 5; i++)
            SlotMachine(c, new Vector3(-W + 0.75f, 0.1f, -5f + i * 2.5f), -90f, i, gold, neonGold);

        // card tables and a bar, for show
        foreach (var p in new[] { new Vector3(6f, 0, -4f), new Vector3(6f, 0, 1f) })
        {
            Prim(PrimitiveType.Cylinder, "Table", c, p + Vector3.up * 0.85f, new Vector3(2.2f, 0.05f, 2.2f), felt, true);
            Prim(PrimitiveType.Cylinder, "Table Rim", c, p + Vector3.up * 0.82f, new Vector3(2.4f, 0.05f, 2.4f), gold, false);
            Prim(PrimitiveType.Cylinder, "Table Leg", c, p + Vector3.up * 0.42f, new Vector3(0.3f, 0.42f, 0.3f), _dark, false);
            var rng = new System.Random((int)(p.z * 10f) + 100);
            for (int k = 0; k < 6; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = (float)rng.NextDouble() * 0.8f;
                int h = 1 + rng.Next(4);
                Prim(PrimitiveType.Cylinder, "Chips", c, p + new Vector3(Mathf.Cos(a) * r, 0.9f + h * 0.02f, Mathf.Sin(a) * r),
                     new Vector3(0.12f, h * 0.02f, 0.12f), k % 3 == 0 ? _red : k % 3 == 1 ? _blue : _white, false);
            }
            for (int k = 0; k < 4; k++)   // cards dealt
                Prim(PrimitiveType.Cube, "Card", c, p + new Vector3(Mathf.Cos(k * 1.57f) * 0.6f, 0.905f, Mathf.Sin(k * 1.57f) * 0.6f),
                     new Vector3(0.1f, 0.005f, 0.14f), _white, false).transform.localRotation = Quaternion.Euler(0, k * 90f + 20f, 0);
        }
        Prim(PrimitiveType.Cube, "Bar", c, new Vector3(W - 0.9f, 0.6f, 5f), new Vector3(1.2f, 1.1f, 4.5f), gold, true);
        Prim(PrimitiveType.Cube, "Bar Top", c, new Vector3(W - 0.9f, 1.2f, 5f), new Vector3(1.4f, 0.08f, 4.7f), _dark, false);
        for (int k = 0; k < 5; k++)
            Prim(PrimitiveType.Cylinder, "Bottle", c, new Vector3(W - 0.5f, 1.4f, 3.2f + k * 0.8f), new Vector3(0.12f, 0.17f, 0.12f),
                 k % 2 == 0 ? _green : _orange, false);

        BuildWheel(c, new Vector3(-1f, 0, D - 2.2f), gold, neonGold, neonPink);

        Summon(c, new Vector3(2.9f, 1.2f, -D + 0.35f), Vector3.forward, new Vector3(2.5f, 1.5f, -5f));
    }

    static void SlotMachine(Transform parent, Vector3 pos, float rotY, int index, Material gold, Material neon)
    {
        var m = Group("Slot Machine " + (index + 1), parent, pos, rotY);
        var body = Mat(index % 2 == 0 ? "Slot Red" : "Slot Purple", Shader.Find("FluffFight/Toon"),
                       index % 2 == 0 ? new Color(0.8f, 0.12f, 0.15f) : new Color(0.45f, 0.15f, 0.7f));
        var col = m.gameObject.AddComponent<BoxCollider>();     // click the machine (or its lever) to play
        col.center = new Vector3(0, 0.9f, 0);
        col.size = new Vector3(1.3f, 1.8f, 0.8f);
        Prim(PrimitiveType.Cube, "Cabinet", m, new Vector3(0, 0.9f, 0), new Vector3(1f, 1.8f, 0.8f), body, false);
        Prim(PrimitiveType.Cube, "Topper", m, new Vector3(0, 1.95f, 0.05f), new Vector3(1f, 0.3f, 0.6f), gold, false);
        var top = Text("Topper Text", m, new Vector3(0, 1.95f, -0.26f), new Vector2(0.95f, 0.28f), 0.2f, _popFont, "<b>LUCKY FLUFF</b>");
        top.color = new Color(0.3f, 0.05f, 0.1f);
        Prim(PrimitiveType.Quad, "Reel Window", m, new Vector3(0, 1.25f, -0.405f), new Vector3(0.86f, 0.32f, 1f), _white, false);
        var reels = new TMPro.TextMeshPro[3];
        for (int r = 0; r < 3; r++)
        {
            reels[r] = Text("Reel " + (r + 1), m, new Vector3(-0.28f + r * 0.28f, 1.25f, -0.41f), new Vector2(0.26f, 0.26f), 0.14f, _popFont, "7");
            Prim(PrimitiveType.Quad, "Divider", m, new Vector3(-0.14f + (r % 2) * 0.28f, 1.25f, -0.408f), new Vector3(0.015f, 0.3f, 1f), _dark, false);
        }
        var msg = Text("Message", m, new Vector3(0, 1.58f, -0.41f), new Vector2(0.95f, 0.3f), 0.1f, _font, "");
        var credits = Text("Credits", m, new Vector3(0, 0.98f, -0.41f), new Vector2(0.9f, 0.14f), 0.08f, _font, "CREDITS: 100");
        credits.color = new Color(1f, 0.85f, 0.3f);
        Prim(PrimitiveType.Cube, "Tray", m, new Vector3(0, 0.5f, -0.45f), new Vector3(0.7f, 0.12f, 0.2f), gold, false);
        var lever = Point("Lever", m, new Vector3(0.58f, 1.1f, 0), 0);
        Prim(PrimitiveType.Cylinder, "Arm", lever, new Vector3(0, 0.3f, 0), new Vector3(0.05f, 0.3f, 0.05f), _metal, false);
        Prim(PrimitiveType.Sphere, "Knob", lever, new Vector3(0, 0.62f, 0), Vector3.one * 0.14f, _red, false);
        var glove = Point("Glove", m, new Vector3(0, 1f, -0.15f), 0);
        Prim(PrimitiveType.Sphere, "Fist", glove, Vector3.zero, new Vector3(0.32f, 0.28f, 0.36f), _red, false);
        Prim(PrimitiveType.Cylinder, "Cuff", glove, new Vector3(0, 0, 0.2f), new Vector3(0.2f, 0.06f, 0.2f), _white, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        Prim(PrimitiveType.Cube, "Spring", glove, new Vector3(0, 0, 0.8f), new Vector3(0.05f, 0.05f, 1.2f), _metal, false);
        var confetti = Particles("Confetti", m, new Vector3(0, 2.2f, -0.2f), new Color(1f, 0.3f, 0.6f), new Color(0.3f, 0.9f, 1f),
                                 0.04f, 0.09f, 2f, 4.5f, 1.5f, 2.5f, 0.5f, 35f);
        confetti.transform.localRotation = Quaternion.Euler(-60, 0, 0);
        var snd = Src(m, new Vector3(0, 1.3f, -0.3f), 2f, 20f);

        var s = m.gameObject.AddComponent<FluffSlots>();
        Setup(s);
        s.reels = reels;
        s.credits = credits;
        s.message = msg;
        s.lever = lever;
        s.glove = glove;
        s.sound = snd;
        s.tickClip = Clip("Tick");
        s.winClip = Clip("Coins");
        s.jackpotClip = Clip("Fanfare");
        s.loseClip = Clip("Buzzer");
        s.punchClip = Clip("Punch1");
        s.confetti = confetti;
        s.symbols = SlotSymbols;
        s.weights = SlotWeights;
        s.pays = SlotPays;
        Sync(s);
        var u = Backing(s);
        if (u != null) { u.interactText = "Pull the lever (10 credits)"; u.proximity = 2.5f; }
    }

    static void BuildWheel(Transform c, Vector3 stagePos, Material gold, Material neonGold, Material neonPink)
    {
        var st = Group("Wheel of Misfortune", c, stagePos, 0);
        const float stageH = 0.8f, R = 2.3f;
        Prim(PrimitiveType.Cube, "Stage", st, new Vector3(0, stageH / 2, 0), new Vector3(9f, stageH, 4f), _dark, true);
        Prim(PrimitiveType.Cube, "Stage Edge", st, new Vector3(0, stageH - 0.03f, -2.01f), new Vector3(9f, 0.06f, 0.03f), gold, false);
        for (int k = 0; k < 3; k++)   // steps up the front, tallest nearest the stage
        {
            float h = stageH * (3 - k) / 4f;
            Prim(PrimitiveType.Cube, "Step", st, new Vector3(3.6f, h / 2f, -2.15f - k * 0.3f), new Vector3(1.4f, h, 0.3f), _dark, true);
        }
        Vector3 center = new Vector3(0, stageH + R + 0.5f, 0.6f);
        foreach (float x in new[] { -0.9f, 0.9f })
            Prim(PrimitiveType.Cube, "Stand", st, new Vector3(x, (stageH + center.y) / 2f, 1.1f), new Vector3(0.25f, center.y - stageH, 0.25f), gold, false);

        var wheel = Point("Wheel", st, center, 0);
        var diskMat = Mat("Wheel Face", Shader.Find("FluffFight/Blood"), Color.white);
        diskMat.SetFloat("_Shine", 0.2f);
        MeshObj("Face", wheel, SaveMesh(WheelMesh(R, WheelNames.Length), "Wheel Face"), diskMat);
        Prim(PrimitiveType.Cylinder, "Back", wheel, new Vector3(0, 0, 0.08f), new Vector3(2 * R + 0.2f, 0.06f, 2 * R + 0.2f), gold, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        Prim(PrimitiveType.Cylinder, "Hub", wheel, new Vector3(0, 0, -0.05f), new Vector3(0.5f, 0.06f, 0.5f), gold, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        int n = WheelNames.Length;
        for (int i = 0; i < n; i++)
        {
            float phi = i * 360f / n;
            var rot = Quaternion.Euler(0, 0, phi);
            var lbl = Text("Label " + WheelNames[i], wheel, rot * new Vector3(0, R * 0.66f, -0.03f), new Vector2(1.5f, 0.4f), 0.32f, _popFont, "<b>" + WheelNames[i] + "</b>");
            lbl.transform.localRotation = rot * Quaternion.Euler(0, 0, 90);   // reads along the spoke
            lbl.color = i == 7 ? new Color(0.2f, 0f, 0f) : Color.white;
            Prim(PrimitiveType.Sphere, "Peg", wheel, Quaternion.Euler(0, 0, phi + 180f / n) * new Vector3(0, R - 0.08f, -0.06f), Vector3.one * 0.1f, gold, false);
        }
        for (int i = 0; i < 24; i++)   // bulbs round the rim
        {
            float a = i * Mathf.PI * 2f / 24f;
            Prim(PrimitiveType.Sphere, "Bulb", st, center + new Vector3(Mathf.Cos(a) * (R + 0.3f), Mathf.Sin(a) * (R + 0.3f), 0.05f), Vector3.one * 0.13f,
                 i % 2 == 0 ? neonGold : neonPink, false);
        }
        var pointer = MeshObj("Pointer", st, _spike, _red);
        pointer.transform.localPosition = center + new Vector3(0, R + 0.55f, -0.15f);
        pointer.transform.localRotation = Quaternion.Euler(0, 0, 180);
        pointer.transform.localScale = new Vector3(0.22f, 0.5f, 0.22f);

        var strap = Point("Strap", wheel, new Vector3(0, 1.3f, -0.55f), 0);
        var zone = Point("Strap Zone", st, center + new Vector3(0, 0, -0.6f), 0);
        var board = Text("Wheel Board", st, new Vector3(0, center.y + R + 1.25f, 0.6f), new Vector2(6f, 0.9f), 0.45f, _popFont, "");
        board.color = new Color(1f, 0.9f, 0.5f);
        var snd = Src(st, center, 4f, 40f);
        var sparks = Particles("Sparks", st, center, new Color(1f, 1f, 0.6f), new Color(0.5f, 0.8f, 1f), 0.03f, 0.07f, 3f, 7f, 0.3f, 0.7f, 1f, 180f);
        var flames = Particles("Flames", st, center, new Color(1f, 0.5f, 0.1f), new Color(1f, 0.9f, 0.3f), 0.15f, 0.35f, 1f, 2.5f, 0.5f, 1f, -0.4f, 180f);
        var confetti = Particles("Confetti", st, center, new Color(1f, 0.3f, 0.6f), new Color(0.3f, 0.9f, 1f), 0.04f, 0.09f, 2f, 5f, 1.5f, 2.5f, 0.5f, 180f);

        var w = st.gameObject.AddComponent<FluffWheel>();
        Setup(w);
        Button2("SPIN", st, new Vector3(-3.2f, stageH + 1.1f, -1.4f), Vector3.back, _red, w, nameof(FluffWheel.Spin));
        w.fluffies = _fluffies;
        w.wheel = wheel;
        w.strap = strap;
        w.zone = zone;
        w.zoneHalf = new Vector3(R, R, 0.9f);
        w.outcomes = WheelOutcomes;
        w.names = WheelNames;
        w.spinSeconds = 6f;
        w.board = board;
        w.sound = snd;
        w.tickClip = Clip("Tick");
        w.buzzClip = Clip("Buzzer");
        w.zapClip = Clip("Zap");
        w.fireClip = Clip("Explosion");
        w.winClip = Clip("Fanfare");
        w.launchClip = Clip("Catapult");
        w.sparks = sparks;
        w.flames = flames;
        w.confetti = confetti;
        Sync(w);
    }

    /// <summary>The wheel's face: n coloured wedges in the XY plane (facing -Z), wedge i centred
    /// at i * 360/n degrees round from the top (the way the wheel turns).</summary>
    static Mesh WheelMesh(float radius, int n)
    {
        var v = new List<Vector3>();
        var col = new List<Color>();
        var t = new List<int>();
        const int sub = 8;
        for (int i = 0; i < n; i++)
        {
            Color c = i == 0 ? new Color(0.2f, 0.75f, 0.3f) : i == n - 1 ? new Color(1f, 0.8f, 0.2f) : i % 2 == 1 ? new Color(0.8f, 0.1f, 0.12f) : new Color(0.12f, 0.1f, 0.14f);
            int baseIdx = v.Count;
            v.Add(Vector3.zero);
            col.Add(c * 0.8f);
            float s = 360f / n;
            for (int k = 0; k <= sub; k++)
            {
                float phi = (i * s - s / 2f + s * k / sub) * Mathf.Deg2Rad;
                v.Add(new Vector3(-Mathf.Sin(phi), Mathf.Cos(phi), 0) * radius);
                col.Add(c);
            }
            for (int k = 0; k < sub; k++) t.AddRange(new[] { baseIdx, baseIdx + 1 + k, baseIdx + 2 + k });
        }
        var m = new Mesh { name = "Wheel Face" };
        m.SetVertices(v);
        m.SetColors(col);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
#endif
