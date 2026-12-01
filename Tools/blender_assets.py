# Vegas Nights - procedural asset builder for Blender 5.x (headless)
#   Blender -b --python blender_assets.py -- <fbx_out_dir> <preview_dir> [only,these]
# Builds: cars (sedan, sport, suv, police, taxi), rigged humans (male/female) with
# Idle/Walk/Run/Sit animations, and props (palm, street lamp, cactus).
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 else None
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
RNG = random.Random(7)
def rnd(a, b): return a + (b - a) * RNG.random()
def log(*a): print('[ASSETS]', *a, flush=True)
def frange(a, b, n): return [a + (b - a) * i / (n - 1) for i in range(n)]

# ------------------------------------------------------------------ basics
MATS, MAT_ORDER = {}, []

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = 30
    return sc

def make_material(name, col, metal, rough, emit):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (col[0], col[1], col[2], 1.0)
    m.metallic = metal; m.roughness = rough
    try:
        b = m.node_tree.nodes.get('Principled BSDF') if m.node_tree else None
        if b:
            b.inputs['Base Color'].default_value = (*col, 1)
            b.inputs['Metallic'].default_value = metal
            b.inputs['Roughness'].default_value = rough
            if emit:
                b.inputs['Emission Color'].default_value = (*col, 1)
                b.inputs['Emission Strength'].default_value = emit
    except Exception:
        pass
    return m

def setup_mats(defs):
    MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit) in defs.items():
        MATS[name] = make_material(name, col, metal, rough, emit); MAT_ORDER.append(name)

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

def bm_torus(R, r, seg=32, sides=8):
    bm = bmesh.new(); rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg; ring = []
        for j in range(sides):
            b = 2 * math.pi * j / sides
            ring.append(bm.verts.new(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b))))
        rings.append(ring)
    for i in range(seg):
        for j in range(sides):
            f = bm.faces.new((rings[i][j], rings[(i + 1) % seg][j], rings[(i + 1) % seg][(j + 1) % sides], rings[i][(j + 1) % sides])); f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def bm_lathe_x(profile, seg=40, closed=False):
    """Revolve (axial x, radius r) points around the X axis. Traverse the profile clockwise
    in the (x right, r up) plane for outward-facing normals."""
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
    bm = bmesh.new()
    for ob in objs:
        tmp = bmesh.new(); tmp.from_mesh(ob.data); tmp.transform(ob.matrix_world)
        vmap = {v: bm.verts.new(v.co) for v in tmp.verts}
        for f in tmp.faces:
            try:
                nf = bm.faces.new([vmap[v] for v in f.verts]); nf.material_index = f.material_index; nf.smooth = f.smooth
            except ValueError:
                pass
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
    try:
        ob.data.set_sharp_from_angle(angle=math.radians(deg))
    except Exception as e:
        log('sharp-from-angle unavailable', e)

def export_fbx(path, objs, anim=False):
    for o in bpy.context.scene.objects: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'ARMATURE', 'EMPTY'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
        primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
        bake_anim=anim, bake_anim_use_all_actions=anim, bake_anim_use_nla_strips=False,
        bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0, path_mode='AUTO', embed_textures=False)
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes')

def preview(path, objs, azim=-0.85, elev=0.32, fill=1.55, size=(960, 600)):
    sc = bpy.context.scene
    lo = Vector((1e9, 1e9, 1e9)); hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        if o.type != 'MESH': continue
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector((min(lo.x, w.x), min(lo.y, w.y), min(lo.z, w.z))); hi = Vector((max(hi.x, w.x), max(hi.y, w.y), max(hi.z, w.z)))
    ctr = (lo + hi) / 2; rad = (hi - lo).length / 2
    cam_d = bpy.data.cameras.new('cam'); cam_d.lens = 50
    cam = bpy.data.objects.new('cam', cam_d); sc.collection.objects.link(cam)
    d = Vector((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev)))
    cam.location = ctr + d * rad * fill * 2.2
    cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_backface_culling = True
    try: sh.show_cavity = True; sh.show_shadows = True
    except Exception: pass
    if sc.world is None: sc.world = bpy.data.worlds.new('w')
    sc.world.color = (0.55, 0.58, 0.62)
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.film_transparent = False
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)

# ------------------------------------------------------------------ cars
CAR_MATS = {
    'Paint': ((0.55, 0.035, 0.05), 0.6, 0.28, 0), 'Paint2': ((0.92, 0.92, 0.92), 0.35, 0.3, 0),
    'Glass': ((0.025, 0.03, 0.035), 0.0, 0.03, 0), 'Chrome': ((0.92, 0.92, 0.94), 1.0, 0.06, 0),
    'Trim': ((0.025, 0.025, 0.028), 0.2, 0.55, 0), 'Rubber': ((0.022, 0.022, 0.022), 0.0, 0.85, 0),
    'Rim': ((0.62, 0.64, 0.67), 1.0, 0.22, 0), 'Headlight': ((0.95, 0.95, 0.9), 0.0, 0.05, 1),
    'Taillight': ((0.6, 0.015, 0.02), 0.0, 0.08, 1), 'Signal': ((1.0, 0.45, 0.02), 0.0, 0.1, 1),
    'Interior': ((0.055, 0.05, 0.046), 0.0, 0.75, 0), 'Plate': ((0.9, 0.9, 0.85), 0.0, 0.45, 0),
    'Caliper': ((0.7, 0.05, 0.03), 0.3, 0.35, 0), 'SirenRed': ((1.0, 0.04, 0.04), 0.0, 0.2, 1),
    'SirenBlue': ((0.05, 0.2, 1.0), 0.0, 0.2, 1), 'TaxiSign': ((1.0, 0.82, 0.15), 0.0, 0.3, 1),
}
def Dk(y, w, zb, zm, zs, zh): return dict(y=y, w=w, zb=zb, zm=zm, zs=zs, zh=zh)
def Cb(y, w, zb, zm, zs, zw, zr, cw): return dict(y=y, w=w, zb=zb, zm=zm, zs=zs, zw=zw, zr=zr, cw=cw)

