#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

/// <summary>
/// Rattlebone Manor's games and secret-room puzzles.
///
/// Games (in their rooms, along one side wall: the side away from any secret door): bowling, basketball, a penalty
/// kick, mini golf (FirBallGame, real physics with object sync), whack-a-gnome/ghost/alien (FirWhack), copy the tune
/// (FirSimon), the shell game (FirShells) and the floor is lava (FirLava).
///
/// Puzzles: every secret door but the Bone Vault's opens from a puzzle in the room next door, on a table in the front
/// corner by the secret door, with its clue on the wall above (FirPuzzleLock, or FirCodeLock for the coloured digits).
/// Nine kinds, taken in turn; each room's answer is its own (seeded from the room).
/// </summary>
public static partial class FirCheckBuilder
{
    // the rooms with a game chosen by hand (the five synced physics games, and a few that suit one exactly)
    static readonly Dictionary<string, string> MGames = new Dictionary<string, string>
    {
        { "THE BOWLING ALLEY", "bowling:skittles:synced" }, { "THE BASKETBALL COURT", "toss:basketballs:synced" }, { "THE OLD GYM", "toss:basketballs:synced" },
        { "THE FOOTBALL CHANGING ROOM", "football::synced" }, { "THE GOLF COURSE", "golf::synced" },
        { "THE GARDEN GNOME COLLECTION", "whack:gnomes" }, { "THE PAC-MAN ROOM", "whack:ghosts" }, { "THE SPACE INVADERS ROOM", "gallery:aliens" },
        { "THE MUSIC ROOM", "simon:pads" }, { "THE PIANO ROOM", "simon:keys" }, { "THE DISCO", "simon:lights" },
        { "THE MAGIC CLUB", "shells:top hats" }, { "THE ROBLOX ROOM", "lava:LAVA" }, { "THE LAUNDRY", "whack:socks" },
        { "THE ODD SOCK SANCTUARY", "pairs:socks" }, { "THE TEA ROOM", "shells:teacups" }, { "THE WILD WEST SALOON", "reaction:QUICK DRAW" },
        { "THE TETRIS ROOM", "stack:blocks" }, { "THE BRICK BUILDER ROOM", "stack:bricks" }, { "THE TUMBLING TOWER ROOM", "stack:planks" },
        { "THE SOUP KITCHEN", "lava:SOUP" }, { "THE MUD BATH", "lava:MUD" }, { "THE SHARK BEACH ROOM", "lava:SHARKS" },
    };

    // every other room: a game chosen by what the room is about (its title and style), keeping the kinds about even
    static readonly string[][] MGameRules =
    {
        new[] { "SOCK|LAUNDRY|LINEN|SEW|KNIT|WARDROBE|DRESS|COSTUME|HAT|WIG", "pairs:socks", "whack:socks", "toss:socks" },
        new[] { "TEA|CAFE|COFFEE|DINER|DINING|SOUP|BAKERY|KITCHEN|PANTRY|PIZZA|SANDWICH|TACO|FONDUE|SWEET|CANDY|DONUT|ICE CREAM|CHEESE|BREAD|CRUMB|SPAGHETTI|NOODLE|BARBECUE|SAUCE|BURGER|SNACK|CHOCOLATE|BISCUIT|JUNK", "stack:plates", "shells:teacups", "toss:teabags", "lava:CUSTARD" },
        new[] { "MUSIC|PIANO|ORCHESTRA|BAND|CHOIR|OPERA|KARAOKE|BEATBOX|LULLABY|BELL|TUBA|BAGPIPE|DISCO|DJ|RECORD|ECHO|CHIME|TRIANGLE|AMPLIFIER|BUSK|SONG|ROCK", "simon:notes", "simon:drums", "simon:bells" },
        new[] { "GHOST|HAUNTED|SPOOK|POLTERGEIST|CRYPT|VAMPIRE|DUNGEON|MONSTER|BLACK HOLE|NIGHT", "gallery:ghosts", "whack:ghosts", "whack:bats" },
        new[] { "SPACE|ALIEN|ROCKET|MOON|STAR|PLANET|SATELLITE|ROVER|ASTRONAUT|ZERO GRAVITY|GALAXY|STARSHIP|OBSERVATORY|TELESCOPE|PLUTO|MARS", "gallery:aliens", "whack:aliens", "reaction:LAUNCH CONTROL" },
        new[] { "OCEAN|SEA|FISH|POOL|BATH|WATER|LAKE|SWIM|REEF|WHALE|MERMAID|SHIP|SUBMARINE|PIRATE|LIGHTHOUSE|AQUARIUM|PEARL|SHELL|BEACH|DRAIN|PLUGHOLE|WELL|DUCK|PENGUIN|FROG|POND|HOT TUB|FLOAT|SAUNA|STEAM", "lava:SHARKS", "toss:fish", "whack:fish", "gallery:ducks" },
        new[] { "GARDEN|GNOME|FARM|HORSE|STABLE|HAY|BEE|BUTTERFLY|GREENHOUSE|CONSERVATORY|SAFARI|MONKEY|ELEPHANT|REPTILE|TORTOISE|OWL|PARROT|BIRD|ANIMAL|ZOO|DOG|CAT|MOLE|GOPHER|RABBIT", "whack:moles", "toss:apples", "gallery:ducks" },
        new[] { "LIBRARY|BOOK|READ|STUDY|OFFICE|PATENT|PUZZLE|CROSSWORD|MEMORY|ANSWER|STAMP|LETTER|MAIL|FORM|ARCHIVE|DETECTIVE|MIND|QUIZ|SCHOOL|ACADEMY|ACCOUNTS|TAX", "pairs:cards", "pairs:stamps", "reaction:BEAT THE BELL" },
        new[] { "TOY|BRICK|BLOCK|BOX|CRATE|TRUNK|STORAGE|MINE|PYRAMID|TOWER|BOTTLE|BUNKER|WAREHOUSE|SHED|WORKSHOP|GARAGE|VAULT|CUPBOARD|CLOSET|ATTIC|CELLAR|HOLD", "stack:boxes", "stack:crates", "shells:boxes" },
        new[] { "WEST|SALOON|SHERIFF|CLOCK|TIME|RACE|TRACK|SPEED|SPRINT|HEDGEHOG|KART|ROBOT|MACHINE|ARCADE|LAB|SCIENCE|ELECTRIC|SERVER|IT DEPARTMENT|PHONE|DROID|FLUX|SWITCH", "reaction:QUICK DRAW", "gallery:cans", "whack:robots" },
        new[] { "GYM|SPORT|BALL|TENNIS|CRICKET|BOXING|FOOTBALL|GOLF|BASKET|PING|TABLE TENNIS|GYMNAST|SKI|BOWL|SKITTLE|OLYMPIC|CHAMPION|TROPHY", "toss:basketballs", "bowling:skittles", "golf:" },
        new[] { "VOLCANO|FIRE|HEAT|FURNACE|BOILER|LAVA|HOT|SPICY|DRAGON|NETHER|CHILLI|SUN", "lava:LAVA", "toss:snowballs" },
        new[] { "SNOW|ICE|COLD|IGLOO|NORTH POLE|ALPS|FROZEN|HAIL|FROST|WINTER", "toss:snowballs", "lava:ICE WATER" },
        new[] { "MAGIC|CARD|SHELL|TRICK|WIZARD|MYSTERY|SECRET|HIDDEN", "shells:cups", "pairs:cards" },
    };
    static readonly string[] MGameKinds = { "whack", "gallery", "toss", "simon", "shells", "lava", "pairs", "stack", "reaction", "bowling", "golf" };
    static readonly Dictionary<string, int> mGameUse = new Dictionary<string, int>();

    /// <summary>The game for a room (or null): its own if it has one, else the least-used kind among those that suit it.</summary>
    static string GameFor(MRoom r)
    {
        string g;
        if (MGames.TryGetValue(r.title, out g)) { Use(g); return g; }
        var text = " " + r.title + " " + r.sub.ToUpperInvariant() + " " + r.style.ToUpperInvariant() + " ";
        var options = new List<string>();
        foreach (var rule in MGameRules)
            if (rule[0].Split('|').Any(w => text.Contains(w))) options.AddRange(rule.Skip(1));
        if (options.Count == 0) options = MGameKinds.Select(k => DefaultTheme(k)).ToList();
        // the least-used kind among the room's options (ties go to the earlier, better-matching one)
        g = options.OrderBy(o => mGameUse.ContainsKey(o.Split(':')[0]) ? mGameUse[o.Split(':')[0]] : 0).ThenBy(o => options.IndexOf(o)).First();
        // ...but not if the room's options are all far more used than the rarest kind: then the rarest kind, themed simply
        int lo = MGameKinds.Min(k => mGameUse.ContainsKey(k) ? mGameUse[k] : 0);
        if ((mGameUse.ContainsKey(g.Split(':')[0]) ? mGameUse[g.Split(':')[0]] : 0) > lo + 12)
            g = DefaultTheme(MGameKinds.First(k => (mGameUse.ContainsKey(k) ? mGameUse[k] : 0) == lo));
        Use(g);
        return g;
    }

