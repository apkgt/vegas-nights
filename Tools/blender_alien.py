# Vegas Nights - alien soldier on the human_m skeleton (Blender 5.x, headless)
#   VEGAS_MOCAP=<bvh dir> nice -n 10 Blender -b --factory-startup --disable-autoexec --python blender_alien.py -- \
#       <human_base_meshes_bundle.blend> <out_dir> <preview_dir> [clay|tex|full]
# Everything that concerns the skeleton, skin weights, clips, baking and LODs comes from blender_people.py, so the rig is the
# same by construction. This file only reshapes the body (lean frame, swept-back skull, large eyes, four digits), grows
# armour plates out of its surface, builds split-toe boots and paints the textures.
#   alien_d.png  rgb albedo (sRGB), a smoothness      alien_n.png  tangent normal (OpenGL, like the people)
#   alien_m.png  linear: R ambient occlusion, G glow mask, B skin (1) / armour (0), A metallic
import sys, os, types, math, time
A_ = sys.argv[sys.argv.index('--') + 1:]
BUNDLE, OUT, PREV = [os.path.abspath(a) for a in A_[:3]]; STAGE = A_[3] if len(A_) > 3 else 'full'
for d_ in (OUT, PREV): os.makedirs(d_, exist_ok=True)

def load_people():
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'blender_people.py')
    src = open(path).read(); src = src[:src.index("strand_texture(os.path.join(TEX")]          # definitions only, builds nothing
    P = types.ModuleType('people'); P.__file__ = path; keep = sys.argv; sys.argv = ['x', '--', BUNDLE, OUT, OUT, PREV]
    exec(compile(src, path, 'exec'), P.__dict__); sys.argv = keep; return P
P = load_people()
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
log, sstep, S, mesh_co, set_co, ss, gs = P.log, P.sstep, P._sstep, P.mesh_co, P.set_co, P.ss, P.gs
SKIN, ARMOUR, MOUTH, BOOTS, EYE = P.SKIN, P.SHIRT, P.PANTS, P.SHOES, P.EYE
RES = P.RES

# ------------------------------------------------------------------ reshaping the body
def fair(co, E, free, order=2):
    """Replace the free vertices by a smooth patch through their surroundings (order 2: minimum curvature, 1: taut membrane)."""
    n = len(co); nb = [[] for _ in range(n)]
    for a, b in E: nb[a].append(b); nb[b].append(a)
    F = np.nonzero(free)[0]; pos = {int(v): i for i, v in enumerate(F)}; rows = set(int(v) for v in F)
    if order == 2:
        for v in F: rows.update(nb[v])
    rows = [r for r in rows if len(nb[r]) > 1]; A = np.zeros((len(rows), len(F))); b = np.zeros((len(rows), 3))
    for i, r in enumerate(rows):
        w = 1.0 / len(nb[r])
        if r in pos: A[i, pos[r]] += 1
        else: b[i] -= co[r]
        for q in nb[r]:
            if q in pos: A[i, pos[q]] -= w
            else: b[i] += co[q] * w
    x = np.linalg.solve(A.T @ A + 1e-9 * np.eye(len(F)), A.T @ b); co[F] = x

def edges_of(me): return np.array([e.vertices[:] for e in me.edges])

def alien_hands(orig):
    """Wraps relax_hands: before the hand is curled, the fingers get longer, bony and pointed and the little finger goes. The
    frames for the weapon bones are measured on the untouched legacy cage, as always."""
    def f(meshes, J, arm_info, k):
        leg, body = meshes[0], meshes[1]; tmp = []
        for o in (leg, body): c = P.link(o.copy()); c.data = o.data.copy(); tmp.append(c)
        orig(tmp, J, arm_info, k); HUMAN['co'] = mesh_co(tmp[1].data); info = {s: dict(P.HAND_INFO[s]) for s in 'LR'}; P.HAND_FRAMES.clear(); P.HAND_INFO.clear()
        for o in tmp: bpy.data.objects.remove(o)
        co = mesh_co(body.data); E = edges_of(body.data)
        for sd, s in (('L', 1), ('R', -1)):
            h = info[sd]; K2, d, n, a, u, T = (np.array(h[q]) for q in ('K2', 'd', 'n', 'a', 'u', 'Ttip')); W = np.array(J['hand.' + sd][0]); fs = h['fingers']
            r = co - K2; sv, hv, wv = r @ d, r @ n, r @ a
            hand = (co[:, 0] * s > W[0] * s - .06 * k) & (np.linalg.norm(co - W, axis=1) < .26 * k)
            fin = hand & (sv > .012 * k) & (np.abs(hv) < .032 * k); wl = np.stack([f_['w'][0] + f_['w'][1] * sv for f_ in fs]); who = np.argmin(np.abs(wl - wv), 0); far = np.min(np.abs(wl - wv), 0) > .0125 * k; fin &= ~far
            co2 = co.copy()
            for i, f_ in enumerate(fs):
                m = np.nonzero(fin & (who == i))[0]; tip = f_['tip']; t = np.clip((sv[m] - .010 * k) / (tip - .010 * k), 0, 1); s2 = sv[m] + t * (tip * .34)
                cw, ch = f_['w'][0] + f_['w'][1] * sv[m], f_['h'][0] + f_['h'][1] * sv[m]
                fr = 1 - .30 * S(.05, .40, t) + .16 * np.exp(-((t - .46) / .07) ** 2) + .12 * np.exp(-((t - .76) / .06) ** 2) - .42 * S(.86, 1.0, t); e = S(.02, .22, t); fr = 1 + (fr - 1) * e
                co2[m] = K2 + np.outer(s2, d) + np.outer(ch + (hv[m] - ch) * fr, n) + np.outer(cw + f_['w'][1] * (s2 - sv[m]) * .5 + (wv[m] - cw) * fr, a)
            # thumb
            q = co - T; tu = q @ u; rho = np.linalg.norm(q - np.outer(tu, u), axis=1); m = np.nonzero(hand & (rho < .019 * k) & (tu > -.052 * k) & (wv < fs[0]['w'][0]))[0]
            t = np.clip((tu[m] + .052 * k) / (.052 * k), 0, 1); ax = T + np.outer(tu[m], u); rad = co[m] - ax; co2[m] = ax + np.outer(t ** 1.3 * .016 * k, u) + rad * (1 - .18 * S(.1, .5, t) - .40 * S(.80, 1.0, t))[:, None]
            # the little finger becomes the edge of the hand
            pk = fin & (who == 3) & (sv > .011 * k); fair(co2, E, pk); co = co2
        set_co(body.data, co); orig(meshes, J, arm_info, k)
    return f

HUMAN = {}
def human_weights(orig):
    """Bone heat needs a clean closed body: solve it on the unchanged human cage and copy the weights vertex by vertex."""
    def f(body, arm, J, k):
        t = P.link(body.copy()); t.data = body.data.copy(); t.name = 'HumanCage'; set_co(t.data, HUMAN['co'] + np.array((0, 0, .02 * k))); orig(t, arm, J, k); W = P.weight_matrix(t); names = [g.name for g in t.vertex_groups]
        P.set_weight_matrix(body, W, names); bpy.data.objects.remove(t)
    return f

def lean(co, W, names, J, k):
    """Thinner limbs and trunk, knobbly joints: every bone pulls its vertices towards its axis, blended by the skin weights."""
    SC = {'upperarm': .78, 'forearm': .80, 'thigh': .80, 'shin': .82, 'hand': .93, 'neck': .80}; TR = {'spine': (.78, .84), 'hips': (.86, .90), 'chest': (.93, .92)}
    out = np.zeros_like(co)
    for j, n in enumerate(names):
        b = n.split('.')[0]; w = W[:, j]
        if b not in SC and b not in TR: continue
        a, e = np.array(J[n][0]), np.array(J[n][1]); ax = e - a; L = np.linalg.norm(ax); ax = ax / L; t = ((co - a) @ ax) / L; c = a + np.outer(t * L, ax); r = co - c
        if b in SC:
            s = SC[b]; g = np.minimum(1, np.exp(-(t / .13) ** 2) + np.exp(-((1 - t) / .13) ** 2)) * (.55 if b != 'neck' else 0); out += (r * (s + (1 - s) * g - 1)[:, None]) * w[:, None]
        else: sx, sy = TR[b]; q = co - np.array((0, (a[1] + e[1]) / 2, 0)); out += np.stack([q[:, 0] * (sx - 1), q[:, 1] * (sy - 1), np.zeros(len(co))], 1) * w[:, None]
    return co + out

