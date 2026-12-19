#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VRC.SDK3.Components;

/// <summary>
/// Timber Falls indoor water park (kept at 84°F) and the seasonal Otter Lagoon outside, laid out as
/// on the resort's bird's-eye view, all on Level 1 behind the lodge:
///
///   main hall, south: the activity pool (Lily Pad Pass, Splash Hoops Cove), Fort Timberline in its
///                     splash pool, Hooting Hollow and Cub Creek for little kids, the Driftwood Shack
///   main hall, north: the Lazy Loon River winding round an island, the slide tower on the north wall
///   east annex:       Beaver Tail Bay wave pool, Pine Springs hot tubs, the Bobcat Blaster landing pool,
///                     the Whitecap Surf Rider, cabanas and the Cedar Deck Bar
///   outside, west:    Otter Lagoon, a freeform pool with hoops, mushroom fountains, cabanas and a bar
///   outside, north:   the Bobcat Blaster funnel bowl and the slides that loop out of the building
///
/// The floor is one grid with every pool sunk into it, so pools have real depth and
/// gentle zero-depth entries, and LodgeSwim can tell how deep you are from the same grid.
/// </summary>
public static partial class LodgeWorldBuilder
{
    // the deck grid (covers the hall, its annex and the lagoon outside)
    public const float DeckX0 = -100f, DeckX1 = 58f, DeckZ0 = 25f, DeckZ1 = 108f, Cell = 0.5f;
    // the water park hall: a main block, and an annex to the north-east
    const float HX0 = -41.5f, HX1 = 26.5f, HZ0 = 25f, HZ1 = 87.5f;        // main block
    const float AX0 = 15.5f, AX1 = 55.5f, AZ0 = 56f, AZ1 = 107f;          // annex
    const float HallH = 20f;
    const float WaterY = -0.12f;
    // the outdoor lagoon deck (a rounded rectangle west of the hall)
    const float LX0 = -99f, LX1 = -42f, LZ0 = 43f, LZ1 = 98f, LR = 8f;

    class Pool
    {
        public string name;
        public int shape;            // 0 rounded rectangle, 1 circle, 3 channel along a closed path (the lazy river)
        public float x0, z0, x1, z1, r, width, depth, slope = 1.2f;
        public float beachZ = float.NaN, beachX = float.NaN, beachSlope = 0.12f;
        public int water;            // 0 still, 1 river, 2 waves
        public Color tile;
        public Vector2[] path;       // shape 3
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

    static float PathDistance(Vector2[] path, float x, float z)
    {
        float best = float.MaxValue;
        var p = new Vector2(x, z);
        for (int i = 0; i < path.Length - 1; i++)
        {
            Vector2 a = path[i], b = path[i + 1], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            best = Mathf.Min(best, (a + ab * t - p).sqrMagnitude);
        }
        return Mathf.Sqrt(best);
    }

    static float PoolDepth(Pool p, float x, float z)
    {
        float din;
        if (p.shape == 1) din = p.r - new Vector2(x - p.x0, z - p.z0).magnitude;
        else if (p.shape == 3)
        {
            if (x < p.x0 || x > p.x1 || z < p.z0 || z > p.z1) return 0f;
            din = p.width * 0.5f - PathDistance(p.path, x, z);
        }
        else din = -RoundRectSdf(x, z, p.x0, p.z0, p.x1, p.z1, p.r);
        if (din <= 0f) return 0f;
        float d = Mathf.Min(p.depth, din * p.slope);
        if (!float.IsNaN(p.beachZ)) d = Mathf.Min(d, (z - p.beachZ) * p.beachSlope);
        if (!float.IsNaN(p.beachX)) d = Mathf.Min(d, (x - p.beachX) * p.beachSlope);
        return Mathf.Max(0f, d);
    }

    static bool InHall(float x, float z) => (x > HX0 && x < HX1 && z > HZ0 && z < HZ1) || (x > AX0 && x < AX1 && z > AZ0 && z < AZ1);
    static bool OnLagoonDeck(float x, float z) => RoundRectSdf(x, z, LX0, LZ0, LX1, LZ1, LR) < 0f;

    /// <summary>A smooth closed loop through the points (Catmull-Rom, wrapping round), resampled every step metres.</summary>
    static Vector3[] ClosedSpline(Vector3[] ctrl, float step = 0.5f)
    {
        int n = ctrl.Length;
        var dense = new List<Vector3>();
        for (int i = 0; i < n; i++)
        {
            Vector3 p0 = ctrl[(i - 1 + n) % n], p1 = ctrl[i], p2 = ctrl[(i + 1) % n], p3 = ctrl[(i + 2) % n];
            int segs = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / (step * 0.5f)));
            for (int k = 0; k < segs; k++)
            {
                float t = k / (float)segs, t2 = t * t, t3 = t2 * t;
                dense.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        dense.Add(ctrl[0]);
        return Resample(dense, step);
    }

    // the lazy river's centre line, winding round the island north of the fort
    static readonly Vector3[] RiverCtrl =
    {
        new Vector3(-23.5f, 0, 78.5f), new Vector3(-12f, 0, 78.5f), new Vector3(-5.5f, 0, 76f), new Vector3(-3.5f, 0, 71f),
        new Vector3(-7f, 0, 67f), new Vector3(-15.5f, 0, 66f), new Vector3(-22f, 0, 63.5f), new Vector3(-25f, 0, 58.5f),
        new Vector3(-28.5f, 0, 54.5f), new Vector3(-33.5f, 0, 54f), new Vector3(-36.5f, 0, 57.5f), new Vector3(-36f, 0, 63f),
        new Vector3(-34.5f, 0, 69f), new Vector3(-32.5f, 0, 74.5f), new Vector3(-28.5f, 0, 78f),
    };
    static Vector3[] riverLine;

    // ------------------------------------------------------------------ the water park

