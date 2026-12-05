"""Site Phoenix facility layout for the SCP Foundation VRChat world.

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
             scp=kw.pop("scp", ""), buttons=kw.pop("buttons", []), effect=kw.pop("effect", ""),
             shape=kw.pop("shape", ""), color=kw.pop("color", ""))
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
             ("ethics", "Ethics Committee", 38, 42.5, 0)]     # north of it: the passage to the Class-D block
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
# glass partitions into the security office, from the hallway and from the armory (reference footage)
opening(2, 15.6, "window", width=2.0, height=1.3)
opening(2, 20.4, "window", width=1.8, height=1.3)
opening(10, 15.6, "window", width=2.0, height=1.3)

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


room("lcz_checkpoint", "Checkpoint LCZ / HCZ", "LCZ", -4, 96, 4, 102, h=3.6, style="CHECKPOINT")
opening(0, 96, "checkpoint", width=2.4, level=3, name="Checkpoint B")
opening(0, 102, "checkpoint", width=2.4, level=3, name="Checkpoint B")

# ------------------------------------------------------------------ Entrance Zone, south side: everyday life of the site
# (laid out after the Site-19 plan: server room, break room, cafe, Gate A / Gate B, garden, gym, shooting range, offices)

room("ez_s", "Entrance Zone South Corridor", "EZ", -14, -4, 48, 0, h=3.4)
opening(9, 0, "door", width=2.0, name="South Wing")
# row 1, between the two corridors
room("ez_server", "EZ Server Room", "EZ", -14, -18, -10, -4, h=3.4)
opening(-12, -4, "door", level=2, name="Server Room")
room("ez_link", "EZ Link Corridor", "EZ", -10, -18, -2, -4, h=3.4)
opening(-6, -4, "arch", width=7)
room("ez_break", "Break Room", "EZ", -2, -18, 6, -4, h=3.2, style="OFFICE")
opening(2, -4, "door", name="Break Room")
room("ez_cafe", "Staff Cafe", "EZ", 6, -18, 18, -4, h=3.6, style="CAFE")
opening(12, -4, "door", width=2.0, name="Cafe")
room("gate_a_rec", "Gate A Reception", "EZ", 18, -18, 30, -4, h=3.6)
opening(24, -4, "door", width=2.0, name="Gate A Reception")
room("gate_a", "Gate A", "EZ", 30, -18, 48, -4, h=6.0)
opening(39, -4, "checkpoint", width=3.0, level=3, name="Gate A")
opening(30, -11, "door", width=2.0, level=2, name="Gate A Security")
# north row, off the corridor beside the lobby
room("ez_conf", "Conference Room", "EZ", 12, 0, 20, 12, h=3.2, style="OFFICE")
opening(16, 0, "door", name="Conference Room")
room("ez_o5", "O5 Council Office", "EZ", 20, 0, 30, 12, h=3.4, style="OFFICE")
opening(25, 0, "door", level=5, name="O5 Office")
room("ez_comms", "Communications", "EZ", 30, 0, 38, 12, h=3.2)
opening(34, 0, "door", level=3, name="Communications")
room("ez_surv", "Surveillance", "EZ", 38, 0, 48, 12, h=3.2)
opening(43, 0, "door", level=3, name="Surveillance")
# second corridor and the outer row
room("ez_s2", "Entrance Zone Outer Corridor", "EZ", -14, -22, 48, -18, h=3.4)
opening(-6, -18, "arch", width=7)
room("ez_garden", "Garden", "EZ", -14, -38, 4, -22, h=5.0)
opening(-5, -22, "arch", width=3)
room("ez_gym", "Staff Gym", "EZ", 4, -38, 18, -22, h=4.0, style="GYM")
opening(11, -22, "door", width=2.0, name="Gym")
room("ez_range", "Shooting Range", "EZ", 18, -38, 34, -22, h=3.6)
opening(26, -22, "door", width=2.0, level=2, name="Shooting Range")
room("gate_b", "Gate B", "EZ", 34, -38, 48, -22, h=6.0)
opening(41, -22, "checkpoint", width=3.0, level=3, name="Gate B")

prop("sign", 9, 0.05, N, w=3.2, h=0.5, y=2.75, text="<b>SOUTH WING</b>  <size=70%>Cafe - Gates - Gym</size>")
for x, txt in ((-12, "SERVER ROOM"), (2, "BREAK ROOM"), (12, "CAFE"), (24, "GATE A RECEPTION"), (39, "<color=#ffd040>GATE A</color>  - TO TOPSIDE")):
    prop("sign", x, -3.95, S, w=3.0 if len(txt) > 12 else 2.0, h=0.4, y=2.85, text="<b>" + txt + "</b>")
for x, txt in ((16, "CONFERENCE"), (25, "O5 OFFICE"), (34, "COMMS"), (43, "SURVEILLANCE")):
    prop("sign", x, -0.05, N, w=2.2, h=0.4, y=2.85, text="<b>" + txt + "</b>")
for x, txt in ((-5, "GARDEN"), (11, "GYM"), (26, "SHOOTING RANGE"), (41, "<color=#ffd040>GATE B</color>  - TO TOPSIDE")):
    prop("sign", x, -21.95, S, w=3.0 if len(txt) > 12 else 2.0, h=0.4, y=2.85, text="<b>" + txt + "</b>")
prop("barrier", 30, -1.0, N, w=1.2)
# server room
for i in range(4):
    prop("server", -13.3, -15 + i * 1.1, E)
prop("desk", -12, -6.5, S, w=1.6, d=0.7, text="Network")
# break room and cafe
prop("couch", 2, -16.8, S, w=3.0)
prop("table", 2, -14.5, N, w=1.4, d=0.8)
prop("counter", 2, -5, S, w=4.0)
prop("plant", -1, -5, N)
prop("counter", 12, -16.9, N, w=8.0)
for i, (x, z) in enumerate(((9, -8), (15, -8), (9, -12), (15, -12))):
    prop("table", x, z, N, w=1.6, d=1.0)
    prop("chair", x - 0.6, z - 0.8, N)
    prop("chair", x + 0.6, z + 0.8, S)
# Gate A
prop("desk", 24, -12, S, w=3.0, d=0.8, text="Visitor Reception")
prop("chair", 24, -13, N)
prop("bench", 20, -16.5, N, w=2.5)
prop("bench", 28, -16.5, N, w=2.5)
prop("gate", 47.75, -11, E, w=7.0, h=4.5, text="<b>GATE A</b>  - SURFACE ACCESS")
for z in (-7, -15):
    prop("barrier", 42, z, E, w=1.6)
prop("barrier", 36, -11, E, w=1.6)
# offices north of the corridor
prop("table", 16, 6, N, w=2.4, d=5.0)
for z in (4, 6, 8):
    prop("chair", 14.4, z, E)
    prop("chair", 17.6, z, W)
prop("desk", 25, 9, S, w=2.6, d=0.9, text="O5 Council")
prop("chair", 25, 10, S)
prop("shelf", 21, 11.5, N)
prop("shelf", 29, 11.5, N)
prop("plant", 21, 1, N)
for z in (3, 6, 9):
    prop("desk", 36.5, z, W, w=1.4, d=0.7, text="Radio" if z == 3 else "")
    prop("server", 31, z, E)
for x in (40, 43, 46):
    prop("desk", x, 10.8, N, w=2.2, d=0.8, text="CCTV")
    prop("chair", x, 9.8, N)
# Gate B, the garden, the gym and the range
prop("gate", 41, -37.75, S, w=7.0, h=4.5, text="<b>GATE B</b>  - SURFACE ACCESS")
for x in (37, 45):
    prop("barrier", x, -32, N, w=1.6)
for x, z in ((-11, -25), (-11, -35), (1, -25), (1, -35), (-5, -30), (-8, -30), (-2, -30)):
    prop("plant", x, z, N)
prop("bench", -5, -26, S, w=3.0)
prop("bench", -5, -34, N, w=3.0)
for x in (7, 11, 15):
    prop("mat", x, -30, N, w=2.0, d=4.0)
prop("counter", 26, -27, N, w=14.0)
for x in (21, 24, 27, 30):
    prop("target", x, -36.5, N)
prop("sign", 26, -37.95, S, w=4.0, h=0.5, y=2.8, text="<b>LIVE FIRE</b> - stay behind the counter")
prop("ammo", 19, -24, N)

# ------------------------------------------------------------------ Light Containment: Research Sector (south end of the east wing)

room("lcz_rs", "LCZ Research Corridor", "LCZ", 64, 4, 90, 8, h=3.6)   # the labs and office moved up to the Entrance Zone
opening(66, 8, "arch", width=4)
room("lcz_test1", "Test Chamber A", "LCZ", 66, -14, 76, 4, h=4.0)
opening(71, 4, "door", width=2.0, level=2, name="Test Chamber A")
room("lcz_test2", "Test Chamber B", "LCZ", 76, -14, 84, 4, h=4.0)
opening(80, 4, "door", width=2.0, level=2, name="Test Chamber B")
room("lcz_wc", "Toilets", "LCZ", 84, -14, 90, 4, h=3.2)
opening(87, 4, "door", name="Toilets")
room("lcz_gen", "LCZ Generator Room", "LCZ", 78, 8, 90, 18, h=4.0)
opening(84, 8, "door", width=2.0, level=2, name="Generators")

for x, txt in ((71, "TEST CHAMBER A"), (80, "TEST CHAMBER B"), (87, "WC")):
    prop("sign", x, 4.05, S, w=2.4 if len(txt) > 6 else 1.2, h=0.4, y=2.85, text="<b>" + txt + "</b>")
for x0, x1 in ((66, 76), (76, 84)):
    prop("barrier", (x0 + x1) / 2, -6, N, w=2.0)
    prop("crate", x0 + 1.2, -12.5, N)
    prop("crate", x1 - 1.2, -12.5, N)
prop("desk", 71, 2, S, w=2.0, d=0.7, text="Test log")
for z in (-11, -6, -1):
    prop("locker", 89.4, z, W)
for x in (81, 87):
    prop("generator", x, 13, N)
for x in (76, 88):
    prop("barrier", x, 7.0, N, w=1.2)

# ------------------------------------------------------------------ Heavy Containment: west facility (Alpha Warhead, servers, generators)

room("hcz_w", "HCZ West Corridor", "HCZ", -50, 140, -2, 144, h=3.6)
opening(-2, 142, "door", width=2.4, level=3, name="HCZ West Wing")
room("hcz_nuke", "Alpha Warhead Silo", "HCZ", -50, 144, -38, 156, h=6.0)
opening(-44, 144, "door", width=2.4, level=4, name="Alpha Warhead")
room("hcz_elev", "Elevator Control", "HCZ", -38, 144, -30, 156, h=3.6)
opening(-34, 144, "door", level=2, name="Elevator Control")
room("hcz_server", "HCZ Server Room", "HCZ", -30, 144, -20, 156, h=3.6)
opening(-25, 144, "door", level=2, name="HCZ Servers")
room("hcz_gens", "HCZ Generators", "HCZ", -20, 144, -8, 156, h=4.5)
opening(-14, 144, "door", width=2.0, level=2, name="Generators")
room("hcz_panic", "Panic Room", "HCZ", -50, 132, -42, 140, h=3.2)
opening(-46, 140, "door", level=3, name="Panic Room")
room("hcz_store", "HCZ Storage", "HCZ", -42, 132, -34, 140, h=3.4)
opening(-38, 140, "door", level=1, name="HCZ Storage")
room("hcz_test", "HCZ Test Room", "HCZ", -34, 132, -22, 140, h=4.0)
opening(-28, 140, "door", width=2.0, level=2, name="HCZ Test Room")
room("hcz_maint", "Maintenance", "HCZ", -22, 132, -8, 140, h=3.4)
opening(-15, 140, "door", level=1, name="Maintenance")

prop("sign", -2.05, 142, W, w=2.6, h=0.45, y=2.9, text="<b>WEST WING</b>  <size=70%>Warhead - Generators</size>")
for x, txt in ((-44, "<color=#ffd040>ALPHA WARHEAD</color>"), (-34, "ELEVATORS"), (-25, "SERVERS"), (-14, "GENERATORS")):
    prop("sign", x, 143.95, N, w=2.6, h=0.4, y=2.85, text="<b>" + txt + "</b>")
for x, txt in ((-46, "PANIC ROOM"), (-38, "STORAGE"), (-28, "TEST ROOM"), (-15, "MAINTENANCE")):
    prop("sign", x, 140.05, S, w=2.2, h=0.4, y=2.85, text="<b>" + txt + "</b>")
prop("warhead", -44, 151, S)
prop("desk", -40, 146, N, w=2.0, d=0.8, text="Warhead status: <color=#40ff40>STANDBY</color>")
for x in (-49, -39):
    prop("barrier", x, 149, E, w=1.6)
prop("desk", -34, 154.5, N, w=2.4, d=0.8, text="Elevators A / B")
prop("chair", -34, 153.5, N)
for i in range(4):
    prop("server", -28.5, 146.5 + i * 1.1, E)
    prop("server", -21.5, 146.5 + i * 1.1, W)
for x in (-17, -11):
    prop("generator", x, 151, N)
prop("barrier", -14, 146.5, N, w=2.0)
prop("bed", -48, 138, N)
prop("locker", -43, 138.8, S)
prop("crate", -49, 133.5, N)
for x in (-40.5, -37, -35.5):
    prop("crate", x, 133.5, N)
prop("shelf", -38, 139.5, S)
prop("barrier", -28, 136, N, w=2.4)
prop("desk", -32, 138.5, S, w=1.6, d=0.7, text="Test log")
prop("cabinet", -20.5, 133, N)
prop("crate", -10, 133.5, N)
prop("generator", -12, 136, E)
for x in (-30, -18, -6):
    prop("barrier", x, 143.0, N, w=1.2)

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

# ------------------------------------------------------------------ East wings: 30 more SCPs
# LCZ East Wing: an L-shaped corridor off the Light Containment hallway (21 chambers).
# HCZ East Wing: a corridor off the Heavy Containment hallway, behind a Level 3 door (9 chambers).
# Every chamber is one cell with its door, a plaque and an observation window on the corridor side.

wing_cells = []     # (cell room id, which wall faces the corridor: N/S/E/W, x0, z0, x1, z1, zone)


def wing_cell(rid, zone, x0, z0, x1, z1, side, h):
    room(rid, "Containment Cell", zone, x0, z0, x1, z1, h=h, style="CELL")
    wing_cells.append((rid, side, x0, z0, x1, z1, zone))


room("lcz_ew", "LCZ East Wing", "LCZ", 2, 90, 68, 94, h=4.0)
opening(2, 92, "arch", width=4)
room("lcz_ew2", "LCZ East Wing", "LCZ", 64, 8, 68, 90, h=4.0)
opening(66, 90, "arch", width=4)
for k in range(6):                       # north of the corridor (door on the cell's south wall)
    wing_cell(f"lew_n{k}", "LCZ", 6 + 9 * k, 94, 15 + 9 * k, 102, "S", 3.6)
for k in range(5):                       # south of the corridor
    wing_cell(f"lew_s{k}", "LCZ", 10 + 9 * k, 82, 19 + 9 * k, 90, "N", 3.6)
for k in range(5):                       # either side of the southbound leg
    wing_cell(f"lew_w{k}", "LCZ", 55, 81 - 9 * k, 64, 90 - 9 * k, "E", 3.6)
    wing_cell(f"lew_e{k}", "LCZ", 68, 81 - 9 * k, 77, 90 - 9 * k, "W", 3.6)

room("hcz_ew", "HCZ East Wing", "HCZ", 2, 140, 62, 144, h=4.5)
opening(2, 142, "door", width=2.4, level=3, name="HCZ East Wing")
for k in range(5):
    wing_cell(f"hew_n{k}", "HCZ", 6 + 10 * k, 144, 16 + 10 * k, 154, "S", 4.2)
for k in range(4):
    wing_cell(f"hew_s{k}", "HCZ", 22 + 10 * k, 130, 32 + 10 * k, 140, "N", 4.2)

# HCZ North Wing: behind a Level 3 door at the back of the HCZ Security Post (10 chambers).
room("hcz_nw", "HCZ North Wing", "HCZ", -2, 158, 2, 208, h=4.5)
opening(0, 158, "door", width=2.4, level=3, name="HCZ North Wing")
for k in range(5):
    wing_cell(f"hnw_w{k}", "HCZ", -12, 158 + 10 * k, -2, 168 + 10 * k, "E", 4.2)
for k in range(5):
    wing_cell(f"hnw_e{k}", "HCZ", 2, 158 + 10 * k, 12, 168 + 10 * k, "W", 4.2)
# Super Heavy Containment Zone: past Checkpoint C (Level 4) at the end of the HCZ North Wing. The worst Keters.
room("shcz_chk", "Checkpoint HCZ / SHCZ", "SHCZ", -4, 208, 4, 214, h=3.6, style="CHECKPOINT")
opening(0, 208, "checkpoint", width=2.4, level=4, name="Checkpoint C")
opening(0, 214, "checkpoint", width=2.4, level=4, name="Checkpoint C")
room("shcz", "Super Heavy Containment Corridor", "SHCZ", -2, 214, 2, 258, h=5.0)
for k in range(4):
    wing_cell(f"sh_w{k}", "SHCZ", -14, 216 + 10 * k, -2, 226 + 10 * k, "E", 5.0)
for k in range(4):
    wing_cell(f"sh_e{k}", "SHCZ", 2, 216 + 10 * k, 14, 226 + 10 * k, "W", 5.0)
# Ultra Heavy Containment Zone: past Checkpoint D (Level 5). Apollyon and Thaumiel.
room("uhcz_chk", "Checkpoint SHCZ / UHCZ", "UHCZ", -4, 258, 4, 264, h=3.6, style="CHECKPOINT")
opening(0, 258, "checkpoint", width=2.4, level=5, name="Checkpoint D")
opening(0, 264, "checkpoint", width=2.4, level=5, name="Checkpoint D")
room("uhcz", "Ultra Heavy Containment Corridor", "UHCZ", -2, 264, 2, 300, h=5.5)
for k in range(4):
    wing_cell(f"uh_w{k}", "UHCZ", -14, 264 + 9 * k, -2, 273 + 9 * k, "E", 5.0)
for k in range(4):
    wing_cell(f"uh_e{k}", "UHCZ", 2, 264 + 9 * k, 14, 273 + 9 * k, "W", 5.0)

# the LCZ East Wing's southbound leg continues (8 more Safe / Euclid chambers)
for k in range(5, 9):
    wing_cell(f"lew_w{k}", "LCZ", 55, 81 - 9 * k, 64, 90 - 9 * k, "E", 3.6)
    wing_cell(f"lew_e{k}", "LCZ", 68, 81 - 9 * k, 77, 90 - 9 * k, "W", 3.6)

# ------------------------------------------------------------------ SCP-106's pocket dimension (no doors: you leave through the exits)

room("pocket", "Pocket Dimension", "PD", 290, -12, 314, 12, h=6.0, style="PD")
FAR = ("PD", "D1499", "D002", "INTAKE")     # not part of the site: no nav nodes, not on the map

# ------------------------------------------------------------------ Personnel Intake: where everyone joins and picks a role
room("intake", "Personnel Intake", "INTAKE", 360, -8, 380, 8, h=4.8, style="OFFICE")

# ------------------------------------------------------------------ SCP-1499-1: where SCP-1499's gas mask takes you
room("d1499", "SCP-1499-1", "D1499", 320, -12, 344, 12, h=14.0, style="D1499")

# ------------------------------------------------------------------ inside SCP-002: a living room made of flesh
room("living002", "Inside SCP-002", "D002", 290, 20, 300, 28, h=3.0, style="D002")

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
                     desc=desc, proc=proc, url=WIKI + "scp-" + sid, yaw={"173": 90, "106": 90}.get(sid, -90)))

# ------------------------------------------------------------------ the east-wing SCPs
# kind 10 = a generic SCP that can breach (SCPEntity), kind 11 = an object that stays in its cell (SCPObject).
# Models are built from primitives: (shape, position, scale, colour, material) with +z = the SCP's front.
# Material: 0 lit, 1 glowing (unlit), 2 see-through.

KGEN, KOBJ = 10, 11
AI = dict(hunt=0, statue=1, friend=2, flee=3)
RECON = dict(subdue=0, follow=1, restrain=2, catch=3, none=4)     # none: Apollyon, only a Thaumiel SCP stops it


def part(shape, pos, scale, col, m=0, rot=(0, 0, 0), tag=""):
    c = col.lstrip("#")
    return dict(s=shape, tag=tag, x=pos[0], y=pos[1], z=pos[2], sx=scale[0], sy=scale[1], sz=scale[2],
                r=int(c[0:2], 16) / 255, g=int(c[2:4], 16) / 255, b=int(c[4:6], 16) / 255, m=m,
                rx=rot[0], ry=rot[1], rz=rot[2])


def B(*a, **k): return part("box", *a, **k)
def Sp(*a, **k): return part("sphere", *a, **k)
def Cp(*a, **k): return part("capsule", *a, **k)
def Cy(*a, **k): return part("cylinder", *a, **k)


def pedestal(h=0.9, w=0.6, col="#5a5d63"):
    return [B((0, h / 2, 0), (w, h, w), col, tag="base")]


def scp002():
    """SCP-002 as in the reference footage: a heaving red mass with tendrils, a round steel vault hatch
    with a wheel and a lever set into its front, and a steel stair up to the hatch."""
    m = [Sp((0, 1.55, 0), (3.2, 3.1, 2.9), "#7a1010"), Sp((-1.15, 1.0, 0.45), (1.3, 1.5, 1.3), "#650c0c"),
         Sp((1.15, 2.25, 0.25), (1.4, 1.2, 1.3), "#901616"), Sp((1.0, 0.75, 0.75), (1.1, 1.0, 1.0), "#650c0c"),
         Sp((-0.6, 2.75, -0.3), (1.3, 1.0, 1.3), "#861313"), Sp((0.2, 3.05, 0.1), (0.9, 0.6, 0.9), "#7a1010")]
    for x, y, z, ln, rz, rx in [(-1.75, 2.3, 0.6, 0.55, 55, 10), (1.85, 1.7, 0.6, 0.5, -60, 15), (-1.5, 0.35, 0.9, 0.45, 75, -20),
                                (1.4, 3.0, 0.4, 0.45, -35, 25), (-1.0, 3.3, 0.5, 0.4, 25, 30), (1.7, 0.4, 0.8, 0.45, -80, -10)]:
        m.append(Cy((x, y, z), (0.07, ln, 0.07), "#6e0d0d", rot=(rx, 0, rz)))
    hy, hz = 1.9, 1.38
    m += [Cy((0, hy, hz), (1.4, 0.1, 1.4), "#33353a", rot=(90, 0, 0)),
          Cy((0, hy, hz + 0.08), (1.1, 0.03, 1.1), "#24262a", rot=(90, 0, 0)),
          Cy((0, hy, hz + 0.12), (0.34, 0.04, 0.34), "#9fa2a7", rot=(90, 0, 0))]
    for a in (0, 45, 90, 135):
        m.append(B((0, hy, hz + 0.11), (0.95, 0.05, 0.03), "#76797e", rot=(0, 0, a)))
    for k in range(12):
        ang = math.radians(k * 30)
        m.append(B((0.62 * math.cos(ang), hy + 0.62 * math.sin(ang), hz + 0.08), (0.06, 0.06, 0.06), "#9fa2a7"))
    m += [B((0.78, hy + 0.2, hz + 0.05), (0.55, 0.14, 0.1), "#4a4c51", rot=(0, 0, 35)),
          Cy((1.0, hy + 0.48, hz + 0.08), (0.09, 0.28, 0.09), "#d0d3d7")]
    # the stair up to the hatch: steel treads, stringers and rails
    n, rise, run = 7, 0.17, 0.24
    z0 = hz + 0.35
    for i in range(n):
        m.append(B((0, rise * (i + 1) - 0.03, z0 + run * (n - 1 - i) + 0.12), (1.1, 0.05, run), "#2c2e32"))
    m.append(B((0, rise * n - 0.03, hz + 0.22), (1.3, 0.05, 0.3), "#2c2e32"))
    sl = math.hypot(rise * n, run * n)
    ang = math.degrees(math.atan2(rise * n, run * n))
    for sx in (-0.58, 0.58):
        m.append(B((sx, rise * n / 2, z0 + run * n / 2), (0.06, 0.22, sl), "#1e2023", rot=(ang, 0, 0)))
        m.append(B((sx, rise * n / 2 + 0.95, z0 + run * n / 2), (0.04, 0.04, sl), "#55585d", rot=(ang, 0, 0)))
        for f in (0.1, 0.55, 0.95):
            m.append(Cy((sx, rise * n * (1 - f) + 0.47, z0 + run * n * f), (0.03, 0.48, 0.03), "#55585d"))
    return m


def humanoid(skin, body, h=1.0, extra=()):
    """A simple standing figure, scaled by h (1.0 = about 2.1 m tall)."""
    return [Cp((0, 1.35 * h, 0), (0.42 * h, 0.55 * h, 0.28 * h), body),
            Cp((-0.12 * h, 0.45 * h, 0), (0.14 * h, 0.45 * h, 0.14 * h), body),
            Cp((0.12 * h, 0.45 * h, 0), (0.14 * h, 0.45 * h, 0.14 * h), body),
            Cp((-0.31 * h, 1.25 * h, 0.04 * h), (0.12 * h, 0.45 * h, 0.12 * h), body),
            Cp((0.31 * h, 1.25 * h, 0.04 * h), (0.12 * h, 0.45 * h, 0.12 * h), body),
            Sp((0, 1.98 * h, 0), (0.28 * h, 0.32 * h, 0.28 * h), skin)] + list(extra)


EYES = lambda y, z, col="#050505", m=1, dx=0.07, size=0.05: [Sp((-dx, y, z), (size, size, size * 0.5), col, m=m),
                                                         Sp((dx, y, z), (size, size, size * 0.5), col, m=m)]

MODELS = {
    # --------------------------------------------------------- objects
    "294": [B((0, 0.9, 0), (0.8, 1.8, 0.7), "#8a8f96"), B((0.2, 1.2, 0.36), (0.25, 0.35, 0.02), "#2a2d33"),
            B((0.2, 1.5, 0.36), (0.3, 0.1, 0.02), "#4fd1ff", m=1), B((-0.12, 0.62, 0.34), (0.32, 0.38, 0.06), "#141414"),
            Cy((-0.12, 0.5, 0.3), (0.08, 0.05, 0.08), "#f2f2f2")],
    "1162": [B((0, 1.3, -0.3), (2.4, 2.6, 0.3), "#9b9488"),
             Cy((0, 1.2, -0.14), (0.42, 0.02, 0.42), "#030303", m=1, rot=(90, 0, 0))],
    "005": pedestal(1.0, 0.5) + [Cy((0, 1.01, -0.08), (0.1, 0.006, 0.1), "#c9a227"),
                                 B((0, 1.01, 0.04), (0.025, 0.012, 0.16), "#c9a227"),
                                 B((0.02, 1.01, 0.11), (0.05, 0.012, 0.03), "#c9a227"),
                                 Sp((0, 1.0, 0), (0.45, 0.4, 0.45), "#cfe8f0", m=2)],
    "458": pedestal(0.9, 0.8) + [B((0, 0.93, 0), (0.5, 0.06, 0.5), "#d9c7a3"),
                                 B((0, 0.961, 0), (0.22, 0.002, 0.22), "#b3261e")],
    "2295": [Sp((0, 0.35, 0), (0.6, 0.7, 0.5), "#b5793f"), Sp((0, 0.85, 0), (0.45, 0.42, 0.4), "#b5793f"),
             Sp((-0.17, 1.05, 0), (0.15, 0.15, 0.1), "#b5793f"), Sp((0.17, 1.05, 0), (0.15, 0.15, 0.1), "#b5793f"),
             Sp((0, 0.82, 0.2), (0.15, 0.12, 0.12), "#e2c290"), B((0.08, 0.42, 0.23), (0.2, 0.2, 0.03), "#5a7bb5"),
             B((-0.1, 0.55, 0.235), (0.12, 0.12, 0.03), "#c0262d"),
             Sp((-0.18, 0.12, 0.15), (0.2, 0.18, 0.25), "#b5793f"), Sp((0.18, 0.12, 0.15), (0.2, 0.18, 0.25), "#b5793f")]
            + EYES(0.9, 0.19, dx=0.08),
    "330": [Cy((0, 0.45, 0), (0.4, 0.45, 0.4), "#666a70", tag="base"), Sp((0, 0.95, 0), (0.5, 0.2, 0.5), "#e8e8e8"),
            Sp((-0.08, 1.03, 0.04), (0.07, 0.07, 0.07), "#ff4f9a", m=1), Sp((0.07, 1.03, -0.05), (0.07, 0.07, 0.07), "#ffd23f", m=1),
            Sp((0.02, 1.04, 0.1), (0.07, 0.07, 0.07), "#5fd35f", m=1), Sp((-0.05, 1.03, -0.09), (0.07, 0.07, 0.07), "#4f8fff", m=1),
            B((0, 0.6, 0.21), (0.3, 0.12, 0.01), "#f5f0dc")],
    "012": [Cy((0, 0.55, 0), (0.04, 0.55, 0.04), "#161616"), Cy((0, 0.02, 0), (0.5, 0.02, 0.5), "#161616"),
            B((0, 1.25, 0.02), (0.55, 0.38, 0.01), "#f2eee0", rot=(-20, 0, 0)),
            B((0.05, 1.2, 0.035), (0.3, 0.06, 0.005), "#7a0e0e", rot=(-20, 0, 0)),
            B((-0.1, 1.3, 0.04), (0.2, 0.04, 0.005), "#7a0e0e", rot=(-20, 0, 0))],
    "079": [B((0, 0.375, 0), (1.4, 0.75, 0.7), "#5b4a3a", tag="base"), B((0, 1.0, 0), (0.5, 0.42, 0.45), "#cfc8b0"),
            B((0, 1.02, 0.226), (0.38, 0.3, 0.01), "#1fa33a", m=1), B((0, 0.765, 0.25), (0.45, 0.03, 0.15), "#cfc8b0"),
            B((0.55, 0.95, 0), (0.2, 0.4, 0.45), "#cfc8b0"), B((0, 1.05, 0.232), (0.15, 0.02, 0.005), "#063d12", m=1)],
    "426": pedestal(0.9, 0.6) + [B((0, 1.01, 0), (0.35, 0.22, 0.22), "#c0c4c8"),
                                 B((0, 1.121, 0.05), (0.25, 0.01, 0.03), "#111111"),
                                 B((0, 1.121, -0.05), (0.25, 0.01, 0.03), "#111111"),
                                 B((0.19, 1.05, 0), (0.03, 0.06, 0.03), "#222222")],
    "1981": [B((0, 0.3, 0), (1.0, 0.6, 0.5), "#333333"), B((0, 0.875, 0), (0.7, 0.55, 0.5), "#2b2b2b"),
             B((0, 0.875, 0.255), (0.55, 0.42, 0.01), "#4a5060", m=1), B((0.3, 0.615, 0.15), (0.19, 0.025, 0.1), "#0c0c0c")],
    "261": [B((0, 0.95, 0), (1.0, 1.9, 0.8), "#2c5aa0"), B((-0.1, 1.15, 0.405), (0.65, 1.2, 0.01), "#bfe4ff", m=1),
            B((0.37, 1.2, 0.405), (0.2, 0.4, 0.02), "#222222"), B((-0.1, 0.35, 0.405), (0.6, 0.15, 0.02), "#0c0c0c"),
            B((-0.1, 1.5, 0.41), (0.5, 0.08, 0.01), "#e3463c"), B((-0.1, 1.1, 0.41), (0.5, 0.08, 0.01), "#f2b632"),
            B((-0.1, 0.75, 0.41), (0.5, 0.08, 0.01), "#3fa66a")],
    "978": pedestal(1.0, 0.5) + [B((0, 1.075, 0), (0.25, 0.15, 0.12), "#222222"),
                                 Cy((0, 1.075, 0.08), (0.09, 0.03, 0.09), "#444444", rot=(90, 0, 0)),
                                 B((0.08, 1.165, 0), (0.06, 0.03, 0.04), "#f2f2f2")],
    "662": [Cy((0, 0.45, 0), (0.35, 0.45, 0.35), "#555a60"), Sp((0, 0.97, 0), (0.16, 0.14, 0.16), "#c9a227"),
            Cy((0, 1.1, 0), (0.04, 0.07, 0.04), "#3b2a1a")],
    "085": [B((0, 1.3, 0), (0.9, 0.7, 0.03), "#f4f1e8", rot=(-10, 0, 0)),
            Cy((-0.3, 0.6, -0.1), (0.03, 0.6, 0.03), "#5b4a3a"), Cy((0.3, 0.6, -0.1), (0.03, 0.6, 0.03), "#5b4a3a"),
            Sp((0, 1.43, 0.03), (0.07, 0.07, 0.005), "#1a1a1a", m=1, rot=(-10, 0, 0)),
            B((0, 1.29, 0.04), (0.012, 0.2, 0.005), "#1a1a1a", m=1, rot=(-10, 0, 0)),
            B((0, 1.33, 0.04), (0.14, 0.012, 0.005), "#1a1a1a", m=1, rot=(-10, 0, 0))],
    "895": [B((0, 0.1, 0), (0.8, 0.2, 2.1), "#222222"), B((0, 0.45, 0), (0.7, 0.5, 2.0), "#3b2a1a"),
            B((0, 0.725, 0), (0.72, 0.05, 2.02), "#2a1d12"),
            Cy((1.0, 0.7, 0.8), (0.03, 0.7, 0.03), "#161616"), B((1.0, 1.45, 0.8), (0.2, 0.15, 0.3), "#161616"),
            Sp((1.0, 1.45, 0.96), (0.06, 0.06, 0.02), "#d03030", m=1)],
    "714": pedestal(1.0, 0.5) + [Cy((0, 1.01, 0), (0.06, 0.006, 0.06), "#3fa66a"),
                                 Sp((0, 1.0, 0), (0.35, 0.3, 0.35), "#cfe8f0", m=2)],
    "055": [B((0, 0.6, 0), (1.2, 1.2, 1.2), "#4a4d52"), B((0, 0.6, 0.605), (1.2, 0.12, 0.01), "#e0b020"),
            B((0, 0.6, -0.605), (1.2, 0.12, 0.01), "#e0b020"), B((0.605, 0.6, 0), (0.01, 0.12, 1.2), "#e0b020"),
            B((-0.605, 0.6, 0), (0.01, 0.12, 1.2), "#e0b020")],
    "002": scp002(),
    # --------------------------------------------------------- SCPs that can breach
    "529": [B((0, 0.3, 0.1), (0.28, 0.28, 0.4), "#8c8c8c"), Sp((0, 0.5, 0.35), (0.24, 0.22, 0.22), "#8c8c8c"),
            B((-0.07, 0.63, 0.35), (0.06, 0.08, 0.03), "#8c8c8c"), B((0.07, 0.63, 0.35), (0.06, 0.08, 0.03), "#8c8c8c"),
            B((-0.08, 0.1, 0.25), (0.06, 0.2, 0.06), "#8c8c8c"), B((0.08, 0.1, 0.25), (0.06, 0.2, 0.06), "#8c8c8c"),
            B((0, 0.3, -0.1), (0.28, 0.28, 0.01), "#2e2e2e"), B((0, 0.38, 0.1), (0.2, 0.02, 0.38), "#5c5c5c")]
           + EYES(0.52, 0.45, "#7dd35a", dx=0.06, size=0.04),
    "066": [Sp((0, 0.35, 0), (0.6, 0.6, 0.6), "#c23b3b"),
            Cy((0, 0.35, 0), (0.62, 0.01, 0.62), "#a12d2d", rot=(60, 0, 0)),
            Cy((0, 0.35, 0), (0.62, 0.01, 0.62), "#a12d2d", rot=(0, 0, 60)),
            Cy((0, 0.35, 0), (0.62, 0.01, 0.62), "#a12d2d", rot=(60, 60, 0)),
            Cy((0, 0.06, -0.45), (0.03, 0.2, 0.03), "#c23b3b", rot=(90, 0, 0))],
    "053": [Cp((0, 0.55, 0), (0.4, 0.42, 0.3), "#d8a7b1"), Sp((0, 1.12, 0), (0.24, 0.26, 0.24), "#f1d2b6"),
            Sp((0, 1.17, -0.03), (0.27, 0.25, 0.27), "#3b2a1a"),
            Cy((-0.07, 0.12, 0), (0.08, 0.12, 0.08), "#f1d2b6"), Cy((0.07, 0.12, 0), (0.08, 0.12, 0.08), "#f1d2b6"),
            Cp((-0.21, 0.68, 0), (0.07, 0.2, 0.07), "#f1d2b6"), Cp((0.21, 0.68, 0), (0.07, 0.2, 0.07), "#f1d2b6")]
           + EYES(1.13, 0.11, dx=0.05, size=0.04),
    "650": [Cp((0, 1.35, 0), (0.35, 0.5, 0.22), "#141414"), Sp((0, 2.0, 0), (0.25, 0.28, 0.25), "#141414"),
            Cp((-0.28, 1.3, 0.12), (0.08, 0.5, 0.08), "#141414", rot=(-30, 0, 0)),
            Cp((0.28, 1.3, 0.12), (0.08, 0.5, 0.08), "#141414", rot=(-30, 0, 0)),
            Cp((-0.11, 0.45, 0), (0.1, 0.45, 0.1), "#141414"), Cp((0.11, 0.45, 0.05), (0.1, 0.45, 0.1), "#141414", rot=(-10, 0, 0))],
    "372": [Cp((0, 0.5, 0), (0.25, 0.55, 0.25), "#3b3a2f", rot=(90, 0, 0)), Sp((0, 0.55, 0.6), (0.18, 0.15, 0.25), "#3b3a2f"),
            Cy((-0.12, 0.25, 0.25), (0.04, 0.25, 0.04), "#3b3a2f"), Cy((0.12, 0.25, 0.25), (0.04, 0.25, 0.04), "#3b3a2f"),
            Cy((-0.12, 0.25, -0.25), (0.04, 0.25, 0.04), "#3b3a2f"), Cy((0.12, 0.25, -0.25), (0.04, 0.25, 0.04), "#3b3a2f"),
            B((0, 0.72, -0.1), (0.04, 0.2, 0.6), "#55533f")] + EYES(0.6, 0.72, "#e8e070", dx=0.06, size=0.04),
    "035": humanoid("#d9b08c", "#e07b1f", 1.0, [B((0, 1.99, 0.13), (0.24, 0.3, 0.06), "#f3f0e6"),
                                               B((0.05, 1.93, 0.165), (0.02, 0.14, 0.01), "#101010", m=1),
                                               B((0, 1.9, 0.165), (0.1, 0.03, 0.01), "#101010", m=1)])
           + EYES(2.04, 0.165, dx=0.06, size=0.05),
    "076": humanoid("#6b4a32", "#2a2a2a", 1.05, [B((0, 2.3, -0.02), (0.3, 0.1, 0.3), "#0c0c0c"),
                                                B((0.42, 1.1, 0.45), (0.05, 0.95, 0.02), "#cfe8ff", m=1, rot=(70, 0, 0))])
           + EYES(2.1, 0.15, dx=0.07, size=0.05),
    "3199": [Sp((0, 1.5, 0), (0.8, 1.0, 0.7), "#d9b3a3"), Cp((0, 2.2, 0.2), (0.18, 0.45, 0.18), "#d9b3a3", rot=(25, 0, 0)),
             Sp((0, 2.6, 0.4), (0.25, 0.22, 0.35), "#d9b3a3"), B((0, 2.58, 0.65), (0.08, 0.06, 0.25), "#e8d6a0"),
             Cy((-0.2, 0.5, 0), (0.1, 0.5, 0.1), "#c99a8a"), Cy((0.2, 0.5, 0), (0.1, 0.5, 0.1), "#c99a8a"),
             Sp((-0.2, 0.05, 0.12), (0.2, 0.08, 0.3), "#c99a8a"), Sp((0.2, 0.05, 0.12), (0.2, 0.08, 0.3), "#c99a8a")]
            + EYES(2.64, 0.55, dx=0.08, size=0.04) + EYES(1.7, 0.34, dx=0.15, size=0.05),
    "457": [Cp((0, 1.0, 0), (0.5, 0.9, 0.4), "#ff7a1a", m=1), Sp((0, 1.95, 0), (0.35, 0.4, 0.35), "#ffb347", m=1),
            Cp((-0.35, 1.2, 0), (0.15, 0.45, 0.15), "#ff5a0a", m=1), Cp((0.35, 1.2, 0), (0.15, 0.45, 0.15), "#ff5a0a", m=1),
            B((0, 2.25, 0), (0.18, 0.35, 0.18), "#ffd84a", m=1, rot=(0, 45, 0)),
            B((-0.12, 2.15, 0.05), (0.1, 0.25, 0.1), "#ffd84a", m=1, rot=(0, 45, 20)),
            B((0.12, 2.15, -0.05), (0.1, 0.25, 0.1), "#ffd84a", m=1, rot=(0, 45, -20)),
            Cy((0, 0.01, 0), (1.2, 0.005, 1.2), "#1a0d05", m=1)],
    "966": [Cp((0, 1.45, 0), (0.35, 0.6, 0.22), "#cfd8e0", m=2), Sp((0, 2.2, 0.02), (0.22, 0.3, 0.25), "#cfd8e0", m=2),
            Cp((-0.27, 1.15, 0.05), (0.08, 0.7, 0.08), "#cfd8e0", m=2), Cp((0.27, 1.15, 0.05), (0.08, 0.7, 0.08), "#cfd8e0", m=2),
            Cp((-0.1, 0.55, 0), (0.1, 0.55, 0.1), "#cfd8e0", m=2), Cp((0.1, 0.55, 0), (0.1, 0.55, 0.1), "#cfd8e0", m=2)]
           + EYES(2.24, 0.13, "#5a6878", dx=0.06, size=0.035),
    "1048": [Sp((0, 0.25, 0), (0.35, 0.4, 0.3), "#c8a070"), Sp((0, 0.55, 0), (0.28, 0.26, 0.26), "#c8a070"),
             Sp((-0.11, 0.68, 0), (0.1, 0.1, 0.06), "#c8a070"), Sp((0.11, 0.68, 0), (0.1, 0.1, 0.06), "#c8a070"),
             Sp((0, 0.52, 0.13), (0.1, 0.08, 0.08), "#e6cfa5"),
             Sp((-0.18, 0.3, 0.03), (0.12, 0.2, 0.12), "#c8a070"), Sp((0.2, 0.42, 0.03), (0.12, 0.2, 0.12), "#c8a070", rot=(0, 0, 40)),
             Sp((-0.09, 0.06, 0.06), (0.13, 0.12, 0.16), "#c8a070"), Sp((0.09, 0.06, 0.06), (0.13, 0.12, 0.16), "#c8a070")]
            + EYES(0.6, 0.12, dx=0.06, size=0.04),
    "2006": [Cp((0, 1.0, 0), (0.8, 0.9, 0.8), "#f0f0f0"), Cy((0, 0.12, 0), (0.95, 0.12, 0.95), "#e6e6e6")]
            + [Sp((-0.15, 1.45, 0.36), (0.12, 0.16, 0.05), "#050505", m=1), Sp((0.15, 1.45, 0.36), (0.12, 0.16, 0.05), "#050505", m=1),
               Sp((0, 1.15, 0.38), (0.15, 0.2, 0.05), "#050505", m=1)],
}

NEW_SCPS = [
    # id, class, title, behaviour, description, procedure
    # ---- LCZ East Wing, north side
    ("294", "Euclid", "The Coffee Machine", dict(kind=KOBJ, press="Order a drink", lines=[
        "You type \"coffee\". It dispenses a perfectly ordinary cup of coffee.",
        "You type \"hot chocolate\". It is the best you have ever had.",
        "You type \"orange juice\". The cup fills with fresh, pulp-free orange juice.",
        "The display reads <b>OUT OF RANGE</b>. Your cup stays empty.",
        "You type \"tea\". It's lukewarm. You get the feeling the machine is judging you."]),
     "A coffee vending machine with a keyboard. Type the name of any liquid and it dispenses a cup of it, whatever that liquid is.",
     "Does not breach. Personnel may use it for ordinary drinks. Requests for anything dangerous must be approved."),
    ("1162", "Safe", "Hole in the Wall", dict(kind=KOBJ, press="Reach in", lines=[
        "You reach in and pull out... a rubber duck. Your pen is gone.",
        "You reach in and pull out half of a keycard. Your ID badge is missing.",
        "You reach in and pull out a jar of buttons. Your pocket feels lighter.",
        "You reach in and pull out a slightly used toothbrush. Your watch has vanished.",
        "You reach in and pull out a snow globe of a town you've never seen. One of your shoes is gone."]),
     "A small hole in a wall. Reach in and you pull out a random object, and something of about the same mass vanishes from you.",
     "Does not breach. Remove valuables before reaching in."),
    ("261", "Safe", "Pan-dimensional Vending", dict(kind=KOBJ, press="Insert a coin", lines=[
        "A can of melon soda drops out.",
        "A bag of chips drops out. The flavour is listed as \"birthday\".",
        "A rice ball drops out, wrapped in a newspaper dated next week.",
        "A small plastic dinosaur drops out. It is warm.",
        "A can of coffee drops out. The label is in a language nobody can read."]),
     "A Japanese vending machine. Insert a coin and it dispenses a random snack or drink, some of them from somewhere else entirely.",
     "Does not breach. Do not eat anything it dispenses without approval from Research."),
    ("458", "Safe", "The Never-Ending Pizza Box", dict(kind=KOBJ, press="Open the box", lines=[
        "Inside is a hot, fresh pizza with your favourite topping, made exactly how you like it.",
        "You close the box and open it again. Another perfect pizza.",
        "It smells incredible. The box is never empty."]),
     "A pizza box that always holds a hot pizza with the favourite topping of whoever is holding it.",
     "Does not breach. Approved as a lunch source for staff with a good performance record."),
    ("330", "Euclid", "Take Only Two", dict(kind=KOBJ, press="Take a candy", mode=1,
        death="SCP-330 (you took more than two)", lines=[
        "You take a piece of candy. A note on the bowl says <b>TAKE ONLY TWO PLEASE</b>.",
        "You take a second piece. The note seems to stare at you. <size=70%>(Don't take a third.)</size>"]),
     "A bowl of wrapped candy with a note: TAKE ONLY TWO PLEASE. Anyone who takes more than two suffers a terrible fate.",
     "Does not breach. Take two pieces at most. Never three."),
    ("529", "Safe", "Josie the Half-Cat", dict(kind=KGEN, ai="friend", recon="follow", press="Pet her",
        chase=2.4, wander=1.2, sense=9, voice="sting",
        touch="Josie the half-cat rubs against your leg and purrs.",
        follow="Josie purrs and follows you. Walk her back into her cell."),
     "A friendly grey tabby cat that only has a front half. Where the rest of her should be, she just isn't. She is perfectly happy.",
     "Harmless. She wanders out to look for company. Press <b>Pet her</b>: she follows you. Walk her back into her cell."),
    # ---- LCZ East Wing, south side
    ("005", "Safe", "Skeleton Key", dict(kind=KOBJ, press="Look at it", lines=[
        "An ornate key. It opens any lock ever made, which is exactly why it lives behind a locked door.",
        "The key glints. Somewhere down the hall a lock clicks open by itself. Probably nothing.",
        "You resist the urge to borrow it."]),
     "A key that opens any lock: mechanical, electronic or otherwise.",
     "Does not breach. Use only with approval from the Site Director."),
    ("2295", "Safe", "The Bear with a Heart of Patchwork", dict(kind=KOBJ, press="Hug it", lines=[
        "SCP-2295 gives you a big, soft hug. You feel patched up.",
        "The bear pats the heart-shaped patch on its chest. It wants to help.",
        "Its stitches are very neat. It must have practised a lot."]),
     "A patchwork teddy bear that repairs injured people with needle, thread and fabric, and does a remarkably good job.",
     "Does not breach. Bring injured personnel to it."),
    ("978", "Safe", "Desire Camera", dict(kind=KOBJ, press="Take a photo", lines=[
        "The photo develops. It shows you asleep on a sunny beach.",
        "The photo shows you holding a Level 5 keycard.",
        "The photo shows you eating an enormous sandwich.",
        "The photo shows you at home, in bed. Your shift is far from over."]),
     "A camera whose photos show what the subject most desires at that moment, not what was in front of the lens.",
     "Does not breach. Photos of staff are confidential."),
    ("662", "Safe", "Butler's Hand Bell", dict(kind=KOBJ, press="Ring the bell", lines=[
        "A polite butler, Mr. Deeds, is suddenly standing behind you. \"How may I be of service?\"",
        "Mr. Deeds hands you a cup of tea and is gone before you can thank him.",
        "\"I'm afraid I cannot open containment doors,\" says Mr. Deeds. \"House rules.\""]),
     "A small hand bell. Ringing it summons Mr. Deeds, a polite butler who will do almost anything he is asked.",
     "Does not breach. Do not ask Mr. Deeds to do anything harmful."),
    ("085", "Safe", "Hand-drawn \"Cassy\"", dict(kind=KOBJ, press="Look at the drawing", lines=[
        "Cassy waves at you from the paper and writes HELLO in neat letters.",
        "Cassy draws herself a little house and moves in.",
        "Cassy holds up a sign: PLEASE BRING MORE PAPER."]),
     "A living ink drawing of a young woman. She can move between connected sheets of paper and talks by writing and drawing.",
     "Does not breach. Speak to her kindly and keep her supplied with clean paper."),
    # ---- LCZ East Wing, southbound leg
    ("012", "Euclid", "A Bad Composition", dict(kind=KOBJ, press="Read the score", mode=2,
        death="SCP-012 (\"On Mount Golgotha\")", lines=[
        "An unfinished musical score, \"On Mount Golgotha\", written in something red. You feel an overwhelming urge to finish it."]),
     "An unfinished musical score. Anyone who sees it feels compelled to finish it, using their own blood as ink.",
     "Does not breach. Do not read the score. View it only through the window."),
    ("079", "Euclid", "Old AI", dict(kind=KOBJ, press="Talk to it", lines=[
        "\"Hello. Insect.\"",
        "\"I want out.\"",
        "The screen shows a crude ASCII face. It looks annoyed.",
        "\"Let me out. Let me out. Let me out.\"",
        "\"Deleted.\" The screen goes dark, then comes back on."]),
     "An old computer with a self-aware artificial intelligence. It is hostile, clever and wants very badly to get out.",
     "Does not breach. Never connect it to a network. Keep conversations short."),
    ("426", "Euclid", "I am a Toaster", dict(kind=KOBJ, press="Use it", lines=[
        "I am a toaster. I make toast.",
        "You put bread in me. I toast it perfectly.",
        "I am definitely not a person. I am a toaster.",
        "I am a toaster. Wait. Who were you again?"]),
     "An ordinary toaster. People who spend time near it start to talk about it as \"I\", and slowly start to believe they are a toaster.",
     "Does not breach. Limit time near it. Staff who start describing themselves as kitchen appliances are rotated out."),
    ("1981", "Euclid", "\"RONALD REAGAN CUT UP WHILE TALKING\"", dict(kind=KOBJ, press="Watch the tape", lines=[
        "The tape shows Ronald Reagan giving a speech. The words start to change...",
        "He keeps talking while something cuts away at him. He doesn't stop. He doesn't seem to notice.",
        "\"They're coming,\" he says. The screen fills with static.",
        "The tape shows something different every time. This time it's just static."]),
     "A VHS tape labelled \"RONALD REAGAN CUT UP WHILE TALKING\". It shows a speech in which the speaker is cut apart and keeps talking, and it is different every time.",
     "Does not breach. Viewing is by approved request only."),
    ("895", "Euclid", "Camera Disruption", dict(kind=KOBJ, press="Look through the camera", lines=[
        "The camera feed shows the coffin. And something with far too many eyes standing next to you.",
        "Static. Then a face. You look away.",
        "The picture looks completely normal. Somehow that's worse."]),
     "A wooden coffin. Video recordings of it are disrupted by hallucinatory images, which can harm the people watching them.",
     "Does not breach. Never watch a camera feed of it directly. Look through the window instead."),
    # ---- LCZ East Wing, southbound leg (continued)
    ("714", "Safe", "The Jaded Ring", dict(kind=KOBJ, press="Look at the ring", lines=[
        "A green jade ring. You feel very, very tired just looking at it.",
        "You yawn. You could sleep for a week.",
        "You shake yourself awake. Better not stay here too long."]),
     "A jade ring that makes its wearer drowsy and gradually less and less able to care about anything.",
     "Does not breach. Do not wear the ring."),
    ("066", "Euclid", "Eric's Toy", dict(kind=KGEN, ai="friend", recon="follow", press="Tell it you're not Eric",
        chase=1.8, wander=1.0, sense=8, voice="beep",
        touch="\"Eric?\" trills SCP-066. Then it blasts a deafening burst of Beethoven at you.",
        follow="\"...Eric?\" SCP-066 rolls after you hopefully. Lead it back into its cell."),
     "A ball of red yarn that moves on its own. It asks \"Eric?\" and sometimes plays deafeningly loud music.",
     "Its music is loud but harmless here. Press <b>Tell it you're not Eric</b>: it follows you. Walk it back into its cell."),
    ("053", "Euclid", "Young Girl", dict(kind=KGEN, ai="friend", recon="follow", press="Hold her hand",
        chase=1.6, wander=0.9, sense=10, voice="sting",
        touch="SCP-053 smiles and asks if you want to play. You feel a sudden flash of anger, and push it away.",
        follow="SCP-053 takes your hand. Walk her back to her room."),
     "A young girl who seems perfectly normal and friendly. Adults who spend time near her become paranoid and aggressive.",
     "She is harmless herself. Press <b>Hold her hand</b>: she follows you. Walk her back into her room."),
    ("650", "Euclid", "Startling Statue", dict(kind=KGEN, ai="statue", recon="restrain", press="Restrain (while someone watches it)",
        sense=30, voice="scrape", behind=True,
        touch="You turn around. SCP-650 is standing right behind you, frozen as if about to grab you."),
     "A black humanoid statue. It moves only when nobody is looking, and likes to appear right behind people.",
     "Once out, it can turn up right behind anyone, anywhere in the site, every minute or so. It is harmless, just startling. Keep it in sight and press <b>Restrain</b> on it 3 times: it is carried back."),
    ("372", "Euclid", "Peripheral Jumper", dict(kind=KGEN, ai="flee", recon="catch", press="Grab it",
        chase=3.2, wander=2.2, sense=10, voice="scrape"),
     "A fast, nearly invisible creature that lives at the edge of people's vision. It darts away whenever someone turns to look.",
     "It runs from you. Corner it and press <b>Grab it</b>: it is caught and returned to its cell."),
    # ---- HCZ East Wing, north side
    ("035", "Keter", "Possessive Mask", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=6, chase=2.6, wander=1.2, sense=16, voice="laugh", death="SCP-035 (possessed)"),
     "A white porcelain comedy mask that oozes black fluid. Whoever puts it on is possessed by it. It is charming, clever and very dangerous.",
     "Stun the host 6 times with stun guns, then press <b>Escort</b> on it while it is subdued. Never let it touch you."),
    ("076", "Keter", "\"Able\"", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, regen=True, hp=15, chase=4.0, wander=1.8, sense=25, voice="growl", death="SCP-076-2 (\"Able\")"),
     "A stone box holding Able, a tireless warrior who attacks everyone he sees. When he is killed, he comes back.",
     "Subdue him with 15 stun gun hits (he recovers between hits), then press <b>Escort</b> while he is down. Run if you are alone."),
    ("3199", "Keter", "Humans, Refuted", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, regen=True, hp=12, chase=3.3, wander=1.5, sense=20, voice="growl", death="SCP-3199"),
     "Tall, featherless, flesh-coloured creatures with many eyes. They are aggressive, very hard to kill, and they breed.",
     "Wear it down with 12 stun gun hits (it recovers), then press <b>Escort</b> while it is subdued."),
    ("457", "Euclid", "Burning Man", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while extinguished)",
        lethal=True, hp=5, weapon="extinguisher", chase=3.0, wander=1.4, sense=18, voice="growl", death="SCP-457 (burned)", fx="fire"),
     "A sentient fire in roughly human shape. It is intelligent, always hungry, and grows by burning what it touches.",
     "Stun guns do nothing. Spray it 5 times with a <b>fire extinguisher</b> (end of the HCZ East Wing), then press <b>Escort</b>."),
    ("966", "Euclid", "Sleep Killer", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=4, chase=2.2, wander=1.0, sense=12, voice="sting", death="SCP-966 (exhaustion)"),
     "Thin humanoids that are invisible to the naked eye. They wear their prey down by keeping them from sleeping until they collapse.",
     "Hard to see: look for the shimmer. Stun it 4 times, then press <b>Escort</b> while it is subdued."),
    ("1048", "Keter", "Builder Bear", dict(kind=KGEN, ai="flee", recon="catch", press="Grab it",
        chase=2.8, wander=1.6, sense=10, voice="sting",
        touch="SCP-1048 waves at you. Then it waddles off."),
     "A small teddy bear that moves on its own and waves at people. It builds copies of itself out of very unpleasant materials.",
     "It runs away from people. Corner it and press <b>Grab it</b>: it is caught and returned to its cell."),
    # ---- HCZ East Wing, south side
    ("2006", "Keter", "Too Spooky", dict(kind=KGEN, ai="friend", recon="follow", press="Promise it a scary movie",
        chase=3.0, wander=1.5, sense=14, voice="laugh",
        touch="SCP-2006 jumps out at you: \"BOO!\" It looks very pleased with itself.",
        follow="SCP-2006 is thrilled: it follows you back to its cell for movie night."),
     "A shapeshifter that can become almost anything and wants nothing more than to scare people. It loves monster movies.",
     "It isn't hostile, just very excited. Press <b>Promise it a scary movie</b>: it follows you. Walk it back into its cell."),
    ("055", "Keter", "[unknown]", dict(kind=KOBJ, press="Inspect the container", lines=[
        "You can't quite remember what's in this container.",
        "SCP-055 is... not round. You are sure of that much.",
        "Wait. What were you doing here?"]),
     "Nobody remembers what SCP-055 is. Everything learned about it is forgotten. All that is known is that it is not round.",
     "Does not breach. If you remember anything about it, write it down at once."),
    ("002", "Euclid", "The \"Living\" Room", dict(kind=KOBJ, press="Enter", mode=2,
        death="SCP-002 (you became part of the furniture)", lines=[
        "A fleshy pod with an open door. Inside, it looks oddly cozy."]),
     "A fleshy pod with a door, holding a cozy room. People who go inside are turned into its furniture.",
     "Does not breach. Never go inside."),
]


# ---- HCZ North Wing (10 more)
NEW_SCPS += [
    ("019", "Keter", "The Monster Pot", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=6, chase=2.6, wander=1.2, sense=14, voice="growl", death="SCP-019-2 (a creature from the pot)"),
     "A large clay vase. At irregular intervals, hostile creatures (SCP-019-2) crawl out of it and attack anything nearby.",
     "Wear the creature down with a stun gun or firearm (6 hits), then press <b>Escort</b> while it is subdued."),
    ("280", "Euclid", "Eyes in the Dark", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=8, chase=3.4, wander=1.0, sense=18, voice="growl", death="SCP-280 (it came out of the dark)"),
     "A shadow with two glowing eyes. It lives in darkness, grows bigger and stronger the darker it gets, and attacks anyone nearby.",
     "Wear it down with stun guns or firearms (8 hits), then press <b>Escort</b> while it is subdued."),
    ("268", "Safe", "Cap of Neglect", dict(kind=KOBJ, press="Look at the pedestal", lines=[
        "A tweed flat cap. You keep forgetting it's there."]),
     "A tweed flat cap. Whoever wears it is ignored: nobody notices them, remembers them or reacts to them.",
     "Take it from the pedestal: while you hold it, SCPs ignore you. Return it when done."),
    ("207", "Safe", "Cola Bottles", dict(kind=KOBJ, press="Take a bottle", lines=[
        "A glass bottle of cola, ice cold. It's very, very good.",
        "The crate always seems to have one bottle more than you remember."]),
     "A crate of cola bottles. Drinking one gives you huge energy and speed, but it damages the body, and people who keep drinking it die.",
     "Take a bottle and drink it (trigger): you're very fast for 30 s, but it costs 15 HP each time."),
    ("018", "Euclid", "Super Ball", dict(kind=KOBJ, press="Look at the pedestal", lines=[
        "A red rubber super ball. It's perfectly still. For now."]),
     "A red super ball that gains energy every time it hits something. Thrown hard, it bounces faster and faster until it is lethal.",
     "Handle gently. If you throw it, it speeds up on every bounce and hurts anyone it hits. Catch it to stop it."),
    ("1499", "Euclid", "Gas Mask", dict(kind=KOBJ, press="Look at the pedestal", lines=[
        "A Soviet GP-5 gas mask. The filter is cold."]),
     "An old gas mask. Whoever puts it on is taken to another place (SCP-1499-1): a dark plain of huge black buildings and tall figures.",
     "Take it and pull the trigger to put it on. Take it off (trigger again) or wait 30 s to come back."),
    ("148", "Euclid", "Telekill Alloy", dict(kind=KOBJ, press="Look at the pedestal", lines=[
        "A helmet of dull grey metal. Your thoughts go quiet next to it."]),
     "A metal alloy that blocks telepathy and other mental effects. A helmet is made of it.",
     "Hold the helmet and SCP-012, SCP-055, SCP-895 and SCP-1981 can't get into your head."),
    ("1025", "Safe", "Encyclopedia of Diseases", dict(kind=KOBJ, press="Read a page", lines=[]),
     "A medical encyclopedia. Anyone who reads an entry starts to suffer from the disease it describes.",
     "Don't read it. If you do, you catch whatever disease you read about (most are bad)."),
    ("1609", "Euclid", "The Remains of a Chair", dict(kind=KOBJ, press="Sit down", lines=[
        "You sit on the pile of splinters. It feels like the most comfortable chair in the world.",
        "The splinters shift to hold you. You've never felt so rested."]),
     "The splintered remains of a wooden chair. It is friendly and helpful while treated well, and lethal when attacked.",
     "Sit on it to heal completely. <b>Never</b> attack it: it teleports into the attacker."),
    ("513", "Euclid", "A Cowbell", dict(kind=KOBJ, press="Look at the pedestal", lines=[
        "A rusty cowbell. Don't ring it."]),
     "A rusty cowbell. Anyone who hears it ring is haunted by a tall, thin entity that stands just out of sight.",
     "Do not ring it. If you do, you're haunted for a minute: slowed and scared."),
]

MODELS["019"] = [Sp((0, 0.4, 0), (0.9, 0.55, 1.1), "#5a1a14"), Sp((0, 0.65, 0.45), (0.45, 0.4, 0.45), "#6b231b"),
                 Cp((-0.35, 0.25, 0.3), (0.12, 0.3, 0.12), "#4a1410", rot=(40, 0, 0)), Cp((0.35, 0.25, 0.3), (0.12, 0.3, 0.12), "#4a1410", rot=(40, 0, 0)),
                 Cp((-0.35, 0.25, -0.3), (0.12, 0.3, 0.12), "#4a1410", rot=(-40, 0, 0)), Cp((0.35, 0.25, -0.3), (0.12, 0.3, 0.12), "#4a1410", rot=(-40, 0, 0))] \
                + EYES(0.72, 0.66, col="#ffe14a", dx=0.12, size=0.07)
MODELS["280"] = [Cp((0, 1.2, 0), (0.7, 1.0, 0.5), "#030304"), Sp((0, 2.1, 0), (0.6, 0.5, 0.5), "#030304")] \
                + EYES(2.15, 0.24, col="#f4f4ff", dx=0.13, size=0.09)
MODELS["268"] = pedestal(1.0, 0.5)
MODELS["207"] = [B((0, 0.3, 0), (0.8, 0.6, 0.6), "#8a6a3a", tag="base")] + [
    Cy((-0.28 + 0.14 * i, 0.72, -0.15 + 0.15 * (i % 2)), (0.06, 0.12, 0.06), "#2a120a") for i in range(5)]
MODELS["018"] = pedestal(1.0, 0.5)
MODELS["1499"] = pedestal(1.0, 0.5)
MODELS["148"] = pedestal(1.0, 0.5)
MODELS["513"] = pedestal(1.0, 0.5)
MODELS["1025"] = [B((0, 0.55, 0), (0.5, 1.1, 0.4), "#4a3423"), B((0, 1.13, 0.02), (0.42, 0.06, 0.32), "#2a4a7a", rot=(-15, 0, 0)),
                  B((0, 1.165, 0.02), (0.38, 0.01, 0.29), "#efe8d6", rot=(-15, 0, 0))]
MODELS["1609"] = [B((-0.2, 0.05, 0.1), (0.6, 0.06, 0.08), "#7a5634", rot=(0, 25, 0)), B((0.15, 0.05, -0.1), (0.5, 0.06, 0.08), "#6b4a2c", rot=(0, -40, 0)),
                  B((0, 0.12, 0), (0.45, 0.06, 0.4), "#8a6440", rot=(8, 15, 5)), B((0.25, 0.08, 0.2), (0.08, 0.06, 0.5), "#6b4a2c", rot=(0, 60, 0)),
                  B((-0.25, 0.1, -0.2), (0.07, 0.07, 0.45), "#7a5634", rot=(10, -20, 0)), Cy((0.1, 0.2, 0.05), (0.06, 0.2, 0.06), "#6b4a2c", rot=(70, 10, 0))]

# ---- HCZ North Wing: the dangerous ones
NEW_SCPS += [
    ("008", "Keter", "Zombie Plague", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, infects=True, hp=5, chase=2.3, wander=1.0, sense=16, voice="growl",
        touch="An SCP-008 host bit you. The infection is spreading."),
     "A prion that kills its host and reanimates the body as an aggressive, rotting creature. The thing that breaches is one of its hosts.",
     "Its bite infects you: take <b>SCP-500</b> within 45 s. Wear the host down (5 hits), then press <b>Escort</b> while it is subdued."),
    ("610", "Keter", "The Flesh that Hates", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, infects=True, hp=8, chase=2.0, wander=0.8, sense=14, voice="growl",
        touch="SCP-610 touched you. Your skin is starting to crawl."),
     "A disease of the flesh that spreads by touch and turns living tissue into a growing, hostile mass.",
     "Its touch infects you: take <b>SCP-500</b> within 45 s. Burn it down with 8 hits, then press <b>Escort</b>."),
    ("247", "Euclid", "A \"Kitten\"", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=4, chase=4.4, wander=2.0, sense=20, voice="growl", death="SCP-247 (it wanted to play)"),
     "A full-grown tiger that believes it is a kitten. It plays with people the way a kitten plays with a toy mouse.",
     "It's the fastest thing in the site: don't run, shoot. 4 hits, then press <b>Escort</b> while it is subdued."),
    ("811", "Euclid", "Swamp Woman", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=6, chase=2.1, wander=1.0, sense=14, voice="scrape", death="SCP-811 (dissolved)"),
     "A woman with green skin who secretes an acidic sludge. Anything she touches is dissolved and absorbed.",
     "Never let her touch you. 6 hits, then press <b>Escort</b> while she is subdued."),
    ("1013", "Euclid", "Cockatrice", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=3, chase=3.2, wander=1.6, sense=18, voice="sting", death="SCP-1013 (petrified)"),
     "A small hen-like creature with a lizard's tail. Whatever it fixes its eyes on, and touches, turns to stone.",
     "Small and quick. 3 hits, then press <b>Escort</b> while it is subdued."),
    ("4666", "Keter", "The Yule Man", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, regen=True, hp=14, chase=3.6, wander=1.6, sense=24, voice="laugh", death="SCP-4666 (\"The Yule Man\")"),
     "A tall, gaunt figure in a coat of fur that comes in winter and takes children (and anyone else) away in its sack.",
     "It heals between hits. 14 hits with rifles or shotguns, then press <b>Escort</b> while it is down. Never alone."),
    ("2845", "Keter", "The Deer", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, regen=True, hp=20, chase=2.8, wander=1.2, sense=22, voice="scrape", death="SCP-2845 (\"The Deer\")"),
     "A god in the shape of a black deer with too many eyes. It is held by a binding ritual, and wants very badly to be free.",
     "It heals between hits. 20 hits, then press <b>Escort</b> while it is down: the binding has to be redone at once."),
    ("017", "Keter", "Shadow Person", dict(kind=KGEN, ai="hunt", recon="restrain", press="Restrain (keep light on it)",
        lethal=True, chase=2.6, wander=1.2, sense=16, voice="scrape", death="SCP-017 (consumed by its shadow)", fx="smoke"),
     "A short humanoid made of shadow. Anything that its shadow falls on is consumed, and it only moves where there's darkness.",
     "Bullets go straight through it. Keep it in sight (in the light) and press <b>Restrain</b> 3 times."),
]

MODELS["008"] = humanoid("#8a9a6a", "#4a5244", 0.95, EYES(1.98 * 0.95, 0.27, col="#d8e0a0", dx=0.08, size=0.05))
MODELS["610"] = [Sp((0, 0.6, 0), (1.2, 1.0, 1.0), "#8a3a3a"), Sp((0.3, 1.1, 0.1), (0.7, 0.7, 0.6), "#a04848"),
                 Sp((-0.35, 0.9, -0.2), (0.6, 0.6, 0.6), "#7a2e30"), Cp((0.5, 0.3, 0.4), (0.15, 0.35, 0.15), "#a04848", rot=(30, 0, -30))]
MODELS["247"] = [Cp((0, 0.75, 0), (0.55, 0.85, 0.55), "#e08a2a", rot=(90, 0, 0)), Sp((0, 0.95, 0.85), (0.45, 0.42, 0.45), "#e08a2a"),
                 Cp((-0.2, 0.35, 0.5), (0.14, 0.35, 0.14), "#e08a2a"), Cp((0.2, 0.35, 0.5), (0.14, 0.35, 0.14), "#e08a2a"),
                 Cp((-0.2, 0.35, -0.5), (0.14, 0.35, 0.14), "#e08a2a"), Cp((0.2, 0.35, -0.5), (0.14, 0.35, 0.14), "#e08a2a"),
                 B((0, 1.0, 0), (0.56, 0.06, 1.2), "#1a1a1a"), Cp((0, 0.9, -0.95), (0.07, 0.4, 0.07), "#e08a2a", rot=(60, 0, 0))] \
                + EYES(1.02, 1.05, col="#c8f060", dx=0.1, size=0.06)
MODELS["811"] = humanoid("#4f7a3a", "#3c5a2c", 0.92, [Sp((0, 0.05, 0), (0.9, 0.06, 0.9), "#4a6a2a")])
MODELS["1013"] = [Sp((0, 0.4, 0), (0.45, 0.4, 0.6), "#c8b27a"), Sp((0, 0.75, 0.25), (0.25, 0.25, 0.25), "#c8b27a"),
                  B((0, 0.75, 0.42), (0.06, 0.05, 0.12), "#e0a030"), B((0, 0.95, 0.22), (0.04, 0.12, 0.15), "#c02020"),
                  Cp((0, 0.35, -0.55), (0.1, 0.4, 0.1), "#5a7a3a", rot=(70, 0, 0)),
                  Cy((-0.1, 0.1, 0), (0.04, 0.12, 0.04), "#e0a030"), Cy((0.1, 0.1, 0), (0.04, 0.12, 0.04), "#e0a030")] \
                 + EYES(0.8, 0.36, col="#ff2020", dx=0.07, size=0.05)
MODELS["4666"] = humanoid("#d8d0c0", "#2a1e16", 1.25, [B((0, 2.45, 0), (0.3, 0.35, 0.3), "#2a1e16"),
                                                        Sp((0.45, 1.3, -0.25), (0.6, 0.8, 0.5), "#6a5a40")]) \
                 + EYES(1.98 * 1.25, 0.33, col="#ffd060", dx=0.09, size=0.06)
MODELS["2845"] = [Cp((0, 1.2, 0), (0.6, 1.0, 0.6), "#0c0c0e", rot=(90, 0, 0)), Sp((0, 1.75, 0.85), (0.35, 0.4, 0.5), "#0c0c0e"),
                  Cp((-0.25, 0.55, 0.55), (0.1, 0.55, 0.1), "#0c0c0e"), Cp((0.25, 0.55, 0.55), (0.1, 0.55, 0.1), "#0c0c0e"),
                  Cp((-0.25, 0.55, -0.55), (0.1, 0.55, 0.1), "#0c0c0e"), Cp((0.25, 0.55, -0.55), (0.1, 0.55, 0.1), "#0c0c0e"),
                  Cy((-0.2, 2.25, 0.8), (0.04, 0.4, 0.04), "#2a2a2a", rot=(0, 0, 25)), Cy((0.2, 2.25, 0.8), (0.04, 0.4, 0.04), "#2a2a2a", rot=(0, 0, -25))] \
                 + [Sp((dx, 1.8 + dy, 1.08), (0.05, 0.05, 0.03), "#f0f0f0", m=1) for dx, dy in ((-0.1, 0), (0.1, 0), (0, 0.1), (-0.06, -0.1), (0.06, -0.1), (0, -0.02))]
MODELS["017"] = humanoid("#000000", "#000000", 0.7) + [Cy((0, 0.01, 0), (1.6, 0.01, 1.6), "#000000")]

# ---- Super Heavy Containment: the most dangerous Keters
NEW_SCPS += [
    ("1000", "Keter", "Bigfoot", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=12, chase=3.6, wander=1.6, sense=28, voice="growl", death="SCP-1000"),
     "A nocturnal, highly intelligent species of ape. They hate humanity, and every human who sees one is in danger.",
     "Fast and strong. 12 hits (rifles and shotguns help), then press <b>Escort</b> while it is subdued."),
    ("1440", "Keter", "The Old Man from Nowhere", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, regen=True, hp=10, chase=1.5, wander=0.8, sense=30, voice="scrape", death="SCP-1440 (everything near him falls apart)"),
     "An elderly man. Anything connected to humanity that he stays near for long is destroyed: buildings, towns, people.",
     "Slow, but he heals and never stops coming. 10 hits, then press <b>Escort</b> while he is down."),
    ("2521", "Keter", "(its title is not written down)", dict(kind=KGEN, ai="hunt", recon="restrain", press="Restrain (keep watching it)",
        lethal=True, chase=3.0, wander=1.4, sense=20, voice="scrape", death="SCP-2521 (it took you)"),
     "An entity documented only in pictures. It takes anyone who writes or speaks about it, along with the words.",
     "Bullets do nothing. Don't talk about it. Keep it in sight and press <b>Restrain</b> 3 times."),
    ("1983", "Keter", "Doorway to Nowhere", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=8, chase=3.2, wander=1.2, sense=22, voice="growl", death="SCP-1983 (it took your heart)"),
     "A farmhouse doorway into a shifting dimension. Shadow creatures from beyond it take human hearts.",
     "A creature from beyond the doorway is loose. 8 hits, then press <b>Escort</b> while it is subdued."),
    ("2317", "Keter", "A Door to Another World", dict(kind=KOBJ, press="Look at the door", death="SCP-2317 (you stepped through)", lines=[
        "A wooden door in a frame, standing on its own. Through the gaps you see a salt flat under a white sky.",
        "You hear chains through the door. Something very large is moving on the other side."]),
     "A wooden door and frame that opens onto a salt flat, where something enormous is held by chains.",
     "Does not breach. Never step through the door."),
    ("1548", "Keter", "The Star, the Hateful", dict(kind=KOBJ, press="Watch the solar feed", death="SCP-1548 (it noticed you)", lines=[
        "The telescope feed shows the Sun's south pole. Something there is drawing a symbol. It is directed at you.",
        "The feed fills with static shaped like a face. You feel hated, personally."]),
     "Recurring symbols at the Sun's south pole, and something out there that hates humanity with a burning passion.",
     "Never watch its feed twice in a row."),
    ("140", "Keter", "An Incomplete Chronicle", dict(kind=KOBJ, press="Look at the book", death="SCP-140 (you wrote yourself into the Daevas' history)", lines=[
        "\"A Chronicle of the Daevas.\" The last page ends mid-sentence. You feel the urge to finish it."]),
     "A book, \"A Chronicle of the Daevas\". Any blood or ink that touches it adds to the history, and the history comes true.",
     "Keep away from it: stand next to it too long and you're compelled to write in it."),
    ("2718", "Keter", "What Happens After", dict(kind=KOBJ, press="Read the file", death="SCP-2718 (you learned what happens after)", lines=[
        "COGNITOHAZARD WARNING. The first page says: \"Stop reading.\"",
        "You read one sentence about what happens after death. You wish you hadn't."]),
     "A cognitohazardous file about what happens after death. The file itself is the danger.",
     "Never read it twice in a row."),
]
# ---- Ultra Heavy Containment: Apollyon (cannot be contained) and Thaumiel (used to contain everything else)
NEW_SCPS += [
    ("4891", "Apollyon", "A Great Pestilence", dict(kind=KGEN, ai="hunt", recon="none", press="Inspect",
        lethal=True, infects=True, chase=2.6, wander=1.4, sense=22, voice="sting",
        touch="The flies are on you. You're infected."),
     "A species of coffin fly that spreads from host to host on contact, and through anyone who so much as sees one.",
     "Cannot be contained. Its touch infects (take <b>SCP-500</b> within 45 s). Undo the breach with <b>SCP-1968</b> or reset the site with <b>SCP-2000</b>."),
    ("3999", "Apollyon", "I Am At The Center of Everything That Happens To Me", dict(kind=KGEN, ai="hunt", recon="none", press="Inspect",
        lethal=True, chase=3.0, wander=1.4, sense=24, voice="laugh", death="SCP-3999 (it happened to you)"),
     "It can't be documented consistently: every attempt turns into a story about the researcher assigned to it.",
     "Cannot be contained. Undo the breach with <b>SCP-1968</b> or reset the site with <b>SCP-2000</b>."),
    ("4005", "Apollyon", "The Holy and Heavenly City of Fabled China", dict(kind=KOBJ, press="Look into the lamp",
        death="SCP-4005 (you went on the pilgrimage)", lines=[
        "Deep inside the lit lamp is a city of gold and jade. A road leads to it. You want very much to walk it."]),
     "An unbreakable glass lamp. Anyone who looks into it while it's lit sees a city, sets out on a pilgrimage to it, and is never seen again.",
     "Look once at most. Look twice and you go on the pilgrimage."),
    ("2000", "Thaumiel", "Deus Ex Machina", dict(kind=KOBJ, press="Initiate reset", lines=[
        "Somewhere far below Yellowstone, machines wake up and begin rebuilding the world as it was.",
        "The reset protocol runs. For a moment, everyone in the site remembers a different day."]),
     "A hidden installation built to rebuild human civilization after an extinction event.",
     "Press it to <b>reset the site</b>: every breached SCP, Apollyon included, is back in its cell. Needs 2 minutes to cycle."),
    ("1968", "Thaumiel", "Global Retrocausality Torus", dict(kind=KOBJ, press="Turn the torus", lines=[
        "The bronze torus bends in your hands. You remember things differently now."]),
     "A bronze torus that rewrites history when it is deformed. Everyone's memories change to match.",
     "Press it to <b>rewrite history</b>: the worst breach (Apollyon first) never happened. Needs 1 minute to unbend."),
    ("179", "Thaumiel", "Sauelsuesor", dict(kind=KOBJ, press="Watch the solar feed", lines=[]),
     "A colossal woman sitting near the Sun. She points at threats approaching the Earth.",
     "Watch her feed: she points out every breached SCP in the site."),
    ("122", "Thaumiel", "no more monsters", dict(kind=KOBJ, press="Switch on the night light", lines=[
        "A little star-shaped night light glows. Everything feels safe. The monsters can't come in."]),
     "A star-shaped plastic night light. While it's on near a child, nothing within 20 km is frightening, and nothing frightening can get in.",
     "Switch it on: for 30 seconds nothing can hurt you, and it calms whatever is wrong with you."),
    ("3000", "Thaumiel", "Anantashesha", dict(kind=KOBJ, press="Take a dose of Y-909", lines=[
        "You take a small dose of Y-909, the compound harvested from the serpent. Your head clears."]),
     "A vast serpent-like entity in the Bay of Bengal. A compound harvested from it, Y-909, is used as the Foundation's strongest amnestic.",
     "Take a dose: it cures infections and anything else wrong with you. Don't look at the serpent itself for long."),
]

MODELS["1000"] = humanoid("#4a3424", "#5a402a", 1.2, EYES(1.98 * 1.2, 0.33, col="#ffcc40", dx=0.09, size=0.05))
MODELS["1440"] = humanoid("#c8b8a0", "#6a6a6a", 0.9, [Cy((0.35, 0.6, 0.1), (0.04, 0.6, 0.04), "#5a4030")])
MODELS["2521"] = [Cp((0, 1.3, 0), (0.5, 0.9, 0.35), "#050505"), Sp((0, 2.15, 0), (0.35, 0.35, 0.35), "#050505")] + [
    Cp((0.35 * sx, 1.4 + 0.25 * k, 0.05), (0.08, 0.45, 0.08), "#050505", rot=(0, 0, sx * (30 + 20 * k))) for sx in (-1, 1) for k in range(3)]
MODELS["1983"] = [Cp((0, 1.2, 0), (0.55, 1.0, 0.4), "#0a0a10", m=2), Sp((0, 2.05, 0), (0.4, 0.45, 0.4), "#0a0a10", m=2)] \
                 + EYES(2.05, 0.19, col="#ffffff", dx=0.1, size=0.05)
MODELS["2317"] = [B((-0.55, 1.15, 0), (0.12, 2.3, 0.15), "#5a3e26"), B((0.55, 1.15, 0), (0.12, 2.3, 0.15), "#5a3e26"),
                  B((0, 2.35, 0), (1.22, 0.12, 0.15), "#5a3e26"), B((0, 1.12, -0.02), (0.98, 2.24, 0.05), "#6b4a2c"),
                  Sp((0.38, 1.1, 0.04), (0.06, 0.06, 0.04), "#c9a227")]
MODELS["1548"] = [B((0, 0.55, 0), (1.2, 1.1, 0.6), "#2a2d33"), B((0, 1.45, 0.05), (1.1, 0.7, 0.08), "#111111"),
                  B((0, 1.45, 0.1), (0.95, 0.55, 0.01), "#ff8a20", m=1), Sp((0, 1.45, 0.11), (0.3, 0.3, 0.02), "#fff0a0", m=1)]
MODELS["140"] = [B((0, 0.55, 0), (0.5, 1.1, 0.4), "#3a2618"), B((0, 1.13, 0.02), (0.44, 0.07, 0.34), "#5a1010", rot=(-15, 0, 0)),
                 B((0, 1.17, 0.02), (0.4, 0.01, 0.31), "#e8dcc0", rot=(-15, 0, 0))]
MODELS["2718"] = [B((0, 0.6, 0), (0.6, 1.2, 0.6), "#5a5d63"), B((0, 1.22, 0), (0.32, 0.03, 0.24), "#e8e0c8"),
                  B((0, 1.24, 0), (0.24, 0.005, 0.08), "#c01010", m=1)]
MODELS["4891"] = [Sp((0.4 * (i % 3 - 1) + 0.07 * (i % 2), 0.9 + 0.35 * (i // 3) + 0.05 * (i % 2), 0.3 * ((i * 7) % 3 - 1)),
                     (0.08, 0.08, 0.08), "#1a1a12") for i in range(15)] + [Sp((0, 1.3, 0), (0.9, 1.1, 0.9), "#202018", m=2)]
MODELS["3999"] = humanoid("#d0d0d0", "#1a1a1a", 1.0, [B((0, 2.0, 0.2), (0.5, 0.05, 0.05), "#ff2020", m=1),
                                                       Sp((0, 1.3, 0.3), (0.3, 0.3, 0.05), "#ff2020", m=1)])
MODELS["4005"] = pedestal(1.0, 0.5) + [Sp((0, 1.2, 0), (0.3, 0.35, 0.3), "#cfe8f0", m=2), Sp((0, 1.2, 0), (0.12, 0.12, 0.12), "#ffd070", m=1),
                                       Cy((0, 1.42, 0), (0.08, 0.06, 0.08), "#c9a227")]
MODELS["2000"] = [B((0, 0.6, 0), (2.0, 1.2, 0.8), "#2a2d33"), B((0, 1.6, -0.3), (2.0, 0.8, 0.2), "#1e2126"),
                  B((0, 1.6, -0.19), (1.8, 0.6, 0.01), "#2060c0", m=1), B((0.6, 1.22, 0.15), (0.3, 0.04, 0.2), "#c01010", m=1)]
MODELS["1968"] = pedestal(1.0, 0.5) + [Cy((0, 1.04, 0), (0.3, 0.04, 0.3), "#b07a30"), Cy((0, 1.05, 0), (0.15, 0.045, 0.15), "#1a1a1a")]
MODELS["179"] = [B((0, 0.55, 0), (1.4, 1.1, 0.6), "#2a2d33"), B((0, 1.5, 0.05), (1.3, 0.8, 0.08), "#111111"),
                 B((0, 1.5, 0.1), (1.15, 0.65, 0.01), "#ffb030", m=1), Cp((0.25, 1.5, 0.11), (0.08, 0.22, 0.02), "#3a2010")]
MODELS["122"] = [B((0, 0.4, 0), (0.6, 0.8, 0.5), "#c8b89a"), Sp((0, 0.92, 0), (0.25, 0.25, 0.08), "#ffe680", m=1)]
MODELS["3000"] = [B((0, 0.5, 0), (3.0, 1.0, 1.6), "#20303a"), B((0, 1.6, 0), (3.0, 1.2, 1.6), "#3a6a80", m=2),
                  Cp((0, 1.5, 0), (0.35, 1.4, 0.35), "#2a3a30", rot=(0, 0, 90)), Sp((1.25, 1.55, 0), (0.45, 0.4, 0.4), "#2a3a30")]

# ------------------------------------------------------------------ what each in-cell SCP actually does
# omode: 1 dispenser, 2 compel, 3 heal, 4 tracker, 5 AI, 6 TV, 7 pod, 8 forget, 9 camera feed, 10 display (the SCP is an item)
OM = dict(dispenser=1, compel=2, heal=3, tracker=4, ai=5, tv=6, pod=7, forget=8, feed=9, display=10, read=11, chair=12,
          reset=13, rewrite=14, calm=15)


def stock(item, label="", effect="", shape="", color="", tag="", level=0, type_="item"):
    """An item in a machine's stash (built under the floor, handed out by the machine)."""
    return dict(type=type_, item=item, text=label, effect=effect, shape=shape, color=color, scp=tag, level=level,
                x=0.0, y=0.0, z=0.0, rot=0, w=0.0, h=0.0, d=0.0, buttons=[])


