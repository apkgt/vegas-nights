# Motion for the people of Vegas Nights, part 3: what nobody recorded. Short motions made from key poses: hips, trunk, where the hands and
# feet are; arms and legs follow by two-bone IK. Same axes as anim_lib (x left, -y forward, z up). Lengths in metres on a man 1.775 m tall.
import math, numpy as np
from anim_lib import *

def keys(t, pts):
    """Smooth curve through key points [(time, value or tuple), ...] at times t (no overshoot between equal keys)."""
    x = np.array([p[0] for p in pts], float); y = np.array([np.atleast_1d(p[1]) for p in pts], float); t = np.asarray(t, float); n = len(x)
    if n == 1: r = np.repeat(y, len(t), 0)
    else:
        d = np.diff(y, axis=0) / np.diff(x)[:, None]; m = np.zeros_like(y); m[0] = d[0] * 0; m[-1] = d[-1] * 0
        for i in range(1, n - 1): s = np.sign(d[i - 1]) * np.sign(d[i]) > 0; w1, w2 = 2 * (x[i + 1] - x[i]) + (x[i] - x[i - 1]), (x[i + 1] - x[i]) + 2 * (x[i] - x[i - 1]); m[i] = np.where(s, (w1 + w2) / (w1 / np.where(s, d[i - 1], 1) + w2 / np.where(s, d[i], 1)), 0)
        k = np.clip(np.searchsorted(x, t, 'right') - 1, 0, n - 2); h = (x[k + 1] - x[k])[:, None]; u = np.clip((t - x[k]) / (x[k + 1] - x[k]), 0, 1)[:, None]; r = (2 * u ** 3 - 3 * u ** 2 + 1) * y[k] + (u ** 3 - 2 * u ** 2 + u) * h * m[k] + (-2 * u ** 3 + 3 * u ** 2) * y[k + 1] + (u ** 3 - u ** 2) * h * m[k + 1]
    return r[:, 0] if r.shape[1] == 1 else r
def waves(t, T, *terms):
    """Sum of sines for loops: (amplitude, harmonic, phase 0..1)."""
    return sum(a * np.sin(2 * math.pi * (k * t / T + p)) for a, k, p in terms)
X, Y, Z = np.array([1., 0, 0]), np.array([0, 1., 0]), np.array([0, 0, 1.])
def eul(pitch=0, yaw=0, roll=0, n=None):
    """Lean forward +, turn left +, tilt to the left +."""
    a = [np.radians(np.broadcast_to(np.asarray(v, float), (n,)) if n else np.asarray(v, float)) for v in (pitch, yaw, roll)]; return qmul(qaa(Z, a[1]), qmul(qaa(X, a[0]), qaa(Y, -a[2] * -1.0)))

