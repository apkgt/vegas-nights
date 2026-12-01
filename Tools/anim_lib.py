# Motion for the people of Vegas Nights, part 1: the mathematics. Takes motion-capture clips (read by mocap.py), moves them onto one of the
# people's skeletons, finds clean loops, plants the feet, keeps the hands out of the body. Only numpy, so it runs inside or outside Blender.
# Everything is in Blender's axes: x to the character's left, -y forward, z up. A pose is one rotation per bone, measured from the rest pose
# (D, in the model's axes, so it does not depend on how a bone is rolled), and the position of the hips.
import math, warnings, numpy as np
warnings.filterwarnings("ignore", category=RuntimeWarning)      # empty frames are expected where a foot is in the air

BONES = ['hips', 'spine', 'chest', 'neck', 'head', 'upperarm.L', 'forearm.L', 'hand.L', 'upperarm.R', 'forearm.R', 'hand.R', 'thigh.L', 'shin.L', 'foot.L', 'thigh.R', 'shin.R', 'foot.R']
IX = {n: i for i, n in enumerate(BONES)}
PAR = [-1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15]
MIR = [0, 1, 2, 3, 4, 8, 9, 10, 5, 6, 7, 14, 15, 16, 11, 12, 13]
HIPS, SPINE, CHEST, NECK, HEAD, UL, FL, HL, UR, FR, HR, TL, SL, OL, TR, SR, OR = range(17)
LEG = {'L': (TL, SL, OL), 'R': (TR, SR, OR)}; ARM = {'L': (UL, FL, HL), 'R': (UR, FR, HR)}
SRC = {'hips': 'Hips', 'spine': 'LowerBack', 'chest': 'Spine1', 'neck': 'Neck1', 'head': 'Head'}; SEG = {}
for s_, S_ in (('L', 'Left'), ('R', 'Right')):
    SRC.update({'upperarm.' + s_: S_ + 'Arm', 'forearm.' + s_: S_ + 'ForeArm', 'hand.' + s_: S_ + 'Hand', 'thigh.' + s_: S_ + 'UpLeg', 'shin.' + s_: S_ + 'Leg', 'foot.' + s_: S_ + 'Foot'})
    SEG.update({'upperarm.' + s_: (S_ + 'Arm', S_ + 'ForeArm'), 'forearm.' + s_: (S_ + 'ForeArm', S_ + 'Hand'), 'thigh.' + s_: (S_ + 'UpLeg', S_ + 'Leg'), 'shin.' + s_: (S_ + 'Leg', S_ + 'Foot')})

# ------------------------------------------------------------------ rotations
def qmul(a, b):
    a, b = np.asarray(a), np.asarray(b); w = a[..., 0] * b[..., 0] - a[..., 1] * b[..., 1] - a[..., 2] * b[..., 2] - a[..., 3] * b[..., 3]; x = a[..., 0] * b[..., 1] + a[..., 1] * b[..., 0] + a[..., 2] * b[..., 3] - a[..., 3] * b[..., 2]
    y = a[..., 0] * b[..., 2] - a[..., 1] * b[..., 3] + a[..., 2] * b[..., 0] + a[..., 3] * b[..., 1]; z = a[..., 0] * b[..., 3] + a[..., 1] * b[..., 2] - a[..., 2] * b[..., 1] + a[..., 3] * b[..., 0]; return np.stack([w, x, y, z], -1)
def qinv(a): return np.asarray(a) * np.array([1., -1, -1, -1])
def qnorm(a): return a / np.maximum(1e-12, np.linalg.norm(a, axis=-1, keepdims=True))
def qrot(q, v):
    q = np.asarray(q); v = np.asarray(v); u = q[..., 1:]; w = q[..., :1]; t = 2 * np.cross(u, v); return v + w * t + np.cross(u, t)
def q2m(q):
    w, x, y, z = np.moveaxis(np.asarray(q), -1, 0); return np.stack([np.stack([1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], -1), np.stack([2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], -1), np.stack([2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)], -1)], -2)
