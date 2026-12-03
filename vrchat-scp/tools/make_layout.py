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

def room(rid, name, zone, x0, z0, x1, z1, h=3.2, style=None):
    r = dict(id=rid, name=name, zone=zone, x0=x0, z0=z0, x1=x1, z1=z1, h=h, style=style or zone)
    room_index[rid] = len(rooms)
    rooms.append(r)
    return r


def opening(x, z, kind="door", width=1.6, level=0, scp="", name="", height=0.0):
    """kind: arch | door | checkpoint | cell | bars | window. level: keycard level needed (0 = none)."""
    if height == 0.0:
        height = {"window": 1.2, "arch": 2.9, "checkpoint": 2.8, "cell": 2.8}.get(kind, 2.4)
    o = dict(id=len(openings), x=x, z=z, kind=kind, width=width, height=height, level=level,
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

room("prison_hall_link", "Class-D Wing Corridor", "LCZ", -30, 86, -2, 90, h=3.4)
opening(-2, 88, "arch", width=4)

room("lcz_checkpoint", "Checkpoint LCZ / HCZ", "LCZ", -4, 96, 4, 102, h=3.6, style="CHECKPOINT")
opening(0, 96, "checkpoint", width=2.4, level=3, name="Checkpoint B")
opening(0, 102, "checkpoint", width=2.4, level=3, name="Checkpoint B")

# ------------------------------------------------------------------ Class-D containment (prison)

room("prison", "Class-D Cell Block", "PRISON", -54, 84, -30, 92, h=4.0)
opening(-30, 88, "checkpoint", width=2.4, level=2, name="Cell Block Gate")
cells = []
for i in range(5):
    x0 = -54 + 4 * i
    cid = f"dcell_n{i + 1}"
    room(cid, f"Class-D Cell {i + 1}", "PRISON", x0, 92, x0 + 4, 98, h=3.0, style="DCELL")
    opening(x0 + 2, 92, "bars", width=1.6, level=2, name=f"Cell {i + 1}")
    cells.append(cid)
    cid = f"dcell_s{i + 1}"
    room(cid, f"Class-D Cell {i + 6}", "PRISON", x0, 78, x0 + 4, 84, h=3.0, style="DCELL")
    opening(x0 + 2, 84, "bars", width=1.6, level=2, name=f"Cell {i + 6}")
    cells.append(cid)
room("guard", "Guard Booth", "PRISON", -34, 92, -30, 98, h=3.0, style="OFFICE")
opening(-32, 92, "door", level=2, name="Guard Booth")
room("intake", "Class-D Intake", "PRISON", -34, 78, -30, 84, h=3.0, style="OFFICE")
opening(-32, 84, "door", level=0, name="Intake")
room("mess", "Class-D Mess Hall & Yard", "PRISON", -70, 80, -54, 96, h=5.0)
opening(-54, 88, "arch", width=4)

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

# Prison: Class-D cells, guard booth console, mess hall.
for cid in cells:
    r = rooms[room_index[cid]]
    north = r["z0"] >= 92
    prop("bed", r["x0"] + 0.6, (r["z1"] - 1.4) if north else (r["z0"] + 1.4), E)
    prop("classd_spawn", (r["x0"] + r["x1"]) / 2 + 0.6, (r["z0"] + r["z1"]) / 2, S if north else N)
prop("console", -32, 97.3, N, text="CELL BLOCK CONTROL", buttons=[
    btn("Open all cells", "prison", "OpenCells"),
    btn("Close all cells", "prison", "CloseCells"),
])
prop("status", -30.3, 95, E, w=2.6, h=1.6, y=1.8)
prop("sign", -42, 91.75, N, w=8, h=0.6, y=3.4, text="CLASS-D PERSONNEL  -  CELL BLOCK D")
prop("sign", -30.25, 88, E, w=3, h=0.5, y=3.0, text="Class-D Cell Block  -  Level 2")
for k in range(3):
    prop("table", -66 + 5 * k, 86, N, w=3.2, d=1.0)
    prop("bench", -66 + 5 * k, 84.9, N, w=3.0)
    prop("bench", -66 + 5 * k, 87.1, S, w=3.0)
prop("table", -66, 93, N, w=4, d=0.8)
prop("crate", -69, 81, N)
prop("crate", -69, 82.2, N)
prop("bench", -60, 93.8, N, w=3.0)
prop("sign", -62, 95.75, N, w=6, h=0.8, y=3.5, text="MESS HALL")
prop("locker", -33.6, 79, W)
prop("locker", -33.6, 80, W)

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
    r = next((r for r in rooms if r["x0"] <= qx <= r["x1"] and r["z0"] <= qz <= r["z1"]), None)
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
        if a["x0"] < b["x1"] - EPS and b["x0"] < a["x1"] - EPS and a["z0"] < b["z1"] - EPS and b["z0"] < a["z1"] - EPS:
            fail(f"rooms overlap: {a['id']} / {b['id']}")

# Nav nodes: the room centre, plus one node 1 m inside the room in front of each passable opening.
# Rooms are convex rectangles, so every pair of nodes in one room can be joined by a straight line.
nodes, node_room, room_nodes = [], [], {i: [] for i in range(len(rooms))}
edges = set()


def add_node(x, z, ri):
    nodes.append((round(x, 3), round(z, 3)))
    node_room.append(ri)
    room_nodes[ri].append(len(nodes) - 1)
    return len(nodes) - 1


for i, r in enumerate(rooms):
    if r["zone"] != "PD":
        add_node((r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2, i)
for o in openings:
    if o["kind"] == "window":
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
    inside = [r for r in rooms if r["x0"] <= p["x"] <= r["x1"] and r["z0"] <= p["z"] <= r["z1"]]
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
        if r["zone"] == "PD":
            continue
        a, b = P(r["x0"], r["z1"]), P(r["x1"], r["z0"])
        d.rectangle([a, b], fill=ZONE_COL[r["zone"]], outline=(30, 30, 30), width=max(1, int(scale / 5)))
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
        for r in rooms:
            if r["zone"] == "PD" or r["id"].startswith("dcell"):
                continue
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
            d.multiline_text((x, y), "\n".join(lines), fill=(20, 20, 20), font=f, anchor="mm", align="center")
        x, y = P(-42, 99.5)
        d.text((x, y), "Class-D cells", fill=(240, 240, 240), font=f, anchor="mm")
    ft = font(int(scale * 2.4))
    for txt, (x, z) in {"ENTRANCE ZONE": (-26, 30), "LIGHT CONTAINMENT": (-38, 64),
                        "HEAVY CONTAINMENT": (-40, 128), "CLASS-D WING": (-56, 104)}.items():
        d.text(P(x, z), txt, fill=(235, 235, 235), font=ft, anchor="mm")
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
