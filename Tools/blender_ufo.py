# Vegas Nights - alien hunt models for Blender 5.x (headless): ufo_scout, ufo_mother, wpn_plasma. Original designs.
#   nice -n 10 Blender -b --factory-startup --disable-autoexec --python blender_ufo.py -- <out_dir> <preview_dir> [names,verify]
# 1 unit = 1 m, front = -Y, up = +Z, +X = the craft's left. Materials by name only: UfoHull UfoPlate UfoRib UfoGlow UfoLights UfoGlass.
# Ambient occlusion is baked into the vertex colours (R = G = B = AO, linear, not gamma encoded) of every mesh; emissive faces keep 1.
import bpy, bmesh, math, os, sys, time, random
import numpy as np
from mathutils import Vector, Matrix, Euler, Quaternion
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out'); PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = [a for a in argv[2].split(',') if a] if len(argv) > 2 else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time(); PI = math.pi; V = Vector; rad = math.radians
def log(*a): print('[UFO %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x): t = clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def lin(a, b, n): return [lerp(a, b, i / (n - 1)) for i in range(n)]
MATDEF = {'UfoHull': ((.050, .052, .058), .85, .40, 0), 'UfoPlate': ((.155, .160, .172), .9, .34, 0), 'UfoRib': ((.010, .010, .012), .3, .50, 0),
          'UfoGlow': ((.06, .95, .62), 0, .3, 9.0), 'UfoLights': ((1.0, .82, .52), 0, .3, 5.0), 'UfoGlass': ((.010, .013, .018), .2, .05, 0)}
MO = list(MATDEF); MATS = {}
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True); MATS.clear()
    for n, (c, m, r, e) in MATDEF.items():
        x = bpy.data.materials.new(n); x.use_nodes = True; x.diffuse_color = (*c, 1); b = x.node_tree.nodes.get('Principled BSDF').inputs
        b['Base Color'].default_value = (*c, 1); b['Metallic'].default_value = m; b['Roughness'].default_value = r
        if e: b['Emission Color'].default_value = (*c, 1); b['Emission Strength'].default_value = e
        MATS[n] = x
def R(x=0, y=0, z=0): return Euler((x, y, z), 'XYZ').to_matrix().to_4x4()
def T(*p): return Matrix.Translation(V(p[0] if len(p) == 1 else p))
def S(x, y=None, z=None): return Matrix.Diagonal((x, x if y is None else y, x if z is None else z, 1))
def frame(o, z, x=None):
    """Matrix with its Z axis along z (and X as close to x as possible), origin o."""
    z = V(z).normalized(); x = V(x) if x is not None else z.orthogonal(); x = (x - z * x.dot(z)).normalized(); y = z.cross(x); m = Matrix((x, y, z)).transposed().to_4x4(); m.translation = V(o); return m
def pol(a, r, z=0.0): return V((math.cos(a) * r, math.sin(a) * r, z))

class Kit:
    """Mesh soup: lists of points, faces and material numbers. Every primitive is wound outwards."""
    def __init__(k): k.v, k.f, k.m = [], [], []
    @property
    def tris(k): return sum(len(f) - 2 for f in k.f)
    def mark(k, name): t = k.tris; log('  part', name, t - getattr(k, '_t', 0)); k._t = t
    def raw(k, vs, fs, mat, M=None):
        o = len(k.v); flip = False
        if M is not None: vs = [M @ V(p) for p in vs]; flip = M.determinant() < 0
        k.v += [tuple(p) for p in vs]; mi = mat if isinstance(mat, list) else [MO.index(mat)] * len(fs)
        k.f += [tuple(o + i for i in (f[::-1] if flip else f)) for f in fs]; k.m += mi
    def merge(k, s, M=None): k.raw(s.v, s.f, list(s.m), M)
    def radial(k, s, n, a0=0.0, skip=()):
        A = np.array(s.v)
        for i in range(n):
            if i in skip: continue
            a = a0 + 2 * PI * i / n; c, t = math.cos(a), math.sin(a); B = A.copy(); B[:, 0] = A[:, 0] * c - A[:, 1] * t; B[:, 1] = A[:, 0] * t + A[:, 1] * c; o = len(k.v); k.v += [tuple(p) for p in B]; k.f += [tuple(o + j for j in f) for f in s.f]; k.m += s.m
    def mirror(k): s = Kit(); s.merge(k, S(-1, 1, 1)); k.merge(s)
    def bm(k, bm, mat, M=None, fix=True):
        if fix: bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.verts.index_update(); k.raw([v.co.copy() for v in bm.verts], [tuple(v.index for v in f.verts) for f in bm.faces], mat, M); bm.free()
    def box(k, mat, size, M, bev=0.0, taper=(1, 1), bottom=True):
        x, y, z = size[0] / 2, size[1] / 2, size[2] / 2; M = M if isinstance(M, Matrix) else T(M)
        if bev <= 0:
            vs = [(sx * x * (taper[0] if sz > 0 else 1), sy * y * (taper[1] if sz > 0 else 1), sz * z) for sz in (-1, 1) for sy in (-1, 1) for sx in (-1, 1)]
            fs = [(4, 5, 7, 6), (0, 1, 5, 4), (1, 3, 7, 5), (3, 2, 6, 7), (2, 0, 4, 6)] + ([(0, 2, 3, 1)] if bottom else []); k.raw(vs, fs, mat, M); return
        b = bmesh.new(); bmesh.ops.create_cube(b, size=1)
        for v in b.verts: up = v.co.z > 0; v.co = V((v.co.x * 2 * x * (taper[0] if up else 1), v.co.y * 2 * y * (taper[1] if up else 1), v.co.z * 2 * z))
        bmesh.ops.bevel(b, geom=b.edges[:], offset=bev, segments=1, affect='EDGES', profile=.5, clamp_overlap=True); k.bm(b, mat, M)
    def lathe(k, mat, prof, seg=48, M=None, zfn=None, closed=False):
        """Profile of (r, z) walked counter-clockwise (bottom centre, outwards, up, back to the top centre); mat may be a list per step."""
        pr = list(prof) + ([prof[0]] if closed else []); vs, idx = [], []
        for r, z in (prof if not closed else prof):
            if r < 1e-6: idx.append([len(vs)] * seg); vs.append((0, 0, z))
            else:
                idx.append([len(vs) + j for j in range(seg)])
                for j in range(seg): a = 2 * PI * j / seg; p = V((math.cos(a) * r, math.sin(a) * r, z)); vs.append(zfn(p) if zfn else p)
        if closed: idx.append(idx[0])
        fs, ms = [], []
        for i in range(len(idx) - 1):
            for j in range(seg):
                q = (idx[i][j], idx[i][(j + 1) % seg], idx[i + 1][(j + 1) % seg], idx[i + 1][j]); u = []
                for x in q:
                    if x not in u: u.append(x)
                if len(u) > 2: fs.append(tuple(u)); ms.append(MO.index(mat[i] if isinstance(mat, (list, tuple)) else mat))
        k.raw(vs, fs, ms, M)
    def grid(k, mat, P, cu=False, flip=False, cap=False):
        """Rows x columns of points; cu closes the columns into a tube (columns counter-clockwise seen from the end = outwards)."""
        n, m = len(P), len(P[0]); fs = []
        for i in range(n - 1):
            for j in range(m if cu else m - 1): jj = (j + 1) % m; f = (i * m + j, i * m + jj, (i + 1) * m + jj, (i + 1) * m + j); fs.append(f[::-1] if flip else f)
        if cap: a = tuple(range(m)); b = tuple((n - 1) * m + j for j in range(m)); fs += [a[::-1] if not flip else a, b if not flip else b[::-1]]
        k.raw([p for r in P for p in r], fs, mat)
    def tube(k, mat, pts, r, seg=8, caps=True, flat=1.0, up0=None):
        pts = [V(p) for p in pts]; n = len(pts); rows = []; up = V(up0) if up0 is not None else None
        for i in range(n):
            d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
            if up is None: up = d.orthogonal()
            up = (up - d * up.dot(d)).normalized(); s = d.cross(up); rr = r[i] if isinstance(r, (list, tuple)) else r
            rows.append([pts[i] + (up * math.cos(2 * PI * j / seg) * flat + s * math.sin(2 * PI * j / seg)) * rr for j in range(seg)])
        k.grid(mat, rows, True, False, caps)
    def cyl(k, mat, p0, p1, r0, r1=None, seg=12): k.tube(mat, [p0, p1], [r0, r0 if r1 is None else r1], seg)
    def hull(k, mat, pts, bev=0.0, seg=1):
        b = bmesh.new()
        for p in pts: b.verts.new(p)
        bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-6); bmesh.ops.convex_hull(b, input=b.verts); junk = [v for v in b.verts if not v.link_faces]
        if junk: bmesh.ops.delete(b, geom=junk, context='VERTS')
        bmesh.ops.dissolve_limit(b, angle_limit=rad(1), verts=b.verts, edges=b.edges); bmesh.ops.recalc_face_normals(b, faces=b.faces)
        if bev: b.normal_update(); bmesh.ops.bevel(b, geom=[e for e in b.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > rad(18)], offset=bev, segments=seg, affect='EDGES', profile=.5, clamp_overlap=True)
        k.bm(b, mat)
    def quad(k, mat, p, n=None):
        a, b, c = V(p[0]), V(p[1]), V(p[2]); f = (0, 1, 2, 3)
        if n is not None and (b - a).cross(c - a).dot(V(n)) < 0: f = f[::-1]
        k.raw(p, [f], mat)
    def torus(k, mat, Rr, r, seg=32, sides=8, M=None, z=0.0): k.grid(mat, [[pol(2 * PI * i / seg, Rr + r * math.cos(b), z + r * math.sin(b)) if M is None else M @ pol(2 * PI * i / seg, Rr + r * math.cos(b), z + r * math.sin(b)) for b in [2 * PI * j / sides for j in range(sides)]] for i in range(seg + 1)], True, True)
def curve(tab):
    xs, ys = [p[0] for p in tab], [p[1] for p in tab]; n = len(tab); ms = []
    for i in range(n):
        if i in (0, n - 1): j = min(i, n - 2); m = (ys[j + 1] - ys[j]) / (xs[j + 1] - xs[j])
        else: d0, d1 = (ys[i] - ys[i - 1]) / (xs[i] - xs[i - 1]), (ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]); m = 0 if d0 * d1 <= 0 else 2 / (1 / d0 + 1 / d1)
        ms.append(m)
    def f(x):
        if x <= xs[0]: return ys[0]
        if x >= xs[-1]: return ys[-1]
        i = max(j for j in range(n - 1) if xs[j] <= x); h = xs[i + 1] - xs[i]; t = (x - xs[i]) / h
        return (2 * t**3 - 3 * t**2 + 1) * ys[i] + (t**3 - 2 * t**2 + t) * h * ms[i] + (3 * t**2 - 2 * t**3) * ys[i + 1] + (t**3 - t**2) * h * ms[i + 1]
    return f
def bez(p0, p1, p2, p3, n): return [V(p0) * (1 - t)**3 + V(p1) * 3 * t * (1 - t)**2 + V(p2) * 3 * t * t * (1 - t) + V(p3) * t**3 for t in lin(0, 1, n)]
def surf_frame(Sf, a, r, h=0.0):
    """Frame on a surface of revolution-like function Sf(a, r): Z = normal, Y = outwards, X = along the rim."""
    e = .01; p = Sf(a, r); du = (Sf(a + e / max(r, .3), r) - p); dr = (Sf(a, r + e) - p); n = dr.cross(du).normalized(); n = n if n.dot(p.normalized() * .2 + V((0, 0, 1 if getattr(Sf, 'up', 1) > 0 else -1))) > 0 else -n
    return frame(p + n * h, n, du if n.z > 0 else -du)
def plate(k, mat, Sf, a0, a1, r0, r1, na=4, nr=2, h=(.03, .07), bev=.03, point=0.0, skirt=.10, notch=0.0, chev=0.0, inner=True):
    """Armour plate lying on surface Sf: chamfered edge, skirt down to the base; point > 0 pulls the outer edge into a scale tip."""
    up = getattr(Sf, 'up', 1); e = .004
    def nrm(a, r): p = Sf(a, r); du = Sf(a + e / max(r, .3), r) - p; dr = Sf(a, r + e) - p; n = dr.cross(du).normalized() if up > 0 else du.cross(dr).normalized(); return n if n.z * up > 0 else -n
    def at(s, t, hh):
        a = lerp(a0, a1, s); q = abs(2 * s - 1); ro = r1 + point * (1 - q**1.5) - notch * (q < .18); ri = r0 + chev * (1 - q**1.5); r = lerp(ri, ro, t); return Sf(a, r) + nrm(a, r) * hh
    wa = abs(a1 - a0) * (r0 + r1) / 2; bs, bt = min(.2, bev / wa), min(.25, bev / abs(r1 - r0)); ss = [0] + lin(bs, 1 - bs, na + 1) + [1]; ts = [0] + lin(bt, 1 - bt, nr + 1) + [1]; P = []
    for i, t in enumerate(ts):
        row = []
        for j, s in enumerate(ss): edge = i in (0, len(ts) - 1) or j in (0, len(ss) - 1); hh = lerp(h[0], h[1], t); row.append(at(s, t, hh - (bev * .9 if edge else 0)))
        P.append(row)
    k.grid(mat, P, False, up > 0); n, m = len(ts), len(ss); loop = [(0, j) for j in range(m)] + [(i, m - 1) for i in range(1, n)] + [(n - 1, j) for j in range(m - 2, -1, -1)] + [(i, 0) for i in range(n - 2, 0, -1)]
    top = [P[i][j] for i, j in loop]; bot = [at(ss[j], ts[i], -skirt) for i, j in loop]; c = len(top); fs = []
    for q in range(0 if inner else m - 1, c): f = (q, (q + 1) % c, c + (q + 1) % c, c + q); fs.append(f if up > 0 else f[::-1])          # inner=False: the inner edge is under the next tier
    k.raw(top + bot, fs, mat)

