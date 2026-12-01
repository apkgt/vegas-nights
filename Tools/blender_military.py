# Vegas Nights - police / military vehicle builder for Blender 5.x (headless)
#   Blender -b --factory-startup --python blender_military.py -- <fbx_out_dir> <preview_dir> [heli_police,tank,truck_military,heli_military]
# 1 unit = 1 m, front = -Y, up = +Z, +X = vehicle's left, z = 0 on the ground. Flat PBR materials by name, no textures.
import bpy, bmesh, math, os, sys, time
from mathutils import Vector, Matrix, Euler, Quaternion
from mathutils.bvhtree import BVHTree

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else 'out')
PREV = os.path.abspath(argv[1] if len(argv) > 1 else 'prev')
ONLY = set(argv[2].split(',')) if len(argv) > 2 and argv[2] else None
VIEWS = set(os.environ['VIEWS'].split(',')) if os.environ.get('VIEWS') else None      # e.g. VIEWS=front,side renders only those
os.makedirs(OUT, exist_ok=True); os.makedirs(PREV, exist_ok=True)
T0 = time.time(); BUILD = {}; PI = math.pi
def log(*a): print('[MIL %6.1fs]' % (time.time() - T0), *a, flush=True)
def lerp(a, b, t): return a + (b - a) * t
def clamp(x, a, b): return max(a, min(b, x))
def sstep(a, b, x):
    t = clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
V = Vector

# ------------------------------------------------------------------ materials
MATS, MAT_ORDER = {}, []
BASE = {  # name: (linear colour, metallic, roughness, emission, extra)
    'Paint': ((.80, .81, .82), .1, .28, 0, 'coat'), 'Paint2': ((.012, .03, .11), .2, .28, 0, 'coat'),
    'Camo1': ((.27, .175, .095), 0, .72, 0, ''), 'Camo2': ((.10, .10, .055), 0, .72, 0, ''),
    'Glass': ((.015, .02, .024), 0, .03, 0, 'glass'), 'Lens': ((.9, .9, .92), 0, .02, 0, 'clear'),
    'Chrome': ((.9, .9, .92), 1, .08, 0, ''), 'Reflector': ((.85, .86, .88), 1, .12, 0, ''), 'Trim': ((.018, .018, .02), 0, .55, 0, ''),
    'Rubber': ((.016, .016, .016), 0, .85, 0, ''), 'Rim': ((.36, .27, .16), .1, .55, 0, ''), 'Metal': ((.38, .38, .39), .95, .38, 0, ''),
    'DarkMetal': ((.055, .055, .058), .8, .45, 0, ''), 'Interior': ((.045, .045, .048), 0, .75, 0, ''), 'Headlight': ((.95, .95, .9), 0, .05, .5, ''),
    'Taillight': ((.5, .01, .012), 0, .1, .3, ''), 'Signal': ((1, .38, .02), 0, .12, .3, ''), 'NavRed': ((.8, .02, .02), 0, .15, 1, ''),
    'NavGreen': ((.02, .7, .12), 0, .15, 1, '')}
THEMES = {'police': {}, 'military': {'Paint': ((.50, .365, .20), 0, .68, 0, ''), 'Paint2': ((.36, .25, .13), 0, .7, 0, '')}}

def reset(theme):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    MATS.clear(); MAT_ORDER.clear()
    for name, (col, metal, rough, emit, extra) in {**BASE, **THEMES[theme]}.items():
        m = bpy.data.materials.new(name); m.diffuse_color = (*col, 1); m.use_nodes = True
        b = m.node_tree.nodes.get('Principled BSDF').inputs
        b['Base Color'].default_value = (*col, 1); b['Metallic'].default_value = metal; b['Roughness'].default_value = rough
        if emit: b['Emission Color'].default_value = (*col, 1); b['Emission Strength'].default_value = emit
        if extra == 'coat': b['Coat Weight'].default_value = .6; b['Coat Roughness'].default_value = .05
        if extra == 'glass': b['Alpha'].default_value = .45
        if extra == 'clear': b['Alpha'].default_value = .18
        MATS[name] = m; MAT_ORDER.append(name)
def MI(name): return MAT_ORDER.index(name)

# ------------------------------------------------------------------ bmesh primitives
def R(x=0, y=0, z=0): return Euler((x, y, z), 'XYZ').to_matrix().to_4x4()
def T(*p): return Matrix.Translation(V(p[0] if len(p) == 1 else p))
def align(d):
    """Rotation taking +Z to direction d (X stays as level as possible)."""
    return V(d).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
def bm_bevel(bm, w, seg=2, ang=20):
    bm.normal_update()
    es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(ang)]
    if es and w > 0: bmesh.ops.bevel(bm, geom=es, offset=w, segments=seg, affect='EDGES', profile=.5, clamp_overlap=True)
    return bm
def bm_box(sx, sy, sz, bevel=0, seg=1):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bm.transform(Matrix.Diagonal((sx, sy, sz, 1)))
    return bm_bevel(bm, bevel, seg)
def bm_cyl(r0, r1, h, seg=16, caps=True, bevel=0):
    """Z cylinder/cone from z=0 (r0) to z=h (r1)."""
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=caps, segments=seg, radius1=r0, radius2=r1, depth=h); bm.transform(T(0, 0, h / 2))
    if bevel: bmesh.ops.bevel(bm, geom=[e for e in bm.edges if all(abs(v.co.z - e.verts[0].co.z) < 1e-6 for v in e.verts)], offset=bevel, segments=2, affect='EDGES', profile=.5)
    return bm
def bm_hull(pts, bevel=0, seg=1):
    bm = bmesh.new()
    for p in pts: bm.verts.new(p)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.convex_hull(bm, input=bm.verts)
    junk = [v for v in bm.verts if not v.link_faces]
    if junk: bmesh.ops.delete(bm, geom=junk, context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm_bevel(bm, bevel, seg)
def bm_prism(poly, d0, d1, bevel=0, seg=1):
    """Extrude a 2D polygon (a, b) along Z from d0 to d1."""
    bm = bmesh.new(); a = [bm.verts.new((p[0], p[1], d0)) for p in poly]; b = [bm.verts.new((p[0], p[1], d1)) for p in poly]; n = len(poly)
    bm.faces.new(a); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm_bevel(bm, bevel, seg)
def bm_rings(rings, cap0=True, cap1=True, mats=None):
    """Skin a list of equal-length closed rings of points; mats(i, k) -> material name."""
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    for i in range(len(vs) - 1):
        for k in range(n):
            q = [vs[i][k], vs[i][(k + 1) % n], vs[i + 1][(k + 1) % n], vs[i + 1][k]]
            f = bm.faces.new(q)
            if mats: f.material_index = MI(mats(i, k))
    for on, r, i in ((cap0, vs[0], -1), (cap1, vs[-1], -2)):
        if on:
            f = bm.faces.new(r)
            if mats: f.material_index = MI(mats(i, 0))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm
def circle(r, n, z=0, ry=None, a0=0): return [V((r * math.cos(a0 + 2 * PI * i / n), (ry or r) * math.sin(a0 + 2 * PI * i / n), z)) for i in range(n)]
def bm_tube(pts, r, seg=8, caps=True):
    """Pipe along a polyline; r may be a number or a list."""
    pts = [V(p) for p in pts]; n = len(pts); rings = []; up = None
    for i in range(n):
        d = ((pts[min(i + 1, n - 1)] - pts[i]).normalized() + (pts[i] - pts[max(i - 1, 0)]).normalized()).normalized()
        if up is None: up = d.orthogonal().normalized()
        up = (up - d * up.dot(d)).normalized(); s = d.cross(up); rr = r[i] if isinstance(r, (list, tuple)) else r
        rings.append([pts[i] + (up * math.cos(2 * PI * k / seg) + s * math.sin(2 * PI * k / seg)) * rr for k in range(seg)])
    return bm_rings(rings, caps, caps)
def bm_lathe(prof, seg=24, closed=False):
    """Revolve (z, r) points about Z; closed joins last to first. r=0 points collapse to the pole."""
    rings = [[V((r * math.cos(2 * PI * k / seg), r * math.sin(2 * PI * k / seg), z)) for k in range(seg)] for z, r in prof]
    if closed: rings.append(rings[0])
    bm = bm_rings(rings, False, False)
    if not closed and (prof[0][1] < 1e-6) != (prof[-1][1] < 1e-6):        # dish / cap / bore: outside is on the left of the profile direction (z right, r up)
        rule = 0.0; bm.normal_update()
        for f in bm.faces:
            c = f.calc_center_median(); rad = V((c.x, c.y, 0)); best = min(range(len(prof) - 1), key=lambda i: abs((prof[i][0] + prof[i + 1][0]) / 2 - c.z) + abs((prof[i][1] + prof[i + 1][1]) / 2 - rad.length)); dz, dr = prof[best + 1][0] - prof[best][0], prof[best + 1][1] - prof[best][1]
            rule += (V((0, 0, dr)) * -1 + (rad.normalized() * dz if rad.length > 1e-6 else V((0, 0, 0)))).dot(f.normal) * f.calc_area()
        if rule < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm
def bm_torus(Rr, r, seg=32, sides=8, arc=2 * PI, a0=0.0):
    """Torus (or open arc) around Z."""
    full = arc >= 2 * PI - 1e-6; n = seg if full else seg + 1
    rings = [[V((math.cos(a) * (Rr + r * math.cos(b)), math.sin(a) * (Rr + r * math.cos(b)), r * math.sin(b))) for b in [2 * PI * j / sides for j in range(sides)]] for a in [a0 + arc * i / seg for i in range(n)]]
    if full: rings.append(rings[0])
    return bm_rings(rings, not full, not full)

AXES = {'X': Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Y': Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 'Z': Matrix.Identity(4)}
class Kit:
    @property
    def tris(k): return sum(len(f.verts) - 2 for f in k.bm.faces)
    """Collects many small parts (world coordinates) into one mesh. sym=True adds the x-mirrored copy."""
    def __init__(k): k.bm = bmesh.new(); k.bm.loops.layers.uv.new('UVMap')
    def add(k, bm, mat=None, M=None, sym=False, hard=None):
        if hard:
            bm.normal_update(); hl = bm.edges.layers.int.new('hard')
            for e in bm.edges: e[hl] = 1 if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(hard) else 0
        if mat:
            i = MI(mat)
            for f in bm.faces: f.material_index = i
        if M is not None: bm.transform(M)
        for n in range(2 if sym else 1):
            if n: bm.transform(Matrix.Diagonal((-1, 1, 1, 1))); bmesh.ops.reverse_faces(bm, faces=bm.faces)
            me = bpy.data.meshes.new('t'); bm.to_mesh(me); k.bm.from_mesh(me); bpy.data.meshes.remove(me)
        bm.free()
    def box(k, mat, size, pos, bevel=0, rot=None, sym=False, seg=None): k.add(bm_box(*size, bevel, seg or (2 if bevel >= .03 and max(size) > .6 else 1)), mat, T(pos) @ (R(*rot) if rot else Matrix.Identity(4)), sym)
    def cyl(k, mat, p0, p1, r0, r1=None, seg=12, sym=False, bevel=0, caps=True):
        d = V(p1) - V(p0); k.add(bm_cyl(r0, r0 if r1 is None else r1, d.length, seg, caps, bevel), mat, T(p0) @ align(d), sym)
    def tube(k, mat, pts, r, seg=8, sym=False): k.add(bm_tube(pts, r, seg), mat, None, sym)
    def hull(k, mat, pts, bevel=0, sym=False, seg=None): k.add(bm_hull(pts, bevel, seg or (1 if bevel < .016 else 2)), mat, None, sym)
    def prism(k, mat, poly, d0, d1, axis='X', bevel=0, sym=False, seg=None, M=None):
        if axis == 'Y': d0, d1 = -d1, -d0
        k.add(bm_prism(poly, d0, d1, bevel, seg or (1 if bevel < .016 else 2)), mat, (M or Matrix.Identity(4)) @ AXES[axis], sym)
    def lathe(k, mat, prof, M=None, seg=24, closed=False, sym=False): k.add(bm_lathe(prof, seg, closed), mat, M, sym)
    def torus(k, mat, Rr, r, M=None, seg=32, sides=8, arc=2 * PI, a0=0, sym=False): k.add(bm_torus(Rr, r, seg, sides, arc, a0), mat, M, sym)
    def sphere(k, mat, r, pos, scale=(1, 1, 1), u=16, v=10, sym=False):
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r); k.add(bm, mat, T(pos) @ Matrix.Diagonal((*scale, 1)), sym)
    def bolts(k, mat, pts, n, r=.012, h=.008, seg=6, sym=False):
        for p in pts:
            bm = bm_cyl(r, r * .85, h, seg); bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -.9], context='FACES'); k.add(bm, mat, T(p) @ align(n), sym)
    def rivets(k, mat, hits, r=.007, h=.004, sym=False, shift=(0, 0, 0)):
        for p, n in hits:
            if p is None: continue
            bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=False, segments=5, radius1=r, radius2=0, depth=h); bm.transform(T(0, 0, h / 2)); k.add(bm, mat, T(p + V(shift)) @ align(n), sym)
    def seam(k, mat, hits, w=.008, off=.003, sym=False):
        """Flat strip along surface hits [(point, normal)]: panel lines, tape, door seams."""
        pts = [(p + n * off, n) for p, n in hits if p is not None]
        if len(pts) < 2: return
        bm = bmesh.new(); vs = []
        for i, (p, n) in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)][0] - pts[max(i - 1, 0)][0]).normalized(); s = n.cross(t).normalized() * w / 2
            vs.append((bm.verts.new(p - s), bm.verts.new(p + s)))
        for i in range(len(vs) - 1):
            f = bm.faces.new((vs[i][0], vs[i][1], vs[i + 1][1], vs[i + 1][0])); f.normal_update()
            if f.normal.dot(pts[i][1]) < 0: f.normal_flip()
        k.add(bm, mat, None, sym)

def lin(a, b, n): return [lerp(a, b, i / (n - 1)) for i in range(n)]
def ray(bvh, o, d):
    d = V(d).normalized(); p, n, i, t = bvh.ray_cast(V(o), d, 80)
    return (None, None) if p is None else (p, -n if n.dot(d) > 0 else n)
def new_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for n in MAT_ORDER: me.materials.append(MATS[n])
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob
def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me; me.name = ob.name
    if old.users == 0: bpy.data.meshes.remove(old)
def boolean(ob, cutter, op='DIFFERENCE'):
    m = ob.modifiers.new('b', 'BOOLEAN'); m.object = cutter; m.operation = op; m.solver = 'EXACT'
    try: m.material_mode = 'INDEX'
    except Exception: pass
    apply_mods(ob); bpy.data.objects.remove(cutter)
def prune(ob):
    me = ob.data; used = sorted({p.material_index for p in me.polygons}); keep = [me.materials[i] for i in used]; mp = {o: n for n, o in enumerate(used)}
    idx = [mp[p.material_index] for p in me.polygons]; me.materials.clear()
    for m in keep: me.materials.append(m)
    for p, i in zip(me.polygons, idx): p.material_index = i
def finish(k, name, pivot=(0, 0, 0), sharp=33, parent=None, wn=True):
    """Kit -> object with its origin at pivot (world), sharp edges by angle and area-weighted normals."""
    bm = k.bm; bm.transform(T(-V(pivot)))
    bmesh.ops.dissolve_degenerate(bm, dist=1e-5, edges=bm.edges)
    for f in bm.faces: f.smooth = True
    ob = new_obj(name, bm); ob.data.set_sharp_from_angle(angle=math.radians(sharp)); h = ob.data.attributes.get('hard')
    if h:
        for i in [i for i, d in enumerate(h.data) if d.value]: ob.data.edges[i].use_edge_sharp = True
        ob.data.attributes.remove(ob.data.attributes['hard'])
    if wn:
        m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob)
    prune(ob); ob.location = V(pivot)
    if parent: ob.parent = parent; ob.location = V(pivot) - parent.matrix_world.translation
    bpy.context.view_layer.update(); return ob
def resharpen(ob, deg=40):
    """Fresh sharp edges and weighted normals (after decimation)."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for e in bm.edges: e.smooth = True
    bm.to_mesh(ob.data); bm.free(); me = ob.data
    if 'custom_normal' in me.attributes: me.attributes.remove(me.attributes['custom_normal'])
    me.set_sharp_from_angle(angle=math.radians(deg)); m = ob.modifiers.new('WN', 'WEIGHTED_NORMAL'); m.keep_sharp = True; m.weight = 50; apply_mods(ob)
def empty(name, loc, parent=None, rot=None):
    e = bpy.data.objects.new(name, None); bpy.context.scene.collection.objects.link(e); e.empty_display_size = .2; e.location = V(loc)
    if parent: e.parent = parent; e.location = V(loc) - parent.matrix_world.translation
    if rot: e.rotation_euler = rot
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
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = int(os.environ.get('SAMPLES', '40')); sc.cycles.use_denoising = True
    sc.cycles.transparent_max_bounces = 24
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
    e = cr.color_ramp.elements; e[0].position = 0; e[0].color = (.30, .28, .25, 1); e[1].position = 1; e[1].color = (.24, .40, .70, 1)
    for pos, col in ((.499, (.30, .28, .25, 1)), (.503, (.80, .84, .90, 1)), (.60, (.52, .66, .88, 1))):
        n = e.new(pos); n.color = col
    bg.inputs[1].default_value = 1.0
    gb = bmesh.new(); bmesh.ops.create_grid(gb, x_segments=1, y_segments=1, size=2500); me = bpy.data.meshes.new('Ground'); gb.to_mesh(me); gb.free()
    gm = bpy.data.materials.new('groundmat'); gm.use_nodes = True; gi = gm.node_tree.nodes.get('Principled BSDF').inputs; gi['Base Color'].default_value = (.30, .285, .26, 1); gi['Roughness'].default_value = .9
    me.materials.append(gm); g = bpy.data.objects.new('Ground', me); sc.collection.objects.link(g); g.location.z = -.002
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 4.2; sun.data.angle = math.radians(.8); sun.data.color = (1, .95, .87)
    sun.rotation_euler = V((.55, .62, -.75)).to_track_quat('-Z', 'Y').to_euler()
    for vt in ('Khronos PBR Neutral', 'AgX', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass

def shot(name, suffix, objs, azim=-.8, elev=.24, target=None, dist=None, lens=50, size=(1100, 700)):
    """azim 0 looks at the nose, positive = from the vehicle's left (+X)."""
    if VIEWS and suffix not in VIEWS: return
    bpy.data.objects['Ground'].hide_render = suffix.startswith('under')
    sc = bpy.context.scene; cs = [o.matrix_world @ V(c) for o in objs if o.type == 'MESH' for c in o.bound_box]
    lo = V([min(c[i] for c in cs) for i in range(3)]); hi = V([max(c[i] for c in cs) for i in range(3)]); ctr = V(target) if target else (lo + hi) / 2
    cd = bpy.data.cameras.new('cam'); cd.lens = lens; cd.clip_end = 6000; cam = bpy.data.objects.new('cam', cd); sc.collection.objects.link(cam)
    d = V((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev))); q = (-d).to_track_quat('-Z', 'Y'); r, u = q @ V((1, 0, 0)), q @ V((0, 1, 0))
    th = 18 / lens; tv = th * size[1] / size[0]
    if dist is None: dist = max(max(abs((c - ctr).dot(r)) / th, abs((c - ctr).dot(u)) / tv) + (c - ctr).dot(d) for c in cs) * 1.04
    cam.location = ctr + d * dist; cam.rotation_euler = q.to_euler(); sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size; sc.render.filepath = os.path.join(PREV, f'{name}_{suffix}.png')
    try: bpy.ops.render.render(write_still=True)
    except RuntimeError as ex: log('GPU render failed, using the CPU:', str(ex)[:80]); sc.cycles.device = 'CPU'; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam); log('rendered', name, suffix)

def report(name, objs):
    for o in objs:
        if o.type == 'MESH':
            p = [o.matrix_world @ v.co for v in o.data.vertices]; lo = [round(min(c[i] for c in p), 3) for i in range(3)]; hi = [round(max(c[i] for c in p), 3) for i in range(3)]
            log(name, o.name, 'tris', tris(o), 'pivot', [round(x, 3) for x in o.matrix_world.translation], 'min', lo, 'max', hi, [m.name for m in o.data.materials])
        else: log(name, o.name, 'EMPTY', [round(x, 3) for x in o.matrix_world.translation])
    ms = [o for o in objs if o.type == 'MESH' and not o.name.endswith('_L1')]; log(name, 'TOTAL tris', sum(tris(o) for o in ms))
def curve(table):
    """Monotone cubic through (y, value) points."""
    ys = [p[0] for p in table]; vs = [p[1] for p in table]; n = len(table); ms = []
    for i in range(n):
        if i == 0: m = (vs[1] - vs[0]) / (ys[1] - ys[0])
        elif i == n - 1: m = (vs[-1] - vs[-2]) / (ys[-1] - ys[-2])
        else:
            d0 = (vs[i] - vs[i - 1]) / (ys[i] - ys[i - 1]); d1 = (vs[i + 1] - vs[i]) / (ys[i + 1] - ys[i]); m = 0 if d0 * d1 <= 0 else 2 / (1 / d0 + 1 / d1)
        ms.append(m)
    def f(y):
        if y <= ys[0]: return vs[0]
        if y >= ys[-1]: return vs[-1]
        i = max(j for j in range(n - 1) if ys[j] <= y); h = ys[i + 1] - ys[i]; t = (y - ys[i]) / h
        return (2 * t**3 - 3 * t**2 + 1) * vs[i] + (t**3 - 2 * t**2 + t) * h * ms[i] + (3 * t**2 - 2 * t**3) * vs[i + 1] + (t**3 - t**2) * h * ms[i + 1]
    return f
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
def superring(y, hw, zb, zt, zc, n, N=48):
    pts = []
    for i in range(N):
        a = 2 * PI * i / N + PI / 2; c, s = math.cos(a), math.sin(a); e = 2 / n
        pts.append(V((hw * math.copysign(abs(c)**e, c), y, zc + (zt - zc if s > 0 else zc - zb) * math.copysign(abs(s)**e, s))))
    return pts
def offset_bm(bm, d):
    b = bm.copy(); b.normal_update()
    for v, co in [(v, v.co + v.normal * d) for v in b.verts]: v.co = co
    return b
def obj_of(bm, mat):
    for f in bm.faces: f.material_index = MI(mat)
    return new_obj('tmp', bm)
def ob_bm(ob, drop=None):
    """Object -> bmesh (object removed); drop = material names whose faces are deleted."""
    bm = bmesh.new(); bm.from_mesh(ob.data); bpy.data.objects.remove(ob)
    if drop:
        ids = {MI(n) for n in drop}; bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index in ids], context='FACES')
    return bm
def prism_bm(poly, d0, d1, axis):
    if axis == 'Y': d0, d1 = -d1, -d0
    b = bm_prism(poly, d0, d1); b.transform(AXES[axis]); return b
def glaze(shell_src, cutters, d=-.010, mat='Glass'):
    """Window panes: the skin (offset by d) clipped to each cutter; only the skin faces are kept."""
    out = []
    for c in cutters:
        g = obj_of(offset_bm(shell_src, d), mat); boolean(g, obj_of(c.copy(), 'Chrome'), 'INTERSECT'); out.append(ob_bm(g, ['Chrome']))
    return out
def mirror_bm(bm):
    b = bm.copy(); b.transform(Matrix.Diagonal((-1, 1, 1, 1))); bmesh.ops.reverse_faces(b, faces=b.faces); return b
def split_paint(bm, planes, fn):
    """Cut the skin along planes (point, normal) and recolour: fn(face centre) -> material name or None."""
    for co, no in planes: bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=V(co), plane_no=V(no), dist=1e-5)
    for f in bm.faces:
        m = fn(f.calc_center_median(), f)
        if m: f.material_index = MI(m)