CARS = {
    'sedan': dict(
        secs=[Dk(-2.36, .70, .38, .50, .62, .66), Dk(-2.30, .83, .29, .52, .72, .76), Dk(-2.08, .90, .26, .55, .80, .85),
              Dk(-1.60, .92, .25, .57, .86, .92), Dk(-0.85, .93, .25, .58, .89, .97),
              Cb(-0.05, .93, .25, .58, .90, .97, 1.42, .80), Cb(0.42, .93, .25, .58, .90, .97, 1.44, .80),
              Cb(0.50, .93, .25, .58, .90, .97, 1.44, .80), Cb(1.05, .93, .25, .58, .90, .97, 1.41, .79),
              Cb(1.30, .93, .26, .58, .90, .98, 1.36, .77),
              Dk(1.98, .92, .27, .58, .90, 1.03), Dk(2.24, .89, .30, .57, .88, 1.00), Dk(2.36, .78, .37, .55, .80, .90)],
        gaps=['b', 'b', 'b', 'b', 'ws', 'side', 'pil', 'side', 'side', 'rw', 'b', 'b'],
        wheels=(-1.42, 1.38), r=.335, tw=.225, track=.80, spokes=6,
        hl=(.40, .80, .60, .72), tl=(.34, .88, .76, .92), grille=(.40, .47, .62), intake=(.62, .30, .41),
        plate_z=.33, plate_zr=.58, doors=[-0.80, 0.46, 1.32], handles=[-0.15, 0.98],
        seats=(0.32, 1.12), seat_z=.50, cowl=-0.85, hood_x=.55, exhaust=[-0.5]),
    'sport': dict(
        secs=[Dk(-2.26, .72, .27, .40, .50, .53), Dk(-2.17, .88, .21, .42, .60, .63), Dk(-1.85, .95, .19, .45, .67, .70),
              Dk(-1.15, .97, .19, .47, .73, .76), Dk(-0.55, .98, .19, .48, .77, .80),
              Cb(0.15, .98, .19, .49, .79, .82, 1.15, .74), Cb(0.70, .99, .19, .50, .82, .85, 1.16, .74),
              Cb(1.15, 1.0, .20, .51, .84, .87, 1.07, .72),
              Dk(1.88, .98, .21, .52, .86, .93), Dk(2.16, .93, .24, .50, .84, .91), Dk(2.28, .80, .30, .50, .76, .82)],
        gaps=['b', 'b', 'b', 'b', 'ws', 'side', 'side', 'rw', 'b', 'b'],
        wheels=(-1.38, 1.36), r=.345, tw=.27, track=.84, spokes=10,
        hl=(.42, .86, .50, .57), tl=(.40, .92, .72, .79), grille=(.36, .30, .42), intake=(.75, .21, .29),
        plate_z=.31, plate_zr=.50, doors=[-0.50, 1.05], handles=[0.85],
        seats=(0.50, None), seat_z=.30, seat_back=.40, cowl=-0.55, hood_x=.50, exhaust=[-0.55, -0.42, 0.42, 0.55], lightbar=True, spoiler=True),
    'suv': dict(
        secs=[Dk(-2.42, .80, .46, .70, .88, .92), Dk(-2.34, .93, .39, .72, .98, 1.03), Dk(-2.06, .98, .37, .74, 1.06, 1.12),
              Dk(-1.50, 1.0, .37, .76, 1.12, 1.18), Dk(-1.10, 1.0, .37, .76, 1.14, 1.21),
              Cb(-0.50, 1.0, .37, .76, 1.15, 1.19, 1.80, .86), Cb(0.04, 1.0, .37, .76, 1.15, 1.19, 1.82, .86),
              Cb(0.12, 1.0, .37, .76, 1.15, 1.19, 1.82, .86), Cb(1.02, 1.0, .37, .76, 1.15, 1.19, 1.82, .86),
              Cb(1.10, 1.0, .37, .76, 1.15, 1.19, 1.82, .86), Cb(2.12, 1.0, .38, .76, 1.15, 1.20, 1.80, .85),
              Cb(2.36, .98, .40, .75, 1.13, 1.19, 1.74, .82), Cb(2.44, .92, .46, .73, 1.08, 1.15, 1.64, .76)],
        gaps=['b', 'b', 'b', 'b', 'ws', 'side', 'pil', 'side', 'pil', 'side', 'side', 'b'],
        wheels=(-1.52, 1.50), r=.40, tw=.26, track=.86, spokes=6,
        hl=(.50, .90, .86, .99), tl=(.74, .94, .82, 1.12), grille=(.55, .62, .95), intake=(.70, .42, .56),
        plate_z=.47, plate_zr=.70, doors=[-1.05, 0.08, 1.06], handles=[-0.35, 0.65],
        seats=(0.40, 1.30), seat_z=.72, cowl=-1.10, hood_x=.62, exhaust=[-0.55], rails=True, rearglass=True),
}
CARS['police'] = dict(base='sedan', twotone=True, police=True)
CARS['taxi'] = dict(base='sedan', taxi=True)

def profile(s):
    w, zb, zm, zs = s['w'], s['zb'], s['zm'], s['zs']
    if 'zh' in s:
        zh = s['zh']
        return [(0, zb), (w * .80, zb), (w * .97, zb + .12), (w, zm), (w * .975, zs), (w * .90, zs + (zh - zs) * .6), (w * .70, zh), (w * .36, zh + .012), (0, zh + .018)]
    zw, zr, cw = s['zw'], s['zr'], s['cw']
    return [(0, zb), (w * .80, zb), (w * .97, zb + .12), (w, zm), (w * .975, zs), (cw, zw), (cw * .90, zr - .07), (cw * .62, zr), (0, zr + .015)]

def loft_body(S, twotone=False):
    secs, gaps = S['secs'], S['gaps']
    bm = bmesh.new()
    crease = bm.edges.layers.float.get('crease_edge') or bm.edges.layers.float.new('crease_edge')
    R = 16; rings = []
    for s in secs:
        pts = profile(s)
        ring2d = pts + [(-x, z) for (x, z) in reversed(pts[1:-1])]
        rings.append([bm.verts.new((x, s['y'], z)) for (x, z) in ring2d])
    for i in range(len(secs) - 1):
        g = gaps[i]
        for k in range(R):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % R], rings[i + 1][(k + 1) % R], rings[i + 1][k]))
            e = k if k < 8 else 15 - k
            m = 'Paint'
            if e == 0: m = 'Trim'
            elif g == 'ws' and e in (6, 7): m = 'Glass'
            elif g == 'side' and e == 5: m = 'Glass'
            elif g == 'rw' and e in (6, 7): m = 'Glass'
            elif twotone and g in ('side', 'pil', 'ws') and e in (2, 3): m = 'Paint2'
            f.material_index = MI(m); f.smooth = True
    for ring, rev in ((rings[0], True), (rings[-1], False)):
        f = bm.faces.new(list(reversed(ring)) if rev else ring); f.material_index = MI('Paint'); f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for i in range(len(secs) - 1):
        for k, c in ((4, .9), (12, .9), (5, .55), (11, .55), (3, .35), (13, .35), (6, .5), (10, .5), (2, .45), (14, .45)):
            ed = bm.edges.get((rings[i][k], rings[i + 1][k]))
            if ed: ed[crease] = c
    for ring in (rings[0], rings[-1]):
        for k in range(R):
            ed = bm.edges.get((ring[k], ring[(k + 1) % R]))
            if ed: ed[crease] = .85
    return new_obj('Body', bm)