def alien_head(co, E, C, ear_v):
    k, HF, FL, J = C.k, C.HF, C.FL, C.J; ze, ye, zm, ym, znt, ynt, zch = (FL[q] for q in ('ze', 'ye', 'zm', 'ym', 'znt', 'ynt', 'zchin')); o = co.copy()
    lab = np.array(C.vbase); head = (lab == 'head') | (lab == 'neck')
    # ears and nose become smooth skin
    for e in HF['ears']: ear_v = ear_v | (head & (np.linalg.norm(o - np.array((math.copysign(HF['hw'] - .014 * k, e.x), e.y + .004 * k, e.z)), axis=1) < .034 * k))
    fair(co, E, ear_v, 1)
    nose = head & (np.abs(o[:, 0]) < .0225 * k) & (o[:, 2] > znt - .0130 * k) & (o[:, 2] < ze - .010 * k) & (o[:, 1] < ynt + .050 * k); fair(co, E, nose)
    x, y, z = co[:, 0].copy(), co[:, 1].copy(), co[:, 2].copy(); ax = np.abs(x); sg = np.sign(x)
    up = S(J['neck'][1].z - .075 * k, J['neck'][1].z + .01 * k, np.where(y < -.075 * k, z + .05 * k, z)) * head
    def G(cx, cy, cz, sx, sy, sz): return np.exp(-(((ax - cx * k) / (sx * k)) ** 2 + ((y - cy) / (sy * k)) ** 2 + ((z - cz) / (sz * k)) ** 2))
    # thin lipless mouth: the closed line is widened and sunk, the lips around it are faired away (the teeth sit in front of it)
    mx, ml = C.mouth_line; zl = np.interp(o[:, 0], mx, ml); dz = o[:, 2] - zl; nearm = head & (np.abs(o[:, 0]) < .034 * k) & (o[:, 1] < ym + .034 * k)
    both = nearm & (np.abs(dz) < .0032 * k) & (o[:, 1] < ym + .034 * k) | (nearm & (np.abs(dz) < .013 * k) & (o[:, 1] >= ym + .014 * k))
    wd_ = np.exp(-(dz / (.010 * k)) ** 2) * S(.052 * k, .026 * k, np.abs(o[:, 0])) * (o[:, 1] < ym + .05 * k) * head; x = x * (1 + .26 * wd_); y = y + .0045 * k * np.exp(-(dz / (.011 * k)) ** 2) * S(.040 * k, .024 * k, np.abs(o[:, 0])) * (o[:, 1] < ym + .026 * k) * head
    co[:, 0], co[:, 1], co[:, 2] = x, y, z; lipf = head & ~both & (np.abs(dz) < .0165 * k) & (np.abs(o[:, 0]) < .036 * k) & (o[:, 1] < ym + .026 * k); fair(co, E, lipf); x, y, z = co[:, 0].copy(), co[:, 1].copy(), co[:, 2].copy(); ax = np.abs(x); sg = np.sign(x)
    C.mouth_curve = (np.array(mx) * 1.26, np.array(ml))
    # eyes: the human sockets are faired away into one sheet that hugs a large, slanted, deep-set eyeball; the almond opening is
    # cut out of it later (eye_openings)
    C.alien_eyes = []; patch = np.zeros(len(co), bool); lids = np.zeros(len(co), bool)
    for c, r in C.eyes:
        s = 1.0 if c.x > 0 else -1.0; C.alien_eyes.append((np.array((s * .0430 * k, c.y + .0108 * k, c.z + .003 * k)), s, math.radians(19), .0240 * k, .0172 * k, .0182 * k))
        d = o - np.array(c); patch |= head & (np.hypot(d[:, 0], d[:, 2]) < .046 * k) & (o[:, 1] < c.y + .050 * k); patch |= head & (np.linalg.norm(d, axis=1) < 1.75 * r)
    fair(co, E, patch & ~both & ~lipf, 1); wide = np.zeros(len(co), bool)
    for c, r in C.eyes: d = o - np.array(c); wide |= head & (np.hypot(d[:, 0], d[:, 2]) < .058 * k) & (o[:, 1] < c.y + .060 * k)
    wide = (wide | patch) & ~both & ~lipf
    for _ in range(16):
        acc = co.copy(); cnt = np.ones(len(co)); np.add.at(acc, E[:, 0], co[E[:, 1]]); np.add.at(acc, E[:, 1], co[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1); co[wide] = (acc / cnt[:, None])[wide]
    x, y, z = co[:, 0].copy(), co[:, 1].copy(), co[:, 2].copy(); ax = np.abs(x); sg = np.sign(x)
    for Ce, s, ph, A, B, D in C.alien_eyes:
        m = head & (x * s > 0) & (y < ye + .045 * k); dx, dzz = (x - Ce[0]) * s, z - Ce[2]; e2 = ((dx * math.cos(ph) + dzz * math.sin(ph)) / A) ** 2 + ((-dx * math.sin(ph) + dzz * math.cos(ph)) / B) ** 2
        ys = Ce[1] - (D + .0016 * k) * np.sqrt(np.clip(1 - np.minimum(e2, .80), 0, 1)); w = (1 - S(.88, 2.3, e2)) * m; y = y * (1 - w) + ys * w
    for Ce, s, ph, A, B, D in C.alien_eyes:
        br = np.exp(-(((x * s - .040 * k) / (.030 * k)) ** 2 + ((z - ze - .034 * k - .34 * (x * s - .040 * k)) / (.0095 * k)) ** 2)) * head * (y < ye + .04 * k) * ~lids * (x * s > 0); y -= br * .0125 * k; z -= br * .002 * k
    low = S(ze - .012 * k, zch, z) * head * (y < HF['yhc'] + .03 * k); x *= 1 - .19 * low
    ch = G(0, FL['ych'], zch - .006 * k, .040, .035, .024); x *= 1 - .24 * ch; y -= ch * .007 * k; z -= ch * .010 * k
    w = G(.046, ye + .030 * k, zm + .020 * k, .020, .030, .022); x -= sg * w * .010 * k; y += w * .004 * k
    w = G(.052, ye + .012 * k, ze - .036 * k, .018, .026, .012); x += sg * w * .009 * k; y -= w * .009 * k                          # cheekbones
    w = G(0, FL['yn'], ze - .030 * k, .0075, .03, .030); y -= w * .0042 * k                                                        # low ridge where a nose would be
    # skull: sloping forehead, long smooth dome swept back and a little up
    y0 = HF['yhc'] - .048 * k; t = np.clip((y - y0) / (HF['yb'] - y0), 0, 1.15); g = S(ze - .066 * k, ze + .012 * k, z) * head; top = S(ze + .028 * k, HF['ztop'], z)
    y += (.175 * t ** 1.45 * g + .030 * top * (1 - t)) * k; z += (.036 * t ** 2 * g - .020 * top * (1 - np.clip(t, 0, 1))) * k; x *= 1 - .34 * S(.22, 1.10, t) * g
    z += .012 * k * up
    for e in C.alien_eyes: e[0][2] += .012 * k
    co[:, 0], co[:, 1], co[:, 2] = x, y, z; C.mouth_z = zm + .012 * k
    soft = head & (np.abs(o[:, 0]) > .040 * k) & (o[:, 2] > ze - .075 * k) & (o[:, 2] < ze + .055 * k) & (o[:, 1] > ye + .045 * k) & (o[:, 1] < HF['yhc'] + .085 * k)          # last traces of the ears
    for _ in range(60):
        acc = co.copy(); cnt = np.ones(len(co)); np.add.at(acc, E[:, 0], co[E[:, 1]]); np.add.at(acc, E[:, 1], co[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1); co[soft] = (acc / cnt[:, None])[soft]
    return co

def neck_tendons(co, nrm, C, amp=1.0):
    """Cords from behind the jaw to the collar bones and down the back of the neck."""
    k, J = C.k, C.J; a, b = np.array(J['neck'][0]), np.array(J['neck'][1]); u = b - a; L = np.linalg.norm(u); u /= L; t = ((co - a) @ u) / L; r = co - a - np.outer((co - a) @ u, u); th = np.arctan2(r[:, 0], -r[:, 1]); on = S(-.15, .15, t) * S(1.15, .80, t) * (np.linalg.norm(r, axis=1) < .105 * k) * (np.array(C.vbase) != 'upperarm') if len(co) == len(C.vbase) else S(-.15, .15, t) * S(1.15, .80, t) * (np.linalg.norm(r, axis=1) < .105 * k)
    d = np.zeros(len(co)); ab = np.abs(th)
    for c0, c1, wd, am in ((.22, 1.75, .17, .0062), (1.25, 1.95, .13, .0038), (2.55, 2.45, .16, .0052), (.95, 2.25, .10, .0030)): c = c0 + (c1 - c0) * np.clip(t, 0, 1.1) ** .85; d += am * np.exp(-((ab - c) / wd) ** 2)
    d -= .0034 * np.exp(-((ab - .62 - .45 * np.clip(t, 0, 1)) / .26) ** 2) + .0020 * np.exp(-(ab / .15) ** 2)
    return co + nrm * (d * on * k * amp)[:, None]

# ------------------------------------------------------------------ armour
def limb_tools(C, bone, outer):
    a, b = C.J[bone]; d = (b - a).normalized(); L = (b - a).length; o = Vector(outer); o = (o - d * o.dot(d)).normalized(); q = d.cross(o)
    def f(p): r = p - a; return r.dot(d) / L, math.atan2(r.dot(q), r.dot(o)), (r - d * r.dot(d)).length
    return f

def make_plate(C, nm, region, cuts, base, bulge, bw, tris, extra=None, levels=1, relax=5, rim=(.010, .0048)):
    """A plate: a piece of the body surface cut along exact outlines, smoothed, pushed out (domed towards the middle), with thick
    edges folded inwards. p0 keeps (distance to the plate's edge, plate number, -)."""
    k = C.k; g = C.bm.copy(); gb = g.faces.layers.int.get('bb')
    bmesh.ops.delete(g, geom=[f for f in g.faces if not region(P.BN[f[gb]], f.calc_center_median())], context='FACES')
    for fn in cuts: P.cut_fn(g, fn, lambda f: True, 0)
    P.drop_small_parts(g, .3); ob = P.bm_to_skinned(g, nm, C.body)
    if len(ob.data.polygons) < 4: log('plate is empty', nm); bpy.data.objects.remove(ob); return None
    P.subsurf(ob, levels); bm = bmesh.new(); bm.from_mesh(ob.data)
    for _ in range(relax): bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if not v.is_boundary], factor=.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update(); bd = [v.co.copy() for v in bm.verts if v.is_boundary]; kd = KDTree(len(bd))
    for i, v in enumerate(bd): kd.insert(v, i)
    kd.balance(); surf = np.array([v.co[:] for v in bm.verts]); D = np.array([kd.find(v.co)[2] for v in bm.verts]); nr = np.array([v.normal[:] for v in bm.verts]); bm.free()
    C.plates.append((nm, surf.copy(), D.copy()))
    off = base * k + bulge * k * (1 - np.exp(-(D / (bw * k)) ** 1.3))
    if extra is not None: off = off + np.array([extra(Vector(p), dd) for p, dd in zip(surf, D)]) * k
    set_co(ob.data, surf + nr * off[:, None])
    pid = len(C.plates); at = ob.data.attributes.get('p0') or ob.data.attributes.new('p0', 'FLOAT_VECTOR', 'POINT'); at.data.foreach_set('vector', np.stack([D, np.full(len(D), pid, float), np.zeros(len(D))], 1).astype(np.float32).ravel())
    hi = P.link(ob.copy()); hi.data = ob.data.copy(); hi.name = 'hi_' + nm; P.subsurf(hi, 2)
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons); P.garment_decimate(ob, tris) if n > tris else None
    P.add_hems(ob, rim[0] * k, rim[1] * k); P.add_hems(hi, rim[0] * k, rim[1] * k)
    P.simple_attrs(ob, ARMOUR, 0); return ob, hi

