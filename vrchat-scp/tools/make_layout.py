"""Site Phoenix facility layout for the SCP Foundation VRChat world.

Writes:
  Assets/SCPFoundation/Data/layout.json     read by the Unity builder (SCP > Build Facility)
  Assets/SCPFoundation/Textures/FacilityMap.png   the wall map shown in the world
  layout.png                                 the same plan with labels, for the README

Everything in the world comes from this file: rooms (floor plan rectangles, octagons where
`cut` > 0), the openings between them (archways, doors, checkpoints, cell doors, windows,
lift doors), the contained SCPs and their cells, props (desks, consoles, items, stairs,
catwalks, boards) and the navigation graph the breached SCPs walk along. It also checks
the plan: every opening has to sit on the shared wall of exactly two rooms, no two rooms
overlap, every room can be walked to, and every SCP walker can reach the rest of its zone.

The site follows the five reference plans (Class-D block, Entrance Zone, Light, Heavy
Containment): each zone is one floor of its own, laid out from its plan at 1 px = 0.1 m,
with diagonal walls squared off (octagonal rooms keep their cut corners). The striped
stairs on the plans lead to small areas one storey below their zone's main floor.

  python make_layout.py
"""
import json, math, os, sys
from collections import deque

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
ASSETS = os.path.join(PROJECT, "Assets", "SCPFoundation")

rooms, openings, props, scps = [], [], [], []
room_index = {}

# Each zone is its own floor. The Entrance Zone and the Class-D block are the top floor; the
# containment zones are sub-levels under them. The main elevator (a real car) runs EZ <-> LCZ;
# the deeper zones are reached by the lifts at their checkpoints.
FLOOR_Y = {"EZ": 0.0, "PRISON": 0.0, "LCZ": -14.0, "HCZ": -28.0, "SHCZ": -42.0, "UHCZ": -56.0,
           "PD": 0.0, "D1499": 0.0, "D002": 0.0, "INTAKE": 0.0, "D106J": 0.0}
FAR = ("PD", "D1499", "D002", "INTAKE", "D106J")     # not part of the site: no nav nodes, not on the map
SUB = 4.6           # the stair-linked areas are one storey below their zone's floor
SUB_H = 4.2         # ... and this tall, so they stay clear of the floor above
BASE = 0.0          # floor of the zone being laid out: prop / opening y is relative to it


# ------------------------------------------------------------------ helpers

# The two deep zones are laid out in their own coordinates and moved to sit right under Heavy Containment's
# SHCZ checkpoint, so stairs can join them (see the emergency stairs).
ZONE_SHIFT = {"SHCZ": (92.5, -284.0), "UHCZ": (80.9, -334.0)}
WALL_IN = 0.2       # walls are this thick, inside each room's rectangle


def deep(zone, x0, z0, x1, z1):
    """A deep zone's rectangle, moved into place (ZONE_SHIFT)."""
    dx, dz = ZONE_SHIFT[zone]
    return x0 + dx, z0 + dz, x1 + dx, z1 + dz


def room(rid, name, zone, x0, z0, x1, z1, h=3.2, style=None, y=0.0, cut=0.0):
    """A rectangular room (an octagon when cut > 0: the corners are cut off by that much).
    y = floor height above the zone's floor (-SUB: the storey below)."""
    if rid in room_index:
        raise SystemExit(f"LAYOUT ERROR: duplicate room id {rid}")
    r = dict(id=rid, name=name, zone=zone, x0=round(x0, 3), z0=round(z0, 3), x1=round(x1, 3), z1=round(z1, 3),
             h=h, y=round(FLOOR_Y[zone] + y, 3), style=style or zone, cut=cut)
    room_index[rid] = len(rooms)
    rooms.append(r)
    return r


def R(rid):
    return rooms[room_index[rid]]


def opening(x, z, kind="door", width=1.6, level=0, scp="", name="", height=0.0, y=0.0, ya=None):
    """kind: arch | door | checkpoint | cell | bars | window | liftdoor. level: clearance needed (0 = none).
    y is relative to the current zone's floor (BASE); ya is an absolute height."""
    if height == 0.0:
        height = {"window": 1.2, "arch": 2.9, "checkpoint": 2.8, "cell": 2.8}.get(kind, 2.4)
    o = dict(id=len(openings), x=round(x, 3), z=round(z, 3), y=round(ya if ya is not None else BASE + y, 3), kind=kind,
             width=width, height=height, level=level, scp=scp, name=name, axis="", a=-1, b=-1)
    openings.append(o)
    return o


def prop(type_, x, z, rot=0, **kw):
    ya = kw.pop("ya", None)
    y = kw.pop("y", 0.0)
    p = dict(type=type_, x=round(x, 3), z=round(z, 3), y=round(ya if ya is not None else BASE + y, 3), rot=rot,
             w=kw.pop("w", 0.0), h=kw.pop("h", 0.0),
             d=kw.pop("d", 0.0), level=kw.pop("level", 0), text=kw.pop("text", ""), item=kw.pop("item", ""),
             scp=kw.pop("scp", ""), buttons=kw.pop("buttons", []), effect=kw.pop("effect", ""),
             shape=kw.pop("shape", ""), color=kw.pop("color", ""))
    if "next" in kw:
        p["next"] = kw.pop("next")
    if kw:
        raise ValueError(f"unknown prop args {kw}")
    props.append(p)
    return p


def btn(label, target, evt, level=0):
    return dict(label=label, target=target, evt=evt, level=level)


