# Vegas Nights - sedan / police / taxi / SUV builder for Blender 5.x (headless)
#   Blender -b --factory-startup --disable-autoexec --python blender_cars_a.py -- <fbx_out_dir> <preview_dir> [sedan,police,taxi,suv]
# 1 unit = 1 m, front = -Y, up = +Z, +X = vehicle's left, z = 0 on the ground. Flat PBR materials by name, no textures.
# The skin is an implicit field (smooth intersections of analytic sheets with crease lines). Every panel is a constrained Delaunay
# mesh cut on that field with exact gradient normals, rolled hem edges and real gap depth.
import bpy, bmesh, math, os, sys, time
import numpy as np
from mathutils import Vector, Matrix, Euler
from mathutils.geometry import delaunay_2d_cdt
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 and argv[2] else None
VIEWS = set(os.environ['VIEWS'].split(',')) if os.environ.get('VIEWS') else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time(); PI = math.pi; V = Vector
def log(*a): print('[CAR %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def lin(a, b, n): return [lerp(a, b, i / (n - 1)) for i in range(n)]

# ------------------------------------------------------------------ materials
MATS, MAT_ORDER = {}, []
BASE = {  # name: (linear colour, metallic, roughness, emission, extra)
    'Paint': ((.028, .085, .17), .35, .30, 0, 'coat'), 'Paint2': ((.80, .80, .80), .05, .30, 0, 'coat'),
    'Glass': ((.012, .016, .018), 0, .03, 0, 'glass'), 'Lens': ((.9, .9, .92), 0, .02, 0, 'clear'),
    'Chrome': ((.86, .86, .88), 1, .09, 0, ''), 'Reflector': ((.85, .86, .88), 1, .14, 0, ''), 'Trim': ((.016, .016, .018), 0, .5, 0, ''),
    'Rubber': ((.014, .014, .014), 0, .82, 0, ''), 'Rim': ((.42, .43, .45), .95, .25, 0, ''), 'Carbon': ((.006, .006, .007), 0, .10, 0, 'coat'),
    'Headlight': ((.92, .93, .95), 0, .05, .4, ''), 'Taillight': ((.42, .008, .010), 0, .10, .25, ''), 'Signal': ((1, .36, .02), 0, .12, .2, ''),
    'DRL': ((.95, .97, 1), 0, .1, 1.6, ''), 'Interior': ((.040, .040, .043), 0, .7, 0, ''), 'Leather': ((.055, .050, .046), 0, .45, 0, ''),
    'Fabric': ((.11, .105, .10), 0, .95, 0, ''), 'Screen': ((.02, .05, .09), 0, .1, .5, ''), 'Plate': ((.85, .85, .82), 0, .4, 0, ''),
    'Caliper': ((.45, .02, .02), .2, .3, 0, ''), 'Disc': ((.30, .30, .31), 1, .32, 0, ''), 'Mesh': ((.012, .012, .013), .1, .45, 0, ''),
    'SirenRed': ((.65, .01, .012), 0, .1, .5, ''), 'SirenBlue': ((.01, .06, .75), 0, .1, .5, ''), 'TaxiSign': ((1, .72, .12), 0, .35, .6, '')}
THEMES = {'sedan': {}, 'suv': {'Paint': ((.30, .31, .32), .75, .30, 0, 'coat')},
          'police': {'Paint': ((.006, .006, .007), .1, .22, 0, 'coat')}, 'taxi': {'Paint': ((.86, .50, .012), .0, .28, 0, 'coat')}}

def reset(theme):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit, extra) in {**BASE, **THEMES[theme]}.items():
        m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); m.use_nodes = True
        b = m.node_tree.nodes.get('Principled BSDF').inputs
        b['Base Color'].default_value = (*col, 1); b['Metallic'].default_value = metal; b['Roughness'].default_value = rough
        if emit: b['Emission Color'].default_value = (*col, 1); b['Emission Strength'].default_value = emit
        if extra == 'coat': b['Coat Weight'].default_value = .8; b['Coat Roughness'].default_value = .03
        if extra == 'glass': b['Alpha'].default_value = .50
        if extra == 'clear': b['Alpha'].default_value = .14
        MATS[name] = m; MAT_ORDER.append(name)
def MI(name): return MAT_ORDER.index(name)

# ------------------------------------------------------------------ numeric helpers
G0, G1, GN = -3.2, 3.2, 12800
GRID = np.linspace(G0, G1, GN + 1); _LK = [None, None, None]
def look(q):
    """Shared table index for the uniform spline tables (cached per array object)."""
    if q is _LK[0] and q.ndim: return _LK[1], _LK[2]
    t = np.clip((q - G0) * (GN / (G1 - G0)), 0, GN - .001); i = t.astype(np.int64); fr = t - i; _LK[0], _LK[1], _LK[2] = q, i, fr; return i, fr
class Sp:
    """C2 natural cubic spline through (x, y) points, linear outside."""
    def __init__(s, pts):
        p = np.array(sorted(pts), float); s.x, s.y = p[:, 0], p[:, 1]; n = len(p); h = np.diff(s.x); A = np.eye(n); b = np.zeros(n)
        for i in range(1, n - 1):
            A[i, i - 1], A[i, i], A[i, i + 1] = h[i - 1], 2 * (h[i - 1] + h[i]), h[i]; b[i] = 6 * ((s.y[i + 1] - s.y[i]) / h[i] - (s.y[i] - s.y[i - 1]) / h[i - 1])
        s.m = np.linalg.solve(A, b); s.h = h
        s.d0 = (s.y[1] - s.y[0]) / h[0] - h[0] * s.m[1] / 6; s.d1 = (s.y[-1] - s.y[-2]) / h[-1] + h[-1] * s.m[-2] / 6
        s.tab = s.exact(GRID); s.dif = np.append(np.diff(s.tab), 0)
    def __call__(s, q):
        q = np.asarray(q, float); i, fr = look(q); return s.tab[i] + fr * s.dif[i]
    def exact(s, q):
        q = np.asarray(q, float); i = np.clip(np.searchsorted(s.x, q) - 1, 0, len(s.x) - 2); h = s.h[i]; a = (s.x[i + 1] - q) / h; b = 1 - a
        r = a * s.y[i] + b * s.y[i + 1] + ((a**3 - a) * s.m[i] + (b**3 - b) * s.m[i + 1]) * h * h / 6
        r = np.where(q < s.x[0], s.y[0] + (q - s.x[0]) * s.d0, r); return np.where(q > s.x[-1], s.y[-1] + (q - s.x[-1]) * s.d1, r)
class Pl:
    """Piecewise linear with softly rounded kinks (crisp pressed-metal lines)."""
    def __init__(s, pts, soft=.007): p = np.array(sorted(pts), float); s.x, s.y, s.w = p[:, 0], p[:, 1], soft; s.tab = s.exact(GRID); s.dif = np.append(np.diff(s.tab), 0)
    def __call__(s, q):
        q = np.asarray(q, float); i, fr = look(q); return s.tab[i] + fr * s.dif[i]
    def exact(s, q):
        q = np.asarray(q, float); r = 0
        for k, w in ((-1, .15), (-.5, .22), (0, .26), (.5, .22), (1, .15)): r = r + w * np.interp(q + k * s.w, s.x, s.y)
        return r
def smax(a, b, k):
    h = np.maximum(k - np.abs(a - b), 0) / k; return np.maximum(a, b) + h * h * h * k / 6
def smin(a, b, k): return -smax(-a, -b, k)
def herm(z, z0, z1, v0, v1, m0, m1):
    h = z1 - z0; t = np.clip((z - z0) / h, 0, 1); t2 = t * t; t3 = t2 * t
    return (2 * t3 - 3 * t2 + 1) * v0 + (t3 - 2 * t2 + t) * h * m0 + (3 * t2 - 2 * t3) * v1 + (t3 - t2) * h * m1

class Shape:
    """Implicit car skin: f(x, y, z) < 0 inside. Subclasses fill the tables."""
    ax_f, ax_r, wheel_r, arch_r = -1.43, 1.43, .336, .375
    def sect(s, y):
        """Section nodes at y: (z, inset, slope below, slope above) from the sill up to the belt."""
        zs, zl, zh, zc, zb = s.zs(y), s.zl(y), s.zh(y), s.zc(y), s.zb(y)
        return ((zs, s.i_s(y), s.m_s(y), s.m_s(y)), (zl, s.i_l(y), s.m_lb(y), s.m_la(y)), (zh, s.i_h(y), s.m_h(y), s.m_h(y)), (zc, 0 * y, s.m_cb(y), s.m_ca(y)), (zb, s.i_b(y), s.m_b(y), s.m_b(y)))
    def inset(s, y, z):
        n = s.sect(y); r = n[0][1] + (z - n[0][0]) * n[0][2]
        for a, b in zip(n[:-1], n[1:]): r = np.where(z >= a[0], herm(z, a[0], b[0], a[1], b[1], a[3], b[2]), r)
        return np.where(z > n[-1][0], n[-1][1] + (z - n[-1][0]) * n[-1][3], r)
    def flare(s, y, z):
        r = 0
        for ya, k in ((s.ax_f, s.fl_f), (s.ax_r, s.fl_r)):
            d = np.hypot(y - ya, z - s.wheel_r); r = r + k * (1 - sstep(s.arch_r + .02, s.arch_r + .20, d)) + s.lip * (1 - sstep(s.arch_r + .026, s.arch_r + .034, d))
        return r
    def side(s, y, z): return s.W(y) - s.inset(y, z) + s.flare(y, z) + s.side_extra(y, z)
    handles = (); cup = .015
    def side_extra(s, y, z):
        r = 0.0
        for yc, zc in s.handles: r = r - s.cup * (1 - sstep(.35, 1.0, np.sqrt(((y - yc - .012) / .098)**2 + ((z - zc) / .036)**2)))
        return r
    def body(s, x, y, z):
        ax = np.abs(x); f = (ax - s.side(y, z)) * .96
        f = smax(f, (z - s.top(ax, y)) * .97, s.k_top(y)); f = smax(f, (s.front(ax, z) - y) * .95, s.k_front(z)); f = smax(f, (y - s.rear(ax, z)) * .96, s.k_rear(z))
        return smax(f, s.zbot(y) - z, .03)
    def house(s, x, y, z):
        ax = np.abs(x); f = (ax - s.gside(y, z)) * .87
        r = smax((z - s.roof(ax, y)), (z - s.wind(ax, y)) * s.wind_n, s.k_head); r = smax(r, (z - s.back(ax, y)) * s.back_n, s.k_tail)
        f = smax(f, r, s.k_rail(y)); return smax(f, s.house_zf(y) - z, .03)
    house_z, back_n, wind_n = .84, .92, .88
    def house_zf(s, y): return s.house_z
    def f(s, x, y, z): return smin(s.body(x, y, z), s.house(x, y, z), s.k_join(np.abs(x), y))
    def rail_z(s, y):
        """Height where the side sheet of the greenhouse meets the roof / windshield / rear glass sheets."""
        y = np.asarray(y, float); lo, hi = np.full_like(y, .8), np.full_like(y, 1.95)
        for _ in range(40):
            m = (lo + hi) / 2; x = s.gside(y, m); g = m - np.minimum(np.minimum(s.roof(x, y), s.wind(x, y)), s.back(x, y)); lo = np.where(g < 0, m, lo); hi = np.where(g < 0, hi, m)
        return (lo + hi) / 2
    def crest(s, y):
        """Where the side sheet meets the top sheet: (x, z)."""
        y = np.asarray(y, float); lo, hi = np.full_like(y, .5), np.full_like(y, 1.3)
        for _ in range(40):
            m = (lo + hi) / 2; g = m - s.top(s.side(y, m), y); lo = np.where(g < 0, m, lo); hi = np.where(g < 0, hi, m)
        z = (lo + hi) / 2; return s.side(y, z), z
    def joint(s, y):
        """Where the greenhouse side meets the body's top sheet: (x, z)."""
        y = np.asarray(y, float); lo, hi = np.full_like(y, .5), np.full_like(y, 1.3)
        for _ in range(40):
            m = (lo + hi) / 2; g = m - s.top(s.gside(y, m), y); lo = np.where(g < 0, m, lo); hi = np.where(g < 0, hi, m)
        z = (lo + hi) / 2; return s.gside(y, z), z
    def drop(s, y, d):
        """Line d below the rail, measured square to it."""
        e = .02; y = np.asarray(y, float); r = s.rail_z(np.stack([y, y + e, y - e])); return r[0] - d * np.sqrt(1 + ((r[1] - r[2]) / (2 * e))**2)
    sec_u0, sec_u1, sec_b = -1.86, 2.0, .60
    def bend(s, u): return (np.maximum(u - s.sec_u1, 0) - np.maximum(s.sec_u0 - u, 0)) / s.sec_b
    # ---- charts: (u, v) -> ray
    def ray(s, chart, u, v):
        z0 = np.zeros_like(u); o1 = np.ones_like(u)
        if chart == 'sec':                                                                                        # u = y (bending round the ends), v = angle
            p = s.bend(u); return (z0 + s.sec_ax[0], np.clip(u, s.sec_u0, s.sec_u1), z0 + s.sec_ax[1]), (np.cos(v) * np.cos(p), np.cos(v) * np.sin(p), np.sin(v))
        if chart == 'side': return (z0 + .25, u, v), (o1, z0, z0)                                                # u = y, v = z
        if chart == 'top': return (u, v, np.where(v > 1.2, .96, .55)), (z0, z0, o1)                                                 # u = x, v = y
        if chart == 'nose': return (.5 * np.sin(u), z0 + s.nose_y, v), (np.sin(u), -np.cos(u), z0)               # u = plan angle, v = z
        if chart == 'tail': return (.5 * np.sin(u), z0 + s.tail_y, v), (np.sin(u), np.cos(u), z0)
        if chart == 'lid': return (u, z0 + s.lid_ax[0], z0 + s.lid_ax[1]), (z0, np.cos(v), np.sin(v))            # u = x, v = angle (0 = rearwards)
        if chart == 'bon': return (u, z0 + s.bon_ax[0], z0 + s.bon_ax[1]), (z0, -np.cos(v), np.sin(v))           # u = x, v = angle (0 = forwards)
        if chart == 'front': return (u, z0 - 1.55, v), (z0, -o1, z0)                                             # u = x, v = z
        if chart == 'rear': return (u, z0 + 1.6, v), (z0, o1, z0)
        raise KeyError(chart)
    def at(s, chart, uv, it=30):
        uv = np.asarray(uv, float).reshape(-1, 2); (ox, oy, oz), (dx, dy, dz) = s.ray(chart, uv[:, 0], uv[:, 1]); a = np.zeros(len(uv)); b = np.full(len(uv), 2.4)
        for _ in range(8):
            t = (a + b) / 2; m = s.f(ox + dx * t, oy + dy * t, oz + dz * t) < 0; a = np.where(m, t, a); b = np.where(m, b, t)
        F = lambda t: s.f(ox + dx * t, oy + dy * t, oz + dz * t); fa, fb = F(a), F(b); bad = (fa >= 0) | (fb <= 0)
        for _ in range(5):
            t = np.where(bad, (a + b) / 2, (a * fb - b * fa) / np.where(fb - fa == 0, 1, fb - fa)); ft = F(t); m = ft < 0
            fb = np.where(m, np.where(m, fb * .5, fb), ft); fa = np.where(m, ft, fa * .5); a = np.where(m, t, a); b = np.where(m, b, t)
        t = np.where(np.abs(fa) < np.abs(fb), a, b); t = np.where(bad, (a + b) / 2, np.where(np.abs(ft) < 1e-7, t, (a * fb - b * fa) / np.where(fb - fa == 0, 1, fb - fa)))
        return np.stack([ox + dx * t, oy + dy * t, oz + dz * t], 1)
    def nrm(s, P, e=.0012):
        x, y, z = P[:, 0], P[:, 1], P[:, 2]; g = np.stack([s.f(x + e, y, z) - s.f(x - e, y, z), s.f(x, y + e, z) - s.f(x, y - e, z), s.f(x, y, z + e) - s.f(x, y, z - e)], 1)
        return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-12)

# ------------------------------------------------------------------ the sedan's shape
class Sedan(Shape):
    ax_f, ax_r, wheel_r, arch_r = -1.43, 1.43, .336, .376
    sec_ax = (.22, .72); nose_y, tail_y = -1.62, 1.72; lid_ax = (2.02, .80); bon_ax = (-1.3, .40)
    fl_f, fl_r, lip = .010, .010, .0
    handles = ((.055, .772), (1.035, .800)); y_deck = 2.40
    W = Sp([(-2.35, .790), (-2.1, .836), (-1.85, .872), (-1.43, .902), (-.9, .908), (-.2, .910), (.5, .914), (1.0, .918), (1.43, .920), (1.8, .906), (2.1, .878), (2.4, .835), (2.6, .795)])
    zc = Sp([(-2.35, .700), (-2.0, .742), (-1.43, .786), (-.8, .812), (0, .836), (.8, .858), (1.43, .878), (2.0, .902), (2.5, .925)])
    zl = Sp([(-2.35, .438), (-1.85, .425), (-1.43, .375), (-1.0, .328), (0, .345), (.9, .385), (1.43, .425), (2.1, .450), (2.6, .455)])
    zs = Sp([(-2.4, .17), (-1, .165), (1, .165), (2.6, .19)]); zbot = Sp([(-2.4, .130), (-1.9, .135), (-1, .145), (1, .150), (1.9, .17), (2.6, .21)])
    zh = Sp([(-2.35, .50), (-1.43, .53), (0, .58), (1.43, .63), (2.5, .66)]); zb = Sp([(-2.4, .90), (-1.4, .925), (-.8, .938), (0, .950), (1.0, .975), (1.6, .99), (2.5, 1.03)])
    i_s = Sp([(-2.4, .06), (-1.0, .072), (1.0, .072), (2.6, .07)]); m_s = Sp([(-2.4, -.35), (2.6, -.35)])
    i_l = Sp([(-2.4, .010), (-1.43, .006), (0, .008), (1.43, .006), (2.6, .012)]); m_lb = Sp([(-2.4, -.14), (-1, -.20), (1, -.22), (2.6, -.14)]); m_la = Sp([(-2.4, .05), (-1.4, .08), (0, .15), (1, .13), (1.6, .08), (2.6, .04)])
    i_h = Sp([(-2.4, .010), (-1.43, .016), (-.5, .026), (.5, .028), (1.43, .018), (2.6, .012)]); m_h = Sp([(-2.4, -.01), (0, -.015), (2.6, -.01)])
    m_cb = Sp([(-2.4, -.10), (-1.9, -.16), (-1.2, -.30), (0, -.36), (1.2, -.36), (2.0, -.30), (2.6, -.22)]); m_ca = Sp([(-2.4, .20), (-1.4, .26), (0, .30), (1.4, .30), (2.6, .30)])
    i_b = Sp([(-2.4, .10), (-1.43, .062), (-.8, .052), (0, .050), (1.0, .052), (1.6, .050), (2.5, .06)]); m_b = Sp([(-2.4, 1.2), (-1.4, .85), (-.6, .62), (1, .62), (2.5, .9)])
    # hood / deck (z over x, y)
    zt = Sp([(-2.40, .735), (-2.22, .772), (-2.05, .803), (-1.8, .846), (-1.43, .900), (-1.1, .940), (-.8, .970), (-.3, 1.0), (.6, 1.03), (1.3, 1.062), (1.7, 1.078), (2.0, 1.080), (2.25, 1.082), (2.42, 1.094), (2.52, 1.104), (2.6, 1.112)])
    cr = Sp([(-2.4, .046), (-1.8, .040), (-1.2, .038), (-.6, .042), (.2, .05), (1.2, .045), (1.8, .040), (2.6, .045)])
    xd = Sp([(-2.4, .33), (-2.1, .385), (-1.4, .50), (-.8, .585)])
    def top(s, x, y):
        d = np.maximum(x - s.xd(y), 0); hood = 1 - sstep(-.75, -.4, y)
        return s.zt(y) - s.cr(y) * (x / .72)**2.2 - hood * (.048 * d + .05 * d * d) - .5 * np.maximum(x - .78, 0)**2
    yF = Pl([(.10, -2.15), (.155, -2.215), (.195, -2.282), (.225, -2.292), (.335, -2.268), (.440, -2.298), (.56, -2.290), (.66, -2.268), (.72, -2.246), (.78, -2.218), (.86, -2.17), (.95, -2.12)])
    f_lines = (.195, .225, .335, .440)
    def front(s, x, z): return s.yF(z) + .085 * (x / .62)**2.2 + (.20 + .10 * (z - .4)) * (x / .86)**8
    def k_front(s, z): return .13 - .075 * sstep(.64, .74, z)
    yR = Pl([(.10, 2.36), (.20, 2.450), (.27, 2.505), (.455, 2.556), (.60, 2.558), (.650, 2.545), (.690, 2.512), (.725, 2.486), (.835, 2.466), (.920, 2.466), (1.065, 2.502), (1.13, 2.510), (1.25, 2.50)])
    r_lines = (.27, .455, .60, .650, .690, .835, .920)
    def rear(s, x, z): return s.yR(z) - .075 * (x / .62)**2.2 - .13 * (x / .86)**7
    def k_rear(s, z): return .10 - .060 * sstep(.90, 1.04, z)
    def k_top(s, y): return .075
    # greenhouse
    xg = Sp([(-1.2, .795), (-.8, .826), (-.2, .846), (.4, .850), (1.0, .832), (1.4, .796), (1.8, .742), (2.2, .67)])
    def gside(s, y, z):
        h = z - .955; return s.xg(y) - np.where(h > 0, .40 * h + .50 * h * h, -.7 * h)
    zr = Sp([(-.6, 1.335), (-.1, 1.408), (.2, 1.438), (.5, 1.450), (.8, 1.444), (1.1, 1.420), (1.5, 1.365)])
    def roof(s, x, y): return s.zr(y) - .050 * (x / .55)**2.0
    zw = Sp([(-1.2, .815), (-.94, .972), (-.6, 1.152), (-.2, 1.342), (.1, 1.470), (.5, 1.62)])
    def wind(s, x, y): return s.zw(y) - .125 * x * x - .022 * (x / .62)**4
    zk = Sp([(.4, 1.585), (.8, 1.492), (1.1, 1.405), (1.4, 1.300), (1.7, 1.178), (2.0, 1.040), (2.4, .83)])
    def back(s, x, y): return s.zk(y) - .10 * x * x - .03 * (x / .62)**4
    k_head, k_tail = .07, .09
    def k_rail(s, y): return .11
    def k_join(s, x, y): return .010 + .026 * np.maximum(sstep(-.62, -.15, y), sstep(.73, .80, x))

# ------------------------------------------------------------------ preview stage
def stage(backface=True):
    """Neutral outdoor light, and back faces made invisible exactly as the game's one-sided materials do."""
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = int(os.environ.get('SAMPLES', '36')); sc.cycles.use_denoising = True
    sc.cycles.transparent_max_bounces = 24; sc.cycles.max_bounces = 8
    try:
        p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'METAL'; p.get_devices()
        for d in p.devices: d.use = d.type == 'METAL'
        sc.cycles.device = 'CPU' if os.environ.get('CPU') else 'GPU'
    except Exception: pass
    if backface:
        for m in MATS.values():
            nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); o = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
            g = nt.nodes.new('ShaderNodeNewGeometry'); t = nt.nodes.new('ShaderNodeBsdfTransparent'); x = nt.nodes.new('ShaderNodeMixShader')
            nt.links.new(g.outputs['Backfacing'], x.inputs[0]); nt.links.new(b.outputs[0], x.inputs[1]); nt.links.new(t.outputs[0], x.inputs[2]); nt.links.new(x.outputs[0], o.inputs[0])
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground'); tc = nt.nodes.new('ShaderNodeTexCoord'); sp = nt.nodes.new('ShaderNodeSeparateXYZ'); cr = nt.nodes.new('ShaderNodeValToRGB')
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -1; mr.inputs[2].default_value = 1
    nt.links.new(tc.outputs['Generated'], sp.inputs[0]); nt.links.new(sp.outputs[2], mr.inputs[0]); nt.links.new(mr.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], bg.inputs[0]); nt.links.new(bg.outputs[0], out.inputs[0])
    e = cr.color_ramp.elements; e[0].position = 0; e[0].color = (.20, .19, .18, 1); e[1].position = 1; e[1].color = (.30, .46, .74, 1)
    for pos, col in ((.492, (.16, .155, .15, 1)), (.505, (.22, .22, .22, 1)), (.512, (.95, .96, .97, 1)), (.60, (.62, .74, .90, 1))):
        n = e.new(pos); n.color = col
    bg.inputs[1].default_value = .95
    gb = bmesh.new(); bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=2500); me = bpy.data.meshes.new('Ground'); gb.to_mesh(me); gb.free()
    gm = bpy.data.materials.new('groundmat'); gm.use_nodes = True; gi = gm.node_tree.nodes.get('Principled BSDF').inputs; gi['Base Color'].default_value = (.16, .158, .155, 1); gi['Roughness'].default_value = .85
    me.materials.append(gm); g = bpy.data.objects.new('Ground', me); sc.collection.objects.link(g); g.location.z = -.002
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 3.8; sun.data.angle = math.radians(1.2); sun.data.color = (1, .95, .88)
    sun.rotation_euler = V((.50, .62, -.80)).to_track_quat('-Z', 'Y').to_euler()
    for vt in ('AgX', 'Khronos PBR Neutral', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
    try: sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception: pass

def shot(name, suffix, objs, azim=-.8, elev=.24, target=None, dist=None, lens=50, size=(1100, 700), force=False):
    """azim 0 looks at the nose, positive = from the vehicle's left (+X)."""
    if VIEWS and suffix not in VIEWS and not force: return
    sc = bpy.context.scene; cs = [o.matrix_world @ V(c) for o in objs if o.type == 'MESH' for c in o.bound_box]
    lo = V([min(c[i] for c in cs) for i in range(3)]); hi = V([max(c[i] for c in cs) for i in range(3)]); ctr = V(target) if target else (lo + hi) / 2
    cd = bpy.data.cameras.new('cam'); cd.lens = lens; cd.clip_end = 6000; cd.clip_start = .01; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam)
    d = V((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev))); q = (-d).to_track_quat('-Z', 'Y'); r, u = q @ V((1, 0, 0)), q @ V((0, 1, 0))
    th = 18 / lens; tv = th * size[1] / size[0]
    if dist is None: dist = max(max(abs((c - ctr).dot(r)) / th, abs((c - ctr).dot(u)) / tv) + (c - ctr).dot(d) for c in cs) * 1.04
    cam.location = ctr + d * dist; cam.rotation_euler = q.to_euler(); sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size; sc.render.resolution_percentage = 100; sc.render.filepath = os.path.join(PREV, f'{name}_{suffix}.png')
    try: bpy.ops.render.render(write_still=True)
    except RuntimeError as ex: log('GPU render failed, using the CPU:', str(ex)[:80]); sc.cycles.device = 'CPU'; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam); log('rendered', name, suffix)

# ------------------------------------------------------------------ bmesh primitives
def Rm(x=0, y=0, z=0): return Euler((x, y, z), 'XYZ').to_matrix().to_4x4()
def T(*p): return Matrix.Translation(V(p[0] if len(p) == 1 else p))
def align(d): return V(d).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
def frame(o, x, y, z=None):
    """Matrix with columns x, y, z (orthonormalised, x kept) at o."""
    x = V(x).normalized(); y = V(y); y = (y - x * y.dot(x)).normalized(); z = x.cross(y)
    return Matrix(((x.x, y.x, z.x, o[0]), (x.y, y.y, z.y, o[1]), (x.z, y.z, z.z, o[2]), (0, 0, 0, 1)))
def bm_bevel(bm, w, seg=2, ang=20):
    bm.normal_update(); es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(ang)]
    if es and w > 0: bmesh.ops.bevel(bm, geom=es, offset=w, segments=seg, affect='EDGES', profile=.5, clamp_overlap=True)
    return bm
def bm_box(sx, sy, sz, bevel=0, seg=1):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bm.transform(Matrix.Diagonal((sx, sy, sz, 1))); return bm_bevel(bm, bevel, seg)
def bm_cyl(r0, r1, h, seg=16, caps=True, bevel=0):
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=caps, segments=seg, radius1=r0, radius2=r1, depth=h); bm.transform(T(0, 0, h / 2))
    if bevel: bmesh.ops.bevel(bm, geom=[e for e in bm.edges if all(abs(v.co.z - e.verts[0].co.z) < 1e-6 for v in e.verts)], offset=bevel, segments=2, affect='EDGES', profile=.5)
    return bm
