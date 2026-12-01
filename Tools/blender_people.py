# Vegas Nights - realistic people builder for Blender 5.x (headless)
#   Blender -b --factory-startup --disable-autoexec --python blender_people.py -- \
#       <human_base_meshes_bundle.blend> <fbx_out_dir> <texture_out_dir> <preview_dir> [human_m,human_f,...]
# The bodies come from Blender's CC0 "Human Base Meshes" bundle (realistic male / female, multires sculpt).
# For every variant this script:
#   1. uses the sculpted cage (every vertex lies on the level-3 sculpt) as the game mesh and the level-3 sculpt as the detail
#      source, reshapes the face so that the four people look different, finds the joints and builds the rig,
#   2. cuts garments out of the body surface along exact hem lines, shapes them, runs Blender's cloth solver on them
#      (real folds), and gives them hems, collars, belts; builds sneakers, eyes with lashes, a hair cap and strand cards,
#   3. skins everything from weights solved once on the bare body, packs UVs, bakes position, pattern space, AO and normal
#      maps in Cycles and turns them into mask textures that the game recolours per person at runtime. Fine detail (pores,
#      wrinkles, weave, stitching, pockets, nails...) is written as a height field in texture space,
#   4. keys / retargets the clips, builds two LODs and exports FBX plus textures.
import bpy, bmesh, math, os, sys, time
import numpy as np
from mathutils import Vector, Matrix, Euler, Quaternion, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

argv = sys.argv[sys.argv.index('--') + 1:]
BUNDLE, OUT, TEX, PREV = [os.path.abspath(a) for a in argv[:4]]
ONLY = set(argv[4].split(',')) if len(argv) > 4 and argv[4] else None
for d in (OUT, TEX, PREV): os.makedirs(d, exist_ok=True)
RES = int(os.environ.get('PEOPLE_RES', 2048))
FAST = bool(os.environ.get('PEOPLE_FAST'))            # quick look: short cloth runs, few previews
T0 = time.time()
def log(*a): print('[PEOPLE %6.1fs]' % (time.time() - T0), *a, flush=True)

SKIN, SHIRT, PANTS, SHOES, HAIR, EYE = range(6)
CLOTH = (SHIRT, PANTS, SHOES)

# face: gentle sculpt changes relative to the base heads (see morph_face). Lengths in mm on a 1.75 m body.
VARIANTS = {
    'human_m':  dict(female=False, height=1.775, sleeve='short', pants='long', neck='crew', hair='short',
                     top=dict(kind='tee', sleeve=('upperarm', .50), hem=.518, ease=.008, drape=.10, sleeve_ease=.0065, shrink=-.048, bend=.25),
                     bottom=dict(kind='jeans', waist=.588, ease=.0045, knee=.008, flare=.17, extend=.060, shrink=-.016, shrink_low=-.060, bend=12),
                     shoe=dict(kind='sneaker'),
                     face=dict(jaw_w=3.0, jaw_down=1.5, chin_fwd=2.0, chin_w=2.0, brow=1.5, nose_bridge=1.2, nose_w=-.6, cheekbone=1.0, cheek=-1.5, lip_full=-.2, mouth_w=.5, head_w=0)),
    'human_m2': dict(female=False, height=1.755, sleeve='short', pants='long', neck='crew', hair='buzz',
                     top=dict(kind='polo', sleeve=('upperarm', .56), hem=.560, tuck=True, ease=.008, drape=.10, sleeve_ease=.0065, shrink=-.034, bend=.6, tris=3400),
                     bottom=dict(kind='chinos', waist=.588, ease=.006, knee=.010, flare=.16, extend=.046, shrink=-.014, shrink_low=-.034, bend=7, tris=3200),
                     shoe=dict(kind='derby'),
                     face=dict(jaw_w=5.0, jaw_down=-1.0, chin_fwd=-.5, chin_w=3.0, brow=.5, nose_bridge=-2.2, nose_w=3.2, nose_len=-1.0, cheekbone=2.2, cheek=2.5, lip_full=2.4, mouth_w=2.5, head_w=1.5)),
    'human_f':  dict(female=True, height=1.655, sleeve='long', pants='long', neck='scoop', hair='long',
                     top=dict(kind='fitted', sleeve=('forearm', .62), hem=.555, ease=.0045, drape=.30, sleeve_ease=.003, shrink=-.008, bend=.8),
                     bottom=dict(kind='jeans', waist=.612, ease=.0026, knee=.005, flare=.22, extend=.016, shrink=-.006, shrink_low=-.030, bend=9, slim=True),
                     shoe=dict(kind='sneaker', slim=True),
                     face=dict(jaw_w=-2.0, jaw_down=-1.0, chin_fwd=.4, chin_w=-2.0, brow=-.6, nose_bridge=.4, nose_w=-1.4, nose_len=-1.2, nose_up=1.2, cheekbone=.6, cheek=1.2, lip_full=.8, mouth_w=-.5, head_w=-.5)),
    'human_f2': dict(female=True, height=1.635, sleeve='short', pants='skirt', neck='vee', hair='bun',
                     top=dict(kind='blouse', sleeve=('upperarm', .40), hem=.590, tuck=True, ease=.008, drape=.20, sleeve_ease=.010, shrink=-.045, bend=.15, tris=3700),
                     bottom=dict(kind='skirt', waist=.615, length=.335, ease=.004, flare=.16, shrink=-.01, shrink_low=-.03, bend=.8, tris=2800),
                     shoe=dict(kind='sneaker', slim=True),
                     face=dict(jaw_w=1.5, jaw_down=1.0, chin_fwd=1.2, chin_w=.5, brow=.2, nose_bridge=1.6, nose_w=.6, nose_len=1.6, cheekbone=3.0, cheek=-2.0, lip_full=1.6, mouth_w=2.0, head_w=-1.0)),
}

def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0) if not isinstance(x, (int, float)) else min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = 30
    return sc

def link(ob):
    bpy.context.scene.collection.objects.link(ob); return ob

def apply_mods(ob, keep_armature=False):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data; ob.modifiers.clear(); ob.data = me
    if old.users == 0: bpy.data.meshes.remove(old)

def mesh_co(me):
    a = np.empty(len(me.vertices) * 3, np.float64); me.vertices.foreach_get('co', a); return a.reshape(-1, 3)

def set_co(me, co):
    me.vertices.foreach_set('co', np.asarray(co, np.float32).ravel()); me.update()

def attr_vec(me, name):
    a = np.empty(len(me.vertices) * 3, np.float32); me.attributes[name].data.foreach_get('vector', a); return a.reshape(-1, 3).astype(np.float64)

HAND_FRAMES = {}
GAIT = {}
def _sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def finger_info(ob, sd, K2, d, n, a, u, Ttip, xmin, s, k):
    """Axes of the four fingers and the thumb on the straight hand (for nails, knuckles and the relaxed pose)."""
    co = mesh_co(ob.data); rel = co - K2; sv, hv, wv = rel @ d, rel @ n, rel @ a
    fs = []
    for lim in (.022, .028, .034, .040, .046, .052):
        ok = (co[:, 0] * s > xmin) & (sv > lim * k) & (np.abs(wv) < .075 * k) & (np.abs(hv) < .05 * k); idx = np.nonzero(ok)[0]; pos = {int(i): j for j, i in enumerate(idx)}
        par = list(range(len(idx)))
        def root(i):
            while par[i] != i: par[i] = par[par[i]]; i = par[i]
            return i
        for e in ob.data.edges:
            i, j = e.vertices
            if i in pos and j in pos: par[root(pos[i])] = root(pos[j])
        comp = {}
        for j in range(len(idx)): comp.setdefault(root(j), []).append(int(idx[j]))
        fs = []
        for c in comp.values():
            c = np.array(c)
            if len(c) < 18 or sv[c].max() < .05 * k or sv[c].max() - sv[c].min() < .012 * k: continue
            w1, w0 = np.polyfit(sv[c], wv[c], 1); h1, h0 = np.polyfit(sv[c], hv[c], 1); fs.append(dict(w=(float(w0), float(w1)), h=(float(h0), float(h1)), tip=float(sv[c].max()), base=0.0, n=len(c)))
        if len(fs) >= 4: break
    fs.sort(key=lambda f: f['w'][0] + f['w'][1] * .04 * k)
    for f in fs: f['base'] = -.004 * k
    r = co - Ttip; m = np.linalg.norm(r, axis=1) < .016 * k; nt = -a * .80 + n * .45; nt = nt - u * (nt @ u); nt /= np.linalg.norm(nt); wt = np.cross(u, nt)
    HAND_INFO[sd] = dict(K2=np.array(K2), d=d, n=n, a=a, u=u, Ttip=np.array(Ttip), fingers=fs, tnail=nt, tw=float((r[m] @ wt).mean()) if m.any() else 0.0, th=float((r[m] @ nt).mean()) if m.any() else 0.0)
    log('hand', sd, 'fingers', [(round(f['w'][0] * 1000, 1), round(f['w'][1], 2), round(f['tip'] * 1000, 1), f['n']) for f in fs])

def finger_splay(sd):
    fs = HAND_INFO[sd]['fingers']
    if len(fs) < 4: return lambda w, s: w * 0
    w0 = np.array([f['w'][0] for f in fs]); w1 = np.array([f['w'][1] for f in fs]); c1, c0 = np.polyfit(w0, w1, 1); wm = float(w0.mean())
    return lambda w, s: .55 * c1 * np.clip(w - wm, w0.min() - wm, w0.max() - wm) * s

HAND_INFO = {}
def relax_hands(meshes, J, arm_info, k):
    """The base mesh has the A-pose 'spread' hand with straight fingers. Give it the relaxed hand of someone walking:
    the four fingers curl about the knuckle line (about 70 deg at the tips, ring and little finger a little more than
    the index - the natural cascade). The thumb, already slightly opposed in front of the palm, keeps its pose and is
    faded out of the bend. Smooth weights everywhere, so nothing folds or tears; applied to the game mesh and the
    high-res sculpt alike so the normal bake still fits."""
    co0 = mesh_co(meshes[0].data)
    curl = math.radians(float(os.environ.get('HAND_CURL', 70)))
    for sd, s in (('L', 1), ('R', -1)):
        W = J['hand.' + sd][0]; tip = arm_info[sd]['tip']
        d = (tip - W).normalized(); Lh = (tip - W).length
        K = W + d * (.53 * Lh); Kn = np.array(K); dn = np.array(d)
        rel = co0 - Kn; sp = rel @ dn; perp = rel - np.outer(sp, dn)
        side = co0[:, 0] * s > W.x * s - .01 * k
        fm = (sp > .02 * k) & (sp < .06 * k) & (np.linalg.norm(perp, axis=1) < .08 * k) & side
        P = perp[fm] - perp[fm].mean(0)
        ev, V = np.linalg.eigh(P.T @ P)
        n = Vector(V[:, 1]); n = (n - d * n.dot(d)).normalized()       # flattest direction of the finger plate (V[:, 0] is the hand axis)
        if n.x * s > 0: n = -n                                         # palm faces the body
        a = d.cross(n).normalized()
        if a.y < 0: a = -a                                             # +a: little-finger side (towards the back)
        nn = np.array(n); an = np.array(a)
        hc = float(np.median(rel[fm] @ nn)); wc = float(np.median(rel[fm] @ an))
        K2 = Kn + nn * hc + an * wc                                    # neutral axis through the middle of the fingers
        r0 = co0 - K2; sv0 = r0 @ dn; hv0 = r0 @ nn; wv0 = r0 @ an
        w_index = float(np.percentile(wv0[fm], 8))                     # radial-most finger
        # thumb: its tip is the most radial point around the knuckle line, its base near the wrist
        tm = side & (sv0 > -.07 * k) & (sv0 < .05 * k) & (np.abs(hv0) < .05 * k)
        it = int(np.argmin(np.where(tm, wv0, 1e9))); Ttip = Vector(co0[it])
        Cb = Vector(K2) + d * (-.085 * k) + a * (w_index - .004 * k) + n * (.006 * k)
        u = (Ttip - Cb).normalized(); Lt = (Ttip - Cb).length
        HAND_FRAMES[sd] = (Vector(K2), d, n, a)
        finger_info(meshes[1], sd, K2, dn, nn, an, np.array(u), np.array(Ttip), W.x * s - .01 * k, s, k)
        adduct = finger_splay(sd)
        kap0 = curl / (.47 * Lh)
        for ob in meshes:
            co = mesh_co(ob.data); rel = co - K2; sv = rel @ dn; hv = rel @ nn; wv = rel @ an
            ok = co[:, 0] * s > W.x * s - .01 * k
            rb = co - np.array(Cb); tt = (rb @ np.array(u)) / Lt
            rho = np.linalg.norm(rb - np.outer(rb @ np.array(u), np.array(u)), axis=1)
            thumb = ok * (1 - _sstep(.016 * k, .028 * k, rho)) * _sstep(.1, .3, tt)
            # fingers
            m = ok & (sv > 0)
            g = (1 - thumb[m])
            wv[m] -= g * adduct(wv[m], sv[m])                             # a relaxed hand does not splay its fingers
            th = kap0 * (1 + .3 * np.clip(wv[m] / (.035 * k), -1, 1)) * g * sv[m]
            X = sv[m] * np.sinc(th / np.pi) - hv[m] * np.sin(th)          # arc of radius 1/kappa, stable as kappa -> 0
            Y = sv[m] * np.sin(th / 2) * np.sinc(th / (2 * np.pi)) + hv[m] * np.cos(th)
            co[m] = K2 + np.outer(X, dn) + np.outer(Y, nn) + np.outer(wv[m], an)
            ob.data.vertices.foreach_set('co', co.ravel()); ob.data.update()
            log('relaxed hand', sd, ob.name, int((g > .01).sum()), 'finger verts bent')


def select_only(objs, active):
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        if o: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active


# ------------------------------------------------------------------ base mesh
def load_base(female):
    """Cage (vertices on the sculpt), level-3 sculpt, the old base-applied cage (only for measuring the skeleton) and eyes."""
    nm = 'GEO-body_%s_realistic' % ('female' if female else 'male')
    with bpy.data.libraries.load(BUNDLE, link=False) as (src, dst):
        dst.objects = [n for n in (nm, nm + '.eye.L', nm + '.eye.R') if n in src.objects]
    for o in dst.objects:
        if o: link(o)
    bpy.context.view_layer.update()
    body = bpy.data.objects[nm]
    inv = body.matrix_world.inverted()
    eyes = []
    for sd in ('L', 'R'):
        e = bpy.data.objects[nm + '.eye.' + sd]
        pts = [inv @ (e.matrix_world @ v.co) for v in e.data.vertices]
        c = sum(pts, Vector()) / len(pts); r = max((p - c).length for p in pts)
        eyes.append([c, r]); bpy.data.objects.remove(e)
    ym = (eyes[0][0].y + eyes[1][0].y) / 2; zm = (eyes[0][0].z + eyes[1][0].z) / 2; xm = (abs(eyes[0][0].x) + abs(eyes[1][0].x)) / 2
    for e in eyes: e[0] = Vector((math.copysign(xm, e[0].x), ym, zm))
    body.matrix_world = Matrix.Identity(4)
    mr = next(m for m in body.modifiers if m.type == 'MULTIRES')
    def level(n, name):
        mr.levels = n; dg = bpy.context.evaluated_depsgraph_get()
        return link(bpy.data.objects.new(name, bpy.data.meshes.new_from_object(body.evaluated_get(dg), depsgraph=dg)))
    l2 = level(2, 'L2'); z = mesh_co(l2.data)[:, 2]; zr = (float(z.min()), float(z.max())); bpy.data.objects.remove(l2)
    high = level(3, 'HighBody')
    # the skeleton has always been measured on the base-applied cage: keep doing that, so that no bone moves
    leg = link(body.copy()); leg.data = body.data.copy(); leg.name = 'Legacy'
    m2 = next(m for m in leg.modifiers if m.type == 'MULTIRES'); m2.levels = 2
    select_only([leg], leg)
    with bpy.context.temp_override(object=leg, active_object=leg, selected_objects=[leg], selected_editable_objects=[leg]):
        bpy.ops.object.multires_base_apply(modifier=m2.name)
    leg.modifiers.clear(); body.modifiers.remove(mr); body.name = 'Body'
    for me in (body.data, high.data):
        for an in ('custom_normal', '.custom_normal'):
            a = me.attributes.get(an)
            if a: me.attributes.remove(a)
    sides = np.array([p.loop_total for p in body.data.polygons])
    hface = np.repeat(np.arange(len(sides)), sides * 16)          # level-3 faces come in blocks per cage face
    assert len(hface) == len(high.data.polygons)
    return body, high, leg, eyes, zr, hface

# ------------------------------------------------------------------ skeleton
def find_joints(co, H, eyes):
    x, y, z = co[:, 0], co[:, 1], co[:, 2]
    k = H / 1.75
    def mid(m, ax):
        v = co[m, ax]; return float(v.min() + v.max()) / 2 if v.size else 0.0
    def torso(zz, band=.012, xw=.09):
        m = (np.abs(z - zz) < band) & (np.abs(x) < xw)
        return float(y[m].min()), float(y[m].max())
    def spine_pt(zz):
        fr, bk = torso(zz); return Vector((0, fr + .58 * (bk - fr), zz))
    def neck_pt(zz):
        m = (np.abs(z - zz) < .008) & (np.abs(x) < .06 * k)
        return Vector((0, mid(m, 1), zz))
    ze = (eyes[0][0].z + eyes[1][0].z) / 2
    zhead = ze - .064 * k
    J = {}
    zh, zsp, zch, znk = .53 * H, .615 * H, .705 * H, .823 * H
    J['hips'] = (spine_pt(zh), spine_pt(zsp))
    J['spine'] = (spine_pt(zsp), spine_pt(zch))
    J['chest'] = (spine_pt(zch), spine_pt(znk))
    ny = neck_pt(.856 * H).y
    hp = Vector((0, ny - .004 * k, ze - .056 * k))
    J['neck'] = (spine_pt(znk), hp)
    J['head'] = (hp, Vector((0, hp.y, H)))
    arm_info = {}
    for s, sd in ((1, 'L'), (-1, 'R')):
        side = (x * s > .012) & (np.abs(x) < .26 * k)
        def leg(zz, band=.01):
            m = side & (np.abs(z - zz) < band)
            return Vector((mid(m, 0), mid(m, 1), zz))
        kn = leg(.285 * H); hp_ = leg(.455 * H)
        hipj = Vector((hp_.x * .9, hp_.y, .52 * H))
        a_hi = leg(.10 * H); a_lo = leg(.055 * H)
        ankle = Vector((a_lo.x, a_hi.y + .006 * k, .046 * H))
        foot = side & (z < .03 * H)
        tip_y = float(y[foot].min())
        ball = Vector((ankle.x + s * .01 * k, tip_y + .058 * k, .016 * H))
        J['thigh.' + sd] = (hipj, kn); J['shin.' + sd] = (kn, ankle); J['foot.' + sd] = (ankle, ball)
        # arm (A-pose): shoulder from the deltoid, wrist = narrowest section, elbow by proportion
        armside = x * s > 0
        m = armside & (np.abs(z - .812 * H) < .015)
        xo = float((x[m] * s).max())
        shj = Vector((s * (xo - .052 * k), mid(m & (x * s > xo - .09 * k), 1), .80 * H))
        tip = Vector(co[int(np.argmax(x * s))])
        d0 = (tip - shj).normalized(); L = (tip - shj).length
        rel = co - np.array(shj); proj = rel @ np.array(d0)
        perp = np.linalg.norm(rel - np.outer(proj, np.array(d0)), axis=1)
        armv = armside & (perp < .075 * k)
        ts = np.linspace(.30, .97, 48); cents, widths = [], []
        for t in ts:
            mm = armv & (np.abs(proj - t * L) < .007)
            if mm.sum() < 6: cents.append(None); widths.append(9.0); continue
            c = co[mm].mean(axis=0); cents.append(Vector(c))
            widths.append(float(np.percentile(np.linalg.norm(co[mm] - c, axis=1), 90)))
        cand = [(widths[i], i) for i, t in enumerate(ts) if .56 <= t <= .86 and cents[i] is not None]
        wi = min(cand)[1]; wrist = cents[wi]
        target = .555 * (wrist - shj).length; elbow = None
        for i in range(wi + 1):
            if cents[i] is not None and (cents[i] - shj).length >= target: elbow = cents[i]; break
        if elbow is None: elbow = shj.lerp(wrist, .555)
        hand_end = wrist + (tip - wrist) * .8
        J['upperarm.' + sd] = (shj, elbow); J['forearm.' + sd] = (elbow, wrist); J['hand.' + sd] = (wrist, hand_end)
        arm_info[sd] = dict(tip=tip, wrist_w=widths[wi])
    return J, arm_info

BONE_ORDER = ['hips', 'spine', 'chest', 'neck', 'head'] + [b + '.' + s for s in ('L', 'R') for b in ('upperarm', 'forearm', 'hand', 'thigh', 'shin', 'foot')]
PARENT = {'spine': 'hips', 'chest': 'spine', 'neck': 'chest', 'head': 'neck'}
for s in ('L', 'R'):
    PARENT.update({'upperarm.' + s: 'chest', 'forearm.' + s: 'upperarm.' + s, 'hand.' + s: 'forearm.' + s,
                   'thigh.' + s: 'hips', 'shin.' + s: 'thigh.' + s, 'foot.' + s: 'shin.' + s})
RADIUS = {'hips': .15, 'spine': .13, 'chest': .16, 'neck': .05, 'head': .10, 'upperarm': .055, 'forearm': .042, 'hand': .035,
          'thigh': .085, 'shin': .058, 'foot': .042}

def seg(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared)); return (a + ab * t - p).length, t

def nearest_bone(p, J, k):
    for sd, sg in (('L', 1), ('R', -1)):
        if p.x * sg > .2 * k:
            w, e = J['hand.' + sd][0], J['forearm.' + sd][0]
            d = (w - e).normalized()
            if (p - w).length < .2 * k and (p - w).dot(d) > -.015 * k:
                return 'hand.' + sd, max(0.0, min(1.0, (p - w).dot(d) / max(1e-4, (J['hand.' + sd][1] - w).length)))
    best = (9e9, None, 0.0)
    for n in BONE_ORDER:
        if p.x > .02 and n.endswith('.R'): continue
        if p.x < -.02 and n.endswith('.L'): continue
        a, b = J[n]; d, t = seg(p, a, b); d /= RADIUS[n.split('.')[0]] * k
        if d < best[0]: best = (d, n, t)
    return best[1], best[2]

# ------------------------------------------------------------------ clothing regions
def head_frame(co, J, eyes, k):
    ze = (eyes[0][0].z + eyes[1][0].z) / 2
    x, y, z = co[:, 0], co[:, 1], co[:, 2]
    m = (np.abs(z - (ze + .02 * k)) < .01) & (np.abs(x) < .09 * k) & (y > J['neck'][1].y - .2)
    yf, yb = float(y[m].min()), float(y[m].max())
    me_ = (np.abs(z - (ze - .012 * k)) < .012) & (z > J['neck'][1].z)
    hw = float(np.abs(x[me_]).max())
    ears = []
    for s in (1, -1):
        mm = me_ & (x * s > 0)
        i = np.argmax(np.where(mm, x * s, -9)); ears.append(Vector(co[i]))
    return dict(ze=ze, yhc=(yf + yb) / 2, yf=yf, yb=yb, hw=hw, ears=ears, k=k, ztop=float(z.max()))

# height of the hairline above the eyes (m on a 1.75 m body) against the angle around the head (0 = face, 180 = nape)
HAIRLINES = {
    'long': [(0, .070), (14, .068), (30, .061), (48, .048), (60, .032), (68, .016), (74, .004), (80, .002), (90, .016), (104, .012), (116, -.018), (140, -.060), (180, -.072)],
    'bun': [(0, .071), (16, .069), (34, .060), (50, .045), (64, .026), (74, .000), (84, -.012), (96, .014), (112, -.006), (128, -.040), (150, -.062), (180, -.068)],
    'short': [(0, .066), (16, .069), (32, .074), (46, .064), (58, .046), (66, .026), (71, -.004), (76, -.016), (83, -.012), (90, .020), (104, .016), (116, -.010), (130, -.042), (152, -.062), (180, -.066)],
    'buzz': [(0, .064), (18, .066), (34, .071), (46, .060), (56, .044), (64, .028), (69, .002), (74, -.010), (82, -.008), (90, .022), (104, .018), (116, -.004), (130, -.034), (152, -.054), (180, -.058)],
}
def hairline(c, HF, style):
    deg = math.degrees(abs(math.atan2(c.x, -(c.y - HF['yhc'])))); pts = HAIRLINES[style]
    for (a0, h0), (a1, h1) in zip(pts, pts[1:]):
        if a0 <= deg <= a1:
            t = (deg - a0) / (a1 - a0); t = t * t * (3 - 2 * t) * .5 + t * .5
            return HF['ze'] + (h0 + (h1 - h0) * t) * HF['k']
    return HF['ze'] + pts[-1][1] * HF['k']

def hairline_np(x, y, HF, style):
    deg = np.degrees(np.abs(np.arctan2(x, -(y - HF['yhc'])))); pts = HAIRLINES[style]
    A = np.linspace(0, 180, 361); V = np.zeros_like(A)
    for i, a in enumerate(A):
        for (a0, h0), (a1, h1) in zip(pts, pts[1:]):
            if a0 <= a <= a1:
                t = (a - a0) / (a1 - a0); t = t * t * (3 - 2 * t) * .5 + t * .5; V[i] = h0 + (h1 - h0) * t; break
    return HF['ze'] + np.interp(deg, A, V) * HF['k']

def neck_fn(st, J, k, neck_r):
    a, b = J['neck']; u = (b - a).normalized()
    kind = st['neck']
    if kind == 'scoop': r0, dip, back, pw = neck_r + .022 * k, .046 * k, .006 * k, 2.0
    elif kind == 'vee': r0, dip, back, pw = neck_r + .016 * k, .105 * k, .002 * k, 7.0
    else: r0, dip, back, pw = neck_r + .009 * k, .016 * k, .0, 2.0
    def f(p):
        v = p - a; ax = v.dot(u); q = v - u * ax
        th = math.atan2(q.x, -q.y)
        d = (v - u * max(ax, .036 * k * max(0.0, -math.cos(th)))).length      # the collar sits higher at the back of the neck
        rc = r0 + dip * max(0.0, math.cos(th)) ** pw + back * max(0.0, -math.cos(th))
        return d - rc
    return f

def neck_fn_np(P, st, J, k, neck_r):
    """Vectorised neck_fn."""
    a, b = J['neck']; u = np.array((b - a).normalized()); kind = st['neck']
    if kind == 'scoop': r0, dip, back, pw = neck_r + .022 * k, .046 * k, .006 * k, 2.0
    elif kind == 'vee': r0, dip, back, pw = neck_r + .016 * k, .105 * k, .002 * k, 7.0
    else: r0, dip, back, pw = neck_r + .009 * k, .016 * k, .0, 2.0
    v = P - np.array(a); ax = v @ u; q = v - ax[..., None] * u; th = np.arctan2(q[..., 0], -q[..., 1])
    c = np.cos(th); d = np.linalg.norm(v - np.maximum(ax, .036 * k * np.maximum(0, -c))[..., None] * u, axis=-1)
    return d - (r0 + dip * np.maximum(0, c) ** pw + back * np.maximum(0, -c)), th

def measure_neck(co, J, k):
    a, b = J['neck']; u = (b - a).normalized(); mid = a.lerp(b, .45)
    rel = co - np.array(mid); ax = rel @ np.array(u)
    m = np.abs(ax) < .012 * k
    perp = rel[m] - np.outer(ax[m], np.array(u))
    d = np.linalg.norm(perp, axis=1)
    d = d[d < .1 * k]
    return float(np.median(d)) if d.size else .055 * k

def grad(fn, p, h=1e-3):
    return Vector(((fn(p + Vector((h, 0, 0))) - fn(p - Vector((h, 0, 0)))) / (2 * h),
                   (fn(p + Vector((0, h, 0))) - fn(p - Vector((0, h, 0)))) / (2 * h),
                   (fn(p + Vector((0, 0, h))) - fn(p - Vector((0, 0, h)))) / (2 * h)))

def plane_fn(J, bone, t):
    a, b = J[bone]; d = (b - a).normalized(); p0 = a + (b - a) * t
    return lambda q: (q - p0).dot(d)

def seg_dist(p, ab):
    a, b = ab; d = b - a; t = max(0.0, min(1.0, (p - a).dot(d) / max(1e-9, d.length_squared))); return (a + d * t - p).length

# ------------------------------------------------------------------ faces
def face_landmarks(hco, eyes, HF, k):
    x, y, z = hco[:, 0], hco[:, 1], hco[:, 2]
    ze = HF['ze']; ye = (eyes[0][0].y + eyes[1][0].y) / 2
    m = (np.abs(x) < .0022) & (y < ye) & (z > ze - .14 * k) & (z < ze + .01)
    zz, yy = z[m], y[m]
    bins = np.arange(ze - .14 * k, ze + .01, .001)
    prof = np.full(len(bins), np.nan)
    idx = np.clip(((zz - bins[0]) / .001).astype(int), 0, len(bins) - 1)
    for i, yv in zip(idx, yy):
        if np.isnan(prof[i]) or yv < prof[i]: prof[i] = yv
    good = ~np.isnan(prof); prof = np.interp(bins, bins[good], prof[good])
    prof = np.convolve(np.pad(prof, 1, mode='edge'), np.ones(3) / 3, mode='valid')
    def argin(lo, hi, fn):
        mm = (bins >= lo) & (bins <= hi); ii = np.where(mm)[0]; return bins[ii[fn(prof[ii])]]
    znt = argin(ze - .075 * k, ze - .02 * k, np.argmin)
    zul = argin(znt - .042 * k, znt - .016 * k, np.argmin)
    zll = argin(zul - .03 * k, zul - .007 * k, np.argmin)
    zm = argin(zll, zul, np.argmax)
    if not (ze - .095 * k < zm < ze - .05 * k): log('mouth detection off, using proportions', zm); zm = ze - .073 * k
    zch = argin(zm - .06 * k, zm - .025 * k, np.argmin)
    at = lambda q: float(np.interp(q, bins, prof))
    # the lowest point of the chin
    cm = (np.abs(x) < .006 * k) & (y < at(zch) + .03 * k) & (z > zch - .05 * k)
    zbot = float(z[cm].min()) if cm.any() else zch - .015 * k
    return dict(znt=znt, zm=zm, ym=at(zm), zchin=zch, ze=ze, ye=ye, ynt=at(znt), ych=at(zch), zul=zul, zll=zll, zbot=zbot, yn=at(ze - .004 * k))

def close_lips(objs, hi, FL, k):
    """The sculpt's lips stand slightly apart: bring them together along the mouth line."""
    co = mesh_co(hi.data); zm, ym = FL['zm'], FL['ym']; m = (np.abs(co[:, 0]) < .030 * k) & (np.abs(co[:, 2] - zm) < .0085 * k) & (co[:, 1] < ym + .016 * k); P = co[m]
    xs = np.linspace(-.027 * k, .027 * k, 37); zl = []
    for xc in xs:
        q = P[np.abs(P[:, 0] - xc) < .0011 * k]
        if len(q) < 12: zl.append(np.nan); continue
        zb = np.arange(zm - .006 * k, zm + .006 * k, .0005 * k); pr = np.array([q[np.abs(q[:, 2] - zz) < .0006 * k, 1].min() if (np.abs(q[:, 2] - zz) < .0006 * k).any() else -9 for zz in zb]); zl.append(float(zb[int(np.argmax(pr))]))
    zl = np.array(zl); g = ~np.isnan(zl); zl = np.interp(xs, xs[g], zl[g]) if g.any() else np.full(len(xs), zm); zl = np.convolve(np.pad(zl, 3, mode='edge'), np.ones(7) / 7, mode='valid')
    amt = .0019 * k
    for ob in objs:
        co = mesh_co(ob.data); sel = np.where((np.abs(co[:, 0]) < .030 * k) & (np.abs(co[:, 2] - zm) < .012 * k) & (co[:, 1] < ym + .012 * k))[0]; q = co[sel]
        dz = q[:, 2] - np.interp(q[:, 0], xs, zl); w = np.exp(-(dz / (.0042 * k)) ** 2) * _sstep(.030 * k, .0262 * k, np.abs(q[:, 0])) * _sstep(ym + .012 * k, ym + .007 * k, q[:, 1])
        co[sel, 2] -= np.sign(dz) * np.minimum(np.abs(dz) + .0005 * k, amt) * w; set_co(ob.data, co)          # past the line by half a millimetre: the lips overlap
    FL['mouth_line'] = (xs, zl); log('lips closed')

def mouth_plug(C, hi):
    """A thin strip right behind the mouth line: whatever gap is left between the lips shows dark red-brown flesh, never a hole."""
    k = C.k; xs, zl = C.mouth_line; co = mesh_co(hi.data); ym = C.FL['ym']; xw = (.0228 if C.st['female'] else .0268) * k; X = np.linspace(-xw, xw, 25); Zc = np.interp(X, xs, zl); Y = []
    m = (np.abs(co[:, 0]) < .032 * k) & (np.abs(co[:, 2] - C.FL['zm']) < .012 * k) & (co[:, 1] < ym + .018 * k); P = co[m]
    for x, z in zip(X, Zc):
        q = P[(np.abs(P[:, 0] - x) < .0014 * k) & (np.abs(P[:, 2] - z) < .0024 * k), 1]; Y.append(np.percentile(q, 30) if len(q) > 6 else np.nan)
    Y = np.array(Y); g = ~np.isnan(Y); Y = np.interp(X, X[g], Y[g]); Y = np.convolve(np.pad(Y, 2, mode='edge'), np.ones(5) / 5, mode='valid') + (.0007 + (.0016 if C.st['female'] else .0010) * _sstep(.75 * xw, xw, np.abs(X))) * k
    bm = bmesh.new(); rows = [[bm.verts.new((x, y + .0006 * k * abs(s), z + s * .0026 * k)) for s in (-1, 0, 1)] for x, y, z in zip(X, Y, Zc)]
    for r0, r1 in zip(rows, rows[1:]):
        for j in range(2):
            f = bm.faces.new((r0[j], r1[j], r1[j + 1], r0[j + 1])); f.smooth = True; f.normal_update()
            if f.normal.y > 0: f.normal_flip()
    ob = bm_to_obj(bm, 'MouthPlug'); simple_attrs(ob, SKIN, 1, skip=1); mesh_attr_int(ob, 'trim', 21); ob.vertex_groups.new(name='head').add(list(range(len(ob.data.vertices))), 1.0, 'REPLACE'); return ob

GAZE = math.radians(7.0)            # the eyes look slightly down
def lid_angles(bvh, c, r):
    """Elevation of the upper and lower lid margin over the middle of the eye (radians)."""
    up, lo = [], []
    for th in np.linspace(-.22, .22, 9):
        def probe(ph):
            d = Vector((math.sin(th) * math.cos(ph), -math.cos(th) * math.cos(ph), math.sin(ph))); hit = bvh.ray_cast(c + d * r * 3, -d, r * 2.2)
            return hit[0] is not None and (hit[0] - c).length > r * 1.004
        u = next((i * .01 for i in range(0, 110) if probe(i * .01)), None); l = next((-i * .01 for i in range(0, 110) if probe(-i * .01)), None)
        if u is not None and l is not None: up.append(u); lo.append(l)
    return (float(np.median(up)), float(np.median(lo))) if up else (.40, -.45)

def fit_lids(objs, eyes, k):
    """Lower the upper lids until they cover about 1.5 mm of the iris of the lowered gaze, and bring the lower lids up to its edge."""
    me = objs[0].data; bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons]); c, r = eyes[0]
    u, l = lid_angles(bvh, c, r); tu = .47 - GAZE - .0015 * k / r; tl = -.47 - GAZE + .0003 * k / r
    du = min(.24, max(0.0, u - tu)); dl = min(.12, max(0.0, tl - l)); lower_lids(objs, eyes, k, math.degrees(du)); raise_lids(objs, eyes, k, math.degrees(dl))
    log('lids: margins %.1f / %.1f deg, targets %.1f / %.1f, moved %.1f / %.1f' % tuple(math.degrees(q) for q in (u, l, tu, tl, du, dl)))

def raise_lids(objs, eyes, k, deg):
    for ob in objs:
        co = mesh_co(ob.data)
        for c, r in eyes:
            d = co - np.array(c); dist = np.linalg.norm(d, axis=1); sel = np.where((dist < r * 1.6) & (d[:, 1] < r * .35))[0]; q = d[sel]
            ph = np.arctan2(q[:, 2], -q[:, 1]); rr = np.hypot(q[:, 2], q[:, 1])
            w = _sstep(-.12, -.40, ph) * (1 - _sstep(-.62, -1.05, ph)) * (1 - _sstep(r * .75, r * 1.15, np.abs(q[:, 0]))) * (1 - _sstep(r * 1.20, r * 1.55, dist[sel]))
            p2 = ph + math.radians(deg) * w; q[:, 2], q[:, 1] = np.sin(p2) * rr, -np.cos(p2) * rr; co[sel] = q + np.array(c)
        set_co(ob.data, co)

def lower_lids(objs, eyes, k, deg):
    """Relaxed upper lids: rotate them down over the eyeball (the sculpt stares a little)."""
    for ob in objs:
        co = mesh_co(ob.data)
        for c, r in eyes:
            d = co - np.array(c); dist = np.linalg.norm(d, axis=1); sel = np.where((dist < r * 1.75) & (d[:, 1] < r * .35))[0]; q = d[sel]
            ph = np.arctan2(q[:, 2], -q[:, 1]); rr = np.hypot(q[:, 2], q[:, 1])
            w = _sstep(.02, .30, ph) * (1 - _sstep(.48, 1.05, ph)) * (1 - _sstep(r * .80, r * 1.25, np.abs(q[:, 0]))) * (1 - _sstep(r * 1.22, r * 1.70, dist[sel]))
            p2 = ph - math.radians(deg) * w; q[:, 2], q[:, 1] = np.sin(p2) * rr, -np.cos(p2) * rr; co[sel] = q + np.array(c)
        set_co(ob.data, co)