def outline(poly, step=.06):
    """Closed polygon resampled every step."""
    out = []; n = len(poly)
    for i in range(n):
        a, b = V(poly[i]), V(poly[(i + 1) % n]); k = max(1, int((b - a).length / step)); out += [a.lerp(b, j / k) for j in range(k)]
    return out + [out[0]]
def rotor_blade(k, M, r0, R1, chord, droop, twist0, twist1, mat, tipmat, n=13, sweep=.10, tip=.26, tabs=True):
    """Blade along +X (leading edge +Y, anticlockwise seen from above): cuff transition, twist, droop, swept tip, trim tab, tip cap."""
    def sec(r, c, th, dy=0):
        t = (r - r0) / (R1 - r0); a = math.radians(lerp(twist0, twist1, t)); z = -droop * max(0, t)**1.8; y = chord * .28 + dy
        u = V((0, -math.cos(a), -math.sin(a))); nrm = V((0, -math.sin(a), math.cos(a))); p = V((r, y * math.cos(a), z + y * math.sin(a))); return (p, p + u * c, th, nrm)
    rs = lin(r0 + (R1 - r0) * .07, R1 - tip, n)
    main = [sec(r0, chord * .55, chord * .20, -.10 * chord), sec(r0 + (R1 - r0) * .03, chord * .72, chord * .17, -.04 * chord)] + [sec(r, chord, chord * .115) for r in rs]
    k.add(bm_wing(main, 6, .012), mat, M)
    k.add(bm_wing([sec(R1 - tip, chord * 1.004, chord * .118), sec(R1 - tip * .55, chord * .97, chord * .10, -sweep * .25), sec(R1 - tip * .15, chord * .72, chord * .07, -sweep * .9), sec(R1, chord * .45, chord * .03, -sweep * 1.4)], 6, .012), tipmat, M)
    if tabs:
        for f in (.70, .78):
            p, q, th, nn = sec(lerp(r0, R1, f), chord, .02); k.add(bm_box(.16, .05, .004), mat, M @ T(q + V((0, -.015, 0))))
    p, q, th, nn = sec(lerp(r0, R1, .55), chord, chord * .115)
    for s, w in ((1, .05),): k.add(bm_wing([sec(r, chord * .16, chord * .122, .0015) for r in lin(rs[0], R1 - tip, 6)], 3, .02), 'Metal', M)          # bright leading-edge strip
def main_rotor(k, c, R1, nb, chord, droop, mat, tipmat, scale=1.0, a0=0.0):
    s = scale
    k.lathe('Metal', [(-.34 * s, .055 * s), (-.05 * s, .055 * s), (-.05 * s, .15 * s), (.05 * s, .16 * s), (.07 * s, .12 * s), (.09 * s, .075 * s), (.16 * s, .065 * s), (.175 * s, .04 * s), (.18 * s, 0)], T(c), 24)
    k.lathe('DarkMetal', [(-.20 * s, .06 * s), (-.20 * s, .155 * s), (-.165 * s, .165 * s), (-.15 * s, .15 * s), (-.15 * s, .06 * s)], T(c), 28)                                           # rotating swashplate
    k.bolts('DarkMetal', [V(c) + V((.10 * s * math.cos(a), .10 * s * math.sin(a), .075 * s)) for a in lin(0, 2 * PI, 9)[:-1]], (0, 0, 1), .014 * s, .012 * s)
    for i in range(nb):
        M = T(c) @ R(0, 0, a0 + 2 * PI * i / nb); B = lambda sz, p, mat_, bev=.008, rot=None: k.add(bm_box(*[x * s for x in sz], bev * s), mat_, M @ T(V(p) * s) @ (R(*rot) if rot else Matrix.Identity(4)))
        B((.40, .15, .028), (.26, 0, .030), 'Metal'); B((.40, .15, .028), (.26, 0, -.030), 'Metal')                                              # yoke plates
        k.add(bm_hull([V(p) * s for p in ((.30, .05, .022), (.30, -.05, .022), (.30, .05, -.022), (.30, -.05, -.022), (.72, .075, .03), (.72, -.075, .03), (.72, .075, -.03), (.72, -.075, -.03))], .01 * s), 'DarkMetal', M)      # root cuff / grip
        for x in (.36, .50, .62, .69):
            for y in ((-.045, .045) if x > .6 else (0,)): k.bolts('Metal', [M @ (V((x, y, .031 if x > .6 else .045)) * s)], (0, 0, 1), .018 * s, .02 * s); k.bolts('Metal', [M @ (V((x, y, -.031 if x > .6 else -.045)) * s)], (0, 0, -1), .018 * s, .02 * s, 5)
        B((.06, .16, .03), (.36, .12, -.01), 'Metal'); k.add(bm_tube([V(p) * s for p in ((.36, .19, -.02), (.20, .13, -.16))], .012 * s, 8), 'Metal', M)          # pitch horn + link
        k.add(bm_tube([V(p) * s for p in ((.30, .185, -.10), (.26, .165, -.128))], .020 * s, 8), 'DarkMetal', M); k.add(bm_tube([V(p) * s for p in ((.13, -.11, .0), (.52, -.10, .0))], [.026 * s, .018 * s], 8), 'DarkMetal', M)      # link barrel, lag damper
        k.add(bm_tube([V(p) * s for p in ((.36, .19, -.03), (.36, .19, .02))], .02 * s, 8), 'DarkMetal', M)
        rotor_blade(k, M, .66 * s, R1, chord, droop, 8, -1, mat, tipmat)
def tail_rotor(k, c, R1, nb, chord, side, mat, tipmat, a0=0.0, scale=1.0):
    """Spins about X; side = +1 / -1 is the direction the hub faces."""
    M0 = T(c) @ (Matrix.Identity(4) if side > 0 else R(0, 0, PI)) @ Matrix.Diagonal((scale, scale, scale, 1)); R1, chord = R1 / scale, chord / scale
    k.add(bm_lathe([(-.13, .035), (-.02, .035), (-.02, .06), (.03, .062), (.05, .04), (.09, .03), (.10, .0)], 20), 'Metal', M0 @ R(0, PI / 2, 0))
    k.add(bm_lathe([(-.10, .035), (-.10, .075), (-.08, .08), (-.07, .035)], 20), 'DarkMetal', M0 @ R(0, PI / 2, 0))
    for i in range(nb):
        M = M0 @ R(a0 + 2 * PI * i / nb, 0, 0)
        k.add(bm_box(.05, .07, .26, .012), 'Metal', M @ T(.005, 0, .14)); k.add(bm_box(.034, .055, .10, .008), 'DarkMetal', M @ T(.005, 0, .27))
        k.bolts('Metal', [M @ V((.031, 0, z)) for z in (.10, .22)], M.to_3x3() @ V((1, 0, 0)), .014, .012); k.add(bm_tube([(-.085, .06, .02), (.0, .075, .15)], .009, 6), 'Metal', M); k.add(bm_box(.02, .09, .03, .004), 'Metal', M @ T(0, .05, .15))
        def sec(z, c_, th, dy=0): a = math.radians(9); y0 = chord * .3 + dy; u = V((-math.sin(a), -math.cos(a), 0)); n = V((math.cos(a), -math.sin(a), 0)); p = V((0, y0, z)); return (p, p + u * c_, th, n)
        k.add(bm_wing([sec(.27, chord * .45, chord * .18, -.25 * chord), sec(.34, chord, chord * .12)] + [sec(z, chord, chord * .11) for z in lin(.42, R1 - .10, 4)], 5, .02), mat, M)
        k.add(bm_wing([sec(R1 - .10, chord * 1.01, chord * .112), sec(R1 - .02, chord * .95, chord * .09, -.01), sec(R1, chord * .7, chord * .03, -.03)], 5, .02), tipmat, M)

# ================================================================== police helicopter
HP = dict(
    zb=curve([(-4.45, .99), (-4.42, .88), (-4.30, .76), (-4.05, .63), (-3.7, .56), (-3.0, .53), (-1.6, .55), (-.9, .72), (-.2, 1.08), (.4, 1.42), (.9, 1.60), (4.25, 1.84)]),
    zt=curve([(-4.45, 1.03), (-4.42, 1.17), (-4.30, 1.38), (-4.0, 1.69), (-3.6, 1.94), (-3.2, 2.08), (-2.8, 2.14), (-2.2, 2.16), (-1.2, 2.13), (0, 2.06), (.9, 2.0), (4.25, 2.10)]),
    hw=curve([(-4.45, .03), (-4.42, .25), (-4.30, .48), (-4.0, .71), (-3.6, .84), (-3.1, .90), (-2.4, .91), (-1.6, .87), (-.9, .74), (-.2, .52), (.4, .32), (.9, .225), (4.25, .135)]),
    zc=curve([(-4.45, 1.0), (-4.0, .99), (-3.0, 1.08), (-1.6, 1.15), (-.6, 1.36), (.4, 1.70), (.9, 1.80), (4.25, 1.97)]),
    n=curve([(-4.45, 2.0), (-3.6, 2.3), (-2.5, 2.75), (-1, 2.5), (.5, 2.0), (4.25, 2.0)]))
HP_WIN = {  # side-view outlines (y, z)
    'wind': rpoly([(-4.8, 1.05), (-3.74, 1.09), (-3.35, 1.86), (-3.24, 1.99), (-3.24, 2.4), (-4.8, 2.4)], [0, .10, .25, .05, 0, 0]),
    'chin': rpoly([(-4.8, .93), (-3.90, .95), (-3.80, .72), (-3.92, .40), (-4.8, .40)], [0, .06, .06, .05, 0]),
    'door1': rpoly([(-3.62, 1.13), (-3.22, 1.89), (-3.06, 2.01), (-2.47, 2.03), (-2.43, 1.13)], [.06, .2, .12, .09, .07]),
    'door2': rpoly([(-2.31, 1.13), (-2.33, 2.03), (-1.80, 2.0), (-1.52, 1.70), (-1.46, 1.13)], [.07, .09, .16, .16, .07])}
def hp_ring(y, N=40): return superring(y, HP['hw'](y), HP['zb'](y), HP['zt'](y), HP['zc'](y), HP['n'](y), N)

def hp_fuselage(k):
    ys = [-4.45 + 1.25 * (i / 15)**2.1 for i in range(16)] + lin(-3.06, .90, 23) + lin(1.3, 4.25, 8)
    end = hp_ring(4.25); c = V((0, 0, 1.97)); caps = [[V((p.x * f, y, c.z + (p.z - c.z) * f)) for p in end] for y, f in ((4.295, .9), (4.325, .7), (4.34, .4))]
    skin = bm_rings([hp_ring(y) for y in ys] + caps)
    bvh = BVHTree.FromBMesh(skin)
    cut = [prism_bm(HP_WIN['wind'], .04, 1.4, 'X'), prism_bm(HP_WIN['chin'], .12, .50, 'X'), prism_bm(HP_WIN['door1'], .35, 1.4, 'X'), prism_bm(HP_WIN['door2'], .35, 1.4, 'X'),
           prism_bm(rpoly([(.13, -3.06), (.56, -3.02), (.56, -2.52), (.13, -2.52)], .06), 1.75, 2.6, 'Z')]
    cut += [mirror_bm(c) for c in cut]
    for g in glaze(skin, cut): k.add(g)
    paint = skin.copy()
    def blue(y): return 1.005 + .055 * (y + 4.45) if y < -1.2 else 1.184 + .36 * (y + 1.2)       # lower colour line, sweeping up over the boom
    planes = [((0, -4.45, 1.005), (0, -.055, 1)), ((0, -1.2, 1.184), (0, -.36, 1)), ((0, -4.45, .965), (0, -.055, 1)), ((0, -1.2, 1.144), (0, -.36, 1)), ((0, -4.45, 1.03), (0, -.055, 1)), ((0, -1.2, 1.209), (0, -.36, 1))]
    split_paint(paint, planes, lambda c, f: 'Paint2' if c.z < blue(c.y) - .04 or blue(c.y) < c.z < blue(c.y) + .025 else 'Paint')
    shell = new_obj('shell', paint)
    cav = obj_of(offset_bm(skin, -.034), 'Interior'); boolean(cav, obj_of(place_box((1.9, 2.86, 1.42), (0, -2.83, 1.365)), 'Interior'), 'INTERSECT')
    boolean(shell, cav)
    for c in cut: boolean(shell, obj_of(c, 'Trim'))
    k.add(ob_bm(shell))
    return bvh, skin

def place_box(size, pos, bevel=0): b = bm_box(*size, bevel); b.transform(T(pos)); return b

def bm_wing(secs, m=8, te=.02):
    """Skin airfoil sections (leading edge, trailing edge, thickness, thickness direction)."""
    rings = []
    for le, tr, th, n in secs:
        le, tr, n = V(le), V(tr), V(n).normalized(); ts = [(1 - math.cos(PI * i / m)) / 2 for i in range(m + 1)]
        y = [th * max(5 * (.2969 * math.sqrt(t) - .126 * t - .3516 * t * t + .2843 * t**3 - .1015 * t**4), te * t * .5) for t in ts]
        rings.append([le.lerp(tr, t) + n * h for t, h in zip(ts, y)] + [le.lerp(tr, t) - n * h for t, h in reversed(list(zip(ts, y))[1:])])
    return bm_rings(rings)
HPC = dict(hw=curve([(-2.62, .05), (-2.58, .16), (-2.4, .30), (-2.1, .41), (-1.5, .48), (-.6, .47), (.2, .37), (.7, .26), (.98, .19), (1.02, .12)]),
           zt=curve([(-2.62, 2.15), (-2.58, 2.19), (-2.4, 2.31), (-2.1, 2.45), (-1.6, 2.60), (-1.0, 2.66), (-.3, 2.60), (.3, 2.44), (.8, 2.20), (1.02, 2.04)]))
def hp_cowl(k, skin):
    ys = [-2.62, -2.6, -2.56, -2.5, -2.4, -2.28] + lin(-2.1, .75, 19) + [.88, .95, .99, 1.02]
    bm = bm_rings([superring(y, HPC['hw'](y), 1.80, HPC['zt'](y), 1.95, 2.7, 36) for y in ys]); cb = BVHTree.FromBMesh(bm)
    split_paint(bm, [((0, 0, 2.43), (0, -.13, 1)), ((0, 0, 2.40), (0, -.13, 1))], lambda c, f: 'Paint2' if 2.40 < c.z - .13 * c.y < 2.43 else 'Paint')
    ob = new_obj('cowl', bm)
    intake = rpoly([(-1.98, 2.17), (-1.86, 2.36), (-1.42, 2.40), (-1.42, 2.17)], .04); vent = rpoly([(-.35, 2.18), (-.35, 2.36), (.05, 2.30), (.08, 2.18)], .03)
    for poly, x0 in ((intake, .33), (vent, .35)):
        c = prism_bm(poly, x0, .7, 'X'); boolean(ob, obj_of(mirror_bm(c), 'DarkMetal')); boolean(ob, obj_of(c, 'DarkMetal'))
    boolean(ob, obj_of(skin, 'Chrome')); k.add(ob_bm(ob, ['Chrome']))
    def span(poly, z):
        ys = [lerp(a[0], b[0], (z - a[1]) / (b[1] - a[1])) for a, b in zip(poly, poly[1:] + poly[:1]) if (a[1] - z) * (b[1] - z) < 0]; return (min(ys), max(ys)) if len(ys) > 1 else None
    for poly, dz, n, x in ((intake, .032, 7, .385), (vent, .030, 6, .385)):                              # intake / oil-cooler louvres
        y0, y1 = min(p[0] for p in poly), max(p[0] for p in poly); z0 = min(p[1] for p in poly)
        for i in range(n):
            s = span(poly, z0 + .018 + i * dz)
            if s and s[1] - s[0] > .1: k.box('Trim', (.03, s[1] - s[0] - .03, .006), (x, (s[0] + s[1]) / 2, z0 + .018 + i * dz), 0, (0, .5, 0), sym=True)
        k.seam('Trim', [ray(cb, (3, y, z), (-1, 0, 0)) for y, z in outline(poly, .04)], .014, .003, sym=True)
    for y in (-1.30, -.45, .35):                                                                         # cowl panel joints, latches, rivets
        hits = [ray(cb, (2 * math.cos(a), y, 2.0 + 2 * math.sin(a)), (-math.cos(a), 0, -math.sin(a))) for a in lin(math.radians(5), math.radians(175), 44)]
        k.seam('Trim', hits, .007, .0045)
        k.rivets('Metal', hits[1:-1], .008, .004, False, (0, .03, 0))
    for y in (-1.15, -.6, .15): 
        p, n = ray(cb, (3, y, 2.10), (-1, 0, 0)); k.box('Metal', (.012, .05, .03), p, .003, None, True, 1)
    hits = [ray(cb, (3, y, 2.13), (-1, 0, 0)) for y in lin(-2.2, .8, 40)]; k.seam('Trim', hits, .007, .0045, sym=True)
    # exhaust stack
    M = T(0, .36, 2.33) @ R(math.radians(-72), 0, 0)
    k.lathe('DarkMetal', [(-.12, .15), (.10, .135), (.34, .13), (.36, .127), (.36, .112), (.30, .112), (-.10, .10), (-.10, 0)], M, 24)
    k.torus('Metal', .137, .010, M @ T(0, 0, .10), 24, 6); k.lathe('Metal', [(-.02, .175), (.015, .17), (.015, .13)], M, 24)
    # mast fairing, swashplate (fixed part), control rods
    k.lathe('Paint', [(2.52, .30), (2.62, .25), (2.70, .19), (2.75, .165), (2.755, .11)], T(0, -1.05, 0), 28)
    k.lathe('Metal', [(2.74, .10), (2.80, .095), (2.80, .15), (2.835, .15), (2.835, .06)], T(0, -1.05, 0), 24)
    for a in (40, 160, 280):
        c, s = math.cos(math.radians(a)), math.sin(math.radians(a)); k.cyl('Metal', (.13 * c, -1.05 + .13 * s, 2.62), (.145 * c, -1.05 + .145 * s, 2.81), .013, seg=8); k.sphere('DarkMetal', .022, (.145 * c, -1.05 + .145 * s, 2.81), u=8, v=6)
    return cb
def hp_tail(k, bvh):
    # vertical fin, ventral fin with tail guard
    k.add(bm_wing([((0, 3.62, 2.02), (0, 4.34, 2.02), .115, (1, 0, 0)), ((0, 3.80, 2.16), (0, 4.42, 2.14), .10, (1, 0, 0)), ((0, 4.36, 2.96), (0, 4.82, 2.98), .07, (1, 0, 0)), ((0, 4.42, 3.02), (0, 4.82, 3.03), .03, (1, 0, 0))], 10), 'Paint2')
    k.add(bm_wing([((0, 3.70, 1.96), (0, 4.30, 1.96), .10, (1, 0, 0)), ((0, 4.06, 1.24), (0, 4.46, 1.24), .07, (1, 0, 0)), ((0, 4.12, 1.20), (0, 4.46, 1.19), .03, (1, 0, 0))], 10), 'Paint2')
    k.seam('Trim', [(V((.0555, y, z)), V((1, 0, 0))) for y, z in ((4.12, 2.2), (4.60, 2.95))], .006, 0); k.box('Trim', (.012, .30, .012), (0, 4.62, 3.035), .003)
    k.tube('Metal', [(0, 4.10, 1.22), (0, 4.22, 1.10), (0, 4.45, 1.06), (0, 4.72, 1.10)], .016, 8); k.sphere('Metal', .022, (0, 4.72, 1.10), u=8, v=6)
    # stabiliser with end plates
    k.add(bm_wing([((0, 2.78, 1.99), (0, 3.22, 1.99), .055, (0, 0, 1)), ((1.06, 2.80, 1.99), (1.06, 3.20, 1.99), .048, (0, 0, 1))], 8), 'Paint', None, True)
    k.add(bm_wing([((1.07, 2.98, 1.62), (1.07, 3.30, 1.62), .035, (1, 0, 0)), ((1.07, 2.74, 1.95), (1.07, 3.26, 1.95), .045, (1, 0, 0)), ((1.07, 2.78, 2.10), (1.07, 3.30, 2.10), .045, (1, 0, 0)), ((1.07, 3.06, 2.46), (1.07, 3.40, 2.46), .03, (1, 0, 0))], 8), 'Paint2', None, True)
    k.box('Paint', (.40, .50, .10), (0, 3.0, 1.985), .03); k.box('Metal', (.02, .5, .012), (.20, 3.0, 2.02), 0, None, True)
    for x in (.35, .62, .88): k.seam('Trim', [(V((x, y, 2.018)), V((0, 0, 1))) for y in (2.86, 3.18)], .005, .001, True)
    k.sphere('NavRed', .03, (1.10, 3.0, 2.0), (.6, 1.4, .8), 10, 8); k.sphere('NavGreen', .03, (-1.10, 3.0, 2.0), (.6, 1.4, .8), 10, 8); k.sphere('Lens', .032, (0, 4.83, 2.99), (.7, 1, 1), 10, 8)
    # tail boom: drive shaft cover, frames, rivets, antenna, gearbox on the left
    k.add(bm_rings([[V((x, y, HP['zt'](y) - .03 + z)) for x, z in ((.075, 0), (.07, .06), (.045, .085), (-.045, .085), (-.07, .06), (-.075, 0))] for y in lin(1.0, 4.0, 4)]), 'Paint2')
    for y in (1.15, 1.8, 2.45, 3.45):
        hits = [ray(bvh, (2 * math.cos(a), y, HP['zc'](y) + 2 * math.sin(a)), (-math.cos(a), 0, -math.sin(a))) for a in lin(0, 2 * PI, 33)]
        k.seam('Trim', hits, .006, .002); k.rivets('Metal', hits[:-1:2], .007, .004, False, (0, .022, 0))
    k.lathe('Paint2', [(-.06, .0), (-.06, .11), (.02, .13), (.10, .125), (.16, .09), (.22, .075), (.22, 0)], T(0, 4.10, 2.02) @ R(0, PI / 2, 0), 24)
    k.lathe('Metal', [(.215, .075), (.235, .075), (.235, .05), (.27, .045), (.27, .0)], T(0, 4.10, 2.02) @ R(0, PI / 2, 0), 20)
    k.bolts('Metal', [V((.222, 4.10 + .062 * math.cos(a), 2.02 + .062 * math.sin(a))) for a in lin(0, 2 * PI, 9)[:-1]], (1, 0, 0), .008, .008)
    k.tube('Trim', [(0, 1.5, 2.06), (0, 1.52, 2.35)], [.012, .004], 6); k.prism('Trim', [(1.55, 1.64), (1.75, 1.64), (1.72, 1.46), (1.64, 1.46)], -.01, .01, 'X', .004)

