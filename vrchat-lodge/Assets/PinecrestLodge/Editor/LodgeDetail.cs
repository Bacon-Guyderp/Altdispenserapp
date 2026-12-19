using UnityEngine;

/// <summary>
/// Extra detail that breaks up the big boxes: timber trim, dormers and chimneys on the lodge, birches,
/// boulders, shrubs and lamps on the grounds, a beamed ceiling and chandeliers in the lobby, lanterns in
/// the hallways and a few more games in the arcade. All of it is decor (no colliders) unless noted.
/// </summary>
public static partial class LodgeWorldBuilder
{
    static readonly Color cBirch = Hex("ece8dc"), cBirchLeaf = Hex("8fb44f"), cShrub = Hex("3f6e34"), cAntler = Hex("e6d9bc");

    static void BuildDetails()
    {
        LodgeExterior();
        GroundsDetail();
        LobbyDetail();
        HallwayLanterns();
        ArcadeExtras();
        WaterParkDetail();
    }

    // ------------------------------------------------------------------ shape helpers

    /// <summary>A rounded lump (a canopy, a shrub or, with few sides, a boulder): a lathe from a flat
    /// bottom up to a point at the top. sq squashes the sides in or out.</summary>
    static void Blob(LodgeMesh m, Vector3 bottom, float r, float h, Color col, int sides = 10)
    {
        m.Lathe(bottom, new[] { r * 0.55f, r * 0.92f, r, r * 0.85f, r * 0.5f, 0.02f },
                new[] { 0f, h * 0.18f, h * 0.42f, h * 0.68f, h * 0.9f, h }, col, sides, false);
    }

    static void Boulder(LodgeMesh m, Vector3 at, float r, System.Random rnd)
    {
        Color c = Color.Lerp(cStone, cStoneDark, (float)rnd.NextDouble() * 0.7f);
        Blob(m, at + Vector3.down * 0.1f, r, r * (0.7f + (float)rnd.NextDouble() * 0.4f), c, 6 + rnd.Next(3));
    }

    static void Birch(Vector3 at, float s, System.Random rnd)
    {
        float h = 5.5f * s;
        D.Cylinder(at, 0.16f * s, h, cBirch, 7, false);
        // the dark marks on the bark
        for (int i = 0; i < 5; i++)
        {
            float y = (0.5f + i * 0.9f + (float)rnd.NextDouble() * 0.4f) * s;
            float a = (float)rnd.NextDouble() * 360f;
            D.Box(at + Quaternion.Euler(0, a, 0) * new Vector3(0, y, 0.15f * s), new Vector3(0.14f * s, 0.06f * s, 0.04f), cBlack, Quaternion.Euler(0, a, 0));
        }
        D.Beam(at + Vector3.up * h * 0.55f, at + new Vector3(0.9f * s, h * 0.8f, 0.3f * s), 0.07f * s, cBirch);
        Blob(D, at + Vector3.up * h * 0.55f, 1.6f * s, 3.4f * s, cBirchLeaf, 9);
        Blob(D, at + new Vector3(0.8f * s, h * 0.7f, 0.3f * s), 1.0f * s, 2.0f * s, Color.Lerp(cBirchLeaf, cPine, 0.3f), 8);
    }

    static void Shrub(Vector3 at, float r, System.Random rnd)
    {
        Color c = Color.Lerp(cShrub, cGreen, (float)rnd.NextDouble() * 0.4f);
        Blob(D, at, r, r * 1.2f, c, 8);
        Blob(D, at + new Vector3(r * 0.6f, 0, r * 0.3f), r * 0.7f, r * 0.9f, c * 0.9f, 7);
    }

    /// <summary>A lamp post with a lantern head.</summary>
    static void LampPost(Vector3 at, float h = 4f)
    {
        D.Cylinder(at, 0.22f, 0.4f, cBlack, 8, true);
        D.Cylinder(at, 0.08f, h, cBlack, 6, false);
        Lantern(at + Vector3.up * h, 0.45f);
    }