def morph_face(objs, spec, FL, HF, eyes, k):
    """Gentle sculpt changes: proportions of jaw, chin, brow, nose, cheeks, lips. Same smooth field for cage and sculpt."""
    if not spec: return
    q = lambda n: spec.get(n, 0) * .001 * k
    ze, ye, znt, ynt, zm, ym, zch, ych = (FL[n] for n in ('ze', 'ye', 'znt', 'ynt', 'zm', 'ym', 'zchin', 'ych'))
    for ob in objs:
        co = mesh_co(ob.data); sel = np.where((co[:, 2] > zch - .06 * k) & (co[:, 1] < HF['yhc'] + .05 * k))[0]
        x, y, z = co[sel, 0], co[sel, 1], co[sel, 2]; ax = np.abs(x); sg = x / (ax + .0035 * k); d = np.zeros((len(sel), 3))
        def G(cx, cy, cz, sx, sy, sz): return np.exp(-(((ax - cx * k) / (sx * k)) ** 2 + ((y - cy) / (sy * k)) ** 2 + ((z - cz) / (sz * k)) ** 2))
        low = _sstep(zm + .006 * k, zch, z) * _sstep(ye + .075 * k, ye + .02 * k, y)
        w = G(.058, ye + .072 * k, zm + .002 * k, .030, .042, .030); d[:, 0] += sg * w * q('jaw_w'); d[:, 2] -= w * q('jaw_w') * .25
        d[:, 2] -= low * q('jaw_down')
        w = G(0, ych + .004 * k, zch - .004 * k, .030, .024, .020); d[:, 1] -= w * q('chin_fwd')
        w = G(.019, ych + .010 * k, zch - .002 * k, .016, .024, .020); d[:, 0] += sg * w * q('chin_w')
        w = G(.026, ye - .012 * k, ze + .021 * k, .024, .020, .010); d[:, 1] -= w * q('brow'); d[:, 2] -= w * q('brow') * .35
        w = G(0, FL['yn'], ze - .012 * k, .0085, .022, .020); d[:, 1] -= w * q('nose_bridge')
        w = G(.0155, ynt + .016 * k, znt - .003 * k, .009, .015, .011); d[:, 0] += sg * w * q('nose_w')
        w = G(0, ynt + .004 * k, znt - .001 * k, .019, .022, .017); d[:, 2] -= w * q('nose_len'); d[:, 2] += w * q('nose_up'); d[:, 1] -= w * q('nose_len') * .4
        w = G(.056, ye + .016 * k, ze - .027 * k, .022, .030, .017); d[:, 0] += sg * w * q('cheekbone') * .9; d[:, 1] -= w * q('cheekbone') * .5
        w = G(.046, ye + .028 * k, zm + .014 * k, .020, .030, .022); d[:, 0] += sg * w * q('cheek'); d[:, 1] -= w * q('cheek') * .35
        gap = np.clip(np.abs(z - zm) / (.0032 * k), 0, 1)
        w = G(0, ym, zm + .0052 * k, .019, .012, .0055); d[:, 1] -= w * q('lip_full'); d[:, 2] += w * gap * q('lip_full') * .45
        w = G(0, ym, zm - .0070 * k, .018, .012, .0065); d[:, 1] -= w * q('lip_full') * 1.1; d[:, 2] -= w * gap * q('lip_full') * .5
        w = G(.0245, ym + .007 * k, zm, .011, .014, .010); d[:, 0] += sg * w * q('mouth_w')
        d[:, 0] += sg * q('head_w') * _sstep(.015 * k, .05 * k, ax) * _sstep(zch - .02 * k, zm, z)
        for c, r in eyes:                                                   # the lids must keep hugging the eyeball
            dist = np.linalg.norm(co[sel] - np.array(c), axis=1); d *= _sstep(r * 1.12, r * 2.1, dist)[:, None]
        co[sel] += d; set_co(ob.data, co)
        log('face morph', ob.name, 'max %.1f mm' % (np.linalg.norm(d, axis=1).max() * 1000))

# ------------------------------------------------------------------ garments: cut from the body surface, shaped, then simulated as cloth
def cut_fn(bm, fn, sel, hem_id=0, snap=.32):
    """Cut the mesh along the surface fn(p) = 0 and drop the negative side, looking only at faces for which sel(f) holds.
    Vertices close to the cut are pulled onto it first, so the border is exact and has no slivers."""
    hl = bm.verts.layers.int.get('hem') or bm.verts.layers.int.new('hem')
    faces = [f for f in bm.faces if sel(f)]
    val = {}
    for f in faces:
        for v in f.verts:
            if v not in val: val[v] = fn(v.co)
    mv = {}
    for v, a in val.items():
        best = None
        for e in v.link_edges:
            o = e.other_vert(v)
            if o in val and a * val[o] < 0:
                t = a / (a - val[o])
                if t < snap and (best is None or t < best[0]): best = (t, o)
        if best: mv[v] = v.co.lerp(best[1].co, best[0])
    for v, c in mv.items(): v.co = c; val[v] = 0.0
    es = {e for f in faces for e in f.edges}
    for e in list(es):
        a, b = e.verts
        if val[a] * val[b] < 0:
            t = val[a] / (val[a] - val[b]); va = val[a]
            ne, nv = bmesh.utils.edge_split(e, a, t); val[nv] = 0.0
    todo = list(faces); out = []
    while todo:
        f = todo.pop()
        vs = list(f.verts); s = [val.get(v, 0.0) for v in vs]
        if max(s) > 0 and min(s) < 0:
            z = [i for i, q in enumerate(s) if q == 0]; n = len(vs); done = False
            for i in range(len(z)):
                for j in range(i + 1, len(z)):
                    a, b = z[i], z[j]
                    if b - a < 2 or (a == 0 and b == n - 1): continue
                    s1, s2 = s[a + 1:b], s[b + 1:] + s[:a]
                    if s1 and s2 and (max(s1) <= 0 or min(s1) >= 0) and (max(s2) <= 0 or min(s2) >= 0):
                        nf, _ = bmesh.utils.face_split(f, vs[a], vs[b]); out += [f, nf]; done = True; break
                if done: break
            if not done: out.append(f)
        else: out.append(f)
    dead = [f for f in out if f.is_valid and sum(val.get(v, 0.0) for v in f.verts) <= 0]
    for v, a in val.items():
        if a == 0.0 and v.is_valid: v[hl] = hem_id
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    return len(dead)

def drop_small_parts(bm, frac=.2):
    """Keep only the big connected pieces (cuts can leave crumbs)."""
    seen = set(); parts = []
    for f in bm.faces:
        if f in seen: continue
        st_, comp = [f], []
        seen.add(f)
        while st_:
            g = st_.pop(); comp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen: seen.add(h); st_.append(h)
        parts.append(comp)
    if not parts: return
    m = max(len(p) for p in parts)
    dead = [f for p in parts if len(p) < frac * m for f in p]
    if dead: bmesh.ops.delete(bm, geom=dead, context='FACES')

def radial_drape(bm, verts, axis_xy, z0, z1, slope, ease, weight, NA=56, NZ=40, smooth=5):
    """Cloth hangs: around a vertical-ish axis the fabric keeps the radius it has higher up and leans in only slowly."""
    if not verts: return
    R_ = np.zeros((NZ, NA)); zi = lambda z: (z - z0) / (z1 - z0) * (NZ - 1)
    for v in verts:
        ax, ay = axis_xy(v.co.z); x, y = v.co.x - ax, v.co.y - ay; r = math.hypot(x, y)
        i = int(round(zi(v.co.z))); j = int((math.atan2(x, -y) / (2 * math.pi) + 1) * NA) % NA
        for ii in (i - 1, i, i + 1):
            if 0 <= ii < NZ:
                for jj in (j - 1, j, j + 1): R_[ii, jj % NA] = max(R_[ii, jj % NA], r)
    for _ in range(8):
        z = R_ == 0
        if not z.any(): break
        R_ = np.where(z, np.maximum(np.maximum(np.roll(R_, 1, 1), np.roll(R_, -1, 1)), np.maximum(np.vstack([R_[:1], R_[:-1]]), np.vstack([R_[1:], R_[-1:]]))), R_)
    H_ = R_.copy(); dz = (z1 - z0) / (NZ - 1)
    for i in range(NZ - 2, -1, -1): H_[i] = np.maximum(R_[i], H_[i + 1] - dz * slope)
    for _ in range(smooth): H_ = (np.roll(H_, 1, 1) + 2 * H_ + np.roll(H_, -1, 1)) / 4
    for _ in range(3): H_ = (np.vstack([H_[:1], H_[:-1]]) + 2 * H_ + np.vstack([H_[1:], H_[-1:]])) / 4
    for v in verts:
        ax, ay = axis_xy(v.co.z); x, y = v.co.x - ax, v.co.y - ay; r = math.hypot(x, y)
        if r < 1e-4: continue
        fi = max(0.0, min(NZ - 1.001, zi(v.co.z))); fa = (math.atan2(x, -y) / (2 * math.pi) + 1) * NA % NA - .5
        i0 = int(fi); j0 = int(math.floor(fa)); ti, tj = fi - i0, fa - j0
        h = (H_[i0, j0 % NA] * (1 - tj) + H_[i0, (j0 + 1) % NA] * tj) * (1 - ti) + (H_[i0 + 1, j0 % NA] * (1 - tj) + H_[i0 + 1, (j0 + 1) % NA] * tj) * ti
        w = weight(v); nr = max(r, r + (h + ease - r) * w)
        v.co.x = ax + x * nr / r; v.co.y = ay + y * nr / r

def relax_cloth(bm, body_bvh, off, iters=12, lam=.5, pin=lambda v: 0.0):
    """Taut fabric: smooth it (it bridges hollows) but keep it off(v) outside the body."""
    for it in range(iters):
        new = {}
        for v in bm.verts:
            if v.is_boundary:
                nb = [e.other_vert(v) for e in v.link_edges if e.is_boundary]
                if len(nb) != 2: continue
                new[v] = v.co.lerp((nb[0].co + nb[1].co) / 2, lam * .4)
            else:
                nb = [e.other_vert(v).co for e in v.link_edges]; c = Vector()
                for q in nb: c += q
                new[v] = v.co.lerp(c / len(nb), lam)
        for v, c in new.items(): v.co = v.co.lerp(c, 1 - pin(v))
        for v in bm.verts:
            loc, n, idx, d = body_bvh.find_nearest(v.co)
            if loc is None: continue
            s = (v.co - loc).dot(n); o = off(v)
            if s < o: v.co += n * (o - s) * .9

def subsurf(ob, lv, simple=False):
    m = ob.modifiers.new('Sub', 'SUBSURF'); m.levels = lv; m.render_levels = lv
    if simple: m.subdivision_type = 'SIMPLE'
    m.boundary_smooth = 'ALL'
    apply_mods(ob)

def add_collider(ob, thick=.002, friction=8):
    m = ob.modifiers.new('Coll', 'COLLISION'); s = ob.collision if hasattr(ob, 'collision') and ob.collision else m.settings
    s.thickness_outer = thick; s.thickness_inner = .02; s.cloth_friction = friction; s.use_culling = True
    return m

def simulate_cloth(sc, ob, pin, frames=40, mass=.18, tension=20, shear=6, bend=.4, shrink=(0, -.03), grow=None, dist=.0025, quality=6, damp=8, self_col=False, air=1.2, gravity=1.0):
    """Run Blender's cloth solver on ob (object with a vertex-weight pin dict) and freeze the result."""
    cd = os.environ.get('PEOPLE_SIMCACHE'); cf = None
    if cd:                                                              # optional: reuse a result computed from exactly the same input
        import hashlib
        os.makedirs(cd, exist_ok=True); md = hashlib.md5(); md.update(np.round(mesh_co(ob.data), 5).tobytes()); md.update(np.round(np.asarray(pin, float), 4).tobytes())
        if grow is not None: md.update(np.round(np.asarray(grow, float), 4).tobytes())
        for o in sc.objects:
            if any(m.type == 'COLLISION' for m in o.modifiers): md.update(np.round(mesh_co(o.data), 5).tobytes())
        md.update(repr((frames, mass, tension, shear, bend, shrink, round(dist, 6), quality, damp, air, gravity)).encode()); cf = os.path.join(cd, md.hexdigest() + '.npy')
        if os.path.exists(cf): ob.data.vertices.foreach_set('co', np.load(cf).ravel()); ob.data.update(); log('cloth', ob.name, 'from cache'); return True
    vg = ob.vertex_groups.new(name='_pin')
    for i, w in enumerate(pin):
        if w > 0: vg.add([i], float(w), 'REPLACE')
    m = ob.modifiers.new('Cloth', 'CLOTH'); s = m.settings; c = m.collision_settings
    s.quality = quality; s.mass = mass; s.air_damping = air
    s.tension_stiffness = s.compression_stiffness = tension; s.shear_stiffness = shear; s.bending_stiffness = bend
    s.tension_damping = s.compression_damping = s.shear_damping = damp; s.bending_damping = .5
    s.vertex_group_mass = '_pin'; s.pin_stiffness = 1.0; s.shrink_min, s.shrink_max = shrink; s.effector_weights.gravity = gravity
    gg = None
    if grow is not None:                                                # grow: 0 = cut to size, 1 = the most surplus fabric
        gg = ob.vertex_groups.new(name='_grow')
        for i, w in enumerate(grow):
            if w > 0: gg.add([i], float(w), 'REPLACE')
        s.vertex_group_shrink = '_grow'
    c.use_collision = True; c.distance_min = dist; c.collision_quality = 4; c.use_self_collision = self_col
    if self_col: c.self_distance_min = dist * .8; c.self_friction = 5
    m.point_cache.frame_start = 1; m.point_cache.frame_end = frames + 1
    sc.frame_start, sc.frame_end = 1, frames + 1
    t = time.time()
    for f in range(1, frames + 2): sc.frame_set(f)
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg); n = len(ob.data.vertices); a = np.empty(n * 3); ev.data.vertices.foreach_get('co', a); a = a.reshape(-1, 3)
    b0 = mesh_co(ob.data); mvd = np.linalg.norm(a - b0, axis=1)
    ob.modifiers.remove(m); ob.vertex_groups.remove(vg); sc.frame_set(1)
    if gg: ob.vertex_groups.remove(gg)
    bad = not np.isfinite(a).all() or mvd.max() > .25
    log('cloth', ob.name, n, 'verts, %d frames' % frames, '%.1fs' % (time.time() - t), 'moved mean %.1f mm max %.1f mm' % (mvd.mean() * 1000, mvd.max() * 1000), 'REJECTED' if bad else '')
    if not bad: ob.data.vertices.foreach_set('co', a.ravel()); ob.data.update()
    if cf and not bad: np.save(cf, a.astype(np.float32))
    return not bad

def straighten_hems(ob, k, skirt=False):
    """Iron the free edges of a simulated garment: every border becomes a smooth closed curve, and all but the neckline lie
    (almost) in one plane. The fabric next to the edge follows."""
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.verts.ensure_lookup_table(); loops = [[v.index for v in lp] for lp in boundary_loops(bm) if len(lp) > 16]; bm.free()
    co = mesh_co(ob.data); D = np.zeros_like(co); W = np.zeros(len(co)); top = max(loops, key=lambda l: co[l, 2].mean())
    for lp in loops:
        P = co[lp]; seg_ = np.linalg.norm(np.roll(P, -1, 0) - P, axis=1); s = np.concatenate([[0], np.cumsum(seg_)]); Lp = s[-1]; s = s[:-1] / Lp; n = 256; g = np.arange(n) / n
        R = np.stack([np.interp(g, np.append(s, 1.0), np.append(P[:, a], P[0, a])) for a in range(3)], 1); neck = lp is top
        M = 9 if neck else (12 if skirt and P[:, 2].mean() < co[:, 2].mean() else 3); F = np.fft.rfft(R, axis=0); F[M + 1:] = 0
        if not neck:                                                        # flatten out of the best-fit plane, keeping a gentle tilt and front/back difference
            Q = np.fft.irfft(F, n, axis=0); c = Q.mean(0); _, _, Vt = np.linalg.svd(Q - c); a = Vt[2]; off = (Q - c) @ a; fo = np.fft.rfft(off); fo[2:] *= .25; fo[4:] = 0; Q = Q + np.outer(np.fft.irfft(fo, n) - off, a)
        else: Q = np.fft.irfft(F, n, axis=0)
        T = np.stack([np.interp(s, np.append(g, 1.0), np.append(Q[:, a], Q[0, a])) for a in range(3)], 1); d = T - P; kd = KDTree(len(lp))
        for i, p in enumerate(P): kd.insert(Vector(p), i)
        kd.balance(); rad = .038 * k
        lo, hi = P.min(0) - rad, P.max(0) + rad
        for i in np.nonzero(((co > lo) & (co < hi)).all(1))[0]:
            _, j, dist = kd.find(Vector(co[i]))
            if dist < rad:
                w = (1 - dist / rad) ** 2 * (1 + 2 * dist / rad)
                if w > W[i]: W[i] = w; D[i] = d[j] * w
    set_co(ob.data, co + D); log('hems straightened', ob.name, len(loops), 'max %.1f mm' % (np.linalg.norm(D, axis=1).max() * 1000))

