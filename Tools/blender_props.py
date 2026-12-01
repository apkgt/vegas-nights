# Vegas Nights - street furniture and desert plants for Blender 5.x (headless)
#   Blender -b --factory-startup --disable-autoexec --python blender_props.py -- <out_dir> <preview_dir> [names]
# names: comma separated prop names (palm_fan,bench,...), 'textures' (leaf and bark textures), 'sheets' (contact sheets), 'scene' (beauty shot),
# 'verify' (re-import every FBX and check it). No names = textures + all props + verify + previews.
# 1 unit = 1 m, front = -Y, up = +Z, z = 0 on the ground, origin at the base centre. Materials by name only.
# LODs are extra objects whose names end in _L1 / _L2, parented to their LOD0 part at identity.
import bpy, bmesh, math, os, sys, time, random
import numpy as np
from mathutils import Vector, Matrix, Euler, Quaternion

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = [a for a in argv[2].split(',') if a] if len(argv) > 2 else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time(); PI = math.pi; V = Vector; rad = math.radians
def log(*a): print('[PROP %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x):
    t = clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def lin(a, b, n): return [lerp(a, b, i / (n - 1)) for i in range(n)]
RNG = random.Random(1)
def rnd(a=0.0, b=1.0): return RNG.uniform(a, b)

# ------------------------------------------------------------------ materials
CARDS = {'FrondFan': 'frond_fan.png', 'FrondDate': 'frond_date.png', 'LeafSmall': 'leaf_small.png'}      # alpha tested, two sided
TWO_SIDED = set(CARDS) | {'GrassBlade', 'Flower'}
BASE = {  # name: (linear colour, metallic, roughness, emission, extra); preview values only, the game matches by name
    'Steel': ((.60, .61, .62), 1, .27, 0, ''), 'SteelDark': ((.085, .087, .092), .85, .42, 0, ''), 'Galvanised': ((.44, .46, .48), .9, .46, 0, ''),
    'PaintBlack': ((.011, .011, .012), 0, .34, 0, 'coat'), 'PaintGreen': ((.012, .060, .032), 0, .36, 0, 'coat'), 'PaintRed': ((.42, .012, .010), 0, .34, 0, 'coat'),
    'PaintBlue': ((.010, .045, .22), 0, .34, 0, 'coat'), 'PaintYellow': ((.80, .40, .012), 0, .36, 0, 'coat'), 'PaintWhite': ((.74, .74, .71), 0, .38, 0, 'coat'),
    'PaintOrange': ((.88, .145, .010), 0, .42, 0, ''), 'Concrete': ((.40, .38, .345), 0, .88, 0, 'concrete'), 'Wood': ((.33, .165, .070), 0, .55, 0, 'wood'),
    'WoodDark': ((.095, .045, .022), 0, .5, 0, 'wood'), 'Plastic': ((.36, .37, .38), 0, .45, 0, ''), 'PlasticBlack': ((.016, .016, .017), 0, .48, 0, ''),
    'Rubber': ((.016, .016, .016), 0, .85, 0, ''), 'Glass': ((.60, .70, .68), 0, .02, 0, 'glass'), 'GlassFrost': ((.86, .87, .85), 0, .35, 0, 'frost'),
    'Screen': ((.02, .06, .12), 0, .15, .6, ''), 'LightPanel': ((1, .97, .90), 0, .3, 1.4, ''), 'LampRed': ((.75, .010, .010), 0, .18, .6, ''),
    'LampYellow': ((.85, .36, .008), 0, .18, .6, ''), 'LampGreen': ((.010, .55, .20), 0, .18, .6, ''), 'Reflective': ((.86, .86, .84), .1, .22, .06, ''),
    'Soil': ((.085, .055, .034), 0, .95, 0, ''), 'Bark': ((.25, .20, .15), 0, .9, 0, 'bark'), 'FrondFan': ((.10, .17, .04), 0, .55, 0, 'card'),
    'FrondDate': ((.09, .15, .05), 0, .55, 0, 'card'), 'LeafSmall': ((.07, .13, .03), 0, .5, 0, 'card'), 'GrassBlade': ((.20, .23, .065), 0, .6, 0, 'leaf'),
    'AgaveGreen': ((.125, .205, .150), 0, .5, 0, ''), 'Flower': ((.62, .012, .20), 0, .5, 0, 'leaf'), 'Cardboard': ((.42, .27, .145), 0, .85, 0, ''),
    'BillboardFace': ((.80, .80, .78), 0, .5, 0, '')}
MATS, MAT_ORDER = {}, []
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True); MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit, extra) in BASE.items():
        m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); m.use_nodes = True
        b = m.node_tree.nodes.get('Principled BSDF').inputs
        b['Base Color'].default_value = (*col, 1); b['Metallic'].default_value = metal; b['Roughness'].default_value = rough
        if emit: b['Emission Color'].default_value = (*col, 1); b['Emission Strength'].default_value = emit
        if extra == 'coat': b['Coat Weight'].default_value = .35; b['Coat Roughness'].default_value = .12
        if extra == 'glass': b['Alpha'].default_value = .16
        if extra == 'frost': b['Alpha'].default_value = .80
        m.use_backface_culling = name not in TWO_SIDED
        MATS[name] = m; MAT_ORDER.append(name)
def MI(name): return MAT_ORDER.index(name)

# ------------------------------------------------------------------ bmesh primitives (after Tools/blender_military.py)
LOD = 0
def R(x=0, y=0, z=0): return Euler((x, y, z), 'XYZ').to_matrix().to_4x4()
def T(*p): return Matrix.Translation(V(p[0] if len(p) == 1 else p))
def align(d): return V(d).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
def bm_bevel(bm, w, seg=2, ang=20):
    if LOD: return bm
    bm.normal_update(); es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > rad(ang)]
    if es and w > 0: bmesh.ops.bevel(bm, geom=es, offset=w, segments=seg, affect='EDGES', profile=.5, clamp_overlap=True)
    return bm
def bm_box(sx, sy, sz, bevel=0, seg=1):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bm.transform(Matrix.Diagonal((sx, sy, sz, 1))); return bm_bevel(bm, bevel, seg)
def lodseg(n, lo=5): return n if not LOD else max(min(n, lo), int(round(n * .5)))
def bm_cyl(r0, r1, h, seg=16, caps=True, bevel=0, bseg=2):
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=caps, segments=lodseg(seg), radius1=r0, radius2=r1, depth=h); bm.transform(T(0, 0, h / 2))
    if bevel and not LOD: bmesh.ops.bevel(bm, geom=[e for e in bm.edges if all(abs(v.co.z - e.verts[0].co.z) < 1e-6 for v in e.verts)], offset=bevel, segments=bseg, affect='EDGES', profile=.5)
    return bm
def bm_hull(pts, bevel=0, seg=1):
    bm = bmesh.new()
    for p in pts: bm.verts.new(p)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.convex_hull(bm, input=bm.verts)
    junk = [v for v in bm.verts if not v.link_faces]
    if junk: bmesh.ops.delete(bm, geom=junk, context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=rad(1), verts=bm.verts, edges=bm.edges); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm_bevel(bm, bevel, seg)
def bm_prism(poly, d0, d1, bevel=0, seg=1):
    bm = bmesh.new(); a = [bm.verts.new((p[0], p[1], d0)) for p in poly]; b = [bm.verts.new((p[0], p[1], d1)) for p in poly]; n = len(poly)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm_bevel(bm, bevel, seg)
def bm_rings(rings, cap0=True, cap1=True, fix=True):
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    for i in range(len(vs) - 1):
        for k in range(n): bm.faces.new((vs[i][k], vs[i][(k + 1) % n], vs[i + 1][(k + 1) % n], vs[i + 1][k]))
    for on, r in ((cap0, vs[0]), (cap1, vs[-1])):
        if on: bm.faces.new(r)
    if fix: bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm
def circle(r, n, z=0, ry=None, a0=0): return [V((r * math.cos(a0 + 2 * PI * i / n), (ry or r) * math.sin(a0 + 2 * PI * i / n), z)) for i in range(n)]
def tube_rings(pts, r, seg, a0=0.0):
    pts = [V(p) for p in pts]; n = len(pts); rings = []; up = None
    for i in range(n):
        d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
        if up is None: up = d.orthogonal().normalized()
        up = (up - d * up.dot(d)).normalized(); s = d.cross(up); rr = r[i] if isinstance(r, (list, tuple)) else r
        rings.append([pts[i] + (up * math.cos(a0 + 2 * PI * k / seg) + s * math.sin(a0 + 2 * PI * k / seg)) * rr for k in range(seg)])
    return rings
def bm_tube(pts, r, seg=8, caps=True):
    if LOD: seg = max(3, min(seg, int(round(seg * .6))))
    return bm_rings(tube_rings(pts, r, seg), caps, caps)
def bm_lathe(prof, seg=24, closed=False):
    """Revolve (z, r) points about Z; r=0 collapses to the pole. Outward = right of the profile direction when z rises."""
    seg = lodseg(seg, 6)
    rings = [[V((r * math.cos(2 * PI * k / seg), r * math.sin(2 * PI * k / seg), z)) for k in range(seg)] for z, r in prof]
    if closed: rings.append(rings[0])
    bm = bmesh.new(); vs = []
    for (z, r), ring in zip(list(prof) + ([prof[0]] if closed else []), rings):
        if r < 1e-6: v = bm.verts.new((0, 0, z)); vs.append([v] * seg)
        else: vs.append([bm.verts.new(p) for p in ring])
    if closed: vs[-1] = vs[0]
    for i in range(len(vs) - 1):
        for k in range(seg):
            q = [vs[i][k], vs[i][(k + 1) % seg], vs[i + 1][(k + 1) % seg], vs[i + 1][k]]; u = []
            for v in q:
                if v not in u: u.append(v)
            if len(u) >= 3: bm.faces.new(u)
    bm.normal_update(); return bm
def bm_torus(Rr, r, seg=32, sides=8, arc=2 * PI, a0=0.0):
    full = arc >= 2 * PI - 1e-6; seg = lodseg(seg, 8); sides = lodseg(sides, 4); n = seg if full else seg + 1
    rings = [[V((math.cos(a) * (Rr + r * math.cos(b)), math.sin(a) * (Rr + r * math.cos(b)), r * math.sin(b))) for b in [2 * PI * j / sides for j in range(sides)]] for a in [a0 + arc * i / seg for i in range(n)]]
    if full: rings.append(rings[0])
    return bm_rings(rings, not full, not full)
def rpoly(pts, r, seg=4):
    """2D polygon with rounded corners (r may be a list, one radius per corner)."""
    out = []; n = len(pts); seg = seg if not LOD else max(1, seg // 2)
    for i in range(n):
        p, a, b = V(pts[i]).to_2d(), V(pts[i - 1]).to_2d(), V(pts[(i + 1) % n]).to_2d(); u, w = (a - p).normalized(), (b - p).normalized()
        rr = r[i] if isinstance(r, (list, tuple)) else r; ang = math.acos(clamp(u.dot(w), -1, 1))
        d = min(rr / max(math.tan(ang / 2), 1e-3), (a - p).length * .48, (b - p).length * .48)
        if rr <= 0 or d < 1e-4: out.append((p.x, p.y)); continue
        for k in range(seg + 1):
            t = k / seg; q = (p + u * d) * (1 - t)**2 + p * 2 * t * (1 - t) + (p + w * d) * t * t; out.append((q.x, q.y))
    return out
def rrect(w, h, r, seg=4, c=(0, 0)): return rpoly([(c[0] - w / 2, c[1] - h / 2), (c[0] + w / 2, c[1] - h / 2), (c[0] + w / 2, c[1] + h / 2), (c[0] - w / 2, c[1] + h / 2)], r, seg)
def bez(p0, p1, p2, p3, n):
    out = []
    for i in range(n):
        t = i / (n - 1); out.append(V(p0) * (1 - t)**3 + V(p1) * 3 * t * (1 - t)**2 + V(p2) * 3 * t * t * (1 - t) + V(p3) * t**3)
    return out

AXES = {'X': Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Y': Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Z': Matrix.Identity(4)}
class Kit:
    """Collects parts (world coordinates) into one mesh. Faces whose 'keepuv' flag is 0 get box-projected UVs (1 UV = 1 m) at the end."""
    def __init__(k): k.bm = bmesh.new(); k.bm.loops.layers.uv.new('UVMap'); k.bm.faces.layers.int.new('keepuv')
    @property
    def tris(k): return sum(len(f.verts) - 2 for f in k.bm.faces)
    def add(k, bm, mat=None, M=None, sym=False, keepuv=False):
        if not bm.loops.layers.uv.active: bm.loops.layers.uv.new('UVMap')
        ly = bm.faces.layers.int.get('keepuv') or bm.faces.layers.int.new('keepuv')
        for f in bm.faces:
            if mat: f.material_index = MI(mat)
            if keepuv: f[ly] = 1
        if M is not None:
            bm.transform(M)
            if M.determinant() < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
        for n in range(2 if sym else 1):
            if n: bm.transform(Matrix.Diagonal((-1, 1, 1, 1))); bmesh.ops.reverse_faces(bm, faces=bm.faces)
            me = bpy.data.meshes.new('t'); bm.to_mesh(me); k.bm.from_mesh(me); bpy.data.meshes.remove(me)
        bm.free()
    def box(k, mat, size, pos, bevel=0, rot=None, sym=False, seg=None): k.add(bm_box(*size, bevel, seg or (2 if bevel >= .03 and max(size) > .6 else 1)), mat, T(pos) @ (R(*rot) if rot else Matrix.Identity(4)), sym)
    def cyl(k, mat, p0, p1, r0, r1=None, seg=12, sym=False, bevel=0, caps=True, bseg=2):
        d = V(p1) - V(p0); k.add(bm_cyl(r0, r0 if r1 is None else r1, d.length, seg, caps, bevel, bseg), mat, T(p0) @ align(d), sym)
    def tube(k, mat, pts, r, seg=8, sym=False, caps=True): k.add(bm_tube(pts, r, seg, caps), mat, None, sym)
    def hull(k, mat, pts, bevel=0, sym=False, seg=None): k.add(bm_hull(pts, bevel, seg or (1 if bevel < .016 else 2)), mat, None, sym)
    def prism(k, mat, poly, d0, d1, axis='X', bevel=0, sym=False, seg=None, M=None):
        if axis == 'Y': d0, d1 = -d1, -d0
        k.add(bm_prism(poly, d0, d1, bevel, seg or (1 if bevel < .016 else 2)), mat, (M or Matrix.Identity(4)) @ AXES[axis], sym)
    def lathe(k, mat, prof, M=None, seg=24, closed=False, sym=False): k.add(bm_lathe(prof, seg, closed), mat, M, sym)
    def torus(k, mat, Rr, r, M=None, seg=32, sides=8, arc=2 * PI, a0=0, sym=False): k.add(bm_torus(Rr, r, seg, sides, arc, a0), mat, M, sym)
    def sphere(k, mat, r, pos, scale=(1, 1, 1), u=16, v=10, sym=False):
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=lodseg(u, 6), v_segments=lodseg(v, 4), radius=r); k.add(bm, mat, T(pos) @ Matrix.Diagonal((*scale, 1)), sym)
    def bolts(k, mat, pts, n, r=.012, h=.008, seg=6, sym=False):
        if LOD: return
        for p in pts:
            bm = bm_cyl(r, r * .85, h, seg); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -.9], context='FACES'); k.add(bm, mat, T(p) @ align(n), sym)
    def quad(k, mat, pts, uv=((0, 0), (1, 0), (1, 1), (0, 1)), nrm=None):
        """Single face with 0..1 UVs (screens, ad panels, billboard faces); pts counter-clockwise seen from the front."""
        bm = bmesh.new(); l = bm.loops.layers.uv.new('UVMap'); f = bm.faces.new([bm.verts.new(p) for p in pts])
        for lp, u in zip(f.loops, uv): lp[l].uv = u
        if nrm is not None:
            f.normal_update()
            if f.normal.dot(V(nrm)) < 0: f.normal_flip()
        k.add(bm, mat, None, keepuv=True)

def box_uv(bm):
    l = bm.loops.layers.uv.active; ly = bm.faces.layers.int.get('keepuv')
    for f in bm.faces:
        if ly and f[ly]: continue
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]) + (.001 if i == 2 else 0))
        for lp in f.loops:
            c = lp.vert.co
            lp[l].uv = (c.y * (1 if n.x > 0 else -1), c.z) if ax == 0 else (c.x * (-1 if n.y > 0 else 1), c.z) if ax == 1 else (c.x, c.y * (1 if n.z > 0 else -1))
def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me; me.name = ob.name
    if old.users == 0: bpy.data.meshes.remove(old)
def prune(ob):
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]; mp = {o: n for n, o in enumerate(used)}
    idx = [mp[p.material_index] for p in me.polygons]; me.materials.clear()
    for m in keep: me.materials.append(m)
    for p, i in zip(me.polygons, idx): p.material_index = i
def finish(k, name, pivot=(0, 0, 0), parent=None, sharp=33, wn=True):
    """Kit -> object with its origin at pivot (world), sharp edges by angle and area-weighted normals."""
    bm = k.bm; bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges); bm.normal_update(); box_uv(bm); bm.transform(T(-V(pivot)))
    ly = bm.faces.layers.int.get('keepuv'); bm.faces.layers.int.remove(ly)
    for f in bm.faces: f.smooth = True
    ob = new_obj(name, bm); ob.data.set_sharp_from_angle(angle=rad(sharp))
    if wn:
        m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob)
    prune(ob); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = V(pivot) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return ob
def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e); e.empty_display_size = .2; e.location = V(loc)
    if parent: e.parent = parent; e.location = V(loc) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return e
def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')

# ------------------------------------------------------------------ textures (numpy; arrays are y-up, sRGB 0..1)
def save_png(path, a):
    import zlib, struct
    a = (np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)[::-1]; h, w, c = a.shape
    d = a.reshape(h, w * c); s = d.copy(); s[:, c:] = d[:, c:] - d[:, :-c]
    raw = np.concatenate([np.ones((h, 1), np.uint8), s], 1).tobytes()
    def ch(t, b): return struct.pack('>I', len(b)) + t + b + struct.pack('>I', zlib.crc32(t + b) & 0xffffffff)
    with open(path, 'wb') as f: f.write(b'\x89PNG\r\n\x1a\n' + ch(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, {1: 0, 3: 2, 4: 6}[c], 0, 0, 0)) + ch(b'IDAT', zlib.compress(raw, 7)) + ch(b'IEND', b''))
    log('saved', os.path.basename(path), os.path.getsize(path))
