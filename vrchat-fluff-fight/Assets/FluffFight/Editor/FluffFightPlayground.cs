#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

/// <summary>
/// The playground around the boxing ring (part of Fluff Fight > Build World):
///
///   Stairs of Doom      west     a 15 m tower with 49 steps down into a spike pit
///   Skyscraper          east     60 m tall, a diving plank on the roof, spikes at the bottom
///   Giant Blender       south-west
///   Industrial Shredder east of the ring
///   Armory              by the ring: two pistols and two rocket launchers
///   Catapult            south-east
///   Cannon              south, aimable
///   Rope Spinner        far south-east: ties Fluffy to a rope, whirls it round and lets go
///
/// Tall places have elevator buttons (whatever you're holding comes with you) and every
/// station has a Summon Fluffy button. Returns the pickups so Reset can put them back.
/// </summary>
public static partial class FluffFightBuilder
{
    static Material _concrete, _glassBand, _metal, _wood, _dark, _red, _white, _yellow, _green, _blue, _olive, _orange, _btnMat;
    static Material _font, _popFont, _puff;
    static FluffyTarget[] _fluffies;
    static Mesh _spike;

    static List<GameObject> BuildPlayground(Transform root, FluffyTarget[] fluffies, Material font, Material popFont, Material puff, int pickupLayer)
    {
        Shader toon = Shader.Find("FluffFight/Toon");
        _concrete = Mat("Concrete", toon, new Color(0.62f, 0.62f, 0.66f));
        _glassBand = Mat("Windows", toon, new Color(0.25f, 0.42f, 0.62f));
        _metal = Mat("Metal", toon, new Color(0.7f, 0.72f, 0.76f));
        _wood = Mat("Wood", toon, new Color(0.55f, 0.36f, 0.2f));
        _dark = Mat("Dark", toon, new Color(0.07f, 0.06f, 0.07f));
        _red = Mat("Red", toon, new Color(0.88f, 0.16f, 0.14f));
        _white = Mat("White", toon, new Color(0.97f, 0.97f, 0.97f));
        _yellow = Mat("Hazard", toon, new Color(1f, 0.8f, 0.1f));
        _green = Mat("Button", toon, new Color(0.15f, 0.65f, 0.3f));
        _blue = Mat("Blue", toon, new Color(0.16f, 0.32f, 0.9f));
        _olive = Mat("Olive", toon, new Color(0.35f, 0.4f, 0.2f));
        _orange = Mat("Orange", toon, new Color(1f, 0.55f, 0.1f));
        _btnMat = Mat("Button Purple", toon, new Color(0.5f, 0.25f, 0.85f));
        _font = font;
        _popFont = popFont;
        _puff = puff;
        _fluffies = fluffies;
        _spike = SaveMesh(ConeMesh(), "Spike");

        var pg = new GameObject("Playground").transform;
        pg.SetParent(root, false);
        var pickups = new List<GameObject>();

        Try("Stairs of Doom", () => BuildStairs(pg));
        Try("Skyscraper", () => BuildSkyscraper(pg));
        Try("Giant Blender", () => BuildBlender(pg));
        Try("Industrial Shredder", () => BuildShredder(pg));
        Try("Armory", () => pickups.AddRange(BuildArmory(pg, pickupLayer)));
        Try("Catapult", () => BuildCatapult(pg));
        Try("Cannon", () => BuildCannon(pg));
        Try("Rope Spinner", () => BuildSpinner(pg));
        Try("The Other Side", () => BuildOtherSide(pg));
        Try("Bottomless Pit", () => BuildPit(pg));
        Try("Black Hole", () => BuildBlackHole(pg));
        Try("Laundromat", () => BuildLaundromat(pg));
        Try("Casino", () => BuildCasino(pg));
        Try("Stop and Go", () => BuildStopGo(pg));
        Try("Trial Room", () => BuildTrapRoom(pg));
        Try("Skee-Fluff", () => BuildSkee(pg));
        return pickups;
    }

    // ------------------------------------------------------------------ stations

    static void BuildStairs(Transform pg)
    {
        var st = Group("Stairs of Doom", pg, new Vector3(-30, 0, 0), 0);
        const float top = 15f, rise = 0.3f, run = 0.6f;
        Prim(PrimitiveType.Cube, "Tower", st, new Vector3(0, top / 2, 26), new Vector3(8, top, 8), _concrete, true);
        for (int i = 0; ; i++)
        {
            float h = top - (i + 1) * rise;
            if (h < 0.05f) break;
            Prim(PrimitiveType.Cube, "Step " + (i + 1), st, new Vector3(0, h / 2, 22 - i * run - run / 2), new Vector3(4, h, run),
                 i % 2 == 0 ? _concrete : _white, true);
        }
        // the pit at the bottom
        SpikeField(st, new Vector3(0, 0, -11), 6, 6, 1f);
        Sign(st, "STAIRS OF DOOM", new Vector3(4.5f, 0, -4), Vector3.right);

        var topSpot = Point("Top", st, new Vector3(0, top + 0.05f, 27.5f), 180);
        var bottomSpot = Point("Bottom", st, new Vector3(5, 0.05f, -5), 180);
        Teleport("Elevator up", st, new Vector3(3.5f, 1.2f, -6.5f), Vector3.right, topSpot);
        Summon(st, new Vector3(3.5f, 1.2f, -7.4f), Vector3.right, new Vector3(4.5f, 1.5f, -5));
        Teleport("Down", st, new Vector3(-1.5f, top + 1.2f, 29.6f), Vector3.back, bottomSpot);
        Summon(st, new Vector3(1.5f, top + 1.2f, 29.6f), Vector3.back, new Vector3(0, top + 1f, 24.5f));
    }