def clear_of(ob, me, gap, smooth=6):
    """Start the solver with every cloth vertex safely outside the collider (subdivision pulls the cloth inwards on
    shoulders and hips; vertices that start inside the collision margin would crumple)."""
    bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons]); co = mesh_co(ob.data); E = np.array([e.vertices[:] for e in ob.data.edges]); tot = 0
    for rnd_ in range(2):
        D = np.zeros_like(co); need = np.zeros(len(co))
        for i, c in enumerate(co):
            loc, n, _, d = bvh.find_nearest(Vector(c), .04)
            if loc is None: continue
            s = (Vector(c) - loc).dot(n)
            if s < gap: D[i] = np.array(n) * (gap - s); need[i] = gap - s
        tot = max(tot, int((need > 1e-5).sum())); S_ = D.copy()
        for _ in range(smooth):                                             # spread the push so that no bumps appear
            acc = S_.copy(); cnt = np.ones(len(co)); np.add.at(acc, E[:, 0], S_[E[:, 1]]); np.add.at(acc, E[:, 1], S_[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1); S_ = acc / cnt[:, None]
            m = np.linalg.norm(S_, axis=1) < np.linalg.norm(D, axis=1); S_[m] = D[m]
        co += S_
    set_co(ob.data, co); log('cleared', ob.name, tot, 'vertices that started inside the collision margin')

def match_weights(ob, src, z0, z1, amount=1.0, soften=0):
    """Below z0 ob takes the weights of the nearest points of src, above z1 it keeps its own: two layers of cloth that lie
    on each other must move together."""
    W = weight_matrix(ob); Ws = weight_matrix(src); gi = {g.name: g.index for g in ob.vertex_groups}; gs_ = {g.name: g.index for g in src.vertex_groups}; co = mesh_co(ob.data); t = np.asarray(sstep(z1, z0, co[:, 2]))
    arm = sum(W[:, gi[n]] for n in gi if n.split('.')[0] in ('upperarm', 'forearm', 'hand')); t = t * (arm < .25) * amount             # sleeves hang beside the hips but belong to the arms
    cols = [(gi[n], gs_[n]) for n in gi if n in gs_]
    kd = KDTree(len(src.data.vertices))
    for v in src.data.vertices: kd.insert(v.co, v.index)
    kd.balance()
    for i in np.nonzero(t > 0)[0]:
        acc = np.zeros(W.shape[1]); q = 0.0
        for _, j, d in kd.find_n(Vector(co[i]), 4):
            w = 1 / (d + .003); q += w
            for a, b in cols: acc[a] += Ws[j, b] * w
        W[i] = W[i] * (1 - t[i]) + acc / q * t[i]
    E = np.array([e.vertices[:] for e in ob.data.edges]); low = (t > 0)
    for _ in range(soften):                                                 # even along the hem
        A_ = W.copy(); c_ = np.ones(len(W)); np.add.at(A_, E[:, 0], W[E[:, 1]]); np.add.at(A_, E[:, 1], W[E[:, 0]]); np.add.at(c_, E[:, 0], 1); np.add.at(c_, E[:, 1], 1); W = np.where(low[:, None] & (arm < .25)[:, None], A_ / c_[:, None], W)
    W /= np.maximum(1e-6, W.sum(1, keepdims=True)); set_weight_matrix(ob, W)

def collider_from(me, name, thick=.002, friction=6):
    ob = link(bpy.data.objects.new(name, me)); ob.vertex_groups.clear(); add_collider(ob, thick, friction); return ob

def drop_collider(ob):
    for m in list(ob.modifiers):
        if m.type == 'COLLISION': ob.modifiers.remove(m)

def garment_decimate(ob, tris):
    """Game-resolution garment: the free edges are thinned out evenly and smoothed first and then left alone, so that hems
    stay clean; the rest collapses where the cloth is flat."""
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    bm = bmesh.new(); bm.from_mesh(ob.data); es = []
    for lp in boundary_loops(bm):
        if len(lp) < 24: continue
        for i in range(0, len(lp) - 1, 2):
            e = bm.edges.get((lp[i], lp[i + 1]))
            if e and e.is_boundary: es.append(e)
    if es: bmesh.ops.collapse(bm, edges=es, uvs=True)
    for _ in range(2):
        new = {}
        for lp in boundary_loops(bm):
            m = len(lp)
            for i, v in enumerate(lp): new[v] = v.co.lerp((lp[i - 1].co + lp[(i + 1) % m].co) / 2, .35)
        for v, c in new.items(): v.co = c
    w = bm.verts.layers.float.new('decw')
    for v in bm.verts: v[w] = 0.0 if v.is_boundary else 1.0
    bm.to_mesh(ob.data); bm.free()
    m = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if m > tris:
        a = np.empty(len(ob.data.vertices), np.float32); ob.data.attributes['decw'].data.foreach_get('value', a); vg = ob.vertex_groups.new(name='_dec'); vg.add([int(i) for i in np.nonzero(a > .5)[0]], 1.0, 'REPLACE')
        dm = ob.modifiers.new('Dec', 'DECIMATE'); dm.ratio = tris / m; dm.use_collapse_triangulate = True; dm.vertex_group = '_dec'; dm.vertex_group_factor = 1.0
        apply_mods(ob); ob.vertex_groups.remove(ob.vertex_groups['_dec'])
    log('garment', ob.name, n, '->', sum(len(p.vertices) - 2 for p in ob.data.polygons), 'tris')

def add_hems(ob, depth=.016, thick=.0022, skip=None, sharp=True, up=None):
    """Fold every free edge inwards: a rim as thick as the doubled cloth and an inside that runs back up, so that nobody can
    look into an empty shell. New faces are flagged newuv (own UVs) and lodskip (far LODs do without the inside)."""
    bm = bmesh.new(); bm.from_mesh(ob.data); bm.normal_update()
    nu = bm.faces.layers.int.get('newuv') or bm.faces.layers.int.new('newuv'); ls = bm.faces.layers.int.get('lodskip') or bm.faces.layers.int.new('lodskip')
    dl = bm.verts.layers.deform.verify(); layers = [bm.verts.layers.float_vector.get('p0'), bm.verts.layers.float_vector.get('n0')]
    be = [e for e in bm.edges if e.is_boundary and not (skip and skip(e))]
    bv = {v for e in be for v in e.verts}; R1, R2 = {}, {}
    for v in bv:
        nb = [e.other_vert(v).co for e in v.link_edges if e in set() or e.is_boundary]
        t = (nb[0] - nb[1]).normalized() if len(nb) == 2 else Vector((1, 0, 0))
        n = v.normal; inn = Vector()
        for e in v.link_edges:
            if not e.is_boundary: inn += (e.other_vert(v).co - v.co).normalized()
        if inn.length < 1e-6:
            for f in v.link_faces: inn += f.calc_center_median() - v.co
        inn -= t * inn.dot(t); inn -= n * inn.dot(n); inn = inn.normalized() if inn.length > 1e-6 else Vector((0, 0, 1))
        if up and v.co.z < up[0]: inn = Vector((0, 0, 1))
        a = bm.verts.new(v.co - n * thick + inn * thick * .25); b = bm.verts.new(v.co + inn * depth - n * thick * 1.5)
        for q in (a, b):
            for k_, w in v[dl].items(): q[dl][k_] = w
            for l in layers:
                if l: q[l] = v[l]
        R1[v], R2[v] = a, b
    ref = BVHTree.FromBMesh(bm)
    for v in bv:                                                             # the inside must stay inside
        loc, n_, _, _ = ref.find_nearest(R2[v].co)
        if loc is not None and (R2[v].co - loc).dot(n_) > -thick * .8: R2[v].co = loc - n_ * thick
    cnt = 0
    for e in be:
        f = e.link_faces[0]; l = next(l for l in f.loops if l.edge == e); a, b = l.vert, l.link_loop_next.vert
        for q in ((b, a, R1[a], R1[b]), (R1[b], R1[a], R2[a], R2[b])):
            try: nf = bm.faces.new(q)
            except ValueError: continue
            nf[nu] = 1; nf.smooth = True; cnt += 1
            nf[ls] = 1 if q[0] in R1.values() or R1[b] is q[0] else 0
        if sharp: e.smooth = False
    bm.normal_update(); bm.to_mesh(ob.data); bm.free()
    return cnt

def mesh_attr_int(ob, name, value, domain='FACE'):
    at = ob.data.attributes.get(name) or ob.data.attributes.new(name, 'INT', domain)
    n = len(ob.data.polygons) if domain == 'FACE' else len(ob.data.vertices)
    at.data.foreach_set('value', [value] * n)

def weight_matrix(ob):
    W = np.zeros((len(ob.data.vertices), len(ob.vertex_groups)))
    for v in ob.data.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    return W

def set_weight_matrix(ob, W, names=None):
    for g in list(ob.vertex_groups) if names is not None else []: ob.vertex_groups.remove(g)
    if names is not None:
        for n in names: ob.vertex_groups.new(name=n)
    allv = list(range(len(ob.data.vertices)))
    for g in ob.vertex_groups:
        g.remove(allv)
        col = W[:, g.index]
        for i in np.nonzero(col > 1e-4)[0]: g.add([int(i)], float(col[i]), 'REPLACE')

def clean_weights(body, J, k):
    """Bone heat on the bare body, tidied: arms do not pull on the trunk (the hands hang beside the hips), the trunk does not
    pull on the arms, left and right legs do not mix. Every garment inherits these weights through its vertices."""
    W = weight_matrix(body); names = [g.name for g in body.vertex_groups]; gi = {n: i for i, n in enumerate(names)}; co = mesh_co(body.data)
    lab = [nearest_bone(Vector(c), J, k)[0] for c in co]; base = [b.split('.')[0] for b in lab]
    arm_v = np.array([b in ('upperarm', 'forearm', 'hand') for b in base]); leg_v = np.array([b in ('thigh', 'shin', 'foot') for b in base])
    col = lambda *bs: [gi[n] for n in names if n.split('.')[0] in bs]
    top = J['upperarm.L'][0].z - .09 * k
    W[np.ix_(arm_v, col('hips', 'spine', 'thigh', 'shin', 'foot', 'head', 'neck'))] = 0
    t = ~arm_v; W[np.ix_(t, col('forearm', 'hand'))] = 0
    W[np.ix_(t, col('upperarm'))] *= np.array(sstep(top, top + .08 * k, co[t, 2]))[:, None]
    for sd, s in (('L', 1), ('R', -1)):
        o = (co[:, 0] * s < -.012 * k) & (leg_v | (co[:, 2] < J['hips'][0].z))
        W[np.ix_(o, [gi['thigh.' + sd], gi['shin.' + sd], gi['foot.' + sd]])] = 0
        W[np.ix_(co[:, 0] * s < -.05 * k, [gi[n + '.' + sd] for n in ('upperarm', 'forearm', 'hand')])] = 0
    for i in np.nonzero(W.sum(1) < .05)[0]: W[i] = 0; W[i, gi[lab[i]]] = 1
    W /= W.sum(1, keepdims=True)
    E = np.array([e.vertices[:] for e in body.data.edges])
    soft = ~np.isin(np.array(base), ['head', 'hand'])
    for _ in range(2):
        acc = W * 2; cnt = np.full(len(W), 2.0); np.add.at(acc, E[:, 0], W[E[:, 1]]); np.add.at(acc, E[:, 1], W[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1)
        W = np.where(soft[:, None], acc / cnt[:, None], W)
    set_weight_matrix(body, W); log('weights cleaned')

def soften_shirt_weights(ob, J, k, L):
    """The loose lower part of a shirt follows the trunk, hardly the thighs; welded averaging keeps the hem even."""
    W = weight_matrix(ob); names = [g.name for g in ob.vertex_groups]; co = mesh_co(ob.data); gi = {n: i for i, n in enumerate(names)}
    low = np.array(sstep(J['hips'][0].z + .10 * k, J['hips'][0].z - .02 * k, co[:, 2])); leg = [gi[n] for n in names if n.split('.')[0] in ('thigh', 'shin', 'foot')]
    trunk = np.abs(co[:, 0]) < J['upperarm.L'][0].x + .075 * k
    cut = np.where(trunk, .50, 1.0); lost = W[:, leg] * (1 - cut[:, None]); W[:, leg] -= lost; W[:, gi['hips']] += lost.sum(1)
    E = np.array([e.vertices[:] for e in ob.data.edges]); z_ok = trunk & (co[:, 2] < J['chest'][0].z + .03 * k)
    for _ in range(8):
        acc = W.copy(); cnt = np.ones(len(W)); np.add.at(acc, E[:, 0], W[E[:, 1]]); np.add.at(acc, E[:, 1], W[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1)
        W = np.where(z_ok[:, None], acc / cnt[:, None], W)
    W /= np.maximum(1e-6, W.sum(1, keepdims=True)); set_weight_matrix(ob, W)

BN = [b.split('.')[0] for b in BONE_ORDER]
class Ctx: pass

def bm_to_skinned(bm, name, body):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me))
    for g in body.vertex_groups: ob.vertex_groups.new(name=g.name)
    for p in me.polygons: p.use_smooth = True
    return ob

def set_p0(bm):
    p0 = bm.verts.layers.float_vector.get('p0')
    for v in bm.verts: v[p0] = v.co

def top_cut(C):
    """The shirt's piece of the body surface, cut exactly at neckline, sleeve ends and bottom hem."""
    J, k, L, st = C.J, C.k, C.L, C.st; g = C.bm.copy(); gb = g.faces.layers.int.get('bb'); T = C.top
    zl = J['neck'][0].z + .45 * (J['neck'][1].z - J['neck'][0].z); sb, stt = T['sleeve']
    def drop(f):
        b = BN[f[gb]]; c = f.calc_center_median()
        if b in ('head', 'hand', 'shin', 'foot'): return True
        if b == 'neck' and c.z > zl: return True
        if b == 'forearm' and sb == 'upperarm': return True
        return c.z < L['hem'] - .07 * k and b in ('thigh', 'hips')
    bmesh.ops.delete(g, geom=[f for f in g.faces if drop(f)], context='FACES')
    cut_fn(g, C.nf, lambda f: BN[f[gb]] in ('neck', 'chest', 'upperarm', 'spine') and f.calc_center_median().z > J['chest'][0].z - .02 * k and abs(f.calc_center_median().x) < J['upperarm.L'][0].x + .02 * k, 1)
    for sd, s in (('L', 1), ('R', -1)):
        pf = plane_fn(J, sb + '.' + sd, stt)
        cut_fn(g, lambda q: -pf(q), lambda f: BN[f[gb]] == sb and f.calc_center_median().x * s > 0, 2)
    cut_fn(g, lambda q: q.z - L['hem'] - (.018 * k * sstep(.0, .10 * k, abs(q.x) - .06 * k) if T['kind'] == 'tee2' else 0), lambda f: BN[f[gb]] in ('hips', 'thigh', 'spine'), 3)
    drop_small_parts(g); set_p0(g)
    return g

def make_top(C):
    sc, J, k, H, L, st, T = C.sc, C.J, C.k, C.H, C.L, C.st, C.top
    g = top_cut(C); n0l = g.verts.layers.float_vector.get('n0'); hw = J['upperarm.L'][0].x
    sb = T['sleeve'][0]; tuck = T.get('tuck'); wz = L['waist']
    arm_len = (J['forearm.L'][0] - J['upperarm.L'][0]).length
    def arm_t(p):
        sd = 'L' if p.x > 0 else 'R'; a, b = J['upperarm.' + sd]; c = J['forearm.' + sd][1]
        t1 = (p - a).dot((b - a).normalized()) / (b - a).length
        if t1 < 1 or seg_dist(p, J['upperarm.' + sd]) < seg_dist(p, J['forearm.' + sd]): return t1, seg_dist(p, J['upperarm.' + sd])
        return 1 + (p - b).dot((c - b).normalized()) / (c - b).length, seg_dist(p, J['forearm.' + sd])
    def off(p):
        t = T['ease'] + .003 * sstep(J['chest'][0].z, L['hem'], p.z) + (0 if tuck else .004 * sstep(wz + .02 * k, L['hem'], p.z))
        ta, d = arm_t(p)
        if abs(p.x) > hw and d < .10 * k: t += T['sleeve_ease'] * sstep(.05, .45, ta)
        if tuck: t = t * sstep(wz - .012 * k, wz + .05 * k, p.z) + .0028 * (1 - sstep(wz - .012 * k, wz + .05 * k, p.z))
        return t * k * (.30 + .70 * sstep(0, .035 * k, C.nf(p)))
    for v in g.verts: v.co = v.co + v[n0l] * off(v.co)
    top = J['upperarm.L'][0].z - .035 * k; bot = (wz + .035 * k) if tuck else L['hem'] - .02 * k
    def xl(z): return hw + .075 * k * (1 - sstep(top - .20 * k, top - .07 * k, z))
    def axis(z):
        a, b = J['hips'][0], J['chest'][1]; t = max(0.0, min(1.0, (z - a.z) / (b.z - a.z))); return 0.0, a.y + (b.y - a.y) * t + .005 * k
    def on_trunk(v):
        ta, d = arm_t(v.co); return not (abs(v.co.x) > hw and ta > .12 and d < .085 * k)
    tv = [v for v in g.verts if bot - .05 * k < v.co.z < top + .1 * k and abs(v.co.x) < xl(v.co.z) - .004 * k and on_trunk(v)]
    radial_drape(g, tv, axis, bot, top, T['drape'], T['ease'] * .6 * k, lambda v: (1 - sstep(top - .07 * k, top + .08 * k, v.co.z)) * (1 - sstep(xl(v.co.z) - .05 * k, xl(v.co.z) - .01 * k, abs(v.co.x))) * (sstep(bot - .03 * k, bot + .03 * k, v.co.z) if tuck else 1))
    relax_cloth(g, C.body_bvh, lambda v: off(v.co) * .8, 10 if T['kind'] != 'fitted' else 6, .5)
    ob = bm_to_skinned(g, 'Shirt', C.body); subsurf(ob, 2)
    P0 = attr_vec(ob.data, 'p0'); nv = np.array([C.nf(Vector(p)) for p in P0]); z = P0[:, 2]
    pin = 1 - np.asarray(sstep(.010 * k, .040 * k, nv))
    if tuck: pin = np.maximum(pin, 1 - np.asarray(sstep(wz - .004 * k, wz + .014 * k, z)))
    low = np.asarray(sstep(J['chest'][0].z + .06 * k, J['spine'][0].z, z))
    At = np.array([arm_t(Vector(p)) for p in P0]); sleeve = (np.abs(P0[:, 0]) > hw * .95) * np.asarray(sstep(.0, .25, At[:, 0])) * (At[:, 1] < .10 * k)
    if T['kind'] == 'fitted': pin = np.maximum(pin, np.asarray(sstep(.03, .22, At[:, 0])) * (np.abs(P0[:, 0]) > hw * .9) * (At[:, 1] < .085 * k))      # tight sleeves: the solver has no room there
    grow = np.clip(np.maximum(low, sleeve * {'tee': .22, 'polo': .15, 'fitted': .12, 'blouse': .7}[T['kind']]), 0, 1) * (1 - pin)
    if T['kind'] == 'blouse': grow = np.clip(np.maximum(grow, np.asarray(sstep(.03 * k, .09 * k, nv)) * .7), 0, 1)
    # the trousers under an untucked hem count as part of the body for the solver, without their top edge
    cm = C.body.data.copy(); co = mesh_co(cm); nn = C.N0; arm_v = np.array([b in ('upperarm', 'forearm', 'hand') for b in C.vbase])
    if not tuck: co = co + nn * (np.asarray(sstep(wz + .10 * k, wz - .02 * k, co[:, 2])) * ~arm_v * (.006 + C.bot.get('ease', .004)) * k)[:, None]
    set_co(cm, co); th_ = .0012 if T['kind'] == 'fitted' else .002; ds_ = (.0016 if T['kind'] == 'fitted' else .0022) * k; clear_of(ob, cm, th_ + ds_ + .0005); col = collider_from(cm, 'ColTop', th_)
    simulate_cloth(sc, ob, pin, frames=10 if FAST else 34, mass=.18, tension=15, shear=8, bend=T['bend'], shrink=(0.0, T['shrink']), grow=grow, dist=ds_)
    bpy.data.objects.remove(col)
    return ob

def bottom_cut(C, zb, off_ext=0.0):
    J, k, L = C.J, C.k, C.L; g = C.bm.copy(); gb = g.faces.layers.int.get('bb')
    def drop(f):
        b = BN[f[gb]]; c = f.calc_center_median()
        return b not in ('hips', 'thigh', 'shin', 'spine', 'foot') or c.z > L['waist'] + .07 * k or c.z < zb - .10 * k
    bmesh.ops.delete(g, geom=[f for f in g.faces if drop(f)], context='FACES')
    cut_fn(g, lambda q: C.waist_fn(q), lambda f: BN[f[gb]] in ('hips', 'thigh', 'spine'), 4)
    cut_fn(g, lambda q: q.z - zb, lambda f: BN[f[gb]] in ('shin', 'foot', 'thigh'), 5)
    drop_small_parts(g); set_p0(g)
    return g

def make_trousers(C):
    sc, J, k, H, L, B = C.sc, C.J, C.k, C.H, C.L, C.bot
    zb = L['pants_z']; g = bottom_cut(C, zb); n0l = g.verts.layers.float_vector.get('n0'); p0l = g.verts.layers.float_vector.get('p0')
    kz = J['shin.L'][0].z; wz = L['waist']; slim = B.get('slim')
    def off(p):
        t = B['ease'] + .0025 * sstep(wz - .02 * k, wz - .10 * k, p.z) + B['knee'] * sstep(kz + .16 * k, kz - .10 * k, p.z) + .003 * sstep(wz - .05 * k, wz, p.z)
        if abs(p.x) < .045 * k and p.z < wz - .12 * k: t = min(t, .0045)
        return t * k
    for v in g.verts: v.co = v.co + v[n0l] * off(v.co)
    for sd, s in (('L', 1), ('R', -1)):
        a, b, kk = J['thigh.' + sd][0], J['shin.' + sd][1], J['shin.' + sd][0]
        def ax(z):
            if z > kk.z: t = (z - kk.z) / (a.z - kk.z); return kk.x + (a.x - kk.x) * t, kk.y + (a.y - kk.y) * t
            t = (z - b.z) / (kk.z - b.z); return b.x + (kk.x - b.x) * t, b.y + (kk.y - b.y) * t + .006 * k
        z1_ = kz + (.16 if not slim else .02) * k; z0_ = zb - .02 * k
        lv = [v for v in g.verts if v.co.x * s > 0 and z0_ < v.co.z < z1_]
        radial_drape(g, lv, ax, z0_, z1_, B['flare'], .0015 * k, lambda v: 1 - sstep(z1_ - .10 * k, z1_, v.co.z), NA=32, NZ=30, smooth=3)
    relax_cloth(g, C.body_bvh, lambda v: off(v.co) * .8, 8, .5)
    # the front and the seat bridge from leg to leg like real trousers instead of following every hollow
    cz = J['thigh.L'][0].z - .045 * k
    br = {v: max(0.0, 1 - sstep(.030 * k, .075 * k, abs(v.co.x))) * sstep(cz - .075 * k, cz - .02 * k, v.co.z) * (1 - sstep(wz - .10 * k, wz - .04 * k, v.co.z)) for v in g.verts}
    relax_cloth(g, C.body_bvh, lambda v: .004 * k, 26, .5, lambda v: 1 - br.get(v, 0))
    ext = B.get('extend', 0.0) * k
    if ext > 0:                                                              # the hem reaches down over the shoe
        dl = g.verts.layers.deform.verify()
        for step in range(2):
            be = [e for e in g.edges if e.is_boundary and max(v.co.z for v in e.verts) < zb + .03 * k]
            r = bmesh.ops.extrude_edge_only(g, edges=be)
            for v in [q for q in r['geom'] if isinstance(q, bmesh.types.BMVert)]:
                sd = 'L' if v.co.x > 0 else 'R'; b_ = J['shin.' + sd][1]; a_ = math.atan2(v.co.x - b_.x, v.co.y - b_.y); e_ = ext / 2 * (.08 + .92 * (.5 + .5 * math.cos(a_)) ** .8)        # longer behind, breaking over the instep in front
                v.co.z -= e_; v[p0l] = Vector(v[p0l]) + Vector((0, 0, -ext / 2)); v[n0l] = Vector((0, 0, 0))
        bmesh.ops.recalc_face_normals(g, faces=g.faces)
    L['pants_hem'] = zb - ext
    ob = bm_to_skinned(g, 'Pants', C.body); subsurf(ob, 2)
    P0 = attr_vec(ob.data, 'p0'); z = P0[:, 2]
    pin = np.asarray(sstep(wz - .085 * k, wz - .035 * k, z))
    grow = np.maximum(np.asarray(sstep(kz + .16 * k, zb + .06 * k, z)), .30 * np.exp(-((z - (J['hips'][0].z - .09 * k)) / (.06 * k)) ** 2))
    lo, hi = B['shrink'], B['shrink_low']
    clear_of(ob, C.body.data, .0047 * k if not slim else .0038 * k); col = collider_from(C.body.data.copy(), 'ColBot', .002 if not slim else .0014)
    for o in C.shoe_cols: add_collider(o, .002, 10)
    simulate_cloth(sc, ob, pin, frames=10 if FAST else 34, mass=.42, tension=45, shear=25, bend=B['bend'], shrink=(lo, hi), grow=grow * (1 - pin), dist=.0022 * k, gravity=.8)
    bpy.data.objects.remove(col)
    for o in C.shoe_cols: drop_collider(o)
    return ob

def make_skirt(C):
    """A-line skirt: rings hung from the waist over the hips, simulated. Returns the skirt and the shorts under it."""
    sc, J, k, H, L, B = C.sc, C.J, C.k, C.H, C.L, C.bot
    wz = L['waist']; ze = wz - B['length'] * H; L['skirt_z'] = ze
    g = bottom_cut(C, J['thigh.L'][0].z - .10 * k); n0l = g.verts.layers.float_vector.get('n0')
    for v in g.verts: v.co = v.co + v[n0l] * .0026 * k
    relax_cloth(g, C.body_bvh, lambda v: .0024 * k, 3, .5)
    bmesh.ops.delete(g, geom=[f for f in g.faces if f.calc_center_median().z > wz - .06 * k], context='FACES')
    shorts = bm_to_skinned(g, 'Shorts', C.body)
    co = mesh_co(C.body.data); ok = np.array([b in ('hips', 'spine', 'thigh') for b in C.vbase]); co = co[ok & (co[:, 2] < wz + .03 * k) & (co[:, 2] > ze - .02)]
    NA, NR = 120, 46; ay = J['hips'][0].y + .004 * k; zs = np.linspace(wz, ze, NR); th = (np.arange(NA) + .5) / NA * 2 * math.pi - math.pi
    r = np.hypot(co[:, 0], co[:, 1] - ay); a = np.arctan2(co[:, 0], -(co[:, 1] - ay)); R = np.zeros((NR, NA))
    for i, zz in enumerate(zs):
        m = np.abs(co[:, 2] - zz) < .022 * k
        for j in range(NA):
            da = np.abs((a[m] - th[j] + math.pi) % (2 * math.pi) - math.pi) < .16
            if da.any(): R[i, j] = r[m][da].max()
    for i in range(NR):
        z_ = R[i] == 0
        if z_.any() and not z_.all(): R[i] = np.interp(th, th[~z_], R[i][~z_], period=2 * math.pi)
        elif z_.all() and i: R[i] = R[i - 1]
    dz = (wz - ze) / (NR - 1); hip = J['hips'][0].z - .02 * k
    for _ in range(10): R = (np.roll(R, 1, 1) + 2 * R + np.roll(R, -1, 1)) / 4
    for i in range(1, NR): R[i] = np.maximum(R[i], R[i - 1] + dz * (B['flare'] if zs[i] < hip else -.02))
    R += (.0085 + .001 * np.clip((wz - zs) / (.1 * k), 0, 1))[:, None] * k
    R += (np.clip((hip - zs) / (hip - ze), 0, 1) ** 1.2)[:, None] * .010 * k * (np.cos(th * 9) * .7 + np.cos(th * 14 + 1.3) * .5)[None]
    R[0] = (R[0] + R[1]) / 2
    bm = bmesh.new(); p0l = bm.verts.layers.float_vector.new('p0'); n0l = bm.verts.layers.float_vector.new('n0'); uvl = bm.loops.layers.uv.new('UVMap')
    V = [[None] * NA for _ in range(NR)]
    for i in range(NR):
        for j in range(NA):
            v = bm.verts.new((R[i, j] * math.sin(th[j]), ay - R[i, j] * math.cos(th[j]), zs[i])); v[p0l] = v.co; v[n0l] = Vector((math.sin(th[j]), -math.cos(th[j]), 0)); V[i][j] = v
    rm = float(R[-1].mean())
    for i in range(NR - 1):
        for j in range(NA):
            f = bm.faces.new((V[i + 1][j], V[i + 1][(j + 1) % NA], V[i][(j + 1) % NA], V[i][j])); f.smooth = True
            for l, (ii, jj) in zip(f.loops, ((i + 1, j), (i + 1, j + 1), (i, j + 1), (i, j))): l[uvl].uv = (jj / NA * 2 * math.pi * rm, zs[ii])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if sum(f.normal.dot(f.calc_center_median() - Vector((0, ay, f.calc_center_median().z))) for f in bm.faces) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    ob = bm_to_skinned(bm, 'Pants', C.body)
    co = mesh_co(ob.data); pin = np.asarray(sstep(wz - .055 * k, wz - .030 * k, co[:, 2])); grow = np.asarray(sstep(wz - .06 * k, ze, co[:, 2]))
    col = collider_from(C.body.data.copy(), 'ColBot', .003)
    simulate_cloth(sc, ob, pin, frames=10 if FAST else 40, mass=.22, tension=14, shear=5, bend=B['bend'], shrink=(B['shrink'], B['shrink_low']), grow=grow, dist=.003 * k)
    bpy.data.objects.remove(col)
    # weights: hips at the top, then each half follows its thigh, blended across the middle
    co = mesh_co(ob.data); names = [g.name for g in ob.vertex_groups]; gi = {n: i for i, n in enumerate(names)}; W = np.zeros((len(co), len(names)))
    dn = np.asarray(sstep(wz - .10 * k, J['thigh.L'][0].z - .10 * k, co[:, 2])) * .94; hwid = J['thigh.L'][0].x
    wl = np.asarray(sstep(-.95 * hwid, .95 * hwid, co[:, 0]))
    up = np.asarray(sstep(wz - .06 * k, wz, co[:, 2])) * .35
    W[:, gi['hips']] = (1 - dn) * (1 - up); W[:, gi['spine']] = (1 - dn) * up; W[:, gi['thigh.L']] = dn * wl; W[:, gi['thigh.R']] = dn * (1 - wl)
    set_weight_matrix(ob, W)
    return ob, shorts

def boundary_loops(me_or_bm):
    """Ordered free-edge loops (lists of BMVerts)."""
    bm = me_or_bm; be = [e for e in bm.edges if e.is_boundary]; adj = {}
    for e in be:
        a, b = e.verts; adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    seen, loops = set(), []
    for v in adj:
        if v in seen: continue
        lp, cur, prev = [v], v, None; seen.add(v)
        while True:
            nx = [q for q in adj[cur] if q is not prev and q not in seen]
            if not nx: break
            prev, cur = cur, nx[0]; lp.append(cur); seen.add(cur)
        loops.append(lp)
    return loops

def copy_weights_near(ob, src, n=4, p0=True):
    """Weights (and optionally pattern coordinates) of the nearest points of another skinned mesh."""
    kd = KDTree(len(src.data.vertices))
    for v in src.data.vertices: kd.insert(v.co, v.index)
    kd.balance(); names = {g.index: g.name for g in src.vertex_groups}
    for g in src.vertex_groups:
        if not ob.vertex_groups.get(g.name): ob.vertex_groups.new(name=g.name)
    for v in ob.data.vertices:
        acc = {}
        for co, i, d in kd.find_n(v.co, n):
            q = 1 / (d + .002)
            for g in src.data.vertices[i].groups: acc[names[g.group]] = acc.get(names[g.group], 0) + g.weight * q
        t = sum(acc.values()) or 1
        for nm, w in acc.items():
            if w / t > .005: ob.vertex_groups[nm].add([v.index], w / t, 'REPLACE')

def simple_attrs(ob, reg, newuv=1, p0=None, skip=0):
    """Attributes every part needs for baking."""
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    mesh_attr_int(ob, 'reg', reg)
    if 'newuv' not in me.attributes: mesh_attr_int(ob, 'newuv', newuv)
    if 'lodskip' not in me.attributes: mesh_attr_int(ob, 'lodskip', skip)
    if 'p0' not in me.attributes or p0 is not None:
        at = me.attributes.get('p0') or me.attributes.new('p0', 'FLOAT_VECTOR', 'POINT')
        at.data.foreach_set('vector', np.asarray(p0 if p0 is not None else mesh_co(me), np.float32).ravel())
    for p in me.polygons: p.use_smooth = True

def make_collar(C, shirt):
    """Polo collar: a stand around the neck and a leaf that folds down over it, open at the front."""
    J, k = C.J, C.k; bm = bmesh.new(); bm.from_mesh(shirt.data); bm.normal_update()
    lp = max(boundary_loops(bm), key=lambda l: sum(v.co.z for v in l) / len(l)); pts = [v.co.copy() for v in lp]
    bvh = BVHTree.FromBMesh(bm); bm.free()
    a, b = J['neck']; u = (b - a).normalized(); cen = sum(pts, Vector()) / len(pts)
    ang = lambda p: math.atan2((p - cen).x, -(p - cen).y)
    A = np.array([ang(p) for p in pts]); o = np.argsort(A); A = A[o]; X = np.array([pts[i][:] for i in o])
    def ring(t): return Vector([float(np.interp(t, A, X[:, c], period=2 * math.pi)) for c in range(3)])
    NA = 32; gap = math.radians(7); ths = [gap + (2 * math.pi - 2 * gap) * i / (NA - 1) for i in range(NA)]
    nb = bmesh.new(); rows = []
    body_bvh = C.body_bvh
    for t in ths:
        tt = (t + math.pi) % (2 * math.pi) - math.pi; p = ring(tt); out = Vector((math.sin(tt), -math.cos(tt), 0)); front = math.exp(-(tt / math.radians(34)) ** 2); back = max(0.0, -math.cos(tt))
        hs = (.024 + .010 * back) * k; ll = (.036 + .026 * front + .006 * back) * k
        loc, n, _, d = body_bvh.find_nearest(p + u * hs)
        top = loc + n * .0075 * k
        base = p - out * .002 * k - Vector((0, 0, .004 * k))
        mid = base.lerp(top, .55) + n * .002 * k
        fold = top + n * .0035 * k + u * .003 * k
        spread = Vector((math.copysign(1, tt) * .020 * k * front if abs(tt) < 1.6 else 0, 0, 0))
        def drape(q, lift):
            l2, n2, _, d2 = bvh.find_nearest(q); s = (q - l2).dot(n2)
            return l2 + n2 * lift if s < lift else q
        l1 = fold + (out * .55 - u * .75).normalized() * ll * .5 + spread * .4
        l2 = fold + (out * .60 - u * .80).normalized() * ll + spread
        l1, l2 = drape(l1, .0055 * k), drape(l2, .0040 * k)
        rows.append([nb.verts.new(q) for q in (base, mid, top, fold, l1, l2)])
    for r0, r1 in zip(rows, rows[1:]):
        for j in range(len(r0) - 1): nb.faces.new((r0[j], r1[j], r1[j + 1], r0[j + 1]))
    bmesh.ops.recalc_face_normals(nb, faces=nb.faces); nb.normal_update()
    # the leaf must face outwards
    s = sum(f.normal.dot(f.calc_center_median() - Vector((cen.x, cen.y, f.calc_center_median().z))) for f in nb.faces if f.calc_center_median().z < cen.z + .03 * k)
    leaf = [f for r0, r1 in zip(rows, rows[1:]) for f in r0[5].link_faces]
    if sum(f.normal.dot(Vector((f.calc_center_median().x - cen.x, f.calc_center_median().y - cen.y, .02))) for f in leaf) < 0: bmesh.ops.reverse_faces(nb, faces=nb.faces)
    r = bmesh.ops.solidify(nb, geom=nb.faces[:], thickness=.0022 * k)
    ob = bm_to_skinned(nb, 'Collar', C.body); simple_attrs(ob, SHIRT, 1); copy_weights_near(ob, shirt)
    mesh_attr_int(ob, 'trim', 1)
    return ob

def make_belt(C, pants):
    """Belt with buckle and belt loops around the trousers' waistband."""
    J, k, L = C.J, C.k, C.L; bvh = BVHTree.FromPolygons([v.co for v in pants.data.vertices], [tuple(p.vertices) for p in pants.data.polygons]); wz = L['waist']; ay = J['hips'][0].y
    NA = 48; zc = lambda t: C.waist_z(t) - .0215 * k; hh = .0165 * k
    def rad(t, z):
        d = Vector((math.sin(t), -math.cos(t), 0)); o = Vector((0, ay, z)) + d * .5; hit = bvh.ray_cast(o, -d, .5)
        return (hit[0] - Vector((0, ay, z))).length if hit[0] is not None else .16 * k
    R = np.array([[rad(2 * math.pi * j / NA, zc(2 * math.pi * j / NA) + dz) for j in range(NA)] for dz in (-hh, 0, hh)])
    R = np.maximum(np.maximum(R, (np.roll(R, 1, 1) + np.roll(R, -1, 1)) / 2), 0)
    bm = bmesh.new(); rows = []
    for j in range(NA):
        t = 2 * math.pi * j / NA; d = Vector((math.sin(t), -math.cos(t), 0)); z = zc(t); row = []
        for (dz, rr, e) in ((-hh, R[0, j], -.004), (-hh, R[0, j], .0046), (-hh * .72, R[0, j], .0056), (hh * .72, R[2, j], .0056), (hh, R[2, j], .0046), (hh, R[2, j], -.004)):
            row.append(bm.verts.new(Vector((0, ay, z + dz)) + d * (rr + e * k)))
        rows.append(row)
    for j in range(NA):
        a, b = rows[j], rows[(j + 1) % NA]
        for i in range(5): bm.faces.new((a[i], b[i], b[i + 1], a[i + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if sum(f.normal.dot(f.calc_center_median() - Vector((0, ay, f.calc_center_median().z))) for f in bm.faces) < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    yf = ay - rad(0, zc(0)) - .0075 * k; z = zc(0)
    for (cx, cz, sx, sz) in ((0, hh * 1.16, .046, .005), (0, -hh * 1.16, .046, .005), (-.0215, 0, .005, .042), (.0215, 0, .005, .042), (.004, 0, .036, .004)):
        b = bm_box_simple(sx * k, .004 * k, sz * k); b.transform(Matrix.Translation((cx * k, yf, z + cz))); merge_into(bm, b)
    bk = bm_box_simple(.030 * k, .003 * k, 2 * hh * .94, .001 * k); bk.transform(Matrix.Translation((.052 * k, ay - rad(.35, z) * math.cos(.35) - .0062 * k, z))); bm_free_later = bk; bk.free()
    belt = bm_to_skinned(bm, 'Belt', C.body); simple_attrs(belt, SHOES, 1); copy_weights_near(belt, pants); mesh_attr_int(belt, 'trim', 2)
    lm = bmesh.new()
    for t in (math.radians(34), math.radians(-34), math.radians(98), math.radians(-98), math.radians(150), math.radians(-150)):
        d = Vector((math.sin(t), -math.cos(t), 0)); z = zc(t); b = bm_box_simple(.011 * k, .0045 * k, .050 * k)
        b.transform(Matrix.Rotation(t, 4, 'Z')); b.transform(Matrix.Translation(Vector((0, ay, z)) + d * (rad(t, z) + .0060 * k))); merge_into(lm, b)
    loops = bm_to_skinned(lm, 'Loops', C.body); simple_attrs(loops, PANTS, 1); copy_weights_near(loops, pants); mesh_attr_int(loops, 'trim', 1)
    return [belt, loops]

def foot_frames(co, J, k):
    """Measure each foot (heel, toe, widths, top heights) to fit a shoe around it. co: bare feet standing on z = 0."""
    x, y, z = co[:, 0], co[:, 1], co[:, 2]
    frames = {}
    for s, sd in ((1, 'L'), (-1, 'R')):
        ank = J['foot.' + sd][0]
        m = (x * s > .02 * k) & (z < ank.z + .03 * k) & (np.abs(x) < .32 * k)
        fv = co[m]
        heel_y, toe_y = float(fv[:, 1].max()), float(fv[:, 1].min())
        hx = float(fv[fv[:, 1] > heel_y - .03 * k][:, 0].mean()); tx = float(fv[fv[:, 1] < toe_y + .035 * k][:, 0].mean())
        H0 = Vector((hx, heel_y + .009 * k, 0)); T0 = Vector((tx, toe_y - .015 * k, 0))
        fwd = (T0 - H0).normalized(); side = Vector((fwd.y, -fwd.x, 0))
        if side.x * s < 0: side = -side
        Ls = (T0 - H0).length
        rel = fv - np.array(H0); uu = rel @ np.array(fwd) / Ls; ww = rel @ np.array(side)
        frames[sd] = dict(H0=H0, fwd=fwd, side=side, Ls=Ls, uu=uu, ww=ww, zz=fv[:, 2], s=s, fv=fv)
    return frames

# shoe parts (attribute 'trim'): 10 upper, 11 sole, 12 laces, 13 tongue, 14 lining
def build_shoes(frames, lift, shoe_top, kind, k):
    """Shoes: a separate sole (outline with side wall, toe spring), an upper that closes over the instep and opens around
    the ankle with a padded collar, a tongue, laces with a bow. p0 stores (u along the foot, w across, z) for the texture."""
    bm = bmesh.new(); p0 = bm.verts.layers.float_vector.new('p0'); tr = bm.faces.layers.int.new('trim'); ls = bm.faces.layers.int.new('lodskip')
    derby = kind.get('kind') == 'derby'; slim = kind.get('slim')
    sole_h = (.026 if not derby else .020) * k; fl = (.0042 if not slim else .0032) * k
    for sd, F in frames.items():
        uu, ww, zz, Ls = F['uu'], F['ww'], F['zz'], F['Ls']
        U = np.linspace(0, 1, 41); Wo, Wi, Tp = [], [], []
        for u in U:
            m = np.abs(uu - u) < .05
            if m.sum() < 4: m = np.abs(uu - u) < .12
            lowm = m & (zz < .05 * k)
            mm = lowm if lowm.sum() > 3 else m
            Wo.append(max(.026 * k, float(ww[mm].max()))); Wi.append(max(.026 * k, float(-ww[mm].min()))); Tp.append(float(zz[m].max()))
        sm = lambda a, n=2: [a := np.convolve(np.pad(a, 1, mode='edge'), [.25, .5, .25], mode='valid') for _ in range(n)][-1]
        Wo, Wi, Tp = sm(np.array(Wo), 3), sm(np.array(Wi), 3), sm(np.array(Tp), 2)
        pad = (.0062 if not slim else .0050) * k
        toe_pow = 2.3 if not derby else 1.9
        def half(u, sg):
            w = float(np.interp(u, U, Wo if sg > 0 else Wi)) + pad
            w = max(w, float(np.interp(min(u, .86), U, Wo if sg > 0 else Wi)) * (1 if u > .6 else 0))
            e = (1 - max(0.0, (u - .74) / .26) ** toe_pow) ** (1 / 2.0) if u > .74 else 1.0
            h = (1 - max(0.0, (.12 - u) / .12) ** 2.2) ** (1 / 2.2) if u < .12 else 1.0
            return w * max(0.0, e) * h
        def spring(u): return .010 * k * sstep(.70, 1.0, u)
        def top(u):                                                   # height of the upper's ridge line
            t = float(np.interp(u, U, Tp)) + lift + .0075 * k
            t = max(t, lift + .030 * k + spring(u)) if u > .6 else t
            if u > .72: t = min(t, lift + (.046 + .016 * sstep(1.0, .72, u)) * k + spring(u) * .6)
            return min(t, shoe_top + .012 * k)
        pos = lambda u, w, z: F['H0'] + F['fwd'] * (u * Ls) + F['side'] * w + Vector((0, 0, z))
        def mk(u, w, z):
            v = bm.verts.new(pos(u, w, z)); v[p0] = Vector((u, w / k, z / k)); return v
        # outline: closed loop of (u, w) points, starting at the heel, outer side first
        NO = 34; loop = []
        for i in range(NO):
            a = 2 * math.pi * i / NO; sg = 1 if a < math.pi else -1; c = -math.cos(a)
            u = .5 + .5 * math.copysign(abs(c) ** .85, c); u = min(.998, max(.002, u))
            loop.append((u, sg * half(u, sg) * (0 if i in (0, NO // 2) else 1)))
        def quad_ring(A, B, t, skip=0):
            for i in range(len(A)):
                j = (i + 1) % len(A)
                try: f = bm.faces.new((A[i], A[j], B[j], B[i]))
                except ValueError: continue
                f.smooth = True; f[tr] = t; f[ls] = skip
        # sole
        heel_gap = (lambda u: .0) if not derby else (lambda u: .007 * k * math.exp(-((u - .40) / .10) ** 2) * 1.0)
        def sole_ring(infl, zf):
            out = []
            for u, w in loop:
                cu = u - .5; ln = math.hypot(cu * Ls, w) or 1; du, dw = cu * Ls / ln, w / ln
                out.append(mk(u + du * infl / Ls, w + dw * infl, zf(u)))
            return out
        rings = [sole_ring(fl * -.9, lambda u: spring(u) + heel_gap(u)), sole_ring(fl * .75, lambda u: spring(u) + heel_gap(u) + .0025 * k), sole_ring(fl, lambda u: spring(u) + sole_h * .55),
                 sole_ring(fl * .8, lambda u: spring(u) + sole_h - .0015 * k), sole_ring(-.0005 * k, lambda u: spring(u) + sole_h)]
        for A, B in zip(rings, rings[1:]): quad_ring(A, B, 11)
        c0 = mk(.5, 0, .0 + heel_gap(.5) * .5)
        for i in range(NO):
            f = bm.faces.new((rings[0][(i + 1) % NO], rings[0][i], c0)); f[tr] = 11; f.smooth = True; f[ls] = 1
        # upper: from the outline over the foot to the ankle opening
        uc, ru, rw = .205, .185, .58
        def hz(u, w):
            sg = 1 if w >= 0 else -1; W = max(half(u, sg), 1e-4); q = min(1.0, abs(w) / W); T = top(u)
            if u < .40: T = max(T, shoe_top * (1 if not derby else .92))
            b = spring(u) + sole_h
            return b + (T - b) * (1 - q ** 2.6) ** (1 / 2.6)
        opening = []
        for i in range(NO):
            a = 2 * math.pi * i / NO; ca, sa = -math.cos(a), math.sin(a)
            uo = uc + ru * ca; w0 = half(uo, 1 if sa >= 0 else -1)
            opening.append((uo, sa * w0 * rw))
        NR = 7; up = [rings[-1]]
        zo = []
        for i, (uo, wo) in enumerate(opening):
            a = 2 * math.pi * i / NO; ca = -math.cos(a)
            zo.append(shoe_top - (.012 * k) * (1 - abs(ca)) ** 1.2 + (.004 * k if ca < -.5 else .0) + .004 * k * max(0, ca))
        for r in range(1, NR + 1):
            t = r / NR; te = 1 - (1 - t) ** 1.9; ring = []
            for i in range(NO):
                (u0, w0), (u1, w1) = loop[i], opening[i]
                a = 2 * math.pi * i / NO; front = max(0.0, -math.cos(a))
                ue = u0 + (u1 - u0) * (te * (1 - front) + t * front); we = w0 + (w1 - w0) * te
                z = hz(ue, we)
                zc = zo[i]
                if r == NR: z = zc
                else:
                    zl = spring(u0) + sole_h + (zc - spring(u0) - sole_h) * math.sin(t * math.pi / 2) ** .8
                    z = z * front + (1 - front) * min(z, zl) if front < 1 else z
                ring.append(mk(ue, we, z))
            up.append(ring)
        for A, B in zip(up, up[1:]): quad_ring(A, B, 10)
        # padded collar and lining
        def inner(ins, dz):
            out = []
            for i, (uo, wo) in enumerate(opening):
                cu, cw = (uo - uc) * Ls, wo; ln = math.hypot(cu, cw) or 1
                out.append(mk(uo - cu / ln * ins / Ls, wo - cw / ln * ins, zo[i] + dz))
            return out
        c1 = inner(.003 * k, .0022 * k); c2 = inner(.006 * k, -.001 * k); c3 = inner(.009 * k, -.030 * k)
        quad_ring(up[-1], c1, 10); quad_ring(c1, c2, 14); quad_ring(c2, c3, 14, 1)
        # tongue
        def surf(u, w): return hz(u, w)
        tu = [.60, .53, .46, .40, .365, .35]; tz = [.0012, .0022, .0030, .0052, .010, .017]
        tw = [.014, .018, .021, .023, .0235, .019]
        rows = []
        for u, dz, w in zip(tu, tz, tw):
            base = max(surf(max(u, .40), 0), zo[NO // 2] if u < .395 else 0)
            rows.append([mk(u, ww_ * w * k, (base if u < .395 else surf(u, ww_ * w * k)) + dz * k - (.0035 * k * ww_ ** 2 if u < .41 else 0)) for ww_ in (-1, -.5, 0, .5, 1)])
        tf = []
        for a, b in zip(rows, rows[1:]):
            for j in range(4):
                f = bm.faces.new((a[j], a[j + 1], b[j + 1], b[j])); f[tr] = 13; f.smooth = True; tf.append(f)
        for j in range(4):                                              # back of the part that stands up
            f = bm.faces.new((rows[-1][j], rows[-1][j + 1], mk(.352, (j + 1 - 2) / 2 * .017 * k, zo[NO // 2] + .002 * k), mk(.352, (j - 2) / 2 * .017 * k, zo[NO // 2] + .002 * k))); f[tr] = 13; f.smooth = True; f[ls] = 1
        # laces: ribbons that cross over the tongue, and a bow
        def ribbon(pts, wid, t=12, skip=1):
            L_, R_ = [], []
            for i, (u, w, dz) in enumerate(pts):
                (ua, wa, _), (ub, wb, _) = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
                du, dw = (ub - ua) * Ls, wb - wa; ln = math.hypot(du, dw) or 1; nu_, nw = -dw / ln, du / ln
                z = surf(u, w) + dz
                L_.append(mk(u + nu_ * wid / 2 / Ls, w + nw * wid / 2, z)); R_.append(mk(u - nu_ * wid / 2 / Ls, w - nw * wid / 2, z))
            for i in range(len(pts) - 1):
                f = bm.faces.new((L_[i], L_[i + 1], R_[i + 1], R_[i])); f[tr] = t; f.smooth = True; f[ls] = skip
        us = [.425, .463, .501, .539, .577]; wl = [.0215, .0205, .0195, .018, .0165]
        for i in range(len(us)):
            w = wl[i] * k
            if i == len(us) - 1: ribbon([(us[i], -w, .0035 * k), (us[i], -w * .4, .0062 * k), (us[i], w * .4, .0062 * k), (us[i], w, .0035 * k)], .0062 * k); continue
            w2 = wl[i + 1] * k
            for sg, dz in ((1, .0068), (-1, .0056)):
                ribbon([(us[i], -sg * w, .0032 * k), (us[i] * .7 + us[i + 1] * .3, -sg * w * .4, dz * k), (us[i] * .3 + us[i + 1] * .7, sg * w2 * .4, dz * k), (us[i + 1], sg * w2, .0032 * k)], .0062 * k)
        if not derby or True:
            ub = .446
            for sg in (1, -1):
                ribbon([(ub, 0, .0085 * k), (ub - .012, sg * .012 * k, .014 * k), (ub + .004, sg * .030 * k, .012 * k), (ub + .030, sg * .036 * k, .010 * k), (ub + .022, sg * .018 * k, .010 * k), (ub + .004, 0, .0085 * k)], .0058 * k)
                ribbon([(ub, 0, .009 * k), (ub + .045, sg * .010 * k, .0105 * k), (ub + .095, sg * .022 * k, .009 * k)], .0055 * k)
            ribbon([(ub - .012, 0, .009 * k), (ub, 0, .0115 * k), (ub + .012, 0, .009 * k)], .011 * k)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    up_f = [f for f in bm.faces if f[tr] in (10, 11, 14)]
    bmesh.ops.recalc_face_normals(bm, faces=up_f)
    bm.normal_update()
    # orientation: the sole's bottom must look down, laces and tongue up
    dn = [f for f in bm.faces if f[tr] == 11 and f.calc_center_median().z < .004 * k]
    if sum(f.normal.z for f in dn) > 0: bmesh.ops.reverse_faces(bm, faces=up_f)
    for f in bm.faces:
        if f[tr] in (12, 13) and f.normal.z < -.02: f.normal_flip()
    for f in bm.faces: f.smooth = True
    for e in bm.edges:                                                  # crisp line between sole and upper
        ts = {f[tr] for f in e.link_faces}
        if 11 in ts and 10 in ts: e.smooth = False
    return bm

# ------------------------------------------------------------------ hair
def strand_texture(path, size=1024, cols=4, seed=11):
    """Hair strand atlas for the cards: 4 columns (dense clump, clump, thin clump, flyaways); RGB = strand brightness (tinted
    in game), A = coverage. V runs from the root (0) to the tip (1)."""
    rng = np.random.default_rng(seed)
    img = np.full((size, size), .5, np.float32); cov = np.zeros((size, size), np.float32); dep = np.full((size, size), -1.0, np.float32)
    cw = size // cols; rows = np.arange(size); v = rows / size
    spec = [(165, .62, 1.0, 5, .16), (115, .48, 1.0, 5, .30), (62, .42, 1.0, 3, .55), (17, .35, 1.0, 2, .25)]      # strands, min/max length, clumps, how much they gather
    for c, (n, l0, l1, ncl, gath) in enumerate(spec):
        x0 = c * cw; cc = x0 + cw * (np.arange(ncl) + .5 + (rng.random(ncl) - .5) * .5) / ncl
        for s_ in range(n):
            e = rng.random()
            xs = x0 + cw * (.5 + (.44 if c < 3 else .42) * math.copysign(abs(2 * e - 1) ** 1.12, 2 * e - 1))
            edge = abs(2 * e - 1)
            length = l0 + (l1 - l0) * rng.random() ** .55; length *= 1 - .22 * edge * rng.random()
            start = .018 * rng.random() ** 2 if c < 3 else .06 * rng.random()
            wid = (1.0 + 1.1 * rng.random()) if c < 3 else (.9 + .5 * rng.random())
            z_ = rng.random(); bright = .40 + .56 * z_ * (.6 + .4 * rng.random())
            amp = rng.random() * 3.0; fr = 2 * math.pi * (.5 + 1.6 * rng.random()); ph = rng.random() * 6.3
            k_ = int(np.argmin(np.abs(cc - xs))); tgt = cc[k_] + (xs - cc[k_]) * (1 - gath)
            t = np.clip((v - .15) / .85, 0, 1) ** 1.5
            xx = xs + (tgt - xs) * t + amp * np.sin(v * fr + ph) * v + (rng.random() - .5) * 14 * v ** 2
            w = wid * np.clip((length - v) / .22, 0, 1) ** .55 * np.clip((v - start) / .03, 0, 1) ** .5
            fx = np.floor(xx).astype(int)
            for dx in (-2, -1, 0, 1, 2):
                col = np.clip(fx + dx, x0 + 1, x0 + cw - 2)
                a = np.clip((w * .5 + .5) - np.abs(col + .5 - xx), 0, 1) * (w > .05)
                idx = (rows, col); upd = (a > .25) & (z_ > dep[idx])
                shade = bright * (.82 + .18 * np.cos(np.clip((col + .5 - xx) / np.maximum(w, .3), -1, 1) * 2.2))
                img[idx] = np.where(upd, shade, img[idx]); dep[idx] = np.where(upd, z_, dep[idx]); cov[idx] = np.maximum(cov[idx], a)
    lum = img * (.58 + .42 * np.clip(v / .28, 0, 1))[:, None] * (1 + .10 * np.clip((v - .6) / .4, 0, 1))[:, None]
    # bleed colour into the empty texels so that mipmaps do not pick up grey
    fill = np.where(cov > .04, lum, 0); wsum = (cov > .04).astype(np.float32)
    for _ in range(7):
        fs, ws = fill.copy(), wsum.copy()
        for sh, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1)): fs += np.roll(fill, sh, ax); ws += np.roll(wsum, sh, ax)
        fill = np.where(wsum > 0, fill, fs / np.maximum(ws, 1e-6)); wsum = np.maximum(wsum, (ws > 0).astype(np.float32))
    lum = np.where(cov > .04, lum, np.where(wsum > 0, fill, .4))
    arr = np.stack([lum, lum, lum, np.clip(cov * 1.2, 0, 1)], -1)
    im = bpy.data.images.new(os.path.basename(path), size, size, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'sRGB'; im.alpha_mode = 'CHANNEL_PACKED'
    im.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    return im

def ear_faces(bm, HF, k):
    """Ear faces = the small UV islands near the ears (the base mesh unwraps ears separately)."""
    uvl = bm.loops.layers.uv.active; seen = set(); ears = set()
    cand = [f for f in bm.faces if abs(f.calc_center_median().x) > HF['hw'] - .035 * k and HF['ze'] - .06 * k < f.calc_center_median().z < HF['ze'] + .05 * k and f.calc_center_median().y > HF['yf']]
    cs = set(cand)
    for f in cand:
        if f in seen: continue
        st_, comp, big = [f], [], False; seen.add(f)
        while st_:
            g = st_.pop(); comp.append(g)
            for l in g.loops:
                for l2 in l.edge.link_loops:
                    if l2.face is g or l2.face in seen: continue
                    a0, a1 = l[uvl].uv, l.link_loop_next[uvl].uv
                    b0, b1 = (l2[uvl].uv, l2.link_loop_next[uvl].uv) if l2.vert is l.vert else (l2.link_loop_next[uvl].uv, l2[uvl].uv)
                    if (a0 - b0).length < 1e-5 and (a1 - b1).length < 1e-5:
                        if l2.face not in cs: big = True
                        seen.add(l2.face); st_.append(l2.face)
            if len(comp) > 900: big = True; break
        if not big or len(comp) < 600:
            xs = [abs(g.calc_center_median().x) for g in comp]
            if len(comp) > 12 and max(xs) > HF['hw'] - .012 * k and min(xs) > HF['hw'] - .06 * k: ears.update(comp)
    return ears

def build_cap(C):
    """The hair's base: the scalp pushed out, sinking under the skin at the hairline so that there is no rim. Short hair is
    this layer plus its texture; cards add the rest."""
    k, HF, st = C.k, C.HF, C.st; style = st['hair']; g = C.bm.copy(); gb = g.faces.layers.int.get('bb'); el = g.faces.layers.int.get('ear')
    n0l = g.verts.layers.float_vector.get('n0'); ze = HF['ze']
    ab = {v: v.co.z - hairline(v.co, HF, style) for v in g.verts if v.co.z > C.J['neck'][0].z}
    dead = [f for f in g.faces if BN[f[gb]] not in ('head', 'neck') or f[el] or max(ab.get(v, -1) for v in f.verts) < -.010 * k or f.calc_center_median().z < ze - .085 * k]
    bmesh.ops.delete(g, geom=dead, context='FACES'); drop_small_parts(g, .3)
    ear_c = [Vector((math.copysign(HF['hw'] - .012 * k, e.x), e.y, e.z + .006 * k)) for e in HF['ears']]
    for v in g.verts:
        p = v.co.copy(); a = ab.get(v, 0); n = v[n0l]; top = sstep(ze + .045 * k, HF['ztop'] - .01 * k, p.z)
        if style == 'long': t = .006 + .009 * top
        elif style == 'bun': t = .0034 + .0030 * top
        elif style == 'buzz': t = .0026 + .0052 * sstep(ze + .05 * k, ze + .105 * k, p.z)
        else: t = .0026 + .0110 * sstep(ze + .052 * k, ze + .105 * k, p.z)
        f = sstep(-.001 * k, .016 * k, a) if style in ('buzz', 'short') else sstep(0, .020 * k, a)
        near = min((p - e).length for e in ear_c)
        f *= sstep(.022 * k, .042 * k, near) * .9 + .1
        v.co = p + n * (t * f * k - .0011 * k * (1 - f))
    for v in [v for v in g.verts if v.is_boundary]: v.co -= v[n0l] * .0010 * k
    if style == 'bun':
        c = Vector((0, HF['yb'] + .020 * k, ze + .062 * k)); bun = bmesh.new()
        bmesh.ops.create_uvsphere(bun, u_segments=20, v_segments=12, radius=.040 * k)
        bun.transform(Matrix.Diagonal((1.02, .80, .95, 1))); bun.transform(Matrix.Rotation(-.5, 4, 'X'))
        for v in bun.verts:
            q = v.co; ang = math.atan2(q.x, q.z); v.co += q.normalized() * .0026 * k * math.sin(ang * 5 + q.length * 260 / k + q.y * 140 / k)
        bun.transform(Matrix.Translation(c)); p0l = g.verts.layers.float_vector.get('p0'); nu = g.faces.layers.int.get('newuv') or g.faces.layers.int.new('newuv')
        m2 = {v: g.verts.new(v.co) for v in bun.verts}
        for v, q in m2.items(): q[p0l] = v.co; q[n0l] = (v.co - c).normalized()
        for f in bun.faces: nf = g.faces.new([m2[v] for v in f.verts]); nf[nu] = 1; nf.smooth = True
        bun.free(); C.bun_c = c
    g.normal_update()
    ob = bm_to_skinned(g, 'Hair', C.body); simple_attrs(ob, HAIR, 0)
    for g_ in list(ob.vertex_groups): ob.vertex_groups.remove(g_)
    ob.vertex_groups.new(name='head').add(list(range(len(ob.data.vertices))), 1.0, 'REPLACE')
    return ob

def build_hair_cards(C, cap, frac=1.0, seed=7):
    """Layered strand cards. Every card is a ribbon grown from the scalp along the style's flow, kept off the head, neck and
    clothes, with its own length, width, twist and strand column (dense inside, wispy outside)."""
    import random, bisect
    k, HF, st = C.k, C.HF, C.st; style = st['hair']; rnd = random.Random(seed); ze = HF['ze']
    src = bmesh.new(); src.from_mesh(cap.data); src.normal_update(); src.faces.ensure_lookup_table()
    bvh = BVHTree.FromBMesh(src); faces = [f for f in src.faces]; cum = []; tot = 0.0
    for f in faces: tot += f.calc_area(); cum.append(tot)
    col_body = C.hair_col; ztop = max(v.co.z for v in src.verts); hc = Vector((0, HF['yhc'], ze + .03 * k))
    crown = Vector((.012 * k, HF['yhc'] + .035 * k, ztop)); part_x = .016 * k
    bun_c = getattr(C, 'bun_c', Vector((0, HF['yb'] + .02 * k, ze + .06 * k)))
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap'); nrm = []
    def sample():
        f = faces[min(len(faces) - 1, bisect.bisect_left(cum, rnd.random() * tot))]
        vs = [v.co for v in f.verts]; i0 = rnd.randrange(1, len(vs) - 1); a, b, c = vs[0], vs[i0], vs[i0 + 1]
        r1, r2 = rnd.random(), rnd.random()
        if r1 + r2 > 1: r1, r2 = 1 - r1, 1 - r2
        p = a + (b - a) * r1 + (c - a) * r2; return p, f.normal.copy()
    tang = lambda t, n: (t - n * t.dot(n)).normalized() if (t - n * t.dot(n)).length > 1e-6 else Vector((0, 1, 0))
    def out_n(q, n): 
        o = q - hc; o.z *= .6; return (n * .5 + o.normalized() * .5).normalized()
    def card(pts, ns, W, col, taper=.55, twist=0.0, root_w=.75, shade=.75, bend=0.0):
        m = len(pts) - 1; row = []; u0, u1 = col / 4 + .004, (col + 1) / 4 - .004
        if rnd.random() < .5: u0, u1 = u1, u0
        for j, (q, nn) in enumerate(zip(pts, ns)):
            t = j / m; d = (pts[min(m, j + 1)] - pts[max(0, j - 1)]).normalized(); sd = nn.cross(d)
            if sd.length < 1e-6: sd = Vector((1, 0, 0))
            sd = sd.normalized(); up = d.cross(sd).normalized()
            if up.dot(nn) < 0: up = -up
            a = twist * t; s2 = sd * math.cos(a) + up * math.sin(a)
            w = W * (root_w + (1 - root_w) * min(1, t * 4)) * (1 - taper * t ** 1.6)
            va, vb = bm.verts.new(q - s2 * w / 2), bm.verts.new(q + s2 * w / 2)
            ns_ = (up * (1 - shade) + out_n(q, nn) * shade).normalized(); nrm.extend([(ns_ - s2 * .28).normalized(), (ns_ + s2 * .28).normalized()]); row.append((va, vb, t, up))
        for j in range(m):
            a0, a1, ta, na = row[j]; b0, b1, tb, nb = row[j + 1]
            f = bm.faces.new((a0, b0, b1, a1)); f.smooth = True; f.normal_update()
            uv = [(u0, ta), (u0, tb), (u1, tb), (u1, ta)]
            if f.normal.dot(na + nb) < 0: f.normal_flip(); uv = [uv[0], uv[3], uv[2], uv[1]]
            for l in f.loops:
                i = (a0, b0, b1, a1).index(l.vert); l[uvl].uv = [(u0, ta), (u0, tb), (u1, tb), (u1, ta)][i]
    def keep_off(q, cl, body=True):
        loc, n, _, d = bvh.find_nearest(q)
        if loc is not None:
            s = (q - loc).dot(n)
            if s < cl and d < .06 * k: q = q + n * (cl - s)
        if body:
            loc2, n2, _, d2 = col_body.find_nearest(q)
            if loc2 is not None:
                s = (q - loc2).dot(n2)
                if s < cl and d2 < .06 * k: q = q + n2 * (cl - s)
        return q
    above = lambda p: p.z - hairline(p, HF, style)
    G = Vector((0, 0, -1))
    if style in ('short', 'buzz'):
        N = int({'short': 1500, 'buzz': 320}[style] * frac); made = 0; tries = 0
        while made < N and tries < N * 8:
            tries += 1; p, n = sample(); ab = above(p)
            if ab < .004 * k: continue
            top = sstep(ze + .058 * k, ze + .100 * k, p.z)
            frontness = sstep(HF['yhc'] - .02 * k, HF['yf'] + .02 * k, p.y)
            if style == 'buzz':
                L = (.009 + .006 * top) * k * (.8 + .4 * rnd.random()); W = (.008 + .004 * rnd.random()) * k; nseg = 2; lift = .0012; fl = (p - crown); fl.z -= .03 * k; kick = .35; col = 1 + (rnd.random() < .4)
            elif top > .25:
                L = (.026 + .030 * top) * k * (.72 + .5 * rnd.random()); W = (.0075 + .0075 * rnd.random()) * k; nseg = 4
                fl = Vector((.55 + .35 * noise.noise(p * (22 / k)), .62 - .25 * frontness, .10)) + Vector((noise.noise(p * (35 / k) + Vector((7, 1, 3))), noise.noise(p * (35 / k) + Vector((2, 9, 4))), 0)) * .55
                lift = .0020 + .0075 * rnd.random() ** 1.5 * top; kick = .30 + .75 * frontness * top; col = rnd.choice((0, 1, 1, 2, 2, 3))
            else:
                if ab < .010 * k and rnd.random() < .4: continue
                band = sstep(ze + .030 * k, ze + .062 * k, p.z); L = (.009 + .012 * sstep(.0, .04 * k, ab) + .006 * rnd.random() + .010 * band) * k; W = (.007 + .005 * rnd.random()) * k; nseg = 2; fl = (p - crown); fl.z -= .10 * k; fl.y += .02 * k; lift = .0012; kick = .10; col = rnd.choice((1, 1, 2, 2))
            d = tang(fl, n); d0 = (d + n * kick).normalized(); pts, ns = [p - n * .0012 * k], [n]; cur = d0
            for s_ in range(1, nseg + 1):
                q = pts[-1] + cur * (L / nseg); loc, nn, _, dist = bvh.find_nearest(q); s = (q - loc).dot(nn); tl = s_ / nseg
                mx = (lift + .010 * kick * top * math.sin(tl * math.pi * .75)) * k; s = min(max(s, (.0008 + lift * .4 * tl) * k), mx + .0006 * k)
                q = loc + nn * s; ns.append(nn); pts.append(q); cur = tang(fl * .55 + cur * .6 + Vector((0, 0, -.10 * tl)), nn)
            card(pts, ns, W, col, .62, (rnd.random() - .5) * .9, .8, .70); made += 1
        if style == 'short':                                            # flyaways
            for i in range(int(90 * frac)):
                p, n = sample()
                if p.z < ze + .07 * k: continue
                d = (n * .9 + tang(Vector((.6, .4, 0)), n) * .8 + Vector((rnd.random() - .5, rnd.random() - .5, rnd.random() - .5)) * .7).normalized(); pts = [p]; ns = [n]
                for s_ in range(3): pts.append(pts[-1] + d * .010 * k); ns.append(n); d = (d + G * .22 + Vector((.2, .1, 0))).normalized()
                card(pts, ns, .008 * k, 3, .3, 0, 1, .6)
    elif style == 'long':
        # under layers: wide dense cards; over layers: narrower, longer, wispier. Side parting back to the crown.
        ya, yb_ = HF['yf'], HF['yhc'] + .025 * k                               # the parting runs from the hairline to here
        def flow_long(q, n, side, age):
            back = sstep(HF['yhc'] - .015 * k, HF['yhc'] + .05 * k, q.y)
            f = Vector((side * 1.0, .30, -.12)) * (1 - back) + Vector(((q.x - part_x * .5) * 13 / k, .75, -.55)) * back
            low = sstep(ze + .07 * k, ze - .01 * k, q.z)
            return tang(f * (1 - low) + Vector((side * .05, .16, -1.0)) * low, n)
        layers = [(150, .040, 0, .0014, .0), (130, .034, 0, .0050, .015), (150, .025, 1, .0090, .03), (120, .016, 2, .0125, .04), (70, .012, 3, .0155, .05)]
        for li, (cnt, W0, col, clear, extra) in enumerate(layers):
            made = tries = 0; cnt = max(8, int(cnt * frac))
            while made < cnt and tries < cnt * 12:
                tries += 1
                side = 0
                if rnd.random() < .46:                                        # extra roots right beside the parting
                    y_ = ya + (yb_ - ya) * rnd.random() ** .8; side = 1 if rnd.random() < .5 else -1
                    hit = bvh.ray_cast(Vector((part_x + side * (.0004 + .016 * rnd.random() ** 1.6) * k, y_, ztop + .05 * k)), Vector((0, 0, -1)))
                    if hit[0] is None: continue
                    p, n = hit[0], hit[1]
                else: p, n = sample()
                ab = above(p)
                if ab < .007 * k: continue
                topw = sstep(ze + .04 * k, ztop - .01 * k, p.z)
                if li >= 3 and rnd.random() > .30 + .70 * topw: continue
                side = side or (1 if p.x > part_x else -1); cl = clear * k * (.75 + .5 * rnd.random()) * (.60 + .40 * topw); fwd = sstep(HF['yhc'] + .02 * k, HF['yf'] + .03 * k, p.y)
                zend = ze - (.200 + .085 * rnd.random() + .06 * rnd.random() ** 3 + extra * .5 - .05 * (1 - topw) * (li < 2) - .03 * fwd) * k
                sub = .011 * k; q = p - n * .0006 * k; nn = n; pts, ns = [q], [n]; d = flow_long(p, n, side, 0); wav = rnd.random() * 6.3; amp = .05 + .10 * rnd.random(); fr = 12 + 8 * rnd.random(); age = 0.0; drop = False; xh = None
                for s_ in range(70):
                    age += sub; loc, sn, _, dist = bvh.find_nearest(q)
                    att = q.z > ze - .035 * k and not drop
                    if att:
                        f = flow_long(q, sn, side, age); d = (d * .45 + f * .75 + Vector((math.sin(wav + age * 60 / k), 0, math.cos(wav * 2 + age * 50 / k))) * .05).normalized(); q2 = q + d * sub
                        loc, sn, _, dd_ = bvh.find_nearest(q2); drop = drop or dd_ > .016 * k; lift_ = cl * min(1.0, .25 + age / (.030 * k)) + .0085 * k * topw * math.sin(min(1.0, age / (.085 * k)) * math.pi) * (1 if li > 1 else .45); q2 = loc + sn * lift_; nn = sn
                    else:
                        drop = True; t = min(1.0, (ze - .035 * k - q.z) / (.20 * k))
                        c_ = Vector((q.x, q.y - (HF['yhc'] + .020 * k), 0)); sw = Vector((math.sin(wav + age * fr * 3.2 / k * .1), math.cos(wav * 1.7 + age * fr * 2.6 / k * .1), 0)) * amp * 1.6
                        d = (d * .58 + G * .62 + sw * .35 + (-c_.normalized() * .10 * (1 - t) if c_.length > .075 * k else Vector())).normalized(); q2 = q + d * sub; q2 = keep_off(q2, cl * .8 + .002 * k)
                        nn = (c_.normalized() * .7 + nn * .3).normalized() if c_.length > 1e-4 else nn
                    # leave the face free
                    if q2.z < ze + .052 * k and q2.y < HF['yhc'] - .040 * k:
                        xm = (.0655 - .010 * sstep(ze - .04 * k, ze - .12 * k, q2.z)) * k
                        if abs(q2.x) < xm: q2.x = side * xm
                        q2.y = max(q2.y, HF['yhc'] - .062 * k)
                    d = (q2 - q).normalized() if (q2 - q).length > 1e-5 else d; q = q2; pts.append(q); ns.append(nn)
                    if q.z < zend: break
                if len(pts) < 6: continue
                m = 8 if li < 3 else 7; idx = [int(round(i * (len(pts) - 1) / m)) for i in range(m + 1)]
                card([pts[i] for i in idx], [ns[i] for i in idx], W0 * k * (.75 + .5 * rnd.random()), col if rnd.random() < .7 else min(2, col + 1), .55 + .30 * rnd.random(), (rnd.random() - .5) * (.4 + .25 * li), .62, .80); made += 1
        # fine hairs at the parting and the temples
        for i in range(int(120 * frac)):
            p, n = sample()
            if not .003 * k < above(p) < .020 * k or p.y > HF['yhc'] + .02 * k: continue
            side = 1 if p.x > part_x else -1; d = (tang(Vector((side, .55, -.35)), n) + n * .12).normalized(); pts, ns = [p], [n]
            for s_ in range(4): q = keep_off(pts[-1] + d * .010 * k, .0012 * k, False); pts.append(q); ns.append(n); d = (tang(Vector((side, .75, -.6)), n) * .6 + d * .5 + G * .1).normalized()
            card(pts, ns, .0065 * k, 3 if rnd.random() < .75 else 2, .4, 0, .9, .7)
    else:                                                               # bun
        N = int(640 * frac); made = tries = 0
        while made < N and tries < N * 6:
            tries += 1; p, n = sample()
            if (p - bun_c).length < .046 * k:
                continue
            ab = above(p); L = (.045 + .05 * rnd.random()) * k; W = (.009 + .008 * rnd.random()) * k; nseg = 4; pts, ns = [p - n * .001 * k], [n]
            lift = (.0010 + .0022 * rnd.random() ** 2) * k
            for s_ in range(1, nseg + 1):
                t_ = tang(bun_c - pts[-1], ns[-1]); q = pts[-1] + t_ * (L / nseg); loc, nn, _, dist = bvh.find_nearest(q); q = loc + nn * lift * (.4 + .6 * min(1, s_ / 2)); pts.append(q); ns.append(nn)
                if (q - bun_c).length < .040 * k: break
            if len(pts) < 3: continue
            card(pts, ns, W, rnd.choice((0, 1, 1, 2)), .45, (rnd.random() - .5) * .25, .85, .85); made += 1
        ax = Matrix.Rotation(-.5, 3, 'X') @ Vector((0, 1, 0)); e1 = ax.cross(Vector((1, 0, 0))).normalized(); e2 = ax.cross(e1).normalized()
        for i in range(int(130 * frac)):                                # twisted bun
            a0 = rnd.random() * 6.3; h0 = (rnd.random() - .5) * 1.6; pts, ns = [], []
            for s_ in range(6):
                a = a0 + s_ * .34; h = h0 + s_ * .13; rr = .0415 * k * math.sqrt(max(.05, 1 - min(1, abs(h)) ** 2)) * (1.0 + .05 * rnd.random())
                o = e1 * math.cos(a) + e2 * math.sin(a); q = bun_c + o * rr + ax * h * .033 * k; pts.append(q); ns.append((q - bun_c).normalized())
            card(pts, ns, (.010 + .006 * rnd.random()) * k, rnd.choice((0, 1, 2)), .5, (rnd.random() - .5) * .5, .6, .8)
        for i in range(int(26 * frac)):                                 # loose ends at the bun
            a = rnd.random() * 6.3; o = e1 * math.cos(a) + e2 * math.sin(a); q = bun_c + o * .036 * k + ax * .016 * k; d = (o * .7 + ax * .6 + Vector((rnd.random() - .5, rnd.random() - .5, rnd.random() - .3)) * .6).normalized(); pts, ns = [q], [ax]
            for s_ in range(4): pts.append(pts[-1] + d * .012 * k); ns.append(ax); d = (d + G * .35).normalized()
            card(pts, ns, .010 * k, 2 if rnd.random() < .5 else 3, .5, .4, .7, .6)
        n_w = int(170 * frac); made = tries = 0                          # baby hairs along the hairline, nape wisps
        while made < n_w and tries < 5000:
            tries += 1; p, n = sample(); ab = above(p)
            if ab > .016 * k: continue
            t_ = tang(bun_c - p, n); d = (t_ * .8 + n * .25 + Vector((rnd.random() - .5, 0, rnd.random() - .5)) * .5).normalized(); pts, ns = [p - n * .0008 * k], [n]
            for s_ in range(4): q = keep_off(pts[-1] + d * (.006 + .005 * rnd.random()) * k, .0008 * k, False); pts.append(q); ns.append(n); d = (d * .7 + t_ * .25 + G * (.08 if p.z > ze else .25)).normalized()
            card(pts, ns, .008 * k, 3 if rnd.random() < .65 else 2, .35, 0, .9, .75); made += 1
        for sx in (1, -1):                                              # two loose strands framing the face
            for i in range(int(5 * max(frac, .6))):
                p = bvh.find_nearest(Vector((sx * .058 * k, HF['yhc'] - .060 * k, ze + (.040 + .004 * i) * k)))[0]; n = Vector((sx, -.5, 0)).normalized(); d = Vector((sx * .5, -.40, -.35)).normalized(); pts, ns = [p], [n]; m = 8; Ls = (.13 + .03 * rnd.random()) * k
                for s_ in range(m):
                    q = keep_off(pts[-1] + d * Ls / m, .004 * k); pts.append(q); ns.append(n)
                    d = (d * .62 + G * .42 + Vector((sx * .10 * math.sin(s_ * .9 + i), .07, 0))).normalized()
                card(pts, ns, .010 * k, rnd.choice((2, 3)), .45, .5, .6, .6)
    src.free()
    ob = bm_to_obj(bm, 'HairCards' if frac > .75 else 'HairCards_L1')
    ob.data.normals_split_custom_set_from_vertices([tuple(n) for n in nrm])
    return ob

def build_accessories(J, HF, eyes, bm0, hairsel, k, H, cloth=None):
    """Optional wearables fitted to this body: sunglasses (from the eye positions), a baseball cap (from the scalp)
    and a backpack (on the upper back). The game switches them on per person."""
    out = {}
    # sunglasses
    g = bmesh.new()
    ec = [e[0] for e in eyes]; r = eyes[0][1]
    fy = min(e.y for e in ec) - r - .007 * k
    for e in ec:
        lens = bm_box_simple(.056 * k, .006 * k, .044 * k, .014 * k)
        lens.transform(Matrix.Translation((e.x * 1.04, fy, e.z + .003 * k))); merge_into(g, lens)
    br = bm_box_simple(.022 * k, .005 * k, .007 * k, .002 * k); br.transform(Matrix.Translation((0, fy, (ec[0].z + ec[1].z) / 2 + .012 * k))); merge_into(g, br)
    for e, ear in zip(sorted(ec, key=lambda v: v.x), sorted(HF['ears'], key=lambda v: v.x)):
        sx = 1 if e.x > 0 else -1
        x = sx * (HF['hw'] - .012 * k); y0, y1 = fy + .004 * k, ear.y + .01 * k
        t = bm_box_simple(.005 * k, y1 - y0, .009 * k, .002 * k); t.transform(Matrix.Translation((x, (y0 + y1) / 2, e.z + .009 * k))); merge_into(g, t)
        hinge = bm_box_simple(abs(x - e.x * 1.04) - .025 * k, .005 * k, .008 * k, .002 * k)
        hinge.transform(Matrix.Translation(((x + e.x * 1.04 + sx * .028 * k) / 2, fy + .002 * k, e.z + .012 * k))); merge_into(g, hinge)
    out['Acc_Glasses'] = (g, 'head')
    # baseball cap: a dome over the skull cut off by one tilted plane (mid-forehead in front, above the ears, lower at the
    # back), and a brim that grows out of the front of that straight hem
    c = bmesh.new(); vm = {}; bm0.normal_update()
    hc = Vector((0, HF['yhc'], HF['ze'])); yf = HF['yf']
    zf, zb_ = HF['ze'] + .050 * k, HF['ze'] + .014 * k                       # hem height at the forehead and at the back of the head
    yb_ = max(v.co.y for v in bm0.verts if v.co.z > HF['ze'])
    n_pl = Vector((0, -(zb_ - zf), yb_ - yf)).normalized()                   # plane through (yf, zf) and (yb, zb), normal up
    p_pl = Vector((0, yf, zf))
    capf = [f for f in bm0.faces if (f.calc_center_median() - p_pl).dot(n_pl) > -.03 * k and f.calc_center_median().z > HF['ze'] - .01 * k]
    for f in capf:
        vs = []
        for v in f.verts:
            if v not in vm: vm[v] = c.verts.new(v.co + v.normal * .016 * k)
            vs.append(vm[v])
        try: c.faces.new(vs)
        except ValueError: pass
    for _ in range(3): bmesh.ops.smooth_vert(c, verts=c.verts, factor=.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)     # hides the hair's relief
    for v in c.verts: v.co += (v.co - hc).normalized() * .006 * k
    bmesh.ops.bisect_plane(c, geom=c.verts[:] + c.edges[:] + c.faces[:], plane_co=p_pl, plane_no=n_pl, clear_inner=True)
    bmesh.ops.recalc_face_normals(c, faces=c.faces)
    if sum(1 for f in c.faces if f.normal.dot(f.calc_center_median() - hc) > 0) < len(c.faces) / 2: bmesh.ops.reverse_faces(c, faces=c.faces)
    hem = sorted([v for v in c.verts if v.is_boundary and abs((v.co - p_pl).dot(n_pl)) < .002 * k and v.co.y < hc.y - .015 * k], key=lambda v: v.co.x)
    hem = [v for v, w in zip(hem, [None] + hem[:-1]) if w is None or v.co.x - w.co.x > .004 * k]
    xm = max(abs(v.co.x) for v in hem); brim = bmesh.new(); inner, outer = [], []
    for v in hem:
        t = max(-1.0, min(1.0, v.co.x / xm)); q = max(0.0, 1 - t * t)
        inner.append(brim.verts.new(v.co + Vector((0, .004 * k, .003 * k))))
        outer.append(brim.verts.new(v.co + Vector((v.co.x * .10, -.074 * k * q ** .6 - .003 * k, -.016 * k * q - .016 * k * t * t * q ** .5 - .002 * k))))
    for i in range(len(hem) - 1): brim.faces.new((inner[i], inner[i + 1], outer[i + 1], outer[i]))
    bmesh.ops.recalc_face_normals(brim, faces=brim.faces)
    bmesh.ops.solidify(brim, geom=brim.faces[:], thickness=.004 * k)
    merge_into(c, brim)
    for f in c.faces: f.smooth = True
    out['Acc_Cap'] = (c, 'head')
    # combat helmet: a thick dome, low at the back and over the ears, with a rim, side rails and a mount at the front
    hm = bmesh.new(); vm = {}
    p2 = Vector((0, yf, HF['ze'] + .056 * k)); n2 = Vector((0, -((HF['ze'] - .030 * k) - p2.z), yb_ - yf)).normalized()
    for f in [f for f in bm0.faces if (f.calc_center_median() - p2).dot(n2) > -.03 * k and f.calc_center_median().z > HF['ze'] - .05 * k]:
        vs = []
        for v in f.verts:
            if v not in vm: vm[v] = hm.verts.new(v.co + v.normal * .018 * k)
            vs.append(vm[v])
        try: hm.faces.new(vs)
        except ValueError: pass
    for _ in range(5): bmesh.ops.smooth_vert(hm, verts=hm.verts, factor=.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    for v in hm.verts: v.co += (v.co - hc).normalized() * .020 * k
    bmesh.ops.bisect_plane(hm, geom=hm.verts[:] + hm.edges[:] + hm.faces[:], plane_co=p2, plane_no=n2, clear_inner=True)
    bmesh.ops.recalc_face_normals(hm, faces=hm.faces)
    if sum(1 for f in hm.faces if f.normal.dot(f.calc_center_median() - hc) > 0) < len(hm.faces) / 2: bmesh.ops.reverse_faces(hm, faces=hm.faces)
    ed = [e for e in hm.edges if e.is_boundary]
    ex = bmesh.ops.extrude_edge_only(hm, edges=ed); nv = [v for v in ex['geom'] if isinstance(v, bmesh.types.BMVert)]
    for v in nv: v.co += (Vector((v.co.x, v.co.y, hc.z)) - hc).normalized() * -.012 * k + Vector((0, 0, -.006 * k))
    for sx in (1, -1):
        rail = bm_box_simple(.010 * k, .09 * k, .018 * k, .003 * k); rail.transform(Matrix.Translation((sx * (HF['hw'] + .030 * k), HF['yhc'] - .01 * k, HF['ze'] + .052 * k))); merge_into(hm, rail)
    mt = bm_box_simple(.040 * k, .012 * k, .034 * k, .003 * k); mt.transform(Matrix.Translation((0, yf - .032 * k, HF['ze'] + .098 * k))); merge_into(hm, mt)
    for f in hm.faces: f.smooth = True
    out['Acc_Helmet'] = (hm, 'head')
    # plate carrier: shell over the chest and back with shoulder straps, magazine pouches and a radio
    vs_ = bmesh.new(); vm = {}; sx_ = J['upperarm.L'][0].x; z0 = J['spine'][0].z + .045 * k; z1 = J['neck'][0].z + .005 * k
    def in_vest(c_):
        if not (z0 < c_.z < z1 and abs(c_.x) < sx_ - .012 * k): return False
        if c_.z > J['upperarm.L'][0].z - .03 * k: return .035 * k < abs(c_.x) < sx_ - .035 * k and abs(c_.x) > .065 * k      # straps
        return True
    for f in [f for f in bm0.faces if in_vest(f.calc_center_median())]:
        vv = []
        for v in f.verts:
            if v not in vm: vm[v] = vs_.verts.new(v.co + v.normal * .018 * k)
            vv.append(vm[v])
        try: vs_.faces.new(vv)
        except ValueError: pass
    for _ in range(9): bmesh.ops.smooth_vert(vs_, verts=vs_.verts, factor=.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    for v in vs_.verts: d_ = Vector((v.co.x, v.co.y - J['chest'][0].y, 0)); v.co += (d_.normalized() if d_.length > 1e-4 else Vector((0, -1, 0))) * .026 * k
    for v in vs_.verts:                                                 # stay outside the shirt
        o_ = Vector((0, J['chest'][0].y, v.co.z)); d_ = Vector((v.co.x, v.co.y - o_.y, 0)); r_ = d_.length
        if cloth is None or r_ < 1e-4: continue
        hit = cloth.ray_cast(o_ + d_.normalized() * .04 * k, d_.normalized(), .4 * k)
        if hit[0] is not None and abs(hit[0].x) < sx_ + .03 * k:
            need = (hit[0] - o_).length + .011 * k
            if r_ < need: v.co += d_.normalized() * (need - r_)
    bmesh.ops.recalc_face_normals(vs_, faces=vs_.faces)
    if sum(1 for f in vs_.faces if f.normal.dot(f.calc_center_median() - Vector((0, J['chest'][0].y, f.calc_center_median().z))) > 0) < len(vs_.faces) / 2: bmesh.ops.reverse_faces(vs_, faces=vs_.faces)
    ed = [e for e in vs_.edges if e.is_boundary]; ex = bmesh.ops.extrude_edge_only(vs_, edges=ed)
    for v in [g for g in ex['geom'] if isinstance(g, bmesh.types.BMVert)]:
        d_ = Vector((v.co.x, v.co.y - J['chest'][0].y, 0)); v.co -= (d_.normalized() if d_.length > 1e-4 else Vector()) * .022 * k
    def front_y(x, z): c_ = [v.co.y for v in vs_.verts if abs(v.co.x - x) < .05 * k and abs(v.co.z - z) < .05 * k]; return min(c_) if c_ else J['chest'][0].y - .12 * k
    zp = z0 + .10 * k
    for x in (-.085, 0, .085):
        pk = bm_box_simple(.066 * k, .032 * k, .125 * k, .008 * k); pk.transform(Matrix.Translation((x * k, front_y(x * k, zp) - .012 * k, zp))); merge_into(vs_, pk)
        fl = bm_box_simple(.070 * k, .010 * k, .050 * k, .004 * k); fl.transform(Matrix.Translation((x * k, front_y(x * k, zp) - .030 * k, zp + .045 * k))); merge_into(vs_, fl)
    zr = zp + .16 * k; rd = bm_box_simple(.05 * k, .03 * k, .10 * k, .008 * k); rd.transform(Matrix.Translation((.10 * k, front_y(.10 * k, zr) - .010 * k, zr))); merge_into(vs_, rd)
    pl = bm_box_simple(.15 * k, .008 * k, .05 * k, .003 * k); pl.transform(Matrix.Translation((-.02 * k, front_y(0, zr + .03 * k) - .004 * k, zr + .03 * k))); merge_into(vs_, pl)
    for f in vs_.faces: f.smooth = True
    out['Acc_Vest'] = (vs_, 'chest')
    # backpack
    zb = .70 * H; m = None
    b = bm_box_simple(.30 * k, .13 * k, .40 * k, .04 * k)
    ys = [v.co.y for v in bm0.verts if abs(v.co.z - zb) < .03 * k and abs(v.co.x) < .08 * k]
    back_y = max(ys) if ys else J['chest'][0].y + .11 * k
    b.transform(Matrix.Translation((0, back_y + .072 * k, zb - .02 * k)))
    for sx in (1, -1):
        st_ = bm_box_simple(.045 * k, .02 * k, .24 * k, .006 * k); st_.transform(Matrix.Rotation(sx * .15, 4, 'Y'))
        st_.transform(Matrix.Translation((sx * .085 * k, back_y + .012 * k, zb + .10 * k))); merge_into(b, st_)
    out['Acc_Backpack'] = (b, 'chest')
    return out

def bm_box_simple(sx, sy, sz, bevel=0.0):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bm.transform(Matrix.Diagonal((sx, sy, sz, 1.0)))
    if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=min(bevel, min(sx, sy, sz) * .45), segments=2, affect='EDGES', profile=.5)
    for f in bm.faces: f.smooth = True
    return bm

def merge_into(dst, src):
    vm = {v: dst.verts.new(v.co) for v in src.verts}
    for f in src.faces:
        try:
            nf = dst.faces.new([vm[v] for v in f.verts]); nf.smooth = f.smooth
        except ValueError: pass
    src.free()


# ------------------------------------------------------------------ eyes
def eye_mesh(eyes, k):
    """Front of the eyeballs as a polar fan around the gaze, with a slight cornea bulge. p0 = polar coordinates for the iris."""
    bm = bmesh.new(); p0 = bm.verts.layers.float_vector.new('p0'); uvl = bm.loops.layers.uv.new('UVMap')
    AL = [.17, .33, .44, .50, .66, .88, 1.15, 1.42]; NS = 22
    for c, r in eyes:
        def pt(al, be):
            rr = r + .0007 * k * max(0.0, 1 - (al / .47) ** 2) ** 1.5 + r * .055 * sstep(.70, 1.10, al) * math.cos(be) ** 2      # fuller towards the corners: the lids close on it
            dx, dy, dz = math.sin(al) * math.cos(be), -math.cos(al), math.sin(al) * math.sin(be); cg, sg = math.cos(GAZE), math.sin(GAZE)
            v = bm.verts.new(c + Vector((dx, dy * cg - dz * sg, dy * sg + dz * cg)) * rr)
            v[p0] = Vector((al * math.cos(be), al * math.sin(be), 1 if c.x > 0 else -1)); return v
        ctr = pt(0, 0); rings = [[pt(al, 2 * math.pi * j / NS) for j in range(NS)] for al in AL]
        fs = []
        for j in range(NS): fs.append(bm.faces.new((ctr, rings[0][j], rings[0][(j + 1) % NS])))
        for A, B in zip(rings, rings[1:]):
            for j in range(NS): fs.append(bm.faces.new((A[j], B[j], B[(j + 1) % NS], A[(j + 1) % NS])))
        for f in fs:
            f.smooth = True
            for l in f.loops: q = l.vert[p0]; l[uvl].uv = (q[0] * r + (.05 if c.x > 0 else 0), q[1] * r)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if sum(f.normal.y for f in bm.faces) > 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm

def lid_margins(bvh, c, r):
    """Where the lids meet the eyeball, scanned from the front: list of (theta, upper point, lower point)."""
    out = []
    for th in np.linspace(-1.05, 1.05, 43):
        def probe(ph):
            d = Vector((math.sin(th) * math.cos(ph), -math.cos(th) * math.cos(ph), math.sin(ph)))
            hit = bvh.ray_cast(c + d * r * 3, -d, r * 2.2)
            return hit[0] if hit[0] is not None and (hit[0] - c).length > r * 1.004 else None
        if probe(0.0) is not None and probe(.06) is not None and probe(-.06) is not None: continue
        st_ = next((p for p in (0.0, .06, -.06, .1, -.1) if probe(p) is None), None)
        if st_ is None: continue
        up = lo = None
        for i in range(1, 110):
            if up is None:
                q = probe(st_ + i * .01)
                if q is not None: up = q
            if lo is None:
                q = probe(st_ - i * .01)
                if q is not None: lo = q
            if up is not None and lo is not None: break
        if up is not None and lo is not None: out.append((float(th), up, lo))
    return out

def build_lashes(eyes, bvh, female, k, seed=3):
    """Thin tapered blades along both lids (opaque, hair coloured)."""
    import random
    rnd = random.Random(seed); bm = bmesh.new(); info = []
    for c, r in eyes:
        M = lid_margins(bvh, c, r); info.append((c, r, M))
        if len(M) < 8: log('lids not found', len(M)); continue
        th = np.array([m[0] for m in M]); U = np.array([m[1][:] for m in M]); D = np.array([m[2][:] for m in M]); s = 1 if c.x > 0 else -1
        N_ = 24; ts = [th[0] + (th[-1] - th[0]) * (.03 + .94 * i / (N_ - 1)) for i in range(N_)]; sm = lambda A: np.convolve(np.pad(A, 2, mode='edge'), np.array((1, 4, 6, 4, 1)) / 16, mode='valid')
        U = np.stack([sm(U[:, a_]) for a_ in range(3)], 1); rows = []
        for i, t in enumerate(ts):
            p = Vector([float(np.interp(t, th, U[:, a_])) for a_ in range(3)]); out = (p - c).normalized(); f = i / (N_ - 1); outer = f if s > 0 else 1 - f
            ln = (.0030 if female else .0022) * k * math.sin(math.pi * min(1, max(0, .06 + .88 * f))) ** .5 * (.70 + .45 * outer); fwd = Vector((out.x * .6 + s * .22 * outer, out.y, 0)).normalized()
            rows.append([bm.verts.new(p - out * .0005 * k - Vector((0, 0, .0001 * k))), bm.verts.new(p + fwd * ln * .55 + Vector((0, 0, -.00015 * k))), bm.verts.new(p + fwd * ln + Vector((0, 0, ln * .30)))])
        for r0, r1 in zip(rows, rows[1:]):
            for j in range(2):
                for fv in ((r0[j], r1[j], r1[j + 1], r0[j + 1]), (r0[j + 1], r1[j + 1], r1[j], r0[j])):          # seen from above and below
                    vs = [bm.verts.new(v.co) for v in fv]; bm.faces.new(vs).smooth = True
    bmesh.ops.remove_doubles(bm, verts=[], dist=1e-7)
    ob = bm_to_obj(bm, 'Lashes'); simple_attrs(ob, HAIR, 1, skip=1); mesh_attr_int(ob, 'trim', 20)
    return ob, info

def bm_to_obj(bm, name):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    return link(bpy.data.objects.new(name, me))


# ------------------------------------------------------------------ rig + animation
def build_armature(J):
    arm_d = bpy.data.armatures.new('Rig'); arm = link(bpy.data.objects.new('Armature', arm_d))
    select_only([arm], arm)
    bpy.ops.object.mode_set(mode='EDIT')
    for n in BONE_ORDER:
        eb = arm_d.edit_bones.new(n); eb.head, eb.tail = J[n]
        eb.align_roll(Vector((0, 0, 1)) if n.startswith('foot') else Vector((0, -1, 0)))
        if n in PARENT: eb.parent = arm_d.edit_bones[PARENT[n]]; eb.use_connect = False
    for sd in ('L', 'R'):
        K2, d, n, a = HAND_FRAMES[sd]; C = K2 - d * .022 + n * .030       # where a gun's grip sits in the closed hand
        for nm, v in (('wpn', Vector((0, 0, 0))), ('wpnf', d * .1), ('wpnu', -a * .1), ('wpnn', n * .1)):
            eb = arm_d.edit_bones.new(f'{nm}.{sd}'); eb.head = C + v; eb.tail = eb.head + d * .03
            eb.parent = arm_d.edit_bones['hand.' + sd]; eb.use_connect = False; eb.use_deform = False
    bpy.ops.object.mode_set(mode='OBJECT')
    return arm

def skin_weights(body, arm, J, k):
    select_only([body, arm], arm)
    try:
        bpy.ops.object.parent_set(type='ARMATURE_AUTO')
        log('bone heat weights done')
    except Exception as e:
        log('bone heat failed:', e)
    if not any(m.type == 'ARMATURE' for m in body.modifiers):
        am = body.modifiers.new('Armature', 'ARMATURE'); am.object = arm; body.parent = arm
    vg = {g.name: g for g in body.vertex_groups}
    for n in BONE_ORDER:
        if n not in vg: vg[n] = body.vertex_groups.new(name=n)
    idx = {g.index: g.name for g in body.vertex_groups}
    fixed = 0
    for v in body.data.vertices:
        tot = sum(g.weight for g in v.groups if g.group in idx)
        if tot < 1e-3:
            b, t = nearest_bone(v.co, J, k); vg[b].add([v.index], 1.0, 'REPLACE'); fixed += 1
    log('verts without heat weight fixed:', fixed)


def transfer_weights(ob, body):
    """Wearables that must bend with the clothes under them take the weights of the nearest point of the body."""
    from mathutils.kdtree import KDTree
    kd = KDTree(len(body.data.vertices))
    for v in body.data.vertices: kd.insert(v.co, v.index)
    kd.balance(); names = {g.index: g.name for g in body.vertex_groups}; gs = {}
    for v in ob.data.vertices:
        acc = {}
        for co, i, d in kd.find_n(v.co, 4):
            q = 1 / (d + .004)
            for g in body.data.vertices[i].groups: acc[names[g.group]] = acc.get(names[g.group], 0) + g.weight * q
        t = sum(acc.values()) or 1
        for n, w in acc.items():
            if w / t < .01: continue
            if n not in gs: gs[n] = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
            gs[n].add([v.index], w / t, 'REPLACE')


def gait_cycle(arm, J, A, k, name, nfr, run):
    """Walk or run loop with planted feet. Ankle targets for IK legs: during stance a heel-strike / foot-flat / heel-off /
    toe-off foot roll whose ground contact slides back at exactly the in-game speed (1.35 m/s walk, 4.6 m/s run), so
    nothing skates; during swing the published thigh, knee and ankle curves (walk: Kadaba 1990, run: Fukuchi 2017). The
    pelvis height is the smooth curve that best gives the published knee flexion over the stance foot; the pelvis also
    sways, rotates and drops on the swing side, the chest counter-rotates and the head stays level. Walking arms follow
    Collins 2009; running arms are an estimate (no measured curve was found). Baked to plain FK keys for export."""
    sc = bpy.context.scene; TAU = 2 * math.pi
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm.animation_data.action = act
    T = nfr / 30.0
    leg_ = (J['thigh.L'][1] - J['thigh.L'][0]).length + (J['shin.L'][1] - J['shin.L'][0]).length; rho = leg_ / .85
    speed, stance = (2.94 * rho / T, .34) if run else (1.44 * rho / T, .61)
    GAIT[name] = speed
    D = speed * T * stance
    Y0 = (J['thigh.L'][0].y + J['thigh.R'][0].y) / 2
    leg = (J['thigh.L'][1] - J['thigh.L'][0]).length + (J['shin.L'][1] - J['shin.L'][0]).length
    feet = {}
    for sd, s in (('L', 1), ('R', -1)):
        A0 = J['shin.' + sd][1]; B0 = J['foot.' + sd][1]
        Hc = Vector((A0.x, A0.y + .062 * k, 0.0)); Bc = Vector((B0.x, B0.y, 0.0))
        rest_q = arm.data.bones['foot.' + sd].matrix_local.to_quaternion()
        feet[sd] = dict(A0=A0, Hc=Hc, Bc=Bc, hb=(Bc - Hc).y, rest_q=rest_q, s=s)
    # Published sagittal curves in 10 % steps from own heel strike (degrees): thigh against the vertical, knee flexion and
    # ankle dorsiflexion. Walk: Kadaba 1990 at ~1.3 m/s, toe-off 61 %. Run: Fukuchi 2017 at 3.5 m/s, toe-off 39 %.
    PUB = dict(to=.39, th=[24.5, 21.5, 9.0, -9.7, -19.3, -16.8, -5.0, 20.0, 38.8, 36.5], kn=[12.3, 36.5, 41.2, 19.8, 20.8, 53.8, 89.9, 106.6, 80.5, 36.5],
               an=[5.4, 11.6, 26.0, 1.0, -18.7, -15.1, -9.6, -3.3, 2.2, 6.4]) if run else \
          dict(to=.61, th=[22.7, 21.0, 10.3, -1.7, -11.5, -18.2, -10.9, 7.1, 18.7, 23.1], kn=[5.0, 16.3, 13.9, 7.2, 3.0, 7.5, 29.1, 58.2, 47.7, 16.5],
               an=[-1.0, -2.1, 4.0, 6.8, 10.0, 9.0, -9.3, -7.0, 1.6, 1.0])
    Lt = (J['thigh.L'][1] - J['thigh.L'][0]).length; Ls = (J['shin.L'][1] - J['shin.L'][0]).length
    def tab(v, q):
        q = (q % 1.0) * 10; i = int(q); t = q - i; a, b, c, d = v[(i - 1) % 10], v[i % 10], v[(i + 1) % 10], v[(i + 2) % 10]
        return b + .5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)))
    def pub_phase(phi):                                  # our stance fraction -> the published one
        return phi / stance * PUB['to'] if phi < stance else PUB['to'] + (phi - stance) / (1 - stance) * (1 - PUB['to'])
    def fk(q):
        """ankle relative to the hip joint and foot pitch (toes up +) from the published angles"""
        th, kn = math.radians(tab(PUB['th'], q)), math.radians(tab(PUB['kn'], q))
        return Vector((0, -(Lt * math.sin(th) + Ls * math.sin(th - kn)), -(Lt * math.cos(th) + Ls * math.cos(th - kn)))), math.degrees(th - kn) + tab(PUB['an'], q)
    def stance_state(sd, phi):
        F = feet[sd]; x = F['s'] * (.07 if not run else .062) * k
        heel0 = Y0 - (.310 if not run else .385) * leg_
        u = phi / stance
        if not run: pitch = 20 * (1 - sstep(0, .14, u)) - 55 * sstep(.6, 1.0, u) ** 1.6
        else: pitch = 4 * (1 - sstep(0, .1, u)) - 50 * sstep(.45, 1.0, u) ** 1.4
        yh = heel0 + D * u
        if pitch >= 0: piv = Vector((x, yh, 0)); rel = F['A0'] - F['Hc']
        else: piv = Vector((x, yh + F['hb'], 0)); rel = F['A0'] - F['Bc']
        return piv + Matrix.Rotation(-math.radians(pitch), 3, 'X') @ rel, pitch
    # pelvis angles over the stride and where they put each hip joint (tilt, transverse rotation, obliquity)
    def pelvis(phi):
        if not run:
            return (.022 * k * math.sin(TAU * phi), math.radians(2 + 1.5 * math.cos(2 * TAU * phi)), -math.radians(4.5) * math.cos(TAU * phi), math.radians(4) * math.sin(TAU * (phi + .08)))
        return (.008 * k * math.sin(TAU * phi), math.radians(5 + 2 * math.cos(2 * TAU * phi)), -math.radians(7) * math.cos(TAU * phi), math.radians(5) * math.sin(TAU * phi))
    BX_ = arm.data.bones['hips'].matrix_local.to_3x3()          # the hips bone's own axes in world space (it leans forward ~11 deg)
    def hipj(sd, phi, bob):
        sway, tilt, rotY, obl = pelvis(phi); hd = J['hips'][0]
        M3 = BX_ @ Euler((tilt, rotY, obl), 'XYZ').to_matrix() @ BX_.transposed()
        return hd + M3 @ (J['thigh.' + sd][0] - hd) + Vector((sway, 0, bob))
    # pelvis height: the smooth (one bob per step) curve that best gives the published knee flexion over the stance foot
    A_, b_ = [], []
    for i in range(80):
        ph = (i + .5) / 80 * stance; a, _ = stance_state('L', ph); hj = hipj('L', ph, 0.0)
        kn = math.radians(tab(PUB['kn'], pub_phase(ph))); d2 = Lt * Lt + Ls * Ls + 2 * Lt * Ls * math.cos(kn)
        h = a.z + math.sqrt(max(1e-4, d2 - (a.x - hj.x) ** 2 - (a.y - hj.y) ** 2)) - hj.z
        w = 1.0 if run or .11 < ph < .5 else .45
        A_.append([w, w * math.cos(2 * TAU * ph), w * math.sin(2 * TAU * ph)]); b_.append(w * h)
    c0_, c1_, c2_ = np.linalg.lstsq(np.array(A_), np.array(b_), rcond=None)[0]
    amp = math.hypot(c1_, c2_); lim = (.025 if not run else .045) * k
    if amp > lim: c1_ *= lim / amp; c2_ *= lim / amp
    log(name, 'pelvis height offset %.3f m, bob amplitude %.3f m (limit %.3f)' % (c0_, min(amp, lim), lim))
    def bob_at(phi): return c0_ + c1_ * math.cos(2 * TAU * phi) + c2_ * math.sin(2 * TAU * phi)
    def foot_state(sd, phi):
        if phi < stance: return stance_state(sd, phi)
        F = feet[sd]; u = (phi - stance) / (1 - stance)
        w0, w1 = 1 - sstep(0, .55, u), sstep(.45, 1.0, u)           # hand over from the toe-off mismatch to the heel-strike one; mid-swing is the published motion
        H = lambda q: hipj(sd, q - (0 if sd == 'L' else .5), bob_at(q))
        a_end, p_end = stance_state(sd, stance - 1e-4); a_beg, p_beg = stance_state(sd, 0.0)
        f, fp = fk(pub_phase(phi)); f0, fp0 = fk(PUB['to']); f1, fp1 = fk(1.0)
        ank = H(phi) + f + (a_end - H(stance) - f0) * w0 + (a_beg - H(1.0) - f1) * w1
        ank.x = F['s'] * (.07 if not run else .062) * k
        pitch = fp + (p_end - fp0) * w0 + (p_beg - fp1) * w1
        R3 = Matrix.Rotation(-math.radians(pitch), 3, 'X')           # keep ball and heel just clear of the ground
        low = min((ank + R3 @ (F['Bc'] - F['A0'])).z, (ank + R3 @ (F['Hc'] - F['A0'])).z)
        clear = .013 * k * math.sin(math.pi * u)
        if low < clear: ank.z += clear - low
        return ank, pitch
    # IK rig: ankle targets, knee poles, foot orientation controllers
    tg = {}
    for sd, s in (('L', 1), ('R', -1)):
        ank = link(bpy.data.objects.new('ik_ank_' + sd, None)); ctl = link(bpy.data.objects.new('ik_ctl_' + sd, None))
        pole = link(bpy.data.objects.new('ik_pole_' + sd, None)); ctl.rotation_mode = 'QUATERNION'
        pole.location = (s * .12 * k, Y0 - 1.0, J['shin.' + sd][0].z)
        ik = arm.pose.bones['shin.' + sd].constraints.new('IK'); ik.target = ank; ik.pole_target = pole; ik.chain_count = 2
        cr = arm.pose.bones['foot.' + sd].constraints.new('COPY_ROTATION'); cr.target = ctl; cr.target_space = 'WORLD'; cr.owner_space = 'WORLD'
        tg[sd] = (ank, ctl, pole, ik, cr)
    # pole angle: pick the one that bends the knee forward
    best = None
    for pa in (-90, 0, 90, 180):
        for sd in ('L', 'R'):
            ank, ctl, pole, ik, cr = tg[sd]; ik.pole_angle = math.radians(pa)
            ank.location = J['shin.' + sd][1] + Vector((0, 0, .25 * k)); ctl.rotation_quaternion = feet[sd]['rest_q']
        bpy.context.view_layer.update()
        kn = arm.pose.bones['shin.L'].head; score = kn.y + abs(kn.x - J['shin.L'][0].x) * 2
        if best is None or score < best[0]: best = (score, pa)
    for sd in ('L', 'R'): tg[sd][3].pole_angle = math.radians(best[1])
    log(name, 'knee pole angle', best[1])
    hips = arm.pose.bones['hips']
    for f in range(nfr + 1):
        phi = f / nfr
        P = {}
        # pelvis
        bob = bob_at(phi); sway, tilt, rotY, obl = pelvis(phi)
        targets = {sd: foot_state(sd, (phi + (0 if sd == 'L' else .5)) % 1.0) for sd in ('L', 'R')}
        # keep both ankles within reach: drop the pelvis a little more where needed
        for sd in ('L', 'R'):
            hip = hipj(sd, phi, bob)
            a = targets[sd][0]; dxy = Vector((a.x - hip.x, a.y - hip.y)).length; reach = (.9985 if not run else .994) * leg
            if (hip - a).length > reach and dxy < reach:
                need = hip.z - a.z - math.sqrt(reach * reach - dxy * dxy)
                bob -= min(need, (.05 if not run else .06) * k)
        P['hips'] = (tilt, rotY, obl)
        lean = (2.5 if not run else 5.0)
        P['spine'] = (math.radians(lean * .6), -rotY * .35, -obl * .35)
        P['chest'] = (math.radians(lean * .4), -rotY * 1.3, -obl * .45)
        P['neck'] = (-math.radians(lean * .5), -rotY * .25, 0)
        P['head'] = (-math.radians(lean * .5) - tilt * .6, rotY * .85, obl * .2)
        for sd, sg, ph in (('L', 1, 0.0), ('R', -1, .5)):
            w = math.cos(TAU * (phi + ph))
            if not run:
                P['upperarm.' + sd] = (-.195 - .270 * w, sg * .04, -sg * A)          # about -24..+7 deg against the trunk (Collins 2009): more swing back than forward
                P['forearm.' + sd] = (.63 - .19 * w, 0, 0)                           # elbow 25 deg (arm back) .. 47 deg (arm forward)
                P['hand.' + sd] = (.08 - .04 * w, 0, 0)
            else:
                P['upperarm.' + sd] = (-.175 - .39 * w, sg * .08, -sg * (A - .1))   # -32..+12 deg
                P['forearm.' + sd] = (1.48 - .34 * w, 0, 0)                          # elbow 65..104 deg
                P['hand.' + sd] = (.18 - .05 * w, 0, 0)
        for n in BONE_ORDER:
            pb = arm.pose.bones[n]
            if n.startswith('thigh') or n.startswith('shin') or n.startswith('foot'):
                pb.rotation_euler = Euler((0, 0, 0), 'XYZ'); pb.keyframe_insert('rotation_euler', frame=f); continue
            pb.rotation_euler = Euler(P.get(n, (0, 0, 0)), 'XYZ'); pb.keyframe_insert('rotation_euler', frame=f)
        hips.location = BX_.transposed() @ Vector((sway, 0, bob)); hips.keyframe_insert('location', frame=f)     # straight up / sideways in world space
        for sd in ('L', 'R'):
            ank, ctl, pole, ik, cr = tg[sd]; a, pitch = targets[sd]
            ank.location = a; ank.keyframe_insert('location', frame=f)
            yaw = feet[sd]['s'] * math.radians(5)
            ctl.rotation_quaternion = Quaternion((0, 0, 1), yaw) @ Quaternion((1, 0, 0), -math.radians(pitch)) @ feet[sd]['rest_q']
            ctl.keyframe_insert('rotation_quaternion', frame=f)
    # bake to FK and drop the rig helpers
    sc.frame_start, sc.frame_end = 0, nfr
    select_only([arm], arm)
    bpy.ops.object.mode_set(mode='POSE'); bpy.ops.pose.select_all(action='SELECT')
    bpy.ops.nla.bake(frame_start=0, frame_end=nfr, only_selected=True, visual_keying=True, clear_constraints=True, use_current_action=True, bake_types={'POSE'})
    bpy.ops.object.mode_set(mode='OBJECT')
    for sd in ('L', 'R'):
        for o in tg[sd][:3]: bpy.data.objects.remove(o)
    for pb in arm.pose.bones:
        for c in list(pb.constraints): pb.constraints.remove(c)
    # check: feet stay planted (ankle height range in stance) and report knee flexion range
    return act

MOCAP_INFO = {}
def keyframes(arm, A, k, J=None, model=''):
    for pb in arm.pose.bones: pb.rotation_mode = 'XYZ'
    arm.animation_data_create()
    names_all = BONE_ORDER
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
            P['thigh.' + side] = (.42 * c(TAU * tt) - .05, 0, sg * .015)
            P['shin.' + side] = (-(.08 + .85 * max(0.0, s_(TAU * (tt - .5))) ** 1.3), 0, 0)
            P['foot.' + side] = (.12 * c(TAU * tt) - .32 * math.exp(-(((tt % 1) - .42) / .08) ** 2) + .05, 0, 0)
            P['upperarm.' + side] = (-.30 * c(TAU * tt) + .04, 0, -sg * A)
            P['forearm.' + side] = (.22 + .22 * max(0.0, -c(TAU * tt)), 0, 0)
            P['hand.' + side] = (.05, 0, 0)
        P['hips'] = (0, .07 * c(TAU * t), .025 * s_(TAU * t)); P['_loc'] = (0, (-.024 * c(2 * TAU * t) - .01) * k, 0)
        P['spine'] = (.04, -.03 * c(TAU * t), 0); P['chest'] = (-.01, -.07 * c(TAU * t), -.02 * s_(TAU * t))
        P['neck'] = (-.02, .02 * c(TAU * t), 0); P['head'] = (0, .02 * c(TAU * t), 0)
        return P
    def run(f):
        P = {}; t = f / 20
        for side, ph, sg in (('L', 0, 1), ('R', .5, -1)):
            tt = t + ph
            P['thigh.' + side] = (.85 * c(TAU * tt) - .22, 0, sg * .02)
            P['shin.' + side] = (-(.35 + 1.45 * max(0.0, s_(TAU * (tt - .55))) ** 1.1), 0, 0)
            P['foot.' + side] = (.22 * c(TAU * tt) - .42 * math.exp(-(((tt % 1) - .45) / .08) ** 2), 0, 0)
            P['upperarm.' + side] = (-.72 * c(TAU * tt) + .1, 0, -sg * (A - .1))
            P['forearm.' + side] = (1.30 + .2 * c(TAU * tt), 0, 0)
        P['hips'] = (0, .13 * c(TAU * t), 0); P['_loc'] = (0, (-.055 * c(2 * TAU * t) - .035) * k, 0)
        P['spine'] = (.18, 0, 0); P['chest'] = (.08, -.16 * c(TAU * t), 0); P['head'] = (-.18, 0, 0)
        return P
    def idle(f):
        P = {}; t = f / 120
        b = s_(TAU * t)
        for side, sg in (('L', 1), ('R', -1)):
            P['upperarm.' + side] = (.05 + .015 * b, 0, -sg * (A + .02 * b))
            P['forearm.' + side] = (.16 + .03 * s_(TAU * t + .7), 0, 0)
            P['hand.' + side] = (.08, 0, 0)
            P['thigh.' + side] = (.0, 0, sg * .015 + .025 * b); P['shin.' + side] = (-.03 - (.04 * max(0.0, -b) if side == 'L' else .04 * max(0.0, b)), 0, 0)
        P['chest'] = (.02 * s_(2 * TAU * t), 0, -.015 * b); P['spine'] = (.015, 0, -.01 * b)
        P['neck'] = (.03, .1 * s_(TAU * t * 2 + 1.2), 0); P['head'] = (.03 * s_(2 * TAU * t), .12 * s_(TAU * t), 0)
        P['hips'] = (0, .04 * b, .035 * b); P['_loc'] = (.012 * b * k, -.004 * k, 0)
        return P
    def sit(f):
        P = {}
        for side, sg in (('L', 1), ('R', -1)):
            P['thigh.' + side] = (1.52, 0, sg * .08); P['shin.' + side] = (-1.42, 0, 0); P['foot.' + side] = (.28, 0, 0)
            P['upperarm.' + side] = (.85, 0, -sg * (A * .5)); P['forearm.' + side] = (.6, 0, 0)
        P['spine'] = (-.10, 0, 0); P['head'] = (.10, 0, 0)
        return P
    # getting up from the back / the front, and cowering: key poses, eased in between. hips: pitch forward (+) in degrees,
    # _w: hips offset in the world (forward = -y); arms (flexion, abduction away from the side, elbow), legs (hip, knee, ankle)
    BH = arm.data.bones['hips'].matrix_local.to_3x3(); hz = J['hips'][0].z if J is not None else .96
    def pose(hip, z, y, sp, ch, nk, hd, armsL, armsR, legsL, legsR):
        P = {'hips': (math.radians(hip), 0, 0), 'spine': (math.radians(sp), 0, 0), 'chest': (math.radians(ch), 0, 0), 'neck': (math.radians(nk), 0, 0), 'head': (math.radians(hd), 0, 0)}
        for side, sg, a_, l_ in (('L', 1, armsL, legsL), ('R', -1, armsR, legsR)):
            P['upperarm.' + side] = (math.radians(a_[0]), 0, -sg * (A - math.radians(a_[1]))); P['forearm.' + side] = (math.radians(a_[2]), 0, 0); P['hand.' + side] = (.1, 0, 0)
            P['thigh.' + side] = (math.radians(l_[0]), 0, sg * .06); P['shin.' + side] = (-math.radians(l_[1]), 0, 0); P['foot.' + side] = (math.radians(l_[2]), 0, 0)
        P['_w'] = (0, y * k, z * k - hz); return P
    STAND = pose(0, hz / k, 0, 1, 0, 2, 2, (3, 0, 9), (3, 0, 9), (0, 2, 0), (0, 2, 0))
    def stand(y): q = dict(STAND); q['_w'] = (0, y * k, -.004 * k); return q
    UPBACK = [(0, pose(-86, .125, 0, 0, 0, 4, 8, (8, 32, 18), (4, 40, 22), (6, 10, -18), (3, 6, -22))),
              (12, pose(-42, .135, 0, 26, 18, 10, 12, (-38, 14, 12), (-42, 12, 10), (82, 74, 0), (70, 64, 0))),
              (26, pose(20, .39, -.30, 24, 14, -8, -10, (48, 6, 30), (40, 8, 34), (108, 124, 24), (112, 128, 24))),
              (40, pose(24, .72, -.40, 12, 6, -8, -12, (18, 2, 24), (16, 2, 24), (64, 76, 14), (60, 72, 14))), (54, stand(-.42))]
    UPFRONT = [(0, pose(86, .130, 0, -4, -4, -10, -24, (70, 62, 104), (64, 66, 100), (2, 4, -30), (4, 8, -30))),
               (12, pose(58, .34, .02, -10, -8, -10, -18, (78, 12, 16), (76, 14, 18), (42, 74, -20), (36, 70, -20))),
               (26, pose(34, .47, .02, 6, 4, -8, -10, (44, 6, 30), (40, 8, 30), (96, 92, 4), (16, 100, -24))),
               (40, pose(22, .75, -.02, 8, 4, -8, -10, (16, 2, 22), (14, 2, 22), (58, 62, 8), (30, 62, -6))), (54, stand(-.04))]
    def blend(keys, f):
        for (f0, p0), (f1, p1) in zip(keys, keys[1:]):
            if f <= f1:
                t = max(0.0, (f - f0) / (f1 - f0)); t = t * t * (3 - 2 * t)
                P = {n: tuple(p0[n][i] + (p1[n][i] - p0[n][i]) * t for i in range(3)) for n in p0}; break
        P['_loc'] = tuple(BH.transposed() @ Vector(P.pop('_w'))); return P
    def cower(f):
        b = math.sin(TAU * f / 40 * 2)
        P = pose(34 + .8 * b, .50, .04, 24, 16, 18, 14, (128, 30, 128), (132, 28, 132), (104, 122, 18), (98, 118, 18))
        P['_loc'] = tuple(BH.transposed() @ Vector(P.pop('_w'))); return P
    if J is not None:
        rt_ = math.sqrt(((J['thigh.L'][1] - J['thigh.L'][0]).length + (J['shin.L'][1] - J['shin.L'][0]).length) / .85)
        acts = [key('Idle', list(range(0, 121, 4)), idle), gait_cycle(arm, J, A, k, 'Walk', int(round(32 * rt_)), False),
                gait_cycle(arm, J, A, k, 'Run', int(round(21 * rt_)), True), key('Sit', [0, 10], sit),
                key('GetUpBack', list(range(0, 55, 2)), lambda f: blend(UPBACK, f)), key('GetUpFront', list(range(0, 55, 2)), lambda f: blend(UPFRONT, f)), key('Cower', list(range(0, 41, 2)), cower)]
    else:
        acts = [key('Idle', list(range(0, 121, 4)), idle), key('Walk', list(range(0, 33, 2)), walk),
                key('Run', list(range(0, 21, 1)), run), key('Sit', [0, 10], sit)]
    md = os.environ.get('VEGAS_MOCAP', '')
    if J is not None and md:
        # real movement: every clip except sitting comes from motion capture (Tools/mocap.py)
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); import mocap
        for a_ in acts:
            if a_.name != 'Sit' and not a_.name.startswith('Sit.'): bpy.data.actions.remove(a_)
        sit_ = next(a_ for a_ in bpy.data.actions if a_.name.startswith('Sit')); mc, info = mocap.build(arm, J, k, model, md, log); MOCAP_INFO.clear(); MOCAP_INFO.update(info); GAIT['Walk'], GAIT['Run'] = info['walk'], info['run']
        acts = [mc['Idle'], mc['Walk'], mc['Run'], sit_, mc['GetUpBack'], mc['GetUpFront'], mc['Cower'], mc['CrouchWalk'], mc['CrouchIdle'], mc['PunchR'], mc['PunchL']]
        for a_ in list(bpy.data.actions):
            if a_ not in acts: bpy.data.actions.remove(a_)
    arm.animation_data.action = acts[0]
    return acts


# ------------------------------------------------------------------ baking
def cycles_setup(sc):
    sc.render.engine = 'CYCLES'
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type = 'METAL'; prefs.get_devices()
        for d in prefs.devices: d.use = True
        sc.cycles.device = 'GPU'
        log('cycles devices:', [(d.name, d.type) for d in prefs.devices])
    except Exception as e:
        log('GPU unavailable:', e)
    sc.cycles.use_denoising = False
    if sc.world is None: sc.world = bpy.data.worlds.new('W')
    sc.world.light_settings.distance = .22


def gpu_safe(sc, fn):
    """Run a render / bake; when the GPU is out of memory (other jobs) do it on the CPU instead."""
    try: return fn()
    except RuntimeError as e:
        if sc.cycles.device != 'GPU': raise
        log('GPU failed, using the CPU:', str(e)[:90].replace('\n', ' ')); sc.cycles.device = 'CPU'; return fn()

def new_img(name):
    im = bpy.data.images.new(name, RES, RES, alpha=True, float_buffer=True)
    im.colorspace_settings.name = 'Non-Color'
    return im

def pix(img):
    a = np.empty(RES * RES * 4, np.float32); img.pixels.foreach_get(a); return a.reshape(RES, RES, 4)

def save_png(arr, path):
    h, w = arr.shape[:2]
    im = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'Non-Color'; im.alpha_mode = 'CHANNEL_PACKED'
    a = np.ones((h, w, 4), np.float32); a[..., :arr.shape[2]] = arr
    im.pixels.foreach_set(np.clip(a, 0, 1).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)

def region_attrs(low):
    me = low.data; n = len(me.polygons); tot = np.empty(n, np.int32); me.polygons.foreach_get('loop_total', tot)
    def geti(nm):
        a = np.zeros(n, np.int32)
        if nm in me.attributes: me.attributes[nm].data.foreach_get('value', a)
        return a
    regs, trim, ear, nu = geti('reg'), geti('trim'), geti('ear'), geti('newuv')
    for nm, cols in (('regA', [regs == SKIN, regs == SHIRT, regs == PANTS]), ('regB', [regs == SHOES, regs == HAIR, regs == EYE]), ('regC', [trim / 32.0, ear, nu])):
        at = me.color_attributes.new(nm, 'FLOAT_COLOR', 'CORNER')
        c = np.ones((len(me.loops), 4), np.float32)
        for i, q in enumerate(cols): c[:, i] = np.repeat(q.astype(np.float32), tot)
        at.data.foreach_set('color', c.ravel())

def bake_maps(sc, low, hi_sets):
    """hi_sets: list of (mask over low faces, [high objects], extrusion). Returns float maps."""
    mat = bpy.data.materials.new('Body'); mat.use_nodes = True
    nt = mat.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial'); em = nt.nodes.new('ShaderNodeEmission'); nt.links.new(em.outputs[0], out.inputs['Surface'])
    geo = nt.nodes.new('ShaderNodeNewGeometry')
    att = {n: nt.nodes.new('ShaderNodeAttribute') for n in ('regA', 'regB', 'regC', 'p0')}
    for n, a in att.items(): a.attribute_name = n
    uv0 = nt.nodes.new('ShaderNodeUVMap'); uv0.uv_map = 'UV0'
    tex = nt.nodes.new('ShaderNodeTexImage')
    low.data.materials.clear(); low.data.materials.append(mat)
    res = {}; allhi = [h for _, hs, _ in hi_sets for h in hs]
    for h in allhi:
        h.hide_render = True
        if not h.data.materials: h.data.materials.append(mat)
    def run(kind, name, target, src=None, samples=1, hi=None, **kw):
        t = time.time(); img = new_img(name); tex.image = img; nt.nodes.active = tex
        if src is not None: nt.links.new(src, em.inputs['Color'])
        sc.cycles.samples = samples
        for h in allhi: h.hide_render = not (hi and h in hi)
        select_only([target] + (hi or []), target)
        gpu_safe(sc, lambda: bpy.ops.object.bake(type=kind, margin=0, use_clear=True, use_selected_to_active=bool(hi), **kw))
        a = pix(img); bpy.data.images.remove(img); log('baked', name, '%.1fs' % (time.time() - t)); return a
    for n, s in (('pos', geo.outputs['Position']), ('nrm', geo.outputs['Normal']), ('regA', att['regA'].outputs['Color']), ('regB', att['regB'].outputs['Color']), ('regC', att['regC'].outputs['Color']), ('p0', att['p0'].outputs['Vector']), ('uv0', uv0.outputs['UV'])):
        res[n] = run('EMIT', n, low, s, 1)
    res['ao'] = run('AO', 'ao', low, None, 64 if not FAST else 16)
    nrm = np.zeros((RES, RES, 3), np.float32); nrm[..., 0] = nrm[..., 1] = .5; nrm[..., 2] = 1
    for mask, hs, ext in hi_sets:
        part = link(low.copy()); part.data = low.data.copy(); part.modifiers.clear()
        bm = bmesh.new(); bm.from_mesh(part.data); bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if not mask[f.index]], context='FACES'); bm.to_mesh(part.data); bm.free()
        low.hide_render = True
        a = run('NORMAL', 'normal', part, None, 4, hi=hs, cage_extrusion=ext, max_ray_distance=ext * 3.2, normal_space='TANGENT')
        low.hide_render = False
        ok = (a[..., 3] > .5) & (np.abs(a[..., :3] * 2 - 1).sum(-1) > .2) & (a[..., 2] > .5)
        nrm[ok] = a[..., :3][ok]; bpy.data.objects.remove(part)
    res['normal'] = nrm
    for h in allhi: h.hide_render = True
    return res, mat

# ------------------------------------------------------------------ texture synthesis
_RT = np.random.default_rng(5).random(1 << 16).astype(np.float32)
def vnoise(P, freq, seed=0):
    """Value noise 0..1 of points (..., 3)."""
    q = P * np.float32(freq) + np.float32(517.0 + seed * 13.7)
    i = np.floor(q).astype(np.int32); f = (q - i).astype(np.float32); u = f * f * (3 - 2 * f)
    h = (i[..., 0] * 73856093) ^ (i[..., 1] * 19349663) ^ (i[..., 2] * 83492791)
    ix, iy, iz = i[..., 0], i[..., 1], i[..., 2]
    def H(a, b, c):
        n = (ix + a) * np.int32(374761393) + (iy + b) * np.int32(668265263) + (iz + c) * np.int32(1274126177) + np.int32(seed * 7919)
        n = (n ^ (n >> 13)) * np.int32(1103515245); return _RT[(n ^ (n >> 16)) & 0xffff]
    ux, uy, uz = u[..., 0], u[..., 1], u[..., 2]
    with np.errstate(over='ignore'):
        a = H(0, 0, 0) * (1 - ux) + H(1, 0, 0) * ux; b = H(0, 1, 0) * (1 - ux) + H(1, 1, 0) * ux
        c = H(0, 0, 1) * (1 - ux) + H(1, 0, 1) * ux; d = H(0, 1, 1) * (1 - ux) + H(1, 1, 1) * ux
    return (a * (1 - uy) + b * uy) * (1 - uz) + (c * (1 - uy) + d * uy) * uz

def cells(P, freq, seed=0):
    """Distance to the nearest jittered lattice point (0..~1), for pores, freckles, moles."""
    q = P * np.float32(freq) + np.float32(321.0 + seed * 9.1); i = np.floor(q).astype(np.int32); best = np.full(q.shape[:-1], 9.0, np.float32)
    with np.errstate(over='ignore'):
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for dz in (-1, 0, 1):
                    jx, jy, jz = i[..., 0] + dx, i[..., 1] + dy, i[..., 2] + dz
                    n = jx * np.int32(374761393) + jy * np.int32(668265263) + jz * np.int32(1274126177) + np.int32(seed * 7919); n = (n ^ (n >> 13)) * np.int32(1103515245); n ^= n >> 16
                    d = (jx + _RT[n & 0xffff] - q[..., 0]) ** 2 + (jy + _RT[(n >> 3) & 0xffff] - q[..., 1]) ** 2 + (jz + _RT[(n >> 7) & 0xffff] - q[..., 2]) ** 2
                    best = np.minimum(best, d)
    return np.sqrt(best)

def ss(a, b, x): return sstep(a, b, x).astype(np.float32) if isinstance(x, np.ndarray) else sstep(a, b, x)
def gs(d, w): return np.exp(-(d / w) ** 2)

def slopes(h, P, valid):
    """Surface slopes of a height field (metres) along +u and +v of the texture."""
    def axis(ax):
        dP = np.roll(P, -1, ax) - np.roll(P, 1, ax); ln = np.linalg.norm(dP, axis=-1)
        ok = valid & np.roll(valid, -1, ax) & np.roll(valid, 1, ax); med = float(np.median(ln[ok])) if ok.any() else 1e-3
        dh = np.roll(h, -1, ax) - np.roll(h, 1, ax)
        good = ok & (ln > 1e-6) & (ln < med * 8)
        return np.where(good, dh / np.maximum(ln, 2e-5), 0), ln, good
    sx, lx, gx = axis(1); sy, ly, gy = axis(0)
    return sx, sy, lx, ly, gx & gy

def texel_size(lx, ly, good, mask):
    m = good & mask
    return float(np.median(np.sqrt(lx[m] * ly[m])) / 2) if m.any() else .001

def synth_textures(maps, C):
    st, eyes, HF, FL, J, L, k, H = C.st, C.eyes, C.HF, C.FL, C.J, C.L, C.k, C.H
    P = maps['pos'][..., :3]; N = maps['nrm'][..., :3]; P0 = maps['p0'][..., :3]; UV0 = maps['uv0'][..., :2]
    A, B, Cc = maps['regA'], maps['regB'], maps['regC']
    reg = np.full(P.shape[:2], -1, np.int8)
    for i, m in enumerate((A[..., 0], A[..., 1], A[..., 2], B[..., 0], B[..., 1], B[..., 2])): reg[m > .5] = i
    valid = reg >= 0; trim = np.rint(Cc[..., 0] * 32).astype(np.int8); ear = Cc[..., 1] > .5; newuv = Cc[..., 2] > .5
    sh = P.shape[:2]; Z = lambda v=0.0: np.full(sh, v, np.float32)
    h = Z(); det = Z(1.0); sm = Z(.3); lips, brows, beard, iris, pupil, sclera, sole, red = (Z() for _ in range(8)); hair = (reg == HAIR).astype(np.float32)
    ao = np.clip(maps['ao'][..., 0], 0, 1)
    _, _, lx, ly, good = slopes(h, P, valid)
    headm = P[..., 2] > J['neck'][1].z - .03 * k
    tx_head = texel_size(lx, ly, good, (reg == SKIN) & headm); tx_body = texel_size(lx, ly, good, (reg == SHIRT) | (reg == PANTS)); tx_hand = texel_size(lx, ly, good, (reg == SKIN) & (P[..., 2] < J['neck'][0].z - .2))
    log('texel size mm: head %.2f hands %.2f clothes %.2f, used %.0f%%' % (tx_head * 1e3, tx_hand * 1e3, tx_body * 1e3, valid.mean() * 100))
    ids = lambda r: np.nonzero(reg == r)
    def put(arr, ix, v): arr[ix] = v
    synth_skin(C, maps, reg, ear, ids(SKIN), P, P0, N, h, det, sm, lips, brows, beard, red, hair, ao, tx_head, tx_hand)
    pl = trim == 21                                                       # the strip between the lips
    for a_, v_ in ((lips, 1.0), (det, .60), (sm, .36), (brows, 0), (beard, 0), (red, .5), (hair, 0), (h, 0), (ao, .9)): a_[pl] = v_
    maps['normal'][pl] = (.5, .5, 1)
    synth_eyes(C, ids(EYE), P0, det, sm, iris, pupil, sclera, h)
    if (reg == SHIRT).any(): synth_top(C, ids(SHIRT), P, P0, N, UV0, trim, newuv, h, det, sm, tx_body)
    if (reg == PANTS).any(): synth_bottom(C, ids(PANTS), P, P0, N, UV0, trim, newuv, h, det, sm, tx_body)
    if (reg == SHOES).any(): synth_shoes(C, ids(SHOES), P, P0, N, trim, h, det, sm, sole, tx_body)
    if (reg == HAIR).any(): synth_cap(C, ids(HAIR), P, P0, N, h, det, sm, hair, tx_head)
    for nm_, a_ in (('height', h), ('detail', det), ('smooth', sm), ('lips', lips), ('brows', brows), ('beard', beard), ('red', red), ('hair', hair)):
        bad = ~np.isfinite(a_)
        if bad.any(): log('NaN in', nm_, int(bad.sum()), 'regions', np.unique(reg[bad]).tolist()); a_[bad] = 0
    sx, sy, _, _, _ = slopes(h, P, valid)
    cl = 1.1; sx, sy = np.clip(sx, -cl, cl), np.clip(sy, -cl, cl)
    n = maps['normal'] * 2 - 1; nz = np.maximum(n[..., 2], .15); n = np.stack([n[..., 0] / nz - sx, n[..., 1] / nz - sy, np.ones(sh, np.float32)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    shirt, pants, shoes = ((reg == r).astype(np.float32) for r in (SHIRT, PANTS, SHOES))
    out = {'m1': np.stack([shirt, pants, shoes, hair], -1), 'm2': np.stack([lips, brows, beard, iris], -1),
           'm3': np.stack([np.clip(det * .5, 0, 1), ao, np.clip(sm, 0, 1), sclera], -1), 'm4': np.stack([sole, np.clip(red, 0, 1), pupil, np.ones(sh, np.float32)], -1), 'n': n * .5 + .5}
    # dilate everything into the gutters (nearest valid texel)
    idx = np.arange(sh[0] * sh[1], dtype=np.int32).reshape(sh); ok = valid.copy()
    for it in range(14):
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, -1), (1, -1), (-1, 1)):
            src_ok = np.roll(ok, (dy, dx), (0, 1)); take = src_ok & ~ok
            if take.any(): idx = np.where(take, np.roll(idx, (dy, dx), (0, 1)), idx); ok |= take
    fl = idx.ravel()
    for q in out: out[q] = out[q].reshape(-1, out[q].shape[-1])[fl].reshape(sh + (out[q].shape[-1],)).astype(np.float32)
    return out

# ---- hair on skin and scalp -------------------------------------------------------------------------------------------
def hair_paint(C, P, N, ear, soft=1.0):
    """How much hair colour sits on a scalp / skin point: 1 inside the hairline, breaking up into strokes across it."""
    HF, k, style = C.HF, C.k, C.st['hair']; x, y, z = P[:, 0], P[:, 1], P[:, 2]; ze = HF['ze']
    a = (z - hairline_np(x, y, HF, style)) / k
    phi = np.arctan2(x, -(y - HF['yhc'])); R = .085
    # strokes run mostly up the hairline at the forehead and downwards behind: use a frame across / along the edge
    s = phi * R; cross = np.stack([np.cos(phi) * R * 1100, np.sin(phi) * R * 1100, z / k * 70], -1).astype(np.float32)
    n1 = vnoise(cross, 1.0, 21); n2 = vnoise(np.stack([np.cos(phi) * R * 2300, np.sin(phi) * R * 2300, z / k * 150], -1).astype(np.float32), 1.0, 22); n3 = vnoise(P, 60 / k, 23); n4 = vnoise(P, 900 / k, 24)
    w = {'short': .0070, 'buzz': .0085, 'long': .0060, 'bun': .0085}[style] * soft
    rag = (n3 - .5) * .009 + (n1 - .5) * .006 + (n4 - .5) * .004
    d = (a + rag) / w
    strokes = .30 * n2 + .25 * n1 + .45 * n4
    m = ss(.0, 1.0, d * .42 + .42 + (strokes - .5) * .62 * np.clip(1.15 - np.abs(d) * .25, 0, 1))
    if style in ('short', 'buzz'):                                          # faded sides: the skin shows through towards the edge
        side = ss(40, 70, np.degrees(np.abs(phi)))
        dens = 1 - side * (1 - ss(.0, .050, a)) * (.62 if style == 'buzz' else .45)
        grain = .55 + .55 * (n4 * .6 + n2 * .4 - .5)
        m = m * (dens + (1 - dens) * grain * .9)
    e = HF['ears'][0]; ear = ear | ((np.abs(x) > HF['hw'] - .010 * k) & (np.abs(y - e.y) < .030 * k) & (z < ze + .026 * k) & (z > ze - .07 * k))
    return np.where(ear, 0, m), a

def synth_skin(C, maps, reg, ear2, ix, P_, P0_, N_, h_, det_, sm_, lips_, brows_, beard_, red_, hair_, ao_, tx, txh):
    st, eyes, HF, FL, J, k, H = C.st, C.eyes, C.HF, C.FL, C.J, C.k, C.H; fem = st['female']; F = st.get('face', {})
    P = P_[ix].astype(np.float32); P0 = P0_[ix].astype(np.float32); N = N_[ix]; ear = ear2[ix]; ao = ao_[ix]
    x, y, z = P[:, 0], P[:, 1], P[:, 2]; ax = np.abs(x); n = len(x); ze, zm, znt, ye, ynt, ym = FL['ze'], FL['zm'], FL['znt'], FL['ye'], FL['ynt'], FL['ym']; mm = .001 * k
    head = ss(J['neck'][1].z - .06 * k, J['neck'][1].z - .015 * k, z); front = np.clip(-N[:, 1] * 1.6, 0, 1); face = head * ss(.02, .35, front) * (y < HF['yhc'])
    f_fine = 1 / max(2.3 * tx, .0007)
    n_a, n_b, n_c = vnoise(P0, 16 / k, 1), vnoise(P0, 60 / k, 2), vnoise(P0, 240 / k, 3); n_d = vnoise(P0, f_fine, 4); n_e = vnoise(P0, f_fine * .55, 5)
    h = np.zeros(n, np.float32); det = np.ones(n, np.float32); red = np.zeros(n, np.float32); sm = np.full(n, .345, np.float32)
    # ---- distances to the eyes
    eyed = np.full(n, 9.0, np.float32); el = np.zeros((n, 3), np.float32)
    for c, r in eyes:
        d = P - np.array(c, np.float32); dd = np.linalg.norm(d, axis=1) / r; m = dd < eyed; eyed[m] = dd[m]; el[m] = d[m]; er = r
    sx_ = np.sign(x); ox = el[:, 0] * sx_                                    # >0 towards the temple
    lid = ss(2.0, 1.25, eyed) * face
    # ---- base colour variation
    det += (n_a - .5) * .07 + (n_b - .5) * .075 + (n_c - .5) * .055 + (n_d - .5) * .05
    # ---- lips
    w = (.0243 + .0010 * F.get('mouth_w', 0) * .8) * k; lf = 1 + .10 * F.get('lip_full', 0); u = ax / w
    prof = np.clip(1 - u ** 2, 0, 1) ** .62; wob = (n_c - .5) * .0009 * k
    top = zm + .0074 * k * lf * prof * (1 - .10 * u) - .0017 * k * gs(x, .0042 * k) + .0010 * k * gs(ax - .0066 * k, .0034 * k) + wob
    bot = zm - .0094 * k * lf * np.clip(1 - u ** 2.4, 0, 1) ** .58 + wob
    soft = .0007 * k
    L_ = ss(0, 1, (top - z) / soft * .5 + .5) * ss(0, 1, (z - bot) / soft * .5 + .5) * (u < 1) * ss(1.0, .93, u)
    L_ = L_ * (y < ym + .018 * k) * ss(.05, .3, front) * head
    lips = L_ * (.80 + .16 * n_c + .10 * ss(.004 * k, .0, np.abs(z - zm)))
    mlz = np.interp(x, C.mouth_line[0], C.mouth_line[1]).astype(np.float32); cont = gs(z - mlz, .0011 * k) * ss(1.22, 1.05, u) * face * (y < ym + .02 * k)
    lips = np.maximum(lips, cont * .9)                                      # the line itself: soft, dark red-brown lip colour
    vl = np.abs(((x / (.00125 * k) + 1.3 * n_c + .7 * np.sin(z * 900 / k)) % 1) - .5) * 2
    h += L_ * (-.10 * mm * (1 - vl) ** 2 * (.5 + n_b)) + gs(z - top, .0007 * k) * (u < .95) * face * .06 * mm
    det *= 1 - .36 * cont - L_ * .06 * (1 - vl)
    det *= 1 + .09 * L_ * gs(z - (zm - .0052 * k * lf), .0024 * k) * gs(x, .010 * k)
    det *= 1 - .16 * face * gs(z - (bot - .0035 * k), .0030 * k) * gs(x, .012 * k)           # shadow under the lower lip
    det *= 1 + .05 * face * gs(z - top - .0010 * k, .0007 * k) * (u < .9)
    corner = np.exp(-(((ax - w * 1.02) / (.0030 * k)) ** 2 + ((z - zm) / (.0030 * k)) ** 2)) * face; det *= 1 - .10 * corner
    # ---- redness
    for c, r in eyes:
        s = 1.0 if c.x > 0 else -1.0
        red += .62 * np.exp(-np.sum((P - np.array((c.x + s * .013 * k, c.y + .004, c.z - .031 * k), np.float32)) ** 2, -1) / (.021 * k) ** 2) * (.6 + .8 * n_b)
        red += .30 * np.exp(-np.sum((P - np.array(c, np.float32)) ** 2, -1) / (.019 * k) ** 2)
    nd = np.linalg.norm((P - np.array((0, ynt + .006 * k, znt), np.float32)) / np.array((1.15, 1, 1), np.float32), axis=1)
    nose = np.exp(-(nd / (.017 * k)) ** 2) * face; red += .60 * nose * (.6 + .8 * n_b)
    alar = np.exp(-(((ax - .0165 * k) / (.0045 * k)) ** 2 + ((z - znt + .004 * k) / (.0080 * k)) ** 2)) * (y < ynt + .035 * k) * face; red += .45 * alar
    red += .55 * ear * (.5 + n_b) + .28 * face * np.exp(-(x / (.018 * k)) ** 2 - ((z - FL['zchin']) / (.013 * k)) ** 2) + .22 * face * gs(z - (ze + .042 * k), .022 * k) * gs(x, .03 * k) * n_a
    red += .25 * L_ + .45 * gs(eyed - 1.10, .09) * face
    # ---- eyes' surroundings: lids a little darker and warmer, shadow under the eyes, waterline wet
    below = np.clip(-el[:, 2] / er, 0, 9) * face
    under = face * np.exp(-((eyed - 1.50) / .30) ** 2) * ss(.2, .9, below) * ss(1.5, .2, np.abs(ox / er + .15)); det *= 1 - (.13 + .05 * n_a) * under
    upl = face * np.exp(-((eyed - 1.25) / .28) ** 2) * ss(-.1, .5, el[:, 2] / er); det *= 1 - .07 * upl
    rim = ss(1.16, 1.05, eyed) * face; sm += rim * .42; red += .25 * rim
    lash_line = np.zeros(n, np.float32)
    for c, r, M in C.lids:
        if len(M) < 6: continue
        m = (np.abs(x - c.x) < r * 1.35) & (np.abs(z - c.z) < r) & (y < c.y); th = np.array([q[0] for q in M]); i = np.nonzero(m)[0]
        d = P[i] - np.array(c, np.float32); tt = np.arctan2(d[:, 0], -d[:, 1])
        for idx_, amt, wd in ((1, .72, .00085), (2, .20, .0006)):
            X = np.array([[np.interp(t, th, [q[idx_][a] for q in M]) for a in range(3)] for t in np.linspace(th[0], th[-1], 60)]); tg = np.linspace(th[0], th[-1], 60)
            j = np.clip(((tt - th[0]) / (th[-1] - th[0]) * 59).astype(int), 0, 59); inside = (tt > th[0]) & (tt < th[-1])
            lash_line[i] = np.maximum(lash_line[i], amt * gs(np.linalg.norm(P[i] - X[j], axis=1), wd * k * 1.25) * inside)
    lw = lash_line * ss(.55, .80, eyed / 1.2) * ss(-.10, -.45, N[:, 1])
    # ---- brows: single strokes, dense in the body, loose at the ends
    brows = np.zeros(n, np.float32)
    bl, bt, bh = (.046, .0043, .0185) if fem else (.048, .0058, .0178)
    for c, r in eyes:
        s = 1.0 if c.x > 0 else -1.0; uu = (x * s - (abs(c.x) - .0185 * k)) / (bl * k); uc = np.clip(uu, 0, 1)
        arch = (.0085 if fem else .0060) * np.clip(np.sin(np.pi * np.clip(uc * 1.02, 0, 1)), 0, 1) ** 1.2 - .0052 * uc ** 1.8
        zc = c.z + (bh + arch + .0008 * F.get('brow_up', 0)) * k; th_ = bt * k * (1 - .52 * uc ** 1.5) * (.80 + .20 * ss(0, .12, uu)); v = (z - zc) / th_
        ang = np.radians(72 - 64 * ss(.0, .55, uc)) + v * .28                # hairs stand up at the inner end and lie along the brow further out
        al = uu * bl * k * np.cos(ang) + (z - zc) * np.sin(ang); ac = -uu * bl * k * np.sin(ang) + (z - zc) * np.cos(ang)
        sp = max(.00085, 1.9 * tx); ac = ac + (n_b - .5) * .0026 * k + (n_c - .5) * .0014 * k; al = al + (n_c - .5) * .0050 * k
        q1 = vnoise(np.stack([al / (.0060 * k), ac / sp, np.full(n, 3.3 + s)], -1).astype(np.float32), 1.0, 31); q2 = vnoise(np.stack([al / (.0042 * k) + 7, ac / (sp * 1.3) + 3, np.full(n, 8.1 + s)], -1).astype(np.float32), 1.0, 32)
        dens = np.clip(1.15 - np.abs(v) ** 2.2, 0, 1) * ss(-.07, .10, uu) * ss(1.06, .78, uu)
        stroke = ss(.78 - .42 * dens, 1.02 - .42 * dens, np.maximum(q1, q2 * .96) + (n_d - .5) * .25)
        b = np.clip(stroke * (dens > .02) * .36 * ss(.95, .70, uu) + .50 * dens * (.85 + .3 * n_d), 0, 1) * ((y < c.y + .010 * k) & (np.abs(z - zc) < .012 * k)) * ss(.0, .25, front)
        brows = np.maximum(brows, b); h += b * .05 * mm
    brows = np.maximum(brows, lw * face)
    # ---- stubble zone (men): follicles rather than a flat tint
    beard = np.zeros(n, np.float32)
    if not fem:
        ear_y = sum(e.y for e in HF['ears']) / 2
        btop = zm + .012 * k + (ze - .020 * k - (zm + .012 * k)) * np.clip((ax - .028 * k) / (.034 * k), 0, 1) ** 1.3
        zone = ss(btop + .010 * k, btop - .006 * k, z + (n_b - .5) * .012 * k) * ss(FL['zchin'] - .058 * k, FL['zchin'] - .020 * k, z + (n_b - .5) * .016 * k) * ss(ear_y + .012 * k, ear_y - .028 * k, y)
        must = ss(znt - .009 * k, znt - .0165 * k, z) * ss(zm + .003 * k, zm + .008 * k, z) * ss(.032 * k, .020 * k, ax)
        goat = ss(zm - .010 * k, zm - .015 * k, z) * ss(.026 * k, .015 * k, ax)
        bd = np.clip(np.maximum(np.maximum(zone * (.55 + .45 * ss(ze - .03 * k, zm, z)), must), goat * zone), 0, 1) * (1 - L_) * head * (y < HF['yhc'])
        dots = ss(.42, .78, n_d * .6 + n_e * .4)
        beard = bd * (.46 + .54 * dots); h += bd * (dots - .4) * .035 * mm; sm -= .05 * bd
    # ---- pores and micro relief
    nosez = np.exp(-(nd / (.024 * k)) ** 2) * face; cheekz = face * np.exp(-(((ax - .030 * k) / (.018 * k)) ** 2 + ((z - (ze - .036 * k)) / (.022 * k)) ** 2)); foreh = face * ss(ze + .018 * k, ze + .032 * k, z)
    po = np.clip(.45 * head + .9 * nosez + .75 * cheekz + .28 * foreh, 0, 1.3) * (1 - L_) * (1 - lid * .8); po = np.where(ear, .15, po)
    pore = ss(.46, .16, cells(P0, 1 / max(.0016 * k, 3.3 * tx), 7)) if tx < .0012 else 0
    h += -po * .080 * mm * pore + (n_d - .5) * .075 * mm * (.45 + .55 * po) * (1 - .6 * L_) + (n_e - .5) * .085 * mm * (.5 + .5 * head) + (n_c - .5) * .12 * mm
    det *= 1 - .045 * po * pore
    # ---- wrinkles
    old = .55 if fem else 1.0
    def line(d, w, amp):
        nonlocal h, det
        g = gs(d, w); h -= g * amp * mm * old; det *= 1 - .10 * old * g * min(1.0, amp / .25)
    wb = (n_a - .5) * .006 * k + (n_b - .5) * .0016 * k
    for zz, a in ((.030, .12), (.041, .16), (.0525, .12)):
        m = face * gs(x, .034 * k) * (.5 + n_a); d = z - (ze + zz * k + .004 * k * np.cos(x / (.03 * k)) + wb); g = gs(d, .0011 * k) * m; h -= g * a * mm * old; det *= 1 - .05 * old * g
    for s in (1, -1):
        m = face * gs(z - (ze + .014 * k), .009 * k); g = gs(x - s * .0062 * k - .0012 * k * np.sin(z * 500 / k), .0010 * k) * m; h -= g * .12 * mm * old; det *= 1 - .06 * old * g
    cx_, cz_ = ox - 1.30 * er, el[:, 2] + .05 * er; rr = np.hypot(cx_, cz_); ph = np.arctan2(cz_, cx_)
    for a in (-38, -14, 9, 32):
        g = gs((ph - math.radians(a) - (n_a - .5) * .25) * rr, .0008 * k) * ss(.003 * k, .007 * k, rr) * ss(.020 * k, .011 * k, rr) * head * (np.abs(ph) < 1.2); h -= g * .10 * mm * old; det *= 1 - .05 * old * g
    for q, a in ((1.36, .10), (1.56, .07)):
        g = gs((eyed - q) * er + (n_b - .5) * .0012 * k, .0007 * k) * ss(.25, .7, below) * face * ss(1.3, .5, np.abs(ox / er)); h -= g * a * mm * old
    t = np.clip((znt - .003 * k - z) / (znt - .003 * k - (zm - .004 * k)), 0, 1); nl = ax - (.0185 + .0115 * t ** 1.2) * k
    g = gs(nl, .0019 * k) * face * ss(-.10, .10, (znt + .001 * k - z) / (.02 * k)) * ss(zm - .010 * k, zm - .002 * k, z); h -= g * .24 * mm * old; det *= 1 - .07 * old * g; red += .12 * g
    zn = J['neck'][1].z
    for q, a in ((-.030, .09), (-.052, .07)):
        g = gs(z - (zn + q * k - .010 * k * np.cos(x / (.05 * k)) + wb), .0014 * k) * ss(.0, .4, front) * ss(.050 * k, .025 * k, ax) * (1 - ss(zn - .005 * k, zn + .01 * k, z)) * (z > J['neck'][0].z); h -= g * a * mm; det *= 1 - .03 * g
    # ---- moles and freckles
    import random
    rnd = random.Random(sum(map(ord, C.name)) * 7)
    for i in range(5 if not fem else 4):
        px = rnd.uniform(-.055, .055) * k; pz = rnd.uniform(zm - .035 * k, ze + .045 * k) if i < 3 else rnd.uniform(J['neck'][0].z + .02 * k, zm - .05 * k)
        g = np.exp(-(((x - px) ** 2 + (z - pz) ** 2) / (rnd.uniform(.0008, .0014) * k) ** 2)) * (N[:, 1] < -.1) * head * (eyed > 2.1) * (1 - L_) * ss(.006 * k, .012 * k, np.hypot(x * .4, z - zm)); det *= 1 - .48 * g; h += g * .12 * mm
    if C.name in ('human_f2', 'human_m'):
        fr = ss(.36, .20, cells(P0, 330 / k, 9) + (n_c - .5) * .2) * ss(.35, .75, n_a * .5 + n_b * .5); amt = face * np.exp(-((ax - .022 * k) / (.030 * k)) ** 2 - ((z - (ze - .022 * k)) / (.026 * k)) ** 2) * (.22 if fem else .14); det *= 1 - fr * amt
    # ---- smoothness zones
    tz = np.clip(np.exp(-(x / (.020 * k)) ** 2) * foreh + 1.1 * nosez + .5 * face * np.exp(-(x / (.012 * k)) ** 2 - ((z - FL['zchin']) / (.012 * k)) ** 2), 0, 1.2)
    sm += .15 * tz - .035 * cheekz + (n_d - .5) * .08 + (n_b - .5) * .06 - .06 * po * (pore if not isinstance(pore, int) else 0) + .05 * lid
    sm = sm * (1 - L_) + L_ * (.54 + .16 * gs(z - zm, .0028 * k) + .10 * (vl - .5)); sm += .08 * ear
    # ---- limbs: elbows, knees, knuckles, nails (hands are evaluated in their straight, un-relaxed pose)
    body = 1 - head
    for sd in 'LR':
        e = np.array(J['forearm.' + sd][0], np.float32); d = np.linalg.norm(P - e, axis=1); g = np.exp(-(d / (.042 * k)) ** 2) * ss(.0, .5, N[:, 1]); red += .55 * g * (.5 + n_b); h += g * (np.abs(vnoise(P0, 110 / k, 41) - .5) - .25) * .30 * mm; det *= 1 - .07 * g
        e = np.array(J['shin.' + sd][0], np.float32); d = np.linalg.norm(P - e, axis=1); g = np.exp(-(d / (.055 * k)) ** 2) * ss(.0, .5, -N[:, 1]); red += .45 * g * (.4 + n_b); h += g * (np.abs(vnoise(P0, 120 / k, 42) - .5) - .25) * .30 * mm; det *= 1 - .05 * g
        hi = C.hand[sd]; K2, d_, n_, a_ = (np.array(hi[q], np.float32) for q in ('K2', 'd', 'n', 'a'))
        W = np.array(J['hand.' + sd][0], np.float32); m = np.nonzero((x * (1 if sd == 'L' else -1) > .12 * k) & (np.linalg.norm(P0 - K2, axis=1) < .16 * k))[0]
        if not len(m): continue
        r = P0[m] - K2; sv, hv, wv = r @ d_, r @ n_, r @ a_; dors = ss(.15, -.35, hv / (.010 * k))
        red[m] += .16 * (.4 + n_b[m])
        vein = np.abs(vnoise(P0[m] * np.array((1, 1, .4), np.float32), 46 / k, 44) - .5); h[m] += ss(.10, .02, vein) * .10 * mm * ss(.0, -.04 * k, sv) * ss(-.095 * k, -.06 * k, sv) * (hv < 0)
        h[m] += (np.abs(vnoise(P0[m], 420 / k, 45) - .5) - .25) * .10 * mm                # fine skin lines
        for fi in hi['fingers']:
            st_, tip = fi['base'], fi['tip']; Lf = tip - st_; wc = fi['w'][0] + fi['w'][1] * sv; hc_ = fi['h'][0] + fi['h'][1] * sv
            on = gs(wv - wc, .0085 * k) * (sv > st_ - .02 * k)
            dz = hv - hc_                                                                  # < 0 on the back of the finger
            for fr_, amp, wd in ((.02, .20, .0062), (.46, .34, .0048), (.745, .22, .0034)):
                q = (sv - (st_ + fr_ * Lf)); bk = on * ss(.001 * k, -.003 * k, dz) * gs(q, wd * k)
                h[m] += bk * (np.cos(q / (.00085 * k) + (n_c[m] - .5) * 3) * .11 + .10) * amp * 2.2 * mm; red[m] += .55 * bk; det[m] *= 1 - .07 * bk
            for fr_ in (.44, .74):                                                        # creases on the palm side
                q = (sv - (st_ + fr_ * Lf)); pk = on * ss(-.001 * k, .003 * k, dz) * gs(q, .0008 * k); h[m] -= pk * .22 * mm; det[m] *= 1 - .10 * pk; red[m] += .2 * pk
            nl_ = (tip - .0015 * k - sv) / (.0115 * k); nwv = (wv - wc) / (.0052 * k)         # nail: 0 at the free edge, 1 at the cuticle
            sd_ = np.maximum(np.maximum(nl_ - 1 - .10 * (1 - nwv ** 2), -nl_ - .05), np.abs(nwv) - 1) * .0052 * k
            bk = ss(.0002 * k, -.0015 * k, dz) * (np.abs(wv - wc) < .009 * k); nail = ss(.0004 * k, -.0004 * k, sd_) * bk
            edge = gs(sd_, .0006 * k) * bk
            h[m] += nail * .16 * mm - edge * .22 * mm; sm[m] = sm[m] * (1 - nail) + nail * .60; red[m] = red[m] * (1 - nail) + nail * .42
            free = nail * ss(.14, .03, nl_); det[m] = det[m] * (1 - nail * .75) + nail * .75 * (1.10 + .16 * free + .08 * gs(nl_ - .95, .10)); red[m] *= 1 - .8 * free; det[m] *= 1 - .20 * edge
        tip = np.array(hi['Ttip'], np.float32); ut = np.array(hi['u'], np.float32); nt = np.array(hi['tnail'], np.float32); wt = np.cross(ut, nt)
        r = P0[m] - tip; s_ = r @ ut; hh = r @ nt; ww = r @ wt
        near = (np.linalg.norm(r, axis=1) < .03 * k); nl_ = (-.0015 * k - s_) / (.0135 * k); nwv = (ww - hi['tw']) / (.0066 * k)
        sd_ = np.maximum(np.maximum(nl_ - 1 - .10 * (1 - nwv ** 2), -nl_ - .05), np.abs(nwv) - 1) * .0066 * k
        bk = near * ss(.0, .0025 * k, hh - hi['th']); nail = ss(.0004 * k, -.0004 * k, sd_) * bk; edge = gs(sd_, .0006 * k) * bk
        h[m] += nail * .16 * mm - edge * .22 * mm; sm[m] = sm[m] * (1 - nail) + nail * .60; red[m] = red[m] * (1 - nail) + nail * .42; det[m] = det[m] * (1 - nail * .75) + nail * .75 * (1.10 + .16 * ss(.14, .03, nl_)); det[m] *= 1 - .20 * edge
        q = (-s_ - .030 * k); bk = near * ss(.0, .003 * k, hh - hi['th']) * gs(q, .004 * k); h[m] += bk * np.cos(q / (.0009 * k)) * .16 * mm; red[m] += .4 * bk
    # arm / leg hair as a hint of darker flecks for men
    if not fem:
        fl = ss(.72, .86, vnoise(P0 * np.array((1, 1, .22), np.float32), 900 / k, 47)) * body; det *= 1 - .07 * fl
    # ---- hair painted on the skin
    hp, ab = hair_paint(C, P, N, ear); hp = hp * head
    wz = ss(1.0, 1.25, eyed); hp = hp * wz
    hair_[ix] = np.clip(hp, 0, 1); det *= 1 - hp * .10; sm = sm * (1 - hp) + .32 * hp
    nm_ = maps['normal'][ix]; q = (gs(z - mlz, .0021 * k) * ss(1.45, 1.10, u) * face)[:, None]; fl = np.array((.5, .5, 1), np.float32); maps['normal'][ix] = nm_ * (1 - q * .85) + fl * (q * .85); ao = np.maximum(ao, .72 * q[:, 0]); ao_[ix] = np.maximum(ao_[ix], .72 * q[:, 0])
    # crevices keep a little warmth
    det *= 1 - .10 * (1 - ao) * face
    h_[ix] = h; det_[ix] = det; sm_[ix] = sm; lips_[ix] = np.clip(lips, 0, 1); brows_[ix] = brows * (1 - hp); beard_[ix] = np.clip(beard, 0, 1) * (1 - hp); red_[ix] = np.clip(red, 0, 1) * (1 - hp)

def synth_eyes(C, ix, P0_, det_, sm_, iris_, pupil_, sclera_, h_):
    q = P0_[ix]; al = np.hypot(q[:, 0], q[:, 1]); be = np.arctan2(q[:, 1], q[:, 0]); s = q[:, 2]; n = len(al)
    R_i, R_p = .470, .165
    ring = lambda f, g, sd: vnoise(np.stack([np.cos(be) * f, np.sin(be) * f, al * g + s * 3], -1).astype(np.float32), 1.0, sd)
    wob = (ring(3, 0, 61) - .5) * .010
    ir = ss(R_i + .022, R_i - .012, al + wob); pu = ss(R_p + .012, R_p - .012, al + wob * .6)
    t = np.clip((al - R_p) / (R_i - R_p), 0, 1)
    fib = ring(17, 7, 62) * .55 + ring(34, 10, 63) * .45; fib2 = ring(26, 4, 64); crypt = ss(.62, .80, ring(7, 13, 65)) * gs(t - .45, .25)
    col = gs(t - .28, .07)                                                                # collarette
    d = .70 + .62 * (fib - .5) + .34 * np.where(fib2 > .56, 1, 0) * ss(.1, .4, t) * (1 - t * .6) + .22 * col + .32 * gs(t - .16, .12) - .30 * crypt
    d *= 1 - .62 * ss(.74, 1.0, t)                                                        # limbal ring
    d *= 1 - .25 * ss(.10, .0, t)
    d *= 1.08 - .16 * ss(-.2, .5, q[:, 1] / .47)                                           # darker under the upper lid
    sc = 1 - ir
    ang = np.abs(np.cos(be)); vein = ss(.060, .012, np.abs(vnoise(np.stack([q[:, 0] * 9 + s, q[:, 1] * 24, np.full(n, 2.0)], -1).astype(np.float32), 1.0, 66) - .5)) * ss(.55, 1.0, al) * ang
    edge = ss(.62, 1.15, al)
    scl = np.clip(sc * (1 - .17 * edge - .16 * vein - .14 * gs(al - R_i - .02, .03)), 0, 1)
    dd = ir * d + (1 - ir) * (.86 - .16 * edge)
    det_[ix] = dd; sm_[ix] = .93; iris_[ix] = ir; pupil_[ix] = pu; sclera_[ix] = scl
    h_[ix] = 0

def synth_cap(C, ix, P_, P0_, N_, h_, det_, sm_, hair_, tx):
    HF, k, style = C.HF, C.k, C.st['hair']; P = P_[ix].astype(np.float32); P0 = P0_[ix].astype(np.float32); N = N_[ix]; x, y, z = P0[:, 0], P0[:, 1], P0[:, 2]; mm = .001 * k; n = len(x)
    hp, a = hair_paint(C, P0, N, np.zeros(n, bool))
    cr = np.array((.010 * k, HF['yhc'] + .035 * k, HF['ztop']), np.float32); q = P0 - cr; phi = np.arctan2(q[:, 0], -q[:, 1]); rad = np.linalg.norm(q, axis=1)
    if style == 'bun': bc = np.array(C.bun_c, np.float32); q = P0 - bc; ax = np.arctan2(q[:, 2], q[:, 0]); phi = ax; rad = np.linalg.norm(q, axis=1)
    sp = max(.0011, 2.2 * tx)
    if style in ('buzz', 'short'):
        gr = vnoise(P0 * np.array((1, 1, .55), np.float32), 1 / sp, 71); g2 = vnoise(P0 * np.array((1, 1, .45), np.float32), .45 / sp, 72); g3 = vnoise(P0, 38 / k, 73); g4 = vnoise(P0, 14 / k, 74)
        strand = gr * .55 + g2 * .45; amp = .26 if style == 'buzz' else .34
        h = (strand - .5) * amp * mm + (g3 - .5) * .5 * mm; det = .74 + (strand - .5) * 1.15 + (g3 - .5) * .30 + (g4 - .5) * .16
    else:
        R = .09 * k; u1 = vnoise(np.stack([np.cos(phi) * R / sp, np.sin(phi) * R / sp, rad / (.035 * k)], -1).astype(np.float32), 1.0, 75); u2 = vnoise(np.stack([np.cos(phi) * R / sp * .4, np.sin(phi) * R / sp * .4, rad / (.06 * k)], -1).astype(np.float32), 1.0, 76); u3 = vnoise(np.stack([np.cos(phi) * 14, np.sin(phi) * 14, rad / (.09 * k)], -1).astype(np.float32), 1.0, 77)
        strand = u1 * .5 + u2 * .5; h = (strand - .5) * .42 * mm + (u3 - .5) * .9 * mm; det = .70 + (strand - .5) * 1.05 + (u3 - .5) * .45
        if style == 'long':
            pt = gs(x - .016 * k, .0016 * k) * (y < HF['yhc'] + .03 * k) * (z > HF['ze'] + .05 * k); hp = hp * (1 - .55 * pt); h -= pt * .5 * mm
    hair_[ix] = np.clip(hp, 0, 1); det_[ix] = 1 + (np.clip(det, .18, 1.7) - 1) * np.clip(hp * 1.1, 0, 1); sm_[ix] = .36 * (1 - hp) + hp * (.26 + .16 * strand); h_[ix] = h * np.clip(hp, 0, 1)

# ---- cloth -----------------------------------------------------------------------------------------------------------
def cloth_uv(ix, P, UV0, newuv):
    """Metric fabric coordinates (u across, v along the grain) from the sewing-pattern layout of the base mesh."""
    h, w = P.shape[:2]; r, c = ix; c2 = np.minimum(c + 1, w - 1); dP = np.linalg.norm(P[r, c2] - P[r, c], axis=-1); dU = np.linalg.norm(UV0[r, c2] - UV0[r, c], axis=-1)
    ok = (dP > 1e-6) & (dP < .004) & (dU > 1e-9) & ~newuv[ix]
    s = float(np.median(dP[ok] / dU[ok])) if ok.any() else 1.0
    return UV0[ix][:, 0] * s, UV0[ix][:, 1] * s

def stitch(d, s, tx, pitch=.0042, duty=.62, w=None):
    """A row of stitches: distance d from the seam line, running coordinate s. 0..1."""
    w = w or max(.0008, 1.0 * tx); return gs(d, w) * ss(duty + .12, duty - .12, np.abs(((s / pitch) % 1) - .5) * 2)

def weave(kind, u, v, P, tx, k):
    """Micro relief (metres) and brightness of a fabric."""
    mm = .001; p = lambda m: max(m, 2.4 * tx)
    n1 = vnoise(np.stack([u / p(.0011), v / .016, np.full_like(u, 1.5)], -1), 1.0, 81); n2 = vnoise(np.stack([u / .012, v / p(.0011), np.full_like(u, 4.5)], -1), 1.0, 82); n3 = vnoise(P, 900 / k, 83); n4 = vnoise(P, 120 / k, 84); n5 = vnoise(P, 24 / k, 85)
    if kind == 'denim':
        q = (u * .90 + v * .44) / p(.0020); tw = np.sin(2 * np.pi * q + (n4 - .5) * 1.2)
        return (tw * .060 + (n1 - .5) * .12 + (n3 - .5) * .06) * mm, 1 + tw * .055 + (n1 - .5) * .17 + (n2 - .5) * .08 + (n3 - .5) * .12 + (n4 - .5) * .10 + (n5 - .5) * .08
    if kind == 'twill':
        q = (u * .80 + v * .60) / p(.0015); tw = np.sin(2 * np.pi * q)
        return (tw * .040 + (n3 - .5) * .05) * mm, 1 + tw * .030 + (n1 - .5) * .06 + (n3 - .5) * .06 + (n4 - .5) * .05 + (n5 - .5) * .05
    if kind == 'jersey':
        q = np.sin(2 * np.pi * u / p(.0016)); r = np.sin(2 * np.pi * v / p(.0019) + q * 1.1)
        return (q * .035 + r * .018 + (n3 - .5) * .05) * mm, 1 + q * .018 + (n1 - .5) * .05 + (n3 - .5) * .05 + (n4 - .5) * .05 + (n5 - .5) * .05
    if kind == 'pique':
        a = np.sin(2 * np.pi * u / p(.0026)); b = np.sin(2 * np.pi * v / p(.0026) + np.where(a > 0, np.pi, 0)); q = a * b
        return (q * .075 + (n3 - .5) * .04) * mm, 1 + q * .060 + (n3 - .5) * .05 + (n4 - .5) * .05 + (n5 - .5) * .04
    if kind == 'rib':
        q = np.sin(2 * np.pi * u / max(.0032, 3.0 * tx)); q = np.sign(q) * np.abs(q) ** .6
        return (q * .13 + (n3 - .5) * .03) * mm, 1 + q * .055 + (n3 - .5) * .04 + (n4 - .5) * .04 + (n5 - .5) * .04
    q = np.sin(2 * np.pi * u / p(.0014)) * np.sin(2 * np.pi * v / p(.0014))          # plain weave
    return (q * .030 + (n3 - .5) * .045) * mm, 1 + (n1 - .5) * .035 + (n2 - .5) * .035 + (n3 - .5) * .045 + (n4 - .5) * .05 + (n5 - .5) * .05

def synth_top(C, ix, P_, P0_, N_, UV0_, trim_, newuv_, h_, det_, sm_, tx):
    st, J, k, H, L, T = C.st, C.J, C.k, C.H, C.L, C.top; P = P_[ix].astype(np.float32); P0 = P0_[ix].astype(np.float32); N = N_[ix]; trim = trim_[ix]; x, y, z = P0[:, 0], P0[:, 1], P0[:, 2]; mm = .001 * k; n = len(x); kind = T['kind']
    u, v = cloth_uv(ix, P_, UV0_, newuv_); u, v = u.astype(np.float32), v.astype(np.float32)
    fab = {'tee': 'jersey', 'polo': 'pique', 'fitted': 'rib', 'blouse': 'plain'}[kind]
    h, det = weave(fab, u, v, P0, tx, k); sm = np.full(n, {'tee': .16, 'polo': .17, 'fitted': .20, 'blouse': .30}[kind], np.float32); cloth = trim == 0
    nd, th = neck_fn_np(P0, st, J, k, C.neck_r); nd = nd.astype(np.float32); th = th.astype(np.float32)
    n_a = vnoise(P0, 30 / k, 91); n_b = vnoise(P0, 11 / k, 92); det = det * (1 + (n_b - .5) * .06)
    def seam(d, amp=.22, w=.0011, dark=.10, on=1.0):
        nonlocal h, det
        g = gs(d, max(w * k, 1.1 * tx)) * on; h = h - g * amp * mm; det = det * (1 - dark * g)
    def rows(d, s, offs, on=1.0, amp=.16, bright=.06, pitch=.0042):
        nonlocal h, det
        for o in offs: q = stitch(d - o * k, s, tx, pitch) * on; h = h + q * amp * mm; det = det * (1 + bright * q); g = gs(d - o * k, 2.4 * max(.0008, tx)) * on; h = h - g * .07 * mm; det = det * (1 - .035 * g)
    neck_on = cloth & (z > J['chest'][0].z) & (nd < .08 * k); s_n = th * (C.neck_r + .02 * k)
    if kind in ('tee', 'fitted'):
        wd = .020 if kind == 'tee' else .011; rib = np.where(neck_on, ss(wd * k + .0006, wd * k - .0006, nd), 0)
        rb = np.sin(2 * np.pi * s_n / max(.0026, 3.0 * tx)); h = h * (1 - rib) + rib * (rb * .10 + .35) * mm; det = det * (1 - rib) + rib * (1 + rb * .05)
        seam(nd - wd * k, .30, .0010, .16, neck_on); rows(nd, s_n, (wd + .0035, wd + .0080) if kind == 'tee' else (wd + .003,), neck_on)
    if kind == 'blouse':
        wd = .009; b = np.where(neck_on, ss(wd * k + .0006, wd * k - .0006, nd), 0); h = h + b * .30 * mm; seam(nd - wd * k, .26, .0010, .14, neck_on); rows(nd, s_n, (wd + .002,), neck_on, .10, .04)
        # wrap front: one side lies over the other, from the neckline point to the waist
        zv = J['chest'][1].z - .02 * k; d = (x + .02 * k) * .80 + (z - (L['waist'] + .16 * k)) * .30; on = cloth * ss(.2, .6, -N[:, 1]) * (nd > .004 * k); seam(d, .9, .0016, .22, on); rows(d, z, (-.004,), on, .10, .04)
        pl = np.abs(((x / (.016 * k) + (n_a - .5) * 1.2) % 1) - .5) * 2; gz = ss(L['waist'] + .10 * k, L['waist'] + .01 * k, z) * cloth; h = h + gz * (pl - .5) * .9 * mm; det = det * (1 + gz * (pl - .5) * .10)
    if kind == 'polo':
        fr = cloth * ss(.15, .45, -N[:, 1]) * (y < J['chest'][1].y); zt = J['neck'][0].z + .02 * k; zb_ = J['chest'][1].z - .105 * k
        pw = .0165 * k; inn = ss(pw + .0005, pw - .0005, np.abs(x)) * ss(zb_ - .0005, zb_ + .0005, z) * fr; h = h + inn * .45 * mm
        dq = np.maximum(np.abs(x) - pw, zb_ - z); seam(dq, .40, .0010, .18, fr * (z > zb_ - .01 * k)); rows(-dq, z + x, (.0025,), fr * (z > zb_), .14, .05); seam(x - .002 * k, .16, .0009, .08, inn)
        for zz in (zt - .030 * k, zt - .072 * k, zt - .114 * k):
            r = np.hypot(x, z - zz); bt = ss(.0060 * k, .0052 * k, r) * fr * (z < zt + .01 * k); h = h + bt * (.9 - .35 * ss(.0040 * k, .0030 * k, r)) * mm; det = det * (1 - bt) + bt * (1.22 - .30 * gs(r - .0038 * k, .0008 * k) - .45 * gs(np.hypot(np.abs(x) - .0011 * k, z - zz), .0008 * k)); sm = sm * (1 - bt) + bt * .55; g = gs(r - .0064 * k, .0010 * k) * fr * (z < zt + .01 * k); det = det * (1 - .22 * g)
    # sleeve ends
    sb, stt = T['sleeve']
    for sd, s in (('L', 1), ('R', -1)):
        a, b = J[sb + '.' + sd]; dv = np.array((b - a).normalized(), np.float32); p0 = np.array(a + (b - a) * stt, np.float32); dd = -((P0 - p0) @ dv); r = P0 - p0 + dd[:, None] * dv
        on = cloth & (x * s > J['upperarm.L'][0].x * .8) & (dd < .09 * k) & (np.linalg.norm(r, axis=1) < .10 * k)
        e1 = np.cross(dv, np.array((0, 1, 0), np.float32)); e1 /= np.linalg.norm(e1); e2 = np.cross(dv, e1); ang = np.arctan2(r @ e1, r @ e2); s_s = ang * .055 * k
        if kind == 'polo':
            rib = on * ss(.030 * k + .0006, .030 * k - .0006, dd); rb = np.sin(2 * np.pi * s_s / max(.0026, 3 * tx)); h = h * (1 - rib) + rib * (rb * .12 + .30) * mm; det = det * (1 - rib) + rib * (1 + rb * .06); seam(dd - .030 * k, .30, .001, .16, on); tip = on * (gs(dd - .010 * k, .0022 * k) + gs(dd - .018 * k, .0012 * k)); det = det * (1 - .26 * np.clip(tip, 0, 1))
        elif kind == 'blouse': seam(dd - .012 * k, .25, .001, .12, on); rows(dd, s_s, (.010,), on, .10, .04)
        else: seam(dd - .022 * k, .12, .001, .06, on); rows(dd, s_s, (.0195, .0235) if kind == 'tee' else (.014,), on); h = h + on * ss(.022 * k + .0006, .022 * k - .0006, dd) * .16 * mm
        # armhole seam around the shoulder
        a, b = J['upperarm.' + sd]; dv = np.array((b - a).normalized(), np.float32); dv = dv * .55 + np.array((s * .83, 0, .10), np.float32); dv /= np.linalg.norm(dv); p0 = np.array(a, np.float32) + dv * .012 * k
        da = (P0 - p0) @ dv; on = cloth & (np.linalg.norm(P0 - p0, axis=1) < .125 * k) & (nd > .03 * k); pk = vnoise(P0, 150 / k, 93); seam(da, .34, .0012, .13, on); h = h + on * gs(da, .007 * k) * (pk - .5) * .55 * mm
        # shoulder seam
        if kind != 'fitted': on = cloth & (z > a.z - .02 * k) & (x * s > 0) & (np.abs(x) < abs(a.x) + .015 * k) & (da < 0) & (nd > .004 * k); seam(y - (a.y - .006 * k), .20, .0010, .09, on); rows(y - (a.y - .006 * k), x, (.0035,), on, .10, .03)
    # bottom hem
    if not T.get('tuck'):
        d = z - L['hem']; on = cloth & (np.abs(x) < .30 * k); seam(d - .024 * k, .10, .001, .05, on); rows(d, np.arctan2(x, y) * .15 * k, (.0215, .0255), on); h = h + on * ss(.0245 * k, .0232 * k, d) * .16 * mm
    if kind == 'tee' or kind == 'fitted':                                       # side seams
        on = cloth & (z < J['upperarm.L'][0].z - .10 * k) & (np.abs(x) < .24 * k); seam(y - (J['spine'][0].y + .004 * k), .16, .001, .07, on & (np.abs(N[:, 0]) > .6))
    # wear: soft vertical and diagonal creases smaller than the simulated folds
    cr = np.abs(vnoise(P0 * np.array((1.0, 1.0, .45), np.float32), 34 / k, 94) - .5); fine = {'tee': .8, 'polo': .6, 'fitted': .35, 'blouse': 1.2}[kind]; h = h + (ss(.16, .0, cr) * .55 + (n_a - .5) * .9) * fine * mm * .8 * cloth
    # collar (trim 1): its own edge stitching and tipping
    cm = trim == 1
    if cm.any(): det = np.where(cm, det * 1.0, det); h = np.where(cm, h * .6, h)
    h_[ix] = h; det_[ix] = det; sm_[ix] = sm + (n_a - .5) * .04

def synth_bottom(C, ix, P_, P0_, N_, UV0_, trim_, newuv_, h_, det_, sm_, tx):
    st, J, k, H, L, B = C.st, C.J, C.k, C.H, C.L, C.bot; P = P_[ix].astype(np.float32); P0 = P0_[ix].astype(np.float32); N = N_[ix]; trim = trim_[ix]; x, y, z = P0[:, 0], P0[:, 1], P0[:, 2]; ax = np.abs(x); sg = np.sign(x); mm = .001 * k; n = len(x); kind = B['kind']
    u, v = cloth_uv(ix, P_, UV0_, newuv_); u, v = u.astype(np.float32), v.astype(np.float32); main = trim == 0
    fab = {'jeans': 'denim', 'chinos': 'twill', 'skirt': 'twill'}[kind]; h, det = weave(fab, u, v, P0, tx, k); sm = np.full(n, {'jeans': .15, 'chinos': .19, 'skirt': .24}[kind], np.float32)
    ayh = J['hips'][0].y + .006 * k; th = np.arctan2(ax, -(y - ayh)); d = C.waist_z_np(np.arctan2(x, -(y - ayh))) - z; R = .150 * k; xa = np.where(th < np.pi / 2, th, np.pi - th) * R; fr = (th < np.pi / 2); kz = J['shin.L'][0].z; cz = J['thigh.L'][0].z - .045 * k
    upper = main & (z > cz - .13 * k); n_a = vnoise(P0, 30 / k, 101); n_b = vnoise(P0, 12 / k, 102); n_c = vnoise(P0, 420 / k, 103)
    def seam(dd, amp=.30, w=.0012, dark=.14, on=1.0):
        nonlocal h, det
        g = gs(dd, max(w * k, 1.1 * tx)) * on; h = h - g * amp * mm; det = det * (1 - dark * g)
    thread = .16 if kind == 'jeans' else .05
    def rows(dd, s, offs, on=1.0, amp=.22):
        nonlocal h, det
        for o in offs: q = stitch(dd - o * k, s, tx) * on; h = h + q * amp * mm; det = det * (1 + thread * q); g = gs(dd - o * k, 2.3 * max(.0008, tx)) * on; h = h - g * .12 * mm; det = det * (1 - .05 * g)
    def raised(sd, amp):
        nonlocal h
        h = h + ss(.0007, -.0007, sd) * amp * mm
    def worn(dd, w, amt, on=1.0):
        nonlocal det
        det = det * (1 + amt * gs(dd, w * k) * on * (.5 + n_c))
    wb = (.038 if kind != 'skirt' else .030) * k
    # waistband
    on = main & (d < .07 * k); raised(np.where(on, d - wb, 1), .9); seam(d - wb, .45, .0012, .22, on); rows(d, th * R, (wb / k - .003, .004), on)
    if kind == 'skirt':
        dd = z - L['skirt_z']; on = main; rows(dd, th * R * 1.4, (.026,), on, .12); seam(dd - .028 * k, .10, .001, .05, on); h = h + ss(.0265 * k, .0250 * k, dd) * .15 * mm
        # tone-on-tone print: scattered little sprigs
        c1 = cells(np.stack([u, v, np.zeros_like(u)], -1) * np.array((1, 1.0, 0), np.float32), 24, 5); c2 = cells(np.stack([u, v, np.zeros_like(u)], -1), 24, 6)
        pr = np.clip(ss(.26, .22, np.abs(c1 - .12) * 1.6) * .0 + ss(.20, .16, c1) + ss(.10, .07, np.abs(c2 - .28)) * .45, 0, 1); det = det * (1 - .10 * 1 + .42 * pr * (main & ~newuv_[ix]))
        side = main & (np.abs(th - np.pi / 2) < .5); seam((th - np.pi / 2) * R * 1.4, .2, .0012, .08, side)
    else:
        for sd, s in (('L', 1), ('R', -1)):                              # leg coordinates
            m = np.nonzero(x * s > 0)[0]; a, b, kk = (np.array(q, np.float32) for q in (J['thigh.' + sd][0], J['shin.' + sd][1], J['shin.' + sd][0])); zz = z[m]
            t = np.clip((zz - kk[2]) / (a[2] - kk[2]), 0, 1); t2 = np.clip((zz - b[2]) / (kk[2] - b[2]), 0, 1); cx = np.where(zz > kk[2], kk[0] + (a[0] - kk[0]) * t, b[0] + (kk[0] - b[0]) * t2); cy = np.where(zz > kk[2], kk[1] + (a[1] - kk[1]) * t, b[1] + (kk[1] - b[1]) * t2)
            if sd == 'L': phi = np.zeros(n, np.float32); rr = np.zeros(n, np.float32)
            phi[m] = np.arctan2((x[m] - cx) * s, -(y[m] - cy)); rr[m] = np.hypot(x[m] - cx, y[m] - cy)
        legs = main & (z < cz + .02 * k)
        sid = (phi - math.radians(94)) * rr; ins = (phi + math.radians(88)) * rr
        hipside = (th - math.radians(93)) * R; os_ = np.where(z > cz + .05 * k, hipside, sid); ons = main & (d > wb) & (np.abs(os_) < .05 * k)
        seam(os_, .40, .0013, .15, ons); worn(np.abs(os_) - .004 * k, .0025, .12 if kind == 'jeans' else 0, ons); h = h + gs(os_ + .004 * k, .003 * k) * ons * .35 * mm
        oni = legs & (np.abs(ins) < .05 * k); seam(ins, .40, .0013, .15, oni); h = h + gs(ins - .004 * k, .003 * k) * oni * .4 * mm; rows(ins, z, (.003, .007) if kind == 'jeans' else (), oni)
        cen = main & (d > wb) & (z > cz - .05 * k); seam(x, .55, .0014, .22, cen & (np.abs(x) < .02 * k)); rows(x, z, (.003, .008) if kind == 'jeans' else (.003,), cen & ~fr & (np.abs(x) < .02 * k))
        # fly
        fl = main & fr & (d > wb) & (d < .20 * k); bend = .038 * k * np.clip(1 - np.maximum(0, (d - .105 * k) / (.050 * k)) ** 2, 0, 1) ** .5; f = x - bend
        rows(f, d, (0, -.0045) if kind == 'jeans' else (0,), fl & (d < .155 * k) & (x > -.004 * k)); h = h + ss(.0007, -.0007, f) * ss(-.002 * k, .0 * k, x) * (fl & (d < .155 * k)) * .35 * mm
        # front pockets
        if kind == 'jeans':
            q = np.clip((th - math.radians(26)) / math.radians(58), 0, 1); dp = .038 * k + .072 * k * q ** 1.7; onp = main & fr & (th > math.radians(26)) & (th < math.radians(88)) & (d > wb) & (d < .16 * k); sl = 1 / np.sqrt(1 + (1.7 * .072 * k * q ** .7 / (math.radians(58) * R)) ** 2); f = (d - dp) * sl
            seam(f, .65, .0015, .26, onp); rows(f, th * R, (.004, .009), onp); h = h + ss(-.0006, .0006, f) * onp * .55 * mm; worn(f - .002 * k, .002, .16, onp)
            # yoke and back pockets
            bk = main & ~fr; yk = d - (.060 * k + .040 * k * (1 - xa / (R * np.pi / 2))); seam(yk, .45, .0013, .18, bk & (d < .13 * k)); rows(yk, xa, (.003, .0075), bk & (d < .14 * k)); h = h + ss(-.0007, .0007, yk) * (bk & (d < .18 * k)) * .20 * mm
            pc = xa - .086 * k; hw = .071 * k - .020 * (d - .115 * k); d0 = .112 * k + .06 * pc; d1 = .235 * k + .022 * k * (1 - np.abs(pc) / (.066 * k)); sd_ = np.maximum(np.maximum(np.abs(pc) - hw, d0 - d), d - d1); on = bk & (d < .30 * k)
            raised(np.where(on, sd_, 1), 1.0); seam(sd_ - .0004, .55, .0013, .26, on); rows(-sd_, xa + d, (.003, .0085), on); worn(sd_ + .0015 * k, .0022, .20, on); arc = d - (.165 * k - .020 * k * np.abs(np.sin(pc / (.066 * k) * np.pi))); rows(arc, xa, (0, .005), on & (sd_ < -.004 * k), .14)
            for tt in (16.0, 30.0): r_ = np.hypot((th - math.radians(tt + 12)) * R, d - .050 * k)                      # rivets at the pocket corners
            for (tq, dq) in ((28.5, .0435), (82, .104)):
                r_ = np.hypot((th - math.radians(tq)) * R, d - dq * k); rv = ss(.0048 * k, .0040 * k, r_) * (main & fr); h = h + rv * .8 * mm; det = det * (1 - rv) + rv * (1.9 - .7 * gs(r_, .0016 * k)); sm = sm * (1 - rv) + rv * .62
        else:
            q = np.clip((d - .036 * k) / (.150 * k), 0, 1); tp = math.radians(50) + math.radians(38) * q; onp = main & fr & (d > wb) & (d < .188 * k); f = (th - tp) * R * .86; seam(f, .60, .0015, .26, onp & (np.abs(f) < .03 * k)); rows(f, d, (-.0045,), onp); h = h + ss(-.0006, .0006, -f) * (onp & (np.abs(f) < .05 * k)) * .35 * mm
            bk = main & ~fr; pc = xa - .088 * k; sd_ = np.maximum(np.abs(pc) - .066 * k, np.abs(d - .118 * k) - .0055 * k); on = bk & (d < .22 * k); raised(np.where(on, sd_, 1), .8); seam(sd_, .5, .0012, .24, on); seam(np.where(np.abs(pc) < .064 * k, d - .118 * k, 1), .4, .001, .22, on)
            r_ = np.hypot(pc, d - .140 * k); bt = ss(.0060 * k, .0052 * k, r_) * on; h = h + bt * .8 * mm; det = det * (1 - bt) + bt * (.72 - .2 * gs(np.hypot(np.abs(pc) - .001 * k, d - .140 * k), .0008 * k)); sm = sm * (1 - bt) + bt * .5
            dart = np.where((d > wb) & (d < .115 * k), xa - .085 * k, 1); seam(dart, .25, .0011, .10, bk)
            cre = legs * gs(phi * rr, .0022 * k); h = h + cre * .75 * mm; det = det * (1 + .07 * cre); cre = legs * gs((np.abs(phi) - np.pi) * rr, .0025 * k); h = h + cre * .6 * mm; det = det * (1 + .05 * cre)
        # leg hems
        dd = z - L['pants_hem']
        if kind == 'jeans': on = main & (dd < .06 * k); rows(dd, phi * .075 * k, (.0145,), on); seam(dd - .016 * k, .30, .0012, .12, on); h = h + ss(.0165 * k, .0150 * k, dd) * on * .5 * mm; worn(dd - .001 * k, .004, .30, on); rp = np.sin((phi * .075 * k + dd * .7) / (.0055 * k) * np.pi) * gs(dd - .009 * k, .006 * k) * on; h = h + rp * .22 * mm; det = det * (1 + .10 * rp)
        else: on = main & (dd < .10 * k); h = h + ss(.0415 * k, .0395 * k, dd) * on * 1.0 * mm; seam(dd - .0405 * k, .45, .0013, .22, on); worn(dd - .0395 * k, .002, .06, on)
        if kind == 'jeans':                                                # wash: faded thighs, knees and seat, whiskers, darker seams
            fade = .30 * np.exp(-(phi / .85) ** 2) * ss(kz - .16 * k, kz + .02 * k, z) * ss(cz + .06 * k, cz - .10 * k, z) * main + .16 * np.exp(-(phi / .8) ** 2) * gs(z - kz, .07 * k) * main + .20 * ((~fr) & main) * gs(d - .19 * k, .07 * k) * gs(xa - .085 * k, .07 * k)
            det = det * (.93 + fade * (.75 + .5 * n_b))
            wq = (d - .145 * k - .30 * np.clip(ax - .03 * k, 0, .13 * k) + (n_a - .5) * .010 * k) / (.021 * k); wk = np.abs((wq % 1) - .5) * 2; wh = main & fr & (d > .12 * k) & (d < .30 * k); amt = gs(d - .205 * k, .055 * k) * ss(.02 * k, .06 * k, ax) * wh; det = det * (1 + .06 * amt * ss(.45, 1.0, wk)); h = h + amt * ss(.4, 1.0, wk) * .35 * mm
            bkk = main * gs(z - kz + .005 * k, .045 * k) * np.exp(-((np.abs(phi) - np.pi) / .9) ** 2); hq = np.abs((((z - kz) / (.018 * k) + np.abs(np.abs(phi) - np.pi) * 1.2 + (n_a - .5)) % 1) - .5) * 2; det = det * (1 + .05 * bkk * ss(.5, 1, hq)); h = h + bkk * ss(.5, 1, hq) * .35 * mm
    cr = np.abs(vnoise(P0 * np.array((1.0, 1.0, .7), np.float32), 30 / k, 104) - .5); fine = {'jeans': .9, 'chinos': .8, 'skirt': .6}[kind]; h = h + (ss(.14, .0, cr) * .6 + (n_a - .5) * 1.0) * fine * mm * .8 * main
    h_[ix] = h; det_[ix] = det; sm_[ix] = sm + (n_a - .5) * .04

def synth_shoes(C, ix, P_, P0_, N_, trim_, h_, det_, sm_, sole_, tx):
    k = C.k; P = P_[ix].astype(np.float32); q = P0_[ix].astype(np.float32); N = N_[ix]; t = trim_[ix]; u, w, z = q[:, 0], q[:, 1], q[:, 2]; aw = np.abs(w); mm = .001 * k; n = len(u); kd = C.shoe.get('kind')
    n_a, n_b, n_c = vnoise(P, 60 / k, 111), vnoise(P, 420 / k, 112), vnoise(P, max(200, 1 / (2.3 * tx)), 113); h = np.zeros(n, np.float32); det = 1 + (n_a - .5) * .10 + (n_b - .5) * .08; sm = np.full(n, .42, np.float32); Ls = .27
    sock = t == 15; up = t == 10; so = t == 11; la = t == 12; tg = t == 13; li = t == 14; be = t == 2
    def seam(d, amp=.35, wd=.0011, dark=.18, on=up):
        nonlocal h, det
        g = gs(d, max(wd, 1.1 * tx)) * on; h = h - g * amp * mm; det = det * (1 - dark * g)
    def rows(d, s, offs, on=up):
        nonlocal h, det
        for o in offs: r = stitch(d - o, s, tx, .0038) * on; h = h + r * .2 * mm; det = det * (1 + .12 * r); g = gs(d - o, 2.3 * max(.0008, tx)) * on; h = h - g * .10 * mm; det = det * (1 - .05 * g)
    uz = (u - .86) * Ls
    if kd != 'derby':
        mesh = up & (u > .62) & (u < .85); ms = np.sin(u * Ls / max(.0030, 3 * tx) * 2 * np.pi) * np.sin(w / max(.0030, 3 * tx) * 2 * np.pi); h = h + mesh * ms * .12 * mm; det = det * (1 + mesh * ms * .10)
        cap = (u - .865 + 2.2 * w * w / .05) * Ls; seam(cap, .5); rows(cap, w, (.003, .006)); h = h + ss(-.0006, .0006, cap) * up * .5 * mm
        ey = np.maximum((.40 - u), (u - .615)) * Ls; sd = np.maximum(ey, aw - .030); e2 = np.maximum(ey, np.abs(aw - .0215) - .0105); on = up & (u > .36) & (u < .64) & (aw < .045); seam(aw - .0325, .4, on=on); rows(aw, u * Ls, (.0300,), on=on); h = h + ss(.0006, -.0006, aw - .0325) * (up & (u > .40) & (u < .62)) * .5 * mm
        hc = (u - .20 + .9 * (z - .05)) * Ls; seam(hc, .45, on=up & (u < .34)); rows(hc, z, (-.003, -.006), on=up & (u < .34)); h = h + ss(.0006, -.0006, hc) * (up & (u < .34)) * .4 * mm
        for uo in (.44, .505):                                                              # side stripes
            s_ = (u - uo - (z - .035) * 1.3) * Ls; b = ss(.0050, .0044, np.abs(s_)) * up * ss(.028, .034, z) * ss(.078, .070, z) * (aw > .022); h = h + b * .45 * mm; det = det * (1 + .55 * b); seam(np.abs(s_) - .0050, .25, on=up & (aw > .022) & (z < .078))
        fx = z - .037 + .0 * u; seam(z - (.034 + .010 * ss(.7, 1.0, u)), .35, on=up)
        col = up & (u < .42); rows(z - .0, u * Ls, (), on=col)
    else:
        cap = (u - .80 + 1.2 * w * w / .05) * Ls; seam(cap, .5); rows(cap, w, (.002, .0045)); cr = (u - .70) * Ls
        for o in (-.008, 0, .007, .013): g = gs(cr - o + (n_a - .5) * .006, .0012) * up * ss(.018, .030, z); h = h - g * .45 * mm; det = det * (1 - .12 * g)
        seam(aw - .031, .4, on=up & (u > .38) & (u < .60)); rows(aw, u * Ls, (.029, .026), on=up & (u > .38) & (u < .60)); seam((u - .33 + .5 * (z - .05)) * Ls, .4); rows((u - .33 + .5 * (z - .05)) * Ls, z, (.0025,)); h = h + (n_c - .5) * .10 * mm * up; sm = np.where(up, .58 + (n_a - .5) * .10, sm)
        welt = so & (z > .0165) & (N[:, 2] > .2); rows(np.zeros(n) + 1, u, ())
    for uu, wl in zip((.425, .463, .501, .539, .577), (.0215, .0205, .0195, .018, .0165)):           # eyelets
        r = np.hypot((u - uu) * Ls, aw - wl - .004); g = ss(.0034, .0028, r) * up; h = h + g * .25 * mm - ss(.0018, .0014, r) * up * .6 * mm; det = det * (1 - .55 * ss(.0020, .0014, r) * up) * (1 + .35 * g * ss(.0014, .0020, r))
    # sole: side wall grooves, tread underneath
    if kd != 'derby':
        g = gs(z - .012, .0012) * so; h = h - g * .5 * mm; det = det * (1 - .22 * g); fine = np.sin(u * Ls / max(.0034, 3 * tx) * 2 * np.pi) * so * ss(.0135, .0150, z) * ss(.0215, .0200, z); h = h + fine * .18 * mm; det = det * (1 + fine * .06); toe = so * ss(.93, .97, u); sc = np.sin(w / .0024 * 2 * np.pi); h = h + toe * sc * .12 * mm
    bot = so & (N[:, 2] < -.5); zig = np.abs((((u * Ls + np.abs((w / .012 % 1) - .5) * .008) / .0085) % 1) - .5) * 2; h = h + bot * ss(.35, .65, zig) * .9 * mm; det = np.where(bot, det * (.72 + .2 * ss(.35, .65, zig)), det)
    dirt = so * ss(.010, .0, z) * (.4 + .9 * n_a); det = det * (1 - .30 * dirt); sm = np.where(so, .26 + (n_a - .5) * .08, sm); sole_[ix] = so.astype(np.float32)
    lr = np.sin((u * Ls * .7 + w) / max(.0022, 2.6 * tx) * 2 * np.pi); h = h + la * lr * .12 * mm; det = np.where(la, det * (1.42 + .10 * lr), det); sm = np.where(la, .16, sm); det = np.where(tg, det * 1.06, det); rows(aw - .020, u * Ls, (0,), on=tg); h = h + tg * (n_c - .5) * .1 * mm; det = np.where(li, det * .62, det); sm = np.where(li, .12, sm)
    if sock.any():
        an = np.arctan2(P[:, 0] - np.sign(P[:, 0]) * abs(C.J['shin.L'][1].x), P[:, 1] - C.J['shin.L'][1].y); rb = np.sin(an * .045 * k / max(.0030, 3 * tx) * 2 * np.pi); h = np.where(sock, rb * .16 * mm + (n_c - .5) * .05 * mm, h); det = np.where(sock, .82 + rb * .06 + (n_b - .5) * .10, det); sm = np.where(sock, .12, sm)
    if be.any():                                                                            # belt (leather, like the shoes) and its buckle
        zb = P[:, 2]; th = np.arctan2(P[:, 0], -(P[:, 1] - C.J['hips'][0].y)); zc = C.waist_z_np(th) - .0215 * k; dz = np.abs(zb - zc); bk = be & (np.abs(P[:, 0]) < .026 * k) & (N[:, 1] < -.2) & (P[:, 1] < C.belt_front + .0045 * k)
        h = h + be * (n_b - .5) * .18 * mm; g = gs(dz - .0130 * k, .0012) * be; h = h - g * .25 * mm; rows(dz - .0130 * k, th * .16, (0,), on=be); sm = np.where(be, .48 + (n_a - .5) * .08, sm); det = np.where(be, det * (1 - .12 * (dz > .0155 * k)), det)
        det = np.where(bk, 1.95, det); sm = np.where(bk, .74, sm); h = np.where(bk, 0, h)
        for o in (.052, .077, .102): r = np.hypot((th - o / .16 / k * k) * .155 * k, zb - zc); hole = ss(.0026 * k, .0020 * k, r) * be * (P[:, 0] < 0); h = h - hole * .6 * mm; det = det * (1 - .6 * hole)
    h_[ix] = h; det_[ix] = det; sm_[ix] = sm

def compose_preview(T, outfit):
    """Same maths as the in-game PeopleCompose shader (linear colours)."""
    m1, m2, m3, m4 = T['m1'], T['m2'], T['m3'], T['m4']
    lerp = lambda a, b, t: a + (b - a) * t[..., None]
    sk = np.array(outfit['skin'], np.float32)
    c = np.broadcast_to(sk, m1.shape[:2] + (3,)).copy()
    c = lerp(c, c * np.array((1.06, .80, .78), np.float32), m4[..., 1] * .7)
    c = lerp(c, np.array(outfit['lips'], np.float32), m2[..., 0])
    c = lerp(c, np.array(outfit['hair'], np.float32) * .85, m2[..., 1] * .9)
    c = lerp(c, c * .58 + np.array(outfit['hair'], np.float32) * .22, m2[..., 2] * outfit['beard'])
    c = lerp(c, np.array(outfit['shirt'], np.float32), m1[..., 0])
    c = lerp(c, np.array(outfit['pants'], np.float32), m1[..., 1])
    c = lerp(c, np.array(outfit['shoes'], np.float32), m1[..., 2])
    c = lerp(c, np.array(outfit['sole'], np.float32), m4[..., 0])
    c = lerp(c, np.array(outfit['hair'], np.float32), m1[..., 3])
    c = lerp(c, np.array((.80, .76, .72), np.float32), m3[..., 3])
    c = lerp(c, np.array(outfit['iris'], np.float32), m2[..., 3])
    c = lerp(c, np.array((.01, .01, .01), np.float32), m4[..., 2])
    c = c * (m3[..., 0:1] * 2) * (.65 + .35 * m3[..., 1:2])
    return np.concatenate([np.clip(c, 0, 1), m3[..., 2:3]], -1)

def lin(h):
    h = h.lstrip('#'); c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((v + .055) / 1.055) ** 2.4 if v > .04045 else v / 12.92 for v in c)

# ------------------------------------------------------------------ preview render
def preview_material(sc, low, albedo, normal_img_path, name):
    alb = bpy.data.images.new(name + '_alb', RES, RES, alpha=True, float_buffer=True)
    alb.pixels.foreach_set(albedo.astype(np.float32).ravel())
    nimg = bpy.data.images.load(normal_img_path); nimg.colorspace_settings.name = 'Non-Color'
    mat = bpy.data.materials.new(name + '_prev'); mat.use_nodes = True
    nt = mat.node_tree; bs = nt.nodes.get('Principled BSDF')
    ti = nt.nodes.new('ShaderNodeTexImage'); ti.image = alb
    nt.links.new(ti.outputs['Color'], bs.inputs['Base Color'])
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
    nt.links.new(ti.outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], bs.inputs['Roughness'])
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = nimg; tn.interpolation = 'Linear'
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], bs.inputs['Normal'])
    try:
        bs.inputs['Subsurface Weight'].default_value = .0
    except Exception:
        pass
    return mat

def render_preview(sc, objs, path, target, dist, elev=.1, azim=-.5, lens=60, size=(720, 900), samples=48):
    cam_d = bpy.data.cameras.new('cam'); cam_d.lens = lens
    cam = link(bpy.data.objects.new('cam', cam_d))
    d = Vector((math.cos(elev) * math.sin(azim), -math.cos(elev) * math.cos(azim), math.sin(elev)))
    cam.location = target + d * dist
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    if not bpy.data.objects.get('Sun'):
        sun = link(bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))); sun.data.energy = 3.2
        sun.rotation_euler = (math.radians(50), 0, math.radians(-35)); sun.data.angle = math.radians(2)
        fill = link(bpy.data.objects.new('Fill', bpy.data.lights.new('Fill', 'AREA'))); fill.data.energy = 120; fill.data.size = 3
        fill.location = (2.5, -3, 2.2); fill.rotation_euler = (math.radians(60), 0, math.radians(40))
    w = sc.world
    try: w.use_nodes = True
    except Exception: pass
    bg = w.node_tree.nodes.get('Background'); bg.inputs['Color'].default_value = (.42, .47, .55, 1); bg.inputs['Strength'].default_value = .9
    sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.render.resolution_x, sc.render.resolution_y = size; sc.render.film_transparent = False
    for vt in ('AgX', 'Filmic', 'Standard'):
        try: sc.view_settings.view_transform = vt; break
        except Exception: pass
    sc.render.filepath = path
    for o in sc.objects:
        if o.type == 'MESH': o.hide_render = o not in objs
    gpu_safe(sc, lambda: bpy.ops.render.render(write_still=True))
    bpy.data.objects.remove(cam)


# ------------------------------------------------------------------ main build
def body_part(c, J, k):
    """nearest_bone with two corrections: finger tips hang beside the thighs, and the chin is close to the chest."""
    for sd, sg in (('L', 1), ('R', -1)):
        W, E = J['hand.' + sd][0], J['forearm.' + sd][0]; d = (W - E).normalized()
        if c.x * sg > W.x * sg - .075 * k and (c - W).length < .27 * k and (c - W).dot(d) > -.012 * k: return 'hand.' + sd
    zn, zh = J['neck'][0].z, J['neck'][1].z
    if abs(c.x) < .115 * k and c.z > zn + .5 * (zh - zn): return 'head' if c.z > zh - .045 * k or c.y < J['neck'][1].y - .070 * k else 'neck'
    b = nearest_bone(c, J, k)[0]
    return b if not b.startswith('hand') or (c - J[b][0]).length < .27 * k else ('thigh.' + b[-1])
def add_layers(bm, p0_co):
    """Pattern space: every vertex remembers where on the bare, un-relaxed body it came from (p0) and its normal there (n0)."""
    vid = bm.verts.layers.int.get('vid') or bm.verts.layers.int.new('vid')
    p0 = bm.verts.layers.float_vector.get('p0') or bm.verts.layers.float_vector.new('p0')
    n0 = bm.verts.layers.float_vector.get('n0') or bm.verts.layers.float_vector.new('n0')
    bm.normal_update()
    for v in bm.verts: v[vid] = v.index; v[p0] = p0_co[v.index]; v[n0] = v.normal

def make_skin(C):
    """What is left of the body between and a little way under the clothes."""
    J, k, L, st = C.J, C.k, C.L, C.st; g = C.bm.copy(); gb = g.faces.layers.int.get('bb'); el = g.faces.layers.int.get('ear')
    zl = J['neck'][0].z + .45 * (J['neck'][1].z - J['neck'][0].z); sb, stt = C.top['sleeve']
    planes = {sd: plane_fn(J, sb + '.' + sd, stt) for sd in 'LR'}
    def armfn(q):
        sd = 'L' if q.x > 0 else 'R'
        if min(seg_dist(q, J['upperarm.' + sd]), seg_dist(q, J['forearm.' + sd]), seg_dist(q, J['hand.' + sd])) > .085 * k: return -1.0
        return planes[sd](q) + .045 * k
    C.skin_upper = lambda q: max(.015 * k - C.nf(q), armfn(q))
    legz = L['pants_hem'] + .05 * k if C.bot['kind'] != 'skirt' else J['thigh.L'][0].z - .06 * k
    C.skin_lower = lambda q: legz - q.z
    up_sel = lambda f: BN[f[gb]] in ('neck', 'chest', 'spine', 'hips', 'upperarm', 'forearm') and not (BN[f[gb]] == 'neck' and f.calc_center_median().z > zl)
    cut_fn(g, C.skin_upper, up_sel, 0)
    cut_fn(g, C.skin_lower, lambda f: BN[f[gb]] in ('thigh', 'shin', 'foot'), 0)
    zc = L['shoe_top'] - .024 * k
    cut_fn(g, lambda q: q.z - zc, lambda f: BN[f[gb]] in ('shin', 'foot'), 0)
    ears = [Vector((math.copysign(C.HF['hw'] - .012 * k, e.x), e.y, e.z + .006 * k)) for e in C.HF['ears']]
    def hidden(f):
        c = f.calc_center_median()
        if BN[f[gb]] in ('foot', 'shin') and f.calc_center_median().z < L['shoe_top'] + .03 * k:
            sd = 'L' if c.x > 0 else 'R'; F = C.frames[sd]; u = (c - F['H0']).dot(F['fwd']) / F['Ls']
            if u > .52: return True
        if c.z > C.HF['ze'] and not f[el] and all(v.co.z - hairline(v.co, C.HF, st['hair']) > .034 * k for v in f.verts) and min((c - e).length for e in ears) > .056 * k: return True
        return False
    dead = [f for f in g.faces if hidden(f)]; bmesh.ops.delete(g, geom=dead, context='FACES')
    nl = [f.index for f in g.faces]; limb = g.verts.layers.float.new('limb')
    for v in g.verts: v[limb] = 1.0 if v.link_faces and all(BN[f[gb]] in ('forearm', 'upperarm', 'shin', 'thigh', 'foot') for f in v.link_faces) else 0.0
    ob = bm_to_skinned(g, 'Skin', C.body); simple_attrs(ob, SKIN, 0)
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons); tgt = C.skin_tris
    if n > tgt:                                                             # arms and legs give up triangles first, face and hands keep theirs
        a = np.empty(len(ob.data.vertices), np.float32); ob.data.attributes['limb'].data.foreach_get('value', a); vg = ob.vertex_groups.new(name='_limb'); vg.add([int(i) for i in np.nonzero(a > .5)[0]], 1.0, 'REPLACE')
        dm = ob.modifiers.new('Dec', 'DECIMATE'); dm.ratio = tgt / n; dm.vertex_group = '_limb'; dm.vertex_group_factor = 8.0; dm.use_collapse_triangulate = True; apply_mods(ob); ob.vertex_groups.remove(ob.vertex_groups['_limb'])
    if C.bot['kind'] != 'skirt':                                             # socks between shoe and trouser leg
        at = ob.data.attributes['reg']; tr = ob.data.attributes.new('trim', 'INT', 'FACE'); bbs = ob.data.attributes['bb']
        for p in ob.data.polygons:
            if p.center.z < L['pants_z'] + .05 * k and BN[bbs.data[p.index].value] in ('shin', 'foot'): at.data[p.index].value = SHOES; tr.data[p.index].value = 15
    log('skin tris', n, '->', sum(len(p.vertices) - 2 for p in ob.data.polygons))
    return ob

def hi_skin(C, high, hface):
    """The part of the level-3 sculpt that the skin bake needs."""
    J, k = C.J, C.k; zl = J['neck'][0].z + .45 * (J['neck'][1].z - J['neck'][0].z); keep = np.zeros(len(C.fcen), bool)
    for i, c in enumerate(C.fcen):
        b = C.fbase[i]; q = Vector(c)
        if b == 'head' or (b == 'neck' and q.z > zl - .01 * k): keep[i] = True
        elif b in ('thigh', 'shin', 'foot'): keep[i] = C.skin_lower(q) > -.03 * k and q.z > C.L['shoe_top'] - .06 * k
        else: keep[i] = C.skin_upper(q) > -.03 * k
    me = high.data; nl = len(me.loops); vi = np.empty(nl, np.int32); me.loops.foreach_get('vertex_index', vi); vi = vi.reshape(-1, 4)[keep[hface]]
    used, inv = np.unique(vi, return_inverse=True); co = mesh_co(me)[used]
    m2 = bpy.data.meshes.new('hi_skin'); m2.from_pydata(co.tolist(), [], inv.reshape(-1, 4).tolist()) if False else None
    m2.vertices.add(len(co)); m2.vertices.foreach_set('co', co.astype(np.float32).ravel()); nf = len(vi)
    m2.loops.add(nf * 4); m2.loops.foreach_set('vertex_index', inv.astype(np.int32).ravel()); m2.polygons.add(nf); m2.polygons.foreach_set('loop_start', np.arange(0, nf * 4, 4, dtype=np.int32))
    m2.polygons.foreach_set('use_smooth', np.ones(nf, bool)); m2.update(calc_edges=True); m2.validate()
    ob = link(bpy.data.objects.new('hi_skin', m2)); log('skin sculpt', nf, 'faces'); return ob

def pack_uvs(C, low):
    me = low.data; n = len(me.polygons); orig = mesh_co(me); k, HF, J = C.k, C.HF, C.J
    def geti(nm): a = np.zeros(n, np.int32); me.attributes[nm].data.foreach_get('value', a); return a
    regs, nu, trim = geti('reg'), geti('newuv'), geti('trim')
    # texel density: the head counts more, the eyes much more, hands a little more, hidden rims less (done by scaling the mesh)
    sc_co = orig.copy(); fv = [list(p.vertices) for p in me.polygons]; vr = np.full(len(orig), -1)
    for i, f in enumerate(fv): vr[f] = regs[i]
    headv = (orig[:, 2] > J['neck'][0].z + .03 * k) & ((vr == SKIN) | (vr == HAIR)); hc = np.array((0, HF['yhc'], HF['ze']))
    skin_head = headv & (vr == SKIN); sc_co[skin_head] = hc + (orig[skin_head] - hc) * 2.9
    cap_v = headv & (vr == HAIR); sc_co[cap_v] = hc + (orig[cap_v] - hc) * 1.25
    for sd in 'LR':
        m = (vr == SKIN) & (np.linalg.norm(orig - np.array(J['hand.' + sd][0]), axis=1) < .24 * k) & (orig[:, 2] < J['hand.' + sd][0].z + .01 * k); c = np.array(J['hand.' + sd][0]); sc_co[m] = c + (orig[m] - c) * 1.25
    for (c, r) in C.eyes: m = vr == EYE; m &= np.linalg.norm(orig - np.array(c), axis=1) < r * 1.6; sc_co[m] = np.array(c) + (orig[m] - np.array(c)) * 5.2
    shoe = vr == SHOES; sc_co[shoe] = orig[shoe] * 1.05
    me.vertices.foreach_set('co', sc_co.ravel())
    select_only([low], low); me.uv_layers.active = me.uv_layers['UVMap']
    sel = np.zeros(n, bool)
    def edit_sel(mask):
        bpy.ops.object.mode_set(mode='OBJECT'); me.polygons.foreach_set('select', mask)
        me.vertices.foreach_set('select', np.zeros(len(me.vertices), bool)); me.edges.foreach_set('select', np.zeros(len(me.edges), bool))
        bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='FACE')
    edit_sel(nu > 0)
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=.002, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    edit_sel(np.ones(n, bool)); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale(scale_uv=False, shear=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    # rims and the hair base need fewer texels, shoes a little more
    lt = np.empty(n, np.int32); me.polygons.foreach_get('loop_total', lt); wl = np.ones(n, np.float32); wl[(nu > 0) & ((regs == SHIRT) | (regs == PANTS)) & (trim == 0)] = .40; wl[regs == HAIR] = .80; uvs = np.empty(len(me.loops) * 2, np.float32); ul = me.uv_layers['UVMap'].data; ul.foreach_get('uv', uvs); uvs = uvs.reshape(-1, 2) * np.repeat(wl, lt)[:, None]; ul.foreach_set('uv', uvs.ravel()); me.update()
    edit_sel(np.ones(n, bool)); bpy.ops.uv.select_all(action='SELECT')
    try: bpy.ops.uv.pack_islands(udim_source='CLOSEST_UDIM', rotate=True, rotate_method='ANY', scale=True, merge_overlap=False, margin_method='FRACTION', margin=.0016, shape_method='AABB' if FAST else 'CONCAVE')
    except TypeError: bpy.ops.uv.pack_islands(rotate=True, scale=True, margin=.002)
    bpy.ops.object.mode_set(mode='OBJECT')
    me.vertices.foreach_set('co', orig.ravel()); me.update()
    uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers['UVMap'].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2); log('uv range', uv.min(0).round(3), uv.max(0).round(3))
    return uv