def mix(a, b, t): t = np.asarray(t)[..., None] if np.ndim(t) else t; return a * (1 - t) + b * t
def ss_np(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def C3(*c): return np.array(c, np.float32)
def noise(n, fx, fy, rs, beta=1.0):
    """Tileable n x n noise, mean 0, deviation 1; fx, fy = typical number of features across the tile."""
    w = rs.standard_normal((n, n)); f = np.fft.fft2(w); ky = np.fft.fftfreq(n, 1 / n)[:, None]; kx = np.fft.fftfreq(n, 1 / n)[None, :]
    r = np.sqrt((kx / fx)**2 + (ky / fy)**2); g = np.exp(-r * r) if beta == 0 else 1 / (1 + r**2)**(beta + .5); g[0, 0] = 0
    o = np.real(np.fft.ifft2(f * g)); return ((o - o.mean()) / o.std()).astype(np.float32)
def down(rgb, a, ss):
    h, w = a.shape; p = (rgb * a[..., None]).reshape(h // ss, ss, w // ss, ss, 3).mean((1, 3)); q = a.reshape(h // ss, ss, w // ss, ss).mean((1, 3))
    return p / np.maximum(q, 1e-4)[..., None], q
def bleed(rgb, a):
    """Push-pull fill: leaf colours continue under the transparent pixels, so mip levels keep clean edges."""
    w = np.clip(a * 1.2, 0, 1); lv = [(rgb * w[..., None], w)]
    while lv[-1][1].shape[0] > 1:
        p, q = lv[-1]; h = q.shape[0] // 2; lv.append((p.reshape(h, 2, h, 2, 3).mean((1, 3)), q.reshape(h, 2, h, 2).mean((1, 3))))
    p, q = lv[-1]; fill = p / max(float(q[0, 0]), 1e-4)
    for p, q in reversed(lv[:-1]):
        up = np.repeat(np.repeat(fill, 2, 0), 2, 1)
        if up.shape[0] >= 8: up = (up + np.roll(up, 1, 0) + np.roll(up, -1, 0) + np.roll(up, 1, 1) + np.roll(up, -1, 1)) / 5
        qq = np.clip(q * 4, 0, 1)[..., None]; fill = (p / np.maximum(q, 1e-4)[..., None]) * qq + up * (1 - qq)
    return np.concatenate([fill, np.clip(a, 0, 1)[..., None]], -1)

class Canvas:
    """Supersampled RGBA painter. Coordinates are in metres: pixel = origin + metres * scale (per axis)."""
    def __init__(c, n, ss): c.n, c.ss, c.N = n, ss, n * ss; c.rgb = np.zeros((c.N, c.N, 3), np.float32); c.a = np.zeros((c.N, c.N), np.float32); c.view(0, 0, 1, 1)
    def view(c, u0, v0, sx, sy): c.u0, c.v0, c.sx, c.sy = u0 * c.N, v0 * c.N, sx * c.N, sy * c.N; c.clip = (0, 0, c.N, c.N)
    def window(c, u0, v0, u1, v1): c.clip = tuple(int(round(x * c.N)) for x in (u0, v0, u1, v1))
    def box(c, x0, y0, x1, y1):
        i0 = max(c.clip[0], int(c.u0 + x0 * c.sx)); i1 = min(c.clip[2], int(c.u0 + x1 * c.sx) + 2); j0 = max(c.clip[1], int(c.v0 + y0 * c.sy)); j1 = min(c.clip[3], int(c.v0 + y1 * c.sy) + 2)
        if i1 <= i0 or j1 <= j0: return None
        X = (np.arange(i0, i1, dtype=np.float32) + .5 - c.u0) / c.sx; Y = (np.arange(j0, j1, dtype=np.float32) + .5 - c.v0) / c.sy
        return (slice(j0, j1), slice(i0, i1)), X[None, :], Y[:, None]
    def leaf(c, p, ang, L, w, col, bend=0.0, shape='lance', vein=.10, fold=.16, tip=None, tipk=0.0, rs=None, edge=.0):
        """One leaf blade from p along ang (radians) with a quadratic bend (metres sideways at the tip)."""
        dx, dy = math.cos(ang), math.sin(ang); pts = [(p[0] + dx * L * t - dy * bend * t * t, p[1] + dy * L * t + dx * bend * t * t) for t in (0, .25, .5, .75, 1)]
        g = c.box(min(q[0] for q in pts) - w, min(q[1] for q in pts) - w, max(q[0] for q in pts) + w, max(q[1] for q in pts) + w)
        if g is None: return
        sl, X, Y = g; X = X - p[0]; Y = Y - p[1]; a = X * dx + Y * dy; b = Y * dx - X * dy; t = a / L
        b = b - bend * t * t; tc = np.clip(t, 0, 1)
        if shape == 'lance': h = np.power(1 - tc, .62) * np.minimum(1, .40 + tc * 5.0)
        elif shape == 'ovate': h = 1.62 * np.power(tc, .55) * np.power(1 - tc, .62)
        elif shape == 'round': h = np.sqrt(np.clip(1 - (2 * tc - 1)**2, 0, 1))
        elif shape == 'linear': h = np.minimum(1, (1 - tc) * 3.2) * np.minimum(1, .55 + tc * 4)
        elif shape == 'strap': h = np.minimum(1, (1 - tc) * 3.0) * np.minimum(1, .16 + tc * 2.6)
        else: h = 1 - tc * .55
        h = h * w; m = (t > 0) & (t < 1) & (np.abs(b) < h); s = np.clip(b / np.maximum(h, 1e-6), -1, 1)
        shade = 1 + fold * np.where(s > 0, 1.0, -1.0) * np.clip(np.abs(s) * 6, 0, 1) - edge * np.abs(s)**4
        k = np.broadcast_to(col, s.shape + (3,)) * shade[..., None]
        if vein: k = mix(k, np.clip(np.broadcast_to(col * 1.55 + .06, k.shape), 0, 1), np.clip(1 - np.abs(s) / vein, 0, 1) * .55)
        if tip is not None and tipk > 0: k = mix(k, np.broadcast_to(tip, k.shape), ss_np(1 - tipk, 1, tc) * .9)
        c.rgb[sl][m] = k[m]; c.a[sl][m] = 1
    def stroke(c, pts, w0, w1, col, fold=.2, col1=None):
        """Tapered line through points (stems, petioles, threads)."""
        n = len(pts)
        for i in range(n - 1):
            (x0, y0), (x1, y1) = pts[i], pts[i + 1]; L = math.hypot(x1 - x0, y1 - y0) + 1e-9; dx, dy = (x1 - x0) / L, (y1 - y0) / L; wa, wb = lerp(w0, w1, i / (n - 1)), lerp(w0, w1, (i + 1) / (n - 1)); wm = max(wa, wb) * 1.5
            g = c.box(min(x0, x1) - wm, min(y0, y1) - wm, max(x0, x1) + wm, max(y0, y1) + wm)
            if g is None: continue
            sl, X, Y = g; X = X - x0; Y = Y - y0; a = np.clip((X * dx + Y * dy) / L, 0, 1); ex = X - a * L * dx; ey = Y - a * L * dy; d = np.hypot(ex, ey); b = Y * dx - X * dy
            h = wa + (wb - wa) * a; m = d < h; s = np.clip(b / np.maximum(h, 1e-6), -1, 1)
            cc = col if col1 is None else col * (1 - i / (n - 1)) + col1 * (i / (n - 1)); k = np.broadcast_to(cc, s.shape + (3,)) * (1 + fold * s - fold * .5 * s * s)[..., None]
            c.rgb[sl][m] = k[m]; c.a[sl][m] = 1
    def out(c, path, sharpen=1.0):
        rgb, a = down(c.rgb, c.a, c.ss)
        if sharpen != 1: a = np.clip((a - .5) * sharpen + .5, 0, 1)
        save_png(path, bleed(rgb, a))

FAN = dict(cx=.5, cy=.500, R=.488, th=rad(126), side=.25)                   # green leaf: centre, radius, half angle, shortening at the sides
FAN_DEAD = (.0, .008, 1.0, .232); FAN_STALK = (.242, .262)                  # dead hanging leaf (u0, v0, u1, v1) and petiole strip (v0, v1)
def tex_frond_fan():
    rs = np.random.RandomState(7); c = Canvas(1024, 3); N = c.N; nseg = 46
    j0 = int(.262 * N); u = (np.arange(N, dtype=np.float32) + .5) / N; v = ((np.arange(j0, N, dtype=np.float32) + .5) / N)[:, None]; dx = u[None, :] - FAN['cx']; dy = v - FAN['cy']
    r = np.hypot(dx, dy) / FAN['R']; th = np.arctan2(dx, dy); tm = FAN['th']
    wav = sum(a * np.sin(f * th + p) for a, f, p in ((.030, 7, .4), (.024, 13, 2.0), (.018, 23, 4.1))); th2 = th + wav * np.maximum(0, r - .42)**1.5 * 1.1
    t = (th2 + tm) / (2 * tm) * nseg; i = np.clip(np.floor(t).astype(np.int32), 0, nseg - 1); s = 2 * (t - i) - 1
    ci = (np.arange(nseg) + .5) / nseg * 2 - 1
    Li = (1 - FAN['side'] * np.abs(ci)**2.2) * rs.uniform(.93, 1.0, nseg); rd = Li * rs.uniform(.50, .60, nseg); dry = rs.uniform(0, 1, nseg)**2; hue = rs.uniform(-1, 1, nseg)
    L, D = Li[i], rd[i]; q = np.clip((r - D) / (L - D), 0, 1); h = np.where(r < D, 1.0, D / np.maximum(r, 1e-3) * (1 - q**1.5) * .96 + .02 * (1 - q))
    m = (np.abs(s) < h) & (r < L) & (t > 0) & (t < nseg); sl = np.clip(s / np.maximum(h, 1e-3), -1, 1)
    base = C3(.318, .400, .150); lite = C3(.480, .548, .250); dark = C3(.165, .228, .080)
    fib = rs.uniform(-1, 1, nseg * 26)[np.clip((t * 26).astype(np.int32), 0, nseg * 26 - 1)] * .055; blot = noise(N, 9, 9, rs)[j0:] * .035
    f = .54 + .22 * np.where(sl > 0, 1, -1) * np.clip(np.abs(sl) * 4, 0, 1) + fib + blot + hue[i] * .07
    col = mix(mix(np.broadcast_to(dark, r.shape + (3,)), np.broadcast_to(base, r.shape + (3,)), np.clip(f * 2, 0, 1)), np.broadcast_to(lite, r.shape + (3,)), np.clip(f * 2 - 1, 0, 1))
    col = mix(col, np.broadcast_to(C3(.56, .60, .29), col.shape), np.clip(1 - np.abs(sl) / .13, 0, 1) * .55)                              # ribs
    col = mix(col, np.broadcast_to(dark * .75, col.shape), np.clip((np.abs(sl) - .86) / .14, 0, 1) * .6 * (r < D + .02))                    # pleat valleys
    col = mix(col, np.broadcast_to(C3(.56, .57, .26), col.shape), ss_np(.30, .02, r) * .55)
    tipk = ss_np(.62, 1.0, q) * (.25 + .75 * dry[i]); col = mix(col, np.broadcast_to(C3(.58, .50, .27), col.shape), tipk)
    col = mix(col, np.broadcast_to(C3(.40, .29, .15), col.shape), ss_np(.86, 1.0, q) * .8 * dry[i])
    c.rgb[j0:][m] = col[m]; c.a[j0:][m] = 1
    c.view(FAN['cx'], FAN['cy'], FAN['R'], FAN['R'])
    for k in range(30):                                                                                                              # loose threads between the segments
        a = rs.uniform(-.95, .95) * tm; r0 = rs.uniform(.54, .64) * (1 - FAN['side'] * abs(a / tm)**2.2); ln = rs.uniform(.10, .24); da = rs.uniform(-.07, .07); ph = rs.uniform(0, 6); p = [(math.sin(a + da * x + .018 * math.sin(x * 4 + ph)) * (r0 + ln * x), math.cos(a + da * x + .018 * math.sin(x * 4 + ph)) * (r0 + ln * x)) for x in lin(0, 1, 16)]
        c.stroke(p, .0024, .0015, C3(.60, .56, .36), .1)
    c.leaf((0, -.05), PI / 2, .16, .030, C3(.55, .52, .27), 0, 'ovate', 0, .12)                                                       # hastula
    # petiole strip: thorn-brown margins, green centre
    g0, g1 = int(FAN_STALK[0] * N), int(FAN_STALK[1] * N); yy = np.linspace(-1, 1, g1 - g0)[:, None]; xx = u[None, :]; nb = rs.uniform(-.04, .04, (1, N))
    st = mix(np.broadcast_to(C3(.40, .43, .19), (g1 - g0, N, 3)), np.broadcast_to(C3(.52, .55, .27), (g1 - g0, N, 3)), np.broadcast_to(np.clip(1 - np.abs(yy + .15) * 1.7, 0, 1), (g1 - g0, N)))
    st = mix(st, np.broadcast_to(C3(.47, .30, .13), st.shape), np.clip(np.broadcast_to(np.abs(yy) - .62, (g1 - g0, N)) * 3, 0, 1)); st = mix(st, np.broadcast_to(C3(.46, .33, .17), st.shape), np.broadcast_to(ss_np(.35, 0, xx), (g1 - g0, N)) * .7) + nb[..., None]
    c.rgb[g0:g1] = st; c.a[g0:g1] = 1
    # dead leaf hanging along +u (petiole at u = 0), 1.35 m long
    u0, v0, u1, v1 = FAN_DEAD; c.view(0, (v0 + v1) / 2, 1 / 1.35, 1 / 1.35); c.window(u0, v0, u1, v1); hw = (v1 - v0) / 2 * 1.35
    cols = [C3(.60, .49, .32), C3(.52, .41, .26), C3(.44, .33, .205), C3(.36, .265, .165), C3(.66, .56, .39)]
    order = list(range(52)); rs.shuffle(order)
    for k in order:
        f = (k + .5) / 52 * 2 - 1; L = (.98 - .30 * abs(f)**1.6) * rs.uniform(.82, 1.0); a0 = f * .30 + rs.uniform(-.05, .05); b = (-f * .06 + rs.uniform(-.05, .05)) * L
        c.leaf((.345 + rs.uniform(-.02, .03), f * .030), a0, L, .0155 * rs.uniform(.7, 1.25), cols[rs.randint(5)] * rs.uniform(.8, 1.08), b - a0 * L * .42, 'strap', .18, .24, C3(.30, .22, .14), .35)
    c.stroke([(0, .004), (.15, 0), (.40, 0)], .019, .011, C3(.50, .37, .22), .35)
    c.out(os.path.join(OUT, 'frond_fan.png'), 1.15)

DATE_LEN, DATE_W = 3.5, .98                                                  # one lane = 3.5 m x 0.98 m
DATE_LANES = ((.52, .99), (.02, .49))                                       # v range of the green frond and of the older, sparser frond
def tex_frond_date():
    rs = np.random.RandomState(11); c = Canvas(1024, 3)
    for ln, (v0, v1) in enumerate(DATE_LANES):
        sy = (v1 - v0) / DATE_W; c.view(0.004, (v0 + v1) / 2, .992 / DATE_LEN, sy); c.window(0, v0, 1, v1); n = (92, 80)[ln]; leaves = []
        for side in (1, -1):
            for k in range(n):
                t = (k + .5 + rs.uniform(-.3, .3)) / n; x = .10 + t * 3.14; e = t
                L = (.10 + .36 * ss_np(0, .22, e)) * (1 - .56 * ss_np(.45, 1.0, e)) * rs.uniform(.90, 1.08); ang = lerp(68, 24, e**.85) + rs.uniform(-6, 6); w = .0138 * rs.uniform(.85, 1.15) * (1 - .30 * ss_np(.6, 1, e))
                if e < .07: L *= .45; w *= .6
                leaves.append((rs.uniform(), side, x, L, rad(ang), w))
        leaves.sort()
        for z, side, x, L, ang, w in leaves:
            g = rs.uniform(); col = mix(C3(.275, .350, .180), C3(.405, .465, .270), g) if ln == 0 else mix(C3(.320, .360, .175), C3(.470, .475, .280), g)
            col = col * (.82 + .25 * z); tipk = rs.uniform(.05, .22) if ln == 0 else rs.uniform(.1, .6)
            c.leaf((x, side * .010), side * ang, L, w, col, -side * L * rs.uniform(-.02, .14), 'linear', .16, .20 * side, C3(.50, .43, .23), tipk)
        pts = [(lerp(0, 3.24, t), 0) for t in lin(0, 1, 24)]
        c.stroke(pts, .026, .0045, C3(.50, .46, .22) if ln == 0 else C3(.54, .45, .24), .16, C3(.34, .40, .18) if ln == 0 else C3(.46, .44, .23))
    c.out(os.path.join(OUT, 'frond_date.png'), 1.25)

def tex_bark():
    """1 m x 1 m tileable palm bark: closely set ring scars, vertical fissures and fibres."""
    n = 1024; rs = np.random.RandomState(3); y, x = np.mgrid[0:n, 0:n].astype(np.float32) / n
    warp = noise(n, 3, 2, rs) * .010 + noise(n, 9, 5, rs) * .0035; nr = 17; yy = (y + warp) * nr; row = np.floor(yy).astype(int) % nr; fr = yy - np.floor(yy)
    rowh = rs.uniform(-1, 1, nr)[row]
    ring = np.where(fr < .82, (fr / .82)**1.6, 1 - (fr - .82) / .18)                                                                 # each ring swells upwards, then a tight step
    fibre = noise(n, 150, 7, rs, .6); crack = np.clip((noise(n, 58, 4.0, rs, 1.1) - 1.15) * 2.2, 0, 1); crack2 = np.clip((noise(n, 120, 8, rs, .9) - 1.1) * 1.6, 0, 1)
    grain = noise(n, 90, 70, rs, .5); big = noise(n, 3, 3, rs)
    h = ring * .62 + fibre * .055 - crack * .55 - crack2 * .28 + grain * .03 + big * .03 + rowh * .05
    groove = np.clip(1 - np.abs(fr - .97) / .07, 0, 1) + np.clip(1 - np.abs(fr + .03) / .07, 0, 1)
    k = np.clip(.52 + .10 * fibre + .10 * grain * .6 + .045 * big + .16 * (ring - .5) + .05 * rowh, 0, 1)
    col = mix(mix(np.broadcast_to(C3(.30, .255, .21), (n, n, 3)), np.broadcast_to(C3(.50, .445, .385), (n, n, 3)), np.clip(k * 1.7, 0, 1)), np.broadcast_to(C3(.65, .60, .53), (n, n, 3)), np.clip(k * 1.7 - .95, 0, 1))
    col = mix(col, np.broadcast_to(C3(.150, .115, .090), (n, n, 3)), np.clip(groove * .48 + crack * .62 + crack2 * .40, 0, 1) * .92)
    save_png(os.path.join(OUT, 'bark_palm.png'), col)
    g = h * 17.0; dx = (np.roll(g, -1, 1) - np.roll(g, 1, 1)) / 2; dy = (np.roll(g, -1, 0) - np.roll(g, 1, 0)) / 2
    nm = np.stack([-dx * .42, -dy * .42, np.ones_like(h)], -1); nm /= np.linalg.norm(nm, axis=-1, keepdims=True)
    save_png(os.path.join(OUT, 'bark_palm_n.png'), nm * .5 + .5)

SMALL = {'box': (0, .5), 'oleander': (.5, .5), 'mesquite': (0, 0), 'shrub': (.5, 0)}     # leaf_small.png quadrants (lower-left corner, 0.5 wide)
def tex_leaf_small():
    rs = np.random.RandomState(21); c = Canvas(1024, 3)
    def quad(name, w): u, v = SMALL[name]; c.view(u + .25, v + .020, .478 / w, .478 / w); c.window(u + .006, v + .006, u + .494, v + .494); c.half = w / 2
    def fit(a, L, leaf): return min(L, (c.half - leaf) / max(abs(math.cos(a)), .05), (2 * c.half - leaf) / max(math.sin(a), .05))
    def ok(q, a, L): return abs(q[0] + math.cos(a) * L) < c.half * .99 and -.004 < q[1] + math.sin(a) * L < c.half * 2 * .985
    def pick(*cs):
        t = rs.uniform() * (len(cs) - 1); i = int(t); return mix(cs[i], cs[min(i + 1, len(cs) - 1)], t - i) * rs.uniform(.86, 1.10)
    # boxwood: dense rounded leaves on several twigs, 0.30 m card; its lower middle is fully opaque (CORE_UV) and also covers the cores of shrubs
    quad('box', .30); leaves = []
    sl, X, Y = c.box(-.062, .004, .062, .126); m = (np.abs(X) < .060) & (Y > .006) & (Y < .124) & (X**2 + (Y - .062)**2 < .0052); c.rgb[sl] = np.where(m[..., None], C3(.085, .125, .045), c.rgb[sl]); c.a[sl] = np.where(m, 1, c.a[sl])
    for k in range(11):
        a = rad(lerp(22, 158, k / 10)) + rs.uniform(-.08, .08); L = fit(a, rs.uniform(.19, .285), .022); p = [(math.cos(a) * L * t + .02 * math.sin(3 * t + k), math.sin(a) * L * t) for t in lin(0, 1, 8)]; c.stroke(p, .0022, .0012, C3(.34, .30, .17))
        for j in range(1, 15):
            t = j / 14; q = (math.cos(a) * L * t + .02 * math.sin(3 * t + k), math.sin(a) * L * t)
            for sd in (1, -1): leaves.append((t + rs.uniform(0, .5), q, a + sd * rad(rs.uniform(30, 75)), rs.uniform(.023, .036)))
    leaves.sort(key=lambda l: l[0])
    for z, q, a, L in [l for l in leaves if ok(l[1], l[2], l[3])]: c.leaf(q, a, L, L * .33, pick(C3(.165, .245, .085), C3(.260, .360, .125), C3(.39, .48, .19)) * (.66 + .40 * min(1, z)), rs.uniform(-.003, .003), 'ovate', .10, .13, edge=.12)
    # oleander: long lance leaves in whorls, 0.62 m card
    quad('oleander', .62); leaves = []
    for k in range(6):
        a = rad(lerp(38, 142, k / 5)) + rs.uniform(-.06, .06); L = fit(a, rs.uniform(.36, .50), .09); p = [(math.cos(a) * L * t * .8, math.sin(a) * L * t + .02 * t) for t in lin(0, 1, 8)]; c.stroke(p, .0050, .0026, C3(.40, .40, .22))
        for j in range(1, 9):
            q = p[min(7, j - 1 if j < 8 else 7)]
            for sd in (1, -1, .25): leaves.append((j / 8 + rs.uniform(0, .4), q, a + sd * rad(rs.uniform(24, 52)), rs.uniform(.11, .165)))
    leaves.sort(key=lambda l: l[0])
    for z, q, a, L in [l for l in leaves if ok(l[1], l[2], l[3])]: c.leaf(q, a, L, L * .088, pick(C3(.200, .285, .130), C3(.290, .385, .180), C3(.400, .470, .240)) * (.72 + .30 * min(1, z)), rs.uniform(-.02, .02), 'ovate', .16, .15)
    # mesquite: bipinnate feathery sprays, 0.60 m card
    quad('mesquite', .60)
    for k in range(10):
        a = rad(lerp(12, 168, k / 9)) + rs.uniform(-.10, .10); bd = rs.uniform(-.06, .06); L = fit(a, rs.uniform(.34, .52), .05); p = [(math.cos(a) * L * t - math.sin(a) * bd * t * t, math.sin(a) * L * t + math.cos(a) * bd * t * t) for t in lin(0, 1, 12)]; c.stroke(p, .0032, .0014, C3(.36, .31, .18))
        for j in range(2, 12):
            q = p[j]
            for sd in (1, -1):
                if rs.uniform() < .18: continue
                pa = a + sd * rad(rs.uniform(30, 64)); pl = rs.uniform(.060, .098)
                if not ok(q, pa, pl + .02): continue
                col = pick(C3(.240, .290, .140), C3(.340, .400, .205), C3(.450, .485, .270))
                for i in range(10):
                    tt = (i + 1) / 10; qq = (q[0] + math.cos(pa) * pl * tt, q[1] + math.sin(pa) * pl * tt)
                    for s2 in (1, -1): c.leaf(qq, pa + s2 * rad(58), rs.uniform(.018, .026), .0034, col * rs.uniform(.85, 1.1), 0, 'round', 0, .12)
    # desert shrub / bougainvillea: ovate leaves on arching twigs, 0.36 m card
    quad('shrub', .36); leaves = []
    for k in range(12):
        a = rad(lerp(14, 166, k / 11)) + rs.uniform(-.10, .10); bd = rs.uniform(-.03, .03); L = fit(a, rs.uniform(.21, .33), .035); p = [(math.cos(a) * L * t - math.sin(a) * bd * t * t, math.sin(a) * L * t + math.cos(a) * bd * t * t) for t in lin(0, 1, 9)]; c.stroke(p, .0026, .0013, C3(.40, .32, .20))
        for j in range(1, 9):
            for sd in (1, -1): leaves.append((j / 8 + rs.uniform(0, .5), p[j], a + sd * rad(rs.uniform(25, 85)), rs.uniform(.032, .052)))
    leaves.sort(key=lambda l: l[0])
    for z, q, a, L in [l for l in leaves if ok(l[1], l[2], l[3])]: c.leaf(q, a, L, L * .30, pick(C3(.185, .265, .105), C3(.270, .365, .150), C3(.380, .450, .210)) * (.64 + .38 * min(1, z)), rs.uniform(-.006, .006), 'ovate', .10, .14)
    c.out(os.path.join(OUT, 'leaf_small.png'), 1.2)
def build_textures(): tex_frond_fan(); tex_frond_date(); tex_bark(); tex_leaf_small()
if ONLY and ONLY == ['textures']: build_textures(); log('DONE'); sys.exit(0)

# ------------------------------------------------------------------ foliage
class Tree(Kit):
    """Kit plus cards and swept tubes with their own UVs; foliage vertices carry a bent normal in the 'cn' layer (zero = automatic)."""
    def __init__(k):
        super().__init__(); k.uv = k.bm.loops.layers.uv.active; k.keep = k.bm.faces.layers.int.get('keepuv'); k.cn = k.bm.verts.layers.float_vector.new('cn')
    def face(k, vs, uvs, mat, n=None):
        try: f = k.bm.faces.new(vs)
        except ValueError: return None
        f.material_index = MI(mat); f[k.keep] = 1; f.smooth = True
        for lp, u in zip(f.loops, uvs): lp[k.uv].uv = u
        if n is not None:
            f.normal_update()
            if f.normal.dot(n) < 0: f.normal_flip()
        return f
    def vert(k, p, n=None):
        v = k.bm.verts.new(p)
        if n is not None: v[k.cn] = V(n).normalized()
        return v
    def grid(k, mat, P, UV, N):
        """P, UV, N: rows x cols of points, uvs and bent normals -> quads."""
        vs = [[k.vert(p, n) for p, n in zip(a, b)] for a, b in zip(P, N)]
        for i in range(len(P) - 1):
            for j in range(len(P[0]) - 1):
                n = (N[i][j] + N[i][j + 1] + N[i + 1][j] + N[i + 1][j + 1])
                k.face((vs[i][j], vs[i][j + 1], vs[i + 1][j + 1], vs[i + 1][j]), (UV[i][j], UV[i][j + 1], UV[i + 1][j + 1], UV[i + 1][j]), mat, n)
    def sweep(k, mat, pts, r, seg, urep=1.0, v0=0.0, vscale=1.0, shear=0.0, cap=True, uvfix=None, rfn=None, bent=None):
        """Tube with cylindrical UVs (u = turns * urep, v = metres). uvfix(u, t) -> uv overrides; rfn(i, kk) scales the radius; bent(p) -> normal."""
        pts = [V(p) for p in pts]; rings = tube_rings(pts, r, seg); s = [0.0]
        for a, b in zip(pts, pts[1:]): s.append(s[-1] + (b - a).length)
        if rfn: rings = [[pts[i] + (p - pts[i]) * rfn(i, j) for j, p in enumerate(ring)] for i, ring in enumerate(rings)]
        vs = [[k.vert(p, bent(p) if bent else None) for p in ring] for ring in rings]
        for i in range(len(pts) - 1):
            for j in range(seg):
                jj = (j + 1) % seg; a, b = s[i] * vscale + v0, s[i + 1] * vscale + v0; u0, u1 = j / seg * urep, (j + 1) / seg * urep
                uv = ((u0 + a * shear, a), (u1 + a * shear, a), (u1 + b * shear, b), (u0 + b * shear, b))
                if uvfix: uv = (uvfix(j / seg, s[i] / s[-1]), uvfix((j + 1) / seg, s[i] / s[-1]), uvfix((j + 1) / seg, s[i + 1] / s[-1]), uvfix(j / seg, s[i + 1] / s[-1]))
                f = k.face((vs[i][j], vs[i][jj], vs[i + 1][jj], vs[i + 1][j]), uv, mat); f.normal_update()
                if f.normal.dot(f.calc_center_median() - (pts[i] + pts[i + 1]) / 2) < 0: f.normal_flip()
        if cap:
            for ring, c, d in ((vs[-1], pts[-1], pts[-1] - pts[-2]),):
                f = k.face(ring, [(.5 + (v.co.x - c.x), .5 + (v.co.y - c.y)) for v in ring], mat, d)
        return vs
def finish_tree(k, name, parent=None, sharp=48, pivot=(0, 0, 0)):
    bm = k.bm; bm.normal_update(); box_uv(bm); bm.transform(T(-V(pivot))); bm.faces.layers.int.remove(bm.faces.layers.int.get('keepuv'))
    for f in bm.faces: f.smooth = True
    ob = new_obj(name, bm); me = ob.data; me.set_sharp_from_angle(angle=rad(sharp))
    cn = np.zeros(len(me.vertices) * 3, np.float32); me.attributes['cn'].data.foreach_get('vector', cn); me.attributes.remove(me.attributes['cn']); cn = cn.reshape(-1, 3)
    li = np.zeros(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', li); auto = np.zeros(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get('vector', auto); auto = auto.reshape(-1, 3)
    n = cn[li]; z = np.abs(n).sum(1) < 1e-6; n[z] = auto[z]; me.normals_split_custom_set([tuple(float(c) for c in v) for v in n])
    prune(ob); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = (0, 0, 0)
    bpy.context.view_layer.update(); return ob
def bent(p, c, base, kout=.75, kbase=.40, up=.18):
    d = V(p) - V(c); return (d.normalized() * kout + V(base) * kbase + V((0, 0, up))).normalized() if d.length > 1e-5 else V((0, 0, 1))

# ------------------------------------------------------------------ Mexican fan palm
FAN_H = 14.0
def fan_path(z): t = z / FAN_H; return V((.50 * t**1.7 + .07 * math.sin(PI * 1.6 * t), .06 * math.sin(PI * 1.2 * t), z))
def fan_rad(z): return .128 + .030 * (1 - z / FAN_H) + .085 * math.exp(-z / 1.9) + .070 * math.exp(-z / .26) + .028 * math.exp(-((z - FAN_H + .35) / .60)**2)
def fan_leaf(k, rng, base, az, elev, petL, Rl, bendp, nA, rings, drop, fold, curl, roll, pseg, C, lod):
    h = V((math.cos(az), math.sin(az), 0)); pts = [V(base)]; n = 6
    for i in range(n):                                                                                       # petiole: straight at first, sagging outwards
        e = elev - bendp * ((i + .5) / n)**1.4; pts.append(pts[-1] + (h * math.cos(e) + V((0, 0, math.sin(e)))) * (petL / n))
    F = (pts[-1] - pts[-2]).normalized(); S = h.cross(V((0, 0, 1))).normalized(); U = S.cross(F).normalized()
    q = Quaternion(F, roll); S, U = q @ S, q @ U; tm = FAN['th']; H = pts[-1]; wp = rng.uniform(0, 6); wa = rng.uniform(.02, .07)
    if lod < 2 and pseg:
        sub = [pts[0], pts[2], pts[4], pts[6]] if lod else pts; w = [lerp(.034, .013, i / (len(sub) - 1)) for i in range(len(sub))]
        if lod: 
            P = [[p - S * a, p + S * a] for p, a in zip(sub, w)]; m = len(sub) - 1
            k.grid('FrondFan', P, [[(i / m, FAN_STALK[0] + .004), (i / m, FAN_STALK[1] - .004)] for i in range(m + 1)], [[bent(p, C, U)] * 2 for p in sub])
        else:
            k.sweep('FrondFan', sub, w, 3, cap=False, uvfix=lambda u, t: (t, lerp(FAN_STALK[0] + .004, FAN_STALK[1] - .004, u)), bent=lambda p: bent(p, C, U, .6, .4))
    def pos(ph, rho):
        Lf = 1 - FAN['side'] * abs(ph / tm)**2.2; r = rho * Rl * Lf; c = curl * rho; d = F * math.cos(ph) + S * math.sin(ph)
        p = H + d * r; fwd = max(0, math.cos(ph)) * r
        p += U * (fold * abs(math.sin(ph)) * r * (1 - .35 * rho) - math.sin(c) * fwd * .55 * rho + wa * math.sin(3.3 * ph + wp) * r * rho)
        p.z -= drop * Rl * rho**2.4 * (.75 + .25 * abs(math.sin(ph))); return p
    def uv(ph, rho): Lf = (1 - FAN['side'] * abs(ph / tm)**2.2) * rho * FAN['R']; return (FAN['cx'] + math.sin(ph) * Lf, FAN['cy'] + math.cos(ph) * Lf)
    if lod == 2:                                                                                             # two quads folded along the middle
        def at(x, y):
            ph = math.atan2(x, y); rr = math.hypot(x, y); Lf = 1 - FAN['side'] * min(1, abs(ph / tm))**2.2; return pos(clamp(ph, -tm, tm), min(1.25, rr / Lf))
        xs, ys = (-.90, 0, .90), (-.42, .30, .98); P = [[at(x, y) if (x or y >= 0) else at(0, .02) for x in xs] for y in ys]
        k.grid('FrondFan', P, [[(FAN['cx'] + x * FAN['R'], FAN['cy'] + y * FAN['R']) for x in xs] for y in ys], [[bent(p, C, U) for p in r] for r in P]); return
    hv = k.vert(H, bent(H, C, U)); phs = [lerp(-tm, tm, i / nA) for i in range(nA + 1)]; kk = 1 / math.cos(tm / nA); prev = None
    for ri, rho in enumerate(rings):
        cur = [k.vert(pos(ph, rho * (kk if ri == len(rings) - 1 else 1)), bent(pos(ph, rho), C, U)) for ph in phs]
        for i in range(nA):
            u0, u1 = [uv(ph, rho * (kk if ri == len(rings) - 1 else 1)) for ph in phs[i:i + 2]]
            if prev is None: k.face((hv, cur[i], cur[i + 1]), ((FAN['cx'], FAN['cy']), u0, u1), 'FrondFan', U)
            else:
                w0, w1 = [uv(ph, rings[ri - 1]) for ph in phs[i:i + 2]]; k.face((prev[i], prev[i + 1], cur[i + 1], cur[i]), (w0, w1, u1, u0), 'FrondFan', None)
        prev = cur
def fan_skirt(k, rng, base, axis, az, L, w, out, nseg, two, C):
    h = V((math.cos(az), math.sin(az), 0)); s = V((-h.y, h.x, 0)); P, UV, N = [], [], []; u0, v0, u1, v1 = FAN_DEAD; tw = rng.uniform(-.25, .25)
    for i in range(nseg + 1):
        t = i / nseg; p = V(base) + h * (out * (1 - (1 - t)**2.2) + .03) + V((0, 0, .10 * math.sin(PI * min(1, t * 2.4)) - L * t**1.12)); sd = (s + h * tw * t).normalized(); ww = w * (.55 + .45 * min(1, t * 2.2))
        row = [p - sd * ww, p + h * ww * .42, p + sd * ww] if two else [p - sd * ww, p + sd * ww]
        P.append(row); UV.append([(t, v0), (t, (v0 + v1) / 2), (t, v1)] if two else [(t, v0), (t, v1)]); N.append([(h * .9 + sd * x + V((0, 0, .25))).normalized() for x in ((-.5, 0, .5) if two else (-.5, .5))])
    k.grid('FrondFan', P, UV, N)
def palm_fan(lod):
    rng = random.Random(5); k = Tree(); top = fan_path(FAN_H); C = top + V((0, 0, .15))
    if lod == 0:
        zs = [0, .05, .14, .28]; z = .28
        while z < FAN_H - .12: z += .155 + .075 * (zs.__len__() % 2); zs.append(min(z, FAN_H))
        sw = [rng.uniform(-.5, .5) for _ in zs]; seg = 14
        k.sweep('Bark', [fan_path(z) for z in zs], [fan_rad(z) * (1 + (.030 if i % 2 else -.012) + .010 * sw[i]) for i, z in enumerate(zs)], seg, 2, 0, 1, .055, rfn=lambda i, j: 1 + .020 * math.sin(j * 2.4 + i * .23) + .012 * math.sin(j * 5.1 + i * 1.7))
    else:
        zs = [0, .12, .7, 2.2, 4.6, 7, 9.4, 11.8, 14] if lod == 1 else [0, .5, 5.0, 14]
        k.sweep('Bark', [fan_path(z) for z in zs], [fan_rad(z) for z in zs], 8 if lod == 1 else 5, 2, 0, 1, .055)
    if lod == 0:                                                                                             # cut leaf bases under the crown
        for i in range(34):
            a = i * 2.39996; z = FAN_H - 1.05 + i / 34 * 1.05; p = fan_path(z); r = fan_rad(z) * .96; h = V((math.cos(a), math.sin(a), 0)); s = V((-h.y, h.x, 0)); o = p + h * r; w = .075; L = rng.uniform(.10, .17)
            q = [o - s * w + V((0, 0, -.10)), o + s * w + V((0, 0, -.10)), o + s * w * .8 + V((0, 0, .06)), o - s * w * .8 + V((0, 0, .06)), o + h * L * .62 - s * w * .55 + V((0, 0, .13)), o + h * L * .62 + s * w * .55 + V((0, 0, .13)), o + h * L * .30 + s * w * .5 + V((0, 0, .17)), o + h * L * .30 - s * w * .5 + V((0, 0, .17))]
            k.add(bm_hull(q), 'Bark')
        k.uv = k.bm.loops.layers.uv.active; k.keep = k.bm.faces.layers.int.get('keepuv'); k.cn = k.bm.verts.layers.float_vector.get('cn')
    n = (34, 30, 24)[lod]; spec = {0: (10, (.30, .56, .80, 1.0)), 1: (5, (.52, 1.0)), 2: (2, (1.0,))}[lod]
    for i in range(n):
        t = (i + .5) / n; az = i * 2.39996 + rng.uniform(-.15, .15); elev = rad(lerp(86, -24, t**1.12)) + rng.uniform(-.10, .10)
        zb = FAN_H - .02 - .42 * t; r = .07 + .06 * t; p = fan_path(zb); base = p + V((math.cos(az), math.sin(az), 0)) * r
        petL = lerp(.72, 1.18, min(1, t * 1.8)) * rng.uniform(.92, 1.08); Rl = lerp(.80, 1.12, min(1, t * 2.2)) * rng.uniform(.93, 1.06) * (1, 1.04, 1.10)[lod]
        fold = lerp(.62, .10, min(1, t * 1.9)) + rng.uniform(-.06, .10); drop = lerp(.06, .46, t) * rng.uniform(.6, 1.4); curl = lerp(.15, .90, t) + rng.uniform(-.1, .2); bendp = rad(lerp(5, 40, min(1, t * 1.3)))
        fan_leaf(k, rng, base, az, elev, petL, Rl, bendp, spec[0], spec[1], drop, fold, curl, rng.uniform(-.5, .5) * (.35 + .65 * t), 1, C, lod)
    ns, seg, two = ((54, 4, True), (22, 2, False), (7, 1, False))[lod]
    for i in range(ns):
        t = i / (ns - 1); z = FAN_H - .42 - 1.75 * t; az = i * 2.39996 + rng.uniform(-.25, .25); p = fan_path(z) + V((math.cos(az), math.sin(az), 0)) * fan_rad(z) * .85
        fan_skirt(k, rng, p, None, az, rng.uniform(1.05, 1.45) * (1 if lod == 0 else 1.05), rng.uniform(.19, .27) * (1, 1.25, 1.9)[lod], lerp(.44, .17, t) * rng.uniform(.75, 1.25), seg, two, C)
    return finish_tree(k, 'palm_fan' + ('', '_L1', '_L2')[lod])

# ------------------------------------------------------------------ date palm
DATE_H = 6.5
def date_path(z): t = z / DATE_H; return V((.10 * math.sin(t * 2.2), .05 * math.sin(t * 3.0), z))
def date_rad(z): return .225 + .03 * math.exp(-z / .9) + .07 * math.exp(-z / .22) + .145 * sstep(DATE_H - 1.45, DATE_H - .50, z) - .10 * sstep(DATE_H - .35, DATE_H + .02, z)
def date_frond(k, rng, base, az, elev, L, bend, twist, planes, nseg, C, rachis, u_end=1.0, flat=False):
    h = V((math.cos(az), math.sin(az), 0)); sw = rng.uniform(-.16, .16); p = V(base); P0 = []; n = nseg
    for i in range(n + 1):
        t = i / n; e = elev - bend * t**1.35; a2 = az + sw * t * t; d = V((math.cos(a2) * math.cos(e), math.sin(a2) * math.cos(e), math.sin(e))); s = V((-math.sin(a2), math.cos(a2), 0)) * -1; u = s.cross(d).normalized()
        q = Quaternion(d, twist * t**1.3); P0.append((p.copy(), d, q @ s, q @ u, t)); p = p + d * (L / n)
    sc = L / DATE_LEN
    for side, ang, lane, wf in planes:
        v0, v1 = DATE_LANES[lane]; vm = (v0 + v1) / 2; P, UV, N = [], [], []
        for p, d, s, u, t in P0:
            if side == 0: row = [p - s * DATE_W / 2 * sc * wf + u * .12 * sc, p, p + s * DATE_W / 2 * sc * wf + u * .12 * sc]; uv = [(t, v0), (t, vm), (t, v1)]
            else:
                a = ang - .35 * t; w = (s * side * math.cos(a) + u * math.sin(a)) * DATE_W / 2 * sc * wf; w = w + V((0, 0, -.10 * sc * wf)); row = [p, p + w]; uv = [(t, vm), (t, v1 if side > 0 else v0)]
            P.append(row); UV.append(uv); N.append([bent(x, C, u, .80, .35, .16) for x in row])
        k.grid('FrondDate', P, UV, N)
    if rachis:
        m = max(2, int(n * .62)); sub = [x[0] for x in P0[:m + 1]]; vm = sum(DATE_LANES[0]) / 2
        k.sweep('FrondDate', sub, [lerp(.036, .010, i / m) * (1.35 if i == 0 else 1) for i in range(m + 1)], 3, cap=False, uvfix=lambda u, t: (t * .55, vm + (u - .5) * .012), bent=lambda p: bent(p, C, V((0, 0, 1)), .5, .5))
DATE_LOD_W = [1.0, 1.45, 2.10]                                               # frond width factor per LOD
def palm_date(lod):
    rng = random.Random(9); k = Tree(); top = date_path(DATE_H); C = top + V((0, 0, .25))
    if lod == 0:                                                                                             # diamond lattice of old leaf bases
        seg, dz = 11, .118; nr = int(DATE_H / dz); rows = []
        for j in range(nr + 1):
            z = j * DATE_H / nr; c = date_path(z); r = date_rad(z); rows.append([k.vert(c + V((math.cos(a), math.sin(a), 0)) * r * (1 + rng.uniform(-.012, .012))) for a in [(i + .5 * (j % 2)) * 2 * PI / seg for i in range(seg)]])
        uvr = lambda v, i: (v, i)
        for j in range(nr - 1):
            for i in range(seg):
                o = j % 2; b = rows[j][i]; l = rows[j + 1][(i - 1 + o) % seg]; rr = rows[j + 1][(i + o) % seg]; t = rows[j + 2][i]; z = (b.co.z + t.co.z) / 2; c = date_path(z); m = (l.co + rr.co) / 2; h = V((m.x - c.x, m.y - c.y, 0)).normalized()
                big = sstep(DATE_H - 1.5, DATE_H - .9, z); lip = .046 + .030 * big + rng.uniform(-.010, .010); m = c + h * (date_rad(z) + lip) + V((0, 0, dz * (.46 + .10 * big) + rng.uniform(-.014, .014))); cv = k.vert(m)
                a0 = math.atan2(h.y, h.x) / (2 * PI) * 4; sx = 2 / seg
                def U(dx, vz): return (a0 + dx * sx + z * .1, vz * 2)
                zb, zt, zm = b.co.z, t.co.z, m.z
                for x, y, ux, uy in ((b, rr, U(0, zb), U(1, z)), (rr, t, U(1, z), U(0, zt)), (t, l, U(0, zt), U(-1, z)), (l, b, U(-1, z), U(0, zb))): k.face((x, y, cv), (ux, uy, U(0, zm)), 'Bark', h)
        for lo, hi, up in ((0, 1, True), (nr, nr - 1, False)):                                               # half diamonds close both ends
            for i in range(seg):
                o = lo % 2; a, b = rows[lo][i], rows[lo][(i + 1) % seg]; c3 = rows[hi][(i + o) % seg]; h = V((c3.co.x, c3.co.y, 0)); u = lambda v: ((math.atan2(v.co.y, v.co.x) / PI if not (v.co.y < 0 and h.x < 0 and h.y > 0) else math.atan2(v.co.y, v.co.x) / PI + 2) * 2, v.co.z * 2)
                k.face((a, b, c3), (u(a), u(b), u(c3)), 'Bark', h)
        f = k.face(rows[nr], [(v.co.x, v.co.y) for v in rows[nr]], 'Bark', V((0, 0, 1)))
    else:
        zs = [0, .15, .8, 2.8, 4.9, 5.4, 6.0, 6.5] if lod == 1 else [0, .4, 4.9, 6.0, 6.5]; k.sweep('Bark', [date_path(z) for z in zs], [date_rad(z) * 1.05 for z in zs], 8 if lod == 1 else 5, 4, 0, 2, .05)
    if lod == 0:
        for i in range(40):                                                                                  # fresh cut bases ("pineapple") under the crown
            a = i * 2.39996 + .4; z = DATE_H - .66 + i / 40 * .70; h = V((math.cos(a), math.sin(a), 0)); s = V((-h.y, h.x, 0)); o = date_path(z) + h * date_rad(z) * .86; w = .085; L = rng.uniform(.16, .26)
            q = [o - s * w + V((0, 0, -.10)), o + s * w + V((0, 0, -.10)), o + s * w * .7 + V((0, 0, .04)), o - s * w * .7 + V((0, 0, .04)), o + h * L * .75 - s * w * .62 + V((0, 0, .12)), o + h * L * .75 + s * w * .62 + V((0, 0, .12)), o + h * L * .42 + s * w * .5 + V((0, 0, .20)), o + h * L * .42 - s * w * .5 + V((0, 0, .20))]
            k.add(bm_hull(q), 'Bark')
        k.uv = k.bm.loops.layers.uv.active; k.keep = k.bm.faces.layers.int.get('keepuv'); k.cn = k.bm.verts.layers.float_vector.get('cn')
    n = (60, 48, 25)[lod]; nseg = (7, 4, 2)[lod]
    for i in range(n):
        t = (i + .5) / n; az = i * 2.39996 + rng.uniform(-.12, .12); elev = rad(lerp(86, -20, t**.85)) + rng.uniform(-.07, .07); L = lerp(2.75, 3.45, min(1, t * 2.2)) * rng.uniform(.93, 1.06)
        bend = rad(lerp(48, 78, sstep(0, .35, t)) - 26 * sstep(.5, 1, t)) * rng.uniform(.85, 1.15); z = DATE_H + .10 - .55 * t; base = date_path(min(z, DATE_H)) + V((math.cos(az), math.sin(az), 0)) * (.06 + .17 * t) + V((0, 0, max(0, z - DATE_H)))
        lane = 1 if t > .80 or rng.random() < .12 else 0; a = rad(lerp(48, 30, t)); tw = rng.uniform(-.8, .8)
        if lod == 0: planes = [(1, a, lane, 1.0), (-1, a, lane, 1.0), (1, a - rad(34), lane, .84), (-1, a - rad(34), lane, .84)]
        elif lod == 1: planes = [(1, a * .6, lane, DATE_LOD_W[1]), (-1, a * .6, lane, DATE_LOD_W[1])]
        else: planes = [(1, a * .5, lane, DATE_LOD_W[2]), (-1, a * .5, lane, DATE_LOD_W[2])]
        date_frond(k, rng, base, az, elev, L, bend, tw, planes, nseg, C, lod == 0)
    return finish_tree(k, 'palm_date' + ('', '_L1', '_L2')[lod], None, 30)

# ------------------------------------------------------------------ street furniture
REG = {}
def P(name, k, pivot=(0, 0, 0), parent=None, only0=False, sharp=33): return (name, k, pivot, parent, only0, sharp)
def lods(fn):
    """Runs a builder at LOD 0 and LOD 1 (fewer sides, no bevels, no small parts) and links the parts. A part without a kit is an Empty."""
    def run():
        global LOD
        out, by = [], {}
        for lod in (0, 1):
            LOD = lod; RNG.seed(4)
            for name, k, pivot, parent, only0, sharp in fn():
                if lod == 0:
                    ob = empty(name, pivot, by.get(parent)) if k is None else finish(k, name, pivot, by.get(parent), sharp); by[name] = ob; out.append(ob)
                elif k is not None and not only0: ob = finish(k, name + '_L1', pivot, None, sharp); ob.parent = by[name]; ob.location = (0, 0, 0); out.append(ob)
        LOD = 0; bpy.context.view_layer.update(); return out
    return run
def prop(name, **kw):
    def deco(fn): REG[name] = lods(fn); return fn
    return deco
def ring_bolts(k, mat, c, r, n, size=.012, h=.012, a0=0.0, up=(0, 0, 1)):
    k.bolts(mat, [(c[0] + r * math.cos(a0 + 2 * PI * i / n), c[1] + r * math.sin(a0 + 2 * PI * i / n), c[2]) for i in range(n)], up, size, h)
def arc_pts(c, r0, r1, a0, a1, n, plane='XZ'):
    out = []
    for i in range(n):
        t = i / (n - 1); a = lerp(a0, a1, t); r = lerp(r0, r1, t); u, v = r * math.cos(a), r * math.sin(a)
        out.append(V((c[0] + u, c[1], c[2] + v)) if plane == 'XZ' else V((c[0], c[1] + u, c[2] + v)) if plane == 'YZ' else V((c[0] + u, c[1] + v, c[2])))
    return out

LAMP_BREAK = .50
def lamp_head(sx):
    k = Kit(); M = T(1.55 * sx, 0, 0)
    k.lathe('PaintBlack', [(8.060, .196), (8.054, .226), (8.086, .240), (8.116, .222), (8.205, .168), (8.272, .104), (8.300, .088), (8.320, .096), (8.350, .052), (8.420, .046), (8.420, 0)], M, 12)
    k.lathe('LightPanel', [(8.062, 0), (8.062, .200)], M, 12); k.lathe('GlassFrost', [(7.905, 0), (7.922, .092), (7.972, .155), (8.062, .198)], M, 12)
    return k
@prop('street_lamp')
def street_lamp():
    p = Kit(); B = LAMP_BREAK                                                                                # stub that stays in the ground
    p.lathe('PaintBlack', [(0, .300), (.050, .300), (.062, .274), (.150, .262), (.180, .244), (.195, .206), (.235, .188), (.420, .166), (.450, .184), (B, .184)], seg=14)
    p.lathe('SteelDark', [(B, .184), (B, .128), (B - .06, .120), (B - .06, 0)], seg=14)
    p.box('PaintBlack', (.12, .02, .17), (0, -.172, .31), 0, (.09, 0, 0)); ring_bolts(p, 'SteelDark', (0, 0, .048), .285, 4, .013, .020, PI / 4)
    k = Kit()                                                                                                # everything that snaps off
    k.lathe('PaintBlack', [(B, 0), (B, .186), (B + .022, .193), (B + .045, .184), (B + .062, .160), (.64, .142), (.82, .124), (1.02, .116), (1.035, .134), (1.060, .141), (1.085, .134), (1.100, .112), (2.60, .102), (2.618, .118), (2.662, .118), (2.680, .100), (6.60, .078), (6.625, .102), (6.695, .102), (6.72, .077), (8.50, .064), (8.53, .090), (8.60, .090), (8.64, .050), (8.70, .052), (8.765, .082), (8.82, .082), (8.895, .038), (9.06, 0)], seg=12)
    for s in (1, -1):
        pts = bez((.05 * s, 0, 7.62), (.58 * s, 0, 7.66), (.66 * s, 0, 8.80), (1.22 * s, 0, 8.80), 9 if not LOD else 6) + bez((1.22 * s, 0, 8.80), (1.46 * s, 0, 8.80), (1.55 * s, 0, 8.68), (1.55 * s, 0, 8.415), 5 if not LOD else 3)[1:]
        k.tube('PaintBlack', pts, [lerp(.042, .030, i / (len(pts) - 1)) for i in range(len(pts))], 6)
        k.tube('PaintBlack', [V((.04 * s, 0, 8.30)), V((.36 * s, 0, 8.36))] + [V((x * s, 0, z)) for x, z in [(c.x, c.z) for c in arc_pts((.40, 0, 8.145), .225, .050, rad(95), rad(-410), 14 if not LOD else 8)]], .018, 4)
        k.tube('PaintBlack', [V((x * s, 0, z)) for x, z in [(c.x, c.z) for c in arc_pts((1.13, 0, 8.565), .215, .045, rad(85), rad(-400), 12 if not LOD else 7)]], .015, 4)
        k.cyl('PaintBlack', (.05 * s, 0, 8.50), (.80 * s, 0, 8.62), .015, seg=5)
    if not LOD: k.lathe('PaintBlack', [(7.53, .092), (7.56, .108), (7.68, .108), (7.71, .092)], None, 12)
    out = [P('Pole', p), P('Break', k, (0, 0, B), 'Pole')]
    for i, s in enumerate((1, -1)): n = ('', '_2')[i]; out += [P('Head' + n, lamp_head(s), (1.55 * s, 0, 8.42), 'Break'), P('Light' + n, None, (1.55 * s, 0, 7.99), 'Head' + n)]
    return out

def visor(k, mat, c, r, L, n=8, t=.005):
    """Cut-away tunnel visor: open at the bottom, longest at the top, both skins plus rim."""
    n = n if not LOD else 5; bm = bmesh.new(); A = [rad(lerp(-128, 128, i / n)) for i in range(n + 1)]
    def ring(rr): return [[V((c[0] + math.sin(a) * rr, c[1], c[2] + math.cos(a) * rr)), V((c[0] + math.sin(a) * rr * .985, c[1] - L * (.42 + .58 * math.cos(a * .62)**1.4), c[2] + math.cos(a) * rr * .985 - .012))] for a in A]
    o, i = ring(r), ring(r - t); vo = [[bm.verts.new(p) for p in q] for q in o]; vi = [[bm.verts.new(p) for p in q] for q in i]
    for j in range(n):
        bm.faces.new((vo[j][0], vo[j + 1][0], vo[j + 1][1], vo[j][1])); bm.faces.new((vi[j][0], vi[j][1], vi[j + 1][1], vi[j + 1][0])); bm.faces.new((vo[j][1], vo[j + 1][1], vi[j + 1][1], vi[j][1]))
    bm.normal_update(); f = bm.faces[:][n // 2 * 3]
    if f.normal.dot(f.calc_center_median() - V((c[0], f.calc_center_median().y, c[2]))) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    k.add(bm, mat)
SIG = .345
def signal_head(c):
    k = Kit(); x, y, z = c
    for i in (1, 0, -1): k.box('PaintBlack', (.335, .150, SIG - .010), (x, y, z + i * SIG))
    W, H, w, h = .66, 1.36, .332, 1.032
    for sx in (1, -1): k.box('PaintBlack', ((W - w) / 2, .006, H), (x + sx * (W + w) / 4, y + .045, z)); k.box('PaintBlack', (w, .006, (H - h) / 2), (x, y + .045, z + sx * (H + h) / 4))
    b = .038; yy = y + .0412
    for a0, b0, a1, b1 in ((-W / 2, H / 2 - b, W / 2, H / 2), (-W / 2, -H / 2, W / 2, -H / 2 + b), (-W / 2, -H / 2 + b, -W / 2 + b, H / 2 - b), (W / 2 - b, -H / 2 + b, W / 2, H / 2 - b)): k.quad('Reflective', [(x + a0, yy, z + b0), (x + a1, yy, z + b0), (x + a1, yy, z + b1), (x + a0, yy, z + b1)], nrm=(0, -1, 0))
    for i in (1, 0, -1):
        visor(k, 'PaintBlack', (x, y - .074, z + i * SIG), .163, .25)
    return k
def lamp_disc(mat, c):
    k = Kit(); k.lathe(mat, [(0, .152), (.026, .092), (.034, 0)], T(c) @ R(rad(90), 0, 0), 12); return k
@prop('traffic_signal')
def traffic_signal():
    p = Kit(); p.box('Concrete', (.80, .80, .05), (0, 0, .025), .015); p.box('Galvanised', (.50, .50, .035), (0, 0, .0675))
    for x in (1, -1):
        for y in (1, -1): p.cyl('SteelDark', (x * .19, y * .19, .085), (x * .19, y * .19, .150), .014, seg=5); p.bolts('Galvanised', [(x * .19, y * .19, .085)], (0, 0, 1), .030, .024)
    p.lathe('Galvanised', [(.085, .200), (.110, .174), (.16, .168), (7.15, .112), (7.16, .124), (7.20, .122), (7.24, 0)], seg=14)
    p.box('Galvanised', (.13, .02, .22), (0, -.163, .52), .004)
    p.box('PaintYellow', (.13, .07, .20), (0, -.185, 1.10), .012); p.cyl('Steel', (0, -.22, 1.075), (0, -.240, 1.075), .030, .026, 10); p.box('PaintWhite', (.23, .006, .30), (0, -.172, 1.43), 0); p.box('SteelDark', (.04, .02, .05), (0, -.160, 1.43))
    for z in (5.82, 6.18): p.lathe('Galvanised', [(z - .03, .122), (z - .024, .136), (z + .024, .136), (z + .03, .120)], None, 14)
    a = Kit(); a.box('Galvanised', (.035, .30, .42), (-.132, 0, 6.0), .006); a.box('Galvanised', (.10, .18, .30), (-.075, 0, 6.0)); a.bolts('SteelDark', [(-.150, y, 6 + z) for y in (-.115, .115) for z in (-.17, .17)], (-1, 0, 0), .020, .02)
    path = bez((-.14, 0, 6.0), (-2.6, 0, 6.42), (-5.2, 0, 6.62), (-8.1, 0, 6.66), 8 if not LOD else 5); a.tube('Galvanised', path, [lerp(.098, .048, i / (len(path) - 1)) for i in range(len(path))], 10)
    def on_arm(x): 
        i = max(j for j in range(len(FULL) - 1) if FULL[j].x >= x); t = (x - FULL[i].x) / (FULL[i + 1].x - FULL[i].x); return FULL[i].lerp(FULL[i + 1], t)
    FULL = bez((-.14, 0, 6.0), (-2.6, 0, 6.42), (-5.2, 0, 6.62), (-8.1, 0, 6.66), 11)
    for x in (-1.15, -2.05): q = on_arm(x); a.box('Galvanised', (.03, .03, .34), (x, -.085, q.z - .02))
    a.box('PaintGreen', (1.75, .03, .46), (-1.6, -.115, on_arm(-1.6).z - .08)); a.quad('Reflective', [(-2.44, -.1312, on_arm(-1.6).z - .28), (-.76, -.1312, on_arm(-1.6).z - .28), (-.76, -.1312, on_arm(-1.6).z - .268), (-2.44, -.1312, on_arm(-1.6).z - .268)], nrm=(0, -1, 0)); zz = on_arm(-1.6).z; a.quad('Reflective', [(-2.44, -.1312, zz + .108), (-.76, -.1312, zz + .108), (-.76, -.1312, zz + .12), (-2.44, -.1312, zz + .12)], nrm=(0, -1, 0))
    out = [P('Pole', p), P('Arm', a, (0, 0, 6.0), 'Pole')]; heads = [(V((-7.35, -.20, 6.36)), 'Arm'), (V((-4.35, -.20, 6.24)), 'Arm'), (V((-.02, -.34, 3.62)), 'Pole')]
    for n, (c, par) in enumerate(heads):
        k = signal_head(c); sfx = ('', '_2', '_3')[n]
        if par == 'Arm':
            q = on_arm(c.x); k.cyl('Galvanised', (c.x, c.y + .100, c.z - .50), (c.x, c.y + .100, c.z + .56), .022, seg=6); k.lathe('SteelDark', [(-.03, .078), (-.03, .088), (.03, .088), (.03, .078)], T(q) @ R(0, rad(90), 0), 10); k.box('Galvanised', (.06, .06, .12), (c.x, -.085, q.z))
            for dz in (-.46, .46): k.box('Galvanised', (.05, .06, .05), (c.x, c.y + .085, c.z + dz))
        else:
            for dz in (-.36, .36): k.cyl('Galvanised', (c.x, c.y + .05, c.z + dz), (c.x, -.06, c.z + dz), .024, seg=6); k.lathe('Galvanised', [(c.z + dz - .03, .143), (c.z + dz - .025, .155), (c.z + dz + .025, .155), (c.z + dz + .03, .142)], None, 12)
        out.append(P('Head' + sfx, k, c, par))
        for nm, mat, i in (('Lamp_R', 'LampRed', 1), ('Lamp_Y', 'LampYellow', 0), ('Lamp_G', 'LampGreen', -1)): lc = c + V((0, -.078, i * SIG)); out.append(P(nm + sfx, lamp_disc(mat, lc), lc, 'Head' + sfx, True))
    return out

# ------------------------------------------------------------------ bus shelter
def plate(k, mat, w, h, t, c, axis='Y', bevel=0, r=0, seg=3):
    """Flat panel standing in XZ (axis Y) or YZ (axis X), centred on c, optional rounded corners."""
    if r: k.prism(mat, rrect(w, h, r, seg), -t / 2, t / 2, axis, bevel, M=T(c))
    else: k.box(mat, (w, t, h) if axis == 'Y' else (t, w, h), c, bevel)
@prop('bus_stop')
def bus_stop():
    k = Kit(); X, Y0, Y1 = 2.02, -.62, .62
    for x in (-X, 0, X):                                                                                     # rear posts with base plates
        k.box('SteelDark', (.09, .09, 2.46), (x, Y1, 1.245), .008); k.box('Galvanised', (.20, .20, .016), (x, Y1, .008), .003)
        k.bolts('Steel', [(x + a * .075, Y1 + b * .075, .016) for a in (-1, 1) for b in (-1, 1)], (0, 0, 1), .013, .012)
        k.hull('SteelDark', [(x + s, y, z) for s in (-.03, .03) for y, z in ((Y1 + .03, 2.30), (Y1 + .03, 2.46), (-.98, 2.600), (-.98, 2.655), (Y1 - .05, 2.52))], .004)     # cantilever beams
    for x in (-X, X): k.box('SteelDark', (.06, .06, 2.54), (x, Y0, 1.285), .006); k.box('Galvanised', (.16, .16, .016), (x, Y0, .008), .003)
    prof = [(y, 2.52 + .165 * ((.78 - y) / 1.83) + .10 * math.sin(PI * clamp((y + 1.05) / 1.83, 0, 1))) for y in lin(-1.05, .78, 9 if not LOD else 5)]
    k.prism('PaintWhite', [(y, z) for y, z in prof] + [(y, z + .035) for y, z in reversed(prof)], -2.28, 2.28, 'X')
    for x in (-2.28, 2.28): k.prism('SteelDark', [(y, z - .02) for y, z in prof] + [(y, z + .055) for y, z in reversed(prof)], x - .03, x + .03, 'X', .004)
    zf = prof[0][1]; k.box('SteelDark', (4.62, .05, .13), (0, -1.06, zf + .015), .008); k.quad('LightPanel', [(-2.1, -1.0865, zf - .012), (2.1, -1.0865, zf - .012), (2.1, -1.0865, zf + .045), (-2.1, -1.0865, zf + .045)], nrm=(0, -1, 0))
    k.box('SteelDark', (4.62, .05, .09), (0, .79, prof[-1][1] + .015), .006); k.tube('Galvanised', [(2.16, .815, 2.50), (2.16, .80, 2.40), (2.16, .70, 2.32), (2.16, .70, .10)], .025, 8)
    for x in (-1.2, 1.2): k.box('LightPanel', (1.5, .10, .02), (x, -.10, 2.60), 0); k.box('SteelDark', (1.56, .14, .025), (x, -.10, 2.622), .004)
    for x0, x1 in ((-X, 0), (0, X)):                                                                          # rear glazing
        w = x1 - x0 - .13; c = (x0 + x1) / 2; plate(k, 'Glass', w, 1.84, .012, (c, Y1, 1.28)); k.box('SteelDark', (x1 - x0 - .09, .04, .045), (c, Y1, .345), .004); k.box('SteelDark', (x1 - x0 - .09, .04, .045), (c, Y1, 2.215), .004)
        for dx in (-1, 1):
            for z in (.62, 1.92): k.cyl('Steel', (c + dx * (w / 2 - .06), Y1 - .020, z), (c + dx * (w / 2 - .06), Y1 + .020, z), .022, seg=10)
        k.quad('Reflective', [(c - w / 2 + .05, Y1 - .0072, 1.50), (c + w / 2 - .05, Y1 - .0072, 1.50), (c + w / 2 - .05, Y1 - .0072, 1.53), (c - w / 2 + .05, Y1 - .0072, 1.53)], nrm=(0, -1, 0))
    plate(k, 'Glass', 1.10, 1.84, .012, (-X, 0, 1.28), 'X'); k.box('SteelDark', (.04, 1.16, .045), (-X, 0, .345), .004); k.box('SteelDark', (.04, 1.16, .045), (-X, 0, 2.215), .004)
    # double sided ad light box on the right end
    k.prism('SteelDark', rrect(1.22, 2.02, .05, 3), -.075, .075, 'X', .006, M=T(X, 0, 1.27)); k.box('SteelDark', (.12, .50, .27), (X, 0, .135), .006)
    for s in (1, -1):
        y0, y1, z0, z1, xx = -.535, .535, .36, 2.18, X + s * .0765
        q = [(xx, -s * -.535, z0), (xx, s * -.535 * -1, z0)]
        q = [(xx, y0 if s > 0 else y1, z0), (xx, y1 if s > 0 else y0, z0), (xx, y1 if s > 0 else y0, z1), (xx, y0 if s > 0 else y1, z1)]; k.quad('LightPanel', q, nrm=(s, 0, 0))
        for yy in (y0 - .012, y1 + .012): k.box('Steel', (.010, .022, z1 - z0 + .046), (xx, yy, (z0 + z1) / 2))
        for zz in (z0 - .012, z1 + .012): k.box('Steel', (.010, y1 - y0, .022), (xx, 0, zz))
    # bench
    for i in range(5): k.box('Wood', (2.50, .070, .030), (-.45, .12 + i * .082, .455 + (.006 if i in (0, 4) else 0)), .006)
    for i in range(3): k.box('Wood', (2.50, .026, .085), (-.45, .525 + .015 * i, .60 + i * .105), .006, (rad(-8), 0, 0))
    for x in (-1.55, -.45, .65):
        k.box('SteelDark', (.05, .42, .035), (x, .285, .425), .004); k.box('SteelDark', (.05, .05, .42), (x, .27, .21), .004); k.box('SteelDark', (.14, .22, .014), (x, .27, .007), .003); k.prism('SteelDark', [(.47, .40), (.53, .42), (.60, .86), (.565, .87)], x - .02, x + .02, 'X')
    for x in (-1.0, .1): k.tube('SteelDark', [(x, .10, .47), (x, .10, .64), (x, .14, .665), (x, .40, .665), (x, .50, .655)], .014, 6)
    # timetable, next-bus display, bin hook, sign blade
    plate(k, 'SteelDark', .62, .92, .035, (1.30, Y1 - .05, 1.50), 'Y', .006, .03); k.quad('PaintWhite', [(1.03, Y1 - .0685, 1.10), (1.57, Y1 - .0685, 1.10), (1.57, Y1 - .0685, 1.90), (1.03, Y1 - .0685, 1.90)], nrm=(0, -1, 0))
    k.box('PlasticBlack', (.92, .10, .24), (-1.10, -.30, 2.40), .012); k.quad('Screen', [(-1.52, -.3515, 2.31), (-.68, -.3515, 2.31), (-.68, -.3515, 2.49), (-1.52, -.3515, 2.49)], nrm=(0, -1, 0)); k.box('SteelDark', (.05, .05, .16), (-1.10, -.30, 2.57))
    k.box('SteelDark', (.06, .05, .46), (-2.02, -.98, 2.82), .004); plate(k, 'PaintBlue', .52, .52, .030, (-2.02, -.98, 3.28), 'Y', .004, .10, 4)
    for s in (1, -1): k.quad('Reflective', [(-2.02 - .20, -.98 + s * .0156, 3.10), (-2.02 + .20, -.98 + s * .0156, 3.10), (-2.02 + .20, -.98 + s * .0156, 3.46), (-2.02 - .20, -.98 + s * .0156, 3.46)], nrm=(0, s, 0))
    return [P('bus_stop', k)]

# ------------------------------------------------------------------ hydrant, bollard, bin, bench
@prop('fire_hydrant')
def fire_hydrant():
    B = .115; b = Kit(); b.lathe('Concrete', [(0, .26), (.018, .255), (.030, .235), (.030, 0)], seg=16); b.lathe('PaintYellow', [(.028, .150), (.034, .168), (.066, .168), (.072, .160), (.072, .112), (.098, .110), (B - .016, .150), (B, .150), (B, .085)], seg=16)
    b.lathe('SteelDark', [(B, .085), (B - .05, .080), (B - .05, 0)], seg=16); ring_bolts(b, 'SteelDark', (0, 0, .071), .140, 6, .014, .014, .3)
    k = Kit(); m = 'PaintYellow'
    k.lathe('SteelDark', [(B, 0), (B, .085)], seg=16); k.lathe(m, [(B, .085), (B, .152), (B + .022, .152), (B + .036, .118), (.185, .108), (.36, .104), (.50, .106), (.515, .118), (.525, .142), (.552, .142), (.556, .134), (.560, .142), (.586, .142), (.594, .130), (.612, .126), (.648, .114), (.684, .088), (.708, .056), (.728, .048), (.742, .040), (.744, 0)], seg=16)
    ring_bolts(k, 'SteelDark', (0, 0, B + .020), .134, 6, .014, .014, .3); ring_bolts(k, 'SteelDark', (0, 0, .588), .128, 8, .011, .013, .2)
    k.cyl('SteelDark', (0, 0, .738), (0, 0, .790), .026, .020, 5)
    def nozzle(d, z, r, L, cap):
        M = T(0, 0, z) @ align(d); k.lathe(m, [(.07, r), (L - .018, r * .96), (L - .012, r * 1.16), (L + .006, r * 1.16), (L + .010, r * 1.05)], M, 12)
        k.lathe(m, [(L + .010, r * 1.22), (L + .042, r * 1.18), (L + .052, r * 1.02), (L + .058, 0)], M, 12); k.cyl('SteelDark', M @ V((0, 0, L + .056)), M @ V((0, 0, L + .092)), .022, .019, 5)
        if not LOD:
            for i in range(4): a = i * PI / 2 + .4; q = M @ T(math.cos(a) * r * 1.20, math.sin(a) * r * 1.20, L + .026) @ R(0, 0, a); k.add(bm_box(.018, .020, .030), m, q)
        return M
    nozzle((0, -1, 0), .385, .070, .150, 1); nozzle((1, 0, 0), .430, .050, .140, 1); nozzle((-1, 0, 0), .430, .050, .140, 1)
    if not LOD:
        for s in (1, -1): k.tube('Steel', bez((s * .178, -.055, .425), (s * .20, -.11, .30), (s * .12, -.17, .29), (s * .055, -.105, .355), 7), .0055, 4)
        k.torus('Reflective', .1065, .003, T(0, 0, .250) @ Matrix.Diagonal((1, 1, 5, 1)), 18, 4)
    return [P('fire_hydrant', b), P('Break', k, (0, 0, B), 'fire_hydrant')]
@prop('bollard')
def bollard():
    k = Kit(); k.lathe('SteelDark', [(0, .170), (.012, .170), (.016, .164), (.016, .134)], seg=24)
    k.lathe('Steel', [(.004, .134), (.070, .134), (.076, .130), (.076, .126), (.080, .124), (.790, .124), (.793, .121), (.800, .121), (.803, .124), (.905, .124), (.908, .121), (.915, .121), (.918, .124), (.985, .124), (1.005, .118), (1.022, .104), (1.036, .080), (1.044, .050), (1.047, 0)], seg=24)
    k.lathe('Reflective', [(.812, .1242), (.812, .1250), (.896, .1250), (.896, .1242)], seg=24); return [P('bollard', k)]
@prop('trash_can')
def trash_can():
    B = .055; b = Kit(); b.lathe('SteelDark', [(0, .235), (.012, .235), (.016, .228), (.016, .10), (.030, .085), (B, .085), (B, 0)], seg=20); ring_bolts(b, 'Galvanised', (0, 0, .015), .20, 4, .013, .012, .6)
    k = Kit(); r = .285; k.lathe('SteelDark', [(B, 0), (B, .26), (B + .012, .27)], seg=20); k.lathe('PlasticBlack', [(B + .02, .252), (.80, .252)], seg=20)
    n = 22 if not LOD else 11
    for i in range(n):                                                                                       # steel slats, flared at the top
        a = 2 * PI * i / n; w = .030 if not LOD else .058; M = R(0, 0, a); prof = [(r - .012, B + .004), (r, .12), (r, .70), (r + .030, .86)]; bm = bmesh.new(); rows = []
        for rr, z in prof: rows.append([bm.verts.new((rr + d, s * w, z)) for d, s in ((.006, -1), (.006, 1), (-.004, 1), (-.004, -1))])
        for q0, q1 in zip(rows, rows[1:]):
            for j in (3, 0, 1) if not LOD else (0,): bm.faces.new((q0[j], q0[(j + 1) % 4], q1[(j + 1) % 4], q1[j]))
        k.add(bm, 'PaintBlack', M)
    for z, d in ((B + .035, -.006), (.40, .004), (.83, .030)): k.lathe('PaintBlack', [(z - .022, r + d + .002), (z - .018, r + d + .012), (z + .018, r + d + .012), (z + .022, r + d + .002)], None, 22)
    k.lathe('Steel', [(.845, .270), (.850, .322), (.862, .330), (.876, .326), (.900, .300), (.925, .268), (.934, .205), (.934, .168), (.924, .160), (.880, .158)], seg=22)
    bm = bmesh.new(); bmesh.ops.create_circle(bm, cap_ends=True, segments=16 if not LOD else 10, radius=.20); k.add(bm, 'PlasticBlack', T(0, 0, .81))
    for i in range(4):                                                                                       # dome on four stays
        a = i * PI / 2 + PI / 4; k.cyl('Steel', (math.cos(a) * .22, math.sin(a) * .22, .925), (math.cos(a) * .235, math.sin(a) * .235, 1.075), .010, seg=6)
    k.lathe('Steel', [(1.060, 0), (1.060, .288), (1.070, .298), (1.084, .294), (1.120, .255), (1.155, .190), (1.180, .105), (1.190, .032), (1.198, .030), (1.212, .020), (1.214, 0)], seg=22)
    k.box('PaintGreen', (.16, .010, .16), (0, -r - .020, .52), .003)
    return [P('trash_can', b), P('Break', k, (0, 0, B), 'trash_can')]
@prop('bench')
def bench():
    k = Kit(); n = 4
    seat = [(-.235, .452), (-.150, .442), (-.065, .436), (.020, .436), (.105, .442), (.185, .456)]
    for i, (y, z) in enumerate(seat): k.box('Wood', (1.80, .070, .030), (0, y, z), .007, (rad((-12, -4, -1, 1, 4, 8)[i]), 0, 0))
    for i in range(5): t = i / 4; k.box('Wood', (1.80, .028, .070), (0, .232 + .082 * t, .545 + .345 * t), .007, (rad(-14), 0, 0))
    for x in (-.74, 0, .74):
        fr = rpoly([(-.275, .425), (-.265, .395), (.02, .395), (.20, .405), (.255, .47), (.365, .955), (.330, .965), (.215, .505), (.175, .440), (.02, .418), (-.26, .435)], .012, 1); k.prism('PaintBlack', fr, x - .024, x + .024, 'X', .004)
        k.prism('PaintBlack', rpoly([(-.245, .40), (-.195, .40), (-.215, .20), (-.275, .0), (-.335, 0), (-.335, .022), (-.285, .035), (-.250, .20)], .015, 1), x - .022, x + .022, 'X', .003)
        k.prism('PaintBlack', rpoly([(.145, .41), (.205, .41), (.215, .22), (.300, .035), (.345, .022), (.345, 0), (.275, 0), (.175, .20)], .015, 1), x - .022, x + .022, 'X', .003)
        k.cyl('PaintBlack', (x, -.235, .17), (x, .205, .17), .012, seg=6)
    for x in (-.74, .74): k.tube('PaintBlack', bez((x, -.245, .42), (x, -.275, .62), (x, -.20, .665), (x, -.06, .668), 6) + bez((x, -.06, .668), (x, .10, .672), (x, .20, .655), (x, .288, .640), 5)[1:], .019, 6)
    return [P('bench', k)]

# ------------------------------------------------------------------ shrubs, succulents, street tree
def plant(name, levels=2, sharp=48):
    """Plant builder: fn(k, rng, lod) fills a Tree kit; LODs are name, name_L1, name_L2."""
    def deco(fn):
        def run():
            global LOD
            out = []
            for lod in range(levels):
                LOD = lod; k = Tree(); fn(k, random.Random(name), lod); ob = finish_tree(k, name + ('', '_L1', '_L2')[lod], out[0] if out else None, sharp); out.append(ob)
            LOD = 0; return out
        REG[name] = run; return fn
    return deco
def refresh(k): k.uv = k.bm.loops.layers.uv.active; k.keep = k.bm.faces.layers.int.get('keepuv'); k.cn = k.bm.verts.layers.float_vector.get('cn')
def sphere_dirs(n, rng, zmin=-1.0, jitter=.12):
    """Even directions (golden spiral) with z >= zmin."""
    out = []
    for i in range(n):
        z = lerp(1, zmin, (i + .5) / n); r = math.sqrt(max(0, 1 - z * z)); a = i * 2.39996; d = V((math.cos(a) * r, math.sin(a) * r, z)) + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * jitter; out.append(d.normalized())
    return out
def card(k, quad, p, d, s, w, h, C, bendn=.12, seg=1, kout=.85, up=.18, mat='LeafSmall'):
    """Leaf card: base centre p, growing along d, across s; UVs fill one quadrant of leaf_small.png."""
    p, d, s = V(p), V(d).normalized(), V(s); s = (s - d * s.dot(d)).normalized(); n = s.cross(d); u0, v0 = SMALL[quad]; P, UV, N = [], [], []
    low = min((p + d * h * t + n * (bendn * h * t * t) + s * x * w / 2).z for t in (0, 1) for x in (-1, 1)); p.z += max(0, .004 - low)          # never below the ground
    for i in range(seg + 1):
        t = i / seg; c = p + d * h * t + n * (bendn * h * t * t); P.append([c - s * w / 2, c + s * w / 2]); UV.append([(u0 + .007, v0 + .009 + .484 * t), (u0 + .493, v0 + .009 + .484 * t)]); o = (c + d * h * .3 - V(C)); o = o.normalized() if o.length > 1e-4 else V((0, 0, 1)); f = n if n.dot(o) > 0 else -n
        N.append([(o * kout + f * (1 - kout) + V((0, 0, up)) + s * x).normalized() for x in (-.25, .25)])
    k.grid(mat, P, UV, N)
def tang(d, a):
    d = V(d).normalized(); x = d.orthogonal().normalized(); y = d.cross(x); return x * math.cos(a) + y * math.sin(a)
def bloom(k, p, n, size, rng, petals=3, mat='Flower'):
    """Little open cluster of folded bracts facing n (2 tris each)."""
    n = V(n).normalized(); a0 = rng.uniform(0, 6)
    for i in range(petals):
        r = tang(n, a0 + i * 2 * PI / petals); t = n.cross(r); tip = V(p) + (r * .82 + n * .42) * size; m = V(p) + (r * .42 + n * .40) * size; vs = [k.vert(V(p), n), k.vert(m - t * size * .42, (n + r * .3 - t * .3)), k.vert(tip, (n + r * .5)), k.vert(m + t * size * .42, (n + r * .3 + t * .3))]
        k.face((vs[0], vs[1], vs[2]), ((.5, 0), (0, .5), (.5, 1)), mat, n); k.face((vs[0], vs[2], vs[3]), ((.5, 0), (.5, 1), (1, .5)), mat, n)
def fleshy(k, base, az, elev, L, w, th, curve, seg=6, gut=.35, spine=True, mat='AgaveGreen', prof=None, twist=0.0):
    """Closed thick leaf (agave / yucca): gutter section, pointed tip, dark terminal spine."""
    h = V((math.cos(az), math.sin(az), 0)); s0 = V((-h.y, h.x, 0)); p = V(base); rings = []; spts = []
    for i in range(seg + 1):
        t = i / seg; e = elev - curve * t**1.5; d = h * math.cos(e) + V((0, 0, math.sin(e))); s = Quaternion(d, twist * t) @ s0; u = s.cross(d); u = -u if u.z < 0 and abs(e) < PI / 2 and u.dot(V((0, 0, 1))) < 0 else u; pw = prof(t) if prof else (.62 + .38 * math.sin(PI * min(1, t * 1.25))) * (1 - t**2.6); ww = w * max(pw, .02); tt = th * (1 - .75 * t) * max(pw, .05)**.5; spts.append((p.copy(), d))
        rings.append([p - s * ww + u * ww * gut, p - u * tt, p + s * ww + u * ww * gut, p + u * tt * .25]); p = p + d * (L / seg)
    vs = [[k.vert(q) for q in r] for r in rings[:-1]]; tip = k.vert(spts[-1][0]); wl = L
    for i in range(len(vs) - 1):
        for j in range(4):
            jj = (j + 1) % 4; f = k.face((vs[i][j], vs[i][jj], vs[i + 1][jj], vs[i + 1][j]), ((j / 4, i / seg * wl), ((j + 1) / 4, i / seg * wl), ((j + 1) / 4, (i + 1) / seg * wl), (j / 4, (i + 1) / seg * wl)), mat)
            c = (spts[i][0] + spts[i + 1][0]) / 2; f.normal_update(); k._ck = c
    for j in range(4): k.face((vs[-1][j], vs[-1][(j + 1) % 4], tip), ((j / 4, wl * (seg - 1) / seg), ((j + 1) / 4, wl * (seg - 1) / seg), (j / 4 + .125, wl)), mat)
    k.face(vs[0][::-1], ((0, 0), (1, 0), (1, 1), (0, 1)), mat)
    fs = [f for v in vs for q in v for f in q.link_faces]; bmesh.ops.recalc_face_normals(k.bm, faces=list({f for f in fs}))
    if spine: 
        q, d = spts[-1]; x = tang(d, 0); y = d.cross(x); b = [k.vert(q - d * w * .30 + (x * math.cos(a) + y * math.sin(a)) * w * .105) for a in (0, 2.094, 4.189)]; e = k.vert(q + d * w * .42); fl = [k.face((b[i], b[(i + 1) % 3], e), ((0, 0), (.02, 0), (.01, .05)), 'WoodDark') for i in range(3)]; bmesh.ops.recalc_face_normals(k.bm, faces=fl)
def agave_at(k, rng, c, size, n, seg, spine=True):
    for i in range(n):
        t = (i + .5) / n; az = i * 2.39996 + rng.uniform(-.12, .12); elev = rad(lerp(84, 14, t**.85)) + rng.uniform(-.06, .06); L = size * lerp(.62, 1.0, min(1, t * 1.6)) * rng.uniform(.90, 1.06); b = V(c) + V((math.cos(az), math.sin(az), 0)) * size * (.03 + .10 * t) + V((0, 0, size * .10 * (1 - t) + .01))
        fleshy(k, b, az, elev, L, size * .115 * rng.uniform(.9, 1.1), size * .050, rad(rng.uniform(-26, 18)) * (.4 + .6 * t), seg, .34, spine, prof=lambda x: (.70 + .30 * math.sin(PI * min(1, x * 1.35 + .10))) * (1 - x**2.2))
@plant('agave', 2, 36)
def agave(k, rng, lod): agave_at(k, rng, (0, 0, 0), .80, 34 if not lod else 18, 6 if not lod else 3, not lod)
def yucca_head(k, rng, c, size, n, seg):
    for i in range(n):
        t = (i + .5) / n; az = i * 2.39996 + rng.uniform(-.2, .2); elev = rad(lerp(88, -42, t**1.0)) + rng.uniform(-.1, .1); L = size * rng.uniform(.85, 1.1); b = V(c) + V((math.cos(az), math.sin(az), 0)) * .045 + V((0, 0, .10 * (1 - t)))
        fleshy(k, b, az, elev, L, .021, .010, rad(rng.uniform(2, 22)), seg, .45, False, prof=lambda x: 1 - x**2.0 if x > .04 else .8)
@plant('yucca', 2, 40)
def yucca(k, rng, lod):
    heads = [((.05, 0, 1.20), (0, 0, 0), .105), ((-.30, .06, .78), (-.02, 0, .34), .070), ((.28, -.14, .60), (.03, -.01, .22), .060)]
    for (p, q, r), n in zip(heads, (60, 44, 34)):
        a, b = V(q), V(p); m = a.lerp(b, .5) + V(((b.x - a.x) * .35, (b.y - a.y) * .35, 0)); pts = bez(a, a.lerp(m, .7), m, b, 5 if not lod else 3); k.sweep('Bark', pts, [r * (1.35 if i == 0 and q == (0, 0, 0) else 1) * lerp(1, .78, i / (len(pts) - 1)) for i in range(len(pts))], 8 if not lod else 5, 1, 0, 1, 0)
        yucca_head(k, rng, b, .62 * (.8 + .2 * n / 62), n if not lod else n // 2, 2 if not lod else 1)
def canopy(k, rng, quad, n, C, rad3, size, lod, zmin=-.5, depth=(.72, .95), seg=1, kout=.85, tilt=.9, aspect=1.0):
    """Cards all over an ellipsoid, growing outwards and upwards."""
    C = V(C)
    for d in sphere_dirs(n, rng, zmin):
        f = rng.uniform(*depth); p = C + V((d.x * rad3[0], d.y * rad3[1], d.z * rad3[2])) * f * .72; g = (d + V((0, 0, .35)) + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.6, 1))) * .45 * tilt).normalized(); h = size * rng.uniform(.85, 1.15); card(k, quad, p, g, tang(g, rng.uniform(0, 6.28)), h * aspect, h, C - V((0, 0, rad3[2] * .4)), rng.uniform(-.18, .18), seg, kout)
def leafy(k, bm, c0):
    """Dark inner volume of a shrub, textured with the opaque middle of the boxwood quadrant."""
    u, v = SMALL['box'][0] + .25, SMALL['box'][1] + .118; r = .060; vs = {}
    for w in bm.verts: n = (w.co - V(c0)); n.z *= .7; vs[w] = k.vert(w.co, n + V((0, 0, .05)))
    for f in bm.faces:
        q = [vs[w] for w in f.verts]; m = len(q); k.face(q, [(u + r * math.cos(2 * PI * i / m + .6), v + r * math.sin(2 * PI * i / m + .6)) for i in range(m)], 'LeafSmall')
    bm.free()
def core(k, size, pos, sub=2):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub if not LOD else 1, radius=1); bm.transform(T(pos) @ Matrix.Diagonal((*size, 1))); leafy(k, bm, pos)
@plant('boxwood', 2)
def boxwood(k, rng, lod): core(k, (.34, .34, .34), (0, 0, .37)); canopy(k, rng, 'box', (170, 56)[lod], (0, 0, .40), (.47, .47, .43), (.27, .44)[lod], lod, -.85, (.86, 1.02), aspect=1.05)
@plant('desert_shrub', 2)
def desert_shrub(k, rng, lod):
    for i in range((11, 6)[lod]):
        a = i * 2.39996; e = rad(rng.uniform(48, 80)); L = rng.uniform(.55, .85); d = V((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e))); tip = d * L; pts = [V((math.cos(a) * .03, math.sin(a) * .03, 0)), d * L * .5 + V((0, 0, -.03)), tip]; k.sweep('Bark', pts, [.016, .011, .004], 4 if not lod else 3, 1, cap=False)
        for j in range((7, 5)[lod]):
            t = rng.uniform(.35, 1.0); q = pts[0].lerp(tip, t); g = (d * .7 + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.2, .9))) * .7).normalized(); h = rng.uniform(.30, .44) * (1, 1.35)[lod]; card(k, 'shrub', q, g, tang(g, rng.uniform(0, 6)), h * 1.05, h, (0, 0, .25), rng.uniform(-.15, .15))
