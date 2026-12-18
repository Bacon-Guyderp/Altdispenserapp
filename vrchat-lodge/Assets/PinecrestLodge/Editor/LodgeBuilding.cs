#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VRC.SDK3.Components;

/// <summary>
/// The lodge building, laid out after the resort map: four floors. Level 1 runs along the south side
/// of the water park and holds every attraction; Levels 2 to 4 sit above it. Each place keeps the spot
/// it has on the map:
///
///   Level 1 (y 0):  west wing: gem sluice (8) and the Lantern Quest hall (6) | Evergreen meeting room (21) |
///                   west stairs | restrooms | creamery (11) | pizzeria (9) | elevator | Splash Services (2)
///                   and the water park doors | swim shop (17) / Stuff-a-Cub (19) | lockers | east stairs |
///                   bowling (4) and arcade (5) either side of the grand stair | mini golf (7) | east wing.
///   Level 2 (y 5):  the lobby. Front desk (1), buffet (12), market (15), fireside hearth, coffee (14),
///                   candy (18), trading post (20), grill (13); conference center in the west wing,
///                   sample suites in the east wing.
///   Level 3 (y 10) and Level 4 (y 15): guest suite wings.
/// </summary>
public static partial class LodgeWorldBuilder
{
    static int venueCount, suiteCount;

    // building extents
    const float BX0 = -45f, BX1 = 30f, BZ0 = 0f, BZ1 = 25f;       // the main building over the water park's south side
    const float WX0 = -75f, EX1 = 66f, WZ1 = 22f;                 // guest/conference wings
    const float CorZ0 = 11f, CorZ1 = 14f;                         // wing corridors line up with the Level 1 hallway
    const float Ceil = 4.7f;                                      // ceiling height on each level

    // stairwells (switchback, enter and leave on their south side) and the elevator
    static readonly Rect StairW = new Rect(-30f, 15.5f, 2.8f, 5.8f), StairE = new Rect(24f, 15.5f, 2.8f, 5.8f);
    static readonly Rect GrandStair = new Rect(-1.5f, 2f, 3f, 9f);
    static readonly Rect Elevator = new Rect(-1.5f, 17f, 3f, 3f);

    // ------------------------------------------------------------------ grounds

    static void BuildGrounds()
    {
        // back (north) lawn at Level 1, around the water park's deck grid
        S.Floor(-140, 25, DeckX0, 170, -0.05f, cGrass);
        S.Floor(DeckX1, 25, 140, 170, -0.05f, cGrass);
        S.Floor(DeckX0, DeckZ1, DeckX1, 170, -0.05f, cGrass);
        S.Floor(-140, 0, 140, 25, -0.05f, cGrass);
        // the front hillside: the lodge entrance is a floor up, at the lobby (Level 2)
        S.Floor(-140, -110, 140, 0, L2 - 0.05f, cGrass);
        S.Box(new Vector3(-140, -0.05f, -0.6f), new Vector3(140, L2 - 0.05f, 0f), cStoneDark);
        // drive, parking and the porte-cochere
        S.Floor(-45, -62, 35, -14, L2 - 0.02f, cAsphalt);
        S.Floor(-16, -14, 6, 0, L2 - 0.02f, cAsphalt);
        for (int i = 0; i < 14; i++)
        {
            float x = -42f + i * 5.5f;
            D.Floor(x, -60f, x + 0.12f, -50f, L2 - 0.01f, cWhite);
            D.Floor(x, -26f, x + 0.12f, -16f, L2 - 0.01f, cWhite);
        }
        D.Floor(-45, -62, 35, -61.8f, L2 - 0.01f, cWhite);
        // porte-cochere: stone pillars and a timber gable
        foreach (var x in new[] { -10.5f, -0.5f })
            foreach (var z in new[] { -9f, -1.2f })
            {
                S.Box(new Vector3(x - 0.5f, L2, z - 0.5f), new Vector3(x + 0.5f, L2 + 1.4f, z + 0.5f), cStone);
                S.Box(new Vector3(x - 0.25f, L2 + 1.4f, z - 0.25f), new Vector3(x + 0.25f, L2 + 5f, z + 0.25f), cLog);
            }
        D.Box(new Vector3(-11.5f, L2 + 5f, -10f), new Vector3(0.5f, L2 + 5.4f, 0f), cTimber);
        D.Gable(-11.8f, -10.4f, 0.8f, 0.2f, L2 + 5.4f, 2.6f, cRoofGreen, cTimber);
        Sign(new Vector3(-5.5f, L2 + 6.6f, -10.5f), Vector3.back, 7f, 1.3f, "Pinecrest Hollow Lodge", "Northwoods resort & indoor water park", Hex("3b2412"), Hex("f3d9a6"));
        Sign(new Vector3(-24f, L2 + 2.2f, -14.5f), Vector3.back, 5f, 2.2f, "Welcome, explorers!",
             "Lobby and check-in straight ahead\nDay-pass guests: Splash Services, Level 1\nThe lodge is cashless: your wristband is your wallet", cWoodDark, Hex("f3d9a6"), L2);
        // forest round the lodge
        var rnd = new System.Random(7);
        for (int i = 0; i < 160; i++)
        {
            float x = (float)(rnd.NextDouble() * 270 - 135), z = (float)(rnd.NextDouble() * 270 - 110);
            if (x > -80 && x < 80 && z > -66 && z < 25) continue;
            if (x > DeckX0 - 8 && x < DeckX1 + 12 && z >= 25 && z < DeckZ1 + 16) continue;   // the water park, its lagoon and the Bobcat bowl
            Pine(new Vector3(x, z < 0 ? L2 - 0.05f : -0.05f, z), 0.8f + (float)rnd.NextDouble() * 0.9f);
        }
        foreach (var p in new[] { new Vector2(-48, -10), new Vector2(38, -10), new Vector2(-30, -8), new Vector2(18, -8), new Vector2(-60, -30), new Vector2(50, -30) })
            Pine(new Vector3(p.x, L2 - 0.05f, p.y), 1.1f);
    }

    /// <summary>A Northwoods pine: trunk and three stacked cones.</summary>
    static void Pine(Vector3 at, float s, LodgeMesh into = null)
    {
        var m = into ?? D;
        m.Cylinder(at, 0.25f * s, 1.6f * s, cBark, 6, false);
        m.Cone(at + Vector3.up * 1.2f * s, 2.6f * s, 3.4f * s, cPineDark, 8);
        m.Cone(at + Vector3.up * 2.9f * s, 2.0f * s, 3.0f * s, cPine, 8);
        m.Cone(at + Vector3.up * 4.4f * s, 1.3f * s, 2.6f * s, cPine, 8);
    }

    // ------------------------------------------------------------------ the building shell

    static void BuildLodge()
    {
        // floors (with holes for the stairs)
        var holesL2 = new List<Rect> { GrandStair, StairW, StairE };
        var holesUpper = new List<Rect> { StairW, StairE };
        Slab(BX0, BZ0, BX1, BZ1, L1, null, cTile);
        Slab(BX0, BZ0, BX1, BZ1, L2, holesL2, cCarpet);
        Slab(BX0, BZ0, BX1, BZ1, L3, holesUpper, cCarpet2);
        Slab(BX0, BZ0, BX1, BZ1, L4, holesUpper, cCarpet2);
        Slab(BX0, BZ0, BX1, BZ1, L4 + 5f, null, cRoof);
        foreach (var y in new[] { L1, L2, L3, L4, L4 + 5f })
        {
            Color f = y == L1 ? cTile : y == L2 ? cCarpet : y == L4 + 5f ? cRoof : cCarpet2;
            Slab(WX0, 0, BX0, WZ1, y, null, f);
            Slab(BX1, 0, EX1, WZ1, y, null, f);
        }
        // a low green parapet and gables on the roof
        S.Gable(WX0, -0.5f, EX1, WZ1 + 0.5f, L4 + 5f, 4f, cRoofGreen, cTimber);

        // outer walls, per level
        foreach (var y in new[] { L1, L2, L3, L4 })
        {
            float top = y + 5f;
            // south face: the lobby doors are on Level 2
            if (y == L2)
            {
                S.Wall(WX0, 0, -8f, 0, y, top, cWallWarm);
                S.Wall(-3f, 0, EX1, 0, y, top, cWallWarm);
                S.Wall(-8f, 0, -3f, 0, y + 3f, top, cWallWarm);
                D.Box(new Vector3(-8f, y, -0.12f), new Vector3(-3f, y + 0.08f, 0.12f), cStoneDark);
            }
            else S.Wall(WX0, 0, EX1, 0, y, top, cWallWarm);
            // wing ends and wing backs
            S.Wall(WX0, 0, WX0, WZ1, y, top, cWallWarm);
            S.Wall(EX1, 0, EX1, WZ1, y, top, cWallWarm);
            S.Wall(WX0, WZ1, BX0, WZ1, y, top, cWallWarm);
            S.Wall(BX1, WZ1, EX1, WZ1, y, top, cWallWarm);
            S.Wall(BX0, WZ1, BX0, BZ1, y, top, cWallWarm);
            S.Wall(BX1, WZ1, BX1, BZ1, y, top, cWallWarm);
            // where the wings meet the main building: open corridors
            foreach (var x in new[] { BX0, BX1 })
            {
                S.Wall(x, 0, x, CorZ0, y, top, cWall);
                S.Wall(x, CorZ1, x, WZ1, y, top, cWall);
                S.Wall(x, CorZ0, x, CorZ1, y + 3f, top, cWall);
            }
            // windows along the outside: lit panes on the walls
            for (float x = WX0 + 2f; x < EX1 - 2f; x += 3.6f)
            {
                if (y == L2 && x > -12f && x < 2f) continue;
                if (y == L1) continue;   // Level 1's front is underground
                G.Box(new Vector3(x - 0.7f, y + 1.2f, -0.13f), new Vector3(x + 0.7f, y + 3.4f, -0.11f), Hex("ffe6a8"));
                G.Box(new Vector3(x - 0.7f, y + 1.2f, WZ1 + 0.11f), new Vector3(x + 0.7f, y + 3.4f, WZ1 + 0.13f), Hex("ffe6a8"));
            }
            // log-cabin corner posts
            foreach (var x in new[] { WX0, BX0, BX1, EX1 })
                D.Cylinder(new Vector3(x, y, -0.2f), 0.35f, 5f, cLog, 8, false);
        }
        // lobby entrance: glass doors, timber frame
        D.Box(new Vector3(-8.2f, L2, -0.15f), new Vector3(-2.8f, L2 + 3.2f, -0.05f), cWoodDark);
        G.Box(new Vector3(-7.9f, L2, -0.2f), new Vector3(-5.6f, L2 + 2.9f, -0.16f), cGlass);
        G.Box(new Vector3(-5.4f, L2, -0.2f), new Vector3(-3.1f, L2 + 2.9f, -0.16f), cGlass);
        S.Box(new Vector3(-8f, L2 - 0.3f, -0.3f), new Vector3(-3f, L2, 0.3f), cStone);   // threshold over the wall

        // stairs and elevator
        foreach (var y in new[] { L1, L2, L3 })
        {
            Switchback("West stairs", StairW, y, 5f, y == L3);
            Switchback("East stairs", StairE, y, 5f, y == L3);
        }
        StraightStair(GrandStair.xMin, GrandStair.xMax, GrandStair.yMin, GrandStair.yMax, L2, L1, cWood);
        // grand stair: log rails and a railing round the opening on Level 2
        Railing(new Vector3(GrandStair.xMin, L2, GrandStair.yMin), new Vector3(GrandStair.xMin, L2, GrandStair.yMax));
        Railing(new Vector3(GrandStair.xMax, L2, GrandStair.yMin), new Vector3(GrandStair.xMax, L2, GrandStair.yMax));
        Railing(new Vector3(GrandStair.xMin, L2, GrandStair.yMax), new Vector3(GrandStair.xMax, L2, GrandStair.yMax));
        Sign(new Vector3(0, L2 + 3.2f, GrandStair.yMin - 0.3f), Vector3.back, 3f, 0.7f, "Down to the water park", "Level 1: the water park and every attraction", cWoodDark, Hex("f3d9a6"));
        BuildElevator();
    }