HP_D1 = rpoly([(-3.73, 1.0), (-3.29, 1.93), (-3.08, 2.09), (-2.41, 2.10), (-2.375, .70), (-3.42, .72)], [.05, .25, .15, .08, .10, .25])
HP_D2 = rpoly([(-2.355, .70), (-2.39, 2.10), (-1.76, 2.06), (-1.45, 1.73), (-1.39, 1.10), (-1.50, .72)], [.10, .08, .2, .2, .2, .12])
def hp_skids(k):
    k.tube('DarkMetal', [(1.06, -.42, .05), (1.06, -.55, .05), (1.06, -3.62, .05), (1.06, -3.85, .07), (1.06, -4.02, .13), (1.06, -4.13, .23), (1.06, -4.17, .33)], .045, 12, True)
    for y in (-3.3, -2.2, -1.1): k.box('Metal', (.07, .34, .012), (1.06, y, .006), .003, None, True, 1)
    for y in (-3.05, -1.30):
        zt = HP['zb'](y); k.tube('Paint', [(x, y, z) for x, z in ((1.06, .07), (1.03, .18), (.95, .32), (.80, .43), (.60, .492), (.35, zt - .035), (0, zt - .03), (-.35, zt - .035), (-.60, .492), (-.80, .43), (-.95, .32), (-1.03, .18), (-1.06, .07))], .036, 10)
        k.cyl('DarkMetal', (1.06, y - .09, .055), (1.06, y + .09, .055), .058, seg=12, sym=True); k.cyl('DarkMetal', (1.055, y, .07), (1.035, y, .17), .046, .040, 10, True)
        k.box('Paint2', (.14, .13, .11), (.44, y, zt - .025), .03, None, True); k.bolts('Metal', [(1.06 + .05, y + d, .075) for d in (-.06, .06)], (.6, 0, .8), .012, .012, 6, True)
    k.box('Trim', (.13, 1.10, .022), (1.02, -2.62, .315), .006, None, True)                                                             # boarding step
    for y in (-3.02, -2.12): k.cyl('DarkMetal', (1.02, y, .31), (.90 if y < -3 else 1.06, y, .33 if y < -3 else .08), .016, seg=8, sym=True)
    for i in range(6): k.box('DarkMetal', (.115, .02, .006), (1.02, -3.08 + i * .18, .328), 0, None, True)
    k.cyl('DarkMetal', (1.06, -1.75, .12), (1.06, -1.75, .05), .02, seg=8, sym=True); k.tube('DarkMetal', [(1.10, -1.62, .05), (1.10, -1.62, .13), (1.10, -1.88, .13), (1.10, -1.88, .05)], .012, 6, True)
def hp_sensors(k):
    """Searchlight (x=+.24) and camera ball (x=-.26) under the nose. Returns the lens centre and beam direction."""
    d = V((0, -1, -.32)).normalized(); c = V((.24, -3.52, .34)); M = T(c) @ align(d)
    k.lathe('DarkMetal', [(-.17, 0), (-.17, .05), (-.14, .085), (-.08, .115), (-.02, .128), (.13, .128), (.135, .134), (.165, .134), (.165, .118), (.10, .112), (.05, .0)], M, 24)
    k.lathe('Reflector', [(.145, .117), (.10, .10), (.05, .06), (.03, 0)], M, 20); k.lathe('Headlight', [(.035, 0), (.04, .03), (.07, .035), (.10, .0)][::-1], M, 12); k.lathe('Lens', [(.152, .118), (.158, .07), (.160, 0)], M, 20)
    for i in range(4): k.torus('DarkMetal', .122 - .006 * i, .006, M @ T(0, 0, -.02 - .03 * i), 18, 4)
    k.tube('Metal', [c + V((.145, 0, 0)), c + V((.15, .01, .06)), c + V((.13, .02, .145)), c + V((0, .02, .165)), c + V((-.13, .02, .145)), c + V((-.15, .01, .06)), c + V((-.145, 0, 0))], .016, 8)
    k.cyl('DarkMetal', c + V((0, .02, .15)), c + V((0, .02, .25)), .05, .075, 16); k.cyl('Metal', c + V((.12, 0, 0)), c + V((.17, 0, 0)), .03, seg=12); k.cyl('Metal', c - V((.12, 0, 0)), c - V((.17, 0, 0)), .03, seg=12)
    k.tube('Trim', [c + V((.02, .14, -.02)), c + V((.03, .22, .06)), c + V((.04, .20, .22))], .012, 6)
    b = V((-.26, -3.50, .36)); k.sphere('Paint', .145, b, (1, 1, 1), 18, 12); k.lathe('Paint2', [(.06, .10), (.10, .135), (.15, .14), (.20, .12), (.26, .12)], T(b), 24); k.torus('Trim', .147, .006, T(b) @ R(0, PI / 2, 0), 28, 5)
    for x, r, z in ((-.055, .045, .02), (.05, .032, .04), (.045, .022, -.045)):
        dv = V((x, -.125, z)).normalized(); p = b + dv * .128; k.cyl('DarkMetal', p, p + dv * .024, r + .008, seg=16); k.cyl('Lens', p + dv * .02, p + dv * .026, r, seg=16)
    k.box('Paint2', (.80, .44, .06), (0, -3.50, .585), .025); return c + d * .17, d
def hp_details(k, bvh, cb):
    X = lambda y, z: ray(bvh, (3, y, z), (-1, 0, 0))
    for n, w in (('door1', .022), ('door2', .022)): k.seam('Trim', [X(y, z) for y, z in outline(HP_WIN[n], .05)], w, .003, True)
    for poly in (HP_D1, HP_D2): k.seam('Trim', [X(y, z) for y, z in outline(poly, .04)], .009, .004, True)
    w = [(-3.95, 1.075), (-3.74, 1.09)] + [p for p in HP_WIN['wind'] if 1.09 < p[1] < 1.97]
    k.seam('Trim', [X(y, z) for y, z in w], .020, .002, True)
    k.seam('Trim', [ray(bvh, (3 * math.sin(a), -3.4 - 3 * math.cos(a), 1.062), (-math.sin(a), math.cos(a), 0)) for a in lin(math.radians(4), math.radians(62), 22)], .018, .002, True)
    k.seam('Trim', [ray(bvh, (.04, -3.0 - 4 * math.cos(a), 1.05 + 4 * math.sin(a)), (0, math.cos(a), -math.sin(a))) for a in lin(0, math.radians(88), 26)], .016, .002, True)
    for pts in ([(-.13, -3.06), (-.56, -3.02), (-.56, -2.52), (-.13, -2.52)],): k.seam('Trim', [ray(bvh, (x, y, 4), (0, 0, -1)) for x, y in outline(rpoly(pts, .06), .05)], .016, .002, True)
    def lug(p, n, sz, mat='Metal', ang=0): k.add(bm_box(*sz, .005), mat, T(p) @ align(n) @ R(0, 0, ang), False)
    for s in (1, -1):
        for y, z in ((-2.52, 1.02), (-1.62, 1.02)):                                                                                          # door handles
            p, n = X(y, z); p = V((p.x * s, p.y, p.z)); n = V((n.x * s, n.y, n.z)); lug(p, n, (.17, .06, .008), 'Trim'); k.box('Chrome', (.02, .13, .022), p + n * .016, .006)
        for y, z in ((-3.58, 1.0), (-3.40, .80), (-2.36, .86), (-2.36, 1.10)):                                                                # hinges
            p, n = X(y, z); p = V((p.x * s, p.y, p.z)); n = V((n.x * s, n.y, n.z)); k.box('Metal', (.02, .06, .035), p + n * .006, .006)
        for y in (-2.9, -1.9):
            p, n = X(y, 1.05 + .12); k.box('Trim', (.012, .05, .03), V((p.x * s, p.y, p.z)) + V((n.x * s, n.y, n.z)) * .004, .003, None, False, 1)
    p, n = X(-1.18, 1.36); p = V((-p.x, p.y, p.z)); n = V((-n.x, n.y, n.z)); k.add(bm_cyl(.075, .072, .012, 20, True, .003), 'Metal', T(p) @ align(n)); k.add(bm_box(.10, .018, .012, .004), 'Trim', T(p + n * .014) @ align(n))      # fuel cap
    for y0, y1, z0, z1 in ((-1.22, -.62, 1.16, 1.50), (-.52, -.10, 1.42, 1.66)):                                                              # baggage + avionics hatches
        hits = [X(y, z) for y, z in outline(rpoly([(y0, z0), (y0, z1), (y1, z1 + .03), (y1, z0 + .10)], .05), .05)]; k.seam('Trim', hits, .008, .002, True)
        p, n = X((y0 + y1) / 2, z0 + .05); k.add(bm_box(.04, .07, .008, .003), 'Metal', T(p) @ align(n), True)
    for y in (-1.31, -.55, .15, .62):                                                                                                         # frame rivet rows
        pts = [ray(bvh, (3 * math.cos(a), y, HP['zc'](y) + 3 * math.sin(a)), (-math.cos(a), 0, -math.sin(a))) for a in lin(-1.2, .9, 17)]
        k.rivets('Metal', pts, .0065, .0035, True)
    # nose: pitot tubes, landing light, wiper, wire cutters, belly antennas, beacon
    for s in (1, -1): k.tube('Metal', [(s * .17, -4.34, .80), (s * .17, -4.42, .745), (s * .17, -4.62, .74)], [.012, .012, .007], 8)
    p, n = ray(bvh, (0, -8, .84), (0, 1, 0)); M = T(p) @ align(n); k.lathe('Metal', [(.0, .085), (.014, .08), (.014, .068), (.0, .066)], M, 20); k.lathe('Reflector', [(.004, .068), (-.02, .04), (-.02, 0)], M, 16); k.lathe('Headlight', [(.006, .03), (.010, .02), (.012, 0)], M, 12); k.lathe('Lens', [(.008, .07), (.014, .04), (.016, 0)], M, 16)
    for s in (1, -1):
        a0, _ = ray(bvh, (s * .16, -8, 1.13), (0, 1, 0)); hits = [ray(bvh, (s * lerp(.16, .30, t), -3 - 4 * math.cos(a), 1.05 + 4 * math.sin(a)), (0, math.cos(a), -math.sin(a))) for t, a in zip(lin(0, 1, 8), lin(.10, .62, 8))]
        k.tube('Trim', [p + n * .022 for p, n in hits if p], .008, 6); k.seam('Trim', hits, .012, .012); k.cyl('Trim', a0, a0 + V((0, -.03, .01)), .022, seg=10)
    p, n = ray(bvh, (0, -3.15, 6), (0, 0, -1)); k.prism('DarkMetal', [(-3.27, 2.05), (-2.98, 2.10), (-3.03, 2.27), (-3.07, 2.28)], -.012, .012, 'X', .003)
    k.prism('DarkMetal', [(-3.9, .60), (-3.62, .56), (-3.80, .22), (-3.84, .22)], -.012, .012, 'X', .003)
    k.prism('Trim', [(-2.4, .54), (-2.15, .54), (-2.18, .30), (-2.28, .30)], -.012, .012, 'X', .004); k.tube('Trim', [(.25, -1.9, .56), (.25, -1.86, .36), (.25, -1.2, .33)], .009, 6); k.tube('Trim', [(-.25, -1.75, .56), (-.25, -1.6, .28)], [.012, .004], 6)
    k.lathe('Trim', [(0, .06), (.03, .058), (.03, 0)], T(0, -1.0, .70) @ R(PI, 0, 0), 16); k.lathe('NavRed', [(.02, .045), (.06, .042), (.085, .025), (.09, 0)], T(0, -1.0, .70) @ R(PI, 0, 0), 16)
    k.lathe('NavRed', [(0, .04), (.04, .036), (.06, .02), (.065, 0)], T(0, .75, 2.19), 14)
    for x, y in ((.55, -2.9), (.55, -1.5), (-.55, -2.9), (-.55, -1.5)): k.torus('Metal', .03, .007, T(x, y, HP['zb'](y) + .03) @ R(PI / 2, 0, 0), 14, 5)

def text_on(k, mat, txt, size, bvh, pos, side, shear=.12, bold=.012, off=.0035):
    """Lettering projected on a surface. side: 'L' (+X), 'R' (-X), 'B' (belly, read from below, top of letters forward). pos = centre in (y, z) or (x, y)."""
    c = bpy.data.curves.new('txt', 'FONT'); c.body = txt; c.size = size; c.align_x = 'CENTER'; c.align_y = 'CENTER'; c.offset = bold; c.resolution_u = 3; c.shear = shear
    ob = bpy.data.objects.new('txt', c); bpy.context.scene.collection.objects.link(ob); dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    bm = bmesh.new(); bm.from_mesh(me); bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)
    if side in 'LRB':
        h = max(v.co.y for v in bm.verts)
        for z in lin(-h, h, 7): bmesh.ops.bisect_plane(bm, geom=list(bm.verts) + list(bm.edges) + list(bm.faces), plane_co=(0, z, 0), plane_no=(0, 1, 0), dist=1e-5)
    for v in bm.verts:
        x, y = v.co.x, v.co.y
        o, d = {'L': ((4, pos[0] + x, pos[1] + y), (-1, 0, 0)), 'R': ((-4, pos[0] - x, pos[1] + y), (1, 0, 0)), 'B': ((pos[0] + x, pos[1] - y, -1), (0, 0, 1))}[side]
        p, n = ray(bvh, o, d); v.co = p + n * off if p is not None else V(o)
    dirv = {'L': V((1, 0, 0)), 'R': V((-1, 0, 0)), 'B': V((0, 0, -1))}[side]; bm.normal_update()
    for f in bm.faces:
        if f.normal.dot(dirv) < 0: f.normal_flip()
    k.add(bm, mat)
def seat(k, x, y, z, w=.46, mat='Interior', belt='Trim', head=True, rake=.22, legs=.0):
    """Seat with the hip point at (x, y, z)."""
    k.box(mat, (w, .48, .10), (x, y - .10, z - .10), .035); k.box(mat, (w, .10, .60), (x, y + .20, z + .22), .035, (-rake, 0, 0))
    for s in (1, -1): k.box(mat, (.06, .42, .12), (x + s * (w / 2 - .02), y - .10, z - .07), .02); k.box(mat, (.06, .12, .52), (x + s * (w / 2 - .02), y + .17, z + .22), .02, (-rake, 0, 0))
    if head: k.box(mat, (.26, .08, .17), (x, y + .30, z + .62), .03, (-rake, 0, 0))
    for s in (1, -1): k.box(belt, (.045, .012, .56), (x + s * .10, y + .135, z + .23), .0, (-rake, 0, 0)); k.box(belt, (.20, .012, .045), (x + s * .10, y + .06, z - .03), .0, (-.4, 0, 0))
    k.box('Metal', (.05, .02, .05), (x, y + .02, z - .02), .004)
    if legs: k.box('DarkMetal', (w * .8, .36, legs), (x, y - .08, z - .15 - legs / 2), .01)
def hp_interior(k):
    fl = .657
    k.box('Trim', (1.16, 2.0, .02), (0, -2.50, fl + .006)); k.box('DarkMetal', (1.30, .52, .16), (0, -1.72, fl + .09), .02)
    for x in (.42, -.42): seat(k, x, -2.76, 1.06, .46, 'Interior', 'Trim', True, .18, .24)
    for x in (.46, 0, -.46): seat(k, x, -1.72, 1.02, .42, 'Interior', 'Trim', True, .12, 0)
    # instrument panel, glareshield, centre pedestal
    k.hull('Interior', [(x, y, z) for x in (.46, -.46) for y, z in ((-3.80, .82), (-3.80, 1.04), (-3.62, 1.17), (-3.44, 1.17), (-3.46, .86))], .03)
    k.hull('Trim', [(x, y, z) for x in (.50, -.50) for y, z in ((-3.84, 1.075), (-3.60, 1.195), (-3.36, 1.20), (-3.36, 1.185), (-3.60, 1.17))], .006)
    for x, w in ((.30, .17), (.10, .17), (-.11, .17), (-.31, .17)): k.box('Trim', (w, .012, .20), (x, -3.452, 1.03), .006, (.06, 0, 0)); k.box('Glass', (w - .03, .006, .17), (x, -3.444, 1.03), .0, (.06, 0, 0))
    for i in range(4): k.cyl('Metal', (-.06 + i * .04, -3.45, .89), (-.06 + i * .04, -3.435, .89), .011, seg=8)
    k.hull('Interior', [(x, y, z) for x in (.13, -.13) for y, z in ((-3.50, fl), (-3.46, .95), (-3.05, .86), (-2.98, fl))], .02)
    k.box('Trim', (.20, .34, .012), (0, -3.25, .912), .004, (.21, 0, 0))
    for i in range(5):
        for j in range(3): k.box('Metal', (.03, .025, .012), (-.06 + j * .06, -3.37 + i * .06, .942 - i * .0125), .0, (.21, 0, 0))
    for x in (.42, -.42):                                                              # cyclic, collective, pedals
        k.tube('Trim', [(x, -3.02, fl), (x, -3.06, .86), (x, -2.99, 1.02), (x, -3.0, 1.16)], [.016, .014, .014, .022], 8); k.box('Trim', (.05, .05, .05), (x, -3.005, 1.18), .012)
        k.tube('Trim', [(x + .27, -2.62, .82), (x + .27, -3.0, .95)], [.014, .022], 8); k.box('Trim', (.07, .07, .05), (x + .27, -3.03, .965), .012)
        for s in (1, -1): k.box('Metal', (.09, .02, .13), (x + s * .10, -3.80, fl + .15), .006, (.35, 0, 0)); k.cyl('Trim', (x + s * .10, -3.80, fl + .10), (x + s * .10, -3.64, fl), .012, seg=6)
    k.box('Interior', (.34, .50, .05), (0, -2.60, 2.075), .02); [k.box('Trim', (.05, .07, .012), (-.08 + .08 * i, -2.66 + .12 * j, 2.047)) for i in range(3) for j in range(3)]      # overhead panel
    for x in (.42, -.42): k.torus('Trim', .10, .014, T(x, -2.43, 1.80) @ R(PI / 2, 0, 0), 14, 6, PI)                        # headsets hung on the seats
    k.box('DarkMetal', (.26, .16, .34), (.0, -1.50, 1.60), .02); k.box('Metal', (.10, .10, .28), (.62, -1.50, .83), .04)        # radio rack, extinguisher

def build_heli_police():
    reset('police'); k = Kit(); (bvh, skin) = hp_fuselage(k); cb = hp_cowl(k, skin); hp_tail(k, bvh)
    hp_skids(k); spot, sdir = hp_sensors(k); hp_details(k, bvh, cb)
    hp_interior(k)
    for s in 'LR': text_on(k, 'Paint', 'POLICE', .25, bvh, (1.95, (HP['zb'](1.95) + HP['zt'](1.95)) / 2 - .005), s)
    text_on(k, 'Paint', 'POLICE', .42, bvh, (0, -2.45), 'B', 0)
    body = finish(k, 'Body'); dy = -(-4.45 + 4.862) / 2                                          # middle of the fuselage on Y = 0
    body.data.transform(T(0, dy, 0))
    mk = Kit(); main_rotor(mk, (0, -1.05, 3.06), 5.2, 4, .26, .20, 'DarkMetal', 'Paint', 1.0, math.radians(38)); mrot = finish(mk, 'MainRotor', (0, -1.05, 3.06))
    tk = Kit(); tail_rotor(tk, (.40, 4.10, 2.02), .84, 2, .15, 1, 'DarkMetal', 'Paint', math.radians(25)); trot = finish(tk, 'TailRotor', (.40, 4.10, 2.02))
    es = [empty('Spot', spot, None, (math.atan2(.32, 1), 0, 0)), empty('GunL', (1.0, -1.95, 1.22)), empty('GunR', (-1.0, -1.95, 1.22)), empty('Seat', (-.42, -2.76, 1.06)), empty('Exhaust', (0, .36 + .36 * math.sin(math.radians(72)), 2.33 + .36 * math.cos(math.radians(72))), None, None)]
    for o in [mrot, trot] + es: o.location.y += dy
    bpy.context.view_layer.update(); objs = [body, mrot, trot] + es
    report('heli_police', objs); export_fbx(os.path.join(OUT, 'heli_police.fbx'), objs); stage(); fit = [body]
    for s, a, e in (('front', -.75, .16), ('rear', 2.4, .22), ('side', -PI / 2, .05)): shot('heli_police', s, fit, a, e)
    shot('heli_police', 'nose', fit, -.45, .10, (0, -3.2, 1.3), 6.5); shot('heli_police', 'hub', fit, -1.2, .30, (0, -1.0, 2.5), 4.5); shot('heli_police', 'cabin', fit, 1.45, .12, (0, -2.6, 1.3), 5.2); shot('heli_police', 'low', fit, -.6, -.12, (0, -2.4, 1.0), 6.0); shot('heli_police', 'tail', fit, 2.0, .15, (0, 3.6, 2.0), 5.0); shot('heli_police', 'under', fit, -.7, -.6)
BUILD['heli_police'] = build_heli_police

# ================================================================== main battle tank
TK = dict(tx=1.40, tw=.58, wheels=lin(-2.34, 2.34, 7), rw=.32, wz=.40, idler=(-3.16, .74, .29), sprocket=(3.17, .76, .31), zl=.055)
def hull2d(pts):
    pts = sorted(set(pts)); cr = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    def half(ps):
        h = []
        for p in ps:
            while len(h) > 1 and cr(h[-2], h[-1], p) <= 0: h.pop()
            h.append(p)
        return h
    a, b = half(pts), half(pts[::-1]); return a[:-1] + b[:-1]
def track_path():
    """Closed belt (y, z) of the link centre line around idler, road wheels and sprocket, with a slight sag on the top run."""
    cs = [(TK['wheels'][0], TK['wz'], TK['rw'] + .025), (TK['wheels'][-1], TK['wz'], TK['rw'] + .025), (*TK['idler'][:2], TK['idler'][2] + .025), (*TK['sprocket'][:2], TK['sprocket'][2] + .025)]
    poly = hull2d([(y + r * math.cos(a), z + r * math.sin(a)) for y, z, r in cs for a in [2 * PI * i / 72 for i in range(72)]])
    pts = outline([(p[0], p[1]) for p in poly], .02); out = []
    for p in pts[:-1]:
        z = p[1]
        if z > 1.0 and -3.0 < p[0] < 3.0: z -= .022 * abs(math.sin((p[0] + 3.0) / 6.0 * PI * 3))
        out.append(V((p[0], z)))
    return out + [out[0]]
def build_track(side, n=85):
    """One continuous link track; UV.x = link number (1.0 per link, along the direction of travel), UV.y = 0..1 across."""
    path = track_path(); seglen = [(path[i + 1] - path[i]).length for i in range(len(path) - 1)]; L = sum(seglen); pitch = L / n; cum = [0]
    for s in seglen: cum.append(cum[-1] + s)
    def at(d):
        d %= L; i = max(j for j in range(len(cum) - 1) if cum[j] <= d); return path[i].lerp(path[i + 1], (d - cum[i]) / max(seglen[i], 1e-9))
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap'); x0 = side * TK['tx']; w = TK['tw']
    area = sum(path[i].x * path[i + 1].y - path[i + 1].x * path[i].y for i in range(len(path) - 1)); sgn = 1 if area > 0 else -1
    def block(li, mat, O, t, nn, a, b, x, sx, h0, h1, ta=1.0, skip=()):
        """Box in link space: along a..b (fractions of pitch), across x +- sx/2, height h0..h1 outward; ta tapers the outer face."""
        vs = []
        for h, f in ((h0, 1.0), (h1, ta)):
            m = (a + b) / 2
            for aa, xx in ((a, -.5), (b, -.5), (b, .5), (a, .5)):
                p = O + t * ((m + (aa - m) * f) * pitch) + nn * h; vs.append(bm.verts.new((x0 + x + xx * sx * f, p.x, p.y)))
        fs = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]; cen = sum((v.co for v in vs), V((0, 0, 0))) / 8
        for i, q in enumerate(fs):
            if i in skip: continue
            f = bm.faces.new([vs[j] for j in q]); f.material_index = MI(mat); f.normal_update()
            if f.normal.dot(f.calc_center_median() - cen) < 0: f.normal_flip()
            for l in f.loops: l[uvl].uv = (li + a + (b - a) * (1 if vs.index(l.vert) % 4 in (1, 2) else 0), (l.vert.co.x - x0) / w + .5)
    for i in range(n):
        p0, p1 = at(i * pitch), at((i + 1) * pitch); t = (p1 - p0).normalized(); nn = V((t.y, -t.x)) * sgn; O = p0
        block(i, 'DarkMetal', O, t, nn, .10, .90, 0, w - .06, -.022, .018)
        for x in (-.135, .135): block(i, 'Rubber', O, t, nn, .20, .80, x, .225, .016, .048, .86, (0,))
        block(i, 'DarkMetal', O, t, nn, .46, .54, 0, w - .09, .016, .056, .9, (0,))                                                  # grouser bar
        for x in (-w / 2 + .02, w / 2 - .02): block(i, 'Metal', O, t, nn, -.20, .20, x, .045, -.026, .026, .9, (0,))                      # end connectors
        block(i, 'Metal', O, t, nn, .30, .70, 0, .055, -.022, -.105, .45, (0,))                                                    # guide horn
        block(i, 'DarkMetal', O, t, nn, -.12, .12, 0, w - .12, -.012, .012, 1, (2, 3, 4, 5))                                     # pin between links
    k = Kit(); k.add(bm); return k, L, pitch