def make_armour(C):
    J, k, nf = C.J, C.k, C.nf; C.plates = []; out = []
    def add(*a, **kw):
        r = make_plate(C, *a, **kw)
        if r: out.append(r)
    ayt = lambda z: J['hips'][0].y + (J['chest'][1].y - J['hips'][0].y) * max(0, min(1, (z - J['hips'][0].z) / (J['chest'][1].z - J['hips'][0].z))) - .006 * k
    thA = lambda p: math.atan2(abs(p.x), -(p.y - ayt(p.z)))
    trunk = lambda b, c: b in ('chest', 'spine', 'hips', 'neck', 'upperarm') and abs(c.x) < .205 * k
    # chest: from the collar bones down to an arched edge over the ribs
    add('Chest', lambda b, c: trunk(b, c) and c.z > 1.14 * k and c.y < ayt(c.z) + .03 * k,
        [lambda p: p.z - (1.205 + .085 * (abs(p.x) / (.15 * k)) ** 1.6 - .030 * max(0.0, 1 - abs(p.x) / (.05 * k))) * k, lambda p: (1.452 - .10 * max(0.0, abs(p.x) / k - .095)) * k - p.z, lambda p: math.radians(80) - thA(p), lambda p: .176 * k - abs(p.x), lambda p: nf(p) - .010 * k],
        .0085, .0090, .022, 600, extra=lambda p, d: .0075 * math.exp(-(p.x / (.013 * k)) ** 2) * sstep(1.19 * k, 1.27 * k, p.z) - .0035 * math.exp(-((abs(p.x) - .062 * k - .25 * (1.40 * k - p.z)) / (.007 * k)) ** 2))
    # back with a row of spine ridges
    add('Back', lambda b, c: trunk(b, c) and c.z > 1.06 * k and c.y > ayt(c.z) - .03 * k,
        [lambda p: p.z - (1.115 + .115 * (abs(p.x) / (.14 * k)) ** 1.2) * k, lambda p: 1.462 * k - p.z, lambda p: thA(p) - math.radians(104), lambda p: .172 * k - abs(p.x), lambda p: nf(p) - .010 * k],
        .0085, .0080, .022, 560, extra=lambda p, d: .017 * math.exp(-(p.x / (.014 * k)) ** 2) * (.35 + .65 * max(0.0, math.sin((p.z / k - 1.10) * 2 * math.pi / .046)) ** 1.5))
    # standing collar
    add('Collar', lambda b, c: b in ('neck', 'chest', 'upperarm') and c.z > J['neck'][0].z - .07 * k and abs(c.x) < .15 * k and c.z < J['neck'][0].z + .075 * k,
        [lambda p: nf(p) + .016 * k, lambda p: .030 * k + .012 * k * max(0.0, math.cos(math.atan2(p.x, -(p.y - J['neck'][0].y)))) - nf(p)], .0070, .0060, .012, 480, extra=lambda p, d: .020 * sstep(.018 * k, -.016 * k, nf(p)))
    for sd, s in (('L', 1), ('R', -1)):
        Sj = J['upperarm.' + sd][0]; ce = Sj + Vector((s * .012 * k, .004 * k, .006 * k)); nrm = Vector((s * .80, .02, .60)).normalized()
        ua = limb_tools(C, 'upperarm.' + sd, (s, 0, .55)); fa = limb_tools(C, 'forearm.' + sd, (s * .75, .55, .25)); th = limb_tools(C, 'thigh.' + sd, (s, -.18, 0)); sh = limb_tools(C, 'shin.' + sd, (s * .10, -1, 0))
        arm_side = lambda b, c: c.x * s > 0
        add('Shoulder' + sd, lambda b, c: b in ('upperarm', 'chest', 'neck') and c.x * s > .085 * k and c.z > 1.30 * k,
            [lambda p: .098 * k - (p - ce).length, lambda p: (p - ce).dot(nrm) + .012 * k, lambda p: p.x * s - .118 * k], .0140, .0120, .024, 300, extra=lambda p, d: .0085 * max(0.0, math.cos(((p - ce).dot(nrm)) / (.0105 * k))) ** 3)
        add('Arm' + sd, lambda b, c: b == 'upperarm' and c.x * s > .15 * k, [lambda p: ua(p)[0] - .335, lambda p: .66 - .10 * (1 - math.cos(ua(p)[1])) - ua(p)[0], lambda p: math.cos(ua(p)[1]) + .10], .0065, .0055, .014, 140)
        add('Forearm' + sd, lambda b, c: b in ('forearm', 'upperarm', 'hand') and c.x * s > .2 * k, [lambda p: fa(p)[0] - (.20 - .11 * math.cos(fa(p)[1])), lambda p: .885 - .05 * math.cos(fa(p)[1] * 2) - fa(p)[0], lambda p: math.cos(fa(p)[1]) + .52], .0070, .0065, .015, 260,
            extra=lambda p, d: .0075 * math.exp(-((fa(p)[1]) / .16) ** 2) * sstep(.9, .25, fa(p)[0]))
        add('Hip' + sd, lambda b, c: b in ('thigh', 'hips') and c.x * s > .02 * k and c.z > .62 * k and c.z < 1.02 * k, [lambda p: th(p)[0] + .045, lambda p: .20 + .24 * math.cos(th(p)[1]) - th(p)[0], lambda p: math.cos(th(p)[1]) - .10], .0090, .0085, .020, 240)
        add('Shin' + sd, lambda b, c: b in ('shin', 'thigh', 'foot') and c.x * s > .02 * k and c.z < .62 * k, [lambda p: sh(p)[0] - (.095 - .125 * math.cos(sh(p)[1])), lambda p: .965 - sh(p)[0], lambda p: math.cos(sh(p)[1]) + .50 - .55 * sstep(.12, -.05, sh(p)[0])], .0075, .0080, .016, 320,
            extra=lambda p, d: .0080 * math.exp(-(sh(p)[1] / .15) ** 2) + .0090 * math.exp(-((sh(p)[0] + .005) / .035) ** 2) * math.exp(-(sh(p)[1] / .6) ** 2) + .0120 * sstep(.86, .965, sh(p)[0]))
    for sd, s in (('L', 1), ('R', -1)):
        add('Cuff' + sd, lambda b, c: b in ('shin', 'foot') and c.x * s > .02 * k and .05 * k < c.z < .20 * k, [lambda p: p.z - .082 * k, lambda p: .150 * k - p.z], .0165, .0030, .012, 190, relax=12)
    # waist ring with a tongue in front
    add('Waist', lambda b, c: b in ('hips', 'spine', 'thigh') and .80 * k < c.z < 1.12 * k and abs(c.x) < .2 * k,
        [lambda p: 1.040 * k + .014 * k * max(0.0, -math.cos(thA(p))) - p.z, lambda p: p.z - (.986 - .115 * math.exp(-(p.x / (.034 * k)) ** 2) * (1 if p.y < ayt(p.z) else .45)) * k], .0070, .0070, .014, 480)
    log('armour', {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o, _ in out}); return out