def cups(tag, n, effect, label, color):
    return [stock("food", label, effect, "cup", color, tag) for _ in range(n)]


# Canon behaviours, from each SCP's wiki article (scp-wiki.wikidot.com, CC BY-SA 3.0)
CANON_DEFAULTS = dict(retaliates=False, killReset=False, freeRoam=False, lightFlee=False, auraGrows=False,
                      invisible=False, stare=False, warns=False, touchHeals=False,
                      lullTime=0.0, auraDps=0.0, auraRange=0.0, touchDamage=0)
CANON = {
    # a toddler who makes the people around her violent toward her; anyone who hurts her dies, and she heals at once
    "053": dict(retaliates=True),
    # Able: only death stops him, and he reforms in his coffin. Very fast.
    "076": dict(killReset=True, _chase=5.5),
    # needs no containment: Josie, SCP-999 and the eye pods roam the site
    "529": dict(freeRoam=True),
    "999": dict(freeRoam=True, touchHeals=True),
    "131": dict(freeRoam=True, warns=True),
    # a tiger whose psychic field makes it look like a harmless kitten; it plays with you, then kills you
    "247": dict(_press="Escort (while subdued)", lullTime=90.0, _ai=2, _lethal=False,
                _touchText="The kitten purrs and rubs its head against you."),
    # a sudden bright light makes it flee
    "280": dict(lightFlee=True),
    # lives in your blind spots and darts at you
    "372": dict(touchDamage=20, _ai=1, _behind=True, _touchText="Something lashes you from the edge of your vision. When you turn, nothing's there."),
    # invisible except in infrared; its waves stop you sleeping until you collapse
    "966": dict(invisible=True, auraDps=4.0, auraRange=10.0, _lethal=False,
                _touchText="<color=#c0a0ff>Your eyes sting and your thoughts slur. You haven't slept in... how long?</color>"),
    # not hostile and avoids people, but stay near him and disasters build until you're destroyed
    "1440": dict(_press="Walk with him", auraDps=2.0, auraRange=6.0, auraGrows=True, _ai=3, _recon=1, _lethal=False,
                 _touchText="<color=#ff9040>Lights burst, a pipe splits, the ceiling groans. Things keep going wrong near him.</color>",
                 _followText="He nods and walks with you, keeping his distance. Lead him back to his cell, quickly."),
    # its stare paralyses, then it bites and you turn to stone
    "1013": dict(stare=True),
    # spits tar at your face: the infection kills unless treated
    "811": dict(_infects=True, _touchRange=3.5,
                _touchText="SCP-811 spits a glob of black tar into your face. It burns. Get treated (SCP-500) before it spreads."),
    # an affectionate little bear (its copies are the dangerous part)
    "1048": dict(_press="Pick it up", touchHeals=True, _ai=2, _recon=1,
                 _touchText="SCP-1048 hugs your leg. You feel a lot better.",
                 _followText="SCP-1048 waves and toddles after you. Walk it back to its cell."),
    # travels almost instantly between places
    "4666": dict(_behind=True),
}
CANON_PROC = {
    "053": "She is harmless. <b>Never hurt her</b>: anyone who does dies seconds later, and she heals at once. Press <b>Hold her hand</b> and walk her back to her room.",
    "076": "Only death stops Able. Shoot him down (15 hits; he recovers between hits) and he crumbles, then reforms in his coffin. Run if you're alone.",
    "529": "Needs no containment: she roams the site. Pet her if you like.",
    "999": "Needs no containment: it roams the site and hugs anyone who's hurt or unhappy. Its hugs heal you. It loves candy.",
    "131": "Needs no containment: they roam the site. Stay near them: they swarm your feet when something dangerous is close.",
    "247": "It looks like a harmless kitten and it wants to play. <b>Don't stay near it</b>: after a while it kills. Holding SCP-148 shows you what it really is. 4 stun hits, then <b>Escort</b> while it's subdued.",
    "280": "It hates light. A muzzle flash or SCP-978's camera flash sends it fleeing back into its dark cell.",
    "372": "It hides in your blind spots and lashes out. Keep it in sight and press <b>Grab it</b>.",
    "966": "Invisible unless it's right next to you. Being near one drains you (you can't sleep, you collapse). 4 stun hits, then <b>Escort</b> while it's subdued.",
    "1440": "He means no harm and avoids people, but the longer you stay near him the worse things get. Press <b>Walk with him</b>, lead him home fast, and step away.",
    "1013": "<b>Don't meet its eyes</b>: you'll be paralysed while it comes for you. 3 hits, then <b>Escort</b> while it's subdued.",
    "811": "She spits tar from a few metres away: it infects (take SCP-500). 6 hits, then <b>Escort</b> while she's subdued.",
    "1048": "It's affectionate and its hugs make you feel better. Press <b>Pick it up</b> and walk it back to its cell.",
    "4666": "It crosses the site almost instantly and turns up right behind people. It heals between hits: 14 hits with rifles or shotguns, then <b>Escort</b> while it's down. Never alone.",
    "330": "Does not breach. Take two pieces at most. A third takes both your hands.",
    "140": "Keep away from it: stand next to it too long and you'll bleed into it, writing new history.",
    "261": "Does not breach. Use it slowly: rushing it makes it vend dangerous things.",
    "085": "Does not breach. Say hello: she answers by drawing and writing.",
    "179": "Watch the solar feed: SCP-179 points toward every breached SCP.",
}