    static void BuildSkyscraper(Transform pg)
    {
        var sk = Group("Skyscraper", pg, new Vector3(40, 0, 30), 0);
        const float H = 60f;
        Prim(PrimitiveType.Cube, "Core", sk, new Vector3(0, H / 2, 0), new Vector3(13.6f, H, 13.6f), _concrete, true);
        for (float y = 2.5f; y < H - 1f; y += 4f)
            Prim(PrimitiveType.Cube, "Windows", sk, new Vector3(0, y, 0), new Vector3(14f, 1.8f, 14f), _glassBand, false);
        foreach (var (pos, size) in new[] {
                     (new Vector3(0, H + 0.5f, 6.85f), new Vector3(14, 1, 0.3f)), (new Vector3(0, H + 0.5f, -6.85f), new Vector3(14, 1, 0.3f)),
                     (new Vector3(6.85f, H + 0.5f, 0), new Vector3(0.3f, 1, 14)),
                     (new Vector3(-6.85f, H + 0.5f, 3.9f), new Vector3(0.3f, 1, 6.2f)), (new Vector3(-6.85f, H + 0.5f, -3.9f), new Vector3(0.3f, 1, 6.2f)) })
            Prim(PrimitiveType.Cube, "Parapet", sk, pos, size, _concrete, true);
        Prim(PrimitiveType.Cube, "Diving Plank", sk, new Vector3(-9f, H + 0.08f, 0), new Vector3(4.6f, 0.16f, 1.4f), _wood, true);
        Prim(PrimitiveType.Cube, "Antenna", sk, new Vector3(3, H + 4, 3), new Vector3(0.2f, 8, 0.2f), _metal, false);
        Prim(PrimitiveType.Sphere, "Antenna Light", sk, new Vector3(3, H + 8.1f, 3), Vector3.one * 0.4f, _red, false);

        // spikes where you land, and a target painted beside them
        SpikeField(sk, new Vector3(-14.5f, 0, 0), 8, 8, 1f);
        Prim(PrimitiveType.Cylinder, "Target", sk, new Vector3(-15, 0.02f, -13), new Vector3(8, 0.01f, 8), _red, false);
        Prim(PrimitiveType.Cylinder, "Target", sk, new Vector3(-15, 0.03f, -13), new Vector3(5.5f, 0.01f, 5.5f), _white, false);
        Prim(PrimitiveType.Cylinder, "Target", sk, new Vector3(-15, 0.04f, -13), new Vector3(3, 0.01f, 3), _red, false);
        Sign(sk, "SKYSCRAPER  60 m", new Vector3(-9, 0, -9), Vector3.left);

        var roof = Point("Roof", sk, new Vector3(-4, H + 0.05f, 0), -90);
        var ground = Point("Ground", sk, new Vector3(-10, 0.05f, -8), -90);
        Teleport("Elevator to the roof", sk, new Vector3(-8, 1.2f, -7.2f), Vector3.left, roof);
        Summon(sk, new Vector3(-8, 1.2f, -8.1f), Vector3.left, new Vector3(-10, 1.5f, -6));
        Teleport("Down", sk, new Vector3(-3, H + 1.2f, 4.5f), Vector3.back, ground);
        Summon(sk, new Vector3(-1, H + 1.2f, 4.5f), Vector3.back, new Vector3(-5, H + 1f, 0));
    }

    static void BuildBlender(Transform pg)
    {
        var bl = Group("Giant Blender", pg, new Vector3(-25, 0, -30), 0);
        const float baseH = 1.5f, jarH = 5f, jarR = 2.3f;
        var basePrim = Prim(PrimitiveType.Cylinder, "Base", bl, new Vector3(0, baseH / 2, 0), new Vector3(5.8f, baseH / 2, 5.8f), _dark, false);
        basePrim.AddComponent<BoxCollider>().size = new Vector3(0.75f, 2f, 0.75f);   // square floor fits inside the round jar walls
        var floor = new GameObject("Jar Floor");
        floor.transform.SetParent(bl, false);
        floor.transform.localPosition = new Vector3(0, baseH - 0.1f, 0);
        floor.AddComponent<BoxCollider>().size = new Vector3(jarR * 2, 0.2f, jarR * 2);
        Prim(PrimitiveType.Sphere, "Light Off", bl, new Vector3(0, 0.8f, -2.95f), Vector3.one * 0.35f, _concrete, false);
        var onLight = Prim(PrimitiveType.Sphere, "Light On", bl, new Vector3(0, 0.8f, -2.97f), Vector3.one * 0.38f, Mat("Glow Red", Shader.Find("FluffFight/Unlit"), new Color(1f, 0.2f, 0.15f)), false);
        onLight.SetActive(false);

        var glass = Mat("Glass", Shader.Find("FluffFight/Glass"), new Color(0.7f, 0.9f, 1f, 0.12f));
        Prim(PrimitiveType.Cylinder, "Jar", bl, new Vector3(0, baseH + jarH / 2, 0), new Vector3(jarR * 2, jarH / 2, jarR * 2), glass, false);
        var walls = new GameObject("Jar Walls").transform;
        walls.SetParent(bl, false);
        const int N = 18;
        for (int i = 0; i < N; i++)
        {
            float a = i * 360f / N;
            var w = new GameObject("Wall");
            w.transform.SetParent(walls, false);
            w.transform.localRotation = Quaternion.Euler(0, a, 0);
            w.transform.localPosition = Quaternion.Euler(0, a, 0) * new Vector3(0, baseH + jarH / 2, jarR + 0.1f);
            w.AddComponent<BoxCollider>().size = new Vector3(2 * (jarR + 0.2f) * Mathf.Tan(Mathf.PI / N) + 0.05f, jarH, 0.2f);
        }
        var rim = MeshObj("Rim", bl, SaveMesh(BandMesh(), "CrownBand"), _metal);
        rim.transform.localPosition = new Vector3(0, baseH + jarH - 0.1f, 0);
        rim.transform.localScale = new Vector3(jarR, 0.2f, jarR);

        var blades = new GameObject("Blades").transform;
        blades.SetParent(bl, false);
        blades.localPosition = new Vector3(0, baseH + 0.35f, 0);
        Prim(PrimitiveType.Cylinder, "Hub", blades, Vector3.zero, new Vector3(0.4f, 0.2f, 0.4f), _metal, false);
        for (int i = 0; i < 4; i++)
        {
            var b = Prim(PrimitiveType.Cube, "Blade", blades, Vector3.zero, new Vector3(3.6f, 0.05f, 0.35f), _metal, false);
            b.transform.localRotation = Quaternion.Euler(i % 2 == 0 ? 12 : -12, i * 45, 0);
        }

        var motor = bl.gameObject.AddComponent<AudioSource>();
        motor.clip = Clip("BlenderLoop");
        motor.loop = true;
        motor.playOnAwake = false;
        motor.spatialBlend = 1f;
        motor.minDistance = 4f;
        motor.maxDistance = 60f;
        motor.volume = 0.8f;

        var jarBottom = Point("Jar Bottom", bl, new Vector3(0, baseH, 0), 0);
        var blender = bl.gameObject.AddComponent<FluffBlender>();
        Setup(blender);
        blender.fluffies = _fluffies;
        blender.jarBottom = jarBottom;
        blender.jarRadius = jarR;
        blender.jarHeight = jarH;
        blender.blades = blades;
        blender.motor = motor;
        blender.onLight = onLight;
        Sync(blender);

        // a deck beside the rim to drop Fluffy in from
        const float deckY = baseH + jarH + 0.05f;
        Prim(PrimitiveType.Cube, "Deck", bl, new Vector3(0, deckY - 0.15f, 4.2f), new Vector3(4, 0.3f, 3.2f), _wood, true);
        foreach (var x in new[] { -1.8f, 1.8f })
            foreach (var z in new[] { 2.8f, 5.6f })
                Prim(PrimitiveType.Cube, "Leg", bl, new Vector3(x, (deckY - 0.3f) / 2, z), new Vector3(0.25f, deckY - 0.3f, 0.25f), _wood, true);
        // rails so people don't tumble into the jar (Fluffy goes over the top)
        Prim(PrimitiveType.Cube, "Rail Back", bl, new Vector3(0, deckY + 0.5f, 5.75f), new Vector3(4, 1f, 0.1f), _wood, true);
        Prim(PrimitiveType.Cube, "Rail Front", bl, new Vector3(0, deckY + 0.45f, 2.65f), new Vector3(4, 0.9f, 0.1f), _wood, true);
        Prim(PrimitiveType.Cube, "Rail Side", bl, new Vector3(-1.95f, deckY + 0.5f, 4.2f), new Vector3(0.1f, 1f, 3.2f), _wood, true);
        Prim(PrimitiveType.Cube, "Rail Side", bl, new Vector3(1.95f, deckY + 0.5f, 4.2f), new Vector3(0.1f, 1f, 3.2f), _wood, true);

        Sign(bl, "GIANT BLENDER", new Vector3(4.5f, 0, 3), new Vector3(1, 0, 1));
        var deckSpot = Point("Deck Spot", bl, new Vector3(0, deckY, 4.6f), 180);
        var groundSpot = Point("Ground Spot", bl, new Vector3(5, 0.05f, 5.5f), 180);
        var facing = new Vector3(1, 0, 1).normalized;
        Teleport("Up to the rim", bl, new Vector3(4.2f, 1.2f, 6.2f), facing, deckSpot);
        Button2("Blender ON / OFF", bl, new Vector3(5.0f, 1.2f, 5.4f), facing, _red, blender, nameof(FluffBlender.Toggle));
        Summon(bl, new Vector3(5.8f, 1.2f, 4.6f), facing, new Vector3(6, 1.5f, 7));
        Button2("Blender ON / OFF", bl, new Vector3(-1.2f, deckY + 1.1f, 5.7f), Vector3.back, _red, blender, nameof(FluffBlender.Toggle));
        Teleport("Down", bl, new Vector3(0.2f, deckY + 1.1f, 5.7f), Vector3.back, groundSpot);
        Summon(bl, new Vector3(1.6f, deckY + 1.1f, 5.7f), Vector3.back, new Vector3(0, deckY + 1f, 3.8f));
    }