def cut_arches(body, S):
    for y in S['wheels']:
        for s in (1, -1):
            bm = bm_cyl(S['r'] + .07, S['r'] + .07, .9, 44)
            bm.transform(Matrix.Rotation(math.pi / 2, 4, 'Y'))
            bm.transform(Matrix.Translation((s * (S['track'] - .16 + .45), y, S['r'])))
            c = new_obj('cutter', bm, 'Trim')
            m = body.modifiers.new('arch', 'BOOLEAN'); m.object = c; m.operation = 'DIFFERENCE'
            for attr, val in (('solver', 'EXACT'), ('material_mode', 'INDEX')):
                try: setattr(m, attr, val)
                except Exception: pass
            apply_mods(body); bpy.data.objects.remove(c)

def ray(bvh, o, d):
    d = Vector(d).normalized()
    loc, n, i, dist = bvh.ray_cast(Vector(o), d, 60.0)
    if loc is None: return None, None
    if n.dot(d) > 0: n = -n
    return loc, n

def patch(bvh, mat, mode, u0, u1, v0, v1, nu=8, nv=4, off=.005, name='patch'):
    bm = bmesh.new(); grid = []; nrm = {}
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            u = u0 + (u1 - u0) * i / nu; v = v0 + (v1 - v0) * j / nv
            o, d = {'front': ((u, -12, v), (0, 1, 0)), 'rear': ((u, 12, v), (0, -1, 0)), 'left': ((12, u, v), (-1, 0, 0)),
                    'right': ((-12, u, v), (1, 0, 0)), 'top': ((u, v, 12), (0, 0, -1))}[mode]
            loc, n = ray(bvh, o, d)
            if loc is None: row.append(None); continue
            vv = bm.verts.new(loc + n * off); nrm[vv] = n; row.append(vv)
        grid.append(row)
    for j in range(nv):
        for i in range(nu):
            q = (grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i])
            if None in q: continue
            f = bm.faces.new(q); f.smooth = True; f.normal_update()
            if f.normal.dot(sum((nrm[x] for x in q), Vector())) < 0: f.normal_flip()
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

def make_wheel(S, name, pos, side):
    r, w = S['r'], S['tw']; ri = r * .70; hw = w / 2
    parts = []
    g1, g2 = -.05, .05
    tire = [(-hw, ri), (-hw, r - .05), (-hw + .012, r - .018), (-hw + .035, r - .002), (g1 - .012, r), (g1 - .012, r - .009), (g1, r - .009), (g1, r),
            (g2, r), (g2, r - .009), (g2 + .012, r - .009), (g2 + .012, r), (hw - .035, r - .002), (hw - .012, r - .018), (hw, r - .05), (hw, ri)]
    parts.append(new_obj('tire', bm_lathe_x(tire, 56, closed=True), 'Rubber'))
    parts.append(new_obj('barrel', bm_lathe_x([(hw - .02, ri - .008), (-hw + .03, ri - .008)], 40), 'Rim'))
    parts.append(new_obj('lip', bm_lathe_x([(hw - .045, ri - .012), (hw - .012, ri - .006), (hw - .004, ri + .006), (hw - .016, ri + .016)], 48), 'Rim'))
    parts.append(new_obj('dish', bm_lathe_x([(-.01, ri - .01), (-.01, .06)], 32), 'Trim'))
    n = S['spokes']
    for k in range(n):
        a = 2 * math.pi * k / n + (0.12 if (n == 10 and k % 2) else 0)
        L = ri - .09; bm = bm_box(.035, .042 if n == 10 else .06, L, .008, 2)
        bm.transform(Matrix.Translation((0, 0, .075 + L / 2)))
        bm.transform(Matrix.Rotation(-.12, 4, 'Y'))
        bm.transform(Matrix.Rotation(a, 4, 'X'))
        bm.transform(Matrix.Translation((hw - .055, 0, 0)))
        parts.append(new_obj('spoke', bm, 'Rim'))
    hub = bm_cyl(.085, .08, .05, 24); hub.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); hub.transform(Matrix.Translation((hw - .07, 0, 0)))
    parts.append(new_obj('hub', hub, 'Rim'))
    cap = bm_sphere(.04, 16, 8); cap.transform(Matrix.Diagonal((.35, 1, 1, 1))); cap.transform(Matrix.Translation((hw - .043, 0, 0)))
    parts.append(new_obj('cap', cap, 'Chrome'))
    for k in range(5):
        a = 2 * math.pi * k / 5; nut = bm_cyl(.011, .011, .02, 6)
        nut.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); nut.transform(Matrix.Translation((hw - .045, .055 * math.cos(a), .055 * math.sin(a))))
        parts.append(new_obj('nut', nut, 'Chrome'))
    disc = bm_cyl(ri * .86, ri * .86, .026, 40); disc.transform(Matrix.Rotation(math.pi / 2, 4, 'Y')); disc.transform(Matrix.Translation((-.04, 0, 0)))
    parts.append(new_obj('disc', disc, 'Rim'))
    wheel = join(parts, name)
    if side < 0:
        wheel.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
    wheel.location = pos
    sharpen(wheel, 40); prune_materials(wheel)
    return wheel

def interior(parts, S, cab):
    sy, ry = S['seats']; sz = S['seat_z']; zw = cab[0]['zw']; cw = cab[0]['cw']; cowl = S['cowl']
    bh = S.get('seat_back', .62)
    for x in (.38, -.38):
        parts.append(box_at(.50, .52, .13, (x, sy, sz), 'Interior', .04))
        parts.append(box_at(.50, .13, bh, (x, sy + .30, sz + .03 + bh / 2), 'Interior', .05, (-.28, 0, 0)))
        parts.append(box_at(.26, .10, .15, (x, sy + .30 + bh * .2, sz + bh + .1), 'Interior', .04, (-.2, 0, 0)))
    if ry is not None:
        parts.append(box_at(1.30, .50, .13, (0, ry, sz - .02), 'Interior', .04))
        parts.append(box_at(1.30, .13, .58, (0, ry + .30, sz + .30), 'Interior', .05, (-.22, 0, 0)))
    parts.append(box_at(cw * 2 - .12, .55, .22, (0, cowl + .34, zw - .10), 'Interior', .06))
    parts.append(box_at(.22, .78, .22, (0, sy - .05, sz - .02), 'Interior', .04))
    sw = bm_torus(.175, .021, 36, 8); sw.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); sw.transform(Matrix.Translation((.38, cowl + .63, zw + .02)))
    parts.append(new_obj('steer', sw, 'Trim'))
    hubw = bm_cyl(.05, .05, .04, 12); hubw.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); hubw.transform(Matrix.Translation((.38, cowl + .63, zw + .02)))
    parts.append(new_obj('steerhub', hubw, 'Trim'))
    col = bm_cyl(.03, .03, .32, 8); col.transform(Matrix.Rotation(math.radians(-62), 4, 'X')); col.transform(Matrix.Translation((.38, cowl + .50, zw - .05)))
    parts.append(new_obj('column', col, 'Trim'))