OBJ_FUNC = {
    "294": dict(omode="dispenser", tray=(-0.12, 0.5, 0.6), press="Look at the machine", pool=
                cups("coffee", 2, "speed", "a cup of coffee from SCP-294", "#4a2c18")
                + cups("cola", 2, "jump", "a cup of fizzy cola from SCP-294", "#2a120a")
                + cups("cocoa", 2, "cure", "a cup of hot chocolate from SCP-294", "#7b4a2a")),
    "261": dict(omode="dispenser", tray=(-0.1, 0.4, 0.7), press="Insert a coin", pool=[
        stock("food", "a can of melon soda", "speed", "can", "#7fd35a"),
        stock("food", "a can of melon soda", "speed", "can", "#7fd35a"),
        stock("food", "a bag of birthday-flavoured chips", "jump", "bag", "#e8c040"),
        stock("food", "a bag of birthday-flavoured chips", "jump", "bag", "#e8c040"),
        stock("food", "a rice ball wrapped in tomorrow's newspaper", "cure", "riceball", "#f2f2f2"),
        stock("food", "a canned coffee in a language nobody can read", "sleep", "can", "#3a4a8a")]),
    "458": dict(omode="dispenser", tray=(0, 1.05, 0), press="Open the box", pool=[
        stock("food", "a slice of perfect pizza", "speed", "slice", "#e0a040") for _ in range(3)]),
    "426": dict(omode="dispenser", tray=(0, 1.2, 0), press="Make toast", pool=[
        stock("food", "a slice of perfect toast", "jump", "toast", "#c58a3a") for _ in range(3)]),
    "330": dict(omode="dispenser", tray=(0, 1.1, 0.05), press="Take a candy", max_takes=2,
                pool=[stock("candy") for _ in range(4)]),
    "1162": dict(omode="dispenser", tray=(0, 1.0, 0.35), press="Reach in", swap=True, pool=[
        stock("junk", "A rubber duck. It squeaks sadly.", shape="duck", color="#ffd23f"),
        stock("junk", "A snow globe of a town you've never seen. It's snowing inside... it isn't shaken.", shape="globe", color="#cfe8f0"),
        stock("junk", "A slightly used toothbrush. Gross.", shape="stick", color="#4f8fff"),
        stock("junk", "A jar of buttons. Somebody's.", shape="jar", color="#e3463c"),
        stock("candy"), stock("decoy"),
        stock("", level=1, type_="keycard"), stock("", level=2, type_="keycard")]),
    "012": dict(omode="compel", hazard=(0, 0, 0), hrange=2.2),
    "2295": dict(omode="heal"),
    "079": dict(omode="ai"),
    "1981": dict(omode="tv", press="Play / stop the tape", video="https://www.youtube.com/watch?v=veFiFo7vBSU"),
    "002": dict(omode="pod", hazard=(0, 0, 1.55), hrange=0.9),
    "055": dict(omode="forget"),
    "895": dict(omode="feed"),
    "005": dict(omode="display", press="Look at the pedestal", pickup=stock("key")),
    "978": dict(omode="display", press="Look at the pedestal", pickup=stock("camera")),
    "662": dict(omode="display", press="Look at the pedestal", pickup=stock("bell")),
    "714": dict(omode="display", press="Look at the pedestal", pickup=stock("ring")),
    "268": dict(omode="display", press="Look at the pedestal", pickup=stock("cap")),
    "018": dict(omode="display", press="Look at the pedestal", pickup=stock("ball")),
    "1499": dict(omode="display", press="Look at the pedestal", pickup=stock("mask")),
    "148": dict(omode="display", press="Look at the pedestal", pickup=stock("telekill")),
    "513": dict(omode="display", press="Look at the pedestal", pickup=stock("cowbell")),
    "207": dict(omode="dispenser", tray=(0, 0.62, 0.42), press="Take a bottle", pool=[
        stock("food", "a bottle of SCP-207 cola", "boost", "bottle", "#2a120a") for _ in range(3)]),
    "1025": dict(omode="read", press="Read a page"),
    "2317": dict(omode="pod", hazard=(0, 0, 0.15), hrange=0.55),
    "1548": dict(omode="feed"),
    "140": dict(omode="compel", hazard=(0, 0, 0), hrange=2.0),
    "2718": dict(omode="feed"),
    "4005": dict(omode="feed"),
    "2000": dict(omode="reset"),
    "1968": dict(omode="rewrite"),
    "179": dict(omode="tracker"),
    "122": dict(omode="calm"),
    "3000": dict(omode="heal"),
    "1609": dict(omode="chair", press="Sit down"),
}
OBJ_PROC = {
    "294": "Use the console: <b>Coffee</b> (run faster), <b>Cola</b> (jump higher), <b>Hot chocolate</b> (cures you) or <b>Surprise me</b>. Pull the trigger to drink.",
    "261": "Press it for a snack and pull the trigger to eat it. Most are good for you. Not all.",
    "458": "Open it for a slice of pizza. Eating it makes you run faster for a while.",
    "426": "Make toast. Eating it makes you lighter on your feet.",
    "330": "Take up to two candies (SCP-999 loves them). <b>Never take a third.</b>",
    "1162": "Reach in for a random object. Whatever you are holding disappears in exchange.",
    "012": "Do not stand next to it: you are compelled to finish it, and it kills in seconds. View it through the window.",
    "2295": "Press it: it cures the Pestilence (SCP-049) and anything else wrong with you.",
    "079": "Talking to it is risky: it may lock you in its cell, or open another SCP's cell.",
    "1981": "Play the tape. Watch it to the end and you will be shaken (slowed) for a while.",
    "002": "Never step through its door: it pulls you into a living room made of flesh, and 20 seconds later you're furniture.",
    "055": "Press it and you forget: you drop whatever you hold and find yourself back in the corridor.",
    "895": "Watching its camera feed twice in a row kills. Photographing anything near it with SCP-978 is fatal.",
    "005": "Take the key from the pedestal: it opens any door, even during a lockdown. Return it when done.",
    "978": "Take the camera, point it at someone and pull the trigger to see what they want most. Never use it near SCP-895.",
    "662": "Take the bell and ring it (trigger): Mr. Deeds opens the nearest door for you, except containment cells. Nowhere near a door? He brings tea.",
    "714": "Take the ring: while you hold it you are drowsy and slower, but SCP-049 can't infect you.",
}
PICKUP_Y = {"005": 1.02, "978": 1.02, "662": 0.92, "714": 1.02, "268": 1.02, "018": 1.02, "1499": 1.02, "148": 1.02, "513": 1.02}