    /// <summary>A four-post lantern: dark frame, glowing glass, little hip roof. at is its bottom.</summary>
    static void Lantern(Vector3 at, float s)
    {
        D.Box(at + Vector3.up * 0.04f * s, new Vector3(s * 0.8f, 0.08f * s, s * 0.8f), cBlack, Quaternion.identity, true, true);
        G.Box(at + Vector3.up * 0.5f * s, new Vector3(s * 0.62f, 0.84f * s, s * 0.62f), Hex("ffd98a"), Quaternion.identity, true, true);
        foreach (var x in new[] { -1f, 1f })
            foreach (var z in new[] { -1f, 1f })
                D.Box(at + new Vector3(x * 0.34f * s, 0.5f * s, z * 0.34f * s), new Vector3(0.07f * s, 0.92f * s, 0.07f * s), cBlack, Quaternion.identity);
        D.Pyramid(at + Vector3.up * 0.92f * s, 0.8f * s, 0.8f * s, 0.35f * s, cBlack, 0.06f * s);
    }

    /// <summary>Timber trim round a window: lintel, sill, jambs and a cross of glazing bars.</summary>
    static void WindowTrim(Vector3 center, Vector3 outward, float w, float h)
    {
        var r = Quaternion.LookRotation(outward);
        Vector3 o = outward.normalized;
        D.Box(center + o * 0.04f + Vector3.up * (h * 0.5f + 0.08f), new Vector3(w + 0.4f, 0.18f, 0.1f), cWoodDark, r);
        D.Box(center + o * 0.08f + Vector3.down * (h * 0.5f + 0.06f), new Vector3(w + 0.3f, 0.12f, 0.2f), cTimber, r);
        foreach (var sx in new[] { -1f, 1f })
            D.Box(center + o * 0.04f + r * new Vector3(sx * (w * 0.5f + 0.07f), 0, 0), new Vector3(0.14f, h + 0.1f, 0.1f), cWoodDark, r);
        D.Box(center + o * 0.03f, new Vector3(0.06f, h, 0.04f), cWoodDark, r);
        D.Box(center + o * 0.03f + Vector3.up * h * 0.12f, new Vector3(w, 0.06f, 0.04f), cWoodDark, r);
    }

    /// <summary>A trim band along a wall face from a to b (x, z), between y0 and y1, standing out by depth.</summary>
    static void Band(Vector2 a, Vector2 b, Vector2 outward, float y0, float y1, float depth, Color col)
    {
        Vector2 d = b - a;
        if (d.magnitude < 0.05f) return;
        Vector2 mid = (a + b) * 0.5f + outward * (0.1f + depth * 0.5f);
        D.Box(V3(mid, (y0 + y1) * 0.5f), new Vector3(depth, y1 - y0, d.magnitude), col, Quaternion.LookRotation(V3(d.normalized, 0)));
    }

    // ------------------------------------------------------------------ the lodge exterior