def make_boots(C):
    """Split-toe boots: the shoe hull of the people without laces, with a deep cleft between two toes."""
    k = C.k; bm = P.build_shoes(C.frames, C.lift, C.L['shoe_top'] + .012 * k, dict(kind='sneaker', slim=True), k); tr = bm.faces.layers.int.get('trim'); p0 = bm.verts.layers.float_vector.get('p0')
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[tr] in (12, 13)], context='FACES')
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if min(v[p0][0] for v in e.verts) > .78 and min(v[p0][2] for v in e.verts) > .004], cuts=1, use_grid_fill=True)
    for v in bm.verts:
        u, w, z = v[p0]; sd = 'L' if v.co.x > 0 else 'R'; F = C.frames[sd]; fr = float(sstep(.66, .97, u)); c = math.exp(-((w - .004) / .0085) ** 2); side = 1 if w > .004 else -1
        v.co += F['fwd'] * (-.070 * k * c * fr * F['Ls'] / .27 + .010 * k * fr * (1 - c)) + F['side'] * (side * .0065 * k * fr * (1 - c) * math.exp(-((abs(w - .004) - .02) / .03) ** 2))
        v.co.z -= .016 * k * c * float(sstep(.60, .85, u)) * float(sstep(.020, .040, z)); v.co.z += .004 * k * math.exp(-((u - .80) / .12) ** 2) * (1 - c) * float(sstep(.02, .05, z))
    ob = P.bm_to_obj(bm, 'Boots'); P.simple_attrs(ob, BOOTS, 1); sg = {}; dm = ob.modifiers.new('Dec', 'DECIMATE'); dm.ratio = .74; dm.use_collapse_triangulate = True; P.apply_mods(ob)
    for v in ob.data.vertices:
        sd = 'L' if v.co.x > 0 else 'R'; a = C.J['shin.' + sd][1].z; ws = float(sstep(a - .012 * k, a + .040 * k, v.co.z)) * .55
        for bn, w in (('foot.' + sd, 1 - ws), ('shin.' + sd, ws)):
            if w <= 1e-4: continue
            if bn not in sg: sg[bn] = ob.vertex_groups.get(bn) or ob.vertex_groups.new(name=bn)
            sg[bn].add([v.index], w, 'REPLACE')
    return ob

# ------------------------------------------------------------------ eyes, mouth, teeth
def make_eyes(C):
    bm = bmesh.new(); p0 = bm.verts.layers.float_vector.new('p0'); uvl = bm.loops.layers.uv.new('UVMap'); AL = [.24, .50, .78, 1.08, 1.42]; NS = 20
    for Ce, s, ph, A, B, D in C.alien_eyes:
        def pt(al, be):
            p, q, dd = math.sin(al) * math.cos(be) * A, math.sin(al) * math.sin(be) * B, math.cos(al) * D
            v = bm.verts.new(Vector((Ce[0] + s * (p * math.cos(ph) - q * math.sin(ph)), Ce[1] - dd, Ce[2] + p * math.sin(ph) + q * math.cos(ph)))); v[p0] = Vector((al * math.cos(be), al * math.sin(be), s)); return v
        c = pt(0, 0); R = [[pt(al, 2 * math.pi * j / NS) for j in range(NS)] for al in AL]; fs = [bm.faces.new((c, R[0][j], R[0][(j + 1) % NS])) for j in range(NS)]
        for a, b in zip(R, R[1:]): fs += [bm.faces.new((a[j], b[j], b[(j + 1) % NS], a[(j + 1) % NS])) for j in range(NS)]
        for f in fs:
            f.smooth = True; f.normal_update()
            if f.normal.y > 0: f.normal_flip()
            for l in f.loops: q = l.vert[p0]; l[uvl].uv = (q[0] * A + (.1 if s > 0 else 0), q[1] * A)
    ob = P.bm_to_obj(bm, 'Eyes'); P.simple_attrs(ob, EYE, 0); ob.vertex_groups.new(name='head').add(list(range(len(ob.data.vertices))), 1.0, 'REPLACE'); return ob

def make_mouth(C):
    """Two interlocking rows of small teeth set into the closed, lipless mouth line."""
    import random
    k = C.k; me = C.body.data; bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons]); bm = bmesh.new(); tr = bm.faces.layers.int.new('trim'); rnd = random.Random(4); xw = .0285 * k; n = 25; mx, mz = C.mouth_curve; lift = C.mouth_z - float(np.interp(0, mx, mz))
    for i in range(n):
        up = 1 if i % 2 == 0 else -1; x = -xw + 2 * xw * (i + .5) / n; z = float(np.interp(x, mx, mz)) + lift; hit = bvh.ray_cast(Vector((x, -.35, z + up * .0028 * k)), Vector((0, 1, 0)), .5); hn = hit[1] if hit[0] is not None else Vector((0, -1, 0)); y = hit[0].y if hit[0] is not None else -.14 * k
        e = 1 - .45 * abs(x / xw) ** 2; h = (.0064 + .0016 * rnd.random()) * k * e; w = .00145 * k; b0 = Vector((x, y, z + up * .0030 * k)) - hn * .0010 * k; o = Vector((hn.x * .35, hn.y, 0)).normalized()
        B = [bm.verts.new(b0 + Vector((w * math.cos(a), w * .8 * math.sin(a), 0))) for a in (0, 1.57, 3.14, 4.71)]; mid = [bm.verts.new(b0 + o * .0016 * k + Vector((w * .72 * math.cos(a), w * .6 * math.sin(a), -up * h * .5))) for a in (0, 1.57, 3.14, 4.71)]; t = bm.verts.new(b0 + o * .0012 * k + Vector(((rnd.random() - .5) * .0005 * k, 0, -up * h)))
        for j in range(4):
            for fv in ((B[j], B[(j + 1) % 4], mid[(j + 1) % 4], mid[j]), (mid[j], mid[(j + 1) % 4], t)):
                f = bm.faces.new(fv); f[tr] = 50; f.smooth = True; f.normal_update(); q = f.calc_center_median() - (b0 + o * .001 * k); q.z = 0
                if f.normal.dot(q) < 0: f.normal_flip()
    ob = P.bm_to_obj(bm, 'Mouth'); P.simple_attrs(ob, MOUTH, 1, skip=1); ob.vertex_groups.new(name='head').add(list(range(len(ob.data.vertices))), 1.0, 'REPLACE'); return ob

def eye_openings(C, g):
    """Cut the almond-shaped openings out of the sheet in front of the eyeballs and fold a small rim inwards."""
    k = C.k; nu = g.faces.layers.int.get('newuv') or g.faces.layers.int.new('newuv')
    for Ce, s, ph, A, B, D in C.alien_eyes:
        def al(p): dx, dz = (p.x - Ce[0]) * s, p.z - Ce[2]; pe, qe = dx * math.cos(ph) + dz * math.sin(ph), -dx * math.sin(ph) + dz * math.cos(ph); return abs(qe) - .0128 * k * (1 - (pe / (.0214 * k)) ** 2)
        c = Vector(Ce); P.cut_fn(g, al, lambda f: (f.calc_center_median() - c).length < .040 * k and f.calc_center_median().y < Ce[1] + .004 * k, 9, .40)
        be = [e for e in g.edges if e.is_boundary and all((v.co - c).length < .036 * k for v in e.verts)]
        if not be: log('no eye rim'); continue
        for _ in range(3):
            nw = {}
            for e in be:
                for v in e.verts:
                    nb = [q.other_vert(v).co for q in v.link_edges if q.is_boundary]
                    if len(nb) == 2: nw[v] = v.co.lerp((nb[0] + nb[1]) / 2, .5)
            for v, q in nw.items(): v.co = q
        for step, (inw, sh) in enumerate(((.0016, .0006), (.0030, .0))):
            r = bmesh.ops.extrude_edge_only(g, edges=be); nv = [q for q in r['geom'] if isinstance(q, bmesh.types.BMVert)]; be = [q for q in r['geom'] if isinstance(q, bmesh.types.BMEdge) and q.is_boundary]
            for q in r['geom']:
                if isinstance(q, bmesh.types.BMFace): q[nu] = 1; q.smooth = True
            for v in nv: v.co.y += inw * k; d = Vector((c.x - v.co.x, 0, c.z - v.co.z)); v.co -= d.normalized() * (sh if step == 0 else -.0002) * k * 0
        log('eye rim edges', len(be))
    bmesh.ops.recalc_face_normals(g, faces=[f for f in g.faces if any((f.calc_center_median() - Vector(e[0])).length < .030 * k for e in C.alien_eyes)]) if False else None

