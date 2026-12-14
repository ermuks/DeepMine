"""Offline preview of a character clip: forward kinematics of Player.prefab with the clip's editor curves, drawn
nearest-neighbour from the part sprites. Not the game's renderer (no outline, no pixel snapping); good enough to judge
poses, timing and inertia. Usage from Python: frames(clip, times, tool) -> list of RGB images.
"""
import glob
import math
import os
import re
import sys

ROOT = 'D:/Unity Sources/100K/Assets/DeepMinePrototype'
sys.path.insert(0, 'D:/Unity Sources/100K/Tools/Overhaul')
from pngtool import read_png  # noqa: E402

_guid = None
_sprite_cache = {}


def guid_map():
    global _guid
    if _guid is None:
        _guid = {}
        for meta in glob.glob(ROOT + '/Art/**/*.png.meta', recursive=True):
            g = re.search(r'guid: (\w+)', open(meta, encoding='utf-8').read()).group(1)
            _guid[g] = meta[:-5]
    return _guid


def sprite(png):
    if png in _sprite_cache:
        return _sprite_cache[png]
    w, h, bpp, buf = read_png(png)
    px = [(buf[i], buf[i + 1], buf[i + 2], buf[i + 3] if bpp == 4 else 255) for i in range(0, w * h * bpp, bpp)]
    meta = open(png + '.meta', encoding='utf-8').read()
    ppu = float(re.search(r'spritePixelsToUnits: (\S+)', meta).group(1))
    align = int(re.search(r'\n  alignment: (\S+)', meta).group(1))
    pv = re.search(r'\n  spritePivot: \{x: (\S+), y: (\S+)\}', meta)
    if align == 9 and pv:
        pivot = (float(pv.group(1)), float(pv.group(2)))
    else:
        pivot = {0: (0.5, 0.5), 7: (0.5, 0.0), 1: (0, 1), 2: (0.5, 1), 3: (1, 1), 4: (0, 0.5), 5: (1, 0.5), 6: (0, 0), 8: (1, 0)}.get(align, (0.5, 0.5))
    _sprite_cache[png] = (w, h, px, ppu, pivot)
    return _sprite_cache[png]


class Node:
    def __init__(self, name):
        self.name, self.pos, self.rot, self.scale, self.parent, self.sprite, self.order, self.path = name, [0, 0, 0], 0.0, [1, 1, 1], None, None, 0, ''


def load_prefab(name='Player'):
    s = open(ROOT + '/Prefabs/Characters/' + name + '.prefab', encoding='utf-8').read()
    docs = re.split(r'\n--- ', s)
    go_name, tr, srs = {}, {}, {}
    for d in docs:
        m = re.match(r'!u!(\d+) &(\d+)', d)
        if not m:
            continue
        kind, fid = m.group(1), m.group(2)
        if kind == '1':
            go_name[fid] = re.search(r'm_Name: (.*)', d).group(1)
        elif kind == '4':
            q = re.search(r'm_LocalRotation: \{x: (\S+), y: (\S+), z: (\S+), w: (\S+)\}', d)
            p = re.search(r'm_LocalPosition: \{x: (\S+), y: (\S+), z: (\S+)\}', d)
            sc = re.search(r'm_LocalScale: \{x: (\S+), y: (\S+), z: (\S+)\}', d)
            go = re.search(r'm_GameObject: \{fileID: (\d+)\}', d).group(1)
            fa = re.search(r'm_Father: \{fileID: (\d+)\}', d).group(1)
            z, w = float(q.group(3)), float(q.group(4))
            tr[fid] = (go, [float(p.group(i)) for i in (1, 2, 3)], math.degrees(2 * math.atan2(z, w)), [float(sc.group(i)) for i in (1, 2, 3)], fa)
        elif kind == '212':
            go = re.search(r'm_GameObject: \{fileID: (\d+)\}', d).group(1)
            sp = re.search(r'm_Sprite: \{fileID: \S+, guid: (\w+)', d)
            order = int(re.search(r'm_SortingOrder: (-?\d+)', d).group(1))
            flip = re.search(r'm_FlipX: (\d)', d)
            srs.setdefault(go, []).append((sp.group(1) if sp else None, order, flip and flip.group(1) == '1'))
    nodes = {}
    for fid, (go, p, r, sc, fa) in tr.items():
        n = Node(go_name[go])
        n.pos, n.rot, n.scale = p, r, sc
        n.fid, n.father = fid, fa
        n.renderers = srs.get(go, [])
        nodes[fid] = n
    for n in nodes.values():
        n.parent = nodes.get(n.father)
    for n in nodes.values():
        parts, q = [], n
        while q.parent is not None:
            parts.append(q.name)
            q = q.parent
        n.path = '/'.join(reversed(parts))
    return list(nodes.values())


TOOLS = {'Pickaxe': None, 'Drill': 'Tools/Drill.png', 'PowerDrill': 'Tools/PowerDrill.png', 'LaserCutter': 'Tools/LaserCutter.png',
         'MiningCharge': 'Tools/CartoonMiningCharge.png', 'Shovel': 'Tools/Shovel.png'}


