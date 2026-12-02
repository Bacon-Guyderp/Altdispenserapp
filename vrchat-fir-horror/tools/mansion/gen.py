"""Writes Assets/FirHorror/Data/mansion.txt from rooms.py (Rattlebone Manor). Also read by tools/make_voices.py --mansion.

  L|level title|floor y|corridor wall|corridor floor
  R|N or S|title|sub|style|wall|floor|accent                         a room, west to east along its side
  S|N or S|after|opens|title|sub|style|wall|floor|accent|mech|label  a secret room after room `after`, opening from the room to its w/e
  X|title|sub|style|wall|floor|accent|mech|label                     the secret-secret room (behind the attic's north secret room)
  H|name|hex|act|voice|line                                         the room's skeleton host
  G|name|kind|shape|sx,sy,sz|mat|amount|lift|voice|line             one of its gags
  E|name|hex|act|voice|line                                         one of the room's other two skeletons (tools/mansion/extras/*.txt)
  C|code                                                            the Bone Vault's keypad code
  B|name|x|z                                                        a wing: the levels after it belong to it, built at (x, 0, z)
The wings come from tools/mansion/wings/*.txt (see WINGS below for their format).
The n-th R/S/X line's clips are Mansion/mn_{n:03}h (host), mn_{n:03}g0 and g1 (gags), and mn_{n:03}x0 and x1 (the other two).
"""
import importlib.util, os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, "..", "..", "Assets", "FirHorror")
OUT = os.path.join(ASSETS, "Data", "mansion.txt")
HEX = ["#ffcc80", "#90caf9", "#a5d6a7", "#f48fb1", "#ce93d8", "#fff59d", "#80cbc4", "#bcaaa4", "#ffab91", "#b0bec5", "#e6ee9c", "#81d4fa", "#ef9a9a", "#c5e1a5"]
SIZE = {"cube": "0.8,0.8,0.8", "sph": "0.7,0.7,0.7", "cyl": "0.6,0.5,0.6", "cap": "0.5,1,0.5"}
AMOUNT = {"pop": "1.5", "drop": "2.2", "slide": "2.4", "fly": "2.6"}
KINDS = {"pop", "spin", "drop", "shake", "slide", "fly", "grow", "flip"}
VOICES = {"F1s", "M2s", "M3s", "M2n", "M2g", "F1k", "M3k", "M2o", "F1o"}
TEX = {"damask", "stripe", "panel", "parquet", "checker", "stone", "roof", "carpet", "wood", "brick", "concrete", "metal"}
STYLES = {"shelves", "garden", "machines", "water", "stage", "dining", "crates", "pillars", "lab", "beach", "snow", "cave", "party",
          "office", "library", "arcade", "space", "ruins", "farm", "neon", "bones", "bedroom"}
MECHS = {"bookcase", "painting", "grandfather clock", "mirror", "candlestick", "fireplace", "suit of armour", "keypad"}
BANNED = re.compile(r"\b(trees?|fir|firs|pine|pines|christmas|xmas|evergreen|spruce|conifer)\b", re.I)


def load():
    spec = importlib.util.spec_from_file_location("rooms", os.path.join(HERE, "rooms.py"))
    m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m); return m


def mats():
    src = open(os.path.join(ASSETS, "Editor", "FirCheckBuilder.cs"), encoding="utf-8").read()
    return set(re.findall(r'\bA\("([A-Za-z0-9]+)"', src))


def check_surface(s, what):
    tex, _, tint = s.partition(":")
    assert tex in TEX and re.fullmatch(r"#[0-9a-fA-F]{6}", tint), what + ": bad surface " + s