def make_skin(C):
    """The visible skin: no feet, nothing well under the plates, limbs thinned to the triangle budget."""
    k, L = C.k, C.L; g = C.bm.copy(); gb = g.faces.layers.int.get('bb'); zc = L['shoe_top'] - .016 * k; P.cut_fn(g, lambda q: q.z - zc, lambda f: P.BN[f[gb]] in ('shin', 'foot'), 0); eye_openings(C, g)
    pts, ds = np.concatenate([s for _, s, _ in C.plates]), np.concatenate([d for _, _, d in C.plates]); kd = KDTree(len(pts))
    for i, p in enumerate(pts): kd.insert(Vector(p), i)
    kd.balance(); dead = []; keepz = C.alien_eyes
    for f in g.faces:
        c = f.calc_center_median()
        if P.BN[f[gb]] in ('foot', 'shin') and c.z < L['shoe_top'] + .035 * k:
            F = C.frames['L' if c.x > 0 else 'R']
            if (c - F['H0']).dot(F['fwd']) / F['Ls'] > .46: dead.append(f); continue
        ok = True
        for v in f.verts:
            _, i, dist = kd.find(v.co)
            if dist > .016 * k or ds[i] < .021 * k: ok = False; break
        if ok: dead.append(f)
    bmesh.ops.delete(g, geom=dead, context='FACES')
    # skin just inside a plate's edge sinks a little, so that it never shows through
    for v in g.verts:
        _, i, dist = kd.find(v.co)
        if dist < .010 * k: v.co -= v.normal * .0038 * k * float(sstep(.002 * k, .014 * k, ds[i]))
    grp = g.verts.layers.float.new('limb'); zh = C.J['neck'][0].z + .02 * k
    for v in g.verts: v[grp] = 1.0 if v.co.z > zh or (v.link_faces and any(P.BN[f[gb]] == 'hand' for f in v.link_faces)) else 0.0
    ob = P.bm_to_skinned(g, 'Skin', C.body); P.simple_attrs(ob, SKIN, 0); cnt = lambda: sum(len(p.vertices) - 2 for p in ob.data.polygons); n = cnt()
    for want, cut in ((1.0, C.skin_cut[0]), (0.0, C.skin_cut[1])):
        a = np.empty(len(ob.data.vertices), np.float32); ob.data.attributes['limb'].data.foreach_get('value', a); sel = np.abs(a - want) < .3; vg = ob.vertex_groups.new(name='_limb'); vg.add([int(i) for i in np.nonzero(sel)[0]], 1.0, 'REPLACE'); m = cnt(); part = sum(len(p.vertices) - 2 for p in ob.data.polygons if all(sel[v] for v in p.vertices))
        dm = ob.modifiers.new('Dec', 'DECIMATE'); dm.ratio = 1 - part * (1 - cut) / m; dm.vertex_group = '_limb'; dm.vertex_group_factor = 1.0; dm.use_collapse_triangulate = True; P.apply_mods(ob); ob.vertex_groups.remove(ob.vertex_groups['_limb'])
    log('skin tris', n, '->', sum(len(p.vertices) - 2 for p in ob.data.polygons), 'hidden faces dropped', len(dead)); return ob

def prepare():
    st = dict(P.VARIANTS['human_m'], face={}); P.relax_hands = alien_hands(P.relax_hands); P.skin_weights = human_weights(P.skin_weights)
    C = P.prepare('human_m', st); k, J = C.k, C.J; body = C.body; W = P.weight_matrix(body); names = [g.name for g in body.vertex_groups]; co = mesh_co(body.data); E = edges_of(body.data)
    ear_v = np.zeros(len(co), bool); el = C.bm.faces.layers.int.get('ear'); C.bm.verts.ensure_lookup_table()
    for f in C.bm.faces:
        if f[el]:
            for v in f.verts: ear_v[v.index] = True
    ring = ear_v.copy(); ring[E[ear_v[E[:, 0]], 1]] = True; ring[E[ear_v[E[:, 1]], 0]] = True; ear_v = ring
    # skull and jaw are one rigid piece: bone heat gives the lower face half to the neck, which would tear it off teeth and eyes
    a, b = np.array(J['neck'][0]), np.array(J['neck'][1]); L_ = np.linalg.norm(b - a); t = ((co - a) @ (b - a)) / L_ ** 2; lab = np.array(C.vbase); hn = (lab == 'head') | (lab == 'neck')
    w = np.maximum(S(.70, 1.06, t), S(-.050 * k, -.090 * k, co[:, 1]) * S(.48, .74, t)) * hn; hi_ = names.index('head'); W2 = W * (1 - w)[:, None]; W2[:, hi_] += w
    for _ in range(3):
        acc = W2.copy(); cnt = np.ones(len(W2)); np.add.at(acc, E[:, 0], W2[E[:, 1]]); np.add.at(acc, E[:, 1], W2[E[:, 0]]); np.add.at(cnt, E[:, 0], 1); np.add.at(cnt, E[:, 1], 1); m = hn & (w < .98); W2[m] = (acc / cnt[:, None])[m]
    W2[hn & (w > .985)] = np.eye(len(names))[hi_]; W = W2 / W2.sum(1, keepdims=True); P.set_weight_matrix(body, W); log('head weights: mouth %.2f, eyes %.2f' % tuple(float(W[np.argmin(np.linalg.norm(co - np.array(q), axis=1)), hi_]) for q in ((0, C.FL['ym'], C.FL['zm']), (C.eyes[0][0].x, C.eyes[0][0].y - .012, C.eyes[0][0].z + .010))))
    co = alien_head(co, E, C, ear_v); co = lean(co, W, names, J, k); set_co(body.data, co)
    nr = np.empty(len(co) * 3, np.float32); body.data.vertices.foreach_get('normal', nr); co = neck_tendons(co, nr.reshape(-1, 3).astype(float), C); set_co(body.data, co)
    fb = list(C.fbase); bm = bmesh.new(); bm.from_mesh(body.data); P.add_layers(bm, co); bb = bm.faces.layers.int.get('bb') or bm.faces.layers.int.new('bb'); bm.faces.layers.int.get('ear') or bm.faces.layers.int.new('ear'); bm.faces.ensure_lookup_table()
    idx = {n: P.BONE_ORDER.index(n) for n in P.BONE_ORDER}; bn = {b.split('.')[0]: i for i, b in reversed(list(enumerate(P.BONE_ORDER)))}
    for f, b in zip(bm.faces, fb): f[bb] = bn[b]
    C.bm = bm; C.body_bvh = BVHTree.FromBMesh(bm); C.skin_cut = (.70, .80); log('alien body ready'); return C

def clay(objs, name, views):
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'; s = sc.display.shading; s.light = 'STUDIO'; s.color_type = 'OBJECT'; s.show_cavity = True; s.cavity_type = 'BOTH'; s.show_backface_culling = True
    COL = {'Skin': (.42, .55, .54, 1), 'Boots': (.10, .11, .12, 1), 'Eyes': (.01, .01, .01, 1), 'Mouth': (.7, .6, .45, 1)}
    for o in bpy.data.objects:
        if o.type == 'MESH': o.hide_render = o not in objs; o.color = COL.get(o.name, (.13, .14, .16, 1))
    cam = P.link(bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))); cam.data.lens = 70; cam.data.clip_start = .01; sc.camera = cam; W, H = 360, 560; sc.render.resolution_x, sc.render.resolution_y = W, H; tiles = []; p = os.path.join(PREV, '_t.png')
    if sc.world is None: sc.world = bpy.data.worlds.new('W')
    for az, zc, d, el, yo in views:
        t = Vector((0, yo, zc)); cam.location = t + Vector((math.sin(az), -math.cos(az), el)).normalized() * d; cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler(); sc.render.filepath = p; bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(p); q = np.empty(W * H * 4, np.float32); im.pixels.foreach_get(q); tiles.append(q.reshape(H, W, 4)); bpy.data.images.remove(im)
    A = np.concatenate(tiles, 1); im = bpy.data.images.new('o', A.shape[1], A.shape[0], alpha=True); im.pixels.foreach_set(A.ravel()); im.filepath_raw = os.path.join(PREV, name); im.file_format = 'PNG'; im.save(); os.remove(p); bpy.data.objects.remove(cam)