    static void BuildShredder(Transform pg)
    {
        var sh = Group("Industrial Shredder", pg, new Vector3(24, 0, 2), 0);
        Shader toon = Shader.Find("FluffFight/Toon");
        var body = Mat("Machine", toon, new Color(0.85f, 0.62f, 0.1f));
        var steel = Mat("Steel", toon, new Color(0.42f, 0.44f, 0.48f));
        const float bodyH = 4f, hopperH = 2.5f;
        float top = bodyH + hopperH;

        // machine body and the open-topped hopper
        Prim(PrimitiveType.Cube, "Body", sh, new Vector3(0, bodyH / 2, 0), new Vector3(3.4f, bodyH, 3.4f), body, true);
        for (int i = 0; i < 4; i++)   // hazard bands round the base
            Prim(PrimitiveType.Cube, "Stripe", sh, new Vector3(0, 0.15f + i * 0.3f, 0), new Vector3(3.44f, 0.3f, 3.44f), i % 2 == 0 ? _dark : _yellow, false);
        Prim(PrimitiveType.Cube, "Hopper W", sh, new Vector3(-1.6f, bodyH + hopperH / 2, 0), new Vector3(0.2f, hopperH, 3.4f), steel, true);
        Prim(PrimitiveType.Cube, "Hopper E", sh, new Vector3(1.6f, bodyH + hopperH / 2, 0), new Vector3(0.2f, hopperH, 3.4f), steel, true);
        Prim(PrimitiveType.Cube, "Hopper N", sh, new Vector3(0, bodyH + hopperH / 2, 1.6f), new Vector3(3.4f, hopperH, 0.2f), steel, true);
        Prim(PrimitiveType.Cube, "Hopper S", sh, new Vector3(0, bodyH + hopperH / 2, -1.6f), new Vector3(3.4f, hopperH, 0.2f), steel, true);
        Prim(PrimitiveType.Cube, "Hopper Lip", sh, new Vector3(0, top + 0.05f, -1.6f), new Vector3(3.5f, 0.1f, 0.3f), _yellow, false);
        Prim(PrimitiveType.Cube, "Hopper Lip", sh, new Vector3(0, top + 0.05f, 1.6f), new Vector3(3.5f, 0.1f, 0.3f), _yellow, false);
        var floorGo = new GameObject("Roller Bed");                        // invisible: Fluffy rests on the roller tops
        floorGo.transform.SetParent(sh, false);
        floorGo.transform.localPosition = new Vector3(0, bodyH + 0.45f, 0);
        floorGo.AddComponent<BoxCollider>().size = new Vector3(3.0f, 0.1f, 3.0f);

        // two toothed rollers turning against each other
        var rollers = new Transform[2];
        for (int r = 0; r < 2; r++)
        {
            var pivot = new GameObject(r == 0 ? "Roller A" : "Roller B").transform;
            pivot.SetParent(sh, false);
            pivot.localPosition = new Vector3(0, bodyH + 0.12f, r == 0 ? -0.4f : 0.4f);
            pivot.localRotation = Quaternion.Euler(0, 0, 90);                 // cylinder axis along X
            Prim(PrimitiveType.Cylinder, "Drum", pivot, Vector3.zero, new Vector3(0.6f, 1.5f, 0.6f), steel, false);
            for (int ring = 0; ring < 5; ring++)
                for (int k = 0; k < 6; k++)
                {
                    float a = (k * 60f + ring * 30f + r * 15f) * Mathf.Deg2Rad;
                    var tooth = Prim(PrimitiveType.Cube, "Tooth", pivot,
                        new Vector3(Mathf.Cos(a) * 0.32f, -1.2f + ring * 0.6f, Mathf.Sin(a) * 0.32f), new Vector3(0.14f, 0.1f, 0.12f), _metal, false);
                    tooth.transform.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                }
            rollers[r] = pivot;
        }

        // the chute it comes out of
        var chute = Prim(PrimitiveType.Cube, "Chute", sh, new Vector3(2.35f, 0.75f, 0), new Vector3(1.5f, 0.1f, 1.4f), steel, true);
        chute.transform.localRotation = Quaternion.Euler(0, 0, -22);
        Prim(PrimitiveType.Cube, "Chute Mouth", sh, new Vector3(1.75f, 1.3f, 0), new Vector3(0.12f, 1.1f, 1.3f), _dark, false);
        var exit = Point("Exit", sh, new Vector3(2.4f, 1.5f, 0), 90);
        exit.localRotation = Quaternion.Euler(10, 90, 0);                    // out and a bit down

        Prim(PrimitiveType.Sphere, "Light Off", sh, new Vector3(-1.72f, 3.4f, 1.2f), Vector3.one * 0.35f, _concrete, false);
        var onLight = Prim(PrimitiveType.Sphere, "Light On", sh, new Vector3(-1.74f, 3.4f, 1.2f), Vector3.one * 0.38f,
                           Mat("Glow Red", Shader.Find("FluffFight/Unlit"), new Color(1f, 0.2f, 0.15f)), false);
        onLight.SetActive(false);

        var motor = sh.gameObject.AddComponent<AudioSource>();
        motor.clip = Clip("BlenderLoop");
        motor.loop = true;
        motor.playOnAwake = false;
        motor.spatialBlend = 1f;
        motor.minDistance = 4f;
        motor.maxDistance = 60f;

        var zone = Point("Catch Zone", sh, new Vector3(0, bodyH + 1.2f, 0), 0);
        var grind = Point("Grind Point", sh, new Vector3(0, bodyH + 0.98f, 0), 0);   // sitting on the roller teeth
        var shredder = sh.gameObject.AddComponent<FluffShredder>();
        Setup(shredder);
        shredder.fluffies = _fluffies;
        shredder.zone = zone;
        shredder.zoneHalf = new Vector3(1.45f, 1.3f, 1.45f);
        shredder.grindPoint = grind;
        shredder.exitPoint = exit;
        shredder.rollerA = rollers[0];
        shredder.rollerB = rollers[1];
        shredder.motor = motor;
        shredder.onLight = onLight;
        Sync(shredder);

        // a deck on the west side, level with the hopper's rim
        const float deckX = -3.0f;
        Prim(PrimitiveType.Cube, "Deck", sh, new Vector3(deckX, top - 0.45f, 0), new Vector3(2.4f, 0.3f, 3.4f), _wood, true);
        foreach (var x in new[] { deckX - 1.0f, deckX + 1.0f })
            foreach (var z in new[] { -1.5f, 1.5f })
                Prim(PrimitiveType.Cube, "Leg", sh, new Vector3(x, (top - 0.6f) / 2, z), new Vector3(0.25f, top - 0.6f, 0.25f), _wood, true);
        float deckY = top - 0.3f;
        Prim(PrimitiveType.Cube, "Rail Back", sh, new Vector3(deckX - 1.15f, deckY + 0.5f, 0), new Vector3(0.1f, 1f, 3.4f), _wood, true);
        Prim(PrimitiveType.Cube, "Rail Front", sh, new Vector3(deckX + 1.15f, deckY + 0.45f, 0), new Vector3(0.1f, 0.9f, 3.4f), _wood, true);   // throw Fluffy over it
        Prim(PrimitiveType.Cube, "Rail Side", sh, new Vector3(deckX, deckY + 0.5f, 1.65f), new Vector3(2.4f, 1f, 0.1f), _wood, true);
        Prim(PrimitiveType.Cube, "Rail Side", sh, new Vector3(deckX, deckY + 0.5f, -1.65f), new Vector3(2.4f, 1f, 0.1f), _wood, true);

        Sign(sh, "INDUSTRIAL SHREDDER", new Vector3(-2.2f, 0, -3.4f), Vector3.left);
        var deckSpot = Point("Deck Spot", sh, new Vector3(deckX - 0.3f, deckY + 0.05f, 0), 90);
        var groundSpot = Point("Ground Spot", sh, new Vector3(-5f, 0.05f, -3.5f), 90);
        Teleport("Up to the hopper", sh, new Vector3(-1.85f, 1.2f, -1.0f), Vector3.left, deckSpot);
        Button2("Shredder ON / OFF", sh, new Vector3(-1.85f, 1.2f, 0f), Vector3.left, _red, shredder, nameof(FluffShredder.Toggle));
        Summon(sh, new Vector3(-1.85f, 1.2f, 1.0f), Vector3.left, new Vector3(-5f, 1.5f, 0));
        Button2("Shredder ON / OFF", sh, new Vector3(deckX - 1.1f, deckY + 1.1f, -0.9f), Vector3.right, _red, shredder, nameof(FluffShredder.Toggle));
        Teleport("Down", sh, new Vector3(deckX - 1.1f, deckY + 1.1f, 0f), Vector3.right, groundSpot);
        Summon(sh, new Vector3(deckX - 1.1f, deckY + 1.1f, 0.9f), Vector3.right, new Vector3(deckX + 0.3f, deckY + 1f, 0));
    }

