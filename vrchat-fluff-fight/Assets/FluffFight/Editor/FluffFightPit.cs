#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Bottomless Pit. A ragged round hole in a little clearing of
/// pines and toadstools, north of the ring. No fence, no warning tape: just a hole in the dirt that
/// fades to black. It loops back on itself (see FluffPit): most things thrown in come flying back
/// out of it a few seconds later. Some never do.
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly Vector3 PitCenter = new Vector3(6f, 0f, 36f);
    const float PitHalf = 2.6f;        // the square hole cut in the ground slabs (the rim mesh rounds it off)
    const float PitRadius = 2.3f;      // of the shaft
    const float PitDepth = 130f;
    static FluffPit _pit;              // so Build can hand it the list of throwable items afterwards

    /// <summary>The 500 m field as four slabs around the pit's hole.</summary>
    static void GroundWithHole(Transform parent, Material grass)
    {
        const float half = 250f, thick = 1f;
        float x0 = PitCenter.x - PitHalf, x1 = PitCenter.x + PitHalf, z0 = PitCenter.z - PitHalf, z1 = PitCenter.z + PitHalf;
        void Slab(string n, float ax, float bx, float az, float bz) =>
            Prim(PrimitiveType.Cube, n, parent, new Vector3((ax + bx) / 2, -thick / 2, (az + bz) / 2), new Vector3(bx - ax, thick, bz - az), grass, true);
        Slab("Ground South", -half, half, -half, z0);
        Slab("Ground North", -half, half, z1, half);
        Slab("Ground West", -half, x0, z0, z1);
        Slab("Ground East", x1, half, z0, z1);
    }

    /// <summary>The hole's radius at angle a (radians) and depth y: lumpy, so it looks dug, not drilled.</summary>
    static float PitWobble(float a, float y)
    {
        float n = Mathf.Sin(a * 3f + 1.3f) * 0.09f + Mathf.Sin(a * 7f + y * 0.21f) * 0.06f + Mathf.Sin(a * 13f - y * 0.4f) * 0.035f;
        return PitRadius + n;
    }

    static readonly Color Dirt = new Color(0.33f, 0.24f, 0.16f), DirtDark = new Color(0.2f, 0.14f, 0.09f),
                          PitGrass = new Color(0.36f, 0.62f, 0.3f);

    /// <summary>The lip: an uneven ring of dirt sloping down into the hole and fading into the grass.</summary>
    static Mesh PitRimMesh()
    {
        const int segs = 64;
        // (radius offset from the hole's edge, height, colour) from the inside out
        var rings = new[]
        {
            // the second ring is above ground level and inside the square hole cut in the ground slabs,
            // so the grass slabs' straight edges stay hidden under the dirt
            (0f, -0.45f, DirtDark), (0.08f, 0.01f, Dirt), (0.45f, 0.09f, Dirt),
            (1.1f, 0.06f, Color.Lerp(Dirt, PitGrass, 0.45f)), (1.9f, 0.02f, PitGrass)
        };
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        for (int i = 0; i <= segs; i++)
        {
            float a = i / (float)segs * Mathf.PI * 2f;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            float edge = PitWobble(a, -0.45f);   // meets the top of the shaft exactly
            float lump = Mathf.Sin(a * 5f + 0.7f) * 0.12f;
            foreach (var (off, y, col) in rings)
            {
                float r = edge + off * (1f + lump);
                v.Add(d * r + Vector3.up * y);
                c.Add(col);
            }
        }
        int n = rings.Length;
        for (int i = 0; i < segs; i++)
            for (int k = 0; k < n - 1; k++)
            {
                int a0 = i * n + k, a1 = a0 + 1, b0 = a0 + n, b1 = b0 + 1;
                t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });   // up-facing
            }
        var m = new Mesh { name = "Pit Rim" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>The shaft: a lumpy tube that goes from dirt-brown to pitch black in the first 40 m.</summary>
    static Mesh PitShaftMesh(float depth)
    {
        const int segs = 40;
        const float step = 2.5f;
        int rings = Mathf.CeilToInt(depth / step) + 1;
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        for (int r = 0; r < rings; r++)
        {
            float y = -0.45f - r * step;
            float k = Mathf.Clamp01(-y / 40f);
            var col = Color.Lerp(DirtDark, Color.black, Mathf.Sqrt(k));
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * PitWobble(a, y) + Vector3.up * y);
                c.Add(col);
            }
        }
        int w = segs + 1;
        for (int r = 0; r < rings - 1; r++)
            for (int i = 0; i < segs; i++)
            {
                int a0 = r * w + i, a1 = a0 + 1, b0 = a0 + w, b1 = b0 + 1;
                t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });   // facing in
            }
        var m = new Mesh { name = "Pit Shaft" };
        m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static readonly string[] PitBackLines =
    {
        "...did I just fall UP?", "It goes all the way round!", "I saw things down there.",
        "Again? Please not again.", "It's so dark and so LONG.", "I was falling for ages!",
        "Something down there touched me.", "Why am I wet?", "Hi! I'm back! I hate it!",
        "I don't want to talk about it.", "There's no bottom. THERE'S NO BOTTOM."
    };

    static void BuildPit(Transform pg)
    {
        _pitRim = null;
        _pit = null;
        var g = Group("Bottomless Pit", pg, PitCenter, 0);
        Shader toon = Shader.Find("FluffFight/Toon");

        // dirt lip and shaft: vertex-coloured, through the blood shader with its shine turned off
        var earth = Mat("Pit Earth", Shader.Find("FluffFight/Blood"), Color.white);
        earth.SetFloat("_Shine", 0f);
        var rimMesh = SaveMesh(PitRimMesh(), "Pit Rim");
        var rimGo = MeshObj("Rim", g, rimMesh, earth);
        rimGo.AddComponent<MeshCollider>().sharedMesh = rimMesh;
        var shaftMesh = SaveMesh(PitShaftMesh(PitDepth), "Pit Shaft");
        var shaftGo = MeshObj("Shaft", g, shaftMesh, earth);
        shaftGo.AddComponent<MeshCollider>().sharedMesh = shaftMesh;

        // a black disc way down, so the bottom never shows (no collider: you fall right through)
        var voidMat = Mat("Void", Shader.Find("FluffFight/Unlit"), Color.black);
        Prim(PrimitiveType.Quad, "Void", g, new Vector3(0, -PitDepth + 2f, 0), new Vector3(7f, 7f, 1), voidMat, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);   // faces up

        // the clearing: pines all round except the south, where the path from the ring comes in
        var bark = Mat("Bark", toon, new Color(0.38f, 0.25f, 0.15f));
        var needles = Mat("Pine", toon, new Color(0.13f, 0.36f, 0.2f));
        var needlesDark = Mat("Pine Dark", toon, new Color(0.09f, 0.28f, 0.16f));
        var capRed = Mat("Toadstool", toon, new Color(0.85f, 0.15f, 0.12f));
        var capBrown = Mat("Mushroom", toon, new Color(0.65f, 0.45f, 0.28f));
        var stem = Mat("Mushroom Stem", toon, new Color(0.95f, 0.92f, 0.82f));
        var rng = new System.Random(7);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        var trees = new GameObject("Pines").transform;
        trees.SetParent(g, false);
        for (int i = 0; i < 16; i++)
        {
            float deg = -45f + i * (270f / 15f) + R(-6f, 6f);   // -45..225 degrees, leaving the south open
            float a = deg * Mathf.Deg2Rad, r = R(6.5f, 10.5f);
            var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            float h = R(6f, 10f), w = R(1.6f, 2.4f);
            var tree = Point("Pine", trees, p, R(0, 360));
            Prim(PrimitiveType.Cylinder, "Trunk", tree, new Vector3(0, h * 0.2f, 0), new Vector3(0.35f, h * 0.2f, 0.35f), bark, true);
            for (int k = 0; k < 3; k++)
            {
                float y = h * (0.25f + k * 0.22f), s = w * (1f - k * 0.27f);
                var cone = MeshObj("Needles", tree, _spike, k == 1 ? needlesDark : needles);
                cone.transform.localPosition = new Vector3(0, y, 0);
                cone.transform.localScale = new Vector3(s, h * 0.38f, s);
            }
        }

        var shrooms = new GameObject("Mushrooms").transform;
        shrooms.SetParent(g, false);
        for (int i = 0; i < 22; i++)
        {
            float a = R(0, Mathf.PI * 2f), r = i < 12 ? R(4.3f, 5.5f) : R(6f, 10f);   // a ring round the hole, then scattered
            var p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            float s = R(0.6f, 1.4f);
            bool red = rng.NextDouble() < 0.6;
            var m = Point("Mushroom", shrooms, p, R(0, 360));
            m.localScale = Vector3.one * s;
            Prim(PrimitiveType.Cylinder, "Stem", m, new Vector3(0, 0.15f, 0), new Vector3(0.09f, 0.15f, 0.09f), stem, false);
            Prim(PrimitiveType.Sphere, "Cap", m, new Vector3(0, 0.3f, 0), new Vector3(0.36f, 0.18f, 0.36f), red ? capRed : capBrown, false);
            if (red)
                for (int k = 0; k < 3; k++)
                {
                    float sa = k * 2.1f + R(0, 0.5f);
                    Prim(PrimitiveType.Sphere, "Spot", m, new Vector3(Mathf.Cos(sa) * 0.1f, 0.37f, Mathf.Sin(sa) * 0.1f), Vector3.one * 0.05f, _white, false);
                }
        }

        // sign, counter and a Summon button where the path comes in from the south
        Sign(g, "BOTTOMLESS PIT", new Vector3(-2.6f, 0, -6.2f), Vector3.back);
        var counter = StatusText(g, new Vector3(2.4f, 1.9f, -6.2f), Vector3.back);
        Summon(g, new Vector3(2.4f, 1.2f, -6.2f), Vector3.back, new Vector3(2.4f, 1.5f, -7.5f));

        var rim = Point("Rim", g, Vector3.zero, 0);
        _pitRim = rim;
        var limbo = Point("Limbo", g, new Vector3(0, -70f, 0), 0);
        var pit = g.gameObject.AddComponent<FluffPit>();
        Setup(pit);
        pit.fluffies = _fluffies;
        pit.rim = rim;
        pit.limbo = limbo;
        pit.radius = PitRadius + 0.2f;
        pit.decideDepth = 25f;
        pit.returnDepth = PitDepth - 15f;
        pit.counter = counter;
        pit.backLines = PitBackLines;
        pit.otherSide = _otherSide;          // null if it failed to build: then the pit just never sends you there
        pit.otherSideChance = 0.04f;
        Sync(pit);
        _pit = pit;
    }

    /// <summary>Called once every pickup exists, so things thrown in the pit come back out too.</summary>
    static void GivePitItems(List<GameObject> items)
    {
        if (_blackHole != null) { _blackHole.items = items.ToArray(); Sync(_blackHole); }
        if (_pit == null) return;
        _pit.items = items.ToArray();
        Sync(_pit);
    }
}
#endif