def lod_mesh(C, low, name, tris, strip):
    """Far LODs: no inner rims, laces' undersides or lashes, then collapse."""
    ob = link(bpy.data.objects.new(name, low.data.copy()))
    for g in low.vertex_groups: ob.vertex_groups.new(name=g.name)
    bm = bmesh.new(); bm.from_mesh(ob.data); ls = bm.faces.layers.int.get('lodskip'); tr = bm.faces.layers.int.get('trim')
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[ls] >= 1 or (strip and f[tr] in (12, 13, 14))], context='FACES'); bm.to_mesh(ob.data); bm.free()
    for it in range(3):
        n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        if n <= tris: break
        dm = ob.modifiers.new('Dec', 'DECIMATE'); dm.ratio = tris / n * (.985 if it else 1.0); dm.use_collapse_triangulate = True; apply_mods(ob)
    return ob

def skin_parts_join(C, parts):
    for o in parts:
        me = o.data
        if not me.uv_layers: me.uv_layers.new(name='UVMap')
        if 'UVMap' not in me.uv_layers: me.uv_layers[0].name = 'UVMap'
        if 'UV0' not in me.uv_layers:
            a = np.empty(len(me.loops) * 2, np.float32); me.uv_layers['UVMap'].data.foreach_get('uv', a)
            me.uv_layers.new(name='UV0').data.foreach_set('uv', a)
        for nm in ('reg', 'newuv', 'lodskip', 'trim', 'ear', 'part'):
            if nm not in me.attributes: mesh_attr_int(o, nm, 0)
        for a in list(me.attributes):
            if a.name in ('n0', 'vid', 'hem', 'bb', 'limb', 'decw', 'hairsel', '.sculpt_mask', '.sculpt_face_set', 'sharp_face'):
                try: me.attributes.remove(a)
                except Exception: pass
        for i in range(len(me.materials)): pass
        me.materials.clear()
    for i, o in enumerate(parts): mesh_attr_int(o, 'part', i)
    select_only(parts, parts[0]); bpy.ops.object.join()
    return parts[0]