# ------------------------------------------------------------------ finishing: normals, UVs, AO, export
def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg); old = ob.data; ob.modifiers.clear(); ob.data = me; me.name = ob.name
    if old.users == 0: bpy.data.meshes.remove(old)
def finish(k, name, pivot=(0, 0, 0), parent=None, sharp=34, uvs=1.0, wn=True):
    me = bpy.data.meshes.new(name); me.from_pydata([V(p) - V(pivot) for p in k.v], [], k.f)
    for n in MO: me.materials.append(MATS[n])
    me.polygons.foreach_set('material_index', np.array(k.m, np.int32)); me.update(); bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.dissolve_degenerate(bm, dist=2e-5 if uvs > 1 else 1e-4, edges=bm.edges); z = [f for f in bm.faces if f.calc_area() < (1e-12 if uvs > 1 else 1e-9)]
    if z: bmesh.ops.delete(bm, geom=z, context='FACES_ONLY')
    uv = bm.loops.layers.uv.new('UVMap'); bm.normal_update()
    for f in bm.faces:
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]) + (.001 if i == 2 else 0)); f.smooth = True
        for lp in f.loops: c = lp.vert.co; lp[uv].uv = ((c.y * (1 if n.x > 0 else -1), c.z) if ax == 0 else (c.x * (-1 if n.y > 0 else 1), c.z) if ax == 1 else (c.x, c.y * (1 if n.z > 0 else -1)))
    if uvs != 1:
        for f in bm.faces:
            for lp in f.loops: lp[uv].uv = lp[uv].uv * uvs
    bm.to_mesh(me); bm.free(); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); me.set_sharp_from_angle(angle=rad(sharp))
    if wn: m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob)
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]; mp = {o: i for i, o in enumerate(used)}; idx = [mp[p.material_index] for p in me.polygons]; me.materials.clear()
    for m in keep: me.materials.append(m)
    me.polygons.foreach_set('material_index', np.array(idx, np.int32)); me.update(); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = V(pivot) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return ob
def empty(name, loc, parent, size=.2):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e); e.empty_display_size = size; e.parent = parent; e.location = V(loc) - (parent.matrix_world.translation if parent else V((0, 0, 0))); bpy.context.view_layer.update(); return e
def hemi(n):
    out = []
    for i in range(n): u = (i + .5) / n; z = math.sqrt(1 - u * .985); r = math.sqrt(max(0, 1 - z * z)); a = i * 2.39996323; out.append((r * math.cos(a), r * math.sin(a), z))
    return out
def bake_ao(objs, dist, rays=32, floor=.12, gamma=1.0, extra=(), eps=None, ground=None):
    """Ray-cast AO per (vertex, corner normal); written as a linear corner colour R = G = B = AO."""
    vs, fs = [], []
    for o in list(objs) + list(extra):
        if o.type != 'MESH': continue
        b = len(vs); vs += [o.matrix_world @ v.co for v in o.data.vertices]; gl = {i for i, m in enumerate(o.data.materials) if m.name == 'UfoGlass'}; fs += [tuple(b + i for i in p.vertices) for p in o.data.polygons if p.material_index not in gl]
    bvh = BVHTree.FromPolygons(vs, fs); eps = eps or dist * .004; D = hemi(rays); nr = 0
    for o in objs:
        if o.type != 'MESH': continue
        me = o.data; off = o.matrix_world.translation; nl = len(me.loops); cn = np.empty(nl * 3, np.float32); me.corner_normals.foreach_get('vector', cn); cn = cn.reshape(-1, 3); grp = {}; lv = np.empty(nl, np.int32); me.loops.foreach_get('vertex_index', lv); emis = {i for i, m in enumerate(me.materials) if m.name in ('UfoGlow', 'UfoLights')}; keyof = [None] * nl
        for p in me.polygons:
            if p.material_index in emis: continue
            c = p.center
            for li in p.loop_indices:
                q = (int(lv[li]), int(round(cn[li][0] * 12)), int(round(cn[li][1] * 12)), int(round(cn[li][2] * 12))); keyof[li] = q; g = grp.get(q)
                if g is None: grp[q] = [V(cn[li]), c.copy(), 1]
                else: g[1] += c; g[2] += 1
        val = {}
        for q, (n, c, m) in grp.items():
            p = me.vertices[q[0]].co; d = c / m - p; L = d.length; org = p + off + d * (min(.12, dist * .02 / L) if L > 0 else 0) + n * eps; t1 = n.orthogonal().normalized(); t2 = n.cross(t1); occ = 0.0
            for x, y, z in D:
                h = bvh.ray_cast(org, t1 * x + t2 * y + n * z, dist)[3]
                if h is not None: occ += 1 - h / dist * .85
            nr += rays; val[q] = max(floor, (1 - occ / rays))**gamma
        col = np.ones((nl, 4), np.float32)
        for li in range(nl):
            if keyof[li] is not None: col[li, :3] = val[keyof[li]]
        at = me.color_attributes.new('Col', 'FLOAT_COLOR', 'CORNER'); at.data.foreach_set('color', col.ravel()); me.color_attributes.active_color = at; me.color_attributes.render_color_index = 0
        log('AO', o.name, 'mean %.2f min %.2f' % (float(col[:, 0].mean()), float(col[:, 0].min())))
    log('AO rays', nr)
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False, colors_type='LINEAR')
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')
def report(name, objs):
    tot = 0
    for o in objs:
        g = o.matrix_local.translation; gp = [round(-g.x, 3), round(g.z, 3), round(-g.y, 3)]
        if o.type == 'MESH': c = [o.matrix_world @ v.co for v in o.data.vertices]; tot += tris(o); log(name, o.name, 'tris', tris(o), 'lo', [round(min(q[i] for q in c), 3) for i in range(3)], 'hi', [round(max(q[i] for q in c), 3) for i in range(3)], 'game pos', gp, [m.name for m in o.data.materials])
        else: log(name, o.name, 'EMPTY game pos', gp)
    log(name, 'TOTAL', tot)

# ------------------------------------------------------------------ scout: low lens of overlapping armour scales, jawed prow, spinning rim ring
FRONT = -PI / 2
_zt = curve([(0, 1.50), (1.5, 1.45), (2.6, 1.29), (3.6, 1.07), (4.6, .83), (5.6, .60), (6.35, .47), (7.4, .40)]); _zb = curve([(0, -1.36), (1.5, -1.33), (2.6, -1.27), (3.0, -1.21), (4.2, -1.03), (5.4, -.80), (6.2, -.62), (7.4, -.52)])
def S_top(a, r): z = _zt(r); w = max(0, 1 - (r / 6.6)**2); y = math.sin(a) * r; return V((math.cos(a) * r, y, z + .085 * y * w))          # a little hunched towards the tail
def S_bot(a, r): return V((math.cos(a) * r, math.sin(a) * r, _zb(r)))
def S_lipT(a, r): return V((math.cos(a) * r, math.sin(a) * r, lerp(.585, .545, (r - 6.4) / .8)))
def S_lipB(a, r): return V((math.cos(a) * r, math.sin(a) * r, lerp(-.600, -.570, (r - 6.4) / .8)))
S_top.up = 1; S_bot.up = -1; S_lipT.up = 1; S_lipB.up = -1
def adiff(a, b): return abs((a - b + PI) % (2 * PI) - PI)
def louvre(k, M, w, l, n=6, deep=.10, glow=False):
    """Vent lying in frame M (Z out): dark well, raised frame, slanted slats."""
    k.box('UfoRib', (w, l, .02), M @ T(0, 0, .012)); t = .07
    for s in (-1, 1): k.box('UfoPlate', (t, l + 2 * t, .10), M @ T(s * (w / 2 + t / 2), 0, .05), 0, (.55, .97)); k.box('UfoPlate', (w, t, .10), M @ T(0, s * (l / 2 + t / 2), .05), 0, (1, .55))
    for i in range(n): k.box('UfoHull', (w, l / n * .62, .016), M @ T(0, -l / 2 + l * (i + .5) / n, .055) @ R(rad(34), 0, 0))
    if glow: k.box('UfoGlow', (w * .92, l * .9, .006), M @ T(0, 0, .026))
def hatch(k, M, w, l, mat='UfoHull'):
    k.box(mat, (w, l, .045), M @ T(0, 0, .018), 0, (.94, .94)); k.box('UfoRib', (w * .5, .035, .02), M @ T(0, l * .22, .045), 0, (1, 1), False); k.box('UfoPlate', (w * .28, l * .28, .03), M @ T(0, -l * .12, .045), 0, (.8, .8), False)