    static void BuildWaterPark()
    {
        pools.Clear();
        riverLine = ClosedSpline(RiverCtrl);
        var river = AddPool("Lazy Loon River", 3, -41f, 49f, 1f, 83f, 0f, 0.9f, 1);
        river.width = 4f; river.slope = 1.5f;
        river.path = new Vector2[riverLine.Length];
        for (int i = 0; i < riverLine.Length; i++) river.path[i] = new Vector2(riverLine[i].x, riverLine[i].z);

        var activity = AddPool("Activity pool", 0, -39.5f, 26.5f, -24f, 48f, 3f, 1.0f);
        var fortPool = AddPool("Fort splash pool", 0, -22f, 28f, 3f, 47.5f, 3f, 0.4f); fortPool.slope = 0.5f; fortPool.tile = Hex("9fdcef");
        var hollow = AddPool("Hooting Hollow", 0, 5f, 35f, 15f, 51f, 2.5f, 0.5f);
        hollow.beachZ = 35f; hollow.beachSlope = 0.15f; hollow.tile = Hex("f2d98a");
        var cub = AddPool("Cub Creek", 0, 12f, 26.5f, 24f, 33.5f, 2.5f, 0.3f); cub.slope = 0.4f; cub.tile = Hex("f2d98a");
        var wave = AddPool("Beaver Tail Bay", 0, 13f, 63f, 45.5f, 83f, 3f, 1.6f, 2);
        wave.beachX = 13.5f; wave.beachSlope = 0.08f; wave.tile = Hex("7cc8e6");
        var hotN = AddPool("Pine Springs (21+)", 1, 45f, 59.2f, 0, 0, 2.2f, 0.8f); hotN.slope = 2f; hotN.tile = Hex("9fd8d0");
        var hotS = AddPool("Pine Springs (all ages)", 1, 34f, 59.2f, 0, 0, 2.2f, 0.7f); hotS.slope = 2f; hotS.tile = Hex("9fd8d0");
        AddPool("Bobcat landing", 0, 17f, 89.5f, 29f, 98f, 2.5f, 1.1f);
        // Otter Lagoon: one freeform pool made of three lobes
        foreach (var lobe in new[] { new Vector4(-82f, 66f, -56f, 86f), new Vector4(-93f, 57f, -72f, 72f), new Vector4(-80f, 50f, -62f, 64f) })
        {
            var l = AddPool("Otter Lagoon", 0, lobe.x, lobe.y, lobe.z, lobe.w, 6f, 1.2f);
            l.slope = 0.3f; l.tile = Hex("8fd3ea");
        }

        BuildDeckGrid();
        BuildHall();
        BuildRiverTubes();
        BuildFort();
        BuildActivityPool();
        BuildHootingHollow();
        BuildAnnex();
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
        Color sandDeck = Hex("e3d3b0");
        Color[] stamped = { Hex("cfc6b3"), Hex("c5baa5"), Hex("d6cdbb") };
        System.Func<int, int, Color> colorAt = (i, k) =>
        {
            float x = DeckX0 + (i + 0.5f) * Cell, z = DeckZ0 + (k + 0.5f) * Cell;
            int o = owner[k * W + i];
            if (o >= 0) return pools[o].tile * Mathf.Lerp(1f, 0.78f, depth[k * W + i] / 32f);
            if (InHall(x, z))
            {
                for (int di = -1; di <= 1; di++)
                    for (int dk = -1; dk <= 1; dk++)
                    {
                        int ii = i + di, kk = k + dk;
                        if (ii >= 0 && ii < W && kk >= 0 && kk < H && owner[kk * W + ii] >= 0) return Hex("e4ddcc");
                    }
                int bx = (i + ((k / 5) % 2) * 3) / 6, bz = k / 5;
                return stamped[((bx * 7 + bz * 13) % 3 + 3) % 3];
            }
            if (OnLagoonDeck(x, z)) return ((i / 3 + k / 3) % 2 == 0) ? sandDeck : sandDeck * 0.97f;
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
        // the surf rider's sheet of water runs up its ramp
        SurfRamp(null, flow);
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

    // ------------------------------------------------------------------ the hall

    static void TallWindowsX(float x0, float x1, float z, float inward)
    {
        for (float x = x0 + 4f; x < x1 - 3f; x += 6f)
        {
            G.Box(new Vector3(x - 1.4f, 4f, z + inward * 0.1f), new Vector3(x + 1.4f, 16f, z + inward * 0.13f), Hex("dff1fb"));
            D.Box(new Vector3(x - 0.06f, 4f, z + inward * 0.12f), new Vector3(x + 0.06f, 16f, z + inward * 0.16f), cWoodDark);
        }
    }

    static void TallWindowsZ(float z0, float z1, float x, float inward)
    {
        for (float z = z0 + 4f; z < z1 - 3f; z += 7f)
            G.Box(new Vector3(x + inward * 0.1f, 9f, z - 2f), new Vector3(x + inward * 0.13f, 17f, z + 2f), Hex("dff1fb"));
    }

    static readonly Color cHallWall = Hex("efe7d2"), cSteel = Hex("cfd3d4"), cCeiling = Hex("e8e4da"), cDuct = Hex("f4f5f3");

    /// <summary>Open-web steel trusses across the hall every 6 m, purlins along it, and a pale ceiling deck
    /// under the gable roof, like the exposed roof of a big indoor water park.</summary>
    static void Trusses(float x0, float x1, float z0, float z1, float rise)
    {
        float zm = (z0 + z1) * 0.5f, half = (z1 - z0) * 0.5f;
        System.Func<float, float> roofY = z => HallH - 0.35f + rise * (1f - Mathf.Abs(z - zm) / half);
        System.Func<float, float> lowY = z => HallH - 1.4f + rise * 0.55f * (1f - Mathf.Abs(z - zm) / half);
        // ceiling deck under both slopes
        D.Quad(new Vector3(x0, HallH - 0.25f, z0), new Vector3(x1, HallH - 0.25f, z0), new Vector3(x1, HallH + rise - 0.25f, zm), new Vector3(x0, HallH + rise - 0.25f, zm), cCeiling, Vector3.down);
        D.Quad(new Vector3(x0, HallH - 0.25f, z1), new Vector3(x1, HallH - 0.25f, z1), new Vector3(x1, HallH + rise - 0.25f, zm), new Vector3(x0, HallH + rise - 0.25f, zm), cCeiling, Vector3.down);
        // the gable ends, seen from inside
        D.Tri(new Vector3(x0 + 0.12f, HallH, z0), new Vector3(x0 + 0.12f, HallH, z1), new Vector3(x0 + 0.12f, HallH + rise, zm), cHallWall, Vector3.right);
        D.Tri(new Vector3(x1 - 0.12f, HallH, z0), new Vector3(x1 - 0.12f, HallH, z1), new Vector3(x1 - 0.12f, HallH + rise, zm), cHallWall, Vector3.left);
        for (float x = x0 + 3f; x < x1; x += 6f)
        {
            // top and bottom chords, and a zigzag of web members between them
            D.Beam(new Vector3(x, roofY(z0), z0), new Vector3(x, roofY(zm), zm), 0.22f, cSteel);
            D.Beam(new Vector3(x, roofY(zm), zm), new Vector3(x, roofY(z1), z1), 0.22f, cSteel);
            D.Beam(new Vector3(x, lowY(z0), z0), new Vector3(x, lowY(zm), zm), 0.18f, cSteel);
            D.Beam(new Vector3(x, lowY(zm), zm), new Vector3(x, lowY(z1), z1), 0.18f, cSteel);
            bool up = true;
            for (float z = z0; z < z1 - 0.1f; z += 2f)
            {
                float zn = Mathf.Min(z + 2f, z1);
                D.Beam(new Vector3(x, up ? lowY(z) : roofY(z), z), new Vector3(x, up ? roofY(zn) : lowY(zn), zn), 0.08f, cSteel);
                up = !up;
            }
        }
        // purlins along the hall, every 3 m up each slope
        for (float z = z0 + 1.5f; z < z1; z += 3f)
            D.Beam(new Vector3(x0, roofY(z) - 0.1f, z), new Vector3(x1, roofY(z) - 0.1f, z), 0.12f, cSteel);
    }

    /// <summary>A big round white duct along X near the ceiling, with collars and a drop every few metres.</summary>
    static void Duct(float x0, float x1, float z, float y)
    {
        D.Pipe(new Vector3(x0, y, z), new Vector3(x1, y, z), 0.75f, cDuct, 14);
        for (float x = x0 + 1.5f; x < x1; x += 3f)
            D.Pipe(new Vector3(x - 0.06f, y, z), new Vector3(x + 0.06f, y, z), 0.8f, cSteel, 14);
        for (float x = x0 + 6f; x < x1 - 2f; x += 12f)
        {
            D.Pipe(new Vector3(x, y, z), new Vector3(x, y - 2.2f, z), 0.4f, cDuct, 10);
            D.Pipe(new Vector3(x, y - 2.2f, z), new Vector3(x, y - 2.35f, z), 0.55f, cSteel, 10);
        }
        // hangers to the trusses
        for (float x = x0 + 3f; x < x1; x += 6f)
            D.Beam(new Vector3(x, y + 0.7f, z), new Vector3(x, y + 2.6f, z), 0.04f, cSteel);
    }

    /// <summary>A giant carved tree trunk standing in for a column: flared roots, bark grooves, a knot,
    /// branch stubs near the top and tall reeds round its foot.</summary>
    static void TreeTrunk(Vector2 p, float r, float top)
    {
        Vector3 b = new Vector3(p.x, 0, p.y);
        Color bark = Hex("7d5a3a"), barkDark = Hex("5a3e26");
        S.Cylinder(b, r, top, bark, 12, false);
        D.Lathe(b, new[] { r * 1.8f, r * 1.25f, r * 1.05f, r }, new[] { 0f, 0.5f, 1.4f, 2.4f }, bark, 12, false);
        D.Lathe(b + Vector3.up * (top - 0.4f), new[] { r, r * 1.12f, r * 0.9f }, new[] { 0f, 0.4f, 0.55f }, barkDark, 12, false);
        D.Disc(b + Vector3.up * (top + 0.15f), r * 0.9f, Hex("c9a370"), 12);
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f + 0.2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            D.Box(b + dir * (r + 0.01f) + Vector3.up * (top * 0.5f), new Vector3(0.12f, top - 2.4f, 0.04f), barkDark, Quaternion.LookRotation(dir));
        }
        D.Disc(b + new Vector3(0, 6f, -r - 0.03f), 0.35f, barkDark, 10, false);
        // branch stubs lean in toward the middle of the hall, never out through a wall
        float toMid = Mathf.Atan2(60f - p.y, -5f - p.x);
        foreach (var a in new[] { toMid - 0.9f, toMid + 0.9f })
        {
            Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            D.Pipe(b + Vector3.up * (top - 3f), b + Vector3.up * (top - 1.6f) + dir * (r + 1.4f), r * 0.35f, bark, 8);
        }
        for (int k = 0; k < 9; k++)
        {
            float a = k * 0.7f;
            Vector3 at = b + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r * 1.5f);
            D.Cone(at, 0.18f, 1.1f + (k % 3) * 0.45f, k % 2 == 0 ? Hex("4f9a3a") : Hex("6fb84a"), 3);
        }
    }

    /// <summary>A rope-net fence on timber posts, with optional gaps given as distances along it.</summary>
    static void NetFence(Vector3 a, Vector3 b, params Vector2[] gaps)
    {
        float len = Vector3.Distance(a, b);
        Vector3 d = (b - a) / len;
        Color post = Hex("9b7a52"), rope = Hex("4a4a44");
        System.Func<float, bool> inGap = t => { foreach (var g in gaps) if (t > g.x && t < g.y) return true; return false; };
        float s = 0f;
        while (s < len - 0.01f)
        {
            float e = Mathf.Min(s + 2.4f, len);
            foreach (var g in gaps) if (g.x > s + 0.01f && g.x < e) e = g.x;
            float mid = (s + e) * 0.5f;
            if (!inGap(mid))
            {
                Vector3 p = a + d * s, q = a + d * e;
                S.Box(Vector3.Min(p, q) + new Vector3(-0.03f, 0, -0.03f), Vector3.Max(p, q) + new Vector3(0.03f, 1.05f, 0.03f), rope * 0.6f);
                D.Beam(p + Vector3.up * 1.1f, q + Vector3.up * 1.1f, 0.05f, Hex("d9c39a"));
                for (float t = 0.2f; t < e - s; t += 0.3f)
                {
                    D.Beam(p + d * t + Vector3.up * 0.05f, p + d * Mathf.Min(t + 0.3f, e - s) + Vector3.up * 1.05f, 0.015f, rope);
                    D.Beam(p + d * Mathf.Min(t + 0.3f, e - s) + Vector3.up * 0.05f, p + d * t + Vector3.up * 1.05f, 0.015f, rope);
                }
                foreach (var at in new[] { p, q }) S.Cylinder(at, 0.1f, 1.25f, post, 8, true);
            }
            s = e;
            foreach (var g in gaps) if (Mathf.Abs(s - g.x) < 0.01f) s = Mathf.Min(g.y, len);
        }
    }

    /// <summary>A splash totem: a pole in shallow water with tipping cups on arms, like spray features in a kids' area.</summary>
    static void SprayTotem(Vector3 at)
    {
        Color pole = Hex("2f8a5a");
        Color[] cups = { Hex("f2c230"), Hex("e8562a"), Hex("2a7fd0"), Hex("d93a5a") };
        S.Cylinder(at + Vector3.down * 0.5f, 0.1f, 3.3f, pole, 8, false);
        for (int k = 0; k < 4; k++)
        {
            float a = k * Mathf.PI * 0.5f + 0.3f, h = 1.8f + k * 0.35f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 tip = at + dir * 0.7f + Vector3.up * h;
            D.Pipe(at + Vector3.up * (h - 0.2f), tip, 0.04f, pole, 6);
            D.Lathe(tip + Vector3.down * 0.25f, new[] { 0.05f, 0.3f, 0.32f }, new[] { 0f, 0.25f, 0.28f }, cups[k], 12, false);
        }
        D.Lathe(at + Vector3.up * 2.8f, new[] { 0.1f, 0.45f, 0.42f }, new[] { 0f, 0.2f, 0.26f }, cups[0], 12, false);
    }

