#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// Part of Fluff Fight > Build World: one Fluffy (ball, face, crown, HUD, effects and its own
/// FluffManager), and the Fluffy House where they all live, each on its own bed.
/// </summary>
public static partial class FluffFightBuilder
{
    class FluffMats
    {
        public Material furBase, fur, white, iris, irisDark, irisLight, dark, lid, mouth, tongue, crown, crownBand, star,
                        barBack, barFill, puff, font, popFont, blood, ghost;
        public PhysicMaterial bouncy;
        public Mesh furMesh, starMesh, haloMesh;
        public Mesh[] splatMeshes, woundMeshes;
    }

    static readonly string[] LastWords =
    {
        "Tell my mom I lov-", "I see... the light...", "x_x", "Avenge meeee...", "Worth it.", "Rosebud...",
        "I regret nothing!", "It's so cold...", "Bury me with my crown", "Why...", "*gurgle*", "I'll haunt you for this",
    };
    static readonly string[] RespawnLines =
    {
        "...where am I?", "I'm baaack!", "New Fluffy, who dis?", "Did I miss anything?", "I had the weirdest dream",
        "Respawned and ready to suffer!", "Wait, didn't I die?",
    };

    // each one's voice: Fluffy, Puffy (squeakier), Fuzzy (deeper), Muffin (squeakiest), Nugget, Biscuit
    static readonly float[] VoicePitch = { 1f, 1.15f, 0.86f, 1.27f, 0.95f, 1.07f };

    static FluffyTarget BuildFluffy(int index, string name, Transform parent, Transform bed, Transform ringFloat, FluffMats m, out FluffManager mgr)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(parent, false);

        var fluffy = new GameObject(name + " Ball");
        fluffy.transform.SetParent(holder, false);
        fluffy.transform.SetPositionAndRotation(bed.position, bed.rotation);
        var rb = fluffy.AddComponent<Rigidbody>();
        rb.mass = 4f;
        rb.drag = 0.4f;
        rb.angularDrag = 0.8f;
        rb.useGravity = false;                       // FluffyTarget applies gravity itself (none while floating in the ring)
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var sc = fluffy.AddComponent<SphereCollider>();
        sc.radius = R + 0.05f;
        sc.sharedMaterial = m.bouncy;
        var sfx = fluffy.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 1f;
        sfx.rolloffMode = AudioRolloffMode.Logarithmic;
        sfx.minDistance = 2f;
        sfx.maxDistance = 70f;
        var pickup = fluffy.AddComponent<VRCPickup>();
        pickup.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        pickup.orientation = VRC_Pickup.PickupOrientation.Any;
        pickup.InteractionText = "Grab " + name;
        pickup.UseText = "";
        pickup.proximity = 1.5f;
        pickup.ThrowVelocityBoostScale = 1.6f;
        var voice = fluffy.AddComponent<AudioSource>();          // screams, separate from the hit sounds
        voice.playOnAwake = false;
        voice.spatialBlend = 1f;
        voice.rolloffMode = AudioRolloffMode.Logarithmic;
        voice.minDistance = 3f;
        voice.maxDistance = 120f;                                  // you can hear it fall off the skyscraper
        var objSync = fluffy.AddComponent<VRCObjectSync>();
        objSync.AllowCollisionOwnershipTransfer = false;

        var visual = new GameObject("Visual").transform;
        visual.SetParent(fluffy.transform, false);
        Prim(PrimitiveType.Sphere, "Body", visual, Vector3.zero, Vector3.one * (R * 2f), m.furBase, false);
        MeshObj("Fur", visual, m.furMesh, m.fur);
        BuildFace(visual, m.white, m.iris, m.irisDark, m.irisLight, m.dark, m.lid, m.mouth, m.tongue,
                  out var lidL, out var lidR, out var eyesOpen, out var eyesKO, out var smile, out var ouch);
        BuildCrown(visual, m.crown, m.crownBand);
        var wounds = new GameObject[m.woundMeshes.Length];
        for (int w = 0; w < wounds.Length; w++)
        {
            wounds[w] = MeshObj("Wound " + (w + 1), visual, m.woundMeshes[w], m.blood);
            wounds[w].SetActive(false);
        }