def build_car(kind):
    reset(); setup_mats(CAR_MATS)
    spec = CARS[kind]; S = dict(CARS[spec['base']]) if 'base' in spec else dict(spec)
    S.update({k: v for k, v in spec.items() if k != 'base'})
    body = loft_body(S, twotone=S.get('twotone', False))
    subdivide(body, 2)
    cut_arches(body, S)
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    parts = [body]
    secs = S['secs']; cab = [s for s in secs if 'zw' in s]
    y0, y1 = secs[0]['y'], secs[-1]['y']; zw = cab[0]['zw']; zbs = cab[0]['zb']
    def add(o):
        if o is not None: parts.append(o)
    hl, tl = S['hl'], S['tl']
    for s in (1, -1):
        a, b = sorted((s * hl[0], s * hl[1])); add(patch(bvh, 'Headlight', 'front', a, b, hl[2], hl[3], 8, 3, .006))
        a, b = sorted((s * (hl[1] - .015), s * (hl[1] + .07))); add(patch(bvh, 'Signal', 'front', a, b, hl[2] + .005, hl[3] - .025, 2, 2, .0075))
        a, b = sorted((s * hl[0], s * hl[1])); add(patch(bvh, 'Chrome', 'front', a, b, hl[2] - .012, hl[2] - .002, 8, 1, .0065))
        a, b = sorted((s * tl[0], s * tl[1])); add(patch(bvh, 'Taillight', 'rear', a, b, tl[2], tl[3], 8, 3, .006))
    if S.get('lightbar'): add(patch(bvh, 'Taillight', 'rear', -tl[0], tl[0], tl[2] + .02, tl[3] - .025, 10, 1, .006))
    gx, gz0, gz1 = S['grille']
    add(patch(bvh, 'Trim', 'front', -gx, gx, gz0, gz1, 10, 4, .004))
    for zz in frange(gz0 + .03, gz1 - .03, 4): add(patch(bvh, 'Chrome', 'front', -gx + .02, gx - .02, zz - .004, zz + .004, 10, 1, .006))
    add(patch(bvh, 'Chrome', 'front', -gx - .012, gx + .012, gz1 - .006, gz1 + .01, 10, 1, .0065))
    ix, iz0, iz1 = S['intake']; add(patch(bvh, 'Trim', 'front', -ix, ix, iz0, iz1, 12, 2, .004))
    add(patch(bvh, 'Plate', 'front', -.26, .26, S['plate_z'], S['plate_z'] + .11, 4, 1, .009))
    add(patch(bvh, 'Plate', 'rear', -.26, .26, S['plate_zr'], S['plate_zr'] + .11, 4, 1, .009))
    add(patch(bvh, 'Trim', 'rear', -.8, .8, secs[-1]['zb'], secs[-1]['zb'] + .12, 10, 1, .004))
    if S.get('rearglass'):
        c = cab[-1]; add(patch(bvh, 'Glass', 'rear', -c['cw'] * .82, c['cw'] * .82, c['zw'] + .08, c['zr'] - .12, 8, 4, .005))
    for side in (1, -1):
        for y in S['doors']:
            add(ribbon([ray(bvh, (side * 12, y, z), (-side, 0, 0)) for z in frange(zbs + .17, zw - .01, 12)], .008, 'Trim'))
        add(ribbon([ray(bvh, (side * 12, y, zbs + .17), (-side, 0, 0)) for y in frange(S['doors'][0], S['doors'][-1], 16)], .008, 'Trim'))
        add(ribbon([ray(bvh, (side * 12, y, zw + .012), (-side, 0, 0)) for y in frange(cab[0]['y'] + .02, cab[-1]['y'] - .02, 20)], .016, 'Chrome', .003))
        for y in S['handles']:
            loc, n = ray(bvh, (side * 12, y, cab[0]['zs'] - .07), (-side, 0, 0))
            if loc: add(box_at(.03, .17, .034, loc + n * .012, 'Chrome', .012))
        my, mz = S['cowl'] + .28, zw + .06
        loc, n = ray(bvh, (side * 12, my, zw - .03), (-side, 0, 0))
        if loc:
            add(box_at(.22, .11, .13, loc + Vector((side * .14, 0, .07)), 'Paint', .035))
            add(box_at(.12, .05, .045, loc + Vector((side * .05, 0, .04)), 'Trim', .01))
            add(box_at(.18, .012, .095, loc + Vector((side * .14, .058, .07)), 'Chrome'))
    for sx in (1, -1):
        add(ribbon([ray(bvh, (sx * S['hood_x'], y, 12), (0, 0, -1)) for y in frange(y0 + .22, S['cowl'] - .06, 14)], .007, 'Trim'))
    add(ribbon([ray(bvh, (x, y0 + .22, 12), (0, 0, -1)) for x in frange(-S['hood_x'], S['hood_x'], 14)], .007, 'Trim'))
    tx = S['hood_x'] * .95
    if 'rw' in S['gaps']:
        rear_deck = [s for s in secs if 'zh' in s and s['y'] > 0][0]['y']
        for sx in (1, -1): add(ribbon([ray(bvh, (sx * tx, y, 12), (0, 0, -1)) for y in frange(rear_deck - .05, y1 - .12, 8)], .007, 'Trim'))
        add(ribbon([ray(bvh, (x, rear_deck - .05, 12), (0, 0, -1)) for x in frange(-tx, tx, 12)], .007, 'Trim'))
    for ex in S['exhaust']:
        e = bm_cyl(.042, .042, .16, 16, caps=False); e.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); e.transform(Matrix.Translation((ex, y1 - .06, secs[-1]['zb'] + .07)))
        add(new_obj('exh', e, 'Chrome'))
        e2 = bm_cyl(.03, .03, .02, 16); e2.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); e2.transform(Matrix.Translation((ex, y1 + .015, secs[-1]['zb'] + .07)))
        add(new_obj('exhin', e2, 'Trim'))
    for y in S['wheels']:
        for s in (1, -1):
            a = math.radians(-35 if y < 0 else 35); Rd = S['r'] * .52
            add(box_at(.07, .13, .17, (s * (S['track'] - .095), y + math.sin(a) * Rd, S['r'] + math.cos(a) * Rd), 'Caliper', .02, (a, 0, 0)))
    interior(parts, S, cab)
    roof_y = sum(c['y'] for c in cab) / len(cab); roof_z = max(c['zr'] for c in cab)
    if S.get('police'):
        add(box_at(1.18, .30, .07, (0, roof_y + .1, roof_z + .05), 'Trim', .02))
        add(box_at(.54, .26, .10, (.29, roof_y + .1, roof_z + .13), 'SirenRed', .03))
        add(box_at(.54, .26, .10, (-.29, roof_y + .1, roof_z + .13), 'SirenBlue', .03))
        for x in (-.42, .42): add(box_at(.05, .05, .42, (x, y0 - .10, .56), 'Trim', .01))
        add(box_at(.95, .05, .05, (0, y0 - .10, .74), 'Trim', .01)); add(box_at(.95, .05, .05, (0, y0 - .10, .42), 'Trim', .01))
        sp = bm_cyl(.06, .06, .14, 12); sp.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); sp.transform(Matrix.Translation((.86, S['cowl'] + .45, zw + .12)))
        add(new_obj('spot', sp, 'Chrome'))
    if S.get('taxi'):
        add(box_at(.95, .30, .04, (0, roof_y, roof_z + .03), 'Trim', .01))
        add(box_at(.85, .26, .24, (0, roof_y, roof_z + .16), 'TaxiSign', .04))
    if S.get('spoiler'):
        add(box_at(1.50, .22, .03, (0, y1 - .2, secs[-2]['zh'] + .1), 'Paint', .012, (-.08, 0, 0)))
        for x in (-.5, .5): add(box_at(.04, .12, .09, (x, y1 - .2, secs[-2]['zh'] + .045), 'Trim', .01))
    if S.get('rails'):
        c0, c1 = cab[0]['y'] + .25, cab[-1]['y'] - .1
        for x in (-.6, .6):
            add(box_at(.045, c1 - c0, .045, (x, (c0 + c1) / 2, roof_z + .07), 'Trim', .015))
            for yy in (c0 + .05, c1 - .05): add(box_at(.05, .06, .07, (x, yy, roof_z + .04), 'Trim', .01))
        add(patch(bvh, 'Chrome', 'front', -.45, .45, secs[0]['zb'] + .02, secs[0]['zb'] + .1, 6, 1, .008))
    car = join(parts, 'Body'); sharpen(car, 35); prune_materials(car)
    wy0, wy1 = S['wheels']; t, r = S['track'], S['r']
    wheels = [make_wheel(S, 'Wheel_FL', (t, wy0, r), 1), make_wheel(S, 'Wheel_FR', (-t, wy0, r), -1),
              make_wheel(S, 'Wheel_RL', (t, wy1, r), 1), make_wheel(S, 'Wheel_RR', (-t, wy1, r), -1)]
    seat = bpy.data.objects.new('Seat', None); bpy.context.scene.collection.objects.link(seat)
    seat.location = (.38, S['seats'][0] + .02, S['seat_z'] + .1)
    objs = [car] + wheels + [seat]
    log(kind, 'body tris', sum(len(p.vertices) - 2 for p in car.data.polygons), 'materials', [m.name for m in car.data.materials])
    export_fbx(os.path.join(OUT, f'car_{kind}.fbx'), objs)
    preview(os.path.join(PREV, f'car_{kind}.png'), objs)
    preview(os.path.join(PREV, f'car_{kind}_rear.png'), objs, azim=2.4, elev=.25)