    static List<GameObject> BuildArmory(Transform pg, int pickupLayer)
    {
        var ar = Group("Armory", pg, new Vector3(9, 0, -3), 0);
        Prim(PrimitiveType.Cube, "Table", ar, new Vector3(0, 0.45f, 0), new Vector3(1.2f, 0.9f, 3.4f), _wood, true);
        Sign(ar, "ARMORY", new Vector3(1.8f, 0, 2.4f), Vector3.left);

        var lineMat = Mat("Tracer", Shader.Find("FluffFight/Unlit"), new Color(1f, 0.9f, 0.4f));
        var boomFx = Particles("Explosion FX", ar, Vector3.zero, new Color(1f, 0.6f, 0.1f), new Color(0.35f, 0.33f, 0.32f),
                               0.4f, 1.3f, 3f, 11f, 0.6f, 1.4f, -0.1f, 360f);
        var boomAudio = boomFx.gameObject.AddComponent<AudioSource>();
        boomAudio.playOnAwake = false;
        boomAudio.spatialBlend = 1f;
        boomAudio.minDistance = 6f;
        boomAudio.maxDistance = 150f;
        var rocketsHolder = new GameObject("Rockets").transform;
        rocketsHolder.SetParent(ar, false);
        var rocketBody = Mat("Rocket", Shader.Find("FluffFight/Toon"), new Color(0.85f, 0.85f, 0.8f));
        var flame = Mat("Flame", Shader.Find("FluffFight/Unlit"), new Color(1f, 0.6f, 0.15f));

        var list = new List<GameObject>();
        for (int i = 0; i < 2; i++)
        {
            // pistol
            var go = PickupBase("Pistol", ar, new Vector3(-0.1f, 0.97f, -1.3f + i * 0.5f), Quaternion.Euler(0, 90, 90), 0.5f, pickupLayer, "Shoot");
            Prim(PrimitiveType.Cube, "Slide", go.transform, new Vector3(0, 0.03f, 0.07f), new Vector3(0.045f, 0.05f, 0.22f), _dark, false);
            Prim(PrimitiveType.Cube, "Grip", go.transform, new Vector3(0, -0.05f, -0.01f), new Vector3(0.04f, 0.12f, 0.055f), _dark, false)
                .transform.localRotation = Quaternion.Euler(15, 0, 0);
            Prim(PrimitiveType.Cube, "Tip", go.transform, new Vector3(0, 0.03f, 0.185f), new Vector3(0.047f, 0.052f, 0.02f), _orange, false);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(0.05f, 0.18f, 0.24f); box.center = new Vector3(0, -0.01f, 0.06f);
            var muzzle = Point("Muzzle", go.transform, new Vector3(0, 0.03f, 0.21f), 0);
            GunGrip(go, new Vector3(0, -0.04f, 0));
            var gun = go.AddComponent<FluffGun>();
            Setup(gun);
            gun.targets = _fluffies;
            gun.muzzle = muzzle;
            gun.rocket = false;
            gun.cooldown = 0.2f;
            gun.tracer = Line("Tracer", go.transform, lineMat, 0.015f);
            gun.muzzleFx = Particles("Muzzle FX", muzzle, Vector3.zero, new Color(1f, 0.9f, 0.4f), new Color(1f, 0.5f, 0.1f), 0.02f, 0.06f, 1f, 4f, 0.05f, 0.15f, 0f, 25f);
            gun.sfx = GunAudio(go);
            gun.fireClip = Clip("Gunshot");
            Sync(gun);
            list.Add(go);

            // rocket launcher
            var rl = PickupBase("Rocket Launcher", ar, new Vector3(0.1f, 1.05f, 0.4f + i * 0.6f), Quaternion.Euler(0, 90, 0), 2f, pickupLayer, "Fire");
            var tube = Prim(PrimitiveType.Cylinder, "Tube", rl.transform, new Vector3(0, 0.06f, 0.2f), new Vector3(0.16f, 0.6f, 0.16f), _olive, false);
            tube.transform.localRotation = Quaternion.Euler(90, 0, 0);
            Prim(PrimitiveType.Cube, "Grip", rl.transform, new Vector3(0, -0.07f, 0.05f), new Vector3(0.05f, 0.14f, 0.06f), _dark, false);
            Prim(PrimitiveType.Cube, "Sight", rl.transform, new Vector3(-0.1f, 0.12f, 0.25f), new Vector3(0.04f, 0.06f, 0.12f), _dark, false);
            var rlBox = rl.AddComponent<BoxCollider>();
            rlBox.size = new Vector3(0.18f, 0.3f, 1.2f); rlBox.center = new Vector3(0, 0.02f, 0.2f);
            var rlMuzzle = Point("Muzzle", rl.transform, new Vector3(0, 0.06f, 0.85f), 0);
            GunGrip(rl, new Vector3(0, -0.08f, 0.05f));
            var launcher = rl.AddComponent<FluffGun>();
            Setup(launcher);
            launcher.targets = _fluffies;
            launcher.muzzle = rlMuzzle;
            launcher.rocket = true;
            launcher.cooldown = 0.8f;
            var pool = new Transform[3];
            for (int k = 0; k < pool.Length; k++)
            {
                var r = new GameObject("Rocket " + (i + 1) + "." + (k + 1)).transform;
                r.SetParent(rocketsHolder, false);
                var body = Prim(PrimitiveType.Cylinder, "Body", r, Vector3.zero, new Vector3(0.09f, 0.16f, 0.09f), rocketBody, false);
                body.transform.localRotation = Quaternion.Euler(90, 0, 0);
                var nose = MeshObj("Nose", r, _spike, _red);
                nose.transform.localPosition = new Vector3(0, 0, 0.16f);
                nose.transform.localRotation = Quaternion.Euler(90, 0, 0);
                nose.transform.localScale = new Vector3(0.045f, 0.12f, 0.045f);
                Prim(PrimitiveType.Sphere, "Flame", r, new Vector3(0, 0, -0.2f), new Vector3(0.1f, 0.1f, 0.22f), flame, false);
                r.gameObject.SetActive(false);
                pool[k] = r;
            }
            launcher.rockets = pool;
            launcher.explosionFx = boomFx;
            launcher.explosionAudio = boomAudio;
            launcher.explosionClip = Clip("Explosion");
            launcher.muzzleFx = Particles("Backblast FX", rl.transform, new Vector3(0, 0.06f, -0.45f), new Color(0.8f, 0.8f, 0.8f), new Color(1f, 0.6f, 0.2f), 0.08f, 0.25f, 1f, 3f, 0.3f, 0.8f, 0f, 30f, true);
            launcher.sfx = GunAudio(rl);
            launcher.fireClip = Clip("RocketLaunch");
            Sync(launcher);
            list.Add(rl);
        }
        return list;
    }

