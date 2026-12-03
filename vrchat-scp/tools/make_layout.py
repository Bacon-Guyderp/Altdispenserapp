"""Site-19-style facility layout for the SCP Foundation VRChat world.

Writes:
  Assets/SCPFoundation/Data/layout.json     read by the Unity builder (SCP > Build Facility)
  Assets/SCPFoundation/Textures/FacilityMap.png   the wall map shown in the world
  layout.png                                 the same plan with labels, for the README

Everything in the world comes from this file: rooms (floor plan rectangles), the
openings between them (archways, doors, checkpoints, cell doors, windows), the
contained SCPs and their cells, props (desks, consoles, keycards, items, boards)
and the navigation graph the breached SCPs walk along. It also checks the plan:
every opening has to sit on the shared edge of exactly two rooms, every door
level is valid, and every room must be reachable on the nav graph.

  python make_layout.py
"""
import json, math, os, sys
from collections import deque

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
ASSETS = os.path.join(PROJECT, "Assets", "SCPFoundation")

rooms, openings, props, scps = [], [], [], []
room_index = {}


# ------------------------------------------------------------------ helpers

def room(rid, name, zone, x0, z0, x1, z1, h=3.2, style=None, y=0.0):
    """A rectangular room. y = floor height (0 = ground floor; upper floors are reached by stairs)."""
    r = dict(id=rid, name=name, zone=zone, x0=x0, z0=z0, x1=x1, z1=z1, h=h, y=y, style=style or zone)
    room_index[rid] = len(rooms)
    rooms.append(r)
    return r


def opening(x, z, kind="door", width=1.6, level=0, scp="", name="", height=0.0, y=0.0):
    """kind: arch | door | checkpoint | cell | bars | window. level: keycard level needed (0 = none)."""
    if height == 0.0:
        height = {"window": 1.2, "arch": 2.9, "checkpoint": 2.8, "cell": 2.8}.get(kind, 2.4)
    o = dict(id=len(openings), x=x, z=z, y=y, kind=kind, width=width, height=height, level=level,
             scp=scp, name=name, axis="", a=-1, b=-1)
    openings.append(o)
    return o


def prop(type_, x, z, rot=0, **kw):
    p = dict(type=type_, x=x, z=z, y=kw.pop("y", 0.0), rot=rot, w=kw.pop("w", 0.0), h=kw.pop("h", 0.0),
             d=kw.pop("d", 0.0), level=kw.pop("level", 0), text=kw.pop("text", ""), item=kw.pop("item", ""),
             scp=kw.pop("scp", ""), buttons=kw.pop("buttons", []))
    if kw:
        raise ValueError(f"unknown prop args {kw}")
    props.append(p)
    return p


def btn(label, target, evt, level=0):
    return dict(label=label, target=target, evt=evt, level=level)


