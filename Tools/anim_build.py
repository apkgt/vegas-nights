# Motion for the people of Vegas Nights, part 2: which clips are made from what. Writes one file per sex (the two men and the two women
# are the same skeleton at two sizes): human_m_anim.bytes, human_f_anim.bytes, for Assets/Resources/People.
#   Blender -b --factory-startup --disable-autoexec --python anim_build.py -- <Assets/Models> <folder with the CMU clips (BVH)> <out> [human_m,human_f]
# The motion-capture clips are from mocap.cs.cmu.edu (free to use), read by mocap.py next to this file.
import sys, os, math, struct, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import anim_lib as L
from anim_lib import *
from anim_sculpt import *

N = 48          # frames of a step cycle

class Builder:
    def __init__(self, rig, female, clip, log=print): self.rig, self.female, self.clip, self.log, self.out = rig, female, clip, log, {}
    def src(self, f, t0=0, t1=1e9, arm=6, wrist=.45, head=True, feet='rot', thr=.6, level=True, head_pitch=None, amount=1.0, sm=1.5):
        c = self.clip(f); i0, i1 = int(t0 * c.fps), min(c.n, int(t1 * c.fps)); A, ra = retarget(c, self.rig, i0, i1, arm_out=arm, wrist=wrist, feet=feet, sm=sm)
        if level: level_soles(A, self.rig, contacts(c, i0, i1, thr, .07))
        if head: untilt(A, self.rig, head_pitch, amount=amount)
        return A
    def add(self, name, A, loop, con=None, stride=0.0, speed=0.0, gait=False, note=''):
        n = len(A); k = np.zeros(n, np.uint8)
        if con is not None:
            for s, sh in (('L', 0), ('R', 2)): k |= (con[s][1].astype(np.uint8) << sh) | (con[s][0].astype(np.uint8) << (sh + 1))
        self.out[name] = dict(A=A, loop=loop, gait=gait, con=k, stride=stride, speed=speed); self.log('%-12s %3d frames %.2f s %s %s' % (name, n, n / A.fps, 'loop' if loop else 'once', note))

    # ---- walking and running
    def gait(self, name, f, t0, t1, tmin=.85, tmax=1.35, sym=.5, thr=.6, z=.03, arm=6, inward=0, fem=None, head=True, head_pitch=None, feet='rot', legs=None, speed=None, keep=False, margin=.012):
        r = self.rig; A = self.src(f, t0, t1, arm, head=head, head_pitch=head_pitch, feet=feet, thr=thr); plant(A, r, None, thr, z); cost, a, b = find_loop(A, r, tmin, tmax, 4, len(A) - 4); Y, sp = cycle(A, a, b, N); Y = symmetric(Y, sym)
        if inward: arms_in(Y, inward)
        if fem is None: fem = self.female
        if fem: Y = feminine(Y)
        Y, con, info = finish_gait(Y, r, sp, thr, z, N, margin=margin); T = N / Y.fps; sl = slide(Y, r, sp); self.add(name, Y, True, con, sp * T, sp, True, '%s cost %.2f speed %.2f stride %.2f slide %.1f/%.1f cm low %.1f need %.3f arms %.1f' % (f, cost, sp, sp * T, sl['L'][0], sl['R'][0], sl['L'][1], info['need'], info['arms'] * 100)); return Y, sp
    def made_gait(self, name, A, sp, thr, z, rounds=2, align=True, margin=.012, arms=True, flat_deg=8):
        Y, con, info = finish_gait(A, self.rig, sp, thr, z, N, rounds=rounds, align=align, margin=margin, arms=arms, flat_deg=flat_deg); T = N / Y.fps; sl = slide(Y, self.rig, sp); self.add(name, Y, True, con, abs(sp) * T, abs(sp), True, 'speed %.2f stride %.2f slide %.1f/%.1f cm low %.1f need %.3f' % (sp, sp * T, sl['L'][0], sl['R'][0], sl['L'][1], info['need'])); return Y
    def locomotion(self):
        F = self.female; g = self.gait
        g('Walk', *(('16_15', .3, 3.9) if F else ('07_01', 0, 9))); g('WalkBrisk', '08_01', 0, 9); g('WalkSlow', '104_02', 1, 5); g('WalkHappy', '82_12', .4, 3.0); g('WalkQuick', '91_22', 3.8, 6.8, inward=16 if not F else 13); g('WalkCool', '91_23', 4, 7.2); g('WalkMacho', '91_33', 5, 9, .9, 1.8); g('WalkHips', '91_30', 16, 22.5, .95, 1.6, fem=False); g('WalkSad', '91_13', 6, 10, .9, 1.8, head_pitch=-17, sym=.6)
        g('Jog', '16_35', 0, 2, .6, .9, thr=1.4, z=.04, arm=3); R1, s1 = g('Run', '09_01', 0, 2, .55, .86, thr=1.5, z=.045, arm=3); g('RunB', '35_17', 0, 2, .58, .86, thr=1.5, z=.045, arm=3)
        # the sprint: the legs of the run, bigger and faster, with the drive of the jogger's arms and trunk
        J = self.src('104_01', .55, 2.28, 3, feet='pos', thr=1.6); c, a, b = find_loop(J, self.rig, .55, .9, 4, len(J) - 4); Y, _ = cycle(J, a, b, N); Y = symmetric(Y, .5); con = own_contacts(loop3(Y, 3.3), self.rig, 2.0, .06); con = {s: tuple(x[N:2 * N] for x in con[s]) for s in 'LR'}; hy = [P_low(Y, self.rig, s) for s in 'LR']; i = hy[0]; Y = rolled(Y, i)
        lo = [P_low(R1, self.rig, s) for s in 'LR']; Y = rolled(Y, -lo[0]); E = exaggerate(R1, self.rig, legs=1.34, knees=1.12, lean=7, bounce=1.15, twist=1.25, period=.60); U = exaggerate(Y, self.rig, arms=1.15, twist=1.0); S = upper_of(E, U); v = stance_speed(S, self.rig, .05); self.made_gait('Sprint', S, v, 2.6, .05)
        # backwards; crouched
        A = self.src('09_12', 11.9, 14.6, 6); plant(A, self.rig, None, .6, .03); c, a, b = find_loop(A, self.rig, .9, 1.35, 4, len(A) - 4); Y, sp = cycle_back(A, a, b); Y = symmetric(Y, .5); Y = feminine(Y) if F else Y; self.made_gait('WalkBack', Y, -sp, .6, .03)
        A = self.src('136_09', 2.6, 9.2, 6, thr=.5); plant(A, self.rig, None, .5, .03); c, a, b = find_loop(A, self.rig, .9, 1.9, 4, len(A) - 4); Y, sp = cycle(A, a, b, N); Y = symmetric(Y, .5); self.made_gait('CrouchWalk', Y, sp, .55, .03)

    # ---- standing
    def idle(self, name, f, t0, t1, tmin=5, tmax=9, fps=24, fade=.9, arms=True, head=True, amount=.85, width=1.0, sway=.6, lateral=.035, head_pitch=None, slow=1.0, feet=None, arm=6, still=2.0, yaw=.35, trunk_yaw=.6, clear=True, trunk=0.0, breath=.8, calm=1.0, hang=None):
        """A loop of standing: the calmest stretch of the clip, both feet planted."""
        r = self.rig; A = self.src(f, t0, t1, arm, head=head, head_pitch=head_pitch, amount=amount, thr=.4); P = r.fk(A.D, A.H); move = sum(np.linalg.norm(np.gradient(P[:, o], axis=0), axis=1) * A.fps for o in (OL, OR)); turn = np.abs(np.gradient(A.heading())) * A.fps; cs = np.concatenate([[0], np.cumsum(move * still + turn * .6)])[:-1]; best = find_loop(A, r, min(tmin, len(A) / A.fps - .6), min(tmax, len(A) / A.fps - .2), 0, None, 1.0, 3, cost=cs)
        if best is None: raise ValueError(name)
        cost, a, b = best; n = int(round((b - a) / A.fps * fps * slow)); fd = min(fade, a / A.fps * .95 + 1e-6, (b - a) / A.fps * .4)
        if fd > .25: Y = crossfaded(A, a, b, n, fd)
        else: Y, _ = cycle(A, a, b, n, False)
        Y = Anim(qsmooth(Y.D, 1.2, True), smooth(Y.H, 1.2, True), fps); Y = calmer(Y, calm) if calm < 1 else Y; Y = breathe(Y, chest=breath); Y = stand(Y, r, feet or stance_feet(r, width), sway, lateral, yaw, trunk_yaw)
        if trunk: d = Y.local(); d[:, SPINE] = qmul(qaa(np.array([1., 0, 0]), np.float64(math.radians(trunk))), d[:, SPINE]); d[:, HEAD] = qmul(qaa(np.array([1., 0, 0]), np.float64(math.radians(-trunk * .6))), d[:, HEAD]); Y = Anim.of_local(d, Y.H, fps); Y = stand(Y, r, feet or stance_feet(r, width), 1.0, 1.0, 1.0, 1.0)
        if hang is not None: Y = hang_arms(Y, r, self.female, hang); clear_arms(Y, r, margin=-.022, wrap=True)
        elif clear: clear_arms(Y, r, wrap=True)
        self.add(name, Y, True, full_contact(n), note='%s %.1f-%.1f cost %.2f fade %.2f' % (f, t0 + a / A.fps, t0 + b / A.fps, cost, fd)); return Y
    def idles(self):
        F = self.female
        self.idle('Idle', '18_08', 2.2, 9.4, 5, 7, slow=1.25, trunk_yaw=.4, calm=.45, hang=.3); self.idle('IdleLook', '40_11', 0, 4.5, 3.2, 4.4, slow=1.4, hang=.4); self.idle('IdleLook2', '40_10', 0, 4.4, 3.2, 4.3, slow=1.3, trunk_yaw=.5, hang=.4); self.idle('IdleB', '137_28', 24.8, 30.9, 3.6, 6.0, slow=1.4, trunk_yaw=.4, hang=.4); self.idle('IdleHips', '40_10', 39.5, 45.2, 3.6, 5.5, slow=1.3, clear=False, arm=0); self.idle('IdleHips2', '137_28', 18.0, 22.6, 3, 4.4, slow=1.4, clear=False, arm=0, trunk_yaw=.5)
        self.idle('IdleFold', '137_23', 31.0, 36.6, 3.2, 5.4, slow=1.3, clear=False, arm=0, trunk_yaw=.3); self.idle('IdleFold2', '137_23', 25.4, 31.5, 3.2, 5.6, slow=1.2, clear=False, arm=0, trunk_yaw=.3); self.idle('IdleSad', '91_13', 0, 2.8, 2.0, 2.7, slow=2.0, head_pitch=-20, trunk=8, hang=.3)

    # ---- gestures: the whole body over two planted feet (walking people use the upper half)
    def gesture(self, name, f, t0, t1, fps=24, trunk_yaw=.45, yaw=.3, sway=.5, head=True, amount=.8, speed=1.0, mirror=False, width=1.0, drop=0.0, arm=4, wrist=.6, face=None, lateral=.04, hang=None):
        r = self.rig; A = self.src(f, max(0, t0 - .3), t1 + .3, arm, wrist=wrist, head=head, amount=amount, thr=.4); a = int(min(t0, .3) * A.fps); A = A.cut(a, min(len(A), a + int((t1 - t0) * A.fps) + 1)); h = A.heading(); base = float(np.median(h)) if face is None else face; A = A.turned(-base)
        if mirror: A = A.mirrored()
        A = A.faster(speed) if speed != 1 else A; A = A.at_fps(fps); A = Anim(qsmooth(A.D, .6), smooth(A.H, .8), fps); A = stand(A, r, stance_feet(r, width), sway, lateral, yaw, trunk_yaw, drop, wrap=False)
        if hang is not None: A = hang_arms(A, r, self.female, hang); clear_arms(A, r, margin=-.022)
        else: clear_arms(A, r, amount=.8)
        self.add(name, A, False, full_contact(len(A)), note='%s %.1f-%.1f' % (f, t0, t1)); return A
    def gestures(self):
        g = self.gesture
        g('TalkA1', '18_08', 9.5, 11.9); g('TalkA2', '18_08', 11.9, 14.1); g('TalkA3', '19_08', 13.2, 15.3); g('TalkA4', '19_08', 15.2, 17.2); g('TalkA5', '19_10', 5.2, 7.6); g('TalkA6', '19_08', 11.2, 13.3)
        g('TalkB1', '19_08', .9, 3.0); g('TalkB2', '19_08', 2.9, 5.2); g('TalkB3', '19_08', 5.2, 7.4); g('TalkB4', '19_08', 9.3, 11.4); g('TalkB5', '19_10', 7.4, 9.4)
        g('Angry1', '18_10', 1.0, 3.9, trunk_yaw=.6, sway=.8); g('Angry2', '19_10', .4, 3.0, trunk_yaw=.6, sway=.8); g('Angry3', '19_10', 2.9, 5.2, trunk_yaw=.6, sway=.8); g('Angry4', '18_10', 9.0, 11.3, trunk_yaw=.6, sway=.8); g('Angry5', '18_10', 11.9, 13.6, trunk_yaw=.6, sway=.8)
        g('Laugh', '13_14', 5.8, 8.4, trunk_yaw=.7, sway=.8, amount=.4, drop=.01); g('Laugh2', '13_14', 10.2, 12.4, trunk_yaw=.5, sway=.8, amount=.4)
        g('Watch', '40_11', 4.1, 6.3, amount=.5); g('Peer', '40_11', 21.6, 24.4, amount=.5, trunk_yaw=.3); g('Shade', '40_10', 18.9, 21.5, amount=.5); g('LookAround', '40_11', 8.4, 12.2, amount=.6, trunk_yaw=.4, hang=.5); g('Shift', '137_28', 25.2, 28.4, amount=.6, hang=.5)
        # getting a phone out and answering it: the right hand goes up, stays, comes down
        g('PhoneUp', '79_36', .9, 2.15, amount=.6, trunk_yaw=.3)

    # ---- whole-body moments
    def once(self, name, f, t0, t1, fps=30, speed=1.0, plant_=True, thr=.5, z=.035, arm=4, mirror=False, travel=1.0, head=True, face_at=0.0, origin_at=0.0, amount=.7, feet='rot', smooth_=.8, loop=False):
        r = self.rig; A = self.src(f, t0, t1, arm, head=head, amount=amount, thr=.4, feet=feet)
        if plant_: plant(A, r, None, thr, z)
        i = min(len(A) - 1, int(face_at * A.fps)); A = A.turned(-float(A.heading()[i])); j = min(len(A) - 1, int(origin_at * A.fps)); A.H[:, :2] = (A.H[:, :2] - A.H[j, :2]) * travel + np.array([0, self.rig.head[HIPS][1] * .6])
        if mirror: A = A.mirrored()
        A = A.faster(speed) if speed != 1 else A; A = A.at_fps(fps); A = Anim(qsmooth(A.D, smooth_), smooth(A.H, smooth_), fps); con = own_contacts(A, r, .8, .03); self.add(name, A, loop, con, note='%s %.1f-%.1f hips z %.2f..%.2f' % (f, t0, t1, A.H[:, 2].min(), A.H[:, 2].max())); return A
    def moments(self):
        o = self.once
        o('Stumble', '22_12', .05, 1.6, travel=.6); o('Dance1', '60_03', 1.6, 4.0, travel=.5, face_at=.3); o('Dance2', '60_03', 7.9, 11.3, travel=.5, face_at=.3)

    # ---- made from key poses
    def base(self):
        if 'Idle' not in self.out: self.idle('Idle', '18_08', 2.2, 9.4, 5, 7, slow=1.25, trunk_yaw=.4, calm=.45, hang=.3)
        A = self.out['Idle']['A']; return Anim(A.D[:1].copy(), A.H[:1].copy(), A.fps)
    def feet0(self): f = stance_feet(self.rig); so = self.rig.sole; return {s: (f[s][0] + qrot(f[s][1], (so[s]['heel'] + so[s]['roll']) / 2)) / self.rig.k * np.array([1, 1, 0]) for s in 'LR'}
    def jumps(self):
        r = self.rig; B = self.base(); F0 = self.feet0(); fps = 60
        def arms(S, kL, kR=None, pole=None):
            S.arm('L', keys(S.t, kL), pole); S.arm('R', keys(S.t, [(t, (-v[0], v[1], v[2])) for t, v in (kR or kL)]), None if pole is None else np.array(pole) * np.array([-1, 1, 1]))
        def feet(S, pitch, up=0.0, dy=0.0, dx=0.0):
            for s, sg in (('L', 1), ('R', -1)): S.foot_at(s, F0[s] + np.stack([np.zeros(S.n) + sg * dx, np.zeros(S.n) + dy, np.zeros(S.n) + up], 1), pitch)
        hang = (.065, -.035, -.53)
        # the dip and the push: both feet on the ground until the toes leave it
        S = Sculpt(r, B, 16, fps); t = S.t; S.hips(np.stack([0 * t, keys(t, [(0, 0), (.13, .045), (.25, -.01)]), keys(t, [(0, 0), (.07, -.075), (.135, -.155), (.17, -.115), (.25, .075)])], 1), pitch=keys(t, [(0, 0), (.13, 12), (.25, 2)])); S.turn('spine', keys(t, [(0, 0), (.13, 11), (.25, -2)])); S.turn('chest', keys(t, [(0, 0), (.13, 9), (.25, -4)])); S.turn('neck', keys(t, [(0, 0), (.13, -8), (.25, -2)])); S.turn('head', keys(t, [(0, 0), (.13, -12), (.25, 0)])); S.bake(); feet(S, keys(t, [(0, 0), (.15, 0), (.25, -42)])); arms(S, [(0, hang), (.06, (.14, .10, -.53)), (.135, (.20, .30, -.42)), (.19, (.15, .02, -.54)), (.25, (.13, -.36, -.36))]); self.add('JumpUp', S.done(), False, full_contact(16), note='made')
        # in the air: 0 = just off, 1 = about to touch
        S = Sculpt(r, B, 25, 40); t = S.t / S.t[-1]; S.hips(np.stack([0 * t, 0 * t - .01, keys(t, [(0, .06), (.4, .03), (1, -.02)])], 1), pitch=keys(t, [(0, 2), (.35, 6), (1, 6)])); S.turn('spine', keys(t, [(0, -3), (.4, 5), (1, 8)])); S.turn('chest', keys(t, [(0, -5), (.4, 2), (1, 5)])); S.turn('head', keys(t, [(0, 0), (1, 6)])); S.bake()
        for s, sg, o in (('L', 1, 0.0), ('R', -1, .06)): S.leg(s, np.stack([np.full(S.n, sg * .115), keys(t, [(0, .13), (.38, .10 + o), (.75, .03), (1, .02)]), keys(t, [(0, .16), (.38, .27 + o), (.75, .16), (1, .115)])], 1), keys(t, [(0, -46), (.4, -28), (.8, -6), (1, 4)]))
        arms(S, [(0, (.13, -.38, -.34)), (.22, (.15, -.47, -.02)), (.42, (.20, -.42, .04)), (.70, (.34, -.20, -.24)), (1, (.30, -.10, -.38))], [(0, (.13, -.38, -.34)), (.25, (.16, -.46, -.06)), (.45, (.22, -.40, -.02)), (.72, (.36, -.18, -.26)), (1, (.31, -.08, -.38))]); self.add('JumpAir', S.done(), False, note='made')
        # running jump: one leg leads
        S = Sculpt(r, B, 25, 40); t = S.t / S.t[-1]; S.hips(np.stack([0 * t, 0 * t, keys(t, [(0, .05), (.4, .02), (1, -.04)])], 1), pitch=keys(t, [(0, 8), (.5, 12), (1, 12)]), yaw=keys(t, [(0, -8), (.5, -10), (1, 4)])); S.turn('spine', 5, keys(t, [(0, 6), (.5, 9), (1, -2)])); S.turn('chest', 2, keys(t, [(0, 6), (.5, 9), (1, -4)])); S.turn('head', -8); S.bake()
        S.leg('L', np.stack([np.full(S.n, .10), keys(t, [(0, -.12), (.3, -.36), (.65, -.34), (1, -.16)]), keys(t, [(0, .34), (.3, .42), (.65, .27), (1, .115)])], 1), keys(t, [(0, -14), (.4, 4), (1, 8)])); S.leg('R', np.stack([np.full(S.n, -.10), keys(t, [(0, .48), (.4, .46), (.75, .30), (1, .16)]), keys(t, [(0, .22), (.4, .38), (.75, .40), (1, .34)])], 1), keys(t, [(0, -62), (.4, -50), (1, -30)]))
        S.arm('L', keys(t, [(0, (.20, .10, -.46)), (.4, (.30, .16, -.36)), (1, (.26, -.02, -.42))])); S.arm('R', keys(t, [(0, (-.14, -.40, -.20)), (.4, (-.16, -.42, -.02)), (1, (-.26, -.22, -.30))])); self.add('JumpRun', S.done(), False, note='made')
        # landing: soft, and from high up
        def land(name, n, dip, ps, at, out, back):
            S = Sculpt(r, B, n, 48); t = S.t; T = t[-1]; a, b = at; S.hips(np.stack([0 * t, keys(t, [(0, 0), (b, back), (T, 0)]), keys(t, [(0, -.03), (a, dip * .8), (b, dip), (b + (T - b) * .5, dip * .34), (T, 0)])], 1), pitch=keys(t, [(0, 5), (b, ps * .42), (T, 0)])); S.turn('spine', keys(t, [(0, 6), (b, ps * .34), (T, 0)])); S.turn('chest', keys(t, [(0, 4), (b, ps * .24), (T, 0)])); S.turn('neck', keys(t, [(0, 0), (b, -ps * .25), (T, 0)])); S.turn('head', keys(t, [(0, 4), (a * .6, 8), (b, -ps * .28), (T, 0)])); S.bake(); feet(S, keys(t, [(0, -14), (.045, 0), (b, -2 if dip > -.25 else -9), (b + .18, 0)])); arms(S, [(0, (.30, -.10, -.38)), (a, (.30, -.02, -.44)), (b, out), (b + (T - b) * .45, (.16, -.10, -.53)), (T, hang)], [(0, (.31, -.08, -.38)), (a, (.29, 0, -.45)), (b, (out[0] + .02, out[1] + .05, out[2])), (b + (T - b) * .5, (.15, -.06, -.54)), (T, hang)]); self.add(name, S.done(), False, full_contact(n), note='made')
        land('Land', 28, -.165, 48, (.07, .13), (.24, .10, -.47), .05); land('LandHard', 48, -.385, 86, (.09, .19), (.20, -.30, -.46), .09)
        # a long fall: arms and legs look for something to hold on to
        S = Sculpt(r, B, 36, 30); t = S.t; T = 36 / 30; S.hips(np.stack([waves(t, T, (.01, 1, 0)), waves(t, T, (.015, 1, .3)), waves(t, T, (.012, 2, 0))], 1), pitch=14 + waves(t, T, (5, 1, .1)), yaw=waves(t, T, (6, 1, 0)), roll=waves(t, T, (5, 1, .4))); S.turn('spine', 4 + waves(t, T, (3, 1, .5)), waves(t, T, (5, 1, .5))); S.turn('chest', -4, waves(t, T, (5, 1, .6))); S.turn('head', -6 + waves(t, T, (4, 1, .2))); S.bake()
        for s, sg, p in (('L', 1, 0), ('R', -1, .5)): S.leg(s, np.stack([np.full(S.n, sg * .16), -.02 + waves(t, T, (.20, 1, p)), .27 + waves(t, T, (.11, 1, p + .25))], 1), -24 + waves(t, T, (14, 1, p))); S.arm(s, np.stack([sg * (.40 + waves(t, T, (.06, 1, p + .3))), -.14 + waves(t, T, (.16, 1, p + .5)), .02 + waves(t, T, (.16, 1, p + .75))], 1))
        self.add('Fall', S.done(), True, note='made')

    # in the water: the water line is 1.30 m above the body's origin
    def swims(self):
        r = self.rig; B = self.base()
        # treading water: the legs whisk, the hands scull
        n, fps = 40, 24; T = n / fps; S = Sculpt(r, B, n, fps); t = S.t; S.hips(np.stack([waves(t, T, (.012, 1, 0)), .05 + waves(t, T, (.02, 1, .2)), -.02 + waves(t, T, (.022, 2, .1))], 1), pitch=13 + waves(t, T, (2, 2, 0)), yaw=waves(t, T, (3, 1, .1))); S.turn('spine', 4, waves(t, T, (3, 1, .3))); S.turn('chest', -3, waves(t, T, (3, 1, .4))); S.turn('neck', -5); S.turn('head', -7 + waves(t, T, (2, 2, .2)), waves(t, T, (5, 1, .6))); S.bake()
        for s, sg, p in (('L', 1, 0), ('R', -1, .5)):
            S.leg(s, np.stack([sg * (.22 + waves(t, T, (.09, 1, p))), -.10 + waves(t, T, (.14, 1, p + .25)), .20 + waves(t, T, (.06, 1, p + .5))], 1), -20 + waves(t, T, (22, 1, p + .2)), sg * 12, pole=np.stack([np.full(n, sg * .6), np.full(n, -1.), np.zeros(n)], 1)); S.arm(s, np.stack([sg * (.30 + waves(t, T, (.13, 1, p))), -.30 + waves(t, T, (.05, 2, p)), -.20 + waves(t, T, (.045, 1, p + .25))], 1), pole=(sg * .9, .35, -.5), frame='body')
        self.add('SwimIdle', S.done(), True, note='made')
        # breast stroke: pull, kick, glide
        n, fps = 48, 30; T = n / fps; u = np.arange(n) / n; K = lambda *pts: keys(u, [(a - 1, b) for a, b in pts[-2:-1]] + list(pts)); S = Sculpt(r, B, n, fps); pull = keys(u, [(0, 0), (.16, .35), (.34, 1), (.48, .35), (.62, 0), (1, 0)]); kick = keys(u, [(0, 0), (.24, .1), (.46, 1), (.60, .3), (.70, 0), (1, 0)])
        S.hips(np.stack([0 * u, .42 + 0 * u, .17 + .05 * pull - .02 * kick], 1), pitch=72 - 20 * pull + 2 * kick); S.turn('spine', -4 - 7 * pull); S.turn('chest', -9 - 10 * pull); S.turn('neck', -18 - 6 * pull); S.turn('head', -26 - 4 * pull); S.bake()
        for s, sg in (('L', 1), ('R', -1)):
            S.arm(s, np.stack([sg * keys(u, [(0, -.06), (.18, .26), (.30, .22), (.42, .02), (.58, -.07), (1, -.06)]), keys(u, [(0, -.12), (.18, -.22), (.32, -.36), (.44, -.28), (.60, -.14), (1, -.12)]), keys(u, [(0, .58), (.18, .46), (.32, .10), (.42, .12), (.60, .55), (1, .58)])], 1), pole=(sg * 1.2, .5, -.2)); S.leg(s, np.stack([sg * keys(u, [(0, .10), (.30, .12), (.47, .26), (.56, .34), (.66, .16), (.74, .09), (1, .10)]), keys(u, [(0, .02), (.3, .02), (.46, -.05), (.56, .02), (.7, .03), (1, .02)]), keys(u, [(0, -.84), (.22, -.82), (.46, -.46), (.56, -.60), (.68, -.82), (1, -.84)])], 1), keys(u, [(0, -58), (.3, -50), (.46, 12), (.56, 8), (.68, -45), (1, -58)]), sg * keys(u, [(0, 0), (.4, 25), (.56, 35), (.7, 0), (1, 0)]), pole=np.stack([sg * keys(u, [(0, .25), (.46, .7), (.7, .3), (1, .25)]), np.full(n, -.55), np.full(n, -.85)], 1), frame='hip')
        self.add('Swim', S.done(), True, note='made')
        # crawl: one arm after the other, the legs flutter, the trunk rolls
        n, fps = 40, 36; T = n / fps; S = Sculpt(r, B, n, fps); t = S.t; u = t / T; roll = 24 * np.sin(2 * math.pi * u); S.hips(np.stack([0 * u, np.full(n, .40), .185 + waves(t, T, (.012, 2, 0))], 1), pitch=80 + waves(t, T, (1.5, 2, 0)), yaw=0); q = qaa(qrot(S.d[:, HIPS], np.array([0, 0, -1.])), np.radians(roll * .7)); S.d[:, HIPS] = qmul(q, S.d[:, HIPS]); S.turn('spine', -3, roll * -.12); S.turn('chest', -8, roll * -.35); S.turn('neck', -20, roll * .4); S.turn('head', -28, roll * .35); S.bake()
        for s, sg, ph in (('L', 1, 0.0), ('R', -1, .5)):
            v = (u + ph) % 1; pt = [(0, (-.02, -.10, .60)), (.14, (.04, -.28, .44)), (.30, (.07, -.42, .10)), (.46, (.12, -.28, -.34)), (.58, (.17, -.02, -.46)), (.70, (.24, .16, -.22)), (.82, (.24, .16, .16)), (.92, (.10, .04, .48)), (1, (-.02, -.10, .60))]; pt = [(a - 1, b) for a, b in pt[-4:-1]] + pt + [(a + 1, b) for a, b in pt[1:3]]; tg = keys(v, pt); tg[:, 0] *= sg
            S.arm(s, tg, pole=np.stack([sg * np.full(n, 1.1), keys(v, [(0, .4), (.35, .6), (.6, .9), (.8, 1.2), (1, .4)]), keys(v, [(0, .2), (.35, -.2), (.6, -.2), (.8, .5), (1, .2)])], 1)); k = np.sin(2 * math.pi * (3 * u + ph)); S.leg(s, np.stack([np.full(n, sg * .07), .01 + .10 * k, -.83 + .035 * np.abs(k)], 1), -56 + 10 * k, pole=(0, -1., -.15), frame='hip')
        self.add('SwimFast', S.done(), True, note='made')

    # over a wall, up on a ledge: one metre high, the wall's face 0.45 m in front of the starting point (the game scales height)
    def climbs(self):
        r = self.rig; B = self.base(); n, fps = 34, 36; S = Sculpt(r, B, n, fps); t = S.t; T = t[-1]; W = -.45
        S.hips(np.stack([keys(t, [(0, 0), (.30, -.10), (.55, -.10), (T, 0)]), keys(t, [(0, -.02), (.16, -.14), (.34, -.50), (.52, -.86), (.72, -1.16), (T, -1.24)]), keys(t, [(0, -.06), (.10, -.12), (.26, .20), (.42, .30), (.58, .16), (.76, -.18), (T, -.02)])], 1), pitch=keys(t, [(0, 10), (.2, 26), (.42, 34), (.6, 20), (.8, 12), (T, 2)]), yaw=keys(t, [(0, 0), (.3, -16), (.5, -22), (T, 0)]), roll=keys(t, [(0, 0), (.25, 14), (.42, 24), (.6, 8), (T, 0)])); S.turn('spine', keys(t, [(0, 4), (.4, 14), (.78, 12), (T, 0)]), keys(t, [(0, 0), (.4, 10), (T, 0)])); S.turn('chest', keys(t, [(0, 2), (.4, 8), (.78, 8), (T, 0)]), keys(t, [(0, 0), (.4, 8), (T, 0)])); S.turn('head', keys(t, [(0, -6), (.4, -22), (.8, -6), (T, 0)])); S.bake()
        S.arm('L', keys(t, [(0, (.13, -.06 - .1, .92)), (.14, (.22, W - .05, 1.02)), (.42, (.22, W - .13, 1.02)), (.56, (.34, -.80, 1.02)), (.75, (.36, -1.14, .95)), (T, (.28, -1.30, .84))]), frame='world', pole=(.8, .8, .2), w=keys(t, [(0, 0), (.12, 1), (.60, 1), (T, 0)])); S.arm('R', keys(t, [(0, (-.13, .05, -.5)), (.2, (-.32, -.10, -.30)), (.45, (-.44, -.05, -.10)), (.7, (-.36, -.16, -.26)), (T, (-.14, -.08, -.53))]))
        S.leg('L', keys(t, [(0, (.12, .06, .10)), (.12, (.11, .05, .12)), (.24, (-.02, -.02, .50)), (.38, (-.22, -.40, 1.12)), (.52, (-.20, -.92, 1.10)), (.66, (.02, -1.28, .55)), (.78, (.12, -1.30, .10)), (T, (.125, -1.16, .10))]), keys(t, [(0, 0), (.14, -38), (.38, -10), (.6, -4), (.74, 6), (.8, 0), (T, 0)])); S.leg('R', keys(t, [(0, (-.12, -.12, .10)), (.14, (-.14, -.10, .14)), (.22, (-.26, -.16, .60)), (.34, (-.46, -.52, 1.16)), (.46, (-.44, -.98, 1.06)), (.58, (-.26, -1.30, .48)), (.69, (-.14, -1.34, .10)), (T, (-.125, -1.16, .10))]), keys(t, [(0, 0), (.16, -30), (.34, 4), (.6, 6), (.7, 0), (T, 0)])); self.add('Vault', S.done(), False, note='made')
        n, fps = 40, 36; S = Sculpt(r, B, n, fps); t = S.t; T = t[-1]
        S.hips(np.stack([0 * t, keys(t, [(0, -.02), (.14, -.10), (.34, -.20), (.58, -.52), (.84, -.80), (T, -.86)]), keys(t, [(0, -.03), (.12, -.13), (.30, .22), (.44, .48), (.62, .70), (.86, .96), (T, .995)])], 1), pitch=keys(t, [(0, 6), (.12, 16), (.36, 22), (.6, 46), (.82, 26), (T, 1)])); S.turn('spine', keys(t, [(0, 2), (.3, 6), (.6, 18), (.85, 8), (T, 0)])); S.turn('chest', keys(t, [(0, 2), (.3, 2), (.6, 10), (T, 0)])); S.turn('head', keys(t, [(0, -8), (.3, -14), (.6, -30), (T, 0)])); S.bake()
        for s, sg, o in (('L', 1, 0.0), ('R', -1, .03)): S.arm(s, keys(t, [(0, (sg * .13, -.10, .90)), (.12, (sg * .20, -.34, 1.06)), (.18 + o, (sg * .22, W - .06, 1.03)), (.56 + o, (sg * .22, W - .10, 1.03)), (.72, (sg * .20, -.74, 1.20)), (T, (sg * .24, -.96, 1.84))]), frame='world', pole=(sg * .8, .9, .1), w=keys(t, [(0, 0), (.12, 1), (.62, 1), (.86, 0), (T, 0)]))
        S.leg('R', keys(t, [(0, (-.12, .06, .10)), (.16, (-.12, .06, .13)), (.32, (-.13, -.16, .50)), (.48, (-.15, -.40, .98)), (.60, (-.15, -.64, 1.10)), (.68, (-.14, -.72, 1.10)), (T, (-.125, -.78, 1.10))]), keys(t, [(0, 0), (.18, -36), (.5, 8), (.62, 0), (T, 0)])); S.leg('L', keys(t, [(0, (.12, .06, .10)), (.20, (.12, .06, .14)), (.36, (.14, -.12, .28)), (.58, (.14, -.20, .66)), (.74, (.16, -.44, 1.20)), (.88, (.14, -.76, 1.12)), (T, (.125, -.78, 1.10))]), keys(t, [(0, 0), (.2, -40), (.55, -50), (.74, -8), (.9, 0), (T, 0)])); self.add('ClimbUp', S.done(), False, note='made')

    # side steps to the left: lead, close, lead, close
    def strafe(self):
        r = self.rig; B = self.base(); T = .64; v = 1.0; S = Sculpt(r, B, N, N / T); u = np.arange(N) / N; vT = v * T; F0 = self.feet0(); sw = .34
        S.hips(np.stack([waves(u, 1, (.012, 1, .1)), 0 * u, -.028 + waves(u, 1, (.012, 2, .15))], 1), pitch=3, yaw=waves(u, 1, (4, 1, .0)), roll=waves(u, 1, (2.2, 1, .6))); S.turn('spine', 3, waves(u, 1, (-2, 1, 0))); S.turn('chest', 1, waves(u, 1, (-2, 1, 0))); S.bake()
        def path(x1, ph):
            q = (u - ph) % 1; st = q < 1 - sw; x = np.where(st, x1 - vT * q, 0); e = x1 - vT * (1 - sw); s_ = (q - (1 - sw)) / sw; x = np.where(st, x, e + (x1 - e) * sstep(0, 1, s_) - vT * 0); z = np.where(st, 0, .065 * np.sin(math.pi * np.clip(s_, 0, 1)) ** 1.2); pit = np.where(st, np.where(q > 1 - sw - .10, -16 * sstep(1 - sw - .10, 1 - sw, q), 0), -16 * (1 - sstep(0, .55, s_))); return x, z, pit
        for s, sg, x1, ph in (('L', 1, .385, 0.0), ('R', -1, -.055, .5)):
            x, z, pit = path(x1, ph); S.foot_at(s, np.stack([x, F0[s][1] + 0 * u, z], 1), pit, 0)
        for s, sg, p_ in (('L', 1, .1), ('R', -1, .6)): S.arm(s, np.stack([sg * (.17 + waves(u, 1, (.02, 1, p_))), -.12 + waves(u, 1, (.04, 1, p_ + .2)), -.51 + waves(u, 1, (.01, 2, p_))], 1))
        A = S.done(); clear_arms(A, r, wrap=True); con = {}
        for s, ph in (('L', 0.0), ('R', .5)): q = (u - ph) % 1; c = q < 1 - sw; con[s] = (c, c & (q < 1 - sw - .06))
        self.add('StrafeL', A, True, con, vT, v, True, 'made, speed %.2f' % v)

    # fists: from the boxer's guard
    def fists(self):
        # everything from one guard: left foot and left hand in front
        o = self.once; o('Cross', '144_20', 6.70, 7.42, speed=1.3, travel=.5, smooth_=.5); o('Body', '144_20', 11.45, 12.12, speed=1.25, travel=.5, smooth_=.5); r = self.rig; G = self.out['Cross']['A']; G0 = Anim(G.D[:1], G.H[:1], 30); PL = {s: r.fk(G.D[:1], G.H[:1])[0, LEG[s][2]] / r.k for s in 'LR'}; both = lambda n: {s: (np.ones(n, bool), np.ones(n, bool)) for s in 'LR'}
        def hand0(S, s): u, _, h = ARM[s]; return tuple(qrot(qinv(S.A.D[:1, CHEST]), (S.P[:1, h] - S.P[:1, u]))[0] / r.k)
        n, fps = 48, 30; S = Sculpt(r, G0, n, fps); u = np.arange(n) / n; t = S.t; S.hips(np.stack([waves(u, 1, (.007, 1, .1)), waves(u, 1, (.006, 1, .4)), -.006 + waves(u, 1, (.009, 2, .2))], 1), yaw=waves(u, 1, (1.5, 1, 0))); S.turn('chest', waves(u, 1, (1.0, 2, .1)), waves(u, 1, (-1.5, 1, .1))); S.bake()
        for s, p_ in (('L', .1), ('R', .4)): h = np.array(hand0(S, s)); S.arm(s, h[None] + np.stack([waves(u, 1, (.008, 1, p_)), waves(u, 1, (.012, 2, p_)), waves(u, 1, (.012, 1, p_ + .3))], 1))
        for s in 'LR': S.leg(s, PL[s], 0, 0)
        self.add('Guard', S.done(), True, both(n), note='made')
        # jab: the front hand, straight out and back
        n, fps = 18, 36; S = Sculpt(r, G0, n, fps); t = S.t; T = t[-1]; S.hips(np.stack([0 * t, keys(t, [(0, 0), (.06, .012), (.15, -.045), (T, 0)]), keys(t, [(0, 0), (.07, -.012), (T, 0)])], 1), yaw=keys(t, [(0, 0), (.06, 3), (.15, -9), (.20, -8), (T, 0)])); S.turn('spine', keys(t, [(0, 0), (.15, 3), (T, 0)]), keys(t, [(0, 0), (.15, -9), (T, 0)])); S.turn('chest', keys(t, [(0, 0), (.15, 3), (T, 0)]), keys(t, [(0, 0), (.05, 4), (.15, -15), (T, 0)])); S.turn('head', 0, keys(t, [(0, 0), (.15, 24), (T, 0)])); S.bake(); h0 = hand0(S, 'L')
        S.arm('L', keys(t, [(0, h0), (.05, (h0[0], h0[1] + .03, h0[2])), (.15, (-.13, -.52, .05)), (.18, (-.13, -.51, .05)), (.36, h0), (T, h0)]), pole=(.55, .2, -1.0)); hr = hand0(S, 'R'); S.arm('R', hr)
        for s in 'LR': S.leg(s, PL[s], keys(t, [(0, 0), (.15, -10 if s == 'R' else 0), (T, 0)]), 0)
        self.add('Jab', S.done(), False, both(n), note='made')
        # hook: the front hand, round from the side, with the hips
        n, fps = 24, 36; S = Sculpt(r, G0, n, fps); t = S.t; T = t[-1]; S.hips(np.stack([keys(t, [(0, 0), (.14, .03), (.26, -.03), (T, 0)]), keys(t, [(0, 0), (.14, .02), (.26, -.04), (T, 0)]), keys(t, [(0, 0), (.12, -.035), (.26, -.01), (T, 0)])], 1), yaw=keys(t, [(0, 0), (.13, 14), (.26, -26), (.36, -22), (T, 0)])); S.turn('spine', 0, keys(t, [(0, 0), (.13, 9), (.25, -16), (.36, -12), (T, 0)])); S.turn('chest', 0, keys(t, [(0, 0), (.13, 10), (.24, -20), (.36, -15), (T, 0)])); S.turn('head', 0, keys(t, [(0, 0), (.13, -14), (.26, 34), (T, 0)])); S.bake(); h0 = hand0(S, 'L')
        S.arm('L', keys(t, [(0, h0), (.13, (.34, -.12, -.06)), (.20, (.26, -.40, -.01)), (.26, (-.06, -.48, .03)), (.34, (-.16, -.38, .02)), (.52, h0), (T, h0)]), pole=(1.0, .25, .05))
        for s in 'LR': S.leg(s, PL[s], keys(t, [(0, 0), (.26, -14 if s == 'L' else 0), (T, 0)]), 0)
        self.add('Hook', S.done(), False, both(n), note='made'); B = self.base(); n, fps = 30, 36; S = Sculpt(r, B, n, fps); t = S.t; T = t[-1]; F0 = self.feet0(); S.hips(np.stack([keys(t, [(0, 0), (.2, .05), (.5, .04), (T, 0)]), keys(t, [(0, 0), (.16, .03), (.32, -.10), (.45, -.06), (T, 0)]), keys(t, [(0, 0), (.14, -.05), (.30, -.01), (.5, -.04), (T, 0)])], 1), pitch=keys(t, [(0, 0), (.2, -10), (.33, -20), (.5, -6), (T, 0)]), yaw=keys(t, [(0, 0), (.2, 8), (.33, 20), (T, 0)])); S.turn('spine', keys(t, [(0, 0), (.2, 12), (.33, 4), (T, 0)]), keys(t, [(0, 0), (.33, -10), (T, 0)])); S.turn('chest', keys(t, [(0, 0), (.2, 10), (.33, 4), (T, 0)]), keys(t, [(0, 0), (.33, -8), (T, 0)])); S.turn('head', keys(t, [(0, 0), (.2, 4), (.33, 10), (T, 0)])); S.bake(); S.foot_at('L', F0['L'], keys(t, [(0, 0), (.3, -4), (T, 0)]), keys(t, [(0, 0), (.3, 14), (T, 0)]))
        S.leg('R', keys(t, [(0, (-.125, .06, .10)), (.10, (-.12, .08, .18)), (.20, (-.10, -.22, .62)), (.27, (-.06, -.62, .88)), (.33, (-.05, -.84, .96)), (.40, (-.06, -.60, .86)), (.52, (-.10, -.22, .50)), (.66, (-.12, .0, .16)), (.74, (-.125, .06, .10)), (T, (-.125, .06, .10))]), keys(t, [(0, 0), (.1, -26), (.22, 14), (.33, 24), (.5, 4), (T, 0)])); g = (.10, -.34, -.16)
        S.arm('L', keys(t, [(0, (.065, -.035, -.53)), (.14, g), (.5, g), (T, (.065, -.035, -.53))])); S.arm('R', keys(t, [(0, (-.065, -.035, -.53)), (.14, (-.12, -.30, -.18)), (.33, (-.26, -.06, -.40)), (.5, (-.14, -.28, -.22)), (T, (-.065, -.035, -.53))])); on = np.ones(n, bool); down = (t < .07) | (t > .72); self.add('Kick', S.done(), False, {'L': (on, on), 'R': (down, down)}, note='made')

    # sitting: hands on the wheel, hands in the lap
    def sits(self, sit):
        """sit: the old seated pose (D, H), which fits the car seats."""
        r = self.rig; B = Anim(sit[0][:1], sit[1][:1], 30); n, fps = 96, 24; T = n / fps
        for nm in ('SitDrive', 'SitRide', 'SitTalk'):
            S = Sculpt(r, B, n, fps); t = S.t; S.turn('spine', waves(t, T, (.6, 1, 0))); S.turn('chest', waves(t, T, (-.9, 1, 0)), waves(t, T, (1.2, 1, .3))); S.turn('head', waves(t, T, (1.2, 1, .2)), waves(t, T, (2.5, 1, .6))); S.bake()
            for s, sg in (('L', 1), ('R', -1)):
                if nm == 'SitDrive': S.arm(s, np.stack([sg * np.full(n, -.02), np.full(n, -.47), -.13 + waves(t, T, (.006, 1, .25 if sg > 0 else .7))], 1), pole=(sg * .9, .35, -1.0))
                else: S.arm(s, np.stack([sg * np.full(n, -.03), -.33 + waves(t, T, (.006, 1, .1)), np.full(n, -.44)], 1), pole=(sg * .9, .5, -.8))
            if nm == 'SitTalk': S.arm('R', np.stack([-.02 + waves(t, T, (.07, 3, .1), (.04, 5, .3)), -.34 + waves(t, T, (.05, 2, .4)), -.20 + waves(t, T, (.07, 4, .2), (.04, 3, .6))], 1), pole=(-.9, .4, -.9))
            self.add(nm, S.done(), True, note='made')

    # crouching still, waving, flinching, and the clips the model files already had
    def rest_of_it(self, old):
        """old: {'Sit': (D, H), ...}: the clips inside the model file that stay as they are."""
        r = self.rig; A = self.src('77_01', 5.0, 9.05, 4, amount=.5, thr=.4); cost, a, b = find_loop(A, r, 2.4, 3.9, 0, None, .6, 3); n = int((b - a) / A.fps * 24 * 1.35); Y = crossfaded(A, a, b, n, min(.5, a / A.fps + .01)) if a > .3 * A.fps else cycle(A, a, b, n, False)[0]; Y = Anim(qsmooth(Y.D, 1.2, True), smooth(Y.H, 1.2, True), 24); Y = calmer(Y, .7); z = float(self.out['CrouchWalk']['A'].H[:, 2].mean()) if 'CrouchWalk' in self.out else .66 * r.k; S = stand(Y, r, stance_feet(r, 1.25, .05), .5, .02, .3, .4); S = stand(Y, r, stance_feet(r, 1.25, .05), .5, .02, .3, .4, drop=float(S.H[:, 2].mean()) - z); clear_arms(S, r, wrap=True); self.add('CrouchIdle', S, True, full_contact(n), note='77_01 cost %.2f hips %.2f' % (cost, z))
        B = self.base(); n, fps = 45, 30; S = Sculpt(r, B, n, fps); t = S.t; T = t[-1]; up = keys(t, [(0, 0), (.28, 1), (1.12, 1), (T, 0)]); sw = np.sin(2 * math.pi * 2.3 * t) * up; S.hips(np.stack([-.012 * up, 0 * t, 0 * t], 1), roll=-1.5 * up); S.turn('spine', 0, 0, 2.5 * up); S.turn('chest', -2 * up, 0, 2 * up); S.turn('head', -2 * up, 0, 5 * up); S.bake()
        for q in 'LR': S.foot_at(q, self.feet0()[q], 0)
        S.arm('R', np.stack([-.11 - .16 * up - .085 * sw, -.07 - .13 * up, -.54 + .76 * up - .02 * np.abs(sw)], 1), pole=np.stack([-.5 - .5 * up, .5 - .2 * up, -1 + 0 * t], 1), hand=(0, 0, -14 * sw)); self.add('Wave', S.done(), False, full_contact(n), note='made')
        n, fps = 40, 36; S = Sculpt(r, B, n, fps); t = S.t; T = t[-1]; k = keys(t, [(0, 0), (.09, .95), (.16, 1), (.42, .72), (T, 0)]); S.hips(np.stack([.02 * k, .05 * k, -.13 * k], 1), pitch=8 * k, yaw=10 * k); S.turn('spine', 14 * k, 8 * k); S.turn('chest', 13 * k, 7 * k); S.turn('neck', 14 * k, 0); S.turn('head', 12 * k, 6 * k); S.bake()
        for q in 'LR': S.foot_at(q, self.feet0()[q], 0)
        S.arm('L', np.stack([.11 - .05 * k, -.07 - .20 * k, -.54 + .66 * k], 1), pole=(.9, -.3, -.8)); S.arm('R', np.stack([-.11 + .03 * k, -.07 - .22 * k, -.54 + .60 * k], 1), pole=(-.9, -.3, -.8)); self.add('Flinch', S.done(), False, full_contact(n), note='made')
        for nm in ('Sit', 'Cower', 'GetUpBack', 'GetUpFront'):
            if nm in old: D, H = old[nm]; A = Anim(qcont(D), H, 30); lp = nm in ('Sit', 'Cower'); A = A.cut(0, len(A) - 1) if lp else A; self.add(nm, A, lp, own_contacts(A, r, .5, .03), note='from the model')
    def everything(self, old): self.locomotion(); self.strafe(); self.idles(); self.gestures(); self.moments(); self.jumps(); self.swims(); self.climbs(); self.fists(); self.sits(old['Sit']); self.rest_of_it(old)

    # ---- the file: Unity's axes (x right, y up, z forward), rotations of every bone relative to its parent measured from the rest pose
    def write(self, path):
        r = self.rig; conv = lambda v: np.stack([-v[..., 0], v[..., 2], -v[..., 1]], -1); o = [b'VGM2', struct.pack('<if', len(BONES), r.leg)]
        for b in range(17): o.append(struct.pack('<3f', *conv(r.head[b])))
        for s in 'LR':
            for q in ('heel', 'roll', 'toe', 'tip'): o.append(struct.pack('<3f', *conv(r.sole[s][q])))
        o.append(struct.pack('<i', len(self.out)))
        for nm, c in self.out.items():
            A = c['A']; n = len(A); d = qcont(A.local()); q = np.stack([d[..., 1], -d[..., 3], d[..., 2], d[..., 0]], -1); h = conv(A.H); o.append(struct.pack('<B', len(nm)) + nm.encode()); o.append(struct.pack('<Biff', (1 if c['loop'] else 0) | (2 if c['gait'] else 0), n, float(A.fps), float(c['stride']))); o.append(np.clip(np.round(h * 8000), -32767, 32767).astype('<i2').tobytes()); o.append(np.clip(np.round(q * 32767), -32767, 32767).astype('<i2').tobytes()); o.append(c['con'].astype(np.uint8).tobytes())
        data = b''.join(o); open(path, 'wb').write(data); self.log('%s: %d clips, %d frames, %.0f KB' % (os.path.basename(path), len(self.out), sum(len(c['A']) for c in self.out.values()), len(data) / 1024))

