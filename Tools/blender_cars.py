# Vegas Nights - car builder v2 for Blender 5.x (headless)
#   Blender -b --factory-startup --python blender_cars.py -- <fbx_out_dir> <preview_dir> [sedan,sport,suv,police,taxi,pickup]
# Each car is built from key lines (sill, shoulder, hood/deck, belt, roof, plan-view width) into two lofts:
# the lower body and a separate greenhouse (glass, pillars, black window trim). Then come booleans for wheel
# arches (with liners and lips), recessed headlights (reflector, projectors, LED strip, clear lens), grille and
# intakes, taillight clusters, panel gaps, mirrors, handles, wipers, interior and detailed wheels.
# Output: car_<kind>.fbx with objects Body, Wheel_FL/FR/RL/RR and an empty Seat (driver hip point).
import bpy, bmesh, math, os, sys, time
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 and argv[2] else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time()
def log(*a): print('[CARS %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x):
    t = clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)

# ------------------------------------------------------------------ materials
MATS, MAT_ORDER = {}, []
CAR_MATS = {
    # name: (colour, metallic, roughness, emission, extra)
    'Paint': ((0.50, 0.03, 0.04), 0.55, 0.32, 0, 'coat'), 'Paint2': ((0.92, 0.92, 0.92), 0.3, 0.3, 0, 'coat'),
    'Glass': ((0.02, 0.025, 0.03), 0.0, 0.02, 0, 'glass'), 'Lens': ((0.9, 0.9, 0.92), 0.0, 0.02, 0, 'clear'),
    'Chrome': ((0.92, 0.92, 0.94), 1.0, 0.06, 0, ''), 'Reflector': ((0.85, 0.86, 0.88), 1.0, 0.12, 0, ''),
    'Trim': ((0.022, 0.022, 0.025), 0.1, 0.5, 0, ''), 'Rubber': ((0.018, 0.018, 0.018), 0.0, 0.88, 0, ''),
    'Rim': ((0.70, 0.71, 0.74), 1.0, 0.22, 0, ''), 'Disc': ((0.30, 0.30, 0.31), 1.0, 0.45, 0, ''),
    'Headlight': ((0.95, 0.95, 0.92), 0.0, 0.05, 0.6, ''), 'DRL': ((1.0, 1.0, 1.0), 0.0, 0.1, 6, ''),
    'Taillight': ((0.55, 0.01, 0.015), 0.0, 0.08, 0.5, ''), 'Signal': ((1.0, 0.42, 0.02), 0.0, 0.1, 0.4, ''),
    'Interior': ((0.05, 0.045, 0.042), 0.0, 0.75, 0, ''), 'Plate': ((0.9, 0.9, 0.86), 0.0, 0.45, 0, ''),
    'Caliper': ((0.70, 0.05, 0.03), 0.3, 0.35, 0, ''), 'SirenRed': ((1.0, 0.04, 0.04), 0.0, 0.2, 2, ''),
    'SirenBlue': ((0.05, 0.2, 1.0), 0.0, 0.2, 2, ''), 'TaxiSign': ((1.0, 0.82, 0.15), 0.0, 0.3, 1.5, ''),
}

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene; sc.render.fps = 30
    return sc

def make_material(name, col, metal, rough, emit, extra):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (col[0], col[1], col[2], 1.0); m.metallic = metal; m.roughness = rough
    try:
        m.use_nodes = True
        b = m.node_tree.nodes.get('Principled BSDF')
        b.inputs['Base Color'].default_value = (*col, 1); b.inputs['Metallic'].default_value = metal; b.inputs['Roughness'].default_value = rough
        if emit:
            b.inputs['Emission Color'].default_value = (*col, 1); b.inputs['Emission Strength'].default_value = emit
        if extra == 'coat':
            b.inputs['Coat Weight'].default_value = 1.0; b.inputs['Coat Roughness'].default_value = 0.03
        if extra in ('glass', 'clear'):
            b.inputs['Transmission Weight'].default_value = 1.0 if extra == 'clear' else 0.85
            b.inputs['IOR'].default_value = 1.5
            if extra == 'glass': b.inputs['Base Color'].default_value = (0.25, 0.28, 0.3, 1)
    except Exception as e:
        print('material', name, e)
    return m

def setup_mats():
    MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit, extra) in CAR_MATS.items():
        MATS[name] = make_material(name, col, metal, rough, emit, extra); MAT_ORDER.append(name)

def MI(name): return MAT_ORDER.index(name)

def new_obj(name, bm, mat=None, smooth=None):
    if mat is not None:
        for f in bm.faces: f.material_index = MI(mat)
    if smooth is not None:
        for f in bm.faces: f.smooth = smooth
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob

def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me
    if old.users == 0: bpy.data.meshes.remove(old)

def subdivide(ob, levels=2):
    m = ob.modifiers.new('Sub', 'SUBSURF'); m.levels = levels; m.render_levels = levels
    apply_mods(ob)

def bm_box(sx, sy, sz, bevel=0.0, seg=3):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((sx, sy, sz, 1.0)))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=bevel, segments=seg, affect='EDGES', profile=0.5)
    for f in bm.faces: f.smooth = bevel > 0
    return bm

def bm_cyl(r1, r2, depth, seg=16, caps=True):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r1, radius2=r2, depth=depth)
    for f in bm.faces: f.smooth = len(f.verts) == 4
    return bm

def bm_sphere(r, u=16, v=10):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r)
    for f in bm.faces: f.smooth = True
    return bm

def bm_torus(R, r, seg=32, sides=8, arc=2 * math.pi, a0=0.0):
    bm = bmesh.new(); rings = []; closed = arc >= 2 * math.pi - 1e-6
    n = seg if closed else seg + 1
    for i in range(n):
        a = a0 + arc * i / seg; ring = []
        for j in range(sides):
            b = 2 * math.pi * j / sides
            ring.append(bm.verts.new(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b))))
        rings.append(ring)
    for i in range(seg):
        for j in range(sides):
            f = bm.faces.new((rings[i][j], rings[(i + 1) % n][j], rings[(i + 1) % n][(j + 1) % sides], rings[i][(j + 1) % sides])); f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def bm_lathe_x(profile, seg=40, closed=False):
    """Revolve (axial x, radius r) points around the X axis (clockwise in the x-right/r-up plane = outward normals)."""
    bm = bmesh.new(); rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg; ca, sa = math.cos(a), math.sin(a)
        rings.append([bm.verts.new((x, r * ca, r * sa)) for (x, r) in profile])
    n = len(profile)
    for i in range(seg):
        A, B = rings[i], rings[(i + 1) % seg]
        for k in range(n - 1 + (1 if closed else 0)):
            k2 = (k + 1) % n
            try:
                f = bm.faces.new((A[k], B[k], B[k2], A[k2])); f.smooth = True
            except ValueError:
                pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    return bm

def place(bm, pos=(0, 0, 0), rot=None):
    if rot: bm.transform(Euler(rot, 'XYZ').to_matrix().to_4x4())
    bm.transform(Matrix.Translation(Vector(pos)))
    return bm

def box_at(sx, sy, sz, pos, mat, bevel=0.0, rot=None, name='box'):
    return new_obj(name, place(bm_box(sx, sy, sz, bevel), pos, rot), mat)

def join(objs, name):
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')        # only the licence plates carry real UVs
    for ob in objs:
        tmp = bmesh.new(); tmp.from_mesh(ob.data); tmp.transform(ob.matrix_world)
        tuv = tmp.loops.layers.uv.active
        vmap = {v: bm.verts.new(v.co) for v in tmp.verts}
        for f in tmp.faces:
            try:
                nf = bm.faces.new([vmap[v] for v in f.verts]); nf.material_index = f.material_index; nf.smooth = f.smooth
                if tuv is not None:
                    for l0, l1 in zip(f.loops, nf.loops): l1[uvl].uv = l0[tuv].uv
            except ValueError:
                pass
        for e in tmp.edges:
            if not e.smooth:
                ne = bm.edges.get((vmap[e.verts[0]], vmap[e.verts[1]]))
                if ne: ne.smooth = False
        tmp.free()
    for ob in objs: bpy.data.objects.remove(ob)
    return new_obj(name, bm)

def prune_materials(ob):
    me = ob.data
    used = sorted({p.material_index for p in me.polygons})
    keep = [me.materials[i] for i in used]
    remap = {old: new for new, old in enumerate(used)}
    idx = [remap[p.material_index] for p in me.polygons]
    me.materials.clear()
    for m in keep: me.materials.append(m)
    for p, i in zip(me.polygons, idx): p.material_index = i

