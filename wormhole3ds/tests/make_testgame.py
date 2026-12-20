#!/usr/bin/env python3
"""Build a tiny synthetic Source-format game folder for testing Wormhole3DS.

Everything here is generated: an original test room (no data from any real
game). It exercises the same formats the port reads from a user's own game
files: VPK archives, a BSP v20 map with lightmaps, brush entities, a pakfile,
VMT materials (including a cubemap-style "patch") and DXT1/RGBA VTF textures.

Usage: make_testgame.py <output folder>
Creates <out>/testgame/ with *_dir.vpk archives and loose files.
"""
import io
import os
import struct
import sys
import zipfile


# ---------------------------------------------------------------------------
# VTF
# ---------------------------------------------------------------------------

def rgb565(r, g, b):
    return ((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3)


def dxt1_block(pixels):
    """pixels: 16 (r,g,b). Simple two-colour encoder."""
    lum = [p[0] * 3 + p[1] * 6 + p[2] for p in pixels]
    hi = pixels[lum.index(max(lum))]
    lo = pixels[lum.index(min(lum))]
    c0, c1 = rgb565(*hi), rgb565(*lo)
    if c0 == c1:
        return struct.pack('<HHI', c0, c1, 0)
    if c0 < c1:
        c0, c1, hi, lo = c1, c0, lo, hi
    pal = [hi, lo,
           tuple((2 * a + b) // 3 for a, b in zip(hi, lo)),
           tuple((a + 2 * b) // 3 for a, b in zip(hi, lo))]
    idx = 0
    for i, p in enumerate(pixels):
        best = min(range(4), key=lambda k: sum((p[j] - pal[k][j]) ** 2 for j in range(3)))
        idx |= best << (2 * i)
    return struct.pack('<HHI', c0, c1, idx)


def encode_dxt1(img, w, h):
    out = bytearray()
    for by in range(0, max(h, 4), 4):
        for bx in range(0, max(w, 4), 4):
            px = []
            for y in range(4):
                for x in range(4):
                    px.append(img[min(by + y, h - 1)][min(bx + x, w - 1)])
            out += dxt1_block(px)
    return bytes(out)


def make_vtf(gen, size, fmt='dxt1'):
    """gen(x, y, s) -> (r,g,b,a). Full mip chain, smallest first."""
    mips = []
    s = size
    while s >= 1:
        mips.append(s)
        s //= 2
    body = bytearray()
    for s in reversed(mips):
        img = [[gen(x * size // s, y * size // s, size) for x in range(s)] for y in range(s)]
        if fmt == 'dxt1':
            body += encode_dxt1([[p[:3] for p in row] for row in img], s, s)
        else:  # RGBA8888
            for row in img:
                for p in row:
                    body += bytes(p)
    hi_fmt = 13 if fmt == 'dxt1' else 0
    hdr = bytearray(80)
    struct.pack_into('<4sIIIHHIHH', hdr, 0, b'VTF\0', 7, 2, 80, size, size, 0x2000 if fmt != 'dxt1' else 0, 1, 0)
    struct.pack_into('<fff', hdr, 32, 0.5, 0.5, 0.5)
    struct.pack_into('<f', hdr, 48, 1.0)
    struct.pack_into('<iBiBBH', hdr, 52, hi_fmt, len(mips), -1, 0, 0, 1)
    return bytes(hdr) + bytes(body)


def tile_pattern(base, line):
    def gen(x, y, s):
        edge = (x % 32 in (0, 31)) or (y % 32 in (0, 31))
        return tuple(line if edge else base) + (255,)
    return gen


# ---------------------------------------------------------------------------
# VPK (version 1)
# ---------------------------------------------------------------------------

def write_vpk(base_path, files):
    """files: dict path -> bytes. Writes <base>_dir.vpk and <base>_000.vpk."""
    tree = {}
    for path, data in files.items():
        d, f = os.path.split(path)
        name, ext = os.path.splitext(f)
        tree.setdefault(ext[1:], {}).setdefault(d or ' ', []).append((name, data))
    archive = bytearray()
    t = bytearray()
    for ext, dirs in tree.items():
        t += ext.encode() + b'\0'
        for d, entries in dirs.items():
            t += d.encode() + b'\0'
            for name, data in entries:
                t += name.encode() + b'\0'
                # small files: keep 16 preload bytes in the dir to test that path
                pre = data[:16] if len(data) < 4096 else b''
                rest = data[len(pre):]
                t += struct.pack('<IHHIIH', 0, len(pre), 0, len(archive), len(rest), 0xFFFF)
                t += pre
                archive += rest
            t += b'\0'
        t += b'\0'
    t += b'\0'
    with open(base_path + '_dir.vpk', 'wb') as fh:
        fh.write(struct.pack('<III', 0x55AA1234, 1, len(t)))
        fh.write(t)
    with open(base_path + '_000.vpk', 'wb') as fh:
        fh.write(archive)


# ---------------------------------------------------------------------------
# BSP v20
# ---------------------------------------------------------------------------

class Bsp:
    def __init__(self):
        self.planes = []      # (nx,ny,nz,d)
        self.verts = []
        self.edges = [(0, 0)]
        self.surfedges = []
        self.faces = []
        self.texinfo = []
        self.texdata = []
        self.names = []
        self.brushes = []
        self.sides = []
        self.models = []
        self.nodes = []
        self.leafs = []
        self.leafbrushes = []
        self.lighting = bytearray()
        self.tex_index = {}

    def plane(self, n, d):
        key = (n, d)
        for i, p in enumerate(self.planes):
            if p == (n[0], n[1], n[2], d):
                return i
        self.planes.append((n[0], n[1], n[2], d))
        return len(self.planes) - 1

    def material(self, name, w=64, h=64, flags=0):
        key = (name, flags)
        if key in self.tex_index:
            return self.tex_index[key]
        if name not in self.names:
            self.names.append(name)
        sid = self.names.index(name)
        td = None
        for i, t in enumerate(self.texdata):
            if t[0] == sid:
                td = i
        if td is None:
            self.texdata.append((sid, w, h))
            td = len(self.texdata) - 1
        self.tex_index[key] = len(self.texinfo)
        self.texinfo.append((td, flags))
        return self.tex_index[key]

    def add_face(self, verts, plane, texinfo, axes, light=True):
        first = len(self.surfedges)
        base = len(self.verts)
        self.verts.extend(verts)
        for i in range(len(verts)):
            self.edges.append((base + i, base + (i + 1) % len(verts)))
            self.surfedges.append(len(self.edges) - 1)
        # lightmap extents at 16 units per luxel along the texture axes
        su = [sum(v[k] * axes[0][k] for k in range(3)) / 16.0 for v in verts]
        sv = [sum(v[k] * axes[1][k] for k in range(3)) / 16.0 for v in verts]
        import math
        mins = (math.floor(min(su)), math.floor(min(sv)))
        size = (math.ceil(max(su)) - mins[0], math.ceil(max(sv)) - mins[1])
        lightofs = -1
        if light:
            lightofs = len(self.lighting)
            for y in range(size[1] + 1):
                for x in range(size[0] + 1):
                    v = 100 + int(80 * (x + y) / max(1, size[0] + size[1]))
                    self.lighting += struct.pack('<BBBb', v, v, min(255, v + 20), 0)
        self.faces.append(dict(plane=plane, first=first, num=len(verts), texinfo=texinfo,
                               lightofs=lightofs, mins=mins, size=size, axes=axes))
        return len(self.faces) - 1

    def box_brush(self, mn, mx, contents, faces_tex, visible_sides):
        """Axis-aligned brush; visible_sides is a set of 'px','nx','py',..."""
        first_side = len(self.sides)
        face_ids = []
        defs = [
            ('px', (1, 0, 0), mx[0], ((0, 1, 0), (0, 0, -1))),
            ('nx', (-1, 0, 0), -mn[0], ((0, -1, 0), (0, 0, -1))),
            ('py', (0, 1, 0), mx[1], ((-1, 0, 0), (0, 0, -1))),
            ('ny', (0, -1, 0), -mn[1], ((1, 0, 0), (0, 0, -1))),
            ('pz', (0, 0, 1), mx[2], ((1, 0, 0), (0, -1, 0))),
            ('nz', (0, 0, -1), -mn[2], ((1, 0, 0), (0, 1, 0))),
        ]
        for key, n, d, axes in defs:
            p = self.plane(n, float(d))
            ti = faces_tex(key)
            self.sides.append((p, ti))
            if key in visible_sides:
                x0, y0, z0 = mn
                x1, y1, z1 = mx
                quads = {
                    'px': [(x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0)],
                    'nx': [(x0, y1, z0), (x0, y1, z1), (x0, y0, z1), (x0, y0, z0)],
                    'py': [(x1, y1, z0), (x1, y1, z1), (x0, y1, z1), (x0, y1, z0)],
                    'ny': [(x0, y0, z0), (x0, y0, z1), (x1, y0, z1), (x1, y0, z0)],
                    'pz': [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
                    'nz': [(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)],
                }
                face_ids.append(self.add_face(quads[key], p, ti, axes))
        self.brushes.append((first_side, 6, contents, mn, mx))
        return len(self.brushes) - 1, face_ids

    def add_model(self, brush_ids, face_ids, mn, mx):
        node = len(self.nodes)
        leaf_a = len(self.leafs)
        self.leafs.append((len(self.leafbrushes), len(brush_ids)))
        self.leafbrushes.extend(brush_ids)
        self.leafs.append((len(self.leafbrushes), 0))
        self.nodes.append((0, -1 - leaf_a, -1 - (leaf_a + 1)))
        first_face = min(face_ids) if face_ids else 0
        self.models.append((mn, mx, node, first_face, len(face_ids)))

    def build(self, entities, pakfile):
        lumps = [b''] * 64
        lumps[0] = entities.encode() + b'\0'
        lumps[1] = b''.join(struct.pack('<ffffi', p[0], p[1], p[2], p[3], 0) for p in self.planes)
        lumps[2] = b''.join(struct.pack('<fffiiiii', .5, .5, .5, sid, w, h, w, h) for sid, w, h in self.texdata)
        lumps[3] = b''.join(struct.pack('<fff', *v) for v in self.verts)
        lumps[5] = b''.join(struct.pack('<iiihhhhhhHHhh', p, a, b, -4096, -4096, -4096, 4096, 4096, 4096, 0, 0, 0, 0)
                            for p, a, b in self.nodes)
        ti_bytes = bytearray()
        for td, flags in self.texinfo:
            ti_bytes += struct.pack('<8f8fii', *([0.0] * 16), flags, td)
        # texture/lightmap vectors are per-face in this generator, so give each
        # face its own texinfo copy below
        faces = bytearray()
        texinfo = []
        for f in self.faces:
            td, flags = self.texinfo[f['texinfo']]
            a, b = f['axes']
            texinfo.append(struct.pack('<8f8fii', a[0], a[1], a[2], 0, b[0], b[1], b[2], 0,
                                       a[0] / 16, a[1] / 16, a[2] / 16, 0, b[0] / 16, b[1] / 16, b[2] / 16, 0,
                                       flags, td))
            f['texinfo_out'] = len(texinfo) - 1
        side_texinfo = []
        for p, ti in self.sides:
            td, flags = self.texinfo[ti]
            texinfo.append(struct.pack('<8f8fii', *([0.0] * 16), flags, td))
            side_texinfo.append(len(texinfo) - 1)
        lumps[6] = b''.join(texinfo)
        for f in self.faces:
            faces += struct.pack('<HBBihhhh4BifiiiiiHHI',
                                 f['plane'], 0, 0, f['first'], f['num'], f['texinfo_out'], -1, 0,
                                 0, 255, 255, 255, f['lightofs'], 0.0,
                                 f['mins'][0], f['mins'][1], f['size'][0], f['size'][1], 0, 0, 0, 0)
        assert len(faces) == 56 * len(self.faces)
        lumps[7] = bytes(faces)
        lumps[8] = bytes(self.lighting)
        lumps[10] = b''.join(struct.pack('<ihh3h3hHHHHhh', 1, 0, 0, -4096, -4096, -4096, 4096, 4096, 4096,
                                         0, 0, fb, nb, -1, 0) for fb, nb in self.leafs)
        lumps[12] = b''.join(struct.pack('<HH', *e) for e in self.edges)
        lumps[13] = b''.join(struct.pack('<i', s) for s in self.surfedges)
        lumps[14] = b''.join(struct.pack('<9fiii', *mn, *mx, 0, 0, 0, node, ff, nf)
                             for mn, mx, node, ff, nf in self.models)
        lumps[17] = b''.join(struct.pack('<H', b) for b in self.leafbrushes)
        lumps[18] = b''.join(struct.pack('<iii', fs, ns, c) for fs, ns, c, _, _ in self.brushes)
        lumps[19] = b''.join(struct.pack('<HhhBB', p, side_texinfo[i], -1, 0, 0)
                             for i, (p, ti) in enumerate(self.sides))
        strdata = bytearray()
        table = []
        for n in self.names:
            table.append(len(strdata))
            strdata += n.encode() + b'\0'
        lumps[43] = bytes(strdata)
        lumps[44] = b''.join(struct.pack('<i', o) for o in table)
        lumps[40] = pakfile
        header_size = 8 + 64 * 16 + 4
        out = bytearray(header_size)
        out[0:4] = b'VBSP'
        struct.pack_into('<i', out, 4, 20)
        for i, data in enumerate(lumps):
            ofs = len(out)
            out += data
            while len(out) % 4:
                out += b'\0'
            version = 1 if i == 10 else 0
            struct.pack_into('<iiii', out, 8 + i * 16, ofs if data else 0, len(data), version, 0)
        return bytes(out)


SOLID, WINDOW, PLAYERCLIP = 0x1, 0x2, 0x10000
SURF_NODRAW, SURF_TRIGGER = 0x80, 0x40


def build_room(name, next_map):
    b = Bsp()
    wall = b.material('dev/test_wall')
    metal = b.material('dev/test_metal')
    floor = b.material('maps/%s/dev/test_floor_10_20_-30' % name)  # cubemap-style patch from the pakfile
    nodraw = b.material('tools/toolsnodraw', flags=SURF_NODRAW)
    trig = b.material('tools/toolstrigger', flags=SURF_TRIGGER | SURF_NODRAW)
    glass = b.material('dev/test_glass')
    door_tex = b.material('dev/test_door')

    world_brushes, world_faces = [], []

    def add(mn, mx, tex_fn, vis, contents=SOLID):
        bid, fids = b.box_brush(mn, mx, contents, tex_fn, vis)
        world_brushes.append(bid)
        world_faces.extend(fids)

    # Room interior: x -512..512, y -512..512, z 0..384 ; walls 16 thick.
    add((-528, -528, -16), (528, 528, 0), lambda k: floor if k == 'pz' else nodraw, {'pz'})
    add((-528, -528, 384), (528, 528, 400), lambda k: wall if k == 'nz' else nodraw, {'nz'})
    add((512, -512, 0), (528, 512, 384), lambda k: wall if k == 'nx' else nodraw, {'nx'})   # east (portalable)
    add((-528, -512, 0), (-512, 512, 384), lambda k: wall if k == 'px' else nodraw, {'px'})  # west (portalable)
    add((-512, 512, 0), (512, 528, 384), lambda k: metal if k == 'ny' else nodraw, {'ny'})  # north (no portals)
    # South wall with a doorway at x -64..64 (z 0..128) leading to a corridor.
    add((-512, -528, 0), (-64, -512, 384), lambda k: wall if k == 'py' else nodraw, {'py'})
    add((64, -528, 0), (512, -512, 384), lambda k: wall if k == 'py' else nodraw, {'py'})
    add((-64, -528, 128), (64, -512, 384), lambda k: wall if k == 'py' else nodraw, {'py', 'nz'})
    # Corridor beyond the door: y -800..-528
    add((-80, -800, 0), (-64, -528, 128), lambda k: wall, {'px'})
    add((64, -800, 0), (80, -528, 128), lambda k: wall, {'nx'})
    add((-80, -816, 0), (80, -800, 128), lambda k: wall, {'py'})
    add((-80, -800, 128), (80, -528, 144), lambda k: wall, {'nz'})
    add((-80, -800, -16), (80, -528, 0), lambda k: floor, {'pz'})
    # A glass pane (window contents: blocks the player and portal shots).
    add((200, 100, 0), (204, 300, 128), lambda k: glass, {'px', 'nx'}, WINDOW)
    # A step to climb (16 units high).
    add((-300, 200, 0), (-200, 300, 16), lambda k: wall, {'pz', 'px', 'nx', 'py', 'ny'})

    b.add_model(world_brushes, world_faces, (-528, -816, -16), (528, 528, 400))

    # *1: door in the doorway (moves up 128)
    did, dfaces = b.box_brush((-64, -524, 0), (64, -516, 128), SOLID, lambda k: door_tex, {'py', 'ny'})
    b.add_model([did], dfaces, (-64, -524, 0), (64, -516, 128))
    # *2: trigger_once near the start
    tid, _ = b.box_brush((-64, 300, 0), (64, 420, 128), SOLID, lambda k: trig, set())
    b.add_model([tid], [], (-64, 300, 0), (64, 420, 128))
    # *3: trigger_changelevel at the end of the corridor
    cid, _ = b.box_brush((-64, -800, 0), (64, -760, 128), SOLID, lambda k: trig, set())
    b.add_model([cid], [], (-64, -800, 0), (64, -760, 128))

    ents = [
        {'classname': 'worldspawn'},
        {'classname': 'info_player_start', 'origin': '0 400 1', 'angles': '0 -90 0'},
        {'classname': 'logic_auto', 'OnMapSpawn': 'start_relay,Trigger,,0,-1'},
        {'classname': 'logic_relay', 'targetname': 'start_relay', 'OnTrigger': 'hello_text,Display,,0.1,-1'},
        {'classname': 'game_text', 'targetname': 'hello_text', 'message': 'Test chamber loaded', 'holdtime': '2'},
        {'classname': 'trigger_once', 'model': '*2', 'spawnflags': '1',
         'OnTrigger': 'visits,Add,1,0,-1'},
        {'classname': 'math_counter', 'targetname': 'visits', 'max': '1',
         'OnHitMax': 'visit_flag,SetValue,1,0,-1'},
        {'classname': 'logic_branch', 'targetname': 'visit_flag'},
        {'classname': 'func_door', 'targetname': 'exit_door', 'model': '*1', 'movedir': '-90 0 0',
         'speed': '400', 'lip': '8', 'OnFullyOpen': 'door_open_flag,SetValue,1,0,-1'},
        {'classname': 'logic_branch', 'targetname': 'door_open_flag'},
        {'classname': 'prop_floor_button', 'origin': '300 -300 0',
         'OnPressed': 'exit_door,Open,,0,-1', 'OnUnPressed': 'exit_door,Close,,1,-1'},
        {'classname': 'prop_weighted_cube', 'targetname': 'cube1', 'origin': '-300 -300 17'},
        {'classname': 'weapon_portalgun', 'origin': '0 330 1', 'CanFirePortal1': '1', 'CanFirePortal2': '1'},
        {'classname': 'trigger_changelevel', 'model': '*3', 'map': next_map, 'landmark': 'lm'},
        {'classname': 'info_landmark', 'targetname': 'lm', 'origin': '0 -780 0'},
    ]
    text = ''
    for e in ents:
        text += '{\n' + ''.join('"%s" "%s"\n' % kv for kv in e.items()) + '}\n'

    pak = io.BytesIO()
    with zipfile.ZipFile(pak, 'w', zipfile.ZIP_STORED) as z:
        z.writestr('materials/maps/%s/dev/test_floor_10_20_-30.vmt' % name,
                   'patch\n{\n\tinclude "materials/dev/test_floor.vmt"\n\tinsert\n\t{\n\t\t"$envmap" "x"\n\t}\n}\n')
    return b.build(text, pak.getvalue())


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(1)
    root = os.path.join(sys.argv[1], 'testgame')
    os.makedirs(os.path.join(root, 'materials', 'dev'), exist_ok=True)
    vpk_files = {
        'maps/test_room.bsp': build_room('test_room', 'test_room2'),
        'maps/test_room2.bsp': build_room('test_room2', 'test_room'),
        'materials/dev/test_wall.vmt': b'"LightmappedGeneric"\n{\n\t"$basetexture" "dev/test_wall"\n}\n',
        'materials/dev/test_wall.vtf': make_vtf(tile_pattern((200, 200, 205), (120, 120, 130)), 64),
        'materials/dev/test_metal.vmt': b'LightmappedGeneric\n{\n\t$basetexture "dev/test_metal"\n\t%noportal 1\n}\n',
        'materials/dev/test_metal.vtf': make_vtf(tile_pattern((70, 75, 80), (40, 40, 45)), 64),
        'materials/dev/test_floor.vmt': b'"LightmappedGeneric" { "$basetexture" "dev/test_floor" }',
        'materials/dev/test_door.vmt': b'"LightmappedGeneric" { "$basetexture" "dev/test_door" }',
    }
    write_vpk(os.path.join(root, 'test_pak'), vpk_files)
    # Loose files (to exercise the folder search path too)
    with open(os.path.join(root, 'materials', 'dev', 'test_floor.vtf'), 'wb') as fh:
        fh.write(make_vtf(tile_pattern((150, 140, 120), (90, 80, 70)), 128))
    with open(os.path.join(root, 'materials', 'dev', 'test_glass.vmt'), 'w') as fh:
        fh.write('"UnlitGeneric"\n{\n\t"$basetexture" "dev/test_glass"\n\t"$translucent" "1"\n}\n')
    with open(os.path.join(root, 'materials', 'dev', 'test_glass.vtf'), 'wb') as fh:
        fh.write(make_vtf(lambda x, y, s: (150, 200, 230, 100), 16, fmt='rgba'))
    # dev/test_door.vtf is deliberately missing: the converter must use a placeholder.
    print('wrote', root)


if __name__ == '__main__':
    main()
