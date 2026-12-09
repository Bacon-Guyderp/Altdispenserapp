#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: SKEE-FLUFF, a giant skee-ball machine north-east of the pit.
/// A 12 m lane rising to a jump hump, then a target board tilted back at 35 degrees with ring walls
/// (50 in the middle, then 40, 30, and 10 for the rest) and a 100 cup in each top corner, all in a
/// glass case under a bulb-lit marquee. A return chute brings scored Fluffys back. See FluffSkee.
/// </summary>
public static partial class FluffFightBuilder
{
    static void BuildSkee(Transform pg)
    {
        var s = Group("Skee-Fluff", pg, new Vector3(28f, 0f, 46f), 0f);   // you stand at the south end and roll north
        Shader toon = Shader.Find("FluffFight/Toon");
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var laneMat = Mat("Skee Lane", toon, new Color(0.85f, 0.65f, 0.4f));
        var cabinet = Mat("Skee Cabinet", toon, new Color(0.2f, 0.25f, 0.6f));
        var boardMat = Mat("Skee Board", toon, new Color(0.1f, 0.12f, 0.25f));
        var ringWall = Mat("Skee Ring", toon, new Color(0.95f, 0.95f, 0.95f));
        var glass = Mat("Glass", Shader.Find("FluffFight/Glass"), new Color(0.7f, 0.9f, 1f, 0.12f));
        var bulbA = Mat("Neon Gold", unlit, new Color(1f, 0.85f, 0.3f));
        var bulbB = Mat("Neon Pink", unlit, new Color(1f, 0.35f, 0.75f));

        // ---- the lane: rises gently for 11 m, then a steep little hump to throw the ball up
        Slope(s, "Lane", new Vector3(0, 0.05f, 0f), new Vector3(0, 0.85f, 11f), 3.2f, laneMat);
        Slope(s, "Hump", new Vector3(0, 0.85f, 11f), new Vector3(0, 1.35f, 12.4f), 3.2f, _red);
        Slope(s, "Gutter", new Vector3(0, 0.75f, 12.3f), new Vector3(0, 0.48f, 12.85f), 7f, _dark);   // short ones end up in the 10 gutter at the foot of the board
        foreach (float side in new[] { -1f, 1f })
        {
            Prim(PrimitiveType.Cube, "Lane Side", s, new Vector3(side * 1.75f, 0.45f, 5.5f), new Vector3(0.3f, 0.9f, 11f), cabinet, true);
            Prim(PrimitiveType.Cube, "Lane Glass", s, new Vector3(side * 1.75f, 1.6f, 5.5f), new Vector3(0.05f, 1.4f, 11f), glass, true);
            Prim(PrimitiveType.Cube, "Rail", s, new Vector3(side * 1.75f, 0.92f, 5.5f), new Vector3(0.34f, 0.06f, 11f), _metal, false);
            Prim(PrimitiveType.Cube, "Shoulder", s, new Vector3(side * 2.6f, 3.25f, 11f), new Vector3(1.9f, 6.5f, 0.1f), glass, true);   // where the lane meets the wide case
        }

        // ---- the target board, tilted back 35 degrees. Its local X is across, Y up the slope, -Z out of the face
        var board = Point("Target", s, new Vector3(0, 2.68f, 15.91f), 0);
        board.localRotation = Quaternion.Euler(55f, 0f, 0f);
        const float BW = 3.5f, BH = 3.8f;
        Prim(PrimitiveType.Cube, "Board", board, new Vector3(0, 0, 0.1f), new Vector3(2 * BW, 2 * BH, 0.2f), boardMat, true);
        Prim(PrimitiveType.Cube, "Top Wall", board, new Vector3(0, BH - 0.05f, -0.3f), new Vector3(2 * BW, 0.1f, 0.6f), ringWall, true);
        foreach (float side in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Side Wall", board, new Vector3(side * (BW - 0.05f), 0, -0.3f), new Vector3(0.1f, 2 * BH, 0.6f), ringWall, true);

        var c = new Vector2(0f, 0.9f);
        var radii = new[] { 0.75f, 1.8f, 2.85f };
        var points = new[] { 50, 40, 30 };
        var cups = new[] { new Vector2(-2.85f, 3.05f), new Vector2(2.85f, 3.05f) };
        const float cupR = 0.68f;
        var paint = new[] { Mat("Skee Yellow", toon, new Color(1f, 0.82f, 0.2f)), Mat("Skee Green", toon, new Color(0.25f, 0.75f, 0.35f)),
                            Mat("Skee Blue", toon, new Color(0.2f, 0.5f, 0.95f)) };
        var pink = Mat("Skee Pink", toon, new Color(1f, 0.4f, 0.75f));
        for (int r = radii.Length - 1; r >= 0; r--)   // painted discs, biggest first, each a hair further out
            Disc(board, "Paint " + points[r], c, radii[r], -0.004f - (radii.Length - 1 - r) * 0.004f, paint[r]);
        foreach (var cup in cups) Disc(board, "Paint 100", cup, cupR, -0.004f, pink);
        for (int r = 0; r < radii.Length; r++) RingWall(board, c, radii[r], BW, BH, ringWall);
        foreach (var cup in cups) RingWall(board, cup, cupR, BW, BH, ringWall);
        // the numbers
        Label(board, "50", new Vector2(0, 0.9f), 0.45f);
        Label(board, "40", new Vector2(0, 0.9f - 1.28f), 0.4f);
        Label(board, "30", new Vector2(0, 0.9f - 2.33f), 0.4f);
        Label(board, "10", new Vector2(0, -BH + 0.55f), 0.4f);
        foreach (var cup in cups) Label(board, "100", cup, 0.3f);

        // ---- the glass case round the target
        foreach (float side in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Case Side", s, new Vector3(side * 3.6f, 3.25f, 15.3f), new Vector3(0.1f, 6.5f, 8.6f), glass, true);
        Prim(PrimitiveType.Cube, "Case Back", s, new Vector3(0, 3.25f, 19.65f), new Vector3(7.3f, 6.5f, 0.1f), cabinet, true);
        Prim(PrimitiveType.Cube, "Case Roof", s, new Vector3(0, 6.55f, 15.3f), new Vector3(7.3f, 0.1f, 8.8f), glass, true);
        Prim(PrimitiveType.Cube, "Under Board", s, new Vector3(0, 0.25f, 16f), new Vector3(7.2f, 0.5f, 7f), cabinet, true);

        // ---- the return chute down the right of the lane
        Slope(s, "Return Chute", new Vector3(2.55f, 0.5f, 9f), new Vector3(2.55f, 0.15f, 0.2f), 1.1f, _metal);
        foreach (float x in new[] { 1.95f, 3.15f })
            Prim(PrimitiveType.Cube, "Chute Rail", s, new Vector3(x, 0.55f, 4.6f), new Vector3(0.1f, 0.5f, 8.8f), cabinet, true);
        Prim(PrimitiveType.Cube, "Chute Stop", s, new Vector3(2.55f, 0.45f, -0.2f), new Vector3(1.3f, 0.6f, 0.1f), cabinet, true);
        var ret = Point("Return", s, new Vector3(2.55f, 1.2f, 8f), 180f);

        // ---- marquee, scores, start
        Prim(PrimitiveType.Cube, "Marquee", s, new Vector3(0, 7.7f, 19.4f), new Vector3(7.6f, 2.2f, 0.4f), cabinet, false);
        var title = Text("Title", s, new Vector3(0, 8.2f, 19.17f), new Vector2(7.2f, 1f), 1f, _popFont, "<b>SKEE-FLUFF</b>");
        title.color = new Color(1f, 0.85f, 0.3f);
        var display = Text("Score", s, new Vector3(0, 7.25f, 19.17f), new Vector2(7.2f, 0.9f), 0.45f, _popFont, "PRESS START");
        for (int i = 0; i < 26; i++)
        {
            float x = -3.7f + i * (7.4f / 25f);
            foreach (float y in new[] { 6.65f, 8.75f })
                Prim(PrimitiveType.Sphere, "Bulb", s, new Vector3(x, y, 19.17f), Vector3.one * 0.14f, (i + (y > 7f ? 1 : 0)) % 2 == 0 ? bulbA : bulbB, false);
        }
        var flash = Text("Flash", s, new Vector3(0, 4.6f, 14f), new Vector2(5f, 1.2f), 1.2f, _popFont, "");
        flash.color = new Color(1f, 0.9f, 0.3f);
        var confetti = Particles("Confetti", s, new Vector3(0, 4f, 15.5f), new Color(1f, 0.3f, 0.6f), new Color(0.3f, 0.9f, 1f),
                                 0.05f, 0.1f, 2f, 5f, 1.5f, 3f, 0.5f, 180f);
        var hole = Point("Hole", board, new Vector3(0, 0, 1.4f), 0);
        var snd = Src(s, new Vector3(0, 6f, 17f), 6f, 60f);

        var skee = s.gameObject.AddComponent<FluffSkee>();
        Setup(skee);
        Button2("START", s, new Vector3(-2.6f, 1.2f, -0.6f), Vector3.back, _green, skee, nameof(FluffSkee.StartGame));
        Summon(s, new Vector3(-3.5f, 1.2f, -0.6f), Vector3.back, new Vector3(-0.8f, 1.5f, 0.6f));
        Sign(s, "SKEE-FLUFF", new Vector3(-4.5f, 0, -1.5f), Vector3.back);

        skee.fluffies = _fluffies;
        skee.target = board;
        skee.boardHalf = new Vector2(BW, BH);
        skee.ringCenter = c;
        skee.ringRadii = radii;
        skee.ringPoints = points;
        skee.outerPoints = 10;
        skee.cups = cups;
        skee.cupRadius = cupR;
        skee.cupPoints = 100;
        skee.hole = hole;
        skee.returnPoint = ret;
        skee.ballsPerGame = 9;
        skee.display = display;
        skee.flash = flash;
        skee.sound = snd;
        skee.scoreClip = Clip("Ding");
        skee.bullseyeClip = Clip("Fanfare");
        skee.startClip = Clip("Boing");
        skee.overClip = Clip("Coins");
        skee.confetti = confetti;
        Sync(skee);
    }

    /// <summary>A flat ramp (with a collider) whose top surface runs from <paramref name="a"/> to <paramref name="b"/>.</summary>
    static void Slope(Transform parent, string name, Vector3 a, Vector3 b, float width, Material mat)
    {
        Vector3 d = b - a;
        var go = Prim(PrimitiveType.Cube, name, parent, Vector3.zero, new Vector3(width, 0.2f, d.magnitude), mat, true);
        var rot = Quaternion.LookRotation(d.normalized, Vector3.up);
        go.transform.localRotation = rot;
        go.transform.localPosition = (a + b) / 2f - rot * Vector3.up * 0.1f;   // so the top face is the line a-b
    }

    /// <summary>A painted disc on the board's face (the board's local XY plane).</summary>
    static void Disc(Transform board, string name, Vector2 center, float radius, float z, Material mat)
    {
        Prim(PrimitiveType.Cylinder, name, board, new Vector3(center.x, center.y, z), new Vector3(2 * radius, 0.002f, 2 * radius), mat, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
    }

    /// <summary>A circular wall standing out of the board's face, made of short straight pieces.</summary>
    static void RingWall(Transform board, Vector2 center, float radius, float halfW, float halfH, Material mat)
    {
        int n = Mathf.Max(10, Mathf.CeilToInt(2f * Mathf.PI * radius / 0.35f));
        float seg = 2f * Mathf.PI * radius / n + 0.03f;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            var p = new Vector2(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius);
            if (Mathf.Abs(p.x) > halfW - 0.1f || Mathf.Abs(p.y) > halfH - 0.1f) continue;
            Prim(PrimitiveType.Cube, "Ring", board, new Vector3(p.x, p.y, -0.2f), new Vector3(seg, 0.08f, 0.4f), mat, true)
                .transform.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg + 90f);
        }
    }

    static void Label(Transform board, string text, Vector2 at, float size)
    {
        var t = Text("Points " + text, board, new Vector3(at.x, at.y, -0.02f), new Vector2(1.2f, size * 1.2f), size * 1.6f, _popFont, "<b>" + text + "</b>");
        t.color = Color.white;
    }
}
#endif