# ------------------------------------------------------------------ humans
HUMAN_MATS = {'Body': ((0.8, 0.65, 0.55), 0.0, 0.6, 0)}
SKIN, SHIRT, PANTS, SHOES, HAIR, EYE, PUPIL, LIPS = range(8)
REG_COL = [(0.78, 0.55, 0.42), (0.1, 0.45, 0.6), (0.15, 0.17, 0.25), (0.08, 0.06, 0.05), (0.06, 0.04, 0.03), (0.95, 0.95, 0.95), (0.03, 0.03, 0.03), (0.6, 0.3, 0.3)]

def human_bones(sh, hipx):
    B = [('hips', (0, 0, .93), (0, 0, 1.06), None, .15), ('spine', (0, 0, 1.06), (0, 0, 1.24), 'hips', .13),
         ('chest', (0, 0, 1.24), (0, 0, 1.46), 'spine', .16), ('neck', (0, 0, 1.46), (0, -.01, 1.575), 'chest', .05),
         ('head', (0, -.01, 1.575), (0, -.01, 1.80), 'neck', .10)]
    for s, sd in ((1, 'L'), (-1, 'R')):
        B += [('upperarm.' + sd, (s * sh, 0, 1.44), (s * (sh + .155), .02, 1.19), 'chest', .055),
              ('forearm.' + sd, (s * (sh + .155), .02, 1.19), (s * (sh + .27), -.01, .975), 'upperarm.' + sd, .042),
              ('hand.' + sd, (s * (sh + .27), -.01, .975), (s * (sh + .31), -.025, .885), 'forearm.' + sd, .035),
              ('thigh.' + sd, (s * hipx, 0, .91), (s * (hipx + .012), -.008, .51), 'hips', .085),
              ('shin.' + sd, (s * (hipx + .012), -.008, .51), (s * (hipx + .012), .025, .095), 'thigh.' + sd, .058),
              ('foot.' + sd, (s * (hipx + .012), .025, .095), (s * (hipx + .016), -.13, .035), 'shin.' + sd, .042)]
    return B

def seg_dist(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared)); return (a + ab * t - p).length, t