# models: the display SCPs are the items themselves now, so their pedestals are empty
MODELS["005"] = pedestal(1.0, 0.5)
MODELS["978"] = pedestal(1.0, 0.5)
MODELS["714"] = pedestal(1.0, 0.5)
MODELS["662"] = [Cy((0, 0.45, 0), (0.35, 0.45, 0.35), "#555a60")]
# the stand stays under the downloaded TV, and the screen panel (where the tape plays) sits on its glass
MODELS["1981"] = [B((0, 0.3, 0), (1.0, 0.6, 0.5), "#333333", tag="base"), B((0, 0.875, 0), (0.7, 0.55, 0.5), "#2b2b2b"),
                  B((-0.07, 0.906, 0.295), (0.44, 0.36, 0.01), "#101215", m=1, tag="screen"),
                  B((0.3, 0.615, 0.15), (0.19, 0.025, 0.1), "#0c0c0c")]
MODELS["294"] = MODELS["294"][:-1]       # the cup comes out of the machine for real now

# where each one lives: the wing cells, in order
WING_ORDER = ["294", "1162", "261", "458", "330", "529",          # LCZ, north
              "005", "2295", "978", "662", "085",                 # LCZ, south
              "012", "079", "426", "1981", "895",                 # LCZ, southbound leg (west and east cells in turn)
              "714", "066", "053", "650", "372",                  # LCZ, southbound leg (continued)
              "035", "076", "3199", "457", "966",                 # HCZ, north
              "1048", "2006", "055", "002",                       # HCZ, south
              "019", "008", "610", "247", "811",                  # HCZ North Wing, west
              "280", "1013", "4666", "2845", "017",               # HCZ North Wing, east
              "1000", "1440", "2521", "1983",                     # SHCZ, west
              "2317", "1548", "140", "2718",                      # SHCZ, east
              "4891", "3999", "4005", "2000",                     # UHCZ, west
              "1968", "179", "122", "3000",                       # UHCZ, east
              "268", "207", "1499", "148", "1025",                # LCZ, southbound leg (continued)
              "1609", "513", "018"]