def sharpen(ob, deg=38):
    try: ob.data.set_sharp_from_angle(angle=math.radians(deg))
    except Exception as e: log('sharp-from-angle unavailable', e)

def boolean(target, cutter, op='DIFFERENCE'):
    m = target.modifiers.new('bool', 'BOOLEAN'); m.object = cutter; m.operation = op
    for attr, val in (('solver', 'EXACT'), ('material_mode', 'INDEX'), ('use_self', False)):
        try: setattr(m, attr, val)
        except Exception: pass
    try:
        apply_mods(target)
    except Exception as e:
        log('boolean failed', e); target.modifiers.clear()
    bpy.data.objects.remove(cutter)

def ray(bvh, o, d):
    d = Vector(d).normalized()
    loc, n, i, dist = bvh.ray_cast(Vector(o), d, 60.0)
    if loc is None: return None, None
    if n.dot(d) > 0: n = -n
    return loc, n

def patch(bvh, mat, mode, u0, u1, v0, v1, nu=8, nv=4, off=.005, name='patch', shape=None, uvs=False):
    """Grid projected onto the body along an axis. shape(u01, v01) -> bool keeps rounded / slanted outlines.
    uvs=True maps the grid to 0..1 texture space as seen from outside (licence plates)."""
    bm = bmesh.new(); grid = []; nrm = {}; uvc = {}
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            fu, fv = i / nu, j / nv
            u = u0 + (u1 - u0) * fu; v = v0 + (v1 - v0) * fv
            if shape: u, v = shape(u, v, fu, fv)
            o, d = {'front': ((u, -12, v), (0, 1, 0)), 'rear': ((u, 12, v), (0, -1, 0)), 'left': ((12, u, v), (-1, 0, 0)),
                    'right': ((-12, u, v), (1, 0, 0)), 'top': ((u, v, 12), (0, 0, -1))}[mode]
            loc, n = ray(bvh, o, d)
            if loc is None: row.append(None); continue
            vv = bm.verts.new(loc + n * off); nrm[vv] = n; row.append(vv); uvc[vv] = (1 - fu if mode == 'rear' else fu, fv)
        grid.append(row)
    for j in range(nv):
        for i in range(nu):
            q = (grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i])
            if None in q: continue
            f = bm.faces.new(q); f.smooth = True; f.normal_update()
            if f.normal.dot(sum((nrm[x] for x in q), Vector())) < 0: f.normal_flip()
    if uvs:
        uvl = bm.loops.layers.uv.new('UVMap')
        for f in bm.faces:
            for l in f.loops: l[uvl].uv = uvc[l.vert]
    return new_obj(name, bm, mat)

def ribbon(hits, width, mat, off=.002, name='rib'):
    pts = [(p + n * off, n) for p, n in hits if p is not None]
    if len(pts) < 2: return None
    bm = bmesh.new(); vs = []
    for i, (p, n) in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)][0] - pts[max(i - 1, 0)][0]).normalized()
        sd = n.cross(t).normalized() * width * .5
        vs.append((bm.verts.new(p - sd), bm.verts.new(p + sd)))
    for i in range(len(vs) - 1):
        a, b = vs[i]; c, d = vs[i + 1]
        f = bm.faces.new((a, b, d, c)); f.smooth = True; f.normal_update()
        if f.normal.dot(pts[i][1]) < 0: f.normal_flip()
    return new_obj(name, bm, mat)

def export_fbx(path, objs):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')

# ------------------------------------------------------------------ key lines
def curve(table):
    """Smooth monotone-ish interpolation through (y, value) points."""
    ys = [p[0] for p in table]; vs = [p[1] for p in table]; n = len(table)
    ms = []
    for i in range(n):
        if i == 0: m = (vs[1] - vs[0]) / (ys[1] - ys[0])
        elif i == n - 1: m = (vs[-1] - vs[-2]) / (ys[-1] - ys[-2])
        else:
            d0 = (vs[i] - vs[i - 1]) / (ys[i] - ys[i - 1]); d1 = (vs[i + 1] - vs[i]) / (ys[i + 1] - ys[i])
            m = 0.0 if d0 * d1 <= 0 else 2 / (1 / d0 + 1 / d1)
        ms.append(m)
    def f(y):
        if y <= ys[0]: return vs[0]
        if y >= ys[-1]: return vs[-1]
        for i in range(n - 1):
            if ys[i] <= y <= ys[i + 1]:
                h = ys[i + 1] - ys[i]; t = (y - ys[i]) / h
                h00 = 2 * t ** 3 - 3 * t ** 2 + 1; h10 = t ** 3 - 2 * t ** 2 + t; h01 = -2 * t ** 3 + 3 * t ** 2; h11 = t ** 3 - t ** 2
                return h00 * vs[i] + h10 * h * ms[i] + h01 * vs[i + 1] + h11 * h * ms[i + 1]
        return vs[-1]
    return f