        // HUD: name, health bar and speech bubble, floating above it
        var hud = new GameObject(name + " HUD").transform;
        hud.SetParent(holder, false);
        hud.position = bed.position + Vector3.up * (R + 0.55f);
        var nameT = Text("Name", hud, new Vector3(0, 0.1f, 0), new Vector2(1.2f, 0.14f), 1.2f, m.popFont, "<b>" + name.ToUpper() + "</b>");
        nameT.color = new Color(1f, 0.86f, 0.25f);
        var bar = new GameObject("Bar").transform;
        bar.SetParent(hud, false);
        bar.localScale = new Vector3(0.8f, 0.07f, 1f);
        Prim(PrimitiveType.Quad, "Back", bar, new Vector3(0, 0, 0.003f), new Vector3(1.04f, 1.4f, 1f), m.barBack, false);
        var fill = Prim(PrimitiveType.Quad, "Fill", bar, Vector3.zero, Vector3.one, m.barFill, false);
        var bubbleHolder = new GameObject("Bubble").transform;
        bubbleHolder.SetParent(hud, false);
        bubbleHolder.localPosition = new Vector3(0, 0.36f, 0);
        Prim(PrimitiveType.Quad, "Back", bubbleHolder, new Vector3(0, 0, 0.003f), new Vector3(1.3f, 0.3f, 1f), m.white, false);
        Prim(PrimitiveType.Quad, "Tail", bubbleHolder, new Vector3(0, -0.15f, 0.004f), new Vector3(0.1f, 0.1f, 1f), m.white, false)
            .transform.localRotation = Quaternion.Euler(0, 0, 45);
        var bubble = Text("Text", bubbleHolder, Vector3.zero, new Vector2(1.2f, 0.25f), 0.9f, m.font, "Hi!");
        bubble.color = new Color(0.1f, 0.08f, 0.1f);
        // its ghost: rises out of the corpse when it dies
        var ghost = new GameObject(name + " Ghost").transform;
        ghost.SetParent(holder, false);
        ghost.position = bed.position;
        Prim(PrimitiveType.Sphere, "Spirit", ghost, Vector3.zero, new Vector3(0.62f, 0.7f, 0.62f), m.ghost, false);
        Prim(PrimitiveType.Sphere, "Eye", ghost, new Vector3(-0.1f, 0.08f, 0.27f), Vector3.one * 0.07f, m.dark, false);
        Prim(PrimitiveType.Sphere, "Eye", ghost, new Vector3(0.1f, 0.08f, 0.27f), Vector3.one * 0.07f, m.dark, false);
        Prim(PrimitiveType.Sphere, "Mouth", ghost, new Vector3(0f, -0.08f, 0.29f), new Vector3(0.09f, 0.12f, 0.04f), m.dark, false);
        var halo = MeshObj("Halo", ghost, m.haloMesh, m.star);
        halo.transform.localPosition = new Vector3(0, 0.5f, 0);
        halo.transform.localScale = Vector3.one * 0.22f;
        ghost.gameObject.SetActive(false);

        var pop = Text("Pop Text", holder, bed.position, new Vector2(1.4f, 0.6f), 2.2f, m.popFont, "POW!");
        pop.color = new Color(1f, 0.78f, 0.15f);
        pop.gameObject.SetActive(false);
        var fx = BuildFluffParticles(holder, m.puff);
        var bloodFx = BuildBloodParticles(holder, m.puff);
        var splatRoot = new GameObject("Blood Splats").transform;
        splatRoot.SetParent(holder, false);
        var splats = new Transform[10];
        for (int k = 0; k < splats.Length; k++)
        {
            var sp = MeshObj("Splat " + (k + 1), splatRoot, m.splatMeshes[k % m.splatMeshes.Length], m.blood);
            sp.SetActive(false);
            splats[k] = sp.transform;
        }

        var mgrGo = new GameObject(name + " Manager");
        mgrGo.transform.SetParent(holder, false);
        mgr = mgrGo.AddComponent<FluffManager>();
        Setup(mgr);