def build_human(variant):
    sc = reset(); setup_mats(HUMAN_MATS)
    F = variant == 'f'
    SC = .935 if F else 1.0
    sh, hipx = (.158, .098) if F else (.175, .095)
    nodes = {'pelvis': ((0, 0, .96), .172 if F else .155), 'waist': ((0, .005, 1.11), .118 if F else .13),
             'chest': ((0, 0, 1.29), .152 if F else .165), 'uchest': ((0, .005, 1.42), .14 if F else .155),
             'neck0': ((0, 0, 1.50), .052), 'neck1': ((0, -.008, 1.565), .046)}
    edges = [('pelvis', 'waist'), ('waist', 'chest'), ('chest', 'uchest'), ('uchest', 'neck0'), ('neck0', 'neck1')]
    for s, d in ((1, 'L'), (-1, 'R')):
        hx = hipx
        nodes.update({'hip' + d: ((s * hx, 0, .90), .09), 'thigh' + d: ((s * (hx + .008), -.005, .72), .076),
                      'knee' + d: ((s * (hx + .012), -.008, .51), .055), 'calf' + d: ((s * (hx + .012), .01, .36), .057),
                      'ankle' + d: ((s * (hx + .012), .025, .095), .038), 'toe' + d: ((s * (hx + .016), -.125, .04), .04),
                      'shoulder' + d: ((s * sh, 0, 1.445), .058), 'delt' + d: ((s * (sh + .06), .005, 1.375), .054),
                      'elbow' + d: ((s * (sh + .155), .02, 1.19), .04), 'farm' + d: ((s * (sh + .21), .01, 1.085), .037),
                      'wrist' + d: ((s * (sh + .27), -.01, .975), .028), 'hand' + d: ((s * (sh + .305), -.022, .905), .033)})
        edges += [('pelvis', 'hip' + d), ('hip' + d, 'thigh' + d), ('thigh' + d, 'knee' + d), ('knee' + d, 'calf' + d), ('calf' + d, 'ankle' + d),
                  ('ankle' + d, 'toe' + d), ('uchest', 'shoulder' + d), ('shoulder' + d, 'delt' + d), ('delt' + d, 'elbow' + d),
                  ('elbow' + d, 'farm' + d), ('farm' + d, 'wrist' + d), ('wrist' + d, 'hand' + d)]
    names = list(nodes.keys()); idx = {n: i for i, n in enumerate(names)}
    me = bpy.data.meshes.new('skin'); me.from_pydata([nodes[n][0] for n in names], [(idx[a], idx[b]) for a, b in edges], [])
    ob = bpy.data.objects.new('skin', me); sc.collection.objects.link(ob)
    sk = ob.modifiers.new('Skin', 'SKIN')
    try: sk.use_smooth_shade = True; sk.branch_smoothing = .25
    except Exception: pass
    for i, n in enumerate(names):
        r = nodes[n][1]; me.skin_vertices[0].data[i].radius = (r, r)
    me.skin_vertices[0].data[idx['pelvis']].use_root = True
    sub = ob.modifiers.new('Sub', 'SUBSURF'); sub.levels = 2
    apply_mods(ob)
    BONES = human_bones(sh, hipx)
    BV = [(n, Vector(h), Vector(t), r) for n, h, t, p, r in BONES]
    torso = {'hips', 'spine', 'chest'}
    def classify(p):
        best = []
        for n, h, t, r in BV:
            if p.x > .035 and n.endswith('.R'): continue
            if p.x < -.035 and n.endswith('.L'): continue
            if abs(p.x) <= .035 and (n.endswith('.L') or n.endswith('.R')): continue
            d, tt = seg_dist(p, h, t)
            best.append((d / r, n, tt))
        best.sort()
        return best
    bm = bmesh.new(); bm.from_mesh(ob.data); bpy.data.objects.remove(ob)
    reg = bm.faces.layers.int.new('region'); rig = bm.verts.layers.int.new('rigid'); vrl = bm.verts.layers.int.new('vreg')
    vreg = {}; vbone = {}
    for v in bm.verts:
        b = classify(v.co); n, tt = b[0][1], b[0][2]; p = v.co; vbone[v] = b
        if n in torso:
            v.co.y *= .76
        if n in ('head', 'neck') or n.startswith('hand') or n.startswith('forearm'): rr_ = SKIN
        elif n.startswith('upperarm'): rr_ = SHIRT if tt < .5 else SKIN
        elif n in ('chest', 'spine'): rr_ = SHIRT
        elif n == 'hips': rr_ = SHIRT if p.z > .985 else PANTS
        elif n.startswith('foot'): rr_ = SHOES
        else: rr_ = SHOES if p.z < .11 else PANTS
        vreg[v] = rr_; v[rig] = 0; v[vrl] = rr_
    for f in bm.faces:
        cnt = {}
        for v in f.verts: cnt[vreg[v]] = cnt.get(vreg[v], 0) + 1
        r0 = max(cnt, key=cnt.get)
        f[reg] = r0; f.smooth = True
    def add_part(pbm, region):
        vm = {}
        for v in pbm.verts:
            nv = bm.verts.new(v.co); nv[rig] = 1; nv[vrl] = region; vm[v] = nv
        for f in pbm.faces:
            try:
                nf = bm.faces.new([vm[v] for v in f.verts]); nf[reg] = region; nf.smooth = True
            except ValueError:
                pass
        pbm.free()
    def ell(r, sc_, pos, u=24, v=16):
        b = bm_sphere(1.0, u, v); b.transform(Matrix.Diagonal((sc_[0] * r, sc_[1] * r, sc_[2] * r, 1))); b.transform(Matrix.Translation(pos)); return b
    skull = ell(1, (.088, .104, .122), (0, -.014, 1.668), 36, 26)
    for v in skull.verts:
        t = max(0.0, min(1.0, (1.665 - v.co.z) / .1))
        v.co.x *= 1 - .30 * t
        if v.co.y < -.014: v.co.y = -.014 + (v.co.y + .014) * (1 - .04 * t)
        if v.co.y > -.014: v.co.y = -.014 + (v.co.y + .014) * (1 - .25 * t)
    add_part(skull, SKIN)
    nose = ell(1, (.011, .017, .024), (0, -.111, 1.655), 12, 10); add_part(nose, SKIN)
    for s in (1, -1):
        add_part(ell(1, (.012, .027, .034), (s * .086, -.006, 1.665), 12, 8), SKIN)
        add_part(ell(1, (.0135, .0125, .0135), (s * .033, -.0975, 1.688), 14, 10), EYE)
        add_part(ell(1, (.0078, .006, .0078), (s * .033, -.1085, 1.688), 10, 8), PUPIL)
        add_part(place(bm_box(.034, .01, .008, .003, 1), (s * .034, -.1055, 1.712), (0, 0, s * -.12)), HAIR)
    add_part(ell(1, (.021, .009, .0058), (0, -.1045, 1.613), 14, 8), LIPS)
    hair = ell(1, (.094, .108, .113), (0, -.006, 1.688), 32, 22)
    cut = []
    for v in hair.verts:
        back = max(0.0, min(1.0, (v.co.y + .02) / .1))
        lim = 1.672 - (.12 if F else .07) * back + (0.0 if v.co.y > -.06 else .03)
        if v.co.z < lim: cut.append(v)
    bmesh.ops.delete(hair, geom=cut, context='VERTS'); add_part(hair, HAIR)
    if F:
        add_part(ell(1, (.082, .055, .16), (0, .05, 1.57), 20, 14), HAIR)
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f[reg] == HAIR])
    uv = bm.loops.layers.uv.new('UVMap')
    for f in bm.faces:
        for l in f.loops: l[uv].uv = ((l.vert[vrl] + .5) / 8.0, .5)
    verts = list(bm.verts)
    weights = []
    for v in verts:
        if v[rig] == 1: weights.append({'head': 1.0}); continue
        b = vbone[v] if v in vbone else classify(v.co)
        top = b[:3]; ws = {n: 1.0 / (max(s_, 1e-3) ** 8) for s_, n, t_ in top}
        tot = sum(ws.values()); weights.append({n: w / tot for n, w in ws.items() if w / tot > .02})
    body_ob = new_obj('Human', bm)
    body_ob.data.transform(Matrix.Scale(SC, 4))
    vg = {n: body_ob.vertex_groups.new(name=n) for n, *_ in BONES}
    for i, w in enumerate(weights):
        for n, x in w.items(): vg[n].add([i], x, 'REPLACE')
    arm_d = bpy.data.armatures.new('Rig'); arm = bpy.data.objects.new('Armature', arm_d); sc.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm; arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for n, h, t, p, r in BONES:
        eb = arm_d.edit_bones.new(n); eb.head = Vector(h) * SC; eb.tail = Vector(t) * SC
        eb.align_roll(Vector((0, 0, 1)) if n.startswith('foot') else Vector((0, -1, 0)))
        if p: eb.parent = arm_d.edit_bones[p]; eb.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    body_ob.parent = arm
    am = body_ob.modifiers.new('Armature', 'ARMATURE'); am.object = arm
    for pb in arm.pose.bones: pb.rotation_mode = 'XYZ'
    arm.animation_data_create()
    A = .52
    names_all = [n for n, *_ in BONES]
    def key(act_name, frames, fn):
        act = bpy.data.actions.new(act_name); act.use_fake_user = True
        arm.animation_data.action = act
        for f in frames:
            P = fn(f)
            for n in names_all:
                pb = arm.pose.bones[n]
                pb.rotation_euler = Euler(P.get(n, (0, 0, 0)), 'XYZ'); pb.keyframe_insert('rotation_euler', frame=f)
                if n == 'hips':
                    pb.location = P.get('_loc', (0, 0, 0)); pb.keyframe_insert('location', frame=f)
        return act
    c = math.cos; s_ = math.sin; TAU = 2 * math.pi
    def walk(f):
        P = {}; t = f / 32
        for side, ph, sg in (('L', 0, 1), ('R', .5, -1)):
            tt = t + ph
            P['thigh.' + side] = (.40 * c(TAU * tt) - .04, 0, 0)
            P['shin.' + side] = (-(.10 + .82 * max(0.0, s_(TAU * (tt - .5))) ** 1.3), 0, 0)
            P['foot.' + side] = (.10 * c(TAU * tt) - .30 * math.exp(-(((tt % 1) - .42) / .08) ** 2), 0, 0)
            P['upperarm.' + side] = (-.34 * c(TAU * tt), 0, -sg * A)
            P['forearm.' + side] = (.18 + .25 * max(0.0, -c(TAU * tt)), 0, 0)
        P['hips'] = (0, .06 * c(TAU * t), .02 * s_(TAU * t)); P['_loc'] = (0, -.028 * c(2 * TAU * t) - .012, 0)
        P['spine'] = (.03, 0, 0); P['chest'] = (0, -.08 * c(TAU * t), 0); P['head'] = (-.02, .03 * c(TAU * t), 0)
        return P
    def run(f):
        P = {}; t = f / 20
        for side, ph, sg in (('L', 0, 1), ('R', .5, -1)):
            tt = t + ph
            P['thigh.' + side] = (.80 * c(TAU * tt) - .18, 0, 0)
            P['shin.' + side] = (-(.35 + 1.45 * max(0.0, s_(TAU * (tt - .55))) ** 1.1), 0, 0)
            P['foot.' + side] = (.2 * c(TAU * tt) - .4 * math.exp(-(((tt % 1) - .45) / .08) ** 2), 0, 0)
            P['upperarm.' + side] = (-.75 * c(TAU * tt), 0, -sg * (A - .08))
            P['forearm.' + side] = (1.25 + .2 * c(TAU * tt), 0, 0)
        P['hips'] = (0, .12 * c(TAU * t), 0); P['_loc'] = (0, -.06 * c(2 * TAU * t) - .03, 0)
        P['spine'] = (.20, 0, 0); P['chest'] = (.06, -.16 * c(TAU * t), 0); P['head'] = (-.2, 0, 0)
        return P
    def idle(f):
        P = {}; t = f / 90
        for side, sg in (('L', 1), ('R', -1)):
            P['upperarm.' + side] = (.02, 0, -sg * (A + .02 * s_(TAU * t)))
            P['forearm.' + side] = (.12 + .02 * s_(TAU * t), 0, 0)
            P['thigh.' + side] = (0, 0, sg * .02); P['shin.' + side] = (-.02, 0, 0)
        P['chest'] = (.015 * s_(TAU * t), 0, 0); P['spine'] = (.01, 0, 0)
        P['head'] = (.02 * s_(2 * TAU * t), .12 * s_(TAU * t), 0); P['hips'] = (0, 0, .015 * s_(TAU * t))
        return P
    def sit(f):
        P = {}
        for side, sg in (('L', 1), ('R', -1)):
            P['thigh.' + side] = (1.50, 0, sg * .06); P['shin.' + side] = (-1.40, 0, 0); P['foot.' + side] = (.25, 0, 0)
            P['upperarm.' + side] = (.85, 0, -sg * .25); P['forearm.' + side] = (.55, 0, 0)
        P['spine'] = (-.10, 0, 0); P['head'] = (.12, 0, 0)
        return P
    acts = [key('Idle', list(range(0, 91, 3)), idle), key('Walk', list(range(0, 33, 2)), walk),
            key('Run', list(range(0, 21, 1)), run), key('Sit', [0, 10], sit)]
    arm.animation_data.action = acts[0]
    log('human', variant, 'verts', len(body_ob.data.vertices), 'actions', [a.name for a in acts])
    export_fbx(os.path.join(OUT, f'human_{variant}.fbx'), [arm, body_ob], anim=True)
    # preview with palette colours as viewport colours (one material per region for the render only)
    for i, col in enumerate(REG_COL):
        m = make_material(f'prev{i}', col, 0, .6, 0); body_ob.data.materials.append(m)
    for p in body_ob.data.polygons:
        u = body_ob.data.uv_layers[0].data[p.loop_indices[0]].uv[0]
        p.material_index = 1 + int(u * 8)
    arm.animation_data.action = acts[1]; sc.frame_set(8)
    preview(os.path.join(PREV, f'human_{variant}_walk.png'), [body_ob], azim=-.6, elev=.12, fill=2.4)
    arm.animation_data.action = acts[0]; sc.frame_set(0)
    cam_t = bpy.data.objects.new('t', None); sc.collection.objects.link(cam_t); cam_t.location = (0, -.03, 1.66 * SC)
    fb = bpy.data.objects.new('fb', bpy.data.meshes.new('fb')); sc.collection.objects.link(fb)
    bmf = bm_box(.3, .3, .34); bmf.transform(Matrix.Translation((0, -.02, 1.66 * SC))); bmf.to_mesh(fb.data); bmf.free(); fb.hide_render = True
    preview(os.path.join(PREV, f'human_{variant}_face.png'), [fb], azim=-.35, elev=.05, fill=1.0, size=(640, 640))
    arm.animation_data.action = acts[0]; sc.frame_set(0)