    static void Use(string g) { var k = g.Split(':')[0]; mGameUse[k] = (mGameUse.ContainsKey(k) ? mGameUse[k] : 0) + 1; }

    static string DefaultTheme(string kind)
    {
        switch (kind)
        {
            case "whack": return "whack:moles";
            case "gallery": return "gallery:cans";
            case "toss": return "toss:balls";
            case "simon": return "simon:pads";
            case "shells": return "shells:cups";
            case "lava": return "lava:LAVA";
            case "pairs": return "pairs:tiles";
            case "stack": return "stack:boxes";
            case "reaction": return "reaction:BEAT THE BELL";
            case "bowling": return "bowling:skittles";
            default: return "golf:";
        }
    }

    static readonly string[] PuzzleKinds = { "candles", "books", "busts", "levers", "clock", "chimes", "switches", "skull", "digits" };
    static readonly string[] ColourNames = { "red", "blue", "green", "gold", "purple", "pink" };
    static readonly string[] ColourHex = { "#ff5050", "#5090ff", "#60e060", "#ffd040", "#c070ff", "#ff80c0" };
    static readonly string[] ColourMats = { "GlowRed", "GiftBlue", "GlowGreen", "GlowGold", "GemPurple", "GemPink" };
    static int mPuzzleCount;
    static readonly List<string> mGamesBuilt = new List<string>();

    static AudioClip Sfx(string n) { return Clip("Mansion/sfx_" + n); }

    /// <summary>A sign board on a wall (facing `normal`), with a TextMeshPro on it.</summary>
    static TextMeshPro Board(Transform parent, string name, Vector3 at, Vector3 normal, Vector2 size, float lineH, string text)
    {
        var g = Group(parent, name, at);
        g.localRotation = Face(normal);
        Box(g, "Board", V(0, 0, 0.02f), V(size.x + 0.1f, size.y + 0.1f, 0.03f), M("Board"), false);
        var t = Text("Text", g, V(0, 0, -0.01f), Quaternion.identity, size, lineH, text);
        t.color = Color.white;
        return t;
    }

    // =================================================================== games

    /// <summary>The game for a room, along its side `g` (local +x = 1): a strip about 1.9 m wide, the room's full depth.</summary>
    static void BuildGame(Transform f, MRoom r, string game, int g, float hw, float hd)
    {
        var gr = Group(f, "Game", Vector3.zero);
        mCulled.Add(gr);
        // the balls and pins (object sync) stay awake: switching synced objects off locally can lose their sync
        gPhys = Group(f, "Game physics", Vector3.zero);
        float sx = g * (hw - 1.1f);              // the strip's middle
        float z0 = -hd + 0.8f, z1 = hd - 0.3f;
        var wallN = V(-g, 0, 0);                 // the side wall faces into the room
        var bits = game.Split(':');
        string kind = bits[0], theme = bits.Length > 1 ? bits[1] : "";
        bool synced = bits.Length > 2 && bits[2] == "synced";
        if (!synced) gPhys = gr;                 // local physics: each player's own, and asleep with the room
        TextMeshPro board = Board(gr, "Scoreboard", V(g * (hw - 0.12f), 2.7f, z0 + 1.3f), wallN, V2(1.8f, 0.8f), 0.18f, "");
        var src = Src(gr, V(sx, 1.2f, 0), null, false, 1f, 1f, 14f, false);
        mGamesBuilt.Add(r.title + ": " + game);
        mGameSynced = synced;
        if (kind == "bowling") Bowling(gr, r, sx, z0, z1, g, hw, board, src);
        else if (kind == "toss" && theme == "basketballs") GoalGame(gr, r, "basketball", sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "football" || kind == "golf") GoalGame(gr, r, kind, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "toss") Toss(gr, r, theme, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "whack") Whack(gr, r, theme, sx, hd, g, hw, board, src);
        else if (kind == "gallery") Gallery(gr, r, theme, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "simon") Simon(gr, r, theme, sx, hd, g, hw, board, src);
        else if (kind == "shells") Shells(gr, r, theme, sx, hd, g, hw, board, src);
        else if (kind == "lava") Lava(gr, r, theme, sx, z0, z1, g, hw, board, src);
        else if (kind == "pairs") Pairs(gr, r, theme, sx, hd, g, hw, board, src);
        else if (kind == "stack") Stack(gr, r, theme, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "reaction") Reaction(gr, r, theme, sx, hd, g, hw, board, src);
        gPhys = null;
        mGameSynced = false;
    }

    static Transform gPhys;
    static bool mGameSynced;

    static Transform PhysicsBody(Transform parent, string name, Vector3 at, float mass, bool pickup, string interact, Collider[] cols = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(gPhys != null ? gPhys : parent, false);
        go.transform.localPosition = at;
        var rb = go.AddComponent<Rigidbody>(); rb.mass = mass; rb.useGravity = true; rb.isKinematic = false; rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        if (pickup)
        {
            var pk = go.AddComponent<VRCPickup>(); pk.InteractionText = interact; pk.proximity = 2f; pk.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.Yes;
        }
        if (mGameSynced) go.AddComponent<VRCObjectSync>();   // the five shared games; the rest are each player's own
        return go.transform;
    }

    static FirHuntButton GameButton(Transform parent, string name, Vector3 at, Vector3 normal, string face, int action, int value, UdonSharp.UdonSharpBehaviour target, string mat = "ButtonGold")
    {
        var b = HB(parent, name, at, normal, V(0.6f, 0.22f, 0.08f), M(mat), action, value, name, "<b>" + face + "</b>", 0.1f, true);
        b.hunt = UB(target);
        return b;
    }