@plant('oleander', 2)
def oleander(k, rng, lod):
    core(k, (.68, .68, .86), (0, 0, 1.14)); C = (0, 0, 1.15)
    for i in range((9, 5)[lod]): a = i * 2.39996; k.sweep('Bark', [V((math.cos(a) * .10, math.sin(a) * .10, 0)), V((math.cos(a) * .22, math.sin(a) * .22, .5)), V((math.cos(a) * .45, math.sin(a) * .45, 1.2))], [.022, .018, .010], 4 if not lod else 3, 1, cap=False)
    canopy(k, rng, 'oleander', (250, 76)[lod], C, (.98, .98, 1.12), (.64, 1.05)[lod], lod, -.94, (.84, 1.02), aspect=1.0)
    for d in sphere_dirs((40, 16)[lod], rng, -.25, .35):
        p = V(C) + V((d.x * 1.02, d.y * 1.02, d.z * 1.22)); 
        for j in range((4, 2)[lod]): bloom(k, p + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * .055, (d + V((0, 0, .5)) + V((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * .4), .046 * (1, 1.6)[lod], rng, 5 if not lod else 3)
@plant('bougainvillea_hedge', 2)
def bougainvillea_hedge(k, rng, lod):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1 if not lod else 0, use_grid_fill=True); bm.transform(T(0, 0, .56) @ Matrix.Diagonal((2.0, .52, 1.12, 1))); leafy(k, bm, (0, 0, .5)); nx = (15, 6)[lod]; sz = (.42, .78)[lod]
    def put(p, d, h): g = (V(d) + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.3, 1))) * .55).normalized(); card(k, 'shrub', p, g, tang(g, rng.uniform(0, 6)), h * 1.05, h, (p[0], 0, .45), rng.uniform(-.15, .15))
    for i in range(nx):
        x = -1 + 2 * (i + .5) / nx
        for s in (-1, 1):
            for j in range((7, 3)[lod]): z = .02 + 1.12 * (j + rng.uniform(.1, .9)) / (7, 3)[lod]; put(V((x + rng.uniform(-.08, .08), s * (.22 + rng.uniform(-.03, .05)), z)), (0, s, .30), sz * rng.uniform(.8, 1.1))
        for s in (-.8, 0, .8, -.4, .4)[:(5, 3)[lod]]: put(V((x + rng.uniform(-.1, .1), s * .26, 1.06 + rng.uniform(-.04, .05))), (rng.uniform(-.6, .6), s * .7, .8), sz * rng.uniform(.75, 1.05))
    for i in range((190, 60)[lod]):
        side = rng.choice((-1, 1, 0, -1, 1)); x = rng.uniform(-1, 1); d = V((0, side, .4)) if side else V((0, 0, 1)); p = V((x, side * rng.uniform(.44, .56), rng.uniform(.25, 1.25))) if side else V((x, rng.uniform(-.35, .35), rng.uniform(1.30, 1.48)))
        bloom(k, p, d + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.3, .6))) * .5, rng.uniform(.040, .058) * (1, 1.7)[lod], rng, 3)