def tank_wheel(k, y, z, r, w, x, kind='road', seg=22):
    """Wheel with its axle along X, outer face towards the side of x; mirrored."""
    M = T(x, y, z) @ R(0, PI / 2, 0); h = w / 2
    if kind == 'road':
        k.lathe('Rubber', [(h * .62, r - .055), (h * .64, r - .010), (h * .54, r), (-h * .54, r), (-h * .62, r - .055)], M, 18, False, True)
        k.lathe('Paint', [(h * .62, r - .055), (h * .62, r - .085), (h * .30, r - .10), (h * .18, r * .52), (h * .62, r * .34), (h * .72, r * .28), (h * .80, r * .14), (h * .80, 0)], M, 18, False, True)
        k.lathe('Rubber', [(h * .62 - .2, r - .06), (h * .6 - .2, r), (-h * .6 - .2, r), (-h * .62 - .2, r - .06)], M, 12, False, True); k.lathe('Paint2', [(h * .62 - .2, r - .06), (h * .3 - .2, 0)], M, 10, False, True); k.lathe('Paint2', [(-h * .62, 0), (-h * .62, r - .055)], M, 10, False, True)
        for rr, hh, nb in ((.43, .40, 7),): k.rivets('Metal', [(M @ V((r * rr * math.cos(a), r * rr * math.sin(a), h * hh)), V((1, 0, 0))) for a in lin(0, 2 * PI, nb + 1)[:-1]], .018, .020, True)
    else:
        for o in ((h, -h) if kind == 'sprocket' else (h,)):
            prof = [(o - .03, r * .30), (o - .03, r - .035), (o + .03, r - .035), (o + .03, r * .72), (o + .012, r * .66), (o + .012, r * .32)]
            k.lathe('DarkMetal' if kind == 'sprocket' else 'Paint', prof, M, 18, True, True)
            if kind == 'sprocket':
                for i in range(11):
                    a = 2 * PI * i / 11; k.add(bm_hull([(r - .045, -.035, o - .022), (r - .045, .035, o - .022), (r + .05, -.012, o - .022), (r + .05, .012, o - .022), (r - .045, -.035, o + .022), (r - .045, .035, o + .022), (r + .05, -.012, o + .022), (r + .05, .012, o + .022)]), 'Metal', M @ R(0, 0, a), True)
        k.lathe('Paint', [(-h, r * .34), (h * .9, r * .34), (h + .04, r * .30), (h + .06, r * .22), (h + .07, 0)], M, 20, False, True)
        k.bolts('Metal', [M @ V((r * .5 * math.cos(a), r * .5 * math.sin(a), h + .012)) for a in lin(0, 2 * PI, 11)[:-1]], (1, 0, 0), .016, .016, 5, True)
def slats(k, mat, x0, x1, y0, y1, z, n, along='X', t=.012, h=.03, tilt=.5, sym=False):
    """Louvre bars filling a rectangle on a deck."""
    for i in range(n):
        f = (i + .5) / n
        if along == 'X': k.box(mat, (x1 - x0, (y1 - y0) / n * .55, t), ((x0 + x1) / 2, lerp(y0, y1, f), z), 0, (tilt, 0, 0), sym)
        else: k.box(mat, ((x1 - x0) / n * .55, y1 - y0, t), (lerp(x0, x1, f), (y0 + y1) / 2, z), 0, (0, tilt, 0), sym)
def grab(k, mat, a, b, up, h=.05, r=.008, sym=False):
    a, b, up = V(a), V(b), V(up); k.tube(mat, [a, a + up * h, b + up * h, b], r, 6, sym)
def lamp(k, p, d, r=.07, depth=.10, mat='DarkMetal', glass='Headlight', sym=False):
    M = T(p) @ align(d)
    k.lathe(mat, [(-depth, 0), (-depth, r * .7), (-depth * .5, r), (.012, r * 1.06), (.012, r * .9), (-.01, r * .86)], M, 12, False, sym)
    k.lathe('Reflector', [(-.01, r * .87), (-depth * .4, r * .5), (-depth * .45, 0)], M, 12, False, sym); k.lathe(glass, [(-depth * .4, r * .25), (-depth * .25, r * .2), (-depth * .22, 0)], M, 8, False, sym); k.lathe('Lens', [(.0, r * .9), (.012, r * .5), (.016, 0)], M, 12, False, sym)
def tank_hull(k):
    # armoured tub between the tracks, upper hull over them
    k.prism('Paint', [(-3.75, .92), (-3.70, 1.0), (-3.30, 1.08), (3.55, 1.2), (3.66, .82), (3.42, .44), (-3.18, .44), (-3.70, .83)], -1.07, 1.07, 'X', .015)
    up = [(-3.42, 1.01), (-3.36, 1.07), (-1.80, 1.39), (1.45, 1.41), (1.62, 1.48), (3.60, 1.50), (3.69, 1.43), (3.69, 1.16), (-2.6, 1.16), (-2.85, 1.10)]
    k.prism('Paint', up, -1.70, 1.70, 'X', .02); bvh_bm = prism_bm(up, -1.70, 1.70, 'X'); bvh = BVHTree.FromBMesh(bvh_bm); bvh_bm.free()
    k.add(bm_box(2.1, 2.2, .03, .008), 'Paint', T(0, -2.62, 1.235) @ R(math.radians(11.6), 0, 0))                                   # applique glacis plate
    G = lambda x, y, h=0: V((x, y, 1.07 + (y + 3.36) / 1.56 * .32 + .03 + h)); gn = V((0, -.2, .98)).normalized()
    k.bolts('Paint2', [G(x, y, .004) for x in (-.95, -.48, .48, .95) for y in (-3.6, -2.95, -2.3, -1.68) if not (abs(x) < .6 and y > -2.2)], gn, .028, .014)
    for x in (-.33, .33): k.seam('Trim', [(G(x, y, .012), gn) for y in (-3.6, -2.2)], .012, 0)
    # driver's hatch with periscopes
    k.lathe('Paint', [(0, .34), (.05, .34), (.075, .30), (.085, .0)], T(0, -1.62, 1.385), 24); k.cyl('Metal', (.26, -1.34, 1.43), (-.26, -1.34, 1.43), .028, seg=10); k.box('Paint2', (.10, .16, .05), (.24, -1.40, 1.43), .01, None, True)
    for x, a in ((0, 0), (.24, -.5), (-.24, .5)): k.box('Paint2', (.19, .11, .10), (x, -1.97 + abs(x) * .35, 1.41), .015, (0, 0, a)); k.box('Glass', (.15, .012, .055), (x + math.sin(a) * .058, -1.97 + abs(x) * .35 - math.cos(a) * .058, 1.42), 0, (0, 0, a))
    grab(k, 'Metal', (-.08, -1.66, 1.47), (.08, -1.66, 1.47), (0, 0, 1), .04)
    # headlight clusters with guards, tow hooks, tow cable, spare track links
    for s in (1, -1):
        for x, r, gl in ((1.22, .085, 'Headlight'), (1.42, .065, 'Headlight'), (1.555, .035, 'Signal')): lamp(k, (s * x, -3.16, 1.235), (0, -1, .05), r, .13, 'Paint2', gl)
        k.box('Paint2', (.52, .16, .03), (s * 1.38, -3.10, 1.13), .008)
        for x in (1.10, 1.32, 1.64): k.tube('Paint2', [(s * x, -3.28, 1.10), (s * x, -3.30, 1.36), (s * x, -2.98, 1.38), (s * x, -2.86, 1.16)], .013, 6)
        k.tube('Paint2', [(s * 1.10, -3.30, 1.36), (s * 1.64, -3.30, 1.36)], .013, 6); k.tube('Paint2', [(s * 1.10, -2.98, 1.38), (s * 1.64, -2.98, 1.38)], .013, 6)
        k.hull('Paint2', [(s * x, y, z) for x in (.66, .78) for y, z in ((-3.66, .66), (-3.58, .84), (-3.86, .80), (-3.84, .70))], .012); k.torus('Metal', .07, .022, T(s * .72, -3.86, .70) @ R(0, PI / 2, 0), 12, 6)
        k.hull('Paint', [(s * x, y, z) for x in (1.09, 1.72) for y, z in ((-2.75, 1.10), (-2.75, 1.05), (-3.40, 1.06), (-3.40, 1.01), (-3.66, .96), (-3.62, .92))], .012)        # front mudguard
        k.hull('Paint', [(s * x, y, z) for x in (1.09, 1.72) for y, z in ((-3.66, .96), (-3.62, .92), (-3.80, .80), (-3.765, .79))], .008); k.box('Rubber', (.60, .022, .26), (s * 1.405, -3.80, .68), .006, (.06, 0, 0))
        k.hull('Paint', [(s * x, y, z) for x in (1.09, 1.72) for y, z in ((3.3, 1.20), (3.3, 1.15), (3.66, 1.18), (3.66, 1.13), (3.82, 1.02), (3.79, 1.0))], .008); k.box('Rubber', (.60, .022, .42), (s * 1.405, 3.815, .80), .006, (-.05, 0, 0))
        k.bolts('Metal', [(s * x, -3.815, .775) for x in (1.2, 1.4, 1.6)], (0, -1, .2), .016, .012); k.bolts('Metal', [(s * x, 3.83, .96) for x in (1.2, 1.4, 1.6)], (0, 1, .2), .016, .012)
    for i in range(5):
        x = -.62 + i * .31; k.box('DarkMetal', (.27, .14, .05), G(x, -3.42, .03), .01, (.2, 0, 0)); k.box('Rubber', (.10, .10, .03), G(x - .065, -3.42, .062), .008, (.2, 0, 0)); k.box('Rubber', (.10, .10, .03), G(x + .065, -3.42, .062), .008, (.2, 0, 0))
    k.box('Paint2', (1.60, .03, .02), G(0, -3.33, .06), .004, (.2, 0, 0)); k.box('Paint2', (1.60, .03, .02), G(0, -3.51, .06), .004, (.2, 0, 0))
    cab = [V((-.98, 2.5, 1.53)), V((-1.36, 2.2, 1.50)), V((-1.40, 1.2, 1.44)), V((-1.40, -.6, 1.43)), V((-1.40, -1.6, 1.42)), V((-1.15, -2.2, 1.36)), V((-.95, -2.9, 1.23)), V((-.86, -3.3, 1.13))]; k.tube('DarkMetal', cab, .018, 6); k.torus('DarkMetal', .07, .02, T(-.84, -3.40, 1.10) @ R(.2, 0, .3), 14, 6)
    for p in cab[2:6]: k.box('Paint2', (.10, .05, .03), p + V((0, 0, .012)), .006)
    # side skirts: thick front modules, thin rear panels with rubber strips
    edges = [-3.18, -2.36, -1.54, -.72, .10, .92, 1.74, 2.56, 3.18]
    for i in range(8):
        y0, y1 = edges[i] + .006, edges[i + 1] - .006; th = .085 if i < 3 else .035; zb = .56 if 0 < i < 7 else .66
        k.hull('Paint', [(x, y, z) for x in (1.755 - th, 1.755) for y, z in ((y0, zb + (.12 if i == 0 else 0)), (y0, 1.28), (y1, 1.28), (y1, zb + (.16 if i == 7 else 0)))], .010, True)
        if 0 < i < 7: k.box('Rubber', (.018, y1 - y0 - .01, .12), (1.735, (y0 + y1) / 2, zb - .045), .004, None, True)
        k.bolts('Paint2', [(1.753, y, z) for y in (y0 + .07, y1 - .07) for z in (zb + .24, 1.20)], (1, 0, 0), .022, .014, 5, True)
        k.box('Paint2', (.022, .09, .05), (1.765, (y0 + y1) / 2, 1.275), .006, None, True)
        if i < 3: k.box('Paint2', (.012, y1 - y0 - .16, .012), (1.757, (y0 + y1) / 2, .95), .003, None, True); grab(k, 'Metal', (1.755, (y0 + y1) / 2 - .09, 1.10), (1.755, (y0 + y1) / 2 + .09, 1.10), (1, 0, 0), .035, .008, True)
    k.hull('Paint', [(x, y, z) for x in (1.60, 1.752) for y, z in ((-3.18, 1.30), (3.6, 1.30), (3.6, 1.24), (-3.18, 1.24))], .01, True)
    return bvh
def tank_deck(k):
    # engine deck: access panels, louvred grilles, fans, filler caps, lifting eyes
    z = 1.505
    for x0, x1, y0, y1 in ((-.62, .62, 1.72, 2.30), (-1.02, 1.02, 2.40, 3.55)): k.box('Paint', (x1 - x0, y1 - y0, .025), ((x0 + x1) / 2, (y0 + y1) / 2, z), .008)
    for x0, x1, y0, y1, n in ((.72, 1.50, 1.74, 2.28, 9), (.10, .94, 2.50, 3.42, 14)):
        k.box('DarkMetal', (x1 - x0, y1 - y0, .02), ((x0 + x1) / 2, (y0 + y1) / 2, z + .012), 0, None, True)
        slats(k, 'Paint2', x0 + .02, x1 - .02, y0 + .02, y1 - .02, z + .034, n, 'X', .008, .03, .5, True)
        for a, b, w, h in (((x0 + x1) / 2, y0, x1 - x0 + .06, .03), ((x0 + x1) / 2, y1, x1 - x0 + .06, .03)): k.box('Paint', (w, h, .05), (a, b, z + .026), .006, None, True)
        for a in (x0, x1): k.box('Paint', (.03, y1 - y0, .05), (a, (y0 + y1) / 2, z + .026), .006, None, True)
        k.box('Paint', (.02, y1 - y0, .045), ((x0 + x1) / 2, (y0 + y1) / 2, z + .028), .004, None, True)
    for x in (1.28,):
        k.torus('Paint', .27, .028, T(x, 2.98, z + .015), 20, 5, sym=True); k.cyl('DarkMetal', (x, 2.98, z - .01), (x, 2.98, z + .012), .26, seg=20, sym=True)
        for i in range(6): k.add(bm_box(.50, .022, .02), 'Paint2', T(x, 2.98, z + .03) @ R(0, 0, PI * i / 6), True)
        k.cyl('Paint2', (x, 2.98, z), (x, 2.98, z + .045), .06, seg=12, sym=True)
    for x, y in ((-.95, 1.60), (.95, 1.60), (-1.55, 2.40), (1.55, 2.40), (-1.58, 3.5), (1.58, 3.5)): k.torus('Paint2', .045, .014, T(x, y, z + (.0 if y > 1.7 else -.03)) @ R(0, PI / 2, 0), 9, 4)
    for x, y in ((-.42, 1.85), (.42, 1.85), (0, 2.16)): k.cyl('Paint2', (x, y, z), (x, y, z + .035), .075, .068, 12); k.box('Metal', (.11, .016, .014), (x, y, z + .045), .004)
    for x in (-.5, .5): grab(k, 'Metal', (x - .09, 2.03, z + .012), (x + .09, 2.03, z + .012), (0, 0, 1), .04)
    k.bolts('Paint2', [(x, y, z + .012) for x in (-.98, .0, .98) for y in (2.44, 3.50)] + [(x, y, z + .012) for x in (-.58, .58) for y in (1.76, 2.26)], (0, 0, 1), .02, .012)
    # rear plate: exhaust grilles, lamps, hooks, phone box, travel lock, jerry cans, spare road wheel
    for s in (1, -1):
        k.box('DarkMetal', (.62, .05, .24), (s * .62, 3.675, 1.28), 0)
        for i in range(6): k.box('Paint2', (.60, .05, .012), (s * .62, 3.705, 1.19 + i * .036), 0, (-.6, 0, 0))
        k.box('Paint', (.68, .07, .03), (s * .62, 3.70, 1.41), .006); k.box('Paint', (.68, .07, .03), (s * .62, 3.70, 1.155), .006)
        for x in (.30, .94): k.box('Paint', (.03, .07, .27), (s * x, 3.70, 1.28), .006)
        k.box('Paint2', (.22, .07, .12), (s * 1.42, 3.71, 1.31), .012); k.cyl('Taillight', (s * 1.47, 3.74, 1.31), (s * 1.47, 3.765, 1.31), .04, seg=14); k.cyl('Signal', (s * 1.37, 3.74, 1.31), (s * 1.37, 3.765, 1.31), .03, seg=14); k.cyl('Paint2', (s * 1.47, 3.72, 1.31), (s * 1.47, 3.758, 1.31), .05, seg=14)
        k.hull('Paint2', [(s * x, y, zz) for x in (.66, .80) for y, zz in ((3.52, .60), (3.60, .80), (3.80, .74), (3.78, .62))], .012); k.torus('Metal', .075, .022, T(s * .73, 3.80, .64) @ R(0, PI / 2, 0), 12, 6)
        k.box('Rubber', (.5, .03, .06), (s * .62, 3.60, .95), .01)
    k.box('Paint2', (.26, .10, .22), (1.14, 3.73, 1.02), .015); k.box('Metal', (.10, .02, .03), (1.14, 3.785, 1.03), .004); k.box('Paint2', (.30, .16, .10), (0, 3.70, .95), .02); k.cyl('Metal', (0, 3.70, .95), (0, 3.86, .95), .05, seg=14); k.torus('Metal', .07, .02, T(0, 3.90, .95) @ R(0, PI / 2, 0), 16, 6)
    for s in (1, -1): k.tube('Paint2', [(s * .30, 3.45, 1.52), (s * .10, 3.45, 1.74)], .03, 8)
    k.torus('Paint2', .12, .03, T(0, 3.45, 1.80) @ R(PI / 2, 0, 0), 16, 6, PI, PI)
    # sponson stowage: tool boxes, jack, shovel, axe, sledge, fuel cans, fire-extinguisher pulls
    for y0, y1 in ((-1.15, -.35), (-.30, .55), (.60, 1.40)): k.box('Paint', (.26, y1 - y0, .16), (1.555, (y0 + y1) / 2, 1.485), .015, None, True); k.box('Paint2', (.275, .03, .165), (1.555, y0 + .16, 1.487), 0, None, True); k.box('Paint2', (.275, .03, .165), (1.555, y1 - .16, 1.487), 0, None, True); k.box('Metal', (.012, .05, .06), (1.69, (y0 + y1) / 2, 1.50), .004, None, True)
    k.cyl('Interior', (1.68, 1.75, 1.36), (1.68, 2.75, 1.36), .016, seg=8); k.box('DarkMetal', (.02, .28, .20), (1.69, 2.90, 1.36), .008); k.cyl('Interior', (-1.70, 1.7, 1.38), (-1.70, 2.6, 1.38), .016, seg=8); k.box('DarkMetal', (.04, .14, .16), (-1.70, 2.62, 1.36), .01)
    for y in (2.0, 2.5): k.box('Paint2', (.04, .04, .07), (1.69, y, 1.36), .004, None, True)
    for x in (-1.36, -1.18): 
        k.box('Camo1', (.15, .34, .44), (x, 3.86, 1.33), .03); k.cyl('Camo1', (x, 3.80, 1.55), (x, 3.80, 1.585), .03, seg=10); k.tube('Camo1', [(x, 3.86, 1.55), (x, 3.88, 1.585), (x, 3.96, 1.585), (x, 3.98, 1.55)], .012, 6)
    k.box('Paint2', (.42, .40, .03), (-1.27, 3.87, 1.10), .006); k.box('Paint2', (.42, .02, .05), (-1.27, 4.04, 1.25), .004)
def heavy_mg(k, M, belt=True):
    """12.7 mm style machine gun; local frame: muzzle towards -Y, receiver at the origin. Returns the muzzle point (local)."""
    A = lambda bm, mat, p=(0, 0, 0), rot=None: k.add(bm, mat, M @ T(p) @ (R(*rot) if rot else Matrix.Identity(4)))
    A(bm_box(.085, .42, .12, .010, 1), 'DarkMetal', (0, 0, 0)); A(bm_box(.095, .16, .05, .008, 1), 'DarkMetal', (0, -.04, .075)); A(bm_box(.06, .10, .06, .008, 1), 'DarkMetal', (0, .25, 0))
    k.add(bm_tube([(0, -.20, 0), (0, -.62, 0)], .032, 10), 'DarkMetal', M); k.add(bm_tube([(0, -.6, 0), (0, -1.20, 0)], [.020, .017], 8), 'DarkMetal', M); k.add(bm_tube([(0, -1.18, 0), (0, -1.30, 0)], .027, 8), 'DarkMetal', M)
    for i in range(4): k.add(bm_torus(.034, .005, 8, 4), 'Metal', M @ T(0, -.26 - i * .085, 0) @ R(PI / 2, 0, 0))
    for s in (1, -1): k.add(bm_tube([(s * .05, .28, -.03), (s * .05, .36, -.03), (s * .05, .38, .05)], .012, 6), 'Trim', M)
    A(bm_box(.016, .016, .06, 0), 'DarkMetal', (0, -.56, .05)); A(bm_box(.03, .02, .05, 0), 'DarkMetal', (0, .13, .10)); k.add(bm_tube([(.05, .02, -.02), (.10, .02, -.02)], .012, 6), 'Metal', M)
    if belt: A(bm_box(.16, .30, .20, .012, 1), 'Camo2', (.15, .0, -.07)); [A(bm_box(.05, .014, .06, 0), 'Metal', (.055 + .014 * i, -.02, .05 + .008 * (i % 2))) for i in range(4)]
    return V((0, -1.31, 0))
def periscope(k, p, yaw, w=.17, h=.10, sym=False):
    M = T(p) @ R(0, 0, yaw); k.add(bm_hull([(x, y, z) for x in (-w / 2, w / 2) for y, z in ((-.06, 0), (.06, 0), (.06, h * .8), (-.05, h), (-.06, h * .9))], .008, 1), 'Paint2', M, sym); k.add(bm_box(w * .8, .008, h * .5), 'Glass', M @ T(0, -.062, h * .55), sym)