class Sculpt:
    def __init__(self, rig, base, n, fps):
        """base: an Anim (its first frame is the pose everything starts from, or n frames)."""
        self.r, self.n, self.fps, self.k = rig, n, fps, rig.k; self.t = np.arange(n) / fps; i = np.minimum(np.arange(n), len(base) - 1); b = Anim(base.D[i], base.H[i], fps); self.d = b.local(); self.H = b.H.copy()
    def hips(self, off=None, pitch=0, yaw=0, roll=0, at=None):
        if off is not None: self.H = self.H + np.asarray(off) * self.k
        if at is not None: self.H = np.asarray(at) * self.k
        self.d[:, HIPS] = qmul(eul(pitch, yaw, roll, self.n), self.d[:, HIPS]); return self
    def turn(self, bone, pitch=0, yaw=0, roll=0, keep=1.0):
        """Rotates a bone in its parent's axes; keep < 1 first takes some of its own motion away."""
        b = IX[bone] if isinstance(bone, str) else bone; q = self.d[:, b]
        if keep < 1: q = qslerp(np.repeat(np.array([[1., 0, 0, 0]]), self.n, 0), q, keep)
        self.d[:, b] = qmul(eul(pitch, yaw, roll, self.n), q); return self
    def bake(self): self.A = Anim.of_local(self.d, self.H, self.fps); self.P = self.r.fk(self.A.D, self.A.H); return self
    def arm(self, s, target, pole=None, frame='chest', w=1.0, hand=None):
        """Hand (wrist) to a point: frame 'chest' = from the shoulder in the chest's axes, 'body' = from the shoulder in the model's axes, 'world' = model space."""
        r = self.r; u, f, h = ARM[s]; D = self.A.D; P = r.fk(D, self.A.H); sg = 1 if s == 'L' else -1; tg = np.broadcast_to(np.asarray(target, float), (self.n, 3)) * self.k; pl = np.array([sg * .5, .5, -1.]) if pole is None else np.broadcast_to(np.asarray(pole, float), (self.n, 3))
        if frame == 'chest': tw = P[:, u] + qrot(D[:, CHEST], tg); pl = qrot(D[:, CHEST], np.broadcast_to(pl, (self.n, 3)))
        elif frame == 'body': tw = P[:, u] + tg
        else: tw = tg
        pl = np.broadcast_to(pl, (self.n, 3)); q1, q2, _ = two_bone(P[:, u], P[:, f], P[:, h], tw, pl); w = np.broadcast_to(np.asarray(w, float), (self.n,)); I = np.repeat(np.array([[1., 0, 0, 0]]), self.n, 0); Du = qmul(q1, D[:, u]); Df = qmul(q2, D[:, f]); rel = qmul(qinv(D[:, f]), D[:, h]); W = w[:, None] * np.ones((1,)); D[:, u] = qslerp(D[:, u], Du, w); D[:, f] = qslerp(D[:, f], Df, w); D[:, h] = qmul(D[:, f], rel if hand is None else qslerp(rel, eul(*hand, n=self.n), w)); return self
    def leg(self, s, ankle, pitch=0.0, yaw=0.0, roll=0.0, pole=None, w=1.0, frame='world', toe=None):
        """Ankle to a point (frame 'world' = model space, 'hip' = from the hip joint in the hips' axes); foot: toes up +, turned outwards by its own yaw."""
        r = self.r; t, sn, o = LEG[s]; D = self.A.D; P = r.fk(D, self.A.H); an = np.broadcast_to(np.asarray(ankle, float), (self.n, 3)) * self.k
        if frame == 'hip': an = P[:, t] + qrot(D[:, HIPS], an)
        hf = qrot(D[:, HIPS], np.array([0, -1., 0])); pl = hf if pole is None else np.broadcast_to(np.asarray(pole, float), (self.n, 3)); a, k_, c = P[:, t], P[:, sn], P[:, o]; D2 = D.copy()
        for b_ in (t, sn):      # the knee's axis first
            f = qrot(D2[:, b_], np.array([0, -1., 0])); ax = (c - a) / np.linalg.norm(c - a, axis=1, keepdims=True); f = f - ax * (f * ax).sum(1, keepdims=True); tgd = (an - a) / np.linalg.norm(an - a, axis=1, keepdims=True); g = pl - tgd * (pl * tgd).sum(1, keepdims=True); g = qrot(qfromto(tgd, ax), g); ang = np.arctan2((np.cross(f, g) * ax).sum(1), (f * g).sum(1)); D2[:, b_] = qmul(qaa(ax, ang), D2[:, b_])
        P2 = r.fk(D2, self.A.H); q1, q2, _ = two_bone(P2[:, t], P2[:, sn], P2[:, o], an, pl); w = np.broadcast_to(np.asarray(w, float), (self.n,)); D[:, t] = qslerp(D[:, t], qmul(q1, D2[:, t]), w); D[:, sn] = qslerp(D[:, sn], qmul(q2, D2[:, sn]), w); fr = eul(-np.broadcast_to(np.asarray(pitch, float), (self.n,)), yaw, roll, self.n); D[:, o] = qslerp(D[:, o], fr, w); return self
    def foot_at(self, s, heel, pitch=0.0, yaw=0.0, pole=None, w=1.0):
        """Like leg(), but by the point of the sole that touches the floor (heel with toes up, ball with heel up): the footprint's middle at `heel`."""
        r = self.r; so = r.sole[s]; pitch = np.broadcast_to(np.asarray(pitch, float), (self.n,)); q = eul(-pitch, yaw, 0, self.n); c = contact_point(so, np.radians(pitch)); mid = (so['heel'] + so['roll']) / 2; flat = eul(0, yaw, 0, self.n); p = np.broadcast_to(np.asarray(heel, float), (self.n, 3)) * self.k + qrot(flat, (c - mid) * np.array([1., 1, 0])); return self.leg(s, (p - qrot(q, c)) / self.k, pitch, yaw, 0, pole, w)
    def done(self): self.A.D = qcont(qnorm(self.A.D)); return self.A

def stand_pose(rig, A):
    """A neutral standing frame to start from (arms hanging, looking ahead)."""
    return Anim(A.D[:1].copy(), A.H[:1].copy(), A.fps)