SPECS = {
    'sedan': dict(
        y0=-2.44, y1=2.44, axles=(-1.46, 1.37), r=.345, tw=.235, track=.80, W=.925, spokes='split5',
        bottom=[(-2.44, .34), (-2.36, .25), (-2.15, .19), (-1.8, .16), (1.8, .16), (2.2, .22), (2.44, .36)],
        sill=[(-2.44, .40), (-2.3, .33), (-1.9, .30), (1.9, .30), (2.3, .36), (2.44, .44)],
        shoulder=[(-2.44, .715), (-2.3, .77), (-1.8, .80), (0, .83), (1.8, .86), (2.3, .87), (2.44, .865)],
        top=[(-2.44, .755), (-2.34, .785), (-2.1, .82), (-1.4, .87), (-.8, .915), (-.7, .925), (1.5, .975), (1.6, .985), (2.1, .985), (2.36, .975), (2.44, .935)],
        crown=.035, plan_front=.40, plan_rear=.34,
        gh=dict(y_cowl=-.82, y_rf=-.03, y_rr=.80, y_deck=1.56, z_roof=1.45, belt=[(-.82, .925), (1.56, .985)], wg=.79, wr=.655, crown=.03,
                y_b=.30, a_pillar='paint', rear='sedan'),
        hl=dict(x=(.47, .86), z=(.585, .695), slant=.025), grille=dict(x=.36, z=(.46, .63)), intake=dict(x=.55, z=(.27, .38)),
        tl=dict(x=(.30, .90), z=(.73, .875)), plate_f=.36, plate_r=.58, doors=[-.78, .32, 1.28], handles=[-.10, .95],
        hip=(.37, -.02, .56), cowl_z=.925, exhaust=[-.52], seats_rear=1.0),
    'sport': dict(
        y0=-2.27, y1=2.27, axles=(-1.33, 1.25), r=.35, tw=.265, track=.835, W=.965, spokes='y10',
        bottom=[(-2.27, .24), (-2.18, .16), (-1.9, .12), (-1.6, .11), (1.6, .11), (2.0, .14), (2.27, .26)],
        sill=[(-2.27, .30), (-2.1, .24), (-1.7, .22), (1.6, .22), (2.1, .27), (2.27, .33)],
        shoulder=[(-2.27, .56), (-2.05, .66), (-1.33, .79), (-.75, .73), (0, .72), (.65, .75), (1.25, .815), (1.95, .79), (2.27, .75)],
        top=[(-2.27, .60), (-2.17, .64), (-1.8, .72), (-1.33, .835), (-.62, .80), (-.55, .81), (1.25, .86), (1.75, .87), (1.85, .875), (2.15, .87), (2.27, .82)],
        crown=[(-2.27, .0), (-1.9, -.02), (-1.33, -.05), (-.8, -.025), (-.55, .02), (1.0, .02), (1.25, -.03), (1.8, -.02), (2.27, .0)],
        plan_front=.36, plan_rear=.32, arch_c=.05,
        gh=dict(y_cowl=-.58, y_rf=.10, y_rr=.80, y_deck=1.80, z_roof=1.255, belt=[(-.58, .81), (1.80, .87)], wg=.80, wr=.60, crown=.025,
                y_b=None, a_pillar='paint', rear='fastback'),
        hl=dict(x=(.52, .885), z=(.47, .56), slant=.05), grille=dict(x=.33, z=(.33, .45)), intake=dict(x=.70, z=(.20, .32)),
        tl=dict(x=(.30, .93), z=(.70, .79)), plate_f=.28, plate_r=.48, doors=[-.50, 1.05], handles=[.82],
        hip=(.38, .16, .40), cowl_z=.81, exhaust=[-.58, -.46, .46, .58], seats_rear=None, spoiler=True),
    'suv': dict(
        y0=-2.46, y1=2.46, axles=(-1.50, 1.42), r=.40, tw=.255, track=.86, W=.985, spokes='six',
        bottom=[(-2.46, .46), (-2.36, .36), (-2.1, .27), (-1.9, .23), (1.9, .23), (2.25, .30), (2.46, .44)],
        sill=[(-2.46, .52), (-2.3, .45), (-1.95, .42), (1.95, .42), (2.3, .47), (2.46, .52)],
        shoulder=[(-2.46, .92), (-2.3, 1.0), (-1.8, 1.03), (0, 1.05), (1.8, 1.07), (2.3, 1.07), (2.46, 1.05)],
        top=[(-2.46, .96), (-2.36, 1.0), (-2.0, 1.05), (-1.4, 1.10), (-1.05, 1.13), (-.98, 1.14), (2.30, 1.18), (2.38, 1.17), (2.46, 1.12)],
        crown=.03, plan_front=.36, plan_rear=.26,
        gh=dict(y_cowl=-1.00, y_rf=-.34, y_rr=2.12, y_deck=2.36, z_roof=1.79, belt=[(-1.0, 1.14), (2.36, 1.18)], wg=.86, wr=.765, crown=.025,
                y_b=.40, y_c=1.38, a_pillar='paint', rear='hatch'),
        hl=dict(x=(.52, .90), z=(.86, .98), slant=.0), grille=dict(x=.47, z=(.66, .92)), intake=dict(x=.62, z=(.40, .55)),
        tl=dict(x=(.72, .955), z=(1.0, 1.24), vertical=True), plate_f=.50, plate_r=.78, doors=[-1.0, .38, 1.36], handles=[-.30, .80],
        hip=(.38, -.22, .80), cowl_z=1.14, exhaust=[-.55], seats_rear=1.05, rails=True, cladding=True),
}
SPECS['pickup'] = dict(
    y0=-2.92, y1=2.96, axles=(-1.94, 1.75), r=.405, tw=.27, track=.865, W=1.0, spokes='six',
    bottom=[(-2.92, .50), (-2.82, .40), (-2.5, .32), (-2.2, .30), (2.4, .32), (2.75, .42), (2.96, .55)],
    sill=[(-2.92, .56), (-2.75, .50), (-2.3, .46), (2.5, .46), (2.8, .52), (2.96, .60)],
    lip_a0=11, shoulder=[(-2.92, 1.07), (-2.75, 1.12), (-2.2, 1.145), (0, 1.15), (1.0, 1.16), (2.6, 1.18), (2.96, 1.16)],
    top=[(-2.92, 1.15), (-2.8, 1.205), (-2.4, 1.245), (-1.6, 1.275), (-1.12, 1.295), (-1.02, 1.30), (.9, 1.33), (1.0, 1.33), (2.8, 1.35), (2.96, 1.33)],
    crown=.03, plan_front=.26, plan_rear=.13,
    gh=dict(y_cowl=-1.05, y_rf=-.42, y_rr=.92, y_deck=1.02, z_roof=1.93, belt=[(-1.05, 1.30), (1.02, 1.33)], wg=.86, wr=.74, crown=.025,
            y_b=.22, a_pillar='paint', rear='hatch'),
    hl=dict(x=(.60, .93), z=(.92, 1.09), slant=.0), grille=dict(x=.54, z=(.74, 1.10)), intake=dict(x=.60, z=(.46, .58)),
    tl=dict(x=(.845, .975), z=(.98, 1.24), vertical=True), plate_f=.60, plate_r=.60, doors=[-1.02, .22, .90], handles=[.06, .75],
    hip=(.40, -.32, .92), cowl_z=1.30, exhaust=[], seats_rear=.52, bed=dict(x=.72, y=(1.12, 2.86), z=(.92, 2.0)))
SPECS['police'] = dict(base='sedan', twotone=True, police=True)
SPECS['taxi'] = dict(base='sedan', taxi=True)

# ------------------------------------------------------------------ lofts
def plan_factor(y, S):
    """Plan-view rounding of the nose and tail: 1 in the middle, shrinking near the ends."""
    y0, y1 = S['y0'], S['y1']
    rf, rr = S['plan_front'], S['plan_rear']
    f = 1.0
    if y < y0 + rf:
        t = (y0 + rf - y) / rf; f = min(f, (1 - t ** 2.6) ** (1 / 2.6) * .19 + .81 if t < 1 else .81)
    if y > y1 - rr:
        t = (y - (y1 - rr)) / rr; f = min(f, (1 - t ** 2.4) ** (1 / 2.4) * .17 + .83 if t < 1 else .83)
    return f

def lower_ring(y, S, K):
    zb, zr, zs, zt = K['bottom'](y), K['sill'](y), K['shoulder'](y), K['top'](y)
    zt = max(zt, zs + .045)
    W = S['W']; f = plan_factor(y, S)
    w = W * f; wr = (W - .05) * f
    cr = K['crown'](y)
    half = [(0.0, zb), (wr * .7, zb), (wr - .02 * f, zb + .015), (wr, zr), (w - .016 * f, zr + .07), (w, zr + (zs - zr) * .45),
            (w - .006 * f, zs - .035), (w + .003 * f, zs), (w - .035 * f, zs + .03), (w - .10 * f, zt - .008), (w * .55, zt + cr * .7), (0.0, zt + cr)]
    return half

def greenhouse_profile(y, S, K):
    G = S['gh']; zb = K['belt'](y); zg = K['groof'](y)
    hs = clamp((zg - zb) / .10, 0.0, 1.0)
    wg = G['wg'] * plan_factor(y, S)
    # the roof narrows into the A-pillars and rear pillars
    a = sstep(G['y_cowl'], G['y_rf'], y) if y < G['y_rf'] else 1.0
    b = sstep(G['y_deck'], G['y_rr'], y) if y > G['y_rr'] else 1.0
    wr = lerp(wg * .93, G['wr'], min(a, b))
    cr = G['crown'] * hs
    return [(0.0, zb - .03), (wg + .012, zb - .03), (wg, zb), (wg - (wg - wr) * .42, zb + (zg - zb) * .52), (wr + .02 * hs, zg - .035 * hs),
            (wr, zg - .012 * hs), (wr * .5, zg + cr * .75), (0.0, zg + cr)], zb, zg

def loft(stations, half_fn, mat_fn, creases, name, cap_front=True, cap_rear=True, cap_crease=.6):
    """Generic loft: stations along y, half profile mirrored into a ring; mat_fn(i_station, seg_index, n_half) -> material."""
    bm = bmesh.new(); cl = bm.edges.layers.float.get('crease_edge') or bm.edges.layers.float.new('crease_edge')
    rings = []; nh = None
    for y in stations:
        half = half_fn(y)
        nh = len(half)
        ring2d = half + [(-x, z) for (x, z) in reversed(half[1:-1])]
        rings.append([bm.verts.new((x, y, z)) for (x, z) in ring2d])
    R = len(rings[0])
    for i in range(len(rings) - 1):
        for k in range(R):
            a, b, c, d = rings[i][k], rings[i][(k + 1) % R], rings[i + 1][(k + 1) % R], rings[i + 1][k]
            try:
                f = bm.faces.new((a, b, c, d))
            except ValueError:
                continue
            seg = k if k < nh - 1 else R - 1 - k
            f.material_index = MI(mat_fn(i, seg, nh)); f.smooth = True
    if cap_front:
        f = bm.faces.new(list(reversed(rings[0]))); f.material_index = MI(mat_fn(-1, 0, nh)); f.smooth = True
    if cap_rear:
        f = bm.faces.new(rings[-1]); f.material_index = MI(mat_fn(-2, 0, nh)); f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # recalc can settle on an inside-out orientation for thin shells: make sure the shell faces outwards
    cen = sum((v.co for v in bm.verts), Vector()) / max(1, len(bm.verts))
    out = sum(f.normal.dot(f.calc_center_median() - Vector((0, f.calc_center_median().y, cen.z))) * f.calc_area() for f in bm.faces)
    if out < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    for i in range(len(rings) - 1):
        for k, c in creases.items():
            for kk in (k, R - k) if 0 < k < nh - 1 else (k,):
                ed = bm.edges.get((rings[i][kk % R], rings[i + 1][kk % R]))
                if ed: ed[cl] = max(ed[cl], c)
    for ring, on in ((rings[0], cap_front), (rings[-1], cap_rear)):
        if not on: continue
        for k in range(R):
            ed = bm.edges.get((ring[k], ring[(k + 1) % R]))
            if ed: ed[cl] = max(ed[cl], cap_crease)
    return bm, rings, cl