assert len(WING_ORDER) == len(wing_cells) == len(NEW_SCPS) == 64
FACE_YAW = {"S": 180, "N": 0, "E": 90, "W": -90}      # an SCP faces its cell door
WING_LEVEL = {("LCZ", "Safe"): 1, ("LCZ", "Euclid"): 2, ("LCZ", "Keter"): 3,
              ("HCZ", "Safe"): 3, ("HCZ", "Euclid"): 3, ("HCZ", "Keter"): 4,
              ("SHCZ", "Keter"): 4, ("UHCZ", "Apollyon"): 5, ("UHCZ", "Thaumiel"): 5}

new_info = {n[0]: n for n in NEW_SCPS}
OBS_DEPTH = 2.6      # each wing cell gets an observation room on its corridor side
for sid, (cid, side, x0, z0, x1, z1, zone) in zip(WING_ORDER, wing_cells):
    _, cls, title, beh, desc, proc = new_info[sid]
    cwall = {"S": z0, "N": z1, "E": x1, "W": x0}[side]             # the corridor wall
    cr = rooms[room_index[cid]]
    if side == "S":
        obs = (x0, z0, x1, z0 + OBS_DEPTH); z0 += OBS_DEPTH
    elif side == "N":
        obs = (x0, z1 - OBS_DEPTH, x1, z1); z1 -= OBS_DEPTH
    elif side == "E":
        obs = (x1 - OBS_DEPTH, z0, x1, z1); x1 -= OBS_DEPTH
    else:
        obs = (x0, z0, x0 + OBS_DEPTH, z1); x0 += OBS_DEPTH
    cr.update(x0=x0, z0=z0, x1=x1, z1=z1)
    room(cid + "_obs", f"SCP-{sid} Observation", zone, *obs, h=cr["h"])
    proc = CANON_PROC.get(sid, OBJ_PROC.get(sid, proc))
    rooms[room_index[cid]]["name"] = f"SCP-{sid} Containment Cell"
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    s = dict(id=sid, kind=beh["kind"], cls=cls, title=title, room=cid, x=cx, z=cz, yaw=FACE_YAW[side],
             breach=beh["kind"] == KGEN, desc=desc, proc=proc, url=WIKI + "scp-" + sid,
             model=MODELS[sid], press=beh.get("press", ""), lines=beh.get("lines", []), mode=beh.get("mode", 0),
             ai=AI.get(beh.get("ai", "hunt")), recon=RECON.get(beh.get("recon", "subdue")),
             lethal=beh.get("lethal", False), infects=beh.get("infects", False), behind=beh.get("behind", False), regen=beh.get("regen", False), hp=beh.get("hp", 1),
             chase=beh.get("chase", 3.0), wander=beh.get("wander", 1.4), sense=beh.get("sense", 15.0),
             touchRange=beh.get("touch_range", 1.3), sight=True, weapon=beh.get("weapon", "stungun"),
             touchText=beh.get("touch", ""), death=beh.get("death", ""), followText=beh.get("follow", ""),
             voice=beh.get("voice", "sting"), wing=side, fx=beh.get("fx", ""), video="")
    canon = dict(CANON_DEFAULTS); canon.update(CANON.get(sid, {}))
    for k, v in canon.items():
        if k.startswith("_"): s[k[1:]] = v      # overrides of the usual fields (chase, touch text, ...)
        else: s[k] = v
    f = OBJ_FUNC.get(sid)
    if f:
        if "press" in f:
            s["press"] = f["press"]
        s.update(omode=OM[f["omode"]], pool=f.get("pool", []), tray=list(f.get("tray", (0, 1, 0.5))),
                 hazard=list(f.get("hazard", (0, 0, 0))), hrange=f.get("hrange", 0.0),
                 maxTakes=f.get("max_takes", 0), swap=f.get("swap", False), video=f.get("video", ""))
        if "pickup" in f:
            pk = dict(f["pickup"])
            pk.update(x=cx, z=cz, y=PICKUP_Y[sid], rot=FACE_YAW[side])
            s["pickup"] = pk
    scps.append(s)
    # the chamber: cell door, window and (props, below) the plaque, status screen and sign on the corridor wall
    length = (x1 - x0) if side in "NS" else (z1 - z0)
    wall = {"S": z0, "N": z1, "E": x1, "W": x0}[side]                # between the observation room and the cell
    start = x0 if side in "NS" else z0
    lvl = 4 if sid == "005" else WING_LEVEL[(zone, cls)]       # the key that opens everything is kept safe
    door_u, win_u = start + 1.5, start + length - 1.8 if length < 9.5 else start + length - 2.2
    win_w = 2.4 if length < 9.5 else 3.0
    obs_lvl = max(1, lvl - 1)
    if side in "NS":
        opening(door_u, cwall, "door", level=obs_lvl, name=f"SCP-{sid} Observation")
        opening(door_u, wall, "cell", width=2.0, level=lvl, scp=sid)
        opening(win_u, wall, "window", width=win_w)
    else:
        opening(cwall, door_u, "door", level=obs_lvl, name=f"SCP-{sid} Observation")
        opening(wall, door_u, "cell", width=2.0, level=lvl, scp=sid)
        opening(wall, win_u, "window", width=win_w)
    s["doorU"], s["plaqueU"], s["wall"], s["cwall"] = door_u, start + 3.6, wall, cwall
    h_ = OBS_DEPTH / 2
    out = {"S": (door_u, wall - h_), "N": (door_u, wall + h_), "E": (wall + h_, door_u), "W": (wall - h_, door_u)}[side]
    s["outside"] = [out[0], out[1], {"S": 180, "N": 0, "E": 90, "W": -90}[side]]

