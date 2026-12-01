# Motion capture -> Vegas Nights rig. Reads the CMU motion-capture clips (BVH, mocap.cs.cmu.edu, free to use), moves them
# onto this skeleton, finds clean loops, plants the feet with two-bone IK and returns plain per-frame rotations.
import math, numpy as np
from mathutils import Vector, Matrix, Quaternion

UNIT = .0254 / .45                         # CMU units to metres
C = np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float)      # BVH (y up, faces +z) -> Blender (z up, faces -y)
SRC = {'hips': 'Hips', 'spine': 'LowerBack', 'chest': 'Spine1', 'neck': 'Neck1', 'head': 'Head'}
SEG = {}
for s, S in (('L', 'Left'), ('R', 'Right')):
    SRC.update({'upperarm.' + s: S + 'Arm', 'forearm.' + s: S + 'ForeArm', 'hand.' + s: S + 'Hand', 'thigh.' + s: S + 'UpLeg', 'shin.' + s: S + 'Leg', 'foot.' + s: S + 'Foot'})
    SEG.update({'upperarm.' + s: (S + 'Arm', S + 'ForeArm'), 'forearm.' + s: (S + 'ForeArm', S + 'Hand'), 'thigh.' + s: (S + 'UpLeg', S + 'Leg'), 'shin.' + s: (S + 'Leg', S + 'Foot')})

class Clip:
    def __init__(self, path):
        names, parent, off, chans, stack = [], [], [], [], []
        lines = open(path, errors='replace').read().split('\n'); i = 0
        while not lines[i].strip().startswith('MOTION'):
            t = lines[i].split()
            if t:
                if t[0] in ('ROOT', 'JOINT'): names.append(t[1]); parent.append(stack[-1] if stack else -1); off.append(None); chans.append([]); cur = len(names) - 1
                elif t[0] == 'End': cur = -2
                elif t[0] == '{': stack.append(cur)
                elif t[0] == '}': stack.pop()
                elif t[0] == 'OFFSET' and stack and stack[-1] >= 0 and off[stack[-1]] is None: off[stack[-1]] = [float(x) for x in t[1:4]]
                elif t[0] == 'CHANNELS': chans[stack[-1]] = t[2:]
            i += 1
        nf = int(lines[i + 1].split()[1]); self.dt = float(lines[i + 2].split()[2]); D = np.array([[float(x) for x in l.split()] for l in lines[i + 3:i + 3 + nf] if l.strip()])
        F = len(D); self.names = names; self.R = {}; self.P = {}; c = 0
        def rot(ax, deg):
            a = np.radians(deg); cs, sn = np.cos(a), np.sin(a); M = np.zeros((len(a), 3, 3)); k = 'XYZ'.index(ax); M[:, k, k] = 1; u, v = (k + 1) % 3, (k + 2) % 3; M[:, u, u] = cs; M[:, v, v] = cs; M[:, u, v] = -sn; M[:, v, u] = sn; return M
        for j, n in enumerate(names):
            L = np.tile(np.eye(3), (F, 1, 1)); T = np.tile(np.array(off[j]), (F, 1))
            for ch in chans[j]:
                v = D[:, c]; c += 1
                if ch.endswith('position'): T[:, 'XYZ'.index(ch[0])] = v
                else: L = L @ rot(ch[0], v)
            p = parent[j]
            if p < 0: self.R[n] = L; self.P[n] = T
            else: pr, pp = self.R[names[p]], self.P[names[p]]; self.R[n] = pr @ L; self.P[n] = pp + np.einsum('fij,fj->fi', pr, T)
        for n in names: self.R[n] = np.einsum('ij,fjk,lk->fil', C, self.R[n], C); self.P[n] = self.P[n] @ C.T * UNIT
        self.T = {n: self.R[n][0] for n in names}; self.TP = {n: self.P[n][0] for n in names}        # frame 0 is the T pose
        for n in names: self.R[n] = self.R[n][1:]; self.P[n] = self.P[n][1:]
        self.n = F - 1; self.fps = 1 / self.dt