def build_body(S):
    K = {k: curve(S[k]) for k in ('bottom', 'sill', 'shoulder', 'top')}
    K['crown'] = curve(S['crown']) if isinstance(S['crown'], list) else (lambda y, c=S['crown']: c)
    G = S['gh']
    K['belt'] = curve(G['belt'])
    yr0, yr1 = G['y_rf'], G['y_rr']
    zbelt = K['belt']
    def groof(y):
        zr = G['z_roof']
        if y <= G['y_cowl']: return zbelt(y) + .004
        if y < yr0:
            t = (y - G['y_cowl']) / (yr0 - G['y_cowl'])
            return lerp(zbelt(y) + .004, zr - .02, 1 - (1 - t) ** 1.35) + .02 * sstep(.6, 1, t)
        if y <= yr1:
            t = (y - yr0) / (yr1 - yr0); return zr + .012 * math.sin(math.pi * t) - .01 * t
        t = (y - yr1) / (G['y_deck'] - yr1)
        if G['rear'] == 'hatch': return lerp(zr - .01, zbelt(y) + .004, t ** 1.6)
        if G['rear'] == 'fastback': return lerp(zr - .01, zbelt(y) + .004, t ** .85)
        return lerp(zr - .01, zbelt(y) + .004, t ** 1.15)
    K['groof'] = groof
    y0, y1 = S['y0'], S['y1']
    # stations: dense at the ends and around the greenhouse corners
    st = [y0, y0 + .006, y0 + .02, y0 + .045, y0 + .08, y0 + .13, y0 + .20, y0 + .29, y0 + .40]
    y = y0 + .55
    while y < y1 - .55: st.append(y); y += .17
    st += [y1 - .40, y1 - .29, y1 - .20, y1 - .13, y1 - .08, y1 - .045, y1 - .02, y1 - .006, y1]
    st = sorted(set(round(v, 4) for v in st))
    def lower_mat(i, seg, nh):
        if i < 0: return 'Paint'
        if seg <= 2: return 'Trim'
        if seg == 3 and S.get('cladding'): return 'Trim'
        if S.get('twotone') and seg in (4, 5, 6): return 'Paint2'
        return 'Paint'
    bm, rings, cl = loft(st, lambda yy: lower_ring(yy, S, K), lower_mat, {3: .85, 7: 1.0, 9: .55}, 'lower', cap_crease=.8)
    body = new_obj('Body_lower', bm)
    # greenhouse stations
    gst = []
    ys0, ys1 = G['y_cowl'], G['y_deck']
    for t in (0, .03, .08, .16, .26, .38, .52, .68, .84, 1.0): gst.append(lerp(ys0, G['y_rf'], t))
    y = G['y_rf'] + .12
    while y < G['y_rr'] - .06: gst.append(y); y += .14
    for t in (0, .14, .3, .48, .66, .82, .93, 1.0): gst.append(lerp(G['y_rr'], ys1, t))
    pill = []
    if G.get('y_b') is not None: pill += [G['y_b'] - .045, G['y_b'] + .045]
    if G.get('y_c') is not None: pill += [G['y_c'] - .04, G['y_c'] + .04]
    gst = sorted(set(round(v, 4) for v in gst + pill))
    def zone(yy):
        if yy < G['y_rf'] - 1e-4: return 'ws'
        if yy > G['y_rr'] + 1e-4: return 'rear'
        return 'roof'
    def gh_mat(i, seg, nh):
        if i < 0: return 'Trim'
        ya, yb = gst[i], gst[i + 1]; ym = (ya + yb) / 2; z = zone(ym)
        if seg in (0, 1): return 'Trim'
        if seg in (2, 3):   # side glass
            if G.get('y_b') is not None and abs(ym - G['y_b']) < .046: return 'Trim'
            if G.get('y_c') is not None and abs(ym - G['y_c']) < .041: return 'Trim'
            if ym < G['y_cowl'] + .10: return 'Trim'
            if z == 'rear':
                if G['rear'] == 'sedan':
                    if ym < G['y_rr'] + .04: return 'Trim'
                    return 'Glass' if ym < G['y_rr'] + .30 * (ys1 - G['y_rr']) else 'Paint'
                if G['rear'] == 'fastback': return 'Glass' if ym < G['y_rr'] + .16 else 'Paint'
                return 'Paint'
            if G['rear'] == 'hatch' and ym > G['y_rr'] - .12: return 'Paint'
            return 'Glass'
        if seg == 4:        # drip / window frame top
            return 'Trim' if z == 'roof' else 'Paint'
        # roof / windshield / rear glass
        if z == 'ws': return 'Glass'
        if z == 'rear': return 'Glass' if (G['rear'] != 'fastback' or ym < G['y_rr'] + .55) else 'Paint'
        if S.get('taxi'): return 'Paint'
        return 'Paint'
    def gh_half(yy):
        h, zb, zg = greenhouse_profile(yy, S, K); return h
    gbm, grings, gcl = loft(gst, gh_half, gh_mat, {2: 1.0, 4: .7, 5: .55}, 'greenhouse', cap_crease=.3)
    # crisp glass edges at pillar stations
    R = len(grings[0])
    for i, yy in enumerate(gst):
        sharp = any(abs(yy - p) < 1e-3 for p in pill) or abs(yy - G['y_rf']) < .02 or abs(yy - G['y_rr']) < .02
        if sharp:
            for k in range(R):
                ed = gbm.edges.get((grings[i][k], grings[i][(k + 1) % R]))
                if ed: ed[gcl] = .9
    gh = new_obj('Greenhouse', gbm)
    log('greenhouse faces', len(gh.data.polygons))
    subdivide(body, 1); subdivide(gh, 1)
    return body, gh, K

def arches(body, S):
    W = S['W']; r = S['r']; ac = S.get('arch_c', .075)
    for y in S['axles']:
        for s in (1, -1):
            bm = bm_cyl(r + ac, r + ac, .9, 56)
            bm.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); bm.transform(Matrix.Translation((s * (W + .2), y, r + .01)))
            boolean(body, new_obj('cut', bm, 'Trim'))
    parts = []
    for y in S['axles']:
        for s in (1, -1):
            # wheel well liner (inside faces) and an arch lip
            liner = bmesh.new()
            segs = 28; x0, x1 = S['track'] - S['tw'] / 2 - .08, W - .015; R0 = r + ac - .005
            ring0, ring1 = [], []
            for i in range(segs + 1):
                la = S.get('lip_a0', -10) - 10; a = math.radians(la + (180 - 2 * la) * i / segs)
                yy, zz = y + R0 * math.cos(a), r + .01 + R0 * math.sin(a)
                ring0.append(liner.verts.new((s * x0, yy, zz))); ring1.append(liner.verts.new((s * x1, yy, zz)))
            for i in range(segs):
                f = liner.faces.new((ring0[i], ring0[i + 1], ring1[i + 1], ring1[i]))
                f.normal_update()
                c = f.calc_center_median(); out = Vector((0, c.y - y, c.z - (r + .01)))
                if f.normal.dot(out) > 0: f.normal_flip()
                f.smooth = True
            cap = liner.faces.new(ring0 if s > 0 else list(reversed(ring0)))
            parts.append(new_obj('liner', liner, 'Trim'))
            lip = bm_torus(r + ac + .003, .011, 40, 8, arc=math.radians(180 - 2 * S.get('lip_a0', -10)), a0=math.radians(S.get('lip_a0', -10)))
            lip.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); lip.transform(Matrix.Diagonal((1, 1, 1.0, 1)))
            lip.transform(Matrix.Rotation(math.pi / 2, 4, 'X'))
            lip.transform(Matrix.Translation((s * (W - .004), y, r + .01)))
            parts.append(new_obj('lip', lip, 'Trim' if S.get('cladding') else 'Paint'))
    return parts