def blades(k, rng, c, n, h, spread, seg, w=.0055, mat='GrassBlade'):
    for i in range(n):
        a = rng.uniform(0, 2 * PI); e = rad(rng.uniform(50, 88)); L = h * rng.uniform(.65, 1.15); r0 = rng.uniform(0, spread); hd = V((math.cos(a), math.sin(a), 0)); s = V((-hd.y, hd.x, 0)); p = V(c) + V((math.cos(a + rng.uniform(-.8, .8)), math.sin(a + rng.uniform(-.8, .8)), 0)) * r0; bend_ = rad(rng.uniform(35, 105)); prev = None; N0 = (V((0, 0, 1)) + hd * .5).normalized()
        for j in range(seg + 1):
            t = j / seg; ww = w * (1 - t * .95) if j < seg else 0; row = [k.vert(p - s * ww, N0 - s * .3), k.vert(p + s * ww, N0 + s * .3)] if ww else [k.vert(p, N0)]
            if prev: 
                if ww: k.face((prev[0], prev[1], row[1], row[0]), ((0, t - 1 / seg), (1, t - 1 / seg), (1, t), (0, t)), mat, N0)
                else: k.face((prev[0], prev[1], row[0]), ((0, t - 1 / seg), (1, t - 1 / seg), (.5, 1)), mat, N0)
            prev = row; ee = e - bend_ * t**1.4; p = p + (hd * math.cos(ee) + V((0, 0, math.sin(ee)))) * (L / seg)