    static void BuildCatapult(Transform pg)
    {
        var cp = Group("Catapult", pg, new Vector3(24, 0, -18), 180);   // launches towards -Z (away from the ring)
        foreach (var x in new[] { -1.1f, 1.1f })
        {
            Prim(PrimitiveType.Cube, "Rail", cp, new Vector3(x, 0.2f, -0.5f), new Vector3(0.3f, 0.4f, 6f), _wood, true);
            Prim(PrimitiveType.Cube, "Upright", cp, new Vector3(x, 1.4f, 0.9f), new Vector3(0.3f, 2.4f, 0.3f), _wood, true);
            foreach (var z in new[] { -3f, 2f })
                Prim(PrimitiveType.Cylinder, "Wheel", cp, new Vector3(x * 1.15f, 0.45f, z), new Vector3(0.9f, 0.08f, 0.9f), _dark, false)
                    .transform.localRotation = Quaternion.Euler(0, 0, 90);
        }
        Prim(PrimitiveType.Cube, "Stop Bar", cp, new Vector3(0, 2.6f, 0.9f), new Vector3(2.5f, 0.25f, 0.25f), _wood, false);
        Prim(PrimitiveType.Cube, "Back Bar", cp, new Vector3(0, 0.4f, -3.2f), new Vector3(2.5f, 0.25f, 0.4f), _wood, true);

        var pivot = new GameObject("Arm Pivot").transform;
        pivot.SetParent(cp, false);
        pivot.localPosition = new Vector3(0, 0.9f, 0);
        Prim(PrimitiveType.Cylinder, "Axle", pivot, Vector3.zero, new Vector3(0.25f, 1.2f, 0.25f), _metal, false)
            .transform.localRotation = Quaternion.Euler(0, 0, 90);
        Prim(PrimitiveType.Cube, "Arm", pivot, new Vector3(0, 2.25f, 0), new Vector3(0.3f, 4.5f, 0.3f), _wood, false);
        Prim(PrimitiveType.Sphere, "Bucket", pivot, new Vector3(0, 4.5f, 0), new Vector3(1.5f, 0.5f, 1.5f), _wood, false);
        var hold = Point("Hold", pivot, new Vector3(0, 4.95f, 0), 0);
        pivot.localRotation = Quaternion.Euler(-65, 0, 0);
        var dir = Point("Launch Direction", cp, new Vector3(0, 3, 0), 0);
        dir.localRotation = Quaternion.Euler(-40, 0, 0);
        var load = Point("Load Zone", cp, new Vector3(0, 1.5f, -3.5f), 0);

        var l = Launcher(cp, FluffLauncher.Catapult, load, 4f, hold, pivot, dir, 27f, Clip("Catapult"), null,
                         Particles("Dust", cp, new Vector3(0, 2.6f, 0.9f), new Color(0.7f, 0.6f, 0.45f), new Color(0.5f, 0.45f, 0.4f), 0.2f, 0.5f, 0.5f, 2f, 0.6f, 1.2f, 0f, 60f));
        var side = Vector3.right;
        l.status = StatusText(cp, new Vector3(3.2f, 2.3f, -2.5f), side);
        Button2("FIRE!", cp, new Vector3(3.2f, 1.2f, -2.2f), side, _red, l, nameof(FluffLauncher.Fire));
        Summon(cp, new Vector3(3.2f, 1.2f, -3.2f), side, new Vector3(0, 2f, -4.2f));
        Sync(l);
        Sign(cp, "CATAPULT", new Vector3(3.2f, 0, -0.5f), side);
    }

