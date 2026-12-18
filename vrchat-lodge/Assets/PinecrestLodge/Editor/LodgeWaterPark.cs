#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VRC.SDK3.Components;

/// <summary>
/// Timber Falls indoor water park (about 50,000 sq ft, kept at 84°F) and the seasonal Otter
/// Lagoon outside, laid out as on the resort map:
///
///   north-west: Beaver Tail Bay wave pool        north-centre: slide tower and Cedar Deck Bar (16)
///   west: Lazy Loon River round an island with   north-east: Bobcat Blaster bowl and splash landing
///         Hooting Hollow and the hot springs     east: Driftwood Shack (10), door out to Otter Lagoon
///   centre: Fort Timberline and its bucket       south-east: Slalom Racer / Ridge Canyon Rapids landing
///   south: the activity pool (Lily Pad Pass, Splash Hoops Cove) and Cub Creek kiddie pool
///
/// The floor is one grid with every pool sunk into it, so pools have real depth and
/// gentle zero-depth entries, and LodgeSwim can tell how deep you are from the same grid.
/// </summary>
public static partial class LodgeWorldBuilder
{
    // the deck grid (covers the hall and the lagoon outside)
    public const float DeckX0 = -44f, DeckX1 = 74f, DeckZ0 = 25f, DeckZ1 = 82f, Cell = 0.5f;
    // the water park hall
    const float HX0 = -42f, HX1 = 45f, HZ0 = 25f, HZ1 = 80f, HallH = 20f;
    const float WaterY = -0.12f;

    class Pool
    {
        public string name;
        public int shape;            // 0 rounded rectangle, 1 circle, 2 ring (lazy river: a channel round a rounded rectangle)
        public float x0, z0, x1, z1, r, width, depth, slope = 1.2f;
        public float beachZ = float.NaN, beachX = float.NaN, beachSlope = 0.12f;
        public int water;            // 0 still, 1 river, 2 waves
        public Color tile;
    }

    static readonly List<Pool> pools = new List<Pool>();

    static Pool AddPool(string name, int shape, float x0, float z0, float x1, float z1, float r, float depth, int water = 0)
    {
        var p = new Pool { name = name, shape = shape, x0 = x0, z0 = z0, x1 = x1, z1 = z1, r = r, depth = depth, water = water, tile = cPoolTile };
        pools.Add(p);
        return p;
    }

