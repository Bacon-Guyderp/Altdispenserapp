#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Suds &amp; Screams Laundromat, east of the shredder. A tiled
/// shop with a big front window: four industrial washers along the back wall and three tumble
/// dryers down the right, plus the usual folding table, baskets, chairs and soap machine. Shove a
/// Fluffy into any open door (see FluffWasher).
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly string[] WasherInLines = { "Wait, it's wet in here!", "I'm DRY CLEAN ONLY!", "Not on hot! NOT ON HOT!", "Is this the spa?" };
    static readonly string[] WasherOutLines = { "I'm so clean it HURTS.", "I shrank. I definitely shrank.", "Everything smells like lavender and pain.",
                                                "I saw my whole life spin before my eyes.", "Why is everything pink?" };
    static readonly string[] DryerInLines = { "It's getting HOT in here!", "Not the tumble dry!", "Wait, I'm already dry!", "Let me ouuuut!" };
    static readonly string[] DryerOutLines = { "I'm SO fluffy now.", "I'm full of static!", "Why am I warm and crunchy?",
                                               "The room won't stop spinning.", "Ow. Ow. Ow. Hot. Ow." };

    static void BuildLaundromat(Transform pg)
    {
        var l = Group("Laundromat", pg, new Vector3(46f, 0f, 2f), 90f);   // the front (local -Z) faces west, towards the ring
        Shader toon = Shader.Find("FluffFight/Toon");
        var wall = Mat("Laundromat Wall", toon, new Color(0.62f, 0.85f, 0.88f));
        var tileA = Mat("Tile White", toon, new Color(0.95f, 0.95f, 0.93f));
        var tileB = Mat("Tile Black", toon, new Color(0.15f, 0.15f, 0.18f));
        var glass = Mat("Glass", Shader.Find("FluffFight/Glass"), new Color(0.7f, 0.9f, 1f, 0.12f));
        const float W = 8f, D = 6f, H = 4.5f, T = 0.3f;

        // floor, checkered
        Prim(PrimitiveType.Cube, "Floor", l, new Vector3(0, 0.05f, 0), new Vector3(2 * W, 0.1f, 2 * D), tileA, true);
        for (int x = 0; x < 8; x++)
            for (int z = 0; z < 6; z++)
                if ((x + z) % 2 == 1)
                    Prim(PrimitiveType.Quad, "Tile", l, new Vector3(-W + 1f + x * 2f, 0.105f, -D + 1f + z * 2f), new Vector3(2f, 2f, 1f), tileB, false)
                        .transform.localRotation = Quaternion.Euler(90, 0, 0);

        // walls and roof; the front has a doorway and a long window either side of it
        Prim(PrimitiveType.Cube, "Back Wall", l, new Vector3(0, H / 2, D), new Vector3(2 * W + T, H, T), wall, true);
        Prim(PrimitiveType.Cube, "Left Wall", l, new Vector3(-W, H / 2, 0), new Vector3(T, H, 2 * D), wall, true);
        Prim(PrimitiveType.Cube, "Right Wall", l, new Vector3(W, H / 2, 0), new Vector3(T, H, 2 * D), wall, true);
        foreach (float side in new[] { -1f, 1f })
        {
            float cx = side * (1.5f + W) / 2f, w = W - 1.5f;
            Prim(PrimitiveType.Cube, "Front Low", l, new Vector3(cx, 0.5f, -D), new Vector3(w, 1f, T), wall, true);
            Prim(PrimitiveType.Cube, "Window", l, new Vector3(cx, 2f, -D), new Vector3(w, 2f, 0.05f), glass, true);
        }
        Prim(PrimitiveType.Cube, "Front High", l, new Vector3(0, (3f + H) / 2f, -D), new Vector3(2 * W + T, H - 3f, T), wall, true);
        Prim(PrimitiveType.Cube, "Roof", l, new Vector3(0, H + 0.15f, 0), new Vector3(2 * W + 0.6f, 0.3f, 2 * D + 0.6f), _white, true);

        // the shop sign on the roof
        Prim(PrimitiveType.Cube, "Sign Board", l, new Vector3(0, H + 0.95f, -D + 0.1f), new Vector3(9f, 1.3f, 0.2f), _btnMat, false);
        var sign = Text("Sign", l, new Vector3(0, H + 0.95f, -D - 0.02f), new Vector2(8.6f, 1.2f), 1.1f, _popFont,
                        "<b>SUDS & SCREAMS</b>\n<size=55%>LAUNDROMAT  -  FLUFFYS WASHED WHILE YOU WAIT</size>");
        sign.color = new Color(1f, 0.95f, 0.6f);

        // the machines
        for (int i = 0; i < 4; i++)
            Machine(l, new Vector3(-4.05f + i * 2.7f, 0.1f, D - 1.15f), 0f, false, "WASHER " + (i + 1));
        for (int i = 0; i < 3; i++)
            Machine(l, new Vector3(W - 1.15f, 0.1f, -3.4f + i * 2.7f), 90f, true, "DRYER " + (i + 1));

        // the rest of the laundromat
        Prim(PrimitiveType.Cube, "Folding Table", l, new Vector3(-6.6f, 0.95f, 0.5f), new Vector3(1.4f, 0.1f, 4f), _white, true);
        foreach (float z in new[] { -1.3f, 2.3f })
            Prim(PrimitiveType.Cube, "Table Legs", l, new Vector3(-6.6f, 0.5f, z), new Vector3(1.2f, 0.85f, 0.1f), _metal, false);
        var basketA = Mat("Basket Blue", toon, new Color(0.3f, 0.6f, 0.95f));
        var basketB = Mat("Basket Pink", toon, new Color(0.95f, 0.5f, 0.7f));
        Basket(l, new Vector3(-6.6f, 1f, -0.6f), basketA);
        Basket(l, new Vector3(-6.4f, 0.1f, 3.6f), basketB);
        Basket(l, new Vector3(-3.5f, 0.1f, 2.8f), basketA);
        for (int i = 0; i < 4; i++)   // plastic chairs under the window, facing the machines
        {
            var c = Point("Chair", l, new Vector3(-6.8f + i * 0.9f, 0.1f, -5.2f), 0);
            Prim(PrimitiveType.Cube, "Seat", c, new Vector3(0, 0.45f, 0), new Vector3(0.6f, 0.06f, 0.6f), _orange, true);
            Prim(PrimitiveType.Cube, "Back", c, new Vector3(0, 0.8f, -0.28f), new Vector3(0.6f, 0.6f, 0.05f), _orange, false);
            Prim(PrimitiveType.Cube, "Legs", c, new Vector3(0, 0.22f, 0), new Vector3(0.5f, 0.44f, 0.5f), _metal, false);
        }
        Prim(PrimitiveType.Cube, "Soap Machine", l, new Vector3(-7.2f, 1f, 4.9f), new Vector3(1f, 1.8f, 0.8f), _red, true);
        var soap = Text("Soap", l, new Vector3(-6.69f, 1.5f, 4.9f), new Vector2(0.75f, 0.4f), 0.35f, _popFont, "<b>SOAP</b>\n<size=50%>& BLEACH</size>");
        soap.transform.localRotation = Quaternion.Euler(0, -90, 0);   // faces into the room
        var rules = Text("Rules", l, new Vector3(-W + 0.17f, 2.6f, -3f), new Vector2(2.4f, 1.4f), 0.22f, _font,
                         "<b>LAUNDROMAT RULES</b>\n1. Do not leave Fluffys unattended.\n2. Fluffys must be removed promptly after the cycle.\n" +
                         "3. The management is not responsible for screaming.\n4. No refunds for pink loads.");
        rules.transform.localRotation = Quaternion.Euler(0, -90, 0);
        rules.color = new Color(0.1f, 0.1f, 0.15f);

        Summon(l, new Vector3(-1.9f, 1.2f, -D + 0.25f), Vector3.forward, new Vector3(-2f, 1.5f, -3f));
    }

    static void Basket(Transform parent, Vector3 pos, Material mat)
    {
        var b = Point("Laundry Basket", parent, pos, 0);
        Prim(PrimitiveType.Cube, "Bottom", b, new Vector3(0, 0.02f, 0), new Vector3(0.7f, 0.04f, 0.5f), mat, false);
        Prim(PrimitiveType.Cube, "Side", b, new Vector3(0.33f, 0.2f, 0), new Vector3(0.04f, 0.4f, 0.5f), mat, false);
        Prim(PrimitiveType.Cube, "Side", b, new Vector3(-0.33f, 0.2f, 0), new Vector3(0.04f, 0.4f, 0.5f), mat, false);
        Prim(PrimitiveType.Cube, "Side", b, new Vector3(0, 0.2f, 0.23f), new Vector3(0.7f, 0.4f, 0.04f), mat, false);
        Prim(PrimitiveType.Cube, "Side", b, new Vector3(0, 0.2f, -0.23f), new Vector3(0.7f, 0.4f, 0.04f), mat, false);
        Prim(PrimitiveType.Sphere, "Laundry", b, new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.3f, 0.42f), _white, false);
    }

    /// <summary>One industrial front-loader, its front (with the round door) facing local -Z.</summary>
    static void Machine(Transform parent, Vector3 pos, float rotY, bool dryer, string label)
    {
        var m = Group(label, parent, pos, rotY);
        Shader toon = Shader.Find("FluffFight/Toon");
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var body = dryer ? _white : _metal;
        var trim = dryer ? Mat("Dryer Trim", toon, new Color(0.85f, 0.45f, 0.2f)) : Mat("Washer Trim", toon, new Color(0.2f, 0.45f, 0.85f));

        // the cabinet, hollow at the front: the opening is 1.8 x 1.5, the drum sits inside it
        Prim(PrimitiveType.Cube, "Back", m, new Vector3(0, 1.2f, 0.9f), new Vector3(2.2f, 2.4f, 0.2f), body, true);
        Prim(PrimitiveType.Cube, "Left", m, new Vector3(-1f, 1.2f, 0), new Vector3(0.2f, 2.4f, 2f), body, true);
        Prim(PrimitiveType.Cube, "Right", m, new Vector3(1f, 1.2f, 0), new Vector3(0.2f, 2.4f, 2f), body, true);
        Prim(PrimitiveType.Cube, "Bottom", m, new Vector3(0, 0.175f, 0), new Vector3(2.2f, 0.35f, 2f), body, true);
        Prim(PrimitiveType.Cube, "Top", m, new Vector3(0, 2.125f, 0), new Vector3(2.2f, 0.55f, 2f), body, true);
        Prim(PrimitiveType.Cube, "Stripe", m, new Vector3(0, 1.88f, -1.005f), new Vector3(2.2f, 0.06f, 0.01f), trim, false);

        // the drum: a shell with paddles, turning round the machine's front-back axis
        var drum = Point("Drum", m, new Vector3(0, 1.1f, 0.1f), 0);
        var shell = MeshObj("Shell", drum, SaveMesh(BandMesh(), "CrownBand"), _dark);
        shell.transform.localPosition = new Vector3(0, 0, -0.85f);
        shell.transform.localRotation = Quaternion.Euler(90, 0, 0);
        shell.transform.localScale = new Vector3(0.74f, 1.6f, 0.74f);
        Prim(PrimitiveType.Cylinder, "Drum Back", drum, new Vector3(0, 0, 0.7f), new Vector3(1.5f, 0.02f, 1.5f), _concrete, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        for (int k = 0; k < 3; k++)
        {
            float a = k * 120f;
            var paddle = Prim(PrimitiveType.Cube, "Paddle", drum, Quaternion.Euler(0, 0, a) * new Vector3(0, 0.62f, 0), new Vector3(0.12f, 0.22f, 1.3f), _metal, false);
            paddle.transform.localRotation = Quaternion.Euler(0, 0, a);
        }
        var hold = Point("Hold", drum, new Vector3(0, -0.22f, -0.15f), 0);

        // water (washer) or a hot glow (dryer): shown while it runs; the script tints it
        var fillMat = dryer ? Mat("Dryer Heat", Shader.Find("FluffFight/Glass"), new Color(1f, 0.5f, 0.15f, 0.5f))
                            : Mat("Wash Water", Shader.Find("FluffFight/Glass"), new Color(0.45f, 0.7f, 1f, 0.55f));
        var fill = dryer ? Prim(PrimitiveType.Cube, "Heat", m, new Vector3(0, 1.1f, -0.05f), new Vector3(1.75f, 1.45f, 1.7f), fillMat, false)
                         : Prim(PrimitiveType.Cube, "Water", m, new Vector3(0, 0.65f, -0.05f), new Vector3(1.75f, 0.6f, 1.7f), fillMat, false);
        fill.SetActive(false);

        // the door: round window in a chrome ring, hinged on the left
        var door = Point("Door", m, new Vector3(-0.8f, 1.1f, -1.08f), 100f);
        var glassMat = Mat("Glass", Shader.Find("FluffFight/Glass"), new Color(0.7f, 0.9f, 1f, 0.12f));
        Prim(PrimitiveType.Cylinder, "Window", door, new Vector3(0.8f, 0, 0), new Vector3(1.4f, 0.02f, 1.4f), glassMat, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        var ring = MeshObj("Ring", door, _fm.haloMesh, _metal);
        ring.transform.localPosition = new Vector3(0.8f, 0, 0);
        ring.transform.localRotation = Quaternion.Euler(90, 0, 0);
        ring.transform.localScale = Vector3.one * 0.76f;
        Prim(PrimitiveType.Cube, "Handle", door, new Vector3(1.45f, 0, -0.1f), new Vector3(0.08f, 0.4f, 0.1f), _dark, false);

        // controls: the display, a coin slot and a light that's on while it runs
        Prim(PrimitiveType.Quad, "Screen", m, new Vector3(-0.2f, 2.15f, -1.004f), new Vector3(1.5f, 0.42f, 1f), _dark, false);
        var display = Text("Display", m, new Vector3(-0.2f, 2.15f, -1.01f), new Vector2(1.45f, 0.4f), 0.2f, _font, label);
        Prim(PrimitiveType.Cube, "Coin Slot", m, new Vector3(0.75f, 2.2f, -1.01f), new Vector3(0.18f, 0.25f, 0.03f), _concrete, false);
        var light = Prim(PrimitiveType.Sphere, "Running Light", m, new Vector3(0.75f, 1.98f, -1.02f), Vector3.one * 0.1f,
                         Mat("Glow Green", unlit, new Color(0.3f, 1f, 0.4f)), false);
        light.SetActive(false);

        // bubbles (washer) or fluff blowing out of the vent on top (dryer)
        ParticleSystem fx;
        if (dryer)
        {
            Prim(PrimitiveType.Cylinder, "Vent", m, new Vector3(0.6f, 2.5f, 0.5f), new Vector3(0.3f, 0.1f, 0.3f), _metal, false);
            fx = Particles("Lint", m, new Vector3(0.6f, 2.6f, 0.5f), new Color(1f, 0.88f, 0.3f), new Color(1f, 0.95f, 0.7f),
                           0.08f, 0.18f, 1f, 2.2f, 1f, 2f, -0.05f, 20f);
            fx.transform.localRotation = Quaternion.Euler(-90, 0, 0);
        }
        else
            fx = Particles("Suds", m, new Vector3(0, 1.1f, -0.3f), Color.white, new Color(0.8f, 0.92f, 1f),
                           0.1f, 0.25f, 0.2f, 0.6f, 1f, 2f, -0.03f, 180f);
        var fxMain = fx.main;
        fxMain.loop = true;
        fxMain.playOnAwake = false;
        var em = fx.emission;
        em.rateOverTime = dryer ? 10f : 18f;

        var zone = Point("Door Zone", m, new Vector3(0, 1.1f, -1f), 0);
        var exit = Point("Exit", m, new Vector3(0, 1.2f, -1.9f), 180f);
        var motor = Src(m, new Vector3(0, 1f, 0), 2.5f, 28f);
        motor.clip = Clip(dryer ? "DryerLoop" : "WasherLoop");
        motor.loop = true;
        motor.volume = 0.8f;
        var chime = Src(m, new Vector3(0, 2.2f, -1f), 2f, 25f);

        var w = m.gameObject.AddComponent<FluffWasher>();
        Setup(w);
        w.fluffies = _fluffies;
        w.dryer = dryer;
        w.label = label;
        w.zone = zone;
        w.zoneHalf = new Vector3(0.85f, 0.75f, 0.65f);
        w.drum = drum;
        w.holdPoint = hold;
        w.door = door;
        w.doorOpen = 100f;
        w.exitPoint = exit;
        w.cycleSeconds = dryer ? 10f : 9f;
        w.tickSeconds = dryer ? 0.4f : 0.5f;
        w.damagePerTick = dryer ? 7f : 6f;
        w.motor = motor;
        w.chime = chime;
        w.dingClip = Clip("Ding");
        w.water = fill.GetComponent<MeshRenderer>();
        w.suds = fx;
        w.runLight = light;
        w.display = display;
        w.inLines = dryer ? DryerInLines : WasherInLines;
        w.outLines = dryer ? DryerOutLines : WasherOutLines;
        Sync(w);
    }
}
#endif
