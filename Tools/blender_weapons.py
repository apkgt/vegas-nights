# Vegas Nights - weapon builder for Blender 5.x (headless)
#   Blender -b --factory-startup --python blender_weapons.py -- <fbx_out_dir> <preview_dir> [wpn_pistol,wpn_rifle,...]
# Real-scale, made-up weapons (no real brand or product). Every part is drawn in millimetres as (x, f, z): x = weapon's left,
# f = distance forward (muzzle), z = up; V() turns that into Blender metres (forward = -Y). Origin = palm centre of the grip.
# Output per file: one mesh named like the file + child empties Muzzle / Shell / LeftHand.
import bpy, bmesh, math, os, sys, time, traceback
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 and argv[2] else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time()
def log(*a): print('[WPN %6.1fs]' % (time.time() - T0), *a, flush=True)
def V(x, f, z): return Vector((x * .001, -f * .001, z * .001))

# ------------------------------------------------------------------ materials (colour, metallic, roughness)
GUN_MATS = {
    'GunMetal': ((.105, .110, .124), .9, .34), 'GunSteel': ((.56, .57, .58), 1.0, .27), 'GunPolymer': ((.028, .028, .029), 0.0, .50),
    'GunWood': ((.088, .036, .015), 0.0, .38), 'GunBrass': ((.78, .52, .20), 1.0, .24), 'GunOlive': ((.092, .100, .046), 0.0, .58),
    'GunGlass': ((.015, .030, .050), .2, .04), 'GunRed': ((.62, .02, .015), 0.0, .35)}
MATS, MAT_ORDER, PARTS = {}, list(GUN_MATS), []

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True); MATS.clear(); PARTS.clear()
    for name, (col, metal, rough) in GUN_MATS.items():
        m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); m.metallic = metal; m.roughness = rough
        m.use_nodes = True; b = m.node_tree.nodes.get('Principled BSDF')
        for k, v in (('Base Color', (*col, 1)), ('Metallic', metal), ('Roughness', rough)): b.inputs[k].default_value = v
        MATS[name] = m

def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob

def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me
    if old.users == 0: bpy.data.meshes.remove(old)

