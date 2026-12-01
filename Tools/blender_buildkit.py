# Vegas Nights - building kit for Blender 5.x (headless): real 3D storefronts, window bays, roof / wall extras and the
# interior-mapping atlas. The modules sit on the flat facade walls near the player (grid: bays of 4.0 x 3.6 m, shop band 4.5 m).
#   Blender -b --factory-startup --disable-autoexec --python blender_buildkit.py -- <out_dir> <preview_dir> [steps] [only]
# steps (comma list, default = all): shops, wins, ext, curtains, atlas, atlasjoin, json, verify, sheets, l1sheet, winsheet, extsheet, beauty
# only: comma list of module names (shop_03,win_02,...) that limits shops / wins / ext / sheets
# Conventions: 1 unit = 1 m, +Z up, outside is -Y, wall plane y = 0, one-sided faces, materials by name, UV 1 unit = 1 m.
# Geometry is written directly (chamfers included) and then gets weighted normals; every key part is also written, without
# chamfers, into the `_L1` mesh of the storefront.
import bpy, bmesh, math, os, sys, time, json, random
import numpy as np
from contextlib import contextmanager
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
STEPS = argv[2].split(',') if len(argv) > 2 and argv[2] else ['shops', 'wins', 'ext', 'curtains', 'atlas', 'atlasjoin', 'json', 'verify', 'sheets', 'l1sheet', 'winsheet', 'extsheet', 'beauty']
ONLY = set(argv[3].split(',')) if len(argv) > 3 and argv[3] else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time()
def log(*a): print('[KIT %6.1fs]' % (time.time() - T0), *a, flush=True)
def rad(d): return math.radians(d)
PI2 = 2 * math.pi

# ------------------------------------------------------------------ materials
KIT_MATS = {
    # name: (colour, metallic, roughness, emission strength)
    'StoneLight': ((.64, .58, .48), 0, .55, 0), 'StoneDark': ((.055, .052, .052), 0, .22, 0), 'Stucco': ((.74, .63, .48), 0, .85, 0),
    'Brick': ((.33, .13, .085), 0, .85, 0), 'Concrete': ((.42, .41, .39), 0, .8, 0),
    'Alu': ((.60, .61, .62), .9, .38, 0), 'AluDark': ((.05, .052, .056), .6, .4, 0), 'Bronze': ((.22, .13, .07), 1, .35, 0),
    'Brass': ((.78, .55, .22), 1, .22, 0), 'Chrome': ((.9, .9, .92), 1, .07, 0), 'Steel': ((.50, .51, .53), 1, .42, 0),
    'Glass': ((.75, .85, .84), 0, .02, 0), 'GlassDark': ((.03, .04, .045), 0, .03, 0), 'GlassFrost': ((.80, .84, .85), 0, .45, 0),
    'Wood': ((.38, .21, .10), 0, .45, 0), 'WoodDark': ((.105, .052, .028), 0, .38, 0), 'Tile': ((.66, .63, .58), 0, .22, 0),
    'Carpet': ((.14, .03, .045), 0, .95, 0), 'PaintWhite': ((.80, .79, .76), 0, .4, 0), 'PaintBlack': ((.018, .018, .02), 0, .38, 0),
    'PaintRed': ((.42, .025, .025), 0, .35, 0), 'PaintGreen': ((.03, .16, .07), 0, .38, 0), 'PaintBlue': ((.025, .10, .30), 0, .38, 0),
    'Fabric': ((.70, .64, .53), 0, .92, 0), 'FabricRed': ((.36, .02, .03), 0, .92, 0),
    'LightPanel': ((1, .96, .90), 0, .4, 5.0), 'LightWarm': ((1, .66, .30), 0, .4, 9.0),
    'NeonPink': ((1, .08, .42), 0, .3, 14.0), 'NeonBlue': ((.08, .38, 1), 0, .3, 14.0), 'Screen': ((.16, .42, .95), 0, .2, 2.2),
    'Plant': ((.055, .16, .035), 0, .6, 0), 'Rubber': ((.02, .02, .02), 0, .9, 0), 'Plastic': ((.58, .58, .58), 0, .4, 0),
    'Paper': ((.80, .77, .69), 0, .9, 0),
}

def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for name, (col, metal, rough, emit) in KIT_MATS.items():
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*col, 1.0); m.metallic = metal; m.roughness = rough
        try: m.use_nodes = True
        except Exception: pass
        b = m.node_tree.nodes.get('Principled BSDF')
        b.inputs['Base Color'].default_value = (*col, 1); b.inputs['Metallic'].default_value = metal; b.inputs['Roughness'].default_value = rough
        if emit:
            b.inputs['Emission Color'].default_value = (*col, 1); b.inputs['Emission Strength'].default_value = emit
        if name == 'Glass': b.inputs['Alpha'].default_value = .18

# ------------------------------------------------------------------ mesh builder
FACES = {'l': (0, -1), 'r': (0, 1), 'f': (1, -1), 'b': (1, 1), 'd': (2, -1), 't': (2, 1)}
BYAX = {v: k for k, v in FACES.items()}

def _cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def _sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def _dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def _nrm(pts):
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    return n

class KB:
    """Writes faces straight into lists. `lo` is the optional low-detail mesh that parts called with lo=... are copied to."""
    def __init__(s, lo=None):
        s.V, s.F, s.M, s.R = [], [], [], []      # vertices, faces, material names, 'round' flags
        s.T = [Matrix.Identity(4)]
        s.lo = lo; s.meta = {}
        if lo: lo.T = s.T
    @contextmanager
    def at(s, x=0, y=0, z=0, rz=0, rx=0, ry=0, sx=1, sy=1, sz=1):
        m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(ry, 4, 'Y') @ Matrix.Rotation(rx, 4, 'X') @ Matrix.Diagonal((sx, sy, sz, 1))
        s.T.append(s.T[-1] @ m)
        try: yield s
        finally: s.T.pop()
    @contextmanager
    def nolo(s):
        l, s.lo = s.lo, None
        try: yield s
        finally: s.lo = l
    def tris(s): return sum(len(f) - 2 for f in s.F)
    def add(s, vs, fs, mat, rd=0):
        T = s.T[-1]; n = len(s.V); flip = T.determinant() < 0
        for v in vs:
            w = T @ Vector(v); s.V.append((w.x, w.y, w.z))
        for f in fs:
            g = [n + i for i in f]
            if flip: g.reverse()
            s.F.append(g); s.M.append(mat); s.R.append(rd)
    # -- flat panels (one-sided)
    def quad(s, a, b, c, d, mat, two=False, lo=False):
        s.add([a, b, c, d], [(0, 1, 2, 3)], mat)
        if two: s.add([a, b, c, d], [(3, 2, 1, 0)], mat)
        if lo and s.lo: s.lo.quad(a, b, c, d, mat, two)
    def pf(s, x0, x1, z0, z1, y, mat, lo=False): s.quad((x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1), mat, lo=lo)      # faces -Y
    def pb(s, x0, x1, z0, z1, y, mat, lo=False): s.quad((x1, y, z0), (x0, y, z0), (x0, y, z1), (x1, y, z1), mat, lo=lo)      # faces +Y
    def pu(s, x0, x1, y0, y1, z, mat, lo=False): s.quad((x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z), mat, lo=lo)      # faces +Z
    def pd(s, x0, x1, y0, y1, z, mat, lo=False): s.quad((x0, y1, z), (x1, y1, z), (x1, y0, z), (x0, y0, z), mat, lo=lo)      # faces -Z
    def pr(s, x, y0, y1, z0, z1, mat, lo=False): s.quad((x, y0, z0), (x, y1, z0), (x, y1, z1), (x, y0, z1), mat, lo=lo)      # faces +X
    def pl(s, x, y0, y1, z0, z1, mat, lo=False): s.quad((x, y1, z0), (x, y0, z0), (x, y0, z1), (x, y1, z1), mat, lo=lo)      # faces -X
    # -- box with optional chamfers; skip = faces left out (l r f b d t), ed = only chamfer the edges that touch these faces
    def box(s, x0, x1, y0, y1, z0, z1, mat, bv=0.0, skip='', ed=None, lo=False):
        if x1 < x0: x0, x1 = x1, x0
        if y1 < y0: y0, y1 = y1, y0
        if z1 < z0: z0, z1 = z1, z0
        L, H = (x0, y0, z0), (x1, y1, z1)
        pres = [c for c in 'lrfbdt' if c not in skip]
        bv = min(bv, .45 * min(x1 - x0, y1 - y0, z1 - z0))
        def ch(f, g): return bv > 0 and f in pres and g in pres and (ed is None or (f not in ed[1:] and g not in ed[1:] if ed[0] == '!' else f in ed or g in ed))
        P, vs, fs = {}, [], []
        def vid(f, c):
            a = FACES[f][0]; p = [0, 0, 0]
            for ax in range(3):
                p[ax] = H[ax] if c[ax] > 0 else L[ax]
                if ax != a and ch(f, BYAX[(ax, c[ax])]): p[ax] -= c[ax] * bv
            key = tuple(round(q, 6) for q in p)
            if key not in P: P[key] = len(vs); vs.append(tuple(p))
            return P[key]
        def put(ids, d):
            ids = list(dict.fromkeys(ids))
            if len(ids) < 3: return
            if _dot(_nrm([vs[i] for i in ids]), d) < 0: ids.reverse()
            fs.append(ids)
        for f in pres:
            a, sa = FACES[f]; b, c = (a + 1) % 3, (a + 2) % 3; ids = []
            for (u, w) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                co = [0, 0, 0]; co[a] = sa; co[b] = u; co[c] = w; ids.append(vid(f, tuple(co)))
            d = [0, 0, 0]; d[a] = sa; put(ids, d)
        if bv > 0:
            for i in range(6):
                for j in range(i + 1, 6):
                    f, g = 'lrfbdt'[i], 'lrfbdt'[j]
                    (a, sa), (b, sb) = FACES[f], FACES[g]
                    if a == b or not ch(f, g): continue
                    c = 3 - a - b; co1 = [0, 0, 0]; co1[a] = sa; co1[b] = sb; co2 = list(co1); co1[c] = -1; co2[c] = 1
                    co1, co2 = tuple(co1), tuple(co2); d = [0, 0, 0]; d[a] = sa; d[b] = sb
                    put([vid(f, co1), vid(f, co2), vid(g, co2), vid(g, co1)], d)
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        fgh = [BYAX[(0, sx)], BYAX[(1, sy)], BYAX[(2, sz)]]
                        if all(f in pres for f in fgh): put([vid(f, (sx, sy, sz)) for f in fgh], (sx, sy, sz))
        s.add(vs, fs, mat)
        if lo and s.lo: s.lo.box(x0, x1, y0, y1, z0, z1, mat, skip=skip if lo is True else lo)
    # -- extrusion of a 2D profile: axis 'x': (y, z), 'y': (x, z), 'z': (x, y). Open profiles: outside is to the right of the travel direction
    def prism(s, prof, axis, a0, a1, mat, caps=True, closed=True, lo=False):
        prof = list(prof); sg = -1 if axis == 'y' else 1
        if closed:
            ar = sum(prof[i][0] * prof[(i + 1) % len(prof)][1] - prof[(i + 1) % len(prof)][0] * prof[i][1] for i in range(len(prof)))
            if ar * sg < 0: prof.reverse()
        elif sg < 0: prof.reverse()
        if a1 < a0: a0, a1 = a1, a0
        f3 = {'x': lambda p, t: (t, p[0], p[1]), 'y': lambda p, t: (p[0], t, p[1]), 'z': lambda p, t: (p[0], p[1], t)}[axis]
        n = len(prof); vs = [f3(p, a0) for p in prof] + [f3(p, a1) for p in prof]; fs = []
        for i in range(n if closed else n - 1):
            j = (i + 1) % n; fs.append((i, j, n + j, n + i))
        s.add(vs, fs, mat)
        if caps:
            s.add([f3(p, a0) for p in prof], [tuple(reversed(range(n)))], mat)
            s.add([f3(p, a1) for p in prof], [tuple(range(n))], mat)
        if lo and s.lo: s.lo.prism(prof if lo is True else lo, axis, a0, a1, mat, caps=False, closed=closed)
    # -- bars with chamfered front edges (no back): vertical and horizontal
    def vbar(s, x, w, z0, z1, yf, yb, mat, c=.006, lo=False, ends=''):
        l, r = x - w / 2, x + w / 2; c = min(c, w * .3)
        s.prism([(l, yb), (l, yf + c), (l + c, yf), (r - c, yf), (r, yf + c), (r, yb)], 'z', z0, z1, mat, caps=False, closed=False)
        if 't' in ends: s.add([(l, yb, z1), (l, yf + c, z1), (l + c, yf, z1), (r - c, yf, z1), (r, yf + c, z1), (r, yb, z1)], [(0, 1, 2, 3, 4, 5)], mat)
        if lo and s.lo: s.lo.prism([(l, yb), (l, yf), (r, yf), (r, yb)], 'z', z0, z1, mat, caps=False, closed=False) if lo != 'f' else s.lo.pf(l, r, z0, z1, yf, mat)
    def hbar(s, x0, x1, z, h, yf, yb, mat, c=.006, lo=False):
        b, t = z - h / 2, z + h / 2; c = min(c, h * .3)
        s.prism([(yb, t), (yf + c, t), (yf, t - c), (yf, b + c), (yf + c, b), (yb, b)], 'x', x0, x1, mat, caps=False, closed=False)
        if lo and s.lo: s.lo.prism([(yb, t), (yf, t), (yf, b), (yb, b)], 'x', x0, x1, mat, caps=False, closed=False) if lo != 'f' else s.lo.pf(x0, x1, b, t, yf, mat)
    # -- profile swept round a rectangle in the XZ plane (mitred): profile points (inset, y), from outer back to inner back
    def rsweep(s, x0, x1, z0, z1, prof, mat):
        vs, fs = [], []
        for (ins, y) in prof: vs += [(x0 + ins, y, z0 + ins), (x1 - ins, y, z0 + ins), (x1 - ins, y, z1 - ins), (x0 + ins, y, z1 - ins)]
        for p in range(len(prof) - 1):
            for i in range(4):
                j = (i + 1) % 4; fs.append((p * 4 + i, p * 4 + j, (p + 1) * 4 + j, (p + 1) * 4 + i))
        s.add(vs, fs, mat)
    def frame(s, x0, x1, z0, z1, yf, yb, w, mat, c=.006, outer=True, lo=False):
        s.rsweep(x0, x1, z0, z1, ([(0, yb), (0, yf + c), (c, yf)] if outer else [(0, yf)]) + [(w - c, yf), (w, yf + c), (w, yb)], mat)
        if lo and s.lo: s.lo.rsweep(x0, x1, z0, z1, [(0, yf), (w, yf), (w, yb)] if lo is True else [(0, yf), (w, yf)], mat)
    # -- round parts
    def cyl(s, p0, p1, r, n=8, mat='Steel', caps=True, r2=None, rot=0.0):
        r2 = r if r2 is None else r2
        a = Vector(p0); b = Vector(p1); d = (b - a).normalized()
        u = d.orthogonal().normalized(); w = d.cross(u); vs, fs = [], []
        if abs(d.z) > .99: u = Vector((1, 0, 0)); w = d.cross(u)
        for (c, rr) in ((a, r), (b, r2)):
            for i in range(n):
                t = PI2 * i / n + rot; vs.append(tuple(c + (u * math.cos(t) + w * math.sin(t)) * rr))
        for i in range(n):
            j = (i + 1) % n; fs.append((i, j, n + j, n + i))
        s.add(vs, fs, mat, 1)
        if caps:
            if caps in (True, 'a'): s.add(vs[:n], [tuple(reversed(range(n)))], mat)
            if caps in (True, 'b'): s.add(vs[n:], [tuple(range(n))], mat)
    def tube(s, pts, r, n=6, mat='Steel', caps=True):
        P = [Vector(p) for p in pts]; m = len(P); ring = []; u = None; vs, fs = [], []
        for i in range(m):
            t = ((P[i] - P[i - 1]).normalized() if i else Vector()) + ((P[i + 1] - P[i]).normalized() if i < m - 1 else Vector())
            t.normalize()
            if u is None: u = t.orthogonal().normalized()
            u = (u - t * u.dot(t)).normalized(); w = t.cross(u)
            k = 1.0
            if 0 < i < m - 1:
                cs = max(.5, (P[i] - P[i - 1]).normalized().dot(t)); k = 1 / cs
            for j in range(n):
                a = PI2 * j / n; vs.append(tuple(P[i] + (u * math.cos(a) + w * math.sin(a)) * r * (k if n <= 6 else 1)))
        for i in range(m - 1):
            for j in range(n):
                q = (j + 1) % n; fs.append((i * n + j, i * n + q, (i + 1) * n + q, (i + 1) * n + j))
        s.add(vs, fs, mat, 1)
        if caps:
            s.add(vs[:n], [tuple(reversed(range(n)))], mat); s.add(vs[-n:], [tuple(range(n))], mat)
    def lathe(s, prof, n, mat, x=0, y=0, z=0, sx=1.0, sy=1.0, rot=0.0):
        """Surface of revolution round Z; profile (r, z) from the bottom, outside to the right of travel."""
        vs, fs, rows = [], [], []
        for (r, h) in prof:
            if r < 1e-6: rows.append([len(vs)] * n); vs.append((x, y, z + h))
            else:
                rows.append(list(range(len(vs), len(vs) + n)))
                for i in range(n):
                    a = PI2 * i / n + rot; vs.append((x + r * sx * math.cos(a), y + r * sy * math.sin(a), z + h))
        for p in range(len(prof) - 1):
            for i in range(n):
                j = (i + 1) % n; q = list(dict.fromkeys((rows[p][i], rows[p][j], rows[p + 1][j], rows[p + 1][i])))
                if len(q) > 2: fs.append(q)
        s.add(vs, fs, mat, 1)
    def hlathe(s, prof, n, mat, x=0, y=0, z=0):
        """Front half (towards -Y) of a surface of revolution: goods on a shelf."""
        vs, fs = [], []
        for (r, h) in prof:
            for i in range(n + 1):
                a = math.pi + math.pi * i / n; vs.append((x + r * math.cos(a), y + r * math.sin(a), z + h))
        w = n + 1
        for p in range(len(prof) - 1):
            for i in range(n): fs.append((p * w + i, p * w + i + 1, (p + 1) * w + i + 1, (p + 1) * w + i))
        s.add(vs, fs, mat, 1)
    def bulb(s, x, y, z, r, mat, d='f', h=1.0):
        """Four-sided stud light on a surface that faces -Y (f) or -Z (d)."""
        if d == 'f': v = [(x - r, y, z - r), (x + r, y, z - r), (x + r, y, z + r), (x - r, y, z + r), (x, y - r * h, z)]
        else: v = [(x - r, y + r, z), (x + r, y + r, z), (x + r, y - r, z), (x - r, y - r, z), (x, y, z - r * h)]
        s.add(v, [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], mat)
    def ball(s, x, y, z, r, mat, n=8, m=4, sz=1.0):
        s.lathe([(0 if i in (0, m) else r * math.sin(math.pi * i / m), -r * sz * math.cos(math.pi * i / m)) for i in range(m + 1)], n, mat, x, y, z)
    def octa(s, x, y, z, r, mat):
        s.add([(x + r, y, z), (x, y + r, z), (x - r, y, z), (x, y - r, z), (x, y, z + r), (x, y, z - r)],
              [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)], mat)
    def disc(s, x, y, z, r, mat, n=10, up=False):
        vs = [(x + r * math.cos(PI2 * i / n), y + r * math.sin(PI2 * i / n), z) for i in range(n)]
        s.add(vs, [tuple(range(n)) if up else tuple(reversed(range(n)))], mat)
    def discf(s, x, y, z, r, mat, n=10):     # disc that faces -Y
        s.add([(x + r * math.cos(PI2 * i / n), y, z + r * math.sin(PI2 * i / n)) for i in range(n)], [tuple(range(n))], mat)
    def torus(s, x, y, z, R, r, mat, n=16, m=5, sx=1.0, sy=1.0):
        vs, fs = [], []
        for i in range(n):
            a = PI2 * i / n
            for j in range(m):
                b = PI2 * j / m; vs.append((x + (R + r * math.cos(b)) * math.cos(a) * sx, y + (R + r * math.cos(b)) * math.sin(a) * sy, z + r * math.sin(b)))
        for i in range(n):
            for j in range(m): fs.append((i * m + j, ((i + 1) % n) * m + j, ((i + 1) % n) * m + (j + 1) % m, i * m + (j + 1) % m))
        s.add(vs, fs, mat, 1)
    def loft(s, secs, n, mat, caps=True):
        """secs: (z, cx, cy, rx, ry) ellipses from the bottom up"""
        vs, fs = [], []
        for (z, cx, cy, rx, ry) in secs:
            for i in range(n):
                a = PI2 * i / n; vs.append((cx + rx * math.cos(a), cy + ry * math.sin(a), z))
        for p in range(len(secs) - 1):
            for i in range(n):
                j = (i + 1) % n; fs.append((p * n + i, p * n + j, (p + 1) * n + j, (p + 1) * n + i))
        s.add(vs, fs, mat, 1)
        if caps:
            s.add(vs[:n], [tuple(reversed(range(n)))], mat); s.add(vs[-n:], [tuple(range(n))], mat)

def make_object(name, kb, link=True):
    """Mesh object with material slots, box-projected metre UVs, weighted normals; edges are sharp above 50 degrees (66 on round parts)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata(kb.V, [], kb.F)
    used = list(dict.fromkeys(kb.M))
    for m in used: me.materials.append(bpy.data.materials[m])
    idx = {m: i for i, m in enumerate(used)}
    me.polygons.foreach_set('material_index', [idx[m] for m in kb.M])
    bm = bmesh.new(); bm.from_mesh(me); rl = bm.faces.layers.int.new('rd')
    for f, q in zip(bm.faces, kb.R): f[rl] = q
    bad = [f for f in bm.faces if f.calc_area() < 1e-9]
    if bad: bmesh.ops.delete(bm, geom=bad, context='FACES')
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method='BEAUTY', ngon_method='EAR_CLIP')
    uv = bm.loops.layers.uv.new('UVMap')
    for f in bm.faces:
        f.smooth = True; n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]) + (1e-4 if i == 1 else 0))
        for l in f.loops:
            c = l.vert.co
            if ax == 0: l[uv].uv = (c.y if n.x > 0 else -c.y, c.z)
            elif ax == 1: l[uv].uv = (c.x if n.y < 0 else -c.x, c.z)
            else: l[uv].uv = (c.x, c.y if n.z > 0 else -c.y)
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(3.2) < (rad(66) if e.link_faces[0][rl] and e.link_faces[1][rl] else rad(50))
    bm.faces.layers.int.remove(rl)
    bm.to_mesh(me); bm.free()
    me.validate()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    w = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); w.mode = 'FACE_AREA'; w.weight = 80; w.keep_sharp = True
    dg = bpy.context.evaluated_depsgraph_get()
    me2 = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear(); ob.data = me2; me2.name = name; bpy.data.meshes.remove(me); me2.name = name
    return ob

def tri_count(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)

# ------------------------------------------------------------------ front parts
def glazing(k, x0, x1, z0, z1, y, xs=(), zs=(), w=.055, d=.10, mat='AluDark', glass='Glass', gasket=True, lo=True, mw=None, zs_h=None, backs=False):
    """Framed window wall: outer frame, mullions at xs, transoms at zs, one pane (and rubber gasket) per cell."""
    yf, yb = y - d * .6, y + d * .4; mw = mw or w
    k.frame(x0, x1, z0, z1, yf, yb, w, mat, outer=True, lo='f' if lo else False)
    X = [x0 + w] + list(xs) + [x1 - w]; Z = [z0 + w] + list(zs) + [z1 - w]
    for x in xs: k.vbar(x, mw, z0 + w, z1 - w, yf, yb, mat, lo='f' if lo else False)
    th = zs_h or mw
    for zt in zs:
        for i in range(len(X) - 1):
            a = X[i] + (mw / 2 if i else 0); b = X[i + 1] - (mw / 2 if i < len(X) - 2 else 0)
            k.hbar(a, b, zt, th, yf + .004, yb, mat)
        if lo and k.lo: k.lo.pf(X[0], X[-1], zt - th / 2, zt + th / 2, yf, mat)
    for i in range(len(X) - 1):
        a = X[i] + (mw / 2 if i else 0); b = X[i + 1] - (mw / 2 if i < len(X) - 2 else 0)
        for j in range(len(Z) - 1):
            c = Z[j] + (th / 2 if j else 0); e = Z[j + 1] - (th / 2 if j < len(Z) - 2 else 0)
            if gasket: k.rsweep(a, b, c, e, [(0, y - .016), (.011, y - .003)], 'Rubber')
            g = glass[j] if isinstance(glass, (list, tuple)) else glass
            k.pf(a, b, c, e, y, g)
    if lo and k.lo:
        if isinstance(glass, (list, tuple)):
            for j in range(len(Z) - 1): k.lo.pf(x0 + w, x1 - w, Z[j], Z[j + 1], y, glass[j])
        else: k.lo.pf(x0 + w, x1 - w, z0 + w, z1 - w, y, glass)

def hinge(k, x, y, z): k.cyl((x, y, z - .05), (x, y, z + .05), .013, 5, 'Steel', caps='b')

def pull(k, x, yf, z0, z1, mat='Chrome', r=.015, off=.07):
    k.cyl((x, yf - off, z0), (x, yf - off, z1), r, 8, mat)
    for z in (z0 + .08, z1 - .08): k.cyl((x, yf, z), (x, yf - off, z), r * .8, 6, mat, caps=False)

def door(k, x0, x1, z0, z1, y, mat='AluDark', glass='Glass', hand='r', kick='Steel', handle='pull', hmat='Chrome', stile=.085, rail=.22, mid=0, panel=None, t=.045, closer=True, lo=True, plate=True):
    """One leaf. hand = side of the handle. panel: material of a solid lower panel (mid = its height)."""
    yf, yb = y - t / 2, y + t / 2
    for xx in (x0 + stile / 2, x1 - stile / 2): k.vbar(xx, stile, z0, z1, yf, yb, mat, lo='f' if lo else False)
    a, b = x0 + stile, x1 - stile
    k.hbar(a, b, z1 - stile / 2, stile, yf + .002, yb, mat); k.hbar(a, b, z0 + rail / 2, rail, yf + .002, yb, mat, lo='f' if lo else False)
    if lo and k.lo: k.lo.pf(a, b, z1 - stile, z1, yf, mat)
    gz = z0 + rail
    if mid:
        k.hbar(a, b, z0 + mid, .10, yf + .002, yb, mat)
        if panel:
            k.pf(a, b, gz, z0 + mid - .05, y - .004, panel)
            k.rsweep(a + .02, b - .02, gz + .02, z0 + mid - .07, [(0, y - .004), (.012, y - .018), (.04, y - .018), (.055, y - .010)], panel)
            gz = z0 + mid + .05
            if lo and k.lo: k.lo.pf(a, b, z0 + rail, gz, yf, panel)
        else: k.pf(a, b, gz, z0 + mid - .05, y, glass); gz = z0 + mid + .05
    k.rsweep(a, b, gz, z1 - stile, [(0, y - .014), (.01, y - .003)], 'Rubber')
    k.pf(a, b, gz, z1 - stile, y, glass)
    if lo and k.lo: k.lo.pf(a, b, gz, z1 - stile, y, glass)
    if kick: k.box(x0 + .02, x1 - .02, yf - .004, yf + .01, z0 + .015, z0 + rail - .03, kick, bv=.002, skip='b', ed='f')
    hx = (x1 - stile / 2) if hand == 'r' else (x0 + stile / 2); ox = x0 if hand == 'r' else x1
    for z in (z0 + .22, (z0 + z1) / 2, z1 - .22): hinge(k, ox, yf, z)
    if handle == 'pull': pull(k, hx, yf, z0 + .78, z0 + 1.42, hmat)
    elif handle == 'long': pull(k, hx, yf, z0 + .45, z0 + 1.85, hmat, r=.018)
    elif handle == 'knob':
        k.cyl((hx, yf, z0 + 1.02), (hx, yf - .04, z0 + 1.02), .012, 6, hmat, caps=False); k.ball(hx, yf - .06, z0 + 1.02, .03, hmat, 8, 4)
        k.box(hx - .03, hx + .03, yf - .006, yf + .01, z0 + .92, z0 + 1.12, hmat, bv=.004, skip='b')
    # panic bar on the inside, seen through the glass
    k.hbar(a, b, z0 + 1.035, .07, yb + .03, yb + .075, 'Steel', c=.015)
    for xx in (a + .01, b - .07): k.box(xx, xx + .06, yb, yb + .03, z0 + 1.01, z0 + 1.06, 'AluDark', skip='bf')
    k.cyl((hx, yf + .002, z0 + .70), (hx, yf - .012, z0 + .70), .02, 8, 'Chrome', caps='b')
    if closer:
        k.box(min(ox, ox + (.28 if hand == 'r' else -.28)), max(ox, ox + (.28 if hand == 'r' else -.28)), yf - .05, yf, z1 - .075, z1 - .02, 'AluDark', bv=.008, skip='b', ed='f')
    if plate: k.box(hx - .035, hx + .035, yf - .003, yf + .01, z0 + 1.47, z0 + 1.58, 'PaintWhite', skip='bt')

def threshold(k, x0, x1, y0, y1): k.prism([(y1, .014), (y0 + .02, .014), (y0, .002), (y0, 0)], 'x', x0, x1, 'Alu', caps=False, closed=False)

def pilaster(k, mat='StoneLight', base='StoneDark', w=.28, yf=-.10, zb=.5, zt=4.3, style='plain', both=True):
    """Half pilasters at both ends of the module (x = -4 and +4)."""
    for s in (1, -1):
        with k.at(sx=s):
            x0, x1 = -4.0, -4.0 + w
            k.box(x0, x1, yf, .2, zb, zt, mat, bv=.015, skip='bdt', ed='!l', lo=True)
            k.box(x0, x1 + .03, yf - .04, .2, 0, zb - .04, base, bv=.012, skip='bd', ed='!l', lo=True)
            k.box(x0, x1 + .015, yf - .022, .2, zb - .04, zb, base, bv=.01, skip='b', ed='!l')
            if style == 'fluted':
                for i in range(2):
                    xx = x0 + w * (.32 + .36 * i); k.vbar(xx, .05, zb + .12, zt - .55, yf - .012, yf, mat, c=.012)
                k.box(x0, x1 + .03, yf - .03, .2, zt - .42, zt - .36, mat, bv=.012, skip='b', ed='!l')
                k.box(x0, x1 + .05, yf - .055, .2, zt - .16, zt, mat, bv=.015, skip='b', ed='!l')
            elif style == 'panel':
                k.rsweep(x0 + .05, x1 - .05, zb + .12, zt - .5, [(0, yf), (.008, yf - .014), (.026, yf - .014), (.034, yf + .004)], mat)
                k.box(x0, x1 + .03, yf - .03, .2, zt - .3, zt - .24, mat, bv=.01, skip='b', ed='!l')
            elif style == 'blocks':
                for i in range(6):
                    z = zb + i * (zt - zb) / 6; k.box(x0, x1 + .012, yf - .012, .2, z + .012, z + (zt - zb) / 6 - .012, mat, bv=.01, skip='b', ed='!l')
            elif style == 'cap':
                k.box(x0, x1 + .025, yf - .025, .2, zt - .10, zt, mat, bv=.012, skip='b', ed='!l')

def cornice(k, mat='StoneLight', kind=0, z0=4.28, x0=-4.0, x1=4.0):
    z1 = 4.5
    if kind == 0: prof = [(.2, z1), (-.24, z1), (-.26, z1 - .02), (-.26, z1 - .07), (-.22, z1 - .09), (-.17, z1 - .11), (-.15, z1 - .15), (-.11, z1 - .16), (-.10, z0)]
    elif kind == 1: prof = [(.2, z1), (-.14, z1), (-.15, z1 - .01), (-.15, z1 - .12), (-.13, z1 - .14), (-.08, z1 - .15), (-.08, z0)]
    else: prof = [(.2, z1), (-.34, z1), (-.36, z1 - .02), (-.36, z1 - .06), (-.30, z1 - .08), (-.27, z1 - .12), (-.18, z1 - .14), (-.16, z1 - .18), (-.10, z0)]
    k.prism(prof, 'x', x0, x1, mat, caps=True, closed=False, lo=[prof[0], prof[1], prof[3], prof[-1]])
    k.quad((x0, -.10, z0), (x0, .2, z0), (x1, .2, z0), (x1, -.10, z0), mat)
    if kind == 2:
        n = 26
        for i in range(n):
            x = x0 + (i + .5) * (x1 - x0) / n; k.box(x - .05, x + .05, -.26, -.14, z1 - .17, z1 - .115, mat, skip='bt')

def fascia(k, mat, board=None, frame=None, z0=3.3, z1=4.3, y=-.05, x0=-3.72, x1=3.72, sign=True, sy=.05, lights=0, mould=True):
    """Sign band; the blank sign board keeps the rectangle of the baked texture (x -2.8..2.8, z 3.5..4.15)."""
    k.pf(x0, x1, z0, z1, y, mat, lo=True)
    k.pd(x0, x1, y, .25, z0, mat, lo=True)
    if mould:
        k.hbar(x0, x1, z0 + .04, .08, y - .03, y, mat, c=.012); k.hbar(x0, x1, z1 - .03, .05, y - .022, y, mat, c=.01)
    if sign and board:
        ys = y - sy; k.meta['sign'] = dict(rect=[-2.80, 3.50, 2.80, 4.15], y=round(ys, 3), board=board)
        k.frame(-2.86, 2.86, 3.44, 4.21, ys - .02, y, .06, frame or mat, c=.012)
        k.pf(-2.80, 2.80, 3.50, 4.15, ys, board)
        if k.lo: k.lo.box(-2.86, 2.86, ys - .02, y, 3.44, 4.21, board, skip='b')
    for i in range(lights):
        gooseneck(k, -2.2 + 4.4 * i / max(1, lights - 1), 4.22, y - .0)

def gooseneck(k, x, z, y, mat='PaintBlack', out=.42):
    k.cyl((x, y, z - .02), (x, y - .025, z - .02), .05, 8, mat, caps='b')
    k.tube([(x, y - .02, z - .02), (x, y - out * .45, z + .05), (x, y - out * .85, z + .05), (x, y - out, z - .02)], .011, 5, mat, caps=False)
    with k.at(x, y - out, z - .02, rx=-.35):
        k.lathe([(.115, -.16), (.085, -.10), (.03, -.04), (.025, 0), (0, 0)], 10, mat)
        k.lathe([(0, -.145), (.07, -.15)][::-1], 10, 'LightWarm')
        k.lathe([(.03, -.05), (.085, -.11), (.115, -.16)], 10, 'PaintWhite')

def lantern(k, x, z, y, mat='PaintBlack', h=.42, glow='LightWarm'):
    k.box(x - .05, x + .05, y - .02, y, z + .02, z + .30, mat, bv=.008, skip='b')
    k.tube([(x, y - .02, z + .25), (x, y - .10, z + .34), (x, y - .17, z + .34)], .012, 5, mat)
    yy = y - .17
    k.lathe([(.02, .30), (.10, .24), (.115, .23), (.115, .215), (.09, .205), (0, .205)][::-1], 6, mat, x, yy, z + .03)
    k.lathe([(0, -.20), (.05, -.19), (.07, -.16), (.085, -.15), (.085, -.135), (.06, -.135)], 6, mat, x, yy, z + .03)
    k.lathe([(.055, -.135), (.085, .205)], 6, 'GlassFrost', x, yy, z + .03)
    k.lathe([(.028, -.13), (.028, .06), (0, .08)], 6, glow, x, yy, z + .03)
    for i in range(6):
        a = PI2 * i / 6; k.cyl((x + .06 * math.cos(a), yy + .06 * math.sin(a), z - .105), (x + .088 * math.cos(a), yy + .088 * math.sin(a), z + .235), .007, 4, mat, caps=False)

def updown(k, x, z, y, mat='AluDark', h=.28, r=.055):
    k.box(x - .035, x + .035, y - .05, y, z - .06, z + .06, mat, skip='b', bv=.006)
    k.lathe([(r * .8, -h / 2 + .02), (r, -h / 2), (r, h / 2), (r * .8, h / 2 - .02)], 10, mat, x, y - .05 - r * .7, z)
    k.disc(x, y - .05 - r * .7, z - h / 2 + .02, r * .85, 'LightWarm', 10); k.disc(x, y - .05 - r * .7, z + h / 2 - .02, r * .85, 'LightWarm', 10, up=True)

def blade_sign(k, x, z0, z1, y0=-.22, y1=-.95, board='PaintWhite', frame='PaintBlack', yw=-.1, shape='rect', glow=None):
    """Projecting sign on a bracket; the two boards (faces +-X) are blank."""
    k.meta["blade"] = dict(x=x, y=[y1, y0], z=[z0, z1], shape=shape, board=board)
    k.box(x - .05, x + .05, yw - .02, yw, z1 - .02, z1 + .2, frame, bv=.006, skip='b')
    k.tube([(x, yw - .01, z1 + .12), (x, y1 - .06, z1 + .12)], .016, 6, frame); k.ball(x, y1 - .075, z1 + .12, .026, frame, 6, 4)
    k.tube([(x, yw - .01, z1 + .0), (x, yw - .12, z1 + .02), (x, yw - .2, z1 + .11)], .009, 5, frame, caps=False)
    for y in (y0 - .08, y1 + .08): k.cyl((x, y, z1), (x, y, z1 + .12), .006, 5, frame, caps=False)
    if shape == 'rect':
        t = .045
        k.box(x - t, x + t, y1, y0, z0, z1, frame, bv=.012, skip='')
        for sgn in (1, -1):
            f = k.pr if sgn > 0 else k.pl
            f(x + sgn * (t + .002), y1 + .035, y0 - .035, z0 + .035, z1 - .035, board)
            if glow:
                f(x + sgn * (t + .003), y1 + .012, y0 - .012, z0 + .012, z0 + .026, glow); f(x + sgn * (t + .003), y1 + .012, y0 - .012, z1 - .026, z1 - .012, glow)
    elif shape == 'round':
        r = (z1 - z0) / 2; yc = (y0 + y1) / 2; zc = (z0 + z1) / 2; n = 20
        pr = [(yc + r * math.cos(PI2 * i / n), zc + r * math.sin(PI2 * i / n)) for i in range(n)]
        k.prism(pr, 'x', x - .04, x + .04, frame); pr2 = [(yc + r * .88 * math.cos(PI2 * i / n), zc + r * .88 * math.sin(PI2 * i / n)) for i in range(n)]
        k.add([(x + .042, p[0], p[1]) for p in pr2], [tuple(range(n))], board); k.add([(x - .042, p[0], p[1]) for p in pr2], [tuple(reversed(range(n)))], board)
    if k.lo: k.lo.box(x - .045, x + .045, y1, y0, z0, z1, board)

def awning(k, x0, x1, zt, zb, yo, y0=-.06, mats=('Fabric', 'FabricRed'), stripes=0, val=.22, scal=True, frame='AluDark', sides=True, th=.012):
    """Sloped fabric awning with a valance, side cheeks and steel arms."""
    n = stripes or max(2, int(round((x1 - x0) / .30))); dx = (x1 - x0) / n
    for i in range(n):
        a, b = x0 + dx * i, x0 + dx * (i + 1); m = mats[i % len(mats)]
        mid = ((y0 + yo) / 2, (zt + zb) / 2 - .02)
        for (p, q) in (((y0, zt), mid), (mid, (yo, zb))):
            k.quad((a, q[0], q[1]), (b, q[0], q[1]), (b, p[0], p[1]), (a, p[0], p[1]), m)                       # top
            k.quad((a, p[0], p[1] - th), (b, p[0], p[1] - th), (b, q[0], q[1] - th), (a, q[0], q[1] - th), m)   # underside
        zz = zb - val
        if scal:
            c = (a + b) / 2; e = .06
            vs = [(a, yo, zb), (a, yo, zz + e), (a + dx * .2, yo, zz + e * .3), (c, yo, zz), (b - dx * .2, yo, zz + e * .3), (b, yo, zz + e), (b, yo, zb)]
            k.add(vs, [tuple(range(7))], m); k.add([(v[0], yo + th, v[2]) for v in vs], [tuple(reversed(range(7)))], m)
        else: k.pf(a, b, zz, zb, yo, m); k.pb(a, b, zz, zb, yo + th, m)
    if sides:
        for (x, s) in ((x0, -1), (x1, 1)):
            tri = [(x, y0, zt), (x, y0, zb), (x, yo, zb)]; tri2 = [(x, yo, zb), (x, y0, zb), (x, y0, zb - val * .8), (x, yo, zb - val * .8)]
            k.add(tri, [(0, 1, 2), (2, 1, 0)], mats[0]); k.add(tri2, [(0, 1, 2, 3), (3, 2, 1, 0)], mats[0])
    m = max(2, int((x1 - x0) / 2.2) + 1)
    for i in range(m):
        x = x0 + .06 + (x1 - x0 - .12) * i / (m - 1)
        k.tube([(x, y0, zb - .02), (x, yo + .03, zb - .02)], .013, 5, frame, caps=False)
        k.tube([(x, y0, zb - .5), (x, y0 - .18, zb - .25), (x, yo * .72 + y0 * .28, zb - .03)], .011, 5, frame, caps=False)
        k.box(x - .03, x + .03, y0 - .015, y0 + .03, zb - .56, zb + .04, frame, skip='b')
    k.tube([(x0 + .02, yo + .02, zb - .02), (x1 - .02, yo + .02, zb - .02)], .014, 5, frame, caps=False)
    if k.lo:
        k.lo.quad((x0, yo, zb), (x1, yo, zb), (x1, y0, zt), (x0, y0, zt), mats[-1]); k.lo.quad((x0, y0, zt - th), (x1, y0, zt - th), (x1, yo, zb - th), (x0, yo, zb - th), mats[-1])
        k.lo.pf(x0, x1, zb - val, zb, yo, mats[0])
        for (x, s) in ((x0, 1), (x1, -1)):
            tri = [(x, y0, zt), (x, y0, zb - val), (x, yo, zb - val), (x, yo, zb)]
            k.lo.add(tri, [(0, 1, 2, 3)], mats[0]); k.lo.add(tri, [(3, 2, 1, 0)], mats[0])

def floor_mat(k, x, y0=-.75, y1=-.08, w=1.5, mat='Rubber', z=.0):
    k.box(x - w / 2, x + w / 2, y0, y1, z, z + .014, mat, bv=.006, skip='d', ed='t')
    k.pu(x - w / 2 + .06, x + w / 2 - .06, y0 + .06, y1 - .06, z + .0155, 'Carpet' if mat == 'Rubber' else 'Rubber')

def poster(k, x0, x1, z0, z1, y, mat='PaintRed', edge='Paper', lo=False):
    k.pf(x0, x1, z0, z1, y, edge, lo=lo); m = (x1 - x0) * .06
    k.pf(x0 + m, x1 - m, z0 + (z1 - z0) * .30, z1 - m, y - .002, mat)
    k.pf(x0 + m, x1 - m, z0 + m, z0 + (z1 - z0) * .24, y - .002, 'PaintBlack' if mat != 'PaintBlack' else 'PaintWhite')

def bulkhead(k, x0, x1, z1=.5, mat='StoneDark', yf=-.02, kind='panel', sill='StoneLight', n=3):
    """Stall riser under a shop window with a projecting sill."""
    k.pf(x0, x1, 0, z1 - .05, yf, mat, lo=True)
    k.prism([(.16, z1), (yf - .06, z1 - .012), (yf - .07, z1 - .022), (yf - .07, z1 - .05), (yf - .055, z1 - .06), (yf, z1 - .06)], 'x', x0, x1, sill, caps=False, closed=False, lo=[(.16, z1), (yf - .07, z1 - .01), (yf - .07, z1 - .06), (yf, z1 - .06)])
    if kind == 'panel':
        d = (x1 - x0) / n
        for i in range(n): k.rsweep(x0 + d * i + .06, x0 + d * (i + 1) - .06, .14, z1 - .12, [(0, yf), (.012, yf - .016), (.04, yf - .016), (.052, yf - .002)], mat)
        k.hbar(x0, x1, .055, .11, yf - .02, yf, mat, c=.012)
    elif kind == 'tile':
        d = .30; m = max(1, int((x1 - x0) / d)); d = (x1 - x0) / m
        for i in range(m):
            for j in range(2): k.box(x0 + d * i + .004, x0 + d * (i + 1) - .004, yf - .010, yf + .02, .03 + j * (z1 - .12) / 2, .03 + (j + 1) * (z1 - .12) / 2 - .008, mat, bv=.005, skip='b', ed='f')
    elif kind == 'stone':
        d = (x1 - x0) / n
        for i in range(n): k.box(x0 + d * i + .006, x0 + d * (i + 1) - .006, yf - .02, yf + .02, .0, z1 - .065, mat, bv=.012, skip='bd', ed='f')
    elif kind == 'board':
        m = max(1, int((x1 - x0) / .13)); d = (x1 - x0) / m
        for i in range(m): k.vbar(x0 + d * (i + .5), d - .012, .1, z1 - .06, yf - .014, yf, mat, c=.004)
        k.hbar(x0, x1, .05, .10, yf - .026, yf, mat, c=.008)

def shell(k, floor='Tile', wall='PaintWhite', back=None, ceil='PaintWhite', y0=.06, y1=3.0, zc=3.28, x0=-3.9, x1=3.9, panels=(3, 2), glow='LightPanel', ps=(1.1, .32), skirting='PaintWhite', wainscot=None, lo=True, zf=.02, crown=True, lol=True):
    """Interior box behind the glass: floor, walls, ceiling, light panels."""
    back = back or wall
    yw = min(y0, .07) if y0 < .3 else y0 - .08
    k.pu(x0, x1, yw - .02, y1, zf, floor, lo=lo); k.pf(x0, x1, 0, zf, yw - .02, floor, lo=lo); k.pd(x0, x1, yw, y1, zc, ceil, lo=lo)
    k.pr(x0, yw, y1, zf, zc, wall, lo=lo); k.pl(x1, yw, y1, zf, zc, wall, lo=lo); k.pf(x0, x1, zf, zc, y1, back, lo=lo)
    if skirting:
        k.box(x0, x1, y1 - .02, y1, zf, zf + .12, skirting, skip='bdlr', bv=.008, ed='f'); k.box(x0, x0 + .02, y0 + .1, y1 - .02, zf, zf + .12, skirting, skip='lbdf'); k.box(x1 - .02, x1, y0 + .1, y1 - .02, zf, zf + .12, skirting, skip='rbdf')
    if crown:
        k.prism([(y1 - .10, zc), (y1 - .08, zc - .03), (y1 - .02, zc - .08), (y1, zc - .11)], 'x', x0, x1, ceil, caps=False, closed=False)
    if wainscot:
        zz = 1.05; k.box(x0 + .02, x1 - .02, y1 - .025, y1, zf + .12, zz, wainscot, skip='bdlr'); k.box(x0, x1, y1 - .05, y1, zz, zz + .05, wainscot, bv=.01, skip='blr')
        n = 8; d = (x1 - x0) / n
        for i in range(n): k.rsweep(x0 + d * i + .1, x0 + d * (i + 1) - .1, zf + .25, zz - .12, [(0, y1 - .025), (.01, y1 - .037), (.03, y1 - .037), (.04, y1 - .026)], wainscot)
        for (x, sg) in ((x0, 1), (x1, -1)): k.box(min(x, x + sg * .025), max(x, x + sg * .025), y0 + .15, y1 - .02, zf + .12, zz, wainscot, skip='db')
    nx, ny = panels
    for i in range(nx):
        for j in range(ny):
            cx = x0 + (x1 - x0) * (i + .5) / nx; cy = y0 + (y1 - y0) * (j + .62) / ny if ny > 1 else y0 + (y1 - y0) * .55
            px, py = ps
            if px > 0:
                fr = [(cx - px / 2 - .03, cx + px / 2 + .03, cy - py / 2 - .03, cy - py / 2), (cx - px / 2 - .03, cx + px / 2 + .03, cy + py / 2, cy + py / 2 + .03), (cx - px / 2 - .03, cx - px / 2, cy - py / 2, cy + py / 2), (cx + px / 2, cx + px / 2 + .03, cy - py / 2, cy + py / 2)]
                for (a, b, c, d) in fr: k.box(a, b, c, d, zc - .02, zc, 'Alu', skip='t')
                k.pd(cx - px / 2, cx + px / 2, cy - py / 2, cy + py / 2, zc - .008, glow, lo=lo)
            else:
                k.lathe([(.055, -.015), (.08, -.012), (.08, 0)], 8, 'Alu', cx, cy, zc); k.disc(cx, cy, zc - .014, .058, glow, 8)
                if lo and k.lo and lol: k.lo.pd(cx - .06, cx + .06, cy - .06, cy + .06, zc - .012, glow)

def spots(k, xs, y, z, mat='PaintBlack', tilt=.5, glow='LightWarm'):
    """Track light with cylinder heads."""
    k.box(min(xs) - .2, max(xs) + .2, y - .018, y + .018, z - .03, z, mat, skip='t')
    for i, x in enumerate(xs):
        k.cyl((x, y, z - .03), (x, y, z - .09), .008, 4, mat, caps=False)
        with k.at(x, y, z - .13, rx=tilt if i % 2 else -tilt * .4): k.lathe([(.042, -.085), (.042, .06), (0, .075)], 7, mat); k.disc(0, 0, -.082, .040, glow, 7)

def recess_sides(k, xc, w, y0, depth, z1, zbase=.35, mat='AluDark', base='StoneDark', glass='Glass', soffit='PaintWhite', trans=None):
    """Glazed side returns and the soffit of a recessed entry that is w wide and starts at y0."""
    for s in (1, -1):
        with k.at(xc, 0, 0, sx=s):
            with k.at(-w / 2, y0, 0, rz=rad(90)):
                k.pf(0, depth, 0, zbase, -.03, base, lo=True); k.hbar(0, depth, zbase - .02, .05, -.05, 0, base, c=.01)
                glazing(k, 0, depth, zbase, z1, .02, zs=[trans] if trans else [], mat=mat, glass=glass, lo=True, d=.07)
    k.pd(xc - w / 2, xc + w / 2, y0 - .12, y0 + depth + .1, z1, soffit, lo=True)
    k.lathe([(.07, 0), (.07, -.015), (.05, -.017)][::-1], 10, 'Chrome', xc, y0 + depth * .45, z1); k.disc(xc, y0 + depth * .45, z1 - .010, .055, 'LightWarm', 10)

# ------------------------------------------------------------------ furniture and goods
def table(k, x, y, r=.36, h=.74, top='Wood', leg='PaintBlack', n=12, z=.02):
    k.lathe([(r - .02, h - .035), (r, h - .02), (r, h - .008), (r - .012, h), (0, h)], n, top, x, y, z)
    k.cyl((x, y, z + .02), (x, y, z + h - .03), .03, 6, leg, caps=False); k.lathe([(.24, 0), (.23, .015), (.03, .04)], 8, leg, x, y, z)

def table_sq(k, x, y, sx, sy, h=.74, top='Wood', leg='PaintBlack', z=.02, t=.04):
    k.box(x - sx / 2, x + sx / 2, y - sy / 2, y + sy / 2, z + h - t, z + h, top, bv=.008, skip='d')
    for a in (-1, 1):
        for b in (-1, 1):
            cx, cy = x + a * (sx / 2 - .06), y + b * (sy / 2 - .06); k.box(cx - .022, cx + .022, cy - .022, cy + .022, z, z + h - t, leg, skip='td')

def chair(k, x, y, rz=0, seat='Wood', leg='PaintBlack', z=.02, bent=True):
    """Faces -Y at rz = 0 (its back is at +Y)."""
    with k.at(x, y, z, rz=rz):
        k.box(-.20, .20, -.20, .20, .43, .465, seat, bv=.012, skip='d', ed='t')
        for a in (-1, 1):
            k.cyl((a * .17, -.17, 0), (a * .165, -.165, .43), .016, 4, leg, caps=False)
            k.tube([(a * .18, .20, 0), (a * .165, .17, .45), (a * .17, .235, .88)], .016, 4, leg, caps=False)
        k.box(-.19, .19, .20, .23, .66, .88, seat, bv=.01, skip='', ed='t')

def stool(k, x, y, h=.74, seat='FabricRed', leg='Chrome', z=.02):
    k.lathe([(.14, h - .05), (.175, h - .035), (.15, h), (0, h + .006)], 9, seat, x, y, z)
    k.cyl((x, y, z + .02), (x, y, z + h - .05), .025, 5, leg, caps=False); k.lathe([(.19, 0), (.18, .015), (.026, .045)], 8, leg, x, y, z)
    k.torus(x, y, z + .26, .13, .010, leg, 8, 3)

def sofa(k, x, y, w=1.8, rz=0, mat='Fabric', leg='WoodDark', z=.02, cush=2, pil=None):
    with k.at(x, y, z, rz=rz):
        k.box(-w / 2, w / 2, -.42, .40, .12, .30, mat, bv=.03, skip='d')
        k.box(-w / 2, w / 2, .22, .44, .12, .80, mat, bv=.05, skip='d')
        for s in (-1, 1): k.box(s * (w / 2 - .18), s * w / 2, -.42, .40, .12, .58, mat, bv=.05, skip='d')
        d = (w - .38) / cush
        for i in range(cush):
            a = -w / 2 + .19 + d * i; k.box(a + .01, a + d - .01, -.40, .22, .30, .44, mat, bv=.035, skip='d'); k.box(a + .02, a + d - .02, .12, .25, .44, .76, mat, bv=.04, skip='bd')
        if pil:
            for s in (-1, 1): k.box(s * (w / 2 - .52), s * (w / 2 - .2), .0, .12, .45, .74, pil, bv=.05, skip='')
        for a in (-1, 1):
            for b in (-.36, .36): k.box(a * (w / 2 - .1) - .02, a * (w / 2 - .1) + .02, b - .02, b + .02, 0, .12, leg, skip='td')

def booth(k, x, y, w=1.2, mat='FabricRed', frame='WoodDark', z=.02, top='Wood', rz=0):
    """Two benches and a table, seats face each other along X."""
    with k.at(x, y, z, rz=rz):
        for s in (1, -1):
            with k.at(sx=s):
                k.box(-.98, -.48, -w / 2, w / 2, 0, .30, frame, skip='db'); k.box(-.96, -.46, -w / 2, w / 2, .30, .46, mat, bv=.03, skip='d')
                k.box(-1.0, -.86, -w / 2, w / 2, 0, 1.12, frame, bv=.01, skip='d'); 
                n = 4
                for i in range(n):
                    a = -w / 2 + w * i / n; k.box(-.88, -.78, a + .006, a + w / n - .006, .48, 1.08, mat, bv=.03, skip='ld')
        k.box(-.36, .36, -w / 2 + .02, w / 2 - .02, .70, .74, top, bv=.01, skip='d'); k.cyl((0, 0, .03), (0, 0, .70), .04, 8, 'PaintBlack', caps=False); k.lathe([(.25, 0), (.25, .015), (.05, .04)], 10, 'PaintBlack')
        for (a, b) in ((-.2, .1), (.2, -.12)): k.lathe([(0, 0), (.09, 0), (.11, .012), (.10, .014), (0, .006)], 10, 'PaintWhite', a, b, .742)
        k.lathe([(.03, 0), (.035, .09), (.0, .09)], 8, 'GlassFrost', 0, .28, .742); k.lathe([(.022, 0), (.022, .07), (.012, .09), (0, .095)], 6, 'PaintRed', .06, .3, .742)

def counter(k, x0, x1, y0, y1, h=1.0, body='Wood', top='StoneLight', z=.02, panels=3, kick='PaintBlack', over=.05, front='f'):
    k.box(x0, x1, y0, y1, z + .10, z + h - .04, body, skip='dtb'); k.box(x0 + .04, x1 - .04, y0 + .05, y1 - .02, z, z + .10, kick, skip='dtb')
    k.box(x0 - over, x1 + over, y0 - over, y1 + .02, z + h - .04, z + h, top, bv=.01, skip='')
    d = (x1 - x0) / panels
    for i in range(panels): k.rsweep(x0 + d * i + .04, x0 + d * (i + 1) - .04, z + .16, z + h - .10, [(0, y0), (.01, y0 - .014), (.035, y0 - .014), (.05, y0 - .002)], body)

def goods(k, r, x0, x1, y0, y1, z, hmax, mats, dens=.8, depth=1, kinds='bbc'):
    """A shelf row of boxes and cans, only the faces that can be seen from the front."""
    x = x0 + .01
    while x < x1 - .05:
        w = r.uniform(.055, .17); w = min(w, x1 - x - .005)
        if r.random() < dens:
            h = hmax * r.uniform(.45, .92); m = r.choice(mats); kind = r.choice(kinds)
            yy = y0 + r.uniform(0, .03)
            if kind == 'b': k.box(x, x + w - .012, yy, min(y1, yy + .18), z, z + h, m, skip='bd')
            else:
                rr = min(.045, w * .45); k.hlathe([(rr, 0), (rr, h * .62), (rr * .42, h * .78), (rr * .42, h)] if kind == 'o' else [(rr, 0), (rr, h * .7), (0, h * .7)], 4, m, x + rr, yy + rr, z)
        x += w

def shelf(k, r, x0, x1, y0, y1, h=1.9, rows=5, frame='PaintWhite', mats=('PaintRed', 'PaintBlue', 'Paper', 'PaintGreen', 'Plastic', 'Wood'), z=.02, dens=.85, back=True, sign=None, kinds='bbc', rz=None):
    for x in (x0, x1 - .03): k.box(x, x + .03, y0, y1, z, z + h, frame, skip='bd')
    if back: k.pf(x0, x1, z, z + h, y1 - .005, frame)
    k.box(x0, x1, y0 + .03, y1, z, z + .12, frame, skip='bd'); k.box(x0, x1, y0, y1, z + h - .03, z + h, frame, skip='b')
    hr = (h - .15) / rows
    for j in range(rows):
        zz = z + .12 + hr * j
        if j: k.box(x0 + .03, x1 - .03, y0 + .02, y1, zz - .025, zz, frame, skip='blr')
        k.pf(x0 + .03, x1 - .03, zz - .035, zz - .003, y0 + .018, 'Paper')
        goods(k, r, x0 + .04, x1 - .04, y0 + .04, y1 - .02, zz, hr - .06, mats, dens, kinds=kinds)
    if sign: k.box(x0, x1, y0 + .02, y0 + .05, z + h, z + h + .16, sign, skip='b', bv=.006)

def gondola(k, r, x, y, L=1.4, h=1.4, rz=0, rows=4, mats=('PaintRed', 'PaintBlue', 'Paper', 'PaintGreen', 'Plastic'), frame='PaintWhite', dens=.8):
    """Free-standing shelf; products face -Y before the turn."""
    with k.at(x, y, 0, rz=rz): shelf(k, r, -L / 2, L / 2, -.2, .2, h, rows, frame, mats, dens=dens, back=True); k.pb(-L / 2, L / 2, .02, h, .2, frame); 

def fridge(k, r, x0, x1, y0, y1, h=2.1, z=.02, frame='AluDark', rows=4, mats=('PaintRed', 'PaintGreen', 'Glass', 'PaintBlue', 'Plastic', 'PaintWhite'), n=2, lit='LightPanel'):
    k.box(x0, x1, y0, y1, z, z + .16, frame, skip='bd'); k.box(x0, x1, y0, y1, z + h - .28, z + h, 'PaintBlack', skip='b', bv=.01, ed='f')
    k.pf(x0 + .05, x1 - .05, z + h - .25, z + h - .04, y0 - .003, lit)
    for x in (x0, x1 - .04): k.box(x, x + .04, y0, y1, z + .16, z + h - .28, frame, skip='btd')
    k.pf(x0 + .04, x1 - .04, z + .16, z + h - .28, y1 - .02, 'PaintWhite')
    for x in (x0 + .04, x1 - .05): k.pf(x, x + .012, z + .2, z + h - .3, y1 - .025, lit)
    hr = (h - .48) / rows
    for j in range(rows):
        zz = z + .18 + hr * j; k.box(x0 + .04, x1 - .04, y0 + .09, y1 - .02, zz - .012, zz, 'Steel', skip='blr')
        x = x0 + .08; m = r.choice(mats)
        while x < x1 - .09:
            if r.random() < .25: m = r.choice(mats)
            hh = hr * r.uniform(.62, .74); mm = m if m != 'Glass' else 'PaintGreen'
            if j == 0: k.box(x - .03, x + .10, y0 + .12, y0 + .3, zz, zz + hh * .8, mm, skip='bd'); x += .145
            else: k.hlathe([(.036, 0), (.036, hh * .62), (.014, hh * .84), (.014, hh)], 3, mm, x, y0 + .16, zz); x += .088
    d = (x1 - x0 - .04) / n
    for i in range(n):
        a = x0 + .02 + d * i; k.frame(a + .006, a + d - .006, z + .17, z + h - .29, y0 - .035, y0 + .01, .055, frame, c=.006); k.pf(a + .05, a + d - .05, z + .22, z + h - .34, y0 - .012, 'Glass')
        hx = a + d - .05 if i % 2 == 0 else a + .05; pull(k, hx, y0 - .035, z + .9, z + 1.3, 'Steel', r=.01, off=.035)

def bottle(k, x, y, z, h=.30, r=.037, mat='PaintGreen', n=5): k.lathe([(r, 0), (r, h * .55), (r * .35, h * .74), (r * .35, h), (0, h)], n, mat, x, y, z)

def mannequin(k, x, y, rz=0, top='PaintRed', low='PaintBlack', skin='PaintWhite', z=.02, dress=False, arm=.25):
    with k.at(x, y, z, rz=rz):
        k.lathe([(.20, 0), (.20, .012), (.03, .03)], 10, 'Steel')
        n = 8
        if dress: k.loft([(.50, 0, 0, .30, .26), (.70, 0, 0, .25, .21), (.95, 0, 0, .165, .13), (1.05, 0, 0, .125, .10)], n, low)
        else: k.loft([(.80, 0, 0, .145, .105), (.95, 0, 0, .165, .12), (1.06, 0, 0, .13, .10)], n, low, caps=False)
        for s in (-1, 1): k.loft([(.03, s * .10, -.04, .035, .09), (.08, s * .10, 0, .04, .045), (.28, s * .10, .005, .058, .06), (.46, s * .095, 0, .05, .055), (.82, s * .08, 0, .08, .085)], 6, skin if dress else low)
        k.loft([(1.02, 0, 0, .13, .10), (1.15, 0, -.005, .145, .11), (1.28, 0, -.01, .165, .115), (1.40, 0, 0, .18, .10), (1.46, 0, .005, .10, .07), (1.49, 0, .005, .05, .05)], n, top, caps=False)
        k.loft([(1.47, 0, .01, .048, .05), (1.56, 0, 0, .05, .052), (1.60, 0, -.012, .068, .08), (1.68, 0, -.012, .078, .095), (1.76, 0, -.005, .068, .085), (1.80, 0, 0, .03, .04)], n, skin)
        for s in (-1, 1):
            k.cyl((s * .165, 0, 1.40), (s * (.20 + arm * .12), .0, 1.14), .045, 6, top, r2=.038); k.cyl((s * (.20 + arm * .12), 0, 1.14), (s * (.21 + arm * .1), -.10 - arm * .2, .92), .034, 6, skin, r2=.024)

def clothes_rack(k, r, x, y, L=1.2, h=1.35, rz=0, mats=('PaintRed', 'PaintBlue', 'Fabric', 'PaintBlack', 'PaintWhite', 'PaintGreen'), z=.02, pack=.075):
    with k.at(x, y, z, rz=rz):
        k.tube([(-L / 2, 0, 0), (-L / 2, 0, h), (L / 2, 0, h), (L / 2, 0, 0)], .016, 6, 'Chrome', caps=False)
        for s in (-1, 1): k.box(s * L / 2 - .02, s * L / 2 + .02, -.24, .24, 0, .03, 'Chrome', skip='d')
        a = -L / 2 + .10
        while a < L / 2 - .08:
            m = r.choice(mats); t = r.uniform(.022, .04); ln = r.uniform(.62, .95); wd = r.uniform(.19, .25)
            k.prism([(0, h - .03), (-.05, h - .05), (-wd, h - .14), (-wd - .03, h - .34), (-wd + .02, h - .36), (-wd + .03, h - ln), (wd - .03, h - ln), (wd - .02, h - .36), (wd + .03, h - .34), (wd, h - .14), (.05, h - .05)], 'x', a, a + t, m)
            k.tube([(a + t / 2, 0, h - .04), (a + t / 2, 0, h + .02)], .004, 4, 'Chrome', caps=False)
            a += r.uniform(pack * .7, pack * 1.5)

def slot_machine(k, x, y, rz=0, glow='NeonPink', body='PaintBlack', z=.02, w=.62, seat='FabricRed', chair_=True):
    with k.at(x, y, z, rz=rz):
        pr = [(.30, 0), (-.22, 0), (-.24, .62), (-.34, .68), (-.34, .74), (-.16, .84), (-.06, 1.34), (-.12, 1.40), (-.10, 1.78), (.10, 1.82), (.30, 1.78)]
        k.prism(pr, 'x', -w / 2, w / 2, body)
        def on(p, q, a, b, x0, x1, mat, off=.006):     # quad on the sloped profile edge p -> q between parameters a, b
            dy, dz = q[0] - p[0], q[1] - p[1]; L = math.hypot(dy, dz); ny, nz = -dz / L, dy / L
            P = lambda t: (p[0] + dy * t + ny * off, p[1] + dz * t + nz * off)
            A, B = P(a), P(b); k.quad((x0, A[0], A[1]), (x1, A[0], A[1]), (x1, B[0], B[1]), (x0, B[0], B[1]), mat)
        on((-.16, .84), (-.06, 1.34), .06, .94, -w / 2 + .05, w / 2 - .05, 'Chrome', .003); on((-.16, .84), (-.06, 1.34), .10, .90, -w / 2 + .075, w / 2 - .075, 'Screen', .008)
        on((-.16, .84), (-.06, 1.34), .30, .62, -w / 2 + .12, w / 2 - .12, 'PaintBlack', .010)
        for i in range(3): on((-.16, .84), (-.06, 1.34), .33, .59, -.17 + .115 * i, -.07 + .115 * i, ['LightWarm', 'Paper', 'NeonPink'][(i + int(x * 3)) % 3], .012)
        on((-.12, 1.40), (-.10, 1.78), .08, .92, -w / 2 + .04, w / 2 - .04, 'Brass', .003); on((-.12, 1.40), (-.10, 1.78), .14, .86, -w / 2 + .07, w / 2 - .07, 'PaintRed', .008); on((-.12, 1.40), (-.10, 1.78), .30, .70, -w / 2 + .14, w / 2 - .14, glow, .012)
        on((-.24, .62), (-.22, 0), .12, .80, -w / 2 + .06, w / 2 - .06, 'Brass', .004); on((-.24, .62), (-.22, 0), .18, .74, -w / 2 + .10, w / 2 - .10, 'PaintRed', .008)
        for i in range(5): k.box(-.205 + .09 * i, -.15 + .09 * i, -.29, -.24, .77, .805, 'LightWarm' if i == 2 else 'PaintWhite', skip='bdlr')
        for s in (-1, 1): k.box(s * w / 2 - .018, s * w / 2 + .018, -.15, -.10, .86, 1.76, glow, skip='btd')
        k.lathe([(.05, 0), (.045, .10), (0, .11)], 6, 'LightWarm', 0, .08, 1.80)
        if chair_:
            k.lathe([(.16, .52), (.21, .54), (.21, .58), (.17, .62), (0, .625)], 8, seat, 0, -.72, 0); k.cyl((0, -.72, .03), (0, -.72, .52), .04, 6, 'Chrome', caps=False); k.lathe([(.22, 0), (.21, .02), (.04, .05)], 8, 'Chrome', 0, -.72, 0)
            k.box(-.19, .19, -.95, -.89, .64, 1.0, seat, bv=.02, ed='b')

def chandelier(k, x, y, z, R=.5, mat='Brass', glow='LightWarm', tiers=2, n=10, drop=.5, cry='Chrome'):
    k.cyl((x, y, z), (x, y, z - drop), .012, 4, mat, caps=False); k.lathe([(0, -.03), (.05, -.025), (.07, 0)], 8, mat, x, y, z)
    zz = z - drop
    k.lathe([(0, -.26), (.03, -.24), (.05, -.2), (.03, -.14), (.07, -.06), (.03, .02), (.012, .06)], 7, mat, x, y, zz)
    for t in range(tiers):
        r = R * (1 - .36 * t); zt = zz - .10 + .20 * t; m = n - 3 * t
        k.torus(x, y, zt, r, .014, mat, 14, 4)
        for i in range(m):
            a = PI2 * i / m + t * .3; cx, cy = x + r * math.cos(a), y + r * math.sin(a)
            k.tube([(x + .03 * math.cos(a), y + .03 * math.sin(a), zt - .06), (x + r * .55 * math.cos(a), y + r * .55 * math.sin(a), zt - .10), (cx, cy, zt)], .009, 3, mat, caps=False)
            k.lathe([(.032, 0), (.012, .02), (.012, .07)], 4, mat, cx, cy, zt); k.lathe([(.014, 0), (.024, .035), (0, .09)], 4, glow, cx, cy, zt + .07)
            k.octa(cx, cy, zt - .06, .022, cry)

def pendant(k, x, y, z, drop=.8, mat='PaintBlack', r=.16, glow='LightWarm', kind='dome'):
    k.cyl((x, y, z), (x, y, z - drop), .006, 3, mat, caps=False); k.lathe([(0, -.025), (.045, -.02), (.045, 0)], 6, mat, x, y, z)
    zz = z - drop
    if kind == 'dome':
        k.lathe([(r, -.15), (r * .88, -.07), (r * .5, -.015), (0, .03)], 10, mat, x, y, zz); k.lathe([(0, -.03), (r * .85, -.08), (r, -.15)], 10, 'PaintWhite', x, y, zz); k.octa(x, y, zz - .09, .05, glow)
    elif kind == 'globe': k.ball(x, y, zz - r * .8, r * .8, glow, 8, 5); k.lathe([(.03, -.02), (.03, .03), (0, .04)], 5, mat, x, y, zz)
    else: k.lathe([(r * .7, -.30), (r * .7, 0), (0, .01)], 10, mat, x, y, zz); k.disc(x, y, zz - .28, r * .68, glow, 10)

def leaves(k, r, x, y, z, R, H, n, L=.28, W=.07, mat='Plant'):
    for i in range(n):
        a = r.uniform(0, PI2); t = r.random(); el = r.uniform(.15, 1.25); rr = R * r.random() * .5; l = L * r.uniform(.7, 1.2)
        b = Vector((x + rr * math.cos(a), y + rr * math.sin(a), z + H * t)); d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el))); sd = Vector((-math.sin(a), math.cos(a), 0)) * W * r.uniform(.7, 1.2)
        tip = b + d * l + Vector((0, 0, -.06 * l)); m = b + d * l * .5 + Vector((0, 0, .02))
        vs = [tuple(b), tuple(m - sd * .5 - Vector((0, 0, .012))), tuple(tip), tuple(m + sd * .5 - Vector((0, 0, .012))), tuple(m)]
        k.add(vs, [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], mat); k.add(vs, [(4, 1, 0), (4, 2, 1), (4, 3, 2), (4, 0, 3)], mat)

def plant(k, r, x, y, h=1.2, pot='PaintWhite', z=.02, n=22, R=.26):
    k.lathe([(0, 0), (.14, 0), (.19, .34), (.20, .36), (.17, .36), (.16, .32), (0, .32)], 10, pot, x, y, z); k.cyl((x, y, z + .3), (x, y, z + h * .6), .015, 5, 'WoodDark', caps=False)
    leaves(k, r, x, y, z + .42, R, h - .55, n, L=.34, W=.12)

def hedge(k, r, x0, x1, y0, y1, z, h, n=12, mat='Plant', step=.16):
    """Clipped foliage: a lumpy loft along X plus leaf cards that break the outline."""
    m = max(3, int((x1 - x0) / step)); vs, fs = [], []; ym = (y0 + y1) / 2
    cs = [(y0, 0), (y0 - .03, h * .5), (y0 + .02, h * .92), (ym, h * 1.08), (y1 - .02, h * .92), (y1 + .02, h * .4)]; c = len(cs)
    for i in range(m + 1):
        x = x0 + (x1 - x0) * i / m; e = .55 if i in (0, m) else 1.0
        for (y, q) in cs: vs.append((x + r.uniform(-.03, .03), ym + (y - ym) * (e * r.uniform(.8, 1.15)), z + q * (.75 if i in (0, m) else 1) * r.uniform(.82, 1.12)))
    for i in range(m):
        for j in range(c - 1): fs.append((i * c + j, i * c + j + 1, (i + 1) * c + j + 1, (i + 1) * c + j)[::-1])
    fs.append(tuple(range(c))[::-1]); fs.append(tuple(m * c + j for j in range(c)))
    s_ = [tuple(f) for f in fs]
    k.add(vs, s_, mat)
    for i in range(n):
        x = r.uniform(x0, x1); y = r.uniform(y0, y1); leaves(k, r, x, y, z + h * r.uniform(.55, .9), .02, .05, 1, L=.20, W=.075, mat=mat)

def planter(k, r, x0, x1, y0, y1, h=.5, mat='StoneDark', z=0, n=14, lo=True, hh=.3):
    k.box(x0, x1, y0, y1, z, z + h - .05, mat, skip='d', lo='d' if lo else False)
    k.box(x0 - .012, x1 + .012, y0 - .012, y1 + .012, z + h - .07, z + h, mat, bv=.012, skip='d')
    hedge(k, r, x0 + .03, x1 - .03, y0 + .03, y1 - .03, z + h - .02, hh, n=n)
    if lo and k.lo: k.lo.box(x0 + .05, x1 - .05, y0 + .02, y1 - .02, z + h - .05, z + h + hh, 'Plant', skip='db')

def till(k, x, y, z, rz=0):
    with k.at(x, y, z, rz=rz):
        k.box(-.18, .18, -.2, .2, 0, .09, 'PaintBlack', bv=.01, skip='d'); k.prism([(-.08, .09), (.06, .09), (.08, .34), (.05, .36), (-.02, .33)], 'x', -.15, .15, 'PaintBlack')
        k.quad((.13, .075, .13), (-.13, .075, .13), (-.13, .088, .31), (.13, .088, .31), 'Screen'); k.box(-.06, .06, -.16, -.10, .09, .20, 'Plastic', bv=.008, skip='d')

def monitor(k, x, y, z, w=.5, h=.3, rz=0, back='PaintBlack'):
    with k.at(x, y, z, rz=rz):
        k.box(-w / 2, w / 2, -.012, .018, .14, .14 + h, back, bv=.006); k.pf(-w / 2 + .012, w / 2 - .012, .152, .14 + h - .012, -.0135, 'Screen')
        k.box(-.02, .02, .0, .03, .01, .2, back, skip='d'); k.box(-.11, .11, -.06, .09, 0, .012, back, skip='d')

def tv(k, x0, x1, z0, z1, y, mat='Screen'):
    k.box(x0, x1, y - .05, y, z0, z1, 'PaintBlack', bv=.008, skip='b', ed='f'); k.pf(x0 + .02, x1 - .02, z0 + .02, z1 - .02, y - .052, mat)

def picture(k, x0, x1, z0, z1, y, mat='PaintBlue', frame='WoodDark', mount='Paper'):
    k.frame(x0, x1, z0, z1, y - .03, y, .03, frame, c=.006); k.pf(x0 + .02, x1 - .02, z0 + .02, z1 - .02, y - .012, mount)
    w, h = x1 - x0, z1 - z0; k.pf(x0 + w * .18, x1 - w * .18, z0 + h * .18, z1 - h * .18, y - .015, mat)

def rope_post(k, x, y, z=.0):
    k.lathe([(.15, 0), (.14, .025), (.026, .06), (.022, .90), (.04, .92), (0, .97)], 8, 'Brass', x, y, z)

def rope(k, x0, y0, x1, y1, z=.86, sag=.16, mat='FabricRed', n=6):
    k.tube([(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, z - sag * 4 * (i / n) * (1 - i / n)) for i in range(n + 1)], .02, 6, mat, caps=False)

# ------------------------------------------------------------------ A) storefronts
def shop_00(k, r):     # cafe
    G = 'PaintGreen'
    pilaster(k, G, 'StoneDark', style='panel'); cornice(k, G, 0); fascia(k, G, 'PaintBlack', 'Brass', lights=3)
    for s in (1, -1):
        with k.at(sx=s):
            bulkhead(k, -3.72, -.85, .52, G, kind='panel', sill='StoneDark', n=3)
            glazing(k, -3.72, -.85, .52, 3.3, .06, xs=[-2.76, -1.81], zs=[2.62], mat=G, w=.07)
            lantern(k, -3.86, 2.35, -.115)
            planter(k, r, -3.35, -1.35, -.46, -.14, .42, 'WoodDark', n=7, hh=.24)
    recess_sides(k, 0, 1.7, .06, .85, 3.3, zbase=.45, mat=G, base=G, trans=2.62)
    glazing(k, -.85, .85, 2.35, 3.3, .93, xs=[0], mat=G, w=.06)
    for x in (-.80, .80): k.vbar(x, .10, 0, 2.35, .86, .98, G, lo='f')
    door(k, -.75, .0, .02, 2.35, .93, G, hand='r', kick='Brass', hmat='Brass', mid=.85, panel=G); door(k, .0, .75, .02, 2.35, .93, G, hand='l', kick='Brass', hmat='Brass', mid=.85, panel=G)
    k.pu(-.85, .85, -.05, .95, .012, 'Tile', lo=True); threshold(k, -.8, .8, .86, 1.0); floor_mat(k, 0, .2, .82, 1.2)
    awning(k, -3.68, 3.68, 3.30, 2.82, -1.3, mats=('Fabric', G), val=.2, stripes=19)
    blade_sign(k, 3.86, 2.95, 3.55, board='PaintWhite', frame='PaintBlack', yw=-.115, shape='round')
    # chalk board on the pavement
    for s in (-1, 1):
        with k.at(2.55, -1.15, .015, rx=s * .20):
            k.box(-.28, .28, s * .10 - .012, s * .10 + .012, 0, .95, 'Wood', bv=.006); 
            (k.pf if s < 0 else k.pb)(-.24, .24, .08, .90, s * .113, 'PaintBlack')
    shell(k, 'Wood', 'PaintWhite', 'Wood', y0=.14, panels=(4, 2), ps=(0, 0), glow='LightWarm', skirting='WoodDark', wainscot=G)
    for i in range(3): k.frame(.35 + 1.1 * i, 1.35 + 1.1 * i, 1.95, 2.85, 2.93, 2.99, .04, 'WoodDark'); k.pf(.38 + 1.1 * i, 1.32 + 1.1 * i, 1.98, 2.82, 2.955, 'PaintBlack', lo=True); [k.pf(.45 + 1.1 * i, .45 + 1.1 * i + r.uniform(.35, .75), 2.70 - .10 * j, 2.73 - .10 * j, 2.953, 'Paper') for j in range(7)]
    counter(k, .5, 3.4, 1.75, 2.3, 1.02, 'WoodDark', 'StoneLight', panels=5); k.lo.box(.5, 3.4, 1.75, 2.3, .02, 1.02, 'WoodDark', skip='db')
    # pastry case, espresso machine, till, cups
    k.box(.62, 1.62, 1.80, 2.22, 1.04, 1.09, 'Chrome', skip='db'); k.box(.62, 1.62, 1.80, 2.22, 1.42, 1.45, 'Chrome', skip='b', bv=.006); k.pf(.64, 1.60, 1.09, 1.42, 1.81, 'Glass')
    for j, zz in enumerate((1.095, 1.26)):
        k.box(.64, 1.60, 1.84, 2.2, zz - .008, zz, 'GlassFrost', skip='blr')
        for i in range(9): k.hlathe([(.04, .0), (.045, .03), (0, .055)], 4, r.choice(['Wood', 'FabricRed', 'Paper', 'WoodDark']), .72 + .10 * i, 1.95 + .06 * (i % 2), zz)
    k.box(2.0, 2.75, 1.86, 2.24, 1.04, 1.46, 'Chrome', bv=.02, skip='bd'); k.box(2.05, 2.70, 1.80, 1.87, 1.36, 1.44, 'PaintBlack', bv=.01, skip='b'); k.box(2.02, 2.73, 1.78, 1.88, 1.04, 1.07, 'Steel', skip='b')
    for i in range(3): k.cyl((2.15 + .22 * i, 1.83, 1.36), (2.15 + .22 * i, 1.83, 1.27), .028, 8, 'Steel'); k.cyl((2.15 + .22 * i, 1.83, 1.30), (2.15 + .22 * i, 1.70, 1.28), .011, 5, 'PaintBlack')
    for i in range(6): k.hlathe([(.025, 0), (.036, .06)], 5, 'PaintWhite', 2.08 + .12 * i, 2.05, 1.46)
    till(k, 3.1, 2.02, 1.04)
    for j in range(2):
        zz = 1.35 + .33 * j; k.box(-3.3, -.2, 2.72, 2.98, zz - .03, zz, 'Wood', skip='b', bv=.006)
        for i in range(14):
            x = -3.15 + .21 * i
            if r.random() < .6: k.hlathe([(.04, 0), (.055, .10)], 5, r.choice(['PaintWhite', G, 'Paper', 'FabricRed']), x, 2.84, zz)
            else: k.hlathe([(.04, 0), (.04, .15), (.014, .2), (.014, .27)], 4, r.choice(['PaintGreen', 'WoodDark', 'PaintBlack']), x, 2.84, zz)
    for (x, y) in ((-2.9, .95), (-1.55, 1.15), (-2.35, 2.05), (1.8, .85), (3.05, .95)):
        table(k, x, y, .33); a = r.uniform(0, 3); chair(k, x + .52 * math.cos(a), y + .42 * math.sin(a), a - math.pi / 2, 'Wood'); chair(k, x - .52 * math.cos(a), y - .42 * math.sin(a), a + math.pi / 2, 'Wood')
        k.lathe([(.06, 0), (.075, .01), (0, .006)], 8, 'PaintWhite', x - .1, y - .05, .762); k.lathe([(.025, 0), (.038, .06), (0, .03)], 6, 'PaintWhite', x - .1, y - .05, .768)
        if k.lo: k.lo.box(x - .3, x + .3, y - .3, y + .3, .70, .76, 'Wood', skip='bdlr')
    for i in range(4): pendant(k, .8 + .8 * i, 1.95, 3.28, .95, 'PaintBlack', .15)
    for (x, y) in ((-2.9, .95), (-1.55, 1.15), (-2.35, 2.05)): pendant(k, x, y, 3.28, 1.1, 'Brass', .17)
    plant(k, r, -3.5, 2.55, 1.5, 'StoneLight'); picture(k, -3.0, -2.2, 2.0, 2.75, 3.0, 'PaintRed'); picture(k, -1.9, -1.3, 2.05, 2.75, 3.0, 'PaintBlue')

def shop_01(k, r):     # clothing
    pilaster(k, 'StoneDark', 'StoneDark', style='plain', zb=.12); cornice(k, 'StoneDark', 1); fascia(k, 'StoneDark', 'PaintBlack', 'Alu', mould=False)
    for s in (1, -1):
        with k.at(sx=s):
            k.box(-3.72, -1.0, -.06, .16, 0, .14, 'StoneDark', bv=.01, skip='bdlr', lo=True)
            glazing(k, -3.72, -1.0, .14, 3.3, .05, xs=[-2.36], mat='AluDark', w=.05, d=.12)
            updown(k, -3.86, 2.5, -.10, 'AluDark', .34, .06)
    glazing(k, -1.0, 1.0, 2.52, 3.3, .05, mat='AluDark', w=.05, d=.12)
    for x in (-.97, .97): k.vbar(x, .06, 0, 2.52, -.02, .10, 'AluDark', lo='f')
    door(k, -.94, -.005, .02, 2.52, .05, 'AluDark', hand='r', handle='long', kick=None, rail=.12, stile=.06, hmat='Steel'); door(k, .005, .94, .02, 2.52, .05, 'AluDark', hand='l', handle='long', kick=None, rail=.12, stile=.06, hmat='Steel')
    threshold(k, -.95, .95, -.02, .12); floor_mat(k, 0, w=1.8)
    k.box(-1.9, 1.9, -1.15, -.05, 3.30, 3.40, 'AluDark', bv=.012, skip='b', lo=True)
    for i in range(5): k.disc(-1.5 + .75 * i, -.6, 3.298, .05, 'LightWarm', 10); k.lathe([(.07, 0), (.07, -.006), (.05, -.006)][::-1], 10, 'Steel', -1.5 + .75 * i, -.6, 3.30)
    for x in (-1.7, 1.7): k.cyl((x, -1.05, 3.40), (x, -.06, 4.05), .012, 6, 'Steel', caps=False); k.box(x - .05, x + .05, -.07, -.04, 3.99, 4.11, 'Steel', bv=.006, skip='b')
    blade_sign(k, -3.86, 2.95, 3.6, board='PaintBlack', frame='Steel', yw=-.10)
    shell(k, 'Wood', 'PaintWhite', 'PaintWhite', y0=.14, panels=(3, 1), ps=(1.6, .10), skirting='PaintBlack', crown=False)
    for s in (1, -1):
        with k.at(sx=s): k.box(-3.6, -1.25, .22, .95, .02, .18, 'PaintWhite', bv=.01, skip='d', lo='bd')
    mannequin(k, -3.1, .55, .2, 'PaintRed', 'PaintBlack', z=.18); mannequin(k, -2.3, .62, -.15, 'Fabric', 'PaintBlue', z=.18, arm=.6); mannequin(k, -1.6, .55, -.4, 'PaintBlack', 'FabricRed', z=.18, dress=True)
    mannequin(k, 1.75, .58, .35, 'PaintBlue', 'PaintWhite', z=.18); mannequin(k, 2.75, .55, -.1, 'PaintGreen', 'Fabric', z=.18, dress=True, arm=.5)
    if k.lo:
        for (x, m) in ((-3.1, 'PaintRed'), (-2.3, 'Fabric'), (-1.6, 'FabricRed'), (1.75, 'PaintBlue'), (2.75, 'PaintGreen')): k.lo.box(x - .17, x + .17, .48, .66, .5, 1.6, m, skip='bd')
    for (x, y, a) in ((-2.7, 1.75, .1), (-.1, 2.3, 0), (2.3, 1.7, -.15)): clothes_rack(k, r, x, y, 1.5, 1.4, a, pack=.09)
    if k.lo:
        for (x, m) in ((-2.7, 'PaintBlue'), (-.1, 'Fabric'), (2.3, 'PaintRed')): k.lo.box(x - .7, x + .7, 1.6, 2.2, .5, 1.35, m, skip='bd')
    table_sq(k, 0, 1.35, 1.2, .62, .8, 'Wood', 'PaintBlack')
    for i in range(4):
        for j in range(r.randint(3, 5)): k.box(-.52 + .27 * i, -.30 + .27 * i, 1.16, 1.46, .825 + j * .032, .852 + j * .032, r.choice(['PaintRed', 'PaintBlue', 'Fabric', 'PaintWhite', 'PaintBlack', 'PaintGreen']), skip='bd', bv=.006, ed='f')
    for x0 in (-3.7, 1.9):
        k.box(x0, x0 + 1.8, 2.72, 2.98, .3, 2.5, 'Wood', skip='bd'); k.pf(x0 + .04, x0 + 1.76, .34, 2.46, 2.715, 'PaintWhite')
        for j in range(5):
            zz = .40 + .42 * j; k.box(x0 + .04, x0 + 1.76, 2.5, 2.72, zz - .025, zz, 'Wood', skip='blr', bv=.004, ed='f'); k.pf(x0 + .05, x0 + 1.75, zz + .375, zz + .385, 2.712, 'LightPanel')
            for i in range(6):
                for q in range(r.randint(2, 5)): k.box(x0 + .08 + .28 * i, x0 + .30 + .28 * i, 2.52, 2.70, zz + q * .036, zz + q * .036 + .031, r.choice(['PaintRed', 'PaintBlue', 'Fabric', 'PaintWhite', 'PaintBlack', 'PaintGreen']), skip='bdlr')
    counter(k, 1.0, 1.75, 2.35, 2.8, 1.0, 'PaintWhite', 'StoneDark', panels=1); till(k, 1.35, 2.6, 1.02)
    k.frame(-1.5, -.8, .25, 2.2, 2.93, 2.99, .05, 'WoodDark'); k.pf(-1.46, -.84, .29, 2.16, 2.955, 'Chrome'); k.pf(-.6, .9, 1.7, 2.9, 2.985, 'PaintBlack', lo=True)
    for y in (.75, 1.6, 2.3): spots(k, [-3.1 + 1.24 * i for i in range(6)], y, 3.28)

def shop_02(k, r):     # convenience store
    pilaster(k, 'PaintWhite', 'Tile', style='plain', zb=.5); cornice(k, 'Alu', 1)
    fascia(k, 'PaintRed', 'LightPanel', 'Alu', mould=False)
    k.pf(-3.72, 3.72, 3.34, 3.40, -.053, 'PaintWhite'); k.pf(-3.72, 3.72, 4.22, 4.26, -.053, 'PaintGreen')
    bulkhead(k, -3.72, 1.0, .5, 'Tile', kind='tile', sill='Alu')
    glazing(k, -3.72, 1.0, .5, 3.3, .05, xs=[-2.54, -1.36, -.18], zs=[2.62], mat='Alu', w=.06)
    glazing(k, 1.0, 3.72, 2.45, 3.3, .05, xs=[2.36], mat='Alu', w=.06)
    k.box(1.0, 3.72, -.06, .16, 2.28, 2.45, 'Alu', bv=.01, skip='b', lo=True); k.box(2.2, 2.52, -.085, -.06, 2.33, 2.40, 'PaintBlack', bv=.006, skip='b')
    for x in (1.04, 3.68): k.vbar(x, .08, 0, 2.28, -.02, .12, 'Alu', lo='f')
    for (a, b, y, h) in ((1.08, 1.75, .03, 'r'), (1.72, 2.36, .075, 'r'), (2.36, 3.0, .075, 'l'), (2.97, 3.64, .03, 'l')):
        k.frame(a, b, .02, 2.28, y - .02, y + .02, .05, 'Alu'); k.pf(a + .045, b - .045, .065, 2.235, y, 'Glass'); k.pf(a + .05, b - .05, 1.02, 1.14, y - .003, 'GlassFrost')
        if y > .05: k.pf((a + b) / 2 - .09, (a + b) / 2 + .09, 1.38, 1.56, y - .004, 'PaintGreen')
    k.lo.pf(1.08, 3.64, .06, 2.28, .05, 'Glass'); k.lo.vbar(2.36, .08, 0, 2.28, .02, .06, 'Alu', lo=False)
    threshold(k, 1.05, 3.67, -.03, .14); floor_mat(k, 2.36, w=2.2)
    for (a, b, c, d, m) in ((-3.55, -2.75, .62, 1.75, 'PaintRed'), (-2.35, -1.65, .62, 1.6, 'PaintBlue'), (-1.2, -.35, .62, 1.75, 'PaintGreen'), (-.05, .75, 1.55, 2.5, 'PaintRed'), (-2.4, -1.5, 2.7, 3.2, 'PaintBlue')): poster(k, a, b, c, d, .042, m, lo=True)
    # outside: ice chest, news boxes, bin
    k.box(-3.5, -2.1, -.85, -.10, .06, 1.15, 'PaintWhite', bv=.03, skip='d', lo='bd'); k.box(-3.46, -2.14, -.865, -.85, .72, 1.08, 'PaintBlue', bv=.006, skip='b')
    for x in (-3.4, -2.2): k.box(x - .04, x + .04, -.8, -.15, 0, .06, 'PaintBlack', skip='d')
    k.box(-3.42, -2.82, -.87, -.85, .16, .66, 'Alu', bv=.008, skip='b'); k.box(-2.78, -2.18, -.87, -.85, .16, .66, 'Alu', bv=.008, skip='b'); pull(k, -2.9, -.87, .3, .55, 'Steel', .012, .04); pull(k, -2.7, -.87, .3, .55, 'Steel', .012, .04)
    for (x, m) in ((-1.75, 'PaintRed'), (-1.25, 'PaintBlue')):
        k.box(x - .21, x + .21, -.52, -.12, .35, 1.12, m, bv=.02, skip='d'); k.box(x - .03, x + .03, -.35, -.29, .05, .35, 'Steel', skip='td'); k.box(x - .18, x + .18, -.50, -.14, 0, .05, 'Steel', bv=.01, skip='d'); k.frame(x - .17, x + .17, .62, 1.05, -.535, -.515, .03, 'Steel'); k.pf(x - .14, x + .14, .65, 1.02, -.523, 'GlassFrost'); k.box(x - .06, x + .06, -.56, -.52, .5, .56, 'Chrome', bv=.008, skip='b')
    k.lathe([(0, 0), (.21, 0), (.23, .04), (.24, .72), (.25, .74), (.25, .80), (.20, .88), (.10, .90)], 14, 'Steel', .55, -.42, 0); k.lathe([(.10, .90), (.10, .80), (0, .80)], 14, 'PaintBlack', .55, -.42, 0)
    shell(k, 'Tile', 'PaintWhite', 'PaintWhite', y0=.14, panels=(4, 2), ps=(1.2, .30), skirting='PaintBlack', crown=False)
    for i in range(4): fridge(k, r, -3.85 + 1.22 * i, -2.64 + 1.22 * i, 2.4, 2.98, 2.15, n=2)
    k.lo.box(-3.85, 1.03, 2.4, 2.98, .02, 2.17, 'PaintBlack', skip='bdl'); k.lo.pf(-3.8, .98, 1.92, 2.13, 2.39, 'LightPanel'); [k.lo.pf(-3.7 + .62 * i, -3.2 + .62 * i, .3, 1.7, 2.39, ['PaintRed', 'PaintBlue', 'PaintGreen', 'Plastic'][i % 4]) for i in range(8)]
    gondola(k, r, -2.6, .85, 1.7, 1.35, mats=('PaintRed', 'PaintBlue', 'Paper', 'PaintGreen', 'Wood', 'Plastic')); gondola(k, r, -.6, .9, 1.7, 1.35, mats=('PaintRed', 'Paper', 'PaintBlue', 'Wood', 'PaintWhite')); gondola(k, r, -1.6, 1.7, 2.0, 1.35)
    for (x, y, w) in ((-2.6, .85, .85), (-.6, .9, .85), (-1.6, 1.7, 1.0)): k.lo.box(x - w, x + w, y - .15, y + .2, .02, 1.37, 'Paper', skip='bd')
    counter(k, 1.5, 3.4, 2.05, 2.5, 1.0, 'PaintRed', 'PaintWhite', panels=3); k.lo.box(1.5, 3.4, 2.05, 2.5, .02, 1.02, 'PaintRed', skip='bd'); till(k, 2.4, 2.3, 1.02)
    for j in range(4): k.box(1.6, 3.8, 2.80, 2.98, 1.2 + .34 * j, 1.22 + .34 * j, 'PaintWhite', skip='blr'); goods(k, r, 1.65, 3.75, 2.80, 2.95, 1.22 + .34 * j, .26, ('PaintRed', 'PaintWhite', 'PaintBlue', 'PaintGreen', 'Brass'), .95, kinds='b')
    k.box(1.6, 3.8, 2.75, 2.8, 2.6, 2.9, 'PaintBlack', skip='b'); k.pf(1.65, 3.75, 2.63, 2.87, 2.745, 'LightPanel'); monitor(k, 1.75, 2.3, 1.02, .34, .26); goods(k, r, 2.75, 3.35, 2.1, 2.3, 1.02, .22, ('PaintRed', 'PaintBlue', 'Brass', 'PaintGreen'), .9)
    tv(k, 2.9, 3.5, 2.3, 2.62, 2.7)

def slot_bank(k, r, xs, y, glows, rz=0):
    for i, x in enumerate(xs): slot_machine(k, x, y, rz, glows[i % len(glows)], r.choice(['PaintBlack', 'PaintRed', 'PaintBlue']))

def shop_03(k, r):     # casino entrance
    pilaster(k, 'StoneLight', 'StoneDark', style='cap', zt=3.4)
    # wall behind the canopy + gilded sign wall
    k.pf(-4, 4, 3.3, 4.36, .0, 'PaintRed', lo=True); k.pd(-3.72, 3.72, 0, .75, 3.3, 'Brass', lo=True); cornice(k, 'Brass', 2, 4.30)
    k.frame(-2.86, 2.86, 3.44 + .52, 4.28, -.06, 0, .05, 'Brass'); k.pf(-2.82, 2.82, 4.0, 4.24, -.03, 'PaintBlack'); k.meta['sign'] = dict(rect=[-2.82, 4.0, 2.82, 4.24], y=-.03, board='PaintBlack')
    # canopy
    zc0, zc1, yc = 3.36, 3.92, -1.56
    k.box(-3.98, 3.98, yc + .06, 0, zc0 + .03, zc1 - .03, 'PaintRed', skip='b', lo=True)
    for (z, h) in ((zc0 + .05, .10), (zc1 - .05, .10)):
        k.box(-4.0, 4.0, yc, yc + .10, z - h / 2, z + h / 2, 'Brass', bv=.02, skip='b')
        for s in (1, -1):
            with k.at(sx=s): k.box(-4.0, -3.92, yc + .10, 0, z - h / 2, z + h / 2, 'Brass', bv=.015, skip='bfr')
    n = 16
    for i in range(n):
        x = -3.9 + 7.8 * (i + .5) / n; k.rsweep(x - .22, x + .22, zc0 + .13, zc1 - .13, [(0, yc + .06), (.01, yc + .03), (.04, yc + .03), (.05, yc + .05)], 'Brass')
        k.bulb(x, yc + .058, (zc0 + zc1) / 2, .07, 'LightWarm')
    for i in range(36):
        x = -3.9 + 7.8 * i / 35; k.bulb(x, yc, zc0 + .05, .034, 'LightWarm'); k.bulb(x, yc, zc1 - .05, .034, 'LightWarm')
    k.box(-3.95, 3.95, yc + .1, 0, zc0 - .0, zc0 + .04, 'Brass', skip='tb', lo=False)
    for i in range(8):
        for j in range(3):
            x = -3.43 + .98 * i; y = -1.28 + .47 * j     # coffers
            with k.at(x, y, zc0, rx=rad(90)): k.rsweep(-.42, .42, -.20, .20, [(0, 0), (.015, -.03), (.05, -.03), (.065, 0)], 'Brass')
            for q in (-.2, 0, .2): k.bulb(x + q, y, zc0, .045, 'LightWarm', 'd')
    if k.lo: k.lo.pd(-3.95, 3.95, yc, 0, zc0, 'LightWarm'); k.lo.pf(-4, 4, zc0 - .0, zc0 + .10, yc - .002, 'LightWarm'); k.lo.pf(-4, 4, zc1 - .1, zc1, yc - .002, 'LightWarm'); k.lo.pf(-4, 4, zc0 + .1, zc1 - .1, yc, 'PaintRed')
    k.tube([(-3.75, .0 - .03, zc1 + .06), (3.75, -.03, zc1 + .06)], .014, 6, 'NeonPink'); k.tube([(-3.75, -.03, 4.28), (3.75, -.03, 4.28)], .014, 6, 'NeonPink')
    for s in (-1, 1): k.tube([(s * 3.75, -.03, zc1 + .06), (s * 3.75, -.03, 4.28)], .014, 6, 'NeonPink')
    # columns and door bays
    for x in (-3.55, -1.2, 1.2, 3.55):
        k.box(x - .24, x + .24, -.22, .26, 0, .26, 'StoneDark', bv=.02, skip='d', lo='bd'); k.lathe([(.22, .26), (.22, .31), (.18, .37), (.165, 2.86), (.19, 2.90), (.17, 2.95), (.21, 3.04), (.26, 3.18)], 14, 'Brass', x, .02, 0)
        k.box(x - .27, x + .27, -.25, .29, 3.18, 3.36, 'Brass', bv=.02, skip='t', lo='bt'); 
        for i in range(5): a = PI2 * (i + .5) / 10 + math.pi; k.octa(x + .235 * math.cos(a), .02 + .235 * math.sin(a), 3.07, .025, 'LightWarm')
        if k.lo: k.lo.prism([(x + .17 * math.cos(PI2 * i / 6), .02 + .17 * math.sin(PI2 * i / 6)) for i in range(6)], 'z', .26, 3.18, 'Brass', caps=False)
    for (a, b) in ((-3.31, -1.44), (-.96, .96), (1.44, 3.31)):
        y = .55; glazing(k, a, b, 2.55, 3.3, y, xs=[(a + b) / 2], mat='Bronze', w=.07); m = (a + b) / 2
        for x in (a + .05, b - .05): k.vbar(x, .10, 0, 2.55, y - .09, y + .06, 'Bronze', lo='f')
        door(k, a + .10, m - .005, .02, 2.55, y, 'Bronze', hand='r', handle='long', hmat='Brass', kick='Brass', closer=False); door(k, m + .005, b - .10, .02, 2.55, y, 'Bronze', hand='l', handle='long', hmat='Brass', kick='Brass', closer=False)
        threshold(k, a, b, y - .08, y + .08); floor_mat(k, m, -.55, .42, 1.6, 'FabricRed')
    for (a, b) in ((-3.95, -3.31), (-1.44, -.96), (.96, 1.44), (3.31, 3.95)): k.pf(a, b, 0, 3.3, .06, 'StoneLight', lo=True)
    for x in (-3.31, -.96, 1.44): k.pr(x, .06, .62, 0, 3.3, 'StoneLight', lo=True)
    for x in (-1.44, .96, 3.31): k.pl(x, .06, .62, 0, 3.3, 'StoneLight', lo=True)
    k.pu(-3.95, 3.95, -.1, .62, .012, 'StoneDark', lo=True)
    shell(k, 'Carpet', 'PaintRed', 'WoodDark', y0=.66, panels=(4, 2), ps=(0, 0), glow='LightWarm', skirting='Brass', ceil='PaintBlack', wainscot='WoodDark', lol=False)
    for i in range(3): k.frame(-3.6 + 2.5 * i, -1.4 + 2.5 * i, 1.35, 2.75, 2.92, 2.99, .06, 'Brass'); k.pf(-3.55 + 2.5 * i, -1.45 + 2.5 * i, 1.4, 2.7, 2.95, ['Screen', 'NeonPink', 'Screen'][i] if i != 1 else 'Chrome', lo=True)
    G = ('NeonPink', 'NeonBlue', 'LightWarm')
    slot_bank(k, r, (-3.2, -2.5, -1.8), 2.45, G); slot_bank(k, r, (1.8, 2.5, 3.2), 2.45, G[::-1]); slot_bank(k, r, (-.75, .75), 2.5, ('NeonBlue', 'NeonPink'))
    if k.lo:
        for x in (-3.2, -2.5, -1.8, 1.8, 2.5, 3.2, -.75, .75): k.lo.box(x - .3, x + .3, 2.2, 2.7, .02, 1.8, 'PaintBlack', skip='bdtlr'); k.lo.pf(x - .22, x + .22, .95, 1.6, 2.19, 'Screen')
    chandelier(k, 0, 1.6, 3.28, .55, tiers=2, n=7, drop=.35)
    for (x, y) in ((-1.2, 1.1), (-1.2, 1.9), (1.2, 1.1), (1.2, 1.9)): rope_post(k, x, y, .02)
    rope(k, -1.2, 1.1, -1.2, 1.9); rope(k, 1.2, 1.1, 1.2, 1.9)

def shop_04(k, r):     # hotel lobby with a revolving door
    pilaster(k, 'StoneLight', 'StoneDark', style='blocks', w=.45); cornice(k, 'StoneLight', 2); fascia(k, 'StoneLight', 'Bronze', 'Bronze', z0=3.42, x0=-3.55, x1=3.55)
    for s in (1, -1):
        with k.at(sx=s):
            k.box(-3.55, -1.15, -.05, .16, 0, .16, 'StoneDark', bv=.012, skip='bdlr', lo=True)
            glazing(k, -3.55, -1.15, .16, 3.42, .05, xs=[-2.75, -1.95], zs=[2.6], mat='Bronze', w=.065, d=.12)
            planter(k, r, -3.3, -1.7, -.62, -.18, .55, 'StoneDark', n=8, hh=.42)
            updown(k, -3.78, 2.45, -.11, 'Bronze', .4, .07)
    # revolving door drum
    R, yc = 1.05, .62
    n = 18
    P = lambda a, rr=R: (rr * math.cos(a), yc + rr * math.sin(a))
    def arc(a0, a1, m, z0, z1, rr, mat, inward=False):
        ps = [P(a0 + (a1 - a0) * i / m, rr) for i in range(m + 1)]; v = [(p[0], p[1], z) for z in (z0, z1) for p in ps]
        k.add(v, [((i, i + 1, m + 2 + i, m + 1 + i)[::-1] if inward else (i, i + 1, m + 2 + i, m + 1 + i)) for i in range(m)], mat, 1)
    for (a0, a1) in ((rad(125), rad(235)), (rad(-55), rad(55))):
        arc(a0, a1, 7, .10, 2.42, R, 'Glass'); arc(a0, a1, 7, .10, 2.42, R - .012, 'Glass', True); arc(a0, a1, 7, .0, .12, R + .02, 'Bronze'); arc(a0, a1, 7, .0, .12, R - .03, 'Bronze', True)
        for a in (a0, (a0 + a1) / 2, a1): p = P(a); k.cyl((p[0], p[1], 0), (p[0], p[1], 2.45), .035, 8, 'Bronze', caps=False)
    for (z0, z1) in ((2.42, 2.78),): arc(0, PI2, 24, z0, z1, R + .05, 'Bronze'); k.add([(P(PI2 * i / 24, R + .05)[0], P(PI2 * i / 24, R + .05)[1], z1) for i in range(24)], [tuple(range(24))], 'Bronze'); k.add([(P(PI2 * i / 24, R + .05)[0], P(PI2 * i / 24, R + .05)[1], z0) for i in range(24)], [tuple(reversed(range(24)))], 'PaintWhite'); arc(0, PI2, 24, 2.50, 2.53, R + .065, 'Brass'); arc(0, PI2, 24, 2.67, 2.70, R + .065, 'Brass')
    for q in range(4): k.disc(.5 * math.cos(q * PI2 / 4), yc + .5 * math.sin(q * PI2 / 4), 2.417, .06, 'LightWarm', 8)
    k.cyl((0, yc, 0), (0, yc, 2.42), .045, 8, 'Bronze', caps=False)
    for q in range(4):
        with k.at(0, yc, 0, rz=rad(28 + 90 * q)):
            k.frame(.04, R - .04, .03, 2.40, -.02, .02, .06, 'Bronze'); k.pf(.09, R - .09, .08, 2.34, 0, 'Glass'); k.pb(.09, R - .09, .08, 2.34, .001, 'Glass')
            with k.at(R, 0, 0, rz=math.pi): k.frame(.04, R - .04, .03, 2.40, -.02, .02, .06, 'Bronze')
            with k.at(sx=1): k.box(.2, R - .2, -.07, -.04, .98, 1.04, 'Brass', bv=.01)
    k.pu(-1.15, 1.15, -.45, 1.75, .014, 'StoneDark', lo=True); k.lathe([(1.0, .016), (0, .016)], 20, 'Carpet', 0, yc, 0)
    for s in (-1, 1): 
        with k.at(sx=s): k.vbar(-1.12, .10, 0, 3.42, -.03, .12, 'Bronze', lo='f'); k.pf(-1.07, -.98, .0, 2.78, .06, 'Bronze')
    glazing(k, -1.07, 1.07, 2.78, 3.42, .05, xs=[0], mat='Bronze', w=.05)
    if k.lo:
        k.lo.pf(-1.07, 1.07, 2.42, 2.78, .0, 'Bronze'); k.lo.pf(-.95, .95, 0, 2.42, .05, 'Glass'); 
        for x in (-.95, 0, .95): k.lo.pf(x - .05, x + .05, 0, 2.42, -.02, 'Bronze')
    # glass canopy on tie rods
    for x in (-1.75, 0, 1.75): k.box(x - .03, x + .03, -1.5, -.05, 3.46, 3.56, 'Bronze', bv=.008, skip='b'); k.cyl((x, -1.35, 3.56), (x, -.1, 4.22), .012, 6, 'Steel', caps=False); k.ball(x, -1.35, 3.56, .03, 'Steel', 6, 4)
    k.box(-2.0, 2.0, -1.55, -1.49, 3.44, 3.58, 'Bronze', bv=.012, lo='b'); k.box(-2.0, 2.0, -1.5, -.06, 3.565, 3.585, 'GlassFrost', skip='bf', lo='b')
    for x in (-.9, .9):
        for y in (-1.1, -.45): k.lathe([(.07, 3.565), (.07, 3.53), (.05, 3.53)][::-1], 8, 'Bronze', x, y, 0); k.disc(x, y, 3.54, .055, 'LightWarm', 8)
    floor_mat(k, 0, -1.4, -.5, 1.8, 'FabricRed')
    shell(k, 'Tile', 'StoneLight', 'WoodDark', y0=.16, zc=3.4, panels=(4, 2), ps=(0, 0), glow='LightWarm', skirting='StoneDark')
    m = 34
    for i in range(m): x = -3.0 + 6.0 * (i + .5) / m; k.vbar(x, .07, .14, 3.25, 2.94, 2.99, 'Wood', c=.008)
    with k.at(0, 2.97, 2.35, rx=rad(90)): k.lathe([(.48, 0), (.48, .03), (.42, .04), (.40, .02), (0, .02)], 18, 'Brass')
    counter(k, -1.6, 1.6, 2.2, 2.62, 1.12, 'Wood', 'StoneLight', panels=6); k.pf(-1.62, 1.62, .03, .10, 2.235, 'LightWarm', lo=True); k.lo.box(-1.6, 1.6, 2.2, 2.62, .1, 1.14, 'Wood', skip='bd')
    for x in (-.9, .9): monitor(k, x, 2.48, 1.14, .46, .28, rad(180)); k.lathe([(.06, 0), (.06, .015), (.012, .03), (.012, .30)], 8, 'Brass', x + .42, 2.45, 1.14); k.lathe([(.14, .28), (.09, .46)], 10, 'Fabric', x + .42, 2.45, 1.14); k.lathe([(.085, .45), (.13, .285)], 10, 'LightWarm', x + .42, 2.45, 1.14)
    for (x, s) in ((-2.6, 1), (2.6, -1)):
        k.box(x - 1.1, x + 1.1, .75, 2.05, .021, .032, 'Carpet', skip='d'); sofa(k, x, 1.75, 1.7, 0, 'Fabric', pil='FabricRed'); sofa(k, x + s * -.85, 1.02, .85, rad(90) * s, 'FabricRed', cush=1); table(k, x + .15 * s, 1.0, .34, .42, 'StoneDark', 'Brass'); k.lathe([(.03, 0), (.06, .08), (.03, .16), (.04, .2)], 8, 'PaintBlue', x + .15 * s, 1.0, .44); leaves(k, r, x + .15 * s, 1.0, .62, .02, .06, 8, .16, .05)
        if k.lo: k.lo.box(x - .85, x + .85, 1.4, 2.1, .1, .75, 'Fabric', skip='bd')
    chandelier(k, -2.4, 1.4, 3.4, .5, tiers=2, n=8, drop=.35); chandelier(k, 2.4, 1.4, 3.4, .5, tiers=2, n=8, drop=.35)
    for x in (-3.5, 3.5): plant(k, r, x, 2.5, 1.7, 'StoneDark', n=20, R=.22)
    x, y = 1.75, .62 + 1.1        # luggage trolley
    k.box(x - .45, x + .45, y - .28, y + .28, .18, .24, 'FabricRed', bv=.015, skip='d')
    for a in (-1, 1):
        k.tube([(x - .43, y + a * .26, .2), (x - .43, y + a * .26, 1.45), (x - .25, y + a * .26, 1.78), (x + .25, y + a * .26, 1.78), (x + .43, y + a * .26, 1.45), (x + .43, y + a * .26, .2)], .018, 5, 'Brass', caps=False)
        for b in (-1, 1): k.cyl((x + b * .36, y + a * .22 - .02, .10), (x + b * .36, y + a * .22 + .02, .10), .08, 8, 'Rubber')
    k.box(x - .3, x + .22, y - .18, y + .2, .24, .62, 'WoodDark', bv=.03, skip='d'); k.box(x - .22, x + .12, y - .14, y + .16, .62, .86, 'PaintBlue', bv=.03, skip='d')
def shop_05(k, r):     # restaurant with booths
    W = 'WoodDark'
    pilaster(k, 'Brick', 'StoneDark', w=.40, style='plain'); cornice(k, 'StoneLight', 0); fascia(k, 'Brick', W, 'Brass', x0=-3.6, x1=3.6, mould=False); k.hbar(-3.6, 3.6, 3.36, .12, -.10, -.05, 'StoneLight', c=.012, lo='f')
    for s in (1, -1):
        with k.at(sx=s):
            k.pf(-3.6, -.95, 0, .62, -.04, 'Brick', lo=True); k.prism([(.16, .70), (-.11, .685), (-.12, .675), (-.12, .63), (-.10, .62), (-.04, .62)], 'x', -3.6, -.95, 'StoneLight', caps=False, closed=False, lo=True); k.hbar(-3.6, -.95, .09, .18, -.07, -.04, 'StoneDark', c=.015)
            k.box(-.95, -.83, -.08, .2, 0, 3.3, 'Brick', skip='tdb', lo=True)
            glazing(k, -3.6, -.95, .70, 3.3, .07, xs=[-2.275], zs=[2.55], mat=W, w=.085, mw=.11)
            for (a, b) in ((-3.515, -2.33), (-2.22, -1.035)):      # glazing bars
                for x in (a + (b - a) / 3, a + 2 * (b - a) / 3): k.vbar(x, .03, .785, 2.495, .035, .07, W, c=.008)
                for z in (1.355, 1.925): k.hbar(a, b, z, .03, .040, .07, W, c=.008)
                for x in (a + (b - a) / 3, a + 2 * (b - a) / 3): k.vbar(x, .03, 2.605, 3.215, .035, .07, W, c=.008)
            awning(k, -3.56, -1.0, 3.34, 2.95, -1.05, mats=('FabricRed',), stripes=8, val=.18)
            lantern(k, -3.8, 2.3, -.10, 'PaintBlack', glow='LightWarm')
            for (a, b) in ((-3.4, -2.4), (-2.15, -1.15)): planter(k, r, a, b, -.30, -.12, .22, W, z=.70 - .22 + .05, n=4, lo=False, hh=.16)
    for x in (-.80, .80): k.vbar(x, .10, 0, 3.3, .0, .14, W, lo='f')
    k.hbar(-.75, .75, 2.5, .14, .02, .14, W, c=.015, lo='f'); k.pf(-.75, .75, 2.57, 3.3, .08, 'Glass', lo=True); k.vbar(0, .04, 2.57, 3.3, .04, .08, W)
    with k.at(0, .05, 2.6):      # fan light
        for a in range(1, 6): k.cyl((0, 0, 0), (.72 * math.cos(math.pi * a / 6), 0, .62 * math.sin(math.pi * a / 6)), .014, 5, W, caps=False)
    door(k, -.75, -.005, .02, 2.43, .08, W, hand='r', handle='long', kick='Brass', hmat='Brass', mid=.8, panel=W, stile=.11); door(k, .005, .75, .02, 2.43, .08, W, hand='l', handle='long', kick='Brass', hmat='Brass', mid=.8, panel=W, stile=.11)
    threshold(k, -.8, .8, 0, .16); floor_mat(k, 0, w=1.4)
    # menu case beside the door, blade sign
    for s in (1,):
        k.box(-.945, -.835, -.095, -.08, 1.15, 1.75, 'Brass', bv=.006, skip='b'); k.pf(-.935, -.845, 1.18, 1.72, -.097, 'Paper')
    blade_sign(k, 3.8, 3.0, 3.6, board='WoodDark', frame='PaintBlack', yw=-.10, shape='rect', y1=-.9)
    shell(k, 'Wood', 'Fabric', 'PaintRed', y0=.16, panels=(4, 1), ps=(0, 0), glow='LightWarm', skirting=W, wainscot=W)
    for (x, y) in ((-2.75, 1.0), (2.75, 1.0), (-2.75, 2.35)):
        booth(k, x, y, 1.1)
        if k.lo: k.lo.box(x - 1, x + 1, y - .5, y + .5, .02, 1.1, 'FabricRed', skip='bd')
        pendant(k, x, y, 3.28, 1.35, 'Brass', .2)
    counter(k, .6, 3.5, 2.15, 2.6, 1.08, W, 'StoneDark', panels=5); k.lo.box(.6, 3.5, 2.15, 2.6, .02, 1.1, W, skip='bd')
    for i in range(4): stool(k, 1.0 + .7 * i, 1.85)
    for j in range(2):
        zz = 1.45 + .4 * j; k.box(.7, 3.4, 2.80, 2.98, zz - .03, zz, 'Wood', skip='b', bv=.006, ed='f')
        for i in range(20):
            if r.random() < .85: k.hlathe([(.036, 0), (.036, .16), (.013, .22), (.013, .29)], 4, r.choice(['PaintGreen', 'WoodDark', 'PaintBlack', 'GlassFrost', 'FabricRed']), .8 + .13 * i, 2.88, zz)
    for (a, b, c, d, m) in ((-3.5, -2.9, 1.5, 2.3, 'PaintBlue'), (-2.6, -1.7, 1.6, 2.4, 'PaintGreen'), (-1.35, -.75, 1.5, 2.3, 'Brass'), (-.4, .3, 1.55, 2.5, 'PaintBlack')): picture(k, a, b, c, d, 3.0, m)
    for x in (-.35, .35): table_sq(k, x * 2.4, 1.35, .62, .62, .74, 'Fabric', 'PaintBlack'); chair(k, x * 2.4, 1.85, 0, 'WoodDark'); chair(k, x * 2.4, .85, rad(180), 'WoodDark')
    for (x, y) in ((-.84, 1.35), (.84, 1.35)):
        k.lathe([(.085, 0), (.10, .01), (0, .006)], 9, 'PaintWhite', x - .12, y - .1, .762); k.lathe([(.085, 0), (.10, .01), (0, .006)], 9, 'PaintWhite', x + .14, y + .12, .762); k.lathe([(.03, 0), (.006, .015), (.006, .07), (.035, .11), (.03, .16)], 7, 'GlassFrost', x + .15, y - .12, .762); k.lathe([(.03, 0), (.03, .05), (0, .05)], 6, 'LightWarm', x, y, .762)
    for i in range(3): pendant(k, 1.2 + .9 * i, 2.3, 3.28, 1.0, 'PaintBlack', .13)
    plant(k, r, .28, 2.45, 1.5, 'StoneDark', n=18, R=.18)

def shop_06(k, r):     # pharmacy
    pilaster(k, 'PaintWhite', 'StoneDark', style='plain', zb=.3); cornice(k, 'Alu', 1); fascia(k, 'PaintGreen', 'PaintWhite', 'Alu', mould=False)
    k.hbar(-3.72, 3.72, 3.34, .06, -.07, -.05, 'Alu'); k.hbar(-3.72, 3.72, 4.26, .04, -.07, -.05, 'Alu')
    for s in (1, -1):
        with k.at(sx=s):
            for z in (1.3, 2.3, 3.3): k.box(-4.0, -3.72, -.101, -.09, z - .006, z + .006, 'PaintBlack', skip='bdtlr')
            bulkhead(k, -3.72, -1.2, .34, 'StoneLight', kind='stone', sill='Alu', n=3)
            glazing(k, -3.72, -1.2, .34, 2.98, .05, xs=[-2.88, -2.04], mat='Alu', w=.06)
            for (a, b) in ((-3.66, -2.91), (-2.85, -2.07), (-2.01, -1.26)): k.pf(a, b, .9, 1.02, .046, 'GlassFrost'); k.pf(a, b, 1.06, 1.10, .046, 'PaintGreen')
            # roller-shutter housing with the end of the curtain
            k.box(-3.72, -1.2, -.12, .12, 2.98, 3.30, 'Alu', bv=.015, skip='b', lo=True)
            for i in range(4): k.hbar(-3.70, -1.22, 2.965 - i * .022, .02, -.065, -.05, 'Steel', c=.006)
            for x in (-3.69, -1.23): k.box(x - .03, x + .03, -.09, -.0, .34, 2.98, 'Alu', skip='bdt')
    poster(k, -3.55, -3.0, 1.25, 2.5, .042, 'PaintGreen', lo=True); poster(k, 2.15, 2.75, 1.25, 2.5, .042, 'PaintBlue', lo=True); poster(k, 2.95, 3.5, 1.4, 2.5, .042, 'PaintRed', lo=True)
    k.box(-1.2, 1.2, -.10, .16, 2.36, 2.56, 'Alu', bv=.01, skip='b', lo=True); glazing(k, -1.2, 1.2, 2.56, 3.3, .05, xs=[0], mat='Alu', w=.06)
    k.box(-.18, .18, -.125, -.10, 2.42, 2.50, 'PaintBlack', bv=.006, skip='b')
    for x in (-1.16, 1.16): k.vbar(x, .08, 0, 2.36, -.02, .12, 'Alu', lo='f')
    for (a, b, y) in ((-1.12, -.56, .02), (-.60, -.0, .07), (.0, .60, .07), (.56, 1.12, .02)):
        k.frame(a, b, .02, 2.36, y - .02, y + .02, .05, 'Alu'); k.pf(a + .045, b - .045, .065, 2.315, y, 'Glass'); k.pf(a + .05, b - .05, .9, 1.02, y - .003, 'GlassFrost'); k.pf(a + .05, b - .05, 1.06, 1.10, y - .003, 'PaintGreen')
    k.lo.pf(-1.12, 1.12, .05, 2.36, .05, 'Glass'); k.lo.pf(-.04, .04, .05, 2.36, .02, 'Alu')
    threshold(k, -1.15, 1.15, -.04, .14); floor_mat(k, 0, w=1.9)
    # green cross on a bracket (glowing edge)
    def cross(a, b): return [(-b, -a), (b, -a), (b, -b), (a, -b), (a, b), (b, b), (b, a), (-b, a), (-b, b), (-a, b), (-a, -b), (-b, -b)]
    yc, zc, xc = -.62, 2.75, 3.86
    k.prism([(yc + p[0], zc + p[1]) for p in cross(.36, .13)], 'x', xc - .06, xc + .06, 'PaintGreen')
    for sgn in (1, -1):
        for q in (.30, .20):
            pts = cross(q, .13 * q / .36 + .02); n = len(pts)
            for i in range(n):
                p0, p1 = pts[i], pts[(i + 1) % n]; e0 = (p0[0] * .93, p0[1] * .93); e1 = (p1[0] * .93, p1[1] * .93); x = xc + sgn * .062
                v = [(x, yc + p0[0], zc + p0[1]), (x, yc + p1[0], zc + p1[1]), (x, yc + e1[0], zc + e1[1]), (x, yc + e0[0], zc + e0[1])]
                k.add(v, [(0, 1, 2, 3) if sgn > 0 else (3, 2, 1, 0)], 'LightPanel')
    k.box(xc - .03, xc + .03, yc + .36, -.10, zc - .04, zc + .04, 'Alu', skip='bf'); k.box(xc - .08, xc + .08, -.12, -.10, zc - .14, zc + .14, 'Alu', bv=.006, skip='b')
    if k.lo: k.lo.box(xc - .06, xc + .06, yc - .36, yc + .36, zc - .13, zc + .13, 'PaintGreen'); k.lo.box(xc - .06, xc + .06, yc - .13, yc + .13, zc - .36, zc + .36, 'PaintGreen')
    updown(k, -3.86, 2.5, -.10, 'Alu')
    shell(k, 'Tile', 'PaintWhite', 'PaintGreen', y0=.14, panels=(4, 2), ps=(1.2, .30), skirting='Alu', crown=False)
    M = ('PaintWhite', 'Paper', 'PaintBlue', 'PaintGreen', 'Plastic', 'PaintRed')
    shelf(k, r, -2.9, -1.35, 2.6, 2.98, 2.3, 5, 'PaintWhite', M, sign='PaintGreen', dens=.95, kinds='bbc'); shelf(k, r, 1.35, 2.9, 2.6, 2.98, 2.3, 5, 'PaintWhite', M, sign='PaintGreen', dens=.95, kinds='bbc')
    for (x, sg) in ((-3.86, 1), (3.86, -1)):
        with k.at(x, 1.6, 0, rz=rad(90) * sg): shelf(k, r, -1.0, 1.0, -.40, -.02, 1.9, 5, 'PaintWhite', M, dens=.95)
    gondola(k, r, -1.9, 1.25, 1.5, 1.3, mats=M); gondola(k, r, 1.9, 1.25, 1.5, 1.3, mats=M)
    if k.lo:
        for x in (-1.9, 1.9): k.lo.box(x - .75, x + .75, 1.05, 1.45, .02, 1.32, 'Paper', skip='bd'); k.lo.box(x * 1.12 - .78, x * 1.12 + .78, 2.6, 2.98, .02, 2.3, 'PaintWhite', skip='bd')
    counter(k, -1.1, 1.1, 2.1, 2.55, 1.05, 'PaintWhite', 'PaintGreen', panels=4); k.lo.box(-1.1, 1.1, 2.1, 2.55, .02, 1.07, 'PaintWhite', skip='bd'); till(k, -.5, 2.3, 1.07); till(k, .6, 2.3, 1.07)
    for j in range(5): k.box(-1.2, 1.2, 2.88, 2.98, 1.15 + .3 * j, 1.165 + .3 * j, 'PaintWhite', skip='blr'); goods(k, r, -1.15, 1.15, 2.88, 2.98, 1.165 + .3 * j, .24, M, .95, kinds='b')
    k.box(-1.0, 1.0, 2.2, 2.26, 2.75, 3.0, 'PaintGreen', bv=.006); k.pf(-.95, .95, 2.79, 2.96, 2.195, 'LightPanel')
    for x in (-.75, .75): k.cyl((x, 2.23, 3.0), (x, 2.23, 3.28), .01, 4, 'Steel', caps=False)
    k.lathe([(.16, 0), (.16, .04), (.03, .06), (.03, 1.1)], 8, 'Steel', -1.05, .75, .02); poster(k, -1.3, -.8, 1.0, 1.7, .74, 'PaintGreen')

def tshirt(k, x, z, y, w, mat, s=1.0, trim=None):
    P = [(-.18, 0), (.18, 0), (.19, .42), (.30, .34), (.36, .44), (.20, .60), (.08, .63), (0, .60), (-.08, .63), (-.20, .60), (-.36, .44), (-.30, .34), (-.19, .42)]
    k.prism([(x + p[0] * w, z + p[1] * w) for p in P], 'y', y - .015, y, mat)
    if trim: k.add([(x + math.cos(PI2 * i / 8) * .09 * w, y - .018, z + .36 * w + math.sin(PI2 * i / 8) * .09 * w) for i in range(8)], [tuple(range(8))], trim)

def shop_07(k, r):     # souvenirs
    C = ('PaintRed', 'PaintBlue', 'PaintGreen', 'PaintWhite', 'FabricRed', 'Fabric', 'PaintBlack')
    pilaster(k, 'PaintBlue', 'StoneDark', style='panel'); cornice(k, 'PaintWhite', 0); fascia(k, 'PaintBlue', 'PaintRed', 'PaintWhite', mould=False)
    for i in range(19):
        x = -2.83 + 5.66 * i / 18; k.bulb(x, -.12, 3.47, .030, 'LightWarm'); k.bulb(x, -.12, 4.18, .030, 'LightWarm')
    for i in range(1, 5):
        for x in (-2.83, 2.83): k.bulb(x, -.12, 3.47 + .71 * i / 5, .030, 'LightWarm')
    # folded-back shutter box, open shop front on the left, window on the right
    k.box(-3.72, 3.72, -.14, .14, 3.0, 3.3, 'Alu', bv=.02, skip='b', lo=True)
    for i in range(3): k.hbar(-3.70, 3.70, 2.985 - i * .024, .022, -.085, -.07, 'Steel', c=.006)
    for x in (-3.69, .85, 3.69): k.box(x - .04, x + .04, -.10, .08, 0, 3.0, 'Alu', skip='bdt', lo='bdt')
    bulkhead(k, .89, 3.65, .5, 'PaintRed', kind='board', sill='PaintWhite'); glazing(k, .89, 3.65, .5, 3.0, .05, xs=[2.27], mat='PaintWhite', w=.07)
    k.tube([(1.02, .03, .64), (2.15, .03, .64), (2.15, .03, 2.86), (1.02, .03, 2.86), (1.02, .03, .64)], .013, 6, 'NeonPink', caps=False); k.tube([(2.39, .03, .64), (3.52, .03, .64), (3.52, .03, 2.86), (2.39, .03, 2.86), (2.39, .03, .64)], .013, 6, 'NeonBlue', caps=False)
    if k.lo:
        for (a, b, m) in ((1.02, 2.15, 'NeonPink'), (2.39, 3.52, 'NeonBlue')): k.lo.rsweep(a, b, .64, 2.86, [(0, .03), (.025, .03)], m)
    # glass door leaves folded open (left) and one door
    glazing(k, -3.65, -2.55, .02, 3.0, .05, mat='PaintWhite', w=.07); door(k, -2.5, -1.55, .02, 2.35, .05, 'PaintWhite', hand='r', kick='Steel'); k.hbar(-2.55, -1.5, 2.40, .10, -.0, .1, 'PaintWhite', lo='f'); k.pf(-2.55, -1.5, 2.45, 3.0, .05, 'Glass', lo=True); k.vbar(-2.53, .05, 0, 3.0, 0, .1, 'PaintWhite'); k.vbar(-1.5, .09, 0, 3.0, 0, .1, 'PaintWhite', lo='f')
    for i, rz in enumerate((62, 62)):
        with k.at(-1.40 + .0 * i, .10 + i * .09, 0, rz=rad(rz)): k.frame(0, .78, .02, 2.95, -.02, .02, .06, 'PaintWhite'); k.pf(.06, .72, .08, 2.89, 0, 'Glass')
    k.pu(-3.7, .85, -.04, .2, .016, 'Tile'); floor_mat(k, -2.0, w=1.2)
    # racks on the pavement: spinner with cards, bargain bins, T-shirts on the pilasters
    x, y = 1.35, -.62
    k.lathe([(.26, 0), (.26, .03), (.03, .06), (.03, .4)], 10, 'Steel', x, y, 0); k.cyl((x, y, .4), (x, y, 1.72), .02, 6, 'Steel')
    for q in range(6):
        with k.at(x, y, 0, rz=PI2 * q / 6):
            for j in range(4): k.box(-.10, .10, -.22, -.19, .48 + .31 * j, .74 + .31 * j, r.choice(C), skip='b'); k.pf(-.09, .09, .50 + .31 * j, .63 + .31 * j, -.222, r.choice(('Paper', 'PaintBlue', 'Screen', 'PaintRed')))
    for (x0, m) in ((2.0, 'PaintRed'), (2.95, 'PaintBlue')):
        k.box(x0, x0 + .8, -.70, -.14, .16, .74, 'WoodDark', bv=.012, skip='td'); k.pu(x0 + .02, x0 + .78, -.68, -.16, .60, 'PaintBlack')
        for a in (0.06, .74):
            for b in (-.64, -.20): k.box(x0 + a - .03, x0 + a + .03, b - .03, b + .03, 0, .16, 'WoodDark', skip='td')
        for q in range(12): k.ball(x0 + .08 + r.random() * .64, -.62 + r.random() * .4, .66 + r.random() * .06, r.uniform(.05, .075), r.choice(C), 6, 3)
        k.box(x0, x0 + .8, -.72, -.70, .30, .58, m, skip='b', bv=.005); k.lo.box(x0, x0 + .8, -.70, -.14, .02, .72, 'WoodDark', skip='bd') if k.lo else None
    for j in range(3): tshirt(k, -3.1, .55 + .70 * j, -.02, 1.0, C[j], trim='PaintWhite'); k.cyl((-3.42, -.03, 1.12 + .70 * j), (-2.78, -.03, 1.12 + .70 * j), .010, 5, 'Chrome', caps=False)
    k.cyl((-3.86, -.10, 2.2), (-3.86, -.42, 2.2), .012, 5, 'Chrome', caps=False)
    for j in range(5):
        with k.at(-3.86, -.16 - .055 * j, 1.62, rz=0): tshirt(k, 0, 0, 0, .38, C[(j * 2) % 7])
    blade_sign(k, -3.86, 2.85, 3.45, board='PaintRed', frame='PaintWhite', yw=-.10, glow='NeonPink')
    shell(k, 'Tile', 'PaintWhite', 'PaintBlue', y0=.14, panels=(4, 2), ps=(1.2, .30), skirting='PaintBlack', crown=False)
    for j in range(2):
        for i in range(9): tshirt(k, -3.4 + .86 * i, 1.55 + .78 * j, 2.96, 1.0, C[(i * 3 + j * 2) % 7], trim=C[(i + j * 3 + 3) % 5])
    k.lo.pf(-3.8, 3.8, 1.5, 3.0, 2.97, 'PaintRed') if k.lo else None
    for (x, y) in ((-2.6, 2.5), (-.6, 2.5), (1.4, 2.5)): gondola(k, r, x, y, 1.8, 1.25, rows=4, mats=C, dens=.8); (k.lo.box(x - .9, x + .9, y - .2, y + .2, .02, 1.27, 'PaintWhite', skip='bd') if k.lo else None)
    for j in range(4): k.box(1.05, 3.5, .32, .62, .55 + .38 * j, .57 + .38 * j, 'GlassFrost', skip='b'); goods(k, r, 1.1, 3.45, .34, .60, .57 + .38 * j, .28, C + ('Brass', 'Chrome'), .75, kinds='bco')
    counter(k, 2.5, 3.6, 1.6, 2.0, 1.0, 'PaintRed', 'PaintWhite', panels=2); till(k, 3.0, 1.8, 1.02)
    for i in range(7): tshirt(k, -3.2 + .72 * i, 2.3, 1.2, .9, C[(i * 2 + 1) % 7], trim=C[(i + 2) % 5])
    k.cyl((-3.6, 1.2, 2.90), (1.6, 1.2, 2.90), .012, 5, 'Chrome', caps=False)
    for (x, y) in ((-.6, 1.0),):
        k.lathe([(.28, 0), (.28, .03), (.03, .06), (.03, 1.6)], 10, 'Steel', x, y, .02)
        for q in range(8):
            for j in range(3): a = PI2 * q / 8; k.lathe([(.095, 0), (.09, .05), (.05, .10), (0, .11)], 7, C[(q + j) % 7], x + .26 * math.cos(a), y + .26 * math.sin(a), .6 + .42 * j)

def shop_08(k, r):     # jewellery
    S = 'StoneDark'
    pilaster(k, S, S, w=.5, style='plain', zb=.3); cornice(k, S, 1); fascia(k, S, 'PaintBlack', 'Brass', x0=-3.5, x1=3.5, mould=False)
    k.hbar(-3.5, 3.5, 3.34, .03, -.062, -.05, 'Brass', c=.006); k.hbar(-3.5, 3.5, 4.24, .03, -.062, -.05, 'Brass', c=.006)
    for s in (1, -1):
        with k.at(sx=s):
            k.vbar(-3.515, .03, .3, 4.3, -.112, -.05, 'Brass', c=.006)
            # polished wall round a vitrine window (x -3.25..-1.25, z .95..2.65)
            k.pf(-3.5, -3.25, 0, 3.3, -.05, S, lo=True); k.pf(-1.25, -.95, 0, 3.3, -.05, S, lo=True); k.pf(-3.25, -1.25, 0, .95, -.05, S, lo=True); k.pf(-3.25, -1.25, 2.65, 3.3, -.05, S, lo=True)
            k.rsweep(-3.25, -1.25, .95, 2.65, [(0, -.05), (0, .10)], S)
            k.frame(-3.25, -1.25, .95, 2.65, -.09, .10, .07, 'Brass', c=.015, lo='f'); k.pf(-3.18, -1.32, 1.02, 2.58, .04, 'Glass', lo=True); k.rsweep(-3.18, -1.32, 1.02, 2.58, [(0, .024), (.011, .037)], 'Rubber')
            k.hbar(-3.4, -1.1, .86, .10, -.12, -.05, 'StoneLight', c=.02); k.hbar(-3.5, -.95, .13, .26, -.075, -.05, S, c=.012)
            for j in range(3): k.box(-3.5, -.95, -.052, -.04, .42 + .9 * j - .004, .42 + .9 * j + .004, 'Brass', skip='bdtlr')
            # vitrine: back, sides, lit top, velvet steps
            k.pf(-3.2, -1.3, .9, 2.7, .62, 'FabricRed', lo=True); k.pr(-3.2, .06, .62, .9, 2.7, 'WoodDark'); k.pl(-1.3, .06, .62, .9, 2.7, 'WoodDark'); k.pu(-3.2, -1.3, .05, .62, 1.0, 'Fabric', lo=True); k.pd(-3.2, -1.3, .05, .62, 2.62, 'PaintWhite'); k.pd(-3.1, -1.4, .12, .30, 2.615, 'LightWarm', lo=True)
            for i in range(4): k.lathe([(.04, 0), (.05, -.02), (.05, 0)][::-1], 8, 'Brass', -2.95 + .46 * i, .36, 2.62); k.disc(-2.95 + .46 * i, .36, 2.605, .038, 'LightPanel', 8)
            k.box(-3.1, -1.4, .30, .60, 1.0, 1.16, 'Fabric', bv=.01, skip='bd'); k.box(-2.9, -1.6, .42, .60, 1.16, 1.32, 'Fabric', bv=.01, skip='bd')
            for i, (x, y, z, h) in enumerate(((-2.7, .50, 1.32, .34), (-2.25, .50, 1.32, .40), (-1.8, .50, 1.32, .34), (-2.95, .38, 1.16, .26), (-1.55, .38, 1.16, .26))):
                k.lathe([(.07, 0), (.022, .03), (.03, h * .35), (.085, h * .55), (.095, h * .72), (.04, h * .88), (0, h)], 8, 'PaintBlack' if i % 2 else 'PaintWhite', x, y, z, sy=.75)
                with k.at(x, y - .005, z + h * .70, rx=rad(28)): k.torus(0, 0, 0, .082, .008, 'Brass', 10, 3, sy=.8)
                k.octa(x, y - .085, z + h * .52, .018, 'Chrome')
            for i in range(6):
                x = -3.0 + .28 * i; k.lathe([(.045, 0), (.045, .03), (.012, .10), (0, .11)], 6, 'PaintWhite', x, .18 + .05 * (i % 2), 1.0); k.torus(x, .18 + .05 * (i % 2), 1.075, .018, .005, 'Brass', 6, 3); k.octa(x, .155 + .05 * (i % 2), 1.08, .010, 'Chrome')
            for i in range(3): k.box(-2.75 + .42 * i, -2.55 + .42 * i, .31, .42, 1.16, 1.20, 'PaintBlue', bv=.01, skip='bd'); k.lathe([(.035, 0), (.035, .02), (0, .022)], 8, 'Brass', -2.65 + .42 * i, .36, 1.20)
            # dome awning
            with k.at(-2.25, -.06, 2.78):
                nA, nB, rx_, ry_, rz_ = 10, 3, 1.15, .75, .45
                G = [[(-rx_ * math.cos(math.pi * i / nA) * math.cos(b * math.pi / 2 / nB), -ry_ * math.sin(math.pi * i / nA) * math.cos(b * math.pi / 2 / nB), rz_ * math.sin(b * math.pi / 2 / nB)) for i in range(nA + 1)] for b in range(nB + 1)]
                vs = [p for row in G[:-1] for p in row] + [(0, 0, rz_)]; w_ = nA + 1; top = len(vs) - 1
                fs = [(b * w_ + i, b * w_ + i + 1, (b + 1) * w_ + i + 1, (b + 1) * w_ + i) for b in range(nB - 1) for i in range(nA)] + [((nB - 1) * w_ + i, (nB - 1) * w_ + i + 1, top) for i in range(nA)]
                k.add(vs, fs, 'PaintBlack'); k.add(vs, [f[::-1] for f in fs], 'PaintBlack')
                for i in range(nA):
                    a, b = G[0][i], G[0][i + 1]; k.quad((a[0], a[1], -.14), (b[0], b[1], -.14), (b[0], b[1], 0), (a[0], a[1], 0), 'PaintBlack', two=True); k.quad((a[0], a[1] - .002, -.14), (b[0], b[1] - .002, -.14), (b[0], b[1] - .002, -.115), (a[0], a[1] - .002, -.115), 'Brass')
                if k.lo: k.lo.quad((-1.15, -.6, -.14), (1.15, -.6, -.14), (1.0, -.5, .1), (-1.0, -.5, .1), 'PaintBlack'); k.lo.quad((-1.0, -.5, .1), (1.0, -.5, .1), (.5, 0, .44), (-.5, 0, .44), 'PaintBlack'); k.lo.add([(-1.15, 0, -.14), (-1.15, -.6, -.14), (-1.0, -.5, .1), (-.5, 0, .44)], [(0, 1, 2, 3)], 'PaintBlack'); k.lo.add([(1.15, -.6, -.14), (1.15, 0, -.14), (.5, 0, .44), (1.0, -.5, .1)], [(0, 1, 2, 3)], 'PaintBlack')
            updown(k, -1.1, 2.0, -.05, 'Brass', .32, .05)
            # brass jamb of the recessed door
            k.box(-.95, -.82, -.10, .30, 0, 3.0, 'Brass', bv=.02, skip='db', lo=True)
    k.box(-.95, .95, -.12, .30, 3.0, 3.3, 'Brass', bv=.02, skip='b', lo=True); k.rsweep(-.85, .85, 3.06, 3.24, [(0, -.12), (.01, -.135), (.03, -.135), (.04, -.12)], 'Brass')
    k.pf(-.82, .82, 2.5, 3.0, .24, S, lo=True); k.disc(0, 0, 2.995, .07, 'LightWarm')
    for x in (-.78, .78): k.vbar(x, .08, 0, 2.5, .18, .3, 'Brass', lo='f')
    door(k, -.74, -.005, .02, 2.5, .25, 'Bronze', hand='r', handle='long', kick='Brass', hmat='Brass', stile=.09); door(k, .005, .74, .02, 2.5, .25, 'Bronze', hand='l', handle='long', kick='Brass', hmat='Brass', stile=.09)
    k.pu(-.95, .95, -.12, .3, .012, 'StoneLight', lo=True); floor_mat(k, 0, w=1.5)
    shell(k, 'Carpet', 'WoodDark', 'WoodDark', y0=.66, panels=(4, 2), ps=(0, 0), glow='LightWarm', skirting='Brass', ceil='PaintWhite')
    for s in (1, -1):
        with k.at(sx=s):
            k.box(-2.6, -.55, 1.7, 2.2, .02, .78, 'WoodDark', bv=.01, skip='db'); k.box(-2.58, -.57, 1.72, 2.2, .78, .98, 'Glass', skip='bd'); k.pf(-2.55, -.6, .93, .955, 1.73, 'LightWarm'); k.pu(-2.56, -.6, 1.74, 2.18, .79, 'FabricRed'); k.box(-2.6, -.55, 1.7, 2.2, .98, 1.0, 'Brass', skip='d', bv=.004, ed='t')
            for i in range(9): k.lathe([(.04, 0), (.02, .06), (0, .07)], 5, 'PaintWhite', -2.45 + .22 * i, 1.85, .79); k.octa(-2.45 + .22 * i, 1.84, .87, .016, 'Brass')
            for q in range(2):
                a, b = -3.5 + 1.35 * q, -2.35 + 1.35 * q; k.frame(a, b, 1.2, 2.6, 2.92, 2.99, .05, 'Brass'); k.pf(a + .04, b - .04, 1.24, 2.56, 2.985, 'Fabric')
                for j in range(3):
                    k.box(a + .05, b - .05, 2.94, 2.98, 1.3 + .42 * j, 1.315 + .42 * j, 'GlassFrost', skip='blr'); k.pf(a + .06, b - .06, 1.66 + .42 * j, 1.68 + .42 * j, 2.983, 'LightWarm')
                    for i in range(4): k.hlathe([(.035, 0), (.05, .12), (0, .18)], 4, 'PaintBlack', a + .2 + .25 * i, 2.95, 1.315 + .42 * j); k.octa(a + .2 + .25 * i, 2.89, 1.43 + .42 * j, .014, 'Brass')
            k.lo.box(-2.6, -.55, 1.7, 2.2, .02, 1.0, 'WoodDark', skip='bd')
            stool(k, -1.6, 1.35, .62, 'FabricRed', 'Brass')
    chandelier(k, 0, 1.75, 3.28, .5, tiers=2, n=8, drop=.4)

def column(k, x, y, r0, z0, z1, mat='StoneLight', n=14, cap=True, flutes=0, base='StoneLight', half=False):
    """Classical column with plinth, torus base and a simple capital."""
    H = z1 - z0; R = r0
    k.box(x - R * 1.35, x + R * 1.35, y - R * 1.35, y + (0 if half else R * 1.35), z0, z0 + R * .7, base, bv=.012, skip='d' + ('b' if half else ''))
    pr = [(R * 1.28, R * .7), (R * 1.33, R * .9), (R * 1.25, R * 1.1), (R * 1.08, R * 1.2), (R * 1.02, R * 1.45), (R * 1.0, H * .35), (R * .86, H - R * 1.9), (R * .98, H - R * 1.8), (R * .88, H - R * 1.6), (R * 1.15, H - R * .9), (R * 1.35, H - R * .55)]
    if half: k.hlathe(pr, n // 2, mat, x, y, z0)
    else: k.lathe(pr, n, mat, x, y, z0)
    k.box(x - R * 1.45, x + R * 1.45, y - R * 1.45, y + (0 if half else R * 1.45), z1 - R * .55, z1, mat, bv=.012, skip='t' + ('b' if half else ''))
    if flutes:
        for i in range(flutes):
            a = math.pi + math.pi * (i + .5) / flutes; c, s_ = math.cos(a), math.sin(a)
            k.cyl((x + R * .995 * c, y + R * .995 * s_, z0 + R * 1.8), (x + R * .87 * c, y + R * .87 * s_, z1 - R * 2.1), R * .085, 4, mat, caps=False)

def shop_09(k, r):     # bank with ATM
    S = 'StoneLight'
    cornice(k, S, 2); k.pf(-4, 4, 3.3, 4.3, .0, S, lo=True); k.hbar(-4, 4, 3.42, .20, -.12, 0, S, c=.02, lo='f'); k.hbar(-4, 4, 3.52, .04, -.15, 0, S, c=.01)
    k.frame(-2.86, 2.86, 3.60, 4.21, -.05, 0, .05, S, c=.01); k.pf(-2.81, 2.81, 3.65, 4.16, -.02, S); k.meta['sign'] = dict(rect=[-2.81, 3.65, 2.81, 4.16], y=-.02, board=S)
    k.hbar(-4, 4, .17, .34, -.16, .0, 'StoneDark', c=.02, lo='f')
    X = (-3.69, -1.3, 1.3, 3.69)
    for x in X:
        column(k, x, .0, .21, .34, 3.32, S, n=16, half=True, flutes=5)
        if k.lo: k.lo.hlathe([(.21, .34), (.18, 3.0), (.28, 3.3)], 4, S, x, 0, 0)
    def ashlar(a, b, z0, z1, rows=7):
        k.pf(a, b, z0, z1, .0, S, lo=True); h = (z1 - z0) / rows
        for j in range(rows):
            w = (b - a); m = 1 if (j % 2 == 0 or w < .5) else 2
            for i in range(m): k.box(a + w * i / m + .006, a + w * (i + 1) / m - .006, -.016, .004, z0 + h * j + .006, z0 + h * (j + 1) - .006, S, bv=.009, skip='b', ed='f')
    # left bay: tall window, right bay: ATM, middle: door
    ashlar(-3.50, -3.22, .34, 3.3); ashlar(-1.80, -1.50, .34, 3.3); k.pf(-3.22, -1.80, .34, .85, .0, S, lo=True); k.pf(-3.22, -1.80, 2.95, 3.3, 0, S, lo=True)
    k.frame(-3.30, -1.72, .77, 3.03, -.06, .0, .08, S, c=.012); k.hbar(-3.36, -1.66, .80, .08, -.12, 0, S, c=.012); k.rsweep(-3.22, -1.80, .85, 2.95, [(0, 0), (0, .2)], S)
    glazing(k, -3.22, -1.80, .85, 2.95, .14, xs=[-2.51], zs=[1.55, 2.25], mat='Bronze', w=.06)
    for i in range(6): x = -3.22 + 1.42 * (i + .5) / 6; k.cyl((x, .06, .88), (x, .06, 2.93), .011, 5, 'PaintBlack', caps=False)
    for z in (1.2, 1.9, 2.6): k.box(-3.2, -1.82, .048, .072, z - .012, z + .012, 'PaintBlack', skip='blr')
    ashlar(-1.10, -.92, .34, 3.3); ashlar(.92, 1.10, .34, 3.3)
    k.pf(-.92, .92, 2.86, 3.3, .0, S, lo=True); k.pr(-.92, 0, .45, .0, 2.86, S, lo=True); k.pl(.92, 0, .45, 0, 2.86, S, lo=True); k.pd(-.92, .92, 0, .45, 2.86, S)
    # pediment hood on brackets
    k.prism([(-1.12, 2.98), (1.12, 2.98), (1.12, 3.06), (0, 3.34), (-1.12, 3.06)], 'y', -.30, 0, S, lo=True); k.prism([(-.86, 3.06), (.86, 3.06), (0, 3.26)], 'y', -.315, -.30, 'StoneLight')
    for s in (1, -1):
        with k.at(sx=s): k.prism([(0, 2.98), (-.24, 2.98), (-.24, 2.92), (-.12, 2.80), (-.05, 2.62), (0, 2.58)], 'x', -1.06, -.94, S, lo=True); updown(k, -.98 - .06, 2.1, -.02, 'Bronze', .36, .05)
    glazing(k, -.92, .92, 2.36, 2.86, .42, xs=[0], mat='Bronze', w=.06)
    for x in (-.88, .88): k.vbar(x, .08, 0, 2.36, .34, .46, 'Bronze', lo='f')
    door(k, -.84, -.005, .02, 2.36, .42, 'Bronze', hand='r', handle='long', hmat='Brass', kick='Brass', mid=.7, panel='Bronze'); door(k, .005, .84, .02, 2.36, .42, 'Bronze', hand='l', handle='long', hmat='Brass', kick='Brass', mid=.7, panel='Bronze')
    k.box(-1.0, 1.0, -.45, .45, 0, .06, S, bv=.015, skip='db'); k.pu(-.92, .92, 0, .5, .062, S, lo=True); 
    with k.at(z=.06): floor_mat(k, 0, -.40, .2, 1.2)
    # ATM bay
    k.pf(1.50, 1.75, .34, 3.3, 0, S, lo=True); k.pf(3.25, 3.5, .34, 3.3, 0, S, lo=True); k.pf(1.75, 3.25, 2.5, 3.3, 0, S, lo=True); k.pf(1.75, 3.25, .34, .55, 0, S)
    ashlar(1.50, 1.75, .34, 3.3, 7); ashlar(3.25, 3.5, .34, 3.3, 7); ashlar(1.75, 3.25, 2.5, 3.3, 2)
    k.frame(1.75, 3.25, .55, 2.5, -.05, .05, .09, 'Steel', c=.012, lo='f'); k.pf(1.84, 3.16, .64, 2.41, .02, 'PaintBlue', lo=True)
    k.box(1.86, 3.14, -.02, .02, 2.10, 2.38, 'LightPanel', bv=.01, skip='b', lo='b')
    a, b = 2.12, 2.88
    k.box(a - .06, b + .06, -.015, .02, .70, 2.02, 'Steel', bv=.012, skip='b', lo='b')
    k.prism([(.02, 1.92), (-.04, 1.92), (-.02, 1.46), (-.16, 1.36), (-.20, 1.30), (-.16, 1.18), (-.06, 1.06), (-.06, .9), (.02, .9)], 'x', a, b, 'Alu')
    k.quad((a + .10, -.027, 1.50), (b - .24, -.027, 1.50), (b - .24, -.046, 1.88), (a + .10, -.046, 1.88), 'PaintBlack'); k.quad((a + .13, -.032, 1.53), (b - .27, -.032, 1.53), (b - .27, -.048, 1.85), (a + .13, -.048, 1.85), 'Screen', lo=True)
    for s in (0, 1):
        for j in range(4): k.box((a + .04, b - .22)[s], (a + .09, b - .17)[s], -.055, -.02, 1.54 + .08 * j, 1.59 + .08 * j, 'Chrome', skip='b')
    k.box(b - .13, b - .04, -.06, -.02, 1.66, 1.72, 'PaintGreen', skip='b', bv=.006); k.pf(b - .12, b - .05, 1.685, 1.695, -.062, 'PaintBlack'); k.box(b - .13, b - .04, -.06, -.02, 1.54, 1.60, 'PaintBlue', skip='b', bv=.006)
    for i in range(4):
        for j in range(3):
            y0 = -.07 - .027 * j; z0 = 1.425 - .0185 * j; k.box(a + .22 + .07 * i, a + .28 + .07 * i, y0 - .012, y0 + .01, z0 - .012, z0 + .012, 'Steel', skip='bd')
    k.box(a + .16, b - .16, -.10, -.05, .98, 1.04, 'PaintBlack', bv=.01, skip='b'); k.box(a - .02, a + .0, -.30, .0, .9, 2.0, 'GlassFrost', skip='b'); k.box(b, b + .02, -.30, 0, .9, 2.0, 'GlassFrost', skip='b')
    k.cyl((2.5, .02, 2.44), (2.5, -.10, 2.44), .03, 6, 'PaintWhite'); k.ball(2.5, -.10, 2.42, .05, 'GlassDark', 8, 4)
    k.box(3.0, 3.12, -.02, .02, 1.4, 1.62, 'Chrome', bv=.008, skip='b'); k.box(1.88, 2.0, -.03, .02, 1.1, 1.24, 'PaintBlack', bv=.008, skip='b')
    k.box(-1.66, -1.56, -.04, 0, 1.5, 1.8, 'Brass', bv=.008, skip='b') if False else k.box(1.53, 1.72, -.035, -.01, 1.45, 1.75, 'Brass', bv=.008, skip='b')
    k.pf(-4, -3.5, 0, 3.3, .01, S, lo=True); k.pf(3.5, 4, 0, 3.3, .01, S, lo=True); k.pf(-1.5, -1.10, 0, 3.3, .01, S, lo=True); k.pf(1.10, 1.5, 0, 3.3, .01, S, lo=True)
    blade_sign(k, -1.3, 3.0 + .55, 4.1, board='PaintBlue', frame='Brass', yw=.0, y0=-.4, y1=-1.0) if False else None
    shell(k, 'Tile', S, 'Wood', y0=.5, panels=(4, 2), ps=(1.1, .32), skirting='StoneDark')
    counter(k, -3.4, 1.0, 2.1, 2.5, 1.12, 'Wood', 'StoneDark', panels=8); k.lo.box(-3.4, 1.0, 2.1, 2.5, .02, 1.14, 'Wood', skip='bd')
    for i in range(5):
        x = -3.4 + 1.1 * i; k.box(x - .03, x + .03, 2.1, 2.5, 1.14, 2.1, 'Wood', bv=.008, skip='db')
        if i < 4: k.pf(x + .03, x + 1.07, 1.30, 2.1, 2.14, 'Glass'); k.box(x + .03, x + 1.07, 2.12, 2.16, 2.04, 2.10, 'Brass', skip='b'); monitor(k, x + .75, 2.42, 1.14, .36, .26, rad(160)); k.pf(x + .3, x + .8, 2.2, 2.4, 2.11, 'PaintBlue')
    for i in range(4): rope_post(k, -2.6 + 1.1 * i, 1.45, .02)
    for i in range(3): rope(k, -2.6 + 1.1 * i, 1.45, -1.5 + 1.1 * i, 1.45, mat='PaintBlue')
    table_sq(k, 2.5, 2.0, 1.4, .7, .75, 'Wood', 'Steel'); monitor(k, 2.2, 2.1, .77, .5, .3, rad(170)); chair(k, 2.6, 2.65, 0, 'PaintBlack', 'Steel'); chair(k, 2.3, 1.4, rad(180), 'Fabric', 'Steel'); chair(k, 2.9, 1.4, rad(190), 'Fabric', 'Steel')
    with k.at(1.6, 2.98, 2.5, rx=rad(90)): k.lathe([(.26, 0), (.26, .03), (.22, .035), (.21, .02), (0, .02)], 14, 'Brass'); k.disc(0, 0, .022, .2, 'PaintWhite', 12, up=True)
    plant(k, r, 3.45, 2.5, 1.6, 'StoneDark', n=20); plant(k, r, -3.5, 1.0, 1.3, 'StoneDark', n=16)

def shop_10(k, r):     # bar
    P = 'PaintBlack'
    pilaster(k, P, 'StoneDark', style='panel', w=.34); cornice(k, P, 0); fascia(k, P, 'WoodDark', 'Brass', x0=-3.66, x1=3.66)
    k.tube([(-3.0, -.10, 3.40), (3.0, -.10, 3.40), (3.0, -.10, 4.25), (-3.0, -.10, 4.25), (-3.0, -.10, 3.40)], .014, 6, 'NeonPink', caps=False); k.lo.rsweep(-3.0, 3.0, 3.40, 4.25, [(0, -.10), (.028, -.10)], 'NeonPink')
    for (a, b) in ((-3.66, -.1), (1.5, 3.66)):
        n = 3 if b - a > 3 else 2
        bulkhead(k, a, b, .95, P, kind='panel', sill='WoodDark', n=n); xs = [a + (b - a) * (i + 1) / n for i in range(n - 1)]
        glazing(k, a, b, .95, 3.3, .06, xs=xs, zs=[2.75], mat=P, w=.075)
        e = [a + .075] + xs + [b - .075]
        for i in range(n):
            c, d = e[i] + .10, e[i + 1] - .10; m = 'NeonBlue' if i % 2 else 'NeonPink'
            k.tube([(c, .10, 1.10), (d, .10, 1.10), (d, .10, 2.62), (c, .10, 2.62), (c, .10, 1.10)], .012, 5, m, caps=False); k.lo.rsweep(c, d, 1.10, 2.62, [(0, .09), (.025, .09)], m)
    # neon martini glass in the big window
    def neon(pts, m): k.tube([(p[0], .085, p[1]) for p in pts], .012, 5, m, caps=False)
    x = -1.88
    neon([(x - .32, 2.35), (x + .32, 2.35), (x, 1.92), (x - .32, 2.35)], 'NeonBlue'); neon([(x, 1.92), (x, 1.55), (x - .16, 1.52)], 'NeonBlue'); neon([(x, 1.55), (x + .16, 1.52)], 'NeonBlue'); neon([(x + .05, 2.05), (x + .30, 2.52)], 'NeonPink'); k.torus(x + .04, .085, 2.20, .035, .012, 'LightWarm', 8, 4)
    # door with porthole, panelled
    k.hbar(-.1, 1.5, 2.52, .12, -.03, .12, P, c=.015, lo='f'); glazing(k, -.1, 1.5, 2.58, 3.3, .06, xs=[.7], mat=P, w=.06)
    for xx in (-.05, 1.45): k.vbar(xx, .10, 0, 2.46, -.05, .12, P, lo='f')
    for (a, b, hs, hc) in ((0, .695, 'r', .6), (.705, 1.4, 'l', .8)):
        k.box(a, b, .04, .09, .02, 2.46, 'PaintRed', bv=.008, skip='b', lo='b'); m = (a + b) / 2
        for (z0, z1) in ((.35, .95),): k.rsweep(a + .11, b - .11, z0, z1, [(0, .04), (.012, .026), (.04, .026), (.055, .04)], 'PaintRed')
        k.box(a + .02, b - .02, .034, .05, .03, .27, 'Brass', bv=.003, skip='b', ed='f'); 
        with k.at(m, .04, 1.68, rx=rad(90)): k.lathe([(.22, 0), (.215, .02), (.17, .025), (.165, 0)], 16, 'Brass')
        k.discf(m, .036, 1.68, .168, 'GlassFrost', 16); pull(k, hc, .04, .95, 1.45, 'Brass', .018, .07)
        for z in (.3, 1.3, 2.2): hinge(k, a if hs == 'r' else b, .04, z)
    k.tube([(-.14, -.06, .05), (-.14, -.06, 2.60), (1.54, -.06, 2.60), (1.54, -.06, .05)], .014, 6, 'NeonBlue', caps=False)
    threshold(k, -.05, 1.45, -.02, .14); floor_mat(k, .7, w=1.4)
    for xx in (-3.83, 3.83): lantern(k, xx, 2.3, -.115, 'PaintBlack')
    blade_sign(k, -3.83, 2.85, 3.55, board='PaintBlack', frame='Brass', yw=-.115, shape='round')
    if True:
        n = 20; yc, zc = -.585, 3.2
        for sgn in (1, -1): k.tube([(-3.83 + sgn * .055, yc + .30 * math.cos(PI2 * i / n), zc + .30 * math.sin(PI2 * i / n)) for i in range(n + 1)], .010, 4, 'NeonPink', caps=False)
    # barrels outside
    for xx in (2.1, 3.2):
        k.lathe([(0, 0), (.24, 0), (.27, .12), (.295, .40), (.27, .70), (.24, .84), (0, .84)], 14, 'Wood', xx, -.48, 0)
        for z in (.14, .28, .56, .70): k.lathe([(.278 + (.012 if .2 < z < .6 else 0), z - .02), (.282 + (.014 if .2 < z < .6 else 0), z + .02)], 14, 'Steel', xx, -.48, 0)
        k.lathe([(.06, .84), (.06, .87), (0, .875)], 8, 'PaintBlack', xx, -.48, 0)
        if k.lo: k.lo.lathe([(.25, 0), (.28, .4), (.25, .84), (0, .84)], 6, 'Wood', xx, -.48, 0)
    shell(k, 'Wood', 'Brick', 'Brick', y0=.16, panels=(4, 1), ps=(0, 0), glow='LightWarm', skirting='WoodDark', ceil=P)
    counter(k, -3.2, 2.2, 1.65, 2.1, 1.08, 'WoodDark', 'Wood', panels=7); k.cyl((-3.2, 1.55, .25), (2.2, 1.55, .25), .02, 6, 'Brass', caps=False); k.pf(-3.2, 2.2, 1.02, 1.05, 1.63, 'LightWarm', lo=True); k.lo.box(-3.2, 2.2, 1.65, 2.1, .02, 1.1, 'WoodDark', skip='bd')
    for i in range(5): stool(k, -2.7 + 1.08 * i, 1.32, seat='FabricRed')
    k.box(-3.3, 2.3, 2.68, 2.98, .02, .95, 'WoodDark', skip='bd'); k.pf(-3.2, 2.2, 1.0, 2.5, 2.985, 'Chrome')
    for j in range(3):
        zz = 1.05 + .48 * j; k.box(-3.2, 2.2, 2.72, 2.97, zz - .03, zz, 'WoodDark', skip='b', bv=.006, ed='f'); k.pf(-3.2, 2.2, zz - .02, zz - .005, 2.715, 'LightWarm', lo=True); k.pf(-3.15, 2.15, zz + .40, zz + .42, 2.975, 'LightWarm')
        xx = -3.08
        while xx < 2.1:
            if r.random() < .9: h = r.uniform(.24, .34); k.hlathe([(.038, 0), (.038, h * .55), (.014, h * .75), (.014, h)], 4, r.choice(['PaintGreen', 'WoodDark', 'GlassFrost', 'Brass', 'PaintBlue', 'FabricRed', 'PaintBlack', 'Wood']), xx, 2.84, zz)
            xx += .15
    for xx in (-3.25, -.5, 2.25): k.box(xx - .05, xx + .05, 2.66, 2.98, .95, 2.6, 'WoodDark', bv=.01, skip='bd')
    k.prism([(2.98, 2.75), (2.62, 2.72), (2.60, 2.62), (2.66, 2.56), (2.98, 2.56)], 'x', -3.35, 2.35, 'WoodDark'); k.lo.pf(-3.2, 2.2, 1.0, 2.5, 2.9, 'WoodDark')
    for (a, b) in ((-2.4, -1.4), (.4, 1.4)): tv(k, a, b, 2.62, 3.18, 2.6)
    for i in range(5): pendant(k, -2.7 + 1.1 * i, 1.75, 3.28, 1.1, 'Brass', .14)
    for i in range(4): bottle(k, -2.4 + 1.2 * i, 1.8, 1.10, .22, .03, r.choice(('PaintGreen', 'WoodDark'))); k.lathe([(.03, 0), (.04, .12), (0, .10)], 6, 'GlassFrost', -2.2 + 1.2 * i, 1.75, 1.10)
    for xx in (-2.9, -1.4): table(k, xx, .72, .30, 1.05, 'Wood', 'PaintBlack'); stool(k, xx - .45, .8); stool(k, xx + .45, .75)
    # beer taps and a jukebox
    for i in range(3): k.cyl((-.2 + .12 * i, 1.72, 1.10), (-.2 + .12 * i, 1.72, 1.40), .018, 6, 'Chrome'); k.box(-.215 + .12 * i, -.185 + .12 * i, 1.70, 1.73, 1.40, 1.56, ('PaintRed', 'PaintGreen', 'PaintBlue')[i], bv=.006)
    with k.at(3.2, 2.5, .02, rz=rad(-12)):
        pr = [(-.40, 0), (.40, 0), (.40, 1.1)] + [(.40 * math.cos(math.pi * i / 8), 1.1 + .40 * math.sin(math.pi * i / 8)) for i in range(1, 8)] + [(-.40, 1.1)]
        k.prism(pr, 'y', -.28, .28, 'WoodDark'); pts = [(.36, .1), (.36, 1.1)] + [(.36 * math.cos(math.pi * i / 8), 1.1 + .36 * math.sin(math.pi * i / 8)) for i in range(1, 8)] + [(-.36, 1.1), (-.36, .1)]
        k.tube([(p[0], -.29, p[1]) for p in pts], .025, 5, 'NeonBlue', caps=False); pts2 = [(p[0] * .8, p[1] * .96 + .03) for p in pts]; k.tube([(p[0], -.29, p[1]) for p in pts2], .02, 5, 'NeonPink', caps=False); k.pf(-.24, .24, .85, 1.25, -.285, 'Screen'); k.pf(-.24, .24, .2, .7, -.285, 'Brass')

def shop_11(k, r):     # closed office lobby
    A = 'Alu'
    pilaster(k, 'Concrete', 'StoneDark', w=.5, style='blocks', zb=.3); k.pf(-4, 4, 3.62, 4.3, -.06, 'AluDark', lo=True); cornice(k, A, 1); k.pd(-3.5, 3.5, -.06, .2, 3.62, 'AluDark', lo=True)
    n = 8
    for i in range(n): a = -4 + 8 * i / n; k.frame(a + .006, a + 8 / n - .006, 3.66, 4.26, -.075, -.05, .012, 'AluDark', c=.004); k.pf(a + .016, a + 8 / n - .016, 3.67, 4.25, -.066, 'AluDark')
    k.frame(-2.86, 2.86, 3.72, 4.21, -.10, -.06, .03, A, c=.006); k.pf(-2.83, 2.83, 3.75, 4.18, -.085, 'AluDark'); k.meta['sign'] = dict(rect=[-2.83, 3.75, 2.83, 4.18], y=-.085, board='AluDark')
    for s in (1, -1):
        with k.at(sx=s):
            k.box(-3.5, -1.1, -.08, .16, 0, .12, 'StoneDark', bv=.012, skip='bdlr', lo=True)
            glazing(k, -3.5, -1.1, .12, 3.62, .06, xs=[-2.7, -1.9], zs=[1.05, 2.5], mat=A, w=.06, d=.14, glass=('Glass', 'Glass', 'Glass'))
            for (a, b) in ((-3.44, -2.73), (-2.67, -1.93), (-1.87, -1.16)): k.pf(a, b, 1.35, 1.75, .055, 'GlassFrost'); k.pf(a, b, 1.78, 1.82, .055, 'GlassFrost'); k.pf(a, b, 1.28, 1.32, .055, 'GlassFrost')
            updown(k, -3.75, 2.6, -.112, A, .45, .07)
            k.cyl((-3.2 + .9, -.95, 0), (-3.2 + .9, -.95, .86), .085, 12, 'Steel', caps='b'); k.lathe([(.088, .70), (.088, .78)], 12, 'LightPanel', -2.3, -.95, 0)
    glazing(k, -1.1, 1.1, 2.5, 3.62, .06, xs=[0], mat=A, w=.06, d=.14)
    for x in (-1.06, 1.06): k.vbar(x, .08, 0, 2.5, -.03, .12, A, lo='f')
    door(k, -1.0, -.005, .02, 2.48, .06, A, hand='r', handle='long', hmat='Steel', rail=.16, stile=.07); door(k, .005, 1.0, .02, 2.48, .06, A, hand='l', handle='long', hmat='Steel', rail=.16, stile=.07); threshold(k, -1.05, 1.05, -.02, .12)
    for x in (-.5, .5): k.pf(x - .40, x + .40, 1.35, 1.75, .055, 'GlassFrost')
    # security grille drawn down in front of the doors
    k.box(-1.15, 1.15, -.30, -.04, 2.5, 2.80, A, bv=.015, skip='b', lo='b')
    for x in (-1.12, 1.12): k.box(x - .035, x + .035, -.20, -.04, 0, 2.5, A, skip='bdt', lo='bdt')
    for j in range(24): z = .12 + .10 * j; k.cyl((-1.09, -.12, z), (1.09, -.12, z), .0075, 4, 'Steel', caps=False)
    for i in range(15):
        x = -1.02 + 2.04 * i / 14
        for j in range(12): zz = .12 + .20 * j + (.10 if i % 2 else 0); k.box(x - .010, x + .010, -.135, -.105, zz - .02, zz + .10, 'Steel', skip='bdt')
    k.box(-1.09, 1.09, -.15, -.09, .02, .10, A, bv=.01, skip='b', lo='b'); k.box(-.06, .06, -.18, -.15, .03, .09, 'Brass', bv=.008, skip='b'); k.lo.pf(-1.09, 1.09, .1, 2.5, -.12, 'GlassFrost') if False else None
    for j in range(8): k.lo.pf(-1.09, 1.09, .3 + .28 * j, .315 + .28 * j, -.12, 'Steel')
    # thin canopy
    k.box(-2.2, 2.2, -1.5, -.04, 2.95, 3.06, A, bv=.015, skip='b', lo='b'); 
    for x in (-1.6, -.55, .55, 1.6): k.pd(x - .3, x + .3, -.85, -.75, 2.948, 'LightPanel', lo=True); k.frame(x - .32, x + .32, 0, 0, 0, 0, .01, A) if False else None
    for x in (-2.05, 2.05): k.box(x - .04, x + .04, -.1, -.04, 2.8, 2.95, A, skip='b'); k.prism([(-1.2, 2.95), (-.06, 2.95), (-.06, 2.62)], 'x', x - .02, x + .02, A)
    k.box(1.22, 1.40, -.08, -.0, 1.15, 1.5, 'Steel', bv=.01, skip='b'); k.pf(1.245, 1.375, 1.36, 1.47, -.082, 'Screen'); [k.box(1.25 + .045 * i, 1.28 + .045 * i, -.09, -.08, 1.19 + .05 * j, 1.22 + .05 * j, 'Chrome', skip='b') for i in range(3) for j in range(3)]
    k.ball(-1.35, -.16, 2.72, .07, 'GlassDark', 8, 4); k.cyl((-1.35, -.16, 2.78), (-1.35, -.05, 2.84), .03, 6, 'PaintWhite')
    poster(k, -.36, -.16, 1.85, 2.15, .05, 'PaintRed')
    # dark lobby: emergency light only
    shell(k, 'StoneDark', 'StoneLight', 'Wood', y0=.18, zc=3.61, panels=(2, 1), ps=(1.6, .10), skirting='StoneDark', crown=False)
    for i in range(7): z = .4 + .45 * i; k.box(-3.88, 3.88, 2.975, 2.99, z - .006, z + .006, 'WoodDark', skip='bdtlr')
    for (a, b) in ((-3.3, -2.3), (-1.9, -.9)):      # lifts
        k.frame(a - .1, b + .1, .02, 2.35, 2.93, 2.99, .10, 'Steel', c=.01); m = (a + b) / 2; k.pf(a, m - .006, .02, 2.25, 2.975, 'Alu', lo=True); k.pf(m + .006, b, .02, 2.25, 2.975, 'Alu', lo=True); k.pf(m - .06, m + .06, 2.45, 2.55, 2.975, 'LightWarm'); k.box(b + .16, b + .24, 2.95, 2.99, 1.05, 1.25, 'Steel', bv=.006, skip='b'); k.disc; k.pf(b + .185, b + .215, 1.17, 1.20, 2.948, 'LightWarm')
    counter(k, .5, 2.9, 2.1, 2.6, 1.1, 'StoneLight', 'StoneDark', panels=4); k.lo.box(.5, 2.9, 2.1, 2.6, .02, 1.12, 'StoneLight', skip='bd'); monitor(k, 1.2, 2.45, 1.12, .5, .3, rad(180)); monitor(k, 2.2, 2.45, 1.12, .5, .3, rad(180)); k.lathe([(.09, 0), (.12, .16), (.08, .22)], 8, 'PaintBlue', 1.7, 2.3, 1.12); leaves(k, r, 1.7, 2.3, 1.32, .04, .1, 10, .24, .07)
    for i in range(4):     # turnstiles
        x = -2.9 + .78 * i; k.box(x - .09, x + .09, 1.2, 2.0, .02, .98, 'Steel', bv=.03, skip='d', lo='bd'); k.pu(x - .05, x + .05, 1.25, 1.45, .983, 'Screen'); k.box(x + .09, x + .36, 1.58, 1.60, .35, .95, 'GlassFrost', skip=''); k.box(x - .36, x - .09, 1.58, 1.60, .35, .95, 'GlassFrost', skip=''); k.pf(x - .03, x + .03, .80, .86, 1.198, 'PaintGreen')
    with k.at(1.7, 2.97, 2.3, rx=rad(90)): k.lathe([(.5, 0), (.5, .02), (.44, .03), (.43, .01)], 20, 'Alu'); k.disc(0, 0, .012, .30, 'Alu', 6, up=True)
    sofa(k, 2.5, 1.0, 1.6, rad(180) * 0, 'PaintBlack', 'Steel'); table_sq(k, 1.2, .85, .6, .6, .4, 'GlassFrost', 'Steel'); plant(k, r, 3.45, 2.5, 1.7, 'StoneDark', n=24, R=.3); plant(k, r, -3.5, .8, 1.5, 'StoneDark', n=20)
    k.box(3.0, 3.5, 2.9, 2.98, 2.55, 2.75, 'PaintGreen', bv=.008, skip='b'); k.pf(3.04, 3.46, 2.60, 2.70, 2.895, 'LightPanel')
    for i in range(3): k.box(-3.88, -3.86, .9 + .6 * i, 1.35 + .6 * i, 1.4, 2.2, ('PaintBlue', 'PaintRed', 'Paper')[i], skip='l')

# ------------------------------------------------------------------ B) window bays (x 0..4, z 0..3.6, wall plane y = 0)
# The wall polygon stays: the game clips it inside the `open` rectangles (x0, z0, x1, z1) and the module supplies the reveal,
# frame and glass behind it and the sills, surrounds, balconies and fins in front of it.
PUNCH = (1.1, .95, 2.9, 2.75); PAIR = [(.5, .95, 1.7, 2.75), (2.3, .95, 3.5, 2.75)]; HOTEL = [(.35, .55, 1.85, 3.05), (2.15, .55, 3.65, 3.05)]; BAYS = (.88, .55, 3.12, 3.3)
WIN = {
    'win_00': dict(desc='punched window, sill and lintel', open=[PUNCH], fac=[0, 3]),
    'win_01': dict(desc='paired sash windows', open=PAIR, fac=[2, 5, 17]),
    'win_02': dict(desc='French balcony with iron railing', open=[(.35, .10, 1.85, 3.05), (2.15, .10, 3.65, 3.05)], fac=[8, 19, 22, 23, 24, 26]),
    'win_03': dict(desc='deep hotel balcony', open=[(.35, .16, 3.65, 3.05)], fac=[8, 19, 22, 23, 24, 26]),
    'win_04': dict(desc='curtain wall, 1.333 m pitch', open=[(0, 0, 4, 3.6)], fac=[6, 7]),
    'win_05': dict(desc='ribbon window with fins', open=[(0, 1.0, 4, 2.6)], fac=[1, 4]),
    'win_06': dict(desc='bay window', open=[(1.05, .9, 2.95, 2.8)], fac=[0, 3]),
    'win_07': dict(desc='arched Italianate pair with columns', open=PAIR, fac=[17, 2, 5]),
    'win_08': dict(desc='art-deco bay', open=[BAYS], fac=[18, 16]),
    'win_09': dict(desc='window with AC unit on a bracket', open=[PUNCH], fac=[0, 3]),
    'win_10': dict(desc='curtain wall, 1.6 m pitch, even bay', open=[(0, 0, 4, 3.6)], fac=[9, 11, 15, 21, 25]),
    'win_11': dict(desc='curtain wall, 1.6 m pitch, odd bay', open=[(0, 0, 4, 3.6)], fac=[9, 11, 15, 21, 25]),
    'win_12': dict(desc='curtain wall, 2.0 m pitch', open=[(0, 0, 4, 3.6)], fac=[13]),
    'win_13': dict(desc='industrial strip window', open=[(.6, 2.0, 3.4, 2.9)], fac=[10]),
}

def reveal(k, x0, x1, z0, z1, y1=.25, mat='Stucco', y0=0.0): k.rsweep(x0, x1, z0, z1, [(0, y0), (0, y1)], mat)
def backing(k, x0, x1, z0, z1, y=.25): pass
def band(k, z0=3.35, z1=3.6, y=-.06, mat='StoneLight', x0=0.0, x1=4.0):
    k.prism([(0, z1), (y + .01, z1), (y, z1 - .012), (y, z0 + .07), (y + .02, z0 + .05), (y + .03, z0 + .015), (0, z0)], 'x', x0, x1, mat, caps=True, closed=False)
def sill(k, x0, x1, z, y=-.13, h=.10, mat='StoneLight', yb=.14):
    """Sloped sill with drip edge; z is its top at the wall plane."""
    pr = [(yb, z + .025), (y + .015, z - .012), (y, z - .025), (y, z - h + .012), (y + .012, z - h), (y + .045, z - h), (y + .05, z - h + .015), (0, z - h + .015)]
    k.prism(pr, 'x', x0, x1, mat, caps=False, closed=False)
    for (x, s) in ((x0, 1), (x1, -1)):
        v = [(x, p[0], p[1]) for p in pr[1:]] + [(x, 0, z - .005)]
        k.add(v, [tuple(range(len(v)))[::(1 if s > 0 else -1)]], mat)
def lintel(k, x0, x1, z0, z1, y=-.07, mat='StoneLight', key=True):
    k.box(x0, x1, y, .0, z0, z1, mat, bv=.015, skip='b')
    if key:
        c = (x0 + x1) / 2; k.prism([(c - .10, z0 - .012), (c + .10, z0 - .012), (c + .15, z1 + .03), (c - .15, z1 + .03)], 'y', y - .035, 0, mat)
def surround(k, x0, x1, z0, z1, w=.12, y=-.05, mat='StoneLight', c=.012):
    k.rsweep(x0 - w, x1 + w, z0 - w, z1 + w, [(0, 0), (0, y + c), (c, y), (w * .62, y), (w * .7, y + .02), (w - c, y + .02), (w, y + .03), (w, 0)], mat)

def win_00(k, r):
    x0, z0, x1, z1 = PUNCH
    reveal(k, x0, x1, z0, z1); surround(k, x0, x1, z0, z1, .13, -.05)
    glazing(k, x0, x1, z0, z1, .15, xs=[2.0], zs=[2.2], w=.065, d=.10, mat='PaintWhite', lo=False, mw=.075)
    # opening casements inside the lower lights
    for (a, b) in ((x0 + .065, 2.0 - .0375), (2.0 + .0375, x1 - .065)): k.frame(a + .012, b - .012, z0 + .077, 2.2 - .05, .105, .145, .045, 'PaintWhite', c=.008); k.box((a + b) / 2 - .02, (a + b) / 2 + .02, .085, .11, z0 + .085, z0 + .105, 'Chrome', skip='b')
    sill(k, x0 - .18, x1 + .18, z0 - .02, -.16, .11); lintel(k, x0 - .22, x1 + .22, z1 + .13, z1 + .36, -.09)
    for x in (x0 - .05, x1 + .05): k.prism([(0, .83), (-.12, .83), (-.12, .78), (-.05, .64), (0, .58)], 'x', x - .07, x + .07, 'StoneLight')
    band(k)

def sash(k, x0, x1, z0, z1, mat='PaintWhite', y=.10, gb=True):
    """Double-hung sash window in an opening: box frame, two sashes in two planes, glazing bars."""
    k.frame(x0, x1, z0, z1, y - .02, y + .12, .05, mat, c=.008)
    a, b, m = x0 + .05, x1 - .05, (z0 + z1) / 2
    for (c, d, yy) in ((m - .02, z1 - .05, y + .02), (z0 + .05, m + .025, y + .065)):
        k.frame(a, b, c, d, yy, yy + .04, .055, mat, c=.008, outer=(yy < y + .04)); k.pf(a + .05, b - .05, c + .05, d - .05, yy + .022, 'Glass')
        if gb:
            k.vbar((a + b) / 2, .026, c + .055, d - .055, yy + .004, yy + .022, mat, c=.006)
    k.box((a + b) / 2 - .035, (a + b) / 2 + .035, y + .04, y + .07, m + .02, m + .045, 'Brass', skip='b')

def win_01(k, r):
    for (x0, z0, x1, z1) in PAIR:
        reveal(k, x0, x1, z0, z1); surround(k, x0, x1, z0, z1, .11, -.05); sash(k, x0, x1, z0, z1)
        sill(k, x0 - .16, x1 + .16, z0 - .02, -.15, .10)
        lintel(k, x0 - .18, x1 + .18, z1 + .11, z1 + .30, -.08, key=False); k.box(x0 - .24, x1 + .24, -.14, 0, z1 + .30, z1 + .36, 'StoneLight', bv=.015, skip='b')
        for x in (x0 - .02, x1 + .02): k.box(x - .05, x + .05, -.10, 0, z0 - .24, z0 - .12, 'StoneLight', bv=.02, skip='bt')
        # roller blind drawn a little
        k.pf(x0 + .1, x1 - .1, z1 - .45, z1 - .10, .20, 'Fabric')
    band(k)

def french(k, x0, x1, z0, z1, mat='PaintWhite', y=.10, panel=.5):
    k.frame(x0, x1, z0, z1, y - .02, y + .12, .06, mat, c=.008); m = (x0 + x1) / 2
    zt = z1 - .55; k.hbar(x0 + .06, x1 - .06, zt, .07, y - .015, y + .1, mat, c=.008)
    k.pf(x0 + .06, m - .02, zt + .035, z1 - .06, y + .05, 'Glass'); k.pf(m + .02, x1 - .06, zt + .035, z1 - .06, y + .05, 'Glass'); k.vbar(m, .04, zt + .035, z1 - .06, y + .02, y + .06, mat)
    for (a, b, hs) in ((x0 + .065, m - .004, 1), (m + .004, x1 - .065, -1)):
        k.frame(a, b, z0 + .07, zt - .04, y + .01, y + .06, .075, mat, c=.008); zp = z0 + panel
        k.hbar(a + .07, b - .07, zp, .09, y + .012, y + .06, mat, c=.008); k.pf(a + .07, b - .07, z0 + .14, zp - .045, y + .045, mat); k.rsweep(a + .09, b - .09, z0 + .17, zp - .07, [(0, y + .045), (.008, y + .03), (.025, y + .03), (.035, y + .044)], mat)
        k.pf(a + .07, b - .07, zp + .045, zt - .11, y + .04, 'Glass'); zz = (zp + zt) / 2 - .02; k.hbar(a + .075, b - .075, zz, .026, y + .02, y + .04, mat, c=.006)
        hx = b - .035 if hs > 0 else a + .035; k.box(hx - .012, hx + .012, y - .045, y + .012, z0 + 1.0, z0 + 1.025, 'Brass', skip='b'); k.box(hx - (.10 if hs > 0 else 0), hx + (.10 if hs < 0 else 0), y - .05, y - .035, z0 + 1.0, z0 + 1.022, 'Brass')

def piers(k, y=-.12, z1=3.2, mat='Stucco', w=.13):
    k.prism([(0, 0), (0, y), (w - .015, y), (w, y + .015), (w, 0)], 'z', 0, z1, mat, caps=False, closed=False); k.prism([(4 - w, 0), (4 - w, y + .015), (4 - w + .015, y), (4, y), (4, 0)], 'z', 0, z1, mat, caps=False, closed=False)

def win_02(k, r):
    for (x0, z0, x1, z1) in WIN['win_02']['open']:
        reveal(k, x0, x1, z0, z1); french(k, x0, x1, z0, z1); surround(k, x0, x1, z0, z1, .10, -.05)
    piers(k); band(k, 3.2, 3.6, -.09)
    # shallow slab on consoles with an iron railing
    k.prism([(0, .10), (-.43, .10), (-.45, .085), (-.45, .05), (-.43, .035), (-.40, .03), (-.38, 0), (0, 0)], 'x', .16, 3.84, 'StoneLight')
    yr = -.39
    for z in (.18, 1.02): k.box(.22, 3.78, yr - .012, yr + .012, z - .01, z + .01, 'PaintBlack', skip='')
    k.box(.20, 3.80, yr - .022, yr + .022, 1.12, 1.15, 'PaintBlack', bv=.008, skip='')
    for x in (.22, 1.42, 2.58, 3.78): k.box(x - .016, x + .016, yr - .016, yr + .016, .10, 1.2, 'PaintBlack', skip='d')
    n = 30
    for i in range(n):
        x = .22 + 3.56 * (i + .5) / n; k.box(x - .0065, x + .0065, yr - .0065, yr + .0065, .18, 1.02, 'PaintBlack', skip='td')
    for s in (.22, 3.78):
        k.box(s - .012, s + .012, yr, 0, 1.12, 1.15, 'PaintBlack', skip='fb'); k.box(s - .01, s + .01, yr, 0, .17, .19, 'PaintBlack', skip='fb')
        for j in range(3): k.box(s - .0065, s + .0065, yr + .10 + .10 * j, yr + .113 + .10 * j, .18, 1.12, 'PaintBlack', skip='td')

def win_03(k, r):
    x0, z0, x1, z1 = WIN['win_03']['open'][0]
    reveal(k, x0, x1, z0, z1, .25)
    k.frame(x0, x1, z0, z1, .05, .18, .06, 'AluDark'); zt = 2.55; k.hbar(x0 + .06, x1 - .06, zt, .06, .055, .18, 'AluDark')
    xs = [x0 + .06 + (x1 - x0 - .12) * i / 4 for i in range(5)]
    for i in range(4):
        y = .085 if i in (1, 2) else .135
        k.frame(xs[i] - (.02 if i in (1, 2) else 0), xs[i + 1] + (.02 if i in (1, 2) else 0), z0 + .06, zt - .03, y, y + .04, .055, 'AluDark', c=.005); k.pf(xs[i] + .05, xs[i + 1] - .05, z0 + .115, zt - .085, y + .02, 'Glass')
        k.pf(xs[i] + .03, xs[i + 1] - .03, zt + .03, z1 - .06, .12, 'Glass')
        if i < 3: k.vbar(xs[i + 1], .05, zt + .03, z1 - .06, .07, .12, 'AluDark')
    for x in (xs[2] - .03, xs[2] + .03): k.box(x - .01, x + .01, .05, .085, z0 + .95, z0 + 1.25, 'Steel', skip='b')
    band(k, 3.2, 3.6, -.09)
    # slab with drip edge, upstand, divider
    k.prism([(0, .16), (-.885, .15), (-.90, .135), (-.90, .015), (-.885, 0), (-.86, 0), (-.855, .012), (-.83, .012), (-.825, 0), (0, 0)], 'x', 0, 4, 'Concrete', caps=True)
    k.pu(.02, 3.98, -.86, -.01, .1605, 'Tile')
    k.box(0, .05, -.84, 0, .16, 3.2, 'Alu', bv=.008, skip='bd'); k.pr(.052, -.79, -.06, .35, 3.1, 'GlassFrost')
    for z in (1.2, 2.2): k.box(.05, .058, -.80, -.05, z - .02, z + .02, 'Alu', skip='lb')
    # glass balustrade
    yr = -.82
    k.box(.05, 3.99, yr - .03, yr + .03, 1.20, 1.25, 'Steel', bv=.012, skip='l'); k.box(.05, 4, yr - .03, yr + .03, .16, .22, 'Alu', skip='dlr')
    for i in range(3):
        a = .08 + 1.295 * i; b = a + 1.27; k.pf(a, b, .22, 1.20, yr, 'Glass'); k.pb(a, b, .22, 1.20, yr + .008, 'Glass')
    for i in range(4): x = .07 + 1.295 * i; k.box(x - .02, x + .02, yr - .022, yr + .022, .16, 1.2, 'Steel', skip='td')
    # two chairs, a table, door mat
    for (x, a) in ((1.0, .5), (2.75, -.45)):
        with k.at(x, -.36, .165, rz=a, sx=.9, sy=.9, sz=.9):
            k.box(-.24, .24, -.24, .20, .38, .42, 'Plastic', bv=.015, skip='d', ed='t')
            with k.at(0, .20, .40, rx=-.22): k.box(-.24, .24, -.02, .02, 0, .48, 'Plastic', bv=.015)
            for s in (-1, 1):
                k.box(s * .25 - .025, s * .25 + .025, -.22, .22, .56, .59, 'Plastic', skip='d'); k.cyl((s * .25, -.20, 0), (s * .25, -.20, .56), .018, 5, 'Alu', caps=False); k.cyl((s * .25, .20, 0), (s * .25, .20, .56), .018, 5, 'Alu', caps=False)
    k.lathe([(.21, .44), (.22, .455), (.21, .47), (0, .47)], 12, 'Plastic', 1.9, -.40, .165); k.cyl((1.9, -.40, .165), (1.9, -.40, .61), .025, 6, 'Alu', caps=False); k.lathe([(.17, 0), (.16, .02), (.03, .04)], 8, 'Alu', 1.9, -.40, .165)
    updown(k, .2, 2.2, 0, 'AluDark', .22, .045)

def curtain(k, xs, half0=True, half1=True, fins=False, mat='Alu', cap=.09, dep=.13):
    z0, z1 = 1.0, 3.42
    # vision glass and spandrel set back behind the mullion caps
    X = ([0.0] if half0 else [0.0]) + list(xs) + [4.0]
    for i in range(len(X) - 1):
        a = X[i] + (cap / 2 if (i or half0) else 0); b = X[i + 1] - (cap / 2 if (i < len(X) - 2 or half1) else 0)
        k.rsweep(a, b, z0 + .0, z1, [(0, -.01), (.018, .055)], 'Rubber'); k.pf(a + .018, b - .018, z0 + .018, z1 - .018, .055, 'Glass'); k.rsweep(a + .018, b - .018, z0 + .018, z1 - .018, [(0, .04), (.016, .043), (.022, .055)], mat)
        k.rsweep(a, b, .10, z0 - .08, [(0, -.01), (.018, .03)], 'Rubber'); k.pf(a + .018, b - .018, .118, z0 - .098, .03, 'GlassDark'); k.rsweep(a + .10, b - .10, .20, z0 - .18, [(0, .03), (.01, .022), (.03, .022), (.04, .03)], 'GlassDark')
    for (z, h, y) in ((z0 - .04, .08, -.07), (z1 + .04, .08, -.07), (.05, .10, -.05), (3.55, .10, -.05)): k.hbar(0, 4, z, h, y, .06, mat, c=.012)
    k.hbar(0, 4, 3.48, .04, -.02, .06, 'AluDark')
    def mull(x, l, w):   # l = left part present, w half width
        y = -dep
        if l == 'both': k.vbar(x, cap, 0, 3.6, y, .06, mat, c=.014); k.vbar(x, cap * .45, 0, 3.6, y - .03, y, mat, c=.008)
        elif l == 'r': k.prism([(x, .06), (x, y - .03), (x, y), (x + cap / 2 - .014, y), (x + cap / 2, y + .014), (x + cap / 2, .06)], 'z', 0, 3.6, mat, caps=False, closed=False); k.prism([(x, y - .03), (x + cap * .2, y - .03), (x + cap * .2, y)], 'z', 0, 3.6, mat, caps=False, closed=False)
        else: k.prism([(x - cap / 2, .06), (x - cap / 2, y + .014), (x - cap / 2 + .014, y), (x, y), (x, y - .03), (x, .06)], 'z', 0, 3.6, mat, caps=False, closed=False); k.prism([(x - cap * .2, y), (x - cap * .2, y - .03), (x, y - .03)], 'z', 0, 3.6, mat, caps=False, closed=False)
    if half0: mull(0, 'r', 1)
    if half1: mull(4, 'l', 1)
    for x in xs: mull(x, 'both', 1)
    # splice sleeve and cap screws
    for x in xs:
        k.vbar(x, cap + .012, .30, .34, -dep - .006, .06, mat, c=.006)
        for j in range(3): k.box(x - .012, x + .012, -dep - .036, -dep - .028, .62 + 1.0 * j, .64 + 1.0 * j, 'Steel', skip='b')

def win_04(k, r): curtain(k, [4 / 3, 8 / 3])
def win_10(k, r): curtain(k, [1.6, 3.2], True, False)
def win_11(k, r): curtain(k, [.8, 2.4], False, True)
def win_12(k, r): curtain(k, [2.0])

def win_05(k, r):
    z0, z1 = 1.0, 2.6; M = 'Alu'
    k.prism([(0, z1), (.22, z1)], 'x', 0, 4, 'Stucco', caps=False, closed=False); k.prism([(.22, z0), (0, z0)], 'x', 0, 4, 'Stucco', caps=False, closed=False)
    for (z, s) in ((z0 + .03, 0), (z1 - .03, 0)): k.hbar(0, 4, z, .06, .05, .16, M, c=.008)
    for (a, b) in ((.05, 1.95), (2.05, 3.95)):
        m = (a + b) / 2 + (.3 if a < 1 else -.3)
        k.vbar(m, .05, z0 + .06, z1 - .06, .065, .14, M); k.rsweep(a, m - .025, z0 + .06, z1 - .06, [(0, .085), (.012, .11)], 'Rubber'); k.rsweep(m + .025, b, z0 + .06, z1 - .06, [(0, .085), (.012, .11)], 'Rubber')
        k.pf(a, m - .025, z0 + .06, z1 - .06, .11, 'Glass'); k.pf(m + .025, b, z0 + .06, z1 - .06, .11, 'Glass')
        k.frame(m + .03 if a < 1 else a + .01, b - .01 if a < 1 else m - .03, z0 + .07, z1 - .07, .075, .11, .045, M, c=.005)
    k.vbar(2.0, .10, z0, z1, .03, .16, M, c=.01); k.prism([(0, .03), (.04, .03), (.05, .04), (.05, .16)], 'z', z0, z1, M, caps=False, closed=False); k.prism([(3.95, .16), (3.95, .04), (3.96, .03), (4, .03)], 'z', z0, z1, M, caps=False, closed=False)
    sill(k, 0, 4, z0 - .0, -.10, .08, 'Alu', .06); k.hbar(0, 4, z1 + .05, .08, -.04, 0, M, c=.01)
    # fins and an eyebrow blade on brackets
    for i in range(5):
        x = i * 1.0; a, b = (x - .03, x + .03)
        sk = 'b'
        if i == 0: a = 0
        if i == 4: b = 4.0
        k.box(a, b, -.42, -.0, .72, 2.92, M, bv=.012, skip=sk, ed='f')
        for z in (.86, 2.78): k.box(max(0, x - .05), min(4, x + .05), -.05, 0, z - .05, z + .05, 'AluDark', bv=.008, skip='b', ed='f')
    k.prism([(-.06, 2.76), (-.60, 2.72), (-.62, 2.735), (-.60, 2.75), (-.06, 2.80)], 'x', 0, 4, M, caps=True)
    for j in range(3): k.box(0, 4, -.20 - .16 * j, -.14 - .16 * j, 2.82, 2.835, M, bv=.0)
    band(k, 3.3, 3.6, -.07, 'Stucco')

def win_06(k, r):
    P = [(.72, 0.0), (1.12, -.62), (2.88, -.62), (3.28, 0.0)]; z0, z1 = .90, 2.80; W = 'PaintWhite'
    x0, zz0, x1, zz1 = WIN['win_06']['open'][0]; reveal(k, x0, x1, zz0, zz1, .20)
    def off(d):      # offset polygon outwards
        out = []
        for i, p in enumerate(P):
            q = Vector((p[0], p[1])); ns = []
            for (a, b) in ((i - 1, i), (i, i + 1)):
                if 0 <= a and b < len(P): e = (Vector(P[b]) - Vector(P[a])).normalized(); ns.append(Vector((e.y, -e.x)))
            n = sum(ns, Vector((0, 0))); n = n / max(.3, n.length_squared / len(ns)) if len(ns) > 1 else ns[0]
            o = q + n * d
            if i in (0, 3): o = Vector((q.x + (-d * 1.15 if i == 0 else d * 1.15), 0.0))
            out.append((o.x, o.y))
        return out
    def ring(d0, zz, d1, zt, mat):
        A, B = off(d0), off(d1)
        for i in range(3): k.quad((A[i][0], A[i][1], zz), (A[i + 1][0], A[i + 1][1], zz), (B[i + 1][0], B[i + 1][1], zt), (B[i][0], B[i][1], zt), mat)
    def cap(d, z, mat, up):
        A = off(d); v = [(p[0], p[1], z) for p in A]; k.add(v, [tuple(range(4)) if up else (3, 2, 1, 0)], mat)
    # corbelled base, apron, sill, head, lead roof
    ring(-.30, .30, -.16, .42, 'StoneLight'); cap(-.30, .30, 'StoneLight', False); ring(-.12, .42, -.12, .46, 'StoneLight'); cap(-.12, .42, 'StoneLight', False); ring(-.12, .46, .02, .60, 'StoneLight'); ring(.02, .60, .02, .66, 'StoneLight'); 
    ring(.0, .66, .0, z0 - .06, W)
    ring(.05, z0 - .06, .05, z0 - .01, W); cap(.05, z0 - .06, W, False); cap(.05, z0 - .01, W, True)
    ring(.0, z1, .0, z1 + .14, W); cap(.0, z1, W, False); ring(.06, z1 + .14, .10, z1 + .20, W); cap(.06, z1 + .14, W, False); ring(.10, z1 + .20, .10, z1 + .24, W); ring(.10, z1 + .24, -.46, z1 + .46, 'AluDark')
    cap(-.46, z1 + .46, 'AluDark', True)
    for i in range(3):
        a, b = Vector((*P[i], 0)), Vector((*P[i + 1], 0)); d = b - a; L = d.length; ang = math.atan2(d.y, d.x)
        with k.at(a.x, a.y, 0, rz=ang):
            m = [L / 2] if i == 1 else []
            glazing(k, 0, L, z0, z1, .05, xs=m, zs=[2.25], w=.075, d=.10, mat=W, lo=False, gasket=False)
            k.rsweep(.06, L - .06, .70, z0 - .10, [(0, 0), (.01, -.012), (.03, -.012), (.04, 0)], W) if i == 1 else None
            if i == 1:
                for q in (.45, .9, 1.31): k.vbar(q, .02, z0 + .075, 2.2, .03, .05, W, c=.004) if q != .9 else None
    for p in P[1:3]: k.cyl((p[0], p[1], z0 - .02), (p[0], p[1], z1 + .02), .055, 8, W, caps=False)
    for (x, s) in ((P[0][0], 1), (P[3][0], -1)): k.vbar(x + s * .0, .08, z0, z1, -.03, .0, W)
    band(k)

def arch(k, cx, w, z0, zs, mat='StoneLight', n=10, y=0.0, depth=.25, rect_top=None, hood=.10, hy=-.08, x0=None, x1=None):
    """Arched opening of width w (springing at zs) inscribed in a rectangle: reveal, spandrels, projecting archivolt."""
    R = w / 2; pts = [(cx + R * math.cos(math.pi - math.pi * i / n), zs + R * math.sin(math.pi * i / n)) for i in range(n + 1)]
    top = rect_top if rect_top is not None else zs + R
    # reveal of the arch + jambs
    k.add([(p[0], yy, p[1]) for yy in (y, depth) for p in pts], [(i, n + 1 + i, n + 2 + i, i + 1) for i in range(n)], mat, 1)
    k.pr(cx - R, y, depth, z0, zs, mat); k.pl(cx + R, y, depth, z0, zs, mat)
    # spandrels fill the corners of the rectangle
    h = n // 2
    for (rng, corner) in ((range(0, h), (cx - R, top)), (range(h, n), (cx + R, top))):
        for i in rng:
            a, b = pts[i], pts[i + 1]; k.add([(a[0], y - .004, a[1]), (b[0], y - .004, b[1]), (corner[0], y - .004, corner[1])], [(0, 1, 2)], mat) if abs((b[0] - a[0]) * (corner[1] - a[1]) - (b[1] - a[1]) * (corner[0] - a[0])) > 1e-5 else None
    # archivolt
    pr = [(0, 0), (.012, hy + .02), (hood * .45, hy + .02), (hood * .55, hy), (hood - .012, hy), (hood, 0)]
    vs, fs = [], []
    for i in range(n + 1):
        t = math.pi - math.pi * i / n
        for (d, yy) in pr: vs.append((cx + (R + d) * math.cos(t), y + yy, zs + (R + d) * math.sin(t)))
    c = len(pr)
    for i in range(n):
        for j in range(c - 1): fs.append((i * c + j, i * c + j + 1, (i + 1) * c + j + 1, (i + 1) * c + j))
    nrm = _nrm([vs[q] for q in fs[2]])
    if nrm[1] > 0: fs = [f[::-1] for f in fs]
    k.add(vs, fs, mat); return pts

def win_07(k, r):
    S = 'StoneLight'
    for (x0, z0, x1, z1) in PAIR:
        w = x1 - x0; cx = (x0 + x1) / 2; zs = z1 - w / 2
        pts = arch(k, cx, w, z0, zs, S, 8, 0, .22, hood=.13); k.pu(x0, x1, 0, .22, z0, S)
        # timber frame following the arch
        k.box(x0, x0 + .06, .08, .16, z0, zs, 'WoodDark', skip='lbtd', bv=.006, ed='f'); k.box(x1 - .06, x1, .08, .16, z0, zs, 'WoodDark', skip='rbtd', bv=.006, ed='f'); k.box(x0 + .06, x1 - .06, .08, .16, z0, z0 + .07, 'WoodDark', skip='lrbd', bv=.006, ed='f')
        n = 8; R = w / 2; vs, fs = [], []
        for i in range(n + 1):
            t = math.pi - math.pi * i / n
            for (rr, yy) in ((R, .08), (R - .06, .08), (R - .06, .16)): vs.append((cx + rr * math.cos(t), yy, zs + rr * math.sin(t)))
        for i in range(n):
            for j in range(2): fs.append((i * 3 + j, i * 3 + j + 1, (i + 1) * 3 + j + 1, (i + 1) * 3 + j)[::-1])
        if _nrm([vs[q] for q in fs[0]])[1] > 0: fs = [f[::-1] for f in fs]
        k.add(vs, fs, 'WoodDark')
        k.vbar(cx, .05, z0 + .07, zs, .085, .14, 'WoodDark'); k.hbar(x0 + .06, x1 - .06, zs, .06, .085, .14, 'WoodDark'); k.vbar(cx, .035, zs + .03, z1 - .07, .095, .14, 'WoodDark'); k.hbar(x0 + .06, cx - .025, (z0 + zs) / 2, .03, .095, .14, 'WoodDark'); k.hbar(cx + .025, x1 - .06, (z0 + zs) / 2, .03, .095, .14, 'WoodDark')
        k.pf(x0 + .05, x1 - .05, z0 + .06, zs + .01, .13, 'Glass'); gp = [(cx + (R - .05) * math.cos(math.pi * i / 8), .13, zs + (R - .05) * math.sin(math.pi * i / 8)) for i in range(9)]; k.add(gp, [tuple(range(9))], 'Glass')
        k.prism([(cx - .07, z1 - .03), (cx + .07, z1 - .03), (cx + .11, z1 + .20), (cx - .11, z1 + .20)], 'y', -.13, 0, S)     # keystone
        # balustrade panel below the sill
        sill(k, x0 - .20, x1 + .20, z0 - .0, -.20, .12, S)
        k.box(x0 - .16, x1 + .16, -.06, 0, .30, .83, S, bv=.012, skip='bt'); k.rsweep(x0 - .02, x1 + .02, .40, .74, [(0, -.06), (.015, -.085), (.045, -.085), (.06, -.06)], S)
        k.box(x0 - .20, x1 + .20, -.10, 0, .22, .30, S, bv=.015, skip='b')
        for x in (x0 - .09, x1 + .09):
            k.box(x - .085, x + .085, -.17, .0, z0, z0 + .12, S, bv=.012, skip='bd', ed='f')
            k.hlathe([(.082, .12), (.078, .15), (.058, .18), (.052, zs - z0 - .19), (.062, zs - z0 - .16), (.055, zs - z0 - .14), (.084, zs - z0 - .07)], 6, S, x, -.085, z0)
            k.box(x - .09, x + .09, -.175, .0, zs - .07, zs, S, bv=.012, skip='b', ed='f')
    band(k, 3.30, 3.6, -.14, S)
    for i in range(12): x = 1 / 6 + i / 3; k.box(x - .06, x + .06, -.12, -.0, 3.21, 3.31, S, skip='bt')

def win_08(k, r):
    x0, z0, x1, z1 = BAYS; S = 'StoneLight'
    reveal(k, x0, x1, z0, z1, .25, S)
    # stepped piers at the bay edges and beside the window
    for s in (0, 1):
        with k.at(4 * s, 0, 0, sx=-1 if s else 1):
            k.prism([(0, 0), (0, -.30), (.13, -.30), (.15, -.28), (.15, -.20), (.28, -.20), (.30, -.18), (.30, -.11), (.50, -.11), (.52, -.09), (.52, 0)], 'z', 0, 3.6, S, caps=False, closed=False)
            for x in (.40, .68, .78): k.vbar(x, .05, 0, 3.6, -.145 if x < .5 else -.045, -.10 if x < .5 else 0, S, c=.015)
    # stepped head and fluted apron
    k.rsweep(x0 - .10, x1 + .10, z0 - .10, z1 + .10, [(0, 0), (0, -.06), (.02, -.08), (.06, -.08), (.065, -.04), (.10, -.04), (.10, 0)], S)
    for i in range(9):
        x = x0 + (x1 - x0) * (i + .5) / 9; hh = .40 - .03 * abs(i - 4); k.vbar(x, .15, .02, .02 + hh, -.09 + .008 * abs(i - 4), 0, S, c=.03, ends='t')
    # chevrons over the window line: bronze spandrel sunburst
    c = 2.0
    for i in range(7):
        a = math.pi * (i + .5) / 7; k.prism([(c + .10 * math.cos(a) - .012, .06 + .10 * math.sin(a)), (c + .10 * math.cos(a) + .012, .06 + .10 * math.sin(a)), (c + .40 * math.cos(a) + .03, .06 + .36 * math.sin(a)), (c + .40 * math.cos(a) - .03, .06 + .36 * math.sin(a))], 'y', -.115, -.06, 'Brass')
    k.box(x0 - .14, x1 + .14, -.12, .10, z0 - .09, z0 - .01, 'StoneDark', bv=.015, skip='b')
    # bronze steel window: tall lights, marginal glazing
    glazing(k, x0, x1, z0, z1, .16, xs=[x0 + .36, 2.0, x1 - .36], zs=[z0 + .62, z1 - .52], w=.055, d=.10, mat='Bronze', lo=False, mw=.045, gasket=False)
    k.box(c - .06, c + .06, .05, .10, z0 + .58, z0 + .66, 'Brass', bv=.015, skip='b')
    # stepped crown at the floor line
    for (a, b, y) in ((.52, 3.48, -.10), (.9, 3.1, -.14), (1.3, 2.7, -.18)): k.box(a, b, y, 0, 3.42, 3.6 - (.04 if y > -.12 else .02 if y > -.16 else 0), S, bv=.015, skip='b')

def ac_unit(k, x0, x1, y0, y1, z0, z1, fan=.45):
    """Split condenser: casing, fan grille, louvre slots, feet."""
    k.box(x0, x1, y0, y1, z0, z1, 'PaintWhite', bv=.015, skip='d')
    h = z1 - z0; R = min(h * .42, (x1 - x0) * .32); cx = x0 + (x1 - x0) * .40; cz = (z0 + z1) / 2
    k.discf(cx, y0 - .002, cz, R, 'PaintBlack', 16)
    with k.at(cx, y0 - .004, cz, rx=rad(90)):
        k.torus(0, 0, .006, R, .012, 'PaintWhite', 16, 4)
        for q in (.35, .68): k.torus(0, 0, .012, R * q, .006, 'Steel', 12, 3)
        k.lathe([(R * .2, 0), (R * .18, .02), (0, .025)], 8, 'Plastic')
    for i in range(4): a = PI2 * i / 8; k.cyl((cx + R * math.cos(a), y0 - .016, cz + R * math.sin(a)), (cx - R * math.cos(a), y0 - .016, cz - R * math.sin(a)), .005, 3, 'Steel', caps=False)
    for i in range(6): k.box(x1 - (x1 - x0) * .22, x1 - .03, y0 - .004, y0 + .004, z0 + h * (.2 + .11 * i), z0 + h * (.24 + .11 * i), 'Plastic', skip='b')
    for i in range(5): k.box(x0 - .003, x0 + .004, y0 + .05, y1 - .04, z0 + h * (.2 + .14 * i), z0 + h * (.25 + .14 * i), 'Plastic', skip='r')

def win_09(k, r):
    x0, z0, x1, z1 = PUNCH
    reveal(k, x0, x1, z0, z1); sill(k, x0 - .12, x1 + .12, z0 - .02, -.12, .09); k.box(x0 - .12, x1 + .12, -.04, 0, z1 + .02, z1 + .22, 'StoneLight', bv=.012, skip='b')
    k.frame(x0, x1, z0, z1, .08, .20, .05, 'Alu'); m = 2.0
    for (a, b, y) in ((x0 + .05, m + .03, .10), (m - .03, x1 - .05, .14)): k.frame(a, b, z0 + .05, z1 - .05, y, y + .035, .05, 'Alu', c=.005); k.pf(a + .045, b - .045, z0 + .095, z1 - .095, y + .018, 'Glass')
    # roller-shutter box and the shutter part-way down
    k.box(x0 + .01, x1 - .01, -.02, .08, z1 - .22, z1 - .01, 'PaintWhite', bv=.015, skip='b')
    for i in range(6): k.hbar(x0 + .05, x1 - .05, z1 - .245 - .045 * i, .042, .035, .06, 'Plastic', c=.012)
    for x in (x0 + .03, x1 - .03): k.box(x - .025, x + .025, .02, .08, z0, z1 - .22, 'PaintWhite', skip='btd')
    # condenser on wall brackets, pipe and cable run, condensate pipe
    ac_unit(k, 1.52, 2.42, -.46, -.10, .18, .74)
    for x in (1.64, 2.30):
        k.box(x - .02, x + .02, -.48, 0, .14, .18, 'Steel', skip='b'); k.box(x - .02, x + .02, -.025, 0, -.0 + .02, .62, 'Steel', skip='b'); k.prism([(-.40, .14), (-.36, .14), (-.02, .03), (-.02, .06 + .01)], 'x', x - .012, x + .012, 'Steel')
        for y in (-.40, -.16): k.box(x - .025, x + .025, y - .03, y + .03, .18, .19, 'Rubber', skip='d')
    k.tube([(2.42, -.22, .32), (2.60, -.20, .32), (2.66, -.05, .40), (2.66, -.04, 1.4), (3.02, -.04, 1.5)], .024, 6, 'PaintWhite'); k.tube([(2.42, -.28, .26), (2.64, -.10, .26), (2.72, -.04, .34), (2.72, -.04, 1.36)], .011, 5, 'PaintBlack')
    k.tube([(2.0, -.2, .20), (2.0, -.2, .12), (2.0, -.05, .06), (2.0, -.04, 0)], .012, 5, 'Plastic')
    for z in (.7, 1.15): k.box(2.62, 2.76, -.07, 0, z - .012, z + .012, 'Steel', skip='b')
    k.box(2.98, 3.06, -.06, 0, 1.44, 1.56, 'Plastic', bv=.01, skip='b')
    band(k)

def win_13(k, r):
    x0, z0, x1, z1 = WIN['win_13']['open'][0]
    reveal(k, x0, x1, z0, z1, .18, 'Steel'); k.frame(x0 - .06, x1 + .06, z0 - .06, z1 + .06, -.05, 0, .06, 'Steel', c=.01)
    xs = [x0 + (x1 - x0) * i / 4 for i in range(1, 4)]; glazing(k, x0, x1, z0, z1, .06, xs=xs, zs=[(z0 + z1) / 2], w=.045, d=.07, mat='AluDark', lo=False, mw=.035, gasket=False)
    for i in (1, 2): a = x0 + (x1 - x0) * i / 4 + .02; b = a + (x1 - x0) / 4 - .04; k.frame(a, b, (z0 + z1) / 2 + .02, z1 - .05, -.01, .05, .03, 'AluDark', c=.005)
    k.prism([(0, z1 + .16), (-.22, z1 + .10), (-.22, z1 + .08), (0, z1 + .13)], 'x', x0 - .12, x1 + .12, 'Steel'); k.box(x0 - .10, x1 + .10, -.09, 0, z0 - .10, z0 - .06, 'Steel', bv=.008, skip='b')

# ------------------------------------------------------------------ D) interior atlas
# 4 x 4 cells of 256 px. Every room is a cube (RW wide, high and deep); the camera stands one room width in front of the centre of
# the opening (fov 53.13 degrees), so the opening fills the cell and the far wall fills its middle 50 % (far-plane fraction 0.5).
RW = 3.6
ROOM_MATS = {
    'w_cream': ((.70, .63, .52), .9), 'w_grey': ((.50, .51, .52), .9), 'w_blue': ((.20, .28, .38), .9), 'w_sage': ((.36, .42, .33), .9), 'w_white': ((.74, .73, .70), .9),
    'w_tan': ((.52, .40, .29), .9), 'w_char': ((.09, .09, .10), .8), 'w_plum': ((.22, .10, .15), .9), 'w_gold': ((.60, .46, .24), .8), 'w_teal': ((.10, .26, .27), .9),
    'f_beige': ((.38, .31, .24), .95), 'f_grey': ((.20, .20, .22), .95), 'f_navy': ((.05, .07, .13), .95), 'f_red': ((.24, .045, .05), .95), 'f_gold': ((.36, .25, .11), .95),
    'b_white': ((.80, .78, .74), .9), 'b_blue': ((.12, .19, .32), .9), 'b_rust': ((.40, .16, .08), .9), 'b_green': ((.13, .23, .16), .9), 'b_grey': ((.32, .32, .33), .9), 'b_gold': ((.50, .36, .13), .8),
    'Curtain': ((.58, .51, .41), .95), 'CurtainD': ((.22, .17, .15), .95), 'CurtainB': ((.16, .22, .30), .95), 'Sheer': ((.80, .78, .74), .95), 'Mirror': ((.85, .87, .88), .03),
}
GLOW = {'Shade': ((.86, .74, .55), 0.0, 5.0), 'LightWarm': ((1, .66, .30), 0, 12), 'LightPanel': ((1, .96, .90), .6, 4.2), 'Screen': ((.16, .42, .95), .05, 3.2), 'NightSky': ((.02, .03, .06), 0, 0), 'ScreenOff': ((.01, .01, .012), 0, 0), 'PanelOff': ((.75, .75, .73), 0, .0)}

class Room:
    def __init__(s, r): s.k = KB(); s.day = KB(); s.night = KB(); s.L = []; s.r = r
    def lamp(s, x, y, z, e, col=(1, .72, .42), rad_=.10): s.L.append((x, y, z, e, col, rad_))

def rbox(R, wall, floor, back=None, ceil='w_white', left=None, right=None, skirt='w_white', crown=True, down=0, dglow='LightWarm'):
    k = R.k; h = RW / 2
    k.pu(-h, h, 0, RW, 0, floor); k.pd(-h, h, 0, RW, RW, ceil); k.pr(-h, 0, RW, 0, RW, left or wall); k.pl(h, 0, RW, 0, RW, right or wall); k.pf(-h, h, 0, RW, RW, back or wall)
    if skirt:
        k.box(-h, h, RW - .02, RW, 0, .14, skirt, bv=.006, skip='bdlr'); k.box(-h, -h + .02, 0, RW, 0, .14, skirt, skip='ldb'); k.box(h - .02, h, 0, RW, 0, .14, skirt, skip='rdb')
    if crown:
        k.prism([(RW - .14, RW), (RW - .12, RW - .05), (RW - .03, RW - .11), (RW, RW - .15)], 'x', -h, h, ceil, caps=False, closed=False)
        for s_ in (1, -1):
            with k.at(sx=s_): k.prism([(-h, RW - .15), (-h + .03, RW - .11), (-h + .12, RW - .05), (-h + .14, RW), (-h, RW)], 'y', 0.0, RW, ceil, caps=True, closed=True)
    for i in range(down):
        x = -h + RW * (i + .5) / down
        for y in (1.2, 2.6): k.lathe([(.07, -.012), (.09, 0)], 12, 'Alu', x, y, RW); k.disc(x, y, RW - .012, .07, dglow, 12); R.lamp(x, y, RW - .12, 9)

def drape(k, x0, x1, y, mat, z0=.03, z1=RW - .12, folds=None, amp=.045):
    folds = folds or max(3, int((x1 - x0) / .11)); n = folds * 6; vs, fs = [], []
    for i in range(n + 1):
        t = i / n; x = x0 + (x1 - x0) * t; p = t * folds * PI2
        vs += [(x + .015 * math.cos(p), y + amp * math.sin(p), z0), (x + .010 * math.cos(p), y + amp * .7 * math.sin(p + .2), z1)]
    for i in range(n): fs.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1))
    k.add(vs, fs, mat); k.cyl((x0 - .03, y, z1 + .02), (x1 + .03, y, z1 + .02), .018, 6, 'Brass')

def curtains(R, mat, day=.30, nl=.5, nr=.5, y=.10):
    h = RW / 2
    for (kb, a, b) in ((R.day, day, day), (R.night, nl, nr)):
        if a > 0: drape(kb, -h, -h + a, y, mat)
        if b > 0: drape(kb, h - b, h, y, mat)

def bed(R, x, y, rz=0, w=1.8, L=2.0, base='WoodDark', duvet='b_white', throw='b_blue', head='WoodDark', hh=1.25, pil='b_white'):
    k = R.k
    with k.at(x, y, 0, rz=rz):
        k.box(-w / 2, w / 2, -L, 0, .08, .34, base, bv=.02); k.box(-w / 2 + .02, w / 2 - .02, -L + .02, -.04, .34, .58, 'b_white', bv=.05)
        k.box(-w / 2 - .03, w / 2 + .03, -L - .02, -.62, .30, .64, duvet, bv=.06); k.box(-w / 2 - .04, w / 2 + .04, -L - .03, -L + .55, .28, .655, throw, bv=.06); k.box(-w / 2 + .02, w / 2 - .02, -.72, -.56, .58, .65, 'b_white', bv=.03)
        k.box(-w / 2 - .08, w / 2 + .08, -.08, 0, 0, hh, head, bv=.03)
        n = 2 if w > 1.5 else 1
        for i in range(n):
            c = (i - (n - 1) / 2) * w / n
            with k.at(c, -.22, .62, rx=-.6): k.box(-.36, .36, -.10, .08, -.02, .44, pil, bv=.08)
            with k.at(c, -.38, .62, rx=-.75): k.box(-.30, .30, -.08, .06, -.02, .36, throw if i == 0 else pil, bv=.07)

def lampT(R, x, y, z, e=14, base='Brass', s=1.0):
    k = R.k
    with k.at(x, y, z, sx=s, sy=s, sz=s):
        k.lathe([(.08, 0), (.085, .015), (.03, .04), (.05, .14), (.06, .20), (.02, .28), (.012, .34)], 12, base); k.lathe([(.17, .30), (.12, .56)], 16, 'Shade'); k.lathe([(.115, .56), (.165, .30)], 16, 'Shade')
    R.lamp(x, y, z + .46 * s, e, rad_=.09)
def lampF(R, x, y, e=22, base='Brass', h=1.55):
    k = R.k; k.lathe([(.16, 0), (.15, .02), (.014, .035), (.012, h)], 10, base, x, y, 0); k.lathe([(.24, h - .05), (.17, h + .28)], 16, 'Shade', x, y, 0); k.lathe([(.165, h + .28), (.235, h - .05)], 16, 'Shade', x, y, 0); R.lamp(x, y, h + .12, e, rad_=.1)
def night_stand(R, x, y, rz=0, mat='WoodDark', lamp=True):
    k = R.k
    with k.at(x, y, 0, rz=rz):
        k.box(-.26, .26, -.44, 0, .08, .56, mat, bv=.012); k.hbar(-.22, .22, .42, .20, -.452, -.44, mat, c=.006); k.hbar(-.22, .22, .19, .20, -.452, -.44, mat, c=.006); k.ball(0, -.465, .42, .018, 'Brass', 6, 4); k.ball(0, -.465, .19, .018, 'Brass', 6, 4)
    c, s_ = math.cos(rz), math.sin(rz)
    if lamp: lampT(R, x + .22 * s_, y - .22 * c, .56)
def art(R, x0, x1, z0, z1, wall='b', mats=('b_blue', 'b_rust'), frame='PaintBlack', off=0.0):
    """Framed picture on the back (b), left (l) or right (r) wall; x0..x1 is the position along the wall."""
    k = R.k; h = RW / 2
    tr = {'b': dict(x=0, y=RW, rz=0), 'l': dict(x=-h, y=0, rz=rad(90)), 'r': dict(x=h, y=RW, rz=rad(-90))}[wall]
    with k.at(**tr):
        k.frame(x0, x1, z0, z1, -.05, 0, .035, frame, c=.006); k.pf(x0 + .03, x1 - .03, z0 + .03, z1 - .03, -.02, 'Paper'); w, hh = x1 - x0, z1 - z0
        k.pf(x0 + w * .14, x1 - w * .14, z0 + hh * .14, z1 - hh * .14, -.022, mats[0]); k.pf(x0 + w * .14, x1 - w * .14, z0 + hh * .14, z0 + hh * .45, -.024, mats[1]); k.discf(x0 + w * .62, -.026, z0 + hh * .62, min(w, hh) * .12, 'b_gold', 14)
def wall_tv(R, c, z0, z1, w, wall='l', on='Screen', e=10):
    k = R.k; h = RW / 2; tr = {'b': dict(x=0, y=RW, rz=0), 'l': dict(x=-h, y=0, rz=rad(90)), 'r': dict(x=h, y=RW, rz=rad(-90))}[wall]
    with k.at(**tr): k.box(c - w / 2, c + w / 2, -.06, 0, z0, z1, 'PaintBlack', bv=.008, skip='b'); k.pf(c - w / 2 + .02, c + w / 2 - .02, z0 + .02, z1 - .02, -.062, on)
    if on == 'Screen':
        p = {'l': (-h + .25, c), 'r': (h - .25, RW - c), 'b': (c, RW - .25)}[wall]; R.lamp(p[0], p[1], (z0 + z1) / 2, e, (.35, .55, 1.0), .25)
def desk(R, x, y, rz=0, w=1.2, top='Wood', leg='PaintBlack', mon=1, on=True, ch='PaintBlack', lamp=False):
    k = R.k
    with k.at(x, y, 0, rz=rz):
        table_sq(k, 0, 0, w, .65, .74, top, leg, z=0)
        for i in range(mon): monitor(k, (i - (mon - 1) / 2) * .56, .12, .74, .5, .31, rad(180))
        for i in range(mon): monitor(k, (i - (mon - 1) / 2) * .56, .14, .74, .5, .31, 0) if not on else None
        k.box(-.2, .2, -.22, -.08, .745, .76, 'PaintBlack', bv=.004); k.box(w / 2 - .35, w / 2 - .12, -.2, .1, .745, .775, 'Paper')
        chair(k, 0, -.55, rad(180), ch, 'Steel', z=0) if ch else None
    if lamp: lampT(R, x + (w / 2 - .2) * math.cos(rz), y + (w / 2 - .2) * math.sin(rz) + .1, .74, 9, 'PaintBlack', .8)
def bookcase(R, x0, x1, z1=2.3, wall='b', mat='Wood', rows=5):
    k = R.k; r = R.r; h = RW / 2; tr = {'b': dict(x=0, y=RW, rz=0), 'l': dict(x=-h, y=0, rz=rad(90)), 'r': dict(x=h, y=RW, rz=rad(-90))}[wall]
    with k.at(**tr):
        for x in (x0, x1 - .035): k.box(x, x + .035, -.34, 0, 0, z1, mat, skip='b')
        k.pf(x0, x1, 0, z1, -.012, mat)
        for j in range(rows + 1):
            z = .06 + (z1 - .1) * j / rows; k.box(x0, x1, -.34, 0, z, z + .03, mat, skip='b')
            if j < rows:
                x = x0 + .05
                while x < x1 - .08:
                    if r.random() < .82: w = r.uniform(.025, .06); hh = (z1 - .1) / rows * r.uniform(.55, .85); k.box(x, x + w - .003, -.28 + r.uniform(0, .05), -.04, z + .03, z + .03 + hh, r.choice(['b_blue', 'b_rust', 'b_green', 'Paper', 'w_char', 'b_gold', 'b_grey', 'PaintRed']), skip='b'); x += w
                    else: x += r.uniform(.1, .25)
def rug(R, x0, x1, y0, y1, mat, edge='b_white'): R.k.box(x0, x1, y0, y1, .002, .014, edge, skip='d'); R.k.pu(x0 + .08, x1 - .08, y0 + .08, y1 - .08, .0155, mat)

# row 0: hotel rooms -------------------------------------------------
def room_0(R):
    rbox(R, 'w_cream', 'f_beige', down=2); bed(R, 0, RW - .02, 0, 1.9, duvet='b_white', throw='b_blue', head='WoodDark', hh=1.35)
    night_stand(R, -1.35, RW); night_stand(R, 1.35, RW); art(R, -.75, .75, 1.75, 2.55, 'b'); wall_tv(R, 1.6, 1.2, 1.85, 1.1, 'l'); R.k.box(-1.78, -1.36, 1.0, 2.2, 0, .75, 'WoodDark', bv=.012); desk(R, 1.40, 1.45, rad(-90), 1.1, 'WoodDark', mon=0, ch=None); lampT(R, 1.5, 1.8, .74, 9); art(R, 1.2, 1.9, 1.4, 2.3, 'r', ('b_rust', 'b_gold')); curtains(R, 'Curtain', .28, .62, .62)
def room_1(R):
    rbox(R, 'w_tan', 'f_navy', back='w_cream', down=2)
    for y in (1.35, 3.0): bed(R, RW / 2 - .02, y, rad(-90), 1.25, 1.9, duvet='b_white', throw='b_rust', head='Wood', hh=1.2)
    night_stand(R, RW / 2, 2.18, rad(-90)); R.k.box(-1.78, -1.30, .9, 3.0, 0, .72, 'Wood', bv=.012); wall_tv(R, 1.9, 1.15, 1.8, 1.2, 'l'); art(R, -.9, .6, 1.5, 2.5, 'b', ('b_green', 'b_gold')); art(R, .3, 1.0, 1.5, 2.2, 'r', ('b_blue', 'b_white')); lampF(R, -1.45, 3.3, 20); curtains(R, 'CurtainB', .25, .9, .35)
def room_2(R):
    rbox(R, 'w_blue', 'Wood', ceil='w_white', back='w_grey', down=0); bed(R, -RW / 2 + .02, 2.45, rad(90), 1.7, 2.0, duvet='b_grey', throw='b_gold', head='b_grey', hh=1.4); night_stand(R, -RW / 2, 1.25, rad(90)); desk(R, .95, 3.2, 0, 1.3, 'Wood', mon=0, ch='Wood'); lampT(R, 1.4, 3.25, .74, 12); R.k.frame(.45, 1.45, 1.1, 2.3, RW - .05, RW, .05, 'Brass'); R.k.pf(.5, 1.4, 1.15, 2.25, RW - .02, 'Mirror'); sofa(R.k, 1.2, 1.5, .9, rad(-90), 'b_gold', cush=1, z=0); rug(R, -.4, 1.3, .9, 2.6, 'b_blue'); art(R, 1.7, 2.9, 1.6, 2.4, 'l', ('b_gold', 'b_rust')); pendant(R.k, .95, 2.1, RW, 1.1, 'Brass', .22); R.lamp(.95, 2.1, RW - 1.35, 16); curtains(R, 'Curtain', .30, .45, 1.0)
def room_3(R):
    rbox(R, 'w_sage', 'f_grey', back='WoodDark', down=2); k = R.k
    for i in range(9): k.vbar(-1.7 + .425 * i, .06, .15, RW - .2, RW - .03, RW, 'Wood', c=.01)
    bed(R, 0, RW - .04, 0, 2.0, 2.0, duvet='b_white', throw='b_green', head='b_green', hh=1.15); k.box(-1.75, 1.75, RW - .10, RW - .04, 1.22, 1.26, 'LightWarm'); R.lamp(0, RW - .25, 1.4, 14)
    for x in (-1.35, 1.35): night_stand(R, x, RW, 0, 'Wood', False); pendant(k, x, RW - .3, RW, 2.1, 'Brass', .13, kind='globe'); R.lamp(x, RW - .3, 1.35, 10)
    with k.at(-1.79, 1.6, 1.8, ry=rad(90)): k.lathe([(.52, 0), (.52, .03), (.46, .03)], 28, 'Brass'); k.disc(0, 0, .02, .47, 'Mirror', 28, up=True)
    sofa(k, 1.25, 1.3, 1.1, rad(-90), 'b_green', cush=1, z=0); wall_tv(R, 2.2, 1.2, 1.8, 1.0, 'l', 'ScreenOff'); art(R, 1.8, 2.7, 1.5, 2.4, 'r', ('w_teal', 'b_gold')); curtains(R, 'CurtainD', .26, .7, .7)
# row 1: offices -----------------------------------------------------
def panels(R, rows=((1.0,), (2.4,)), on=True, w=1.2, d=.3):
    for (y,) in rows:
        for x in (-.9, .9):
            R.k.box(x - w / 2 - .03, x + w / 2 + .03, y - d / 2 - .03, y + d / 2 + .03, RW - .03, RW, 'Alu', skip='t'); R.k.pd(x - w / 2, x + w / 2, y - d / 2, y + d / 2, RW - .032, 'LightPanel' if on else 'PanelOff')
            if on: R.lamp(x, y, RW - .25, 22, (1, .95, .88), .3)
def room_4(R):
    rbox(R, 'w_white', 'f_grey', back='w_blue', crown=False); panels(R)
    for x in (-.95, .95):
        for (y, rz) in ((1.35, rad(180)), (2.15, 0)): desk(R, x, y, rz, 1.35, 'w_white', 'Alu', 2, True, 'w_char')
        R.k.box(x - .68, x + .68, 1.72, 1.76, .5, 1.15, 'b_grey', bv=.01)
    R.k.box(-1.6, 1.6, RW - .5, RW - .02, 0, 1.0, 'w_white', bv=.01); [R.k.box(-1.5 + .42 * i, -1.2 + .42 * i, RW - .42, RW - .1, 1.0, 1.28, R.r.choice(['b_blue', 'Paper', 'b_rust'])) for i in range(8) if i % 3]; art(R, -1.3, 1.3, 1.6, 2.5, 'b', ('b_white', 'w_teal'), 'Alu'); plant(R.k, R.r, 1.5, 3.2, 1.5, 'w_white', z=0)
def room_5(R):
    rbox(R, 'w_grey', 'f_navy', back='Wood', crown=False); panels(R); k = R.k
    k.box(-.75, .75, .9, 2.9, .70, .75, 'WoodDark', bv=.015); k.box(-.25, .25, 1.3, 2.5, 0, .70, 'w_char')
    for y in (1.15, 1.7, 2.25, 2.75): chair(k, -1.05, y, rad(90), 'w_char', 'Steel', z=0); chair(k, 1.05, y, rad(-90), 'w_char', 'Steel', z=0)
    chair(k, 0, 3.15, 0, 'w_char', 'Steel', z=0); wall_tv(R, 0, 1.35, 2.35, 1.7, 'b', 'Screen', 14); k.box(-1.79, -1.76, .8, 2.9, 1.0, 2.2, 'b_white', skip='l'); art(R, 1.2, 2.4, 1.3, 2.2, 'r', ('b_rust', 'b_blue')); [k.box(-.1 + .0 * i, .1, 1.3 + .5 * i, 1.5 + .5 * i, .75, .765, 'Paper') for i in range(3)]
def room_6(R):
    rbox(R, 'w_cream', 'Wood', back='w_tan', down=2); bookcase(R, -1.7, -.2, 2.5); bookcase(R, .2, 1.7, 2.5); k = R.k; rug(R, -1.5, 1.5, .8, 3.0, 'b_rust')
    k.box(-.9, .9, 1.7, 2.4, .70, .76, 'WoodDark', bv=.015); k.box(-.85, -.4, 1.75, 2.38, 0, .70, 'WoodDark', bv=.01); k.box(.4, .85, 1.75, 2.38, 0, .70, 'WoodDark', bv=.01); k.box(-.4, .4, 1.8, 1.84, .2, .70, 'WoodDark'); chair(k, 0, 2.75, 0, 'w_char', 'Steel', z=0); chair(k, -.55, 1.15, rad(170), 'b_green', 'WoodDark', z=0); chair(k, .55, 1.15, rad(190), 'b_green', 'WoodDark', z=0); lampT(R, .65, 2.1, .76, 14); monitor(k, -.35, 2.1, .76, .5, .3, rad(160)); plant(k, R.r, -1.5, 1.1, 1.5, 'WoodDark', z=0); art(R, 1.2, 2.1, 1.5, 2.4, 'l', ('w_teal', 'b_gold')); art(R, 1.4, 2.3, 1.5, 2.4, 'r', ('b_blue', 'b_rust')); curtains(R, 'Curtain', .22, .35, .35)
def room_7(R):
    rbox(R, 'w_white', 'f_beige', back='w_sage', crown=False); panels(R, on=False); k = R.k
    for x in (-.95, .95):
        for y in (1.2, 2.4):
            k.box(x - .75, x + .75, y + .42, y + .46, 0, 1.35, 'b_grey', bv=.01); k.box(x - .02, x + .02, y - .35, y + .42, 0, 1.35, 'b_grey', bv=.01) if abs(x) < 0 else None; desk(R, x, y + .05, 0, 1.3, 'w_white', 'Steel', 1, True, 'b_blue')
    for i in range(4): k.box(-1.7 + .5 * i, -1.22 + .5 * i, RW - .5, RW, 0, 1.3, 'Steel', bv=.01); [k.box(-1.5 + .5 * i, -1.42 + .5 * i, RW - .52, RW - .5, .25 + .42 * j, .28 + .42 * j, 'Chrome') for j in range(3)]
    with k.at(.9, RW - .01, 2.4, rx=rad(90)): k.lathe([(.24, 0), (.24, .03), (.21, .03)], 20, 'PaintBlack'); k.disc(0, 0, .02, .215, 'b_white', 20, up=True)
    lampT(R, 1.35, 2.5, .74, 10, 'PaintBlack', .8); R.lamp(-.9, RW - .6, 1.6, 3, (.6, .8, 1), .3); plant(k, R.r, 1.5, 3.2, 1.3, 'w_char', z=0)
# row 2: apartments ---------------------------------------------------
def room_8(R):
    rbox(R, 'w_cream', 'Wood', down=0); k = R.k; sofa(k, 0, 3.05, 2.2, 0, 'b_grey', z=0, cush=3, pil='b_rust'); art(R, -.9, -.05, 1.35, 2.3, 'b'); art(R, .1, .9, 1.35, 2.3, 'b', ('b_rust', 'b_gold')); lampF(R, 1.5, 3.2, 26); rug(R, -1.3, 1.3, 1.2, 2.7, 'b_blue'); table_sq(k, 0, 1.9, 1.1, .6, .42, 'Wood', 'PaintBlack', z=0); k.lathe([(.05, 0), (.08, .08), (.04, .2)], 10, 'b_gold', .2, 1.9, .42); plant(k, R.r, -1.45, 3.15, 1.7, 'w_white', z=0); k.box(-1.78, -1.4, 1.0, 2.4, 0, .5, 'WoodDark', bv=.01); wall_tv(R, 1.7, .75, 1.5, 1.3, 'l', 'Screen', 16); bookcase(R, 1.2, 2.5, 1.9, 'r'); curtains(R, 'Sheer', .25, .6, .35)
def room_9(R):
    rbox(R, 'w_white', 'Tile', back='w_sage', down=2, crown=False); k = R.k
    k.box(-1.78, 1.1, RW - .62, RW, .10, .88, 'w_teal', bv=.008); k.box(-1.8, 1.12, RW - .65, RW, .88, .92, 'w_char', bv=.006)
    for i in range(6): k.frame(-1.75 + .475 * i, -1.31 + .475 * i, .14, .84, RW - .64, RW - .62, .06, 'w_teal'); k.box(-1.42 + .475 * i, -1.40 + .475 * i, RW - .67, RW - .64, .55, .75, 'Brass')
    for i in range(6): k.box(-1.76 + .475 * i, -1.31 + .475 * i, RW - .36, RW, 1.55, 2.35, 'w_teal', bv=.01); k.box(-1.42 + .475 * i, -1.40 + .475 * i, RW - .385, RW - .36, 1.6, 1.8, 'Brass')
    k.pf(-1.78, 1.1, 1.50, 1.54, RW - .30, 'LightWarm'); R.lamp(-.3, RW - .4, 1.4, 10); k.box(1.14, 1.78, RW - .68, RW, 0, 2.05, 'Steel', bv=.02); k.box(1.2, 1.23, RW - .72, RW - .68, 1.0, 1.9, 'Chrome'); k.box(-.4, .2, RW - .66, RW - .1, .915, .93, 'w_char'); k.box(-.4, .2, RW - .64, RW - .62, .25, .8, 'PaintBlack')
    k.box(-.9, .9, 1.55, 2.1, 0, .90, 'WoodDark', bv=.01); k.box(-1.0, 1.0, 1.45, 2.15, .90, .95, 'w_white', bv=.01)
    for x in (-.6, 0, .6): stool(k, x, 1.15, .70, 'b_rust', 'Steel', z=0); pendant(k, x, 1.8, RW, 1.5, 'Brass', .16); R.lamp(x, 1.8, RW - 1.75, 9)
    k.lathe([(.06, 0), (.16, .07), (.15, .08), (0, .03)], 12, 'Wood', .4, 1.8, .95); [k.ball(.36 + .06 * i, 1.8, 1.05, .04, 'PaintRed', 6, 4) for i in range(3)]; k.tube([(-1.1, RW - .25, .92), (-1.1, RW - .25, 1.25), (-1.1, RW - .42, 1.28), (-1.1, RW - .46, 1.18)], .015, 6, 'Chrome'); curtains(R, 'Sheer', 0, .25, .25)
def room_10(R):
    rbox(R, 'w_plum', 'Wood', back='w_cream', down=0); bed(R, .35, RW - .02, 0, 1.6, 2.0, duvet='b_rust', throw='b_white', head='Wood', hh=1.1); night_stand(R, -.85, RW, 0, 'Wood'); R.k.box(-1.78, -1.2, .9, 2.4, 0, 2.2, 'w_white', bv=.01)
    for y in (1.63,): R.k.box(-1.2, -1.195, y - .005, y + .005, .1, 2.1, 'w_char')
    for y in (1.55, 1.72): R.k.box(-1.2, -1.17, y - .01, y + .01, .95, 1.2, 'Chrome')
    R.k.box(1.35, 1.78, 1.3, 2.5, 0, .85, 'Wood', bv=.01); art(R, 1.2, 1.95, 1.2, 2.2, 'r', ('b_white', 'b_rust')); art(R, -.2, .9, 1.5, 2.3, 'b', ('b_blue', 'b_gold')); rug(R, -.9, 1.0, .7, 1.5, 'b_white', 'b_grey'); lampT(R, 1.55, 1.6, .85, 9); curtains(R, 'CurtainD', .25, 1.1, .3)
def room_11(R):
    rbox(R, 'w_grey', 'Wood', back='w_gold', down=0); k = R.k; table_sq(k, 0, 2.2, 1.5, .85, .75, 'WoodDark', 'WoodDark', z=0)
    for (x, y, a) in ((-.4, 1.6, 180), (.4, 1.6, 180), (-.4, 2.85, 0), (.4, 2.85, 0), (-1.0, 2.2, 90), (1.0, 2.2, -90)): chair(k, x, y, rad(a), 'b_grey', 'WoodDark', z=0)
    pendant(k, 0, 2.2, RW, 1.45, 'w_char', .28); R.lamp(0, 2.2, RW - 1.75, 26); k.lathe([(.06, 0), (.09, .1), (.05, .22)], 10, 'b_blue', 0, 2.2, .75); leaves(k, R.r, 0, 2.2, .95, .03, .1, 14, .26, .07); bookcase(R, -1.6, -.55, 2.1); k.box(.4, 1.6, RW - .45, RW, 0, .85, 'WoodDark', bv=.01); lampT(R, .65, RW - .22, .85, 10); art(R, .75, 1.55, 1.25, 2.2, 'b', ('b_green', 'b_white')); wall_tv(R, 1.4, 1.1, 1.7, 1.1, 'r', 'Screen', 12); art(R, 1.6, 2.4, 1.4, 2.3, 'l', ('b_rust', 'b_gold')); curtains(R, 'Curtain', .24, .35, .75)
# row 3: suites and corridors -----------------------------------------
def room_12(R):
    rbox(R, 'w_gold', 'f_gold', back='w_cream', down=0); k = R.k
    for x in (-1.5, 1.5): column(k, x, 3.3, .14, 0, RW - .1, 'w_white', n=16)
    sofa(k, 0, 3.0, 2.0, 0, 'b_white', z=0, cush=3, pil='b_gold'); sofa(k, -1.25, 1.75, 1.0, rad(90), 'b_gold', z=0, cush=1); sofa(k, 1.25, 1.75, 1.0, rad(-90), 'b_gold', z=0, cush=1); rug(R, -1.0, 1.0, 1.0, 2.7, 'b_blue', 'b_gold'); table(k, 0, 1.75, .42, .44, 'w_char', 'Brass', z=0, n=18); chandelier(k, 0, 1.9, RW, .6, tiers=2, n=10, drop=.45); R.lamp(0, 1.9, RW - .8, 34, rad_=.35); art(R, -.95, .95, 1.45, 2.65, 'b', ('b_rust', 'b_blue'), 'Brass'); lampT(R, -1.5, 2.7, .55, 10) ; night_stand(R, -1.5, 2.95, 0, 'Brass', False); curtains(R, 'CurtainD', .30, .55, .55)
def room_13(R):
    rbox(R, 'w_teal', 'f_gold', back='w_plum', down=2); k = R.k; bed(R, 0, RW - .04, 0, 2.0, 2.1, duvet='b_white', throw='b_gold', head='b_gold', hh=1.7, pil='b_white')
    for x in (-1.08, 1.08):
        for y in (RW - .1, RW - 2.1): k.cyl((x, y, 0), (x, y, 2.6), .035, 8, 'Brass', caps=False)
        k.cyl((x, RW - .1, 2.6), (x, RW - 2.1, 2.6), .03, 6, 'Brass'); drape(k, x - .12, x + .12, RW - .2, 'b_gold', .1, 2.55, 3)
    k.cyl((-1.08, RW - 2.1, 2.6), (1.08, RW - 2.1, 2.6), .03, 6, 'Brass')
    for x in (-1.5, 1.5): night_stand(R, x, RW, 0, 'WoodDark')
    sofa(k, 0, 1.05, 1.4, rad(180), 'b_rust', z=0, cush=2); wall_tv(R, 1.4, 1.2, 1.9, 1.2, 'r', 'Screen', 10); art(R, 1.5, 2.4, 1.5, 2.5, 'l', ('b_gold', 'b_rust'), 'Brass'); curtains(R, 'Curtain', .3, .8, .5)
def corridor_doors(R, ys, mat='WoodDark'):
    k = R.k; h = RW / 2
    for sx in (1, -1):
        with k.at(sx=sx):
            for y in ys:
                with k.at(-h, y, 0, rz=rad(90)):
                    k.frame(-.52, .52, 0, 2.25, -.05, 0, .09, 'w_white', c=.01); k.pf(-.43, .43, 0, 2.16, -.02, mat); k.rsweep(-.32, .32, .25, 1.0, [(0, -.02), (.02, -.035), (.05, -.035), (.06, -.02)], mat); k.rsweep(-.32, .32, 1.15, 2.0, [(0, -.02), (.02, -.035), (.05, -.035), (.06, -.02)], mat); k.box(.30, .36, -.07, -.02, .98, 1.16, 'Brass', bv=.01); k.pf(.62, .76, 1.45, 1.6, -.02, 'Brass')
def sconce_w(R, y, z=1.9, e=8):
    for s_ in (1, -1):
        x = s_ * (RW / 2 - .08); R.k.lathe([(.05, -.14), (.085, .14)], 12, 'Shade', x, y, z); R.k.box(x - .04, x + .08 if s_ > 0 else x + .04, y - .03, y + .03, z - .18, z - .14, 'Brass'); R.lamp(x - s_ * .12, y, z + .05, e)
def room_14(R):
    rbox(R, 'w_cream', 'f_red', back='w_gold', down=0); corridor_doors(R, (1.0, 2.75)); sconce_w(R, 1.88); k = R.k; k.box(-1.2, 1.2, 0, RW, .002, .01, 'f_gold', skip='db'); k.pu(-1.05, 1.05, 0, RW, .012, 'f_red')
    for i in range(6):
        y = .3 + .6 * i
        with k.at(0, y, .0135, rz=rad(45)): k.pu(-.22, .22, -.22, .22, 0, 'f_gold'); k.pu(-.13, .13, -.13, .13, .001, 'f_navy')
    table_sq(k, 0, 3.3, 1.2, .4, .8, 'WoodDark', 'Brass', z=0); lampT(R, -.4, 3.3, .8, 10); k.lathe([(.06, 0), (.11, .12), (.05, .28), (.07, .32)], 12, 'b_blue', .3, 3.3, .8); leaves(k, R.r, .3, 3.3, 1.1, .04, .12, 18, .32, .08); R.k.frame(-.6, .6, 1.4, 2.6, RW - .05, RW, .07, 'Brass'); R.k.pf(-.54, .54, 1.46, 2.54, RW - .02, 'Mirror')
    for y in (1.0, 2.6): k.box(-.45, .45, y - .45, y + .45, RW - .08, RW, 'w_white', bv=.02, skip='t'); k.pd(-.36, .36, y - .36, y + .36, RW - .082, 'LightWarm'); R.lamp(0, y, RW - .3, 14, rad_=.3)
def room_15(R):
    rbox(R, 'w_grey', 'Tile', back='WoodDark', down=3); k = R.k
    for x in (-.95, .95):
        k.frame(x - .62, x + .62, 0, 2.45, RW - .08, RW, .12, 'Brass', c=.012); k.pf(x - .5, x - .006, 0, 2.33, RW - .02, 'Steel'); k.pf(x + .006, x + .5, 0, 2.33, RW - .02, 'Steel'); k.pf(x - .18, x + .18, 2.52, 2.62, RW - .02, 'LightWarm')
    k.box(-.10, .10, RW - .04, RW, 1.0, 1.35, 'Brass', bv=.008); k.discf(0, RW - .045, 1.24, .03, 'LightWarm', 10); k.discf(0, RW - .045, 1.11, .03, 'LightWarm', 10)
    table(k, 0, 1.9, .45, .75, 'w_char', 'Brass', z=0, n=20); k.lathe([(.08, 0), (.14, .14), (.06, .32), (.09, .38)], 14, 'b_gold', 0, 1.9, .75); leaves(k, R.r, 0, 1.9, 1.1, .05, .15, 26, .42, .1); rug(R, -1.1, 1.1, 1.0, 2.8, 'f_navy', 'f_gold'); sconce_w(R, 1.5, 1.95, 8); art(R, 2.0, 3.1, 1.3, 2.4, 'l', ('b_gold', 'w_teal'), 'Brass'); art(R, .6, 1.6, 1.3, 2.4, 'r', ('b_rust', 'b_gold'), 'Brass'); plant(k, R.r, -1.45, 3.25, 1.5, 'w_char', z=0); plant(k, R.r, 1.45, 3.25, 1.5, 'w_char', z=0)
    k.box(-.9, .9, 1.2, 2.6, RW - .10, RW, 'w_white', bv=.02, skip='t'); k.pd(-.75, .75, 1.35, 2.45, RW - .102, 'LightWarm'); R.lamp(0, 1.9, RW - .35, 22, rad_=.4)

def atlas_scene(i):
    setup_scene()
    for n, (c, rg) in ROOM_MATS.items(): plain_mat(n, c, rg, 1.0 if n == 'Mirror' else 0)
    for n in ('Shade', 'ScreenOff', 'PanelOff'): plain_mat(n, GLOW[n][0], .7)
    preview_materials(cull=False)
    R = Room(random.Random(500 + i)); globals()['room_%d' % i](R)
    ob = make_object('room', R.k); d = make_object('cur_day', R.day) if R.day.F else None; n = make_object('cur_night', R.night) if R.night.F else None
    return R, ob, d, n

def set_glow(night):
    for n, (c, dv, nv) in GLOW.items():
        m = bpy.data.materials.get(n)
        if not m: continue
        b = m.node_tree.nodes.get('Principled BSDF'); b.inputs['Emission Color'].default_value = (*c, 1); b.inputs['Emission Strength'].default_value = nv if night else dv
        b.inputs['Base Color'].default_value = (*c, 1) if night or n not in ('Screen', 'LightWarm') else ((.012, .013, .016, 1) if n == 'Screen' else (.72, .69, .63, 1))

def step_atlas(only=None, px=512):
    sel = [int(x) for x in ONLY if x.isdigit()] if ONLY else list(range(16))
    tmp = os.path.join(PREV, '_cells'); os.makedirs(tmp, exist_ok=True)
    for i in sel:
        R, ob, d, n = atlas_scene(i); sc = bpy.context.scene
        render_setup(72, True, size=(px, px), vt='Standard'); sc.cycles.adaptive_threshold = .02; sc.cycles.max_bounces = 10; sc.cycles.diffuse_bounces = 6
        camera((0, -RW, RW / 2), (0, RW, RW / 2), 36); bpy.data.objects['cam'].data.sensor_width = 36
        al = bpy.data.lights.new('win', 'AREA'); al.shape = 'SQUARE'; al.size = RW * .98; ao = bpy.data.objects.new('win', al); sc.collection.objects.link(ao); ao.location = (0, -.03, RW / 2); ao.rotation_euler = (rad(90), 0, 0); ao.visible_camera = False; ao.visible_glossy = False
        pts = []
        for (x, y, z, e, col, rr) in R.L:
            l = bpy.data.lights.new('p', 'POINT'); l.energy = e; l.color = col; l.shadow_soft_size = rr; o = bpy.data.objects.new('p', l); o.location = (x, y, z); o.visible_camera = False; sc.collection.objects.link(o); pts.append(o)
        bg = next(nn for nn in sc.world.node_tree.nodes if nn.type == 'BACKGROUND')
        for night in (False, True):
            set_glow(night); al.energy = 5 if night else 34; al.color = (.35, .45, .8) if night else (.96, .98, 1.0)
            bg.inputs[0].default_value = (.02, .03, .06, 1) if night else (.9, .95, 1, 1); bg.inputs[1].default_value = .3 if night else .42
            for o in pts: o.hide_render = not night
            if d: d.hide_render = night
            if n: n.hide_render = not night
            sc.view_settings.exposure = .25 if night else .18
            render(os.path.join(tmp, 'c%02d_%s.png' % (i, 'n' if night else 'd')))

def step_atlasjoin():
    tmp = os.path.join(PREV, '_cells'); os.makedirs(os.path.join(OUT), exist_ok=True)
    for (sfx, name) in (('d', 'interiors_day'), ('n', 'interiors_night')):
        o = np.zeros((1024, 1024, 4), np.float32); o[..., 3] = 1
        for i in range(16):
            a = read_png(os.path.join(tmp, 'c%02d_%s.png' % (i, sfx))); h = a.shape[0] // 256
            lin = np.where(a[..., :3] <= .04045, a[..., :3] / 12.92, ((a[..., :3] + .055) / 1.055) ** 2.4); lin = lin.reshape(256, h, 256, h, 3).mean(axis=(1, 3))
            s_ = np.where(lin <= .0031308, lin * 12.92, 1.055 * np.maximum(lin, 0) ** (1 / 2.4) - .055); r0 = 3 - i // 4; c0 = i % 4; o[r0 * 256:(r0 + 1) * 256, c0 * 256:(c0 + 1) * 256, :3] = s_
        write_png(os.path.join(OUT, name + '.png'), o); write_png(os.path.join(PREV, name + '.png'), o); log('atlas', name, 'mean', round(float(o[..., :3].mean()), 3))

def step_curtains():
    """curtains.png: 4 x 1 cells of 256 px, straight alpha. 0 closed sheer, 1 parted and tied back, 2 half drawn, 3 open (stacks at the sides)."""
    N = 256; out = np.zeros((N, N * 4, 4), np.float32); ys, xs = np.mgrid[0:N, 0:N]; u = (xs + .5) / N; v = (ys + .5) / N      # v = 0 bottom
    rng = np.random.default_rng(5)
    def cloth(t, folds, seed, dens):
        """t: 0..1 across one panel (already gathered). Returns shade and alpha of the pleats."""
        ph = rng.uniform(0, 6, 4); w = t * folds * PI2 + .6 * np.sin(v * 2.2 + ph[0]) * .35 + .25 * np.sin(v * 5 + t * 9 + ph[1])
        p = .5 + .5 * np.sin(w); p2 = .5 + .5 * np.sin(w * 2.03 + ph[2]); f = .75 * p + .25 * p2
        fine = .012 * rng.standard_normal((N, N)); shade = .56 + .46 * f + fine; al = np.clip(dens * (1.28 - .62 * f), 0, 1); return np.clip(shade, 0, 1), al
    for c in range(4):
        A = np.zeros((N, N), np.float32); Sh = np.ones((N, N), np.float32)
        def put(x0, x1, folds, dens):
            m = (u >= x0) & (u < x1); t = np.clip((u - x0) / np.maximum(x1 - x0, 1e-3), 0, 1); sh, al = cloth(t, folds, c, dens)
            edge = np.clip(np.minimum(np.where(x0 <= 0, 1, u - x0), np.where(x1 >= 1, 1, x1 - u)) / .008, 0, 1); a = np.where(m, al * edge, 0); Sh[:] = np.where(a > A, sh, Sh); A[:] = np.maximum(A, a)
        if c == 0: put(np.full_like(u, 0.0), np.full_like(u, .503), 7, .62); put(np.full_like(u, .497), np.full_like(u, 1.0), 7, .62)
        elif c == 1:
            pinch = np.exp(-((v - .42) / .16) ** 2); xr = np.where(v > .42, .40 - .24 * pinch, .30 - .14 * pinch); put(np.zeros_like(u), xr, 7, .74); put(1 - xr, np.ones_like(u), 7, .74)
            for (a, b) in ((0, 1),):
                tie = (np.abs(v - .42 - .02 * np.sin(u * 8)) < .012) & ((u < .165) | (u > .835)); A[tie] = .95; Sh[tie] = .62
        elif c == 2: put(np.zeros_like(u), .56 + .012 * np.sin(v * 7), 9, .74); put(np.full_like(u, .90), np.ones_like(u), 3, .84)
        else: put(np.zeros_like(u), .145 + .008 * np.sin(v * 6 + 1), 4, .90); put(.858 + .008 * np.sin(v * 5), np.ones_like(u), 4, .90)
        rail = v > .975; A[rail] = 1.0; Sh[rail] = .55
        hem = (v < .035) & (A > 0); A[hem] = np.minimum(1, A[hem] * 1.18)
        col = np.array([.95, .925, .875]); shade3 = (.86 + .14 * v)[..., None] * Sh[..., None] * col
        out[:, c * N:(c + 1) * N, :3] = shade3; out[:, c * N:(c + 1) * N, 3] = A
    write_png(os.path.join(OUT, 'curtains.png'), out, alpha=True)
    ck = (((np.arange(N * 4)[None, :] // 32) + (np.arange(N)[:, None] // 32)) % 2) * .12 + .22; pv = out[..., :3] * out[..., 3:] + ck[..., None] * (1 - out[..., 3:]); write_png(os.path.join(PREV, 'curtains_preview.png'), np.dstack([pv, np.ones((N, N * 4))])); log('curtains.png')

# ------------------------------------------------------------------ C) roof and wall extras
# Roof pieces: origin at the base centre. Wall pieces: origin at the back (wall plane y = 0), base at z = 0 unless noted.
def fan_top(k, x, y, z, R, n=20, blades=5):
    """Vertical-discharge condenser fan: shroud ring, blades, hub, wire guard."""
    k.lathe([(R + .04, 0), (R + .04, .02), (R + .02, .14), (R, .15), (R - .015, .145), (R - .01, .02)], n, 'Steel', x, y, z)
    k.disc(x, y, z + .004, R, 'PaintBlack', n, up=True); k.lathe([(R * .24, .03), (R * .24, .09), (0, .10)], 10, 'AluDark', x, y, z)
    for i in range(blades):
        a = PI2 * i / blades; b = a + .62; p = [(R * .22, a, .05), (R * .92, a, .04), (R * .92, b, .10), (R * .22, b - .1, .09)]
        v = [(x + r_ * math.cos(t), y + r_ * math.sin(t), z + h) for (r_, t, h) in p]; k.add(v, [(0, 1, 2, 3), (3, 2, 1, 0)], 'AluDark')
    for q in (.4, .62, .84): k.torus(x, y, z + .15, R * q, .006, 'Steel', n, 3)
    for i in range(4): a = math.pi * i / 4; k.cyl((x + R * math.cos(a), y + R * math.sin(a), z + .152), (x - R * math.cos(a), y - R * math.sin(a), z + .152), .006, 3, 'Steel', caps=False)

def louvre(k, x0, x1, z0, z1, y, mat='Alu', n=8, d=.03):
    k.frame(x0, x1, z0, z1, y - d, y + .01, .03, mat, c=.005); h = (z1 - z0 - .06) / n
    for i in range(n): z = z0 + .03 + h * i; k.quad((x0 + .03, y - d * .8, z), (x1 - .03, y - d * .8, z), (x1 - .03, y - d * .25, z + h * .58), (x0 + .03, y - d * .25, z + h * .58), mat); k.pf(x0 + .03, x1 - .03, z + h * .4, z + h * 1.02, y - .001, 'PaintBlack')

def ext_ac_large(k, r):      # 4.4 x 2.2 x 1.95 m packaged rooftop unit
    C = 'PaintWhite'
    k.box(-2.1, 2.1, -1.0, 1.0, 0, .30, 'Steel', bv=.012, skip='d'); k.box(-2.2, 2.2, -1.1, 1.1, .30, .40, C, bv=.02, skip='')
    k.box(-2.16, 2.16, -1.06, 1.06, .40, 1.62, C, bv=.025, skip='d'); k.box(-2.2, 2.2, -1.1, 1.1, 1.62, 1.70, C, bv=.018)
    for s in (1, -1):      # both long sides: coil section, filter section with doors, blower section
        with k.at(rz=0 if s > 0 else math.pi):
            louvre(k, -2.08, -.35, .50, 1.55, -1.07, 'Alu', 13)
            for i in range(3):
                a = -.22 + .76 * i; b = a + .70; k.box(a, b, -1.085, -1.06, .50, 1.55, C, bv=.008, skip='b', ed='f')
                for z in (.75, 1.3): k.box(b - .10, b - .05, -1.11, -1.085, z - .06, z + .06, 'AluDark', bv=.006, skip='b')
                for z in (.62, 1.43): k.box(a + .01, a + .04, -1.10, -1.085, z - .05, z + .05, 'Steel', skip='b')
            k.pf(-.12, .14, 1.28, 1.42, -1.087, 'Paper'); k.pf(1.42, 1.56, 1.36, 1.46, -1.087, 'PaintRed')
            for x in (-2.12, -.28, 2.12): k.box(x - .03, x + .03, -1.075, -1.05, .42, 1.62, C, skip='bdt')
    for s in (1, -1):
        with k.at(s * 2.16, 0, 0, rz=rad(90) * s): louvre(k, -.92, .92, .52, 1.52, -.012, 'Alu', 10)
    for x in (-1.55, -.6): fan_top(k, x, 0, 1.70, .43)
    # economiser hood, exhaust, curb flashing, conduit, gas pipe, lifting lugs, condensate trap
    k.prism([(-.55, 1.70), (.55, 1.70), (.55, 1.92), (-.2, 1.92), (-.55, 1.78)], 'x', .75, 1.95, C); k.box(.72, 1.98, -.58, -.54, 1.70, 1.78, C, skip='d'); louvre(k, .80, 1.90, 1.71, 1.77, -.552, 'Alu', 2, .01)
    k.tube([(2.18, -.6, .55), (2.45, -.6, .55), (2.5, -.6, .50), (2.5, -.6, .0)], .035, 7, 'Steel'); k.tube([(2.18, .35, .62), (2.36, .35, .62), (2.42, .35, .56), (2.42, .35, .10), (2.42, .75, .06), (2.42, 1.35, .06)], .028, 6, 'Steel'); k.box(2.16, 2.24, -.35, .05, .85, 1.35, 'Steel', bv=.012, skip='l'); k.box(2.24, 2.27, -.17, -.13, 1.0, 1.16, 'PaintRed', skip='l')
    for x in (-2.0, 2.0):
        for y in (-1.11, 1.11): k.box(x - .06, x + .06, y - .02, y + .02, .31, .39, 'AluDark', skip='')

def ext_ac_small(k, r):      # 0.95 m condenser on sleepers
    for y in (-.32, .32): k.box(-.55, .55, y - .05, y + .05, 0, .09, 'Concrete', bv=.01, skip='d')
    k.box(-.46, .46, -.46, .46, .09, .15, 'AluDark', bv=.012, skip=''); k.box(-.43, .43, -.43, .43, .15, .90, 'AluDark', skip='td')
    for q in range(4):
        with k.at(rz=rad(90) * q):
            for i in range(12): z = .19 + .055 * i; k.prism([(-.43, z + .045), (-.462, z + .012), (-.462, z), (-.43, z + .004)], 'x', -.42, .42, 'Alu', caps=False, closed=False)
            k.box(-.47, -.41, -.47, -.41, .15, .92, 'Alu', bv=.012, skip='td')
    k.box(-.48, .48, -.48, .48, .90, .96, 'Alu', bv=.02, skip=''); fan_top(k, 0, 0, .955, .36, 18, 4)
    k.box(.10, .40, -.485, -.462, .25, .60, 'Alu', bv=.008, skip='b'); k.tube([(.25, -.48, .30), (.25, -.62, .28), (.25, -.66, .22), (.25, -.66, .04), (.55, -.66, .03), (1.0, -.66, .03)], .022, 6, 'PaintBlack'); k.tube([(.33, -.48, .34), (.33, -.60, .33), (.33, -.64, .28), (.33, -.64, .0)], .014, 6, 'Steel'); k.pf(.14, .28, .48, .57, -.487, 'Paper')

def ext_vent_stack(k, r):
    k.lathe([(.26, 0), (.25, .02), (.16, .10), (.13, .16)], 14, 'Steel'); k.cyl((0, 0, .10), (0, 0, 1.35), .115, 14, 'Steel', caps=False)
    for z in (.55, 1.0): k.lathe([(.117, z - .03), (.124, z - .025), (.124, z + .025), (.117, z + .03)], 14, 'Steel')
    k.lathe([(.16, 1.22), (.19, 1.24), (.19, 1.42), (.18, 1.43), (.16, 1.42)], 14, 'Steel'); k.lathe([(0, 1.515), (.22, 1.50), (.23, 1.51), (.06, 1.64), (0, 1.66)], 14, 'Steel')
    for i in range(3): a = PI2 * i / 3; k.box(.17 * math.cos(a) - .012, .17 * math.cos(a) + .012, .17 * math.sin(a) - .012, .17 * math.sin(a) + .012, 1.40, 1.53, 'Steel', skip='td')
    # gooseneck and plumbing vent beside it
    k.lathe([(.15, 0), (.14, .015), (.085, .06), (.07, .10)], 12, 'Steel', .62, 0, 0); k.tube([(.62, 0, .05), (.62, 0, .62), (.62, -.04, .72), (.62, -.12, .78), (.62, -.21, .75), (.62, -.25, .64), (.62, -.25, .56)], .065, 10, 'Steel')
    k.lathe([(.10, 0), (.09, .012), (.045, .06)], 10, 'Rubber', -.5, .15, 0); k.cyl((-.5, .15, 0), (-.5, .15, .5), .038, 10, 'Plastic', caps='b')

def ext_water_tank(k, r):    # steel tank on a frame, 3 m diameter, 5.2 m tall
    R, z0, z1 = 1.45, 1.75, 4.35; n = 24
    for (x, y) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        k.box(x * 1.05 - .08, x * 1.05 + .08, y * 1.05 - .08, y * 1.05 + .08, .04, z0 - .18, 'Steel', bv=.012, skip='td'); k.box(x * 1.05 - .2, x * 1.05 + .2, y * 1.05 - .2, y * 1.05 + .2, 0, .05, 'Steel', bv=.008, skip='d')
        for b in (-.13, .13): k.cyl((x * 1.05 + b, y * 1.05 + b, .05), (x * 1.05 + b, y * 1.05 + b, .09), .02, 6, 'AluDark', caps='b')
    for q in range(4):
        with k.at(rz=rad(90) * q):
            k.box(-1.13, 1.13, -1.12, -.98, z0 - .18, z0, 'Steel', bv=.01, skip=''); k.cyl((-1.0, -1.05, .15), (1.0, -1.05, z0 - .25), .022, 5, 'Steel', caps=False); k.cyl((1.0, -1.05, .15), (-1.0, -1.05, z0 - .25), .022, 5, 'Steel', caps=False)
    for i in range(5): k.box(-1.0 + .5 * i - .05, -1.0 + .5 * i + .05, -1.0, 1.0, z0 - .12, z0, 'Steel', skip='t')
    k.lathe([(0, z0), (R - .03, z0), (R, z0 + .03), (R, z1 - .02), (R + .06, z1), (R + .07, z1 + .03), (R + .05, z1 + .05), (.18, z1 + .50), (.16, z1 + .52), (0, z1 + .53)], n, 'Steel')
    for z in (z0 + .18, z0 + .72, z0 + 1.28, z0 + 1.84, z0 + 2.38): k.lathe([(R, z - .035), (R + .022, z - .025), (R + .022, z + .025), (R, z + .035)], n, 'Alu')
    for i in range(n // 2): a = PI2 * (i + .5) / (n // 2); k.cyl((R * math.cos(a), R * math.sin(a), z0 + .05), (R * math.cos(a), R * math.sin(a), z1 - .05), .012, 3, 'Alu', caps=False)
    k.lathe([(.26, 0), (.26, .06), (.22, .09), (0, .10)], 12, 'Steel', .55, .2, z1 + .28)
    # caged ladder, outlet pipe, overflow, level board
    for x in (-.20, .20): k.cyl((x, -R - .16, .1), (x, -R - .16, z1 + .30), .02, 6, 'Steel')
    for i in range(14): z = .35 + .30 * i; k.cyl((-.20, -R - .16, z), (.20, -R - .16, z), .012, 5, 'Steel', caps=False)
    for z in (z0 + .4, z0 + 1.5, z1 - .15): [k.box(x - .015, x + .015, -R - .16, -R + .02, z - .015, z + .015, 'Steel', skip='') for x in (-.20, .20)]
    for j in range(4):
        z = 2.35 + .65 * j; k.tube([(.20 * math.cos(t) * 1.8, -R - .16 - .42 * math.sin(t), z) for t in [math.pi * i / 7 for i in range(8)]], .012, 4, 'Steel', caps=False)
    for t in (.6, 1.57, 2.54): k.cyl((.36 * math.cos(t), -R - .16 - .42 * math.sin(t), 2.35), (.36 * math.cos(t), -R - .16 - .42 * math.sin(t), 4.3), .010, 4, 'Steel', caps=False)
    k.tube([(.4, .4, z0 + .02), (.4, .4, 1.1), (.4, .55, .95), (.4, 1.5, .95), (.4, 1.6, .85), (.4, 1.6, 0)], .07, 9, 'Steel'); k.lathe([(.12, 0), (.12, .03)], 10, 'PaintRed', .4, .4, 1.28); k.tube([(1.0, 1.05, z1 - .3), (1.12, 1.2, z1 - .34), (1.12, 1.2, .3)], .04, 7, 'Steel')

def ext_sat_dish(k, r):      # 1.2 m dish on a ballasted mast
    for (x, y) in ((-.45, -.45), (.45, -.45), (-.45, .45), (.45, .45)): k.box(x - .20, x + .20, y - .10, y + .10, .05, .15, 'Concrete', bv=.015)
    for y in (-.45, .45): k.box(-.7, .7, y - .03, y + .03, 0, .05, 'Steel', skip='d')
    for x in (-.45, .45): k.box(x - .03, x + .03, -.7, .7, .0, .05, 'Steel', skip='d')
    k.box(-.5, .5, -.03, .03, .0, .05, 'Steel', skip='d'); k.cyl((0, 0, .02), (0, 0, 1.15), .045, 10, 'Steel')
    for a in (rad(45), rad(135), rad(225), rad(315)): k.cyl((.55 * math.cos(a), .55 * math.sin(a), .04), (.03 * math.cos(a), .03 * math.sin(a), .8), .016, 5, 'Steel', caps=False)
    with k.at(0, -.10, 1.15, rx=rad(90 - 32)):      # local +Z is the beam direction, tilted up towards -Y
        R, f = .62, .46; pr = [(R * t, (R * t) ** 2 / (4 * f)) for t in (0, .25, .5, .72, .9, 1.0)]
        k.lathe([(p[0], p[1] - .02) for p in pr] + [(R + .012, pr[-1][1] - .012), (R + .012, pr[-1][1] + .006)], 22, 'PaintWhite'); k.lathe([(R + .012, pr[-1][1] + .006), (R, pr[-1][1])] + [p for p in pr[::-1][1:]], 22, 'PaintWhite')
        for a in (rad(90), rad(210), rad(330)): k.cyl((R * .96 * math.cos(a), R * .96 * math.sin(a), pr[-1][1] - .02), (.03 * math.cos(a), .03 * math.sin(a), f - .03), .010, 5, 'Alu', caps=False)
        k.lathe([(.045, f - .10), (.05, f - .06), (.03, f - .02), (.035, f + .08), (0, f + .085)], 9, 'Plastic'); k.box(-.14, .14, -.12, .12, -.10, -.02, 'Steel', bv=.012); k.box(-.05, .05, -.05, .05, -.22, -.10, 'AluDark', bv=.01)
    k.box(-.09, .09, -.10, .06, 1.02, 1.22, 'Steel', bv=.012); k.tube([(.03, -.06, 1.1), (.07, .04, .9), (.05, .05, .5), (.10, .10, .06), (.6, .2, .02)], .009, 4, 'PaintBlack')

def ext_roof_hut(k, r):      # 3.2 x 2.8 x 2.9 m stair head, door faces -Y
    W, D, H = 1.6, 1.4, 2.75
    k.box(-W, W, -D, D, .0, H - .02, 'Stucco', skip='tdf')
    for (a, b, c, d) in ((-W, -.62, 0, H - .02), (.50, W, 0, H - .02), (-.62, .50, 2.22, H - .02)): k.pf(a, b, c, d, -D, 'Stucco')
    k.box(-W - .02, W + .02, -D - .02, D + .02, 0, .25, 'Concrete', bv=.015, skip='df'); k.box(-W - .02, -.62, -D - .02, -D + .02, 0, .25, 'Concrete', bv=.012, skip='db'); k.box(.50, W + .02, -D - .02, -D + .02, 0, .25, 'Concrete', bv=.012, skip='db')
    k.box(-W - .08, W + .08, -D - .08, D + .08, H - .02, H + .10, 'Alu', bv=.02, skip=''); k.box(-W + .05, W - .05, -D + .05, D - .05, H + .10, H + .13, 'Concrete', skip='d')
    # recessed steel door, frame, threshold, hood, louvre, lamp
    k.rsweep(-.62, .50, .06, 2.22, [(0, -D), (0, -D + .12)], 'Stucco'); k.frame(-.62, .50, .06, 2.22, -D + .02, -D + .12, .06, 'AluDark', c=.006); k.box(-.55, .43, -D + .05, -D + .10, .08, 2.15, 'Steel', bv=.006, skip='b', ed='f')
    for z in (.35, 1.15, 1.95): hinge(k, -.555, -D + .045, z)
    k.box(.26, .40, -D + .035, -D + .05, .98, 1.2, 'Chrome', bv=.006, skip='b'); k.cyl((.33, -D + .04, 1.10), (.33, -D - .02, 1.10), .012, 6, 'Chrome', caps=False); k.box(.20, .345, -D - .03, -D - .012, 1.09, 1.112, 'Chrome', bv=.005); louvre(k, -.35, .20, .25, .65, -D + .05, 'Steel', 6, .015); k.pf(-.28, .16, 1.55, 1.75, -D + .048, 'PaintRed'); k.box(-.9, .8, -D - .30, -D + .12, 0, .06, 'Concrete', bv=.012, skip='d')
    k.prism([(-D, 2.50), (-D - .62, 2.40), (-D - .62, 2.36), (-D, 2.42)], 'x', -.85, .73, 'Steel')
    for x in (-.78, .66): k.prism([(-D, 2.40), (-D - .5, 2.37), (-D, 2.08)], 'x', x - .012, x + .012, 'Steel')
    with k.at(.95, -D, 2.0): wallpack(k)
    with k.at(W, 0, 0, rz=rad(90)): louvre(k, -.6, .4, 1.5, 2.1, -.005, 'Alu', 8)
    k.tube([(W + .05, .9, .0), (W + .05, .9, 2.5), (W + .0, .9, 2.55)], .024, 6, 'Steel'); k.box(W, W + .12, .72, 1.02, 1.2, 1.6, 'Steel', bv=.012, skip='l')
    for i in range(7): k.cyl((-W - .16, -.22, .35 + .34 * i), (-W - .16, .22, .35 + .34 * i), .012, 5, 'Steel', caps=False)
    for y in (-.22, .22): k.cyl((-W - .16, y, .05), (-W - .16, y, 3.55), .02, 6, 'Steel'); [k.box(-W - .16, -W, y - .012, y + .012, z - .012, z + .012, 'Steel', skip='lr') for z in (.4, 1.5, 2.6)]

def ext_parapet_4m(k, r):    # metal coping: x 0..4, sits on a parapet 0.30 m thick behind the wall plane
    pr = [(.33, -.06), (.345, -.055), (.345, .025), (.335, .035), (-.06, .075), (-.075, .068), (-.075, -.075), (-.066, -.085), (-.05, -.085), (-.05, -.07), (0, -.06)]
    pr = [(y, z + .09) for (y, z) in pr]; k.prism(pr, 'x', 0, 4, 'Alu', caps=True)
    for x in (.06, 2.0, 3.94): k.prism([(y + (-.004 if y < .1 else .004), z + (.004 if z > .1 else -.004)) for (y, z) in pr], 'x', max(0, x - .06), min(4, x + .06), 'Alu', caps=True)
    for i in range(8): k.box(.25 + .5 * i - .008, .25 + .5 * i + .008, -.082, -.074, .045, .061, 'Steel', skip='b')

def ext_cornice_4m(k, r):    # x 0..4, y -0.55..0, z 0..0.75
    S = 'StoneLight'
    pr = [(0, .75), (-.53, .75), (-.55, .735), (-.55, .68), (-.53, .655), (-.50, .64), (-.46, .60), (-.44, .57), (-.43, .56), (-.43, .47), (-.42, .455), (-.20, .455), (-.18, .44), (-.18, .33), (-.16, .31), (-.13, .30), (-.10, .27), (-.09, .24), (-.09, .07), (-.07, .05), (-.05, .04), (-.05, .0), (0, 0)]
    k.prism(pr, 'x', 0, 4, S, caps=True)
    for i in range(16): x = .125 + .25 * i; k.box(x - .065, x + .065, -.245, -.17, .335, .445, S, bv=.008, skip='bt', ed='f')
    for i in range(8): x = .25 + .5 * i; k.prism([(-.18, .455), (-.41, .455), (-.415, .44), (-.41, .38), (-.36, .35), (-.28, .36), (-.22, .345), (-.18, .33)], 'x', x - .075, x + .075, S)

def ext_downpipe(k, r):      # x = 0 centre, 3.6 m, stacks
    k.cyl((0, -.09, 0), (0, -.09, 3.6), .055, 12, 'Alu', caps=False)
    for z in (.06, 1.80): k.lathe([(.055, z - .05), (.066, z - .045), (.066, z + .05), (.06, z + .06), (.055, z + .06)], 12, 'Alu', 0, -.09, 0)
    for z in (.75, 2.75):
        k.lathe([(.056, z - .018), (.062, z - .016), (.062, z + .016), (.056, z + .018)], 12, 'Steel', 0, -.09, 0); k.box(-.016, .016, -.04, 0, z - .016, z + .016, 'Steel', skip='fb'); k.box(-.05, .05, -.008, 0, z - .03, z + .03, 'Steel', bv=.004, skip='b')
        for s in (1, -1): k.box(s * .062, s * .095, -.10, -.08, z - .014, z + .014, 'Steel', skip=''); 

def wallpack(k):             # centred on x = 0, z = 0 at the wall
    k.prism([(0, -.13), (-.09, -.13), (-.20, -.06), (-.20, .0), (-.17, .10), (-.05, .14), (0, .14)], 'x', -.18, .18, 'AluDark'); k.box(-.20, .20, -.02, 0, -.15, .16, 'AluDark', bv=.01, skip='b')
    k.quad((.15, -.092, -.134), (.15, -.202, -.066), (-.15, -.202, -.066), (-.15, -.092, -.134), 'LightPanel'); k.quad((-.15, -.2045, -.055), (.15, -.2045, -.055), (.15, -.2045, -.008), (-.15, -.2045, -.008), 'GlassFrost')
    for x in (-.183, .183): [k.box(min(x, x * .95), max(x, x * .95), -.15, -.04, -.05 + .05 * j, -.03 + .05 * j, 'AluDark', skip='') for j in range(3)]
    k.cyl((0, -.04, .14), (0, -.04, .30), .014, 6, 'Steel'); k.cyl((.10, -.10, .115), (.10, -.10, .16), .018, 6, 'Plastic', caps='b')
def ext_wallpack(k, r):
    with k.at(z=.15): wallpack(k)

def ext_fire_escape(k, r):   # x -1.9..1.9, y -1.15..0, one storey of 3.6 m: platform, railings, stair up to the next platform
    P = 'PaintBlack'; x0, x1, y0 = -1.9, 1.9, -1.12
    for y in (y0 + .03, -.06): k.box(x0, x1, y - .03, y + .03, 0, .12, P, skip='')
    for x in (x0 + .03, 0, x1 - .03): k.box(x - .03, x + .03, y0 + .06, -.09, .02, .10, P, skip='fb')
    n = 21      # grating: bars along X with an opening for the stair from below
    for i in range(n):
        y = y0 + .08 + (abs(y0) - .18) * i / (n - 1); a = x0 + .06
        if y > -.52 - .0: k.box(a, x1 - .06, y - .006, y + .006, .085, .118, P, skip='lrd')
        else: k.box(a if y > -.5 else -.75, x1 - .06, y - .006, y + .006, .085, .118, P, skip='lrd')
    for x in (-.75, .25, 1.1): k.box(x - .01, x + .01, y0 + .06, -.09, .075, .105, P, skip='fbd')
    # wall brackets
    for x in (x0 + .12, x1 - .12):
        k.prism([(0, .0), (y0 + .05, .0), (y0 + .05, -.0 + .02), (0, .02)], 'x', x - .02, x + .02, P, caps=False); k.cyl((x, y0 + .10, .02), (x, -.02, .0 + .02), .02, 4, P, caps=False); k.box(x - .07, x + .07, -.02, 0, .0, .34, P, bv=.006, skip='b')
    # railing
    for z in (.62, 1.10): k.cyl((x0 + .03, y0 + .03, z), (x1 - .03, y0 + .03, z), .018, 6, P, caps=False); [k.cyl((x, y0 + .03, z), (x, -.02, z), .018, 6, P, caps=False) for x in (x0 + .03, x1 - .03)]
    for i in range(6): x = x0 + .03 + (x1 - x0 - .06) * i / 5; k.box(x - .016, x + .016, y0 + .014, y0 + .046, .10, 1.10, P, skip='td')
    for i in range(30): x = x0 + .09 + (x1 - x0 - .18) * i / 29; k.box(x - .006, x + .006, y0 + .024, y0 + .036, .12, 1.10, P, skip='td')
    for x in (x0 + .03, x1 - .03):
        for i in range(8): y = y0 + .14 + .12 * i; k.box(x - .006, x + .006, y - .006, y + .006, .12, 1.10, P, skip='td')
    # stair: from the right end of this platform up to the left opening of the next one
    xa, za, xb, zb, ya, yb = 1.45, .12, -.85, 3.6, -1.02, -.56; m = 14
    dx, dz = xb - xa, zb - za; L = math.hypot(dx, dz)
    for y in (ya, yb):
        pr = [(xa + .06, za), (xa - .10, za), (xb - .10, zb), (xb + .06, zb)]; k.prism(pr, 'y', y - .012, y + .012, P)
        k.cyl((xa, y, za + .92), (xb + .61, y, zb - .0), .016, 6, P)
        for i in range(5): t = .02 + .17 * i; k.cyl((xa + dx * t, y, za + dz * t), (xa + dx * t, y, za + dz * t + .90 - .0), .011, 5, P, caps=False) if za + dz * t + .9 < 3.6 else None
    for i in range(m): t = (i + .5) / m; x, z = xa + dx * t, za + dz * t; k.box(x - .12, x + .10, ya, yb, z - .012, z + .012, P, skip='fb'); k.box(x - .12, x - .105, ya, yb, z - .05, z - .012, P, skip='fbt')

def ext_dumpster(k, r):      # 2.0 x 1.35 x 1.45 m, back to the wall
    G = 'PaintGreen'; W = .98
    pr = [(-.04, .16), (-1.12, .16), (-1.30, .62), (-1.30, 1.08), (-.04, 1.38)]; k.prism(pr, 'x', -W, W, G)
    for s in (1, -1):
        with k.at(sx=s):
            for y in (-.32, -.62, -.92): k.box(W, W + .04, y - .035, y + .035, .22, 1.10, G, bv=.01, skip='l')
            k.box(W, W + .12, -1.02, -.16, .60, .78, G, bv=.012, skip='lf'); k.pf(W + .02, W + .10, .62, .76, -1.015, 'PaintBlack'); k.hbar(W, W + .04, .18, .06, -1.16, -.05, G)
    k.prism([(-1.31, 1.02), (-1.36, 1.03), (-1.36, 1.10), (-1.30, 1.115), (-.02, 1.42), (-.02, 1.36), (-1.28, 1.06)], 'x', -W - .05, W + .05, G)
    for x in (-.62, 0, .62): k.box(x - .035, x + .035, -1.335, -1.295, .62, 1.04, G, bv=.01, skip='b')
    for (a, b) in ((-W - .02, -.015), (.015, W + .02)):      # plastic lids with ribs
        k.prism([(0, 1.43), (-1.37, 1.10), (-1.385, 1.06), (-1.41, 1.06), (-1.40, 1.125), (0, 1.46)], 'x', a, b, 'PaintBlack')
        for q in (.25, .5, .75): x = a + (b - a) * q; k.prism([(-.10, 1.43), (-1.25, 1.15), (-1.25, 1.185), (-.10, 1.462)], 'x', x - .03, x + .03, 'PaintBlack')
    k.cyl((-W, -.02, 1.43), (W, -.02, 1.43), .02, 6, 'Steel')
    for x in (-.82, .82):
        for y in (-.22, -.98): k.box(x - .07, x + .07, y - .07, y + .07, .10, .16, 'Steel', skip='t'); k.cyl((x - .03, y, .075), (x + .03, y, .075), .075, 10, 'Rubber')
    k.pf(-.25, .25, .70, .95, -1.303, 'Paper'); k.pf(-.22, .22, .73, .92, -1.305, 'PaintRed')

def ext_elec_cabinet(k, r):  # 1.3 x 0.5 x 1.6 m
    G = 'PaintGreen'
    k.box(-.72, .72, -.60, 0, 0, .14, 'Concrete', bv=.02, skip='db'); k.box(-.65, .65, -.52, -.02, .14, 1.52, G, bv=.012, skip='d'); k.prism([(0, 1.52), (-.58, 1.52), (-.58, 1.545), (-.02, 1.60), (0, 1.60)], 'x', -.70, .70, G)
    for (a, b, hs) in ((-.62, -.01, 1), (.01, .62, -1)):
        k.box(a, b, -.545, -.52, .19, 1.47, G, bv=.008, skip='b', ed='f'); m = (a + b) / 2
        for j in range(5): k.prism([(-.545, .34 + .045 * j), (-.56, .33 + .045 * j), (-.56, .325 + .045 * j), (-.545, .315 + .045 * j)], 'x', m - .18, m + .18, G)
        for j in range(5): k.prism([(-.545, 1.20 + .045 * j), (-.56, 1.19 + .045 * j), (-.56, 1.185 + .045 * j), (-.545, 1.175 + .045 * j)], 'x', m - .18, m + .18, G)
        ox = a if hs > 0 else b
        for z in (.35, .83, 1.31): k.cyl((ox, -.55, z - .05), (ox, -.55, z + .05), .012, 6, 'Steel')
        hx = b - .06 if hs > 0 else a + .06
        if hs > 0: k.box(hx - .025, hx + .025, -.575, -.545, .78, .96, 'Chrome', bv=.008, skip='b'); k.box(hx - .015, hx + .015, -.60, -.575, .80, .88, 'AluDark', bv=.006, skip='b')
    k.add([(.25, -.547, .86), (.43, -.547, .86), (.34, -.547, 1.02)], [(0, 1, 2)], 'Brass'); k.pf(.22, .46, .70, .83, -.547, 'Paper'); k.pf(-.48, -.22, .74, .92, -.547, 'PaintRed')
    for x in (-.45, -.3, .4): k.cyl((x, -.08, 1.56), (x, -.08, 2.4), .03, 8, 'Steel'); k.box(x - .05, x + .05, -.02, 0, 2.0, 2.05, 'Steel', skip='b'); k.lathe([(.045, 1.585), (.045, 1.63), (.03, 1.64)], 8, 'Steel', x, -.08, 0)

def ext_mullion(k, r):       # curtain-wall mullion cap, 3.6 m, centred on x = 0: for the 1.4 and 1.5 m pitches (fac12, fac14, fac20)
    k.vbar(0, .09, 0, 3.6, -.13, .0, 'Alu', c=.014); k.vbar(0, .04, 0, 3.6, -.16, -.13, 'Alu', c=.008); k.vbar(0, .102, .30, .34, -.136, .0, 'Alu', c=.006)
    for j in range(3): k.box(-.012, .012, -.166, -.158, .62 + 1.0 * j, .64 + 1.0 * j, 'Steel', skip='b')
def ext_transom_4m(k, r):    # transom set for any curtain wall: bottom, sill, head and top rails, x 0..4
    for (z, h, y) in ((.96, .08, -.07), (3.46, .08, -.07), (.05, .10, -.05), (3.55, .10, -.05)): k.hbar(0, 4, z, h, y, 0, 'Alu', c=.012)

EXT = ['ac_large', 'ac_small', 'vent_stack', 'water_tank', 'sat_dish', 'roof_hut', 'parapet_4m', 'cornice_4m', 'downpipe', 'wallpack', 'fire_escape', 'dumpster', 'elec_cabinet', 'mullion', 'transom_4m']
def build_ext(n):
    k = KB(); globals()['ext_' + n](k, random.Random(7)); return make_object('ext_' + n, k)
def step_ext():
    for n in EXT:
        if not wanted('ext_' + n): continue
        ob = build_ext(n); log('ext_' + n, info(ob)); export_fbx(os.path.join(OUT, 'ext_' + n + '.fbx'), [ob]); me = ob.data; bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)

def step_eshot():
    setup_scene(); preview_materials(); gm = plain_mat('pv_pave', (.36, .345, .32), .85); quad_obj('g', [(-60, -60, -.004), (60, -60, -.004), (60, 60, -.004), (-60, 60, -.004)], gm); x = 0
    pos = {'water_tank': (0, 3.2), 'roof_hut': (4.4, 3.2), 'ac_large': (9.2, 3.2), 'ac_small': (12.8, 3.0), 'sat_dish': (14.9, 3.0), 'vent_stack': (16.6, 3.0), 'fire_escape': (2.4, -.3), 'dumpster': (6.0, -.3), 'elec_cabinet': (8.4, -.3), 'downpipe': (9.7, -.3), 'wallpack': (10.7, -.3), 'cornice_4m': (11.4, -.3), 'parapet_4m': (11.4, -.3), 'mullion': (16.2, -.3), 'transom_4m': (11.4, -.3)}
    wl = plain_mat('pv_wall', (.55, .50, .43), .9); quad_obj('w', [(-1, -.299, 0), (17, -.299, 0), (17, -.299, 3.9), (-1, -.299, 3.9)], wl)
    for n in EXT:
        ob = build_ext(n); p = pos[n]; ob.location = (p[0], p[1], {'wallpack': 1.8, 'cornice_4m': 2.9, 'parapet_4m': 2.2, 'transom_4m': -.3}.get(n, 0))
    render_setup(40, False, size=(1500, 560), sun_az=-40, sun_el=44); camera((7.5, -20, 9.5), (8.2, 1.4, 1.6), 42); render(os.path.join(PREV, '_ext_front.png'))


# ------------------------------------------------------------------ previews (Cycles GPU)
def preview_materials(cull=True):
    """Preview-only looks: one-sided (back faces vanish, as in the game), thin glass, UV-driven brick / wood / tile patterns."""
    for m in bpy.data.materials:
        if m.name not in KIT_MATS or m.get('pv'): continue
        m['pv'] = 1; nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); out = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        N = nt.nodes.new; L = nt.links.new
        src = b.outputs[0]
        if m.name == 'Glass':
            tr = N('ShaderNodeBsdfTransparent'); tr.inputs[0].default_value = (.93, .96, .95, 1); gl = N('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = .01
            fr = N('ShaderNodeFresnel'); fr.inputs[0].default_value = 1.5; mx = N('ShaderNodeMixShader'); L(fr.outputs[0], mx.inputs[0]); L(tr.outputs[0], mx.inputs[1]); L(gl.outputs[0], mx.inputs[2]); src = mx.outputs[0]
        elif m.name == 'GlassFrost':
            tr = N('ShaderNodeBsdfTranslucent'); tr.inputs[0].default_value = (.85, .9, .92, 1); mx = N('ShaderNodeMixShader'); mx.inputs[0].default_value = .55; L(b.outputs[0], mx.inputs[1]); L(tr.outputs[0], mx.inputs[2]); src = mx.outputs[0]
        elif m.name in ('Brick', 'Tile', 'Wood', 'WoodDark', 'Carpet', 'StoneLight', 'StoneDark', 'Concrete', 'Stucco'):
            uv = N('ShaderNodeUVMap'); col = b.inputs['Base Color'].default_value[:]; bump = N('ShaderNodeBump')
            if m.name in ('Brick', 'Tile'):
                br = N('ShaderNodeTexBrick'); L(uv.outputs[0], br.inputs['Vector']); br.inputs['Scale'].default_value = 1.0
                if m.name == 'Brick':
                    br.inputs['Brick Width'].default_value = .23; br.inputs['Row Height'].default_value = .075; br.inputs['Mortar Size'].default_value = .006
                    br.inputs['Color1'].default_value = col; br.inputs['Color2'].default_value = (col[0] * .65, col[1] * .6, col[2] * .6, 1); br.inputs['Mortar'].default_value = (.42, .39, .35, 1)
                else:
                    br.offset = 0; br.inputs['Brick Width'].default_value = .6; br.inputs['Row Height'].default_value = .6; br.inputs['Mortar Size'].default_value = .004
                    br.inputs['Color1'].default_value = col; br.inputs['Color2'].default_value = [c * .92 for c in col[:3]] + [1]; br.inputs['Mortar'].default_value = (.3, .29, .27, 1)
                L(br.outputs['Color'], b.inputs['Base Color']); bump.inputs['Strength'].default_value = .35; bump.inputs['Distance'].default_value = .01
                iv = N('ShaderNodeMath'); iv.operation = 'SUBTRACT'; iv.inputs[0].default_value = 1; L(br.outputs['Fac'], iv.inputs[1]); L(iv.outputs[0], bump.inputs['Height'])
            else:
                mp = N('ShaderNodeMapping'); L(uv.outputs[0], mp.inputs['Vector']); ns = N('ShaderNodeTexNoise'); L(mp.outputs[0], ns.inputs['Vector']); ns.inputs['Detail'].default_value = 6
                sc = {'Wood': (28, 1.6, 1), 'WoodDark': (28, 1.6, 1), 'Carpet': (90, 90, 1), 'StoneLight': (5, 5, 1), 'StoneDark': (14, 14, 1), 'Concrete': (9, 9, 1), 'Stucco': (45, 45, 1)}[m.name]
                mp.inputs['Scale'].default_value = sc; rp = N('ShaderNodeValToRGB'); L(ns.outputs[0], rp.inputs[0])
                k = {'Wood': .55, 'WoodDark': .5, 'StoneDark': .5, 'Carpet': .6}.get(m.name, .80)
                rp.color_ramp.elements[0].position = .3; rp.color_ramp.elements[1].position = .7
                rp.color_ramp.elements[0].color = (*[c * k for c in col[:3]], 1); rp.color_ramp.elements[1].color = (*[min(1, c * 1.12) for c in col[:3]], 1)
                L(rp.outputs[0], b.inputs['Base Color']); bump.inputs['Strength'].default_value = {'Stucco': .25, 'Concrete': .2, 'Carpet': .3}.get(m.name, .06); bump.inputs['Distance'].default_value = .01; L(ns.outputs[0], bump.inputs['Height'])
            L(bump.outputs[0], b.inputs['Normal'])
        if not cull:
            L(src, out.inputs[0]); continue
        geo = N('ShaderNodeNewGeometry'); tp = N('ShaderNodeBsdfTransparent'); mix = N('ShaderNodeMixShader')
        L(geo.outputs['Backfacing'], mix.inputs[0]); L(src, mix.inputs[1]); L(tp.outputs[0], mix.inputs[2]); L(mix.outputs[0], out.inputs[0])

def plain_mat(name, col, rough=.8, metal=0, emit=0):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (*col, 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if emit: b.inputs['Emission Color'].default_value = (*col, 1); b.inputs['Emission Strength'].default_value = emit
    return m

def quad_obj(name, vs, mat):
    me = bpy.data.meshes.new(name); me.from_pydata(vs, [], [(0, 1, 2, 3)]); me.materials.append(mat); o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); return o

def render_setup(samples=40, night=False, sun_az=-38, sun_el=42, size=(1100, 700), sky=.16, sun_e=2.6, vt='AgX', exposure=0.0, look=None):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'
    try:
        p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'METAL'; p.get_devices()
        for d in p.devices: d.use = d.type == 'METAL'
        sc.cycles.device = 'GPU'
    except Exception as e: log('gpu', e)
    sc.cycles.samples = samples; sc.cycles.use_denoising = True; sc.cycles.use_adaptive_sampling = True; sc.cycles.adaptive_threshold = .03
    sc.cycles.max_bounces = 8; sc.cycles.transparent_max_bounces = 24; sc.cycles.diffuse_bounces = 3; sc.cycles.glossy_bounces = 3; sc.cycles.sample_clamp_indirect = 6
    sc.render.use_persistent_data = False
    if sc.world is None: sc.world = bpy.data.worlds.new('w')
    w = sc.world; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear(); out = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground'); nt.links.new(bg.outputs[0], out.inputs[0])
    sun = bpy.data.objects.get('Sun')
    if not sun: sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(sun)
    if night:
        bg.inputs[0].default_value = (.05, .07, .13, 1); bg.inputs[1].default_value = .30; sun.data.energy = .0
    else:
        try:
            s = nt.nodes.new('ShaderNodeTexSky')
            for t in ('MULTIPLE_SCATTERING', 'NISHITA', 'HOSEK_WILKIE'):
                try: s.sky_type = t; break
                except Exception: pass
            try: s.sun_disc = False
            except Exception: pass
            s.sun_elevation = rad(sun_el); s.sun_rotation = rad(140); nt.links.new(s.outputs[0], bg.inputs[0]); bg.inputs[1].default_value = sky
        except Exception: bg.inputs[0].default_value = (.5, .62, .8, 1); bg.inputs[1].default_value = .9
        sun.data.energy = sun_e; sun.data.angle = rad(.6); sun.data.color = (1, .93, .82)
        d = Vector((math.sin(rad(sun_az)) * math.cos(rad(sun_el)), -math.cos(rad(sun_az)) * math.cos(rad(sun_el)), math.sin(rad(sun_el))))
        sun.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
    for v in (vt, 'Filmic', 'Standard'):
        try: sc.view_settings.view_transform = v; break
        except Exception: pass
    if look:
        try: sc.view_settings.look = look
        except Exception: pass
    sc.view_settings.exposure = exposure
    sc.render.resolution_x, sc.render.resolution_y = size; sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'

def camera(loc, target, lens=35, shift_y=0.0, level=False):
    c = bpy.data.objects.get('cam')
    if not c: c = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); bpy.context.scene.collection.objects.link(c)
    c.location = loc; t = Vector(target)
    if level: t = Vector((t.x, t.y, loc[2]))
    c.rotation_euler = (t - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); c.data.lens = lens; c.data.shift_y = shift_y; c.data.clip_end = 500
    bpy.context.scene.camera = c
    return c

def render(path): bpy.context.scene.render.filepath = path; bpy.ops.render.render(write_still=True); log('rendered', os.path.basename(path))

def read_png(path):
    im = bpy.data.images.load(path); w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im); return a.reshape(h, w, 4)
def write_png(path, arr, alpha=False):
    h, w = arr.shape[:2]; im = bpy.data.images.new('o', w, h, alpha=alpha); a = np.ones((h, w, 4), np.float32); a[..., :arr.shape[2]] = arr
    im.pixels.foreach_set(np.clip(a, 0, 1).ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)
def montage(files, cols, path):
    ims = [read_png(f) for f in files]; h, w = ims[0].shape[:2]; rows = math.ceil(len(ims) / cols); o = np.zeros((rows * h, cols * w, 4), np.float32); o[..., 3] = 1
    for i, im in enumerate(ims):
        rr = rows - 1 - i // cols; c = i % cols; o[rr * h:(rr + 1) * h, c * w:(c + 1) * w] = im
    write_png(path, o)
    for f in files: os.remove(f)

def ground(y0=-90, y1=0.0, x=160):
    pave = plain_mat('pv_pave', (.36, .345, .32), .85); road = plain_mat('pv_road', (.07, .07, .072), .85)
    quad_obj('pv_walk', [(-x, -4.2, -.004), (x, -4.2, -.004), (x, y1, -.004), (-x, y1, -.004)], pave)
    quad_obj('pv_road', [(-x, y0, -.15), (x, y0, -.15), (x, -4.2, -.15), (-x, -4.2, -.15)], road); quad_obj('pv_curb', [(-x, -4.2, -.15), (x, -4.2, -.15), (x, -4.2, -.004), (-x, -4.2, -.004)], pave)

# ------------------------------------------------------------------ contact sheets and beauty shots
def shop_scene(i, night=False, l1=False, size=(550, 360)):
    setup_scene(); preview_materials(); ground(); quad_obj('back', [(-160, 0, -.004), (160, 0, -.004), (160, 90, -.004), (-160, 90, -.004)], plain_mat('pv_pave', (.36, .345, .32)))
    ob, ol = build_shop(i); (ob if l1 else ol).hide_render = True; render_setup(36, night, size=size, exposure=.55 if night else .05)
    if night: street_light()
    camera((2.0, -8.0, 1.75), (0, 0, 2.15), 28)

def step_sheets():
    """Storefront contact sheets, day and night (6 per sheet), and the L1 sheet."""
    for night in (False, True):
        for half in (0, 1):
            fs = []
            for i in range(6 * half, 6 * half + 6): shop_scene(i, night); f = os.path.join(PREV, '_t%02d.png' % i); render(f); fs.append(f)
            montage(fs, 2, os.path.join(PREV, 'shops_%s_%d.png' % ('night' if night else 'day', half)))
def step_l1sheet():
    fs = []
    for i in range(12): shop_scene(i, False, True, (366, 240)); f = os.path.join(PREV, '_t%02d.png' % i); render(f); fs.append(f)
    montage(fs, 3, os.path.join(PREV, 'shops_L1.png'))

def step_winsheet():
    setup_scene(); preview_materials(); names = [n for n in WIN if n in globals()]; cols = 5; rows = math.ceil(len(names) / cols); px, pz = 4.5, 4.1
    for i, n in enumerate(names):
        ob = build_win(n); cx, cz = (i % cols) * px, -(i // cols) * pz; ob.location = (cx, 0, cz); holes = [tuple(h) for h in WIN[n]['open']]
        if holes[0] != (0, 0, 4, 3.6): w = wall_with_holes(0, 4, 0, 3.6, holes, bpy.data.materials['Stucco']); w.location = (cx, 0, cz)
        b = quad_obj('room', [(-.0, .8, 0), (4, .8, 0), (4, .8, 3.6), (0, .8, 3.6)], plain_mat('pv_room', (.10, .11, .12), .9)); b.location = (cx, 0, cz)
        b = quad_obj('room', [(4, .8, 0), (4, .26, 0), (4, .26, 3.6), (4, .8, 3.6)], plain_mat('pv_room', (.10, .11, .12), .9)); b.location = (cx, 0, cz); b = quad_obj('room', [(0, .26, 0), (0, .8, 0), (0, .8, 3.6), (0, .26, 3.6)], plain_mat('pv_room', (.10, .11, .12), .9)); b.location = (cx, 0, cz)
    W = cols * px; H = rows * pz; mid = (W / 2 - .25, 0, 3.6 - H / 2 + .2); render_setup(48, False, size=(1100, int(1100 * H * 1.02 / W)), sun_az=-44, sun_el=46, sky=.12)
    c = camera((mid[0] + 10, -34, mid[2] - 7), mid, 50); c.data.type = 'ORTHO'; c.data.ortho_scale = W * .985; render(os.path.join(PREV, 'windows.png'))

def step_extsheet():
    for (name, pos, cam) in (('ext_roof', {'water_tank': (0, 0), 'roof_hut': (4.3, 0), 'ac_large': (9.2, 0), 'ac_small': (13.0, -.5), 'sat_dish': (15.4, -.4), 'vent_stack': (17.4, -.4)}, ((7.6, -24, 8.5), (8.3, 0, 1.9), 40)),
                             ('ext_wall', {'fire_escape': (2.4, 0), 'dumpster': (6.0, 0), 'elec_cabinet': (8.4, 0), 'downpipe': (9.8, 0), 'wallpack': (10.7, 0), 'cornice_4m': (11.5, 0), 'parapet_4m': (11.5, 0), 'mullion': (16.2, 0), 'transom_4m': (11.5, 0)}, ((5.5, -15, 3.2), (8.0, 0, 1.75), 32))):
        setup_scene(); preview_materials(); quad_obj('g', [(-80, -80, -.004), (80, -80, -.004), (80, 80, -.004), (-80, 80, -.004)], plain_mat('pv_pave', (.36, .345, .32), .85))
        if name == 'ext_wall': quad_obj('w', [(-1, .001, 0), (17, .001, 0), (17, .001, 4.2), (-1, .001, 4.2)], plain_mat('pv_wall', (.50, .44, .36), .9))
        for n, p in pos.items(): build_ext(n).location = (p[0], p[1], {'wallpack': 1.8, 'cornice_4m': 3.1, 'parapet_4m': 2.7, 'transom_4m': -1.0}.get(n, 0))
        render_setup(48, False, size=(1100, 440), sun_az=-40, sun_el=44); camera(*cam); render(os.path.join(PREV, name + '.png'))

def fac_mat(n):
    here = os.path.dirname(os.path.abspath(__file__)) if '__file__' in globals() else os.getcwd(); p = os.path.join(FACDIR or os.path.join(here, '..', 'Assets', 'Resources', 'Facades'), 'fac%d_a.png' % n)
    m = plain_mat('pv_fac%d' % n, (.7, .6, .5), .8)
    if os.path.exists(p) and not m.get('t'):
        m['t'] = 1; t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(p); m.node_tree.links.new(t.outputs[0], m.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
    return m
FACDIR = os.environ.get('KIT_FACDIR')

def card_mat(cell, night, k):
    nm = 'card_%d_%d_%d' % (cell, night, int(k * 100)); m = bpy.data.materials.get(nm)
    if m: return m
    m = plain_mat(nm, (0, 0, 0), 1); p = os.path.join(OUT, 'interiors_%s.png' % ('night' if night else 'day'))
    if os.path.exists(p):
        t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(p, check_existing=True); b = m.node_tree.nodes['Principled BSDF']; m.node_tree.links.new(t.outputs[0], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = k
    return m

BLOCKS = [   # x0, shop, facade, floors, window per column (per floor: cycled), tint of the sides
    (-28, 0, 1, 3, [['win_05'], ['win_05']]), (-20, 5, 3, 3, [['win_00', 'win_00', 'win_06'], ['win_09', 'win_00', 'win_00']]), (-12, 4, 8, 5, [['win_03'], ['win_02']]),
    (-4, 3, 17, 4, [['win_07'], ['win_07']]), (4, 10, 5, 3, [['win_01'], ['win_01']]), (12, 1, 7, 6, [['win_04'], ['win_04']]), (20, 9, 18, 4, [['win_08'], ['win_08']]), (28, 8, 9, 5, [['win_10'], ['win_11']])]

def street(night):
    setup_scene(); preview_materials(); r = random.Random(11); sc = bpy.context.scene
    pave = plain_mat('pv_pave', (.34, .325, .30), .85); road = plain_mat('pv_road', (.055, .055, .058), .8); line = plain_mat('pv_line', (.7, .68, .6), .6); side = plain_mat('pv_side', (.46, .40, .33), .9); roof = plain_mat('pv_roof', (.36, .35, .33), .9); opp = plain_mat('pv_opp', (.30, .27, .24), .9)
    quad_obj('walk', [(-120, -4.6, 0), (120, -4.6, 0), (120, .3, 0), (-120, .3, 0)], pave); quad_obj('curb', [(-120, -4.6, -.15), (120, -4.6, -.15), (120, -4.6, 0), (-120, -4.6, 0)], pave); quad_obj('road', [(-120, -60, -.15), (120, -60, -.15), (120, -4.6, -.15), (-120, -4.6, -.15)], road)
    for i in range(40): quad_obj('ln', [(-120 + 6 * i, -11.6, -.148), (-117 + 6 * i, -11.6, -.148), (-117 + 6 * i, -11.45, -.148), (-120 + 6 * i, -11.45, -.148)], line)
    for i in range(24): x = -60 + 5 * i; quad_obj('j', [(x, -4.5, .001), (x + .012, -4.5, .001), (x + .012, -.1, .001), (x, -.1, .001)], road)
    quad_obj('opp', [(-120, -34, 0), (120, -34, 0), (120, -34, 13), (-120, -34, 13)][::-1], opp)
    cache, shops = {}, {}
    def inst(name, build, loc):
        if name not in cache: o = build(); cache[name] = o; o.location = loc; return o
        o = bpy.data.objects.new(name, cache[name].data); sc.collection.objects.link(o); o.location = loc; return o
    for (x0, sh, fac, nf, cols) in BLOCKS:
        ob, ol = build_shop(sh); bpy.data.objects.remove(ol); ob.location = (x0 + 4, 0, 0); top = 4.5 + 3.6 * nf; holes = []
        for c in range(2):
            for f in range(nf):
                wn = cols[c][f % len(cols[c])]; bx, bz = x0 + 4 * c, 4.5 + 3.6 * f; inst(wn, lambda: build_win(wn), (bx, 0, bz))
                for h in WIN[wn]['open']:
                    holes.append((bx + h[0], bz + h[1], bx + h[2], bz + h[3])); lit = r.random() < .55; cell = r.randrange(16) if fac not in (6, 7, 9) else 4 + r.randrange(4)
                    m = card_mat(cell, night, (1.1 if lit else .035) if night else .30); o = quad_obj('card', [(bx + h[0] - .4, .75, bz + max(.02, h[1] - .35)), (bx + h[2] + .4, .75, bz + max(.02, h[1] - .35)), (bx + h[2] + .4, .75, bz + h[3] + .3), (bx + h[0] - .4, .75, bz + h[3] + .3)], m)
                    u = o.data.uv_layers.new(name='UVMap'); cu, cv = cell % 4, 3 - cell // 4; e = .12
                    for q, (a, b) in enumerate(((e, e), (1 - e, e), (1 - e, 1 - e), (e, 1 - e))): u.data[q].uv = ((cu + a) / 4, (cv + b) / 4)
        wall_with_holes(x0, x0 + 8, 4.5, top + .6, holes, fac_mat(fac), uv=lambda x, z, x0=x0: ((x - x0) / 32, (z - 4.5) / 28.8))
        for (xx, s_) in ((x0, 1), (x0 + 8, -1)): v = [(xx, 8, 0), (xx, .0, 0), (xx, .0, top + .6), (xx, 8, top + .6)]; quad_obj('side', v if s_ > 0 else v[::-1], side)
        quad_obj('roof', [(x0, .3, top), (x0 + 8, .3, top), (x0 + 8, 8, top), (x0, 8, top)], roof)
        for c in range(2):
            if fac in (3, 17, 5, 18): inst('cornice', lambda: build_ext('cornice_4m'), (x0 + 4 * c, 0, top - .12))
            inst('parapet', lambda: build_ext('parapet_4m'), (x0 + 4 * c, 0, top + .60))
        if fac in (3, 5): [inst('pipe', lambda: build_ext('downpipe'), (x0 + (7.8 if fac == 3 else .2), -.06, 4.5 + 3.6 * f)) for f in range(nf)]
        if fac == 5: [inst('escape', lambda: build_ext('fire_escape'), (x0 + 4, 0, 4.5 + 3.6 * f + .02)) for f in range(nf - 0)]
        if fac == 1: inst('acl', lambda: build_ext('ac_large'), (x0 + 4, 3.6, top)); inst('dish', lambda: build_ext('sat_dish'), (x0 + 1.4, 2.2, top))
        if fac == 5: inst('tank', lambda: build_ext('water_tank'), (x0 + 5.2, 3.4, top))
        if fac == 3: inst('hut', lambda: build_ext('roof_hut'), (x0 + 2.2, 3.6, top)); inst('acs', lambda: build_ext('ac_small'), (x0 + 5.5, 1.8, top)); inst('vent', lambda: build_ext('vent_stack'), (x0 + 6.8, 1.6, top))
    if night:
        for x in range(-30, 40, 10):
            l = bpy.data.lights.new('sl', 'SPOT'); l.energy = 900; l.color = (1, .78, .55); l.spot_size = rad(120); l.spot_blend = .6; l.shadow_soft_size = .25; o = bpy.data.objects.new('sl', l); o.location = (x, -5.6, 8.0); sc.collection.objects.link(o)

SHOTS = [('street_a', (-24.5, -12.5, 1.75), (4.5, 1.0, 4.9), 24), ('street_b', (6.8, -10.2, 1.7), (-5.2, 0, 4.3), 24), ('street_c', (-22.5, -11.0, 8.2), (-8.6, 0, 8.3), 30)]
def step_beauty(which=None, samples=48):
    for night in (False, True):
        if which is not None and night != which: continue
        street(night); render_setup(samples, night, size=(1100, 660), sun_az=-40, sun_el=38, exposure=.55 if night else .1, sky=.14, sun_e=3.0)
        for (n, loc, tgt, lens) in SHOTS:
            if ONLY and n not in ONLY: continue
            camera(loc, tgt, lens); render(os.path.join(PREV, '%s_%s.png' % (n, 'night' if night else 'day')))
def step_beautyd(): step_beauty(False)
def step_beautyn(): step_beauty(True)

# ------------------------------------------------------------------ verification: re-import every FBX
def step_verify():
    from mathutils.bvhtree import BVHTree
    bad = 0; rep = {}
    names = ['shop_%02d' % i for i in range(12)] + list(WIN) + ['ext_' + n for n in EXT]
    for n in names:
        if not wanted(n): continue
        p = os.path.join(OUT, n + '.fbx')
        if not os.path.exists(p): log('MISSING', n); bad += 1; continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        try: bpy.ops.import_scene.fbx(filepath=p)
        except Exception as e: log('import', n, e); bad += 1; continue
        want = [n, n + '_L1'] if n.startswith('shop') else [n]; got = sorted(o.name for o in bpy.context.scene.objects)
        if got != sorted(want): log('NAMES', n, got); bad += 1
        for o in bpy.context.scene.objects:
            me = o.data; msg = []; mw = o.matrix_world; V = [mw @ v.co for v in me.vertices]; lo = [min(v[i] for v in V) for i in range(3)]; hi = [max(v[i] for v in V) for i in range(3)]; t = sum(len(q.vertices) - 2 for q in me.polygons)
            if max(abs(c) for c in mw.translation) > 1e-4: msg.append('origin %s' % (tuple(round(c, 3) for c in mw.translation),))
            mats = {m.name.split('.')[0] for m in me.materials}
            if mats - set(KIT_MATS): msg.append('mats %s' % (mats - set(KIT_MATS)))
            if not me.uv_layers: msg.append('no uv')
            if n.startswith('shop'):
                if abs(lo[0] + 4) > .002 or abs(hi[0] - 4) > .002 or abs(lo[2]) > .002 or abs(hi[2] - 4.5) > .002: msg.append('size %s %s' % (lo, hi))
                if lo[1] < -1.601 or hi[1] > 3.001: msg.append('depth %.3f %.3f' % (lo[1], hi[1]))
                if o.name.endswith('_L1'):
                    if t > 350: msg.append('L1 tris %d' % t)
                elif not 4000 <= t <= 9000: msg.append('tris %d' % t)
            elif n.startswith('win'):
                if lo[0] < -.002 or hi[0] > 4.002 or lo[2] < -.002 or hi[2] > 3.602 or lo[1] < -.902 or hi[1] > .2501: msg.append('size %s %s' % ([round(c, 3) for c in lo], [round(c, 3) for c in hi]))
                if not 250 <= t <= 1200: msg.append('tris %d' % t)
            # UV density: projected area per UV area must be 1
            uv = me.uv_layers[0].data if me.uv_layers else None; wrong = 0; nflip = 0; cn = me.corner_normals; n3 = mw.to_3x3()
            for q in me.polygons:
                ids = list(q.loop_indices); P3 = [V[me.loops[l].vertex_index] for l in ids]; nn = _nrm(P3); A = max(abs(c) for c in nn) / 2
                u = [uv[l].uv for l in ids]; a = abs(sum(u[i][0] * u[(i + 1) % len(u)][1] - u[(i + 1) % len(u)][0] * u[i][1] for i in range(len(u)))) / 2
                if abs(a - A) > 1e-4 + .02 * A: wrong += 1
                ln = math.sqrt(sum(c * c for c in nn)) or 1
                for l in ids:
                    w = (n3 @ cn[l].vector).normalized()
                    if w.x * nn[0] + w.y * nn[1] + w.z * nn[2] < .2 * ln: nflip += 1; break
            if wrong > len(me.polygons) * .005: msg.append('uv scale wrong on %d faces' % wrong)
            if nflip: msg.append('odd normals %d' % nflip)
            # rays from the street: what they meet first must face them; storefronts must be closed
            polys = [tuple(q.vertices) for q in me.polygons]; VV = [tuple(v) for v in V]; nb = len(polys); back = esc = tot = 0; where = {}; ep = []
            if n.startswith('win'):
                hs = WIN[n]['open']; xs = sorted({-9, 13, *[c for h in hs for c in (h[0], h[2])]}); zs = sorted({-9, 13, *[c for h in hs for c in (h[1], h[3])]})
                for i in range(len(xs) - 1):
                    for j in range(len(zs) - 1):
                        cx, cz = (xs[i] + xs[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2
                        if any(h[0] < cx < h[2] and h[1] < cz < h[3] for h in hs): continue
                        b0 = len(VV); VV += [(xs[i], 0, zs[j]), (xs[i + 1], 0, zs[j]), (xs[i + 1], 0, zs[j + 1]), (xs[i], 0, zs[j + 1])]; polys.append((b0, b0 + 1, b0 + 2, b0 + 3))
            bvh = BVHTree.FromPolygons(VV, polys); mname = lambda fi: 'wall' if fi >= nb else me.materials[me.polygons[fi].material_index].name.split('.')[0]
            rr = random.Random(3); ctr = [(lo[i] + hi[i]) / 2 for i in range(3)]
            for q in range(2500):
                tx, tz = rr.uniform(lo[0] + .01, hi[0] - .01), rr.uniform(lo[2] + .01, hi[2] - .01); ty = 0.0 if not n.startswith('ext') else rr.uniform(lo[1], hi[1])
                src = Vector((tx + rr.uniform(-5, 5), -9.0, max(.3, tz + rr.uniform(-2.5, 2.0)))) if not n.startswith('ext') else Vector((ctr[0] + rr.uniform(-6, 6), lo[1] - 7, ctr[2] + rr.uniform(0, 6)))
                d = (Vector((tx, ty, tz)) - src).normalized(); h = bvh.ray_cast(src, d); tot += 1
                # transparent glass: keep going
                guard = 0
                while h[0] is not None and mname(h[2]) == 'Glass' and guard < 12: h = bvh.ray_cast(h[0] + d * 1e-3, d); guard += 1
                if h[0] is None: esc += 1; ep.append((round(tx, 2), round(tz, 2), round(d.x, 2), round(d.z, 2))); continue
                if h[1].dot(d) > .02 and not any(nf.dot(d) < -.02 for (_, nf, _, _) in bvh.find_nearest_range(h[0], 2e-3)): back += 1; mm = mname(h[2]); where[mm] = where.get(mm, 0) + 1
            if back > tot * .004: msg.append('backfaces first %d/%d %s' % (back, tot, where))
            if n.startswith('shop') and esc: msg.append('open rays %d/%d %s' % (esc, tot, ep[:4]))
            rep[o.name] = dict(tris=t, min=[round(c, 3) for c in lo], max=[round(c, 3) for c in hi], mats=len(mats))
            log(('FAIL ' if msg else 'ok   ') + o.name, 'tris', t, 'size %.2f x %.2f x %.2f' % tuple(hi[i] - lo[i] for i in range(3)), '; '.join(msg)); bad += bool(msg)
    json.dump(rep, open(os.path.join(PREV, '_verify.json'), 'w')); log('VERIFY problems:', bad)

def step_json():
    """kit.json: what the game needs to place the modules (openings, styles, sign boards, atlas layout)."""
    K = dict(units='metres, +Z up, outside is -Y', shops=[], windows=[], extras=[])
    for i in range(12):
        n = 'shop_%02d' % i; ob, ol = build_shop(i); K['shops'].append(dict(name=n, kind=SHOP_NAMES[i], tris=tri_count(ob), tris_L1=tri_count(ol), sign=META[n].get('sign'), blade=META[n].get('blade')))
    for n, w in WIN.items(): ob = build_win(n); K['windows'].append(dict(name=n, desc=w['desc'], open=[list(h) for h in w['open']], fac=w['fac'], tris=tri_count(ob)))
    for n in EXT: ob = build_ext(n); lo = [min(v.co[i] for v in ob.data.vertices) for i in range(3)]; hi = [max(v.co[i] for v in ob.data.vertices) for i in range(3)]; K['extras'].append(dict(name='ext_' + n, tris=tri_count(ob), min=[round(c, 2) for c in lo], max=[round(c, 2) for c in hi]))
    K['atlas'] = dict(images=['interiors_day.png', 'interiors_night.png'], cells=[4, 4], cell_px=256, far_plane=.5, row0='top row of the image (v 0.75..1)', rows=['hotel rooms', 'offices', 'apartments', 'suite living, suite bedroom, corridor, lift lobby'])
    K['curtains'] = dict(image='curtains.png', cells=['closed sheer', 'parted and tied back', 'half drawn', 'open, stacks at the sides'], cell_px=256, alpha='straight')
    json.dump(K, open(os.path.join(OUT, 'kit.json'), 'w'), indent=1); log('kit.json')

# ------------------------------------------------------------------ build
META = {}
SHOP_NAMES = ['cafe', 'clothing', 'convenience', 'casino', 'hotel lobby', 'restaurant', 'pharmacy', 'souvenir', 'jewellery', 'bank', 'bar', 'office lobby']
def wanted(n): return ONLY is None or n in ONLY

def build_shop(i, l1=True):
    lo = KB(); k = KB(lo); r = random.Random(100 + i)
    globals()['shop_%02d' % i](k, r); META['shop_%02d' % i] = dict(k.meta)
    for K in (k, lo): K.V = [(max(-4, min(4, v[0])), min(3.0, v[1]), max(0, min(4.5, v[2]))) for v in K.V]
    ob = make_object('shop_%02d' % i, k); ol = make_object('shop_%02d_L1' % i, lo) if l1 else None
    return ob, ol

def info(ob):
    xs = [v.co for v in ob.data.vertices]; lo = [min(c[i] for c in xs) for i in range(3)]; hi = [max(c[i] for c in xs) for i in range(3)]
    return 'tris %5d  x %.2f..%.2f  y %.2f..%.2f  z %.2f..%.2f  mats %d' % (tri_count(ob), lo[0], hi[0], lo[1], hi[1], lo[2], hi[2], len(ob.data.materials))

def step_shops():
    for i in range(12):
        n = 'shop_%02d' % i
        if not wanted(n) or n not in globals(): continue
        ob, ol = build_shop(i); log(n, info(ob)); log(n + '_L1', info(ol)); export_fbx(os.path.join(OUT, n + '.fbx'), [ob, ol])
        for o in (ob, ol): me = o.data; bpy.data.objects.remove(o); bpy.data.meshes.remove(me)

def build_win(n):
    k = KB(); globals()[n](k, random.Random(hash(n) % 97)); return make_object(n, k)

def step_wins():
    for n in WIN:
        if not wanted(n) or n not in globals(): continue
        ob = build_win(n); log(n, info(ob)); export_fbx(os.path.join(OUT, n + '.fbx'), [ob]); me = ob.data; bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)

def wall_with_holes(x0, x1, z0, z1, holes, mat, y=0.0, uv=None):
    """Wall plane facing -Y with rectangular openings; UVs through uv(x, z)."""
    xs = sorted({x0, x1, *[c for h in holes for c in (h[0], h[2])]}); zs = sorted({z0, z1, *[c for h in holes for c in (h[1], h[3])]}); vs, fs = [], []
    for i in range(len(xs) - 1):
        for j in range(len(zs) - 1):
            cx, cz = (xs[i] + xs[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2
            if any(h[0] < cx < h[2] and h[1] < cz < h[3] for h in holes): continue
            n = len(vs); vs += [(xs[i], y, zs[j]), (xs[i + 1], y, zs[j]), (xs[i + 1], y, zs[j + 1]), (xs[i], y, zs[j + 1])]; fs.append((n, n + 1, n + 2, n + 3))
    me = bpy.data.meshes.new('wall'); me.from_pydata(vs, [], fs); me.materials.append(mat); u = me.uv_layers.new(name='UVMap')
    for l in me.loops: v = me.vertices[l.vertex_index].co; u.data[l.index].uv = uv(v.x, v.z) if uv else (v.x, v.z)
    o = bpy.data.objects.new('wall', me); bpy.context.scene.collection.objects.link(o); return o

def step_wshot(night=False):
    setup_scene(); preview_materials(); names = [n for n in WIN if wanted(n) and n in globals()]
    cols = 5
    for i, n in enumerate(names):
        ob = build_win(n); cx, cz = (i % cols) * 4.4, -(i // cols) * 4.0; ob.location = (cx, 0, cz)
        holes = [tuple(h) for h in WIN[n]['open']]; w = wall_with_holes(0, 4, 0, 3.6, holes, bpy.data.materials['Stucco']); w.location = (cx, 0, cz)
        for h in holes: b = quad_obj('room', [(h[0], .7, h[1]), (h[2], .7, h[1]), (h[2], .7, h[3]), (h[0], .7, h[3])], plain_mat('pv_room', (.10, .11, .12), .9)); b.location = (cx, 0, cz)
    rows = math.ceil(len(names) / cols)
    render_setup(40, night, size=(1500, int(1500 * rows * 4.0 / (cols * 4.4)) if len(names) >= cols else 640), sun_az=-42, sun_el=45); W = min(cols, len(names)) * 4.4
    c = camera((W / 2 + 9, -34, 3.6 - rows * 2.0 - 5), (W / 2 - .2, 0, 3.6 - rows * 2.0 + .2), 50); c.data.type = 'ORTHO'; c.data.ortho_scale = W * .98 + .3; render(os.path.join(PREV, '_wins.png'))

def step_shot(night=False, l1=False):
    """Quick look at single shops (file per shop)."""
    for i in range(12):
        n = 'shop_%02d' % i
        if not wanted(n) or n not in globals(): continue
        setup_scene(); preview_materials(); ground(); ob, ol = build_shop(i); (ob if l1 else ol).hide_render = True
        render_setup(36, night, size=(800, 500), exposure=.6 if night else 0)
        if night: street_light()
        camera((2.0, -8.0, 1.75), (0, 0, 2.15), 28); render(os.path.join(PREV, '_%s%s%s.png' % (n, '_night' if night else '', '_L1' if l1 else '')))

def street_light():
    for x in (-7, 7):
        l = bpy.data.lights.new('st', 'POINT'); l.energy = 260; l.color = (1, .75, .5); l.shadow_soft_size = .2; o = bpy.data.objects.new('st', l); o.location = (x, -5, 5.5); bpy.context.scene.collection.objects.link(o)

if __name__ == '__main__':
    setup_scene()
    for st in STEPS:
        fn = {'shops': step_shops, 'shot': step_shot, 'shotn': lambda: step_shot(True), 'shotl': lambda: step_shot(False, True)}.get(st) or globals().get('step_' + st)
        if not fn: log('no step', st); continue
        setup_scene(); log('--- step', st); fn()
    log('DONE')