    /// <summary>A floor slab at height y (top surface), with rectangular holes.</summary>
    static void Slab(float x0, float z0, float x1, float z1, float y, List<Rect> holes, Color col)
    {
        var xs = new List<float> { x0, x1 };
        var zs = new List<float> { z0, z1 };
        if (holes != null)
            foreach (var h in holes) { xs.Add(h.xMin); xs.Add(h.xMax); zs.Add(h.yMin); zs.Add(h.yMax); }
        xs.Sort(); zs.Sort();
        for (int i = 0; i < xs.Count - 1; i++)
            for (int k = 0; k < zs.Count - 1; k++)
            {
                float ax = xs[i], bx = xs[i + 1], az = zs[k], bz = zs[k + 1];
                if (bx - ax < 0.01f || bz - az < 0.01f || ax < x0 || bx > x1 || az < z0 || bz > z1) continue;
                var c = new Vector2((ax + bx) * 0.5f, (az + bz) * 0.5f);
                bool hole = false;
                if (holes != null) foreach (var h in holes) if (h.Contains(c)) hole = true;
                if (hole) continue;
                S.Box(new Vector3(ax, y - 0.3f, az), new Vector3(bx, y, bz), col);
            }
    }

    static void Railing(Vector3 a, Vector3 b, float h = 1.05f)
    {
        S.Box(Vector3.Min(a, b) + new Vector3(-0.04f, 0, -0.04f), Vector3.Max(a, b) + new Vector3(0.04f, h - 0.15f, 0.04f), new Color(0, 0, 0, 0) + cWoodDark);
        D.Beam(a + Vector3.up * h, b + Vector3.up * h, 0.12f, cLog);
    }

    /// <summary>A straight stair over x0..x1, from (zTop, yTop) to (zBottom, yBottom). Solid steps.</summary>
    static void StraightStair(float x0, float x1, float zTop, float zBottom, float yTop, float yBottom, Color col)
    {
        float rise = yTop - yBottom;
        int n = Mathf.CeilToInt(rise / 0.18f);
        float stepH = rise / n, run = (zBottom - zTop) / n;
        for (int i = 0; i < n; i++)
        {
            // step i counts up from the bottom
            float z1 = zBottom - run * i, z0 = z1 - run;
            float top = yBottom + stepH * (i + 1);
            // treads are 0.4 m deep blocks, not solid to the floor, so a flight stacked above another keeps its headroom
            S.Box(new Vector3(x0, Mathf.Max(yBottom, top - 0.4f), Mathf.Min(z0, z1)), new Vector3(x1, top, Mathf.Max(z0, z1)), i % 2 == 0 ? col : col * 0.92f);
        }
    }

    /// <summary>Two flights and a landing climbing one level inside rectangle r, both ends on its south edge.</summary>
    static void Switchback(string name, Rect r, float y, float rise = 5f, bool topFloor = false)
    {
        float w = r.width * 0.5f, land = 1.6f, half = rise * 0.5f;
        float zStart = r.yMin, zLand = r.yMax - land;
        // first flight: west lane, climbing north
        StraightStair(r.xMin, r.xMin + w, zLand, zStart, y + half, y, cWood);
        // landing
        S.Box(new Vector3(r.xMin, Mathf.Max(y, y + half - 0.3f), zLand), new Vector3(r.xMax, y + half, r.yMax), cWoodDark);
        // second flight: east lane, climbing south back to the start
        StraightStair(r.xMin + w, r.xMax, zStart, zLand, y + rise, y + half, cWood);
        // walls round the stairwell (north, west and east), and a rail down the middle
        if (rise >= 4f)
        {
            S.Wall(r.xMin, r.yMax, r.xMax, r.yMax, y, y + rise, cWall);
            S.Wall(r.xMin, r.yMin, r.xMin, r.yMax, y, y + rise, cWall);
            S.Wall(r.xMax, r.yMin, r.xMax, r.yMax, y, y + rise, cWall);
        }
        else
        {
            Railing(new Vector3(r.xMin, y + rise, r.yMax), new Vector3(r.xMax, y + rise, r.yMax));
            Railing(new Vector3(r.xMin, y + rise, r.yMin), new Vector3(r.xMin, y + rise, r.yMax));
            Railing(new Vector3(r.xMax, y + rise, r.yMin), new Vector3(r.xMax, y + rise, r.yMax));
        }
        D.Beam(new Vector3(r.xMin + w, y + 1f, zStart), new Vector3(r.xMin + w, y + half + 1f, zLand), 0.1f, cLog);
        // on the top floor, a rail across the first flight's opening (lower floors start the next flight there)
        if (topFloor) S.Box(new Vector3(r.xMin, y + rise, r.yMin - 0.05f), new Vector3(r.xMin + w, y + rise + 1f, r.yMin + 0.05f), cWoodDark);
        if (rise >= 4f) Sign(new Vector3(r.center.x, y + 2.6f, r.yMin - 0.15f), Vector3.back, 2.4f, 0.5f, name, "Level " + Level(y) + " \u2194 Level " + (Level(y) + 1), cWoodDark, Hex("f3d9a6"));
    }

    static int Level(float y) => y < 2.5f ? 1 : y < 7.5f ? 2 : y < 12.5f ? 3 : 4;

    static void BuildElevator()
    {
        var grp = Group("Elevator");
        var stops = new Transform[4];
        float[] ys = { L1, L2, L3, L4 };
        string[] names = { "1  Water park & attractions", "2  Lobby", "3  Suites", "4  Suites" };
        for (int i = 0; i < 4; i++)
            stops[i] = Marker("Elevator stop " + (i + 1), new Vector3(0, ys[i] + 0.05f, Elevator.center.y), Vector3.back, grp);
        for (int i = 0; i < 4; i++)
        {
            float y = ys[i];
            S.Wall(Elevator.xMin, Elevator.yMin, Elevator.xMin, Elevator.yMax, y, y + Ceil, cWoodDark);
            S.Wall(Elevator.xMax, Elevator.yMin, Elevator.xMax, Elevator.yMax, y, y + Ceil, cWoodDark);
            S.Wall(Elevator.xMin, Elevator.yMax, Elevator.xMax, Elevator.yMax, y, y + Ceil, cWoodDark);
            D.Box(new Vector3(Elevator.xMin, y + 2.5f, Elevator.yMin - 0.1f), new Vector3(Elevator.xMax, y + Ceil, Elevator.yMin + 0.1f), cMetal);
            D.Floor(Elevator.xMin + 0.1f, Elevator.yMin, Elevator.xMax - 0.1f, Elevator.yMax - 0.1f, y + 0.02f, cMetal);
            Sign(new Vector3(0, y + 2.85f, Elevator.yMin - 0.2f), Vector3.back, 2f, 0.4f, "Elevator", "", cWoodDark, Hex("f3d9a6"));
            for (int k = 0; k < 4; k++)
            {
                var pos = new Vector3(0.9f, y + 1.75f - k * 0.3f, Elevator.yMax - 0.15f);
                TeleportButton(names[k], pos, Vector3.back, stops[k], k == i ? cGreen : cWoodDark, grp);
            }
        }
    }

    // ------------------------------------------------------------------ venues