@plant('grass_tuft', 2)
def grass_tuft(k, rng, lod): blades(k, rng, (0, 0, 0), (190, 60)[lod], .74, .08, (3, 2)[lod], (.0068, .0135)[lod])
@plant('planter_round', 2, 36)
def planter_round(k, rng, lod):
    k.lathe('Concrete', [(0, 0), (0, .440), (.030, .452), (.10, .470), (.50, .575), (.520, .600), (.530, .612), (.640, .612), (.655, .600), (.655, .540), (.645, .530), (.560, .520)], None, 28); bm = bmesh.new(); bmesh.ops.create_circle(bm, cap_ends=True, segments=20 if not LOD else 10, radius=.53); k.add(bm, 'Soil', T(0, 0, .585)); refresh(k)
    agave_at(k, rng, (0, 0, .58), .52, (20, 10)[lod], (5, 2)[lod], not lod)
    for i in range(5): a = i * 2 * PI / 5 + .3; c = V((math.cos(a) * .37, math.sin(a) * .37, .58)); blades(k, rng, c, (20, 7)[lod], .30, .05, 2, (.0055, .011)[lod])
    for i in range((34, 12)[lod]): a = rng.uniform(0, 2 * PI); r = rng.uniform(.38, .50); h = rng.uniform(.06, .15); c = V((math.cos(a) * r, math.sin(a) * r, .585 + h)); bloom(k, c, V((math.cos(a) * .4, math.sin(a) * .4, 1)), .034 * (1, 1.6)[lod], rng, 5 if not lod else 3)
    for i in range((22, 9)[lod]): a = i * 2 * PI / (22, 9)[lod]; g = V((math.cos(a) * .55, math.sin(a) * .55, .75)); card(k, 'box', V((math.cos(a) * .40, math.sin(a) * .40, .575)), g, (-math.sin(a), math.cos(a), 0), .24 * (1, 1.4)[lod], .20, (0, 0, .5), -.1)

# mesquite street tree: three leaning stems, spreading umbrella crown of feathery cards
def mesquite_skeleton(rng):
    segs, tips = [], []
    def grow(p, d, L, r, depth, up):
        n = 4; pts = [V(p)]; dd = V(d).normalized()
        for i in range(n): dd = (dd + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.6, 1))) * .16 + V((0, 0, up))).normalized(); pts.append(pts[-1] + dd * (L / n))
        segs.append((pts, r, r * .62, depth))
        if depth == 0: tips.append((pts[-1], dd)); tips.append((pts[2], dd)); return
        kids = 3 if depth > 1 else 2; a0 = rng.uniform(0, 6)
        for i in range(kids):
            s = tang(dd, a0 + i * 2 * PI / kids + rng.uniform(-.4, .4)); nd = (dd * .72 + s * .78 + V((0, 0, -.05))).normalized(); nd.z = max(nd.z, -.02); grow(pts[-1] - dd * L * .04, nd, L * rng.uniform(.62, .78), r * .56, depth - 1, .02)
        if depth > 1: s = tang(dd, a0 + 1); grow(pts[2], (dd * .5 + s).normalized(), L * .55, r * .42, depth - 2 if depth > 2 else 0, .02)
    for i, (a, lean, L) in enumerate(((.4, .42, 1.75), (2.5, .55, 1.60), (4.5, .34, 1.95))): grow(V((math.cos(a) * .09, math.sin(a) * .09, 0)), V((math.cos(a) * lean, math.sin(a) * lean, 1)), L, .120, 3, .05)
    return segs, tips
@plant('tree_mesquite', 3)
def tree_mesquite(k, rng, lod):
    segs, tips = mesquite_skeleton(random.Random(12)); top = max(p.z for p, d in tips); sc = 5.35 / top; C = V((0, 0, 3.4)); S = lambda p: V((p.x * sc, p.y * sc, p.z * sc))
    for pts, r0, r1, depth in segs:
        if depth < (0, 2, 3)[lod]: continue
        q = [S(p) for p in pts]; q = q if lod == 0 else [q[0], q[2], q[4]] if lod == 1 else [q[0], q[4]]; m = len(q) - 1; sides = ((4, 5, 7, 10), (3, 3, 4, 6), (3, 3, 3, 4))[lod][depth]
        k.sweep('Bark', q, [lerp(r0, r1, i / m) * (1.35 if depth == 3 and i == 0 else 1) for i in range(m + 1)], sides, max(1, round(2 * PI * r0)), 0, 1, 0, cap=False)
    n = (len(tips) * 8, 170, 56)[lod]; size = (.74, 1.75, 2.8)[lod]; print('mesquite tips', len(tips))
    order = list(range(len(tips))); rng.shuffle(order)
    for i in range(n):
        p, d = tips[order[i % len(order)]]; p = S(p) + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.5, .5))) * (.40 if lod == 0 else .25); o = (p - V((0, 0, 2.6))).normalized(); g = (o * .55 + d * .35 + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.55, .75))) * .75).normalized(); h = size * rng.uniform(.8, 1.15); w = h * 1.12; card(k, 'mesquite', p - g * h * .25, g, tang(g, rng.uniform(0, 6.28)), w, h, V((0, 0, 2.5)), rng.uniform(-.22, .10), 1, .88, .22)
    m = (300, 60, 14)[lod]                                                                                  # fill the dome between the branch clumps
    for d in sphere_dirs(m, rng, .02, .25):
        p = V((.1, 0, 3.15)) + V((d.x * 2.55, d.y * 2.35, d.z * 1.75)) * rng.uniform(.72, 1.0); g = (d + V((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.5, .7))) * .8).normalized(); h = size * rng.uniform(.85, 1.15); card(k, 'mesquite', p - g * h * .3, g, tang(g, rng.uniform(0, 6.28)), h * 1.12, h, V((0, 0, 2.5)), rng.uniform(-.22, .10), 1, .88, .22)

# ------------------------------------------------------------------ more street furniture
def panel(k, mat, w, h, c, n=(0, -1, 0)):
    """Single quad with 0..1 UVs, facing n (-Y, +Y, +X or -X), upright."""
    n = V(n); r = V((0, 0, 1)).cross(n); c = V(c); u = V((0, 0, 1)); k.quad(mat, [c - r * w / 2 - u * h / 2, c + r * w / 2 - u * h / 2, c + r * w / 2 + u * h / 2, c - r * w / 2 + u * h / 2], nrm=n)
@prop('recycle_bin')
def recycle_bin():
    k = Kit(); k.prism('SteelDark', rrect(.52, .52, .05, 2), 0, .06, 'Z'); k.prism('PaintBlue', rrect(.58, .58, .06, 3), .06, 1.02, 'Z', .006); k.prism('PaintBlue', rrect(.62, .62, .075, 3), 1.02, 1.06, 'Z', .008)
    k.hull('PaintBlue', [(x * a, y * a, z) for a, z in ((.295, 1.06), (.285, 1.10), (.20, 1.17)) for x in (-1, 1) for y in (-1, 1)], .012, seg=2)
    k.lathe('Steel', [(0, .118), (.012, .126), (.018, .126), (.022, .112), (.004, .100)], T(0, -.290, .86) @ R(rad(90), 0, 0), 20); k.lathe('PlasticBlack', [(.004, .104), (.004, 0)], T(0, -.290, .86) @ R(rad(90), 0, 0), 20)
    for a, b, w, h in ((-.262, .42, .006, .70), (.262, .42, .006, .70)): k.box('PlasticBlack', (w, .006, h), (a, -.289, b))
    for z in (.07, .77): k.box('PlasticBlack', (.53, .006, .006), (0, -.289, z))
    k.box('Steel', (.030, .022, .055), (.215, -.298, .50), .004); k.cyl('SteelDark', (.215, -.308, .505), (.215, -.313, .505), .008, seg=8)
    for z in (.18, .64): k.cyl('Steel', (-.274, -.297, z - .045), (-.274, -.297, z + .045), .009, seg=8)
    panel(k, 'PaintWhite', .34, .34, (0, -.2925, .42)); k.box('PaintGreen', (.36, .003, .36), (0, -.2905, .42))
    for s in (-1, 1): panel(k, 'PaintWhite', .34, .34, (s * .2925, 0, .62), (s, 0, 0)); k.box('PaintGreen', (.003, .36, .36), (s * .2905, 0, .62))
    return [P('recycle_bin', k)]
NB = .05
@prop('newspaper_box')
def newspaper_box():
    b = Kit(); b.box('SteelDark', (.40, .40, .014), (0, 0, .007), .003); b.box('SteelDark', (.15, .15, NB - .014), (0, 0, .014 + (NB - .014) / 2), .003); b.bolts('Galvanised', [(x * .155, y * .155, .014) for x in (-1, 1) for y in (-1, 1)], (0, 0, 1), .014, .014)
    k = Kit(); k.box('SteelDark', (.15, .15, .36), (0, 0, NB + .18), .006); k.box('SteelDark', (.36, .32, .02), (0, 0, .41), .003)
    body = [(-.20, .42), (.20, .42), (.20, 1.02), (.17, 1.06), (-.135, 1.06), (-.20, .99)]
    k.prism('PaintRed', rpoly(body, .012, 1), -.235, .235, 'X', .006)
    k.hull('PaintRed', [(x, y, z) for x in (-.175, .175) for y, z in ((.12, 1.055), (-.06, 1.055), (.12, 1.215), (-.045, 1.215))], .012, seg=2); panel(k, 'PaintWhite', .30, .13, (0, -.0555, 1.135))
    k.box('PaintRed', (.43, .022, .50), (0, -.208, .695), .008); panel(k, 'PaintWhite', .34, .30, (0, -.2085 - .0115, .755)); k.box('SteelDark', (.375, .006, .335), (0, -.2172, .755)); k.box('Glass', (.35, .004, .31), (0, -.2235, .755))
    for x in (-.181, .181): k.box('Steel', (.014, .010, .345), (x, -.2235, .755), .002)
    for z in (.590, .920): k.box('Steel', (.376, .010, .014), (0, -.2235, z), .002)
    k.box('Steel', (.22, .020, .030), (0, -.235, .505), .005); 
    for x in (-.09, .09): k.box('Steel', (.02, .03, .02), (x, -.225, .505))
    k.box('Steel', (.13, .09, .20), (.11, -.075, 1.145), .008); k.box('SteelDark', (.05, .012, .008), (.11, -.1215, 1.205)); k.cyl('Steel', (.11, -.118, 1.14), (.11, -.136, 1.14), .017, seg=10); k.box('SteelDark', (.06, .01, .04), (.11, -.1205, 1.085), .002)
    for z in (.50, .90): k.cyl('SteelDark', (-.236, -.205, z - .05), (-.236, -.205, z + .05), .009, seg=6)
    return [P('newspaper_box', b), P('Break', k, (0, 0, NB), 'newspaper_box')]
@prop('mailbox')
def mailbox():
    k = Kit(); n = 9 if not LOD else 4; hw, dy = .265, .29; arc = [(dy * math.cos(a), .93 + .315 * math.sin(a)) for a in lin(0, PI, n)]
    k.prism('PaintBlue', [(-dy, .24), (dy, .24)] + arc, -hw, hw, 'X', .010)
    k.prism('PaintBlue', [(-dy - .012, .88), (dy + .012, .88), (dy + .012, .93)] + [((dy + .012) * math.cos(a), .93 + .327 * math.sin(a)) for a in lin(0, PI, n)][1:], -hw - .012, -hw + .03, 'X', .004, sym=True)
    for x in (-1, 1):
        for y in (-1, 1): k.hull('PaintBlue', [(x * (hw - .015 + a * .012), y * (dy - .02), .24) for a in (0, 1)] + [(x * (hw - .06), y * (dy - .02), .24), (x * (hw - .015), y * (dy - .07), .24), (x * (hw - .005), y * (dy - .015), 0), (x * (hw - .050), y * (dy - .015), 0), (x * (hw - .005), y * (dy - .060), 0)], .003); k.box('SteelDark', (.09, .09, .012), (x * (hw - .035), y * (dy - .045), .006), .002)
    k.box('PaintBlue', (.50, .05, .05), (0, 0, .245)); k.box('PaintBlue', (2 * hw - .10, .03, .035), (0, -dy - .008, .885), .006)
    M = T(0, -.232, 1.085) @ R(rad(-38), 0, 0); k.add(bm_box(.40, .020, .150, .008, 2), 'PaintBlue', M); k.add(bm_box(.24, .030, .024, .006, 1), 'PaintBlue', M @ T(0, -.02, -.045)); k.add(bm_box(.425, .006, .175), 'PlasticBlack', M @ T(0, .006, 0))
    panel(k, 'PaintWhite', .36, .20, (0, -dy - .0115, .70)); panel(k, 'PaintWhite', .20, .12, (0, -dy - .0115, .50))
    for s in (-1, 1): panel(k, 'PaintWhite', .34, .22, (s * (hw + .0015), 0, .74), (s, 0, 0))
    k.box('PaintBlue', (.40, .012, .46), (0, dy + .006, .52), .006); k.box('Steel', (.035, .014, .06), (.145, dy + .016, .55), .003); k.cyl('SteelDark', (.145, dy + .02, .55), (.145, dy + .027, .55), .009, seg=8)
    for z in (.36, .68): k.cyl('PaintBlue', (-.205, dy + .014, z - .05), (-.205, dy + .014, z + .05), .010, seg=6)
    return [P('mailbox', k)]
PB = .12
@prop('parking_meter')
def parking_meter():
    b = Kit(); b.lathe('Galvanised', [(0, .095), (.010, .095), (.014, .088), (.014, .044), (.100, .042), (.104, .036), (PB, .036), (PB, .026)], seg=14); b.lathe('SteelDark', [(PB, .026), (PB - .05, .024), (PB - .05, 0)], seg=14); ring_bolts(b, 'SteelDark', (0, 0, .013), .070, 4, .010, .010, .78)
    k = Kit(); k.lathe('SteelDark', [(PB, 0), (PB, .030)], seg=14); k.lathe('Galvanised', [(PB, .030), (1.10, .030)], seg=14); k.lathe('SteelDark', [(1.06, .030), (1.065, .042), (1.11, .046), (1.13, .058), (1.145, .058)], seg=14)
    out = rpoly([(-.085, 1.145), (.085, 1.145), (.100, 1.19), (.100, 1.36), (.088, 1.44), (.045, 1.50), (-.045, 1.50), (-.088, 1.44), (-.100, 1.36), (-.100, 1.19)], .02, 2); k.prism('SteelDark', out, -.065, .065, 'Y', .010, seg=2)
    k.prism('Plastic', rpoly([(-.072, 1.17), (.072, 1.17), (.080, 1.20), (.080, 1.35), (.070, 1.425), (.036, 1.472), (-.036, 1.472), (-.070, 1.425), (-.080, 1.35), (-.080, 1.20)], .015, 2), -.074, -.060, 'Y', .004)
    k.box('PlasticBlack', (.118, .010, .080), (0, -.075, 1.395), .004); panel(k, 'Screen', .098, .060, (0, -.0808, 1.395)); k.box('SteelDark', (.052, .010, .010), (-.035, -.078, 1.320)); k.box('PlasticBlack', (.062, .016, .030), (.030, -.078, 1.316), .004); k.box('SteelDark', (.005, .006, .030), (-.040, -.078, 1.275), 0)
    for i in range(3): k.cyl(('PaintGreen', 'PaintRed', 'PaintBlue')[i], (-.04 + .04 * i, -.073, 1.225), (-.04 + .04 * i, -.082, 1.225), .011, .010, 10)
    k.box('SteelDark', (.12, .012, .15), (0, .066, 1.27), .004); k.cyl('Steel', (.03, .07, 1.27), (.03, .078, 1.27), .012, seg=8); panel(k, 'Reflective', .11, .05, (0, .0725, 1.40), (0, 1, 0))
    return [P('parking_meter', b), P('Break', k, (0, 0, PB), 'parking_meter')]