# ------------------------------------------------------------------ textures
def pack(C, low):
    """UVs: base layout for skin and plates, projection for the rest; head and hands get more texels, hidden rims fewer."""
    me = low.data; n = len(me.polygons); orig = mesh_co(me); k, J = C.k, C.J
    def geti(nm): a = np.zeros(n, np.int32); me.attributes[nm].data.foreach_get('value', a); return a
    regs, nu, trim = geti('reg'), geti('newuv'), geti('trim'); sc_co = orig.copy(); vr = np.full(len(orig), -1)
    for p in me.polygons: vr[list(p.vertices)] = regs[p.index]
    hc = np.array((0, C.HF['yhc'], C.HF['ze'])); m = (orig[:, 2] > J['neck'][0].z + .03 * k) & (vr == SKIN); w = S(J['neck'][0].z + .03 * k, J['neck'][1].z, orig[:, 2])[:, None] * 1.0; face = S(.02 * k, -.08 * k, orig[:, 1])[:, None]; sc_co[m] = (hc + (orig - hc) * (1 + w * (.45 + .75 * face)))[m]
    for sd in 'LR': q = np.array(J['hand.' + sd][0]); m = (vr == SKIN) & (np.linalg.norm(orig - q, axis=1) < .26 * k) & (orig[:, 2] < q[2] + .01 * k); sc_co[m] = q + (orig[m] - q) * 1.25
    me.vertices.foreach_set('co', sc_co.ravel()); P.select_only([low], low); me.uv_layers.active = me.uv_layers['UVMap']
    def edit_sel(mask):
        bpy.ops.object.mode_set(mode='OBJECT'); me.polygons.foreach_set('select', mask); me.vertices.foreach_set('select', np.zeros(len(me.vertices), bool)); me.edges.foreach_set('select', np.zeros(len(me.edges), bool)); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='FACE')
    edit_sel(nu > 0); bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=.002, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    edit_sel(np.ones(n, bool)); bpy.ops.uv.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale(scale_uv=False, shear=False); bpy.ops.object.mode_set(mode='OBJECT')
    lt = np.empty(n, np.int32); me.polygons.foreach_get('loop_total', lt); wl = np.ones(n, np.float32); wl[(nu > 0) & (regs == ARMOUR)] = .42; wl[regs == EYE] = 1.8; wl[(regs == ARMOUR) & (nu == 0)] = 1.10; wl[regs == BOOTS] = .85
    uvs = np.empty(len(me.loops) * 2, np.float32); ul = me.uv_layers['UVMap'].data; ul.foreach_get('uv', uvs); uvs = uvs.reshape(-1, 2) * np.repeat(wl, lt)[:, None]; ul.foreach_set('uv', uvs.ravel()); me.update()
    edit_sel(np.ones(n, bool)); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(udim_source='CLOSEST_UDIM', rotate=True, rotate_method='ANY', scale=True, merge_overlap=False, margin_method='FRACTION', margin=.0016, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT'); me.vertices.foreach_set('co', orig.ravel()); me.update()

def lin(h): return np.array(P.lin(h), np.float32)
def mix(a, b, t): return a + (b - a) * t[..., None]
def enc(c): c = np.clip(c, 0, 1); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)

def lines(p, f, seed, w, e=.0011):
    """0..1 mask of thin lines of constant width w (metres) along the 0.5 level of a noise field of frequency f."""
    v0 = P.vnoise(p, f, seed); g = np.zeros_like(v0)
    for a in range(3): q = p.copy(); q[:, a] += e; g += (P.vnoise(q, f, seed) - v0) ** 2
    return gs(np.abs(v0 - .5) / np.maximum(np.sqrt(g) / e, .45 * f), w)