    static void BuildCannon(Transform pg)
    {
        var cn = Group("Cannon", pg, new Vector3(-6, 0, -42), 180);     // launches towards -Z
        Prim(PrimitiveType.Cylinder, "Turntable", cn, new Vector3(0, 0.1f, 0), new Vector3(3.4f, 0.1f, 3.4f), _dark, false)
            .AddComponent<BoxCollider>().size = new Vector3(0.7f, 2f, 0.7f);
        var yaw = new GameObject("Yaw").transform;
        yaw.SetParent(cn, false);
        foreach (var x in new[] { -0.95f, 0.95f })
        {
            Prim(PrimitiveType.Cylinder, "Wheel", yaw, new Vector3(x, 0.9f, 0), new Vector3(1.6f, 0.1f, 1.6f), _wood, false)
                .transform.localRotation = Quaternion.Euler(0, 0, 90);
            Prim(PrimitiveType.Cube, "Cheek", yaw, new Vector3(x * 0.75f, 1.1f, 0), new Vector3(0.2f, 1f, 1.6f), _wood, false);
        }
        Prim(PrimitiveType.Cube, "Trail", yaw, new Vector3(0, 0.45f, -1.6f), new Vector3(0.6f, 0.3f, 2.4f), _wood, false);
        var pitch = new GameObject("Barrel Pitch").transform;
        pitch.SetParent(yaw, false);
        pitch.localPosition = new Vector3(0, 1.35f, 0);
        var barrel = Prim(PrimitiveType.Cylinder, "Barrel", pitch, new Vector3(0, 0, 1.2f), new Vector3(1.15f, 2f, 1.15f), _dark, false);
        barrel.transform.localRotation = Quaternion.Euler(90, 0, 0);
        Prim(PrimitiveType.Sphere, "Breech", pitch, new Vector3(0, 0, -0.8f), Vector3.one * 1.15f, _dark, false);
        var lip = MeshObj("Muzzle Ring", pitch, SaveMesh(BandMesh(), "CrownBand"), _metal);
        lip.transform.localPosition = new Vector3(0, 0, 3.15f);
        lip.transform.localRotation = Quaternion.Euler(90, 0, 0);
        lip.transform.localScale = new Vector3(0.65f, 0.15f, 0.65f);
        var hold = Point("Hold", pitch, new Vector3(0, 0, 0.8f), 0);
        var dir = Point("Launch Direction", pitch, new Vector3(0, 0, 3.4f), 0);
        var smoke = Particles("Smoke", dir, Vector3.zero, new Color(0.85f, 0.85f, 0.85f), new Color(0.5f, 0.5f, 0.5f), 0.5f, 1.4f, 2f, 9f, 1f, 2.5f, -0.05f, 25f);
        var load = Point("Load Zone", yaw, new Vector3(0, 1.2f, 0.5f), 0);

        var l = Launcher(cn, FluffLauncher.Cannon, load, 4.5f, hold, pitch, dir, 38f, Clip("Cannon"), null, smoke);
        l.yawPivot = yaw;
        l.pitch = 35f;
        Sync(l);
        var side = Vector3.right;
        l.status = StatusText(cn, new Vector3(3.6f, 2.9f, -1.5f), side);
        Button2("FIRE!", cn, new Vector3(3.6f, 1.25f, -1.5f), side, _red, l, nameof(FluffLauncher.Fire));
        Button2("Aim left", cn, new Vector3(3.6f, 1.85f, -0.6f), side, _btnMat, l, nameof(FluffLauncher.AimLeft));
        Button2("Aim right", cn, new Vector3(3.6f, 1.85f, -2.4f), side, _btnMat, l, nameof(FluffLauncher.AimRight));
        Button2("Aim up", cn, new Vector3(3.6f, 2.3f, -1.5f), side, _btnMat, l, nameof(FluffLauncher.AimUp));
        Button2("Aim down", cn, new Vector3(3.6f, 1.85f, -1.5f), side, _btnMat, l, nameof(FluffLauncher.AimDown));
        Summon(cn, new Vector3(3.6f, 1.25f, -2.7f), side, new Vector3(1.5f, 1.5f, -1.5f));
        Sync(l);
        Sign(cn, "CANNON", new Vector3(3.6f, 0, 1f), side);
    }