    static void Bowling(Transform gr, MRoom r, float sx, float z0, float z1, int g, float hw, TextMeshPro board, AudioSource src)
    {
        // the lane, its gutters (low rails with colliders) and a backstop
        Box(gr, "Lane", V(sx, 0.01f, (z0 + z1) / 2f), V(1.2f, 0.02f, z1 - z0), M("Stage"), false);
        foreach (float s in new[] { -1f, 1f }) Box(gr, "Gutter rail", V(sx + s * 0.72f, 0.09f, (z0 + z1) / 2f), V(0.1f, 0.18f, z1 - z0), M("TrimDark"));
        Box(gr, "Backstop", V(sx, 0.4f, z1 + 0.05f), V(1.5f, 0.8f, 0.1f), M("Black"));
        Box(gr, "Foul line", V(sx, 0.022f, z0 + 1.6f), V(1.2f, 0.005f, 0.05f), M("GlowRed"), false);
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 0; game.title = "BOWLING"; game.board = board; game.sfx = src; game.scoreClip = Sfx("pins"); game.resetClip = Clip("whoosh");
        // ten pins in a triangle at the far end
        var pins = new List<Transform>();
        float pz = z1 - 1.2f;
        for (int row = 0; row < 4; row++)
            for (int k = 0; k <= row; k++)
            {
                var p = PhysicsBody(gr, "Pin", V(sx + (k - row / 2f) * 0.26f, 0.02f, pz + row * 0.23f), 1.5f, false, null);
                var cc = p.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.06f; cc.height = 0.38f; cc.center = V(0, 0.19f, 0);
                Prim(PrimitiveType.Capsule, "Pin body", p, V(0, 0.19f, 0), V(0.12f, 0.19f, 0.12f), M("LabWhite"));
                Prim(PrimitiveType.Cylinder, "Pin stripe", p, V(0, 0.28f, 0), V(0.105f, 0.015f, 0.105f), M("GlowRed"));
                pins.Add(p);
            }
        game.pins = pins.ToArray(); game.pinSync = pins.Select(p => p.GetComponent<VRCObjectSync>()).ToArray(); game.pinBodies = pins.Select(p => p.GetComponent<Rigidbody>()).ToArray();
        // two balls on a rack at the near end
        var balls = new List<Transform>();
        Box(gr, "Ball rack", V(sx, 0.35f, z0 + 0.35f), V(0.9f, 0.7f, 0.4f), M("TrimDark"));
        for (int k = 0; k < 2; k++)
        {
            var b = PhysicsBody(gr, "Bowling ball", V(sx + (k - 0.5f) * 0.36f, 0.85f, z0 + 0.35f), 6f, true, "Pick up the bowling ball");
            b.gameObject.AddComponent<SphereCollider>().radius = 0.11f;
            Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.22f, M(k == 0 ? "Black" : "GemPurple"));
            balls.Add(b);
        }
        game.balls = balls.ToArray(); game.ballSync = balls.Select(b => b.GetComponent<VRCObjectSync>()).ToArray(); game.ballBodies = balls.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        GameButton(gr, "RESET PINS", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "RESET PINS", 90, 0, game);
    }

    static void GoalGame(Transform gr, MRoom r, string kind, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 1; game.board = board; game.sfx = src; game.scoreClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        var goal = Group(gr, "Goal", Vector3.zero);
        var balls = new List<Transform>();
        if (kind == "basketball")
        {
            game.title = "BASKETS";
            Box(gr, "Backboard", V(sx, 2.75f, hd - 0.2f), V(1.2f, 0.8f, 0.05f), M("LabWhite"));
            Box(gr, "Backboard square", V(sx, 2.6f, hd - 0.23f), V(0.45f, 0.35f, 0.01f), M("GlowRed"), false);
            Box(gr, "Hoop arm", V(sx, 2.42f, hd - 0.3f), V(0.06f, 0.04f, 0.2f), M("GlowOrange"), false);
            var rim = V(sx, 2.4f, hd - 0.58f);
            for (int k = 0; k < 10; k++)
            {
                float a = k * Mathf.PI * 2f / 10f;
                Box(gr, "Rim", rim + V(Mathf.Cos(a) * 0.24f, 0, Mathf.Sin(a) * 0.24f), V(0.05f, 0.03f, 0.05f), M("GlowOrange"));
            }
            DPrim(PrimitiveType.Cylinder, "Net", gr, rim + V(0, -0.17f, 0), V(0.4f, 0.15f, 0.4f), M("GemWhite"));
            goal.localPosition = rim + V(0, -0.15f, 0); game.goalSize = V(0.34f, 0.24f, 0.34f);
            Box(gr, "Ball rack", V(sx, 0.3f, z0 + 0.4f), V(0.8f, 0.6f, 0.45f), M("TrimDark"));
            for (int k = 0; k < 2; k++)
            {
                var b = PhysicsBody(gr, "Basketball", V(sx + (k - 0.5f) * 0.35f, 0.78f, z0 + 0.4f), 0.6f, true, "Pick up the basketball");
                b.gameObject.AddComponent<SphereCollider>().radius = 0.12f;
                Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.24f, M("GlowOrange"));
                balls.Add(b);
            }
            Box(gr, "Free throw line", V(sx, 0.012f, hd - 3.5f), V(1.6f, 0.005f, 0.05f), M("LabWhite"), false);
        }
        else if (kind == "football")
        {
            game.title = "GOALS";
            float gz = hd - 0.45f;
            foreach (float s in new[] { -1f, 1f }) Box(gr, "Goal post", V(sx + s * 0.8f, 0.6f, gz), V(0.08f, 1.2f, 0.08f), M("LabWhite"));
            Box(gr, "Crossbar", V(sx, 1.2f, gz), V(1.68f, 0.08f, 0.08f), M("LabWhite"));
            Box(gr, "Net back", V(sx, 0.6f, gz + 0.35f), V(1.6f, 1.2f, 0.02f), M("GemWhite"));
            Box(gr, "Pitch", V(sx, 0.008f, 0), V(1.8f, 0.01f, z1 - z0), M("GrassBlock"), false);
            goal.localPosition = V(sx, 0.55f, gz + 0.15f); game.goalSize = V(1.5f, 1.05f, 0.35f);
            var b = PhysicsBody(gr, "Football", V(sx, 0.15f, 0), 0.45f, true, "Pick up the football (throw or drop-kick it)");
            b.gameObject.AddComponent<SphereCollider>().radius = 0.11f;
            Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.22f, M("LabWhite"));
            Prim(PrimitiveType.Sphere, "Patch", b, V(0, 0, -0.1f), V(0.08f, 0.08f, 0.03f), M("Black"));
            balls.Add(b);
            Box(gr, "Penalty spot", V(sx, 0.012f, 0), V(0.15f, 0.005f, 0.15f), M("LabWhite"), false);
        }
        else   // golf
        {
            game.title = "HOLES SUNK"; game.respawnOnScore = true;
            Box(gr, "Green", V(sx, 0.008f, (z0 + z1) / 2f), V(1.8f, 0.012f, z1 - z0), M("GrassBlock"), false);
            foreach (float s in new[] { -1f, 1f }) Box(gr, "Green edge", V(sx + s * 0.92f, 0.06f, (z0 + z1) / 2f), V(0.06f, 0.12f, z1 - z0), M("DeskWood"));
            Box(gr, "Green end", V(sx, 0.06f, z1), V(1.9f, 0.12f, 0.06f), M("DeskWood"));
            Box(gr, "Bump", V(sx - 0.3f, 0.05f, 0.5f), V(0.5f, 0.1f, 0.3f), M("DeskWood"));
            var hole = V(sx + 0.3f, 0, z1 - 1.0f);
            DPrim(PrimitiveType.Cylinder, "Hole", gr, hole + V(0, 0.016f, 0), V(0.14f, 0.002f, 0.14f), M("Black"));
            DPrim(PrimitiveType.Cylinder, "Flag pole", gr, hole + V(0, 0.6f, 0), V(0.02f, 0.6f, 0.02f), M("LabWhite"));
            Box(gr, "Flag", hole + V(0.12f, 1.1f, 0), V(0.24f, 0.16f, 0.01f), M("GlowRed"), false);
            goal.localPosition = hole + V(0, 0.05f, 0); game.goalSize = V(0.16f, 0.12f, 0.16f);
            var b = PhysicsBody(gr, "Golf ball", V(sx, 0.06f, z0 + 0.6f), 0.15f, true, "Pick up the golf ball");
            b.gameObject.AddComponent<SphereCollider>().radius = 0.045f;
            Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.09f, M("LabWhite"));
            balls.Add(b);
            var club = PhysicsBody(gr, "Putter", V(sx - 0.6f, 0.5f, z0 + 0.3f), 0.5f, true, "Pick up the putter");
            var bc = club.gameObject.AddComponent<BoxCollider>(); bc.size = V(0.05f, 0.9f, 0.05f); bc.center = V(0, 0, 0);
            var hc = club.gameObject.AddComponent<BoxCollider>(); hc.size = V(0.08f, 0.06f, 0.22f); hc.center = V(0, -0.45f, 0.05f);
            Prim(PrimitiveType.Cylinder, "Shaft", club, Vector3.zero, V(0.03f, 0.45f, 0.03f), M("Metal"));
            Prim(PrimitiveType.Cube, "Head", club, V(0, -0.45f, 0.05f), V(0.07f, 0.05f, 0.2f), M("Black"));
            Box(gr, "Tee mat", V(sx, 0.014f, z0 + 0.6f), V(0.5f, 0.005f, 0.5f), M("TrimDark"), false);
        }
        game.goal = goal;
        game.balls = balls.ToArray(); game.ballSync = balls.Select(b => b.GetComponent<VRCObjectSync>()).ToArray(); game.ballBodies = balls.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        game.pins = new Transform[0]; game.pinSync = new VRCObjectSync[0]; game.pinBodies = new Rigidbody[0];
        GameButton(gr, "RETURN THE BALL", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "RETURN BALL", 90, 0, game);
    }

    // whack-a-mole themes: what pops up, its colour, and what it wears
    static readonly Dictionary<string, string[]> WhackThemes = new Dictionary<string, string[]>
    {
        { "gnomes", new[] { "GNOME", "BoneWhite", "HeroRed" } }, { "ghosts", new[] { "GHOST", "BoneWhite", "GlowGhost" } }, { "aliens", new[] { "ALIEN", "AlienGlow", "GlowGreen" } },
        { "socks", new[] { "SOCK", "GemPink", "GiftBlue" } }, { "moles", new[] { "MOLE", "DoxieBrown", "BoneWhite" } }, { "fish", new[] { "FISH", "PoolBlue", "GlowOrange" } },
        { "bats", new[] { "BAT", "Black", "GlowRed" } }, { "robots", new[] { "ROBOT", "Metal", "GlowGreen" } },
    };

    static void Whack(Transform gr, MRoom r, string what, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var at = V(sx, 0, hd - 2.4f);
        var game = Add<FirWhack>(gr.gameObject);
        string[] th; if (!WhackThemes.TryGetValue(what, out th)) th = WhackThemes["moles"];
        game.title = "WHACK-A-" + th[0];
        game.board = board; game.sfx = src; game.hitClip = Sfx("pop"); game.popClip = Sfx("note0"); game.endClip = Clip("ending");
        // a cabinet: a table top with six holes, the moles hidden just under it
        Box(gr, "Cabinet", at + V(0, 0.45f, 0), V(1.5f, 0.9f, 1.4f), M("HeroRed"));
        Box(gr, "Cabinet top", at + V(0, 0.91f, 0), V(1.6f, 0.03f, 1.5f), M("TrimDark"), false);
        var moles = new List<Transform>();
        for (int k = 0; k < 6; k++)
        {
            var p = at + V(-0.45f + (k % 3) * 0.45f, 0.72f, -0.35f + (k / 3) * 0.7f);
            DPrim(PrimitiveType.Cylinder, "Hole", gr, at + V(-0.45f + (k % 3) * 0.45f, 0.93f, -0.35f + (k / 3) * 0.7f), V(0.3f, 0.005f, 0.3f), M("Black"));
            var b = HB(gr, "Mole " + k, p, Vector3.back, V(0.26f, 0.3f, 0.26f), null, 71, k, "Whack it!", null);
            b.hunt = UB(game);
            var front = b.transform.Find("Front");
            Prim(PrimitiveType.Sphere, "Head", front, V(0, 0.02f, 0), V(0.24f, 0.26f, 0.24f), M(th[1]));
            if (what == "gnomes") Prim(PrimitiveType.Capsule, "Hat", front, V(0, 0.2f, 0), V(0.18f, 0.12f, 0.18f), M(th[2]));
            else if (what == "ghosts") Prim(PrimitiveType.Sphere, "Sheet", front, V(0, -0.05f, 0), V(0.28f, 0.3f, 0.28f), M(th[2]));
            else if (what == "aliens" || what == "robots") foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Cylinder, "Antenna", front, V(s * 0.06f, 0.18f, 0), V(0.02f, 0.06f, 0.02f), M(th[2]));
            else if (what == "bats") foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Cube, "Wing", front, V(s * 0.17f, 0.04f, 0), V(0.14f, 0.08f, 0.02f), M(th[1]));
            else Prim(PrimitiveType.Cylinder, "Band", front, V(0, 0.1f, 0), V(0.25f, 0.03f, 0.25f), M(th[2]));
            foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", front, V(s * 0.05f, 0.05f, -0.11f), V(0.05f, 0.05f, 0.02f), M("Black"));
            moles.Add(b.transform);
        }
        game.moles = moles.ToArray(); game.rise = 0.33f;
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 70, 0, game);
    }

    static void Simon(Transform gr, MRoom r, string theme, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirSimon>(gr.gameObject);
        game.title = "COPY THE TUNE" + (theme == "" || theme == "pads" ? "" : " (ON THE " + theme.ToUpperInvariant() + ")"); game.board = board; game.sfx = src; game.wrongClip = Clip("wrong");
        Box(gr, "Stand", at + V(0, 0.4f, 0), V(1.4f, 0.8f, 1.4f), M("Black"));
        var pads = new List<Transform>(); var notes = new List<AudioClip>();
        for (int k = 0; k < 4; k++)
        {
            var p = at + V((k % 2 == 0 ? -0.33f : 0.33f), 0.85f, (k < 2 ? -0.33f : 0.33f));
            var b = HB(gr, "Pad " + ColourNames[k], p, Vector3.down, V(0.55f, 0.55f, 0.08f), M(ColourMats[k]), 72, k, "Play the " + ColourNames[k] + " note", null);
            b.hunt = UB(game);
            pads.Add(b.transform); notes.Add(Sfx("note" + k));
        }
        game.pads = pads.ToArray(); game.notes = notes.ToArray();
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 73, 0, game);
    }

    static void Shells(Transform gr, MRoom r, string theme, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirShells>(gr.gameObject);
        string cupMat = theme == "teacups" ? "Porcelain" : theme == "top hats" ? "Black" : theme == "boxes" ? "Cardboard" : "GiftGold";
        game.title = "FIND THE BALL" + (theme == "" || theme == "cups" ? "" : " UNDER THE " + theme.ToUpperInvariant()); game.board = board; game.sfx = src; game.winClip = Sfx("ding"); game.loseClip = Clip("wrong"); game.shuffleClip = Clip("whoosh");
        Box(gr, "Table", at + V(0, 0.45f, 0), V(0.8f, 0.9f, 1.6f), M("CaneRed"));
        var table = Group(gr, "Cups", at + V(0, 0.92f, 0));
        table.localRotation = Quaternion.Euler(0, g > 0 ? -90f : 90f, 0);     // the row of cups runs along the table
        var cups = new List<Transform>();
        for (int k = 0; k < 3; k++)
        {
            var b = HB(table, "Cup " + (k + 1), V((k - 1) * 0.45f, 0.14f, 0), Vector3.back, V(0.24f, 0.28f, 0.24f), null, 74, k, "Is the ball under this cup?", null);
            b.hunt = UB(game);
            var front = b.transform.Find("Front");
            if (theme == "boxes") Prim(PrimitiveType.Cube, "Cup", front, V(0, 0.02f, 0), V(0.22f, 0.24f, 0.22f), M(cupMat));
            else
            {
                Prim(PrimitiveType.Cylinder, "Cup", front, Vector3.zero, V(0.22f, 0.14f, 0.22f), M(cupMat));
                Prim(theme == "top hats" ? PrimitiveType.Cylinder : PrimitiveType.Sphere, "Cup top", front, V(0, 0.14f, 0), theme == "top hats" ? V(0.32f, 0.01f, 0.32f) : V(0.12f, 0.06f, 0.12f), M(cupMat));
            }
            cups.Add(b.transform);
        }
        var ball = Group(table, "Ball", V(0, 0.05f, 0));
        Prim(PrimitiveType.Sphere, "Ball", ball, Vector3.zero, Vector3.one * 0.09f, M("GlowRed"));
        game.cups = cups.ToArray(); game.ball = ball; game.spacing = 0.45f;
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 75, 0, game);
    }

    static void Lava(Transform gr, MRoom r, string theme, float sx, float z0, float z1, int g, float hw, TextMeshPro board, AudioSource src)
    {
        float la = z0 + 1.5f, lb = z1 - 1.3f;
        if (theme == "") theme = "LAVA";
        string mat = theme == "SOUP" ? "CornYellow" : theme == "CUSTARD" ? "GlowYellow" : theme == "MUD" ? "Dirt" : theme == "SHARKS" ? "PoolBlue" : theme == "ICE WATER" ? "Glass" : "GlowOrange";
        string bub = theme == "SHARKS" ? "Metal" : theme == "MUD" ? "DoxieBrown" : theme == "ICE WATER" ? "Snow" : theme == "LAVA" ? "GlowFlame" : "LabWhite";
        Box(gr, "Lava", V(sx, 0.015f, (la + lb) / 2f), V(1.9f, 0.02f, lb - la), M(mat), false);
        for (int k = 0; k < 8; k++)
        {
            var bp = V(sx - 0.7f + (k * 0.37f) % 1.4f, 0.03f, la + 0.3f + k * (lb - la - 0.6f) / 8f);
            if (theme == "SHARKS") Box(gr, "Shark fin", bp + V(0, 0.15f, 0), V(0.04f, 0.3f, 0.25f), M(bub), false);
            else DPrim(PrimitiveType.Sphere, "Lava bubble", gr, bp, V(0.2f, 0.04f, 0.2f), M(bub));
        }
        // the trigger over the lava (the stones stand above it)
        var trig = new GameObject("Lava trigger");
        trig.transform.SetParent(gr, false);
        trig.transform.localPosition = V(sx, 0.12f, (la + lb) / 2f);
        var tc = trig.AddComponent<BoxCollider>(); tc.isTrigger = true; tc.size = V(1.9f, 0.24f, lb - la);
        var lava = Add<FirLava>(trig);
        lava.title = theme == "SHARKS" ? "MIND THE SHARKS" : "THE FLOOR IS " + theme; lava.board = board; lava.sfx = src; lava.sizzleClip = Sfx("sizzle"); lava.finishClip = Clip("ending");
        lava.start = Marker(gr, "Lava start", V(sx, 0.05f, z0 + 0.6f), g > 0 ? 0f : 0f);
        // stepping stones, up and down, zig-zagging across
        int n = 7;
        for (int k = 0; k < n; k++)
        {
            float z = la + 0.45f + k * (lb - la - 0.9f) / (n - 1);
            float x = sx + (k % 2 == 0 ? -0.45f : 0.45f);
            float h = 0.4f + (k % 3) * 0.2f;
            Box(gr, "Stone", V(x, h / 2f, z), V(0.55f, h, 0.55f), M(k % 2 == 0 ? "Stone" : "CaveRock"));
        }
        Box(gr, "Start step", V(sx, 0.2f, z0 + 0.6f), V(1.6f, 0.4f, 1.0f), M("GlowGreen"));
        Box(gr, "Finish", V(sx, 0.3f, z1 - 0.6f), V(1.6f, 0.6f, 1.0f), M("GlowGold"));
        var bell = HB(gr, "Bell", V(sx, 1.25f, z1 - 0.3f), Vector3.back, V(0.3f, 0.3f, 0.12f), M("Brass"), 76, 0, "Ring the bell!", "<b>RING</b>", 0.08f, true);
        bell.hunt = UB(lava);
    }

    // toss themes: what you throw (material, shape, size), into what
    static readonly Dictionary<string, string[]> TossThemes = new Dictionary<string, string[]>
    {
        { "socks", new[] { "SOCKS", "GemPink", "cap", "THE LAUNDRY BASKET", "LabWhite" } }, { "teabags", new[] { "TEABAGS", "DoxieBrown", "cube", "THE TEAPOT", "Porcelain" } },
        { "fish", new[] { "FISH", "PoolBlue", "cap", "THE BUCKET", "Metal" } }, { "apples", new[] { "APPLES", "GlowRed", "sph", "THE BARREL", "DeskWood" } },
        { "snowballs", new[] { "SNOWBALLS", "Snow", "sph", "THE BUCKET", "GiftBlue" } }, { "balls", new[] { "BALLS", "GlowOrange", "sph", "THE BUCKET", "HeroRed" } },
    };

    static void Toss(Transform gr, MRoom r, string theme, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        string[] th; if (!TossThemes.TryGetValue(theme, out th)) th = TossThemes["balls"];
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 1; game.title = th[0] + " IN " + th[3]; game.board = board; game.sfx = src; game.scoreClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        // the target: an open tub on the floor at the far end (walls with colliders, so things land inside)
        var tub = V(sx, 0, z1 - 1.2f);
        float rad = 0.32f;
        DPrim(PrimitiveType.Cylinder, "Tub", gr, tub + V(0, 0.25f, 0), V(rad * 2f + 0.04f, 0.25f, rad * 2f + 0.04f), M(th[4]));
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f;
            var w = Solid(gr, "Tub wall", tub + V(Mathf.Cos(a) * rad, 0.25f, Mathf.Sin(a) * rad), V(0.06f, 0.5f, 0.28f));
            w.transform.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
        }
        DPrim(PrimitiveType.Cylinder, "Tub inside", gr, tub + V(0, 0.49f, 0), V(rad * 2f - 0.06f, 0.005f, rad * 2f - 0.06f), M("Black"));
        var goal = Group(gr, "Goal", tub + V(0, 0.22f, 0)); game.goal = goal; game.goalSize = V(rad * 1.6f, 0.42f, rad * 1.6f);
        Box(gr, "Throw line", V(sx, 0.012f, z1 - 4.2f), V(1.6f, 0.005f, 0.06f), M("LabWhite"), false);
        // three things to throw, on a little table by the line
        Box(gr, "Toss table", V(sx, 0.4f, z1 - 4.8f), V(0.8f, 0.8f, 0.5f), M("TrimDark"));
        var balls = new List<Transform>();
        for (int k = 0; k < 3; k++)
        {
            var b = PhysicsBody(gr, th[0].ToLowerInvariant().TrimEnd('s'), V(sx + (k - 1) * 0.24f, 0.92f, z1 - 4.8f), 0.3f, true, "Pick it up and throw it in " + th[3].ToLowerInvariant());
            if (th[2] == "cube") { b.gameObject.AddComponent<BoxCollider>().size = V(0.12f, 0.06f, 0.12f); Prim(PrimitiveType.Cube, "Thing", b, Vector3.zero, V(0.12f, 0.06f, 0.12f), M(th[1])); }
            else if (th[2] == "cap") { var cc = b.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.05f; cc.height = 0.22f; Prim(PrimitiveType.Capsule, "Thing", b, Vector3.zero, V(0.1f, 0.11f, 0.1f), M(th[1])); }
            else { b.gameObject.AddComponent<SphereCollider>().radius = 0.08f; Prim(PrimitiveType.Sphere, "Thing", b, Vector3.zero, Vector3.one * 0.16f, M(th[1])); }
            balls.Add(b);
        }
        game.balls = balls.ToArray(); game.ballSync = new VRCObjectSync[0]; game.ballBodies = balls.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        game.pins = new Transform[0]; game.pinSync = new VRCObjectSync[0]; game.pinBodies = new Rigidbody[0];
        GameButton(gr, "PUT THEM BACK", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "PUT BACK", 90, 0, game);
    }

    static void Gallery(Transform gr, MRoom r, string theme, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var game = Add<FirWhack>(gr.gameObject);
        game.style = 1; game.slide = V(0, 0, 0.45f); game.roundTime = 30f;
        game.title = theme == "aliens" ? "BLAST THE ALIENS" : theme == "ghosts" ? "SPOT THE GHOSTS" : theme == "ducks" ? "HOOK A DUCK" : "KNOCK THE CANS";
        game.board = board; game.sfx = src; game.hitClip = Sfx("pop"); game.endClip = Clip("ending");
        string mat = theme == "aliens" ? "AlienGlow" : theme == "ghosts" ? "GlowGhost" : theme == "ducks" ? "GlowYellow" : "Metal";
        // a booth along the wall: a counter at the front, targets on a rail behind it
        Box(gr, "Booth counter", V(sx - g * 0.45f, 0.5f, (z0 + z1) / 2f), V(0.3f, 1.0f, z1 - z0 - 2.2f), M("CaneRed"));
        Box(gr, "Booth rail", V(sx + g * 0.3f, 1.05f, (z0 + z1) / 2f), V(0.06f, 0.06f, z1 - z0 - 2.4f), M("Brass"), false);
        Box(gr, "Booth back", V(sx + g * 0.75f, 1.5f, (z0 + z1) / 2f), V(0.05f, 2.2f, z1 - z0 - 2.2f), M("NightSky"), false);
        var targets = new List<Transform>();
        int n = 5;
        for (int k = 0; k < n; k++)
        {
            var at = V(sx + g * 0.3f, 1.3f, z0 + 1.6f + k * (z1 - z0 - 3.2f) / (n - 1));
            var b = HB(gr, "Target " + (k + 1), at, V(-g, 0, 0), V(0.3f, 0.36f, 0.12f), null, 71, k, "Hit it!", null);
            b.hunt = UB(game);
            var fr = b.transform.Find("Front");
            if (theme == "cans") { Prim(PrimitiveType.Cylinder, "Can", fr, Vector3.zero, V(0.18f, 0.14f, 0.18f), M(k % 2 == 0 ? "Metal" : "GlowRed")); }
            else
            {
                Prim(PrimitiveType.Sphere, "Body", fr, Vector3.zero, V(0.3f, 0.3f, 0.12f), M(mat));
                foreach (float e in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", fr, V(e * 0.06f, 0.05f, -0.06f), V(0.06f, 0.06f, 0.02f), M("Black"));
            }
            targets.Add(b.transform);
        }
        game.moles = targets.ToArray();
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, z0 + 0.4f), V(-g, 0, 0), "START", 70, 0, game);
    }

    static void Pairs(Transform gr, MRoom r, string theme, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var at = V(sx, 0, hd - 2.8f);
        var game = Add<FirPairs>(gr.gameObject);
        game.title = theme == "socks" ? "MATCH THE SOCKS" : theme == "stamps" ? "MATCH THE STAMPS" : theme == "cards" ? "PAIRS" : "MATCH THE TILES";
        game.board = board; game.sfx = src; game.flipClip = Clip("switch"); game.matchClip = Sfx("ding"); game.missClip = Sfx("pop"); game.doneClip = Clip("ending");
        Box(gr, "Pairs table", at + V(0, 0.42f, 0), V(1.2f, 0.84f, 2.2f), M("GiftGreen"));
        var covers = new List<GameObject>(); var syms = new List<GameObject>();
        string[] symMat = { "GlowRed", "GiftBlue", "GlowGreen", "GlowGold" };
        for (int i = 0; i < 8; i++)
        {
            var p = at + V(-0.27f + (i % 2) * 0.54f, 0.87f, -0.81f + (i / 2) * 0.54f);
            var b = HB(gr, "Tile " + (i + 1), p, Vector3.up, V(0.44f, 0.44f, 0.04f), null, 79, i, "Turn it over", null);
            b.hunt = UB(game);
            var fr = b.transform.Find("Front");
            var cover = Group(fr, "Back", Vector3.zero);
            Prim(PrimitiveType.Cube, "Tile back", cover, Vector3.zero, V(0.42f, 0.42f, 0.03f), M("Board"));
            Prim(PrimitiveType.Sphere, "Mark", cover, V(0, 0, -0.016f), V(0.12f, 0.12f, 0.01f), M("BoneWhite"));
            covers.Add(cover.gameObject);
            for (int sy = 0; sy < 4; sy++)
            {
                var face = Group(fr, "Face " + sy, Vector3.zero);
                Prim(PrimitiveType.Cube, "Tile face", face, Vector3.zero, V(0.42f, 0.42f, 0.03f), M("LabWhite"));
                if (theme == "socks") Prim(PrimitiveType.Capsule, "Sock", face, V(0, 0, -0.02f), V(0.12f, 0.15f, 0.02f), M(symMat[sy]));
                else Prim(sy % 2 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube, "Symbol", face, V(0, 0, -0.02f), V(0.2f, 0.2f, 0.01f), M(symMat[sy]));
                syms.Add(face.gameObject);
            }
        }
        game.covers = covers.ToArray(); game.symbols = syms.ToArray();
        GameButton(gr, "SHUFFLE", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "SHUFFLE", 81, 0, game);
    }

    static void Stack(Transform gr, MRoom r, string theme, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var host = Group(gr, "Stack floor", V(sx, 0, 0));
        var game = Add<FirStack>(host.gameObject);
        string mat = theme == "plates" ? "Porcelain" : theme == "bricks" ? "Brick" : theme == "crates" ? "DeskWood" : theme == "planks" ? "DeskWood" : theme == "blocks" ? "GiftBlue" : "Cardboard";
        game.title = "BUILD THE TALLEST TOWER (" + (theme == "" ? "boxes" : theme) + ")";
        game.board = board; game.sfx = src; game.recordClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        Box(gr, "Build here", V(sx, 0.012f, 0), V(1.2f, 0.005f, 1.2f), M("GlowGold"), false);
        Box(gr, "Block shelf", V(sx, 0.35f, z1 - 1.0f), V(1.4f, 0.7f, 0.6f), M("TrimDark"));
        var blocks = new List<Transform>();
        bool flat = theme == "plates", plank = theme == "planks";
        var size = flat ? V(0.3f, 0.05f, 0.3f) : plank ? V(0.45f, 0.08f, 0.12f) : V(0.24f, 0.2f, 0.24f);
        for (int k = 0; k < 8; k++)
        {
            var b = PhysicsBody(gr, "Block", V(sx - 0.45f + (k % 4) * 0.3f, 0.72f + size.y / 2f + (k / 4) * (size.y + 0.01f), z1 - 1.0f), 0.8f, true, "Pick it up and stack it");
            b.gameObject.AddComponent<BoxCollider>().size = size;
            if (flat) Prim(PrimitiveType.Cylinder, "Plate", b, Vector3.zero, V(0.3f, 0.025f, 0.3f), M(mat));
            else Prim(PrimitiveType.Cube, "Block", b, Vector3.zero, size, M(k % 3 == 0 && theme == "blocks" ? "GlowRed" : mat));
            blocks.Add(b);
        }
        game.blocks = blocks.ToArray(); game.bodies = blocks.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        game.pickups = blocks.Select(b => (VRC.SDKBase.VRC_Pickup)b.GetComponent<VRCPickup>()).ToArray(); game.blockHalf = size.y / 2f;
        GameButton(gr, "PUT THEM BACK", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "PUT BACK", 82, 0, game);
    }

    static void Reaction(Transform gr, MRoom r, string theme, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirReaction>(gr.gameObject);
        game.title = theme == "" ? "QUICK DRAW" : theme;
        game.board = board; game.sfx = src; game.goClip = Sfx("ding"); game.tooSoonClip = Clip("wrong"); game.doneClip = Clip("switch");
        Box(gr, "Pedestal", at + V(0, 0.5f, 0), V(0.6f, 1.0f, 0.6f), M("Black"));
        var lamp = at + V(0, 1.9f, 0);
        DPrim(PrimitiveType.Sphere, "Lamp off", gr, lamp, Vector3.one * 0.3f, M("MansionIron"));
        var red = Group(gr, "Red light", lamp); Prim(PrimitiveType.Sphere, "Red", red, Vector3.zero, Vector3.one * 0.32f, M("GlowRed"));
        var green = Group(gr, "Green light", lamp); Prim(PrimitiveType.Sphere, "Green", green, Vector3.zero, Vector3.one * 0.32f, M("GlowGreen"));
        DPrim(PrimitiveType.Cylinder, "Lamp post", gr, at + V(0, 1.4f, 0), V(0.05f, 0.4f, 0.05f), M("Metal"));
        game.redLight = red.gameObject; game.greenLight = green.gameObject;
        var b = HB(gr, "Big button", at + V(0, 1.05f, 0), Vector3.up, V(0.36f, 0.36f, 0.1f), M("GlowRed"), 77, 0, "Press! (then wait for green)", "<b>PRESS</b>", 0.09f, true);
        b.hunt = UB(game);
    }

    // =================================================================== puzzles

    /// <summary>
    /// The puzzle that opens `secret` from room `r`: on a table in the front corner by the side wall `s` (local +x = 1),
    /// with its clue on the wall above. `opener` is the door's FirSecret (Open); a keypad hides `door` itself.
    /// </summary>
    static void BuildPuzzle(Transform f, MRoom r, MRoom secret, string kind, int s, float hw, float hd, FirSecret opener, Transform door)
    {
        var pz = Group(f, "Puzzle for " + secret.title, Vector3.zero);
        mCulled.Add(pz);
        mPuzzleCount++;
        var rng = new System.Random(r.index * 7919 + 17);
        var T = V(s * (hw - 0.55f), 0, -hd + 1.6f);            // the table's middle; it runs along z
        Box(pz, "Puzzle table", T + V(0, 0.42f, 0), V(0.9f, 0.84f, 2.0f), M("DoorWood"));
        Box(pz, "Puzzle table top", T + V(0, 0.855f, 0), V(1.0f, 0.03f, 2.1f), M("TrimDark"), false);
        var clueAt = V(s * (hw - 0.12f), 2.15f, -hd + 1.6f);
        var src = Src(pz, T + V(0, 1f, 0), null, false, 1f, 1f, 10f, false);
        Func<int, float> Zk = k => -0.75f + k * 0.5f;            // up to four things along the table
        var top = T + V(0, 0.87f, 0);
        FirPuzzleLock pl = null;
        if (kind != "digits")
        {
            pl = Add<FirPuzzleLock>(pz.gameObject);
            pl.secret = opener != null ? UB(opener) : null; pl.sfx = src;
            pl.okClip = Clip("switch"); pl.wrongClip = Clip("wrong"); pl.solvedClip = Clip("unlock");
        }
        string clue = "";
        var vis = new List<Transform>(); var lit = new List<GameObject>(); var notes = new List<AudioClip>();
        if (kind == "candles")
        {
            var order = Enumerable.Range(0, 4).OrderBy(x => rng.Next()).ToArray();
            for (int k = 0; k < 4; k++)
            {
                var b = HB(pz, "Candle " + ColourNames[k], top + V(0, 0.2f, Zk(k)), V(-s, 0, 0), V(0.16f, 0.42f, 0.16f), null, 80, k, "Light the " + ColourNames[k] + " candle", null);
                b.hunt = UB(pl);
                var fr = b.transform.Find("Front");
                Prim(PrimitiveType.Cylinder, "Holder", fr, V(0, -0.18f, 0), V(0.14f, 0.02f, 0.14f), M("Brass"));
                Prim(PrimitiveType.Cylinder, "Candle", fr, V(0, -0.02f, 0), V(0.07f, 0.15f, 0.07f), M(ColourMats[k]));
                var flame = Group(fr, "Flame", V(0, 0.17f, 0));
                Prim(PrimitiveType.Sphere, "Fire", flame, Vector3.zero, V(0.05f, 0.08f, 0.05f), M("GlowFlame"));
                vis.Add(b.transform); lit.Add(flame.gameObject);
            }
            pl.mode = 0; pl.solution = order;
            clue = "<b>LIGHT US IN THE ORDER OF THE OLD SONG</b>\n<size=80%>first the " + string.Join(", then the ", order.Select(o => "<color=" + ColourHex[o] + ">" + ColourNames[o] + "</color>")) + "</size>";
        }
        else if (kind == "books")
        {
            int n = 10;
            var marked = Enumerable.Range(0, n).OrderBy(x => rng.Next()).Take(3).ToArray();
            var shelf = Group(pz, "Little bookshelf", top);
            Box(shelf, "Shelf back", V(s * 0.3f, 0.3f, 0), V(0.05f, 0.6f, 1.9f), M("DoorWood"), false);
            for (int k = 0; k < n; k++)
            {
                var b = HB(pz, "Book " + k, top + V(s * 0.12f, 0.22f, -0.85f + k * 0.19f), V(-s, 0, 0), V(0.14f, 0.42f, 0.32f), M("Book" + (1 + k % 3)), 80, k, "Pull the book", null);
                b.hunt = UB(pl);
                if (marked.Contains(k)) Prim(PrimitiveType.Sphere, "Mark", b.transform.Find("Front"), V(0, 0.12f, -0.162f), V(0.05f, 0.05f, 0.005f), M("BoneWhite"));
                vis.Add(b.transform.Find("Front"));
            }
            pl.mode = 1; pl.solution = Enumerable.Range(0, n).Select(k => marked.Contains(k) ? 1 : 0).ToArray(); pl.pressMove = V(0, 0, -0.12f);
            clue = "<b>THREE OF US BEAR THE FOUNDER'S MARK</b>\n<size=80%>pull them out. only them. (a little white skull on the spine)</size>";
        }
        else if (kind == "busts")
        {
            var start = new int[3]; for (int k = 0; k < 3; k++) start[k] = 1 + rng.Next(3);   // never already right
            for (int k = 0; k < 3; k++)
            {
                var plinth = top + V(0, 0.15f, Zk(k) * 1.3f + 0.25f);
                Box(pz, "Bust plinth", plinth, V(0.3f, 0.3f, 0.3f), M("MansionStone"), false);
                var b = HB(pz, "Bust " + (k + 1), plinth + V(0, 0.33f, 0), Vector3.back, V(0.3f, 0.36f, 0.3f), null, 80, k, "Turn the bust", null);
                b.hunt = UB(pl);
                var head = b.transform.Find("Front");
                Prim(PrimitiveType.Sphere, "Skull", head, Vector3.zero, V(0.24f, 0.28f, 0.24f), M("BoneWhite"));
                foreach (float e in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", head, V(e * 0.05f, 0.03f, 0.11f), V(0.06f, 0.07f, 0.03f), M("Black"));
                Prim(PrimitiveType.Cube, "Nose", head, V(0, -0.03f, 0.115f), V(0.03f, 0.04f, 0.02f), M("Black"));
                vis.Add(head);
            }
            // the head's forward (its eyes) starts facing +z; state k turns it 90k degrees about y. The door is at +s x.
            int target = s > 0 ? 1 : 3;          // 90 degrees: +x; 270: -x
            pl.mode = 2; pl.states = 4; pl.stateTurn = V(0, 90f, 0); pl.startStates = start; pl.solution = new[] { target, target, target };
            for (int k = 0; k < 3; k++) if (start[k] == target) start[k] = (target + 2) % 4;
            clue = "<b>ALL EYES ON THE HIDDEN DOOR</b>\n<size=80%>turn us till we stare at it</size>";
        }
        else if (kind == "levers")
        {
            var want = new int[4]; for (int k = 0; k < 4; k++) want[k] = rng.Next(2);
            if (want.All(x => x == 0)) want[rng.Next(4)] = 1;
            for (int k = 0; k < 4; k++)
            {
                Box(pz, "Lever base", top + V(0, 0.04f, Zk(k)), V(0.2f, 0.08f, 0.14f), M("MansionIron"), false);
                var b = HB(pz, "Lever " + (k + 1), top + V(0, 0.1f, Zk(k)), V(-s, 0, 0), V(0.12f, 0.12f, 0.12f), null, 80, k, "Pull the lever", null);
                b.hunt = UB(pl);
                var arm = Group(b.transform.Find("Front"), "Arm", Vector3.zero);
                arm.localRotation = Quaternion.Euler(-35f, 0, 0);
                Prim(PrimitiveType.Cylinder, "Stick", arm, V(0, 0.15f, 0), V(0.03f, 0.15f, 0.03f), M("Metal"));
                Prim(PrimitiveType.Sphere, "Knob", arm, V(0, 0.3f, 0), V(0.07f, 0.07f, 0.07f), M("GlowRed"));
                vis.Add(arm);
            }
            pl.mode = 2; pl.states = 2; pl.stateTurn = V(70f, 0, 0); pl.startStates = new int[4]; pl.solution = want;
            // facing the levers, your left is the back of the room when they're on the +x wall, the front when on the -x wall
            var shown = s > 0 ? want.Reverse().ToArray() : want;
            clue = "<b>SET US LIKE THE PICTURE</b>\n<size=140%>" + string.Join("  ", shown.Select(x => x == 0 ? "<color=#70ff90>up</color>" : "<color=#ff7070>down</color>")) + "</size>\n<size=70%>(left to right as you face us)</size>";
        }
        else if (kind == "clock")
        {
            int hour = 1 + rng.Next(11);       // never twelve (where it starts)
            var face = Group(pz, "Puzzle clock", V(s * (hw - 0.14f), 1.55f, -hd + 1.6f));
            face.localRotation = Face(V(-s, 0, 0));
            Prim(PrimitiveType.Cylinder, "Clock face", face, Vector3.zero, V(0.6f, 0.02f, 0.6f), M("Porcelain")).transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int k = 1; k <= 12; k++)
            {
                float a = k * Mathf.PI / 6f;
                Text("Hour " + k, face, V(Mathf.Sin(a) * 0.23f, Mathf.Cos(a) * 0.23f, -0.03f), Quaternion.identity, V2(0.12f, 0.08f), 0.06f, Roman(k)).color = Color.black;
            }
            var b = HB(face, "Wind the clock", V(0, 0, -0.04f), Vector3.back, V(0.5f, 0.5f, 0.02f), null, 80, 0, "Move the hour hand on", null);
            b.hunt = UB(pl);
            var hand = Group(b.transform.Find("Front"), "Hour hand", V(0, 0, -0.01f));
            Prim(PrimitiveType.Cube, "Hand", hand, V(0, 0.09f, 0), V(0.025f, 0.18f, 0.01f), M("Black"));
            vis.Add(hand);
            pl.mode = 2; pl.states = 12; pl.stateTurn = V(0, 0, 30f); pl.startStates = new[] { 0 }; pl.solution = new[] { hour };
            var cal = Group(pz, "Calendar", V(s * (hw - 1.4f), 1.9f, -hd + 0.12f));
            cal.localRotation = Face(Vector3.forward);
            Box(cal, "Page", V(0, 0, 0.01f), V(0.6f, 0.7f, 0.01f), M("Paper"), false);
            Text("Calendar text", cal, V(0, 0, -0.005f), Quaternion.identity, V2(0.55f, 0.65f), 0.09f, "<b>TODAY</b>\n<size=80%>the founder's tea, at</size>\n<size=200%><b>" + Roman(hour) + "</b></size>\n<size=70%>o'clock sharp</size>").color = new Color(0.25f, 0.1f, 0.05f);
            clue = "<b>SET ME TO TEA TIME</b>\n<size=80%>the calendar knows when</size>";
        }
        else if (kind == "chimes")
        {
            var tune = new int[5]; for (int k = 0; k < 5; k++) tune[k] = rng.Next(4);
            for (int k = 0; k < 4; k++)
            {
                Box(pz, "Chime frame", top + V(0, 0.5f, Zk(k)), V(0.04f, 1.0f, 0.04f), M("Brass"), false);
                var b = HB(pz, "Chime " + ColourNames[k], top + V(0, 0.35f - k * 0.06f, Zk(k)), V(-s, 0, 0), V(0.1f, 0.5f + k * 0.1f, 0.1f), M(ColourMats[k]), 80, k, "Ring the " + ColourNames[k] + " chime", null);
                b.hunt = UB(pl);
                vis.Add(b.transform.Find("Front")); notes.Add(Sfx("note" + (k + 1)));
            }
            pl.mode = 0; pl.solution = tune; pl.pressMove = Vector3.zero;
            clue = "<b>PLAY THE MANOR'S TUNE</b>\n<size=130%>" + string.Join(" ", tune.Select(t => "<color=" + ColourHex[t] + ">♪</color>")) + "</size>\n<size=70%>" + string.Join(", ", tune.Select(t => ColourNames[t])) + "</size>";
        }
        else if (kind == "switches" || kind == "digits")
        {
            // hiding places around the room
            var spots = new List<KeyValuePair<Vector3, Vector3>>
            {
                new KeyValuePair<Vector3, Vector3>(V(-s * (hw - 0.8f), 0.3f, hd - 0.12f), Vector3.back),
                new KeyValuePair<Vector3, Vector3>(V(s * (hw - 0.8f), 0.3f, hd - 0.12f), Vector3.back),
                new KeyValuePair<Vector3, Vector3>(V(-1.7f, 0.45f, -hd + 0.12f), Vector3.forward),
                new KeyValuePair<Vector3, Vector3>(V(1.7f, 2.9f, -hd + 0.12f), Vector3.forward),
                new KeyValuePair<Vector3, Vector3>(V(-s * (hw - 0.12f), 0.35f, 0.3f), V(s, 0, 0)),
                new KeyValuePair<Vector3, Vector3>(V(-s * (hw - 0.12f), 2.9f, -hd + 1.2f), V(s, 0, 0)),
                new KeyValuePair<Vector3, Vector3>(T + V(-s * 0.46f, 0.25f, 0.6f), V(-s, 0, 0)),
            };
            var picks = Enumerable.Range(0, spots.Count).OrderBy(x => rng.Next()).Take(kind == "switches" ? 3 : 4).ToArray();
            if (kind == "switches")
            {
                for (int k = 0; k < 3; k++)
                {
                    var sp = spots[picks[k]];
                    var b = HB(pz, "Hidden switch " + (k + 1), sp.Key, sp.Value, V(0.09f, 0.09f, 0.03f), M("Brass"), 80, k, "A tiny switch?", null);
                    b.hunt = UB(pl);
                    var glow = Group(b.transform.Find("Front"), "Glow", V(0, 0, -0.02f));
                    Prim(PrimitiveType.Sphere, "Light", glow, Vector3.zero, V(0.06f, 0.06f, 0.02f), M("GlowGreen"));
                    vis.Add(b.transform.Find("Front")); lit.Add(glow.gameObject);
                }
                pl.mode = 1; pl.solution = new[] { 1, 1, 1 }; pl.pressMove = Vector3.zero;
                clue = "<b>THREE SWITCHES HIDE IN THIS ROOM</b>\n<size=80%>low, high, behind things. find all three</size>";
            }
            else
            {
                var code = Enumerable.Range(0, 4).Select(k => rng.Next(10)).ToArray();
                for (int k = 0; k < 4; k++)
                {
                    var sp = spots[picks[k]];
                    var g2 = Group(pz, "Hidden digit " + ColourNames[k], sp.Key);
                    g2.localRotation = Face(sp.Value);
                    Box(g2, "Plate", V(0, 0, 0.01f), V(0.16f, 0.2f, 0.01f), M("Board"), false);
                    Text("Digit", g2, V(0, 0, -0.002f), Quaternion.identity, V2(0.14f, 0.18f), 0.16f, "<b>" + code[k] + "</b>").color = Hex(ColourHex[k]);
                }
                var kp = Group(pz, "Puzzle keypad", T + V(-s * 0.2f, 1.2f, 0) + V(s * 0.66f, 0, 0));
                kp.localRotation = Face(V(-s, 0, 0));
                Box(kp, "Backing", V(0, 0.05f, 0.02f), V(0.72f, 1.1f, 0.03f), M("Board"), false);
                var disp = Text("Display", kp, V(0, 0.45f, -0.01f), Quaternion.identity, V2(0.6f, 0.14f), 0.1f, "");
                disp.color = new Color(0.5f, 1f, 0.6f);
                var cl = Add<FirCodeLock>(kp.gameObject);
                cl.code = string.Join("", code); cl.door = door.gameObject; cl.display = disp;
                cl.sfx = Src(kp, Vector3.zero, null, false, 1f, 1f, 10f, false);
                cl.keyClip = Clip("switch"); cl.openClip = Clip("unlock"); cl.wrongClip = Clip("wrong");
                pendingTally.Add(cl);
                string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };
                int[] vals = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0, 11 };
                for (int i = 0; i < 12; i++)
                {
                    var kb = HB(kp, "Key " + keys[i], V(-0.2f + (i % 3) * 0.2f, 0.22f - (i / 3) * 0.2f, 0f), Vector3.back, V(0.16f, 0.16f, 0.05f), M(i == 11 ? "ButtonGold" : "Button"), 61, vals[i], i == 9 ? "Clear" : i == 11 ? "Enter" : "Press " + keys[i], "<b>" + keys[i] + "</b>", 0.08f, true);
                    kb.hunt = UB(cl);
                }
                clue = "<b>FOUR NUMBERS HIDE IN THIS ROOM</b>\n<size=80%>type them in this order: <color=#ff5050>red</color>, <color=#5090ff>blue</color>, <color=#60e060>green</color>, <color=#ffd040>gold</color></size>";
            }
        }
        else   // skull: bring the missing skull back to its plinth
        {
            var spot = Group(pz, "Skull spot", top + V(0, 0.2f, 0));
            Box(pz, "Skull plinth", top + V(0, 0.08f, 0), V(0.3f, 0.16f, 0.3f), M("MansionStone"), false);
            Prim(PrimitiveType.Cylinder, "Outline", spot, V(0, -0.03f, 0), V(0.22f, 0.003f, 0.22f), M("GlowGold"));
            var where = new[] { V(-s * (hw - 0.6f), 0.15f, hd - 0.7f), V(-s * (hw - 0.6f), 0.15f, -hd + 0.8f), V(s * (hw - 0.7f), 0.15f, hd - 0.7f) }[rng.Next(3)];
            var sk = new GameObject("Missing skull");
            sk.transform.SetParent(pz, false); sk.transform.localPosition = where;
            var rb = sk.AddComponent<Rigidbody>(); rb.mass = 1f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            var pk = sk.AddComponent<VRCPickup>(); pk.InteractionText = "Pick up the skull"; pk.proximity = 2f;
            sk.AddComponent<SphereCollider>().radius = 0.13f;
            Prim(PrimitiveType.Sphere, "Skull", sk.transform, Vector3.zero, V(0.24f, 0.27f, 0.24f), M("BoneWhite"));
            foreach (float e in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", sk.transform, V(e * 0.05f, 0.03f, 0.11f), V(0.06f, 0.07f, 0.03f), M("Black"));
            pl.mode = 3; pl.item = sk.transform; pl.itemSpot = spot; pl.itemRadius = 0.3f; pl.solution = new int[0];
            clue = "<b>SOMETHING IS MISSING</b>\n<size=80%>bring it back to its place on this table</size>";
        }
        if (pl != null) { pl.visuals = vis.ToArray(); pl.lit = lit.ToArray(); pl.notes = notes.ToArray(); if (pl.startStates == null) pl.startStates = new int[0]; if (pl.solution == null) pl.solution = new int[0]; }
        var plaque = Board(pz, "Puzzle clue", clueAt, V(-s, 0, 0), V2(1.8f, 0.6f), 0.13f, clue);
        plaque.color = new Color(1f, 0.92f, 0.7f);
    }

    static string Roman(int n) { return new[] { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" }[n]; }
}
#endif