def tank_turret(k):
    k.cyl('Paint2', (0, .2, 1.39), (0, .2, 1.50), 1.10, 1.06, 32)
    k.hull('Paint', [(s * x, y, z) for s in (1, -1) for x, y, z in ((.40, -1.35, 1.55), (1.28, -.45, 1.49), (1.28, 1.25, 1.49), (1.10, 2.28, 1.66), (.38, -1.05, 2.20), (1.06, -.35, 2.27), (1.10, 1.25, 2.27), (1.00, 2.32, 2.24))], .02)
    k.hull('Paint', [(.37, -2.08, 1.90), (.37, -2.08, 1.80), (1.02, -1.60, 1.90), (1.02, -1.60, 1.80), (.37, -.98, 2.265), (1.16, -.46, 2.265), (.37, -1.25, 1.50), (1.30, -.62, 1.50), (1.44, -.50, 1.86), (1.42, -.50, 1.93), (1.30, -.46, 1.50)], .018, True)      # wedge cheeks
    for i in range(3):
        y0, y1 = -.44 + i * .62, .16 + i * .62; k.hull('Paint', [(x, y, z) for y in (y0, y1) for x, z in ((1.22, 1.50), (1.40, 1.52), (1.50, 1.88), (1.46, 1.94), (1.14, 2.262), (1.06, 2.25))], .014, True)
        k.bolts('Paint2', [(1.447, y, 1.69) for y in (y0 + .08, y1 - .08)], (.963, 0, -.268), .022, .014, 5, True); k.bolts('Paint2', [(1.303, y, 2.103) for y in (y0 + .08, y1 - .08)], (.71, 0, .70), .022, .014, 5, True)
    A, B, C = V((.37, -2.08, 1.90)), V((1.02, -1.60, 1.90)), V((.37, -.98, 2.265)); n = (B - A).cross(C - A).normalized(); n = n if n.z > 0 else -n
    P = lambda u, v: A + (B - A) * u + (C - A) * v + n * .003
    for a, b in (((.08, .10), (.08, .86)), ((.08, .10), (.86, .10)), ((.08, .86), (.60, .86))): k.seam('Paint2', [(P(*a), n), (P(*b), n)], .014, .002, True)
    k.bolts('Paint2', [P(u, v) for u, v in ((.16, .18), (.80, .18), (.16, .78), (.52, .78))], n, .024, .014, 6, True)
    M = T(P(.45, .48)) @ align(n); k.torus('Paint2', .05, .014, M @ R(0, PI / 2, .6), 10, 4, PI * 2, 0, True)
    # bustle: stowage boxes on the sides, ammunition blow-out panels on the roof
    for y0, y1 in ((1.46, 1.92), (1.96, 2.42)): k.hull('Paint', [(x, y, z) for y in (y0, y1) for x, z in ((1.05, 1.66), (1.34 - (y - 1.46) * .06, 1.68), (1.34 - (y - 1.46) * .06, 2.16), (1.05, 2.2))], .016, True); k.box('Metal', (.012, .05, .07), (1.335 - (y0 - 1.3) * .06, (y0 + y1) / 2, 2.08), .004, None, True); k.box('Paint2', (.012, y1 - y0 - .08, .012), (1.33 - (y0 - 1.3) * .06, (y0 + y1) / 2, 2.02), 0, None, True)
    for x in (-.52, .52): k.box('Paint', (.86, .84, .03), (x, 1.82, 2.268), .01, (-.028, 0, 0)); k.bolts('Paint2', [(x + a, 1.82 + b, 2.284 - b * .028) for a in (-.37, 0, .37) for b in (-.36, .36)], (0, 0, 1), .02, .012)
    # cargo basket behind the bustle
    for z in (1.72, 1.95, 2.18): k.tube('Paint2', [(-1.02, 2.30, z), (-1.06, 2.92, z), (1.06, 2.92, z), (1.02, 2.30, z)], .016, 6)
    for x in (-1.06, -.64, -.21, .21, .64, 1.06): k.tube('Paint2', [(x, 2.92, 1.70), (x, 2.92, 2.19)], .013, 6)
    for x in (-.85, -.43, 0, .43, .85): k.box('Paint2', (.05, .66, .012), (x, 2.60, 1.71), 0)
    k.box('Camo2', (.72, .46, .34), (.60, 2.60, 1.90), .09, (0, 0, .04), seg=2); k.box('Camo1', (.58, .42, .28), (-.18, 2.58, 1.87), .08, (0, 0, -.08), seg=2); k.cyl('Camo1', (-.98, 2.66, 2.02), (-.50, 2.70, 2.02), .115, seg=14, bevel=.03); k.cyl('Camo2', (.20, 2.72, 2.17), (1.0, 2.66, 2.17), .085, seg=12, bevel=.02)
    for x in (-.86, -.62, .42, .80): k.torus('Trim', (.118 if x < 0 else .088), .008, T(x, 2.665 + (.01 if x < 0 else .02), 2.02 if x < 0 else 2.17) @ R(0, PI / 2, 0), 14, 4)
    # hatches: commander (right) with periscope ring, loader (left)
    z = 2.272
    k.lathe('Paint', [(0, .46), (.07, .45), (.10, .41), (.10, .36), (.125, .34), (.14, .20), (.15, 0)], T(-.46, .42, z - .01), 20)
    for i in range(8): a = 2 * PI * i / 8 + .2; periscope(k, (-.46 + .405 * math.sin(a), .42 - .405 * math.cos(a), z + .05), a, .16, .10)
    k.box('Paint2', (.30, .10, .05), (-.46, .80, z + .12), .012); grab(k, 'Metal', (-.56, .40, z + .14), (-.36, .40, z + .14), (0, 0, 1), .04)
    k.lathe('Paint', [(0, .38), (.05, .38), (.06, .34), (.085, .33), (.095, .0)], T(.48, .48, z - .01), 24); k.box('Paint2', (.26, .10, .05), (.48, .82, z + .06), .012); grab(k, 'Metal', (.40, .46, z + .08), (.56, .46, z + .08), (0, 0, 1), .04); periscope(k, (.48, .02, z), 0, .20, .11)
    # gunner's sight housing, commander's panoramic sight, crosswind sensor, antennas, warning receivers
    k.hull('Paint', [(x, y, zz) for x in (-.98, -.46) for y, zz in ((-.62, z - .04), (-.10, z - .02), (-.12, z + .25), (-.54, z + .30), (-.62, z + .28))], .016); k.box('Trim', (.44, .02, .20), (-.72, -.622, z + .13), .006); k.box('Glass', (.22, .012, .15), (-.80, -.636, z + .135)); k.box('Glass', (.10, .012, .10), (-.60, -.636, z + .13)); k.hull('Paint2', [(x, y, zz) for x in (-1.0, -.44) for y, zz in ((-.70, z + .29), (-.50, z + .315), (-.70, z + .275), (-.50, z + .295))], 0)
    k.cyl('Paint2', (.02, -.12, z - .02), (.02, -.12, z + .12), .16, .15, 20); k.lathe('Paint', [(0, .15), (.02, .165), (.26, .165), (.30, .14), (.31, 0)], T(.02, -.12, z + .12), 20); k.box('Trim', (.20, .03, .17), (.02, -.275, z + .27), .008); k.box('Glass', (.16, .012, .13), (.02, -.293, z + .27))
    k.cyl('Paint2', (.75, 1.40, z), (.75, 1.40, z + .42), .03, .022, 10); k.cyl('DarkMetal', (.75, 1.40, z + .42), (.75, 1.40, z + .52), .035, seg=10); k.sphere('DarkMetal', .04, (.75, 1.40, z + .54), u=10, v=6)
    for x, h in ((-.92, 2.1), (.92, 1.8)): k.lathe('Paint2', [(0, .07), (.06, .07), (.08, .045), (.20, .04), (.22, .012)], T(x, 2.12, z - .02), 12); k.tube('Trim', [(x, 2.12, z + .18), (x + .02, 2.16, z + h * .6), (x + .03, 2.24, z + h)], [.012, .008, .004], 6)
    for s in (1, -1): k.box('Paint2', (.12, .12, .10), (s * 1.02, -.30, z + .03), .012); k.box('Glass', (.08, .012, .05), (s * 1.02, -.362, z + .04)); k.torus('Paint2', .06, .016, T(s * .90, -.02, z + .0) @ R(0, PI / 2, s * .5), 12, 5); k.torus('Paint2', .06, .016, T(s * .86, 1.28, z) @ R(0, PI / 2, -s * .5), 12, 5)
    for s in (1, -1):                                                                                                                         # smoke launchers
        k.box('Paint2', (.10, .62, .12), (s * 1.36, .62, 2.12), .012, (0, s * .75, 0))
        for i in range(6): y = .36 + (i % 3) * .24; b = V((s * 1.40, y, 2.15 if i < 3 else 2.28 - .02)); d = V((s * .62, -.45, .62)).normalized(); b = V((s * (1.40 if i < 3 else 1.30), y, 2.12 if i < 3 else 2.20)); k.cyl('DarkMetal', b, b + d * .22, .046, seg=10); k.add(bm_lathe([(0, .04), (.004, 0)], 10), 'Rubber', T(b + d * .221) @ align(d))
    grab(k, 'Metal', (1.44, -.30, 1.95), (1.44, -.05, 1.95), (.7, 0, .7), .05, .010, True); k.seam('Trim', [(V((x, 1.36, z + .0035)), V((0, 0, 1))) for x in (-1.0, 1.0)], .012, 0); k.bolts('Paint2', [(x, 1.30, z) for x in lin(-.9, .9, 7)], (0, 0, 1), .018, .010)
    # roof machine gun on the loader's ring
    k.torus('DarkMetal', .42, .02, T(.48, .48, z + .06), 24, 5); k.cyl('DarkMetal', (.48, .04, z + .06), (.48, .04, z + .20), .04, .03, 10); k.box('DarkMetal', (.12, .16, .08), (.48, .02, z + .23), .01)
    M = T(.48, -.02, z + .33); return M @ heavy_mg(k, M)
def tank_barrel(k):
    c = V((0, -1.10, 1.88))
    k.hull('Paint', [(s * x, y, zz) for s in (1, -1) for x, y, zz in ((.345, -1.15, 1.56), (.345, -1.15, 2.18), (.345, -1.62, 2.16), (.345, -1.70, 1.60), (.30, -1.98, 1.98), (.30, -1.98, 1.74))], .03)
    M = T(0, -1.95, 1.88) @ align((0, -1, 0))                                                                                                    # local Z = along the gun
    k.lathe('Paint', [(-.05, .20), (.05, .20), (.09, .185), (.12, .165), (.30, .150), (.95, .132), (.955, .128), (1.10, .126), (1.12, .165), (1.16, .172), (1.80, .172), (1.86, .160), (1.90, .118), (3.95, .105), (3.955, .112), (4.02, .112), (4.025, .100), (4.20, .098), (4.21, .112), (4.40, .112), (4.415, .10), (4.415, .062)], M, 22)
    k.lathe('Trim', [(4.415, .062), (4.15, .060), (4.15, 0)], M, 14)
    for d in (.62, 2.35, 2.9, 3.45): k.torus('Paint2', .142 - .0095 * d, .010, M @ T(0, 0, d), 18, 4)
    k.box('Paint2', (.05, .12, .05), (0, -1.95 - 4.30, 1.88 + .125), .008)
    k.cyl('DarkMetal', (-.24, -1.93, 1.93), (-.24, -2.06, 1.93), .03, seg=10); k.cyl('Trim', (-.24, -2.055, 1.93), (-.24, -2.062, 1.93), .018, seg=10); k.cyl('Paint2', (.22, -1.90, 1.95), (.22, -2.0, 1.95), .055, seg=14); k.cyl('Glass', (.22, -1.995, 1.95), (.22, -2.004, 1.95), .04, seg=14)
    k.bolts('Paint2', [V((.145 * math.cos(a) * 1.28, -2.01, 1.88 + .185 * math.sin(a))) for a in lin(0, 2 * PI, 9)[:-1]], (0, -1, 0), .014, .012); k.bolts('Paint2', [(x, y, 2.172) for x in (-.27, .27) for y in (-1.25, -1.5)], (0, -.04, 1), .02, .012)
    return V((0, -1.95 - 4.42, 1.88))
def build_tank():
    reset('military'); k = Kit()
    for y in TK['wheels']: tank_wheel(k, y, TK['wz'], TK['rw'], .20, TK['tx'] + .12)
    tank_wheel(k, TK['idler'][0], TK['idler'][1], TK['idler'][2], .30, TK['tx'], 'idler'); tank_wheel(k, TK['sprocket'][0], TK['sprocket'][1], TK['sprocket'][2], .34, TK['tx'], 'sprocket')
    n0 = k.tris; bvh = tank_hull(k); n1 = k.tris; tank_deck(k); n2 = k.tris; camo(k, [(-2.75, 1.1, .80, .55, .40), (-.45, 1.1, .85, -.60, -.35), (2.05, 1.1, .80, .55, .30)], zmin=.45); log('tris: wheels', n0, 'hull', n1 - n0, 'deck', n2 - n1, 'camo', k.tris - n2)
    hull = finish(k, 'Hull'); objs = [hull]
    for s, nm in ((1, 'Track_L'), (-1, 'Track_R')):
        tk, L, pitch = build_track(s); objs.append(finish(tk, nm, (0, 0, 0), 30, None, False))
    log('track length', round(L, 3), 'pitch', round(pitch, 4))
    k = Kit(); mgm = tank_turret(k); camo(k, [(-.95, 1.9, .70, -.50, -.45), (1.15, 1.9, .70, .60, .35)]); tur = finish(k, 'Turret', (0, .20, 1.48)); k = Kit(); muz = tank_barrel(k); camo(k, [(-3.35, 1.88, .75, .4, 0)]); bar = finish(k, 'Barrel', (0, -1.10, 1.88), 33, tur)
    es = [empty('Muzzle', muz, bar), empty('MGMuzzle', mgm, tur), empty('Hatch', (-.46, .42, 2.42), tur)]; objs += [tur, bar] + es
    report('tank', objs); export_fbx(os.path.join(OUT, 'tank.fbx'), objs); stage()
    for s, a, e in (('front', .75, .16), ('rear', 2.5, .3), ('side', PI / 2, .05)): shot('tank', s, objs, a, e)
    shot('tank', 'turret', objs, .7, .45, (0, 0, 2.1), 6.5); shot('tank', 'glacis', objs, .5, .25, (.5, -2.8, 1.2), 5.2); shot('tank', 'back', objs, PI - .35, .35, (0, 3.0, 1.6), 5.5); shot('tank', 'wheels', objs, 1.2, .02, (1.6, -2.2, .7), 4.2); shot('tank', 'under', objs, .7, -.6)
BUILD['tank'] = build_tank

# ================================================================== armoured 4x4 patrol truck
TR = dict(r=.50, tw=.34, track=.95, axles=(-1.62, 1.62))
TRW = {'front': rpoly([(-.80, 1.46), (-.555, 2.03), (.10, 2.03), (.10, 1.46)], .05), 'rear': rpoly([(.36, 1.46), (.36, 2.03), (.86, 2.03), (.98, 1.46)], .05), 'ws': rpoly([(.07, 1.53), (.07, 2.06), (.72, 2.06), (.86, 1.53)], .05), 'back': rpoly([(-.36, 1.80), (-.36, 2.06), (.36, 2.06), (.36, 1.80)], .04)}
def sym_pts(pts): return [(s * x, y, z) for s in (1, -1) for x, y, z in pts]
def tr_arch_cutters(dr=.11, x0=.74):
    out = []
    for y in TR['axles']:
        for s in (1, -1):
            b = bm_cyl(TR['r'] + dr, TR['r'] + dr, .6, 28); b.transform(T(s * x0 if s > 0 else -x0 - .6, y, TR['r'] + .05) @ R(0, PI / 2, 0)); out.append(b)
    return out
def tr_block(k, bm, mat='Paint', arches=True, extra=()):
    ob = obj_of(bm, mat)
    if arches:
        for c in tr_arch_cutters(): boolean(ob, obj_of(c, 'Trim'))
    for c in extra: boolean(ob, c)
    k.add(ob_bm(ob))
def truck_shell(k):
    cab_o = sym_pts([(1.02, -1.16, .66), (1.02, 1.28, .66), (1.12, -1.18, .92), (1.12, 1.28, .92), (1.12, -1.18, 1.36), (1.12, 1.28, 1.36), (1.06, -1.16, 1.44), (.90, -.66, 2.22), (.91, 1.24, 2.22)])
    cab_i = sym_pts([(.94, -1.02, .74), (.94, 1.20, .74), (1.04, -1.04, .95), (1.04, 1.20, .95), (1.04, -1.04, 1.34), (1.04, 1.20, 1.34), (.98, -1.04, 1.40), (.83, -.58, 2.15), (.835, 1.16, 2.15)])
    skin = bm_hull(cab_o); bvh = BVHTree.FromBMesh(skin)
    cut = [prism_bm(TRW['front'], .5, 1.4, 'X'), prism_bm(TRW['rear'], .5, 1.4, 'X'), prism_bm(TRW['ws'], -1.5, -.45, 'Y')]
    cut += [mirror_bm(c) for c in cut] + [prism_bm(TRW['back'], 1.0, 1.5, 'Y')]
    for g in glaze(skin, cut, -.030): k.add(g)
    shell = obj_of(bm_hull(cab_o, .018, 2), 'Paint'); cav = obj_of(bm_hull(cab_i), 'Interior'); boolean(shell, cav)
    for c in cut: boolean(shell, obj_of(c, 'Trim'))
    ring = bm_cyl(.43, .43, .5, 28); ring.transform(T(0, .22, 2.0)); boolean(shell, obj_of(ring, 'DarkMetal'))                            # roof opening under the gun ring
    for c in tr_arch_cutters(): boolean(shell, obj_of(c, 'Trim'))
    k.add(ob_bm(shell))
    # engine bay + bonnet + front wings
    tr_block(k, bm_hull(sym_pts([(1.11, -2.36, 1.10), (1.12, -1.14, 1.10), (1.08, -2.46, 1.16), (1.04, -2.44, 1.24), (1.12, -1.14, 1.36), (1.06, -1.12, 1.45), (.78, -2.40, 1.30)]), .018, 2))
    tr_block(k, bm_hull(sym_pts([(.74, -2.50, .70), (.74, -1.10, .62), (.74, -2.50, 1.14), (.74, -1.10, 1.14), (1.09, -2.36, .84), (1.09, -2.44, .95), (1.10, -2.30, 1.14), (1.07, -2.46, 1.14), (.74, -2.36, .62)]), .016, 2))
    k.hull('Paint', sym_pts([(.62, -2.30, 1.315), (.66, -1.22, 1.45), (.50, -2.22, 1.36), (.54, -1.22, 1.50)]), .016)                        # bonnet bulge
    # rear body: lower tub and load box with sloped top
    tr_block(k, bm_hull(sym_pts([(.76, 1.10, .62), (.76, 2.48, .74), (.76, 1.10, 1.22), (.76, 2.60, 1.22)]), .012, 1))
    tr_block(k, bm_hull(sym_pts([(1.12, 1.24, .92), (1.12, 2.56, .92), (1.12, 1.24, 1.40), (1.12, 2.62, 1.40), (1.06, 1.24, 1.64), (1.06, 2.56, 1.64), (1.12, 2.40, .78)]), .018, 2))
    # V-hull belly
    k.hull('Paint2', sym_pts([(.98, -1.05, .68), (.98, 1.06, .68), (.30, -1.05, .46), (.30, 1.06, .46)]), .01); k.hull('Paint2', sym_pts([(.60, -2.40, .68), (.60, -1.05, .66), (.28, -2.30, .52), (.28, -1.05, .47)]), .01); k.hull('Paint2', sym_pts([(.60, 2.45, .72), (.60, 1.05, .66), (.28, 2.35, .58), (.28, 1.05, .47)]), .01)
    # wheel-arch liners (inside faces) and faceted flares
    for y in TR['axles']:
        r = TR['r'] + .108; n = 18; bm = bmesh.new(); a0, a1 = math.radians(-8), math.radians(188); zc = TR['r'] + .05
        rows = [[bm.verts.new((x, y + r * math.cos(a), zc + r * math.sin(a))) for a in lin(a0, a1, n)] for x in (.742, 1.10)]
        for i in range(n - 1):
            f = bm.faces.new((rows[0][i], rows[0][i + 1], rows[1][i + 1], rows[1][i])); f.normal_update(); c = f.calc_center_median()
            if f.normal.dot(V((0, y, zc)) - V((0, c.y, c.z))) < 0: f.normal_flip()
        k.add(bm, 'Trim', None, True); R0, R1 = TR['r'] + .105, TR['r'] + .20; oct_ = lambda rr, sq: [(y + rr * c, zc + rr * s) for c, s in ((1.0, .16), (1.0, .42), (.56, .88), (-.56, .88), (-1.0, .42), (-1.0, .16))]
        inner = [(y + R0 * math.cos(a), zc + R0 * math.sin(a)) for a in lin(math.radians(11), math.radians(169), 13)]; outer = oct_(R1, 1)
        k.prism('Paint2', outer + inner[::-1], 1.085, 1.165, 'X', .008, True); k.bolts('Metal', [(1.165, y + (R0 + R1) / 2 * .985 * math.cos(a), zc + (R0 + R1) / 2 * .97 * math.sin(a)) for a in (math.radians(d) for d in (16, 44, 90, 136, 164))], (1, 0, 0), .014, .010, 6, True)
    skin.free(); return bvh
def truck_wheel(k, M, lod=False):
    """Chunky run-flat tyre on a bead-lock rim; local Z = axle, outer face towards +Z."""
    r, w = TR['r'], TR['tw']; h = w / 2; ri = .262; seg = 18 if lod else 32
    if lod:
        k.lathe('Rubber', [(h - .02, ri), (h, ri + .10), (h - .02, r - .03), (h - .05, r - .004), (-h + .05, r - .004), (-h + .02, r - .03), (-h, ri + .10), (-h + .02, ri)], M, seg)
        k.lathe('Rim', [(h - .02, ri), (h - .07, ri - .03), (h - .06, .10), (h + .01, .08), (h + .01, 0)], M, seg); k.lathe('Rim', [(-h + .06, 0), (-h + .02, ri)], M, 12); return
    k.lathe('Rubber', [(h - .03, ri - .004), (h - .006, ri + .012), (h + .004, ri + .07), (h + .002, r - .10), (h - .012, r - .055), (h - .045, r - .022), (-h + .045, r - .022), (-h + .012, r - .055), (-h - .002, r - .10), (-h - .004, ri + .07), (-h + .006, ri + .012), (-h + .03, ri - .004)], M, seg)
    n = 18
    for i in range(n):                                                                                                         # shoulder lugs and centre chevrons
        for s in (1, -1):
            a = 2 * PI * (i + (.5 if s < 0 else 0)) / n; W = .062; L = []
            for z, rr, t in ((s * (h + .006), r - .085, -.8), (s * (h - .035), r - .002, -.5), (s * .075, r, .55), (s * .06, r - .026, .55), (s * (h - .06), r - .03, -.3)):
                for d in (-1, 1): aa = a + (d * W * (.8 if abs(z) < .1 else 1) / 2 + s * t * .03) / r; L.append(V((rr * math.cos(aa), rr * math.sin(aa), z)))
            k.add(bm_hull(L), 'Rubber', M)
        a = 2 * PI * (i + .25) / n; L = [V((rr * math.cos(a + (d + tz) / r), rr * math.sin(a + (d + tz) / r), z)) for rr in (r - .026, r - .001) for z, tz in ((-.052, -.014), (.052, .014)) for d in (-.033, .033)]; k.add(bm_hull(L), 'Rubber', M)
    for rr in (ri + .105, ri + .14): k.lathe('Rubber', [(h + .001, rr - .006), (h + .008, rr), (h + .001, rr + .006)], M, 24)
    k.lathe('Rim', [(h - .03, ri - .004), (h + .004, ri + .004), (h + .012, ri - .012), (h + .008, ri - .040), (h - .02, ri - .045), (h - .03, ri - .06), (h - .075, ri - .075), (h - .075, .155), (h - .045, .145), (h - .045, .0)], M, seg)
    k.bolts('Metal', [M @ V(((ri - .024) * math.cos(a), (ri - .024) * math.sin(a), h + .010)) for a in lin(0, 2 * PI, 17)[:-1]], M.to_3x3() @ V((0, 0, 1)), .010, .010)
    for i in range(8): a = 2 * PI * i / 8; k.cyl('Trim', M @ V((.205 * math.cos(a), .205 * math.sin(a), h - .0755)), M @ V((.205 * math.cos(a), .205 * math.sin(a), h - .073)), .024, seg=8, caps=True)
    k.bolts('Metal', [M @ V((.115 * math.cos(a), .115 * math.sin(a), h - .046)) for a in lin(0, 2 * PI, 9)[:-1]], M.to_3x3() @ V((0, 0, 1)), .014, .018)
    k.lathe('Paint2', [(h - .05, .088), (h + .0, .086), (h + .03, .07), (h + .035, .03), (h + .035, 0)], M, 16); k.bolts('DarkMetal', [M @ V((.056 * math.cos(a), .056 * math.sin(a), h + .024)) for a in lin(0, 2 * PI, 7)[:-1]], M.to_3x3() @ V((0, 0, 1)), .008, .010)
    k.lathe('Rim', [(-h + .05, 0), (-h + .05, .20), (-h + .02, ri - .010), (-h + .012, ri + .02)], M, 32)
    k.cyl('DarkMetal', M @ V((.17, .0, h - .075)), M @ V((.19, .0, h - .03)), .008, seg=6)