BONES = ['hips', 'spine', 'chest', 'neck', 'head'] + [b + '.' + s for s in 'LR' for b in ('upperarm', 'forearm', 'hand', 'thigh', 'shin', 'foot')]
PAR = {'spine': 'hips', 'chest': 'spine', 'neck': 'chest', 'head': 'neck'}
for s in 'LR': PAR.update({'upperarm.' + s: 'chest', 'forearm.' + s: 'upperarm.' + s, 'hand.' + s: 'forearm.' + s, 'thigh.' + s: 'hips', 'shin.' + s: 'thigh.' + s, 'foot.' + s: 'shin.' + s})
def rotd(a, b):
    """Smallest rotation taking direction a to b."""
    a = a / np.linalg.norm(a); b = b / np.linalg.norm(b); v = np.cross(a, b); c = float(a @ b)
    if np.linalg.norm(v) < 1e-9: return np.eye(3)
    K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]]); return np.eye(3) + K + K @ K / (1 + c)
def yawm(a): return np.array([[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])
def axisang(ax, a): return np.array(Matrix.Rotation(a, 3, Vector(ax)))
def qn(R): return np.array([list(Matrix(m.tolist()).to_quaternion()) for m in R])
def qm(q): return np.array([np.array(Quaternion(x).to_matrix()) for x in q])

class Rig:
    def __init__(self, arm, J, k):
        self.k = k; b = arm.data.bones; self.rest = {n: np.array(b[n].matrix_local.to_3x3()) for n in BONES}; self.head = {n: np.array(b[n].head_local) for n in BONES}; self.tail = {n: np.array(b[n].tail_local) for n in BONES}
        self.leg = np.linalg.norm(self.head['shin.L'] - self.head['thigh.L']) + np.linalg.norm(self.head['foot.L'] - self.head['shin.L'])
        self.sole = {}
        for s in 'LR':
            a, t = self.head['foot.' + s], self.tail['foot.' + s]; pts = [np.array([a[0], a[1] + .055 * k, 0.0]), np.array([t[0], t[1], 0.0]), np.array([t[0], t[1] - .06 * k, 0.012 * k])]; self.sole[s] = [self.rest['foot.' + s].T @ (p - a) for p in pts]
    def fk(self, R, hips):
        P = {'hips': hips}
        for n in BONES[1:]: p = PAR[n]; P[n] = P[p] + R[p] @ (self.rest[p].T @ (self.head[n] - self.head[p]))
        return P
    def soles(self, R, P, s): return [P['foot.' + s] + R['foot.' + s] @ q for q in self.sole[s]]

def retarget(clip, rig, i0=0, i1=None, arm_out=6, lean=0, head_up=0):
    """World rotations per bone and hip positions for frames i0..i1 on our skeleton."""
    i1 = clip.n if i1 is None else i1; out = {}
    for n in BONES:
        s = SRC[n]; D = clip.R[s][i0:i1] @ clip.T[s].T; A = np.eye(3)
        if n in SEG:
            p, q = SEG[n]; d = clip.TP[q] - clip.TP[p]; e = rig.tail[n] - rig.head[n]
            if n.startswith('thigh'): e = rig.head['shin.' + n[-1]] - rig.head[n]
            if n.startswith('shin'): e = rig.head['foot.' + n[-1]] - rig.head[n]
            if n.startswith('upperarm'): e = rig.head['forearm.' + n[-1]] - rig.head[n]
            if n.startswith('forearm'): e = rig.head['hand.' + n[-1]] - rig.head[n]
            A = rotd(e, d)
        out[n] = D @ (A @ rig.rest[n])
    for s in 'LR':                                       # the hand follows the forearm; arms a little away from the wider clothes
        sg = 1 if s == 'L' else -1
        if arm_out:
            for f in range(i1 - i0):
                ch = out['chest'][f] @ rig.rest['chest'].T; ax = ch @ np.array([0, 1.0, 0]); M = axisang(ax, -sg * math.radians(arm_out))      # about the chest's front-back axis
                down = out['upperarm.' + s][f] @ np.array([0, 1.0, 0]); w = max(0.0, min(1.0, (-down[2] - .2) / .6))
                if w > 0: M = axisang(ax, -sg * math.radians(arm_out) * w); out['upperarm.' + s][f] = M @ out['upperarm.' + s][f]; out['forearm.' + s][f] = M @ out['forearm.' + s][f]
        L = rig.rest['forearm.' + s].T @ rig.rest['hand.' + s]; out['hand.' + s] = out['forearm.' + s] @ L
    ratio = rig.leg / (np.linalg.norm(clip.P['LeftLeg'][0] - clip.P['LeftUpLeg'][0]) + np.linalg.norm(clip.P['LeftFoot'][0] - clip.P['LeftLeg'][0]))
    H = clip.P['Hips'][i0:i1] * ratio; H = H - np.array([H[0, 0], H[0, 1], 0])
    return out, H, ratio

def frame(R, i): return {n: R[n][i] for n in BONES}

def ground(clip, rig, R, H, i0, ratio, thr_v=.55, thr_z=.075, lock=True):
    """Puts the feet on the floor and stops them sliding while they carry weight."""
    F = len(H); fps = clip.fps; P = [rig.fk(frame(R, i), H[i]) for i in range(F)]
    lo = np.array([min(min(p[2] for p in rig.soles(frame(R, i), P[i], s)) for s in 'LR') for i in range(F)])
    H[:, 2] -= np.percentile(lo, 12); P = [rig.fk(frame(R, i), H[i]) for i in range(F)]
    info = {}
    for s, S in (('L', 'Left'), ('R', 'Right')):
        toe = clip.P[S + 'ToeBase'][i0:i0 + F]; g = np.percentile(clip.P[S + 'ToeBase'][:, 2], 4); v = np.linalg.norm(np.gradient(toe, axis=0), axis=1) * fps; c = (v < thr_v) & (toe[:, 2] < g + thr_z)
        c = np.convolve(c.astype(float), np.ones(5) / 5, 'same') > .5; runs = []; i = 0
        while i < F:
            if c[i]:
                j = i
                while j + 1 < F and c[j + 1]: j += 1
                if j - i > .06 * fps: runs.append((i, j))
                i = j + 1
            else: i += 1
        info[s] = runs; ball = np.array([rig.soles(frame(R, i), P[i], s)[1] for i in range(F)]); heel = np.array([rig.soles(frame(R, i), P[i], s)[0] for i in range(F)]); tip = np.array([rig.soles(frame(R, i), P[i], s)[2] for i in range(F)])
        corr = np.zeros((F, 3)); wt = np.zeros(F)
        for (a, b) in runs:
            tgt = ball[a:b + 1].mean(0); tgt[2] = 0; B = int(.07 * fps)
            for i in range(max(0, a - B), min(F, b + B + 1)):
                w = 1.0 if a <= i <= b else max(0.0, 1 - (a - i if i < a else i - b) / (B + 1)); w = w * w * (3 - 2 * w)
                e = (tgt - ball[min(max(i, a), b)]); corr[i] += w * e; wt[i] += w
        m = wt > 1; corr[m] /= wt[m][:, None]
        # never through the floor
        low = np.minimum(np.minimum(ball[:, 2], heel[:, 2]), tip[:, 2]) + corr[:, 2]; corr[:, 2] += np.maximum(0, -low)
        if not lock: corr[:, :2] = 0
        for ax in range(3): corr[:, ax] = np.convolve(np.pad(corr[:, ax], 4, mode='edge'), np.ones(9) / 9, 'valid')
        for i in range(F):
            if np.abs(corr[i]).max() < 1e-4: continue
            a, kn, an = P[i]['thigh.' + s], P[i]['shin.' + s], P[i]['foot.' + s]; t = an + corr[i]; l1, l2 = np.linalg.norm(kn - a), np.linalg.norm(an - kn); d = t - a; D = min(np.linalg.norm(d), (l1 + l2) * .9985); u = d / np.linalg.norm(d)
            pole = kn - a - u * ((kn - a) @ u)
            if np.linalg.norm(pole) < 1e-5: pole = -R['hips'][i] @ rig.rest['hips'].T @ np.array([0, 1.0, 0]); pole = pole - u * (pole @ u)
            pole = pole / np.linalg.norm(pole); x = (l1 * l1 - l2 * l2 + D * D) / (2 * D); h = math.sqrt(max(0, l1 * l1 - x * x)); nk = a + u * x + pole * h; na = a + u * D
            M1 = rotd(kn - a, nk - a); R['thigh.' + s][i] = M1 @ R['thigh.' + s][i]; k2 = R['shin.' + s][i]; M2 = rotd(M1 @ (an - kn), na - nk); R['shin.' + s][i] = M2 @ M1 @ k2
    return info

def pose_vec(rig, R, H, i):
    f = frame(R, i); P = rig.fk(f, np.zeros(3)); return np.concatenate([P[n] for n in ('shin.L', 'shin.R', 'foot.L', 'foot.R', 'forearm.L', 'forearm.R', 'hand.L', 'hand.R', 'head')] + [np.array([H[i, 2] * .7])])

def best_loop(rig, R, H, fps, tmin, tmax, lo=0, hi=None, feet=0.0):
    F = len(H) if hi is None else hi; V = np.array([pose_vec(rig, R, H, i) for i in range(len(H))]); dV = np.gradient(V, axis=0) * fps * .06; best = None
    for a in range(lo, F - int(tmin * fps), 2):
        for b in range(a + int(tmin * fps), min(F - 1, a + int(tmax * fps)) + 1, 1 if tmax < 3 else 3):
            c = np.linalg.norm(V[a] - V[b]) + np.linalg.norm(dV[a] - dV[b]) + feet * np.linalg.norm(H[a, :2] - H[b, :2])
            if best is None or c < best[0]: best = (c, a, b)
    return best

def cycle(rig, R, H, a, b, fps, travel=True, n=None, out_fps=30, speedup=1.0):
    """Frames a..b as a seamless loop walking towards -y in place. Returns rotations, hips and the speed in m/s."""
    T = (b - a) / fps / speedup; n = n or max(8, int(round(T * out_fps))); idx = a + np.arange(n + 1) * (b - a) / n; d = H[b, :2] - H[a, :2]; yaw = 0.0
    if travel: yaw = -math.pi / 2 - math.atan2(d[1], d[0])
    else:
        fw = np.array([-(R['hips'][i] @ rig.rest['hips'].T)[:, 1] for i in range(a, b + 1)]).mean(0); yaw = -math.pi / 2 - math.atan2(fw[1], fw[0])
    Y = yawm(yaw); out = {}
    for m in BONES:
        q = np.array([list(Quaternion(Matrix(R[m][int(i)].tolist()).to_quaternion()).slerp(Matrix(R[m][min(int(i) + 1, len(H) - 1)].tolist()).to_quaternion(), i - int(i))) for i in idx]); Rm = np.array([Y @ np.array(Quaternion(x).to_matrix()) for x in q])
        e = (Matrix(Rm[0].tolist()) @ Matrix(Rm[-1].tolist()).transposed()).to_quaternion()
        out[m] = np.array([np.array(Quaternion().slerp(e, i / n).to_matrix()) @ Rm[i] for i in range(n + 1)])
    h = np.array([H[int(i)] * (1 - (i - int(i))) + H[min(int(i) + 1, len(H) - 1)] * (i - int(i)) for i in idx]) @ Y.T; speed = np.linalg.norm(d) / ((b - a) / fps)
    t = np.arange(n + 1)[:, None] / n; h = h - (h[0] + (h[-1] - h[0]) * t) * np.array([1, 1, 0]) - np.array([0, 0, 1]) * ((h[-1, 2] - h[0, 2]) * t)
    h[:, :2] -= h[:, :2].mean(0)
    return out, h, speed

def symmetric(rig, R, h, amt=.5):
    """Evens out the limp every real person has a little of: mixes the loop with its mirror image half a cycle later."""
    n = len(h) - 1; M = np.diag([-1.0, 1, 1]); o = {m: R[m].copy() for m in BONES}; half = n // 2 if n % 2 == 0 else None
    if half is None: return R, h
    def mir(m): return m[:-1] + ('R' if m.endswith('L') else 'L') if m[-2] == '.' else m
    for m in BONES:
        s = mir(m)
        for i in range(n + 1):
            j = (i + half) % n; D = R[s][j] @ rig.rest[s].T; Dm = M @ D @ M; q0 = Matrix(R[m][i].tolist()).to_quaternion(); q1 = Matrix((Dm @ rig.rest[m]).tolist()).to_quaternion(); o[m][i] = np.array(q0.slerp(q1, amt).to_matrix())
    hh = h.copy()
    for i in range(n + 1): j = (i + half) % n; hh[i] = h[i] * (1 - amt) + (h[j] * np.array([-1, 1, 1])) * amt
    return o, hh

def apply(arm, rig, name, R, h):
    """Keys the frames as an action (XYZ Euler, continuous)."""
    import bpy
    act = bpy.data.actions.new(name); act.use_fake_user = True; arm.animation_data.action = act; prev = {}
    for i in range(len(h)):
        for n in BONES:
            pb = arm.pose.bones[n]; B = rig.rest[n].T @ R[n][i] if n == 'hips' else (R[PAR[n]][i] @ (rig.rest[PAR[n]].T @ rig.rest[n])).T @ R[n][i]; e = Matrix(B.tolist()).to_euler('XYZ', prev[n]) if n in prev else Matrix(B.tolist()).to_euler('XYZ'); prev[n] = e
            pb.rotation_euler = e; pb.keyframe_insert('rotation_euler', frame=i)
        pb = arm.pose.bones['hips']; pb.location = Vector((rig.rest['hips'].T @ (h[i] - rig.head['hips'])).tolist()); pb.keyframe_insert('location', frame=i)
    return act

def energy(rig, R, H, fps):
    V = np.array([pose_vec(rig, R, H, i) for i in range(len(H))]); e = np.linalg.norm(np.gradient(V, axis=0), axis=1) * fps; return np.convolve(np.pad(e, 6, mode='edge'), np.ones(13) / 13, 'valid'), V

def section(rig, R, H, a, b, fps, speedup, fwd_at, origin_at, out_fps=30):
    """Frames a..b once through, turned so the body faces -y at frame fwd_at and stands at the origin at frame origin_at."""
    f = -(R['hips'][fwd_at] @ rig.rest['hips'].T)[:, 1]; Y = yawm(-math.pi / 2 - math.atan2(f[1], f[0])); n = int(round((b - a) / fps / speedup * out_fps)); idx = a + np.arange(n + 1) * (b - a) / n; out = {}
    for m in BONES: out[m] = np.array([Y @ R[m][int(round(i))] for i in idx])
    o = Y @ H[origin_at]; h = np.array([Y @ H[int(round(i))] for i in idx]); h[:, 0] -= o[0]; h[:, 1] -= o[1]
    return out, h

def build(arm, J, k, model, d, log=print):
    """Every animation that comes from motion capture. Returns {name: action} and what the game has to know about them."""
    import os
    rig = Rig(arm, J, k); acts, info = {}, {}; fem = model in ('human_f', 'human_f2'); L = lambda f: Clip(os.path.join(d, f + '.bvh'))
    def loco(name, f, tmin, tmax, key, lo=.04, hi=.97, thr=.55, even=True, sym=.5, arm_out=6, lean=0):
        c = L(f); R, H, ra = retarget(c, rig, arm_out=arm_out); ground(c, rig, R, H, 0, ra, thr_v=thr, thr_z=.09 if key == 'run' else .075); cost, a, b = best_loop(rig, R, H, c.fps, tmin, tmax, int(c.n * lo), int(c.n * hi)); n = int(round((b - a) / c.fps * 30)); n += n % 2
        R2, h2, sp = cycle(rig, R, H, a, b, c.fps, True, n)
        if sym: R2, h2 = symmetric(rig, R2, h2, sym)
        acts[name] = apply(arm, rig, name, R2, h2); info[key] = round(float(sp), 4); log(f'mocap {name} {f} frames {a}-{b} cost {cost:.3f} period {(b - a) / c.fps:.2f}s speed {sp:.2f} m/s keys {n}')
    c = L('137_23' if fem else '137_28'); R, H, ra = retarget(c, rig); ground(c, rig, R, H, 0, ra, thr_v=.30)
    P = [rig.fk(frame(R, i), H[i]) for i in range(c.n)]; hand = np.array([max(p['hand.L'][2], p['hand.R'][2]) - p['hips'][2] for p in P]); fy = np.array([math.atan2(*(-(R['chest'][i] @ rig.rest['chest'].T)[:2, 1])[::-1]) for i in range(c.n)]); hy = np.array([math.atan2(*(-(R['hips'][i] @ rig.rest['hips'].T)[:2, 1])[::-1]) for i in range(c.n)]); turn = np.abs(np.angle(np.exp(1j * (fy - hy)))) + np.abs(np.gradient(np.unwrap(hy))) * c.fps; step = np.linalg.norm(np.gradient(np.array([p['foot.L'] for p in P]), axis=0), axis=1) * c.fps + np.linalg.norm(np.gradient(np.array([p['foot.R'] for p in P]), axis=0), axis=1) * c.fps
    V = np.array([pose_vec(rig, R, H, i) for i in range(c.n)]); dV = np.gradient(V, axis=0) * c.fps * .06; best = None; lean_ = np.array([np.linalg.norm((p['head'] - p['hips'])[:2]) for p in P]); cs = np.concatenate([[0], np.cumsum((hand > .10) * 1.5 + (step > .35) * 1.2 + (turn > .45) * .8 + (lean_ > .16) * 1.2)])
    for a in range(int(c.n * .01), int(c.n * .985) - int(3.2 * c.fps), 4):
        for b in range(a + int(3.2 * c.fps), min(int(c.n * .99), a + int(7 * c.fps)), 4):
            q = np.linalg.norm(V[a] - V[b]) + np.linalg.norm(dV[a] - dV[b]) + 3 * np.linalg.norm(H[a, :2] - H[b, :2]) + 3.0 * (cs[b] - cs[a]) / (b - a)
            if best is None or q < best[0]: best = (q, a, b)
    q, a, b = best; R2, h2, _ = cycle(rig, R, H, a, b, c.fps, False, int(round((b - a) / c.fps * 20)), 20); h2[:, :2] += 0
    acts['Idle'] = apply(arm, rig, 'Idle', *stretch(R2, h2, 1.5)); log(f'mocap Idle frames {a}-{b} cost {q:.3f} {(b - a) / c.fps:.1f}s')
    loco('Walk', {'human_m': '07_01', 'human_m2': '08_01', 'human_f': '16_15', 'human_f2': '07_01'}[model], .85, 1.35, 'walk')
    loco('Run', {'human_m': '09_01', 'human_m2': '35_17', 'human_f': '35_17', 'human_f2': '09_01'}[model], .58, .86, 'run', .0, 1.0, 1.0)
    loco('CrouchWalk', '136_09', .9, 1.9, 'crouch', .28, .97, .5)
    def still(name, f, tmin, tmax, lo, hi):
        c = L(f); R, H, ra = retarget(c, rig, arm_out=4); ground(c, rig, R, H, 0, ra, thr_v=.4); cost, a, b = best_loop(rig, R, H, c.fps, tmin, tmax, int(c.n * lo), int(c.n * hi)); R2, h2, _ = cycle(rig, R, H, a, b, c.fps, False); acts[name] = apply(arm, rig, name, *stretch(R2, h2, 1.6)); log(f'mocap {name} {f} frames {a}-{b} cost {cost:.3f}')
    still('CrouchIdle', '136_09', .5, 1.1, .15, .26); still('Cower', '139_09', .7, 1.6, .66, .80)
    for name, f, tag in (('GetUpBack', '140_08', 'b'), ('GetUpFront', '140_01', 'f')):
        c = L(f); R, H, ra = retarget(c, rig, arm_out=3); ground(c, rig, R, H, 0, ra, thr_v=.35, thr_z=.10); e, V = energy(rig, R, H, c.fps); i0 = next(i for i in range(c.n) if e[i] > .5); i0 = max(0, i0 - int(.15 * c.fps)); zm = np.percentile(H[:, 2], 97); i1 = next(i for i in range(c.n) if H[i, 2] > .955 * zm); i1 = min(c.n - 1, i1 + int(.35 * c.fps))
        R2, h2 = section(rig, R, H, i0, i1, c.fps, 1.4, i1, i1); h2[:, 2] = np.maximum(h2[:, 2], .115 * k + .02 * k * (tag == 'f')); P0 = rig.fk(frame(R2, 0), h2[0]); hd = P0['head'] - P0['hips']
        acts[name] = apply(arm, rig, name, R2, h2); info[tag + 'x'], info[tag + 'z'] = round(float(-h2[0, 0]), 4), round(float(-h2[0, 1]), 4); info[tag + 'a'] = round(math.degrees(math.atan2(-hd[0], -hd[1])), 2); info[tag + 't'] = round((len(h2) - 1) / 30, 3); log(f'mocap {name} {f} frames {i0}-{i1} {info[tag + "t"]}s')
    c = L('144_20'); R, H, ra = retarget(c, rig, arm_out=0); ground(c, rig, R, H, 0, ra, thr_v=.4); P = [rig.fk(frame(R, i), H[i]) for i in range(c.n)]
    for s, name in (('R', 'PunchR'), ('L', 'PunchL')):
        ext = np.array([(p['hand.' + s] - p['upperarm.' + s]) @ (-(R['chest'][i] @ rig.rest['chest'].T)[:, 1]) for i, p in enumerate(P)]); ok = (H[:, 2] > .88 * np.percentile(H[:, 2], 90)); ext = np.where(ok, ext, -1); m = int(.4 * c.fps); pk = m + int(np.argmax(ext[m:-m])); a, b = pk - int(.30 * c.fps), pk + int(.34 * c.fps)
        R2, h2 = section(rig, R, H, a, b, c.fps, 1.15, a, a); h2[:, :2] *= .35; acts[name] = apply(arm, rig, name, R2, h2); log(f'mocap {name} peak {pk} reach {ext[pk]:.2f}')
    return acts, info

def stretch(R, h, f):
    """Plays a loop slower by spreading its keys (resampled)."""
    n = len(h) - 1; m = int(round(n * f)); idx = np.arange(m + 1) * n / m; out = {}
    for b in BONES: out[b] = np.array([np.array(Matrix(R[b][int(i)].tolist()).to_quaternion().slerp(Matrix(R[b][min(n, int(i) + 1)].tolist()).to_quaternion(), i - int(i)).to_matrix()) for i in idx])
    return out, np.array([h[int(i)] * (1 - (i - int(i))) + h[min(n, int(i) + 1)] * (i - int(i)) for i in idx])