HOOK = None                      # development hook: called with the context after baking
def ctx_fns(C):
    J, k, L = C.J, C.k, C.L; waist = L['waist']
    C.nf = neck_fn(C.st, J, k, C.neck_r)
    C.waist_z = lambda t: waist + (.014 * max(0.0, -math.cos(t)) - .006 * max(0.0, math.cos(t))) * k
    C.waist_z_np = lambda t: waist + (.014 * np.maximum(0, -np.cos(t)) - .006 * np.maximum(0, np.cos(t))) * k
    C.waist_fn = lambda q: C.waist_z(math.atan2(q.x, -(q.y - J['hips'][0].y))) - q.z

def prepare(name, st):
    """Body, face, skeleton, weights: everything before the clothes."""
    sc = reset(); st = dict(st); HAND_FRAMES.clear(); HAND_INFO.clear(); globals()['GAZE'] = math.radians(6.0 if st['female'] else 7.0)      # iris centred between the lids
    C = Ctx(); C.sc, C.name, C.st, C.top, C.bot, C.shoe = sc, name, st, st['top'], st['bottom'], st['shoe']; C.skin_tris = 11600
    body, high, leg, eyes, (z0, z1), hface = load_base(st['female'])
    # normalise: feet on the ground, target height
    S = st['height'] / (z1 - z0); M = Matrix.Scale(S, 4) @ Matrix.Translation((0, 0, -z0)); bodies = (body, high, leg)
    for o in bodies: o.data.transform(M)
    for e in eyes: e[0] = M @ e[0]; e[1] *= S
    H = st['height']; k = H / 1.75; C.H, C.k, C.eyes = H, k, eyes
    J, arm_info = find_joints(mesh_co(leg.data), H, eyes)
    T = Matrix.Translation((0, -(J['thigh.L'][0].y + J['thigh.R'][0].y) / 2, 0))
    for o in bodies: o.data.transform(T)
    for e in eyes: e[0] = T @ e[0]
    J, arm_info = find_joints(mesh_co(leg.data), H, eyes); C.J = J
    HF = head_frame(mesh_co(body.data), J, eyes, k); FL = face_landmarks(mesh_co(high.data), eyes, HF, k)
    fit_lids([body, high], eyes, k); close_lips([body, high], high, FL, k); morph_face([body, high], st.get('face'), FL, HF, eyes, k)
    p0_body = mesh_co(body.data)
    relax_hands([leg, body, high], J, arm_info, k)
    # shoes are measured on the bare feet, then everything is lifted by the sole's thickness
    lift = .02 * k; C.frames = foot_frames(mesh_co(body.data), J, k)
    LT = Matrix.Translation((0, 0, lift))
    for o in bodies: o.data.transform(LT)
    p0_body[:, 2] += lift
    for n in J: J[n] = (LT @ J[n][0], LT @ J[n][1])
    for e in eyes: e[0] = LT @ e[0]
    for sd_ in HAND_FRAMES: HAND_FRAMES[sd_] = (HAND_FRAMES[sd_][0] + Vector((0, 0, lift)),) + HAND_FRAMES[sd_][1:]
    for sd_ in HAND_INFO:
        for q in ('K2', 'Ttip'): HAND_INFO[sd_][q] = HAND_INFO[sd_][q] + np.array((0, 0, lift))
    C.hand = HAND_INFO; co = mesh_co(body.data)
    ml = FL.get('mouth_line'); HF = head_frame(co, J, eyes, k); FL = face_landmarks(mesh_co(high.data), eyes, HF, k); C.HF, C.FL = HF, FL; C.mouth_line = (ml[0], ml[1] + lift)
    log(name, 'scale %.3f' % S, 'landmarks', {kk: round(float(v), 4) for kk, v in FL.items()})
    C.neck_r = min(measure_neck(co, J, k), (.072 if not st['female'] else .060) * k); C.nf = neck_fn(st, J, k, C.neck_r); log('neck radius %.3f' % C.neck_r)
    ank = J['shin.L'][1].z; waist = C.bot['waist'] * H + lift
    L = dict(H=H, waist=waist, hem=(C.top['hem'] * H + lift) if not C.top.get('tuck') else waist - .020 * k, pants_z=ank + .024 * k, shoe_top=ank - .008 * k, pants_hem=ank + .024 * k); C.L = L
    ctx_fns(C)
    # ---- rig and weights on the bare body
    arm = build_armature(J); C.arm = arm; skin_weights(body, arm, J, k)
    for m in list(body.modifiers): body.modifiers.remove(m)
    body.parent = None; clean_weights(body, J, k); C.body = body
    bm = bmesh.new(); bm.from_mesh(body.data); add_layers(bm, p0_body); C.bm = bm
    bb = bm.faces.layers.int.new('bb'); ear = bm.faces.layers.int.new('ear')
    for f in bm.faces: f[bb] = BONE_ORDER.index(body_part(f.calc_center_median(), J, k))
    ef = ear_faces(bm, HF, k)
    for f in ef: f[ear] = 1
    C.N0 = np.array([v.normal[:] for v in bm.verts]); C.vbase = [body_part(v.co, J, k).split('.')[0] for v in bm.verts]
    C.fcen = np.array([f.calc_center_median()[:] for f in bm.faces]); C.fbase = [BN[f[bb]] for f in bm.faces]
    C.body_bvh = BVHTree.FromBMesh(bm); log('body prepared, ear faces', len(ef), 'bones', {b: C.fbase.count(b) for b in set(C.fbase)})
    C.high, C.leg, C.hface, C.lift = high, leg, hface, lift
    return C