def truck_chassis(k):
    for s in (1, -1): k.box('DarkMetal', (.10, 4.9, .16), (s * .40, -.02, .66), .012)
    for y in TR['axles']:
        k.cyl('DarkMetal', (-.80, y, .50), (.80, y, .50), .055, seg=12); k.sphere('DarkMetal', .16, (.10, y, .50), (1, 1.0, .95), 14, 10); k.cyl('DarkMetal', (.10, y, .50), (.10, y + (.45 if y < 0 else -.45), .54), .06, .045, 10)
        for s in (1, -1):
            k.cyl('DarkMetal', (s * .62, y, .50), (s * .80, y, .50), .13, .15, 16); k.lathe('DarkMetal', [(0, .16), (.02, .165), (.02, .05)], T(s * .735, y, .50) @ R(0, s * PI / 2, 0), 18)
            k.hull('DarkMetal', [(s * x, y + d, z) for x, d, z in ((.36, -.22, .56), (.36, .22, .56), (.74, -.07, .44), (.74, .07, .44), (.36, -.22, .51), (.36, .22, .51), (.74, -.07, .40), (.74, .07, .40))], .01)
            k.hull('DarkMetal', [(s * x, y + d, z) for x, d, z in ((.40, -.16, .80), (.40, .16, .80), (.74, -.06, .66), (.74, .06, .66), (.40, -.16, .76), (.40, .16, .76), (.74, -.06, .62), (.74, .06, .62))], .01)
            pts = [V((s * .58 + .075 * math.cos(a), y + .13 + .075 * math.sin(a), .50 + .42 * t)) for t, a in zip(lin(0, 1, 37), lin(0, 2 * PI * 4.5, 37))]; k.tube('Metal', pts, .014, 5)
            k.cyl('Paint2', (s * .60, y - .15, .46), (s * .56, y - .13, .98), .035, seg=10); k.cyl('Trim', (s * .60, y - .15, .62), (s * .57, y - .135, .90), .05, seg=10)
        k.cyl('Metal', (-.72, y + (.24 if y < 0 else -.24), .48), (.72, y + (.24 if y < 0 else -.24), .48), .022, seg=8)
    k.cyl('DarkMetal', (.10, -1.16, .54), (.05, -.30, .56), .04, seg=10); k.cyl('DarkMetal', (.10, 1.16, .54), (.05, .20, .56), .04, seg=10)
    k.tube('Metal', [(-.50, -.9, .60), (-.52, .9, .58), (-.80, 1.02, .66), (-1.02, 1.00, .72)], .04, 8); k.cyl('DarkMetal', (-.50, -.2, .59), (-.51, .5, .58), .10, seg=14, bevel=.02)
def basis(o, a, b):
    """Frame with local X=a, Y=b, Z=a x b at o."""
    a, b = V(a).normalized(), V(b).normalized(); n = a.cross(b); return T(o) @ Matrix(((a.x, b.x, n.x, 0), (a.y, b.y, n.y, 0), (a.z, b.z, n.z, 0), (0, 0, 0, 1)))
def scaled(poly, g):
    """Outline grown by about g metres (convex shapes)."""
    c = sum((V(p) for p in poly), V((0, 0))) / len(poly); return [tuple(V(p) + (V(p) - c).normalized() * g) for p in poly]
def frame(k, mat, inner, outer, d0, d1, M, sym=False):
    rg = lambda pl, d: [V((p[0], p[1], d)) for p in pl]; k.add(bm_rings([rg(outer, d0), rg(outer, d1), rg(inner, d1), rg(inner, d0), rg(outer, d0)], False, False), mat, M, sym)
SIDE_M = lambda: basis((1.12, 0, 1.36), (0, 1, 0), (-.22, 0, .86)); WS_M = lambda: basis((0, -1.16, 1.44), (1, 0, 0), (0, .50, .78))
def truck_sides(k, bvh):
    M = SIDE_M(); st = lambda poly: [(y, (z - 1.36) * 1.0322) for y, z in poly]; X = lambda y, z: ray(bvh, (4, y, z), (-1, 0, 0))
    for nm in ('front', 'rear'):
        pl = st(TRW[nm]); frame(k, 'Paint', scaled(pl, .004), scaled(pl, .052), -.01, .022, M, True); frame(k, 'Trim', scaled(pl, -.012), scaled(pl, .006), -.03, .012, M, True)
        c = [scaled(pl, .030)[i] for i in (2, 4, 7, 9, 12, 14, 17, 19)]; k.bolts('Paint2', [M @ V((a, b, .022)) for a, b in c], M.to_3x3() @ V((0, 0, 1)), .012, .008, 6, True)
    doors = [rpoly([(-.86, .72), (-.86, 1.04), (-1.05, 1.34), (-.70, 2.11), (.215, 2.11), (.215, .72)], .05), rpoly([(.265, .72), (.265, 2.11), (.93, 2.11), (1.06, 1.36), (.91, 1.08), (.87, .72)], .05)]
    for d in doors: k.seam('Trim', [X(y, z) for y, z in outline(d, .03)], .016, .007, True)
    for poly in ([(-.80, .95), (-.80, 1.06), (-.97, 1.32), (.17, 1.32), (.17, .95)], [(.31, .95), (.31, 1.32), (1.0, 1.32), (.865, 1.08), (.84, .95)]):
        k.prism('Paint', poly, 1.10, 1.152, 'X', .012, True); k.bolts('Paint2', [(1.152, y * .93 + sum(p[0] for p in poly) / len(poly) * .07, z * .90 + 1.135 * .10) for y, z in poly], (1, 0, 0), .016, .010, 6, True)
    for y, yy in ((.06, -.10), (.42, .58)):                                                                           # combat-lock handles, pull bars
        k.box('DarkMetal', (.03, .16, .10), (1.165, y, 1.22), .010, None, True); k.cyl('Metal', (1.17, y, 1.22), (1.20, y, 1.22), .022, seg=10, sym=True); k.box('Metal', (.018, .16, .03), (1.20, y + (.05 if y > .2 else -.05), 1.22), .006, None, True); grab(k, 'DarkMetal', (1.15, yy - .09, 1.06), (1.15, yy + .09, 1.06), (1, 0, 0), .05, .010, True)
    for y, zs in ((-.90, (1.12, 1.26)), (.24, (.82, 1.10)), (1.0, (1.26,)), (.89, (.85,))):
        for z in zs: p, n = X(y, z); k.cyl('DarkMetal', (p.x + .012, y, z - .05), (p.x + .012, y, z + .05), .020, seg=10, sym=True)
    for y, z in ((-.62, 2.09), (.60, 2.13)): p, n = X(y, z); grab(k, 'DarkMetal', p + V((0, -.12, 0)), p + V((0, .12, 0)), n, .05, .010, True)
    # steps, rock rails, mirrors, snorkel (right), fuel cap, shovel, side markers
    k.box('DarkMetal', (.20, 1.50, .03), (1.10, -.06, .565), .008, None, True)
    for y in (-.70, -.06, .60): k.box('DarkMetal', (.16, .05, .12), (1.06, y, .62), .008, None, True)
    for i in range(7): k.box('Metal', (.17, .03, .008), (1.10, -.66 + i * .2, .583), 0, None, True)
    k.tube('DarkMetal', [(1.08, -1.02, 1.42), (1.24, -1.08, 1.50), (1.29, -1.08, 1.60)], .016, 8, True); k.tube('DarkMetal', [(1.00, -.86, 1.92), (1.24, -1.04, 1.84), (1.29, -1.08, 1.76)], .012, 6, True)
    k.box('Trim', (.17, .07, .30), (1.29, -1.09, 1.68), .022, (0, 0, .12), True); k.box('Chrome', (.14, .006, .25), (1.284, -1.052, 1.68), 0, (0, 0, .12), True)
    k.box('Paint2', (.10, .55, .16), (-1.13, -1.42, 1.28), .02); k.hull('Trim', [(-x, y, z) for x, y, z in ((1.06, -1.30, 1.34), (1.16, -1.30, 1.34), (1.06, -1.18, 1.34), (1.16, -1.18, 1.34), (.94, -.70, 2.20), (1.04, -.70, 2.20), (.94, -.58, 2.20), (1.04, -.58, 2.20))], .012); k.box('Trim', (.16, .22, .22), (-.99, -.66, 2.28), .03); [k.box('DarkMetal', (.12, .01, .012), (-.99, -.772, 2.20 + .04 * i), 0) for i in range(4)]
    k.cyl('Paint2', (1.11, 1.42, 1.28), (1.135, 1.42, 1.28), .085, seg=18); k.box('Metal', (.02, .10, .016), (1.145, 1.42, 1.28), .004)
    k.cyl('Interior', (1.13, -2.20, 1.285), (1.13, -1.35, 1.385), .016, seg=8); k.box('DarkMetal', (.02, .24, .18), (1.135, -1.26, 1.36), .008, (-.12, 0, 0)); [k.box('Trim', (.04, .03, .06), (1.125, y, 1.285 + (y + 2.2) * .1176), .004) for y in (-2.05, -1.5)]
    for y, m in ((-2.28, 'Signal'), (2.36, 'Taillight')): k.box('Trim', (.02, .10, .06), (1.115, y, 1.22), .004, None, True); k.box(m, (.016, .08, .04), (1.124, y, 1.22), .004, None, True)
def truck_front(k, bvh):
    k.box('DarkMetal', (1.10, .03, .30), (0, -2.49, .97)); k.box('Paint', (1.22, .06, .05), (0, -2.50, 1.14), .012); k.box('Paint', (1.22, .06, .05), (0, -2.48, .80), .012)
    for x in (-.585, .585): k.box('Paint', (.05, .06, .36), (x, -2.50, .97), .012)
    for i in range(11): k.box('Paint', (.030, .045, .30), (-.50 + i * .10, -2.51, .97), .006)
    for s in (1, -1):
        k.hull('Paint2', [(s * x, y, z) for x in (.67, 1.05) for y, z in ((-2.44, .86), (-2.44, 1.12), (-2.54, .88), (-2.54, 1.10))], .014); lamp(k, (s * .80, -2.592, .99), (0, -1, 0), .085, .10, 'Trim'); lamp(k, (s * .97, -2.572, 1.035), (0, -1, 0), .045, .06, 'Trim', 'Signal'); lamp(k, (s * .97, -2.572, .94), (0, -1, 0), .040, .06, 'Trim', 'Headlight')
        k.tube('DarkMetal', [(s * .66, -2.60, .78), (s * .66, -2.67, 1.17), (s * 1.06, -2.64, 1.17), (s * 1.06, -2.53, .78)], .020, 8); k.tube('DarkMetal', [(s * .66, -2.645, 1.0), (s * 1.06, -2.60, 1.0)], .010, 6)
        k.cyl('DarkMetal', (s * .40, -2.60, .80), (s * .40, -2.66, 1.28), .026, seg=10); k.hull('Paint2', [(s * x, y, z) for x in (.50, .58) for y, z in ((-2.64, .60), (-2.64, .72), (-2.80, .62), (-2.80, .70))], .008); k.torus('Metal', .055, .016, T(s * .54, -2.80, .645) @ R(0, PI / 2, 0), 14, 6)
    for z, y in ((1.26, -2.658), (1.02, -2.63)): k.cyl('DarkMetal', (-.66, y, z), (.66, y, z), .022, seg=10)
    k.hull('Paint2', sym_pts([(1.08, -2.40, .62), (1.08, -2.40, .80), (1.02, -2.56, .64), (1.02, -2.56, .79), (.74, -2.70, .60), (.74, -2.70, .79), (.60, -2.42, .56), (.60, -2.42, .80)]), .018)
    k.box('DarkMetal', (.52, .05, .15), (0, -2.71, .70), .010); k.cyl('Metal', (-.17, -2.70, .70), (.17, -2.70, .70), .055, seg=14); k.box('Metal', (.30, .04, .09), (0, -2.735, .70), .012); k.box('Trim', (.22, .02, .035), (0, -2.758, .70), .004); k.tube('Camo2', [(0, -2.76, .70), (0, -2.80, .69), (.04, -2.82, .65)], .014, 6)
    for x in (-.95, -.30, .30, .95): k.bolts('Metal', [(x, -2.60 if abs(x) > .9 else -2.705, .70)], (0, -1, 0), .018, .014)
    # bonnet: louvres, latches, hinges, grab handle, lifting eyes
    sl = math.atan2(.22, 1.28); 
    for s in (1, -1):
        k.box('DarkMetal', (.30, .42, .012), (s * .30, -1.62, 1.452), 0, (sl * .62, 0, 0)); [k.box('Paint2', (.28, .035, .012), (s * .30, -1.80 + i * .06, 1.446 + i * .0066), 0, (.55, 0, 0)) for i in range(7)]
        k.box('Trim', (.05, .10, .03), (s * .80, -2.36, 1.315), .008, (-.5, 0, 0)); k.cyl('DarkMetal', (s * .55, -1.20, 1.50), (s * .75, -1.20, 1.475), .02, seg=8); k.torus('DarkMetal', .045, .012, T(s * .95, -2.20, 1.29) @ R(0, PI / 2, 0), 12, 5)
        k.seam('Trim', [(V((s * lerp(.83, .97, t), lerp(-2.36, -1.16, t), lerp(1.300, 1.448, t))), V((0, -.12, .99))) for t in lin(0, 1, 6)], .014, .006)
    grab(k, 'DarkMetal', (-.16, -2.30, 1.35), (.16, -2.30, 1.35), (0, -.3, 1), .05, .010)
def truck_roof(k):
    M = WS_M(); pl = [(x, (z - 1.44) / .8419) for x, z in TRW['ws']]
    frame(k, 'Paint', scaled(pl, .004), scaled(pl, .048), -.01, .022, M, True); frame(k, 'Trim', scaled(pl, -.012), scaled(pl, .006), -.03, .012, M, True)
    c = [scaled(pl, .028)[i] for i in (2, 4, 7, 9, 12, 14, 17, 19)]; k.bolts('Paint2', [M @ V((a, b, .022)) for a, b in c], M.to_3x3() @ V((0, 0, 1)), .012, .008, 6, True)
    for s in (1, -1):                                                                                                  # wipers
        P = lambda x, t, h: M @ V((s * x, t, h)); k.cyl('Trim', P(.16, .02, .0), P(.16, .02, .05), .022, seg=10); k.tube('Trim', [P(.16, .02, .045), P(.40, .20, .045), P(.50, .36, .03)], .009, 6); k.tube('Trim', [P(.30, .16, .012), P(.70, .56, .012)], .012, 6)
    M = basis((0, 1.28, 1.36), (-1, 0, 0), (0, -.04, .86)); pl = [(x, (zz - 1.36) * 1.0011) for x, zz in TRW['back']]; frame(k, 'Paint', scaled(pl, .004), scaled(pl, .045), -.01, .020, M); frame(k, 'Trim', scaled(pl, -.010), scaled(pl, .006), -.03, .012, M)
    k.bolts('Paint2', [M @ V((a, b, .020)) for a, b in [scaled(pl, .026)[i] for i in (2, 7, 12, 17)]], (0, 1, 0), .012, .008)
    z = 2.222
    k.torus('DarkMetal', .50, .035, T(0, .22, z + .012), 32, 6); k.bolts('Metal', [(.585 * math.cos(a), .22 + .585 * math.sin(a), z) for a in lin(0, 2 * PI, 17)[:-1]], (0, 0, 1), .014, .012)
    k.add(bm_lathe([(-.09, .425), (.03, .425)], 28), 'DarkMetal', T(0, .22, z), False)
    k.box('Paint', (.07, 1.55, .03), (.80, .32, z + .008), .008, None, True); k.tube('DarkMetal', [(.84, -.40, z), (.84, -.36, z + .07), (.84, 1.02, z + .07), (.84, 1.06, z)], .013, 6, True)
    for x in (.72, -.72): k.lathe('Paint2', [(0, .06), (.04, .06), (.05, .035), (.10, .032), (.11, .011)], T(x, 1.12, z), 12); k.tube('Trim', [(x, 1.12, z + .10), (x, 1.10, z + .17), (x, 1.02, z + .21), (x, .70, z + .215), (x * .995, .1, z + .17), (x * .99, -.50, z + .09)], [.011, .010, .009, .008, .006, .005], 6); k.tube('Trim', [(x * .99, -.48, z + .09), (x * .99, -.50, z)], .006, 5)
    k.box('Paint2', (.36, .30, .14), (0, 1.02, z + .075), .015); k.box('Trim', (.30, .01, .08), (0, .867, z + .075), .004); k.lathe('Trim', [(0, .09), (.05, .085), (.08, .05), (.09, 0)], T(.40, 1.06, z), 14); k.box('DarkMetal', (.16, .16, .10), (-.40, 1.06, z + .05), .012)
    for x in (-.35, 0, .35): k.box('Trim', (.12, .05, .03), (x, -.62, z + .012), .006); k.box('Signal', (.09, .02, .022), (x, -.645, z + .014), .004)
    for s in (1, -1):                                                                                                  # smoke launchers
        k.box('Paint2', (.10, .34, .08), (s * .70, -.38, z + .05), .010)
        for i in range(4): b = V((s * .71, -.50 + i * .085, z + .09)); d = V((s * (.35 + .12 * i), -.62, .50)).normalized(); k.cyl('DarkMetal', b, b + d * .17, .036, seg=8); k.add(bm_lathe([(0, .031), (.004, 0)], 8), 'Rubber', T(b + d * .171) @ align(d))
def truck_rear(k):
    # tailgate, lamps, bumper, jerry cans, spare wheel and stowage on the load box
    k.hull('Paint', sym_pts([(.78, 2.575, .95), (.78, 2.628, 1.38), (.78, 2.605, .95), (.78, 2.658, 1.38)]), .010); tl = math.atan2(.053, .43)
    k.box('Paint', (1.10, .02, .22), (0, 2.655, 1.16), .012, (-tl, 0, 0)); k.box('DarkMetal', (.22, .03, .07), (0, 2.652, 1.335), .008, (-tl, 0, 0)); k.box('Metal', (.16, .03, .02), (0, 2.675, 1.335), .006)
    for s in (1, -1):
        k.cyl('DarkMetal', (s * .60, 2.60, .95), (s * .46, 2.60, .95), .024, seg=10); k.box('DarkMetal', (.07, .025, .12), (s * .74, 2.650, 1.31), .008, (-tl, 0, 0))
        k.bolts('Paint2', [(s * x, 2.606 + (zz - .95) * .123, zz) for x in (.20, .50, .72) for zz in (1.0, 1.345)], (0, 1, -.12), .014, .010)
        k.box('Paint2', (.20, .10, .30), (s * .955, 2.60, 1.13), .014); k.box('Trim', (.16, .02, .26), (s * .955, 2.655, 1.13), .006)
        for zz, m, r in ((1.215, 'Taillight', .040), (1.125, 'Signal', .036), (1.045, 'Lens', .030)): k.lathe('Trim', [(0, r + .012), (.014, r + .010), (.014, r)], T(s * .955, 2.663, zz) @ align((0, 1, 0)), 14); k.lathe(m if m != 'Lens' else 'Reflector', [(.004, r), (.014, r * .7), (.018, 0)], T(s * .955, 2.663, zz) @ align((0, 1, 0)), 14)
        k.hull('Paint2', [(s * x, y, zz) for x in (.46, .54) for y, zz in ((2.62, .60), (2.62, .74), (2.80, .63), (2.80, .72))], .008); k.torus('Metal', .055, .016, T(s * .50, 2.80, .645) @ R(0, PI / 2, 0), 14, 6)
        k.box('Rubber', (.34, .02, .26), (s * .95, 2.30, .56), .004); k.box('Rubber', (.34, .02, .22), (s * .95, -.985, .56), .004)
        k.box('Taillight', (.10, .012, .03), (s * .78, 2.735, .72), .003)
    k.hull('Paint2', sym_pts([(1.06, 2.36, .60), (1.06, 2.58, .62), (1.06, 2.36, .76), (1.06, 2.58, .78), (.70, 2.73, .60), (.70, 2.73, .76), (.60, 2.36, .56)]), .016)
    k.box('DarkMetal', (.24, .05, .16), (0, 2.745, .68), .012); k.cyl('Metal', (0, 2.75, .68), (0, 2.86, .68), .04, seg=12); k.torus('Metal', .055, .018, T(0, 2.89, .68) @ R(0, PI / 2, 0), 14, 6); k.bolts('Metal', [(x, 2.772, zz) for x in (-.09, .09) for zz in (.63, .73)], (0, 1, 0), .014, .010)
    for x in (-.40, -.23): k.box('Camo2', (.15, .20, .40), (x, 2.79, .985), .03); k.cyl('Camo2', (x, 2.73, 1.185), (x, 2.73, 1.215), .028, seg=10); k.tube('Camo2', [(x, 2.79, 1.18), (x, 2.81, 1.215), (x, 2.86, 1.215), (x, 2.88, 1.18)], .011, 6)
    k.box('Paint2', (.38, .24, .025), (-.315, 2.79, .775), .006); k.box('Paint2', (.38, .02, .05), (-.315, 2.905, .93), .004); [k.box('Paint2', (.025, .24, .04), (x, 2.79, .93), .004) for x in (-.495, -.135)]
    z = 1.64
    k.box('Paint', (1.70, 1.10, .02), (0, 1.93, z + .006), .006); truck_wheel(k, T(0, 1.97, z + .20)); k.cyl('DarkMetal', (0, 1.97, z), (0, 1.97, z + .10), .13, seg=14)
    for a in (.6, -.6):
        k.add(bm_box(1.01, .05, .012), 'Trim', T(0, 1.97, z + .368) @ R(0, 0, a))
        for e in (.5, -.5): k.add(bm_box(.012, .05, .36), 'Trim', T(0, 1.97, z + .19) @ R(0, 0, a) @ T(e, 0, 0))
    for s in (1, -1):
        k.tube('DarkMetal', [(s * 1.0, 1.32, z), (s * 1.0, 1.32, z + .20), (s * 1.0, 2.50, z + .20), (s * 1.0, 2.50, z)], .016, 6); k.tube('DarkMetal', [(s * 1.0, 1.92, z), (s * 1.0, 1.92, z + .20)], .014, 6)
        k.cyl('Camo2' if s > 0 else 'Camo1', (s * .80, 1.42, z + .12), (s * .80, 2.36, z + .12), .115, seg=14, bevel=.03); [k.torus('Trim', .118, .008, T(s * .80, y, z + .12) @ R(PI / 2, 0, 0), 14, 4) for y in (1.60, 2.15)]
        k.torus('DarkMetal', .04, .011, T(s * .95, 2.52, z - .01) @ R(0, PI / 2, 0), 10, 4)
    k.tube('DarkMetal', [(-1.0, 2.50, z + .20), (1.0, 2.50, z + .20)], .016, 6); k.box('Camo2', (.46, .20, .19), (.36, 1.36, z + .10), .015); k.box('Camo2', (.46, .20, .19), (-.20, 1.36, z + .10), .015)