    static void BuildHall()
    {
        // south wall, shared with the lodge's north face: door to Splash Services, windows from the Level 3 corridor
        S.Wall(-45f, HZ0, 1.5f, HZ0, 0f, HallH, cHallWall);
        S.Wall(6f, HZ0, 30f, HZ0, 0f, HallH, cHallWall);
        S.Wall(1.5f, HZ0, 6f, HZ0, 3f, HallH, cHallWall);
        D.Box(new Vector3(1.3f, 0, HZ0 - 0.2f), new Vector3(6.2f, 3.2f, HZ0 + 0.2f), cWoodDark);
        Sign(new Vector3(3.75f, 3.8f, HZ0 + 0.2f), Vector3.forward, 4.6f, 0.8f, "Back to the lodge", "Splash Services \u00b7 elevator \u00b7 Level 1 hallway", cWoodDark, Hex("f3d9a6"));
        Sign(new Vector3(3.75f, 3.8f, HZ0 - 0.25f), Vector3.back, 4.6f, 0.9f, "Timber Falls Water Park", "Make a splash with your crew!", Hex("1f6fb8"), Color.white);
        for (int i = 0; i < 2; i++)
        {
            float x0 = -26f + i * 11f, x1 = x0 + 9f;
            G.Box(new Vector3(x0, L3 + 1.1f, HZ0 - 0.13f), new Vector3(x1, L3 + 3.2f, HZ0 - 0.1f), cGlass);
        }
        // west wall, with the door out to Otter Lagoon
        S.Wall(HX0, HZ0, HX0, 52f, 0f, HallH, cHallWall);
        S.Wall(HX0, 58f, HX0, HZ1, 0f, HallH, cHallWall);
        S.Wall(HX0, 52f, HX0, 58f, 3.2f, HallH, cHallWall);
        D.Box(new Vector3(HX0 - 0.2f, 0, 51.8f), new Vector3(HX0 + 0.2f, 3.4f, 58.2f), cWoodDark);
        Sign(new Vector3(HX0 + 0.25f, 4f, 55f), Vector3.right, 4f, 0.9f, "\u2190 Otter Lagoon", "Seasonal outdoor pool \u00b7 open Memorial Day to Labor Day", Hex("2f8f45"), Color.white);
        Sign(new Vector3(HX0 - 0.25f, 4f, 55f), Vector3.left, 4f, 0.9f, "Timber Falls Water Park", "Indoor water park \u00b7 84\u00b0F all year", Hex("1f6fb8"), Color.white);
        // the main block's north wall (the slide tower stands against it) and its east wall below the annex
        S.Wall(HX0, HZ1, AX0, HZ1, 0f, HallH, cHallWall);
        S.Wall(HX1, HZ0, HX1, AZ0, 0f, HallH, cHallWall);
        // the annex
        S.Wall(AX0, HZ1, AX0, AZ1, 0f, HallH, cHallWall);
        S.Wall(AX0, AZ1, AX1, AZ1, 0f, HallH, cHallWall);
        S.Wall(AX1, AZ0, AX1, AZ1, 0f, HallH, cHallWall);
        S.Wall(HX1, AZ0, AX1, AZ0, 0f, HallH, cHallWall);
        // tall windows and clerestory light
        TallWindowsX(HX0, -16f, HZ1, -1f);
        TallWindowsX(1.5f, AX0, HZ1, -1f);
        TallWindowsX(AX0, AX1, AZ1, -1f);
        TallWindowsX(HX1, AX1, AZ0, 1f);
        TallWindowsZ(HZ0, 50f, HX0, 1f);
        TallWindowsZ(60f, HZ1, HX0, 1f);
        TallWindowsZ(AZ0, AZ1, AX1, -1f);
        TallWindowsZ(HZ0, AZ0, HX1, -1f);
        // roofs: a big timber gable over the main block, another over the annex, both ridges running east-west
        S.Gable(HX0 - 0.5f, HZ0 - 0.5f, HX1 + 0.5f, HZ1 + 0.5f, HallH, 9f, cRoofGreen, cHallWall);
        S.Gable(AX0 - 0.5f, AZ0 - 0.5f, AX1 + 0.5f, AZ1 + 0.5f, HallH, 8f, cRoofGreen, cHallWall);
        Trusses(HX0, HX1, HZ0, HZ1, 9f);
        Trusses(AX0, AX1, AZ0, AZ1, 8f);
        Duct(HX0, HX1, HZ0 + 9f, HallH - 2.4f);
        Duct(HX0, HX1, 52f, HallH - 1.8f);
        Duct(HX0, AX1, 70f, HallH - 1.8f);
        Duct(AX0, AX1, 96f, HallH - 2.4f);
        // a pale band along the walls at deck level, the way the hall's lower walls are finished
        foreach (var w in new[] { (HX0, HZ0, HX0, 52f), (HX0, 58f, HX0, HZ1), (HX1, HZ0, HX1, AZ0), (AX1, AZ0, AX1, AZ1) })
        {
            float sx = w.Item1 == HX0 ? 0.13f : -0.13f;
            D.Box(new Vector3(w.Item1 + sx - 0.02f, 0, w.Item2), new Vector3(w.Item1 + sx + 0.02f, 1.2f, w.Item4), Hex("d8cdb4"));
        }
        // columns as giant carved tree trunks (the one beside Ridge Canyon stays slim to clear the raft trough),
        // and indoor pines in planters
        S.Cylinder(new Vector3(-23f, 0, 51f), 0.5f, HallH, cLog, 10, false);
        foreach (var p in new[] { new Vector2(4f, 53f), new Vector2(16f, 58f), new Vector2(28.6f, 86f), new Vector2(10f, 79f), new Vector2(-40.5f, 70f) })
            TreeTrunk(p, 0.9f, HallH - 1.2f);
        TreeTrunk(new Vector2(-10f, 46f), 1.0f, 15f);   // a big trunk rising out of the fort's splash pool
        foreach (var p in new[] { new Vector2(-40f, 50.5f), new Vector2(25.2f, 26.4f), new Vector2(13.5f, 55f), new Vector2(-39.5f, 79f), new Vector2(12.5f, 72f), new Vector2(53f, 58.5f) })
        {
            S.Cylinder(new Vector3(p.x, 0, p.y), 1.2f, 0.6f, cStone, 10);
            Pine(new Vector3(p.x, 0.6f, p.y), 0.8f);
        }
        // log trim on the outside corners
        foreach (var c in new[] { new Vector2(HX0, HZ0), new Vector2(HX0, HZ1), new Vector2(AX0, HZ1), new Vector2(AX0, AZ1), new Vector2(AX1, AZ1), new Vector2(AX1, AZ0), new Vector2(HX1, AZ0), new Vector2(HX1, HZ0) })
            D.Cylinder(new Vector3(c.x, 0, c.y), 0.6f, HallH, cLog, 10, false);
    }