    static void BuildSpinner(Transform pg)
    {
        var sp = Group("Rope Spinner", pg, new Vector3(40, 0, -32), 180);   // lets go towards -Z
        Prim(PrimitiveType.Cylinder, "Danger Ring", sp, new Vector3(0, 0.02f, 0), new Vector3(12, 0.01f, 12), _yellow, false);
        Prim(PrimitiveType.Cylinder, "Danger Ring Inner", sp, new Vector3(0, 0.03f, 0), new Vector3(11, 0.01f, 11), Mat("Grass", Shader.Find("FluffFight/Toon"), new Color(0.36f, 0.62f, 0.3f)), false);
        var pole = Prim(PrimitiveType.Cylinder, "Pole", sp, new Vector3(0, 2f, 0), new Vector3(0.4f, 2f, 0.4f), _metal, false);
        pole.AddComponent<BoxCollider>().size = new Vector3(1, 2, 1);
        var hub = new GameObject("Hub").transform;
        hub.SetParent(sp, false);
        hub.localPosition = new Vector3(0, 4.1f, 0);
        Prim(PrimitiveType.Cylinder, "Cap", hub, Vector3.zero, new Vector3(1f, 0.2f, 1f), _red, false);
        Prim(PrimitiveType.Cube, "Stripe", hub, new Vector3(0.3f, 0.21f, 0), new Vector3(0.5f, 0.02f, 0.1f), _white, false);
        var anchor = Point("Rope Anchor", hub, new Vector3(0, -0.1f, 0), 0);
        var hold = Point("Hold", hub, new Vector3(5f, -2.2f, 0), 0);
        var dir = Point("Launch Direction", sp, new Vector3(0, 1, 0), 0);
        var load = Point("Load Zone", sp, new Vector3(0, 1, 0), 0);

        var whoosh = Clip("Whoosh");
        var l = Launcher(sp, FluffLauncher.Spinner, load, 6.5f, hold, hub, dir, 28f, whoosh, whoosh, null);
        var ropeMat = Mat("Rope", Shader.Find("FluffFight/Unlit"), new Color(0.75f, 0.6f, 0.35f));
        l.rope = Line("Rope", sp, ropeMat, 0.05f);
        l.ropeAnchor = anchor;
        Sync(l);
        var facing = Vector3.back;
        l.status = StatusText(sp, new Vector3(0, 2.3f, -8f), facing);
        Button2("SPIN!", sp, new Vector3(-0.6f, 1.2f, -8f), facing, _red, l, nameof(FluffLauncher.Fire));
        Summon(sp, new Vector3(0.6f, 1.2f, -8f), facing, new Vector3(0, 1.5f, -3f));
        Sync(l);
        Sign(sp, "ROPE SPINNER", new Vector3(2.5f, 0, -8f), facing);
    }

    // ------------------------------------------------------------------ pieces