def truck_interior(k):
    fl = .742; hx, hy, hz = .48, -.26, 1.07
    k.box('Trim', (1.84, 2.1, .02), (0, .08, fl + .01)); k.hull('Interior', sym_pts([(.36, -1.0, fl), (.36, .30, fl), (.22, -1.0, 1.10), (.22, .10, 1.02)]), .02)                # transmission hump
    for x in (hx, -hx): seat(k, x, hy, hz, .50, 'Interior', 'Trim', True, .14, .16); seat(k, x, .74, hz + .02, .48, 'Interior', 'Trim', True, .08, .16)
    # dashboard, instrument binnacle, radios, steering wheel, levers, pedals
    k.hull('Interior', sym_pts([(.94, -1.0, 1.00), (.94, -1.0, 1.38), (.92, -.80, 1.36), (.92, -.72, 1.18), (.92, -.78, 1.00)]), .02); k.hull('Trim', [(hx + dx, y, z) for dx in (-.20, .20) for y, z in ((-.86, 1.36), (-.70, 1.43), (-.68, 1.40), (-.74, 1.28))], .012)
    for dx in (-.10, .02, .12): k.cyl('DarkMetal', (hx + dx, -.695, 1.345), (hx + dx, -.685, 1.35), .042, seg=14); k.cyl('Reflector', (hx + dx, -.685, 1.35), (hx + dx, -.683, 1.351), .032, seg=12)
    k.box('DarkMetal', (.40, .05, .20), (0, -.735, 1.22), .01); k.box('Glass', (.26, .01, .14), (-.02, -.705, 1.24)); [k.box('Metal', (.03, .012, .022), (-.15 + i * .06, -.705, 1.145), 0) for i in range(6)]
    for i in range(3): k.box('DarkMetal', (.34, .24, .09), (0, .02 + i * .0, 1.07 + i * .10), .010); k.cyl('Metal', (-.11, .02 - .13, 1.07 + i * .10), (-.11, .02 - .11, 1.07 + i * .10), .022, seg=10); k.box('Trim', (.12, .01, .05), (.06, .02 - .122, 1.07 + i * .10), 0)
    M = T(hx, -.63, 1.27) @ R(math.radians(-58), 0, 0); k.torus('Trim', .20, .017, M, 28, 6); k.cyl('Trim', M @ V((0, 0, -.02)), M @ V((0, 0, .02)), .055, seg=14); k.cyl('DarkMetal', M @ V((0, 0, -.02)), M @ V((0, 0, -.26)), .03, seg=8)
    for a in (0, 2.3, -2.3): k.add(bm_box(.028, .19, .014), 'Trim', M @ R(0, 0, a) @ T(0, .10, 0))
    k.tube('Trim', [(.12, -.40, 1.02), (.12, -.44, 1.22)], [.012, .012], 6); k.sphere('Trim', .028, (.12, -.44, 1.24), u=8, v=6); k.tube('Trim', [(.22, -.30, 1.0), (.22, -.36, 1.16)], .010, 6)
    for dx in (-.10, .03, .14): k.box('Metal', (.07, .02, .10), (hx + dx, -.93, fl + .16), .004, (.5, 0, 0))
    # gunner's stand and strap, rifle rack, door cards, grab straps, roof lamps
    k.box('DarkMetal', (.42, .42, .04), (0, .34, fl + .16), .010); [k.cyl('DarkMetal', (x, y, fl), (x, y, fl + .15), .02, seg=6) for x in (-.17, .17) for y in (.17, .51)]; k.tube('Trim', [(-.40, .22, 2.18), (-.16, .24, 1.50), (0, .24, 1.44), (.16, .24, 1.50), (.40, .22, 2.18)], .022, 6)
    for s in (1, -1):
        k.box('Interior', (.03, .86, .34), (s * 1.02, -.28, 1.12), .012); k.box('Interior', (.03, .52, .34), (s * 1.02, .62, 1.12), .012); k.box('Trim', (.05, .30, .05), (s * .995, -.20, 1.24), .012); k.tube('Trim', [(s * .86, -.10, 2.06), (s * .84, -.02, 1.96), (s * .86, .06, 2.06)], .010, 6)
    for x in (-.30, .30): k.box('DarkMetal', (.05, .06, .80), (x, 1.12, 1.30), .012); k.tube('DarkMetal', [(x, 1.10, 1.66), (x, 1.10, 1.98)], .014, 6)
    k.box('Trim', (.16, .10, .03), (0, -.50, 2.135), .006)
def truck_gunmount(k):
    """Rotating roof ring with shield and heavy machine gun; returns the muzzle point."""
    c = V((0, .22, 2.27)); k.torus('Metal', .455, .028, T(c), 32, 6); k.add(bm_lathe([(-.02, .455), (-.02, .40), (.05, .40), (.05, .455)], 28, True), 'DarkMetal', T(c))
    def plate(a, w, h, z0, lean, glass, rad=.60):
        M = T(c) @ R(0, 0, a) @ T(0, -rad, z0) @ R(lean, 0, 0) @ AXES['Y']                                                            # local x = along, y = up, z = outward
        o = rpoly([(-w / 2, 0), (w / 2, 0), (w / 2, h), (-w / 2, h)], .035, 3)
        if glass:
            i = rpoly([(-w / 2 + .075, .20), (w / 2 - .075, .20), (w / 2 - .075, h - .075), (-w / 2 + .075, h - .075)], .025, 3); frame(k, 'Paint', i, o, -.012, .014, M); frame(k, 'Trim', scaled(i, -.012), scaled(i, .018), -.02, .022, M)
            for d, f in ((.004, 1), (-.004, -1)):
                bm = bmesh.new(); q = [bm.verts.new((p[0], p[1], d)) for p in i]; bm.faces.new(q if f > 0 else q[::-1]); k.add(bm, 'Glass', M)
        else: k.add(bm_prism(o, -.012, .014, .004, 1), 'Paint', M)
        pts = [M @ V((x, y, .014)) for x in (-w / 2 + .035, w / 2 - .035) for y in (.06, h - .04)]; k.bolts('Paint2', pts, M.to_3x3() @ V((0, 0, 1)), .011, .008)
        k.tube('DarkMetal', [M @ V((0, .05, -.015)), M @ V((0, -.02, -.10)), M @ V((0, -.04, -.17))], .014, 6)
    plate(math.radians(25), .40, .46, .06, -.10, True); plate(math.radians(-25), .40, .46, .06, -.10, True)
    for s in (1, -1): plate(s * math.radians(70), .46, .44, .06, -.08, True); plate(s * math.radians(116), .46, .36, .06, -.08, False); plate(s * math.radians(160), .34, .26, .06, -.08, False)
    k.hull('DarkMetal', [(s * x, y, z) for s in (1, -1) for x, y, z in ((.07, -.25, 2.27), (.07, -.16, 2.27), (.04, -.27, 2.50), (.04, -.17, 2.50))], .01); k.box('DarkMetal', (.13, .18, .03), (0, -.22, 2.505), .006); k.box('Metal', (.11, .30, .04), (0, -.24, 2.54), .008); [k.box('Metal', (.016, .26, .10), (x, -.24, 2.59), .004) for x in (-.055, .055)]
    M = T(0, -.22, 2.62); k.tube('DarkMetal', [(0, .02, 2.50), (0, -.06, 2.40)], .02, 6); return M @ heavy_mg(k, M)
def build_truck():
    reset('military'); k = Kit(); n0 = k.tris; bvh = truck_shell(k); log('tris shell', k.tris)
    truck_chassis(k); truck_sides(k, bvh); truck_front(k, bvh); truck_roof(k); truck_rear(k); n1 = k.tris; truck_interior(k); n2 = k.tris
    camo(k, [(-1.95, 1.2, .55, .55, .30), (-.10, 1.5, .60, -.55, -.30), (1.70, 1.2, .62, .60, .25)]); log('tris outside', n1, 'interior', n2 - n1, 'camo', k.tris - n2)
    body = finish(k, 'Body'); objs = [body]; lods = []
    for nm, s, y in (('FL', 1, 0), ('FR', -1, 0), ('RL', 1, 1), ('RR', -1, 1)):
        M = R(0, s * PI / 2, 0); kw = Kit(); truck_wheel(kw, M); w = finish(kw, 'Wheel_' + nm); w.location = (s * TR['track'], TR['axles'][y], TR['r']); objs.append(w)
        bpy.context.view_layer.update(); kw = Kit(); truck_wheel(kw, M, True); l = finish(kw, 'Wheel_' + nm + '_L1', (0, 0, 0), 33, None, False); l.parent = w; l.location = (0, 0, 0); lods.append(l)
    gk = Kit(); mz = truck_gunmount(gk); camo(gk, [(.30, 2.4, .42, .5, .6)]); gun = finish(gk, 'GunMount', (0, .22, 2.27))
    es = [empty('Muzzle', mz, gun), empty('Seat', (.48, -.26, 1.07))]
    lod = bpy.data.objects.new('Body_L1', body.data.copy()); bpy.context.scene.collection.objects.link(lod); dm = lod.modifiers.new('Dec', 'DECIMATE'); dm.ratio = .20; dm.use_collapse_triangulate = True; apply_mods(lod); resharpen(lod)
    objs += [gun] + es + [lod] + lods; bpy.context.view_layer.update()
    report('truck_military', objs); export_fbx(os.path.join(OUT, 'truck_military.fbx'), objs); stage()
    for o in [lod] + lods: o.hide_render = True
    vis = objs[:6]
    for s, a, e in (('front', -.72, .18), ('rear', -2.45, .24), ('side', -PI / 2, .05)): shot('truck_military', s, vis, a, e)
    shot('truck_military', 'nose', vis, -.4, .12, (0, -2.2, 1.1), 4.6); shot('truck_military', 'cabin', vis, -1.2, .12, (-.5, -.2, 1.5), 3.8); shot('truck_military', 'roof', vis, -.6, .5, (0, .2, 2.2), 4.5); shot('truck_military', 'back', vis, -2.7, .25, (0, 2.2, 1.3), 4.8); shot('truck_military', 'under', vis, -.7, -.6)
    for o in vis: o.hide_render = True
    for o in [lod] + lods: o.hide_render = False
    shot('truck_military', 'lod1', vis, -.72, .18)
BUILD['truck_military'] = build_truck

# ================================================================== attack helicopter
HM_ST = [  # y, belly (half-width, z), lower side (x, z), upper side (x, z), top (half-width, z)
    (-6.62, .14, 1.42, .22, 1.52, .20, 1.76, .13, 1.84), (-6.52, .20, 1.32, .32, 1.48, .30, 1.82, .20, 1.93), (-6.20, .28, 1.17, .48, 1.42, .46, 1.90, .31, 2.06), (-5.60, .36, 1.02, .58, 1.35, .56, 2.02, .42, 2.22),
    (-4.60, .40, .95, .62, 1.35, .60, 2.15, .50, 2.32), (-3.40, .45, .92, .68, 1.35, .66, 2.35, .57, 2.64), (-2.40, .50, .92, .72, 1.35, .72, 2.55, .60, 3.02), (-1.20, .50, .95, .72, 1.40, .72, 2.60, .58, 3.10),
    (.20, .48, 1.05, .68, 1.50, .66, 2.50, .50, 2.92), (1.40, .36, 1.40, .50, 1.72, .48, 2.36, .36, 2.62), (2.40, .26, 1.64, .36, 1.86, .34, 2.32, .24, 2.48), (4.60, .20, 1.80, .27, 1.96, .26, 2.32, .18, 2.44),
    (6.85, .14, 1.94, .20, 2.04, .19, 2.31, .13, 2.40), (7.02, .08, 2.02, .12, 2.08, .11, 2.26, .07, 2.32)]
def hm_ring(row):
    y, b, z0, w1, z1, w2, z2, t, z3 = row; h = [(b, z0), (w1, z1), (w2, z2), (t, z3)]
    return [V((x, y, z)) for x, z in h] + [V((-x, y, z)) for x, z in reversed(h)]
def hm_at(y):
    """Interpolated station row."""
    for a, b in zip(HM_ST, HM_ST[1:]):
        if a[0] <= y <= b[0]: t = (y - a[0]) / (b[0] - a[0]); return tuple(lerp(p, q, t) for p, q in zip(a, b))
    return HM_ST[0] if y < HM_ST[0][0] else HM_ST[-1]
CAN = dict(A=(.34, -5.80, 2.17), B=(.52, -5.00, 2.27), C=(.55, -4.35, 2.36), D=(.27, -5.20, 2.86), E=(.30, -4.35, 3.00), H=(.60, -3.45, 2.62), I=(.62, -2.70, 2.90), J=(.245, -4.02, 3.30), K=(.31, -3.20, 3.48), L=(.50, -2.62, 3.22))
def hm_canopy(k):
    """Faceted tandem canopy: every flat facet becomes a pane with a solid frame (outside, reveal and inside faces)."""
    P = lambda n: V(CAN[n[0]]) if len(n) == 1 else V((-CAN[n[0]][0], *CAN[n[0]][1:]))
    glass = [('A', 'A-', 'D-', 'D'), ('D', 'D-', 'E-', 'E'), ('A', 'B', 'D'), ('B', 'C', 'E', 'D'), ('E', 'E-', 'J-', 'J'), ('J', 'J-', 'K-', 'K'), ('C', 'H', 'K', 'J', 'E')]; solid = [('H', 'I', 'L', 'K'), ('K', 'K-', 'L-', 'L'), ('L', 'L-', 'I-', 'I')]
    flip = lambda f: tuple(n[0] if len(n) > 1 else n + '-' for n in f); full = lambda fs: fs + [flip(f) for f in fs if not any(len(n) > 1 for n in f)]
    mid = V((0, -4.0, 2.6))
    for names in full(glass) + full(solid):
        pts = [P(n) for n in names]; c = sum(pts, V((0, 0, 0))) / len(pts); n = V((0, 0, 0))
        for a, b in zip(pts, pts[1:] + pts[:1]): n += (a - c).cross(b - c)
        n.normalize()
        if n.dot(c - mid) < 0: n = -n; pts.reverse()
        u = (pts[1] - pts[0]).normalized(); v = n.cross(u); poly = [((p - pts[0]).dot(u), (p - pts[0]).dot(v)) for p in pts]; M = T(pts[0]) @ Matrix(((u.x, v.x, n.x, 0), (u.y, v.y, n.y, 0), (u.z, v.z, n.z, 0), (0, 0, 0, 1)))
        is_glass = names in full(glass)
        if not is_glass: k.add(bm_prism(poly, -.03, .004), 'Paint', M); continue
        w = .038; inner = []; m = len(poly)
        for i in range(m):                                                     # inset every edge by the frame width
            p0, p1, p2 = V(poly[i - 1]), V(poly[i]), V(poly[(i + 1) % m]); e1, e2 = (p1 - p0).normalized(), (p2 - p1).normalized(); n1, n2 = V((-e1.y, e1.x)), V((-e2.y, e2.x)); s = (n1 + n2); s = s / max(s.length_squared, 1e-6) * 2; inner.append(tuple(p1 + s * w))
        inner = rpoly(inner, .035, 3); outer = []
        for q in inner:                                                        # matching point on the outer edge: projected outwards from the middle
            best = None; cc = V((sum(p[0] for p in poly) / m, sum(p[1] for p in poly) / m)); d = V(q) - cc
            for i in range(m):
                a, b = V(poly[i]), V(poly[(i + 1) % m]); e = b - a; den = d.x * e.y - d.y * e.x
                if abs(den) < 1e-9: continue
                t = ((a.x - cc.x) * e.y - (a.y - cc.y) * e.x) / den; s = ((a.x - cc.x) * d.y - (a.y - cc.y) * d.x) / den
                if t > 0 and -1e-6 <= s <= 1 + 1e-6 and (best is None or t < best[0]): best = (t, cc + d * t)
            outer.append(tuple(best[1]))
        frame(k, 'Paint', inner, outer, -.028, .006, M); frame(k, 'Trim', scaled(inner, -.010), scaled(inner, .004), -.012, .010, M)
        bm = bmesh.new(); bm.faces.new([bm.verts.new((p[0], p[1], -.004)) for p in inner]); bm.normal_update()
        for f in bm.faces:
            if f.normal.z < 0: f.normal_flip()
        k.add(bm, 'Glass', M)
    for e in (('A', 'B', 'C', 'H', 'I'), ('A', 'D', 'E', 'J', 'K', 'L', 'I'), ('B', 'D'), ('C', 'E'), ('H', 'K')): k.tube('Paint', [P(n) for n in e], .024, 6, True)
    for e in (('A', 'A-'), ('D', 'D-'), ('E', 'E-'), ('J', 'J-'), ('K', 'K-'), ('L', 'L-')): k.tube('Paint', [P(n) for n in e], .024, 6)
def hm_fuselage(k):
    skin = bm_rings([hm_ring(r) for r in HM_ST]); bvh = BVHTree.FromBMesh(skin); paint = skin.copy(); skin.free()
    ob = obj_of(paint, 'Paint')
    tub = bm_hull(sym_pts([(.28, -5.70, 2.30), (.30, -5.62, 1.50), (.46, -4.35, 1.50), (.48, -4.30, 2.55), (.30, -5.70, 2.16), (.44, -4.9, 2.4)])); tub2 = bm_hull(sym_pts([(.46, -4.42, 1.80), (.50, -2.86, 1.95), (.47, -4.42, 2.70), (.53, -2.86, 3.3)]))
    boolean(ob, obj_of(tub, 'Interior')); boolean(ob, obj_of(tub2, 'Interior')); k.add(ob_bm(ob), hard=12); hm_canopy(k); return bvh
AFT = lambda *p: T(*p) @ R(-PI / 2, 0, 0)          # frame whose local Z points aft (+Y)
def hm_engines(k):
    k.hull('Paint', sym_pts([(.52, -2.74, 2.92), (.47, -2.60, 3.23), (.56, -1.9, 3.02), (.42, -1.9, 3.50), (.42, -.6, 3.52), (.54, .3, 2.85), (.30, .7, 3.12), (.40, 1.6, 2.55), (.14, 2.0, 2.66)]), .03)
    for s in (1, -1):
        M = AFT(s * 1.02, -2.20, 2.70) @ Matrix.Diagonal((1.0, 1.0, 1, 1))
        k.lathe('DarkMetal', [(.34, 0), (.34, .16), (.04, .185)], M, 24); k.lathe('Paint', [(.04, .185), (0, .205), (.02, .235), (.12, .285), (.5, .345), (1.2, .365), (2.2, .35), (2.75, .30), (3.05, .24)], M, 24); k.sphere('DarkMetal', .09, M @ V((0, 0, .30)), (1, 1.4, 1), 12, 8)
        for i in range(8): k.add(bm_box(.012, .15, .06), 'Metal', M @ R(0, 0, PI * i / 4) @ T(0, .09, .22), False)
        for d, rr in ((.50, .347), (1.35, .366), (2.20, .352)): k.torus('Paint2', rr, .008, M @ T(0, 0, d), 24, 4)
        k.tube('DarkMetal', [(s * 1.02, .70, 2.70), (s * 1.03, .95, 2.71), (s * 1.10, 1.25, 2.75), (s * 1.24, 1.52, 2.82)], [.22, .215, .21, .21], 16); d = V((s * .14, .27, .07)).normalized(); e = V((s * 1.24, 1.52, 2.82)); k.torus('Metal', .212, .014, T(e) @ align(d), 20, 5); k.lathe('Trim', [(.004, .20), (.0, .12), (.0, 0)], T(e + d * .004) @ align(d), 16)
        k.hull('Paint', [(s * x, y, z) for x, y, z in ((.50, -2.0, 2.30), (.50, 1.0, 2.25), (.98, -1.85, 2.42), (.98, .7, 2.42), (.50, -2.0, 2.96), (.50, 1.0, 2.80), (.98, -1.85, 2.98), (.98, .7, 2.96))], .03)
        k.box('Paint2', (.08, .66, .28), (s * 1.350, -.30, 2.70), .010); k.box('DarkMetal', (.02, .60, .22), (s * 1.386, -.30, 2.70), 0); [k.box('Paint2', (.03, .60, .016), (s * 1.394, -.30, 2.612 + .035 * i), 0, (0, s * .5, 0)) for i in range(6)]
        k.seam('Trim', [(V((s * 1.02 + s * .368 * math.cos(a), -1.2 + t, 2.70 + .368 * math.sin(a))), V((s * math.cos(a), 0, math.sin(a)))) for a, t in ((.75, -.45), (.75, .0), (.75, .75))], .008, .002)
        for y in (-1.6, -.9, .1): k.box('Metal', (.012, .07, .03), (s * 1.386, y, 2.80), .003) if y < 0 else None
        k.box('DarkMetal', (.012, .50, .20), (s * .505, -.15, 3.14), 0, (0, s * -.62 * 0, 0)); [k.box('Paint2', (.03, .48, .015), (s * .512, -.15, 3.06 + .035 * i), 0, (0, s * .5, 0)) for i in range(5)]
    k.lathe('Paint', [(3.46, .34), (3.56, .28), (3.64, .22), (3.68, .19), (3.685, .13)], T(0, -1.2, 0), 24); k.lathe('Metal', [(3.67, .12), (3.72, .13), (3.72, .22), (3.77, .22), (3.77, .10)], T(0, -1.2, 0), 24)
    for a in (40, 160, 280): c, s = math.cos(math.radians(a)), math.sin(math.radians(a)); k.cyl('Metal', (.20 * c, -1.2 + .20 * s, 3.52), (.215 * c, -1.2 + .215 * s, 3.74), .022, seg=8)
def rocket_pod(k, c, rr=.23, L=1.75):
    M = AFT(c); k.lathe('Paint2', [(.0, rr - .025), (.0, rr - .01), (.05, rr), (L - .30, rr), (L, rr * .62), (L, 0)], M, 22); k.lathe('DarkMetal', [(.02, 0), (.02, rr - .025), (.0, rr - .025)], M, 22)
    pts = [(0, 0)] + [(.085 * math.cos(a), .085 * math.sin(a)) for a in lin(0, 2 * PI, 7)[:-1]] + [(.165 * math.cos(a), .165 * math.sin(a)) for a in lin(.26, 2 * PI + .26, 13)[:-1]]
    for x, y in pts: k.lathe('Metal', [(.016, .040), (-.012, .038), (-.012, .031)], M @ T(x, y, 0), 7); k.lathe('Trim', [(.012, 0), (-.012, .031)], M @ T(x, y, 0), 7)
    for d in (.42, 1.05): k.torus('DarkMetal', rr + .002, .010, M @ T(0, 0, d), 22, 4)
def missile(k, c, L=1.55, r=.085):
    M = AFT(c); k.lathe('Camo2', [(.10, r * .98), (L, r), (L, 0)], M, 10); k.lathe('Glass', [(-.02, 0), (.0, r * .5), (.05, r * .85), (.10, r * .98)], M, 10); k.lathe('Camo1', [(.40, r + .003), (.44, r + .003)], M, 10)
    for a in range(4):
        for d, h, w in ((.55, .07, .16), (L - .16, .11, .20)): k.add(bm_hull([(r - .01, -.006, d), (r - .01, .006, d), (r + h, -.004, d + w * .6), (r + h, .004, d + w * .6), (r + h, -.004, d + w), (r + h, .004, d + w), (r - .01, -.006, d + w), (r - .01, .006, d + w)]), 'Camo2', M @ R(0, 0, PI / 4 + a * PI / 2))
def hm_wings(k):
    k.add(bm_wing([((.60, -2.05, 2.02), (.60, -.68, 2.0), .20, (0, 0, 1)), ((2.46, -1.82, 1.92), (2.46, -.86, 1.91), .13, (0, 0, 1))], 10, .02), 'Paint', None, True); k.add(bm_wing([((2.46, -1.84, 1.92), (2.46, -.84, 1.91), .14, (0, 0, 1)), ((2.54, -1.74, 1.92), (2.54, -.92, 1.91), .07, (0, 0, 1))], 8, .02), 'Paint2', None, True)
    k.hull('Paint', [(x, y, z) for x, y, z in ((.60, -2.25, 1.80), (.60, -.50, 1.80), (.60, -2.25, 2.22), (.60, -.50, 2.18), (.86, -2.0, 1.88), (.86, -.75, 1.88), (.86, -2.0, 2.12), (.86, -.75, 2.10))], .03, True)
    for x in (1.0, 1.62, 2.28): k.seam('Trim', [(V((x, y, z)), V((0, 0, 1))) for y, z in ((-1.62, 2.06 - (x - 1) * .06), (-1.2, 2.055 - (x - 1) * .06), (-.95, 2.02 - (x - 1) * .05))], .008, .004, True)
    k.sphere('NavRed', .045, (2.55, -1.60, 1.93), (.7, 1.4, .8), 10, 8); k.sphere('NavGreen', .045, (-2.55, -1.60, 1.93), (.7, 1.4, .8), 10, 8); k.sphere('Lens', .035, (2.55, -1.10, 1.93), (.7, 1.2, .8), 8, 6, True)
    for x in (1.28, 2.08): k.hull('Paint', [(x + dx, y, z) for dx, y, z in ((.05, -1.72, 1.92), (-.05, -1.72, 1.92), (.05, -.98, 1.92), (-.05, -.98, 1.92), (.045, -1.80, 1.70), (-.045, -1.80, 1.70), (.045, -.92, 1.70), (-.045, -.92, 1.70))], .012, True)
    for s in (1, -1):
        rocket_pod(k, V((s * 2.08, -2.30, 1.46))); k.box('DarkMetal', (.09, .90, .10), (s * 1.28, -1.36, 1.66), .012)
        for dx in (.13, -.13):
            k.box('DarkMetal', (.05, 1.15, .40), (s * 1.28 + dx * .62, -1.36, 1.50), .010)
            for z in (1.60, 1.36): k.box('DarkMetal', (.05, 1.25, .035), (s * 1.28 + dx, -1.40, z + .085 - .0), .004); missile(k, V((s * 1.28 + dx * 1.22, -2.15, z)))
        for y in (-1.62, -1.10): k.box('DarkMetal', (.07, .10, .05), (s * 2.08, y, 1.70), .008)