    static void BuildRiverTubes()
    {
        var loop = new Vector3[riverLine.Length];
        for (int i = 0; i < loop.Length; i++) loop[i] = riverLine[i] + Vector3.up * 0.45f;
        float len = 0f;
        for (int i = 1; i < loop.Length; i++) len += Vector3.Distance(loop[i - 1], loop[i]);
        Color[] tubeCols = { cYellow, cOrange, Hex("37c8ff"), cGreen, cRed, Hex("ff4fa8"), cYellow, cOrange, Hex("37c8ff"), cGreen };
        for (int i = 0; i < 10; i++)
            Ride("River tube " + (i + 1), loop, 0.6f, Color.white, null, 1f, 0.9f, new Vector3(-21f, 0.05f, 83.5f), tubeCols[i], true, len * i / 10f, false);
        // a footbridge over the south-east bend to the island
        float bx0 = -12f, bx1 = -10f, bz0 = 63.4f, bz1 = 69.6f;
        S.Box(new Vector3(bx0, 1.4f, bz0), new Vector3(bx1, 1.6f, bz1), cWood);
        StraightStair(bx0, bx1, bz0, bz0 - 2.4f, 1.6f, 0f, cWood);
        StraightStair(bx0, bx1, bz1, bz1 + 2.4f, 1.6f, 0f, cWood);
        Railing(new Vector3(bx0, 1.6f, bz0), new Vector3(bx0, 1.6f, bz1));
        Railing(new Vector3(bx1, 1.6f, bz0), new Vector3(bx1, 1.6f, bz1));
        // the island: pines, loungers and a log bench
        foreach (var p in new[] { new Vector2(-28f, 66f), new Vector2(-22f, 73f), new Vector2(-15f, 72.5f) })
            Pine(new Vector3(p.x, 0f, p.y), 0.75f);
        for (int i = 0; i < 4; i++) Lounger(new Vector3(-29f + i * 0.9f, 0, 72f), Vector3.back);
        Sign(new Vector3(-9f, 1.5f, 60.4f), Vector3.back, 3.6f, 1.2f, "Lazy Loon River", "Grab a tube and float the loop round the island. Press a tube to climb in; jump to hop out.", Hex("1f6fb8"), Color.white, 0f);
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

    /// <summary>A 1 m rail along one side of a deck, solid to walk into, leaving out the gaps listed (as along-the-side ranges).</summary>
    static void DeckRail(Vector3 a, Vector3 b, Color col, params Vector2[] gaps)
    {
        float len = Vector3.Distance(a, b);
        Vector3 dir = (b - a) / len;
        var cuts = new List<float> { 0f };
        foreach (var g in gaps) { cuts.Add(Mathf.Clamp(g.x, 0, len)); cuts.Add(Mathf.Clamp(g.y, 0, len)); }
        cuts.Add(len);
        for (int i = 0; i + 1 < cuts.Count; i += 2)
        {
            if (cuts[i + 1] - cuts[i] < 0.05f) continue;
            Vector3 p = a + dir * cuts[i], q = a + dir * cuts[i + 1];
            Vector3 lo = Vector3.Min(p, q) - new Vector3(0.05f, 0, 0.05f), hi = Vector3.Max(p, q) + new Vector3(0.05f, 1f, 0.05f);
            S.Box(lo, hi, col);
        }
    }

    // ------------------------------------------------------------------ Fort Timberline

    static readonly Rect FortStairs = new Rect(-19f, 43f, 2.8f, 4.6f);
    static readonly float[] FortLevels = { 2.2f, 4.4f, 6.6f };
    const float BridgeZ0 = 39.1f, BridgeZ1 = 40.9f;

    static void BuildFort()
    {
        venueCount++;
        // west tower (green roof) and east tower (red decks, purple roof), joined by rope bridges
        var towers = new[] { (x0: -19f, z0: 37f, x1: -13f, z1: 43f, deck: Hex("3f9a4a"), roof: cRoofGreen, cap: Hex("3a6ea5")),
                             (x0: -4f, z0: 38f, x1: 2f, z1: 44f, deck: cRed, roof: Hex("c8321f"), cap: Hex("8a1f14")) };
        foreach (var t in towers)
        {
            for (int lv = 0; lv < FortLevels.Length; lv++)
            {
                float y = FortLevels[lv];
                bool top = lv == FortLevels.Length - 1, first = lv == 0;
                S.Box(new Vector3(t.x0, y - 0.2f, t.z0), new Vector3(t.x1, y, t.z1), cWood);
                if (t.x0 < -10f)   // the west tower
                {
                    // gaps: the stair on the north side, the bridge on the east, the Lookout slides off the west side of the top deck,
                    // and the kid slide off the south side of the first deck
                    DeckRail(new Vector3(t.x0, y, t.z1), new Vector3(t.x1, y, t.z1), t.deck, new Vector2(0f, FortStairs.width));
                    DeckRail(new Vector3(t.x1, y, t.z0), new Vector3(t.x1, y, t.z1), t.deck, new Vector2(BridgeZ0 - t.z0, BridgeZ1 - t.z0));
                    if (top) DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x0, y, t.z1), t.deck, new Vector2(0.8f, 2.4f), new Vector2(3.6f, 5.2f));
                    else DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x0, y, t.z1), t.deck);
                    if (first) DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x1, y, t.z0), t.deck, new Vector2(2.4f, 3.6f));
                    else DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x1, y, t.z0), t.deck);
                }
                else
                {
                    DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x0, y, t.z1), t.deck, new Vector2(BridgeZ0 - t.z0, BridgeZ1 - t.z0));
                    DeckRail(new Vector3(t.x1, y, t.z0), new Vector3(t.x1, y, t.z1), t.deck);
                    DeckRail(new Vector3(t.x0, y, t.z1), new Vector3(t.x1, y, t.z1), t.deck);
                    if (first) DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x1, y, t.z0), t.deck, new Vector2(2.4f, 3.6f));
                    else DeckRail(new Vector3(t.x0, y, t.z0), new Vector3(t.x1, y, t.z0), t.deck);
                }
            }
            foreach (var px in new[] { t.x0, t.x1 })
                foreach (var pz in new[] { t.z0, t.z1 })
                    S.Cylinder(new Vector3(px, -0.4f, pz), 0.18f, 9f, cWoodDark, 8, false);
            // shingled hip roof and a cupola with a little pyramid cap
            Vector3 rc = new Vector3((t.x0 + t.x1) * 0.5f, 8.6f, (t.z0 + t.z1) * 0.5f);
            D.Pyramid(rc, t.x1 - t.x0, t.z1 - t.z0, 2.2f, t.roof, 0.7f);
            D.Box(rc + new Vector3(-0.8f, 1.6f, -0.8f), rc + new Vector3(0.8f, 2.8f, 0.8f), cWood);
            D.Pyramid(rc + Vector3.up * 2.8f, 1.6f, 1.6f, 1.8f, t.cap, 0.15f);
        }
        // rope bridges between the towers at every level (the east tower is reached across them)
        foreach (var y in FortLevels)
        {
            S.Box(new Vector3(-13f, y - 0.15f, BridgeZ0), new Vector3(-4f, y - 0.05f, BridgeZ1), Hex("c9a370"));
            D.Beam(new Vector3(-13f, y + 1f, BridgeZ0), new Vector3(-4f, y + 1f, BridgeZ0), 0.05f, Hex("d9c39a"));
            D.Beam(new Vector3(-13f, y + 1f, BridgeZ1), new Vector3(-4f, y + 1f, BridgeZ1), 0.05f, Hex("d9c39a"));
            S.Box(new Vector3(-13f, y, BridgeZ0 - 0.05f), new Vector3(-4f, y + 0.9f, BridgeZ0), Hex("d9c39a") * 0.9f);
            S.Box(new Vector3(-13f, y, BridgeZ1), new Vector3(-4f, y + 0.9f, BridgeZ1 + 0.05f), Hex("d9c39a") * 0.9f);
        }
        // the stair up the west tower, north side (three short switchbacks)
        Switchback("Fort stairs", FortStairs, 0f, 2.2f);
        Switchback("Fort stairs", FortStairs, 2.2f, 2.2f);
        Switchback("Fort stairs", FortStairs, 4.4f, 2.2f, true);
        // spray posts and water cannons round the base
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = new Vector3(-18f + i * 2.4f, -0.4f, 33.5f);
            D.Cylinder(p, 0.12f, 1.6f, i % 2 == 0 ? cYellow : cBlue, 8);
            D.Box(p + new Vector3(-0.2f, 1.6f, -0.2f), p + new Vector3(0.2f, 1.75f, 0.2f), cOrange);
        }

        // the giant tipping bucket on a timber frame between the towers
        var grp = Group("Fort Timberline bucket");
        float bx = -8.5f, bz = 44.5f;
        Vector3 axle = new Vector3(bx, 11.2f, bz);
        foreach (var px in new[] { bx - 1.9f, bx + 1.9f })
            foreach (var pz in new[] { bz - 1.4f, bz + 1.4f })
                S.Cylinder(new Vector3(px, -0.4f, pz), 0.22f, 12.4f, cWoodDark, 8, false);
        D.Beam(new Vector3(bx - 2.1f, 11.9f, bz - 1.4f), new Vector3(bx + 2.1f, 11.9f, bz - 1.4f), 0.3f, cWoodDark);
        D.Beam(new Vector3(bx - 2.1f, 11.9f, bz + 1.4f), new Vector3(bx + 2.1f, 11.9f, bz + 1.4f), 0.3f, cWoodDark);
        D.Beam(new Vector3(bx - 1.9f, axle.y, bz), new Vector3(bx + 1.9f, axle.y, bz), 0.18f, cMetal);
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
        cm.Lathe(Vector3.zero, new[] { 1.9f, 1.4f, 0.8f }, new[] { 0f, 5.5f, 10f }, Color.white, 18, false);
        var curtain = Part("Water curtain", grp, new Vector3(bx, -0.4f, bz), cm, mCurtain);
        curtain.SetActive(false);
        var bgo = new GameObject("Bucket timer");
        bgo.transform.SetParent(grp, false);
        var b = Behaviour<LodgeBucket>(bgo);
        b.pivot = pivot;
        b.curtain = curtain;
        b.period = 240f;
        b.countdown = Sign(new Vector3(bx, 2.6f, 48.6f), Vector3.forward, 2.6f, 0.8f, "Bucket tips in 4:00", "", Hex("3b2412"), Hex("ffd23f"), 0f);
        Sign(new Vector3(4f, 2.2f, 29.5f), Vector3.right, 3.8f, 1.6f, "3  Fort Timberline",
             "A treehouse water fort with rope bridges, water cannons, kid slides and a 1,000-gallon tipping bucket. No height minimum.", cOrange, Color.white, 0f);

        // two open kid slides off the first decks
        Ride("Fort slide (yellow)", Spline(new[] { new Vector3(-16f, 2.5f, 36.8f), new Vector3(-15.5f, 1.5f, 34.5f), new Vector3(-14f, 0.45f, 32.5f) }), 0.5f, cYellow, null, 0.55f, 4f, new Vector3(-12f, 0.05f, 30.5f), cYellow);
        Ride("Fort slide (green)", Spline(new[] { new Vector3(-1f, 2.5f, 37.8f), new Vector3(-1.5f, 1.5f, 35.5f), new Vector3(-0.5f, 0.45f, 33f) }), 0.5f, Hex("3f9a4a"), null, 0.55f, 4f, new Vector3(1f, 0.05f, 30.5f), cGreen);
    }

    static void BuildActivityPool()
    {
        // Lily Pad Pass: floating pads running north-south across the pool, with a rope net overhead
        for (int i = 0; i < 7; i++)
        {
            float z = 39.5f + i * 1.3f;
            float x = -35f + (i % 2 == 0 ? 0.35f : -0.35f);
            S.Cylinder(new Vector3(x, WaterY - 0.06f, z), 0.55f, 0.12f, i % 3 == 0 ? Hex("5cb85c") : Hex("78c46a"), 12);
        }
        for (float z = 39f; z <= 47.5f; z += 1.3f) D.Beam(new Vector3(-36f, 2.3f, z), new Vector3(-34f, 2.3f, z), 0.04f, Hex("d9c39a"));
        D.Beam(new Vector3(-36f, 2.3f, 38.5f), new Vector3(-36f, 2.3f, 48f), 0.05f, Hex("d9c39a"));
        D.Beam(new Vector3(-34f, 2.3f, 38.5f), new Vector3(-34f, 2.3f, 48f), 0.05f, Hex("d9c39a"));
        foreach (var x in new[] { -36f, -34f }) foreach (var z in new[] { 38.5f, 48f }) D.Cylinder(new Vector3(x, -1f, z), 0.1f, 3.3f, cYellow, 8);
        Sign(new Vector3(-35f, 1.6f, 49.6f), Vector3.forward, 2.6f, 1.3f, "Lily Pad Pass", "Hold the ropes and hop across the floating pads. Max 400 lb.", Hex("2f8f45"), Color.white, 0f);
        // Splash Hoops Cove: water basketball at the south end
        var grp = Group("Splash Hoops Cove");
        foreach (var x in new[] { -35f, -28.5f })
        {
            S.Cylinder(new Vector3(x, -1f, 27.2f), 0.1f, 4f, cMetal, 8, false);
            D.Box(new Vector3(x - 0.8f, 2.6f, 27.25f), new Vector3(x + 0.8f, 3.6f, 27.35f), cWhite);
            D.Lathe(new Vector3(x, 2.9f, 27.65f), new[] { 0.25f, 0.25f }, new[] { 0f, 0.02f }, cOrange, 12, false);
        }
        var hoopBall = Pickup("Water basketball", grp, new Vector3(-31.5f, 0.6f, 30f), Ball(0.12f, cOrange), "Basketball", null, 0.4f, "Shoot");
        hoopBall.AddComponent<SphereCollider>().radius = 0.12f;
        Sign(new Vector3(-23.2f, 1.6f, 29f), Vector3.right, 2.4f, 1.1f, "Splash Hoops Cove", "Water basketball in the activity pool. Shoot!", Hex("1f6fb8"), Color.white, 0f);
        // Cub Creek: a toddler pool with sprays and a little slide
        for (int i = 0; i < 4; i++) D.Cylinder(new Vector3(14f + i * 1.3f, -0.3f, 28.5f), 0.1f, 1.0f, new[] { cYellow, cRed, cBlue, cGreen }[i], 8);
        S.Box(new Vector3(18.5f, -0.3f, 30.5f), new Vector3(20.5f, 1f, 32.5f), cWood);
        StraightStairX(20.5f, 22.6f, 31f, 32.4f, 1f, -0.3f);
        D.Pyramid(new Vector3(19.5f, 2.4f, 31.5f), 2.2f, 2.2f, 0.8f, cRed, 0.2f);
        foreach (var x in new[] { 18.6f, 20.4f }) foreach (var z in new[] { 30.6f, 32.4f }) D.Cylinder(new Vector3(x, 1f, z), 0.07f, 1.4f, cWoodDark, 6, false);
        Ride("Cub Creek slide", Spline(new[] { new Vector3(18.4f, 1.4f, 31.2f), new Vector3(17f, 0.8f, 30.2f), new Vector3(15.5f, 0.15f, 29.8f) }), 0.45f, cBlue, null, 0.55f, 3f, new Vector3(16f, 0.05f, 25.8f), cYellow);
        Sign(new Vector3(18f, 1.5f, 34.6f), Vector3.forward, 2.6f, 1.1f, "Cub Creek", "Toddler pool with sprays and a little slide. 48 in and under.", cYellow, Hex("3b2412"), 0f);
    }

    static void BuildHootingHollow()
    {
        // a two-metre play platform in the little-kid pool, with two small slides into it
        S.Box(new Vector3(9.5f, -0.5f, 45.5f), new Vector3(13.5f, 1.8f, 49f), cWood);
        D.Pyramid(new Vector3(11.5f, 3.6f, 47.25f), 4f, 3.5f, 1.2f, Hex("e0a72e"), 0.3f);
        foreach (var x in new[] { 9.6f, 13.4f }) foreach (var z in new[] { 45.6f, 48.9f }) D.Cylinder(new Vector3(x, 1.8f, z), 0.08f, 1.8f, cWoodDark, 6, false);
        StraightStairX(13.5f, 16.3f, 47.6f, 48.8f, 1.8f, -0.1f);
        Ride("Hooting Hollow slide (west)", Spline(new[] { new Vector3(9.8f, 2.25f, 45.3f), new Vector3(8.5f, 1.2f, 43f), new Vector3(8f, 0.25f, 40.5f) }), 0.55f, cYellow, null, 0.6f, 4f, new Vector3(4f, 0.05f, 36f), cBlue);
        Ride("Hooting Hollow slide (east)", Spline(new[] { new Vector3(13.2f, 2.25f, 45.3f), new Vector3(14f, 1.3f, 43f), new Vector3(13.5f, 0.25f, 40.5f) }), 0.55f, cGreen, null, 0.6f, 4f, new Vector3(16f, 0f, 38f), cOrange);
        Sign(new Vector3(10f, 1.5f, 34.2f), Vector3.back, 2.8f, 1.2f, "Hooting Hollow", "Play pool with little slides for little explorers. 52 in and under.", cYellow, Hex("3b2412"), 0f);
    }

    // ------------------------------------------------------------------ the annex

    const float SurfX0 = 40f, SurfX1 = 54f, SurfZ0 = 89f, SurfZ1 = 102f;

    /// <summary>The Whitecap Surf Rider's ramp: flat at the front, curling up at the back. Solid into <paramref name="into"/>,
    /// or the sheet of water just above it into <paramref name="water"/>.</summary>
    static void SurfRamp(LodgeMesh into, LodgeMesh water)
    {
        const int n = 12;
        for (int i = 0; i < n; i++)
        {
            float f0 = i / (float)n, f1 = (i + 1) / (float)n;
            float z0 = Mathf.Lerp(SurfZ0, SurfZ1, f0), z1 = Mathf.Lerp(SurfZ0, SurfZ1, f1);
            float y0 = 2.6f * f0 * f0 * f0, y1 = 2.6f * f1 * f1 * f1;
            Vector3 n0 = new Vector3(0, z1 - z0, -(y1 - y0)).normalized;
            if (into != null)
                into.Quad(new Vector3(SurfX0, y0, z0), new Vector3(SurfX1, y0, z0), new Vector3(SurfX1, y1, z1), new Vector3(SurfX0, y1, z1), Hex("2f7fc0") * (0.85f + 0.15f * f0), n0);
            if (water != null)
                water.Quad(new Vector3(SurfX0 + 0.3f, y0 + 0.04f, z0), new Vector3(SurfX1 - 0.3f, y0 + 0.04f, z0), new Vector3(SurfX1 - 0.3f, y1 + 0.04f, z1), new Vector3(SurfX0 + 0.3f, y1 + 0.04f, z1), Color.white, n0);
        }
    }

    static void BuildAnnex()
    {
        // Whitecap Surf Rider: a flow-rider ramp with padded side walls and a viewing rail
        venueCount++;
        SurfRamp(S, null);
        S.Box(new Vector3(SurfX0 - 0.6f, 0, SurfZ0), new Vector3(SurfX0, 1.2f, SurfZ1 + 0.6f), cBlue);
        S.Box(new Vector3(SurfX1, 0, SurfZ0), new Vector3(SurfX1 + 0.6f, 1.2f, SurfZ1 + 0.6f), cBlue);
        S.Box(new Vector3(SurfX0, 0, SurfZ1), new Vector3(SurfX1, 3.2f, SurfZ1 + 0.6f), Hex("1d4fa0"));
        D.Box(new Vector3(SurfX0 - 0.6f, 1.2f, SurfZ0), new Vector3(SurfX0, 1.35f, SurfZ1 + 0.6f), cWhite);
        D.Box(new Vector3(SurfX1, 1.2f, SurfZ0), new Vector3(SurfX1 + 0.6f, 1.35f, SurfZ1 + 0.6f), cWhite);
        Railing(new Vector3(SurfX0 - 0.6f, 0, SurfZ0 - 1.5f), new Vector3(SurfX1 + 0.6f, 0, SurfZ0 - 1.5f));
        var grp = Group("Whitecap Surf Rider");
        for (int i = 0; i < 3; i++)
        {
            var board = new LodgeMesh();
            board.Box(Vector3.zero, new Vector3(0.55f, 0.06f, 1.1f), new[] { cYellow, cOrange, cWhite }[i], Quaternion.identity);
            var bb = Pickup("Bodyboard " + (i + 1), grp, new Vector3(SurfX0 + 3f + i * 1.2f, 0.3f, SurfZ0 - 2.5f), board, "Bodyboard", null, 1f, "Ride");
            bb.AddComponent<BoxCollider>().size = new Vector3(0.55f, 0.06f, 1.1f);
        }
        Sign(new Vector3((SurfX0 + SurfX1) * 0.5f, 4.2f, SurfZ1 + 0.65f), Vector3.back, 5f, 1.2f, "Whitecap Surf Rider",
             "Bodyboard or stand-up surf on a sheet of rushing water. 42 in minimum.", Hex("1d4fa0"), Color.white);

        // the wave machine house at the deep end of Beaver Tail Bay
        S.Box(new Vector3(46f, 0, 63f), new Vector3(53f, 4.2f, 80f), Hex("6f8fa3"));
        D.Gable(45.6f, 62.6f, 53.4f, 80.4f, 4.2f, 1.6f, cRoofGreen, Hex("6f8fa3"));
        for (float z = 64.5f; z < 79f; z += 2.5f) D.Box(new Vector3(45.95f, 0.2f, z), new Vector3(46f, 1.2f, z + 1.6f), Hex("3c4f5c"));
        Sign(new Vector3(45.9f, 3f, 71.5f), Vector3.left, 5.6f, 1.2f, "Beaver Tail Bay", "Wave pool: waves roll in every few minutes. Zero-depth beach entry to 5 ft deep.", Hex("1f6fb8"), Color.white);
        // the beach end: a few sand-coloured umbrellas
        foreach (var z in new[] { 66f, 72f, 78f })
        {
            D.Cylinder(new Vector3(11f, 0, z), 0.06f, 2.5f, cWhite, 6);
            D.Cone(new Vector3(11f, 2.3f, z), 1.4f, 0.6f, z == 72f ? cOrange : cYellow, 8);
            Lounger(new Vector3(10f, 0, z - 1f), Vector3.right);
            Lounger(new Vector3(10f, 0, z + 1f), Vector3.right);
        }

        // Pine Springs hot tubs: stone rims and a sign
        foreach (var c in new[] { new Vector2(34f, 59.2f), new Vector2(45f, 59.2f) })
            D.Lathe(new Vector3(c.x, 0, c.y), new[] { 2.45f, 2.45f, 2.2f, 2.2f }, new[] { 0f, 0.35f, 0.35f, 0f }, cStone, 20, false);
        Sign(new Vector3(39.5f, 1.5f, 57.2f), Vector3.forward, 3.6f, 1.2f, "Pine Springs",
             "West tub: open to all ages. East tub: grown-ups only (21+).", Hex("2f4f3a"), Color.white, 0f);

        // cabanas (extra fee) along the annex's north wall and east of the slide tower
        foreach (var c in new[] { new Vector3(29f, 0, 104f), new Vector3(33.5f, 0, 104f), new Vector3(38f, 0, 104f),
                                  new Vector3(4f, 0, 85.4f), new Vector3(8f, 0, 85.4f), new Vector3(12f, 0, 85.4f) })
            Cabana(c, Vector3.back, c.x < 20f ? cOrange : Hex("2f8f45"));
        // loungers between the wave pool and the surf rider, and by the landing pool
        for (int i = 0; i < 9; i++) Lounger(new Vector3(30.5f + i * 0.9f, 0, 86f), Vector3.back);
        for (int i = 0; i < 6; i++) Lounger(new Vector3(31f, 0, 90f + i * 1.0f), Vector3.left);
    }

    static void Cabana(Vector3 c, Vector3 facing, Color canopy)
    {
        var r = Quaternion.LookRotation(facing);
        D.Floor(c.x - 1.6f, c.z - 1.6f, c.x + 1.6f, c.z + 1.6f, 0.02f, Hex("d6c8a8"));
        foreach (var dx in new[] { -1.5f, 1.5f }) foreach (var dz in new[] { -1.5f, 1.5f }) D.Cylinder(c + new Vector3(dx, 0, dz), 0.07f, 2.6f, cWhite, 6);
        D.Pyramid(c + new Vector3(0, 2.6f, 0), 3.2f, 3.2f, 1.1f, canopy, 0.2f);
        LBox(S, c, r, new Vector3(0, 0.25f, 0.8f), new Vector3(2.2f, 0.5f, 0.8f), Hex("1e3a5a"), Quaternion.identity);
        LBox(S, c, r, new Vector3(0, 0.25f, -0.6f), new Vector3(0.8f, 0.5f, 0.8f), cWoodDark, Quaternion.identity);
    }

    static void BuildWaterParkVenues()
    {
        // 18 Cedar Deck Bar (poolside), in the annex's north-west corner
        venueCount++;
        S.Box(new Vector3(18f, 0, 100f), new Vector3(26f, 1.1f, 101f), cWood);
        S.Box(new Vector3(18f, 0, 100f), new Vector3(18.8f, 1.1f, 106f), cWood);
        S.Box(new Vector3(25.2f, 0, 100f), new Vector3(26f, 1.1f, 106f), cWood);
        foreach (var x in new[] { 18.1f, 25.9f }) foreach (var z in new[] { 100.1f, 106.5f }) D.Cylinder(new Vector3(x, 0, z), 0.15f, 3.2f, cLog, 8, false);
        D.Gable(17.5f, 99.4f, 26.5f, 106.9f, 3.2f, 1.6f, cRoof, cTimber);
        for (int i = 0; i < 5; i++) LBox(S, new Vector3(19.4f + i * 1.3f, 0, 99.2f), Quaternion.identity, new Vector3(0, 0.38f, 0), new Vector3(0.4f, 0.76f, 0.4f), cWoodDark);
        Sign(new Vector3(22f, 3.9f, 99.3f), Vector3.back, 4.4f, 0.9f, "18  Cedar Deck Bar", "Frozen drinks, smoothies and cold ones by the pool. 21+ for alcohol.", Hex("3b2412"), Hex("f3d9a6"));
        // Driftwood Shack (burgers & bites) beside Hooting Hollow
        venueCount++;
        S.Box(new Vector3(18f, 0, 44f), new Vector3(25f, 2.6f, 52f), cWood);
        S.Box(new Vector3(17.6f, 0, 45f), new Vector3(18f, 1.1f, 51f), cWoodDark);
        D.Box(new Vector3(17.2f, 2.6f, 43.4f), new Vector3(25.6f, 2.8f, 52.6f), cRoof);
        Sign(new Vector3(17.35f, 3.25f, 48f), Vector3.left, 4.4f, 0.8f, "Driftwood Shack", "Burgers, chicken tenders and snacks, right in the water park", cRed, Color.white);
        Board(new Vector3(17.95f, 1.85f, 48f), Vector3.left, 3.5f, 0.6f, "Lodge burger & fries $15 \u00b7 Tenders $13 \u00b7 Pretzel bites $7 \u00b7 Lemonade $5", Hex("5a1f14"));
        for (int i = 0; i < 3; i++) Table(new Vector3(19.5f + i * 2.4f, 0, 41f), 0.55f);
        for (int i = 0; i < 3; i++) Table(new Vector3(19f + i * 2.6f, 0, 54.5f), 0.55f);
        // lounge chairs and towel stations round the deck
        for (int i = 0; i < 12; i++) Lounger(new Vector3(5f, 0, 62f + i * 1f), Vector3.right);
        for (int i = 0; i < 12; i++) Lounger(new Vector3(8.6f, 0, 62f + i * 1f), Vector3.left);
        for (int i = 0; i < 8; i++) Lounger(new Vector3(-20f + i * 0.9f, 0, 52f), Vector3.back);
        for (int i = 0; i < 6; i++) Lounger(new Vector3(25.4f, 0, 34f + i * 1f), Vector3.left);
        foreach (var p in new[] { new Vector3(-15f, 0, 26.2f), new Vector3(12f, 0, 26.2f), new Vector3(20f, 0, 58f), new Vector3(30f, 0, 99f) })
        {
            S.Box(p + new Vector3(-0.8f, 0, -0.3f), p + new Vector3(0.8f, 1.6f, 0.3f), cWoodDark);
            for (int k = 0; k < 3; k++) D.Box(p + new Vector3(-0.7f, 0.2f + k * 0.5f, -0.35f), p + new Vector3(0.7f, 0.5f + k * 0.5f, -0.3f), k == 1 ? cOrange : cWhite);
        }
        // cafe tables behind a rope-net fence along the fort's splash pool, and by Hooting Hollow
        foreach (var x in new[] { -20.5f, -17.5f, -11f, -8f, -5f }) Table(new Vector3(x, 0, 26.2f), 0.55f);
        NetFence(new Vector3(-21f, 0, 27.4f), new Vector3(-2f, 0, 27.4f), new Vector2(6.4f, 7.8f));
        NetFence(new Vector3(17.6f, 0, 38.6f), new Vector3(17.6f, 0, 43.4f));
        // splash totems with tipping cups in the fort's splash pool
        SprayTotem(new Vector3(-20f, 0, 31f));
        SprayTotem(new Vector3(-6f, 0, 31f));
    }

    static void Lounger(Vector3 at, Vector3 facing)
    {
        var r = Quaternion.LookRotation(facing);
        LBox(S, at, r, new Vector3(0, 0.3f, 0), new Vector3(0.65f, 0.08f, 1.6f), Hex("24479a"));
        LBox(D, at, r, new Vector3(0, 0.6f, 0.8f), new Vector3(0.65f, 0.08f, 0.7f), Hex("24479a"), Quaternion.Euler(-50, 0, 0));
        LBox(D, at, r, new Vector3(0.34f, 0.3f, 0), new Vector3(0.04f, 0.1f, 1.62f), cBlack);
        LBox(D, at, r, new Vector3(-0.34f, 0.3f, 0), new Vector3(0.04f, 0.1f, 1.62f), cBlack);
        LBox(D, at, r, new Vector3(0, 0.13f, 0), new Vector3(0.6f, 0.26f, 0.05f), cBlack);
    }

    static void LBox(LodgeMesh m, Vector3 o, Quaternion r, Vector3 center, Vector3 size, Color col, Quaternion extra) => m.Box(o + r * center, size, col, r * extra);

    // ------------------------------------------------------------------ Otter Lagoon (outside, west)

    static void BuildLagoon()
    {
        venueCount++;
        // fence round the lagoon deck (the hall wall closes the east side), with a gate north to the ropes course
        foreach (var seg in new[] { (a: new Vector2(LX0, LZ0), b: new Vector2(LX1, LZ0)), (a: new Vector2(LX0, LZ1), b: new Vector2(-47f, LZ1)), (a: new Vector2(-45f, LZ1), b: new Vector2(LX1, LZ1)), (a: new Vector2(LX0, LZ0), b: new Vector2(LX0, LZ1)) })
        {
            S.Box(new Vector3(Mathf.Min(seg.a.x, seg.b.x) - 0.05f, 0, Mathf.Min(seg.a.y, seg.b.y) - 0.05f), new Vector3(Mathf.Max(seg.a.x, seg.b.x) + 0.05f, 1.2f, Mathf.Max(seg.a.y, seg.b.y) + 0.05f), cWoodDark);
            float len = Vector2.Distance(seg.a, seg.b);
            for (float s = 0; s <= len; s += 2.5f)
            {
                var p = Vector2.Lerp(seg.a, seg.b, s / len);
                D.Cylinder(new Vector3(p.x, 0, p.y), 0.09f, 1.35f, cWoodDark, 6);
            }
        }
        S.Box(new Vector3(LX1, 0, LZ0), new Vector3(HX0, 1.2f, LZ0 + 0.1f), cWoodDark);
        S.Box(new Vector3(LX1, 0, LZ1 - 0.1f), new Vector3(HX0, 1.2f, LZ1), cWoodDark);

        // Otter Lagoon Bar, the red hut at the south-east corner
        S.Box(new Vector3(-59.5f, 0, 43.6f), new Vector3(-49.5f, 3f, 49f), cRed);
        S.Box(new Vector3(-59.5f, 0, 49f), new Vector3(-49.5f, 1.1f, 50f), cWood);
        foreach (var x in new[] { -59.3f, -49.7f }) D.Cylinder(new Vector3(x, 0, 53.6f), 0.14f, 3.2f, cLog, 8, false);
        D.Gable(-60f, 43.2f, -49f, 54f, 3.2f, 1.4f, cRoof, cRed);
        for (int i = 0; i < 6; i++) LBox(S, new Vector3(-58f + i * 1.6f, 0, 50.8f), Quaternion.identity, new Vector3(0, 0.38f, 0), new Vector3(0.4f, 0.76f, 0.4f), cWoodDark);
        Sign(new Vector3(-54.5f, 3.9f, 54.2f), Vector3.forward, 4.6f, 0.9f, "17  Otter Lagoon Bar", "Outdoor pool bar, in season", Hex("2f4f3a"), Color.white);
        for (int i = 0; i < 3; i++) Table(new Vector3(-52f + i * 3f, 0, 58.5f), 0.55f);

        // basketball hoops in the west lobe
        var grp = Group("Otter Lagoon");
        foreach (var h in new[] { new Vector3(-88f, 0, 68f), new Vector3(-80f, 0, 62.5f) })
        {
            S.Cylinder(new Vector3(h.x, -1.2f, h.z), 0.1f, 4.2f, cMetal, 8, false);
            D.Box(new Vector3(h.x - 0.8f, 2.6f, h.z - 0.05f), new Vector3(h.x + 0.8f, 3.6f, h.z + 0.05f), cWhite);
            D.Lathe(new Vector3(h.x, 2.9f, h.z - 0.4f), new[] { 0.25f, 0.25f }, new[] { 0f, 0.02f }, cOrange, 12, false);
        }
        var ball = Pickup("Lagoon basketball", grp, new Vector3(-84f, 0.6f, 64f), Ball(0.12f, cOrange), "Basketball", null, 0.4f, "Shoot");
        ball.AddComponent<SphereCollider>().radius = 0.12f;
        // mushroom fountains, red with white spots
        foreach (var m in new[] { new Vector2(-91.5f, 79f), new Vector2(-63.5f, 69f), new Vector2(-50.5f, 62f), new Vector2(-89f, 60f), new Vector2(-74.5f, 58f) })
        {
            Vector3 b = new Vector3(m.x, -1.2f, m.y);
            S.Cylinder(b, 0.28f, 3.6f, cWhite, 10, false);
            D.Lathe(new Vector3(m.x, 2.3f, m.y), new[] { 1.6f, 1.3f, 0.7f, 0.05f }, new[] { 0f, 0.4f, 0.8f, 0.95f }, cRed, 16, false);
            D.Disc(new Vector3(m.x, 2.3f, m.y), 1.6f, Hex("f6e7cf"), 16, false);
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 0.4f;
                D.Disc(new Vector3(m.x + Mathf.Cos(a) * 0.95f, 2.71f, m.y + Mathf.Sin(a) * 0.95f), 0.18f, cWhite, 8);
            }
        }
        // cabanas (extra fee) along the west and north fences
        foreach (var c in new[] { new Vector3(-95f, 0, 50f), new Vector3(-96f, 0, 84f), new Vector3(-96f, 0, 90f),
                                  new Vector3(-85f, 0, 95.5f), new Vector3(-78f, 0, 95.5f), new Vector3(-71f, 0, 95.5f) })
            Cabana(c, c.x < -95f ? Vector3.right : Vector3.back, Hex("f4f1ea"));
        Sign(new Vector3(-48.5f, 1.6f, 66f), Vector3.left, 4.2f, 1.3f, "Otter Lagoon",
             "Seasonal outdoor pool with hoops and mushroom fountains, open when the weather warms up. Private cabanas rent by the day at Splash Services.", Hex("2f8f45"), Color.white, 0f);
        for (int i = 0; i < 10; i++) Lounger(new Vector3(-52f, 0, 70f + i * 1.0f), Vector3.left);
        for (int i = 0; i < 8; i++) Lounger(new Vector3(-68f + i * 1.0f, 0, 91.5f), Vector3.back);
        foreach (var p in new[] { new Vector2(-102f, 52f), new Vector2(-105f, 70f), new Vector2(-103f, 95f), new Vector2(-80f, 103f), new Vector2(-70f, 104f), new Vector2(-70f, 38f) })
            Pine(new Vector3(p.x, -0.05f, p.y), 1.2f);
        Sign(new Vector3(-46f, 2.2f, LZ1 - 0.3f), Vector3.back, 2.6f, 0.6f, "Ropes course ↑", "10 Eagle Ridge, through the gate", Hex("2f4f3a"), Color.white);
        BuildRopesCourse();
    }

    static void BuildWaterParkSigns()
    {
        Board(new Vector3(-12f, 2.4f, HZ0 + 0.13f), Vector3.forward, 5.4f, 3.2f,
            "<b>Timber Falls Water Park</b>  84\u00b0F every day of the year\n" +
            "<b>Wave pool</b> Beaver Tail Bay \u00b7 <b>Lazy river</b> Lazy Loon River \u00b7 <b>Surf</b> Whitecap Surf Rider\n" +
            "<b>Water fort</b> Fort Timberline \u00b7 <b>Little kids</b> Hooting Hollow, Cub Creek\n" +
            "<b>Activity pool</b> Lily Pad Pass, Splash Hoops Cove\n" +
            "<b>Hot tubs</b> Pine Springs: all ages, and 21+\n" +
            "<b>Slides</b> Bobcat Blaster, Timber Twist, Birch Falls, Ridge Canyon Rapids, Slalom Racer, Lookout Towers\n" +
            "<b>Outdoors</b> Otter Lagoon (seasonal), out the west door\n\n" +
            "Life jackets strongly recommended under 48 in. No inflatables. Towels stay in the water park.", Hex("1f4f7a"));
    }

    // ------------------------------------------------------------------ slides

    static readonly Rect TowerStairs = new Rect(-3f, 81.5f, 2.8f, 5.8f);
    const float TowerX0 = -14f, TowerX1 = -3f, TowerZ0 = 80f, TowerZ1 = 87.3f;

    static void BuildSlides()
    {
        // the slide tower against the north wall: four switchbacks to 14 m, a big platform at each level,
        // and a strip along the south side joining it to the stair
        float[] levels = { 3.5f, 7f, 10.5f, 14f };
        for (int i = 0; i < 4; i++) Switchback("Slide tower", TowerStairs, i * 3.5f, 3.5f, i == 3);
        foreach (var y in levels)
        {
            S.Box(new Vector3(TowerX0, y - 0.25f, TowerZ0), new Vector3(TowerX1, y, TowerZ1), cWood);
            S.Box(new Vector3(TowerX1, y - 0.25f, TowerZ0), new Vector3(TowerStairs.xMax, y, TowerStairs.yMin), cWood);
            // the south rail, with a gap where Ridge Canyon Rapids (10.5 m) and the Slalom Racer lanes (7 m) leave
            if (y == 10.5f) { Railing(new Vector3(TowerX0, y, TowerZ0), new Vector3(-10f, y, TowerZ0)); Railing(new Vector3(-6f, y, TowerZ0), new Vector3(TowerStairs.xMax, y, TowerZ0)); }
            else if (y == 7f) Railing(new Vector3(TowerX0, y, TowerZ0), new Vector3(-2f, y, TowerZ0));
            else Railing(new Vector3(TowerX0, y, TowerZ0), new Vector3(TowerStairs.xMax, y, TowerZ0));
            Railing(new Vector3(TowerX0, y, TowerZ0), new Vector3(TowerX0, y, TowerZ1));
        }
        foreach (var px in new[] { TowerX0, -8.5f, TowerX1, TowerStairs.xMax })
            foreach (var pz in new[] { TowerZ0 + 0.3f, TowerZ1 })
                S.Cylinder(new Vector3(px, 0, pz), 0.25f, 15.2f, Hex("1f7a5a"), 8, false);
        // green steel cross bracing on the tower's west end
        for (int i = 0; i < 4; i++)
        {
            float y0 = i * 3.5f, y1 = y0 + 3.5f;
            D.Beam(new Vector3(TowerX0, y0 + 0.3f, TowerZ0 + 0.3f), new Vector3(TowerX0, y1 - 0.3f, TowerZ1), 0.1f, Hex("1f7a5a"));
            D.Beam(new Vector3(TowerX0, y0 + 0.3f, TowerZ1), new Vector3(TowerX0, y1 - 0.3f, TowerZ0 + 0.3f), 0.1f, Hex("1f7a5a"));
        }
        D.Pyramid(new Vector3(-6.5f, 16.8f, 83.6f), 15f, 8f, 2.4f, cRoofGreen, 0.4f);
        foreach (var px in new[] { TowerX0, TowerStairs.xMax }) foreach (var pz in new[] { TowerZ0, TowerZ1 }) D.Cylinder(new Vector3(px, 14f, pz), 0.12f, 2.8f, cWoodDark, 6, false);

        Color teal = Hex("37a9c8"), lightBlue = Hex("8fd0ea");
        // every slide route here was checked for clearance against the others, the bowl, the fort, the river and the walls

        // Bobcat Blaster: from the top, out through the north wall, round into the funnel bowl outside,
        // then back into the annex's landing pool
        Vector3 bowl = BobcatBowl;
        Tb.Lathe(bowl, BowlR, BowlH, cYellow, 32, true);
        Tb.Lathe(bowl, BowlR, new[] { BowlH[0] - 0.08f, BowlH[1] - 0.08f, BowlH[2] - 0.08f, BowlH[3] - 0.08f }, Hex("d9a514"), 32, false);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            D.Cylinder(bowl + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 4.5f, 0.22f, BowlH[1], cWhite, 8, false);
        }
        var drop = Spline(new[] { new Vector3(-12f, 14.4f, 86.6f), new Vector3(-13f, 14.1f, 91.5f), new Vector3(-22f, 13.6f, 96f), new Vector3(-29f, 12.8f, 100f),
                                  new Vector3(-28.5f, 11.6f, 107f), new Vector3(-22f, 10.6f, 111.5f), new Vector3(-17.6f, 9.4f, 111.2f) });
        var spin = new List<Vector3>();
        int sn = 90;
        float startA = Mathf.Atan2(111.2f - bowl.z, -17.6f - bowl.x);
        for (int i = 0; i <= sn; i++)
        {
            float f = i / (float)sn;
            float rr = Mathf.Lerp(5.4f, 1.2f, f);
            float a = startA + f * 2.4f * 2f * Mathf.PI;
            float yy = Mathf.Lerp(9.1f, 6.3f, f);
            spin.Add(new Vector3(bowl.x + Mathf.Cos(a) * rr, yy, bowl.z + Mathf.Sin(a) * rr));
        }
        var last = spin[spin.Count - 1];
        var exit = Spline(new[] { last, new Vector3(bowl.x, 5f, bowl.z - 0.4f), new Vector3(bowl.x + 3f, 3.4f, 106f), new Vector3(4f, 2.5f, 101f),
                                  new Vector3(14f, 1.6f, 96.5f), new Vector3(19f, 0.8f, 94.5f), new Vector3(23f, 0.25f, 93.5f) });
        BobcatRide(Join(drop, spin.ToArray(), exit), new Vector3(22f, 0.05f, 87.2f));
        SlideSign(new Vector3(-12f, 15.3f, 80.2f), "Bobcat Blaster", "Out through the wall, then round and round the funnel bowl. 42 in minimum, 250 lb max.");

        // Timber Twist: a green tube that loops a figure-eight outside, then comes back through the north wall into the river
        var twist = Spline(new[] { new Vector3(-5f, 10.9f, 86.6f), new Vector3(-4f, 10.5f, 91f), new Vector3(1f, 10f, 94.5f), new Vector3(7f, 9.5f, 92f),
                                   new Vector3(10.5f, 9f, 95.5f), new Vector3(7f, 8.5f, 99f), new Vector3(1f, 8f, 98.5f), new Vector3(-6f, 7.4f, 95.5f),
                                   new Vector3(-20f, 6.4f, 93.8f), new Vector3(-29f, 5.2f, 95f), new Vector3(-36f, 4.2f, 94f), new Vector3(-38.5f, 3.2f, 91f),
                                   new Vector3(-37f, 2.4f, 87f), new Vector3(-33.5f, 1.5f, 83f), new Vector3(-30.5f, 0.8f, 80.3f), new Vector3(-28.8f, 0.3f, 78.8f) });
        Ride("Timber Twist", twist, 0.7f, cGreen, Hex("9be15d"), 1f, 8f, new Vector3(-26f, 0.05f, 83.5f), cGreen);
        SlideSign(new Vector3(-4.6f, 11.8f, 80.2f), "Timber Twist", "A tube slide that loops a figure-eight outside. 48 in minimum, 250 lb max.");

        // Birch Falls: an open flume west along the outside of the north wall, down past the lagoon and into the river
        var birch = Spline(new[] { new Vector3(-13.5f, 7.3f, 86.6f), new Vector3(-15f, 6.9f, 90.5f), new Vector3(-28f, 6.1f, 90.3f), new Vector3(-39f, 5.3f, 90f),
                                   new Vector3(-44f, 4.5f, 87.5f), new Vector3(-44.8f, 3.5f, 80f), new Vector3(-41.5f, 2.2f, 74.5f), new Vector3(-36.5f, 1.0f, 72.5f),
                                   new Vector3(-33.6f, 0.3f, 71.5f) });
        Ride("Birch Falls", birch, 0.9f, cYellow, null, 0.6f, 8f, new Vector3(-39.5f, 0.05f, 66f), cYellow);
        SlideSign(new Vector3(-13.5f, 8.3f, 80.2f), "Birch Falls", "An open flume that swings outside and splashes into the river. 42 in minimum.");

        // Ridge Canyon Rapids: a wide blue raft trough, south over the river and the deck into the activity pool
        var canyon = Spline(new[] { new Vector3(-8f, 10.9f, 80.2f), new Vector3(-7f, 9.7f, 74f), new Vector3(-3f, 8.5f, 68f), new Vector3(-6f, 7.1f, 61f),
                                    new Vector3(-14f, 5.7f, 57.5f), new Vector3(-21f, 4.2f, 54f), new Vector3(-26.5f, 2.6f, 51f), new Vector3(-30f, 1.2f, 48f),
                                    new Vector3(-31f, 0.3f, 44f) });
        Ride("Ridge Canyon Rapids", canyon, 1.7f, Hex("2a7fd0"), null, 0.55f, 6.5f, new Vector3(-23f, 0.05f, 33f), Hex("1d4fa0"));
        SlideSign(new Vector3(-12.2f, 11.8f, 80.2f), "Ridge Canyon Rapids", "A family raft ride through the canyon. 42 in minimum, 250 lb max.");

        // Slalom Racer: two mat lanes, green and orange, swinging east and back into the fort's splash pool
        var lane = new[] { new Vector3(-1f, 7.3f, 80.6f), new Vector3(3f, 6.8f, 76f), new Vector3(6.5f, 6.1f, 70f), new Vector3(7f, 5.3f, 63f),
                           new Vector3(4f, 4.4f, 58f), new Vector3(0f, 3.2f, 54.5f), new Vector3(-1.5f, 1.8f, 50.5f), new Vector3(-1.5f, 0.3f, 46.5f) };
        var laneB = new Vector3[lane.Length];
        for (int i = 0; i < lane.Length; i++) laneB[i] = lane[i] + new Vector3(1.7f, 0, 0);
        Ride("Slalom Racer (green)", Spline(lane), 0.75f, cGreen, null, 0.7f, 9f, new Vector3(-4f, 0.05f, 50f), cGreen);
        Ride("Slalom Racer (orange)", Spline(laneB), 0.75f, cOrange, null, 0.7f, 9f, new Vector3(4.5f, 0.05f, 50f), cOrange);
        SlideSign(new Vector3(-6f, 8.3f, 80.2f), "Slalom Racer", "Race side by side on a mat through ski-slalom curves. 42 in minimum.");

        // Lookout Towers: two body slides from the top of the fort's west tower into the activity pool
        var look1 = Spline(new[] { new Vector3(-19.3f, 7f, 41.5f), new Vector3(-21.5f, 5.6f, 43f), new Vector3(-24.5f, 3.6f, 42.5f), new Vector3(-27f, 1.6f, 41f), new Vector3(-28.5f, 0.25f, 39f) });
        Ride("Lookout Towers (north)", look1, 0.6f, lightBlue, null, 1f, 7f, new Vector3(-23f, 0.05f, 46.5f), cGreen);
        var look2 = Spline(new[] { new Vector3(-19.3f, 7f, 38.5f), new Vector3(-21.5f, 5.4f, 37f), new Vector3(-24.5f, 3.2f, 35.5f), new Vector3(-27f, 1.4f, 33.5f), new Vector3(-28.5f, 0.25f, 31f) });
        Ride("Lookout Towers (south)", look2, 0.6f, teal, null, 1f, 7f, new Vector3(-23f, 0.05f, 28f), cRed);
        SlideSign(new Vector3(-16f, 7.9f, 36.8f), "Lookout Towers", "Two body slides from the top of the fort. 42 in minimum, 300 lb max.");

        // the height check post at the tower stairs
        float hx = TowerStairs.xMax + 0.6f, hz = TowerZ0 - 0.3f;
        D.Box(new Vector3(hx, 0, hz), new Vector3(hx + 0.2f, 1.6f, hz + 0.2f), cWhite);
        foreach (var inch in new[] { 42, 48, 52 })
        {
            float h = inch * 0.0254f;
            D.Box(new Vector3(hx - 0.1f, h - 0.02f, hz - 0.1f), new Vector3(hx + 0.5f, h + 0.02f, hz - 0.05f), inch == 48 ? cRed : inch == 42 ? cYellow : cGreen);
            Text("Height " + inch, Group("Signs"), new Vector3(hx + 0.8f, h, hz - 0.08f), Vector3.back, new Vector2(0.4f, 0.12f), 0.08f, inch + " in", cBlack);
        }
        Sign(new Vector3(4.5f, 2.4f, 79.6f), Vector3.back, 3.4f, 1.3f, "Slide tower", "Bobcat Blaster, Timber Twist, Birch Falls, Ridge Canyon Rapids and Slalom Racer. Check your height here first!", Hex("1d4fa0"), Color.white, 0f);
    }

    static readonly Vector3 BobcatBowl = new Vector3(-12f, 0f, 110f);
    static readonly float[] BowlR = { 6f, 4.5f, 2.4f, 1.0f }, BowlH = { 9f, 7.8f, 6.4f, 5.6f };

    static void BobcatRide(Vector3[] path, Vector3 exitAt)
    {
        // the bowl part is drawn by the lathe, so only draw the tube where the path is outside it
        var outside = new List<Vector3>();
        var parts = new List<Vector3[]>();
        Vector3 bowl = BobcatBowl;
        foreach (var p in path)
        {
            bool inBowl = new Vector2(p.x - bowl.x, p.z - bowl.z).magnitude < BowlR[0] - 0.4f && p.y > BowlH[3] - 0.5f;
            if (!inBowl) outside.Add(p);
            else if (outside.Count > 1) { parts.Add(outside.ToArray()); outside = new List<Vector3>(); }
            else outside.Clear();
        }
        if (outside.Count > 1) parts.Add(outside.ToArray());
        foreach (var part in parts)
        {
            Tb.Tube(part, 0.8f, cYellow, 14, 1f, Hex("f29a1f"));
            for (int i = 6; i < part.Length; i += 14)
                if (part[i].y - 0.8f > 1.2f) D.Cylinder(new Vector3(part[i].x, 0, part[i].z), 0.14f, part[i].y - 0.8f, cWhite, 6, false);
        }
        Ride("Bobcat Blaster", path, 0.8f, Color.white, null, 1f, 8.5f, exitAt, cYellow, false, 0f, false);
    }

    static void SlideSign(Vector3 at, string name, string rule)
        => Sign(at, Vector3.back, 2.6f, 0.9f, name, rule, Hex("1d4fa0"), Color.white);

    // ------------------------------------------------------------------ Lantern Quest

    static void BuildQuest()
    {
        // 8 the gem sluice stays in the Level 1 west wing
        BuildSluice();
        // 6 the quest hall, at the west end of the Level 2 lobby; every rune is hidden round the lobby
        const float qx0 = -45f, qx1 = -30f, qz0 = 0f, qz1 = CorZ0, qy = L2;
        Vector3 tree = new Vector3(-37.5f, qy, 5.5f);
        Venue("6", "Lantern Quest & Shadow Lantern", "An interactive quest through the whole lodge", qx0, qz0, qx1, qz1, qy, 'N', Hex("3a2a7a"), Hex("1c2240"));
        D.Box(new Vector3(qx0, qy + Ceil - 0.25f, qz0), new Vector3(qx1, qy + Ceil - 0.2f, qz1), Hex("12162b"));
        for (int i = 0; i < 10; i++)
        {
            Vector3 at = i < 6 ? new Vector3(-42.5f + i * 2.4f, qy, 1.2f) : new Vector3(i < 8 ? -43.8f : -31.2f, qy, i % 2 == 0 ? 7.5f : 9.2f);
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
        Counter(new Vector3(-43.7f, qy, 2.5f), new Vector3(-43.7f, qy, 6f), Hex("3a2a7a"));
        Board(new Vector3(qx0 + 0.15f, qy + 2.4f, 4.25f), Vector3.right, 3.4f, 1.2f, "<b>Wand counter</b>\nGet your lantern wand here: $22. Shadow Lantern unlocks the harder, darker quests for older kids and grown-ups.", Hex("2a1f55"));

        var grp = Group("Lantern Quest");
        var qgo = new GameObject("Quest");
        qgo.transform.SetParent(grp, false);
        var quest = Behaviour<LodgeQuest>(qgo);

        var spots = new (string name, Vector3 at, Vector3 face)[]
        {
            ("Rune of the Ancient Tree", new Vector3(-35.2f, L2 + 1.6f, 0.15f), Vector3.forward),     // the quest hall
            ("Rune of the Hearth", new Vector3(-9.1f, L2 + 1.2f, 23.15f), Vector3.back),             // the fireside hearth
            ("Rune of the Welcome", new Vector3(-6.5f, L2 + 0.55f, 10.13f), Vector3.back),           // the front desk
            ("Rune of the Moose", new Vector3(-25.85f, L2 + 1.6f, 18f), Vector3.right),            // Moose Hall Buffet
            ("Rune of the Cub", new Vector3(4.15f, L2 + 1.5f, 20f), Vector3.right),                  // Stuff-a-Cub Workshop
            ("Rune of the Snowdrift", new Vector3(-27.05f, L2 + 1.6f, 18.5f), Vector3.right),        // the west stairwell
            ("Rune of the Morning Bean", new Vector3(3.15f, L2 + 1.5f, 5.5f), Vector3.right),         // Trailhead Coffee
            ("Rune of the Sweet Tooth", new Vector3(21.85f, L2 + 1.5f, 20.5f), Vector3.left),        // Sugar Pine Candy Co.
            ("Rune of the Trading Post", new Vector3(13f, L2 + 1.6f, 24.45f), Vector3.back),         // Trading Post
            ("Rune of the Open Door", new Vector3(-10f, L2 + 1.6f, 0.15f), Vector3.forward),         // beside the lobby doors
            ("Rune of the Mountain Lift", new Vector3(-1.65f, L2 + 1.6f, 18.5f), Vector3.left),      // beside the elevator
            ("Rune of the Long Hall", new Vector3(29.85f, L2 + 1.6f, 8f), Vector3.left),             // the lobby's east end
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
            Board(new Vector3(-38f, L2 + 2.2f, 0.15f), Vector3.forward, 3.6f, 3.6f, "Lantern Quest", Hex("2a1f55")),
            Board(new Vector3(-30.15f, L2 + 2.2f, 5f), Vector3.left, 3.4f, 3.6f, "Lantern Quest", Hex("2a1f55")),
        };
        var reset = new GameObject("Start over");
        reset.transform.SetParent(grp, false);
        reset.transform.position = new Vector3(-33f, L2 + 1.2f, 0.15f);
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