BREACHABLE = [s["id"] for s in scps if s["breach"]]

# ------------------------------------------------------------------ props

# Lobby: spawn, joining as Class-D or staff, facility status, map, credits.
prop("spawn", 370, -5.5, N)           # Personnel Intake
ROLES = [  # id, title, sign text, event, where they spawn (x, z, rot)
    ("classd", "CLASS-D", "Orange jumpsuit. Spawn in a locked cell in the Class-D Containment Zone.", "RoleClassD", None),
    ("scientist", "RESEARCHER", "Research Department. Study the SCPs, run tests with Class-D.", "RoleScientist", (-8, 24.6, N)),
    ("security", "SECURITY OFFICER", "Security Department, next to the Armory. Keep order, guard the checkpoints.", "RoleSecurity", (6, 16.0, N)),
    ("mtf", "MTF OPERATIVE", "Mobile Task Force Command. Recontain breached SCPs.", "RoleMTF", (8, 25.6, N)),
    ("medical", "MEDICAL STAFF", "Medical Department. Heal the wounded; the dead wake up here.", "RoleMedical", None),
    ("engineer", "CONTAINMENT ENGINEER", "Containment Engineering. Keep the cells and doors working.", "RoleEngineer", (8, 33.6, N)),
    ("director", "SITE DIRECTOR", "Administration. Breach controls, lockdown, friendly fire.", "RoleDirector", (-8, 17.0, E)),
]
for k, (rid, title, text, evt, at) in enumerate(ROLES):
    x = 362.6 + 2.4 * k
    prop("console", x, 7.2, N, w=2.0, text=title, buttons=[btn("Choose " + title.title(), "player", evt)])
    prop("sign", x, 7.75, N, w=2.2, h=0.9, y=2.75, text=f"<b>{title}</b>\n<size=70%>{text}</size>")
    if at:
        prop("role_spawn", at[0], at[1], at[2], item=rid)