def orient(bm):
    """Make every closed island face outwards (positive volume)."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); seen = set()
    for f0 in bm.faces:
        if f0 in seen: continue
        seen.add(f0); isl = [f0]; o = f0.verts[0].co.copy(); vol = 0.0
        for f in isl:
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen: seen.add(g); isl.append(g)
            c = [v.co - o for v in f.verts]
            for i in range(1, len(c) - 1): vol += c[0].dot(c[i].cross(c[i + 1]))
        if vol < 0: bmesh.ops.reverse_faces(bm, faces=isl)

def add(bm, mat, name='part', closed=True):
    """Give a closed solid a material and put it on the current weapon."""
    if closed: orient(bm)
    for f in bm.faces: f.smooth = True; f.material_index = MAT_ORDER.index(mat)
    if closed and any(len(e.link_faces) != 2 for e in bm.edges): log('  not closed:', name, mat)
    elif closed and bm.calc_volume(signed=True) < 0: log('  inside out:', name, mat)
    ob = new_obj(name, bm); PARTS.append(ob)
    return ob

def merge(*bms):
    a = bms[0]
    for b in bms[1:]:
        me = bpy.data.meshes.new('t'); b.to_mesh(me); b.free(); a.from_mesh(me); bpy.data.meshes.remove(me)
    return a

def cut(ob, *bms, mat=None, op='DIFFERENCE', bevel=0.0, seg=1, deg=32):
    """Boolean the solids bms out of ob; optionally bevel the sharp edges of the result."""
    c = merge(*bms); orient(c)
    keep = MAT_ORDER.index(mat) if mat else ob.data.polygons[0].material_index
    for f in c.faces: f.smooth = True; f.material_index = keep
    cob = new_obj('cutter', c); m = ob.modifiers.new('b', 'BOOLEAN'); m.object = cob; m.operation = op
    for k, v in (('solver', 'EXACT'), ('material_mode', 'INDEX'), ('use_self', True)):
        try: setattr(m, k, v)
        except Exception: pass
    apply_mods(ob); bpy.data.objects.remove(cob)
    if bevel: soften(ob, bevel, seg, deg)
    return ob

def soften(ob, w, seg=1, deg=32):
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-6)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(.6), verts=bm.verts, edges=bm.edges, delimit={'MATERIAL'})
    es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(deg)]
    bmesh.ops.bevel(bm, geom=es, offset=w * .001, segments=seg, affect='EDGES', profile=.5, clamp_overlap=True, material=-1)
    for f in bm.faces: f.smooth = True
    bm.to_mesh(ob.data); bm.free()

# ------------------------------------------------------------------ outlines and solids (all in mm)
def rpoly(pts, n=4, open=False):
    """Corners (u, v[, radius]) -> outline (or open path) with rounded corners."""
    out, m = [], len(pts)
    for i, q in enumerate(pts):
        p = Vector(q[:2]); r = q[2] if len(q) > 2 else 0
        a = Vector(pts[i - 1][:2]) - p; b = Vector(pts[(i + 1) % m][:2]) - p; la, lb = a.length, b.length; a /= la; b /= lb
        ang = math.acos(max(-1, min(1, a.dot(b)))); tot = math.pi - ang
        if r <= 0 or tot < .05 or (open and i in (0, m - 1)): out.append(p); continue
        d = min(r / math.tan(ang / 2), la * .49, lb * .49); r = d * math.tan(ang / 2)
        c = p + (a + b).normalized() * (r / math.sin(ang / 2)); s, e = p + a * d - c, p + b * d - c
        k = max(1, round(n * tot / (math.pi / 2)))
        out += [c + (s * math.sin((1 - j / k) * tot) + e * math.sin(j / k * tot)) / math.sin(tot) for j in range(k + 1)]
    return out

def inset(o, d):
    """Move an outline inwards by d (mitred); edges that would fold over collapse to the crossing of their neighbours."""
    n = len(o); s = 1 if sum(p.x * o[(i + 1) % n].y - o[(i + 1) % n].x * p.y for i, p in enumerate(o)) > 0 else -1; out = []
    for i, p in enumerate(o):
        a = (p - o[i - 1]).normalized(); b = (o[(i + 1) % n] - p).normalized()
        na, nb = Vector((-a.y, a.x)) * s, Vector((-b.y, b.x)) * s
        out.append(p + (na + nb) * (d / max(.4, 1 + na.dot(nb))))
    for _ in range(6):
        bad = [(out[(i + 1) % n] - out[i]).dot(o[(i + 1) % n] - o[i]) < -1e-12 for i in range(n)]
        if not any(bad) or all(bad): break
        for i in range(n):
            if not bad[i] or bad[i - 1]: continue
            k = 1
            while bad[(i + k) % n]: k += 1
            run = [(i + j) % n for j in range(k + 1)]; p0, p1 = out[run[0]], out[run[-1]]
            da = o[run[0]] - o[run[0] - 1]; db = o[(run[-1] + 1) % n] - o[run[-1]]; den = da.x * db.y - da.y * db.x
            q = p0 + da * (((p1.x - p0.x) * db.y - (p1.y - p0.y) * db.x) / den) if abs(den) > 1e-6 * da.length * db.length else (p0 + p1) / 2
            if (q - (p0 + p1) / 2).length > 3 * d + 1: q = (p0 + p1) / 2
            for j in run: out[j] = q.copy()
    return out

def rim(b, seg): return [(b * (1 - math.sin(t)), b * (1 - math.cos(t))) for t in (math.pi / 2 * k / seg for k in range(seg + 1))] if b > 0 else [(0, 0)]
def rrect(w, h, r, n=3, cx=0, cy=0): return rpoly([(cx - w / 2, cy - h / 2, r), (cx + w / 2, cy - h / 2, r), (cx + w / 2, cy + h / 2, r), (cx - w / 2, cy + h / 2, r)], n)

def loft(rings, caps=True, loop=False):
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    for a, b in list(zip(vs, vs[1:])) + ([(vs[-1], vs[0])] if loop else []):
        for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    if caps and not loop: bm.faces.new(vs[0][::-1]); bm.faces.new(vs[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def plate(pts, x0, x1, b=.6, seg=2, n=4):
    """Side outline (f, z[, corner radius]) extruded from x0 to x1 with rounded rims."""
    o = rpoly(pts, n); R = rim(b, seg)
    prof = [(x0 + d, i) for i, d in R] + [(x1 - d, i) for i, d in reversed(R)]
    return loft([[V(x, p.x, p.y) for p in (inset(o, i) if i else o)] for x, i in prof])

def bar(secs, b=.6, seg=2, n=4):
    """Cross-sections [(f, outline corners (x, z[, r]))] lofted along the barrel axis, with rounded ends."""
    S = [(f, rpoly(p, n)) for f, p in secs]; R = rim(b, seg); s = 1 if S[-1][0] > S[0][0] else -1
    rows = [(S[0][0] + s * d, inset(S[0][1], i) if i else S[0][1]) for i, d in R] + S[1:-1] + [(S[-1][0] - s * d, inset(S[-1][1], i) if i else S[-1][1]) for i, d in reversed(R)]
    return loft([[V(p.x, f, p.y) for p in o] for f, o in rows])

def stack(secs, n=4, b=1.0, seg=2):
    """Grip-like solid: sections (f, z, width, depth, corner radius, tilt in degrees) piled from top to bottom."""
    rows, R = [], rim(b, seg)
    def ring(s, i=0, d=0):
        f, z, w, dp, r, t = s; c, sn = math.cos(math.radians(t)), math.sin(math.radians(t))
        return [V(p.x, f + p.y * c + sn * d, z + p.y * sn - c * d) for p in (inset(rrect(w, dp, r, n), i) if i else rrect(w, dp, r, n))]
    rows = [ring(secs[0], i, d) for i, d in R] + [ring(s) for s in secs[1:-1]] + [ring(secs[-1], i, -d) for i, d in reversed(R)]
    return loft(rows)

def lathe(prof, seg=24, x=0, z=0, loop=False, a0=0.0):
    """Revolve (f, r) points around the axis (x, z)."""
    A = [a0 + 2 * math.pi * k / seg for k in range(seg)]
    bm = loft([[V(x + r * math.cos(a), f, z + r * math.sin(a)) for a in A] for f, r in prof], caps=False, loop=loop)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def cyl(r, L, x=0, f=0, z=0, axis='x', seg=16, b=.4, r2=None):
    r2 = r if r2 is None else r2
    bm = lathe([(-L / 2, 0), (-L / 2, r - b), (-L / 2 + b, r), (L / 2 - b, r2), (L / 2, r2 - b), (L / 2, 0)], seg)
    if axis != 'f': bm.transform(Matrix.Rotation(math.pi / 2, 4, 'Z' if axis == 'x' else 'X'))
    bm.transform(Matrix.Translation(V(x, f, z)))
    return bm

def box(sx, sf, sz, x=0, f=0, z=0, b=.5, seg=2, tilt=0.0):
    """Rounded box; tilt (degrees) raises its front."""
    bm = bar([(-sf / 2, rrect(sx, sz, b, seg)), (sf / 2, rrect(sx, sz, b, seg))], b, seg) if b else bar([(-sf / 2, rrect(sx, sz, 0)), (sf / 2, rrect(sx, sz, 0))], 0)
    if tilt: bm.transform(Matrix.Rotation(math.radians(-tilt), 4, 'X'))
    bm.transform(Matrix.Translation(V(x, f, z)))
    return bm

def sweep(path, sect, loop=False, x=0):
    """Section (x, out) swept along a path of (f, z) points."""
    P = [Vector(p[:2]) for p in path]; m = len(P); rings = []
    for i, p in enumerate(P):
        a = P[i - 1] if (loop or i) else p; c = P[(i + 1) % m] if (loop or i < m - 1) else p
        t = (c - a).normalized(); nn = Vector((-t.y, t.x))
        rings.append([V(x + u, p.x + nn.x * o, p.y + nn.y * o) for u, o in sect])
    return loft(rings, caps=True, loop=loop)

def wire(pts, r, seg=8, loop=False):
    """Round wire through 3D points (x, f, z)."""
    P = [V(*p) for p in pts]; m = len(P); rings = []; up = None
    for i, p in enumerate(P):
        a = P[i - 1] if (loop or i) else p; c = P[(i + 1) % m] if (loop or i < m - 1) else p
        t = (c - a).normalized()
        u = t.orthogonal().normalized() if up is None else (up - t * up.dot(t)).normalized()
        up = u; w = t.cross(u)
        rings.append([p + (u * math.cos(2 * math.pi * k / seg) + w * math.sin(2 * math.pi * k / seg)) * r * .001 for k in range(seg)])
    return loft(rings, loop=loop)

def arc(cf, cz, r, a0, a1, n=8):
    return [(cf + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)), cz + r * math.sin(math.radians(a0 + (a1 - a0) * k / n))) for k in range(n + 1)]

def screw(x, f, z, r=2.2, side=1, h=.7, seg=12):
    """Socket-head screw seen from the side (side 1 = left, -1 = right)."""
    p = [(-1.5, 0), (-1.5, r), (h - .25, r), (h, r - .25), (h, r * .56), (h - .9, r * .5), (h - .9, 0)]
    bm = lathe(p, seg); bm.transform(Matrix.Rotation(math.pi / 2 * side, 4, 'Z')); bm.transform(Matrix.Translation(V(x, f, z)))
    return bm

def stud(x, f, z, r, side=1, h=.8, seg=8):
    """Cheap pin or screw head on a side face."""
    bm = lathe([(-1.0, 0), (-1.0, r), (h - .3, r), (h, r - .35), (h, 0)], seg); bm.transform(Matrix.Rotation(math.pi / 2 * side, 4, 'Z')); bm.transform(Matrix.Translation(V(x, f, z)))
    return bm

def vgroove(x, f, z0, z1, w=2.2, d=.8, lean=0.0):
    """Cutter for a V groove in a side face at x, running from z0 up to z1 (lean = forward shift over its height)."""
    s = 1 if x > 0 else -1; k = w / 2 * (1 + .5 / d); tri = [(x + s * .5, -k), (x + s * .5, k), (x - s * d, 0)]
    return loft([[V(u, f + o + q, z) for u, o in tri] for z, q in ((z0, -lean / 2), (z1, lean / 2))])

def texture_on(ob, side, lines, panel=None, w=2.0, h=.6, lift=0.0, k=2):
    """Moulded texture projected from the side onto a curved part: raised ribs along lines [((f0, z0), (f1, z1))] and, optionally,
    a raised panel = (c(z) centre line, z0, z1, half width)."""
    src = bmesh.new(); src.from_mesh(ob.data); tree = BVHTree.FromBMesh(src); src.free(); bm = bmesh.new(); mm = .001
    def hit(f, z):
        loc, n, i, d = tree.ray_cast(V(side * 90, f, z), Vector((-side, 0, 0)))
        return loc, n
    def face(vs, n):
        q = bm.faces.new(vs); q.normal_update()
        if q.normal.dot(n) < 0: q.normal_flip()
    if panel:
        c, z0, z1, hw = panel; NU, NV = 2, 5; G = []
        for j in range(NV + 1):
            z = z0 + (z1 - z0) * j / NV; row = []
            for i in range(NU + 1):
                u = 2 * i / NU - 1; e = .86 if j in (0, NV) else 1.0
                loc, n = hit(c(z) + u * hw * e, z); lo2, n2 = hit(c(z) + u * hw * e + (u * .7 if abs(u) == 1 else 0), z + (.7 if j == 0 else -.7 if j == NV else 0))
                row.append((bm.verts.new(loc + n * lift * mm), n, bm.verts.new(lo2 - n2 * .25 * mm) if i in (0, NU) or j in (0, NV) else None))
            G.append(row)
        for j in range(NV):
            for i in range(NU): face([G[j][i][0], G[j][i + 1][0], G[j + 1][i + 1][0], G[j + 1][i][0]], G[j][i][1])
        loop = [(0, i) for i in range(NU + 1)] + [(j, NU) for j in range(1, NV + 1)] + [(NV, i) for i in range(NU - 1, -1, -1)] + [(j, 0) for j in range(NV - 1, 0, -1)]
        for (j, i), (j2, i2) in zip(loop, loop[1:] + loop[:1]):
            A, B = G[j][i], G[j2][i2]; mid = (A[0].co + B[0].co) / 2; cen = G[NV // 2][NU // 2][0].co
            face([A[0], B[0], B[2], A[2]], (A[1] + (mid - cen).normalized()))
    for (f0, z0), (f1, z1) in lines:
        R_ = []
        for t, up in [(0, 0)] + [(.08 + .84 * q / (k - 1), 1) for q in range(k)] + [(1, 0)]:
            loc, n = hit(f0 + (f1 - f0) * t, z0 + (z1 - z0) * t)
            if loc is None: break
            R_.append((loc, n, up))
        if len(R_) < k + 2: continue
        d = (R_[-1][0] - R_[0][0]).normalized(); V3 = []
        for loc, n, up in R_:
            b = n.cross(d).normalized() * (w / 2 * mm); base = loc + n * (lift - .2) * mm
            V3.append((bm.verts.new(base + b), bm.verts.new(loc + n * (lift + (h if up else -.25)) * mm), bm.verts.new(base - b), n, b))
        for A, B in zip(V3, V3[1:]): face([A[0], B[0], B[1], A[1]], A[3] + A[4].normalized()); face([A[1], B[1], B[2], A[2]], A[3] - A[4].normalized())
    return bm

def grip_texture(ob, S, z0, z1, hw=12.0, n=7, lean=3.5, mat='GunPolymer'):
    c = lambda z: (grip_at(S, z)[0] + grip_at(S, z)[1]) / 2
    Z = [z0 - 5.5 + (z1 - z0 + 11) * i / (n - 1) for i in range(n)]
    lines = [((c(z) - hw + 2, z - lean), (c(z) + hw - 2, z + lean)) for z in Z]
    for s in (1, -1): add(texture_on(ob, s, lines, (c, z0, z1, hw), 2.4, .5, .45), mat, 'texture', False)

def grip_at(S, z):
    """(front strap f, back strap f, half width) of a stack() grip at height z."""
    def walk(P):
        for (f0, z0), (f1, z1) in zip(P, P[1:]):
            if min(z0, z1) <= z <= max(z0, z1): return f0 + (f1 - f0) * (z - z0) / (z1 - z0)
        return P[0][0] if z > P[0][1] else P[-1][0]
    edge = lambda k: [(f + k * d / 2 * math.cos(math.radians(t)), zz + k * d / 2 * math.sin(math.radians(t))) for f, zz, w, d, r, t in S]
    return walk(edge(1)), walk(edge(-1)), walk([(w / 2, zz) for f, zz, w, d, r, t in S])

# ------------------------------------------------------------------ finishing
def loose_parts():
    """Names of parts that touch nothing else (would float)."""
    T = []
    for o in PARTS:
        bm = bmesh.new(); bm.from_mesh(o.data); T.append(BVHTree.FromBMesh(bm, epsilon=1e-5)); bm.free()
    seen, todo = {0}, [0]
    while todo:
        i = todo.pop()
        for j in range(len(T)):
            if j not in seen and T[i].overlap(T[j]): seen.add(j); todo.append(j)
    return [PARTS[j].name for j in range(len(T)) if j not in seen]

def finish(name, empties, sharp=36):
    fl = loose_parts(); cost = {}
    for o in PARTS: k = o.name.split('.')[0]; cost[k] = cost.get(k, 0) + sum(len(p.vertices) - 2 for p in o.data.polygons)
    log('  cost', sorted(cost.items(), key=lambda q: -q[1])[:40])
    bm = bmesh.new()
    for o in PARTS: bm.from_mesh(o.data); bpy.data.objects.remove(o)
    PARTS.clear()
    bmesh.ops.dissolve_degenerate(bm, dist=2e-6, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=list(bm.faces), quad_method='BEAUTY', ngon_method='EAR_CLIP')
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-13], context='FACES_ONLY')
    uv = bm.loops.layers.uv.new('UVMap'); bm.normal_update()                       # box-projected UVs, 10 cm per tile
    for f in bm.faces:
        n = [abs(c) for c in f.normal]; k = n.index(max(n)); a, b = ((1, 2), (0, 2), (1, 0))[k]
        for l in f.loops: l[uv].uv = (l.vert.co[a] * 10, l.vert.co[b] * 10)
    ob = new_obj(name, bm); ob.data.set_sharp_from_angle(angle=math.radians(sharp))
    m = ob.modifiers.new('wn', 'WEIGHTED_NORMAL'); m.mode = 'FACE_AREA'; m.weight = 50; m.keep_sharp = True; apply_mods(ob)
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]
    idx = [used.index(p.material_index) for p in me.polygons]; me.materials.clear()
    for k in keep: me.materials.append(k)
    for p, i in zip(me.polygons, idx): p.material_index = i
    me.name = name; objs = [ob]
    for en, pos in empties.items():
        e = bpy.data.objects.new(en, None); e.empty_display_size = .01; e.location = V(*pos)
        bpy.context.scene.collection.objects.link(e); e.parent = ob; objs.append(e)
    lo = [min(v.co[k] for v in me.vertices) * 100 for k in range(3)]; hi = [max(v.co[k] for v in me.vertices) * 100 for k in range(3)]
    log('REPORT', name, 'tris', sum(len(p.vertices) - 2 for p in me.polygons), 'size cm (X,Y,Z) %.1f %.1f %.1f' % tuple(h - l for l, h in zip(lo, hi)),
        'min', ['%.1f' % v for v in lo], 'mats', [k.name for k in me.materials], 'empties', {e.name: tuple(round(c, 4) for c in e.location) for e in objs[1:]}, 'loose', fl)
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = ob
    path = os.path.join(OUT, name + '.fbx')
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')
    for tag, az, el, lens in (('34', -.75, .30, 85), ('side', -math.pi / 2, .0, 200), ('left', 2.2, .35, 85)):
        preview(os.path.join(PREV, f'{name}_{tag}.png'), ob, az, el, lens)

def preview(path, ob, azim, elev, lens, size=(900, 600)):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences; prefs.compute_device_type = 'METAL'; prefs.get_devices()
        for d in prefs.devices: d.use = True
        sc.cycles.device = 'GPU'
    except Exception: pass
    sc.cycles.samples = 64; sc.cycles.use_denoising = True
    if sc.world is None:                                            # studio: bright overhead softbox, darker floor, plain backdrop
        w = sc.world = bpy.data.worlds.new('w'); w.use_nodes = True; nt = w.node_tree; nt.nodes.clear(); N = nt.nodes.new; L = nt.links.new
        out, mix, bg, cam, lp, tc, sx, cr = (N('ShaderNode' + t) for t in ('OutputWorld', 'MixShader', 'Background', 'Background', 'LightPath', 'TexCoord', 'SeparateXYZ', 'ValToRGB'))
        cam.inputs[0].default_value = (.42, .44, .47, 1); e = cr.color_ramp.elements
        e[0].position, e[0].color = 0.0, (.10, .10, .11, 1); e[1].position, e[1].color = 1.0, (3.0, 3.1, 3.3, 1)
        for p, c in ((.44, .20), (.52, .95), (.66, .55), (.82, 1.5)): x = e.new(p); x.color = (c, c, c * 1.04, 1)
        ma = N('ShaderNodeMapRange'); ma.inputs['From Min'].default_value = -1
        L(tc.outputs['Generated'], sx.inputs[0]); L(sx.outputs['Z'], ma.inputs['Value']); L(ma.outputs[0], cr.inputs[0]); L(cr.outputs[0], bg.inputs[0])
        L(lp.outputs['Is Camera Ray'], mix.inputs[0]); L(bg.outputs[0], mix.inputs[1]); L(cam.outputs[0], mix.inputs[2]); L(mix.outputs[0], out.inputs[0])
        for k, (e_, rx, rz) in enumerate(((4.0, 50, -55), (2.6, 55, 120), (2.0, 74, 30))):
            s = bpy.data.objects.new('key%d' % k, bpy.data.lights.new('key%d' % k, 'SUN')); sc.collection.objects.link(s)
            s.data.energy = e_; s.data.angle = math.radians(12); s.rotation_euler = (math.radians(rx), 0, math.radians(rz))
        for vt in ('AgX', 'Filmic', 'Standard'):
            try: sc.view_settings.view_transform = vt; break
            except Exception: pass
    cd = bpy.data.cameras.new('cam'); cd.lens = lens; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam); sc.camera = cam
    cd.clip_start = .005
    d = Vector((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev)))
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.location = d
    sc.render.resolution_x, sc.render.resolution_y = size; bpy.context.view_layer.update()
    co = [c for v in ob.data.vertices for c in v.co]
    loc, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), co)
    cam.location = loc + d * (loc.length * .08); sc.render.filepath = path
    bpy.ops.render.render(write_still=True); bpy.data.objects.remove(cam)

def tube(pts, f0, f1, wall, b=.6, n=4):
    """Hollow tube with the outline (x, z) from f0 (rear) to f1 (front)."""
    o = rpoly(pts, n); w = wall - b * .5
    rows = [(f0, b), (f0 + b, 0), (f1 - b, 0), (f1, b), (f1, w), (f1 - b, wall), (f0 + b, wall), (f0, w)]
    return loft([[V(p.x, f, p.y) for p in (inset(o, i) if i else o)] for f, i in rows], loop=True)

def spin(bm, deg, z):
    """Turn a part around the line x = 0 at height z (parallel to the barrel)."""
    c = V(0, 0, z); bm.transform(Matrix.Translation(c) @ Matrix.Rotation(math.radians(-deg), 4, 'Y') @ Matrix.Translation(-c))
    return bm

def rail(f0, f1, z0, flip=False, pitch=10.0):
    """Accessory rail: continuous base plus cross lugs. flip hangs it under z0."""
    k = -1 if flip else 1
    P = lambda pts: [(x, z0 + k * z) for x, z in pts]
    bms = [bar([(f0, P([(-7.4, -.6), (7.4, -.6), (9.9, 2.4), (-9.9, 2.4)])), (f1, P([(-7.4, -.6), (7.4, -.6), (9.9, 2.4), (-9.9, 2.4)]))], 0)]
    lug = P([(-9.9, 2.3), (9.9, 2.3), (10.6, 3.3), (9.2, 5.6), (-9.2, 5.6), (-10.6, 3.3)])
    n = int((f1 - f0 - 4.7) / pitch)
    for i in range(n + 1): bms.append(bar([(f0 + i * pitch, lug), (f0 + i * pitch + 4.7, lug)], 0))
    return merge(*bms)

# ------------------------------------------------------------------ weapons
def wpn_pistol():
    zb = 55.5                                                                      # bore axis
    sl = lambda w, t: [(.7 - w, 41.2, .4), (w - .7, 41.2, .4), (w - .7, 46.4), (w, 47.3), (w, 60.6, 1.2), (w - 3.4, t, 1.6), (3.4 - w, t, 1.6), (-w, 60.6, 1.2), (-w, 47.3), (.7 - w, 46.4)]
    slide = add(bar([(-34, sl(12.7, 66.4)), (130, sl(12.7, 66.4)), (148.5, sl(11.4, 65.8))], .9, 2, 1), 'GunMetal', 'slide')
    cut(slide, box(24, 37, 14, -3.2, 80, 63, 1.0), cyl(7.3, 30, 0, 142, zb, 'f', 20, 0), cyl(3.5, 30, 0, 142, 44.9, 'f', 12, 0), box(2.4, 42, 1.4, 0, 120, 66.6, 0), bevel=.35, deg=64)
    g = [vgroove(s * 12.7, -27 + 3.6 * i, 48.4, 59.4, 2.5, .9, 3) for s in (1, -1) for i in range(7)]
    cut(slide, *g, *[vgroove(s * 12.7, 113 + 3.6 * i, 48.4, 59.4, 2.5, .9, 3) for s in (1, -1) for i in range(4)])
    add(box(17, 35.4, 14, 0, 80.2, 58.8, .9, 1), 'GunSteel', 'hood')
    add(box(1.2, 14, 3.4, -12.2, 53.6, 57.6, .3, 1), 'GunSteel', 'extractor')
    add(lathe([(125, 0), (125, 6.8), (150.2, 6.8), (151, 6.0), (151, 5.0), (149.8, 4.5), (126, 4.5), (126, 0)], 20, 0, zb), 'GunSteel', 'barrel')
    add(lathe([(124, 0), (124, 3.2), (148.9, 3.2), (149.6, 2.6), (149.6, 1.5), (147, 1.4), (147, 0)], 12, 0, 44.9), 'GunSteel', 'guide')
    add(box(21, 1.6, 18.0, 0, -34.2, 53, .5, 1), 'GunPolymer', 'backplate'); add(cyl(2.0, 1.2, 0, -35, 56, 'f', 10, .2), 'GunSteel', 'striker')
    rear = add(plate([(-30, 65.6), (-18, 65.6), (-19, 70.4, .6), (-28, 71.4, .6), (-30, 69.4, .5)], -9.6, 9.6, .5, 1), 'GunMetal', 'rearsight')
    cut(rear, box(3.8, 30, 5, 0, -25, 71.6, 0))
    for x in (-4.8, 4.8): add(cyl(.95, .9, x, -29.8, 68.2, 'f', 8, .1), 'GunSteel', 'dot')
    add(plate([(135, 65), (145, 65), (143.5, 70.4, .6), (137.5, 70.8, .6)], -1.8, 1.8, .4, 1), 'GunMetal', 'frontsight')
    add(cyl(1.15, 1.6, 0, 136.8, 68.9, 'f', 10, .15), 'GunRed', 'fiber')
    # frame: dust cover with accessory rail, tang, trigger guard
    frame = add(plate([(24, 41.6, .5), (144.5, 41.6, .5), (144.5, 31, 2.5), (140, 28, 2), (84, 28, 4), (79, 26.4, 2), (44, 26.4, 4), (24, 31)], -13.1, 13.1, 1.6, 2, 3), 'GunPolymer', 'frame')
    cut(frame, *[box(4, 64, 2.6, s * 13.6, 122, 33.4, 0) for s in (1, -1)], *[box(40, 5.2, 3.0, 0, f, 28, 0) for f in (101, 111, 121, 131)])
    add(box(26.4, 103, 2.2, 0, 91, 40.6, 0), 'GunPolymer', 'railtop')
    tg = rpoly([(83, 34), (81.5, 16, 6), (77, 2.0, 9), (50, -1.6, 14), (33, .5, 6), (22, 6)], 4, True)
    add(sweep(tg, rrect(11.5, 4.6, 1.5, 1)), 'GunPolymer', 'guard')
    add(plate([(50.5, 34), (59.5, 34), (59.3, 24, 4), (55.2, 15, 5), (55.6, 8, 2), (58.2, 4.4, .8), (56.4, 2.9, .8), (52, 5.4, 3), (49.4, 13, 6), (50.6, 24, 4)], -3.8, 3.8, .9, 1, 2), 'GunPolymer', 'trigger')
    add(plate([(53, 30), (60.2, 28), (59.6, 22, 3), (56.0, 14.5, 4), (56.4, 8.5), (54, 8.5), (53, 16)], -1.1, 1.1, .4, 1, 2), 'GunMetal', 'triggersafety')
    # grip: swelling body, strap ribs, checkering
    S = [(5.2, 41.4, 26.5, 82, 3, 0), (4.6, 36.0, 26.5, 83, 4, 0), (6.6, 31.5, 26.5, 75, 6.5, 0), (8.8, 27, 26.7, 62, 9, -3), (8.3, 21, 27.4, 52, 10, -8), (5.2, 12, 29.0, 48.4, 11, -13), (.0, 0, 30.4, 48.2, 11.5, -16),
         (-4.8, -16, 30.6, 48.2, 11.5, -16), (-9.8, -34, 29.8, 47.6, 11, -16), (-14.2, -50, 29.4, 47, 10, -16), (-16.0, -57, 30, 47.4, 9.5, -16)]
    add(stack(S, 3, 1.0, 1), 'GunPolymer', 'grip')
    grip_texture(PARTS[-1], S, 4, -49, 12.5, 9)
    for i in range(10):                                                            # front and back strap ribs
        for k, z in ((0, -9 - 4.6 * i), (1, 3 - 4.6 * i)):
            add(box(9.5, 1.6, 2.0, 0, grip_at(S, z)[k] + (-.25, .25)[k], z, 0, tilt=-16), 'GunPolymer', 'strap')
    add(stack([(-17.8, -59.8, 30.2, 50, 8, -16), (-18.3, -61.4, 31, 51, 8, -16), (-19.3, -65.0, 29, 50, 8, -16)], 3, 1.2, 1), 'GunPolymer', 'magbase')
    add(stack([(-16.4, -55, 27, 43, 7, -16), (-18, -61, 27, 43, 7, -16)], 2, .2, 1), 'GunMetal', 'mag')
    # controls
    add(plate([(17, 35.6, 1), (45, 36.8, 1), (45, 40.4, 1), (28, 40.4, .6), (26, 39.2, .6), (17, 39.2, 1)], 12.4, 15.0, .5, 1, 1), 'GunMetal', 'slidestop')
    for i in range(4): add(box(.8, .9, 2.4, 15.0, 19 + 1.9 * i, 37.4, 0), 'GunMetal', 'ridge')
    for s in (1, -1):
        add(plate([(63, 33.8, .8), (72, 33.8, .8), (72, 37.0, .8), (63, 37.0, .8)], 12.4 if s > 0 else -14.2, 14.2 if s > 0 else -12.4, .4, 1, 2), 'GunMetal', 'takedown')
        for f, z in ((54, 31.5), (16, 31.0)): add(cyl(1.5, 1.4, s * 13.0, f, z, 'x', 8, .25), 'GunMetal', 'pin')
    add(plate([(16.5, 12.5, 1.6), (22.5, 11, 1.6), (23.8, 16.6, 1.6), (17.8, 18.1, 1.6)], 8, 15.6, .7, 1, 2), 'GunPolymer', 'magrelease')
    add(box(8, 26, .9, 0, 64, 26.6, .2, 1), 'GunSteel', 'plate')
    finish('wpn_pistol', {'Muzzle': (0, 151, zb), 'Shell': (-11, 80, 62), 'LeftHand': (0, grip_at(S, -12)[0] + 2, -12)})

def wpn_rifle():
    zb = 80.0                                                                      # bore axis
    # upper receiver with ejection port, bolt, dust cover, deflector, forward assist, charging handle
    up = [(-12.4, 61.5, 1), (12.4, 61.5, 1), (15.2, 68, 3), (15.2, 87, 5), (10.4, 97.4, 2), (-10.4, 97.4, 2), (-15.2, 87, 5), (-15.2, 68, 3)]
    upper = add(bar([(-42, up), (150, up)], 1.0, 1, 2), 'GunMetal', 'upper')
    cut(upper, plate([(80, 71.5, 2), (132, 71.5, 2), (132, 88, 4), (80, 88, 4)], -20, 3, 0), bevel=.4, deg=64)
    add(lathe([(58, 0), (58, 11.6), (112, 11.6), (112.5, 10.4), (118, 10.4), (118.5, 11.6), (138, 11.6), (138, 0)], 14, 0, zb), 'GunSteel', 'carrier')
    dc = plate([(80, 0, 1.5), (132, 0, 1.5), (132, 15.5, 1.5), (80, 15.5, 1.5)], -.7, .7, .4, 1, 2)
    dc.transform(Matrix.Translation(V(-19.3, 0, 56.4)) @ Matrix.Rotation(math.radians(13), 4, 'Y')); add(dc, 'GunMetal', 'dustcover')
    add(cyl(1.5, 56, -15.8, 106, 71.0, 'f', 6, 0), 'GunSteel', 'hinge')
    add(bar([(62, [(-13, 75), (-15, 75), (-15, 89), (-13, 89)]), (76, [(-13, 73), (-21, 75.5), (-20.5, 86), (-13, 91)]), (79, [(-13, 73), (-20, 75.5), (-19.5, 86), (-13, 91)])], .4, 1), 'GunMetal', 'deflector')
    fa = cyl(6.2, 26, 0, 0, 0, 'f', 10, .8); fa.transform(Matrix.Translation(V(-16, 42, 80)) @ Matrix.Rotation(math.radians(16), 4, 'Z')); add(fa, 'GunMetal', 'assist')
    fb = cyl(4.6, 5, 0, -14.5, 0, 'f', 10, .6); fb.transform(Matrix.Translation(V(-16, 42, 80)) @ Matrix.Rotation(math.radians(16), 4, 'Z')); add(fb, 'GunSteel', 'assistbtn')
    add(plate([(-52, 89.5, 1), (-30, 89.5), (-30, 96.6), (-52, 96.6, 1)], -6, 6, .5, 1, 2), 'GunMetal', 'chstem')
    add(bar([(-53, rrect(40, 6.6, 1.5, 2, 0, 93.2)), (-44, rrect(32, 6.6, 1.5, 2, 0, 93.2))], .7, 1), 'GunMetal', 'chhandle')
    add(box(5, 7.5, 8, 17, -48, 93.2, .8, 1), 'GunSteel', 'chlatch')
    # handguard: hollow octagon with cut-outs, barrel inside, rail along the whole top
    hg = [(-11, 58.4, 2), (11, 58.4, 2), (19.4, 67.5, 2), (19.4, 90, 2), (11.5, 98.0, 2), (-11.5, 98.0, 2), (-19.4, 90, 2), (-19.4, 67.5, 2)]
    guard = add(tube(hg, 151, 400, 2.6, .7, 2), 'GunMetal', 'handguard')
    slot = lambda f: plate([(f, 75.6, 3.3), (f + 34, 75.6, 3.3), (f + 34, 82.4, 3.3), (f, 82.4, 3.3)], 8, 34, 0, n=1)
    cut(guard, *[spin(slot(178 + 44 * i), a, 79) for i in range(5) for a in (0, 180)], *[spin(slot(200 + 44 * i), a, 79) for i in range(4) for a in (-46, -134)])
    add(tube([(-17, 64, 3), (17, 64, 3), (18.2, 92, 3), (-18.2, 92, 3)], 146, 156, 8, .6, 1), 'GunMetal', 'barrelnut')
    add(rail(-38, 400, 97.2), 'GunMetal', 'rail')
    for s in (1, -1):
        for f in (162, 390): add(stud(s * 19.4, f, 70.5, 2.2, s, .8, 6), 'GunSteel', 'screw')
    # barrel and flash hider
    add(lathe([(120, 0), (120, 10.2), (392, 10.2), (394, 9.2), (508, 9.2), (508, 0)], 18, 0, zb), 'GunMetal', 'barrel')
    add(box(19, 30, 24, 0, 345, 84, 2.0, 1), 'GunMetal', 'gasblock'); add(cyl(2.4, 180, 0, 255, 93, 'f', 6, 0), 'GunSteel', 'gastube')
    fh = add(lathe([(500, 0), (500, 10.4), (508, 11.0), (514, 11.0), (515.5, 9.8), (518, 9.8), (519.5, 11.2), (557, 11.2), (560, 9.6), (560, 6.2), (556, 5.0), (516, 4.4), (516, 0)], 18, 0, zb), 'GunMetal', 'hider')
    cut(fh, *[spin(plate([(524, zb - 1.7), (553, zb - 1.7), (553, zb + 1.7), (524, zb + 1.7)], 2, 20, 0), a, zb) for a in (0, 90, 180, 270)])
    rifle_lower(zb)
    finish('wpn_rifle', {'Muzzle': (0, 560, zb), 'Shell': (-18, 108, 80), 'LeftHand': (0, 285, 57)})

def red_dot(f, z, rt):
    """Tube red-dot sight: tube centre (f, z), rt = top of the rail it clamps to."""
    add(lathe([(f - 36, 16.4), (f - 35, 17), (f - 24, 17), (f - 22, 15.4), (f + 18, 15.4), (f + 21, 18), (f + 38, 18), (f + 39, 17.4), (f + 39, 15.2), (f + 30, 14.4), (f - 30, 14.2), (f - 36, 14.8)], 16, 0, z, loop=True), 'GunMetal', 'optic')
    add(cyl(14.9, 1.4, 0, f + 33, z, 'f', 16, 0), 'GunGlass', 'lens'); add(cyl(14.8, 1.4, 0, f - 31, z, 'f', 16, 0), 'GunGlass', 'lens')
    add(cyl(.8, .8, 0, f - 31.8, z, 'f', 6, 0), 'GunRed', 'dot')
    for s in ('z', 'x'):                                                           # elevation and windage turrets
        t = lathe([(-19, 0), (-19, 5.8), (-18, 7.0), (-15.6, 7.0), (-15.6, 8.6), (-10, 8.6), (-10, 0)], 12); t.transform(Matrix.Rotation(math.pi / 2, 4, 'Z'))
        t.transform(Matrix.Rotation(math.pi / 2, 4, 'Y') if s == 'z' else Matrix.Identity(4)); lo = min(v.co.x if s == 'x' else -v.co.z for v in t.verts)
        if lo > -.015: t.transform(Matrix.Diagonal((-1, 1, 1, 1)) if s == 'x' else Matrix.Diagonal((1, 1, -1, 1)))
        t.transform(Matrix.Translation(V(-3.5 if s == 'x' else 0, f, z + (3.5 if s == 'z' else 0)))); add(t, 'GunMetal', 'turret')
    add(plate([(f - 22, rt - 1), (f + 22, rt - 1), (f + 22, rt + 5, 1.5), (f + 15, z - 13, 3), (f - 15, z - 13, 3), (f - 22, rt + 5, 1.5)], -7.5, 7.5, .8, 1, 2), 'GunMetal', 'mount')
    add(bar([(f - 22, [(-13.5, rt - 5.5, 1), (13.5, rt - 5.5, 1), (13.5, rt + 3, 2), (-13.5, rt + 3, 2)]), (f + 22, [(-13.5, rt - 5.5, 1), (13.5, rt - 5.5, 1), (13.5, rt + 3, 2), (-13.5, rt + 3, 2)])], .7, 1, 2), 'GunMetal', 'clamp')
    for k in (-13, 13): add(cyl(3.0, 31, 0, f + k, rt - 1.6, 'x', 6, 0), 'GunSteel', 'bolt')

def rifle_grip(S, z0, z1, n=7, hw=12.0):
    add(stack(S, 3, 1.0, 1), 'GunPolymer', 'grip'); grip_texture(PARTS[-1], S, z0, z1, hw, n)

def curved_mag(f, z, R, deg, w, d, start, step, mat='GunPolymer'):
    """Curved box magazine hanging from (f, z) and bending forwards, with moulded ribs and a floor plate."""
    at = lambda a, ww, dd, r=3: (f + R * (1 - math.cos(math.radians(a))), z - R * math.sin(math.radians(a)), ww, dd, r, a)
    secs = [at(0, w, d), at(start, w, d)]; a = start
    while a + step < deg - .6:
        secs += [at(a + step * .30, w, d), at(a + step * .33, w + 1.8, d + 1.4), at(a + step * .88, w + 1.8, d + 1.4), at(a + step * .91, w, d)]; a += step
    secs.append(at(deg, w, d)); add(stack(secs, 1, .4, 1), mat, 'mag')
    add(stack([at(deg - .5, w + 2.5, d + 3), at(deg + .6, w + 3.5, d + 5), at(deg + 1.2, w + 2.5, d + 4)], 2, .8, 1), mat, 'magfloor')

def rifle_lower(zb):
    add(plate([(-43, 63), (136, 63), (146, 60, 3), (147, 52, 4), (139, 45, 3), (139, 40), (76, 40), (72, 37, 3), (22, 37, 4), (14, 39), (-14, 39), (-28, 42, 6), (-43, 57, 4)], -11.6, 11.6, 1.0, 2, 3), 'GunMetal', 'lower')
    add(plate([(74, 61.5), (141, 61.5), (141.5, 40, 2), (146, 14, 3), (144, 10.5, 2), (80, 9, 2), (75, 14, 4), (74, 40, 2)], -14.8, 14.8, 1.5, 2, 2), 'GunMetal', 'magwell')
    for s in (1, -1):
        add(plate([(84, 50, 2), (132, 50, 2), (136, 20, 2), (86, 19, 2)], 14.2 if s > 0 else -15.5, 15.5 if s > 0 else -14.2, .5, 1, 1), 'GunMetal', 'panel')
    add(lathe([(-44, 0), (-44, 17.4), (-30, 17.4), (-22, 14), (-22, 0)], 16, 0, 79), 'GunMetal', 'tower')
    add(sweep(rpoly([(74, 40), (72, 17, 5), (66, 13, 6), (34, 10, 8), (25, 26, 4), (18, 34)], 2, True), rrect(11, 4, 1.2, 1)), 'GunMetal', 'guardbow')
    add(plate([(45, 40), (55, 40), (54, 30, 5), (49.6, 24, 4), (50, 18, 3), (54, 14.5, 1), (52, 13, 1), (46.5, 17, 4), (44, 24, 5), (45.5, 32, 4)], -3.6, 3.6, .9, 1, 1), 'GunSteel', 'trigger')
    curved_mag(108, 30, 430, 17, 22.6, 60, 4.2, 2.45)
    S = [(10, 41, 22.5, 42, 5, -6), (8.5, 34, 23.5, 42, 7, -12), (4.6, 16, 26.6, 45, 10, -21), (0, 0, 28.4, 46, 11, -25), (-6.6, -15, 28.6, 46, 11, -25), (-14, -32, 28.4, 47, 11, -25), (-20.6, -47, 29, 49, 11, -25), (-24.4, -56, 30, 51, 11, -25)]
    rifle_grip(S, 4, -45, 6)
    # controls
    for s in (1, -1):
        for f, z, r in ((-24, 55, 3.2), (47, 44, 1.7), (64, 44, 1.7)): add(stud(s * 11.6, f, z, r, s, .8, 8 if r > 2 else 6), 'GunSteel', 'pin')
        add(stud(s * 11.8, 16, 47, 4.6, s, 2.0, 8), 'GunMetal', 'selector'); add(plate([(16, 44.5, 2), (36, 46, 1.5), (36, 49.5, 1.5), (16, 50.5, 2)], s * 13.6 - 1.3, s * 13.6 + 1.3, .5, 1, 1), 'GunMetal', 'lever')
    add(cyl(1.2, 1.2, 11.5, 30, 54, 'x', 8, 0), 'GunRed', 'fire')
    add(stud(-13, 69, 46.5, 3.6, -1, 1.6, 10), 'GunMetal', 'magbutton'); add(plate([(63, 41, 3), (76, 41, 3), (76, 52, 3), (63, 52, 3)], -13.2, -11, .5, 1, 2), 'GunMetal', 'fence')
    add(plate([(62, 46, 1), (71, 46, 1), (72.5, 59, 2), (66, 61, 2), (60, 57, 2)], 11, 14.6, .7, 1, 1), 'GunMetal', 'boltcatch')
    # stock on its buffer tube
    add(lathe([(-40, 0), (-40, 14.8), (-120, 14.8), (-120, 0)], 18, 0, 79), 'GunMetal', 'buffer')
    add(lathe([(-46, 12), (-46.5, 16.2), (-48.5, 16.2), (-49, 18), (-55, 18), (-56, 17), (-56, 12)], 12, 0, 79, loop=True), 'GunMetal', 'castlenut')
    add(plate([(-60, 61, 2), (-110, 61), (-110, 70), (-60, 70)], -5, 5, .7, 1, 1), 'GunMetal', 'key')
    stock = add(plate([(-92, 96.5, 3), (-262, 98, 4), (-270, 94, 3), (-272, 6, 6), (-260, -3, 7), (-244, 2, 10), (-172, 46, 16), (-112, 56, 6), (-92, 60, 4)], -15.5, 15.5, 3.0, 2, 2), 'GunPolymer', 'stock')
    cut(stock, plate([(-256, 16, 6), (-256, 48, 6), (-184, 55, 5)], -30, 30, 0, n=3), bevel=1.0, deg=64)
    add(bar([(-252, [(-20, 68, 5), (20, 68, 5), (17.5, 99.5, 7), (-17.5, 99.5, 7)]), (-112, [(-20, 70, 5), (20, 70, 5), (17, 97.5, 7), (-17, 97.5, 7)])], 2.5, 1, 2), 'GunPolymer', 'cheek')
    pad = add(plate([(-268, 99.5, 4), (-280, 97, 4), (-281, 2, 5), (-270, -6, 5)], -16, 16, 2.6, 2, 2), 'GunPolymer', 'buttpad')
    cut(pad, *[box(40, 3, 2.4, 0, -281.4, 18 + 15 * i, 0) for i in range(5)])
    add(plate([(-100, 63, 1), (-150, 60, 1), (-154, 43, 3), (-146, 43, 3), (-138, 49, 3), (-100, 55, 2)], -6, 6, .8, 1, 2), 'GunPolymer', 'stocklever')
    for s in (1, -1): add(stud(s * 19.6, -232, 80, 5.6, s, .9, 10), 'GunSteel', 'qd')
    add(wire([(17 + 9 * math.sin(a), -44, 74 + 8 * math.cos(a)) for a in [2 * math.pi * k / 9 for k in range(9)]], 1.5, 4, True), 'GunSteel', 'slingloop')
    add(wire([(0, 386 + 10 * math.sin(a), 52 + 8 * math.cos(a)) for a in [2 * math.pi * k / 9 for k in range(9)]], 1.5, 4, True), 'GunSteel', 'slingloop')
    # sights
    red_dot(62, 139, 102.8)
    for f in (-24, 386): add(plate([(f - 11, 101), (f + 11, 101), (f + 10, 108, 2), (f + 2, 110.5, 2), (f - 10, 110, 2)], -10, 10, .8, 1, 2), 'GunPolymer', 'flipsight'); add(cyl(2.2, 23, 0, f - 6, 106, 'x', 6, 0), 'GunSteel', 'hinge')

def turned(prof, x, f, seg=16, loop=False):
    """Solid (or ring) turned around a vertical axis: profile (z, r)."""
    bm = lathe([(z, r) for z, r in prof], seg, loop=loop); bm.transform(Matrix.Rotation(-math.pi / 2, 4, 'X')); bm.transform(Matrix.Translation(V(x, f, 0)))
    return bm

def wpn_smg():
    zb = 66.0
    up = [(-14.5, 50, 1), (14.5, 50, 1), (17, 55, 2), (17, 75, 3), (11, 84.4, 2), (-11, 84.4, 2), (-17, 75, 3), (-17, 55, 2)]
    upper = add(bar([(-72, up), (162, up)], 1.2, 2, 2), 'GunMetal', 'upper')
    vent = [plate([(112 + 17 * i, 58, 2.6), (118 + 17 * i, 58, 2.6), (124 + 17 * i, 72, 2.6), (118 + 17 * i, 72, 2.6)], s * 17 - 6, s * 17 + 6, 0, n=1) for s in (1, -1) for i in range(3)]
    cut(upper, plate([(52, 58, 2), (96, 58, 2), (96, 76, 4), (52, 76, 4)], -22, -2, 0, n=2), bevel=.4, deg=64)
    cut(upper, box(6, 78, 4.2, 17, 66, 79.4, 0), *vent)
    add(lathe([(40, 0), (40, 12), (74, 12), (74.6, 11), (78, 11), (78.6, 12), (104, 12), (104, 0)], 14, 0, zb), 'GunSteel', 'bolt')
    add(box(3, 9, 5, -13, 47, 67, .6, 1), 'GunSteel', 'extractor')
    add(cyl(2.6, 20, 20, 92, 79, 'x', 10, .6), 'GunSteel', 'chstem'); add(cyl(5.2, 15, 28, 92, 79, 'x', 12, 1.4), 'GunPolymer', 'chknob')
    add(box(3, 16, 3.2, 14.4, 92, 79.3, .4, 1), 'GunSteel', 'chslide')
    add(bar([(-78, [(-17.6, 46, 3), (17.6, 46, 3), (17.6, 78, 4), (12, 86, 3), (-12, 86, 3), (-17.6, 78, 4)]), (-68, [(-17.6, 46, 3), (17.6, 46, 3), (17.6, 78, 4), (12, 86, 3), (-12, 86, 3), (-17.6, 78, 4)])], 1.2, 1, 2), 'GunPolymer', 'endcap')
    add(rail(-62, 158, 84.2), 'GunMetal', 'rail')
    # barrel, compensator, front cap
    add(lathe([(150, 0), (150, 8.4), (196, 8.4), (196, 0)], 16, 0, zb), 'GunMetal', 'barrel')
    add(bar([(158, [(-15, 52, 3), (15, 52, 3), (15, 78, 5), (-15, 78, 5)]), (168, [(-13, 54, 3), (13, 54, 3), (13, 77, 5), (-13, 77, 5)])], 1.2, 1, 2), 'GunMetal', 'frontcap')
    comp = add(lathe([(184, 0), (184, 10.2), (190, 10.8), (194, 10.8), (195, 9.6), (197, 9.6), (198, 10.8), (222, 10.8), (225, 9.0), (225, 6.0), (222, 4.8), (198, 4.8), (198, 0)], 18, 0, zb), 'GunMetal', 'comp')
    cut(comp, *[spin(box(30, 4.4, 4.4, 0, f, zb, 0), a, zb) for f in (206, 214) for a in (45, 135)])
    # lower frame, magazine well, trigger, grip
    add(plate([(-70, 52), (108, 52), (108, 40, 3), (60, 38), (56, 34, 3), (24, 33.5, 4), (10, 38), (-14, 38), (-30, 41, 6), (-68, 44, 4)], -14.2, 14.2, 1.4, 2, 2), 'GunPolymer', 'lower')
    add(plate([(57, 51), (106, 51), (107, 30, 4), (107, 12, 2), (104, 9.5, 2), (62, 9.5, 2), (58, 13, 3), (57, 32, 2)], -16.2, 16.2, 1.6, 2, 2), 'GunPolymer', 'magwell')
    for s in (1, -1):
        for i in range(3): add(plate([(66 + 11 * i, 17, 1), (70 + 11 * i, 17, 1), (70 + 11 * i, 42, 1), (66 + 11 * i, 42, 1)], s * 16.6 - 1.0, s * 16.6 + .4 if s > 0 else s * 16.6 + 1.0, .3, 1, 1), 'GunPolymer', 'rib')
    curved_mag(82, 34, 360, 21.6, 22.4, 37, 4.6, 2.75, 'GunMetal')
    add(sweep(rpoly([(58, 36), (57, 14, 5), (50, 9.5, 6), (31, 8.5, 7), (23, 22, 4), (16, 31)], 3, True), rrect(11, 4.2, 1.3, 1)), 'GunPolymer', 'guardbow')
    add(plate([(38, 38), (48, 38), (47, 28, 5), (42.6, 22, 4), (43, 16, 3), (46.6, 12.4, 1), (44.8, 11, 1), (39.6, 15, 4), (37, 22, 5), (38.5, 30, 4)], -3.6, 3.6, .9, 1, 1), 'GunSteel', 'trigger')
    S = [(6, 42, 25, 44, 6, -6), (5.6, 34, 25.6, 44, 8, -9), (3.2, 16, 27.4, 45.5, 10, -14), (0, 0, 29, 46, 11, -17), (-4.6, -15, 29, 46, 11, -17), (-10, -32, 28.6, 46, 11, -17), (-14.8, -48, 29, 47, 11, -17), (-17, -56, 29.6, 48, 10, -17)]
    rifle_grip(S, 8, -47, 8)
    for i in range(6): z = -6 - 7 * i; add(box(10, 2.4, 2.4, 0, grip_at(S, z)[0] - .3, z, 0, tilt=-17), 'GunPolymer', 'strap')
    for s in (1, -1):
        for f, z, r in ((-52, 46.5, 3.0), (100, 46, 3.0), (34, 41.5, 1.8), (52, 41.5, 1.8)): add(stud(s * 14.2, f, z, r, s, .8, 8 if r > 2 else 6), 'GunSteel', 'pin')
        add(stud(s * 14.2, 4, 45, 4.6, s, 2.2, 8), 'GunMetal', 'selector'); add(plate([(3, 42.6, 2), (24, 44, 1.5), (24, 47.4, 1.5), (3, 48, 2)], s * 16 - 1.2, s * 16 + 1.2, .5, 1, 1), 'GunMetal', 'lever')
    add(cyl(1.2, 1.2, 14.2, 28, 48, 'x', 8, 0), 'GunRed', 'fire'); add(plate([(50, 16, 1.5), (57, 15, 1), (58, 33, 1), (53, 34, 1.5)], -5, 5, .8, 1, 1), 'GunMetal', 'magpaddle')
    # front furniture and stubby foregrip
    add(plate([(106, 56), (160, 56), (160, 47, 4), (154, 43, 4), (112, 41, 3), (106, 41)], -16.4, 16.4, 2.0, 2, 2), 'GunPolymer', 'foreend')
    cut(PARTS[-1], *[vgroove(s * 16.4, 120 + 7.5 * i, 43.5, 53.5, 3, 1.0, 2) for s in (1, -1) for i in range(5)])
    g = [(45, 0), (45, 15.5), (41.5, 15.5), (40.5, 13.2)]
    for i in range(5): g += [(37.5 - 9 * i, 15.2 + .3 * i), (33.0 - 9 * i, 15.6 + .3 * i), (31.6 - 9 * i, 14.0 + .3 * i)]
    add(turned(g + [(-12, 15.4), (-16, 16.6), (-21, 16.4), (-24, 13.5), (-24, 0)], 0, 135, 14), 'GunPolymer', 'foregrip')
    # collapsible wire stock
    for s in (1, -1):
        add(cyl(4.2, 176, s * 19.6, -150, 66, 'f', 10, .6), 'GunMetal', 'rod'); add(box(9, 26, 15, s * 18.4, -62, 66, 1.5, 1), 'GunMetal', 'rodblock')
    butt = add(plate([(-226, 78, 4), (-238, 80, 4), (-240.5, 60, 8), (-240, 14, 12), (-243, -8, 5), (-236, -12, 4), (-229, 4, 10), (-226, 40, 10)], -24, 24, 3.0, 2, 2), 'GunPolymer', 'butt')
    cut(butt, *[box(60, 4, 2.4, 0, -241, 3 + 9.5 * i, 0) for i in range(8)])
    add(plate([(-60, 52), (-66, 52), (-72, 38, 3), (-66, 36, 2), (-58, 44, 2)], -5, 5, .8, 1, 1), 'GunMetal', 'stocklatch')
    add(wire([(0, -74 + 9 * math.sin(a) - 8, 52 + 8 * math.cos(a)) for a in [2 * math.pi * k / 10 for k in range(10)]], 1.6, 5, True), 'GunSteel', 'slingloop')
    # open reflex sight
    add(bar([(-8, [(-13, 85, 1), (13, 85, 1), (13, 93, 2), (-13, 93, 2)]), (40, [(-13, 85, 1), (13, 85, 1), (13, 93, 2), (-13, 93, 2)])], .9, 1, 2), 'GunMetal', 'sightbase')
    add(box(17, 24, 10, 0, 4, 96, 2, 1), 'GunMetal', 'emitter'); add(box(3, 8, 1.2, 0, 12, 101, .3, 1), 'GunRed', 'led')
    hood = add(tube([(-15, 92, 3), (15, 92, 3), (15, 119, 6), (-15, 119, 6)], 22, 38, 2.6, .6, 3), 'GunMetal', 'hood')
    add(box(26, 1.4, 24, 0, 30, 105.5, 0), 'GunGlass', 'pane')
    for k in (4, 28): add(cyl(2.8, 30, 0, k, 87, 'x', 6, 0), 'GunSteel', 'bolt')
    finish('wpn_smg', {'Muzzle': (0, 225, zb), 'Shell': (-18, 74, 68), 'LeftHand': (0, 135, 12)})

def wpn_shotgun():
    zb, zm = 50.0, 23.0                                                            # bore and magazine tube axes
    rc = lambda t, w: [(-w + 3, 16.5, 3), (w - 3, 16.5, 3), (w, 24, 3), (w, t - 10, 6), (w - 7, t, 5), (7 - w, t, 5), (-w, t - 10, 6), (-w, 24, 3)]
    rec = add(bar([(48, rc(60, 15.4)), (64, rc(65.5, 16.2)), (222, rc(67, 16.2)), (236, rc(65, 15.6))], 1.0, 2, 3), 'GunMetal', 'receiver')
    cut(rec, plate([(128, 38, 4), (204, 38, 4), (204, 59, 5), (128, 59, 5)], -24, 2, 0, n=3), plate([(142, 22, 3), (216, 22, 3), (216, 8), (142, 8)], -10.5, 10.5, 0, n=2), bevel=.5, deg=64)
    cut(rec, *[box(1.0, 130, 1.4, x, 140, 67, 0) for x in (-5, -2.5, 0, 2.5, 5)])
    add(lathe([(110, 0), (110, 12.4), (166, 12.4), (166.6, 11.2), (170, 11.2), (170.6, 12.4), (222, 12.4), (222, 0)], 16, 0, zb - 1), 'GunSteel', 'bolt')
    add(box(3, 34, 5, -11.6, 186, 52, .8, 1), 'GunMetal', 'extractor'); add(box(19.5, 76, 2.4, 0, 178, 21.6, .6, 1, 3), 'GunSteel', 'lifter')
    for s in (1, -1):
        for f, z, r in ((74, 26, 3.0), (136, 25, 3.0), (214, 29, 2.2)): add(stud(s * 16.0, f, z, r, s, .8, 8), 'GunSteel', 'pin')
    # barrel, magazine tube, clamp, cap, sights
    add(lathe([(222, 0), (222, 13.6), (252, 13.6), (300, 11.8), (430, 11.2), (688.6, 10.9), (690, 10.0), (690, 9.3), (640, 9.1), (640, 0)], 22, 0, zb), 'GunMetal', 'barrel')
    add(lathe([(226, 0), (226, 12.6), (588, 12.6), (588, 0)], 20, 0, zm), 'GunMetal', 'tube')
    cap = [(584, 0), (584, 13.8), (590, 13.8), (591, 12.6)]
    for i in range(3): cap += [(593 + 6 * i, 13.8), (596 + 6 * i, 13.8), (597 + 6 * i, 12.9)]
    add(lathe(cap + [(612, 11.5), (614, 8), (614, 0)], 18, 0, zm), 'GunMetal', 'cap')
    for z, r in ((zb, 11.0), (zm, 12.5)): add(lathe([(566, r - 1), (565, r + 1.8), (566, r + 2.8), (580, r + 2.8), (581, r + 1.8), (580, r - 1)], 20, 0, z, loop=True), 'GunMetal', 'band')
    add(box(9, 14, 12, 0, 573, 36.5, .8, 1), 'GunMetal', 'bandblock'); add(screw(5, 573, 36.5, 2.6, 1, .8, 10), 'GunSteel', 'screw')
    add(wire([(0, 600 + 10 * math.sin(a), 4 + 8.5 * math.cos(a)) for a in [2 * math.pi * k / 12 for k in range(12)]], 1.7, 6, True), 'GunSteel', 'swivel')
    add(plate([(652, 59.5), (682, 59.5), (680, 64, 1), (672, 67.5, 1), (668, 67.5, 1)], -3, 3, .6, 1, 1), 'GunMetal', 'frontsight'); add(cyl(1.4, 12, 0, 666, 66.6, 'f', 8, .2), 'GunRed', 'bead')
    gr = add(plate([(66, 64), (90, 64), (90, 69, 1), (86, 70.5, 1), (82, 78, 2), (74, 78, 2), (70, 70.5, 1), (66, 69, 1)], -9, 9, .7, 1, 2), 'GunMetal', 'ghostring')
    cut(gr, box(7, 40, 7.4, 0, 78, 74.2, 0), box(10, 40, 4, 0, 78, 79.6, 0))
    # pump with grip ribs, action bars
    pm = lambda k: [(-21 - k, 14, 9), (-12 - k * .7, -2 - k, 9), (12 + k * .7, -2 - k, 9), (21 + k, 14, 9), (19 + k, 35, 5), (-19 - k, 35, 5)]
    secs = [(318, pm(-1.6)), (324, pm(0)), (340, pm(0))]
    for i in range(10): f = 342 + 10 * i; secs += [(f, pm(.6)), (f + 5.6, pm(.6)), (f + 6.8, pm(-1.0)), (f + 8.6, pm(-1.0))]
    secs += [(444, pm(.4)), (458, pm(.6)), (468, pm(-.6))]
    add(bar(secs, 1.6, 1, 2), 'GunWood', 'pump')
    for s in (1, -1): add(box(2.6, 112, 9, s * 13.6, 272, zm + 1, .5, 1), 'GunSteel', 'actionbar')
    add(lathe([(312, 12), (313, 14.6), (319, 14.6), (320, 12)], 16, 0, zm, loop=True), 'GunMetal', 'pumpring')
    # trigger group
    add(plate([(60, 19), (148, 19), (146, 13.2, 2), (64, 13.2, 2)], -10, 10, .8, 1, 2), 'GunMetal', 'triggerplate')
    add(sweep(rpoly([(146, 17), (140, -2, 8), (124, -17, 11), (92, -18, 13), (72, -8, 8), (62, 15)], 5, True), rrect(11, 3.6, 1.2, 1)), 'GunMetal', 'guardbow')
    add(plate([(98, 18), (110, 18), (108.5, 6, 6), (103, -1, 5), (103.4, -7, 2), (106.5, -11, 1), (104.6, -12.4, 1), (99.4, -8, 4), (97, 0, 5), (98.8, 8, 4)], -4, 4, 1.0, 1, 2), 'GunSteel', 'trigger')
    add(cyl(3.4, 24, 0, 74, 9.5, 'x', 10, .6), 'GunMetal', 'safety'); add(cyl(3.5, 1.4, 10.8, 74, 9.5, 'x', 10, 0), 'GunRed', 'safetyring'); add(box(15, 14, 8, 0, 74, 10, 1.5, 1), 'GunMetal', 'safetyhouse')
    # side saddle with five spare shells
    add(box(2.4, 112, 30, 17.2, 148, 40, .8, 1), 'GunMetal', 'saddle')
    for i in range(5):
        f = 106 + 21.0 * i
        add(turned([(10, 0), (10, 8.6), (11.5, 10.0), (62, 10.0), (64, 8.4), (64, 0)], 28.6, f, 12), 'GunRed', 'shell'); add(turned([(64, 0), (64, 10.2), (77, 10.3), (77.4, 11.2), (79.4, 11.2), (79.4, 0)], 28.6, f, 12), 'GunBrass', 'shellbase')
        add(turned([(34, 9.6), (34, 11.6), (48, 11.6), (48, 9.6)], 28.6, f, 12, True), 'GunPolymer', 'loop')
    for o in PARTS: o.data.transform(Matrix.Translation(V(0, 0, -8)))              # bore 42 mm above the palm
    # walnut stock with pistol grip and rubber recoil pad
    st = lambda f, t, b, w, r: (f, rrect(w, t - b, r, 4, 0, (t + b) / 2))
    stock = add(bar([st(53, 52, 9.5, 30.4, 8), st(42, 48.5, 4, 32.5, 12), st(28, 41, -5, 35, 15), st(14, 33, -14, 37, 17), st(0, 26.5, -23, 38.5, 18), st(-14, 22.5, -32, 39, 18), st(-27, 20.5, -39.5, 39, 18),
             st(-38, 21, -43.5, 38.5, 17), st(-46, 23, -44, 38.5, 16), st(-54, 26, -41.5, 39, 16), st(-64, 30, -38.5, 40, 17), st(-78, 33.5, -38.5, 41.5, 18), st(-100, 34.5, -43, 43, 18), st(-160, 32, -60, 44.5, 18), st(-246, 27, -84, 44, 16)], 1.4, 1), 'GunWood', 'stock')
    add(bar([st(-245, 27.5, -85, 45, 16), st(-249, 27.5, -85, 45, 16)], .6, 1), 'GunPolymer', 'spacer')
    pad = add(bar([st(-248.5, 27.2, -84.6, 44.4, 16), st(-258, 26.6, -84, 44, 16), st(-264, 24.6, -81, 41, 15)], 1.6, 2), 'GunPolymer', 'pad')
    cut(pad, *[box(3.2, 5, 66, x, -256, -28, 0) for x in (-23, 23)])
    ax = lambda t, o: (18 - .9 * t - .43 * o, 11.0 - .43 * t + .9 * o)             # diamond-cut checkering panel along the wrist
    lines, L = [(ax(-1.5, v), ax(47.5, v)) for v in (-10, 9)] + [(ax(u, -10.8), ax(u, 9.8)) for u in (-1, 47)], 46.0
    for i in range(10):
        u0 = -14 + 6.4 * i; t0, t1 = max(0, -u0 / 19), min(1, (L - u0) / 19)
        if (t1 - t0) * 19 > 3: lines += [(ax(u0 + 19 * t0, -10 + 19 * t0), ax(u0 + 19 * t1, -10 + 19 * t1)), (ax(u0 + 19 * t0, 9 - 19 * t0), ax(u0 + 19 * t1, 9 - 19 * t1))]
    for s in (1, -1): add(texture_on(stock, s, lines, None, 1.6, .45, 0, 3), 'GunWood', 'texture', False)
    add(wire([(0, -196 + 9 * math.sin(a), -76 + 8 * math.cos(a)) for a in [2 * math.pi * k / 12 for k in range(12)]], 1.7, 6, True), 'GunSteel', 'swivel')
    finish('wpn_shotgun', {'Muzzle': (0, 690, 42), 'Shell': (-18, 168, 42), 'LeftHand': (0, 392, -4)})

def wpn_grenade():
    R = lambda z: 28.6 * math.sqrt(max(.02, 1 - ((z + 15.5) / 33.5) ** 2)); rings = []
    def ring(z, r, dent):                                                          # 8 fragments around, V grooves between them
        rings.append([V((r - (dent if k % 3 == 0 else 0)) * math.cos(a), (r - (dent if k % 3 == 0 else 0)) * math.sin(a), z)
                      for k, a in ((k, math.radians(45 * (k // 3) + (0, 6.5, 38.5)[k % 3])) for k in range(24))])
    ring(-48.6, 9, 0); ring(-47.6, 12, 0)
    for i in range(5):
        z = -44.5 + 11.6 * i; ring(z, R(z) - 2.0, 0); ring(z + 1.5, R(z + 1.5), 2.2); ring(z + 10.1, R(z + 10.1), 2.2)
    ring(13.4, 14.6, 0); ring(16.6, 14.6, 0); ring(17.6, 13.6, 0)
    add(loft(rings), 'GunOlive', 'body')
    add(turned([(16, 0), (16, 12.4), (19, 12.4), (19.6, 11.0), (27, 11.0), (27, 0)], 0, 0, 16), 'GunMetal', 'neck')
    add(turned([(19.4, 0), (19.4, 12.4), (20.2, 13.2), (23.6, 13.2), (24.4, 12.4), (24.4, 0)], 0, 0, 6), 'GunMetal', 'nut')
    add(plate([(-12, 25.5, 2), (12, 25.5, 2), (13.5, 38, 2), (9, 46, 3), (-9, 46, 3), (-14, 39, 3)], -8.6, 8.6, 1.1, 2, 2), 'GunMetal', 'fuze')
    add(cyl(3.0, 20, 0, -10.2, 41, 'x', 10, .5), 'GunSteel', 'hinge'); add(cyl(4.0, 3, 0, 12.8, 31, 'f', 10, .5), 'GunBrass', 'primer')
    # safety lever bent over the fuze and down the side
    lever = rpoly([(-12, 43.5), (-6, 47.6, 5), (11, 48.4, 6), (20, 39, 8), (23, 24, 10), (26.4, 8, 10), (30.6, -10, 12), (30.2, -32)], 3, True)
    add(sweep(lever, [(-7, -.7), (-5.6, .9), (5.6, .9), (7, -.7), (5.6, -.1), (-5.6, -.1)]), 'GunSteel', 'lever')
    for x in (-8.1, 8.1): add(plate([(-13, 39, 1), (6, 39, 2), (6, 46.6, 1), (-12, 46.6, 2)], x - .9, x + .9, .3, 1, 1), 'GunSteel', 'ear')
    # cotter pin and pull ring
    add(cyl(1.2, 26, 2, 1.5, 42.4, 'x', 6, 0), 'GunSteel', 'pin')
    add(wire([(15.6 + .4 * math.sin(a), 1.5 + 12.5 * math.sin(a), 42.4 - 12.0 + 12.5 * math.cos(a)) for a in [2 * math.pi * k / 18 for k in range(18)]], 1.2, 5, True), 'GunSteel', 'ring')
    add(wire([(-10.6, 1.5, 42.4), (-12.4, 2.6, 41.4), (-13.0, 4.6, 39)], .8, 5), 'GunSteel', 'cotter')
    finish('wpn_grenade', {'LeftHand': (16, 1.5, 30)})                             # the pull ring

def prop_shell():
    add(lathe([(-15, 0), (-15, 4.75), (-13.7, 4.75), (-13.2, 4.1), (-12.2, 4.1), (-11.4, 4.75), (6.5, 4.45), (9.5, 3.35), (15, 3.25), (15, 2.8), (6, 2.7), (6, 0)], 12), 'GunBrass', 'case')
    add(lathe([(-15.25, 0), (-15.25, 2.0), (-14.6, 2.1), (-14.6, 0)], 8), 'GunSteel', 'primer')
    finish('prop_shell', {})

def wpn_launcher():
    zb = 104.0
    # open tube with a flared nozzle at the back; the loaded round shows in the bore
    ob = add(lathe([(428, 43.0), (428, 48.6), (424, 50), (394, 46), (-372, 46), (-424, 41), (-446, 42.5), (-480, 51), (-508, 59), (-518, 60), (-519, 57.8), (-480, 48.4), (-446, 38.5), (-424, 36), (-380, 41.5), (424, 41.5)], 30, 0, zb, loop=True), 'GunOlive', 'tube')
    for q in ob.data.polygons:                                                     # dark bore and scorched nozzle
        if q.normal.x * q.center.x + q.normal.z * (q.center.z - zb * .001) < -.01: q.material_index = MAT_ORDER.index('GunMetal')
    add(lathe([(230, 0), (230, 41.8), (266, 41.0), (306, 35.5), (345, 24), (366, 13.5), (372, 12.5), (372, 0)], 24, 0, zb), 'GunOlive', 'warhead')
    add(lathe([(370, 0), (370, 12), (392, 6), (397, 2.5), (397, 0)], 14, 0, zb), 'GunBrass', 'fuze')
    add(lathe([(-340, 0), (-340, 41.6), (-352, 41.6), (-356, 22), (-372, 24), (-372, 19), (-350, 12), (-350, 0)], 20, 0, zb), 'GunMetal', 'motor')
    band = lambda f, w, r: lathe([(f - w / 2, 45), (f - w / 2, r - 1.2), (f - w / 2 + 1.2, r), (f + w / 2 - 1.2, r), (f + w / 2, r - 1.2), (f + w / 2, 45)], 22, 0, zb, loop=True)
    for f, w, r in ((236, 20, 49.6), (128, 14, 48.6), (-84, 14, 48.6), (-336, 14, 48.6)): add(band(f, w, r), 'GunMetal', 'band')
    add(lathe([(322, 45), (322, 46.35), (328, 46.35), (328, 45)], 30, 0, zb, loop=True), 'GunRed', 'stripe')
    for f, r, w, t in ((411, 55.5, 30, 8), (-506, 62.5, 14, 5.8)):                              # rubber bumpers front and rear
        add(lathe([(f - w / 2, r - t), (f - w / 2, r - 2.5), (f - w / 2 + 2.5, r), (f + w / 2 - 2.5, r), (f + w / 2, r - 2.5), (f + w / 2, r - t)], 30, 0, zb, loop=True), 'GunPolymer', 'bumper')
    for a in (60, 180, 300):                                                       # front cover latches
        l = merge(box(14, 30, 5, 0, 408, zb + 55.5, 1, 1), box(8, 12, 4, 0, 420, zb + 58, 0)); add(spin(l, a, zb), 'GunSteel', 'latch')
    # firing housing, trigger, guard, grip
    add(plate([(-58, 60), (112, 60), (112, 50, 5), (98, 42, 5), (24, 41, 4), (-24, 41, 6), (-48, 47, 8), (-58, 54, 3)], -17, 17, 2.0, 2, 3), 'GunPolymer', 'housing')
    add(plate([(-46, 70), (100, 70), (100, 57), (-46, 57)], -24, 24, 1.2, 1), 'GunMetal', 'saddle')
    add(sweep(rpoly([(92, 46), (88, 20, 8), (80, 13, 8), (44, 10, 8), (28, 22, 5), (16, 34)], 3, True), rrect(12, 4.4, 1.4, 1)), 'GunPolymer', 'guardbow')
    add(plate([(48, 46), (60, 46), (59, 32, 6), (54, 26, 5), (54.4, 19, 3), (58, 15, 1), (56, 13.6, 1), (50, 18, 4), (47.4, 26, 6), (48.6, 36, 4)], -4.4, 4.4, 1.0, 1, 2), 'GunMetal', 'trigger')
    G = [(6, 48, 27, 46, 6, -4), (5.4, 36, 27.6, 46, 8, -8), (3.2, 18, 29, 47, 11, -13), (0, 0, 31, 47.5, 12, -15), (-4.2, -16, 31, 47.5, 12, -15), (-8.8, -34, 30.4, 47, 12, -15), (-12.6, -50, 31, 48, 11, -15), (-14.2, -58, 31.6, 49, 10, -15)]
    rifle_grip(G, 8, -48, 8)
    for i in range(7): z = -2 - 7 * i; add(box(11, 2.4, 2.4, 0, grip_at(G, z)[0] - .3, z, 0, tilt=-15), 'GunPolymer', 'strap')
    for s in (1, -1):
        for f, z, r in ((-40, 53, 3.0), (84, 51, 3.0), (36, 51, 2.4)): add(stud(s * 17, f, z, r, s, 1.0, 6), 'GunSteel', 'screw')
    add(cyl(6, 5, 18.5, 8, 51, 'x', 12, .8), 'GunMetal', 'safety'); add(plate([(6, 48, 2), (28, 49, 2), (28, 53, 2), (6, 54, 2)], 20, 23, .6, 1, 1), 'GunRed', 'safetylever')
    # forward grip on its clamp
    add(box(40, 34, 14, 0, 182, 59, 3, 1), 'GunMetal', 'clamp'); add(box(26, 30, 12, 0, 182, 50, 2, 1), 'GunPolymer', 'clampfoot')
    H = [(182, 48, 27, 31, 8, 0), (182.4, 38, 27, 31, 9, 0)]
    for i in range(4): z = 28 - 13 * i; H += [(183, z, 28.5, 32.5, 11, -3), (183, z - 1.2, 31, 35.4, 12, -3), (183, z - 8.4, 31, 35.4, 12, -3), (183, z - 9.6, 28.5, 32.5, 11, -3)]
    H += [(182, -28, 28.5, 33, 11, -3), (181.8, -30, 33, 38, 13, -3), (181.4, -37, 32, 37, 13, -3)]
    add(stack(H, 2, 2, 1), 'GunPolymer', 'foregrip')
    # shoulder rest with pad
    add(plate([(-136, 70), (-316, 70), (-320, 48, 8), (-306, 36, 10), (-226, 47, 60), (-150, 36, 10), (-134, 48, 8)], -27, 27, 3.0, 2, 3), 'GunPolymer', 'shoulder')
    add(plate([(-146, 56), (-310, 56), (-314, 37, 6), (-300, 27, 8), (-226, 38, 60), (-156, 27, 8), (-142, 38, 6)], -31, 31, 5.0, 2, 3), 'GunPolymer', 'pad')
    launcher_sight(zb)
    finish('wpn_launcher', {'Muzzle': (0, 428, zb), 'LeftHand': (0, 184, 6)})

def launcher_sight(zb):
    """Optical sight on the weapon's left, firing cable, sling loops and data plates."""
    x, z = 76.0, 142.0
    rr = lambda w, h, r: rrect(w, h, r, 2, x, z)
    add(box(30, 46, 18, 52, 62, 126, 2.5, 1), 'GunMetal', 'bracket'); add(box(12, 60, 34, 47, 62, 110, 2, 1), 'GunMetal', 'bracketfoot')
    add(bar([(8, rr(34, 38, 8)), (16, rr(40, 44, 7)), (102, rr(40, 44, 7)), (112, rr(46, 48, 6))], 1.2, 1, 2), 'GunOlive', 'sightbody')
    add(tube([(x - 24, z - 25, 5), (x + 24, z - 25, 5), (x + 24, z + 25, 5), (x - 24, z + 25, 5)], 108, 142, 3.0, .8, 2), 'GunPolymer', 'sighthood')
    add(box(43, 1.6, 45, x, 126, z, 0), 'GunGlass', 'lens')
    add(lathe([(12, 13), (12, 15.4), (-6, 15.4), (-8, 18), (-24, 20.5), (-25, 19.6), (-24, 17.6), (-8, 14.6), (-4, 13)], 16, x, z, loop=True), 'GunPolymer', 'eyecup')
    add(cyl(14.6, 1.6, x, -4, z, 'f', 16, 0), 'GunGlass', 'lens')
    for f in (44, 82): add(turned([(z + 20, 0), (z + 20, 9.6), (z + 28, 9.6), (z + 29.4, 8.2), (z + 29.4, 0)], x, f, 12), 'GunMetal', 'knob')
    add(cyl(10, 9, x + 23.5, 62, z - 4, 'x', 14, 1.2), 'GunMetal', 'knob'); add(cyl(8.5, 60, x - 10, 62, z - 27, 'f', 14, 1.5), 'GunOlive', 'battery')
    add(cyl(9.2, 10, x - 10, 94, z - 27, 'f', 14, 1), 'GunPolymer', 'batcap'); add(box(6, 18, 2, x + 12, 22, z + 21.6, 0), 'GunRed', 'sightmark')
    for f in (40, 84): add(stud(52.6, f, 103, 3.2, 1, 1.0, 6), 'GunSteel', 'screw')
    # back-up iron sights
    for f, k in ((300, 1), (-40, 0)):
        add(spin(box(6, 22, 5, 0, f, zb + 47.5, 1, 1), -48, zb), 'GunMetal', 'ironbase')
        leaf = plate([(f - 3, zb + 48), (f + 3, zb + 48), (f + 2, zb + 76, 1), (f - 2, zb + 76, 1)], -7, 7, .5, 1, 1); ob = add(spin(leaf, -48, zb), 'GunMetal', 'ironsight')
        cut(ob, spin(box(6.5, 30, 12, 0, f, zb + 69, 0), -48, zb))
        if k: add(spin(box(1.8, 2, 14, 0, f, zb + 68, 0), -48, zb), 'GunMetal', 'ironpost')
    # firing cable and clips
    on = lambda a, r=49.4: (r * math.cos(math.radians(a)), zb + r * math.sin(math.radians(a)))
    cab = [(13, -50, 52), (20, -66, 55), (29, -84, 61)] + [(on(-36)[0], f, on(-36)[1]) for f in (-112, -150, -300, -330)]
    add(wire(cab, 3.6, 7), 'GunPolymer', 'cable')
    for f in (-128, -220, -316): add(spin(box(9, 10, 10, 48.6, f, zb, 1.5, 1), -36, zb), 'GunMetal', 'clip')
    # sling loops and plates
    for f in (236, -336):
        add(wire([(on(-60, 54)[0] + 7 * math.cos(a), f + 15 * math.sin(a), on(-60, 54)[1] - 8 * math.cos(a)) for a in [2 * math.pi * k / 12 for k in range(12)]], 1.9, 4, True), 'GunSteel', 'slingloop')
    add(box(1.4, 66, 15, 46, 182, zb + 2, 0), 'GunSteel', 'plate'); add(box(1.4, 50, 15, 46, -220, zb + 2, 0), 'GunSteel', 'plate')
    add(box(1.4, 66, 15, -46, 30, zb + 4, 0), 'GunSteel', 'plate')

