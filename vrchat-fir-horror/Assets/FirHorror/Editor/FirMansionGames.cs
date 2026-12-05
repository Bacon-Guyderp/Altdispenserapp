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
/// Games: only in rooms a game suits (by the words in the room's title and description), along one side wall (the side away from any secret door), and no two rooms
/// play the same game: each room's game is a kind (bowling, toss, hoops, penalties, golf, whack-a-mole, a shooting
/// gallery, copy the tune, the shell game, the floor is lava, pairs, a tower, quick draw, lights out, code breaker) with
/// its own mix of rules (MDesign: the dials in Dials), its own name, and a plaque saying how it's played.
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
        { "THE LIBRARY", "codebreaker:books" }, { "THE LABORATORY", "lightsout:bulbs" },
    };
    // the shared games keep the classic rules (and nothing moves: a moving target would be in a different place for each player)
    static readonly Dictionary<string, int[]> MGameFixed = new Dictionary<string, int[]>
    {
        { "THE BOWLING ALLEY", new[] { 2, 1, 0, 0 } }, { "THE BASKETBALL COURT", new[] { 1, 0, 0 } }, { "THE OLD GYM", new[] { 0, 1, 0 } },
        { "THE FOOTBALL CHANGING ROOM", new[] { 1, 0, 0 } }, { "THE GOLF COURSE", new[] { 0, 1 } },
    };

    // every other room: a game chosen by what the room is about (its title and description), keeping the kinds about even
    static readonly string[][] MGameRules =
    {
        new[] { "SOCK|LAUNDRY|LINEN|SEW|KNIT|WARDROBE|DRESS|COSTUME|HAT|WIG", "pairs:socks", "whack:socks", "toss:socks" },
        new[] { "TEA|CAFE|COFFEE|DINER|DINING|SOUP|BAKERY|KITCHEN|PANTRY|PIZZA|SANDWICH|TACO|FONDUE|SWEET|CANDY|DONUT|ICE CREAM|CHEESE|BREAD|CRUMB|SPAGHETTI|NOODLE|BARBECUE|SAUCE|BURGER|SNACK|CHOCOLATE|BISCUIT|JUNK", "stack:plates", "shells:teacups", "toss:teabags", "lava:CUSTARD" },
        new[] { "MUSIC|PIANO|ORCHESTRA|BAND|CHOIR|OPERA|KARAOKE|BEATBOX|LULLABY|BELL|TUBA|BAGPIPE|DISCO|DJ|RECORD|ECHO|CHIME|TRIANGLE|AMPLIFIER|BUSK|SONG|ROCK", "simon:notes", "simon:drums", "simon:bells" },
        new[] { "GHOST|HAUNTED|SPOOK|POLTERGEIST|CRYPT|VAMPIRE|DUNGEON|MONSTER|BLACK HOLE|NIGHT", "gallery:ghosts", "whack:ghosts", "whack:bats", "lightsout:candles" },
        new[] { "SPACE|ALIEN|ROCKET|MOON|STAR|PLANET|SATELLITE|ROVER|ASTRONAUT|ZERO GRAVITY|GALAXY|STARSHIP|OBSERVATORY|TELESCOPE|PLUTO|MARS", "gallery:aliens", "whack:aliens", "reaction:LAUNCH CONTROL", "lightsout:stars" },
        new[] { "OCEAN|SEA|FISH|POOL|BATH|WATER|LAKE|SWIM|REEF|WHALE|MERMAID|SHIP|SUBMARINE|PIRATE|LIGHTHOUSE|AQUARIUM|PEARL|SHELL|BEACH|DRAIN|PLUGHOLE|WELL|DUCK|PENGUIN|FROG|POND|HOT TUB|FLOAT|SAUNA|STEAM", "lava:SHARKS", "toss:fish", "whack:fish", "gallery:ducks" },
        new[] { "GARDEN|GNOME|FARM|HORSE|STABLE|HAY|BEE|BUTTERFLY|GREENHOUSE|CONSERVATORY|SAFARI|MONKEY|ELEPHANT|REPTILE|TORTOISE|OWL|PARROT|BIRD|ANIMAL|ZOO|DOG|CAT|MOLE|GOPHER|RABBIT", "whack:moles", "toss:apples", "gallery:ducks" },
        new[] { "LIBRARY|BOOK|READ|STUDY|OFFICE|PATENT|PUZZLE|CROSSWORD|MEMORY|ANSWER|STAMP|LETTER|MAIL|FORM|ARCHIVE|DETECTIVE|MIND|QUIZ|SCHOOL|ACADEMY|ACCOUNTS|TAX|CODE|SPY|CIPHER|SAFE", "pairs:cards", "pairs:stamps", "codebreaker:pegs", "reaction:BEAT THE BELL" },
        new[] { "TOY|BRICK|BLOCK|BOX|CRATE|TRUNK|STORAGE|MINE|PYRAMID|TOWER|BOTTLE|BUNKER|WAREHOUSE|SHED|WORKSHOP|GARAGE|VAULT|CUPBOARD|CLOSET|ATTIC|CELLAR|HOLD", "stack:boxes", "stack:crates", "shells:boxes", "codebreaker:locks" },
        new[] { "WEST|SALOON|SHERIFF|CLOCK|TIME|RACE|TRACK|SPEED|SPRINT|HEDGEHOG|KART|ROBOT|MACHINE|ARCADE|LAB|SCIENCE|ELECTRIC|SERVER|IT DEPARTMENT|PHONE|DROID|FLUX|SWITCH|LIGHT|LAMP|BULB|FUSE", "reaction:QUICK DRAW", "lightsout:bulbs", "gallery:cans", "whack:robots" },
        new[] { "GYM|SPORT|BALL|TENNIS|CRICKET|BOXING|FOOTBALL|GOLF|BASKET|PING|TABLE TENNIS|GYMNAST|SKI|BOWL|SKITTLE|OLYMPIC|CHAMPION|TROPHY", "toss:basketballs", "bowling:skittles", "golf:", "football:" },
        new[] { "VOLCANO|FIRE|HEAT|FURNACE|BOILER|LAVA|HOT|SPICY|DRAGON|NETHER|CHILLI|SUN", "lava:LAVA", "toss:snowballs", "lightsout:candles" },
        new[] { "SNOW|ICE|COLD|IGLOO|NORTH POLE|ALPS|FROZEN|HAIL|FROST|WINTER", "toss:snowballs", "lava:ICE WATER" },
        new[] { "MAGIC|CARD|SHELL|TRICK|WIZARD|MYSTERY|SECRET|HIDDEN", "shells:cups", "pairs:cards", "codebreaker:runes" },
    };
    static readonly string[] MGameKinds = { "whack", "gallery", "toss", "simon", "shells", "lava", "pairs", "stack", "reaction", "bowling", "golf", "lightsout", "codebreaker" };
    static readonly Dictionary<string, int> mGameUse = new Dictionary<string, int>();

    /// <summary>
    /// The game for a room, or null: its own if it has one, else the least-used kind among those that suit what the room
    /// is about. A room nothing suits has no game (no generic games dropped into rooms they don't fit).
    /// </summary>
    static string GameFor(MRoom r)
    {
        string g;
        // the room's own game, unless every different version of that kind is taken (then it's chosen like any other room)
        if (MGames.TryGetValue(r.title, out g) && (MGameFixed.ContainsKey(r.title) || !DesignFull(g))) { Use(g); MakeDesign(r, g); return g; }
        var text = " " + r.title + " " + r.sub.ToUpperInvariant() + " ";   // what the room is about (not its furnishing style)
        var options = new List<string>();
        foreach (var rule in MGameRules)
            if (rule[0].Split('|').Any(w => ThemeWord(text, w))) options.AddRange(rule.Skip(1));
        options = options.Where(o => !DesignFull(o)).ToList();
        if (options.Count == 0) return null;
        Func<string, int> used = o => mGameUse.ContainsKey(o.Split(':')[0]) ? mGameUse[o.Split(':')[0]] : 0;
        // the least-used kind among the room's options (ties go to the earlier, better-matching one)
        g = options.OrderBy(used).ThenBy(o => options.IndexOf(o)).First();
        Use(g);
        MakeDesign(r, g);
        return g;
    }

    /// <summary>Whether the text has the word (or its plural) as a whole word: ICE is in "ICE RINK", not in "POLICE".</summary>
    static bool ThemeWord(string text, string word)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![A-Z])" + System.Text.RegularExpressions.Regex.Escape(word) + @"(S|ES)?(?![A-Z])");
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
            case "lightsout": return "lightsout:lamps";
            case "codebreaker": return "codebreaker:pegs";
            default: return "golf:";
        }
    }

    // =================================================================== one game per room: every room's rules are its own

    /// <summary>A room's game: the kind, its theme, and the rules (`p`, one number per dial: see Dials).</summary>
    class MDesign { public string kind, theme, name, rules, sig; public int[] p; }
    static readonly Dictionary<MRoom, MDesign> mDesignOf = new Dictionary<MRoom, MDesign>();
    static readonly HashSet<string> mDesignSigs = new HashSet<string>(), mDesignNames = new HashSet<string>();

    /// <summary>The kind of game as its rules see it (the hoops, the goal and golf are their own).</summary>
    static string DesignKind(string game)
    {
        var b = game.Split(':');
        return b[0] == "toss" && b.Length > 1 && b[1] == "basketballs" ? "basket" : b[0];
    }

    /// <summary>How many settings each of a game's dials has (every mix is a different game).</summary>
    static int[] Dials(string kind)
    {
        switch (kind)
        {
            case "bowling": return new[] { 6, 3, 2, 2 };         // pin set-up, balls, lane length, bumpers
            case "toss": return new[] { 3, 3, 2, 2, 2 };         // targets, target style, how many things, moving, throw line
            case "basket": return new[] { 3, 2, 2 };             // hoop height, line, moving hoop
            case "football": return new[] { 2, 2, 2 };           // goal width, goalkeeper, spot
            case "golf": return new[] { 6, 3 };                  // obstacles, hole
            case "whack": return new[] { 4, 3, 3, 3, 2 };        // holes, speed, round, bombs, golden one
            case "gallery": return new[] { 5, 3, 3, 3 };         // targets, speed, round, don't-shoot decoys
            case "simon": return new[] { 4, 3, 3, 2 };           // pads, first tune, speed, backwards
            case "shells": return new[] { 4, 3, 3 };             // cups, swaps, speed
            case "lava": return new[] { 5, 4, 3, 2 };            // stones, layout, moving stones, against the clock
            case "pairs": return new[] { 4, 3, 2, 2 };           // tiles, flip-back time, turn limit, a peek first
            case "stack": return new[] { 4, 5, 4, 2 };           // blocks, shape, a line to reach, build spot size
            case "reaction": return new[] { 3, 3, 2, 2 };        // lamps, rounds, wait, fake-out
            case "lightsout": return new[] { 3, 3, 2, 3 };       // grid, pattern, wrap, scramble
            case "codebreaker": return new[] { 3, 3, 3, 2 };     // pegs, colours, guesses, repeats
        }
        return new[] { 1 };
    }

    static bool DesignFull(string game)
    {
        var k = DesignKind(game);
        int cap = Dials(k).Aggregate(1, (a, b) => a * b);
        var reserved = MGameFixed.Select(kv => Sig(DesignKind(MGames[kv.Key]), kv.Value)).Where(s => s.StartsWith(k + "|") && !mDesignSigs.Contains(s)).Count();
        return mDesignSigs.Count(s => s.StartsWith(k + "|")) + reserved >= cap;
    }

    static void MakeDesign(MRoom r, string game)
    {
        var bits = game.Split(':');
        var d = new MDesign { kind = DesignKind(game), theme = bits.Length > 1 ? bits[1] : "" };
        var dials = Dials(d.kind);
        int[] fixedP;
        var rng = new System.Random(r.title.Aggregate(17, (h, ch) => h * 31 + ch) & 0x7fffffff);
        if (MGameFixed.TryGetValue(r.title, out fixedP)) d.p = fixedP;
        else
        {
            var reserved = new HashSet<string>(MGameFixed.Select(kv => Sig(DesignKind(MGames[kv.Key]), kv.Value)));
            for (int tries = 0; tries < 400 && d.p == null; tries++)
            {
                var p = dials.Select(n => rng.Next(n)).ToArray();
                if (!mDesignSigs.Contains(Sig(d.kind, p)) && !reserved.Contains(Sig(d.kind, p))) d.p = p;
            }
            if (d.p == null)   // nearly full: the first mix nobody has
            {
                int cap = dials.Aggregate(1, (a, b) => a * b);
                for (int i = 0; i < cap && d.p == null; i++)
                {
                    var p = new int[dials.Length]; int v = i;
                    for (int k = 0; k < dials.Length; k++) { p[k] = v % dials[k]; v /= dials[k]; }
                    if (!mDesignSigs.Contains(Sig(d.kind, p)) && !reserved.Contains(Sig(d.kind, p))) d.p = p;
                }
            }
        }
        if (d.p == null) throw new Exception("Rattlebone Manor: no unused " + d.kind + " game left for " + r.title);
        d.sig = Sig(d.kind, d.p);
        mDesignSigs.Add(d.sig);
        var tags = new List<string>();
        d.rules = Rules(d, tags);
        d.name = NameFor(d, tags, rng);
        mDesignNames.Add(d.name);
        mDesignOf[r] = d;
    }

    static string Sig(string kind, int[] p) { return kind + "|" + string.Join(",", p.Select(x => x.ToString()).ToArray()); }

    static readonly string[] NameWords = {
        "GRAND", "MIDNIGHT", "RATTLING", "CREAKY", "ROYAL", "SPOOKY", "DREADFUL", "MARVELLOUS", "BONY", "DUSTY", "CURIOUS", "FAMOUS",
        "DEADLY", "JOLLY", "GHASTLY", "GOLDEN", "SILVER", "SECRET", "HAUNTED", "PECULIAR", "TICKLISH", "TERRIBLE", "WONDERFUL", "CRYPTIC",
        "CLATTERING", "MOONLIT", "FOGGY", "FLICKERING", "WHISPERING", "GIGGLING", "SKELETAL", "OLD", "NEW", "LITTLE", "BIG", "ULTIMATE",
        "SUPER", "MEGA", "HYPER", "DOUBLE", "CHAMPIONSHIP", "PROFESSIONAL", "AMATEUR", "MANOR", "MASTER'S", "BUTLER'S", "COUNT'S", "BARON'S",
        "DUCHESS'S", "GHOST'S", "MUMMY'S", "WITCH'S", "WEREWOLF'S", "GRANNY'S", "ATTIC", "CELLAR", "CANDLELIT", "THUNDERING", "MYSTERIOUS", "EXTRAORDINARY" };

    /// <summary>A name nobody else has: what the rules call for (TURBO, MINEFIELD...) first, then the room's own word.</summary>
    static string NameFor(MDesign d, List<string> tags, System.Random rng)
    {
        string baseName = BaseName(d);
        var tries = new List<string>();
        foreach (var t in tags) tries.Add(t + " " + baseName);
        for (int i = 0; i < tags.Count; i++) for (int j = i + 1; j < tags.Count; j++) tries.Add(tags[i] + " " + tags[j] + " " + baseName);
        var words = NameWords.OrderBy(w => rng.Next()).ToList();
        foreach (var w in words) tries.Add(w + " " + baseName);
        foreach (var w in words) foreach (var t in tags) tries.Add(w + " " + t + " " + baseName);
        foreach (var n in tries) if (!mDesignNames.Contains(n)) return n;
        for (int i = 2; ; i++) if (!mDesignNames.Contains(baseName + " " + i)) return baseName + " " + i;
    }

    static string BaseName(MDesign d)
    {
        string th = d.theme;
        switch (d.kind)
        {
            case "bowling": return d.p.SequenceEqual(MGameFixed["THE BOWLING ALLEY"]) ? "BOWLING" : "SKITTLES";
            case "basket": return "BASKETS";
            case "football": return "PENALTIES";
            case "golf": return "MINI GOLF";
            case "toss": { string[] t; if (!TossThemes.TryGetValue(th, out t)) t = TossThemes["balls"]; return t[0] + " TOSS"; }
            case "whack": { string[] t; if (!WhackThemes.TryGetValue(th, out t)) t = WhackThemes["moles"]; return "WHACK-A-" + t[0]; }
            case "gallery": return th == "aliens" ? "ALIEN BLASTER" : th == "ghosts" ? "GHOST SPOTTER" : th == "ducks" ? "HOOK-A-DUCK" : "CAN ALLEY";
            case "simon": return th == "" || th == "pads" ? "COPY THE TUNE" : "COPY THE " + th.ToUpperInvariant().TrimEnd('S');
            case "shells": return th == "top hats" ? "WHICH HAT?" : th == "teacups" ? "WHICH TEACUP?" : th == "boxes" ? "WHICH BOX?" : "FIND THE BALL";
            case "lava": return th == "SHARKS" ? "SHARK CROSSING" : th == "" || th == "LAVA" ? "THE FLOOR IS LAVA" : "THE FLOOR IS " + th;
            case "pairs": return th == "socks" ? "SOCK PAIRS" : th == "stamps" ? "STAMP PAIRS" : th == "cards" ? "PAIRS" : "TILE PAIRS";
            case "stack":
                if (d.p[1] != 0) return new[] { "", "PLATE", "PLANK", "PILLAR", "CUBE" }[d.p[1]] + " TOWER";     // named for what it's built from
                return (th == "" || th == "boxes" ? "BOX" : th.ToUpperInvariant().TrimEnd('S')) + " TOWER";
            case "reaction": return th == "" ? "QUICK DRAW" : th;
            case "lightsout": return th == "candles" ? "SNUFF THE CANDLES" : th == "stars" ? "STARS OUT" : th == "bulbs" ? "BULBS OUT" : "LIGHTS OUT";
            case "codebreaker": return th == "books" ? "THE SHELF CODE" : th == "locks" ? "CRACK THE LOCK" : th == "runes" ? "THE RUNE CODE" : "CODE BREAKER";
        }
        return "GAME";
    }

    /// <summary>The rules in words (on a plaque by the game), and the name tags they suggest.</summary>
    static string Rules(MDesign d, List<string> tags)
    {
        var p = d.p; var w = new List<string>();
        Action<bool, string> Tag = (on, t) => { if (on) tags.Add(t); };
        switch (d.kind)
        {
            case "bowling":
                w.Add(new[] { "3 pins", "6 pins", "10 pins", "5 pins in a line", "9 pins in a diamond", "4 pins in a square" }[p[0]]);
                w.Add(p[1] + 1 + (p[1] == 0 ? " ball" : " balls")); w.Add(p[2] == 0 ? "long lane" : "short lane"); if (p[3] == 1) w.Add("bumpers up");
                Tag(p[0] == 4, "DIAMOND"); Tag(p[0] == 3, "LINE-UP"); Tag(p[1] == 0, "ONE-BALL"); Tag(p[3] == 1, "BUMPER"); Tag(p[2] == 1, "SHORT"); break;
            case "toss":
                w.Add(p[0] == 0 ? "one target" : (p[0] + 1) + " targets: further is worth more");
                w.Add(new[] { "a tub on the floor", "buckets up on stools", "hoops on poles" }[p[1]]);
                w.Add(p[2] == 0 ? "3 to throw" : "5 to throw"); if (p[3] == 1) w.Add("the targets MOVE"); w.Add(p[4] == 0 ? "short throw" : "long throw");
                Tag(p[3] == 1, "WOBBLY"); Tag(p[0] == 2, "TRIPLE"); Tag(p[4] == 1, "LONG-RANGE"); Tag(p[1] == 2, "HOOPLA"); break;
            case "basket":
                w.Add(new[] { "low hoop", "standard hoop", "high hoop" }[p[0]]); w.Add(p[1] == 0 ? "close line" : "far line"); if (p[2] == 1) w.Add("the hoop MOVES");
                Tag(p[2] == 1, "SLIDING"); Tag(p[0] == 2, "SKY-HIGH"); Tag(p[0] == 0, "TINY-TOTS"); break;
            case "football":
                w.Add(p[0] == 0 ? "a wide goal" : "a narrow goal"); if (p[1] == 1) w.Add("a goalkeeper"); w.Add(p[2] == 0 ? "penalty spot" : "long shot");
                Tag(p[1] == 1, "KEEPER"); Tag(p[0] == 1, "NARROW"); break;
            case "golf":
                w.Add(new[] { "a bump", "two bumps", "a slalom", "a wall with a gap", "a ramp", "the windmill block" }[p[0]]);
                w.Add(new[] { "hole on the left", "hole in the middle", "hole on the right" }[p[1]]);
                Tag(p[0] == 2, "SLALOM"); Tag(p[0] == 5, "WINDMILL"); break;
            case "whack":
                w.Add(new[] { 4, 6, 8, 9 }[p[0]] + " holes"); w.Add(new[] { "slow", "normal speed", "FAST" }[p[1]]); w.Add(new[] { 20, 30, 45 }[p[2]] + "-second rounds");
                if (p[3] > 0) w.Add(p[3] + (p[3] == 1 ? " bomb" : " bombs") + ": -2"); if (p[4] == 1) w.Add("a golden one: +3");
                Tag(p[1] == 2, "TURBO"); Tag(p[3] > 0, "MINEFIELD"); Tag(p[4] == 1, "GOLDEN"); Tag(p[0] == 3, "MEGA"); Tag(p[1] == 0, "SLEEPY"); break;
            case "gallery":
                w.Add(p[0] + 3 + " targets"); w.Add(new[] { "slow", "normal speed", "FAST" }[p[1]]); w.Add(new[] { 20, 30, 45 }[p[2]] + "-second rounds");
                if (p[3] > 0) w.Add("don't hit the " + (p[3] == 1 ? "skeleton" : "2 skeletons") + ": -2");
                Tag(p[1] == 2, "RAPID"); Tag(p[3] > 0, "FRIENDLY-FIRE"); Tag(p[0] == 4, "CROWDED"); break;
            case "simon":
                w.Add(p[0] + 3 + " pads"); w.Add("starts at " + (p[1] + 1) + (p[1] == 0 ? " note" : " notes")); w.Add(new[] { "slow", "normal speed", "FAST" }[p[2]]);
                if (p[3] == 1) w.Add("play it BACKWARDS");
                Tag(p[3] == 1, "BACKWARDS"); Tag(p[2] == 2, "PRESTO"); Tag(p[0] == 3, "SIX-PAD"); break;
            case "shells":
                w.Add(p[0] + 3 + " cups"); w.Add(new[] { 5, 8, 12 }[p[1]] + " swaps"); w.Add(new[] { "slow", "normal speed", "FAST" }[p[2]]);
                Tag(p[2] == 2, "SLEIGHT-OF-HAND"); Tag(p[0] == 3, "SIX-CUP"); Tag(p[1] == 2, "DIZZY"); break;
            case "lava":
                w.Add(p[0] + 5 + " stones"); w.Add(new[] { "zig-zag", "slalom", "a staircase", "scattered" }[p[1]]);
                if (p[2] > 0) w.Add(p[2] * 2 + " stones MOVE"); if (p[3] == 1) w.Add("beat the clock");
                Tag(p[3] == 1, "SPEEDRUN"); Tag(p[2] > 0, "SHIFTING"); Tag(p[1] == 2, "STAIRWAY"); break;
            case "pairs":
                w.Add(new[] { 6, 8, 12, 16 }[p[0]] + " tiles"); w.Add(new[] { "slow flip-back", "normal flip-back", "QUICK flip-back" }[p[1]]);
                if (p[2] == 1) w.Add("limited turns"); if (p[3] == 1) w.Add("a peek at the start");
                Tag(p[0] == 3, "GIANT"); Tag(p[2] == 1, "SUDDEN-DEATH"); Tag(p[3] == 1, "PEEKABOO"); Tag(p[1] == 2, "BLINK"); break;
            case "stack":
                w.Add(new[] { 5, 6, 8, 10 }[p[0]] + " " + new[] { "blocks", "plates", "planks", "tall blocks", "little cubes" }[p[1]]);
                w.Add(p[2] == 0 ? "as tall as you can" : "reach the gold line"); w.Add(p[3] == 0 ? "big build spot" : "small build spot");
                Tag(p[3] == 1, "TIGHT"); Tag(p[2] == 3, "SKYSCRAPER"); Tag(p[1] == 4, "TEENY"); break;
            case "reaction":
                w.Add(p[0] + 1 + (p[0] == 0 ? " lamp" : " lamps: hit the green one's button")); w.Add(new[] { 1, 3, 5 }[p[1]] + (p[1] == 0 ? " go" : " goes, averaged"));
                w.Add(p[2] == 0 ? "short wait" : "long wait"); if (p[3] == 1) w.Add("beware the yellow fake-out");
                Tag(p[3] == 1, "TRICKY"); Tag(p[0] == 2, "TRIPLE"); Tag(p[1] == 2, "MARATHON"); break;
            case "lightsout":
                int sz = p[0] + 3; w.Add(sz + " x " + sz); w.Add(new[] { "a press flips a plus", "a press flips an X", "a press flips its row and column" }[p[1]]);
                if (p[2] == 1) w.Add("edges wrap around"); w.Add(new[] { "easy", "medium", "hard" }[p[3]]);
                Tag(p[2] == 1, "WRAPAROUND"); Tag(p[1] == 1, "CROSSWISE"); Tag(p[3] == 2, "FIENDISH"); break;
            case "codebreaker":
                w.Add(p[0] + 3 + " pegs"); w.Add(p[0] + 3 + p[1] + " colours"); w.Add(new[] { 6, 8, 10 }[p[2]] + " guesses"); w.Add(p[3] == 0 ? "no repeats" : "colours can repeat");
                Tag(p[0] == 2, "MASTER"); Tag(p[2] == 0, "SUDDEN-DEATH"); break;
        }
        return string.Join(", ", w.ToArray());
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
        var d = mDesignOf[r];
        TextMeshPro board = Board(gr, "Scoreboard", V(g * (hw - 0.12f), 2.7f, z0 + 1.3f), wallN, V2(1.8f, 0.8f), 0.18f, "");
        // the rules, on a plaque beside the scoreboard
        Board(gr, "Rules", V(g * (hw - 0.12f), 2.75f, z0 + 3.0f), wallN, V2(1.3f, 0.7f), 0.11f, "<b>" + d.name + "</b>\n<size=80%>" + d.rules + "</size>");
        var src = Src(gr, V(sx, 1.2f, 0), null, false, 1f, 1f, 14f, false);
        mGamesBuilt.Add(r.title + ": " + d.name + " (" + d.sig + ")");
        mGameSynced = synced;
        var p = d.p;
        if (kind == "bowling") Bowling(gr, d, sx, z0, z1, g, hw, board, src);
        else if (d.kind == "basket" || kind == "football" || kind == "golf") GoalGame(gr, d, d.kind, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "toss") Toss(gr, d, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "whack") Whack(gr, d, sx, hd, g, hw, board, src);
        else if (kind == "gallery") Gallery(gr, d, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "simon") Simon(gr, d, sx, hd, g, hw, board, src);
        else if (kind == "shells") Shells(gr, d, sx, hd, g, hw, board, src);
        else if (kind == "lava") Lava(gr, d, sx, z0, z1, g, hw, board, src);
        else if (kind == "pairs") Pairs(gr, d, sx, hd, g, hw, board, src);
        else if (kind == "stack") Stack(gr, d, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "reaction") Reaction(gr, d, sx, hd, g, hw, board, src);
        else if (kind == "lightsout") LightsOut(gr, d, sx, z0, z1, g, hw, hd, board, src);
        else if (kind == "codebreaker") CodeBreaker(gr, d, sx, hd, g, hw, board, src);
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

    static readonly float[] SpeedUp = { 1.0f, 0.6f, 0.4f };     // (slow, normal, fast) as a multiplier on times

    static void Bowling(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        float zEnd = p[2] == 0 ? z1 : z1 - 2.6f;      // a short lane ends sooner
        // the lane, its gutters (low rails with colliders; bumpers are tall ones) and a backstop
        Box(gr, "Lane", V(sx, 0.01f, (z0 + zEnd) / 2f), V(1.2f, 0.02f, zEnd - z0), M("Stage"), false);
        foreach (float s in new[] { -1f, 1f }) Box(gr, p[3] == 1 ? "Bumper" : "Gutter rail", V(sx + s * 0.72f, p[3] == 1 ? 0.15f : 0.09f, (z0 + zEnd) / 2f), V(0.1f, p[3] == 1 ? 0.3f : 0.18f, zEnd - z0), M(p[3] == 1 ? "GlowRed" : "TrimDark"));
        Box(gr, "Backstop", V(sx, 0.4f, zEnd + 0.05f), V(1.5f, 0.8f, 0.1f), M("Black"));
        Box(gr, "Foul line", V(sx, 0.022f, z0 + 1.6f), V(1.2f, 0.005f, 0.05f), M("GlowRed"), false);
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 0; game.title = d.name; game.board = board; game.sfx = src; game.scoreClip = Sfx("pins"); game.resetClip = Clip("whoosh");
        // the pins, set up at the far end
        var spots = new List<Vector2>();
        Action<int[]> Rows = rows => { for (int row = 0; row < rows.Length; row++) for (int k = 0; k < rows[row]; k++) spots.Add(new Vector2((k - (rows[row] - 1) / 2f) * 0.26f, row * 0.23f)); };
        if (p[0] == 0) Rows(new[] { 1, 2 }); else if (p[0] == 1) Rows(new[] { 1, 2, 3 }); else if (p[0] == 2) Rows(new[] { 1, 2, 3, 4 });
        else if (p[0] == 3) Rows(new[] { 5 }); else if (p[0] == 4) Rows(new[] { 1, 2, 3, 2, 1 }); else Rows(new[] { 2, 2 });
        var pins = new List<Transform>();
        float pz = zEnd - 0.4f - spots.Max(s => s.y);
        foreach (var sp in spots)
        {
            var pin = PhysicsBody(gr, "Pin", V(sx + sp.x, 0.02f, pz + sp.y), 1.5f, false, null);
            var cc = pin.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.06f; cc.height = 0.38f; cc.center = V(0, 0.19f, 0);
            Prim(PrimitiveType.Capsule, "Pin body", pin, V(0, 0.19f, 0), V(0.12f, 0.19f, 0.12f), M("LabWhite"));
            Prim(PrimitiveType.Cylinder, "Pin stripe", pin, V(0, 0.28f, 0), V(0.105f, 0.015f, 0.105f), M("GlowRed"));
            pins.Add(pin);
        }
        game.pins = pins.ToArray(); game.pinSync = pins.Select(q => q.GetComponent<VRCObjectSync>()).ToArray(); game.pinBodies = pins.Select(q => q.GetComponent<Rigidbody>()).ToArray();
        // the balls on a rack at the near end
        var balls = new List<Transform>();
        Box(gr, "Ball rack", V(sx, 0.35f, z0 + 0.35f), V(1.1f, 0.7f, 0.4f), M("TrimDark"));
        int nb = p[1] + 1;
        for (int k = 0; k < nb; k++)
        {
            var b = PhysicsBody(gr, "Bowling ball", V(sx + (k - (nb - 1) / 2f) * 0.32f, 0.85f, z0 + 0.35f), 6f, true, "Pick up the bowling ball");
            b.gameObject.AddComponent<SphereCollider>().radius = 0.11f;
            Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.22f, M(new[] { "Black", "GemPurple", "GlowGreen" }[k]));
            balls.Add(b);
        }
        game.balls = balls.ToArray(); game.ballSync = balls.Select(b => b.GetComponent<VRCObjectSync>()).ToArray(); game.ballBodies = balls.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        GameButton(gr, "RESET PINS", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "RESET PINS", 90, 0, game);
    }

    static void GoalGame(Transform gr, MDesign d, string kind, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 1; game.title = d.name; game.board = board; game.sfx = src; game.scoreClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        var goal = Group(gr, "Goal", Vector3.zero);
        var balls = new List<Transform>(); var movers = new List<Transform>();
        if (kind == "basket")
        {
            float h = new[] { 2.0f, 2.4f, 2.8f }[p[0]];
            Box(gr, "Backboard", V(sx, h + 0.35f, hd - 0.2f), V(1.6f, 0.8f, 0.05f), M("LabWhite"));
            var hoop = Group(gr, "Hoop", Vector3.zero);
            if (p[2] == 1) { movers.Add(hoop); game.moveAmp = V(0.45f, 0, 0); game.moveSpeed = 0.7f; }
            Box(hoop, "Backboard square", V(sx, h + 0.2f, hd - 0.23f), V(0.45f, 0.35f, 0.01f), M("GlowRed"), false);
            Box(hoop, "Hoop arm", V(sx, h + 0.02f, hd - 0.3f), V(0.06f, 0.04f, 0.2f), M("GlowOrange"), false);
            var rim = V(sx, h, hd - 0.58f);
            for (int k = 0; k < 10; k++)
            {
                float a = k * Mathf.PI * 2f / 10f;
                Box(hoop, "Rim", rim + V(Mathf.Cos(a) * 0.24f, 0, Mathf.Sin(a) * 0.24f), V(0.05f, 0.03f, 0.05f), M("GlowOrange"));
            }
            Prim(PrimitiveType.Cylinder, "Net", hoop, rim + V(0, -0.17f, 0), V(0.4f, 0.15f, 0.4f), M("GemWhite"));
            goal.SetParent(hoop, false);
            goal.localPosition = rim + V(0, -0.15f, 0); game.goalSize = V(0.34f, 0.24f, 0.34f);
            Box(gr, "Ball rack", V(sx, 0.3f, z0 + 0.4f), V(0.8f, 0.6f, 0.45f), M("TrimDark"));
            for (int k = 0; k < 2; k++)
            {
                var b = PhysicsBody(gr, "Basketball", V(sx + (k - 0.5f) * 0.35f, 0.78f, z0 + 0.4f), 0.6f, true, "Pick up the basketball");
                b.gameObject.AddComponent<SphereCollider>().radius = 0.12f;
                Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.24f, M("GlowOrange"));
                balls.Add(b);
            }
            Box(gr, "Free throw line", V(sx, 0.012f, hd - (p[1] == 0 ? 3.0f : 4.6f)), V(1.6f, 0.005f, 0.05f), M("LabWhite"), false);
        }
        else if (kind == "football")
        {
            float gz = hd - 0.45f, gw = p[0] == 0 ? 0.8f : 0.5f;
            foreach (float s in new[] { -1f, 1f }) Box(gr, "Goal post", V(sx + s * gw, 0.6f, gz), V(0.08f, 1.2f, 0.08f), M("LabWhite"));
            Box(gr, "Crossbar", V(sx, 1.2f, gz), V(gw * 2f + 0.08f, 0.08f, 0.08f), M("LabWhite"));
            Box(gr, "Net back", V(sx, 0.6f, gz + 0.35f), V(gw * 2f, 1.2f, 0.02f), M("GemWhite"));
            Box(gr, "Pitch", V(sx, 0.008f, 0), V(1.8f, 0.01f, z1 - z0), M("GrassBlock"), false);
            goal.localPosition = V(sx, 0.55f, gz + 0.15f); game.goalSize = V(gw * 2f - 0.1f, 1.05f, 0.35f);
            if (p[1] == 1)
            {
                // a goalkeeper: a big padded block that slides across the goal mouth
                var keeper = Group(gr, "Goalkeeper", V(sx, 0, gz - 0.45f));
                Box(keeper, "Keeper body", V(0, 0.5f, 0), V(0.32f, 1.0f, 0.2f), M("GlowGreen"));
                Prim(PrimitiveType.Sphere, "Keeper head", keeper, V(0, 1.12f, 0), Vector3.one * 0.22f, M("BoneWhite"));
                movers.Add(keeper); game.moveAmp = V(gw - 0.2f, 0, 0); game.moveSpeed = 1.3f;
            }
            float spot = p[2] == 0 ? 0f : -2.2f;
            var b = PhysicsBody(gr, "Football", V(sx, 0.15f, spot), 0.45f, true, "Pick up the football (throw or drop-kick it)");
            b.gameObject.AddComponent<SphereCollider>().radius = 0.11f;
            Prim(PrimitiveType.Sphere, "Ball", b, Vector3.zero, Vector3.one * 0.22f, M("LabWhite"));
            Prim(PrimitiveType.Sphere, "Patch", b, V(0, 0, -0.1f), V(0.08f, 0.08f, 0.03f), M("Black"));
            balls.Add(b);
            Box(gr, "Penalty spot", V(sx, 0.012f, spot), V(0.15f, 0.005f, 0.15f), M("LabWhite"), false);
        }
        else   // golf
        {
            game.respawnOnScore = true;
            Box(gr, "Green", V(sx, 0.008f, (z0 + z1) / 2f), V(1.8f, 0.012f, z1 - z0), M("GrassBlock"), false);
            foreach (float s in new[] { -1f, 1f }) Box(gr, "Green edge", V(sx + s * 0.92f, 0.06f, (z0 + z1) / 2f), V(0.06f, 0.12f, z1 - z0), M("DeskWood"));
            Box(gr, "Green end", V(sx, 0.06f, z1), V(1.9f, 0.12f, 0.06f), M("DeskWood"));
            // the obstacles
            switch (p[0])
            {
                case 0: Box(gr, "Bump", V(sx - 0.3f, 0.05f, 0.5f), V(0.5f, 0.1f, 0.3f), M("DeskWood")); break;
                case 1: Box(gr, "Bump", V(sx - 0.35f, 0.05f, -0.8f), V(0.6f, 0.1f, 0.3f), M("DeskWood")); Box(gr, "Bump", V(sx + 0.35f, 0.05f, 1.4f), V(0.6f, 0.1f, 0.3f), M("DeskWood")); break;
                case 2: for (int k = 0; k < 4; k++) Box(gr, "Slalom post", V(sx + (k % 2 == 0 ? -0.3f : 0.3f), 0.1f, -2f + k * 1.2f), V(0.1f, 0.2f, 0.1f), M("GlowRed")); break;
                case 3: Box(gr, "Wall", V(sx - 0.35f, 0.08f, 0.6f), V(1.1f, 0.16f, 0.1f), M("Brick")); Box(gr, "Wall", V(sx + 0.75f, 0.08f, 0.6f), V(0.3f, 0.16f, 0.1f), M("Brick")); break;
                case 4: { var ramp = Box(gr, "Ramp", V(sx, 0.06f, 0.2f), V(0.8f, 0.04f, 1.2f), M("DeskWood")); ramp.transform.localRotation = Quaternion.Euler(-6f, 0, 0); break; }
                default: Box(gr, "Windmill block", V(sx, 0.25f, 0.8f), V(0.6f, 0.5f, 0.5f), M("HeroRed")); Box(gr, "Windmill sail", V(sx, 0.75f, 0.52f), V(0.9f, 0.08f, 0.02f), M("LabWhite"), false); break;
            }
            var hole = V(sx + new[] { -0.45f, 0f, 0.45f }[p[1]], 0, z1 - 1.0f);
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
        game.goal = goal; game.goals = new[] { goal }; game.goalPoints = new[] { 1 }; game.movers = movers.ToArray();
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

    static void Whack(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string what = d.theme;
        var at = V(sx, 0, hd - 2.4f);
        var game = Add<FirWhack>(gr.gameObject);
        string[] th; if (!WhackThemes.TryGetValue(what, out th)) th = WhackThemes["moles"];
        game.title = d.name;
        game.board = board; game.sfx = src; game.hitClip = Sfx("pop"); game.popClip = Sfx("note0"); game.endClip = Clip("ending");
        float m = SpeedUp[p[1]];
        game.upMin = 1.5f * m; game.upMax = 2.5f * m; game.gapMin = 0.6f * m; game.gapMax = 1.3f * m;
        game.roundTime = new[] { 20f, 30f, 45f }[p[2]];
        // a cabinet: a table top with holes, the moles hidden just under it
        int holes = new[] { 4, 6, 8, 9 }[p[0]], cols = new[] { 2, 3, 4, 3 }[p[0]], rows = holes / cols;
        Box(gr, "Cabinet", at + V(0, 0.45f, 0), V(1.5f, 0.9f, 1.4f), M("HeroRed"));
        Box(gr, "Cabinet top", at + V(0, 0.91f, 0), V(1.6f, 0.03f, 1.5f), M("TrimDark"), false);
        var moles = new List<Transform>(); var pts = new List<int>();
        for (int k = 0; k < holes; k++)
        {
            float hx = (k % cols - (cols - 1) / 2f) * (1.3f / cols), hz = (k / cols - (rows - 1) / 2f) * (1.25f / rows);
            int kindOf = k >= holes - p[3] ? -2 : (p[4] == 1 && k == 0) ? 3 : 1;    // bombs at the back, the golden one at the front
            DPrim(PrimitiveType.Cylinder, "Hole", gr, at + V(hx, 0.93f, hz), V(0.28f, 0.005f, 0.28f), M("Black"));
            var b = HB(gr, (kindOf < 0 ? "Bomb " : "Mole ") + k, at + V(hx, 0.72f, hz), Vector3.back, V(0.24f, 0.3f, 0.24f), null, 71, k, kindOf < 0 ? "Don't hit the bomb!" : "Whack it!", null);
            b.hunt = UB(game);
            var front = b.transform.Find("Front");
            if (kindOf < 0)
            {
                Prim(PrimitiveType.Sphere, "Bomb", front, V(0, 0.02f, 0), V(0.24f, 0.24f, 0.24f), M("Black"));
                Prim(PrimitiveType.Cylinder, "Fuse", front, V(0, 0.17f, 0), V(0.03f, 0.05f, 0.03f), M("GlowRed"));
            }
            else
            {
                string skin = kindOf == 3 ? "GlowGold" : th[1];
                Prim(PrimitiveType.Sphere, "Head", front, V(0, 0.02f, 0), V(0.22f, 0.26f, 0.22f), M(skin));
                if (what == "gnomes") Prim(PrimitiveType.Capsule, "Hat", front, V(0, 0.2f, 0), V(0.18f, 0.12f, 0.18f), M(th[2]));
                else if (what == "ghosts") Prim(PrimitiveType.Sphere, "Sheet", front, V(0, -0.05f, 0), V(0.26f, 0.3f, 0.26f), M(kindOf == 3 ? skin : th[2]));
                else if (what == "aliens" || what == "robots") foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Cylinder, "Antenna", front, V(s * 0.06f, 0.18f, 0), V(0.02f, 0.06f, 0.02f), M(th[2]));
                else if (what == "bats") foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Cube, "Wing", front, V(s * 0.17f, 0.04f, 0), V(0.14f, 0.08f, 0.02f), M(skin));
                else Prim(PrimitiveType.Cylinder, "Band", front, V(0, 0.1f, 0), V(0.23f, 0.03f, 0.23f), M(th[2]));
                foreach (float s in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", front, V(s * 0.05f, 0.05f, -0.1f), V(0.05f, 0.05f, 0.02f), M("Black"));
            }
            moles.Add(b.transform); pts.Add(kindOf);
        }
        game.moles = moles.ToArray(); game.points = pts.ToArray(); game.rise = 0.33f;
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 70, 0, game);
    }

    static void Simon(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirSimon>(gr.gameObject);
        game.title = d.name; game.board = board; game.sfx = src; game.wrongClip = Clip("wrong");
        game.startLength = p[1] + 1; game.stepTime = new[] { 0.8f, 0.6f, 0.4f }[p[2]]; game.reverse = p[3] == 1;
        Box(gr, "Stand", at + V(0, 0.4f, 0), V(1.5f, 0.8f, 1.5f), M("Black"));
        int n = p[0] + 3;
        var pads = new List<Transform>(); var notes = new List<AudioClip>();
        for (int k = 0; k < n; k++)
        {
            // the pads in a ring on the stand
            float a = Mathf.PI * 2f * k / n + Mathf.PI / 4f;
            float rr = n <= 4 ? 0.42f : 0.48f, ps = n <= 4 ? 0.5f : 0.36f;
            var b = HB(gr, "Pad " + ColourNames[k], at + V(Mathf.Cos(a) * rr, 0.85f, Mathf.Sin(a) * rr), Vector3.down, V(ps, ps, 0.08f), M(ColourMats[k]), 72, k, "Play the " + ColourNames[k] + " note", null);
            b.hunt = UB(game);
            pads.Add(b.transform); notes.Add(Sfx("note" + k));
        }
        game.pads = pads.ToArray(); game.notes = notes.ToArray();
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 73, 0, game);
    }

    static void Shells(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
        var at = V(sx, 0, hd - 2.8f);
        var game = Add<FirShells>(gr.gameObject);
        string cupMat = theme == "teacups" ? "Porcelain" : theme == "top hats" ? "Black" : theme == "boxes" ? "Cardboard" : "GiftGold";
        game.title = d.name; game.board = board; game.sfx = src; game.winClip = Sfx("ding"); game.loseClip = Clip("wrong"); game.shuffleClip = Clip("whoosh");
        game.swaps = new[] { 5, 8, 12 }[p[1]]; game.swapTime = new[] { 0.5f, 0.35f, 0.22f }[p[2]];
        int n = p[0] + 3; float sp = 0.42f;
        Box(gr, "Table", at + V(0, 0.45f, 0), V(0.8f, 0.9f, n * sp + 0.3f), M("CaneRed"));
        var table = Group(gr, "Cups", at + V(0, 0.92f, 0));
        table.localRotation = Quaternion.Euler(0, g > 0 ? -90f : 90f, 0);     // the row of cups runs along the table
        var cups = new List<Transform>();
        for (int k = 0; k < n; k++)
        {
            var b = HB(table, "Cup " + (k + 1), V((k - (n - 1) / 2f) * sp, 0.14f, 0), Vector3.back, V(0.24f, 0.28f, 0.24f), null, 74, k, "Is the ball under this cup?", null);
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
        game.cups = cups.ToArray(); game.ball = ball; game.spacing = sp;
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "START", 75, 0, game);
    }

    static void Lava(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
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
        lava.title = d.name; lava.board = board; lava.sfx = src; lava.sizzleClip = Sfx("sizzle"); lava.finishClip = Clip("ending");
        lava.start = Marker(gr, "Lava start", V(sx, 0.05f, z0 + 0.6f), 0f);
        // stepping stones in the course's layout
        int n = p[0] + 5;
        var movers = new List<Transform>();
        var rng = new System.Random(d.name.Length * 131 + n);
        for (int k = 0; k < n; k++)
        {
            float z = la + 0.45f + k * (lb - la - 0.9f) / (n - 1);
            float x, h;
            switch (p[1])
            {
                case 0: x = k % 2 == 0 ? -0.45f : 0.45f; h = 0.4f + (k % 3) * 0.2f; break;                     // zig-zag
                case 1: x = Mathf.Sin(k * 1.1f) * 0.6f; h = 0.45f; break;                                       // slalom
                case 2: x = (k % 2 == 0 ? -0.2f : 0.2f); h = 0.3f + k * 0.08f; break;                           // a staircase
                default: x = (float)(rng.NextDouble() * 1.1 - 0.55); h = 0.3f + (float)rng.NextDouble() * 0.4f; break;   // scattered
            }
            bool moves = p[2] > 0 && k % 2 == 1 && movers.Count < p[2] * 2;
            var stone = Box(gr, moves ? "Moving stone" : "Stone", V(sx + (moves ? 0f : x), h / 2f, z), V(moves ? 0.5f : 0.55f, h, moves ? 0.5f : 0.55f), M(moves ? "GlowGreen" : k % 2 == 0 ? "Stone" : "CaveRock"));
            if (moves) movers.Add(stone.transform);
        }
        lava.movers = movers.ToArray(); lava.moveAmp = V(0.55f, 0, 0); lava.moveSpeed = 0.9f;
        lava.timeLimit = p[3] == 1 ? Mathf.Round(n * 1.6f + 4f) : 0f;
        Box(gr, "Start step", V(sx, 0.2f, z0 + 0.6f), V(1.6f, 0.4f, 1.0f), M("GlowGreen"));
        Box(gr, "Finish", V(sx, 0.3f, z1 - 0.6f), V(1.6f, 0.6f, 1.0f), M("GlowGold"));
        var bell = HB(gr, "Bell", V(sx, 1.25f, z1 - 0.3f), Vector3.back, V(0.3f, 0.3f, 0.12f), M("Brass"), 76, 0, "Ring the bell!", "<b>RING</b>", 0.08f, true);
        bell.hunt = UB(lava);
        if (p[3] == 1) { var go = HB(gr, "GO", V(sx - 0.5f, 1.0f, z0 + 0.15f), Vector3.forward, V(0.4f, 0.25f, 0.1f), M("GlowGreen"), 83, 0, "Start the clock!", "<b>GO</b>", 0.09f, true); go.hunt = UB(lava); }
    }

    // toss themes: what you throw (material, shape, size), into what
    static readonly Dictionary<string, string[]> TossThemes = new Dictionary<string, string[]>
    {
        { "socks", new[] { "SOCKS", "GemPink", "cap", "THE LAUNDRY BASKET", "LabWhite" } }, { "teabags", new[] { "TEABAGS", "DoxieBrown", "cube", "THE TEAPOT", "Porcelain" } },
        { "fish", new[] { "FISH", "PoolBlue", "cap", "THE BUCKET", "Metal" } }, { "apples", new[] { "APPLES", "GlowRed", "sph", "THE BARREL", "DeskWood" } },
        { "snowballs", new[] { "SNOWBALLS", "Snow", "sph", "THE BUCKET", "GiftBlue" } }, { "balls", new[] { "BALLS", "GlowOrange", "sph", "THE BUCKET", "HeroRed" } },
    };

    static void Toss(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        string[] th; if (!TossThemes.TryGetValue(d.theme, out th)) th = TossThemes["balls"];
        var game = Add<FirBallGame>(gr.gameObject);
        game.mode = 1; game.title = d.name; game.board = board; game.sfx = src; game.scoreClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        int nt = p[0] + 1;
        var goals = new List<Transform>(); var points = new List<int>(); var movers = new List<Transform>();
        float rad = 0.3f;
        for (int t = 0; t < nt; t++)
        {
            // further targets are worth more
            var at = V(sx + (nt == 1 ? 0f : (t % 2 == 0 ? -0.42f : 0.42f)), 0, z1 - 0.8f - (nt - 1 - t) * 1.3f);
            var tg = Group(gr, "Target " + (t + 1), at);
            if (p[3] == 1) movers.Add(tg);
            float lift = p[1] == 1 ? 0.7f : 0f;
            if (p[1] == 2)
            {
                // a hoop on a pole: a ring of little blocks, the goal inside it
                DPrim(PrimitiveType.Cylinder, "Pole", tg, V(0, 0.7f, 0.32f), V(0.05f, 0.7f, 0.05f), M("Metal"));
                for (int k = 0; k < 10; k++) { float a = k * Mathf.PI / 5f; Box(tg, "Hoop", V(Mathf.Cos(a) * rad, 1.4f, Mathf.Sin(a) * rad), V(0.06f, 0.04f, 0.06f), M(th[4])); }
                var gl = Group(tg, "Goal", V(0, 1.3f, 0)); goals.Add(gl);
            }
            else
            {
                if (lift > 0f) Box(tg, "Stool", V(0, lift / 2f, 0), V(0.5f, lift, 0.5f), M("DeskWood"));
                DPrim(PrimitiveType.Cylinder, "Tub", tg, V(0, lift + 0.25f, 0), V(rad * 2f + 0.04f, 0.25f, rad * 2f + 0.04f), M(th[4]));
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4f;
                    var w = Solid(tg, "Tub wall", V(Mathf.Cos(a) * rad, lift + 0.25f, Mathf.Sin(a) * rad), V(0.06f, 0.5f, 0.26f));
                    w.transform.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                }
                DPrim(PrimitiveType.Cylinder, "Tub inside", tg, V(0, lift + 0.49f, 0), V(rad * 2f - 0.06f, 0.005f, rad * 2f - 0.06f), M("Black"));
                var gl = Group(tg, "Goal", V(0, lift + 0.22f, 0)); goals.Add(gl);
            }
            points.Add(t + 1);
            if (nt > 1) { var lab = Text("Points", tg, V(0, (p[1] == 1 ? 0.7f : 0f) + (p[1] == 2 ? 1.75f : 0.75f), 0), Quaternion.identity, V2(0.6f, 0.3f), 0.2f, "<b>" + (t + 1) + "</b>"); lab.color = Color.white; }
        }
        game.goal = goals[0]; game.goals = goals.ToArray(); game.goalPoints = points.ToArray(); game.goalSize = V(rad * 1.6f, 0.42f, rad * 1.6f);
        game.movers = movers.ToArray(); game.moveAmp = V(nt == 1 ? 0.5f : 0.22f, 0, 0); game.moveSpeed = 0.8f;
        float line = z1 - 0.8f - (nt - 1) * 1.3f - (p[4] == 0 ? 2.0f : 3.2f);
        Box(gr, "Throw line", V(sx, 0.012f, line), V(1.6f, 0.005f, 0.06f), M("LabWhite"), false);
        // things to throw, on a little table behind the line
        Box(gr, "Toss table", V(sx, 0.4f, line - 0.6f), V(1.0f, 0.8f, 0.5f), M("TrimDark"));
        var balls = new List<Transform>();
        int nb = p[2] == 0 ? 3 : 5;
        for (int k = 0; k < nb; k++)
        {
            var b = PhysicsBody(gr, th[0].ToLowerInvariant().TrimEnd('s'), V(sx + (k - (nb - 1) / 2f) * 0.19f, 0.92f, line - 0.6f), 0.3f, true, "Pick it up and throw it in " + th[3].ToLowerInvariant());
            if (th[2] == "cube") { b.gameObject.AddComponent<BoxCollider>().size = V(0.12f, 0.06f, 0.12f); Prim(PrimitiveType.Cube, "Thing", b, Vector3.zero, V(0.12f, 0.06f, 0.12f), M(th[1])); }
            else if (th[2] == "cap") { var cc = b.gameObject.AddComponent<CapsuleCollider>(); cc.radius = 0.05f; cc.height = 0.22f; Prim(PrimitiveType.Capsule, "Thing", b, Vector3.zero, V(0.1f, 0.11f, 0.1f), M(th[1])); }
            else { b.gameObject.AddComponent<SphereCollider>().radius = 0.08f; Prim(PrimitiveType.Sphere, "Thing", b, Vector3.zero, Vector3.one * 0.16f, M(th[1])); }
            balls.Add(b);
        }
        game.balls = balls.ToArray(); game.ballSync = new VRCObjectSync[0]; game.ballBodies = balls.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        game.pins = new Transform[0]; game.pinSync = new VRCObjectSync[0]; game.pinBodies = new Rigidbody[0];
        GameButton(gr, "PUT THEM BACK", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "PUT BACK", 90, 0, game);
    }

    static void Gallery(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
        var game = Add<FirWhack>(gr.gameObject);
        game.style = 1; game.slide = V(0, 0, 0.45f); game.slideSpeed = new[] { 1.0f, 1.6f, 2.4f }[p[1]]; game.roundTime = new[] { 20f, 30f, 45f }[p[2]];
        game.title = d.name;
        game.board = board; game.sfx = src; game.hitClip = Sfx("pop"); game.endClip = Clip("ending");
        string mat = theme == "aliens" ? "AlienGlow" : theme == "ghosts" ? "GlowGhost" : theme == "ducks" ? "GlowYellow" : "Metal";
        // a booth along the wall: a counter at the front, targets on a rail behind it
        Box(gr, "Booth counter", V(sx - g * 0.45f, 0.5f, (z0 + z1) / 2f), V(0.3f, 1.0f, z1 - z0 - 2.2f), M("CaneRed"));
        Box(gr, "Booth rail", V(sx + g * 0.3f, 1.05f, (z0 + z1) / 2f), V(0.06f, 0.06f, z1 - z0 - 2.4f), M("Brass"), false);
        Box(gr, "Booth back", V(sx + g * 0.75f, 1.5f, (z0 + z1) / 2f), V(0.05f, 2.2f, z1 - z0 - 2.2f), M("NightSky"), false);
        var targets = new List<Transform>(); var pts = new List<int>();
        int n = p[0] + 3;
        for (int k = 0; k < n; k++)
        {
            bool decoy = p[3] > 0 && (k == 1 || (p[3] == 2 && k == n - 2));
            var at = V(sx + g * 0.3f, k % 2 == 0 ? 1.3f : 1.55f, z0 + 1.6f + k * (z1 - z0 - 3.2f) / (n - 1));
            var b = HB(gr, (decoy ? "Skeleton " : "Target ") + (k + 1), at, V(-g, 0, 0), V(0.3f, 0.36f, 0.12f), null, 71, k, decoy ? "Don't hit the skeleton!" : "Hit it!", null);
            b.hunt = UB(game);
            var fr = b.transform.Find("Front");
            if (decoy)
            {
                // a friendly skeleton waving a sign: hitting him costs you
                Prim(PrimitiveType.Sphere, "Skull", fr, V(0, 0.06f, 0), V(0.22f, 0.24f, 0.12f), M("BoneWhite"));
                foreach (float e in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", fr, V(e * 0.05f, 0.08f, -0.06f), V(0.06f, 0.06f, 0.02f), M("Black"));
                Prim(PrimitiveType.Cube, "No sign", fr, V(0, -0.14f, -0.02f), V(0.26f, 0.08f, 0.02f), M("GlowRed"));
            }
            else if (theme == "cans") { Prim(PrimitiveType.Cylinder, "Can", fr, Vector3.zero, V(0.18f, 0.14f, 0.18f), M(k % 2 == 0 ? "Metal" : "GlowRed")); }
            else
            {
                Prim(PrimitiveType.Sphere, "Body", fr, Vector3.zero, V(0.3f, 0.3f, 0.12f), M(mat));
                foreach (float e in new[] { -1f, 1f }) Prim(PrimitiveType.Sphere, "Eye", fr, V(e * 0.06f, 0.05f, -0.06f), V(0.06f, 0.06f, 0.02f), M("Black"));
            }
            targets.Add(b.transform); pts.Add(decoy ? -2 : 1);
        }
        game.moles = targets.ToArray(); game.points = pts.ToArray();
        GameButton(gr, "START", V(g * (hw - 0.12f), 1.9f, z0 + 0.4f), V(-g, 0, 0), "START", 70, 0, game);
    }

    static readonly string[] PairMats = { "GlowRed", "GiftBlue", "GlowGreen", "GlowGold", "GemPurple", "GemPink", "GlowOrange", "Black" };

    static void Pairs(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
        var at = V(sx, 0, hd - 2.8f);
        var game = Add<FirPairs>(gr.gameObject);
        game.title = d.name;
        game.board = board; game.sfx = src; game.flipClip = Clip("switch"); game.matchClip = Sfx("ding"); game.missClip = Sfx("pop"); game.doneClip = Clip("ending");
        int n = new[] { 6, 8, 12, 16 }[p[0]], cols = new[] { 2, 2, 3, 4 }[p[0]], rows = n / cols, kinds = n / 2;
        game.kinds = kinds; game.flipBack = new[] { 1.4f, 0.9f, 0.5f }[p[1]];
        game.turnLimit = p[2] == 1 ? kinds + kinds / 2 + 2 : 0; game.peek = p[3] == 1 ? 2.5f : 0f;
        Box(gr, "Pairs table", at + V(0, 0.42f, 0), V(1.2f, 0.84f, 2.2f), M("GiftGreen"));
        float pitch = Mathf.Min(1.1f / cols, 2.1f / rows), ts = pitch * 0.82f;
        var covers = new List<GameObject>(); var syms = new List<GameObject>();
        for (int i = 0; i < n; i++)
        {
            var pos = at + V((i % cols - (cols - 1) / 2f) * pitch, 0.87f, (i / cols - (rows - 1) / 2f) * pitch);
            var b = HB(gr, "Tile " + (i + 1), pos, Vector3.up, V(ts, ts, 0.04f), null, 79, i, "Turn it over", null);
            b.hunt = UB(game);
            var fr = b.transform.Find("Front");
            var cover = Group(fr, "Back", Vector3.zero);
            Prim(PrimitiveType.Cube, "Tile back", cover, Vector3.zero, V(ts - 0.02f, ts - 0.02f, 0.03f), M("Board"));
            Prim(PrimitiveType.Sphere, "Mark", cover, V(0, 0, -0.016f), V(ts * 0.27f, ts * 0.27f, 0.01f), M("BoneWhite"));
            covers.Add(cover.gameObject);
            for (int sy = 0; sy < kinds; sy++)
            {
                var face = Group(fr, "Face " + sy, Vector3.zero);
                Prim(PrimitiveType.Cube, "Tile face", face, Vector3.zero, V(ts - 0.02f, ts - 0.02f, 0.03f), M("LabWhite"));
                if (theme == "socks") Prim(PrimitiveType.Capsule, "Sock", face, V(0, 0, -0.02f), V(ts * 0.27f, ts * 0.34f, 0.02f), M(PairMats[sy]));
                else Prim(sy % 2 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube, "Symbol", face, V(0, 0, -0.02f), V(ts * 0.45f, ts * 0.45f, 0.01f), M(PairMats[sy]));
                syms.Add(face.gameObject);
            }
        }
        game.covers = covers.ToArray(); game.symbols = syms.ToArray();
        GameButton(gr, "SHUFFLE", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "SHUFFLE", 81, 0, game);
    }

    static void Stack(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
        var host = Group(gr, "Stack floor", V(sx, 0, 0));
        var game = Add<FirStack>(host.gameObject);
        string mat = theme == "plates" ? "Porcelain" : theme == "bricks" ? "Brick" : theme == "crates" ? "DeskWood" : theme == "planks" ? "DeskWood" : theme == "blocks" ? "GiftBlue" : "Cardboard";
        game.title = d.name;
        game.board = board; game.sfx = src; game.recordClip = Sfx("ding"); game.resetClip = Clip("whoosh");
        int n = new[] { 5, 6, 8, 10 }[p[0]];
        var size = new[] { V(0.24f, 0.2f, 0.24f), V(0.3f, 0.05f, 0.3f), V(0.45f, 0.08f, 0.12f), V(0.16f, 0.32f, 0.16f), V(0.15f, 0.15f, 0.15f) }[p[1]];
        bool flat = p[1] == 1;
        game.zoneRadius = p[3] == 0 ? 0.75f : 0.4f;
        Box(gr, "Build here", V(sx, 0.012f, 0), V(game.zoneRadius * 1.6f, 0.005f, game.zoneRadius * 1.6f), M("GlowGold"), false);
        if (p[2] > 0)
        {
            game.target = Mathf.Round(n * size.y * new[] { 0f, 0.5f, 0.65f, 0.8f }[p[2]] * 10f) / 10f;
            if (game.target < 0.1f) game.target = 0.1f;
            // a pole with a gold band at the height to reach
            DPrim(PrimitiveType.Cylinder, "Height pole", gr, V(sx + 0.75f * (g > 0 ? 1f : -1f), game.target / 2f + 0.1f, 0), V(0.04f, game.target / 2f + 0.1f, 0.04f), M("Metal"));
            Box(gr, "Gold line", V(sx + 0.75f * (g > 0 ? 1f : -1f), game.target, 0), V(0.2f, 0.03f, 0.2f), M("GlowGold"), false);
        }
        Box(gr, "Block shelf", V(sx, 0.35f, z1 - 1.0f), V(1.4f, 0.7f, 0.6f), M("TrimDark"));
        var blocks = new List<Transform>();
        int perRow = Mathf.Min(5, Mathf.FloorToInt(1.3f / (size.x + 0.06f)));
        for (int k = 0; k < n; k++)
        {
            float bx = (k % perRow - (perRow - 1) / 2f) * (size.x + 0.06f);
            var b = PhysicsBody(gr, "Block", V(sx + bx, 0.72f + size.y / 2f + (k / perRow) * (size.y + 0.01f), z1 - 1.0f), 0.8f, true, "Pick it up and stack it");
            b.gameObject.AddComponent<BoxCollider>().size = size;
            if (flat) Prim(PrimitiveType.Cylinder, "Plate", b, Vector3.zero, V(0.3f, 0.025f, 0.3f), M(mat));
            else Prim(PrimitiveType.Cube, "Block", b, Vector3.zero, size, M(k % 3 == 0 && theme == "blocks" ? "GlowRed" : mat));
            blocks.Add(b);
        }
        game.blocks = blocks.ToArray(); game.bodies = blocks.Select(b => b.GetComponent<Rigidbody>()).ToArray();
        game.pickups = blocks.Select(b => (VRC.SDKBase.VRC_Pickup)b.GetComponent<VRCPickup>()).ToArray(); game.blockHalf = size.y / 2f;
        GameButton(gr, "PUT THEM BACK", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "PUT BACK", 82, 0, game);
    }

    static void Reaction(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirReaction>(gr.gameObject);
        game.title = d.name;
        game.board = board; game.sfx = src; game.goClip = Sfx("ding"); game.tooSoonClip = Clip("wrong"); game.doneClip = Clip("switch");
        game.rounds = new[] { 1, 3, 5 }[p[1]];
        if (p[2] == 0) { game.waitMin = 1.2f; game.waitMax = 2.5f; } else { game.waitMin = 2f; game.waitMax = 5f; }
        int n = p[0] + 1;
        Box(gr, "Pedestal", at + V(0, 0.5f, 0), V(0.6f, 1.0f, 0.5f + 0.45f * (n - 1)), M("Black"));
        var reds = new List<GameObject>(); var greens = new List<GameObject>();
        for (int k = 0; k < n; k++)
        {
            float lz = (k - (n - 1) / 2f) * 0.45f;
            var lamp = at + V(0, 1.9f, lz);
            DPrim(PrimitiveType.Sphere, "Lamp off", gr, lamp, Vector3.one * 0.3f, M("MansionIron"));
            var red = Group(gr, "Red light", lamp); Prim(PrimitiveType.Sphere, "Red", red, Vector3.zero, Vector3.one * 0.32f, M("GlowRed"));
            var green = Group(gr, "Green light", lamp); Prim(PrimitiveType.Sphere, "Green", green, Vector3.zero, Vector3.one * 0.32f, M("GlowGreen"));
            DPrim(PrimitiveType.Cylinder, "Lamp post", gr, at + V(0, 1.4f, lz), V(0.05f, 0.4f, 0.05f), M("Metal"));
            reds.Add(red.gameObject); greens.Add(green.gameObject);
            var b = HB(gr, n == 1 ? "Big button" : "Button " + (k + 1), at + V(0, 1.05f, lz), Vector3.up, V(0.32f, 0.32f, 0.1f), M("GlowRed"), 77, k, n == 1 ? "Press! (then wait for green)" : "Press when its lamp goes green", "<b>PRESS</b>", 0.08f, true);
            b.hunt = UB(game);
        }
        game.reds = reds.ToArray(); game.greens = greens.ToArray();
        if (p[3] == 1)
        {
            var y = Group(gr, "Yellow fake-out", at + V(0, 2.3f, 0)); Prim(PrimitiveType.Sphere, "Yellow", y, Vector3.zero, Vector3.one * 0.24f, M("GlowYellow"));
            game.yellow = y.gameObject;
        }
    }

    static void LightsOut(Transform gr, MDesign d, float sx, float z0, float z1, int g, float hw, float hd, TextMeshPro board, AudioSource src)
    {
        var p = d.p; string theme = d.theme;
        var game = Add<FirLightsOut>(gr.gameObject);
        int n = p[0] + 3;
        game.title = d.name; game.board = board; game.sfx = src; game.pressClip = Clip("switch"); game.doneClip = Clip("ending");
        game.size = n; game.pattern = p[1]; game.wrap = p[2] == 1;
        game.scramble = Mathf.Min(n * n - 1, new[] { n - 1, n + 1, n * 2 }[p[3]]);
        string litMat = theme == "candles" ? "GlowFlame" : theme == "stars" ? "GemWhite" : "GlowGold";
        // a panel of lamps on the side wall, the room's middle
        float pitch = 1.3f / n, cz = 1.4f, cy = 1.45f;
        var wallX = g * (hw - 0.1f);
        Box(gr, "Lamp panel", V(wallX, cy, cz), V(0.06f, 1.45f, 1.45f), M("Black"), false);
        var lit = new List<GameObject>();
        for (int i = 0; i < n * n; i++)
        {
            int cx = i % n, cyi = i / n;
            var pos = V(wallX - g * 0.06f, cy + ((n - 1) / 2f - cyi) * pitch, cz + (cx - (n - 1) / 2f) * pitch * -g);
            var b = HB(gr, "Lamp " + (i + 1), pos, V(-g, 0, 0), V(pitch * 0.8f, pitch * 0.8f, 0.05f), M("MansionIron"), 86, i, "Press the lamp", null);
            b.hunt = UB(game);
            var on = Group(b.transform.Find("Front"), "Lit", Vector3.zero);
            Prim(theme == "stars" || theme == "candles" ? PrimitiveType.Sphere : PrimitiveType.Cube, "Glow", on, V(0, 0, -0.03f), V(pitch * 0.6f, pitch * 0.6f, 0.02f), M(litMat));
            lit.Add(on.gameObject);
        }
        game.lit = lit.ToArray();
        GameButton(gr, "NEW PUZZLE", V(g * (hw - 0.12f), 1.9f, z0 + 1.3f), V(-g, 0, 0), "NEW PUZZLE", 87, 0, game);
    }

    static void CodeBreaker(Transform gr, MDesign d, float sx, float hd, int g, float hw, TextMeshPro board, AudioSource src)
    {
        var p = d.p;
        var at = V(sx, 0, hd - 2.6f);
        var game = Add<FirCodeBreaker>(gr.gameObject);
        int slots = p[0] + 3, colours = slots + p[1];   // (never fewer colours than pegs, so a code with no repeats exists)
        game.title = d.name; game.board = board; game.sfx = src; game.clickClip = Clip("switch"); game.winClip = Clip("ending"); game.loseClip = Clip("wrong");
        game.slots = slots; game.colours = colours; game.guesses = new[] { 6, 8, 10 }[p[2]]; game.repeats = p[3] == 1;
        string[] mats = { "GlowRed", "GiftBlue", "GlowGreen", "GlowGold", "GemPurple", "GemPink", "GlowOrange" };
        game.colourHex = new[] { "#ff5050", "#5090ff", "#60e060", "#ffd040", "#c070ff", "#ff80c0", "#ff9030" };
        Box(gr, "Code desk", at + V(0, 0.45f, 0), V(0.9f, 0.9f, slots * 0.36f + 0.3f), M("DeskWood"));
        var pegs = new List<GameObject>();
        for (int s = 0; s < slots; s++)
        {
            var b = HB(gr, "Peg " + (s + 1), at + V(0, 1.0f, (s - (slots - 1) / 2f) * 0.36f * -g), Vector3.up, V(0.26f, 0.26f, 0.08f), M("TrimDark"), 84, s, "Change this peg's colour", null);
            b.hunt = UB(game);
            var fr = b.transform.Find("Front");
            for (int c = 0; c < colours; c++)
            {
                var face = Group(fr, "Colour " + c, Vector3.zero);
                Prim(PrimitiveType.Sphere, "Peg", face, V(0, 0, -0.05f), V(0.2f, 0.2f, 0.12f), M(mats[c]));
                pegs.Add(face.gameObject);
            }
        }
        game.pegs = pegs.ToArray();
        GameButton(gr, "TRY IT", V(g * (hw - 0.12f), 1.9f, -hd + 2.1f), V(-g, 0, 0), "TRY IT", 85, 0, game, "GlowGreen");
        GameButton(gr, "NEW CODE", V(g * (hw - 0.12f), 1.5f, -hd + 2.1f), V(-g, 0, 0), "NEW CODE", 88, 0, game);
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