def m2q(m):
    m = np.asarray(m); t = np.empty(m.shape[:-2] + (4,)); K = np.empty(m.shape[:-2] + (4, 4)); m00, m01, m02, m10, m11, m12, m20, m21, m22 = [m[..., i, j] for i in range(3) for j in range(3)]
    # four ways to take the root; the largest one is the safe one
    d = np.stack([1 + m00 + m11 + m22, 1 + m00 - m11 - m22, 1 - m00 + m11 - m22, 1 - m00 - m11 + m22], -1); k = d.argmax(-1); s = np.sqrt(np.maximum(1e-12, np.take_along_axis(d, k[..., None], -1)[..., 0])) * 2
    c = [np.stack([.25 * s * s / s, (m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s], -1), np.stack([(m21 - m12) / s, .25 * s, (m01 + m10) / s, (m02 + m20) / s], -1), np.stack([(m02 - m20) / s, (m01 + m10) / s, .25 * s, (m12 + m21) / s], -1), np.stack([(m10 - m01) / s, (m02 + m20) / s, (m12 + m21) / s, .25 * s], -1)]
    return qnorm(np.choose(k[..., None], c))
def qaa(ax, a):
    ax = np.asarray(ax, float); ax = ax / np.maximum(1e-12, np.linalg.norm(ax, axis=-1, keepdims=True)); a = np.asarray(a, float)[..., None] * .5; return np.concatenate([np.cos(a) * np.ones(ax.shape[:-1] + (1,)), np.sin(a) * ax], -1)
def qfromto(a, b):
    """Smallest rotation that takes direction a to direction b."""
    a = a / np.maximum(1e-9, np.linalg.norm(a, axis=-1, keepdims=True)); b = b / np.maximum(1e-9, np.linalg.norm(b, axis=-1, keepdims=True)); c = (a * b).sum(-1, keepdims=True); v = np.cross(a, b); q = np.concatenate([1 + c, v], -1)
    bad = (c[..., 0] < -.99999)
    if np.any(bad): o = np.where(np.abs(a[..., :1]) < .8, np.array([1., 0, 0]), np.array([0, 1., 0])); q = np.where(bad[..., None], np.concatenate([np.zeros_like(c), np.cross(a, o)], -1), q)
    return qnorm(q)
def qlog(q):
    """Rotation vector (radians)."""
    q = np.where(q[..., :1] < 0, -q, q); n = np.linalg.norm(q[..., 1:], axis=-1, keepdims=True); a = 2 * np.arctan2(n, q[..., :1]); return np.where(n > 1e-8, q[..., 1:] / np.maximum(n, 1e-12) * a, 2 * q[..., 1:])
def qexp(v):
    a = np.linalg.norm(v, axis=-1, keepdims=True); return np.concatenate([np.cos(a / 2), np.where(a > 1e-8, np.sin(a / 2) / np.maximum(a, 1e-12), .5) * v], -1)
def qslerp(a, b, t):
    d = (a * b).sum(-1, keepdims=True); b = np.where(d < 0, -b, b); return qnorm(qmul(a, qexp(qlog(qmul(qinv(a), b)) * np.asarray(t)[..., None] if np.ndim(t) else qlog(qmul(qinv(a), b)) * t)))
def qcont(q):
    """Same signs along the time axis (axis 0)."""
    q = q.copy()
    for i in range(1, len(q)): s = (q[i] * q[i - 1]).sum(-1, keepdims=True) < 0; q[i] = np.where(s, -q[i], q[i])
    return q
def qmirror(q): return q * np.array([1., 1, -1, -1])          # across the plane x = 0
def yawq(a): return qaa(np.broadcast_to(np.array([0, 0, 1.]), np.shape(a) + (3,)), a)
def smooth(x, n, wrap=False):
    """Gaussian smoothing along axis 0, n = standard deviation in frames."""
    if n <= 0: return x
    r = int(math.ceil(n * 3)); k = np.exp(-.5 * (np.arange(-r, r + 1) / n) ** 2); k /= k.sum(); sh = x.shape; y = x.reshape(len(x), -1); p = np.concatenate([y[-r:], y, y[:r]]) if wrap else np.pad(y, ((r, r), (0, 0)), mode='edge'); return np.stack([np.convolve(p[:, i], k, 'valid') for i in range(y.shape[1])], 1).reshape(sh)
def qsmooth(q, n, wrap=False): return qnorm(smooth(qcont(q), n, wrap)) if n > 0 else q
def sstep(a, b, x): t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def rotd(a, b): return q2m(qfromto(np.asarray(a, float), np.asarray(b, float)))

# ------------------------------------------------------------------ the skeleton of one model
class Rig:
    """rest heads of the bones, limb lengths, sole points, and how thick the body is (so that hands stay outside)"""
    def __init__(self, head, V=None, W=None, like=None):
        self.head = np.asarray(head, float); self.off = np.array([self.head[i] - self.head[PAR[i]] if PAR[i] >= 0 else self.head[0] for i in range(17)]); self.k = self.head[HEAD][2] / 1.6222
        self.l1 = np.linalg.norm(self.off[SL]); self.l2 = np.linalg.norm(self.off[OL]); self.leg = self.l1 + self.l2; self.a1 = np.linalg.norm(self.off[FL]); self.a2 = np.linalg.norm(self.off[HL]); self.sole = {}
        if V is None: return
        for s, b in (('L', OL), ('R', OR)):
            q = V[W[:, b] > .5]; lo = q[q[:, 2] < .03 * self.k]; y0, y1 = lo[:, 1].max(), lo[:, 1].min(); L = y0 - y1
            def at(t, w=.03):
                yy = y0 - L * t; m = np.abs(lo[:, 1] - yy) < w * self.k; return np.array([(lo[m, 0].max() + lo[m, 0].min()) / 2, yy, 0.0]) - self.head[b]
            self.sole[s] = dict(heel=at(.06), ball=at(.70), roll=at(.74), toe=at(.93), tip=at(.97), L=L); self.sole[s]['tip'][2] += .012 * self.k; d = self.sole[s]['ball'] - self.sole[s]['heel']; self.sole[s]['yaw0'] = math.atan2(d[1], d[0]) + math.pi / 2      # shoes turn up a little at the toes, and point outwards
        # half width of trunk and thighs (rest pose) by height, for keeping arms clear: without arms and hands
        armw = W[:, [UL, FL, HL, UR, FR, HR]].sum(1); t = V[armw < .05]; zs = np.arange(.45, 1.55, .025) * self.k; self.zs = zs; self.wid = np.array([np.abs(t[np.abs(t[:, 2] - z) < .02][:, 0]).max() if (np.abs(t[:, 2] - z) < .02).any() else .1 for z in zs]); self.dep = np.array([(t[np.abs(t[:, 2] - z) < .02][:, 1].min(), t[np.abs(t[:, 2] - z) < .02][:, 1].max()) if (np.abs(t[:, 2] - z) < .02).any() else (-.1, .1) for z in zs])
        self.thick_thigh = np.percentile(np.linalg.norm((V[W[:, TL] > .9] - self.head[TL])[:, :2] - ((V[W[:, TL] > .9] - self.head[TL])[:, 2:3] * (self.off[SL] / self.off[SL][2])[:2]), axis=1), 90)
    def fk(self, D, H):
        """World positions (F,17,3) for world rotations D (F,17,4) and hips H (F,3)."""
        P = np.empty(D.shape[:-1] + (3,)); P[..., 0, :] = H
        for b in range(1, 17): P[..., b, :] = P[..., PAR[b], :] + qrot(D[..., PAR[b], :], self.off[b])
        return P
    def pt(self, D, P, b, local): return P[..., b, :] + qrot(D[..., b, :], local)

def two_bone(a, b, c, t, pole=None):
    """Moves the end of the chain a-b-c to t. Returns rotations (world) for the two segments and how far short it fell."""
    l1 = np.linalg.norm(b - a, axis=-1, keepdims=True); l2 = np.linalg.norm(c - b, axis=-1, keepdims=True); d = t - a; dl = np.linalg.norm(d, axis=-1, keepdims=True); u = d / np.maximum(dl, 1e-9); D = np.minimum(dl, (l1 + l2) * .9985); D = np.maximum(D, np.abs(l1 - l2) + .002)
    p = (b - a) if pole is None else pole; p = p - u * (p * u).sum(-1, keepdims=True); n = np.linalg.norm(p, axis=-1, keepdims=True); fb = np.array([0, -1., 0]); fb = fb - u * (fb * u).sum(-1, keepdims=True); p = np.where(n > 1e-4, p / np.maximum(n, 1e-9), fb / np.maximum(np.linalg.norm(fb, axis=-1, keepdims=True), 1e-9))
    x = (l1 * l1 - l2 * l2 + D * D) / (2 * D); h = np.sqrt(np.maximum(0, l1 * l1 - x * x)); nb = a + u * x + p * h; nc = a + u * D; q1 = qfromto(b - a, nb - a); q2 = qmul(qfromto(qrot(q1, c - b), nc - nb), q1); return q1, q2, (dl - D)[..., 0]

def knee_pole(Dt, a, b, c):
    """Knees bend forwards: the front of the thigh, mixed with where the knee already points when it is clearly bent."""
    f = qrot(Dt, np.array([0, -1., 0])); u = c - a; u = u / np.maximum(1e-9, np.linalg.norm(u, axis=-1, keepdims=True)); k = b - a; k = k - u * (k * u).sum(-1, keepdims=True); f = f - u * (f * u).sum(-1, keepdims=True); f = f / np.maximum(1e-9, np.linalg.norm(f, axis=-1, keepdims=True)); w = sstep(.02, .09, (k * f).sum(-1))[..., None]; n = k / np.maximum(1e-9, np.linalg.norm(k, axis=-1, keepdims=True)); p = n * w + f * (1 - w); return p / np.maximum(1e-9, np.linalg.norm(p, axis=-1, keepdims=True))

class Anim:
    """D (F,17,4) world rotations from rest, H (F,3) hips, fps."""
    def __init__(self, D, H, fps): self.D, self.H, self.fps = D, H, fps
    def __len__(self): return len(self.H)
    def cut(self, a, b): return Anim(self.D[a:b].copy(), self.H[a:b].copy(), self.fps)
    def copy(self): return Anim(self.D.copy(), self.H.copy(), self.fps)
    def local(self):
        """Rotation of every bone relative to its parent."""
        d = self.D.copy()
        for b in range(1, 17): d[:, b] = qmul(qinv(self.D[:, PAR[b]]), self.D[:, b])
        return d
    @staticmethod
    def of_local(d, H, fps):
        D = d.copy()
        for b in range(1, 17): D[:, b] = qmul(D[:, PAR[b]], d[:, b])
        return Anim(qnorm(D), H, fps)
    def turned(self, yaw, about=(0, 0)):
        q = yawq(np.float64(yaw)); o = np.array([about[0], about[1], 0.]); return Anim(qmul(q, self.D), qrot(q, self.H - o) + o, self.fps)
    def mirrored(self):
        D = qmirror(self.D[:, MIR]); H = self.H * np.array([-1., 1, 1]); return Anim(D, H, self.fps)
    def resample(self, t):
        """At times t (in frames, fractional)."""
        t = np.clip(np.asarray(t, float), 0, len(self) - 1); i = np.minimum(t.astype(int), len(self) - 2) if len(self) > 1 else np.zeros(len(t), int); f = t - i; D = qslerp(self.D[i], self.D[np.minimum(i + 1, len(self) - 1)], np.repeat(f[:, None], 17, 1)); H = self.H[i] * (1 - f[:, None]) + self.H[np.minimum(i + 1, len(self) - 1)] * f[:, None]; return D, H
    def at_fps(self, fps): n = int(round((len(self) - 1) / self.fps * fps)); D, H = self.resample(np.arange(n + 1) * self.fps / fps); return Anim(D, H, fps)
    def faster(self, k): n = max(2, int(round((len(self) - 1) / k))); D, H = self.resample(np.linspace(0, len(self) - 1, n + 1)); return Anim(D, H, self.fps)
    def heading(self):
        f = qrot(self.D[:, HIPS], np.array([0, -1., 0])); return np.unwrap(np.arctan2(f[:, 1], f[:, 0])) + math.pi / 2        # 0 = facing -y

def retarget(clip, rig, i0=0, i1=None, arm_out=5, wrist=.45, sm=1.5, feet='rot'):
    """Frames i0..i1 of a motion-capture clip on our skeleton (standing on nothing yet)."""
    i1 = clip.n if i1 is None else min(i1, clip.n); F = i1 - i0; D = np.empty((F, 17, 4))
    def src(n): return m2q(clip.R[n][i0:i1] @ clip.T[n].T)
    for b, n in enumerate(BONES):
        s = SRC[n]; q = src(s)
        if n in SEG:
            p, e = SEG[n]; d = clip.TP[e] - clip.TP[p]; ch = {UL: FL, UR: FR, FL: HL, FR: HR, TL: SL, TR: SR, SL: OL, SR: OR}[b]; q = qmul(q, qfromto(rig.off[ch], d))
        D[:, b] = q
    for s, S in (('L', 'Left'), ('R', 'Right')):                 # hands: some of the wrist, never more than 40 degrees
        u, f, h = ARM[s]; rel = qlog(qmul(qinv(src(S + 'ForeArm')), src(S + 'Hand'))) * wrist; n = np.linalg.norm(rel, axis=-1, keepdims=True); rel = rel * np.minimum(1, math.radians(40) / np.maximum(n, 1e-6)); a = qfromto(rig.off[h], clip.TP[S + 'Hand'] - clip.TP[S + 'ForeArm']); D[:, h] = qmul(D[:, f], qmul(qinv(a), qmul(qexp(smooth(rel, 3)), a)))
    if feet == 'pos':                                            # feet from where the toes are (some clips have broken foot rotations)
        for s, S in (('L', 'Left'), ('R', 'Right')):
            base = src(S + 'Leg'); d = clip.P[S + 'ToeBase'][i0:i1] - clip.P[S + 'Foot'][i0:i1]; D[:, LEG[s][2]] = qmul(qfromto(qrot(base, clip.TP[S + 'ToeBase'] - clip.TP[S + 'Foot']), d), base)
    ratio = rig.leg / (np.linalg.norm(clip.TP['LeftLeg'] - clip.TP['LeftUpLeg']) + np.linalg.norm(clip.TP['LeftFoot'] - clip.TP['LeftLeg'])); H = clip.P['Hips'][i0:i1] * ratio; H = H - np.array([H[0, 0], H[0, 1], 0.])
    if sm: D = qsmooth(D, sm); H = smooth(H, sm)
    if arm_out:
        for s, sg in (('L', 1), ('R', -1)):
            u, f, h = ARM[s]; ax = qrot(D[:, CHEST], np.array([0, 1., 0])); down = -qrot(D[:, u], rig.off[f] / rig.a1)[:, 2]; w = np.clip((down - .2) / .6, 0, 1); M = qaa(ax, -sg * math.radians(arm_out) * w)
            for b in (u, f, h): D[:, b] = qmul(M, D[:, b])
    return Anim(qcont(D), H, clip.fps), ratio

def untilt(A, rig, head_pitch=None, head_yaw=True, trunk=None, amount=1.0):
    """Mocap performers' heads are often off level by a constant: turn the mean of the head back to level (and neck half of it)."""
    f = qrot(A.D[:, HEAD], np.array([0, -1., 0])); hp = qrot(A.D[:, CHEST], np.array([0, -1., 0])); pitch = np.arcsin(np.clip(f[:, 2], -1, 1)); yaw = np.angle(np.exp(1j * (np.arctan2(f[:, 1], f[:, 0]) - np.arctan2(hp[:, 1], hp[:, 0])))); want = 0.0 if head_pitch is None else math.radians(head_pitch); dp = (want - np.median(pitch)) * amount; dy = -np.median(yaw) * amount if head_yaw else 0.0
    up = qrot(A.D[:, HEAD], np.array([1., 0, 0])); roll = np.arcsin(np.clip(up[:, 2], -1, 1)); dr = -np.median(roll) * amount
    for b, w in ((NECK, .5), (HEAD, 1.0)):
        fw = np.stack([f[:, 0], f[:, 1], np.zeros(len(f))], 1); fw /= np.maximum(1e-6, np.linalg.norm(fw, axis=1, keepdims=True)); side = np.cross(fw, np.array([0, 0, 1.])); A.D[:, b] = qmul(qaa(side, np.full(len(f), dp * w)), qmul(qaa(fw, np.full(len(f), dr * w)), qmul(yawq(np.full(len(f), dy * w)), A.D[:, b])))
    return math.degrees(dp), math.degrees(dy), math.degrees(dr)

# ------------------------------------------------------------------ feet
def contacts(clip, i0, i1, thr_v=.55, thr_z=.07, ratio=1.0):
    """When each foot carries weight, from the performer's own toes and ankles: {'L': (ball, heel), 'R': ...}"""
    out = {}
    for s, S in (('L', 'Left'), ('R', 'Right')):
        r = []
        for j, dz, dv in (('ToeBase', thr_z, 1.0), ('Foot', thr_z * .85, 1.0)):
            q = clip.P[S + j][i0:i1]; g = np.percentile(q[:, 2], 5); v = np.linalg.norm(np.gradient(q, axis=0), axis=1) * clip.fps; c = (v < thr_v * dv) & (q[:, 2] < g + dz); n = max(3, int(.035 * clip.fps) | 1); r.append(np.convolve(c.astype(float), np.ones(n) / n, 'same') > .5)
        out[s] = (r[0], r[1])
    return out

def runs(c, least):
    out, i, F = [], 0, len(c)
    while i < F:
        if c[i]:
            j = i
            while j + 1 < F and c[j + 1]: j += 1
            if j - i + 1 >= least: out.append((i, j))
            i = j + 1
        else: i += 1
    return out

def foot_angles(D, sole):
    """Pitch (toes up +) and roll (outer... left edge up +) of the sole, and its yaw (0 = towards -y)."""
    v = qrot(D, sole['ball'] - sole['heel']); v = v / np.linalg.norm(v, axis=-1, keepdims=True); flat0 = math.asin((sole['ball'] - sole['heel'])[2] / np.linalg.norm(sole['ball'] - sole['heel'])); pitch = np.arcsin(np.clip(v[..., 2], -1, 1)) - flat0; l = qrot(D, np.array([1., 0, 0])); fw = np.stack([v[..., 0], v[..., 1], 0 * v[..., 0]], -1); yaw = np.unwrap(np.arctan2(v[..., 1], v[..., 0]), axis=0) + math.pi / 2; roll = np.arcsin(np.clip(l[..., 2], -1, 1)); return pitch, roll, yaw

def own_contacts(A, rig, thr_v=.6, z=.03, close=.03):
    """Contacts from our own soles: low and nearly standing still."""
    P = rig.fk(A.D, A.H); out = {}
    for s in 'LR':
        o = LEG[s][2]; so = rig.sole[s]; r = []
        for q in ('roll', 'heel'):
            p = P[:, o] + qrot(A.D[:, o], so[q]); v = np.linalg.norm(np.gradient(p, axis=0), axis=1) * A.fps; c = (p[:, 2] < z * rig.k) & (v < thr_v); n = max(1, int(close * A.fps)); d = np.convolve(c.astype(float), np.ones(2 * n + 1), 'same') > .5; e = np.convolve(d.astype(float), np.ones(2 * n + 1), 'same') > 2 * n + .5; r.append(e | c)
        out[s] = (r[0], r[1])
    return out

def level_soles(A, rig, con):
    """Flat must mean flat: takes the mocap shoes' constant pitch and roll away, and puts the standing feet on the floor."""
    zs = []
    for s in 'LR':
        o = LEG[s][2]; so = rig.sole[s]; ball, heel = con[s]; fl = ball & heel
        if fl.sum() < 4: fl = ball
        if fl.sum() < 4: continue
        for _ in range(2):
            pitch, roll, yaw = foot_angles(A.D[:, o], so); fwd = np.stack([np.cos(yaw - math.pi / 2), np.sin(yaw - math.pi / 2), 0 * yaw], 1); side = np.cross(fwd, np.array([0, 0, 1.])); A.D[:, o] = qmul(qaa(fwd, np.full(len(A), -np.median(roll[fl]))), qmul(qaa(side, np.full(len(A), -np.median(pitch[fl]))), A.D[:, o]))
        P = rig.fk(A.D, A.H); zs.append((P[:, o] + qrot(A.D[:, o], so['roll']))[fl, 2])
    if zs: A.H[:, 2] -= np.median(np.concatenate(zs))

def contact_point(so, pitch):
    """Where the sole touches the floor: the heel with the toes up; from the ball towards the toes as the heel comes up."""
    wh = sstep(0, math.radians(1.0), np.clip(pitch, 0, None))[..., None]; wt = sstep(math.radians(8), math.radians(52), np.clip(-pitch, 0, None))[..., None]; return so['heel'] * wh + (so['roll'] * (1 - wt) + so['toe'] * wt) * (1 - wh)

def plant(A, rig, con=None, thr_v=.6, z=.03, least=.05, flat_deg=8, lock_yaw=1.0, settle=True, hip_smooth=.05, keep=None):
    """Feet stand still while they carry weight, roll over heel and ball, never sink into the floor; the hips come down when a leg is too short."""
    F = len(A); fps = A.fps; D, H = A.D, A.H; tgt = {}; newrot = {}; stance = {}
    if con is None: con = own_contacts(A, rig, thr_v, z)
    for s in 'LR':
        t, sn, o = LEG[s]; so = rig.sole[s]; ball, heel = con[s]; pitch, roll, yaw = foot_angles(D[:, o], so); P = rig.fk(D, H); an = P[:, o]; e = np.zeros((F, 3)); known = np.zeros(F, bool); rot = D[:, o].copy(); st = []
        for (a, b) in runs(ball | heel, max(2, int(least * fps))):
            i = np.arange(a, b + 1); f = (ball & heel)[i]; m = i[f] if f.sum() > 1 else i; ry = float(np.median(yaw[m])); fb = yawq(np.float64(ry - so['yaw0']))
            # where the footprint is: the flat sole that explains the contacts best
            fr = np.where((ball & ~heel)[i][:, None], so['roll'], np.where((heel & ~ball)[i][:, None], so['heel'], (so['roll'] + so['heel']) / 2)); cp = an[i] + qrot(D[i, o], fr) - qrot(fb, (fr - so['roll']) * np.array([1., 1, 0])); w = np.where((ball & heel)[i], 1.0, .35)[:, None]; ref = (cp * w).sum(0) / w.sum(); ref[2] = 0
            p = pitch[i]; lp, ln = math.radians(flat_deg * .6), math.radians(flat_deg * .4); pf = np.where(p > 0, np.maximum(0, p - lp * (1 - sstep(lp, lp * 4, p))), np.minimum(0, p + ln * (1 - sstep(ln, ln * 5, -p)))); pf = smooth(pf, .018 * fps); wy = lock_yaw; dy = (ry - yaw[i]) * wy; fwd = np.stack([np.cos(yaw[i] - math.pi / 2), np.sin(yaw[i] - math.pi / 2), 0 * i], 1); side = np.cross(fwd, np.array([0, 0, 1.])); r = qmul(yawq(dy), qmul(qaa(fwd, -roll[i]), qmul(qaa(side, pf - p), D[i, o])))
            c = contact_point(so, pf); floor = ref + qrot(fb, (c - so['roll']) * np.array([1., 1, 0])); e[i] = floor - qrot(r, c) - an[i]; known[i] = True; rot[i] = r; st.append((a, b))
        stance[s] = st; tgt[s] = (e, known); newrot[s] = rot
    # the floor of a recording is never quite level: the hips follow what the standing feet say, slowly
    ez = np.full((2, F), np.nan)
    for j, s in enumerate('LR'): ez[j, tgt[s][1]] = tgt[s][0][tgt[s][1], 2]
    ok = np.isfinite(ez).any(0); dz = np.zeros(F)
    if settle and ok.any():
        with np.errstate(all='ignore'): m = np.nanmean(ez, axis=0)
        x = np.nonzero(ok)[0]; m = np.interp(np.arange(F), x, m[x]); dz = smooth(m, min(.30 * fps, F / 3)); H[:, 2] += dz
    P = rig.fk(D, H); want = {}
    for s in 'LR':
        t, sn, o = LEG[s]; so = rig.sole[s]; e, known = tgt[s]; e = e.copy(); e[known, 2] -= dz[known]; dr = qlog(qmul(newrot[s], qinv(D[:, o]))); dr[~known] = 0
        if known.any():
            k = np.nonzero(known)[0]
            for i0, i1 in zip(k[:-1], k[1:]):                # in between: from one footprint's correction to the next one's
                if i1 - i0 > 1:
                    g = i1 - i0; j = np.arange(i0 + 1, i1); x = ((j - i0) / g)[:, None]; m0 = np.clip((e[i0] - e[max(0, i0 - 1)]) * (known[max(0, i0 - 1)]) * g * .5, -.06, .06); m1 = np.clip((e[min(F - 1, i1 + 1)] - e[i1]) * known[min(F - 1, i1 + 1)] * g * .5, -.06, .06); e[j] = (2 * x ** 3 - 3 * x ** 2 + 1) * e[i0] + (x ** 3 - 2 * x ** 2 + x) * m0 + (-2 * x ** 3 + 3 * x ** 2) * e[i1] + (x ** 3 - x ** 2) * m1; n = max(1.0, min(.16 * fps, (i1 - i0) * .5)); dr[j] = dr[i0] * (1 - sstep(0, 1, (j - i0) / n))[:, None] + dr[i1] * (1 - sstep(0, 1, (i1 - j) / n))[:, None]
            e[:k[0]] = e[k[0]]; e[k[-1] + 1:] = e[k[-1]]
        an = P[:, o] + e; r = qmul(qexp(dr), D[:, o]); low = np.minimum.reduce([(an + qrot(r, so[q]))[:, 2] for q in ('heel', 'roll', 'toe', 'tip')]); clr = np.full(F, -1.0)
        if known.any():
            for i0, i1 in zip(k[:-1], k[1:]):
                if i1 - i0 > 1: j = np.arange(i0 + 1, i1); w0 = sstep(0, .055 * fps, j - i0); w1 = sstep(0, .055 * fps, i1 - j); clr[j] = np.minimum(min(0, low[i0]) * (1 - w0) + .018 * rig.k * w0, min(0, low[i1]) * (1 - w1) + .018 * rig.k * w1)
        lift = np.maximum(0, clr - low) * ~known; sm = smooth(lift, .014 * fps); an[:, 2] += np.where(known, 0, np.maximum(lift, sm * (clr > .004))); want[s] = an; D[:, o] = r
    # reach: the hips come down (smoothly) where a leg would have to be longer than it is
    need = np.zeros(F)
    for s in 'LR':
        t = LEG[s][0]; d = want[s] - P[:, t]; Lm = rig.leg * .9965; hz = np.minimum(np.linalg.norm(d[:, :2], axis=1), Lm * .98); need = np.maximum(need, np.maximum(0, -d[:, 2] - np.sqrt(Lm * Lm - hz * hz)))
    n = max(1, int(hip_smooth * fps))
    if need.max() > 1e-4: m = np.array([need[max(0, i - n):i + n + 1].max() for i in range(F)]); H[:, 2] -= smooth(m, max(1, n * .7))
    P = rig.fk(D, H); short = {}
    for s in 'LR':
        t, sn, o = LEG[s]; q1, q2, sh = two_bone(P[:, t], P[:, sn], P[:, o], want[s], knee_pole(D[:, t], P[:, t], P[:, sn], P[:, o])); D[:, t] = qmul(q1, D[:, t]); D[:, sn] = qmul(q2, D[:, sn]); short[s] = float(sh.max())
    A.D = qcont(qnorm(D)); return dict(stance=stance, dz=float(np.abs(dz).max()), need=float(need.max()), short=short, con=con)

def slide(A, rig, speed=0.0, fps=None):
    """How far (cm) a foot slips over the floor per step while it carries weight, when the body travels towards -y at this speed (rolling over the sole does not count), and how deep it sinks (cm)."""
    fps = fps or A.fps; out = {}; n = len(A); B = loop3(A, speed); P = rig.fk(B.D, B.H)
    for s in 'LR':
        o = LEG[s][2]; so = rig.sole[s]; pitch, roll, yaw = foot_angles(B.D[:, o], so); c = contact_point(so, pitch); q = P[:, o] + qrot(B.D[:, o], c); z = q[:, 2]; low = np.minimum((P[:, o] + qrot(B.D[:, o], so['heel']))[:, 2], z); fb = yawq(yaw - so['yaw0']); steps, cur = [], 0.0
        for i in range(n, 2 * n):
            if z[i] < .003 and z[i + 1] < .003 and abs(pitch[i + 1] - pitch[i]) < .35: dc = (c[i + 1] - c[i]) * np.array([1., 1, 0]); cur += np.linalg.norm((q[i + 1] - q[i] - qrot(fb[i], dc))[:2]) if np.linalg.norm(dc) < .06 else 0
            elif cur: steps.append(cur); cur = 0.0
        if cur: steps.append(cur)
        out[s] = (100 * max(steps) if steps else 0.0, 100 * float(low[n:2 * n].min()))
    return out

# ------------------------------------------------------------------ loops
def pose_vec(A, rig):
    P = rig.fk(A.D, np.zeros((len(A), 3))); y = -A.heading(); q = yawq(y)[:, None]; P = qrot(q, P); return np.concatenate([P[:, [SL, SR, OL, OR, FL, FR, HL, HR, HEAD]].reshape(len(A), -1), A.H[:, 2:3] * .7], 1)
def find_loop(A, rig, tmin, tmax, lo=0, hi=None, feet=0.0, step=2, starts=None, cost=None, speed=None):
    V = pose_vec(A, rig); dV = np.gradient(V, axis=0) * A.fps * .06; F = len(A) if hi is None else min(len(A), hi); best = None; a_ = range(lo, F - int(tmin * A.fps), step) if starts is None else [s for s in starts if lo <= s < F - int(tmin * A.fps)]
    for a in a_:
        b = np.arange(a + int(tmin * A.fps), min(F - 1, a + int(tmax * A.fps)) + 1)
        if len(b) == 0: continue
        c = np.linalg.norm(V[b] - V[a], axis=1) + np.linalg.norm(dV[b] - dV[a], axis=1)
        if feet: c = c + feet * np.linalg.norm(A.H[b, :2] - A.H[a, :2], axis=1)
        if cost is not None: c = c + (cost[b] - cost[a]) / (b - a)
        if speed is not None: c = c + speed[1] * np.abs(np.linalg.norm(A.H[b, :2] - A.H[a, :2], axis=1) / ((b - a) / A.fps) - speed[0])
        j = int(c.argmin())
        if best is None or c[j] < best[0]: best = (float(c[j]), a, int(b[j]))
    return best

def cycle(A, a, b, n, travel=True):
    """Frames a..b as a seamless loop of n frames that walks towards -y in place (frame n would be frame 0 again). Returns the loop and its speed."""
    T = (b - a) / A.fps; D, H = A.resample(a + np.arange(n + 1) * (b - a) / n); d = H[-1, :2] - H[0, :2]
    if travel: yaw = -math.pi / 2 - math.atan2(d[1], d[0])
    else: f = qrot(D[:, HIPS], np.array([0, -1., 0])).mean(0); yaw = -math.pi / 2 - math.atan2(f[1], f[0])
    q = yawq(np.float64(yaw)); D = qmul(q, D); H = qrot(q, H); t = np.arange(n + 1) / n
    e = qlog(qmul(D[0], qinv(D[-1]))); D = np.stack([qmul(qexp(e * x), D[i]) for i, x in enumerate(t)]); tr = H[-1] - H[0]; H = H - H[0] * np.array([1, 1, 0]) - tr * t[:, None]; H[:, :2] -= H[:-1, :2].mean(0); return Anim(qcont(D)[:n], H[:n], n / T), float(np.linalg.norm(d) / T)
def crossfaded(A, a, b, n, fade, travel=False):
    """A long loop (standing): the last `fade` seconds blend into what came before frame a."""
    T = (b - a) / A.fps; t = a + np.arange(n) * (b - a) / n; D, H = A.resample(t); w = sstep(0, 1, (np.arange(n) - (n - fade * n / T)) / (fade * n / T)); pre = np.maximum(0, t - (b - a)); D2, H2 = A.resample(pre); y = A.heading(); dy = y[min(b, len(y) - 1)] - y[a]; o2 = A.H[a]; ob = A.H[b]
    q = yawq(np.float64(dy)); D2 = qmul(q, D2); H2 = qrot(q, H2 - o2) + ob; D = qslerp(D, D2, np.repeat(w[:, None], 17, 1)); H = H * (1 - w[:, None]) + H2 * w[:, None]; f = qrot(D[:, HIPS], np.array([0, -1., 0])).mean(0); q = yawq(np.float64(-math.pi / 2 - math.atan2(f[1], f[0]))); D = qmul(q, D); H = qrot(q, H); tr = H[0] - (H[-1] + (H[-1] - H[-2]))
    H = H + tr * (np.arange(n) / n)[:, None] ; H[:, :2] -= H[:, :2].mean(0); return Anim(qcont(D), H, n / T)
def rolled(A, k): return Anim(np.roll(A.D, -k, 0), np.roll(A.H, -k, 0), A.fps)
def symmetric(A, amt=.5):
    """Evens out the limp every real person has a little of: mixes the loop with its own mirror image half a cycle later."""
    n = len(A)
    if n % 2 or amt <= 0: return A
    M = A.mirrored(); M = rolled(M, n // 2); D = qslerp(A.D, np.where((A.D * M.D).sum(-1, keepdims=True) < 0, -M.D, M.D), amt); return Anim(qcont(D), A.H * (1 - amt) + M.H * amt, A.fps)
def warp(A, pts):
    """Moves the times of a loop: pts = [(old phase, new phase), ...] with 0 -> 0, monotone; smooth in between."""
    n = len(A); o = np.array([0.] + [p[0] for p in pts] + [1.]); w = np.array([0.] + [p[1] for p in pts] + [1.]); t = np.arange(n) / n; src = np.interp(t, w, o); src = src + 0; s3 = smooth(np.concatenate([src - 1, src, src + 1]), n * .03)[n:2 * n]; s3 = s3 - s3[0]; return sample_loop(A, s3 * n)
def sample_loop(A, idx):
    n = len(A); idx = np.asarray(idx) % n; i = np.floor(idx).astype(int) % n; f = idx - np.floor(idx); D = qslerp(A.D[i], A.D[(i + 1) % n], np.repeat(f[:, None], 17, 1)); H = A.H[i] * (1 - f[:, None]) + A.H[(i + 1) % n] * f[:, None]; return Anim(qcont(D), H, A.fps)
def loop3(A, speed, con=None):
    """Three rounds of a loop, really travelling, so that feet can be planted across the seam."""
    n = len(A); D = np.concatenate([A.D] * 3); H = np.concatenate([A.H] * 3); H[:, 1] -= speed * np.arange(3 * n) / A.fps; return Anim(qcont(D), H, A.fps)
def middle(B, n, speed): return Anim(B.D[n:2 * n].copy(), B.H[n:2 * n] + np.stack([np.zeros(n), speed * np.arange(n, 2 * n) / B.fps, np.zeros(n)], 1), B.fps)
def loop_contacts(A, rig, speed, up=.022):
    """Contacts of a finished loop from its own feet: low and moving with the floor."""
    B = loop3(A, speed); P = rig.fk(B.D, B.H); n = len(A); out = {}
    for s in 'LR':
        o = LEG[s][2]; so = rig.sole[s]; r = []
        for q, z in (('ball', up), ('heel', up * .8)):
            p = P[:, o] + qrot(B.D[:, o], so[q]); v = np.linalg.norm(np.gradient(p, axis=0), axis=1) * B.fps; r.append((p[:, 2] < z) & (v < max(.45, .22 * speed)))
        out[s] = tuple(x[n:2 * n] for x in r)
    return out

# ------------------------------------------------------------------ hands clear of the body
# How relaxed arms hang beside a standing body: upper arm, forearm and hand (outwards, forwards; degrees) and how far the palms look back.
HANG = {False: ((9.5, -3), (3.2, 13), (0, 14), .35), True: ((10, -3), (3.6, 14), (0, 15), .38)}
PALM, FINGER = np.array([-.875, -.105, -.47]), np.array([.48, -.295, -.825])      # of the left hand at rest
def hang_pose(rig, female):
    """Rotations of upper arm, forearm and hand (model axes, upright chest) for arms that hang by themselves."""
    out = {}; U, F, H, back = HANG[female]
    for s, sg in (('L', 1), ('R', -1)):
        u, f, h = ARM[s]; mir = np.array([sg, 1, 1]); way = lambda o, p: np.array([[sg * math.tan(math.radians(o)), -math.tan(math.radians(p)), -1.0]]); unit = lambda v: v / np.linalg.norm(v, axis=-1, keepdims=True)
        u0, f0, du, df, dh = unit(rig.off[f])[None], unit(rig.off[h])[None], unit(way(*U)), unit(way(*F)), unit(way(*H)); Du = qfromto(u0, du); Df = qmul(qfromto(qrot(Du, f0), df), Du)
        def fr(d, n): n = unit(n - d * (n * d).sum(-1, keepdims=True)); return m2q(np.stack([d, n, np.cross(d, n)], -1))
        pn, fn = unit(PALM * mir)[None], unit(FINGER * mir)[None]; Dh = qmul(fr(dh, np.array([[-sg * 1.0, back, 0]])), qinv(fr(fn, pn)))
        # half of the turning of the hand already happens in the forearm
        rel = qmul(Dh, qinv(Df)); rel = rel * np.where(rel[:, :1] < 0, -1, 1); tw = 2 * np.arctan2((rel[:, 1:] * df).sum(1), rel[:, 0]); Df = qmul(qaa(df, tw * .45), Df); out[s] = (Du, Df, Dh)
    return out
def hang_arms(A, rig, female, keep=.45):
    """The arms hang naturally; what they did around their own mean stays, smaller. They hang from the shoulders, not from a bent back."""
    d = A.local(); pose = hang_pose(rig, female); n = len(A); f = qrot(A.D[:, CHEST], np.array([0, -1., 0])); psi = np.arctan2(f[:, 0], -f[:, 1]); Y = qaa(np.repeat(np.array([[0, 0, 1.]]), n, 0), psi); rep = lambda q: np.repeat(q, n, 0)
    for s in 'LR':
        u, fa, h = ARM[s]; Du, Df, Dh = pose[s]
        for b, target in ((u, qmul(qinv(A.D[:, CHEST]), qmul(Y, rep(Du)))), (fa, rep(qmul(qinv(Du), Df))), (h, rep(qmul(qinv(Df), Dh)))):
            q = qcont(d[:, b]); m = qnorm(q.mean(0)); d[:, b] = qmul(target, qexp(qlog(qmul(qinv(m), q)) * keep))
    return Anim.of_local(d, A.H, A.fps)

def clear_arms(A, rig, margin=.012, wrap=False, only_low=True, amount=1.0):
    """Swings an arm outwards where its hand, wrist or forearm would be inside the hips, the trunk or a thigh."""
    P = rig.fk(A.D, A.H); worst = 0.0
    for s, sg in (('L', 1), ('R', -1)):
        u, f, h = ARM[s]; need = np.zeros(len(A)); tg = rig.off[h] / rig.a2
        hand = P[:, h] + qrot(A.D[:, h], tg * .085 * rig.k); pts = [(hand, .038), (P[:, h], .030), ((P[:, f] + P[:, h]) / 2, .040), (P[:, f], .045)]; sh = P[:, u]
        for base in (HIPS, CHEST):
            inv = qinv(A.D[:, base])
            for p, r in pts:
                q = qrot(inv, p - P[:, base]) + rig.head[base]; z = q[:, 2]; lo, hi = (rig.zs[0], rig.head[SPINE][2]) if base == HIPS else (rig.head[SPINE][2], rig.head[CHEST][2] + .12); on = (z > lo) & (z < hi); wd = np.interp(z, rig.zs, rig.wid); dp0 = np.interp(z, rig.zs, rig.dep[:, 0]); dp1 = np.interp(z, rig.zs, rig.dep[:, 1]); cy = (dp0 + dp1) / 2; hy = (dp1 - dp0) / 2; yy = np.clip((q[:, 1] - cy) / np.maximum(hy + r * .5, .01), -1, 1); edge = wd * np.sqrt(np.maximum(0, 1 - yy ** 2 * .85)) + r + margin * rig.k; pen = np.where(on & (np.abs(yy) < .999) & (q[:, 0] * sg > -.02), edge - q[:, 0] * sg, 0); worst = max(worst, float(pen.max())); arm = np.maximum(.25, np.linalg.norm(p - sh, axis=1)); need = np.maximum(need, np.maximum(0, pen) / arm)
        # thighs (they swing forward under the hands)
        for th, sn in ((TL, SL), (TR, SR)):
            a, b = P[:, th], P[:, sn]; ab = b - a
            for p, r in pts[:2]:
                t = np.clip(((p - a) * ab).sum(1) / (ab * ab).sum(1), .05, 1); d = p - (a + ab * t[:, None]); rad = rig.thick_thigh * (1.0 - .25 * t) + r * .8; dist = np.linalg.norm(d, axis=1); pen = np.where(dist < rad, rad - dist, 0); lx = qrot(A.D[:, HIPS], np.array([1., 0, 0])); arm = np.maximum(.25, np.linalg.norm(p - sh, axis=1)); need = np.maximum(need, pen / arm); worst = max(worst, float(pen.max()))
        if need.max() > 1e-3:
            n = max(1, int(.06 * A.fps)); F = len(A); nd = np.concatenate([need] * 3) if wrap else need; m = np.array([nd[max(0, i - n):i + n + 1].max() for i in range(len(nd))]); m = smooth(m, n); m = m[F:2 * F] if wrap else m; m = np.minimum(m * 1.05, .5) * amount; ax = qrot(A.D[:, CHEST], np.array([0, 1., 0])); M = qaa(ax, -sg * m)
            for b in (u, f, h): A.D[:, b] = qmul(M, A.D[:, b])
    return worst

def exaggerate(A, rig, legs=1.0, knees=1.0, arms=1.0, lean=0.0, bounce=1.0, twist=1.0, period=None):
    """A bigger version of a loop: limbs swing further around their own mean, the trunk leans, the hips go up and down more. The feet have to be planted again."""
    d = A.local(); n = len(A); fps = n / period if period else A.fps
    def scale(b, k):
        q = qcont(d[:, b]); m = qnorm(q.mean(0)); d[:, b] = qmul(m, qexp(qlog(qmul(qinv(m), q)) * k))
    for b in (TL, TR): scale(b, legs)
    for b in (SL, SR): scale(b, knees)
    for b in (UL, UR, FL, FR): scale(b, arms)
    for b in (HIPS, SPINE, CHEST): scale(b, twist)
    if lean: d[:, HIPS] = qmul(qaa(np.array([1., 0, 0]), np.float64(math.radians(lean * .55))), d[:, HIPS]); d[:, SPINE] = qmul(qaa(np.array([1., 0, 0]), np.float64(math.radians(lean * .45))), d[:, SPINE]); d[:, HEAD] = qmul(qaa(np.array([1., 0, 0]), np.float64(math.radians(-lean * .7))), d[:, HEAD])
    H = A.H.copy(); H[:, 2] = H[:, 2].mean() + (H[:, 2] - H[:, 2].mean()) * bounce; return Anim.of_local(d, H, fps)

def stance_speed(A, rig, zmax=.05):
    """How fast the floor has to move under a loop: the backward speed of the lower foot's contact point while it is low."""
    P = rig.fk(A.D, A.H); v = []; n = len(A)
    for s in 'LR':
        o = LEG[s][2]; so = rig.sole[s]; pts = np.stack([P[:, o] + qrot(A.D[:, o], so[q]) for q in ('heel', 'roll')], 1); z0 = pts[:, :, 2].min(); low = pts[:, :, 2].argmin(1); vy = (np.roll(pts, -1, 0) - np.roll(pts, 1, 0))[np.arange(n), low, 1] * A.fps / 2; m = pts[np.arange(n), low, 2] < z0 + zmax; m &= vy > .4 * np.percentile(vy, 95); v.append(vy[m])
    v = np.concatenate(v); return float(np.median(v))

def strike(con):
    """First frame of the longest contact of a loop (the moment the foot comes down)."""
    c = con[0] | con[1]; n = len(c)
    if c.all() or not c.any(): return 0
    best = (0, 0)
    for i in range(n):
        if c[i] and not c[i - 1]:
            L = 0
            while c[(i + L) % n]: L += 1
            if L > best[0]: best = (L, i)
    return best[1]

def finish_gait(A, rig, sp, thr, z, N, arms=True, rounds=2, align=True, flat_deg=8, margin=.012):
    """Plants a loop, puts the left foot's strike at 0 and the right one's at one half, plants again. Returns loop, contacts, info."""
    for k in range(rounds):
        T3 = loop3(A, sp); rep = plant(T3, rig, None, thr, z, flat_deg=flat_deg); A = middle(T3, N, sp); con = {s: tuple(x[N:2 * N] for x in rep['con'][s]) for s in 'LR'}
        if align and k < rounds - 1:
            i = strike(con['L']); A = rolled(A, i); r = ((strike(con['R']) - i) % N) / N
            if .3 < r < .7: A = warp(A, [(r, .5)])
    if align: i = strike(con['L']); A = rolled(A, i); con = {s: tuple(np.roll(x, -i) for x in con[s]) for s in 'LR'}
    a = clear_arms(A, rig, margin=margin, wrap=True) if arms else 0.0; return A, con, dict(need=rep['need'], arms=a)

def feminine(A, hips=1.35, shoulders=.8, arms=.9, elbows=4.0, inward=3.0):
    """More hip, less shoulder, arms closer: the same steps as a woman would take them."""
    d = A.local()
    def part(b, kx, ky, kz):
        q = qcont(d[:, b]); m = qnorm(q.mean(0)); v = qlog(qmul(qinv(m), q)) * np.array([kx, ky, kz]); d[:, b] = qmul(m, qexp(v))
    part(HIPS, 1, hips, hips ** .5); part(SPINE, 1, hips, 1); part(CHEST, shoulders, shoulders, shoulders)
    B = Anim.of_local(d, A.H.copy(), A.fps); B.H[:, 0] = B.H[:, 0].mean() + (B.H[:, 0] - B.H[:, 0].mean()) * 1.15
    for s, sg in (('L', 1), ('R', -1)):
        u, f, h = ARM[s]; ax = qrot(B.D[:, CHEST], np.array([0, 1., 0])); M = qaa(ax, np.full(len(B), sg * math.radians(inward)))
        for b in (u, f, h): B.D[:, b] = qmul(M, B.D[:, b])
        rel = qmul(qinv(B.D[:, u]), B.D[:, f]); ax2 = qrot(B.D[:, u], np.array([1., 0, 0])); E = qaa(ax2, np.full(len(B), -math.radians(elbows)))
        for b in (f, h): B.D[:, b] = qmul(E, B.D[:, b])
    return B

def arms_in(A, deg):
    for s, sg in (('L', 1), ('R', -1)):
        u, f, h = ARM[s]; ax = qrot(A.D[:, CHEST], np.array([0, 1., 0])); M = qaa(ax, np.full(len(A), sg * math.radians(deg)))
        for b in (u, f, h): A.D[:, b] = qmul(M, A.D[:, b])
    return A

def upper_of(A, B):
    """Legs and hips of A, trunk, head and arms of B (same phase, same length)."""
    a, b = A.local(), B.local(); n = len(A)
    if len(b) != n: b = sample_loop(B, np.arange(n) * len(B) / n).local()
    for k in (SPINE, CHEST, NECK, HEAD, UL, FL, HL, UR, FR, HR): a[:, k] = b[:, k]
    return Anim.of_local(a, A.H, A.fps)

# ------------------------------------------------------------------ standing: both feet stay exactly where they are
def stance_feet(rig, width=1.0, ahead=0.0, toe=1.0, shift=0.0):
    """Two footprints side by side, hip width apart, toes a little out: {'L': (ankle, rotation), 'R': ...}. ahead: left foot forward (m)."""
    out = {}; hw = abs(rig.head[TL][0]) * 1.18 * width
    for s, sg in (('L', 1), ('R', -1)):
        o = LEG[s][2]; yaw0 = rig.sole[s]['yaw0']; q = yawq(np.float64(yaw0 * (toe - 1))); mid = (rig.sole[s]['heel'] + rig.sole[s]['ball']) / 2; a = np.array([sg * hw + shift, -sg * ahead * -1.0 * -1.0, 0.0]) - qrot(q, mid) * np.array([1., 1, 0]) + np.array([0, -.012, rig.head[o][2]]); out[s] = (a, q)
    return out

def stand(A, rig, feet=None, sway=.6, lateral=.035, yaw=.35, trunk_yaw=.6, drop=0.0, fore=.02, wrap=True, reach=.9958, soft=.35):
    """Keeps the upper body of a clip, puts both feet down for good and lets the hips sway over them a little. drop: how much lower than tall the hips are."""
    feet = feet or stance_feet(rig); n = len(A); H = A.H.copy(); m = H[:, :2].mean(0); xy = (H[:, :2] - m) * sway; xy[:, 0] = lateral * np.tanh(xy[:, 0] / lateral); xy[:, 1] = fore * np.tanh(xy[:, 1] / fore); fx = (feet['L'][0] + feet['R'][0]) / 2; H[:, 0] = fx[0] + xy[:, 0]; H[:, 1] = rig.head[HIPS][1] * .6 - .004 + xy[:, 1]
    # the hips may hardly turn away from the feet, and the trunk above not as far as a performer who could step
    h = A.heading(); h = h - np.round(h.mean() / (2 * math.pi)) * 2 * math.pi; cf = qrot(A.D[:, CHEST], np.array([0, -1., 0])); cy = np.arctan2(cf[:, 1], cf[:, 0]) + math.pi / 2; cy = np.angle(np.exp(1j * cy)); B = A.copy(); B.H = H; B.D[:, HIPS] = qmul(yawq(-h * (1 - yaw)), A.D[:, HIPS]); back = -cy * (1 - trunk_yaw); B.D[:, SPINE] = qmul(yawq(back * .5 - h * (1 - yaw) * .5 * 0), A.D[:, SPINE])
    for b_ in (CHEST, NECK, HEAD, UL, FL, HL, UR, FR, HR): B.D[:, b_] = qmul(yawq(back), A.D[:, b_])
    P = rig.fk(B.D, B.H); tall = np.full(n, 9.0)
    for s in 'LR': dv = feet[s][0] - P[:, LEG[s][0]]; Lm = rig.leg * reach; hz = np.minimum(np.linalg.norm(dv[:, :2], axis=1), Lm * .98); tall = np.minimum(tall, np.sqrt(Lm * Lm - hz * hz) + dv[:, 2])
    # as tall as the legs allow; a little of the performer's own up and down below that
    own = B.H[:, 2] - B.H[:, 2].max(); sm = smooth(tall, 2.5, wrap); lim = np.minimum(sm, tall); B.H[:, 2] += lim - .002 + np.maximum(own, -.03) * soft * 0 - drop; P = rig.fk(B.D, B.H)
    for s in 'LR':
        t, sn, o = LEG[s]; ta = np.repeat(feet[s][0][None], n, 0); pole = qrot(yawq(np.full(n, rig.sole[s]['yaw0'] * .7)), np.array([0, -1., 0])) * .6 + qrot(B.D[:, HIPS], np.array([0, -1., 0])) * .4; a, k, an = P[:, t], P[:, sn], P[:, o]
        # the thigh and shin first face the way the knee should point, then bend
        for b_ in (t, sn):
            f = qrot(B.D[:, b_], np.array([0, -1., 0])); ax = (an - a) / np.linalg.norm(an - a, axis=1, keepdims=True); f = f - ax * (f * ax).sum(1, keepdims=True); g = pole - ax * (pole * ax).sum(1, keepdims=True); ang = np.arctan2((np.cross(f, g) * ax).sum(1), (f * g).sum(1)); B.D[:, b_] = qmul(qaa(ax, ang), B.D[:, b_])
        P2 = rig.fk(B.D, B.H); q1, q2, sh = two_bone(P2[:, t], P2[:, sn], P2[:, o], ta, pole); B.D[:, t] = qmul(q1, B.D[:, t]); B.D[:, sn] = qmul(q2, B.D[:, sn]); B.D[:, o] = np.repeat(feet[s][1][None], n, 0)
    B.D = qcont(qnorm(B.D)); return B

def breathe(A, rate=.26, chest=.9, shoulders=.6):
    """A little breathing on top (loops)."""
    n = len(A); T = n / A.fps; k = max(1, round(T * rate)); ph = np.sin(2 * math.pi * k * np.arange(n) / n); d = A.local(); X = np.array([1., 0, 0]); d[:, CHEST] = qmul(d[:, CHEST], qaa(X, np.radians(-chest * ph))); d[:, NECK] = qmul(d[:, NECK], qaa(X, np.radians(chest * .7 * ph)))
    for b, sg in ((UL, 1), (UR, -1)): d[:, b] = qmul(qaa(np.array([0, 1., 0]), np.radians(-sg * shoulders * ph)), d[:, b])
    return Anim.of_local(d, A.H, A.fps)