def rect_center(rid):
    r = rooms[room_index[rid]]
    return (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2


# Viewing directions (prop "rot" = the way you face when you look at the prop).
N, E, S, W = 0, 90, 180, -90

# ------------------------------------------------------------------ Entrance Zone (first area: department offices)

room("lobby", "Entrance Zone Lobby", "EZ", -12, 0, 12, 14, h=4.5)
room("ez_hall", "Entrance Zone Hallway", "EZ", -2, 14, 2, 46, h=3.4)
opening(0, 14, "arch", width=4)

offices_w = [("admin", "Administration / Site Director", 14, 22, 3),
             ("research", "Research Department", 22, 30, 0),
             ("medical", "Medical Department", 30, 38, 0),
             ("ethics", "Ethics Committee", 38, 46, 0)]
offices_e = [("security", "Security Department", 14, 22, 0),
             ("mtf", "Mobile Task Force Command", 22, 30, 0),
             ("engineering", "Containment Engineering", 30, 38, 0),
             ("archives", "Archives / RAISA", 38, 46, 0)]
for rid, name, z0, z1, lvl in offices_w:
    room(rid, name, "EZ", -14, z0, -2, z1, h=3.2, style="OFFICE")
    opening(-2, (z0 + z1) / 2, "door", level=lvl, name=name)
for rid, name, z0, z1, lvl in offices_e:
    x1 = 10 if rid == "security" else 14
    room(rid, name, "EZ", 2, z0, x1, z1, h=3.2, style="OFFICE")
    opening(2, (z0 + z1) / 2, "door", level=lvl, name=name)
room("armory", "Security Armory", "EZ", 10, 14, 14, 22, h=3.2, style="OFFICE")
opening(10, 18, "door", level=3, name="Armory")

room("ez_checkpoint", "Checkpoint EZ / LCZ", "EZ", -4, 46, 4, 52, h=3.6, style="CHECKPOINT")
opening(0, 46, "checkpoint", width=2.4, level=1, name="Checkpoint A")
opening(0, 52, "checkpoint", width=2.4, level=1, name="Checkpoint A")

# ------------------------------------------------------------------ Light Containment Zone

room("lcz_hall", "Light Containment Hallway", "LCZ", -2, 52, 2, 96, h=3.6)

room("c173", "SCP-173 Observation", "LCZ", -8, 54, -2, 64)
room("s173", "SCP-173 Containment Cell", "LCZ", -18, 54, -8, 64, h=3.6, style="CELL")
opening(-2, 59, "door", level=1, name="SCP-173")
opening(-8, 57, "cell", width=2.2, level=2, scp="173")
opening(-8, 61, "window", width=2.4)

room("r914", "SCP-914 Chamber", "LCZ", -20, 64, -2, 78, h=4.5, style="CELL")
opening(-2, 71, "door", width=2.0, level=1, name="SCP-914")

room("r500", "SCP-500 Storage", "LCZ", -10, 78, -2, 86, h=3.2, style="CELL")
opening(-2, 82, "door", level=2, name="SCP-500")

room("c999", "SCP-999 Observation", "LCZ", 2, 54, 8, 62)
room("s999", "SCP-999 Containment Cell", "LCZ", 8, 54, 16, 62, h=3.4, style="SOFT")
opening(2, 58, "door", level=1, name="SCP-999")
opening(8, 56, "cell", width=2.0, level=1, scp="999")
opening(8, 60, "window", width=2.4)

room("c131", "SCP-131 Observation", "LCZ", 2, 62, 8, 70)
room("s131", "SCP-131 Containment Cell", "LCZ", 8, 62, 16, 70, h=3.4, style="SOFT")
opening(2, 66, "door", level=1, name="SCP-131")
opening(8, 64, "cell", width=2.0, level=1, scp="131")
opening(8, 68, "window", width=2.4)

room("c049", "SCP-049 Observation", "LCZ", 2, 70, 8, 82)
room("s049", "SCP-049 Containment Cell", "LCZ", 8, 70, 18, 82, h=3.6, style="CELL")
opening(2, 76, "door", level=2, name="SCP-049")
opening(8, 73, "cell", width=2.2, level=3, scp="049")
opening(8, 79, "window", width=2.4)

room("lcz_storage", "LCZ Storage", "LCZ", 2, 82, 10, 90)
opening(2, 86, "door", level=1, name="Storage")

room("prison_hall_link", "Class-D Zone Corridor", "LCZ", -52, 86, -2, 90, h=3.4)
opening(-2, 88, "arch", width=4)

room("lcz_checkpoint", "Checkpoint LCZ / HCZ", "LCZ", -4, 96, 4, 102, h=3.6, style="CHECKPOINT")
opening(0, 96, "checkpoint", width=2.4, level=3, name="Checkpoint B")
opening(0, 102, "checkpoint", width=2.4, level=3, name="Checkpoint B")

# ------------------------------------------------------------------ Class-D Containment Zone
# Traced from the "Class-D Containment Zone" floor plan: 1 pixel of that map = 0.1 m, map north = world north.
# Diagonal walls (the lobby's corners, the octagonal courtyard, the item dealer bend) are squared off.

MS, MX0, MZ0 = 0.1, -96.0, 89.5        # scale, world x at map x 0, world z at map y 0


def mx(px):
    return round(MX0 + px * MS, 3)


def mz(py):
    return round(MZ0 - py * MS, 3)


def mroom(rid, name, px0, py0, px1, py1, **kw):
    kw.setdefault("style", "PRISON")
    return room(rid, name, "PRISON", mx(px0), mz(py1), mx(px1), mz(py0), **kw)


def mopen(px, py, kind="door", **kw):
    return opening(mx(px), mz(py), kind, **kw)


UPPER = 4.0     # the CDC Viewing Room's floor height

# Entry from the facility, lobby, break rooms
mroom("cdz_access", "Access Hall", 467, 35, 490, 92, h=3.4, style="CHECKPOINT")
mopen(478.5, 35, "checkpoint", width=2.0, level=2, name="Class-D Zone Gate")
mopen(478.5, 92, "door", width=1.6, name="Access Hall")
mroom("cdz_br1", "BR-1", 397, 35, 452, 92, h=3.2, style="OFFICE")
mopen(424.5, 92, "door", width=1.4, name="BR-1")
mroom("cdz_br2", "BR-2", 505, 35, 560, 92, h=3.2, style="OFFICE")
mopen(532.5, 92, "door", width=1.4, name="BR-2")
mroom("cdz_lobby_n", "Lobby", 378, 92, 578, 175, h=3.7)
mroom("cdz_lobby", "Lobby", 328, 175, 630, 298, h=8.0)
mopen(478, 175, "arch", width=18, height=3.4)

# CDC Viewing Room: upstairs, overlooking the lobby through a long window
mroom("cdz_viewing", "CDC Viewing Room", 378, 35, 578, 175, h=3.4, style="OFFICE", y=UPPER)
mopen(478, 175, "window", width=16, height=1.5, y=UPPER)
mroom("cdz_stairs", "Stairs", 307, 57, 378, 137, h=UPPER + 3.6, style="CHECKPOINT")
mopen(378, 67, "door", level=2, name="CDC Viewing Room", y=UPPER)
mopen(378, 110, "door", level=2, name="Stairs")

# CDC Armory Hallway, armory, gym gate
mroom("cdz_cdc_hall", "CDC Armory Hallway", 52, 137, 378, 157, h=3.2, style="OFFICE")
mopen(355, 137, "door", level=2, name="Stairs (CDC Viewing Room)")
mopen(378, 147, "arch", width=2.0, height=2.6)
mroom("cdz_cdc_hall2", "CDC Armory Hallway", 52, 157, 75, 283, h=3.2, style="OFFICE")
mopen(63.5, 157, "arch", width=2.3, height=2.6)
mroom("cdz_gym_gate", "Gym Gate", 75, 222, 138, 246, h=3.2, style="CHECKPOINT")
mopen(75, 234, "door", level=2, name="Gym Gate")
mopen(138, 234, "door", level=2, name="Gym Gate")
mroom("cdz_armory", "CDC Armory", 52, 283, 100, 388, h=3.2, style="OFFICE")
mopen(63.5, 283, "door", level=3, name="CDC Armory")
mroom("cdz_armory2", "CDC Armory Counter", 100, 283, 138, 388, h=3.2, style="OFFICE")
mopen(100, 335, "door", level=3, name="Armory")
mopen(138, 335, "door", level=3, name="Armory Counter")

# Gym and courtyard
mroom("cdz_gym", "Gym", 138, 218, 328, 410, h=6.0, style="GYM")
mopen(328, 262, "arch", width=4.0, height=3.2)
mroom("cdz_gym_s", "Gym", 248, 410, 325, 488, h=4.0, style="GYM")
mopen(286.5, 410, "arch", width=7.6, height=3.6)
mroom("cdz_court", "Courtyard", 193, 488, 380, 675, h=7.0)
mopen(286.5, 488, "arch", width=7.6, height=3.6)

# Cell blocks either side of the courtyard: 6 cells each, 3 above and 3 below the walkway
mroom("cdz_cbw", "Cell Block A", 80, 543, 193, 620, h=4.0)
mopen(193, 581.5, "door", width=2.0, name="Cell Block A")
mroom("cdz_cbe", "Cell Block B", 380, 543, 496, 620, h=4.0)
mopen(380, 581.5, "door", width=2.0, name="Cell Block B")
cells = []
for block, xs in (("A", (89, 119, 149, 179)), ("B", (395, 425, 455, 485))):
    for k in range(3):
        for row, (py0, py1, door_py) in enumerate(((515, 543, 543), (620, 648, 620))):
            n = len([c for c in cells if c.startswith("cdz_cell" + block)]) + 1
            cid = f"cdz_cell{block}{n}"
            mroom(cid, f"Cell {block}-{n}", xs[k], py0, xs[k + 1], py1, h=3.0, style="DCELL")
            mopen((xs[k] + xs[k + 1]) / 2, door_py, "bars", width=1.6, level=2, name=f"Cell {block}-{n}")
            cells.append(cid)

# Lounge, cafeteria
mroom("cdz_lounge", "Lounge", 392, 298, 563, 380, h=3.4)
mopen(477.5, 298, "arch", width=12, height=3.2)
mroom("cdz_caf_hall", "Cafeteria Hallway", 563, 328, 630, 488, h=3.2)
mopen(563, 354, "door", name="Cafeteria Hallway")
mroom("cdz_cafeteria", "Cafeteria", 577, 488, 745, 745, h=5.0, style="CAFE")
mopen(604, 488, "door", width=2.0, name="Cafeteria")

# South hallways, blackmarket dealer, evacuation shelter, item dealer
mroom("cdz_court_exit", "South Hallway", 268, 675, 308, 704, h=3.4)
mopen(288, 675, "door", width=2.4, name="Courtyard")
mroom("cdz_south", "South Hallway", 268, 704, 577, 745, h=3.4)
mopen(288, 704, "arch", width=3.8, height=3.0)
mopen(577, 724.5, "door", width=2.4, name="Cafeteria")
mroom("cdz_blackmarket", "Blackmarket Dealer", 410, 676, 452, 704, h=3.0, style="DCELL")
mopen(431, 704, "door", width=1.4, name="Blackmarket Dealer")
mroom("cdz_south2", "South Hallway", 410, 745, 452, 808, h=3.4)
mopen(431, 745, "arch", width=3.8, height=3.0)
mroom("cdz_lower", "Lower Hallway", 300, 808, 610, 850, h=3.4)
mopen(431, 808, "arch", width=3.8, height=3.0)
mroom("cdz_evac", "Evacuation Shelter", 215, 803, 300, 857, h=3.4, style="CHECKPOINT")
mopen(300, 829, "door", width=2.4, name="Evacuation Shelter")
mroom("cdz_items", "Item Dealer", 563, 850, 645, 1000, h=3.4)
mopen(586.5, 850, "arch", width=4.0, height=3.0)

# Class-E cells and solitary confinement, behind an airlock
mroom("cdz_airlock", "Class-E Airlock", 563, 1000, 610, 1045, h=3.2, style="CHECKPOINT")
mopen(586.5, 1000, "door", width=2.0, level=3, name="Class-E Airlock")
mopen(586.5, 1045, "door", width=2.0, level=3, name="Class-E Cells")
mroom("cdz_classe", "Class-E Cells", 563, 1045, 777, 1140, h=3.6, style="DCELL")
ecells = []
for k, (x0, x1) in enumerate(((571, 603), (627, 660), (682, 714), (737, 770))):
    cid = f"cdz_ecell{k + 1}"
    mroom(cid, f"Class-E Cell {k + 1}", x0, 1140, x1, 1172, h=3.0, style="DCELL")
    mopen((x0 + x1) / 2, 1140, "bars", width=1.6, level=3, name=f"Class-E Cell {k + 1}")
    ecells.append(cid)
for k, (y0, y1) in enumerate(((1050, 1072), (1080, 1102), (1110, 1134))):
    cid = f"cdz_solitary{k + 1}"
    mroom(cid, f"Solitary Confinement {k + 1}", 777, y0, 812, y1, h=3.0, style="DCELL")
    mopen(777, (y0 + y1) / 2, "bars", width=1.4, level=3, name=f"Solitary {k + 1}")

# ------------------------------------------------------------------ Heavy Containment Zone

room("hcz_hall", "Heavy Containment Hallway", "HCZ", -2, 102, 2, 150, h=4.0)

room("c096", "SCP-096 Observation", "HCZ", -8, 104, -2, 116, h=3.4)
room("s096", "SCP-096 Containment Cell", "HCZ", -20, 104, -8, 116, h=4.0, style="CELL")
opening(-2, 110, "door", level=3, name="SCP-096")
opening(-8, 107, "cell", width=2.2, level=4, scp="096")
opening(-8, 113, "window", width=2.4)

room("c106", "SCP-106 Observation", "HCZ", -8, 118, -2, 132, h=3.4)
room("s106", "SCP-106 Containment Cell", "HCZ", -22, 118, -8, 132, h=4.5, style="CELL106")
opening(-2, 125, "door", level=4, name="SCP-106")
opening(-8, 121, "cell", width=2.2, level=4, scp="106")
opening(-8, 128, "window", width=2.4)

room("c682", "SCP-682 Observation", "HCZ", 2, 104, 8, 120, h=3.4)
room("s682", "SCP-682 Containment Cell", "HCZ", 8, 104, 28, 120, h=7.0, style="CELL")
opening(2, 112, "door", level=4, name="SCP-682")
opening(8, 107, "cell", width=3.0, level=4, scp="682", height=3.2)
opening(8, 115, "window", width=4.0)

room("c939", "SCP-939 Observation", "HCZ", 2, 122, 8, 136, h=3.4)
room("s939", "SCP-939 Containment Cell", "HCZ", 8, 122, 22, 136, h=4.5, style="CELL")
opening(2, 129, "door", level=4, name="SCP-939")
opening(8, 125, "cell", width=2.4, level=4, scp="939")
opening(8, 132, "window", width=2.4)

room("hcz_post", "HCZ Security Post", "HCZ", -6, 150, 6, 158, h=4.0, style="CHECKPOINT")
opening(0, 150, "arch", width=4)

# ------------------------------------------------------------------ SCP-106's pocket dimension (no doors: you leave through the exits)

room("pocket", "Pocket Dimension", "PD", 290, -12, 314, 12, h=6.0, style="PD")

# ------------------------------------------------------------------ the SCPs

WIKI = "https://scp-wiki.wikidot.com/"
SCP_INFO = [
    # id, kind, class, title, cell room, home offset, breach?, short description, recontainment
    ("173", 0, "Euclid", "The Sculpture", "s173", (0, 0), True,
     "A concrete statue that moves only while nobody is looking at it. Keep eye contact at all times.",
     "Keep it in sight. While someone watches it, press Restrain on it until the restraint bar is full: it is then carried back to its cell."),
    ("096", 1, "Euclid", "The \"Shy Guy\"", "s096", (0, 0), True,
     "A tall, pale humanoid. Anyone who sees its face is hunted down, wherever they run.",
     "Never look at its face. Fetch the Head Bag from its observation room, sneak up while it is calm and press Bag on it."),
    ("049", 2, "Euclid", "Plague Doctor", "s049", (0, 0), True,
     "A humanoid in a plague doctor's mask. Its touch infects people with what it calls \"the Pestilence\".",
     "Sedate it with stun guns (4 hits), then press Escort on it while it is sedated. Touched? Take SCP-500 within 45 seconds."),
    ("106", 3, "Keter", "The Old Man", "s106", (0, 0), True,
     "A corroded humanoid that walks through solid walls and drags victims into its pocket dimension.",
     "In SCP-106 Observation press Broadcast Lure. When it is back in its cell, press Seal Containment before it leaves again."),
    ("682", 4, "Keter", "Hard-to-Destroy Reptile", "s682", (2, 0), True,
     "A huge, hostile reptile that regenerates from almost any damage.",
     "Wear it down with stun guns (20 hits, it regenerates), then press Acid Vat Recall in SCP-682 Observation while it is down."),
    ("939", 5, "Keter", "With Many Voices", "s939", (0, 0), True,
     "Blind red predators that hunt by sound. Running, sprinting and noise give you away.",
     "Walk, don't run. Switch on a Sound Decoy and throw it into its cell, then press Seal Cell in SCP-939 Observation once it is inside."),
    ("999", 6, "Safe", "The Tickle Monster", "s999", (0, 0), True,
     "A friendly orange slime. Being near it makes people happy. Harmless.",
     "Hold a piece of candy and press Give Candy on it. It follows you: walk it back into its cell."),
    ("131", 7, "Safe", "The \"Eye Pods\"", "s131", (0, 0), True,
     "Two small, curious teardrop-shaped creatures that like to follow people around.",
     "Press Call on it: it follows you. Walk it back into its cell."),
    ("914", 8, "Safe", "The Clockwork", "r914", (0, 1.5), False,
     "A huge clockwork machine that refines whatever is put in its intake booth.",
     "Does not breach. Put keycards in the Intake booth, pick a setting and press Refine."),
    ("500", 9, "Safe", "Panacea", "r500", (0, 0), False,
     "A jar of red pills. One pill cures the taker of any disease within two hours (here: instantly).",
     "Does not breach. A pill cures SCP-049's Pestilence. The jar refills a pill a minute after one is taken."),
]
for sid, kind, cls, title, cell, (ox, oz), breach, desc, proc in SCP_INFO:
    cx, cz = rect_center(cell)
    scps.append(dict(id=sid, kind=kind, cls=cls, title=title, room=cell, x=cx + ox, z=cz + oz, breach=breach,
                     desc=desc, proc=proc, url=WIKI + "scp-" + sid))

BREACHABLE = [s["id"] for s in scps if s["breach"]]

# ------------------------------------------------------------------ props

# Lobby: spawn, joining as Class-D or staff, facility status, map, credits.
prop("spawn", 0, 3, N)
prop("respawn", -8, 34, E)            # medical bay
prop("console", 0, 6.2, N, text="PERSONNEL ASSIGNMENT", buttons=[
    btn("Report as Foundation Staff", "player", "JoinStaff"),
    btn("Report as Class-D Personnel", "player", "JoinClassD"),
    btn("Mute siren (just me)", "player", "ToggleSiren"),
    btn("Hide messages (just me)", "player", "ToggleHud"),
])
prop("status", -11.7, 7, W, w=5.0, h=3.4, y=2.2)
prop("map", 11.7, 7, E, w=6.0, h=4.6, y=2.4)
prop("sign", 0, 13.7, N, w=10, h=1.2, y=3.6, text="<b>SECURE. CONTAIN. PROTECT.</b>")
prop("credits", 0, 0.3, S, w=9.0, h=3.6, y=2.2)
prop("desk", -6, 9, S, w=3.0, d=0.8, text="Reception")
for i, x in enumerate((-6.8, -6.0, -5.2)):
    prop("keycard", x, 9, S, level=1, y=0.79)
prop("bench", 6, 2, N, w=3.0)
prop("bench", -6, 2, N, w=3.0)
prop("plant", -11, 13, N)
prop("plant", 11, 13, N)
prop("plant", -11, 1, N)
prop("plant", 11, 1, N)

# Department offices (each with its own sign, desks and gear).
def office_desks(rid, n=2, cards=(), items=()):
    r = rooms[room_index[rid]]
    west = r["x1"] <= -2
    cz = (r["z0"] + r["z1"]) / 2
    face = W if west else E
    for k in range(n):
        x = (r["x0"] + 2.5 + 3.5 * k) if not west else (r["x1"] - 2.5 - 3.5 * k)
        prop("desk", x, cz + 1.5, face, w=1.6, d=0.8)
        prop("chair", x + (-0.8 if west else 0.8) * -1, cz + 1.5, face)
    for k, lvl in enumerate(cards):
        x = (r["x0"] + 2.0 + 0.5 * k) if not west else (r["x1"] - 2.0 - 0.5 * k)
        prop("keycard", x, cz + 1.5, face, level=lvl, y=0.79)
    for k, it in enumerate(items):
        x = (r["x0"] + r["x1"]) / 2 + 0.7 * (k - (len(items) - 1) / 2)
        prop("item", x, r["z0"] + 1.2, face, item=it, y=0.79)
        if k == 0:
            prop("table", (r["x0"] + r["x1"]) / 2, r["z0"] + 1.2, face, w=4.0, d=0.8)
    # filing cabinets along the outer wall
    bx = r["x1"] - 0.5 if not west else r["x0"] + 0.5
    for k in range(3):
        prop("cabinet", bx, r["z1"] - 1.0 - 1.0 * k, face)
    # department sign over the door, readable from the hallway
    door_x = r["x1"] if west else r["x0"]
    prop("sign", door_x + (0.25 if west else -0.25), cz, W if west else E, w=3.4, h=0.5, y=2.75,
         text=f"<b>{r['name']}</b>")


office_desks("admin", 1, cards=(5, 4))
office_desks("research", 3, cards=(2, 2))
office_desks("medical", 1, cards=(1,), items=("pill_info",))
office_desks("ethics", 2)
office_desks("security", 2, cards=(3, 3))
office_desks("mtf", 2, cards=(4,), items=("stungun", "stungun", "decoy"))
office_desks("engineering", 2, cards=(2,), items=("bag",))
office_desks("archives", 1, cards=(1,))
props[:] = [p for p in props if p["item"] != "pill_info"]

# Site Director's console (Administration, level 3 door).
prop("console", -13.2, 18, W, text="SITE DIRECTOR CONTROL", buttons=[
    btn("Breach: random SCP", "facility", "BreachRandom"),
    btn("Random breaches on/off", "facility", "ToggleRandom"),
    btn("Facility lockdown on/off", "facility", "ToggleLockdown"),
    btn("Emergency recontain all", "facility", "RecontainAll"),
    btn("Reset keycards & items", "facility", "ResetItems"),
] + [btn(f"Breach SCP-{s}", f"scp:{s}", "AdminBreach") for s in BREACHABLE])
prop("status", -8, 21.7, N, w=4.5, h=2.6, y=1.9)
prop("status", 6, 21.7, N, w=4.5, h=2.6, y=1.9)          # Security
prop("sign", -8, 14.3, S, w=4, h=0.6, y=2.6, text="Office of the Site Director")
prop("sign", 12, 21.7, N, w=3, h=0.6, y=2.6, text="ARMORY")
for k in range(4):
    prop("item", 11.0 + 0.7 * k, 15.0, S, item="stungun", y=0.79)
prop("table", 12, 15.0, S, w=3.6, d=0.8)
prop("locker", 13.6, 19.5, E)
prop("locker", 13.6, 20.5, E)
prop("bed", -13, 31, W)
prop("bed", -13, 33.5, W)
prop("bed", -13, 36, W)
prop("sign", -8, 30.3, S, w=4, h=0.6, y=2.6, text="Medical Bay (respawn point)")
prop("shelf", 13.6, 41, E)
prop("shelf", 13.6, 43, E)
prop("shelf", 13.6, 45, E)

# Checkpoints
prop("status", 3.7, 49, E, w=2.6, h=1.6, y=1.8)
prop("status", 3.7, 99, E, w=2.6, h=1.6, y=1.8)
prop("sign", 0, 51.75, N, w=4, h=0.5, y=3.1, text="LIGHT CONTAINMENT ZONE  -  Level 1")
prop("sign", 0, 101.75, N, w=4, h=0.5, y=3.1, text="HEAVY CONTAINMENT ZONE  -  Level 3")
prop("sign", 0, 52.25, S, w=4, h=0.5, y=3.1, text="ENTRANCE ZONE")
prop("sign", 0, 102.25, S, w=4, h=0.5, y=3.1, text="LIGHT CONTAINMENT ZONE")
prop("sign", -2.25, 88, W, w=3.5, h=0.5, y=2.9, text="Class-D Wing  -->")

# Containment chambers: plaque + status console in each observation room, and the
# items each procedure needs.
def chamber(sid, ctrl, west, extra_buttons=(), items=()):
    r = rooms[room_index[ctrl]]
    win = next(o for o in openings if o["kind"] == "window" and abs(o["x"] - (r["x0"] if west else r["x1"])) < 0.01
               and r["z0"] < o["z"] < r["z1"])
    wx = r["x0"] + 1.1 if west else r["x1"] - 1.1
    prop("console", wx, win["z"] - 1.9 if not extra_buttons else win["z"] - 2.0, W if west else E,
         text=f"SCP-{sid}", scp=sid, buttons=list(extra_buttons))
    prop("plaque", (r["x1"] - 0.15) if west else (r["x0"] + 0.15), r["z0"] + 2.2, E if west else W,
         scp=sid, w=1.6, h=2.0, y=1.7)
    for k, it in enumerate(items):
        prop("item", (r["x0"] + r["x1"]) / 2 + 0.6 * (k - (len(items) - 1) / 2), r["z1"] - 0.8, N, item=it, y=0.79)
    if items:
        prop("table", (r["x0"] + r["x1"]) / 2, r["z1"] - 0.8, N, w=max(1.6, 0.8 * len(items) + 0.6), d=0.7)


chamber("173", "c173", True)
chamber("999", "c999", False, items=("candy", "candy"))
chamber("131", "c131", False)
chamber("049", "c049", False, items=("stungun", "stungun"))
chamber("096", "c096", True, items=("bag",))
chamber("106", "c106", True, extra_buttons=(btn("Broadcast Lure", "scp:106", "Lure"),
                                             btn("Seal Containment", "scp:106", "Seal")))
chamber("682", "c682", False, extra_buttons=(btn("Acid Vat Recall", "scp:682", "AcidRecall"),),
        items=("stungun", "stungun", "stungun"))
chamber("939", "c939", False, extra_buttons=(btn("Seal Cell", "scp:939", "SealCell"),),
        items=("decoy", "decoy"))

# SCP-914 and SCP-500 rooms
prop("scp914", -11, 72.5, N)
prop("plaque", -2.15, 66, E, scp="914", w=1.6, h=2.0, y=1.7)
prop("scp500", -6, 83.5, N)
prop("plaque", -2.15, 80, E, scp="500", w=1.6, h=2.0, y=1.7)
prop("acidvat", 19, 112, N, w=12, d=10)
prop("sign", -2.25, 59, W, w=2.4, h=0.5, y=2.7, text="SCP-173  <size=70%>Euclid</size>")
prop("sign", -2.25, 71, W, w=2.4, h=0.5, y=3.0, text="SCP-914  <size=70%>Safe</size>")
prop("sign", -2.25, 82, W, w=2.4, h=0.5, y=2.7, text="SCP-500  <size=70%>Safe</size>")
prop("sign", 2.25, 58, E, w=2.4, h=0.5, y=2.7, text="SCP-999  <size=70%>Safe</size>")
prop("sign", 2.25, 66, E, w=2.4, h=0.5, y=2.7, text="SCP-131  <size=70%>Safe</size>")
prop("sign", 2.25, 76, E, w=2.4, h=0.5, y=2.7, text="SCP-049  <size=70%>Euclid</size>")
prop("sign", -2.25, 110, W, w=2.4, h=0.5, y=2.8, text="SCP-096  <size=70%>Euclid</size>")
prop("sign", -2.25, 125, W, w=2.4, h=0.5, y=2.8, text="SCP-106  <size=70%>Keter</size>")
prop("sign", 2.25, 112, E, w=2.4, h=0.5, y=2.8, text="SCP-682  <size=70%>Keter</size>")
prop("sign", 2.25, 129, E, w=2.4, h=0.5, y=2.8, text="SCP-939  <size=70%>Keter</size>")
for z in (84, 88):
    prop("crate", 8.8, z, N)
prop("keycard", 8.8, 84, N, level=1, y=1.02)

# HCZ security post
prop("status", 0, 157.7, N, w=4.5, h=2.6, y=2.0)
prop("table", -3.5, 156.8, N, w=3.0, d=0.8)
for k in range(3):
    prop("item", -4.3 + 0.8 * k, 156.8, N, item="stungun", y=0.79)
prop("item", 3.5, 156.8, N, item="decoy", y=0.79)
prop("table", 3.5, 156.8, N, w=1.6, d=0.8)
prop("generator", 4.5, 152.5, E)
prop("generator", -4.5, 152.5, W)

# Class-D Containment Zone props (map pixel coordinates through mx / mz).
def mprop(type_, px, py, rot=0, **kw):
    return prop(type_, mx(px), mz(py), rot, **kw)


prop("sign", -48.15, 86.3, S, w=4.6, h=0.5, y=3.05, text="CLASS-D CONTAINMENT ZONE  -  Level 2")
mprop("sign", 478.5, 92.5, N, w=2.6, h=0.4, y=3.1, text="Access Hall")
mprop("sign", 424.5, 92.5, N, w=1.6, h=0.4, y=2.9, text="<b>BR-1</b>")
mprop("sign", 532.5, 92.5, N, w=1.6, h=0.4, y=2.9, text="<b>BR-2</b>")
for bx in (424.5, 532.5):
    mprop("table", bx, 55, N, w=3.0, d=1.0)
    mprop("bench", bx, 47, N, w=3.0)
    mprop("bench", bx, 63, S, w=3.0)

# Lobby: pillars, benches, status board, big sign
mprop("pillar", 420, 237, N, w=1.0, h=8.0)
mprop("pillar", 536, 237, N, w=1.0, h=8.0)
mprop("sign", 630, 236, E, w=9.0, h=1.2, y=6.4, text="<b>CLASS-D CONTAINMENT ZONE</b>")
mprop("status", 630, 236, E, w=4.0, h=2.6, y=2.2)
mprop("bench", 478, 140, N, w=4.0)
mprop("bench", 478, 270, N, w=4.0)
mprop("plant", 340, 285, N)
mprop("plant", 618, 285, N)

# Stairs up to the CDC Viewing Room (the landing is at the top, along the north wall)
mprop("stairs", 321, 137, N, w=2.8, d=6.0, h=UPPER)
mprop("platform", 342.5, 67, N, w=7.1, d=2.0, y=UPPER)
mprop("railing", 356.5, 77, N, w=4.3, y=UPPER)
mprop("railing", 335.3, 107, W, w=6.0, y=0.0, h=UPPER)          # along the open side of the steps, rising north
mprop("sign", 356, 137.5, N, w=2.4, h=0.4, y=2.7, text="CDC Viewing Room  ^")
mprop("sign", 250, 137.5, N, w=4.0, h=0.4, y=2.6, text="CDC Armory Hallway      CDCVR  >>>")

# CDC Viewing Room (upstairs): cell block control, status board, benches facing the window
mprop("console", 440, 163, S, y=UPPER, text="CELL BLOCK CONTROL", buttons=[
    btn("Open all cells", "prison", "OpenCells"),
    btn("Close all cells", "prison", "CloseCells"),
])
mprop("status", 478, 35, N, w=4.5, h=2.4, y=UPPER + 1.8)
mprop("sign", 378, 100, W, w=4.0, h=0.5, y=UPPER + 2.7, text="<b>CDC VIEWING ROOM</b>")
mprop("pillar", 420, 100, N, w=0.8, h=3.4, y=UPPER)
mprop("pillar", 536, 100, N, w=0.8, h=3.4, y=UPPER)
mprop("bench", 520, 150, S, w=4.0, y=UPPER)
mprop("desk", 560, 60, E, w=1.6, d=0.8, y=UPPER)
mprop("chair", 552, 60, E, y=UPPER)
mprop("keycard", 562, 60, E, level=2, y=UPPER + 0.79)

# CDC Armory
mprop("sign", 63.5, 283.5, N, w=2.2, h=0.4, y=2.7, text="CDC ARMORY")
mprop("table", 76, 375, S, w=3.6, d=0.8)
for k in range(3):
    mprop("item", 66 + 10 * k, 375, S, item="stungun", y=0.79)
for k in range(4):
    mprop("locker", 55, 300 + 10 * k, W)
mprop("counter", 133, 335, E, w=8.0)

# Gym
mprop("sign", 233, 218.5, N, w=4, h=0.8, y=4.4, text="<b>GYM</b>")
mprop("pillar", 240, 273, N, w=1.0, h=6.0)
mprop("pillar", 240, 396, N, w=1.0, h=6.0)
for k in range(3):
    mprop("mat", 170 + 40 * k, 330, N, w=3.0, d=2.0)
mprop("bench", 300, 240, W, w=3.0)
mprop("bench", 300, 320, W, w=3.0)
mprop("crate", 160, 400, N)
mprop("crate", 172, 400, N)

# Courtyard
mprop("pillar", 288, 582, N, w=1.2, h=7.0)
for k, (px, py, rot) in enumerate(((240, 582, E), (336, 582, W), (288, 530, S), (288, 634, N))):
    mprop("bench", px, py, rot, w=3.0)
for px, py in ((205, 500), (368, 500), (205, 663), (368, 663)):
    mprop("plant", px, py, N)
mprop("sign", 193, 581.5, W, w=3.0, h=0.5, y=2.9, text="Cell Block A")
mprop("sign", 380, 581.5, E, w=3.0, h=0.5, y=2.9, text="Cell Block B")

# Class-D cells: a bed and a spawn point each
for cid in cells:
    r = rooms[room_index[cid]]
    top = r["z0"] > mz(581.5)          # cells above the walkway (north)
    prop("bed", r["x0"] + 1.2, (r["z1"] - 0.65) if top else (r["z0"] + 0.65), N)
    prop("classd_spawn", (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2 + (-0.5 if top else 0.5), S if top else N)
mprop("sign", 136.5, 543.5, N, w=4.0, h=0.5, y=3.4, text="CELL BLOCK A")
mprop("sign", 438, 543.5, N, w=4.0, h=0.5, y=3.4, text="CELL BLOCK B")

# Lounge
mprop("couch", 430, 372, N, w=3.0)
mprop("couch", 525, 372, N, w=3.0)
mprop("table", 430, 355, N, w=1.8, d=0.8)
mprop("table", 525, 355, N, w=1.8, d=0.8)
mprop("plant", 555, 306, N)

# Cafeteria
mprop("sign", 661, 488.5, N, w=5.0, h=0.8, y=4.0, text="<b>CAFETERIA</b>")
mprop("counter", 735, 616, E, w=16.0)
for i in range(3):
    for k in range(3):
        px, py = 615 + 45 * i, 550 + 65 * k
        mprop("table", px, py, N, w=3.0, d=1.0)
        mprop("bench", px, py - 10, S, w=3.0)
        mprop("bench", px, py + 10, N, w=3.0)

# Blackmarket dealer: contraband on the counter
mprop("sign", 431, 704.5, S, w=3.0, h=0.4, y=2.6, text="Blackmarket Dealer")
mprop("counter", 431, 684, N, w=3.6)
mprop("keycard", 424, 684, N, level=1, y=1.12)
mprop("item", 438, 684, N, item="candy", y=1.12)
mprop("crate", 415, 680, N)

# Evacuation shelter
mprop("sign", 300, 829, W, w=3.2, h=0.5, y=2.8, text="EVACUATION SHELTER")
for k in range(3):
    mprop("bench", 225 + 0 * k, 815 + 15 * k, E, w=1.2)
for px, py in ((285, 810), (285, 850), (273, 850)):
    mprop("crate", px, py, N)

# Item dealer
mprop("sign", 586.5, 850.5, S, w=3.0, h=0.5, y=2.7, text="Item Dealer")
mprop("counter", 630, 925, E, w=6.0)
mprop("shelf", 641, 900, E)
mprop("shelf", 641, 950, E)
mprop("item", 625, 915, E, item="decoy", y=1.12)
mprop("item", 625, 935, E, item="candy", y=1.12)

# Class-E cells and solitary confinement
mprop("sign", 586.5, 1000.5, S, w=3.0, h=0.5, y=2.7, text="CLASS-E CELLS  -  Level 3")
mprop("sign", 670, 1045.5, N, w=5.0, h=0.5, y=3.0, text="<b>CLASS-E CELLS</b>")
mprop("sign", 777, 1092, E, w=4.0, h=0.5, y=3.0, text="Solitary Confinement")
for cid in ecells:
    r = rooms[room_index[cid]]
    prop("bed", r["x0"] + 1.2, r["z0"] + 0.65, N)

# Pocket dimension: arrival point and its exits (one of them leads out, the rest kill).
prop("pd_arrive", 302, 0, N)
for k in range(8):
    a = k * math.pi / 4
    prop("pd_exit", round(302 + 10.2 * math.sin(a), 2), round(10.2 * math.cos(a), 2), round(math.degrees(a)))
prop("pd_escape", 0, 148, S)     # where a lucky escapee comes out (HCZ hallway, north end)


# ------------------------------------------------------------------ wall-mounted props sit on the wall's surface

WALL_PROPS = ("sign", "status", "map", "credits", "plaque")
WALL_T = 0.2      # walls are 0.2 m thick, inside each room's rectangle


def snap_to_wall(p):
    a = math.radians(p["rot"])
    vx, vz = round(math.sin(a), 6), round(math.cos(a), 6)          # the way the viewer looks
    qx, qz = p["x"] - vx * 0.6, p["z"] - vz * 0.6                    # a spot on the viewer's side
    r = next((r for r in rooms if r["x0"] <= qx <= r["x1"] and r["z0"] <= qz <= r["z1"]
              and r["y"] <= p["y"] <= r["y"] + r["h"]), None)
    if r is None:
        raise SystemExit(f"LAYOUT ERROR: wall prop {p['type']} at {p['x']},{p['z']} has no room in front of it")
    gap = WALL_T + 0.02
    if abs(vx) > 0.5:
        p["x"] = r["x1"] - gap if vx > 0 else r["x0"] + gap
    else:
        p["z"] = r["z1"] - gap if vz > 0 else r["z0"] + gap


for p in props:
    if p["type"] in WALL_PROPS:
        snap_to_wall(p)

# ------------------------------------------------------------------ checks + nav graph

def fail(msg):
    print("LAYOUT ERROR:", msg)
    sys.exit(1)


EPS = 1e-6
for o in openings:
    found = []
    for i, r in enumerate(rooms):
        if not r["y"] - EPS <= o["y"] < r["y"] + r["h"] - 0.1:
            continue
        on_x_wall = abs(o["x"] - r["x0"]) < EPS or abs(o["x"] - r["x1"]) < EPS   # wall runs along z
        on_z_wall = abs(o["z"] - r["z0"]) < EPS or abs(o["z"] - r["z1"]) < EPS   # wall runs along x
        half = o["width"] / 2
        if on_x_wall and r["z0"] + half - EPS <= o["z"] <= r["z1"] - half + EPS:
            found.append((i, "z"))
        elif on_z_wall and r["x0"] + half - EPS <= o["x"] <= r["x1"] - half + EPS:
            found.append((i, "x"))
    if len(found) != 2 or found[0][1] != found[1][1]:
        fail(f"opening {o} touches rooms {[rooms[i]['id'] for i, _ in found]}")
    o["a"], o["b"] = found[0][0], found[1][0]
    o["axis"] = found[0][1]
    if o["kind"] not in ("arch", "door", "checkpoint", "cell", "bars", "window"):
        fail(f"bad opening kind {o['kind']}")
    if not 0 <= o["level"] <= 5:
        fail(f"bad level {o}")
    if o["kind"] == "cell" and o["scp"] not in BREACHABLE:
        fail(f"cell door for unknown SCP {o['scp']}")

# Overlap check (rooms may share edges, never area).
for i in range(len(rooms)):
    for j in range(i + 1, len(rooms)):
        a, b = rooms[i], rooms[j]
        if a["x0"] < b["x1"] - EPS and b["x0"] < a["x1"] - EPS and a["z0"] < b["z1"] - EPS and b["z0"] < a["z1"] - EPS \
                and a["y"] < b["y"] + b["h"] - EPS and b["y"] < a["y"] + a["h"] - EPS:
            fail(f"rooms overlap: {a['id']} / {b['id']}")

# Nav nodes: the room centre, plus one node 1 m inside the room in front of each passable opening.
# Rooms are convex rectangles, so every pair of nodes in one room can be joined by a straight line.
nodes, node_room, room_nodes = [], [], {i: [] for i in range(len(rooms))}
edges = set()


def walkable(r):
    """SCPs walk the ground floor only (upstairs rooms and the pocket dimension have no nodes)."""
    return r["zone"] != "PD" and r["y"] < 0.5


def add_node(x, z, ri):
    nodes.append((round(x, 3), round(z, 3)))
    node_room.append(ri)
    room_nodes[ri].append(len(nodes) - 1)
    return len(nodes) - 1


for i, r in enumerate(rooms):
    if walkable(r):
        add_node((r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2, i)
for o in openings:
    if o["kind"] == "window" or o["y"] > 0.5 or not (walkable(rooms[o["a"]]) and walkable(rooms[o["b"]])):
        continue
    pair = []
    for ri in (o["a"], o["b"]):
        r = rooms[ri]
        x, z = o["x"], o["z"]
        if o["axis"] == "z":
            x += 1.0 if abs(x - r["x0"]) < EPS else -1.0
        else:
            z += 1.0 if abs(z - r["z0"]) < EPS else -1.0
        pair.append(add_node(x, z, ri))
    edges.add(tuple(sorted(pair)))
for ri, ns in room_nodes.items():
    for a in ns:
        for b in ns:
            if a < b:
                edges.add((a, b))

adj = {i: [] for i in range(len(nodes))}
for a, b in edges:
    adj[a].append(b)
    adj[b].append(a)
seen = {0}
q = deque([0])
while q:
    n = q.popleft()
    for m in adj[n]:
        if m not in seen:
            seen.add(m)
            q.append(m)
unreached = sorted({rooms[node_room[n]]["id"] for n in range(len(nodes)) if n not in seen})
if unreached:
    fail(f"rooms not reachable on the nav graph: {unreached}")

adj_start, adj_flat = [], []
for i in range(len(nodes)):
    adj_start.append(len(adj_flat))
    adj_flat.extend(sorted(adj[i]))
adj_start.append(len(adj_flat))

for p in props:
    if p["type"] in ("pd_exit", "pd_arrive", "pd_escape"):
        continue
    inside = [r for r in rooms if r["x0"] <= p["x"] <= r["x1"] and r["z0"] <= p["z"] <= r["z1"] and r["y"] - 0.1 <= p["y"] <= r["y"] + r["h"]]
    if not inside:
        fail(f"prop outside every room: {p['type']} at {p['x']},{p['z']}")
for s in scps:
    if not any(o["scp"] == s["id"] for o in openings) and s["breach"]:
        fail(f"SCP-{s['id']} has no cell door")

layout = dict(rooms=rooms, openings=openings, props=props, scps=scps,
              navX=[n[0] for n in nodes], navZ=[n[1] for n in nodes], navRoom=node_room,
              navStart=adj_start, navAdj=adj_flat)
os.makedirs(os.path.join(ASSETS, "Data"), exist_ok=True)
with open(os.path.join(ASSETS, "Data", "layout.json"), "w") as f:
    json.dump(layout, f, indent=1)

# ------------------------------------------------------------------ floor plan images

from PIL import Image, ImageDraw, ImageFont

ZONE_COL = {"EZ": (214, 196, 150), "LCZ": (205, 210, 214), "HCZ": (150, 150, 160), "PRISON": (222, 160, 90),
            "PD": (40, 30, 30)}
DOOR_COL = {"door": (60, 120, 200), "checkpoint": (220, 160, 0), "cell": (220, 40, 40), "bars": (120, 70, 20),
            "arch": None, "window": (120, 200, 230)}


def font(size):
    for p in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "DejaVuSans-Bold.ttf"):
        try:
            return ImageFont.truetype(p, size)
        except OSError:
            pass
    return ImageFont.load_default()


def draw_plan(path, scale, labels, size=None):
    xs = [r["x0"] for r in rooms if r["zone"] != "PD"] + [r["x1"] for r in rooms if r["zone"] != "PD"]
    zs = [r["z0"] for r in rooms if r["zone"] != "PD"] + [r["z1"] for r in rooms if r["zone"] != "PD"]
    minx, maxx, minz, maxz = min(xs) - 4, max(xs) + 4, min(zs) - 4, max(zs) + 4
    W_, H_ = int((maxx - minx) * scale), int((maxz - minz) * scale)
    img = Image.new("RGB", (W_, H_), (24, 26, 30))
    d = ImageDraw.Draw(img)
    P = lambda x, z: ((x - minx) * scale, (maxz - z) * scale)
    for r in rooms:
        if r["zone"] == "PD" or r["y"] > 0.5:
            continue
        a, b = P(r["x0"], r["z1"]), P(r["x1"], r["z0"])
        d.rectangle([a, b], fill=ZONE_COL[r["zone"]], outline=(30, 30, 30), width=max(1, int(scale / 5)))
    for r in rooms:     # upstairs rooms: outlined over the ground floor
        if r["y"] > 0.5:
            a, b = P(r["x0"], r["z1"]), P(r["x1"], r["z0"])
            d.rectangle([a, b], outline=(40, 90, 200), width=max(2, int(scale / 3)))
    for o in openings:
        col = DOOR_COL[o["kind"]]
        hw = o["width"] / 2
        if o["axis"] == "x":
            a, b = P(o["x"] - hw, o["z"] + 0.25), P(o["x"] + hw, o["z"] - 0.25)
        else:
            a, b = P(o["x"] - 0.25, o["z"] + hw), P(o["x"] + 0.25, o["z"] - hw)
        d.rectangle([a, b], fill=col if col else ZONE_COL[rooms[o["a"]]["zone"]])
    for s in scps:
        x, y = P(s["x"], s["z"])
        col = {"Safe": (40, 170, 60), "Euclid": (230, 170, 0), "Keter": (200, 20, 20)}[s["cls"]]
        rr = scale * 1.2
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col, outline=(0, 0, 0))
        if labels or True:
            f = font(int(scale * 1.3))
            d.text((x, y - rr - 2), "SCP-" + s["id"], fill=(10, 10, 10), font=f, anchor="md")
    if labels:
        f = font(int(scale * 0.9))
        labelled = set()
        for r in sorted(rooms, key=lambda r: -(r["x1"] - r["x0"]) * (r["z1"] - r["z0"])):
            if r["zone"] == "PD" or "cell" in r["id"] or "solitary" in r["id"] or r["name"] in labelled:
                continue
            labelled.add(r["name"])
            cx, cz = (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2
            name = r["name"].replace("Containment Cell", "Cell").replace(" Observation", " Obs.")
            words, lines, cur = name.split(), [], ""
            maxw = (r["x1"] - r["x0"]) * scale * 0.95
            for w_ in words:
                t = (cur + " " + w_).strip()
                if d.textlength(t, font=f) > maxw and cur:
                    lines.append(cur)
                    cur = w_
                else:
                    cur = t
            lines.append(cur)
            x, y = P(cx, cz)
            if any(s["room"] == r["id"] for s in scps):
                y += scale * 2.2
            col = (20, 20, 20)
            if r["y"] > 0.5:       # upstairs: label near the top, in blue
                lines.append("(upstairs)")
                y = P(cx, r["z0"] + 4.0)[1]
                col = (30, 70, 190)
            d.multiline_text((x, y), "\n".join(lines), fill=col, font=f, anchor="mm", align="center")
    ft = font(int(scale * 2.2))
    for txt, (x, z) in {"ENTRANCE\nZONE": (0, -5), "LIGHT\nCONTAINMENT": (21, 93),
                        "HEAVY\nCONTAINMENT": (-35, 128), "CLASS-D\nCONTAINMENT ZONE": (-75, 95)}.items():
        d.multiline_text(P(x, z), txt, fill=(235, 235, 235), font=ft, anchor="mm", align="center")
    if size:
        canvas = Image.new("RGB", size, (24, 26, 30))
        img.thumbnail(size, Image.LANCZOS)
        canvas.paste(img, ((size[0] - img.width) // 2, (size[1] - img.height) // 2))
        img = canvas
    img.save(path)


os.makedirs(os.path.join(ASSETS, "Textures"), exist_ok=True)
draw_plan(os.path.join(PROJECT, "layout.png"), 10, True)
draw_plan(os.path.join(ASSETS, "Textures", "FacilityMap.png"), 12, True, size=(1024, 1536))
print(f"{len(rooms)} rooms, {len(openings)} openings, {len(props)} props, {len(scps)} SCPs, "
      f"{len(nodes)} nav nodes / {len(edges)} edges")