def ufo_scout():
    rng = random.Random(41); k = Kit(); A0 = FRONT
    # base hull and grooved rim, one skin
    prof = [(1.44, -1.33), (2.6, -1.27), (3.0, -1.21), (3.03, -1.15), (3.14, -1.19), (4.2, -1.03), (4.26, -.97), (5.4, -.80), (6.2, -.62), (6.30, -.66), (6.42, -.645), (7.16, -.60), (7.42, -.49), (7.50, -.38), (7.50, -.27), (7.41, -.20), (6.80, -.185), (6.70, -.13), (6.70, .11), (6.80, .165), (7.41, .185), (7.50, .25), (7.50, .36), (7.42, .47), (7.18, .575), (6.42, .62), (6.30, .60), (6.24, .46)]
    mt = ['UfoHull', 'UfoHull', 'UfoRib', 'UfoRib', 'UfoHull', 'UfoRib', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoRib', 'UfoRib', 'UfoRib', 'UfoRib', 'UfoRib', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoHull']
    k.lathe(mt, prof, 72); k.grid('UfoRib', [[S_top(2 * PI * j / 40, r) for j in range(40)] for r in (6.28, 5.3, 4.2, 3.0, 1.6)], True); k.raw([S_top(2 * PI * j / 40, 1.6) for j in range(40)], [tuple(range(40))], 'UfoRib')
    k.mark('base'); rng = random.Random(41)
    # four tiers of overlapping scales on the back, inner tiers lie over the outer ones
    tiers = [(5.22, 6.36, 26, (.015, .10), .20), (4.02, 5.34, 21, (.03, .13), .26), (2.86, 4.18, 16, (.04, .15), .28), (1.50, 3.04, 11, (.05, .17), .30)]
    for ti, (r0, r1, n, h, pt) in enumerate(tiers):
        for i in range(n):
            a = A0 + 2 * PI * (i + .5 * (ti % 2)) / n; w = 2 * PI / n * .5 * rng.choice((.955, .965, .94)); dz = rng.uniform(-.008, .014); mat = 'UfoPlate' if rng.random() < .22 else 'UfoHull'; rr1 = r1 + rng.uniform(-.05, .05)
            plate(k, mat, S_top, a - w, a + w, r0, rr1, 3 if ti else 2, 2 if ti else 1, (h[0] + dz, h[1] + dz), .030, pt, .12, inner=ti == 3)
            q = rng.random(); hh = lerp(h[0], h[1], .5) + dz
            if ti < 3 and q < .20: hatch(k, surf_frame(S_top, a, (r0 + r1) / 2, hh), w * 2 * r0 * .45, (r1 - r0) * .40)
            elif ti < 3 and q < .34 and adiff(a, A0) > .5: louvre(k, surf_frame(S_top, a, (r0 + r1) / 2, hh - .02), w * 2 * r0 * .42, (r1 - r0) * .46, 5)
            elif q < .52:
                for s in (-1, 1): k.box('UfoRib', (.030, (r1 - r0) * .52, .03), surf_frame(S_top, a + s * w * .62, (r0 + r1) / 2 - .08, hh + .012))
    k.mark('tiers')
    for i in range(44):                                                                                      # rim armour, above and below the groove
        a = A0 + 2 * PI * (i + .5) / 44; w = 2 * PI / 44 * .5 * .93
        if adiff(a, A0) < rad(13): continue
        for Sf in (S_lipT, S_lipB): plate(k, 'UfoPlate' if rng.random() < .25 else 'UfoHull', Sf, a - w, a + w, 6.46, 7.12 + rng.choice((0, 0, .05)), 1, 1, (.02, .045 + rng.uniform(0, .02)), .022, 0, .05, inner=False)
    k.mark('rim plates'); rib = Kit(); rib.box('UfoRib', (.17, .060, .085), T(7.495, 0, .305) @ R(0, rad(90), 0), 0, (.8, .8), False); rib.box('UfoRib', (.17, .060, .085), T(7.495, 0, -.325) @ R(0, rad(90), 0), 0, (.8, .8), False); k.radial(rib, 64, rad(2.8))
    # smoked blister with ribs, long nose to the front
    def bl(u, v, s=1.0): t = u; x = 1.16 * s * math.sin(t)**.72 * math.cos(v) * (1 - .16 * math.cos(t)); y = -.95 - 2.15 * s * math.cos(t); z = 1.20 + 1.01 * s * math.sin(t)**.62 * math.sin(v) * (1 + .05 * -math.cos(t)); return V((x, y, z))
    us, vs_ = lin(.02, PI - .02, 17), lin(0, PI, 13); k.mark('rim ribs'); k.grid('UfoGlass', [[bl(u, v) for v in vs_] for u in us], False, True); k.grid('UfoRib', [[bl(u, v, .93) for v in lin(0, PI, 9)] for u in lin(.02, PI - .02, 11)], False, True)
    for u, w in ((.55, .060), (.98, .07), (1.42, .075), (1.90, .075), (2.36, .07), (2.74, .055)): k.tube('UfoRib', [bl(u, v, 1.006) for v in lin(-.05, PI + .05, 13)], w, 4, False, .6, (0, 1, 0))
    k.tube('UfoHull', [bl(u, PI / 2, 1.012) for u in lin(.10, PI - .06, 16)], [.05 + .07 * math.sin(i / 15 * PI)**.5 for i in range(16)], 6, True, .7, (0, 0, 1))
    for s in (-1, 1):
        k.tube('UfoHull', [bl(u, PI / 2 + s * .78, 1.006) for u in lin(.32, PI - .32, 12)], .035, 6, False)
        col = [V((s * (1.20 * math.sin(t)**.72 * (1 - .16 * math.cos(t)) + .10), -.95 - 2.30 * math.cos(t), 0)) for t in lin(.05, PI - .05, 17)]; k.tube('UfoPlate', [V((p.x, p.y, S_top(math.atan2(p.y, p.x), V((p.x, p.y)).length).z + .10)) for p in col], .17, 6, True, .85, (0, 0, 1))
    for s in (-1, 1): k.box('UfoGlow', (.05, .5, .03), T(s * .42, -1.6, 1.62))
    k.mark('blister')
    # dorsal spine: vertebrae with side ribs hugging the hull
    nv = 10
    for i in range(nv):
        t = i / (nv - 1); y = lerp(1.42, 6.00, t); w = lerp(.52, .24, t); hgt = lerp(.40, .20, t); L = lerp(.46, .30, t); zb = S_top(PI / 2, y).z + .06; q = []
        for x, yy, z in ((w, -L * .5, 0), (w * .9, L * .42, 0), (w * .42, -L * .34, hgt * .9), (w * .30, L * .40, hgt * 1.12), (.05, L * .78, hgt * 1.35)): q += [(x, y + yy, zb + z), (-x, y + yy, zb + z)]
        k.hull('UfoRib' if i % 2 else 'UfoHull', q, .022)
        if i < nv - 1: k.box('UfoGlow', (w * .9, .035, .05), T(0, y + L * .56, zb + .09))
        for s in (-1, 1):
            rl = lerp(1.55, .75, t); pts = []
            for j in range(7): u = j / 6; x = s * (w * .8 + rl * u); yy = y + .30 * u * u * 1.6; a = math.atan2(yy, x); rr = math.hypot(x, yy); pts.append(S_top(a, rr) + V((0, 0, .16 * (1 - u) + .06 + .10 * math.sin(PI * u))))
            k.tube('UfoRib', pts, [lerp(.075, .020, (j / 6)**1.3) for j in range(7)], 4, True, .8, (0, 0, 1))
    k.mark('spine')
    # tail: exhaust slot between two swept fins
    for s in (-1, 1):
        k.hull('UfoHull', [(s * 1.30, 5.2, .72), (s * 1.18, 5.2, .72), (s * 1.62, 7.55, .50), (s * 1.42, 7.55, .50), (s * 1.50, 7.10, 1.02), (s * 1.44, 7.10, 1.02), (s * 1.78, 8.25, 1.10), (s * 1.72, 8.25, 1.10), (s * 1.66, 7.75, .42), (s * 1.50, 7.75, .42)], .018); [k.hull('UfoRib', [(s * (x + d), y, z) for d in (-.03, .10) for y, z in ((yy, .66), (yy + .10, .70 + hq), (yy + .16, .66))]) for x, yy, hq in ((1.33, 5.9, .16), (1.40, 6.3, .24), (1.47, 6.7, .33))]; k.box('UfoGlow', (.02, .9, .035), T(s * 1.535, 7.0, .80) @ R(rad(16), 0, s * rad(-9)))
        k.tube('UfoPlate', bez((s * 1.1, 2.4, 1.30), (s * 1.35, 3.6, 1.12), (s * 1.2, 5.0, .92), (s * .95, 6.35, .66), 9), .085, 8); k.tube('UfoRib', bez((s * 1.32, 2.2, 1.22), (s * 1.6, 3.5, 1.02), (s * 1.45, 5.0, .82), (s * 1.2, 6.35, .62), 9), .05, 6)
    for i in range(7): x = -.96 + i * .32; k.box('UfoGlow', (.20, .05, .13), T(x, 7.30, .64)); k.box('UfoRib', (.06, .62, .24), T(x - .16, 7.12, .65), .012)
    k.box('UfoRib', (.06, .62, .24), T(1.12, 7.12, .65), .012); k.hull('UfoHull', [(x, y, z) for x in (-1.22, 1.22) for y, z in ((6.5, .66), (7.46, .74), (6.5, .80), (7.40, .86))], .02); [k.hull('UfoRib', [(x + d, y, z) for d in (-.045, .045) for y, z in ((6.15, .70), (6.45, .86), (7.50, .93), (7.62, .80), (7.50, .72))]) for x in lin(-1.05, 1.05, 8)]; k.box('UfoPlate', (2.2, .30, .07), T(0, 6.80, .855) @ R(rad(3), 0, 0))
    k.mark('tail')
    # prow: two hooked mandibles around a dark sensor maw
    for s in (-1, 1):
        rows = []; ns = 8; seq = [(0, .45)] + [q for i in range(ns) for q in ((i / ns + .004, 1.13), ((i + 1) / ns - .004, .93))] + [(1.035, .55), (1.075, .03)]          # overlapping segments, then a real point
        for t, sc in seq:
            tc = min(t, 1); a = A0 + s * lerp(rad(52), rad(5.5), t**.92); rr = 7.22 + .78 * math.sin(PI * tc * .62)**1.4 + .10 * t; w = lerp(.50, .11, tc**1.6) * sc; hh = lerp(.52, .11, tc**1.5) * (sc if t else .4); c = pol(a, rr, .02 - .10 * t); o = pol(a, 1, 0); z = V((0, 0, 1))
            sec = [(1.0, 0), (.70, .62), (.05, 1.0), (-.75, .88), (-1.0, 0), (-.75, -.88), (.05, -1.0), (.70, -.62)]; rows.append([c + o * (x * w) + z * (y * hh) for x, y in sec])
        k.grid('UfoHull', rows, True, s < 0, True)
        for i in range(5): t = .30 + i * .135; a = A0 + s * lerp(rad(52), rad(5.5), t**.92); rr = 7.22 + .78 * math.sin(PI * t * .62)**1.4 + .10 * t; w = lerp(.50, .10, t**1.6); c = pol(a, rr - w * .75, .02 - .10 * t); o = pol(a, 1); tt = pol(a - s * PI / 2, 1); k.hull('UfoRib', [c + o * .10 + tt * d + V((0, 0, z)) for d in (-.10, .10) for z in (-.10, .10)] + [c - o * (.34 - .03 * i) + tt * .20 + V((0, 0, -.06))], .0)
        for i in range(8): t0, t1 = .06 + i * .10, .06 + i * .10 + .07; q = []; 
        pr = []
        for t in lin(.08, .90, 12): a = A0 + s * lerp(rad(52), rad(5.5), t**.92); rr = 7.22 + .78 * math.sin(PI * t * .62)**1.4 + .10 * t; w = lerp(.50, .10, t**1.6); pr.append(pol(a, rr + w * 1.10, .02 - .10 * t))
        k.tube('UfoGlow', pr, .030, 5)
        for t in (.16, .30, .44, .58): a = A0 + s * lerp(rad(52), rad(5.5), t**.92); rr = 7.22 + .78 * math.sin(PI * t * .62)**1.4 + .10 * t; hh = lerp(.52, .10, t**1.5); w = lerp(.50, .10, t**1.6); k.box('UfoPlate', (w * 1.1, .34, .06), frame(pol(a, rr - w * .25, .02 - .10 * t + hh * .95), (0, 0, 1), pol(a, 1)), .015)
    k.hull('UfoRib', [(x, y, z) for x, y, z in ((.95, -6.7, .42), (-.95, -6.7, .42), (.95, -6.7, -.42), (-.95, -6.7, -.42), (.62, -7.28, .22), (-.62, -7.28, .22), (.62, -7.28, -.26), (-.62, -7.28, -.26))], .03); k.box('UfoGlow', (1.02, .05, .050), T(0, -7.285, .02)); k.box('UfoGlow', (.74, .05, .022), T(0, -7.285, -.12))
    for x in (-.42, 0, .42): k.cyl('UfoPlate', (x, -7.10, -.20), (x, -7.36, -.20), .085, .07, 10); k.cyl('UfoGlass', (x, -7.34, -.20), (x, -7.375, -.20), .055, .03, 10)
    k.mark('prow')
    # plasma cannons under the front rim
    GUN = []
    for s in (-1, 1):
        x, z = s * 2.05, -.93; k.hull('UfoHull', [(x + dx, y, zz) for dx, y, zz in ((.42, -4.5, -.80), (-.42, -4.5, -.80), (.34, -4.6, -1.22), (-.34, -4.6, -1.22), (.34, -6.35, -.62), (-.34, -6.35, -.62), (.28, -6.45, -1.16), (-.28, -6.45, -1.16), (.22, -4.0, -.90), (-.22, -4.0, -.90))], .035); M = T(x, 0, z) @ R(rad(90), 0, 0)
        k.lathe(['UfoRib', 'UfoPlate', 'UfoPlate', 'UfoRib', 'UfoRib', 'UfoPlate', 'UfoPlate', 'UfoRib', 'UfoHull', 'UfoHull', 'UfoHull', 'UfoPlate', 'UfoPlate', 'UfoRib'], [(.0, 6.2), (.27, 6.2), (.27, 6.50), (.22, 6.54), (.22, 6.64), (.25, 6.68), (.25, 6.84), (.19, 6.90), (.165, 7.08), (.165, 7.30), (.21, 7.36), (.21, 7.48), (.15, 7.52), (.115, 7.46), (.10, 7.28)], 14, M); k.lathe('UfoGlow', [(.11, 7.27), (0, 7.27)], 14, M)
        for j in range(4): a = j * PI / 2 + PI / 4; k.box('UfoRib', (.05, .05, .86), M @ T(math.cos(a) * .215, math.sin(a) * .215, 7.02))
        k.torus('UfoGlow', .205, .022, 12, 4, M, 6.59); k.box('UfoPlate', (.30, .9, .10), T(x, -5.4, -1.24), .03); k.box('UfoGlow', (.05, .62, .03), T(x + s * .335, -5.45, -.96)); GUN.append(V((x, -7.54, z)))
        k.tube('UfoRib', bez((x - s * .20, -4.6, -1.18), (x - s * .5, -4.2, -1.34), (x - s * .8, -3.7, -1.30), (x - s * .9, -3.2, -1.20), 7), .06, 6)
    k.mark('cannons')
    # machined underside
    bays = [PI / 2, PI / 2 + 2 * PI / 3, PI / 2 + 4 * PI / 3]
    for r0, r1, n in ((1.98 + .78, 2.96, 24), (3.22, 4.14, 18), (4.42, 5.95, 27)):
        for i in range(n):
            a = PI / 2 + 2 * PI * (i + .5) / n; w = PI / n * .93
            if r0 > 3 and any(adiff(a, b) < (rad(14) if r0 > 4 else rad(13)) for b in bays): continue
            if r0 > 4 and any(abs(math.cos(a) * 5.2 - s * 2.05) < .62 and math.sin(a) < 0 and abs(math.sin(a) * 5.2) > 3.9 for s in (-1, 1)): continue
            plate(k, rng.choice(('UfoHull', 'UfoHull', 'UfoPlate')), S_bot, a - w, a + w, r0, r1, 2 if r0 > 4 else 1, 1, (.028, .034 + rng.uniform(0, .02)), .022, 0, .04); q = rng.random()
            if r0 > 4 and q < .22: louvre(k, surf_frame(S_bot, a, 5.15, .02), .58, .72, 5)
            elif r0 > 4 and q < .45: hatch(k, surf_frame(S_bot, a, 5.0, .03), .55, .60, 'UfoPlate')
            elif r0 > 3 and q < .5: k.box('UfoRib', (.10, .5, .07), surf_frame(S_bot, a, 3.7, .05))
            if r0 > 4 and i % 3 == 1: k.box('UfoLights', (.16, .05, .02), surf_frame(S_bot, a + w * .55, 5.72, .06))
    for i in range(27):
        a = PI / 2 + 2 * PI * i / 27
        if any(adiff(a, b) < rad(12) for b in bays): continue
        k.box('UfoRib', (.085, 1.50, .13), surf_frame(S_bot, a, 5.20, .03), 0, (.6, .97))
    k.mark('underside plates')
    for b in bays:                                                                                           # closed landing-leg bays
        M = surf_frame(S_bot, b, 4.62, .02); k.box('UfoRib', (1.30, 1.92, .05), M); 
        for s in (-1, 1):
            k.hull('UfoPlate', [M @ V((s * x, y, z)) for x, y, z in ((.02, -.88, .02), (.50, -.88, .02), (.62, -.55, .02), (.62, .62, .02), (.44, .92, .02), (.02, .92, .02), (.02, -.84, .075), (.47, -.84, .075), (.58, -.53, .075), (.58, .60, .075), (.42, .87, .075), (.02, .87, .075))], .012)
            k.box('UfoRib', (.10, 1.20, .03), M @ T(s * .30, .04, .085)); k.box('UfoHull', (.17, 2.04, .15), M @ T(s * .72, 0, .04), 0, (.55, .97))
            for yy in (-.55, 0, .55): k.cyl('UfoRib', M @ V((s * .62, yy - .09, .10)), M @ V((s * .62, yy + .09, .10)), .05, None, 6)
        for yy in (-1.0, 1.04): k.box('UfoHull', (1.30, .16, .15), M @ T(0, yy, .04), 0, (1, .55))
        k.box('UfoGlow', (.30, .035, .02), M @ T(0, -1.02, .12))
    k.mark('bays')
    for i in range(12):                                                                                      # pipes between the core and the machined rings
        a = PI / 2 + 2 * PI * (i + .5) / 12; k.tube('UfoRib', [pol(a, 2.30, -1.50), pol(a + .03, 2.62, -1.40), pol(a + .05, 2.95, -1.30), pol(a + .05, 3.35, -1.19)], .055, 5)
    k.mark('pipes')
    # core housing: thick collar, claws, coil, recess
    k.lathe(['UfoRib', 'UfoRib', 'UfoRib', 'UfoPlate', 'UfoPlate', 'UfoHull', 'UfoHull', 'UfoHull'], [(0, -1.24), (1.36, -1.24), (1.40, -1.46), (1.47, -1.67), (1.62, -1.765), (1.94, -1.82), (2.17, -1.74), (2.35, -1.52), (2.47, -1.25)], 48)
    cl = Kit(); cl.hull('UfoHull', [(x, y, z) for y in (-.15, .15) for x, z in ((1.50, -1.74), (2.44, -1.36), (2.40, -1.28), (2.30, -1.72), (1.58, -1.90))] + [(x, y, -1.885) for x in (1.66, 1.96) for y in (-.10, .10)] + [(1.18, 0, -1.72)], .0); cl.box('UfoRib', (.5, .07, .05), T(2.07, 0, -1.835) @ R(0, rad(-18), 0)); k.radial(cl, 14, PI / 14)
    sl = Kit(); sl.box('UfoGlow', (.30, .05, .03), T(2.03, 0, -1.815) @ R(0, rad(-14), 0)); k.radial(sl, 14, 0); k.torus('UfoGlow', 1.43, .030, 48, 4, None, -1.56)
    for r, n in ((7.46, 24),):
        for i in range(6):
            c = FRONT + rad(30) + i * PI / 3; pts = [pol(c + d, 7.465, -.445) for d in lin(-rad(7), rad(7), 7)]; k.tube('UfoGlow', pts, .035, 5)
    for i in range(60):
        a = 2 * PI * i / 60
        if adiff(a, A0) < rad(55) and rng.random() < .5: continue
        if i % 5 in (0, 1, 3): k.box('UfoLights', (.15, .03, .045), bottom=False, M=frame(pol(a, 7.415, .495), pol(a, .5, .86), (-math.sin(a), math.cos(a), 0)))
    k.mark('core housing, lights'); body = finish(k, 'Body')
    # spinning ring in the rim groove
    r = Kit(); sg = Kit(); w = rad(360 / 32) * .5 * .86; sec = [(6.79, -.135), (7.14, -.135), (7.21, -.07), (7.21, .05), (7.14, .115), (6.79, .115)]
    sg.grid('UfoPlate', [[pol(a, rr, z) for rr, z in sec] for a in lin(-w, w, 3)], True, True, True); sg.box('UfoHull', (.05, .62, .13), T(7.215, 0, -.01)); sg.box('UfoRib', (.05, .20, .05), T(7.235, .12, -.01)); sg.box('UfoRib', (.20, .42, .03), T(6.98, 0, .12), 0, (1, 1), False)
    for s in (-1, 1): sg.box('UfoHull', (.36, .07, .28), T(7.0, s * (w * 7.0 - .05), -.01))
    r.radial(sg, 32); r.lathe('UfoGlow', [(6.80, -.06), (6.98, -.06), (6.98, .04), (6.80, .04)], 48, None, None, False); r.lathe('UfoRib', [(6.74, -.10), (6.80, -.10), (6.80, .09), (6.74, .09)], 48, None, None, True)
    for i in range(0, 32, 4): r.box('UfoGlow', (.03, .26, .04), R(0, 0, 2 * PI * i / 32) @ T(7.245, -.14, -.01))
    ring = finish(r, 'Ring', (0, 0, 0))
    # emitter disc
    c = Kit(); cz = -1.46; c.lathe('UfoGlow', [(0, -1.60), (.40, -1.595), (.80, -1.56), (1.10, -1.515), (1.28, -1.46), (1.30, -1.40), (1.28, -1.34), (0, -1.34)], 36)
    for rr, t, z in ((.52, .045, -1.592), (.92, .04, -1.545), (1.20, .035, -1.492)): c.torus('UfoRib', rr, t, 36, 4, None, z)
    sp = Kit(); sp.hull('UfoPlate', [(x, y, z) for x, z in ((.30, -1.585), (1.27, -1.45), (.30, -1.655), (1.22, -1.525)) for y in (-.030, .030)], .0); c.radial(sp, 12); c.lathe('UfoPlate', [(0, -1.70), (.16, -1.69), (.24, -1.64), (.26, -1.58), (.16, -1.56), (0, -1.56)], 18); core = finish(c, 'Core', (0, 0, cz))          # flat hierarchy (no parents) like the helicopters, so Body keeps its name in the game
    out = [body, ring, core, empty('Gun_L', GUN[1], None), empty('Gun_R', GUN[0], None), empty('Beam', (0, 0, -1.90), None)]
    for i in range(6): a = FRONT + rad(30) + i * PI / 3; out.append(empty('Glow_%d' % i, pol(a, 7.62, -.46), None))
    return out, dict(ao=(1.3, 32), floor=.18)