@prop('utility_box')
def utility_box():
    k = Kit(); k.box('Concrete', (1.45, .95, .12), (0, 0, .06), .015); k.box('PaintGreen', (1.22, .70, 1.28), (0, 0, .76), .010); k.box('PaintGreen', (1.30, .78, .05), (0, 0, 1.425), .010); k.hull('PaintGreen', [(x * a, y * b, z) for a, b, z in ((.64, .38, 1.45), (.50, .24, 1.50)) for x in (-1, 1) for y in (-1, 1)], .006)
    for s in (-1, 1): k.box('PaintGreen', (.575, .022, 1.14), (s * .293, -.356, .75), .006); k.box('PaintGreen', (.575, .022, 1.14), (s * .293, .356, .75), .006)
    for y, d in ((-.372, -1), (.372, 1)):
        k.box('SteelDark', (.035, .03, .16), (.045, y, .78), .004); k.box('Steel', (.022, .045, .022), (.045, y + d * .02, .74), .003)
        for z in (.30, .75, 1.20):
            for x in (-.588, .588): k.cyl('PaintGreen', (x, y - d * .006, z - .05), (x, y - d * .006, z + .05), .011, seg=6)
        for i in range(6 if not LOD else 0):
            for x in (-.293, .293): k.hull('PaintGreen', [(x + s * .16, y - d * .006, 1.10 + i * .032 + a) for s in (-1, 1) for a in (0, .022)] + [(x + s * .16, y + d * .012, 1.10 + i * .032) for s in (-1, 1)])
    panel(k, 'PaintYellow', .17, .17, (-.293, -.3685, .84)); panel(k, 'PaintWhite', .17, .10, (-.293, -.3685, .68))
    for s in (-1, 1): k.box('Steel', (.05, .05, .02), (s * .55, 0, 1.505), .004); k.torus('Steel', .032, .008, T(s * .55, 0, 1.545) @ R(rad(90), 0, 0), 12, 5)
    k.bolts('Galvanised', [(x * .66, y * .40, .12) for x in (-1, 1) for y in (-1, 1)], (0, 0, 1), .018, .018); k.box('Galvanised', (1.26, .74, .022), (0, 0, .131), .003)
    return [P('utility_box', k)]
@prop('traffic_cone')
def traffic_cone():
    k = Kit(); k.prism('Rubber', rpoly([(-.19, -.13), (-.13, -.19), (.13, -.19), (.19, -.13), (.19, .13), (.13, .19), (-.13, .19), (-.19, .13)], .02, 1), 0, .034, 'Z', .008); k.lathe('PaintOrange', [(.034, .160), (.042, .158), (.058, .140), (.066, .1385), (.712, .033), (.722, .026), (.722, .016), (.70, .014), (.60, .030)], seg=22)
    def rr(z): return lerp(.1385, .033, (z - .066) / (.712 - .066))
    for z0, z1 in ((.30, .40), (.48, .60)): k.lathe('Reflective', [(z0, rr(z0) + .0002), (z0, rr(z0) + .0022), (z1, rr(z1) + .0022), (z1, rr(z1) + .0002)], seg=22)
    return [P('traffic_cone', k)]
@prop('barrier_plastic')
def barrier_plastic():
    k = Kit(); pr = [(-.235, 0), (-.235, .10), (-.205, .20), (-.105, .55), (-.075, .62), (-.075, .90), (-.055, .935), (.055, .935), (.075, .90), (.075, .62), (.105, .55), (.205, .20), (.235, .10), (.235, 0)]
    L = .86; k.prism('PaintOrange', rpoly(pr, .018, 1), -L, L, 'X', .016, seg=2)
    for x in (-.62, -.21, .21, .62):
        for s in (-1, 1): k.hull('PaintOrange', [(x + a, s * y, z) for a in (-.055, .055) for y, z in ((.170, .24), (.100, .535), (.090, .30))] + [(x + a, s * (y + .022), z) for a in (-.035, .035) for y, z in ((.180, .26), (.112, .52))], .006)
    for s in (-1, 1):
        for x in (-.41, .41): k.box('PlasticBlack', (.26, .012, .085), (x, s * .231, .055), .006)
        for x in (-.55, 0, .55): panel(k, 'Reflective', .20, .10, (x, s * .0765, .77), (0, s, 0))
    for i, z in enumerate((.18, .42, .66)): k.box('PaintOrange', (.09, .085, .07), (L + .035, 0, z), .010); k.box('PaintOrange', (.09, .085, .07), (-L - .035, 0, z + .085), .010)
    k.cyl('PlasticBlack', (0, 0, .93), (0, 0, .955), .055, .050, 12); k.cyl('PlasticBlack', (.60, -.20, .155), (.60, -.236, .145), .030, .026, 10); k.cyl('Galvanised', (L + .05, 0, .12), (L + .05, 0, .80), .014, seg=8)
    return [P('barrier_plastic', k)]
@prop('barrier_concrete')
def barrier_concrete():
    k = Kit(); pr = [(-.305, 0), (-.305, .075), (-.180, .330), (-.085, .79), (-.070, .81), (.070, .81), (.085, .79), (.180, .330), (.305, .075), (.305, 0)]; L = 1.5; xs = [-L, -1.06, -.64, .64, 1.06, L]
    for a, b, lift in ((-L, -1.06, 0), (-1.06, -.64, 1), (-.64, .64, 0), (.64, 1.06, 1), (1.06, L, 0)):                               # forklift slots through the base
        q = pr if not lift else [(-.28, .075 + .05), (-.180, .330), (-.085, .79), (-.070, .81), (.070, .81), (.085, .79), (.180, .330), (.28, .075 + .05)]
        bm = bm_prism(q, a, b); bmesh.ops.delete(bm, geom=[f for f in bm.faces if abs(f.normal.z) > .99 and not (abs(f.calc_center_median().z) > L - .01)], context='FACES'); k.add(bm, 'Concrete', AXES['X'])
        if lift: 
            for x, d in ((a, 1), (b, -1)): k.quad('Concrete', [(x, -.305, 0), (x, .305, 0), (x, .28, .125), (x, -.28, .125)], nrm=(d, 0, 0)); k.bm.faces.ensure_lookup_table(); k.bm.faces[-1][k.bm.faces.layers.int.get('keepuv')] = 0
            for x, d in ((a, 1), (b, -1)): k.quad('Concrete', [(x, -.305, .075), (x, -.28, .125), (x, -.2555, .176), (x, -.2805, .125)], nrm=(d, 0, 0)) if False else None
    for s in (-1, 1):
        for z in (.22, .58): k.tube('SteelDark', [(s * (L - .02), -.045, z), (s * (L + .055), -.045, z), (s * (L + .075), -.02, z), (s * (L + .075), .02, z), (s * (L + .055), .045, z), (s * (L - .02), .045, z)], .011, 6)
        for x in (-1.2, 0, 1.2): k.box('PaintYellow', (.10, .012, .06), (x, s * .1075, .70), .003, (s * rad(11.5), 0, 0)); 
        for x in (-1.2, 0, 1.2): k.box('Reflective', (.088, .004, .048), (x, s * .1150, .70), 0, (s * rad(11.5), 0, 0))
    for x in (-.85, .85): k.tube('SteelDark', arc_pts((x, 0, .80), .05, .05, 0, PI, 7), .010, 6)
    return [P('barrier_concrete', k)]
def sq_post(k, mat, h, s=.048, holes=True, x=0.0, y=0.0):
    k.box(mat, (s, s, h), (x, y, h / 2), .003)
    if not LOD and holes:
        for i in range(int(h / .16)): k.cyl('PlasticBlack', (x, y - s / 2 - .0006, .10 + i * .16), (x, y - s / 2, .10 + i * .16), .0075, seg=6)
def blade(k, w, h, c, yaw, mat='PaintGreen'):
    M = T(c) @ R(0, 0, yaw); k.add(bm_prism(rrect(w, h, .022, 2), -.004, .004), mat, M @ AXES['Y']); 
    for s in (-1, 1):
        i = rrect(w - .022, h - .022, .014, 2); o = rrect(w - .036, h - .036, .010, 2); bm = bmesh.new(); a = [bm.verts.new((p[0], 0, p[1])) for p in i]; b = [bm.verts.new((p[0], 0, p[1])) for p in o]; n = len(a)
        for j in range(n):
            f = bm.faces.new((a[j], a[(j + 1) % n], b[(j + 1) % n], b[j])); f.normal_update()
            if f.normal.y * s < 0: f.normal_flip()
        k.add(bm, 'Reflective', M @ T(0, s * .0048, 0))
@prop('street_sign_post')
def street_sign_post():
    k = Kit(); sq_post(k, 'Galvanised', 3.28); k.box('Galvanised', (.062, .062, .30), (0, 0, .15), .004); k.bolts('SteelDark', [(0, -.031, .10), (0, -.031, .22)], (0, -1, 0), .010, .008)
    blade(k, .92, .23, (0, 0, 3.40), 0); blade(k, .80, .23, (0, 0, 3.16), PI / 2); k.box('Galvanised', (.07, .07, .03), (0, 0, 3.285), .004)
    k.prism('PaintWhite', rrect(.305, .457, .03, 2), -.032, -.029, 'Y', M=T(0, 0, 2.25)); k.prism('Galvanised', rrect(.305, .457, .03, 2), -.029, -.0275, 'Y', M=T(0, 0, 2.25)); panel(k, 'Reflective', .275, .427, (0, -.0328, 2.25))
    k.prism('PaintWhite', rrect(.305, .200, .02, 2), -.032, -.0275, 'Y', M=T(0, 0, 1.88)); panel(k, 'PaintRed', .275, .05, (0, -.0328, 1.93)); k.bolts('Steel', [(0, -.033, z) for z in (2.40, 2.10, 1.84)], (0, -1, 0), .009, .006)
    return [P('street_sign_post', k)]
def text_mesh(k, mat, txt, size, M):
    cu = bpy.data.curves.new('t', 'FONT'); cu.body = txt; cu.size = size; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.resolution_u = 5 if not LOD else 2; cu.offset = size * .018; ob = bpy.data.objects.new('t', cu); bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg)); bm = bmesh.new(); bm.from_mesh(me); bpy.data.objects.remove(ob); bpy.data.meshes.remove(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4); bmesh.ops.dissolve_limit(bm, angle_limit=rad(1), verts=bm.verts, edges=bm.edges); bmesh.ops.triangulate(bm, faces=bm.faces)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0: f.normal_flip()
    k.add(bm, mat, M)
@prop('stop_sign')
def stop_sign():
    k = Kit(); sq_post(k, 'Galvanised', 2.92); k.box('Galvanised', (.062, .062, .30), (0, 0, .15), .004); c = 2.50; r = .381 / math.cos(PI / 8); oc = lambda rr: [(rr * math.cos(PI / 8 + i * PI / 4), rr * math.sin(PI / 8 + i * PI / 4)) for i in range(8)]
    k.prism('PaintRed', oc(r), -.0320, -.0290, 'Y', M=T(0, 0, c)); k.prism('Galvanised', oc(r), -.0290, -.0262, 'Y', M=T(0, 0, c))
    o, i = oc(r * .972), oc(r * .915); bm = bmesh.new(); a = [bm.verts.new((p[0], -.0326, c + p[1])) for p in o]; b = [bm.verts.new((p[0], -.0326, c + p[1])) for p in i]
    for j in range(8):
        f = bm.faces.new((a[j], a[(j + 1) % 8], b[(j + 1) % 8], b[j])); f.normal_update()
        if f.normal.y > 0: f.normal_flip()
    k.add(bm, 'Reflective'); text_mesh(k, 'Reflective', 'STOP', .335, T(0, -.0328, c) @ R(rad(90), 0, 0) @ Matrix.Diagonal((.80, 1.05, 1, 1))); k.bolts('Steel', [(0, -.0325, c + s * .29) for s in (-1, 1)], (0, -1, 0), .009, .006)
    return [P('stop_sign', k)]
@prop('bike_rack')
def bike_rack():
    k = Kit()
    for y in (-.28, .28): k.box('Steel', (1.90, .06, .012), (0, y, .006), .003); k.bolts('SteelDark', [(x, y, .012) for x in (-.88, .88, -.30, .30)], (0, 0, 1), .012, .010)
    for x in (-.72, 0, .72):
        arc = [V((x, -.28, .012)), V((x, -.28, .30)), V((x, -.28, .58))] + [V((x, .28 * -math.cos(a), .58 + .26 * math.sin(a))) for a in lin(0, PI, 9 if not LOD else 5)][1:-1] + [V((x, .28, .58)), V((x, .28, .30)), V((x, .28, .012))]; k.tube('Steel', arc, .0255, 10)
        k.cyl('Steel', (x, -.28, .40), (x, .28, .40), .016, seg=8)
        for y in (-.28, .28): k.lathe('Steel', [(.012, .050), (.020, .050), (.030, .034), (.034, .026)], T(x, y, 0), 10)
    return [P('bike_rack', k)]
@prop('vending_machine')
def vending_machine():
    k = Kit(); W, D, H = .96, .84, 1.83; w = W / 2; d = D / 2; m = 'PaintRed'
    for s in (-1, 1): k.box(m, (.035, D - .04, H - .10), (s * (w - .0175), .02, .06 + (H - .10) / 2), .008)
    k.box(m, (W, D - .04, .06), (0, .02, H - .03), .010); k.box(m, (W, D - .04, .05), (0, .02, .085), .006); k.box('SteelDark', (W - .10, D - .14, .06), (0, .02, .03)); k.box(m, (W - .06, .02, H - .14), (0, d - .015, H / 2))
    x0, x1, z0, z1 = -w + .035, .235, .46, H - .10; yf = -d + .02                                             # front frame around the window
    k.box('PlasticBlack', (W - .02, .05, .36), (0, yf, .28), .008); k.box(m, (W - .02, .05, .13), (0, yf, H - .095), .010); k.box('PlasticBlack', (.045, .05, z1 - z0 - .05), (x0 + .012, yf, (z0 + z1) / 2 - .02), .004); k.box('PlasticBlack', (w - x1 - .01, .05, z1 - z0 - .05), ((x1 + w) / 2 - .005, yf, (z0 + z1) / 2 - .02), .008)
    panel(k, 'LightPanel', W - .14, .085, (0, yf - .0255, H - .095)); cx = (x0 + x1) / 2 + .02; gw = x1 - x0 - .06; k.box('Glass', (gw + .02, .008, z1 - z0 - .04), (cx, yf - .002, (z0 + z1) / 2 - .02))
    panel(k, 'PaintWhite', gw + .08, z1 - z0, (cx, d - .03, (z0 + z1) / 2)); panel(k, 'LightPanel', .05, z1 - z0 - .10, (x0 + .05, yf + .06, (z0 + z1) / 2), (0, 1, 0))
    for s, x in ((1, x0 + .005), (-1, x1 - .005)): panel(k, 'PaintWhite', D - .14, z1 - z0, (x, 0, (z0 + z1) / 2), (s, 0, 0))
    k.quad('PlasticBlack', [(x0, yf, z0 - .005), (x1, yf, z0 - .005), (x1, d - .03, z0 - .005), (x0, d - .03, z0 - .005)], nrm=(0, 0, 1)); k.quad('LightPanel', [(x0, yf + .04, z1), (x1, yf + .04, z1), (x1, d - .10, z1), (x0, d - .10, z1)], nrm=(0, 0, -1))
    cols = ('PaintRed', 'PaintBlue', 'PaintYellow', 'PaintGreen', 'PaintOrange', 'PaintWhite'); ns = 5
    for i in range(ns):
        z = z0 + .035 + i * (z1 - z0 - .06) / ns; k.box('Plastic', (gw, .50, .014), (cx, .03, z)); k.box('PaintWhite', (gw, .006, .030), (cx, -.222, z + .004))
        for j in range(6):
            x = cx - gw / 2 + .052 + j * (gw - .104) / 5; c = cols[(i * 2 + j // 2) % 6]
            if i < 3: k.lathe(c, [(z + .010, .030), (z + .135, .030), (z + .155, .024), (z + .160, 0)], T(x, -.175, 0), 8)
            else: k.box(c, (.075, .030, .13), (x, -.185, z + .080), 0, (rad(-6), 0, 0))
    xp = (x1 + w) / 2; yp = yf - .026; k.box('PlasticBlack', (.15, .010, .13), (xp, yp, 1.52), .003); panel(k, 'Screen', .13, .09, (xp, yp - .0058, 1.53))
    for i in range(4):
        for j in range(3): k.box('Plastic', (.028, .008, .020), (xp - .038 + j * .038, yp, 1.40 - i * .030), 0 if LOD else .002)
    k.box('Steel', (.085, .012, .050), (xp, yp, 1.20), .003); k.box('PlasticBlack', (.060, .008, .010), (xp, yp - .006, 1.205)); k.box('Steel', (.05, .012, .05), (xp, yp, 1.10), .003); k.box('PlasticBlack', (.006, .006, .03), (xp, yp - .006, 1.10)); k.box('SteelDark', (.07, .014, .06), (xp, yp, .62), .004)
    k.box('SteelDark', (.50, .012, .17), (cx, yf - .026, .26), .006); k.box('PlasticBlack', (.46, .010, .13), (cx, yf - .031, .262), .004)
    return [P('vending_machine', k)]
@prop('atm')
def atm():
    k = Kit(); w = .36; side = rpoly([(-.36, .05), (.38, .05), (.38, 1.56), (-.18, 1.56), (-.20, 1.16), (-.36, .98)], .02, 2); k.prism('PaintBlue', side, -w, w, 'X', .012, seg=2); k.box('SteelDark', (.66, .68, .05), (0, .01, .025), .004)
    for s in (-1, 1): k.prism('PlasticBlack', rpoly([(-.385, .06), (.02, .06), (.02, 1.60), (-.31, 1.60), (-.31, 1.16), (-.385, 1.00)], .02, 2), s * (w - .001), s * (w + .035), 'X', .006) if s > 0 else k.prism('PlasticBlack', rpoly([(-.385, .06), (.02, .06), (.02, 1.60), (-.31, 1.60), (-.31, 1.16), (-.385, 1.00)], .02, 2), -w - .035, -w + .001, 'X', .006)
    k.box('PlasticBlack', (.70, .46, .30), (0, .12, 1.72), .02); panel(k, 'LightPanel', .62, .22, (0, -.1115, 1.72)); k.box('SteelDark', (.50, .30, .04), (0, .12, 1.575))
    M = T(0, -.195, 1.355) @ R(rad(-3), 0, 0); k.add(bm_box(.52, .03, .34, .008, 1), 'PlasticBlack', M); bm = bmesh.new(); l = bm.loops.layers.uv.new('UVMap'); f = bm.faces.new([bm.verts.new(p) for p in ((-.18, -.0158, -.125), (.18, -.0158, -.125), (.18, -.0158, .135), (-.18, -.0158, .135))]); [setattr(lp[l], 'uv', u) for lp, u in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1)))]; k.add(bm, 'Screen', M, keepuv=True)
    for s in (-1, 1):
        for i in range(4): k.add(bm_box(.030, .010, .022, .002), 'Steel', M @ T(s * .215, -.016, -.09 + i * .062))
    M = T(0, -.282, 1.082) @ R(rad(-41.6), 0, 0); k.add(bm_box(.60, .03, .22, .006, 1), 'SteelDark', M); k.add(bm_box(.19, .012, .150, .003, 1), 'Steel', M @ T(-.10, -.017, 0))
    for i in range(4):
        for j in range(4): k.add(bm_box(.030, .010, .024, .002), ('Plastic', 'Plastic', 'Plastic', ('PaintRed', 'PaintYellow', 'PaintGreen', 'Plastic')[i])[j], M @ T(-.10 - .066 + j * .044, -.026, .050 - i * .034))
    k.add(bm_box(.11, .022, .050, .004, 1), 'PlasticBlack', M @ T(.15, -.020, .045)); k.add(bm_box(.075, .006, .008), 'LampGreen', M @ T(.15, -.032, .045)); k.add(bm_box(.10, .016, .03, .003, 1), 'Plastic', M @ T(.15, -.018, -.045))
    k.box('SteelDark', (.34, .03, .10), (0, -.365, .86), .006); k.box('PlasticBlack', (.28, .012, .030), (0, -.382, .862), .003); k.box('PlasticBlack', (.56, .010, .60), (0, -.361, .43), .004); k.cyl('Steel', (.22, -.362, .46), (.22, -.374, .46), .014, seg=10)
    panel(k, 'PaintWhite', .20, .07, (-.14, -.3668, .68)); k.cyl('PlasticBlack', (0, -.232, 1.60), (0, -.16, 1.60), .02, seg=8)
    return [P('atm', k)]
@prop('dumpster')
def dumpster():
    k = Kit(); m = 'PaintGreen'; W, D = .92, .62; sec = rpoly([(-.66, 1.02), (-.52, .20), (.56, .20), (.60, 1.36)], 0); t = .035
    k.prism(m, [(-.60, 1.00), (-.50, .20), (.56, .20), (.60, 1.32)], -W, W, 'X', .012)
    k.hull('PlasticBlack', [(x, y, z) for x in (-W + .03, W - .03) for y, z in ((-.58, 1.004), (.58, 1.324), (-.58, .99), (.58, 1.31))]) if False else None
    for s in (-1, 1):
        k.box(m, (.06, .75, .18), (s * (W + .06), 0, .74), .006) if False else None
        for z in (.66, .84): k.box(m, (.13, .86, .012), (s * (W + .06), -.02, z), .003)
        k.box(m, (.012, .86, .19), (s * (W + .119), -.02, .75), .003)
        k.prism(m, [(-.53, .24), (-.49, .24), (-.575, .98), (-.61, .98)], s * W - .02, s * W + .02, 'X'); k.prism(m, [(.53, .24), (.575, .24), (.60, 1.28), (.565, 1.28)], s * W - .02, s * W + .02, 'X')
    for x in (-.46, 0, .46): k.prism(m, [(-.53, .24), (-.50, .24), (-.585, .95), (-.615, .95)], x - .03, x + .03, 'X', .004); k.box(m, (.06, .03, 1.02), (x, .588, .76), .004, (rad(-1.9), 0, 0))
    k.tube(m, [(-W, -.615, 1.00), (W, -.615, 1.00)], .026, 8); k.tube(m, [(-W, .60, 1.325), (W, .60, 1.325)], .022, 8)
    for s in (-1, 1): k.hull(m, [(s * (W + a), y + b, z + c) for a in (-.02, .02) for y, z in ((-.62, 1.00), (.60, 1.325)) for b, c in ((0, -.03), (0, .025))], .004)
    for s in (-1, 1):                                                                                        # two lids, slightly domed, resting on the rim
        for i, (y0, z0, y1, z1) in enumerate(((-.68, 1.015, -.24, 1.155), (-.24, 1.155, .20, 1.275), (.20, 1.275, .61, 1.365))): k.hull('PlasticBlack', [(s * x, y, z + dz) for x in (.012, W + .035) for y, z in ((y0, z0), (y1, z1)) for dz in (0, .024)], .005)
        for x in (.20, .46, .72): k.hull('PlasticBlack', [(s * (x + a), y, z + .024 + h) for a, h in ((-.04, 0), (.04, 0), (-.025, .016), (.025, .016)) for y, z in ((-.60, 1.04), (.50, 1.332))])
        k.cyl('SteelDark', (s * .10, .625, 1.36), (s * .80, .625, 1.36), .016, seg=8)
    for x in (-.74, .74):
        for y in (-.42, .44): k.box('SteelDark', (.11, .13, .02), (x, y, .19), .003); k.hull('SteelDark', [(x + a, y + b, z) for a in (-.045, .045) for b, z in ((-.05, .185), (.05, .185), (.035, .085), (-.005, .085))]); k.cyl('Rubber', (x - .025, y + .015, .075), (x + .025, y + .015, .075), .075, seg=14, bevel=.008, bseg=1)
    panel(k, 'PaintYellow', .30, .16, (-.46, -.5935, .72)) if False else None; k.box('PaintWhite', (.34, .006, .20), (0.23, -.571, .68), 0, (rad(-7.2), 0, 0)); k.box('PaintYellow', (.22, .006, .16), (-.23, -.571, .68), 0, (rad(-7.2), 0, 0))
    return [P('dumpster', k)]
@prop('pallet')
def pallet():
    k = Kit(); r = RNG
    for i in range(7): k.box('Wood', (1.20, .098, .020), (rnd(-.006, .006), -.45 + i * .15, .134), .003, (0, 0, rnd(-.006, .006)))
    for x in (-.55, 0, .55): k.box('Wood', (.10, 1.0, .020), (x, 0, .114), .003); k.box('Wood', (.10, 1.0, .020), (x, 0, .010), .003)
    for x in (-.55, 0, .55):
        for y in (-.44, 0, .44): k.box('WoodDark', (.10, .12, .084), (x, y, .062), .003)
    if not LOD:
        for i in range(7):
            for x in (-.55, 0, .55): k.cyl('SteelDark', (x + rnd(-.02, .02), -.45 + i * .15 + rnd(-.02, .02), .1438), (x, -.45 + i * .15, .1452), .0045, seg=5)
    return [P('pallet', k)]