# ------------------------------------------------------------------ details
def front_details(body, S, parts):
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    y0 = S['y0']; hl = S['hl']; add = parts.append
    def slanted(s, hl):
        def shape(u, v, fu, fv):
            return u, v + hl['slant'] * (fu if s > 0 else 1 - fu)
        return shape
    cuts = []
    for s in (1, -1):
        a, b = sorted((s * hl['x'][0], s * hl['x'][1]))
        z0, z1 = hl['z']
        sh = slanted(s, hl)
        lens = patch(bvh, 'Lens', 'front', a, b, z0, z1, 12, 4, .004, 'lens', sh)
        refl = patch(bvh, 'Reflector', 'front', a + s * .0, b, z0 + .008, z1 - .008, 12, 3, -.045, 'refl', sh)
        drl = patch(bvh, 'DRL', 'front', a + .015, b - .015, z1 - .022, z1 - .012, 12, 1, -.012, 'drl', sh)
        sig = patch(bvh, 'Signal', 'front', (b - .07) if s > 0 else a, b if s > 0 else (a + .07), z0 + .012, z0 + .035, 2, 1, -.02, 'sig', sh)
        for o in (lens, refl, drl, sig):
            if o: add(o)
        # projector lenses
        for k, fx in enumerate((.32, .62)):
            px = lerp(a, b, fx if s > 0 else 1 - fx); pz = (z0 + z1) / 2 + hl['slant'] * (fx if s > 0 else 1 - fx) * .5 - .006
            loc, n = ray(bvh, (px, -12, pz), (0, 1, 0))
            if loc is None: continue
            pr = bm_cyl(.032, .028, .03, 24); pr.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); pr.transform(Matrix.Translation(loc + Vector((0, .035, 0))))
            add(new_obj('proj', pr, 'Reflector'))
            dome = bm_sphere(.026, 18, 10); dome.transform(Matrix.Diagonal((1, .55, 1, 1))); dome.transform(Matrix.Translation(loc + Vector((0, .018, 0))))
            add(new_obj('projlens', dome, 'Headlight'))
        # cutter prism through the nose for the light housing
        cb = bmesh.new(); pts = []
        for fu, fv in ((0, 0), (1, 0), (1, 1), (0, 1)):
            u = lerp(a, b, fu) + (.006 if fu == 0 else -.006); v = lerp(z0, z1, fv) + hl['slant'] * (fu if s > 0 else 1 - fu) + (.006 if fv == 0 else -.006)
            pts.append((u, v))
        vf = [cb.verts.new((u, y0 - .3, v)) for u, v in pts]; vb = [cb.verts.new((u, y0 + .30, v)) for u, v in pts]
        cb.faces.new(vf); cb.faces.new(list(reversed(vb)))
        for i in range(4): cb.faces.new((vf[i], vb[i], vb[(i + 1) % 4], vf[(i + 1) % 4]))
        bmesh.ops.recalc_face_normals(cb, faces=cb.faces)
        cuts.append(new_obj('hlcut', cb, 'Trim'))
    # grille + intake openings
    gx, (gz0, gz1) = S['grille']['x'], S['grille']['z']
    ix, (iz0, iz1) = S['intake']['x'], S['intake']['z']
    for (x, z0, z1, nm) in ((gx, gz0, gz1, 'grille'), (ix, iz0, iz1, 'intake')):
        cb = bm_box(2 * x, .6, z1 - z0, .02, 2); cb.transform(Matrix.Translation((0, y0, (z0 + z1) / 2)))
        cuts.append(new_obj(nm + 'cut', cb, 'Trim'))
        back = patch(bvh, 'Trim', 'front', -x, x, z0, z1, 10, 3, -.05, nm + 'back')
        if back: add(back)
        n = max(3, int((z1 - z0) / .028))
        for k in range(n):
            zz = lerp(z0 + .012, z1 - .012, k / max(1, n - 1))
            sl = patch(bvh, 'Chrome' if nm == 'grille' and not S.get('police') else 'Trim', 'front', -x + .01, x - .01, zz - .005, zz + .005, 10, 1, -.012, nm + 'slat')
            if sl: add(sl)
        if nm == 'grille':
            rim = patch(bvh, 'Chrome', 'front', -x - .01, x + .01, z1 - .004, z1 + .012, 10, 1, .002, 'grillerim')
            if rim: add(rim)
    # fog lamps
    for s in (1, -1):
        fx = s * (ix + .12)
        loc, n = ray(bvh, (fx, -12, (iz0 + iz1) / 2), (0, 1, 0))
        if loc is not None:
            fl = bm_cyl(.035, .035, .02, 20); fl.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); fl.transform(Matrix.Translation(loc + n * .002))
            add(new_obj('fog', fl, 'Headlight'))
            ring_ = bm_torus(.04, .006, 24, 6); ring_.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); ring_.transform(Matrix.Translation(loc + n * .004))
            add(new_obj('fogring', ring_, 'Chrome'))
    plate = patch(bvh, 'Plate', 'front', -.155, .155, S['plate_f'], S['plate_f'] + .155, 4, 2, .008, 'plate', uvs=True)
    if plate: add(plate)
    for c in cuts: boolean(body, c)

def rear_details(body, S, parts):
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    tl = S['tl']; add = parts.append; y1 = S['y1']
    for s in (1, -1):
        a, b = sorted((s * tl['x'][0], s * tl['x'][1])); z0, z1 = tl['z']
        lens = patch(bvh, 'Taillight', 'rear', a, b, z0, z1, 30, 8, .010, 'tail')
        if lens: add(lens)
        bar = patch(bvh, 'Taillight', 'rear', a + .03, b - .02, z1 - .03, z1 - .018, 30, 1, .014, 'led')
        if bar: add(bar)
        rev = patch(bvh, 'Lens', 'rear', (a + .02) if s > 0 else (b - .12), (a + .12) if s > 0 else (b - .02), z0 + .01, z0 + .04, 6, 2, .0125, 'rev')
        if rev: add(rev)
        border = patch(bvh, 'Trim', 'rear', a - .008, b + .008, z0 - .008, z1 + .008, 30, 8, .005, 'tailborder')
        if border: add(border)
        if tl.get('vertical') is None:
            # wrap the cluster around the corner on the side
            loc, n = ray(bvh, (s * 12, y1 - .1, (z0 + z1) / 2), (-s, 0, 0))
            if loc is not None:
                side = patch(bvh, 'Taillight', 'left' if s > 0 else 'right', y1 - .2, y1 - .02, z0 + .01, z1 - .01, 12, 6, .010, 'tailside')
                if side: add(side)
        refl = patch(bvh, 'Taillight', 'rear', s * .7 - .05, s * .7 + .05, S['bottom'][-1][1] + .05, S['bottom'][-1][1] + .07, 2, 1, .004, 'refl')
        if refl: add(refl)
    if S.get('lightbar'):
        lb = patch(bvh, 'Taillight', 'rear', -S['tl']['x'][0], S['tl']['x'][0], S['tl']['z'][1] - .03, S['tl']['z'][1] - .015, 10, 1, .006, 'lightbar')
        if lb: add(lb)
    if not tl.get('vertical'):
        gar = patch(bvh, 'Chrome', 'rear', -tl['x'][0] + .01, tl['x'][0] - .01, tl['z'][0] + .03, tl['z'][0] + .045, 10, 1, .004, 'garnish')
        if gar: add(gar)
    pl = patch(bvh, 'Plate', 'rear', -.155, .155, S['plate_r'], S['plate_r'] + .155, 4, 2, .008, 'plate', uvs=True)
    if pl: add(pl)
    pb = patch(bvh, 'Trim', 'rear', -.18, .18, S['plate_r'] - .015, S['plate_r'] + .17, 4, 2, .004, 'platebox')
    if pb: add(pb)
    diff = patch(bvh, 'Trim', 'rear', -.78, .78, S['bottom'][-1][1] - .02, S['bottom'][-1][1] + .07, 14, 2, .004, 'diffuser')
    if diff: add(diff)
    for ex in S['exhaust']:
        loc, n = ray(bvh, (ex, 12, S['bottom'][-1][1] + .05), (0, -1, 0))
        yy = loc.y if loc is not None else y1
        e = bm_cyl(.045, .045, .14, 20, caps=False); e.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); e.transform(Matrix.Translation((ex, yy - .03, S['bottom'][-1][1] + .05)))
        add(new_obj('exh', e, 'Chrome'))
        e2 = bm_cyl(.036, .036, .02, 20); e2.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); e2.transform(Matrix.Translation((ex, yy + .03, S['bottom'][-1][1] + .05)))
        add(new_obj('exhin', e2, 'Trim'))