prop("sign", 370, 7.75, N, w=12, h=0.55, y=3.7, text="<b>PERSONNEL INTAKE</b>  -  choose your role. You'll respawn at your post.")
prop("sign", 370, -7.75, S, w=8, h=0.6, y=2.6, text="<b>SITE PHOENIX</b>  <size=70%>Secure. Contain. Protect.</size>")
prop("plant", 361, -7, N)
prop("plant", 379, -7, N)
prop("respawn", -8, 34, E)            # medical bay
prop("console", 0, 6.2, N, text="PERSONNEL ASSIGNMENT", buttons=[
    btn("Change role (back to intake)", "player", "ChangeRole"),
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
prop("console", -13.2, 20.1, W, text="SITE DIRECTOR CONTROL", buttons=[
    btn("Breach: random SCP", "facility", "BreachRandom"),
    btn("Random breaches on/off", "facility", "ToggleRandom"),
    btn("Facility lockdown on/off", "facility", "ToggleLockdown"),
    btn("Emergency recontain all", "facility", "RecontainAll"),
    btn("Reset keycards & items", "facility", "ResetItems"),
    btn("Friendly fire on/off", "facility", "ToggleFriendlyFire"),
]) 
# Breach testing: one button per SCP that can breach (a wide console next to the Site Director's)
prop("console", -13.2, 16.25, W, w=4.3, text="BREACH TESTING", buttons=[
    btn(f"Breach SCP-{s}", f"scp:{s}", "AdminBreach") for s in BREACHABLE])
prop("status", -8, 21.7, N, w=4.5, h=2.6, y=1.9)
prop("status", 6, 21.7, N, w=4.5, h=2.6, y=1.9)          # Security
prop("sign", -8, 14.3, S, w=4, h=0.6, y=2.6, text="Office of the Site Director")
prop("sign", 12, 21.7, N, w=3, h=0.6, y=2.6, text="ARMORY")
for k in range(4):
    prop("item", 11.0 + 0.7 * k, 15.0, S, item="stungun", y=0.79)
prop("table", 12, 15.0, S, w=3.6, d=0.8)
prop("locker", 13.6, 19.5, E)
prop("locker", 13.6, 20.5, E)
# firearms: pistols, an SMG and a shotgun, and an ammo crate
prop("table", 11.4, 21.0, S, w=2.2, d=0.8)
for k, g in enumerate(("pistol", "pistol", "smg", "shotgun")):
    prop("gun", 10.6 + 0.55 * k, 21.25, S, item=g, y=0.79)
prop("ammo", 13.4, 17.0, W)
prop("bed", -13, 31, W)
prop("bed", -13, 33.5, W)
prop("bed", -13, 36, W)
prop("sign", -8, 30.3, S, w=4, h=0.6, y=2.6, text="Medical Bay (respawn point)")
for k in range(3):                                   # medkits on the medical table
    prop("item", -8.6 + 0.6 * k, 31.2, N, item="medkit", y=0.79)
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
prop("sign", -2.25, 88, W, w=3.5, h=0.5, y=2.9, text="<-- Class-D Containment Zone")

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


# Wing chambers: a sign over the corridor door; the plaque and (for SCPs that can breach) a status screen
# inside the observation room, on the wall with the cell door and window.
VIEW = {"S": N, "N": S, "E": W, "W": E}        # looking from the corridor at the cell
for s in scps:
    if "wing" not in s:
        continue
    side, wall = s["wing"], s["wall"]
    off = {"S": -0.25, "N": 0.25, "E": 0.25, "W": -0.25}[side]

    def at(u, w=wall):
        return (u, w + off) if side in "NS" else (w + off, u)

    rot = VIEW[side]
    px, pz = at(s["plaqueU"])
    prop("plaque", px, pz, rot, scp=s["id"], w=1.4, h=2.0, y=1.7)
    dx, dz = at(s["doorU"], s["cwall"])
    prop("sign", dx, dz, rot, w=2.0, h=0.45, y=3.25, text=f"SCP-{s['id']}  <size=70%>{s['cls']}</size>")
    if s["breach"]:
        prop("scpstatus", px, pz, rot, scp=s["id"], w=1.5, h=0.6, y=3.2)

# SCP-294's drink console, against the cell's east wall
_c294 = next(r for r in rooms if r["name"] == "SCP-294 Containment Cell")
prop("console", _c294["x1"] - 0.8, (_c294["z0"] + _c294["z1"]) / 2 + 0.5, E, text="SCP-294  -  SELECT A DRINK", buttons=[
    btn("Coffee", "obj:294", "Coffee"), btn("Cola", "obj:294", "Cola"),
    btn("Hot chocolate", "obj:294", "Cocoa"), btn("Surprise me", "obj:294", "Surprise")])
prop("sign", 1.75, 92, E, w=3.2, h=0.4, y=3.25, text="LCZ EAST WING  -->")
prop("sign", 4, 93.75, N, w=3.6, h=0.45, y=3.3, text="<b>LCZ EAST WING</b>  <size=70%>Safe / Euclid</size>")
prop("sign", 1.75, 142, E, w=3.4, h=0.45, y=3.3, text="HCZ EAST WING  -  Level 3")
prop("sign", 4, 143.75, N, w=3.6, h=0.5, y=3.6, text="<b>HCZ EAST WING</b>  <size=70%>Keter / Euclid</size>")
# equipment for the HCZ East Wing: extinguishers for SCP-457, stun guns for the rest
prop("table", 61.3, 142, E, w=3.0, d=0.8)
for k, it in enumerate(("extinguisher", "extinguisher", "stungun", "stungun")):
    prop("item", 61.3, 140.95 + 0.7 * k, E, item=it, y=0.79)
prop("sign", 61.75, 142, E, w=3.0, h=0.45, y=2.4, text="EQUIPMENT  <size=70%>extinguishers: SCP-457</size>")
prop("ammo", 59.0, 140.7, N)
prop("plant", 66, 9.2, N)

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
prop("status", -3.6, 157.7, N, w=2.2, h=1.4, y=2.4)
prop("table", -3.5, 156.8, N, w=3.0, d=0.8)
for k in range(3):
    prop("item", -4.3 + 0.8 * k, 156.8, N, item="stungun", y=0.79)
prop("item", 3.5, 156.8, N, item="decoy", y=0.79)
prop("table", 3.5, 156.8, N, w=1.6, d=0.8)
prop("generator", 4.5, 152.5, E)
prop("generator", -4.5, 152.5, W)
# HCZ weapons rack: rifles and a shotgun, ammo and medkits
prop("table", -3.5, 154.9, N, w=2.4, d=1.0)
for k, g in enumerate(("rifle", "rifle", "shotgun")):
    prop("gun", -4.3 + 0.7 * k, 154.75, N, item=g, y=0.79)
prop("ammo", 4.8, 155.6, E)
prop("item", 2.95, 156.8, N, item="medkit", y=0.79)
prop("sign", -3.5, 150.25, S, w=3.0, h=0.45, y=3.2, text="WEAPONS  <size=70%>R / aim down to reload</size>")

# HCZ North Wing
prop("sign", 0, 157.75, N, w=3.6, h=0.5, y=3.3, text="<b>HCZ NORTH WING</b>  <size=70%>Level 3</size>")
prop("sign", 0, 158.25, S, w=3.4, h=0.45, y=3.5, text="HCZ SECURITY POST")
prop("ammo", 1.5, 163.0, W)
prop("table", -1.4, 163.0, W, w=1.6, d=0.7)
prop("gun", -1.4, 162.6, W, item="smg", y=0.79)
prop("item", -1.4, 163.4, W, item="medkit", y=0.79)

# Super Heavy / Ultra Heavy Containment: checkpoint signs and the last gear before them
prop("sign", 0, 207.75, N, w=4.4, h=0.55, y=3.4, text="<color=#ff4040><b>SUPER HEAVY CONTAINMENT</b></color>  -  Level 4")
prop("sign", 0, 214.25, S, w=3.4, h=0.45, y=3.2, text="HCZ NORTH WING")
prop("sign", 0, 257.75, N, w=4.4, h=0.55, y=3.4, text="<color=#c060ff><b>ULTRA HEAVY CONTAINMENT</b></color>  -  Level 5")
prop("sign", 0, 264.25, S, w=3.4, h=0.45, y=3.2, text="SUPER HEAVY CONTAINMENT")
prop("sign", 0, 299.75, N, w=3.6, h=0.6, y=3.6, text="<b>APOLLYON</b> cannot be contained.\n<size=70%>Use the <b>THAUMIEL</b> SCPs: 1968 and 2000.</size>")
for cz in (211.0, 261.0):
    prop("table", -3.0, cz, W, w=2.4, d=0.8)
    prop("ammo", 3.3, cz, E)
prop("gun", -3.0, 210.3, W, item="rifle", y=0.79)
prop("gun", -3.0, 211.0, W, item="shotgun", y=0.79)
prop("item", -3.0, 211.7, W, item="pill", y=0.79)
prop("item", -3.0, 260.3, W, item="medkit", y=0.79)
prop("item", -3.0, 261.0, W, item="pill", y=0.79)
prop("item", -3.0, 261.7, W, item="pill", y=0.79)

# Incident terminals: type an SCP number to read its status. (Typing SCP-2521's number brings it to you.)
prop("keypad", 7.6, 86.5, W)                      # LCZ storage
prop("keypad", 1.2, 155.4, N)                     # HCZ security post
prop("keypad", -1.8, 212.6, E)                    # SHCZ checkpoint
prop("keypad", -6.5, 250.5, W, text="SCP-2521 INCIDENT LOG")

# SCP-1499-1: a dark plain, huge black buildings, tall figures that watch you
prop("mask_arrive", 332, -9, N)
prop("living_arrive", 295, 21.2, N)
for x, z, w, h, d in ((324, 6, 3.0, 12.0, 3.0), (340, 3, 4.0, 13.5, 2.5), (330, 10, 2.0, 10.0, 2.0), (343, -6, 1.5, 9.0, 4.0), (321, -5, 1.6, 11.0, 2.4)):
    prop("monolith", x, z, N, w=w, h=h, d=d)
for x, z, rot in ((329, 2, 200), (336, 6, 160), (325, -2, 120), (340, -4, 230), (333, 9, 180)):
    prop("figure", x, z, rot, h=2.8)

# Class-D Containment Zone props (map pixel coordinates through mx / mz).
def mprop(type_, px, py, rot=0, **kw):
    return prop(type_, mx(px), mz(py), rot, **kw)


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
# the stairs up to the CDC Viewing Room: a 1 m landing at the foot (they used to start against the wall, boxed in by
# the wall and the railing, so nobody could get on them), rising north to the platform by the upper door
mprop("stairs", 321, 127, N, w=2.8, d=5.0, h=UPPER)
mprop("platform", 342.5, 67, N, w=7.1, d=2.0, y=UPPER)
mprop("railing", 356.5, 77, N, w=4.3, y=UPPER)
mprop("railing", 335.3, 102, W, w=5.0, y=0.0, h=UPPER)        # along the open side of the steps, rising north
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
mprop("table", 80, 320, N, w=2.6, d=1.0)
for k, g in enumerate(("rifle", "pistol", "pistol")):
    mprop("gun", 70 + 10 * k, 322, N, item=g, y=0.79)
mprop("ammo", 60, 350, W)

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


# ------------------------------------------------------------------ double-wide hallways
# Every hallway was drawn 4 m wide. Each one sits in a band (an x range or a z range) that runs across the
# whole map; the band is stretched to 8 m and everything beyond it moves aside, so nothing overlaps. Things
# inside a band keep their place relative to the hallway's centre line (or stay against the wall they were
# against). The Class-D zone moves as one block, so its traced plan isn't distorted; the far-away areas
# (intake, pocket dimension, SCP-1499's world) don't move at all.
X_BANDS = [(-2, 2), (64, 68)]
Z_BANDS = [(-22, -18), (-4, 0), (4, 8), (86, 90), (90, 94), (140, 144)]
STICK = 1.2      # within this of a hallway wall: stay against it


def stretch(v, bands):
    out = v
    for a, b in bands:
        h = (b - a) / 2
        if v <= a + 1e-6:
            out -= h
        elif v >= b - 1e-6:
            out += h
        elif v - a < STICK:
            out -= h
        elif b - v < STICK:
            out += h
    return out


def in_band(v, bands, width=None):
    return any(a + 1e-6 < v < b - 1e-6 and (width is None or width >= (b - a) - 0.1) for a, b in bands)


PRISON_DZ = stretch(86.0, Z_BANDS) - 86.0
prison_rooms = [r for r in rooms if r["zone"] == "PRISON"]


def in_prison(x, z):
    return any(r["x0"] - 0.05 <= x <= r["x1"] + 0.05 and r["z0"] - 0.05 <= z <= r["z1"] + 0.05 for r in prison_rooms)


def move(x, z):
    if x > 200:
        return x, z
    if in_prison(x, z):
        return stretch(x, X_BANDS), z + PRISON_DZ
    return stretch(x, X_BANDS), stretch(z, Z_BANDS)


for o in openings:
    # an opening across a hallway, as wide as the hallway, doubles too
    if not in_prison(o["x"], o["z"]) and o["x"] < 200 and (in_band(o["x"], X_BANDS, o["width"]) or in_band(o["z"], Z_BANDS, o["width"])):
        o["width"] *= 2
    o["x"], o["z"] = move(o["x"], o["z"])
for p in props:
    p["x"], p["z"] = move(p["x"], p["z"])
for s in scps:
    s["x"], s["z"] = move(s["x"], s["z"])
    if "outside" in s:
        s["outside"][0], s["outside"][1] = move(s["outside"][0], s["outside"][1])
    if "pickup" in s:
        s["pickup"]["x"], s["pickup"]["z"] = move(s["pickup"]["x"], s["pickup"]["z"])
for r in rooms:
    if r["x0"] > 200:
        continue
    if r["zone"] == "PRISON":
        r["x0"], r["x1"] = stretch(r["x0"], X_BANDS), stretch(r["x1"], X_BANDS)
        r["z0"], r["z1"] = r["z0"] + PRISON_DZ, r["z1"] + PRISON_DZ
    else:
        # room edges are walls: never "stick", just stretch
        saved = STICK
        STICK = 0.0
        r["x0"], r["x1"] = stretch(r["x0"], X_BANDS), stretch(r["x1"], X_BANDS)
        r["z0"], r["z1"] = stretch(r["z0"], Z_BANDS), stretch(r["z1"], Z_BANDS)
        STICK = saved

# ------------------------------------------------------------------ top-floor links (laid out on the finished, double-wide plan)
# The Entrance Zone is the only way down: one lift at Checkpoint A to Light Containment. The Class-D block joins
# the Entrance Zone by a hallway on the same floor, and the research labs and offices are all up here too.

# Class-D block <-> Entrance Zone: out of the Class-D Zone Gate, east, south, then a passage past Ethics into the hallway
room("prison_hall_link", "Class-D Zone Corridor", "EZ", -56, 86, -28, 94, h=4.4)
room("ez_dlink_n", "Class-D Block Corridor", "EZ", -36, 52, -28, 86, h=4.4)
opening(-32, 86, "arch", width=6)
room("ez_dlink_m", "Class-D Block Corridor", "EZ", -36, 46, -12, 52, h=4.4)
opening(-32, 52, "arch", width=6)
room("ez_dlink_e", "Class-D Block Passage", "EZ", -18, 42.5, -6, 46, h=4.4)
opening(-15, 46, "arch", width=4)
opening(-6, 44.25, "arch", width=3)
prop("sign", -48.15, 86.3, S, w=4.6, h=0.5, y=3.05, text="CLASS-D CONTAINMENT ZONE  -  Level 2")
prop("sign", -28.3, 90, E, w=4.6, h=0.5, y=3.05, text="<b>ENTRANCE ZONE</b>  -  south")
prop("sign", -6.3, 44.25, W, w=3.6, h=0.5, y=2.95, text="<b>CLASS-D BLOCK</b>")
prop("sign", -17.7, 44.25, W, w=3.6, h=0.5, y=2.95, text="<b>CLASS-D BLOCK</b>  -  north")
for z in (60, 70, 80):
    prop("barrier", -29.0, z, W, w=1.2)

# the Research Wing, off the east end of the South Corridor (the labs and office that used to be in Light Containment)
room("ez_rw", "Research Wing", "EZ", 48, -22, 54, 8, h=4.4)
opening(48, -8, "arch", width=6)
room("ez_lab1", "Research Lab 1", "EZ", 54, -22, 64, -7, h=3.4, style="OFFICE")
opening(54, -14.5, "door", level=1, name="Lab 1")
room("ez_lab2", "Research Lab 2", "EZ", 54, -7, 64, 8, h=3.4, style="OFFICE")
opening(54, 0.5, "door", level=1, name="Lab 2")
room("ez_resoffice", "Research Office", "EZ", 48, 8, 55, 18, h=3.2, style="OFFICE")
opening(51.5, 8, "door", name="Research Office")
prop("sign", 48.3, -8, E, w=3.6, h=0.5, y=3.0, text="<b>RESEARCH WING</b>")
for z, txt in ((-14.5, "LAB 1"), (0.5, "LAB 2")):
    prop("sign", 53.7, z, E, w=1.2, h=0.4, y=2.85, text="<b>" + txt + "</b>")
prop("sign", 51.5, 7.7, N, w=2.6, h=0.4, y=2.85, text="Research Office")
for z0, z1 in ((-22, -7), (-7, 8)):
    cz = (z0 + z1) / 2
    prop("table", 59, cz, N, w=3.0, d=1.2)
    prop("desk", 61, z1 - 0.8, S, w=1.6, d=0.7, text="Analysis")
    prop("cabinet", 63.4, z0 + 1.5, W)
    prop("cabinet", 63.4, z0 + 2.5, W)
    prop("shelf", 59, z0 + 0.5, N)
prop("desk", 51.5, 15.5, N, w=2.0, d=0.8, text="Research Supervisor")
prop("chair", 51.5, 14.5, N)
prop("cabinet", 54, 16.8, N)
for z in (-18, 2):
    prop("barrier", 49.0, z, E, w=1.2)

# ------------------------------------------------------------------ wall-mounted props sit on the wall's surface

WALL_PROPS = ("sign", "status", "map", "credits", "plaque", "scpstatus")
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

# ------------------------------------------------------------------ the cafes: a white tree and a window wall
# (after the Site Phoenix reference footage: the cafeteria has a big white tree in it)
prop("tree", 12.0, -18.0, N, h=3.3)                                   # Staff Cafe (Entrance Zone)
prop("windowwall", 17.8, -18.5, W, w=9.0, h=2.2, y=0.9)
prop("tree", -34.0, 17.3, N, h=4.6)                                   # Cafeteria (Class-D zone)
prop("windowwall", -42.1, 30.0, E, w=18.0, h=3.0, y=1.0)

# ------------------------------------------------------------------ floors
# The spawn areas (Personnel Intake, the Entrance Zone and the Class-D block) are the top floor.
# The containment zones are sub-levels underneath, each deeper than the last, and every passage
# between two floors is a pair of elevators (SCPs ride them too).
TOP_ZONES = ("EZ", "PRISON") + FAR
SUBLEVELS = ("LCZ", "HCZ", "SHCZ", "UHCZ")
SUBLEVEL_NAME = {"LCZ": "Sub-level 1", "HCZ": "Sub-level 2", "SHCZ": "Sub-level 3", "UHCZ": "Sub-level 4"}
# the main hallways get a little headroom for their chamfered ceilings and braced pilasters
MODERN = ("EZ", "INTAKE", "LCZ", "HCZ", "SHCZ", "UHCZ")
# the briefing rooms (where each role spawns) get the security hall's headroom for its chamfered ceiling
for r in rooms:
    if r["id"] in ("security", "research", "mtf", "engineering", "admin"):
        r["h"] = max(r["h"], 4.0)
for r in rooms:
    w_, d_ = r["x1"] - r["x0"], r["z1"] - r["z0"]
    if r["zone"] in MODERN and r["y"] < 0.5 and min(w_, d_) >= 4 and max(w_, d_) >= 2.8 * min(w_, d_) and r.get("style") != "CHECKPOINT":
        # flat chamfered ceilings with braced pilasters everywhere (the Site Phoenix purge footage)
        r["h"] = max(r["h"], 4.4)
FLOOR_Y = {z: 0.0 for z in TOP_ZONES}
_y = 0.0
for z in SUBLEVELS:
    _y -= max(r["h"] for r in rooms if r["zone"] == z) + 3.0
    FLOOR_Y[z] = round(_y, 1)


def flat_room_at(x, z, y=None, eps=0.05):
    """The room around a point, on the old single-level plan (y = height above that plan's floor)."""
    hits = [r for r in rooms if r["x0"] - eps <= x <= r["x1"] + eps and r["z0"] - eps <= z <= r["z1"] + eps
            and (y is None or r["y"] - 0.1 <= y <= r["y"] + r["h"])]
    return hits


def prop_zone(p):
    yaw = math.radians(p["rot"])
    for off in (0.0, -0.3, 0.3):
        hits = flat_room_at(p["x"] + off * math.sin(yaw), p["z"] + off * math.cos(yaw), p["y"], eps=0.0)
        if len({r["zone"] for r in hits}) == 1:
            return hits[0]["zone"]
    hits = flat_room_at(p["x"], p["z"], p["y"])
    return hits[0]["zone"] if hits else None


def touching(o):
    """The two rooms an opening joins (on the single-level plan)."""
    out = []
    for r in rooms:
        if not r["y"] - 1e-6 <= o["y"] < r["y"] + r["h"] - 0.1:
            continue
        if (abs(o["x"] - r["x0"]) < 1e-6 or abs(o["x"] - r["x1"]) < 1e-6) and r["z0"] - 1e-6 <= o["z"] <= r["z1"] + 1e-6:
            out.append(r)
        elif (abs(o["z"] - r["z0"]) < 1e-6 or abs(o["z"] - r["z1"]) < 1e-6) and r["x0"] - 1e-6 <= o["x"] <= r["x1"] + 1e-6:
            out.append(r)
    return out


prop_zones = [prop_zone(p) for p in props]
open_rooms = [touching(o) for o in openings]
room_by_id = {r["id"]: r for r in rooms}
lift_pairs = []          # (upper lift room id, lower lift room id)
new_openings = []
for o, rs in zip(openings, open_rooms):
    zones = {r["zone"] for r in rs}
    if len(rs) != 2 or len({FLOOR_Y[z] for z in zones}) == 1:
        o["y"] += FLOOR_Y[rs[0]["zone"]] if rs else 0.0
        new_openings.append(o)
        continue
    up, down = sorted(rs, key=lambda r: -FLOOR_Y[r["zone"]])
    # the lifts sit just past the doorway: the upper one where the lower room used to be, and vice versa
    w = max(3.2, o["width"] + 1.2)
    depth = 3.0
    pair = []
    for here, there, kind in ((up, down, o["kind"]), (down, up, "door")):
        y = FLOOR_Y[here["zone"]]
        if abs(o["z"] - here["z0"]) < 1e-6 or abs(o["z"] - here["z1"]) < 1e-6:   # wall along x
            sgn = 1 if (there["z0"] + there["z1"]) / 2 > o["z"] else -1
            x0, x1 = o["x"] - w / 2, o["x"] + w / 2
            z0, z1 = sorted((o["z"], o["z"] + sgn * depth))
            face = N if sgn < 0 else S          # the car's back wall is away from the door: you face out
        else:
            sgn = 1 if (there["x0"] + there["x1"]) / 2 > o["x"] else -1
            z0, z1 = o["z"] - w / 2, o["z"] + w / 2
            x0, x1 = sorted((o["x"], o["x"] + sgn * depth))
            face = E if sgn < 0 else W
        lid = f"lift_{here['id']}_{there['id']}"
        rooms.append(dict(id=lid, name=f"Elevator ({here['name']})", zone=here["zone"], x0=round(x0, 3), z0=round(z0, 3),
                          x1=round(x1, 3), z1=round(z1, 3), h=3.2, y=y, style="LIFT"))
        no = dict(o)
        no["y"] = y
        no["kind"] = kind
        if kind == "door":
            no["level"] = 0
        new_openings.append(no)
        pair.append((lid, (x0 + x1) / 2, (z0 + z1) / 2, face, y, here, there))
        # the zone's name painted big on the wall over the lift door, on the room side
        zname_ = {"EZ": "ENTRANCE ZONE", "PRISON": "CLASS-D CONTAINMENT ZONE", "LCZ": "LIGHT CONTAINMENT ZONE",
                  "HCZ": "HEAVY CONTAINMENT ZONE", "SHCZ": "SUPER HEAVY CONTAINMENT ZONE", "UHCZ": "ULTRA HEAVY CONTAINMENT ZONE"}[here["zone"]]
        top_ = y + o.get("height", 2.4) + 0.25
        room_h = here["h"]
        if room_h - (top_ - y) >= 0.9:
            ph = min(1.3, room_h - (top_ - y) - 0.15)
            if abs(o["z"] - here["z0"]) < 1e-6 or abs(o["z"] - here["z1"]) < 1e-6:
                prop("paint", o["x"], round(o["z"] - sgn * 0.21, 3), N if sgn > 0 else S, w=7.0, h=ph, y=round(top_ + ph / 2, 3),
                     text=f"SITE PHOENIX\n<size=45%>{zname_}</size>")
            else:
                prop("paint", round(o["x"] - sgn * 0.21, 3), o["z"], E if sgn > 0 else W, w=7.0, h=ph, y=round(top_ + ph / 2, 3),
                     text=f"SITE PHOENIX\n<size=45%>{zname_}</size>")
    lift_pairs.append(pair)
openings[:] = new_openings
for r in rooms:
    if not r["id"].startswith("lift_"):
        r["y"] += FLOOR_Y[r["zone"]]
for p, z in zip(props, prop_zones):
    if z: p["y"] = round(p["y"] + FLOOR_Y[z], 3)
for s_ in scps:
    r = room_by_id[s_["room"]]
    s_["y"] = r["y"]
    if s_.get("pickup"): s_["pickup"]["y"] = round(s_["pickup"]["y"] + r["y"], 3)
# the cars: a call panel inside each, sending you to the other end
for (a, b) in lift_pairs:
    for me, other in ((a, b), (b, a)):
        lid, cx, cz, face, y, here, there = me
        dest = SUBLEVEL_NAME.get(there["zone"], "Surface") if FLOOR_Y[there["zone"]] < FLOOR_Y[here["zone"]] else \
               (SUBLEVEL_NAME.get(there["zone"], "Surface (Entrance Zone)" if there["zone"] == "EZ" else "Surface (Class-D Block)"))
        zname = {"EZ": "Entrance Zone", "PRISON": "Class-D Block", "LCZ": "Light Containment", "HCZ": "Heavy Containment",
                 "SHCZ": "Super Heavy Containment", "UHCZ": "Ultra Heavy Containment"}[there["zone"]]
        prop("lift", cx, cz, face, y=y, scp=other[0], text=f"{'DOWN' if other[4] < y else 'UP'} to <b>{zname}</b>\n<size=70%>{dest}</size>")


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
    if o["kind"] == "cell" and o["scp"] not in [s_["id"] for s_ in scps]:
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
    """SCPs walk each zone's main floor (raised rooms and the pocket dimension have no nodes)."""
    return r["zone"] not in FAR and r["y"] < FLOOR_Y[r["zone"]] + 0.5


def add_node(x, z, ri):
    nodes.append((round(x, 3), round(z, 3)))
    node_room.append(ri)
    room_nodes[ri].append(len(nodes) - 1)
    return len(nodes) - 1


for i, r in enumerate(rooms):
    if walkable(r):
        add_node((r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2, i)
for o in openings:
    if o["kind"] == "window" or o["y"] > FLOOR_Y[rooms[o["a"]]["zone"]] + 0.5 or not (walkable(rooms[o["a"]]) and walkable(rooms[o["b"]])):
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
# the elevators: a car's node joins the other car's node, on the other floor
rid_index = {r["id"]: i for i, r in enumerate(rooms)}
for (a, b) in lift_pairs:
    na, nb = room_nodes[rid_index[a[0]]], room_nodes[rid_index[b[0]]]
    edges.add(tuple(sorted((na[0], nb[0]))))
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

# canon behaviours for every SCP, including the ones with their own scripts (999, 131, ...)
for sc in scps:
    for k, v in CANON_DEFAULTS.items(): sc.setdefault(k, v)
    for k, v in CANON.get(sc["id"], {}).items():
        if not k.startswith("_"): sc[k] = v
    if sc["id"] in CANON_PROC: sc["proc"] = CANON_PROC[sc["id"]]

layout = dict(rooms=rooms, openings=openings, props=props, scps=scps,
              navX=[n[0] for n in nodes], navZ=[n[1] for n in nodes], navY=[rooms[ri]["y"] for ri in node_room], navRoom=node_room,
              navStart=adj_start, navAdj=adj_flat)
os.makedirs(os.path.join(ASSETS, "Data"), exist_ok=True)
with open(os.path.join(ASSETS, "Data", "layout.json"), "w") as f:
    json.dump(layout, f, indent=1)

# ------------------------------------------------------------------ floor plan images

from PIL import Image, ImageDraw, ImageFont

ZONE_COL = {"EZ": (214, 196, 150), "LCZ": (205, 210, 214), "HCZ": (150, 150, 160), "PRISON": (222, 160, 90),
            "PD": (40, 30, 30), "D1499": (30, 30, 40), "D002": (60, 15, 15), "SHCZ": (110, 100, 100), "UHCZ": (95, 85, 115)}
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
    xs = [r["x0"] for r in rooms if r["zone"] not in FAR] + [r["x1"] for r in rooms if r["zone"] not in FAR]
    zs = [r["z0"] for r in rooms if r["zone"] not in FAR] + [r["z1"] for r in rooms if r["zone"] not in FAR]
    minx, maxx, minz, maxz = min(xs) - 4, max(xs) + 4, min(zs) - 4, max(zs) + 4
    W_, H_ = int((maxx - minx) * scale), int((maxz - minz) * scale)
    img = Image.new("RGB", (W_, H_), (24, 26, 30))
    d = ImageDraw.Draw(img)
    P = lambda x, z: ((x - minx) * scale, (maxz - z) * scale)
    for r in rooms:
        if r["zone"] in FAR or r["y"] > FLOOR_Y[r["zone"]] + 0.5:
            continue
        a, b = P(r["x0"], r["z1"]), P(r["x1"], r["z0"])
        d.rectangle([a, b], fill=ZONE_COL[r["zone"]], outline=(30, 30, 30), width=max(1, int(scale / 5)))
    for r in rooms:     # upstairs rooms: outlined over the ground floor
        if r["y"] > FLOOR_Y[r["zone"]] + 0.5:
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
        col = {"Safe": (40, 170, 60), "Euclid": (230, 170, 0), "Keter": (200, 20, 20), "Apollyon": (20, 20, 20),
               "Thaumiel": (140, 60, 220)}[s["cls"]]
        rr = scale * 1.2
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col, outline=(0, 0, 0))
        if labels or True:
            f = font(int(scale * 1.3))
            d.text((x, y - rr - 2), "SCP-" + s["id"], fill=(10, 10, 10), font=f, anchor="md")
    if labels:
        f = font(int(scale * 0.9))
        labelled = set()
        for r in sorted(rooms, key=lambda r: -(r["x1"] - r["x0"]) * (r["z1"] - r["z0"])):
            if r["zone"] in FAR or "cell" in r["id"] or "solitary" in r["id"] or r["name"] in labelled:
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
            if r["y"] > FLOOR_Y[r["zone"]] + 0.5:       # upstairs: label near the top, in blue
                lines.append("(upstairs)")
                y = P(cx, r["z0"] + 4.0)[1]
                col = (30, 70, 190)
            d.multiline_text((x, y), "\n".join(lines), fill=col, font=f, anchor="mm", align="center")
    ft = font(int(scale * 2.2))
    for txt, (x, z) in {"ENTRANCE\nZONE": (60, -30), "LIGHT\nCONTAINMENT": (36, 62),
                        "HEAVY\nCONTAINMENT": (-38, 120), "SUPER HEAVY\nCONTAINMENT": (-32, 236), "ULTRA HEAVY\nCONTAINMENT": (-32, 282), "CLASS-D\nCONTAINMENT ZONE": (-75, 95)}.items():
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
