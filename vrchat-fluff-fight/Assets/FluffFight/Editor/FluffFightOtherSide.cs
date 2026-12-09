#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Part of Fluff Fight > Build World: the Other Side. A small hidden world far beyond the field (1.5 km
/// away, under a dark red dome) that you only reach by a rare roll when you fall into the bottomless
/// pit. The tables are turned: the Fluffys are the ones having fun, and the humans are screaming.
/// Whack-a-human with giant mallets, a human blender, a roasting spit, a rack and a cage, all watched
/// by an enormous Fluffy in the sky. Everything is local scenery driven by FluffOtherSide.
/// </summary>
public static partial class FluffFightBuilder
{
    static readonly Vector3 OtherSideCenter = new Vector3(0f, 0f, 1500f);
    const float OtherSideRadius = 44f;
    static FluffMats _fm;                 // set by Build (the Fluffy materials, for the fake Fluffys here)
    static Transform _houseSpawn;         // where you wake up
    static FluffOtherSide _otherSide;     // handed to the pit

    // what FluffOtherSide animates, collected while building
    static List<Transform> _osSpin, _osHit, _osBob, _osShake;
    static List<Vector3> _osAxes;
    static List<float> _osSpeeds, _osPeriods;
    static List<ParticleSystem> _osBlood;
    static List<AudioSource> _osHitAudio, _osScreamers, _osGigglers;
    static Material _osBloodMat, _osHair, _osDarkFace;
    static Material[] _osSkin, _osShirt, _osPants;