        var target = fluffy.AddComponent<FluffyTarget>();
        Setup(target);
        target.manager = mgr;
        target.fluffName = name;
        target.home = bed;
        target.ringCenter = ringFloat;
        target.visual = visual;
        target.body = rb;
        target.pickup = pickup;
        target.objectSync = objSync;
        target.lidL = lidL;
        target.lidR = lidR;
        target.eyesOpen = eyesOpen;
        target.eyesKO = eyesKO;
        target.mouthSmile = smile;
        target.mouthOuch = ouch;
        target.ghost = ghost;
        target.lastWords = LastWords;
        target.respawnLines = RespawnLines;
        target.fluffFx = fx;
        target.sfx = sfx;
        target.punchClips = new[] { Clip("Punch1"), Clip("Punch2"), Clip("Punch3") };
        target.bonkClip = Clip("Bonk");
        target.squeakClip = Clip("Squeak");
        target.thwackClip = Clip("Thwack");
        target.deathClip = Clip("Death");
        target.reviveClip = Clip("Revive");
        target.boingClip = Clip("Boing");
        target.splatClip = Clip("Splat");
        target.stabClip = Clip("Stab");
        target.shredClip = Clip("Shred");
        target.owClips = new[] { Clip("Ow1"), Clip("Ow2"), Clip("Ow3"), Clip("Ow4") };
        target.hud = hud;
        target.healthFill = fill.transform;
        target.healthFillRenderer = fill.GetComponent<Renderer>();
        target.bubble = bubble;
        target.popText = pop;
        target.popRoot = pop.transform;
        target.bubbleRoot = bubbleHolder.gameObject;
        target.lines = Lines;
        target.radius = R;
        target.voice = voice;
        target.voicePitch = VoicePitch[index % VoicePitch.Length];
        target.screamClips = new[] { Clip("Scream1"), Clip("Scream2") };
        target.fallScream = Clip("ScreamFall");
        target.panicScream = Clip("ScreamPanic");
        target.yelpClip = Clip("Yelp");
        target.bloodFx = bloodFx;
        target.splats = splats;
        target.wounds = wounds;
        Sync(target);