def paint(C, maps):
    J, k, FL, HF = C.J, C.k, C.FL, C.HF; Pm, Nm, P0 = maps['pos'][..., :3], maps['nrm'][..., :3], maps['p0'][..., :3]; A, B, Cc = maps['regA'], maps['regB'], maps['regC']; reg = np.full(Pm.shape[:2], -1, np.int8)
    for i, m in enumerate((A[..., 0], A[..., 1], A[..., 2], B[..., 0], B[..., 1], B[..., 2])): reg[m > .5] = i
    valid = reg >= 0; trim = np.rint(Cc[..., 0] * 32).astype(np.int16); newuv = Cc[..., 2] > .5; sh = reg.shape; Z = lambda v=0.0: np.full(sh, v, np.float32)
    col = np.zeros(sh + (3,), np.float32); sm, h, glow, metal = Z(.4), Z(), Z(), Z(); ao = np.clip(maps['ao'][..., 0], 0, 1); _, _, lx, ly, good = P.slopes(h, Pm, valid); tx = P.texel_size(lx, ly, good, reg == ARMOUR); txh = P.texel_size(lx, ly, good, (reg == SKIN) & (Pm[..., 2] > 1.6)); mm = .001 * k; V = P.vnoise; log('texel mm: armour %.2f head %.2f used %.0f%%' % (tx * 1e3, txh * 1e3, valid.mean() * 100))
    # ---- skin
    ix = np.nonzero(reg == SKIN); p, N, a_ = Pm[ix].astype(np.float32), Nm[ix], ao[ix]; x, y, z = p[:, 0], p[:, 1], p[:, 2]; n = len(x); n1, n2, n3, n4 = V(p, 8, 1), V(p, 24, 2), V(p, 75, 3), V(p, 260, 4); fine = V(p, 1 / max(2.3 * txh, .0008), 5)
    back = ss(-.15, .75, N[:, 1]); headf = ss(1.50, 1.60, z); skull = headf * ss(FL['ze'] + .03 * k, FL['ze'] + .09 * k, z + .25 * np.maximum(0, y)); front = ss(.1, .8, -N[:, 1])
    c = np.broadcast_to(lin('5f7c79'), (n, 3)).copy(); c = mix(c, lin('8ba49d'), front * (.35 + .5 * (n1 - .3)) * (1 - headf * .3)); c = mix(c, lin('7f8f8c'), ss(.5, .9, n2) * .35)
    mot = ss(.47, .60, n1 * .42 + n2 * .36 + n3 * .22 + .10 * back + .05 * skull); c = mix(c, lin('1c2d33'), mot * (.30 + .58 * back + .28 * skull)); spot = ss(.30, .20, P.cells(p, 62 / k, 6)) * ss(.45, .62, n1 + .12 * back); c = mix(c, lin('1a2a30'), spot * .42)
    q = p + (n2[:, None] - .5) * np.float32(.012); vein = lines(q, 15 / k, 7, .0014) * ss(.46, .66, V(p, 11, 8)); vein = np.maximum(vein, .60 * lines(q, 38 / k, 9, .0008) * ss(.50, .68, V(p, 19, 10))); vein = np.maximum(vein, .40 * lines(q, 80 / k, 16, .0006) * ss(.54, .68, V(p, 26, 17))); c = mix(c, lin('252c4a'), vein * .38); hh = vein * .50 * mm
    # sinew along the limbs and neck: fibres in (angle, length) coordinates of the nearest limb
    best = np.full(n, 9.0, np.float32); fa, fl, fr = np.zeros(n, np.float32), np.zeros(n, np.float32), np.zeros(n, np.float32)
    for bn in ('upperarm.L', 'forearm.L', 'hand.L', 'thigh.L', 'shin.L', 'upperarm.R', 'forearm.R', 'hand.R', 'thigh.R', 'shin.R', 'neck'):
        a, b = (np.array(v_, np.float32) for v_ in J[bn]); d = b - a; L = np.linalg.norm(d); d /= L; r = p - a; t = np.clip(r @ d, 0, L); rad = r - np.outer(t, d); dist = np.linalg.norm(rad, axis=1); e1 = np.cross(d, np.array((.0, 1.0, .12), np.float32)); e1 /= np.linalg.norm(e1); e2 = np.cross(d, e1); m = dist < best; best[m] = dist[m]; fa[m] = np.arctan2(rad[m] @ e1, rad[m] @ e2); fl[m] = (r @ d)[m]; fr[m] = dist[m]
    limb = ss(.115, .085, best) * (1 - headf); w_ = fa * np.maximum(fr, .02); f1 = np.abs(V(np.stack([w_ / .0105, fl / .085, np.full(n, 2.0)], -1).astype(np.float32), 1.0, 11) - .5) * 2; f2 = np.abs(V(np.stack([w_ / .0042, fl / .050, np.full(n, 7.0)], -1).astype(np.float32), 1.0, 12) - .5) * 2; hh += limb * ((1 - f1) ** 2 * 2.1 + (1 - f2) ** 2 * .75) * mm; c = c * (1 - .24 * limb * f1 * f1)[:, None]
    tor = (1 - limb) * (1 - headf); f3 = np.abs(V(p * np.array((36, 36, 9), np.float32), 1.0, 13) - .5) * 2; hh += tor * (1 - f3) ** 2 * 1.9 * mm; c = c * (1 - .20 * tor * f3 * f3)[:, None]
    flow = np.abs(V(np.stack([np.arctan2(x, z - 1.66) * 9, y * 5, np.full(n, 4.0)], -1).astype(np.float32), 1.0, 14) - .5) * 2; hh += skull * (1 - flow) ** 3 * .9 * mm; c = mix(c, lin('314a4d'), skull * (1 - flow) ** 3 * .35)
    sc_ = P.cells(p, 1 / max(.0036 * k, 3.6 * txh), 15); hh += (ss(.15, .55, sc_) * -.16 + (fine - .5) * .10 + (n4 - .5) * .16) * mm * (.5 + .7 * np.maximum(back, skull)); c = c * (1 + (fine - .5) * .12 + (n4 - .5) * .10 - .10 * ss(.35, .7, sc_))[:, None]
    thin = np.exp(-(best / .016) ** 2) * (z < 1.0) + .35 * skull * ss(.5, .8, n2); c = mix(c, lin('8d7f7c'), np.clip(thin, 0, 1) * .34)                 # light shining through fingers and skull
    s_ = .40 + .16 * skull + .06 * headf + (n3 - .5) * .14 + (fine - .5) * .10 - .06 * mot
    # face: nasal slits, dark rims of the eyes and the mouth line
    zn = FL['znt'] + .012 * k; fcm = headf * (y < -.07) * front
    sl = np.abs(np.abs(x) - (.0048 * k + .30 * np.clip(z - zn + .010 * k, 0, 1))); on = ss(zn - .013 * k, zn - .009 * k, z) * ss(zn + .014 * k, zn + .008 * k, z) * fcm; g = gs(sl, .0011 * k) * on; hh -= g * 2.2 * mm; c = mix(c, lin('090d0f'), g * .95); g2 = gs(sl, .0034 * k) * on; hh += (g2 - g) * .9 * mm; c = mix(c, lin('2b3f43'), np.clip(g2 - g, 0, 1) * .5)
    mx, mz = C.mouth_curve; ml = np.interp(x, mx, mz).astype(np.float32) + (C.mouth_z - float(np.interp(0, mx, mz))); g = gs(z - ml, .0017 * k) * (np.abs(x) < .032 * k) * fcm; c = mix(c, lin('0b0709'), g * .92); hh -= g * .9 * mm; g = gs(z - ml, .0075 * k) * (np.abs(x) < .036 * k) * fcm; c = mix(c, lin('2a3436'), g * .55); pl = np.abs(((x / (.0030 * k)) % 1) - .5) * 2; hh += g * (pl - .5) * .30 * mm
    for Ce, s, ph, A_e, B_e, D_e in C.alien_eyes:
        dx, dz = (x - Ce[0]) * s, z - Ce[2]; pe, qe = dx * math.cos(ph) + dz * math.sin(ph), -dx * math.sin(ph) + dz * math.cos(ph); e = np.sqrt((pe / A_e) ** 2 + (qe / B_e) ** 2); m = headf * (y < -.02) * (x * s > 0); g = ss(1.55, 1.0, e) * m; c = mix(c, lin('1a262b'), g * .55); s_ = s_ + .26 * ss(1.22, .98, e) * m; rg = np.abs(((e * 4.2 + (n2 - .5) * 2.2 + (n3 - .5) * 1.1) % 1) - .5) * 2; hh += ss(2.1, 1.25, e) * ss(.95, 1.1, e) * m * (rg - .5) * .17 * mm
    c = c * (.62 + .38 * a_)[:, None]; col[ix] = c; sm[ix] = np.clip(s_, .1, .85); h[ix] = hh
    # ---- armour and boots
    for rg_ in (ARMOUR, BOOTS):
        ix = np.nonzero(reg == rg_); p, N, a_ = Pm[ix].astype(np.float32), Nm[ix], ao[ix]; q0 = P0[ix]; n = len(p); n1, n2, n3, n4 = V(p, 10, 21), V(p, 34, 22), V(p, 120, 23), V(p, 420, 24); nu = newuv[ix] if rg_ == ARMOUR else np.zeros(n, bool); fine = V(p, 1 / (2.4 * tx), 25)
        if rg_ == ARMOUR: d = q0[:, 0] + 0; d = np.where(nu, 0.0, d)
        else: u_, w_, z_ = q0[:, 0], q0[:, 1], q0[:, 2]; d = np.full(n, .030, np.float32)
        c = np.broadcast_to(lin('171b1c'), (n, 3)).copy(); c = mix(c, lin('252a25'), ss(.4, .75, n1)); c = mix(c, lin('2a241f'), ss(.55, .8, n2) * .55); c = mix(c, lin('0c0e10'), ss(.5, .75, V(p, 5, 26)) * .5)
        wr = d + (n1 - .5) * .010 + (n2 - .5) * .004; ring = np.sin(wr / .0052 * 2 * np.pi); rk = np.exp(-d / .045) * (d > .004); hh = ring * rk * .22 * mm + (n3 - .5) * .45 * mm + (n4 - .5) * .16 * mm + (fine - .5) * .06 * mm; fib = np.abs(V(p * np.array((70, 70, 14), np.float32), 1.0, 27) - .5) * 2; hh += (1 - fib) ** 3 * .55 * mm * (d > .010); pit = ss(.30, .16, P.cells(p, 130 / k, 28)) * ss(.5, .7, n2); hh -= pit * .45 * mm; c = c * (1 + ring * rk * .10 + (n3 - .5) * .22 + (fine - .5) * .14 - .25 * pit)[:, None]
        wear = ss(.0042, .0006, d + (n3 - .5) * .0050 + (n2 - .5) * .0030) * (0 if rg_ == BOOTS else 1); ridge = ss(.60, .95, 1 - fib) * ss(.45, .7, n2) * .5; scr = ss(.020, .004, np.abs(V(p * np.array((1, 1.0, 3.5), np.float32), 30, 29) - .5)) * ss(.60, .72, V(p, 11, 30)); w_all = np.clip(wear + ridge * .55 + scr * .5, 0, 1)
        if rg_ == BOOTS: toe = ss(.70, 1.0, u_) * ss(.45, .7, n2) * .6 + ss(.012, .004, z_) * .35; w_all = np.clip(w_all + toe, 0, 1)
        c = mix(c, lin('5f625a'), w_all * .62); hh -= scr * .18 * mm; s_ = .40 + (n2 - .5) * .16 + (n4 - .5) * .10 + .10 * w_all - .10 * pit; me_ = .16 + .36 * w_all
        if rg_ == ARMOUR:
            brk = ss(.34, .50, V(p, 13, 31)); ln = gs(d - .0105, .0010) * brk; bm_ = ss(.016, .024, d) * ss(.55, .66, V(p, 5.5, 33)); br = lines(p + (n2[:, None] - .5) * np.float32(.016), 11, 32, .0009) * bm_; g = np.clip(np.maximum(ln, br * .85), 0, 1); wide = np.clip(np.maximum(gs(d - .0105, .0030) * brk, lines(p + (n2[:, None] - .5) * np.float32(.016), 11, 32, .0026) * bm_), 0, 1)
            g = np.where(nu, 0, g); wide = np.where(nu, 0, wide)
        else:
            up_ = (z_ > .030); ln = gs(z_ - .0335 - .006 * ss(.7, 1.0, u_), .0011) * (u_ < .86); cl_ = gs(w_ - .004, .0016) * ss(.60, .70, u_) * up_; st = gs((u_ - .47 - .5 * (z_ - .05)) * .27, .0012) * up_ * (np.abs(w_) > .012); g = np.clip(np.maximum(np.maximum(ln * ss(.25, .45, V(p, 16, 34)), cl_), st), 0, 1); wide = np.clip(np.maximum(gs(z_ - .0335, .003) * (u_ < .86), gs(w_ - .004, .004) * ss(.60, .70, u_) * up_), 0, 1); so = z_ < .022; s_ = np.where(so, .24, s_); c = np.where(so[:, None], c * .62, c); tread = np.abs(((u_ * .27 / .011) % 1) - .5) * 2; hh = np.where(so & (N[:, 2] < -.5), ss(.35, .65, tread) * 1.0 * mm, hh)
        hh -= wide * .75 * mm; c = c * (1 - .55 * wide)[:, None]; c = mix(c, lin('1f6b5f'), g * .8); s_ = np.where(g > .4, .6, s_)
        c = c * (.55 + .45 * a_)[:, None]; col[ix] = c; sm[ix] = np.clip(s_, .08, .8); h[ix] = np.where(nu, (n3 - .5) * .3 * mm, hh); glow[ix] = g; metal[ix] = np.clip(me_, 0, 1) * (1 - g)
    # ---- eyes, teeth
    ix = np.nonzero(reg == EYE); q = P0[ix]; al = np.hypot(q[:, 0], q[:, 1]); be = np.arctan2(q[:, 1], q[:, 0]); nz = V(np.stack([np.cos(be) * 14, np.sin(be) * 14, al * 9], -1).astype(np.float32), 1.0, 41); ring = gs(al - .60, .050) * (.40 + .9 * nz); c = np.broadcast_to(lin('040506'), (len(al), 3)).copy(); c = mix(c, lin('1a5c3c'), np.clip(ring * .24, 0, 1)); c = mix(c, lin('0c1a14'), ss(.55, .25, al) * .5 * nz); c = mix(c, lin('050303'), ss(1.0, 1.3, al)); col[ix] = c; sm[ix] = .96; glow[ix] = np.clip(ring * .035, 0, 1)
    ix = np.nonzero(reg == MOUTH); p = Pm[ix].astype(np.float32); root = ss(.0, .0030 * k, np.abs(p[:, 2] - C.mouth_z)); c = np.broadcast_to(lin('b9ad8c'), (len(p), 3)).copy(); c = mix(c, lin('5d4a35'), root * .55 * V(p, 300, 42)); col[ix] = c * (1 + (V(p, 900, 43) - .5) * .2)[:, None]; sm[ix] = .62
    sx, sy, _, _, _ = P.slopes(h, Pm, valid); sx, sy = np.clip(sx, -1.1, 1.1), np.clip(sy, -1.1, 1.1); nn = maps['normal'] * 2 - 1; nz = np.maximum(nn[..., 2], .15); nn = np.stack([nn[..., 0] / nz - sx, nn[..., 1] / nz - sy, np.ones(sh, np.float32)], -1); nn /= np.linalg.norm(nn, axis=-1, keepdims=True)
    bad = {q: int((~np.isfinite(v_)).sum()) for q, v_ in (('col', col), ('sm', sm), ('h', h), ('n', nn), ('glow', glow)) if (~np.isfinite(v_)).any()}; log('not finite:', bad)
    out = dict(d=np.concatenate([enc(col), np.clip(sm, 0, 1)[..., None]], -1), n=nn * .5 + .5, m=np.stack([ao, np.clip(glow, 0, 1), ((reg == SKIN) & valid).astype(np.float32), np.clip(metal, 0, 1)], -1))
    idx = np.arange(sh[0] * sh[1], dtype=np.int32).reshape(sh); ok = valid.copy()
    for it in range(14):
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, -1), (1, -1), (-1, 1)):
            so_ = np.roll(ok, (dy, dx), (0, 1)); take = so_ & ~ok
            if take.any(): idx = np.where(take, np.roll(idx, (dy, dx), (0, 1)), idx); ok |= take
    fl_ = idx.ravel()
    for q in out: out[q] = out[q].reshape(-1, out[q].shape[-1])[fl_].reshape(sh + (out[q].shape[-1],)).astype(np.float32)
    return out