def truck_bed(body, S, K, parts):
    """Open load bed with liner, wheel houses, rail caps, tailgate seams and handle, step bumpers and running boards."""
    b = S['bed']; add = parts.append; (ya, yb), (za, zb), x = b['y'], b['z'], b['x']; y1 = S['y1']; y0 = S['y0']
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    for sx in (1, -1):       # tailgate side seams
        r_ = ribbon([ray(bvh, (sx * .80, 12, z), (0, -1, 0)) for z in [lerp(.70, 1.32, t / 12) for t in range(13)]], .007, 'Trim', .002)
        if r_: add(r_)
    r_ = ribbon([ray(bvh, (xx, 12, .70), (0, -1, 0)) for xx in [lerp(-.80, .80, t / 18) for t in range(19)]], .007, 'Trim', .002)
    if r_: add(r_)
    loc, n = ray(bvh, (0, 12, 1.20), (0, -1, 0))
    if loc: add(box_at(.24, .03, .07, loc + Vector((0, .004, 0)), 'Trim', .012))
    cb = bm_box(2 * x, yb - ya, zb - za, .03, 2); cb.transform(Matrix.Translation((0, (ya + yb) / 2, (za + zb) / 2)))
    boolean(body, new_obj('bedcut', cb, 'Trim'))
    ay = S['axles'][1]
    for sx in (1, -1):
        add(box_at(.20, .96, .24, (sx * (x - .10), ay, za + .12), 'Trim', .05))
        add(box_at(.12, yb - ya + .04, .022, (sx * (x + .055), (ya + yb) / 2, K['top']((ya + yb) / 2) + .012), 'Trim', .008))
        tube = bm_cyl(.045, .045, 1.95, 18); tube.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); tube.transform(Matrix.Translation((sx * (S['W'] + .015), -.08, .37))); add(new_obj('step', tube, 'Chrome'))
        for yy in (-.85, -.08, .7): add(box_at(.14, .05, .03, (sx * (S['W'] - .05), yy, .39), 'Trim', .006))
    add(box_at(2 * x + .10, .05, .022, (0, yb + .035, K['top'](yb) + .012), 'Trim', .008))
    for k in range(11):      # ribs on the bed floor
        add(box_at(.035, yb - ya - .06, .012, (lerp(-x + .12, x - .12, k / 10), (ya + yb) / 2, za + .004), 'Trim', .004))
    # chrome step bumper, hitch and front bumper bar
    add(box_at(1.86, .16, .17, (0, y1 + .05, .57), 'Chrome', .035)); add(box_at(.9, .15, .02, (0, y1 + .055, .662), 'Trim', .006)); add(box_at(.09, .14, .07, (0, y1 + .06, .44), 'Trim', .012))
    add(box_at(1.80, .10, .10, (0, y0 - .01, .645), 'Chrome', .03))

def side_details(body, gh, S, K, parts):
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    add = parts.append; G = S['gh']
    zs = K['sill']; zsh = K['shoulder']
    for side in (1, -1):
        doors = S['doors']
        for y in doors:
            z0 = zs(y) + .02; z1 = K['belt'](y) - .01
            r_ = ribbon([ray(bvh, (side * 12, y, z), (-side, 0, 0)) for z in [lerp(z0, z1, t / 14) for t in range(15)]], .0045, 'Trim', .0015)
            if r_: add(r_)
        r_ = ribbon([ray(bvh, (side * 12, y, zs(y) + .02), (-side, 0, 0)) for y in [lerp(doors[0], doors[-1], t / 20) for t in range(21)]], .0045, 'Trim', .0015)
        if r_: add(r_)
        for y in S['handles']:
            z = zsh(y) - .055
            loc, n = ray(bvh, (side * 12, y, z), (-side, 0, 0))
            if loc:
                add(box_at(.022, .16, .028, loc + n * .010, 'Chrome' if not S.get('police') else 'Trim', .010))
                add(box_at(.006, .19, .045, loc + n * .001, 'Trim', .004))
        # mirror on the door, just behind the A-pillar base
        my = G['y_cowl'] + .22; mz = K['belt'](my) + .07
        loc, n = ray(bvh, (side * 12, my, K['belt'](my) - .03), (-side, 0, 0))
        if loc:
            base = loc + Vector((side * .02, 0, .04))
            add(box_at(.10, .07, .05, base + Vector((side * .03, 0, 0)), 'Trim', .015))
            hb = bm_sphere(1, 20, 12); hb.transform(Matrix.Diagonal((.10, .058, .056, 1)))
            hb.transform(Matrix.Translation(base + Vector((side * .15, .01, .045))))
            add(new_obj('mirror', hb, 'Paint'))
            gl = bm_box(.17, .005, .085, .01, 1); gl.transform(Matrix.Translation(base + Vector((side * .15, .075, .045))))
            add(new_obj('mirrorglass', gl, 'Reflector'))
            sig = bm_box(.08, .02, .012, .004, 1); sig.transform(Matrix.Translation(base + Vector((side * .17, -.06, .02))))
            add(new_obj('mirrorsig', sig, 'Signal'))
        # fuel door on the right rear quarter
        if side < 0:
            fy = S['axles'][1] - S['r'] - .25; fz = zsh(fy) - .09
            pts = []
            for k in range(25):
                a = 2 * math.pi * k / 24
                pts.append(ray(bvh, (-12, fy + .085 * math.cos(a), fz + .085 * math.sin(a)), (1, 0, 0)))
            r_ = ribbon(pts, .004, 'Trim', .0015)
            if r_: add(r_)
        # side marker / cladding
        if S.get('cladding'):
            cl = patch(bvh, 'left' if side > 0 else 'right', 'left' if side > 0 else 'right', 0, 0, 0, 0) if False else None
    # hood and trunk seams
    hx = S['W'] * .62; yc = G['y_cowl']; y0, y1 = S['y0'], S['y1']
    for sx in (1, -1):
        r_ = ribbon([ray(bvh, (sx * hx, y, 12), (0, 0, -1)) for y in [lerp(y0 + .12, yc - .05, t / 16) for t in range(17)]], .0045, 'Trim', .0015)
        if r_: add(r_)
    r_ = ribbon([ray(bvh, (x, y0 + .12, 12), (0, 0, -1)) for x in [lerp(-hx, hx, t / 16) for t in range(17)]], .0045, 'Trim', .0015)
    if r_: add(r_)
    if G['rear'] == 'sedan':
        for sx in (1, -1):
            r_ = ribbon([ray(bvh, (sx * hx, y, 12), (0, 0, -1)) for y in [lerp(G['y_deck'] + .02, y1 - .08, t / 10) for t in range(11)]], .0045, 'Trim', .0015)
            if r_: add(r_)
        r_ = ribbon([ray(bvh, (x, G['y_deck'] + .02, 12), (0, 0, -1)) for x in [lerp(-hx, hx, t / 14) for t in range(15)]], .0045, 'Trim', .0015)
        if r_: add(r_)
    # wipers
    for sx, ln in ((.18, .55), (-.32, .48)):
        y = yc + .07; z = K['top'](y) + .03
        w = bm_box(ln, .012, .01, .003, 1); w.transform(Matrix.Rotation(-.12 if sx > 0 else .1, 4, 'Z')); w.transform(Matrix.Rotation(-.5, 4, 'X'))
        w.transform(Matrix.Translation((sx, y + .02, z)))
        add(new_obj('wiper', w, 'Trim'))
    # cowl grille strip
    cg = patch(bvh, 'Trim', 'top', -S['gh']['wg'] * .9, S['gh']['wg'] * .9, yc - .07, yc - .005, 12, 1, .003, 'cowl')
    if cg: add(cg)
    # shark-fin antenna
    gbvh = BVHTree.FromObject(gh, bpy.context.evaluated_depsgraph_get())
    loc, n = ray(gbvh, (0, G['y_rr'] - .08, 12), (0, 0, -1))
    if loc:
        fin = bmesh.new(); prof = [(0, 0), (.16, 0), (.0, .06)]
        vs = []
        for x in (-.018, .018):
            vs.append([fin.verts.new((x * (0.6 if i == 2 else 1), loc.y - .02 + py, loc.z - .004 + pz)) for i, (py, pz) in enumerate(prof)])
        fin.faces.new(vs[0]); fin.faces.new(list(reversed(vs[1])))
        for i in range(3): fin.faces.new((vs[0][i], vs[1][i], vs[1][(i + 1) % 3], vs[0][(i + 1) % 3]))
        bmesh.ops.recalc_face_normals(fin, faces=fin.faces)
        add(new_obj('fin', fin, 'Paint'))