def pose(nodes, clip, t):
    """World 2D transform (x, y, angle, sx, sy) of every node at time t."""
    local = {}
    for n in nodes:
        p = list(n.pos)
        r = n.rot
        sc = list(n.scale)
        for c in clip.curves if clip else []:
            if c.path != n.path:
                continue
            v = c.eval(t)
            if c.attr == 'localEulerAnglesRaw.z':
                r = v
            elif c.attr.startswith('m_LocalPosition.'):
                p['xyz'.index(c.attr[-1])] = v
            elif c.attr.startswith('m_LocalScale.'):
                sc['xyz'.index(c.attr[-1])] = v
        local[n.fid] = (p, r, sc)
    world = {}

    def w(n):
        if n.fid in world:
            return world[n.fid]
        p, r, sc = local[n.fid]
        if n.parent is None:
            res = (p[0], p[1], r, sc[0], sc[1])
        else:
            px, py, pr, psx, psy = w(n.parent)
            lx, ly = p[0] * psx, p[1] * psy
            a = math.radians(pr)
            res = (px + lx * math.cos(a) - ly * math.sin(a), py + lx * math.sin(a) + ly * math.cos(a), pr + r, psx * sc[0], psy * sc[1])
        world[n.fid] = res
        return res
    for n in nodes:
        w(n)
    return world


def tool_behind(clip, t):
    if not clip:
        return False
    for c in clip.curves:
        if c.attr == 'toolBehindKey':
            return c.eval(t) > 0.5
    return False


def draw(nodes, clip, t, tool='Pickaxe', W=160, H=200, scale=1.0, ox=None, oy=None, bg=(58, 60, 66)):
    img = [bg] * (W * H)
    world = pose(nodes, clip, t)
    gm = guid_map()
    items = []
    behind = tool_behind(clip, t)
    for n in nodes:
        for (g, order, flip) in n.renderers:
            png = gm.get(g) if g else None
            if n.name == 'Pickaxe':
                if TOOLS.get(tool):
                    png = ROOT + '/Art/' + TOOLS[tool]
                if behind:
                    order = 100
            if not png or not os.path.exists(png):
                continue
            if order < -1000:
                continue
            items.append((order, n, png, flip))
    items.sort(key=lambda x: x[0])
    ppx = 100.0 * scale  # screen pixels per world unit
    cx = W / 2 if ox is None else ox
    cy = H - 12 if oy is None else oy
    for order, n, png, flip in items:
        sw, sh, px, ppu, (pvx, pvy) = sprite(png)
        x0, y0, ang, sx, sy = world[n.fid]
        a = math.radians(ang)
        ca, sa = math.cos(a), math.sin(a)
        k = ppx / ppu
        # bounding box in screen space
        corners = []
        for u, v in ((0, 0), (sw, 0), (0, sh), (sw, sh)):
            lx = (u - pvx * sw) / ppu * sx
            ly = (v - pvy * sh) / ppu * sy
            wx = x0 + lx * ca - ly * sa
            wy = y0 + lx * sa + ly * ca
            corners.append((cx + wx * ppx, cy - wy * ppx))
        xs = [c[0] for c in corners]
        ys = [c[1] for c in corners]
        for Y in range(max(0, int(min(ys)) - 1), min(H, int(max(ys)) + 2)):
            for X in range(max(0, int(min(xs)) - 1), min(W, int(max(xs)) + 2)):
                wx = (X + 0.5 - cx) / ppx - x0
                wy = (cy - (Y + 0.5)) / ppx - y0
                lx = (wx * ca + wy * sa) / sx
                ly = (-wx * sa + wy * ca) / sy
                u = lx * ppu + pvx * sw
                v = ly * ppu + pvy * sh
                if flip:
                    u = sw - u
                iu, iv = int(math.floor(u)), int(math.floor(v))
                if 0 <= iu < sw and 0 <= iv < sh:
                    r, g, b, al = px[(sh - 1 - iv) * sw + iu]
                    if al > 127:
                        img[Y * W + X] = (r, g, b)
    return img


def sheet(path, cells, cols, W, H, labels=None):
    """cells: list of RGB lists W*H; writes one PNG grid."""
    sys.path.insert(0, 'D:/Unity Sources/100K/Tools/Overhaul')
    from pngtool import write_png
    rows = (len(cells) + cols - 1) // cols
    SW, SH = W * cols, H * rows
    buf = bytearray(SW * SH * 3)
    for i, c in enumerate(cells):
        ox, oy = (i % cols) * W, (i // cols) * H
        for y in range(H):
            for x in range(W):
                r, g, b = c[y * W + x]
                if x == W - 1 or y == H - 1:
                    r, g, b = 30, 30, 30
                j = ((oy + y) * SW + ox + x) * 3
                buf[j], buf[j + 1], buf[j + 2] = r, g, b
    write_png(path, SW, SH, buf)