def bm_hull(pts, bevel=0, seg=1):
    bm = bmesh.new()
    for p in pts: bm.verts.new(p)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.convex_hull(bm, input=bm.verts)
    junk = [v for v in bm.verts if not v.link_faces]
    if junk: bmesh.ops.delete(bm, geom=junk, context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm_bevel(bm, bevel, seg)
def bm_prism(poly, d0, d1, bevel=0, seg=1):
    """Extrude a 2D polygon (a, b) along Z from d0 to d1."""
    bm = bmesh.new(); a = [bm.verts.new((p[0], p[1], d0)) for p in poly]; b = [bm.verts.new((p[0], p[1], d1)) for p in poly]; n = len(poly)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm_bevel(bm, bevel, seg)
def bm_rings(rings, cap0=True, cap1=True, closed=True):
    """Skin a list of equal-length rings of points."""
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    for i in range(len(vs) - 1):
        for k in range(n if closed else n - 1): bm.faces.new([vs[i][k], vs[i][(k + 1) % n], vs[i + 1][(k + 1) % n], vs[i + 1][k]])
    if cap0: bm.faces.new(vs[0])
    if cap1: bm.faces.new(vs[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm
def circle(r, n, z=0, ry=None, a0=0): return [V((r * math.cos(a0 + 2 * PI * i / n), (ry or r) * math.sin(a0 + 2 * PI * i / n), z)) for i in range(n)]
def bm_sweep(pts, prof, up=None, caps=True, closed_prof=True, closed_path=False, scales=None):
    """Sweep a 2D profile (a, b) along a polyline; a = side direction, b = up direction (up: vector or list of vectors)."""
    pts = [V(p) for p in pts]; n = len(pts); rings = []
    for i in range(n):
        if closed_path: d = ((pts[(i + 1) % n] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()).normalized()
        else: d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
        u = V(up[i] if isinstance(up, (list, tuple)) and len(up) == n and hasattr(up[0], '__len__') else (up if up is not None else d.orthogonal()))
        u = (u - d * u.dot(d)).normalized(); s = d.cross(u); k = scales[i] if scales else 1.0; m = 1.0
        if 0 < i < n - 1 or closed_path:
            c = (pts[i] - pts[i - 1]).normalized().dot((pts[(i + 1) % n] - pts[i]).normalized()); m = 1 / max(math.sqrt(max((1 + c) / 2, .01)), .5)
        rings.append([pts[i] + s * (a * k * m) + u * (b * k) for a, b in prof])
    if closed_path: rings.append(rings[0])
    return bm_rings(rings, caps and not closed_path, caps and not closed_path, closed_prof)
def bm_tube(pts, r, seg=8, caps=True):
    pts = [V(p) for p in pts]; n = len(pts); rings = []; up = None
    for i in range(n):
        d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
        if up is None: up = d.orthogonal().normalized()
        up = (up - d * up.dot(d)).normalized(); s = d.cross(up); rr = r[i] if isinstance(r, (list, tuple)) else r
        rings.append([pts[i] + (up * math.cos(2 * PI * k / seg) + s * math.sin(2 * PI * k / seg)) * rr for k in range(seg)])
    return bm_rings(rings, caps, caps)
def bm_lathe(prof, seg=24, closed=False):
    """Revolve (z, r) points about Z. Outside is on the left of the profile direction (z right, r up)."""
    rings = [[V((r * math.cos(2 * PI * k / seg), r * math.sin(2 * PI * k / seg), z)) for k in range(seg)] for z, r in prof]
    if closed: rings.append(rings[0])
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]
    for i in range(len(vs) - 1):
        for k in range(seg): bm.faces.new((vs[i][k], vs[i + 1][k], vs[i + 1][(k + 1) % seg], vs[i][(k + 1) % seg]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    for f in bm.faces: f.normal_update()
    bm.normal_update(); w = 0.0
    for f in bm.faces:
        c = f.calc_center_median(); rad = V((c.x, c.y, 0)); i = min(range(len(rings) - 1), key=lambda i: abs((rings[i][0].z + rings[i + 1][0].z) / 2 - c.z) + abs((rings[i][0].x + rings[i + 1][0].x) / 2 - rad.length))
        dz, dr = rings[i + 1][0].z - rings[i][0].z, rings[i + 1][0].x - rings[i][0].x
        w += (V((0, 0, -dr)) + (rad.normalized() * dz if rad.length > 1e-6 else V((0, 0, 0)))).dot(f.normal) * f.calc_area()
    if w < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm
def bm_torus(Rr, r, seg=32, sides=8):
    rings = [[V((math.cos(a) * (Rr + r * math.cos(b)), math.sin(a) * (Rr + r * math.cos(b)), r * math.sin(b))) for b in [2 * PI * j / sides for j in range(sides)]] for a in [2 * PI * i / seg for i in range(seg)]]
    rings.append(rings[0]); return bm_rings(rings, False, False)
def rpoly(pts, r, seg=4):
    """2D polygon with rounded corners (r may be a list, one radius per corner)."""
    out = []; n = len(pts)
    for i in range(n):
        p, a, b = (np.asarray(q, float) for q in (pts[i], pts[i - 1], pts[(i + 1) % n])); la, lb = np.linalg.norm(a - p), np.linalg.norm(b - p); u, w = (a - p) / la, (b - p) / lb
        rr = r[i] if isinstance(r, (list, tuple)) else r; ang = math.acos(clamp(float(u @ w), -1, 1)); d = min(rr / max(math.tan(ang / 2), 1e-3), la * .48, lb * .48)
        if rr <= 0 or d < 1e-4 or ang > 3.05: out.append((p[0], p[1])); continue
        for k in range(seg + 1):
            t = k / seg; q = (p + u * d) * (1 - t)**2 + p * 2 * t * (1 - t) + (p + w * d) * t * t; out.append((q[0], q[1]))
    return out

AXES = {'X': Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Y': Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Z': Matrix.Identity(4)}
class Kit:
    """Collects parts (world coordinates) as arrays: vertices, faces, materials, optional analytic normals and UVs."""
    def __init__(k): k.P, k.F, k.M, k.N, k.U, k.n = [], [], [], [], {}, 0
    def arr(k, P, F, mat, N=None, uv=None, sym=False):
        """P (n, 3), F list of index tuples, N per-vertex normals or None, uv per-vertex."""
        P = np.asarray(P, float)
        for m in range(2 if sym else 1):
            if m: P = P * (-1, 1, 1); N = None if N is None else N * (-1, 1, 1); F = [tuple(reversed(f)) for f in F]
            b = k.n; fb = len(k.F); k.P.append(P); k.n += len(P); mi = MI(mat) if isinstance(mat, str) else None
            for i, f in enumerate(F):
                k.F.append(tuple(int(q) + b for q in f)); k.M.append(mi if mi is not None else mat[i]); k.N.append(None if N is None else [N[q] for q in f])
                if uv is not None: k.U[fb + i] = [uv[q] for q in f]
    def add(k, bm, mat=None, M=None, sym=False):
        if M is not None:
            bm.transform(M)
            if M.determinant() < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.verts.index_update(); P = np.array([v.co[:] for v in bm.verts]).reshape(-1, 3); F = [tuple(v.index for v in f.verts) for f in bm.faces]; m = mat if mat else [f.material_index for f in bm.faces]; bm.free()
        if len(F): k.arr(P, F, m, None, None, sym)
    def merge(k, o, M=None):
        b = k.n; fb = len(k.F); P = np.concatenate(o.P) if o.P else np.zeros((0, 3)); fl = False; Nr = None
        if M is not None:
            A = np.array(M); P = P @ A[:3, :3].T + A[:3, 3]; fl = np.linalg.det(A[:3, :3]) < 0; Nr = A[:3, :3]
        k.P.append(P); k.n += len(P)
        for i, f in enumerate(o.F):
            g = tuple(q + b for q in f); nn = o.N[i]
            if nn is not None and Nr is not None: nn = [Nr @ np.asarray(q) for q in nn]
            if fl: g = g[::-1]; nn = nn[::-1] if nn is not None else None
            k.F.append(g); k.M.append(o.M[i]); k.N.append(nn)
            if i in o.U: k.U[fb + i] = o.U[i][::-1] if fl else o.U[i]
    def box(k, mat, size, pos, bevel=0, rot=None, sym=False, seg=1): k.add(bm_box(*size, bevel, seg), mat, T(pos) @ (Rm(*rot) if rot else Matrix.Identity(4)), sym)
    def cyl(k, mat, p0, p1, r0, r1=None, seg=12, sym=False, bevel=0, caps=True):
        d = V(p1) - V(p0); k.add(bm_cyl(r0, r0 if r1 is None else r1, d.length, seg, caps, bevel), mat, T(p0) @ align(d), sym)
    def tube(k, mat, pts, r, seg=8, sym=False): k.add(bm_tube(pts, r, seg), mat, None, sym)
    def hull(k, mat, pts, bevel=0, sym=False, seg=1): k.add(bm_hull(pts, bevel, seg), mat, None, sym)
    def prism(k, mat, poly, d0, d1, axis='X', bevel=0, sym=False, seg=1, M=None):
        if axis == 'Y': d0, d1 = -d1, -d0
        k.add(bm_prism(poly, d0, d1, bevel, seg), mat, (M or Matrix.Identity(4)) @ AXES[axis], sym)
    def lathe(k, mat, prof, M=None, seg=24, closed=False, sym=False): k.add(bm_lathe(prof, seg, closed), mat, M, sym)
    def torus(k, mat, Rr, r, M=None, seg=32, sides=8, sym=False): k.add(bm_torus(Rr, r, seg, sides), mat, M, sym)
    def sphere(k, mat, r, pos, scale=(1, 1, 1), u=16, v=10, sym=False):
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r); k.add(bm, mat, T(pos) @ Matrix.Diagonal((*scale, 1)), sym)
    def sweep(k, mat, pts, prof, up=None, sym=False, **kw): k.add(bm_sweep(pts, prof, up, **kw), mat, None, sym)
    def quad(k, mat, a, b, c, d, sym=False, uv=False): k.arr([a, b, c, d], [(0, 1, 2, 3)], mat, None, [(0, 0), (1, 0), (1, 1), (0, 1)] if uv else None, sym)
    @property
    def tris(k): return sum(len(f) - 2 for f in k.F)

def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me; me.name = ob.name
    if old.users == 0: bpy.data.meshes.remove(old)
def finish(k, name, pivot=(0, 0, 0), sharp=34, parent=None):
    """Kit -> object with its origin at pivot (world): weighted normals, analytic normals on the skin panels."""
    P = np.concatenate(k.P) - np.array(pivot); me = bpy.data.meshes.new(name); me.from_pydata(P.tolist(), [], k.F)
    me.polygons.foreach_set('material_index', k.M); me.polygons.foreach_set('use_smooth', [True] * len(k.F))
    for n in MAT_ORDER: me.materials.append(MATS[n])
    if k.U:
        uv = me.uv_layers.new(name='UVMap')
        for pi, u in k.U.items():
            for li, c in zip(me.polygons[pi].loop_indices, u): uv.data[li].uv = c
    me.update(); me.set_sharp_from_angle(angle=math.radians(sharp)); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob); me = ob.data
    me.corner_normals.foreach_get('vector', (buf := np.empty(len(me.loops) * 3))); cn = buf.reshape(-1, 3)
    for p, nn in zip(me.polygons, k.N):
        if nn is not None: cn[p.loop_start:p.loop_start + p.loop_total] = nn
    cn /= np.maximum(np.linalg.norm(cn, axis=1, keepdims=True), 1e-9); me.normals_split_custom_set(cn.tolist()); prune(ob); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = V(pivot) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return ob
def prune(ob):
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]; mp = {o: n for n, o in enumerate(used)}; idx = [mp[p.material_index] for p in me.polygons]
    me.materials.clear()
    for m in keep: me.materials.append(m)
    me.polygons.foreach_set('material_index', idx)
def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e); e.empty_display_size = .2; e.location = V(loc)
    if parent: e.parent = parent
    bpy.context.view_layer.update(); return e
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

# ------------------------------------------------------------------ panels on the field
SCALE = {'sec': (1, .72), 'side': (1, 1), 'top': (1, 1), 'nose': (.92, 1), 'tail': (.92, 1), 'lid': (1, .45), 'bon': (1, .9), 'front': (1, 1), 'rear': (1, 1)}
def in_poly(pts, poly):
    x, y = pts[:, 0], pts[:, 1]; r = np.zeros(len(pts), bool); a = poly; b = np.roll(poly, -1, axis=0)
    for (x0, y0), (x1, y1) in zip(a, b):
        if y0 == y1: continue
        c = (y0 > y) != (y1 > y); r ^= c & (x < (x1 - x0) * (y - y0) / (y1 - y0) + x0)
    return r
def seg_dist(pts, A, B):
    """Smallest distance of each point to any segment A->B."""
    out = np.full(len(pts), 9.9)
    for k in range(0, len(A), 64):
        a, b = A[k:k + 64], B[k:k + 64]; d = b - a; L = np.maximum((d * d).sum(1), 1e-14); t = np.clip(((pts[:, None, :] - a[None]) * d[None]).sum(2) / L, 0, 1)
        out = np.minimum(out, np.linalg.norm(pts[:, None, :] - (a[None] + t[..., None] * d[None]), axis=2).min(1))
    return out
def resample(pts, step, closed=False):
    """Keep every vertex, add points so no segment is longer than step (number or per-axis metric already applied)."""
    p = [np.asarray(q, float) for q in pts]; out = []; n = len(p)
    for i in range(n if closed else n - 1):
        a, b = p[i], p[(i + 1) % n]; k = max(1, int(math.ceil(np.linalg.norm(b - a) / step - 1e-6))); out += [a + (b - a) * j / k for j in range(k)]
    if not closed: out.append(p[-1])
    return np.array(out)
def norm(a): return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-12)

def proj(sh, chart, P):
    """3D points -> chart coordinates."""
    P = np.asarray(P, float).reshape(-1, 3); x, y, z = P.T
    if chart == 'sec':
        dx = x - sh.sec_ax[0]; d0, d1 = y - sh.sec_u0, y - sh.sec_u1; u = np.where(y > sh.sec_u1, sh.sec_u1 + sh.sec_b * np.arctan2(d1, dx), np.where(y < sh.sec_u0, sh.sec_u0 + sh.sec_b * np.arctan2(d0, dx), y))
        h = np.where(y > sh.sec_u1, np.sign(dx + 1e-9) * np.hypot(dx, d1), np.where(y < sh.sec_u0, np.sign(dx + 1e-9) * np.hypot(dx, d0), dx)); return np.stack([u, np.arctan2(z - sh.sec_ax[1], h)], 1)
    if chart == 'side': return np.stack([y, z], 1)
    if chart == 'top': return np.stack([x, y], 1)
    if chart in ('front', 'rear'): return np.stack([x, z], 1)
    if chart == 'lid': return np.stack([x, np.arctan2(z - sh.lid_ax[1], y - sh.lid_ax[0])], 1)
    if chart == 'bon': return np.stack([x, np.arctan2(z - sh.bon_ax[1], sh.bon_ax[0] - y)], 1)
    y0 = sh.nose_y if chart == 'nose' else sh.tail_y; q = (y0 - y) if chart == 'nose' else (y - y0)      # x = .5 sin a + t sin a, q = t cos a
    lo, hi = np.full(len(P), -2.4), np.full(len(P), 2.4)
    for _ in range(44):
        m = (lo + hi) / 2; g = (np.sin(m) * (q - 0) - np.cos(m) * (x - .5 * np.sin(m))); below = g < 0; lo = np.where(below, m, lo); hi = np.where(below, hi, m)
    return np.stack([(lo + hi) / 2, z], 1)
def lift(sh, view, pts):
    """View points -> 3D on the skin. view: side (y, z), top (x, y), front / rear (x, z)."""
    return sh.at(view, np.asarray(pts, float).reshape(-1, 2))
def tags3(sh, pts):
    """Tagged points -> 3D, one batched evaluation per view."""
    VW = {'s': 'side', 't': 'top', 'f': 'front', 'r': 'rear'}; P = np.zeros((len(pts), 3)); g = {}
    for i, q in enumerate(pts):
        if q[0] == 'p': P[i] = q[1:4]
        elif q[0] in VW: g.setdefault(q[0], []).append(i)
    for t, ix in g.items(): P[ix] = lift(sh, VW[t], [pts[i][1:3] for i in ix])
    return P, None
def ol(sh, chart, pts, step=.045, closed=True, r=0, seg=4):
    """Outline in chart coordinates from tagged points: ('s', y, z), ('t', x, y), ('f', x, z), ('r', x, z), ('c', u, v) or ('p', x, y, z)."""
    sc = np.array(SCALE[chart]); P, isc = tags3(sh, pts); out = proj(sh, chart, P)
    for i, q in enumerate(pts):
        if q[0] == 'c': out[i] = q[1:3]
    out = out * sc
    if r: out = np.array(rpoly(out, r, seg))
    return resample(out, step, closed) / sc
def offs(sh, chart, uv, d):
    """Move a closed chart outline by d metres along the surface, outwards (+) or inwards (-)."""
    P = sh.at(chart, uv); N = sh.nrm(P); t = norm(np.roll(P, -1, 0) - np.roll(P, 1, 0)); b = norm(np.cross(t, N)); sc = np.array(SCALE[chart])
    a = proj(sh, chart, P + b * .004); ins = in_poly(a * sc, uv * sc).mean()
    if ins > .5: b = -b
    e0 = norm(P - np.roll(P, 1, 0)); e1 = norm(np.roll(P, -1, 0) - P); c = np.clip((e0 * e1).sum(1), -1, 1); m = 1 / np.maximum(np.sqrt((1 + c) / 2), .6)
    return proj(sh, chart, P + b * (d * m)[:, None])
def region(sh, chart, outer, holes=(), feats=(), grid=None, clear=.016, extra=()):
    """Constrained triangulation -> (uv, triangles). outer / holes: closed chart outlines; feats: open polylines kept as edges; grid: interior points."""
    sc = np.array(SCALE[chart]); outs = [np.asarray(o, float) * sc for o in (outer if isinstance(outer, list) else [outer])]; hs = [np.asarray(h, float) * sc for h in holes]; fs = [np.asarray(f, float) * sc for f in feats]
    pts, edges = [], []; b = 0; A, B = [], []
    for L, cl in [(o, 1) for o in outs] + [(h, 1) for h in hs] + [(f, 0) for f in fs]:
        n = len(L); pts.append(L); e = [(b + i, b + (i + 1) % n) for i in range(n if cl else n - 1)]; edges += e; b += n
        A.append(L if cl else L[:-1]); B.append(np.roll(L, -1, 0) if cl else L[1:])
    if grid is not None and len(grid):
        g = np.asarray(grid, float) * sc; m = np.zeros(len(g), bool)
        for o in outs: m |= in_poly(g, o)
        for h in hs: m &= ~in_poly(g, h)
        g = g[m]
        if len(g):
            g = g[seg_dist(g, np.concatenate(A), np.concatenate(B)) > clear]; pts.append(g)
    for g in extra:
        g = np.asarray(g, float) * sc; m = np.zeros(len(g), bool)
        for o in outs: m |= in_poly(g, o)
        for h in hs: m &= ~in_poly(g, h)
        g = g[m]
        if len(g): pts.append(g[seg_dist(g, np.concatenate(A), np.concatenate(B)) > .0085])
    allp = np.concatenate(pts); r = delaunay_2d_cdt([V((p[0], p[1])) for p in allp], edges, [], 0, 1e-6, True); vs = np.array([v[:] for v in r[0]]); tr = np.array([f for f in r[2]], int)
    c = vs[tr].mean(1); m = np.zeros(len(c), bool)
    for o in outs: m |= in_poly(c, o)
    for h in hs: m &= ~in_poly(c, h)
    d1, d2 = vs[tr[:, 1]] - vs[tr[:, 0]], vs[tr[:, 2]] - vs[tr[:, 0]]; m &= np.abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]) > 1e-13
    tr = tr[m]; used = np.unique(tr); mp = np.full(len(vs), -1); mp[used] = np.arange(len(used)); return vs[used] / sc, mp[tr]
def orient(P, N, tr):
    fn = np.cross(P[tr[:, 1]] - P[tr[:, 0]], P[tr[:, 2]] - P[tr[:, 0]]); w = (fn * (N[tr[:, 0]] + N[tr[:, 1]] + N[tr[:, 2]])).sum(1); tr = tr.copy(); bad = w < 0; tr[bad] = tr[bad][:, ::-1]; return tr
def loops_of(tr):
    """Boundary loops of an oriented triangulation (interior on the left)."""
    E = {}
    for a, b, c in tr.tolist():
        for p, q in ((a, b), (b, c), (c, a)): E[(p, q)] = 1
    nx = {}
    for p, q in E:
        if (q, p) not in E: nx.setdefault(p, []).append(q)
    out = []
    while nx:
        s = next(iter(nx)); L = [s]; c = nx[s].pop()
        if not nx[s]: del nx[s]
        while c != s and c in nx:
            L.append(c); q = nx[c].pop()
            if not nx[c]: del nx[c]
            c = q
        out.append(np.array(L))
    return [L for L in out if len(L) > 2]
class Panel:
    """Triangulated skin panel: P, N, tr, loops."""
    def __init__(s, sh, chart, outer, holes=(), feats=(), grid=None, clear=.016, off=0.0):
        s.sh, s.chart = sh, chart; ex = []
        if grid is not None and len(grid):
            for o in (outer if isinstance(outer, list) else [outer]): ex.append(offs(sh, chart, o, -.0125))
            for h in holes: ex.append(offs(sh, chart, h, .0125))
        s.uv, tr = region(sh, chart, outer, holes, feats, grid, clear, ex); s.P = sh.at(chart, s.uv); s.N = sh.nrm(s.P)
        if off: s.P = s.P - s.N * off
        s.tr = orient(s.P, s.N, tr); s.loops = [L for L in loops_of(s.tr) if np.linalg.norm(s.P[L] - np.roll(s.P[L], 1, 0), axis=1).sum() > .06]
    def emit(s, k, mat, sym=False, sel=None, flip=False):
        tr = s.tr if sel is None else s.tr[sel]; m = mat if isinstance(mat, str) else ([MI(q) for q in mat] if sel is None else mat)
        if flip: k.arr(s.P, [tuple(t[::-1]) for t in tr], m, -s.N, None, sym)
        else: k.arr(s.P, [tuple(t) for t in tr], m, s.N, None, sym)
    def ctr(s): return s.P[s.tr].mean(1)
    def edge(s, k, mat, L, r=.0022, depth=.02, sym=False, dirn=None):
        """Rolled hem + wall along loop L. Returns the bottom ring points (and the wall direction)."""
        P, N = s.P[L], s.N[L]; t = norm(np.roll(P, -1, 0) - np.roll(P, 1, 0)); b = norm(np.cross(t, N)); n = len(L)
        d = -N if dirn is None else np.broadcast_to(np.asarray(dirn, float), N.shape); r1 = P + b * r - N * r; r2 = r1 + d * (np.asarray(depth, float).reshape(-1, 1) if np.ndim(depth) else depth)
        Q = np.concatenate([P, r1, r1, r2]); nn = np.concatenate([N, b, b, b]); F = []
        for i in range(n):
            j = (i + 1) % n; F += [(i, n + i, n + j, j), (2 * n + i, 3 * n + i, 3 * n + j, 2 * n + j)]
        m = mat if isinstance(mat, (tuple, list)) else (mat, mat)
        k.arr(Q, F, [MI(m[0]), MI(m[1])] * n, nn, None, sym); return r2, d, b
def wall(k, mat, A, B, sym=False, closed=True, flip=False):
    """Quad strip between two point rings (outside = right of A's direction seen from B side)."""
    n = len(A); F = []
    for i in range(n if closed else n - 1):
        j = (i + 1) % n; q = (i, n + i, n + j, j); F.append(q[::-1] if flip else q)
    k.arr(np.concatenate([A, B]), F, mat, None, None, sym)
def fill3(k, mat, ring, n, sym=False, flip=False, holes=()):
    """Flat-ish cap of a 3D ring, triangulated in the plane perpendicular to n."""
    n = np.asarray(n, float); n = n / np.linalg.norm(n); a = np.cross(n, (0, 0, 1.0)); a = a if np.linalg.norm(a) > .1 else np.cross(n, (0, 1.0, 0)); a = norm(a); b = np.cross(n, a); ring = np.asarray(ring)
    R = [ring] + [np.asarray(h) for h in holes]; P = np.concatenate(R); p2 = np.stack([P @ a, P @ b], 1); ed = []; o = 0
    for q in R: ed += [(o + i, o + (i + 1) % len(q)) for i in range(len(q))]; o += len(q)
    r = delaunay_2d_cdt([V(q) for q in p2], ed, [], 0, 1e-7, True); vs = np.array([v[:] for v in r[0]]); tr = np.array(r[2], int); c = vs[tr].mean(1); o = len(ring); m = in_poly(c, p2[:o])
    for h in holes: m &= ~in_poly(c, p2[o:o + len(h)]); o += len(h)
    tr = tr[m]; Q = np.array([P[g[0]] if g else P[np.argmin(((p2 - v)**2).sum(1))] for v, g in zip(vs, r[3])]); fn = np.cross(Q[tr[:, 1]] - Q[tr[:, 0]], Q[tr[:, 2]] - Q[tr[:, 0]]) @ n; s = -1 if flip else 1
    k.arr(Q, [tuple(t) if f * s > 0 else tuple(t[::-1]) for t, f in zip(tr, fn)], mat, None, None, sym)

# ------------------------------------------------------------------ car assembly: outer skin
GAP, RH = .0044, .0021                      # half gap to the hem line, hem radius (visible gap = 2 * (GAP - RH) = 4.6 mm)
def arc(y, z, r, a0, a1, n): return [('s', y + r * math.cos(math.radians(lerp(a0, a1, i / (n - 1)))), z + r * math.sin(math.radians(lerp(a0, a1, i / (n - 1))))) for i in range(n)]
def curve_pts(tag, fn, a, b, n): return [(tag, *fn(lerp(a, b, i / (n - 1)))) for i in range(n)]