def build(name, st):
    t0 = time.time(); C = prepare(name, st); sc, J, k, H, L, HF, eyes, body, arm, bm, high, leg, hface, lift = C.sc, C.J, C.k, C.H, C.L, C.HF, C.eyes, C.body, C.arm, C.bm, C.high, C.leg, C.hface, C.lift; st = C.st
    # ---- garments
    sbm = build_shoes(C.frames, lift, L['shoe_top'], C.shoe, k); shoes = bm_to_obj(sbm, 'Shoes'); simple_attrs(shoes, SHOES, 1)
    cb = bmesh.new(); cb.from_mesh(shoes.data); tr_ = cb.faces.layers.int.get('trim'); bmesh.ops.delete(cb, geom=[f for f in cb.faces if f[tr_] in (12, 13)], context='FACES'); C.shoe_cols = [bm_to_obj(cb, 'ShoeCol')]
    parts, hi_sets = [], []
    extra = []
    if C.bot['kind'] == 'skirt': pants, shorts = make_skirt(C); extra.append(shorts); simple_attrs(shorts, PANTS, 0); mesh_attr_int(shorts, 'trim', 1)
    else: pants = make_trousers(C)
    shirt = make_top(C)
    straighten_hems(pants, k, C.bot['kind'] == 'skirt'); straighten_hems(shirt, k)
    hp, hs = pants, shirt; hp.name, hs.name = 'hi_pants', 'hi_shirt'
    def low_of(hi, nm, tris, depth, thick):
        ob = link(hi.copy()); ob.data = hi.data.copy(); ob.name = nm; garment_decimate(ob, tris); add_hems(ob, depth, thick); add_hems(hi, depth, thick); return ob
    for o in C.shoe_cols: bpy.data.objects.remove(o)
    pants = low_of(hp, 'Pants', C.bot.get('tris', 3600), .016 * k, .0020 * k)
    shirt = low_of(hs, 'Shirt', C.top.get('tris', 4000), .018 * k, .0018 * k)
    simple_attrs(pants, PANTS, 0); simple_attrs(shirt, SHIRT, 0); soften_shirt_weights(shirt, J, k, L)
    if C.bot['kind'] != 'skirt':                                             # the hem follows the shin, not the foot
        W = weight_matrix(pants); gi = {g.name: g.index for g in pants.vertex_groups}; z = mesh_co(pants.data)[:, 2]; t = np.asarray(sstep(L['pants_z'] + .05 * k, L['pants_z'] - .01 * k, z))
        for sd in 'LR': mv = W[:, gi['foot.' + sd]] * t; W[:, gi['foot.' + sd]] -= mv; W[:, gi['shin.' + sd]] += mv
        t = np.asarray(sstep(L['waist'] - .11 * k, L['waist'] - .03 * k, z))          # the waistband is rigid with the pelvis, like the belt and the tucked shirt
        for n_ in ('thigh.L', 'thigh.R'): mv = W[:, gi[n_]] * t; W[:, gi[n_]] -= mv; W[:, gi['hips']] += mv
        set_weight_matrix(pants, W)
    if C.bot['kind'] != 'skirt' or C.top.get('tuck'): match_weights(shirt, pants, L['waist'] - .005 * k, L['waist'] + (.055 if not C.top.get('tuck') else .045) * k, *((1.0, 0) if C.top.get('tuck') else (.6, 8)))
    if C.top['kind'] == 'polo': extra.append(make_collar(C, shirt))
    C.belt_front = 0.0
    if C.top.get('tuck') and C.bot['kind'] != 'skirt':
        be = make_belt(C, pants); C.belt_front = min(v.co.y for v in be[0].data.vertices); extra += be
    skin = make_skin(C); cap = build_cap(C); extra.append(mouth_plug(C, high))
    eyes_ob = bm_to_obj(eye_mesh(eyes, k), 'Eyes'); simple_attrs(eyes_ob, EYE, 0); eyes_ob.vertex_groups.new(name='head').add(list(range(len(eyes_ob.data.vertices))), 1.0, 'REPLACE')
    lashes, C.lids = build_lashes(eyes, C.body_bvh, st['female'], k); lashes.vertex_groups.new(name='head').add(list(range(len(lashes.data.vertices))), 1.0, 'REPLACE')
    # shoes follow their own foot (the foot under them is gone), easing into the shin at the collar
    sg = {}
    for v in shoes.data.vertices:
        sd = 'L' if v.co.x > 0 else 'R'; a = J['shin.' + sd][1].z
        ws = float(sstep(a - .012 * k, a + .040 * k, v.co.z)) * .55
        for bn, w in (('foot.' + sd, 1 - ws), ('shin.' + sd, ws)):
            if w <= 1e-4: continue
            if bn not in sg: sg[bn] = shoes.vertex_groups.get(bn) or shoes.vertex_groups.new(name=bn)
            sg[bn].add([v.index], w, 'REPLACE')
    # ---- hair
    sh_me, bd_me = hs.data, body.data; off = len(bd_me.vertices)
    C.hair_col = BVHTree.FromPolygons([v.co for v in bd_me.vertices] + [v.co for v in sh_me.vertices], [tuple(p.vertices) for p in bd_me.polygons] + [tuple(i + off for i in p.vertices) for p in sh_me.polygons])
    cards = [build_hair_cards(C, cap, 1.0, 7), build_hair_cards(C, cap, .5, 7)]; cards[0].name, cards[1].name = 'HairCards', 'HairCards_L1'
    log('hair cards', [sum(len(p.vertices) - 2 for p in c.data.polygons) for c in cards])
    # ---- accessories
    wear = [(o.data, 0) for o in (pants, shirt, skin)]; vs, ps = [], []
    for me, _ in wear: o_ = len(vs); vs += [v.co.copy() for v in me.vertices]; ps += [tuple(i + o_ for i in p.vertices) for p in me.polygons]
    accs = []; hmat = bpy.data.materials.new('HairCards')
    for an, (abm, bone) in build_accessories(J, HF, eyes, bm, None, k, H, BVHTree.FromPolygons(vs, ps)).items():
        ao = bm_to_obj(abm, an); ao['bone'] = bone; ao.data.materials.append(bpy.data.materials.new(an)); accs.append(ao)
    for c in cards: c.data.materials.append(hmat)
    # ---- one skinned mesh
    parts = [skin, shirt, pants, cap, eyes_ob, shoes] + extra
    log('parts', {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts + [lashes]})
    low = skin_parts_join(C, parts); low.name = 'Human'
    uv = pack_uvs(C, low); region_attrs(low)
    part = np.zeros(len(low.data.polygons), np.int32); low.data.attributes['part'].data.foreach_get('value', part)
    # ---- bake
    hs_ob = hi_skin(C, high, hface); bpy.data.objects.remove(high); cycles_setup(sc)
    for o in accs + cards + [lashes, body, leg]: o.hide_render = True           # or their shadow ends up baked into shirts and faces
    arm.data.pose_position = 'REST'
    hi_sets = [(part == 0, [hs_ob], .003 * k), (part == 1, [hs], .010 * k), (part == 2, [hp], .010 * k)]
    maps, bmat = bake_maps(sc, low, hi_sets)
    for o in accs + cards + [lashes]: o.hide_render = False
    if HOOK: HOOK(C, maps, part, uv)
    T = synth_textures(maps, C); log('textures synthesised', {q: int((~np.isfinite(a)).sum()) for q, a in T.items() if (~np.isfinite(a)).any()})
    for key, arr in T.items(): save_png(arr, os.path.join(TEX, f'{name}_{key}.png'))
    # lashes borrow a patch of the hair cap's texture, so they need no texels of their own
    li = np.nonzero(part == 3)[0]; me = low.data
    pf = [me.polygons[i] for i in li]; best = max(pf, key=lambda p: p.center.z); luv = uv[best.loop_start:best.loop_start + best.loop_total].mean(0)
    lu = lashes.data.uv_layers['UVMap'].data
    for p in lashes.data.polygons:
        for j, l in enumerate(p.loop_indices): lu[l].uv = (luv[0] + .0006 * (j % 2), luv[1] + .0006 * (j // 2))
    for o in (lashes,):
        for nm in ('ear', 'part'): mesh_attr_int(o, nm, 9 if nm == 'part' else 0)
        a = np.empty(len(o.data.loops) * 2, np.float32); o.data.uv_layers['UVMap'].data.foreach_get('uv', a); o.data.uv_layers.new(name='UV0').data.foreach_set('uv', a); o.data.materials.clear()
    select_only([low, lashes], low); bpy.ops.object.join()
    select_only([low], low)
    for op, kw in ((bpy.ops.object.vertex_group_limit_total, dict(group_select_mode='ALL', limit=4)), (bpy.ops.object.vertex_group_normalize_all, dict(group_select_mode='ALL', lock_active=False))):
        try: op(**kw)
        except Exception as e: log('weights', e)
    low.parent = arm; am = low.modifiers.new('Armature', 'ARMATURE'); am.object = arm
    for c in cards + accs:
        if c.name == 'Acc_Vest': transfer_weights(c, low)
        else: g = c.vertex_groups.new(name=c.get('bone', 'head')); g.add(list(range(len(c.data.vertices))), 1.0, 'REPLACE')
        c.parent = arm; am_ = c.modifiers.new('Armature', 'ARMATURE'); am_.object = arm
    # ---- LODs
    lods = [low]
    for li_, tris in ((1, 6800), (2, 1550)):
        ob = lod_mesh(C, low, f'Human_L{li_}', tris, li_ == 2); ob.parent = arm; am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = arm; lods.append(ob)
    for o in lods:
        o.data.materials.clear(); o.data.materials.append(bmat)
        for nm_ in ('regA', 'regB', 'regC'):
            a = o.data.color_attributes.get(nm_)
            if a: o.data.color_attributes.remove(a)
        for nm_ in ('p0', 'reg', 'newuv', 'lodskip', 'trim', 'ear', 'part'):
            a = o.data.attributes.get(nm_)
            if a: o.data.attributes.remove(a)
        u0 = o.data.uv_layers.get('UV0')
        if u0: o.data.uv_layers.remove(u0)
    log('tris', [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in lods])
    # ---- animation + export
    arm.data.pose_position = 'POSE'
    ang = J['upperarm.L'][1] - J['upperarm.L'][0]; A = max(0.0, math.atan2(abs(ang.x), -ang.z) - .1)
    acts = keyframes(arm, A, k, J, name)
    for o in (hs_ob, hs, hp, body, leg): bpy.data.objects.remove(o)
    for o in sc.objects: o.select_set(False)
    objs = [arm] + lods + cards + accs
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT, f'{name}.fbx')
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'ARMATURE'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
        primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
        bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0, path_mode='AUTO', embed_textures=False)
    # native speeds of the walk and run clips, so the game can play them at the rate that keeps the feet planted
    import json
    gp = os.path.join(TEX, 'gait.json'); gd = json.load(open(gp)) if os.path.exists(gp) else {}
    gd[name] = dict(walk=round(GAIT['Walk'], 4), run=round(GAIT['Run'], 4), **{q: v for q, v in MOCAP_INFO.items() if q not in ('walk', 'run')}); json.dump(gd, open(gp, 'w'), indent=1, sort_keys=True)
    log('native speeds', gd[name])
    log('exported', os.path.basename(path), os.path.getsize(path), 'bytes', 'A=%.2f' % A, 'hip height %.3f' % J['hips'][0].z)
    previews(C, sc, name, T, low, lods, cards, accs, acts, arm, A)
    log('DONE', name, '%.1fs' % (time.time() - t0))