def preview_mat():
    m = bpy.data.materials.new('alien_prev'); m.use_nodes = True; nt = m.node_tree; b = nt.nodes['Principled BSDF']; img = {}
    for q, cs in (('d', 'sRGB'), ('n', 'Non-Color'), ('m', 'Non-Color')): im = bpy.data.images.load(os.path.join(OUT, f'alien_{q}.png')); im.colorspace_settings.name = cs; im.alpha_mode = 'CHANNEL_PACKED'; t = nt.nodes.new('ShaderNodeTexImage'); t.image = im; img[q] = t
    sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(img['m'].outputs['Color'], sep.inputs[0]); inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0; nt.links.new(img['d'].outputs['Alpha'], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs['Roughness']); nt.links.new(img['d'].outputs['Color'], b.inputs['Base Color']); nt.links.new(img['m'].outputs['Alpha'], b.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(img['n'].outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], b.inputs['Normal']); b.inputs['Emission Color'].default_value = (.12, 1.0, .72, 1); mul = nt.nodes.new('ShaderNodeMath'); mul.operation = 'MULTIPLY'; mul.inputs[1].default_value = 2.2; nt.links.new(sep.outputs['Green'], mul.inputs[0]); nt.links.new(mul.outputs[0], b.inputs['Emission Strength']); return m

def lit_views(C, low, names):
    sc = C.sc; k, J = C.k, C.J; m = preview_mat(); keep = list(low.data.materials); low.data.materials.clear(); low.data.materials.append(m); e = C.alien_eyes[0][0]; sc.cycles.device = 'CPU'; H = C.H
    V_ = dict(face=(Vector((0, -.03, e[2] - .025)), .66, .02, -.45, (720, 720)), body=(Vector((0, .02, H * .52)), H * 2.05, .05, -.5, (600, 900)), back=(Vector((0, .02, H * .52)), H * 2.05, .12, 2.55, (600, 900)), torso=(Vector((0, 0, 1.25)), 1.25, .06, -.3, (800, 800)), hand=(J['hand.L'][1] + Vector((0, -.02, -.02)), .50, .15, -.7, (640, 640)), boots=(Vector((.05, 0, .16)), 1.0, .3, -.7, (800, 560)))
    for v in names: t, d, el, az, size = V_[v]; P.render_preview(sc, [low], os.path.join(PREV, f'alien_{v}.png'), t, d, elev=el, azim=az, lens=75, size=size, samples=20)
    low.data.materials.clear(); [low.data.materials.append(q) for q in keep]

# ------------------------------------------------------------------ main
t0 = time.time(); C = prepare(); sc, k, J = C.sc, C.k, C.J
arm_parts = make_armour(C); boots = make_boots(C); skin = make_skin(C); eyes = make_eyes(C); mouth = make_mouth(C)
parts = [skin] + [o for o, _ in arm_parts] + [boots, eyes, mouth]
log('tris', sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts), {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in parts if o in (skin, boots, eyes, mouth)})
if STAGE == 'clay':
    clay(parts, 'alien_clay.png', ((.45, .92, 3.3, .1, 0), (2.7, .92, 3.3, .1, 0), (.0, 1.66, .95, .0, 0), (.75, 1.68, 1.0, .05, .02), (1.6, 1.68, 1.15, .1, .06)))
    clay(parts, 'alien_clay2.png', ((.0, 1.20, 1.5, .05, 0), (3.1, 1.25, 1.5, .1, 0), (1.2, .90, 1.2, .1, 0), (.3, .18, 1.1, .35, 0), (.0, 1.64, .45, .0, -.1)))
else:
    hs = P.link(bpy.data.objects.new('hi_skin', C.body.data.copy())); P.subsurf(hs, 2); hs.data.materials.clear()
    for p_ in hs.data.polygons: p_.use_smooth = True
    low = P.skin_parts_join(C, parts); low.name = 'Human'; pack(C, low); P.region_attrs(low); part = np.zeros(len(low.data.polygons), np.int32); low.data.attributes['part'].data.foreach_get('value', part)
    P.cycles_setup(sc); sc.cycles.device = 'CPU'; sc.render.threads_mode = 'FIXED'; sc.render.threads = 6; sc.world.light_settings.distance = .14
    for o in sc.objects:
        if o.type == 'MESH' and o is not low: o.hide_render = True
    C.arm.data.pose_position = 'REST'; hi_sets = [(part == 0, [hs], .0045 * k)] + [(part == 1 + i, [h_], .007 * k) for i, (_, h_) in enumerate(arm_parts)]
    P.__dict__['FAST'] = True; maps, bmat = P.bake_maps(sc, low, hi_sets); P.__dict__['FAST'] = False; a = maps['ao'][..., 0].copy(); v = (maps['regA'][..., :3].sum(-1) + maps['regB'][..., :3].sum(-1)) > .5
    for _ in range(2):                                                      # few AO samples, smoothed inside the islands
        acc, w = np.where(v, a, 0), v.astype(np.float32)
        for ax_ in (0, 1): acc = acc + np.roll(acc, 1, ax_) + np.roll(acc, -1, ax_); w = w + np.roll(w, 1, ax_) + np.roll(w, -1, ax_)
        a = np.where(v, acc / np.maximum(w, 1), a)
    maps['ao'][..., 0] = a; T = paint(C, maps); log('painted')
    for q, a in T.items(): P.save_png(a, os.path.join(OUT, f'alien_{q}.png'))
    for o in [hs] + [h_ for _, h_ in arm_parts]: bpy.data.objects.remove(o)
    P.select_only([low], low)
    for op, kw in ((bpy.ops.object.vertex_group_limit_total, dict(group_select_mode='ALL', limit=4)), (bpy.ops.object.vertex_group_normalize_all, dict(group_select_mode='ALL', lock_active=False))): op(**kw)
    low.parent = C.arm; am = low.modifiers.new('Armature', 'ARMATURE'); am.object = C.arm
    lods = [low]; amat = bpy.data.materials.new('Alien')
    for li, tris in ((1, 8000), (2, 2500)): ob = P.lod_mesh(C, low, f'Human_L{li}', tris, False); ob.parent = C.arm; am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = C.arm; lods.append(ob)
    for o in lods:
        o.data.materials.clear(); o.data.materials.append(amat)
        for nm_ in ('regA', 'regB', 'regC'):
            a = o.data.color_attributes.get(nm_)
            if a: o.data.color_attributes.remove(a)
        for nm_ in ('p0', 'reg', 'newuv', 'lodskip', 'trim', 'ear', 'part', 'decw', 'limb'):
            a = o.data.attributes.get(nm_)
            if a: o.data.attributes.remove(a)
        u0 = o.data.uv_layers.get('UV0')
        if u0: o.data.uv_layers.remove(u0)
    log('tris', [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in lods])
    if STAGE == 'tex': lit_views(C, low, (A_[4] if len(A_) > 4 else 'face,body').split(','))
    else:
        C.arm.data.pose_position = 'POSE'; ang = J['upperarm.L'][1] - J['upperarm.L'][0]; A = max(0.0, math.atan2(abs(ang.x), -ang.z) - .1); acts = P.keyframes(C.arm, A, k, J, 'human_m')
        for o in list(bpy.data.objects):
            if o not in [C.arm] + lods: bpy.data.objects.remove(o)
        for o in sc.objects: o.select_set(True)
        bpy.context.view_layer.objects.active = C.arm; path = os.path.join(OUT, 'alien.fbx')
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'ARMATURE'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
                                 bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False, bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, path_mode='AUTO', embed_textures=False)
        log('exported', path, os.path.getsize(path)); log('GAIT', {a: round(b, 4) for a, b in P.GAIT.items()})
    log('ALIEN DONE fails=0', '%.0fs' % (time.time() - t0))