    static void LodgeExterior()
    {
        // main building front: a fieldstone base where the lobby meets the ground, timber bands at each floor line
        Vector2 back = new Vector2(0, -1);
        Band(new Vector2(BX0, 0), new Vector2(-8.2f, 0), back, L2, L2 + 1.1f, 0.25f, cStone);
        Band(new Vector2(-2.8f, 0), new Vector2(BX1, 0), back, L2, L2 + 1.1f, 0.25f, cStone);
        Band(new Vector2(BX0, 0), new Vector2(BX1, 0), back, L2 + 1.1f, L2 + 1.25f, 0.3f, cStoneDark);
        foreach (var y in new[] { L3, L4, L4 + 5f })
            Band(new Vector2(BX0, 0), new Vector2(BX1, 0), back, y - 0.2f, y + 0.12f, 0.16f, cTimber);
        foreach (var y in new[] { L2, L3, L4 })
            for (float x = BX0 + 2f; x < BX1 - 2f; x += 3.6f)
            {
                if (y == L2 && x > -12f && x < 2f) continue;
                WindowTrim(new Vector3(x, y + 2.3f, -0.12f), Vector3.back, 1.4f, 2.2f);
            }

        // dormers on the front slope of the main roof (eaves y 20 at z -0.5, ridge y 25 at z 12.5)
        System.Func<float, float> RoofY = z => L4 + 5f + 5f * (z + 0.5f) / 13f;
        foreach (var xc in new[] { -39f, -31f, -23f, -15f, 6f, 14f, 22f })
        {
            float zf = 2.2f;
            S.Box(new Vector3(xc - 1.3f, RoofY(zf) - 0.6f, zf), new Vector3(xc + 1.3f, RoofY(zf) + 1.7f, zf + 3.6f), cWallWarm);
            G.Box(new Vector3(xc - 0.6f, RoofY(zf) + 0.1f, zf - 0.04f), new Vector3(xc + 0.6f, RoofY(zf) + 1.4f, zf - 0.01f), Hex("ffe6a8"));
            WindowTrim(new Vector3(xc, RoofY(zf) + 0.75f, zf - 0.1f), Vector3.back, 1.2f, 1.3f);
            D.Pyramid(new Vector3(xc, RoofY(zf) + 1.7f, zf + 1.8f), 2.6f, 3.6f, 1.3f, cRoofGreen, 0.3f);
        }
        // stone chimneys: one over the lobby hearth, two on the front slope, one at each wing bend
        StoneChimney(new Vector2(-7f, 24.2f), 1.4f, L4 + 5f, 25.5f);
        StoneChimney(new Vector2(-27f, 8f), 1.0f, L4 + 5f, 28f);
        StoneChimney(new Vector2(18.5f, 8f), 1.0f, L4 + 5f, 28f);
        foreach (var w in Wings)
            StoneChimney(w.line[1] + OuterNormal(w, (w.line[1] - w.line[0]).normalized) * ((WingOuter + WingInner) * 0.5f), 1.0f, L4 + 5f, 26f);
        // a cupola on the main ridge
        D.Box(new Vector3(-3.5f, 24.5f, 11f), new Vector3(-0.5f, 27f, 14f), cWallWarm);
        G.Box(new Vector3(-3.2f, 25.4f, 10.97f), new Vector3(-0.8f, 26.6f, 11f), Hex("ffe6a8"));
        D.Pyramid(new Vector3(-2f, 27f, 12.5f), 3f, 3f, 1.8f, cRoofGreen, 0.35f);
        D.Pipe(new Vector3(-2f, 28.7f, 12.5f), new Vector3(-2f, 30f, 12.5f), 0.04f, cBlack, 6);
        D.Box(new Vector3(-2f, 29.7f, 12.5f), new Vector3(1.0f, 0.04f, 0.04f), cBlack, Quaternion.identity);
        D.Box(new Vector3(-2f, 29.7f, 12.5f), new Vector3(0.04f, 0.04f, 1.0f), cBlack, Quaternion.identity);
    }

    static void StoneChimney(Vector2 c, float half, float from, float top)
    {
        S.Box(new Vector3(c.x - half, from - 0.5f, c.y - half), new Vector3(c.x + half, top, c.y + half), cStone);
        D.Box(new Vector3(c.x - half - 0.15f, top, c.y - half - 0.15f), new Vector3(c.x + half + 0.15f, top + 0.3f, c.y + half + 0.15f), cStoneDark);
        // stone courses
        for (float y = from + 1.2f; y < top - 0.3f; y += 1.4f)
            D.Box(new Vector3(c.x - half - 0.05f, y, c.y - half - 0.05f), new Vector3(c.x + half + 0.05f, y + 0.12f, c.y + half + 0.05f), cStoneDark);
        D.Cylinder(new Vector3(c.x, top + 0.3f, c.y), half * 0.4f, 0.5f, cBlack, 8, true);
    }

    // ------------------------------------------------------------------ the grounds

    static bool OpenGround(float x, float z)
    {
        if (x > -52 && x < 37 && z > -68 && z < 25) return false;
        if (WingDistance(x, z) < 16f || InBallrooms(x, z)) return false;
        if (x > DeckX0 - 8 && x < DeckX1 + 12 && z >= 25 && z < DeckZ1 + 16) return false;
        return true;
    }