class Car:
    """Builds one car into kits; subclasses give the panel lines."""
    kind = 'sedan'
    def __init__(c):
        c.sh = c.shape(); c.k = {}; c.glass = {}; c.hinge = {}
        for n in ('Body', 'Hood', 'Trunk', 'Bumper_F', 'Bumper_R', 'Door_F', 'Door_R', 'Glass_F', 'Glass_R', 'Glass_Windshield', 'Glass_Rear'): c.k[n] = Kit()
        c.lines()
    phis = np.concatenate([-np.arange(1.52, .66, -.043), np.linspace(-.60, .60, 13), np.arange(.66, 1.53, .043)])
    # ---- feature lines shared by the panels (as chart polylines)
    def rows(c, ys):
        """Body side feature rows for tessellation: list of side-view polylines (y, z)."""
        sh = c.sh; y = np.array(ys); zs, zl, zh, zc, zb = sh.zs(y), sh.zl(y), sh.zh(y), sh.zc(y), sh.zb(y); e = .005; out = []
        for z, hard in ((zs * 0 + .200, 0), (lerp(zs, zl, .5), 0), (zl - e, 1), (zl + e, 1), (lerp(zl, zh, .33), 0), (lerp(zl, zh, .72), 0), (lerp(zh, zc, .12), 0), (lerp(zh, zc, .5), 0), (lerp(zh, zc, .8), 0), (zc - e, 1), (zc + e, 1), ): out.append((np.stack([y, z], 1), hard))
        return out
    def sec_grid(c, ys, upper=True):
        """Tessellation for the 'sec' chart: crease polylines (feats) and grid points."""
        sh = c.sh; feats, grid = [], []
        for ln, hard in c.rows(ys):
            uv = proj(sh, 'sec', lift(sh, 'side', ln)); (feats if hard else grid).append(uv)
        if upper:
            y = np.array(ys); lo = proj(sh, 'sec', lift(sh, 'side', np.stack([y, sh.zc(y) + .04], 1)))[:, 1]
            y = np.concatenate([np.arange(ys[0], -1.0, .08), np.arange(-1.0, -.35, .036), np.arange(-.35, 1.9, .08), np.arange(1.9, sh.y_deck, .028)]); cx, cz = sh.crest(y); P0 = np.stack([cx, y, cz], 1); zc = sh.zc(y)
            for e in (-.09, -.060, -.040, -.026, -.016, -.007, .003, .013, .024, .038, .055, .08):
                q = P0 + (np.array([0, 0, 1.0]) * e if e < 0 else np.array([-1.0, 0, 0]) * e); keep = q[:, 2] > zc + .012; feats.append(proj(sh, 'sec', c.snap(q[keep])[0]))
            yy = np.arange(c.yj0, c.yj1, .06); jx, jz = sh.joint(yy); P0 = np.stack([jx, yy, jz], 1)
            for e in (-.034, -.022, -.013, -.006, .0, .006, .013, .022, .034): feats.append(proj(sh, 'sec', c.snap(P0 + (np.array([0, 0, 1.0]) * e if e > 0 else np.array([-1.0, 0, 0]) * e))[0]))
            y = np.array(ys)
            for k in range(1, 30): grid.append(np.stack([y, lerp(lo, PI / 2, k / 30)], 1))
        return feats, np.concatenate(grid)
    def tail_edge(c, xs):
        """Points across the edge where the deck meets the tail, for tessellation (3D)."""
        sh = c.sh; x = np.abs(np.asarray(xs, float)); y = sh.rear(x, np.full_like(x, 1.05))
        for _ in range(12): z = sh.top(x, y); y = sh.rear(x, z)
        out = []
        for a, b in ((.0, .0), (.010, 0), (.020, 0), (.032, 0), (.050, 0), (.08, 0), (0, .010), (0, .020), (0, .032), (0, .050), (0, .075)): out.append(c.snap(np.stack([np.asarray(xs, float), y - a, z - b], 1))[0])
        return out
    def corner_pts(c):
        sh = c.sh; out = []
        for u0, u1 in ((sh.sec_u1 + .02, sh.sec_u1 + .62), (sh.sec_u0 - .50, sh.sec_u0 - .02)): out.append(np.array([(u, v) for u in np.arange(u0, u1, .030) for v in (np.arange(-.10, .76, .026) if u0 > 0 else np.arange(-.10, .40, .045))]))
        return out
    def cup_pts(c):
        sh = c.sh; out = []
        for yc, zc in sh.handles:
            for r, n in ((.25, 8), (.42, 14), (.56, 18), (.68, 22), (.80, 24), (.92, 26), (1.05, 26), (1.22, 22)): out.append(proj(sh, 'sec', lift(sh, 'side', [(yc + .012 + .098 * r * math.cos(a), zc + .036 * r * math.sin(a)) for a in np.linspace(0, 2 * PI, n, endpoint=False)])))
        return out
    def no_cup(c, g):
        """Drop grid points inside the handle cups (the cup rings replace them)."""
        P = c.sh.at('sec', g); m = np.ones(len(g), bool)
        for yc, zc in c.sh.handles: m &= ((P[:, 1] - yc - .012) / (.098 * 1.32))**2 + ((P[:, 2] - zc) / (.036 * 1.42))**2 > 1
        return g[m]
    def arch_rings(c, rr):
        sh = c.sh; out = []
        for ya in (sh.ax_f, sh.ax_r):
            for r in rr: out.append(np.array([(ya + r * math.cos(a), sh.wheel_r + r * math.sin(a)) for a in np.linspace(math.radians(-12), math.radians(192), 30)]))
        return out

# ------------------------------------------------------------------ wheels (axle along X, outer face +X)
def loft(k, rings, mats, cap0=None, cap1=None, sym=False, closed=True, M=None):
    """Skin rings (equal point counts); mats: one name or one per segment; caps: material names or None. Oriented by signed volume."""
    R_ = [np.asarray([tuple(p) for p in r], float) for r in rings]; n = len(R_[0]); P = np.concatenate(R_); F, m = [], []; seg = n if closed else n - 1
    for i in range(len(R_) - 1):
        for t in range(seg): F.append((i * n + t, i * n + (t + 1) % n, (i + 1) * n + (t + 1) % n, (i + 1) * n + t)); m.append(mats if isinstance(mats, str) else mats[t % len(mats)])
    G = list(F)
    if cap0: F.append(tuple(range(n))[::-1]); m.append(cap0)
    if cap1: b = (len(R_) - 1) * n; F.append(tuple(range(b, b + n))); m.append(cap1)
    c = P.mean(0); vol = sum(np.dot(P[f[0]] - c, np.cross(P[f[j]] - c, P[f[j + 1]] - c)) for f in (F if cap0 or cap1 or closed else G) for j in range(1, len(f) - 1))
    if vol < 0: F = [f[::-1] for f in F]
    # drop degenerate quads
    out, om = [], []
    for f, q in zip(F, m):
        g = [f[0]]
        for a in f[1:]:
            if np.linalg.norm(P[a] - P[g[-1]]) > 1e-6: g.append(a)
        if len(g) > 2 and np.linalg.norm(P[g[0]] - P[g[-1]]) < 1e-6: g.pop()
        if len(g) > 2: out.append(tuple(g)); om.append(MI(q))
    if M is not None: A = np.array(M); P = P @ A[:3, :3].T + A[:3, 3]
    k.arr(P, out, om, None, None, sym)