def main():
    m, known = load(), mats()
    rows = ["# Rattlebone Manor, written by tools/mansion/gen.py from tools/mansion/rooms.py. Do not edit by hand."]
    names, titles, k, n = set(), set(), 0, 0

    def room(head, r):
        nonlocal k, n
        title, sub, style, wall, floor, accent = r[:6]
        host, gags = r[-2], r[-1]
        assert title not in titles, title; titles.add(title)
        assert style in STYLES, title + ": style " + style
        check_surface(wall, title); check_surface(floor, title)
        assert accent in known, title + ": material " + accent
        for text in (title, sub, host[0], host[3]) + tuple(g[0] for g in gags) + tuple(g[5] for g in gags):
            assert not BANNED.search(text), title + ": no trees, please: " + text
            assert "|" not in text, text
        name, act, voice, line = host
        assert name not in names, name; names.add(name)
        assert 0 <= act <= 32 and voice in VOICES, title
        assert len(gags) == 2, title
        rows.append(head)
        rows.append("|".join(["H", name, HEX[k % len(HEX)], str(act), voice, line])); k += 1
        for gname, kind, shape, mat, gvoice, gline in gags:
            assert kind in KINDS and shape in SIZE and mat in known and gvoice in VOICES, title + ": " + gname
            lift = "0" if kind in ("pop", "drop", "slide", "fly") else "1"
            rows.append("|".join(["G", gname, kind, shape, SIZE[shape], mat, AMOUNT.get(kind, "2"), lift, gvoice, gline]))
        ex = EXTRAS.get(title)
        assert ex is not None and len(ex) == 2, title + ": needs two more skeletons in tools/mansion/extras (has " + str(len(ex or [])) + ")"
        for i, (role, evoice, eline) in enumerate(ex):
            assert evoice in VOICES and "|" not in eline and not BANNED.search(eline) and not BANNED.search(role), title + ": " + role
            ename = next(role + " " + b for b in BONES[(k * 7 + i * 13) % len(BONES):] + BONES if role + " " + b not in names)
            names.add(ename)
            rows.append("|".join(["E", ename, HEX[(k * 5 + i * 3 + 1) % len(HEX)], str(EXTRA_ACTS[(k * 2 + i) % len(EXTRA_ACTS)]), evoice, eline]))
        used.add(title)
        n += 1

    load_extras()
    used = set()
    rooms = 0
    for title, y, cwall, cfloor, north, south, sn, ss in m.LEVELS:
        check_surface(cwall, title); check_surface(cfloor, title)
        rows.append("|".join(["L", title, str(y), cwall, cfloor]))
        for side, rs, sec in (("N", north, sn), ("S", south, ss)):
            assert len(rs) == 7, title + " " + side
            for r in rs:
                room("|".join(["R", side] + list(r[:6])), r); rooms += 1
            after, opens, s = sec
            assert 0 <= after < 6 and opens in ("w", "e"), title
            mech, label = s[6]
            assert mech in MECHS, s[0]
            room("|".join(["S", side, str(after), opens] + list(s[:6]) + [mech, label]), s)
    s = m.SUPER
    room("|".join(["X"] + list(s[:6]) + list(s[6])), s)
    wr, ws = wings(room, rows)
    rooms += wr
    rows.append("C|" + m.VAULT_CODE)
    left = set(EXTRAS) - used
    assert not left, "extras for rooms that don't exist: " + ", ".join(sorted(left))
    open(OUT, "w", encoding="utf-8").write("\n".join(rows) + "\n")
    print(rooms, "rooms and", n - rooms, "secret rooms ->", os.path.relpath(OUT))


# ----------------------------------------------------------------------------------------------------- the other skeletons
# Every room has its host and two more skeletons. tools/mansion/extras/*.txt:
#   @ ROOM TITLE
#   role | voice | line        (twice). Each gets a bone for a surname ("Guest Ulna"), a colour and a routine.
EXTRAS = {}
BONES = ["Ulna", "Radius", "Femur", "Tibia", "Fibula", "Patella", "Sternum", "Clavicle", "Scapula", "Humerus", "Pelvis", "Sacrum",
         "Coccyx", "Mandible", "Maxilla", "Vomer", "Hyoid", "Atlas", "Axis", "Talus", "Cuboid", "Ilium", "Ischium", "Pubis",
         "Carpal", "Tarsal", "Phalanx", "Rib", "Vertebra", "Skull", "Jawbone", "Knuckle", "Kneecap", "Shinbone", "Thighbone",
         "Wishbone", "Funnybone", "Backbone", "Cheekbone", "Collarbone", "Anklebone", "Hipbone", "Breastbone", "Elbow", "Heel",
         "Toe", "Thumb", "Pinkie", "Molar", "Incisor", "Canine", "Lumbar", "Thoracic", "Cervical", "Cranium", "Zygoma",
         "Malleus", "Incus", "Stapes", "Lacrimal", "Nasal", "Palatine", "Ethmoid", "Sphenoid", "Temporal", "Parietal",
         "Occipital", "Frontal", "Hamate", "Lunate", "Trapezium", "Pisiform", "Scaphoid", "Capitate", "Navicular", "Cuneiform"]
