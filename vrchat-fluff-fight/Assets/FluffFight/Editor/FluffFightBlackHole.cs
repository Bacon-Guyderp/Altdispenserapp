#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Black Hole, hanging 9 m up west of the Fluffy House. A
/// black sphere with a spinning glowing disk, a photon ring, orbiting rocks and sparks pouring in.
/// It drags in everything within 16 m (see FluffBlackHole). Fluffys stretch into noodles and die at
/// the horizon, and everything it eats is spat back out of the bottomless pit.
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly Vector3 BlackHoleSpot = new Vector3(-46f, 0f, 30f);
    const float BlackHoleHeight = 9f, BlackHoleHorizon = 1.7f, BlackHolePull = 16f;
    static Transform _pitRim;             // set by BuildPit: where swallowed things come back out
    static FluffBlackHole _blackHole;

    static readonly string[] BlackHoleBackLines =
    {
        "I've seen the end of time.", "I was spaghetti. I was SPAGHETTI.", "Everything is stretchy now.",
        "I was everywhere at once!", "Time isn't real.", "I touched infinity and it touched back.",
        "How long was I gone? A billion years?", "I can taste colours now."
    };

    static void BuildBlackHole(Transform pg)
    {
        _blackHole = null;
        if (_fm == null) throw new System.Exception("the Fluffy materials weren't made");
        var g = Group("Black Hole", pg, BlackHoleSpot, 0);
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var core = Point("Core", g, Vector3.up * BlackHoleHeight, 0);

        // the hole itself: pure black, a touch bigger than the horizon
        Prim(PrimitiveType.Sphere, "Event Horizon", core, Vector3.zero, Vector3.one * (BlackHoleHorizon * 2f + 0.1f), Mat("Void", unlit, Color.black), false);

        // the accretion disk, tilted, spinning; and the photon rings
        var tilt = Point("Disk Tilt", core, Vector3.zero, 0);
        tilt.localRotation = Quaternion.Euler(14f, 0f, 8f);
        var diskMat = Mat("Accretion Disk", Shader.Find("FluffFight/Blood"), Color.white);
        diskMat.SetFloat("_Shine", 0f);
        var disk = MeshObj("Accretion Disk", tilt, SaveMesh(AccretionDiskMesh(2.2f, 8f), "Accretion Disk"), diskMat).transform;
        var hot = Mat("Photon Ring", unlit, new Color(1f, 0.93f, 0.75f));
        var ring = MeshObj("Photon Ring", tilt, _fm.haloMesh, hot);
        ring.transform.localScale = new Vector3(2.05f, 0.4f, 2.05f);
        var lens = MeshObj("Lensed Ring", core, _fm.haloMesh, hot);   // the far side of the disk, bent up over the top
        lens.transform.localRotation = Quaternion.Euler(90f, 90f, 0f);  // faces the ring (east)
        lens.transform.localScale = new Vector3(1.95f, 0.25f, 1.95f);

        // rocks caught in orbit
        var debris = Point("Debris", core, Vector3.zero, 0);
        var rock = Mat("Rock", Shader.Find("FluffFight/Toon"), new Color(0.3f, 0.28f, 0.3f));
        var rng = new System.Random(4);
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.4f, r = 9f + (float)rng.NextDouble() * 4f;
            var rk = Prim(PrimitiveType.Cube, "Rock", debris, new Vector3(Mathf.Cos(a) * r, (float)rng.NextDouble() * 4f - 2f, Mathf.Sin(a) * r),
                          Vector3.one * (0.3f + (float)rng.NextDouble() * 0.6f), rock, false);
            rk.transform.localRotation = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f);
        }

        // sparks pouring in
        var sparks = InfallParticles(core);

        // scorched ground underneath
        Prim(PrimitiveType.Cylinder, "Scorch", g, new Vector3(0, 0.02f, 0), new Vector3(20f, 0.01f, 20f),
             Mat("Scorch", Shader.Find("FluffFight/Toon"), new Color(0.14f, 0.12f, 0.13f)), false);

        // sound: a constant deep roar, and a gulp when something goes in
        var hum = Src(core, Vector3.zero, 4f, 45f);
        hum.clip = Clip("BlackHoleHum");
        hum.loop = true;
        hum.playOnAwake = true;
        hum.volume = 0.8f;
        var gulp = Src(core, Vector3.zero, 6f, 90f);

        // controls, outside the pull, facing the way people come from (east)
        var bh = g.gameObject.AddComponent<FluffBlackHole>();
        Setup(bh);
        Sign(g, "BLACK HOLE", new Vector3(17f, 0, -3.5f), Vector3.right);
        var counter = StatusText(g, new Vector3(17f, 1.9f, 1f), Vector3.right);
        var sw = Button2("Gravity: ON", g, new Vector3(17f, 1.2f, 0.4f), Vector3.right, _btnMat, bh, nameof(FluffBlackHole.Toggle));
        Summon(g, new Vector3(17f, 1.2f, 1.6f), Vector3.right, new Vector3(15.5f, 1.5f, 1f));

        bh.fluffies = _fluffies;
        bh.core = core;
        bh.exit = _pitRim;
        bh.pullRadius = BlackHolePull;
        bh.horizon = BlackHoleHorizon;
        bh.disk = disk;
        bh.debris = debris;
        bh.gulp = gulp;
        bh.gulpClip = Clip("Swallow");
        bh.counter = counter;
        bh.switchLabel = sw.GetComponentInChildren<TMPro.TextMeshPro>();
        bh.backLines = BlackHoleBackLines;
        Sync(bh);
        _blackHole = bh;
    }

    /// <summary>A flat ring, white-hot inside fading through orange to dark red, with spiral streaks
    /// so you can see it turn.</summary>
    static Mesh AccretionDiskMesh(float inner, float outer)
    {
        const int segs = 96, rings = 10;
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float u = r / (float)rings;
            float rad = Mathf.Lerp(inner, outer, Mathf.Pow(u, 1.3f));
            Color baseCol = u < 0.3f ? Color.Lerp(new Color(1f, 0.97f, 0.85f), new Color(1f, 0.65f, 0.2f), u / 0.3f)
                                     : Color.Lerp(new Color(1f, 0.65f, 0.2f), new Color(0.35f, 0.04f, 0.04f), (u - 0.3f) / 0.7f);
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                float streak = 0.5f + 0.5f * Mathf.Sin(a * 3f + rad * 1.6f);                // three spiral arms
                v.Add(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rad);
                c.Add(baseCol * (0.6f + 0.55f * streak));
            }
        }
        int w = segs + 1;
        for (int r = 0; r < rings; r++)
            for (int i = 0; i < segs; i++)
            {
                int a0 = r * w + i, a1 = a0 + 1, b0 = a0 + w, b1 = b0 + 1;
                t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        var m = new Mesh { name = "Accretion Disk" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>Glowing sparks appearing all around and spiralling into the hole.</summary>
    static ParticleSystem InfallParticles(Transform core)
    {
        var go = new GameObject("Infalling Sparks");
        go.transform.SetParent(core, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.2f), new Color(1f, 0.95f, 0.8f));
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 400;
        var em = ps.emission;
        em.rateOverTime = 90f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 9f;
        shape.radiusThickness = 0.15f;                       // only from the outer shell
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = vel.y = vel.z = new ParticleSystem.MinMaxCurve(0f);
        vel.radial = new ParticleSystem.MinMaxCurve(-5.6f);  // inwards
        vel.orbitalY = new ParticleSystem.MinMaxCurve(1.2f); // and round
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 1.2f));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = _puff;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.08f;
        pr.lengthScale = 1.5f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        ps.Play();
        return ps;
    }
}
#endif