def inner_shell(objs, S, K):
    """Headliner, pillar and door trim: the cabin's non-glass surfaces copied inwards with flipped normals, so the
    car still has a roof and door panels when you look through the windows from outside."""
    G = S['gh']; bm = bmesh.new(); glass = MI('Glass')
    ylo, yhi = G['y_cowl'] - .12, G['y_deck'] + .12
    for ob in objs:
        src = bmesh.new(); src.from_mesh(ob.data); src.normal_update()
        vmap = {}
        for f in src.faces:
            if f.material_index == glass: continue
            c = f.calc_center_median()
            if not (ylo < c.y < yhi) or c.z < K['sill'](c.y) + .06 or f.normal.z < -.5: continue
            vs = []
            for v in f.verts:
                if v not in vmap: vmap[v] = bm.verts.new(v.co - v.normal * .014)
                vs.append(vmap[v])
            try:
                nf = bm.faces.new(list(reversed(vs))); nf.material_index = MI('Interior'); nf.smooth = True
            except ValueError:
                pass
        src.free()
    return new_obj('inner', bm)

def interior(S, K, parts):
    G = S['gh']; hx, hy, hz = S['hip']; add = parts.append
    floor_z = K['sill'](0) + .02
    seat_top = hz - .085
    for x in (hx, -hx):
        add(box_at(.50, .52, max(.08, seat_top - floor_z), (x, hy + .02, (seat_top + floor_z) / 2), 'Interior', .05))
        add(box_at(.50, .14, .62, (x, hy + .30, seat_top + .30), 'Interior', .06, (-.26, 0, 0)))
        add(box_at(.26, .10, .16, (x, hy + .40, seat_top + .66), 'Interior', .05, (-.2, 0, 0)))
    if S.get('seats_rear'):
        ry = S['seats_rear']
        add(box_at(1.30, .50, max(.08, seat_top - floor_z + .02), (0, ry, (seat_top + floor_z) / 2 + .01), 'Interior', .05))
        add(box_at(1.30, .14, .58, (0, ry + .30, seat_top + .30), 'Interior', .06, (-.22, 0, 0)))
    cz = K['belt'](G['y_cowl'])
    dash_y = G['y_cowl'] + .30
    add(box_at(G['wg'] * 2 - .14, .50, .24, (0, dash_y, cz - .08), 'Interior', .07))
    add(box_at(.60, .06, .12, (hx, dash_y + .22, cz + .02), 'Trim', .02, (-.4, 0, 0)))
    add(box_at(.22, .70, .18, (0, hy - .02, floor_z + .12), 'Interior', .04))
    sw_y = hy - .48; sw_z = hz + .30
    sw = bm_torus(.18, .02, 40, 8); sw.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); sw.transform(Matrix.Translation((hx, sw_y, sw_z)))
    add(new_obj('steer', sw, 'Trim'))
    hub = bm_cyl(.055, .05, .05, 16); hub.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); hub.transform(Matrix.Translation((hx, sw_y, sw_z)))
    add(new_obj('steerhub', hub, 'Trim'))
    for a in (0, 2.4, -2.4):
        sp = bm_box(.03, .16, .012, .004, 1); sp.transform(Matrix.Translation((0, .08, 0))); sp.transform(Matrix.Rotation(a, 4, 'Z'))
        sp.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); sp.transform(Matrix.Translation((hx, sw_y, sw_z)))
        add(new_obj('spoke', sp, 'Trim'))
    col = bm_cyl(.035, .035, .34, 10); col.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); col.transform(Matrix.Translation((hx, sw_y - .14, sw_z - .07)))
    add(new_obj('column', col, 'Trim'))

# ------------------------------------------------------------------ wheels
def make_wheel(S, name, pos, side):
    r, w = S['r'], S['tw']; ri = r * .66; hw = w / 2
    parts = []
    tire = [(-hw + .01, ri + .004), (-hw - .006, ri + (r - ri) * .25), (-hw - .009, ri + (r - ri) * .55), (-hw - .004, r - .03), (-hw + .012, r - .010),
            (-hw + .03, r - .002)]
    grooves = [-.06, -.02, .02, .06]
    tread = []
    for g in grooves:
        gx = g * w / .235
        tread += [(gx - .007, r - .001), (gx - .006, r - .011), (gx + .006, r - .011), (gx + .007, r - .001)]
    tire += tread + [(hw - .03, r - .002), (hw - .012, r - .010), (hw + .004, r - .03), (hw + .009, ri + (r - ri) * .55), (hw + .006, ri + (r - ri) * .25), (hw - .01, ri + .004)]
    parts.append(new_obj('tire', bm_lathe_x(tire, 48, closed=True), 'Rubber'))
    parts.append(new_obj('barrel', bm_lathe_x([(hw - .02, ri - .006), (-hw + .03, ri - .006)], 48), 'Trim'))
    parts.append(new_obj('lip', bm_lathe_x([(hw - .05, ri - .014), (hw - .05, ri + .010), (hw - .012, ri + .016), (hw - .002, ri + .008), (hw - .002, ri - .004), (hw - .014, ri - .014)], 48, closed=True), 'Rim'))
    parts.append(new_obj('dish', bm_lathe_x([(-.0, ri - .01), (-.0, .07)], 40), 'Trim'))
    style = S['spokes']
    def spoke(a, wid, thick, depth_out, lean):
        L = ri - .085
        bm = bmesh.new()
        prof = [(-wid * .55, 0), (wid * .55, 0), (wid * .5 * 1.25, L), (-wid * .5 * 1.25, L)]
        top = [bm.verts.new((depth_out, x, z + .07)) for x, z in prof]
        bot = [bm.verts.new((depth_out - thick, x * 1.15, z + .07)) for x, z in prof]
        bm.faces.new(top); bm.faces.new(list(reversed(bot)))
        for i in range(4): bm.faces.new((top[i], bot[i], bot[(i + 1) % 4], top[(i + 1) % 4]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=.004, segments=1, affect='EDGES')
        for f in bm.faces: f.smooth = True
        bm.transform(Matrix.Rotation(lean, 4, 'Y'))
        bm.transform(Matrix.Rotation(a, 4, 'X'))
        return new_obj('spoke', bm, 'Rim')
    if style == 'split5':
        for k in range(5):
            for d in (-.11, .11): parts.append(spoke(2 * math.pi * k / 5 + d, .022, .022, hw - .035, -.10))
    elif style == 'y10':
        for k in range(10): parts.append(spoke(2 * math.pi * k / 10, .02, .02, hw - .03, -.14))
    else:
        for k in range(6): parts.append(spoke(2 * math.pi * k / 6, .05, .026, hw - .04, -.06))
    hub = bm_cyl(.075, .07, .05, 28); hub.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); hub.transform(Matrix.Translation((hw - .06, 0, 0)))
    parts.append(new_obj('hub', hub, 'Rim'))
    cap = bm_sphere(.035, 18, 8); cap.transform(Matrix.Diagonal((.35, 1, 1, 1))); cap.transform(Matrix.Translation((hw - .034, 0, 0)))
    parts.append(new_obj('cap', cap, 'Chrome'))
    for k in range(5):
        a = 2 * math.pi * k / 5; nut = bm_cyl(.009, .009, .02, 6)
        nut.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); nut.transform(Matrix.Translation((hw - .036, .05 * math.cos(a), .05 * math.sin(a))))
        parts.append(new_obj('nut', nut, 'Chrome'))
    disc = bm_lathe_x([(-.03, .08), (-.03, ri * .86), (-.005, ri * .86), (-.005, .08)], 48, closed=True)
    parts.append(new_obj('disc', disc, 'Disc'))
    wheel = join(parts, name)
    if side < 0: wheel.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
    wheel.location = pos
    sharpen(wheel, 40); prune_materials(wheel)
    return wheel

def make_wheel_lod(S, name, side):
    r, w = S['r'], S['tw']; ri = r * .66; hw = w / 2
    parts = [new_obj('tire', bm_lathe_x([(-hw + .01, ri), (-hw - .006, (ri + r) / 2), (-hw + .02, r - .004), (hw - .02, r - .004), (hw + .006, (ri + r) / 2), (hw - .01, ri)], 20, closed=True), 'Rubber'),
             new_obj('face', bm_lathe_x([(hw - .03, ri), (hw - .03, .05)], 20), 'Rim'),
             new_obj('hub', bm_lathe_x([(hw - .028, .05), (hw - .028, .0)], 10), 'Trim')]
    ob = join(parts, name)
    if side < 0: ob.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
    prune_materials(ob)
    return ob

