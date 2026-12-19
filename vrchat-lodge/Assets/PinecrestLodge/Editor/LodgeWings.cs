#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using VRC.SDK3.Components;

/// <summary>
/// The guest wings, laid out like the resort map: each wing runs straight out of the main building,
/// then bends and angles away to the north, so the two wings open round the water park in a wide V.
/// A wing is described by its corridor's centre line; walls, floors, roofs, windows and room doors
/// are all built along that line, with mitred corners at the bend. Also here: the ballrooms off the
/// east wing, and the attractions the map adds (laser tag, virtual reality and the outdoor ropes course).
/// </summary>
public static partial class LodgeWorldBuilder
{
    class Wing
    {
        public string name;
        public Vector2[] line;       // corridor centre line, from the main building outward (x, z)
        public bool east;
        public int roomBase;         // room numbers on each level start at level*1000 + roomBase
    }

    // offsets from the corridor centre line, measured toward the wing's outer (front) side
    const float WingOuter = 12.5f, WingInner = -9.5f, CorHalf = 1.5f;

    static readonly Wing WestWing = new Wing
    {
        name = "West wing", east = false, roomBase = 201,
        line = new[] { new Vector2(BX0, 12.5f), new Vector2(-84f, 12.5f), new Vector2(-84f - 49.5f, 12.5f + 49.5f) },
    };
    static readonly Wing EastWing = new Wing
    {
        name = "East wing", east = true, roomBase = 101,
        line = new[] { new Vector2(BX1, 12.5f), new Vector2(EX1, 12.5f), new Vector2(EX1 + 0.574f * 60f, 12.5f + 0.819f * 60f) },
    };
    static Wing[] Wings => new[] { WestWing, EastWing };

    /// <summary>The ballrooms sit on the inner side of the east wing's angled run, between these distances along it.</summary>
    const float Ball23S0 = 14f, Ball23S1 = 36f, Ball23Depth = 18f, Ball24S0 = 38f, Ball24S1 = 52f, Ball24Depth = 14f;

    static Vector2 OuterNormal(Wing w, Vector2 dir) => w.east ? new Vector2(dir.y, -dir.x) : new Vector2(-dir.y, dir.x);
    static Vector3 V3(Vector2 p, float y) => new Vector3(p.x, y, p.y);