WX = AXES['X']
def make_wheel(R, rim, w, style, lod=False):
    """R tyre radius, rim = bead radius, w = section width."""
    k = Kit(); hw = w / 2; tr = hw * .86; sg = 20 if lod else 64; sh_ = R - rim
    if lod:
        k.lathe('Rubber', [(-hw * .86, rim), (-hw, rim + sh_ * .5), (-tr, R - .004), (tr, R - .004), (hw, rim + sh_ * .5), (hw * .86, rim)], WX, sg)
        k.lathe('Rim', [(hw * .86, rim + .012), (hw * .80, rim - .004), (hw * .55, rim - .02)], WX, sg); k.lathe('Trim', [(hw * .30, rim - .018), (hw * .30, 0)], WX, sg); n = 10 if style != 'steel' else 0
        for i in range(n):
            a = 2 * PI * i / n; d = V((math.cos(a), math.sin(a), 0)); t = V((-d.y, d.x, 0)); z0, z1 = hw * .62, hw * .74; P = [d * .03 + t * .022 + V((0, 0, z0)), d * .03 - t * .022 + V((0, 0, z0)), d * (rim - .01) - t * .014 + V((0, 0, z1)), d * (rim - .01) + t * .014 + V((0, 0, z1))]; k.add(bm_from([p[:] for p in P], [(0, 1, 2, 3)]), 'Rim', WX)
        if style == 'steel': k.lathe('Trim', [(hw * .62, rim - .02), (hw * .70, .13), (hw * .55, .08), (hw * .55, 0)], WX, sg)
        k.lathe('Chrome', [(hw * .66, .045), (hw * .70, .04), (hw * .70, 0)], WX, 10); return k
    gr = []
    for g in (-.60, -.21, .21, .60): gr.append(g * tr)
    prof = [(-hw * .80, rim - .004), (-hw * .87, rim + .006), (-hw * .955, rim + sh_ * .22), (-hw * .965, rim + sh_ * .26), (-hw * .995, rim + sh_ * .46), (-hw * 1.0, rim + sh_ * .50), (-hw * .985, rim + sh_ * .66), (-hw * .95, rim + sh_ * .80), (-tr - .004, R - .0125)]
    crown = lambda z: R - .0045 * (z / tr)**2
    tread = [(-tr + .010, crown(tr) - .0)]
    for g in gr: tread += [(g - .0055, crown(g)), (g - .0040, crown(g) - .007), (g + .0040, crown(g) - .007), (g + .0055, crown(g))]
    tread += [(tr - .010, crown(tr) - .0)]
    k.lathe('Rubber', prof + [(-tr + .002, R - .0105)] + tread + [(tr - .002, R - .0105)] + [(-z, r) for z, r in prof[::-1]], WX, sg)
    # sidewall ridges, shoulder blocks
    for zz in (hw * .972,):
        for f0 in (.33, .40): k.lathe('Rubber', [(hw * (.955 + .04 * f0) + .0005, rim + sh_ * f0 - .002), (hw * (.955 + .04 * f0) + .0025, rim + sh_ * f0), (hw * (.955 + .04 * f0) + .0005, rim + sh_ * f0 + .002)][::-1], WX, 48)
    nb = 52
    for s in (-1, 1):
        for i in range(nb):
            a0 = 2 * PI * (i + (.25 if s > 0 else 0)) / nb; a1 = a0 + 2 * PI / nb * .74; q = lambda a, r, z: V((r * math.cos(a), r * math.sin(a), z)); sk = s * .012
            P = [q(a0, R - .0062, s * (tr - .012)), q(a1, R - .0062, s * (tr - .012)), q(a1 + sk, R - .0125, s * (tr + .0045)), q(a0 + sk, R - .0125, s * (tr + .0045)), q(a0 + .004, R - .0030, s * (tr - .012)), q(a1 - .004, R - .0030, s * (tr - .012)), q(a1 + sk - .004, R - .0088, s * (tr + .0020)), q(a0 + sk + .004, R - .0088, s * (tr + .0020))]
            F = [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
            if s < 0: F = [f[::-1] for f in F]
            k.add(bm_from([p[:] for p in P], F, (0, 0, 0)), 'Rubber', WX)
    # rim barrel and lips
    z1 = hw * .83; k.lathe('Rim', [(-z1, rim + .010), (-z1 - .004, rim + .004), (-z1 - .002, rim - .006), (-z1 + .02, rim - .016), (-.01, rim - .034), (z1 - .035, rim - .026), (z1 - .014, rim - .016), (z1 - .004, rim - .0115), (z1 + .003, rim - .006), (z1 + .006, rim + .004), (z1 + .002, rim + .012), (z1 - .006, rim + .012)][::-1], WX, 56)
    zf = z1 - .006; zh = z1 - .032; rr = rim - .011
    if style == 'steel':
        n = 40; k.lathe('Trim', [(zf - .012, rr + .002), (zf - .020, rr - .012), (zf - .026, rr - .030), (zf - .006, .150), (zf - .002, .132), (zf - .016, .108), (zf - .030, .092), (zf - .030, 0)], WX, n)
        for i in range(12):
            a = 2 * PI * i / 12; M = WX @ T(.178 * math.cos(a), .178 * math.sin(a), zf - .0165) @ Rm(0, 0, a) @ Rm(0, .55, 0); k.add(bm_cyl(.0165, .0165, .004, 14), 'Carbon', M @ Matrix.Diagonal((.75, 1.2, 1, 1)))
        k.lathe('Chrome', [(zf - .030, .088), (zf - .004, .084), (zf + .006, .070), (zf + .010, .035), (zf + .010, 0)], WX, 28)
        for i in range(5):
            a = 2 * PI * (i + .5) / 5; k.add(bm_cyl(.0105, .0090, .018, 6), 'Chrome', WX @ T(.113 * math.cos(a), .113 * math.sin(a), zf - .020))
    else:
        specs = {'twin5': (5, [(-.155, .150), (.155, .150)], .0150, .0125), 'y5': (5, [(-.06, .215), (.06, .215)], .0185, .0130), 'multi': (10, [(0, .0)], .0150, .0120)}[style]; n, arms, w0, w1 = specs
        for i in range(n):
            base = 2 * PI * i / n + PI / 2
            for a_in, a_out in [(arms[0][0], -arms[0][1]), (arms[1][0], arms[1][1])] if len(arms) > 1 else [(0, 0)]:
                rings = []
                for t in np.linspace(0, 1, 7):
                    r = lerp(.050, rr + .004, t); a = base + lerp(a_in, a_out, t**1.1); d = V((math.cos(a), math.sin(a), 0)); tn = V((-d.y, d.x, 0)); wd = lerp(w0, w1, min(t * 1.25, 1)) + .005 * max(0, (t - .80) / .20)**2 + .006 * max(0, .25 - t) / .25
                    z = lerp(zh, zf - .002, t**1.5) - .006 * math.sin(PI * t); dp = lerp(.040, .030, t); c0 = d * r
                    rings.append([c0 + tn * x + V((0, 0, z + q)) for x, q in ((-wd * .70, 0), (wd * .70, 0), (wd, -.006), (wd * .85, -dp), (-wd * .85, -dp), (-wd, -.006))])
                loft(k, rings, ['Rim', 'Rim', 'Carbon', 'Carbon', 'Carbon', 'Rim'], None, None, M=WX)
        k.lathe('Carbon', [(zh - .040, .072), (zh - .012, .075), (zh - .003, .071), (zh - .002, .040)], WX, 30); k.lathe('Rim', [(zh - .003, .0415), (zh + .003, .0400), (zh + .003, .0335)], WX, 28); k.lathe('Carbon', [(zh + .0025, .0345), (zh + .0040, .030), (zh + .0045, 0)], WX, 24)
        k.add(bm_prism([(.016 * math.cos(PI / 3 * t), .016 * math.sin(PI / 3 * t)) for t in range(6)], zh + .004, zh + .0058, .0005), 'Chrome', WX)
        for i in range(5):
            a = 2 * PI * i / 5 + PI / 2 + PI / 5 * (style != 'twin5'); p = (.0560 * math.cos(a), .0560 * math.sin(a), zh - .006); k.lathe('Trim', [(.0, .0115), (.0005, .0110), (-.004, .0085)], WX @ T(p) @ T(0, 0, .0045), 12); k.add(bm_cyl(.0078, .0066, .014, 6), 'Chrome', WX @ T(p[0], p[1], zh - .010))
        a = PI / 2 + PI / n * 1.0; k.add(bm_cyl(.0035, .003, .03, 8), 'Trim', WX @ T((rr - .018) * math.cos(a), (rr - .018) * math.sin(a), zf - .028) @ Rm(.35 * math.sin(a), -.35 * math.cos(a), 0)); k.add(bm_cyl(.0042, .0040, .008, 8), 'Chrome', WX @ T((rr - .0185) * math.cos(a), (rr - .0185) * math.sin(a), zf + .0005))
    # brake disc (vented, drilled)
    rd = min(.172, rim - .062); zd = .004; k.lathe('Disc', [(zd - .012, .080), (zd - .012, rd), (zd - .004, rd), (zd - .004, rd - .006), (zd + .004, rd - .006), (zd + .004, rd), (zd + .012, rd), (zd + .012, .086), (zd + .030, .082), (zd + .034, .076), (zd + .034, 0)], WX, 44)
    for i in range(30):
        a = 2 * PI * i / 30; r = (.104, .124, .144)[i % 3] * rd / .165; k.add(bm_cyl(.0036, .0036, .0008, 6), 'Trim', WX @ T(r * math.cos(a), r * math.sin(a), zd + .0117))
    return k
def bm_from(P, F, out=None):
    bm = bmesh.new(); vs = [bm.verts.new(p) for p in P]
    for f in F: bm.faces.new([vs[i] for i in f])
    return bm

# ------------------------------------------------------------------ running gear, underbody, exterior trim
class Chassis:
    wheel_x, rim_r, tyre_w, rim_style = .780, .2413, .235, 'twin5'
    def wheels(c):
        c.wheel_kit = make_wheel(c.sh.wheel_r, c.rim_r, c.tyre_w, c.rim_style); c.wheel_lod = make_wheel(c.sh.wheel_r, c.rim_r, c.tyre_w, c.rim_style, True)
    def wells(c):
        sh = c.sh; B = c.k['Body']; x1 = c.wheel_x - c.tyre_w / 2 - .085; zc = sh.wheel_r
        for ya in (sh.ax_f, sh.ax_r):
            r0, r1 = sh.arch_r + .004, sh.arch_r + .030; aw = math.degrees(math.asin((zc - c.z_bot + .004) / r0)); a = np.radians(np.linspace(-aw, 180 + aw, 30)); y, z = ya + r0 * np.cos(a), zc + r0 * np.sin(a)
            xo = sh.side(y, np.maximum(z, .2)) - .020; A0 = np.stack([xo, y, z], 1); A1 = np.stack([xo - .03, ya + r1 * np.cos(a), zc + r1 * np.sin(a)], 1); A2 = np.stack([xo * 0 + x1, ya + r1 * np.cos(a), zc + r1 * np.sin(a)], 1)
            strip(B, 'Trim', A0, A1, None, True, closed=False, flip=True); strip(B, 'Trim', A1, A2, None, True, closed=False, flip=True); ctr = np.array([[x1, ya, zc]])
            # inner wall with a dark hub opening
            strip(B, 'Trim', A2, np.repeat(np.array([[x1, ya, zc]]), len(A2), 0) + (A2 - [x1, ya, zc]) * .001, None, True, closed=False, flip=True)
            # suspension: strut, spring, arms, hub, caliper
            cx = c.wheel_x; K = Kit(); s = -1 if ya < 0 else 1
            K.cyl('Interior', (x1 - .01, ya + .03 * s, .20), (cx - .075, ya + .0, .215), .020, .016, 10); K.cyl('Interior', (x1 - .01, ya - .12 * s, .20), (cx - .075, ya + .0, .215), .020, .016, 10); K.cyl('Trim', (x1 - .06, ya, zc), (cx - .06, ya, zc), .019, seg=12)
            K.cyl('Interior', (cx - .085, ya + .02, .25), (x1 + .035, ya + .05, .64), .026, seg=12); K.cyl('Disc', (cx - .09, ya + .02, .44), (x1 + .038, ya + .05, .66), .012, seg=10)
            pts = [V((lerp(cx - .098, x1 + .040, t), ya + lerp(.025, .048, t), lerp(.42, .62, t))) + V((.048 * math.cos(t * 5.5 * 2 * PI), .048 * math.sin(t * 5.5 * 2 * PI), 0)) for t in np.linspace(0, 1, 40)]; K.tube('Interior', pts, .0065, 4)
            K.cyl('Trim', (cx - .075, ya, zc), (cx - .02, ya, zc), .07, .06, 16)
            # caliper (fixed to the body)
            rd = min(.172, c.rim_r - .062); am = PI if ya < 0 else 0; cal = []
            for t in np.linspace(-.48, .48, 7): an = am + t + .12 * (1 if ya < 0 else -1); cal.append([V((cx + x, ya + r * math.cos(an), zc + r * math.sin(an))) for x, r in ((.044, rd - .055), (.048, rd - .040), (.046, rd + .006), (.034, rd + .016), (-.030, rd + .016), (-.038, rd + .004), (-.038, rd - .055))])
            loft(K, cal, 'Caliper', 'Caliper', 'Caliper'); 
            for t in (-.24, .0, .24): an = am + t + .12 * (1 if ya < 0 else -1); K.cyl('Chrome', (cx + .046, ya + (rd - .022) * math.cos(an), zc + (rd - .022) * math.sin(an)), (cx + .0495, ya + (rd - .022) * math.cos(an), zc + (rd - .022) * math.sin(an)), .0095, .0085, 10)
            c.merge_lr('Body', K)
    def underbody(c):
        sh = c.sh; B = c.k['Body']; z = c.z_under; x1 = c.wheel_x - c.tyre_w / 2 - .085; r = sh.arch_r + .030; yf0, yr1 = c.y_front + .10, c.y_rear - .14
        def slab(xa, xb, ya, yb, n=2): B.box('Trim', (xb - xa, yb - ya, .03), ((xa + xb) / 2, (ya + yb) / 2, z + .015), .006)
        slab(-x1, x1, yf0 + .04, yr1 - .06)
        for s in (1, -1):
            a, b = (x1, c.x_sill) if s > 0 else (-c.x_sill, -x1); slab(a, b, sh.ax_f + r - .01, sh.ax_r - r + .01)
            for ya, yb, xe in ((yf0 + .16, sh.ax_f - r + .02, c.x_sill - .16), (sh.ax_r + r - .02, yr1 - .14, c.x_sill - .16)): slab(*((x1, xe) if s > 0 else (-xe, -x1)), ya, yb)
        K = Kit()
        for x in (.18, .36): K.box('Trim', (.05, 2.0, .022), (x, 0, z - .008), .006)
        K.box('Interior', (.10, .40, .05), (.42, sh.ax_f, z - .01), .012); K.box('Interior', (.12, .34, .06), (.40, sh.ax_r, z - .012), .012)
        c.merge_lr('Body', K); B.box('Interior', (.9, .12, .05), (0, sh.ax_f + .05, z - .012), .015); B.box('Interior', (.9, .14, .06), (0, sh.ax_r - .02, z - .016), .015)
        B.tube('Disc', [(.02, sh.ax_f + .3, z - .012), (.02, .2, z - .012), (.10, .7, z - .012), (.10, sh.ax_r - .35, z - .01)], .032, 10); B.tube('Disc', [(.10, sh.ax_r - .35, z - .01), (.12, sh.ax_r - .1, z + .01), (.0, sh.ax_r + .25, z + .0)], .030, 10)
        B.box('Disc', (.95, .28, .13), (0, sh.ax_r + .62, z + .030), .05, seg=2)
        for s in (1, -1): B.tube('Disc', [(s * .42, sh.ax_r + .70, z + .04), (s * .465, c.y_rear - .12, c.z_exh)], .026, 10)
    def cowl(c):
        sh = c.sh; B = c.k['Body']; xs = np.linspace(-.72, .72, 17); a = np.array([(x, c.yc(x) + .002) for x in xs]); b = np.array([(x, c.yw(x) + .03) for x in xs]); A, NA = c.on('top', a, -.016); Bq, NB = c.on('top', b, -.018); mid = (A + Bq) / 2 - np.array([0, 0, .020]); lo = A - np.array([0, 0, .10]) 
        for p, q in ((lo, A), (A, mid), (mid, Bq)): strip(B, 'Trim', p, q, None, False, closed=False, flip=True)
        for t in np.linspace(.2, .8, 5): # louvre ribs
            P = A * (1 - t) + Bq * t + np.array([0, 0, -.018 * math.sin(PI * t) + .004]); B.sweep('Trim', P[2:-2], [(-.004, -.004), (.004, -.004), (.003, .003), (-.003, .003)], V((0, 0, 1)))
        # wipers
        for x0, x1_, px, dy in ((.615, -.035, .40, .052), (.005, -.600, -.22, .046)):
            xs = np.linspace(x0, x1_, 14); P = lift(sh, 'top', [(x, c.yw(x) + dy + .012 * math.sin(PI * i / 13)) for i, x in enumerate(xs)]); P, N = c.snap(P, .011); ns = [V(n) for n in N]
            B.sweep('Rubber', P, [(-.0015, -.013), (.0015, -.013), (.003, -.004), (-.003, -.004)], ns); B.sweep('Trim', P, [(-.006, -.004), (.006, -.004), (.004, .004), (-.001, .007), (-.005, .003)], ns)
            pv = c.on('top', [(px, c.yc(px) + .045)], -.004)[0][0]; m = P[5] + N[5] * .010; B.cyl('Trim', pv - [0, 0, .01], pv + [0, 0, .012], .014, .011, 12); mm = (pv + m) / 2 + N[5] * .012; B.sweep('Trim', [pv + [0, 0, .010], mm, m], [(-.007, -.003), (.007, -.003), (.005, .003), (-.005, .003)], V((0, 0, 1)))
    def mirror_pts(c): return dict(y=c.yA + .085, z=1.012, x0=.895, x1=1.075)
    def mirrors(c):
        sh = c.sh; k = c.k['Door_F']; m = c.mirror_pts(); y, z, x0, x1 = m['y'], m['z'], m['x0'], m['x1']; rings = []; N = 22
        for u in np.linspace(0, 1, 9):
            e = (1 - abs(2 * u - 1)**3.2)**(1 / 3.2) if 0 < u < 1 else 0; e = max(e, .10); x = lerp(x0, x1, u); hh = .064 * (.80 + .20 * (1 - u)) * (e**.6); dd = .088 * (1 - .25 * u) * e; ring = []
            for t in range(N):
                a = 2 * PI * t / N; ca, sa = math.cos(a), math.sin(a); yy = -dd * math.copysign(abs(ca)**.85, ca) if ca > 0 else min(.040 * abs(ca)**.35, .036) * (e**.5); zz = hh * math.copysign(abs(sa)**.80, sa) * (1 if sa > 0 else .86); ring.append((x, y + yy + .035 * u, z + zz - .010 * u))
            rings.append(ring)
        mats = ['Paint' if math.sin(2 * PI * (t + .5) / N) > -.30 else 'Trim' for t in range(N)]; loft(k, rings, mats, 'Paint', 'Paint')
        # glass (recessed in a dark rim), indicator, arm
        gl = [(lerp(x0 + .022, x1 - .018, (1 + math.copysign(abs(math.cos(a))**.5, math.cos(a))) / 2), math.copysign(abs(math.sin(a))**.6, math.sin(a))) for a in np.linspace(0, 2 * PI, 24, endpoint=False)]
        P1 = np.array([(x, y + .0375 + .035 * (x - x0) / (x1 - x0), z + zz * .047 * (1 - .18 * (x - x0) / (x1 - x0)) - .004) for x, zz in gl]); ct = P1.mean(0); fill3(k, 'Trim', P1, (0.2, 1, 0)); P2 = ct + (P1 - ct) * .90 + [0, .0015, 0]; fill3(k, 'Chrome', P2, (0.2, 1, 0))
        k.sweep('Signal', [(x0 + .05 + t * (x1 - x0 - .055), y + lerp(-.080, -.030, t**2) + .004, z - .012) for t in np.linspace(0, 1, 8)], [(-.004, -.006), (.004, -.006), (.004, .004), (-.004, .004)], [V((.5 * t, -1, 0)) for t in np.linspace(0, 1, 8)])
        P = lift(sh, 'side', [(y + .0, z - .035)])[0]; k.hull('Trim', [(P[0] - .01, y - .050, z - .075), (P[0] - .01, y + .050, z - .075), (P[0] - .01, y - .045, z - .040), (P[0] - .01, y + .045, z - .040), (x0 + .045, y - .040, z - .052), (x0 + .045, y + .025, z - .052), (x0 + .045, y - .036, z - .030), (x0 + .045, y + .020, z - .030)], .006)
    def handles(c):
        sh = c.sh
        for n, (yc, zc) in zip(('Door_F', 'Door_R'), sh.handles):
            k = c.k[n]; t = np.linspace(-1, 1, 11); P0 = []
            for q in t: 
                y, z = yc + .098 * q, zc + .004 * q; x = float(sh.W(y) - sh.inset(y, z)); P0.append((x + .020 * (1 - abs(q)**6) - .006, y, z))
            up = [V((1, 0, 0))] * len(P0); k.sweep(c.m_door, P0, [(-.0125, -.006), (.0125, -.006), (.0135, .002), (.0095, .0085), (-.0095, .0085), (-.0135, .002)], up, scales=[.78 if abs(q) > .95 else 1 for q in t]); k.sweep(c.waist, [(p[0] + .0078, p[1], p[2] + .004) for p in P0[1:-1]], [(-.0028, -.001), (.0028, -.001), (.0022, .0014), (-.0022, .0014)], V((1, 0, 0)))
            if n == 'Door_F': k.cyl('Chrome', (P0[-1][0] + .004, yc + .085, zc), (P0[-1][0] + .0105, yc + .085, zc), .006, .0055, 12)
    def fuel_door(c):
        sh = c.sh; y, z = c.fuel; q = rpoly([(y - .075, z - .070), (y + .075, z - .070), (y + .075, z + .070), (y - .075, z + .070)], .022, 5); uv = proj(sh, 'sec', lift(sh, 'side', q)); K = Kit(); c.ribbon(K, 'Trim', 'sec', np.concatenate([uv, uv[:2]]), .0032, -.0007); c.k['Body'].merge(K, Matrix.Diagonal((-1, 1, 1, 1)))
    def antenna(c):
        sh = c.sh; y0 = c.fin_y; z0 = float(sh.at('top', [(0, y0)])[0][2]); rings = []
        for h, s, w, sh_ in ((-.006, 1.0, 1.0, 0), (.004, 1.0, 1.0, 0), (.020, .80, .75, .018), (.040, .52, .45, .045), (.056, .28, .22, .070), (.060, .16, .12, .078)):
            rings.append([(.028 * w * math.copysign(abs(math.cos(a))**.8, math.cos(a)) * (1 if math.sin(a) < 0 else 1), y0 + sh_ + .075 * s * math.sin(a) * (1.35 if math.sin(a) < 0 else .75), z0 + h) for a in np.linspace(0, 2 * PI, 16, endpoint=False)])
        loft(c.k['Body'], rings, c.fin_mat, None, c.fin_mat)

def strip(k, mat, A, B, mask=None, sym=False, flip=False, closed=True, N=None):
    """Quads between two rings, only where mask holds on both ends."""
    n = len(A); F = []
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        if mask is not None and not (mask[i] and mask[j]): continue
        q = (i, n + i, n + j, j); F.append(q[::-1] if flip else q)
    if F: k.arr(np.concatenate([A, B]), F, mat, None if N is None else np.concatenate([N, N]), None, sym)
def on_line(sh, chart, uv, line, tol=.0008, closed=True):
    sc = np.array(SCALE[chart]); a = np.asarray(line) * sc; b = np.roll(a, -1, 0)
    if not closed: a, b = a[:-1], a[1:]
    return seg_dist(np.asarray(uv) * sc, a, b) < tol
def mir(L): return [(q[0], -q[1], *q[2:]) for q in L[::-1]]
def pts3(sh, L, view=None): return [('p', *p) for p in tags3(sh, L)[0]]

# ------------------------------------------------------------------ cabin, engine bay, boot
def quad_in(k, mat, a, b, c_, d, n, sym=False):
    """Quad whose normal points along n."""
    a, b, c_, d = (np.asarray(q, float) for q in (a, b, c_, d)); m = np.cross(b - a, c_ - a) @ np.asarray(n, float); k.arr([a, b, c_, d], [(0, 1, 2, 3) if m > 0 else (3, 2, 1, 0)], mat, None, None, sym)
class Cabin:
    seat_x, seat_y, seat_z, dash_y, rear_y, z_floor, seat_mat, z_cowl = .365, .10, .50, -.40, .95, .245, 'Leather', .85
    def seat(c, x, y, z, mat='Leather', mid='Fabric', head=True):
        """Bucket seat: hip point near (x, y, z)."""
        K = Kit()
        def contour(w, d, b, n=(0, 1)):                       # left -> right over the front, then back; (x, depth, colour)
            return [(-w, -d * .55), (-w * .99, -d * .05), (-w * .90, b * .75), (-w * .76, b), (-w * .62, b * .60), (-w * .50, .008), (0, 0), (w * .50, .008), (w * .62, b * .60), (w * .76, b), (w * .90, b * .75), (w * .99, -d * .05), (w, -d * .55), (w * .80, -d), (-w * .80, -d)]
        mats = [mat, mat, mat, mat, mat, mid, mid, mat, mat, mat, mat, mat, 'Interior', 'Interior', 'Interior']
        # cushion: rings along y, 'depth' = up
        rings = []
        for yy, w, b, zz, d in ((-.335, .205, .012, -.075, .06), (-.320, .225, .022, -.038, .10), (-.25, .245, .036, -.018, .13), (-.10, .252, .050, -.030, .14), (.06, .250, .052, -.045, .13), (.17, .240, .04, -.045, .11)):
            rings.append([V((x + px, y + yy, z + zz + pz)) for px, pz in contour(w, d, b)])
        loft(K, rings, mats, mat, mat)
        # backrest: rings along height, depth = forwards (-y)
        rings = []
        for h, w, b, yy, d in ((-.06, .225, .04, .150, .10), (.06, .245, .062, .160, .12), (.22, .252, .070, .178, .12), (.36, .245, .062, .210, .11), (.50, .215, .040, .252, .10), (.585, .175, .018, .285, .085), (.605, .150, .008, .295, .06)):
            rings.append([V((x + px, y + yy - pz, z + h)) for px, pz in contour(w, d, b)])
        loft(K, rings, mats, mat, mat)
        if head:
            rings = []
            for h, w, d, yy in ((.625, .085, .045, .302), (.640, .115, .060, .300), (.700, .128, .066, .304), (.760, .118, .060, .312), (.785, .085, .040, .318)):
                rings.append([V((x + w * math.copysign(abs(math.cos(a))**.7, math.cos(a)), y + yy + .045 + d * math.copysign(abs(math.sin(a))**.7, math.sin(a)), z + h)) for a in np.linspace(0, 2 * PI, 16, endpoint=False)])
            loft(K, rings, mat, mat, mat)
            for s in (-.055, .055): K.cyl('Chrome', (x + s, y + .325, z + .57), (x + s, y + .345, z + .65), .006, seg=6)
        for s in (-1, 1): K.box('Interior', (.035, .46, .05), (x + s * .20, y - .06, z - .205), .008); K.box('Trim', (.03, .20, .09), (x + s * .258, y + .05, z - .06), .012)
        return K
    def cabin(c):
        sh = c.sh; B = c.k['Body']; sx, sy, sz, zf, dy = c.seat_x, c.seat_y, c.seat_z, c.z_floor, c.dash_y; xw = .74
        # floor, tunnel, firewall, heel kick, rear bulkhead
        quad_in(B, 'Fabric', (-xw, -.98, zf), (xw, -.98, zf), (xw, c.rear_y - .28, zf), (-xw, c.rear_y - .28, zf), (0, 0, 1)); yk = c.rear_y - .28; quad_in(B, 'Fabric', (-xw, yk, zf), (xw, yk, zf), (xw, yk + .04, sz - .19), (-xw, yk + .04, sz - .19), (0, -1, 0))
        zc_ = c.z_cowl; quad_in(B, 'Fabric', (-xw, -.98, zf), (xw, -.98, zf), (xw, -.92, zc_), (-xw, -.92, zc_), (0, 1, 0)); quad_in(B, 'Fabric', (-xw, -1.0, zf), (xw, -1.0, zf), (xw, -.80, zf + .0), (-xw, -.80, zf), (0, 0, 1))
        quad_in(B, 'Fabric', (-xw, -.96, zf + .13), (xw, -.96, zf + .13), (xw, -.74, zf + .004), (-xw, -.74, zf + .004), (0, .5, 1))
        for s in (1, -1):
            quad_in(B, 'Interior', (s * xw, -1.0, zf), (s * xw, -.79, zf), (s * xw, -.79, zc_), (s * xw, -1.0, zc_ - .02), (-s, 0, 0)); quad_in(B, 'Interior', (s * .70, c.rear_y - .35, zf), (s * .70, c.rear_y + 1.1, zf), (s * .70, c.rear_y + 1.1, c.z_wall), (s * .70, c.rear_y + .12, c.z_wall), (-s, 0, 0))
            quad_in(B, 'Trim', (s * xw, -.79, zf - .001), (s * (xw + .09), -.79, c.z_sill + .02), (s * (xw + .09), yk, c.z_sill + .02), (s * xw, yk, zf - .001), (0, 0, 1))
        B.add(bm_prism([(-.16, zf), (-.12, zf + .17), (.12, zf + .17), (.16, zf)], -.95, yk, .02), 'Fabric', Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))))
        # dashboard: section swept across the car, ends drawn back towards the doors
        sec = [(-.335, .925), (-.20, .945), (-.06, .940), (.0, .922), (.012, .905), (.004, .880), (-.02, .850), (-.035, .800), (-.030, .770), (-.045, .730), (-.10, .640), (-.16, .560), (-.30, .54)]; sm = ['Leather', 'Leather', 'Leather', 'Leather', 'Interior', 'Interior', 'Carbon', 'Chrome', 'Interior', 'Interior', 'Interior', 'Trim', 'Trim']
        rings = []
        for x in np.linspace(-.745, .745, 17): e = abs(x) / .745; rings.append([V((x, dy + yy - .045 * e**2.5 * (1 if i < 10 else .5), zz + c.dash_dz - .012 * e**3)) for i, (yy, zz) in enumerate(sec)])
        loft(B, rings, sm, 'Interior', 'Interior'); dz = c.dash_dz
        # instrument binnacle and screens
        K = Kit(); hood = [(.205, .905), (.190, .960), (.215, .988), (.30, 1.000), (.37, 1.002), (.44, 1.000), (.525, .988), (.550, .960), (.535, .905)]
        loft(B, [[V((x + sx - .37, dy - .16, z + dz - .008)) for x, z in hood], [V((x + sx - .37, dy - .03, z + dz)) for x, z in hood], [V((sx + (x - .37) * .95, dy - .035, .905 + (z - .905) * .90 + dz)) for x, z in hood], [V((sx + (x - .37) * .90, dy - .085, .905 + (z - .905) * .82 + dz)) for x, z in hood]], 'Leather', 'Leather', None)
        quad_in(B, 'Screen', (sx - .145, dy - .062, .900 + dz), (sx + .145, dy - .062, .900 + dz), (sx + .145, dy - .082, .978 + dz), (sx - .145, dy - .082, .978 + dz), (0, 1, .2)); quad_in(B, 'Carbon', (sx - .165, dy - .066, .895 + dz), (sx + .165, dy - .066, .895 + dz), (sx + .158, dy - .086, .985 + dz), (sx - .158, dy - .086, .985 + dz), (0, 1, .2))
        M = T(0, dy + .018, .955 + dz) @ Rm(PI / 2 - .20, 0, PI); B.add(bm_box(.300, .165, .016, .006, 2), 'Carbon', M); q = [M @ V((x * .142, z * .074, .0086)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; quad_in(B, 'Screen', *q, (0, 1, .2))
        # vents
        for x, w in ((-.10, .085), (.10, .085), (-.655, .075), (.655, .075)):
            yv = dy + .006 - .045 * (abs(x) / .745)**2.5; B.box('Carbon', (w * 2, .03, .058), (x, yv - .013, .838 + dz), .006); 
            for j in range(4): B.box('Trim', (w * 1.8, .010, .0035), (x, yv + .006, .820 + dz + j * .012), 0, (.35, 0, 0))
            B.box('Chrome', (.006, .012, .036), (x, yv + .008, .838 + dz), .002)
        B.box('Interior', (.21, .03, .05), (0, dy - .012, .740 + dz), .008); 
        for x in (-.07, .07): B.cyl('Chrome', (x, dy - .0, .740 + dz), (x, dy + .018, .742 + dz), .019, .017, 16)
        for j in range(5): B.box('Trim', (.018, .012, .016), (-.04 + j * .02, dy + .004, .740 + dz), .003)
        B.box('Trim', (.34, .012, .17), (-sx, dy - .070, .700 + dz), .006, (.35, 0, 0))
        # console, selector, armrest
        zc = zf + .30; B.add(bm_prism(rpoly([(dy - .10, zf + .05), (dy + .56, zf + .05), (dy + .86, zf + .05), (dy + .86, zf + .34), (dy + .48, zf + .34), (dy + .44, zc - .01), (dy + .05, zc + .02), (dy - .06, zc + .16)], .02, 2), -.105, .105, .012, 2), 'Interior', AXES['X'])
        B.box('Leather', (.19, .34, .05), (0, dy + .68, zf + .365), .018, seg=2); B.box('Carbon', (.165, .33, .012), (0, dy + .24, zc + .012), .004)
        for yq in (.28, .37): B.lathe('Trim', [(.0, .041), (.003, .038), (-.02, .033), (-.02, 0)], T(.035, dy + yq - .02, zc + .018), 16)
        B.hull('Leather', [(-.06, dy + .12, zc + .02), (.0, dy + .12, zc + .02), (-.06, dy + .18, zc + .02), (.0, dy + .18, zc + .02), (-.052, dy + .13, zc + .085), (-.008, dy + .13, zc + .085), (-.052, dy + .175, zc + .092), (-.008, dy + .175, zc + .092)], .010, seg=2); B.box('Chrome', (.05, .006, .03), (-.03, dy + .182, zc + .07), .002)
        # steering wheel, column, stalks
        c.steer_c = V((sx, dy + .155, .868 + dz)); ax = V((0, .93, .36)).normalized(); M = frame(c.steer_c, (1, 0, 0), ax.cross(V((1, 0, 0))), None); B.torus('Leather', .183, .0155, M, 36, 10)
        hub = [(.072 * math.copysign(abs(math.cos(a))**.7, math.cos(a)), .060 * math.copysign(abs(math.sin(a))**.7, math.sin(a)) - .005) for a in np.linspace(0, 2 * PI, 18, endpoint=False)]; B.add(bm_prism(hub, -.035, .018, .012, 2), 'Interior', M); B.add(bm_prism([(.016 * math.cos(PI / 3 * t), .016 * math.sin(PI / 3 * t)) for t in range(6)], .016, .020, .0006), 'Chrome', M)
        for a0 in (0.0, PI, -PI / 2):
            d = V((math.cos(a0), math.sin(a0), 0)); t_ = V((-d.y, d.x, 0)); w = .030 if a0 != -PI / 2 else .024
            loft(B, [[d * r + t_ * (ww * x) + V((0, 0, z0 + zz)) for x, zz in ((-1, .004), (-.8, .010), (.8, .010), (1, .004), (.9, -.008), (-.9, -.008))] for r, ww, z0 in ((.055, w, .0), (.11, w * .8, -.004), (.172, w * .62, -.002))], ['Interior', 'Chrome', 'Interior', 'Interior', 'Interior', 'Interior'], None, None, M=M)
        B.cyl('Trim', c.steer_c - ax * .03, c.steer_c - ax * .26 - V((0, 0, .02)), .040, .050, 14)
        for s in (1, -1): e = c.steer_c - ax * .07; B.tube('Trim', [e + V((s * .03, 0, 0)), e + V((s * .10, .005, .012)), e + V((s * .165, .015, .022))], [.009, .008, .006], 6)
        # pedals
        for x, w, z0, yy in ((sx - .12, .035, zf + .10, dy - .27), (sx - .02, .055, zf + .145, dy - .25)): B.box('Rubber', (w * 1.5, .016, .09 if w < .05 else .055), (x, yy, z0), .004, (.5, 0, 0)); B.tube('Trim', [(x, yy - .01, z0 + .02), (x, yy - .07, z0 + .20)], .007, 6)
        B.box('Rubber', (.07, .016, .16), (sx + .19, dy - .27, zf + .10), .004, (.6, 0, 0))
        # seats
        for s in (1, -1): B.merge(c.seat(s * sx, sy, sz))
        c.rear_bench(); c.headliner(); c.mirror_in(); c.belts()
        if c.kind != 'x': c.door_cards()
    dash_dz = 0.0
    def rear_bench(c):
        B = c.k['Body']; y, z, xw = c.rear_y, c.seat_z + .02, .66
        for x0, x1 in ((-xw, -.14), (-.14, .14), (.14, xw)):
            m = (x0 + x1) / 2; hw = (x1 - x0) / 2 - .004; b = .028 if x1 - x0 > .4 else .012; mid = 'Fabric' if x1 - x0 > .4 else c.seat_mat
            ct = lambda d, bb: [(-hw, -d), (-hw, -.02), (-hw * .86, bb * .8), (-hw * .60, .0), (0, -.004), (hw * .60, .0), (hw * .86, bb * .8), (hw, -.02), (hw, -d)]; mats = [c.seat_mat, c.seat_mat, c.seat_mat, mid, mid, c.seat_mat, c.seat_mat, c.seat_mat, 'Interior']
            loft(B, [[V((m + px, y + yy, z + zz + pz)) for px, pz in ct(.10, b)] for yy, zz in ((-.30, -.085), (-.28, -.040), (-.18, -.020), (.0, -.045), (.18, -.065))], mats, c.seat_mat, c.seat_mat)
            loft(B, [[V((m + px, y + yy - pz, z + h)) for px, pz in ct(.10, b)] for h, yy in ((-.07, .13), (.06, .150), (.25, .185), (.42, .230), (.485, .258), (.505, .285))], mats, c.seat_mat, c.seat_mat)
            hh = .60 if x1 - x0 > .4 else .56; loft(B, [[V((m + w * math.copysign(abs(math.cos(a))**.6, math.cos(a)), y + .315 + (.0 if h < .55 else .012) + .045 * math.copysign(abs(math.sin(a))**.6, math.sin(a)) * q, z + h)) for a in np.linspace(0, 2 * PI, 14, endpoint=False)] for h, w, q in ((.50, .10, .8), (.52, .125, 1), (hh - .02, .125, 1), (hh, .09, .6))], c.seat_mat, None, c.seat_mat)
        c.shelf()
    def shelf(c):
        B = c.k['Body']; y, z = c.rear_y, c.seat_z + .02; zs = z + .47
        quad_in(B, 'Fabric', (-.70, y + .25, zs), (.70, y + .25, zs), (.66, c.y_shelf, zs + .015), (-.66, c.y_shelf, zs + .015), (0, 0, 1)); quad_in(B, 'Fabric', (-.70, y + .25, zs), (.70, y + .25, zs), (.66, c.y_shelf, zs + .0), (-.66, c.y_shelf, zs + .0), (0, 0, -1))
        quad_in(B, 'Interior', (-.70, y + .30, c.z_floor), (.70, y + .30, c.z_floor), (.70, y + .30, zs), (-.70, y + .30, zs), (0, 1, 0)); quad_in(B, 'Interior', (-.70, y + .285, zs - .5), (.70, y + .285, zs - .5), (.70, y + .285, zs), (-.70, y + .285, zs), (0, -1, 0))
        B.box('Carbon', (.36, .03, .022), (0, c.y_shelf - .10, zs + .03), .006); B.box('Taillight', (.32, .006, .012), (0, c.y_shelf - .084, zs + .031), .002)
    def headliner(c):
        """Roof lining and pillar trims: the skin offset inwards."""
        sh = c.sh; B = c.k['Body']; y0, y1 = c.yA + .02, c.y_cend; top = lambda a, b, n: [('s', float(q), float(z) - .004) for q, z in zip(np.linspace(a, b, n), c.DT(np.linspace(a, b, n)))]
        wpts = [('t', float(x), float(y)) for x, y in c.ws_edge(8)]; bpts = [('t', float(x), float(y)) for x, y in c.bg_edge(8)]
        poly = [('s', c.yA - .02, .945)] + top(y0, c.y_ctop, 18) + c.c_trim() + bpts[::-1] + [('t', .3, bpts[0][2] + .03), ('t', .0, bpts[0][2] + .04), ('t', .0, (bpts[0][2] + wpts[0][2]) / 2), ('t', .0, wpts[0][2] - .03), ('t', .3, wpts[0][2] - .02)] + wpts
        uv = ol(sh, 'sec', poly, .07); g = c.grid[::2]; u, tr = region(sh, 'sec', uv, (), (), g, .04); P = sh.at('sec', u); N = sh.nrm(P); d = .030 + .048 * (1 - sstep(0, .14, P[:, 2] - c.DT(P[:, 1]))); d = np.where(np.abs(P[:, 0]) < 1e-3, .030, d); Q = P - N * d[:, None]; Q[:, 0] = np.maximum(Q[:, 0], 0); tr = orient(P, N, tr)[:, ::-1]; zc = Q[tr].mean(1); up = zc[:, 0] < .50
        B.arr(Q, [tuple(t) for t in tr[up]], 'Fabric', None, None, True); B.arr(Q, [tuple(t) for t in tr[~up]], 'Interior', None, None, True)
        for s in (1, -1): zr = float(sh.at('top', [(0, .0)])[0][2]) - .045; B.hull('Fabric', [(s * .10, c.y_head + .03, zr - .03), (s * .52, c.y_head + .05, zr - .055), (s * .10, c.y_head + .20, zr - .004), (s * .52, c.y_head + .22, zr - .035), (s * .10, c.y_head + .03, zr - .018), (s * .52, c.y_head + .05, zr - .043), (s * .10, c.y_head + .20, zr + .008), (s * .52, c.y_head + .22, zr - .023)], .004)
        zr = float(sh.at('top', [(0, c.y_head + .28)])[0][2]) - .045; B.box('Interior', (.16, .14, .022), (0, c.y_head + .26, zr), .006); B.box('Lens', (.10, .05, .006), (0, c.y_head + .28, zr - .012), .002)
    def mirror_in(c):
        sh = c.sh; B = c.k['Body']; P = sh.at('top', [(0, c.y_head - .10)])[0]; m = V((0, P[1] + .09, P[2] - .085)); B.tube('Trim', [(0, P[1], P[2] - .012), (0, P[1] + .05, P[2] - .05), tuple(m)], .009, 8); B.box('Trim', (.07, .05, .03), (0, P[1] + .004, P[2] - .022), .008, (.5, 0, 0))
        pl = [(.118 * math.copysign(abs(math.cos(a))**.5, math.cos(a)), .034 * math.copysign(abs(math.sin(a))**.6, math.sin(a))) for a in np.linspace(0, 2 * PI, 22, endpoint=False)]; Mx = frame(m, (-1, 0, 0), (0, .15, 1)); B.add(bm_prism(pl, -.012, .012, .005), 'Trim', Mx); fill3(B, 'Chrome', np.array([(Mx @ V((x * .93, y * .88, .0130)))[:] for x, y in pl]), (0, 1, 0)); fill3(B, 'Chrome', np.array([(Mx @ V((x * .93, y * .88, -.0130)))[:] for x, y in pl]), (0, -1, 0)) if False else None
    z_seatbelt, z_wall = 1.17, 1.05
    def belts(c):
        sh = c.sh; K = Kit(); sx, sy, sz = c.seat_x, c.seat_y, c.seat_z; yb = float(c.yB(c.z_seatbelt)); P = lift(sh, 'side', [(yb, c.z_seatbelt)])[0]; x0 = P[0] - .135
        zb_ = c.z_seatbelt; K.box('Interior', (.03, .05, .09), (x0 + .008, yb, zb_), .008); K.sweep('Fabric', [(x0 - .012, yb, zb_), (x0 - .03, yb - .01, zb_ - .22), (x0 - .015, yb + .02, zb_ - .62), (x0 - .005, yb + .0, zb_ - .85)], [(-.023, -.0012), (.023, -.0012), (.023, .0012), (-.023, .0012)], V((1, 0, 0)))
        K.box('Trim', (.025, .045, .06), (sx - .275, sy + .10, sz + .0), .006); K.box('SirenRed', (.016, .030, .012), (sx - .275, sy + .10, sz + .032), .002) if False else K.box('Trim', (.016, .030, .012), (sx - .275, sy + .10, sz + .032), .002)
        c.merge_lr('Body', K)
    def door_cards(c):
        sh = c.sh
        for n, y0, y1, xs in (('Door_F', -.70, .13, 0), ('Door_R', .30, .98, 0)):
            k = c.k[n]; y = np.linspace(y0, y1, 9); z = .690 + c.card_dz; P = lift(sh, 'side', np.stack([y, np.full(9, z)], 1)); x = P[:, 0] - .082
            # armrest
            rings = [[V((xx + a, yy, z + b)) for a, b in ((0, -.10), (-.045, -.07), (-.075 * e, -.012), (-.072 * e, .004), (0, .010))] for xx, yy, e in zip(x, y, (.55, .9, 1, 1, 1, 1, 1, .9, .5))]; loft(k, rings, ['Interior', 'Interior', 'Leather', 'Leather', 'Interior'], 'Interior', 'Interior')
            # upper roll, trim strip, lever, switches, speaker, pocket
            zt = .835 + c.card_dz; P = lift(sh, 'side', np.stack([y, np.full(9, zt)], 1)); k.sweep('Leather', [(p[0] - .080, p[1], p[2]) for p in P], [(-.030, -.004), (.030, -.004), (.024, .012), (-.024, .012)], V((-1, 0, 0))); k.sweep('Chrome', [(p[0] - .081, p[1], p[2] - .052) for p in P], [(-.006, -.002), (.006, -.002), (.005, .006), (-.005, .006)], V((-1, 0, 0)))
            a = 2 if n == 'Door_F' else 3; k.hull('Chrome', [(x[a] - .003, y[a] - .05, z + .065), (x[a] - .003, y[a] + .05, z + .070), (x[a] - .016, y[a] - .045, z + .070), (x[a] - .018, y[a] + .03, z + .074), (x[a] - .003, y[a] - .05, z + .090), (x[a] - .003, y[a] + .05, z + .088), (x[a] - .016, y[a] - .045, z + .088)], .003)
            for j in range(4 if n == 'Door_F' else 1): k.box('Trim', (.026, .020, .008), (x[3 + j // 2] - .040 + (j % 2) * .028, y[3 + j // 2] - .02, z + .009), .002)
            m = 1 if n == 'Door_F' else 2; zsp = .42 + c.card_dz; p = lift(sh, 'side', [(y[m] + .02, zsp - .02)])[0]; mx = p[0] - .088; k.lathe('Trim', [(0, .085), (.006, .082), (.008, .074), (.004, .070), (.004, 0)], T(mx + .004, y[m] + .02, zsp) @ align((-1, 0, 0)), 24)
            for rr in (.018, .034, .050, .064): k.lathe('Interior', [(.0045, rr + .003), (.0065, rr), (.0045, rr - .003)], T(mx + .004, y[m] + .02, zsp) @ align((-1, 0, 0)), 20)
            q0, q1 = y[4], y[8] - .04; zp = c.card_dz; pp = lift(sh, 'side', [(q0, .36 + zp), (q1, .36 + zp)]); xb = pp[:, 0].min() - .078; k.hull('Interior', [(a_, b_, e_ + zp) for a_, b_, e_ in ((xb + .012, q0, .30), (xb + .012, q1, .30), (xb + .012, q0, .44), (xb + .012, q1, .44), (xb - .040, q0 + .03, .31), (xb - .040, q1 - .03, .31), (xb - .050, q0 + .03, .42), (xb - .050, q1 - .03, .42))], .01)
    card_dz = 0.0
    def engine_bay(c):
        sh = c.sh; B = c.k['Body']; y0, y1 = c.y_front + .30, -.935; xs = np.array([(float(c.xh(y)) - .035) for y in (y0 + .12, -1.6, y1)]); zt = c.z_bay
        # gutter strip under the hood edge and bay walls
        hl = np.array([(float(c.xh(y)), y) for y in np.linspace(c.y_hf, -.94, 14)]); P = lift(sh, 'top', hl); N = sh.nrm(P); a = P - N * .024 + [.010, 0, 0]; b = P - N * .026 - [.030, 0, 0]; d = b.copy(); d[:, 2] = np.minimum(zt + .10, b[:, 2] - .04); e = d - [.02, 0, 0]; e[:, 2] = .30
        for p, q, m in ((a, b, 'Paint'), (b, d, 'Paint'), (d, e, 'Trim')): strip(B, m, p, q, None, True, closed=False, flip=True)
        fl = np.array([(-.66, y0, .30), (.66, y0, .30), (.66, y1, .30), (-.66, y1, .30)]); quad_in(B, 'Trim', *fl, (0, 0, 1)); zc = float(sh.at('top', [(0, c.yc(0))])[0][2]); quad_in(B, 'Trim', (-.74, y1 - .02, .30), (.74, y1 - .02, .30), (.74, y1, zc - .06), (-.74, y1, zc - .06), (0, -1, 0))
        # front cross member, radiator, crash beam, backing panel behind the bumper
        yb = y0 - .02; zh = float(c.H_z) - .04; B.box('Trim', (1.16, .06, .06), (0, yb, zh), .01); B.box('Trim', (1.00, .04, .40), (0, yb + .02, zh - .22), .01); quad_in(B, 'Mesh', (-.40, yb - .003, zh - .40), (.40, yb - .003, zh - .40), (.40, yb - .003, zh - .05), (-.40, yb - .003, zh - .05), (0, -1, 0)); quad_in(B, 'Trim', (-.68, yb - .0, .20), (.68, yb, .20), (.68, yb, zh), (-.68, yb, zh), (0, -1, 0)); quad_in(B, 'Trim', (-.68, yb + .05, .20), (.68, yb + .05, .20), (.68, yb + .05, zh), (-.68, yb + .05, zh), (0, 1, 0))
        B.box('Disc', (1.10, .07, .10), (0, yb - .09, .46), .015)
        for s in (1, -1): B.box('Disc', (.08, .16, .08), (s * .42, yb - .03, .46), .01)
        # engine cover, intake, battery, reservoirs, towers
        ym = (y0 + y1) / 2 - .02; B.add(bm_prism(rpoly([(-.30, -.24), (.22, -.24), (.28, -.16), (.28, .20), (.20, .26), (-.30, .26)], .03, 3), 0, .055, .012, 2), 'Trim', T(.04, ym, zt - .06)); B.add(bm_prism(rpoly([(-.24, -.18), (.16, -.18), (.20, .16), (-.22, .20)], .03, 3), 0, .014, .006), 'Carbon', T(.04, ym, zt - .006))
        for i in range(4): B.box('Trim', (.025, .26, .012), (-.12 + i * .085, ym, zt + .012), .004)
        B.box('Interior', (.56, .50, .34), (.02, ym, zt - .25), .03); B.box('Trim', (.20, .28, .18), (-.46, ym + .14, zt - .12), .012); B.box('Interior', (.18, .26, .03), (-.46, ym + .14, zt - .020), .008); B.cyl('SirenRed' if False else 'Caliper', (-.40, ym + .22, zt - .01), (-.40, ym + .22, zt + .015), .014, seg=10); B.cyl('Trim', (-.52, ym + .22, zt - .01), (-.52, ym + .22, zt + .015), .014, seg=10)
        B.box('Trim', (.22, .24, .15), (-.46, ym - .24, zt - .10), .02, seg=2); B.tube('Trim', [(-.46, ym - .34, zt - .06), (-.40, ym - .42, zt - .03), (-.22, ym - .42, zt - .03), (-.10, ym - .30, zt - .05)], .034, 10); B.tube('Rubber', [(.30, ym - .40, zt - .05), (.36, ym - .20, zt - .08), (.24, ym - .05, zt - .10)], .020, 8); B.tube('Rubber', [(.10, yb + .05, zt - .06), (.16, ym - .34, zt - .04), (.10, ym - .20, zt - .06)], .022, 8)
        B.sphere('Plate', .075, (.50, ym + .20, zt - .07), (1, 1.2, .9), 14, 8); B.cyl('Trim', (.50, ym + .20, zt - .01), (.50, ym + .20, zt + .02), .028, seg=12); B.box('Plate', (.14, .16, .12), (.52, ym - .22, zt - .10), .03, seg=2); B.cyl('Screen' if False else 'Trim', (.52, ym - .22, zt - .04), (.52, ym - .22, zt - .01), .024, seg=12); B.box('Trim', (.16, .20, .07), (.50, ym - .02, zt - .06), .012)
        for s in (1, -1): B.lathe('Trim', [(0, .085), (.02, .080), (.026, .045), (.034, .042), (.036, 0)], T(s * .54, sh.ax_f + .02, zt - .06), 20); B.cyl('Disc', (s * .54, sh.ax_f + .02, zt - .03), (s * .54, sh.ax_f + .02, zt - .012), .012, seg=6)
        # wiring looms, hose clips, oil cap, dipstick
        B.tube('Rubber', [(-.40, ym + .10, zt - .02), (-.25, ym + .30, zt - .02), (.0, ym + .34, zt - .015), (.30, ym + .28, zt - .02), (.46, ym + .08, zt - .03)], .011, 6); B.cyl('Trim', (.14, ym - .05, zt + .0), (.14, ym - .05, zt + .030), .022, .019, 14); B.torus('Signal', .012, .003, T(-.20, ym - .22, zt + .01) @ Rm(PI / 2), 14, 6)
        for s in (1, -1): B.tube('Disc', [(s * .62, -.95, zt + .02), (s * .56, -1.2, zt - .02)], .008, 6)
    def boot(c):
        B = c.k['Body']; y0, y1, x1, z0, z1 = c.boot_box; pts = [(-x1, y0), (x1, y0), (x1, y1), (-x1, y1)]
        quad_in(B, 'Fabric', (-x1, y0, z0), (x1, y0, z0), (x1, y1, z0), (-x1, y1, z0), (0, 0, 1))
        for a, b, n in (((-x1, y0), (-x1, y1), (1, 0, 0)), ((x1, y0), (x1, y1), (-1, 0, 0)), ((-x1, y1), (x1, y1), (0, -1, 0)), ((-x1, y0), (x1, y0), (0, 1, 0))): quad_in(B, 'Fabric', (*a, z0), (*b, z0), (*b, z1), (*a, z1), n)
        c.boot_gutter()
        for s in (1, -1): B.tube('Trim', [(s * (x1 - .03), y0 + .10, z1 - .06), (s * (x1 - .03), y0 + .22, z1 - .16), (s * (x1 - .03), y0 + .40, z1 - .02)], .009, 8)
        B.box('Interior', (.5, .02, .10), (0, y1 - .012, z1 - .18), .006); B.box('Chrome', (.07, .03, .03), (0, y1 - .02, z1 - .05), .004); B.box('Trim', (x1 * 1.4, (y1 - y0) * .6, .006), (0, (y0 + y1) / 2, z0 + .004), .002)
    def boot_gutter(c):
        """Ledge and seal round the boot opening, closed down to the tub."""
        sh = c.sh; B = c.k['Body']; y0, y1, x1, z0, z1 = c.boot_box; chart = 'lid'; uv = offs(sh, chart, c.o_lid, .001); P = sh.at(chart, uv); N = sh.nrm(P); t = norm(np.roll(P, -1, 0) - np.roll(P, 1, 0)); b = norm(np.cross(t, N)); ctr = P.mean(0)
        if ((P + b * .01 - ctr)**2).sum() > ((P - ctr)**2).sum(): b = -b
        a0 = c.inside(P - N * .030 - b * .012, .024); a1 = c.inside(P - N * .032 + b * .042, .026); a2 = c.inside(a1 - N * .03, .040); hi = np.array([(np.clip(p[0], -x1, x1), np.clip(p[1], y0, y1), z1) for p in a2]); fl = None
        for p, q, m in ((a0, a1, 'Paint'), (a1, a2, 'Rubber'), (a2, hi, 'Trim')):
            F = np.cross(q[0] - p[0], np.roll(p, -1, 0)[0] - p[0]); strip(B, m, p, q, None, False); strip(B, m, p, q, None, False, flip=True)

class SedanCar(Car, Chassis, Cabin):
    kind = 'sedan'; y_hf, yj0, yj1, y_shelf, y_cend, y_ctop, y_head, z_bay, H_z, boot_box = -2.01, -.86, 1.78, 1.80, 1.75, 1.130, -.02, .80, .75, (1.50, 2.40, .52, .50, .93)
    z_under, x_sill, y_front, y_rear, z_exh, fuel, fin_y, fin_mat = .165, .84, -2.29, 2.555, .268, (1.80, .775), .95, 'Paint'; z_sill = .222; z_bot = .178; waist = 'Chrome'; z_fl = .20
    def shape(c): return Sedan()
    def lines(c):
        sh = c.sh; A, Rr, w = sh.ax_f, sh.arch_r, sh.wheel_r
        c.yB = Sp([(.16, .198), (.222, .200), (.60, .204), (.95, .224), (1.40, .270)]); c.yF = Sp([(.16, -.842), (.222, -.843), (.55, -.858), (.78, -.850), (.90, -.815)])
        c.DT = lambda y: sh.drop(y, .056); c.zd = Sp([(-.9, .944), (-.2, .950), (.4, .957), (1.0, .968), (1.6, .988)])
        y = np.linspace(-.95, -.2, 300); c.yA = float(y[np.argmax(c.DT(y) > .952)])
        top = lambda a, b, n: [('s', float(q), float(z)) for q, z in zip(np.linspace(a, b, n), c.DT(np.linspace(a, b, n)))]
        B = lambda a, b, n: [('s', float(c.yB(z)), z) for z in np.linspace(a, b, n)]; yt = c.yt = .262; zt = float(c.DT(yt))
        F = c.Fl = lambda a, b, n: [('s', float(c.yF(z)), z) for z in np.linspace(a, b, n)]
        c.o_FL = ol(sh, 'sec', [('s', -.843, c.z_sill), ('s', -.3, c.z_sill), ('s', float(c.yB(c.z_sill)), c.z_sill)] + B(.30, zt - .03, 10) + top(yt, c.yA + .03, 16) + [('s', c.yA - .02, .940), ('s', -.790, .918)] + F(.87, .26, 9), .06)
        c.o_RL = ol(sh, 'sec', [('s', float(c.yB(c.z_sill)), c.z_sill), ('s', .6, c.z_sill), ('s', .965, c.z_sill)] + arc(sh.ax_r, w, Rr + .072, 186, 134, 8) + [('s', 1.175, .76), ('s', 1.232, .88), ('s', 1.268, .965), ('s', 1.215, 1.07)] + top(1.135, yt, 14) + B(zt - .03, .30, 10), .06)
        # daylight openings
        fr = .030; G = lambda y: float(sh.drop(y, .056 + fr)); bl = lambda y: float(c.zd(y)) + .016
        yb = lambda z, d: float(c.yB(z)) + d
        sail = c.yA + .13
        c.w_FL = ol(sh, 'sec', [('s', sail, bl(sail)), ('s', -.2, bl(-.2)), ('s', yb(.97, -.052), bl(.17))] + [('s', yb(G(.2), -.058), G(.20))] + [('s', q, G(q)) for q in np.linspace(.14, sail + .07, 10)], .06, r=.014)
        c.w_RL = ol(sh, 'sec', [('s', yb(.97, .052), bl(.28)), ('s', .7, bl(.7)), ('s', 1.205, bl(1.2)), ('s', 1.165, 1.07)] + [('s', q, G(q)) for q in np.linspace(1.085, .36, 10)] + [('s', yb(G(.33), .050), G(.335))], .06, r=.014)
        # fixed quarter light behind the rear door
        c.w_Q = ol(sh, 'sec', [('s', 1.312, 1.004), ('s', 1.470, 1.020), ('s', 1.462, 1.045), ('s', 1.235, float(c.DT(1.235)) - .012), ('s', 1.262, 1.085)], .05, r=.012)
        c.xh = Sp([(-2.2, .690), (-1.9, .712), (-1.4, .728), (-1.0, .738), (-.75, .742)])                # hood gap (top view)
        c.H = [('f', 0, .752), ('f', .18, .751), ('f', .34, .747), ('f', .48, .741), ('f', .60, .735), ('f', .70, .731)]
        c.Hs = [('s', -2.0, .742), ('s', -1.92, .746)]; c.tipf = (-1.80, .752)
        c.yc = lambda x: -.990 + .062 * (x / .745)**2; c.yw = lambda x: c.yc(x) + .075; c.xr = Sp([(-.2, .560), (.3, .535), (.8, .525), (1.15, .545)])
        # lamps
        c.hl_low = [('f', .445, .668), ('f', .60, .652), ('f', .72, .655), ('s', -1.97, .672)]
        c.o_head = ol(sh, 'nose', c.hl_low + [('s', *c.tipf)] + c.Hs[::-1] + [('f', .70, .731), ('f', .60, .735), ('f', .48, .741), ('f', .395, .7445)], .04)
        c.gapf = [('s', -1.812, .705), ('s', -1.797, .62), ('s', -1.765, .525)]                          # fender / bumper gap
        c.lidside = [('r', .562, .705), ('r', .580, .78), ('r', .586, .86), ('r', .592, .916), ('r', .598, .97), ('r', .606, 1.015), ('r', .618, 1.040)]
        c.lamp_low = [('r', .582, .790), ('r', .70, .787), ('r', .78, .785), ('s', 2.18, .782), ('s', 2.035, .776)]
        c.lamp_top = [('s', 2.075, .850), ('s', 2.20, .885), ('r', .78, .905), ('r', .68, .913)]
        c.o_tail = ol(sh, 'tail', [('r', .592, .916)] + [('r', .586, .86)] + c.lamp_low + c.lamp_top, .04)
        c.gapr = [('s', 1.734, .56), ('s', 1.79, .60), ('s', 1.92, .690), ('s', 2.035, .776)]
        tgx = Sp([(1.80, .694), (1.95, .699), (2.10, .693), (2.25, .678), (2.35, .654), (2.40, .634)]); c.tg = [('t', float(tgx(q)), float(q)) for q in np.linspace(2.368, 1.93, 10)]
        # openings in the bumpers
        c.o_grille = ol(sh, 'nose', [('f', -.300, .462), ('f', 0, .458), ('f', .300, .462), ('f', .398, .640), ('f', .352, .722), ('f', 0, .728), ('f', -.352, .722), ('f', -.398, .640)], .05, r=.022)
        c.o_low = ol(sh, 'nose', [('f', -.500, .240), ('f', 0, .236), ('f', .500, .240), ('f', .560, .290), ('f', .505, .338), ('f', 0, .342), ('f', -.505, .338), ('f', -.560, .290)], .05, r=.016)
        c.o_vent = ol(sh, 'nose', [('f', .625, .268), ('f', .700, .262), ('f', .772, .330), ('f', .800, .560), ('f', .755, .585), ('f', .640, .505)], .04, r=.018)
        c.o_plate = ol(sh, 'tail', [('r', .185, .470), ('r', .200, .640), ('r', -.200, .640), ('r', -.185, .470)], .05, r=.014)
        c.o_diff = ol(sh, 'tail', [('r', .50, .318), ('r', .58, .262), ('r', .52, .222), ('r', -.52, .222), ('r', -.58, .262), ('r', -.50, .318)], .05, r=.012)
        c.ys = np.arange(sh.sec_u0 - .06, sh.sec_u1 + .06, .080); c.feats, c.grid = c.sec_grid(c.ys); rings = [proj(sh, 'sec', lift(sh, 'side', r)) for r in c.arch_rings((Rr + .016, Rr + .05, Rr + .10))]; c.grid = np.concatenate([c.no_cup(np.concatenate([c.grid] + rings + c.corner_pts()))] + c.cup_pts())
    def ws_edge(c, n, y1=-.870): t = np.linspace(0, (y1 + .02) / -.85, n); return [(float(lerp(.560, .745, q) + .014 * q * (1 - q)), float(-.02 - .85 * q)) for q in t]
    def bg_edge(c, n): t = np.linspace(0, 1, n); return [(float(lerp(.550, .690, q) + .010 * q * (1 - q)), float(lerp(1.085, 1.86, q))) for q in t]
    y_sill, a_gapr, a_gapf, a_sill, y_sill_f, z_f1, y_rr = 1.0, 36.6, 151, -21, -.95, .90, 1.06; seam_f = [('s', -.790, .918), ('t', .757, -.925)]; h_in = ('f', .395, .7445)
    z_bf, a_bf, z_br, a_br, zs_bf, zs_br = .170, 205, (.208, .695), -21, (.21, .28, .39, .485, .53, .58, .62, .66, .70, .73), (.23, .32, .37, .41, .50, .55, .625, .67, .72, .755)
    def rear_path(c): return c.lamp_top + [('r', .592, .916)] + c.lidside[4:] + c.tg + [('t', float(x), float(y)) for x, y in c.bg_edge(10)[::-1]]
    def clad(c, P): return np.zeros(len(P), bool)
    def bump_feats(c, chart): return []
    def emit_clad(c, k, p, mat, sel=None, sym=False):
        m = c.clad(p.P)[p.tr].all(1); s = np.ones(len(p.tr), bool) if sel is None else sel
        if (s & ~m).any(): p.emit(k, mat, sym, sel=s & ~m)
        if (s & m).any(): p.emit(k, 'Trim', sym, sel=s & m)
    def c_trim(c): return [('s', 1.20, 1.10), ('s', 1.30, .985), ('s', 1.62, 1.00)]
    # ------------------------------------------------ fixed body sides
    def body_sides(c):
        sh = c.sh; A, Rr, w = sh.ax_f, sh.arch_r, sh.wheel_r; B = c.k['Body']; h1, h2 = offs(sh, 'sec', c.o_FL, GAP), offs(sh, 'sec', c.o_RL, GAP)
        hg = [('t', float(c.xh(y)), y) for y in np.linspace(-.928, c.y_hf, 14)] + [c.H[-1]]
        fender = arc(A, w, Rr, c.a_gapf, c.a_sill, 30) + [('s', c.y_sill_f, c.z_bot), ('s', float(c.yF(c.z_bot)), c.z_bot)] + c.Fl(c.z_sill, c.z_f1, 10) + c.seam_f + hg + c.Hs + [('s', *c.tipf)] + c.gapf
        c.o_fender = ol(sh, 'sec', fender, .05); f = Panel(sh, 'sec', offs(sh, 'sec', c.o_fender, -GAP), (h1,), c.feats, c.grid); c.emit_clad(B, f, 'Paint', None, True)
        wp = [('t', float(x), float(y)) for x, y in c.ws_edge(9)]; ditch = [('t', float(c.xr(y)), y) for y in np.linspace(c.y_rr, .0, 10)]
        side = [('s', float(c.yF(c.z_bot)), c.z_bot), ('s', 0, c.z_bot), ('s', c.y_sill, c.z_bot)] + arc(sh.ax_r, w, Rr, 180 - c.a_sill, c.a_gapr, 30) + c.gapr[1:] + c.rear_path() + ditch + wp + c.seam_f[::-1] + c.Fl(c.z_f1, c.z_sill, 10)
        c.o_side = ol(sh, 'sec', side, .05); s = Panel(sh, 'sec', offs(sh, 'sec', c.o_side, -GAP), (h1, h2, offs(sh, 'sec', c.w_Q, 0)), c.feats, c.grid); c.emit_clad(B, s, 'Paint', None, True)
        for p in (f, s):
            for L in p.loops:
                m = on_line(sh, 'sec', p.uv[L], h1) | on_line(sh, 'sec', p.uv[L], h2); q = on_line(sh, 'sec', p.uv[L], c.w_Q); dep = np.where(m, .034, np.where(q, .010, .022))
                r2, d, b = p.edge(B, 'Paint', L, RH, dep, True); N = p.N[L]; r3 = r2 + b * .020; r4 = r3 - N * .045; up = r4[:, 2] > c.zd(r4[:, 1]) + .02
                r5 = r4 + np.where(up, .012, .12)[:, None] * np.array([-1, 0, 0]); strip(B, 'Paint', r2, r3, m, True); strip(B, 'Rubber', r3, r4, m, True); strip(B, 'Interior', r4, r5, m, True)
        # quarter light glass and its black surround
        g = Panel(sh, 'sec', offs(sh, 'sec', c.w_Q, -.0016), (), (), c.grid, off=.0045); g.emit(B, 'Glass', True)
        # seam backers (fender / A pillar, sill seam, roof ditch) and the B pillar
        for pts, wd, dp in ((ol(sh, 'sec', c.seam_f, .02, False), .03, .014), (ol(sh, 'sec', c.Fl(c.z_bot, c.z_sill + .02, 3), .02, False), .04, .016), (proj(sh, 'sec', lift(sh, 'top', [(float(c.xr(y)), y) for y in np.linspace(-.02, c.y_rr + .02, 14)])), .03, .010)):
            c.ribbon(B, 'Trim', 'sec', pts, wd, dp, True)
        z = np.linspace(c.z_bot + .005, float(c.DT(c.yt)) + .02, 14); P = lift(sh, 'side', np.stack([c.yB(z), z], 1)); N = sh.nrm(P); t = norm(np.gradient(P, axis=0)); s2 = norm(np.cross(N, t))
        rg = [P + s2 * a - N * d for a, d in ((-.052, .037), (.052, .037), (.040, .12), (-.040, .12))]
        for i, mt in enumerate(('Paint', 'Trim', 'Interior', 'Trim')): strip(B, mt, rg[i], rg[(i + 1) % 4], None, True, closed=False, flip=True)
    def ribbon(c, k, mat, chart, uv, wd, dp, sym=False, flip=False):
        """Flat strip of width wd, dp below the skin along a chart polyline."""
        sh = c.sh; P = sh.at(chart, uv); N = sh.nrm(P); t = norm(np.gradient(P, axis=0)); s2 = norm(np.cross(N, t)); A, B = P + s2 * wd / 2 - N * dp, P - s2 * wd / 2 - N * dp
        n = len(P); F = [(i, i + 1, n + i + 1, n + i) for i in range(n - 1)]; Q = np.concatenate([A, B]); fn = np.cross(Q[F[0][1]] - Q[F[0][0]], Q[F[0][3]] - Q[F[0][0]]) @ N[0]
        if (fn < 0) != flip: F = [f[::-1] for f in F]
        k.arr(Q, F, mat, None, None, sym)
    # ------------------------------------------------ doors
    def door(c, name, gname, o, w):
        sh = c.sh; k = c.k[name]; po = offs(sh, 'sec', o, -GAP); belt = proj(sh, 'sec', lift(sh, 'side', [(y, float(c.zd(y)) - .006) for y in np.linspace(-.9, 1.4, 60)]))
        p = Panel(sh, 'sec', po, (w,), c.feats + [belt], c.grid); ct = p.ctr(); up = ct[:, 2] > c.zd(ct[:, 1]) - .006; c.emit_clad(k, p, c.m_door, ~up); p.emit(k, 'Carbon', sel=up)
        rings = []
        for L in p.loops:
            hole = on_line(sh, 'sec', p.uv[L], w).mean() > .5; zL = p.P[L][:, 2]; r2, d, b = p.edge(k, ('Rubber', 'Rubber') if hole else (c.m_door, c.m_door), L, .0015 if hole else RH, .028)
            rings.append((hole, proj(sh, 'sec', r2)))
        outer = [r for h, r in rings if not h][0]; holes = [r for h, r in rings if h]
        o2, o3 = offs(sh, 'sec', outer, -.024), offs(sh, 'sec', outer, -.050); cl = lambda q: np.concatenate([q, q[:1]])
        uv, tr = region(sh, 'sec', outer, holes, [cl(o2), cl(o3)], c.grid[::2], .03); P = sh.at('sec', uv); N = sh.nrm(P); sc = np.array(SCALE['sec']); ou = outer * sc
        ds = seg_dist(uv * sc, ou, np.roll(ou, -1, 0)); D = .0300 + .052 * sstep(.022, .050, ds) * (1 - sstep(c.zd(P[:, 1]) - .075, c.zd(P[:, 1]) - .02, P[:, 2])); Q = P - N * D[:, None]
        tr = orient(P, N, tr)[:, ::-1]; zc = Q[tr].mean(1); lo = zc[:, 2] < c.zd(zc[:, 1]) - .05
        k.arr(Q, [tuple(t) for t in tr[~lo]], 'Trim'); k.arr(Q, [tuple(t) for t in tr[lo]], 'Interior')
        # glass, belt moulding
        g = Panel(sh, 'sec', offs(sh, 'sec', w, .005), (), (), c.grid, .03, off=.0052); g.emit(c.k[gname], 'Glass')
        yy = np.linspace(-.9, 1.4, 120); ys = yy[in_poly(proj(sh, 'sec', lift(sh, 'side', np.stack([yy, c.zd(yy) - .006], 1))) * sc, offs(sh, 'sec', o, -.0065) * sc)]
        ln = np.array([(q, float(c.zd(q)) + .002) for q in np.linspace(ys[0], ys[-1], 16)]); P = lift(sh, 'side', ln); N = sh.nrm(lift(sh, 'side', ln + (0, .03)))
        k.sweep(c.waist, P + N * .001, [(-.0085, -.004), (.0085, -.004), (.0085, .0030), (.0060, .0052), (-.0060, .0052), (-.0085, .0030)], [V(n) for n in N])
        ln[:, 1] += .0135; P = lift(sh, 'side', ln); k.sweep('Rubber', P + N * .000, [(-.006, -.006), (.006, -.006), (.006, .002), (-.006, .003)], [V(n) for n in N])
    # ------------------------------------------------ hood, roof, lid, bumpers, fixed glass
    def cap_in(c, k, mat, chart, ring, d0, extra=None, grid=None, clear=.04, holes=(), feats=()):
        """Inner face of a panel: the chart region inside ring, d0 below the skin (plus extra(P, dist to edge)), facing inwards."""
        sh = c.sh; uv, tr = region(sh, chart, ring, holes, feats, grid, clear); P = sh.at(chart, uv); N = sh.nrm(P); sc = np.array(SCALE[chart]); ou = ring * sc; D = np.full(len(P), d0)
        if extra: D = D + extra(P, seg_dist(uv * sc, ou, np.roll(ou, -1, 0)))
        Q = P - N * D[:, None]; tr = orient(P, N, tr)[:, ::-1]; Q = np.where((D > d0 + .002)[:, None], c.inside(Q, .012), Q); k.arr(Q, [tuple(t) for t in tr], mat)
    def hood(c):
        sh = c.sh; k = c.k['Hood']; hl = [('t', float(c.xh(y)), y) for y in np.linspace(c.y_hf, -.928, 14)]; Hp = pts3(sh, c.H, 'front'); rear = [('t', x, c.yc(x)) for x in np.linspace(.70, -.70, 15)]
        c.o_hood = ol(sh, 'bon', mir(Hp[1:]) + Hp + hl + rear + mir(hl), .06)
        g = [proj(sh, 'bon', lift(sh, 'top', [(x, y) for x in np.linspace(-.74, .74, 17)])) for y in np.linspace(-2.06, -.95, 15)]; fl = [np.array([(x, a) for x in np.linspace(-.72, .72, 25)]) for a in (.338, .349, .360, .371, .382, .393, .404, .415, .427, .440, .455, .475, .50)]; g = np.concatenate(g)
        for e in (-.004, .004):
            for sx in (1, -1):
                a = np.concatenate([np.linspace(.33, .6, 12), np.linspace(.65, 2.2, 18)]); x = np.full(len(a), .45)
                for _ in range(5): x = sh.xd(sh.at('bon', np.stack([x, a], 1))[:, 1]) + e
                fl.append(np.stack([sx * x, a], 1))
        h = Panel(sh, 'bon', offs(sh, 'bon', c.o_hood, -GAP), (), fl, g, .02); h.emit(k, 'Paint')
        for L in h.loops:
            r2, d, b = h.edge(k, 'Paint', L, RH, .012); rg = proj(sh, 'bon', r2); o2, o3 = offs(sh, 'bon', rg, -.05), offs(sh, 'bon', rg, -.075); cl = lambda q: np.concatenate([q, q[:1]])
            c.cap_in(k, 'Trim', 'bon', rg, .0141, lambda P, d: .016 * sstep(.05, .075, d), g[::3], .05, (), [cl(o2), cl(o3)])
    def roof(c):
        sh = c.sh; B = c.k['Body']; rf = [(float(c.xr(y)), y) for y in np.linspace(.0, 1.06, 10)]
        hd = [('t', x, -.035 + .06 * (x / .56)**2) for x in np.linspace(-.5, .5, 9)]; bk = [('t', x, 1.10 - .05 * (x / .55)**2) for x in np.linspace(.5, -.5, 9)]
        c.o_roof = ol(sh, 'top', hd + [('t', x, y) for x, y in rf] + bk + [('t', -x, y) for x, y in rf[::-1]], .08)
        g = np.array([(x, y) for x in np.linspace(-.56, .56, 13) for y in np.linspace(-.1, 1.15, 14)]); r = Panel(sh, 'top', offs(sh, 'top', c.o_roof, -GAP), (), (), g, .03); r.emit(B, c.m_roof)
        for L in r.loops: r.edge(B, c.m_roof, L, RH, .02)
    def lid(c):
        sh = c.sh; k = c.k['Trunk']; tl = c.tg + [('t', .690, 1.86)]; fr = [('t', x, 1.915 - .055 * (x / .69)**2) for x in np.linspace(.60, -.60, 11)]
        c.o_lid = ol(sh, 'lid', [('r', -.50, .695), ('r', 0, .695), ('r', .50, .695)] + c.lidside + tl + fr + mir(tl) + mir(c.lidside), .05)
        g = [proj(sh, 'lid', lift(sh, 'top', [(x, y) for x in np.linspace(-.7, .7, 15)])) for y in (1.9, 2.0, 2.1, 2.2, 2.3)] + [proj(sh, 'lid', lift(sh, 'rear', [(x, z) for x in np.linspace(-.6, .6, 13)])) for z in (.72, .76, .79, .88, .96)]; g = np.concatenate(g)
        fl = [proj(sh, 'lid', lift(sh, 'rear', [(x, z + e) for x in np.linspace(-.66, .66, 15)])) for z in (.835, .920) for e in (-.006, .006)] + [proj(sh, 'lid', q) for q in c.tail_edge(np.linspace(-.66, .66, 29))]
        c.o_bar = ol(sh, 'lid', [('r', -.572, .842), ('r', 0, .842), ('r', .572, .842), ('r', .580, .905), ('r', 0, .905), ('r', -.580, .905)], .06, r=.010)
        t = Panel(sh, 'lid', offs(sh, 'lid', c.o_lid, -GAP), (c.o_bar,), fl, g, .02); t.emit(k, 'Paint')
        for L in t.loops:
            hole = on_line(sh, 'lid', t.uv[L], c.o_bar).mean() > .5; r2, d, b = t.edge(k, 'Carbon' if hole else 'Paint', L, RH, .012)
            if hole: c.bar_ring = r2
            else: c.cap_in(k, 'Trim', 'lid', proj(sh, 'lid', r2), .0141, lambda P, d: .022 * sstep(.03, .07, d) * (1 - sstep(2.16, 2.30, P[:, 1]) * sstep(.90, .96, P[:, 2])), g[::2], .05)
    def inner_bumper(c, k, chart, o, holes):
        sh = c.sh; zl = sorted(set((sh.f_lines if chart == 'nose' else sh.r_lines) + (c.zs_bf if chart == 'nose' else c.zs_br)[1::2])); g = np.array([(a, z) for a in np.linspace(-1.45, 1.45, 23) for z in zl]); uv, tr = region(sh, chart, o[::2], [h[::2] for h in holes], (), g, .04); P = sh.at(chart, uv); N = sh.nrm(P); tr = orient(P, N, tr)[:, ::-1]; k.arr(c.inside(P - N * .020, .014), [tuple(t) for t in tr], 'Trim')
    def bumpers(c):
        sh = c.sh; A, Rr, w = sh.ax_f, sh.arch_r, sh.wheel_r; kf, kr = c.k['Bumper_F'], c.k['Bumper_R']
        low = arc(A, w, Rr, c.a_bf, c.a_gapf, 10); s3 = lambda L: pts3(sh, L); H3 = pts3(sh, c.H[1:3], 'front')
        zq = c.z_bf; half = [('f', .30, zq), ('f', .55, zq), ('f', .72, zq + .001)] + [('s', -1.95, zq + .003), ('s', -1.85, zq + .005)] + low + c.gapf[::-1] + [('s', *c.tipf)] + c.hl_low[::-1] + [c.h_in] + c.H[1:3][::-1]
        half = pts3(sh, half)
        c.o_bf = ol(sh, 'nose', [('f', 0, zq)] + half + [c.H[0]] + mir(half), .05); vm = c.o_vent * (-1, 1); holes = (c.o_grille, c.o_low, c.o_vent, vm[::-1])
        fl = [np.array([(a, z + e) for a in c.phis]) for z in sh.f_lines for e in (-.0055, .0055)] + c.bump_feats('nose')
        g = np.array([(a, z) for a in c.phis for z in c.zs_bf]); b = Panel(sh, 'nose', offs(sh, 'nose', c.o_bf, -GAP), holes, fl, g, .018); c.emit_clad(kf, b, 'Paint')
        c.inner_bumper(kf, 'nose', offs(sh, 'nose', c.o_bf, -GAP), holes); c.bf_rings = []
        for L in b.loops:
            hole = [on_line(sh, 'nose', b.uv[L], h).mean() > .5 for h in holes]
            if any(hole): c.bf_rings.append((hole.index(True), b.edge(kf, ('Paint', 'Trim'), L, .004, .012)[0]))
            else: b.edge(kf, 'Paint', L, RH, .014)
        zq, zt = c.z_br; half = [('r', .35, zq), ('r', .6, zq)] + [('s', 2.2, zq - .003), ('s', 1.95, zq - .008)] + arc(sh.ax_r, w, Rr, c.a_br, c.a_gapr, 10) + c.gapr[1:] + c.lamp_low[::-1][1:] + c.lidside[:2][::-1] + [('r', .50, zt)]
        half = pts3(sh, half)
        c.o_br = ol(sh, 'tail', [('r', 0, zq)] + half + [('r', 0, zt)] + mir(half), .05); holes = (c.o_plate, c.o_diff)
        fl = [np.array([(a, z + e) for a in c.phis]) for z in sh.r_lines if z < zt for e in (-.0055, .0055)] + c.bump_feats('tail')
        g = np.array([(a, z) for a in c.phis for z in c.zs_br]); b = Panel(sh, 'tail', offs(sh, 'tail', c.o_br, -GAP), holes, fl, g, .018); c.emit_clad(kr, b, 'Paint')
        c.inner_bumper(kr, 'tail', offs(sh, 'tail', c.o_br, -GAP), holes); c.br_rings = []
        for L in b.loops:
            hole = [on_line(sh, 'tail', b.uv[L], h).mean() > .5 for h in holes]
            if any(hole): c.br_rings.append((hole.index(True), b.edge(kr, ('Paint', 'Trim'), L, .004, .012)[0]))
            else: b.edge(kr, 'Paint', L, RH, .014)
    def fixed_glass(c):
        sh = c.sh; B = c.k['Body']; cl = lambda q: np.concatenate([q, q[:1]])
        we = c.ws_edge(9, -.835); ws = [('t', x, c.yw(x)) for x in np.linspace(-.66, .66, 15)] + [('t', *q) for q in we[::-1]]
        c.o_ws = ol(sh, 'top', ws + [('t', x, -.035 + .06 * (x / .56)**2) for x in np.linspace(.5, -.5, 9)] + [('t', -x, y) for x, y in we], .07)
        be = c.bg_edge(9); bg = [('t', x, 1.10 - .05 * (x / .55)**2) for x in np.linspace(-.5, .5, 9)] + [('t', *q) for q in be]
        c.o_bg = ol(sh, 'top', bg + [('t', x, 1.915 - .055 * (x / .69)**2) for x in np.linspace(.60, -.60, 11)] + [('t', -x, y) for x, y in be[::-1]], .07)
        for n, o, yy, fb in (('Glass_Windshield', c.o_ws, np.linspace(-.92, 0, 12), (.055, .095)), ('Glass_Rear', c.o_bg, np.linspace(1.08, 1.92, 12), (.05, .06))):
            g = np.array([(x, y) for x in np.linspace(-.7, .7, 15) for y in yy]); q = offs(sh, 'top', o, -.0036); p = Panel(sh, 'top', q, (), (), g, .03, off=.003); p.emit(c.k[n], 'Glass')
            for L in p.loops: p.edge(c.k[n], 'Glass', L, .001, .004)
            # black bonding flange under the glass edge (reads as the frit band)
            i1 = offs(sh, 'top', q, -fb[0]); f = Panel(sh, 'top', offs(sh, 'top', o, .014), (i1,), (), np.zeros((0, 2)), .03, off=.0085); f.emit(B, 'Carbon'); f2 = Panel(sh, 'top', offs(sh, 'top', o, .014), (i1,), (), np.zeros((0, 2)), .03, off=.016); f2.emit(B, 'Trim', flip=True)
    # ------------------------------------------------ front lamps, grille, intakes
    def duct(c, k, ring, d, depth, mat='Trim', back='Trim', shrink=.0, cap=True):
        """Dark box behind an opening: ring extruded along d, walls seen from the opening, closed by a back plate."""
        d = np.asarray(d, float); d = d / np.linalg.norm(d); ctr = ring.mean(0); R2 = ring + d * depth; R2 = R2 + (ctr + d * depth - R2) * shrink; strip(k, mat, ring, R2)
        if cap: fill3(k, back, R2, -d)
        return R2
    def pod(c, k, chart, o, d, depth, shrink=.08, lens='Lens', wall='Trim', floor='Trim', g=None):
        """Lamp: clear flush lens, housing walls (both sides) and floor."""
        sh = c.sh; q = offs(sh, chart, o, -GAP + .0015); p = Panel(sh, chart, q, (), (), g, .02, off=.0012); p.emit(k, lens)
        L = p.loops[0]; p.edge(k, lens, L, .0016, .004); ring = p.P[L] - p.N[L] * .0045; R2 = c.duct(k, ring, d, depth, wall, floor, shrink); strip(k, wall, ring, R2, flip=True); fill3(k, wall, R2 + np.asarray(d) * .002, np.asarray(d)); return p, ring, R2
    def on(c, view, pts, off=0.0):
        """Skin points (and normals) for a list of view coordinates, off metres above the skin."""
        P = lift(c.sh, view, pts); N = c.sh.nrm(P); return P + N * off, N
    def projector(c, k, P, ax, r=.031, sym=True):
        M = T(P) @ align(ax); q = r / .031; S_ = lambda L: [(z * q, w * q) for z, w in L]
        k.lathe('Reflector', S_([(-.034, .008), (-.024, .019), (-.010, .0275), (.0, .030)])[::-1], M, 14, sym=sym); k.lathe('Carbon', S_([(-.002, .0335), (.005, .0330), (.005, .0302), (.0, .0298)]), M, 16, sym=sym)
        k.lathe('Chrome', S_([(-.020, .0255), (-.008, .0248), (-.010, .0228)]), M, 14, sym=sym); k.lathe('Headlight', S_([(-.026, .0135), (-.024, .0120), (-.023, 0)]), M, 12, sym=sym)
        k.lathe('Lens', S_([(-.014, .0228), (-.004, .0205), (.004, .0130), (.0074, 0)]), M, 12, sym=sym)
    def path(c, tags, off, step=.042):
        """Tagged skin points -> dense 3D polyline off metres above the skin, with normals."""
        return c.snap(resample(tags3(c.sh, tags)[0], step), off)
    def inside(c, P, d):
        """Push points that are less than d below the skin further in."""
        sh = c.sh; P = np.array(P, float)
        for _ in range(5): P = P - sh.nrm(P) * np.maximum(sh.f(P[:, 0], P[:, 1], P[:, 2]) + d, 0)[:, None]
        return P
    def snap(c, P, off=0.0):
        """Project nearby points back on the skin along the gradient."""
        sh = c.sh; P = np.array(P, float)
        for _ in range(4):
            N = sh.nrm(P); P = P - N * sh.f(P[:, 0], P[:, 1], P[:, 2])[:, None]
        N = sh.nrm(P); return P + N * off, N
    def lite(c, k, mat, tags, off, prof, step=.042):
        P, N = c.path(tags, off, step); k.sweep(mat, P, prof, [V(n) for n in N]); return P, N
    def merge_lr(c, dst, K): c.k[dst].merge(K); c.k[dst].merge(K, Matrix.Diagonal((-1, 1, 1, 1)))
    def plate(c, k, ctr, side, tilt=0.0, frame=True):
        """US licence plate quad (UV 0..1, upright from outside) with frame and bolts. side: -1 front, +1 rear."""
        w, h = .1525, .076; ctr = V(ctr); r = V((-side, 0, 0)); u = V((0, math.sin(tilt) * -side, math.cos(tilt))); n = r.cross(u)
        a, b, cc, d = [ctr + r * (x * w) + u * (z * h) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; k.quad('Plate', a, b, cc, d, uv=True)
        M = frame_m = Matrix(((r.x, u.x, n.x, ctr.x), (r.y, u.y, n.y, ctr.y), (r.z, u.z, n.z, ctr.z), (0, 0, 0, 1)))
        k.add(bm_box(2 * w + .004, 2 * h + .004, .004), 'Trim', M @ T(0, 0, -.0032))
        if frame:
            for x, y, sx, sy in ((0, h + .002, 2 * w + .020, .010), (0, -h - .002, 2 * w + .020, .010), (w + .003, 0, .012, 2 * h), (-w - .003, 0, .012, 2 * h)): k.add(bm_box(sx, sy, .008, .0022), 'Chrome', M @ T(x, y, .0))
        for x in (-.09, .09):
            for y in (h - .012, -h + .012): k.add(bm_cyl(.0045, .0035, .003, 8), 'Chrome', M @ T(x, y, 0))
    def badge(c, k, P, n, r, up=(0, 0, 1)):
        """Plain round badge: ring, dark disc, hexagon split by a bar."""
        n = V(n).normalized(); u = V(up); u = (u - n * u.dot(n)).normalized(); x = u.cross(n); M = Matrix(((x.x, u.x, n.x, P[0]), (x.y, u.y, n.y, P[1]), (x.z, u.z, n.z, P[2]), (0, 0, 0, 1)))
        k.lathe('Chrome', [(-.004, r), (.004, r), (.0065, r * .95), (.0065, r * .87), (.003, r * .83)], M, 28); k.lathe('Carbon', [(.0030, r * .84), (.0030, 0)], M, 28)
        hx = lambda R, a0=0: [(R * math.cos(a0 + PI / 3 * t), R * math.sin(a0 + PI / 3 * t)) for t in range(6)]
        k.add(bm_prism([(a * .98, b * .98) for a, b in hx(r * .50)], .002, .0052, .0007), 'Chrome', M); k.add(bm_prism([(-.60 * r, -.055 * r), (.60 * r, -.055 * r), (.60 * r, .055 * r), (-.60 * r, .055 * r)], .004, .0058, .0004), 'Carbon', M)
    def front_lamps(c):
        K = Kit(); d = norm(np.array([-.42, .90, -.05])); p, ring, R2 = c.pod(K, 'nose', c.o_head, d, .105, .10, floor='Carbon')
        for x, z in ((.530, .699), (.640, .695)):
            P, N = c.on('front', [(x, z)], -.034); c.projector(K, P[0], norm(N[0] * .5 + np.array([0, -1.0, 0])), .030, False)
        P, N = c.on('side', [(-1.985, .703)], -.040); c.projector(K, P[0], norm(N[0] * .55 + np.array([.1, -1.0, 0])), .022, False)
        low = [('f', .452, .679), ('f', .60, .664), ('f', .72, .667), ('s', -1.97, .684), ('s', -1.875, .711)]; pr = [(-.0042, -.004), (.0042, -.004), (.0042, .002), (.0024, .0042), (-.0024, .0042), (-.0042, .002)]
        c.lite(K, 'DRL', [('f', .412, .736), ('f', .436, .700)] + low, -.010, pr); c.lite(K, 'Carbon', [('f', .425, .728), ('f', .449, .694)] + [(q[0], q[1], q[2] + .0115) for q in low], -.012, [(-.004, -.030), (.004, -.030), (.004, .004), (-.004, .004)])
        c.lite(K, 'Reflector', [('f', .43, .7345), ('f', .56, .7295), ('f', .68, .724), ('s', -2.02, .733), ('s', -1.92, .737)], -.013, [(-.004, -.028), (.004, -.028), (.004, .003), (-.004, .003)])
        c.lite(K, 'Signal', [('s', -1.985, .7185), ('s', -1.90, .7295), ('s', -1.850, .735)], -.011, [(-.005, -.006), (.005, -.006), (.005, .003), (-.005, .003)])
        for x in np.linspace(.585, .588, 1): pass
        c.merge_lr('Body', K)
    def hexmesh(c, k, mat, view, inside, R, r, off, depth, zmin, zmax, xmax):
        """Honeycomb sheet following the skin, off below it: front webs plus cell walls."""
        sh = c.sh; dx, dz = 1.5 * R, math.sqrt(3) * R; cells = []
        for i in range(-int(xmax / dx) - 1, int(xmax / dx) + 2):
            for j in range(0, int((zmax - zmin) / dz) + 2):
                cells.append((i * dx, zmin + j * dz + (dz / 2 if i % 2 else 0)))
        cells = np.array(cells); cells = cells[inside(cells)]
        a = np.array([math.radians(60 * t) for t in range(6)]); cs = np.stack([np.cos(a), np.sin(a)], 1); ct = np.array(cells); o = (ct[:, None, :] + cs * R).reshape(-1, 2); i_ = (ct[:, None, :] + cs * r).reshape(-1, 2)
        Po, No = c.on(view, o, -off); Pi, Ni = c.on(view, i_, -off); Pi2 = Pi - Ni * depth; n = len(ct); F = []; m = n * 6
        for q in range(n):
            for t in range(6):
                A, B = q * 6 + t, q * 6 + (t + 1) % 6; F += [(A, B, m + B, m + A), (m + A, m + B, 2 * m + B, 2 * m + A)]
        Q = np.concatenate([Po, Pi, Pi2]); nn = np.cross(Q[F[0][1]] - Q[F[0][0]], Q[F[0][2]] - Q[F[0][0]]) @ No[0]
        if nn < 0: F = [f[::-1] for f in F]
        k.arr(Q, F, mat)
    def bars(c, k, mat, zs, hw, off, prof, view='front', n=15):
        """Horizontal bars following the skin: hw(z) = half width."""
        for z in zs:
            x = np.linspace(-hw(z), hw(z), n); P, N = c.on(view, np.stack([x, np.full(n, z)], 1), -off); k.sweep(mat, P, prof, [V(q) for q in N])
    def loop_frame(c, k, mat, chart, o, d_in, off, prof, part=None):
        """Trim strip round (or along part of) an opening."""
        sh = c.sh; q = offs(sh, chart, o, -d_in) if d_in else o; P = sh.at(chart, q); N = sh.nrm(P)
        if part is not None:
            m = part(P); i0 = int(np.argmax(m & ~np.roll(m, 1))); idx = [(i0 + t) % len(P) for t in range(int(m.sum()))]; P, N = P[idx], N[idx]; k.sweep(mat, P + N * off, prof, [V(t) for t in N])
        else: k.add(bm_sweep(P + N * off, prof, [V(t) for t in N], closed_path=True), mat)
    def front_details(c):
        sh = c.sh; k = c.k['Bumper_F']; gz = np.array(SCALE['nose']); rings = dict(c.bf_rings); d = (0, 1, 0)
        for i, (r, dep) in enumerate(((rings[0], .11), (rings[1], .12), (rings[2], .10), (rings[3], .10))): c.duct(k, r, (0, 1, 0) if i < 2 else ((-.5, .85, 0) if i == 2 else (.5, .85, 0)), dep, 'Trim', 'Trim', .03)
        inp = lambda o, gr: (lambda q, oo=offs(sh, 'nose', o, gr): in_poly(proj(sh, 'nose', lift(sh, 'front', q)) * gz, oo * gz))
        c.hexmesh(k, 'Mesh', 'front', inp(c.o_grille, .012), .0235, .0192, .022, .020, .445, .74, .42)
        fr = [(-.010, -.016), (.004, -.016), (.004, .002), (.001, .0055), (-.007, .0055), (-.010, .002)]; c.loop_frame(k, 'Carbon', 'nose', c.o_grille, .004, -.001, fr)
        th = [(-.0035, -.002), (.0035, -.002), (.0035, .0022), (-.0035, .0022)]; c.loop_frame(k, 'Chrome', 'nose', c.o_grille, -.0075, .0015, th, lambda P: P[:, 2] < .655)
        P, N = c.on('front', [(0, .655)], -.004); c.badge(k, P[0], norm(N[0]), .046); c.bars(k, 'Carbon', [.655], lambda z: .37, .012, [(-.006, -.010), (.006, -.010), (.006, .004), (-.006, .004)])
        c.bars(k, 'Trim', [.262, .290, .317], lambda z: .52, .016, [(-.004, -.03), (.005, -.03), (.0035, .006), (-.0035, .006)]); c.bars(k, 'Carbon', [.353], lambda z: .0001 + .0, .0, th) if False else None
        # fog lamps and slats in the air curtains
        K = Kit(); P, N = c.on('front', [(.700, .325)], -.018); c.projector(K, P[0], norm(N[0] * .4 + np.array([0, -1, 0])), .027, False)
        for z, x0, x1 in ((.395, .650, .765), (.445, .650, .775), (.495, .655, .782), (.540, .690, .788)): 
            x = np.linspace(x0 - .02, x1 + .02, 5); P, N = c.on('front', np.stack([x, np.full(5, z)], 1), -.012); K.sweep('Trim', P, [(-.0035, -.03), (.0035, -.03), (.0035, .004), (-.0035, .004)], [V(q) for q in N])
        c.lite(K, 'DRL', [('f', .668, .500), ('f', .745, .562), ('f', .782, .562)], -.002, [(-.004, -.006), (.004, -.006), (.004, .003), (-.004, .003)])
        # parking sensors, tow cover
        for x, z in ((.485, .488), (.860, .0)):
            if z: P, N = c.on('front', [(x, z)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        P, N = c.on('side', [(-1.90, .50)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        c.merge_lr('Bumper_F', K)
        q = ol(sh, 'nose', [('f', .495, .372), ('f', .545, .372), ('f', .545, .420), ('f', .495, .420)], .02, r=.006); c.ribbon(k, 'Trim', 'nose', np.concatenate([q, q[:1]]), .0022, -.0006)
        y = sh.at('front', [(0, .40)])[0][1]; c.plate(k, (0, y - .022, .400), -1, .03); k.box('Trim', (.33, .02, .17), (0, y - .008, .400), .004)
        # lower lip
        c.bars(k, 'Trim', [.196], lambda z: .70, -.002, [(-.010, -.012), (.006, -.012), (.006, .004), (-.004, .014), (-.010, .010)], n=21)
    def rear_details(c):
        sh = c.sh; kb, kt = c.k['Bumper_R'], c.k['Trunk']; K = Kit(); d = norm(np.array([-.36, -.93, 0])); p, ring, R2 = c.pod(K, 'tail', c.o_tail, d, .085, .06, floor='Carbon')
        pr = [(-.0065, -.006), (.0065, -.006), (.0065, .004), (.003, .0065), (-.003, .0065), (-.0065, .004)]
        up = [('r', .605, .902), ('r', .70, .899), ('r', .78, .892), ('s', 2.20, .872), ('s', 2.10, .845)]; lo = [('r', .598, .806), ('r', .70, .803), ('r', .78, .801), ('s', 2.18, .798), ('s', 2.085, .796)]
        c.lite(K, 'Taillight', up, -.010, pr); c.lite(K, 'Taillight', lo, -.010, pr); c.lite(K, 'Taillight', [('s', 2.085, .796), ('s', 2.078, .82), ('s', 2.10, .845)], -.010, pr)
        qu, ql = (proj(sh, 'tail', tags3(sh, L)[0]) for L in (up, lo)); f = np.linspace(max(qu[0, 0], ql[0, 0]) + .03, min(qu[-1, 0], ql[-1, 0]) - .02, 20); zu, zl_ = np.interp(f, qu[:, 0], qu[:, 1]), np.interp(f, ql[:, 0], ql[:, 1])
        for a, z0, z1 in zip(f, zl_, zu): P = sh.at('tail', [(a, z0), (a, (z0 + z1) / 2), (a, z1)]); N = sh.nrm(P); K.sweep('Taillight', P - N * .020, [(-.0020, -.014), (.0020, -.014), (.0020, .002), (-.0020, .002)], V(N[1]))
        c.lite(K, 'Signal', [('r', .62, .872), ('r', .70, .869), ('r', .775, .864)], -.026, [(-.007, -.004), (.007, -.004), (.007, .003), (-.007, .003)]); c.lite(K, 'Headlight', [('r', .62, .836), ('r', .70, .834)], -.026, [(-.007, -.004), (.007, -.004), (.007, .003), (-.007, .003)])
        # rear reflectors, sensors
        P, N = c.path([('r', .62, .395), ('r', .70, .395), ('r', .77, .397)], .0005, .02); K.sweep('Taillight', P, [(-.010, -.004), (.010, -.004), (.010, .002), (-.010, .002)], [V(q) for q in N])
        for x in (.30, .66): P, N = c.on('rear', [(x, .525)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        c.merge_lr('Body', K)
        # lid light bar
        c.duct(kt, c.bar_ring, (0, -1, 0), .030, 'Carbon', 'Carbon', .0); q = offs(sh, 'lid', c.o_bar, -.0012); p = Panel(sh, 'lid', q, (), (), np.array([(x, np.arctan2(.0726, 2.46 - sh.lid_ax[0])) for x in np.linspace(-.5, .5, 9)]), .02, off=.0012); p.emit(kt, 'Lens')
        for z in (.890, .857): P, N = c.path([('r', -.562, z), ('r', 0, z), ('r', .562, z)], -.012, .06); kt.sweep('Taillight', P, pr, [V(q) for q in N])
        for x in np.linspace(-.54, .54, 37): P, N = c.on('rear', [(x, .884), (x, .863)], -.020); kt.sweep('Taillight', P, [(-.0022, -.010), (.0022, -.010), (.0022, .002), (-.0022, .002)], V(N[0]))
        P, N = c.on('rear', [(0, .982)]); c.badge(kt, P[0] + N[0] * .001, N[0], .040)
        # plate recess
        rings = dict(c.br_rings); r = rings[0]; c.duct(kb, r, (0, -1, 0), .030, 'Trim', 'Trim', .03); y = r[:, 1].max() - .030; c.plate(kb, (0, y + .0, .553), 1, 0); 
        for x in (-.07, .07): kb.box('Headlight', (.035, .012, .008), (x, y + .012, .640), .002)
        kb.box('Trim', (.20, .020, .014), (0, y + .012, .646), .004); kb.cyl('Carbon', (.125, y + .008, .640), (.125, y + .022, .632), .009, .008, 12)
        # diffuser and exhausts
        c.duct(kb, rings[1], (0, -1, .05), .16, 'Trim', 'Trim', .05); yb = sh.at('rear', [(0, .27)])[0][1]
        for x in (-.30, -.18, -.06, .06, .18, .30): kb.hull('Carbon', [(x + s * .004, y_, z) for s in (-1, 1) for y_, z in ((yb - .16, .315), (yb - .004, .312), (yb + .004, .236), (yb - .02, .205), (yb - .16, .22))], .0015)
        for s in (1, -1):
            P, N = c.on('rear', [(s * .465, .268)]); y1 = P[0][1] + .010; prof = [V((.056 * math.copysign(abs(math.cos(a))**.6, math.cos(a)), .034 * math.copysign(abs(math.sin(a))**.6, math.sin(a)), 0)) for a in np.linspace(0, 2 * PI, 28, endpoint=False)]
            mk = lambda q, yy: [(s * .465 + p_.x * q, yy, .268 + p_.y * q) for p_ in prof]; kb.add(bm_rings([mk(1, y1 - .12), mk(1, y1 - .002), mk(.985, y1), mk(.93, y1), mk(.92, y1 - .004), mk(.90, y1 - .07)], False, False), 'Chrome'); kb.add(bm_rings([mk(.91, y1 - .065), mk(.01, y1 - .064)], False, False), 'Trim')
    def build_shell(c):
        c.body_sides(); c.door('Door_F', 'Glass_F', c.o_FL, c.w_FL); c.door('Door_R', 'Glass_R', c.o_RL, c.w_RL); c.hood(); c.roof(); c.lid(); c.bumpers(); c.fixed_glass(); c.front_lamps(); c.front_details(); c.rear_details()

    rear_glass_parent = None; hip_dz = .02; m_door = m_roof = 'Paint'
    def hinges(c):
        sh = c.sh; y, z = float(c.yF(.58)), .58; yb = float(c.yB(.60)); P = lift(sh, 'side', [(y, z), (yb, .60)]); a = lift(sh, 'top', [(0, c.yc(0))])[0]; b = lift(sh, 'top', [(0, 1.915)])[0]
        return {'Door_F': P[0], 'Door_R': P[1], 'Hood': a, 'Trunk': b, 'Bumper_F': (0, c.y_front + .12, .47), 'Bumper_R': (0, c.y_rear - .12, .46)}
    def build_all(c):
        c.kl, c.kr = Kit(), Kit()
        c.build_shell(); c.wheels(); c.wells(); c.underbody(); c.cowl(); c.mirrors(); c.handles(); c.fuel_door(); c.antenna(); c.cabin(); c.engine_bay(); c.boot()

# ------------------------------------------------------------------ objects, LODs, export
def mirror_kit(k):
    m = Kit(); m.merge(k, Matrix.Diagonal((-1, 1, 1, 1))); return m
def join_mesh(objs, name):
    """World-space copy of several objects as one mesh object."""
    bm = bmesh.new()
    for o in objs:
        me = o.data.copy(); me.transform(o.matrix_world); mp = [MAT_ORDER.index(m.name) for m in me.materials]
        idx = np.empty(len(me.polygons), np.int32); me.polygons.foreach_get('material_index', idx); me.polygons.foreach_set('material_index', np.array(mp, np.int32)[idx]); bm.from_mesh(me); bpy.data.meshes.remove(me)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
def decimate(ob, target, deg=40):
    """Decimate to a triangle budget, then fresh sharp edges and weighted normals."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for l in list(bm.loops.layers.float_vector.values()): bm.loops.layers.float_vector.remove(l)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0016); bmesh.ops.triangulate(bm, faces=bm.faces); bm.to_mesh(ob.data); bm.free(); me = ob.data
    for a in ('custom_normal', 'sharp_edge', 'sharp_face'):
        if a in me.attributes: me.attributes.remove(me.attributes[a])
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    if n > target:
        m = ob.modifiers.new('D', 'DECIMATE'); m.ratio = target / n * .985; m.use_collapse_triangulate = True; apply_mods(ob)
    me = ob.data; bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges); bmesh.ops.triangulate(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = True
    bm.to_mesh(me); bm.free(); me.set_sharp_from_angle(angle=math.radians(deg)); m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob); prune(ob)
def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')
def assemble(c):
    """Kits -> named objects with hinge origins; returns {name: object}."""
    O = {}; k = c.k; h = c.hinges()
    O['Body'] = finish(k['Body'], 'Body')
    for n in ('Hood', 'Trunk', 'Bumper_F', 'Bumper_R'): O[n] = finish(k[n], n, h[n])
    O['Glass_Windshield'] = finish(k['Glass_Windshield'], 'Glass_Windshield'); O['Glass_Rear'] = finish(k['Glass_Rear'], 'Glass_Rear')
    if c.rear_glass_parent: g = O['Glass_Rear']; g.parent = O[c.rear_glass_parent]; g.location = -O[c.rear_glass_parent].location
    for s, side in ((1, 'L'), (-1, 'R')):
        for d, e in (('F', 'Door_F'), ('R', 'Door_R')):
            kd = k[e] if s > 0 else mirror_kit(k[e]); kg = k['Glass_' + d] if s > 0 else mirror_kit(k['Glass_' + d]); p = V(h[e]); p.x *= s
            st = getattr(c, 'star', {}).get(s)
            if d == 'R' and st is not None: m = Kit(); m.merge(kd); m.merge(st); kd = m
            if s < 0 and d == 'F' and c.kr.F: kd.merge(c.kr)
            if s > 0 and d == 'F' and c.kl.F: m = Kit(); m.merge(kd); m.merge(c.kl); kd = m
            do = O[f'Door_{d}{side}'] = finish(kd, f'Door_{d}{side}', p); go = O[f'Glass_{d}{side}'] = finish(kg, f'Glass_{d}{side}', p); go.parent = do; go.location = (0, 0, 0)
        for ax, ya in (('F', c.sh.ax_f), ('R', c.sh.ax_r)):
            for kw, sfx in ((c.wheel_kit, ''), (c.wheel_lod, '_L1')):
                w = finish(kw if s > 0 else mirror_kit(kw), f'Wheel_{ax}{side}{sfx}', (0, 0, 0)); O[w.name] = w
                if sfx: w.parent = O[f'Wheel_{ax}{side}']; w.location = (0, 0, 0)
                else: w.location = (s * c.wheel_x, ya, c.sh.wheel_r)
    O['Seat'] = empty('Seat', (c.seat_x, c.seat_y, c.seat_z + c.hip_dz)); bpy.context.view_layer.update(); return O
def make_lod(O, target=8800):
    src = [o for n, o in O.items() if o.type == 'MESH' and not n.startswith('Wheel') and not n.endswith('_L1')]; l = join_mesh(src, 'Body_L1'); decimate(l, target); O['Body_L1'] = l; return l
def report(name, O):
    tot = 0
    for n, o in O.items():
        if o.type == 'MESH':
            p = np.array([(o.matrix_world @ v.co)[:] for v in o.data.vertices]); t = tris(o); tot += t if not n.endswith('_L1') and not n.startswith('Wheel') else 0
            log(name, n, 'tris', t, 'origin', [round(x, 3) for x in o.matrix_world.translation], 'min', np.round(p.min(0), 3).tolist(), 'max', np.round(p.max(0), 3).tolist())
        else: log(name, n, 'EMPTY', [round(x, 3) for x in o.matrix_world.translation])
    log(name, 'TOTAL non-LOD tris without wheels', tot, '| wheel', tris(O['Wheel_FL'])); return tot

# ------------------------------------------------------------------ police and taxi
def text_tris(txt, size, bold=0.0, cut=.05):
    """Text as 2D vertices / triangles (u right, v up), centred on its width, cut on a grid so it can follow the skin."""
    cu = bpy.data.curves.new('txt', 'FONT'); cu.body = txt; cu.size = size; cu.resolution_u = 3; cu.offset = bold; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.space_character = 1.06; ob = bpy.data.objects.new('txt', cu); bpy.context.scene.collection.objects.link(ob); bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(ob); bm = bmesh.new(); bm.from_mesh(me); bpy.data.meshes.remove(me); xs = [v.co.x for v in bm.verts]; ys = [v.co.y for v in bm.verts]
    for ax, lo, hi in ((0, min(xs), max(xs)), (1, min(ys), max(ys))):
        for t in np.arange(lo + cut, hi, cut):
            co = [0, 0, 0]; no = [0, 0, 0]; co[ax] = t; no[ax] = 1; bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=co, plane_no=no, dist=1e-5)
    bmesh.ops.triangulate(bm, faces=bm.faces); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.verts.index_update(); P = np.array([v.co[:2] for v in bm.verts]); F = [tuple(v.index for v in f.verts) for f in bm.faces]; bm.free(); return P, F
def decal(c, k, mat, view, side, ctr, P, F, off=.0016):
    """Flat artwork laid on the skin, readable from outside. side: +1 / -1 for the left / right flank (view 'side'), ignored for 'rear'."""
    sh = c.sh
    if view == 'side': q = np.stack([ctr[0] + side * P[:, 0], ctr[1] + P[:, 1]], 1)
    elif view == 'rear': q = np.stack([ctr[0] - P[:, 0], ctr[1] + P[:, 1]], 1)
    else: q = np.stack([ctr[0] + P[:, 0], ctr[1] + P[:, 1]], 1)
    X = lift(sh, view, q); N = sh.nrm(X); X = X + N * off
    if view == 'side' and side < 0: X = X * (-1, 1, 1); N = N * (-1, 1, 1)
    f0 = np.cross(X[F[0][1]] - X[F[0][0]], X[F[0][2]] - X[F[0][0]]) @ N[F[0][0]]; k.arr(X, F if f0 > 0 else [f[::-1] for f in F], mat, N)
class PoliceCar(SedanCar):
    kind = 'police'; rim_style = 'steel'; m_door = m_roof = 'Paint2'; waist = 'Trim'; seat_mat = 'Interior'
    def extras(c):
        sh = c.sh; B = c.k['Body']; P, F = text_tris('POLICE', .255, .006)
        for s, kk in ((1, c.kl), (-1, c.kr)):
            decal(c, kk, 'Paint', 'side', s, (-.315, .600), P, F); P2, F2 = text_tris('EMERGENCY 911', .062, .001); decal(c, B, 'Paint2', 'side', s, (1.80, .745), P2, F2, .0022)
        P3, F3 = text_tris('POLICE', .105, .003); decal(c, c.k['Trunk'], 'Paint2', 'rear', 1, (0, .772), P3, F3, .0035)
        P4, F4 = text_tris('K-27', .19, .004); decal(c, B, 'Trim', 'top', 1, (0, .62), P4, F4)
        # six point star on the rear doors
        st = [(.085 * (1 if i % 2 == 0 else .52) * math.sin(PI * i / 6), .085 * (1 if i % 2 == 0 else .52) * math.cos(PI * i / 6)) for i in range(12)]; Ps = np.array(st + [(0, 0)]); Fs = [((i + 1) % 12, i, 12) for i in range(12)]
        for s in (1, -1):
            kk = Kit(); decal(c, kk, 'Paint', 'side', s, (.62, .60), Ps * 1.25, Fs, .0012); decal(c, kk, 'Chrome', 'side', s, (.62, .60), Ps, Fs, .0020); c.star = getattr(c, 'star', {}); c.star[s] = kk
        # light bar
        z = float(sh.at('top', [(0, .24)])[0][2]) + .022; y = .24; B.add(bm_prism(rpoly([(-.56, -.115), (.56, -.115), (.585, -.03), (.585, .06), (.54, .125), (-.54, .125), (-.585, .06), (-.585, -.03)], .03, 3), 0, .024, .006), 'Trim', T(0, y, z)); z += .024
        for i in range(10):
            x = -.5175 + i * .115; m = 'SirenBlue' if x < -.06 else ('SirenRed' if x > .06 else 'Headlight'); B.add(bm_prism(rpoly([(-.054, -.105), (.054, -.105), (.054, .112), (-.054, .112)], .012, 2), 0, .044, .010, 1), m, T(x, y, z))
            for yy, s in ((-.098, -1), (.105, 1)): B.box('Reflector', (.080, .010, .022), (x, y + yy + s * .003, z + .020))
        for s, m in ((1, 'SirenRed'), (-1, 'SirenBlue')): B.add(bm_prism(rpoly([(0, -.07), (.030, -.03), (.030, .055), (0, .09)], .012, 2), 0, .044, .008), m, T(s * .572, y, z) @ Matrix.Diagonal((s, 1, 1, 1)))
        B.add(bm_prism(rpoly([(-.55, -.10), (.55, -.10), (.575, -.03), (.575, .05), (.53, .11), (-.53, .11), (-.575, .05), (-.575, -.03)], .03, 3), .044, .052, .003), 'Carbon', T(0, y, z))
        for s in (1, -1): P_ = sh.at('top', [(s * .50, y)])[0]; B.hull('Trim', [(s * .46, y - .04, P_[2] - .004), (s * .54, y - .04, P_[2] - .03), (s * .46, y + .04, P_[2] - .004), (s * .54, y + .04, P_[2] - .03), (s * .46, y - .03, z - .02), (s * .53, y - .03, z - .02), (s * .46, y + .03, z - .02), (s * .53, y + .03, z - .02)], .004)
        # push bar
        K = Kit(); yb = c.y_front - .085; pr = [(-.022, -.018), (.022, -.018), (.022, .014), (.012, .024), (-.012, .024), (-.022, .014)]
        K.sweep('Trim', [(.235, yb + .075, .285), (.235, yb + .010, .33), (.235, yb - .002, .45), (.235, yb + .012, .70), (.235, yb + .050, .775), (.235, yb + .085, .785)], pr, [V((0, -1, -.6)), V((0, -1, -.3)), V((0, -1, 0)), V((0, -1, .1)), V((0, -.7, .7)), V((0, 0, 1))]); K.box('Rubber', (.030, .010, .30), (.235, yb - .026, .54), .004); K.box('Trim', (.05, .16, .06), (.235, yb + .10, .36), .006)
        K.tube('Trim', [(.235, yb + .02, .71), (.40, yb + .055, .70), (.60, yb + .135, .665), (.700, yb + .22, .60), (.72, yb + .26, .50), (.66, yb + .21, .40), (.45, yb + .07, .36), (.235, yb + .02, .37)], .017, 8); c.merge_lr('Bumper_F', K); k = c.k['Bumper_F']
        for zz in (.36, .735): k.box('Trim', (.47, .030, .050), (0, yb + .012, zz), .008)
        for zz in (.60, .66): k.box('Trim', (.47, .012, .012), (0, yb + .014, zz), .003)
        for s in (1, -1): k.box('SirenRed' if s > 0 else 'SirenBlue', (.11, .016, .030), (s * .12, yb - .012, .735), .004)
        # spot lamp on the driver's A pillar, grille strobes, antennas
        q = c.on('side', [(c.yA + .055, 1.005)], .0)[0][0]; e = q + [.095, -.07, .075]; B.tube('Chrome', [q - [.01, 0, 0], q + [.035, -.02, .03], e], .010, 8); ax = V((.10, -1, .02)).normalized(); M = T(e) @ align(ax); B.lathe('Trim', [(-.085, 0), (-.083, .030), (-.05, .062), (.02, .074), (.030, .074)], M, 22); B.lathe('Chrome', [(.026, .075), (.034, .075), (.036, .069), (.030, .067)], M, 22); B.lathe('Reflector', [(.030, .067), (.0, .050), (-.02, .0)], M, 20); B.lathe('Lens', [(.033, .068), (.037, .04), (.038, 0)], M, 18); B.sphere('Headlight', .014, tuple(V(e) + ax * .004), u=10, v=6)
        for x, y_, h, kn in ((.22, .86, .34, 'Body'), (-.20, .95, .30, 'Body'), (.34, 2.06, .46, 'Trunk')): p = sh.at('top', [(x, y_)])[0]; kk = c.k[kn]; kk.lathe('Trim', [(0, .022), (.012, .020), (.020, .010), (.03, .008), (.032, 0)], T(p - [0, 0, .002]), 14); kk.tube('Trim', [p + [0, 0, .02], p + [0, .02, h * .6], p + [0, .05, h]], [.0040, .0032, .0022], 5)
        # prisoner cage behind the front seats, laptop, console radio
        y0 = c.seat_y + .335; w = .62
        for zz, ww in ((.50, .64), (.88, .64), (1.285, .50)): B.tube('Trim', [(-ww, y0, zz), (ww, y0, zz)], .014, 8)
        for s in (1, -1): B.tube('Trim', [(s * .64, y0, .35), (s * .64, y0, .90), (s * .50, y0, 1.285)], .014, 8)
        for x in np.arange(-.56, .57, .07): B.tube('Mesh', [(x, y0, .88), (x * .86, y0, 1.28)], .0035, 4)
        for zz in np.arange(.94, 1.28, .06): ww = .64 - .14 * (zz - .88) / .40; B.tube('Mesh', [(-ww, y0 - .004, zz), (ww, y0 - .004, zz)], .0035, 4)
        B.box('Trim', (1.26, .016, .40), (0, y0, .69), .004); B.box('Trim', (.30, .22, .018), (.02, c.dash_y + .22, .70), .004, (0, 0, .25)); B.box('Trim', (.30, .016, .20), (.045, c.dash_y + .115, .80), .004, (.25, 0, .25)); M = T(.045, c.dash_y + .124, .80) @ Rm(.25, 0, .25); quad_in(B, 'Screen', *[M @ V((x, .0095, z_)) for x, z_ in ((-.135, -.085), (.135, -.085), (.135, .085), (-.135, .085))], (0, 1, 0)); B.cyl('Trim', (.02, c.dash_y + .24, .55), (.02, c.dash_y + .22, .70), .016, seg=10)
        for j in range(2): B.box('Trim', (.16, .05, .05), (0, c.dash_y + .06, .60 + j * .055), .004); B.box('Screen', (.05, .004, .016), (.03, c.dash_y + .087, .60 + j * .055), .001)
    def build_all(c): SedanCar.build_all(c); c.extras()
class TaxiCar(SedanCar):
    kind = 'taxi'; rim_style = 'multi'; waist = 'Trim'; m_mirror = 'Paint'
    def extras(c):
        sh = c.sh; B = c.k['Body']; sc = np.array(SCALE['sec']); q = .042; zb = .545
        # checker stripe on the flanks
        for n, o in (('Door_F', c.o_FL), ('Door_R', c.o_RL), ('Body', c.o_fender), ('Body', c.o_side)):
            k = c.k[n]; po = offs(sh, 'sec', o, -.010) * sc; Ps, Fs = [], []
            for i in range(-60, 70):
                for j in (0, 1, 2):
                    if (i + j) % 2: continue
                    y0, z0 = i * q, zb + j * q; pts = np.array([(y0 + a * q / 2, z0 + b * q / 2) for b in range(3) for a in range(3)]); uv = proj(sh, 'sec', lift(sh, 'side', pts))
                    if not (-2.3 < y0 < 2.3) or not in_poly(uv * sc, po).all(): continue
                    if min(math.hypot(y0 + q / 2 - sh.ax_f, z0 - sh.wheel_r), math.hypot(y0 + q / 2 - sh.ax_r, z0 - sh.wheel_r)) < sh.arch_r + .05: continue
                    if n == 'Body' and not (-1.02 < y0 < -.84 or False): continue
                    b = len(Ps) ; Ps += pts.tolist(); Fs += [(b + r * 3 + a, b + r * 3 + a + 1, b + r * 3 + a + 4, b + r * 3 + a + 3) for r in range(2) for a in range(2)]
            if Fs: X = lift(sh, 'side', Ps); N = sh.nrm(X); k.arr(X + N * .0013, Fs, 'Trim', N, None, n == 'Body')
        P, F = text_tris('TAXI', .145, .004)
        for s, kk in ((1, c.kl), (-1, c.kr)): decal(c, kk, 'Trim', 'side', s, (-.33, .440), P, F)
        P2, F2 = text_tris('4T27', .085, .002); decal(c, c.k['Trunk'], 'Trim', 'rear', 1, (-.40, .768), P2, F2); P3, F3 = text_tris('TAXI', .085, .002); decal(c, c.k['Trunk'], 'Trim', 'rear', 1, (.40, .768), P3, F3)
        # roof sign
        y = .28; z = float(sh.at('top', [(0, y)])[0][2]); B.add(bm_prism(rpoly([(-.30, -.10), (.30, -.10), (.30, .10), (-.30, .10)], .03, 3), -.012, .022, .006), 'Trim', T(0, y, z)); z += .020
        mk = lambda w, d, zz: [V((w * a, y + d * b, zz)) for a, b in rpoly([(-1, -1), (1, -1), (1, 1), (-1, 1)], .16, 2)]; loft(B, [mk(.265, .078, z), mk(.262, .075, z + .04), mk(.235, .052, z + .135), mk(.225, .044, z + .145), mk(.20, .03, z + .150)], 'TaxiSign', None, 'TaxiSign')
        Pt, Ft = text_tris('TAXI', .125, .004, 9)
        for s in (-1, 1):
            a = math.atan2(.023, .095); X = np.array([(s * -1 * u if s > 0 else u, y + s * (.0640 - v * math.sin(a) + .0016), z + .085 + v * math.cos(a)) for u, v in Pt]); f0 = np.cross(X[Ft[0][1]] - X[Ft[0][0]], X[Ft[0][2]] - X[Ft[0][0]])[1] * s; B.arr(X, Ft if f0 > 0 else [f[::-1] for f in Ft], 'Trim')
        for s in (1, -1): B.box('Signal', (.014, .05, .02), (s * .2515, y, z + .05), .003)
        # fare meter, partition screen
        B.box('Trim', (.13, .05, .06), (-.12, c.dash_y - .06, .985), .008); quad_in(B, 'Screen', (-.175, c.dash_y - .034, .965), (-.065, c.dash_y - .034, .965), (-.065, c.dash_y - .034, 1.005), (-.175, c.dash_y - .034, 1.005), (0, 1, 0))
        y0 = c.seat_y + .345; B.box('Trim', (1.2, .014, .30), (0, y0, .62), .004); B.box('Lens', (1.06, .008, .44), (0, y0, 1.0), .002); B.tube('Trim', [(-.62, y0, .50), (-.62, y0, .92), (-.50, y0, 1.24), (.50, y0, 1.24), (.62, y0, .92), (.62, y0, .50)], .011, 6)
    def build_all(c): SedanCar.build_all(c); c.extras()

# ------------------------------------------------------------------ SUV
class Suv(Shape):
    ax_f, ax_r, wheel_r, arch_r = -1.40, 1.40, .368, .414
    sec_ax = (.22, .90); nose_y, tail_y = -1.62, 1.62; lid_ax = (1.55, 1.06); bon_ax = (-1.3, .55)
    fl_f, fl_r, lip = .012, .012, .0; house_z, back_n, wind_n = .98, .60, .86; handles = ((.035, .925), (.985, .945)); y_deck = 2.22; z_clad = .425
    W = Sp([(-2.35, .818), (-2.1, .866), (-1.85, .904), (-1.4, .930), (-.9, .934), (-.2, .936), (.5, .940), (1.0, .944), (1.4, .946), (1.8, .934), (2.1, .908), (2.35, .872), (2.5, .845)])
    zc = Sp([(-2.35, .885), (-2.0, .915), (-1.4, .945), (-.8, .965), (0, .985), (.8, 1.005), (1.4, 1.022), (2.0, 1.045), (2.5, 1.062)])
    zl = Sp([(-2.35, .560), (-1.85, .555), (-1.4, .535), (-1.0, .520), (0, .530), (.9, .555), (1.4, .58), (2.1, .60), (2.5, .60)])
    zs = Sp([(-2.4, .27), (-1, .27), (1, .27), (2.6, .30)]); zbot = Sp([(-2.4, .205), (-1.9, .205), (-1, .215), (1, .215), (1.9, .22), (2.6, .26)])
    zh = Sp([(-2.35, .70), (-1.4, .72), (0, .755), (1.4, .80), (2.5, .83)]); zb = Sp([(-2.4, 1.00), (-1.4, 1.045), (-.8, 1.065), (0, 1.080), (1.0, 1.100), (1.6, 1.118), (2.5, 1.15)])
    i_s = Sp([(-2.4, .05), (-1.0, .060), (1.0, .060), (2.6, .06)]); m_s = Sp([(-2.4, -.30), (2.6, -.30)])
    i_l = Sp([(-2.4, .010), (-1.4, .006), (0, .006), (1.4, .006), (2.6, .012)]); m_lb = Sp([(-2.4, -.10), (-1, -.12), (1, -.12), (2.6, -.10)]); m_la = Sp([(-2.4, .05), (-1.4, .09), (0, .17), (1, .15), (1.6, .09), (2.6, .05)])
    i_h = Sp([(-2.4, .012), (-1.4, .018), (-.5, .030), (.5, .031), (1.4, .020), (2.6, .014)]); m_h = Sp([(-2.4, -.01), (0, -.015), (2.6, -.01)])
    m_cb = Sp([(-2.4, -.10), (-1.9, -.18), (-1.2, -.30), (0, -.36), (1.2, -.36), (2.0, -.30), (2.6, -.22)]); m_ca = Sp([(-2.4, .20), (-1.4, .24), (0, .27), (1.4, .27), (2.6, .28)])
    i_b = Sp([(-2.4, .085), (-1.4, .048), (-.8, .040), (0, .038), (1.0, .038), (1.6, .038), (2.5, .05)]); m_b = Sp([(-2.4, 1.2), (-1.4, .80), (-.6, .60), (1, .60), (2.5, .9)])
    zt = Sp([(-2.40, .925), (-2.22, .962), (-2.05, .992), (-1.8, 1.030), (-1.4, 1.075), (-1.1, 1.104), (-.8, 1.126), (-.3, 1.145), (.6, 1.165), (1.3, 1.180), (1.8, 1.185), (2.2, 1.178), (2.6, 1.165)])
    cr = Sp([(-2.4, .044), (-1.8, .038), (-1.2, .036), (-.6, .042), (.2, .05), (1.2, .05), (1.8, .05), (2.6, .05)]); xd = Sp([(-2.4, .40), (-2.1, .45), (-1.4, .54), (-.8, .610)])
    def top(s, x, y):
        d = np.maximum(x - s.xd(y), 0); hood = 1 - sstep(-.75, -.4, y); return s.zt(y) - s.cr(y) * (x / .74)**2.2 - hood * (.055 * d + .05 * d * d) - .5 * np.maximum(x - .80, 0)**2
    yF = Pl([(.12, -2.12), (.215, -2.195), (.262, -2.272), (.295, -2.288), (.420, -2.262), (.560, -2.296), (.700, -2.294), (.84, -2.278), (.92, -2.258), (.98, -2.232), (1.06, -2.19), (1.2, -2.10)])
    f_lines = (.262, .295, .420, .560)
    def front(s, x, z): return s.yF(z) + .070 * (x / .62)**2.2 + (.19 + .06 * (z - .5)) * (x / .88)**9
    def k_front(s, z): return .12 - .065 * sstep(.84, .95, z)
    yR = Pl([(.12, 2.22), (.26, 2.345), (.335, 2.412), (.56, 2.450), (.690, 2.452), (.735, 2.440), (.765, 2.402), (.90, 2.386), (1.06, 2.368), (1.14, 2.352), (1.3, 2.30), (1.5, 2.22)])
    r_lines = (.335, .56, .690, .735, .765, .90)
    def rear(s, x, z): return s.yR(z) - .060 * (x / .62)**2.2 - .12 * (x / .88)**8
    def k_rear(s, z): return .10 - .05 * sstep(1.0, 1.12, z)
    def k_top(s, y): return .070
    xg = Sp([(-1.2, .805), (-.8, .848), (-.2, .872), (.4, .878), (1.0, .872), (1.5, .858), (2.0, .826), (2.4, .785)])
    def gside(s, y, z): h = z - 1.078; return s.xg(y) - np.where(h > 0, .30 * h + .30 * h * h, -.7 * h)
    zr = Sp([(-.6, 1.55), (-.1, 1.632), (.2, 1.660), (.6, 1.676), (1.0, 1.676), (1.5, 1.658), (2.0, 1.622), (2.4, 1.580)])
    def roof(s, x, y): return s.zr(y) - .046 * (x / .58)**2.0
    zw = Sp([(-1.2, .955), (-.93, 1.122), (-.6, 1.328), (-.2, 1.566), (.1, 1.73), (.5, 1.93)])
    def wind(s, x, y): return s.zw(y) - .135 * x * x - .024 * (x / .64)**4
    zk = Sp([(1.4, 2.50), (1.8, 1.96), (2.0, 1.665), (2.2, 1.375), (2.36, 1.12), (2.6, .72)])
    def back(s, x, y): return s.zk(y) - .16 * x * x - .05 * (x / .62)**4
    k_head, k_tail = .08, .07
    def k_rail(s, y): return .12
    def k_join(s, x, y): return .010 + .026 * np.maximum(sstep(-.62, -.15, y), sstep(.75, .82, x))
    def house_zf(s, y): return .98 + .155 * sstep(1.85, 2.18, y)
    def cladm(s, y, z):
        m = 1 - sstep(s.z_clad - .004, s.z_clad + .004, z)
        for ya in (s.ax_f, s.ax_r): m = np.maximum(m, 1 - sstep(s.arch_r + .058, s.arch_r + .066, np.hypot(y - ya, z - s.wheel_r)))
        return m
    def side_extra(s, y, z): return Shape.side_extra(s, y, z) + .009 * s.cladm(y, z)

class SuvCar(SedanCar):
    kind = 'suv'; y_hf, yj0, yj1, y_shelf, y_cend, y_ctop, y_head, z_bay, H_z, boot_box = -2.01, -.86, 2.02, 2.26, 2.0, 1.30, -.02, .975, .95, (1.30, 2.22, .54, .70, 1.08)
    z_under, x_sill, y_front, y_rear, z_exh, fuel, fin_y, fin_mat = .235, .86, -2.295, 2.452, .325, (1.78, .93), 1.55, 'Paint'; z_sill = .300; z_bot = .262; waist = 'Chrome'
    wheel_x, rim_r, tyre_w, rim_style = .795, .2540, .245, 'y5'; seat_x, seat_y, seat_z, dash_y, rear_y, z_floor, seat_mat, z_cowl = .375, .06, .66, -.44, .93, .375, 'Leather', 1.02
    dash_dz = .165; card_dz = .155; hip_dz = .03; y_sill, a_gapr, a_gapf, a_sill, y_sill_f, z_f1, y_rr = .95, 31.0, 142.5, -15, -.96, 1.0, 1.96; seam_f = [('s', -.790, 1.040), ('t', .778, -.925)]; h_in = ('f', .470, .9420)
    z_bf, a_bf, z_br, a_br, zs_bf, zs_br = .238, 200, (.290, .788), -11, (.28, .35, .39, .46, .51, .60, .65, .72, .77, .82, .87, .91), (.31, .37, .43, .48, .52, .60, .64, .71, .75, .79, .83, .87); z_seatbelt, z_wall = 1.36, 1.09; rear_glass_parent = 'Trunk'
    def shape(c): return Suv()
    def clad(c, P): return c.sh.cladm(P[:, 1], P[:, 2]) > .5
    def bump_feats(c, chart):
        """Cladding edge lines on a bumper: the arch bands and (rear) the sill line."""
        sh = c.sh; ya = sh.ax_f if chart == 'nose' else sh.ax_r; a0, a1 = (math.radians(128), math.radians(198)) if chart == 'nose' else (math.radians(-12), math.radians(46)); out = []
        for r in (sh.arch_r + .055, sh.arch_r + .069):
            uv = proj(sh, chart, lift(sh, 'side', [(ya + r * math.cos(a), sh.wheel_r + r * math.sin(a)) for a in np.linspace(a0, a1, 22)]))
            for s in (1, -1): out.append(uv * (s, 1))
        if chart == 'tail': out += [np.array([(a, sh.z_clad + e) for a in c.phis]) for e in (-.006, .006)]
        return out
    def lines(c):
        sh = c.sh; A, Rr, w = sh.ax_f, sh.arch_r, sh.wheel_r
        c.yB = Sp([(.20, .168), (.30, .170), (.70, .172), (1.08, .185), (1.65, .225)]); c.yF = Sp([(.20, -.822), (.30, -.823), (.68, -.840), (.92, -.832), (1.03, -.800)])
        c.DT = lambda y: sh.drop(y, .060); c.zd = Sp([(-.9, 1.066), (-.2, 1.076), (.4, 1.084), (1.0, 1.094), (1.6, 1.108), (2.2, 1.125)])
        y = np.linspace(-.95, -.2, 300); c.yA = float(y[np.argmax(c.DT(y) > 1.078)])
        top = lambda a, b, n: [('s', float(q), float(z)) for q, z in zip(np.linspace(a, b, n), c.DT(np.linspace(a, b, n)))]
        B = lambda a, b, n: [('s', float(c.yB(z)), z) for z in np.linspace(a, b, n)]; yt = c.yt = .218; zt = float(c.DT(yt)); F = c.Fl = lambda a, b, n: [('s', float(c.yF(z)), z) for z in np.linspace(a, b, n)]
        c.o_FL = ol(sh, 'sec', [('s', -.823, c.z_sill), ('s', -.3, c.z_sill), ('s', float(c.yB(c.z_sill)), c.z_sill)] + B(.40, zt - .04, 11) + top(yt, c.yA + .03, 16) + [('s', c.yA - .02, 1.062), ('s', -.790, 1.040)] + F(1.0, .36, 9), .06)
        c.o_RL = ol(sh, 'sec', [('s', float(c.yB(c.z_sill)), c.z_sill), ('s', .55, c.z_sill), ('s', .895, c.z_sill)] + arc(sh.ax_r, w, Rr + .085, 188, 132, 8) + [('s', 1.130, .90), ('s', 1.185, 1.00), ('s', 1.235, 1.10), ('s', 1.245, 1.25)] + top(1.225, yt, 15) + B(zt - .04, .40, 11), .06)
        fr = .034; G = lambda y: float(sh.drop(y, .060 + fr)); bl = lambda y: float(c.zd(y)) + .016; yb = lambda z, d: float(c.yB(z)) + d; sail = c.yA + .13
        c.w_FL = ol(sh, 'sec', [('s', sail, bl(sail)), ('s', -.2, bl(-.2)), ('s', yb(1.10, -.052), bl(.13)), ('s', yb(G(.15), -.058), G(.15))] + [('s', q, G(q)) for q in np.linspace(.10, sail + .08, 10)], .06, r=.014)
        c.w_RL = ol(sh, 'sec', [('s', yb(1.10, .052), bl(.24)), ('s', .7, bl(.7)), ('s', 1.165, bl(1.16)), ('s', 1.185, 1.25)] + [('s', q, G(q)) for q in np.linspace(1.165, .33, 10)] + [('s', yb(G(.30), .052), G(.30))], .06, r=.016)
        c.w_Q = ol(sh, 'sec', [('s', 1.305, bl(1.3)), ('s', 1.62, bl(1.62)), ('s', 1.885, bl(1.88) + .012), ('s', 1.800, 1.33), ('s', 1.715, float(c.DT(1.715)) - .034), ('s', 1.50, float(c.DT(1.50)) - .030), ('s', 1.300, float(c.DT(1.30)) - .030)], .06, r=.022)
        c.xh = Sp([(-2.2, .705), (-1.9, .732), (-1.4, .750), (-1.0, .760), (-.75, .765)])
        c.H = [('f', 0, .950), ('f', .18, .949), ('f', .36, .946), ('f', .52, .940), ('f', .64, .934), ('f', .722, .929)]; c.Hs = [('s', -2.0, .932), ('s', -1.92, .935)]; c.tipf = (-1.815, .938)
        c.yc = lambda x: -.990 + .062 * (x / .765)**2; c.yw = lambda x: c.yc(x) + .078; c.xr = Sp([(-.2, .585), (.3, .565), (.8, .560), (1.4, .565), (2.0, .580)])
        # lamps: tall blade shaped
        c.hl_low = [('f', .500, .815), ('f', .64, .798), ('f', .745, .800), ('s', -1.98, .812), ('s', -1.86, .850)]
        c.o_head = ol(sh, 'nose', c.hl_low + [('s', *c.tipf)] + c.Hs[::-1] + [('f', .722, .929), ('f', .64, .934), ('f', .52, .940), ('f', .470, .9420)], .04); c.gapf = [('s', -1.822, .86), ('s', -1.815, .76), ('s', -1.790, .62)]
        c.lidside = [('r', .600, .800), ('r', .626, .86), ('r', .640, .95), ('r', .648, 1.045), ('r', .655, 1.12), ('r', .640, 1.22), ('r', .615, 1.34), ('r', .590, 1.46), ('r', .570, 1.55)]
        c.lamp_low = [('r', .632, .890), ('r', .74, .888), ('r', .80, .887), ('s', 2.14, .885), ('s', 1.98, .900)]; c.lamp_top = [('s', 1.965, .985), ('s', 2.02, 1.035), ('s', 2.14, 1.048), ('r', .80, 1.050), ('r', .72, 1.048)]
        c.o_tail = ol(sh, 'tail', [('r', .648, 1.045), ('r', .640, .95)] + c.lamp_low + c.lamp_top, .04); c.gapr = [('s', 1.755, .58), ('s', 1.80, .66), ('s', 1.90, .80), ('s', 1.98, .900)]
        c.o_grille = ol(sh, 'nose', [('f', -.330, .575), ('f', 0, .570), ('f', .330, .575), ('f', .452, .700), ('f', .452, .850), ('f', .400, .905), ('f', 0, .912), ('f', -.400, .905), ('f', -.452, .850), ('f', -.452, .700)], .05, r=.022)
        c.o_low = ol(sh, 'nose', [('f', -.470, .318), ('f', 0, .314), ('f', .470, .318), ('f', .520, .360), ('f', .480, .408), ('f', 0, .412), ('f', -.480, .408), ('f', -.520, .360)], .05, r=.016)
        c.o_vent = ol(sh, 'nose', [('f', .650, .448), ('f', .735, .445), ('f', .805, .520), ('f', .812, .690), ('f', .765, .700), ('f', .668, .610)], .04, r=.018)
        c.o_plate = ol(sh, 'tail', [('r', .185, .485), ('r', .200, .655), ('r', -.200, .655), ('r', -.185, .485)], .05, r=.014)
        c.o_diff = ol(sh, 'tail', [('r', .46, .372), ('r', .52, .330), ('r', .48, .296), ('r', -.48, .296), ('r', -.52, .330), ('r', -.46, .372)], .05, r=.012)
        c.ys = np.arange(sh.sec_u0 - .06, sh.sec_u1 + .06, .080); c.feats, c.grid = c.sec_grid(c.ys)
        for e in (-.006, .006): q = np.arange(-2.0, 2.06, .08); c.feats.append(proj(sh, 'sec', lift(sh, 'side', np.stack([q, q * 0 + sh.z_clad + e], 1))))
        for ya in (sh.ax_f, sh.ax_r):
            for r in (Rr + .056, Rr + .068): c.feats.append(proj(sh, 'sec', lift(sh, 'side', [(ya + r * math.cos(a), w + r * math.sin(a)) for a in np.linspace(math.radians(6), math.radians(174), 34)])))
        rings = [proj(sh, 'sec', lift(sh, 'side', r)) for r in c.arch_rings((Rr + .018, Rr + .10, Rr + .15))]; c.grid = np.concatenate([c.no_cup(np.concatenate([c.grid] + rings + c.corner_pts()))] + c.cup_pts())
    def corner_pts(c):
        sh = c.sh; return [np.array([(u, v) for u in np.arange(sh.sec_u1 + .02, sh.sec_u1 + .62, .032) for v in np.arange(-.30, .72, .034)]), np.array([(u, v) for u in np.arange(sh.sec_u0 - .50, sh.sec_u0 - .02, .032) for v in np.arange(-.30, .20, .045)])]
    def ws_edge(c, n, y1=-.870): t = np.linspace(0, (y1 + .02) / -.85, n); return [(float(lerp(.585, .765, q) + .014 * q * (1 - q)), float(-.02 - .85 * q)) for q in t]
    def bg_edge(c, n): t = np.linspace(0, 1, n); return [(float(lerp(.580, .645, q)), float(lerp(1.99, 2.30, q))) for q in t]
    def rear_path(c): return c.lamp_top + [('r', .648, 1.045)] + c.lidside[4:] + [('t', .585, 1.985)]
    def c_trim(c): return [('s', 1.27, 1.40), ('s', 1.28, 1.095), ('s', 1.95, 1.12), ('s', 1.86, 1.33), ('s', 1.76, 1.52)]
    def mirror_pts(c): return dict(y=c.yA + .085, z=1.142, x0=.918, x1=1.105)
    def roof(c):
        sh = c.sh; B = c.k['Body']; rf = [(float(c.xr(y)), y) for y in np.linspace(.0, 1.97, 14)]; hd = [('t', x, -.035 + .06 * (x / .58)**2) for x in np.linspace(-.52, .52, 9)]; bk = [('t', x, 2.015 - .03 * (x / .58)**2) for x in np.linspace(.53, -.53, 9)]
        c.o_roof = ol(sh, 'top', hd + [('t', x, y) for x, y in rf] + bk + [('t', -x, y) for x, y in rf[::-1]], .08)
        # dark glass panel in the roof
        pn = [('t', x, .13 + .02 * (x / .4)**2) for x in np.linspace(-.40, .40, 7)] + [('t', .415, .3), ('t', .415, 1.0)] + [('t', x, 1.16) for x in np.linspace(.40, -.40, 5)] + [('t', -.415, 1.0), ('t', -.415, .3)]; o = ol(sh, 'top', pn, .10, r=.03)
        g = np.array([(x, y) for x in np.linspace(-.58, .58, 13) for y in np.linspace(-.1, 2.0, 22)]); r = Panel(sh, 'top', offs(sh, 'top', c.o_roof, -GAP), (o,), (), g, .03); r.emit(B, c.m_roof)
        for L in r.loops: r.edge(B, c.m_roof, L, RH, .014)
        p = Panel(sh, 'top', offs(sh, 'top', o, -.0022), (), (), g, .03, off=.0015); p.emit(B, 'Carbon')
        # roof rails, spoiler on the tailgate
        K = Kit(); ys = np.linspace(.05, 1.80, 13); P = lift(sh, 'top', np.stack([c.xr(ys) + .022, ys], 1)); N = sh.nrm(P); h = np.array([.004] + [.030, .036] + [.037] * 8 + [.032, .004]); K.sweep('Trim', P + N * h[:, None], [(-.013, -.008), (.013, -.008), (.013, .005), (.006, .011), (-.006, .011), (-.013, .005)], [V(q) for q in N])
        for i in (1, 6, 11): K.hull('Trim', [tuple(P[i] + [a, b, e]) for a in (-.011, .011) for b in (-.07, .07) for e in (-.006, .0)] + [tuple(P[i] + [a, b, .032]) for a in (-.010, .010) for b in (-.045, .045)], .003)
        c.merge_lr('Body', K)
    def lid(c):
        sh = c.sh; k = c.k['Trunk']; tp = [('t', x, 2.015 - .03 * (x / .58)**2) for x in np.linspace(.53, -.53, 11)]
        c.o_lid = ol(sh, 'lid', [('r', -.54, .788), ('r', 0, .788), ('r', .54, .788)] + c.lidside + tp + mir(c.lidside), .05)
        c.o_rg = ol(sh, 'lid', [('r', -.575, 1.150), ('r', 0, 1.138), ('r', .575, 1.150), ('r', .548, 1.300), ('r', .505, 1.470), ('r', .40, 1.498), ('r', 0, 1.510), ('r', -.40, 1.498), ('r', -.505, 1.470), ('r', -.548, 1.300)], .06, r=.02)
        c.o_bar = ol(sh, 'lid', [('r', -.618, .955), ('r', 0, .955), ('r', .618, .955), ('r', .626, 1.020), ('r', 0, 1.020), ('r', -.626, 1.020)], .06, r=.010)
        g = np.concatenate([proj(sh, 'lid', lift(sh, 'rear', [(x, z) for x in np.linspace(-.62, .62, 17)])) for z in (.83, .87, .90, .935, 1.04, 1.06, 1.08, 1.10, 1.12, 1.15, 1.20, 1.28, 1.36, 1.44, 1.50, 1.54)] + [proj(sh, 'lid', lift(sh, 'top', [(x, y) for x in np.linspace(-.6, .6, 15)])) for y in (1.99, 2.005)])
        edge = lambda e: np.stack([np.linspace(-.66, .66, 23), e], 1); fl = []
        t = Panel(sh, 'lid', offs(sh, 'lid', c.o_lid, -GAP), (c.o_bar, c.o_rg), fl, g, .02); t.emit(k, 'Paint')
        for L in t.loops:
            h = [on_line(sh, 'lid', t.uv[L], q).mean() > .5 for q in (c.o_bar, c.o_rg)]; r2, d, b = t.edge(k, 'Carbon' if h[0] else ('Carbon' if h[1] else 'Paint'), L, RH, .014)
            if h[0]: c.bar_ring = r2
            elif h[1]: rg2 = r2
            else: out = proj(sh, 'lid', r2)
        c.cap_in(k, 'Interior', 'lid', out, .0161, lambda P, d: .050 * sstep(.03, .07, d) * (1 - sstep(1.08, 1.14, P[:, 2])), g[::2], .05, (proj(sh, 'lid', rg2),))
        # glass and its black surround, spoiler with brake light, wiper, handle
        q = offs(sh, 'lid', c.o_rg, -.0018); p = Panel(sh, 'lid', q, (), (), g, .03, off=.003); p.emit(c.k['Glass_Rear'], 'Glass')
        for L in p.loops: p.edge(c.k['Glass_Rear'], 'Glass', L, .001, .004)
        for off, fp in ((.0085, False), (.015, True)): f = Panel(sh, 'lid', offs(sh, 'lid', c.o_rg, .006), (offs(sh, 'lid', c.o_rg, -.045),), (), np.zeros((0, 2)), .03, off=off); f.emit(k, 'Trim' if fp else 'Carbon', flip=fp)
        xs = np.linspace(-.55, .55, 15); P = c.on('top', np.stack([xs, 1.992 - .03 * (xs / .58)**2], 1))[0]; rings = []
        for p_, x in zip(P, xs): e = 1 - .30 * abs(x / .55)**4; rings.append([p_ + [0, -.0, .004], p_ + [0, .06 * e, .010], p_ + [0, .150 * e, -.002], p_ + [0, .155 * e, -.012], p_ + [0, .060 * e, -.050], p_ + [0, .004, -.034]])
        loft(k, rings, ['Paint', 'Paint', 'Carbon', 'Carbon', 'Carbon', 'Paint'], 'Paint', 'Paint'); k.box('Taillight', (.34, .012, .012), (0, P[7][1] + .154, P[7][2] - .008), .003)
        pv = c.on('rear', [(0, 1.165)], .006)[0][0]; k.cyl('Trim', pv - [0, .01, 0], pv + [0, .016, 0], .022, .018, 14); w_, nn = c.on('rear', np.stack([np.linspace(0, .40, 9), np.linspace(1.180, 1.205, 9)], 1), .016); k.sweep('Trim', w_, [(-.008, -.008), (.008, -.008), (.005, .006), (-.005, .006)], [V(n) for n in nn])
    def fixed_glass(c):
        sh = c.sh; B = c.k['Body']; we = c.ws_edge(9, -.835); ws = [('t', x, c.yw(x)) for x in np.linspace(-.68, .68, 15)] + [('t', *q) for q in we[::-1]]
        o = c.o_ws = ol(sh, 'top', ws + [('t', x, -.035 + .06 * (x / .58)**2) for x in np.linspace(.52, -.52, 9)] + [('t', -x, y) for x, y in we], .07); n = 'Glass_Windshield'
        g = np.array([(x, y) for x in np.linspace(-.72, .72, 15) for y in np.linspace(-.92, 0, 12)]); q = offs(sh, 'top', o, -.0036); p = Panel(sh, 'top', q, (), (), g, .03, off=.003); p.emit(c.k[n], 'Glass')
        for L in p.loops: p.edge(c.k[n], 'Glass', L, .001, .004)
        i1 = offs(sh, 'top', q, -.055); f = Panel(sh, 'top', offs(sh, 'top', o, .014), (i1,), (), np.zeros((0, 2)), .03, off=.0085); f.emit(B, 'Carbon'); f2 = Panel(sh, 'top', offs(sh, 'top', o, .014), (i1,), (), np.zeros((0, 2)), .03, off=.016); f2.emit(B, 'Trim', flip=True)
    def front_lamps(c):
        K = Kit(); d = norm(np.array([-.42, .90, -.05])); p, ring, R2 = c.pod(K, 'nose', c.o_head, d, .105, .10, floor='Carbon')
        for x, z, r in ((.590, .868, .034), (.690, .864, .034)): P, N = c.on('front', [(x, z)], -.036); c.projector(K, P[0], norm(N[0] * .5 + np.array([0, -1.0, 0])), r, False)
        P, N = c.on('side', [(-2.00, .868)], -.042); c.projector(K, P[0], norm(N[0] * .55 + np.array([.1, -1.0, 0])), .026, False)
        pr = [(-.0048, -.004), (.0048, -.004), (.0048, .002), (.0028, .0046), (-.0028, .0046), (-.0048, .002)]
        c.lite(K, 'DRL', [('f', .486, .9305), ('f', .56, .926), ('f', .66, .920), ('f', .735, .914), ('s', -1.99, .917), ('s', -1.88, .922)], -.010, pr); c.lite(K, 'DRL', [('f', .486, .9305), ('f', .512, .828), ('f', .575, .818)], -.010, pr); c.lite(K, 'DRL', [('s', -1.88, .922), ('s', -1.895, .862), ('s', -1.96, .836)], -.010, pr)
        c.lite(K, 'Carbon', [('f', .51, .910), ('f', .66, .902), ('f', .74, .897), ('s', -1.99, .900), ('s', -1.90, .905)], -.014, [(-.004, -.034), (.004, -.034), (.004, .003), (-.004, .003)]); c.lite(K, 'Reflector', [('f', .53, .824), ('f', .64, .814), ('f', .74, .816), ('s', -1.98, .828)], -.014, [(-.004, -.030), (.004, -.030), (.004, .003), (-.004, .003)])
        c.lite(K, 'Signal', [('s', -1.985, .850), ('s', -1.925, .866)], -.012, [(-.007, -.006), (.007, -.006), (.007, .003), (-.007, .003)]); c.merge_lr('Body', K)
    def front_details(c):
        sh = c.sh; k = c.k['Bumper_F']; gz = np.array(SCALE['nose']); rings = dict(c.bf_rings)
        for i, (r, dep) in enumerate(((rings[0], .11), (rings[1], .12), (rings[2], .10), (rings[3], .10))): c.duct(k, r, (0, 1, 0) if i < 2 else ((-.5, .85, 0) if i == 2 else (.5, .85, 0)), dep, 'Trim', 'Trim', .03)
        hw = lambda z: float(np.interp(z, [.57, .70, .85, .91], [.335, .455, .455, .40])) - .012
        for z in (.612, .668, .724, .780, .836): c.bars(k, 'Carbon', [z], hw, .020, [(-.012, -.030), (.012, -.030), (.0135, -.004), (.008, .006), (-.008, .006), (-.0135, -.004)]); c.bars(k, 'Chrome', [z - .0085], hw, .0125, [(-.0022, -.002), (.0022, -.002), (.0018, .0016), (-.0018, .0016)])
        for x in np.linspace(-.40, .40, 17): zz = np.linspace(.585, .895, 4); P, N = c.on('front', np.stack([np.full(4, x), zz], 1), -.050); k.sweep('Mesh', P, [(-.003, -.02), (.003, -.02), (.003, .004), (-.003, .004)], [V(q) for q in N])
        fr = [(-.012, -.016), (.004, -.016), (.004, .003), (.001, .008), (-.008, .008), (-.012, .003)]; c.loop_frame(k, 'Chrome', 'nose', c.o_grille, .004, -.001, fr)
        P, N = c.on('front', [(0, .790)], .000); c.badge(k, P[0], norm(N[0]), .056); c.bars(k, 'Trim', [.338, .364, .390], lambda z: .485, .016, [(-.004, -.03), (.005, -.03), (.0035, .006), (-.0035, .006)])
        K = Kit(); P, N = c.on('front', [(.735, .505)], -.018); c.projector(K, P[0], norm(N[0] * .4 + np.array([0, -1, 0])), .028, False)
        for z, x0, x1 in ((.570, .690, .795), (.612, .690, .800), (.652, .720, .802)): x = np.linspace(x0 - .02, x1 + .02, 5); P, N = c.on('front', np.stack([x, np.full(5, z)], 1), -.012); K.sweep('Trim', P, [(-.0035, -.03), (.0035, -.03), (.0035, .004), (-.0035, .004)], [V(q) for q in N])
        for x, z in ((.545, .610),): P, N = c.on('front', [(x, z)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        P, N = c.on('side', [(-1.92, .64)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        # silver skid strip with towing eye cover
        P, N = c.path([('f', .0, .279), ('f', .30, .279), ('f', .52, .280)], .002); K.sweep('Reflector', P, [(-.014, -.008), (.014, -.008), (.012, .004), (-.012, .006)], [V(q) for q in N]); c.merge_lr('Bumper_F', K)
        q = ol(sh, 'nose', [('f', .555, .478), ('f', .605, .478), ('f', .605, .528), ('f', .555, .528)], .02, r=.006); c.ribbon(k, 'Trim', 'nose', np.concatenate([q, q[:1]]), .0022, -.0006)
        y = sh.at('front', [(0, .49)])[0][1]; c.plate(k, (0, y - .024, .490), -1, .02); k.box('Trim', (.33, .02, .17), (0, y - .009, .490), .004)
    def rear_details(c):
        sh = c.sh; kb, kt = c.k['Bumper_R'], c.k['Trunk']; K = Kit(); d = norm(np.array([-.36, -.93, 0])); p, ring, R2 = c.pod(K, 'tail', c.o_tail, d, .085, .06, floor='Carbon'); pr = [(-.0065, -.006), (.0065, -.006), (.0065, .004), (.003, .0065), (-.003, .0065), (-.0065, .004)]
        up = [('r', .660, 1.034), ('r', .74, 1.035), ('r', .80, 1.036), ('s', 2.14, 1.034), ('s', 2.045, 1.020)]; lo = [('r', .645, .904), ('r', .74, .902), ('r', .80, .901), ('s', 2.13, .899), ('s', 2.02, .911)]; c.lite(K, 'Taillight', up, -.010, pr); c.lite(K, 'Taillight', lo, -.010, pr); c.lite(K, 'Taillight', [('s', 2.02, .911), ('s', 1.995, .965), ('s', 2.045, 1.020)], -.010, pr)
        mid = [('r', .655, .988), ('r', .74, .987), ('r', .80, .986), ('s', 2.14, .984), ('s', 2.06, .972)]; c.lite(K, 'Taillight', mid, -.016, pr)
        qu, ql = (proj(sh, 'tail', tags3(sh, L)[0]) for L in (up, mid)); f = np.linspace(max(qu[0, 0], ql[0, 0]) + .03, min(qu[-1, 0], ql[-1, 0]) - .02, 18); zu, zl_ = np.interp(f, qu[:, 0], qu[:, 1]), np.interp(f, ql[:, 0], ql[:, 1])
        for a, z0, z1 in zip(f, zl_, zu): P = sh.at('tail', [(a, z0), (a, z1)]); N = sh.nrm(P); K.sweep('Taillight', P - N * .022, [(-.0020, -.014), (.0020, -.014), (.0020, .002), (-.0020, .002)], V(N[1]))
        c.lite(K, 'Signal', [('r', .66, .955), ('r', .74, .953), ('r', .80, .952), ('s', 2.14, .950)], -.026, [(-.008, -.004), (.008, -.004), (.008, .003), (-.008, .003)]); c.lite(K, 'Headlight', [('r', .66, .926), ('r', .74, .925), ('r', .79, .924)], -.026, [(-.008, -.004), (.008, -.004), (.008, .003), (-.008, .003)])
        P, N = c.path([('r', .60, .435), ('r', .68, .435), ('r', .76, .437)], .0005, .03); K.sweep('Taillight', P, [(-.010, -.004), (.010, -.004), (.010, .002), (-.010, .002)], [V(q) for q in N])
        for x in (.30, .66): P, N = c.on('rear', [(x, .61)]); K.cyl('Trim', P[0] - N[0] * .004, P[0] + N[0] * .0015, .0105, .0095, 14)
        c.merge_lr('Body', K)
        c.duct(kt, c.bar_ring, (0, -1, 0), .030, 'Carbon', 'Carbon', .0); q = offs(sh, 'lid', c.o_bar, -.0012); p = Panel(sh, 'lid', q, (), (), proj(sh, 'lid', lift(sh, 'rear', [(x, .988) for x in np.linspace(-.5, .5, 9)])), .02, off=.0012); p.emit(kt, 'Lens')
        for z in (1.004, .971): P, N = c.path([('r', -.606, z), ('r', 0, z), ('r', .606, z)], -.012, .07); kt.sweep('Taillight', P, pr, [V(q) for q in N])
        for x in np.linspace(-.58, .58, 33): P, N = c.on('rear', [(x, .998), (x, .977)], -.020); kt.sweep('Taillight', P, [(-.0022, -.010), (.0022, -.010), (.0022, .002), (-.0022, .002)], V(N[0]))
        P, N = c.on('rear', [(0, 1.082)]); c.badge(kt, P[0] + N[0] * .001, N[0], .042); P, N = c.on('rear', [(0, .905)]); kt.box('Trim', (.30, .03, .028), tuple(P[0] + N[0] * .004), .006)
        rings = dict(c.br_rings); r = rings[0]; c.duct(kb, r, (0, -1, 0), .030, 'Trim', 'Trim', .03); y = r[:, 1].max() - .030; c.plate(kb, (0, y, .568), 1, 0)
        for x in (-.07, .07): kb.box('Headlight', (.035, .012, .008), (x, y + .012, .655), .002)
        c.duct(kb, rings[1], (0, -1, .05), .12, 'Trim', 'Trim', .05); yb = sh.at('rear', [(0, .33)])[0][1]; c.bars(kb, 'Reflector', [.345], lambda z: .40, -.004, [(-.016, -.012), (.016, -.012), (.012, .004), (-.012, .006)], 'rear', 13)
        for s in (1, -1):
            P, N = c.on('rear', [(s * .60, .345)]); y1 = P[0][1] + .012; prof = [V((.060 * math.copysign(abs(math.cos(a))**.5, math.cos(a)), .026 * math.copysign(abs(math.sin(a))**.5, math.sin(a)), 0)) for a in np.linspace(0, 2 * PI, 28, endpoint=False)]; mk = lambda q, yy: [(s * .60 + p_.x * q, yy, .345 + p_.y * q) for p_ in prof]
            kb.add(bm_rings([mk(1, y1 - .06), mk(1, y1 - .002), mk(.985, y1), mk(.93, y1), mk(.92, y1 - .004), mk(.90, y1 - .05)], False, False), 'Chrome'); kb.add(bm_rings([mk(.91, y1 - .045), mk(.01, y1 - .044)], False, False), 'Trim')
    def shelf(c):
        B = c.k['Body']; y, z = c.rear_y, c.seat_z + .02; zs = 1.07; yb = y + .30
        quad_in(B, 'Interior', (-.70, yb, c.z_floor), (.70, yb, c.z_floor), (.66, yb + .03, zs + .10), (-.66, yb + .03, zs + .10), (0, 1, 0)); B.box('Trim', (1.22, .06, .05), (0, yb + .06, zs), .02); quad_in(B, 'Fabric', (-.60, yb + .06, zs + .012), (.60, yb + .06, zs + .012), (.60, 2.20, zs + .004), (-.60, 2.20, zs + .004), (0, 0, 1)); quad_in(B, 'Fabric', (-.60, yb + .06, zs + .008), (.60, yb + .06, zs + .008), (.60, 2.20, zs), (-.60, 2.20, zs), (0, 0, -1))
        for s in (1, -1): quad_in(B, 'Interior', (s * .60, yb, .70), (s * .60, 2.24, .70), (s * .60, 2.24, 1.10), (s * .60, yb, 1.10), (-s, 0, 0)); quad_in(B, 'Interior', (s * .60, yb, 1.10), (s * .60, 2.24, 1.10), (s * .80, 2.20, 1.11), (s * .80, yb, 1.11), (0, 0, 1))
    def boot_gutter(c):
        sh = c.sh; B = c.k['Body']; y0, y1, x1, z0, z1 = c.boot_box; uv = offs(sh, 'lid', c.o_lid, .001); P = sh.at('lid', uv); N = sh.nrm(P); t = norm(np.roll(P, -1, 0) - np.roll(P, 1, 0)); b = norm(np.cross(t, N)); ctr = P.mean(0)
        if ((P + b * .01 - ctr)**2).sum() > ((P - ctr)**2).sum(): b = -b
        a0 = c.inside(P - N * .030 - b * .012, .024); a1 = c.inside(P - N * .034 + b * .040, .030); a2 = a1 - np.array([0, .07, 0]); lo = a2[:, 2] < 1.0; hi = a2.copy(); hi[:, 1] -= .05; hi[lo] = np.stack([np.clip(a2[lo][:, 0], -x1, x1), np.minimum(a2[lo][:, 1], y1), np.full(lo.sum(), z0)], 1)
        for p, q, m in ((a0, a1, 'Paint'), (a1, a2, 'Rubber'), (a2, hi, 'Interior')): strip(B, m, p, q, None, False); strip(B, m, p, q, None, False, flip=True)
    def hinges(c):
        sh = c.sh; y, z = float(c.yF(.72)), .72; yb = float(c.yB(.74)); P = lift(sh, 'side', [(y, z), (yb, .74)]); a = lift(sh, 'top', [(0, c.yc(0)), (0, 2.012)])
        return {'Door_F': P[0], 'Door_R': P[1], 'Hood': a[0], 'Trunk': a[1], 'Bumper_F': (0, c.y_front + .12, .57), 'Bumper_R': (0, c.y_rear - .12, .52)}

# ------------------------------------------------------------------ main
CLASSES = {'sedan': SedanCar, 'police': PoliceCar, 'taxi': TaxiCar, 'suv': SuvCar}
def build(kind, export=True):
    reset(kind); c = CLASSES[kind](); c.build_all(); O = assemble(c); tot = report(kind, O); make_lod(O); log(kind, 'LOD tris', tris(O['Body_L1']), 'wheel LOD', tris(O['Wheel_FL_L1']))
    assert tot <= 95000, f'{kind}: {tot} tris'
    assert tris(O['Wheel_FL']) <= 11000 and tris(O['Body_L1']) <= 9000 and tris(O['Wheel_FL_L1']) <= 500
    if export: export_fbx(os.path.join(OUT, f'car_{kind}.fbx'), list(O.values()))
    return c, O
if not os.environ.get('NOBUILD'):
    import warnings; warnings.filterwarnings('ignore')
    for kind in ('police', 'taxi', 'suv', 'sedan'):
        if ONLY and kind not in ONLY: continue
        build(kind); log('OK', kind)