    static Transform Group(string name, Transform parent, Vector3 pos, float rotY)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localRotation = Quaternion.Euler(0, rotY, 0);
        return t;
    }

    static Transform Point(string name, Transform parent, Vector3 pos, float rotY)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localRotation = Quaternion.Euler(0, rotY, 0);
        return t;
    }

    /// <summary>A rack of spikes with a trigger that impales Fluffy.</summary>
    static void SpikeField(Transform parent, Vector3 center, int nx, int nz, float spacing)
    {
        var f = new GameObject("Spikes").transform;
        f.SetParent(parent, false);
        f.localPosition = center;
        Prim(PrimitiveType.Cube, "Bed", f, new Vector3(0, 0.1f, 0), new Vector3(nx * spacing + 0.4f, 0.2f, nz * spacing + 0.4f), _dark, true);
        var rnd = new System.Random(nx * 31 + nz);
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                var s = MeshObj("Spike", f, _spike, _metal);
                s.transform.localPosition = new Vector3((i - (nx - 1) / 2f) * spacing, 0.2f, (k - (nz - 1) / 2f) * spacing);
                float h = 0.8f + (float)rnd.NextDouble() * 0.4f;
                s.transform.localScale = new Vector3(0.2f, h, 0.2f);
            }
        var trig = new GameObject("Spike Trigger");
        trig.transform.SetParent(f, false);
        trig.transform.localPosition = new Vector3(0, 0.75f, 0);
        var box = trig.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(nx * spacing, 1.1f, nz * spacing);
        var sticks = new Transform[_fluffies.Length];   // one each, so several Fluffys can be stuck at once
        for (int i = 0; i < sticks.Length; i++) sticks[i] = Point("Stick Point " + i, f, Vector3.zero, 0);
        var hz = trig.AddComponent<FluffHazard>();
        Setup(hz);
        hz.fluffies = _fluffies;
        hz.stickPoints = sticks;
        Sync(hz);
    }

    static FluffLauncher Launcher(Transform parent, int mode, Transform load, float loadRadius, Transform hold, Transform pivot,
                                  Transform dir, float speed, AudioClip fire, AudioClip extra, ParticleSystem fx)
    {
        var holder = new GameObject("Launcher");
        holder.transform.SetParent(parent, false);
        var a = holder.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.minDistance = 4f;
        a.maxDistance = 120f;
        var l = holder.AddComponent<FluffLauncher>();
        Setup(l);
        l.fluffies = _fluffies;
        l.mode = mode;
        l.loadPoint = load;
        l.loadRadius = loadRadius;
        l.holdPoint = hold;
        l.pivot = pivot;
        l.launchDir = dir;
        l.launchSpeed = speed;
        l.sfx = a;
        l.fireClip = fire;
        l.extraClip = extra;
        l.fx = fx;
        Sync(l);
        return l;
    }

    static TextMeshPro StatusText(Transform parent, Vector3 pos, Vector3 facing)
    {
        var holder = new GameObject("Status").transform;
        holder.SetParent(parent, false);
        holder.localPosition = pos;
        holder.localRotation = Quaternion.LookRotation(-facing);
        Prim(PrimitiveType.Quad, "Back", holder, new Vector3(0, 0, 0.01f), new Vector3(2.4f, 0.45f, 1), _dark, false);
        var t = Text("Text", holder, Vector3.zero, new Vector2(2.3f, 0.4f), 0.3f, _font, "");
        return t;
    }

    static void Sign(Transform parent, string text, Vector3 groundPos, Vector3 facing)
    {
        var holder = new GameObject("Sign " + text).transform;
        holder.SetParent(parent, false);
        holder.localPosition = groundPos;
        holder.localRotation = Quaternion.LookRotation(-new Vector3(facing.x, 0, facing.z).normalized);
        Prim(PrimitiveType.Cube, "Post", holder, new Vector3(0, 1.4f, 0.05f), new Vector3(0.15f, 2.8f, 0.15f), _wood, false);
        Prim(PrimitiveType.Quad, "Board", holder, new Vector3(0, 3.1f, 0), new Vector3(3.2f, 0.8f, 1), _yellow, false);
        Prim(PrimitiveType.Quad, "Board Back", holder, new Vector3(0, 3.1f, 0.01f), new Vector3(3.3f, 0.9f, 1), _dark, false)
            .transform.localRotation = Quaternion.Euler(0, 180, 0);
        var t = Text("Text", holder, new Vector3(0, 3.1f, -0.01f), new Vector2(3f, 0.7f), 0.6f, _font, "<b>" + text + "</b>");
        t.color = new Color(0.1f, 0.08f, 0.1f);
    }

    /// <summary>A button facing <paramref name="facing"/> (where the person pressing it stands), sending an event.</summary>
    static GameObject Button2(string label, Transform parent, Vector3 pos, Vector3 facing, Material mat, UdonSharpBehaviour target, string evt)
    {
        var go = Button(label, parent, pos, new Vector3(0.75f, 0.32f, 0.12f), mat, _font, target, evt);
        go.transform.localRotation = Quaternion.LookRotation(-new Vector3(facing.x, 0, facing.z).normalized);
        return go;
    }

    static void Teleport(string label, Transform parent, Vector3 pos, Vector3 facing, Transform dest)
    {
        var go = PlainButton(label, parent, pos, facing, _blue);
        var t = go.AddComponent<FluffTeleport>();
        Setup(t);
        t.destination = dest;
        Sync(t);
        var u = Backing(t);
        if (u != null) { u.interactText = label; u.proximity = 3f; }
    }

    static void Summon(Transform parent, Vector3 pos, Vector3 facing, Vector3 spotPos)
    {
        var go = PlainButton("Summon Fluffy", parent, pos, facing, _yellow);
        go.GetComponentInChildren<TextMeshPro>().color = new Color(0.1f, 0.08f, 0.1f);
        var spot = Point("Summon Spot", parent, spotPos, 0);
        var s = go.AddComponent<FluffSummon>();
        Setup(s);
        s.fluffies = _fluffies;
        s.spot = spot;
        Sync(s);
        var u = Backing(s);
        if (u != null) { u.interactText = "Summon Fluffy"; u.proximity = 3f; }
    }

    static GameObject PlainButton(string label, Transform parent, Vector3 pos, Vector3 facing, Material mat)
    {
        var size = new Vector3(0.75f, 0.32f, 0.12f);
        var go = new GameObject("Button " + label);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.LookRotation(-new Vector3(facing.x, 0, facing.z).normalized);
        go.AddComponent<BoxCollider>().size = size;
        Prim(PrimitiveType.Cube, "Visual", go.transform, Vector3.zero, size, mat, false);
        var t = Text("Label", go.transform, new Vector3(0, 0, -size.z / 2 - 0.002f), new Vector2(size.x * 0.95f, size.y * 0.9f), 0.45f, _font, label);
        t.color = Color.white;
        return go;
    }

    static void GunGrip(GameObject gun, Vector3 gripPos)
    {
        // VRChat holds a Gun pickup so ExactGun's +X points where you aim and its +Z points up.
        // Our guns are modelled with the barrel along +Z and up along +Y, so: X -> barrel, Z -> up (Y ends up along +X).
        var grip = Point("Grip", gun.transform, gripPos, 0);
        grip.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.right);
        var p = gun.GetComponent<VRCPickup>();
        p.orientation = VRC_Pickup.PickupOrientation.Gun;
        p.ExactGun = grip;
        p.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
    }

    static AudioSource GunAudio(GameObject go)
    {
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.minDistance = 3f;
        a.maxDistance = 80f;
        return a;
    }

    static LineRenderer Line(string name, Transform parent, Material mat, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<LineRenderer>();
        l.sharedMaterial = mat;
        l.useWorldSpace = true;
        l.positionCount = 2;
        l.startWidth = l.endWidth = width;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.enabled = false;
        return l;
    }

    static ParticleSystem Particles(string name, Transform parent, Vector3 pos, Color a, Color b, float sizeMin, float sizeMax,
                                    float speedMin, float speedMax, float lifeMin, float lifeMax, float gravity, float coneAngle, bool backwards = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        if (backwards) go.transform.localRotation = Quaternion.Euler(0, 180, 0);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var shape = ps.shape;
        if (coneAngle >= 180f) shape.shapeType = ParticleSystemShapeType.Sphere;
        else { shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = coneAngle; }
        shape.radius = 0.1f;
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.dampen = 0.1f;
        limit.limit = 1f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = _puff;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        return ps;
    }
}
#endif