LOOKS = {'human_m': dict(skin='c08a68', shirt='cfcac0', pants='2b3a55', shoes='d0ccc4', hair='2a1a12', iris='5a3a22', beard=.45), 'human_m2': dict(skin='875434', shirt='3d6f9e', pants='b59f78', shoes='4a2e1e', hair='14100e', iris='3b2314', beard=.35),
         'human_f': dict(skin='dba687', shirt='9b2f35', pants='31415e', shoes='d8d4cc', hair='4a2c1c', iris='4f6a3a', beard=0), 'human_f2': dict(skin='a66f4c', shirt='e6ddcd', pants='2f5d57', shoes='e0dcd4', hair='1d1210', iris='4a2c1a', beard=0)}
def preview_setup(C, sc, name, T, meshes, cards):
    q = LOOKS[name]; sk = lin(q['skin']); lp = lin('a0474d')
    outfit = dict(skin=sk, shirt=lin(q['shirt']), pants=lin(q['pants']), shoes=lin(q['shoes']), sole=lin('d2cfc8') if C.shoe.get('kind') != 'derby' else lin('1a1a1a'), hair=lin(q['hair']), lips=tuple(a + (b - a) * .45 for a, b in zip(sk, lp)), iris=lin(q['iris']), beard=q['beard'])
    pm = preview_material(sc, meshes[0], compose_preview(T, outfit), os.path.join(TEX, f'{name}_n.png'), name)
    for o in meshes: o.data.materials.clear(); o.data.materials.append(pm)
    hm = bpy.data.materials.new('hair_prev'); hm.use_nodes = True; hnt = hm.node_tree; hbs = hnt.nodes.get('Principled BSDF')
    htx = hnt.nodes.new('ShaderNodeTexImage'); htx.image = bpy.data.images.load(os.path.join(TEX, 'hair_strands.png'))
    mul = hnt.nodes.new('ShaderNodeMixRGB'); mul.blend_type = 'MULTIPLY'; mul.inputs[0].default_value = 1.0; mul.inputs[2].default_value = (*[a * .94 + .06 for a in outfit['hair']], 1)
    cut = hnt.nodes.new('ShaderNodeMath'); cut.operation = 'GREATER_THAN'; cut.inputs[1].default_value = .42
    hnt.links.new(htx.outputs['Color'], mul.inputs[1]); hnt.links.new(mul.outputs[0], hbs.inputs['Base Color']); hnt.links.new(htx.outputs['Alpha'], cut.inputs[0]); hnt.links.new(cut.outputs[0], hbs.inputs['Alpha']); hbs.inputs['Roughness'].default_value = .5
    for c in cards: c.data.materials.clear(); c.data.materials.append(hm)