    static float RoundRectSdf(float x, float z, float x0, float z0, float x1, float z1, float r)
    {
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f, hx = (x1 - x0) * 0.5f - r, hz = (z1 - z0) * 0.5f - r;
        float qx = Mathf.Abs(x - cx) - hx, qz = Mathf.Abs(z - cz) - hz;
        float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qz, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0);
        return outside - r;
    }

    static float PoolDepth(Pool p, float x, float z)
    {
        float din;
        if (p.shape == 1) din = p.r - new Vector2(x - p.x0, z - p.z0).magnitude;
        else if (p.shape == 2) din = p.width * 0.5f - Mathf.Abs(RoundRectSdf(x, z, p.x0, p.z0, p.x1, p.z1, p.r));
        else din = -RoundRectSdf(x, z, p.x0, p.z0, p.x1, p.z1, p.r);
        if (din <= 0f) return 0f;
        float d = Mathf.Min(p.depth, din * p.slope);
        if (!float.IsNaN(p.beachZ)) d = Mathf.Min(d, (z - p.beachZ) * p.beachSlope);
        if (!float.IsNaN(p.beachX)) d = Mathf.Min(d, (x - p.beachX) * p.beachSlope);
        return Mathf.Max(0f, d);
    }

    static bool InHall(float x, float z) => x > HX0 && x < HX1 && z > HZ0 && z < HZ1;

    // ------------------------------------------------------------------ the water park

    static void BuildWaterPark()
    {
        pools.Clear();
        var river = AddPool("Lazy Loon River", 2, -39f, 29f, -21f, 58f, 5f, 0.9f, 1);
        river.width = 3.4f; river.slope = 1.5f;
        var hollow = AddPool("Hooting Hollow", 0, -36f, 33f, -25f, 43f, 2f, 0.5f);
        hollow.beachZ = 33f; hollow.beachSlope = 0.15f; hollow.tile = Hex("f2d98a");
        var hotN = AddPool("North Hot Springs", 1, -31f, 51.5f, 0, 0, 2.3f, 0.8f); hotN.slope = 2f; hotN.tile = Hex("9fd8d0");
        var hotS = AddPool("South Hot Springs", 1, -25.6f, 50f, 0, 0, 2.6f, 0.7f); hotS.slope = 2f; hotS.tile = Hex("9fd8d0");
        var wave = AddPool("Beaver Tail Bay", 0, -17f, 57f, 0f, 77f, 2f, 1.4f, 2);
        wave.beachZ = 57.5f; wave.beachSlope = 0.11f; wave.tile = Hex("7cc8e6");
        var activity = AddPool("Activity pool", 0, -15f, 28f, 5f, 37.5f, 2.5f, 1.0f);
        var cub = AddPool("Cub Creek", 0, -15.5f, 40.5f, -9.5f, 47.5f, 2f, 0.3f); cub.slope = 0.4f; cub.tile = Hex("f2d98a");
        var landA = AddPool("Splash landing", 0, 13f, 55f, 40f, 68f, 3f, 1.1f);
        var landB = AddPool("Racer landing", 0, 18f, 26.5f, 36f, 37f, 3f, 1.1f);
        var lagoon = AddPool("Otter Lagoon", 0, 52f, 52f, 70f, 72f, 4f, 1.2f);
        lagoon.beachX = 52.5f; lagoon.beachSlope = 0.2f; lagoon.tile = Hex("8fd3ea");

        BuildDeckGrid();
        BuildHall();
        BuildRiverTubes();
        BuildFort();
        BuildActivityPool();
        BuildHootingHollow();
        BuildWaterParkVenues();
        BuildLagoon();
        BuildWaterParkSigns();
    }

    static void BuildDeckGrid()
    {
        int W = Mathf.RoundToInt((DeckX1 - DeckX0) / Cell), H = Mathf.RoundToInt((DeckZ1 - DeckZ0) / Cell);
        var depth = new byte[W * H];
        var owner = new int[W * H];
        for (int k = 0; k < H; k++)
            for (int i = 0; i < W; i++)
            {
                float x = DeckX0 + (i + 0.5f) * Cell, z = DeckZ0 + (k + 0.5f) * Cell;
                float best = 0f; int who = -1;
                for (int p = 0; p < pools.Count; p++)
                {
                    float d = PoolDepth(pools[p], x, z);
                    if (d > best) { best = d; who = p; }
                }
                int q = Mathf.Clamp(Mathf.RoundToInt(best / 0.05f), 0, 255);
                depth[k * W + i] = (byte)q;
                owner[k * W + i] = q > 0 ? who : -1;
            }

        // ground colour per cell
        System.Func<int, int, Color> colorAt = (i, k) =>
        {
            float x = DeckX0 + (i + 0.5f) * Cell, z = DeckZ0 + (k + 0.5f) * Cell;
            int o = owner[k * W + i];
            if (o >= 0) return pools[o].tile * Mathf.Lerp(1f, 0.78f, depth[k * W + i] / 30f);
            if (InHall(x, z)) return ((i / 4 + k / 4) % 2 == 0) ? cDeck : cDeck * 0.96f;
            if (x > 47f && x < 74f && z > 44f && z < 78f) return cConcrete;
            if (x >= HX1 && x <= 47.5f && z > 44f && z < 48f) return cConcrete;
            return cGrass;
        };

        // tops: merge runs of equal height and colour along X
        for (int k = 0; k < H; k++)
        {
            int i = 0;
            while (i < W)
            {
                int d0 = depth[k * W + i];
                Color c0 = colorAt(i, k);
                int j = i + 1;
                while (j < W && depth[k * W + j] == d0 && colorAt(j, k) == c0) j++;
                float y = -d0 * 0.05f;
                S.Floor(DeckX0 + i * Cell, DeckZ0 + k * Cell, DeckX0 + j * Cell, DeckZ0 + (k + 1) * Cell, y, c0);
                i = j;
            }
        }
        // pool walls between cells of different depth
        for (int k = 0; k < H; k++)
            for (int i = 0; i < W; i++)
            {
                float yA = -depth[k * W + i] * 0.05f;
                float x = DeckX0 + (i + 1) * Cell, z = DeckZ0 + k * Cell;
                if (i + 1 < W)
                {
                    float yB = -depth[k * W + i + 1] * 0.05f;
                    if (Mathf.Abs(yA - yB) > 0.001f)
                        S.Quad(new Vector3(x, Mathf.Min(yA, yB), z), new Vector3(x, Mathf.Max(yA, yB), z), new Vector3(x, Mathf.Max(yA, yB), z + Cell),
                               new Vector3(x, Mathf.Min(yA, yB), z + Cell), cPoolTile * 0.9f, yA < yB ? Vector3.left : Vector3.right);
                }
                if (k + 1 < H)
                {
                    float yB = -depth[(k + 1) * W + i] * 0.05f;
                    float xx = DeckX0 + i * Cell, zz = DeckZ0 + (k + 1) * Cell;
                    if (Mathf.Abs(yA - yB) > 0.001f)
                        S.Quad(new Vector3(xx, Mathf.Min(yA, yB), zz), new Vector3(xx, Mathf.Max(yA, yB), zz), new Vector3(xx + Cell, Mathf.Max(yA, yB), zz),
                               new Vector3(xx + Cell, Mathf.Min(yA, yB), zz), cPoolTile * 0.9f, yA < yB ? Vector3.back : Vector3.forward);
                }
            }

        // water surfaces, one mesh per kind of water
        var still = new LodgeMesh(); var flow = new LodgeMesh(); var waves = new LodgeMesh();
        for (int k = 0; k < H; k++)
        {
            int i = 0;
            while (i < W)
            {
                int o = owner[k * W + i];
                if (o < 0) { i++; continue; }
                int kind = pools[o].water;
                int j = i + 1;
                // the wave pool stays in single cells so the swells can bend it
                if (kind != 2) while (j < W && owner[k * W + j] >= 0 && pools[owner[k * W + j]].water == kind) j++;
                var m = kind == 0 ? still : kind == 1 ? flow : waves;
                m.Floor(DeckX0 + i * Cell, DeckZ0 + k * Cell, DeckX0 + j * Cell, DeckZ0 + (k + 1) * Cell, WaterY, Color.white);
                i = j;
            }
        }
        var wgrp = Group("Water");
        EmitWater("Water", still, mWater, wgrp);
        EmitWater("Lazy river water", flow, mRiver, wgrp);
        EmitWater("Wave pool water", waves, mWave, wgrp);

        // wading: the same grid drives LodgeSwim
        var swimGo = new GameObject("Swimming");
        swimGo.transform.SetParent(wgrp, false);
        var swim = Behaviour<LodgeSwim>(swimGo);
        swim.depth = depth;
        swim.width = W;
        swim.height = H;
        swim.originX = DeckX0;
        swim.originZ = DeckZ0;
        swim.cell = Cell;
        swim.surfaceY = WaterY;
    }

    static void BuildHall()
    {
        // walls: the south wall is shared with the lodge; door to Splash Services, windows from the Level 3 corridor
        S.Wall(HX0, HZ0, 1.5f, HZ0, 0f, HallH, cWallWarm);
        S.Wall(6f, HZ0, HX1, HZ0, 0f, HallH, cWallWarm);
        S.Wall(1.5f, HZ0, 6f, HZ0, 3f, HallH, cWallWarm);
        D.Box(new Vector3(1.3f, 0, HZ0 - 0.2f), new Vector3(6.2f, 3.2f, HZ0 + 0.2f), cWoodDark);
        Sign(new Vector3(3.75f, 3.8f, HZ0 + 0.2f), Vector3.forward, 4.6f, 0.8f, "Back to the lodge", "Splash Services \u00b7 elevator \u00b7 Level 1 hallway", cWoodDark, Hex("f3d9a6"));
        Sign(new Vector3(3.75f, 3.8f, HZ0 - 0.25f), Vector3.back, 4.6f, 0.9f, "Timber Falls Water Park", "Make a splash with your crew!", Hex("1f6fb8"), Color.white);
        S.Wall(HX0, HZ0, HX0, HZ1, 0f, HallH, cWallWarm);
        S.Wall(HX0, HZ1, HX1, HZ1, 0f, HallH, cWallWarm);
        S.Wall(HX1, HZ0, HX1, 44f, 0f, HallH, cWallWarm);
        S.Wall(HX1, 48f, HX1, HZ1, 0f, HallH, cWallWarm);
        S.Wall(HX1, 44f, HX1, 48f, 3.2f, HallH, cWallWarm);
        D.Box(new Vector3(HX1 - 0.2f, 0, 43.8f), new Vector3(HX1 + 0.2f, 3.4f, 48.2f), cWoodDark);
        Sign(new Vector3(HX1 - 0.25f, 4f, 46f), Vector3.left, 4f, 0.9f, "Otter Lagoon \u2192", "Seasonal outdoor pool \u00b7 open Memorial Day to Labor Day", Hex("2f8f45"), Color.white);
        // windows from Level 3 over the water park (with a rail)
        for (int i = 0; i < 2; i++)
        {
            float x0 = -26f + i * 11f, x1 = x0 + 9f;
            G.Box(new Vector3(x0, L3 + 1.1f, HZ0 - 0.13f), new Vector3(x1, L3 + 3.2f, HZ0 - 0.1f), cGlass);
        }
        // tall windows up the north wall and clerestory light
        for (float x = HX0 + 4f; x < HX1 - 3f; x += 6f)
        {
            G.Box(new Vector3(x - 1.4f, 4f, HZ1 - 0.13f), new Vector3(x + 1.4f, 16f, HZ1 - 0.1f), Hex("dff1fb"));
            D.Box(new Vector3(x - 0.06f, 4f, HZ1 - 0.16f), new Vector3(x + 0.06f, 16f, HZ1 - 0.12f), cWoodDark);
        }
        for (float z = HZ0 + 5f; z < HZ1 - 3f; z += 7f)
        {
            G.Box(new Vector3(HX0 + 0.1f, 9f, z - 2f), new Vector3(HX0 + 0.13f, 17f, z + 2f), Hex("dff1fb"));
            G.Box(new Vector3(HX1 - 0.13f, 9f, z - 2f), new Vector3(HX1 - 0.1f, 17f, z + 2f), Hex("dff1fb"));
        }
        // roof: a big timber gable, ridge running east-west, with exposed trusses
        S.Gable(HX0 - 0.5f, HZ0 - 0.5f, HX1 + 0.5f, HZ1 + 0.5f, HallH, 8f, cRoofGreen, cWallWarm);
        float zm = (HZ0 + HZ1) * 0.5f;
        for (float x = HX0 + 3f; x < HX1; x += 6f)
        {
            D.Beam(new Vector3(x, HallH - 0.3f, HZ0), new Vector3(x, HallH - 0.3f, HZ1), 0.45f, cTimber);
            D.Beam(new Vector3(x, HallH - 0.3f, zm), new Vector3(x, HallH + 7.6f, zm), 0.35f, cTimber);
            D.Beam(new Vector3(x, HallH - 0.3f, HZ0 + 6f), new Vector3(x, HallH + 7f, zm - 2f), 0.3f, cTimber);
            D.Beam(new Vector3(x, HallH - 0.3f, HZ1 - 6f), new Vector3(x, HallH + 7f, zm + 2f), 0.3f, cTimber);
            // duct runs, as in a real water park hall
        }
        D.Beam(new Vector3(HX0, HallH - 1.6f, HZ0 + 9f), new Vector3(HX1, HallH - 1.6f, HZ0 + 9f), 1.1f, Hex("efe6d2"));
        D.Beam(new Vector3(HX0, HallH - 1.6f, HZ1 - 9f), new Vector3(HX1, HallH - 1.6f, HZ1 - 9f), 1.1f, Hex("efe6d2"));
        // log columns and indoor pines in planters
        foreach (var p in new[] { new Vector2(-20f, 40f), new Vector2(10f, 42f), new Vector2(-6f, 70f), new Vector2(38f, 45f), new Vector2(-40f, 70f), new Vector2(40f, 75f) })
        {
            S.Cylinder(new Vector3(p.x, 0, p.y), 0.5f, HallH, cLog, 10, false);
        }
        foreach (var p in new[] { new Vector2(-40f, 28f), new Vector2(-19f, 72f), new Vector2(42f, 28f), new Vector2(11f, 30f), new Vector2(-4f, 56f), new Vector2(40f, 66f) })
        {
            S.Cylinder(new Vector3(p.x, 0, p.y), 1.2f, 0.6f, cStone, 10);
            Pine(new Vector3(p.x, 0.6f, p.y), 0.8f);
        }
        // the outside of the hall from the lawn: log trim at the corners
        foreach (var c in new[] { new Vector2(HX0, HZ0), new Vector2(HX0, HZ1), new Vector2(HX1, HZ1), new Vector2(HX1, HZ0) })
            D.Cylinder(new Vector3(c.x, 0, c.y), 0.6f, HallH, cLog, 10, false);
    }

    static void BuildRiverTubes()
    {
        // the lazy river's centre line, round the rounded rectangle, clockwise when seen from above
        var ctr = new List<Vector3>();
        float x0 = -39f, z0 = 29f, x1 = -21f, z1 = 58f, r = 5f;
        int seg = 10;
        var corners = new[] { new Vector3(x1 - r, 0, z1 - r), new Vector3(x1 - r, 0, z0 + r), new Vector3(x0 + r, 0, z0 + r), new Vector3(x0 + r, 0, z1 - r) };
        float[] start = { 90f, 0f, -90f, -180f };
        for (int c = 0; c < 4; c++)
            for (int s = 0; s <= seg; s++)
            {
                float a = (start[c] - s * 90f / seg) * Mathf.Deg2Rad;
                ctr.Add(corners[c] + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r + Vector3.up * 0.45f);
            }
        ctr.Add(ctr[0]);
        var loop = Resample(ctr, 0.5f);
        float len = 0f;
        for (int i = 1; i < loop.Length; i++) len += Vector3.Distance(loop[i - 1], loop[i]);
        Color[] tubeCols = { cYellow, cOrange, Hex("37c8ff"), cGreen, cRed, Hex("ff4fa8"), cYellow, cOrange, Hex("37c8ff"), cGreen };
        for (int i = 0; i < 10; i++)
            Ride("River tube " + (i + 1), loop, 0.6f, Color.white, null, 1f, 0.9f, new Vector3(-30f, 0.05f, 27.6f), tubeCols[i], true, len * i / 10f, false);
        // a footbridge over the east side of the river to the island; the stairs land clear of the water
        float bz = 44f, bx0 = -23.5f, bx1 = -18.5f;
        S.Box(new Vector3(bx0, 1.4f, bz - 1f), new Vector3(bx1, 1.6f, bz + 1f), cWood);
        StraightStairX(bx1, bx1 + 2.4f, bz - 1f, bz + 1f, 1.6f, 0f);
        StraightStairX(bx0, bx0 - 2.4f, bz - 1f, bz + 1f, 1.6f, 0f);
        Railing(new Vector3(bx0, 1.6f, bz - 1f), new Vector3(bx1, 1.6f, bz - 1f));
        Railing(new Vector3(bx0, 1.6f, bz + 1f), new Vector3(bx1, 1.6f, bz + 1f));
        Sign(new Vector3(-26f, 2.4f, 27f), Vector3.back, 3.6f, 1.2f, "Lazy Loon River", "Grab a tube and float the loop. Press a tube to climb in; jump to hop out.", Hex("1f6fb8"), Color.white, 0f);
    }

    /// <summary>A short straight stair climbing along X from (xBottom, 0) to (xTop, yTop).</summary>
    static void StraightStairX(float xTop, float xBottom, float z0, float z1, float yTop, float yBottom)
    {
        float rise = yTop - yBottom;
        int n = Mathf.CeilToInt(rise / 0.18f);
        float stepH = rise / n, run = (xBottom - xTop) / n;
        for (int i = 0; i < n; i++)
        {
            float a = xBottom - run * i, b = a - run;
            float top = yBottom + stepH * (i + 1);
            S.Box(new Vector3(Mathf.Min(a, b), Mathf.Max(yBottom, top - 0.4f), z0), new Vector3(Mathf.Max(a, b), top, z1), i % 2 == 0 ? cWood : cWood * 0.92f);
        }
    }

    // ------------------------------------------------------------------ Fort Timberline

    static readonly Rect FortStairs = new Rect(-6f, 47f, 2.8f, 4.6f);
    static readonly float[] FortLevels = { 2.2f, 4.4f, 6.6f };

    static void BuildFort()
    {
        venueCount++;
        // west tower (green decks, slate roof) and east tower (red decks, purple roof)
        var towers = new[] { (x0: -6f, z0: 41f, x1: 0f, z1: 47f, deck: Hex("3f9a4a"), roof: cSlate, cap: Hex("3a6ea5")),
                             (x0: 3f, z0: 44f, x1: 9f, z1: 50f, deck: cRed, roof: cPurple, cap: Hex("6f5380")) };
        foreach (var t in towers)
        {
            foreach (var y in FortLevels)
            {
                S.Box(new Vector3(t.x0, y - 0.2f, t.z0), new Vector3(t.x1, y, t.z1), cWood);
                // railings in the tower colour, with a gap toward the bridge
                D.Box(new Vector3(t.x0, y, t.z0 - 0.05f), new Vector3(t.x1, y + 1f, t.z0 + 0.05f), t.deck);
                S.Box(new Vector3(t.x0, y, t.z0 - 0.05f), new Vector3(t.x1, y + 1f, t.z0 + 0.05f), t.deck);
                if (t.x0 < 0f)
                {
                    S.Box(new Vector3(t.x0 - 0.05f, y, t.z0), new Vector3(t.x0 + 0.05f, y + 1f, t.z1), t.deck);
                    S.Box(new Vector3(t.x1 - 0.05f, y, t.z0), new Vector3(t.x1 + 0.05f, y + 1f, 44.5f - 0.0f), t.deck);
                    S.Box(new Vector3(-3.2f, y, t.z1 - 0.05f), new Vector3(t.x1, y + 1f, t.z1 + 0.05f), t.deck);
                }
                else
                {
                    S.Box(new Vector3(t.x1 - 0.05f, y, t.z0), new Vector3(t.x1 + 0.05f, y + 1f, t.z1), t.deck);
                    S.Box(new Vector3(t.x0 - 0.05f, y, 46.5f), new Vector3(t.x0 + 0.05f, y + 1f, t.z1), t.deck);
                    S.Box(new Vector3(t.x0, y, t.z1 - 0.05f), new Vector3(t.x1, y + 1f, t.z1 + 0.05f), t.deck);
                }
                // rope bridge between the towers
                S.Box(new Vector3(0f, y - 0.15f, 44.6f), new Vector3(3f, y - 0.05f, 46.4f), Hex("c9a370"));
                D.Beam(new Vector3(0f, y + 1f, 44.6f), new Vector3(3f, y + 0.85f, 44.6f), 0.05f, Hex("d9c39a"));
                D.Beam(new Vector3(0f, y + 1f, 46.4f), new Vector3(3f, y + 0.85f, 46.4f), 0.05f, Hex("d9c39a"));
                S.Box(new Vector3(0f, y, 44.55f), new Vector3(3f, y + 0.9f, 44.6f), Hex("d9c39a") * 0.9f);
                S.Box(new Vector3(0f, y, 46.4f), new Vector3(3f, y + 0.9f, 46.45f), Hex("d9c39a") * 0.9f);
            }
            foreach (var px in new[] { t.x0, t.x1 })
                foreach (var pz in new[] { t.z0, t.z1 })
                    S.Cylinder(new Vector3(px, 0, pz), 0.18f, 8.6f, cWoodDark, 8, false);
            // shingled hip roof and a cupola with a little pyramid cap
            Vector3 rc = new Vector3((t.x0 + t.x1) * 0.5f, 8.6f, (t.z0 + t.z1) * 0.5f);
            D.Pyramid(rc, t.x1 - t.x0, t.z1 - t.z0, 2.2f, t.roof, 0.7f);
            D.Box(rc + new Vector3(-0.8f, 1.6f, -0.8f), rc + new Vector3(0.8f, 2.8f, 0.8f), cWood);
            D.Pyramid(rc + Vector3.up * 2.8f, 1.6f, 1.6f, 1.8f, t.cap, 0.15f);
        }
        // the stair up the west tower, north side (three short switchbacks)
        Switchback("Fort stairs", FortStairs, 0f, 2.2f);
        Switchback("Fort stairs", FortStairs, 2.2f, 2.2f);
        Switchback("Fort stairs", FortStairs, 4.4f, 2.2f, true);
        // little water toys round the base: spray posts and water cannons
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = new Vector3(-5f + i * 2.4f, 0, 39.5f);
            D.Cylinder(p, 0.12f, 1.2f, i % 2 == 0 ? cYellow : cBlue, 8);
            D.Box(p + new Vector3(-0.2f, 1.2f, -0.2f), p + new Vector3(0.2f, 1.35f, 0.2f), cOrange);
        }

        // the giant tipping bucket on a timber frame north of the towers
        var grp = Group("Fort Timberline bucket");
        Vector3 axle = new Vector3(1.5f, 11.2f, 51.2f);
        foreach (var px in new[] { -0.4f, 3.4f })
            foreach (var pz in new[] { 49.8f, 52.6f })
                S.Cylinder(new Vector3(px, 0, pz), 0.22f, 12f, cWoodDark, 8, false);
        D.Beam(new Vector3(-0.6f, 11.9f, 49.8f), new Vector3(3.6f, 11.9f, 49.8f), 0.3f, cWoodDark);
        D.Beam(new Vector3(-0.6f, 11.9f, 52.6f), new Vector3(3.6f, 11.9f, 52.6f), 0.3f, cWoodDark);
        D.Beam(new Vector3(-0.4f, axle.y, 51.2f), new Vector3(3.4f, axle.y, 51.2f), 0.18f, cMetal);
        var pivot = new GameObject("Bucket pivot").transform;
        pivot.SetParent(grp, false);
        pivot.position = axle;
        var bm = new LodgeMesh();
        bm.Lathe(Vector3.zero + Vector3.down * 1.1f, new[] { 0.9f, 1.05f, 1.2f }, new[] { 0f, 0.8f, 1.6f }, Hex("8a5a33"), 16, false);
        bm.Lathe(Vector3.zero + Vector3.down * 1.1f, new[] { 0.85f, 1.0f, 1.15f }, new[] { 0.02f, 0.8f, 1.58f }, Hex("5f3b1f"), 16, true);
        bm.Disc(Vector3.down * 1.1f, 0.9f, Hex("5f3b1f"), 16, false);
        bm.Cylinder(Vector3.down * 0.4f, 1.11f, 0.12f, cMetal, 16, false);   // iron band
        var bucket = Part("Bucket", pivot, axle, bm, mLit);
        bucket.transform.localPosition = Vector3.zero;
        var cm = new LodgeMesh();
        // tipped forward 135 degrees, the bucket pours over its north lip at about (y 10, z 50.7)
        cm.Lathe(Vector3.zero, new[] { 1.9f, 1.4f, 0.8f }, new[] { 0f, 5.5f, 10f }, Color.white, 18, false);
        var curtain = Part("Water curtain", grp, new Vector3(1.5f, 0f, 51.2f), cm, mCurtain);
        curtain.SetActive(false);
        G.Floor(-0.4f, 49.4f, 3.4f, 53f, 0.01f, Hex("bfe9f8"));   // splash zone
        var bgo = new GameObject("Bucket timer");
        bgo.transform.SetParent(grp, false);
        var b = Behaviour<LodgeBucket>(bgo);
        b.pivot = pivot;
        b.curtain = curtain;
        b.period = 240f;
        b.countdown = Sign(new Vector3(-2.6f, 2.6f, 55.6f), Vector3.forward, 2.6f, 0.8f, "Bucket tips in 4:00", "", Hex("3b2412"), Hex("ffd23f"), 0f);
        Sign(new Vector3(9.5f, 2.2f, 40.2f), Vector3.back, 3.8f, 1.6f, "3  Fort Timberline",
             "A four-story treehouse water fort with rope bridges, water cannons, kid slides and a 1,000-gallon tipping bucket. No height minimum.", cOrange, Color.white, 0f);
    }

    static void BuildActivityPool()
    {
        // Lily Pad Pass: floating pads across the pool with a rope net overhead
        float z = 33.5f;
        for (int i = 0; i < 9; i++)
        {
            float x = -13.5f + i * 1.4f;
            float zz = z + (i % 2 == 0 ? 0.35f : -0.35f);
            S.Cylinder(new Vector3(x, WaterY - 0.06f, zz), 0.55f, 0.12f, i % 3 == 0 ? Hex("5cb85c") : Hex("78c46a"), 12);
        }
        for (float x = -14f; x <= -1.5f; x += 1.4f) D.Beam(new Vector3(x, 2.3f, 32.6f), new Vector3(x, 2.3f, 34.4f), 0.04f, Hex("d9c39a"));
        D.Beam(new Vector3(-14.5f, 2.3f, 32.6f), new Vector3(-1.4f, 2.3f, 32.6f), 0.05f, Hex("d9c39a"));
        D.Beam(new Vector3(-14.5f, 2.3f, 34.4f), new Vector3(-1.4f, 2.3f, 34.4f), 0.05f, Hex("d9c39a"));
        foreach (var x in new[] { -14.5f, -1.4f }) foreach (var zz in new[] { 32.6f, 34.4f }) D.Cylinder(new Vector3(x, -1f, zz), 0.1f, 3.3f, cYellow, 8);
        Sign(new Vector3(-16.2f, 1.6f, 32f), Vector3.left, 2.6f, 1.3f, "Lily Pad Pass", "Hold the ropes and hop across the floating pads. Max 400 lb.", Hex("2f8f45"), Color.white, 0f);
        // Splash Hoops Cove: water basketball at the east end
        var grp = Group("Splash Hoops Cove");
        S.Cylinder(new Vector3(4.2f, -1f, 30f), 0.1f, 4f, cMetal, 8, false);
        D.Box(new Vector3(4.15f, 2.6f, 29.2f), new Vector3(4.25f, 3.6f, 30.8f), cWhite);
        D.Lathe(new Vector3(3.8f, 2.9f, 30f), new[] { 0.25f, 0.25f }, new[] { 0f, 0.02f }, cOrange, 12, false);
        S.Cylinder(new Vector3(-0.5f, -1f, 30f), 0.1f, 4f, cMetal, 8, false);
        var hoopBall = Pickup("Water basketball", grp, new Vector3(2f, 0.6f, 31f), Ball(0.12f, cOrange), "Basketball", null, 0.4f, "Shoot");
        hoopBall.AddComponent<SphereCollider>().radius = 0.12f;
        Sign(new Vector3(6.4f, 1.6f, 31f), Vector3.right, 2.4f, 1.1f, "Splash Hoops Cove", "Water basketball in the activity pool. Shoot!", Hex("1f6fb8"), Color.white, 0f);
        // Cub Creek kiddie pool
        for (int i = 0; i < 4; i++) D.Cylinder(new Vector3(-14.2f + i * 1.3f, -0.3f, 44f), 0.1f, 1.0f, new[] { cYellow, cRed, cBlue, cGreen }[i], 8);
        Sign(new Vector3(-12.5f, 1.5f, 48.6f), Vector3.forward, 2.6f, 1.1f, "Cub Creek", "Kiddie pool with sprays and splashes. 52 in and under.", cYellow, Hex("3b2412"), 0f);
    }

    static void BuildHootingHollow()
    {
        // a two-metre play platform in the little-kid pool, with two small slides into it
        S.Box(new Vector3(-35.5f, -0.5f, 40f), new Vector3(-32.5f, 1.8f, 42.6f), cWood);
        D.Pyramid(new Vector3(-34f, 3.6f, 41.3f), 3f, 2.6f, 1.2f, Hex("e0a72e"), 0.3f);
        foreach (var x in new[] { -35.4f, -32.6f }) foreach (var z in new[] { 40.1f, 42.5f }) D.Cylinder(new Vector3(x, 1.8f, z), 0.08f, 1.8f, cWoodDark, 6, false);
        StraightStairX(-32.5f, -29.6f, 41.4f, 42.5f, 1.8f, -0.5f);
        Ride("Hooting Hollow slide (west)", Spline(new[] { new Vector3(-34.8f, 2.25f, 39.8f), new Vector3(-35f, 1.2f, 37.5f), new Vector3(-34f, 0.25f, 35.4f) }), 0.55f, cYellow, null, 0.6f, 4f, new Vector3(-34f, 0f, 33.6f), cBlue);
        Ride("Hooting Hollow slide (east)", Spline(new[] { new Vector3(-33.2f, 2.25f, 39.8f), new Vector3(-31.6f, 1.4f, 38f), new Vector3(-30.2f, 0.25f, 36.2f) }), 0.55f, cGreen, null, 0.6f, 4f, new Vector3(-28f, 0f, 34f), cOrange);
        Sign(new Vector3(-30.5f, 1.5f, 32.2f), Vector3.back, 2.8f, 1.2f, "Hooting Hollow", "Play pool with little slides for little explorers. 52 in and under.", cYellow, Hex("3b2412"), 0f);
        Sign(new Vector3(-28f, 1.5f, 54.6f), Vector3.forward, 3.6f, 1.2f, "Pine Springs",
             "North Hot Springs: grown-ups only (21+). South Hot Springs: open to all ages.", Hex("2f4f3a"), Color.white, 0f);
    }

    static void BuildWaterParkVenues()
    {
        // 16 Cedar Deck Bar (poolside), under the slide tower
        venueCount++;
        S.Box(new Vector3(3.5f, 0, 63f), new Vector3(10.5f, 1.1f, 64f), cWood);
        S.Box(new Vector3(3.5f, 0, 63f), new Vector3(4.3f, 1.1f, 67.5f), cWood);
        S.Box(new Vector3(9.7f, 0, 63f), new Vector3(10.5f, 1.1f, 67.5f), cWood);
        foreach (var x in new[] { 3.6f, 10.4f }) foreach (var z in new[] { 63.1f, 67.4f }) D.Cylinder(new Vector3(x, 0, z), 0.15f, 3.2f, cLog, 8, false);
        D.Gable(3f, 62.4f, 11f, 68.1f, 3.2f, 1.6f, cRoof, cTimber);
        for (int i = 0; i < 5; i++) LBox(S, new Vector3(4.5f + i * 1.3f, 0, 62.2f), Quaternion.identity, new Vector3(0, 0.38f, 0), new Vector3(0.4f, 0.76f, 0.4f), cWoodDark);
        Sign(new Vector3(7f, 3.9f, 62.3f), Vector3.back, 4.4f, 0.9f, "16  Cedar Deck Bar", "Frozen drinks, smoothies and cold ones by the pool. 21+ for alcohol.", Hex("3b2412"), Hex("f3d9a6"));
        // 10 Driftwood Shack (burgers & bites) on the east deck, with a flat roof that Ridge Canyon Rapids passes over
        venueCount++;
        S.Box(new Vector3(35.5f, 0, 46f), new Vector3(40f, 2.6f, 54f), cWood);
        S.Box(new Vector3(35.1f, 0, 47f), new Vector3(35.5f, 1.1f, 53f), cWoodDark);
        D.Box(new Vector3(34.9f, 2.6f, 45.4f), new Vector3(40.4f, 2.8f, 54.6f), cRoof);
        Sign(new Vector3(34.85f, 3.25f, 50f), Vector3.left, 4.4f, 0.8f, "10  Driftwood Shack", "Burgers, chicken tenders and snacks, right in the water park", cRed, Color.white);
        Board(new Vector3(35.45f, 1.85f, 50f), Vector3.left, 3.5f, 0.6f, "Lodge burger & fries $15 \u00b7 Tenders $13 \u00b7 Pretzel bites $7 \u00b7 Lemonade $5", Hex("5a1f14"));
        for (int i = 0; i < 4; i++) Table(new Vector3(31f, 0, 43.5f + i * 2.8f), 0.55f);
        // lounge chairs and towel stations round the deck
        var rows = new[] { new Vector3(-40f, 0, 64f), new Vector3(-40f, 0, 74f), new Vector3(15f, 0, 40f), new Vector3(15f, 0, 47f), new Vector3(19f, 0, 52f), new Vector3(-12f, 0, 52f) };
        foreach (var start in rows)
            for (int i = 0; i < 7; i++)
                Lounger(start + new Vector3(i * 0.9f, 0, 0), Vector3.back);
        foreach (var p in new[] { new Vector3(-16f, 0, 26.2f), new Vector3(12f, 0, 26.2f), new Vector3(30f, 0, 70f) })
        {
            S.Box(p + new Vector3(-0.8f, 0, -0.3f), p + new Vector3(0.8f, 1.6f, 0.3f), cWoodDark);
            for (int k = 0; k < 3; k++) D.Box(p + new Vector3(-0.7f, 0.2f + k * 0.5f, -0.35f), p + new Vector3(0.7f, 0.5f + k * 0.5f, -0.3f), k == 1 ? cOrange : cWhite);
        }
    }

    static void Lounger(Vector3 at, Vector3 facing)
    {
        var r = Quaternion.LookRotation(facing);
        LBox(S, at, r, new Vector3(0, 0.3f, 0), new Vector3(0.65f, 0.08f, 1.6f), Hex("1e3a5a"));
        LBox(D, at, r, new Vector3(0, 0.6f, 0.8f), new Vector3(0.65f, 0.08f, 0.7f), Hex("1e3a5a"), Quaternion.Euler(-50, 0, 0));
        LBox(D, at, r, new Vector3(0, 0.13f, 0), new Vector3(0.6f, 0.26f, 0.05f), cBlack);
    }

    static void LBox(LodgeMesh m, Vector3 o, Quaternion r, Vector3 center, Vector3 size, Color col, Quaternion extra) => m.Box(o + r * center, size, col, r * extra);

    static void BuildLagoon()
    {
        venueCount++;
        // fence round the lagoon deck
        float x0 = 47f, x1 = 74f, z0 = 44f, z1 = 78f;
        for (float x = x0; x <= x1; x += 2.5f) { D.Cylinder(new Vector3(x, 0, z0), 0.08f, 1.2f, cWoodDark, 6); D.Cylinder(new Vector3(x, 0, z1), 0.08f, 1.2f, cWoodDark, 6); }
        for (float z = z0; z <= z1; z += 2.5f) D.Cylinder(new Vector3(x1, 0, z), 0.08f, 1.2f, cWoodDark, 6);
        S.Box(new Vector3(x0, 0, z0 - 0.05f), new Vector3(x1, 1.1f, z0 + 0.05f), cWoodDark);
        S.Box(new Vector3(x0, 0, z1 - 0.05f), new Vector3(x1, 1.1f, z1 + 0.05f), cWoodDark);
        S.Box(new Vector3(x1 - 0.05f, 0, z0), new Vector3(x1 + 0.05f, 1.1f, z1), cWoodDark);
        S.Box(new Vector3(x0 - 0.05f, 0, 48f), new Vector3(x0 + 0.05f, 1.1f, z1), cWoodDark);
        // Otter Lagoon bar
        S.Box(new Vector3(48f, 0, 72f), new Vector3(52f, 1.1f, 73f), cWood);
        D.Gable(47.6f, 71.4f, 52.4f, 76.4f, 3f, 1.4f, cRoofGreen, cTimber);
        foreach (var x in new[] { 48f, 52f }) foreach (var z in new[] { 71.6f, 76f }) D.Cylinder(new Vector3(x, 0, z), 0.12f, 3f, cLog, 8, false);
        Sign(new Vector3(50f, 3.6f, 71.3f), Vector3.back, 3.6f, 0.8f, "Otter Lagoon Bar", "Outdoor pool bar, in season", Hex("2f4f3a"), Color.white);
        // cabanas (extra fee) along the east fence
        for (int i = 0; i < 4; i++)
        {
            Vector3 c = new Vector3(72f, 0, 50f + i * 6.5f);
            D.Floor(c.x - 1.8f, c.z - 1.8f, c.x + 1.2f, c.z + 1.8f, 0.02f, Hex("d6c8a8"));
            foreach (var dx in new[] { -1.6f, 1.0f }) foreach (var dz in new[] { -1.6f, 1.6f }) D.Cylinder(c + new Vector3(dx, 0, dz), 0.07f, 2.6f, cWhite, 6);
            D.Pyramid(c + new Vector3(-0.3f, 2.6f, 0), 2.8f, 3.4f, 1.2f, i % 2 == 0 ? Hex("f4f1ea") : Hex("2f8f45"), 0.2f);
            LBox(S, c, Quaternion.identity, new Vector3(-0.3f, 0.25f, 0), new Vector3(1.4f, 0.5f, 0.8f), Hex("1e3a5a"));
        }
        Sign(new Vector3(60.5f, 1.6f, 49f), Vector3.back, 4.2f, 1.3f, "Otter Lagoon",
             "Seasonal outdoor pool, open when the weather warms up. Private cabanas rent by the day at Splash Services.", Hex("2f8f45"), Color.white, 0f);
        for (int i = 0; i < 8; i++) Lounger(new Vector3(48.5f + (i % 2) * 0.0f, 0, 54f + i * 2.1f), Vector3.right);
        foreach (var p in new[] { new Vector2(76f, 46f), new Vector2(78f, 60f), new Vector2(76f, 74f), new Vector2(60f, 82f), new Vector2(50f, 84f) })
            Pine(new Vector3(p.x, -0.05f, p.y), 1.2f);
    }

    static void BuildWaterParkSigns()
    {
        Board(new Vector3(-6f, 2.4f, HZ0 + 0.13f), Vector3.forward, 5.4f, 3.2f,
            "<b>Timber Falls Water Park</b>  84\u00b0F every day of the year\n" +
            "<b>Wave pool</b> Beaver Tail Bay \u00b7 <b>Lazy river</b> Lazy Loon River\n" +
            "<b>Water fort</b> Fort Timberline \u00b7 <b>Little kids</b> Hooting Hollow, Cub Creek\n" +
            "<b>Activity pool</b> Lily Pad Pass, Splash Hoops Cove\n" +
            "<b>Hot springs</b> North (21+) and South (all ages)\n" +
            "<b>Slides</b> Birch Falls, Timber Twist, Bobcat Blaster, Slalom Racer, Ridge Canyon Rapids, Lookout Towers\n" +
            "<b>Outdoors</b> Otter Lagoon (seasonal)\n\n" +
            "Life jackets strongly recommended under 48 in. No inflatables. Towels stay in the water park.", Hex("1f4f7a"));
        Board(new Vector3(-11.5f, 1.2f, HZ0 + 0.13f), Vector3.forward, 2.6f, 0.7f,
            "<size=70%>Water: <b>Clear Water 2</b> shader by Silent (gitlab.com/s-ilent/clear-water), GPL-2.0+ / CC BY-SA 4.0. " +
            "Water textures \u00a9 UnionBytes, Achim Menzel (MIT).</size>", Hex("27323a"));
    }

    // ------------------------------------------------------------------ slides

    static readonly Rect TowerStairs = new Rect(6f, 73.4f, 2.8f, 4.6f);

    static void BuildSlides()
    {
        // the slide tower: four switchbacks to 14 m, with a platform at each level on the south side
        float[] levels = { 3.5f, 7f, 10.5f, 14f };
        for (int i = 0; i < 4; i++) Switchback("Slide tower", TowerStairs, i * 3.5f, 3.5f, i == 3);
        foreach (var y in levels)
        {
            S.Box(new Vector3(3f, y - 0.25f, 69.6f), new Vector3(12.5f, y, TowerStairs.yMin), cWood);
            Railing(new Vector3(3f, y, 69.6f), new Vector3(12.5f, y, 69.6f));
            Railing(new Vector3(3f, y, 69.6f), new Vector3(3f, y, TowerStairs.yMin));
        }
        foreach (var px in new[] { 3f, 12.5f, 6f, 8.8f })
            foreach (var pz in new[] { 69.6f, 78f })
                S.Cylinder(new Vector3(px, 0, pz), 0.25f, 15.2f, cWhite, 8, false);
        D.Pyramid(new Vector3(7.7f, 16.8f, 73.8f), 9.5f, 8.4f, 2.4f, cRoofGreen, 0.4f);
        foreach (var px in new[] { 3f, 12.5f }) foreach (var pz in new[] { 69.6f, 78f }) D.Cylinder(new Vector3(px, 14f, pz), 0.12f, 2.8f, cWoodDark, 6, false);

        Color teal = Hex("37a9c8"), navy = Hex("1d4fa0"), lightBlue = Hex("8fd0ea");

        // Birch Falls: tandem tubes, a four-story drop into the splash landing
        // (every slide route here was checked for clearance against the others, the bowl, the bars and the walls)
        var birch = Spline(new[] { new Vector3(12.8f, 14.4f, 70.2f), new Vector3(18f, 14f, 69.6f), new Vector3(24f, 13.2f, 69.6f),
                                   new Vector3(27.5f, 9f, 67.5f), new Vector3(28.5f, 4f, 63.5f), new Vector3(28f, 1.2f, 60.5f), new Vector3(27f, 0.25f, 58.5f) });
        Ride("Birch Falls", birch, 1.25f, cGreen, cYellow, 1f, 9f, new Vector3(27f, 0.05f, 54.2f), cYellow);
        SlideSign(new Vector3(12.4f, 15.3f, 70.8f), "Birch Falls", "Two-person tubes drop four stories. 42 in minimum, 250 lb max.");

        // Timber Twist: three tube slides side by side, each spiralling twice round its own column.
        // Their feeds leave the 10.5 m platform in separate lanes so they never touch.
        Vector2[] twist = { new Vector2(16.8f, 75.6f), new Vector2(22.4f, 75.6f), new Vector2(28f, 75.6f) };
        const float twTop = 8.6f, twBottom = 2.2f;
        var leads = new[]
        {
            new[] { new Vector3(12.8f, 10.9f, 73.2f), new Vector3(14.6f, 9.6f, 73.5f), new Vector3(16.8f, twTop, 73.6f) },
            new[] { new Vector3(12.8f, 10.9f, 71.6f), new Vector3(17f, 10.2f, 71.5f), new Vector3(20.4f, 9.1f, 73.3f), new Vector3(22.4f, twTop, 73.6f) },
            new[] { new Vector3(12.8f, 10.9f, 70f), new Vector3(20f, 10.3f, 70f), new Vector3(26f, 9.1f, 73.3f), new Vector3(28f, twTop, 73.6f) },
        };
        for (int k = 0; k < 3; k++)
        {
            var helix = Helix(twist[k].x, twist[k].y, 2f, twTop, twBottom, 2f, 270f, false);
            var end = helix[helix.Length - 1];
            var outRun = Spline(new[] { end, new Vector3(end.x + 1.5f, 1.6f, 72.2f), new Vector3(end.x + 2f, 0.25f, 66.5f) });
            Color c = new[] { cOrange, navy, cYellow }[k];
            Ride("Timber Twist " + (k + 1), Join(Spline(leads[k]), helix, outRun), 0.7f, c, null, 1f, 8f, new Vector3(18f + k * 3f, 0.05f, 54.4f), c);
            D.Cylinder(new Vector3(twist[k].x, 0, twist[k].y), 0.35f, twTop + 0.6f, cWhite, 10, false);
        }
        SlideSign(new Vector3(12.4f, 11.8f, 70.8f), "Timber Twist", "Three twisting tube slides. Race your crew! 48 in minimum, 250 lb max.");

        // Bobcat Blaster: a 40-foot drop, then round and round a funnel bowl
        Vector3 bowl = BobcatBowl;
        float[] br = { 4.8f, 3.6f, 2.0f, 0.9f }, bh = { 7.4f, 6.4f, 5.2f, 4.5f };
        Tb.Lathe(bowl, br, bh, cYellow, 28, true);
        Tb.Lathe(bowl, br, new[] { bh[0] - 0.08f, bh[1] - 0.08f, bh[2] - 0.08f, bh[3] - 0.08f }, Hex("d9a514"), 28, false);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            D.Cylinder(bowl + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 3.6f, 0.2f, 6.4f, cWhite, 8, false);
        }
        var drop = Spline(new[] { new Vector3(12.8f, 14.4f, 72.8f), new Vector3(16f, 14.2f, 77.8f), new Vector3(24f, 13.5f, 78.6f),
                                  new Vector3(30f, 10.5f, 78.6f), new Vector3(34.2f, 8f, 77.4f) });
        var spin = new List<Vector3>();
        int sn = 80;
        float startA = Mathf.Atan2(77.4f - bowl.z, 34.2f - bowl.x);
        for (int i = 0; i <= sn; i++)
        {
            float f = i / (float)sn;
            float rr = Mathf.Lerp(4.4f, 1.0f, f);
            float a = startA - f * 2.4f * Mathf.PI;
            float yy = Mathf.Lerp(7.7f, 4.9f, f);
            spin.Add(new Vector3(bowl.x + Mathf.Cos(a) * rr, yy, bowl.z + Mathf.Sin(a) * rr));
        }
        var last = spin[spin.Count - 1];
        var exit = Spline(new[] { last, new Vector3(bowl.x, 3.6f, bowl.z - 0.5f), new Vector3(bowl.x - 0.5f, 1.4f, bowl.z - 4f), new Vector3(bowl.x - 1f, 0.25f, 66f) });
        var bobcat = Join(drop, spin.ToArray(), exit);
        BobcatRide(bobcat, new Vector3(36f, 0.05f, 54.2f));
        SlideSign(new Vector3(12.4f, 15.3f, 74.6f), "Bobcat Blaster", "A 40-foot drop, then spin round the funnel bowl. 42 in minimum, 250 lb max.");

        // Slalom Racer: mat racer with high-speed curves and tunnel drops, out over the deck to the south-east landing
        var racer = Spline(new[] { new Vector3(12.8f, 7.3f, 70.6f), new Vector3(13.2f, 6.8f, 67f), new Vector3(12.4f, 5.6f, 60f),
                                   new Vector3(12.6f, 4.5f, 52f), new Vector3(16f, 3.5f, 46f), new Vector3(22f, 2f, 42f),
                                   new Vector3(26f, 0.8f, 38.5f), new Vector3(27f, 0.25f, 33.5f) });
        Ride("Slalom Racer", racer, 0.8f, cOrange, Hex("c8321f"), 1f, 9f, new Vector3(22f, 0.05f, 25.8f), cRed);
        SlideSign(new Vector3(12.4f, 8.3f, 70.8f), "Slalom Racer", "Ski-slalom curves and tunnel drops on a mat. 42 in minimum.");

        // Ridge Canyon Rapids: a wide open raft trough with gentle curves
        var canyon = Spline(new[] { new Vector3(12.8f, 7.3f, 73f), new Vector3(16.5f, 7f, 70.8f), new Vector3(30f, 6.3f, 70.2f),
                                    new Vector3(36f, 5.8f, 67.5f), new Vector3(42.6f, 5f, 61f), new Vector3(42.6f, 4f, 50f),
                                    new Vector3(41f, 2.6f, 38f), new Vector3(35f, 1.2f, 31.5f), new Vector3(31f, 0.3f, 31.5f) });
        Ride("Ridge Canyon Rapids", canyon, 1.7f, Hex("c76a2a"), null, 0.55f, 6.5f, new Vector3(33f, 0.05f, 25.8f), Hex("1d4fa0"));
        SlideSign(new Vector3(12.4f, 8.3f, 74.6f), "Ridge Canyon Rapids", "A family raft ride through the canyon. 42 in minimum, 250 lb max.");

        // Lookout Towers: two body slides from the top of the fort into the activity pool
        var look1 = Spline(new[] { new Vector3(-1f, 7.0f, 41.2f), new Vector3(-2f, 5.8f, 39.4f), new Vector3(-5.5f, 3.6f, 39f), new Vector3(-8f, 1.5f, 37.5f), new Vector3(-8.5f, 0.2f, 34.5f) });
        Ride("Lookout Towers (west)", look1, 0.6f, lightBlue, null, 1f, 7f, new Vector3(-9f, 0.05f, 27.4f), cGreen);
        var look2 = Spline(new[] { new Vector3(6f, 7.0f, 44.2f), new Vector3(6.5f, 5.6f, 41.5f), new Vector3(4.5f, 3.4f, 39.6f), new Vector3(2f, 1.3f, 38.4f), new Vector3(0.5f, 0.2f, 35f) });
        Ride("Lookout Towers (east)", look2, 0.6f, teal, null, 1f, 7f, new Vector3(1f, 0.05f, 27.4f), cRed);
        SlideSign(new Vector3(2.5f, 7.9f, 44.4f), "Lookout Towers", "Two body slides from the top of the fort. 42 in minimum, 300 lb max.");

        // two open kid slides off the fort's first deck
        Ride("Fort slide (yellow)", Spline(new[] { new Vector3(-6.4f, 2.5f, 42f), new Vector3(-8f, 1.5f, 41.8f), new Vector3(-9.6f, 0.45f, 43.5f) }), 0.5f, cYellow, null, 0.55f, 4f, new Vector3(-10f, 0.05f, 45.5f), cYellow);
        Ride("Fort slide (green)", Spline(new[] { new Vector3(9.4f, 2.5f, 48f), new Vector3(11f, 1.6f, 47f), new Vector3(12.4f, 0.45f, 44.5f) }), 0.5f, Hex("3f9a4a"), null, 0.55f, 4f, new Vector3(13f, 0.05f, 42.5f), cGreen);

        // the height check post at the tower stairs
        D.Box(new Vector3(9.4f, 0, 69.2f), new Vector3(9.6f, 1.6f, 69.4f), cWhite);
        foreach (var inch in new[] { 42, 48, 52 })
        {
            float h = inch * 0.0254f;
            D.Box(new Vector3(9.3f, h - 0.02f, 69.1f), new Vector3(9.9f, h + 0.02f, 69.15f), inch == 48 ? cRed : inch == 42 ? cYellow : cGreen);
            Text("Height " + inch, Group("Signs"), new Vector3(10.2f, h, 69.12f), Vector3.back, new Vector2(0.4f, 0.12f), 0.08f, inch + " in", cBlack);
        }
        Sign(new Vector3(7.5f, 2.4f, 69.3f), Vector3.back, 3.4f, 1.3f, "Slide tower", "Birch Falls, Timber Twist, Bobcat Blaster, Slalom Racer and Ridge Canyon Rapids. Check your height here first!", Hex("1d4fa0"), Color.white, 0f);
    }

    static readonly Vector3 BobcatBowl = new Vector3(38.5f, 0f, 74f);

    static void BobcatRide(Vector3[] path, Vector3 exitAt)
    {
        // the bowl part is drawn by the lathe, so only draw the tube where the path is outside it
        var outside = new List<Vector3>();
        var parts = new List<Vector3[]>();
        Vector3 bowl = BobcatBowl;
        foreach (var p in path)
        {
            bool inBowl = new Vector2(p.x - bowl.x, p.z - bowl.z).magnitude < 4.6f && p.y > 4f;
            if (!inBowl) outside.Add(p);
            else if (outside.Count > 1) { parts.Add(outside.ToArray()); outside = new List<Vector3>(); }
            else outside.Clear();
        }
        if (outside.Count > 1) parts.Add(outside.ToArray());
        foreach (var part in parts) Tb.Tube(part, 0.8f, Hex("1d4fa0"), 14, 1f, Hex("37a9c8"));
        Ride("Bobcat Blaster", path, 0.8f, Color.white, null, 1f, 8.5f, exitAt, cYellow, false, 0f, false);
    }

    static void SlideSign(Vector3 at, string name, string rule)
        => Sign(at, Vector3.back, 2.6f, 0.9f, name, rule, Hex("1d4fa0"), Color.white);

    // ------------------------------------------------------------------ Lantern Quest

    static void BuildQuest()
    {
        // 8 the gem sluice and 6 the quest hall: the Level 1 west wing, with every other attraction on Level 1
        BuildSluice();
        const float qx0 = -65f, qx1 = -45f, qz0 = 0f, qz1 = CorZ0, qy = L1;
        Vector3 tree = new Vector3(-55f, qy, 5.5f);
        Venue("6", "Lantern Quest & Shadow Lantern", "An interactive quest through the whole lodge", qx0, qz0, qx1, qz1, qy, 'N', Hex("3a2a7a"), Hex("1c2240"));
        D.Box(new Vector3(qx0, qy + Ceil - 0.25f, qz0), new Vector3(qx1, qy + Ceil - 0.2f, qz1), Hex("12162b"));
        for (int i = 0; i < 10; i++)
        {
            Vector3 at = i < 6 ? new Vector3(-62.5f + i * 3.4f, qy, 1.2f) : new Vector3(i < 8 ? -63.8f : -46.2f, qy, i % 2 == 0 ? 7.5f : 9.2f);
            G.Cone(at, 0.35f, 1.2f + (i % 3) * 0.4f, new[] { Hex("37c8ff"), Hex("9b59d0"), Hex("ffd23f") }[i % 3], 5);
        }
        // the ancient lantern tree in the middle of the hall
        D.Cylinder(tree, 0.5f, 3.6f, cBark, 8, false);
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.PI * 2f / 7f;
            var tip = tree + new Vector3(Mathf.Cos(a) * 2.6f, 3.8f, Mathf.Sin(a) * 2.4f);
            D.Beam(tree + Vector3.up * 3.2f, tip, 0.18f, cBark);
            G.Box(tip + new Vector3(-0.15f, -0.5f, -0.15f), tip + new Vector3(0.15f, -0.15f, 0.15f), Hex("ffd27a"));
        }
        Counter(new Vector3(-63.7f, qy, 2.5f), new Vector3(-63.7f, qy, 6f), Hex("3a2a7a"));
        Board(new Vector3(qx0 + 0.15f, qy + 2.4f, 4.25f), Vector3.right, 3.4f, 1.2f, "<b>Wand counter</b>\nGet your lantern wand here: $22. Shadow Lantern unlocks the harder, darker quests for older kids and grown-ups.", Hex("2a1f55"));

        var grp = Group("Lantern Quest");
        var qgo = new GameObject("Quest");
        qgo.transform.SetParent(grp, false);
        var quest = Behaviour<LodgeQuest>(qgo);

        var spots = new (string name, Vector3 at, Vector3 face)[]
        {
            ("Rune of the Ancient Tree", new Vector3(-49.5f, L1 + 1.6f, 0.15f), Vector3.forward),
            ("Rune of the Hearth", new Vector3(-9.1f, L2 + 1.2f, 23.15f), Vector3.back),
            ("Rune of the Welcome", new Vector3(9.3f, L2 + 0.55f, 3.97f), Vector3.forward),
            ("Rune of the Water Wheel", new Vector3(WX0 + 0.15f, L1 + 1.5f, 8f), Vector3.right),
            ("Rune of the Northern Lights", new Vector3(-9.87f, L1 + 1.6f, 8.5f), Vector3.right),
            ("Rune of the Night Moon", new Vector3(29.87f, L1 + 1.5f, 5f), Vector3.left),
            ("Rune of the Snowdrift", new Vector3(-15.87f, L1 + 1.6f, 18f), Vector3.right),
            ("Rune of the Fort", new Vector3(-3f, 6.6f + 1.4f, 41.1f), Vector3.back),
            ("Rune of the Summit", new Vector3(3.15f, 14f + 1.4f, 71.5f), Vector3.right),
            ("Rune of the Hot Springs", new Vector3(-28.2f, 1.3f, 55.6f), Vector3.back),
            ("Rune of the Otter", new Vector3(62f, 1.4f, 77.9f), Vector3.back),
            ("Rune of the Long Hall", new Vector3(65.85f, L2 + 1.6f, 12.5f), Vector3.left),
        };
        var lit = new GameObject[spots.Length];
        var names = new string[spots.Length];
        for (int i = 0; i < spots.Length; i++)
        {
            var s = spots[i];
            names[i] = s.name;
            var go = new GameObject(s.name);
            go.transform.SetParent(grp, false);
            go.transform.position = s.at;
            go.transform.rotation = Quaternion.LookRotation(-s.face);
            go.AddComponent<BoxCollider>().size = new Vector3(0.6f, 0.6f, 0.2f);
            // the carved stone, and the glowing rune that appears once you've lit it
            D.Box(s.at - s.face * 0.02f, new Vector3(0.6f, 0.6f, 0.06f), Hex("5c5a6e"), Quaternion.LookRotation(s.face));
            if (s.at.y < 2.5f && s.at.y > 0f && s.face != Vector3.left && s.face != Vector3.right && i >= 9)
                D.Box(new Vector3(s.at.x, s.at.y * 0.5f - 0.15f, s.at.z - s.face.z * 0.06f), new Vector3(0.15f, s.at.y - 0.3f, 0.15f), cWoodDark, Quaternion.identity);
            var rm = new LodgeMesh();
            rm.Box(new Vector3(0, 0.12f, 0), new Vector3(0.08f, 0.3f, 0.02f), Color.white, Quaternion.identity);
            rm.Box(new Vector3(0, -0.06f, 0), new Vector3(0.3f, 0.07f, 0.02f), Color.white, Quaternion.Euler(0, 0, 35));
            rm.Box(new Vector3(0, -0.06f, 0), new Vector3(0.3f, 0.07f, 0.02f), Color.white, Quaternion.Euler(0, 0, -35));
            var dim = Part("Carving", go.transform, s.at + s.face * 0.02f, rm, mLit, "RuneCarving");
            dim.transform.rotation = Quaternion.LookRotation(s.face);
            var glow = Part("Lit", go.transform, s.at + s.face * 0.035f, rm, mGlow, "RuneCarving");
            glow.transform.rotation = Quaternion.LookRotation(s.face);
            glow.transform.localScale = Vector3.one * 1.15f;
            glow.SetActive(false);
            lit[i] = glow;
            var rune = Behaviour<LodgeRune>(go, "Touch the rune", 2.5f);
            rune.quest = quest;
            rune.index = i;
        }
        quest.litMarks = lit;
        quest.runeNames = names;
        quest.boards = new[]
        {
            Board(new Vector3(-58.5f, L1 + 2.2f, 0.15f), Vector3.forward, 3.6f, 3.6f, "Lantern Quest", Hex("2a1f55")),
            Board(new Vector3(-45.15f, L1 + 2.2f, 5f), Vector3.left, 3.4f, 3.6f, "Lantern Quest", Hex("2a1f55")),
        };
        var reset = new GameObject("Start over");
        reset.transform.SetParent(grp, false);
        reset.transform.position = new Vector3(-53f, L1 + 1.2f, 0.15f);
        reset.AddComponent<BoxCollider>().size = new Vector3(0.6f, 0.3f, 0.1f);
        G.Box(reset.transform.position - new Vector3(0.3f, 0.15f, 0.05f), reset.transform.position + new Vector3(0.3f, 0.15f, 0.05f), Hex("9b59d0"));
        Text("Label", grp, reset.transform.position + Vector3.forward * 0.06f, Vector3.forward, new Vector2(0.58f, 0.28f), 0.1f, "Start over", Color.white);
        var rr = Behaviour<LodgeReset>(reset, "Start the quest over", 2f);
        rr.items = new VRCObjectSync[0];
        rr.alsoNotify = quest;
        rr.alsoEvent = "ResetQuest";
    }
}
#endif