    /// <summary>Builds a shop, restaurant or attraction alcove: walls on three sides, open on <paramref name="open"/>,
    /// a carved sign over the opening, and a coloured floor. Returns the floor-level centre.</summary>
    static Vector3 Venue(string number, string name, string blurb, float x0, float z0, float x1, float z1, float y, char open, Color accent, Color floor)
    {
        venueCount++;
        float top = y + Ceil;
        D.Floor(x0 + 0.1f, z0 + 0.1f, x1 - 0.1f, z1 - 0.1f, y + 0.01f, floor);
        Vector3 facing = open == 'N' ? Vector3.forward : open == 'S' ? Vector3.back : open == 'E' ? Vector3.right : Vector3.left;
        if (open != 'S') S.Wall(x0, z0, x1, z0, y, top, cWall); else S.Wall(x0, z0, x1, z0, y + 3.1f, top, cWall);
        if (open != 'N') S.Wall(x0, z1, x1, z1, y, top, cWall); else S.Wall(x0, z1, x1, z1, y + 3.1f, top, cWall);
        if (open != 'W') S.Wall(x0, z0, x0, z1, y, top, cWall); else S.Wall(x0, z0, x0, z1, y + 3.1f, top, cWall);
        if (open != 'E') S.Wall(x1, z0, x1, z1, y, top, cWall); else S.Wall(x1, z0, x1, z1, y + 3.1f, top, cWall);
        // log trim on the opening
        Vector3 c = new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f);
        Vector3 edge = c + Vector3.Scale(facing, new Vector3((x1 - x0) * 0.5f, 0, (z1 - z0) * 0.5f));
        Vector3 along = Vector3.Cross(Vector3.up, facing);
        float span = Mathf.Abs(Vector3.Dot(along, new Vector3(x1 - x0, 0, z1 - z0)));
        D.Beam(edge - along * span * 0.5f + Vector3.up * 3.1f, edge + along * span * 0.5f + Vector3.up * 3.1f, 0.3f, cLog);
        D.Cylinder(edge - along * (span * 0.5f - 0.2f), 0.18f, 3.1f, cLog, 8, false);
        D.Cylinder(edge + along * (span * 0.5f - 0.2f), 0.18f, 3.1f, cLog, 8, false);
        Sign(edge + facing * 0.2f + Vector3.up * 3.75f, facing, Mathf.Min(span - 0.6f, 6f), 0.95f,
             (number != null ? number + "  " : "") + name, blurb, accent, Color.white);
        return c;
    }

    /// <summary>Box in a local frame: origin o, turned by r. Solid things go in S.</summary>
    static void LBox(LodgeMesh m, Vector3 o, Quaternion r, Vector3 center, Vector3 size, Color col) => m.Box(o + r * center, size, col, r);

    static void Table(Vector3 at, float r = 0.5f, bool chairs = true)
    {
        S.Cylinder(at, 0.06f, 0.72f, cWoodDark, 6, false);
        S.Cylinder(at + Vector3.up * 0.72f, r, 0.06f, cWood, 12);
        if (!chairs) return;
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f + 0.4f;
            Vector3 p = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + 0.4f);
            var rot = Quaternion.LookRotation(at - p);
            LBox(S, p, rot, new Vector3(0, 0.22f, 0), new Vector3(0.42f, 0.45f, 0.42f), cWoodDark);
            LBox(D, p, rot, new Vector3(0, 0.75f, -0.2f), new Vector3(0.42f, 0.6f, 0.06f), cWoodDark);
        }
    }

    static void Counter(Vector3 a, Vector3 b, Color top)
    {
        Vector3 d = b - a;
        var rot = Quaternion.LookRotation(d.normalized);
        S.Box((a + b) * 0.5f + Vector3.up * 0.5f, new Vector3(0.7f, 1.0f, d.magnitude), cWood, rot);
        D.Box((a + b) * 0.5f + Vector3.up * 1.03f, new Vector3(0.8f, 0.06f, d.magnitude + 0.1f), top, rot);
    }

    /// <summary>A menu or info board on a wall: facing out from the wall.</summary>
    static TextMeshPro Board(Vector3 at, Vector3 facing, float w, float h, string text, Color bg)
    {
        D.Box(at, new Vector3(w + 0.1f, h + 0.1f, 0.05f), cWoodDark, Quaternion.LookRotation(facing));
        D.Box(at + facing * 0.03f, new Vector3(w, h, 0.02f), bg, Quaternion.LookRotation(facing));
        var t = Text("Board", Group("Signs"), at + facing * 0.05f, facing, new Vector2(w * 0.92f, h * 0.9f), 0.2f, text, Color.white);
        t.alignment = TextAlignmentOptions.TopLeft;
        return t;
    }

    static void Shelves(Vector3 a, Vector3 b, float h, System.Random rnd)
    {
        Vector3 d = b - a;
        var rot = Quaternion.LookRotation(d.normalized);
        S.Box((a + b) * 0.5f + Vector3.up * h * 0.5f, new Vector3(0.5f, h, d.magnitude), cWood, rot);
        Color[] goods = { cRed, cYellow, cGreen, cBlue, cOrange, cPurple, cWhite };
        Vector3 side = Vector3.Cross(Vector3.up, d.normalized);
        for (float y = 0.5f; y < h - 0.2f; y += 0.45f)
            for (float s = 0.3f; s < d.magnitude - 0.2f; s += 0.35f)
            {
                Vector3 p = a + d.normalized * s + Vector3.up * y;
                foreach (var sg in new[] { 1f, -1f })
                    D.Box(p + side * 0.3f * sg, new Vector3(0.22f, 0.3f, 0.25f), goods[rnd.Next(goods.Length)], rot);
            }
    }

    static void BuildVenues()
    {
        var rnd = new System.Random(11);
        Color sand = Hex("c9b28a"), dark = Hex("1a1d2b");

        // ================================ LEVEL 1 ================================
        // hallway signs
        Sign(new Vector3(-36f, L1 + 3.3f, 12.5f), Vector3.right, 3.4f, 0.7f, "\u2190 Lantern Quest \u00b7 Gem sluice", "West wing attractions", Hex("3a2a7a"), Color.white);
        Sign(new Vector3(28f, L1 + 3.3f, 12.5f), Vector3.left, 3f, 0.7f, "Guest suites \u2192", "East wing", cWoodDark, Hex("f3d9a6"));

        // 21 Evergreen meeting room
        var mr = Venue("21", "Evergreen Room", "Meetings, parties and team days", -27f, 0f, -14f, CorZ0, L1, 'N', cBlue, Hex("394a5e"));
        for (int r = 0; r < 4; r++)
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = new Vector3(-24.5f + k * 3.6f, L1, 3.2f + r * 1.7f);
                S.Box(p + new Vector3(-1.2f, 0.7f, -0.3f), p + new Vector3(1.2f, 0.76f, 0.3f), cWhite);
                for (int c = -1; c <= 1; c++) LBox(S, p + new Vector3(c * 0.75f, 0, -0.7f), Quaternion.identity, new Vector3(0, 0.23f, 0), new Vector3(0.45f, 0.46f, 0.45f), cBlue);
            }
        Board(new Vector3(-20.5f, L1 + 2.2f, 0.25f), Vector3.forward, 5f, 2.2f,
              "<b>Evergreen Room</b>\nSeats about 80 for meetings, birthday bashes and team days.\n\nAsk the front desk about catering from Ember Grill, A/V, and group water park passes.", Hex("1f3b56"));

        // restrooms
        RestRoom(-24f, 14.5f, -20f, BZ1, L1);

        // 11 creamery and 9 pizzeria (north row, opening south to the hallway)
        Venue("11", "Snowdrift Creamery", "Ice cream, shakes and sweet treats", -16f, CorZ1, -9f, BZ1, L1, 'S', Hex("5aa7c9"), Hex("e9f4f8"));
        Counter(new Vector3(-15.3f, L1, 21f), new Vector3(-9.7f, L1, 21f), cWhite);
        for (int i = 0; i < 8; i++) D.Box(new Vector3(-15f + i * 0.7f, L1 + 1.06f, 20.8f), new Vector3(-14.5f + i * 0.7f, L1 + 1.12f, 21.2f), new[] { cWhite, Hex("f6b7c9"), Hex("7a4e2b"), Hex("b8e6a5"), cYellow }[i % 5]);
        Board(new Vector3(-12.5f, L1 + 2.4f, BZ1 - 0.15f), Vector3.back, 5.5f, 1.4f,
              "<b>Scoops</b>  one $5 \u00b7 two $7\nVanilla bean \u00b7 Chocolate trail mix \u00b7 Moose tracks \u00b7 Birthday cake \u00b7 Mint chip\n<b>Shakes</b> $8   <b>Campfire s'mores sundae</b> $9   <b>Kids cup</b> $4", Hex("2c5f7a"));
        Table(new Vector3(-14.5f, L1, 16.5f)); Table(new Vector3(-11f, L1, 16.5f));

        Venue("9", "Howling Hearth Pizzeria", "Pizza, pasta and salads to share", -9f, CorZ1, -1.5f, BZ1, L1, 'S', cRed, Hex("6b3a2a"));
        Counter(new Vector3(-8.3f, L1, 21.5f), new Vector3(-2.2f, L1, 21.5f), cStone);
        S.Box(new Vector3(-7.5f, L1, 23.3f), new Vector3(-4.5f, L1 + 2.2f, 24.9f), cStone);   // wood-fired oven
        D.Lathe(new Vector3(-6f, L1 + 2.2f, 24.1f), new[] { 1.4f, 1.0f, 0.2f }, new[] { 0f, 0.6f, 1.0f }, cStoneDark, 10, false);
        G.Box(new Vector3(-6.6f, L1 + 0.7f, 23.25f), new Vector3(-5.4f, L1 + 1.4f, 23.29f), Hex("ff8a2a"));
        Board(new Vector3(-5.2f, L1 + 3.6f, BZ1 - 0.15f), Vector3.back, 6f, 0.9f,
              "<b>Pizzas</b> Cheese $18 \u00b7 Pepperoni $20 \u00b7 Lumberjack $24   <b>Pasta</b> $12   <b>Garlic knots</b> $7   <b>Kids slice & juice</b> $8", Hex("5a1f14"));
        Table(new Vector3(-7.5f, L1, 16.8f)); Table(new Vector3(-4.2f, L1, 16.8f));

        // 2 Splash Services: the hallway to the water park doors
        venueCount++;
        D.Floor(1.6f, CorZ1, 6f, BZ1, L1 + 0.01f, cPoolTile);
        S.Wall(6f, CorZ1, 6f, BZ1, L1, L1 + Ceil, cWall);
        Counter(new Vector3(2.2f, L1, 16f), new Vector3(2.2f, L1, 22.5f), cWhite);
        for (int i = 0; i < 5; i++) D.Box(new Vector3(1.6f, L1 + 1.06f + i * 0.0f, 16.4f + i * 1.2f), new Vector3(2.0f, L1 + 1.3f, 17.2f + i * 1.2f), new[] { cWhite, cBlue, cWhite, cOrange, cWhite }[i]);
        for (int i = 0; i < 6; i++) D.Box(new Vector3(5.4f, L1 + 0.4f + (i % 3) * 0.55f, 16f + (i / 3) * 1.2f), new Vector3(5.9f, L1 + 0.9f + (i % 3) * 0.55f, 17f + (i / 3) * 1.2f), cOrange);
        Sign(new Vector3(3.8f, L1 + 3.6f, CorZ1 + 0.2f), Vector3.back, 4.2f, 0.95f, "2  Splash Services", "Water park entrance \u00b7 towels \u00b7 life jackets \u00b7 lockers", cBlue, Color.white);
        Board(new Vector3(5.85f, L1 + 1.9f, 20.5f), Vector3.left, 3.6f, 1.6f,
              "<b>Before you splash</b>\n\u2022 Towels and Coast Guard-approved life jackets are free, first come, first served.\n\u2022 Life jackets are strongly recommended for anyone under 48 in.\n\u2022 Lockers rent by the day.\n\u2022 Kept at a warm 84\u00b0F all year.", Hex("1f4f7a"));
        S.Wall(1.5f, CorZ1, 1.5f, Elevator.yMin, L1, L1 + Ceil, cWall);

        // 17 swim shop and 19 Stuff-a-Cub
        Venue("17", "Paddle & Towel Swim Shop", "Swimwear, goggles, flip-flops, sunscreen", 6f, CorZ1, 14f, 19.5f, L1, 'S', cGreen, Hex("cfe7d8"));
        Shelves(new Vector3(6.6f, L1, 15f), new Vector3(6.6f, L1, 19f), 1.8f, rnd);
        Shelves(new Vector3(13.4f, L1, 15f), new Vector3(13.4f, L1, 19f), 1.8f, rnd);
        Counter(new Vector3(9f, L1, 18.6f), new Vector3(11.5f, L1, 18.6f), cWhite);
        var bw = Venue("19", "Stuff-a-Cub Workshop", "Pick a forest friend, stuff it, give it a heart", 6f, 19.5f, 14f, BZ1, L1, 'E', cGreen, Hex("f6dbe4"));
        S.Box(new Vector3(8.5f, L1, 21.5f), new Vector3(10f, L1 + 1.0f, 23f), cWhite);
        G.Box(new Vector3(8.6f, L1 + 1.0f, 21.6f), new Vector3(9.9f, L1 + 2.0f, 22.9f), Hex("f4f4ff"));   // the fluff tumbler
        for (int i = 0; i < 10; i++) Plush(new Vector3(6.6f, L1 + 0.9f + (i / 5) * 0.6f, 20.2f + (i % 5) * 0.9f), rnd);
        // lockers
        for (int i = 0; i < 6; i++)
        {
            float x = 16.5f + i * 1.2f;
            S.Box(new Vector3(x, L1, 24f), new Vector3(x + 1.1f, L1 + 2.2f, 24.9f), i % 2 == 0 ? cGreen : cGreen * 0.85f);
            for (int k = 1; k < 4; k++) D.Box(new Vector3(x + 0.05f, L1 + k * 0.55f, 23.97f), new Vector3(x + 1.05f, L1 + k * 0.55f + 0.03f, 24f), cBlack);
        }
        Sign(new Vector3(20f, L1 + 3f, 24.8f), Vector3.back, 3f, 0.6f, "Lockers", "Rent one for the day at Splash Services", cWoodDark, Hex("f3d9a6"));

        // 4 bowling (two mini lanes running west) and 5 arcade (west half and east half)
        venueCount++;
        D.Floor(-10f, 0.1f, -1.6f, 6f, L1 + 0.01f, Hex("27304a"));
        S.Wall(-10f, 0, -10f, CorZ0, L1, L1 + Ceil, cWall);
        Sign(new Vector3(-6f, L1 + 3.7f, 10.9f), Vector3.forward, 4.4f, 0.95f, "4  Little Pine Lanes", "Real bowling, only smaller!", cOrange, Color.white);
        BuildBowling();
        venueCount++;
        D.Floor(-10f, 6f, -1.6f, CorZ0 - 0.1f, L1 + 0.01f, dark);
        for (int i = 0; i < 6; i++) Cabinet(new Vector3(-9.3f + i * 1.25f, L1, 10.4f), Vector3.back, rnd);
        Sign(new Vector3(-6f, L1 + 3.2f, 6.1f), Vector3.forward, 3.6f, 0.7f, "5  Aurora Arcade", "Open 24 hours \u00b7 play with your wristband", Hex("5b3fa0"), Color.white);
        D.Floor(1.6f, 0.1f, 12f, CorZ0 - 0.1f, L1 + 0.01f, dark);
        S.Wall(12f, 0f, 12f, CorZ0, L1, L1 + Ceil, cWall);
        for (int i = 0; i < 4; i++) Cabinet(new Vector3(11.4f, L1, 6.5f + i * 1.2f), Vector3.left, rnd);
        Sign(new Vector3(6.8f, L1 + 3.7f, CorZ0 - 0.1f), Vector3.forward, 4.6f, 0.95f, "5  Aurora Arcade", "Skee-ball, prize games and the newest cabinets", Hex("5b3fa0"), Color.white);
        BuildSkee();

        // 7 Moonglow mini golf: a dark room with glowing greens
        BuildMiniGolf();

        // ================================ LEVEL 2: the lobby ================================
        // 1 front desk
        venueCount++;
        Counter(new Vector3(4.5f, L2, 3.6f), new Vector3(10f, L2, 3.6f), cStone);
        S.Wall(4f, 0.2f, 10.5f, 0.2f, L2, L2 + Ceil, cLog);
        Sign(new Vector3(7.2f, L2 + 2.6f, 0.4f), Vector3.forward, 5.4f, 1.1f, "1  Front Desk & Guest Services", "Check-in \u00b7 wristbands \u00b7 lost & found \u00b7 quest wands", Hex("3b2412"), Hex("f3d9a6"));
        Board(new Vector3(11.5f, L2 + 1.8f, 0.3f), Vector3.forward, 2.2f, 1.6f,
              "<b>Your wristband</b>\nIt's your room key and your wallet: the lodge is cashless. Water park passes and kids' events are included with every overnight stay.", Hex("2f4f3a"));
        // fireside hearth (story time)
        S.Box(new Vector3(-9.5f, L2, 23.2f), new Vector3(-4.5f, L4 + 5f, 25f), cStone);
        S.Box(new Vector3(-8.2f, L2, 22.6f), new Vector3(-5.8f, L2 + 0.5f, 23.2f), cStoneDark);
        G.Box(new Vector3(-7.8f, L2 + 0.5f, 23.15f), new Vector3(-6.2f, L2 + 1.5f, 23.19f), Hex("ff7a1a"));
        D.Beam(new Vector3(-9.8f, L2 + 2.2f, 23f), new Vector3(-4.2f, L2 + 2.2f, 23f), 0.3f, cLog);
        for (int i = 0; i < 4; i++) LBox(S, new Vector3(-9.5f + i * 1.6f, L2, 19.8f), Quaternion.Euler(0, 180, 0), new Vector3(0, 0.25f, 0), new Vector3(0.9f, 0.5f, 0.8f), cSofa);
        Sign(new Vector3(-7f, L2 + 3.4f, 22.9f), Vector3.back, 3.6f, 0.8f, "Fireside Hearth", "Story time with the Pinecrest Pals every evening", Hex("3b2412"), Hex("f3d9a6"));
        // 12 Moose Hall buffet
        Venue("12", "Moose Hall Buffet", "Start and end your day here: breakfast to dinner", -26f, 3f, -12f, 13f, L2, 'E', cRed, Hex("5a3a26"));
        for (int i = 0; i < 2; i++) Counter(new Vector3(-24.5f + i * 4f, L2, 5f), new Vector3(-24.5f + i * 4f, L2, 9f), cMetal);
        for (int i = 0; i < 4; i++) Table(new Vector3(-16f + (i % 2) * 2.5f, L2, 5.2f + (i / 2) * 3.5f));
        S.Box(new Vector3(-25.7f, L2 + 2.4f, 6f), new Vector3(-25.5f, L2 + 3.6f, 8.4f), cWoodDark);   // moose plaque
        Board(new Vector3(-20.5f, L2 + 2.4f, 12.85f), Vector3.back, 5f, 1.2f, "<b>Today's buffet</b>  Breakfast 7\u201311 \u00b7 Dinner 5\u20139\nPancake station \u00b7 omelets \u00b7 carving board \u00b7 mac & cheese bar \u00b7 salad bar \u00b7 dessert table", Hex("4a1f12"));
        // 15 Birchwood market
        Venue("15", "Birchwood Market", "Grab-and-go meals, snacks, drinks, sunscreen", -22f, 15f, -12f, 24.6f, L2, 'S', cRed, Hex("e8e0cf"));
        for (int i = 0; i < 4; i++) G.Box(new Vector3(-21.5f + i * 1.5f, L2, 23.8f), new Vector3(-20.2f + i * 1.5f, L2 + 2.1f, 24.5f), Hex("dff4ff"));
        Shelves(new Vector3(-21f, L2, 18f), new Vector3(-17f, L2, 18f), 1.6f, rnd);
        Counter(new Vector3(-15.5f, L2, 17f), new Vector3(-13f, L2, 17f), cWhite);
        // 14 coffee, 18 candy, 20 trading post (north row)
        Venue("14", "Trailhead Coffee", "Coffee, donuts and breakfast sandwiches", 4f, 18f, 10f, 24.6f, L2, 'S', Hex("c76a2a"), Hex("efe2cf"));
        Counter(new Vector3(4.6f, L2, 22f), new Vector3(9.4f, L2, 22f), cWood);
        Board(new Vector3(7f, L2 + 2.4f, 24.45f), Vector3.back, 5f, 1.1f, "<b>Drip</b> $3 \u00b7 <b>Maple latte</b> $6 \u00b7 <b>Hot cocoa</b> $4\n<b>Donut half dozen</b> $11 \u00b7 <b>Egg & cheese</b> $7 \u00b7 <b>OJ</b> $4", Hex("4a2a14"));
        Venue("18", "Sugar Pine Candy Co.", "Fudge, taffy and every sweet you can name", 10f, 18f, 16f, 24.6f, L2, 'S', Hex("d9437a"), Hex("fbe3ee"));
        for (int i = 0; i < 12; i++) D.Cylinder(new Vector3(10.7f + (i % 6) * 0.9f, L2 + 0.9f + (i / 6) * 0.6f, 24.1f), 0.25f, 0.45f, new[] { cRed, cYellow, cGreen, Hex("f6b7c9"), cBlue, cOrange }[i % 6], 10);
        S.Box(new Vector3(10.6f, L2, 23.6f), new Vector3(15.4f, L2 + 0.85f, 24.5f), cWood);
        Venue("20", "Trading Post", "Souvenirs, hoodies, plush and vacation essentials", 16f, 18f, 22f, 24.6f, L2, 'S', cGreen, Hex("d8ead9"));
        Shelves(new Vector3(16.6f, L2, 19f), new Vector3(16.6f, L2, 24f), 1.8f, rnd);
        Shelves(new Vector3(21.4f, L2, 19f), new Vector3(21.4f, L2, 24f), 1.8f, rnd);
        RestRoom(26.4f, 18f, BX1, BZ1, L2);
        // 13 Ember Grill
        Venue("13", "Ember Grill", "Wood-fired steaks, burgers and drinks for grown-ups", 17f, 1f, 25f, 10f, L2, 'W', Hex("a0401a"), Hex("3a2418"));
        for (int i = 0; i < 4; i++) Table(new Vector3(19f + (i % 2) * 3f, L2, 3f + (i / 2) * 3.5f));
        S.Box(new Vector3(24.3f, L2, 2f), new Vector3(24.9f, L2 + 1.1f, 9f), cWoodDark);
        Board(new Vector3(24.85f, L2 + 2.4f, 5.5f), Vector3.left, 4f, 1.2f, "<b>Smokehouse burger</b> $17 \u00b7 <b>Ribeye</b> $32 \u00b7 <b>Cedar salmon</b> $26\n<b>Kids grilled cheese</b> $9 \u00b7 <b>Campfire cobbler</b> $8", Hex("3b1a0c"));

        // ================================ LEVELS 3 AND 4 ================================
        foreach (var y in new[] { L3, L4 })
        {
            int lv = Level(y);
            Sign(new Vector3(-36f, y + 3.3f, 12.5f), Vector3.right, 3f, 0.7f, "\u2190 Suites " + lv + "201\u2013" + lv + "220", "", cWoodDark, Hex("f3d9a6"));
            Sign(new Vector3(28f, y + 3.3f, 12.5f), Vector3.left, 3f, 0.7f, "Suites " + lv + "101\u2013" + lv + "120 \u2192", "", cWoodDark, Hex("f3d9a6"));
        }
        Sign(new Vector3(-36f, L2 + 3.3f, 12.5f), Vector3.right, 3.2f, 0.7f, "\u2190 Conference center", "Aspen, Birch and Cedar halls \u00b7 suites 2201\u20132210", cWoodDark, Hex("f3d9a6"));
        Sign(new Vector3(28f, L2 + 3.3f, 12.5f), Vector3.left, 3.2f, 0.7f, "Sample suites 2101\u20132110 \u2192", "Step inside and look around", cWoodDark, Hex("f3d9a6"));
    }

    static void RestRoom(float x0, float z0, float x1, float z1, float y)
    {
        S.Wall(x0, z0, x0, z1, y, y + Ceil, cWall);
        S.Wall(x1, z0, x1, z1, y, y + Ceil, cWall);
        S.Wall(x0, z0, x0 + (x1 - x0) * 0.3f, z0, y, y + Ceil, cWall);
        S.Wall(x1 - (x1 - x0) * 0.3f, z0, x1, z0, y, y + Ceil, cWall);
        S.Wall(x0, z1, x1, z1, y, y + Ceil, cWall);
        D.Floor(x0 + 0.1f, z0 + 0.1f, x1 - 0.1f, z1 - 0.1f, y + 0.01f, cWhite);
        Sign(new Vector3((x0 + x1) * 0.5f, y + 2.6f, z0 - 0.12f), Vector3.back, 1.8f, 0.4f, "Restrooms", "", cWoodDark, Hex("f3d9a6"));
    }

    static void Plush(Vector3 at, System.Random rnd)
    {
        Color c = new[] { Hex("8a5a33"), Hex("d9b77a"), Hex("9aa3a9"), Hex("f4f1ea"), Hex("c76a2a") }[rnd.Next(5)];
        D.Box(at, new Vector3(0.3f, 0.32f, 0.25f), c, Quaternion.identity);
        D.Box(at + Vector3.up * 0.28f, new Vector3(0.24f, 0.22f, 0.22f), c, Quaternion.identity);
        D.Box(at + new Vector3(0.09f, 0.42f, 0), new Vector3(0.07f, 0.07f, 0.05f), c * 0.85f, Quaternion.identity);
        D.Box(at + new Vector3(-0.09f, 0.42f, 0), new Vector3(0.07f, 0.07f, 0.05f), c * 0.85f, Quaternion.identity);
    }

    static void Cabinet(Vector3 at, Vector3 facing, System.Random rnd)
    {
        var r = Quaternion.LookRotation(facing);
        Color[] trims = { Hex("5b3fa0"), Hex("1f6fb8"), cRed, cGreen, cOrange };
        LBox(S, at, r, new Vector3(0, 0.95f, 0), new Vector3(0.85f, 1.9f, 0.8f), cBlack);
        LBox(G, at, r, new Vector3(0, 1.35f, 0.38f), new Vector3(0.65f, 0.5f, 0.06f), new[] { Hex("37c8ff"), Hex("ff4fa8"), Hex("9dff57"), Hex("ffd23f") }[rnd.Next(4)]);
        LBox(G, at, r, new Vector3(0, 1.85f, 0.3f), new Vector3(0.85f, 0.18f, 0.2f), trims[rnd.Next(trims.Length)]);
        LBox(D, at, r, new Vector3(0, 0.95f, 0.45f), new Vector3(0.8f, 0.1f, 0.3f), cMetal);
    }

    // ------------------------------------------------------------------ playable attractions

    static Mesh SphereMesh(string name, float r, Color col)
    {
        var m = new LodgeMesh();
        int rings = 8;
        var rad = new float[rings + 1];
        var hgt = new float[rings + 1];
        for (int i = 0; i <= rings; i++)
        {
            float a = Mathf.PI * i / rings;
            rad[i] = Mathf.Sin(a) * r;
            hgt[i] = -Mathf.Cos(a) * r;
        }
        m.Lathe(Vector3.zero, rad, hgt, col, 12, false);
        return m.ToMesh(name);
    }

    static LodgeMesh Ball(float r, Color col)
    {
        var m = new LodgeMesh();
        int rings = 8;
        var rad = new float[rings + 1];
        var hgt = new float[rings + 1];
        for (int i = 0; i <= rings; i++)
        {
            float a = Mathf.PI * i / rings;
            rad[i] = Mathf.Max(0.001f, Mathf.Sin(a) * r);
            hgt[i] = -Mathf.Cos(a) * r;
        }
        m.Lathe(Vector3.zero, rad, hgt, col, 12, false);
        return m;
    }

    static void BuildBowling()
    {
        var grp = Group("Little Pine Lanes");
        float[] laneZ = { 1.7f, 4.4f };
        var all = new List<VRCObjectSync>();
        for (int l = 0; l < 2; l++)
        {
            float z = laneZ[l];
            var items = new List<VRCObjectSync>();
            // lane, gutters, pin deck, back wall
            D.Floor(-9.8f, z - 0.55f, -3f, z + 0.55f, L1 + 0.03f, Hex("d9b77a"));
            D.Floor(-9.8f, z - 0.75f, -3f, z - 0.55f, L1 + 0.02f, cMetal);
            D.Floor(-9.8f, z + 0.55f, -3f, z + 0.75f, L1 + 0.02f, cMetal);
            S.Box(new Vector3(-10f, L1, z - 0.9f), new Vector3(-9.85f, L1 + 1f, z + 0.9f), cBlack);
            S.Box(new Vector3(-9.8f, L1, z + 0.75f), new Vector3(-3f, L1 + 0.15f, z + 0.85f), cWoodDark);
            G.Box(new Vector3(-9.8f, L1 + 1.0f, z - 0.8f), new Vector3(-9.7f, L1 + 1.6f, z + 0.8f), Hex("37c8ff"));
            // ten pins in a triangle (mini: 30 cm apart)
            int n = 0;
            for (int row = 0; row < 4; row++)
                for (int k = 0; k <= row; k++)
                {
                    var pm = new LodgeMesh();
                    pm.Cylinder(Vector3.zero, 0.055f, 0.36f, cWhite, 8);
                    pm.Cylinder(new Vector3(0, 0.22f, 0), 0.058f, 0.04f, cRed, 8, false);
                    var pin = Part("Pin " + (l + 1) + "-" + (++n), grp, new Vector3(-8.6f - row * 0.26f, L1 + 0.04f, z + (k - row * 0.5f) * 0.3f), pm, mLit, "BowlingPin");
                    var cc = pin.AddComponent<CapsuleCollider>();
                    cc.radius = 0.06f; cc.height = 0.36f; cc.center = new Vector3(0, 0.18f, 0);
                    var rb = pin.AddComponent<Rigidbody>();
                    rb.mass = 0.8f;
                    items.Add(pin.AddComponent<VRCObjectSync>());
                }
            // two balls on the return rack
            for (int b = 0; b < 2; b++)
            {
                var ball = Pickup("Bowling ball " + (l + 1) + "-" + (b + 1), grp, new Vector3(-2.4f, L1 + 0.75f, z - 0.25f + b * 0.5f),
                                  Ball(0.12f, b == 0 ? Hex("3a5bd9") : Hex("c8321f")), "BowlingBall" + b, null, 3f, "Bowl");
                var sc = ball.AddComponent<SphereCollider>();
                sc.radius = 0.12f;
                items.Add(ball.GetComponent<VRCObjectSync>());
            }
            S.Box(new Vector3(-2.7f, L1, z - 0.5f), new Vector3(-2.1f, L1 + 0.6f, z + 0.5f), cWoodDark);
            var reset = new GameObject("Reset lane " + (l + 1));
            reset.transform.SetParent(grp, false);
            reset.transform.position = new Vector3(-2.2f, L1 + 1.2f, z + 0.65f);
            reset.AddComponent<BoxCollider>().size = new Vector3(0.3f, 0.3f, 0.1f);
            G.Box(reset.transform.position - new Vector3(0.15f, 0.15f, 0.05f), reset.transform.position + new Vector3(0.15f, 0.15f, 0.05f), cYellow);
            var rr = Behaviour<LodgeReset>(reset, "Reset pins and balls", 2f);
            rr.items = items.ToArray();
            all.AddRange(items);
        }
    }

    static void BuildSkee()
    {
        var grp = Group("Skee-ball");
        var ticketsGo = new GameObject("Tickets");
        ticketsGo.transform.SetParent(grp, false);
        var tickets = Behaviour<LodgeTickets>(ticketsGo);
        tickets.display = Text("Score", grp, new Vector3(6.5f, L1 + 3.1f, 0.3f), Vector3.forward, new Vector2(4.5f, 0.8f), 0.3f, "Your score: 0", Hex("ffd23f"));
        var items = new List<VRCObjectSync>();
        for (int l = 0; l < 3; l++)
        {
            float x = 3.5f + l * 2f;
            // lane: you stand at z 9.5 and roll south up the ramp
            S.Box(new Vector3(x - 0.45f, L1, 3.2f), new Vector3(x + 0.45f, L1 + 0.7f, 8.6f), Hex("6b3a2a"));
            D.Floor(x - 0.38f, 3.2f, x + 0.38f, 8.6f, L1 + 0.71f, Hex("d9b77a"));
            S.Box(new Vector3(x - 0.5f, L1 + 0.7f, 3.2f), new Vector3(x - 0.42f, L1 + 1.0f, 8.6f), cWoodDark);
            S.Box(new Vector3(x + 0.42f, L1 + 0.7f, 3.2f), new Vector3(x + 0.5f, L1 + 1.0f, 8.6f), cWoodDark);
            // the ramp and the target
            var rot = Quaternion.Euler(25f, 0, 0);
            S.Box(new Vector3(x, L1 + 0.85f, 2.9f), new Vector3(0.8f, 0.05f, 0.7f), Hex("d9b77a"), rot);
            S.Box(new Vector3(x - 0.5f, L1, 0.6f), new Vector3(x + 0.5f, L1 + 2.6f, 2.5f), cBlack);
            int[] pts = { 10, 20, 30, 40, 50, 100 };
            for (int k = 0; k < 6; k++)
            {
                float hy = L1 + 1.05f + (k % 3) * 0.38f + (k >= 5 ? 0.35f : 0);
                float hx = k == 5 ? x - 0.3f : x - 0.25f + (k / 3) * 0.5f;
                if (k == 5) hx = x + 0.3f;
                var hole = new GameObject("Hole " + pts[k]);
                hole.transform.SetParent(grp, false);
                hole.transform.position = new Vector3(hx, hy, 2.55f);
                var bc = hole.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.size = new Vector3(0.22f, 0.2f, 0.25f);
                G.Disc(new Vector3(hx, hy, 2.52f) + Vector3.zero, 0.13f, k == 5 ? cRed : Hex("ffd23f"), 12, true);
                D.Box(new Vector3(hx, hy, 2.51f), new Vector3(0.24f, 0.24f, 0.01f), cBlack, Quaternion.identity);
                var s = Behaviour<LodgeSkee>(hole);
                s.points = pts[k];
                s.tickets = tickets;
                Text("pts", grp, new Vector3(hx, hy + 0.17f, 2.49f), Vector3.forward, new Vector2(0.3f, 0.1f), 0.08f, pts[k].ToString(), Color.white);
            }
            // a lip so balls sit in the target pocket
            S.Box(new Vector3(x - 0.5f, L1 + 0.7f, 2.5f), new Vector3(x + 0.5f, L1 + 0.9f, 2.6f), cBlack);
            for (int b = 0; b < 3; b++)
            {
                var ball = Pickup("SkeeBall " + (l + 1) + "-" + (b + 1), grp, new Vector3(x - 0.2f + b * 0.2f, L1 + 0.8f, 8.3f), Ball(0.07f, cBrown()), "SkeeBall", null, 0.4f, "Roll it");
                ball.AddComponent<SphereCollider>().radius = 0.07f;
                items.Add(ball.GetComponent<VRCObjectSync>());
            }
        }
        var reset = new GameObject("New game");
        reset.transform.SetParent(grp, false);
        reset.transform.position = new Vector3(9.8f, L1 + 1.2f, 9.2f);
        reset.AddComponent<BoxCollider>().size = new Vector3(0.5f, 0.3f, 0.1f);
        G.Box(reset.transform.position - new Vector3(0.25f, 0.15f, 0.05f), reset.transform.position + new Vector3(0.25f, 0.15f, 0.05f), cGreen);
        Text("Label", grp, reset.transform.position + Vector3.forward * 0.06f, Vector3.forward, new Vector2(0.5f, 0.3f), 0.1f, "New game", Color.white);
        var rr = Behaviour<LodgeReset>(reset, "New game", 2f);
        rr.items = items.ToArray();
        rr.alsoNotify = tickets;
        rr.alsoEvent = "ResetScore";
    }

    static Color cBrown() => Hex("8a5a33");

    static void BuildMiniGolf()
    {
        venueCount++;
        var grp = Group("Moonglow Mini Golf");
        float x0 = 16f, x1 = BX1, z0 = 0f, z1 = CorZ0, y = L1;
        D.Floor(x0 + 0.1f, z0 + 0.1f, x1 - 0.1f, z1 - 0.1f, y + 0.01f, Hex("0c0f22"));
        S.Wall(x0, z0, x0, z1, y, y + Ceil, Hex("10142a"));
        S.Wall(x0, z1, x0 + 4f, z1, y, y + Ceil, Hex("10142a"));
        S.Wall(x0 + 6f, z1, x1, z1, y, y + Ceil, Hex("10142a"));
        S.Wall(x0 + 4f, z1, x0 + 6f, z1, y + 3.1f, y + Ceil, Hex("10142a"));
        D.Box(new Vector3(x0, y + Ceil - 0.25f, z0), new Vector3(x1, y + Ceil - 0.2f, z1), Hex("070914"));   // black ceiling
        Sign(new Vector3(x0 + 5f, y + 3.7f, z1 + 0.25f), Vector3.forward, 4.8f, 0.95f, "7  Moonglow Mini Golf", "Nine glowing holes deep in the night forest", Hex("1d2a6b"), Hex("9dff57"));
        G.Disc(new Vector3(27.5f, y + 3.6f, 9.5f), 0.9f, Hex("fff6c8"), 20, false);   // the moon
        // nine short holes snaking through the room
        Vector2[] tees = { new Vector2(18f, 9f), new Vector2(21f, 9f), new Vector2(24f, 9f), new Vector2(27f, 9f),
                           new Vector2(27f, 5f), new Vector2(24f, 5f), new Vector2(21f, 5f), new Vector2(18f, 5f), new Vector2(18f, 1.6f) };
        Color[] neon = { Hex("37c8ff"), Hex("ff4fa8"), Hex("9dff57"), Hex("ffd23f") };
        for (int i = 0; i < tees.Length; i++)
        {
            Vector2 t = tees[i];
            bool lastRow = i == 8;
            float gx0 = t.x - 1.2f, gx1 = lastRow ? 28.6f : t.x + 1.2f, gz0 = t.y - 1.4f, gz1 = t.y + 1.2f;
            if (lastRow) { gz0 = 0.6f; gz1 = 2.6f; }
            D.Floor(gx0, gz0, gx1, gz1, y + 0.05f, Hex("1f7a3a"));
            Color edge = neon[i % neon.Length];
            S.Box(new Vector3(gx0, y, gz0 - 0.08f), new Vector3(gx1, y + 0.14f, gz0), edge);
            S.Box(new Vector3(gx0, y, gz1), new Vector3(gx1, y + 0.14f, gz1 + 0.08f), edge);
            S.Box(new Vector3(gx0 - 0.08f, y, gz0), new Vector3(gx0, y + 0.14f, gz1), edge);
            S.Box(new Vector3(gx1, y, gz0), new Vector3(gx1 + 0.08f, y + 0.14f, gz1), edge);
            G.Box(new Vector3(gx0, y + 0.13f, gz0 - 0.08f), new Vector3(gx1, y + 0.15f, gz0), edge);
            G.Box(new Vector3(gx0, y + 0.13f, gz1), new Vector3(gx1, y + 0.15f, gz1 + 0.08f), edge);
            Vector3 cup = lastRow ? new Vector3(28f, y + 0.06f, 1.6f) : new Vector3(t.x, y + 0.06f, gz0 + 0.4f);
            D.Disc(cup, 0.06f, cBlack, 10);
            D.Beam(cup, cup + Vector3.up * 0.7f, 0.015f, cWhite);
            G.Box(cup + new Vector3(0, 0.55f, 0), cup + new Vector3(0.2f, 0.7f, 0.02f), edge);
            Text("Hole", grp, new Vector3(t.x, y + 1.2f, gz1 + 0.1f), Vector3.back, new Vector2(0.6f, 0.3f), 0.2f, (i + 1).ToString(), edge);
            if (i % 2 == 0) { G.Cone(new Vector3(t.x + 0.6f, y + 0.05f, t.y - 0.2f), 0.25f, 0.6f, edge * 0.8f, 6); }
        }
        // balls and putters
        var items = new List<VRCObjectSync>();
        for (int i = 0; i < 6; i++)
        {
            var ball = Pickup("Golf ball " + (i + 1), grp, new Vector3(20f + i * 0.3f, y + 0.9f, 10.5f), Ball(0.03f, neon[i % 4]), "GolfBall" + (i % 4), null, 0.05f, "Golf ball");
            ball.AddComponent<SphereCollider>().radius = 0.03f;
            items.Add(ball.GetComponent<VRCObjectSync>());
            var pm = new LodgeMesh();
            pm.Box(new Vector3(0, 0.45f, 0), new Vector3(0.03f, 0.9f, 0.03f), cMetal, Quaternion.identity);
            pm.Box(new Vector3(0.05f, 0.02f, 0), new Vector3(0.14f, 0.04f, 0.04f), cBlack, Quaternion.identity);
            var putter = Pickup("Putter " + (i + 1), grp, new Vector3(23f + i * 0.35f, y + 0.85f, 10.6f), pm, "Putter", null, 0.4f, "Putter");
            var bc = putter.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.14f, 0.06f, 0.05f);
            bc.center = new Vector3(0.05f, 0.02f, 0);
            items.Add(putter.GetComponent<VRCObjectSync>());
        }
        S.Box(new Vector3(19.5f, y, 10.2f), new Vector3(25.5f, y + 0.8f, 10.9f), cWoodDark);
        var reset = new GameObject("Collect balls");
        reset.transform.SetParent(grp, false);
        reset.transform.position = new Vector3(26f, y + 1.2f, 10.8f);
        reset.AddComponent<BoxCollider>().size = new Vector3(0.4f, 0.3f, 0.1f);
        G.Box(reset.transform.position - new Vector3(0.2f, 0.15f, 0.05f), reset.transform.position + new Vector3(0.2f, 0.15f, 0.05f), Hex("9dff57"));
        Behaviour<LodgeReset>(reset, "Bring back the balls and putters", 2f).items = items.ToArray();
    }

    static void BuildSluice()
    {
        var grp = Group("Prospector's Sluice");
        float x0 = WX0, x1 = WX0 + 10f, z0 = 0f, z1 = CorZ0, y = L1;
        Venue("8", "Prospector's Sluice", "Pan a bag of rough and sift out real gemstones", x0, z0, x1, z1, y, 'N', cOrange, Hex("8a7a5c"));
        // the flume along the south wall: a long wooden trough with running water and a wheel at its east end
        const float ox = WX0 - 13f, oz = -10.6f;   // the flume layout below is drawn from (14, 13); this puts it in the room
        S.Box(new Vector3(ox + 14f, y, oz + 14.2f), new Vector3(ox + 21f, y + 0.9f, oz + 15.6f), cWood);
        var water = new LodgeMesh();
        water.Floor(ox + 14.15f, oz + 14.35f, ox + 20.85f, oz + 15.45f, y + 0.85f, Color.white);
        Emit("Sluice water", water, mRiver, false, grp);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            D.Beam(new Vector3(ox + 21.3f, y + 1.6f, oz + 14.9f), new Vector3(ox + 21.3f, y + 1.6f + Mathf.Sin(a) * 1.2f, oz + 14.9f + Mathf.Cos(a) * 1.2f), 0.12f, cWoodDark);
        }
        D.Cylinder(new Vector3(ox + 21.3f, y + 0.3f, oz + 14.9f), 0.12f, 1.3f, cWoodDark, 6, false);
        // the pan you press, and a gem that shows what you found
        var pan = new GameObject("Gem pan");
        pan.transform.SetParent(grp, false);
        pan.transform.position = new Vector3(ox + 17.5f, y + 1.0f, oz + 15.8f);
        pan.AddComponent<BoxCollider>().size = new Vector3(0.7f, 0.25f, 0.5f);
        D.Lathe(pan.transform.position, new[] { 0.35f, 0.32f, 0.05f }, new[] { 0.08f, 0.02f, 0f }, cMetal, 14, true);
        string[] gems = { "Quartz", "Amethyst", "Rose quartz", "Tiger's eye", "Citrine", "Emerald", "Ruby", "Sapphire" };
        int[] weights = { 30, 18, 16, 12, 10, 6, 5, 3 };
        Color[] cols = { Hex("eef3f7"), Hex("9b59d0"), Hex("f4a6c0"), Hex("b8862b"), Hex("f2c230"), Hex("2fbf6a"), Hex("d2183a"), Hex("2a5bd7") };
        var shows = new GameObject[gems.Length];
        for (int i = 0; i < gems.Length; i++)
        {
            var gm = new LodgeMesh();
            gm.Box(Vector3.zero, new Vector3(0.12f, 0.12f, 0.12f), cols[i], Quaternion.Euler(45, 0, 45));
            shows[i] = Part("Gem " + gems[i], pan.transform, pan.transform.position + Vector3.up * 0.15f, gm, mGlow, "Gem" + i);
            shows[i].SetActive(false);
        }
        var sl = Behaviour<LodgeSluice>(pan, "Sift a scoop of rough", 2.5f);
        sl.gems = gems;
        sl.weights = weights;
        sl.gemShows = shows;
        sl.display = Board(new Vector3(x1 - 0.15f, y + 2.2f, 5.5f), Vector3.left, 3.4f, 1.6f, "Press the pan to sift a scoop of rough.", Hex("3b2412"));
    }

    // ------------------------------------------------------------------ suites

    static void BuildSuites()
    {
        // corridors in every wing and level
        foreach (var y in new[] { L1, L2, L3, L4 })
        {
            Color carpet = y == L1 ? Hex("54616b") : Hex("6b2f2a");
            D.Floor(WX0, CorZ0, BX0, CorZ1, y + 0.01f, carpet);
            D.Floor(BX1, CorZ0, EX1, CorZ1, y + 0.01f, carpet);
            for (float x = WX0 + 3f; x < EX1; x += 6f)
            {
                if (x > BX0 && x < BX1) continue;
                G.Box(new Vector3(x - 0.3f, y + Ceil - 0.06f, 12.2f), new Vector3(x + 0.3f, y + Ceil - 0.02f, 12.8f), Hex("ffe9b8"));
            }
        }
        // Level 1 west wing: the attractions (gem sluice and Lantern Quest hall, built elsewhere), closed off to the north
        S.Wall(WX0, CorZ1, BX0, CorZ1, L1, L1 + Ceil, cWall);
        // Level 2 west: conference center on the south side, suites on the north
        string[] halls = { "Aspen Hall", "Birch Hall", "Cedar Hall" };
        for (int i = 0; i < 3; i++)
        {
            float x0 = BX0 - 10f * (i + 1), x1 = x0 + 10f;
            Venue(null, halls[i], "Conference center \u00b7 seats 120", x0, 0f, x1, CorZ0, L2, 'N', cBlue, Hex("3a4652"));
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 5; c++)
                    LBox(S, new Vector3(x0 + 2f + c * 1.5f, L2, 3f + r * 1.6f), Quaternion.identity, new Vector3(0, 0.23f, 0), new Vector3(0.45f, 0.46f, 0.45f), cFabric);
        }
        // closed guest-room doors along the other corridors
        foreach (var y in new[] { L1, L2, L3, L4 })
        {
            int lv = Level(y);
            // west wing: suites on Levels 2 (north side only) to 4; east wing: every level but 2, which holds the sample suites
            if (y != L1) DoorRow(WX0, BX0, y, lv * 1000 + 201, y != L2);
            if (y != L2) DoorRow(BX1, EX1, y, lv * 1000 + 101);
        }
        // Level 2 east: ten sample suites to walk through
        var types = new[]
        {
            ("Family Suite", "Sleeps 6 \u00b7 2 queens, full sleeper sofa, TV, mini-fridge, patio"),
            ("Family Fireplace Suite", "Sleeps 6 \u00b7 2 queens, full sleeper sofa, fireplace, 2 TVs"),
            ("Luxury King Suite", "Sleeps 4 \u00b7 king, full sleeper sofa, TV, mini-fridge, balcony"),
            ("Queen Sofa Suite", "Sleeps 4 \u00b7 queen, full sleeper sofa, accessible bathtub"),
            ("Whirlpool Fireplace Suite", "Sleeps 4 \u00b7 king, sleeper sofa, private whirlpool, fireplace"),
            ("Cub Cabin Suite", "Sleeps 7 \u00b7 queen, sleeper sofa, kids' clubhouse with bunks and a twin"),
            ("Bunk Den Suite", "Sleeps 6 \u00b7 queen, sleeper sofa, log-walled den with bunk beds"),
            ("Camp-Out Suite", "Sleeps 6 \u00b7 queen, sleeper sofa, kids' camping tent with bunks"),
            ("Big Timber Suite", "Sleeps 8 \u00b7 two bedrooms, 3 queens, sleeper sofa, fireplace"),
            ("Deluxe Bunk Den Suite", "Sleeps 12 \u00b7 log den + bedroom, 3 queens, bunks, 2 sleeper sofas"),
        };
        float w = (EX1 - BX1) / 5f;
        for (int i = 0; i < 10; i++)
        {
            bool south = i < 5;
            float x0 = BX1 + (i % 5) * w, x1 = x0 + w;
            float z0 = south ? 0f : CorZ1, z1 = south ? CorZ0 : WZ1;
            Suite(i, 2101 + i, types[i].Item1, types[i].Item2, x0, z0, x1, z1, L2, south);
        }
    }

    static void DoorRow(float x0, float x1, float y, int first, bool southSide = true)
    {
        int n = first;
        for (float x = x0 + 3f; x < x1 - 2f; x += 6f)
        {
            foreach (var south in new[] { true, false })
            {
                if (south && !southSide) continue;
                float z = south ? CorZ0 : CorZ1;
                Vector3 f = south ? Vector3.forward : Vector3.back;
                S.Wall(x - 3f, z, x + 3f, z, y, y + Ceil, cWall);
                D.Box(new Vector3(x - 0.5f, y, z - 0.06f), new Vector3(x + 0.5f, y + 2.2f, z + 0.06f), cWood);
                D.Box(new Vector3(x + 0.3f, y + 1.0f, z + (south ? 0.06f : -0.1f)), new Vector3(x + 0.38f, y + 1.2f, z + (south ? 0.1f : -0.06f)), cMetal);
                Text("Room", Group("Signs"), new Vector3(x + 0.8f, y + 1.6f, z + f.z * 0.08f), f, new Vector2(0.4f, 0.2f), 0.12f, (n++).ToString(), Hex("3b2412"));
                // the suite behind the door: walls only
                float z2 = south ? 0f : WZ1;
                S.Wall(x - 3f, Mathf.Min(z, z2), x - 3f, Mathf.Max(z, z2), y, y + Ceil, cWall);
            }
        }
    }

    /// <summary>One furnished sample suite. The door faces the corridor; the far wall has the window and patio or balcony.</summary>
    static void Suite(int kind, int number, string name, string facts, float x0, float z0, float x1, float z1, float y, bool south)
    {
        suiteCount++;
        float top = y + Ceil;
        float doorZ = south ? z1 : z0, farZ = south ? z0 : z1;
        Vector3 inward = south ? Vector3.back : Vector3.forward;   // from the door into the suite
        float cx = (x0 + x1) * 0.5f;
        // walls: party walls, corridor wall with a doorway, window wall
        S.Wall(x0, z0, x0, z1, y, top, cWallWarm);
        S.Wall(x1, z0, x1, z1, y, top, cWallWarm);
        S.Wall(x0, doorZ, cx - 0.6f, doorZ, y, top, cWall);
        S.Wall(cx + 0.6f, doorZ, x1, doorZ, y, top, cWall);
        S.Wall(cx - 0.6f, doorZ, cx + 0.6f, doorZ, y + 2.3f, top, cWall);
        D.Floor(x0 + 0.1f, Mathf.Min(z0, z1) + 0.1f, x1 - 0.1f, Mathf.Max(z0, z1) - 0.1f, y + 0.015f, Hex("8b7a62"));
        G.Box(new Vector3(x0 + 0.8f, y + 1.0f, farZ - 0.02f), new Vector3(x1 - 0.8f, y + 2.6f, farZ + 0.02f), Hex("cfe9f7"));
        Text("Number", Group("Signs"), new Vector3(cx + 1.1f, y + 1.7f, doorZ - inward.z * 0.12f), -inward, new Vector2(1.6f, 0.5f), 0.2f, "<b>" + number + "</b>\n<size=60%>" + name + "</size>", Hex("3b2412"));
        // balcony or patio outside the window wall
        if (south) D.Floor(x0 + 0.5f, -2.2f, x1 - 0.5f, -0.1f, y + 0.02f, cStone);
        else
        {
            S.Box(new Vector3(x0 + 0.5f, y - 0.25f, farZ), new Vector3(x1 - 0.5f, y, farZ + 2f), cWood);
            D.Beam(new Vector3(x0 + 0.5f, y + 1f, farZ + 2f), new Vector3(x1 - 0.5f, y + 1f, farZ + 2f), 0.08f, cLog);
        }

        // local frame: origin at the room centre, +Z points from the door toward the window
        Vector3 o = new Vector3(cx, y, (z0 + z1) * 0.5f);
        Quaternion r = Quaternion.LookRotation(-inward);
        r = Quaternion.LookRotation(south ? Vector3.back : Vector3.forward);
        float depth = Mathf.Abs(z1 - z0), width = x1 - x0;
        System.Action<Vector3, Vector3, Color, bool> box = (c, s, col, solid) => LBox(solid ? S : D, o, r, c, s, col);

        // amenities every suite has: a kitchenette by the door
        float kz = -depth * 0.5f + 0.6f;
        box(new Vector3(-width * 0.5f + 0.4f, 0.45f, kz + 0.9f), new Vector3(0.6f, 0.9f, 1.8f), cWood, true);              // counter
        box(new Vector3(-width * 0.5f + 0.4f, 0.4f, kz + 0.3f), new Vector3(0.5f, 0.8f, 0.5f), cWhite, false);              // mini-fridge
        box(new Vector3(-width * 0.5f + 0.4f, 1.05f, kz + 0.5f), new Vector3(0.4f, 0.25f, 0.35f), cBlack, false);           // microwave
        box(new Vector3(-width * 0.5f + 0.4f, 1.02f, kz + 1.2f), new Vector3(0.18f, 0.25f, 0.2f), cRed, false);             // coffee maker
        box(new Vector3(-width * 0.5f + 0.4f, 0.2f, kz + 1.5f), new Vector3(0.4f, 0.35f, 0.4f), cStoneDark, false);         // safe
        // bathroom in the corner by the door
        float bw = 2.2f, bd = 2.4f;
        Vector3 bc = new Vector3(width * 0.5f - bw * 0.5f, 0, -depth * 0.5f + bd * 0.5f);
        box(bc + new Vector3(-bw * 0.5f, Ceil * 0.5f, 0.2f), new Vector3(0.12f, Ceil, bd - 0.4f), cWall, true);
        box(bc + new Vector3(0.2f, Ceil * 0.5f, bd * 0.5f), new Vector3(bw - 0.4f, Ceil, 0.12f), cWall, true);
        box(bc + new Vector3(0.4f, 0.25f, -0.2f), new Vector3(1.4f, 0.5f, 0.8f), cWhite, true);                           // tub
        box(bc + new Vector3(-0.5f, 0.4f, 0.6f), new Vector3(0.45f, 0.8f, 0.4f), cWhite, false);                           // sink
        box(bc + new Vector3(-0.5f, 1.4f, 0.79f), new Vector3(0.5f, 0.6f, 0.02f), cGlass, false);                           // mirror
        box(bc + new Vector3(-0.55f, 1.0f, 0.75f), new Vector3(0.1f, 0.18f, 0.06f), cBlack, false);                         // hair dryer

        Color quilt = new[] { Hex("2f4f3a"), Hex("6b2f2a"), Hex("3d5a80"), Hex("8a5a33") }[kind % 4];
        float back = depth * 0.5f - 1.4f;   // the window end
        switch (kind)
        {
            case 0: case 1:
                Bed(o, r, new Vector3(-1.1f, 0, back - 0.3f), 1.5f, quilt);
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                Sofa(o, r, new Vector3(0, 0, -0.6f));
                Tv(o, r, new Vector3(0, 1.3f, -depth * 0.5f + 2.7f));
                if (kind == 1) Fireplace(o, r, new Vector3(width * 0.5f - 0.3f, 0, 0.6f));
                break;
            case 2:
                Bed(o, r, new Vector3(0, 0, back - 0.3f), 1.9f, quilt);
                Sofa(o, r, new Vector3(0, 0, -0.6f));
                Tv(o, r, new Vector3(0, 1.3f, -depth * 0.5f + 2.7f));
                break;
            case 3:
                Bed(o, r, new Vector3(0, 0, back - 0.3f), 1.5f, quilt);
                Sofa(o, r, new Vector3(0, 0, -0.6f));
                box(bc + new Vector3(0.4f, 0.85f, 0.15f), new Vector3(0.05f, 0.05f, 0.6f), cMetal, false);   // grab bar
                break;
            case 4:
                Bed(o, r, new Vector3(-0.8f, 0, back - 0.3f), 1.9f, quilt);
                Sofa(o, r, new Vector3(-0.8f, 0, -0.6f));
                Fireplace(o, r, new Vector3(-width * 0.5f + 0.3f, 0, 1.5f));
                LBox(S, o, r, new Vector3(width * 0.5f - 1.1f, 0.3f, 0.6f), new Vector3(1.6f, 0.6f, 1.6f), cStone);
                LBox(G, o, r, new Vector3(width * 0.5f - 1.1f, 0.58f, 0.6f), new Vector3(1.3f, 0.04f, 1.3f), Hex("7fd3f0"));
                break;
            case 5:
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                Sofa(o, r, new Vector3(1.1f, 0, -0.6f));
                // the kids' clubhouse: a little cabin with a porch roof, bunk and twin inside
                LogWalls(o, r, new Vector3(-1.2f, 0, back - 0.9f), 2.2f, 2.6f, Hex("c58a4a"));
                LBox(D, o, r, new Vector3(-1.2f, 2.5f, back - 0.9f), new Vector3(2.6f, 0.2f, 3f), cRed);
                Bunk(o, r, new Vector3(-1.5f, 0, back - 0.5f));
                Bed(o, r, new Vector3(-0.6f, 0, back - 1.6f), 1.0f, cYellow);
                break;
            case 6:
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                Sofa(o, r, new Vector3(1.1f, 0, -0.6f));
                LogWalls(o, r, new Vector3(-1.2f, 0, back - 0.8f), 2.2f, 2.4f, cLog);
                Bunk(o, r, new Vector3(-1.4f, 0, back - 0.6f));
                LBox(G, o, r, new Vector3(-0.3f, 1.8f, back - 0.8f), new Vector3(0.06f, 0.4f, 0.6f), Hex("ffd27a"));   // lantern light
                break;
            case 7:
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                Sofa(o, r, new Vector3(1.1f, 0, -0.6f));
                Tv(o, r, new Vector3(0, 1.3f, -depth * 0.5f + 2.7f));
                LodgeMesh tent = D;
                tent.Pyramid(o + r * new Vector3(-1.2f, 0, back - 0.8f), 2.2f, 2.4f, 2.4f, Hex("e0a72e"), 0.1f);
                Bunk(o, r, new Vector3(-1.2f, 0, back - 0.8f));
                break;
            case 8:
                Bed(o, r, new Vector3(-1.1f, 0, back - 0.3f), 1.5f, quilt);
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                LBox(S, o, r, new Vector3(0, Ceil * 0.5f, back - 1.9f), new Vector3(width - 2.6f, Ceil, 0.12f), cWallWarm);   // bedroom wall
                Bed(o, r, new Vector3(-1.1f, 0, -0.2f), 1.5f, Hex("6b2f2a"));
                Sofa(o, r, new Vector3(1.2f, 0, -0.9f));
                Fireplace(o, r, new Vector3(width * 0.5f - 0.3f, 0, -0.2f));
                break;
            default:
                Bed(o, r, new Vector3(1.1f, 0, back - 0.3f), 1.5f, quilt);
                Bed(o, r, new Vector3(1.1f, 0, back - 2.6f), 1.5f, quilt);
                LogWalls(o, r, new Vector3(-1.2f, 0, back - 0.8f), 2.2f, 2.4f, cLog);
                Bunk(o, r, new Vector3(-1.4f, 0, back - 0.6f));
                Bed(o, r, new Vector3(-1.2f, 0, -0.3f), 1.5f, Hex("2f4f3a"));
                Sofa(o, r, new Vector3(0.9f, 0, -1.2f));
                break;
        }
        // the card by the door
        var card = o + r * new Vector3(-width * 0.5f + 0.06f, 1.6f, -depth * 0.5f + 2.6f);
        Board(card, r * Vector3.right, 1.6f, 1.1f, "<b>" + name + "</b>\n" + facts + "\n\nIn every suite: mini-fridge, microwave, coffee maker, hair dryer and safe.", Hex("2f4f3a"));
    }

    static void Bed(Vector3 o, Quaternion r, Vector3 at, float w, Color quilt)
    {
        LBox(S, o, r, at + new Vector3(0, 0.25f, 0), new Vector3(w, 0.5f, 2.0f), cWoodDark);
        LBox(D, o, r, at + new Vector3(0, 0.56f, -0.05f), new Vector3(w - 0.05f, 0.14f, 1.85f), quilt);
        LBox(D, o, r, at + new Vector3(0, 0.62f, 0.75f), new Vector3(w - 0.2f, 0.12f, 0.35f), cPillow);
        LBox(S, o, r, at + new Vector3(0, 0.7f, 1.02f), new Vector3(w + 0.1f, 1.4f, 0.12f), cLog);     // headboard (at the window end)
    }

    static void Bunk(Vector3 o, Quaternion r, Vector3 at)
    {
        LBox(S, o, r, at + new Vector3(0, 0.22f, 0), new Vector3(1.0f, 0.44f, 2.0f), cLog);
        LBox(D, o, r, at + new Vector3(0, 0.5f, 0), new Vector3(0.95f, 0.12f, 1.9f), cRed);
        LBox(S, o, r, at + new Vector3(0, 1.5f, 0), new Vector3(1.0f, 0.12f, 2.0f), cLog);
        LBox(D, o, r, at + new Vector3(0, 1.62f, 0), new Vector3(0.95f, 0.12f, 1.9f), cBlue);
        foreach (var dx in new[] { -0.5f, 0.5f })
            foreach (var dz in new[] { -1f, 1f })
                LBox(D, o, r, at + new Vector3(dx, 1.0f, dz), new Vector3(0.1f, 2f, 0.1f), cLog);
        for (int i = 0; i < 4; i++) LBox(D, o, r, at + new Vector3(0.55f, 0.4f + i * 0.35f, -0.8f), new Vector3(0.05f, 0.04f, 0.4f), cLog);
    }

    static void Sofa(Vector3 o, Quaternion r, Vector3 at)
    {
        LBox(S, o, r, at + new Vector3(0, 0.22f, 0), new Vector3(1.9f, 0.44f, 0.85f), cSofa);
        LBox(D, o, r, at + new Vector3(0, 0.6f, -0.35f), new Vector3(1.9f, 0.5f, 0.2f), cSofa);
        LBox(D, o, r, at + new Vector3(0.95f, 0.38f, 0), new Vector3(0.2f, 0.32f, 0.85f), cSofa * 0.9f);
        LBox(D, o, r, at + new Vector3(-0.95f, 0.38f, 0), new Vector3(0.2f, 0.32f, 0.85f), cSofa * 0.9f);
    }

    static void Tv(Vector3 o, Quaternion r, Vector3 at)
    {
        LBox(S, o, r, at + new Vector3(0, -0.85f, 0), new Vector3(1.4f, 0.6f, 0.45f), cWoodDark);
        LBox(G, o, r, at, new Vector3(1.2f, 0.7f, 0.05f), Hex("223040"));
    }

    static void Fireplace(Vector3 o, Quaternion r, Vector3 at)
    {
        LBox(S, o, r, at + new Vector3(0, 0.8f, 0), new Vector3(0.5f, 1.6f, 1.4f), cStone);
        LBox(G, o, r, at + new Vector3(-0.26f, 0.4f, 0), new Vector3(0.02f, 0.4f, 0.7f), Hex("ff7a1a"));
        LBox(D, o, r, at + new Vector3(-0.1f, 1.62f, 0), new Vector3(0.7f, 0.08f, 1.6f), cLog);
    }

    static void LogWalls(Vector3 o, Quaternion r, Vector3 at, float w, float d, Color col)
    {
        for (int i = 0; i < 6; i++)
        {
            float h = 0.15f + i * 0.33f;
            LBox(D, o, r, at + new Vector3(-w * 0.5f, h, 0), new Vector3(0.22f, 0.3f, d), col * (i % 2 == 0 ? 1f : 0.9f));
            LBox(D, o, r, at + new Vector3(0, h, d * 0.5f), new Vector3(w, 0.3f, 0.22f), col * (i % 2 == 0 ? 0.95f : 0.88f));
        }
    }

    // ------------------------------------------------------------------ directories and the day's events

    static void BuildDirectories()
    {
        string l1 = "<b>Level 1</b>  Water park & every attraction\n" +
                    "Timber Falls Water Park (through 2 Splash Services)\n2 Splash Services \u00b7 towels, life jackets, lockers\n" +
                    "4 Little Pine Lanes \u00b7 mini bowling\n5 Aurora Arcade \u00b7 open 24 hours\n6 Lantern Quest & Shadow Lantern \u00b7 west wing\n" +
                    "7 Moonglow Mini Golf\n8 Prospector's Sluice \u00b7 west wing\n9 Howling Hearth Pizzeria\n11 Snowdrift Creamery\n" +
                    "17 Paddle & Towel Swim Shop\n19 Stuff-a-Cub Workshop\n21 Evergreen Room";
        string l2 = "<b>Level 2</b>  Lobby\n1 Front Desk & Guest Services\n12 Moose Hall Buffet\n" +
                    "13 Ember Grill\n14 Trailhead Coffee\n15 Birchwood Market\n18 Sugar Pine Candy Co.\n20 Trading Post\n" +
                    "Fireside Hearth \u00b7 story time\nConference center, west wing\nSample suites 2101\u20132110, east wing";
        string l34 = "<b>Levels 3 & 4</b>  Guest suites, east and west wings";
        string text = l34 + "\n\n" + l2 + "\n\n" + l1;
        Board(new Vector3(-12.5f, L2 + 2f, 0.25f), Vector3.forward, 3.4f, 4f, "<b>Lodge directory</b>\n\n" + text, Hex("2f4f3a"));
        S.Wall(BX0, CorZ1, StairW.xMin, CorZ1, L1, L1 + Ceil, cWall);
        Board(new Vector3(-36f, L1 + 2f, CorZ1 - 0.15f), Vector3.back, 3.2f, 3.8f, "<b>Lodge directory</b>\n\n" + text, Hex("2f4f3a"));
        Board(new Vector3(-6f, L3 + 2f, 0.25f), Vector3.forward, 3.4f, 3.8f, "<b>Lodge directory</b>\n\n" + text, Hex("2f4f3a"));
        Board(new Vector3(-6f, L4 + 2f, 0.25f), Vector3.forward, 3.4f, 3.8f, "<b>Lodge directory</b>\n\n" + text, Hex("2f4f3a"));

        // the events board in the lobby
        var go = new GameObject("Today at the lodge");
        go.transform.SetParent(root, false);
        var sch = Behaviour<LodgeSchedule>(go);
        sch.events = new[] { "Family Yoga Tails", "Arts & Crafts", "Lantern Quest welcome ceremony", "Meet the Pinecrest Pals", "Fireside story time", "Glow dance party" };
        sch.places = new[] { "Fireside Hearth, Level 2", "Lobby, Level 2", "Lantern Quest hall, Level 1", "Lobby and water park", "Fireside Hearth, Level 2", "Water park deck, Level 1" };
        sch.startHours = new[] { 9f, 11f, 13f, 15.5f, 19f, 20.5f };
        sch.lengthHours = new[] { 0.75f, 1.5f, 0.5f, 1f, 0.5f, 1f };
        // a free-standing easel in the lobby, facing the doors
        var at = new Vector3(-6.5f, L2 + 1.9f, 9f);
        sch.display = Board(at, Vector3.back, 3.6f, 2.8f, "Today at the lodge", Hex("3b2412"));
        D.Box(new Vector3(-8.2f, L2, 9.05f), new Vector3(-8.05f, L2 + 3.3f, 9.2f), cWoodDark);
        D.Box(new Vector3(-4.95f, L2, 9.05f), new Vector3(-4.8f, L2 + 3.3f, 9.2f), cWoodDark);
    }
}
#endif