    static void BuildOtherSide(Transform pg)
    {
        _otherSide = null;
        if (_fm == null) throw new System.Exception("the Fluffy materials weren't made");
        _osSpin = new List<Transform>(); _osHit = new List<Transform>(); _osBob = new List<Transform>(); _osShake = new List<Transform>();
        _osAxes = new List<Vector3>(); _osSpeeds = new List<float>(); _osPeriods = new List<float>();
        _osBlood = new List<ParticleSystem>();
        _osHitAudio = new List<AudioSource>(); _osScreamers = new List<AudioSource>(); _osGigglers = new List<AudioSource>();

        var g = Group("The Other Side", pg, OtherSideCenter, 0);
        Shader toon = Shader.Find("FluffFight/Toon");
        _osBloodMat = _fm.blood;
        _osHair = Mat("Human Hair", toon, new Color(0.22f, 0.15f, 0.1f));
        _osDarkFace = Mat("Human Face", toon, new Color(0.12f, 0.05f, 0.05f));
        _osSkin = new[] { Mat("Skin 1", toon, new Color(0.96f, 0.8f, 0.68f)), Mat("Skin 2", toon, new Color(0.78f, 0.57f, 0.42f)),
                          Mat("Skin 3", toon, new Color(0.5f, 0.34f, 0.24f)) };
        _osShirt = new[] { Mat("Shirt Blue", toon, new Color(0.25f, 0.4f, 0.75f)), Mat("Shirt White", toon, new Color(0.9f, 0.9f, 0.88f)),
                           Mat("Shirt Green", toon, new Color(0.3f, 0.55f, 0.3f)), Mat("Shirt Pink", toon, new Color(0.9f, 0.5f, 0.6f)) };
        _osPants = new[] { Mat("Jeans", toon, new Color(0.2f, 0.25f, 0.4f)), Mat("Pants Khaki", toon, new Color(0.6f, 0.52f, 0.36f)),
                           Mat("Pants Black", toon, new Color(0.12f, 0.12f, 0.14f)) };

        // ---- the place: dark ground, a red dome for a sky, and invisible walls just inside it
        var ground = Mat("Other Ground", toon, new Color(0.26f, 0.1f, 0.12f));
        Prim(PrimitiveType.Cube, "Ground", g, new Vector3(0, -0.5f, 0), new Vector3(2 * OtherSideRadius + 4, 1f, 2 * OtherSideRadius + 4), ground, true);
        var sky = Mat("Other Sky", Shader.Find("FluffFight/Blood"), Color.white);
        sky.SetFloat("_Shine", 0f);
        MeshObj("Sky Dome", g, SaveMesh(SkyDomeMesh(OtherSideRadius), "Other Sky Dome"), sky);
        for (int i = 0; i < 32; i++)
        {
            float a = i / 32f * Mathf.PI * 2f;
            var wall = Prim(PrimitiveType.Cube, "Edge", g, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (OtherSideRadius - 4f) + Vector3.up * 3f,
                            new Vector3(9f, 6f, 0.5f), _dark, true);
            wall.transform.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90f, 0);
            Object.DestroyImmediate(wall.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(wall.GetComponent<MeshFilter>());
        }
        var rng = new System.Random(66);
        float Rn(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        for (int i = 0; i < 40; i++)   // old blood everywhere
        {
            float a = Rn(0, Mathf.PI * 2f), r = Mathf.Sqrt((float)rng.NextDouble()) * 34f;
            var sp = MeshObj("Old Blood", g, _fm.splatMeshes[i % _fm.splatMeshes.Length], _osBloodMat);
            sp.transform.localPosition = new Vector3(Mathf.Cos(a) * r, 0.01f, Mathf.Sin(a) * r);
            sp.transform.localRotation = Quaternion.Euler(-90, Rn(0, 360), 0);
            sp.transform.localScale = Vector3.one * Rn(0.8f, 2.6f);
        }

        // ---- the one watching over it all
        var big = FakeFluffy("The Big Fluffy", g, new Vector3(0, 19f, 30f), 180f, 14f);
        _osBob.Add(big);
        var bigVoice = Src(big, Vector3.zero, 25f, 120f);
        bigVoice.pitch = 0.55f;
        _osGigglers.Add(bigVoice);

        // ---- where you land: a sign, a timer and the way out
        var arrival = Point("Arrival", g, new Vector3(0, 0.1f, -30f), 0);
        Sign(g, "THE OTHER SIDE", new Vector3(-3.5f, 0, -26.5f), Vector3.back);
        var sub = Text("Subtitle", g, new Vector3(-3.5f, 2.35f, -26.52f), new Vector2(3f, 0.4f), 0.3f, _font,
                       "<i>the Fluffys would like to return the favour</i>");
        sub.transform.localRotation = Quaternion.identity;
        sub.color = new Color(1f, 0.85f, 0.85f);
        var timer = StatusText(g, new Vector3(3.5f, 1.9f, -26.5f), Vector3.back);

        var os = g.gameObject.AddComponent<FluffOtherSide>();
        Setup(os);
        Button2("WAKE UP", g, new Vector3(3.5f, 1.2f, -26.5f), Vector3.back, _btnMat, os, nameof(FluffOtherSide.WakeUp));

        // ---- the attractions
        WhackAHuman(Group("Whack-a-Human", g, new Vector3(-13f, 0, -10f), 30f));
        HumanBlender(Group("Human Blender", g, new Vector3(13f, 0, -9f), -30f));
        RoastingSpit(Group("Roasting Spit", g, new Vector3(-15f, 0, 9f), 60f));
        TheRack(Group("The Rack", g, new Vector3(15f, 0, 9f), -60f));
        HumanCage(Group("The Cage", g, new Vector3(0, 0, 14f), 0));
        for (int i = 0; i < 8; i++)   // a crowd of Fluffys bouncing about, cheering it all on
        {
            float a = (i / 8f) * Mathf.PI * 2f + 0.2f, r = Rn(5f, 8f);
            var p = new Vector3(Mathf.Cos(a) * r, 0.45f * 1.3f, Mathf.Sin(a) * r - 6f);
            var f = FakeFluffy("Cheering Fluffy", g, p, Rn(0, 360), 1.3f);
            _osBob.Add(f);
            if (i % 3 == 0) _osGigglers.Add(Src(f, Vector3.zero, 2f, 30f));
        }
        var drone = Src(g, new Vector3(0, 4f, 0), 60f, 200f);
        drone.clip = Clip("OtherSideDrone");
        drone.loop = true;
        drone.playOnAwake = true;
        drone.spatialBlend = 0.6f;
        drone.volume = 0.6f;

        os.arrival = arrival;
        os.wakeSpot = _houseSpawn;
        os.center = g;
        os.areaRadius = OtherSideRadius;
        os.stay = 75f;
        os.timerText = timer;
        os.spinners = _osSpin.ToArray();
        os.spinAxes = _osAxes.ToArray();
        os.spinSpeeds = _osSpeeds.ToArray();
        os.hitters = _osHit.ToArray();
        os.hitPeriods = _osPeriods.ToArray();
        os.hitBlood = _osBlood.ToArray();
        os.hitAudio = _osHitAudio.ToArray();
        os.hitClips = new[] { Clip("Thwack"), Clip("Splat"), Clip("Bonk") };
        os.bobbers = _osBob.ToArray();
        os.shakers = _osShake.ToArray();
        os.screamers = _osScreamers.ToArray();
        os.screams = new[] { Clip("HumanScream1"), Clip("HumanScream2"), Clip("HumanScream3"), Clip("Death") };
        os.gigglers = _osGigglers.ToArray();
        os.giggle = Clip("Giggle");
        Sync(os);
        _otherSide = os;
    }

    // ------------------------------------------------------------------ the attractions

    /// <summary>Four people buried up to their necks, and four Fluffys with giant mallets.</summary>
    static void WhackAHuman(Transform w)
    {
        var handle = Mat("Mallet Handle", Shader.Find("FluffFight/Toon"), new Color(0.55f, 0.38f, 0.22f));
        Sign(w, "WHACK-A-HUMAN", new Vector3(0, 0, -3f), Vector3.back);
        for (int i = 0; i < 4; i++)
        {
            float x = -3f + i * 2f;
            var victim = Human("Buried Human", w, new Vector3(x, -1.42f, 0), 180f, i, false);
            _osShake.Add(victim);
            var mound = Prim(PrimitiveType.Sphere, "Dirt Mound", w, new Vector3(x, 0, 0), new Vector3(0.9f, 0.25f, 0.9f),
                             Mat("Other Dirt", Shader.Find("FluffFight/Toon"), new Color(0.32f, 0.2f, 0.14f)), false);
            var top = new Vector3(x, 0.4f, 0);                      // the top of the head
            var pivot = new Vector3(x, 1.25f, 1.9f);                // the Fluffy's "hands"
            var f = FakeFluffy("Whacking Fluffy", w, new Vector3(x, 0.45f * 1.6f, 2.35f), 180f, 1.6f);
            _osGigglers.Add(Src(f, Vector3.zero, 2f, 30f));
            var mallet = Point("Mallet", w, pivot, 0);
            var d = top + Vector3.up * 0.2f - pivot;
            mallet.localRotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            float len = d.magnitude;
            Prim(PrimitiveType.Cube, "Handle", mallet, new Vector3(0, 0, len / 2), new Vector3(0.07f, 0.07f, len), handle, false);
            Prim(PrimitiveType.Cylinder, "Head", mallet, new Vector3(0, 0, len), new Vector3(0.45f, 0.35f, 0.45f), _red, false)
                .transform.localRotation = Quaternion.Euler(0, 0, 90);   // across the handle
            _osHit.Add(mallet);
            _osPeriods.Add(1.5f + i * 0.17f);
            var blood = BuildBloodParticles(w, _fm.puff);
            blood.transform.localPosition = top;
            blood.transform.localRotation = Quaternion.Euler(-90, 0, 0);   // spray up and out
            _osBlood.Add(blood);
            _osHitAudio.Add(Src(w, top, 2f, 35f));
            if (i % 2 == 0) _osScreamers.Add(Src(w, top, 3f, 40f));
        }
    }

    /// <summary>A giant blender with someone spinning in it, and a Fluffy on the button.</summary>
    static void HumanBlender(Transform b)
    {
        var glass = Mat("Glass", Shader.Find("FluffFight/Glass"), new Color(0.7f, 0.9f, 1f, 0.12f));
        Prim(PrimitiveType.Cube, "Base", b, new Vector3(0, 0.6f, 0), new Vector3(2.4f, 1.2f, 2.4f), _metal, true);
        Prim(PrimitiveType.Cylinder, "Jar", b, new Vector3(0, 1.2f + 1.6f, 0), new Vector3(2f, 1.6f, 2f), glass, false);
        Prim(PrimitiveType.Cylinder, "Lid", b, new Vector3(0, 4.45f, 0), new Vector3(2.1f, 0.08f, 2.1f), _dark, false);
        Prim(PrimitiveType.Cylinder, "Smoothie", b, new Vector3(0, 1.2f + 0.45f, 0), new Vector3(1.9f, 0.45f, 1.9f), _osBloodMat, false);
        var spin = Point("Spinning", b, new Vector3(0, 1.3f, 0), 0);
        var h = Human("Blended Human", spin, new Vector3(0.25f, 0, 0), 0, 1, true);
        h.localScale = Vector3.one * 0.75f;
        h.localRotation = Quaternion.Euler(0, 0, 25f);
        var blade = Point("Blade", b, new Vector3(0, 1.35f, 0), 0);
        Prim(PrimitiveType.Cube, "Blade A", blade, Vector3.zero, new Vector3(1.6f, 0.03f, 0.2f), _metal, false);
        Prim(PrimitiveType.Cube, "Blade B", blade, Vector3.zero, new Vector3(0.2f, 0.03f, 1.6f), _metal, false);
        _osSpin.Add(spin); _osAxes.Add(Vector3.up); _osSpeeds.Add(330f);
        _osSpin.Add(blade); _osAxes.Add(Vector3.up); _osSpeeds.Add(-900f);
        var drops = Particles("Splashes", b, new Vector3(0, 2.2f, 0), new Color(0.8f, 0.02f, 0.05f), new Color(0.5f, 0, 0.02f),
                              0.05f, 0.12f, 1.5f, 3f, 0.4f, 0.8f, 1.2f, 180f);
        Loop(drops, 20f);
        // a crate to stand on, the button, and the Fluffy pressing it
        Prim(PrimitiveType.Cube, "Crate", b, new Vector3(1.9f, 0.5f, -0.6f), Vector3.one, _wood, true);
        Prim(PrimitiveType.Cube, "Button", b, new Vector3(1.25f, 0.9f, -0.6f), new Vector3(0.15f, 0.25f, 0.25f), _red, false);
        var f = FakeFluffy("Blending Fluffy", b, new Vector3(1.9f, 1f + 0.45f * 1.3f, -0.6f), -90f, 1.3f);
        _osBob.Add(f);
        _osGigglers.Add(Src(f, Vector3.zero, 2f, 30f));
        _osScreamers.Add(Src(b, new Vector3(0, 2f, 0), 3f, 45f));
        var motor = Src(b, new Vector3(0, 0.6f, 0), 3f, 30f);
        motor.clip = Clip("BlenderLoop");
        motor.loop = true;
        motor.playOnAwake = true;
        motor.volume = 0.6f;
    }

    /// <summary>Someone turning slowly over a fire. A Fluffy works the crank.</summary>
    static void RoastingSpit(Transform s)
    {
        foreach (float x in new[] { -1.6f, 1.6f })
        {
            Prim(PrimitiveType.Cube, "Post", s, new Vector3(x, 0.75f, 0), new Vector3(0.12f, 1.5f, 0.12f), _wood, true);
            Prim(PrimitiveType.Cube, "Fork", s, new Vector3(x, 1.5f, 0), new Vector3(0.1f, 0.1f, 0.4f), _wood, false);
        }
        var spit = Point("Spit", s, new Vector3(0, 1.5f, 0), 0);
        Prim(PrimitiveType.Cylinder, "Pole", spit, Vector3.zero, new Vector3(0.06f, 1.9f, 0.06f), _metal, false)
            .transform.localRotation = Quaternion.Euler(0, 0, 90);
        var h = Human("Roasting Human", spit, new Vector3(-0.85f, 0, 0), 0, 2, false);
        h.localRotation = Quaternion.Euler(0, 0, -90);
        _osSpin.Add(spit); _osAxes.Add(Vector3.right); _osSpeeds.Add(45f);
        _osShake.Add(h);
        // the fire
        Shader unlit = Shader.Find("FluffFight/Unlit");
        var flameA = Mat("Flame", unlit, new Color(1f, 0.6f, 0.15f));
        var flameB = Mat("Flame Yellow", unlit, new Color(1f, 0.88f, 0.3f));
        for (int i = 0; i < 5; i++)
        {
            Prim(PrimitiveType.Cylinder, "Log", s, new Vector3(-0.9f + i * 0.45f, 0.1f, 0), new Vector3(0.18f, 0.6f, 0.18f), _wood, false)
                .transform.localRotation = Quaternion.Euler(90, i * 37f, 0);
            var fl = MeshObj("Flame", s, _spike, i % 2 == 0 ? flameA : flameB);
            fl.transform.localPosition = new Vector3(-0.9f + i * 0.45f, 0.15f, (i % 2) * 0.15f - 0.07f);
            fl.transform.localScale = new Vector3(0.25f, 0.7f + (i % 3) * 0.2f, 0.25f);
            _osShake.Add(fl.transform);
        }
        Loop(Particles("Embers", s, new Vector3(0, 0.4f, 0), new Color(1f, 0.55f, 0.1f), new Color(1f, 0.9f, 0.3f),
                       0.03f, 0.07f, 0.6f, 1.6f, 0.8f, 1.6f, -0.15f, 25f), 14f);
        s.GetChild(s.childCount - 1).localRotation = Quaternion.Euler(-90, 0, 0);
        var f = FakeFluffy("Cranking Fluffy", s, new Vector3(2.3f, 0.45f * 1.3f, 0), -90f, 1.3f);
        _osBob.Add(f);
        _osGigglers.Add(Src(f, Vector3.zero, 2f, 30f));
        _osScreamers.Add(Src(s, new Vector3(0, 1.5f, 0), 3f, 45f));
    }

    /// <summary>Someone being stretched on a table. A Fluffy winds the wheel.</summary>
    static void TheRack(Transform r)
    {
        Prim(PrimitiveType.Cube, "Table", r, new Vector3(0, 0.45f, 0), new Vector3(2.6f, 0.15f, 0.9f), _wood, true);
        foreach (float x in new[] { -1.2f, 1.2f })
            foreach (float z in new[] { -0.38f, 0.38f })
                Prim(PrimitiveType.Cube, "Leg", r, new Vector3(x, 0.2f, z), new Vector3(0.1f, 0.4f, 0.1f), _wood, false);
        var h = Human("Stretched Human", r, new Vector3(-0.95f, 0.62f, 0), 0, 3, true);   // arms up = stretched out past the head
        h.localRotation = Quaternion.Euler(-90, 0, 0) * Quaternion.Euler(0, 0, -90);
        h.localScale = new Vector3(1f, 1.12f, 1f);                                     // a bit longer than they used to be
        _osShake.Add(h);
        var wheel = Point("Wheel", r, new Vector3(1.55f, 0.75f, 0), 0);
        Prim(PrimitiveType.Cylinder, "Drum", wheel, Vector3.zero, new Vector3(0.5f, 0.45f, 0.5f), _wood, false)
            .transform.localRotation = Quaternion.Euler(90, 0, 0);
        for (int k = 0; k < 4; k++)
            Prim(PrimitiveType.Cube, "Spoke", wheel, Vector3.zero, new Vector3(1.3f, 0.07f, 0.07f), _dark, false)
                .transform.localRotation = Quaternion.Euler(0, 0, k * 45f);
        _osSpin.Add(wheel); _osAxes.Add(Vector3.forward); _osSpeeds.Add(-25f);
        foreach (float z in new[] { -0.15f, 0.15f })
        {
            Prim(PrimitiveType.Cube, "Rope", r, new Vector3(1.25f, 0.68f, z), new Vector3(0.6f, 0.03f, 0.03f), _wood, false);   // to the wrists
            Prim(PrimitiveType.Cube, "Rope", r, new Vector3(-1.2f, 0.64f, z), new Vector3(0.3f, 0.03f, 0.03f), _wood, false);   // the ankles, tied to the table
        }
        var f = FakeFluffy("Winding Fluffy", r, new Vector3(2.2f, 0.45f * 1.3f, 0.6f), -120f, 1.3f);
        _osBob.Add(f);
        _osGigglers.Add(Src(f, Vector3.zero, 2f, 30f));
        _osScreamers.Add(Src(r, new Vector3(0, 0.8f, 0), 3f, 45f));
    }

    /// <summary>A cage of people waiting their turn, a Fluffy guard, and what's left of the last lot.</summary>
    static void HumanCage(Transform c)
    {
        Prim(PrimitiveType.Cube, "Floor", c, new Vector3(0, 0.05f, 0), new Vector3(4.2f, 0.1f, 3.2f), _metal, true);
        Prim(PrimitiveType.Cube, "Roof", c, new Vector3(0, 2.6f, 0), new Vector3(4.2f, 0.1f, 3.2f), _metal, false);
        for (int i = 0; i <= 14; i++)
        {
            Vector3 p = i <= 7 ? new Vector3(-2f + 4f * (i / 7f), 0, -1.5f) : new Vector3(-2f + 4f * ((i - 7) / 7f), 0, 1.5f);
            Prim(PrimitiveType.Cylinder, "Bar", c, p + Vector3.up * 1.3f, new Vector3(0.06f, 1.3f, 0.06f), _metal, true);
        }
        for (int i = 1; i < 5; i++)
            foreach (float x in new[] { -2f, 2f })
                Prim(PrimitiveType.Cylinder, "Bar", c, new Vector3(x, 1.3f, -1.5f + i * 0.6f), new Vector3(0.06f, 1.3f, 0.06f), _metal, true);
        for (int i = 0; i < 3; i++)
        {
            var h = Human("Caged Human", c, new Vector3(-1.1f + i * 1.1f, 0.1f, 0.2f * (i % 2)), 180f + (i - 1) * 20f, 4 + i, true);
            _osShake.Add(h);
            if (i != 1) _osScreamers.Add(Src(h, new Vector3(0, 1.6f, 0), 3f, 40f));
        }
        var guard = FakeFluffy("Guard Fluffy", c, new Vector3(2.9f, 0.45f * 1.5f, -2.2f), 200f, 1.5f);
        _osBob.Add(guard);
        _osGigglers.Add(Src(guard, Vector3.zero, 2f, 30f));
        var spear = Point("Spear", guard, new Vector3(0.45f, 0.1f, 0.1f), 0);
        Prim(PrimitiveType.Cylinder, "Shaft", spear, Vector3.zero, new Vector3(0.05f, 1.2f, 0.05f), _wood, false);
        var tip = MeshObj("Tip", spear, _spike, _metal);
        tip.transform.localPosition = new Vector3(0, 1.2f, 0);
        tip.transform.localScale = new Vector3(0.09f, 0.3f, 0.09f);
        var bone = Mat("Bone", Shader.Find("FluffFight/Toon"), new Color(0.93f, 0.9f, 0.8f));
        var rng = new System.Random(13);
        for (int i = 0; i < 14; i++)   // the pile of bones out front
        {
            var b = Point("Bone", c, new Vector3(-3.2f + (float)rng.NextDouble() * 1.2f, 0.06f, -2.6f + (float)rng.NextDouble() * 1.2f),
                          (float)rng.NextDouble() * 360f);
            Prim(PrimitiveType.Cylinder, "Shaft", b, Vector3.zero, new Vector3(0.05f, 0.22f, 0.05f), bone, false)
                .transform.localRotation = Quaternion.Euler(90, 0, 0);
            foreach (float z in new[] { -0.22f, 0.22f })
                foreach (float x in new[] { -0.03f, 0.03f })
                    Prim(PrimitiveType.Sphere, "Knob", b, new Vector3(x, 0, z), Vector3.one * 0.08f, bone, false);
        }
        Prim(PrimitiveType.Sphere, "Skull", c, new Vector3(-2.3f, 0.14f, -2.3f), new Vector3(0.28f, 0.26f, 0.3f), bone, false);
    }

    // ------------------------------------------------------------------ people and Fluffys

    /// <summary>A simple cartoon person standing at <paramref name="pos"/> (feet), mouth wide open, a bit
    /// bloody. Returns the root, about 1.75 m tall.</summary>
    static Transform Human(string name, Transform parent, Vector3 pos, float rotY, int look, bool armsUp)
    {
        var h = Point(name, parent, pos, rotY);
        var skin = _osSkin[look % _osSkin.Length];
        var shirt = _osShirt[look % _osShirt.Length];
        var pants = _osPants[look % _osPants.Length];
        foreach (float x in new[] { -0.1f, 0.1f })
            Prim(PrimitiveType.Capsule, "Leg", h, new Vector3(x, 0.42f, 0), new Vector3(0.16f, 0.42f, 0.16f), pants, false);
        Prim(PrimitiveType.Capsule, "Body", h, new Vector3(0, 1.12f, 0), new Vector3(0.4f, 0.33f, 0.25f), shirt, false);
        foreach (float side in new[] { -1f, 1f })
        {
            var arm = Point("Arm", h, new Vector3(0.24f * side, 1.38f, 0), 0);
            arm.localRotation = Quaternion.Euler(0, 0, armsUp ? side * 155f : side * 12f);
            Prim(PrimitiveType.Capsule, "Sleeve", arm, new Vector3(0, -0.18f, 0), new Vector3(0.13f, 0.17f, 0.13f), shirt, false);
            Prim(PrimitiveType.Capsule, "Forearm", arm, new Vector3(0, -0.46f, 0), new Vector3(0.1f, 0.17f, 0.1f), skin, false);
        }
        Prim(PrimitiveType.Sphere, "Head", h, new Vector3(0, 1.64f, 0), new Vector3(0.26f, 0.29f, 0.26f), skin, false);
        Prim(PrimitiveType.Sphere, "Hair", h, new Vector3(0, 1.73f, -0.025f), new Vector3(0.27f, 0.16f, 0.27f), _osHair, false);
        foreach (float x in new[] { -0.055f, 0.055f })
        {
            Prim(PrimitiveType.Sphere, "Eye", h, new Vector3(x, 1.68f, 0.115f), new Vector3(0.055f, 0.065f, 0.03f), _white, false);
            Prim(PrimitiveType.Sphere, "Pupil", h, new Vector3(x, 1.68f, 0.13f), Vector3.one * 0.022f, _osDarkFace, false);
            Prim(PrimitiveType.Cube, "Brow", h, new Vector3(x, 1.735f, 0.12f), new Vector3(0.06f, 0.012f, 0.01f), _osHair, false)
                .transform.localRotation = Quaternion.Euler(0, 0, x > 0 ? -20f : 20f);          // worried
        }
        Prim(PrimitiveType.Sphere, "Mouth", h, new Vector3(0, 1.575f, 0.12f), new Vector3(0.075f, 0.1f, 0.03f), _osDarkFace, false);   // AAAAA
        var rng = new System.Random(look * 31 + 5);
        for (int i = 0; i < 5; i++)   // cartoon blood
        {
            var p = i < 2 ? new Vector3((float)rng.NextDouble() * 0.16f - 0.08f, 1.6f + (float)rng.NextDouble() * 0.12f, 0.12f)
                          : new Vector3((float)rng.NextDouble() * 0.3f - 0.15f, 0.95f + (float)rng.NextDouble() * 0.35f, 0.12f);
            Prim(PrimitiveType.Sphere, "Blood", h, p, new Vector3(0.07f, 0.09f, 0.03f), _osBloodMat, false);
        }
        return h;
    }

    /// <summary>A Fluffy that's just for show (no physics, no health): same fur, face and crown.</summary>
    static Transform FakeFluffy(string name, Transform parent, Vector3 pos, float rotY, float scale)
    {
        var f = Point(name, parent, pos, rotY);
        f.localScale = Vector3.one * scale;
        Prim(PrimitiveType.Sphere, "Body", f, Vector3.zero, Vector3.one * (R * 2f), _fm.furBase, false);
        MeshObj("Fur", f, _fm.furMesh, _fm.fur);
        BuildFace(f, _fm.white, _fm.iris, _fm.irisDark, _fm.irisLight, _fm.dark, _fm.lid, _fm.mouth, _fm.tongue,
                  out _, out _, out _, out _, out _, out _);
        BuildCrown(f, _fm.crown, _fm.crownBand);
        return f;
    }

    static AudioSource Src(Transform parent, Vector3 pos, float min, float max)
    {
        var go = new GameObject("Sound");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.rolloffMode = AudioRolloffMode.Logarithmic;
        a.minDistance = min;
        a.maxDistance = max;
        return a;
    }

    static void Loop(ParticleSystem ps, float rate)
    {
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        var em = ps.emission;
        em.rateOverTime = rate;
        ps.Play();
    }

    /// <summary>The sky: a hemisphere seen from inside, deep red at the horizon, nearly black overhead.</summary>
    static Mesh SkyDomeMesh(float radius)
    {
        const int segs = 48, rings = 16;
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            float el = r / (float)rings * Mathf.PI * 0.5f;
            var col = Color.Lerp(new Color(0.55f, 0.08f, 0.1f), new Color(0.07f, 0.01f, 0.05f), Mathf.Pow(r / (float)rings, 0.7f));
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)) * radius + Vector3.down * 1f);
                c.Add(col);
            }
        }
        int w = segs + 1;
        for (int r = 0; r < rings; r++)
            for (int i = 0; i < segs; i++)
            {
                int a0 = r * w + i, a1 = a0 + 1, b0 = a0 + w, b1 = b0 + 1;
                t.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        var m = new Mesh { name = "Other Sky Dome" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
#endif