# ------------------------------------------------------------------ preview
def preview(path, objs, azim=-0.85, elev=0.28, dist=8.5, size=(960, 600), target=None):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'METAL'; prefs.get_devices()
        for d in prefs.devices: d.use = True
        sc.cycles.device = 'GPU'
    except Exception:
        pass
    sc.cycles.samples = 64; sc.cycles.use_denoising = True
    if sc.world is None: sc.world = bpy.data.worlds.new('w')
    w = sc.world
    try: w.use_nodes = True
    except Exception: pass
    nt = w.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputWorld'); bg = nt.nodes.new('ShaderNodeBackground')
    try:
        sky = nt.nodes.new('ShaderNodeTexSky')
        for t in ('MULTIPLE_SCATTERING', 'NISHITA', 'HOSEK_WILKIE'):
            try: sky.sky_type = t; break
            except Exception: pass
        try: sky.sun_elevation = math.radians(35); sky.sun_rotation = math.radians(140)
        except Exception: pass
        nt.links.new(sky.outputs[0], bg.inputs[0]); bg.inputs[1].default_value = .16
    except Exception:
        bg.inputs[0].default_value = (.5, .6, .75, 1)
    nt.links.new(bg.outputs[0], out.inputs[0])
    if not bpy.data.objects.get('Ground'):
        gb = bmesh.new(); bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=30)
        g = new_obj('Ground', gb, 'Trim'); g.data.materials.clear()
        gm = bpy.data.materials.new('groundmat'); gm.use_nodes = True
        gm.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value = (.12, .12, .125, 1)
        gm.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value = .8
        g.data.materials.append(gm)
        sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(sun)
        sun.data.energy = 2.4; sun.rotation_euler = (math.radians(50), 0, math.radians(140)); sun.data.angle = math.radians(1.5)
    lo = Vector((1e9, 1e9, 1e9)); hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o.type != 'MESH': continue
        for c in o.bound_box:
            wv = o.matrix_world @ Vector(c)
            lo = Vector((min(lo.x, wv.x), min(lo.y, wv.y), min(lo.z, wv.z))); hi = Vector((max(hi.x, wv.x), max(hi.y, wv.y), max(hi.z, wv.z)))
    ctr = target if target is not None else (lo + hi) / 2
    cam_d = bpy.data.cameras.new('cam'); cam_d.lens = 50
    cam = bpy.data.objects.new('cam', cam_d); sc.collection.objects.link(cam)
    d = Vector((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev)))
    cam.location = ctr + d * dist
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    for vt in ('AgX', 'Filmic', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)

# ------------------------------------------------------------------ main
def build_car(kind):
    reset(); setup_mats()
    spec = SPECS[kind]; S = dict(SPECS[spec['base']]) if 'base' in spec else dict(spec)
    S.update({k: v for k, v in spec.items() if k != 'base'})
    body, gh, K = build_body(S)
    parts = arches(body, S)
    front_details(body, S, parts)
    rear_details(body, S, parts)
    if S.get('bed'): truck_bed(body, S, K, parts)
    side_details(body, gh, S, K, parts)
    parts.append(inner_shell([body, gh], S, K))
    interior(S, K, parts)
    G = S['gh']; roof_y = (G['y_rf'] + G['y_rr']) / 2; roof_z = G['z_roof'] + G['crown']
    if S.get('police'):
        parts.append(box_at(1.16, .30, .06, (0, roof_y + .05, roof_z + .03), 'Trim', .02))
        parts.append(box_at(.52, .26, .09, (.29, roof_y + .05, roof_z + .10), 'SirenRed', .03))
        parts.append(box_at(.52, .26, .09, (-.29, roof_y + .05, roof_z + .10), 'SirenBlue', .03))
        parts.append(box_at(.06, .26, .1, (0, roof_y + .05, roof_z + .10), 'Chrome', .01))
        y0 = S['y0']
        for x in (-.40, .40): parts.append(box_at(.05, .05, .40, (x, y0 - .09, .56), 'Trim', .012))
        for z in (.42, .74): parts.append(box_at(.92, .05, .05, (0, y0 - .09, z), 'Trim', .012))
        sp = bm_cyl(.06, .06, .14, 16); sp.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); sp.transform(Matrix.Translation((.86, G['y_cowl'] + .3, K['belt'](G['y_cowl']) + .12)))
        parts.append(new_obj('spot', sp, 'Chrome'))
    if S.get('taxi'):
        parts.append(box_at(.92, .30, .04, (0, roof_y, roof_z + .02), 'Trim', .01))
        parts.append(box_at(.84, .26, .22, (0, roof_y, roof_z + .15), 'TaxiSign', .04))
    if S.get('spoiler'):
        y1 = S['y1']; zt = K['top'](y1 - .25)
        parts.append(box_at(1.45, .20, .025, (0, y1 - .22, zt + .09), 'Trim', .01, (-.10, 0, 0)))
        for x in (-.48, .48): parts.append(box_at(.035, .10, .085, (x, y1 - .22, zt + .045), 'Trim', .01))
    if S.get('rails'):
        c0, c1 = G['y_rf'] + .25, G['y_rr'] - .12
        for x in (-.62, .62):
            parts.append(box_at(.04, c1 - c0, .035, (x, (c0 + c1) / 2, roof_z + .055), 'Chrome', .012))
            for yy in (c0 + .05, (c0 + c1) / 2, c1 - .05): parts.append(box_at(.05, .07, .06, (x, yy, roof_z + .03), 'Trim', .01))
    for y in S['axles']:
        for s in (1, -1):
            a = math.radians(-35 if y < 0 else 35); Rd = S['r'] * .50
            parts.append(box_at(.07, .12, .16, (s * (S['track'] - .095), y + math.sin(a) * Rd, S['r'] + math.cos(a) * Rd), 'Caliper', .02, (a, 0, 0)))
    car = join([body, gh] + [p for p in parts if p is not None], 'Body')
    sharpen(car, 35); prune_materials(car)
    wy0, wy1 = S['axles']; t, r = S['track'], S['r']
    wheels = [make_wheel(S, 'Wheel_FL', (t, wy0, r), 1), make_wheel(S, 'Wheel_FR', (-t, wy0, r), -1),
              make_wheel(S, 'Wheel_RL', (t, wy1, r), 1), make_wheel(S, 'Wheel_RR', (-t, wy1, r), -1)]
    seat = bpy.data.objects.new('Seat', None); bpy.context.scene.collection.objects.link(seat)
    seat.location = S['hip']
    lod = bpy.data.objects.new('Body_L1', car.data.copy()); bpy.context.scene.collection.objects.link(lod)
    dm = lod.modifiers.new('Dec', 'DECIMATE'); dm.ratio = .22; dm.use_collapse_triangulate = True
    apply_mods(lod)
    wl = []
    for wob, s in zip(wheels, (1, -1, 1, -1)):
        lw = make_wheel_lod(S, wob.name + '_L1', s); lw.parent = wob; lw.location = (0, 0, 0); wl.append(lw)
    objs = [car] + wheels + [seat, lod] + wl
    tri = lambda o: sum(len(p.vertices) - 2 for p in o.data.polygons)
    log(kind, 'tris body', tri(car), 'lod1', tri(lod), 'wheel', tri(wheels[0]), 'wheel lod1', tri(wl[0]), 'materials', [m.name for m in car.data.materials])
    export_fbx(os.path.join(OUT, f'car_{kind}.fbx'), objs)
    for o in [lod] + wl: o.hide_render = True
    preview(os.path.join(PREV, f'car_{kind}.png'), objs[:5])
    preview(os.path.join(PREV, f'car_{kind}_rear.png'), objs[:5], azim=2.45, elev=.22)
    if kind == 'sedan':
        preview(os.path.join(PREV, f'car_{kind}_front.png'), objs[:5], azim=-.35, elev=.12, dist=4.2, target=Vector((0, S['y0'] + .4, .6)))

fails = 0
for kind in ('sedan', 'sport', 'suv', 'police', 'taxi', 'pickup'):
    if ONLY and kind not in ONLY: continue
    try:
        build_car(kind); log('OK', kind)
    except Exception as e:
        import traceback; traceback.print_exc(); log('FAIL', kind, e); fails += 1
log('DONE fails=%d' % fails)