    static void GroundsDetail()
    {
        var rnd = new System.Random(23);
        // birches, boulders and shrubs among the pines
        for (int i = 0; i < 200; i++)
        {
            float x = (float)(rnd.NextDouble() * 270 - 135), z = (float)(rnd.NextDouble() * 270 - 110);
            int kind = rnd.Next(10);
            if (!OpenGround(x, z)) continue;
            var p = new Vector3(x, z < 0 ? L2 - 0.05f : -0.05f, z);
            if (kind < 4) Birch(p, 0.8f + (float)rnd.NextDouble() * 0.5f, rnd);
            else if (kind < 7) Boulder(D, p, 0.6f + (float)rnd.NextDouble() * 1.2f, rnd);
            else Shrub(p, 0.6f + (float)rnd.NextDouble() * 0.5f, rnd);
        }

        float g = L2 - 0.02f;
        // lamp posts round the parking lot and along the drive to the doors
        for (float x = -44f; x <= 34f; x += 13f)
        {
            LampPost(new Vector3(x, g, -63f));
            if (x < -17f || x > 7f) LampPost(new Vector3(x, g, -13.2f));   // keep the drive to the doors clear
        }
        for (float z = -10f; z < 0f; z += 4.5f)
        {
            LampPost(new Vector3(-16.8f, g, z), 3.4f);
            LampPost(new Vector3(6.8f, g, z), 3.4f);
        }
        // parking islands with a shrub and a lamp in each
        for (int i = 0; i < 3; i++)
        {
            float x = new[] { -32f, -19f, 8f }[i];
            S.Box(new Vector3(x - 1.2f, g, -40f), new Vector3(x + 1.2f, g + 0.18f, -34f), cConcrete);
            D.Floor(x - 1.05f, -39.85f, x + 1.05f, -34.15f, g + 0.19f, cGrass);
            Shrub(new Vector3(x - 0.3f, g + 0.18f, -38.4f), 0.6f, rnd);
            Shrub(new Vector3(x, g + 0.18f, -35.4f), 0.55f, rnd);
            LampPost(new Vector3(x, g + 0.18f, -37f), 4.6f);
        }
        // stone planters with shrubs by the porte-cochere, and benches facing the drive
        foreach (var x in new[] { -13.4f, 2.4f })
        {
            S.Box(new Vector3(x - 1f, g, -6f), new Vector3(x + 1f, g + 0.7f, -2f), cStone);
            D.Box(new Vector3(x - 1.08f, g + 0.7f, -6.08f), new Vector3(x + 1.08f, g + 0.82f, -1.92f), cStoneDark);
            D.Floor(x - 0.9f, -5.9f, x + 0.9f, -2.1f, g + 0.83f, Hex("4a3324"));
            Shrub(new Vector3(x - 0.3f, g + 0.83f, -5f), 0.55f, rnd);
            Shrub(new Vector3(x + 0.2f, g + 0.83f, -3f), 0.5f, rnd);
            Bench(new Vector3(x, g, -7.4f), Vector3.back);
        }
        // three flagpoles by the welcome sign
        for (int i = 0; i < 3; i++)
        {
            var p = new Vector3(-30f + i * 2.4f, g, -12f);
            D.Cylinder(p, 0.35f, 0.3f, cConcrete, 8, true);
            D.Cylinder(p, 0.06f, 9f, cMetal, 6, false);
            D.Lathe(p + Vector3.up * 9f, new[] { 0.12f, 0.01f }, new[] { 0f, 0.15f }, cYellow, 6, false);
            Color[] flag = { cPineDark, Hex("f3d9a6"), cBlue };
            D.Box(p + new Vector3(0.8f, 8.2f, 0), new Vector3(1.5f, 1.0f, 0.03f), flag[i], Quaternion.identity, true, true);
        }
        // boulders and a split-rail fence along the front of the hillside wall
        for (float x = -130f; x < 130f; x += 8f + (float)rnd.NextDouble() * 6f)
        {
            if (x > -50f && x < 36f) continue;
            Boulder(D, new Vector3(x, L2 - 0.05f, -1.8f - (float)rnd.NextDouble()), 0.5f + (float)rnd.NextDouble() * 0.6f, rnd);
        }
        SplitRail(new Vector3(-45f, g, -64.5f), new Vector3(35f, g, -64.5f));
        SplitRail(new Vector3(-47f, g, -62f), new Vector3(-47f, g, -16f));
        SplitRail(new Vector3(37f, g, -62f), new Vector3(37f, g, -16f));
    }

    static void Bench(Vector3 at, Vector3 facing)
    {
        var r = Quaternion.LookRotation(facing);
        foreach (var sx in new[] { -0.7f, 0.7f })
            LBox(D, at, r, new Vector3(sx, 0.22f, 0), new Vector3(0.08f, 0.44f, 0.45f), cBlack);
        LBox(S, at, r, new Vector3(0, 0.47f, 0), new Vector3(1.7f, 0.07f, 0.45f), cTimber);
        LBox(D, at, r, new Vector3(0, 0.85f, -0.22f), new Vector3(1.7f, 0.35f, 0.06f), cTimber);
    }