        mgr.fluffy = target;
        Sync(mgr);
        return target;
    }

    // ------------------------------------------------------------------ blood

    static ParticleSystem BuildBloodParticles(Transform parent, Material mat)
    {
        var go = new GameObject("Blood FX");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.075f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.03f, 0.05f), new Color(0.55f, 0f, 0.02f));
        main.gravityModifier = 1.4f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 40f;
        shape.radius = 0.06f;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;   // droplets streak as they fly
        pr.velocityScale = 0.04f;
        pr.lengthScale = 1.2f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        return ps;
    }

    /// <summary>A flat puddle in the XY plane (normal +Z), about 1 m across: a lumpy blob and a few
    /// droplets around it. Dark in the middle, brighter at the edge (vertex colour).</summary>
    static Mesh SplatMesh(int seed)
    {
        var rnd = new System.Random(seed);
        float Rand() => (float)rnd.NextDouble();
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
        void Blob(Vector2 center, float radius, int segs, float lump)
        {
            int c0 = v.Count;
            v.Add(new Vector3(center.x, center.y, 0)); c.Add(new Color(0.6f, 0.6f, 0.6f));
            float p1 = Rand() * 6.3f, p2 = Rand() * 6.3f;
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                float rr = radius * (1f + lump * (0.5f * Mathf.Sin(a * 3f + p1) + 0.35f * Mathf.Sin(a * 5f + p2) + 0.3f * (Rand() - 0.5f)));
                v.Add(new Vector3(center.x + Mathf.Cos(a) * rr, center.y + Mathf.Sin(a) * rr, 0)); c.Add(Color.white);
                t.Add(c0); t.Add(c0 + 1 + i); t.Add(c0 + 1 + (i + 1) % segs);
            }
        }
        Blob(Vector2.zero, 0.32f, 28, 0.35f);
        int drops = 4 + rnd.Next(4);
        for (int k = 0; k < drops; k++)
        {
            float a = Rand() * Mathf.PI * 2f, d = 0.38f + Rand() * 0.14f;
            Blob(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d, 0.03f + Rand() * 0.05f, 10, 0.15f);
        }
        var m = new Mesh { name = "Splat " + seed };
        m.SetVertices(v);
        m.SetColors(c);
        var n = new List<Vector3>();
        for (int i = 0; i < v.Count; i++) n.Add(Vector3.forward);
        m.SetNormals(n);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return SaveMesh(m, "Splat " + seed);
    }

    // where the stains go on the ball: sides, back and underneath, never over the face or crown
    static readonly Vector3[] WoundDirs =
    {
        new Vector3(0.85f, 0.35f, 0.25f), new Vector3(-0.8f, 0.2f, 0.35f), new Vector3(0.35f, 0.5f, -0.78f),
        new Vector3(-0.45f, -0.35f, -0.8f), new Vector3(-0.95f, -0.3f, -0.05f), new Vector3(0.7f, -0.65f, 0.25f),
    };

    /// <summary>A blood-matted patch of fur with a drip running down from it, wrapped onto the ball
    /// partway out through the fur so it shows between the strands.</summary>
    static Mesh WoundMesh(int index)
    {
        var rnd = new System.Random(77 + index * 13);
        float Rand() => (float)rnd.NextDouble();
        Vector3 dir = WoundDirs[index % WoundDirs.Length].normalized;
        Vector3 down = Vector3.ProjectOnPlane(Vector3.down, dir);
        if (down.sqrMagnitude < 0.01f) down = Vector3.ProjectOnPlane(Vector3.forward, dir);
        down.Normalize();
        Vector3 side = Vector3.Cross(dir, down);
        float shell = R * 1.12f;
        Vector3 OnBall(float x, float y) => (dir * shell + side * x + down * y).normalized * shell;

        var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
        void Add(float x, float y, Color col) { var p = OnBall(x, y); v.Add(p); n.Add(p.normalized); c.Add(col); }
        // the patch: rings around a centre so it hugs the curve
        float size = 0.11f + Rand() * 0.05f, p1 = Rand() * 6.3f;
        const int segs = 20, rings = 3;
        Add(0, 0, new Color(0.6f, 0.6f, 0.6f));
        for (int ring = 1; ring <= rings; ring++)
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                float rr = size * ring / rings * (1f + 0.3f * Mathf.Sin(a * 3f + p1) + 0.15f * (Rand() - 0.5f));
                Add(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, Color.Lerp(new Color(0.6f, 0.6f, 0.6f), Color.white, ring / (float)rings));
            }
        for (int i = 0; i < segs; i++)
        {
            int j = (i + 1) % segs;
            t.Add(0); t.Add(1 + i); t.Add(1 + j);
            for (int ring = 1; ring < rings; ring++)
            {
                int a0 = 1 + (ring - 1) * segs, b0 = 1 + ring * segs;
                t.Add(a0 + i); t.Add(b0 + i); t.Add(b0 + j);
                t.Add(a0 + i); t.Add(b0 + j); t.Add(a0 + j);
            }
        }
        // the drip: a tapering strip running down from the patch, ending in a drop
        float dx = (Rand() - 0.5f) * size, len = 0.12f + Rand() * 0.1f, w = 0.022f;
        const int steps = 6;
        int s0 = v.Count;
        for (int k = 0; k <= steps; k++)
        {
            float f = k / (float)steps, y = size * 0.6f + f * len, hw = w * Mathf.Lerp(1f, 0.55f, f);
            Add(dx - hw, y, Color.white); Add(dx + hw, y, Color.white);
            if (k > 0)
            {
                int q = s0 + (k - 1) * 2;
                t.Add(q); t.Add(q + 2); t.Add(q + 3);
                t.Add(q); t.Add(q + 3); t.Add(q + 1);
            }
        }
        int d0 = v.Count;
        float dy = size * 0.6f + len + 0.015f;
        Add(dx, dy, Color.white);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Add(dx + Mathf.Cos(a) * 0.022f, dy + Mathf.Sin(a) * 0.026f, Color.white);
            t.Add(d0); t.Add(d0 + 1 + i); t.Add(d0 + 1 + (i + 1) % 8);
        }
        var m = new Mesh { name = "Wound " + index };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return SaveMesh(m, "Wound " + index);
    }

    // ------------------------------------------------------------------ the graveyard

    /// <summary>A row of gravestones behind the house, one per Fluffy, each counting its deaths
    /// (FluffBoard writes the text). Returns the texts.</summary>
    static TextMeshPro[] BuildGraveyard(Transform root, FluffMats m)
    {
        Shader toon = Shader.Find("FluffFight/Toon");
        var stone = Mat("Grave Stone", toon, new Color(0.55f, 0.56f, 0.6f));
        var dirt = Mat("Grave Dirt", toon, new Color(0.32f, 0.22f, 0.14f));
        var fence = Mat("Fence", toon, new Color(0.25f, 0.2f, 0.18f));
        var g = new GameObject("Graveyard").transform;
        g.SetParent(root, false);
        g.localPosition = HouseCenter + new Vector3(0, 0, 9.5f);      // north of the house, behind it
        var texts = new TextMeshPro[Names.Length];
        float spacing = 1.7f;
        for (int i = 0; i < Names.Length; i++)
        {
            float x = (i - (Names.Length - 1) / 2f) * spacing;
            var grave = new GameObject("Grave " + Names[i]).transform;
            grave.SetParent(g, false);
            grave.localPosition = new Vector3(x, 0, 0);
            grave.localRotation = Quaternion.Euler(0, 0, (i % 3 - 1) * 3f);   // a bit wonky
            Prim(PrimitiveType.Cube, "Stone", grave, new Vector3(0, 0.45f, 0.5f), new Vector3(0.8f, 0.9f, 0.16f), stone, true);
            var top = Prim(PrimitiveType.Cylinder, "Stone Top", grave, new Vector3(0, 0.9f, 0.5f), new Vector3(0.8f, 0.08f, 0.8f), stone, false);
            top.transform.localRotation = Quaternion.Euler(90, 0, 0);
            Prim(PrimitiveType.Cube, "Mound", grave, new Vector3(0, 0.06f, -0.25f), new Vector3(0.7f, 0.12f, 1.2f), dirt, false);
            var t = Text("Epitaph", grave, new Vector3(0, 0.55f, 0.41f), new Vector2(0.7f, 0.6f), 0.18f, m.font, "<b>" + Names[i].ToUpper() + "</b>\nR.I.P.");
            t.color = new Color(0.15f, 0.15f, 0.17f);
            texts[i] = t;
        }
        // a little fence and a sign
        float half = Names.Length * spacing / 2f + 0.6f;
        foreach (float sx in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Fence", g, new Vector3(sx * half, 0.4f, 0.2f), new Vector3(0.08f, 0.8f, 2.6f), fence, true);
        Prim(PrimitiveType.Cube, "Fence", g, new Vector3(0, 0.4f, 1.5f), new Vector3(half * 2, 0.8f, 0.08f), fence, true);
        Prim(PrimitiveType.Cube, "Fence Rail", g, new Vector3(0, 0.65f, -1.1f), new Vector3(half * 2, 0.08f, 0.06f), fence, false);
        var sign = Text("Sign", g, new Vector3(0, 1.6f, 1.45f), new Vector2(4f, 0.5f), 0.45f, m.popFont, "<b>FLUFFY GRAVEYARD</b>");
        sign.color = new Color(0.85f, 0.85f, 0.9f);
        return texts;
    }

    /// <summary>A torus in the XZ plane, radius 1, tube 0.18 (the ghost's halo).</summary>
    static Mesh TorusMesh()
    {
        const int seg = 32, side = 8;
        const float tube = 0.18f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            for (int j = 0; j <= side; j++)
            {
                float b = j * Mathf.PI * 2f / side;
                var dir = c * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                v.Add(c + dir * tube);
                n.Add(dir);
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < side; j++)
            {
                int a0 = i * (side + 1) + j, b0 = (i + 1) * (side + 1) + j;
                t.Add(a0); t.Add(a0 + 1); t.Add(b0);
                t.Add(b0); t.Add(a0 + 1); t.Add(b0 + 1);
            }
        var m = new Mesh { name = "Halo" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return SaveMesh(m, "Halo");
    }

    // ------------------------------------------------------------------ the Fluffy House

    static readonly Vector3 HouseCenter = new Vector3(-14f, 0f, 24f);

    /// <summary>A cosy gable-roofed house north-west of the ring, door facing the plaza, with a bed for
    /// each Fluffy. Returns the bed spots (where each Fluffy sits) and the player spawn by the door.</summary>
    static Transform[] BuildHouse(Transform root, FluffMats m, out Transform spawn)
    {
        Shader toon = Shader.Find("FluffFight/Toon");
        var wall = Mat("House Wall", toon, new Color(0.96f, 0.88f, 0.74f));
        var trim = Mat("House Trim", toon, new Color(0.55f, 0.3f, 0.2f));
        var roof = Mat("House Roof", toon, new Color(0.75f, 0.22f, 0.2f));
        var floor = Mat("House Floor", toon, new Color(0.62f, 0.44f, 0.28f));
        var rug = Mat("Rug", toon, new Color(0.45f, 0.62f, 0.9f));
        var cushion = Mat("Cushion", toon, new Color(0.95f, 0.55f, 0.7f));
        var cushionEdge = Mat("Cushion Edge", toon, new Color(0.8f, 0.4f, 0.55f));

        var h = new GameObject("Fluffy House").transform;
        h.SetParent(root, false);
        h.localPosition = HouseCenter;
        const float W = 12f, D = 10f, H = 3.6f, T = 0.25f;
        float hx = W / 2, hz = D / 2;

        Prim(PrimitiveType.Cube, "Floor", h, new Vector3(0, 0.05f, 0), new Vector3(W, 0.1f, D), floor, true);
        Prim(PrimitiveType.Cylinder, "Rug", h, new Vector3(0, 0.105f, -0.5f), new Vector3(5f, 0.005f, 3.6f), rug, false);

        // walls: north solid, east and west with a window, south with the door
        void Box(string n, float x0, float x1, float y0, float y1, float z0, float z1, Material mat) =>
            Prim(PrimitiveType.Cube, n, h, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2),
                 new Vector3(Mathf.Abs(x1 - x0), y1 - y0, Mathf.Abs(z1 - z0)), mat, true);
        Box("Wall N", -hx, hx, 0, H, hz - T, hz, wall);
        foreach (float sx in new[] { -1f, 1f })
        {
            float x0 = sx < 0 ? -hx : hx - T, x1 = x0 + T;
            Box("Wall Side", x0, x1, 0, H, -hz, -1.5f, wall);
            Box("Wall Side", x0, x1, 0, H, 1.5f, hz, wall);
            Box("Under Window", x0, x1, 0, 1.0f, -1.5f, 1.5f, wall);
            Box("Over Window", x0, x1, 2.4f, H, -1.5f, 1.5f, wall);
            Box("Sill", x0 - 0.05f, x1 + 0.05f, 0.95f, 1.05f, -1.6f, 1.6f, trim);
        }
        const float door = 1.3f;
        Box("Wall S", -hx, -door, 0, H, -hz, -hz + T, wall);
        Box("Wall S", door, hx, 0, H, -hz, -hz + T, wall);
        Box("Over Door", -door, door, 2.7f, H, -hz, -hz + T, wall);
        Box("Door Frame", -door - 0.1f, -door, 0, 2.75f, -hz - 0.05f, -hz + T + 0.05f, trim);
        Box("Door Frame", door, door + 0.1f, 0, 2.75f, -hz - 0.05f, -hz + T + 0.05f, trim);
        Box("Door Frame", -door - 0.1f, door + 0.1f, 2.7f, 2.8f, -hz - 0.05f, -hz + T + 0.05f, trim);

        // gable roof: two slabs meeting at a ridge along X, and triangle ends
        const float rise = 2.4f, over = 0.5f;
        float slope = Mathf.Atan2(rise, hz) * Mathf.Rad2Deg;
        float len = Mathf.Sqrt(rise * rise + hz * hz) + over;
        foreach (float sz in new[] { -1f, 1f })
        {
            var slab = Prim(PrimitiveType.Cube, "Roof", h, new Vector3(0, H + rise / 2 + 0.05f, sz * (hz / 2 + over / 4)),
                            new Vector3(W + 2 * over, 0.2f, len), roof, true);
            slab.transform.localRotation = Quaternion.Euler(sz * slope, 0, 0);   // +X tilts +Z down: each slab falls away from the ridge
        }
        var gable = SaveMesh(PrismMesh(), "Gable");
        foreach (float sx in new[] { -1f, 1f })
        {
            var g = MeshObj("Gable", h, gable, wall);
            g.transform.localPosition = new Vector3(sx * (hx - T / 2), H, 0);
            g.transform.localScale = new Vector3(T, rise, hz);
        }
        Prim(PrimitiveType.Cube, "Ridge", h, new Vector3(0, H + rise + 0.05f, 0), new Vector3(W + 2 * over, 0.18f, 0.3f), trim, false);
        Prim(PrimitiveType.Cube, "Chimney", h, new Vector3(3.5f, H + rise, 2.2f), new Vector3(0.8f, 2.4f, 0.8f), trim, true);

        // sign over the door, outside
        var sign = Text("Sign", h, new Vector3(0, H - 0.35f, -hz - 0.03f), new Vector2(4.5f, 0.6f), 0.8f, m.popFont, "<b>FLUFFY HOUSE</b>");
        sign.color = new Color(1f, 0.85f, 0.2f);
        var inside = Text("Home Sweet Home", h, new Vector3(0, 2.6f, hz - T - 0.02f), new Vector2(4f, 0.6f), 0.5f, m.font,
                          "<b>Home Sweet Home</b>\n<size=70%>grab a Fluffy and go play</size>");
        inside.transform.localRotation = Quaternion.Euler(0, 180, 0);
        inside.color = new Color(0.45f, 0.25f, 0.2f);

        // a bed for each Fluffy: four along the back wall, one on each side
        var spots = new List<(Vector3 pos, float rotY)>
        {
            (new Vector3(-4.4f, 0, 3.6f), 180), (new Vector3(-1.5f, 0, 3.6f), 180), (new Vector3(1.5f, 0, 3.6f), 180), (new Vector3(4.4f, 0, 3.6f), 180),
            (new Vector3(-4.6f, 0, -2.4f), 90), (new Vector3(4.6f, 0, -2.4f), -90),
        };
        var beds = new Transform[Names.Length];
        for (int i = 0; i < beds.Length; i++)
        {
            var (pos, rotY) = spots[i % spots.Count];
            var b = new GameObject("Bed " + Names[i]).transform;
            b.SetParent(h, false);
            b.localPosition = pos;
            b.localRotation = Quaternion.Euler(0, rotY, 0);       // faces into the room
            var c = Prim(PrimitiveType.Cylinder, "Cushion", b, new Vector3(0, 0.22f, 0), new Vector3(1.4f, 0.12f, 1.4f), cushion, false);
            c.AddComponent<BoxCollider>().size = new Vector3(0.8f, 2f, 0.8f);
            Prim(PrimitiveType.Cylinder, "Cushion Edge", b, new Vector3(0, 0.16f, 0), new Vector3(1.6f, 0.08f, 1.6f), cushionEdge, false);
            // name plate on the front edge of the bed, tilted back so you can read it from above
            var plate = Text("Name Plate", b, new Vector3(0, 0.3f, 0.9f), new Vector2(1.2f, 0.2f), 0.25f, m.font, "<b>" + Names[i] + "</b>");
            plate.color = new Color(0.4f, 0.2f, 0.25f);
            plate.transform.localRotation = Quaternion.Euler(30, 180, 0);
            var spot = new GameObject("Spot").transform;          // where the Fluffy sits: on the cushion, facing the room
            spot.SetParent(b, false);
            spot.localPosition = new Vector3(0, 0.34f + R + 0.06f, 0);
            beds[i] = spot;
        }

        spawn = new GameObject("Spawn").transform;
        spawn.SetParent(h, false);
        spawn.localPosition = new Vector3(0, 0.12f, -hz + 1.4f);   // just inside the door, looking at the Fluffys
        return beds;
    }

    /// <summary>A triangular prism: base from z=-1 to 1 at y=0, apex at y=1, x from -0.5 to 0.5. Both faces.</summary>
    static Mesh PrismMesh()
    {
        var a = new Vector3(0, 0, -1); var b = new Vector3(0, 0, 1); var c = new Vector3(0, 1, 0);
        var v = new List<Vector3>();
        var t = new List<int>();
        void Tri(Vector3 p, Vector3 q, Vector3 r)
        {
            int i = v.Count;
            v.Add(p); v.Add(q); v.Add(r);
            t.AddRange(new[] { i, i + 1, i + 2, i + 2, i + 1, i });   // both windings, so it shows from either side
        }
        var L = new Vector3(-0.5f, 0, 0); var Rr = new Vector3(0.5f, 0, 0);
        Tri(a + L, c + L, b + L);
        Tri(a + Rr, b + Rr, c + Rr);
        Tri(a + L, a + Rr, c + Rr); Tri(a + L, c + Rr, c + L);
        Tri(b + L, c + L, c + Rr); Tri(b + L, c + Rr, b + Rr);
        var m = new Mesh { name = "Gable" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
#endif