    /// <summary>The wing's centre line moved sideways by <paramref name="off"/>, with mitred corners.</summary>
    static Vector2[] WingOffset(Wing w, float off)
    {
        var c = w.line;
        int n = c.Length;
        var r = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 nPrev = i > 0 ? OuterNormal(w, (c[i] - c[i - 1]).normalized) : Vector2.zero;
            Vector2 nNext = i < n - 1 ? OuterNormal(w, (c[i + 1] - c[i]).normalized) : Vector2.zero;
            if (i == 0) r[i] = c[i] + nNext * off;
            else if (i == n - 1) r[i] = c[i] + nPrev * off;
            else
            {
                Vector2 m = (nPrev + nNext).normalized;
                r[i] = c[i] + m * (off / Vector2.Dot(m, nPrev));
            }
        }
        return r;
    }

    /// <summary>How far (x, z) is from either wing's centre line, for keeping trees out of the building.</summary>
    static float WingDistance(float x, float z)
    {
        float best = float.MaxValue;
        var p = new Vector2(x, z);
        foreach (var w in Wings)
            for (int i = 0; i < w.line.Length - 1; i++)
            {
                Vector2 a = w.line[i], b = w.line[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
        return best;
    }

    /// <summary>True inside the ballrooms' footprint (with a margin), off the east wing's angled run.</summary>
    static bool InBallrooms(float x, float z)
    {
        Vector2 bend = EastWing.line[1], dir = (EastWing.line[2] - bend).normalized;
        Vector2 into = -OuterNormal(EastWing, dir), p = new Vector2(x, z) - bend;
        float t = Vector2.Dot(p, dir), d = Vector2.Dot(p, into);
        return t > Ball23S0 - 4f && t < Ball24S1 + 4f && d > 0f && d < -WingInner + Ball23Depth + 4f;
    }

    /// <summary>A wall from a to b, leaving out the gaps listed as distances along it.</summary>
    static void WallWithGaps(Vector2 a, Vector2 b, float y0, float y1, Color col, List<Vector2> gaps)
    {
        float len = Vector2.Distance(a, b);
        Vector2 d = (b - a) / len;
        var cuts = new List<float> { 0f };
        if (gaps != null)
        {
            gaps.Sort((p, q) => p.x.CompareTo(q.x));
            foreach (var g in gaps) { cuts.Add(Mathf.Clamp(g.x, 0, len)); cuts.Add(Mathf.Clamp(g.y, 0, len)); }
        }
        cuts.Add(len);
        for (int i = 0; i + 1 < cuts.Count; i += 2)
        {
            if (cuts[i + 1] - cuts[i] < 0.05f) continue;
            Vector2 p = a + d * cuts[i], q = a + d * cuts[i + 1];
            S.Wall(p.x, p.y, q.x, q.y, y0, y1, col);
        }
        // the wall over each gap, above door height
        if (gaps != null)
            foreach (var g in gaps)
            {
                Vector2 p = a + d * Mathf.Clamp(g.x, 0, len), q = a + d * Mathf.Clamp(g.y, 0, len);
                S.Wall(p.x, p.y, q.x, q.y, y0 + 3f, y1, col);
            }
    }

    static void BuildWings()
    {
        foreach (var w in Wings) BuildWing(w);
        BuildBallrooms();
    }

    static void BuildWing(Wing w)
    {
        var outer = WingOffset(w, WingOuter);
        var inner = WingOffset(w, WingInner);
        var corO = WingOffset(w, CorHalf);
        var corI = WingOffset(w, -CorHalf);
        int segs = w.line.Length - 1;
        float[] levels = { L1, L2, L3, L4 };

        foreach (var y in levels)
        {
            int lv = Level(y);
            Color floorCol = y == L1 ? cTile : y == L2 ? cCarpet : cCarpet2;
            Color carpet = y == L1 ? Hex("54616b") : Hex("6b2f2a");
            // the Level 1 floor sits a hair above the lawn so the two don't flicker
            float fy = y == L1 ? y + 0.02f : y;
            int room = lv * 1000 + w.roomBase;
            for (int s = 0; s < segs; s++)
            {
                Vector2 a = w.line[s], b = w.line[s + 1];
                Vector2 dir = (b - a).normalized;
                Vector2 nrm = OuterNormal(w, dir);
                float len = Vector2.Distance(a, b);

                // floor slab, and its underside for the level below
                S.Quad(V3(outer[s], fy), V3(outer[s + 1], fy), V3(inner[s + 1], fy), V3(inner[s], fy), floorCol, Vector3.up);
                if (y != L1) D.Quad(V3(outer[s], fy - 0.3f), V3(outer[s + 1], fy - 0.3f), V3(inner[s + 1], fy - 0.3f), V3(inner[s], fy - 0.3f), Hex("efe6d2"), Vector3.down);
                // corridor carpet and ceiling lights
                D.Quad(V3(corO[s], fy + 0.01f), V3(corO[s + 1], fy + 0.01f), V3(corI[s + 1], fy + 0.01f), V3(corI[s], fy + 0.01f), carpet, Vector3.up);
                for (float t = 3f; t < len; t += 6f)
                {
                    Vector2 p = a + dir * t;
                    G.Box(V3(p, y + Ceil - 0.04f), new Vector3(0.6f, 0.04f, 0.6f), Hex("ffe9b8"), Quaternion.LookRotation(V3(dir, 0)));
                }

                // outer and inner walls; Level 1's front is underground on the straight run, so no windows there
                var innerGaps = InnerWallGaps(w, s, y, inner[s], dir);
                S.Wall(outer[s].x, outer[s].y, outer[s + 1].x, outer[s + 1].y, y, y + 5f, cWallWarm);
                WallWithGaps(inner[s], inner[s + 1], y, y + 5f, cWallWarm, innerGaps);
                bool frontUnderground = y == L1 && s == 0;
                // timber band at the floor line, and a stone base on Level 1 where it's above ground
                if (y != L1)
                {
                    Band(outer[s], outer[s + 1], nrm, y - 0.2f, y + 0.12f, 0.16f, cTimber);
                    Band(inner[s], inner[s + 1], -nrm, y - 0.2f, y + 0.12f, 0.16f, cTimber);
                }
                else
                {
                    if (!frontUnderground) Band(outer[s], outer[s + 1], nrm, 0f, 1.1f, 0.25f, cStone);
                    if (innerGaps == null) Band(inner[s], inner[s + 1], -nrm, 0f, 1.1f, 0.25f, cStone);
                }
                if (y == L2 && s == 0) Band(outer[s], outer[s + 1], nrm, L2, L2 + 1.1f, 0.25f, cStone);
                WingWindows(outer[s], outer[s + 1], nrm, y, frontUnderground ? 0f : 1f);
                if (innerGaps == null) WingWindows(inner[s], inner[s + 1], -nrm, y, 1f);

                // guest rooms either side of the corridor, keeping clear of the bend
                float s0 = s == 0 ? 3f : 9f, sEnd = len - (s == segs - 1 ? 3f : 9f);
                foreach (var side in new[] { 1f, -1f })
                {
                    float far = side > 0 ? WingOuter : WingInner;
                    bool run = false;
                    float lastEnd = 0f;
                    for (float t = s0; t + 3f <= sEnd + 0.01f; t += 6f)
                    {
                        if (SkipRoom(w, s, y, side, t)) { if (run) Partition(a, dir, nrm, lastEnd, side, far, y); run = false; continue; }
                        Partition(a, dir, nrm, t - 3f, side, far, y);
                        RoomDoor(a, dir, nrm, t, side, y, room++);
                        run = true;
                        lastEnd = t + 3f;
                    }
                    if (run) Partition(a, dir, nrm, lastEnd, side, far, y);
                }
            }
            // the far end of the wing
            int e = w.line.Length - 1;
            S.Wall(outer[e].x, outer[e].y, inner[e].x, inner[e].y, y, y + 5f, cWallWarm);
            // a direction sign at the bend, for guests walking back from the far end
            Vector2 bend = w.line[1];
            Vector2 outDir1 = (w.line[2] - w.line[1]).normalized;
            Sign(V3(bend, y + 3.3f), V3(outDir1, 0), 2.6f, 0.6f, "Main lodge this way", "Elevator, stairs and lobby", cWoodDark, Hex("f3d9a6"));
        }

        // roof slab over Level 4, and a gable roof following the wing round its bend
        float ry = L4 + 5f;
        var eaveO = WingOffset(w, WingOuter + 0.5f);
        var eaveI = WingOffset(w, WingInner - 0.5f);
        var ridge = WingOffset(w, (WingOuter + WingInner) * 0.5f);
        for (int s = 0; s < segs; s++)
        {
            Vector2 nrm = OuterNormal(w, (w.line[s + 1] - w.line[s]).normalized);
            S.Quad(V3(outer[s], ry), V3(outer[s + 1], ry), V3(inner[s + 1], ry), V3(inner[s], ry), cRoof, Vector3.up);
            D.Quad(V3(outer[s], ry - 0.3f), V3(outer[s + 1], ry - 0.3f), V3(inner[s + 1], ry - 0.3f), V3(inner[s], ry - 0.3f), Hex("efe6d2"), Vector3.down);
            S.Quad(V3(eaveO[s], ry), V3(eaveO[s + 1], ry), V3(ridge[s + 1], ry + 4f), V3(ridge[s], ry + 4f), cRoofGreen, new Vector3(nrm.x, 2.5f, nrm.y));
            S.Quad(V3(eaveI[s], ry), V3(eaveI[s + 1], ry), V3(ridge[s + 1], ry + 4f), V3(ridge[s], ry + 4f), cRoofGreen, new Vector3(-nrm.x, 2.5f, -nrm.y));
        }
        int last = w.line.Length - 1;
        Vector2 outDir = (w.line[last] - w.line[last - 1]).normalized;
        S.Tri(V3(eaveO[last], ry), V3(eaveI[last], ry), V3(ridge[last], ry + 4f), cTimber, V3(outDir, 0));
        // log posts at the far corners
        foreach (var p in new[] { outer[last], inner[last], outer[1] })
            D.Cylinder(V3(p, 0f), 0.35f, ry, cLog, 8, false);
    }

    static void WingWindows(Vector2 a, Vector2 b, Vector2 outward, float y, float on)
    {
        if (on <= 0f) return;
        float len = Vector2.Distance(a, b);
        Vector2 d = (b - a) / len;
        var rot = Quaternion.LookRotation(V3(outward, 0));
        for (float t = 2f; t < len - 1.5f; t += 3.6f)
        {
            Vector2 p = a + d * t + outward * 0.12f;
            G.Box(V3(p, y + 2.3f), new Vector3(1.4f, 2.2f, 0.02f), Hex("ffe6a8"), rot);
            WindowTrim(V3(p, y + 2.3f), V3(outward, 0), 1.4f, 2.2f);
        }
    }

    /// <summary>Rooms left out to make space for something else: the bowling alley on the west wing's Level 1,
    /// the sample suites on the east wing's Level 2, and the ballroom foyer on the east wing's angled run.</summary>
    static bool SkipRoom(Wing w, int seg, float y, float side, float t)
    {
        if (!w.east && seg == 0 && y == L1 && side > 0 && t + 3f > 6f && t - 3f < 18f) return true;   // Little Pine Lanes
        if (w.east && seg == 0 && y == L2) return true;                                                  // sample suites 2101-2110
        if (w.east && seg == 1 && y == L1 && side < 0 && t + 3f > Ball23S0 - 2f) return true;           // ballroom foyer
        return false;
    }

    /// <summary>Doorways from the ballroom foyer through the wing's inner wall, as distances along that wall.</summary>
    static List<Vector2> InnerWallGaps(Wing w, int seg, float y, Vector2 innerStart, Vector2 dir)
    {
        if (!(w.east && seg == 1 && y == L1)) return null;
        // the inner wall starts a little way along the run (the mitre), so measure from where it begins
        float shift = Vector2.Dot(innerStart - w.line[1], dir);
        var gaps = new List<Vector2>();
        foreach (var g in BallroomDoors()) gaps.Add(new Vector2(g.x - shift, g.y - shift));
        return gaps;
    }

    static Vector2[] BallroomDoors()
    {
        float r24 = (Ball24S1 - Ball24S0) / 3f;
        var doors = new List<Vector2> { new Vector2(Ball23S0 + 4f, Ball23S0 + 7f), new Vector2(Ball23S1 - 7f, Ball23S1 - 4f) };
        for (int i = 0; i < 3; i++) { float m = Ball24S0 + r24 * (i + 0.5f); doors.Add(new Vector2(m - 1.2f, m + 1.2f)); }
        return doors.ToArray();
    }

    /// <summary>A party wall across one side of the wing, from the corridor out to the outer or inner wall.</summary>
    static void Partition(Vector2 a, Vector2 dir, Vector2 nrm, float t, float side, float far, float y)
    {
        Vector2 p = a + dir * t + nrm * (side * CorHalf), q = a + dir * t + nrm * far;
        S.Wall(p.x, p.y, q.x, q.y, y, y + Ceil, cWall);
    }

    /// <summary>One closed guest-room door in the corridor wall, with its number.</summary>
    static void RoomDoor(Vector2 a, Vector2 dir, Vector2 nrm, float t, float side, float y, int number)
    {
        Vector2 c = a + dir * t + nrm * (side * CorHalf);
        Vector2 p = c - dir * 3f, q = c + dir * 3f;
        S.Wall(p.x, p.y, q.x, q.y, y, y + Ceil, cWall);
        Vector2 intoCorridor = -nrm * side;
        var rot = Quaternion.LookRotation(V3(intoCorridor, 0));
        Vector2 f = c + intoCorridor * 0.1f;   // the corridor face of the wall
        D.Box(V3(f + intoCorridor * 0.06f, y + 1.1f), new Vector3(1.0f, 2.2f, 0.06f), cWood, rot);
        D.Box(V3(f + intoCorridor * 0.1f + dir * 0.35f, y + 1.1f), new Vector3(0.08f, 0.2f, 0.06f), cMetal, rot);
        Text("Room", Group("Signs"), V3(f + intoCorridor * 0.1f - dir * 0.85f, y + 1.6f), V3(intoCorridor, 0), new Vector2(0.4f, 0.2f), 0.12f, number.ToString(), Hex("3b2412"));
        // wainscot and chair rail, a sconce by the door and a framed picture between doors
        var along = Quaternion.LookRotation(V3(dir, 0));
        D.Box(V3(f + intoCorridor * 0.03f, y + 0.45f), new Vector3(0.04f, 0.9f, 6f), cWood, along);
        D.Box(V3(f + intoCorridor * 0.045f, y + 0.93f), new Vector3(0.07f, 0.07f, 6f), cWoodDark, along);
        D.Box(V3(f + intoCorridor * 0.06f - dir * 0.85f, y + 2.15f), new Vector3(0.12f, 0.2f, 0.06f), cWoodDark, rot);
        G.Box(V3(f + intoCorridor * 0.1f - dir * 0.85f, y + 2.3f), new Vector3(0.16f, 0.22f, 0.12f), Hex("ffd98a"), rot);
        Vector2 pic = f + dir * 1.95f + intoCorridor * 0.04f;
        D.Box(V3(pic, y + 1.75f), new Vector3(1.0f, 0.75f, 0.05f), cWoodDark, rot);
        Color[] scenes = { Hex("4f7d6a"), Hex("7a9cc0"), Hex("c08a4a"), Hex("6b8f4a") };
        D.Box(V3(pic + intoCorridor * 0.02f, y + 1.75f), new Vector3(0.84f, 0.59f, 0.03f), scenes[number % 4], rot);
        D.Box(V3(pic + intoCorridor * 0.035f, y + 1.62f), new Vector3(0.84f, 0.12f, 0.02f), Color.Lerp(scenes[number % 4], cPineDark, 0.6f), rot);
    }

    /// <summary>A round banquet table dressed for an event: a cloth to the floor, a centrepiece and six chairs.</summary>
    static void BanquetTable(Vector3 at, float r, Color sash)
    {
        S.Lathe(at, new[] { r + 0.08f, r + 0.02f, r }, new[] { 0f, 0.7f, 0.76f }, cSheet, 16, false);
        D.Disc(at + Vector3.up * 0.76f, r, cSheet, 16);
        D.Lathe(at + Vector3.up * 0.45f, new[] { r + 0.065f, r + 0.045f }, new[] { 0f, 0.12f }, sash, 16, false);
        D.Cylinder(at + Vector3.up * 0.76f, 0.09f, 0.1f, Hex("c9a64a"), 8, true);
        D.Pipe(at + Vector3.up * 0.86f, at + Vector3.up * 1.15f, 0.015f, cGreen, 3);
        Blob(D, at + Vector3.up * 1.08f, 0.1f, 0.14f, Hex("f2e8d8"), 6);
        G.Box(at + new Vector3(0.25f, 0.82f, 0), new Vector3(0.05f, 0.1f, 0.05f), Hex("ffd27a"), Quaternion.identity, true, true);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f + 0.2f;
            Vector3 p = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r + 0.42f);
            var rot = Quaternion.LookRotation(at - p);
            LBox(D, p, rot, new Vector3(0, 0.45f, 0), new Vector3(0.42f, 0.08f, 0.42f), Hex("c9a64a"));
            LBox(D, p, rot, new Vector3(0, 0.75f, -0.19f), new Vector3(0.42f, 0.6f, 0.05f), Hex("c9a64a"));
            foreach (var sx in new[] { -0.18f, 0.18f })
                LBox(D, p, rot, new Vector3(sx, 0.21f, 0.18f), new Vector3(0.04f, 0.42f, 0.04f), Hex("c9a64a"));
        }
    }

    // ------------------------------------------------------------------ ballrooms (23 and 24)

    static void BuildBallrooms()
    {
        var w = EastWing;
        Vector2 b = w.line[1], dir = (w.line[2] - w.line[1]).normalized;
        Vector2 inward = -OuterNormal(w, dir);
        System.Func<float, float, Vector2> at = (s, k) => b + dir * s + inward * (-WingInner + k);
        const float H = 6f;
        var rooms = new[]
        {
            (s0: Ball23S0, s1: Ball23S1, depth: Ball23Depth, parts: 1, num: "23", name: "Grand Timber Ballroom", blurb: "Weddings, galas and banquets for 600"),
            (s0: Ball24S0, s1: Ball24S1, depth: Ball24Depth, parts: 3, num: "24", name: "Osprey Point \u00b7 Spruce \u00b7 Tamarack", blurb: "Three meeting rooms that open into one"),
        };
        foreach (var r in rooms)
        {
            venueCount++;
            Vector2 p00 = at(r.s0, 0), p10 = at(r.s1, 0), p01 = at(r.s0, r.depth), p11 = at(r.s1, r.depth);
            S.Quad(V3(p00, 0.03f), V3(p10, 0.03f), V3(p11, 0.03f), V3(p01, 0.03f), r.num == "23" ? Hex("5a2f3a") : Hex("2f3f5a"), Vector3.up);
            // walls: the two ends and the far side; the wing's inner wall (with doorways) closes the near side
            S.Wall(p00.x, p00.y, p01.x, p01.y, 0f, H, cWallWarm);
            S.Wall(p10.x, p10.y, p11.x, p11.y, 0f, H, cWallWarm);
            S.Wall(p01.x, p01.y, p11.x, p11.y, 0f, H, cWallWarm);
            S.Wall(p00.x, p00.y, p10.x, p10.y, 5f, H, cWallWarm);   // above the wing's Level 1 wall
            // flat roof and ceiling
            S.Quad(V3(p00, H), V3(p10, H), V3(p11, H), V3(p01, H), cRoof, Vector3.up);
            D.Quad(V3(p00, H - 0.05f), V3(p10, H - 0.05f), V3(p11, H - 0.05f), V3(p01, H - 0.05f), Hex("efe6d2"), Vector3.down);
            // movable walls between the meeting rooms
            for (int i = 1; i < r.parts; i++)
            {
                float s = Mathf.Lerp(r.s0, r.s1, i / (float)r.parts);
                Vector2 q0 = at(s, 0.3f), q1 = at(s, r.depth);
                S.Wall(q0.x, q0.y, q1.x, q1.y, 0f, H, Hex("cdbb9c"));
            }
            // round banquet tables and chandeliers
            var rot = Quaternion.LookRotation(V3(inward, 0));
            for (float s = r.s0 + 2.5f; s < r.s1 - 2f; s += 3.6f)
                for (float k = 3f; k < r.depth - (r.parts == 1 ? 5f : 2f); k += 3.6f)
                {
                    if (r.parts > 1 && Mathf.Abs(((s - r.s0) % ((r.s1 - r.s0) / r.parts))) < 0.8f) continue;
                    BanquetTable(V3(at(s, k), 0f), 0.75f, r.num == "23" ? Hex("7a2a3a") : Hex("2f4f7a"));
                }
            for (float s = r.s0 + 4f; s < r.s1 - 2f; s += 7f)
            {
                Vector3 ch = V3(at(s, r.depth * 0.5f), H - 1.2f);
                D.Beam(ch, ch + Vector3.up * 1.15f, 0.04f, cMetal);
                G.Lathe(ch, new[] { 0.9f, 0.6f }, new[] { 0f, 0.4f }, Hex("ffe9b8"), 10, false);
                // a second, smaller tier, crystal drops and a pendant
                D.Lathe(ch + Vector3.down * 0.05f, new[] { 1.0f, 1.0f }, new[] { 0f, 0.08f }, Hex("c9a64a"), 16, false);
                G.Lathe(ch + Vector3.down * 0.55f, new[] { 0.55f, 0.35f }, new[] { 0f, 0.3f }, Hex("fff1cc"), 10, false);
                D.Lathe(ch + Vector3.down * 0.6f, new[] { 0.6f, 0.6f }, new[] { 0f, 0.06f }, Hex("c9a64a"), 12, false);
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 0.2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    D.Pipe(ch + d * 0.95f, ch + d * 0.95f + Vector3.down * 0.35f, 0.012f, cMetal, 3);
                    G.Cone(ch + d * 0.95f + Vector3.down * 0.5f, 0.05f, 0.15f, Hex("eaf6ff"), 5);
                }
                G.Cone(ch + Vector3.down * 1.0f, 0.12f, 0.45f, Hex("ffe9b8"), 8);
            }
            // timber pilasters along the side and end walls, with uplights
            for (float s = r.s0 + 2f; s < r.s1 - 1f; s += 4f)
            {
                Vector2 pp = at(s, r.depth - 0.25f);
                D.Box(V3(pp, H * 0.5f), new Vector3(0.45f, H, 0.3f), cTimber, rot);
                G.Box(V3(at(s, r.depth - 0.45f), 0.25f), new Vector3(0.3f, 0.15f, 0.12f), Hex("ffd27a"), rot);
            }
            for (float k = 2f; k < r.depth - 1f; k += 4f)
                foreach (var s in new[] { r.s0 + 0.25f, r.s1 - 0.25f })
                    D.Box(V3(at(s, k), H * 0.5f), new Vector3(0.3f, H, 0.45f), cTimber, rot);
            // a crown moulding round the ceiling
            foreach (var e in new[] { (at(r.s0, 0.15f), at(r.s1, 0.15f)), (at(r.s0, r.depth - 0.15f), at(r.s1, r.depth - 0.15f)), (at(r.s0 + 0.15f, 0), at(r.s0 + 0.15f, r.depth)), (at(r.s1 - 0.15f, 0), at(r.s1 - 0.15f, r.depth)) })
                D.Beam(V3(e.Item1, H - 0.2f), V3(e.Item2, H - 0.2f), 0.25f, cWoodDark);
            if (r.parts == 1)
            {
                // a parquet dance floor in front of the stage
                float sm = (r.s0 + r.s1) * 0.5f;
                for (int i = -5; i < 5; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        float s0 = sm + i * 1.2f, k0 = r.depth - 6.4f + j * 1.2f;
                        Color pc = ((i + j) & 1) == 0 ? Hex("b98a52") : Hex("8a5a33");
                        D.Quad(V3(at(s0, k0), 0.045f), V3(at(s0 + 1.2f, k0), 0.045f), V3(at(s0 + 1.2f, k0 + 1.2f), 0.045f), V3(at(s0, k0 + 1.2f), 0.045f), pc, Vector3.up);
                    }
                // drapes behind the stage
                for (float s = r.s0 + 6.2f; s < r.s1 - 6.2f; s += 0.6f)
                    D.Box(V3(at(s, r.depth - 0.55f), H * 0.5f), new Vector3(0.36f, H - 0.4f, 0.2f), ((int)(s * 1.7f) & 1) == 0 ? Hex("6e1f2e") : Hex("581826"), rot);
                // a stage along the far wall
                Vector2 st0 = at(r.s0 + 6f, r.depth - 4f), st1 = at(r.s1 - 6f, r.depth);
                Vector2 mid = (st0 + st1) * 0.5f;
                S.Box(V3(mid, 0.4f), new Vector3(4f, 0.8f, r.s1 - r.s0 - 12f), cWood, Quaternion.LookRotation(V3(dir, 0)));
            }
            // the name over the doors, facing the foyer
            Vector2 signAt = at((r.s0 + r.s1) * 0.5f, -0.25f);
            Sign(V3(signAt, 3.7f), V3(-inward, 0), Mathf.Min(r.s1 - r.s0 - 2f, 8f), 0.95f, r.num + "  " + r.name, r.blurb, cBlue, Color.white);
            Board(V3(at(r.s0 + 0.15f, r.depth * 0.5f), 2.2f), V3(dir, 0), 3.4f, 1.4f,
                  "<b>" + r.name + "</b>\n" + r.blurb + ".\nAsk Guest Services about catering, A/V and group water park passes.", Hex("1f3b56"));
        }
    }

    // ------------------------------------------------------------------ new attractions

    /// <summary>7 Starlight Laser Trail: a dark maze of glowing barriers, with blasters and vests to pick up.</summary>
    static void BuildLaserTag(float x0, float z0, float x1, float z1, float y)
    {
        var grp = Group("Starlight Laser Trail");
        D.Box(new Vector3(x0, y + Ceil - 0.25f, z0), new Vector3(x1, y + Ceil - 0.2f, z1), Hex("070914"));
        Color[] neon = { Hex("37c8ff"), Hex("ff4fa8"), Hex("9dff57"), Hex("ffd23f") };
        // barriers: low walls to duck behind, each with a glowing top edge
        var walls = new[]
        {
            new Vector4(x0 + 1.5f, z0 + 3f, x0 + 4.5f, z0 + 3.4f), new Vector4(x1 - 4.5f, z0 + 3f, x1 - 1.5f, z0 + 3.4f),
            new Vector4(x0 + 3f, z0 + 6f, x0 + 3.4f, z0 + 9f), new Vector4(x1 - 3.4f, z0 + 6f, x1 - 3f, z0 + 9f),
            new Vector4((x0 + x1) * 0.5f - 1.5f, z0 + 5.5f, (x0 + x1) * 0.5f + 1.5f, z0 + 5.9f), new Vector4((x0 + x1) * 0.5f - 0.2f, z0 + 7.5f, (x0 + x1) * 0.5f + 0.2f, z1 - 1.5f),
        };
        for (int i = 0; i < walls.Length; i++)
        {
            var b = walls[i];
            S.Box(new Vector3(b.x, y, b.y), new Vector3(b.z, y + 1.3f, b.w), Hex("1a1d2b"));
            G.Box(new Vector3(b.x, y + 1.3f, b.y), new Vector3(b.z, y + 1.36f, b.w), neon[i % neon.Length]);
        }
        // glowing pine silhouettes on the walls
        for (int i = 0; i < 5; i++)
            G.Cone(new Vector3(x0 + 1.5f + i * (x1 - x0 - 3f) / 4f, y + 1.6f, z1 - 0.15f), 0.6f, 1.8f, neon[i % neon.Length] * 0.8f, 3);
        // vests on a rack and blasters on the counter by the door
        S.Box(new Vector3(x0 + 0.3f, y, z0 + 0.8f), new Vector3(x0 + 0.9f, y + 1f, z0 + 2.6f), cWoodDark);
        for (int i = 0; i < 6; i++)
        {
            var m = new LodgeMesh();
            m.Box(new Vector3(0, 0, 0.12f), new Vector3(0.08f, 0.1f, 0.34f), cBlack, Quaternion.identity);
            m.Box(new Vector3(0, -0.1f, 0.02f), new Vector3(0.06f, 0.16f, 0.07f), cBlack, Quaternion.identity);
            m.Box(new Vector3(0, 0.02f, 0.3f), new Vector3(0.05f, 0.05f, 0.04f), neon[i % 2], Quaternion.identity);
            var gun = Pickup("Laser blaster " + (i + 1), grp, new Vector3(x0 + 0.6f, y + 1.12f, z0 + 0.95f + i * 0.28f), m, "LaserBlaster" + (i % 2), null, 0.5f, "Zap");
            var bc = gun.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.08f, 0.2f, 0.4f);
            bc.center = new Vector3(0, -0.04f, 0.12f);
        }
        for (int i = 0; i < 6; i++)
        {
            Vector3 v = new Vector3(x1 - 0.35f, y + 1.3f, z0 + 1f + i * 0.6f);
            D.Box(v, new Vector3(0.12f, 0.6f, 0.45f), i % 2 == 0 ? Hex("2a3a9a") : Hex("9a2a5a"), Quaternion.identity);
            G.Box(v + new Vector3(-0.07f, 0.1f, 0), new Vector3(0.02f, 0.12f, 0.12f), neon[i % 2], Quaternion.identity);
        }
        Board(new Vector3(x0 + 0.15f, y + 2.4f, (z0 + z1) * 0.5f + 1f), Vector3.right, 3f, 1.3f,
              "<b>Starlight Laser Trail</b>\nGrab a vest and a blaster, split into teams and tag your way through the glowing forest. Ages 5 and up.", Hex("1a2050"));
    }

    /// <summary>8 Frontier VR Outpost: free-roam VR pods with headsets to pick up.</summary>
    static void BuildVR(float x0, float z0, float x1, float z1, float y)
    {
        var grp = Group("Frontier VR Outpost");
        D.Box(new Vector3(x0, y + Ceil - 0.25f, z0), new Vector3(x1, y + Ceil - 0.2f, z1), Hex("0b1a22"));
        int pods = 6;
        for (int i = 0; i < pods; i++)
        {
            float cx = x0 + 2.2f + (i % 3) * ((x1 - x0 - 4.4f) / 2f), cz = z0 + (i < 3 ? 3f : 7.4f);
            Vector3 c = new Vector3(cx, y, cz);
            G.Lathe(c + Vector3.up * 0.015f, new[] { 1.45f, 1.5f }, new[] { 0f, 0f }, Hex("37c8ff"), 24, false);
            D.Disc(c + Vector3.up * 0.012f, 1.45f, Hex("16323f"), 24);
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f;
                D.Cylinder(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.55f, 0.04f, 2.6f, cMetal, 6, false);
            }
            D.Lathe(c + Vector3.up * 2.6f, new[] { 1.6f, 1.6f }, new[] { 0f, 0.06f }, cMetal, 18, false);
            var m = new LodgeMesh();
            m.Box(Vector3.zero, new Vector3(0.2f, 0.11f, 0.12f), cBlack, Quaternion.identity);
            m.Box(new Vector3(0, 0, 0.065f), new Vector3(0.17f, 0.07f, 0.01f), Hex("37c8ff"), Quaternion.identity);
            var hs = Pickup("VR headset " + (i + 1), grp, c + new Vector3(1.2f, 1.05f, 0), m, "VRHeadset", null, 0.5f, "Put on");
            hs.AddComponent<BoxCollider>().size = new Vector3(0.2f, 0.11f, 0.13f);
            S.Cylinder(c + new Vector3(1.2f, 0, 0), 0.12f, 1.0f, cWoodDark, 8);
        }
        // a big screen showing the games
        G.Box(new Vector3((x0 + x1) * 0.5f, y + 2.3f, z0 + 0.13f), new Vector3(8f, 2.6f, 0.04f), Hex("1d6f9a"), Quaternion.identity);
        Text("Screen", grp, new Vector3((x0 + x1) * 0.5f, y + 2.3f, z0 + 0.17f), Vector3.forward, new Vector2(7.6f, 2.2f), 0.5f,
             "<b>NOW PLAYING</b>\nCanyon Coaster \u00b7 Space Ranger \u00b7 Haunted Mine \u00b7 Dino Valley", Color.white);
    }

    /// <summary>10 Eagle Ridge Ropes Course: an outdoor course on timber poles north of the lagoon, two levels high.</summary>
    static void BuildRopesCourse()
    {
        venueCount++;
        var grp = Group("Eagle Ridge Ropes Course");
        float[] xs = { -62f, -56f, -50f }, zs = { 102f, 110f };
        float[] ys = { 3.5f, 7f };
        Color rope = Hex("d9c39a"), net = Hex("c0392b");
        // poles, with a square deck round each at both levels
        foreach (var x in xs)
            foreach (var z in zs)
            {
                S.Cylinder(new Vector3(x, -0.05f, z), 0.3f, 11f, cLog, 10, false);
                D.Cone(new Vector3(x, 10.95f, z), 0.45f, 0.6f, cRoofGreen, 8);
                foreach (var y in ys)
                {
                    S.Box(new Vector3(x - 1f, y - 0.15f, z - 1f), new Vector3(x + 1f, y, z + 1f), cWood);
                    D.Beam(new Vector3(x - 1f, y + 1.1f, z - 1f), new Vector3(x + 1f, y + 1.1f, z - 1f), 0.04f, rope);
                    D.Beam(new Vector3(x - 1f, y + 1.1f, z + 1f), new Vector3(x + 1f, y + 1.1f, z + 1f), 0.04f, rope);
                }
            }
        // elements between neighbouring poles: plank bridges, balance beams and net crossings, a different one at each spot
        int kind = 0;
        foreach (var y in ys)
        {
            // along X on both rows
            foreach (var z in zs)
                for (int i = 0; i < xs.Length - 1; i++)
                    Crossing(new Vector3(xs[i] + 1f, y, z), new Vector3(xs[i + 1] - 1f, y, z), kind++, rope, net);
            // along Z on the west and middle columns (the east column holds the stair up to the top level)
            for (int i = 0; i < 2; i++)
                Crossing(new Vector3(xs[i], y, zs[0] + 1f), new Vector3(xs[i], y, zs[1] - 1f), kind++, rope, net);
        }
        // the stair up to the first level, and a stair between the levels on the east side
        StraightStairX(-49f, -43f, 101.2f, 102.8f, ys[0], 0f);
        StraightStair(-50.7f, -49.3f, zs[1] - 1f, zs[0] + 1f, ys[1], ys[0], cWood);
        // a gravel pad under the course and a sign
        D.Floor(-64f, 99.5f, -42f, 112.5f, 0.01f, Hex("b5a88e"));
        Sign(new Vector3(-45f, 1.6f, 99.6f), Vector3.back, 3.6f, 1.4f, "10  Eagle Ridge Ropes Course",
             "An elevated course on ropes: bridges, balance beams and nets on two levels. 48 in minimum. Harnesses at the hut.", Hex("2f4f3a"), Color.white, 0f);
        // the harness hut
        S.Box(new Vector3(-47f, 0, 104.5f), new Vector3(-43.5f, 2.6f, 108f), cWood);
        D.Gable(-47.3f, 104.2f, -43.2f, 108.3f, 2.6f, 1f, cRoofGreen, cWood);
    }

    static void Crossing(Vector3 a, Vector3 b, int kind, Color rope, Color net)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        var rot = Quaternion.LookRotation(d.normalized);
        Vector3 side = Vector3.Cross(Vector3.up, d.normalized);
        Vector3 mid = (a + b) * 0.5f;
        switch (kind % 3)
        {
            case 0:   // plank bridge
                for (float t = 0.2f; t < len; t += 0.45f)
                    S.Box(a + d.normalized * t + Vector3.down * 0.06f, new Vector3(0.7f, 0.08f, 0.3f), cWood, rot);
                S.Box(mid + Vector3.down * 0.12f, new Vector3(0.7f, 0.02f, len), cWood * 0.8f, rot);
                break;
            case 1:   // balance beam
                S.Box(mid + Vector3.down * 0.08f, new Vector3(0.18f, 0.16f, len), cLog, rot);
                break;
            default:  // cargo net walkway
                S.Box(mid + Vector3.down * 0.05f, new Vector3(0.9f, 0.04f, len), net * 0.7f, rot);
                for (float t = 0.3f; t < len; t += 0.5f) D.Beam(a + d.normalized * t + side * 0.45f, a + d.normalized * t - side * 0.45f, 0.03f, net);
                break;
        }
        // hand ropes either side
        foreach (var sg in new[] { 1f, -1f })
        {
            D.Beam(a + side * 0.5f * sg + Vector3.up * 1.1f, b + side * 0.5f * sg + Vector3.up * 1.1f, 0.035f, rope);
            S.Box(mid + side * 0.5f * sg + Vector3.up * 0.55f, new Vector3(0.04f, 1.1f, len), new Color(0, 0, 0, 0) + rope * 0.9f, rot);
        }
    }
}
#endif
