"""Writes Assets/FirHorror/Data/mansion.txt from rooms.py (Rattlebone Manor). Also read by tools/make_voices.py --mansion.

  L|level title|floor y|corridor wall|corridor floor
  R|N or S|title|sub|style|wall|floor|accent                         a room, west to east along its side
  S|N or S|after|opens|title|sub|style|wall|floor|accent|mech|label  a secret room after room `after`, opening from the room to its w/e
  X|title|sub|style|wall|floor|accent|mech|label                     the secret-secret room (behind the attic's north secret room)
  H|name|hex|act|voice|line                                         the room's skeleton host
  G|name|kind|shape|sx,sy,sz|mat|amount|lift|voice|line             one of its gags
  C|code                                                            the Bone Vault's keypad code
The n-th R/S/X line's clips are Mansion/mn_{n:03}h (host), mn_{n:03}g0 and g1 (gags).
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
        n += 1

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
    rows.append("C|" + m.VAULT_CODE)
    open(OUT, "w", encoding="utf-8").write("\n".join(rows) + "\n")
    print(rooms, "rooms and", n - rooms, "secret rooms ->", os.path.relpath(OUT))


if __name__ == "__main__":
    main()