def carton(k, size, pos, yaw, open_=False):
    w, d, h = size; M = T(pos) @ R(0, 0, yaw)
    if not open_:
        k.add(bm_box(w, d, h, .006, 1), 'Cardboard', M @ T(0, 0, h / 2)); k.add(bm_box(w + .002, .05, .0016), 'Plastic', M @ T(0, 0, h)); 
        for s in (-1, 1): k.add(bm_box(.0016, .05, .07), 'Plastic', M @ T(s * w / 2, 0, h - .035))
        k.add(bm_box(.003, d - .004, .0012), 'WoodDark', M @ T(0, 0, h - .0002)) if False else None; k.add(bm_box(w - .01, .0024, .0012), 'WoodDark', M @ T(0, 0, h + .0006)); k.add(bm_box(.12, .0014, .08), 'PaintWhite', M @ T(w * .18, -d / 2, h * .62))
    else:
        t = .006
        for s in (-1, 1): k.add(bm_box(w, t, h), 'Cardboard', M @ T(0, s * (d / 2 - t / 2), h / 2)); k.add(bm_box(t, d - 2 * t, h), 'Cardboard', M @ T(s * (w / 2 - t / 2), 0, h / 2))
        k.add(bm_box(w, d, t), 'Cardboard', M @ T(0, 0, t / 2))
        for s, a in ((-1, 38), (1, 62)): k.add(bm_box(w - .01, d * .48, t), 'Cardboard', M @ T(0, s * d / 2, h) @ R(s * rad(-a), 0, 0) @ T(0, s * d * .24, 0))
        for s, a in ((-1, 20), (1, 75)): k.add(bm_box(d * .48, d - .02, t), 'Cardboard', M @ T(s * w / 2, 0, h) @ R(0, s * rad(a), 0) @ T(s * d * .24, 0, 0))
@prop('cardboard_boxes')
def cardboard_boxes():
    k = Kit(); carton(k, (.60, .45, .40), (-.22, .04, 0), .06); carton(k, (.50, .40, .34), (.38, -.02, 0), -.16); carton(k, (.46, .38, .30), (-.18, .02, .40), -.22); carton(k, (.34, .30, .22), (.34, .0, .34), .35); carton(k, (.42, .36, .28), (.05, -.46, 0), .30, True); k.add(bm_box(.80, .56, .010), 'Cardboard', T(-.42, -.30, .012) @ R(0, 0, .5)); return [P('cardboard_boxes', k)]
@prop('barrel_drum')
def barrel_drum():
    k = Kit(); R0 = .286; k.lathe('PaintBlue', [(.012, 0), (.012, .272), (0, .282), (0, .292), (.012, .296), (.024, .292), (.030, R0), (.285, R0), (.292, R0 + .006), (.300, R0 + .011), (.308, R0 + .006), (.315, R0), (.565, R0), (.572, R0 + .006), (.580, R0 + .011), (.588, R0 + .006), (.595, R0), (.850, R0), (.856, .292), (.868, .296), (.880, .292), (.880, .282), (.866, .273), (.862, .268), (.862, .18), (.866, .17), (.866, 0)], seg=26)
    for x, y, r in ((.16, -.12, .034), (-.17, .11, .020)): k.lathe('Galvanised', [(.860, r + .008), (.874, r + .006), (.880, r), (.884, r * .9), (.884, 0)], T(x, y, 0), 12)
    k.box('PaintWhite', (.22, .004, .16), (0, -R0 - .001, .44)) if False else None; k.lathe('PaintYellow', [(.40, R0 + .0006), (.40, R0 + .0016), (.48, R0 + .0016), (.48, R0 + .0006)], seg=26); return [P('barrel_drum', k)]
@prop('cafe_table')
def cafe_table():
    k = Kit(); k.lathe('Steel', [(.700, .030), (.706, .16), (.722, .335), (.722, .350), (.728, .354), (.742, .354), (.746, .350)], seg=28); k.lathe('SteelDark', [(.7462, .350), (.7462, 0)], seg=28) if False else None; k.lathe('Wood', [(.742, .349), (.748, .346), (.750, .340), (.750, 0)], seg=28)
    k.lathe('PaintBlack', [(.05, .044), (.10, .036), (.14, .030), (.66, .030), (.70, .045), (.706, .16)], seg=14); k.lathe('PaintBlack', [(.700, .030), (.700, 0)][::-1], seg=14) if False else None
    for i in range(4): a = i * PI / 2 + PI / 4; M = R(0, 0, a); k.add(bm_prism([(.02, .02), (.28, .006), (.31, .0), (.31, .018), (.28, .030), (.02, .085)], -.022, .022, .006, 1), 'PaintBlack', M @ AXES['Y'])
    return [P('cafe_table', k)]
@prop('cafe_chair')
def cafe_chair():
    k = Kit(); r = .0115; m = 'PaintBlack'
    for s in (-1, 1):
        k.tube(m, [(s * .205, -.205, 0), (s * .200, -.195, .22), (s * .195, -.185, .445), (s * .195, -.150, .455), (s * .195, .10, .450), (s * .195, .165, .448)], r, 8); k.tube(m, [(s * .210, .265, 0), (s * .200, .215, .25), (s * .195, .180, .45), (s * .192, .215, .65), (s * .185, .262, .82)], r, 8); k.cyl(m, (s * .202, -.198, .16), (s * .203, .232, .16), .008, seg=6)
        for y in (-.205, .265): k.cyl('Rubber', (s * .2075, y, 0), (s * .2075, y, .016), .016, .014, 8)
    k.tube(m, [(-.185, .262, .82)] + [(.185 * math.cos(a) * -1, .262 + .014 * math.sin(a), .82 + .045 * math.sin(a)) for a in lin(.15, PI - .15, 7)] + [(.185, .262, .82)], r, 8); k.cyl(m, (-.195, .165, .448), (.195, .165, .448), .009, seg=6); k.cyl(m, (-.195, -.150, .452), (.195, -.150, .452), .009, seg=6); k.cyl(m, (-.202, .225, .21), (.202, .225, .21), .008, seg=6)
    for i in range(6): k.box('Wood', (.405, .052, .016), (0, -.165 + i * .064, .466 - .004 * math.sin(PI * i / 5)), .004)
    for i in range(3): z = .60 + i * .085; k.box('Wood', (.378, .014, .052), (0, .190 + (z - .60) * .28 + .004, z), .004, (rad(-15), 0, 0))
    return [P('cafe_chair', k)]
@prop('umbrella')
def umbrella():
    k = Kit(); k.lathe('Concrete', [(0, 0), (0, .285), (.02, .30), (.075, .30), (.10, .28), (.115, .10), (.115, 0)], seg=20); k.lathe('SteelDark', [(.11, .046), (.40, .046), (.405, .030)], seg=12); k.cyl('SteelDark', (.04, 0, .33), (.085, 0, .33), .012, seg=8)
    k.lathe('Wood', [(.10, .025), (2.50, .025)], seg=10); k.lathe('Steel', [(2.50, .025), (2.51, .035), (2.545, .030), (2.575, .012), (2.58, 0)], seg=10); k.lathe('SteelDark', [(1.86, .026), (1.865, .050), (1.91, .050), (1.915, .026)], seg=10); n = 8; R1 = 1.35; zt, ze = 2.47, 2.10
    def top(a, t): sag = .035 * math.sin(PI * t); return V((math.cos(a) * R1 * t, math.sin(a) * R1 * t, lerp(zt, ze, t**1.12) - sag * 0))
    for i in range(n):                                                                                       # canopy panels: top skin, under skin, valance
        a0, a1 = 2 * PI * i / n, 2 * PI * (i + 1) / n; am = (a0 + a1) / 2; ts = (.03, .36, .70, 1.0) if not LOD else (.03, 1.0); bm = bmesh.new(); G = []
        for t in ts: p, q = top(a0, t), top(a1, t); m = (p + q) / 2 + V((0, 0, -.045 * math.sin(PI * min(1, t * .9)))); G.append([bm.verts.new(x) for x in (p, m, q)])
        U = [[bm.verts.new(v.co + V((0, 0, -.012))) for v in r] for r in G]
        for g, flip in ((G, False), (U, True)):                                                              # same diagonals on both skins, so the lining never shows through
            for r0, r1 in zip(g, g[1:]):
                for j in (0, 1):
                    a, b, c, d = r0[j], r1[j], r1[j + 1], r0[j + 1]
                    for f in ([(a, b, c), (a, c, d)] if j == 0 else [(a, b, d), (b, c, d)]): bm.faces.new(f[::-1] if flip else f)
        e = G[-1]; L = [bm.verts.new(v.co + V((0, 0, -.15 - .03 * (j == 1)))) for j, v in enumerate(e)]; L2 = [bm.verts.new(v.co * 1.0 - V((math.cos(am), math.sin(am), 0)) * .004) for v in L]; e2 = [bm.verts.new(v.co - V((math.cos(am), math.sin(am), 0)) * .004) for v in e]
        for j in (0, 1): bm.faces.new((e[j], L[j], L[j + 1], e[j + 1])); bm.faces.new((e2[j + 1], L2[j + 1], L2[j], e2[j]))
        k.add(bm, 'PaintRed' if i % 2 else 'PaintWhite'); p = top(a0, 1.0); k.hull('WoodDark', [V((math.cos(a0) * r, math.sin(a0) * r, z)) + V((-math.sin(a0), math.cos(a0), 0)) * s * .010 for r, z in ((.04, 2.43), (.04, 2.40), (R1 * .985, ze - .012), (R1 * .985, ze - .034)) for s in (-1, 1)]); k.cyl('WoodDark', (math.cos(a0) * .045, math.sin(a0) * .045, 1.89), (math.cos(a0) * .70, math.sin(a0) * .70, 2.245), .009, seg=5)
    return [P('umbrella', k)]
@prop('billboard')
def billboard():
    k = Kit(); W, H, zb = 14.0, 5.0, 5.2; zt = zb + H; yf = -.30
    for x in (-3.9, 3.9):
        k.lathe('Galvanised', [(0, .52), (.04, .52), (.04, .34), (zb + H * .62, .34), (zb + H * .62, 0)], T(x, .55, 0), 18); ring_bolts(k, 'SteelDark', (x, .55, .04), .44, 8, .030, .05); k.box('Concrete', (1.5, 1.5, .16), (x, .55, .0), .03)
        for z in (zb + .35, zb + H * .58): k.box('Galvanised', (.30, .62, .24), (x, .14, z), .01)
    k.box('SteelDark', (W, .10, H), (0, yf + .06, zb + H / 2), .0); panel(k, 'BillboardFace', W - .40, H - .40, (0, yf + .0075, zb + H / 2))
    for s in (-1, 1): k.box('PaintWhite', (.20, .16, H), (s * (W / 2 - .10), yf + .05, zb + H / 2), .015); k.box('PaintWhite', (W - .40, .16, .20), (0, yf + .05, zb + H / 2 + s * (H / 2 - .10)), .015)
    for z in (zb + .35, zb + H * .30, zb + H * .58, zb + H - .35): k.box('Galvanised', (W - .5, .12, .16), (0, yf + .17, z), 0)
    for i in range(9): x = -6.4 + i * 1.6; k.box('Galvanised', (.08, .10, H - .2), (x, yf + .27, zb + H / 2))
    for x in (-5.6, -2.0, 2.0, 5.6): k.tube('Galvanised', [(x, yf + .25, zb + H - .5), (x, .62, zb + H * .45), (x, yf + .25, zb + .5)], .05, 6)
    k.box('Galvanised', (12.0, .10, .14), (0, .55, zb + H * .45), 0)
    zc = zb - .25; yc = yf - .62                                                                             # catwalk, rail and floodlights
    k.box('Galvanised', (W, .72, .05), (0, yc + .10, zc), .005)
    for i in range(8): x = -6.6 + i * 13.2 / 7; k.box('Galvanised', (.06, .95, .08), (x, yc + .22, zc - .06)); k.box('Galvanised', (.04, .04, 1.05), (x, yc - .24, zc + .54))
    for z in (.55, 1.05): k.cyl('Galvanised', (-W / 2 + .1, yc - .24, zc + z), (W / 2 - .1, yc - .24, zc + z), .022, seg=6)
    for x in (-5.2, -1.75, 1.75, 5.2):
        k.tube('SteelDark', [(x, yc - .22, zc + .02), (x, yc - .75, zc + .06), (x, yc - 1.05, zc + .12)], .030, 6); M = T(x, yc - 1.10, zc + .20) @ R(rad(-38), 0, 0); k.add(bm_box(.60, .16, .32, .02, 1), 'SteelDark', M); bm = bmesh.new(); f = bm.faces.new([bm.verts.new(p) for p in ((-.26, .0815, -.13), (-.26, .0815, .13), (.26, .0815, .13), (.26, .0815, -.13))]); f.normal_update(); (f.normal_flip() if f.normal.y < 0 else None); k.add(bm, 'LightPanel', M)
    for s in (-.18, .18): k.cyl('Galvanised', (3.9 + s, .06, 1.8), (3.9 + s, .06, zc), .022, seg=5)
    for i in range(10 if not LOD else 0): k.cyl('Galvanised', (3.72, .06, 2.0 + i * .30), (4.08, .06, 2.0 + i * .30), .014, seg=4)
    return [P('billboard', k)]
@prop('manhole')
def manhole():
    k = Kit(); k.lathe('SteelDark', [(0, .335), (.010, .330), (.012, .322), (.012, .302), (.004, .300)], seg=32); k.lathe('SteelDark', [(.004, .297), (.011, .296), (.012, .292), (.012, .280), (.009, .278), (.009, 0)], seg=32)
    if not LOD:
        for r, n in ((.250, 30), (.205, 24), (.160, 18), (.115, 12), (.070, 8)):
            for i in range(n):
                a = 2 * PI * (i + (.5 if n % 4 else 0)) / n; M = R(0, 0, a) @ T(r, 0, .009); b = bm_box(.028, .026, .006); bmesh.ops.delete(b, geom=[f for f in b.faces if f.normal.z < -.9], context='FACES'); k.add(b, 'SteelDark', M)
        for a in (0, PI): k.box('PlasticBlack', (.05, .020, .002), (math.cos(a) * .262, 0, .0105))
    k.cyl('SteelDark', (0, 0, .008), (0, 0, .0125), .040, .038, 16); return [P('manhole', k)]
@prop('drain_grate')
def drain_grate():
    k = Kit(); W, D = .92, .48; k.quad('PlasticBlack', [(-W / 2, -D / 2, .0015), (W / 2, -D / 2, .0015), (W / 2, D / 2, .0015), (-W / 2, D / 2, .0015)], nrm=(0, 0, 1))
    for s in (-1, 1): k.box('SteelDark', (W, .035, .016), (0, s * (D / 2 - .0175), .008), .003); k.box('SteelDark', (.035, D - .07, .016), (s * (W / 2 - .0175), 0, .008), .003)
    for i in range(19): k.box('SteelDark', (.018, D - .068, .011), (-.405 + i * .045, 0, .0065), .0025)
    for y in (-.08, .08): k.box('SteelDark', (W - .07, .014, .009), (0, y, .0055))
    return [P('drain_grate', k)]

# ------------------------------------------------------------------ preview sheets and the beauty shot (always made from the exported FBX files)
CACHE = {}
def inst(name, pos, yaw=0.0, scale=1.0, lod=0, only=None, tilt=None):
    """Place one exported prop; meshes are shared between copies."""
    key = (name, lod)
    if key not in CACHE:
        roots, ms = load_prop(name, lod); CACHE[key] = [(o.data, o.matrix_world.copy(), o.name.split('.')[0]) for o in ms]
        for o in list(bpy.data.objects):
            if o in ms or (o.name not in KEEP and o.type in ('MESH', 'EMPTY') and not o.get('inst') and not o.get('set')): bpy.data.objects.remove(o)
    out = []; M = T(pos) @ R(0, 0, yaw) @ Matrix.Scale(scale, 4)
    for me, mw, nm in CACHE[key]:
        if only and nm not in only: continue
        o = bpy.data.objects.new(nm, me); o['inst'] = 1; bpy.context.scene.collection.objects.link(o); o.matrix_world = M @ (tilt @ mw if tilt and nm.startswith(('Break', 'Head')) else mw); out.append(o)
    bpy.context.view_layer.update(); return out
KEEP = set()
def row(items, y=0.0, gap=.5, lod=0):
    """items: (name, yaw) placed side by side along X, centred."""
    objs = [(n, inst(n, (0, 0, 0), yaw, lod=lod)) for n, yaw in items]; bb = [bounds(o) for _, o in objs]; w = sum(b[1].x - b[0].x for b in bb) + gap * (len(bb) - 1); x = -w / 2; out = []
    for (n, os_), b in zip(objs, bb):
        for o in os_: o.matrix_world = T(x - b[0].x, y, 0) @ o.matrix_world
        x += b[1].x - b[0].x + gap; out += os_
    bpy.context.view_layer.update(); return out
def fresh(): reset(); CACHE.clear()
SHEETS = {}
def sheet_def(fn): SHEETS[fn.__name__[3:]] = fn; return fn
@sheet_def
def sh_palm_fan(): o = inst('palm_fan', (0, 0, 0), .5); stage(); shot('palm_fan.png', o, -.6, .03, None, None, 50, (720, 1100)); shot('palm_fan_crown.png', o, -.6, -.55, (.45, 0, 13.8), 8.6, 52, (1000, 1000)); shot('palm_fan_base.png', o, -.6, .10, (.05, 0, 1.3), 4.0, 45, (700, 900))
@sheet_def
def sh_palm_date(): o = inst('palm_date', (0, 0, 0), .5); stage(); shot('palm_date.png', o, -.6, .03, None, None, 50, (900, 1000)); shot('palm_date_crown.png', o, -.6, -.35, (0, 0, 6.9), 9.5, 52, (1000, 900)); shot('palm_date_trunk.png', o, -.6, .06, (0, 0, 1.7), 4.6, 45, (700, 900))
@sheet_def
def sh_lods():
    o = []
    for i, (n, w) in enumerate((('palm_fan', 5.2), ('palm_date', 7.6), ('tree_mesquite', 8.4))):
        x = (-25.5, -7.2, 17.5)[i]
        for l in range(3): o += inst(n, (x + (l - 1) * w, 0, 0), .5, 1, l)
    stage(); shot('lods.png', o, 0, .02, None, None, 50, (1100, 420))
@sheet_def
def sh_plants(): o = row([('yucca', 0), ('agave', 0), ('desert_shrub', 0), ('oleander', 0)], 2.2, .45) + row([('grass_tuft', 0), ('boxwood', 0), ('planter_round', 0), ('bougainvillea_hedge', 0)], 0, .45); stage(); shot('plants.png', o, -.30, .13, None, None, 55, (1100, 620))
@sheet_def
def sh_lights(): o = inst('traffic_signal', (2.6, 0, 0)) + inst('street_lamp', (4.9, 0, 0)); stage(); shot('street_lamp_traffic_signal.png', o, -.35, .02, None, None, 50, (1100, 800)); shot('traffic_signal_head.png', o, -.55, -.25, (-4.75, -.2, 6.3), 5.2, 55, (900, 800)); shot('street_lamp_head.png', o, -.45, -.12, (4.9, 0, 8.3), 6.4, 55, (1000, 620)); shot('street_lamp_base.png', o, -.45, .22, (4.9, 0, .55), 3.0, 50, (700, 800))
@sheet_def
def sh_bus_stop(): o = inst('bus_stop', (0, 0, 0)) + inst('bench', (4.2, .3, 0)) + inst('trash_can', (2.95, .2, 0)) + inst('recycle_bin', (5.6, .3, 0)); stage(); shot('bus_stop.png', o, -.45, .10, None, None, 45, (1100, 560))
@sheet_def
def sh_small(): o = row([('fire_hydrant', .2), ('bollard', 0), ('traffic_cone', 0), ('trash_can', 0), ('newspaper_box', 0), ('mailbox', 0), ('parking_meter', 0), ('utility_box', 0)], 0, .40); stage(); shot('street_small.png', o, -.40, .16, None, None, 55, (1100, 460))
@sheet_def
def sh_machines(): o = row([('vending_machine', 0), ('atm', 0), ('recycle_bin', 0), ('dumpster', 0), ('stop_sign', 0), ('street_sign_post', .25)], 0, .55); stage(); shot('machines.png', o, -.40, .12, None, None, 55, (1100, 560))
@sheet_def
def sh_barriers(): o = row([('barrier_concrete', 0), ('barrier_plastic', 0), ('bike_rack', 0)], 0, .5) + row([('pallet', .2), ('cardboard_boxes', 0), ('barrel_drum', 0)], -1.6, .7); stage(); shot('barriers_misc.png', o, -.40, .30, None, None, 55, (1100, 520))
@sheet_def
def sh_cafe(): o = inst('umbrella', (0, .55, 0)) + inst('cafe_table', (0, 0, 0)) + inst('cafe_chair', (-.72, -.05, 0), 1.65) + inst('cafe_chair', (.72, -.10, 0), -1.75) + inst('manhole', (1.9, -.4, 0)) + inst('drain_grate', (3.0, -.2, 0)); stage(); shot('cafe_manhole.png', o, -.35, .20, None, None, 50, (1000, 640))
@sheet_def
def sh_billboard(): o = inst('billboard', (0, 0, 0)); stage(); shot('billboard.png', o, -.45, .02, None, None, 45, (1000, 620))
@sheet_def
def sh_breaks():
    o = []
    for i, (n, bz) in enumerate((('fire_hydrant', .115), ('parking_meter', .12), ('newspaper_box', .05), ('trash_can', .055), ('street_lamp', .50))): x = -2.2 + i * 1.15; t = T(.28, .10, bz + .06) @ R(rad(8), rad(52), 0) @ T(0, 0, -bz); o += inst(n, (x, 0, 0), 0, 1, 0, None, t if n != 'street_lamp' else T(.9, .2, .10) @ R(0, rad(84), 0) @ T(0, 0, -bz))
    stage(); shot('breaks.png', o, -.25, .28, (.2, .2, .35), 6.6, 40, (1100, 520))
def sheets():
    sel = os.environ.get('SHEETS'); sel = sel.split(',') if sel else list(SHEETS)
    for n in sel: fresh(); SHEETS[n]()

def flat(name, x0, y0, x1, y1, z, col, rough=.9, noise=0.0, scale=1.0, th=0.0, joint=0.0):
    """Ground slab for the beauty shot with a little procedural variation and optional joints."""
    bm = bmesh.new(); q = [bm.verts.new(p) for p in ((x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z))]; bm.faces.new(q)
    if th:
        for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)): bm.faces.new((q[b], q[a], bm.verts.new(q[a].co - V((0, 0, th))), bm.verts.new(q[b].co - V((0, 0, th)))))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); m = bpy.data.materials.new('set_' + name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); b.inputs['Roughness'].default_value = rough; b.inputs['Base Color'].default_value = (*col, 1)
    if noise:
        g = nt.nodes.new('ShaderNodeNewGeometry'); n1 = nt.nodes.new('ShaderNodeTexNoise'); n1.inputs['Scale'].default_value = scale; n1.inputs['Detail'].default_value = 10; nt.links.new(g.outputs['Position'], n1.inputs['Vector']); cr = nt.nodes.new('ShaderNodeValToRGB'); e = cr.color_ramp.elements; e[0].position = .30; e[1].position = .70; e[0].color = (*[c * (1 - noise) for c in col], 1); e[1].color = (*[c * (1 + noise) for c in col], 1); nt.links.new(n1.outputs[0], cr.inputs[0]); src = cr.outputs[0]
        if joint:
            br = nt.nodes.new('ShaderNodeTexBrick'); br.offset = 0; br.inputs['Scale'].default_value = 1; br.inputs['Brick Width'].default_value = joint; br.inputs['Row Height'].default_value = joint; br.inputs['Mortar Size'].default_value = .008; br.inputs['Color1'].default_value = (1, 1, 1, 1); br.inputs['Color2'].default_value = (.90, .90, .90, 1); br.inputs['Mortar'].default_value = (.35, .35, .35, 1); nt.links.new(g.outputs['Position'], br.inputs['Vector'])
            mx = nt.nodes.new('ShaderNodeMix'); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'; mx.inputs[0].default_value = 1; ci = [i for i in mx.inputs if i.type == 'RGBA']; nt.links.new(src, ci[0]); nt.links.new(br.outputs[0], ci[1]); src = next(o for o in mx.outputs if o.type == 'RGBA')
        nt.links.new(src, b.inputs['Base Color'])
    me.materials.append(m); o = bpy.data.objects.new(name, me); o['set'] = 1; bpy.context.scene.collection.objects.link(o); return o
def tower(x, y, w, d, h, col, glass, fh=3.4, bw=3.2):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bm.transform(T(x, y, h / 2) @ Matrix.Diagonal((w, d, h, 1))); me = bpy.data.meshes.new('tower'); bm.to_mesh(me); bm.free(); m = bpy.data.materials.new('set_tower'); m.use_nodes = True; nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); g = nt.nodes.new('ShaderNodeNewGeometry'); s = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(g.outputs['Position'], s.inputs[0]); a = nt.nodes.new('ShaderNodeMath'); a.operation = 'ADD'; nt.links.new(s.outputs[0], a.inputs[0]); nt.links.new(s.outputs[1], a.inputs[1]); c = nt.nodes.new('ShaderNodeCombineXYZ'); nt.links.new(a.outputs[0], c.inputs[0]); nt.links.new(s.outputs[2], c.inputs[1])
    br = nt.nodes.new('ShaderNodeTexBrick'); br.offset = 0; br.inputs['Scale'].default_value = 1; br.inputs['Brick Width'].default_value = bw; br.inputs['Row Height'].default_value = fh; br.inputs['Mortar Size'].default_value = .45; br.inputs['Color1'].default_value = (*glass, 1); br.inputs['Color2'].default_value = (*[k * .6 for k in glass], 1); br.inputs['Mortar'].default_value = (*col, 1); nt.links.new(c.outputs[0], br.inputs['Vector']); nt.links.new(br.outputs[0], b.inputs['Base Color']); b.inputs['Roughness'].default_value = .35; me.materials.append(m); o = bpy.data.objects.new('tower', me); o['set'] = 1; bpy.context.scene.collection.objects.link(o)