# ------------------------------------------------------------------ mothership: terraced city disc, turning mid ring in a trench, recessed underside with an iris
MR = 120.0
BAYS = [PI / 4 + i * PI / 2 for i in range(4)]
MOTHER = [  # (r, z, material of the step that starts here) counter-clockwise: bottom centre, out, up, back to the top centre
    (0, -1.0, 'UfoRib'), (36, -1.0, 'UfoRib'), (39, -2.2, 'UfoHull'), (43, -5.2, 'UfoRib'), (44, -6.2, 'UfoHull'), (49.5, -9.4, 'UfoRib'), (50.5, -10.6, 'UfoHull'), (55, -13.4, 'UfoPlate'), (59, -14.8, 'UfoPlate'), (64, -15.2, 'UfoHull'), (69, -14.0, 'UfoHull'), (72, -10.5, 'UfoRib'),
    (72.5, -1.6, 'UfoRib'), (97, -1.6, 'UfoRib'), (97.5, -8.0, 'UfoHull'), (99.5, -9.4, 'UfoPlate'), (106, -8.8, 'UfoHull'), (106.4, -8.1, 'UfoHull'), (113, -6.2, 'UfoHull'), (113.4, -5.4, 'UfoHull'), (118, -3.8, 'UfoHull'), (120, -2.4, 'UfoPlate'), (120, -.9, 'UfoRib'), (117.6, -.5, 'UfoRib'), (117.6, .5, 'UfoRib'), (120, .9, 'UfoPlate'), (120, 2.5, 'UfoHull'),
    (117.5, 3.9, 'UfoHull'), (112, 4.6, 'UfoHull'), (111.6, 6.0, 'UfoPlate'), (104, 6.5, 'UfoHull'), (103.6, 7.6, 'UfoPlate'), (99, 7.8, 'UfoHull'), (97.5, 7.0, 'UfoRib'), (97, 1.6, 'UfoRib'), (72.5, 1.6, 'UfoRib'), (72, 7.4, 'UfoHull'),
    (70.5, 7.8, 'UfoPlate'), (62, 8.0, 'UfoHull'), (61.4, 9.1, 'UfoPlate'), (52, 9.3, 'UfoHull'), (51.4, 10.4, 'UfoPlate'), (40, 10.6, 'UfoHull'), (39.4, 11.7, 'UfoPlate'), (28, 11.9, 'UfoHull'), (27.4, 12.8, 'UfoPlate'), (16, 13.0, 'UfoHull'), (15.4, 13.6, 'UfoPlate'), (0, 13.8, None)]
def wall_lights(k, rng, r, z0, z1, rows, pitch, fill=.72, w=1.0, h=.34, off=.16, inward=False, skip=None, block=9):
    """Rows of light slots standing on a cylindrical wall; missing slots come in runs, as in a building."""
    n = int(2 * PI * r / pitch)
    for q in range(rows):
        z = lerp(z0, z1, (q + .5) / rows); on = True
        for i in range(n):
            if i % block == 0: on = rng.random() < fill
            if not on or rng.random() < .12: continue
            a = 2 * PI * i / n
            if skip and skip(a): continue
            rr = r - off if inward else r + off; d = w * rng.choice((.7, 1, 1, 1.5)) / 2 / rr; p = [pol(a - d, rr, z - h / 2), pol(a + d, rr, z - h / 2), pol(a + d, rr, z + h / 2), pol(a - d, rr, z + h / 2)]; k.raw(p, [(3, 2, 1, 0) if inward else (0, 1, 2, 3)], 'UfoLights')
def flat_lights(k, rng, r, z, pitch, up, fill=.7, w=.9, l=.45, off=.15, skip=None, slope=0.0, block=8):
    n = int(2 * PI * r / pitch); on = True
    for i in range(n):
        if i % block == 0: on = rng.random() < fill
        if not on or rng.random() < .10: continue
        a = 2 * PI * i / n
        if skip and skip(a): continue
        d = w / 2 / r; zz = z + (off if up else -off); p = [pol(a - d, r - l, zz - slope * l), pol(a + d, r - l, zz - slope * l), pol(a + d, r + l, zz + slope * l), pol(a - d, r + l, zz + slope * l)]; k.raw(p, [(3, 2, 1, 0) if up else (0, 1, 2, 3)], 'UfoLights')
def city(k, rng, r0, r1, z, n, nr, hmin, hmax, up=True, zfn=None, fill=.8, skip=None, reps=4, lit=.5):
    """Polar blocks on a deck (up) or hanging under it; one quarter is designed and repeated so that it reads as planned."""
    per = n // reps; cells = []
    for i in range(per):
        for j in range(nr):
            if rng.random() > fill: continue
            cells.append((i, j, rng.uniform(.45, .92), rng.uniform(.5, .94), lerp(hmin, hmax, rng.random()**2.2), rng.choice(('UfoHull', 'UfoHull', 'UfoPlate', 'UfoRib')), rng.random(), rng.random()))
    for q in range(reps):
        for i, j, fa, fr, h, mat, lt, st in cells:
            a = 2 * PI * ((i + .5) + q * per) / n
            if skip and skip(a): continue
            dr = (r1 - r0) / nr; r = r0 + (j + .5) * dr; w = 2 * PI * r / n * fa; l = dr * fr; zz = zfn(r) if zfn else z; hh = h * (1 + .12 * math.sin(q * 2.1 + i)); sg = 1 if up else -1; M = R(0, 0, a) @ T(r, 0, zz + sg * (hh / 2 - .3)) @ (S(1, 1, 1) if up else R(PI, 0, 0)); k.box(mat, (l, w, hh + .6), M, 0, (.86, .86), False)
            if st < .22 and hh > 1.0: k.box('UfoPlate' if mat != 'UfoPlate' else 'UfoHull', (l * .5, w * .5, hh * .7), R(0, 0, a) @ T(r, 0, zz + sg * (hh + hh * .35 - .1)) @ (S(1, 1, 1) if up else R(PI, 0, 0)), 0, (.8, .8), False)
            if lt < lit and hh > .8:                                                                         # a lit strip on the outward face
                x = r + l * .5 * .93 + .10; zc = zz + sg * hh * .45; y = w * .5 * .62; A = R(0, 0, a); p = [A @ V((x, -y, zc - .18)), A @ V((x, y, zc - .18)), A @ V((x, y, zc + .18)), A @ V((x, -y, zc + .18))]; k.raw(p, [(0, 1, 2, 3)], 'UfoLights')