HM_TR = (.46, 7.42, 3.72)
def hm_tail(k, bvh):
    X1 = (1, 0, 0)
    k.add(bm_wing([((0, 5.75, 2.36), (0, 7.22, 2.30), .20, X1), ((0, 6.10, 2.62), (0, 7.34, 2.56), .17, X1), ((0, 7.02, 4.18), (0, 7.80, 4.16), .12, X1), ((0, 7.10, 4.25), (0, 7.80, 4.24), .05, X1)], 10, .02), 'Paint')
    k.seam('Trim', [(V((.078, y, z)), V(X1)) for y, z in ((6.95, 2.75), (7.55, 4.05))], .010, .004, True); k.box('Trim', (.014, .46, .014), (0, 7.50, 4.26), .003); k.sphere('Lens', .04, (0, 7.82, 4.20), (.7, 1, 1), 10, 8)
    k.add(bm_wing([((0, 5.95, 2.02), (0, 6.95, 2.02), .17, X1), ((0, 6.45, .98), (0, 7.02, .98), .11, X1), ((0, 6.52, .92), (0, 7.02, .92), .05, X1)], 8, .02), 'Paint')
    # stabilator
    k.add(bm_wing([((0, 6.22, 2.20), (0, 6.98, 2.20), .085, (0, 0, 1)), ((1.60, 6.40, 2.20), (1.60, 6.92, 2.20), .06, (0, 0, 1)), ((1.66, 6.46, 2.20), (1.66, 6.92, 2.20), .02, (0, 0, 1))], 8, .02), 'Paint', None, True)
    for x in (.55, 1.1): k.seam('Trim', [(V((x, y, 2.238)), V((0, 0, 1))) for y in (6.40, 6.85)], .008, .003, True)
    k.box('Trim', (1.15, .012, .012), (.95, 6.955, 2.20), .002, (0, 0, .03), True)
    # drive-shaft cover, tail gearbox, boom frames + rivets
    def top(y): r = hm_at(y); return r[8]
    k.add(bm_rings([[V((x, y, top(y) - .03 + z)) for x, z in ((.10, 0), (.095, .09), (.06, .125), (-.06, .125), (-.095, .09), (-.10, 0))] for y in (1.5, 2.4, 4.6, 6.3)]), 'Paint2')
    for y in (2.2, 3.0, 3.8, 4.6, 5.4): k.box('Paint', (.215, .04, .12), (0, y, top(y) + .03), .006)
    M = T(HM_TR[0], HM_TR[1], HM_TR[2]) @ R(0, PI / 2, 0); k.lathe('Paint2', [(-.60, 0), (-.60, .17), (-.48, .20), (-.36, .20), (-.28, .15), (-.18, .12), (-.18, 0)], M, 20); k.bolts('Metal', [M @ V((.10 * math.cos(a), .10 * math.sin(a), -.18)) for a in lin(0, 2 * PI, 9)[:-1]], X1, .012, .012)
    for y in (.85, 1.9, 2.8, 3.7, 4.6, 5.5):
        r = hm_at(y); zc = (r[2] + r[8]) / 2; hits = [ray(bvh, (3 * math.cos(a), y, zc + 3 * math.sin(a)), (-math.cos(a), 0, -math.sin(a))) for a in lin(-PI * .62, PI * .47, 30)]
        k.seam('Trim', hits, .009, .004, True); k.rivets('Paint2', hits[1:-1:3], .011, .006, True, (0, .05, 0))
    # tail wheel
    k.cyl('Metal', (0, 6.80, 1.0), (0, 6.84, .55), .05, seg=10); k.cyl('DarkMetal', (0, 6.78, 1.08), (0, 6.80, .78), .07, seg=12)
    for s in (1, -1): k.hull('DarkMetal', [(s * x, y, z) for x in (.085, .11) for y, z in ((6.77, .58), (6.91, .58), (6.90, .17), (7.0, .17), (6.96, .27))], .008)
    k.box('DarkMetal', (.22, .16, .06), (0, 6.84, .575), .012); gear_wheel(k, (0, 6.95, .215), .215, .14)
def gear_wheel(k, c, r, w, sym=False):
    M = T(c) @ R(0, PI / 2, 0); h = w / 2
    k.lathe('Rubber', [(h * .62, r * .55), (h * .95, r * .62), (h, r * .78), (h * .80, r * .94), (h * .40, r), (h * .34, r * .985), (h * .30, r), (-h * .30, r), (-h * .34, r * .985), (-h * .40, r), (-h * .80, r * .94), (-h, r * .78), (-h * .95, r * .62), (-h * .62, r * .55)], M, 20, False, sym)
    for s in (1, -1):
        N = M if s > 0 else M @ R(PI, 0, 0); k.lathe('Rim', [(h * .62, r * .55), (h * .70, r * .50), (h * .40, r * .42), (h * .34, r * .24), (h * .62, r * .20), (h * .70, r * .12), (h * .70, 0)], N, 20, False, sym); k.rivets('Metal', [(N @ V((r * .33 * math.cos(a), r * .33 * math.sin(a), h * .36)), N.to_3x3() @ V((0, 0, 1))) for a in lin(0, 2 * PI, 9)[:-1]], r * .05, r * .06, sym)
def hm_gear(k):
    gear_wheel(k, (1.12, -2.70, .37), .37, .26, True)
    k.hull('Paint', [(x, y, z) for x, y, z in ((.60, -3.75, 1.30), (.60, -3.35, 1.30), (.60, -3.75, 1.10), (.60, -3.35, 1.10), (.98, -2.80, .46), (.98, -2.62, .46), (.98, -2.80, .28), (.98, -2.62, .28), (.90, -2.72, .37))], .025, True); k.cyl('Metal', (.94, -2.70, .37), (1.14, -2.70, .37), .05, seg=12, sym=True)
    k.cyl('DarkMetal', (.70, -2.62, 1.50), (.83, -2.66, .98), .075, seg=12, sym=True); k.cyl('Metal', (.82, -2.655, 1.02), (.95, -2.70, .48), .045, seg=10, sym=True); k.box('Paint2', (.14, .24, .18), (.70, -2.62, 1.52), .02, None, True); k.tube('Trim', [(.80, -3.2, .92), (.90, -2.95, .62), (.96, -2.82, .50)], .012, 6, True); k.box('DarkMetal', (.05, .12, .16), (1.0, -2.60, .46), .012, None, True)
    k.box('DarkMetal', (.16, .34, .02), (1.0, -3.28, 1.02), .006, None, True); k.tube('DarkMetal', [(.70, -3.28, 1.14), (.98, -3.28, 1.02)], .014, 6, True)
def hm_nose(k, bvh):
    """Sensor ball, chin gun turret, searchlight; returns (chin gun muzzle, searchlight lens centre, beam direction)."""
    c = V((0, -6.36, 1.30)); k.cyl('Paint2', c + V((0, .0, -.12)), c + V((0, .02, .12)), .20, .22, 18); k.sphere('DarkMetal', .20, c + V((0, -.02, -.22)), (1, 1, 1), 20, 12); k.torus('Paint2', .202, .010, T(c + V((0, -.02, -.22))) @ R(0, PI / 2, 0), 24, 5)
    for dx, dz, r in ((-.09, .01, .062), (.075, .035, .045), (.075, -.065, .038)): d = V((dx, -.17, dz)).normalized(); p = c + V((0, -.02, -.22)) + d * .182; k.cyl('Trim', p, p + d * .03, r + .012, seg=14); k.cyl('Glass', p + d * .026, p + d * .034, r, seg=14)
    k.hull('Paint', sym_pts([(.17, -6.48, 1.94), (.17, -6.0, 2.10), (.13, -6.46, 2.12), (.13, -6.05, 2.24), (.17, -6.50, 2.02)]), .014); k.box('Trim', (.22, .02, .10), (0, -6.49, 2.03), .004, (.12, 0, 0)); k.box('Glass', (.17, .01, .07), (0, -6.503, 2.03), 0, (.12, 0, 0))
    g = V((0, -4.95, .80)); k.lathe('Paint2', [(.20, .34), (.10, .33), (.02, .27), (-.10, .23), (-.14, .12), (-.14, 0)], T(g), 22); k.box('DarkMetal', (.24, .42, .20), g + V((0, -.12, -.10)), .03); k.box('DarkMetal', (.10, .30, .12), g + V((.15, .02, -.08)), .02); k.box('DarkMetal', (.10, .30, .12), g + V((-.15, .02, -.08)), .02)
    a = g + V((0, -.30, -.12)); d = V((0, -1, -.03)).normalized(); k.cyl('DarkMetal', a, a + d * .45, .062, .055, 14); k.cyl('DarkMetal', a + d * .4, a + d * 1.35, .034, .030, 12); k.cyl('DarkMetal', a + d * 1.30, a + d * 1.48, .046, seg=12); [k.torus('Metal', .058, .007, T(a + d * (.12 + .1 * i)) @ align(d), 14, 4) for i in range(3)]; k.cyl('Trim', a + d * 1.478, a + d * 1.484, .026, seg=10)
    for s in (1, -1): k.tube('DarkMetal', [g + V((s * .16, .08, -.06)), g + V((s * .24, .20, .06)), g + V((s * .22, .30, .20))], .035, 8)
    sc = V((.34, -5.72, 1.06)); sd = V((0, -1, -.38)).normalized(); lamp(k, sc, sd, .085, .16, 'DarkMetal'); k.cyl('DarkMetal', sc + V((0, .06, .02)), sc + V((0, .10, .22)), .03, seg=8)
    k.prism('DarkMetal', [(-5.98, 2.10), (-5.72, 2.17), (-5.74, 2.44), (-5.79, 2.44)], -.010, .010, 'X', .003); k.prism('DarkMetal', [(-6.10, 1.20), (-5.80, 1.06), (-6.02, .82), (-6.07, .82)], -.010, .010, 'X', .003)
    for s in (1, -1): k.tube('Metal', [(s * .40, -5.95, 1.80), (s * .62, -6.02, 1.82), (s * .66, -6.30, 1.82)], [.018, .016, .008], 8)
    return a + d * 1.49, sc + sd * .02, sd
def camo(k, bands, mat='Camo1', base='Paint', zmin=-9):
    """Splinter camouflage: slanted bands (y at z=zc, zc, width, dy/dz, dy/dx) cut into every face of the base colour."""
    bm = k.bm; bi, mi = MI(base), MI(mat)
    for y0, zc, w, sz, sx in bands:
        no = V((-sx, 1, -sz))
        for d in (-w / 2, w / 2):
            fs = [f for f in bm.faces if f.material_index == bi and f.calc_area() > .004 and min(v.co.z for v in f.verts) > zmin]; co = V((0, y0 + d, zc)); side = [f for f in fs if min((v.co - co).dot(no) for v in f.verts) < -1e-4 and max((v.co - co).dot(no) for v in f.verts) > 1e-4]
            if side: bmesh.ops.bisect_plane(bm, geom=side + list({e for f in side for e in f.edges}) + list({v for f in side for v in f.verts}), plane_co=co, plane_no=no, dist=1e-4)
        for f in bm.faces:
            if f.material_index == bi and abs((f.calc_center_median() - V((0, y0, zc))).dot(no)) < w / 2 and min(v.co.z for v in f.verts) > zmin: f.material_index = mi
def hm_interior(k):
    for hy, hz, fl in ((-4.92, 1.96, 1.50), (-3.50, 2.34, 1.80)):
        seat(k, 0, hy, hz, .46, 'Interior', 'Trim', True, .12, hz - fl - .22); k.box('DarkMetal', (.62, .08, .80), (0, hy + .40, hz + .28), .03, (-.12, 0, 0))
        for s in (1, -1): k.box('Interior', (.10, .80, .30), (s * .40, hy - .22, hz - .10), .02); [k.box('Trim', (.07, .10, .012), (s * .40, hy - .50 + .14 * i, hz + .055), 0) for i in range(5)]; k.tube('Trim', [(s * .30, hy - .30, hz - .02), (s * .30, hy - .36, hz + .16)], [.014, .022], 8)
        yd = hy - .66; k.hull('Interior', sym_pts([(.36, yd - .16, hz - .34), (.36, yd + .02, hz - .34), (.33, yd - .10, hz + .20), (.33, yd + .02, hz + .18)]), .02); k.hull('Trim', sym_pts([(.36, yd - .20, hz + .17), (.36, yd + .12, hz + .22), (.28, yd - .20, hz + .24), (.28, yd + .12, hz + .26)]), .012)
        for x in (-.16, .16): k.box('Trim', (.24, .012, .22), (x, yd + .026, hz + .02), .004); k.box('Glass', (.19, .006, .17), (x, yd + .035, hz + .02))
        for i in range(4): k.box('Metal', (.03, .012, .022), (-.18 + .12 * i, yd + .026, hz - .16), 0)
        k.tube('Trim', [(0, hy - .34, fl), (0, hy - .40, hz - .10), (0, hy - .34, hz + .02)], [.016, .014, .022], 8); [k.box('Metal', (.09, .02, .12), (s * .13, yd + .0, fl + .12), .004, (.35, 0, 0)) for s in (1, -1)]
    k.box('Glass', (.16, .012, .14), (0, -4.06, 2.70), 0, (-.35, 0, 0)); k.box('Trim', (.20, .10, .05), (0, -4.06, 2.61), .010)
def hm_details(k, bvh):
    X = lambda y, z: ray(bvh, (4, y, z), (-1, 0, 0))
    # forward avionics fairings with hatches
    k.hull('Paint', [(x, y, z) for x, y, z in ((.50, -5.55, 1.25), (.50, -5.55, 1.62), (.50, -3.72, 1.18), (.50, -3.72, 1.76), (.79, -5.18, 1.32), (.79, -5.18, 1.60), (.84, -3.98, 1.26), (.84, -3.98, 1.70), (.70, -4.6, 1.08), (.66, -5.2, 1.14))], .022, True)
    for y0, y1 in ((-5.08, -4.62), (-4.54, -4.08)):
        xs = lambda y: lerp(.79, .84, (y + 5.18) / 1.2) + .004; pl = [(y0, 1.36), (y0, 1.60), (y1, 1.64), (y1, 1.34)]; n = V((1, -.04, 0)).normalized(); k.seam('Trim', [(V((xs(y), y, z)), n) for y, z in outline(pl, .2)], .009, .001, True); k.box('Metal', (.012, .05, .03), (xs((y0 + y1) / 2), (y0 + y1) / 2, 1.385), .003, None, True); k.rivets('Paint2', [(V((xs(y), y, z)), n) for y, z in [(lerp(y0, y1, f), 1.575) for f in (.1, .5, .9)]], .010, .006, True)
    # frames, access panels, rivets on the fuselage sides
    for y, zc in ((-6.24, 1.62), (-5.62, 1.8), (-2.56, 1.8), (-.50, 1.8)): hits = [ray(bvh, (3 * math.cos(a), y, zc + 3 * math.sin(a)), (-math.cos(a), 0, -math.sin(a))) for a in lin(-PI * .40, PI * .18, 24)]; k.seam('Trim', hits, .010, .005, True); k.rivets('Paint2', hits[2:-1:2], .011, .006, True, (0, .05, 0))
    for y0, y1, z0, z1 in ((-3.40, -2.70, 1.52, 2.22), (-.40, .35, 1.62, 2.18), (.45, 1.10, 1.80, 2.18), (-2.40, -2.10, 1.35, 1.62)):
        pl = rpoly([(y0, z0), (y0, z1), (y1, z1), (y1, z0)], .04); k.seam('Trim', [X(y, z) for y, z in outline(pl, .05)], .009, .005, True); k.rivets('Paint2', [X(y, z) for y, z in [(lerp(y0, y1, f), zz) for f in (.12, .37, .63, .88) for zz in (z0 + .04, z1 - .04)]], .009, .005, True)
        p, n = X((y0 + y1) / 2, z0 + .07); k.box('Metal', (.012, .06, .03), p, .003, None, True)
    for y, z in ((-4.75, 2.02), (-3.95, 2.12), (-3.52, 1.70)): p, n = X(y, z); grab(k, 'DarkMetal', p + V((0, -.10, 0)), p + V((0, .10, 0)), n, .05, .010, True)
    for y, z in ((-3.60, 1.45), (-2.45, 1.95)): p, n = X(y, z); k.box('Trim', (.02, .16, .08), p, .006, None, True)
    for y, z in ((-4.36, 2.39), (-3.44, 2.64)): k.box('DarkMetal', (.05, .12, .035), (.585 if y < -4 else .625, y, z), .008, None, True)
    # fuel cap, chaff / flare dispensers, antennas, infrared jammer, warning receivers, strip lights, beacon
    p, n = X(.05, 1.45 + .05); k.add(bm_cyl(.085, .08, .014, 18), 'Metal', T(p) @ align(n)); k.add(bm_box(.11, .02, .014, .004), 'Trim', T(p + n * .018) @ align(n))
    for s in (1, -1):
        k.box('Paint2', (.06, .40, .24), (s * .335, 3.25, 2.10), .010); [k.box('Trim', (.012, .045, .045), (s * .368, 3.10 + .06 * i, 2.03 + .07 * j), 0) for i in range(6) for j in range(3)]
        k.box('Paint2', (.12, .10, .10), (s * .24, 6.75, 2.46), .014); k.lathe('Trim', [(0, .045), (.03, .03), (.04, 0)], T(s * .28, 6.80, 2.46) @ align((s * .7, .7, 0)), 12); k.box('Paint2', (.10, .12, .10), (s * .46, -5.88, 1.62), .014); k.lathe('Trim', [(0, .04), (.03, .028), (.04, 0)], T(s * .49, -5.93, 1.62) @ align((s * .6, -.8, 0)), 12)
        p, n = X(4.2, 2.14); k.box('Lens', (.010, .50, .04), (s * (p.x + .004), 4.2, 2.14), 0); p, n = X(-5.0, 1.95); k.box('Lens', (.010, .40, .04), (s * (p.x + .006), -5.0, 1.95), 0)
    k.lathe('Paint2', [(0, .16), (.06, .16), (.08, .12), (.12, .12)], T(0, .55, 3.10), 18); k.lathe('DarkMetal', [(0, .12), (.20, .12), (.24, .09), (.25, 0)], T(0, .55, 3.22), 18); [k.box('Glass', (.07, .012, .10), (.118 * math.sin(a), .55 - .118 * math.cos(a), 3.32), 0, (0, 0, a)) for a in lin(0, 2 * PI, 7)[:-1]]
    k.prism('Trim', [(-1.0, .96), (-.70, .97), (-.74, .70), (-.86, .70)], -.012, .012, 'X', .004); k.prism('Trim', [(1.9, 2.62), (2.15, 2.60), (2.20, 2.86), (2.10, 2.86)], -.012, .012, 'X', .004); k.tube('Trim', [(0, 4.1, 2.50), (0, 4.14, 2.95)], [.012, .004], 6); k.tube('Trim', [(0, 3.4, 1.70), (0, 3.5, 1.50), (0, 5.0, 1.62), (0, 5.1, 1.80)], .008, 6)
    k.lathe('NavRed', [(0, .05), (.05, .045), (.08, .02), (.085, 0)], T(0, -2.0, 3.49), 14); k.lathe('NavRed', [(0, .05), (.05, .045), (.08, .02), (.085, 0)], T(0, 1.0, 1.26) @ R(PI, 0, 0), 14); k.lathe('Trim', [(0, .10), (.03, .095), (.06, .05), (.065, 0)], T(0, -2.35, 3.36), 14)
    for s in 'LR': text_on(k, 'Trim', '407', .30, bvh, (5.0, 2.12), s, 0, .010, .006)
def build_heli_military():
    reset('military'); k = Kit(); bvh = hm_fuselage(k); log('tris fuselage', k.tris); hm_engines(k); hm_wings(k); hm_tail(k, bvh); hm_gear(k); mz, spot, sdir = hm_nose(k, bvh); hm_interior(k); hm_details(k, bvh); n0 = k.tris
    camo(k, [(-5.05, 1.9, .85, .55, .3), (-1.75, 2.4, 1.0, -.55, -.25), (1.55, 2.2, .80, .7, .3), (4.35, 2.2, .75, -.6, 0), (7.0, 3.2, .70, .55, 0)]); log('tris before / after camo', n0, k.tris)
    body = finish(k, 'Body')
    mk = Kit(); main_rotor(mk, (0, -1.2, 4.17), 7.0, 4, .48, .34, 'DarkMetal', 'Paint2', 1.45, math.radians(40)); mrot = finish(mk, 'MainRotor', (0, -1.2, 4.17))
    tk = Kit(); tail_rotor(tk, HM_TR, 1.30, 4, .24, 1, 'DarkMetal', 'Paint2', math.radians(20), 1.5); trot = finish(tk, 'TailRotor', HM_TR)
    dy = -(-6.62 + 7.86) / 2; body.data.transform(T(0, dy, 0))                                        # middle of the fuselage on Y = 0
    es = [empty('Spot', spot, None, (math.atan2(.38, 1), 0, 0)), empty('GunL', (2.08, -2.32, 1.46)), empty('GunR', (-2.08, -2.32, 1.46)), empty('Seat', (0, -3.50, 2.34)), empty('Exhaust', (0, 1.55, 2.84)), empty('Muzzle', mz)]
    for o in [mrot, trot] + es: o.location.y += dy
    bpy.context.view_layer.update(); objs = [body, mrot, trot] + es
    report('heli_military', objs); export_fbx(os.path.join(OUT, 'heli_military.fbx'), objs); stage(); fit = [body]
    for s, a, e in (('front', -.75, .16), ('rear', -2.45, .22), ('side', -PI / 2, .05)): shot('heli_military', s, fit, a, e)
    shot('heli_military', 'canopy', fit, -.9, .22, (0, -4.9, 2.3), 6); shot('heli_military', 'nose', fit, -.5, .06, (0, -6.0, 1.5), 5.5); shot('heli_military', 'wing', fit, -1.0, .15, (-1.4, -2.0, 2.0), 6); shot('heli_military', 'tail', fit, 1.9, .12, (0, 5.9, 2.6), 8); shot('heli_military', 'hub', fit, -1.1, .3, (0, -1.8, 3.6), 5.5); shot('heli_military', 'under', fit, -.7, -.6)
BUILD['heli_military'] = build_heli_military
#@@VEHICLES@@

# ------------------------------------------------------------------ main
fails = 0
for nm in BUILD:
    if ONLY and nm not in ONLY: continue
    try: BUILD[nm](); log('OK', nm)
    except Exception as ex:
        import traceback; traceback.print_exc(); log('FAIL', nm, ex); fails += 1
log('DONE fails=%d' % fails)