def rect_center(rid):
    r = R(rid)
    return (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2


# Viewing directions (prop "rot" = the way you face when you look at the prop).
N, E, S, W = 0, 90, 180, -90
EPS = 1e-6


def shared_wall(a, b):
    """The wall two rooms share: (axis, at, lo, hi). axis "x": the wall runs along x at z = at."""
    ra, rb = R(a), R(b)
    for k0, k1, other0, other1, ax in (("x0", "x1", "z0", "z1", "z"), ("z0", "z1", "x0", "x1", "x")):
        for at in ((ra[k1] if abs(ra[k1] - rb[k0]) < EPS else None), (ra[k0] if abs(ra[k0] - rb[k1]) < EPS else None)):
            if at is None:
                continue
            lo = max(ra[other0] + ra["cut"], rb[other0] + rb["cut"])
            hi = min(ra[other1] - ra["cut"], rb[other1] - rb["cut"])
            if hi - lo > 0.3:
                return ax, at, lo, hi
    raise SystemExit(f"LAYOUT ERROR: {a} and {b} share no wall")


def link(a, b, kind="door", width=1.6, at=None, frac=0.5, ya=None, **kw):
    """An opening on the wall between rooms a and b: at = the position along the wall (default: frac of the way)."""
    ax, wall, lo, hi = shared_wall(a, b)
    ra, rb = R(a), R(b)
    if width > hi - lo - 0.2:
        width = round(hi - lo - 0.2, 2)
    if at is None:
        at = lo + width / 2 + 0.1 + frac * (hi - lo - width - 0.2)
    if not lo + width / 2 - 1e-3 <= at <= hi - width / 2 + 1e-3:
        raise SystemExit(f"LAYOUT ERROR: opening {a}/{b} at {at} doesn't fit on the wall {lo}..{hi} (width {width})")
    y = ya if ya is not None else max(ra["y"], rb["y"])
    o = opening(wall, at, kind, width=width, ya=y, **kw) if ax == "z" else opening(at, wall, kind, width=width, ya=y, **kw)
    o["_rooms"] = (a, b)
    return o


def door_sign(o, rid, text, w=2.4, h=0.42):
    """A sign over a door, on the wall of room rid (readable from inside rid)."""
    r = R(rid)
    yy = min(o["y"] + o["height"] + 0.4, r["y"] + r["h"] - 0.35)
    if abs(o["x"] - r["x0"]) < EPS:
        prop("sign", r["x0"] + 0.25, o["z"], W, w=w, h=h, ya=yy, text=text)
    elif abs(o["x"] - r["x1"]) < EPS:
        prop("sign", r["x1"] - 0.25, o["z"], E, w=w, h=h, ya=yy, text=text)
    elif abs(o["z"] - r["z0"]) < EPS:
        prop("sign", o["x"], r["z0"] + 0.25, S, w=w, h=h, ya=yy, text=text)
    else:
        prop("sign", o["x"], r["z1"] - 0.25, N, w=w, h=h, ya=yy, text=text)


def wall_prop(type_, rid, side, u=None, **kw):
    """A prop hung on the inside of one wall of a room (side: the wall you look at, N/E/S/W)."""
    r = R(rid)
    if "ya" not in kw:
        kw["ya"] = r["y"] + kw.pop("y", 0.0)
    if side in (N, S):
        x = (r["x0"] + r["x1"]) / 2 if u is None else u
        return prop(type_, x, r["z1"] - 0.25 if side == N else r["z0"] + 0.25, side, **kw)
    z = (r["z0"] + r["z1"]) / 2 if u is None else u
    return prop(type_, r["x1"] - 0.25 if side == E else r["x0"] + 0.25, z, side, **kw)


STAIR_RUN = 1.6     # metres of run per metre of rise


def stairwell(rid, name, zone, x0, z0, x1, z1, up, style="CHECKPOINT"):
    """A stair room from the storey below (-SUB) up to the zone's floor. `up`: the way the stairs climb.
    The foot landing (1.2 m) is at the low end, the platform at the top end; the doors go on the end walls
    (or on a side wall beside the platform)."""
    r = room(rid, name, zone, x0, z0, x1, z1, h=SUB + 4.4, style=style, y=-SUB)
    run = SUB * STAIR_RUN
    across = (x1 - x0) if up in (N, S) else (z1 - z0)
    length = (z1 - z0) if up in (N, S) else (x1 - x0)
    if length < 1.2 + run + 1.6:
        raise SystemExit(f"LAYOUT ERROR: stairwell {rid} is too short ({length} m)")
    plat = length - 1.2 - run
    lo_y, hi_y = FLOOR_Y[zone] - SUB, FLOOR_Y[zone]
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    if up == N:
        prop("stairs", cx, z0 + 1.2, N, w=across - 0.45, d=run, h=SUB, ya=lo_y)
        prop("platform", cx, z1 - plat / 2, N, w=across - 0.4, d=plat, ya=hi_y)
    elif up == S:
        prop("stairs", cx, z1 - 1.2, S, w=across - 0.45, d=run, h=SUB, ya=lo_y)
        prop("platform", cx, z0 + plat / 2, S, w=across - 0.4, d=plat, ya=hi_y)
    elif up == E:
        prop("stairs", x0 + 1.2, cz, E, w=across - 0.45, d=run, h=SUB, ya=lo_y)
        prop("platform", x1 - plat / 2, cz, E, w=plat, d=across - 0.4, ya=hi_y)
    else:
        prop("stairs", x1 - 1.2, cz, W, w=across - 0.45, d=run, h=SUB, ya=lo_y)
        prop("platform", x0 + plat / 2, cz, W, w=plat, d=across - 0.4, ya=hi_y)
    return r


# ------------------------------------------------------------------ emergency stairs
# A brick stair tower beside each lift, in case the lifts fail: switchback flights in two lanes climbing the
# 14 m between two zones' floors, a landing at each end of every flight, a railing between the lanes. Both doors
# are on the landing at end A (the bottom one at the lower floor, the top one 14 m up).

TOWERS = {}         # room id -> dict(lo, hi, chain=[(x, z, y), ...] from the bottom landing to the top one)


def stair_tower(tid, name, zone_lo, zone_hi, x0, z0, x1, z1, end_a_at_max, flights=6):
    lo, hi = FLOOR_Y[zone_lo], FLOOR_Y[zone_hi]
    rise = hi - lo
    room(tid, name, zone_lo, x0, z0, x1, z1, h=rise + 3.4, style="CHECKPOINT")
    along_x = (x1 - x0) >= (z1 - z0)
    L_, Wd = ((x1 - x0), (z1 - z0)) if along_x else ((z1 - z0), (x1 - x0))
    hr = rise / flights
    run = hr * STAIR_RUN
    land = (L_ - 2 * WALL_IN - run) / 2
    if land < 1.2:
        raise SystemExit(f"LAYOUT ERROR: stair tower {tid} is too short")
    lw = (Wd - 2 * WALL_IN - 0.3) / 2
    lanes = (WALL_IN + lw / 2, Wd - WALL_IN - lw / 2)

    def pt(u, v):
        """u: metres in from end A, v: metres across from the low-coordinate side."""
        if along_x:
            return (x1 - u) if end_a_at_max else (x0 + u), z0 + v
        return x0 + v, (z1 - u) if end_a_at_max else (z0 + u)
    sgn = -1 if end_a_at_max else 1                         # world direction of +u along the long axis
    rot_up = (E if sgn > 0 else W) if along_x else (N if sgn > 0 else S)
    rot_down = (W if sgn > 0 else E) if along_x else (S if sgn > 0 else N)
    ua, ub = WALL_IN + land / 2, L_ - WALL_IN - land / 2   # the landings' centres
    chain = [(*pt(ua, Wd / 2), lo)]
    for k in range(flights):
        lane = lanes[k % 2]
        fwd = k % 2 == 0                                    # even flights climb from end A towards end B
        u0 = WALL_IN + land if fwd else L_ - WALL_IN - land
        d_ = 1 if fwd else -1
        y0 = lo + k * hr
        fx, fz = pt(u0, lane)
        rot = rot_up if fwd else rot_down
        prop("stairs", fx, fz, rot, w=lw - 0.05, d=run, h=hr, ya=y0)
        mx_, mz_ = pt(u0 + d_ * run / 2, Wd / 2)
        prop("railing", mx_, mz_, rot - 90, w=run, h=hr, ya=y0)
        for t_, yy in ((-0.3, y0), (run / 3, y0 + hr / 3), (2 * run / 3, y0 + 2 * hr / 3), (run + 0.3, y0 + hr)):
            chain.append((*pt(u0 + d_ * t_, lane), yy))
        uc = ub if fwd else ua
        cx, cz = pt(uc, Wd / 2)
        across, depth = Wd - 2 * WALL_IN, land
        prop("platform", cx, cz, N, w=depth if along_x else across, d=across if along_x else depth, ya=y0 + hr)
        chain.append((cx, cz, y0 + hr))
    # door_u: where the doors go along the side walls (on the landing at end A): x when the tower runs along x, else z
    TOWERS[tid] = dict(lo=lo, hi=hi, chain=chain, door_u=pt(ua, 0)[0] if along_x else pt(ua, 0)[1])
    return R(tid)


def tower_doors(tid, low_room, high_room, level):
    """The tower's two doors, on its landing at end A, into a room on each floor (sharing a side wall with it)."""
    u = TOWERS[tid]["door_u"]
    t = R(tid)
    for rid, title in ((low_room, ZONE_NAME[R(low_room)["zone"]]), (high_room, ZONE_NAME[R(high_room)["zone"]])):
        o = link(tid, rid, "door", width=1.1, at=u, level=level, name="Emergency Stairs")
        door_sign(o, rid, "<b>EMERGENCY STAIRS</b>", w=2.6)
        # inside, on the landing: which floor this is
        r = R(rid)
        yy = o["y"] + 2.75
        if abs(o["x"] - t["x0"]) < EPS or abs(o["x"] - t["x1"]) < EPS:
            side = W if abs(o["x"] - t["x0"]) < EPS else E
        else:
            side = S if abs(o["z"] - t["z0"]) < EPS else N
        wall_prop("sign", tid, side, u=u, w=1.6, h=0.5, ya=yy,
                  text=f"<b>{title.upper()}</b>\n<size=70%>{SUBLEVEL_NAME[r['zone']]}</size>")


class Plan:
    """Room rectangles in a reference plan's pixel coordinates (1 px = 0.1 m; plan up = north)."""

    def __init__(self, zone, ox, oy, mirror=False):
        self.zone, self.ox, self.oy, self.mirror = zone, ox, oy, mirror

    def x(self, px):
        return round(((self.ox - px) if self.mirror else (px - self.ox)) * 0.1, 3)

    def z(self, py):
        return round((self.oy - py) * 0.1, 3)

    def room(self, rid, name, px0, py0, px1, py1, **kw):
        xa, xb = sorted((self.x(px0), self.x(px1)))
        za, zb = sorted((self.z(py0), self.z(py1)))
        return room(rid, name, self.zone, xa, za, xb, zb, **kw)

    def stairs(self, rid, name, px0, py0, px1, py1, up, **kw):
        xa, xb = sorted((self.x(px0), self.x(px1)))
        za, zb = sorted((self.z(py0), self.z(py1)))
        return stairwell(rid, name, self.zone, xa, za, xb, zb, up, **kw)


# ------------------------------------------------------------------ lifts
# Checkpoint lifts between the deeper zones: a car at each end (a small room off the checkpoint),
# you ride from one to the other. The main elevator EZ <-> LCZ is a real car in a shaft (below).

lift_pairs = []
ZONE_TITLE = {"EZ": "ENTRANCE ZONE", "PRISON": "CLASS-D CONTAINMENT ZONE", "LCZ": "LIGHT CONTAINMENT ZONE",
              "HCZ": "HEAVY CONTAINMENT ZONE", "SHCZ": "SUPER HEAVY CONTAINMENT ZONE", "UHCZ": "ULTRA HEAVY CONTAINMENT ZONE"}
ZONE_NAME = {"EZ": "Entrance Zone", "PRISON": "Class-D Block", "LCZ": "Light Containment", "HCZ": "Heavy Containment",
             "SHCZ": "Super Heavy Containment", "UHCZ": "Ultra Heavy Containment"}
SUBLEVEL_NAME = {"EZ": "Surface", "PRISON": "Surface", "LCZ": "Sub-level 1", "HCZ": "Sub-level 2", "SHCZ": "Sub-level 3", "UHCZ": "Sub-level 4"}


def lift_end(rid, side, at=None):
    """A lift car off one wall of a room (side: which wall). Returns its description for lift_pair."""
    r = R(rid)
    w, depth = 3.2, 3.0
    if side in (N, S):
        u = (r["x0"] + r["x1"]) / 2 if at is None else at
        wall = r["z1"] if side == N else r["z0"]
        z0, z1 = (wall, wall + depth) if side == N else (wall - depth, wall)
        x0, x1 = u - w / 2, u + w / 2
        face = S if side == N else N
    else:
        u = (r["z0"] + r["z1"]) / 2 if at is None else at
        wall = r["x1"] if side == E else r["x0"]
        x0, x1 = (wall, wall + depth) if side == E else (wall - depth, wall)
        z0, z1 = u - w / 2, u + w / 2
        face = W if side == E else E
    lid = f"lift_{rid}"
    room(lid, f"Elevator ({r['name']})", r["zone"], x0, z0, x1, z1, h=3.2, style="LIFT", y=r["y"] - FLOOR_Y[r["zone"]])
    link(rid, lid, "door", width=2.0, name="Elevator")
    # the zone's name painted big on the wall over the lift door
    top_ = r["y"] + 2.4 + 0.25
    if r["h"] - (top_ - r["y"]) >= 0.9:
        ph = min(1.3, r["h"] - (top_ - r["y"]) - 0.15)
        wx, wz = ((u, wall - 0.21 if side == N else wall + 0.21) if side in (N, S) else (wall - 0.21 if side == E else wall + 0.21, u))
        prop("paint", wx, wz, side, w=7.0, h=ph, ya=round(top_ + ph / 2, 3), text=f"SITE PHOENIX\n<size=45%>{ZONE_TITLE[r['zone']]}</size>")
    return dict(id=lid, x=(x0 + x1) / 2, z=(z0 + z1) / 2, face=face, y=r["y"], zone=r["zone"])


def lift_pair(a, b):
    lift_pairs.append((a["id"], b["id"]))
    lift_id = len(lift_pairs)      # 0 is the main elevator; the checkpoint lifts are 1, 2, 3 (SCPFacility)
    for me, other in ((a, b), (b, a)):
        down = other["y"] < me["y"]
        prop("lift", me["x"], me["z"], me["face"], ya=me["y"], scp=other["id"], level=lift_id,
             text=f"{'DOWN' if down else 'UP'} to <b>{ZONE_NAME[other['zone']]}</b>\n<size=70%>{SUBLEVEL_NAME[other['zone']]}</size>")


# ================================================================== ENTRANCE ZONE (top floor)
# From the Entrance Zone plan; the reception octagon is at the origin.
BASE = FLOOR_Y["EZ"]
EZP = Plan("EZ", 1340, 670)

EZP.room("ez_reception", "Entrance Zone Reception", 1255, 580, 1420, 760, h=6.0, cut=4.0)
EZP.room("ez_west", "Entrance Zone West Hall", 1075, 420, 1140, 760, h=4.4)
EZP.room("ez_ml", "Main Elevator Hall", 805, 420, 1075, 600, h=5.0)
EZP.room("ez_cafe", "Cafeteria", 830, 600, 1000, 720, h=4.4, style="CAFE")
EZP.room("ez_kitchen", "Cafe Kitchen", 830, 720, 980, 770, h=3.4, style="CAFE")
EZP.room("ez_gym", "Weight Room", 1000, 620, 1075, 720, h=4.0, style="GYM")
# research (purple)
EZP.room("ez_conf", "Conference Room", 1140, 440, 1225, 530, h=3.4, style="OFFICE")
EZP.room("research", "Research Department", 1140, 530, 1255, 590, h=3.6, style="OFFICE")
EZP.room("research_entr", "Research Entrance Area", 1140, 590, 1255, 630, h=3.6, style="OFFICE")
EZP.room("ez_synth", "Synthesis Lab", 1260, 440, 1320, 580, h=3.6, style="OFFICE")
EZP.stairs("res_stairs", "Research Stairs", 1225, 420, 1260, 530, S)
EZP.room("res_lhall", "Research Lower Hall", 1180, 360, 1300, 420, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("res_meeting", "Meeting Room", 1180, 280, 1240, 360, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("res_spawn", "Research Spawn Area", 1240, 280, 1300, 360, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("res_int1", "Research Interview 1", 1120, 360, 1180, 390, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("res_int2", "Research Interview 2", 1120, 390, 1180, 420, h=SUB_H, y=-SUB, style="OFFICE")
# security (green)
EZP.room("security", "Security Department", 1140, 630, 1210, 760, h=4.0, style="OFFICE")
EZP.stairs("sec_stairs", "Security Stairs", 1210, 630, 1255, 760, S)
EZP.room("sec_lview", "Interrogation Viewing Area", 1120, 560, 1250, 630, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("sec_int1", "Interview 1", 1120, 500, 1180, 560, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("sec_int2", "Interview 2", 1180, 500, 1225, 560, h=SUB_H, y=-SUB, style="OFFICE")
# east: rally room (MTF), locker room, armory, admin zone, evacuation shelter
EZP.room("ez_east", "Entrance Zone East Hall", 1420, 640, 1650, 690, h=4.4)
EZP.room("ez_common_ne", "Common Area", 1420, 545, 1465, 640, h=3.6, style="OFFICE")
EZP.room("mtf", "Rally Room (Mobile Task Force)", 1465, 545, 1600, 640, h=4.4, style="OFFICE")
EZP.room("ez_rally_hall", "Rally Hall", 1420, 515, 1645, 545, h=3.6)
EZP.room("ez_break", "Locker Room", 1440, 455, 1530, 515, h=3.4, style="OFFICE")
EZP.room("armory", "Security Armory", 1530, 455, 1600, 515, h=3.4, style="OFFICE")
EZP.room("ez_admin_link", "Admin Corridor", 1600, 545, 1645, 640, h=3.6)
EZP.room("evac_tunnel", "Evac Shelter Tunnel", 1645, 340, 1690, 545, h=3.6, style="CHECKPOINT")
EZP.room("evac_common", "Evac Shelter Common Area", 1690, 340, 1850, 430, h=3.6)
EZP.room("evac_weights", "Evac Shelter Weights Room", 1690, 260, 1770, 340, h=3.6, style="GYM")
EZP.room("evac_cafe", "Evac Shelter Cafeteria", 1770, 260, 1880, 340, h=3.6, style="CAFE")
for k in range(3):
    EZP.room(f"evac_sq{k + 1}", f"Sleeping Quarters {k + 1}", 1850, 340 + 30 * k, 1940, 370 + 30 * k, h=3.2, style="OFFICE")
EZP.room("admin_entr", "Admin Zone Entrance Area", 1650, 625, 1735, 690, h=3.6, style="OFFICE")
EZP.room("archives", "Admin Zone Common Area", 1735, 620, 1885, 700, h=4.0, style="OFFICE")
EZP.room("admin", "Admin Zone Control Room (Site Director)", 1885, 620, 1945, 700, h=4.0, style="OFFICE")
EZP.room("admin_spawn", "Admin Zone Spawn Area", 1780, 570, 1885, 620, h=3.6, style="OFFICE")
EZP.room("ethics", "Auditorium (Ethics Committee)", 1780, 700, 1885, 785, h=4.4, style="OFFICE")
# engineering (gray)
EZP.room("engineering", "Containment Engineering", 1420, 690, 1500, 760, h=4.0, style="OFFICE")
EZP.stairs("eng_stairs", "Engineering Stairs", 1500, 690, 1610, 725, W)
EZP.room("eng_lcommon", "Staff Common Area", 1610, 670, 1700, 740, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("eng_view", "Staff Viewing Area", 1700, 670, 1780, 740, h=SUB_H, y=-SUB, style="OFFICE")
for k, (a_, b_) in enumerate(((1610, 1655), (1655, 1700), (1700, 1740), (1740, 1780))):
    EZP.room(f"eng_sq{k + 1}", f"Staff Sleeping Quarters {k + 1}", a_, 740, b_, 790, h=SUB_H, y=-SUB, style="OFFICE")
# the atrium, medical (teal), generator, Gate A
EZP.room("ez_plaza", "Entrance Zone Atrium", 1100, 760, 1500, 1000, h=6.0)
EZP.room("ez_sw", "Entrance Zone South-West Hall", 1005, 790, 1100, 870, h=4.4)
EZP.room("medical", "Medical Department", 955, 780, 1005, 880, h=3.6, style="OFFICE")
EZP.room("med_spawn", "Medical Spawn Area", 880, 780, 955, 845, h=3.6, style="OFFICE")
EZP.room("med_common", "Medical Common Area", 855, 845, 955, 935, h=3.6, style="OFFICE")
EZP.room("med_psych", "Psych Care", 805, 880, 855, 935, h=3.4, style="OFFICE")
EZP.stairs("med_stairs", "Medical Stairs", 900, 935, 945, 1045, N)
EZP.room("med_wait", "Medical Waiting Hall", 760, 1045, 1100, 1085, h=SUB_H, y=-SUB, style="OFFICE")
for k in range(4):
    EZP.room(f"med_inf{k + 1}", f"Infirmary {k + 1}", 760 + 55 * k, 1085, 815 + 55 * k, 1145, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("r500", "SCP-500 Storage", 980, 1085, 1040, 1145, h=SUB_H, y=-SUB, style="CELL")
EZP.room("med_xray", "X-Ray", 1040, 1085, 1100, 1145, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("med_view", "Medical Viewing Area", 700, 1045, 760, 1145, h=SUB_H, y=-SUB, style="OFFICE")
EZP.room("med_pad1", "Padded Cell 1", 650, 1045, 700, 1095, h=SUB_H, y=-SUB, style="SOFT")
EZP.room("med_pad2", "Padded Cell 2", 650, 1095, 700, 1145, h=SUB_H, y=-SUB, style="SOFT")
EZP.room("ez_gen", "EZ Generator", 1070, 1000, 1175, 1060, h=5.0)
EZP.room("ez_maint", "Maintenance Tunnel", 1065, 1060, 1290, 1100, h=3.4, style="CHECKPOINT")
EZP.room("gate_a", "Gate A", 1290, 1000, 1540, 1230, h=8.0)

# --- openings
link("ez_west", "ez_ml", "arch", width=5)
link("ez_ml", "ez_cafe", "door", width=2.0, name="Cafeteria")
link("ez_cafe", "ez_kitchen", "door", name="Cafe Kitchen")
link("ez_cafe", "ez_gym", "door", name="Weight Room")
link("ez_west", "ez_gym", "door", width=2.0, name="Weight Room")
link("ez_west", "research_entr", "door", width=2.0, name="Research Department")
link("research_entr", "research", "arch", width=3)
link("research", "ez_conf", "door", name="Conference Room", frac=0.3)
link("research", "res_stairs", "door", level=1, name="Research Stairs")
link("res_stairs", "res_lhall", "door", name="Research Stairs")
link("res_lhall", "res_meeting", "door", name="Meeting Room")
link("res_lhall", "res_spawn", "door", name="Research Spawn Area")
link("res_lhall", "res_int1", "door", name="Interview 1")
link("res_lhall", "res_int2", "door", name="Interview 2")
link("ez_synth", "ez_reception", "door", name="Synthesis Lab")
link("ez_west", "security", "door", width=2.0, name="Security Department")
link("security", "sec_stairs", "door", level=3, name="Interrogation", at=EZP.z(745))
link("sec_stairs", "sec_lview", "door", name="Interrogation")
link("sec_lview", "sec_int1", "door", level=3, name="Interview 1", frac=0.2)
link("sec_lview", "sec_int1", "window", width=2.0, frac=0.85)
link("sec_lview", "sec_int2", "door", level=3, name="Interview 2", frac=0.8)
link("sec_lview", "sec_int2", "window", width=1.4, frac=0.0)
link("ez_reception", "ez_common_ne", "arch", width=1.8)
link("ez_reception", "ez_east", "arch", width=4)
link("ez_reception", "engineering", "door", name="Containment Engineering")
link("ez_reception", "ez_plaza", "arch", width=7)
link("ez_common_ne", "ez_rally_hall", "arch", width=3)
link("ez_common_ne", "mtf", "door", name="Rally Room")
link("mtf", "ez_east", "door", width=2.0, level=4, name="Rally Room")
link("ez_rally_hall", "ez_break", "door", width=2.0, name="Locker Room")
link("ez_rally_hall", "armory", "door", level=3, name="Armory")
link("ez_break", "armory", "window", width=2.0)
link("ez_rally_hall", "ez_admin_link", "arch", width=3.5)
link("ez_admin_link", "ez_east", "arch", width=3.5)
link("ez_rally_hall", "evac_tunnel", "door", width=2.4, name="Evac Shelter")
link("evac_tunnel", "evac_common", "door", width=2.4, name="Evac Shelter", frac=0.7)
link("evac_common", "evac_weights", "door", width=2.0, name="Weights Room")
link("evac_common", "evac_cafe", "door", width=2.0, name="Evac Cafeteria")
for k in range(3):
    link("evac_common", f"evac_sq{k + 1}", "door", width=1.2, name=f"Sleeping Quarters {k + 1}")
link("ez_east", "admin_entr", "door", width=2.4, level=2, name="Admin Zone")
link("admin_entr", "archives", "arch", width=3)
link("archives", "admin", "door", level=3, name="Control Room")
link("archives", "admin_spawn", "door", width=2.0, name="Admin Spawn Area")
link("archives", "ethics", "door", width=2.0, name="Auditorium")
link("ez_east", "engineering", "door", width=2.0, name="Containment Engineering")
link("engineering", "eng_stairs", "door", level=1, name="Staff Quarters")
link("eng_stairs", "eng_lcommon", "door", name="Staff Quarters")
link("eng_lcommon", "eng_view", "arch", width=3)
for k in range(4):
    link("eng_lcommon" if k < 2 else "eng_view", f"eng_sq{k + 1}", "door", width=1.2, name=f"Sleeping Quarters {k + 1}")
link("ez_west", "ez_plaza", "arch", width=3.5)
link("ez_plaza", "ez_sw", "arch", width=5)
link("ez_sw", "medical", "door", width=2.0, name="Medical Department")
link("medical", "med_spawn", "door", name="Medical Spawn Area")
link("medical", "med_common", "door", name="Medical Common Area")
link("med_common", "med_psych", "door", name="Psych Care")
link("med_common", "med_stairs", "door", width=2.0, name="Infirmary")
link("med_stairs", "med_wait", "door", width=2.0, name="Infirmary")
for k in range(4):
    link("med_wait", f"med_inf{k + 1}", "door", width=1.6, name=f"Infirmary {k + 1}")
link("med_wait", "r500", "door", level=2, name="SCP-500")
link("med_wait", "med_xray", "door", name="X-Ray")
link("med_wait", "med_view", "door", name="Viewing Area")
for k in (1, 2):
    link("med_view", f"med_pad{k}", "door", level=2, name=f"Padded Cell {k}", frac=0.25)
    link("med_view", f"med_pad{k}", "window", width=1.6, frac=0.85)
link("ez_plaza", "ez_gen", "door", width=2.0, level=2, name="EZ Generator")
link("ez_gen", "ez_maint", "door", width=2.0, name="Maintenance Tunnel")
link("ez_maint", "gate_a", "door", width=2.0, level=2, name="Maintenance Tunnel")
link("ez_plaza", "gate_a", "checkpoint", width=3.0, level=3, name="Gate A", frac=0.55)

# --- the main elevator (M L on the plans): a car that really travels between the Entrance Zone and Light Containment
SHAFT = (-59.0, 13.0, -53.5, 18.5)       # under the Main Elevator Hall's west wall; LCZ's elevator hall is right below
room("main_shaft", "Main Elevator Shaft", "LCZ", *SHAFT, h=FLOOR_Y["EZ"] - FLOOR_Y["LCZ"] + 3.4, style="SHAFT")
_sz = (SHAFT[1] + SHAFT[3]) / 2
for zone_, item in (("EZ", "high"), ("LCZ", "low")):
    opening(SHAFT[2], _sz, "liftdoor", width=2.2, scp="main", name="Main Elevator", ya=FLOOR_Y[zone_])
    prop("liftcall", SHAFT[2] + 0.22, _sz + 1.7, W, scp="main", item=item, ya=FLOOR_Y[zone_])
    prop("paint", SHAFT[2] + 0.21, _sz, W, w=7.0, h=1.2, ya=FLOOR_Y[zone_] + 3.4,
         text=f"SITE PHOENIX\n<size=45%>{ZONE_TITLE[zone_]}  -  MAIN ELEVATOR</size>")
prop("mainlift", (SHAFT[0] + SHAFT[2]) / 2, _sz, E, scp="main", w=SHAFT[3] - SHAFT[1] - 0.4, d=SHAFT[2] - SHAFT[0] - 0.4,
     h=FLOOR_Y["EZ"] - FLOOR_Y["LCZ"], ya=FLOOR_Y["LCZ"])
MAIN_LIFT = ("ez_ml", "lcz_ml")

# ================================================================== CLASS-D CONTAINMENT ZONE (top floor, west of the Entrance Zone)
# From the Class-D plan. Its transfer area joins the Entrance Zone's main elevator hall by a corridor.
BASE = FLOOR_Y["PRISON"]
DP = Plan("PRISON", 2670, 870)
UP = 4.6                    # the upper tier of Medium Risk Containment (cells and catwalks)

DP.room("cdz_link", "Class-D Zone Corridor", 1870, 620, 2135, 670, h=4.4, style="CHECKPOINT")
DP.room("cdz_transfer", "CDC Transfer Area", 1720, 515, 1870, 770, h=6.0)
DP.room("cdz_tr2", "Transfer Room 2", 1590, 505, 1720, 625, h=3.6)
DP.room("cdz_access", "CDC Access Hall", 1590, 625, 1720, 665, h=3.6)
DP.room("cdz_tr1", "Transfer Room 1", 1590, 665, 1720, 775, h=3.6)
DP.room("cdz_checkpoint", "CDC Checkpoint", 1210, 480, 1590, 800, h=6.0, cut=6.0)
DP.room("cdz_armory", "CDC Armory", 1460, 410, 1590, 480, h=3.4, style="OFFICE")
DP.room("cdz_west", "CDC Hallway", 1090, 400, 1210, 850, h=5.0)
DP.room("cdz_gym", "CDC Gym", 1100, 195, 1250, 400, h=6.0, style="GYM", cut=4.0)
DP.room("cdz_al_hall", "AL Access Hall", 900, 145, 1430, 195, h=4.0)
DP.room("cdz_al_hall2", "AL Access Hall", 1405, 195, 1430, 480, h=4.0)
DP.room("cdz_al", "Assembly Line", 600, 90, 900, 450, h=7.0)
DP.room("cdz_al_ctrl", "AL Control Room", 900, 300, 980, 370, h=3.4, style="OFFICE")
DP.room("cdz_al_e", "Assembly Corridor", 900, 400, 1090, 450, h=4.0)
DP.room("cdz_junction", "CDC Junction", 580, 535, 840, 745, h=6.0, cut=6.0)
DP.room("cdz_jn_n", "Assembly Line Hall", 700, 450, 760, 535, h=4.4)
DP.room("cdz_jn_e", "CDC Corridor", 840, 610, 1090, 670, h=4.4)
DP.room("cdz_mrc", "Medium Risk Containment", 220, 540, 545, 750, h=10.4, style="BRICK")
DP.room("cdz_mrc_exit", "Medium Risk Exit", 545, 600, 580, 690, h=4.4, style="BRICK")
DP.room("cdz_tower", "Guard Tower", 150, 575, 220, 715, h=3.6, y=UP, style="OFFICE")
DP.room("cdz_jn_s", "Cafeteria Hall", 690, 745, 760, 790, h=4.4)
DP.room("cdz_cafeteria", "CDC Cafeteria", 600, 790, 880, 1080, h=5.0, style="CAFE")
DP.room("cdz_blackmarket", "Black Market", 880, 930, 1025, 1080, h=3.6)
DP.room("cdz_yard", "Boxing Ring Yard", 900, 1080, 1250, 1390, h=10.0)
DP.room("cdz_hr", "High Risk Entrance", 880, 670, 1010, 780, h=4.4)
DP.stairs("cdz_hr_stairs", "High Risk Stairs", 1010, 670, 1050, 785, N)
DP.room("cdz_hr_tunnel", "High Risk Tunnel", 960, 785, 1060, 812, h=SUB_H, y=-SUB, style="CHECKPOINT")
DP.room("cdz_airlock", "Class-E Airlock", 985, 812, 1035, 840, h=3.2, y=-SUB, style="CHECKPOINT")
DP.room("cdz_classe", "High Risk Containment", 900, 840, 1100, 920, h=SUB_H, y=-SUB, style="DCELL")
DP.room("cdz_lr_hall", "Low Risk Hall", 1270, 800, 1320, 880, h=4.0)
DP.room("cdz_lr_entr", "Low Risk Entrance", 1255, 880, 1355, 960, h=4.0)
DP.room("cdz_lr", "Low Risk Containment", 1305, 960, 1410, 1190, h=4.0)

# Medium Risk Containment: two tiers of cells along both long walls, catwalks along the upper tier
cells = []
MRC_X = [(295 + 50 * k, 345 + 50 * k) for k in range(5)]
for tier, ty in enumerate((0.0, UP)):
    for side, (py0, py1, door_py) in (("N", (500, 540, 540)), ("S", (750, 790, 750))):
        for k, (px0, px1) in enumerate(MRC_X):
            n = len(cells) + 1
            cid = f"cdz_cell{n}"
            DP.room(cid, f"Cell M-{n}", px0, py0, px1, py1, h=4.0, style="DCELL", y=ty)
            link("cdz_mrc", cid, "bars", width=1.6, level=2, name=f"Cell M-{n}")
            cells.append(cid)
for k in range(4):
    cid = f"cdz_lcell{k + 1}"
    DP.room(cid, f"Cell L-{k + 1}", 1410, 960 + 57.5 * k, 1460, 1017.5 + 57.5 * k, h=3.4, style="DCELL")
    link("cdz_lr", cid, "bars", width=1.4, level=2, name=f"Cell L-{k + 1}")
    cells.append(cid)
ecells = []
for k in range(4):
    cid = f"cdz_ecell{k + 1}"
    DP.room(cid, f"Class-E Cell {k + 1}", 900 + 50 * k, 920, 950 + 50 * k, 970, h=3.4, style="DCELL", y=-SUB)
    link("cdz_classe", cid, "bars", width=1.6, level=3, name=f"Class-E Cell {k + 1}")
    ecells.append(cid)
for k in range(3):
    cid = f"cdz_solitary{k + 1}"
    DP.room(cid, f"Solitary Confinement {k + 1}", 860, 840 + 26 * k, 900, 866 + 26 * k, h=3.2, style="DCELL", y=-SUB)
    link("cdz_classe", cid, "bars", width=1.2, level=3, name=f"Solitary {k + 1}")

link("cdz_link", "ez_ml", "arch", width=4)
link("cdz_transfer", "cdz_link", "checkpoint", width=2.4, level=2, name="Class-D Zone Gate")
link("cdz_access", "cdz_transfer", "door", width=2.0, name="CDC Access Hall")
link("cdz_tr2", "cdz_transfer", "door", width=2.0, level=2, name="Transfer Room 2")
link("cdz_tr1", "cdz_transfer", "door", width=2.0, level=2, name="Transfer Room 1")
link("cdz_tr2", "cdz_access", "door", width=1.6, name="Transfer Room 2")
link("cdz_tr1", "cdz_access", "door", width=1.6, name="Transfer Room 1")
link("cdz_checkpoint", "cdz_access", "checkpoint", width=2.4, level=2, name="CDC Checkpoint")
link("cdz_checkpoint", "cdz_armory", "door", level=3, name="CDC Armory")
link("cdz_checkpoint", "cdz_west", "arch", width=6)
link("cdz_checkpoint", "cdz_al_hall2", "door", width=2.0, level=2, name="AL Access Hall")
link("cdz_al_hall", "cdz_al_hall2", "arch", width=2.0)
link("cdz_al_hall", "cdz_gym", "door", width=2.0, name="CDC Gym")
link("cdz_gym", "cdz_west", "arch", width=5)
link("cdz_al_hall", "cdz_al", "door", width=2.4, name="Assembly Line")
link("cdz_al", "cdz_al_ctrl", "door", level=2, name="AL Control Room", frac=0.8)
link("cdz_al", "cdz_al_ctrl", "window", width=3.0, frac=0.25)
link("cdz_al", "cdz_al_e", "arch", width=4)
link("cdz_al_e", "cdz_west", "arch", width=4)
link("cdz_al", "cdz_jn_n", "arch", width=4.5)
link("cdz_jn_n", "cdz_junction", "arch", width=4.5)
link("cdz_junction", "cdz_jn_e", "arch", width=5)
link("cdz_jn_e", "cdz_west", "arch", width=5)
link("cdz_mrc", "cdz_mrc_exit", "door", width=3.0, name="Medium Risk Containment")
link("cdz_mrc_exit", "cdz_junction", "arch", width=4)
link("cdz_tower", "cdz_mrc", "door", width=1.6, level=2, name="Guard Tower", at=DP.z(600))
link("cdz_tower", "cdz_mrc", "window", width=6.0, at=DP.z(655))
link("cdz_junction", "cdz_jn_s", "arch", width=5)
link("cdz_jn_s", "cdz_cafeteria", "arch", width=5)
link("cdz_cafeteria", "cdz_blackmarket", "door", width=2.0, name="Black Market")
link("cdz_blackmarket", "cdz_yard", "door", width=2.4, name="Boxing Ring Yard")
link("cdz_jn_e", "cdz_hr", "door", width=2.4, name="High Risk Entrance")
link("cdz_hr", "cdz_hr_stairs", "door", width=1.6, level=3, name="High Risk Stairs", at=DP.z(688))
link("cdz_hr_stairs", "cdz_hr_tunnel", "door", width=2.0, name="High Risk Tunnel")
link("cdz_hr_tunnel", "cdz_airlock", "door", width=2.0, level=3, name="Class-E Airlock")
link("cdz_airlock", "cdz_classe", "door", width=2.0, level=3, name="High Risk Containment")
link("cdz_checkpoint", "cdz_lr_hall", "door", width=2.0, level=2, name="Low Risk Containment")
link("cdz_lr_hall", "cdz_lr_entr", "arch", width=3.5)
link("cdz_lr_entr", "cdz_lr", "door", width=2.0, name="Low Risk Containment")

# ================================================================== LIGHT CONTAINMENT ZONE (sub-level 1)
# From the LCZ plan, mirrored east-west so its main elevator sits right under the Entrance Zone's.
BASE = FLOOR_Y["LCZ"]
LZ = "LCZ"
room("lcz_ml", "Main Elevator Hall", LZ, -53.5, 0, -34, 26, h=5.0)
room("lcz_ne", "LCZ North Corridor", LZ, -34, 20, 6, 25, h=4.4)
room("lcz_se", "LCZ South Corridor", LZ, -34, 0, 30, 5, h=4.4)
room("lcz_storage", "LCZ Storage", LZ, -30, 5, -12, 20, h=4.0)
room("lcz_armory", "LCZ Armoury", LZ, -10, 12, -2, 20, h=3.6, style="OFFICE")
room("lcz_jn", "LCZ Junction", LZ, 6, 16, 16, 29, h=5.0, cut=2.0)
room("lcz_jn_s", "Junction Passage", LZ, 9, 5, 13, 16, h=4.0)
room("lcz_n", "Gate B Hallway", LZ, 9, 29, 14, 50, h=4.4)
room("gate_b", "Gate B Entrance", LZ, 6, 50, 17, 65, h=7.0)
room("lcz_gen", "LCZ Generator", LZ, -10, 50, 6, 64, h=6.0, cut=4.0)
room("lcz_loop", "Gate B Loop", LZ, 17, 55, 30, 60, h=4.0)
room("lcz_loop2", "Gate B Loop", LZ, 26, 25, 30, 55, h=4.0)
room("lcz_ne2", "LCZ North-East Corridor", LZ, 16, 20, 60, 25, h=4.4)
room("lcz_maint", "Maintenance Hallway", LZ, 30, 30, 44, 42, h=3.6, style="CHECKPOINT")
room("lcz_cdc_hall", "CDC Hallway", LZ, 60, 8, 66, 32, h=4.4)
room("lcz_cdcvr", "CDC Viewing Room", LZ, 66, 14, 80, 26, h=4.4, cut=3.0, style="OFFICE")
room("lcz_cdca1", "Class-D Cell Area 1", LZ, 46, 25, 60, 32, h=7.0)
room("lcz_cdca2", "Class-D Cell Area 2", LZ, 46, 8, 60, 20, h=7.0)
room("lcz_sd_hall", "SD Access Hallway", LZ, 60, -12, 66, 8, h=4.0)
room("lcz_sd_armoury", "SD Armoury", LZ, 52, -12, 60, -2, h=3.6, style="OFFICE")
room("lcz_sd_control", "SD Control Room", LZ, 66, -12, 76, -2, h=3.6, style="OFFICE")
room("lcz_c", "Hub Passage", LZ, 9, -6, 15, 0, h=4.4)
room("lcz_hub", "LCZ Central Hub", LZ, 2, -24, 22, -6, h=6.0, cut=5.0)
room("lcz_hub_se", "Hub East Passage", LZ, 22, -17, 32, -12, h=4.4)
room("lcz_cp_hall", "HCZ Checkpoint Hallway", LZ, 32, -40, 37, -12, h=4.4)
room("lcz_checkpoint", "HCZ CP (Checkpoint LCZ / HCZ)", LZ, 28, -58, 42, -40, h=5.0, style="CHECKPOINT")
room("lcz_hub_sw", "Hub West Passage", LZ, -8, -17, 2, -12, h=4.4)
room("lcz_173_hall", "SCP-173 Hallway", LZ, -13, -40, -8, -12, h=4.4)
room("lcz_173prep", "SCP-173 Prep. Zone", LZ, -28, -48, -2, -40, h=4.4)
room("s173", "SCP-173 Containment Chamber", LZ, -38, -68, -16, -48, h=7.0, style="CELL", cut=5.0)
room("c173", "SCP-173 Viewing Area", LZ, -16, -60, -6, -48, h=3.6)
room("r914", "SCP-914 Chamber", LZ, -30, -12, -14, 0, h=4.5, style="CELL")
room("lcz_wing", "LCZ Containment Wing", LZ, -53, -90, -49, 0, h=4.4)
LCZ_093 = stairwell("lcz_093_stairs", "SCP-093 Stairs", LZ, -24, 54, -10, 58, E)

link("lcz_ml", "lcz_ne", "arch", width=4)
link("lcz_ml", "lcz_se", "arch", width=4)
link("lcz_ml", "lcz_wing", "arch", width=3.6)
# the Joke Containment Wing: west of the Main Elevator Hall, past the lift shaft
room("lcz_joke", "Joke Containment Wing", LZ, -116, 20, -53.5, 24, h=4.4)
link("lcz_ml", "lcz_joke", "door", width=2.4, level=1, name="Joke Containment Wing")
# Anomalous Personnel Holding: where players who chose the SCP role start, at the west end of the Joke Wing.
# Clearance 2 to open (SCP players have all access, so they let themselves out when they like).
room("scp_holding", "Anomalous Personnel Holding", LZ, -116, 11, -107, 20, h=4.2, style="CELL")
link("lcz_joke", "scp_holding", "door", width=1.6, level=2, name="Anomalous Personnel Holding")
link("lcz_ne", "lcz_storage", "door", width=2.0, level=1, name="LCZ Storage")
link("lcz_se", "lcz_storage", "door", width=2.0, level=1, name="LCZ Storage")
link("lcz_ne", "lcz_armory", "door", level=3, name="LCZ Armoury")
link("lcz_ne", "lcz_jn", "arch", width=4)
link("lcz_jn", "lcz_jn_s", "arch", width=3.5)
link("lcz_jn_s", "lcz_se", "arch", width=3.5)
link("lcz_jn", "lcz_n", "arch", width=4.5)
link("lcz_n", "gate_b", "arch", width=4.5)
link("gate_b", "lcz_gen", "door", width=2.0, level=2, name="LCZ Generator")
link("gate_b", "lcz_loop", "arch", width=4.5)
link("lcz_loop", "lcz_loop2", "arch", width=3.5)
link("lcz_jn", "lcz_ne2", "arch", width=4.5)
link("lcz_loop2", "lcz_ne2", "arch", width=3.5)
link("lcz_loop2", "lcz_maint", "door", width=2.0, level=1, name="Maintenance Hallway")
link("lcz_ne2", "lcz_cdc_hall", "arch", width=4.5)
link("lcz_cdc_hall", "lcz_cdcvr", "door", width=2.0, level=2, name="CDC Viewing Room")
link("lcz_cdc_hall", "lcz_cdca1", "door", width=2.0, level=2, name="Class-D Cell Area 1")
link("lcz_cdc_hall", "lcz_cdca2", "door", width=2.0, level=2, name="Class-D Cell Area 2")
link("lcz_cdc_hall", "lcz_sd_hall", "arch", width=4)
link("lcz_sd_hall", "lcz_sd_armoury", "door", level=3, name="SD Armoury")
link("lcz_sd_hall", "lcz_sd_control", "door", level=2, name="SD Control Room")
link("lcz_se", "lcz_c", "arch", width=4.5)
link("lcz_c", "lcz_hub", "arch", width=4.5)
link("lcz_hub", "lcz_hub_se", "arch", width=3.5)
link("lcz_hub_se", "lcz_cp_hall", "arch", width=3.5)
link("lcz_cp_hall", "lcz_checkpoint", "checkpoint", width=2.4, level=3, name="Checkpoint LCZ / HCZ")
link("lcz_hub", "lcz_hub_sw", "arch", width=3.5)
link("lcz_hub_sw", "lcz_173_hall", "arch", width=3.5)
link("lcz_173_hall", "lcz_173prep", "door", width=2.4, level=1, name="SCP-173 Prep. Zone")
link("lcz_173prep", "s173", "cell", width=2.2, level=2, scp="173", at=-24.5)
link("lcz_173prep", "c173", "door", level=1, name="SCP-173 Viewing Area")
CHAMBER_WIN = {"173": ("c173", link("c173", "s173", "window", width=2.4, at=-56.5))}
link("lcz_se", "r914", "door", width=2.0, level=1, name="SCP-914", at=-22)
link("lcz_gen", "lcz_093_stairs", "door", level=3, name="SCP-093 Stairs")

# ================================================================== HEAVY CONTAINMENT ZONE (sub-level 2)
BASE = FLOOR_Y["HCZ"]
HP = Plan("HCZ", 630, 300)
HP.room("hcz_entr", "HCZ Entrance", 570, 150, 690, 300, h=6.0)
HP.room("hcz_n", "Heavy Containment Hallway", 410, 300, 1050, 380, h=5.0)
HP.room("hcz_tunnel_w", "West Tunnel Entrance", 285, 300, 410, 440, h=5.0)
HP.room("s682", "SCP-682 Containment Chamber", 300, 60, 505, 195, h=8.0, style="CELL")
HP.room("c682", "SCP-682 Viewing Area", 400, 195, 505, 260, h=3.6)
HP.room("hcz_682_hall", "SCP-682 Access", 455, 260, 485, 300, h=3.6)
HP.room("hcz_e", "East Tunnel Entrance", 905, 380, 1050, 500, h=5.0)
HP.room("hcz_096_link", "SCP-096 Access", 1050, 410, 1100, 480, h=4.0)
HP.room("hcz_096_prep", "SCP-096 Prep. Zone", 1100, 245, 1325, 485, h=6.0)
HP.room("s096", "SCP-096 Containment Chamber", 1140, 5, 1380, 245, h=8.0, style="CELL")
HP.room("c096", "SCP-096 Viewing Area", 1325, 245, 1380, 330, h=3.6)
HP.room("hcz_server", "HCZ Server Room", 500, 380, 680, 500, h=4.0)
HP.room("hcz_store", "HCZ Storage", 680, 380, 750, 500, h=3.6)
HP.room("hcz_c", "HCZ Central Corridor", 440, 380, 500, 700, h=5.0)
HP.room("hcz_w", "HCZ West Corridor", 390, 440, 440, 750, h=5.0)
HP.room("hcz_mid", "HCZ Mid Corridor", 500, 500, 1240, 560, h=5.0)
HP.room("hcz_armory", "HCZ Armory", 725, 560, 800, 620, h=3.6, style="OFFICE")
HP.room("hcz_maint", "Maintenance", 860, 560, 960, 640, h=3.6)
HP.room("c049", "SCP-049 Viewing Area", 195, 520, 300, 590, h=3.6)
HP.room("s049", "SCP-049 Containment Chamber", 130, 590, 300, 730, h=5.0, style="CELL")
HP.room("hcz_049_prep", "SCP-049 Prep. Zone", 300, 520, 390, 620, h=4.0)
HP.room("c939", "SCP-939 Viewing Area", 300, 640, 345, 700, h=3.6)
HP.room("hcz_939_prep", "SCP-939 Prep. Zone", 345, 640, 390, 700, h=3.6)
HP.room("hcz_682_prep", "SCP-682 Prep. Zone", 300, 195, 400, 260, h=3.6)
HP.room("s939", "SCP-939 Containment Chamber", 300, 700, 390, 785, h=5.0, style="CELL")
HP.room("hcz_106_hall", "SCP-106 Access", 390, 750, 440, 800, h=4.0)
HP.room("c106", "SCP-106 Viewing Area", 300, 800, 440, 880, h=3.6)
HP.room("s106", "SCP-106 Containment Chamber", 60, 800, 300, 1040, h=5.0, style="CELL106")
HP.room("hcz_106_prep", "SCP-106 Prep. Zone", 300, 880, 460, 1040, h=4.0)
HP.room("hcz_s", "HCZ South Corridor", 440, 700, 960, 760, h=5.0)
HP.room("hcz_nuke_hall", "Alpha Warhead Entrance", 600, 760, 650, 940, h=4.0, style="CHECKPOINT")
HP.room("hcz_nuke", "Alpha Warhead", 565, 940, 690, 1185, h=8.0)
HP.room("hcz_tun_n", "Generator Tunnel", 1240, 500, 1290, 830, h=4.4)
HP.room("hcz_tunnel", "Generator Tunnels (HCZ Containment Wing)", 1290, 760, 1965, 830, h=5.0)
HP.room("hcz_shcz_hall", "SHCZ Access", 1515, 830, 1575, 1000, h=4.4)
HP.room("hcz_shcz_chk", "Checkpoint HCZ / SHCZ", 1495, 1000, 1595, 1060, h=4.0, style="CHECKPOINT")
HP.room("hcz_gens", "HCZ Generator", 1965, 700, 2065, 890, h=5.0)

link("hcz_entr", "hcz_n", "arch", width=6)
link("hcz_n", "hcz_tunnel_w", "arch", width=5)
link("hcz_682_hall", "hcz_n", "door", width=2.0, level=3, name="SCP-682 Viewing Area")
link("hcz_682_hall", "c682", "door", width=2.0, level=3, name="SCP-682 Viewing Area")
link("c682", "hcz_682_prep", "door", width=1.6, level=3, name="SCP-682 Prep. Zone")
link("hcz_682_prep", "s682", "cell", width=3.0, level=4, scp="682", height=3.2, frac=0.5)
CHAMBER_WIN["682"] = ("c682", link("c682", "s682", "window", width=4.0, frac=0.8))
link("hcz_n", "hcz_e", "arch", width=6)
link("hcz_e", "hcz_096_link", "door", width=2.4, level=3, name="SCP-096 Prep. Zone")
link("hcz_096_link", "hcz_096_prep", "arch", width=3.5)
link("hcz_096_prep", "s096", "cell", width=2.2, level=4, scp="096", frac=0.3)
link("hcz_096_prep", "c096", "door", level=3, name="SCP-096 Viewing Area")
CHAMBER_WIN["096"] = ("c096", link("c096", "s096", "window", width=2.4))
link("hcz_n", "hcz_server", "door", width=2.0, level=2, name="HCZ Server Room")
link("hcz_n", "hcz_store", "door", width=2.0, level=1, name="HCZ Storage")
link("hcz_n", "hcz_c", "arch", width=5)
link("hcz_tunnel_w", "hcz_w", "arch", width=1.8)
link("hcz_c", "hcz_w", "arch", width=4, frac=0.25)
link("hcz_c", "hcz_mid", "arch", width=5)
link("hcz_e", "hcz_mid", "arch", width=6)
link("hcz_mid", "hcz_armory", "door", width=2.0, level=3, name="HCZ Armory")
link("hcz_mid", "hcz_maint", "door", width=2.0, level=1, name="Maintenance")
link("hcz_w", "hcz_049_prep", "door", width=2.4, level=3, name="SCP-049 Prep. Zone")
link("hcz_049_prep", "c049", "door", level=2, name="SCP-049 Viewing Area")
link("hcz_049_prep", "s049", "cell", width=2.2, level=3, scp="049")
CHAMBER_WIN["049"] = ("c049", link("c049", "s049", "window", width=2.4))
link("hcz_w", "hcz_939_prep", "door", level=3, name="SCP-939 Prep. Zone")
link("hcz_939_prep", "c939", "door", width=1.2, level=3, name="SCP-939 Viewing Area")
link("hcz_939_prep", "s939", "cell", width=2.4, level=4, scp="939")
CHAMBER_WIN["939"] = ("c939", link("c939", "s939", "window", width=2.4))
link("hcz_w", "hcz_106_hall", "arch", width=3.5)
link("hcz_106_hall", "c106", "door", width=2.0, level=4, name="SCP-106 Viewing Area")
link("c106", "hcz_106_prep", "door", width=2.0, level=4, name="SCP-106 Prep. Zone")
link("hcz_106_prep", "s106", "cell", width=2.2, level=4, scp="106")
CHAMBER_WIN["106"] = ("c106", link("c106", "s106", "window", width=2.4))
link("hcz_c", "hcz_s", "arch", width=5)
link("hcz_w", "hcz_s", "arch", width=4)
link("hcz_s", "hcz_nuke_hall", "door", width=2.4, level=3, name="Alpha Warhead Entrance")
link("hcz_nuke_hall", "hcz_nuke", "door", width=2.4, level=4, name="Alpha Warhead")
link("hcz_mid", "hcz_tun_n", "arch", width=4.5)
link("hcz_tun_n", "hcz_tunnel", "arch", width=5)
link("hcz_tunnel", "hcz_shcz_hall", "door", width=2.4, level=3, name="SHCZ Access")
link("hcz_shcz_hall", "hcz_shcz_chk", "arch", width=4)
link("hcz_tunnel", "hcz_gens", "door", width=2.4, level=2, name="HCZ Generator")

# ================================================================== SUPER HEAVY / ULTRA HEAVY CONTAINMENT (sub-levels 3 and 4)
BASE = FLOOR_Y["SHCZ"]
room("shcz_chk", "Checkpoint HCZ / SHCZ", "SHCZ", *deep("SHCZ", -4, 208, 4, 214), h=3.6, style="CHECKPOINT")
room("shcz", "Super Heavy Containment Corridor", "SHCZ", *deep("SHCZ", -3, 214, 3, 258), h=5.0)
link("shcz_chk", "shcz", "checkpoint", width=2.4, level=4, name="Checkpoint C")
BASE = FLOOR_Y["UHCZ"]
room("uhcz_chk", "Checkpoint SHCZ / UHCZ", "UHCZ", *deep("UHCZ", -4, 258, 4, 264), h=3.6, style="CHECKPOINT")
room("uhcz", "Ultra Heavy Containment Corridor", "UHCZ", *deep("UHCZ", -3, 264, 3, 300), h=5.5)
link("uhcz_chk", "uhcz", "checkpoint", width=2.4, level=5, name="Checkpoint D")

# ================================================================== rooms brought back from the earlier layout
# (fitted into free space beside the new halls; their props are further down)

# --- Entrance Zone: South-East Hall (garden, shooting range, Gate A reception), the Administration Wing
#     (O5 Council, Communications, Surveillance, server room) and the Research Wing (labs, research office)
BASE = FLOOR_Y["EZ"]
room("ez_se", "Entrance Zone South-East Hall", "EZ", 16, -17, 60.5, -12, h=4.4)
room("ez_garden", "Garden", "EZ", 16, -33, 38, -17, h=5.0)
room("ez_range", "Shooting Range", "EZ", 38, -33, 54, -17, h=3.6)
room("gate_a_rec", "Gate A Reception", "EZ", 20, -47, 32, -33, h=3.6)
room("ez_adm_hall", "Administration Wing", "EZ", 60.5, -17, 64.5, 28, h=4.0)
room("ez_o5", "O5 Council Office", "EZ", 64.5, -4, 74.5, 12, h=3.4, style="OFFICE")
room("ez_comms", "Communications", "EZ", 64.5, -20, 72.5, -4, h=3.2)
room("ez_surv", "Surveillance", "EZ", 64.5, 12, 74.5, 28, h=3.2)
room("ez_server", "EZ Server Room", "EZ", 56.5, 5, 60.5, 19, h=3.4)
room("ez_rw", "Research Wing", "EZ", -26.5, 25, -20.5, 55, h=4.4)
room("ez_lab1", "Research Lab 1", "EZ", -36.5, 25, -26.5, 40, h=3.4, style="OFFICE")
room("ez_lab2", "Research Lab 2", "EZ", -36.5, 40, -26.5, 55, h=3.4, style="OFFICE")
room("ez_resoffice", "Research Office", "EZ", -20.5, 41, -13.5, 51, h=3.2, style="OFFICE")
link("ez_plaza", "ez_se", "arch", width=4)
link("ez_se", "ez_garden", "arch", width=3, frac=0.4)
link("ez_se", "ez_range", "door", width=2.0, level=2, name="Shooting Range")
link("gate_a", "gate_a_rec", "door", width=2.0, name="Gate A Reception")
link("ez_se", "ez_adm_hall", "arch", width=4)
link("admin", "ez_adm_hall", "door", level=3, name="Administration Wing")
link("ez_adm_hall", "ez_o5", "door", level=5, name="O5 Council Office")
link("ez_adm_hall", "ez_comms", "door", level=3, name="Communications")
link("ez_adm_hall", "ez_surv", "door", level=3, name="Surveillance")
link("ez_adm_hall", "ez_server", "door", level=2, name="Server Room")
link("ez_west", "ez_rw", "arch", width=5)
link("ez_rw", "ez_lab1", "door", level=1, name="Lab 1")
link("ez_rw", "ez_lab2", "door", level=1, name="Lab 2")
link("ez_rw", "ez_resoffice", "door", name="Research Office")

# --- Light Containment: Research Corridor (south corridor <-> SD access hallway), test chambers, toilets
BASE = FLOOR_Y["LCZ"]
room("lcz_rs", "LCZ Research Corridor", LZ, 30, 0, 60, 5, h=4.0)
room("lcz_test1", "Test Chamber A", LZ, 38, -22, 50, 0, h=4.0)
room("lcz_test2", "Test Chamber B", LZ, 37, 5, 45, 20, h=4.0)
room("lcz_wc", "Toilets", LZ, 32, -12, 38, 0, h=3.2)
link("lcz_se", "lcz_rs", "arch", width=4)
link("lcz_rs", "lcz_sd_hall", "door", width=2.0, level=2, name="SD Access Hallway")
link("lcz_rs", "lcz_test1", "door", width=2.0, level=2, name="Test Chamber A")
link("lcz_rs", "lcz_test2", "door", width=2.0, level=2, name="Test Chamber B")
link("lcz_rs", "lcz_wc", "door", name="Toilets")

# --- Heavy Containment: Elevator Control, Panic Room, Test Room, Security Post
BASE = FLOOR_Y["HCZ"]
room("hcz_elev", "Elevator Control", "HCZ", 12, -20, 20, -8, h=3.6)
room("hcz_panic", "Panic Room", "HCZ", 20, -20, 27.5, -12, h=3.2)
room("hcz_test", "HCZ Test Room", "HCZ", 33, -34, 45, -26, h=4.0)
room("hcz_post", "HCZ Security Post", "HCZ", 45, -34, 61, -26, h=4.0, style="CHECKPOINT")
link("hcz_n", "hcz_elev", "door", level=2, name="Elevator Control")
link("hcz_mid", "hcz_panic", "door", level=3, name="Panic Room")
link("hcz_mid", "hcz_test", "door", width=2.0, level=2, name="HCZ Test Room")
link("hcz_mid", "hcz_post", "arch", width=4)
link("hcz_post", "hcz_tun_n", "door", width=2.0, level=2, name="Security Post")

# --- Class-D block: the lobby (CDC Viewing Room upstairs), courtyard with Cell Blocks A and B, lounge,
#     break rooms, CDC Armory hallway and counter, gym gate and second gym, evacuation shelter, item dealer
BASE = FLOOR_Y["PRISON"]
DP.room("cdz_lobby", "Lobby", 1360, 800, 1640, 920, h=8.0)
DP.room("cdz_viewing", "CDC Viewing Room", 1640, 800, 1840, 890, h=3.4, style="OFFICE", y=UP)
DP.room("cdz_stairs", "Stairs", 1640, 890, 1760, 950, h=UP + 3.6, style="CHECKPOINT")
DP.room("cdz_court", "Courtyard", 1460, 920, 1640, 1110, h=7.0)
DP.room("cdz_cbw", "Cell Block A", 1640, 990, 1753, 1067, h=4.0)
DP.room("cdz_cbe", "Cell Block B", 1513, 1110, 1590, 1223, h=4.0)
DP.room("cdz_lounge", "Lounge", 1753, 990, 1924, 1072, h=3.4)
DP.room("cdz_br1", "BR-1", 1780, 1072, 1835, 1129, h=3.2, style="OFFICE")
DP.room("cdz_br2", "BR-2", 1850, 1072, 1905, 1129, h=3.2, style="OFFICE")
DP.room("cdz_cdc_hall", "CDC Armory Hallway", 1430, 380, 1628, 410, h=3.2, style="OFFICE")
DP.room("cdz_armory2", "CDC Armory Counter", 1590, 410, 1628, 480, h=3.2, style="OFFICE")
DP.room("cdz_gym_gate", "Gym Gate", 1250, 280, 1405, 304, h=3.2, style="CHECKPOINT")
DP.room("cdz_gym_s", "Gym", 1022, 250, 1100, 328, h=4.0, style="GYM")
DP.room("cdz_evac", "Evacuation Shelter", 1250, 1200, 1335, 1254, h=3.4, style="CHECKPOINT")
DP.room("cdz_items", "Item Dealer", 518, 850, 600, 1000, h=3.4)
for k in range(3):
    for blk, rid_, px0, py0, px1, py1 in (("A", None, 1649 + 30 * k, 962, 1679 + 30 * k, 990),
                                         ("A", None, 1649 + 30 * k, 1067, 1679 + 30 * k, 1095),
                                         ("B", None, 1485, 1119 + 30 * k, 1513, 1149 + 30 * k),
                                         ("B", None, 1590, 1119 + 30 * k, 1618, 1149 + 30 * k)):
        n = len([c for c in cells if c.startswith("cdz_cell" + blk)]) + 1
        cid = f"cdz_cell{blk}{n}"
        DP.room(cid, f"Cell {blk}-{n}", px0, py0, px1, py1, h=3.0, style="DCELL")
        link("cdz_cbw" if blk == "A" else "cdz_cbe", cid, "bars", width=1.6, level=2, name=f"Cell {blk}-{n}")
        cells.append(cid)
link("cdz_checkpoint", "cdz_lobby", "arch", width=8)
link("cdz_lobby", "cdz_stairs", "door", level=2, name="Stairs", at=DP.z(905))
link("cdz_stairs", "cdz_viewing", "door", level=2, name="CDC Viewing Room", at=DP.x(1747))
link("cdz_lobby", "cdz_viewing", "window", width=7.0)
link("cdz_lobby", "cdz_court", "arch", width=7.6)
link("cdz_court", "cdz_cbw", "door", width=2.0, name="Cell Block A")
link("cdz_court", "cdz_cbe", "door", width=2.0, name="Cell Block B")
link("cdz_cbw", "cdz_lounge", "arch", width=4)
link("cdz_lounge", "cdz_br1", "door", width=1.4, name="BR-1")
link("cdz_lounge", "cdz_br2", "door", width=1.4, name="BR-2")
link("cdz_al_hall2", "cdz_cdc_hall", "arch", width=2.0)
link("cdz_cdc_hall", "cdz_armory2", "door", level=3, name="Armory Counter")
link("cdz_armory2", "cdz_armory", "door", level=3, name="CDC Armory")
link("cdz_gym", "cdz_gym_gate", "door", level=2, name="Gym Gate")
link("cdz_gym_gate", "cdz_al_hall2", "door", level=2, name="Gym Gate")
link("cdz_gym", "cdz_gym_s", "arch", width=5)
link("cdz_yard", "cdz_evac", "door", width=2.4, name="Evacuation Shelter")
link("cdz_cafeteria", "cdz_items", "arch", width=4)
BASE = 0.0

# the lifts down
BASE = 0.0
lift_pair(lift_end("lcz_checkpoint", S), lift_end("hcz_entr", N))
lift_pair(lift_end("hcz_shcz_chk", S), lift_end("shcz_chk", S))
lift_pair(lift_end("shcz", N), lift_end("uhcz_chk", S))

# the emergency stairs beside each lift
stair_tower("es_ez_lcz", "Emergency Stairs (EZ / LCZ)", "LCZ", "EZ", -57.1, 6.0, -53.5, 12.8, True)
tower_doors("es_ez_lcz", "lcz_ml", "ez_ml", 0)
stair_tower("es_lcz_hcz", "Emergency Stairs (LCZ / HCZ)", "HCZ", "LCZ", 24.0, -40.0, 30.8, -36.4, True)
tower_doors("es_lcz_hcz", "hcz_s", "lcz_checkpoint", 0)
stair_tower("es_hcz_shcz", "Emergency Stairs (HCZ / SHCZ)", "SHCZ", "HCZ", 96.5, -76.0, 100.1, -69.2, False)
tower_doors("es_hcz_shcz", "shcz_chk", "hcz_shcz_chk", 3)
stair_tower("es_shcz_uhcz", "Emergency Stairs (SHCZ / UHCZ)", "UHCZ", "SHCZ", 84.9, -76.8, 88.5, -70.0, True)
tower_doors("es_shcz_uhcz", "uhcz_chk", "shcz_chk", 4)

# ================================================================== the containment chambers of the SCPs in the wings

wing_cells = []     # (sid, cell room id, corridor side N/S/E/W, x0, z0, x1, z1, zone, y, door position)


def wing_cell(sid, zone, x0, z0, x1, z1, side, h, y=0.0, door_at=None):
    rid = f"cell_{sid}"
    room(rid, "Containment Cell", zone, x0, z0, x1, z1, h=h, style="CELL", y=y)
    wing_cells.append((sid, rid, side, x0, z0, x1, z1, zone, FLOOR_Y[zone] + y, door_at))


def core_cell(sid, zone, x0, z0, x1, z1, side, h, style, obs_lvl, cell_lvl, depth=3.0):
    """One of the original chambers: an observation room on the corridor side, the cell behind it."""
    if side == S:
        obs, cell = (x0, z0, x1, z0 + depth), (x0, z0 + depth, x1, z1)
    elif side == N:
        obs, cell = (x0, z1 - depth, x1, z1), (x0, z0, x1, z1 - depth)
    elif side == E:
        obs, cell = (x1 - depth, z0, x1, z1), (x0, z0, x1 - depth, z1)
    else:
        obs, cell = (x0, z0, x0 + depth, z1), (x0 + depth, z0, x1, z1)
    room(f"c{sid}", f"SCP-{sid} Observation", zone, *obs, h=3.4)
    room(f"s{sid}", f"SCP-{sid} Containment Cell", zone, *cell, h=h, style=style)
    return obs


# LCZ: the original Safe chambers on the north corridor
BASE = FLOOR_Y["LCZ"]
core_cell("999", "LCZ", -34, 25, -25, 35, S, 3.6, "SOFT", 1, 1)
core_cell("131", "LCZ", -25, 25, -16, 35, S, 3.6, "SOFT", 1, 1)
for sid in ("999", "131"):
    link("lcz_ne", f"c{sid}", "door", level=1, name=f"SCP-{sid}", frac=0.2)
    link(f"c{sid}", f"s{sid}", "cell", width=2.0, level=1, scp=sid, frac=0.2)
    CHAMBER_WIN[sid] = (f"c{sid}", link(f"c{sid}", f"s{sid}", "window", width=2.4, frac=0.85))

# LCZ: the plan's named chambers hold these wing SCPs
wing_cell("012", "LCZ", -16, 25, -6, 35, S, 3.6)           # SCP-151 on the plan
wing_cell("123", "LCZ", -6, 25, 6, 36, S, 5.4)             # a room at least 5 x 5 x 5 m, as its procedures ask
wing_cell("978", "LCZ", 16, 10, 26, 20, N, 3.6)            # SCP-963
wing_cell("1162", "LCZ", 26, 10, 36, 20, N, 3.6)           # SCP-1182
wing_cell("426", "LCZ", 14, 31, 26, 41, W, 3.6)            # SCP-427
wing_cell("2295", "LCZ", 22, -27, 32, -17, N, 3.6)         # SCP-2207
wing_cell("714", "LCZ", 8, -36, 18, -24, N, 3.6)           # SCP-714
wing_cell("018", "LCZ", 60, -24, 70, -12, N, 4.0)          # SCP-018
wing_cell("038", "LCZ", -13.8, -10, -3.8, 0, N, 6.0)       # beside SCP-914: a tall room for a tree
wing_cell("005", "LCZ", -36, 50, -24, 62, E, SUB_H, y=-SUB, door_at=56.0)   # SCP-093, down its stairs
# LCZ Containment Wing: south of the main elevator hall
_lw = ["294", "261", "458", "330", "529", "662", "085", "079", "1981", "895", "066",
       "053", "650", "372", "268", "207", "1499", "148", "1025", "1609", "513"]
for k in range(10):
    wing_cell(_lw[2 * k], "LCZ", -63, -90 + 9 * k, -53, -81 + 9 * k, E, 3.6)
    wing_cell(_lw[2 * k + 1], "LCZ", -49, -90 + 9 * k, -39, -81 + 9 * k, W, 3.6)
wing_cell(_lw[20], "LCZ", -56, -100, -46, -90, N, 3.6, door_at=-51.0)
# the Joke Containment Wing (scp-wiki.wikidot.com/joke-scps): six cells on the north side, five on the south
JOKE_WING = ["682-J", "173-J", "106-J", "049-J", "NUMBERONEDOGGO-J", "1960-J", "018-J", "014-J", "123-J", "007-J", "543-J"]
for k in range(6):
    wing_cell(JOKE_WING[k], "LCZ", -71 - 9 * k, 24, -62 - 9 * k, 33, S, 3.6)
for k in range(5):
    wing_cell(JOKE_WING[6 + k], "LCZ", -71 - 9 * k, 11, -62 - 9 * k, 20, N, 3.6)

# the Dr. Wondertainment Wing (scp-wiki tag "dr-wondertainment"): past the Joke Wing, a spine corridor with six
# branches west, ten cells on each side of each branch. Its SCPs come from tools/wondertainment.jsonl
WOND = []
_wf = os.path.join(os.path.dirname(os.path.abspath(__file__)), "wondertainment.jsonl")
if os.path.exists(_wf):
    for _ln in open(_wf, encoding="utf-8"):
        _ln = _ln.strip()
        if _ln.startswith("{"):
            _d = json.loads(_ln)
            if "error" not in _d:
                WOND.append(_d)
    WOND.sort(key=lambda d: int(d["id"]))
WOND_BRANCH_Z = [-40 + 20 * i for i in range(6)]
if WOND:
    room("wond_lobby", "Dr. Wondertainment Wing Entrance", LZ, -120, 19, -116, 25, h=4.4)
    room("wond_spine", "Dr. Wondertainment Wing", LZ, -124, -52, -120, 72, h=4.4)
    link("lcz_joke", "wond_lobby", "door", width=2.4, level=1, name="Dr. Wondertainment Wing")
    link("wond_lobby", "wond_spine", "arch", width=3.6)
    for i, zc in enumerate(WOND_BRANCH_Z):
        room(f"wond_b{i}", f"Dr. Wondertainment Wing, Aisle {i + 1}", LZ, -194, zc - 2, -124, zc + 2, h=4.4)
        link("wond_spine", f"wond_b{i}", "arch", width=3.6)
    for n, d in enumerate(WOND[:120]):
        i, r = divmod(n, 20)
        north, k = r < 10, r % 10
        zc = WOND_BRANCH_Z[i]
        if north:
            wing_cell(d["id"], "LCZ", -131 - 7 * k, zc + 2, -124 - 7 * k, zc + 10, S, 3.6)
        else:
            wing_cell(d["id"], "LCZ", -131 - 7 * k, zc - 10, -124 - 7 * k, zc - 2, N, 3.6)

# HCZ
BASE = FLOOR_Y["HCZ"]
wing_cell("035", "HCZ", HP.x(775), HP.z(300), HP.x(865), HP.z(150), S, 4.2)
wing_cell("008", "HCZ", HP.x(700), HP.z(880), HP.x(790), HP.z(760), N, 4.2)
wing_cell("457", "HCZ", HP.x(870), HP.z(880), HP.x(960), HP.z(760), N, 4.2)      # SCP-689 on the plan
HCZ_WING = ["076", "3199", "966", "1048", "2006", "055", "002", "019", "610", "247", "811", "280", "1013", "4666", "2845", "017", "1120"]
for k in range(9):
    wing_cell(HCZ_WING[k], "HCZ", HP.x(1290 + 75 * k), HP.z(760), HP.x(1365 + 75 * k), HP.z(670), S, 4.2)
for k, px in enumerate((1290, 1365, 1440, 1575, 1650, 1725, 1800, 1875)):
    wing_cell(HCZ_WING[9 + k], "HCZ", HP.x(px), HP.z(920), HP.x(px + 75), HP.z(830), N, 4.2)

# SHCZ / UHCZ
BASE = FLOOR_Y["SHCZ"]
for k, sid in enumerate(("1000", "1440", "2521", "1983")):
    wing_cell(sid, "SHCZ", *deep("SHCZ", -15, 216 + 10 * k, -3, 226 + 10 * k), E, 5.0)
for k, sid in enumerate(("2317", "1548", "140", "2718")):
    wing_cell(sid, "SHCZ", *deep("SHCZ", 3, 216 + 10 * k, 15, 226 + 10 * k), W, 5.0)
BASE = FLOOR_Y["UHCZ"]
for k, sid in enumerate(("4891", "3999", "4005", "2000")):
    wing_cell(sid, "UHCZ", *deep("UHCZ", -15, 264 + 9 * k, -3, 273 + 9 * k), E, 5.0)
for k, sid in enumerate(("1968", "179", "122", "3000")):
    wing_cell(sid, "UHCZ", *deep("UHCZ", 3, 264 + 9 * k, 15, 273 + 9 * k), W, 5.0)
BASE = 0.0

# which way each of the original SCPs faces in its cell (towards its cell door)
CORE_YAW = {"173": 0, "096": 180, "049": 90, "106": 90, "682": 180, "939": 90, "999": 180, "131": 180, "914": 0, "500": 0}

# ------------------------------------------------------------------ SCP-106's pocket dimension (no doors: you leave through the exits)

room("pocket", "Pocket Dimension", "PD", 290, -12, 314, 12, h=6.0, style="PD")

# ------------------------------------------------------------------ Personnel Intake: where everyone joins and picks a role
room("intake", "Personnel Intake", "INTAKE", 360, -8, 380, 8, h=4.8, style="OFFICE")

# ------------------------------------------------------------------ SCP-1499-1: where SCP-1499's gas mask takes you
room("d1499", "SCP-1499-1", "D1499", 320, -12, 344, 12, h=14.0, style="D1499")

# ------------------------------------------------------------------ inside SCP-002: a living room made of flesh
room("living002", "Inside SCP-002", "D002", 290, 20, 300, 28, h=3.0, style="D002")

# ------------------------------------------------------------------ SCP-106-J's cookout dimension: a suburban lawn
room("cookout106j", "The Cookout Dimension (SCP-106-J)", "D106J", 290, 40, 312, 58, h=9.0, style="LAWN")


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
     "Does not breach. Put items in the Intake booth, pick a setting and press Refine."),
    ("500", 9, "Safe", "Panacea", "r500", (0, 0), False,
     "A jar of red pills. One pill cures the taker of any disease within two hours (here: instantly).",
     "Does not breach. A pill cures SCP-049's Pestilence. The jar refills a pill a minute after one is taken."),
]
for sid, kind, cls, title, cell, (ox, oz), breach, desc, proc in SCP_INFO:
    cx, cz = rect_center(cell)
    scps.append(dict(id=sid, kind=kind, cls=cls, title=title, room=cell, x=cx, z=cz, breach=breach,
                     desc=desc, proc=proc, url=WIKI + "scp-" + sid, yaw=CORE_YAW[sid]))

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
    # SCP-038: its planter bed (the tree itself is built by SCPWorldBuilder.BuildEverythingTree)
    "038": [B((0, 0.06, 0), (3.0, 0.12, 3.0), "#5a5d63", tag="base"), B((0, 0.125, 0), (2.7, 0.02, 2.7), "#3a2a1c")],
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
    # ---- beside SCP-914 (scp-wiki.wikidot.com/scp-038, paraphrased)
    ("038", "Safe", "The Everything Tree", dict(kind=KOBJ, press="Look at the tree", lines=[
        "It looks like an ordinary apple tree. One branch has a wristwatch growing on it, ticking.",
        "A notice is pinned to the planter: <i>By order of Dr. Klein, NO vending machine snacks, personal items, films, music or canned beer.</i>",
        "The mister overhead hisses on and soaks the leaves. Twice a day, like clockwork.",
        "Something touched the bark recently: a small green bud is swelling on a low branch.",
        "Someone has carved into the trunk: <i>the beer tasted like sap. - K.</i>"]),
     "An apple tree that copies anything pressed against its bark. The copy buds on a branch and grows to full size within minutes, then drops. Copies of living things age very fast and die within weeks. Anomalous objects only grow partway.",
     "Safe. Watered twice a day by the overhead mister. Wear a hazmat suit near the bark. Press an object against the trunk to grow a copy; the Klein memo bans snacks from vending machines."),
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
    ("1120", "Euclid", "Freeze Tag", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while it's down)",
        lethal=True, hp=14, chase=3.4, wander=0.5, sense=20, voice="scrape", death="SCP-1120 (you turned to stone)"),
     "Human skeletons encased in a crust of volcanic rock. Usually dormant; once active, it charges the nearest living person "
     "(switching to anyone closer). Its touch paralyses you, and over three minutes your flesh turns to stone, soles to crown. "
     "Then it lies down on its back and goes dormant again.",
     "Never touch it. Procedure 1120-Epsilon: herd it back into its cell. Stun guns spark off the rock; 14 gunshots on the bone "
     "bring it down. Once it's down or dormant, press <b>Escort</b>."),
]

# ---- LCZ north corridor
NEW_SCPS += [
    ("123", "Euclid", "Contained Black Hole", dict(kind=KOBJ, press="Insert an object", lines=[
        "A grey geodesic sphere, 65 cm across, strapped to a table. Through the gaps you can see a pinprick of perfect black at its centre.",
        "You lean closer. Your sleeves tug toward it. Everything here feels a little heavier.",
        "Light bends around the centre. The far wall looks warped through the gaps.",
        "A note on the table: NO HOOKS. NO STRAPS, LACES OR DANGLING CLOTHING. TIE BACK LONG HAIR."]),
     "A hollow geodesic sphere of 60 grey panels holding a black sphere about a millimetre wide: a black hole of around 10^29 kg, "
     "its gravity damped by the shell. Within 3 m you feel the pull; at its surface your weight doubles. Anything put through the gaps "
     "accelerates into the centre and vanishes.",
     "Level 2 to enter. Nothing dangling near it: get within a metre holding something and it's pulled out of your hands and swallowed. "
     "Press <b>Insert an object</b> while holding something to dispose of it (proposed as a disposal unit, Addendum 123a)."),
]

# ---- the Joke Containment Wing (joke articles from scp-wiki.wikidot.com/joke-scps; their own object classes)
NEW_SCPS += [
    ("682-J", "KETUR", "SUPER BESTEST LIZERD EVER", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while it's tiny)",
        lethal=True, hp=6, chase=2.8, wander=1.3, sense=16, voice="growl", death="SCP-682-J (it ate you. Lizerd wins)"),
     "A big lizard with big teeth (drawn grey: no white crayons). It can turn into anything, shrink or grow at will, eat anything, "
     "and never die. IQ of a bajillion and one.",
     "Don't talk to it, it is very tricky. Its bite eats you. Hit it 6 times: it shatters, puts itself back together very small, "
     "and 'wins'. Press <b>Escort</b> while it's tiny and put it back in its acid tank."),
    ("173-J", "Euclid", "The Original \"The Sculpture\"", dict(kind=KGEN, ai="statue", recon="restrain", press="Pat it (keep watching)",
        chase=3.6, wander=1.4, sense=14, voice="scrape",
        touch="You blinked. It stands on you to get your attention, then turns your head toward the window: it wants to go outside and play."),
     "Concrete and rebar with a cat face in spray paint. It can't move while seen; unwatched, it moves at up to three shenanigans "
     "per second, stands uncomfortably close, and stands ON you if you blink. Its floor is covered in chocolate pudding. "
     "Given a sombrero, it enters a fiesta state.",
     "Don't blink. Keep it in sight and give it a friendly pat: press <b>Pat it</b> 3 times (\"Run along now, you little scamp\")."),
    ("049-J", "euclid", "The Plague Fellow", dict(kind=KGEN, ai="hunt", recon="subdue", press="Escort (while subdued)",
        lethal=True, hp=4, chase=2.3, wander=1.1, sense=14, voice="laugh",
        death="SCP-049-J (it cured you with a shoe. \"Patient is healed.\")"),
     "A plague doctor whose robes are moss, tissues and smaller plague doctor masks. He sweats for no reason and says he is the cure. "
     "He cures nothing: his treatment is a shoe, and it kills.",
     "Two armed guards with rifles and stun batons. Subdue him (4 hits) and press <b>Escort</b>. He usually slips away anyway, "
     "especially if anyone argues about 二 and 两."),
    ("NUMBERONEDOGGO-J", "Safe", "The Goodest of Good Boys", dict(kind=KGEN, ai="friend", recon="follow", press="Pet him",
        chase=2.8, wander=1.3, sense=10, voice="sting",
        touch="Indigo leans on your legs. Wholesomatic radiation washes over you. (Dr. Holland's measurements. Not confirmed.)",
        follow="He trots after you. Lead him back to his unit (the FREE CHOW box will do the rest).", lines=[
            "You say \"sit\". He sits. Perfectly.",
            "He rolls over, then plays dead, then peeks at you with his blue eye to check you saw.",
            "You spell out W-A-L-K. His ears shoot up. He definitely understood that.",
            "He stands on his hind legs and sings Pagliacci. Four whole minutes. He bows.",
            "Somewhere, a researcher sneezes. \"Cats?\" \"Allergies.\"",
            "Proposal #37 to make him SCP-001 has been filed. DENIED."]),
     "Indigo, an 18-month-old Siberian Husky with one brown eye and one blue. Dr. Holland proposed him for SCP-001 thirty-six "
     "times. He knows tricks, sings opera, and would tear bad guys to shreds, but would never hurt a fly.",
     "Harmless. He roams the site, and being near him heals you. Press <b>Pet him</b> and he follows you back to his unit."),
    ("106-J", "Keter-Coquam", "The Barbecue Man", dict(kind=KOBJ, press="Say hello", lines=[
        "He doesn't look away from the game. \"Not now, kid, it's the playoffs.\"",
        "You touch the armrest. It's char-grilled now, with sauce. It'll go cold and stale in four hours.",
        "He's appraising a raw steak someone left out. He's very distracted.",
        "Somebody stole one of his sub-articles. He's not angry. He's just disappointed.",
        "Classic rock plays from the den speakers. He taps his marinated foot."]),
     "An elderly man basted in a thick marinade, watching sports in an armchair in a basement den. Anything he touches is char-grilled. "
     "He pulls guests through stoves into his cookout dimension and feeds them, sometimes for days.",
     "Stay away from him (60 m, officially). Hang around or say hello and you may be invited in: he feeds you, gives you life advice, "
     "and lets you go eventually. Any ingredients lost to him are to be considered delicious."),
    ("1960-J", "Keter", "Stone Sphere", dict(kind=KOBJ, press="Observe the sphere", death="SCP-1960-J (you suffocated the moment you touched it)", lines=[
        "From the door it's bright white. Up close it's dark grey. It circles endlessly with no visible propulsion.",
        "The temperature readout swings from -200 to 120 degrees. The sphere doesn't change at all.",
        "Probe SRV-3 got close, sent a few pictures between interruptions, and stopped transmitting.",
        "A change in its path could be an XK-class end-of-the-world scenario. It's a rock. A basalt rock."]),
     "A white basalt sphere floating in a circle with no visible support. Everything near it goes silent, it pulls you in, "
     "and touching it without a full environmental suit suffocates you almost at once.",
     "Uncontained. Observe from the window. Inside its cell it pulls you toward it, harder the closer you get. Do not touch it."),
    ("018-J", "Safe", "Normal Trench Coat Worn By An Adult", dict(kind=KOBJ, press="Look at the coat", lines=[
        "A plain brown trench coat with no labels. The collar only fits one head.",
        "Recovered in Dubuque, Iowa, after a very large, misshapen adult tried to give blood. It was nine children.",
        "Incident 018-J-A: 75 children in one coat. They were defeated with a long R-rated film and a warm theatre.",
        "A sign on the pedestal: DO NOT GIVE THE COAT ALCOHOL, VEHICLES OR CLEARANCE."]),
     "A brown trench coat. Whoever wears it is seen as one perfectly normal adult, and the wearers get stronger, quicker and "
     "tougher (not smarter).",
     "Take it from its pedestal and hold it: you run faster and jump higher while you have it on. Do not grant access to "
     "anything on the basis of apparent adulthood. Return it when done."),
    ("014-J", "Keter", "A Fork", dict(kind=KOBJ, press="Request a viewing", lines=[
        "An antique nickel-silver dinner fork, unwashed since the 1890s. Last used on beef. One tine bent outward.",
        "It is Very Important. You feel it deeply. You couldn't say why.",
        "A memo on the wall: Agent Spoon's request to decommission it. DENIED: no evidence of any immediate threat."]),
     "An antique dinner fork with a bent tine and brown stains. Its qualities are known only to the highest coordinators, "
     "who say it is Very Important.",
     "Viewing must be requested three weeks in advance (press once and wait). Viewers are quarantined for 48 hours and "
     "evaluated. Anyone compromising it is terminated at once: don't shoot it. Wash your hands."),
    ("123-J", "Safe", "Amazing Butter-like Substance!", dict(kind=KOBJ, press="Spread some on a cracker"),
     "A tub labelled \"I Can't Believe It's Not Butter\". On a cracker it tastes exactly like butter. Side effects include "
     "shock, paranoia and a healthier lifestyle.",
     "Kept in the staff fridge; staff may use it. Take a cracker with some on it and eat it (trigger). Most people come out healthier."),
    ("007-J", "Euclid, awaiting advancement to Keter", "Unidentified Muffin Creature", dict(kind=KGEN, ai="statue", recon="catch",
        press="Grab the muffin", chase=2.0, wander=1.2, sense=10, voice="sting",
        touch="You were near the muffin. There are crumbs on your lips. You didn't eat anything. Officer Blake would like to borrow an SCP form."),
     "A blueberry muffin. Leave it unattended or unwatched and it's gone, and anyone who was near it has crumbs on their lips. "
     "The site's other pastries may be waking up.",
     "Do not engage it. It moves only when nobody is looking, and turns up right behind people. If you find it, press "
     "<b>Grab the muffin</b> and it goes back on its plate (the cafeteria stays under armed guard)."),
    ("543-J", "Grinchlike Constantinople", "Tweetle Beetles", dict(kind=KOBJ, press="Run the next experiment"),
     "Tweetle beetles. When two meet, every beetle nearby splits into two teams and they battle, with anything at hand. "
     "They're invulnerable, and the battle only stops when they're all separated. They're kept battling in a bottle.",
     "Keep the bottle corked. Never shoot it: that's an XK-Tweetle-Beetle-Battle-Breaching-Bottle Situation, and the "
     "beetles wreck everything nearby until MTF Epsilon-11 \"Nine-Tailed Fox in Socks\" sweeps them up."),
]
# SCP-123: a sturdy table, the geodesic sphere strapped on top (dark gaps between its panels), chains to the table legs
MODELS["123"] = [B((0, 0.75, 0), (1.4, 0.08, 1.0), "#4a4c50"), *[B((dx, 0.36, dz), (0.08, 0.72, 0.08), "#3a3c40") for dx in (-0.62, 0.62) for dz in (-0.42, 0.42)],
                 Sp((0, 1.13, 0), (0.65, 0.65, 0.65), "#8c8f94"),
                 *[B((0.33 * math.cos(math.radians(a)) * math.cos(math.radians(e)), 1.13 + 0.33 * math.sin(math.radians(e)),
                      0.33 * math.sin(math.radians(a)) * math.cos(math.radians(e))), (0.06, 0.06, 0.06), "#050505", m=1, rot=(e, -a, 0))
                   for a in range(0, 360, 45) for e in (-30, 0, 30)],
                 B((0, 1.13, 0), (0.05, 0.68, 0.68), "#5a4a30"), B((0, 1.13, 0), (0.68, 0.68, 0.05), "#5a4a30"),       # the straps
                 Cy((0.5, 0.95, 0), (0.02, 0.25, 0.02), "#9a9da3", rot=(0, 0, 50)), Cy((-0.5, 0.95, 0), (0.02, 0.25, 0.02), "#9a9da3", rot=(0, 0, -50))]
MODELS["682-J"] = [Cp((0, 0.55, 0), (0.7, 1.1, 0.6), "#5c8a3a", rot=(90, 0, 0)), Sp((0, 0.75, 1.0), (0.55, 0.45, 0.7), "#6a9a44"),
                   B((0, 0.6, 1.25), (0.42, 0.06, 0.3), "#f4f4f0"), Cp((0, 0.4, -1.0), (0.25, 0.7, 0.25), "#5c8a3a", rot=(70, 0, 0))] \
                  + [Cp((dx, 0.25, dz), (0.16, 0.28, 0.16), "#4e7a30") for dx in (-0.3, 0.3) for dz in (-0.45, 0.45)] \
                  + EYES(0.98, 1.2, col="#ffe040", dx=0.16, size=0.12)
MODELS["173-J"] = [Cp((0, 0.95, 0), (0.55, 0.95, 0.45), "#b0aaa0"), Sp((0, 1.85, 0), (0.5, 0.5, 0.46), "#c0bab0"),
                   B((-0.15, 1.95, 0.22), (0.08, 0.12, 0.02), "#2a6ad0"), B((0.15, 1.95, 0.22), (0.08, 0.12, 0.02), "#2a6ad0"),
                   B((0, 1.82, 0.24), (0.06, 0.05, 0.02), "#e050a0"), B((-0.12, 1.75, 0.23), (0.14, 0.015, 0.01), "#202020", rot=(0, 0, 15)),
                   B((0.12, 1.75, 0.23), (0.14, 0.015, 0.01), "#202020", rot=(0, 0, -15)),
                   Cy((0, 2.18, 0), (0.85, 0.03, 0.85), "#d8a030"), Cy((0, 2.3, 0), (0.3, 0.16, 0.3), "#d8a030"),     # the sombrero
                   Cy((0.2, 0.05, 0.1), (0.04, 0.9, 0.04), "#7a4a2a", rot=(0, 0, 80))]                                # rebar
MODELS["049-J"] = humanoid("#e8e0c0", "#4a5a2e", 0.95, [B((0, 1.92, 0.3), (0.08, 0.08, 0.4), "#d8d0b0"),
                                                         Sp((0.25, 1.5, 0.15), (0.12, 0.14, 0.12), "#3a4a22"),
                                                         B((0.38, 1.05, 0.25), (0.12, 0.08, 0.26), "#6a3a1a")])   # a shoe
MODELS["NUMBERONEDOGGO-J"] = [Cp((0, 0.45, 0), (0.3, 0.55, 0.3), "#8a8e96", rot=(90, 0, 0)), Sp((0, 0.62, 0.42), (0.28, 0.27, 0.3), "#9aa0a8"),
                              B((0, 0.56, 0.6), (0.12, 0.1, 0.16), "#f0f0f0"), Sp((0, 0.58, 0.69), (0.05, 0.04, 0.04), "#101010"),
                              B((-0.09, 0.8, 0.4), (0.06, 0.12, 0.04), "#6a6e76", rot=(0, 0, 10)), B((0.09, 0.8, 0.4), (0.06, 0.12, 0.04), "#6a6e76", rot=(0, 0, -10)),
                              Sp((-0.07, 0.66, 0.56), (0.04, 0.04, 0.02), "#6a3a10", m=1), Sp((0.07, 0.66, 0.56), (0.04, 0.04, 0.02), "#40a0ff", m=1),
                              Cp((0, 0.62, -0.4), (0.07, 0.2, 0.07), "#9aa0a8", rot=(-40, 0, 0))] \
                             + [Cp((dx, 0.18, dz), (0.08, 0.2, 0.08), "#d8d8d8") for dx in (-0.1, 0.1) for dz in (-0.25, 0.25)]
MODELS["106-J"] = [B((0, 0.25, -0.1), (1.0, 0.5, 0.9), "#7a3a2a"), B((0, 0.75, -0.5), (1.0, 0.9, 0.2), "#7a3a2a"),
                   B((-0.55, 0.45, -0.1), (0.15, 0.5, 0.9), "#6a3020"), B((0.55, 0.45, -0.1), (0.15, 0.5, 0.9), "#6a3020"),
                   Cp((0, 0.9, -0.15), (0.38, 0.4, 0.28), "#8a4a1c"), Sp((0, 1.4, -0.12), (0.26, 0.3, 0.26), "#9a5424"),
                   Cp((-0.15, 0.55, 0.25), (0.13, 0.35, 0.13), "#8a4a1c", rot=(90, 0, 0)), Cp((0.15, 0.55, 0.25), (0.13, 0.35, 0.13), "#8a4a1c", rot=(90, 0, 0)),
                   B((0, 0.45, 1.6), (0.9, 0.9, 0.6), "#2a2a2c"), B((0, 1.2, 1.4), (1.2, 0.7, 0.08), "#101418"),          # TV
                   B((0, 1.2, 1.35), (1.1, 0.6, 0.01), "#3a6ab0", m=1)]
MODELS["1960-J"] = [Sp((0, 1.7, 0), (1.0, 1.0, 1.0), "#e4e2dc", tag="orb")]      # it floats, circling (SCPObject.ORBIT)
MODELS["018-J"] = pedestal() + [B((0, 1.3, -0.45), (0.9, 2.6, 0.06), "#5a5d63"), Cy((0, 2.2, -0.38), (0.06, 0.06, 0.06), "#9a9da3")]   # coat hook; the coat itself is the pickup
MODELS["014-J"] = pedestal() + [B((0, 0.95, 0), (0.5, 0.02, 0.35), "#2a2a2e"), B((0, 1.05, 0), (0.5, 0.18, 0.35), "#a8c8e0", m=1),
                                B((0, 0.975, -0.05), (0.03, 0.01, 0.2), "#c8c8cc"), B((0, 0.975, 0.08), (0.06, 0.01, 0.06), "#c8c8cc"),
                                B((0.04, 0.975, 0.13), (0.008, 0.01, 0.05), "#c8c8cc", rot=(0, 25, 0))]
MODELS["123-J"] = [B((0, 0.85, -0.1), (0.75, 1.7, 0.6), "#e8e8ea"), B((0, 1.25, 0.2), (0.7, 0.02, 0.02), "#b0b0b4"),
                   B((0, 1.0, 0.205), (0.6, 0.35, 0.01), "#9aa0a8"), Cy((0, 1.0, 0.22), (0.16, 0.05, 0.16), "#f0d040")]   # the staff fridge, with the tub
MODELS["007-J"] = [Cy((0, 0.1, 0), (0.16, 0.1, 0.16), "#c8a060"), Sp((0, 0.2, 0), (0.22, 0.14, 0.22), "#b07840"),
                   Sp((0.05, 0.25, 0.06), (0.03, 0.03, 0.03), "#3a3a90"), Sp((-0.06, 0.24, -0.03), (0.03, 0.03, 0.03), "#3a3a90"),
                   Sp((0.0, 0.27, -0.06), (0.03, 0.03, 0.03), "#3a3a90")]
MODELS["543-J"] = pedestal() + [Cy((0, 1.1, 0), (0.22, 0.2, 0.22), "#a8d0b8", m=1), Cy((0, 1.36, 0), (0.08, 0.06, 0.08), "#a8d0b8", m=1),
                                Cy((0, 1.44, 0), (0.07, 0.04, 0.07), "#9a6a3a")] \
                               + [Sp((dx, 0.97, dz), (0.04, 0.03, 0.05), c) for dx, dz, c in
                                  ((-0.05, 0.02, "#2a2a6a"), (0.04, -0.03, "#6a2a2a"), (0.0, 0.05, "#2a2a6a"), (0.06, 0.04, "#6a2a2a"))]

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
MODELS["1120"] = humanoid("#5a5650", "#4e4a45", 0.83)      # stand-in; Models/SCP-1120.obj (the Fir Warning skeleton) replaces it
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
TOY_EFFECT = {}      # SCPObject.TOY: what pressing a toy does to you
OM = dict(dispenser=1, compel=2, heal=3, tracker=4, ai=5, tv=6, pod=7, forget=8, feed=9, display=10, read=11, chair=12,
          reset=13, rewrite=14, calm=15, cookout=16, orbit=17, fork=18, bottle=19, gravity=20, toy=21)


def stock(item, label="", effect="", shape="", color="", tag="", level=0, type_="item"):
    """An item in a machine's stash (built under the floor, handed out by the machine)."""
    return dict(type=type_, item=item, text=label, effect=effect, shape=shape, color=color, scp=tag, level=level,
                x=0.0, y=0.0, z=0.0, rot=0, w=0.0, h=0.0, d=0.0, buttons=[])


def cups(tag, n, effect, label, color):
    return [stock("food", label, effect, "cup", color, tag) for _ in range(n)]


# Canon behaviours, from each SCP's wiki article (scp-wiki.wikidot.com, CC BY-SA 3.0)
CANON_DEFAULTS = dict(retaliates=False, killReset=False, freeRoam=False, lightFlee=False, auraGrows=False,
                      invisible=False, stare=False, warns=False, touchHeals=False, petrifies=False,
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
    # its touch paralyses you and turns you to stone over ~3 minutes; then it lies down and goes dormant.
    # The rock shrugs off stun guns; it can be herded back into its cell (Procedure 1120-Epsilon)
    "1120": dict(petrifies=True),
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
    # Indigo the husky wanders the site looking for pats
    "NUMBERONEDOGGO-J": dict(freeRoam=True, touchHeals=True),
    # it stands on you if you blink
    "173-J": dict(touchDamage=35),
    # the muffin turns up right behind people while nobody is watching
    "007-J": dict(_behind=True),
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
        stock("candy"), stock("decoy")]),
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
    "123": dict(omode="gravity", hazard=(0, 1.13, 0), hrange=3.0),
    # the joke wing
    "106-J": dict(omode="cookout", hrange=2.6),
    "1960-J": dict(omode="orbit"),
    "014-J": dict(omode="fork"),
    "543-J": dict(omode="bottle"),
    "018-J": dict(omode="display", press="Look at the coat", pickup=stock("coat")),
    "123-J": dict(omode="dispenser", tray=(0, 1.05, 0.3), press="Spread some on a cracker", pool=[
        stock("food", "a cracker with SCP-123-J on it", "butter", "toast", "#e8d08a") for _ in range(3)]),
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
PICKUP_Y = {"018-J": 1.02, "005": 1.02, "978": 1.02, "662": 0.92, "714": 1.02, "268": 1.02, "018": 1.02, "1499": 1.02, "148": 1.02, "513": 1.02}

# ---- the Dr. Wondertainment Wing, from tools/wondertainment.jsonl (each article read and paraphrased)
import ast as _ast
_PARTS = dict(B=B, Sp=Sp, Cp=Cp, Cy=Cy)


def _lit_part(src):
    """One model part from the data file, e.g. 'B((0, 0.45, 0), (0.6, 0.9, 0.6), "#5a5d63", rot=(0, 30, 0))'.
    Parsed, never executed: only B/Sp/Cp/Cy calls with literal arguments are accepted."""
    node = _ast.parse(src.strip(), mode="eval").body
    if not isinstance(node, _ast.Call) or not isinstance(node.func, _ast.Name) or node.func.id not in _PARTS:
        raise ValueError(src)
    args = [_ast.literal_eval(a) for a in node.args]
    kw = {k.arg: _ast.literal_eval(k.value) for k in node.keywords if k.arg in ("rot", "m")}
    return _PARTS[node.func.id](*args, **kw)


def _food(p):
    if p.get("shape") == "candy":
        return stock("candy")
    if p.get("effect"):
        return stock("food", p.get("label", "something"), p["effect"], p.get("shape", "can"), p.get("color", "#c0a060"))
    return stock("junk", p.get("label", "a toy"), shape=p.get("shape", "jar"), color=p.get("color", "#e05050"))


for d in WOND:
    sid = d["id"]
    death = d.get("death", "")
    lines = [l for l in d.get("lines", []) if l][:5] or [d.get("desc", "")]
    if d.get("kind") == "gen":
        beh = dict(kind=KGEN, ai=d.get("ai", "hunt") if d.get("ai") in AI else "hunt",
                   recon=d.get("recon", "subdue") if d.get("recon") in RECON and d.get("recon") != "none" else "subdue",
                   press=d.get("press") or "Escort (while subdued)", lethal=bool(d.get("lethal")), hp=max(1, min(15, int(d.get("hp", 4) or 4))),
                   chase=max(1.0, min(5.0, float(d.get("chase", 2.5) or 2.5))), wander=1.2, sense=14, voice="sting",
                   touch=d.get("touch", ""), death=death, follow=d.get("follow", ""), lines=lines)
        canon = {}
        if int(d.get("touchDamage", 0) or 0) > 0 and not beh["lethal"]:
            canon["touchDamage"] = max(5, min(50, int(d["touchDamage"])))
        if d.get("touchHeals"):
            canon["touchHeals"] = True
        if canon:
            CANON[sid] = canon
    else:
        beh = dict(kind=KOBJ, press=d.get("press") or "Inspect", lines=lines, death=death)
        om = d.get("omode", "toy")
        if om == "pod":
            om = "compel"
        if om == "dispenser" and d.get("pool"):
            OBJ_FUNC[sid] = dict(omode="dispenser", tray=(0, 0.95, 0.15), press=beh["press"], pool=[_food(p) for p in d["pool"][:3]])
        elif om == "display" and d.get("pickup"):
            OBJ_FUNC[sid] = dict(omode="display", press=beh["press"], pickup=_food(d["pickup"]))
            PICKUP_Y[sid] = 1.02
        elif om == "compel":
            OBJ_FUNC[sid] = dict(omode="compel", hazard=(0, 0, 0), hrange=2.0)
        elif om in ("feed", "heal"):
            OBJ_FUNC[sid] = dict(omode=om)
        else:
            OBJ_FUNC[sid] = dict(omode="toy")
            TOY_EFFECT[sid] = d.get("effect", "") or ""
    NEW_SCPS.append((sid, d.get("cls", "Safe"), d.get("title", ""), beh, d.get("desc", ""), d.get("proc", "")))
    try:
        parts = [_lit_part(m) for m in d.get("model", [])]
    except (ValueError, SyntaxError) as ex:
        print(f"  SCP-{sid}: bad model part ({ex}); using a pedestal")
        parts = []
    if OBJ_FUNC.get(sid, {}).get("omode") == "display":
        parts = pedestal()                    # the toy itself is the pickup on top
    MODELS[sid] = parts or (pedestal() + [Sp((0, 1.1, 0), (0.35, 0.35, 0.35), "#e05080")])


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


# ------------------------------------------------------------------ the wing SCPs: one chamber each (cell, observation room, doors, window)
FACE_YAW = {"S": 180, "N": 0, "E": 90, "W": -90}      # an SCP faces its cell door
SIDE = {S: "S", N: "N", E: "E", W: "W"}
WING_LEVEL = {("LCZ", "Safe"): 1, ("LCZ", "Joke"): 1, ("LCZ", "Euclid"): 2, ("LCZ", "Keter"): 3,
              ("HCZ", "Safe"): 3, ("HCZ", "Euclid"): 3, ("HCZ", "Keter"): 4,
              ("SHCZ", "Keter"): 4, ("UHCZ", "Apollyon"): 5, ("UHCZ", "Thaumiel"): 5}

new_info = {n[0]: n for n in NEW_SCPS}
_placed = [w[0] for w in wing_cells]
if sorted(_placed) != sorted(new_info) or len(set(_placed)) != len(_placed):
    raise SystemExit(f"LAYOUT ERROR: wing cells {sorted(set(_placed) ^ set(new_info))} placed wrong (duplicates: "
                     f"{sorted({s for s in _placed if _placed.count(s) > 1})})")
OBS_DEPTH = 2.6      # each wing cell gets an observation room on its corridor side
PREP_ZONES = ("HCZ", "SHCZ", "UHCZ")
PREP_ROOMS = []      # (scp id, prep room id) for the wing cells in PREP_ZONES
for sid, cid, side_, x0, z0, x1, z1, zone, y_abs, door_at in wing_cells:
    side = SIDE[side_]
    _, cls, title, beh, desc, proc = new_info[sid]
    cwall = {"S": z0, "N": z1, "E": x1, "W": x0}[side]             # the corridor wall
    cr = R(cid)
    if side == "S":
        obs = (x0, z0, x1, z0 + OBS_DEPTH); z0 += OBS_DEPTH
    elif side == "N":
        obs = (x0, z1 - OBS_DEPTH, x1, z1); z1 -= OBS_DEPTH
    elif side == "E":
        obs = (x1 - OBS_DEPTH, z0, x1, z1); x1 -= OBS_DEPTH
    else:
        obs = (x0, z0, x0 + OBS_DEPTH, z1); x0 += OBS_DEPTH
    cr.update(x0=round(x0, 3), z0=round(z0, 3), x1=round(x1, 3), z1=round(z1, 3))
    # HCZ and deeper: the corridor-side strip is split into a prep zone (the way in, with the cell door and the
    # gear lockers) and the observation room (the window), with a door between them
    prep_w = 0.0
    if zone in PREP_ZONES and door_at is None:
        prep_w = 3.6 if ((x1 - x0) if side in "NS" else (z1 - z0)) < 8.5 else 4.2
        if side in "NS":
            prep, obs = (obs[0], obs[1], obs[0] + prep_w, obs[3]), (obs[0] + prep_w, obs[1], obs[2], obs[3])
        else:
            prep, obs = (obs[0], obs[1], obs[2], obs[1] + prep_w), (obs[0], obs[1] + prep_w, obs[2], obs[3])
        room(cid + "_prep", f"SCP-{sid} Prep. Zone", zone, *prep, h=cr["h"], y=y_abs - FLOOR_Y[zone])
        PREP_ROOMS.append((sid, cid + "_prep"))
    room(cid + "_obs", f"SCP-{sid} Observation", zone, *obs, h=cr["h"], y=y_abs - FLOOR_Y[zone])
    proc = CANON_PROC.get(sid, OBJ_PROC.get(sid, proc))
    cr["name"] = f"SCP-{sid} Containment Cell"
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    s = dict(id=sid, kind=beh["kind"], cls=cls, title=title, room=cid, x=cx, z=cz, yaw=FACE_YAW[side],
             breach=beh["kind"] == KGEN, desc=desc, proc=proc, url=WIKI + "scp-" + sid.lower(),
             model=MODELS[sid], press=beh.get("press", ""), lines=beh.get("lines", []), mode=beh.get("mode", 0),
             ai=AI.get(beh.get("ai", "hunt")), recon=RECON.get(beh.get("recon", "subdue")),
             lethal=beh.get("lethal", False), infects=beh.get("infects", False), behind=beh.get("behind", False), regen=beh.get("regen", False), hp=beh.get("hp", 1),
             chase=beh.get("chase", 3.0), wander=beh.get("wander", 1.4), sense=beh.get("sense", 15.0),
             touchRange=beh.get("touch_range", 1.3), sight=True, weapon=beh.get("weapon", "stungun"),
             touchText=beh.get("touch", ""), death=beh.get("death", ""), followText=beh.get("follow", ""),
             voice=beh.get("voice", "sting"), wing=side, fx=beh.get("fx", ""), video="")
    s["toyEffect"] = TOY_EFFECT.get(sid, "")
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
    if s["breach"] and abs(y_abs - FLOOR_Y[zone]) > 0.1:
        raise SystemExit(f"LAYOUT ERROR: SCP-{sid} can breach, so its cell must be on its zone's main floor")
    scps.append(s)
    # the chamber: cell door, window and (props, below) the status screen and sign on the corridor wall
    length = (x1 - x0) if side in "NS" else (z1 - z0)
    wall = {"S": z0, "N": z1, "E": x1, "W": x0}[side]                # between the observation room and the cell
    start = x0 if side in "NS" else z0
    lvl = 4 if sid == "005" else WING_LEVEL.get((zone, "Joke" if sid.endswith("-J") else cls),
                                                {"Safe": 1, "Euclid": 2, "Keter": 3}.get(cls, 2))       # the key that opens everything is kept safe
    door_u = (start + 1.9 if prep_w else start + 1.5) if door_at is None else door_at
    win_u = start + length - 1.8 if length < 9.5 else start + length - 2.2
    win_w = 2.4 if length < 9.5 else 3.0
    obs_lvl = max(1, lvl - 1)
    way_in = f"SCP-{sid} Prep. Zone" if prep_w else f"SCP-{sid} Observation"
    band = (wall + cwall) / 2
    if side in "NS":
        opening(door_u, cwall, "door", level=obs_lvl, name=way_in, ya=y_abs)
        opening(door_u, wall, "cell", width=2.0, level=lvl, scp=sid, ya=y_abs)
        opening(win_u, wall, "window", width=win_w, ya=y_abs)
        if prep_w:
            opening(start + prep_w, band, "door", width=1.2, level=obs_lvl, name=f"SCP-{sid} Observation", ya=y_abs)
    else:
        opening(cwall, door_u, "door", level=obs_lvl, name=way_in, ya=y_abs)
        opening(wall, door_u, "cell", width=2.0, level=lvl, scp=sid, ya=y_abs)
        opening(wall, win_u, "window", width=win_w, ya=y_abs)
        if prep_w:
            opening(band, start + prep_w, "door", width=1.2, level=obs_lvl, name=f"SCP-{sid} Observation", ya=y_abs)
    plaque = start + prep_w + 1.0 if prep_w else start + 3.6
    if prep_w:
        # the prep zone's gear: two lockers on its end wall, and a cabinet by the corridor wall if there's room
        for e in (-0.45, 0.45):
            if side in "NS":
                prop("locker", start + 0.5, band + e, W, ya=y_abs)
            else:
                prop("locker", band + e, start + 0.5, S, ya=y_abs)
        if prep_w >= 4.0 and side != "N":          # (on a north-facing strip it would crowd the door to the observation room)
            cu, cside = start + 3.25, {"S": S, "N": N, "E": E, "W": W}[side]
            ci = cwall + (0.45 if side in "SW" else -0.45)
            prop("cabinet", *((cu, ci) if side in "NS" else (ci, cu)), cside, ya=y_abs)
    s["doorU"], s["plaqueU"], s["wall"], s["cwall"] = door_u, (plaque if door_at is None else door_u - 2.1), wall, cwall
    s["_y"] = y_abs
    h_ = OBS_DEPTH / 2
    out = {"S": (door_u, wall - h_), "N": (door_u, wall + h_), "E": (wall + h_, door_u), "W": (wall - h_, door_u)}[side]
    s["outside"] = [out[0], out[1], {"S": 180, "N": 0, "E": 90, "W": -90}[side]]

BREACHABLE = [s["id"] for s in scps if s["breach"]]


def at(rid, fx, fz):
    """A point a fraction of the way across a room (0, 0 = its south-west corner)."""
    r = R(rid)
    return r["x0"] + fx * (r["x1"] - r["x0"]), r["z0"] + fz * (r["z1"] - r["z0"])


def P(type_, rid, fx, fz, rot=N, **kw):
    """A prop at a fraction of the way across a room, standing on that room's floor (y is relative to it)."""
    x, z = at(rid, fx, fz)
    kw["ya"] = R(rid)["y"] + kw.pop("y", 0.0)
    return prop(type_, x, z, rot, **kw)


# ------------------------------------------------------------------ props: Personnel Intake (where everyone joins)

prop("spawn", 370, -5.5, N)
ROLES = [  # id, title, sign text, event, the room they spawn in
    ("classd", "CLASS-D", "Orange jumpsuit. Spawn in a locked cell in the Class-D Containment Zone. No clearance.", "RoleClassD", None),
    ("scientist", "RESEARCHER", "Research Department. Study the SCPs, run tests with Class-D. Clearance 2.", "RoleScientist", "res_spawn"),
    ("security", "SECURITY OFFICER", "Security Department, by the Armory. Keep order, guard the checkpoints. Clearance 3.", "RoleSecurity", "security"),
    ("mtf", "MTF OPERATIVE", "Mobile Task Force Rally Room. Recontain breached SCPs. Clearance 4.", "RoleMTF", "mtf"),
    ("medical", "MEDICAL STAFF", "Medical Department. Heal the wounded; the dead wake up in the infirmary. Clearance 1.", "RoleMedical", None),
    ("engineer", "CONTAINMENT ENGINEER", "Containment Engineering. Keep the cells and doors working. Clearance 3.", "RoleEngineer", "engineering"),
    ("director", "SITE DIRECTOR", "Admin Zone. Breach controls, lockdown, friendly fire. ALL ACCESS.", "RoleDirector", "admin_spawn"),
    ("scp", "SCP", "Play an anomaly with a random SCP's power (F / double-tap trigger). Hostile SCPs leave you alone. ALL ACCESS.", "RoleScp", "scp_holding"),
]
for k, (rid, title, text, evt, where) in enumerate(ROLES):
    x = 370 + 2.2 * (k - (len(ROLES) - 1) / 2)
    prop("console", x, 7.2, N, w=2.0, text=title, buttons=[btn("Choose " + (title if title == "SCP" else title.title()), "player", evt)])
    prop("sign", x, 7.75, N, w=2.1, h=0.9, y=2.75, text=f"<b>{title}</b>\n<size=70%>{text}</size>")
    if where:
        P("role_spawn", where, 0.5, 0.45, N, item=rid)
prop("sign", 370, 7.75, N, w=12, h=0.55, y=3.7, text="<b>PERSONNEL INTAKE</b>  -  choose your role. You'll respawn at your post.")
# inside Anomalous Personnel Holding
P("bed", "scp_holding", 0.2, 0.3, E)
P("console", "scp_holding", 0.8, 0.2, S, text="HOLDING", buttons=[btn("Get a different power", "player", "RerollAbility"), btn("Change role (back to intake)", "player", "ChangeRole")])
wall_prop("sign", "scp_holding", S, w=4.0, h=0.5, y=2.9, text="<b>ANOMALOUS PERSONNEL HOLDING</b>\n<size=70%>Hostile SCPs ignore you. Your power: F, or double-tap the trigger in VR.</size>")
prop("sign", 370, -7.75, S, w=8, h=0.6, y=2.6, text="<b>SITE PHOENIX</b>  <size=70%>Secure. Contain. Protect.</size>")
prop("plant", 361, -7, N)
prop("plant", 379, -7, N)

# ------------------------------------------------------------------ props: Entrance Zone
BASE = FLOOR_Y["EZ"]
# Reception (the octagon): personnel console, status board, facility map, credits
prop("console", 0, 2.5, N, text="PERSONNEL ASSIGNMENT", buttons=[
    btn("Change role (back to intake)", "player", "ChangeRole"),
    btn("Mute siren (just me)", "player", "ToggleSiren"),
    btn("Hide messages (just me)", "player", "ToggleHud"),
    btn("Skip my task", "duty", "Skip"),
])
wall_prop("credits", "ez_reception", W, u=-1.6, w=5.6, h=3.4, y=2.1)
wall_prop("status", "ez_reception", W, u=3.6, w=2.6, h=1.8, y=2.4)
wall_prop("map", "ez_reception", N, u=1.7, w=4.2, h=3.2, y=2.6)
wall_prop("sign", "ez_reception", N, u=0.0, w=8.0, h=0.9, y=5.0, text="<b>SECURE. CONTAIN. PROTECT.</b>")
prop("desk", -3.0, -3.0, S, w=3.0, d=0.8, text="Reception")
prop("chair", -3.0, -2.0, S)
prop("bench", 4.0, -4.5, N, w=2.6)
for x, z in ((-5.6, 5.4), (5.4, 5.4), (-5.6, -5.4), (5.4, -5.4)):
    prop("plant", x, z, N)
prop("paint", 0, 8.79, N, w=8.0, h=0.9, ya=4.0, text="ENTRANCE ZONE  -  RECEPTION")


def desks(rid, n=2, items=(), cabinets=3):
    """Desks in a row across the room facing north, filing cabinets on the east wall, gear on a table at the back."""
    r = R(rid)
    w_ = r["x1"] - r["x0"]
    for k in range(n):
        fx = (k + 1) / (n + 1)
        P("desk", rid, fx, 0.62, N, w=min(1.6, w_ / (n + 1) - 0.3), d=0.8)
        P("chair", rid, fx, 0.5, N)
    for k, it in enumerate(items):
        x, _ = at(rid, 0.5, 0)
        prop("item", x + 0.7 * (k - (len(items) - 1) / 2), r["z0"] + 1.2, S, item=it, ya=r["y"] + 0.79)
        if k == 0:
            prop("table", x, r["z0"] + 1.2, S, w=max(1.6, 0.7 * len(items) + 0.6), d=0.8, ya=r["y"])
    for k in range(cabinets):
        prop("cabinet", r["x1"] - 0.5, r["z1"] - 1.0 - 1.0 * k, E, ya=r["y"])


desks("research", 3)
desks("ez_conf", 0, cabinets=2)
P("table", "ez_conf", 0.5, 0.5, N, w=2.4, d=5.0)
for fz in (0.3, 0.5, 0.7):
    P("chair", "ez_conf", 0.33, fz, E)
    P("chair", "ez_conf", 0.67, fz, W)
for fz in (0.25, 0.55):
    P("table", "ez_synth", 0.45, fz, N, w=3.0, d=1.2)
P("shelf", "ez_synth", 0.5, 0.95, N)
P("cabinet", "ez_synth", 0.9, 0.85, E)
P("desk", "ez_synth", 0.5, 0.8, N, w=1.6, d=0.7, text="Analysis")
desks("res_meeting", 0, cabinets=1)
P("table", "res_meeting", 0.5, 0.5, N, w=2.0, d=4.0)
for k in (1, 2):
    P("table", f"res_int{k}", 0.5, 0.5, N, w=1.2, d=0.8)
    P("chair", f"res_int{k}", 0.3, 0.5, E)
    P("chair", f"res_int{k}", 0.7, 0.5, W)
desks("security", 2)
wall_prop("status", "security", N, w=3.2, h=2.0, y=1.9)
for k in (1, 2):
    P("table", f"sec_int{k}", 0.5, 0.45, N, w=1.2, d=0.8)
    P("chair", f"sec_int{k}", 0.5, 0.25, N)
    P("chair", f"sec_int{k}", 0.5, 0.65, S)
P("bench", "sec_lview", 0.5, 0.75, S, w=3.0)
desks("mtf", 2, items=("stungun", "stungun", "decoy"))
wall_prop("status", "mtf", N, w=4.0, h=2.2, y=1.9)
desks("engineering", 2, items=("bag",))
# armory: stun guns, firearms, ammo, lockers
P("table", "armory", 0.5, 0.2, S, w=3.6, d=0.8)
for k in range(4):
    x, z = at("armory", 0.5, 0.2)
    prop("item", x - 1.05 + 0.7 * k, z, S, item="stungun", ya=0.79)
P("table", "armory", 0.5, 0.78, N, w=2.4, d=0.8)
for k, g in enumerate(("pistol", "pistol", "smg", "shotgun")):
    x, z = at("armory", 0.5, 0.78)
    prop("gun", x - 0.85 + 0.55 * k, z, N, item=g, ya=0.79)
P("ammo", "armory", 0.9, 0.5, E)
P("locker", "armory", 0.08, 0.5, W)
# Admin Zone: Site Director's consoles, archives, auditorium
P("console", "admin", 0.892, 0.19, E, text="SITE DIRECTOR CONTROL", buttons=[
    btn("Breach: random SCP", "facility", "BreachRandom"),
    btn("Random breaches on/off", "facility", "ToggleRandom"),
    btn("Facility lockdown on/off", "facility", "ToggleLockdown"),
    btn("Emergency recontain all", "facility", "RecontainAll"),
    btn("Reset items", "facility", "ResetItems"),
    btn("Friendly fire on/off", "facility", "ToggleFriendlyFire"),
    btn("Power failure (random)", "facility", "PowerFailure"),
    btn("Jam a random lift", "facility", "JamRandomLift"),
    btn("Restore power + lifts", "facility", "RestoreAll"),
    btn("Random breakdowns on/off", "facility", "ToggleRandomFaults"),
])
P("console", "admin", 0.5, 0.85, N, w=4.3, text="BREACH TESTING", buttons=[
    btn(f"Breach SCP-{s}", f"scp:{s}", "AdminBreach") for s in BREACHABLE])
wall_prop("status", "admin", S, w=4.0, h=2.4, y=1.8)
wall_prop("sign", "admin_spawn", N, w=4.0, h=0.6, y=2.6, text="Office of the Site Director")
for fx in (0.15, 0.85):
    for fz in (0.3, 0.7):
        P("shelf", "archives", fx, fz, E if fx > 0.5 else W)
P("table", "archives", 0.5, 0.5, N, w=3.0, d=1.4)
desks("admin_spawn", 2, cabinets=1)
for k in range(4):
    P("bench", "ethics", 0.5, 0.18 + 0.15 * k, N, w=6.0)
P("desk", "ethics", 0.5, 0.86, S, w=2.0, d=0.8, text="Ethics Committee")
P("plant", "admin_entr", 0.15, 0.8, N)
P("plant", "admin_entr", 0.85, 0.8, N)
# medical: beds, medkits, the respawn point
P("respawn", "med_inf1", 0.5, 0.4, N)
for k in range(4):
    P("bed", f"med_inf{k + 1}", 0.3, 0.75, N)
P("table", "med_wait", 0.5, 0.75, N, w=2.4, d=0.8)
for k in range(3):
    x, z = at("med_wait", 0.5, 0.75)
    prop("item", x - 0.6 + 0.6 * k, z, N, item="medkit", ya=R("med_wait")["y"] + 0.79)
P("bench", "med_wait", 0.15, 0.3, N, w=3.0)
P("bench", "med_wait", 0.85, 0.3, N, w=3.0)
P("bed", "med_xray", 0.5, 0.5, N)
P("server", "med_xray", 0.15, 0.8, E)
desks("medical", 1, cabinets=2)
desks("med_spawn", 1, cabinets=1)
P("couch", "med_common", 0.5, 0.85, S, w=3.0)
P("table", "med_common", 0.5, 0.6, N, w=1.6, d=0.8)
P("couch", "med_psych", 0.5, 0.8, S, w=2.0)
P("chair", "med_psych", 0.5, 0.35, N)
P("bed", "med_pad1", 0.5, 0.5, N)
P("bed", "med_pad2", 0.5, 0.5, N)
wall_prop("sign", "med_wait", N, u=at("med_wait", 0.5, 0)[0], w=4.0, h=0.6, y=2.9, text="Infirmary (respawn point)")
# cafeteria, kitchen, weight rooms, locker room, common areas
prop("tree", *at("ez_cafe", 0.5, 0.55), N, h=3.3)
for fx, fz in ((0.2, 0.25), (0.8, 0.25), (0.2, 0.8), (0.8, 0.8)):
    P("table", "ez_cafe", fx, fz, N, w=1.6, d=1.0)
    x, z = at("ez_cafe", fx, fz)
    prop("chair", x - 0.6, z - 0.8, N)
    prop("chair", x + 0.6, z + 0.8, S)
P("counter", "ez_kitchen", 0.5, 0.75, S, w=10.0)
P("counter", "ez_kitchen", 0.5, 0.2, N, w=6.0)
for fx in (0.25, 0.5, 0.75):
    P("mat", "ez_gym", fx, 0.5, N, w=2.0, d=4.0)
for fx in (0.3, 0.7):
    P("mat", "evac_weights", fx, 0.5, N, w=2.0, d=4.0)
P("couch", "ez_common_ne", 0.5, 0.8, S, w=2.4)
P("plant", "ez_common_ne", 0.2, 0.2, N)
P("couch", "evac_common", 0.3, 0.8, S, w=3.0)
P("table", "evac_common", 0.6, 0.5, N, w=2.4, d=1.0)
for k in range(3):
    P("bed", f"evac_sq{k + 1}", 0.15, 0.5, E)
    P("locker", f"evac_sq{k + 1}", 0.9, 0.5, E)
for fx in (0.3, 0.7):
    P("table", "evac_cafe", fx, 0.5, N, w=1.6, d=3.0)
P("counter", "evac_cafe", 0.5, 0.88, S, w=6.0)
for k in range(4):
    P("bed", f"eng_sq{k + 1}", 0.3, 0.6, N)
P("couch", "eng_lcommon", 0.5, 0.2, N, w=3.0)
P("bench", "eng_view", 0.5, 0.5, N, w=4.0)
# the atrium: two big planter blocks (the grey islands on the plan), benches, plants
for px in (1300, 1390):
    prop("pillar", EZP.x(px), EZP.z(872), N, w=6.5, h=1.0)
    prop("tree", EZP.x(px), EZP.z(872), N, h=3.6, ya=1.0)
for fx in (0.15, 0.85):
    P("bench", "ez_plaza", fx, 0.5, N, w=3.0)
    P("plant", "ez_plaza", fx, 0.9, N)
wall_prop("sign", "ez_plaza", S, u=EZP.x(1400), w=6.0, h=0.7, y=3.5, text="<color=#ffd040><b>GATE A</b></color>  -  SURFACE ACCESS")
# generator, maintenance, Gate A
for fx in (0.3, 0.7):
    P("generator", "ez_gen", fx, 0.5, N)
P("crate", "ez_maint", 0.1, 0.5, N)
P("crate", "ez_maint", 0.9, 0.5, N)
wall_prop("gate", "gate_a", S, w=8.0, h=4.5, text="<b>GATE A</b>  - SURFACE ACCESS")
for fx in (0.3, 0.7):
    P("barrier", "gate_a", fx, 0.35, N, w=1.6)
P("desk", "gate_a", 0.5, 0.8, S, w=3.0, d=0.8, text="Gate A Security")
P("stairs", "gate_a", 0.82, 0.08, E, w=2.6, d=4.0, h=2.4)
P("platform", "gate_a", 0.93, 0.08, N, w=2.6, d=2.6, y=2.4)
P("railing", "gate_a", 0.86, 0.17, N, w=6.0, y=2.4)
# the main elevator hall: barriers and a lift sign
P("barrier", "ez_ml", 0.2, 0.2, E, w=1.6)
P("barrier", "ez_ml", 0.2, 0.8, E, w=1.6)
P("bench", "ez_ml", 0.75, 0.15, N, w=3.0)
wall_prop("sign", "ez_ml", E, u=R("ez_ml")["z0"] + 9.0, w=4.0, h=0.5, y=3.4, text="<b>MAIN ELEVATOR</b>  -  Light Containment  <<<")
prop("sign", -53.28, 22.5, W, w=3.6, h=0.5, ya=3.3, text="<b>CLASS-D BLOCK</b>  >>>")

# ------------------------------------------------------------------ props: Class-D Containment Zone
BASE = FLOOR_Y["PRISON"]
mrc = R("cdz_mrc")
CW = 2.6                    # catwalk width
# catwalks along both long walls and the west wall, at the upper tier's floor
xa, xb = mrc["x0"] + CW, mrc["x1"]
prop("platform", (xa + xb) / 2, mrc["z1"] - CW / 2, N, w=xb - xa, d=CW, ya=UP)
prop("platform", (xa + xb) / 2, mrc["z0"] + CW / 2, N, w=xb - xa, d=CW, ya=UP)
prop("platform", mrc["x0"] + CW / 2, (mrc["z0"] + mrc["z1"]) / 2, N, w=CW, d=mrc["z1"] - mrc["z0"], ya=UP)
# the stairs up to the north catwalk, beside the west one
STX = mrc["x0"] + CW + 1.4
run = UP * STAIR_RUN
prop("stairs", STX, mrc["z1"] - CW - run, N, w=2.4, d=run, h=UP, ya=0.0)
prop("railing", STX + 1.25, mrc["z1"] - CW - run / 2, W, w=run, h=UP, ya=0.0)
prop("railing", (STX + 1.3 + xb) / 2, mrc["z1"] - CW, N, w=xb - STX - 1.3, ya=UP)
prop("railing", (xa + xb) / 2, mrc["z0"] + CW, N, w=xb - xa, ya=UP)
prop("railing", xa, (mrc["z0"] + mrc["z1"]) / 2, E, w=mrc["z1"] - mrc["z0"] - 2 * CW, ya=UP)
prop("paint", mrc["x1"] - 0.21, (mrc["z0"] + mrc["z1"]) / 2, E, w=12.0, h=1.6, ya=6.6, text="MEDIUM RISK CONTAINMENT")
prop("paint", mrc["x0"] + 0.21, (mrc["z0"] + mrc["z1"]) / 2, W, w=12.0, h=1.4, ya=2.6, text="MEDIUM RISK CONTAINMENT")
# (the builder stencils the name along both long walls, above the upper tier, under the vault)
P("console", "cdz_tower", 0.62, 0.5, E, text="CELL BLOCK CONTROL", buttons=[
    btn("Open all cells", "prison", "OpenCells"),
    btn("Close all cells", "prison", "CloseCells"),
])
P("chair", "cdz_tower", 0.4, 0.5, E)
wall_prop("status", "cdz_tower", W, w=3.0, h=1.8, y=1.6)
# Class-D cells: a bed and a spawn point each
for cid in cells + ecells:
    r = R(cid)
    door = next(o for o in openings if o.get("_rooms", ("", ""))[1] == cid)
    north = abs(door["z"] - r["z0"]) < EPS          # the door is on the cell's south wall
    west = abs(door["x"] - r["x1"]) < EPS
    if abs(door["x"] - r["x0"]) < EPS or west:
        prop("bed", (r["x0"] + 1.0) if west else (r["x1"] - 1.0), r["z0"] + 1.2, N, ya=r["y"])
        if cid in cells:
            prop("classd_spawn", (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2, E if west else W, ya=r["y"])
        continue
    prop("bed", r["x0"] + 1.0, (r["z1"] - 0.7) if north else (r["z0"] + 0.7), N, ya=r["y"])
    if cid in cells:
        prop("classd_spawn", (r["x0"] + r["x1"]) / 2 + 0.6, (r["z0"] + r["z1"]) / 2, S if north else N, ya=r["y"])
# transfer area, checkpoint, armory
prop("paint", R("cdz_transfer")["x1"] - 0.21, R("cdz_link")["z0"] + 2.5, E, w=8.0, h=1.0, ya=3.6, text="CLASS-D CONTAINMENT ZONE")
wall_prop("status", "cdz_transfer", N, w=3.6, h=2.2, y=2.0)
for fz in (0.25, 0.75):
    P("barrier", "cdz_transfer", 0.5, fz, E, w=1.6)
P("stairs", "cdz_transfer", 0.82, 0.05, N, w=2.4, d=4.0, h=2.4)
P("platform", "cdz_transfer", 0.82, 0.92, N, w=2.4, d=2.4, y=2.4)
for fx, fz in ((0.35, 0.3), (0.35, 0.7), (0.65, 0.3), (0.65, 0.7), (0.5, 0.5)):
    P("barrier", "cdz_checkpoint", fx, fz, N if fz != 0.5 else E, w=2.4)
wall_prop("status", "cdz_checkpoint", N, w=4.0, h=2.4, y=2.2)
wall_prop("sign", "cdz_checkpoint", E, w=5.0, h=0.6, y=4.2, text="<b>CDC CHECKPOINT</b>")
for fz in (0.25, 0.75):
    P("table", "cdz_tr1", 0.5, fz, N, w=2.4, d=0.9)
    P("table", "cdz_tr2", 0.5, fz, N, w=2.4, d=0.9)
P("table", "cdz_armory", 0.5, 0.25, S, w=3.6, d=0.8)
for k in range(3):
    x, z = at("cdz_armory", 0.5, 0.25)
    prop("item", x - 1.0 + 1.0 * k, z, S, item="stungun", ya=0.79)
P("table", "cdz_armory", 0.5, 0.75, N, w=2.6, d=1.0)
for k, g in enumerate(("rifle", "pistol", "pistol")):
    x, z = at("cdz_armory", 0.5, 0.75)
    prop("gun", x - 0.8 + 0.8 * k, z, N, item=g, ya=0.79)
P("ammo", "cdz_armory", 0.92, 0.22, E)
for k in range(3):
    P("locker", "cdz_armory", 0.05, 0.25 + 0.25 * k, W)
# gym, assembly line, junction, cafeteria, black market, yard
for k in range(3):
    P("mat", "cdz_gym", 0.3 + 0.2 * k, 0.5, N, w=2.0, d=4.0)
P("bench", "cdz_gym", 0.5, 0.15, N, w=3.0)
for fz in (0.25, 0.5, 0.75):
    P("counter", "cdz_al", 0.5, fz, N, w=20.0)
    for fx in (0.3, 0.5, 0.7):
        P("crate", "cdz_al", fx, fz + 0.06, N)
P("generator", "cdz_al", 0.1, 0.1, N)
P("generator", "cdz_al", 0.9, 0.1, N)
P("desk", "cdz_al_ctrl", 0.3, 0.5, W, w=1.6, d=0.8, text="Line control")
P("pillar", "cdz_junction", 0.5, 0.5, N, w=3.0, h=6.0)
P("bench", "cdz_junction", 0.25, 0.5, E, w=3.0)
P("bench", "cdz_junction", 0.75, 0.5, W, w=3.0)
wall_prop("sign", "cdz_cafeteria", N, w=5.0, h=0.8, y=3.8, text="<b>CDC CAFETERIA</b>")
P("counter", "cdz_cafeteria", 0.95, 0.5, E, w=16.0)
for i in range(3):
    for k in range(3):
        P("table", "cdz_cafeteria", 0.2 + 0.25 * i, 0.2 + 0.28 * k, N, w=3.0, d=1.0)
prop("tree", *at("cdz_cafeteria", 0.62, 0.62), N, h=4.6)
wall_prop("sign", "cdz_blackmarket", W, w=3.0, h=0.45, y=2.6, text="Black Market")
P("counter", "cdz_blackmarket", 0.5, 0.75, N, w=6.0)
prop("item", *at("cdz_blackmarket", 0.4, 0.75), N, item="candy", ya=1.12)
prop("item", *at("cdz_blackmarket", 0.6, 0.75), N, item="decoy", ya=1.12)
P("crate", "cdz_blackmarket", 0.15, 0.9, N)
P("shelf", "cdz_blackmarket", 0.9, 0.9, N)
P("mat", "cdz_yard", 0.5, 0.5, N, w=6.0, d=6.0)
for fx, fz in ((0.41, 0.4), (0.59, 0.4), (0.41, 0.6), (0.59, 0.6)):
    P("pillar", "cdz_yard", fx, fz, N, w=0.25, h=1.6)
for fz, rot in ((0.4, N), (0.6, N)):
    P("railing", "cdz_yard", 0.5, fz, rot, w=6.0, h=0.0)
P("bench", "cdz_yard", 0.15, 0.5, E, w=3.0)
P("bench", "cdz_yard", 0.85, 0.5, W, w=3.0)
P("plant", "cdz_yard", 0.1, 0.1, N)
P("plant", "cdz_yard", 0.9, 0.9, N)
wall_prop("sign", "cdz_hr", N, w=4.0, h=0.5, y=3.2, text="<b>HIGH RISK ENTRANCE</b>  -  Level 3")
wall_prop("sign", "cdz_classe", N, w=5.0, h=0.5, y=3.0, text="<b>HIGH RISK CONTAINMENT</b>")
wall_prop("sign", "cdz_lr", W, w=4.0, h=0.5, y=3.0, text="<b>LOW RISK CONTAINMENT</b>")
P("bench", "cdz_lr", 0.4, 0.5, N, w=3.0)

# ------------------------------------------------------------------ props: Light Containment
BASE = FLOOR_Y["LCZ"]
P("barrier", "lcz_ml", 0.75, 0.25, E, w=1.6)
P("barrier", "lcz_ml", 0.75, 0.75, E, w=1.6)
wall_prop("sign", "lcz_ml", E, u=22.5, w=4.6, h=0.5, y=3.4, text="<b>LIGHT CONTAINMENT ZONE</b>")
wall_prop("sign", "lcz_joke", W, w=3.4, h=0.5, y=2.9, text="<b>JOKE CONTAINMENT WING</b>")
# safety tethers inside the cells of the SCPs that pull you in: clip in and the pull can't drag you
for _cid in ("cell_123", "cell_1960-J"):
    wall_prop("tether", _cid, W, u=R(_cid)["z0"] + 1.6, w=0.45, h=0.6, y=1.3)
wall_prop("sign", "lcz_wing", S, w=3.4, h=0.45, y=3.2, text="LCZ CONTAINMENT WING")
prop("sign", -51.0, 0.25, S, w=3.6, h=0.45, ya=FLOOR_Y["LCZ"] + 3.3, text="<b>LCZ CONTAINMENT WING</b>  <size=70%>Safe / Euclid</size>")
for fx in (0.2, 0.8):
    P("crate", "lcz_storage", fx, 0.3, N)
P("keypad", "lcz_storage", 0.9, 0.6, W)
P("table", "lcz_armory", 0.5, 0.25, S, w=2.4, d=0.8)
for k, it in enumerate(("stungun", "stungun", "medkit")):
    x, z = at("lcz_armory", 0.5, 0.25)
    prop("item", x - 0.7 + 0.7 * k, z, S, item=it, ya=R("lcz_armory")["y"] + 0.79)
P("pillar", "lcz_hub", 0.5, 0.5, N, w=6.0, h=6.0)
for fx in (0.3, 0.7):
    P("generator", "lcz_gen", fx, 0.5, N)
wall_prop("gate", "gate_b", N, w=7.0, h=4.5, text="<b>GATE B</b>  - SURFACE ACCESS")
for fx in (0.3, 0.7):
    P("barrier", "gate_b", fx, 0.6, N, w=1.6)
P("crate", "lcz_maint", 0.2, 0.2, N)
P("generator", "lcz_maint", 0.7, 0.6, N)
for cid in ("lcz_cdca1", "lcz_cdca2"):
    r = R(cid)
    P("stairs", cid, 0.12, 0.08, N, w=2.0, d=4.4, h=2.8)
    P("platform", cid, 0.5, 0.92 if cid == "lcz_cdca1" else 0.9, N, w=r["x1"] - r["x0"] - 0.4, d=1.6, y=2.8)
    P("railing", cid, 0.55, 0.92 - 1.6 / (r["z1"] - r["z0"]) / 2 - 0.12, N, w=r["x1"] - r["x0"] - 3.0, y=2.8)
    for fx in (0.4, 0.75):
        P("bed", cid, fx, 0.3, N)
P("bench", "lcz_cdcvr", 0.5, 0.5, E, w=3.0)
P("desk", "lcz_cdcvr", 0.75, 0.5, E, w=1.6, d=0.8, text="CDC")
desks("lcz_sd_control", 2, cabinets=1)
wall_prop("status", "lcz_sd_control", N, w=3.0, h=1.8, y=1.9)
P("table", "lcz_sd_armoury", 0.5, 0.3, S, w=2.4, d=0.8)
for k, g in enumerate(("pistol", "smg")):
    x, z = at("lcz_sd_armoury", 0.5, 0.3)
    prop("gun", x - 0.4 + 0.8 * k, z, S, item=g, ya=R("lcz_sd_armoury")["y"] + 0.79)
P("ammo", "lcz_sd_armoury", 0.9, 0.7, E)
wall_prop("status", "lcz_checkpoint", E, w=2.6, h=1.6, y=1.8)
for fx in (0.3, 0.7):
    P("barrier", "lcz_checkpoint", fx, 0.6, N, w=1.6)
wall_prop("sign", "lcz_cp_hall", S, w=4.4, h=0.5, y=3.1, text="<b>HEAVY CONTAINMENT ZONE</b>  -  Level 3")
P("barrier", "lcz_173prep", 0.3, 0.5, N, w=2.0)
P("barrier", "lcz_173prep", 0.7, 0.5, N, w=2.0)
P("scp914", "r914", 0.6, 0.55, N)

# ---- things to put in SCP-914: everyday objects on a supply table by the intake booth, and what each setting makes
# of them (Rough | Coarse | 1:1 | Fine | Very Fine). "" = nothing comes out, "=" = the same object comes out.
# The results wait in a stash under the chamber floor; an object that's ground up goes back to the table.
REFINE_914 = [
    # input      rough      coarse    1:1          fine          very fine
    ("wrench",  "filings", "parts",  "wrench_l",  "multitool",  "hum_wrench"),
    ("watch",   "filings", "parts",  "watch_back", "watch_many", "watch_fast"),
    ("coin",    "filings", "dust",   "coin_other", "coin_two",  "coin_lucky"),
    ("battery", "dust",    "parts",  "=",         "decoy",      "stungun"),
    ("mug",     "dust",    "shards", "=",         "coffee",     "coffee_vf"),
    ("bandage", "dust",    "fibers", "=",         "medkit",     "pill"),
    ("radio",   "filings", "parts",  "=",         "radio_fine", "radio_vf"),
    ("duck",    "dust",    "goo",    "=",         "duck_fine",  "candy"),
    # the site's own equipment, and the scraps
    ("medkit",  "dust",    "fibers", "=",         "=",          "pill"),
    ("stungun", "filings", "parts",  "=",         "=",          "decoy"),
    ("filings", "",        "",       "=",         "=",          "parts"),
    ("parts",   "dust",    "filings", "=",        "=",          "watch_many"),
    ("dust",    "",        "",       "=",         "=",          "="),
]
# name|what it is (part objects: shape, colour; an effect makes it usable once: pull the trigger)
INPUTS_914 = [
    ("wrench", "#7a7f88", "Wrench|A plain steel wrench. Try putting it in SCP-914."),
    ("watch", "#b08a40", "Pocket watch|A cheap brass pocket watch. Try putting it in SCP-914."),
    ("coin", "#c08040", "Coin|An ordinary coin. Try putting it in SCP-914."),
    ("battery", "#30343a", "Battery|A heavy-duty battery. Try putting it in SCP-914."),
    ("mug", "#e8e4dc", "Coffee mug|An empty Foundation coffee mug. Try putting it in SCP-914."),
    ("bandage", "#efeae0", "Bandage roll|A roll of cotton bandage. Try putting it in SCP-914."),
    ("radio", "#3a4450", "Old radio|A battered handheld radio. Try putting it in SCP-914."),
    ("duck", "#f0d020", "Rubber duck|Somebody's rubber duck. Try putting it in SCP-914."),
]
# key: (count, item, shape, colour, text, effect)
OUTPUTS_914 = {
    "filings": (3, "part", "filings", "#8a8d92", "Metal filings|A small pile of metal shavings.", ""),
    "parts": (3, "part", "parts", "#9a8a60", "Loose parts|Springs, screws and tiny gears. It used to be something.", ""),
    "dust": (3, "part", "dust", "#b0a890", "Dust|A neat little heap of very fine dust.", ""),
    "shards": (1, "part", "shards", "#e8e4dc", "Ceramic shards|What's left of the mug, sorted by size.", ""),
    "fibers": (1, "part", "fibers", "#efeae0", "Cotton fibres|A fluffy tangle of loose cotton.", ""),
    "goo": (1, "part", "goo", "#f0d020", "Yellow rubber|A soft lump of yellow rubber. It still squeaks.", ""),
    "wrench_l": (1, "part", "wrench", "#7a7f88", "Left-handed wrench|Exactly like the one you put in, except it only turns anticlockwise.", ""),
    "multitool": (1, "part", "multitool", "#c0c4cc", "Multi-tool|A gleaming multi-tool with more attachments than could possibly fold into it.", ""),
    "hum_wrench": (1, "part", "wrench", "#d8b040", "Humming wrench|A golden wrench that hums. Nearby bolts loosen slightly when it looks at them.", ""),
    "watch_back": (1, "part", "watch", "#b08a40", "Backwards watch|A pocket watch that runs backwards, very accurately.", ""),
    "watch_many": (1, "part", "watch", "#d0d0d8", "Pocket watch (37 hands)|It has thirty-seven hands, and every one of them is right.", ""),
    "watch_fast": (1, "part", "watch", "#e0c050", "Racing watch|It ticks far too fast. Pull the trigger to wind it.", "speed"),
    "coin_other": (1, "part", "coin", "#a87040", "Strange coin|A coin from a country nobody has heard of.", ""),
    "coin_two": (1, "part", "coin", "#d8b040", "Two-headed coin|Heads on both sides, in very fine engraving.", ""),
    "coin_lucky": (1, "part", "coin", "#f0d060", "Lucky coin|It always lands the way you call it. Pull the trigger to flip it.", "protect"),
    "radio_fine": (1, "part", "radio", "#506070", "Tuned radio|It only picks up the Foundation's internal channels. Mostly complaints about the coffee.", ""),
    "radio_vf": (1, "part", "radio", "#302838", "Whispering radio|Someone on the other end knows your name. Pull the trigger to listen.", "haunt"),
    "duck_fine": (1, "part", "duck", "#f0d020", "Lifelike duck|A rubber duck with very lifelike eyes. It blinks when you aren't looking.", ""),
    "coffee": (1, "food", "cup", "#5a3a20", "a perfect cup of hot coffee", "speed"),
    "coffee_vf": (1, "food", "cup", "#1a0e08", "a coffee so strong you can hear it", "boost"),
    "decoy": (1, "decoy", "", "", "", ""),
    "stungun": (1, "stungun", "", "", "", ""),
    "medkit": (1, "medkit", "", "", "", ""),
    "pill": (1, "pill", "", "", "", ""),
    "candy": (1, "candy", "", "", "", ""),
}
_r914 = R("r914")
next(q for q in props if q["type"] == "scp914")["text"] = "\n".join("|".join(row) for row in REFINE_914)
# the supply table, against the west wall, south of the intake booth
P("table", "r914", 0.08, 0.17, E, w=2.6, d=0.8)
for k_, (shape_, col_, text_) in enumerate(INPUTS_914):
    prop("item", _r914["x0"] + 1.28 + (0.18 if k_ % 2 else -0.18), _r914["z0"] + 2.04 + 0.3 * (k_ - 3.5), E,
         item="part", shape=shape_, color=col_, text=text_, scp="914in:" + shape_, ya=_r914["y"] + 0.79)
# (SCP-038's copies are set up below, after this block)
# the results, on a shelf 3.5 m under the chamber floor (SCP914 hands them out; used ones come back here)
_k = 0
for key_, (n_, item_, shape_, col_, text_, eff_) in OUTPUTS_914.items():
    for _ in range(n_):
        prop("item", _r914["x0"] + 2.0 + 0.7 * (_k % 16), _r914["z0"] + 2.0 + 0.7 * (_k // 16), N,
             item=item_, shape=shape_, color=col_, text=text_, effect=eff_, scp="914out:" + key_, ya=_r914["y"] - 3.5)
        _k += 1

# ---- SCP-038, the Everything Tree: a few fallen apples under it. (The spares it grows copies from, one of every kind
# of object in the facility, are made by SCPWorldBuilder.BuildCloneStash under the cell floor.)
_t038 = next(s_ for s_ in scps if s_["id"] == "038")
_y038 = R(_t038["room"])["y"]
for k_ in range(3):
    a_ = math.radians(40 + 115 * k_)
    prop("item", _t038["x"] + 1.05 * math.cos(a_), _t038["z"] + 1.05 * math.sin(a_), N, item="food", shape="apple",
         color="#b8231c", text="an apple from SCP-038", effect="heal", ya=_y038 + 0.14)
P("scp500", "r500", 0.5, 0.55, N)
# the equipment for the wing: candy for SCP-999, decoys and stun guns
P("table", "lcz_ne", 0.92, 0.75, N, w=2.6, d=0.8)
for k, it in enumerate(("decoy", "stungun", "stungun")):
    x, z = at("lcz_ne", 0.92, 0.75)
    prop("item", x - 0.8 + 0.8 * k, z, N, item=it, ya=R("lcz_ne")["y"] + 0.79)

# ------------------------------------------------------------------ props: Heavy Containment
BASE = FLOOR_Y["HCZ"]
wall_prop("sign", "hcz_entr", S, w=4.4, h=0.6, y=3.8, text="<b>HEAVY CONTAINMENT ZONE</b>")
for fx in (0.15, 0.85):
    P("generator", "hcz_entr", fx, 0.5, N)
P("acidvat", "s682", 0.5, 0.55, N, w=12, d=10)
for k in range(4):
    P("server", "hcz_server", 0.15, 0.2 + 0.18 * k, E)
    P("server", "hcz_server", 0.85, 0.2 + 0.18 * k, W)
P("crate", "hcz_store", 0.8, 0.85, N)
P("crate", "hcz_maint", 0.85, 0.85, N)
P("generator", "hcz_maint", 0.8, 0.4, E)
# the armory: rifles, a shotgun, an SMG, stun guns, a decoy, medkits
P("table", "hcz_armory", 0.5, 0.25, S, w=3.0, d=0.8)
for k in range(3):
    x, z = at("hcz_armory", 0.5, 0.25)
    prop("item", x - 0.8 + 0.8 * k, z, S, item="stungun", ya=R("hcz_armory")["y"] + 0.79)
P("table", "hcz_armory", 0.5, 0.75, N, w=3.0, d=1.0)
for k, g in enumerate(("rifle", "rifle", "shotgun", "smg")):
    x, z = at("hcz_armory", 0.5, 0.75)
    prop("gun", x - 1.05 + 0.7 * k, z, N, item=g, ya=R("hcz_armory")["y"] + 0.79)
P("ammo", "hcz_armory", 0.92, 0.5, E)
prop("item", *at("hcz_armory", 0.12, 0.5), N, item="medkit", ya=R("hcz_armory")["y"] + 0.79)
prop("item", *at("hcz_armory", 0.12, 0.35), N, item="decoy", ya=R("hcz_armory")["y"] + 0.79)
P("table", "hcz_armory", 0.12, 0.42, E, w=1.6, d=0.7)
P("keypad", "hcz_armory", 0.85, 0.15, N)
wall_prop("sign", "hcz_armory", S, w=3.0, h=0.45, y=2.8, text="WEAPONS  <size=70%>R / aim down to reload</size>")
# gear for the south corridor's chambers: extinguishers for SCP-457
P("table", "hcz_s", 0.88, 0.85, N, w=3.0, d=0.8)
for k, it in enumerate(("extinguisher", "extinguisher", "stungun", "stungun")):
    x, z = at("hcz_s", 0.88, 0.85)
    prop("item", x - 1.05 + 0.7 * k, z, N, item=it, ya=R("hcz_s")["y"] + 0.79)
wall_prop("sign", "hcz_s", N, u=at("hcz_s", 0.88, 0)[0], w=3.0, h=0.45, y=2.6, text="EQUIPMENT")
P("warhead", "hcz_nuke", 0.5, 0.45, S)
P("desk", "hcz_nuke", 0.5, 0.9, N, w=2.0, d=0.8, text="Warhead status: <color=#40ff40>STANDBY</color>")
for fx in (0.15, 0.85):
    P("barrier", "hcz_nuke", fx, 0.45, E, w=1.6)
for fx in (0.3, 0.7):
    P("generator", "hcz_gens", 0.5, fx, E)
P("table", "hcz_tun_n", 0.5, 0.5, E, w=2.4, d=0.8)
prop("gun", *at("hcz_tun_n", 0.5, 0.45), E, item="smg", ya=R("hcz_tun_n")["y"] + 0.79)
prop("item", *at("hcz_tun_n", 0.5, 0.55), E, item="medkit", ya=R("hcz_tun_n")["y"] + 0.79)
wall_prop("sign", "hcz_tunnel", W, w=4.4, h=0.5, y=3.3, text="<b>HCZ CONTAINMENT WING</b>  <size=70%>Keter / Euclid</size>")
prop("pd_escape", *at("hcz_n", 0.5, 0.5), S)     # where a lucky escapee comes out of the pocket dimension

# ------------------------------------------------------------------ props: Super Heavy / Ultra Heavy Containment
BASE = FLOOR_Y["SHCZ"]
wall_prop("sign", "shcz_chk", N, w=4.4, h=0.55, y=3.0, text="<color=#ff4040><b>SUPER HEAVY CONTAINMENT</b></color>  -  Level 4")
P("table", "shcz_chk", 0.2, 0.5, W, w=2.4, d=0.8)
for k, (t_, it) in enumerate((("gun", "rifle"), ("gun", "shotgun"), ("item", "pill"))):
    x, z = at("shcz_chk", 0.2, 0.5)
    prop(t_, x, z - 0.7 + 0.7 * k, W, item=it, ya=R("shcz_chk")["y"] + 0.79)
P("ammo", "shcz_chk", 0.85, 0.5, E)
P("keypad", "shcz_chk", 0.7, 0.3, N)
P("keypad", "shcz", 0.85, 0.8, E, text="SCP-2521 INCIDENT LOG")
BASE = FLOOR_Y["UHCZ"]
wall_prop("sign", "uhcz_chk", N, w=4.4, h=0.55, y=3.0, text="<color=#c060ff><b>ULTRA HEAVY CONTAINMENT</b></color>  -  Level 5")
wall_prop("sign", "uhcz", N, w=3.6, h=0.6, y=3.6, text="<b>ULTRA HEAVY CONTAINMENT</b>")
P("table", "uhcz_chk", 0.2, 0.5, W, w=2.4, d=0.8)
for k, it in enumerate(("medkit", "pill", "pill")):
    x, z = at("uhcz_chk", 0.2, 0.5)
    prop("item", x, z - 0.7 + 0.7 * k, W, item=it, ya=R("uhcz_chk")["y"] + 0.79)
P("ammo", "uhcz_chk", 0.85, 0.5, E)
BASE = 0.0

# ------------------------------------------------------------------ props: the rooms brought back from the earlier layout

# Entrance Zone: South-East Hall, garden, shooting range, Gate A reception
BASE = FLOOR_Y["EZ"]
wall_prop("sign", "ez_se", W, w=3.6, h=0.5, y=3.3, text="<b>SOUTH-EAST HALL</b>  <size=70%>Garden - Range - Administration</size>")
wall_prop("sign", "ez_se", E, w=3.6, h=0.5, y=3.0, text="<b>ADMINISTRATION WING</b>")
for fx in (0.3, 0.7):
    P("barrier", "ez_se", fx, 0.5, E, w=1.2)
for fx, fz in ((0.15, 0.15), (0.15, 0.85), (0.85, 0.15), (0.85, 0.85), (0.4, 0.5), (0.5, 0.5), (0.6, 0.5)):
    P("plant", "ez_garden", fx, fz, N)
P("bench", "ez_garden", 0.5, 0.75, S, w=3.0)
P("bench", "ez_garden", 0.5, 0.25, N, w=3.0)
P("counter", "ez_range", 0.5, 0.7, N, w=14.0)
for fx in (0.2, 0.4, 0.6, 0.8):
    P("target", "ez_range", fx, 0.1, N)
wall_prop("sign", "ez_range", S, w=4.0, h=0.5, y=2.8, text="<b>LIVE FIRE</b> - stay behind the counter")
P("ammo", "ez_range", 0.1, 0.88, N)
P("table", "ez_range", 0.6, 0.88, N, w=2.4, d=0.8)
for k, g in enumerate(("pistol", "pistol", "rifle")):
    x, z = at("ez_range", 0.6, 0.88)
    prop("gun", x - 0.7 + 0.7 * k, z, N, item=g, ya=0.79)
P("desk", "gate_a_rec", 0.5, 0.55, S, w=3.0, d=0.8, text="Visitor Reception")
P("chair", "gate_a_rec", 0.5, 0.45, N)
P("bench", "gate_a_rec", 0.25, 0.85, S, w=2.5)
P("bench", "gate_a_rec", 0.75, 0.85, S, w=2.5)
P("plant", "gate_a_rec", 0.9, 0.1, N)

# Administration Wing: O5 Council, Communications, Surveillance, server room
wall_prop("sign", "ez_adm_hall", N, w=3.0, h=0.45, y=3.0, text="<b>ADMINISTRATION WING</b>")
P("desk", "ez_o5", 0.5, 0.8, S, w=2.6, d=0.9, text="O5 Council")
P("chair", "ez_o5", 0.5, 0.87, S)
P("table", "ez_o5", 0.5, 0.4, N, w=2.4, d=5.0)
for fz in (0.25, 0.4, 0.55):
    P("chair", "ez_o5", 0.33, fz, E)
    P("chair", "ez_o5", 0.67, fz, W)
P("shelf", "ez_o5", 0.15, 0.95, N)
P("shelf", "ez_o5", 0.85, 0.95, N)
P("plant", "ez_o5", 0.1, 0.08, N)
wall_prop("sign", "ez_o5", E, w=3.0, h=0.5, y=2.5, text="<b>O5 COUNCIL</b>")
for fz in (0.2, 0.45, 0.7):
    P("desk", "ez_comms", 0.75, fz, E, w=1.4, d=0.7, text="Radio" if fz == 0.2 else "")
    P("server", "ez_comms", 0.92, fz + 0.12, E)
for fx in (0.25, 0.5, 0.75):
    P("desk", "ez_surv", fx, 0.9, N, w=2.2, d=0.8, text="CCTV")
    P("chair", "ez_surv", fx, 0.83, N)
wall_prop("status", "ez_surv", N, w=4.0, h=1.6, y=1.6)
for k in range(6):
    P("server", "ez_server", 0.25, 0.15 + 0.11 * k, W)
P("desk", "ez_server", 0.6, 0.9, N, w=1.6, d=0.7, text="Network")

# Research Wing: two labs and the research office
wall_prop("sign", "ez_rw", S, w=3.6, h=0.5, y=3.0, text="<b>RESEARCH WING</b>")
for rid in ("ez_lab1", "ez_lab2"):
    P("table", rid, 0.5, 0.5, N, w=3.0, d=1.2)
    P("desk", rid, 0.65, 0.92, N, w=1.6, d=0.7, text="Analysis")
    P("cabinet", rid, 0.12, 0.1, W)
    P("cabinet", rid, 0.12, 0.17, W)
    P("shelf", rid, 0.5, 0.05, S)
wall_prop("sign", "ez_lab1", E, w=1.4, h=0.4, y=2.8, text="<b>LAB 1</b>")
wall_prop("sign", "ez_lab2", E, w=1.4, h=0.4, y=2.8, text="<b>LAB 2</b>")
P("desk", "ez_resoffice", 0.55, 0.75, S, w=2.0, d=0.8, text="Research Supervisor")
P("chair", "ez_resoffice", 0.55, 0.85, S)
P("cabinet", "ez_resoffice", 0.88, 0.2, E)
P("plant", "ez_resoffice", 0.85, 0.92, N)

# Light Containment: research corridor, test chambers, toilets
BASE = FLOOR_Y["LCZ"]
wall_prop("sign", "lcz_rs", W, w=3.6, h=0.5, y=3.0, text="<b>RESEARCH SECTOR</b>  <size=70%>Test Chambers - WC</size>")
for rid in ("lcz_test1", "lcz_test2"):
    P("barrier", rid, 0.5, 0.45, N, w=2.0)
    P("crate", rid, 0.15, 0.08, N)
    P("crate", rid, 0.85, 0.08, N)
    P("crate", rid, 0.85, 0.92, N)
P("desk", "lcz_test1", 0.25, 0.92, N, w=2.0, d=0.7, text="Test log")
P("desk", "lcz_test2", 0.5, 0.08, S, w=2.0, d=0.7, text="Test log")
wall_prop("sign", "lcz_test1", S, w=3.0, h=0.5, y=3.0, text="<b>TEST CHAMBER A</b>")
wall_prop("sign", "lcz_test2", N, w=3.0, h=0.5, y=3.0, text="<b>TEST CHAMBER B</b>")
for fz in (0.2, 0.45, 0.7):
    P("locker", "lcz_wc", 0.88, fz, E)
wall_prop("sign", "lcz_wc", S, w=1.2, h=0.4, y=2.6, text="<b>WC</b>")

# Heavy Containment: elevator control, panic room, test room, security post
BASE = FLOOR_Y["HCZ"]
P("desk", "hcz_elev", 0.5, 0.15, S, w=2.4, d=0.8, text="Elevators A / B")
P("chair", "hcz_elev", 0.5, 0.25, S)
P("server", "hcz_elev", 0.15, 0.6, W)
P("server", "hcz_elev", 0.15, 0.7, W)
wall_prop("status", "hcz_elev", E, w=3.0, h=1.8, y=1.6)
P("bed", "hcz_panic", 0.3, 0.3, N)
P("locker", "hcz_panic", 0.85, 0.3, E)
P("crate", "hcz_panic", 0.2, 0.85, N)
P("shelf", "hcz_panic", 0.7, 0.1, S)
wall_prop("sign", "hcz_panic", S, w=2.2, h=0.4, y=2.6, text="<b>PANIC ROOM</b>")
P("barrier", "hcz_test", 0.5, 0.5, N, w=2.4)
P("desk", "hcz_test", 0.2, 0.85, N, w=1.6, d=0.7, text="Test log")
P("crate", "hcz_test", 0.9, 0.15, N)
P("crate", "hcz_test", 0.82, 0.15, N)
P("table", "hcz_post", 0.3, 0.2, S, w=2.4, d=0.8)
for k, it in enumerate(("stungun", "stungun", "decoy")):
    x, z = at("hcz_post", 0.3, 0.2)
    prop("item", x - 0.7 + 0.7 * k, z, S, item=it, ya=R("hcz_post")["y"] + 0.79)
P("table", "hcz_post", 0.7, 0.2, S, w=2.4, d=0.8)
for k, g in enumerate(("pistol", "smg")):
    x, z = at("hcz_post", 0.7, 0.2)
    prop("gun", x - 0.4 + 0.8 * k, z, S, item=g, ya=R("hcz_post")["y"] + 0.79)
P("ammo", "hcz_post", 0.9, 0.5, E)
P("keypad", "hcz_post", 0.1, 0.85, W)
wall_prop("status", "hcz_post", S, u=at("hcz_post", 0.5, 0)[0], w=3.2, h=1.6, y=1.8)
wall_prop("sign", "hcz_post", W, w=3.0, h=0.5, y=3.0, text="<b>HCZ SECURITY POST</b>")

# Class-D block: lobby, viewing room, stairs, courtyard, cell blocks, lounge, break rooms, armory, gym, shelter, dealers
BASE = FLOOR_Y["PRISON"]
P("pillar", "cdz_lobby", 0.3, 0.5, N, w=1.0, h=8.0)
P("pillar", "cdz_lobby", 0.7, 0.5, N, w=1.0, h=8.0)
wall_prop("sign", "cdz_lobby", W, w=9.0, h=1.2, y=6.4, text="<b>CLASS-D CONTAINMENT ZONE</b>")
wall_prop("status", "cdz_lobby", W, w=4.0, h=2.6, y=2.2)
P("bench", "cdz_lobby", 0.5, 0.2, N, w=4.0)
P("bench", "cdz_lobby", 0.5, 0.8, S, w=4.0)
P("plant", "cdz_lobby", 0.05, 0.1, N)
P("plant", "cdz_lobby", 0.95, 0.9, N)
# the stairs up to the CDC Viewing Room: a 2 m landing by the lobby door, rising east to the platform by the upper door
st = R("cdz_stairs")
run_ = UP * STAIR_RUN
plat_ = (st["x1"] - st["x0"]) - 2.0 - run_
_scz = (st["z0"] + st["z1"]) / 2
prop("stairs", st["x0"] + 2.0, _scz, E, w=st["z1"] - st["z0"] - 0.45, d=run_, h=UP, ya=0.0)
prop("platform", st["x1"] - plat_ / 2, _scz, E, w=plat_, d=st["z1"] - st["z0"] - 0.4, ya=UP)
wall_prop("sign", "cdz_stairs", W, w=2.4, h=0.4, y=2.7, u=DP.z(935), text="CDC Viewing Room  >")
P("console", "cdz_viewing", 0.3, 0.85, N, text="CELL BLOCK CONTROL", buttons=[
    btn("Open all cells", "prison", "OpenCells"),
    btn("Close all cells", "prison", "CloseCells"),
])
wall_prop("status", "cdz_viewing", E, w=4.0, h=2.0, y=1.0)
P("bench", "cdz_viewing", 0.15, 0.5, E, w=4.0)
P("desk", "cdz_viewing", 0.8, 0.2, S, w=1.6, d=0.8)
P("chair", "cdz_viewing", 0.8, 0.3, S)
wall_prop("sign", "cdz_viewing", N, w=4.0, h=0.5, y=2.7, text="<b>CDC VIEWING ROOM</b>")
P("pillar", "cdz_court", 0.5, 0.5, N, w=1.2, h=7.0)
for fx, fz, rot in ((0.25, 0.5, E), (0.75, 0.5, W), (0.5, 0.75, S), (0.5, 0.25, N)):
    P("bench", "cdz_court", fx, fz, rot, w=3.0)
for fx, fz in ((0.07, 0.07), (0.93, 0.93), (0.07, 0.93), (0.93, 0.07)):
    P("plant", "cdz_court", fx, fz, N)
wall_prop("sign", "cdz_court", E, w=3.0, h=0.5, y=2.9, u=at("cdz_cbw", 0, 0.5)[1], text="Cell Block A")
wall_prop("sign", "cdz_court", S, w=3.0, h=0.5, y=2.9, u=at("cdz_cbe", 0.5, 0)[0], text="Cell Block B")
wall_prop("sign", "cdz_cbw", E, w=4.0, h=0.5, y=3.4, text="CELL BLOCK A")
wall_prop("sign", "cdz_cbe", S, w=4.0, h=0.5, y=3.4, text="CELL BLOCK B")
for fx in (0.3, 0.7):
    P("couch", "cdz_lounge", fx, 0.85, S, w=3.0)
    P("table", "cdz_lounge", fx, 0.6, N, w=1.8, d=0.8)
P("plant", "cdz_lounge", 0.95, 0.15, N)
for rid in ("cdz_br1", "cdz_br2"):
    P("table", rid, 0.5, 0.5, N, w=3.0, d=1.0)
    P("bench", rid, 0.5, 0.32, N, w=3.0)
    P("bench", rid, 0.5, 0.68, S, w=3.0)
wall_prop("sign", "cdz_cdc_hall", W, w=3.6, h=0.4, y=2.6, text="CDC Armory Hallway  >>>")
P("counter", "cdz_armory2", 0.5, 0.36, W, w=4.6)     # a gap at the north end, by the door in
P("table", "cdz_armory2", 0.78, 0.2, N, w=1.2, d=0.8)
for k in range(2):
    x, z = at("cdz_armory2", 0.78, 0.2)
    prop("item", x, z - 0.35 + 0.7 * k, E, item="stungun", ya=0.79)
wall_prop("sign", "cdz_gym_gate", W, w=2.4, h=0.4, y=2.6, text="<b>GYM GATE</b>")
for fx in (0.3, 0.7):
    P("barrier", "cdz_gym_gate", fx, 0.5, E, w=1.2)
for fx in (0.3, 0.7):
    P("mat", "cdz_gym_s", fx, 0.5, N, w=2.0, d=4.0)
P("bench", "cdz_gym_s", 0.5, 0.1, N, w=3.0)
wall_prop("sign", "cdz_evac", E, w=3.2, h=0.5, y=2.8, text="EVACUATION SHELTER")
for fz in (0.25, 0.5, 0.75):
    P("bench", "cdz_evac", 0.15, fz, E, w=1.2)
for fx, fz in ((0.8, 0.2), (0.8, 0.8), (0.65, 0.8)):
    P("crate", "cdz_evac", fx, fz, N)
wall_prop("sign", "cdz_items", N, w=3.0, h=0.5, y=2.7, text="Item Dealer")
P("counter", "cdz_items", 0.55, 0.5, W, w=6.0)
P("shelf", "cdz_items", 0.12, 0.65, W)
P("shelf", "cdz_items", 0.12, 0.35, W)
x_, z_ = at("cdz_items", 0.55, 0.5)
prop("item", x_, z_ + 0.8, W, item="decoy", ya=1.12)
prop("item", x_, z_ - 0.8, W, item="candy", ya=1.12)
wall_prop("sign", "cdz_airlock", N, w=3.0, h=0.4, y=2.6, text="CLASS-E AIRLOCK  -  Level 3")
BASE = 0.0

# ------------------------------------------------------------------ props: the original chambers (console, procedure gear)

def chamber(sid, extra_buttons=(), items=()):
    obs, win = CHAMBER_WIN[sid]
    r = R(obs)
    # the way from the room to the window wall
    if abs(win["x"] - r["x0"]) < EPS:
        d, t = (-1, 0), (0, 1)
    elif abs(win["x"] - r["x1"]) < EPS:
        d, t = (1, 0), (0, 1)
    elif abs(win["z"] - r["z0"]) < EPS:
        d, t = (0, -1), (1, 0)
    else:
        d, t = (0, 1), (1, 0)
    face = {(0, 1): N, (1, 0): E, (0, -1): S, (-1, 0): W}[d]
    back = {(0, 1): S, (1, 0): W, (0, -1): N, (-1, 0): E}[d]
    cx, cz = (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2
    # slide the console beside the window, staying inside the room
    half = ((r["z1"] - r["z0"]) if t == (0, 1) else (r["x1"] - r["x0"])) / 2
    wu = win["z"] if t == (0, 1) else win["x"]
    cu = cz if t == (0, 1) else cx
    off = wu - 1.9 if wu - 1.9 - (cu - half) > 1.0 else wu + 1.9
    off = max(cu - half + 1.0, min(cu + half - 1.0, off))
    wx = win["x"] - d[0] * 1.1 if d[0] else off
    wz = win["z"] - d[1] * 1.1 if d[1] else off
    prop("console", wx, wz, face, ya=r["y"], text=f"SCP-{sid}", scp=sid, buttons=list(extra_buttons))
    for k, it in enumerate(items):
        ux = cu + half * 0.45 + 0.6 * (k - (len(items) - 1) / 2)
        px_, pz_ = (cx - d[0] * ((r["x1"] - r["x0"]) / 2 - 0.8), ux) if d[0] else (ux, cz - d[1] * ((r["z1"] - r["z0"]) / 2 - 0.8))
        prop("item", px_, pz_, face, item=it, ya=r["y"] + 0.79)
        if k == 0:
            px0, pz0 = (px_, cu + half * 0.45) if d[0] else (cu + half * 0.45, pz_)
            prop("table", px0, pz0, face if not d[0] else (N if face == E else S), w=max(1.6, 0.8 * len(items) + 0.6), d=0.7, ya=r["y"])


chamber("173")
chamber("999", items=("candy", "candy"))
chamber("131")
chamber("049", items=("stungun", "stungun"))
chamber("096", items=("bag",))
chamber("106", extra_buttons=(btn("Broadcast Lure", "scp:106", "Lure"), btn("Seal Containment", "scp:106", "Seal")))
chamber("682", extra_buttons=(btn("Acid Vat Recall", "scp:682", "AcidRecall"),), items=("stungun", "stungun", "stungun"))
chamber("939", extra_buttons=(btn("Seal Cell", "scp:939", "SealCell"),), items=("decoy", "decoy"))

# Wing chambers: a sign over the corridor door; and (for SCPs that can breach) a status screen
# inside the observation room, on the wall with the cell door and window.
VIEW = {"S": N, "N": S, "E": W, "W": E}        # looking from the corridor at the cell
for s in scps:
    if "wing" not in s:
        continue
    side, wall = s["wing"], s["wall"]
    off = {"S": -0.25, "N": 0.25, "E": 0.25, "W": -0.25}[side]

    def at_(u, w=wall):
        return (u, w + off) if side in "NS" else (w + off, u)

    rot = VIEW[side]
    yb = s.pop("_y")
    px, pz = at_(s["plaqueU"])
    # (no description plaque: outside an SCP's chamber you only get its number and class)
    dx, dz = at_(s["doorU"], s["cwall"])
    prop("sign", dx, dz, rot, w=2.0, h=0.45, ya=yb + 3.25, text=f"SCP-{s['id']}  <size=70%>{s['cls']}</size>")
    if s["breach"]:
        prop("scpstatus", px, pz, rot, scp=s["id"], w=1.5, h=0.6, ya=yb + 3.2)

# SCP-294's drink console, against its cell's far wall
_c294 = R("cell_294")
prop("console", _c294["x0"] + 0.8, (_c294["z0"] + _c294["z1"]) / 2 + 0.5, W, ya=_c294["y"], text="SCP-294  -  SELECT A DRINK", buttons=[
    btn("Coffee", "obj:294", "Coffee"), btn("Cola", "obj:294", "Cola"),
    btn("Hot chocolate", "obj:294", "Cocoa"), btn("Surprise me", "obj:294", "Surprise")])

# signs over the doors along the halls: the name of the room behind each named door
HALLISH = ("Hall", "Corridor", "Atrium", "Reception", "Hub", "Junction", "Passage", "Tunnel", "Hallway", "Loop", "Entrance")
for o in list(openings):
    if o["kind"] not in ("door", "checkpoint") or not o["name"] or "_rooms" not in o or o["name"].startswith("SCP-"):
        continue
    for here, there in (o["_rooms"], o["_rooms"][::-1]):
        rh, rt = R(here), R(there)
        if any(k in rh["name"] for k in HALLISH) and not any(k in rt["name"] for k in HALLISH) and rh["zone"] not in FAR:
            door_sign(o, here, f"<b>{o['name'].upper()}</b>", w=min(4.4, max(1.6, 0.2 * len(o["name"]) + 0.6)))
# signs for the SCP-named doors in the halls (prep zones, viewing areas)
for o in list(openings):
    if o["kind"] == "door" and o["name"].startswith("SCP-") and "_rooms" in o:
        for here, there in (o["_rooms"], o["_rooms"][::-1]):
            if any(k in R(here)["name"] for k in HALLISH + ("Access",)) and not any(k in R(there)["name"] for k in HALLISH):
                door_sign(o, here, f"<b>{o['name']}</b>", w=min(4.4, max(1.6, 0.2 * len(o["name"]) + 0.6)))

# ------------------------------------------------------------------ SCP-1499-1, SCP-002, the pocket dimension
prop("mask_arrive", 332, -9, N)
prop("living_arrive", 295, 21.2, N)
prop("cookout_arrive", 301, 44, N)
prop("counter", 301, 54, S, w=1.6)                                   # the grill
for x, z in ((295, 49), (307, 49)):
    prop("table", x, z, N)
    prop("chair", x - 1.0, z, E)
    prop("chair", x + 1.0, z, W)
for x, z in ((293, 56), (309, 56), (293, 42), (309, 42)):
    prop("tree", x, z, N)
for x, z, w, h, d in ((324, 6, 3.0, 12.0, 3.0), (340, 3, 4.0, 13.5, 2.5), (330, 10, 2.0, 10.0, 2.0), (343, -6, 1.5, 9.0, 4.0), (321, -5, 1.6, 11.0, 2.4)):
    prop("monolith", x, z, N, w=w, h=h, d=d)
for x, z, rot in ((329, 2, 200), (336, 6, 160), (325, -2, 120), (340, -4, 230), (333, 9, 180)):
    prop("figure", x, z, rot, h=2.8)
prop("pd_arrive", 302, 0, N)
for k in range(8):
    a = k * math.pi / 4
    prop("pd_exit", round(302 + 10.2 * math.sin(a), 2), round(10.2 * math.cos(a), 2), round(math.degrees(a)))


# ------------------------------------------------------------------ breakdowns: lift maintenance panels, generator breakers, Elevator Control
# Generators trip and lifts jam (see SCPFacility). The main elevator (lift 0) runs off the EZ Generator, the HCZ CP
# lift (1) off the LCZ Generator, the deep lifts (2, 3) off the HCZ Generator.
FLOORISH_SKIP = ("sign", "status", "map", "credits", "plaque", "scpstatus", "paint", "gate", "windowwall")


PROP_SIZE = {"bed": (2.0, 0.9), "shelf": (1.6, 0.4), "crate": (1.0, 1.0), "generator": (1.2, 2.2), "locker": (0.6, 0.5),
             "cabinet": (0.6, 0.5), "chair": (0.5, 0.5), "plant": (0.6, 0.6), "barrier": (1.2, 0.8), "bench": (1.6, 0.45),
             "counter": (1.6, 0.7), "couch": (2.0, 0.9), "desk": (1.6, 0.8), "table": (1.6, 0.8)}


def _prop_rect(p):
    """A prop's footprint on the floor (x0, z0, x1, z1), roughly."""
    dw, dd = PROP_SIZE.get(p["type"], (0.8, 0.8))
    w, d = (p["w"] or dw), (p["d"] or dd)
    if p["type"] in ("console",):
        d = max(d, 0.8)
    cx, cz = p["x"], p["z"]
    a = math.radians(p["rot"])
    if p["type"] == "stairs":
        cx, cz = cx + math.sin(a) * d / 2, cz + math.cos(a) * d / 2
    if abs(math.sin(a)) > 0.5:
        w, d = d, w
    return cx - w / 2, cz - d / 2, cx + w / 2, cz + d / 2


def free_spot(rid, clear=0.7, inset=0.45, near=None, sides=(N, S, E, W), size=None):
    """A spot against a wall of a room, clear of the props and doorways there. Returns (x, z, side): face `side`.
    size = (width, depth) of what goes there: its whole footprint must then fit inside the room and touch no other prop."""
    r = R(rid)
    cands = []
    for side in sides:
        for f in (0.5, 0.3, 0.7, 0.15, 0.85, 0.4, 0.6, 0.22, 0.78, 0.08, 0.92) + tuple(k / 50 for k in range(1, 50)):
            if side in (N, S):
                x, z = r["x0"] + f * (r["x1"] - r["x0"]), (r["z1"] - inset if side == N else r["z0"] + inset)
            else:
                x, z = (r["x1"] - inset if side == E else r["x0"] + inset), r["z0"] + f * (r["z1"] - r["z0"])
            if not (r["x0"] + 0.5 < x < r["x1"] - 0.5 and r["z0"] + 0.3 < z < r["z1"] - 0.3):
                continue
            cands.append((x, z, side))
    if near is not None:
        cands.sort(key=lambda c: math.hypot(c[0] - near[0], c[1] - near[1]))
    for x, z, side in cands:
        bad = False
        if size is not None:
            fw, fd = size
            if side in (E, W):
                fw, fd = fd, fw
            f = (x - fw / 2, z - fd / 2, x + fw / 2, z + fd / 2)
            if f[0] < r["x0"] + WALL_IN - 0.01 or f[2] > r["x1"] - WALL_IN + 0.01 or f[1] < r["z0"] + WALL_IN - 0.01 or f[3] > r["z1"] - WALL_IN + 0.01:
                continue
            for p in props:
                if p["type"] in FLOORISH_SKIP or abs(p["y"] - r["y"]) > 2.2:
                    continue
                q = _prop_rect(p)
                if f[0] < q[2] + 0.05 and f[2] > q[0] - 0.05 and f[1] < q[3] + 0.05 and f[3] > q[1] - 0.05:
                    bad = True
                    break
            if bad:
                continue
        for p in props:
            if p["type"] in FLOORISH_SKIP or abs(p["y"] - r["y"]) > 2.2:
                continue
            if not (r["x0"] - 0.3 <= p["x"] <= r["x1"] + 0.3 and r["z0"] - 0.3 <= p["z"] <= r["z1"] + 0.3):
                continue
            x0, z0, x1, z1 = _prop_rect(p)
            if x0 - clear < x < x1 + clear and z0 - clear < z < z1 + clear:
                bad = True
                break
        if not bad:
            for o in openings:
                if abs(o["y"] - r["y"]) < 2.0 and math.hypot(o["x"] - x, o["z"] - z) < o["width"] / 2 + 1.2:
                    bad = True
                    break
        if not bad:
            return x, z, side
    if clear > 0.3:
        return free_spot(rid, clear=0.3, inset=inset, near=near, sides=sides, size=size)
    raise SystemExit(f"LAYOUT ERROR: no free wall spot in {rid}")


def place(type_, rid, near=None, clear=0.7, sides=(N, S, E, W), **kw):
    d_ = kw.get("d") or PROP_SIZE.get(type_, (0.8, 0.8))[1]
    inset = max(0.45, WALL_IN + d_ / 2 + 0.05) if type_ not in ("console", "liftfix", "breaker", "job", "powerscreen") else 0.45
    size = None
    if type_ in PROP_SIZE:
        size = (kw.get("w") or PROP_SIZE[type_][0], d_)
    x, z, side = free_spot(rid, clear=clear, near=near, sides=sides, inset=inset, size=size)
    return prop(type_, x, z, side, ya=R(rid)["y"], **kw)


# ------------------------------------------------------------------ furniture for rooms that were left bare
# (corridors get pipes and crates from the builder; these are the rooms that would otherwise be empty)
FURNISH = {
    "res_lhall": [("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("plant", {}), ("plant", {})],
    "res_spawn": [("desk", dict(w=1.6, d=0.8)), ("desk", dict(w=1.6, d=0.8)), ("locker", {}), ("locker", {}), ("cabinet", {}), ("plant", {})],
    "ez_rally_hall": [("bench", dict(w=2.0)), ("bench", dict(w=2.0))],
    "ez_break": [("locker", {})] * 6 + [("bench", dict(w=2.0)), ("bench", dict(w=2.0))],
    "ez_admin_link": [("plant", {}), ("plant", {})],
    "ez_sw": [("bench", dict(w=2.0)), ("plant", {}), ("plant", {})],
    "med_view": [("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("plant", {})],
    "cdz_west": [("bench", dict(w=2.0))] * 4 + [("crate", {}), ("crate", {}), ("plant", {}), ("plant", {})],
    "cdz_jn_n": [("crate", {}), ("bench", dict(w=1.6))],
    "cdz_jn_s": [("bench", dict(w=1.6)), ("plant", {})],
    "cdz_lr_hall": [("bench", dict(w=1.6)), ("crate", {})],
    "cdz_hr": [("desk", dict(w=2.0, d=0.8, text="High Risk Security")), ("locker", {}), ("locker", {}), ("locker", {}), ("cabinet", {}),
               ("barrier", dict(w=1.6)), ("crate", {})],
    "cdz_airlock": [("locker", {}), ("locker", {})],
    "cdz_classe": [("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("table", dict(w=1.6, d=0.8)), ("cabinet", {})],
    "cdz_lr_entr": [("desk", dict(w=1.6, d=0.8, text="Low Risk Desk")), ("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("plant", {})],
    "cdz_solitary1": [("bed", {})], "cdz_solitary2": [("bed", {})], "cdz_solitary3": [("bed", {})],
    "lcz_jn": [("bench", dict(w=2.0)), ("bench", dict(w=2.0)), ("plant", {}), ("plant", {}), ("crate", {})],
    "lcz_jn_s": [("crate", {}), ("plant", {})],
    "lcz_loop": [("crate", {}), ("crate", {}), ("cabinet", {})],
    "lcz_c": [("plant", {}), ("plant", {})],
    "lcz_hub_se": [("bench", dict(w=2.0)), ("crate", {})],
    "lcz_hub_sw": [("bench", dict(w=2.0)), ("crate", {})],
    "hcz_tunnel_w": [("crate", {})] * 3 + [("cabinet", {}), ("cabinet", {}), ("shelf", {})],
    "hcz_e": [("crate", {})] * 3 + [("cabinet", {}), ("locker", {}), ("shelf", {})],
    "hcz_096_link": [("cabinet", {})],
    "hcz_106_hall": [("cabinet", {})],
    "hcz_096_prep": [("locker", {})] * 4 + [("crate", {})] * 3 + [("shelf", {}), ("shelf", {}), ("cabinet", {}), ("cabinet", {}),
                     ("table", dict(w=2.4, d=1.0)), ("desk", dict(w=2.0, d=0.8, text="SCP-096 Prep."))],
    "hcz_049_prep": [("table", dict(w=1.6, d=0.8)), ("cabinet", {}), ("cabinet", {}), ("shelf", {}), ("bed", {})],
    "hcz_106_prep": [("locker", {}), ("locker", {}), ("crate", {}), ("crate", {}), ("crate", {}), ("cabinet", {}),
                     ("table", dict(w=2.4, d=1.0)), ("shelf", {})],
    "cdz_cbe": [("bench", dict(w=2.0)), ("bench", dict(w=2.0))],
    "cdz_cdc_hall": [("bench", dict(w=2.0)), ("bench", dict(w=2.0))],
    "cdz_mrc_exit": [("plant", {})],
}
_skipped = []
# prep zones: lockers for the protective gear, a cabinet and supply crates before going in
FURNISH["hcz_682_prep"] = [("locker", {})] * 3 + [("crate", {}), ("crate", {}), ("cabinet", {}), ("table", dict(w=1.8, d=0.8))]
FURNISH["hcz_939_prep"] = [("locker", {}), ("locker", {}), ("cabinet", {}), ("crate", {})]
for rid, things in FURNISH.items():
    for type_, kw in things:
        try:
            place(type_, rid, **dict(kw))
        except SystemExit:
            _skipped.append(f"{type_} in {rid}")      # no room for it: leave it out
if _skipped:
    print("  furniture with no room for it:", ", ".join(_skipped))


# a maintenance panel beside each lift door, on both floors
for lid, (ca, cb) in enumerate(lift_pairs, start=1):
    for car in (ca, cb):
        c = R(car)
        place("liftfix", car[len("lift_"):], near=((c["x0"] + c["x1"]) / 2, (c["z0"] + c["z1"]) / 2), level=lid,
              text="LIFT MAINTENANCE")
for hall in MAIN_LIFT:     # between the elevator door and the emergency stairs door
    prop("liftfix", SHAFT[2] + 0.45, _sz - 2.2, W, ya=R(hall)["y"], level=0, text="MAIN ELEVATOR MAINTENANCE")
# the generators' breaker panels, and a power board beside each
for g, rid in enumerate(("ez_gen", "lcz_gen", "hcz_gens")):
    b_ = place("breaker", rid, level=g, text=("EZ", "LCZ", "HCZ")[g] + " GENERATOR")
    place("powerscreen", rid, near=(b_["x"], b_["z"]), w=1.6)
for rid in ("hcz_elev", "engineering"):
    place("powerscreen", rid, w=1.6)
# Elevator Control: switch each lift off (to trap something on its floor) and back on
place("console", "hcz_elev", clear=1.0, w=2.0, text="ELEVATOR CONTROL", buttons=[
    btn("Main Elevator on/off", "facility", "ToggleLift0"),
    btn("HCZ CP lift on/off", "facility", "ToggleLift1"),
    btn("SHCZ lift on/off", "facility", "ToggleLift2"),
    btn("UHCZ lift on/off", "facility", "ToggleLift3"),
])

# ------------------------------------------------------------------ department jobs
# Each role always has a job to do (SCPDuty): a station somewhere it's allowed to go, marked with an arrow only
# that player sees. Some jobs have a second (or third) step somewhere else.
ROLE_KEYS = ("classd", "scientist", "security", "mtf", "medical", "engineer", "director")
ROLE_LEVEL = dict(classd=0, scientist=2, security=3, mtf=4, medical=1, engineer=3, director=5)
ROLE_HOME = dict(classd="cdz_cell1", scientist="res_spawn", security="security", mtf="mtf", medical="medical",
                 engineer="engineering", director="admin_spawn")
JOBS = {   # role -> [ [ (room, title, verb, presses, shape), next step, ... ], ... ]
    "classd": [
        [("cdz_cafeteria", "Mop the cafeteria floor", "Mopping", 5, "puddle")],
        [("cdz_lobby", "Mop the lobby", "Mopping", 5, "puddle")],
        [("cdz_court", "Scrub the courtyard", "Scrubbing", 5, "puddle")],
        [("cdz_cafeteria", "Wash the dishes", "Washing up", 5, "sink")],
        [("cdz_al", "Work a shift on the assembly line", "Assembling", 8, "panel")],
        [("cdz_al", "Pick up a crate of parts at the Assembly Line", "Lifting", 2, "crate"),
         ("cdz_items", "Deliver the crate to the Item Dealer", "Stacking", 2, "crate")],
        [("cdz_cbw", "Collect the dirty jumpsuits in Cell Block A", "Collecting", 2, "crate"),
         ("cdz_lounge", "Take the laundry to the Lounge", "Folding", 3, "crate")],
        [("cdz_yard", "Train at the punching bag in the yard", "Training", 6, "bag")],
    ],
    "scientist": [
        [("c173", "Observe SCP-173 and take notes", "Observing", 4, "clipboard"),
         ("ez_resoffice", "File your SCP-173 notes at the Research Office", "Filing", 2, "panel")],
        [("c999", "Observe SCP-999 and take notes", "Observing", 4, "clipboard"),
         ("research", "File your SCP-999 notes in the Research Department", "Filing", 2, "panel")],
        [("ez_lab1", "Run samples through the centrifuge", "Spinning", 5, "panel")],
        [("ez_synth", "Synthesize a test compound", "Mixing", 5, "panel")],
        [("lcz_test1", "Calibrate the sensors in Test Chamber A", "Calibrating", 4, "panel")],
        [("r914", "Collect SCP-914's latest output", "Collecting", 2, "crate"),
         ("ez_lab2", "Analyse the output in Research Lab 2", "Analysing", 4, "panel")],
        [("ez_conf", "Present your findings in the Conference Room", "Presenting", 3, "clipboard")],
        [("res_int1", "Interview a subject in Research Interview 1", "Interviewing", 4, "clipboard")],
    ],
    "security": [
        [("lcz_checkpoint", "Patrol: check in at the HCZ CP", "Checking in", 1, "clipboard"),
         ("gate_b", "Patrol: check in at Gate B", "Checking in", 1, "clipboard"),
         ("gate_a", "Patrol: check in at Gate A", "Checking in", 1, "clipboard")],
        [("cdz_checkpoint", "Patrol: check in at the CDC Checkpoint", "Checking in", 1, "clipboard"),
         ("hcz_post", "Patrol: check in at the HCZ Security Post", "Checking in", 1, "clipboard")],
        [("ez_surv", "Watch the CCTV feeds in Surveillance", "Watching", 6, "panel")],
        [("cdz_tower", "Take roll call in the Guard Tower", "Counting", 4, "clipboard")],
        [("armory", "Inventory the Security Armory", "Counting", 4, "clipboard")],
        [("sec_lview", "Observe an interrogation", "Observing", 4, "clipboard")],
    ],
    "mtf": [
        [("hcz_entr", "Sweep: secure the HCZ Entrance", "Sweeping", 2, "clipboard"),
         ("hcz_tunnel", "Sweep: secure the Generator Tunnels", "Sweeping", 2, "clipboard"),
         ("hcz_post", "Sweep: report in at the HCZ Security Post", "Reporting", 1, "panel")],
        [("shcz_chk", "Sweep: check in at the Super Heavy checkpoint", "Sweeping", 2, "clipboard"),
         ("uhcz_chk", "Sweep: check in at the Ultra Heavy checkpoint", "Sweeping", 2, "clipboard")],
        [("ez_range", "Weapons drill at the Shooting Range", "Drilling", 6, "panel")],
        [("c096", "Inspect SCP-096's containment", "Inspecting", 3, "clipboard")],
        [("c682", "Check the acid levels in SCP-682's vat", "Checking", 3, "panel")],
        [("mtf", "Brief the squad in the Rally Room", "Briefing", 3, "clipboard")],
    ],
    "medical": [
        [("med_inf1", "Rounds: check the patient in Infirmary 1", "Checking vitals", 2, "clipboard"),
         ("med_inf2", "Rounds: check the patient in Infirmary 2", "Checking vitals", 2, "clipboard"),
         ("med_inf3", "Rounds: check the patient in Infirmary 3", "Checking vitals", 2, "clipboard")],
        [("med_xray", "Take X-rays", "Scanning", 4, "panel")],
        [("med_psych", "Run a psych evaluation", "Evaluating", 4, "clipboard")],
        [("med_common", "Pack first-aid supplies in the Medical Common Area", "Packing", 2, "crate"),
         ("ez_cafe", "Restock the first-aid kit in the Cafeteria", "Restocking", 2, "panel")],
        [("med_common", "Pack first-aid supplies for the Evac Shelter", "Packing", 2, "crate"),
         ("evac_common", "Restock the first-aid kit in the Evac Shelter", "Restocking", 2, "panel")],
        [("med_wait", "Triage the Medical Waiting Hall", "Triaging", 3, "clipboard")],
    ],
    "engineer": [
        [("ez_gen", "Read the EZ Generator's gauges", "Reading", 3, "panel")],
        [("lcz_gen", "Service the LCZ Generator", "Servicing", 5, "panel")],
        [("hcz_server", "Service the HCZ server racks", "Servicing", 4, "panel")],
        [("hcz_elev", "Test the Elevator Control relays", "Testing", 4, "panel")],
        [("ez_maint", "Grab a toolbox in the Maintenance Tunnel", "Grabbing", 1, "toolbox"),
         ("lcz_maint", "Fix the leaking pipe in the Maintenance Hallway", "Fixing", 5, "puddle")],
        [("hcz_tunnel", "Inspect the containment door seals in the HCZ wing", "Inspecting", 4, "panel")],
        [("ez_ml", "Inspect the main elevator's controls", "Inspecting", 3, "panel")],
    ],
    "director": [
        [("ez_resoffice", "Sign off the Research Office's reports", "Signing", 3, "clipboard")],
        [("ez_o5", "Meet the O5 Council", "Meeting", 4, "clipboard")],
        [("engineering", "Inspect Containment Engineering", "Inspecting", 2, "clipboard")],
        [("ethics", "Address the Ethics Committee", "Speaking", 3, "clipboard")],
        [("hcz_nuke", "Check the Alpha Warhead's status", "Checking", 3, "panel")],
        [("ez_comms", "Review Communications", "Reviewing", 3, "panel")],
    ],
}
_job_n = 0
for role_, chains in JOBS.items():
    for chain in chains:
        ids = []
        for k in range(len(chain)):
            _job_n += 1
            ids.append(f"job{_job_n}")
        for k, (rid, title, verb, presses, shape) in enumerate(chain):
            place("job", rid, clear=0.6, item=role_, text=title, effect=verb, level=presses, shape=shape, scp=ids[k],
                  next=ids[k + 1] if k + 1 < len(chain) else "")

# ------------------------------------------------------------------ keep every doorway clear
# Nothing may stand in the 1.5 m in front of a door, arch or gate on either side (1 m for a cell's door). Anything that does slides along
# the wall (or away from it) to the nearest free spot, taking what sits on it (items, guns, chairs) with it.
DOOR_CLEAR = 1.5
NOT_BLOCKING = ("sign", "status", "map", "credits", "plaque", "scpstatus", "paint", "windowwall", "role_spawn", "spawn",
                "respawn", "classd_spawn", "pd_exit", "pd_arrive", "pd_escape", "mask_arrive", "living_arrive", "item", "gun",
                "keycard", "mat", "platform", "railing", "gate", "lift", "mainlift", "liftcall", "stairs", "figure", "monolith")


_AXIS = {}


def _axis(o):
    """The way an opening's wall runs: "z" for a wall at constant x (worked out before the checks set o["axis"])."""
    if o["axis"]:
        return o["axis"]
    k = id(o)
    if k not in _AXIS:
        on_x = any((abs(r["x0"] - o["x"]) < EPS or abs(r["x1"] - o["x"]) < EPS) and r["z0"] - EPS <= o["z"] <= r["z1"] + EPS
                   and r["y"] - 0.5 <= o["y"] <= r["y"] + r["h"] for r in rooms)
        _AXIS[k] = "z" if on_x else "x"
    return _AXIS[k]


def _blocks(rect_, y, o):
    if o["kind"] == "window" or not (o["y"] - 0.3 <= y <= o["y"] + 1.8):
        return False
    x0, z0, x1, z1 = rect_
    hw = o["width"] / 2
    c = 1.0 if o["kind"] in ("cell", "bars") else DOOR_CLEAR     # cells are tiny: a bed may sit a bit closer
    if _axis(o) == "z":
        return x0 < o["x"] + c and x1 > o["x"] - c and z0 < o["z"] + hw and z1 > o["z"] - hw
    return z0 < o["z"] + c and z1 > o["z"] - c and x0 < o["x"] + hw and x1 > o["x"] - hw


def _room_of(p):
    return next((r for r in rooms if r["x0"] <= p["x"] <= r["x1"] and r["z0"] <= p["z"] <= r["z1"]
                 and r["y"] - 0.1 <= p["y"] <= r["y"] + r["h"]), None)


def blocked_doors(p):
    if p["type"] in NOT_BLOCKING:
        return []
    rr = _prop_rect(p)
    return [o for o in openings if _blocks(rr, p["y"], o)]


def unblock(p):
    r = _room_of(p)
    if r is None:
        return False
    rr = _prop_rect(p)
    riders = [q for q in props if q is not p and abs(q["y"] - p["y"]) < 1.2
              and (q["type"] in ("item", "gun", "keycard") and rr[0] <= q["x"] <= rr[2] and rr[1] <= q["z"] <= rr[3]
                   or q["type"] == "chair" and rr[0] - 0.8 <= q["x"] <= rr[2] + 0.8 and rr[1] - 0.8 <= q["z"] <= rr[3] + 0.8)]
    o = blocked_doors(p)[0]
    along = (0.0, 1.0) if _axis(o) == "z" else (1.0, 0.0)      # the door's wall runs this way
    away = (1.0, 0.0) if _axis(o) == "z" else (0.0, 1.0)
    steps = sorted({k * 0.25 for k in range(-32, 33)} - {0.0}, key=abs)
    moves = [(0.0, 0.0)] + [(along[0] * t, along[1] * t) for t in steps] + [(away[0] * t, away[1] * t) for t in steps]
    group = [p] + riders
    others = [q for q in props if q not in group and q["type"] not in NOT_BLOCKING and abs(q["y"] - p["y"]) < 2.0]
    if _try_moves(p, group, others, moves, r):
        return True
    if riders:
        return False
    rot0 = p["rot"]            # a small room (a cell): turn it round to fit along the other wall
    p["rot"] = (rot0 + 90) % 360
    if _try_moves(p, group, others, moves, r):
        return True
    p["rot"] = rot0
    return False


def _try_moves(p, group, others, moves, r):
    for dx, dz in moves:
        ok = True
        for q in group:
            if q["type"] in ("item", "gun", "keycard"):
                continue
            moved = dict(q, x=q["x"] + dx, z=q["z"] + dz)
            a = _prop_rect(moved)
            if a[0] < r["x0"] + WALL_IN or a[2] > r["x1"] - WALL_IN or a[1] < r["z0"] + WALL_IN or a[3] > r["z1"] - WALL_IN:
                ok = False; break
            if any(_blocks(a, q["y"], o2) for o2 in openings):
                ok = False; break
            for q2 in others:
                b = _prop_rect(q2)
                if a[0] < b[2] + 0.1 and a[2] > b[0] - 0.1 and a[1] < b[3] + 0.1 and a[3] > b[1] - 0.1:
                    ok = False; break
            if not ok:
                break
        if ok:
            for q in group:
                q["x"], q["z"] = round(q["x"] + dx, 3), round(q["z"] + dz, 3)
            return True
    return False


for p in list(props):
    if blocked_doors(p) and not unblock(p):
        print(f"  (removed a {p['type']} that blocked a doorway at {p['x']},{p['z']})")
        props.remove(p)

# ------------------------------------------------------------------ wall-mounted props sit on the wall's surface

WALL_PROPS = ("sign", "status", "map", "credits", "plaque", "scpstatus")
WALL_T = 0.2      # walls are 0.2 m thick, inside each room's rectangle


def snap_to_wall(p):
    a = math.radians(p["rot"])
    vx, vz = round(math.sin(a), 6), round(math.cos(a), 6)          # the way the viewer looks
    qx, qz = p["x"] - vx * 0.6, p["z"] - vz * 0.6                    # a spot on the viewer's side
    r = next((r for r in rooms if r["x0"] <= qx <= r["x1"] and r["z0"] <= qz <= r["z1"]
              and r["y"] - 0.05 <= p["y"] <= r["y"] + r["h"]), None)
    if r is None:
        raise SystemExit(f"LAYOUT ERROR: wall prop {p['type']} at {p['x']},{p['y']},{p['z']} has no room in front of it")
    gap = WALL_T + 0.02
    if abs(vx) > 0.5:
        p["x"] = r["x1"] - gap if vx > 0 else r["x0"] + gap
    else:
        p["z"] = r["z1"] - gap if vz > 0 else r["z0"] + gap


for p in props:
    if p["type"] in WALL_PROPS:
        snap_to_wall(p)


# lettering must fit its wall: nothing wider than the wall between the side walls, nothing poking up into the ceiling
# (a sign that did was cut off at its ends or top, and only half of it could be read)
def _front_room(p):
    a = math.radians(p["rot"])
    qx, qz = p["x"] - math.sin(a) * 0.6, p["z"] - math.cos(a) * 0.6
    return next((r for r in rooms if r["x0"] <= qx <= r["x1"] and r["z0"] <= qz <= r["z1"]
                 and r["y"] - 0.05 <= p["y"] <= r["y"] + r["h"]), None)


def _wall_span(p, r):
    along_x = abs(math.sin(math.radians(p["rot"]))) < 0.5
    lo, hi = (r["x0"], r["x1"]) if along_x else (r["z0"], r["z1"])
    return lo + WALL_T + 0.15, hi - WALL_T - 0.15


def fit_to_wall(p):
    r = _front_room(p)
    if r is None or not p["w"]:
        return
    along_x = abs(math.sin(math.radians(p["rot"]))) < 0.5
    lo, hi = _wall_span(p, r)
    key = "x" if along_x else "z"
    if p["w"] > hi - lo:
        p["w"] = round(hi - lo, 3)
    c = min(max(p[key], lo + p["w"] / 2), hi - p["w"] / 2)
    p[key] = round(c, 3)
    h = p["h"] or 0.5
    ceil = r["y"] + r["h"] - 0.12
    if p["y"] + h / 2 > ceil:
        drop = min(p["y"] + h / 2 - ceil, max(0.0, p["y"] - h / 2 - (r["y"] + 0.3)))
        p["y"] = round(p["y"] - drop, 3)
        if p["y"] + h / 2 > ceil and p["h"]:
            p["h"] = round(max(0.2, 2 * (ceil - p["y"])), 3)


for p in props:
    if p["type"] in WALL_PROPS + ("paint",):
        fit_to_wall(p)


# signs and screens on the same patch of wall would z-fight (flicker): drop exact duplicates, slide the others apart
WALLSIGN = ("sign", "scpstatus", "status", "powerscreen", "plaque")


def _sign_span(p):
    along_x = abs(math.sin(math.radians(p["rot"]))) < 0.5
    return along_x, (p["x"] if along_x else p["z"]), (p["z"] if along_x else p["x"]), p["w"] / 2, (p["h"] or 0.5) / 2


def _sign_clash(a, b):
    if a is b or b["type"] not in WALLSIGN or not b["w"] or a["rot"] % 180 != b["rot"] % 180:
        return False
    ax, ua, pa, wa, ha = _sign_span(a)
    _, ub, pb, wb, hb = _sign_span(b)
    return abs(pa - pb) < 0.12 and abs(ua - ub) < wa + wb + 0.04 and abs(a["y"] - b["y"]) < ha + hb + 0.02


def _sign_over_opening(p):
    ax, u, pl, w, h = _sign_span(p)
    for o in openings:
        if (o["axis"] == "x") != ax or abs((o["z"] if ax else o["x"]) - pl) > 0.4:
            continue
        if abs((o["x"] if ax else o["z"]) - u) < w + o["width"] / 2 and p["y"] - h < o["y"] + o["height"] and p["y"] + h > o["y"]:
            return True
    return False


_moved = 0
for p in list(props):
    if p["type"] not in WALLSIGN or not p["w"] or p not in props:
        continue
    others = [q for q in props if _sign_clash(p, q)]
    if not others:
        continue
    if any(q["text"] == p["text"] and q["type"] == p["type"] for q in others):
        props.remove(p)
        continue
    ax, u0, _, _, _ = _sign_span(p)
    home = _front_room(p)
    for t in sorted({k * 0.1 for k in range(-40, 41)} - {0.0}, key=abs):
        if ax: p["x"] = round(u0 + t, 3)
        else: p["z"] = round(u0 + t, 3)
        r = _front_room(p)
        lo_, hi_ = _wall_span(p, r) if r is not None else (0, 0)
        if r is not None and r is home and lo_ <= (p["x"] if ax else p["z"]) - p["w"] / 2 and (p["x"] if ax else p["z"]) + p["w"] / 2 <= hi_ \
                and not any(_sign_clash(p, q) for q in props) and not _sign_over_opening(p):
            _moved += 1
            break
    else:
        # no room along the wall: stack it just above the other one
        if ax: p["x"] = u0
        else: p["z"] = u0
        q = [q for q in props if _sign_clash(p, q)][0]
        p["y"] = round(q["y"] + ((q["h"] or 0.5) + (p["h"] or 0.5)) / 2 + 0.06, 3)
        if any(_sign_clash(p, q2) for q2 in props):
            print(f"  (couldn't separate the sign '{p['text'][:30]}' from another one)")

# ------------------------------------------------------------------ the SCPs stand on their cell's floor
for s_ in scps:
    r = R(s_["room"])
    s_["y"] = r["y"]
    if s_.get("pickup"): s_["pickup"]["y"] = round(s_["pickup"]["y"] + r["y"], 3)

# ------------------------------------------------------------------ headroom for the vaults
# Every room is built as an old brick cell block with a barrel vault springing from a cornice above its doors and
# signs (see SCPWorldBuilder.BrickHall). Rooms on a zone's main floor get some extra height for it: halls 1.6 m,
# small rooms 0.6 m. (Not the areas down the stairs, which sit right under the floor above, the cells of the
# two-tier cell block, or the lift cars and shaft.)
for r in rooms:
    if r["zone"] in FAR or r["style"] in ("LIFT", "SHAFT", "DCELL", "SOFT", "CELL106") or r["id"] in TOWERS:
        continue
    if abs(r["y"] - FLOOR_Y[r["zone"]]) > 0.05:
        continue
    r["h"] = round(r["h"] + (1.6 if r["h"] >= 4.4 else 0.6), 3)

# ------------------------------------------------------------------ checks + nav graph

def fail(msg):
    print("LAYOUT ERROR:", msg)
    sys.exit(1)


for o in openings:
    found = []
    for i, r in enumerate(rooms):
        if not r["y"] - EPS <= o["y"] < r["y"] + r["h"] - 0.1:
            continue
        on_x_wall = abs(o["x"] - r["x0"]) < EPS or abs(o["x"] - r["x1"]) < EPS   # wall runs along z
        on_z_wall = abs(o["z"] - r["z0"]) < EPS or abs(o["z"] - r["z1"]) < EPS   # wall runs along x
        half = o["width"] / 2
        c = r["cut"]
        if on_x_wall and r["z0"] + c + half - EPS <= o["z"] <= r["z1"] - c - half + EPS:
            found.append((i, "z"))
        elif on_z_wall and r["x0"] + c + half - EPS <= o["x"] <= r["x1"] - c - half + EPS:
            found.append((i, "x"))
    if len(found) != 2 or found[0][1] != found[1][1]:
        fail(f"opening {o['kind']} '{o['name']}' at {o['x']},{o['y']},{o['z']} (w {o['width']}) touches rooms {[rooms[i]['id'] for i, _ in found]}")
    o["a"], o["b"] = found[0][0], found[1][0]
    o["axis"] = found[0][1]
    if o["kind"] not in ("arch", "door", "checkpoint", "cell", "bars", "window", "liftdoor"):
        fail(f"bad opening kind {o['kind']}")
    if not 0 <= o["level"] <= 5:
        fail(f"bad level {o}")
    if o["kind"] == "cell" and o["scp"] not in [s_["id"] for s_ in scps]:
        fail(f"cell door for unknown SCP {o['scp']}")
    o.pop("_rooms", None)

# Openings on the same wall must not overlap.
for i, a in enumerate(openings):
    for b in openings[i + 1:]:
        if a["axis"] == b["axis"] and {a["a"], a["b"]} & {b["a"], b["b"]} and abs(a["y"] - b["y"]) < 2.0:
            same = abs(a["z"] - b["z"]) < EPS if a["axis"] == "x" else abs(a["x"] - b["x"]) < EPS
            along = abs(a["x"] - b["x"]) if a["axis"] == "x" else abs(a["z"] - b["z"])
            if same and along < (a["width"] + b["width"]) / 2 + 0.2:
                fail(f"openings overlap: {a['kind']} '{a['name']}' and {b['kind']} '{b['name']}' at {a['x']},{a['z']}")

# Overlap check (rooms may share edges, never volume).
for i in range(len(rooms)):
    for j in range(i + 1, len(rooms)):
        a, b = rooms[i], rooms[j]
        if a["x0"] < b["x1"] - EPS and b["x0"] < a["x1"] - EPS and a["z0"] < b["z1"] - EPS and b["z0"] < a["z1"] - EPS \
                and a["y"] < b["y"] + b["h"] - EPS and b["y"] < a["y"] + a["h"] - EPS:
            fail(f"rooms overlap: {a['id']} / {b['id']}")

# Everyone can walk (or ride) from Reception to every room of the site.
rid_index = {r["id"]: i for i, r in enumerate(rooms)}
radj = {i: set() for i in range(len(rooms))}
for o in openings:
    if o["kind"] != "window":
        radj[o["a"]].add(o["b"]); radj[o["b"]].add(o["a"])
for a_, b_ in lift_pairs + [MAIN_LIFT]:
    radj[rid_index[a_]].add(rid_index[b_]); radj[rid_index[b_]].add(rid_index[a_])
seen = {rid_index["ez_reception"]}
q = deque(seen)
while q:
    n = q.popleft()
    for m in radj[n]:
        if m not in seen:
            seen.add(m); q.append(m)
unreached = [r["id"] for i, r in enumerate(rooms) if i not in seen and r["zone"] not in FAR]
if unreached:
    fail(f"rooms nobody can get to: {unreached}")

# Nav nodes: the room centre, plus one node 1 m inside the room in front of each passable opening.
# Rooms are convex, so every pair of nodes on one floor of a room can be joined by a straight line.
# Stair rooms have no centre node: their low doors join the foot of the stairs, their high doors the
# platform at the top, and a chain of nodes up the steps joins the two (each step of the chain rises
# less than 2 m, so walkers climb it instead of taking it for a lift).
nodes, node_room, node_y, room_nodes = [], [], [], {i: [] for i in range(len(rooms))}
edges = set()
NAV_UPPER = ("cdz_viewing",)        # upstairs rooms the SCPs can climb to
NAV_NO_STAIRS = ("cdz_mrc",)        # stairs up to a catwalk only: walkers stay on the cell-block floor


def walkable(r):
    """SCPs walk each zone's main floor, the areas down its stairs and the rooms up the stairs in NAV_UPPER
    (not the shaft, the pocket dimension, or the catwalk level of Medium Risk Containment)."""
    if r["zone"] in FAR or r["style"] == "SHAFT":
        return False
    return r["y"] < FLOOR_Y[r["zone"]] + 0.5 or r["id"] in NAV_UPPER


def add_node(x, z, ri, y=None):
    nodes.append((round(x, 3), round(z, 3)))
    node_room.append(ri)
    node_y.append(round(rooms[ri]["y"] if y is None else y, 3))
    room_nodes[ri].append(len(nodes) - 1)
    return len(nodes) - 1


stair_of = {}           # room index -> its stairs prop
for p in props:
    if p["type"] != "stairs":
        continue
    for i, r in enumerate(rooms):
        if (r["id"] not in NAV_NO_STAIRS and r["id"] not in TOWERS and walkable(r) and abs(r["y"] - p["y"]) < 0.1
                and r["x0"] - EPS <= p["x"] <= r["x1"] + EPS and r["z0"] - EPS <= p["z"] <= r["z1"] + EPS):
            stair_of[i] = p


def stand_y(ri, y):
    """The level a node at opening height y stands on in room ri, or None when walkers can't get there."""
    r = rooms[ri]
    if abs(y - r["y"]) < 0.5:
        return r["y"]
    tw = TOWERS.get(r["id"])
    if tw is not None and abs(y - tw["hi"]) < 0.5:
        return tw["hi"]
    p = stair_of.get(ri)
    if p is not None and abs(y - (p["y"] + p["h"])) < 0.5:
        return p["y"] + p["h"]
    return None


for i, r in enumerate(rooms):
    if walkable(r) and i not in stair_of and r["id"] not in TOWERS:
        add_node((r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2, i)
for o in openings:
    if o["kind"] == "window" or not (walkable(rooms[o["a"]]) and walkable(rooms[o["b"]])):
        continue
    if stand_y(o["a"], o["y"]) is None or stand_y(o["b"], o["y"]) is None:
        continue
    pair = []
    for ri in (o["a"], o["b"]):
        r = rooms[ri]
        x, z = o["x"], o["z"]
        if o["axis"] == "z":
            x += 1.0 if abs(x - r["x0"]) < EPS else -1.0
        else:
            z += 1.0 if abs(z - r["z0"]) < EPS else -1.0
        pair.append(add_node(x, z, ri, stand_y(ri, o["y"])))
    edges.add(tuple(sorted(pair)))
# the checkpoint lifts: a car's node joins the other car's node, on the other floor
node_lift = {}
for lid, (a, b) in enumerate(lift_pairs, start=1):
    na, nb = room_nodes[rid_index[a]][0], room_nodes[rid_index[b]][0]
    edges.add(tuple(sorted((na, nb))))
    node_lift[na] = node_lift[nb] = lid
# the main elevator: the spots in front of its doors, one above the other
_me = [add_node(SHAFT[2] + 1.0, _sz, rid_index[rid]) for rid in MAIN_LIFT]
edges.add(tuple(sorted(_me)))
for n in _me:
    node_lift[n] = 0
for ri, ns in room_nodes.items():
    for a in ns:
        for b in ns:
            if a < b and abs(node_y[a] - node_y[b]) < 0.5:
                edges.add((a, b))
# up the emergency stairs: every flight and landing, from the bottom door to the top one
for tid, tw in TOWERS.items():
    ri = rid_index[tid]
    door_nodes = list(room_nodes[ri])
    chain = [add_node(x, z, ri, y) for (x, z, y) in tw["chain"]]
    for a, b in zip(chain, chain[1:]):
        edges.add(tuple(sorted((a, b))))
    for n in door_nodes:
        if abs(node_y[n] - tw["lo"]) < 0.5:
            edges.add(tuple(sorted((n, chain[0]))))
        elif abs(node_y[n] - tw["hi"]) < 0.5:
            edges.add(tuple(sorted((n, chain[-1]))))
# up the stairs: the foot (on the landing), two points on the steps, the top (on the platform)
for ri, p in stair_of.items():
    lo, hi = p["y"], p["y"] + p["h"]
    a = math.radians(p["rot"])
    dx, dz = math.sin(a), math.cos(a)
    door_nodes = list(room_nodes[ri])
    chain = []
    for t, y in ((-0.6, lo), (p["d"] / 3, lo + p["h"] / 3), (2 * p["d"] / 3, lo + 2 * p["h"] / 3), (p["d"] + 0.6, hi)):
        chain.append(add_node(p["x"] + dx * t, p["z"] + dz * t, ri, y))
    for k in range(3):
        edges.add(tuple(sorted((chain[k], chain[k + 1]))))
    for n in door_nodes:
        if abs(node_y[n] - lo) < 0.5:
            edges.add(tuple(sorted((n, chain[0]))))
        elif abs(node_y[n] - hi) < 0.5:
            edges.add(tuple(sorted((n, chain[-1]))))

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
    for o in blocked_doors(p):
        fail(f"a {p['type']} at {p['x']},{p['z']} blocks the {o['kind']} '{o['name']}'")

# every department job is somewhere that role can get to with its clearance (Class-D: once the guards open the cells)
for role_ in ROLE_KEYS:
    lvl = ROLE_LEVEL[role_]
    ok_ = {rid_index[ROLE_HOME[role_]]}
    q = deque(ok_)
    while q:
        n = q.popleft()
        nbrs = []
        for o in openings:
            if o["kind"] == "window" or n not in (o["a"], o["b"]):
                continue
            if o["level"] > lvl and not (role_ == "classd" and o["kind"] in ("cell", "bars")):
                continue
            nbrs.append(o["b"] if o["a"] == n else o["a"])
        for a_, b_ in lift_pairs + [MAIN_LIFT]:
            if n == rid_index[a_]: nbrs.append(rid_index[b_])
            if n == rid_index[b_]: nbrs.append(rid_index[a_])
        for m in nbrs:
            if m not in ok_:
                ok_.add(m)
                q.append(m)
    for p in props:
        if p["type"] == "job" and p["item"] == role_:
            rr = next(i for i, r in enumerate(rooms) if r["x0"] <= p["x"] <= r["x1"] and r["z0"] <= p["z"] <= r["z1"]
                      and r["y"] - 0.1 <= p["y"] <= r["y"] + r["h"])
            if rr not in ok_:
                fail(f"{role_} can't get to its job '{p['text']}' in {rooms[rr]['id']}")

for p in props:
    if p["type"] in ("pd_exit", "pd_arrive", "pd_escape") or p["scp"].startswith("914out:"):     # (stashes under the floor)
        continue
    inside = [r for r in rooms if r["x0"] - EPS <= p["x"] <= r["x1"] + EPS and r["z0"] - EPS <= p["z"] <= r["z1"] + EPS
              and r["y"] - 0.1 <= p["y"] <= r["y"] + r["h"]]
    if not inside:
        fail(f"prop outside every room: {p['type']} at {p['x']},{p['y']},{p['z']}")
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
              navX=[n[0] for n in nodes], navZ=[n[1] for n in nodes], navY=node_y, navRoom=node_room,
              navStart=adj_start, navAdj=adj_flat, navLift=[node_lift.get(i, -1) for i in range(len(nodes))])
os.makedirs(os.path.join(ASSETS, "Data"), exist_ok=True)
with open(os.path.join(ASSETS, "Data", "layout.json"), "w") as f:
    json.dump(layout, f, indent=1)

# ------------------------------------------------------------------ floor plan images: one panel per zone

from PIL import Image, ImageDraw, ImageFont

ZONE_COL = {"EZ": (214, 196, 150), "LCZ": (238, 222, 170), "HCZ": (226, 180, 172), "PRISON": (240, 196, 160),
            "SHCZ": (150, 140, 140), "UHCZ": (140, 125, 165)}
STYLE_COL = {"CELL": (232, 150, 120), "CELL106": (232, 150, 120), "SOFT": (170, 210, 220), "DCELL": (205, 150, 110),
             "LIFT": (190, 190, 190), "SHAFT": (245, 245, 245), "CHECKPOINT": (200, 200, 205), "OFFICE": None,
             "CAFE": (210, 240, 200), "GYM": (200, 225, 240), "BRICK": (205, 130, 95)}
DOOR_COL = {"door": (60, 120, 200), "checkpoint": (220, 160, 0), "cell": (220, 40, 40), "bars": (120, 70, 20),
            "arch": None, "window": (120, 200, 230), "liftdoor": (40, 40, 40)}
PANELS = [("ENTRANCE ZONE", ("EZ",), "Surface"), ("CLASS-D CONTAINMENT ZONE", ("PRISON",), "Surface"),
          ("LIGHT CONTAINMENT ZONE", ("LCZ",), "Sub-level 1"), ("HEAVY CONTAINMENT ZONE", ("HCZ",), "Sub-level 2"),
          ("SUPER HEAVY CONTAINMENT", ("SHCZ",), "Sub-level 3"), ("ULTRA HEAVY CONTAINMENT", ("UHCZ",), "Sub-level 4")]


def font(size):
    for p in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "DejaVuSans-Bold.ttf"):
        try:
            return ImageFont.truetype(p, size)
        except OSError:
            pass
    return ImageFont.load_default()


def octagon(r):
    c = r["cut"]
    return [(r["x0"] + c, r["z0"]), (r["x1"] - c, r["z0"]), (r["x1"], r["z0"] + c), (r["x1"], r["z1"] - c),
            (r["x1"] - c, r["z1"]), (r["x0"] + c, r["z1"]), (r["x0"], r["z1"] - c), (r["x0"], r["z0"] + c)]


def draw_panel(title, zones, level, scale, labels=True):
    rs = [r for r in rooms if r["zone"] in zones or (r["style"] == "SHAFT" and "EZ" in zones)]
    xs = [r["x0"] for r in rs] + [r["x1"] for r in rs]
    zs = [r["z0"] for r in rs] + [r["z1"] for r in rs]
    minx, maxx, minz, maxz = min(xs) - 3, max(xs) + 3, min(zs) - 3, max(zs) + 3
    top = 3.2 * scale
    W_, H_ = int((maxx - minx) * scale), int((maxz - minz) * scale + top)
    img = Image.new("RGB", (W_, H_), (24, 26, 30))
    d = ImageDraw.Draw(img, "RGBA")
    Pt = lambda x, z: ((x - minx) * scale, (maxz - z) * scale + top)
    floor = FLOOR_Y[zones[0]]
    main = [r for r in rs if abs(r["y"] - floor) < 0.5 or r["style"] in ("SHAFT",)]
    other = [r for r in rs if r not in main]
    ids = {rid_index[r["id"]] for r in rs}
    for r in main:
        col = STYLE_COL.get(r["style"]) or ZONE_COL[r["zone"]]
        poly = [Pt(x, z) for x, z in octagon(r)]
        d.polygon(poly, fill=col, outline=(30, 30, 30))
    for o in openings:
        if o["a"] not in ids or o["b"] not in ids or abs(o["y"] - floor) > 0.5:
            continue
        col = DOOR_COL[o["kind"]]
        hw = o["width"] / 2
        if o["axis"] == "x":
            a, b = Pt(o["x"] - hw, o["z"] + 0.3), Pt(o["x"] + hw, o["z"] - 0.3)
        else:
            a, b = Pt(o["x"] - 0.3, o["z"] + hw), Pt(o["x"] + 0.3, o["z"] - hw)
        d.rectangle([a, b], fill=col if col else ZONE_COL[rooms[o["a"]]["zone"]])
    for r in other:          # the storey below (and the Class-D upper tier): dashed blue outlines
        poly = [Pt(x, z) for x, z in octagon(r)] + [Pt(*octagon(r)[0])]
        d.polygon(poly[:-1], fill=(60, 110, 220, 60))
        d.line(poly, fill=(60, 110, 220), width=max(1, int(scale / 4)))
    for s in scps:
        if s["room"] not in [r["id"] for r in rs]:
            continue
        x, y = Pt(s["x"], s["z"])
        col = {"Safe": (40, 170, 60), "Euclid": (230, 170, 0), "Keter": (200, 20, 20), "Apollyon": (20, 20, 20),
               "Thaumiel": (140, 60, 220)}.get(s["cls"], (240, 120, 200))      # joke classes: pink
        rr = scale * 1.1
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col, outline=(0, 0, 0))
        d.text((x, y - rr - 2), "SCP-" + s["id"], fill=(10, 10, 10), font=font(int(scale * 1.2)), anchor="md")
    if labels:
        f = font(max(8, int(scale * 0.85)))
        labelled = set()
        for r in sorted(rs, key=lambda r: -(r["x1"] - r["x0"]) * (r["z1"] - r["z0"])):
            if r["id"].startswith(("cdz_cell", "cdz_ecell", "cdz_lcell", "cdz_solitary", "cell_", "lift_")) \
                    or r["name"] in labelled or (r["x1"] - r["x0"]) * scale < 18:
                continue
            labelled.add(r["name"])
            cx, cz = (r["x0"] + r["x1"]) / 2, (r["z0"] + r["z1"]) / 2
            name = r["name"].replace("Containment Chamber", "CC").replace("Containment Cell", "Cell").replace(" Observation", " Obs.")
            if r in other:
                name += " (down)" if r["y"] < floor else " (up)"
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
            x, y = Pt(cx, cz)
            if any(s["room"] == r["id"] for s in scps):
                y += scale * 2.0
            d.multiline_text((x, y), "\n".join(lines), fill=(30, 70, 190) if r in other else (20, 20, 20), font=f, anchor="mm", align="center")
    d.text((8, 4), f"{title}  -  {level}", fill=(235, 235, 235), font=font(int(scale * 2.2)))
    return img


def draw_plan(path, scale, size=None):
    imgs = [draw_panel(t, z, lv, scale) for t, z, lv in PANELS]
    rows = [[imgs[0]], [imgs[1], imgs[2]], [imgs[3], imgs[4], imgs[5]]]
    gap = 12
    Wd = max(sum(i.width for i in row) + gap * (len(row) - 1) for row in rows)
    Hd = sum(max(i.height for i in row) for row in rows) + gap * (len(rows) - 1)
    canvas = Image.new("RGB", (Wd, Hd), (14, 15, 18))
    y = 0
    for row in rows:
        x = (Wd - (sum(i.width for i in row) + gap * (len(row) - 1))) // 2
        for i in row:
            canvas.paste(i, (x, y))
            x += i.width + gap
        y += max(i.height for i in row) + gap
    if size:
        out = Image.new("RGB", size, (14, 15, 18))
        canvas.thumbnail(size, Image.LANCZOS)
        out.paste(canvas, ((size[0] - canvas.width) // 2, (size[1] - canvas.height) // 2))
        canvas = out
    canvas.save(path)


os.makedirs(os.path.join(ASSETS, "Textures"), exist_ok=True)
draw_plan(os.path.join(PROJECT, "layout.png"), 8)
draw_plan(os.path.join(ASSETS, "Textures", "FacilityMap.png"), 6, size=(1536, 1536))
print(f"{len(rooms)} rooms, {len(openings)} openings, {len(props)} props, {len(scps)} SCPs, "
      f"{len(nodes)} nav nodes / {len(edges)} edges")