    static void SplitRail(Vector3 a, Vector3 b)
    {
        float len = Vector3.Distance(a, b);
        int n = Mathf.Max(1, Mathf.RoundToInt(len / 3f));
        for (int i = 0; i <= n; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / (float)n);
            D.Cylinder(p, 0.09f, 1.1f, cWoodDark, 6, true);
            if (i == n) continue;
            Vector3 q = Vector3.Lerp(a, b, (i + 1) / (float)n);
            D.Pipe(p + Vector3.up * 0.45f, q + Vector3.up * 0.45f, 0.06f, cLog, 6);
            D.Pipe(p + Vector3.up * 0.9f, q + Vector3.up * 0.9f, 0.06f, cLog, 6);
        }
    }

    // ------------------------------------------------------------------ the lobby

    static void LobbyDetail()
    {
        float top = L2 + Ceil;
        // exposed log beams under the ceiling, with knee braces where they meet the posts
        foreach (var z in new[] { 1.6f, 5.4f, 9.2f, 15.6f, 20.8f })
            D.Pipe(new Vector3(-11.8f, top - 0.25f, z), new Vector3(2.8f, top - 0.25f, z), 0.2f, cLog, 8);
        foreach (var x in new[] { -11.8f, 2.8f })
            foreach (var z in new[] { 5.4f, 15.6f })
            {
                if (x > 0f && z < 8f) continue;   // the coffee shop wall
                D.Cylinder(new Vector3(x, L2, z), 0.25f, Ceil, cLog, 8, false);
                D.Beam(new Vector3(x, top - 1.1f, z), new Vector3(x + (x < 0 ? 1f : -1f), top - 0.25f, z), 0.12f, cLog);
            }
        // two antler-ring chandeliers
        Chandelier(new Vector3(-6.5f, top, 7f), 1.3f);
        Chandelier(new Vector3(-6.5f, top, 17.5f), 1.1f);
        // rugs: one inside the doors, a big one round the hearth
        D.Floor(-8f, 0.3f, -3f, 4.2f, L2 + 0.012f, Hex("2f4f3a"));
        D.Floor(-7.7f, 0.6f, -3.3f, 3.9f, L2 + 0.014f, Hex("41664c"));
        D.Floor(-10.6f, 15.2f, -3.4f, 22.7f, L2 + 0.012f, Hex("7a3b22"));
        D.Floor(-10.2f, 15.6f, -3.8f, 22.3f, L2 + 0.014f, Hex("a5662f"));
        D.Floor(-9.6f, 16.2f, -4.4f, 21.7f, L2 + 0.016f, Hex("8a4626"));
        // a low coffee table and a log basket by the hearth
        S.Box(new Vector3(-8.4f, L2, 17.6f), new Vector3(-5.6f, L2 + 0.42f, 18.6f), cWoodDark);
        for (int i = 0; i < 4; i++)
            D.Pipe(new Vector3(-4.1f, L2 + 0.15f + (i / 2) * 0.22f, 22.4f + (i % 2) * 0.24f), new Vector3(-3.3f, L2 + 0.15f + (i / 2) * 0.22f, 22.4f + (i % 2) * 0.24f), 0.1f, cLog, 6);
        // potted trees inside the doors and by the desk
        var rnd = new System.Random(31);
        foreach (var p in new[] { new Vector2(-8.9f, 0.8f), new Vector2(-2.1f, 0.8f), new Vector2(-10.6f, 10.4f), new Vector2(-2.4f, 10.4f) })
            PottedPlant(new Vector3(p.x, L2, p.y), rnd);
        // lanterns either side of the doors, outside
        foreach (var x in new[] { -8.8f, -2.2f })
        {
            D.Box(new Vector3(x - 0.08f, L2 + 2.2f, -0.35f), new Vector3(x + 0.08f, L2 + 2.32f, -0.1f), cBlack);
            Lantern(new Vector3(x, L2 + 1.75f, -0.42f), 0.5f);
        }
        // a mounted moose silhouette over the hearth sign
        MooseHead(new Vector3(-7f, L2 + 4.2f, 23.15f));
    }

    static void Chandelier(Vector3 ceiling, float r)
    {
        Vector3 c = ceiling + Vector3.down * 1.05f;
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f;
            D.Beam(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r * 0.9f, ceiling + Vector3.down * 0.2f, 0.03f, cBlack);
        }
        D.Cylinder(ceiling + Vector3.down * 0.25f, 0.2f, 0.25f, cBlack, 8, true);
        D.Lathe(c, new[] { r, r, r * 0.9f, r * 0.9f }, new[] { 0f, 0.14f, 0.14f, 0f }, cWoodDark, 16, false);
        // antler tines round the ring, and candle glows between them
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f, b = a + Mathf.PI / 8f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), e = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
            Vector3 root = c + d * r + Vector3.up * 0.1f;
            Vector3 tip = root + d * 0.35f + Vector3.up * 0.5f;
            D.Pipe(root, tip, 0.035f, cAntler, 5);
            D.Pipe(root + (tip - root) * 0.5f, root + (tip - root) * 0.5f + e * 0.2f + Vector3.up * 0.2f, 0.025f, cAntler, 5);
            D.Cylinder(c + e * r * 0.95f + Vector3.up * 0.14f, 0.04f, 0.18f, cWhite, 6, true);
            G.Box(c + e * r * 0.95f + Vector3.up * 0.38f, new Vector3(0.06f, 0.12f, 0.06f), Hex("ffd27a"), Quaternion.identity, true, true);
        }
        G.Lathe(c + Vector3.down * 0.3f, new[] { 0.03f, 0.16f, 0.13f, 0.03f }, new[] { 0f, 0.08f, 0.22f, 0.3f }, Hex("ffe2a8"), 8, false);
    }

    static void PottedPlant(Vector3 at, System.Random rnd)
    {
        D.Lathe(at, new[] { 0.28f, 0.38f, 0.38f }, new[] { 0f, 0.6f, 0.62f }, Hex("6b4a33"), 10, false);
        D.Disc(at + Vector3.up * 0.58f, 0.34f, Hex("3a2a1c"), 10);
        D.Cylinder(at + Vector3.up * 0.58f, 0.05f, 0.7f, cBark, 5, false);
        Blob(D, at + Vector3.up * 1.0f, 0.55f, 1.1f, Color.Lerp(cShrub, cGreen, (float)rnd.NextDouble() * 0.5f), 9);
    }

    static void MooseHead(Vector3 wall)
    {
        D.Box(wall + new Vector3(0, 0, -0.05f), new Vector3(1.0f, 0.8f, 0.1f), cWoodDark, Quaternion.identity);
        D.Box(wall + new Vector3(0, -0.1f, -0.3f), new Vector3(0.5f, 0.55f, 0.45f), Hex("4a2f1c"), Quaternion.identity);
        D.Box(wall + new Vector3(0, -0.3f, -0.62f), new Vector3(0.36f, 0.32f, 0.35f), Hex("3d2616"), Quaternion.identity);
        foreach (var sx in new[] { -1f, 1f })
        {
            Vector3 root = wall + new Vector3(sx * 0.25f, 0.15f, -0.3f);
            D.Box(root + new Vector3(sx * 0.45f, 0.25f, 0), new Vector3(0.75f, 0.08f, 0.35f), cAntler, Quaternion.Euler(0, 0, sx * 20f));
            for (int i = 0; i < 3; i++)
                D.Pipe(root + new Vector3(sx * (0.35f + i * 0.2f), 0.3f + i * 0.07f, 0), root + new Vector3(sx * (0.4f + i * 0.25f), 0.65f + i * 0.05f, 0), 0.03f, cAntler, 5);
        }
    }

    // ------------------------------------------------------------------ hallways and arcade

    static void HallwayLanterns()
    {
        foreach (var y in new[] { L1, L3, L4 })
        {
            for (float x = -40f; x <= 25f; x += 5f)
            {
                Vector3 hang = new Vector3(x, y + Ceil, 12.5f);
                D.Pipe(hang, hang + Vector3.down * 0.6f, 0.02f, cBlack, 4);
                Lantern(hang + Vector3.down * 1.0f, 0.42f);
            }
            // a runner down the middle of the hallway
            D.Floor(-44.8f, 11.9f, 29.8f, 13.1f, y + 0.012f, y == L1 ? Hex("3d5566") : Hex("4f2420"));
            D.Floor(-44.8f, 12.05f, 29.8f, 12.95f, y + 0.014f, y == L1 ? Hex("54707f") : Hex("6b3329"));
        }
    }

    static void ArcadeExtras()
    {
        var rnd = new System.Random(41);
        // air hockey
        S.Box(new Vector3(-9.7f, L1, 3.3f), new Vector3(-8.3f, L1 + 0.8f, 5.7f), cBlack);
        G.Box(new Vector3(-9.6f, L1 + 0.8f, 3.4f), new Vector3(-8.4f, L1 + 0.83f, 5.6f), Hex("bfe8ff"));
        foreach (var x in new[] { -9.68f, -8.32f })
            D.Box(new Vector3(x - 0.04f, L1 + 0.8f, 3.3f), new Vector3(x + 0.04f, L1 + 0.92f, 5.7f), cRed);
        D.Box(new Vector3(-9.7f, L1 + 0.8f, 4.48f), new Vector3(-8.3f, L1 + 0.835f, 4.52f), cRed);
        foreach (var z in new[] { 3.6f, 5.4f }) D.Cylinder(new Vector3(-9f, L1 + 0.83f, z), 0.12f, 0.08f, cYellow, 10, true);
        // two claw machines
        for (int i = 0; i < 2; i++)
        {
            float x0 = -12f + i * 1.3f;
            S.Box(new Vector3(x0, L1, 8.6f), new Vector3(x0 + 1.2f, L1 + 0.9f, 9.7f), i == 0 ? cRed : cBlue);
            G.Box(new Vector3(x0 + 0.05f, L1 + 0.9f, 8.65f), new Vector3(x0 + 1.15f, L1 + 2.0f, 9.65f), Hex("e9f6ff"));
            S.Box(new Vector3(x0, L1 + 2.0f, 8.6f), new Vector3(x0 + 1.2f, L1 + 2.35f, 9.7f), cYellow);
            for (int k = 0; k < 6; k++)
                D.Box(new Vector3(x0 + 0.2f + (k % 3) * 0.3f, L1 + 0.92f, 8.85f + (k / 3) * 0.4f), new Vector3(x0 + 0.42f + (k % 3) * 0.3f, L1 + 1.12f, 9.07f + (k / 3) * 0.4f),
                      new[] { Hex("f6b7c9"), cYellow, Hex("9dff57"), cOrange, Hex("37c8ff"), cWhite }[rnd.Next(6)]);
            D.Pipe(new Vector3(x0 + 0.6f, L1 + 2.0f, 9.15f), new Vector3(x0 + 0.6f, L1 + 1.6f, 9.15f), 0.02f, cMetal, 4);
            D.Cone(new Vector3(x0 + 0.6f, L1 + 1.45f, 9.15f), 0.12f, 0.15f, cMetal, 6);
        }
        // two basketball lanes against the west wall
        foreach (var z0 in new[] { 7.4f, 8.6f })
        {
            S.Box(new Vector3(-30.9f, L1, z0), new Vector3(-28.4f, L1 + 0.9f, z0 + 0.9f), Hex("5b3fa0"));
            D.Floor(-30.8f, z0 + 0.08f, -28.6f, z0 + 0.82f, L1 + 0.91f, Hex("c98a4a"));
            D.Box(new Vector3(-30.98f, L1 + 0.9f, z0), new Vector3(-30.9f, L1 + 3.1f, z0 + 0.9f), cWhite);
            G.Box(new Vector3(-30.9f, L1 + 2.6f, z0 + 0.15f), new Vector3(-30.86f, L1 + 3.0f, z0 + 0.75f), Hex("ff4fa8"));
            D.Lathe(new Vector3(-30.6f, L1 + 2.3f, z0 + 0.45f), new[] { 0.2f, 0.2f }, new[] { 0f, 0.04f }, cOrange, 10, false);
            D.Lathe(new Vector3(-30.6f, L1 + 2.0f, z0 + 0.45f), new[] { 0.12f, 0.2f }, new[] { 0f, 0.3f }, cWhite, 8, false);
            for (int k = 0; k < 3; k++)
                D.Cylinder(new Vector3(-29.2f + k * 0.0f, L1 + 0.91f, z0 + 0.2f + k * 0.25f), 0.11f, 0.22f, cOrange, 8, true);
        }
    }

    // ------------------------------------------------------------------ the water park

    static void Fern(Vector3 at, float s, System.Random rnd)
    {
        Color c = Color.Lerp(cShrub, Hex("6fa84a"), (float)rnd.NextDouble());
        float a0 = (float)rnd.NextDouble() * 6.28f;
        for (int i = 0; i < 7; i++)
        {
            float a = a0 + i * 0.9f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Vector3 mid = at + d * 0.35f * s + Vector3.up * 0.45f * s, tip = at + d * 0.8f * s + Vector3.up * 0.3f * s;
            D.Beam(at, mid, 0.07f * s, c);
            D.Beam(mid, tip, 0.05f * s, c);
        }
    }

    static void Umbrella(Vector3 table, Color a, Color b)
    {
        D.Cylinder(table + Vector3.up * 0.78f, 0.035f, 1.6f, cWhite, 5, false);
        for (int i = 0; i < 8; i++)
        {
            float t0 = i * Mathf.PI / 4f, t1 = (i + 1) * Mathf.PI / 4f;
            Vector3 tip = table + Vector3.up * 2.75f;
            Vector3 p0 = table + new Vector3(Mathf.Cos(t0) * 1.3f, 2.2f, Mathf.Sin(t0) * 1.3f), p1 = table + new Vector3(Mathf.Cos(t1) * 1.3f, 2.2f, Mathf.Sin(t1) * 1.3f);
            Color c = (i & 1) == 0 ? a : b;
            D.Tri(tip, p0, p1, c, Vector3.up);
            D.Tri(tip, p0, p1, c * 0.8f, Vector3.down);
        }
    }

    static void LifeguardChair(Vector3 at, Vector3 facing)
    {
        var r = Quaternion.LookRotation(facing);
        foreach (var sx in new[] { -0.4f, 0.4f })
            foreach (var sz in new[] { -0.45f, 0.35f })
                LBox(S, at, r, new Vector3(sx, 0.85f, sz), new Vector3(0.09f, 1.7f, 0.09f), cWhite);
        for (int k = 0; k < 4; k++)
            LBox(D, at, r, new Vector3(0, 0.3f + k * 0.4f, 0.4f), new Vector3(0.75f, 0.05f, 0.14f), cWhite);
        LBox(S, at, r, new Vector3(0, 1.75f, -0.05f), new Vector3(0.95f, 0.1f, 1.0f), cRed);
        LBox(D, at, r, new Vector3(0, 2.2f, -0.5f), new Vector3(0.95f, 0.8f, 0.08f), cRed);
        LBox(D, at, r, new Vector3(0, 2.0f, -0.05f), new Vector3(0.06f, 0.5f, 0.06f), cWhite);
        D.Pyramid(at + Vector3.up * 2.95f, 1.1f, 1.1f, 0.35f, cWhite, 0.15f);
        LBox(D, at, r, new Vector3(0, 2.9f, -0.05f), new Vector3(0.05f, 0.4f, 0.05f), cWhite);
        LBox(G, at, r, new Vector3(0, 1.2f, 0.55f), new Vector3(0.6f, 0.12f, 0.02f), Hex("ffffff"));
    }

    static void WaterParkDetail()
    {
        var rnd = new System.Random(53);
        // rocks and ferns round the pine planters
        foreach (var p in new[] { new Vector2(-40f, 50.5f), new Vector2(25.2f, 26.4f), new Vector2(13.5f, 55f), new Vector2(-39.5f, 79f), new Vector2(12.5f, 72f), new Vector2(53f, 58.5f) })
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f + (float)rnd.NextDouble() * 0.4f;
                Vector2 q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 1.35f;
                if (q.x < HX0 + 0.4f || q.y < HZ0 + 0.4f || (q.x > HX1 - 0.4f && q.y < AZ0)) continue;
                if (i % 2 == 0) Boulder(D, new Vector3(q.x, 0f, q.y), 0.3f + (float)rnd.NextDouble() * 0.15f, rnd);
                else Fern(new Vector3(q.x, 0f, q.y), 0.7f, rnd);
            }
        // umbrellas over the fort's cafe tables
        int n = 0;
        foreach (var x in new[] { -20.5f, -17.5f, -11f, -8f, -5f })
            Umbrella(new Vector3(x, 0, 26.2f), (n++ & 1) == 0 ? cRed : Hex("2f8f6a"), cWhite);
        // lifeguard stands at the wave pool
        LifeguardChair(new Vector3(11.3f, 0, 67f), Vector3.right);
        LifeguardChair(new Vector3(47f, 0, 73f), Vector3.left);
    }
}