def calmer(A, k):
    """Head and neck move less around where they usually are."""
    d = A.local()
    for b in (NECK, HEAD): q = qcont(d[:, b]); m = qnorm(q.mean(0)); d[:, b] = qmul(m, qexp(qlog(qmul(qinv(m), q)) * k))
    return Anim.of_local(d, A.H, A.fps)
def full_contact(n): return {s: (np.ones(n, bool), np.ones(n, bool)) for s in 'LR'}
def P_low(A, rig, s):
    """Frame in the middle of a foot's stance."""
    P = rig.fk(A.D, A.H); o = LEG[s][2]; z = (P[:, o] + qrot(A.D[:, o], rig.sole[s]['roll']))[:, 2]; return int(np.argmin(smooth(z, 2, True)))
def cycle_back(A, a, b):
    """A loop of walking backwards: facing -y, moving towards +y."""
    Y, sp = cycle(A, a, b, N); Y = Y.turned(math.pi); Y.H[:, :2] -= Y.H[:, :2].mean(0); return Y, sp

# ------------------------------------------------------------------ run inside Blender
def read_model(path):
    """Rest skeleton, skin and the old clips of a model file."""
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=path); arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); b = arm.data.bones; rest = np.array([np.array(b[n].matrix_local.to_3x3()) for n in BONES]); head = np.array([np.array(b[n].head_local) for n in BONES]); ob = bpy.data.objects['Human']; me = ob.data; V = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3).astype(float); W = np.zeros((len(V), 17)); gi = {g.index: IX[g.name] for g in ob.vertex_groups if g.name in IX}
    for v in me.vertices:
        for g in v.groups:
            if g.group in gi: W[v.index, gi[g.group]] = g.weight
    W /= np.maximum(1e-6, W.sum(1, keepdims=True)); old = {}; arm.animation_data_create(); sc = bpy.context.scene
    for act in bpy.data.actions:
        cn = act.name.split('|')[-1]
        if cn not in ('Sit', 'Cower', 'GetUpBack', 'GetUpFront'): continue
        arm.animation_data.action = act
        try: arm.animation_data.action_slot = act.slots[0]
        except Exception: pass
        f0, f1 = (int(round(x)) for x in act.frame_range); D, H = [], []
        for fr in range(f0, f1 + 1): sc.frame_set(fr); D.append([np.array(arm.pose.bones[n].matrix.to_3x3().normalized()) @ rest[i].T for i, n in enumerate(BONES)]); H.append(np.array(arm.pose.bones['hips'].head))
        old[cn] = (m2q(np.array(D)), np.array(H))
    return Rig(head, V, W), old

if __name__ == '__main__' and '--' in sys.argv:
    a = sys.argv[sys.argv.index('--') + 1:]; models, bvh, out = a[:3]; import mocap; cache = {}
    def clip(n):
        if n not in cache: cache[n] = mocap.Clip(os.path.join(bvh, n + '.bvh'))
        return cache[n]
    for m in (a[3].split(',') if len(a) > 3 else ['human_m', 'human_f']):
        rig, old = read_model(os.path.join(models, m + '.fbx')); B = Builder(rig, m.startswith('human_f'), clip, lambda *x: print('[ANIM]', m, *x, flush=True)); B.everything(old); B.write(os.path.join(out, m + '_anim.bytes'))
