#if UNITY_EDITOR
using TMPro;
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Bottomless Pit, north of the ring between the house and the
/// skyscraper. The ground has a real square hole here (see GroundWithHole); below it a shaft fades
/// into a black void 130 m down. A fence stops people falling in by accident; a plank sticks out over
/// the hole for anyone who wants to jump.
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly Vector3 PitCenter = new Vector3(12f, 0f, 28f);
    const float PitHalf = 4f;          // the hole is 8 m square
    const float PitDepth = 130f;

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

    static void BuildPit(Transform pg)
    {
        var g = Group("Bottomless Pit", pg, PitCenter, 0);
        Shader toon = Shader.Find("FluffFight/Toon");
        float h = PitHalf;

        // the shaft: walls getting darker every 10 m, so it seems to go on forever
        int segs = Mathf.CeilToInt(PitDepth / 10f);
        for (int i = 0; i < segs; i++)
        {
            float k = i / (float)(segs - 1);
            var wall = Mat("Pit Wall " + i, toon, Color.Lerp(new Color(0.36f, 0.3f, 0.24f), Color.black, Mathf.Sqrt(k)));
            float yc = -i * 10f - 5f;
            Prim(PrimitiveType.Cube, "Wall N", g, new Vector3(0, yc, h + 0.2f), new Vector3(2 * h + 0.8f, 10f, 0.4f), wall, true);
            Prim(PrimitiveType.Cube, "Wall S", g, new Vector3(0, yc, -h - 0.2f), new Vector3(2 * h + 0.8f, 10f, 0.4f), wall, true);
            Prim(PrimitiveType.Cube, "Wall E", g, new Vector3(h + 0.2f, yc, 0), new Vector3(0.4f, 10f, 2 * h), wall, true);
            Prim(PrimitiveType.Cube, "Wall W", g, new Vector3(-h - 0.2f, yc, 0), new Vector3(0.4f, 10f, 2 * h), wall, true);
        }
        // the "bottom": pure black, no collider (you fall straight through it and respawn)
        var voidMat = Mat("Void", Shader.Find("FluffFight/Unlit"), Color.black);
        Prim(PrimitiveType.Quad, "Void", g, new Vector3(0, -PitDepth + 2f, 0), new Vector3(2 * h, 2 * h, 1), voidMat, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);   // faces up

        // a stone lip and a fence round the edge, with a gap on the west side for the plank
        var stone = Mat("Pit Stone", toon, new Color(0.5f, 0.48f, 0.45f));
        float f = h + 0.5f;
        Prim(PrimitiveType.Cube, "Lip N", g, new Vector3(0, 0.08f, h + 0.5f), new Vector3(2 * h + 2f, 0.16f, 1f), stone, true);
        Prim(PrimitiveType.Cube, "Lip S", g, new Vector3(0, 0.08f, -h - 0.5f), new Vector3(2 * h + 2f, 0.16f, 1f), stone, true);
        Prim(PrimitiveType.Cube, "Lip E", g, new Vector3(h + 0.5f, 0.08f, 0), new Vector3(1f, 0.16f, 2 * h), stone, true);
        Prim(PrimitiveType.Cube, "Lip W", g, new Vector3(-h - 0.5f, 0.08f, 0), new Vector3(1f, 0.16f, 2 * h), stone, true);
        const float gap = 0.7f;
        void Rail(Vector3 a, Vector3 b)
        {
            Vector3 mid = (a + b) / 2, d = b - a;
            bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
            float len = d.magnitude;
            foreach (float y in new[] { 0.55f, 1.05f })
                Prim(PrimitiveType.Cube, "Rail", g, mid + Vector3.up * y, alongX ? new Vector3(len, 0.07f, 0.07f) : new Vector3(0.07f, 0.07f, len), _red, true);
            int posts = Mathf.Max(1, Mathf.RoundToInt(len / 1.6f));
            for (int i = 0; i <= posts; i++)
                Prim(PrimitiveType.Cube, "Post", g, Vector3.Lerp(a, b, i / (float)posts) + Vector3.up * 0.55f, new Vector3(0.1f, 1.1f, 0.1f), _wood, true);
        }
        Rail(new Vector3(-f, 0.16f, f), new Vector3(f, 0.16f, f));
        Rail(new Vector3(-f, 0.16f, -f), new Vector3(f, 0.16f, -f));
        Rail(new Vector3(f, 0.16f, -f), new Vector3(f, 0.16f, f));
        Rail(new Vector3(-f, 0.16f, -f), new Vector3(-f, 0.16f, -gap));
        Rail(new Vector3(-f, 0.16f, gap), new Vector3(-f, 0.16f, f));

        // the plank: walk out over the hole and step off
        Prim(PrimitiveType.Cube, "Plank", g, new Vector3(-h + 0.4f, 0.22f, 0), new Vector3(3.2f, 0.12f, 0.8f), _wood, true);
        var warn = Text("Plank Sign", g, new Vector3(-f - 0.3f, 1.5f, 0), new Vector2(1.6f, 0.4f), 0.3f, _popFont, "<b>NO RETURN</b>");
        warn.transform.localRotation = Quaternion.Euler(0, 90, 0);    // read from the west, walking up to it
        warn.color = new Color(1f, 0.3f, 0.2f);

        // sign, counter and a Summon button on the south side (facing the ring)
        Sign(g, "BOTTOMLESS PIT", new Vector3(-2.5f, 0, -f - 1.6f), Vector3.back);
        var counter = StatusText(g, new Vector3(2f, 1.9f, -f - 1.6f), Vector3.back);
        Summon(g, new Vector3(2f, 1.2f, -f - 1.6f), Vector3.back, new Vector3(2f, 1.5f, -f - 3f));

        var rim = Point("Rim", g, Vector3.zero, 0);
        var pit = g.gameObject.AddComponent<FluffPit>();
        Setup(pit);
        pit.fluffies = _fluffies;
        pit.rim = rim;
        pit.halfSize = h;
        pit.killDepth = 35f;
        pit.returnDepth = PitDepth - 15f;
        pit.counter = counter;
        Sync(pit);
    }
}
#endif