def scene():
    """Palm-lined Strip sidewalk, late afternoon."""
    fresh(); RNG.seed(3)
    flat('road', -30, -20, -3.2, 240, -.15, (.045, .045, .047), .85, .30, 1.6); flat('far_walk', -42, -20, -24, 240, 0, (.33, .31, .28), .9, .12, .8, .15, 1.5); flat('median', -15.4, -20, -13.2, 240, 0, (.16, .115, .075), .95, .35, 3, .15)
    flat('curb', -3.2, -20, -2.95, 240, 0, (.42, .40, .37), .85, .10, 2, .15); flat('walk', -2.95, -20, 3.4, 240, -.004, (.37, .345, .31), .85, .13, .9, 0, 1.5); flat('bed', 3.55, -20, 7.5, 240, .02, (.23, .17, .115), .95, .40, 5); flat('bedcurb', 3.4, -20, 3.55, 240, .10, (.46, .44, .40), .85, .10, 2, .12); flat('plaza', 7.5, -20, 60, 240, 0, (.42, .38, .33), .85, .10, 1, 0, 2.0)
    for y in range(-2, 130, 9): flat('dash', -8.35, y, -8.22, y + 3, -.1485, (.62, .62, .58), .7)
    flat('edge', -3.75, -20, -3.63, 240, -.1485, (.62, .62, .58), .7); flat('desert', -400, -60, 400, 900, -.16, (.36, .28, .20), .95, .2, .05)
    tower(-62, 150, 46, 30, 118, (.60, .52, .42), (.07, .09, .11)); tower(38, 170, 34, 40, 92, (.70, .68, .64), (.10, .16, .20)); tower(-38, 290, 60, 30, 150, (.36, .40, .46), (.10, .15, .20), 3.2, 2.2); tower(60, 95, 44, 60, 34, (.62, .50, .38), (.09, .10, .11), 4, 4); tower(6, 330, 50, 30, 128, (.78, .70, .56), (.12, .12, .12)); tower(-46, 72, 30, 44, 22, (.55, .48, .42), (.08, .10, .12), 4.4, 5)
    for i in range(12): inst('palm_fan', (-2.15 + rnd(-.05, .05), 5.2 + 9 * i, 0), rnd(0, 6.28), rnd(.90, 1.06), 0 if i < 6 else 1)
    for i in range(9): inst('palm_date', (5.5 + rnd(-.2, .2), 9.0 + 11.5 * i, 0), rnd(0, 6.28), rnd(.9, 1.06), 0 if i < 4 else 1)
    for i in range(9): inst('palm_fan', (-14.3, 3 + 11 * i, 0), rnd(0, 6.28), rnd(.85, 1.0), 0 if i < 4 else 1); inst('palm_date', (-26.5, 8 + 13 * i, 0), rnd(0, 6.28), .95, 1)
    for i in range(5): inst('street_lamp', (-2.25, 9.7 + 18 * i, 0), 0)
    for i in range(13): inst('bollard', (-2.62, 1.2 + 1.45 * i, 0), 0)
    inst('bench', (2.75, 6.2, 0), -PI / 2); inst('trash_can', (2.80, 4.65, 0)); inst('recycle_bin', (2.80, 7.75, 0), -PI / 2); inst('fire_hydrant', (-2.05, 2.75, 0), .5); inst('newspaper_box', (-1.95, 7.4, 0), PI / 2); inst('newspaper_box', (-1.95, 7.95, 0), PI / 2); inst('mailbox', (-1.95, 12.1, 0), PI / 2); inst('bus_stop', (-1.55, 22.0, 0), -PI / 2); inst('utility_box', (2.6, 24.0, 0), -PI / 2)
    inst('planter_round', (2.45, 10.6, 0)); inst('planter_round', (2.45, 16.6, 0), 1.0); inst('cafe_table', (2.1, 13.2, 0)); inst('cafe_chair', (1.35, 13.2, 0), 1.6); inst('cafe_chair', (2.2, 14.0, 0), 3.4); inst('umbrella', (2.65, 13.6, 0)); inst('vending_machine', (3.0, 19.4, 0), -PI / 2)
    inst('traffic_signal', (-2.45, 41.5, 0)); inst('street_sign_post', (-2.2, 38.0, 0)); inst('parking_meter', (-2.62, 20.8, 0)); inst('billboard', (30, 62, 0), .25); inst('tree_mesquite', (11.2, 15.0, 0), .4, 1.0); inst('tree_mesquite', (12.5, 31.0, 0), 2.0, 1.05); inst('manhole', (-6.4, 6.2, -.15)); inst('drain_grate', (-3.50, 9.0, -.15), PI / 2)
    for i in range(22): inst('bougainvillea_hedge', (6.9, 3.0 + 2.0 * i, 0), PI / 2 + (PI if i % 2 else 0))
    for i in range(16):
        y = 2.4 + i * 2.7
        if i % 3 == 0: inst('agave', (4.35 + rnd(-.1, .2), y, .02), rnd(0, 6), rnd(.75, 1.0))
        elif i % 3 == 1: inst('grass_tuft', (4.2 + rnd(-.1, .3), y, .02), rnd(0, 6), rnd(.9, 1.2)); inst('boxwood', (4.9 + rnd(-.1, .2), y + .8, .02), rnd(0, 6), rnd(.75, .95))
        else: inst('yucca', (4.6 + rnd(-.1, .3), y, .02), rnd(0, 6), rnd(.8, 1.05)); inst('desert_shrub', (4.2, y + 1.0, .02), rnd(0, 6), .8)
    for i in range(14): inst('desert_shrub' if i % 2 else 'agave', (-14.3 + rnd(-.4, .4), 1 + 4.6 * i, 0), rnd(0, 6), .8)
    inst('oleander', (9.6, 6.0, 0)); inst('oleander', (9.4, 22.0, 0), 1.0)
    stage(False, (.62, .50, -.46), int(os.environ.get('SAMPLES', 32))); sc = bpy.context.scene; sun = bpy.data.objects['Sun']; sun.data.energy = 4.0; sun.data.color = (1, .86, .68)
    cr = next(n for n in sc.world.node_tree.nodes if n.type == 'VALTORGB').color_ramp.elements
    for e, c in zip(cr, ((.30, .25, .20), (.30, .25, .20), (.96, .86, .72), (.50, .62, .82), (.16, .30, .60))): e.color = (*c, 1)
    cd = bpy.data.cameras.new('cam'); cd.lens = 24; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam); cam.location = (.55, -2.6, 1.72); tgt = V((-.55, 14, 4.05)); cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y').to_euler(); sc.camera = cam; sc.render.resolution_x, sc.render.resolution_y = 1100, 760; sc.render.filepath = os.path.join(PREV, 'scene_palm_sidewalk.png'); bpy.ops.render.render(write_still=True); log('rendered scene')

# ------------------------------------------------------------------ verification: re-import every exported file and check it
LIMITS = {'palm_fan': (9000, 900, 250), 'palm_date': (9000, 900, 250), 'tree_mesquite': (9000, 900, 250), 'bus_stop': (5000, 2500, 0)}
PARTS = {'fire_hydrant': ['Break'], 'street_lamp': ['Pole', 'Break', 'Head', 'Light'], 'trash_can': ['Break'], 'parking_meter': ['Break'], 'newspaper_box': ['Break'], 'traffic_signal': ['Pole', 'Arm', 'Head', 'Lamp_R', 'Lamp_Y', 'Lamp_G']}
def islands(bm):
    seen, out = set(), []
    for f in bm.faces:
        if f.index in seen: continue
        st, isl = [f], []; seen.add(f.index)
        while st:
            g = st.pop(); isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen: seen.add(h.index); st.append(h)
        out.append(isl)
    return out
def verify_one(name):
    path = os.path.join(OUT, name + '.fbx'); bad = []
    if not os.path.exists(path): return None, ['MISSING FILE']
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=path); obs = list(bpy.data.objects); names = [o.name for o in obs]
    if any('.0' in n for n in names): bad.append('suffixed names %s' % [n for n in names if '.0' in n])
    roots = [o for o in obs if o.parent is None]
    if len(roots) != 1: bad.append('roots %s' % [o.name for o in roots])
    r = roots[0]
    if r.matrix_world.translation.length > 1e-4: bad.append('root not at origin')
    sc = r.matrix_world.to_scale()
    if max(abs(x - 1) for x in sc) > 1e-3: bad.append('scale %s' % [round(x, 4) for x in sc])
    for p in PARTS.get(name, []):
        if p not in names: bad.append('part missing: ' + p)
    tot = [0, 0, 0]; lo, hi = V((1e9,) * 3), V((-1e9,) * 3); brk = None; mats = set(); flips = 0; openi = 0; degen = 0; inward = []
    for o in obs:
        if o.type == 'EMPTY': continue
        l = 2 if o.name.endswith('_L2') else 1 if o.name.endswith('_L1') else 0; me = o.data; tot[l] += tris(o)
        if l == 0:
            for v in me.vertices: w = o.matrix_world @ v.co; lo = V(map(min, lo, w)); hi = V(map(max, hi, w))
        if l and (o.parent is None or o.parent.name != o.name[:-3]): bad.append('%s not under its LOD0 part' % o.name)
        if l and (o.matrix_local.translation.length > 1e-4): bad.append('%s has a local offset' % o.name)
        if o.name == 'Break': brk = round(o.matrix_world.translation.z, 3)
        if not me.uv_layers: bad.append(o.name + ' has no UVs'); continue
        uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
        if not np.isfinite(uv).all(): bad.append(o.name + ' bad UVs')
        cn = np.empty(len(me.loops) * 3, np.float32); me.corner_normals.foreach_get('vector', cn); ln = np.linalg.norm(cn.reshape(-1, 3), axis=1)
        if not (np.abs(ln - 1) < .01).all(): bad.append(o.name + ' bad normals %d' % int((np.abs(ln - 1) >= .01).sum()))
        mn = [m.name.split('.')[0] if m else None for m in me.materials]; mats |= set(mn)
        for x in mn:
            if x not in BASE: bad.append('%s unknown material %s' % (o.name, x))
        flat = 0
        for p in me.polygons:
            m = mn[p.material_index]; q = uv[p.loop_start:p.loop_start + p.loop_total]
            if m in CARDS or m in ('BillboardFace', 'Screen', 'GrassBlade'):
                if q.min() < -.002 or q.max() > 1.002: bad.append('%s %s UV outside 0..1' % (o.name, m)); break
            if p.area > 1e-5 and abs(sum(q[i, 0] * q[(i + 1) % len(q), 1] - q[(i + 1) % len(q), 0] * q[i, 1] for i in range(len(q)))) < 1e-9: flat += 1
        if flat: bad.append('%s: %d faces with zero UV area' % (o.name, flat))
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.faces.ensure_lookup_table(); bm.faces.index_update(); bm.normal_update()
        degen += sum(1 for f in bm.faces if f.calc_area() < 1e-9)
        for isl in islands(bm):
            if mn[isl[0].material_index] in TWO_SIDED: continue
            if all(len(e.link_faces) == 2 for f in isl for e in f.edges):
                c = isl[0].calc_center_median(); vol = 0.0
                for f in isl:
                    vs = [v.co - c for v in f.verts]
                    for i in range(1, len(vs) - 1): vol += vs[0].dot(vs[i].cross(vs[i + 1]))
                if vol < -1e-9: flips += 1; bad.append('%s: inside-out island of %d faces, %s at %s' % (o.name, len(isl), mn[isl[0].material_index], [round(x, 2) for x in o.matrix_world @ c]))
            else:
                openi += 1; c = sum((f.calc_center_median() for f in isl), V((0, 0, 0))) / len(isl); s = sum((f.calc_center_median() - c).dot(f.normal) * f.calc_area() for f in isl); q = sum((f.calc_center_median() - c).length * f.calc_area() for f in isl)
                if len(isl) > 4 and s < -.30 * q: inward.append('%s %s %d faces at %s' % (o.name, mn[isl[0].material_index], len(isl), [round(x, 2) for x in o.matrix_world @ c]))
        bm.free()
    lim = LIMITS.get(name, (2500, 2500, 0))
    for i in range(3):
        if lim[i] and tot[i] > lim[i]: bad.append('LOD%d has %d tris, limit %d' % (i, tot[i], lim[i]))
    if not tot[1]: bad.append('no _L1')
    if name in ('palm_fan', 'palm_date', 'tree_mesquite') and not tot[2]: bad.append('no _L2')
    if lo.z < -.10 or lo.z > .02: bad.append('lowest point z = %.3f' % lo.z)
    ctr = (lo + hi) / 2
    return dict(tris=tot, size=[round(x, 2) for x in hi - lo], lo=[round(x, 3) for x in lo], hi=[round(x, 3) for x in hi], brk=brk, objs=[n for n in names if not n.endswith(('_L1', '_L2'))], mats=sorted(m for m in mats if m), open=openi, degen=degen, inward=inward), bad
def verify():
    import json
    names = list(JOBS); res, nbad = {}, 0
    for n in names:
        info, bad = verify_one(n); res[n] = dict(info=info, bad=bad); nbad += bool(bad)
        log('VERIFY', n, info and (info['tris'], info['size'], 'zmin', info['lo'][2], 'break', info['brk'], 'open', info['open'], 'degen', info['degen'], 'inward shells', info['inward']), 'OK' if not bad else 'PROBLEMS: ' + '; '.join(bad[:6]))
    log('VERIFY files', len(names), 'with problems', nbad)
    if os.environ.get('JSON'): json.dump(res, open(os.environ['JSON'], 'w'), indent=1)
SPECIAL = {'verify': verify, 'sheets': sheets, 'scene': scene}

# ------------------------------------------------------------------ previews
def tex_node(nt, fn, data=False):
    p = os.path.join(OUT, fn); n = nt.nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(p, check_existing=True); n.image.colorspace_settings.name = 'Non-Color' if data else 'sRGB'; n.image.alpha_mode = 'CHANNEL_PACKED'; return n
def dress(m):
    """Preview shader for one material: textures on cards and bark, light noise on concrete and wood, hidden back faces on one-sided materials."""
    name = m.name.split('.')[0]; extra = BASE[name][4]; nt = m.node_tree; b = nt.nodes.get('Principled BSDF'); o = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'); src = b.outputs[0]; L = nt.links.new
    if name in CARDS or extra == 'leaf':
        tr = nt.nodes.new('ShaderNodeBsdfTranslucent'); mx = nt.nodes.new('ShaderNodeMixShader'); mx.inputs[0].default_value = .38; L(b.outputs[0], mx.inputs[1]); L(tr.outputs[0], mx.inputs[2]); src = mx.outputs[0]; b.inputs['Specular IOR Level'].default_value = .25
        if name in CARDS:
            t = tex_node(nt, CARDS[name]); L(t.outputs[0], b.inputs['Base Color']); g = nt.nodes.new('ShaderNodeBrightContrast'); g.inputs[1].default_value = .06; L(t.outputs[0], g.inputs[0]); L(g.outputs[0], tr.inputs[0])
            c = nt.nodes.new('ShaderNodeMath'); c.operation = 'GREATER_THAN'; c.inputs[1].default_value = .5; L(t.outputs[1], c.inputs[0]); tp = nt.nodes.new('ShaderNodeBsdfTransparent'); m2 = nt.nodes.new('ShaderNodeMixShader'); L(c.outputs[0], m2.inputs[0]); L(tp.outputs[0], m2.inputs[1]); L(src, m2.inputs[2]); src = m2.outputs[0]
        else: tr.inputs[0].default_value = (*BASE[name][0], 1)
    elif extra == 'bark':
        t = tex_node(nt, 'bark_palm.png'); L(t.outputs[0], b.inputs['Base Color']); n = tex_node(nt, 'bark_palm_n.png', True); nm = nt.nodes.new('ShaderNodeNormalMap'); nm.inputs[0].default_value = 1.0; L(n.outputs[0], nm.inputs[1]); L(nm.outputs[0], b.inputs['Normal'])
    elif extra in ('concrete', 'wood'):
        tc = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping'); mp.inputs['Scale'].default_value = (3, 3, 3) if extra == 'concrete' else (3, 40, 1); L(tc.outputs['UV'], mp.inputs[0]); nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 2.0; nz.inputs['Detail'].default_value = 8; L(mp.outputs[0], nz.inputs['Vector'])
        cr = nt.nodes.new('ShaderNodeValToRGB'); col = BASE[name][0]; e = cr.color_ramp.elements; lo, hi = (.72, 1.20) if extra == 'concrete' else (.55, 1.40); e[0].position = .3; e[0].color = (*[c * lo for c in col], 1); e[1].position = .7; e[1].color = (*[c * hi for c in col], 1); L(nz.outputs[0], cr.inputs[0]); L(cr.outputs[0], b.inputs['Base Color'])
    if name not in TWO_SIDED:
        g = nt.nodes.new('ShaderNodeNewGeometry'); t = nt.nodes.new('ShaderNodeBsdfTransparent'); x = nt.nodes.new('ShaderNodeMixShader'); L(g.outputs['Backfacing'], x.inputs[0]); L(src, x.inputs[1]); L(t.outputs[0], x.inputs[2]); src = x.outputs[0]
    L(src, o.inputs[0])
def stage(ground=True, sun=(.50, .58, -.72), samples=32, gcol=(.30, .285, .26)):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = int(os.environ.get('SAMPLES', samples)); sc.cycles.use_denoising = True; sc.cycles.transparent_max_bounces = 48; sc.cycles.max_bounces = 6
    try:
        p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'METAL'; p.get_devices()
        for d in p.devices: d.use = True
        sc.cycles.device = 'CPU' if os.environ.get('CPU') else 'GPU'
    except Exception as e: log('no GPU', e)
    for m in bpy.data.materials:
        if m.name.split('.')[0] in BASE and not m.get('dressed'): dress(m); m['dressed'] = 1
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; nt = w.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground'); tc = nt.nodes.new('ShaderNodeTexCoord'); sp = nt.nodes.new('ShaderNodeSeparateXYZ'); cr = nt.nodes.new('ShaderNodeValToRGB'); mr = nt.nodes.new('ShaderNodeMapRange'); mr.inputs[1].default_value = -1; mr.inputs[2].default_value = 1
    nt.links.new(tc.outputs['Generated'], sp.inputs[0]); nt.links.new(sp.outputs[2], mr.inputs[0]); nt.links.new(mr.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], bg.inputs[0]); nt.links.new(bg.outputs[0], out.inputs[0])
    e = cr.color_ramp.elements; e[0].position = 0; e[0].color = (.30, .28, .25, 1); e[1].position = 1; e[1].color = (.20, .36, .68, 1)
    for pos, col in ((.499, (.30, .28, .25, 1)), (.503, (.80, .83, .88, 1)), (.60, (.48, .63, .87, 1))): n = e.new(pos); n.color = col
    bg.inputs[1].default_value = 1.0
    if ground:
        gb = bmesh.new(); bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=2500); me = bpy.data.meshes.new('Ground'); gb.to_mesh(me); gb.free(); gm = bpy.data.materials.new('groundmat'); gm.use_nodes = True; gi = gm.node_tree.nodes.get('Principled BSDF').inputs; gi['Base Color'].default_value = (*gcol, 1); gi['Roughness'].default_value = .9
        me.materials.append(gm); g = bpy.data.objects.new('Ground', me); sc.collection.objects.link(g); g.location.z = -.003
    s = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(s); s.data.energy = 4.4; s.data.angle = rad(.8); s.data.color = (1, .95, .87); s.rotation_euler = V(sun).to_track_quat('-Z', 'Y').to_euler()
    for vt in ('Khronos PBR Neutral', 'AgX', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
def shot(fname, objs, azim=-.6, elev=.18, target=None, dist=None, lens=50, size=(1100, 700), shift=0.0):
    """azim 0 looks at the front (-Y side); positive = camera moves to +X."""
    sc = bpy.context.scene; cs = [o.matrix_world @ V(c) for o in objs if o.type == 'MESH' for c in o.bound_box]; lo = V([min(c[i] for c in cs) for i in range(3)]); hi = V([max(c[i] for c in cs) for i in range(3)]); ctr = V(target) if target else (lo + hi) / 2
    cd = bpy.data.cameras.new('cam'); cd.lens = lens; cd.clip_end = 6000; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam); d = V((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev))); q = (-d).to_track_quat('-Z', 'Y'); r, u = q @ V((1, 0, 0)), q @ V((0, 1, 0))
    big = max(size); th = 18 / lens * size[0] / big; tv = 18 / lens * size[1] / big
    if dist is None: dist = max(max(abs((c - ctr).dot(r)) / th, abs((c - ctr).dot(u)) / tv) + (c - ctr).dot(d) for c in cs) * 1.04
    cam.location = ctr + d * dist; cam.rotation_euler = q.to_euler(); sc.camera = cam; sc.render.resolution_x, sc.render.resolution_y = size; sc.render.filepath = os.path.join(PREV, fname)
    try: bpy.ops.render.render(write_still=True)
    except RuntimeError as ex: log('GPU render failed, using the CPU:', str(ex)[:80]); sc.cycles.device = 'CPU'; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam); log('rendered', fname)
def report(name, objs):
    for o in objs:
        if o.type == 'MESH':
            p = [o.matrix_world @ v.co for v in o.data.vertices]; lo = [round(min(c[i] for c in p), 2) for i in range(3)]; hi = [round(max(c[i] for c in p), 2) for i in range(3)]; log(name, o.name, 'tris', tris(o), 'pivot', [round(x, 3) for x in o.matrix_world.translation], lo, hi, [m.name for m in o.data.materials])
        else: log(name, o.name, 'EMPTY', [round(x, 3) for x in o.matrix_world.translation])
    tot = [sum(tris(o) for o in objs if o.type == 'MESH' and (o.name.endswith(s) if s else not o.name.endswith(('_L1', '_L2')))) for s in ('', '_L1', '_L2')]; log(name, 'TOTAL', tot)

def load_prop(name, lod=0):
    """Import one exported FBX; returns (roots, meshes of the wanted LOD). Materials are replaced by the preview materials of the same name."""
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, name + '.fbx')); new = [o for o in bpy.data.objects if o not in before]; suf = ('', '_L1', '_L2')[lod]; keep = []
    def base(o): return o.name.split('.')[0]
    have = any(base(o).endswith(suf) for o in new) if suf else True
    for o in new:
        if o.type != 'MESH': continue
        for s in o.material_slots:
            b = s.material.name.split('.')[0]
            if b in MATS: s.material = MATS[b]
        l = 1 if base(o).endswith('_L1') else 2 if base(o).endswith('_L2') else 0; on = (l == lod) or base(o).startswith('Lamp_'); o.hide_render = not on
        if on: keep.append(o)
    bpy.context.view_layer.update(); return [o for o in new if o.parent is None], keep
def bounds(ms):
    cs = [o.matrix_world @ V(c) for o in ms for c in o.bound_box]; return V([min(c[i] for c in cs) for i in range(3)]), V([max(c[i] for c in cs) for i in range(3)])
def place(roots, pos, yaw=0.0, scale=1.0):
    M = T(pos) @ R(0, 0, yaw) @ Matrix.Scale(scale, 4)
    for r in roots: r.matrix_world = M @ r.matrix_world
    bpy.context.view_layer.update()
def sheet(rows, fname, azim=-.45, elev=.22, size=(1100, 620), gap=.45, rowgap=.6, lens=60, lod=0, yaw=0.0):
    """Contact sheet from the exported files: rows of names, first row in front."""
    reset(); allm = []; y = 0.0
    for row in rows:
        items = [(load_prop(n, lod)) for n in row]; bb = [bounds(m) for _, m in items]; w = sum((b[1].x - b[0].x) for b in bb) + gap * (len(row) - 1); x = -w / 2; dep = max(b[1].y - b[0].y for b in bb)
        for (roots, ms), b in zip(items, bb): place(roots, (x - b[0].x, y - b[0].y if y else -b[1].y, 0), yaw); x += b[1].x - b[0].x + gap; allm += ms
        y += (dep if y else 0) + rowgap
    stage(); shot(fname, allm, azim, elev, None, None, lens, size)
# ------------------------------------------------------------------ jobs
def palm_job(fn):
    def run():
        a = fn(0); out = [a]
        for l in (1, 2): b = fn(l); b.parent = a; out.append(b)
        return out
    return run
JOBS = {}
JOBS['palm_fan'] = palm_job(palm_fan); JOBS['palm_date'] = palm_job(palm_date)
JOBS.update(REG)

def build(name):
    global LOD
    LOD = 0; RNG.seed(name); reset(); objs = JOBS[name](); LOD = 0
    report(name, objs); export_fbx(os.path.join(OUT, name + '.fbx'), objs); return objs
if __name__ == '__main__':
    fails = []; todo = ONLY or (['textures'] + list(JOBS) + ['verify', 'sheets', 'scene'])
    for name in todo:
        try:
            if name == 'textures': build_textures()
            elif name in JOBS:
                objs = build(name)
                if os.environ.get('SHOT'):
                    for o in objs: o.hide_render = o.name.endswith(('_L1', '_L2'))
                    stage(); vis = [o for o in objs if not o.hide_render]; az, el = (float(x) for x in os.environ.get('VIEW', '-.6,.15').split(',')); sz = tuple(int(x) for x in os.environ.get('SIZE', '800,1100').split(','))
                    tg = [float(x) for x in os.environ['TARGET'].split(',')] if os.environ.get('TARGET') else None; ds = float(os.environ['DIST']) if os.environ.get('DIST') else None
                    shot('_wip_' + name + os.environ.get('SUF', '') + '.png', vis, az, el, tg, ds, float(os.environ.get('LENS', 50)), sz)
            elif name.startswith('sheet='): sheet([r.split('+') for r in name[6:].split('/')], os.environ.get('NAME', '_wip_sheet.png'), *[float(x) for x in os.environ.get('VIEW', '-.45,.22').split(',')], tuple(int(x) for x in os.environ.get('SIZE', '1100,620').split(',')), lod=int(os.environ.get('LODV', 0)))
            elif name in SPECIAL: SPECIAL[name]()
            else: log('unknown', name); fails.append(name)
        except Exception as e:
            import traceback; traceback.print_exc(); log('FAIL', name, e); fails.append(name)
    log('DONE', 'fails', fails)
