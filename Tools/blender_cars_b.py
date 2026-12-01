# Vegas Nights - mid-engined supercar + crew-cab pickup for Blender 5.x (headless)
#   Blender -b --factory-startup --python blender_cars_b.py -- <fbx_out_dir> <preview_dir> [sport,pickup]
# 1 unit = 1 m, front = -Y, up = +Z, +X = vehicle's left, z = 0 on the ground. Principled materials by name, no textures.
# The lower body is one B-spline "wrap": character-line rows that run round the car (nose, flank, tail) plus a top patch.
# Panels are cut out of that skin with manifold booleans, get rolled edges and real depth, and take their normals from the
# uncut skin, so reflections run unbroken over every cut.  Env: VIEWS=front,rear  SAMPLES=32  NOEXPORT=1
import bpy, bmesh, math, os, sys, time
import numpy as np
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 and argv[2] else None
VIEWS = set(os.environ['VIEWS'].split(',')) if os.environ.get('VIEWS') else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time(); BUILD = {}; PI = math.pi; V = Vector
def log(*a): print('[CARB %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x):
    t = clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def lin(a, b, n): return [lerp(a, b, i / (n - 1)) for i in range(n)]

# ------------------------------------------------------------------ materials
MATS, MAT_ORDER = {}, []
BASE = {  # name: (linear colour, metallic, roughness, emission, extra)
    'Paint': ((.50, .045, .008), .55, .30, 0, 'coat'), 'Paint2': ((.02, .02, .022), .4, .3, 0, 'coat'),
    'Glass': ((.015, .02, .022), 0, .02, 0, 'glass'), 'Lens': ((.9, .9, .92), 0, .02, 0, 'clear'),
    'Chrome': ((.9, .9, .92), 1, .06, 0, ''), 'Reflector': ((.85, .86, .88), 1, .12, 0, ''), 'Trim': ((.013, .013, .014), 0, .42, 0, ''),
    'Rubber': ((.014, .014, .014), 0, .85, 0, ''), 'Rim': ((.36, .36, .37), 1, .24, 0, ''), 'Disc': ((.30, .30, .31), 1, .42, 0, ''),
    'Headlight': ((.95, .97, 1), 0, .05, 1.5, ''), 'DRL': ((1, 1, 1), 0, .1, 6, ''), 'Taillight': ((.9, .006, .01), 0, .1, 1.6, ''),
    'Signal': ((1, .38, .02), 0, .12, .4, ''), 'Interior': ((.030, .030, .032), 0, .65, 0, ''), 'Leather': ((.30, .145, .07), 0, .48, 0, ''),
    'Fabric': ((.06, .06, .065), 0, .9, 0, ''), 'Screen': ((.06, .20, .42), 0, .1, .7, ''), 'Carbon': ((.016, .017, .019), .35, .24, 0, 'coat'),
    'Plate': ((.85, .85, .82), 0, .45, 0, ''), 'Caliper': ((.75, .30, .0), .2, .35, 0, ''), 'Mesh': ((.02, .02, .021), .5, .45, 0, ''),
    'Metal': ((.42, .42, .43), 1, .30, 0, ''), 'DarkMetal': ((.06, .06, .064), .85, .42, 0, '')}
def reset(over=None):
    bpy.ops.wm.read_factory_settings(use_empty=True); MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit, extra) in {**BASE, **(over or {})}.items():
        m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); m.metallic = metal; m.roughness = rough; m.use_nodes = True
        b = m.node_tree.nodes.get('Principled BSDF').inputs
        b['Base Color'].default_value = (*col, 1); b['Metallic'].default_value = metal; b['Roughness'].default_value = rough
        if emit: b['Emission Color'].default_value = (*col, 1); b['Emission Strength'].default_value = emit
        if extra == 'coat': b['Coat Weight'].default_value = 1; b['Coat Roughness'].default_value = .03
        if extra == 'glass': b['Alpha'].default_value = .38
        if extra == 'clear': b['Alpha'].default_value = .07
        MATS[name] = m; MAT_ORDER.append(name)
def MI(name): return MAT_ORDER.index(name)

# ------------------------------------------------------------------ bmesh primitives
def Rm(x=0, y=0, z=0): return Euler((x, y, z), 'XYZ').to_matrix().to_4x4()
def T(*p): return Matrix.Translation(V(p[0] if len(p) == 1 else p))
MIRX = Matrix.Diagonal((-1, 1, 1, 1))
def align(d, up='Y'): return V(d).normalized().to_track_quat('Z', up).to_matrix().to_4x4()
def bm_bevel(bm, w, seg=2, ang=20):
    bm.normal_update()
    es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(ang)]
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
    bm = bmesh.new(); a = [bm.verts.new((p[0], p[1], d0)) for p in poly]; b = [bm.verts.new((p[0], p[1], d1)) for p in poly]; n = len(poly)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm_bevel(bm, bevel, seg)
def bm_rings(rings, cap0=True, cap1=True, mats=None, closed=True):
    """Skin a list of equal-length rings of points; mats(i, k) -> material name."""
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    for i in range(len(vs) - 1):
        for k in range(n if closed else n - 1):
            f = bm.faces.new([vs[i][k], vs[i][(k + 1) % n], vs[i + 1][(k + 1) % n], vs[i + 1][k]])
            if mats: f.material_index = MI(mats(i, k))
    for on, r, i in ((cap0, vs[0], -1), (cap1, vs[-1], -2)):
        if on and closed:
            f = bm.faces.new(r)
            if mats: f.material_index = MI(mats(i, 0))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm
def circle(r, n, z=0, ry=None, a0=0): return [V((r * math.cos(a0 + 2 * PI * i / n), (ry or r) * math.sin(a0 + 2 * PI * i / n), z)) for i in range(n)]
def bm_sweep(pts, sec, caps=True, up=None, scale=None, closed=False):
    """Sweep a 2D section (a along side, b along up) along a polyline."""
    pts = [V(p) for p in pts]; n = len(pts); rings = []; u0 = V(up) if up else None
    for i in range(n):
        if closed: d = (pts[(i + 1) % n] - pts[i - 1]).normalized()
        else: d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
        if u0 is None: u0 = d.orthogonal().normalized()
        uu = (u0 - d * u0.dot(d)).normalized(); s = d.cross(uu)
        if up is None: u0 = uu
        k = scale[i] if scale else 1
        rings.append([pts[i] + s * a * k + uu * b * k for a, b in sec])
    if closed: rings.append(rings[0])
    return bm_rings(rings, caps and not closed, caps and not closed)
def bm_tube(pts, r, seg=8, caps=True):
    if isinstance(r, (list, tuple)): return bm_sweep(pts, [(math.cos(2 * PI * k / seg), math.sin(2 * PI * k / seg)) for k in range(seg)], caps, None, list(r))
    return bm_sweep(pts, [(r * math.cos(2 * PI * k / seg), r * math.sin(2 * PI * k / seg)) for k in range(seg)], caps)
def bm_lathe(prof, seg=24, closed=False, flip=False):
    """Revolve (z, r) points about Z.  Outside is on the left of the profile direction (z right, r up); r=0 collapses to the pole."""
    bm = bmesh.new(); n = len(prof); rings = []
    for z, r in prof:
        rings.append([bm.verts.new((0, 0, z))] if r < 1e-7 else [bm.verts.new((r * math.cos(2 * PI * k / seg), r * math.sin(2 * PI * k / seg), z)) for k in range(seg)])
    for i in range(n if closed else n - 1):
        A, B = rings[i], rings[(i + 1) % n]
        for k in range(seg):
            k2 = (k + 1) % seg; q = [A[k % len(A)], A[k2 % len(A)], B[k2 % len(B)], B[k % len(B)]]; u = []
            for v in q:
                if v not in u: u.append(v)
            if len(u) < 3: continue
            f = bm.faces.new(u if not flip else u[::-1])
    return bm
def bm_torus(Rr, r, seg=32, sides=8, arc=2 * PI, a0=0.0):
    full = arc >= 2 * PI - 1e-6; n = seg if full else seg + 1
    rings = [[V((math.cos(a) * (Rr + r * math.cos(b)), math.sin(a) * (Rr + r * math.cos(b)), r * math.sin(b))) for b in [2 * PI * j / sides for j in range(sides)]] for a in [a0 + arc * i / seg for i in range(n)]]
    if full: rings.append(rings[0])
    return bm_rings(rings, not full, not full)
AXES = {'X': Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Y': Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Z': Matrix.Identity(4)}
def prism_bm(poly, d0, d1, axis):
    """axis X: poly = (y, z); Y: (x, z); Z: (x, y)."""
    if axis == 'Y': d0, d1 = -d1, -d0
    b = bm_prism(poly, d0, d1); b.transform(AXES[axis]); return b
def mirror_bm(bm):
    b = bm.copy(); b.transform(MIRX); bmesh.ops.reverse_faces(b, faces=b.faces); return b

class Kit:
    """Collects many small parts (world coordinates) into one mesh.  sym=True adds the x-mirrored copy.  nf = normal field for exact shading."""
    def __init__(k): k.bm = bmesh.new(); k.bm.loops.layers.uv.new('UVMap'); k.bm.loops.layers.float_vector.new('cn'); k.bm.edges.layers.int.new('hard')
    @property
    def tris(k): return sum(len(f.verts) - 2 for f in k.bm.faces)
    def add(k, bm, mat=None, M=None, sym=False, hard=None, nf=None):
        if hard:
            bm.normal_update(); hl = bm.edges.layers.int.get('hard') or bm.edges.layers.int.new('hard')
            for e in bm.edges: e[hl] = 1 if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(hard) else 0
        if mat:
            i = MI(mat)
            for f in bm.faces: f.material_index = i
        if M is not None:
            bm.transform(M)
            if M.determinant() < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        if nf:
            cn = bm.loops.layers.float_vector.get('cn') or bm.loops.layers.float_vector.new('cn')
            for f in bm.faces:
                for l in f.loops: l[cn] = nf(l.vert.co)
        for n in range(2 if sym else 1):
            if n:
                bm.transform(MIRX); bmesh.ops.reverse_faces(bm, faces=bm.faces); cn = bm.loops.layers.float_vector.get('cn')
                if cn:
                    for f in bm.faces:
                        for l in f.loops: c = l[cn]; l[cn] = (-c.x, c.y, c.z)
            me = bpy.data.meshes.new('t'); bm.to_mesh(me); k.bm.from_mesh(me); bpy.data.meshes.remove(me)
        bm.free()
    def box(k, mat, size, pos, bevel=0, rot=None, sym=False, seg=1): k.add(bm_box(*size, bevel, seg), mat, T(pos) @ (Rm(*rot) if rot else Matrix.Identity(4)), sym)
    def cyl(k, mat, p0, p1, r0, r1=None, seg=12, sym=False, bevel=0, caps=True):
        d = V(p1) - V(p0); k.add(bm_cyl(r0, r0 if r1 is None else r1, d.length, seg, caps, bevel), mat, T(p0) @ align(d), sym)
    def tube(k, mat, pts, r, seg=8, sym=False, caps=True): k.add(bm_tube(pts, r, seg, caps), mat, None, sym)
    def sweep(k, mat, pts, sec, up=None, sym=False, caps=True, closed=False, hard=None, scale=None): k.add(bm_sweep(pts, sec, caps, up, scale, closed), mat, None, sym, hard)
    def hull(k, mat, pts, bevel=0, sym=False, seg=1): k.add(bm_hull(pts, bevel, seg), mat, None, sym)
    def prism(k, mat, poly, d0, d1, axis='X', bevel=0, sym=False, seg=1, M=None):
        if axis == 'Y': d0, d1 = -d1, -d0
        k.add(bm_prism(poly, d0, d1, bevel, seg), mat, (M or Matrix.Identity(4)) @ AXES[axis], sym)
    def lathe(k, mat, prof, M=None, seg=24, closed=False, sym=False, flip=False): k.add(bm_lathe(prof, seg, closed, flip), mat, M, sym)
    def torus(k, mat, Rr, r, M=None, seg=32, sides=8, arc=2 * PI, a0=0, sym=False): k.add(bm_torus(Rr, r, seg, sides, arc, a0), mat, M, sym)
    def sphere(k, mat, r, pos, scale=(1, 1, 1), u=16, v=10, sym=False):
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r); k.add(bm, mat, T(pos) @ Matrix.Diagonal((*scale, 1)), sym)
    def bolts(k, mat, pts, n, r=.012, h=.008, seg=6, sym=False):
        for p in pts:
            bm = bm_cyl(r, r * .85, h, seg); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -.9], context='FACES'); k.add(bm, mat, T(p) @ align(n), sym)
    def quad(k, mat, pts, sym=False, uv=False):
        bm = bmesh.new(); f = bm.faces.new([bm.verts.new(p) for p in pts])
        if uv:
            l = bm.loops.layers.uv.new('UVMap')
            for lp, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): lp[l].uv = c
        k.add(bm, mat, None, sym)
    def grid(k, mat, rows, sym=False, flip=False, hard=None):
        """Open sheet through rows of points."""
        bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rows]
        for i in range(len(vs) - 1):
            for j in range(len(vs[0]) - 1):
                q = [vs[i][j], vs[i][j + 1], vs[i + 1][j + 1], vs[i + 1][j]]; bm.faces.new(q[::-1] if flip else q)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); k.add(bm, mat, None, sym, hard)

# ------------------------------------------------------------------ objects, booleans, normals
def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me; me.name = ob.name
    if old.users == 0: bpy.data.meshes.remove(old)
def bool_bm(a, b, op='DIFFERENCE', solver='MANIFOLD', keep=True):
    """bmesh a (op) bmesh b -> new bmesh; material indices survive.  Falls back to the exact solver."""
    v0 = a.calc_volume(); A = new_obj('ba', a.copy()); B = new_obj('bb', b.copy() if keep else b); out = None
    for sv in (solver, 'EXACT'):
        m = A.modifiers.new('b', 'BOOLEAN'); m.object = B; m.operation = op; m.solver = sv
        try: m.material_mode = 'INDEX'
        except Exception: pass
        dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(A.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg); A.modifiers.clear()
        out = bmesh.new(); out.from_mesh(me); bpy.data.meshes.remove(me)
        if len(out.faces) and (sv == 'EXACT' or op == 'INTERSECT' or abs(out.calc_volume() - v0) > 1e-9): break
        if sv == 'EXACT': log('  boolean had no effect', op)
        else: log('  manifold boolean no effect, trying exact', op); out.free()
    for o in (A, B): md = o.data; bpy.data.objects.remove(o); bpy.data.meshes.remove(md)
    return out
def drop(bm, mats):
    ids = {MI(n) for n in mats}; bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in ids], context='FACES'); return bm
def keep_only(bm, mats):
    ids = {MI(n) for n in mats}; bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index not in ids], context='FACES'); return bm
def paint_all(bm, mat):
    for f in bm.faces: f.material_index = MI(mat)
    return bm
CUT = 'Chrome'                                       # throw-away material that marks cutter walls

class Field:
    """Normals of a dense smooth surface, looked up by closest point."""
    def __init__(s, verts, quads, normals):
        tri = []
        for q in quads:
            tri.append((q[0], q[1], q[2]))
            if len(q) == 4: tri.append((q[0], q[2], q[3]))
        s.v = [V(p) for p in verts]; s.n = [V(p) for p in normals]; s.t = tri; s.bvh = BVHTree.FromPolygons(s.v, tri)
    def __call__(s, p):
        loc, n, i, d = s.bvh.find_nearest(V(p))
        if loc is None: return V((0, 0, 1))
        a, b, c = s.t[i]; A, B, C = s.v[a], s.v[b], s.v[c]; ar = (B - A).cross(C - A); k = ar.length_squared
        if k < 1e-16: return s.n[a].copy()
        u = (B - loc).cross(C - loc).dot(ar) / k; v = (C - loc).cross(A - loc).dot(ar) / k; w = 1 - u - v
        r = s.n[a] * u + s.n[b] * v + s.n[c] * w; return r.normalized() if r.length > 1e-6 else n
    def ray(s, o, d):
        d = V(d).normalized(); p, n, i, t = s.bvh.ray_cast(V(o), d, 80)
        return (None, None) if p is None else (p, s(p))

def field_of_grid(G):
    """G = array (rows, cols, 3) -> Field with finite-difference normals (outward given by orientation sign fix)."""
    nu, nv = G.shape[:2]; du = np.gradient(G, axis=0); dv = np.gradient(G, axis=1); n = np.cross(du, dv); l = np.linalg.norm(n, axis=2, keepdims=True); n = n / np.maximum(l, 1e-12)
    return n
def clean(bm, dist=2e-5):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=dist); bmesh.ops.dissolve_degenerate(bm, dist=dist, edges=bm.edges)
    loose = [v for v in bm.verts if not v.link_faces]
    if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
    return bm

def edge_loops(bm):
    """Boundary loops as ordered (vert list, closed)."""
    be = [e for e in bm.edges if len(e.link_faces) == 1]; todo = set(be); loops = []
    while todo:
        e = todo.pop(); l = e.link_loops[0]; a, b = l.vert, l.link_loop_next.vert; chain = [a, b]
        while True:
            nxt = None
            for e2 in chain[-1].link_edges:
                if e2 in todo:
                    l2 = e2.link_loops[0]
                    if l2.vert == chain[-1]: nxt = e2; break
            if nxt is None: break
            todo.discard(nxt); chain.append(nxt.link_loops[0].link_loop_next.vert)
        closed = chain[0] == chain[-1]
        loops.append((chain[:-1] if closed else chain, closed))
    return loops
def rim(bm, nf, rule, steps):
    """Rolled edge + returned wall round every open boundary of a skin.  rule(p, n, o) -> key into steps or None (p = edge middle, n = surface normal,
    o = in-surface direction away from the panel).  steps[key] = [(out, down, mat, smooth[, dir])]: each ring is offset from the edge by out (along o) and
    down (against the normal, or along dir).  Writes exact normals into layer cn."""
    cn = bm.loops.layers.float_vector.get('cn') or bm.loops.layers.float_vector.new('cn')
    for chain, closed in edge_loops(bm):
        n = len(chain)
        if n < 2: continue
        P = [v.co.copy() for v in chain]; N = [nf(p) for p in P]; O = []
        for i in range(n):
            a = P[(i - 1) % n] if closed or i > 0 else P[i]; b = P[(i + 1) % n] if closed or i < n - 1 else P[i]
            e1, e2 = P[i] - a, b - P[i]; t = (e1.normalized() if e1.length > 1e-9 else V((0, 0, 0))) + (e2.normalized() if e2.length > 1e-9 else V((0, 0, 0)))
            o = t.cross(N[i]); O.append(o.normalized() if o.length > 1e-6 else V((0, 0, 0)))
        cache = {}
        def ringv(i, key, s):
            if s < 0: return chain[i]
            if (i, key, s) not in cache:
                st = steps[key][s]; dd = -N[i] if len(st) < 5 else V(st[4]); cache[(i, key, s)] = bm.verts.new(P[i] + O[i] * st[0] + dd * st[1])
            return cache[(i, key, s)]
        for i in range(n if closed else n - 1):
            j = (i + 1) % n; key = rule((P[i] + P[j]) / 2, (N[i] + N[j]) / 2, (O[i] + O[j]) / 2)
            if not key or (P[i] - P[j]).length < 1e-6: continue
            pi, pj = N[i], N[j]
            for s, st in enumerate(steps[key]):
                q = (ringv(j, key, s - 1), ringv(i, key, s - 1), ringv(i, key, s), ringv(j, key, s))
                try: f = bm.faces.new(q)
                except ValueError: continue
                f.material_index = MI(st[2]); f.smooth = True
                if st[3]:
                    for l, c in zip(f.loops, (pj, pi, O[i], O[j])): l[cn] = c
                else:
                    for l in f.loops: l[cn] = (0, 0, 0)
                pi, pj = O[i], O[j]
    loose = [v for v in bm.verts if not v.link_faces]
    if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
    return bm
def set_cn(bm, nf, mats=None):
    cn = bm.loops.layers.float_vector.get('cn') or bm.loops.layers.float_vector.new('cn'); ids = {MI(m) for m in mats} if mats else None
    for f in bm.faces:
        if ids is None or f.material_index in ids:
            for l in f.loops: l[cn] = nf(l.vert.co)
    return bm

def prune(ob):
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]; mp = {o: n for n, o in enumerate(used)}
    idx = [mp[p.material_index] for p in me.polygons]; me.materials.clear()
    for m in keep: me.materials.append(m)
    for p, i in zip(me.polygons, idx): p.material_index = i
def finish(k, name, pivot=(0, 0, 0), sharp=32, parent=None):
    """Kit -> object with its origin at pivot (world): sharp by angle, area-weighted normals, exact skin normals where the kit carries them."""
    bm = k.bm if isinstance(k, Kit) else k; bm.transform(T(-V(pivot))); bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    for f in bm.faces: f.smooth = True
    ob = new_obj(name, bm); me = ob.data; me.set_sharp_from_angle(angle=math.radians(sharp)); h = me.attributes.get('hard')
    if h:
        for i in [i for i, d in enumerate(h.data) if d.value]: me.edges[i].use_edge_sharp = True
        me.attributes.remove(me.attributes['hard'])
    m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob); me = ob.data
    c = me.attributes.get('cn')
    if c:
        n = len(me.loops); cv = np.empty(n * 3, dtype=np.float32); c.data.foreach_get('vector', cv); cv = cv.reshape(n, 3); nv = np.empty(n * 3, dtype=np.float32); me.corner_normals.foreach_get('vector', nv); nv = nv.reshape(n, 3).copy()
        ok = (cv ** 2).sum(1) > .25; nv[ok] = cv[ok]; nv /= np.maximum(np.linalg.norm(nv, axis=1, keepdims=True), 1e-9)
        me.attributes.remove(me.attributes['cn']); me.normals_split_custom_set(nv.tolist())
    prune(ob); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = V(pivot) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return ob
def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e); e.empty_display_size = .2; e.location = V(loc)
    if parent: e.parent = parent; e.location = V(loc) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return e
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

# ------------------------------------------------------------------ export + preview
def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')
def stage():
    """Neutral outdoor light, and back faces made invisible exactly as the game's one-sided materials do."""
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = int(os.environ.get('SAMPLES', '36')); sc.cycles.use_denoising = True
    sc.cycles.transparent_max_bounces = 32
    try:
        p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'METAL'; p.get_devices()
        for d in p.devices: d.use = True
        sc.cycles.device = 'CPU' if os.environ.get('CPU') else 'GPU'
    except Exception: pass
    for m in MATS.values():
        nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); o = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL')
        g = nt.nodes.new('ShaderNodeNewGeometry'); t = nt.nodes.new('ShaderNodeBsdfTransparent'); x = nt.nodes.new('ShaderNodeMixShader')
        nt.links.new(g.outputs['Backfacing'], x.inputs[0]); nt.links.new(b.outputs[0], x.inputs[1]); nt.links.new(t.outputs[0], x.inputs[2]); nt.links.new(x.outputs[0], o.inputs[0])
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground'); tc = nt.nodes.new('ShaderNodeTexCoord'); sp = nt.nodes.new('ShaderNodeSeparateXYZ'); cr = nt.nodes.new('ShaderNodeValToRGB')
    mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -1; mr.inputs[2].default_value = 1
    nt.links.new(tc.outputs['Generated'], sp.inputs[0]); nt.links.new(sp.outputs[2], mr.inputs[0]); nt.links.new(mr.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], bg.inputs[0]); nt.links.new(bg.outputs[0], out.inputs[0])
    e = cr.color_ramp.elements; e[0].position = 0; e[0].color = (.20, .19, .18, 1); e[1].position = 1; e[1].color = (.20, .36, .68, 1)
    for pos, col in ((.492, (.20, .19, .18, 1)), (.5, (.12, .12, .13, 1)), (.515, (.12, .13, .15, 1)), (.53, (.80, .84, .90, 1)), (.62, (.50, .64, .88, 1))):
        n = e.new(pos); n.color = col
    bg.inputs[1].default_value = 1.0
    gb = bmesh.new(); bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=2500); me = bpy.data.meshes.new('Ground'); gb.to_mesh(me); gb.free()
    gm = bpy.data.materials.new('groundmat'); gm.use_nodes = True; gi = gm.node_tree.nodes.get('Principled BSDF').inputs; gi['Base Color'].default_value = (.21, .20, .19, 1); gi['Roughness'].default_value = .85
    me.materials.append(gm); g = bpy.data.objects.new('Ground', me); sc.collection.objects.link(g); g.location.z = -.002
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 4.0; sun.data.angle = math.radians(.8); sun.data.color = (1, .95, .87)
    sun.rotation_euler = V((.55, .62, -.75)).to_track_quat('-Z', 'Y').to_euler()
    for vt in ('Khronos PBR Neutral', 'AgX', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
def shot(name, suffix, objs, azim=-.8, elev=.24, target=None, dist=None, lens=50, size=(1100, 700), sun=None, force=False):
    """azim 0 looks at the nose, positive = from the vehicle's left (+X)."""
    if VIEWS and suffix not in VIEWS and not force: return
    bpy.data.objects['Ground'].hide_render = suffix.startswith('under')
    s = bpy.data.objects['Sun']; s.rotation_euler = V(sun or (.55, .62, -.75)).to_track_quat('-Z', 'Y').to_euler()
    sc = bpy.context.scene; cs = [o.matrix_world @ V(c) for o in objs if o.type == 'MESH' for c in o.bound_box]
    lo = V([min(c[i] for c in cs) for i in range(3)]); hi = V([max(c[i] for c in cs) for i in range(3)]); ctr = V(target) if target else (lo + hi) / 2
    cd = bpy.data.cameras.new('cam'); cd.lens = lens; cd.clip_end = 6000; cd.clip_start = .02; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam)
    d = V((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev))); q = (-d).to_track_quat('-Z', 'Y'); r, u = q @ V((1, 0, 0)), q @ V((0, 1, 0))
    th = 18 / lens; tv = th * size[1] / size[0]
    if dist is None: dist = max(max(abs((c - ctr).dot(r)) / th, abs((c - ctr).dot(u)) / tv) + (c - ctr).dot(d) for c in cs) * 1.04
    cam.location = ctr + d * dist; cam.rotation_euler = q.to_euler(); sc.camera = cam
    q_ = float(os.environ.get('RSCALE', '1')); sc.render.resolution_x, sc.render.resolution_y = int(size[0] * q_), int(size[1] * q_); sc.render.filepath = os.path.join(PREV, f'{name}_{suffix}.png')
    try: bpy.ops.render.render(write_still=True)
    except RuntimeError as ex: log('GPU render failed, using the CPU:', str(ex)[:80]); sc.cycles.device = 'CPU'; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam); log('rendered', name, suffix)
def report(name, objs):
    for o in objs:
        if o.type == 'MESH':
            p = [o.matrix_world @ v.co for v in o.data.vertices]; lo = [round(min(c[i] for c in p), 3) for i in range(3)]; hi = [round(max(c[i] for c in p), 3) for i in range(3)]
            log(name, o.name, 'tris', tris(o), 'pivot', [round(x, 3) for x in o.matrix_world.translation], 'min', lo, 'max', hi, [m.name for m in o.data.materials])
        else: log(name, o.name, 'EMPTY', [round(x, 3) for x in o.matrix_world.translation])
    ms = [o for o in objs if o.type == 'MESH' and not o.name.endswith('_L1')]; log(name, 'TOTAL tris', sum(tris(o) for o in ms), 'without wheels', sum(tris(o) for o in ms if not o.name.startswith('Wheel')))

# ------------------------------------------------------------------ curves and surfacing
class Cv:
    """Monotone cubic through (t, value) points, optionally Gaussian-smoothed (sm in t units; even = flat at both ends)."""
    def __init__(s, tab, sm=0.0, n=900, even=False):
        if isinstance(tab, (int, float)): tab = [(0, tab), (1, tab)]
        tab = sorted(tab); x = np.array([p[0] for p in tab], float); y = np.array([p[1] for p in tab], float); h = np.diff(x); d = np.diff(y) / h; m = np.zeros(len(x))
        if len(x) > 2:
            w1 = 2 * h[1:] + h[:-1]; w2 = h[1:] + 2 * h[:-1]; mid = d[:-1] * d[1:] > 0
            with np.errstate(all='ignore'): m[1:-1] = np.where(mid, (w1 + w2) / (w1 / d[:-1] + w2 / d[1:]), 0)
        m[0] = 0 if even else d[0]; m[-1] = 0 if even else d[-1]
        s.x = np.linspace(x[0], x[-1], n); i = np.clip(np.searchsorted(x, s.x, 'right') - 1, 0, len(x) - 2); t = (s.x - x[i]) / h[i]
        s.y = (2 * t**3 - 3 * t**2 + 1) * y[i] + (t**3 - 2 * t**2 + t) * h[i] * m[i] + (3 * t**2 - 2 * t**3) * y[i + 1] + (t**3 - t**2) * h[i] * m[i + 1]
        if sm > 0:
            dx = s.x[1] - s.x[0]; r = int(min(n - 2, max(1, 3.2 * sm / dx))); k = np.exp(-.5 * (np.arange(-r, r + 1) * dx / sm) ** 2); k /= k.sum()
            a, b = s.y[r:0:-1], s.y[-2:-r - 2:-1]; a, b = (a, b) if even else (2 * s.y[0] - a, 2 * s.y[-1] - b); s.y = np.convolve(np.concatenate([a, s.y, b]), k, 'valid')
    def __call__(s, t): return np.interp(t, s.x, s.y)
def nat_spline(t, p):
    n = len(t); h = np.diff(t); A = np.eye(n); r = np.zeros(n)
    for i in range(1, n - 1): A[i, i - 1:i + 2] = (h[i - 1], 2 * (h[i - 1] + h[i]), h[i]); r[i] = 6 * ((p[i + 1] - p[i]) / h[i] - (p[i] - p[i - 1]) / h[i - 1])
    M = np.linalg.solve(A, r)
    def f(x):
        i = np.clip(np.searchsorted(t, x, 'right') - 1, 0, n - 2); a = (t[i + 1] - x) / h[i]; b = (x - t[i]) / h[i]
        return a * p[i] + b * p[i + 1] + ((a**3 - a) * M[i] + (b**3 - b) * M[i + 1]) * h[i]**2 / 6
    return f
class Plan:
    """Half plan outline (nose centre -> tail centre, x >= 0) as a C2 spline by arc length."""
    def __init__(s, pts, n=6000):
        P = np.array(pts, float); E = np.vstack([P[3:0:-1] * [-1, 1], P, P[-2:-5:-1] * [-1, 1]]); c = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(E, axis=0), axis=1) ** .75)])
        fx, fy = nat_spline(c, E[:, 0]), nat_spline(c, E[:, 1]); q = np.linspace(c[3], c[2 + len(P)], n); X, Y = fx(q), fy(q); s.u = np.concatenate([[0], np.cumsum(np.hypot(np.diff(X), np.diff(Y)))]); s.L = s.u[-1]
        s.x, s.y = X, Y; tx, ty = np.gradient(X, s.u), np.gradient(Y, s.u); l = np.hypot(tx, ty); s.nx, s.ny = ty / l, -tx / l; s.ui = np.interp(c[3:3 + len(P)], q, s.u); s.k = len(P)
    def at(s, u): return np.interp(u, s.u, s.x), np.interp(u, s.u, s.y), np.interp(u, s.u, s.nx), np.interp(u, s.u, s.ny)
    def of(s, i): return float(np.interp(i, np.arange(s.k), s.ui))
    def u_at_y(s, y): return float(np.interp(y, s.y, s.u))
def bspline_profile(C, spans):
    """C: (ncol, nctrl, 3) control points, last one on the centre plane x=0.  spans: samples per span.  -> (ncol, nrow, 3)"""
    ncol, n = C.shape[:2]; first = 2 * C[:, :1] - C[:, 1:2]; mir = C[:, -2:-1] * np.array([-1, 1, 1]); E = np.concatenate([first, C, mir], axis=1); out = []
    for i in range(n - 1):
        ts = np.arange(spans[i]) / spans[i]
        if i == n - 2: ts = np.append(ts, 1.0)
        for t in ts:
            b = ((1 - t)**3 / 6, (3 * t**3 - 6 * t**2 + 4) / 6, (-3 * t**3 + 3 * t**2 + 3 * t + 1) / 6, t**3 / 6); out.append(sum(E[:, i + j] * b[j] for j in range(4)))
    R_ = np.stack(out, axis=1); R_[:, 0] = C[:, 0]; R_[0, :, 0] = 0; R_[-1, :, 0] = 0; R_[:, -1, 0] = 0; return R_
class Wrap:
    """Lower body.  rows: list of dict(d, z, h): offset tables {plan index: value} (outward, height), h = fillet hold distance of a character line (None = soft).
    top: callable(x, y, x6, z6) -> z for the surface inside the last row; tops = fractions of the half width."""
    def __init__(s, plan, rows, zc, S, tops=(.88, .7, .45, .2, 0), sm=.10, disp=None, dome=None, hts=None, fan=None):
        s.plan, s.rows, s.zc, s.S, s.tops, s.disp, s.dome, s.hts = plan, rows, zc, S, tops, disp, dome, hts or {}; s.fan = fan
        def tab(v):
            if isinstance(v, dict): return Cv([(plan.of(i), q) for i, q in v.items()], sm, even=True)
            return Cv([(0, v), (plan.L, v)])
        s.fd = [tab(r['d']) for r in rows]; s.fz = [tab(r['z']) for r in rows]; s.fh = [tab(r['h']) if r.get('h') else None for r in rows]
        u = np.linspace(0, plan.L, 3000); x, y, nx, ny = plan.at(u); d, z = s.fd[-1](u), s.fz[-1](u); s._x6, s._y6, s._z6 = np.maximum(x + nx * d, 0), np.maximum.accumulate(y + ny * d + u * 1e-7), z
    def edge(s, y): return np.interp(y, s._y6, s._x6), np.interp(y, s._y6, s._z6)
    def ztop(s, x, y):
        x6, z6 = s.edge(y); zc = s.zc(y); t = np.clip(np.abs(x) / np.maximum(x6, 1e-4), 0, 1); z = zc + (z6 - zc) * s.S(t, y); return z + s.dome(t, y) if s.dome else z
    def net(s, u):
        x, y, nx, ny = s.plan.at(u); Q = []
        for fd, fz in zip(s.fd, s.fz): d = fd(u); Q.append(np.stack([np.maximum(x + nx * d, 0), y + ny * d, fz(u)], axis=1))
        Q = [s.disp(q, k) if s.disp else q for k, q in enumerate(Q)]; x6, y6 = Q[-1][:, 0], Q[-1][:, 1]
        fa = s.fan(u) if s.fan else 0.0
        for f in s.tops: xx = x6 * f; yy = y6 + fa * (1 - f) ** 1.5; Q.append(np.stack([xx, yy, s.ztop(xx, yy)], axis=1))
        C = [Q[0]]; tight = []; fh = s.fh + [s.hts.get(f) for f in s.tops]
        def unit(a): return a / np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-9)
        for k in range(1, len(Q) - 1):
            if fh[k] is None: C.append(Q[k]); continue
            h = fh[k](u); a, b = Q[k - 1] - Q[k], Q[k + 1] - Q[k]; la, lb = np.linalg.norm(a, axis=1), np.linalg.norm(b, axis=1)
            C += [Q[k] + unit(a) * np.minimum(h, .42 * la)[:, None], Q[k], Q[k] + unit(b) * np.minimum(h, .42 * lb)[:, None]]; tight += [len(C) - 3, len(C) - 2]
        C.append(Q[-1]); return np.stack(C, axis=1), tight
    def grid(s, u, dens=1.0):
        C, tight = s.net(u); n = C.shape[1]; L = np.linalg.norm(np.diff(C, axis=1), axis=2).max(axis=0); sp = []
        for i in range(n - 1):
            m = 1 if i in tight else 2; sp.append(max(1, int(round(m * dens))))
        return bspline_profile(C, sp)
    def field(s, n=700, dens=3):
        G = s.grid(np.linspace(0, s.plan.L, n), dens); N = field_of_grid(G); nu, nv = G.shape[:2]
        if (N[nu // 2, nv // 4] * [1, 0, 0]).sum() < 0: N = -N
        vs, ns, qs = [], [], []
        for sg in (1, -1):
            o = len(vs); vs += (G.reshape(-1, 3) * [sg, 1, 1]).tolist(); ns += (N.reshape(-1, 3) * [sg, 1, 1]).tolist()
            for i in range(nu - 1):
                for j in range(nv - 1): q = (o + i * nv + j, o + (i + 1) * nv + j, o + (i + 1) * nv + j + 1, o + i * nv + j + 1); qs.append(q)
        return Field(vs, qs, ns)
    def solid(s, u, dens=1.0, mat='Paint', floor='Trim'):
        """Closed manifold of both halves; the flat underside closes it."""
        G = s.grid(u, dens); nu, nv = G.shape[:2]; bm = bmesh.new(); pos = {}
        def vert(p):
            key = (round(p[0], 5), round(p[1], 5), round(p[2], 5))
            if key not in pos: pos[key] = bm.verts.new(p)
            return pos[key]
        def face(q, m):
            uq = []
            for v in q:
                if v not in uq: uq.append(v)
            if len(uq) < 3: return
            try: f = bm.faces.new(uq); f.material_index = MI(m); f.smooth = True
            except ValueError: pass
        for sg in (1, -1):
            g = [[vert((sg * max(p[0], 0) if abs(p[0]) > 1e-5 else 0.0, p[1], p[2])) for p in row] for row in G]
            b = [vert((0.0, row[0][1], row[0][2])) for row in G]
            for i in range(nu - 1):
                for j in range(nv - 1): q = (g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]); face(q if sg > 0 else q[::-1], mat)
                q = (b[i], b[i + 1], g[i + 1][0], g[i][0]); face(q if sg > 0 else q[::-1], floor)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bad = sum(1 for e in bm.edges if len(e.link_faces) != 2)
        if bad: log('  wrap solid: non-manifold edges', bad)
        return bm
def rpoly(pts, r, seg=4):
    """2D polygon with rounded corners (r may be a list, one radius per corner)."""
    out = []; n = len(pts)
    for i in range(n):
        p, a, b = V(pts[i]).to_2d(), V(pts[i - 1]).to_2d(), V(pts[(i + 1) % n]).to_2d(); u, w = (a - p).normalized(), (b - p).normalized()
        rr = r[i] if isinstance(r, (list, tuple)) else r; ang = math.acos(clamp(u.dot(w), -1, 1))
        d = min(rr / max(math.tan(ang / 2), 1e-3), (a - p).length * .48, (b - p).length * .48)
        if rr <= 0 or d < 1e-4: out.append((p.x, p.y)); continue
        for k in range(seg + 1):
            t = k / seg; q = (p + u * d) * (1 - t)**2 + p * 2 * t * (1 - t) + (p + w * d) * t * t; out.append((q.x, q.y))
    return out
def opoly(poly, d):
    """Offset a 2D polygon outwards by d (miter joins)."""
    poly = [p for i, p in enumerate(poly) if (V(p) - V(poly[i - 1])).length > 1e-5]; n = len(poly); A = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n)); sg = 1 if A > 0 else -1; out = []
    for i in range(n):
        p, a, b = V(poly[i]), V(poly[i - 1]), V(poly[(i + 1) % n]); e1, e2 = (p - a).normalized(), (b - p).normalized(); n1, n2 = V((e1.y, -e1.x)) * sg, V((e2.y, -e2.x)) * sg; m = n1 + n2
        m = m.normalized() if m.length > 1e-6 else n1; out.append(tuple(p + m * (d / max(.35, m.dot(n1)))))
    return out
class Canopy:
    """Greenhouse: stations c (centre-line y); section = roof/windscreen (centre -> rail), side (rail -> belt), skirt below the belt."""
    def __init__(s, zr, xr, zl, xb, zb, bow, hold, bulge, crown=2.0, skirt=.10, sm=.06):
        s.zr, s.xr, s.zl, s.xb, s.zb, s.bow, s.hold, s.bulge = [Cv(t, sm) for t in (zr, xr, zl, xb, zb, bow, hold, bulge)]; s.crown, s.skirt = crown, skirt; s.c0, s.c1 = zr[0][0], zr[-1][0]
    def net(s, c):
        c = np.asarray(c, float); xr, zr, zl, xb, zb, bw, h, bg = s.xr(c), s.zr(c), s.zl(c), s.xb(c), s.zb(c), s.bow(c), s.hold(c), s.bulge(c); C = []
        def roof(f): x = xr * f; return np.stack([x, c + bw * (x / .72)**2, zr + (zl - zr) * np.abs(f)**s.crown], axis=1)
        yl = c + bw * (xr / .72)**2; rail = np.stack([xr, yl, zl], axis=1); belt = np.stack([xb, yl, zb], axis=1); mid = (rail + belt) / 2; e = belt - rail; l = np.maximum(np.linalg.norm(e, axis=1), 1e-6); nrm = np.stack([-e[:, 2], 0 * l, e[:, 0]], axis=1) / l[:, None]; mid = mid + nrm * np.minimum(bg, l * .12)[:, None]
        def toward(a, b, d): v = b - a; n = np.maximum(np.linalg.norm(v, axis=1), 1e-9); return a + v * np.minimum(d / n, .42)[:, None]
        skirt = belt + (belt - mid) / np.maximum(np.linalg.norm(belt - mid, axis=1), 1e-6)[:, None] * s.skirt
        sk = np.stack([xb + .015, yl, zb - s.skirt], axis=1)
        rf = [roof(f) for f in (0, .3, .6, .85)]
        return np.stack(rf + [toward(rail, rf[-1], h), rail, toward(rail, mid, h), mid, belt, sk, sk - np.array([0, 0, .06])], axis=1)
    def grid(s, c, dens=1):
        C = s.net(c); n = C.shape[1]; E = np.concatenate([C[:, 1:2] * np.array([-1, 1, 1]), C, 2 * C[:, -1:] - C[:, -2:-1]], axis=1); out = []
        sp = [2, 2, 1, 1, 2, 2, 1, 2, 1, 1]; sp = [max(1, int(round(q * dens))) for q in sp]
        for i in range(n - 1):
            ts = list(np.arange(sp[i]) / sp[i]) + ([1.0] if i == n - 2 else [])
            for t in ts:
                b = ((1 - t)**3 / 6, (3 * t**3 - 6 * t**2 + 4) / 6, (-3 * t**3 + 3 * t**2 + 3 * t + 1) / 6, t**3 / 6); out.append(sum(E[:, i + j] * b[j] for j in range(4)))
        G = np.stack(out, axis=1); G[:, 0, 0] = 0; return G
    def pt(s, c, t):
        """Point of the control polygon: t 0..1 roof centre -> rail, 1..2 rail -> belt."""
        c = float(c); xr, zr, zl, xb, zb, bw = [float(q(c)) for q in (s.xr, s.zr, s.zl, s.xb, s.zb, s.bow)]; yl = c + bw * (xr / .72)**2
        if t <= 1: x = xr * t; return V((x, c + bw * (x / .72)**2, zr + (zl - zr) * t**s.crown))
        return V((lerp(xr, xb, t - 1), yl, lerp(zl, zb, t - 1)))
    def field(s, n=500, dens=3):
        G = s.grid(np.linspace(s.c0, s.c1, n), dens); N = field_of_grid(G); nu, nv = G.shape[:2]
        if N[nu // 2, 2][2] < 0: N = -N
        vs, ns, qs = [], [], []
        for sg in (1, -1):
            o = len(vs); vs += (G.reshape(-1, 3) * [sg, 1, 1]).tolist(); ns += (N.reshape(-1, 3) * [sg, 1, 1]).tolist()
            qs += [(o + i * nv + j, o + (i + 1) * nv + j, o + (i + 1) * nv + j + 1, o + i * nv + j + 1) for i in range(nu - 1) for j in range(nv - 1)]
        return Field(vs, qs, ns)
    def solid(s, c, dens=1, mat='Paint', cap=CUT):
        G = s.grid(c, dens); nu, nv = G.shape[:2]; bm = bmesh.new(); pos = {}
        def vert(p):
            key = (round(p[0], 5), round(p[1], 5), round(p[2], 5))
            if key not in pos: pos[key] = bm.verts.new(p)
            return pos[key]
        def face(q, m):
            uq = []
            for v in q:
                if v not in uq: uq.append(v)
            if len(uq) < 3: return
            try: f = bm.faces.new(uq); f.material_index = MI(m); f.smooth = True
            except ValueError: pass
        for sg in (1, -1):
            g = [[vert((sg * p[0] if abs(p[0]) > 1e-5 else 0.0, p[1], p[2])) for p in row] for row in G]
            b = [vert((0.0, row[-1][1], row[-1][2])) for row in G]
            for i in range(nu - 1):
                for j in range(nv - 1): q = (g[i][j], g[i][j + 1], g[i + 1][j + 1], g[i + 1][j]); face(q if sg > 0 else q[::-1], mat)
                q = (g[i][-1], b[i], b[i + 1], g[i + 1][-1]); face(q if sg > 0 else q[::-1], cap)
            for r, fl in ((0, 1), (nu - 1, 0)): q = g[r] + [b[r]]; face(q if (sg > 0) == bool(fl) else q[::-1], cap)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bad = sum(1 for e in bm.edges if len(e.link_faces) != 2)
        if bad: log('  canopy solid: non-manifold edges', bad)
        return bm

# ------------------------------------------------------------------ wheels (left side: outer face +X, origin at the wheel centre)
XM = Rm(0, PI / 2, 0)                                                                        # lathe Z axis -> X
def tyre_sport(k, R1, W, Rr, seg=72):
    h = W / 2; g = .0075; gw = .0055; prof = [(-h * .80, Rr - .012), (-h * .86, Rr + .010), (-h * .97, Rr + .022), (-h * 1.0, lerp(Rr, R1, .48)), (-h * .985, lerp(Rr, R1, .72)), (-h * .95, R1 - .016), (-h * .90, R1 - .006)]
    xs = [-.62, -.22, .22, .62]; top = lambda x: R1 - .0055 * (x / h) ** 2 * (1 + 1.2 * (x / h) ** 4)
    prof += [(-h * .80, top(h * .80))]
    for x in xs: x *= h; prof += [(x - gw - .0015, top(x)), (x - gw * .7, top(x) - g), (x + gw * .7, top(x) - g), (x + gw + .0015, top(x))]
    prof += [(h * .80, top(h * .80)), (h * .90, R1 - .006), (h * .95, R1 - .016), (h * .985, lerp(Rr, R1, .72)), (h * .995, lerp(Rr, R1, .62)), (h * 1.008, lerp(Rr, R1, .60)), (h * 1.008, lerp(Rr, R1, .52)), (h * .998, lerp(Rr, R1, .50)), (h * .99, lerp(Rr, R1, .33)), (h * .965, Rr + .026), (h * .975, Rr + .020), (h * .965, Rr + .013), (h * .86, Rr + .008), (h * .80, Rr - .012)]
    k.add(bm_lathe(prof, seg), 'Rubber', XM, hard=50)
    n = 40                                                                                     # lateral shoulder grooves: thin dark cuts over both tread edges
    for i in range(n):
        for sg in (1, -1):
            a = 2 * PI * (i + (.5 if sg < 0 else 0)) / n; M = Rm(a, 0, 0); r = lambda x: top(x) + .0009; p = []
            for x, da in ((h * .66, 0), (h * .80, .030), (h * .905, .046)): p.append((sg * x, (r(x) if x < h * .85 else R1 - .0052), da))
            for q0, q1 in zip(p, p[1:]):
                w = .0065; pts = [V((q[0], math.sin(q[2]) * q[1] + d, math.cos(q[2]) * q[1])) for q, d in ((q0, -w / 2), (q1, -w / 2), (q1, w / 2), (q0, w / 2))]
                k.quad('Trim', [M @ c for c in (pts if sg > 0 else pts[::-1])])
    for i in range(3):                                                                         # raised sidewall lettering blocks
        for j in range(7): a = 2 * PI * i / 3 + j * .045; r0, r1 = lerp(Rr, R1, .52), lerp(Rr, R1, .60); k.add(bm_box(.0022, .0095, (r1 - r0) * .62), 'Rubber', Rm(a, 0, 0) @ T(h * 1.008, 0, (r0 + r1) / 2))
def rim_barrel(k, W, Rr, seg=64, face=.0, mat='Rim', inner='DarkMetal'):
    h = W / 2
    k.lathe(mat, [(h * .80, Rr - .012), (h * .88, Rr + .012), (h * .915, Rr + .014), (h * .925, Rr + .008), (h * .90, Rr - .004), (h * .84, Rr - .012), (h * .55, Rr - .022)], XM, seg)      # outer flange and step, seen from outside
    k.lathe(inner, [(h * .55, Rr - .022), (h * .20, Rr - .030), (-h * .70, Rr - .030), (-h * .84, Rr - .010), (-h * .92, Rr + .010), (-h * .80, Rr - .010)], XM, seg // 2)
def spoke(k, path, mat='Rim', mat_side=None, M=None):
    """path: list of (r, ang, x_face, half width, depth, chamfer); loft of a chamfered section with real thickness."""
    rings = []
    for r, a, x, w, d, c in path:
        o = V((0, math.sin(a) * r, math.cos(a) * r)); t = V((0, math.cos(a), -math.sin(a))); X = V((1, 0, 0))
        rings.append([o + t * q + X * (x + e) for q, e in ((-w * 1.12, -d), (-w * 1.05, -c), (-w + c, 0), (0, c * .12), (w - c, 0), (w * 1.05, -c), (w * 1.12, -d))])
    side = mat_side or mat
    bm = bm_rings(rings, True, True, lambda i, j: mat if j in (1, 2, 3, 4) else side); k.add(bm, None, M, hard=26)
def disc_brake(k, x, r0, r1, n=14, spir=4, th=.030):
    k.lathe('Disc', [(x - th, r0), (x - th, r1), (x, r1), (x, r0), (x - th, r0)][::-1] if False else [(x - th, r0), (x - th, r1 - .002), (x - th + .002, r1), (x - .002, r1), (x, r1 - .002), (x, r0)], XM, 48)
    for i in range(n):
        for j in range(spir):
            a = 2 * PI * (i + j * .22) / n; r = lerp(r0 + .022, r1 - .010, j / max(1, spir - 1)); k.add(bmesh_disc(.0042, 6), 'Trim', T(x + .0006, r * math.sin(a), r * math.cos(a)) @ XM)
    k.lathe('DarkMetal', [(x, r0 + .004), (x + .004, r0 + .002), (x + .02, r0 * .86), (x + .024, r0 * .5), (x + .024, 0)], XM, 32)                                   # hat
    for i in range(10): a = 2 * PI * i / 10; k.bolts('Metal', [(x + .001, (r0 - .0) * math.sin(a), (r0 - .0) * math.cos(a))], (1, 0, 0), .005, .006)
def bmesh_disc(r, seg=12):
    bm = bmesh.new(); bmesh.ops.create_circle(bm, cap_ends=True, segments=seg, radius=r); bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    return bm
def wheel_sport(R1, W, Rr, n=5, offset=0.0):
    """Forged twin-spoke centre-lock wheel."""
    k = Kit(); h = W / 2; tyre_sport(k, R1, W, Rr); rim_barrel(k, W, Rr); xo = h * .83; xh = h * .50
    for i in range(n):
        for sg in (1, -1):
            a = 2 * PI * i / n; A = lambda r: a + sg * lerp(.10, .245, max(0, (r - .06) / (Rr - .06)) ** .8)
            pts = [(.050, xh + .004, .0135, .045), (.085, xh + .002, .0125, .040), (.13, lerp(xh, xo, .30), .0115, .032), (.18, lerp(xh, xo, .66), .0112, .026), (Rr - .030, lerp(xh, xo, .94), .0118, .022), (Rr - .010, xo, .0150, .020)]
            spoke(k, [(r, A(r), x, w, d, .0035) for r, x, w, d in pts], 'Rim', 'DarkMetal' if False else 'Rim')
        a = 2 * PI * (i + .5) / n                                                                    # slim flying blade between the pairs
        spoke(k, [(.10, a, xh - .012, .006, .014, .002), (.17, a, lerp(xh, xo, .35), .006, .013, .002), (Rr - .014, a, xo - .020, .0075, .013, .002)], 'DarkMetal')
    k.lathe('Rim', [(xh - .05, .070), (xh - .012, .071), (xh + .002, .064), (xh + .006, .046), (xh + .006, .040)], XM, 40)
    k.lathe('Metal', [(xh + .006, .040), (xh + .020, .037), (xh + .030, .030), (xh + .030, .022), (xh + .018, .020), (xh + .018, 0)], XM, 12)                    # centre-lock nut
    k.lathe('Caliper', [(xh + .006, .0440), (xh + .010, .0440), (xh + .012, .040), (xh + .010, .038)], XM, 32)
    k.lathe('Trim', [(xh + .0185, .0185), (xh + .0225, .016), (xh + .0225, 0)], XM, 20)
    for i in range(6): a = 2 * PI * i / 6; k.add(bm_box(.016, .010, .012, .002), 'Metal', Rm(a, 0, 0) @ T(xh + .022, 0, .034))
    k.add(bm_box(.004, .006, .024), 'Trim', T(xo + .002, 0, -(Rr - .006)) @ Rm(0, 0, 0))                                                                         # balance weight / valve
    k.tube('Rubber', [(xo - .02, .03, Rr - .020), (xo + .008, .03, Rr - .030)], .004, 6)
    disc_brake(k, h * .10, .105, Rr - .042, 18, 4)
    return k
def wheel_lod(R1, W, Rr, spokes=5, col='Rim'):
    k = Kit(); h = W / 2; k.lathe('Rubber', [(-h * .85, Rr * .96), (-h, lerp(Rr, R1, .5)), (-h * .9, R1), (h * .9, R1), (h, lerp(Rr, R1, .5)), (h * .88, Rr)], XM, 18)
    k.lathe('DarkMetal', [(h * .88, Rr), (h * .2, Rr * .93), (h * .15, 0)], XM, 12)
    for i in range(spokes * 2):
        a = 2 * PI * (i // 2) / spokes + (.17 if i % 2 else -.17); k.add(bm_hull([(h * x, w, r) for x, w, r in ((.50, .016, .03), (.50, -.016, .03), (.82, .014, Rr * .98), (.82, -.014, Rr * .98), (.35, .0, .03), (.66, 0, Rr * .98))]), col, Rm(a, 0, 0))
    k.lathe(col, [(h * .4, .06), (h * .56, .05), (h * .56, 0)], XM, 8); return k


def poly_smooth(pts, n=80, closed=True):
    """Closed smooth curve through 2D points (Catmull-Rom)."""
    P = [V(p) for p in pts]; m = len(P); out = []
    for i in range(m):
        a, b, c, d = P[i - 1], P[i], P[(i + 1) % m], P[(i + 2) % m]; k = max(1, n // m)
        for j in range(k): t = j / k; out.append(tuple(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - 3 * c + d - a) * t**3)))
    return out
def dens(poly, step=.05):
    """Resample a closed polygon so no edge is longer than step (corners kept)."""
    out = []; n = len(poly)
    for i in range(n):
        a, b = V(poly[i]), V(poly[(i + 1) % n]); k = max(1, int(math.ceil((b - a).length / step))); out += [tuple(a.lerp(b, j / k)) for j in range(k)]
    return out
GAP = .0034
RIM = dict(gap=[(.0014, .0030, 'Paint', True), (.0018, .026, 'Trim', True)], door=[(.0014, .0030, 'Paint', True), (.0018, .045, 'Trim', True), (.030, .045, 'Trim', False), (.030, .11, 'Paint', False)],
           lid=[(.0014, .0030, 'Paint', True), (.0018, .028, 'Trim', True), (.030, .030, 'Paint', False), (.030, .06, 'Trim', False)], arch=[(0, .0035, 'Paint', True), (-.004, .024, 'Paint', True), (-.004, .09, 'Trim', True)], light=[(.0012, .0025, 'Paint', True), (.0016, .03, 'Trim', True)])
def cutter(poly, d0, d1, axis): return paint_all(prism_bm(poly, d0, d1, axis), CUT)
class Skin:
    """Closed painted solid that panels are cut from."""
    def __init__(s, bm, nf): s.bm, s.nf = bm, nf
    def sub(s, c): n = bool_bm(s.bm, c, 'DIFFERENCE', keep=False); s.bm.free(); s.bm = n
    def panel(s, poly, d0, d1, axis, gap=GAP, both=False, remove=True, mats=('Paint',), cutmat=CUT, deep=None):
        """Cut a panel out with an even gap; returns open skin bmesh(es): left only, or (left, right) when both."""
        out = []
        for sg in ((1, -1) if both else (1,)):
            a, b = (d0, d1) if sg > 0 else (-d1, -d0); p = poly if axis == 'X' else [(sg * x, y) for x, y in poly]
            out.append(keep_only(bool_bm(s.bm, cutter(opoly(p, -gap), a, b, axis), 'INTERSECT', keep=False), mats))
            if remove:
                if deep is not None: a, b = (deep, b) if sg > 0 else (a, -deep)
                s.sub(paint_all(cutter(opoly(p, gap), a, b, axis), cutmat))
        return out if both else out[0]
    def skin(s, mats=('Paint',)): return keep_only(s.bm.copy(), mats)
def tri_budget(bm): return sum(len(f.verts) - 2 for f in bm.faces)
def offset_skin(bm, nf, d, flip=False):
    """Copy of an open skin moved along its normals by d."""
    b = bm.copy()
    for v in b.verts: v.co = v.co + nf(v.co) * d
    if flip: bmesh.ops.reverse_faces(b, faces=b.faces)
    return b

def frame_to(D, up=(0, 0, 1)):
    D = V(D).normalized(); a = V(up).cross(D).normalized(); b = D.cross(a); return Matrix((( a.x, b.x, D.x, 0), (a.y, b.y, D.y, 0), (a.z, b.z, D.z, 0), (0, 0, 0, 1)))
def dir_prism(pts3, D, d0, d1, grow=0.0, mat=CUT):
    """Prism along direction D whose outline is the projection of 3D points; d0, d1 relative to the mean depth."""
    M = frame_to(D); I = M.inverted(); L = [I @ V(p) for p in pts3]; zc = sum(p.z for p in L) / len(L); poly = [(p.x, p.y) for p in L]
    if grow: poly = opoly(poly, grow)
    b = bm_prism(poly, zc + d0, zc + d1); b.transform(M); return paint_all(b, mat)


# ------------------------------------------------------------------ parts shared by both vehicles
def near_poly(poly, q, tol=.008):
    q = V(q)
    for i in range(len(poly)):
        a, b = V(poly[i - 1]), V(poly[i]); e = b - a; l = e.length_squared
        t = clamp((q - a).dot(e) / l, 0, 1) if l > 1e-12 else 0
        if (a + e * t - q).length < tol: return True
    return False
def in_poly(poly, q):
    x, y = q; c = False
    for i in range(len(poly)):
        x1, y1 = poly[i - 1]; x2, y2 = poly[i]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1: c = not c
    return c
def clip_line(poly, p, d):
    ts = []; n = (-d[1], d[0])
    for i in range(len(poly)):
        a, b = poly[i - 1], poly[i]; da = (a[0] - p[0]) * n[0] + (a[1] - p[1]) * n[1]; db = (b[0] - p[0]) * n[0] + (b[1] - p[1]) * n[1]
        if (da > 0) != (db > 0): f = da / (da - db); x, y = a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f; ts.append((x - p[0]) * d[0] + (y - p[1]) * d[1])
    ts.sort(); return [(ts[i], ts[i + 1]) for i in range(0, len(ts) - 1, 2)]
def grille(k, mat, poly, surf, nd, pitch=.024, w=.0034, dep=.010, angs=(.62, -.62), seg=.12, sym=False, step=.0025):
    """Woven diamond mesh clipped to a 2D outline; surf(u, v) -> 3D point, nd = outward direction."""
    nd = V(nd).normalized(); bm = bmesh.new()
    for m, ang in enumerate(angs):
        d = (math.cos(ang), math.sin(ang)); nr = (-d[1], d[0]); pr = [q[0] * nr[0] + q[1] * nr[1] for q in poly]; o = math.ceil(min(pr) / pitch) * pitch
        while o < max(pr):
            p = (nr[0] * o, nr[1] * o)
            for t0, t1 in clip_line(poly, p, d):
                n = max(1, int(math.ceil((t1 - t0) / seg))); pts = [surf(p[0] + d[0] * t, p[1] + d[1] * t) for t in lin(t0, t1, n + 1)]
                if any(q is None for q in pts): continue
                vs = []
                for i, q in enumerate(pts):
                    t = (pts[min(i + 1, n)] - pts[max(i - 1, 0)]).normalized(); s = t.cross(nd).normalized() * w; q = q - nd * (m * step); vs.append([bm.verts.new(c) for c in (q - s - nd * dep, q - s, q + s, q + s - nd * dep)])
                for a, b in zip(vs, vs[1:]):
                    for j in range(3): bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
            o += pitch
    bm.normal_update(); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # orient: middle strips face outward
    for f in bm.faces: pass
    isl = set(bm.faces)
    while isl:
        f0 = isl.pop(); grp = [f0]; st = [f0]
        while st:
            f = st.pop()
            for e in f.edges:
                for g in e.link_faces:
                    if g in isl: isl.discard(g); st.append(g); grp.append(g)
        if sum(f.normal.dot(nd) * f.calc_area() for f in grp) < 0:
            for f in grp: f.normal_flip()
    k.add(bm, mat, None, sym, 20)
def seam(k, mat, hits, w=.006, off=.0012, sym=False, closed=False):
    """Flat strip along surface hits [(point, normal)]."""
    pts = [(p + n * off, n) for p, n in hits if p is not None]; m = len(pts)
    if m < 2: return
    bm = bmesh.new(); vs = []
    for i, (p, n) in enumerate(pts):
        a, b = (pts[i - 1][0], pts[(i + 1) % m][0]) if closed else (pts[max(i - 1, 0)][0], pts[min(i + 1, m - 1)][0]); t = (b - a).normalized(); s = n.cross(t).normalized() * w / 2; vs.append((bm.verts.new(p - s), bm.verts.new(p + s)))
    for i in range(m if closed else m - 1):
        j = (i + 1) % m; f = bm.faces.new((vs[i][0], vs[i][1], vs[j][1], vs[j][0])); f.normal_update()
        if f.normal.dot(pts[i][1]) < 0: f.normal_flip()
    k.add(bm, mat, None, sym)
def stick(p, n, up=(0, 0, 1)):
    """Frame on a surface: local X = along the surface (horizontal), Y = up the surface, Z = normal."""
    n = V(n).normalized(); a = V(up).cross(n); a = a.normalized() if a.length > 1e-5 else V((1, 0, 0)); b = n.cross(a); return Matrix(((a.x, b.x, n.x, p[0]), (a.y, b.y, n.y, p[1]), (a.z, b.z, n.z, p[2]), (0, 0, 0, 1)))
def liner(k, y, r, rc, x0, x1, zmin, mat='Trim', seg=34, sym=True, rib=.0):
    """Wheel-well liner: inward-facing drum + outward-facing back wall."""
    a0 = math.asin(clamp((zmin - r) / rc, -1, 1)); an = lin(a0, PI - a0, seg); P = lambda a, x, q=0: V((x, y + (rc - q) * math.cos(a), r + (rc - q) * math.sin(a)))
    k.grid(mat, [[P(a, x1) for a in an], [P(a, lerp(x0, x1, .5), .0) for a in an], [P(a, x0) for a in an]], sym, False)
    k.grid(mat, [[P(a, x0) for a in an], [V((x0, y + .5 * rc * math.cos(a), r + .5 * rc * math.sin(a))) for a in an], [V((x0, y, max(zmin, r - .05))) for a in an]], sym, False)
def caliper(k, c, x0, x1, r0, r1, ang, span, mat='Caliper', sym=True, sgn=1):
    """Fixed multi-piston caliper straddling the disc; ang = direction from the hub in the YZ plane."""
    n = 7; sec = []
    for a in lin(ang - span / 2, ang + span / 2, n):
        e = 1 - .18 * abs((a - ang) / (span / 2)) ** 3; O = lambda r, x: V((x, c[1] + r * math.cos(a), c[2] + r * math.sin(a))); m = (r0 + r1) / 2
        sec.append([O(r0, x0 + .006), O(r0, x1 - .006), O(r0 + .006, x1), O(m + (r1 - m) * .55 * e, x1), O(m + (r1 - m) * e, x1 - .012), O(m + (r1 - m) * e, x0 + .012), O(m + (r1 - m) * .55 * e, x0), O(r0 + .006, x0)])
    k.add(bm_rings(sec), mat, None, sym, 30)
    for a in lin(ang - span * .34, ang + span * .34, 3): k.add(bm_cyl(.015, .013, .004, 14), mat, T(x1 - .001, c[1] + (r0 + r1) * .49 * math.cos(a), c[2] + (r0 + r1) * .49 * math.sin(a)) @ XM, sym)
    for a in (ang - span * .46, ang + span * .46): k.bolts('Metal', [(x1 - .006, c[1] + (r1 - .006) * math.cos(a), c[2] + (r1 - .006) * math.sin(a))], (1, 0, 0), .005, .006, 6, sym)
def pocket(lens, dirn, depth, scale=.92, mat='Trim'):
    """Housing behind a lens piece: back wall (pushed along dirn) + inward-facing side walls."""
    D = V(dirn).normalized(); bm = lens.copy(); bm.verts.ensure_lookup_table(); c = sum((v.co for v in bm.verts), V()) / len(bm.verts); loops = [([v.co.copy() for v in ch], cl) for ch, cl in edge_loops(bm)]
    f = lambda p: c + (p - c) * scale + D * depth
    for v in bm.verts: v.co = f(v.co)
    for ch, cl in loops:
        n = len(ch)
        for i in range(n if cl else n - 1):
            j = (i + 1) % n; q = [bm.verts.new(x) for x in (ch[i], ch[j], f(ch[j]), f(ch[i]))]; bm.faces.new(q)
    paint_all(bm, mat); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); return bm
def lamp(k, p, d, r, depth=.05, ring='Chrome', lens=True, seg=24, core='Headlight'):
    """Projector unit facing d, front rim at p."""
    M = T(p) @ align(d)
    k.lathe(ring, [(.002, r), (.004, r * .95), (.0, r * .86)], M, seg); k.lathe('Reflector', [(0, r * .86), (-depth * .35, r * .72), (-depth * .7, r * .42), (-depth * .8, r * .2)], M, seg)
    k.lathe(core, [(-depth * .8, r * .25), (-depth * .78, 0)], M, 14)
    if lens: k.lathe('Lens', [(-depth * .30, r * .62), (-depth * .18, r * .60), (-depth * .02, r * .47), (depth * .06, r * .25), (depth * .08, 0)], M, seg); k.lathe('DarkMetal', [(-depth * .34, r * .70), (-depth * .26, r * .70), (-depth * .24, r * .61), (-depth * .34, r * .60)], M, seg)
    k.lathe('Trim', [(-depth, r * .9), (.002, r)], M, seg)
def steering_wheel(k, c, tilt, R1=.180, mat='Leather', trim='Carbon', flat=True, up=1):
    """Rim facing the driver (+Y side), column along -Y; c = hub centre."""
    M = T(c) @ Rm(-PI / 2 + tilt, 0, 0) @ Rm(0, 0, PI)                                    # local Z points to the driver, Y up
    pts = []
    for i in range(48):
        a = 2 * PI * i / 48; x, y = R1 * math.cos(a), R1 * math.sin(a)
        if flat and y < -R1 * .80: y = -R1 * .80 - (abs(y) - R1 * .80) * .25
        if flat and y > R1 * .9: y = R1 * .9 + (y - R1 * .9) * .5
        pts.append(V((x, y, 0)))
    k.add(bm_sweep(pts, [(.0155 * math.cos(b), .0175 * math.sin(b)) for b in [2 * PI * j / 10 for j in range(10)]], False, (0, 0, 1), None, True), mat, M)
    k.add(bm_hull([(x, y, z) for x, y in ((.065, .05), (-.065, .05), (.055, -.065), (-.055, -.065)) for z in (-.012, .018)] + [(0, 0, .030)], .010, 2), 'Interior', M)
    for sg in (1, -1):
        k.add(bm_hull([(sg * x, y, z) for x, y, z in ((.05, .035, .016), (.05, -.02, .016), (.05, .035, -.006), (.05, -.02, -.006), (R1 - .004, .030, .006), (R1 - .004, -.012, .006), (R1 - .004, .030, -.010), (R1 - .004, -.012, -.010))], .004), trim, M)
        k.add(bm_hull([(sg * x, y, z) for x, y, z in ((.012, -.05, .012), (.045, -.05, .012), (.012, -.05, -.006), (.045, -.05, -.006), (.030, -R1 * .80, .002), (.055, -R1 * .80, .002), (.030, -R1 * .80, -.008), (.055, -R1 * .80, -.008))], .004), trim, M)
        for j, (bx, by) in enumerate(((.082, .022), (.082, .002), (.110, .012))): k.add(bm_cyl(.008, .007, .005, 12), 'Trim' if j else 'Caliper', M @ T(sg * bx, by, .014))
        k.add(bm_hull([(sg * x, y, z) for x, y, z in ((.06, .02, -.035), (.15, .075, -.045), (.16, .02, -.045), (.14, -.03, -.042), (.06, .02, -.031), (.15, .075, -.041), (.16, .02, -.041), (.14, -.03, -.038))], .0015), trim, M)                     # paddle
        k.add(bm_tube([(sg * .05, .03, -.05), (sg * .17, .045, -.07)], .008, 8), 'Trim', M)                                                               # stalk
    k.add(bm_cyl(.018, .017, .004, 6), 'Chrome', M @ T(0, 0, .030)); k.add(bm_cyl(.045, .05, .20, 14), 'Interior', M @ T(0, 0, -.215))
def belt(k, pts, w=.046, mat='Fabric', off=.004):
    """Seat belt strap through points [(p, n)]."""
    seam(k, mat, [(V(p), V(n).normalized()) for p, n in pts], w, off)

def decim(bm, ratio):
    """Collapse-decimated copy (for hidden inner surfaces and LODs)."""
    o = new_obj('dec', bm.copy()); m = o.modifiers.new('d', 'DECIMATE'); m.ratio = ratio; apply_mods(o); b = bmesh.new(); b.from_mesh(o.data); md = o.data; bpy.data.objects.remove(o); bpy.data.meshes.remove(md); return b
def seat_loft(k, M, path, nt=11, back=.035, mats=('Leather', 'Fabric', 'Carbon'), insert=.52, ins_range=(1, 99)):
    """Seat as a swept shell: path = [(y, z, half width, bolster height)] from cushion front to headrest; front skin + back shell."""
    n = len(path); ts = lin(-1, 1, nt); F_, Bk = [], []
    for i, (y, z, w, b) in enumerate(path):
        a, c = path[max(i - 1, 0)], path[min(i + 1, n - 1)]; d = V((0, c[0] - a[0], c[1] - a[1])).normalized(); nn = V((0, -d.z, d.y))                      # normal to the occupant side
        F_.append([V((w * t, y, z)) + nn * (b * abs(t) ** 2.6) - nn * (.004 if abs(abs(t) - insert) < .06 else 0) for t in ts]); Bk.append([V((w * t * (1.03 if abs(t) == 1 else 1), y, z)) + nn * ((b - .012) * abs(t) ** 2.6 - back * (1 - .55 * abs(t) ** 3)) for t in ts])
    bm = bmesh.new(); f = [[bm.verts.new(p) for p in r] for r in F_]; g = [[bm.verts.new(p) for p in r] for r in Bk]
    for i in range(n - 1):
        for j in range(nt - 1):
            m = mats[1] if abs(ts[j] + ts[j + 1]) / 2 < insert and ins_range[0] <= i <= ins_range[1] else mats[0]; q = bm.faces.new((f[i][j], f[i][j + 1], f[i + 1][j + 1], f[i + 1][j])); q.material_index = MI(m); q = bm.faces.new((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1])); q.material_index = MI(mats[2])
        for j, s in ((0, 1), (nt - 1, -1)): q = [f[i][j], f[i + 1][j], g[i + 1][j], g[i][j]]; h = bm.faces.new(q if s > 0 else q[::-1]); h.material_index = MI(mats[2])
    for r, s in ((0, 1), (n - 1, -1)):
        for j in range(nt - 1): q = [f[r][j], g[r][j], g[r][j + 1], f[r][j + 1]]; h = bm.faces.new(q if s > 0 else q[::-1]); h.material_index = MI(mats[2])
    bm.normal_update(); c0 = f[n // 2][nt // 2]; c1 = [q for q in c0.link_faces][0]; nn = V((0, -(path[n // 2 + 1][1] - path[n // 2 - 1][1]), path[n // 2 + 1][0] - path[n // 2 - 1][0]))
    if c1.normal.dot(nn) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    k.add(bm, None, M, False, 42)

def zone(S, cut, mat, K, nf):
    """LOD helper: recolour the part of the skin inside a cutter without any gap."""
    p = keep_only(bool_bm(S.bm, cut, 'INTERSECT'), ('Paint',)); K.add(paint_all(p, mat), None, nf=nf); S.sub(cut)
def mirror_into(k, src, sg):
    """Merge a one-sided kit into k, mirrored for the right-hand side."""
    bm = src.bm
    if sg < 0:
        bm.transform(MIRX); bmesh.ops.reverse_faces(bm, faces=bm.faces); cn = bm.loops.layers.float_vector.get('cn')
        for f in bm.faces:
            for l in f.loops: c = l[cn]; l[cn] = (-c.x, c.y, c.z)
    me = bpy.data.meshes.new('t'); bm.to_mesh(me); k.bm.from_mesh(me); bpy.data.meshes.remove(me); bm.free()

def bm_tube_ring(outline, sec, mat=None, closed=True):
    """Sweep a section round a closed 3D outline lying roughly in a plane facing up_; sec = [(out, forward)], outline = [(point, outward, forward)]."""
    return bm_rings([[p + o * a + f * b for a, b in sec] for p, o, f in outline] + [[outline[0][0] + outline[0][1] * a + outline[0][2] * b for a, b in sec]], False, False)
def frame_ring(poly, surf, fwd, sec):
    """Frame round a 2D outline: surf(u, v) -> point, fwd = direction the frame faces, sec = [(out, forward)] clockwise."""
    n = len(poly); P = [surf(*q) for q in poly]; f = V(fwd).normalized(); out = []
    c = sum(P, V()) / n
    for i in range(n):
        t = (P[(i + 1) % n] - P[i - 1]).normalized(); o = t.cross(f); o = o.normalized()
        if o.dot(P[i] - c) < 0: o = -o
        out.append((P[i], o, f))
    bm = bm_tube_ring(out, sec); return orient_ring(bm)
def orient_ring(bm): bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm
def tyre_at(k, R1, W, Rr, seg=60, pitches=32):
    """All-terrain tyre: carcass + real tread blocks, biting shoulders, side ridges."""
    h = W / 2; base = R1 - .0105; q = lambda f: lerp(Rr, base, f)
    prof = [(-h * .78, Rr - .012), (-h * .86, Rr + .012), (-h * .97, Rr + .028), (-h * 1.0, q(.45)), (-h * .985, q(.72)), (-h * .93, base - .010), (-h * .82, base + .001), (0, base + .004), (h * .82, base + .001), (h * .93, base - .010), (h * .985, q(.72)), (h * 1.0, q(.62)), (h * 1.014, q(.60)), (h * 1.014, q(.50)), (h * 1.0, q(.48)), (h * .99, q(.30)), (h * .965, Rr + .030), (h * .972, Rr + .022), (h * .955, Rr + .014), (h * .86, Rr + .010), (h * .78, Rr - .012)]
    k.add(bm_lathe(prof, seg), 'Rubber', XM, hard=50)
    da = 2 * PI / pitches; P = lambda x, a, r: V((x, r * math.sin(a), r * math.cos(a)))
    def block(x0, x1, a0, a1, sk, drop_out=0.0, top=R1):
        """Tread block between x0..x1 with angular extent a0..a1 (radians), skewed by sk across its width."""
        bm = bmesh.new(); lo = base - .002; c = [(x0, a0), (x1, a0 + sk), (x1, a1 + sk), (x0, a1)]; T_ = []; B_ = []
        for x, a in c:
            tr = top - .0035 * (x / h) ** 2 - (drop_out if abs(x) > h * .86 else 0); ins = .0022; xm = (x0 + x1) / 2; T_.append(bm.verts.new(P(x + (ins if x < xm else -ins), a + (.006 if a < (a0 + a1 + sk) / 2 else -.006) * .6, tr))); B_.append(bm.verts.new(P(x, a, lo - (.012 if abs(x) > h * .86 else 0))))
        bm.faces.new(T_)
        for i in range(4): bm.faces.new((B_[i], B_[(i + 1) % 4], T_[(i + 1) % 4], T_[i]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update(); t = T_[0].link_faces[0]
        ft = [f for f in bm.faces if all(v in T_ for v in f.verts)][0]
        if ft.normal.dot(ft.calc_center_median() * 1) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        k.add(bm, 'Rubber', hard=30)
    for i in range(pitches):
        a = i * da
        for sg, sh in ((1, 0), (-1, .5)):
            b = a + sh * da; block(*(sorted((sg * h * .04, sg * h * .33))), b + .10 * da, b + .78 * da, sg * .22 * da); block(*(sorted((sg * h * .37, sg * h * .64))), b + .34 * da, b + 1.02 * da, sg * .18 * da); block(*(sorted((sg * h * .68, sg * h * .955))), b + .02 * da, b + .66 * da, sg * .10 * da, .009, R1 - .001)
            p0 = P(sg * h * .952, b + .10 * da, base - .004); r0, r1 = base - .050, base - .006                                                                     # side biter
            k.add(bm_hull([P(sg * (h * .955), b + .08 * da, r1), P(sg * (h * .955), b + .56 * da, r1), P(sg * h * 1.004, b + .14 * da, r0), P(sg * h * 1.004, b + .44 * da, r0), P(sg * h * .975, b + .10 * da, r1 - .004), P(sg * h * 1.012, b + .16 * da, r0 + .006), P(sg * h * .985, b + .54 * da, r1 - .004), P(sg * h * 1.012, b + .42 * da, r0 + .006)]), 'Rubber')
def wheel_truck(R1, W, Rr, n=6):
    k = Kit(); h = W / 2; tyre_at(k, R1, W, Rr); rim_barrel(k, W, Rr, 56); xo = h * .80; xh = h * .58
    for i in range(n):
        a = 2 * PI * i / n
        spoke(k, [(.075, a, xh + .002, .040, .040, .005), (.12, a, lerp(xh, xo, .28), .033, .038, .005), (.18, a, lerp(xh, xo, .72), .029, .032, .005), (Rr - .030, a, lerp(xh, xo, .98), .034, .026, .005), (Rr - .010, a, xo + .002, .044, .024, .004)], 'Rim')
        spoke(k, [(.12, a, lerp(xh, xo, .28) + .0012, .010, .004, .002), (.18, a, lerp(xh, xo, .72) + .0012, .009, .004, .002), (Rr - .030, a, lerp(xh, xo, .98) + .0012, .012, .004, .002)], 'DarkMetal')                    # machined pocket
        b = a + PI / n; spoke(k, [(Rr - .075, b, lerp(xh, xo, .70), .010, .016, .002), (Rr - .012, b, xo - .004, .020, .020, .003)], 'DarkMetal')
        M = Rm(b, 0, 0) @ T(xh - .002, 0, .0575); k.lathe('Trim', [(-.004, .0135), (.002, .0140)], M @ XM, 12); k.add(bm_cyl(.0105, .0095, .022, 6), 'Chrome', M @ XM); k.add(bm_cyl(.0075, .004, .006, 6), 'Chrome', M @ T(.022, 0, 0) @ XM)
    k.lathe('Rim', [(xh - .05, .088), (xh - .014, .090), (xh - .002, .084), (xh + .001, .040)], XM, 40); k.lathe('Trim', [(xh + .001, .040), (xh + .022, .038), (xh + .028, .032), (xh + .028, 0)], XM, 28); k.lathe('Chrome', [(xh + .0285, .022), (xh + .0305, .020), (xh + .0305, 0)], XM, 6)
    k.tube('Rubber', [(xo - .02, .03, Rr - .022), (xo + .010, .03, Rr - .032)], .0045, 6); disc_brake(k, h * .08, .115, Rr - .040, 14, 3, .034); return k

def check_sheet(name, objs, mode='views', w=700, h=860, scale=6.4):
    """One small image, two linked copies (orthographic, few samples).  views: front and rear three-quarter; open: front copy with hood up and bumpers off, rear copy with doors and boot open."""
    stage(); sc = bpy.context.scene; sc.cycles.samples = int(os.environ.get('SAMPLES', '12')); az, el = -.78, .30; d = V((math.cos(el) * math.sin(az), -math.cos(el) * math.cos(az), math.sin(el))); away = V((-d.x, -d.y, 0)).normalized(); sh = away * (scale * h / w * .47 / math.sin(el))
    ang = math.radians; sport = 'sport' in name
    rot = {'Hood': Rm(ang(-52), 0, 0), 'Trunk': Rm(ang(42), 0, 0) if sport else Rm(ang(-86), 0, 0), 'Door_FL': Rm(0, 0, ang(-58)), 'Door_RL': Rm(0, 0, ang(-58)), 'Door_FR': Rm(0, 0, ang(58)), 'Door_RR': Rm(0, 0, ang(58))}
    def mat(o, use): return o.matrix_world.copy() if not use else (mat(o.parent, use) @ (o.parent.matrix_world.inverted() @ o.matrix_world) if o.parent else o.matrix_world @ rot.get(o.name, Matrix.Identity(4)))
    M = T(sh) @ Rm(0, 0, PI); front_set = {'Hood'}; new = []
    for o in objs:
        if o.name.endswith('_L1') or o.type != 'MESH': o.hide_render = True; continue
        new.append((o, M @ mat(o, mode == 'open')))
    full = dict(rot)
    if mode == 'open': rot = {k: v for k, v in full.items() if k == 'Hood'}
    fr = [(o, mat(o, mode == 'open')) for o, _ in new if not (mode == 'open' and o.name.startswith('Bumper'))]
    for o, m in new + fr: c = o.copy(); sc.collection.objects.link(c); c.parent = None; c.matrix_world = m; c.hide_render = False
    for o, _ in new: o.hide_render = True
    q = (-d).to_track_quat('-Z', 'Y'); cd = bpy.data.cameras.new('cam'); cd.type = 'ORTHO'; cd.sensor_fit = 'HORIZONTAL'; cd.ortho_scale = scale; cd.clip_end = 400; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam)
    cam.location = sh * .5 + V((0, 0, .85)) + d * 60; cam.rotation_euler = q.to_euler(); sc.camera = cam; sc.render.resolution_x, sc.render.resolution_y = w, h; sc.render.filepath = os.path.join(PREV, name + '_' + mode + '.png'); bpy.ops.render.render(write_still=True); log('rendered', sc.render.filepath)
# ================================================================== supercar
SP = dict(yf=-1.33, yr=1.35, rf=.338, rr=.357, wf=.265, wr=.335, xf=.835, xr=.822)            # axles, tyre radii, widths, wheel centres
def sp_shape():
    plan = Plan([(0, -2.315), (.36, -2.285), (.64, -2.185), (.82, -2.01), (.915, -1.78), (.955, -1.55), (.972, -1.33), (.955, -1.05), (.922, -.72), (.905, -.25), (.915, .22), (.940, .50),
                 (.975, .80), (.998, 1.12), (1.002, 1.35), (.985, 1.70), (.925, 1.99), (.76, 2.165), (.42, 2.22), (0, 2.235)])
    rows = [
        dict(d={0: -.30, 3: -.22, 8: -.10, 14: -.15, 17: -.30, 19: -.35}, z={0: .115, 6: .12, 8: .112, 14: .14, 16: .20, 19: .26}),
        dict(d={0: .015, 2: .01, 4: -.02, 6: -.02, 8: -.002, 10: 0, 14: -.02, 16: -.03, 19: -.03}, z={0: .120, 4: .13, 6: .15, 8: .120, 11: .120, 14: .16, 15: .18, 16: .22, 17: .285, 18: .345, 19: .355}, h=.012),
        dict(d={0: .01, 4: .0, 6: 0, 8: .020, 11: .022, 14: 0, 16: .01, 19: .012}, z={0: .19, 4: .21, 6: .25, 8: .208, 11: .215, 14: .27, 16: .345, 17: .385, 19: .42}, h=.010),
        dict(d={0: -.022, 3: -.015, 6: 0, 7.4: -.02, 8.5: -.062, 9.5: -.078, 10.5: -.088, 11: -.10, 11.7: -.035, 12.2: -.008, 14: 0, 16: 0, 19: .005}, z={0: .30, 4: .33, 6: .38, 8: .315, 11: .35, 14: .40, 16: .48, 19: .50}),
        dict(d={0: -.022, 3: -.008, 6: .003, 8: .0, 9: -.004, 10: -.022, 10.6: -.045, 11: -.07, 11.7: -.025, 12.2: 0, 14: 0, 16: -.005, 19: 0}, z={0: .40, 3: .46, 6: .58, 8: .555, 11: .60, 12: .64, 14: .66, 16: .64, 19: .62}, h={0: .03, 5: .05, 7.5: .014, 10: .012, 11: .02, 13: .07, 15: .04, 17: .010, 19: .010}),
        dict(d={0: -.04, 4: -.02, 6: -.010, 8: -.040, 10: -.055, 11: -.06, 12.4: -.014, 13: -.012, 15: -.02, 16: -.05, 17: -.072, 19: -.078}, z={0: .44, 3: .525, 4: .60, 6: .69, 8: .67, 11: .71, 14: .77, 16: .74, 19: .71}),
        dict(d={0: -.066, 2: -.055, 4: -.035, 6: -.035, 8: -.032, 10: -.036, 12: -.034, 14: -.038, 16: -.02, 17: 0, 19: .012}, z={0: .452, 2: .488, 3: .555, 4: .655, 5: .724, 6: .758, 7: .748, 8: .742, 9: .758, 10: .785, 12: .838, 13: .862, 14: .868, 15: .872, 16: .885, 17: .905, 19: .915}, h={0: .008, 3: .012, 6: .03, 8: .011, 10: .011, 12: .016, 13: .03, 15: .02, 16: .010, 19: .008}),
        dict(d={0: -.17, 3: -.145, 4: -.14, 6: -.150, 8: -.12, 10: -.13, 12: -.16, 14: -.19, 16: -.17, 17: -.14, 19: -.13}, z={0: .500, 2: .545, 3: .632, 4: .742, 5: .806, 6: .832, 7: .806, 8: .782, 9: .792, 10: .818, 12: .895, 13: .925, 14: .93, 15: .92, 16: .905, 17: .895, 19: .89}, h={0: .06, 3: .05, 4: .03, 6: .03, 7.5: .05, 9: .08, 12: .09, 14: .10, 19: .09})]
    zc = Cv([(-2.15, .500), (-2.0, .552), (-1.7, .632), (-1.35, .692), (-1.0, .748), (-.5, .79), (0, .82), (1, .85), (1.6, .855), (2.0, .87), (2.11, .888)], .08)
    dA = Cv([(-2.3, 0), (-2.12, .004), (-1.9, .013), (-1.2, .020), (-.9, .016), (-.6, 0), (2.4, 0)], .05)
    wrap = Wrap(plan, rows, zc, lambda t, y: .45 * t**2.2 + .55 * t**6, tops=(.88, .70, .56, .30, 0), dome=lambda t, y: dA(y) * (1 - np.clip((t - .56) / .14, 0, 1)), hts={.56: lambda u: np.full(len(u), .012)})
    can = Canopy(zr=[(-1.20, .69), (-1.06, .785), (-.9, .865), (-.6, .985), (-.3, 1.085), (-.1, 1.137), (.1, 1.165), (.3, 1.168), (.6, 1.13), (1.0, 1.035), (1.5, .94), (1.9, .885), (2.1, .85)],
                 xr=[(-1.20, .72), (-1.06, .69), (-.6, .595), (-.3, .535), (0, .50), (.5, .485), (1.0, .49), (1.5, .54), (2.1, .62)],
                 zl=[(-1.20, .70), (-1.06, .785), (-.6, .935), (-.3, 1.025), (-.1, 1.075), (.1, 1.10), (.3, 1.105), (.6, 1.075), (1.0, .995), (1.5, .91), (1.9, .865), (2.1, .84)],
                 xb=[(-1.20, .74), (-1.06, .75), (-.5, .80), (0, .815), (.5, .775), (1, .71), (1.5, .67), (2.1, .67)],
                 zb=[(-1.20, .68), (-1.06, .775), (-.5, .808), (0, .824), (.5, .855), (1.0, .882), (1.5, .87), (1.9, .83), (2.1, .80)],
                 bow=[(-1.20, .34), (-1.06, .32), (-.5, .22), (-.1, .12), (.3, 0), (.6, -.0), (2.1, 0)], hold=[(-1.2, .012), (.2, .014), (.8, .018), (2.1, .03)], bulge=[(-1.2, .0), (-.5, .012), (2.1, .012)])
    return plan, wrap, can
def sp_cols(plan, dens=1.0):
    """Column positions along the wrap: denser on the nose / tail corners and the intake shoulder."""
    u = [0.0]
    while u[-1] < plan.L:
        x, y, nx, ny = plan.at(u[-1]); st = .073
        if y < -1.90 or y > 1.85: st = .050
        if .42 < y < .82 and nx > .7: st = .034
        u.append(u[-1] + st / dens)
    u = np.array(u); return u * plan.L / u[-1]

def sp_rowpts(wrap, plan, i, k):
    """Point of the wrap's control net at plan index i and (fractional) row k."""
    u = np.array([plan.of(i)]); x, y, nx, ny = plan.at(u); k0 = int(clamp(math.floor(k), 0, len(wrap.rows) - 2)); f = k - k0
    def q(r): d, z = wrap.fd[r](u), wrap.fz[r](u); return V((float(x[0] + nx[0] * d[0]), float(y[0] + ny[0] * d[0]), float(z[0])))
    return q(k0).lerp(q(k0 + 1), f)
class Cx: pass
DOOR_RIM = [(.0014, .0030, 'Paint', True), (.0018, .030, 'Trim', True), (-.030, .034, 'Paint', False), (-.030, .098, 'Paint', False)]
def sp_cut(cx):
    """All booleans on the body wrap and the canopy; fills cx.parts with skins."""
    plan, wrap, can, F, FC, P = cx.plan, cx.wrap, cx.can, cx.F, cx.FC, SP; S = cx.S = Skin(wrap.solid(sp_cols(plan)), F); C = cx.C = Skin(can.solid(np.linspace(can.c0, can.c1, 50)), FC); pt = cx.parts; B = pt['Body']
    Raf, Rar = P['rf'] + .040, P['rr'] + .042; cx.Raf, cx.Rar = Raf, Rar
    # cores behind the bumpers (seen through the intakes, and when a bumper is gone)
    for poly, d in (([(-3, -.5), (-1.60, -.5), (-1.66, .46), (-1.93, .50), (-2.2, .42), (-3, .42)], -.125), ([(3, .20), (1.78, .20), (1.78, .56), (1.95, .575), (3, .575)], -.12), ([(3, .60), (1.74, .60), (1.74, .884), (3, .884)], -.085)):
        c = keep_only(bool_bm(S.bm, cutter(poly, *((-.84, .84) if poly[0][1] != .60 else (-1.2, 1.2)), 'X'), 'INTERSECT', keep=False), ('Paint',))
        c = decim(c, .30); B.add(offset_skin(c, F, d), 'Trim'); c.free()
    for sg in (1, -1):
        for y, r, rc in ((P['yf'], P['rf'], Raf), (P['yr'], P['rr'], Rar)): S.sub(cutter([(y + rc * math.cos(a), r + rc * math.sin(a)) for a in lin(0, 2 * PI, 73)[:-1]], *((.50, 1.4) if sg > 0 else (-1.4, -.50)), 'X'))
    cx.duct = dens(rpoly([(.46, .345), (.58, .30), (.96, .38), (.96, .66), (.70, .712), (.50, .712)], [.02, .04, .02, .02, .06, .02]), .05)
    for sg in (1, -1): S.sub(cutter(cx.duct, *((.79, .928) if sg > 0 else (-.928, -.79)), 'X'))
    # headlights: slim outline between the shoulder crease and the fender crest
    HL = [(1.85, 6.08), (2.6, 6.05), (3.4, 6.06), (4.2, 6.12), (4.85, 6.30), (5.12, 6.47), (4.75, 6.60), (3.9, 6.66), (3.0, 6.70), (2.3, 6.70), (1.9, 6.52)]
    hp = [sp_rowpts(wrap, plan, i, k) for i, k in HL]; HD = cx.HD = V((.50, -.62, .60)).normalized(); M = frame_to(HD); I = M.inverted(); L = [I @ p for p in hp]; zc = sum(p.z for p in L) / len(L); poly = poly_smooth([(p.x, p.y) for p in L], 66)
    def hprism(g, sg):
        b = bm_prism(opoly(poly, g), zc - .28, zc + .5); b.transform(M)
        if sg < 0: b.transform(MIRX); bmesh.ops.reverse_faces(b, faces=b.faces)
        return paint_all(b, CUT)
    cx.hprism = hprism; cx.hl = []
    for sg in (1, -1): cx.hl.append(keep_only(bool_bm(S.bm, hprism(-.0012, sg), 'INTERSECT', keep=False), ('Paint',))); S.sub(hprism(.0012, sg))
    # rear: light blade, mesh openings, black panel
    blade = dens(rpoly([(-.60, .812), (.60, .812), (.838, .817), (.868, .800), (.878, .712), (.893, .700), (.905, .712), (.912, .80), (.906, .853), (.60, .861), (-.60, .861), (-.906, .853), (-.912, .80), (-.905, .712), (-.893, .700), (-.878, .712), (-.868, .800), (-.838, .817)], [0, 0, .010, .012, .004, .004, .004, .02, .012, 0, 0, .012, .02, .004, .004, .004, .012, .010])); cx.blade = blade; cx.blade_l = S.panel(blade, 1.70, 3, 'Y', .001)
    cx.mesh_o = [dens(rpoly([(s * .205, .655), (s * .835, .664), (s * .862, .72), (s * .848, .786), (s * .205, .782)], .022)) for s in (1, -1)]
    for q in cx.mesh_o: S.sub(cutter(q, 1.80, 3, 'Y'))
    panel_o = dens(rpoly([(-.918, .642), (0, .636), (.918, .642), (.927, .80), (.914, .878), (0, .882), (-.914, .878), (-.927, .80)], [.02, 0, .02, 0, .02, 0, .02, 0])); cx.band = S.panel(panel_o, 1.72, 3, 'Y', .0022); cx.panel_o = panel_o
    # bumper openings
    cx.fo_side = dens(rpoly([(.455, .170), (.80, .180), (.878, .285), (.838, .418), (.715, .430), (.535, .30)], [.02, .03, .03, .03, .05, .03])); cx.fo_mid = dens(rpoly([(-.405, .168), (.405, .168), (.335, .322), (-.335, .322)], .03)); cx.fo_up = dens(rpoly([(-.53, .424), (0, .394), (.53, .424), (.575, .458), (0, .424), (-.575, .458)], [.010, 0, .010, .010, 0, .010])); mirp = lambda q: [(-x, z) for x, z in q][::-1]; cx.mirp = mirp
    for q in (cx.fo_side, mirp(cx.fo_side), cx.fo_mid, cx.fo_up): S.sub(cutter(q, -3, -1.45, 'Y'))
    cx.louv = dens(rpoly([(.712, -1.52), (.795, -1.49), (.812, -1.20), (.742, -1.185)], .02))
    for q in (cx.louv, [(-x, y) for x, y in cx.louv][::-1]): S.sub(cutter(q, .55, 1.3, 'Z'))
    cx.exh = dens(rpoly([(-.30, .428), (.30, .428), (.345, .592), (-.345, .592)], .03)); S.sub(cutter(cx.exh, 1.85, 3, 'Y'))
    cx.rv = dens(rpoly([(.60, .425), (.845, .445), (.885, .52), (.85, .58), (.645, .56)], [.02, .03, .03, .03, .03]))
    for q in (cx.rv, mirp(cx.rv)): S.sub(cutter(q, 1.75, 3, 'Y'))
    # bumpers
    us = np.linspace(0, plan.of(3.1), 22); r6 = [sp_rowpts(wrap, plan, float(np.interp(u, plan.ui, np.arange(plan.k))), 6) for u in us]
    bf = [(-3, -.5), (-1.25, -.5), (-1.25, .50), (-1.62, .515), (-1.80, .535), (-1.93, .545)] + [(p.y, p.z - .006) for p in r6[::-1]] + [(-3, .445)]; cx.bumper_f = S.panel(bf, -1.3, 1.3, 'X')
    br = dens([(3, -.5), (1.30, -.5), (1.30, .30), (1.60, .52), (1.74, .60), (1.90, .617), (2.3, .612), (3, .612)], .2); cx.bumper_r = S.panel(br, -1.3, 1.3, 'X')
    # hood with vents, frunk cover
    arc = [(x, -1.135 + .26 * (x / .63)**2) for x in lin(.63, -.63, 15)]; hood_p = dens([(-.605, -2.6), (.605, -2.6), (.612, -2.02), (.655, -1.5)] + arc + [(-.655, -1.5), (-.612, -2.02)], .08); cx.hood_p = hood_p
    cx.vent = dens(rpoly([(.20, -1.66), (.40, -1.60), (.475, -1.30), (.235, -1.36)], .03)); cx.tub = rpoly([(-.40, -1.93), (.40, -1.93), (.44, -1.22), (-.44, -1.22)], .05)
    small = opoly(hood_p, -.028); cov = bool_bm(S.bm, cutter(small, .3, 1.5, 'Z'), 'INTERSECT', keep=False); cov2 = bool_bm(cov, cutter(cx.tub, .0, 1.5, 'Z'), 'DIFFERENCE', keep=False); cov.free(); cx.cover = keep_only(cov2, ('Paint',))
    hb = bool_bm(S.bm, cutter(opoly(hood_p, -GAP), .3, 1.5, 'Z'), 'INTERSECT', keep=False); S.sub(cutter(opoly(hood_p, GAP), .3, 1.5, 'Z'))
    for q in (cx.vent, [(-x, y) for x, y in cx.vent][::-1]): h2 = bool_bm(hb, cutter(q, .3, 1.5, 'Z'), 'DIFFERENCE', keep=False); hb.free(); hb = h2
    cx.hood = keep_only(hb, ('Paint',))
    cowl = [(.645, -.86)] + [(x, -1.135 + .26 * (x / .63)**2 + .0) for x in lin(.645, -.645, 15)] + [(-.645, -.86), (-.645, -.5), (.645, -.5)]; cx.cowl_p = dens(cowl[1:-2] + cowl[-2:], .1); cx.cowl = S.panel(cx.cowl_p, .5, 1.5, 'Z', .0)
    # cabin and engine-bay openings, fuel door, doors
    cb = [(float(can.xb(c)) - .028, float(c + can.bow(c) * (can.xr(c) / .72)**2)) for c in lin(-1.0, .60, 26)]; fr = [(float(p.x), float(p.y)) for p in [can.pt(-1.0, t) for t in lin(0, .96, 9)]]; hp_ = [(x, y + .03) for x, y in fr] + [p for p in cb if p[1] > fr[-1][1] + .05] + [(.70, .62)]
    cab = hp_ + [(-x, y) for x, y in hp_[::-1][:-1]]; S.sub(cutter(cab, .165, 2, 'Z')); S.sub(cutter([(-.50, .66), (.50, .66), (.46, 1.92), (-.46, 1.92)], .22, 2, 'Z'))
    cx.door_p = door_p = dens(rpoly([(-.715, .232), (.235, .232), (.335, .40), (.415, .62), (.455, 1.1), (-.735, 1.1), (-.755, .66), (-.735, .42)], [.05, .05, .12, .10, 0, 0, .12, .12]), .06)
    inn = opoly(door_p, -.036); cx.door_in = [keep_only(bool_bm(S.bm, cutter(inn, *((.45, 1.4) if sg > 0 else (-1.4, -.45)), 'X'), 'INTERSECT', keep=False), ('Paint',)) for sg in (1, -1)]
    cx.doors = S.panel(door_p, .45, 1.4, 'X', both=True)
    fuel = [(1.02 + .075 * math.cos(a), .815 + .058 * math.sin(a)) for a in lin(0, 2 * PI, 33)[:-1]]; cx.fuel = keep_only(bool_bm(S.bm, cutter(opoly(fuel, -.0022), -1.4, -.5, 'X'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(fuel, .0022), -1.4, -.5, 'X'))
    # canopy
    def cpoly(q): a = [can.pt(c, t) for c, t in q]; a = [(p.x, p.y) for p in a]; return a + [(-x, y) for x, y in a[::-1]]
    cx.ws = cpoly([(-1.046, t) for t in lin(.0, .90, 10)] + [(-1.03, .925)] + [(c, .93) for c in lin(-.98, -.17, 12)] + [(-.13, .915)] + [(-.112, t) for t in lin(.88, 0, 8)])
    cx.rg = cpoly([(.505, t) for t in lin(0, .84, 7)] + [(.52, .87)] + [(c, .87) for c in lin(.56, .78, 5)] + [(.80, .85)] + [(.81, t) for t in lin(.80, 0, 7)])
    sw = [can.pt(c, 1.085) for c in lin(-.90, .33, 19)] + [can.pt(.365, 1.14), can.pt(.455, 2.14)] + [can.pt(c, 2.14) for c in lin(.40, -.88, 15)]; cx.sw = [(p.y, p.z) for p in sw]
    def frit(poly, w, *a): q = keep_only(bool_bm(C.bm, cutter(opoly(poly, -.002), *a), 'INTERSECT', keep=False), ('Paint', CUT)); r = bool_bm(q, cutter(opoly(poly, -w), *a), 'DIFFERENCE', keep=False); q.free(); return keep_only(r, ('Paint',))
    cx.frit_w = frit(cx.ws, .042, .5, 2, 'Z'); cx.frit_r = frit(cx.rg, .035, .4, 2, 'Z'); cx.frit_s = [frit(cx.sw, .022, *((.2, 1.4) if s > 0 else (-1.4, -.2)), 'X') for s in (1, -1)]
    cx.wind = C.panel(cx.ws, .5, 2, 'Z', .0022); cx.roof_p = cpoly([(-.088, t) for t in lin(0, .9, 8)] + [(-.07, .93)] + [(c, .93) for c in lin(0, .40, 8)] + [(.455, .92)] + [(.475, t) for t in lin(.88, 0, 7)]); cx.roof = C.panel(cx.roof_p, .5, 2, 'Z', .0022)
    cx.rglass = C.panel(cx.rg, .4, 2, 'Z', .0022)
    cx.tk = cpoly([(.835, t) for t in lin(0, .84, 7)] + [(.85, .87)] + [(c, .87) for c in lin(.92, 1.84, 12)] + [(1.90, .84)] + [(1.925, t) for t in lin(.80, 0, 7)]); cx.tki = dens(rpoly([(p.x, p.y) for p in [can.pt(.895, .74), can.pt(1.2, .755), can.pt(1.5, .765), can.pt(1.865, .77)]] + [(-p.x, p.y) for p in [can.pt(1.865, .77), can.pt(1.5, .765), can.pt(1.2, .755), can.pt(.895, .74)]], [.05, 0, 0, .05, .05, 0, 0, .05]), .06)
    tb = bool_bm(C.bm, cutter(opoly(cx.tk, -.003), .4, 2, 'Z'), 'INTERSECT', keep=False); t2 = bool_bm(tb, cutter(cx.tki, .4, 2, 'Z'), 'DIFFERENCE', keep=False); tb.free(); cx.trunk = keep_only(t2, ('Paint',)); C.sub(cutter(opoly(cx.tk, .003), .4, 2, 'Z'))
    cx.side = C.panel(cx.sw, .2, 1.4, 'X', .0022, both=True); cx.rest = C.skin(); log('cuts done')

def sp_skins(cx):
    P, F, FC, pt = SP, cx.F, cx.FC, cx.parts; B = pt['Body']; Raf, Rar = cx.Raf, cx.Rar; mirp = cx.mirp
    def is_arch(p): return any(abs(math.hypot(p.y - y, p.z - r) - rc) < .006 and abs(p.x) > .6 and p.z > .1 for y, r, rc in ((P['yf'], P['rf'], Raf), (P['yr'], P['rr'], Rar)))
    RIM['vent'] = [(.0016, .004, 'Paint', True), (.0024, .075, 'Trim', True)]; RIM['bdoor'] = RIM['door']; RIM['carb'] = [(.0010, .003, 'Trim', True), (.0016, .04, 'Trim', True)]
    def rule_body(p, n, o):
        if is_arch(p): return 'arch'
        if p.z < .17: return None
        if near_poly(cx.louv, (abs(p.x), p.y), .006) and p.z > .6: return 'hv'
        if .42 < p.y < .99 and abs(p.x) > .72 and .25 < p.z < .74: return 'gap'
        if -.80 < p.y < .42 and abs(p.x) > .6 and p.z < .83: return 'door'
        if abs(p.x) < .67 and -2.25 < p.y < -.8 and p.z > .42: return 'lid'
        if abs(p.x) < .52 and .6 < p.y < 1.95 and p.z > .7: return None
        return 'gap'
    RIM['hv'] = [(.0016, .003, 'Paint', True), (.0024, .040, 'Trim', True)]
    sk = cx.S.skin(('Paint', 'Trim')); low_band(sk, .196, lambda c: -1.0 < c.y < 1.1 and abs(c.x) > .7); set_cn(sk, F, ('Paint', 'Carbon')); rim(sk, F, rule_body, RIM); B.add(sk)
    set_cn(cx.cowl, F); rim(cx.cowl, F, lambda p, n, o: 'carb', RIM); paint_all(cx.cowl, 'Trim'); B.add(cx.cowl)
    set_cn(cx.fuel, F); rim(cx.fuel, F, lambda p, n, o: 'gap', RIM); B.add(cx.fuel)
    # doors
    for nm, bm, inn in (('Door_FL', cx.doors[0], cx.door_in[0]), ('Door_FR', cx.doors[1], cx.door_in[1])):
        set_cn(bm, F); RIM['dr'] = DOOR_RIM; rim(bm, F, lambda p, n, o: 'dr', RIM); pt[nm].add(bm); inn = decim(inn, .30); pt[nm].add(offset_skin(inn, F, -.098, True), 'Leather')
    # hood
    vents = (cx.vent, [(-x, y) for x, y in cx.vent]); RIM['hv'] = [(.0016, .003, 'Paint', True), (.0024, .040, 'Trim', True)]
    h_in = cx.hood.copy(); set_cn(cx.hood, F); rim(cx.hood, F, lambda p, n, o: 'hv' if any(near_poly(v, (p.x, p.y), .006) for v in vents) else 'gap', RIM); pt['Hood'].add(cx.hood)
    h_in = decim(h_in, .30); pt['Hood'].add(offset_skin(h_in, F, -.024, True), 'Trim'); h_in.free()
    # frunk
    RIM['tub'] = [(.002, .006, 'Trim', True), (.004, .05, 'Trim', False, (0, 0, -1)), (.004, .34, 'Fabric', False, (0, 0, -1))]; set_cn(cx.cover, F); rim(cx.cover, F, lambda p, n, o: 'tub' if near_poly(cx.tub, (p.x, p.y), .01) else None, RIM)
    for v in cx.cover.verts: v.co = v.co + V((0, .004, -.052))
    for f in cx.cover.faces:
        if f.material_index == MI('Paint'): f.material_index = MI('Trim')
    B.add(cx.cover); B.add(paint_all(bm_flat(cx.tub, .27), 'Fabric'))
    # bumpers
    ops_f = (cx.fo_side, mirp(cx.fo_side), cx.fo_mid, cx.fo_up); ops_r = (cx.rv, mirp(cx.rv), cx.exh)
    for nm, bm, ops in (('Bumper_F', cx.bumper_f, ops_f), ('Bumper_R', cx.bumper_r, ops_r)):
        b_in = bm.copy(); set_cn(bm, F)
        if nm == 'Bumper_R':                                                                   # carbon lower valance
            bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=(0, 0, .392), plane_no=(0, 0, 1), dist=1e-5); set_cn(bm, F)
            for f in bm.faces:
                c = f.calc_center_median()
                if c.z < .392 and c.y > 1.5: f.material_index = MI('Carbon')
        else: low_band(bm, .160, lambda c: True); set_cn(bm, F)
        rim(bm, F, lambda p, n, o, ops=ops: 'arch' if is_arch(p) else ('vent' if any(near_poly(q, (p.x, p.z), .006) for q in ops) else (None if p.z < .13 else 'gap')), RIM); pt[nm].add(bm)
        b_in = decim(b_in, .30); pt[nm].add(offset_skin(b_in, F, -.020, True), 'Trim'); b_in.free()
    # canopy pieces
    for k, bm, mat, frit in ((pt['Glass_Windshield'], cx.wind, 'Glass', [cx.frit_w]), (pt['Glass_Rear'], cx.rglass, 'Glass', [cx.frit_r]), (pt['Glass_FL'], cx.side[0], 'Glass', [cx.frit_s[0]]), (pt['Glass_FR'], cx.side[1], 'Glass', [cx.frit_s[1]])):
        k.add(paint_all(bm, mat), None, nf=FC)
        for f in frit: k.add(paint_all(offset_skin(f, FC, .0011), 'Trim'), None, nf=FC); k.add(paint_all(offset_skin(f, FC, -.004, True), 'Trim')); f.free()
    RIM['roof'] = [(.0008, .002, 'Trim', True), (.001, .012, 'Trim', True)]
    for k, bm, mat in ((B, cx.roof, 'Carbon'), (pt['Trunk'], cx.trunk, 'Paint')):
        inn = bm.copy(); set_cn(bm, FC); paint_all(bm, mat); RIM['tk'] = [(.0012, .003, mat, True), (.0016, .024, 'Trim', True)]; rim(bm, FC, lambda p, n, o: 'tk', RIM); k.add(bm); k.add(offset_skin(inn, FC, -.022, True), 'Fabric' if mat == 'Carbon' else 'Trim'); inn.free()
    rest = cx.rest; bmesh.ops.bisect_plane(rest, geom=list(rest.verts) + list(rest.edges) + list(rest.faces), plane_co=(0, .425, 1.0), plane_no=(0, 1, .36), dist=1e-5)
    for f in rest.faces: c = f.calc_center_median(); f.material_index = MI('Trim' if (c.y - .425) + (c.z - 1.0) * .36 < 0 else 'Paint')
    inn = rest.copy(); set_cn(rest, FC); RIM['pil'] = [(.0008, .002, 'Trim', True), (.0012, .020, 'Trim', True)]; rim(rest, FC, lambda p, n, o: 'pil' if p.z > .80 else None, RIM); B.add(rest)
    B.add(offset_skin(inn, FC, -.020, True), 'Interior'); inn.free(); log('skins done', B.tris)
def low_band(bm, z, test, mat='Carbon'):
    pi = MI('Paint'); fs = [f for f in bm.faces if f.material_index == pi and min(v.co.z for v in f.verts) < z < max(v.co.z for v in f.verts) and test(f.calc_center_median())]
    bmesh.ops.bisect_plane(bm, geom=fs + list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}), plane_co=(0, 0, z), plane_no=(0, 0, 1), dist=1e-5)
    for f in bm.faces:
        c = f.calc_center_median()
        if f.material_index == pi and c.z < z and test(c): f.material_index = MI(mat)
def bm_flat(poly, z, up=True):
    bm = bmesh.new(); f = bm.faces.new([bm.verts.new((x, y, z)) for x, y in poly]); f.normal_update()
    if (f.normal.z > 0) != up: f.normal_flip()
    return bm

def sp_front(cx):
    F, plan, wrap, pt, P = cx.F, cx.plan, cx.wrap, cx.parts, SP; B, BF, H = pt['Body'], pt['Bumper_F'], pt['Hood']
    front = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] + V((0, d, 0)))(F.ray((x, -6, z), (0, 1, 0)))
    # ---- headlights: housing, chrome bezel, two projectors, light guide, indicator, clear lens
    for lens, sg in zip(cx.hl, (1, -1)):
        D = V((-cx.HD.x * sg, -cx.HD.y, -cx.HD.z)); hous = pocket(decim(lens, .5), D, .060, .90, 'Trim'); B.add(hous, None, None, False, 30)
        set_cn(lens, F); paint_all(lens, 'Lens'); lens_rim = lens.copy(); B.add(lens)
        RIM['ht'] = [(0, .004, 'Trim', False), (-.010, .006, 'Trim', False)]
    def hp(i, k, d): p = sp_rowpts(wrap, plan, i, k); q, n = (lambda r: r)((F.bvh.find_nearest(p)[0], F(p))); return q - n * d, n
    for i, r in ((2.55, .030), (3.12, .028)):
        p, n = hp(i, 6.36, .040); lamp(B, p, (.16, -.97, .17), r, .05); B.add(bmesh_ring(r * 1.02, r * 1.28, 28), 'Trim', T(p + V((0, .004, 0))) @ align((.16, -.97, .17)), True); B.add(bm_torus(r * 1.16, .0025, 30, 6), 'Chrome', T(p) @ align((.16, -.97, .17)), True)
        mirror_last(B, lambda: lamp(B, (-p.x, p.y, p.z), (-.16, -.97, .17), r, .05))
    up = [hp(i, 6.615, .010) for i in lin(1.98, 4.86, 26)]; lo = [hp(i, 6.16, .011) for i in lin(3.55, 4.75, 12)]
    for path, w in ((up, .0085), (lo, .006)):
        rows = [[p - n.cross((path[min(j + 1, len(path) - 1)][0] - path[max(j - 1, 0)][0]).normalized()) * s * w - n * e for s, e in ((-1, .008), (-.8, 0), (.8, 0), (1, .008))] for j, (p, n) in enumerate(path)]; B.add(orient_up(bm_sheet(rows), path[len(path) // 2][1]), 'DRL', None, True)
    for j, i in enumerate(lin(3.62, 4.5, 9)): p, n = hp(i, 6.40, .020); B.add(bm_box(.030, .012, .010, .003), 'Signal' if j % 2 else 'Reflector', stick(p, n), True)                     # indicator modules
    rows = [[hp(i, k, .030)[0] for k in (6.22, 6.34, 6.5, 6.58)] for i in lin(2.05, 4.6, 14)]; B.add(orient_up(bm_sheet(rows), cx.HD), 'DarkMetal', None, True)                                # inner carrier
    # ---- intakes
    surf = lambda d: (lambda x, z: front(x, z, d))
    grille(BF, 'Mesh', cx.fo_side, surf(.062), (.25, -1, 0), .023, .0026, .010, sym=True); grille(BF, 'Mesh', cx.fo_mid, surf(.058), (0, -1, 0), .023, .0026, .010)
    for zz, x0, x1, dd in ((.245, .585, .852, .016), (.318, .625, .862, .016)):                                                                                                       # carbon blades across the side intakes
        rows = []
        for x in lin(x0, x1, 9): a, b = front(x, zz, dd), front(x, zz + .004, dd + .055); rows.append([b + V((0, 0, .006)), a + V((0, 0, .004)), a + V((0, 0, -.004)), b + V((0, 0, -.006))])
        BF.add(bm_rings(rows), 'Carbon', None, True, 30)
    ux = lambda x: float(np.interp(x, plan.x[:3000], plan.u[:3000])); pl = []                                                                                                        # running light on the outer edge of the intake
    for x, z in [(.822, .195), (.850, .232), (.879, .272), (.884, .290), (.874, .325), (.860, .370), (.848, .408)]:
        u = ux(x + .006); a, b, nx, ny = [float(q) for q in plan.at(u)]; pl.append(F.ray((a + nx * .5, b + ny * .5, z), (-nx, -ny, 0)))
    rows = [[p + n * e - n.cross((pl[min(j + 1, len(pl) - 1)][0] - pl[max(j - 1, 0)][0]).normalized()) * w for w, e in ((-.0055, -.001), (-.0045, .0025), (.0045, .0025), (.0055, -.001))] for j, (p, n) in enumerate(pl)]; BF.add(orient_up(bm_sheet(rows), (.6, -1, 0)), 'DRL', None, True)
    for x in (-.28, -.20, .20, .28): a = front(x, .245, .03); BF.box('Trim', (.006, .04, .15), a, .002)
    BF.add(paint_all(poly_wall(cx.fo_up, lambda x, z: front(x, z, .055), (0, -1, 0)), 'Trim')); grille(BF, 'Mesh', cx.fo_up, surf(.040), (0, -1, 0), .020, .0024, .008)
    for t in lin(.06, .94, 8):                                                                                                                                                         # fender louvres
        X_ = lambda s_: lerp(lerp(.712, .742, t), lerp(.795, .812, t), s_); Y_ = lambda s_: lerp(lerp(-1.52, -1.185, t), lerp(-1.49, -1.20, t), s_); tp = lambda x, y, d: F.ray((x, y, 4), (0, 0, -1))[0] - V((0, 0, d))
        B.add(orient_out(bm_rings([[tp(X_(s_), Y_(s_) - .008, .020), tp(X_(s_), Y_(s_) + .024, .002), tp(X_(s_), Y_(s_) + .024, .006), tp(X_(s_), Y_(s_) - .008, .024)] for s_ in lin(.02, .98, 4)])), 'Trim', None, True, 30)
    B.add(orient_up(bm_sheet([[F.ray((lerp(lerp(.712, .742, t), lerp(.795, .812, t), s_), lerp(lerp(-1.52, -1.185, t), lerp(-1.49, -1.20, t), s_), 4), (0, 0, -1))[0] - V((0, 0, .042)) for s_ in (-.1, .5, 1.1)] for t in lin(-.04, 1.04, 6)])), 'Trim', None, True)
    # splitter
    us = np.linspace(0, plan.of(4.35), 40); x, y, nx, ny = plan.at(us); rows = []
    for i in range(len(us)):
        e = sstep(plan.of(4.35), plan.of(3.6), us[i]); q = lambda d, z: V((max(0, x[i] + nx[i] * d) if i else 0, y[i] + ny[i] * d, z)); out = lerp(.0, .042, e)
        rows.append([q(-.10, .106), q(out - .012, .106), q(out, .100), q(out, .094), q(out - .012, .090), q(-.16, .090)])
    BF.add(orient_out(bm_rings(rows, False, True)), 'Carbon', None, True, 35)
    for sx in (.36, .60): a = front(sx, .15, .0); BF.hull('Carbon', [(sx + dx, a.y + dy, z) for dx in (-.004, .004) for dy, z in ((-.035, .10), (.04, .10), (.04, .19), (.005, .19))], 0, True)                # splitter stays
    BF.add(orient_out(bm_rings([[V((xx + dx, yy, zz)) for dx, zz in ((-.003, .10), (.003, .10), (.003, zt_), (-.003, zt_))] for xx, yy, zt_ in ((.868, -2.03, .112), (.905, -1.94, .140), (.932, -1.85, .172), (.946, -1.765, .190))])), 'Carbon', None, True, 30)                                                             # end fences
    # plate, badge, sensors, tow cover
    y0 = front(0, .24).y - .030; BF.box('Trim', (.325, .012, .172), (0, y0 + .012, .262), .004, (-.10, 0, 0)); c = Rm(-.10, 0, 0)
    BF.add(bm_quad([(-.1525, -.0065, -.0762), (.1525, -.0065, -.0762), (.1525, -.0065, .0762), (-.1525, -.0065, .0762)], True), 'Plate', T(0, y0 + .012, .262) @ c); [BF.box('Trim', (.03, .06, .03), (sx, y0 + .04, .262)) for sx in (-.1, .1)]
    for sx in (-.135, .135): BF.bolts('Chrome', [(sx, y0 + .0045, .325)], (0, -1, 0), .005, .004)
    for sx, sz in ((.22, .365), (.47, .385), (.69, .468)):
        for s in (1, -1): p, n = F.ray((s * sx, -6, sz), (0, 1, 0)); BF.add(bmesh_disc(.0115, 16), 'Trim', T(p + n * .0008) @ align(n)); BF.add(bmesh_disc(.0085, 14), 'Paint', T(p + n * .0014) @ align(n))
    seam(BF, 'Trim', [F.ray((.33 + .026 * math.cos(a), -6, .352 + .026 * math.sin(a)), (0, 1, 0)) for a in lin(0, 2 * PI, 25)[:-1]], .0025, .0006, False, True)
    p, n = F.ray((0, -2.165, 3), (0, 0, -1)); badge(H, p, n, .040)
    # hood vents: backing + louvres; latch, struts
    top = lambda x, y, d=0: (lambda h: h[0] - V((0, 0, d)))(F.ray((x, y, 4), (0, 0, -1)))
    cen = [sum(v[i] for v in cx.vent) / len(cx.vent) for i in (0, 1)]; H.add(orient_up(bm_sheet([[top(lerp(lerp(.20, .235, t), lerp(.40, .475, t), s), lerp(lerp(-1.66, -1.36, t), lerp(-1.60, -1.30, t), s), .040) for s in lin(-.05, 1.05, 5)] for t in lin(-.05, 1.05, 5)])), 'Trim', None, True); H.add(orient_up(bm_sheet([[top(lerp(lerp(.20, .235, t), lerp(.40, .475, t), s), lerp(lerp(-1.66, -1.36, t), lerp(-1.60, -1.30, t), s), .0415) for s in lin(-.05, 1.05, 5)] for t in lin(-.05, 1.05, 5)]), (0, 0, -1)), 'Trim', None, True)
    for t in (.14, .36, .58, .80):
        rows = []
        for s in lin(.03, .97, 6): X_ = lerp(lerp(.20, .235, t), lerp(.40, .475, t), s); Y_ = lerp(lerp(-1.66, -1.36, t), lerp(-1.60, -1.30, t), s); a = top(X_, Y_, .030); b = top(X_, Y_ + .052, .003); rows.append([a, b, b + V((0, .002, -.004)), a + V((0, .002, -.004))])
        H.add(orient_out(bm_rings(rows)), 'Carbon', None, True, 30)
    B.box('DarkMetal', (.10, .03, .03), (0, -2.03, .49), .006); H.tube('Metal', [(-.03, -2.02, .512), (-.03, -2.02, .49), (.03, -2.02, .49), (.03, -2.02, .512)], .005, 6)
    # wipers + cowl vents
    def ws(c, t, d): q = cx.can.pt(c, abs(t)); q = V((math.copysign(q.x, t) if t else 0, q.y, q.z)); p = cx.FC.bvh.find_nearest(q)[0]; n = cx.FC(p); return p + n * d, n
    for t0, c0, t1, c1, piv in ((.62, -.985, -.10, -.955, (.42, -.965)), (-.02, -.985, -.70, -.93, (-.16, -1.075))):
        a = [ws(lerp(c0, c1, s), lerp(t0, t1, s), .013) for s in lin(0, 1, 13)]; B.add(bm_sweep([p for p, n in a], [(.005, -.010), (.0035, .006), (-.0035, .006), (-.005, -.010)], True, (0, -.5, .8)), 'Rubber'); B.add(bm_sweep([p + n * .010 for p, n in a], [(.006, 0), (0, .005), (-.006, 0), (0, -.004)], True, (0, -.5, .8)), 'Trim')
        m = a[6]; pv = top(piv[0], piv[1], -.012); B.tube('Trim', [pv, pv.lerp(m[0] + m[1] * .02, .5) + V((0, 0, .012)), m[0] + m[1] * .016], [.010, .008, .006], 8); B.cyl('Trim', pv - V((0, 0, .02)), pv + V((0, 0, .012)), .014, seg=14)
    for x0, x1 in ((-.40, -.18), (.16, .38)):
        for j in range(4): a = top(x0, -1.135 + .26 * (x0 / .63)**2 + .035 + j * .013, -.001); b = top(x1, -1.135 + .26 * (x1 / .63)**2 + .035 + j * .013, -.001); B.sweep('DarkMetal', [a, b], [(-.003, 0), (0, .003), (.003, 0)], (0, 0, 1))
def bmesh_ring(r0, r1, seg=24):
    bm = bmesh.new(); a = [bm.verts.new((r0 * math.cos(2 * PI * k / seg), r0 * math.sin(2 * PI * k / seg), 0)) for k in range(seg)]; b = [bm.verts.new((r1 * math.cos(2 * PI * k / seg), r1 * math.sin(2 * PI * k / seg), 0)) for k in range(seg)]
    for k in range(seg): bm.faces.new((a[k], b[k], b[(k + 1) % seg], a[(k + 1) % seg]))
    return bm
def bm_quad(pts, uv=False):
    bm = bmesh.new(); f = bm.faces.new([bm.verts.new(p) for p in pts])
    if uv:
        l = bm.loops.layers.uv.new('UVMap')
        for lp, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): lp[l].uv = c
    return bm
def bm_sheet(rows):
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rows]
    for i in range(len(vs) - 1):
        for j in range(len(vs[0]) - 1): bm.faces.new((vs[i][j], vs[i][j + 1], vs[i + 1][j + 1], vs[i + 1][j]))
    bm.normal_update(); return bm
def orient_up(bm, d=(0, 0, 1)):
    bm.normal_update(); d = V(d)
    if sum(f.normal.dot(d) * f.calc_area() for f in bm.faces) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm
def orient_out(bm): bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm
def mirror_last(k, fn): fn()
def badge(k, p, n, r):
    """Plain invented badge: a six-sided shield with a single bar."""
    p, n = V(p), V(n).normalized(); M = stick(p + n * .0005, n); h = [(r * math.sin(a), r * 1.12 * math.cos(a)) for a in [PI * j / 3 for j in range(6)]]
    k.add(bm_prism(h, 0, .004, .0012), 'Chrome', M); k.add(bm_prism([(x * .84, y * .84) for x, y in h], .003, .0048), 'Trim', M); [k.add(bm_prism([(x - r * .085, -r * .50), (x + r * .085, -r * .50), (x + r * .085, r * .50), (x - r * .085, r * .50)], .004, .0062, .0008), 'Chrome', M) for x in (-r * .26, r * .26)]

def bm_wing(secs, n=8, te=.02):
    """Skin of a wing: secs = [(leading point, trailing point, thickness, normal)]."""
    rings = []
    for a, b, th, nrm in secs:
        a, b, nrm = V(a), V(b), V(nrm).normalized(); up, dn = [], []
        for i in range(n + 1):
            t = .5 - .5 * math.cos(PI * i / n); y = 5 * (.2969 * math.sqrt(t) - .126 * t - .3516 * t**2 + .2843 * t**3 - .1015 * t**4) * th * .5 / .5 + te * .5 * t * th; p = a.lerp(b, t); cam = -.25 * th * math.sin(PI * t); up.append(p + nrm * (y * .55 + cam)); dn.append(p + nrm * (-y + cam))
        rings.append(up + dn[::-1][:-1])
    return bm_rings(rings)
def wrap_path(cx, z, u0, u1, n, d=0.0):
    out = []
    for u in lin(u0, u1, n):
        x, y, nx, ny = [float(q) for q in cx.plan.at(u)]; p, nn = cx.F.ray((x + nx * .6, y + ny * .6, z(u) if callable(z) else z), (-nx, -ny, 0))
        if p is not None: out.append((p - V((nx, ny, 0)) * d, nn))
    return out
def sp_rear(cx):
    F, plan, pt = cx.F, cx.plan, cx.parts; B, BR = pt['Body'], pt['Bumper_R']; rear = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] - V((0, d, 0)))(F.ray((x, 6, z), (0, -1, 0)))
    # ---- light blade: deep housing, two light guides, segmented core, clear lens, gloss-black surround
    B.add(pocket(decim(cx.blade_l, .6), (0, -1, 0), .040, 1.0, 'Trim'), None, None, False, 30); lens = cx.blade_l; set_cn(lens, F); B.add(paint_all(lens, 'Lens'))
    set_cn(cx.band, F); RIM['band'] = [(.0008, .002, 'Trim', True), (.0012, .045, 'Trim', True)]; rim(cx.band, F, lambda p, n, o: 'band', RIM); paint_all(cx.band, 'Trim'); B.add(cx.band)
    def guide(mat, pts, w, d, crown=.003):
        P = []
        for x, z in pts:
            h = F.ray((x, 6, z), (0, -1, 0)); P.append((h[0] - V((0, d, 0)), h[1]))
        rows = []
        for i, (p, n) in enumerate(P):
            t = (P[min(i + 1, len(P) - 1)][0] - P[max(i - 1, 0)][0]).normalized(); sd = n.cross(t).normalized() * w; rows.append([p + sd - n * .010, p + sd, p + n * crown, p - sd, p - sd - n * .010])
        B.add(orient_up(bm_sheet(rows), (.2, 1, 0)), mat, None, True)
    guide('Taillight', [(x, .8505) for x in lin(0, .84, 26)] + [(.868, .847), (.888, .836), (.8985, .815), (.900, .79), (.897, .75), (.8925, .712)], .0036, .007)
    guide('Taillight', [(x, .8245) for x in lin(0, .82, 26)] + [(.846, .822), (.866, .812), (.8785, .795), (.884, .77), (.886, .74), (.8865, .716)], .0032, .008)
    for x in lin(.012, .845, 41):
        p, n = F.ray((x, 6, .8375), (0, -1, 0)); p = p - V((0, .016, 0)); B.add(orient_up(bm_sheet([[p + V((dx, dy, dz)) for dx, dy in ((-.0046, -.010), (-.0036, 0), (.0036, 0), (.0046, -.010))] for dz in (-.0068, .0068)]), (0, 1, 0)), 'Taillight', None, True)
    for s in (1, -1):                                                                                                                                             # indicators and reversing lamps under the blade
        a = [rear(s * x, .7985, -.0006) for x in lin(.60, .850, 9)]; B.add(bm_sweep(a, [(.0, -.0035), (.003, 0), (0, .0035), (-.003, 0)], True, (0, 0, 1)), 'Signal')
        a = [rear(s * x, .7985, -.0006) for x in lin(.24, .56, 7)]; B.add(bm_sweep(a, [(.0, -.003), (.0026, 0), (0, .003), (-.0026, 0)], True, (0, 0, 1)), 'Reflector')
    # ---- mesh with cooler stacks behind
    for q in cx.mesh_o: grille(B, 'Mesh', q, lambda x, z: rear(x, z, .040), (0, 1, 0), .021, .0026, .012, (.52, -.52))
    for z in lin(.672, .770, 6): B.add(orient_up(bm_sheet([[p + V((0, 0, dz)) - V((n.x, n.y, 0)) * e for dz, e in ((-.003, .012), (-.003, 0), (.003, 0), (.003, .012))] for p, n in wrap_path(cx, z, plan.of(16.2), plan.of(18.35), 14, .072)]), (0, 1, 0)), 'DarkMetal', None, True)
    # ---- plate on its carrier, with lamps and frame
    y1 = rear(0, .735).y + .010; BX = lambda mat, sz, p, bv=0: B.box(mat, sz, p, bv); BX('Trim', (.345, .030, .182), (0, y1 - .010, .735), .006); BX('Chrome', (.322, .006, .168), (0, y1 + .005, .735), .003)
    B.quad('Plate', [(.1525, y1 + .0095, .659), (-.1525, y1 + .0095, .659), (-.1525, y1 + .0095, .811), (.1525, y1 + .0095, .811)], False, True) if False else B.quad('Plate', [(.1525, y1 + .0092, .6588), (-.1525, y1 + .0092, .6588), (-.1525, y1 + .0092, .8112), (.1525, y1 + .0092, .8112)], False, True)
    for sx in (-.135, .135): B.bolts('Chrome', [(sx, y1 + .009, .80)], (0, 1, 0), .005, .003)
    # ---- quad exhaust in the bumper recess
    ex = cx.exh; BR.add(paint_all(poly_wall(ex, lambda x, z: rear(x, z, .075), (0, 1, 0)), 'Trim'))
    ring = [rear(x, z, .004) for x, z in ex]; BR.add(bm_sweep(ring, [(.004, -.004), (.004, .006), (-.004, .006), (-.004, -.004)], False, (0, 1, 0), None, True), 'Carbon', None, False, 35)
    for sx in (-.208, -.0745, .0745, .208):
        c = V((sx, rear(sx, .51).y, .51)); M = T(c) @ align((0, 1, 0)); r = .055
        BR.lathe('Chrome', [(-.10, r - .004), (-.01, r), (.028, r + .001), (.033, r - .002), (.032, r - .006)], M, 28); BR.lathe('DarkMetal', [(.032, r - .006), (.010, r - .010), (-.08, r - .013)], M, 28); BR.lathe('Trim', [(-.08, r - .013), (-.08, 0)], M, 24)
        for j in range(8): a = 2 * PI * j / 8; BR.add(bmesh_disc(.004, 6), 'Trim', T(c + V((.030 * math.cos(a), -.0795, .030 * math.sin(a)))) @ align((0, 1, 0)))
        BR.lathe('Metal', [(-.075, .016), (-.06, .012), (-.055, 0)], M, 16)
    # outer bumper vents
    for q in (cx.rv, cx.mirp(cx.rv)):
        grille(BR, 'Mesh', q, lambda x, z: rear(x, z, .055), (0, 1, 0), .022, .0026, .010)
        s = 1 if q[0][0] > 0 else -1
        for zz in (.485, .530): BR.add(orient_out(bm_rings([[rear(s * x, zz, d) + V((0, 0, h)) for d, h in ((.012, .004), (.012, -.004), (.060, -.006), (.060, .006))] for x in lin(.625, .865, 8)])), 'Carbon', None, False, 30)
    # ---- diffuser: carbon ramp, curved fins, outer pods
    xs = lin(0, .80, 15); ye = lambda x: rear(min(x, .80), .40).y + .010; rows = []
    for x in xs:
        y1_ = ye(x); zt = lerp(.352, .325, (x / .80)**2); rows.append([(x, y1_ - .004, .395), (x, y1_ + .010, .388), (x, y1_ + .014, zt + .012), (x, y1_ + .006, zt), (x, y1_ - .03, zt - .012), (x, lerp(y1_, 1.72, .30), zt - .085), (x, lerp(y1_, 1.72, .65), .185), (x, 1.70, .122)])
    BR.add(orient_up(bm_sheet(rows), (0, 1, -.6)), 'Carbon', None, True, 28)
    for x, h in ((.10, .0), (.265, .006), (.43, .012), (.595, .022)):
        y1_ = ye(x); lean = .012 * x / .6; top_ = [(1.74, .126), (lerp(y1_, 1.72, .65), .20), (lerp(y1_, 1.72, .30), .29), (y1_ - .01, .350), (y1_ + .022, .352)]; bot_ = [(1.74, .116), (lerp(y1_, 1.72, .65), .112), (lerp(y1_, 1.72, .30), .128 + h), (y1_ - .03, .165 + h), (y1_ + .006, .205 + h)]
        BR.add(orient_out(bm_rings([[V((x + dx + lean * (zz < .2) * 1, yy, zz)) for dx, (yy, zz) in ((-.004, t_), (.004, t_), (.004, b_), (-.004, b_))] for t_, b_ in zip(top_, bot_)])), 'Carbon', None, True, 30)
        if x < .5: BR.add(orient_out(bm_rings([[V((x + u_ * .165 + .004, ye(x + u_ * .165) - .06, zz)) for zz in (.262, .268)] + [V((x + u_ * .165 + .004, ye(x + u_ * .165) + .004, zz)) for zz in (.292, .286)] for u_ in lin(0, 1, 5)])), 'Carbon', None, True, 30)                          # strakes between the fins
    BR.add(orient_out(bm_rings([[V((x + .012 * (zz < .25), yy, zz)) for x, (yy, zz) in ((.786, t_), (.796, t_), (.796, b_), (.786, b_))] for t_, b_ in zip([(1.74, .30), (1.90, .31), (2.06, .325), (2.135, .345), (2.150, .345)], [(1.74, .125), (1.90, .150), (2.04, .185), (2.11, .225), (2.130, .265)])])), 'Carbon', None, True, 30)      # outer fence
    p = V((0, ye(0) + .012, .285)); BR.hull('Trim', [(sx * w, p.y + dy, z) for sx in (1, -1) for w, dy, z in ((.040, -.03, .33), (.040, .012, .33), (.024, -.03, .215), (.024, .004, .215))], .004); BR.hull('Taillight', [(sx * w, p.y + dy, z) for sx in (1, -1) for w, dy, z in ((.032, .0, .322), (.032, .0165, .322), (.018, .0, .228), (.018, .0085, .228))], .002)
    for sx, sz in ((.24, .61 - .035), (.44, .60), (.52, .595)):
        for s in (1, -1):
            p, n = F.ray((s * sx, 6, sz if sx > .3 else .46), (0, -1, 0))
            if sx > .43: BR.add(bmesh_disc(.0115, 16), 'Trim', T(p + n * .0008) @ align(n)); BR.add(bmesh_disc(.0085, 14), 'Paint', T(p + n * .0014) @ align(n))
    p, n = F.ray((0, 2.12, 4), (0, 0, -1)); badge(B, V((0, 2.135, p.z)), F.ray((0, 2.135, 4), (0, 0, -1))[1], .030)
    # ---- wing: a low bridge over the ducktail that turns down into the tail corners
    sec = []; tz = lambda x: F.ray((x, 2.13, 4), (0, 0, -1))[0].z
    for x, zz, le, te, th, nx in [(x, .957 + .010 * (x / .70)**2, 2.050 + .020 * (x / .70)**2, 2.262 - .010 * (x / .70)**2, .016, 0) for x in lin(0, .70, 12)] + [(.755, .969, 2.075, 2.250, .015, .12), (.810, .962, 2.085, 2.243, .015, .45), (.846, .945, 2.095, 2.236, .015, .85), (.862, .920, 2.10, 2.228, .015, 1.0), (.868, .885, 2.10, 2.222, .015, 1.0)]:
        sec.append(((x, le, zz + .002), (x, te, zz + .016), th, (nx, -.07, 1 - nx * .8)))
    B.add(bm_wing(sec, 9), 'Carbon', None, True, 30)
    B.add(bm_rings([[V((x, 2.2615 - .010 * (x / .70)**2 + dy, .957 + .010 * (x / .70)**2 + .0175 + dz)) for dy, dz in ((-.006, 0), (-.002, .012), (.004, .012), (.003, 0))] for x in lin(0, .70, 12)]), 'Carbon', None, True, 30)
    for x in (.30,): zt = tz(x); B.hull('Trim', [(x + dx, yy, zz) for dx in (-.005, .005) for yy, zz in ((2.06, zt - .02), (2.17, zt - .02), (2.10, .960), (2.19, .965))], .002, True)                  # actuator struts
    B.box('Taillight', (.44, .005, .0065), (0, 2.2655, .964), 0); B.box('Trim', (.46, .004, .011), (0, 2.2635, .964), 0)
def poly_wall(poly, surf, nd):
    """Filled 2D outline mapped through surf, facing nd."""
    bm = bmesh.new(); f = bm.faces.new([bm.verts.new(surf(x, z)) for x, z in poly]); bmesh.ops.triangulate(bm, faces=[f]); return orient_up(bm, nd)
def sp_sides(cx):
    F, FC, can, plan, pt, P = cx.F, cx.FC, cx.can, cx.plan, cx.parts, SP; B = pt['Body']; X = lambda y, z: F.ray((3, y, z), (-1, 0, 0))
    liner(B, P['yf'], P['rf'], cx.Raf - .002, .505, .915, .125); liner(B, P['yr'], P['rr'], cx.Rar - .002, .505, .93, .14)
    for y, r, x, w, rr in ((P['yf'], P['rf'], P['xf'], P['wf'], .254), (P['yr'], P['rr'], P['xr'], P['wr'], .267)):
        x0 = x + w / 2 * .10; a = math.radians(12 if y < 0 else 168); caliper(B, (x, y, r), x0 - .048, x0 + .024, rr * .50, rr - .030, a, 1.25)
        B.cyl('DarkMetal', (.52, y, r), (x - w * .30, y, r), .055, .075, 16, True)                                                                                 # upright + suspension arms
        for dy, z0, z1 in ((-.16, -.09, -.08), (.16, -.09, -.08), (-.12, .12, .10), (.12, .12, .10)): B.tube('DarkMetal', [(.50, y + dy, r + z0), (x - w * .30, y + dy * .15, r + z1)], .016, 8, True)
        B.tube('Metal', [(.54, y + .05, r + .30), (x - w * .42, y + .02, r - .04)], .022, 10, True); B.add(bm_helix(.042, .0075, .20, 3, 7, 4), 'Caliper', T(.565, y + .046, r + .07) @ align((-.16, .02, .30)), True)
    # intake behind the door: lined duct, mesh, painted blade
    d = cx.duct; inner = .795
    rows = [[V((x, y, z)) for x in (.945, inner)] for y, z in d + [d[0]]]
    B.add(duct_walls(d, inner, .927), 'Trim', None, True); B.add(orient_up(paint_all(poly_wall(d, lambda y, z: V((inner, y, z)), (1, 0, 0)), 'Trim'), (1, 0, 0)), 'Trim', None, True)
    grille(B, 'Mesh', dens(rpoly([(inner + .004, .37), (.93, .37), (.93, .665), (inner + .004, .665)], .02)), lambda x, z: V((x, .80 + (x - inner) * .35, z)), (0, -1, 0), .023, .0026, .010, sym=True)
    for zz in (.455, .555): B.add(orient_out(bm_rings([[V((inner, y0 + .0, zz + .010)), V((lerp(.885, .93, (y0 - .60) / .12), y0, zz + .012)), V((lerp(.885, .93, (y0 - .60) / .12), y0, zz)), V((inner, y0, zz - .002))] for y0 in lin(.615, .74, 5)])), 'Carbon', None, True, 30)
    # carbon side blade with a kicked-up tail
    us = np.linspace(plan.u_at_y(-.915), plan.u_at_y(.935), 26); rows = []
    for u in us:
        x, y, nx, ny = [float(q) for q in plan.at(u)]; e = sstep(-.95, -.75, y); t = sstep(.55, .935, y); out = lerp(.0, .030, e); b = V((x, y, 0)); n = V((nx, ny, 0)); z = lambda q: V((0, 0, q + .11 * t * t))
        rows.append([b + n * (-.06) + V((0, 0, .125)), b + n * (out - .012) + z(.116), b + n * out + z(.112), b + n * (out + .002) + z(.098), b + n * (out - .01) + z(.092), b + n * (-.06) + V((0, 0, .095))])
    B.add(orient_out(bm_rings(rows)), 'Carbon', None, True, 32)
    # door mirrors, handles, badges, cameras, markers
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        D = pt[nm]; K2 = Kit(); c = V((.965, -.615, .895)); rings = []
        for t, sx, sy, sz, oy in ((-.098, .25, .30, .30, .0), (-.085, .75, .72, .72, .0), (-.05, .95, .95, .95, -.002), (.0, 1, 1, 1, -.004), (.05, .98, .98, .96, 0), (.082, .82, .84, .80, .008), (.097, .45, .5, .45, .014)):
            rg = []
            for j in range(20):
                a = 2 * PI * j / 20; ca, sa = math.cos(a), math.sin(a); e = .62; yy = math.copysign(abs(ca)**e, ca) * .060 * sy; zz = math.copysign(abs(sa)**e, sa) * .058 * sz; yy = yy * (.35 if yy > 0 else 1.0); rg.append(c + V((t, yy + oy + .018, zz - .12 * t * .5)))
            rings.append(rg)
        K2.add(bm_rings(rings), 'Paint', None, False, 40)
        K2.add(orient_up(bm_sheet([[c + V((x, .0425 - .02 * 0, z)) for x in lin(-.070, .074, 5)] for z in lin(-.040, .040, 3)]), (0, 1, 0)), 'Trim'); K2.add(orient_up(bm_sheet([[c + V((x, .0435, z)) for x in lin(-.066, .070, 5)] for z in lin(-.036, .036, 3)]), (0, 1, 0)), 'Reflector')
        K2.add(bm_torus(1, .07, 24, 6), 'Trim', T(c + V((.002, .040, 0))) @ Matrix.Diagonal((.072, 1, .041, 1)) @ Rm(PI / 2, 0, 0) @ Matrix.Diagonal((1, 1, .12, 1)))
        K2.add(bm_sweep([c + V((t, -.050 - .006 + .020 + (.012 if t > .07 else 0), .004 - .06 * t)) for t in lin(-.03, .082, 6)], [(.004, -.004), (.004, .004), (-.004, .004), (-.004, -.004)], True, (0, 0, 1)), 'Signal')
        pb = X(-.64, .772)[0]; K2.hull('Carbon', [pb + V((.0, -.05, 0)), pb + V((.0, .05, 0)), pb + V((-.02, -.05, .012)), pb + V((-.02, .05, .012)), V((.905, -.60, .850)), V((.905, -.565, .850)), V((.935, -.60, .842)), V((.935, -.565, .842))], .004)
        K2.box('Carbon', (.10, .055, .008), (.965, -.585, .842), .003)
        p, n = X(.235, .715); M = stick(p, n); K2.add(bm_box(.175, .030, .004, .0015), 'Trim', M); K2.add(bm_box(.165, .021, .010, .004), 'Paint', M @ T(0, 0, .004)); K2.add(bm_box(.020, .010, .003), 'Trim', M @ T(-.06, 0, .0095))
        seam(K2, 'Rubber', [(q + V((0, 0, 0)), V((.35, 0, .94))) for q in [FC.bvh.find_nearest(can.pt(c_, 2.0))[0] + V((.006, 0, .004)) for c_ in lin(-.82, .375, 22)]], .012, .001)          # belt seal
        K2.hull('Trim', [can.pt(-.90, 1.05) + V((.004, 0, 0)), can.pt(-.80, 1.02) + V((.004, 0, 0)), can.pt(-.80, 2.1) + V((.006, 0, 0)), can.pt(-.93, 2.05) + V((.004, 0, 0)), can.pt(-.80, 1.05) + V((-.02, 0, 0)), can.pt(-.80, 2.1) + V((-.02, 0, 0)), can.pt(-.92, 1.9) + V((-.02, 0, 0))], 0) if False else None
        mirror_into(D, K2, sg)
    for s in (1, -1):
        p, n = F.ray((s * 3, -1.02, .64), (-s, 0, 0)); M = stick(p, n); B.add(bm_box(.085, .016, .004, .0015), 'Trim', M); B.add(bm_box(.076, .009, .004, .001), 'Signal', M @ T(0, 0, .002))
        p, n = F.ray((s * 3, 1.86, .66), (-s, 0, 0)); B.add(bm_box(.07, .012, .003, .001), 'Taillight', stick(p, n))
    p, n = FC.ray((0, .40, 4), (0, 0, -1)); B.hull('Trim', [(dx, yy, zz) for dx in (-.016, .016) for yy, zz in ((.28, p.z - .01), (.45, p.z - .01))] + [(dx, yy, zz) for dx in (-.003, .003) for yy, zz in ((.40, p.z + .055), (.45, p.z + .048))], .004)
def bm_helix(R1, r, h, turns, seg=10, sides=5):
    n = int(turns * seg); return bm_tube([V((R1 * math.cos(2 * PI * i / seg), R1 * math.sin(2 * PI * i / seg), h * i / n)) for i in range(n + 1)], r, sides)
def duct_walls(poly, x0, x1):
    """Inward-facing side walls of a duct whose outline is (y, z)."""
    bm = bmesh.new(); n = len(poly); a = [bm.verts.new((x0, y, z)) for y, z in poly]; b = [bm.verts.new((x1 if y > .60 else lerp(.80, x1, sstep(.40, .62, y)), y, z)) for y, z in poly]
    c = V((0, sum(p[0] for p in poly) / n, sum(p[1] for p in poly) / n))
    for i in range(n):
        j = (i + 1) % n; f = bm.faces.new((a[i], a[j], b[j], b[i])); f.normal_update(); m = f.calc_center_median(); dr = V((0, c.y - m.y, c.z - m.z))
        if f.normal.dot(dr) < 0: f.normal_flip()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().y < .60 and max(v.co.y for v in f.verts) < .62 and abs(f.normal.y) > .7], context='FACES')
    return bm

def sp_engine(cx):
    FC, pt = cx.FC, cx.parts; B, TK = pt['Body'], pt['Trunk']; top = lambda x, y, d=0.0: FC.ray((x, y, 4), (0, 0, -1))[0] - V((0, 0, d))
    # ---- louvred cover
    half = lambda y: max([t1 for t0, t1 in clip_line(cx.tki, (0, y), (1, 0))] or [.40])
    n = 8; y0, y1 = .905, 1.862; pitch = (y1 - y0) / n
    for i in range(n):
        a, b = y0 + i * pitch - .004, y0 + (i + 1) * pitch + .022; rings = []
        for t in lin(-1, 1, 13):
            wa, wb = half(clamp(a, .90, 1.86)) + .012, half(clamp(b, .90, 1.86)) + .012; bow = .020 * t * t
            pa, pb = top(t * wa, a + bow, .040), top(t * wb, b + bow, -.004); pm = pa.lerp(pb, .55) + V((0, 0, .004)); rings.append([pa, pm, pb - V((0, .004, 0)), pb + V((0, 0, -.002)), pb + V((0, -.002, -.014)), pb + V((0, -.010, -.012)), pm + V((0, 0, -.008)), pa + V((0, 0, -.008))])
        TK.add(orient_out(bm_rings(rings)), 'Carbon', None, False, 32)
    for sx in (1, -1): TK.add(orient_out(bm_rings([[top(sx * .155 + dx, y, d) for dx, d in ((-.010, .012), (-.010, .030), (.010, .030), (.010, .012))] for y in lin(.90, 1.88, 12)])), 'DarkMetal')
    TK.box('Chrome', (.10, .02, .012), top(0, 1.90, .03), .003); [TK.cyl('Metal', top(s * .40, 1.0, .05), top(s * .40, 1.3, .06), .008, seg=8) for s in (1, -1)]
    # ---- bay
    w, ya, yb, zf = .515, .662, 1.885, .245
    for s in (1, -1): B.quad('Trim', ([(s * w, ya, zf), (s * w, yb, zf), (s * w, yb, .90), (s * w, ya, .90)] if s < 0 else [(s * w, yb, zf), (s * w, ya, zf), (s * w, ya, .90), (s * w, yb, .90)]))
    B.quad('Trim', [(-w, ya, zf), (w, ya, zf), (w, yb, zf), (-w, yb, zf)]); B.quad('Trim', [(w, yb, zf), (-w, yb, zf), (-w, yb, .90), (w, yb, .90)]); B.quad('Trim', [(-w, ya, zf), (-w, ya, 1.0), (w, ya, 1.0), (w, ya, zf)])
    # shelf between the bay opening and the buttresses
    for s in (1, -1): B.add(orient_up(bm_sheet([[V((s * x, y, z)) for x, z in ((.50, .80), (.50, .852), (.62, .862))] for y in lin(.66, 1.93, 6)])), 'Trim')
    # ---- engine
    B.box('DarkMetal', (.42, .70, .30), (0, 1.12, .42), .03); B.hull('DarkMetal', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.10, .80, .58), (.30, .80, .66), (.10, 1.44, .58), (.30, 1.44, .66), (.34, .80, .56), (.34, 1.44, .56), (.18, .80, .40), (.18, 1.44, .40))], .01)
    for s in (1, -1):
        M = T(s * .245, 1.12, .690) @ Rm(0, s * .55, 0); B.add(bm_box(.155, .60, .060, .018, 2), 'Paint', M)
        for j in range(5): B.add(bm_box(.10, .050, .016, .004), 'Trim', M @ T(0, -.22 + .11 * j, .036)); B.add(bm_box(.03, .02, .02, .003), 'Trim', M @ T(s * .055, -.22 + .11 * j, .034))
        for y in lin(-.27, .27, 6): B.bolts('Metal', [M @ V((x, y, .030)) for x in (-.066, .066)], M.to_3x3() @ V((0, 0, 1)), .006, .006)
        B.tube('Metal', [(s * .105, .86, .755), (s * .105, 1.40, .755)], .011, 8); B.tube('Rubber', [(s * .30, .72, .70), (s * .33, .80, .74), (s * .33, 1.40, .735), (s * .26, 1.50, .66)], .013, 8)
        for j in range(5): y = .90 + .11 * j; B.tube('Metal', [(s * .02, y, .815), (s * .085, y, .80), (s * .14, y, .735), (s * .155, y, .68)], .022, 8)
        B.hull('Carbon', [(s * x, y, z) for x, y, z in ((.38, .72, .55), (.50, .72, .55), (.38, .72, .80), (.50, .72, .82), (.38, 1.10, .58), (.50, 1.10, .58), (.40, 1.10, .76), (.50, 1.10, .78))], .02); B.tube('Rubber', [(s * .44, .82, .78), (s * .34, .74, .84), (s * .14, .73, .83)], .045, 12)
        B.tube('Metal', [(s * .36, y, .50) if False else (s * .30, 1.47, .50), (s * .36, 1.56, .52), (s * .30, 1.66, .54)], .030, 10); B.tube('Metal', [(s * .50, .70, .885), (s * .16, 1.16, .868), (s * .50, 1.76, .858)], .013, 10); B.cyl('DarkMetal', (s * .50, .70, .85), (s * .50, .70, .89), .03, seg=12)
    B.hull('Carbon', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.12, .82, .80), (.12, 1.42, .80), (.095, .82, .856), (.095, 1.42, .856), (.06, .80, .872), (.06, 1.44, .872))], .012); [B.box('Trim', (.15, .010, .006), (0, y, .874), 0) for y in lin(.90, 1.36, 9)]; B.box('Caliper', (.035, .50, .006), (0, 1.12, .876), .002)
    B.cyl('Metal', (0, 1.70, .56), (0, 1.71, .56), .01); B.add(bm_cyl(.155, .155, .74, 24, True, .02), 'Metal', T(-.37, 1.70, .60) @ Rm(0, PI / 2, 0)); [B.add(bm_torus(.156, .006, 24, 6), 'DarkMetal', T(x, 1.70, .60) @ Rm(0, PI / 2, 0)) for x in (-.25, 0, .25)]
    B.cyl('DarkMetal', (.36, 1.48, .62), (.36, 1.48, .76), .05, seg=14); B.cyl('Trim', (.36, 1.48, .76), (.36, 1.48, .785), .03, seg=12); B.box('DarkMetal', (.16, .10, .14), (-.36, 1.48, .68), .01)

def sp_interior(cx):
    B = cx.parts['Body']; hip = cx.hip = V((.365, .10, .335))
    # tub (inward facing), bulkhead, firewall, sills
    fl = .168; B.quad('Fabric', [(-.80, -1.02, fl), (.80, -1.02, fl), (.80, .62, fl), (-.80, .62, fl)]); B.quad('Interior', [(.80, -1.02, fl), (-.80, -1.02, fl), (-.80, -1.02, .74), (.80, -1.02, .74)]); B.quad('Fabric', [(-.80, .615, fl), (.80, .615, fl), (.80, .615, .86), (-.80, .615, .86)])
    B.add(orient_up(bm_sheet([[V((x, y, z)) for x in lin(-w, w, 5)] for y, z, w in ((.614, .80, .62), (.612, .858, .60), (.655, .866, .58), (.66, 1.0, .46))]), (0, -1, .3)), 'Fabric')
    for s in (1, -1):
        B.grid('Interior', [[V((s * .79, y, z)) for y in (-1.02, -.72)] for z in (fl, .80)], False, s > 0); B.grid('Interior', [[V((s * x, y, z)) for x, y in ((.80, .40), (.72, .46), (.66, .62))] for z in (fl, .88)], False, s > 0)
        B.grid('Interior', [[V((s * x, y, z)) for y in (-.75, .42)] for x, z in ((.825, .262), (.79, .285), (.735, .285), (.715, .262), (.70, fl))], False, s < 0); B.box('Metal', (.05, .62, .003), (s * .765, -.20, .2865), .001); B.box('Carbon', (.010, .5, .04), (s * .716, -.2, .225), .002) if False else None
    # dashboard
    B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.76, -1.0, .60), (.76, -.98, .765), (.70, -.72, .772), (.74, -.70, .745), (.74, -.66, .66), (.72, -.72, .56), (.70, -1.0, .50))], .022, False, 2)
    B.add(orient_up(bm_sheet([[V((x, lerp(-1.03 + .32 * (x / .72)**2, -.715, t), .772 + .006 * (1 - (x / .66)**2) * t)) for x in lin(-.64, .64, 11)] for t in (0, .35, .7, 1)])), 'Interior')
    B.hull('Carbon', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.735, -.665, .735), (.735, -.655, .695), (.735, -.70, .69), (.735, -.70, .74))], .006)
    hx = hip.x; B.hull('Leather', [(hx + dx, y, z) for dx, y, z in ((-.19, -.80, .77), (.19, -.80, .77), (-.17, -.60, .80), (.17, -.60, .80), (-.19, -.64, .72), (.19, -.64, .72), (-.14, -.62, .832), (.14, -.62, .832), (-.14, -.80, .835), (.14, -.80, .835))], .014, False, 2)      # binnacle
    B.add(bm_box(.29, .012, .105, .004), 'Trim', T(hx, -.600, .757) @ Rm(-.18, 0, 0)); B.add(bm_quad([(-.135, .0068, -.046), (-.135, .0068, .046), (.135, .0068, .046), (.135, .0068, -.046)][::-1] if False else [(.135, .0068, -.046), (-.135, .0068, -.046), (-.135, .0068, .046), (.135, .0068, .046)], True), 'Screen', T(hx, -.600, .757) @ Rm(-.18, 0, 0))
    for dx in (-.07, .07): B.add(bm_torus(.034, .0022, 26, 6), 'Chrome', T(hx + dx, -.591, .758) @ Rm(-.18 - PI / 2, 0, 0))
    M = T(0, -.585, .700) @ Rm(-.30, 0, 0) @ Rm(0, 0, 0); B.add(bm_box(.25, .016, .165, .006), 'Trim', M); B.add(bm_quad([(.115, .0088, -.073), (-.115, .0088, -.073), (-.115, .0088, .073), (.115, .0088, .073)], True), 'Screen', M)                 # centre screen
    for x in (-.60, -.24, .10 + .04, .62): pass
    for x in (.635, .135, -.135, -.40, -.635):
        M = T(x, -.652, .715) @ align((0, 1, .12)); B.lathe('Chrome', [(.004, .036), (.010, .035), (.008, .031)], M, 24); B.lathe('Trim', [(.008, .031), (-.006, .029), (-.006, 0)], M, 24); [B.add(bm_box(.052, .0035, .010), 'Trim', M @ Rm(0, 0, 0) @ T(0, yy, .002)) for yy in (-.016, 0, .016)]
    B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.115, -.72, .62), (.115, -.66, .66), (.10, -.40, .50), (.105, .10, .455), (.105, .45, .45), (.125, -.72, fl), (.125, .60, fl), (.10, .60, .46))], .016, False, 2)
    B.hull('Carbon', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.082, -.60, .642), (.082, -.40, .512), (.085, .02, .468), (.082, -.60, .630), (.085, .02, .455))], .004); M = T(0, -.30, .505) @ Rm(.16, 0, 0)
    for j in range(3): B.add(bm_box(.034, .030, .010, .003), 'Trim' if j else 'Caliper', M @ T(-.045 + .045 * j, 0, .004))
    B.add(bm_cyl(.022, .020, .016, 20, True, .002), 'Metal', T(0, -.20, .488)); B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.08, .05, .46), (.08, .42, .455), (.07, .05, .50), (.07, .40, .515))], .014, False, 2); [B.add(bm_cyl(.038, .038, .004, 20), 'Trim', T(0, yy, .478)) for yy in (-.02,)]
    steering_wheel(B, (hx, -.455, .660), .38, .172)
    for dx, w in ((-.10, .06), (.05, .05)): B.add(bm_box(w, .012, .10, .004), 'Metal', T(hx + dx, -.83, .31) @ Rm(.45, 0, 0)); B.tube('Trim', [(hx + dx, -.84, .34), (hx + dx, -.95, .50)], .010, 6)
    # seats
    path = [(-.385, .035, .20, .010), (-.37, .075, .225, .020), (-.30, .085, .24, .050), (-.18, .045, .245, .085), (-.06, -.010, .235, .115), (.04, -.035, .225, .125), (.105, -.010, .22, .125), (.145, .07, .225, .125), (.175, .18, .24, .125), (.21, .30, .25, .105), (.245, .40, .235, .070), (.268, .465, .19, .035), (.285, .52, .145, .022), (.300, .58, .125, .016), (.312, .625, .10, .010)]
    for s in (1, -1):
        M = T(s * hip.x, hip.y, hip.z - .02); seat_loft(B, M, path, 11, .030, ('Leather', 'Fabric', 'Carbon'), .50, (2, 9))
        for dx in (-.055, .055): B.add(bm_box(.055, .02, .030, .006), 'Trim', M @ T(dx, .248, .455)); seam(B, 'Caliper' if False else 'Fabric', [(M @ V(p), M.to_3x3() @ V(n)) for p, n in (((dx, .245, .455), (0, -.9, .3)), ((dx * 1.1, .205, .36), (0, -1, .2)), ((dx * 1.2, .165, .20), (0, -1, .2)), ((dx * 1.0, .125, .06), (0, -1, .2)), ((dx * .6, .06, -.01), (0, -.6, .8)))], .042, .010)
        B.add(bm_box(.06, .05, .03, .006), 'Trim', M @ T(0, .03, .0)); B.box('DarkMetal', (.36, .50, .05), (s * hip.x, hip.y - .05, hip.z - .115), .008); [B.box('Metal', (.03, .62, .02), (s * hip.x + dx, hip.y - .06, fl + .02), .003) for dx in (-.17, .17)]
        for sx in (1, -1): seam(B, 'Caliper', [(M @ (V((sx * w * .50, y, z)) + V((0, -.012, .004))), V((0, -.8, .6))) for y, z, w, b in path[4:10]], .003, .002)
    # mirror, visors, belts, door cards
    p = cx.can.pt(-.20, 0); B.hull('Trim', [(sx * x, p.y + yy, p.z + z) for sx in (1, -1) for x, yy, z in ((.11, .06, -.035), (.11, .085, -.035), (.10, .06, -.085), (.10, .085, -.085))], .008); B.add(bm_quad([(.10, 0, -.080), (-.10, 0, -.080), (-.105, 0, -.040), (.105, 0, -.040)]), 'Reflector', T(0, p.y + .0865, p.z)); B.tube('Trim', [(0, p.y + .03, p.z - .015), (0, p.y + .07, p.z - .05)], .010, 8)
    for s in (1, -1): B.add(bm_box(.36, .13, .010, .004), 'Fabric', T(s * .25, -.005, 1.098) @ Rm(-.18, s * .03, 0))
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        D = cx.parts[nm]; K = Kit(); xx = lambda y, z: (cx.F.ray((3, y, z), (-1, 0, 0))[0] or V((.86, 0, 0))).x - .100
        K.hull('Leather', [(xx(y, .52) + dx, y, z) for y in (-.45, .22) for dx, z in ((.01, .46), (.01, .56), (-.055, .49), (-.055, .545))], .014, False, 2); K.hull('Carbon', [(xx(y, z) + dx, y, z) for y, z in ((-.58, .60), (-.58, .67), (.24, .60), (.24, .64)) for dx in (.01, -.008)], .004)
        K.tube('Metal', [(xx(-.30, .62) - .006, -.30, .60), (xx(-.28, .60) - .045, -.28, .575), (xx(-.10, .60) - .045, -.10, .57), (xx(-.08, .6) - .006, -.08, .59)], .009, 8)
        K.add(bm_cyl(.075, .07, .012, 28), 'Trim', T(xx(-.50, .40) + .004, -.50, .38) @ align((-1, 0, 0))); K.add(bm_torus(.073, .004, 28, 6), 'Metal', T(xx(-.50, .40) - .008, -.50, .38) @ align((-1, 0, 0)))
        for j in range(3): K.box('Trim', (.012, .026, .006), (xx(-.30 + .04 * j, .55) - .035, -.36 + .04 * j, .548), .002)
        mirror_into(D, K, sg)

def sp_lod(cx):
    P, F, FC, plan, can = SP, cx.F, cx.FC, cx.plan, cx.can; K = Kit(); n = 50; u = np.linspace(0, plan.L, n); S = Skin(cx.wrap.solid(u, .5), F); C = Skin(can.solid(np.linspace(can.c0, can.c1, 20), .5), FC); mir = cx.mirp
    for sg in (1, -1):
        for y, r, rc in ((P['yf'], P['rf'], cx.Raf), (P['yr'], P['rr'], cx.Rar)): S.sub(cutter([(y + rc * math.cos(a), r + rc * math.sin(a)) for a in lin(0, 2 * PI, 25)[:-1]], *((.50, 1.4) if sg > 0 else (-1.4, -.50)), 'X'))
        zone(S, cx.hprism(0, sg), 'Headlight', K, F); zone(S, cutter(simp(cx.duct), *((.6, 1.4) if sg > 0 else (-1.4, -.6)), 'X'), 'Trim', K, F)
    zone(S, cutter(simp(cx.blade), 1.70, 3, 'Y'), 'Taillight', K, F)
    for q in cx.mesh_o: zone(S, cutter(simp(q), 1.8, 3, 'Y'), 'Mesh', K, F)
    zone(S, cutter(simp(cx.panel_o), 1.72, 3, 'Y'), 'Trim', K, F)
    for q in (cx.fo_side, mir(cx.fo_side), cx.fo_mid, cx.fo_up): zone(S, cutter(simp(q), -3, -1.45, 'Y'), 'Mesh', K, F)
    for q in (cx.exh, cx.rv, mir(cx.rv)): zone(S, cutter(simp(q), 1.75, 3, 'Y'), 'Trim', K, F)
    for q in (cx.vent, cx.louv): zone(S, cutter(simp(q), .5, 1.5, 'Z'), 'Trim', K, F); zone(S, cutter(simp([(-x, y) for x, y in q][::-1]), .5, 1.5, 'Z'), 'Trim', K, F)
    zone(S, cutter(simp(cx.cowl_p), .5, 1.5, 'Z'), 'Trim', K, F)
    sk = S.skin(('Paint', 'Trim')); low_band(sk, .185, lambda c: True); set_cn(sk, F, ('Paint', 'Carbon')); K.add(sk)
    for q, m in ((cx.ws, 'Glass'), (cx.rg, 'Glass'), (cx.tki, 'Trim'), (cx.roof_p, 'Carbon')): zone(C, cutter(simp(q), .4, 2, 'Z'), m, K, FC)
    for sg in (1, -1): zone(C, cutter(simp(cx.sw), *((.2, 1.4) if sg > 0 else (-1.4, -.2)), 'X'), 'Glass', K, FC)
    rest = C.skin(); bmesh.ops.bisect_plane(rest, geom=list(rest.verts) + list(rest.edges) + list(rest.faces), plane_co=(0, .425, 1.0), plane_no=(0, 1, .36), dist=1e-5)
    for f in rest.faces: c = f.calc_center_median(); f.material_index = MI('Trim' if (c.y - .425) + (c.z - 1.0) * .36 < 0 else 'Paint')
    K.add(rest, None, nf=FC); G = can.solid(np.linspace(can.c0, can.c1, 14), .4); drop(G, (CUT,)); K.add(offset_skin(G, FC, -.03), 'Interior'); G.free()
    for y, r, rc in ((P['yf'], P['rf'], cx.Raf), (P['yr'], P['rr'], cx.Rar)): liner(K, y, r, rc - .002, .505, .93, .14, 'Trim', 12)
    sec = [((x, 2.05 + .02 * t, .957 + .01 * t), (x, 2.262 - .01 * t, .973 + .01 * t), .016, (0, -.07, 1)) for x, t in ((0, 0), (.4, .33), (.72, 1))] + [((.85, 2.095, .945), (.85, 2.236, .96), .015, (.85, 0, .5)), ((.868, 2.10, .885), (.868, 2.222, .90), .015, (1, 0, 0))]; K.add(bm_wing(sec, 3), 'Carbon', None, True)
    us = np.linspace(0, plan.of(4.3), 10); x, y, nx, ny = plan.at(us); K.add(orient_out(bm_rings([[V((max(0, x[i] + nx[i] * d) if i else 0, y[i] + ny[i] * d, z)) for d, z in ((-.1, .106), (.04, .104), (.04, .092), (-.1, .090))] for i in range(10)], False, True)), 'Carbon', None, True)
    K.hull('Carbon', [(sx * x_, yy, z) for sx in (1, -1) for x_, yy, z in ((.80, 1.74, .13), (.80, 1.74, .33), (.78, 2.15, .345), (.78, 2.13, .25))])
    K.hull('Paint', [(.965 + dx * .09, -.60 + dy, .895 + dz) for dx in (-1, 1) for dy, dz in ((-.055, -.035), (-.055, .035), (.04, -.048), (.04, .048))], .01, True); K.hull('Carbon', [(.86, -.64, .77), (.86, -.56, .77), (.93, -.6, .85), (.93, -.57, .85)], 0, True)
    K.quad('Plate', [(.1525, 2.19, .6588), (-.1525, 2.19, .6588), (-.1525, 2.19, .8112), (.1525, 2.19, .8112)], False, True); K.quad('Plate', [(-.1525, -2.335, .185), (.1525, -2.335, .185), (.1525, -2.345, .337), (-.1525, -2.345, .337)], False, True)
    for sx in (.0745, .208): K.add(bmesh_disc(.052, 12), 'Chrome', T(sx, 2.235, .51) @ align((0, 1, 0)), True); K.add(bmesh_disc(.044, 12), 'Trim', T(sx, 2.236, .51) @ align((0, 1, 0)), True)
    log('LOD tris', K.tris); return K
def simp(poly, tol=.006):
    """Drop nearly collinear points of a closed outline."""
    P = [tuple(p) for p in poly]; i = 0
    while i < len(P) and len(P) > 4:
        a, b, c = V(P[i - 1]), V(P[i]), V(P[(i + 1) % len(P)]); e = c - a
        if e.length > 1e-9 and abs(e.x * (b.y - a.y) - e.y * (b.x - a.x)) / e.length < tol: P.pop(i)
        else: i += 1
    return P

def build_sport():
    reset(); cx = Cx(); cx.plan, cx.wrap, cx.can = sp_shape(); cx.F, cx.FC = cx.wrap.field(), cx.can.field(); P = SP
    cx.parts = {n: Kit() for n in ('Body', 'Hood', 'Trunk', 'Door_FL', 'Door_FR', 'Bumper_F', 'Bumper_R', 'Glass_Windshield', 'Glass_Rear', 'Glass_FL', 'Glass_FR')}
    sp_cut(cx); sp_skins(cx); sp_front(cx); log('front', cx.parts['Body'].tris); sp_rear(cx); log('rear', cx.parts['Body'].tris); sp_sides(cx); sp_engine(cx); sp_interior(cx); log('detail done', cx.parts['Body'].tris)
    top = lambda x, y, f=cx.F: f.ray((x, y, 4), (0, 0, -1))[0]
    piv = {'Body': (0, 0, 0), 'Hood': tuple(top(0, -1.135)), 'Trunk': tuple(top(0, .838, cx.FC)), 'Door_FL': (.915, -.735, .52), 'Door_FR': (-.915, -.735, .52), 'Bumper_F': (0, -2.0, .32), 'Bumper_R': (0, 2.02, .38)}
    objs = {}
    for n, k in cx.parts.items():
        if n.startswith('Glass'):
            c = [v.co for v in k.bm.verts]; piv[n] = tuple((max(p[i] for p in c) + min(p[i] for p in c)) / 2 for i in range(3))
        objs[n] = finish(k, n, piv[n], parent=objs.get('Door_' + n[-2:]) if n in ('Glass_FL', 'Glass_FR') else None)
    for n, sg, y, x, r, w, rr in (('FL', 1, P['yf'], P['xf'], P['rf'], P['wf'], .254), ('FR', -1, P['yf'], P['xf'], P['rf'], P['wf'], .254), ('RL', 1, P['yr'], P['xr'], P['rr'], P['wr'], .267), ('RR', -1, P['yr'], P['xr'], P['rr'], P['wr'], .267)):
        for suf, k in (('', wheel_sport(r, w, rr)), ('_L1', wheel_lod(r, w, rr))):
            if sg < 0: k.bm.transform(MIRX); bmesh.ops.reverse_faces(k.bm, faces=k.bm.faces)
            o = finish(k, 'Wheel_' + n + suf, sharp=40)
            if suf: o.parent = objs['Wheel_' + n]
            else: o.location = (sg * x, y, r)
            objs['Wheel_' + n + suf] = o
    objs['Body_L1'] = finish(sp_lod(cx), 'Body_L1'); objs['Seat'] = empty('Seat', cx.hip); bpy.context.view_layer.update()
    ol = list(objs.values()); report('sport', ol); cx.objs = objs; export_fbx(os.path.join(OUT, 'car_sport.fbx'), ol)
    if os.environ.get('CHECK'): check_sheet('car_sport', ol, os.environ['CHECK'], scale=5.4)
    elif not os.environ.get('NOREND'): preview_sport(cx)
def preview_sport(cx):
    o = cx.objs
    for n, ob in o.items():
        if n.endswith('_L1'): ob.hide_render = True
    stage(); fit = [x for n, x in o.items() if x.type == 'MESH' and not n.endswith('_L1')]; S = lambda *a, **k: shot('car_sport', *a, **k)
    S('front', fit, -.75, .16); S('rear', fit, -2.45, .22); S('side', fit, -PI / 2, .03); S('rear2', fit, PI, .14); S('front2', fit, -.12, .10)
    S('lights_front', fit, -.55, .18, (-.45, -2.05, .48), 2.2); S('lights_rear', fit, -2.65, .22, (-.30, 2.15, .65), 2.4); S('interior', fit, -1.75, .42, (.12, -.15, .62), 2.0, 38); S('wheel', fit, -1.45, .10, (-.9, 1.1, .42), 1.9)
    S('top', fit, -2.6, .75)
BUILD['sport'] = build_sport

# ================================================================== crew-cab pickup
PK = dict(yf=-1.84, yr=1.84, r=.42, w=.285, x=.855, rr=.267, ra=.492)
def pk_shape():
    plan = Plan([(0, -2.712), (.45, -2.698), (.74, -2.660), (.90, -2.580), (.968, -2.43), (.990, -2.20), (.998, -1.84), (.992, -1.40), (.985, -.95), (.982, -.30), (.982, .40), (.985, 1.05), (.998, 1.84), (.994, 2.40), (.985, 2.78), (.955, 2.92), (.86, 2.964), (.45, 2.972), (0, 2.974)])
    rows = [
        dict(d=-.12, z={0: .62, 6: .55, 8: .49, 11: .49, 12: .55, 18: .60}),
        dict(d=-.028, z={0: .64, 4: .60, 6: .54, 8: .478, 11: .478, 12: .54, 14: .60, 18: .62}, h=.012),
        dict(d=-.006, z={0: .70, 4: .67, 6: .62, 8: .552, 11: .552, 12: .62, 14: .66, 18: .66}, h=.010),
        dict(d={0: -.008, 4: -.006, 6: .002, 8: -.046, 11: -.046, 12: .002, 14: -.016, 18: -.006}, z={0: .80, 6: .77, 8: .71, 11: .72, 12: .78, 14: .80, 18: .80}),
        dict(d={0: 0, 4: .002, 6: .006, 8: .004, 11: .004, 12: .006, 18: 0}, z={0: .925, 4: .930, 6: .955, 8: .962, 11: .985, 12: .992, 14: 1.0, 18: 1.0}, h=.010),
        dict(d={0: -.010, 6: -.022, 8: -.032, 11: -.032, 12: -.026, 18: -.014}, z={0: 1.02, 6: 1.08, 8: 1.085, 11: 1.11, 12: 1.125, 18: 1.13}),
        dict(d={0: -.010, 4: -.002, 6: 0, 8: .002, 12: .002, 18: 0}, z={0: 1.130, 4: 1.162, 6: 1.195, 8: 1.205, 11: 1.232, 12: 1.248, 18: 1.25}, h=.010),
        dict(d={0: -.034, 3: -.034, 6: -.030, 8: -.032, 11: -.028, 12: -.020, 18: -.020}, z={0: 1.190, 3: 1.208, 5: 1.242, 6: 1.262, 8: 1.298, 9: 1.312, 10: 1.326, 11.03: 1.345, 11.16: 1.388, 12: 1.390, 18: 1.392}, h={0: .022, 6: .018, 8: .016, 12: .010, 18: .010}),
        dict(d={0: -.11, 3: -.10, 6: -.115, 8: -.10, 11: -.085, 12: -.080, 18: -.080}, z={0: 1.222, 3: 1.246, 6: 1.296, 8: 1.316, 9: 1.324, 10: 1.338, 11.03: 1.350, 11.16: 1.398, 12: 1.400, 18: 1.402}, h={0: .04, 8: .04, 18: .03})]
    zc = Cv([(-2.6, 1.232), (-2.4, 1.268), (-1.84, 1.320), (-1.2, 1.346), (-.9, 1.35), (1.0, 1.352), (1.2, 1.40), (2.9, 1.402)], .05)
    dA = Cv([(-2.75, 0), (-2.56, .004), (-2.35, .022), (-2.0, .032), (-1.3, .036), (-1.0, .02), (-.8, 0), (3, 0)], .04)
    wrap = Wrap(plan, rows, zc, lambda t, y: t**2.2, tops=(.90, .76, .66, .34, 0), dome=lambda t, y: dA(y) * (1 - np.clip((t - .66) / .10, 0, 1)), hts={.66: lambda u: np.full(len(u), .012), .76: lambda u: np.full(len(u), .012)},
                fan=Cv([(plan.of(i), q) for i, q in {0: 0, 1: .16, 2: .32, 3: .44, 4: .46, 5: .36, 6: .20, 8: .04, 9: 0, 18: 0}.items()], .05))
    can = Canopy(zr=[(-1.32, 1.18), (-1.20, 1.290), (-.9, 1.530), (-.62, 1.752), (-.47, 1.865), (-.36, 1.912), (0, 1.944), (.4, 1.948), (.84, 1.938), (.945, 1.918), (.990, 1.872), (1.052, 1.47), (1.072, 1.33), (1.09, 1.20)],
                 xr=[(-1.32, .885), (-1.20, .865), (-.6, .790), (-.3, .765), (0, .758), (.6, .756), (.95, .748), (1.0, .75), (1.072, .80), (1.09, .81)],
                 zl=[(-1.32, 1.18), (-1.20, 1.290), (-.9, 1.510), (-.62, 1.718), (-.47, 1.822), (-.36, 1.862), (0, 1.892), (.4, 1.897), (.84, 1.888), (.945, 1.868), (.990, 1.825), (1.052, 1.43), (1.072, 1.31), (1.09, 1.19)],
                 xb=[(-1.32, .905), (-1.20, .902), (-.6, .926), (0, .932), (.6, .932), (1.0, .922), (1.09, .905)], zb=[(-1.32, 1.17), (-1.20, 1.278), (-.6, 1.300), (0, 1.314), (.6, 1.330), (1.0, 1.342), (1.09, 1.18)],
                 bow=[(-1.32, .14), (-1.20, .13), (-.4, .075), (.2, 0), (.8, -.01), (1.09, -.03)], hold=[(-1.32, .012), (0, .012), (.9, .014), (1.09, .014)], bulge=[(-1.32, 0), (-.8, .008), (1.0, .008), (1.09, 0)], crown=2.6, skirt=.06, sm=.012)
    return plan, wrap, can
def pk_cols(plan):
    u = [0.0]
    while u[-1] < plan.L:
        x, y, nx, ny = plan.at(u[-1]); st = .085
        if y < -2.3 or y > 2.7: st = .042 if .80 < x < .985 else .075
        if 1.0 < y < 1.2 and nx > .8: st = .025
        u.append(u[-1] + st)
    u = np.array(u); return u * plan.L / u[-1]
def pk_cs(can): return np.array(sorted(set(np.round(np.concatenate([np.linspace(-1.32, -1.15, 5), np.linspace(-1.1, -.52, 11), np.linspace(-.48, -.28, 6), np.linspace(-.1, .78, 8), np.linspace(.84, .99, 8), np.linspace(1.0, 1.09, 8)]), 4))))
def band_loft(plan, sec, u0, u1, n, mat, closed_end=True):
    """Solid that follows the plan outline: sec = [(outward, z)] closed section, mirrored across x = 0."""
    us = np.linspace(u0, u1, n); ends = []; x, y, nx, ny = plan.at(us); R_ = [[V((x[i] + nx[i] * d if abs(x[i]) > 1e-4 else 0, y[i] + ny[i] * d, z)) for d, z in (sec(us[i]) if callable(sec) else sec)] for i in range(n)]
    return R_
def band_solid(plan, sec, u0, u1, n, mat):
    R_ = band_loft(plan, sec, u0, u1, n, mat)
    if u1 > plan.L * .5: L_ = [[V((-p.x, p.y, p.z)) for p in r] for r in R_]; rings = R_ + L_[::-1][1:]
    else: L_ = [[V((-p.x, p.y, p.z)) for p in r] for r in R_]; rings = L_[::-1] + R_[1:]
    return paint_all(bm_rings(rings), mat)

def pk_cut(cx):
    plan, wrap, can, F, FC, P = cx.plan, cx.wrap, cx.can, cx.F, cx.FC, PK; S = cx.S = Skin(wrap.solid(pk_cols(plan)), F); C = cx.C = Skin(can.solid(pk_cs(can)), FC); mir = cx.mir = lambda q: [(-x, z) for x, z in q][::-1]; ra = P['ra']
    for sg in (1, -1):
        for y in (P['yf'], P['yr']): S.sub(cutter([(y + ra * math.cos(a), P['r'] + ra * math.sin(a)) for a in lin(0, 2 * PI, 73)[:-1]], *((.55, 1.4) if sg > 0 else (-1.4, -.55)), 'X'))
    TRIM = lambda c: paint_all(c, 'Trim')
    # lower nose and tail make room for the bumpers
    S.sub(cutter([(-3.2, -1), (-2.30, -1), (-2.30, .70), (-2.40, .795), (-3.2, .795)], -1.4, 1.4, 'X')); S.sub(cutter([(3.4, -1), (2.87, -1), (2.87, .800), (3.4, .800)], -1.4, 1.4, 'X'))
    # headlights (wrap round the corner), grille opening
    cx.hlp = dens(rpoly([(.690, .872), (.90, .880), (1.02, .905), (1.02, 1.140), (.90, 1.150), (.690, 1.146)], [.018, .0, .0, .0, 0, .018]), .06); cx.hl = []
    for sg in (1, -1):
        q = cx.hlp if sg > 0 else mir(cx.hlp); lens = keep_only(bool_bm(S.bm, cutter(opoly(q, -.0015), -3.2, -2.36, 'Y'), 'INTERSECT', keep=False), ('Paint',)); cx.hl.append(lens); S.sub(TRIM(cutter(opoly(q, .0025), -3.2, -2.36, 'Y')))
    cx.gr = dens(rpoly([(-.655, .815), (.655, .815), (.665, 1.00), (.655, 1.152), (-.655, 1.152), (-.665, 1.00)], [.035, .035, 0, .03, .03, 0]), .06); S.sub(TRIM(cutter(cx.gr, -3.2, -2.45, 'Y')))
    # hood (leaves the engine bay behind it)
    arc = [(x, -1.262 + .118 * (x / .80)**2) for x in lin(.800, -.800, 17)]; cx.hood_p = dens([(-.80, -3.0), (.80, -3.0), (.806, -2.45), (.812, -1.9)] + arc + [(-.812, -1.9), (-.806, -2.45)], .10)
    zf = [(-3.2, 1.186), (-2.0, 1.15), (-.8, 1.15), (-.8, 2.0), (-3.2, 2.0)]
    hc = lambda g: bool_bm(cutter(opoly(cx.hood_p, g), .7, 1.7, 'Z'), cutter([(y, z - g) for y, z in zf], -1.4, 1.4, 'X'), 'INTERSECT', keep=False)
    cx.hood = keep_only(bool_bm(S.bm, paint_all(hc(-GAP), CUT), 'INTERSECT', keep=False), ('Paint',)); S.sub(paint_all(hc(GAP), 'Trim')); S.sub(TRIM(cutter(rpoly([(-.70, -2.42), (.70, -2.42), (.70, -2.345), (.535, -2.335), (.535, -1.34), (-.535, -1.34), (-.535, -2.335), (-.70, -2.345)], [.03, .03, 0, 0, .05, .05, 0, 0]), .66, 1.4, 'Z')))
    cx.cowl_p = dens([(x, -1.262 + .118 * (x / .80)**2) for x in lin(.80, -.80, 17)] + [(-.80, -.9), (.80, -.9)], .1); cx.cowl = S.panel(cx.cowl_p, .9, 1.7, 'Z', 0)
    # taillights, tailgate, bed
    cx.tlp = dens(rpoly([(.826, .905), (1.03, .905), (1.03, 1.328), (.826, 1.328)], [.02, 0, 0, .02]), .06); cx.tl = []
    for sg in (1, -1):
        q = cx.tlp if sg > 0 else mir(cx.tlp); cx.tl.append(keep_only(bool_bm(S.bm, cutter(opoly(q, -.0015), 2.80, 3.3, 'Y'), 'INTERSECT', keep=False), ('Paint',))); S.sub(TRIM(cutter(opoly(q, .0025), 2.80, 3.3, 'Y')))
    cx.bed = rpoly([(-.80, 1.165), (.80, 1.165), (.80, 2.912), (-.80, 2.912)], .03); S.sub(TRIM(cutter(cx.bed, .925, 2, 'Z')))
    cx.tg = dens(rpoly([(-.772, .815), (.772, .815), (.772, 1.6), (-.772, 1.6)], [.02, .02, 0, 0]), .08); t = bool_bm(S.bm, cutter(opoly(cx.tg, -GAP), 2.86, 3.3, 'Y'), 'INTERSECT', keep=False)
    for q in (rpoly([(-.60, .900), (.60, .900), (.60, 1.165), (-.60, 1.165)], .03), rpoly([(-.66, 1.215), (.66, 1.215), (.66, 1.345), (-.66, 1.345)], .03)): t2 = bool_bm(t, paint_all(cutter(dens(q, .1), 2.9655, 3.3, 'Y'), 'Paint'), 'DIFFERENCE', keep=False); t.free(); t = t2
    cx.tail = keep_only(t, ('Paint', 'Trim')); S.sub(cutter(opoly(cx.tg, GAP), 2.86, 3.3, 'Y'))
    # cab: gap to the bed, cabin tub, doors, fuel door
    S.sub(TRIM(cutter([(1.092, .2), (1.116, .2), (1.116, 2.2), (1.092, 2.2)], -1.4, 1.4, 'X')))
    cb = [(float(can.xb(c)) - .03, float(c + can.bow(c) * (can.xr(c) / .72)**2)) for c in lin(-1.05, 1.0, 24)]; fr = [(p.x, p.y) for p in [can.pt(-1.13, t) for t in lin(0, .95, 8)]]; h_ = [(x, y + .02) for x, y in fr] + [p for p in cb if p[1] > fr[-1][1] + .06] + [(.885, 1.035)]
    cx.cab = h_ + [(-x, y) for x, y in h_[::-1][:-1]]; S.sub(paint_all(cutter(cx.cab, .600, 2, 'Z'), 'Interior'))
    up = lambda c0, c1, n, t=1.05: [(p.y, p.z) for p in [can.pt(c, t) for c in lin(c0, c1, n)]]
    cx.dF = dens(rpoly([(-.945, .515), (.050, .515), (.062, 1.0), (.062, 1.846)] + up(-.02, -.96, 14)[0:14] + [(-.985, 1.28), (-1.0, 1.0), (-.985, .62)], [.04, .03, 0, .02] + [0] * 14 + [.03, .10, .06]), .07)
    cx.dR = dens(rpoly([(.086, .515), (.905, .515), (.985, .70), (1.005, 1.0), (1.005, 1.34), (.985, 1.62)] + up(.93, .12, 10) + [(.086, 1.846)], [.03, .06, .06, .1, .1, .1] + [0] * 10 + [.02]), .07)
    def win(outer, g): return opoly(simp(outer, .004), g)
    cx.wF = dens(rpoly([(-.790, 1.302), (.008, 1.320), (.008, 1.810)] + up(-.06, -.80, 12, 1.10), [.05, .02, .03] + [0] * 12), .06); cx.wR = dens(rpoly([(.142, 1.322), (.910, 1.340), (.945, 1.42), (.915, 1.72), (.87, 1.815)] + up(.80, .17, 8, 1.10) + [(.142, 1.810)], [.02, .04, .06, .08, .05] + [0] * 8 + [.03]), .06)
    cx.doors = {}; cx.frames = {}; cx.side = {}; cx.door_in = {}; cx.frit = {}
    for nm, sg, dp, wp in (('FL', 1, cx.dF, cx.wF), ('FR', -1, cx.dF, cx.wF), ('RL', 1, cx.dR, cx.wR), ('RR', -1, cx.dR, cx.wR)):
        X0, X1 = (.45, 1.4) if sg > 0 else (-1.4, -.45)
        cx.door_in[nm] = keep_only(bool_bm(S.bm, cutter(opoly(dp, -.034), X0, X1, 'X'), 'INTERSECT', keep=False), ('Paint',))
        cx.doors[nm] = keep_only(bool_bm(S.bm, cutter(opoly(dp, -GAP), X0, X1, 'X'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(dp, GAP), X0, X1, 'X'))
        wc = lambda g, sg=sg, wp=wp: cutter(opoly(wp, g), *((.45, 1.4) if sg > 0 else (-1.4, -.45)), 'X')
        fr_ = bool_bm(C.bm, cutter(opoly(dp, -GAP), X0, X1, 'X'), 'INTERSECT', keep=False); g_ = bool_bm(fr_, wc(-.0018), 'INTERSECT', keep=False); cx.frit[nm] = keep_only(bool_bm(g_, wc(-.026), 'DIFFERENCE', keep=False), ('Paint',)); cx.side[nm] = keep_only(g_, ('Paint',)); cx.frames[nm] = keep_only(bool_bm(fr_, wc(.0018), 'DIFFERENCE', keep=False), ('Paint',)); fr_.free()
        C.sub(cutter(opoly(dp, GAP), X0, X1, 'X'))
    cx.fuelp = [(1.50 + .085 * math.cos(a), 1.10 + .085 * math.sin(a)) for a in lin(0, 2 * PI, 33)[:-1]]; cx.fuelp = rpoly([(1.41, 1.02), (1.58, 1.02), (1.58, 1.18), (1.41, 1.18)], .03); cx.fuel = keep_only(bool_bm(S.bm, cutter(opoly(cx.fuelp, -.0025), .5, 1.4, 'X'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(cx.fuelp, .0025), .5, 1.4, 'X'))
    # canopy glass
    def cpoly(q): a = [can.pt(c, t) for c, t in q]; a = [(p.x, p.y) for p in a]; return a + [(-x, y) for x, y in a[::-1]]
    cx.ws = cpoly([(-1.185, t) for t in lin(0, .88, 10)] + [(-1.17, .910)] + [(c, .918) for c in lin(-1.10, -.54, 10)] + [(-.500, .90)] + [(-.485, t) for t in lin(.86, 0, 8)])
    cx.rw = dens(rpoly([(-.655, 1.410), (.655, 1.410), (.625, 1.815), (-.625, 1.815)], .04), .07)
    def frit(a, *ar): q = keep_only(bool_bm(C.bm, cutter(opoly(a, -.002), *ar), 'INTERSECT', keep=False), ('Paint', CUT)); r = bool_bm(q, cutter(opoly(a, -.038), *ar), 'DIFFERENCE', keep=False); q.free(); return keep_only(r, ('Paint',))
    cx.frit_w = frit(cx.ws, 1.0, 2.2, 'Z'); cx.frit_r = frit(cx.rw, .9, 1.4, 'Y'); cx.wind = C.panel(cx.ws, 1.0, 2.2, 'Z', .0025); cx.rglass = C.panel(cx.rw, .9, 1.4, 'Y', .0025); cx.rest = C.skin(); log('pickup cuts done')

def pk_skins(cx):
    F, FC, P, pt = cx.F, cx.FC, PK, cx.parts; B = pt['Body']; ra = P['ra']
    is_arch = lambda p: abs(p.x) > .6 and p.z > .4 and any(abs(math.hypot(p.y - y, p.z - P['r']) - ra) < .007 for y in (P['yf'], P['yr']))
    RIM['pgap'] = [(.0014, .003, 'Paint', True), (.0018, .024, 'Trim', True)]; RIM['pdoor'] = [(.0014, .003, 'Paint', True), (.0018, .045, 'Trim', True), (.030, .045, 'Trim', False), (.030, .10, 'Paint', False)]; RIM['parch'] = [(0, .0035, 'Paint', True), (-.004, .05, 'Trim', True)]
    def near_door(p): return abs(p.x) > .6 and (any(near_poly(d, (p.y, p.z), .012) for d in (cx.dF, cx.dR)))
    sk = keep_only(cx.S.bm.copy(), ('Paint', 'Trim', 'Interior')); walls = keep_only(sk.copy(), ('Trim', 'Interior')); keep_only(sk, ('Paint',)); set_cn(sk, F)
    rim(sk, F, lambda p, n, o: 'parch' if is_arch(p) else ('pdoor' if near_door(p) else (None if p.z < .56 else 'pgap')), RIM); B.add(sk); B.add(walls)
    for bm, nf, mat, k in ((cx.cowl, F, 'Trim', B), (cx.fuel, F, 'Paint', B)):
        set_cn(bm, nf); rim(bm, nf, lambda p, n, o: 'pgap', RIM)
        if mat != 'Paint': paint_all(bm, mat)
        k.add(bm)
    RIM['pdr'] = [(.0014, .0030, 'Paint', True), (.0018, .030, 'Trim', True), (-.030, .034, 'Paint', False), (-.030, .10, 'Paint', False)]; RIM['pfr'] = [(.0012, .0026, 'Paint', True), (.0016, .030, 'Trim', True)]
    for nm in cx.doors:
        K = pt['Door_' + nm]; bm = cx.doors[nm]; set_cn(bm, F); rim(bm, F, lambda p, n, o: 'pdr', RIM); K.add(bm); inn = decim(cx.door_in[nm], .30); K.add(offset_skin(inn, F, -.100, True), 'Interior'); inn.free()
        fr = cx.frames[nm]; f2 = fr.copy(); set_cn(fr, FC); rim(fr, FC, lambda p, n, o: 'pfr' if p.z > 1.30 else None, RIM)
        K.add(fr); K.add(offset_skin(f2, FC, -.028, True), 'Trim'); f2.free()
        G = pt['Glass_' + nm]; G.add(paint_all(cx.side[nm], 'Glass'), None, nf=FC); fq = cx.frit[nm]; G.add(paint_all(offset_skin(fq, FC, .0011), 'Trim'), None, nf=FC); G.add(paint_all(offset_skin(fq, FC, -.004, True), 'Trim')); fq.free()
    h = cx.hood; hi = h.copy(); set_cn(h, F); rim(h, F, lambda p, n, o: 'pgap', RIM); pt['Hood'].add(h); hi = decim(hi, .35); pt['Hood'].add(offset_skin(hi, F, -.026, True), 'Trim'); hi.free()
    t = cx.tail; tp = keep_only(t.copy(), ('Paint',)); tw = keep_only(t, ('Trim',)); set_cn(tp, F); rim(tp, F, lambda p, n, o: 'pgap' if p.z < 1.385 or abs(p.x) > .74 else None, RIM); pt['Trunk'].add(tp); pt['Trunk'].add(tw)
    for s in (1, -1): pt['Trunk'].quad('Trim', [(s * .768, 2.912, .82), (s * .768, 2.965, .82), (s * .768, 2.965, 1.39), (s * .768, 2.912, 1.39)][::s])
    pt['Trunk'].quad('Trim', [(-.768, 2.912, .820), (-.768, 2.965, .820), (.768, 2.965, .820), (.768, 2.912, .820)])
    pt['Trunk'].quad('Trim', [(-.768, 2.9115, .82), (.768, 2.9115, .82), (.768, 2.9115, .93), (-.768, 2.9115, .93)])
    for k, bm, fr, f in ((pt['Glass_Windshield'], cx.wind, cx.frit_w, FC), (pt['Glass_Rear'], cx.rglass, cx.frit_r, FC)): k.add(paint_all(bm, 'Glass'), None, nf=f); k.add(paint_all(offset_skin(fr, f, .0011), 'Trim'), None, nf=f); k.add(paint_all(offset_skin(fr, f, -.004, True), 'Trim'))
    rest = cx.rest; inn = rest.copy(); set_cn(rest, FC); RIM['pil'] = [(.0010, .0024, 'Paint', True), (.0014, .030, 'Trim', True)]; rim(rest, FC, lambda p, n, o: 'pil' if p.z > 1.33 else None, RIM); B.add(rest); B.add(offset_skin(inn, FC, -.028, True), 'Fabric'); inn.free(); log('pickup skins', B.tris)

def build_pickup():
    reset({'Paint': ((.06, .155, .30), .55, .28, 0, 'coat'), 'Leather': ((.11, .065, .04), 0, .5, 0, ''), 'Rim': ((.20, .20, .21), 1, .26, 0, ''), 'Caliper': ((.30, .30, .31), .8, .4, 0, '')}); cx = Cx(); cx.plan, cx.wrap, cx.can = pk_shape(); cx.F, cx.FC = cx.wrap.field(), cx.can.field(900); P = PK
    cx.parts = {n: Kit() for n in ('Body', 'Hood', 'Trunk', 'Door_FL', 'Door_FR', 'Door_RL', 'Door_RR', 'Bumper_F', 'Bumper_R', 'Glass_Windshield', 'Glass_Rear', 'Glass_FL', 'Glass_FR', 'Glass_RL', 'Glass_RR')}
    pk_cut(cx); pk_skins(cx)
    for fn in ('pk_front', 'pk_rear', 'pk_sides', 'pk_under', 'pk_interior'):
        if fn in globals(): globals()[fn](cx); log(fn, cx.parts['Body'].tris)
    top = lambda x, y, f=cx.F: f.ray((x, y, 4), (0, 0, -1))[0]
    piv = {'Body': (0, 0, 0), 'Hood': tuple(top(0, -1.262)), 'Trunk': (0, 2.965, .818), 'Door_FL': (.975, -.985, 1.0), 'Door_FR': (-.975, -.985, 1.0), 'Door_RL': (.975, .086, 1.0), 'Door_RR': (-.975, .086, 1.0), 'Bumper_F': (0, -2.70, .62), 'Bumper_R': (0, 2.98, .66)}
    objs = {}
    for n, k in cx.parts.items():
        if not len(k.bm.faces): continue
        if n.startswith('Glass'): c = [v.co for v in k.bm.verts]; piv[n] = tuple((max(p[i] for p in c) + min(p[i] for p in c)) / 2 for i in range(3))
        objs[n] = finish(k, n, piv[n], parent=objs.get('Door_' + n[-2:]) if n[-3:] in ('_FL', '_FR', '_RL', '_RR') and n.startswith('Glass') else None)
    for n, sg, y in (('FL', 1, P['yf']), ('FR', -1, P['yf']), ('RL', 1, P['yr']), ('RR', -1, P['yr'])):
        for suf, k in (('', wheel_truck(P['r'], P['w'], P['rr'])), ('_L1', wheel_lod(P['r'], P['w'], P['rr'], 6))):
            if sg < 0: k.bm.transform(MIRX); bmesh.ops.reverse_faces(k.bm, faces=k.bm.faces)
            o = finish(k, 'Wheel_' + n + suf, sharp=40)
            if suf: o.parent = objs['Wheel_' + n]
            else: o.location = (sg * P['x'], y, P['r'])
            objs['Wheel_' + n + suf] = o
    if 'pk_lod' in globals(): objs['Body_L1'] = finish(pk_lod(cx), 'Body_L1')
    objs['Seat'] = empty('Seat', getattr(cx, 'hip', (.42, -.18, .98))); bpy.context.view_layer.update(); ol = list(objs.values()); report('pickup', ol); cx.objs = objs; export_fbx(os.path.join(OUT, 'car_pickup.fbx'), ol)
    if os.environ.get('CHECK'): check_sheet('car_pickup', ol, os.environ['CHECK'], scale=7.2)
    elif not os.environ.get('NOREND'): preview_pickup(cx)
def preview_pickup(cx):
    o = cx.objs
    for n, ob in o.items():
        if n.endswith('_L1'): ob.hide_render = True
    stage(); fit = [x for n, x in o.items() if x.type == 'MESH' and not n.endswith('_L1')]; S = lambda *a, **k: shot('car_pickup', *a, **k)
    S('front', fit, -.75, .16); S('rear', fit, -2.45, .22); S('side', fit, -PI / 2, .03); S('front2', fit, -.10, .08); S('rear2', fit, PI, .14); S('top', fit, -2.3, .8)
    S('lights_front', fit, -.55, .12, (-.55, -2.6, .95), 2.9); S('lights_rear', fit, -2.65, .18, (-.4, 2.9, 1.0), 3.0); S('interior', fit, -1.75, .20, (.1, -.2, 1.3), 2.6, 36); S('wheel', fit, -1.3, .08, (-.95, -1.84, .5), 2.2)
BUILD['pickup'] = build_pickup


def pk_front(cx):
    F, FC, plan, pt, P, can = cx.F, cx.FC, cx.plan, cx.parts, PK, cx.can; B, BF, H = pt['Body'], pt['Bumper_F'], pt['Hood']
    front = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] + V((0, d, 0)))(F.ray((x, -6, z), (0, 1, 0))); top = lambda x, y, d=0.0: F.ray((x, y, 4), (0, 0, -1))[0] - V((0, 0, d))
    # ---- bumper: chrome blade over a black valance, fog pockets, tow hooks, intake
    sec = [(-.07, .792), (.022, .792), (.050, .784), (.066, .764), (.070, .742), (.070, .676), (.064, .655), (.046, .645), (.036, .632), (.036, .582), (.050, .566), (.056, .548), (.052, .510), (.030, .474), (-.07, .474)]
    b = band_solid(plan, sec, 0, plan.u_at_y(-2.352), 30, 'Chrome')
    for f in b.faces:
        if f.calc_center_median().z < .640: f.material_index = MI('Trim')
    cut = lambda q, y1, m='Trim': [(q_, y1) for q_ in (q,)] and (dens(rpoly(q, .014), .2), y1, m)
    for q, y1 in (([(.655, .668), (.850, .674), (.850, .740), (.655, .740)], -2.665), ([(.455, .664), (.560, .664), (.560, .746), (.455, .746)], -2.66), ([(-.40, .500), (.40, .500), (.36, .560), (-.36, .560)], -2.70)):
        for p in ((q, cx.mir(q)) if q[0][0] > 0 else (q,)):
            n = bool_bm(b, paint_all(cutter(dens(rpoly(p, .014), .2), -3.3, y1, 'Y'), 'Trim'), 'DIFFERENCE', keep=False); b.free(); b = n
    BF.add(bm_bevel(b, 0), None, None, False, 24)
    for s in (1, -1):
        lamp(BF, (s * .705, -2.715, .707), (0, -1, 0), .027, .04); lamp(BF, (s * .795, -2.695, .707), (s * .12, -1, 0), .027, .04)
        BF.sweep('Caliper', [(s * .5075, -2.67, .735), (s * .5075, -2.745, .733), (s * .5075, -2.775, .715), (s * .5075, -2.775, .693), (s * .5075, -2.745, .678), (s * .5075, -2.67, .676)], [(.012 * math.cos(a), .014 * math.sin(a)) for a in lin(0, 2 * PI, 9)[:-1]], (1, 0, 0))
        for sx in (.26, .60 + .0, .90):
            u = float(np.interp(sx, plan.x[:3000], plan.u[:3000])); x, y, nx, ny = [float(q) for q in plan.at(u)]; BF.add(bm_cyl(.0125, .0115, .0035, 16), 'Trim', T(x * 1 * s + s * nx * .0695, y + ny * .0695, .762 if sx < .65 else .70) @ align((s * nx, ny, 0)))
    BF.add(bm_box(.335, .014, .172, .004), 'Trim', T(0, -2.794, .700)); BF.quad('Plate', [(-.1525, -2.8022, .624), (.1525, -2.8022, .624), (.1525, -2.8022, .776), (-.1525, -2.8022, .776)], False, True); [BF.bolts('Chrome', [(sx, -2.802, .766)], (0, -1, 0), .006, .004) for sx in (-.12, .12)]
    BF.hull('Metal', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.40, -2.73, .478), (.36, -2.42, .40), (.40, -2.72, .466), (.36, -2.42, .388))], .004); [BF.box('Trim', (.05, .012, .10), (x, -2.70, .53), .003) for x in (-.24, -.08, .08, .24)]
    grille(BF, 'Mesh', dens(rpoly([(-.40, .500), (.40, .500), (.36, .560), (-.36, .560)], .01), .2), lambda x, z: V((x, -2.715, z)), (0, -1, 0), .026, .003, .008)
    # ---- grille shell: chrome surround, black inner frame, bars with mesh behind
    s0 = lambda x, z: front(x, z); B.add(frame_ring(cx.gr, s0, (0, -1, 0), [(.004, -.03), (.006, .010), (.000, .026), (-.012, .032), (-.026, .026), (-.032, .012), (-.034, -.06)]), 'Chrome', None, False, 30)
    inner = opoly(cx.gr, -.034); B.add(frame_ring(inner, s0, (0, -1, 0), [(.003, -.06), (.003, .010), (-.010, .010), (-.016, .0), (-.016, -.06)]), 'Trim', None, False, 30)
    grille(B, 'Mesh', opoly(cx.gr, -.04), lambda x, z: front(x, z, .050), (0, -1, 0), .034, .0042, .012, (.60, -.60), .25)
    def bar(z, h, d0, d1, mat, x1=.632, n=15):
        B.add(orient_out(bm_rings([[front(x, z + dz, dy) for dz, dy in ((h, d1), (h * .82, d0 + .004), (h * .45, d0), (-h * .45, d0), (-h * .82, d0 + .004), (-h, d1))] for x in lin(-x1, x1, n)])), mat, None, False, 30)
    for z in (.868, .918): bar(z, .0155, .002, .050, 'Trim')
    for z in (1.052, 1.102): bar(z, .0155, .002, .050, 'Trim')
    bar(.985, .038, -.014, .050, 'Trim'); bar(1.0265, .0050, -.0165, .03, 'Chrome'); bar(.9435, .0050, -.0165, .03, 'Chrome')
    for s in (1, -1):
        for z0, z1 in ((.842, .942), (1.028, 1.128)): B.add(orient_out(bm_rings([[front(s * x, z, dy) for x, dy in ((.615, .05), (.618, -.004), (.632, -.004), (.636, .05))] for z in lin(z0, z1, 4)])), 'Trim', None, False, 30)
    p = front(0, .985, -.016); badge(B, p, (0, -1, .02), .062); B.box('Trim', (.05, .02, .03), (0, front(0, .885).y - .004, .892), .006)
    # ---- headlights
    for lens, sg in zip(cx.hl, (1, -1)):
        B.add(pocket(decim(lens, .6), (-.42 * sg, .88, 0), .075, .93, 'Trim'), None, None, False, 30); set_cn(lens, F); B.add(paint_all(lens, 'Lens'))
    R0 = lambda x, z, d: (lambda h: (h[0] - V(h[1]) * d, h[1]))(F.ray((x, -6, z), (0, 1, 0)))
    def strip(pts, w, d, mat, crown=.003):
        Q = [R0(x, z, d) for x, z in pts]; rows = []
        for i, (p, n) in enumerate(Q): t = (Q[min(i + 1, len(Q) - 1)][0] - Q[max(i - 1, 0)][0]).normalized(); sd = n.cross(t).normalized() * w; rows.append([p + sd - n * .012, p + sd, p + n * crown, p - sd, p - sd - n * .012])
        B.add(orient_up(bm_sheet(rows), (.3, -1, 0)), mat, None, True)
    strip([(.950, 1.118), (.92, 1.1215), (.85, 1.124), (.78, 1.124), (.735, 1.1225), (.716, 1.112), (.708, 1.092), (.708, 1.02), (.708, .935), (.715, .912), (.734, .900), (.78, .898), (.85, .900), (.92, .905), (.950, .910)], .0072, .010, 'DRL')
    for z, r in ((1.066, .041), (.958, .041)):
        p = front(.784, z, .034); lamp(B, p, (0, -1, 0), r, .06); lamp(B, (-p.x, p.y, p.z), (0, -1, 0), r, .06); B.add(bm_box(.105, .02, .094, .012, 2), 'DarkMetal', T(p + V((0, .030, 0))), True)
        p = front(.878, z, .046); lamp(B, p, (.12, -1, 0), r * .74, .05); lamp(B, (-p.x, p.y, p.z), (-.12, -1, 0), r * .74, .05)
    strip([(.724, 1.012), (.80, 1.012), (.88, 1.012), (.93, 1.012)], .0045, .012, 'Chrome')
    for z in (.94, .98, 1.044, 1.084):
        w = wrap_path(cx, z, plan.of(3.45), plan.of(4.0), 5, .022); B.add(orient_up(bm_sheet([[p + V((0, 0, dz)) for p, n in w] for dz in (-.011, 0, .011)]), (.8, -.6, 0)), 'Signal', None, True)
    w = wrap_path(cx, 1.012, plan.of(3.3), plan.of(4.1), 6, .030); B.add(orient_up(bm_sheet([[p + V((0, 0, dz)) for p, n in w] for dz in (-.10, 0, .10)]), (.8, -.6, 0)), 'Reflector', None, True)
    # ---- hood vents, nozzles, wipers, cowl
    for s in (1, -1):
        for j in range(5):
            y = -2.02 + .062 * j; a = [top(s * x, y, -.004) for x in lin(.28, .46, 4)]; H.add(orient_out(bm_rings([[q + V((0, dy, dz)) for dy, dz in ((-.026, -.004), (-.020, .006), (.016, .012), (.024, .010), (.024, -.006))] for q in a])), 'Trim', None, False, 30)
        p, n = F.ray((s * .30, -1.36, 4), (0, 0, -1)); H.add(bm_box(.03, .018, .008, .003), 'Trim', stick(p + n * .002, n))
    H.add(orient_out(bm_rings([[front(x, 1.186, dy) + V((0, 0, dz)) for dy, dz in ((.030, -.004), (-.006, -.004), (-.010, .004), (-.006, .012), (.004, .016), (.030, .010))] for x in lin(-.78, .78, 25)])), 'Chrome', None, False, 30)
    def ws(c, t, d): q = can.pt(c, abs(t)); q = V((math.copysign(q.x, t) if t else 0, q.y, q.z)); p = FC.bvh.find_nearest(q)[0]; n = FC(p); return p + n * d, n
    for t0, c0, t1, c1, piv in ((.78, -1.125, .02, -1.10, (.50, -1.215)), (.0, -1.125, -.80, -1.09, (-.20, -1.245))):
        a = [ws(lerp(c0, c1, s), lerp(t0, t1, s), .014) for s in lin(0, 1, 13)]; B.add(bm_sweep([p for p, n in a], [(.006, -.012), (.004, .007), (-.004, .007), (-.006, -.012)], True, (0, -.6, .7)), 'Rubber'); B.add(bm_sweep([p + n * .012 for p, n in a], [(.007, 0), (0, .006), (-.007, 0), (0, -.004)], True, (0, -.6, .7)), 'Trim')
        m = a[6]; pv = top(piv[0], piv[1], -.012); B.tube('Trim', [pv, pv.lerp(m[0] + m[1] * .02, .5) + V((0, 0, .014)), m[0] + m[1] * .018], [.012, .010, .007], 8); B.cyl('Trim', pv - V((0, 0, .02)), pv + V((0, 0, .014)), .016, seg=14)
    for x0, x1 in ((-.60, -.25), (.25, .60)):
        for j in range(4): B.sweep('DarkMetal', [top(x0, -1.215 + j * .016, -.001), top(x1, -1.215 + j * .016, -.001)], [(-.004, 0), (0, .004), (.004, 0)], (0, 0, 1))
    # ---- engine bay
    B.box('DarkMetal', (.60, .62, .30), (0, -1.86, .74), .03); B.box('Trim', (.46, .56, .12), (0, -1.86, .95), .04); B.box('Caliper', (.20, .40, .012), (0, -1.86, 1.014), .004); B.box('Trim', (.18, .28, .20), (.42, -2.10, .84), .02); B.box('Trim', (.18, .20, .18), (-.42, -1.60, .86), .02); B.cyl('Metal', (-.43, -2.08, .80), (-.43, -2.08, 1.0), .07, seg=16); B.box('DarkMetal', (1.20, .06, .40), (0, -2.40, .88), .008); B.tube('Rubber', [(.20, -2.36, 1.0), (.24, -2.2, 1.02), (.20, -2.06, .96)], .028, 8)
def pk_rear(cx):
    F, plan, pt = cx.F, cx.plan, cx.parts; B, BR, TG = pt['Body'], pt['Bumper_R'], pt['Trunk']; rear = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] - V((0, d, 0)))(F.ray((x, 6, z), (0, -1, 0))); R0 = lambda x, z, d: (lambda h: (h[0] - V(h[1]) * d, h[1]))(F.ray((x, 6, z), (0, -1, 0)))
    # ---- taillights: clear lens, C-shaped guide, stacked modules
    for lens, sg in zip(cx.tl, (1, -1)):
        B.add(pocket(decim(lens, .6), (-.5 * sg, -.85, 0), .055, .92, 'Trim'), None, None, False, 30); set_cn(lens, F); B.add(paint_all(lens, 'Lens'))
    def strip(pts, w, d, mat, crown=.003):
        Q = [R0(x, z, d) for x, z in pts]; rows = []
        for i, (p, n) in enumerate(Q): t = (Q[min(i + 1, len(Q) - 1)][0] - Q[max(i - 1, 0)][0]).normalized(); sd = n.cross(t).normalized() * w; rows.append([p + sd - n * .012, p + sd, p + n * crown, p - sd, p - sd - n * .012])
        B.add(orient_up(bm_sheet(rows), (.3, 1, 0)), mat, None, True)
    strip([(.958, 1.300), (.93, 1.306), (.88, 1.308), (.856, 1.303), (.845, 1.290), (.8415, 1.26), (.8415, 1.12), (.8415, .97), (.845, .943), (.856, .930), (.88, .925), (.93, .927), (.958, .932)], .0075, .009, 'Taillight')
    for z0, z1, m in ((1.195, 1.275, 'Taillight'), (1.090, 1.170, 'Taillight'), (1.020, 1.068, 'Reflector'), (.958, .998, 'Signal')):
        a = [R0(x, z0, .024) for x in (.862, .89, .915, .94)]; b = [R0(x, z1, .024) for x in (.862, .89, .915, .94)]; rows = [[p + (q - p) * t + n * (.008 * math.sin(PI * t)) for (p, n), (q, _) in zip(a, b)] for t in (0, .25, .5, .75, 1)]; B.add(orient_up(bm_sheet(rows), (.2, 1, 0)), m, None, True)
        for t in (0, 1): c = a if t == 0 else b; B.add(bm_sweep([p for p, n in c], [(.003, -.012), (.003, .004), (-.003, .004), (-.003, -.012)], True, (0, 1, 0)), 'DarkMetal', None, True)
    for z in (.97, 1.05, 1.13, 1.21, 1.27):
        w = wrap_path(cx, z, plan.of(14.35), plan.of(14.95), 4, .020); B.add(orient_up(bm_sheet([[p + V((0, 0, dz)) for p, n in w] for dz in (-.030, .030)]), (1, .2, 0)), 'Taillight', None, True)
    # ---- tailgate: spoiler lip, handle, camera, badge, inner liner, hinges
    TG.add(orient_out(bm_rings([[V((x, 2.972, 1.398)) + V((0, dy, dz)) for dy, dz in ((-.06, .004), (-.055, .012), (.012, .010), (.028, .002), (.028, -.010), (.006, -.016), (.0, -.004))] for x in lin(-.766, .766, 15)])), 'Trim', None, False, 30)
    y = 2.9665; TG.box('Trim', (.26, .012, .085), (0, y + .003, 1.280), .004); TG.box('Trim', (.22, .020, .046), (0, y + .006, 1.288), .008); TG.box('Chrome', (.20, .008, .008), (0, y + .018, 1.270), .002); TG.cyl('Trim', (.10, y, 1.250), (.10, y + .014, 1.250), .010, seg=12); TG.cyl('Glass', (.10, y + .013, 1.250), (.10, y + .016, 1.250), .006, seg=10)
    badge(TG, (0, 2.9662, 1.035), (0, 1, 0), .062)
    for j in range(7): TG.box('Trim', (1.36, .010, .030), (0, 2.909, .97 + .055 * j), .004)
    for s in (1, -1): B.box('DarkMetal', (.03, .05, .05), (s * .782, 2.95, .835), .006); TG.tube('Metal', [(s * .765, 2.90, 1.10), (s * .772, 2.86, 1.16)], .005, 6)
    # ---- bumper with corner steps, plate recess, hitch
    ua = plan.u_at_y(2.872); sec = [(-.02, .792), (.030, .794), (.060, .790), (.080, .776), (.088, .756), (.088, .672), (.080, .646), (.056, .626), (.030, .612), (-.02, .604)]
    b = band_solid(plan, sec, ua, plan.L, 24, 'Chrome')
    for q, y1, m in (([(-.21, .640), (.21, .640), (.235, .786), (-.235, .786)], 3.018, 'Trim'),):
        n = bool_bm(b, paint_all(cutter(dens(rpoly(q, .014), .2), y1, 3.4, 'Y'), m), 'DIFFERENCE', keep=False); b.free(); b = n
    for sg in (1, -1): n = bool_bm(b, paint_all(cutter(dens(rpoly([(sg * .70, .690), (sg * .93, .690), (sg * .93, .745), (sg * .70, .745)], .014), .2), 2.985, 3.4, 'Y'), 'Trim'), 'DIFFERENCE', keep=False); b.free(); b = n
    BR.add(b, None, None, False, 24)
    for sx in (-.145, .145): BR.box('Trim', (.02, .03, .012), (sx, 3.028, .793), .003)
    BR.add(bm_box(.325, .010, .170, .003), 'Trim', T(0, 3.024, .712)); BR.quad('Plate', [(.1525, 3.0298, .636), (-.1525, 3.0298, .636), (-.1525, 3.0298, .788), (.1525, 3.0298, .788)], False, True); [BR.bolts('Chrome', [(sx, 3.0295, .776)], (0, 1, 0), .006, .004) for sx in (-.12, .12)]
    xs = lin(-.84, .84, 13); BR.add(orient_up(bm_sheet([[V((x, rear(min(abs(x), .9), 1.0).y + dy, .7962)) for dy in (.012, .058)] for x in xs]), (0, 0, 1)), 'Trim'); [BR.box('Rubber', (.10, .006, .004), (x, rear(abs(x), 1.0).y + dy, .7985), 0) for x in lin(-.78, .78, 9) for dy in (.024, .036, .048)]
    for sx in (.36, .56, .82): BR.add(bm_cyl(.0125, .0115, .0035, 16), 'Trim', T(sx, rear(sx, 1.0).y + (.0875 if sx < .7 else .084), .725 if sx < .7 else .765) @ align((0, 1, 0)), True)
    BR.box('DarkMetal', (1.10, .07, .07), (0, 2.90, .565), .008); BR.box('DarkMetal', (.076, .22, .076), (0, 2.98, .565), .006); BR.box('Trim', (.052, .01, .052), (0, 3.088, .565), 0); BR.box('DarkMetal', (.092, .020, .092), (0, 3.082, .565), .004) if False else BR.add(frame_ring([(-.046, .519), (.046, .519), (.046, .611), (-.046, .611)], lambda x, z: V((x, 3.085, z)), (0, 1, 0), [(0, -.02), (0, .006), (-.012, .006), (-.012, -.02)]), 'DarkMetal')
    BR.cyl('Trim', (.16, 2.96, .585), (.16, 3.03, .585), .030, seg=14); [BR.torus('DarkMetal', .022, .006, T(s * .11, 2.99, .515) @ Rm(0, PI / 2, 0), 16, 6) for s in (1, -1)]
    # ---- bed: rail caps, ribs, wheel wells, tie-downs
    for s in (1, -1):
        B.add(orient_out(bm_rings([[V((s * x, y, z)) for x, z in ((.775, 1.36), (.775, 1.402), (.785, 1.414), (.905, 1.414), (.925, 1.404))] for y in lin(1.135, 2.905, 10)])), 'Trim', None, False, 30)
        B.hull('Trim', [(s * x, y, z) for x, y, z in ((.81, 1.40, .915), (.81, 2.28, .915), (.60, 1.42, .915), (.60, 2.26, .915), (.81, 1.46, 1.12), (.81, 2.22, 1.12), (.615, 1.50, 1.09), (.615, 2.18, 1.09), (.635, 1.52, 1.115), (.635, 2.16, 1.115))], .02, False, 2)
        for y in (1.30, 2.02, 2.80): B.box('DarkMetal', (.012, .07, .07), (s * .794, y, 1.27), .003); B.torus('Metal', .026, .006, T(s * .780, y, 1.258) @ Rm(0, PI / 2, 0), 18, 6)
        for y in (1.24, 1.36, 2.36, 2.48, 2.60, 2.72, 2.84): B.box('Trim', (.012, .05, .42), (s * .797, y, 1.11), .004)
        B.box('DarkMetal', (.016, 1.60, .022), (s * .792, 2.03, 1.345), .003); B.box('Lens', (.004, .10, .02), (s * .793, 1.28, 1.20), 0)
    for x in lin(-.54, .54, 10): B.box('Trim', (.055, 1.70, .014), (x, 2.04, .930), .005)
    for x in lin(-.70, .70, 9): B.box('Trim', (.05, .012, .40), (x, 1.170, 1.11), .004)
    B.box('Taillight', (.28, .006, .014), (0, .985, 1.852), 0, (-.6, 0, 0)) if False else None
def pk_sides(cx):
    F, FC, can, plan, pt, P = cx.F, cx.FC, cx.can, cx.plan, cx.parts, PK; B = pt['Body']; X = lambda y, z: F.ray((3, y, z), (-1, 0, 0)); ra = P['ra']
    for y in (P['yf'], P['yr']):
        liner(B, y, P['r'], ra - .002, .56, .955, .50); x0 = P['x'] + P['w'] / 2 * .08; a = math.radians(14 if y < 0 else 166); caliper(B, (P['x'], y, P['r']), x0 - .052, x0 + .026, .135, .228, a, 1.2)
        # black arch moulding
        rows = []
        for an in lin(.125, PI - .125, 40):
            c, s = math.cos(an), math.sin(an); q = lambda r: (y + r * c, P['r'] + r * s); yy, zz = q(ra + .030); h = X(yy, max(zz, .60)); xs = h[0].x if h[0] is not None else .985
            rows.append([V((x, *q(r))) for x, r in ((xs - .075, ra - .010), (xs + .018, ra - .010), (xs + .026, ra - .002), (xs + .028, ra + .018), (xs + .018, ra + .058), (xs + .010, ra + .064), (xs - .012, ra + .066))])
        bm = bm_rings(rows, False, False, None, False); bm.normal_update(); mid = min(bm.faces, key=lambda f: (f.calc_center_median() - V((1.02, y, P['r'] + ra + .04))).length)
        if mid.normal.x < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        B.add(bm, 'Trim', None, True, 26)
        for an in lin(.10, PI - .10, 9): r = ra + .046; h = X(y + r * math.cos(an), max(P['r'] + r * math.sin(an), .6)); B.bolts('DarkMetal', [(h[0].x + .0195, y + r * math.cos(an), P['r'] + r * math.sin(an))], (1, 0, .0), .008, .005, 6, True)
    # side steps
    B.add(orient_out(bm_rings([[V((x, y, z)) for x, z in ((.90, .455), (1.015, .462), (1.030, .450), (1.030, .425), (1.015, .408), (.90, .412))] for y in (-1.24, -1.20, 1.22, 1.26)])), 'Trim', None, True, 30); B.box('Metal', (.004, 2.40, .020), (1.0315, 0, .437), 0, None, True)
    for yc in (-.50, .56): [B.box('Rubber', (.085, .56, .006), (.965, yc, .4635), .002, None, True)]; [B.box('Rubber', (.075, .012, .006), (.965, yc + dy, .467), 0, None, True) for dy in lin(-.24, .24, 7)]
    for y in (-1.0, -.1, .95): B.box('DarkMetal', (.30, .05, .03), (.79, y, .43), .006, (0, .12, 0), True)
    # belt mouldings, roof drip strips, B-pillar, antenna, shark fin
    for c0, c1, nm in ((-.80, .03, 'F'), (.13, .95, 'R')):
        pts = [(FC.bvh.find_nearest(can.pt(c_, 1.985))[0], V((1, 0, .2)).normalized()) for c_ in lin(c0, c1, 16)]
        for sg in (1, -1): seam(pt['Door_' + nm + ('L' if sg > 0 else 'R')], 'Chrome', [(V((p.x * sg, p.y, p.z)), V((n.x * sg, n.y, n.z))) for p, n in pts], .014, .006)
    for sg in (1, -1):
        dr = [FC.bvh.find_nearest(can.pt(c_, .93))[0] for c_ in lin(-.40, .93, 18)]; seam(B, 'Trim', [(V((p.x * sg, p.y, p.z)), V((.3 * sg, 0, 1)).normalized()) for p in dr], .022, .0015)
        bp = [FC.bvh.find_nearest(can.pt(.075, t))[0] for t in lin(1.08, 1.96, 8)]; seam(B, 'Trim', [(V((p.x * sg, p.y, p.z)), V((sg, 0, .15)).normalized()) for p in bp], .020, .0012)
    p, n = FC.ray((0, .72, 4), (0, 0, -1)); B.hull('Paint', [(dx, yy, zz) for dx in (-.022, .022) for yy, zz in ((.62, p.z - .01), (.82, p.z - .01))] + [(dx, yy, zz) for dx in (-.004, .004) for yy, zz in ((.77, p.z + .060), (.82, p.z + .054))], .005)
    p, n = F.ray((-.90, -1.36, 4), (0, 0, -1)); B.tube('Trim', [p, p + V((0, .10, .42)), p + V((0, .20, .74))], [.008, .004, .0025], 6); B.cyl('Trim', p - V((0, 0, .01)), p + V((0, .004, .03)), .018, .012, 12)
    p, n = FC.ray((0, 1.6, 1.86), (0, -1, 0)); B.add(bm_box(.34, .016, .020, .004), 'Trim', stick(p + n * .002, n)); B.add(bm_box(.28, .010, .006, .001), 'Taillight', stick(p + n * .012, n))
    # mirrors, handles, markers, door mouldings
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        K = Kit(); c = V((1.165, -.835, 1.455)); rings = []
        for t, f in ((-.056, .80), (-.048, .95), (-.02, 1), (.030, .97), (.052, .84), (.060, .62)):
            rings.append([c + V((x, -t, z)) for x, z in rpoly([(-.112 * f, -.172 * f), (.112 * f, -.172 * f), (.118 * f, .150 * f), (-.100 * f, .172 * f)], .035 * f, 3)])
        K.add(bm_rings(rings[::-1]), 'Trim', None, False, 34); K.add(orient_up(poly_wall(rpoly([(-.092, -.020), (.094, -.020), (.097, .132), (-.084, .148)], .018, 3), lambda x, z: c + V((x, .0572, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector'); K.add(orient_up(poly_wall(rpoly([(-.092, -.150), (.092, -.150), (.094, -.040), (-.092, -.040)], .016, 3), lambda x, z: c + V((x, .0572, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector')
        K.add(bm_box(.150, .010, .012, .003), 'Signal', T(c + V((.010, -.0585, .10)) ) @ Rm(0, .03, 0)); K.hull('Paint', [c + V((x, yy, z)) for x, z in ((-.085, .03), (.098, .03), (.100, .128), (-.080, .146)) for yy in (-.030, -.0615)], .010, False, 2)
        for z in (1.375, 1.535): pb = X(-.80, 1.28)[0] or V((.95, -.80, 1.28)); K.hull('Trim', [(x, y, zz) for x, y, zz in ((.912, -.83, z - .030 if z < 1.5 else z - .06), (.912, -.77, z - .030 if z < 1.5 else z - .06), (.912, -.83, z + .012 if z < 1.5 else z - .02), (.912, -.77, z + .012 if z < 1.5 else z - .02), (1.08, -.84, z - .016), (1.08, -.80, z - .016), (1.08, -.84, z + .016), (1.08, -.80, z + .016))], .006)
        K.hull('Trim', [(.902, y, z) for y, z in ((-.89, 1.312), (-.76, 1.318), (-.745, 1.48), (-.80, 1.42))] + [(.930, y, z) for y, z in ((-.88, 1.315), (-.77, 1.320), (-.758, 1.455), (-.80, 1.41))], .006); mirror_into(pt[nm], K, sg)
    for nm, sg, y in (('Door_FL', 1, -.085), ('Door_FR', -1, -.085), ('Door_RL', 1, .855), ('Door_RR', -1, .855)):
        K = Kit(); p, n = X(y, 1.150); M = stick(p, n); K.add(bm_box(.235, .072, .006, .002), 'Trim', M); K.add(bm_box(.205, .030, .022, .007, 2), 'Chrome', M @ T(0, .010, .020)); [K.add(bm_box(.022, .030, .026, .004), 'Chrome', M @ T(dx, .010, .008)) for dx in (-.092, .092)]
        if y < 0: K.add(bm_cyl(.009, .009, .004, 14), 'Metal', M @ T(.10, -.022, .003))
        y0, y1 = (-.90, .02) if y < 0 else (.13, .95); K.add(orient_out(bm_rings([[X(yy, .640)[0] + V((dx, 0, dz)) for dx, dz in ((-.004, .030), (.010, .024), (.016, 0), (.010, -.024), (-.004, -.030))] for yy in lin(y0, y1, 8)])), 'Trim', None, False, 30); mirror_into(pt[nm], K, sg)
    for s in (1, -1):
        p, n = F.ray((s * 3, -1.22, 1.10), (-s, 0, 0)); M = stick(p, n); B.add(bm_box(.20, .050, .006, .002), 'Trim', M); B.add(bm_box(.17, .012, .004, .001), 'Chrome', M @ T(0, .008, .004)); B.add(bm_box(.05, .012, .004, .001), 'Signal', M @ T(0, -.012, .004))
def pk_under(cx):
    B = cx.parts['Body']; P = PK
    B.hull('DarkMetal', [(x, y, z) for x in (.44, .54) for y, z in ((-2.55, .56), (-2.55, .46), (2.85, .60), (2.85, .50), (-1.2, .42), (-1.2, .54), (1.2, .42), (1.2, .54))], 0, True); [B.box('DarkMetal', (1.0, .10, .08), (0, y, .50), .008) for y in (-2.45, -.9, .3, 1.2, 2.7)]
    B.cyl('DarkMetal', (-.74, P['yr'], .42), (.74, P['yr'], .42), .055, seg=14); B.sphere('DarkMetal', .15, (0, P['yr'], .42), (1, .9, 1), 14, 10); B.cyl('Metal', (0, -.8, .50), (0, 1.70, .44), .04, seg=12)
    for s in (1, -1):
        B.tube('DarkMetal', [(s * .60, 1.14, .46), (s * .60, 1.5, .37), (s * .60, 1.84, .345), (s * .60, 2.2, .40), (s * .60, 2.55, .52)], .026, 6); B.cyl('Metal', (s * .50, 1.70, .70), (s * .62, 1.80, .40), .026, seg=10)
        B.hull('DarkMetal', [(s * x, y, z) for x, y, z in ((.36, -1.98, .40), (.36, -1.70, .40), (.76, -1.86, .33), (.76, -1.82, .33), (.36, -1.98, .36), (.36, -1.70, .36), (.76, -1.84, .30))]); B.cyl('DarkMetal', (s * .58, -1.84, .34), (s * .52, -1.84, .78), .04, seg=12); B.cyl('DarkMetal', (s * .56, P['yf'], .42), (s * .78, P['yf'], .42), .07, seg=14)
    B.box('DarkMetal', (.60, .50, .16), (0, -1.70, .42), .03); B.box('Trim', (.34, 1.1, .20), (.22, .62, .48), .03); B.tube('Metal', [(-.25, -1.2, .42), (-.28, .2, .42), (-.30, 1.1, .46)], .035, 10); B.cyl('Metal', (-.30, .3, .43), (-.30, .95, .44), .10, seg=16); B.tube('Metal', [(-.30, 1.0, .44), (-.42, 1.45, .66), (-.46, 2.2, .66), (-.62, 2.60, .52), (-.70, 2.86, .50)], .035, 10); B.lathe('Chrome', [(0, .042), (.14, .046), (.14, .038), (.02, .034), (.02, 0)], T(-.70, 2.84, .50) @ align((-.25, 1, -.05)), 18)
    B.add(bm_torus(.30, .105, 24, 8), 'Rubber', T(0, 2.36, .60)); B.cyl('DarkMetal', (0, 2.36, .56), (0, 2.36, .64), .22, seg=18)
    B.quad('Trim', [(-.90, -1.1, .595), (-.90, 1.08, .595), (.90, 1.08, .595), (.90, -1.1, .595)])
def pk_interior(cx):
    B = cx.parts['Body']; hip = cx.hip = V((.42, -.17, .985)); fl = .602; hx = hip.x
    B.quad('Fabric', [(-.88, -1.05, fl), (.88, -1.05, fl), (.88, 1.02, fl), (-.88, 1.02, fl)])
    # dashboard
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.87, -1.10, 1.06), (.87, -1.08, 1.275), (.86, -.84, 1.292), (.86, -.78, 1.255), (.86, -.76, 1.15), (.85, -.84, 1.00), (.85, -1.05, .96))], .028, False, 2)
    B.add(orient_up(bm_sheet([[V((x, y, z + .010 * (1 - (x / .85)**2))) for x in lin(-.85, .85, 9)] for y, z in ((-1.20, 1.285), (-1.02, 1.290), (-.86, 1.298))])), 'Interior')
    B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.855, -.765, 1.225), (.855, -.745, 1.205), (.855, -.748, 1.165), (.855, -.79, 1.15), (.855, -.79, 1.235))], .008); B.hull('Chrome', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.85, -.744, 1.150), (.85, -.744, 1.143), (.85, -.77, 1.143), (.85, -.77, 1.150))])
    B.hull('Interior', [(hx + dx, y, z) for dx, y, z in ((-.22, -.95, 1.28), (.22, -.95, 1.28), (-.20, -.74, 1.31), (.20, -.74, 1.31), (-.22, -.78, 1.20), (.22, -.78, 1.20), (-.17, -.76, 1.365), (.17, -.76, 1.365), (-.17, -.95, 1.36), (.17, -.95, 1.36))], .014, False, 2); B.add(bm_box(.34, .012, .125, .004), 'Trim', T(hx, -.742, 1.272) @ Rm(-.14, 0, 0)); B.add(bm_quad([(.16, .0068, -.055), (-.16, .0068, -.055), (-.16, .0068, .055), (.16, .0068, .055)], True), 'Screen', T(hx, -.742, 1.272) @ Rm(-.14, 0, 0))
    M = T(0, -.748, 1.245) @ Rm(-.16, 0, 0); B.add(bm_box(.31, .018, .205, .008), 'Trim', M); B.add(bm_quad([(.145, .0098, -.092), (-.145, .0098, -.092), (-.145, .0098, .092), (.145, .0098, .092)], True), 'Screen', M)
    for x in (.215, -.215, .80, -.80):
        for dz in (0,): B.add(bm_box(.085, .016, .120, .006), 'Trim', T(x, -.752, 1.215)); [B.add(bm_box(.074, .008, .010), 'DarkMetal', T(x, -.743, 1.215 + q)) for q in (-.036, -.012, .012, .036)]
    for i in range(6): B.add(bm_cyl(.018, .016, .016, 16), 'Chrome' if i in (0, 5) else 'Trim', T(-.13 + .052 * i, -.748, 1.098) @ align((0, 1, 0)))
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.16, -.90, 1.04), (.16, -.76, 1.04), (.16, -.70, .90), (.17, .10, .90), (.17, .16, .86), (.18, -.90, fl), (.18, .18, fl))], .02, False, 2); B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.155, -.22, .90), (.155, .14, .90), (.145, -.20, .955), (.145, .13, .955))], .016, False, 2); B.cyl('Trim', (.07, -.50, .90), (.07, -.50, .915), .042, seg=18); B.cyl('Trim', (.07, -.38, .90), (.07, -.38, .915), .042, seg=18); B.hull('Trim', [(-.07 + dx, y, z) for dx, y, z in ((-.02, -.50, .90), (.02, -.50, .90), (-.022, -.46, 1.0), (.022, -.46, 1.0), (-.02, -.42, .90), (.02, -.42, .90))], .008)
    steering_wheel(B, (hx, -.655, 1.205), .34, .192, 'Leather', 'Interior', False)
    for dx, w in ((-.10, .07), (.07, .06)): B.add(bm_box(w, .012, .10, .004), 'Metal', T(hx + dx, -.93, .74) @ Rm(.45, 0, 0)); B.tube('Trim', [(hx + dx, -.94, .77), (hx + dx, -1.02, .95)], .010, 6)
    path = [(-.40, .010, .235, .006), (-.385, .055, .255, .014), (-.32, .070, .262, .026), (-.18, .050, .262, .038), (-.05, .015, .255, .048), (.05, .005, .25, .050), (.12, .035, .25, .058), (.155, .12, .25, .070), (.18, .25, .258, .070), (.205, .38, .262, .058), (.225, .49, .255, .040), (.238, .555, .22, .020)]
    for s in (1, -1):
        M = T(s * hip.x, hip.y, hip.z - .02); seat_loft(B, M, path, 9, .085, ('Leather', 'Fabric', 'Interior'), .50, (2, 9)); B.add(bm_box(.46, .46, .20, .02), 'Interior', M @ T(0, -.10, -.20)); B.hull('Leather', [M @ V(p) for p in [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.13, .22, .62), (.14, .30, .62), (.12, .225, .79), (.12, .30, .79), (.14, .205, .70))]], .02, False, 2); [B.add(bm_cyl(.008, .008, .10, 8), 'Metal', M @ T(dx, .262, .55)) for dx in (-.06, .06)]
        belt(B, [((s * .80, hip.y + .26, 1.50), (-s, -.3, 0)), ((s * .60, hip.y + .20, 1.42), (-s * .3, -1, .2)), ((s * .42, hip.y + .10, 1.22), (0, -1, .2)), ((s * .28, hip.y + .03, 1.03), (0, -1, .4))], .046, 'Fabric', .030); B.box('Trim', (.02, .05, .09), (s * .86, hip.y + .28, 1.50), .006)
    rb = [(-.42, .02, .74, .004), (-.40, .06, .76, .010), (-.28, .07, .77, .016), (-.05, .03, .77, .020), (.04, .03, .77, .022), (.085, .08, .77, .022), (.11, .22, .77, .020), (.14, .40, .76, .016), (.16, .50, .74, .010)]; M = T(0, .80, .975); seat_loft(B, M, rb, 13, .07, ('Leather', 'Fabric', 'Interior'), .72, (2, 6)); B.box('Interior', (1.50, .40, .26), (0, .66, .74), .02)
    for x in (-.48, 0, .48): B.hull('Leather', [M @ V((x + dx, y, z)) for dx, y, z in ((-.12, .15, .50), (.12, .15, .50), (-.12, .21, .50), (.12, .21, .50), (-.11, .155, .66), (.11, .155, .66), (-.11, .21, .66), (.11, .21, .66))], .02, False, 2)
    p = cx.can.pt(-.36, 0); B.hull('Trim', [(sx * x, p.y + yy, p.z + z) for sx in (1, -1) for x, yy, z in ((.13, .10, -.075), (.13, .125, -.075), (.12, .10, -.145), (.12, .125, -.145))], .008); B.add(bm_quad([(.12, 0, -.140), (-.12, 0, -.140), (-.125, 0, -.080), (.125, 0, -.080)]), 'Reflector', T(0, p.y + .1262, p.z)); B.tube('Trim', [(0, p.y + .05, p.z - .03), (0, p.y + .11, p.z - .09)], .010, 8)
    for s in (1, -1): B.add(bm_box(.46, .15, .012, .004), 'Fabric', T(s * .38, -.22, 1.865))
    X = lambda y, z: (cx.F.ray((3, y, z), (-1, 0, 0))[0] or V((.97, 0, 0))).x - .100
    for nm, sg, y0, y1 in (('Door_FL', 1, -.82, -.02), ('Door_FR', -1, -.82, -.02), ('Door_RL', 1, .18, .88), ('Door_RR', -1, .18, .88)):
        K = Kit(); ym = (y0 + y1) / 2; K.hull('Leather', [(X(ym, 1.0) + dx, y, z) for y in (y0 + .12, y1 - .06) for dx, z in ((.01, .90), (.01, 1.02), (-.070, .955), (-.070, 1.01))], .016, False, 2); K.hull('Leather', [(X(y, z) + dx, y, z) for y, z in ((y0, 1.10), (y0, 1.24), (y1, 1.10), (y1, 1.24)) for dx in (.012, -.010)], .006); K.box('Chrome', (.014, .11, .020), (X(ym, 1.07) - .008, y0 + .16, 1.065), .004); K.hull('Interior', [(X(ym, .72) + dx, y, z) for y in (y0 + .06, y1 - .10) for dx, z in ((.01, .64), (.01, .78), (-.055, .66), (-.065, .77))], .012)
        K.add(bm_cyl(.085, .08, .012, 24), 'Trim', T(X(y0 + .16, .78) + .004, y0 + .16, .84) @ align((-1, 0, 0))); [K.box('Trim', (.030, .030, .008), (X(ym, 1.0) - .040, y0 + .22 + .045 * j, 1.018), .002) for j in range(3)]; mirror_into(cx.parts[nm], K, sg)
def pk_lod(cx):
    P, F, FC, plan, can = PK, cx.F, cx.FC, cx.plan, cx.can; K = Kit(); S = Skin(cx.wrap.solid(np.array(sorted(set(np.round(np.concatenate([np.linspace(0, plan.of(5), 14), np.linspace(plan.of(5), plan.of(11), 12), np.linspace(plan.of(11), plan.of(11.4), 3), np.linspace(plan.of(11.4), plan.of(13.4), 7), np.linspace(plan.of(13.4), plan.L, 12)]), 5)))), .4), F); C = Skin(can.solid(np.array([-1.32, -1.2, -1.0, -.8, -.6, -.47, -.40, -.3, 0, .4, .8, .92, .97, 1.0, 1.04, 1.072, 1.09]), .7), FC); ra = P['ra']; mir = cx.mir
    for sg in (1, -1):
        for y in (P['yf'], P['yr']): S.sub(cutter([(y + ra * math.cos(a), P['r'] + ra * math.sin(a)) for a in lin(0, 2 * PI, 25)[:-1]], *((.55, 1.4) if sg > 0 else (-1.4, -.55)), 'X'))
    S.sub(cutter([(-3.2, -1), (-2.30, -1), (-2.30, .70), (-2.40, .795), (-3.2, .795)], -1.4, 1.4, 'X')); S.sub(cutter([(3.4, -1), (2.87, -1), (2.87, .800), (3.4, .800)], -1.4, 1.4, 'X'))
    for q in (simp(cx.hlp), mir(simp(cx.hlp))): zone(S, cutter(q, -3.2, -2.36, 'Y'), 'Headlight', K, F)
    zone(S, cutter(simp(cx.gr), -3.2, -2.45, 'Y'), 'Mesh', K, F)
    for q in (simp(cx.tlp), mir(simp(cx.tlp))): zone(S, cutter(q, 2.80, 3.3, 'Y'), 'Taillight', K, F)
    S.sub(paint_all(cutter(simp(cx.bed), .925, 2, 'Z'), 'Trim')); S.sub(paint_all(cutter([(1.092, .2), (1.116, .2), (1.116, 2.2), (1.092, 2.2)], -1.4, 1.4, 'X'), 'Trim')); zone(S, cutter(simp(cx.cowl_p), .9, 1.7, 'Z'), 'Trim', K, F)
    sk = S.skin(('Paint', 'Trim')); set_cn(sk, F, ('Paint',)); K.add(sk)
    zone(C, cutter(simp(cx.ws), 1.0, 2.2, 'Z'), 'Glass', K, FC); zone(C, cutter(simp(cx.rw), .9, 1.4, 'Y'), 'Glass', K, FC)
    for sg in (1, -1):
        for w in (cx.wF, cx.wR): zone(C, cutter(simp(w), *((.45, 1.4) if sg > 0 else (-1.4, -.45)), 'X'), 'Glass', K, FC)
    K.add(C.skin(), None, nf=FC); G = can.solid(np.array([-1.2, -.8, -.47, -.3, .4, .92, 1.0, 1.06]), .4); drop(G, (CUT,)); K.add(offset_skin(G, FC, -.04), 'Interior'); G.free()
    for y in (P['yf'], P['yr']): liner(K, y, P['r'], ra - .002, .56, .955, .50, 'Trim', 12)
    sec = [(-.07, .79), (.05, .784), (.07, .74), (.064, .655), (.036, .632), (.054, .55), (-.07, .474)]; b = band_solid(plan, sec, 0, plan.u_at_y(-2.352), 11, 'Chrome')
    for f in b.faces:
        if f.calc_center_median().z < .64: f.material_index = MI('Trim')
    K.add(b); K.add(band_solid(plan, [(-.02, .79), (.06, .79), (.088, .756), (.08, .646), (-.02, .604)], plan.u_at_y(2.872), plan.L, 9, 'Chrome'))
    K.hull('Trim', [(x, y, z) for x in (.90, 1.03) for y in (-1.24, 1.24) for z in (.41, .46)], 0, True); K.hull('Trim', [(x, y, z) for x in (1.06, 1.27) for y in (-.89, -.78) for z in (1.29, 1.62)], .02, True); K.hull('Trim', [(x, -.80, z) for x in (.92, 1.08) for z in (1.35, 1.40)] + [(x, -.84, z) for x in (.92, 1.08) for z in (1.35, 1.40)], 0, True); K.box('DarkMetal', (1.0, 4.9, .10), (0, .1, .52))
    K.quad('Plate', [(-.1525, -2.80, .624), (.1525, -2.80, .624), (.1525, -2.80, .776), (-.1525, -2.80, .776)], False, True); K.quad('Plate', [(.1525, 3.078, .640), (-.1525, 3.078, .640), (-.1525, 3.078, .785), (.1525, 3.078, .785)], False, True); log('LOD tris', K.tris); return K

# ================================================================== electric roadster with a cold-gas thruster pack (hidden car); same node contract as the supercar
RD = dict(yf=-1.36, yr=1.36, rf=.345, rr=.362, wf=.265, wr=.325, xf=.835, xr=.828, kf=.262, kr=.268)
RD_MATS = {'Paint': ((.50, .515, .54), .75, .24, 0, 'coat'), 'Leather': ((.62, .60, .57), 0, .45, 0, ''), 'Rim': ((.20, .20, .21), 1, .24, 0, ''), 'Caliper': ((.55, .02, .02), .2, .35, 0, ''),
           'Nozzle': ((.36, .30, .27), 1, .24, 0, ''), 'Gold': ((.95, .64, .22), 1, .18, 0, '')}
def rd_shape():
    plan = Plan([(0, -2.120), (.36, -2.092), (.645, -2.005), (.838, -1.862), (.934, -1.700), (.966, -1.53), (.976, -1.33), (.960, -1.02), (.925, -.70), (.908, -.25), (.915, .20), (.935, .52), (.968, .85), (.995, 1.15), (1.0, 1.38), (.982, 1.66), (.925, 1.89), (.775, 2.055), (.43, 2.118), (0, 2.130)])
    rows = [
        dict(d={0: -.30, 3: -.22, 8: -.10, 14: -.15, 17: -.30, 19: -.35}, z={0: .115, 6: .12, 8: .112, 14: .14, 16: .20, 19: .25}),
        dict(d={0: 0, 2: 0, 4: -.02, 6: -.02, 8: -.002, 10: 0, 14: -.02, 16: -.03, 19: -.03}, z={0: .125, 4: .13, 6: .15, 8: .12, 11: .12, 14: .16, 15: .18, 16: .215, 17: .265, 18: .315, 19: .325}, h=.012),
        dict(d={0: 0, 4: 0, 6: 0, 8: .018, 11: .020, 14: 0, 16: .008, 19: .01}, z={0: .20, 4: .215, 6: .25, 8: .205, 11: .212, 14: .27, 16: .33, 17: .365, 19: .395}, h=.010),
        dict(d={0: -.012, 3: -.008, 6: .002, 7.4: -.018, 8.5: -.052, 9.5: -.062, 10.5: -.062, 11.5: -.046, 12.3: -.012, 14: .002, 16: 0, 19: .004}, z={0: .30, 4: .33, 6: .38, 8: .32, 11: .345, 14: .40, 16: .46, 19: .49}),
        dict(d={0: -.014, 3: -.004, 6: .004, 8: .002, 9: -.002, 10: -.008, 11: -.014, 12: -.004, 13: .002, 14: .004, 16: -.002, 19: 0}, z={0: .41, 3: .46, 6: .585, 8: .56, 11: .60, 12: .63, 14: .66, 16: .65, 19: .64}, h={0: .05, 5: .06, 7.5: .016, 10: .014, 12: .03, 14: .06, 16: .02, 17: .012, 19: .012}),
        dict(d={0: -.034, 4: -.018, 6: -.008, 8: -.032, 10: -.042, 11: -.040, 12.4: -.016, 14: -.010, 15: -.018, 16: -.040, 17: -.055, 19: -.060}, z={0: .47, 3: .54, 4: .61, 6: .70, 8: .68, 11: .71, 14: .78, 16: .76, 19: .745}),
        dict(d={0: -.075, 2: -.062, 4: -.040, 6: -.036, 8: -.034, 10: -.038, 12: -.036, 14: -.040, 16: -.016, 17: 0, 19: .012}, z={0: .520, 2: .550, 3: .606, 4: .688, 5: .742, 6: .772, 7: .762, 8: .754, 9: .772, 10: .800, 12: .855, 13: .880, 14: .890, 15: .895, 16: .905, 17: .920, 19: .930}, h={0: .05, 3: .035, 6: .04, 8: .013, 10: .013, 12: .02, 14: .04, 15: .03, 16: .010, 19: .008}),
        dict(d={0: -.19, 3: -.155, 4: -.145, 6: -.150, 8: -.12, 10: -.13, 12: -.165, 14: -.20, 16: -.175, 17: -.14, 19: -.13}, z={0: .572, 2: .610, 3: .684, 4: .772, 5: .824, 6: .846, 7: .820, 8: .795, 9: .806, 10: .834, 12: .912, 13: .945, 14: .955, 15: .945, 16: .925, 17: .912, 19: .905}, h={0: .08, 3: .06, 4: .04, 6: .035, 7.5: .06, 9: .09, 12: .09, 14: .09, 19: .09})]
    zc = Cv([(-1.93, .572), (-1.75, .642), (-1.5, .712), (-1.2, .762), (-1.0, .786), (-.5, .80), (0, .83), (1, .86), (1.5, .87), (1.9, .885), (2.0, .902)], .08); dA = Cv([(-2.2, 0), (-1.92, .003), (-1.6, .011), (-1.1, .014), (-.8, 0), (2.4, 0)], .05)
    wrap = Wrap(plan, rows, zc, lambda t, y: .5 * t**2.2 + .5 * t**6, tops=(.88, .70, .56, .30, 0), dome=lambda t, y: dA(y) * (1 - np.clip((t - .56) / .14, 0, 1)), hts={.56: lambda u: np.full(len(u), .014)},
                fan=Cv([(plan.of(i), q) for i, q in {0: 0, 1: .10, 2: .20, 3: .27, 4: .27, 5: .20, 6: .11, 7.5: 0, 14.5: 0, 15: -.02, 16: -.10, 17: -.16, 18: -.10, 19: 0}.items()], .05))
    can = Canopy(zr=[(-1.20, .70), (-1.06, .790), (-.9, .874), (-.6, 1.006), (-.3, 1.110), (-.1, 1.160), (.1, 1.188), (.3, 1.195), (.55, 1.180), (.9, 1.124), (1.3, 1.034), (1.7, .944), (1.9, .902), (2.0, .878)],
                 xr=[(-1.20, .72), (-1.06, .69), (-.6, .610), (-.3, .562), (0, .535), (.4, .518), (.8, .497), (1.2, .462), (1.6, .425), (2.0, .40)],
                 zl=[(-1.20, .70), (-1.06, .788), (-.6, .952), (-.3, 1.050), (-.1, 1.098), (.1, 1.126), (.3, 1.133), (.6, 1.112), (.9, 1.060), (1.3, .984), (1.7, .914), (1.9, .884), (2.0, .866)],
                 xb=[(-1.20, .74), (-1.06, .75), (-.5, .80), (0, .815), (.5, .786), (1, .712), (1.5, .60), (2.0, .50)], zb=[(-1.20, .68), (-1.06, .778), (-.5, .812), (0, .832), (.5, .866), (1.0, .895), (1.5, .888), (2.0, .84)],
                 bow=[(-1.20, .34), (-1.06, .32), (-.5, .22), (-.1, .12), (.3, .02), (.6, 0), (2.0, 0)], hold=[(-1.2, .012), (.2, .014), (.8, .018), (2.0, .026)], bulge=[(-1.2, 0), (-.5, .012), (1.4, .012), (2.0, .004)])
    return plan, wrap, can
def rd_cols(plan):
    u = [0.0]
    while u[-1] < plan.L: x, y, nx, ny = plan.at(u[-1]); u.append(u[-1] + (.050 if y < -1.75 or y > 1.78 else .072))
    u = np.array(u); return u * plan.L / u[-1]
def rd_thrusters(cx):
    """Exit centre, direction, exit radius and bell length of every nozzle."""
    F = cx.F; rear = lambda x, z: F.ray((x, 6, z), (0, -1, 0))[0].y; fr = lambda x, z: F.ray((x, -6, z), (0, 1, 0))[0].y; t = {}
    for n, (x, z) in (('R0', (.222, .554)), ('R1', (-.222, .554)), ('R2', (.222, .446)), ('R3', (-.222, .446))): t[n] = (V((x, rear(x, z) - .014, z)), V((0, 1, 0)), .055, .085)
    t['R4'] = (V((0, rear(0, .500) - .004, .500)), V((0, 1, 0)), .085, .105)
    for n, x in (('F0', .40), ('F1', -.40)): t[n] = (V((x, fr(x, .305) + .010, .305)), V((0, -1, 0)), .040, .062)
    for n, s, y in (('L0', 1, -.862), ('L1', 1, .842), ('S0', -1, -.862), ('S1', -1, .842)): d = V((s * .86, 0, -.51)).normalized(); p = F.ray((s * 3, y, .168), (-s, 0, 0))[0]; t[n] = (p - d * .006, d, .040, .060)
    for n, x, y, z, L in (('D0', .50, -1.880, .108, .055), ('D1', -.50, -1.880, .108, .055), ('D2', .50, 1.835, .124, .050), ('D3', -.50, 1.835, .124, .050)): t[n] = (V((x, y, z)), V((0, 0, -1)), .040, L)
    return t
def nozzle(k, p, d, R, L, seg=26, bolts=6):
    """Real bell: outer skin, rolled lip, inner bell down to a dark throat, injector ring, mounting collar."""
    M = T(p) @ align(d); w = min(.0035, R * .07); big = R > .05; prof = [(-L, .40 * R), (-.60 * L, .66 * R), (-.28 * L, .865 * R), (-.02 * L, R - .0005), (.0012, R - w * .5), (.0, R - w), (-.14 * L, .935 * R - w), (-.34 * L, .83 * R - w), (-.58 * L, .67 * R - w), (-.80 * L, .49 * R - w * .5), (-.94 * L, .36 * R)]
    k.lathe('Nozzle', prof, M, seg); k.lathe('DarkMetal', [(-.94 * L, .36 * R), (-1.02 * L, .30 * R)], M, seg); k.lathe('Trim', [(-1.02 * L, .30 * R), (-1.02 * L, 0)], M, 12); k.lathe('Gold', [(-.985 * L, .20 * R), (-.955 * L, .15 * R), (-.955 * L, 0)], M, 10)
    if not big: return
    k.lathe('Gold', [(-.70 * L, .585 * R), (-.69 * L, .64 * R), (-.65 * L, .66 * R), (-.64 * L, .640 * R)], M, seg); k.lathe('DarkMetal', [(-1.10 * L, .40 * R), (-1.10 * L, .62 * R), (-1.0 * L, .64 * R), (-.93 * L, .44 * R)], M, seg)
    for i in range(bolts): a = 2 * PI * i / bolts; k.bolts('Metal', [M @ V((.52 * R * math.cos(a), .52 * R * math.sin(a), -.945 * L))], d, max(.0028, .05 * R), .004)
def cup(k, p, d, R, depth, mat='Trim', seg=24):
    """Inward-facing round recess behind a nozzle."""
    k.lathe(mat, [(.0, R), (-depth, R), (-depth, 0)], T(p) @ align(d), seg)

def rd_cut(cx):
    plan, wrap, can, F, FC, P = cx.plan, cx.wrap, cx.can, cx.F, cx.FC, RD; S = cx.S = Skin(wrap.solid(rd_cols(plan)), F); C = cx.C = Skin(can.solid(np.linspace(can.c0, can.c1, 50)), FC); pt = cx.parts; B = pt['Body']; cx.thr = rd_thrusters(cx)
    Raf, Rar = P['rf'] + .040, P['rr'] + .042; cx.Raf, cx.Rar = Raf, Rar; mirp = cx.mirp = lambda q: [(-x, z) for x, z in q][::-1]; mk = lambda c, m: paint_all(c, m)
    for poly, d in (([(-3, -.5), (-1.64, -.5), (-1.68, .46), (-1.80, .52), (-2.0, .48), (-3, .48)], -.115), ([(3, .20), (1.80, .20), (1.80, .58), (1.92, .60), (3, .60)], -.15), ([(3, .70), (1.66, .70), (1.66, .895), (3, .895)], -.07)):
        c = keep_only(bool_bm(S.bm, cutter(poly, *((-.80, .80) if poly[0][1] != .70 else (-1.2, 1.2)), 'X'), 'INTERSECT', keep=False), ('Paint',)); c = decim(c, .30); B.add(offset_skin(c, F, d), 'Trim'); c.free()
    for sg in (1, -1):
        for y, r, rc in ((P['yf'], P['rf'], Raf), (P['yr'], P['rr'], Rar)): S.sub(cutter([(y + rc * math.cos(a), r + rc * math.sin(a)) for a in lin(0, 2 * PI, 73)[:-1]], *((.50, 1.4) if sg > 0 else (-1.4, -.50)), 'X'))
    # sill nozzle recesses (walls stay), front nozzle openings
    for n in ('L0', 'L1', 'S0', 'S1'): p, d, r, L = cx.thr[n]; c = bm_cyl(r + .009, r + .009, .22, 28); c.transform(T(p - d * .085) @ align(d)); S.sub(mk(c, 'Trim'))
    cx.fc = [[(s * .40 + .051 * math.cos(a), .305 + .051 * math.sin(a)) for a in lin(0, 2 * PI, 29)[:-1]] for s in (1, -1)]
    # headlights
    HL = [(1.55, 6.28), (2.4, 6.18), (3.2, 6.15), (4.1, 6.18), (4.95, 6.34), (5.30, 6.46), (4.85, 6.54), (3.9, 6.55), (3.0, 6.55), (2.2, 6.54), (1.65, 6.44)]
    hp = [sp_rowpts(wrap, plan, i, k) for i, k in HL]; HD = cx.HD = V((.50, -.62, .60)).normalized(); M = frame_to(HD); I = M.inverted(); L_ = [I @ p for p in hp]; zc = sum(p.z for p in L_) / len(L_); poly = poly_smooth([(p.x, p.y) for p in L_], 66)
    def hprism(g, sg):
        b = bm_prism(opoly(poly, g), zc - .28, zc + .5); b.transform(M)
        if sg < 0: b.transform(MIRX); bmesh.ops.reverse_faces(b, faces=b.faces)
        return paint_all(b, CUT)
    cx.hprism = hprism; cx.hl = []
    for sg in (1, -1): cx.hl.append(keep_only(bool_bm(S.bm, hprism(-.0012, sg), 'INTERSECT', keep=False), ('Paint',))); S.sub(hprism(.0012, sg))
    # rear blade in its gloss-black band, nozzle bay
    blade = dens(rpoly([(-.60, .838), (.60, .838), (.850, .841), (.876, .829), (.886, .790), (.898, .780), (.909, .790), (.914, .838), (.906, .864), (.60, .862), (-.60, .862), (-.906, .864), (-.914, .838), (-.909, .790), (-.898, .780), (-.886, .790), (-.876, .829), (-.850, .841)], [0, 0, .010, .010, .004, .004, .004, .016, .010, 0, 0, .010, .016, .004, .004, .004, .010, .010])); cx.blade = blade; cx.blade_l = S.panel(blade, 1.60, 3, 'Y', .001)
    cx.panel_o = dens(rpoly([(-.922, .762), (-.872, .768), (-.82, .810), (0, .815), (.82, .810), (.872, .768), (.922, .762), (.938, .83), (.918, .888), (0, .893), (-.918, .888), (-.938, .83)], [.015, .02, .03, 0, .03, .02, .015, 0, .02, 0, .02, 0])); cx.band = S.panel(cx.panel_o, 1.60, 3, 'Y', .0022)
    cx.bay = dens(rpoly([(-.318, .388), (.318, .388), (.352, .500), (.318, .612), (-.318, .612), (-.352, .500)], .03)); cx.fo = dens(rpoly([(-.66, .166), (.66, .166), (.60, .226), (-.60, .226)], .022))
    S.sub(cutter(cx.bay, 1.85, 3, 'Y')); S.sub(cutter(cx.fo, -3, -1.6, 'Y'))
    for q in cx.fc: S.sub(cutter(q, -3, -1.7, 'Y'))
    us = np.linspace(0, plan.of(3.1), 22); r6 = [sp_rowpts(wrap, plan, float(np.interp(u, plan.ui, np.arange(plan.k))), 6) for u in us]
    bf = [(-3, -.5), (-1.25, -.5), (-1.25, .50), (-1.60, .548), (-1.72, .578)] + [(p.y, p.z - .008) for p in r6[::-1]] + [(-3, .50)]; cx.bumper_f = S.panel(bf, -1.3, 1.3, 'X')
    cx.bumper_r = S.panel(dens([(3, -.5), (1.30, -.5), (1.30, .30), (1.60, .52), (1.70, .612), (1.86, .634), (2.2, .630), (3, .630)], .2), -1.3, 1.3, 'X')
    # hood, frunk
    arc = [(x, -1.135 + .26 * (x / .63)**2) for x in lin(.63, -.63, 15)]; hood_p = dens([(-.555, -2.6), (.555, -2.6), (.585, -1.86), (.645, -1.40)] + arc + [(-.645, -1.40), (-.585, -1.86)], .08); cx.hood_p = hood_p; cx.tub = rpoly([(-.40, -1.74), (.40, -1.74), (.44, -1.24), (-.44, -1.24)], .05)
    cov = bool_bm(S.bm, cutter(opoly(hood_p, -.028), .3, 1.5, 'Z'), 'INTERSECT', keep=False); cov2 = bool_bm(cov, cutter(cx.tub, .0, 1.5, 'Z'), 'DIFFERENCE', keep=False); cov.free(); cx.cover = keep_only(cov2, ('Paint',))
    cx.hood = keep_only(bool_bm(S.bm, cutter(opoly(hood_p, -GAP), .3, 1.5, 'Z'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(hood_p, GAP), .3, 1.5, 'Z'))
    cx.cowl_p = dens([(x, -1.135 + .26 * (x / .63)**2) for x in lin(.645, -.645, 15)] + [(-.645, -.5), (.645, -.5)], .1); cx.cowl = S.panel(cx.cowl_p, .5, 1.5, 'Z', 0)
    # cabin tub, rear shelf over the arches, tank well, boot tub (walls stay)
    cb = [(float(can.xb(c)) - .028, float(c + can.bow(c) * (can.xr(c) / .72)**2)) for c in lin(-1.0, .60, 26)]; fr = [(float(p.x), float(p.y)) for p in [can.pt(-1.0, t) for t in lin(0, .96, 9)]]; hp_ = [(x, y + .03) for x, y in fr] + [p for p in cb if p[1] > fr[-1][1] + .05] + [(.73, .63)]
    cx.cab = hp_ + [(-x, y) for x, y in hp_[::-1][:-1]]; S.sub(mk(cutter(cx.cab, .165, 2, 'Z'), 'Interior')); sh = [(float(can.xb(c)) - .03, c) for c in lin(.60, 1.535, 10)]; S.sub(mk(cutter(sh + [(-x, y) for x, y in sh[::-1]], .785, 2, 'Z'), 'Interior')); S.sub(mk(cutter([(-.49, .60), (.49, .60), (.465, 1.52), (-.465, 1.52)], .66, 2, 'Z'), 'Interior'))
    S.sub(mk(cutter(rpoly([(-.335, 1.625), (.335, 1.625), (.315, 1.885), (-.315, 1.885)], .03), .46, 2, 'Z'), 'Trim'))
    # doors, charge port
    cx.door_p = door_p = dens(rpoly([(-.775, .232), (.315, .232), (.425, .41), (.505, .64), (.535, 1.1), (-.79, 1.1), (-.815, .66), (-.79, .42)], [.05, .05, .12, .10, 0, 0, .12, .12]), .06); inn = opoly(door_p, -.036)
    cx.door_in = [keep_only(bool_bm(S.bm, cutter(inn, *((.45, 1.4) if sg > 0 else (-1.4, -.45)), 'X'), 'INTERSECT', keep=False), ('Paint',)) for sg in (1, -1)]; cx.doors = S.panel(door_p, .45, 1.4, 'X', both=True)
    fuel = rpoly([(1.00, .775), (1.15, .785), (1.15, .835), (1.00, .825)], .02); cx.fuel = keep_only(bool_bm(S.bm, cutter(opoly(fuel, -.0022), .90, 1.4, 'X'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(fuel, .0022), .90, 1.4, 'X'))
    # canopy: windscreen, glass roof, glass tail, side and quarter windows, boot lid
    def cpoly(q): a = [can.pt(c, t) for c, t in q]; a = [(p.x, p.y) for p in a]; return a + [(-x, y) for x, y in a[::-1]]
    cx.ws = cpoly([(-1.046, t) for t in lin(.0, .90, 10)] + [(-1.03, .925)] + [(c, .93) for c in lin(-.98, -.17, 12)] + [(-.13, .915)] + [(-.112, t) for t in lin(.88, 0, 8)])
    cx.roof_p = cpoly([(-.085, t) for t in lin(0, .9, 8)] + [(-.067, .93)] + [(c, .93) for c in lin(0, .56, 9)] + [(.585, .92)] + [(.600, t) for t in lin(.88, 0, 7)])
    cx.rg = cpoly([(.632, t) for t in lin(0, .88, 8)] + [(.650, .915)] + [(c, .915) for c in lin(.70, 1.47, 12)] + [(1.515, .89)] + [(1.535, t) for t in lin(.84, 0, 8)])
    cx.sw = [(p.y, p.z) for p in [can.pt(c, 1.085) for c in lin(-.90, .395, 20)] + [can.pt(.430, 1.14), can.pt(.520, 2.14)] + [can.pt(c, 2.14) for c in lin(.46, -.88, 16)]]
    q0 = [(p.y, p.z) for p in [can.pt(.535, 1.085), can.pt(.86, 1.14), can.pt(1.13, 1.60), can.pt(1.05, 1.84), can.pt(.628, 2.06)]]; qo = lambda g: dens(rpoly(opoly(q0, g) if g else q0, [.014, .05, .03, .04, .016], 4), .06); cx.qw = qo(0)
    def frit(poly, w, *a): q = keep_only(bool_bm(C.bm, cutter(opoly(poly, -.002), *a), 'INTERSECT', keep=False), ('Paint', CUT)); r = bool_bm(q, cutter(qo(-w) if poly is cx.qw else opoly(poly, -w), *a), 'DIFFERENCE', keep=False); q.free(); return keep_only(r, ('Paint',))
    Xs = lambda s: (.2, 1.4) if s > 0 else (-1.4, -.2)
    cx.frit_w = frit(cx.ws, .042, .5, 2, 'Z'); cx.frit_t = frit(cx.roof_p, .030, .5, 2, 'Z'); cx.frit_r = frit(cx.rg, .035, .4, 2, 'Z'); cx.frit_s = [frit(cx.sw, .022, *Xs(s), 'X') for s in (1, -1)]; cx.frit_q = [frit(cx.qw, .018, *Xs(s), 'X') for s in (1, -1)]
    def seal(poly, *a): q = bool_bm(C.bm, cutter(qo(.013) if poly is cx.qw else opoly(poly, .013), *a), 'INTERSECT', keep=False); r = keep_only(bool_bm(q, cutter(qo(-.012) if poly is cx.qw else opoly(poly, -.012), *a), 'DIFFERENCE', keep=False), ('Paint',)); q.free(); return r
    cx.seals = [seal(cx.ws, .5, 2, 'Z'), seal(cx.roof_p, .5, 2, 'Z'), seal(cx.rg, .4, 2, 'Z')] + [seal(q, *Xs(s), 'X') for s in (1, -1) for q in (cx.sw, cx.qw)]
    cx.wind = C.panel(cx.ws, .5, 2, 'Z', .0022); cx.roof = C.panel(cx.roof_p, .5, 2, 'Z', .0022); cx.rglass = C.panel(cx.rg, .4, 2, 'Z', .0022)
    cx.bars = [C.panel(cpoly([(c0, t) for t in lin(0, .93, 8)] + [(c1, t) for t in lin(.93, 0, 8)]), .5, 2, 'Z', 0) for c0, c1 in ((-.1125, -.0845), (.5995, .6325))]
    a_, b_ = can.pt(1.590, .86).x, can.pt(1.895, .84).x; cx.tk = dens(rpoly([(-a_, 1.590), (a_, 1.590), (b_, 1.895), (-b_, 1.895)], .05, 6), .08); cx.trunk = C.panel(cx.tk, .4, 2, 'Z', .003)
    cx.side = C.panel(cx.sw, .2, 1.4, 'X', .0022, both=True); cx.quarter = C.panel(cx.qw, .2, 1.4, 'X', .0022, both=True)
    cx.bp = [(p.y, p.z) for p in (can.pt(.4255, 1.0865), can.pt(.5385, 1.0865), can.pt(.655, 2.3), can.pt(.522, 2.3))]; cx.bpil = C.panel(cx.bp, .2, 1.4, 'X', 0, both=True); cx.rest = C.skin(); log('roadster cuts done')

def rd_skins(cx):
    P, F, FC, pt, can = RD, cx.F, cx.FC, cx.parts, cx.can; B = pt['Body']; Raf, Rar = cx.Raf, cx.Rar
    is_arch = lambda p: any(abs(math.hypot(p.y - y, p.z - r) - rc) < .006 and abs(p.x) > .6 and p.z > .1 for y, r, rc in ((P['yf'], P['rf'], Raf), (P['yr'], P['rr'], Rar)))
    RIM['vent'] = [(.0016, .004, 'Paint', True), (.0024, .075, 'Trim', True)]; RIM['bay'] = [(.0016, .004, 'Paint', True), (.0024, .118, 'Carbon', True)]; RIM['carb'] = [(.0010, .003, 'Trim', True), (.0016, .04, 'Trim', True)]; RIM['rdoor'] = RIM['door'][:3] + [(.030, .19, 'Paint', False)]; RIM['archc'] = [(0, .0035, 'Carbon', True), (-.004, .024, 'Carbon', True), (-.004, .09, 'Trim', True)]; RIM['sn'] = [(.0016, .003, 'Carbon', True), (.002, .012, 'Trim', True)]
    def under_canopy(p): return -1.06 < p.y < 1.96 and p.z > .66 and abs(p.x) < float(can.xb(p.y)) + .012 and not (-1.2 < p.y < -.6 and abs(p.x) < .66)
    def rule_body(p, n, o):
        if is_arch(p): return 'arch' if p.z > .2 else 'archc'
        if any((p - cx.thr[k][0]).length < .075 for k in ('L0', 'L1', 'S0', 'S1')): return 'sn'
        if p.z < .17: return None
        if abs(p.x) > .6 and near_poly(cx.door_p, (p.y, p.z), .012): return 'rdoor'
        if under_canopy(p): return None
        if abs(p.x) < .67 and -2.1 < p.y < -.8 and p.z > .45: return 'lid'
        return 'gap'
    sk = keep_only(cx.S.bm.copy(), ('Paint', 'Trim', 'Interior')); walls = keep_only(sk.copy(), ('Trim', 'Interior')); keep_only(sk, ('Paint',)); low_band(sk, .196, lambda c: -1.1 < c.y < 1.1 and abs(c.x) > .7); set_cn(sk, F); rim(sk, F, rule_body, RIM); B.add(sk); B.add(walls)
    set_cn(cx.cowl, F); rim(cx.cowl, F, lambda p, n, o: 'carb', RIM); paint_all(cx.cowl, 'Trim'); B.add(cx.cowl); set_cn(cx.fuel, F); rim(cx.fuel, F, lambda p, n, o: 'gap', RIM); B.add(cx.fuel)
    for nm, bm, inn in (('Door_FL', cx.doors[0], cx.door_in[0]), ('Door_FR', cx.doors[1], cx.door_in[1])):
        set_cn(bm, F); RIM['dr'] = DOOR_RIM; rim(bm, F, lambda p, n, o: 'dr', RIM); pt[nm].add(bm); inn = decim(inn, .30); pt[nm].add(offset_skin(inn, F, -.098, True), 'Leather'); inn.free()
    h_in = cx.hood.copy(); set_cn(cx.hood, F); rim(cx.hood, F, lambda p, n, o: 'gap', RIM); pt['Hood'].add(cx.hood); h_in = decim(h_in, .30); pt['Hood'].add(offset_skin(h_in, F, -.024, True), 'Trim'); h_in.free()
    RIM['tub'] = [(.002, .006, 'Trim', True), (.004, .05, 'Trim', False, (0, 0, -1)), (.004, .36, 'Fabric', False, (0, 0, -1))]; set_cn(cx.cover, F); rim(cx.cover, F, lambda p, n, o: 'tub' if near_poly(cx.tub, (p.x, p.y), .01) else None, RIM)
    for v in cx.cover.verts: v.co = v.co + V((0, .004, -.052))
    for f in cx.cover.faces:
        if f.material_index == MI('Paint'): f.material_index = MI('Trim')
    B.add(cx.cover); B.add(paint_all(bm_flat(cx.tub, .27), 'Fabric'))
    for nm, bm in (('Bumper_F', cx.bumper_f), ('Bumper_R', cx.bumper_r)):
        b_in = bm.copy(); low_band(bm, .158 if nm == 'Bumper_F' else .372, lambda c: nm == 'Bumper_F' or c.y > 1.5); set_cn(bm, F); ops = (cx.fo, *cx.fc) if nm == 'Bumper_F' else ()
        rim(bm, F, lambda p, n, o, ops=ops, nm=nm: 'arch' if is_arch(p) else ('vent' if any(near_poly(q, (p.x, p.z), .006) for q in ops) else ('bay' if nm == 'Bumper_R' and near_poly(cx.bay, (p.x, p.z), .006) else (None if p.z < .13 else 'gap'))), RIM); pt[nm].add(bm); b_in = decim(b_in, .30); pt[nm].add(offset_skin(b_in, F, -.020, True), 'Trim'); b_in.free()
    def glass(k, bm, frits):
        k.add(paint_all(bm, 'Glass'), None, nf=FC)
        for f in frits: k.add(paint_all(offset_skin(f, FC, .0011), 'Trim'), None, nf=FC); k.add(paint_all(offset_skin(f, FC, -.004, True), 'Trim')); f.free()
    glass(pt['Glass_Windshield'], cx.wind, [cx.frit_w]); glass(pt['Glass_Rear'], cx.rglass, [cx.frit_r]); glass(pt['Glass_FL'], cx.side[0], [cx.frit_s[0]]); glass(pt['Glass_FR'], cx.side[1], [cx.frit_s[1]]); glass(B, cx.roof, [cx.frit_t]); glass(B, cx.quarter[0], [cx.frit_q[0]]); glass(B, cx.quarter[1], [cx.frit_q[1]])
    for q in cx.seals: B.add(paint_all(offset_skin(q, FC, -.0065), 'Trim'), None, nf=FC); q.free()
    inn = cx.trunk.copy(); set_cn(cx.trunk, FC); RIM['tk'] = [(.0012, .003, 'Paint', True), (.0016, .024, 'Trim', True)]; rim(cx.trunk, FC, lambda p, n, o: 'tk', RIM); pt['Trunk'].add(cx.trunk); pt['Trunk'].add(offset_skin(inn, FC, -.022, True), 'Trim'); inn.free()
    RIM['bar'] = [(.0006, .0016, 'Trim', True), (.0008, .016, 'Trim', True)]
    for bm in cx.bars + list(cx.bpil): inn = bm.copy(); set_cn(bm, FC); rim(bm, FC, lambda p, n, o: 'bar', RIM); paint_all(bm, 'Trim'); B.add(bm); B.add(offset_skin(inn, FC, -.020, True), 'Interior'); inn.free()
    rest = cx.rest; inn = rest.copy(); set_cn(rest, FC); RIM['pil'] = [(.0008, .002, 'Paint', True), (.0012, .020, 'Trim', True)]; rim(rest, FC, lambda p, n, o: 'pil' if p.z > .80 else None, RIM); B.add(rest); B.add(offset_skin(inn, FC, -.020, True), 'Interior'); inn.free(); log('roadster skins', B.tris)

def rd_front(cx):
    F, plan, wrap, pt, P = cx.F, cx.plan, cx.wrap, cx.parts, RD; B, BF, H = pt['Body'], pt['Bumper_F'], pt['Hood']; front = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] + V((0, d, 0)))(F.ray((x, -6, z), (0, 1, 0))); top = lambda x, y, d=0.0: F.ray((x, y, 4), (0, 0, -1))[0] - V((0, 0, d))
    # ---- headlights: slim housing, two small projectors, full-length light guide, indicator run, clear lens
    for lens, sg in zip(cx.hl, (1, -1)): B.add(pocket(decim(lens, .5), V((-cx.HD.x * sg, -cx.HD.y, -cx.HD.z)), .050, .90, 'Trim'), None, None, False, 30); set_cn(lens, F); B.add(paint_all(lens, 'Lens'))
    def hp(i, k, d): q, n = F.bvh.find_nearest(sp_rowpts(wrap, plan, i, k))[0], F(sp_rowpts(wrap, plan, i, k)); return q - n * d, n
    fd = V((.14, -.97, .17))
    for i, r in ((2.35, .022), (2.85, .022), (3.35, .020)):
        p, n = hp(i, 6.35, .030); lamp(B, p, fd, r, .036, 'Chrome', True, 18); lamp(B, (-p.x, p.y, p.z), (-fd.x, fd.y, fd.z), r, .036, 'Chrome', True, 18)
    def strip(path, w, mat): B.add(orient_up(bm_sheet([[p - n.cross((path[min(j + 1, len(path) - 1)][0] - path[max(j - 1, 0)][0]).normalized()) * s * w - n * e for s, e in ((-1, .008), (-.8, 0), (.8, 0), (1, .008))] for j, (p, n) in enumerate(path)]), path[len(path) // 2][1]), mat, None, True)
    strip([hp(i, lerp(6.46, 6.50, sstep(1.8, 3, i)), .007) for i in lin(1.75, 5.05, 30)], .0062, 'DRL'); strip([hp(i, 6.235, .010) for i in lin(3.5, 4.75, 12)], .0045, 'DRL')
    for i in lin(3.75, 4.6, 8): p, n = hp(i, 6.36, .018); B.add(bm_box(.022, .010, .008, .002), 'Signal', stick(p, n), True)
    B.add(orient_up(bm_sheet([[hp(i, k, .034)[0] for k in (6.22, 6.34, 6.48)] for i in lin(1.9, 4.8, 14)]), cx.HD), 'DarkMetal', None, True)
    # ---- low carbon intake: surround, mesh, blades; splitter, air-curtain slots
    ring = [(front(x, z), V((0, 0, 0)), V((0, -1, 0))) for x, z in cx.fo]; BF.add(frame_ring(cx.fo, lambda x, z: front(x, z), (0, -1, 0), [(.016, -.004), (.014, .004), (.0, .006), (-.005, .002), (-.005, -.05)]), 'Carbon', None, False, 30)
    grille(BF, 'Mesh', cx.fo, lambda x, z: front(x, z, .052), (0, -1, 0), .022, .0026, .010); BF.add(orient_out(bm_rings([[front(x, .196, dy) + V((0, 0, dz)) for dy, dz in ((.010, .0035), (.010, -.0035), (.052, -.005), (.052, .005))] for x in lin(-.60, .60, 21)])), 'Carbon', None, False, 30)
    us = np.linspace(0, plan.of(4.55), 40); x, y, nx, ny = plan.at(us); rows = []
    for i in range(len(us)):
        e = sstep(plan.of(4.55), plan.of(3.8), us[i]); q = lambda d, z: V((max(0, x[i] + nx[i] * d) if i else 0, y[i] + ny[i] * d, z)); out = lerp(0, .034, e); rows.append([q(-.10, .110), q(out - .012, .110), q(out, .104), q(out, .098), q(out - .012, .094), q(-.14, .094)])
    BF.add(orient_out(bm_rings(rows, False, True)), 'Carbon', None, True, 35)
    # undertray under the nose with two nozzle wells
    pl = [(0, -2.05), (.34, -2.02), (.60, -1.925), (.735, -1.82), (.62, -1.775), (.495, -1.755), (.495, -1.20)]; ut = bm_prism(pl + [(-a, b) for a, b in pl[::-1][:-1]], .110, .120)
    for s in (1, -1): c = bm_cyl(.0475, .0475, .20, 24); c.transform(T(s * .50, -1.88, .02)); n = bool_bm(ut, c, 'DIFFERENCE', keep=False); ut.free(); ut = n
    B.add(paint_all(ut, 'Carbon'))
    # ---- wipers, cowl slats, frunk latch
    def ws(c, t, d): q = cx.can.pt(c, abs(t)); q = V((math.copysign(q.x, t) if t else 0, q.y, q.z)); p = cx.FC.bvh.find_nearest(q)[0]; n = cx.FC(p); return p + n * d, n
    for t0, c0, t1, c1, piv in ((.62, -.985, -.10, -.955, (.42, -.965)), (-.02, -.985, -.70, -.93, (-.16, -1.075))):
        a = [ws(lerp(c0, c1, s), lerp(t0, t1, s), .013) for s in lin(0, 1, 13)]; B.add(bm_sweep([p for p, n in a], [(.005, -.010), (.0035, .006), (-.0035, .006), (-.005, -.010)], True, (0, -.5, .8)), 'Rubber'); B.add(bm_sweep([p + n * .010 for p, n in a], [(.006, 0), (0, .005), (-.006, 0), (0, -.004)], True, (0, -.5, .8)), 'Trim')
        m = a[6]; pv = top(piv[0], piv[1], -.012); B.tube('Trim', [pv, pv.lerp(m[0] + m[1] * .02, .5) + V((0, 0, .012)), m[0] + m[1] * .016], [.010, .008, .006], 8); B.cyl('Trim', pv - V((0, 0, .02)), pv + V((0, 0, .012)), .014, seg=14)
    for x0, x1 in ((-.40, -.18), (.16, .38)):
        for j in range(4): B.sweep('DarkMetal', [top(x0, -1.135 + .26 * (x0 / .63)**2 + .035 + j * .013, -.001), top(x1, -1.135 + .26 * (x1 / .63)**2 + .035 + j * .013, -.001)], [(-.003, 0), (0, .003), (.003, 0)], (0, 0, 1))
    B.box('DarkMetal', (.10, .03, .03), (0, -1.86, .50), .006); H.tube('Metal', [(-.03, -1.85, .530), (-.03, -1.85, .505), (.03, -1.85, .505), (.03, -1.85, .530)], .005, 6)
def rd_rear(cx):
    F, plan, pt = cx.F, cx.plan, cx.parts; B, BR = pt['Body'], pt['Bumper_R']; rear = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] - V((0, d, 0)))(F.ray((x, 6, z), (0, -1, 0)))
    # ---- blade
    B.add(pocket(decim(cx.blade_l, .6), (0, -1, 0), .034, 1.0, 'Trim'), None, None, False, 30); set_cn(cx.blade_l, F); B.add(paint_all(cx.blade_l, 'Lens')); set_cn(cx.band, F); RIM['band'] = [(.0008, .002, 'Trim', True), (.0012, .045, 'Trim', True)]; rim(cx.band, F, lambda p, n, o: 'band', RIM); B.add(paint_all(cx.band, 'Trim'))
    def guide(mat, pts, w, d, crown=.0025):
        Q = [F.ray((x, 6, z), (0, -1, 0)) for x, z in pts]; Q = [(p - V((0, d, 0)), n) for p, n in Q if p is not None]; rows = []
        for i, (p, n) in enumerate(Q): t = (Q[min(i + 1, len(Q) - 1)][0] - Q[max(i - 1, 0)][0]).normalized(); sd = n.cross(t).normalized() * w; rows.append([p + sd - n * .010, p + sd, p + n * crown, p - sd, p - sd - n * .010])
        B.add(orient_up(bm_sheet(rows), (.2, 1, 0)), mat, None, True)
    guide('Taillight', [(x, .8505) for x in lin(0, .845, 30)] + [(.872, .847), (.889, .836), (.8985, .818), (.900, .804), (.8985, .789)], .0062, .006); guide('Reflector', [(x, .8505) for x in lin(0, .86, 24)], .0105, .020, .001)
    for s in (1, -1): a = [rear(s * x, .8235, -.0006) for x in lin(.60, .83, 8)]; B.add(bm_sweep(a, [(.0, -.003), (.0026, 0), (0, .003), (-.0026, 0)], True, (0, 0, 1)), 'Signal'); a = [rear(s * x, .8235, -.0006) for x in lin(.30, .56, 6)]; B.add(bm_sweep(a, [(.0, -.003), (.0026, 0), (0, .003), (-.0026, 0)], True, (0, 0, 1)), 'Reflector')
    # ---- nozzle bay: carbon frame, back wall, manifold between the bells
    BR.add(orient_up(paint_all(poly_wall(opoly(cx.bay, .004), lambda x, z: rear(x, z, .114), (0, 1, 0)), 'Carbon'), (0, 1, 0))); BR.add(frame_ring(cx.bay, lambda x, z: rear(x, z), (0, 1, 0), [(.015, -.003), (.013, .0045), (.0, .006), (-.005, .002), (-.005, -.04)]), 'Carbon', None, False, 30)
    for n in ('R0', 'R1', 'R2', 'R3'): p, d, r, L = cx.thr[n]; nozzle(BR, p, d, r, L, 26); q = cx.thr['R4'][0]; u = V((q.x - p.x, 0, q.z - p.z)).normalized(); BR.tube('Gold', [p + u * .030 - V((0, .078, 0)), p + u * .062 - V((0, .068, 0)), q - u * .098 - V((0, .078, 0)), q - u * .046 - V((0, .096, 0))], .0062, 8)
    p, d, r, L = cx.thr['R4']; nozzle(BR, p, d, r, L, 34, 10)
    for s in (1, -1): BR.add(bm_box(.05, .02, .026, .004), 'DarkMetal', T(s * .300, p.y - .098, .500)); BR.add(bm_cyl(.007, .006, .014, 8), 'Gold', T(s * .300, p.y - .088, .500) @ align((0, 1, 0)))
    # ---- diffuser, fins, rain light, lip wing
    xs = lin(0, .80, 15); ye = lambda x: rear(min(x, .80), .372).y + .008; rows = []
    for x in xs: y1 = ye(x); zt = lerp(.328, .300, (x / .80)**2); rows.append([(x, y1 - .004, .376), (x, y1 + .010, .368), (x, y1 + .014, zt + .012), (x, y1 + .006, zt), (x, y1 - .03, zt - .012), (x, lerp(y1, 1.66, .30), zt - .075), (x, lerp(y1, 1.66, .65), .180), (x, 1.64, .122)])
    BR.add(orient_up(bm_sheet(rows), (0, 1, -.6)), 'Carbon', None, True, 28)
    for x, h in ((.10, .0), (.265, .006), (.43, .012), (.595, .022)):
        y1 = ye(x); lean = .012 * x / .6; a_ = [(1.68, .126), (lerp(y1, 1.66, .65), .195), (lerp(y1, 1.66, .30), .275), (y1 - .01, .326), (y1 + .020, .328)]; b_ = [(1.68, .116), (lerp(y1, 1.66, .65), .112), (lerp(y1, 1.66, .30), .126 + h), (y1 - .03, .158 + h), (y1 + .004, .195 + h)]
        BR.add(orient_out(bm_rings([[V((x + dx + lean * (zz < .2), yy, zz)) for dx, (yy, zz) in ((-.004, u), (.004, u), (.004, w), (-.004, w))] for u, w in zip(a_, b_)])), 'Carbon', None, True, 30)
    BR.add(orient_out(bm_rings([[V((x + .012 * (zz < .25), yy, zz)) for x, (yy, zz) in ((.776, u), (.786, u), (.786, w), (.776, w))] for u, w in zip([(1.66, .28), (1.82, .29), (1.94, .305), (2.01, .322), (2.025, .322)], [(1.66, .125), (1.82, .150), (1.94, .185), (1.99, .215), (2.010, .250)])])), 'Carbon', None, True, 30)
    y1 = ye(0); BR.box('Trim', (.30, .012, .020), (0, y1 + .014, .346), .004); BR.box('Taillight', (.28, .006, .008), (0, y1 + .0185, .346), 0)
    sec = [((x, 2.015 + .03 * t, .930 + .006 * t), (x, 2.152 - .012 * t, .948 + .006 * t), .010, (0, -.12, 1)) for x, t in [(q * .82, q) for q in lin(0, 1, 13)]] + [((.872, 2.02, .925), (.872, 2.105, .938), .006, (.3, -.1, 1))]; B.add(bm_wing(sec, 7), 'Carbon', None, True, 30)
    for s in (.22, .60): zt = F.ray((s, 2.06, 4), (0, 0, -1))[0].z; B.hull('Carbon', [(s + dx, yy, zz) for dx in (-.004, .004) for yy, zz in ((2.03, zt - .01), (2.11, zt - .01), (2.05, .934), (2.12, .940))], 0, True)
def rd_sides(cx):
    F, FC, can, plan, pt, P = cx.F, cx.FC, cx.can, cx.plan, cx.parts, RD; B = pt['Body']; X = lambda y, z: F.ray((3, y, z), (-1, 0, 0))
    liner(B, P['yf'], P['rf'], cx.Raf - .002, .505, .915, .125); liner(B, P['yr'], P['rr'], cx.Rar - .002, .505, .93, .14)
    for y, r, x, w, rr in ((P['yf'], P['rf'], P['xf'], P['wf'], P['kf']), (P['yr'], P['rr'], P['xr'], P['wr'], P['kr'])):
        x0 = x + w / 2 * .10; caliper(B, (x, y, r), x0 - .048, x0 + .024, rr * .50, rr - .030, math.radians(12 if y < 0 else 168), 1.3); B.cyl('DarkMetal', (.52, y, r), (x - w * .30, y, r), .055, .075, 16, True)
        for dy, z0, z1 in ((-.16, -.09, -.08), (.16, -.09, -.08), (-.12, .12, .10), (.12, .12, .10)): B.tube('DarkMetal', [(.50, y + dy, r + z0), (x - w * .30, y + dy * .15, r + z1)], .016, 8, True)
        B.tube('Metal', [(.54, y + .05, r + .30), (x - w * .42, y + .02, r - .04)], .022, 10, True)
    # carbon sill blade
    us = np.linspace(plan.u_at_y(-.955), plan.u_at_y(.935), 26); rows = []
    for u in us:
        x, y, nx, ny = [float(q) for q in plan.at(u)]; e = sstep(-.955, -.76, y) * sstep(.935, .72, y); out = lerp(.004, .030, e); b = V((x, y, 0)); n = V((nx, ny, 0)); z = lambda q: V((0, 0, q)); rows.append([b + n * (-.06) + z(.124), b + n * (out - .012) + z(.114), b + n * out + z(.110), b + n * (out + .002) + z(.098), b + n * (out - .01) + z(.092), b + n * (-.06) + z(.094)])
    B.add(orient_out(bm_rings(rows)), 'Carbon', None, True, 32)
    for n in ('L0', 'L1', 'S0', 'S1'): p, d, r, L = cx.thr[n]; nozzle(B, p, d, r, L, 22); B.add(bm_torus(r + .0095, .0030, 26, 5), 'Carbon', T(p + d * .004) @ align(d))
    for n in ('F0', 'F1'): p, d, r, L = cx.thr[n]; BF = pt['Bumper_F']; nozzle(BF, p, d, r, L, 22); cup(BF, p - d * .004, d, r + .0095, .074, 'Trim', 20); BF.add(bm_torus(r + .0115, .0034, 26, 5), 'Carbon', T(F.ray((p.x, -6, p.z), (0, 1, 0))[0]) @ align(F.ray((p.x, -6, p.z), (0, 1, 0))[1]))
    for n in ('D0', 'D1', 'D2', 'D3'):
        p, d, r, L = cx.thr[n]; nozzle(B, p, d, r, L, 18)
        if n in ('D0', 'D1'): cup(B, (p.x, p.y, .1195), d, .0470, .066, 'Trim', 20)
        else: B.lathe('Carbon', [(.004, r + .004), (.004, r + .0085), (-.02, r + .011), (-.115, r + .016)], T(p) @ align(d), 24); cup(B, (p.x, p.y, p.z - .003), d, r + .004, .062, 'Trim', 20)
    # slim mirrors, flush handles, belt seal
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        K2 = Kit(); c = V((.955, -.640, .885)); rings = []
        for t, sy, sz, oy in ((-.092, .30, .30, 0), (-.080, .72, .70, 0), (-.045, .95, .94, -.002), (0, 1, 1, -.004), (.05, .96, .92, 0), (.080, .78, .72, .010), (.094, .42, .40, .018)):
            rg = []
            for j in range(20): a = 2 * PI * j / 20; ca, sa = math.cos(a), math.sin(a); yy = math.copysign(abs(ca)**.62, ca) * .056 * sy; zz = math.copysign(abs(sa)**.62, sa) * .043 * sz; yy *= .35 if yy > 0 else 1.0; rg.append(c + V((t, yy + oy + .016, zz - .06 * t)))
            rings.append(rg)
        K2.add(bm_rings(rings), 'Paint', None, False, 40); K2.add(orient_up(bm_sheet([[c + V((x, .0385, z)) for x in lin(-.066, .070, 5)] for z in lin(-.030, .030, 3)]), (0, 1, 0)), 'Trim'); K2.add(orient_up(bm_sheet([[c + V((x, .0394, z)) for x in lin(-.062, .066, 5)] for z in lin(-.027, .027, 3)]), (0, 1, 0)), 'Reflector')
        K2.add(bm_sweep([c + V((t, -.040 + (.012 if t > .07 else 0), .002 - .03 * t)) for t in lin(-.02, .078, 6)], [(.003, -.003), (.003, .003), (-.003, .003), (-.003, -.003)], True, (0, 0, 1)), 'Signal'); pb = X(-.665, .772)[0]
        K2.hull('Carbon', [pb + V((0, -.05, 0)), pb + V((0, .04, 0)), pb + V((-.02, -.05, .012)), pb + V((-.02, .04, .012)), V((.90, -.63, .850)), V((.90, -.595, .850)), V((.93, -.63, .843)), V((.93, -.595, .843))], .004)
        p0, n0 = X(.30, .700); M = stick(p0, n0); ol = rpoly([(-.085, -.0145), (.085, -.0145), (.085, .0145), (-.085, .0145)], .012, 4); hits = []
        for a, b in dens(ol, .02): q = M @ V((a, b, 0)); hits.append(X(q.y, q.z))
        seam(K2, 'Trim', hits, .0032, .0008, False, True); [K2.add(bm_box(.016, .0035, .0016, 0), 'DRL', stick(*X(.372, .700)))]
        seam(K2, 'Rubber', [(FC.bvh.find_nearest(can.pt(c_, 2.0))[0] + V((.006, 0, .004)), V((.35, 0, .94))) for c_ in lin(-.84, .47, 24)], .012, .001); mirror_into(pt[nm], K2, sg)
    for s in (1, -1): p, n = F.ray((s * 3, -1.00, .655), (-s, 0, 0)); M = stick(p, n); B.add(bm_box(.075, .010, .003, .001), 'Signal', M); p, n = F.ray((s * 3, 1.72, .64), (-s, 0, 0)); B.add(bm_box(.06, .008, .003, .001), 'Taillight', stick(p, n))
def yoke(k, c, tilt):
    """Aircraft-style yoke: flat base, two upright grips, open top."""
    M = T(c) @ Rm(-PI / 2 + tilt, 0, 0) @ Rm(0, 0, PI); sec = [(.0135 * math.cos(b), .0165 * math.sin(b)) for b in [2 * PI * j / 10 for j in range(10)]]
    path = [(-.150, .092), (-.168, .080), (-.178, .050), (-.180, .010), (-.174, -.035), (-.158, -.072), (-.130, -.090), (-.06, -.096), (0, -.097), (.06, -.096), (.130, -.090), (.158, -.072), (.174, -.035), (.180, .010), (.178, .050), (.168, .080), (.150, .092)]
    P_ = [V((path[0][0] * 2 - path[1][0], path[0][1] * 2 - path[1][1]))] + [V(p) for p in path] + [V((path[-1][0] * 2 - path[-2][0], path[-1][1] * 2 - path[-2][1]))]; sm = []
    for i in range(1, len(P_) - 2):
        a_, b_, c_, d_ = P_[i - 1:i + 3]
        for t in (0, .5): sm.append(.5 * (2 * b_ + (c_ - a_) * t + (2 * a_ - 5 * b_ + 4 * c_ - d_) * t * t + (3 * b_ - 3 * c_ + d_ - a_) * t**3))
    k.add(bm_sweep([V((p.x, p.y, 0)) for p in sm + [P_[-2]]], sec, True, (0, 0, 1)), 'Leather', M)
    k.add(bm_hull([(x, y, z) for x, y in ((.070, .045), (-.070, .045), (.075, -.02), (-.075, -.02), (.055, -.075), (-.055, -.075)) for z in (-.012, .016)] + [(0, -.01, .026)], .010, 2), 'Interior', M)
    for sg in (1, -1):
        k.add(bm_hull([(sg * x, y, z) for x, y, z in ((.055, .030, .014), (.055, -.030, .014), (.055, .030, -.008), (.055, -.030, -.008), (.174, .034, .006), (.174, -.018, .006), (.174, .034, -.010), (.174, -.018, -.010))], .004), 'Carbon', M)
        for j, (bx, by) in enumerate(((.092, .020), (.092, -.004), (.122, .010))): k.add(bm_cyl(.0085, .0075, .005, 14), 'Trim', M @ T(sg * bx, by, .014))
        k.add(bm_torus(.0105, .0016, 18, 6), 'Metal', M @ T(sg * .122, .010, .018)); k.add(bm_tube([(sg * .05, .02, -.05), (sg * .165, .03, -.07)], .007, 8), 'Trim', M)
    k.add(bm_box(.10, .004, .006, .001), 'DRL', M @ T(0, .038, .020)); k.add(bm_cyl(.04, .046, .22, 14), 'Interior', M @ T(0, 0, -.235))
def rd_interior(cx):
    B = cx.parts['Body']; hip = cx.hip = V((.365, .02, .335)); fl = .1675; hx = hip.x
    B.quad('Fabric', [(-.79, -.98, fl), (.79, -.98, fl), (.79, .62, fl), (-.79, .62, fl)]); B.quad('Fabric', [(-.72, .618, fl), (.72, .618, fl), (.72, .618, .66), (-.72, .618, .66)]); B.quad('Fabric', [(.72, .623, .30), (-.72, .623, .30), (-.72, .623, .66), (.72, .623, .66)])
    for s in (1, -1): B.quad('Fabric', [(s * .49, .6185, .66), (s * .70, .6185, .66), (s * .70, .6185, .786), (s * .49, .6185, .786)][::s])
    for s in (1, -1): B.add(orient_up(bm_sheet([[V((s * .40, -.90, z)), V((s * .79, -.90, z))] for z in (fl, .78)]), (0, 1, 0)), 'Interior'); B.add(orient_up(bm_sheet([[V((s * .79, -.90, z)), V((s * .80, -.83, z)), V((s * .80, -.755, z))] for z in (fl, .80)]), (-s, 0, 0)), 'Interior')                                        # footwells
    # dashboard: one clean wing, carbon blade, hidden vent slot, portrait screen
    B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.76, -.98, .60), (.74, -.95, .755), (.70, -.74, .768), (.735, -.71, .742), (.735, -.68, .67), (.72, -.74, .56), (.70, -.96, .50))], .022, False, 2)
    B.add(orient_up(bm_sheet([[V((x, lerp(-1.03 + .32 * (x / .72)**2, -.735, t), .766 + .006 * (1 - (x / .66)**2) * t)) for x in lin(-.64, .64, 11)] for t in (0, .35, .7, 1)])), 'Interior')
    B.hull('Carbon', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.73, -.686, .722), (.73, -.676, .700), (.73, -.72, .694), (.73, -.72, .730))], .006); B.box('Trim', (1.30, .020, .014), (0, -.682, .742), .004); B.box('DRL', (1.28, .004, .0025), (0, -.6705, .7335), 0)
    M = T(0, -.585, .610) @ Rm(-.34, 0, 0); B.add(bm_box(.275, .018, .415, .010, 2), 'Trim', M); B.add(bm_quad([(.127, .0098, -.196), (-.127, .0098, -.196), (-.127, .0098, .196), (.127, .0098, .196)], True), 'Screen', M); B.hull('Carbon', [M @ V((sx * .139, yy, zz)) for sx in (1, -1) for yy, zz in ((-.004, -.21), (-.004, .21), (-.016, -.21), (-.016, .21))], 0)
    # console
    B.hull('Leather', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.12, -.74, .44), (.12, -.60, .44), (.105, -.40, .415), (.11, .10, .430), (.11, .42, .435), (.13, -.74, fl), (.13, .58, fl), (.10, .56, .435))], .018, False, 2); B.hull('Carbon', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.085, -.42, .428), (.088, .0, .438), (.085, -.42, .418), (.088, 0, .428))], .004)
    for yy in (-.30, -.20): B.add(bm_torus(.038, .003, 24, 6), 'Metal', T(0, yy, .436)); B.add(bmesh_disc(.036, 20), 'Trim', T(0, yy, .437))
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.085, .06, .43), (.085, .40, .43), (.075, .06, .475), (.075, .38, .49))], .014, False, 2)
    yoke(B, (hx, -.535, .655), .40)
    for dx, w in ((-.10, .06), (.05, .05)): B.add(bm_box(w, .012, .10, .004), 'Metal', T(hx + dx, -.88, .31) @ Rm(.45, 0, 0)); B.tube('Trim', [(hx + dx, -.89, .34), (hx + dx, -.97, .48)], .010, 6)
    # bucket seats with headrest holes and harness, two small rear seats
    path = [(-.385, .035, .20, .010), (-.37, .075, .225, .020), (-.30, .085, .24, .050), (-.18, .045, .245, .085), (-.06, -.010, .235, .115), (.04, -.035, .225, .125), (.105, -.010, .22, .125), (.145, .07, .225, .125), (.175, .18, .24, .125), (.21, .30, .25, .105), (.245, .40, .235, .070), (.268, .465, .19, .035), (.285, .52, .145, .022), (.300, .58, .125, .016), (.312, .625, .10, .010)]
    for s in (1, -1):
        M = T(s * hip.x, hip.y, hip.z - .02); seat_loft(B, M, path, 11, .030, ('Leather', 'Fabric', 'Carbon'), .50, (2, 9))
        for dx in (-.055, .055): B.add(bm_box(.055, .02, .030, .006), 'Trim', M @ T(dx, .248, .455)); seam(B, 'Fabric', [(M @ V(p), M.to_3x3() @ V(n)) for p, n in (((dx, .245, .455), (0, -.9, .3)), ((dx * 1.1, .205, .36), (0, -1, .2)), ((dx * 1.2, .165, .20), (0, -1, .2)), ((dx, .125, .06), (0, -1, .2)), ((dx * .6, .06, -.01), (0, -.6, .8)))], .042, .010)
        B.add(bm_box(.06, .05, .03, .006), 'Trim', M @ T(0, .03, 0)); B.box('DarkMetal', (.36, .50, .05), (s * hip.x, hip.y - .05, hip.z - .115), .008); [B.box('Metal', (.03, .62, .02), (s * hip.x + dx, hip.y - .06, fl + .02), .003) for dx in (-.17, .17)]
        rp = [(-.20, .00, .17, .010), (-.18, .03, .18, .020), (-.08, .015, .185, .030), (.02, .0, .18, .040), (.06, .03, .18, .040), (.085, .13, .185, .035), (.11, .25, .18, .025), (.125, .32, .15, .012)]; seat_loft(B, T(s * .34, .50, .45), rp, 9, .05, ('Leather', 'Fabric', 'Interior'), .55, (1, 5)); B.box('Interior', (.40, .24, .24), (s * .34, .49, .31), .02)
    p = cx.can.pt(-.20, 0); B.hull('Trim', [(sx * x, p.y + yy, p.z + z) for sx in (1, -1) for x, yy, z in ((.10, .06, -.035), (.10, .08, -.035), (.09, .06, -.080), (.09, .08, -.080))], .008); B.add(bm_quad([(.092, 0, -.076), (-.092, 0, -.076), (-.097, 0, -.039), (.097, 0, -.039)]), 'Reflector', T(0, p.y + .0815, p.z))
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        K = Kit(); xx = lambda y, z: (cx.F.ray((3, y, z), (-1, 0, 0))[0] or V((.86, 0, 0))).x - .100
        K.hull('Leather', [(xx(y, .52) + dx, y, z) for y in (-.45, .30) for dx, z in ((.01, .46), (.01, .56), (-.055, .49), (-.055, .545))], .014, False, 2); K.hull('Carbon', [(xx(y, z) + dx, y, z) for y, z in ((-.62, .60), (-.62, .67), (.34, .60), (.34, .64)) for dx in (.01, -.008)], .004); K.box('DRL', (.004, .80, .0025), (xx(-.1, .59) - .009, -.12, .596), 0)
        K.tube('Metal', [(xx(-.30, .62) - .006, -.30, .60), (xx(-.28, .60) - .045, -.28, .575), (xx(-.10, .60) - .045, -.10, .57), (xx(-.08, .6) - .006, -.08, .59)], .009, 8); K.add(bm_cyl(.075, .07, .012, 24), 'Trim', T(xx(-.52, .40) + .004, -.52, .38) @ align((-1, 0, 0))); K.add(bm_torus(.073, .004, 24, 6), 'Metal', T(xx(-.52, .40) - .008, -.52, .38) @ align((-1, 0, 0))); mirror_into(cx.parts[nm], K, sg)
def rd_tanks(cx):
    """Two carbon-wrapped pressure vessels in the well under the glass tail: polished domes, gold straps, valves, hoses, manifold."""
    B = cx.parts['Body']; r = .112; hl = .30
    for j, (y, z) in enumerate(((.955, .800), (1.235, .790))):
        M = T(0, y, z) @ XM
        B.lathe('Carbon', [(-hl, r * .985), (-hl + .02, r), (-hl * .5, r * 1.006), (0, r * 1.008), (hl * .5, r * 1.006), (hl - .02, r), (hl, r * .985)], M, 34)
        for s in (1, -1):
            N = M if s > 0 else T(0, y, z) @ Rm(0, -PI / 2, 0); B.lathe('Chrome', [(hl - .004, r * .992), (hl + .010, r * .985), (hl + .040, r * .90), (hl + .066, r * .72), (hl + .082, r * .48), (hl + .088, r * .26), (hl + .100, r * .22), (hl + .100, 0)], N, 34); B.lathe('Metal', [(hl + .098, r * .17), (hl + .122, r * .17), (hl + .124, r * .12), (hl + .124, 0)], N, 14)
            for q in (.115, .215): N2 = T(s * q, y, z) @ XM; B.lathe('Gold', [(-.014, r + .0005), (-.014, r + .0045), (.014, r + .0045), (.014, r + .0005)], N2, 34); B.box('Gold', (.030, .026, .018), (s * q, y, z + r + .008), .003); B.bolts('Metal', [(s * q, y, z + r + .017)], (0, 0, 1), .005, .006)
            B.hull('DarkMetal', [(s * x, y + dy, zz) for x in (.10, .23) for dy, zz in ((-.10, .665), (.10, .665), (-.085, z - .062), (.085, z - .062), (0, z - .100))], .004)
        B.cyl('DarkMetal', (.415, y, z - .02), (.415, y, z + .035), .016, seg=12); B.cyl('Gold', (.415, y, z + .035), (.415, y, z + .048), .022, seg=6); B.torus('Caliper', .020, .004, T(.415, y, z + .060), 18, 6); B.cyl('Metal', (.415, y, z + .045), (.415, y, z + .062), .005, seg=8)
        B.tube('Rubber', [(.415, y + .01, z - .02), (.425, y + .06, z - .05), (.425, 1.10, .745), (.40, 1.095, .72)] if j == 0 else [(.415, y - .01, z - .02), (.425, y - .06, z - .05), (.425, 1.11, .745), (.40, 1.10, .72)], .010, 8)
        B.tube('Metal', [(-.415, y, z + .01), (-.43, y + (.06 if j == 0 else -.06), z + .03), (-.42, 1.095, .80), (-.30, 1.095, .815)], .007, 8)
    B.box('DarkMetal', (.70, .050, .040), (0, 1.095, .715), .006); B.box('Metal', (.30, .046, .036), (-.14, 1.095, .815), .005); [B.cyl('Gold', (x, 1.095, .833), (x, 1.095, .850), .010, seg=6) for x in (-.24, -.18, -.12, -.06)]; B.lathe('Chrome', [(0, .026), (.010, .026), (.012, .022)], T(.06, 1.095, .815) @ align((0, .3, 1)), 20); B.lathe('Trim', [(.011, .022), (.011, 0)], T(.06, 1.095, .815) @ align((0, .3, 1)), 20)
    for s in (1, -1): B.tube('Rubber', [(s * .12, 1.11, .72), (s * .20, 1.38, .70), (s * .22, 1.50, .69)], .011, 8); B.tube('Gold', [(s * .30, 1.10, .73), (s * .34, 1.36, .705), (s * .34, 1.50, .70)], .006, 8)
    B.quad('Fabric', [(-.47, .63, .6615), (.47, .63, .6615), (.455, 1.50, .6615), (-.455, 1.50, .6615)])
def wheel_roadster(R1, W, Rr, n=10):
    """Many-spoke forged wheel with a carbon centre."""
    k = Kit(); h = W / 2; tyre_sport(k, R1, W, Rr); rim_barrel(k, W, Rr, 60); xo = h * .83; xh = h * .54
    for i in range(n):
        for sg in (1, -1):
            a = 2 * PI * (i + .5) / n; A = lambda r: a + sg * lerp(.055, .215, max(0, (r - .10) / (Rr - .10)) ** .85)
            spoke(k, [(r, A(r), x, w, d, .0025) for r, x, w, d in ((.098, xh - .004, .0105, .034), (.135, lerp(xh, xo, .22), .0078, .030), (.19, lerp(xh, xo, .62), .0070, .024), (Rr - .030, lerp(xh, xo, .94), .0074, .020), (Rr - .010, xo, .0100, .018))], 'Rim')
    k.lathe('Rim', [(xh - .05, .122), (xh - .010, .123), (xh + .000, .118), (xh + .001, .108)], XM, 48)
    k.lathe('Carbon', [(xh + .001, .110), (xh + .006, .108), (xh + .010, .090), (xh + .016, .055), (xh + .018, .040)], XM, 40); k.lathe('Trim', [(xh + .018, .040), (xh + .012, .038), (xh + .012, .034)], XM, 32); k.lathe('Metal', [(xh + .012, .034), (xh + .026, .032), (xh + .032, .026), (xh + .032, .018), (xh + .022, .016), (xh + .022, 0)], XM, 12)
    k.tube('Rubber', [(xo - .02, .03, Rr - .020), (xo + .008, .03, Rr - .030)], .004, 6); disc_brake(k, h * .10, .120, Rr - .040, 16, 4); return k
def rd_lod(cx):
    P, F, FC, plan, can = RD, cx.F, cx.FC, cx.plan, cx.can; K = Kit(); S = Skin(cx.wrap.solid(np.linspace(0, plan.L, 50), .5), F); C = Skin(can.solid(np.linspace(can.c0, can.c1, 20), .5), FC); mir = cx.mirp
    for sg in (1, -1):
        for y, r, rc in ((P['yf'], P['rf'], cx.Raf), (P['yr'], P['rr'], cx.Rar)): S.sub(cutter([(y + rc * math.cos(a), r + rc * math.sin(a)) for a in lin(0, 2 * PI, 25)[:-1]], *((.50, 1.4) if sg > 0 else (-1.4, -.50)), 'X'))
        zone(S, cx.hprism(0, sg), 'Headlight', K, F)
    zone(S, cutter(simp(cx.blade), 1.60, 3, 'Y'), 'Taillight', K, F); zone(S, cutter(simp(cx.panel_o), 1.60, 3, 'Y'), 'Trim', K, F); zone(S, cutter(simp(cx.bay), 1.8, 3, 'Y'), 'Carbon', K, F); zone(S, cutter(simp(cx.fo), -3, -1.6, 'Y'), 'Mesh', K, F); zone(S, cutter(simp(cx.cowl_p), .5, 1.5, 'Z'), 'Trim', K, F)
    sk = S.skin(('Paint', 'Trim')); low_band(sk, .185, lambda c: True); set_cn(sk, F, ('Paint', 'Carbon')); K.add(sk)
    for q in (cx.ws, cx.roof_p, cx.rg): zone(C, cutter(simp(q), .4, 2, 'Z'), 'Glass', K, FC)
    for sg in (1, -1):
        for q in (cx.sw, cx.qw): zone(C, cutter(simp(q), *((.2, 1.4) if sg > 0 else (-1.4, -.2)), 'X'), 'Glass', K, FC)
    K.add(C.skin(), None, nf=FC); G = can.solid(np.linspace(can.c0, can.c1, 14), .4); drop(G, (CUT,)); K.add(offset_skin(G, FC, -.03), 'Interior'); G.free()
    for y, r, rc in ((P['yf'], P['rf'], cx.Raf), (P['yr'], P['rr'], cx.Rar)): liner(K, y, r, rc - .002, .505, .93, .14, 'Trim', 12)
    K.add(bm_wing([((x, 2.015 + .03 * t, .930 + .006 * t), (x, 2.152 - .012 * t, .948 + .006 * t), .010, (0, -.12, 1)) for x, t in ((0, 0), (.45, .55), (.84, 1))], 3), 'Carbon', None, True)
    us = np.linspace(0, plan.of(4.5), 10); x, y, nx, ny = plan.at(us); K.add(orient_out(bm_rings([[V((max(0, x[i] + nx[i] * d) if i else 0, y[i] + ny[i] * d, z)) for d, z in ((-.1, .110), (.032, .108), (.032, .096), (-.1, .094))] for i in range(10)], False, True)), 'Carbon', None, True)
    K.hull('Carbon', [(sx * a, b, z) for sx in (1, -1) for a, b, z in ((.78, 1.66, .13), (.78, 1.66, .30), (.76, 2.02, .322), (.76, 2.0, .24))]); K.hull('Carbon', [(a, b, z) for a, b in ((.90, -.90), (.965, -.80), (.975, .75), (.92, .90)) for z in (.094, .116)], 0, True)
    K.hull('Paint', [(.955 + dx * .088, -.626 + dy, .885 + dz) for dx in (-1, 1) for dy, dz in ((-.05, -.026), (-.05, .026), (.034, -.036), (.034, .036))], .008, True); K.hull('Carbon', [(.86, -.67, .77), (.86, -.60, .77), (.92, -.63, .85), (.92, -.60, .85)], 0, True)
    for n, (p, d, r, L) in cx.thr.items(): K.lathe('Nozzle', [(-.5 * r, r * .75), (.0, r), (-.4 * r, r * .7)], T(p + d * .012) @ align(d), 10); K.lathe('Trim', [(-.4 * r, r * .72), (-.42 * r, 0)], T(p + d * .012) @ align(d), 8)
    log('LOD tris', K.tris); return K

def build_roadster():
    reset(RD_MATS); cx = Cx(); cx.plan, cx.wrap, cx.can = rd_shape(); cx.F, cx.FC = cx.wrap.field(), cx.can.field(); P = RD
    cx.parts = {n: Kit() for n in ('Body', 'Hood', 'Trunk', 'Door_FL', 'Door_FR', 'Bumper_F', 'Bumper_R', 'Glass_Windshield', 'Glass_Rear', 'Glass_FL', 'Glass_FR')}
    for fn in (rd_cut, rd_skins, rd_front, rd_rear, rd_sides, rd_interior, rd_tanks): fn(cx); log(fn.__name__, cx.parts['Body'].tris)
    top = lambda x, y, f=cx.F: f.ray((x, y, 4), (0, 0, -1))[0]
    piv = {'Body': (0, 0, 0), 'Hood': tuple(top(0, -1.135)), 'Trunk': tuple(top(0, 1.590, cx.FC)), 'Door_FL': (.915, -.79, .52), 'Door_FR': (-.915, -.79, .52), 'Bumper_F': (0, -1.86, .32), 'Bumper_R': (0, 1.92, .40)}; objs = {}
    for n, k in cx.parts.items():
        if n.startswith('Glass'): c = [v.co for v in k.bm.verts]; piv[n] = tuple((max(p[i] for p in c) + min(p[i] for p in c)) / 2 for i in range(3))
        objs[n] = finish(k, n, piv[n], parent=objs.get('Door_' + n[-2:]) if n in ('Glass_FL', 'Glass_FR') else None)
    for n, sg, y, x, r, w, rr in (('FL', 1, P['yf'], P['xf'], P['rf'], P['wf'], P['kf']), ('FR', -1, P['yf'], P['xf'], P['rf'], P['wf'], P['kf']), ('RL', 1, P['yr'], P['xr'], P['rr'], P['wr'], P['kr']), ('RR', -1, P['yr'], P['xr'], P['rr'], P['wr'], P['kr'])):
        for suf, k in (('', wheel_roadster(r, w, rr)), ('_L1', wheel_lod(r, w, rr))):
            if sg < 0: k.bm.transform(MIRX); bmesh.ops.reverse_faces(k.bm, faces=k.bm.faces)
            o = finish(k, 'Wheel_' + n + suf, sharp=40)
            if suf: o.parent = objs['Wheel_' + n]
            else: o.location = (sg * x, y, r)
            objs['Wheel_' + n + suf] = o
    objs['Body_L1'] = finish(rd_lod(cx), 'Body_L1'); objs['Seat'] = empty('Seat', cx.hip)
    for n, (p, d, r, L) in cx.thr.items(): objs['Thr_' + n] = empty('Thr_' + n, p + d * .002)
    bpy.context.view_layer.update(); ol = list(objs.values()); report('roadster', ol); cx.objs = objs; export_fbx(os.path.join(OUT, 'car_roadster.fbx'), ol)
    if os.environ.get('CHECK'): check_sheet('car_roadster_sport', ol, os.environ['CHECK'], scale=5.2)
    elif not os.environ.get('NOREND'): preview_roadster(cx)
def preview_roadster(cx):
    o = cx.objs
    for n, ob in o.items():
        if n.endswith('_L1'): ob.hide_render = True
    stage(); fit = [x for n, x in o.items() if x.type == 'MESH' and not n.endswith('_L1')]; S = lambda *a, **k: shot('car_roadster', *a, size=(960, 600), **k)
    S('front', fit, -.75, .16); S('rear', fit, -2.45, .22); S('side', fit, -PI / 2, .03); S('nozzles', fit, PI - .25, .16, (0, 2.12, .50), 2.1); S('interior', fit, -1.95, .62, (.10, -.05, .72), 2.2, 36); S('sill', fit, -1.25, .02, (-.95, -.70, .25), 1.8); S('tail', fit, PI - .5, .55, (0, 1.2, .9), 2.6); S('nose', fit, -.10, .07); S('cockpit', fit, PI - .12, .30, (.16, -.62, .66), .98, 22)
BUILD['roadster'] = build_roadster


# ================================================================== emergency vehicles: shared parts
SIREN = {'SirenRed': ((1.0, .04, .04), 0, .2, 2, ''), 'SirenBlue': ((.05, .2, 1.0), 0, .2, 2, '')}
def text_bm(s, size, depth, bold=.012):
    """Raised lettering in the XY plane (reads along +X, faces +Z), back faces removed."""
    cu = bpy.data.curves.new('txt', 'FONT'); cu.body = s; cu.size = size; cu.extrude = depth / 2; cu.offset = bold * size; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.resolution_u = 2; ob = bpy.data.objects.new('txt', cu); bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg)); bm = bmesh.new(); bm.from_mesh(me); bpy.data.objects.remove(ob); bpy.data.curves.remove(cu); bpy.data.meshes.remove(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=size * 2e-4); bm.normal_update(); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -.9], context='FACES'); bm.transform(T(0, 0, depth / 2)); return bm
def text(k, mat, s, size, p, n, up=(0, 0, 1), depth=.006, mirror=False):
    bm = text_bm(s, size, depth)
    if mirror: bm.transform(MIRX); bmesh.ops.reverse_faces(bm, faces=bm.faces)
    k.add(bm, mat, stick(p, n, up), False, 30)
def star6(k, mat, p, n, r, depth=.005):
    """Plain six-armed star made of three crossed bars."""
    w = r * .235; pts = []
    for i in range(6):
        a = PI / 2 + PI * i / 3; c, s = math.cos(a), math.sin(a); pts += [(c * r + s * w, s * r - c * w), (c * r - s * w, s * r + c * w), (2 * w * math.cos(a + PI / 6), 2 * w * math.sin(a + PI / 6))]
    k.add(bm_prism(pts, 0, depth), mat, stick(p, n), False, 30)
def flasher(k, p, n, w, h, mat, frame='Chrome', d=.030):
    """Rectangular warning light: bezel, reflector rim, ribbed lens."""
    M = stick(p, n); k.add(bm_box(w + .022, h + .022, .012, .004), frame, M @ T(0, 0, .006)); k.add(bm_box(w, h, d, min(.010, h * .2)), mat, M @ T(0, 0, .012 + d / 2))
    m = max(2, int(w / .045))
    for i in range(m): k.add(bm_box(w / m * .62, h * .62, .004), mat, M @ T((i + .5) * w / m - w / 2, 0, .012 + d + .001))
def lightbar(k, c, length, cells, h=.085, depth=.22, along='X', base='Trim'):
    """Roof light bar: base rail, lens cells by material name, dividers, end caps."""
    M = T(c) if along == 'X' else T(c) @ Rm(0, 0, PI / 2); n = len(cells); w = length / n
    k.add(bm_box(length + .04, depth * .9, .030, .008), base, M @ T(0, 0, .015)); k.add(bm_box(length * .97, depth * .62, h, .006), 'DarkMetal', M @ T(0, 0, .03 + h / 2))
    for i, m in enumerate(cells): k.add(bm_box(w * .95, depth, h, .016, 2), m, M @ T(-length / 2 + (i + .5) * w, 0, .03 + h / 2))
    k.add(bm_box(length + .02, depth * .92, .012, .005), base, M @ T(0, 0, .03 + h + .004))
    for s in (1, -1): k.add(bm_box(.03, depth * .96, h + .02, .008), base, M @ T(s * (length / 2 + .006), 0, .03 + h / 2))
def shutter(k, mat, x, y0, y1, z0, z1, side, pitch=.052, frame='Chrome', handle=True, axis='X'):
    """Roller-shutter door with real slats, guide frame, drip rail, bar handle.  axis X: side = +1 / -1 wall at x; axis Y: wall at y = x facing +Y, y0..y1 is an x range."""
    P = (lambda a, z, d: V((side * (x + d), a, z))) if axis == 'X' else (lambda a, z, d: V((a, x + d, z))); n = max(3, int(round((z1 - z0) / pitch))); rows = []; h = (z1 - z0) / n
    for i in range(n):
        for f, d in ((0.0, .002), (.12, .012), (.5, .016), (.88, .012)): rows.append([P(y0, z0 + (i + f) * h, d), P(y1, z0 + (i + f) * h, d)])
    rows.append([P(y0, z1, .002), P(y1, z1, .002)]); nd = V((side, 0, 0)) if axis == 'X' else V((0, 1, 0)); k.add(orient_up(bm_sheet(rows), nd), mat, None, False, 22)
    fr = [(y0 - .022, z0 - .022), (y1 + .022, z0 - .022), (y1 + .022, z1 + .03), (y0 - .022, z1 + .03)]
    for (a, b), (c, d) in zip(fr, fr[1:] + fr[:1]):
        A, B = P(a, b, .010), P(c, d, .010); m = (A + B) / 2; e = B - A; hor = abs(e.z) < 1e-6; L = e.length + .045; s = (.044, L, .045) if hor and axis == 'X' else ((.044, .045, L) if axis == 'X' else ((L, .044, .045) if hor else (.045, .044, L))); k.box(frame, s, m, .006)
    if handle: m = P((y0 + y1) / 2, z0 + h * 1.5, .026); k.box('Chrome', (.022, (y1 - y0) * .55, .024) if axis == 'X' else ((y1 - y0) * .55, .022, .024), m, .006)
def hinge_door(k, p, n, w, h, mat='Paint', gasket='Trim', th=.016, handle=(.0, 0), hinges=0):
    """Raised compartment door on a flat wall: rubber gasket, bevelled panel, paddle handle."""
    M = stick(p, n); k.add(bm_box(w + .020, h + .020, .006), gasket, M @ T(0, 0, .002)); k.add(bm_box(w, h, th, .006, 2), mat, M @ T(0, 0, th / 2 + .003))
    if handle: a, b = handle; k.add(bm_box(.115, .075, .008, .004), 'Chrome', M @ T(a, b, th + .004)); k.add(bm_box(.085, .045, .012, .004), 'DarkMetal', M @ T(a, b, th + .007)); k.add(bm_box(.078, .020, .012, .004), 'Chrome', M @ T(a, b + .008, th + .014))
    for i in range(hinges): z = lerp(-h * .38, h * .38, i / max(1, hinges - 1)); k.add(bm_cyl(.009, .009, .07, 8), 'Chrome', M @ T(math.copysign(w / 2 + .006, hinges), z - .035, th * .7) @ Rm(-PI / 2, 0, 0))
def rail(k, pts, r=.016, mat='Chrome', feet=True, out=None):
    k.tube(mat, pts, r, 8)
    if feet:
        for p in (pts[0], pts[-1]): k.sphere(mat, r * 1.5, p, (1, 1, 1), 8, 6)
def tread_plate(k, size, pos, n=(8, 4), mat='Metal'):
    """Checker plate: slab + small raised bars on the top."""
    k.box(mat, size, pos, min(.008, size[2] * .3)); sx, sy, sz = size
    n = (max(2, n[0] * 2 // 3), max(2, n[1] * 2 // 3))
    for i in range(n[0]):
        for j in range(n[1]): k.box(mat, (sx / n[0] * .42, .010, .004) if (i + j) % 2 else (.010, sy / n[1] * .42, .004), (pos[0] - sx / 2 + (i + .5) * sx / n[0], pos[1] - sy / 2 + (j + .5) * sy / n[1], pos[2] + sz / 2 + .001), 0)
def tyre_rib(k, R1, W, Rr, x0=0.0, seg=52, lugs=34):
    h = W / 2; g, gw = .011, .0075; top = lambda x: R1 - .006 * (x / h) ** 2 * (1 + (x / h) ** 4); M = T(x0, 0, 0) @ XM
    prof = [(-h * .78, Rr - .012), (-h * .88, Rr + .016), (-h, lerp(Rr, R1, .42)), (-h * .985, lerp(Rr, R1, .74)), (-h * .93, R1 - .022), (-h * .86, R1 - .007)]
    for x in (-.42, 0, .42): x *= h; prof += [(x - gw - .002, top(x)), (x - gw * .7, top(x) - g), (x + gw * .7, top(x) - g), (x + gw + .002, top(x))]
    prof += [(h * .86, R1 - .007), (h * .93, R1 - .022), (h * .985, lerp(Rr, R1, .74)), (h * 1.012, lerp(Rr, R1, .60)), (h * 1.012, lerp(Rr, R1, .50)), (h, lerp(Rr, R1, .42)), (h * .95, Rr + .030), (h * .96, Rr + .020), (h * .88, Rr + .012), (h * .78, Rr - .012)]; k.add(bm_lathe(prof, seg), 'Rubber', M, hard=50)
    for i in range(lugs):
        for sg in (1, -1):
            A = Rm(2 * PI * (i + (.5 if sg < 0 else 0)) / lugs, 0, 0); r0, r1 = top(h * .66) + .001, R1 - .0055; w = .0085; q = [V((x0 + sg * x, d, r)) for x, r, d in ((h * .60, r0, -w), (h * .88, r1, -w + .012), (h * .88, r1, w + .012), (h * .60, r0, w))]; k.quad('Trim', [A @ c for c in (q if sg > 0 else q[::-1])])
            q = [V((x0 + sg * x, d, r)) for x, r, d in ((h * .885, R1 - .0052, -w + .012), (h * .962, R1 - .034, -w + .012), (h * .962, R1 - .034, w + .012), (h * .885, R1 - .0052, w + .012))]; k.quad('Trim', [A @ c for c in (q if sg > 0 else q[::-1])])
def wheel_service(R1, W, Rr, off=0.0, holes=8, lugs=8, mat='Chrome', hub='Chrome'):
    """Commercial wheel; off > 0 makes a dual pair (outer tyre at +off, inner at -off) with a deep-dish outer rim."""
    k = Kit(); h = W / 2; tyre_rib(k, R1, W, Rr, off); dual = off > 0; xo = off + h * .80; face = off - h * .55 if dual else h * .30
    k.lathe(mat, [(xo - .004, Rr - .012), (xo + .012, Rr + .010), (xo + .006, Rr - .002), (xo - .012, Rr - .016), (face + .03, Rr - .024), (face + .006, Rr - .034), (face, Rr - .060), (face + (.006 if dual else .022), Rr * .62), (face + (.020 if dual else .040), Rr * .52), (face + (.020 if dual else .040), Rr * .40)], XM, 48)
    k.lathe('DarkMetal', [(-off - h * .8, Rr - .012) if dual else (-h * .8, Rr - .012), (face - .02, Rr - .034), (face + .004, Rr - .034)][::-1], XM, 28)
    for i in range(holes): a = 2 * PI * i / holes; r = Rr * .80; bm = bmesh.new(); bmesh.ops.create_circle(bm, cap_ends=True, segments=12, radius=1); bm.transform(Matrix.Diagonal((Rr * .085, Rr * .125, 1, 1))); bm.normal_update(); [f.normal_flip() for f in bm.faces if f.normal.z < 0]; k.add(bm, 'Trim', Rm(a, 0, 0) @ T(face + .0035 + (.004 if not dual else .002), 0, r) @ XM @ Rm(0, 0, PI / 2))
    f2 = face + (.020 if dual else .040)
    for i in range(lugs): a = 2 * PI * i / lugs; k.bolts('Chrome', [(f2 - .002, Rr * .465 * math.sin(a), Rr * .465 * math.cos(a))], (1, 0, 0), .0125, .020)
    k.lathe(hub, [(f2, Rr * .41), (f2 + .004, Rr * .36), (f2 + .030, Rr * .34), (f2 + .045, Rr * .30), (f2 + (.075 if dual else .060), Rr * .20), (f2 + (.085 if dual else .066), Rr * .10), (f2 + (.085 if dual else .066), 0)], XM, 32)
    for i in range(6): a = 2 * PI * (i + .5) / 6; k.bolts('Metal', [(f2 + .030, Rr * .315 * math.sin(a), Rr * .315 * math.cos(a))], (1, 0, 0), .007, .008)
    if dual: tyre_rib(k, R1, W, Rr, -off, 40, 0)
    k.lathe('DarkMetal', [(-h * .5, 0), (-h * .5, Rr * .62), (-h * .1, Rr * .66), (-h * .1, 0)] if not dual else [(-off - h * .4, 0), (-off - h * .4, Rr * .66), (-off, Rr * .70), (-off, 0)], XM, 24); return k
def wheel_service_lod(R1, W, Rr, off=0.0, mat='Chrome'):
    k = Kit(); h = W / 2
    for x in ((off, -off) if off else (0.0,)): k.lathe('Rubber', [(x - h * .85, Rr * .96), (x - h, lerp(Rr, R1, .5)), (x - h * .9, R1), (x + h * .9, R1), (x + h, lerp(Rr, R1, .5)), (x + h * .88, Rr)], XM, 16)
    f = off - h * .55 if off else h * .3; k.lathe(mat, [(off + h * .88, Rr), (f, Rr * .88), (f + .02, Rr * .45), (f + .06, Rr * .25), (f + .06, 0)], XM, 14); return k
def zband(bm, z0, z1, test, mat, base='Paint'):
    """Recolour the part of vertical painted walls between two heights (clean cut)."""
    for z in (z0, z1):
        pi = MI(base); fs = [f for f in bm.faces if f.material_index == pi and min(v.co.z for v in f.verts) < z - 1e-5 and max(v.co.z for v in f.verts) > z + 1e-5 and test(f.calc_center_median(), f.normal)]
        if fs: bmesh.ops.bisect_plane(bm, geom=fs + list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}), plane_co=(0, 0, z), plane_no=(0, 0, 1), dist=1e-5)
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median()
        if f.material_index == MI(base) and z0 < c.z < z1 and test(c, f.normal): f.material_index = MI(mat)
def rbox(x0, x1, y0, y1, z0, z1, r=.03, seg=3):
    b = bm_box(x1 - x0, y1 - y0, z1 - z0, r, seg); b.transform(T((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)); return b
def box_bm(x0, x1, y0, y1, z0, z1, mat): return paint_all(rbox(x0, x1, y0, y1, z0, z1, 0), mat)
def finish_vehicle(cx, name, piv, wheels, lod):
    """Kits -> objects, wheels (list of (suffix, side, y, x, r, kit, lod kit)), LOD, Seat and extra empties, export."""
    objs = {}
    for n, k in cx.parts.items():
        if not len(k.bm.faces): continue
        if n.startswith('Glass'): c = [v.co for v in k.bm.verts]; piv[n] = tuple((max(p[i] for p in c) + min(p[i] for p in c)) / 2 for i in range(3))
        objs[n] = finish(k, n, piv[n], parent=objs.get('Door_' + n[-2:]) if n[-3:] in ('_FL', '_FR', '_RL', '_RR') and n.startswith('Glass') else None)
    for suf, sg, y, x, r, mk, ml in wheels:
        for tail, k in (('', mk()), ('_L1', ml())):
            if sg < 0: k.bm.transform(MIRX); bmesh.ops.reverse_faces(k.bm, faces=k.bm.faces)
            o = finish(k, 'Wheel_' + suf + tail, sharp=40)
            if tail: o.parent = objs['Wheel_' + suf]
            else: o.location = (sg * x, y, r)
            objs['Wheel_' + suf + tail] = o
    objs['Body_L1'] = finish(lod, 'Body_L1'); objs['Seat'] = empty('Seat', cx.hip)
    for n, p in getattr(cx, 'empties', {}).items(): objs[n] = empty(n, p)
    bpy.context.view_layer.update(); ol = list(objs.values()); report(name, ol); cx.objs = objs; export_fbx(os.path.join(OUT, 'car_%s.fbx' % name), ol); return ol
def preview_service(cx, name, views):
    for n, ob in cx.objs.items():
        if n.endswith('_L1'): ob.hide_render = True
    stage(); fit = [x for n, x in cx.objs.items() if x.type == 'MESH' and not n.endswith('_L1')]
    for v, kw in views: shot('car_' + name, v, fit, size=(960, 600), **kw)

# ================================================================== box ambulance on a cutaway van chassis
AM = dict(yf=-2.10, yr=1.95, r=.385, w=.235, xf=.862, xr=.800, off=.133, kr=.215, ra=.462)
def am_shape():
    plan = Plan([(0, -2.955), (.40, -2.942), (.68, -2.900), (.86, -2.805), (.95, -2.655), (.985, -2.42), (1.0, -2.10), (1.0, -1.70), (1.0, -1.25), (1.0, -.95), (.99, -.80), (.95, -.735), (.80, -.715), (.40, -.71), (0, -.709)])
    rows = [
        dict(d=-.10, z={0: .52, 4: .47, 6: .45, 8: .42, 14: .42}),
        dict(d=-.02, z={0: .54, 4: .49, 6: .47, 8: .40, 14: .40}, h=.012),
        dict(d=0, z={0: .63, 4: .61, 6: .59, 8: .50, 14: .50}, h=.012),
        dict(d={0: -.004, 5: 0, 8: -.026, 14: -.01}, z={0: .78, 6: .77, 8: .70, 14: .70}),
        dict(d=.002, z={0: .92, 4: .93, 6: .965, 8: .985, 14: .99}, h=.012),
        dict(d={0: -.014, 8: -.020, 14: -.01}, z={0: 1.02, 6: 1.10, 8: 1.12, 14: 1.13}),
        dict(d={0: -.022, 4: -.012, 8: 0, 14: 0}, z={0: 1.095, 4: 1.13, 6: 1.195, 8: 1.245, 10: 1.262, 14: 1.265}, h={0: .03, 5: .02, 8: .012, 14: .012}),
        dict(d={0: -.10, 4: -.075, 6: -.058, 8: -.045, 14: -.04}, z={0: 1.165, 4: 1.215, 6: 1.290, 7: 1.335, 8: 1.348, 14: 1.352}, h={0: .05, 6: .03, 8: .02, 14: .02}),
        dict(d={0: -.22, 6: -.18, 8: -.14, 14: -.12}, z={0: 1.215, 4: 1.272, 6: 1.352, 7: 1.380, 8: 1.370, 14: 1.370}, h=.05)]
    zc = Cv([(-2.74, 1.225), (-2.5, 1.300), (-2.2, 1.368), (-2.0, 1.404), (-1.85, 1.415), (-.7, 1.40)], .05)
    wrap = Wrap(plan, rows, zc, lambda t, y: t**2.4, tops=(.88, .70, .40, 0), fan=Cv([(plan.of(i), q) for i, q in {0: 0, 1: .10, 2: .20, 3: .28, 4: .28, 5: .20, 6: .10, 7.5: 0, 14: 0}.items()], .05))
    can = Canopy(zr=[(-2.14, 1.30), (-2.02, 1.402), (-1.7, 1.705), (-1.44, 1.950), (-1.32, 2.032), (-1.18, 2.076), (-.9, 2.096), (-.70, 2.10)], xr=[(-2.14, .87), (-2.02, .855), (-1.4, .805), (-1.15, .80), (-.7, .80)],
                 zl=[(-2.14, 1.30), (-2.02, 1.400), (-1.7, 1.685), (-1.44, 1.910), (-1.32, 1.985), (-1.18, 2.026), (-.9, 2.046), (-.7, 2.050)], xb=[(-2.14, .905), (-2.02, .905), (-1.4, .940), (-.7, .948)],
                 zb=[(-2.14, 1.28), (-2.02, 1.352), (-1.4, 1.356), (-.7, 1.36)], bow=[(-2.14, .15), (-2.02, .14), (-1.3, .08), (-.9, .015), (-.7, 0)], hold=[(-2.14, .014), (-.7, .016)], bulge=[(-2.14, 0), (-1.8, .008), (-.7, .008)], crown=2.6, skirt=.06, sm=.015)
    return plan, wrap, can
def am_cols(plan):
    u = [0.0]
    while u[-1] < plan.L: x, y, nx, ny = plan.at(u[-1]); u.append(u[-1] + (.050 if y < -2.5 and x > .7 else (.075 if y < -2.3 else .10)))
    u = np.array(u); return u * plan.L / u[-1]
def am_cut(cx):
    plan, wrap, can, F, FC, P = cx.plan, cx.wrap, cx.can, cx.F, cx.FC, AM; S = cx.S = Skin(wrap.solid(am_cols(plan)), F); C = cx.C = Skin(can.solid(np.array(sorted(set(np.round(np.concatenate([np.linspace(-2.14, -1.98, 4), np.linspace(-1.9, -1.5, 7), np.linspace(-1.46, -1.16, 7), np.linspace(-1.0, -.70, 4)]), 4))))), FC); mir = cx.mir = lambda q: [(-x, z) for x, z in q][::-1]; ra = P['ra']; TRIM = lambda c: paint_all(c, 'Trim')
    for sg in (1, -1): S.sub(cutter([(P['yf'] + ra * math.cos(a), P['r'] + ra * math.sin(a)) for a in lin(0, 2 * PI, 61)[:-1]], *((.55, 1.4) if sg > 0 else (-1.4, -.55)), 'X'))
    S.sub(cutter([(-3.4, -1), (-2.545, -1), (-2.545, .60), (-2.66, .700), (-3.4, .700)], -1.4, 1.4, 'X'))
    cx.hlp = dens(rpoly([(.560, .790), (.84, .800), (1.02, .835), (1.02, 1.060), (.88, 1.072), (.560, 1.060)], [.02, 0, 0, 0, 0, .02]), .07); cx.hl = []
    for sg in (1, -1): q = cx.hlp if sg > 0 else mir(cx.hlp); cx.hl.append(keep_only(bool_bm(S.bm, cutter(opoly(q, -.0015), -3.4, -2.60, 'Y'), 'INTERSECT', keep=False), ('Paint',))); S.sub(TRIM(cutter(opoly(q, .0025), -3.4, -2.60, 'Y')))
    cx.gr = dens(rpoly([(-.525, .755), (.525, .755), (.525, 1.065), (-.525, 1.065)], .04), .08); S.sub(TRIM(cutter(cx.gr, -3.4, -2.74, 'Y')))
    arc = [(x, -2.085 + .13 * (x / .80)**2) for x in lin(.80, -.80, 15)]; cx.hood_p = dens([(-.66, -3.3), (.66, -3.3), (.74, -2.62), (.80, -2.3)] + arc + [(-.80, -2.3), (-.74, -2.62)], .10); zf = [(-3.4, 1.150), (-2.6, 1.10), (-1.6, 1.10), (-1.6, 2.0), (-3.4, 2.0)]
    hc = lambda g: bool_bm(cutter(opoly(cx.hood_p, g), .7, 1.8, 'Z'), cutter([(y, z - g) for y, z in zf], -1.4, 1.4, 'X'), 'INTERSECT', keep=False)
    cx.hood = keep_only(bool_bm(S.bm, paint_all(hc(-GAP), CUT), 'INTERSECT', keep=False), ('Paint',)); S.sub(paint_all(hc(GAP), 'Trim')); S.sub(TRIM(cutter(rpoly([(-.535, -2.68), (.535, -2.68), (.535, -2.15), (-.535, -2.15)], .05), .66, 1.3, 'Z')))
    cx.cowl_p = dens([(x, -2.085 + .13 * (x / .80)**2) for x in lin(.80, -.80, 15)] + [(-.80, -1.7), (.80, -1.7)], .1); cx.cowl = S.panel(cx.cowl_p, .9, 1.8, 'Z', 0)
    cb = [(float(can.xb(c)) - .03, float(c + can.bow(c) * (can.xr(c) / .72)**2)) for c in lin(-1.86, -.80, 18)]; fr = [(p.x, p.y) for p in [can.pt(-1.96, t) for t in lin(0, .95, 8)]]; h_ = [(x, y + .02) for x, y in fr] + [p for p in cb if p[1] > fr[-1][1] + .06] + [(.91, -.76)]
    cx.cab = h_ + [(-x, y) for x, y in h_[::-1][:-1]]; S.sub(paint_all(cutter(cx.cab, .62, 2.3, 'Z'), 'Interior'))
    up = lambda c0, c1, n, t=1.05: [(p.y, p.z) for p in [can.pt(c, t) for c in lin(c0, c1, n)]]
    cx.dF = dens(rpoly([(-1.585, .455), (-.885, .455), (-.872, 1.0), (-.872, 2.003)] + up(-.94, -1.80, 12) + [(-1.845, 1.36), (-1.86, 1.10), (-1.83, .97), (-1.70, .88), (-1.60, .74)], [.04, .03, 0, .02] + [0] * 12 + [.03, .06, .06, .06, .06]), .08)
    cx.wF = dens(rpoly([(-1.655, 1.370), (-.925, 1.378), (-.925, 1.965)] + up(-1.0, -1.62, 9, 1.10), [.05, .03, .03] + [0] * 9), .07); cx.doors, cx.frames, cx.side, cx.door_in, cx.frit = {}, {}, {}, {}, {}
    for nm, sg in (('FL', 1), ('FR', -1)):
        X0, X1 = (.45, 1.4) if sg > 0 else (-1.4, -.45); dp, wp = cx.dF, cx.wF
        cx.door_in[nm] = keep_only(bool_bm(S.bm, cutter(opoly(dp, -.034), X0, X1, 'X'), 'INTERSECT', keep=False), ('Paint',)); cx.doors[nm] = keep_only(bool_bm(S.bm, cutter(opoly(dp, -GAP), X0, X1, 'X'), 'INTERSECT', keep=False), ('Paint',)); S.sub(cutter(opoly(dp, GAP), X0, X1, 'X')); wc = lambda g: cutter(opoly(wp, g), X0, X1, 'X')
        fr_ = bool_bm(C.bm, cutter(opoly(dp, -GAP), X0, X1, 'X'), 'INTERSECT', keep=False); g_ = bool_bm(fr_, wc(-.0018), 'INTERSECT', keep=False); cx.frit[nm] = keep_only(bool_bm(g_, wc(-.026), 'DIFFERENCE', keep=False), ('Paint',)); cx.side[nm] = keep_only(g_, ('Paint',)); cx.frames[nm] = keep_only(bool_bm(fr_, wc(.0018), 'DIFFERENCE', keep=False), ('Paint',)); fr_.free(); C.sub(cutter(opoly(dp, GAP), X0, X1, 'X'))
    def cpoly(q): a = [can.pt(c, t) for c, t in q]; a = [(p.x, p.y) for p in a]; return a + [(-x, y) for x, y in a[::-1]]
    cx.ws = cpoly([(-1.995, t) for t in lin(0, .88, 9)] + [(-1.98, .915)] + [(c, .925) for c in lin(-1.92, -1.42, 8)] + [(-1.36, .90)] + [(-1.345, t) for t in lin(.86, 0, 8)])
    q = keep_only(bool_bm(C.bm, cutter(opoly(cx.ws, -.002), 1.0, 2.4, 'Z'), 'INTERSECT', keep=False), ('Paint', CUT)); cx.frit_w = keep_only(bool_bm(q, cutter(opoly(cx.ws, -.040), 1.0, 2.4, 'Z'), 'DIFFERENCE', keep=False), ('Paint',)); cx.wind = C.panel(cx.ws, 1.0, 2.4, 'Z', .0025); C.sub(cutter([(-.80, .5), (.5, .5), (.5, 3), (-.80, 3)], -1.5, 1.5, 'X')); cx.rest = C.skin()
    # ---- box module: hollow shell with windows, arches and the rear door opening
    X = cx.X = Skin(paint_all(rbox(-1.2, 1.2, -.80, 3.42, .52, 2.62, .045, 3), 'Paint'), None); X.sub(box_bm(-1.155, 1.155, -.745, 3.37, .88, 2.545, 'Interior'))
    for sg in (1, -1): X.sub(TRIM(cutter([(P['yr'] + .475 * math.cos(a), P['r'] + .475 * math.sin(a)) for a in lin(0, 2 * PI, 49)[:-1]], *((.70, 1.4) if sg > 0 else (-1.4, -.70)), 'X')))
    cx.bw = [(1, rpoly([(-.02, 1.76), (.78, 1.76), (.78, 2.12), (-.02, 2.12)], .05)), (-1, rpoly([(.04, 1.76), (.60, 1.76), (.60, 2.14), (.04, 2.14)], .05))]
    for sg, w in cx.bw: X.sub(TRIM(cutter(w, *((1.1, 1.4) if sg > 0 else (-1.4, -1.1)), 'X')))
    cx.rw = [rpoly([(s * .10, 1.50), (s * .63, 1.50), (s * .63, 2.10), (s * .10, 2.10)], .05) for s in (1, -1)]
    for w in cx.rw: X.sub(TRIM(cutter(w, 3.2, 3.6, 'Y')))
    cx.td = dens(rpoly([(-.735, .905), (.735, .905), (.735, 2.30), (-.735, 2.30)], .035), .3); t = bool_bm(X.bm, cutter(opoly(cx.td, -GAP), 3.30, 3.6, 'Y'), 'INTERSECT', keep=False); cx.trunk = keep_only(t, ('Paint', 'Interior', 'Trim')); X.sub(cutter(opoly(cx.td, GAP), 3.30, 3.6, 'Y')); log('ambulance cuts done')
def am_skins(cx):
    F, FC, P, pt = cx.F, cx.FC, AM, cx.parts; B = pt['Body']; ra = P['ra']; is_arch = lambda p: abs(p.x) > .6 and p.z > .4 and abs(math.hypot(p.y - P['yf'], p.z - P['r']) - ra) < .007
    RIM['pgap'] = [(.0014, .003, 'Paint', True), (.0018, .024, 'Trim', True)]; RIM['pdoor'] = [(.0014, .003, 'Paint', True), (.0018, .045, 'Trim', True), (.030, .045, 'Trim', False), (.030, .13, 'Paint', False)]; RIM['parch'] = [(0, .0035, 'Paint', True), (-.004, .05, 'Trim', True)]
    sk = keep_only(cx.S.bm.copy(), ('Paint', 'Trim', 'Interior')); walls = keep_only(sk.copy(), ('Trim', 'Interior')); keep_only(sk, ('Paint',)); bmesh.ops.delete(sk, geom=[f for f in sk.faces if f.calc_center_median().y > -.795], context='FACES'); set_cn(sk, F)
    rim(sk, F, lambda p, n, o: None if p.y > -.80 else ('parch' if is_arch(p) else ('pdoor' if abs(p.x) > .6 and near_poly(cx.dF, (p.y, p.z), .012) else (None if p.z < .5 else 'pgap'))), RIM); B.add(sk); B.add(walls)
    set_cn(cx.cowl, F); rim(cx.cowl, F, lambda p, n, o: 'pgap', RIM); paint_all(cx.cowl, 'Trim'); B.add(cx.cowl)
    RIM['pdr'] = [(.0014, .0030, 'Paint', True), (.0018, .030, 'Trim', True), (-.030, .034, 'Paint', False), (-.030, .10, 'Paint', False)]; RIM['pfr'] = [(.0012, .0026, 'Paint', True), (.0016, .030, 'Trim', True)]
    for nm in cx.doors:
        K = pt['Door_' + nm]; bm = cx.doors[nm]; set_cn(bm, F); rim(bm, F, lambda p, n, o: 'pdr', RIM); K.add(bm); inn = decim(cx.door_in[nm], .30); K.add(offset_skin(inn, F, -.100, True), 'Interior'); inn.free()
        fr = cx.frames[nm]; f2 = fr.copy(); set_cn(fr, FC); rim(fr, FC, lambda p, n, o: 'pfr' if p.z > 1.35 else None, RIM); K.add(fr); K.add(offset_skin(f2, FC, -.028, True), 'Trim'); f2.free()
        G = pt['Glass_' + nm]; G.add(paint_all(cx.side[nm], 'Glass'), None, nf=FC); fq = cx.frit[nm]; G.add(paint_all(offset_skin(fq, FC, .0011), 'Trim'), None, nf=FC); G.add(paint_all(offset_skin(fq, FC, -.004, True), 'Trim')); fq.free()
    h = cx.hood; hi = h.copy(); set_cn(h, F); rim(h, F, lambda p, n, o: 'pgap', RIM); pt['Hood'].add(h); hi = decim(hi, .4); pt['Hood'].add(offset_skin(hi, F, -.026, True), 'Trim'); hi.free()
    k = pt['Glass_Windshield']; k.add(paint_all(cx.wind, 'Glass'), None, nf=FC); k.add(paint_all(offset_skin(cx.frit_w, FC, .0011), 'Trim'), None, nf=FC); k.add(paint_all(offset_skin(cx.frit_w, FC, -.004, True), 'Trim'))
    rest = cx.rest; inn = rest.copy(); set_cn(rest, FC); RIM['pil'] = [(.0010, .0024, 'Paint', True), (.0014, .030, 'Trim', True)]; rim(rest, FC, lambda p, n, o: 'pil' if p.z > 1.38 and p.y < -.82 else None, RIM); B.add(rest); B.add(offset_skin(inn, FC, -.028, True), 'Fabric'); inn.free()
    # box shell and rear doors
    xk = keep_only(cx.X.bm.copy(), ('Paint', 'Interior', 'Trim')); RIM['bx'] = [(.0014, .003, 'Paint', True), (.0018, .05, 'Trim', False)]; rim(xk, lambda p: V((0, 1, 0)), lambda p, n, o: 'bx' if p.y > 3.415 else None, RIM); B.add(xk)
    t = cx.trunk; rim(t, lambda p: V((0, 1, 0)) if p.y > 3.40 else V((0, -1, 0)), lambda p, n, o: 'bx' if p.y > 3.415 else None, RIM); pt['Trunk'].add(t); log('ambulance skins', B.tris)
def am_front(cx):
    F, FC, plan, pt, can = cx.F, cx.FC, cx.plan, cx.parts, cx.can; B, BF, H = pt['Body'], pt['Bumper_F'], pt['Hood']; front = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] + V((0, d, 0)))(F.ray((x, -6, z), (0, 1, 0))); top = lambda x, y, d=0.0: F.ray((x, y, 4), (0, 0, -1))[0] - V((0, 0, d))
    sec = [(-.07, .695), (.030, .695), (.052, .684), (.062, .660), (.062, .585), (.052, .556), (.030, .540), (.030, .505), (.042, .490), (.040, .452), (.015, .430), (-.07, .430)]; b = band_solid(plan, sec, 0, plan.u_at_y(-2.585), 26, 'Chrome')
    for f in b.faces:
        if f.calc_center_median().z < .548: f.material_index = MI('Trim')
    for q in ([(-.30, .575), (.30, .575), (.30, .645), (-.30, .645)], [(.50, .580), (.66, .580), (.66, .645), (.50, .645)], [(-.66, .580), (-.50, .580), (-.50, .645), (-.66, .645)]): n = bool_bm(b, paint_all(cutter(dens(rpoly(q, .012), .2), -3.5, -2.945, 'Y'), 'Trim'), 'DIFFERENCE', keep=False); b.free(); b = n
    BF.add(b, None, None, False, 24); BF.add(bm_box(.335, .012, .172, .004), 'Trim', T(0, -3.022, .600)); BF.quad('Plate', [(-.1525, -3.0292, .524), (.1525, -3.0292, .524), (.1525, -3.0292, .676), (-.1525, -3.0292, .676)], False, True)
    for s in (1, -1): lamp(BF, (s * .58, -2.975, .612), (0, -1, 0), .026, .03); BF.hull('DarkMetal', [(s * x, y, z) for x in (.36, .40) for y, z in ((-2.98, .60), (-3.06, .60), (-3.06, .52), (-2.98, .52))], .006)
    B.add(frame_ring(cx.gr, lambda x, z: front(x, z), (0, -1, 0), [(.004, -.03), (.006, .010), (0, .022), (-.012, .026), (-.026, .018), (-.030, -.05)]), 'Chrome', None, False, 30); grille(B, 'Mesh', opoly(cx.gr, -.03), lambda x, z: front(x, z, .045), (0, -1, 0), .036, .0042, .012, (.6, -.6), .25)
    for z in (.815, .868, .952, 1.005): B.add(orient_out(bm_rings([[front(x, z + dz, dy) for dz, dy in ((.012, .04), (.010, .004), (-.010, .004), (-.012, .04))] for x in lin(-.50, .50, 9)])), 'Chrome', None, False, 30)
    badge(B, front(0, .91, -.004), (0, -1, .02), .050); B.add(orient_out(bm_rings([[front(x, .91 + dz, dy) for dz, dy in ((.026, .04), (.022, -.004), (-.022, -.004), (-.026, .04))] for x in lin(-.50, .50, 9)])), 'Trim', None, False, 30)
    for s in (1, -1):
        for x, m in ((.16, 'SirenRed'), (.36, 'SirenBlue')): p = front(s * x, .91, -.006); flasher(B, p, (0, -1, 0), .135, .050, m, 'Trim', .020)
    for lens, sg in zip(cx.hl, (1, -1)): B.add(pocket(decim(lens, .6), (-.4 * sg, .88, 0), .075, .93, 'Reflector'), None, None, False, 30); set_cn(lens, F); B.add(paint_all(lens, 'Lens'))
    for x, z, r in ((.655, .930, .078), (.805, .935, .070)):
        p = front(x, z, .040); lamp(B, p, (0, -1, 0), r, .06); lamp(B, (-p.x, p.y, p.z), (0, -1, 0), r, .06)
    for z in (.88, .93, .98): w = wrap_path(cx, z, plan.of(3.3), plan.of(3.9), 5, .020); B.add(orient_up(bm_sheet([[p + V((0, 0, dz)) for p, n in w] for dz in (-.018, 0, .018)]), (.8, -.6, 0)), 'Signal', None, True)
    p = [front(x, 1.045, .012) for x in lin(.60, .84, 6)]; B.add(bm_sweep(p, [(.006, 0), (0, .006), (-.006, 0), (0, -.006)], True, (0, 0, 1)), 'DRL', None, True); p = [front(x, .815, .012) for x in lin(.60, .84, 6)]; B.add(bm_sweep(p, [(.006, 0), (0, .006), (-.006, 0), (0, -.006)], True, (0, 0, 1)), 'DRL', None, True)
    ph, nh = F.ray((0, -2.52, 4), (0, 0, -1)); text(H, 'Paint2', 'AMBULANCE', .165, ph + nh * .001, nh, (0, 1, 0), .004, True)
    for s in (1, -1): ph, nh = F.ray((s * .30, -2.28, 4), (0, 0, -1)); star6(H, 'Paint2', ph + nh * .0008, nh, .075, .004) if s > 0 else None
    def ws(c, t, d): q = can.pt(c, abs(t)); q = V((math.copysign(q.x, t) if t else 0, q.y, q.z)); p = FC.bvh.find_nearest(q)[0]; n = FC(p); return p + n * d, n
    for t0, c0, t1, c1, piv in ((.78, -1.935, .02, -1.91, (.46, -2.035)), (.0, -1.935, -.80, -1.90, (-.22, -2.065))):
        a = [ws(lerp(c0, c1, s), lerp(t0, t1, s), .014) for s in lin(0, 1, 12)]; B.add(bm_sweep([p for p, n in a], [(.006, -.012), (.004, .007), (-.004, .007), (-.006, -.012)], True, (0, -.6, .7)), 'Rubber'); B.add(bm_sweep([p + n * .012 for p, n in a], [(.007, 0), (0, .006), (-.007, 0), (0, -.004)], True, (0, -.6, .7)), 'Trim'); m = a[6]; pv = top(piv[0], piv[1], -.012); B.tube('Trim', [pv, pv.lerp(m[0] + m[1] * .02, .5) + V((0, 0, .014)), m[0] + m[1] * .018], [.012, .010, .007], 8); B.cyl('Trim', pv - V((0, 0, .02)), pv + V((0, 0, .014)), .016, seg=12)
    B.box('DarkMetal', (.50, .40, .30), (0, -2.42, .86), .03); B.box('Trim', (.40, .34, .10), (0, -2.42, 1.04), .03)
    # side: arch lips, liners, steps, mirrors, handles, fender flashers
    X = lambda y, z: F.ray((3, y, z), (-1, 0, 0)); P = AM; liner(B, P['yf'], P['r'], P['ra'] - .002, .56, .96, .47)
    rows = []
    for an in lin(.14, PI - .14, 32):
        c, s = math.cos(an), math.sin(an); q = lambda r: (P['yf'] + r * c, P['r'] + r * s); yy, zz = q(P['ra'] + .03); h = X(yy, max(zz, .60)); xs = h[0].x if h[0] is not None else .985; rows.append([V((x, *q(r))) for x, r in ((xs - .07, P['ra'] - .008), (xs + .014, P['ra'] - .008), (xs + .020, P['ra']), (xs + .018, P['ra'] + .030), (xs + .006, P['ra'] + .042), (xs - .012, P['ra'] + .044))])
    bm = bm_rings(rows, False, False, None, False); bm.normal_update(); mid = min(bm.faces, key=lambda f: (f.calc_center_median() - V((1.02, P['yf'], P['r'] + P['ra'] + .02))).length); bmesh.ops.reverse_faces(bm, faces=bm.faces) if mid.normal.x < 0 else None; B.add(bm, 'Trim', None, True, 26)
    for s in (1, -1): tread_plate(B, (.15, .74, .030), (s * 1.055, -1.21, .430), (3, 12)); B.box('DarkMetal', (.25, .04, .03), (s * .95, -1.45, .410), 0); B.box('DarkMetal', (.25, .04, .03), (s * .95, -.97, .410), 0); p, n = F.ray((s * 3, -2.30, 1.02), (-s, 0, 0)); flasher(B, p, n, .115, .050, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .018)
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        K = Kit(); c = V((1.205, -1.80, 1.50)); rings = [[c + V((x, -t, z)) for x, z in rpoly([(-.10 * f, -.19 * f), (.10 * f, -.19 * f), (.105 * f, .17 * f), (-.09 * f, .185 * f)], .03 * f, 3)] for t, f in ((-.050, .82), (-.042, .96), (0, 1), (.045, .90), (.056, .62))]; K.add(bm_rings(rings[::-1]), 'Trim', None, False, 34)
        K.add(orient_up(poly_wall(rpoly([(-.084, -.03), (.086, -.03), (.089, .150), (-.076, .162)], .016, 3), lambda x, z: c + V((x, .0510, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector'); K.add(orient_up(poly_wall(rpoly([(-.084, -.172), (.084, -.172), (.086, -.05), (-.084, -.05)], .016, 3), lambda x, z: c + V((x, .0510, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector'); K.add(bm_box(.12, .010, .012, .003), 'Signal', T(c + V((.01, -.052, .10))))
        for z in (1.40, 1.62): K.tube('Trim', [(.935, -1.76, z - .03), (1.06, -1.80, z), (1.16, -1.80, z)], .013, 8)
        p, n = X(-1.02, 1.16); M = stick(p, n); K.add(bm_box(.20, .062, .006, .002), 'Trim', M); K.add(bm_box(.17, .026, .020, .006), 'Trim', M @ T(0, .008, .016)); star6(K, 'Paint2', X(-1.35, .80)[0] + V((.0006, 0, 0)), X(-1.35, .80)[1], .13, .004)
        seam(K, 'Trim', [(FC.bvh.find_nearest(can.pt(c_, 1.985))[0], V((1, 0, .2)).normalized()) for c_ in lin(-1.66, -.91, 10)], .014, .006); mirror_into(pt[nm], K, sg)
def am_box(cx):
    P, pt = AM, cx.parts; B, TK = pt['Body'], pt['Trunk']; W = 1.2; XN = lambda s: V((s, 0, 0)); side = lambda s, y, z, d=0.0: V((s * (W + d), y, z))
    for s in (1, -1):
        doors = [(-.46, 1.215, .54, 1.23, -1), (1.95, 1.175, 1.04, .50, 0), (2.95, 1.215, .72, 1.23, 1)] + ([(.36, 1.02, .90, .74, -1)] if s > 0 else [])
        for y, z, w, h, hg in doors: hinge_door(B, side(s, y, z), XN(s), w, h, handle=((.0 if w > .8 else s * -hg * (w / 2 - .10) * (1 if hg else 0)), 0 if h > .9 else -h * .20), hinges=3 if h > .9 else 2)
        liner(B, P['yr'], P['r'], .473, .712, 1.19, .50, 'Trim', 30, False) if s > 0 else None
        rows = []                                                                                   # bright arch trim
        for an in lin(.29, PI - .29, 34): c, q = math.cos(an), math.sin(an); pp = lambda r: (P['yr'] + r * c, P['r'] + r * q); rows.append([V((s * x, *pp(r))) for x, r in ((W - .05, .470), (W + .012, .470), (W + .016, .476), (W + .016, .515), (W + .004, .522), (W - .004, .522))])
        B.add(orient_up(bm_rings(rows, False, False, None, False), (s, 0, 0)), 'Metal', None, False, 26)
        for y0, y1 in ((-.78, 1.44), (2.46, 3.40)): B.box('Metal', (.026, y1 - y0, .060), side(s, (y0 + y1) / 2, .555, .010), .008); B.box('Metal', (.006, y1 - y0, .020), side(s, (y0 + y1) / 2, .605, .003), 0)
        B.box('Metal', (.005, .36, .30), side(s, -.58, .74, .002), .001) if False else None
        B.box('Trim', (.020, 4.14, .016), side(s, 1.31, 2.545, .006), .004); B.box('Metal', (.012, 4.0, .030), side(s, 1.31, 2.20, .004), .004)                                          # drip rail, mid extrusion
        text(B, 'Paint2', 'AMBULANCE', .300, side(s, 1.60, 2.372), XN(s)); star6(B, 'Paint2', side(s, -.42, 2.02, .0), XN(s), .150); star6(B, 'Paint2', side(s, 3.02, 2.372), XN(s), .115); star6(B, 'Paint2', side(s, -.02, 2.372), XN(s), .115)
        for y, m in ((-.63, 'SirenRed' if s > 0 else 'SirenBlue'), (3.25, 'SirenBlue' if s > 0 else 'SirenRed')): flasher(B, side(s, y, 2.455), XN(s), .22, .115, m, 'Chrome', .024)
        for y in (.46, 2.62): flasher(B, side(s, y, 2.14 if False else 2.265), XN(s), .20, .075, 'Reflector', 'Chrome', .016) if False else None
        flasher(B, side(s, 1.95, 1.56), XN(s), .13, .045, 'Signal', 'Trim', .012); flasher(B, side(s, 1.95, .905), XN(s), .13, .030, 'SirenRed' if s > 0 else 'SirenBlue', 'Trim', .012)
        for y, m in ((-.74, 'Signal'), (3.36, 'Taillight')): B.add(bm_box(.05, .022, .008, .003), m, stick(side(s, y, .68), XN(s)))
        # window panes
        w = dict(cx.bw)[s]; B.add(orient_up(poly_wall(opoly(w, .002), lambda y, z: V((s * (W - .012), y, z)), (s, 0, 0)), (s, 0, 0)), 'Glass'); B.add(frame_ring(w, lambda y, z: V((s * W, y, z)), (s, 0, 0), [(.018, -.002), (.018, .006), (.0, .008), (-.004, -.012)]), 'Trim', None, False, 30)
    # side entry door on the right: outline, frame, handle, rail, step
    s = -1; ol = dens(rpoly([(-.10, .62), (.74, .62), (.74, 2.26), (-.10, 2.26)], .04), .2); seam(B, 'Trim', [(side(s, y, z), XN(s)) for y, z in ol], .016, .0008, False, True); B.add(frame_ring(opoly(ol, .022), lambda y, z: side(s, y, z), (s, 0, 0), [(.008, -.001), (.008, .006), (-.008, .006), (-.008, -.001)]), 'Paint', None, False, 30)
    M = stick(side(s, .66, 1.14), XN(s)); B.add(bm_box(.12, .09, .008, .004), 'Chrome', M @ T(0, 0, .004)); B.add(bm_box(.08, .02, .022, .005), 'Chrome', M @ T(0, .01, .012)); [B.add(bm_cyl(.010, .010, .10, 8), 'Chrome', stick(side(s, -.112, z), XN(s)) @ T(0, -.05, .008) @ Rm(-PI / 2, 0, 0)) for z in (.85, 1.45, 2.05)]; rail(B, [side(s, .84, 1.00, .0), side(s, .84, 1.02, .06), side(s, .84, 1.62, .06), side(s, .84, 1.64, .0)], .014); tread_plate(B, (.16, .80, .03), (s * 1.16, .32, .46), (3, 12)); [B.box('DarkMetal', (.30, .04, .04), (s * 1.05, y, .48), 0) for y in (0, .64)]
    # front bulkhead over the cab
    f = lambda x, z, d=0.0: V((x, -.80 - d, z)); text(B, 'Paint2', 'AMBULANCE', .185, f(0, 2.235), (0, -1, 0)); [star6(B, 'Paint2', f(s * .86, 2.235), (0, -1, 0), .085) for s in (1, -1)]
    for i, m in enumerate(('SirenRed', 'SirenBlue', 'Reflector', 'SirenRed', 'SirenBlue')): flasher(B, f(-.80 + .40 * i, 2.455), (0, -1, 0), .31, .115, m, 'Chrome', .030)
    for s in (1, -1): B.box('Metal', (.16, .006, 1.46), (s * 1.10, -.802, 1.28), 0); flasher(B, f(s * 1.09, 2.14), (0, -1, 0), .085, .13, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .02)
    lightbar(B, (0, -.58, 2.617), 2.02, ('SirenRed', 'SirenRed', 'SirenBlue', 'Reflector', 'Reflector', 'SirenRed', 'SirenBlue', 'SirenBlue'), .080, .20); lightbar(B, (0, 3.26, 2.617), 2.02, ('SirenBlue', 'SirenBlue', 'SirenRed', 'Signal', 'Signal', 'SirenBlue', 'SirenRed', 'SirenRed'), .060, .16)
    # roof: vents, antennas, seams
    for x, y in ((.45, .60), (-.45, 1.80)): B.add(bm_cyl(.19, .17, .05, 20), 'Trim', T(x, y, 2.617)); B.add(bm_cyl(.13, .10, .03, 18), 'DarkMetal', T(x, y, 2.665))
    for x, y in ((.0, 2.6), (-.7, .3)): B.cyl('Trim', (x, y, 2.615), (x, y, 2.64), .025, seg=10); B.tube('Trim', [(x, y, 2.64), (x, y + .02, 2.95)], [.005, .0025], 5)
    for y in (.6, 2.0): B.box('Trim', (2.3, .012, .003), (0, y, 2.621), 0)
    # rear wall: lamps, flashers, rails, lettering; doors
    r = lambda x, z, d=0.0: V((x, 3.42 + d, z)); text(B, 'Paint2', 'AMBULANCE', .170, r(0, 2.435), (0, 1, 0))
    for s in (1, -1):
        for z, h, m in ((1.02, .11, 'Taillight'), (.88, .11, 'Taillight'), (.75, .09, 'Signal'), (.645, .07, 'Reflector')): flasher(B, r(s * .985, z), (0, 1, 0), .20, h, m, 'Chrome', .018)
        for z, m in ((2.455, 'SirenRed' if s > 0 else 'SirenBlue'), (1.24, 'SirenBlue' if s > 0 else 'SirenRed')): flasher(B, r(s * .99, z), (0, 1, 0), .24, .115, m, 'Chrome', .026)
        flasher(B, r(s * .99, 1.62), (0, 1, 0), .20, .16, 'Reflector', 'Chrome', .018); rail(B, [r(s * .815, 1.02), r(s * .815, 1.04, .065), r(s * .815, 1.98, .065), r(s * .815, 2.0)], .016); star6(TK, 'Paint2', r(s * .365, 1.135), (0, 1, 0), .118)
        TK.box('Metal', (.62, .004, .24), r(s * .37, 1.01 - .0, .0025) if False else (s * .37, 3.4225, 1.02 - .0), 0) if False else None
        M = stick(r(s * .075, 1.33), (0, 1, 0)); TK.add(bm_box(.075, .13, .008, .004), 'Chrome', M @ T(0, 0, .004)); TK.add(bm_box(.022, .09, .022, .005), 'Chrome', M @ T(0, 0, .014)); [TK.add(bm_cyl(.012, .012, .10, 8), 'Chrome', T(s * .742, 3.428, z)) for z in (1.10, 1.60, 2.10)]
        w = cx.rw[0] if s > 0 else cx.rw[1]; pt['Glass_Rear'].add(orient_up(poly_wall(opoly(w, .002), lambda x, z: V((x, 3.408, z)), (0, 1, 0)), (0, 1, 0)), 'Glass'); TK.add(frame_ring(w, lambda x, z: V((x, 3.42, z)), (0, 1, 0), [(.018, -.002), (.018, .006), (0, .008), (-.004, -.012)]), 'Trim', None, False, 30); pt['Glass_Rear'].add(frame_ring(opoly(w, -.004), lambda x, z: V((x, 3.4095, z)), (0, 1, 0), [(0, 0), (0, .0006), (-.024, .0006), (-.024, 0)]), 'Trim')
        for zz in (.70, .78): pass
    TK.box('Trim', (.020, .006, 1.385), (0, 3.4225, 1.6025), .002); TK.box('Chrome', (.012, .010, 1.36), (0, 3.425, 1.6025), .003); TK.box('Metal', (1.40, .004, .085), (0, 3.4222, .965), 0)
    rail(TK, [r(-.30, 2.20), r(-.30, 2.20, .05), r(.30, 2.20, .05), r(.30, 2.20)], .010) if False else None
    BR = pt['Bumper_R']; tread_plate(BR, (1.50, .30, .055), (0, 3.575, .545), (16, 4)); tread_plate(BR, (.42, .22, .050), (.96, 3.53, .545), (5, 3)); tread_plate(BR, (.42, .22, .050), (-.96, 3.53, .545), (5, 3)); BR.box('DarkMetal', (2.2, .10, .10), (0, 3.44, .50), .01); [BR.box('Rubber', (.10, .05, .14), (s * .70, 3.735, .53), .012) for s in (1, -1)]
    BR.box('Metal', (1.46, .012, .075), (0, 3.724, .545), .003); BR.add(bm_box(.335, .010, .172, .003), 'Trim', T(0, 3.60, .42)); BR.quad('Plate', [(.1525, 3.6062, .344), (-.1525, 3.6062, .344), (-.1525, 3.6062, .496), (.1525, 3.6062, .496)], False, True); BR.box('DarkMetal', (.04, .10, .10), (.1, 3.55, .48), 0); BR.box('DarkMetal', (.04, .10, .10), (-.1, 3.55, .48), 0)
    zband(B.bm, 1.295, 1.445, lambda c, n: abs(n.x) > .9 and abs(c.x) > 1.19 and c.y > -.79, 'Paint2'); zband(B.bm, 1.485, 1.513, lambda c, n: abs(n.x) > .9 and abs(c.x) > 1.19 and c.y > -.79, 'Paint2'); zband(B.bm, 1.295, 1.445, lambda c, n: n.y > .9 and c.y > 3.41, 'Paint2'); zband(TK.bm, 1.295, 1.445, lambda c, n: n.y > .9 and c.y > 3.41, 'Paint2')
    # chassis
    for s in (1, -1): B.box('DarkMetal', (.08, 5.8, .16), (s * .44, .20, .46), .01)
    for y in (-1.4, -.2, .9, 2.9): B.box('DarkMetal', (.88, .08, .10), (0, y, .46), 0)
    B.cyl('DarkMetal', (-.66, P['yr'], P['r']), (.66, P['yr'], P['r']), .06, seg=12); B.sphere('DarkMetal', .16, (0, P['yr'], P['r']), (1, .9, 1), 12, 8); B.cyl('Metal', (0, -1.2, .46), (0, 1.8, .42), .04, seg=10); B.box('Trim', (.40, 1.0, .22), (.72, .45, .46), .03); B.cyl('Metal', (-.60, .2, .42), (-.60, 1.0, .42), .09, seg=14); B.tube('Metal', [(-.60, 1.0, .42), (-.66, 1.25, .40), (-1.08, 1.40, .40)], .035, 8)
    for s in (1, -1): B.cyl('DarkMetal', (s * .52, P['yf'], P['r']), (s * .78, P['yf'], P['r']), .07, seg=12); B.tube('DarkMetal', [(s * .44, 1.2, .48), (s * .46, 1.95, .34), (s * .44, 2.7, .50)], .03, 6); B.box('Rubber', (.50, .012, .30), (s * .84, 2.46, .34), 0)
    B.box('DarkMetal', (.50, .6, .20), (0, -2.0, .44), .03)
def am_inside(cx):
    B = cx.parts['Body']; hip = cx.hip = V((.46, -1.28, 1.02)); fl = .622; hx = hip.x
    B.quad('Fabric', [(-.90, -1.9, fl), (.90, -1.9, fl), (.90, -.77, fl), (-.90, -.77, fl)]); B.quad('Interior', [(.94, -.80, fl), (-.94, -.80, fl), (-.94, -.80, 2.04), (.94, -.80, 2.04)][::-1] if False else [(-.94, -.805, fl), (-.94, -.805, 2.02), (.94, -.805, 2.02), (.94, -.805, fl)])
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.88, -1.97, 1.10), (.88, -1.95, 1.33), (.87, -1.74, 1.345), (.87, -1.68, 1.30), (.87, -1.67, 1.18), (.85, -1.75, 1.02), (.85, -1.92, .98))], .028, False, 2); B.add(orient_up(bm_sheet([[V((x, lerp(-1.99 + .14 * (x / .72)**2, -1.72, t), 1.352)) for x in lin(-.84, .84, 9)] for t in (0, .5, 1)])), 'Interior')
    B.hull('Interior', [(hx + dx, y, z) for dx, y, z in ((-.21, -1.85, 1.33), (.21, -1.85, 1.33), (-.19, -1.63, 1.35), (.19, -1.63, 1.35), (-.21, -1.68, 1.22), (.21, -1.68, 1.22), (-.16, -1.65, 1.405), (.16, -1.65, 1.405), (-.16, -1.85, 1.40), (.16, -1.85, 1.40))], .014, False, 2); B.add(bm_box(.32, .012, .115, .004), 'Trim', T(hx, -1.630, 1.312) @ Rm(-.14, 0, 0)); B.add(bm_quad([(.15, .0068, -.050), (-.15, .0068, -.050), (-.15, .0068, .050), (.15, .0068, .050)], True), 'Screen', T(hx, -1.630, 1.312) @ Rm(-.14, 0, 0))
    M = T(0, -1.655, 1.270) @ Rm(-.16, 0, 0); B.add(bm_box(.28, .018, .18, .008), 'Trim', M); B.add(bm_quad([(.13, .0098, -.080), (-.13, .0098, -.080), (-.13, .0098, .080), (.13, .0098, .080)], True), 'Screen', M)
    for x in (.215, -.215, .80, -.80): B.add(bm_box(.085, .016, .10, .006), 'Trim', T(x, -1.664, 1.245)); [B.add(bm_box(.074, .008, .010), 'DarkMetal', T(x, -1.655, 1.245 + q)) for q in (-.03, -.01, .01, .03)]
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.17, -1.80, 1.02), (.17, -1.66, 1.02), (.17, -1.60, .92), (.17, -.95, .92), (.18, -1.80, fl), (.18, -.90, fl))], .02, False, 2); B.box('Trim', (.30, .30, .14), (0, -1.25, .99), .012); [B.box('SirenRed' if False else 'Trim', (.05, .03, .012), (-.09 + .06 * i, -1.33, 1.064), .003) for i in range(4)]
    steering_wheel(B, (hx, -1.575, 1.235), .36, .195, 'Leather', 'Interior', False)
    for dx, w in ((-.10, .07), (.07, .06)): B.add(bm_box(w, .012, .10, .004), 'Metal', T(hx + dx, -1.80, .76) @ Rm(.45, 0, 0))
    path = [(-.38, .010, .225, .006), (-.365, .055, .25, .014), (-.30, .070, .255, .026), (-.16, .050, .255, .038), (-.04, .015, .248, .046), (.05, .005, .245, .048), (.12, .035, .245, .055), (.155, .12, .245, .066), (.18, .25, .25, .066), (.205, .38, .255, .055), (.225, .49, .248, .038), (.238, .555, .215, .020)]
    for s in (1, -1):
        M = T(s * hip.x, hip.y, hip.z - .02); seat_loft(B, M, path, 9, .080, ('Leather', 'Fabric', 'Interior'), .50, (2, 9)); B.add(bm_box(.44, .44, .24, .02), 'Interior', M @ T(0, -.10, -.22)); B.hull('Leather', [M @ V(p) for p in [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.13, .22, .60), (.14, .30, .60), (.12, .225, .77), (.12, .30, .77), (.14, .205, .68))]], .02, False, 2); belt(B, [((s * .84, hip.y + .24, 1.52), (-s, -.3, 0)), ((s * .64, hip.y + .18, 1.44), (-s * .3, -1, .2)), ((s * .45, hip.y + .08, 1.24), (0, -1, .2)), ((s * .30, hip.y + .02, 1.06), (0, -1, .4))], .046, 'Fabric', .030)
    p = cx.can.pt(-1.36, 0); B.hull('Trim', [(sx * x, p.y + yy, p.z + z) for sx in (1, -1) for x, yy, z in ((.12, .08, -.06), (.12, .105, -.06), (.11, .08, -.12), (.11, .105, -.12))], .008); X = lambda y, z: (cx.F.ray((3, y, z), (-1, 0, 0))[0] or V((.97, 0, 0))).x - .100
    for nm, sg in (('Door_FL', 1), ('Door_FR', -1)):
        K = Kit(); K.hull('Interior', [(X(-1.2, 1.0) + dx, y, z) for y in (-1.48, -.95) for dx, z in ((.01, .94), (.01, 1.06), (-.065, .99), (-.065, 1.05))], .016, False, 2); K.box('Chrome', (.014, .11, .020), (X(-1.2, 1.10) - .008, -1.42, 1.12), .004); K.add(bm_cyl(.08, .075, .012, 20), 'Trim', T(X(-1.4, .8) + .004, -1.40, .78) @ align((-1, 0, 0))); mirror_into(cx.parts[nm], K, sg)
    # patient compartment: cabinets, bench, stretcher, ceiling lights
    z0 = .882; B.quad('Fabric', [(-1.15, -.74, z0), (1.15, -.74, z0), (1.15, 3.365, z0), (-1.15, 3.365, z0)]); B.hull('Interior', [(x, y, z) for x in (.80, 1.15) for y in (-.60, 2.4) for z in (z0, 1.22)], .02); B.hull('Leather', [(x, y, z) for x in (.66, 1.15) for y in (.9, 2.5) for z in (1.22, 1.32)], .03); B.hull('Interior', [(x, y, z) for x in (.86, 1.15) for y in (-.6, 2.6) for z in (2.16, 2.53)], .02); B.hull('Interior', [(x, y, z) for x in (-1.15, -.78) for y in (.85, 2.7) for z in (z0, 1.45)], .02); B.hull('Interior', [(x, y, z) for x in (-1.15, -.86) for y in (.85, 2.7) for z in (2.16, 2.53)], .02)
    for y in (1.15, 1.75, 2.35): B.box('Glass', (.006, .50, .26), (-.855, y, 2.34), 0); B.box('Metal', (.012, .10, .014), (-.775, y, 1.30), .003)
    B.hull('Leather', [(x, y, z) for x in (-.30, .30) for y, z in ((.40, 1.38), (2.30, 1.38), (.40, 1.45), (2.30, 1.45))], .03, False, 2); B.hull('Leather', [(x, y, z) for x in (-.28, .28) for y, z in ((.40, 1.44), (.95, 1.44), (.42, 1.72), (.47, 1.74))], .02); B.box('Fabric', (.56, .9, .03), (0, 1.75, 1.46), .012)
    for s in (1, -1): B.tube('Metal', [(s * .31, .35, 1.34), (s * .31, 2.35, 1.34)], .018, 8); B.tube('Metal', [(s * .29, .6, 1.34), (s * .26, 1.9, .98)], .014, 6); B.tube('Metal', [(s * .29, 2.1, 1.34), (s * .26, .8, .98)], .014, 6); [B.cyl('Rubber', (s * .24, y, .95), (s * .28, y, .95), .065, seg=14) for y in (.75, 1.95)]; B.box('DRL', (.10, 2.6, .012), (s * .42, 1.3, 2.536), 0)
def am_lod(cx):
    P, F, FC, plan, can = AM, cx.F, cx.FC, cx.plan, cx.can; K = Kit(); S = Skin(cx.wrap.solid(np.linspace(0, plan.L, 44), .4), F); C = Skin(can.solid(np.array([-2.14, -2.0, -1.8, -1.6, -1.44, -1.34, -1.2, -1.0, -.8]), .6), FC); mir = cx.mir
    for sg in (1, -1): S.sub(cutter([(P['yf'] + P['ra'] * math.cos(a), P['r'] + P['ra'] * math.sin(a)) for a in lin(0, 2 * PI, 23)[:-1]], *((.55, 1.4) if sg > 0 else (-1.4, -.55)), 'X'))
    S.sub(cutter([(-3.4, -1), (-2.545, -1), (-2.545, .60), (-2.66, .700), (-3.4, .700)], -1.4, 1.4, 'X'))
    for q in (simp(cx.hlp), mir(simp(cx.hlp))): zone(S, cutter(q, -3.4, -2.60, 'Y'), 'Headlight', K, F)
    zone(S, cutter(simp(cx.gr), -3.4, -2.7, 'Y'), 'Mesh', K, F); zone(S, cutter(simp(cx.cowl_p), .9, 1.8, 'Z'), 'Trim', K, F); sk = S.skin(('Paint', 'Trim')); set_cn(sk, F, ('Paint',)); K.add(sk); zone(C, cutter(simp(cx.ws), 1.0, 2.4, 'Z'), 'Glass', K, FC)
    for sg in (1, -1): zone(C, cutter(simp(cx.wF), *((.45, 1.4) if sg > 0 else (-1.4, -.45)), 'X'), 'Glass', K, FC)
    K.add(C.skin(), None, nf=FC); G = can.solid(np.array([-2.0, -1.5, -1.3, -.8]), .4); drop(G, (CUT,)); K.add(offset_skin(G, FC, -.04), 'Interior'); G.free(); X = Skin(paint_all(rbox(-1.2, 1.2, -.80, 3.42, .52, 2.62, .045, 2), 'Paint'), None)
    for sg in (1, -1): X.sub(paint_all(cutter([(P['yr'] + .475 * math.cos(a), P['r'] + .475 * math.sin(a)) for a in lin(0, 2 * PI, 21)[:-1]], *((.70, 1.4) if sg > 0 else (-1.4, -.70)), 'X'), 'Trim'))
    for sg, w in cx.bw: zone(X, cutter(simp(w), *((1.1, 1.4) if sg > 0 else (-1.4, -1.1)), 'X'), 'Glass', K, None)
    for w in cx.rw: zone(X, cutter(simp(w), 3.3, 3.6, 'Y'), 'Glass', K, None)
    xb = X.skin(('Paint', 'Trim', 'Glass')); zband(xb, 1.295, 1.445, lambda c, n: abs(n.x) > .9 and abs(c.x) > 1.19, 'Paint2'); K.add(xb)
    for s in (1, -1):
        liner(K, P['yf'], P['r'], P['ra'] - .002, .56, .96, .47, 'Trim', 10, False) if s > 0 else None; bm = text_bm('AMBULANCE', .30, .004); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < .9], context='FACES'); bmesh.ops.dissolve_limit(bm, angle_limit=.35, verts=bm.verts, edges=bm.edges); K.add(bm, 'Paint2', stick((s * 1.2005, 1.60, 2.372), (s, 0, 0)))
        for y, m in ((-.63, 'SirenRed'), (3.25, 'SirenBlue')): K.box(m, (.03, .22, .115), (s * 1.21, y, 2.455), 0)
        K.box('Taillight', (.20, .02, .26), (s * .985, 3.425, .95), 0); K.hull('Trim', [(s * x, y, z) for x in (1.11, 1.30) for y in (-1.85, -1.75) for z in (1.32, 1.68)]); K.hull('DarkMetal', [(s * x, y, z) for x in (.40, .48) for y in (-2.5, 3.3) for z in (.40, .52)])
    bm = text_bm('AMBULANCE', .17, .004); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < .9], context='FACES'); bmesh.ops.dissolve_limit(bm, angle_limit=.35, verts=bm.verts, edges=bm.edges); K.add(bm, 'Paint2', stick((0, 3.4205, 2.435), (0, 1, 0)))
    for y in (-.58, 3.26): [K.box(m, (1.0, .18, .08), (s * .51, y, 2.68), 0) for s, m in ((1, 'SirenRed'), (-1, 'SirenBlue'))]
    for i, m in enumerate(('SirenRed', 'SirenBlue', 'Reflector', 'SirenRed', 'SirenBlue')): K.box(m, (.31, .03, .115), (-.80 + .40 * i, -.81, 2.455), 0)
    b = band_solid(plan, [(-.07, .695), (.052, .684), (.062, .60), (.03, .52), (.015, .43), (-.07, .43)], 0, plan.u_at_y(-2.585), 10, 'Chrome'); K.add(b); K.box('Metal', (2.3, .28, .06), (0, 3.56, .545), 0); K.quad('Plate', [(-.1525, -3.03, .524), (.1525, -3.03, .524), (.1525, -3.03, .676), (-.1525, -3.03, .676)], False, True); K.quad('Plate', [(.1525, 3.61, .344), (-.1525, 3.61, .344), (-.1525, 3.61, .496), (.1525, 3.61, .496)], False, True); log('LOD tris', K.tris); return K
def build_ambulance():
    reset({'Paint': ((.80, .81, .82), .05, .28, 0, 'coat'), 'Paint2': ((.012, .06, .36), .1, .3, 0, 'coat'), 'Leather': ((.10, .10, .11), 0, .5, 0, ''), **SIREN}); cx = Cx(); cx.plan, cx.wrap, cx.can = am_shape(); cx.F, cx.FC = cx.wrap.field(), cx.can.field(700); P = AM
    cx.parts = {n: Kit() for n in ('Body', 'Hood', 'Trunk', 'Door_FL', 'Door_FR', 'Bumper_F', 'Bumper_R', 'Glass_Windshield', 'Glass_Rear', 'Glass_FL', 'Glass_FR')}
    for fn in (am_cut, am_skins, am_front, am_box, am_inside): fn(cx); log(fn.__name__, cx.parts['Body'].tris)
    top = lambda x, y: cx.F.ray((x, y, 4), (0, 0, -1))[0]; piv = {'Body': (0, 0, 0), 'Hood': tuple(top(0, -2.085)), 'Trunk': (0, 3.42, .905), 'Door_FL': (.975, -1.86, 1.15), 'Door_FR': (-.975, -1.86, 1.15), 'Bumper_F': (0, -2.95, .57), 'Bumper_R': (0, 3.55, .54)}
    wf = lambda: wheel_service(P['r'], P['w'], P['kr'], 0, 8, 8); wr = lambda: wheel_service(P['r'], P['w'], P['kr'], P['off'], 8, 8); lf = lambda: wheel_service_lod(P['r'], P['w'], P['kr']); lr = lambda: wheel_service_lod(P['r'], P['w'], P['kr'], P['off'])
    ol = finish_vehicle(cx, 'ambulance', piv, [('FL', 1, P['yf'], P['xf'], P['r'], wf, lf), ('FR', -1, P['yf'], P['xf'], P['r'], wf, lf), ('RL', 1, P['yr'], P['xr'], P['r'], wr, lr), ('RR', -1, P['yr'], P['xr'], P['r'], wr, lr)], am_lod(cx))
    if os.environ.get('CHECK'): check_sheet('car_ambulance', ol, os.environ['CHECK'], scale=8.2)
    elif not os.environ.get('NOREND'): preview_service(cx, 'ambulance', [('front', dict(azim=-.75, elev=.14)), ('rear', dict(azim=-2.45, elev=.18)), ('side', dict(azim=PI / 2, elev=.03)), ('cab', dict(azim=-.95, elev=.12, target=(-.5, -2.0, 1.2), dist=4.2)), ('back', dict(azim=PI - .15, elev=.08, target=(0, 3.4, 1.5), dist=4.6)), ('open', dict(azim=-2.6, elev=.2))])
BUILD['ambulance'] = build_ambulance

# ================================================================== pumper fire engine
FT = dict(yf=-2.50, yr=2.50, r=.535, w=.300, xf=1.065, xr=.915, off=.163, kr=.292, ra=.632)
def ft_shape():
    plan = Plan([(0, -4.120), (.55, -4.112), (.95, -4.078), (1.125, -4.020), (1.212, -3.920), (1.245, -3.74), (1.25, -3.40), (1.25, -2.50), (1.25, -1.70), (1.25, -1.32), (1.238, -1.215), (1.19, -1.165), (.95, -1.152), (.5, -1.15), (0, -1.15)])
    rows = [
        dict(d=-.06, z=.57),
        dict(d=-.014, z=.55, h=.010),
        dict(d=0, z=.66, h=.012),
        dict(d=0, z={0: 1.0, 14: 1.0}),
        dict(d=.004, z={0: 1.345, 14: 1.345}, h=.010),
        dict(d=-.006, z={0: 1.405, 14: 1.405}, h=.010),
        dict(d={0: -.055, 3: -.055, 5: -.016, 7: -.012, 14: -.012}, z={0: 1.90, 14: 1.90}),
        dict(d={0: -.135, 3: -.130, 5: -.040, 7: -.032, 14: -.03}, z={0: 2.42, 14: 2.46}),
        dict(d={0: -.195, 3: -.180, 5: -.075, 7: -.055, 14: -.05}, z={0: 2.62, 4: 2.62, 6: 2.645, 7: 2.72, 8: 2.80, 14: 2.80}, h=.045),
        dict(d={0: -.42, 3: -.36, 5: -.24, 7: -.20, 9: -.15, 10: -.11, 14: -.10}, z={0: 2.715, 4: 2.712, 6: 2.735, 7: 2.80, 8: 2.875, 14: 2.875}, h=.08)]
    zc = Cv([(-3.72, 2.735), (-3.4, 2.765), (-2.9, 2.80), (-2.4, 2.865), (-1.9, 2.915), (-1.2, 2.915)], .10)
    wrap = Wrap(plan, rows, zc, lambda t, y: t**2.4, tops=(.85, .62, .30, 0), fan=Cv([(plan.of(i), q) for i, q in {0: 0, 1: .14, 2: .26, 3: .34, 4: .36, 5: .28, 6: .14, 7: 0, 14: 0}.items()], .05)); return plan, wrap
def ft_cut(cx):
    plan, wrap, F, P = cx.plan, cx.wrap, cx.F, FT; u = [0.0]
    while u[-1] < plan.L: x, y, nx, ny = plan.at(u[-1]); u.append(u[-1] + (.055 if y < -3.6 and x > .85 else .17))
    u = np.array(u) * plan.L / u[-1]; S = cx.S = Skin(wrap.solid(u, .55), F); mir = cx.mir = lambda q: [(-x, z) for x, z in q][::-1]; ra = P['ra']; TRIM = lambda c: paint_all(c, 'Trim')
    for sg in (1, -1): S.sub(cutter([(P['yf'] + ra * math.cos(a), P['r'] + ra * math.sin(a)) for a in lin(0, 2 * PI, 61)[:-1]], *((.72, 1.5) if sg > 0 else (-1.5, -.72)), 'X'))
    tub = prism_bm([(-1.00, -3.895), (1.00, -3.895), (1.12, -3.76), (1.165, -3.60), (1.17, -3.16), (-1.17, -3.16), (-1.165, -3.60), (-1.12, -3.76)], .99, 2.53, 'Z')
    for q in (rbox(-1.17, 1.17, -3.20, -1.24, 1.19, 2.57, 0), rbox(-1.17, 1.17, -1.86, -1.24, .80, 2.2, 0), rbox(-1.02, 1.02, -2.2, -1.24, 2.4, 2.73, 0)): n = bool_bm(tub, q, 'UNION', keep=False); tub.free(); tub = n
    S.sub(paint_all(tub, 'Interior')); cx.rw = rpoly([(-.55, 2.44), (.55, 2.44), (.55, 2.66), (-.55, 2.66)], .04); S.sub(TRIM(cutter(cx.rw, -1.4, -1.0, 'Y')))
    cx.ws = dens(rpoly([(-1.135, 1.475), (1.135, 1.475), (1.150, 1.90), (1.075, 2.405), (-1.075, 2.405), (-1.150, 1.90)], [.06, .06, 0, .08, .08, 0]), .08); cx.gr = dens(rpoly([(-.60, .72), (.60, .72), (.60, 1.265), (-.60, 1.265)], .04), .1)
    cx.wind = []
    for q in (cx.ws,):
        sl = bool_bm(S.bm, cutter(opoly(q, -.002), -5, -3.70, 'Y'), 'INTERSECT', keep=False); w = keep_only(sl.copy(), ('Paint',)); fr = bool_bm(sl, cutter(opoly(q, -.045), -5, -3.70, 'Y'), 'DIFFERENCE', keep=False); cx.frit_w = keep_only(fr, ('Paint',)); cx.wind = w; sl.free(); S.sub(TRIM(cutter(opoly(q, .002), -5, -3.70, 'Y')))
    S.sub(TRIM(cutter(cx.gr, -5, -3.98, 'Y')))
    # upper front flap: the panel between windscreen and grille, hinged along its top edge
    cx.flap = dens(rpoly([(-.56, 1.300), (.56, 1.300), (.56, 1.425), (-.56, 1.425)], .015), .1); cx.hood = keep_only(bool_bm(S.bm, cutter(opoly(cx.flap, -GAP), -5, -4.0, 'Y'), 'INTERSECT', keep=False), ('Paint',)); S.sub(TRIM(cutter(opoly(cx.flap, GAP), -5, -4.02, 'Y')))
    cx.dF = dens(rpoly([(-3.905, .615), (-3.185, .615), (-3.165, .80), (-3.105, .98), (-3.065, 1.16), (-3.065, 2.50), (-3.80, 2.50), (-3.875, 2.30), (-3.915, 1.60)], [.03, .03, .05, .05, .05, .05, .08, .1, 0]), .1); cx.dR = dens(rpoly([(-1.795, .615), (-1.295, .615), (-1.295, 2.60), (-1.965, 2.60), (-1.965, 1.16), (-1.925, 1.0), (-1.825, .82)], [.03, .03, .05, .05, .05, .05, .05]), .1)
    cx.wF = dens(rpoly([(-3.835, 1.500), (-3.135, 1.470), (-3.135, 2.400), (-3.745, 2.400), (-3.815, 2.20)], [.07, .05, .06, .08, .1]), .1); cx.wR = dens(rpoly([(-1.900, 1.470), (-1.365, 1.470), (-1.365, 2.470), (-1.900, 2.470)], .06), .1); cx.wM = dens(rpoly([(-2.960, 1.500), (-2.070, 1.500), (-2.070, 2.430), (-2.960, 2.370)], .07), .1)
    cx.doors, cx.side, cx.door_in, cx.frit = {}, {}, {}, {}
    for nm, sg, dp, wp in (('FL', 1, cx.dF, cx.wF), ('FR', -1, cx.dF, cx.wF), ('RL', 1, cx.dR, cx.wR), ('RR', -1, cx.dR, cx.wR)):
        X0, X1 = (.9, 1.5) if sg > 0 else (-1.5, -.9); d = bool_bm(S.bm, cutter(opoly(dp, -GAP), X0, X1, 'X'), 'INTERSECT', keep=False); wc = lambda g: cutter(opoly(wp, g), X0, X1, 'X'); g_ = bool_bm(d, wc(-.002), 'INTERSECT', keep=False); cx.frit[nm] = keep_only(bool_bm(g_, wc(-.030), 'DIFFERENCE', keep=False), ('Paint',)); cx.side[nm] = keep_only(g_, ('Paint',)); d2 = bool_bm(d, wc(.002), 'DIFFERENCE', keep=False); d.free(); cx.doors[nm] = keep_only(d2, ('Paint',))
        i_ = bool_bm(S.bm, cutter(opoly(dp, -.034), X0, X1, 'X'), 'INTERSECT', keep=False); i2 = bool_bm(i_, wc(-.004), 'DIFFERENCE', keep=False); i_.free(); cx.door_in[nm] = keep_only(i2, ('Paint',)); S.sub(cutter(opoly(dp, GAP), X0, X1, 'X'))
    cx.mid = []
    for sg in (1, -1):
        X0, X1 = (.9, 1.5) if sg > 0 else (-1.5, -.9); g_ = bool_bm(S.bm, cutter(opoly(cx.wM, -.002), X0, X1, 'X'), 'INTERSECT', keep=False); fr = keep_only(bool_bm(g_, cutter(opoly(cx.wM, -.030), X0, X1, 'X'), 'DIFFERENCE', keep=False), ('Paint',)); cx.mid.append((keep_only(g_, ('Paint',)), fr)); S.sub(TRIM(cutter(opoly(cx.wM, .002), X0, X1, 'X')))
    log('fire engine cuts done')
def ft_white(bm, z=1.43, mat='Paint2'):
    """White cab top: clean cut on every painted face above z."""
    pi = MI('Paint'); fs = [f for f in bm.faces if f.material_index == pi and min(v.co.z for v in f.verts) < z - 1e-5 and max(v.co.z for v in f.verts) > z + 1e-5]
    if fs: bmesh.ops.bisect_plane(bm, geom=fs + list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}), plane_co=(0, 0, z), plane_no=(0, 0, 1), dist=1e-5)
    for f in bm.faces:
        if f.material_index == pi and f.calc_center_median().z > z: f.material_index = MI(mat)
def ft_skins(cx):
    F, P, pt = cx.F, FT, cx.parts; B = pt['Body']; ra = P['ra']; is_arch = lambda p: abs(p.x) > .7 and p.z > .5 and abs(math.hypot(p.y - P['yf'], p.z - P['r']) - ra) < .008
    for nm, m in (('r', 'Paint'), ('w', 'Paint2')):
        RIM['g' + nm] = [(.0014, .003, m, True), (.0018, .026, 'Trim', True)]; RIM['d' + nm] = [(.0014, .003, m, True), (.0018, .045, 'Trim', True), (.030, .045, 'Trim', False), (.030, .11, m, False)]; RIM['p' + nm] = [(.0014, .0030, m, True), (.0018, .030, 'Trim', True), (-.030, .034, m, False), (-.030, .100, m, False)]
    RIM['fa'] = [(0, .004, 'Paint', True), (-.004, .06, 'Trim', True)]; c = lambda p: 'w' if p.z > 1.43 else 'r'; nd = lambda p: abs(p.x) > 1.0 and any(near_poly(q, (p.y, p.z), .012) for q in (cx.dF, cx.dR))
    sk = keep_only(cx.S.bm.copy(), ('Paint', 'Trim', 'Interior')); walls = keep_only(sk.copy(), ('Trim', 'Interior')); keep_only(sk, ('Paint',)); ft_white(sk); set_cn(sk, F); rim(sk, F, lambda p, n, o: 'fa' if is_arch(p) else (None if p.z < .60 else ('d' if nd(p) else 'g') + c(p)), RIM); bmesh.ops.triangulate(sk, faces=[f for f in sk.faces if len(f.verts) > 4], ngon_method='EAR_CLIP'); set_cn(sk, F, ('Paint', 'Paint2')) if False else None; B.add(sk); B.add(walls)
    for nm in cx.doors:
        K = pt['Door_' + nm]; bm = cx.doors[nm]; ft_white(bm); set_cn(bm, F); w = cx.wF if nm[0] == 'F' else cx.wR; rim(bm, F, lambda p, n, o: ('g' if near_poly(w, (p.y, p.z), .01) else 'p') + c(p), RIM); K.add(bm); K.add(offset_skin(cx.door_in[nm], F, -.100, True), 'Interior')
        G = pt['Glass_' + nm]; G.add(paint_all(cx.side[nm], 'Glass'), None, nf=F); fq = cx.frit[nm]; G.add(paint_all(offset_skin(fq, F, .0011), 'Trim'), None, nf=F); G.add(paint_all(offset_skin(fq, F, -.004, True), 'Trim')); fq.free()
        sg = 1 if nm[1] == 'L' else -1; K.add(frame_ring(w, lambda y, z: F.ray((sg * 3, y, z), (-sg, 0, 0))[0], (sg, 0, 0), [(.012, -.002), (.012, .004), (0, .005), (-.002, -.10)]), 'Trim', None, False, 30)
    for (g, fr), sg in zip(cx.mid, (1, -1)): B.add(paint_all(g, 'Glass'), None, nf=F); B.add(paint_all(offset_skin(fr, F, .0011), 'Trim'), None, nf=F)
    k = pt['Glass_Windshield']; k.add(paint_all(cx.wind, 'Glass'), None, nf=F); k.add(paint_all(offset_skin(cx.frit_w, F, .0011), 'Trim'), None, nf=F); k.add(paint_all(offset_skin(cx.frit_w, F, -.004, True), 'Trim'))
    h = cx.hood; hi = h.copy(); set_cn(h, F); rim(h, F, lambda p, n, o: 'gr', RIM); pt['Hood'].add(h); pt['Hood'].add(offset_skin(hi, F, -.022, True), 'Trim'); hi.free(); log('fire engine skins', B.tris)
def ft_cab(cx):
    F, plan, pt, P = cx.F, cx.plan, cx.parts, FT; B, BF, H = pt['Body'], pt['Bumper_F'], pt['Hood']; front = lambda x, z, d=0.0: (lambda h: None if h[0] is None else h[0] + V((0, d, 0)))(F.ray((x, -7, z), (0, 1, 0))); X = lambda y, z: F.ray((3, y, z), (-1, 0, 0))
    # ---- chrome grille, light clusters, nameplate flap
    B.add(frame_ring(cx.gr, lambda x, z: front(x, z), (0, -1, 0), [(.030, -.004), (.032, .012), (.018, .034), (-.014, .038), (-.030, .026), (-.034, -.06)]), 'Chrome', None, False, 30); grille(B, 'Mesh', opoly(cx.gr, -.03), lambda x, z: front(x, z, .055), (0, -1, 0), .045, .005, .012, (.6, -.6), .3)
    for z in lin(.775, 1.21, 8): B.add(orient_out(bm_rings([[front(x, z + dz, dy) for dz, dy in ((.017, .05), (.013, -.004), (-.013, -.004), (-.017, .05))] for x in lin(-.575, .575, 7)])), 'Chrome', None, False, 30)
    B.box('Chrome', (.07, .03, .50), (0, front(0, 1).y - .012, .993), .008); badge(B, front(0, 1.0, -.030), (0, -1, .0), .085); text(H, 'Paint2', 'LAS VEGAS FIRE', .090, (0, front(0, 1.363).y - .0005, 1.363), (0, -1, 0), depth=.005)
    for s in (1, -1):
        for z, h in ((.965, .235), (.780, .105)):
            p = front(s * .865, z); n = F.ray((s * .865, -7, z), (0, 1, 0))[1]; M = stick(p + n * .004, n); B.add(bm_box(.45, h + .03, .05, .012, 2), 'Chrome', M @ T(0, 0, .012)); B.add(bm_box(.41, h - .005, .012, .004), 'Reflector', M @ T(0, 0, .034))
            if h > .2:
                for dx in (-.10, .10): q = M @ V((dx, 0, .056)); lamp(B, q, n, .080, .05, 'Chrome', True, 20)
            else: B.add(bm_box(.19, .075, .020, .006), 'Signal', M @ T(s * .10, 0, .046)); B.add(bm_box(.19, .075, .020, .006), 'SirenRed' if s > 0 else 'SirenBlue', M @ T(-s * .10, 0, .046))
        p, n = F.ray((s * .865, -7, 1.20), (0, 1, 0)); flasher(B, p, n, .34, .095, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .03)
    # ---- extended chrome bumper with tray, siren speaker, air horns, plate
    BF.add(bm_prism(rpoly([(-1.25, -4.10), (-1.25, -4.28), (-1.08, -4.50), (1.08, -4.50), (1.25, -4.28), (1.25, -4.10)], .05), .50, .82, .015, 2), 'Chrome'); BF.add(bm_prism(rpoly([(-1.2, -4.10), (-1.2, -4.26), (-1.05, -4.46), (1.05, -4.46), (1.2, -4.26), (1.2, -4.10)], .04), .815, .835, .004), 'Metal'); BF.add(bm_prism([(-.46, -4.43), (.46, -4.43), (.46, -4.17), (-.46, -4.17)], .83, .865, .010), 'Trim')
    for i in range(6): BF.box('Fabric', (.135, .22, .05), (-.36 + .144 * i, -4.30, .875), .020)
    BF.add(bm_cyl(.13, .13, .02, 24), 'Trim', T(.70, -4.500, .66) @ align((0, -1, 0))); BF.add(bm_torus(.125, .010, 28, 6), 'Chrome', T(.70, -4.522, .66) @ Rm(PI / 2, 0, 0)); [BF.box('Chrome', (.22, .012, .012), (.70, -4.526, .66 + q), 0) for q in (-.07, -.035, 0, .035, .07)]
    BF.lathe('Chrome', [(-.10, .02), (.0, .06), (.12, .12), (.14, .13), (.14, .12), (.06, .05), (.0, .02)], T(-.72, -4.46, .66) @ align((0, -1, 0)), 24); [BF.box('Chrome', (.05, .06, .11), (s * .32, -4.52, .60), .012) for s in (1, -1)]
    BF.add(bm_box(.335, .012, .172, .004), 'Trim', T(0, -4.508, .66)); BF.quad('Plate', [(-.1525, -4.5152, .584), (.1525, -4.5152, .584), (.1525, -4.5152, .736), (-.1525, -4.5152, .736)], False, True)
    for s in (1, -1): flasher(BF, V((s * 1.168, -4.385, .66)), V((s * .79, -.61, 0)), .17, .075, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .02); BF.box('DarkMetal', (.12, .5, .12), (s * .42, -4.0, .56), .01); B.tube('Chrome', [(s * .62, -3.96, 2.83), (s * .62, -3.40, 2.86)], .022, 8); B.lathe('Chrome', [(0, .022), (.05, .03), (.12, .065), (.125, .06), (.05, .02)], T(s * .62, -3.95, 2.83) @ align((0, -1, -.05)), 16)
    # ---- light bar, marker lamps, windscreen post, wipers, visor
    lightbar(B, (0, -3.62, 2.742), 2.05, ('SirenRed', 'SirenRed', 'SirenBlue', 'Reflector', 'Reflector', 'SirenRed', 'SirenBlue', 'SirenBlue'), .135, .30); [B.box('DarkMetal', (.05, .20, .05), (s * .8, -3.62, 2.735), .006) for s in (1, -1)]
    for x in (-.5, 0, .5, -.94, .94): p, n = F.ray((x, -3.86 if abs(x) < .6 else -3.80, 5), (0, 0, -1)); B.add(bm_box(.07, .05, .022, .008), 'Signal', stick(p, n, (0, 1, 0)))
    w = [front(x, 1.46 + t * (2.42 - 1.46), -.006) for x, t in ((0, 0), (0, .25), (0, .5), (0, .75), (0, 1))]; B.sweep('Trim', w, [(.022, -.01), (.022, .008), (-.022, .008), (-.022, -.01)], (0, -1, 0))
    for x0, x1, px in ((.95, .12, .52), (-.12, -.95, -.52)):
        a = [front(lerp(x0, x1, t), 1.535, -.012) for t in lin(0, 1, 9)]; B.add(bm_sweep(a, [(.006, -.010), (.004, .008), (-.004, .008), (-.006, -.010)], True, (0, -1, 0)), 'Rubber'); B.tube('Trim', [front(px, 1.45, -.03), a[4] + V((0, -.02, 0))], .010, 6); B.cyl('Trim', front(px, 1.44, .02), front(px, 1.44, -.035), .020, seg=10)
    # ---- mirrors, handles, grab rails, steps, fender trim, liners
    liner(B, P['yf'], P['r'], P['ra'] - .002, .74, 1.20, .57)
    rows = []
    for an in lin(.06, PI - .06, 40): c, s = math.cos(an), math.sin(an); q = lambda r: (P['yf'] + r * c, P['r'] + r * s); rows.append([V((x, *q(r))) for x, r in ((1.20, P['ra'] - .006), (1.268, P['ra'] - .006), (1.274, P['ra'] + .004), (1.274, P['ra'] + .065), (1.262, P['ra'] + .072), (1.245, P['ra'] + .072))])
    B.add(orient_up(bm_rings(rows, False, False, None, False), (1, 0, 0)), 'Chrome', None, True, 26)
    for nm, sg, yh, ym in (('Door_FL', 1, -3.16, 1), ('Door_FR', -1, -3.16, 1), ('Door_RL', 1, -1.875, 0), ('Door_RR', -1, -1.875, 0)):
        K = Kit(); p, n = X(yh, 1.20); M = stick(p, n); K.add(bm_box(.13, .10, .008, .004), 'Chrome', M); K.add(bm_box(.10, .024, .030, .006), 'Chrome', M @ T(0, .01, .016)); K.box('Metal', (.004, .55 if ym else .40, .30), (1.2515, (-3.55 if ym else -1.545), .79), 0)
        if ym:
            c = V((1.50, -3.93, 1.95)); rings = [[c + V((x, -t, z)) for x, z in rpoly([(-.11 * f, -.23 * f), (.11 * f, -.23 * f), (.11 * f, .23 * f), (-.11 * f, .23 * f)], .03 * f, 3)] for t, f in ((-.050, .82), (-.042, .96), (0, 1), (.045, .90), (.056, .62))]; K.add(bm_rings(rings[::-1]), 'Chrome', None, False, 34); K.add(orient_up(poly_wall(rpoly([(-.095, -.06), (.095, -.06), (.095, .21), (-.095, .21)], .016, 3), lambda x, z: c + V((x, .0510, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector'); K.add(orient_up(poly_wall(rpoly([(-.095, -.21), (.095, -.21), (.095, -.08), (-.095, -.08)], .016, 3), lambda x, z: c + V((x, .0510, z)), (0, 1, 0)), (0, 1, 0)), 'Reflector'); [K.tube('Chrome', [(1.22, -3.80, z), (1.36, -3.92, z), (1.46, -3.93, z)], .014, 8) for z in (1.80, 2.10)]
            text(K, 'Paint2', 'LAS VEGAS', .115, X(-3.53, 1.115)[0] + V((.0006, 0, 0)), (1, 0, 0), depth=.005) if sg > 0 else None
        mirror_into(pt[nm], K, sg)
    text(pt['Door_FR'], 'Paint2', 'LAS VEGAS', .115, (-X(-3.53, 1.115)[0].x - .0006, -3.53, 1.115), (-1, 0, 0), depth=.005)
    for s in (1, -1):
        rail(B, [(s * 1.246, -3.02, 1.30), (s * 1.315, -3.02, 1.32), (s * 1.30, -3.02, 2.18), (s * 1.225, -3.02, 2.20)], .017); rail(B, [(s * 1.246, -2.02, 1.30), (s * 1.315, -2.02, 1.32), (s * 1.30, -2.02, 2.28), (s * 1.22, -2.02, 2.30)], .017)
        for y0, y1 in ((-3.90, -3.16), (-1.82, -1.26)): tread_plate(B, (.26, y1 - y0, .035), (s * 1.14, (y0 + y1) / 2, .545), (4, 10)); B.box('Metal', (.012, y1 - y0, .10), (s * 1.268, (y0 + y1) / 2, .50), .003)
        p, n = F.ray((s * 3, -2.50, 1.27), (-s, 0, 0)); flasher(B, p, n, .20, .085, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .022); p, n = F.ray((s * 3, -2.5, 2.60), (-s, 0, 0)); flasher(B, p, n, .26, .10, 'Reflector', 'Chrome', .02); star6(B, 'Paint2', (s * 1.2545, -2.50, 1.215), (s, 0, 0), .04) if False else None
    for y in (-3.0, -2.0): B.add(bm_cyl(.11, .09, .05, 16), 'Trim', T(0, y, float(cx.wrap.zc(y)) - .005))
    B.box('Paint2', (.80, .55, .16), (0, -1.75, 2.95), .03, None, False, 2); [B.box('Trim', (.66, .012, .02), (0, -2.028, 2.91 + .035 * i), 0) for i in range(3)]; [B.tube('Trim', [(x, -1.45, 2.91), (x, -1.43, 3.45)], [.007, .003], 5) for x in (-.8, .8)]
def gauge(k, p, n, r):
    M = stick(p, n); k.lathe('Chrome', [(0, r * 1.18), (.012, r * 1.14), (.018, r * 1.04), (.012, r)], M, 16); k.add(bmesh_disc(r, 16), 'Reflector', M @ T(0, 0, .011)); k.add(bm_box(r * .10, r * 1.2, .002), 'Caliper', M @ Rm(0, 0, -.7) @ T(0, r * .25, .0125)); k.add(bm_cyl(r * .13, r * .10, .004, 8), 'Trim', M @ T(0, 0, .011))
    for i in range(6): a = -.75 * PI + 1.5 * PI * i / 5; k.add(bm_quad([(-r * .03, -r * .09, 0), (r * .03, -r * .09, 0), (r * .03, r * .09, 0), (-r * .03, r * .09, 0)]), 'Trim', M @ Rm(0, 0, a) @ T(0, r * .82, .0118))
def coupling(k, p, n, r, cap=True, elbow=False):
    """Threaded hose outlet with lugged cap."""
    M = T(p) @ align(n); k.lathe('Chrome', [(0, r * 1.5), (.010, r * 1.48), (.014, r * 1.12), (.05, r * 1.06), (.052, r * 1.22), (.075, r * 1.22), (.077, r * 1.05), (.10, r * 1.05)], M, 14)
    if cap:
        k.lathe('Chrome', [(.085, r * 1.16), (.088, r * 1.24), (.130, r * 1.24), (.142, r * 1.10), (.146, r * .4), (.146, 0)], M, 14); [k.add(bm_box(.016, r * .34, .030, .003), 'Chrome', M @ Rm(0, 0, 2 * PI * i / 3) @ T(0, r * 1.34, .110)) for i in range(3)]
    else: k.lathe('Trim', [(.10, r * 1.05), (.10, r * .8), (.03, r * .8), (.03, 0)], M, 18)
    k.tube('Chrome', [M @ V((r * 1.3, 0, .04)), M @ V((r * 1.7, -r * .5, .07)), M @ V((r * 1.2, -r * .9, .115))], .004, 5)
def pull(k, p, n, mat):
    M = T(p) @ align(n); k.add(bm_cyl(.010, .010, .055, 8), 'Chrome', M); k.add(bm_box(.085, .020, .020, .008), mat, M @ T(0, 0, .060)); k.add(bm_box(.075, .032, .003), mat, stick(V(p) + V((0, 0, -.045)), n))
def ladder(k, x, y0, y1, zc, w, n=12):
    for s in (1, -1): k.box('Metal', (.032, y1 - y0, .075), (x, (y0 + y1) / 2, zc + s * w / 2), .006); [k.box('Rubber', (.040, .06, .085), (x, y, zc + s * w / 2), .006) for y in (y0, y1)]
    for y in lin(y0 + .2, y1 - .2, n): k.cyl('Metal', (x, y, zc - w / 2), (x, y, zc + w / 2), .016, seg=8)
def ft_body(cx):
    P, pt = FT, cx.parts; B, TK, BR = pt['Body'], pt['Trunk'], pt['Bumper_R']; W = 1.25; XN = lambda s: V((s, 0, 0)); side = lambda s, y, z, d=0.0: V((s * (W + d), y, z))
    # ---- painted structure: pump house and locker body with arches and the rear locker recess
    b = bool_bm(paint_all(rbox(-1.25, 1.25, -.30, 4.15, .62, 2.28, .02, 2), 'Paint'), paint_all(rbox(-.49, .49, 3.45, 4.4, .74, 1.64, 0), 'Trim'), 'DIFFERENCE', keep=False)
    for sg in (1, -1): n = bool_bm(b, paint_all(cutter([(P['yr'] + .655 * math.cos(a), P['r'] + .655 * math.sin(a)) for a in lin(0, 2 * PI, 49)[:-1]], *((.66, 1.5) if sg > 0 else (-1.5, -.66)), 'X'), 'Trim'), 'DIFFERENCE', keep=False); b.free(); b = n
    B.add(b, None, None, False, 30); B.add(rbox(-1.22, 1.22, -1.08, -.34, .74, 2.30, .015, 2), 'Paint')
    for s in (1, -1):
        B.add(rbox(min(s * 1.25, s * 1.185), max(s * 1.25, s * 1.185), -.30, 4.15, 2.27, 2.68, .012, 2), 'Paint'); B.box('Metal', (.075, 4.40, .012), (s * 1.217, 1.92, 2.684), .003)
        for y0, y1, z0, z1 in ((-.215, .785, .70, 2.15), (.915, 1.715, .70, 2.15), (1.865, 3.135, 1.31, 2.15), (3.285, 4.075, .70, 2.15)): shutter(B, 'Metal', W, y0, y1, z0, z1, s, .058, 'Chrome')
        liner(B, P['yr'], P['r'], .652, .67, 1.24, .62, 'Trim', 34, False) if s > 0 else None; rows = []
        for an in lin(.16, PI - .16, 38): c, q = math.cos(an), math.sin(an); pp = lambda r: (P['yr'] + r * c, P['r'] + r * q); rows.append([V((s * x, *pp(r))) for x, r in ((1.18, .648), (1.272, .648), (1.278, .656), (1.278, .720), (1.266, .727), (1.245, .727))])
        B.add(orient_up(bm_rings(rows, False, False, None, False), (s, 0, 0)), 'Chrome', None, False, 26)
        for y0, y1 in ((-.30, 1.85), (3.15, 4.15)): B.box('Metal', (.030, y1 - y0, .070), side(s, (y0 + y1) / 2, .640, .012), .010); B.box('Metal', (.004, y1 - y0, .03), side(s, (y0 + y1) / 2, 2.225, .002), 0)
        for y, m in ((-.16 - .0, 'Signal'), (4.08, 'Taillight')): B.add(bm_box(.06, .024, .010, .003), m, stick(side(s, y, 2.225, .004), XN(s)))
        for y, m in ((.85, 'SirenRed' if s > 0 else 'SirenBlue'), (3.21, 'SirenBlue' if s > 0 else 'SirenRed')): flasher(B, side(s, y, 2.215), XN(s), .0 + .085, .085, m, 'Chrome', .02)
        for y in (.30, 2.50): flasher(B, V((s * 1.252, y, 2.475)), XN(s), .30, .14, 'Reflector', 'Chrome', .02) if s < 0 or y < 1 else None
        for y, m in ((-.16, 'SirenRed' if s > 0 else 'SirenBlue'), (3.96, 'SirenBlue' if s > 0 else 'SirenRed')): flasher(B, V((s * 1.252, y, 2.475)), XN(s), .22, .14, m, 'Chrome', .026)
        # ---- pump panel
        p = lambda y, z, d=0.0: V((s * (1.222 + d), y, z)); B.box('Metal', (.012, .70, 1.46), p(-.71, 1.45, .002), .003); [B.bolts('Chrome', [p(y, z, .008)], XN(s), .008, .004) for y in (-1.03, -.71, -.39) for z in (.76, 1.45, 2.14)]
        for y, z, r in ((-.88, 1.93, .075), (-.60, 1.93, .075)): gauge(B, p(y, z, .008), XN(s), r)
        for i in range(6 if s > 0 else 3): gauge(B, p(-.985 + .135 * (i % 3), 1.745 - .125 * (i // 3), .008), XN(s), .040)
        for i, m in enumerate(('Caliper', 'Signal', 'Paint2', 'DarkMetal', 'Caliper', 'Signal')[:6 if s > 0 else 3]): pull(B, p(-1.0 + .115 * i, 1.44, .008), XN(s), m)
        coupling(B, p(-.72, 1.02, .006), XN(s), .095); [coupling(B, p(y, z, .006), XN(s), .045) for y, z in ((-.97, 1.20), (-.47, 1.20), (-.97, .90), (-.47, .90))]; coupling(B, p(-.72, 1.28, .006), XN(s), .038, False)
        if s > 0: B.add(bm_box(.19, .20, .02, .006), 'Trim', stick(p(-.495, 1.685, .01), XN(s))); B.add(bm_quad([(-.08, -.085, 0), (.08, -.085, 0), (.08, .085, 0), (-.08, .085, 0)], True), 'Screen', stick(p(-.495, 1.685, .0215), XN(s)))
        for z in (2.06,): B.box('DRL', (.014, .50, .012), p(-.71, z + .075, .030), 0); B.box('Chrome', (.05, .56, .02), p(-.71, z + .10, .02), .006)
        tread_plate(B, (.30, .72, .04), (s * 1.10, -.71, .575), (4, 10)); B.box('Metal', (.016, .72, .12), (s * 1.252, -.71, .53), .004); cx.empties['Hose_L' if s > 0 else 'Hose_R'] = V((s * 1.378, -.72, 1.02))
    # ---- top of the pump house: crosslays, deck gun
    for y in (-.93, -.74, -.55):
        B.box('Metal', (2.30, .008, .20), (0, y - .085, 2.39), 0); [B.box('Fabric', (2.20, .13, .045), (0, y, 2.315 + .048 * i), .016) for i in range(3)]; [B.box('Fabric', (.05, .12, .13), (s * 1.12, y, 2.36), .02) for s in (1, -1)]
    B.box('Metal', (2.30, .008, .20), (0, -.465, 2.39), 0); c = V((0, -.40, 2.30)); B.cyl('Metal', c, c + V((0, 0, .22)), .07, seg=18); B.lathe('Chrome', [(0, .10), (.03, .10), (.04, .08), (.16, .08), (.18, .06)], T(c + V((0, 0, .18))), 20); B.tube('Chrome', [c + V((0, 0, .36)), c + V((0, .10, .44)), c + V((0, .06, .55)), c + V((0, -.20, .60))], [.06, .058, .055, .05], 12); B.lathe('Chrome', [(0, .055), (.25, .045), (.36, .04), (.37, .055), (.44, .058), (.44, .048), (.38, .035)], T(c + V((0, -.18, .597))) @ align((0, -1, .06)), 18); B.torus('Caliper', .075, .008, T(c + V((.11, .02, .45))) @ Rm(0, PI / 2, 0), 20, 6)
    # ---- hose bed
    B.box('Metal', (2.36, 4.40, .015), (0, 1.92, 2.290), 0); B.box('Paint', (2.36, .03, .40), (0, -.28, 2.48), .006); [B.box('Metal', (.012, 4.2, .34), (x, 2.0, 2.46), 0) for x in (-.40, .40)]
    for x in lin(-1.06, 1.06, 13):
        if min(abs(x - .40), abs(x + .40)) < .04: continue
        for i in range(4): L = 4.05 - .10 * ((i + int(round(x * 10))) % 3); B.box('Fabric', (.135, L, .062), (x, 2.08, 2.335 + .066 * i), .020)
        for i in range(2): B.add(bm_cyl(.036, .036, .135, 10), 'Fabric', T(x - .0675, 2.08 + 2.0 - .02 * i, 2.368 + .132 * i) @ Rm(0, PI / 2, 0))
    [B.lathe('Chrome', [(0, .045), (.03, .05), (.10, .05), (.11, .042), (.14, .042), (.14, .032)], T(x, 4.02, 2.62) @ align((0, 1, -.2)), 14) for x in (-.7, 0, .7)]
    # ---- ladders on the right, hard suction on the left, rails
    ladder(B, -1.318, -.05, 4.05, 2.50, .44, 12); ladder(B, -1.372, .25, 3.85, 2.50, .36, 10); [B.box('Metal', (.18, .05, .56), (-1.32, y, 2.50), .008) for y in (.12, 1.95, 3.70)]
    for z, x in ((2.755, 1.20), (2.755, 1.03)): B.tube('Rubber', [(x, .25, z), (x, 3.55, z)], .068, 14); [B.lathe('Chrome', [(0, .07), (.01, .085), (.11, .085), (.12, .07), (.15, .06), (.15, 0)], T(x, y, z) @ align((0, d, 0)), 16) for y, d in ((3.52, 1), (.28, -1))]
    for y in (.6, 1.9, 3.2): B.box('Metal', (.40, .05, .10), (1.10, y, 2.70), .008)
    text(B, 'Paint2', 'LAS VEGAS FIRE', .230, (1.2503, 2.02, 2.472), (1, 0, 0)); text(B, 'Paint2', 'LAS VEGAS FIRE', .150, (-1.2203 + .0, -.71, 2.225) if False else (-1.2505, 2.50, 1.262) if False else (-1.2505, 2.02, 2.472), (-1, 0, 0)) if False else None
    # ---- rear: chevrons, lamps, rails, roller door, tailboard
    r = lambda x, z, d=0.0: V((x, 4.15 + d, z)); fs = lambda: [f for f in B.bm.faces if f.material_index in (MI('Paint'), MI('Paint2')) and all(abs(v.co.y - 4.15) < 2e-4 for v in f.verts)]
    def cut(co, no, sel):
        g = [f for f in fs() if sel(f) and min((v.co - V(co)).dot(no) for v in f.verts) < -1e-4 and max((v.co - V(co)).dot(no) for v in f.verts) > 1e-4]
        if g: bmesh.ops.bisect_plane(B.bm, geom=g + list({e for f in g for e in f.edges}) + list({v for f in g for v in f.verts}), plane_co=co, plane_no=no, dist=1e-5)
    cut((0, 4.15, 1), V((1, 0, 0)), lambda f: True)
    for sg in (1, -1):
        for i in range(-1, 14): cut((0, 4.15, .60 + .22 * i), V((sg * .9, 0, 1)).normalized(), lambda f, sg=sg: sg * f.calc_center_median().x > 0)
    for f in fs():
        q = f.calc_center_median()
        if math.floor((q.z + abs(q.x) * .9 - .60) / .22) % 2: f.material_index = MI('Paint2')
    for s in (1, -1):
        for z, h, m in ((.86, .13, 'Taillight'), (1.02, .13, 'Taillight'), (1.17, .11, 'Signal'), (1.295, .085, 'Reflector')): flasher(B, r(s * 1.06, z), (0, 1, 0), .24, h, m, 'Chrome', .018)
        flasher(B, r(s * 1.06, 1.52), (0, 1, 0), .24, .16, 'SirenRed' if s > 0 else 'SirenBlue', 'Chrome', .026); flasher(B, r(s * 1.06, 2.14), (0, 1, 0), .24, .16, 'SirenBlue' if s > 0 else 'SirenRed', 'Chrome', .026); rail(B, [r(s * .66, .92), r(s * .66, .94, .07), r(s * .66, 1.94, .07), r(s * .66, 1.96)], .017); rail(B, [r(s * .84, 2.02), r(s * .84, 2.04, .07), r(s * .34, 2.04, .07), r(s * .34, 2.02)], .015)
        for z in (1.05, 1.45, 1.85): tread_plate(B, (.20, .14, .02), (s * .80, 4.225, z), (3, 2)); B.box('Chrome', (.22, .008, .03), (s * .80, 4.30, z - .004), .002)
    lightbar(B, (0, 4.05, 2.70), 2.10, ('SirenBlue', 'SirenBlue', 'SirenRed', 'Signal', 'Signal', 'SirenBlue', 'SirenRed', 'SirenRed'), .075, .16); B.box('Metal', (2.3, .03, .03), (0, 4.10, 2.685), .006); text(B, 'Paint2', 'LAS VEGAS FIRE', .135, r(0, 1.83, .002), (0, 1, 0)); B.box('Paint', (1.22, .004, .20), r(0, 1.83, .0), 0)
    shutter(TK, 'Metal', 4.15, -.455, .455, .775, 1.605, 1, .055, 'Chrome', True, 'Y'); TK.quad('Trim', [(-.46, 4.128, .77), (-.46, 4.128, 1.61), (.46, 4.128, 1.61), (.46, 4.128, .77)]); B.box('DarkMetal', (.80, .5, .02), (0, 3.75, 1.20), .004); B.box('Paint2', (.30, .30, .22), (-.2, 3.75, .87), .02); B.cyl('Metal', (.22, 3.80, .78), (.22, 3.80, 1.12), .09, seg=14)
    tread_plate(BR, (2.44, .40, .05), (0, 4.335, .585), (20, 4)); BR.box('Metal', (2.46, .014, .12), (0, 4.535, .565), .004); [BR.box('Rubber', (.14, .05, .10), (s * .95, 4.555, .565), .012) for s in (1, -1)]; BR.box('DarkMetal', (1.8, .10, .12), (0, 4.22, .52), .01); BR.add(bm_box(.335, .010, .172, .003), 'Trim', T(-.62, 4.40, .46)); BR.quad('Plate', [(-.4675, 4.4062, .384), (-.7725, 4.4062, .384), (-.7725, 4.4062, .536), (-.4675, 4.4062, .536)], False, True); BR.box('DarkMetal', (.04, .10, .08), (-.62, 4.36, .52), 0); [BR.tube('DarkMetal', [(s * .42, 4.40, .52), (s * .42, 4.58, .52), (s * .42, 4.62, .47), (s * .42, 4.56, .44)], .018, 6) for s in (1, -1)]
    # ---- white waist stripe on every painted flank
    for nm in ('Body', 'Door_FL', 'Door_FR', 'Door_RL', 'Door_RR'): zband(pt[nm].bm, .985, 1.045, lambda c, n: abs(n.x) > .8 and abs(c.x) > 1.2 and c.y < 4.1, 'Paint2')
    # ---- chassis
    for s in (1, -1): B.box('DarkMetal', (.09, 8.2, .26), (s * .43, .15, .60), .01); B.tube('DarkMetal', [(s * .47, 1.6, .66), (s * .47, 2.5, .46), (s * .47, 3.4, .66)], .045, 6); B.cyl('DarkMetal', (s * .50, P['yf'], P['r']), (s * .95, P['yf'], P['r']), .09, seg=12); B.tube('DarkMetal', [(s * .47, -3.3, .64), (s * .47, -2.5, .50), (s * .47, -1.7, .64)], .04, 6); B.box('Rubber', (.64, .014, .46), (s * .93, 3.23, .42), 0)
    for y in (-3.6, -1.4, .2, 1.4, 3.6): B.box('DarkMetal', (.86, .10, .16), (0, y, .60), 0)
    B.cyl('DarkMetal', (-.80, P['yr'], P['r']), (.80, P['yr'], P['r']), .09, seg=14); B.sphere('DarkMetal', .24, (0, P['yr'], P['r']), (1, .9, 1), 14, 10); B.cyl('Metal', (0, -1.0, .58), (0, 2.4, .54), .05, seg=10); B.cyl('Metal', (.74, .0, .52), (.74, .85, .52), .20, seg=18); B.cyl('Metal', (-.74, .0, .50), (-.74, .7, .50), .13, seg=14); B.tube('Metal', [(-.74, .7, .50), (-.80, 1.2, .48), (-1.20, 1.45, .46)], .055, 8); B.box('DarkMetal', (.7, .9, .30), (0, -2.9, .62), .04); B.box('Trim', (2.2, .50, .04), (0, -1.12, 1.4), 0) if False else None
    B.quad('Trim', [(-1.2, -4.0, .575), (-1.2, -3.15, .575), (1.2, -3.15, .575), (1.2, -4.0, .575)])
def ft_inside(cx):
    B = cx.parts['Body']; hip = cx.hip = V((.70, -3.27, 1.42)); hx = hip.x; fl = .992
    B.quad('Fabric', [(-1.16, -3.94, fl), (1.16, -3.94, fl), (1.16, -3.16, fl), (-1.16, -3.16, fl)]); B.quad('Fabric', [(-1.16, -1.85, .802), (1.16, -1.85, .802), (1.16, -1.25, .802), (-1.16, -1.25, .802)]); B.quad('Fabric', [(-1.16, -3.18, 1.192), (1.16, -3.18, 1.192), (1.16, -1.86, 1.192), (-1.16, -1.86, 1.192)])
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((1.12, -3.95, 1.05), (1.12, -3.95, 1.43), (1.14, -3.74, 1.455), (1.14, -3.69, 1.42), (1.14, -3.68, 1.28), (1.10, -3.78, 1.12))], .03, False, 2); B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((.40, -3.80, 1.0), (.40, -3.60, 1.42), (.44, -2.4, 1.48), (.46, -2.3, 1.2), (.44, -3.8, 1.2))], .04, False, 2)
    B.hull('Interior', [(hx + dx, y, z) for dx, y, z in ((-.24, -3.90, 1.43), (.24, -3.90, 1.43), (-.22, -3.64, 1.45), (.22, -3.64, 1.45), (-.24, -3.68, 1.30), (.24, -3.68, 1.30), (-.19, -3.66, 1.53), (.19, -3.66, 1.53), (-.19, -3.88, 1.52), (.19, -3.88, 1.52))], .014, False, 2); B.add(bm_box(.36, .012, .15, .004), 'Trim', T(hx, -3.635, 1.415) @ Rm(-.14, 0, 0)); B.add(bm_quad([(.17, .0068, -.065), (-.17, .0068, -.065), (-.17, .0068, .065), (.17, .0068, .065)], True), 'Screen', T(hx, -3.635, 1.415) @ Rm(-.14, 0, 0))
    M = T(0, -3.60, 1.50) @ Rm(-.2, 0, 0); B.add(bm_box(.30, .02, .20, .008), 'Trim', M); B.add(bm_quad([(.14, .0108, -.09), (-.14, .0108, -.09), (-.14, .0108, .09), (.14, .0108, .09)], True), 'Screen', M); [B.box('Trim', (.05, .03, .018), (-.15 + .06 * i, -3.45, 1.462), .004) for i in range(6)]
    steering_wheel(B, (hx, -3.56, 1.60), .62, .22, 'Leather', 'Interior', False); [B.add(bm_box(.08, .012, .11, .004), 'Metal', T(hx + dx, -3.86, 1.10) @ Rm(.5, 0, 0)) for dx in (-.12, .06)]
    path = [(-.36, .010, .215, .006), (-.345, .055, .24, .014), (-.28, .070, .245, .024), (-.16, .050, .245, .034), (-.04, .015, .24, .040), (.05, .005, .238, .042), (.12, .035, .235, .050), (.15, .12, .235, .060), (.17, .25, .24, .060), (.185, .38, .245, .050), (.20, .49, .238, .034), (.21, .58, .20, .018), (.22, .70, .16, .012)]
    for x, y, z, rot, base in ((hip.x, hip.y, hip.z, 0, .38), (-hip.x, hip.y, hip.z, 0, .38), (.80, -2.30, 1.62, PI, .40), (-.80, -2.30, 1.62, PI, .40), (.55, -1.60, 1.28, 0, .44), (-.55, -1.60, 1.28, 0, .44)):
        M = T(x, y, z - .02) @ Rm(0, 0, rot); seat_loft(B, M, path, 9, .075, ('Leather', 'Fabric', 'Interior'), .50, (2, 9)); B.add(bm_box(.42, .40, base - .06, .02), 'Interior', M @ T(0, -.08, -.06 - base / 2)); seam(B, 'Caliper', [(M @ V(p), M.to_3x3() @ V((0, -1, .2))) for p in ((.17, .16, .56), (.10, .12, .36), (.0, .06, .12), (-.14, .0, .02))], .046, .035)
    for s in (1, -1): B.tube('Chrome', [(s * 1.06, -3.86, 1.52), (s * 1.10, -3.84, 1.56), (s * 1.03, -3.74, 2.36), (s * 1.0, -3.72, 2.40)], .016, 8)
    B.hull('Interior', [(sx * x, y, z) for sx in (1, -1) for x, y, z in ((1.0, -3.72, 2.56), (1.0, -3.3, 2.57), (1.0, -3.70, 2.44), (1.0, -3.4, 2.50))], .02); X = lambda y, z: (cx.F.ray((3, y, z), (-1, 0, 0))[0] or V((1.25, 0, 0))).x - .100
    for nm, sg, y0, y1 in (('Door_FL', 1, -3.78, -3.2), ('Door_FR', -1, -3.78, -3.2), ('Door_RL', 1, -1.76, -1.36), ('Door_RR', -1, -1.76, -1.36)):
        K = Kit(); ym = (y0 + y1) / 2; K.hull('Interior', [(X(ym, 1.2) + dx, y, z) for y in (y0 + .05, y1 - .05) for dx, z in ((.01, 1.16), (.01, 1.30), (-.07, 1.22), (-.07, 1.285))], .016, False, 2); K.box('Chrome', (.014, .12, .022), (X(ym, 1.3) - .008, y0 + .10, 1.36), .004); K.tube('Chrome', [(X(ym, 1.0) - .004, ym - .15, .98), (X(ym, 1.0) - .05, ym - .13, .98), (X(ym, 1.0) - .05, ym + .13, .98), (X(ym, 1.0) - .004, ym + .15, .98)], .012, 6); mirror_into(cx.parts[nm], K, sg)
    G = cx.parts['Glass_Rear']; G.add(orient_up(poly_wall(opoly(cx.rw, .002), lambda x, z: V((x, -1.16, z)), (0, 1, 0)), (0, 1, 0)), 'Glass'); G.add(frame_ring(cx.rw, lambda x, z: V((x, -1.152, z)), (0, 1, 0), [(.018, -.002), (.018, .006), (0, .008), (-.006, -.012)]), 'Trim', None, False, 30)
def ft_lod(cx):
    P, F, plan = FT, cx.F, cx.plan; K = Kit(); S = Skin(cx.wrap.solid(np.linspace(0, plan.L, 46), .4), F); mir = cx.mir
    for sg in (1, -1): S.sub(cutter([(P['yf'] + P['ra'] * math.cos(a), P['r'] + P['ra'] * math.sin(a)) for a in lin(0, 2 * PI, 23)[:-1]], *((.72, 1.5) if sg > 0 else (-1.5, -.72)), 'X'))
    zone(S, cutter(simp(cx.ws), -5, -3.70, 'Y'), 'Glass', K, F); zone(S, cutter(simp(cx.gr), -5, -3.9, 'Y'), 'Chrome', K, F)
    for sg in (1, -1):
        for w in (cx.wF, cx.wR, cx.wM): zone(S, cutter(simp(w), *((.9, 1.5) if sg > 0 else (-1.5, -.9)), 'X'), 'Glass', K, F)
    sk = S.skin(('Paint', 'Trim')); ft_white(sk); zband(sk, .985, 1.045, lambda c, n: abs(n.x) > .8 and abs(c.x) > 1.2, 'Paint2'); set_cn(sk, F, ('Paint', 'Paint2')); K.add(sk); K.box('Interior', (2.2, 2.5, 1.2), (0, -2.55, 1.98), 0)
    b = paint_all(rbox(-1.25, 1.25, -.30, 4.15, .62, 2.28, 0), 'Paint')
    for sg in (1, -1): n = bool_bm(b, paint_all(cutter([(P['yr'] + .655 * math.cos(a), P['r'] + .655 * math.sin(a)) for a in lin(0, 2 * PI, 23)[:-1]], *((.66, 1.5) if sg > 0 else (-1.5, -.66)), 'X'), 'Trim'), 'DIFFERENCE', keep=False); b.free(); b = n
    K.add(b); K.add(rbox(-1.22, 1.22, -1.08, -.34, .74, 2.30, 0), 'Paint'); liner(K, P['yf'], P['r'], P['ra'] - .002, .74, 1.20, .57, 'Trim', 10)
    for s in (1, -1):
        K.box('Paint', (.065, 4.45, .41), (s * 1.217, 1.925, 2.475), 0); K.box('Metal', (.02, .70, 1.46), (s * 1.222, -.71, 1.45), 0); [K.box('Metal', (.014, y1 - y0, z1 - z0), (s * 1.25, (y0 + y1) / 2, (z0 + z1) / 2), 0) for y0, y1, z0, z1 in ((-.215, .785, .70, 2.15), (.915, 1.715, .70, 2.15), (1.865, 3.135, 1.31, 2.15), (3.285, 4.075, .70, 2.15))]
        K.box('Chrome', (.20, .02, .02), (s * 1.26, -.72, 1.02), 0); K.box('Taillight', (.24, .02, .30), (s * 1.06, 4.16, .94), 0); K.box('Reflector', (.42, .04, .34), (s * .865, -4.12, .93), 0); K.box('Chrome', (.22, .10, .46), (s * 1.50, -3.93, 1.95), 0); K.hull('DarkMetal', [(s * x, y, z) for x in (.38, .48) for y in (-3.9, 4.1) for z in (.47, .72)])
        for y, m in ((-.16, 'SirenRed'), (3.96, 'SirenBlue')): K.box(m, (.04, .22, .14), (s * 1.265, y, 2.475), 0)
    K.box('Fabric', (2.2, 4.2, .26), (0, 2.0, 2.44), 0); K.box('Metal', (.06, 4.1, .46), (-1.33, 2.0, 2.50), 0); K.box('Rubber', (.30, 3.3, .13), (1.11, 1.9, 2.755), 0); [K.box(m, (1.0, .28, .13), (s * .51, -3.62, 2.84), 0) for s, m in ((1, 'SirenRed'), (-1, 'SirenBlue'))]; [K.box(m, (1.0, .16, .08), (s * .51, 4.05, 2.76), 0) for s, m in ((1, 'SirenBlue'), (-1, 'SirenRed'))]
    K.add(bm_prism([(-1.25, -4.10), (-1.25, -4.28), (-1.08, -4.50), (1.08, -4.50), (1.25, -4.28), (1.25, -4.10)], .50, .83), 'Chrome'); K.box('Metal', (2.46, .40, .08), (0, 4.34, .58), 0); K.box('Metal', (.92, .02, .86), (0, 4.155, 1.19), 0)
    for s in (1,): bm = text_bm('LAS VEGAS FIRE', .23, .004); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < .9], context='FACES'); bmesh.ops.dissolve_limit(bm, angle_limit=.35, verts=bm.verts, edges=bm.edges); K.add(bm, 'Paint2', stick((1.2505, 2.02, 2.472), (1, 0, 0)))
    K.quad('Plate', [(-.1525, -4.516, .584), (.1525, -4.516, .584), (.1525, -4.516, .736), (-.1525, -4.516, .736)], False, True); log('LOD tris', K.tris); return K
def build_firetruck():
    reset({'Paint': ((.36, .010, .010), .15, .24, 0, 'coat'), 'Paint2': ((.82, .82, .80), .05, .28, 0, 'coat'), 'Leather': ((.09, .085, .08), 0, .55, 0, ''), 'Fabric': ((.42, .36, .24), 0, .9, 0, ''), 'Caliper': ((.55, .02, .02), .1, .4, 0, ''), 'Metal': ((.55, .56, .57), 1, .32, 0, ''), **SIREN}); cx = Cx(); cx.plan, cx.wrap = ft_shape(); cx.F = cx.wrap.field(); cx.empties = {}; P = FT
    cx.parts = {n: Kit() for n in ('Body', 'Hood', 'Trunk', 'Door_FL', 'Door_FR', 'Door_RL', 'Door_RR', 'Bumper_F', 'Bumper_R', 'Glass_Windshield', 'Glass_Rear', 'Glass_FL', 'Glass_FR', 'Glass_RL', 'Glass_RR')}
    for fn in (ft_cut, ft_skins, ft_cab, ft_body, ft_inside): fn(cx); log(fn.__name__, cx.parts['Body'].tris)
    piv = {'Body': (0, 0, 0), 'Hood': (0, cx.F.ray((0, -7, 1.425), (0, 1, 0))[0].y, 1.425), 'Trunk': (0, 4.15, .755), 'Door_FL': (1.235, -3.90, 1.55), 'Door_FR': (-1.235, -3.90, 1.55), 'Door_RL': (1.245, -1.965, 1.60), 'Door_RR': (-1.245, -1.965, 1.60), 'Bumper_F': (0, -4.30, .66), 'Bumper_R': (0, 4.33, .56)}
    wf = lambda: wheel_service(P['r'], P['w'], P['kr'], 0, 10, 10); wr = lambda: wheel_service(P['r'], P['w'], P['kr'], P['off'], 10, 10); lf = lambda: wheel_service_lod(P['r'], P['w'], P['kr']); lr = lambda: wheel_service_lod(P['r'], P['w'], P['kr'], P['off'])
    ol = finish_vehicle(cx, 'firetruck', piv, [('FL', 1, P['yf'], P['xf'], P['r'], wf, lf), ('FR', -1, P['yf'], P['xf'], P['r'], wf, lf), ('RL', 1, P['yr'], P['xr'], P['r'], wr, lr), ('RR', -1, P['yr'], P['xr'], P['r'], wr, lr)], ft_lod(cx))
    if os.environ.get('CHECK'): check_sheet('car_firetruck', ol, os.environ['CHECK'], scale=10.5)
    elif not os.environ.get('NOREND'): preview_service(cx, 'firetruck', [('front', dict(azim=.75, elev=.12)), ('rear', dict(azim=-2.45, elev=.16)), ('side', dict(azim=PI / 2, elev=.03)), ('pump', dict(azim=1.35, elev=.06, target=(1.2, -.7, 1.45), dist=3.4)), ('cab', dict(azim=.62, elev=.08, target=(.2, -3.6, 1.7), dist=5.6)), ('back', dict(azim=PI - .2, elev=.10, target=(0, 4.1, 1.5), dist=5.0))])
BUILD['firetruck'] = build_firetruck

# ------------------------------------------------------------------ main
if __name__ == '__main__':
    fails = 0
    for nm in BUILD:
        if ONLY and nm not in ONLY: continue
        try: BUILD[nm](); log('OK', nm)
        except Exception as ex:
            import traceback; traceback.print_exc(); log('FAIL', nm, ex); fails += 1
    log('DONE fails=%d' % fails)