def spire(k, x, y, z, h, r, mat='UfoHull', seg=8):
    k.lathe([mat, 'UfoPlate', mat, 'UfoRib', mat, mat, 'UfoPlate'], [(r * 1.25, z - .6), (r * 1.15, z + h * .10), (r * .62, z + h * .16), (r * .52, z + h * .48), (r * .66, z + h * .50), (r * .30, z + h * .56), (r * .20, z + h * .82), (0, z + h)], seg, T(x, y, 0))
def ufo_mother():
    rng = random.Random(77); k = Kit(); seg = 144
    nb = lambda a: any(adiff(a, b) < rad(11) for b in BAYS)
    k.lathe([m for _, _, m in MOTHER[:-1]], [(r, z) for r, z, _ in MOTHER], seg); k.mark('base skin')
    # terraces of the inner city and the outer rim
    for r0, r1, z, n, nr, h0, h1 in ((63, 70, 7.9, 112, 2, .5, 3.0), (53, 61, 9.2, 96, 2, .6, 3.8), (41, 51, 10.5, 80, 3, .7, 4.4), (29, 39, 11.8, 60, 3, .8, 4.8), (17, 27, 12.9, 40, 3, .8, 4.2)): city(k, rng, r0, r1, z, n, nr, h0, h1, True, None, .72)
    for r0, r1, z, n, nr, h0, h1 in ((104.4, 111, 6.45, 152, 2, .4, 1.5), (99.2, 103.2, 7.7, 132, 1, .3, 1.2), (112.6, 117, 4.3, 160, 1, .25, .8)): city(k, rng, r0, r1, z, n, nr, h0, h1, True, None, .66, None, 4, .3)
    k.mark('upper city')
    zo = lambda r: -8.8 if r < 106.2 else lerp(-8.1, -6.2, (r - 106.4) / 6.6) if r < 113.2 else lerp(-5.4, -3.8, (r - 113.4) / 4.6)
    for r0, r1, n, nr, h0, h1 in ((100, 105.6, 132, 2, .3, 1.9), (107, 112.6, 140, 2, .25, 1.3), (114, 117.4, 144, 1, .2, .8)): city(k, rng, r0, r1, 0, n, nr, h0, h1, False, zo, .60, nb, 4, .35)
    zi = lambda r: lerp(-14.8, -15.2, (r - 59) / 5) if r < 64 else lerp(-15.2, -14.0, (r - 64) / 5)
    city(k, rng, 56.5, 69, 0, 96, 4, .3, 2.4, False, zi, .62, None, 4, .4); k.mark('under city')
    # light slots on every wall and in rings under the hull
    for r, z0, z1, rows, pit in ((120, 1.0, 2.4, 2, 2.1), (120, -2.3, -1.0, 2, 2.1), (111.8, 4.8, 5.9, 1, 2.4), (103.8, 6.6, 7.5, 1, 2.4), (61.7, 8.1, 9.1, 1, 2.0), (51.7, 9.4, 10.4, 1, 2.0), (39.7, 10.7, 11.7, 1, 2.0), (27.7, 12.0, 12.8, 1, 1.9), (15.7, 13.1, 13.6, 1, 1.8), (72.3, -9.5, -3.0, 3, 2.6), (72.3, 2.6, 7.0, 2, 2.6)): wall_lights(k, rng, r, z0, z1, rows, pit, .78, 1.15, .52)
    wall_lights(k, rng, 97.3, -7.0, -2.6, 2, 2.8, .7, 1.0, .40, .18, True); wall_lights(k, rng, 97.3, 2.6, 6.4, 2, 2.8, .7, 1.0, .40, .18, True)
    for r, z, p, sl in ((108.4, -7.6, 2.6, .28), (111.6, -6.7, 2.6, .28), (115.6, -4.7, 2.7, .34), (102.6, -9.1, 2.6, -.09), (65.2, -15.0, 2.0, .2), (60.0, -14.95, 2.0, -.1), (53.0, -12.3, 1.9, -.62), (47.0, -8.0, 1.9, -.6)): flat_lights(k, rng, r, z, p, False, .74, 1.1, .50, .30, nb if r > 99 else None, sl)
    k.mark('lights')
    # glowing bands: rim slot, trench floors, recess steps
    for r0, z0, r1, z1 in ((117.75, -.40, 117.75, .40),): k.lathe('UfoGlow', [(r0, z0), (r1, z1)], seg)
    for r0, r1 in ((73.2, 74.2), (95.4, 96.4)):
        k.lathe('UfoGlow', [(r0, -1.75), (r1, -1.75)], 96); k.lathe('UfoGlow', [(r1, 1.75), (r0, 1.75)], 96)
    for a, b in (((43.2, -5.45), (43.8, -6.05)), ((49.8, -9.8), (50.2, -10.3)), ((39.4, -2.75), (40.2, -3.30))): k.lathe('UfoGlow', [(a[0] - .12, a[1] - .10), (b[0] - .12, b[1] - .10)], 120)
    # recess: curved ribs, collar towers and hanging pylons
    rb = Kit(); pts = [(37.0, -1.4), (40.0, -3.4), (44.5, -7.0), (50.5, -11.2), (55.5, -14.2), (60.5, -15.6)]; w = [.55, .75, .95, 1.1, 1.0, .5]; rows = []
    for (r, z), ww in zip(pts, w): rows.append([V((r + dx, y, z + dz)) for dx, y, dz in ((.9, -ww, .9), (-.7, -ww, -.9), (-.7, ww, -.9), (.9, ww, .9))])
    rb.grid('UfoRib', rows, True, False, True); rb.box('UfoPlate', (3.4, 1.5, 1.2), T(57.6, 0, -15.3) @ R(0, rad(-12), 0), 0, (.7, .7)); k.radial(rb, 36)
    py = Kit(); py.hull('UfoHull', [(r, y, z) for r, y, z in ((63.4, -1.0, -14.6), (63.4, 1.0, -14.6), (67.2, -1.0, -14.2), (67.2, 1.0, -14.2), (64.4, -.55, -18.2), (64.4, .55, -18.2), (66.2, -.55, -18.0), (66.2, .55, -18.0))] + [(65.2, 0, -20.0)]); py.box('UfoLights', (.16, .5, 1.6), T(66.75, 0, -16.2) @ R(0, rad(14), 0)); py.box('UfoRib', (2.6, 2.8, .5), T(65.3, 0, -15.9)); k.radial(py, 24, PI / 24)
    p2 = Kit(); p2.hull('UfoRib', [(r, y, -14.9) for r in (66.6, 68.4) for y in (-.5, .5)] + [(67.4, 0, -18.4)]); k.radial(p2, 48)
    # outer rim: buttresses, armour blocks, notches, hangars
    bt = Kit(); bt.hull('UfoHull', [(r, y, z) for r, z in ((99.0, -8.6), (99.4, -10.6), (104.5, -10.2), (118.6, -4.0), (119.2, -2.8)) for y in (-.85, .85)]); bt.box('UfoGlow', (3.0, .30, .25), T(102.0, 0, -10.55) @ R(0, rad(-4), 0))
    for i in range(48):
        a = 2 * PI * (i + .5) / 48
        if not nb(a): k.merge(bt, R(0, 0, a))
    tb = Kit(); tb.hull('UfoHull', [(r, y, z) for r, z in ((99.2, 7.4), (99.6, 8.9), (103.4, 8.9), (112.6, 6.2), (119.0, 3.6), (119.4, 2.4)) for y in (-.7, .7)]); k.radial(tb, 48, PI / 48)
    rm = Kit(); rm.box('UfoPlate', (1.4, 3.6, 1.5), T(119.9, 0, 1.7), 0, (.8, .85)); rm.box('UfoPlate', (1.4, 3.6, 1.5), T(119.9, 0, -1.7), 0, (.8, .85)); rm.box('UfoRib', (1.0, .8, 5.0), T(119.6, 4.0, 0)); k.radial(rm, 72)
    bay_pos = []
    for b in BAYS:
        M = R(0, 0, b); W, zt, zb, r0, r1 = 15.0, -5.6, -13.6, 96.5, 116.0
        for s in (-1, 1): k.hull('UfoHull', [M @ V((r, s * (W + dw), z)) for dw in (0, 2.0) for r, z in ((r0, -8.5), (r0 + 1, zb), (r1 - 2.0, zb - .4), (r1, zb + 1.6), (r1 - .6, zt + .8), (106, zt))])
        k.hull('UfoPlate', [M @ V((r, y, z)) for y in (-W - 2.0, W + 2.0) for r, z in ((r0, zb + .2), (r0 + 2, zb - 1.2), (r1 - 4, zb - 1.5), (r1 + 1.6, zb - .5), (r1 + 1.2, zb + .4))])
        k.hull('UfoHull', [M @ V((r, y, z)) for y in (-W - 2.0, W + 2.0) for r, z in ((106, zt + .6), (r1 + .4, zt + 1.0), (r1 + 2.2, zt - .2), (r1 + 1.0, zt - 1.2), (106, zt - .8))])
        q = lambda r, y, z: M @ V((r, y, z)); k.quad('UfoRib', [q(r0 + 2.5, -W, zb), q(r0 + 2.5, W, zb), q(r0 + 2.5, W, zt), q(r0 + 2.5, -W, zt)], M.to_3x3() @ V((1, 0, 0)))
        for i in range(6): y = -W + (i + .5) * 2 * W / 6; k.box('UfoRib', (12, .5, .5), M @ T(107.5, y, zt - .6)); k.box('UfoLights', (9, .35, .12), M @ T(107.5, y + 1.2, zt - .95))
        for s in (-1, 1): k.box('UfoGlow', (12, .12, .45), M @ T(107.5, s * (W - .1), -9.2)); k.box('UfoGlow', (.2, .6, 6.4), M @ T(r1 - .3, s * (W + .5), -9.6))
        k.box('UfoGlow', (.2, 2 * W, .3), M @ T(r1 + 1.75, 0, zb + .0))
        for i in range(5): k.box('UfoLights', (.15, 1.5, .5), M @ T(r0 + 2.75, -W + 3 + i * 6, -8.2)); k.box('UfoPlate', (3.2, 3.0, 2.2), M @ T(101.5, -W + 3 + i * 6, zb + 1.1), 0, (.8, .8))
        for i in range(9): k.hull('UfoRib', [M @ V((r, -W + 1.2 + i * (2 * W - 2.4) / 8 + d, z)) for d in (-.45, .45) for r, z in ((r1 - 1.5, zb - 1.2), (r1 + 1.9, zb - .8), (r1 + 3.4, zb + .1), (r1 + 1.4, zb + .5))])          # docking teeth
        for s in (-1, 1): k.hull('UfoPlate', [M @ V((r, s * (W + dw), z)) for dw in (1.6, 2.7) for r, z in ((104, zb + 2.5), (r1 - 1, zb + 1.5), (r1 + 1.2, zb + 3.2), (r1 + 1.0, zt - 1.4), (106, zt - 1.2))])
        bay_pos.append(M @ V((r1 + .5, 0, -9.6)))
    k.mark('recess, rim, hangars')
    # spires
    spire(k, 0, 0, 13.4, 12.6, 5.2, 'UfoHull', 12)
    for i in range(6): a = 2 * PI * i / 6 + .3; spire(k, math.cos(a) * 10, math.sin(a) * 10, 13.3, 9.2 if i % 2 else 7.2, 2.2)
    for i in range(10): a = 2 * PI * i / 10; spire(k, math.cos(a) * 22, math.sin(a) * 22, 12.7, 9.6 if i % 2 else 6.4, 2.0)
    for i in range(16): a = 2 * PI * (i + .5) / 16; spire(k, math.cos(a) * 34, math.sin(a) * 34, 11.6, 8.4 if i % 2 else 5.4, 1.8)
    for i in range(24): a = 2 * PI * i / 24; spire(k, math.cos(a) * 46, math.sin(a) * 46, 10.3, 7.4 if i % 3 == 0 else 4.6, 1.6, 'UfoHull', 6)
    for i in range(32): a = 2 * PI * (i + .5) / 32; spire(k, math.cos(a) * 57, math.sin(a) * 57, 9.0, 6.4 if i % 4 == 0 else 3.8, 1.4, 'UfoHull', 6)
    ds = Kit(); ds.hull('UfoRib', [(r, y, z) for r, z in ((16, 17.8), (27, 17.6), (39, 15.9), (51, 13.6), (61, 11.5), (71, 9.4), (70, 10.0), (60, 13.0), (50, 15.2), (38, 17.4), (26, 18.8), (17, 18.6)) for y in (-.55, .55)]) if False else [ds.hull('UfoRib', [(r, y, z) for r, z in pr for y in (-.55, .55)]) for pr in (((16, 12.7), (27.5, 12.5), (27.5, 13.9), (17, 14.5)), ((28, 11.6), (39.5, 11.4), (39.5, 12.8), (28.6, 13.8)), ((40, 10.3), (51.5, 10.1), (51.5, 11.5), (40.6, 12.6)), ((52, 9.0), (61.5, 8.8), (61.5, 10.2), (52.6, 11.2)), ((62, 7.7), (71.0, 7.4), (71.0, 8.7), (62.6, 9.8)))]
    k.radial(ds, 12)
    sl = Kit()                                                                                               # three crown blades that mark the ship's silhouette (one over the prow)
    sl.hull('UfoHull', [(r, y * w, z) for r, z, w in ((71.0, 7.0, 1.0), (33.0, 10.6, 2.4), (37.0, 15.5, 1.7), (52.0, 15.0, 1.5), (64.0, 10.6, 1.0)) for y in (-1, 1)])
    sl.hull('UfoPlate', [(r, y * w, z) for r, z, w in ((55.0, 13.0, 1.5), (36.5, 13.0, 1.7), (37.6, 21.0, 1.0), (39.0, 25.6, .30), (40.6, 25.8, .25), (46.5, 20.0, .8)) for y in (-1, 1)])
    sl.hull('UfoRib', [(r, y * w, z) for r, z, w in ((40.0, 25.9, .4), (41.2, 25.6, .4), (47.4, 19.8, 1.0), (55.8, 13.4, 1.8), (64.6, 10.4, 1.25), (71.8, 7.2, 1.2), (70.0, 7.2, 1.2), (54.0, 13.6, 1.7), (46.0, 20.0, 1.0)) for y in (-.5, .5)])
    for s in (-1, 1):
        for q, (r0, r1, z) in enumerate(((39.5, 52.5, 14.0), (38.6, 50.0, 15.8), (38.6, 47.4, 17.6), (38.9, 45.0, 19.4), (39.2, 43.4, 21.2))):
            for j in range(max(2, int((r1 - r0) / 1.9))): x = r0 + .9 + j * 1.9; w = lerp(1.6, .95, (z - 13) / 9) + .16; sl.quad('UfoLights', [(x - .55, s * w, z - .24), (x + .55, s * w, z - .24), (x + .55, s * w, z + .24), (x - .55, s * w, z + .24)], (0, s, 0))
        sl.hull('UfoRib', [(r, s * w, z) for r, z, w in ((36.0, 11.0, 2.2), (34.4, 11.0, 3.4), (36.4, 17.6, 1.6), (35.0, 17.0, 2.3), (37.4, 20.5, 1.2))])
    sl.tube('UfoGlow', [(72.0, 0, 7.6), (64.9, 0, 10.9), (56.2, 0, 13.9), (47.8, 0, 20.2), (41.4, 0, 25.6)], .22, 4)
    k.radial(sl, 3, FRONT); k.mark('spires')
    body = finish(k, 'Body', (0, 0, 0), None, 30, 1.0, False)
    # mid ring: one annulus above and one below the web, turning together
    r = Kit(); r.lathe(['UfoRib', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoHull', 'UfoRib'], [(75.2, 2.6), (94.4, 2.6), (94.4, 5.4), (92.6, 6.4), (88.6, 6.6), (88.2, 8.2), (81.2, 8.2), (80.8, 6.6), (77.0, 6.4), (75.2, 5.4)], 120, None, None, True)
    r.lathe(['UfoHull', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoHull', 'UfoPlate', 'UfoRib', 'UfoRib'], [(75.2, -5.6), (77.0, -7.6), (80.6, -8.0), (81.2, -10.4), (88.2, -10.4), (88.8, -8.0), (92.6, -7.6), (94.4, -5.6), (94.4, -2.6), (75.2, -2.6)], 120, None, None, True)
    gt = Kit(); gt.hull('UfoHull', [(x, y, z) for x, z in ((74.9, -2.4), (74.9, -6.0), (80.8, -11.3), (88.6, -11.3), (94.7, -6.0), (94.7, -2.4)) for y in (-1.3, 1.3)]); gt.hull('UfoHull', [(x, y, z) for x, z in ((74.9, 2.4), (74.9, 5.8), (80.8, 9.0), (88.6, 9.0), (94.7, 5.8), (94.7, 2.4)) for y in (-1.3, 1.3)]); gt.box('UfoGlow', (6.6, .5, .3), T(84.7, 0, -11.4)); gt.box('UfoGlow', (6.6, .5, .3), T(84.7, 0, 9.1)); r.radial(gt, 24)
    nogate = lambda a: abs(((a * 24 / (2 * PI)) + .5) % 1 - .5) < .10
    city(r, rng, 81.6, 87.8, -10.3, 120, 2, .4, 2.0, False, None, .58, nogate, 4, .5); city(r, rng, 81.6, 87.8, 8.1, 120, 2, .3, 1.4, True, None, .45, nogate, 4, .4)
    for rr, z, p in ((78.8, -7.75, 2.4), (90.6, -7.8, 2.5)): flat_lights(r, rng, rr, z, p, False, .75, .9, .42, .30, nogate)
    wall_lights(r, rng, 88.5, -10.0, -8.4, 1, 2.2, .8, 1.0, .42, .16, False, nogate); wall_lights(r, rng, 88.4, 6.9, 8.0, 1, 2.3, .8, 1.0, .42, .16, False, nogate); wall_lights(r, rng, 94.4, 3.2, 5.0, 1, 2.6, .7, 1.0, .42, .16, False, nogate); wall_lights(r, rng, 94.4, -5.2, -3.2, 1, 2.6, .7, 1.0, .42, .16, False, nogate); r.mark('mid ring')
    ring = finish(r, 'Ring', (0, 0, 0), None, 30, 1.0, False)
    # iris: overlapping shutter blades over a glowing heart
    c = Kit(); n = 20; cz = -3.6; bl = Kit(); rows = []
    for t in lin(0, 1, 7):
        rr = lerp(35.0, 11.0, t); a = rad(62) * t**1.25; wd = lerp(rad(17), rad(30), t**1.5); rows.append((rr, a, wd, -3.0 - 1.1 * t, t))
    top = [[pol(a + wd * s, rr, z + .55 * s) for s in (0, .33, .67, 1)] for rr, a, wd, z, t in rows]; th = V((0, 0, .45)); bl.grid('UfoPlate', top, False, False)
    under = [[p - th for p in row] for row in top]; bl.v, bl.f, bl.m = [], [], []; bl.grid('UfoHull', under, False, False); bl.grid('UfoRib', top, False, True); nrow, ncol = len(top), 4; lp = [(0, j) for j in range(ncol)] + [(i, ncol - 1) for i in range(1, nrow)] + [(nrow - 1, j) for j in range(ncol - 2, -1, -1)] + [(i, 0) for i in range(nrow - 2, 0, -1)]; A = [top[i][j] for i, j in lp]; B = [under[i][j] for i, j in lp]; m = len(lp); bl.raw(A + B, [(q, m + q, m + (q + 1) % m, (q + 1) % m) for q in range(m)], 'UfoPlate')
    edge = [(top[i][3] - th * 1.02 + V((0, 0, -.06))) for i in range(nrow)]; bl.tube('UfoGlow', edge, .16, 4, False); c.radial(bl, n)
    c.lathe('UfoGlow', [(0, -4.1), (5, -4.0), (9.5, -3.5), (11.5, -2.4), (11.5, -1.6), (0, -1.6)], 48); c.lathe('UfoGlow', [(12, -2.35), (34.5, -2.35)], 72); c.lathe(['UfoPlate', 'UfoHull', 'UfoRib', 'UfoRib', 'UfoRib'], [(33.6, -3.6), (34.6, -4.3), (36.6, -4.0), (37.0, -2.2), (34.0, -2.0)], 96, None, None, True)
    for rr, z, t in ((3.2, -4.12, .22), (6.4, -3.98, .22), (9.0, -3.65, .25)): c.torus('UfoRib', rr, t, 48, 5, None, z)
    sp = Kit(); sp.hull('UfoRib', [(x, y, z) for x, z in ((1.0, -4.0), (9.6, -3.4), (9.6, -4.1), (1.0, -4.7)) for y in (-.22, .22)]); c.radial(sp, 10); cw = Kit(); cw.hull('UfoHull', [(x, y, z) for x, z in ((33.6, -3.4), (37.4, -3.0), (37.0, -5.0), (33.0, -5.2)) for y in (-1.0, 1.0)] + [(30.4, 0, -4.6)]); c.radial(cw, 30); c.mark('iris')
    iris = finish(c, 'Iris', (0, 0, cz), None, 30, 1.0, False)
    out = [body, ring, iris, empty('Beam', (0, 0, -6.0), None, 4)] + [empty('Bay_%d' % i, p, None, 4) for i, p in enumerate(bay_pos)]
    return out, dict(ao=(14.0, 20), floor=.16, eps=.06)

# ------------------------------------------------------------------ plasma rifle: bone-like casing, rib cage over a glowing channel
# Drawn in millimetres (x = left, f = forward, z = up) like blender_weapons.py; origin = palm centre of the grip, barrel axis z = 80.
def W(x, f, z): return V((x * .001, -f * .001, z * .001))
def sel(hw, hh, n, N, hb=None):
    out = []
    for i in range(N):
        a = 2 * PI * i / N; c, s_ = math.cos(a), math.sin(a); out.append((hw * math.copysign(abs(c)**(2 / n), c), (hh if s_ > 0 or hb is None else hb) * math.copysign(abs(s_)**(2 / n), s_)))
    return out
def spine_loft(k, mat, secs, N=18, n=2.3, cap=True):
    """secs: (f, zc, half width, half height[, lower half height]) -> closed skin along the barrel."""
    k.grid(mat, [[W(x, s[0], s[1] + z) for x, z in sel(s[2], s[3], n, N, s[4] if len(s) > 4 else None)] for s in secs], True, False, cap)
def panel_on(k, mat, Pf, u0, u1, v0, v1, nu, nv, h, bev, skirt=.0012, point=0.0):
    """Raised, chamfered panel on a surface Pf(u, v); point > 0 pulls the middle of the v1 edge out like a scale."""
    def at(s, t, hh):
        q = abs(2 * s - 1); u = lerp(u0, u1, s); v = lerp(v0, v1 + point * (1 - q**1.5), t); e = 1e-3; p = Pf(u, v); n = (Pf(u + e, v) - p).cross(Pf(u, v + e * abs(v1 - v0)) - p).normalized(); return p, n
    ref = None; ss, ts = [0, .10] + lin(.10, .90, nu + 1)[1:-1] + [.90, 1], [0, .12] + lin(.12, .88, nv + 1)[1:-1] + [.88, 1]; c = at(.5, .5, 0); mid = sum((Pf(lerp(u0, u1, s), lerp(v0, v1, t)) for s in (0, .5, 1) for t in (0, 1)), V((0, 0, 0))) / 6
    cen = V((0, c[0].y, .066)); sg = 1 if c[1].dot(c[0] - cen) > 0 else -1; P = []
    for i, t in enumerate(ts):
        row = []
        for j, s in enumerate(ss): p, n = at(s, t, 0); edge = i in (0, len(ts) - 1) or j in (0, len(ss) - 1); row.append(p + n * sg * (h - (bev if edge else 0)))
        P.append(row)
    a, b, d = P[1][1], P[1][2], P[2][1]; flip = (b - a).cross(d - a).dot(c[1] * sg) < 0; k.grid(mat, P, False, flip); n_, m = len(ts), len(ss); lp = [(0, j) for j in range(m)] + [(i, m - 1) for i in range(1, n_)] + [(n_ - 1, j) for j in range(m - 2, -1, -1)] + [(i, 0) for i in range(n_ - 2, 0, -1)]; top = [P[i][j] for i, j in lp]; bot = []
    for i, j in lp: p, n = at(ss[j], ts[i], 0); bot.append(p - n * sg * skirt)
    q = len(top); fs = [(x, (x + 1) % q, q + (x + 1) % q, q + x) for x in range(q)]; k.raw(top + bot, [f if flip else f[::-1] for f in fs], mat)
REC = [(-84, 68, 6, 9), (-74, 67, 13, 20), (-52, 66, 19, 30), (-20, 66, 23.5, 36), (20, 66, 25, 38.5), (70, 66, 25.5, 39), (120, 67, 24.5, 36), (160, 69, 21.5, 29), (192, 72, 17.5, 21, 18), (206, 73, 14, 15, 14)]
_rf = [curve([(s[0], s[i]) for s in REC]) for i in (1, 2, 3)]
def rec_p(th, f):
    zc, hw, hh = _rf[0](f), _rf[1](f), _rf[2](f); c, s_ = math.cos(th), math.sin(th); return W(hw * math.copysign(abs(c)**(2 / 2.3), c), f, zc + hh * math.copysign(abs(s_)**(2 / 2.3), s_))
def wpn_plasma():
    k = Kit(); ZB = 80; tb = lambda mat, pts, r, seg=8, **kw: k.tube(mat, [W(*p) for p in pts], [x * .001 for x in r] if isinstance(r, (list, tuple)) else r * .001, seg, **kw); hl = lambda mat, pts, bev=0.0: k.hull(mat, [W(*p) for p in pts], bev * .001)
    def bz(a, b, c, d, n): return [tuple(v) for v in bez(a, b, c, d, n)]
    # receiver with armour scales and gills
    fs = [-84, -74, -60, -40, -18, 6, 30, 56, 82, 108, 132, 154, 174, 192, 206]; spine_loft(k, 'UfoHull', [(f, _rf[0](f), _rf[1](f), _rf[2](f)) for f in fs], 18)
    for sd in (0, 1):
        m = lambda t: t if not sd else PI - t
        for q, (f0, f1, t0, t1, mat) in enumerate(((98, 52, .06, .92, 'UfoPlate'), (98, 52, -.98, -.06, 'UfoHull'), (62, 14, .06, .98, 'UfoHull'), (62, 14, -1.0, -.06, 'UfoPlate'), (24, -22, .06, 1.0, 'UfoPlate'), (24, -22, -1.0, -.06, 'UfoHull'), (-12, -58, .06, 1.05, 'UfoHull'), (-12, -58, -.95, -.06, 'UfoPlate'))): panel_on(k, mat, lambda u, v: rec_p(m(u), v), t0, t1, f0, f1, 4, 2, .0042 - .0004 * (q // 2), .0016, .002, -13)
        tb('UfoHull', [tuple(x * 1000 * s_ for x, s_ in zip(rec_p(m(0), f) + V(((.003 if not sd else -.003), 0, 0)), (1, -1, 1))) for f in lin(104, -78, 12)], [2.6, 3.4, 3.8, 4.0, 4.0, 4.0, 3.9, 3.7, 3.4, 3.0, 2.4, 1.6], 6)
        for i in range(5):
            f = 108 + i * 15; panel_on(k, 'UfoPlate', lambda u, v: rec_p(m(u), v), -.62, .70, f, f + 8.6, 4, 1, .0046, .0018, .002); panel_on(k, 'UfoGlow', lambda u, v: rec_p(m(u), v), -.44, .52, f + 9.4, f + 13.4, 2, 1, .0009, .0003, .001)
    for i in range(7):                                                                                       # dorsal vertebrae
        f = 168 - i * 33; z = _rf[0](f) + _rf[2](f) - 4; w = 7.5 + 1.5 * math.sin(PI * i / 6); hl('UfoPlate' if i % 2 == 0 else 'UfoHull', [(x, f + a, z + b) for x, a, b in ((w, 18, 0), (-w, 18, 0), (w * 1.1, -16, 0), (-w * 1.1, -16, 0), (w * .45, 12, 8), (-w * .45, 12, 8), (w * .40, -20, 12.5), (-w * .40, -20, 12.5), (0, -27, 13.5))], .9)
    # forend trough and grip ridges; its underside sits where the left hand holds the game's rifle
    spine_loft(k, 'UfoHull', [(178, 70, 10, 8, 10), (196, 69, 15, 8, 12), (230, 68.5, 16, 7.5, 12), (285, 68, 15.5, 7, 11), (340, 68.5, 14.5, 7, 10.5), (400, 70, 13, 6.5, 9.5), (450, 72, 11.5, 6, 8), (472, 74, 9, 4.5, 6)], 18, 2.5)
    for i in range(8):
        f = 224 + i * 17; hw, hb = 15.6, 11.6; tb('UfoPlate', [(hw * 1.02 * math.cos(a), f + 5 * math.cos(2 * a), 68.2 + hb * 1.06 * math.sin(a)) for a in lin(-.12, -PI + .12, 7)], [1.2, 2.2, 2.6, 2.6, 2.6, 2.2, 1.2], 4)
    # plasma channel under a rib cage
    n = 20; tb('UfoGlow', [(0, lerp(140, 506, i / n), ZB) for i in range(n + 1)], [8.6 + 1.3 * math.sin(i * 2.0) * (1 - i / n * .4) for i in range(n + 1)], 8)
    for s in (-1, 1): tb('UfoGlow', [(s * (11.5 + 1.2 * math.sin(i * .9)), lerp(188, 452, i / 16), 79 + 2.2 * math.sin(i * 1.2 + s)) for i in range(17)], 1.7, 4)
    nr = 12
    for i in range(nr):
        t = i / (nr - 1); f = lerp(196, 452, t); Rr = lerp(24.5, 17.5, t) + 1.6 * math.sin(PI * t); lean = 9 * (1 - .4 * t); pts = []
        for a in lin(rad(-38), rad(218), 11): pts.append((Rr * math.cos(a) * (1 if math.sin(a) > 0 else .80), f - lean * max(0, math.sin(a)) + 3, ZB + Rr * math.sin(a) * (1.02 if math.sin(a) > 0 else .62)))
        tb('UfoPlate' if i % 3 == 0 else 'UfoHull', pts, [2.0, 2.8, 3.3, 3.6, 3.9, 4.3, 3.9, 3.6, 3.3, 2.8, 2.0], 5, flat=1.35, up0=(0, 1, 0)); zt = ZB + Rr; hl('UfoPlate' if i % 3 == 0 else 'UfoHull', [(x, f - lean + 3 + a, zt + b) for x, a, b in ((3.4, 6, 0), (-3.4, 6, 0), (3.0, -6, 0), (-3.0, -6, 0), (0, -13 + 4 * t, 9 - 4 * t))])
    for s in (-1, 1): tb('UfoHull', [(s * lerp(20.5, 14.6, t) * (1 + .03 * math.sin(t * 20)), lerp(186, 462, t), 70 + 1.5 * math.sin(t * 5)) for t in lin(0, 1, 14)], [lerp(3.6, 2.4, t) for t in lin(0, 1, 14)], 6)
    tb('UfoHull', [(0, lerp(170, 470, t), ZB + lerp(25.5, 18.0, t) + 2.0 * math.sin(PI * t) + (6 if t < .02 else 0)) for t in lin(0, 1, 12)], [lerp(4.4, 2.6, t) for t in lin(0, 1, 12)], 6)
    # muzzle: collar, emitter, three claws
    MB = T(W(0, 0, ZB)) @ R(rad(90), 0, 0) @ S(.001); k.lathe(['UfoHull', 'UfoPlate', 'UfoPlate', 'UfoHull', 'UfoHull', 'UfoPlate'], [(13, 446), (17.5, 450), (19, 458), (17, 464), (17.5, 474), (14.5, 480), (11.0, 478)], 18, MB); k.lathe('UfoGlow', [(10.5, 476), (11.5, 486), (9.2, 500), (6.5, 512), (0, 518)], 14, MB)
    for j in range(3):
        a0 = PI / 2 + j * 2 * PI / 3; rows = []
        for i in range(10):
            t = i / 9; f = lerp(446, 560, t); rr = lerp(17, 11.5, t) + 6.5 * math.sin(PI * t**.8); wd = lerp(7.5, 1.6, t**1.2); th = lerp(5.0, 1.4, t); o = V((math.cos(a0), 0, math.sin(a0))); q = V((-math.sin(a0), 0, math.cos(a0))); c = V((0, -f, ZB)) + o * rr; rows.append([(c + q * wd * x + o * th * y) * .001 for x, y in ((1, 0), (.45, .85), (-.45, .85), (-1, 0), (-.4, -.7), (.4, -.7))])
        k.grid('UfoPlate' if j == 0 else 'UfoHull', rows, True, True, True)
        tb('UfoGlow', [(math.cos(a0) * r_, f, ZB + math.sin(a0) * r_) for f, r_ in ((478, 17.5), (496, 18.2), (514, 16.8), (530, 14.2))], [1.2, 1.5, 1.4, .8], 5)
    k.torus('UfoGlow', .0105, .0013, 20, 5, T(W(0, 516, ZB)) @ R(rad(90), 0, 0))
    # energy cell in a rib cradle
    tb('UfoGlow', [(0, f, 14) for f in (84, 88, 96, 110, 124, 138, 148, 152)], [6, 10.5, 12.6, 13.2, 13.2, 12.6, 10.5, 6], 12)
    for f, r in ((86, 12.0), (150, 12.0)): k.lathe('UfoHull', [(5, -6), (r + 1.5, -5), (r + 3, 0), (r + 1.5, 5), (5, 6)], 14, T(W(0, f, 14)) @ R(rad(90), 0, 0) @ S(.001))
    for f in (103, 118, 133): tb('UfoPlate', [(16.0 * math.cos(a), f, 16 + 17.2 * math.sin(a)) for a in lin(rad(62), rad(-242), 11)], [2.2] + [2.6] * 9 + [2.2], 5, flat=1.3, up0=(0, 1, 0))
    for f in (90, 146): hl('UfoHull', [(x, f + a, z) for x in (-8, 8) for a, z in ((-7, 22), (7, 22), (-10, 40), (10, 40))], 1.2)
    # grip, trigger, guard
    rows = []; N = 16
    for i in range(14):
        t = i / 13; z = lerp(38, -62, t); fc = lerp(1, -24, t**.9); hw = lerp(13.6, 14.6, math.sin(PI * t)) * (1 - .10 * t); hd = lerp(27, 23.5, sstep(0, .5, t)) + 1.6 * math.sin(t * 17); sh = 1 if i < 12 else (.93 if i == 12 else .72); rows.append([W(hw * sh * math.copysign(abs(math.cos(a))**.85, math.cos(a)), fc + hd * sh * math.sin(a) * (1.0 if math.sin(a) > 0 else .96), z + 6 * math.sin(a) * t) for a in [2 * PI * j / N for j in range(N)]])
    k.grid('UfoHull', rows, True, False, True)
    for i in range(6): t = .30 + i * .11; z = lerp(38, -62, t); fc = lerp(1, -24, t**.9); tb('UfoPlate', [(13.4 * math.cos(a), fc + 23.2 * math.sin(a) * .98, z + 6 * math.sin(a) * t) for a in lin(rad(212), rad(328), 7)], [1.2, 1.9, 2.3, 2.4, 2.3, 1.9, 1.2], 5)
    hl('UfoPlate', [(x * s_, f, z) for s_ in (1, -1) for x, f, z in ((11, -2, -58), (11, -44, -50), (12.5, -4, -64), (12.5, -46, -56), (6, 2, -62))], 1.2)
    tb('UfoHull', bz((0, 74, 30), (0, 72, -2), (0, 52, -18), (0, 10, -10), 10), [4.2, 3.6, 3.2, 3.0, 3.0, 3.0, 3.2, 3.4, 3.8, 4.2], 6, flat=1.5, up0=(1, 0, 0)); tb('UfoPlate', bz((0, 34, 34), (0, 40, 18), (0, 32, 6), (0, 28, 0), 6), [3.6, 3.2, 2.8, 2.4, 2.0, 1.0], 6)
    # stock: two bone struts, cross ribs, butt
    up = bz((0, -66, 70), (0, -130, 82), (0, -200, 84), (0, -268, 74), 12); tb('UfoHull', up, [13, 11, 9.2, 8.2, 8, 8, 8, 8.2, 8.6, 9.6, 11, 12.5], 8); lo = bz((0, -34, 34), (0, -96, 22), (0, -150, -24), (0, -268, -22), 12); tb('UfoHull', lo, [13, 10.6, 8.6, 7.6, 7, 6.8, 6.8, 7, 7.4, 8.2, 9.6, 11], 8)
    for i, t in enumerate((.30, .47, .64, .80)): a, b = up[int(t * 11)], lo[int(t * 11)]; m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 + 9, (a[2] + b[2]) / 2); tb('UfoPlate', [a, (a[0], lerp(a[1], m[1], .7), lerp(a[2], m[2], .55)), m, (b[0], lerp(b[1], m[1], .7), lerp(b[2], m[2], .55)), b], [5.2, 3.6, 3.2, 3.6, 5.2], 6)
    rows = []
    for i in range(12): t = i / 11; z = lerp(99, -50, t); c = -271 + 8 * (2 * t - 1)**2 * -1 + 4; hw = (9 + 8 * math.sin(PI * clamp(t * .92 + .04, 0, 1))**.7); hd = 8.5 if 0 < i < 11 else 5; hw = hw if 0 < i < 11 else hw * .6; rows.append([W(hw * math.copysign(abs(math.cos(a))**.6, math.cos(a)), c + hd * math.sin(a), z) for a in [2 * PI * j / 12 for j in range(12)]])
    k.grid('UfoHull', rows, True, False, True)
    for i in range(5): z = 82 - i * 27; t = (99 - z) / 149; hw = (9 + 8 * math.sin(PI * clamp(t * .92 + .04, 0, 1))**.7); c = -271 + 8 * (2 * t - 1)**2 * -1 + 4; tb('UfoPlate', [(hw * 1.02 * math.cos(a), c - 9.2 * abs(math.sin(a))**.6, z) for a in lin(0, PI, 7)], [1.4, 2.2, 2.6, 2.6, 2.6, 2.2, 1.4], 5)
    hl('UfoPlate', [(x * s_, f, z) for s_ in (1, -1) for x, f, z in ((7, -108, 84), (10, -150, 89), (10, -206, 88), (6, -226, 82), (4, -114, 91), (6, -150, 97), (6, -202, 96), (3, -222, 89))], 1.4)
    for s in (-1, 1): tb('UfoGlow', bz((s * 11.5, -70, 62), (s * 10, -110, 70), (s * 9.5, -150, 73), (s * 8.5, -190, 76), 9), [.9, 1.2, 1.4, 1.5, 1.5, 1.4, 1.3, 1.1, .7], 5)
    # horned sight with a glowing ring
    for s in (-1, 1): tb('UfoPlate', bz((s * 8, 44, 100), (s * 18, 62, 122), (s * 16, 88, 140), (s * 4.5, 100, 152), 9), [5.5, 4.6, 4.0, 3.6, 3.2, 2.8, 2.4, 1.9, 1.0], 6)
    k.torus('UfoGlow', .0085, .0010, 22, 5, T(W(0, 84, 131)) @ R(rad(90), 0, 0)); tb('UfoPlate', [(0, 84, 103), (0, 84, 121.5)], [2.2, 1.2], 6); hl('UfoHull', [(x, f, z) for x in (-9, 9) for f, z in ((36, 98), (104, 96), (48, 107), (92, 106))], 1.2); tb('UfoPlate', bz((0, -30, 100), (0, -36, 112), (0, -30, 122), (0, -22, 129), 6), [4.0, 3.2, 2.6, 2.2, 1.6, .8], 6)
    # veins from the cell to the channel
    for s in (-1, 1): tb('UfoGlow', bz((s * 12, 152, 20), (s * 24, 168, 40), (s * 22, 176, 62), (s * 10, 196, 78), 8), [1.6, 2.0, 2.0, 2.0, 1.9, 1.8, 1.6, 1.4], 5)
    k.mark('rifle'); ob = finish(k, 'wpn_plasma', (0, 0, 0), None, 38, 10.0)
    return [ob, empty('Muzzle', W(0, 560, ZB), ob, .01), empty('Shell', W(-18, 108, 80), ob, .01), empty('LeftHand', W(0, 285, 57), ob, .01)], dict(ao=(.045, 36), floor=.15, eps=.0004)

# ------------------------------------------------------------------ verification by re-import (colours read back raw)
EXPECT = {'ufo_scout': ('Body', ['Body', 'Ring', 'Core', 'Gun_L', 'Gun_R', 'Beam'] + ['Glow_%d' % i for i in range(6)], (25000, 36000)),
          'ufo_mother': ('Body', ['Body', 'Ring', 'Iris', 'Beam'] + ['Bay_%d' % i for i in range(4)], (60000, 90000)), 'wpn_plasma': ('wpn_plasma', ['wpn_plasma', 'Muzzle', 'Shell', 'LeftHand'], (4000, 13000))}
def verify():
    for name, (root, want, rng_) in EXPECT.items():
        path = os.path.join(OUT, name + '.fbx')
        if not os.path.exists(path): log('VERIFY', name, 'MISSING'); continue
        bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=path, colors_type='LINEAR'); obs = list(bpy.data.objects); names = sorted(o.name for o in obs); bad = []
        if names != sorted(want): bad.append('names %s' % names)
        tot = 0
        for o in obs:
            if max(abs(x - 1) for x in o.matrix_world.to_scale()) > 1e-3 or max(abs(x) for x in o.matrix_world.to_euler()) > 1e-3: bad.append(o.name + ' scaled or rotated')
            if (o.parent.name if o.parent else None) != (root if name.startswith('wpn') and o.name != root else None): bad.append(o.name + ' parent')
            if o.type != 'MESH': continue
            me = o.data; tot += tris(o)
            if not me.uv_layers: bad.append(o.name + ' no UV')
            if len(me.color_attributes) != 1: bad.append(o.name + ' colours %s' % [c.name for c in me.color_attributes])
            else:
                ca = me.color_attributes[0]; c = np.empty(len(ca.data) * 4, np.float32); ca.data.foreach_get('color', c); c = c.reshape(-1, 4)[:, :3]
                if np.abs(c - c[:, :1]).max() > .004: bad.append(o.name + ' colour not grey')
                log('VERIFY', name, o.name, 'AO %s mean %.3f min %.3f max %.3f' % (ca.domain, c.mean(), c.min(), c.max()))
            for m in me.materials:
                if m.name not in MATDEF: bad.append('material ' + m.name)
            cn = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get('vector', cn); l = np.linalg.norm(cn.reshape(-1, 3), axis=1)
            if np.abs(l - 1).max() > .02: bad.append('%s bad normals %d' % (o.name, int((np.abs(l - 1) > .02).sum())))
            bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.faces.ensure_lookup_table(); bm.faces.index_update(); seen = set(); inv = 0; op = 0; nis = 0
            for f in bm.faces:
                if f.index in seen: continue
                st, isl = [f], []; seen.add(f.index)
                while st:
                    g = st.pop(); isl.append(g)
                    for e in g.edges:
                        for h in e.link_faces:
                            if h.index not in seen: seen.add(h.index); st.append(h)
                nis += 1
                if all(len(e.link_faces) == 2 for g in isl for e in g.edges):
                    c0 = isl[0].calc_center_median(); vol = 0.0
                    for g in isl:
                        vs = [v.co - c0 for v in g.verts]
                        for i in range(1, len(vs) - 1): vol += vs[0].dot(vs[i].cross(vs[i + 1]))
                    if vol < 0: inv += 1; (bad.append('%s inside-out: %d faces, %s at %s' % (o.name, len(isl), me.materials[isl[0].material_index].name, [round(x, 3) for x in o.matrix_world @ c0])) if inv < 4 else None)
                else: op += 1
            log('VERIFY', name, o.name, 'islands', nis, 'open', op, 'inside-out', inv); bm.free()
        if not rng_[0] <= tot <= rng_[1]: bad.append('tris %d' % tot)
        log('VERIFY', name, 'tris', tot, 'OK' if not bad else 'PROBLEMS ' + '; '.join(bad[:8]))

# ------------------------------------------------------------------ previews (CPU, few samples: the game keeps the GPU)
def stage(sky='dusk', samples=14):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.render.threads_mode = 'FIXED'; sc.render.threads = int(os.environ.get('THREADS', 6)); sc.cycles.samples = int(os.environ.get('SAMPLES', samples)); sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4; sc.cycles.transparent_max_bounces = 16
    for m in bpy.data.materials:
        n = m.name.split('.')[0]
        if n not in MATDEF or m.get('d'): continue
        m['d'] = 1; nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); o = next(x for x in nt.nodes if x.type == 'OUTPUT_MATERIAL'); L = nt.links.new
        if n not in ('UfoGlow', 'UfoLights'):                                                                # base colour x baked AO, worn metal noise
            vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = 'Col'; tc = nt.nodes.new('ShaderNodeNewGeometry'); nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = float(os.environ.get('NOISE', 1.6)); nz.inputs['Detail'].default_value = 8; L(tc.outputs['Position'], nz.inputs['Vector']); cr = nt.nodes.new('ShaderNodeValToRGB'); e = cr.color_ramp.elements; c = MATDEF[n][0]; e[0].position = .32; e[1].position = .70; e[0].color = (*[x * .62 for x in c], 1); e[1].color = (*[x * 1.5 for x in c], 1); L(nz.outputs[0], cr.inputs[0])
            mx = nt.nodes.new('ShaderNodeMix'); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'; mx.inputs[0].default_value = 1; ci = [i for i in mx.inputs if i.type == 'RGBA']; L(cr.outputs[0], ci[0]); L(vc.outputs[0], ci[1]); L(next(x for x in mx.outputs if x.type == 'RGBA'), b.inputs['Base Color']); b.inputs['Specular IOR Level'].default_value = .5
        if n == 'UfoGlass': b.inputs['Alpha'].default_value = .62
        g = nt.nodes.new('ShaderNodeNewGeometry'); t = nt.nodes.new('ShaderNodeBsdfTransparent'); x = nt.nodes.new('ShaderNodeMixShader'); L(g.outputs['Backfacing'], x.inputs[0]); L(b.outputs[0], x.inputs[1]); L(t.outputs[0], x.inputs[2]); L(x.outputs[0], o.inputs[0])
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear(); N = nt.nodes.new; out = N('ShaderNodeOutputWorld'); bg = N('ShaderNodeBackground'); tc = N('ShaderNodeTexCoord'); sp = N('ShaderNodeSeparateXYZ'); cr = N('ShaderNodeValToRGB'); mr = N('ShaderNodeMapRange'); mr.inputs[1].default_value = -1
    nt.links.new(tc.outputs['Generated'], sp.inputs[0]); nt.links.new(sp.outputs[2], mr.inputs[0]); nt.links.new(mr.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], bg.inputs[0]); nt.links.new(bg.outputs[0], out.inputs[0]); e = cr.color_ramp.elements
    pal = {'dusk': ((.30, .24, .20), (.34, .26, .21), (1.5, .80, .44), (.60, .56, .72), (.12, .18, .36)), 'day': ((.30, .28, .25), (.30, .28, .25), (.80, .84, .90), (.52, .66, .88), (.24, .40, .70)), 'studio': ((.16, .16, .17), (.30, .30, .31), (.62, .63, .66), (.9, .9, .95), (1.6, 1.6, 1.7))}[sky]
    e[0].position = 0; e[0].color = (*pal[0], 1); e[1].position = 1; e[1].color = (*pal[4], 1)
    for p, c in ((.495, pal[1]), (.510, pal[2]), (.64, pal[3])): x = e.new(p); x.color = (*c, 1)
    s = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(s); s.data.energy, s.data.angle = {'dusk': (2.6, .02), 'day': (4.2, .01), 'studio': (3.2, .12)}[sky]; s.data.color = {'dusk': (1, .62, .38), 'day': (1, .95, .87), 'studio': (1, 1, 1)}[sky]; s.rotation_euler = V({'dusk': (.80, .45, -.22), 'day': (.55, .62, -.75), 'studio': (.5, .5, -.8)}[sky]).to_track_quat('-Z', 'Y').to_euler()
    for vt in ('AgX', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
def shot(fn, objs, az, el, target=None, dist=None, lens=50, size=(960, 600)):
    """az 0 looks at the front (-Y), positive moves the camera to +X; el < 0 looks up from below."""
    sc = bpy.context.scene; cs = [o.matrix_world @ V(c) for o in objs if o.type == 'MESH' for c in o.bound_box]; lo, hi = V([min(c[i] for c in cs) for i in range(3)]), V([max(c[i] for c in cs) for i in range(3)]); ctr = V(target) if target else (lo + hi) / 2; cd = bpy.data.cameras.new('c'); cd.lens = lens; cd.clip_start = .01; cd.clip_end = 9000; cam = bpy.data.objects.new('c', cd); sc.collection.objects.link(cam)
    d = V((math.cos(el) * math.sin(az), -math.cos(el) * math.cos(az), math.sin(el))); q = (-d).to_track_quat('-Z', 'Y'); r, u = q @ V((1, 0, 0)), q @ V((0, 1, 0)); th = 18 / lens; tv = th * size[1] / size[0]
    if dist is None: dist = max(max(abs((c - ctr).dot(r)) / th, abs((c - ctr).dot(u)) / tv) + (c - ctr).dot(d) for c in cs) * 1.05
    cam.location = ctr + d * dist; cam.rotation_euler = q.to_euler(); sc.camera = cam; sc.render.resolution_x, sc.render.resolution_y = size; sc.render.filepath = os.path.join(PREV, fn); bpy.ops.render.render(write_still=True); bpy.data.objects.remove(cam); log('rendered', fn)
VIEWS = {'ufo_scout': [('below', 'dusk', -.65, -.42, None, None), ('side', 'dusk', -1.30, .03, None, None), ('top', 'dusk', -.5, .62, None, None)],
         'ufo_mother': [('below', 'dusk', -.5, -.40, None, None), ('far', 'dusk', -.9, -.10, None, None), ('top', 'dusk', -.5, .55, None, None)],
         'wpn_plasma': [('side', 'studio', -PI / 2, .0, None, None), ('held', 'studio', 2.45, .34, None, None), ('front', 'studio', -.95, .20, None, None)]}
JOBS = {}
for n in ('ufo_scout', 'ufo_mother', 'wpn_plasma'):
    if n in globals(): JOBS[n] = globals()[n]
def build(name):
    reset(); RNG = random.Random(name); objs, opt = JOBS[name](); log(name, 'meshes built'); d, rays = opt['ao']; bake_ao(objs, d, rays, eps=opt.get('eps'), floor=opt.get('floor', .12)); report(name, objs); export_fbx(os.path.join(OUT, name + '.fbx'), objs); return objs
def previews(name, objs):
    if os.environ.get('CUSTOM'):                                                                             # tag:sky:az,el,tx,ty,tz,dist[,lens] separated by ;
        for i, c in enumerate(os.environ['CUSTOM'].split(';')):
            tag, sky, v = c.split(':'); v = [float(x) for x in v.split(',')]
            if i == 0: stage(sky)
            shot('%s_%s.png' % (name, tag), objs, v[0], v[1], v[2:5], v[5], v[6] if len(v) > 6 else 42, (960, 600))
        return
    want = os.environ.get('VIEWS'); vs = [v for v in VIEWS[name] if not want or v[0] in want.split(',')]
    for i, (tag, sky, az, el, tg, ds) in enumerate(vs):
        if i == 0: stage(sky)
        shot('%s_%s.png' % (name, tag), objs, az, el, tg, ds, 85 if name == 'wpn_plasma' else 42, (960, 600))
if __name__ == '__main__':
    bad = []
    for name in (ONLY or list(JOBS) + ['verify']):
        try:
            if name in JOBS:
                o = build(name)
                if not os.environ.get('NOSHOT'): previews(name, o)
            elif name == 'verify': verify()
            else: log('unknown', name); bad.append(name)
        except Exception as ex:
            import traceback; traceback.print_exc(); log('FAIL', name, ex); bad.append(name)
    log('DONE', 'fails', bad)