# ------------------------------------------------------------------ props
NAT_MATS = {'Bark': ((0.42, 0.33, 0.24), 0.0, 0.9, 0), 'Leaf': ((0.16, 0.32, 0.09), 0.0, 0.6, 0), 'Nut': ((0.3, 0.2, 0.08), 0.0, 0.7, 0),
            'Metal': ((0.16, 0.17, 0.18), 0.8, 0.4, 0), 'Bulb': ((1.0, 0.85, 0.6), 0.0, 0.2, 3), 'Cactus': ((0.22, 0.36, 0.17), 0.0, 0.7, 0),
            'Concrete': ((0.6, 0.58, 0.55), 0.0, 0.9, 0)}

def tube(bm, pts, radius_fn, mat, ribs=0, seg=12, cap=True):
    rings = []; n = len(pts)
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        ref = Vector((0, 0, 1)) if abs(t.z) < .9 else Vector((1, 0, 0))
        u = t.cross(ref).normalized(); v = t.cross(u).normalized()
        r = radius_fn(i / (n - 1)); ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg; rk = r * (1 + (.075 * math.cos(ribs * a) if ribs else 0))
            ring.append(bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * rk))
        rings.append(ring)
    for i in range(n - 1):
        for k in range(seg):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % seg], rings[i + 1][(k + 1) % seg], rings[i + 1][k]))
            f.material_index = MI(mat); f.smooth = True
    if cap:
        f = bm.faces.new(rings[-1]); f.material_index = MI(mat); f.smooth = True
    return rings