def prop_rocket():
    add(lathe([(-92, 0), (-92, 20), (-80, 23), (-58, 37.6), (-52, 39.4), (44, 39.4), (80, 37), (112, 31), (142, 22.6), (164, 14), (170, 12.4), (170, 0)], 22), 'GunOlive', 'warhead')
    add(lathe([(162, 0), (162, 14.6), (164, 15.6), (174, 14.2), (180, 11.4), (204, 5.8), (222, 4.4), (225, 2.6), (225, 0)], 14), 'GunBrass', 'fuze')
    add(lathe([(24, 38.4), (24, 39.9), (32, 39.9), (32, 38.4)], 22, loop=True), 'GunRed', 'stripe')
    add(lathe([(-41, 38.4), (-40, 40.8), (-34, 40.8), (-33, 38.4)], 22, loop=True), 'GunMetal', 'band')
    add(lathe([(-86, 0), (-86, 18.4), (-182, 18.4), (-184, 20.4), (-206, 20.4), (-208, 18.4), (-214, 18.4), (-225, 22.5), (-225, 20.6), (-206, 11), (-206, 0)], 16), 'GunMetal', 'motor')
    add(lathe([(-100, 17.4), (-100, 19.6), (-112, 19.6), (-112, 17.4)], 16, loop=True), 'GunSteel', 'collar')
    for k in range(6):                                                             # folding fins on hinge lugs
        add(spin(plate([(-120, 14), (-120, 19), (-158, 58, 4), (-204, 58, 3), (-200, 19), (-200, 14)], -1.1, 1.1, .5, 1, 1), 60 * k, 0), 'GunSteel', 'fin')
        add(spin(merge(box(6, 16, 7, 0, -128, 20, 0), box(6, 16, 7, 0, -194, 20.4, 0)), 60 * k, 0), 'GunMetal', 'lug')
    finish('prop_rocket', {})

BUILD = {'wpn_pistol': wpn_pistol, 'wpn_rifle': wpn_rifle, 'wpn_smg': wpn_smg, 'wpn_shotgun': wpn_shotgun, 'wpn_grenade': wpn_grenade, 'prop_shell': prop_shell, 'wpn_launcher': wpn_launcher, 'prop_rocket': prop_rocket}

# ------------------------------------------------------------------ main
fails = 0
for kind, fn in BUILD.items():
    if ONLY and kind not in ONLY: continue
    try: reset(); fn(); log('OK', kind)
    except Exception as e: traceback.print_exc(); log('FAIL', kind, e); fails += 1
log('DONE fails=%d' % fails)