def rest_views(C):
    """name -> (target, distance, keyword arguments) of the standard close-ups, in the rest pose."""
    J, k, H, HF = C.J, C.k, C.H, C.HF; hc = Vector((0, HF['yhc'], HF['ze'] - .02 * k)); e = C.eyes[0][0]; hd = J['hand.L'][0].lerp(J['hand.L'][1], .75); nk = J['neck'][0]; ft = J['foot.L'][0]
    return dict(face=(hc, .62, dict(elev=.04, azim=-.42, lens=85, size=(900, 900), samples=64)), front=(hc + Vector((0, -.03 * k, 0)), .42, dict(elev=.02, azim=0.0, lens=85, size=(900, 900), samples=64)),
                profile=(hc, .66, dict(elev=.05, azim=-1.5, lens=85, size=(720, 720), samples=32)), head_back=(hc, .70, dict(elev=.35, azim=2.5, lens=85, size=(720, 720), samples=32)), head_top=(hc + Vector((0, 0, .06 * k)), .66, dict(elev=1.1, azim=-.3, lens=85, size=(720, 720), samples=24)),
                eye=(Vector((e.x, e.y - .01, e.z)), .17, dict(elev=.05, azim=.25, lens=85, size=(900, 600), samples=48)), mouth=(Vector((0, C.FL['ym'], C.FL['zm'] + .012)), .20, dict(elev=.0, azim=-.3, lens=85, size=(900, 600), samples=48)),
                hand=(hd, .46, dict(elev=.15, azim=-.9, lens=85, size=(640, 640), samples=24)), hand2=(hd, .46, dict(elev=.15, azim=1.9, lens=85, size=(640, 640), samples=24)),
                neck=(Vector((nk.x + .05, nk.y - .02, nk.z - .06)), .95, dict(elev=.25, azim=-.5, lens=70, size=(800, 640), samples=32)), waist=(Vector((0, 0, C.L['waist'] - .06)), 1.2, dict(elev=.06, azim=-.35, lens=70, size=(800, 700), samples=32)),
                seat=(Vector((0, 0, C.L['waist'] - .10)), 1.2, dict(elev=.06, azim=2.75, lens=70, size=(800, 700), samples=32)), shoe=(Vector((ft.x * .4, ft.y - .05, .07)), .85, dict(elev=.28, azim=-.75, lens=75, size=(800, 560), samples=32)),
                sleeve=(J['upperarm.L'][0].lerp(J['forearm.L'][0], .45), .75, dict(elev=.05, azim=.5, lens=75, size=(720, 720), samples=24)), sleeveb=(J['upperarm.R'][0].lerp(J['forearm.R'][0], .45), .75, dict(elev=.0, azim=2.6, lens=75, size=(720, 720), samples=24)), legs=(Vector((0, 0, .34)), 1.6, dict(elev=.06, azim=-.5, lens=70, size=(640, 720), samples=24)), body=(Vector((0, 0, H * .52)), H * 2.1, dict(elev=.06, azim=-.45, size=(640, 900), samples=32)), bodyb=(Vector((0, 0, H * .52)), H * 2.1, dict(elev=.06, azim=2.6, size=(640, 900), samples=32)))

def previews_rest(C, sc, name, T, low, cards, accs, views):
    preview_setup(C, sc, name, T, [low], cards); V = rest_views(C)
    for v in views:
        if v in V: render_preview(sc, [low] + ([] if name == 'human_m2' else [cards[0]]), os.path.join(PREV, f'{name}_{v}.png'), V[v][0], V[v][1], **V[v][2])

def previews(C, sc, name, T, low, lods, cards, accs, acts, arm, A):
    """PEOPLE_PREVIEWS: lite (default, one small check render), full, none, or a comma list of rest_views names."""
    mode = os.environ.get('PEOPLE_PREVIEWS', 'lite')
    if mode == 'none': return
    st, J, k, H, HF = C.st, C.J, C.k, C.H, C.HF
    preview_setup(C, sc, name, T, lods, cards)
    for o in lods[1:]: o.hide_render = True
    cards[1].hide_render = True
    for a_ in accs: a_.hide_render = True
    show = [low] + ([] if name == 'human_m2' else [cards[0]])                # the game shows human_m2 without cards
    def R_(nm, tgt, dist, **kw): render_preview(sc, kw.pop('objs', show), os.path.join(PREV, f'{name}_{nm}.png'), tgt, dist, **kw)
    if mode != 'full':
        if mode == 'lite': arm.animation_data.action = acts[1]; sc.frame_set(10); R_('check', Vector((0, -.05, H * .52)), H * 1.9, elev=.07, azim=-.5, size=(420, 560), samples=16); arm.data.pose_position = 'REST'; q = rest_views(C); [R_('check_' + nm, q[nm][0], q[nm][1], **dict(q[nm][2], size=(420, 420), samples=16)) for nm in ('face', 'hand', 'sleeve')]
        else:
            arm.data.pose_position = 'REST'
            for nm in mode.split(','):
                if nm in rest_views(C): tgt, dist, kw = rest_views(C)[nm]; R_(nm, tgt, dist, **dict(kw, samples=16))
        return
    arm.data.pose_position = 'REST'
    for nm, (tgt, dist, kw) in rest_views(C).items(): R_(nm, tgt, dist, **kw)
    arm.data.pose_position = 'POSE'
    arm.animation_data.action = acts[1]; sc.frame_set(10); R_('walk', Vector((0, 0, H * .52)), H * 2.3, elev=.08, azim=-.55)
    arm.animation_data.action = acts[0]; sc.frame_set(0); R_('back', Vector((0, 0, H * .52)), H * 2.3, elev=.1, azim=2.6)
    for nm_, azi, z_ in (('helmet', -.6, .92), ('vest', -.5, .78)):
        sh_ = [o for o in accs if o.name in ('Acc_Helmet', 'Acc_Vest')]
        for o in sh_: o.data.materials.clear(); mm_ = bpy.data.materials.new('acc'); mm_.use_nodes = True; mm_.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.05, .06, .035, 1); o.data.materials.append(mm_)
        R_(nm_, Vector((0, 0, H * z_)), 1.5, objs=[low] + sh_, elev=.1, azim=azi, lens=60, size=(520, 520), samples=16)
    poses(C, sc, name, low, show, arm, acts, A, R_)
    for i, o in enumerate(lods[1:]): R_(f'lod{i + 1}', Vector((0, 0, H * .52)), H * 2.3, objs=[o], elev=.08, azim=-.55, size=(480, 600), samples=12)

def poses(C, sc, name, low, show, arm, acts, A, R_):
    """Deformation check: sitting, crouching, aiming, running."""
    H, k = C.H, C.k; by = {a.name.split('.')[0]: a for a in acts}
    for nm, clip, fr, tz, az in (('p_sit', 'Sit', 5, .55, -.8), ('p_crouch', 'CrouchIdle', 5, .45, -.8), ('p_run', 'Run', 8, .55, -1.2), ('p_run2', 'Run', 14, .55, 2.4)):
        if clip not in by: continue
        arm.animation_data.action = by[clip]; sc.frame_set(fr); R_(nm, Vector((0, 0, H * tz)), H * 1.9, elev=.1, azim=az, size=(560, 640), samples=16)
    arm.animation_data.action = by['Idle']; sc.frame_set(0); keep = {b.name: b.rotation_euler.copy() for b in arm.pose.bones}; arm.animation_data.action = None
    for b in arm.pose.bones: b.rotation_euler = (0, 0, 0); b.location = (0, 0, 0)
    for sd, sg in (('L', 1), ('R', -1)):
        arm.pose.bones['upperarm.' + sd].rotation_euler = Euler((1.42, 0, -sg * (A + .18)), 'XYZ'); arm.pose.bones['forearm.' + sd].rotation_euler = Euler((.25, 0, 0), 'XYZ')
    bpy.context.view_layer.update(); R_('p_aim', Vector((0, -.1, H * .72)), H * 1.25, elev=.12, azim=-.7, size=(640, 640), samples=24); R_('p_aim2', Vector((0, 0, H * .72)), H * 1.25, elev=.2, azim=2.3, size=(640, 640), samples=24)
    for n, r in keep.items(): arm.pose.bones[n].rotation_euler = r
    arm.animation_data.action = acts[0]

strand_texture(os.path.join(TEX, 'hair_strands.png'))
fails = 0
for name, st in VARIANTS.items():
    if ONLY and name not in ONLY: continue
    try:
        build(name, st)
    except Exception as e:
        import traceback; traceback.print_exc(); log('FAIL', name, e); fails += 1
log('ALL DONE fails=%d' % fails)