def build_palm():
    reset(); setup_mats(NAT_MATS); bm = bmesh.new()
    H, N = 8.6, 30
    pts = [Vector((.9 * (i / N) ** 2, 0, H * i / N)) for i in range(N + 1)]
    tube(bm, pts, lambda t: (.25 - .08 * t + (.07 * (1 - t / .08) if t < .08 else 0)) * (1 + .05 * math.cos(t * N * math.pi)), 'Bark', seg=12)
    top = pts[-1]
    for fi in range(16):
        a = fi / 16 * 2 * math.pi + rnd(-.15, .15)
        elev = [.6, .15, -.25][fi % 3] + rnd(-.1, .1); L = rnd(3.0, 3.9)
        dh = Vector((math.cos(a), math.sin(a), 0)); steps = 14
        rach = [top + dh * (L * j / steps * math.cos(elev)) + Vector((0, 0, L * j / steps * math.sin(elev) - .17 * (L * j / steps) ** 2)) for j in range(steps + 1)]
        for j in range(steps):
            p0, p1 = rach[j], rach[j + 1]; td = (p1 - p0).normalized(); sv = td.cross(Vector((0, 0, 1))).normalized() * .03 * (1 - j / steps)
            q = [bm.verts.new(p0 - sv), bm.verts.new(p0 + sv), bm.verts.new(p1 + sv * .8), bm.verts.new(p1 - sv * .8)]
            f = bm.faces.new(q); f.material_index = MI('Leaf'); f.smooth = True
        for j in range(1, steps + 1):
            p = rach[j]; td = (rach[j] - rach[j - 1]).normalized(); sv = td.cross(Vector((0, 0, 1))).normalized(); sfrac = j / steps
            ll = .78 * math.sin(math.pi * min(1.0, sfrac * 1.08)) + .08
            for sg in (1, -1):
                tip = p + sv * sg * ll + Vector((0, 0, -ll * .55)) + td * .1; w = td * .055
                q = [bm.verts.new(p - w), bm.verts.new(p + w), bm.verts.new(tip + w * .25), bm.verts.new(tip - w * .25)]
                f = bm.faces.new(q); f.material_index = MI('Leaf'); f.smooth = True
    for k in range(6):
        sp = bm_sphere(.085, 10, 8); sp.transform(Matrix.Translation(top + Vector((rnd(-.18, .18), rnd(-.18, .18), rnd(-.35, -.15)))))
        vm = {v: bm.verts.new(v.co) for v in sp.verts}
        for f in sp.faces:
            nf = bm.faces.new([vm[v] for v in f.verts]); nf.material_index = MI('Nut'); nf.smooth = True
        sp.free()
    ob = new_obj('Palm', bm); prune_materials(ob)
    export_fbx(os.path.join(OUT, 'palm.fbx'), [ob]); preview(os.path.join(PREV, 'palm.png'), [ob], elev=.2, fill=1.1)

def build_lamp():
    reset(); setup_mats(NAT_MATS); parts = []
    parts.append(box_at(.55, .55, .7, (0, 0, .35), 'Concrete', .03))
    p = bm_cyl(.075, .13, 9.0, 16); p.transform(Matrix.Translation((0, 0, 4.5 + .6))); parts.append(new_obj('pole', p, 'Metal'))
    bm = bmesh.new()
    arc = [Vector((2.4 * (i / 12), 0, 9.4 + .35 * math.sin(math.pi * i / 12 * .9))) for i in range(13)]
    tube(bm, [Vector((0, 0, 8.9))] + arc, lambda t: .06 - .02 * t, 'Metal', seg=10); parts.append(new_obj('arm', bm))
    parts.append(box_at(.95, .38, .2, (2.55, 0, 9.55), 'Metal', .07))
    parts.append(box_at(.74, .28, .05, (2.55, 0, 9.44), 'Bulb', .02))
    ob = join(parts, 'Lamp'); sharpen(ob, 35); prune_materials(ob)
    lp = bpy.data.objects.new('LightPoint', None); bpy.context.scene.collection.objects.link(lp); lp.location = (2.55, 0, 9.3)
    export_fbx(os.path.join(OUT, 'lamp.fbx'), [ob, lp]); preview(os.path.join(PREV, 'lamp.png'), [ob], elev=.15, fill=1.0)

def build_cactus():
    reset(); setup_mats(NAT_MATS); bm = bmesh.new()
    trunk = [Vector((0, 0, z)) for z in frange(0, 4.6, 24)]
    tube(bm, trunk, lambda t: .33 * (1 - max(0.0, t - .9) * 4.5), 'Cactus', ribs=12, seg=24)
    for (zz, ang, out, up) in ((1.7, 0.3, .75, 1.5), (2.4, 3.4, .6, 1.2)):
        d = Vector((math.cos(ang), math.sin(ang), 0)); base = Vector((0, 0, zz))
        pts = [base + d * (out * i / 6) + Vector((0, 0, .25 * math.sin(math.pi / 2 * i / 6))) for i in range(7)]
        pts += [pts[-1] + Vector((0, 0, up * i / 8)) for i in range(1, 9)]
        tube(bm, pts, lambda t: .2 * (1 - max(0.0, t - .88) * 6), 'Cactus', ribs=10, seg=20)
    ob = new_obj('Cactus', bm); prune_materials(ob)
    export_fbx(os.path.join(OUT, 'cactus.fbx'), [ob]); preview(os.path.join(PREV, 'cactus.png'), [ob], elev=.15, fill=1.1)

# ------------------------------------------------------------------ main
JOBS = [('car_sedan', lambda: build_car('sedan')), ('car_sport', lambda: build_car('sport')), ('car_suv', lambda: build_car('suv')),
        ('car_police', lambda: build_car('police')), ('car_taxi', lambda: build_car('taxi')),
        ('human_m', lambda: build_human('m')), ('human_f', lambda: build_human('f')),
        ('palm', build_palm), ('lamp', build_lamp), ('cactus', build_cactus)]
fails = 0
for name, fn in JOBS:
    if ONLY and name not in ONLY: continue
    try:
        fn(); log('OK', name)
    except Exception as e:
        import traceback; traceback.print_exc(); log('FAIL', name, e); fails += 1
log('DONE fails=%d' % fails)