EXTRA_ACTS = [18, 23, 28, 31, 4, 8, 13, 16, 20, 22, 25, 27, 29, 30, 32, 1, 3, 5, 9, 10, 11, 12, 14, 15, 17, 19, 21, 24, 26, 0, 2, 6]


def load_extras():
    import glob
    EXTRAS.clear()
    for path in sorted(glob.glob(os.path.join(HERE, "extras", "*.txt"))):
        cur = None
        for ln, raw in enumerate(open(path, encoding="utf-8"), 1):
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            where = os.path.basename(path) + ":" + str(ln)
            if line.startswith("@ "):
                cur = line[2:].strip()
                assert cur not in EXTRAS, where + ": " + cur + " twice"
                EXTRAS[cur] = []
                continue
            f = [x.strip() for x in line.split(" | ")]
            assert cur is not None and len(f) == 3, where + ": " + line
            EXTRAS[cur].append(tuple(f))


# ----------------------------------------------------------------------------------------------------------- the wings
# tools/mansion/wings/*.txt, read in name order. One thing per line, fields split by " | ":
#   WING name | x | z                            a new building (its ground floor is at y 0, then every 5 m up)
#   FLOOR title | corridor wall | corridor floor  a floor of it: 12 rooms, each followed by its own secret room
#   R TITLE | sub | style | accent                 a room   (walls and floors are picked from WALLS / FLOORS)
#   S TITLE | sub | style | accent                 the secret room behind the room before it (the way in is picked from MECHS)
#   H Name | voice | line                          the host (its routine is picked from ACTS)
#   G name | kind | shape | material | line [| voice]   a gag (spoken by the narrator unless a voice is given)
# A floor's first six room-and-secret pairs go along its north side, the next six along the south.
WALLS = ["damask:#f4ead8", "stripe:#d8e8f8", "panel:#c8a070", "damask:#e0d0f0", "stripe:#f0e0c8", "panel:#a08060", "damask:#d8f0d8",
         "stripe:#f8d8d8", "brick:#d8c8b8", "damask:#f0f0c8", "stripe:#e0e0e0", "panel:#b89878", "damask:#f8e0c8", "stripe:#d0f0e8",
         "concrete:#e0dcd0", "damask:#e8d8e0"]
SECRET_WALLS = ["damask:#8a6a5a", "panel:#705848", "stripe:#6a6a8a", "brick:#9a7a6a", "damask:#6a5a7a", "panel:#5a4a3a", "stone:#9a9488"]
FLOORS = ["parquet:#ffffff", "carpet:#7a3030", "checker:#ffffff", "wood:#d8c0a0", "carpet:#3a5a8a", "parquet:#f0d8b8", "carpet:#4a6a4a",
          "stone:#b0aca4", "carpet:#6a4a7a", "wood:#c8a888"]
ACTS = [26, 15, 21, 4, 9, 16, 10, 24, 1, 5, 20, 27, 30, 13, 22, 18, 25, 3, 11, 28, 23, 31, 8, 17, 29, 12, 2, 32, 14, 0, 6, 19]
MECH_LABELS = {
    "bookcase": ["an odd red book", "the one book with no dust on it", "a book called 'definitely not a lever'", "a book that's upside down"],
    "painting": ["the portrait's eyes", "a painting that's hanging a bit crooked", "the painted skeleton's wink"],
    "grandfather clock": ["the clock at midnight", "a clock that ticks backwards", "the clock's thirteenth hour"],
    "mirror": ["a smudge on the mirror", "a mirror that reflects the wrong room", "your reflection, waving first"],
    "candlestick": ["a candlestick that doesn't quite sit straight", "a candle that never melts", "the wobbly candlestick"],
    "fireplace": ["a loose brick in the chimney breast", "a brick with a tiny skull on it", "the one warm brick"],
    "suit of armour": ["the armour's raised visor", "the armour's visor (it's slightly open)", "a suit of armour that just sneezed"],
    "keypad": ["the year it all began (the founder's portrait knows)"],
}
MECH_ORDER = ["bookcase", "painting", "grandfather clock", "mirror", "candlestick", "fireplace", "suit of armour", "bookcase", "painting",
              "mirror", "keypad", "fireplace", "candlestick", "grandfather clock", "suit of armour"]


def wings(room, rows):
    import glob
    st = {"nr": 0, "ns": 0, "k": 0}

    def flush(level):
        if level is None:
            return
        rs = level["rooms"]
        assert len(rs) == 24, level["where"] + ": " + level["title"] + " has " + str(len(rs)) + " rooms, not 24"
        for i, e in enumerate(rs):
            assert e["kind"] == ("R" if i % 2 == 0 else "S"), e["where"] + ": rooms and secret rooms must alternate (R, S, R, S...)"
            assert e["host"] is not None and len(e["gags"]) == 2, e["where"] + ": " + e["f"][0] + " needs a host and two gags"
        for side_i, side in enumerate(("N", "S")):
            for count, e in enumerate(rs[side_i * 12:(side_i + 1) * 12]):
                k = st["k"]
                title, sub, style, accent = e["f"]
                if level["tribute"]:
                    sub = sub + " (an unofficial fan tribute; not affiliated)"
                h = e["host"]
                host = (h[0], ACTS[k % len(ACTS)], h[1], h[2])
                gags = [(g[0], g[1], g[2], g[3], g[5] if len(g) == 6 else "M2n", g[4]) for g in e["gags"]]
                if e["kind"] == "R":
                    wall, floor = WALLS[(k * 7 + side_i) % len(WALLS)], FLOORS[(k * 3 + side_i) % len(FLOORS)]
                    r = (title, sub, style, wall, floor, accent, host, gags)
                    room("|".join(["R", side] + list(r[:6])), r); st["nr"] += 1
                else:
                    ns = st["ns"]
                    mech = MECH_ORDER[ns % len(MECH_ORDER)]
                    label = MECH_LABELS[mech][(ns // len(MECH_ORDER)) % len(MECH_LABELS[mech])]
                    wall, floor = SECRET_WALLS[ns % len(SECRET_WALLS)], FLOORS[(ns * 7 + 3) % len(FLOORS)]
                    r = (title, sub, style, wall, floor, accent, (mech, label), host, gags)
                    room("|".join(["S", side, str(count - 1), "w"] + list(r[:6]) + [mech, label]), r); st["ns"] += 1
                st["k"] += 1

    y, tribute = 0.0, False   # a wing can carry on into the next file
    for path in sorted(glob.glob(os.path.join(HERE, "wings", "*.txt"))):
        level = None
        for ln, raw in enumerate(open(path, encoding="utf-8"), 1):
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            tag, _, rest = line.partition(" ")
            f = [x.strip() for x in rest.split(" | ")]
            where = os.path.basename(path) + ":" + str(ln)
            if tag == "WING":
                flush(level); level = None
                rows.append("|".join(["B", f[0], f[1], f[2]])); y = 0.0; tribute = "TRIBUTE" in f[0]
            elif tag == "FLOOR":
                flush(level)
                check_surface(f[1], where); check_surface(f[2], where)
                rows.append("|".join(["L", f[0], str(y), f[1], f[2]])); y += 5.0
                level = {"rooms": [], "where": where, "title": f[0], "tribute": tribute}
            elif tag in ("R", "S"):
                assert len(f) == 4, where + ": " + line
                level["rooms"].append({"kind": tag, "f": f, "host": None, "gags": [], "where": where})
            elif tag == "H":
                assert len(f) == 3, where + ": " + line
                level["rooms"][-1]["host"] = f
            elif tag == "G":
                assert len(f) in (5, 6), where + ": " + line
                level["rooms"][-1]["gags"].append(f)
            else:
                raise AssertionError(where + ": what's " + tag + "?")
        flush(level)
    return st["nr"], st["ns"]


if __name__ == "__main__":
    main()
