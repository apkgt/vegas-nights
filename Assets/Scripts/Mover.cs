using UnityEngine;

// The moving body of one person (see Motion.cs). Every frame: what the root really did -> which gait, how fast, which way -> a pose ->
// gestures, blows and looks on top -> both feet on the real ground. A foot that carries weight never slides: it is held where it came
// down until it lifts. Standing people keep both feet where they are and take a real step when they have turned or been moved too far.
public class Mover
{
    const int B = MotionLib.B, HIPS = 0, SPINE = 1, CHEST = 2, NECK = 3, HEAD = 4, UL = 5, FL = 6, HL = 7, UR = 8, FR = 9, HR = 10, TL = 11, SL = 12, OL = 13, TR = 14;
    public delegate bool GroundFn(Vector3 p, float up, float down, out Vector3 at, out Vector3 normal);
    public static GroundFn ground, things;      // the floor of the world; what can lie on it (cars, benches): looked at only where the floor is well below

    // ---- set by the game
    public readonly MotionLib lib; public readonly MotionSkel sk; public MotionStyle st; public Vector3 scl = Vector3.one; public bool near = true, mid = true, swim, crouch, carried, aimed, quiet, noFeet; public Vector3? look; public float lookW = 1, effort, steer; public Vector3 shift;      // shift: how much of a clip's own way is given to the root instead
    public bool grounded = true; public float vy;      // in the air: the player's vertical speed
    // ---- what it did (tests and footsteps read these)
    public readonly Quaternion[] P = new Quaternion[B]; public Vector3 H; public float GaitW => gw; public float Phase => phase; public float Speed => v; public bool Moving => gw > .05f; public string Doing => clip != null ? clip.name : "Loco"; public bool Busy(int layer) => lay[layer].c != null; public string LayerName(int i) => lay[i].c != null ? lay[i].c.name : null; public bool FootDown(int s) => feet[s].on; public Vector3 FootOffset(int s) => feet[s].o; public float FootYaw(int s) => feet[s].oy; public bool Stepping(int s) => feet[s].step > 0; public int Steps; public float SlipMax;

    public Mover(MotionLib lib, MotionSkel sk, MotionStyle st)
    {
        this.lib = lib; this.sk = sk; this.st = st; for (int i = 0; i < B; i++) { P[i] = last[i] = last2[i] = Quaternion.identity; } phase = Random.value; idleT = Random.value * 20; nextFidget = Random.Range(7f, 22f); nextIdle = Random.Range(9f, 24f); seed = Random.value * 100; Use(); yaw0 = new float[2]; for (int s = 0; s < 2; s++) { var d = sk.roll[s] - sk.heel[s]; yaw0[s] = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; feet[s].c = sk.roll[s]; }
    }
    MotionClip cWalk, cBrisk, cJog, cRun, cSprint, cBack, cStrafe, cCrouch, cIdle, cCrouchI, cAirA, cAirR, cFall, cSwim0, cSwim1, cSwim2; readonly float[] yaw0; float seed;
    // after the style has changed
    public void Use() { cWalk = lib[st.walk] ?? lib["Walk"]; cBrisk = lib["WalkBrisk"]; cJog = lib["Jog"]; cRun = lib[st.run] ?? lib["Run"]; cSprint = lib["Sprint"]; cBack = lib["WalkBack"]; gaits[0] = cWalk; gaits[1] = cBrisk; gaits[2] = cJog; gaits[3] = cRun; gaits[4] = cSprint; cStrafe = lib["StrafeL"]; cCrouch = lib["CrouchWalk"]; cCrouchI = lib["CrouchIdle"]; cIdle = lib[st.idle] ?? lib["Idle"]; cAirA = lib["JumpAir"]; cAirR = lib["JumpRun"]; cFall = lib["Fall"]; cSwim0 = lib["SwimIdle"]; cSwim1 = lib["Swim"]; cSwim2 = lib["SwimFast"]; }

    // ------------------------------------------------------------------ commands
    Vector2 cmd; float cmdAge = 9; public Vector2 Cmd => cmd;
    public void Go(Vector2 local) { cmd = local; cmdAge = 0; if (clip != null) { if (clipUntilEnd && !clipDone) return; Leave(.28f); } }
    MotionClip clip; float clipT, clipSpeed = 1; bool clipHold, clipUntilEnd, clipDone; public float ClipTime => clipT;
    void Leave(float fade) { clip = null; Blend(fade); for (int s = 0; s < 2; s++) feet[s].step = 0; }
    // a whole-body clip instead of walking and standing; hold: stays on the last frame
    public void PlayClip(MotionClip c, float fade, bool hold, bool untilEnd = false) { if (c == null) return; clip = c; clipT = 0; clipSpeed = 1; clipHold = hold; clipUntilEnd = untilEnd; clipDone = false; if (fade > 0) Blend(fade); else { blendT = 0; snap = true; } }
    // goes on from the pose of the last frame (the pose in between was never shown)
    public void Resume(float fade, bool stand) { snap = false; if (stand) Stand(fade); else Blend(Mathf.Max(.08f, fade)); }
    // where an ankle is in one frame of a clip, on this body
    public Vector3 Ankle(MotionClip c, int f, int side) { if (c == null) return Vector3.zero; int o = f * B, T = side == 0 ? TL : TR; var dh = c.q[o]; var p = c.hips[f] * sk.ratio + dh * sk.off[T]; var dt = dh * c.q[o + T]; p += dt * sk.off[T + 1]; return p + dt * c.q[o + T + 1] * sk.off[T + 2]; }
    public void Stand(float fade) { cmd = Vector2.zero; cmdAge = 0; if (clip != null) { clip = null; } if (fade > 0) Blend(fade); else { blendT = 0; snap = true; gw = gwU = 0; g = su = 0; } Settle(); }

    // ---- layers on top: 0 gestures, 1 what the body does (a punch, a landing), 2 flinching
    public struct Layer { public MotionClip c; public float t, w, rate, fin, fout, gain; public bool mir, loop, legs, stop, hips, pin; public int mask; }
    readonly Layer[] lay = new Layer[3]; static readonly float[][] MASK = {
        new float[] { 0, .55f, 1, .85f, .7f, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0 },      // 0 upper body
        new float[] { 0, .15f, .25f, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0 },      // 1 right arm
        new float[] { 0, .15f, .25f, 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0 },      // 2 left arm
        new float[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 },      // 3 everything
        new float[] { 0, .3f, .5f, .8f, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } };      // 4 head
    public bool Layered(int i, string name, int mask = 0, float fadeIn = .22f, float fadeOut = .35f, float rate = 1, bool loop = false, bool mirror = false, float gain = 1, bool legs = true, float start = 0)
    {
        var c = lib.Find(name); if (c == null) return false; if (lay[i].c != null && lay[i].w > .15f) Blend(.22f); lay[i] = new Layer { c = c, w = 0, t = start, rate = rate, fin = Mathf.Max(.01f, fadeIn), fout = Mathf.Max(.01f, fadeOut), gain = gain, mir = mirror, loop = loop, mask = mask, legs = legs, hips = mask == 3, pin = c.name == "JumpUp" || c.name == "Land" || c.name == "LandHard" || c.name == "Kick" }; return true;
    }
    public void StopLayer(int i, float fade = .25f) { if (lay[i].c == null) return; lay[i].stop = true; lay[i].fout = Mathf.Max(.01f, fade); }
    public float LayerTime(int i) => lay[i].c != null ? lay[i].t : -1; public float LayerW(int i) => lay[i].c != null ? lay[i].w : 0;

    // ---- moments
    float launchT = 9, landT = 9, airT, airW, dip, dipV; bool jumping, airMir, launchRun; float airSpeed, prepT, prepRate; float Hold => launchRun ? .04f : .075f;
    // the leg that is in front when the feet leave the ground stays in front; the moment is when the other one is stretched out behind, so the
    // last step before it is made a little quicker or slower (and nobody waits longer than a fifth of a second)
    bool RightAhead => phase >= .19f && phase < .69f; float phaseV; public float PushOffIn() { if (phaseV < .2f) return .13f; float a = Mathf.Repeat(.31f - Mathf.Repeat(phase, .5f), .5f); if (a > .46f) a = 0; prepT = Mathf.Clamp(a / phaseV, .05f, .20f); prepRate = a / prepT; return prepT; }
    public void JumpPrep() { Layered(1, "JumpUp", 3, .05f, .10f); jumping = true; launchT = 9; if (v > 2) dipV -= 1.9f; }
    public void Launch(bool running) { launchT = 0; launchRun = running; prepT = 0; jumping = true; airSpeed = v; airMir = RightAhead; StopLayer(1, .09f); if (running) Blend(.12f); }
    public void Landed(float impact)
    {
        landT = 0; jumping = false; airT = 0; if (impact < 1.6f) return; Blend(.12f); bool run = v > 1.5f || cmd.sqrMagnitude > 1; if (run && airW > .5f) phase = airMir ? .48f : .98f; if (impact > 9.5f && !run) Layered(1, "LandHard", 3, .04f, .25f); else if (!run && impact > 3.2f) Layered(1, "Land", 3, .04f, .22f, Mathf.Lerp(1.25f, .95f, (impact - 3) / 6)); else dipV -= Mathf.Min(impact, 12) * (run ? .48f : .24f);
    }
    // a blow: which way it pushes (world), how hard (1 = a punch), from how high up on the body (0 hips .. 1 head)
    Vector3 hitA, hitV, hitH, hitHV; float hitUp; public void Hit(Vector3 dir, float k, float up = .6f) { var l = Quaternion.Inverse(rot) * dir; l.y = 0; if (l.sqrMagnitude > 1e-4f) l.Normalize(); hitUp = Mathf.Lerp(hitUp, up, .7f); hitV += new Vector3(l.z, -l.x * .5f, -l.x) * (430 * k * Mathf.Lerp(.6f, 1.15f, up)); hitHV += l * (1.15f * k); }
    float startle; public void Startle(float k) { startle = Mathf.Max(startle, k); }

    // ------------------------------------------------------------------ mixing poses
    static readonly Quaternion[] acc = new Quaternion[B], tmp = new Quaternion[B]; static Vector3 accH; float conL, conR, swL, swR;
    static void Clear() { for (int i = 0; i < B; i++) acc[i] = new Quaternion(0, 0, 0, 0); accH = Vector3.zero; }
    // w: how much of this clip for hips and legs, wu: for trunk and arms (they change their way of moving more slowly than the legs)
    void Add(MotionClip c, float f, float w, bool mir, bool contacts, float wu = -1)
    {
        if (wu < 0) wu = w; if (c == null || w <= 1e-4f && wu <= 1e-4f) return; int n = c.n, i0, i1; if (c.loop) { f = Mathf.Repeat(f, n); i0 = (int)f; if (i0 >= n) i0 = 0; i1 = i0 + 1; if (i1 >= n) i1 = 0; } else { f = Mathf.Clamp(f, 0, n - 1); i0 = (int)f; i1 = Mathf.Min(i0 + 1, n - 1); } f -= i0; if (f < 0) f = 0; var q = c.q; int a = i0 * B, b = i1 * B; float g0 = 1 - f;
        for (int k = 0; k < B; k++)
        {
            int s = mir ? MotionLib.MIR[k] : k; var u = q[a + s]; var o = q[b + s]; float d = u.x * o.x + u.y * o.y + u.z * o.z + u.w * o.w, f1 = d < 0 ? -f : f; float x = u.x * g0 + o.x * f1, y = u.y * g0 + o.y * f1, z = u.z * g0 + o.z * f1, ww = u.w * g0 + o.w * f1; if (mir) { y = -y; z = -z; }
            var r = acc[k]; float wk = k >= SPINE && k <= HR ? wu : w, m = r.x * x + r.y * y + r.z * z + r.w * ww < 0 ? -wk : wk; r.x += x * m; r.y += y * m; r.z += z * m; r.w += ww * m; acc[k] = r;
        }
        var h = c.hips[i0] * g0 + c.hips[i1] * f; if (mir) h.x = -h.x; accH += h * (w * sk.ratio); if (contacts) { bool l = c.L(f < .5f ? i0 : i1), rr = c.R(f < .5f ? i0 : i1); if (mir) { bool x = l; l = rr; rr = x; } if (l) conL += w; if (rr) conR += w; }
    }
    static void Normal(Quaternion[] o) { for (int i = 0; i < B; i++) { var q = o[i]; float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w); if (m < 1e-6f) { o[i] = Quaternion.identity; continue; } m = 1 / m; q.x *= m; q.y *= m; q.z *= m; q.w *= m; o[i] = q; } }
    static Quaternion Nlerp(Quaternion a, Quaternion b, float t) { float d = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w, u = 1 - t, s = d < 0 ? -t : t; var q = new Quaternion(a.x * u + b.x * s, a.y * u + b.y * s, a.z * u + b.z * s, a.w * u + b.w * s); float m = 1 / Mathf.Max(1e-6f, Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w)); q.x *= m; q.y *= m; q.z *= m; q.w *= m; return q; }
    static Quaternion Conj(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);
    static Quaternion Rx(float deg) { float a = deg * .00872664626f; return new Quaternion(Mathf.Sin(a), 0, 0, Mathf.Cos(a)); }
    static Quaternion Ry(float deg) { float a = deg * .00872664626f; return new Quaternion(0, Mathf.Sin(a), 0, Mathf.Cos(a)); }
    static Quaternion Rz(float deg) { float a = deg * .00872664626f; return new Quaternion(0, 0, Mathf.Sin(a), Mathf.Cos(a)); }
    static Quaternion FromTo(Vector3 a, Vector3 b) { float la = a.magnitude, lb = b.magnitude; if (la < 1e-6f || lb < 1e-6f) return Quaternion.identity; a /= la; b /= lb; float d = Vector3.Dot(a, b); if (d < -.9999f) return Rx(180); var c = Vector3.Cross(a, b); float w = 1 + d, m = 1 / Mathf.Sqrt(w * w + c.sqrMagnitude); return new Quaternion(c.x * m, c.y * m, c.z * m, w * m); }
    static Vector3 Log(Quaternion q) { if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w); float s = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z); if (s < 1e-5f) return new Vector3(q.x, q.y, q.z) * 2; float a = 2 * Mathf.Atan2(s, q.w) / s; return new Vector3(q.x * a, q.y * a, q.z * a); }
    static Quaternion Exp(Vector3 v) { float a = v.magnitude; if (a < 1e-5f) return new Quaternion(v.x * .5f, v.y * .5f, v.z * .5f, 1); float s = Mathf.Sin(a * .5f) / a; return new Quaternion(v.x * s, v.y * s, v.z * s, Mathf.Cos(a * .5f)); }
    static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    static float Follow(float x, float to, float rate, float dt) => Mathf.Lerp(x, to, 1 - Mathf.Exp(-rate * dt));

    // ------------------------------------------------------------------ one frame
    Vector3 pos, lastPos, velW; Quaternion rot = Quaternion.identity, lastRot = Quaternion.identity; float yaw, lastYaw, yawV, v, vs, vs0, g, gw, phase, th, hipT, backW, strW, crouchW, swimW, swimP, idleT, nextIdle, nextFidget, stillT, leanP, leanR, accF, seed2, pelvis, pelvisV, pelvisTo, floatG, sag, stepY, ikW, breathT, stopT; bool first = true, back, started;
    public Vector3 Velocity => velW; public void Teleported() { first = true; }
    void Settle() { for (int s = 0; s < 2; s++) { feet[s].o = feet[s].ro = Vector3.zero; feet[s].oy = feet[s].roy = 0; feet[s].step = 0; } }

    // root: where the person is and looks (upright unless lying or sitting in something). Fills P and H.
    public void Tick(float dt, Vector3 rootPos, Quaternion rootRot)
    {
        pos = rootPos; rot = rootRot; var fw = rot * Vector3.forward; bool upright = rot.x * rot.x + rot.z * rot.z < .006f; yaw = Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg; if (first) { lastPos = pos; lastRot = rot; lastYaw = yaw; velW = Vector3.zero; Settle(); stepY = 0; pelvis = pelvisV = 0; }
        var dp = pos - lastPos; float size = sk.ratio * scl.y; if (!first && (dp.x * dp.x + dp.z * dp.z > Mathf.Pow(Mathf.Max(.8f, 16 * dt), 2) || Mathf.Abs(dp.y) > 1.6f)) { dp = Vector3.zero; lastPos = pos; lastRot = rot; lastYaw = yaw; velW = Vector3.zero; Settle(); stepY = 0; g = gw = gwU = su = 0; snap = true; }
        if (dt > 1e-5f) { float dy = Mathf.DeltaAngle(lastYaw, yaw) / dt; yawV = Follow(yawV, Mathf.Clamp(dy, -720, 720), 16, dt); var vw = new Vector3(dp.x, 0, dp.z) / dt; velW = Vector3.Lerp(velW, vw, 1 - Mathf.Exp(-dt * 22)); }
        sag = 0; Intent(dt, size, upright); Base(dt, size); Layers(dt); if (blendReq > 0) StartBlend(dt); ApplyBlend(dt); Keep(dt); if (mid) Extras(dt); if (near && upright && !carried && !noFeet) Feet(dt, size); else { ikW = 0; for (int s = 0; s < 2; s++) { feet[s].valid = false; feet[s].o = feet[s].ro = Vector3.zero; feet[s].oy = feet[s].roy = feet[s].lf = 0; } H.y += stepY / scl.y; stepY = Follow(stepY, 0, 10, dt); }
        lastPos = pos; lastRot = rot; lastYaw = yaw; first = false;
    }

    // what the legs should be doing
    void Intent(float dt, float size, bool upright)
    {
        cmdAge += dt; float real = velW.magnitude, c = cmd.magnitude; bool told = cmdAge < .4f; float want; if (clip != null || carried || !upright) want = 0; else if (told) want = c < .05f ? (real > .28f ? real : 0) : Mathf.Min(real, c * 1.35f + .25f); else want = real > .2f ? real : 0; if (want < .06f) want = 0; if (!grounded && !swim) want = Mathf.Min(want, g);
        float g0 = g; g = Mathf.MoveTowards(g, want, dt * (want > g ? 7.5f : 6.5f)); float v0 = v; v = want; vs = Follow(vs, want, 20, dt); accF = Follow(accF, dt > 0 ? Mathf.Clamp((vs - vs0) / dt, -14, 14) : 0, 9, dt); vs0 = vs;
        var l = Quaternion.Inverse(rot) * velW; if (want > .12f) { float a = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg; th = Mathf.MoveTowardsAngle(th, a, dt * 900); if (g0 < .12f) th = a; }
        float aa = Mathf.Abs(Mathf.DeltaAngle(0, th)); back = back ? aa > 88 : aa > 108; if (want <= .06f) back = false; float lib0 = g / size, side = (1 - Smooth(1.05f, 1.6f, lib0)) * Smooth(52, 80, aa) * (1 - Smooth(100, 128, aa)) * (crouch ? 0 : 1); strW = Follow(strW, want > 0 ? side * Mathf.Sign(Mathf.DeltaAngle(0, th)) : 0, 9, dt); backW = Mathf.MoveTowards(backW, back ? 1 : 0, dt * 6);
        float ht = want > .06f ? back ? Mathf.Clamp(Mathf.DeltaAngle(180, th), -58, 58) : Mathf.Clamp(Mathf.DeltaAngle(0, th), -72, 72) : 0; ht *= 1 - Mathf.Abs(strW) * .85f; hipT = Mathf.MoveTowards(hipT, Follow(hipT, ht, 10, dt), dt * 430); crouchW = Mathf.MoveTowards(crouchW, crouch ? 1 : 0, dt * 3.6f); swimW = Mathf.MoveTowards(swimW, swim ? 1 : 0, dt * 2.6f); stillT = want > 0 || Mathf.Abs(yawV) > 25 ? 0 : stillT + dt; stopT = want > 0 ? 0 : stopT + dt;
        if (!grounded && !swim) { airT += dt; airSpeed = Mathf.Max(airSpeed * Mathf.Exp(-dt), real); } else airT = 0; bool up = !grounded && !swim && clip == null && (jumping && launchT < 5 || airT > .16f); if (up && airW <= 0 && launchT > 5) airMir = RightAhead; airW = Mathf.MoveTowards(airW, up ? 1 : 0, dt * (up ? 11 : 8)); if (launchT < 5) launchT += dt; landT += dt; if (grounded && launchT > .25f && launchT < 5) { launchT = 9; jumping = false; }
    }
    // how much of each gait at this speed (body of size 1): walk, brisk walk, jog, run, sprint; every change is gradual
    static readonly float[] wL = new float[5], wU = new float[5]; readonly MotionClip[] gaits = new MotionClip[5]; float su, gwU;
    void Weights(float s, float[] w) { float vw = cWalk.speed, br = Smooth(Mathf.Max(1.2f, vw * 1.25f), Mathf.Max(1.75f, vw * 1.5f), s), jg = Smooth(1.8f, 2.75f, s), rn = Smooth(2.95f, 3.7f, s), sp = Smooth(4.1f, 5.4f, s); w[0] = (1 - jg) * (1 - br); w[1] = (1 - jg) * br; w[2] = jg * (1 - rn); w[3] = rn * (1 - sp); w[4] = sp; }
    void Base(float dt, float size)
    {
        conL = conR = 0; Clear(); if (clip != null)
        {
            clipT += dt * clipSpeed; if (!clip.loop && clipT >= clip.len) { clipT = clip.len; clipDone = true; if (!clipHold) { Leave(.3f); Base(0, size); return; } } Add(clip, clipT * clip.fps, 1, false, true); Normal(acc); System.Array.Copy(acc, P, B); H = accH + shift * sk.ratio; gw = Mathf.MoveTowards(gw, 0, dt * 6); gwU = Mathf.MoveTowards(gwU, 0, dt * 6); su = Mathf.MoveTowards(su, 0, dt * 6); return;
        }
        float s = g / size, stride = 0, cad = 0; su = Mathf.MoveTowards(su, g, dt * (g > su ? 6.5f : 5)); Weights(s, wL); Weights(su / size, wU); for (int i = 0; i < 5; i++) { stride += gaits[i].stride * wL[i]; cad += wL[i] / gaits[i].len; } float bk = backW, ss = Mathf.Abs(strW), fwd = (1 - bk) * (1 - ss), cr = crouchW;
        // backwards and sideways have one clip each
        float strB = cBack.stride, cadB = 1 / cBack.len, strS = cStrafe.stride, cadS = 1 / cStrafe.len, strC = cCrouch.stride, cadC = 1 / cCrouch.len; float str = (stride * fwd + strB * bk * (1 - ss) + strS * ss) * (1 - cr) + strC * cr, ca = (cad * fwd + cadB * bk * (1 - ss) + cadS * ss) * (1 - cr) + cadC * cr;
        float real = v / size, rho = vs / size / Mathf.Max(.05f, str * ca), target = v <= .05f ? 0 : Mathf.Clamp01(Mathf.Pow(rho / .9f, .6f)); if (st.stiff > 0) target *= 1 - st.stiff * .16f; if (v > .05f && gw < .02f && !started) { started = true; StartPhase(); } if (v <= .05f) started = false; gw = Mathf.MoveTowards(gw, target, dt * (target > gw ? 7.5f : Mathf.Lerp(4.6f, 3.2f, (s - 2) / 3)));
        warp = near && rho > 1 ? Mathf.Min(1.34f, Mathf.Pow(rho, .42f)) : 1; float f = real / Mathf.Max(.14f, str * Mathf.Max(gw, .25f) * warp); if (v <= .05f && gw > .03f) f = Mathf.Max(f, ca * .72f * Mathf.Clamp01(gw * 2)); f = Mathf.Min(f, ca * 2.1f); if (prepT > 0) { prepT -= dt; f = prepRate; } else if (!grounded && !swim) f *= .15f; else phaseV = f; phase = Mathf.Repeat(phase + f * dt, 1);
        gwU = Mathf.MoveTowards(gwU, gw, dt * 5.2f); idleT += dt; Choose(dt); float iw = 1 - gw, iwU = 1 - gwU; bool mir = st.mirror; float fi = idleT * cIdle.fps;
        if (iw > 0 || iwU > 0) { Add(cIdle, fi, iw * (1 - cr), mir, true, iwU * (1 - cr)); if (cr > 0) Add(cCrouchI, idleT * cCrouchI.fps, iw * cr, mir, true, iwU * cr); }
        if (gw > 0 || gwU > 0)
        {
            float k = gw * (1 - cr), ku = gwU * (1 - cr); for (int i = 0; i < 5; i++) Add(gaits[i], phase * gaits[i].n, k * fwd * wL[i], false, true, ku * fwd * wU[i]); if (bk > 0) Add(cBack, phase * cBack.n, k * bk * (1 - ss), false, true, ku * bk * (1 - ss)); if (ss > 0) Add(cStrafe, (strW > 0 ? phase + .5f : phase) * cStrafe.n, k * ss, strW > 0, true, ku * ss);
            if (cr > 0) Add(cCrouch, (bk > .5f ? 1 - phase : phase) * cCrouch.n, gw * cr, false, true, gwU * cr);
        }
        if (swimW > 0) { Normal(acc); accH.x *= 1; float u = Smooth(0, 1, swimW); System.Array.Copy(acc, tmp, B); var h = accH; float sw = velW.magnitude / size, m1 = Smooth(.35f, 1.0f, sw), m2 = Smooth(1.75f, 2.3f, sw); swimP = Mathf.Repeat(swimP + dt * Mathf.Lerp(1 / cSwim0.len, Mathf.Lerp(1 / cSwim1.len, 1 / cSwim2.len, m2) * Mathf.Clamp(sw / Mathf.Lerp(1.4f, 2.4f, m2), .75f, 1.35f), m1), 1); Clear(); Add(cSwim0, swimP * cSwim0.n, 1 - m1, false, false); Add(cSwim1, swimP * cSwim1.n, m1 * (1 - m2), false, false); Add(cSwim2, swimP * cSwim2.n, m1 * m2, false, false); Normal(acc); for (int i = 0; i < B; i++) acc[i] = Nlerp(tmp[i], acc[i], u); accH = Vector3.Lerp(h, accH, u); conL *= 1 - u; conR *= 1 - u; }
        else if (airW > 0)
        {
            Normal(acc); System.Array.Copy(acc, tmp, B); var h = accH; float u = Mathf.Clamp01((5.6f - vy) / 11.2f), rj = Smooth(.8f, 2.2f, airSpeed), fl = Smooth(-6.4f, -9.5f, vy); Clear(); Add(cAirA, u * (cAirA.n - 1), (1 - rj) * (1 - fl), false, false); Add(cAirR, u * (cAirR.n - 1), rj * (1 - fl), airMir, false); Add(cFall, idleT * cFall.fps, fl, false, false); Normal(acc); float k = Smooth(0, 1, airW); for (int i = 0; i < B; i++) acc[i] = Nlerp(tmp[i], acc[i], k); accH = Vector3.Lerp(h, accH, k); conL *= 1 - k; conR *= 1 - k;
        }
        Normal(acc); System.Array.Copy(acc, P, B); H = accH;
        // hips turn part of the way towards where the legs go, the legs the rest, the trunk stays
        if (Mathf.Abs(hipT) > .3f && gw > 0) { float t = hipT * Mathf.Clamp01(gw * 1.4f), t1 = t * .6f, t2 = t - t1; P[HIPS] = Ry(t1) * P[HIPS]; H = Ry(t1) * H; var ih = Conj(P[HIPS]); var q = ih * Ry(t2) * P[HIPS]; P[TL] = q * P[TL]; P[TR] = q * P[TR]; P[SPINE] = ih * Ry(-t1 * .5f) * P[HIPS] * P[SPINE]; var ds = P[HIPS] * P[SPINE]; P[CHEST] = Conj(ds) * Ry(-t1 * .5f) * ds * P[CHEST]; }
        // arms: how far this person swings them
        float arm = Mathf.Lerp(1, st.arms, gw) * (aimed ? .55f : 1); if (Mathf.Abs(arm - 1) > .02f && gw > .05f && mid) { for (int k = 0; k < 2; k++) { int u = k == 0 ? UL : UR; P[u] = Scale(P[u], cIdle.q[u], arm); } }
    }
    float warp = 1;
    static Quaternion Scale(Quaternion q, Quaternion mean, float k) { var r = Log(Conj(mean) * q) * k; return mean * Exp(r); }
    // the foot that is behind (or on the inside of the way) goes first
    void StartPhase() { var l = Quaternion.Inverse(rot) * (feet[1].o - feet[0].o); bool right = Mathf.Abs(l.z) > .05f ? l.z < 0 : Mathf.Abs(strW) > .3f ? strW > 0 : Random.value < .5f; phase = right ? .055f : .555f; }
    void Choose(float dt)
    {
        if (gw > .02f) { nextFidget = Mathf.Max(nextFidget, idleT + 4); return; } if (idleT > nextIdle) { nextIdle = idleT + Random.Range(11f, 26f); var n = lib[st.idles[Random.Range(0, st.idles.Length)]]; if (n != null && n != cIdle && !quiet && crouchW <= 0) { cIdle = n; Blend(.9f); } }
        if (idleT > nextFidget) { nextFidget = idleT + Random.Range(12f, 32f); if (!quiet && !aimed && lay[0].c == null && lay[1].c == null && crouchW <= 0 && st.fidgets.Length > 0 && stillT > 3 && grounded && !look.HasValue) Layered(0, st.fidgets[Random.Range(0, st.fidgets.Length)], 3, .5f, .6f, 1, false, st.mirror); }
    }
    void Layers(float dt)
    {
        for (int i = 0; i < 3; i++)
        {
            if (lay[i].c == null) continue; ref var L = ref lay[i]; L.t += dt * L.rate; var c = L.c; bool over = L.stop || !L.loop && L.t >= c.len - L.fout * L.rate; L.w = Mathf.MoveTowards(L.w, over ? 0 : 1, dt / (over ? L.fout : L.fin)); if (over && L.w <= 0) { L.c = null; continue; }
            float f = L.t * c.fps; if (!L.loop && !c.loop) f = Mathf.Min(f, c.n - 1); float keepL = conL, keepR = conR; conL = conR = 0; Clear(); Add(c, f, 1, L.mir, true); float cl = conL, cr = conR; conL = keepL; conR = keepR; Normal(acc); float w = Smooth(0, 1, L.w) * L.gain; var m = MASK[L.mask]; bool full = L.mask == 3; float legs = full && L.legs ? Mathf.Clamp01(1 - gw * 2.2f) : full ? 0 : 0;
            // an upper body laid on running legs keeps its own direction in space, not the hips' twisting
            for (int k = 0; k < B; k++) { float q = m[k]; if (full && (k >= TL || k == HIPS)) q = legs; else if (full && k == SPINE) q = Mathf.Lerp(.5f, 1, legs); if (q > 0) P[k] = Nlerp(P[k], acc[k], q * w); } if (full && legs > 0) H = Vector3.Lerp(H, accH, legs * w); if (full && L.hips) { conL = Mathf.Lerp(conL, cl, legs * w); conR = Mathf.Lerp(conR, cr, legs * w); }
        }
    }

    // ------------------------------------------------------------------ no pops: what is left of the old pose fades out
    readonly Quaternion[] last = new Quaternion[B], last2 = new Quaternion[B]; readonly Vector3[] off = new Vector3[B], offV = new Vector3[B]; Vector3 lastH, lastH2, offH, offHV; float blendReq, blendT, blendW, lastDt = .016f; bool snap = true, warm;
    public void Blend(float seconds) { blendReq = Mathf.Max(blendReq, seconds); }
    void StartBlend(float dt)
    {
        float T = Mathf.Max(.06f, blendReq); blendReq = 0; if (snap || !warm) { snap = false; blendT = 0; return; } blendW = 5.6f / T; blendT = T * 1.25f; float idt = 1 / Mathf.Max(.004f, lastDt);
        for (int i = 0; i < B; i++) { off[i] = Log(last[i] * Conj(P[i])); var w = Log(last[i] * Conj(last2[i])) * idt; offV[i] = Vector3.ClampMagnitude(w, 9) * .55f; }
        offH = lastH - H; offHV = Vector3.ClampMagnitude((lastH - lastH2) * idt, 2.5f) * .5f;
    }
    void ApplyBlend(float dt)
    {
        if (snap) { snap = false; blendT = 0; } if (blendT <= 0) return; blendT -= dt; float w = blendW, e = Mathf.Exp(-w * dt); for (int i = 0; i < B; i++) { var j = offV[i] + off[i] * w; off[i] = (off[i] + j * dt) * e; offV[i] = (offV[i] - j * (w * dt)) * e; P[i] = Exp(off[i]) * P[i]; }
        var jh = offHV + offH * w; offH = (offH + jh * dt) * e; offHV = (offHV - jh * (w * dt)) * e; H += offH;
    }
    void Keep(float dt) { if (dt <= 0) return; lastDt = dt; for (int i = 0; i < B; i++) { last2[i] = last[i]; last[i] = P[i]; } lastH2 = lastH; lastH = H; warm = true; }

    // ------------------------------------------------------------------ posture, lean, breath, looking, blows
    float lookY, lookP, lookK, turnLag;
    void Extras(float dt)
    {
        bool loco = clip == null; float up = loco ? 1 - swimW : 0, air = 1 - airW; if (loco)
        {
            // lean into bends and into speeding up, back when stopping
            float k = up * air, r = Mathf.Clamp(-(g * yawV * Mathf.Deg2Rad) / 9.81f * 34, -13, 13) * Smooth(.8f, 3, g), p = Mathf.Clamp(accF * .85f, -7, 8) * Mathf.Cos(th * Mathf.Deg2Rad); leanR = Follow(leanR, r * k, 7, dt); leanP = Follow(leanP, p * k, 7, dt); if (Mathf.Abs(leanR) + Mathf.Abs(leanP) > .1f) { var q = Rz(leanR * .72f) * Rx(leanP * .6f); P[HIPS] = q * P[HIPS]; H = q * H; P[SPINE] = Rz(leanR * .2f) * Rx(leanP * .4f) * P[SPINE]; P[HEAD] = Rz(-leanR * .55f) * Rx(-leanP * .5f) * P[HEAD]; }
            // posture: hunched, chin up, head to one side, a little knock
            float h = st.hunch * up; if (h != 0 || st.slouch != 0) { P[SPINE] = Rx(h * .45f + st.slouch * .5f * up) * P[SPINE]; P[CHEST] = Rx(h * .55f) * P[CHEST]; P[NECK] = Rx(h * .25f) * P[NECK]; P[HEAD] = Rz(st.tilt * up) * Rx(-h * .75f - st.chin * up) * P[HEAD]; }
            if (steer != 0) steer = 0; if (st.old) { H.y -= .012f * sk.ratio * up; sag += .012f * sk.ratio * up; P[FL] = Rx(-7 * up) * P[FL]; P[FR] = Rx(-7 * up) * P[FR]; }
        }
        // the hands go round with the wheel
        else if (Mathf.Abs(steer) > .01f) { P[UL] = Rx(-steer * 13) * P[UL]; P[UR] = Rx(steer * 13) * P[UR]; P[FL] = Rx(steer * 5) * P[FL]; P[FR] = Rx(-steer * 5) * P[FR]; P[CHEST] = Rz(-steer * 1.5f) * P[CHEST]; P[HEAD] = Ry(steer * 9) * P[HEAD]; }
        effort = Mathf.MoveTowards(effort, g > 4.6f ? 1 : 0, dt * (g > 4.6f ? .09f : .05f)); breathT += dt * Mathf.Lerp(.25f, .62f, effort) * 6.2832f; float br = Mathf.Sin(breathT) * Mathf.Lerp(.55f, 2.4f, effort) * (1 - gw * .7f) * up; P[CHEST] = Rx(-br) * P[CHEST]; P[NECK] = Rx(br * .7f) * P[NECK]; P[UL] = Rz(-br * .5f) * P[UL]; P[UR] = Rz(br * .5f) * P[UR];
        if (near) { float t = Time.time * .31f + seed, a = (1 - gw) * st.sway * up; P[NECK] = Ry((Mathf.PerlinNoise(t, seed) - .5f) * 5 * a) * Rx((Mathf.PerlinNoise(seed, t * 1.2f) - .5f) * 3 * a) * P[NECK]; }
        Look(dt); Blows(dt);
    }
    void Look(float dt)
    {
        float want = look.HasValue ? Mathf.Clamp01(lookW) : 0; lookK = Mathf.MoveTowards(lookK, want, dt * 2.6f); if (lookK <= .001f) { lookY = lookP = 0; return; } var dS = P[HIPS] * P[SPINE]; var dC = dS * P[CHEST]; var dN = dC * P[NECK]; var dH = dN * P[HEAD]; var f = dH * Vector3.forward; float cy = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, cp = Mathf.Asin(Mathf.Clamp(f.y, -1, 1)) * Mathf.Rad2Deg, ty = lookY, tp = lookP;
        if (look.HasValue) { var l = Quaternion.Inverse(rot) * (look.Value - pos); l.x /= scl.x; l.y /= scl.y; l.z /= scl.z; l -= H + P[HIPS] * sk.off[SPINE] + dS * sk.off[CHEST] + dC * sk.off[NECK] + dN * (sk.off[HEAD] * 1.5f); float y = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, -78, 78), p = Mathf.Clamp(Mathf.Atan2(l.y, Mathf.Sqrt(l.x * l.x + l.z * l.z)) * Mathf.Rad2Deg, -38, 34); float k = 1 - Mathf.Exp(-dt * 7.5f); lookY = Mathf.LerpAngle(lookY, y, k); lookP = Mathf.Lerp(lookP, p, k); ty = lookY; tp = lookP; }
        float s = Smooth(0, 1, lookK), yw = Mathf.Clamp(Mathf.DeltaAngle(cy, ty), -82, 82) * s, pt = Mathf.Clamp(tp - cp, -45, 45) * s; var fr = Ry(cy + yw * .5f) * Vector3.right; Quaternion T(float k) => Exp(fr * (-pt * k * Mathf.Deg2Rad)) * Ry(yw * k);
        var c2 = T(.16f) * dC; P[CHEST] = Conj(dS) * c2; var n2 = T(.52f) * dN; P[NECK] = Conj(c2) * n2; var h2 = T(1f) * dH; P[HEAD] = Conj(n2) * h2; var fixU = Conj(c2) * Exp(Vector3.up * (-yw * .10f * Mathf.Deg2Rad)) * c2; P[UL] = fixU * P[UL]; P[UR] = fixU * P[UR];
    }
    void Blows(float dt)
    {
        if (startle > 0) { startle = Mathf.MoveTowards(startle, 0, dt * 1.6f); float s = Smooth(0, 1, startle); P[SPINE] = Rx(7 * s) * P[SPINE]; P[CHEST] = Rx(6 * s) * P[CHEST]; P[NECK] = Rx(8 * s) * P[NECK]; P[HEAD] = Rx(6 * s) * P[HEAD]; H.y -= .05f * s * sk.ratio; sag += .05f * s * sk.ratio; P[UL] = Rx(-14 * s) * P[UL]; P[UR] = Rx(-14 * s) * P[UR]; P[FL] = Rx(-34 * s) * P[FL]; P[FR] = Rx(-34 * s) * P[FR]; }
        if (dip != 0 || dipV != 0) { for (float left = Mathf.Min(dt, .1f); left > 1e-5f; left -= .02f) { float q = Mathf.Min(left, .02f); dipV += (-dip * 135 - dipV * 20f) * q; dip += dipV * q; } dip = Mathf.Max(dip, -.26f); if (Mathf.Abs(dip) < .0004f && Mathf.Abs(dipV) < .01f) dip = dipV = 0; H.y += dip * sk.ratio; sag -= dip * sk.ratio; float a = -dip * 100; P[SPINE] = Rx(a * .6f) * P[SPINE]; P[CHEST] = Rx(a * .5f) * P[CHEST]; P[HEAD] = Rx(-a * .7f) * P[HEAD]; }
        if (hitA.sqrMagnitude < 1e-3f && hitV.sqrMagnitude < 1e-2f && hitH.sqrMagnitude < 1e-7f) return; int n = Mathf.Clamp(Mathf.CeilToInt(dt / .012f), 1, 6); float h = dt / n; for (int i = 0; i < n; i++) { hitV += (-hitA * 130 - hitV * 15) * h; hitA += hitV * h; hitHV += (-hitH * 95 - hitHV * 13) * h; hitH += hitHV * h; }
        hitA = Vector3.ClampMagnitude(hitA, 42); hitH = Vector3.ClampMagnitude(hitH, .17f); var e = hitA; float u = hitUp; H += new Vector3(hitH.x, -hitH.magnitude * .35f, hitH.z) * sk.ratio; sag += hitH.magnitude * .35f * sk.ratio; Quaternion E(float k) => Exp(new Vector3(e.x, e.y, e.z) * (k * Mathf.Deg2Rad)); P[HIPS] = E(.16f) * P[HIPS]; P[SPINE] = E(.34f) * P[SPINE]; P[CHEST] = E(.40f * Mathf.Lerp(.7f, 1.1f, u)) * P[CHEST]; P[NECK] = E(.30f * u) * P[NECK]; P[HEAD] = E(Mathf.Lerp(-.2f, .5f, u)) * P[HEAD]; float m = Mathf.Clamp01(e.magnitude / 16); P[FL] = Rx(-26 * m) * P[FL]; P[FR] = Rx(-30 * m) * P[FR]; P[UL] = Rz(9 * m) * P[UL]; P[UR] = Rz(-9 * m) * P[UR];
    }

    // ------------------------------------------------------------------ feet
    struct Foot { public Vector3 o, so, ro, wa, c, gn; public Quaternion wf; public float oy, soy, roy, rt, lf, step, stepLen, g, yw, free; public bool on, valid, late; }
    readonly Foot[] feet = new Foot[2]; float reach;
    Vector3 W(Vector3 p) => pos + rot * Vector3.Scale(scl, p);
    void Feet(float dt, float size)
    {
        ikW = Mathf.MoveTowards(ikW, 1, dt * 5); var irot = Quaternion.Inverse(rot); bool air = airW > .5f && launchT > Hold || swimW > .3f; bool loco = clip == null; float root = pos.y;
        // a step up or down of the root itself is smoothed out of the body
        float dy = pos.y - lastPos.y; if (grounded && airW <= 0 && landT > .1f && dt > 0 && Mathf.Abs(dy) / dt > 1.3f && Mathf.Abs(dy) < .5f && !carried) stepY -= dy; stepY = Mathf.Clamp(Follow(stepY, 0, 9, dt), -.4f, .4f);
        // the hips lag behind the shoulders while the feet have not turned yet
        float lag = loco ? Mathf.Clamp((feet[0].oy + feet[1].oy) * .5f, -55, 55) * .5f * (1 - gw) : 0; turnLag = Follow(turnLag, lag, 14, dt); if (Mathf.Abs(turnLag) > .2f) { P[HIPS] = Ry(turnLag) * P[HIPS]; var i0 = Conj(P[HIPS]); P[SPINE] = i0 * Ry(-turnLag * .55f) * P[HIPS] * P[SPINE]; var ds = P[HIPS] * P[SPINE]; P[CHEST] = Conj(ds) * Ry(-turnLag * .45f) * ds * P[CHEST]; }
        float sx = 0, sy = 0; for (int s = 0; s < 2; s++) if (feet[s].step > 0) { float k = Mathf.Sin(feet[s].step * Mathf.PI); sx += (s == 0 ? 1 : -1) * .022f * k; sy -= .012f * k; } H += new Vector3(sx, sy, 0) * sk.ratio; sag -= sy * sk.ratio;
        if (launchT < .09f) { float late = (pos.y - launchY) / scl.y * .62f * (1 - Smooth(0, .09f, launchT)); H.y -= late; sag += launchT < Hold ? late : 0; }      // the knees push first, then the hips fly
        var Dh = P[HIPS]; Vector3 travel = Vector3.zero; if (warp > 1.001f && velW.sqrMagnitude > .01f) { travel = irot * velW; travel.y = 0; travel.Normalize(); }
        Vector3 t0 = default, t1 = default, an0 = default, an1 = default; float need = 0, low = 0, hi = 9; int stance = 0; var hq0 = Quaternion.identity; var hq1 = hq0; Vector3 k0 = default, k1 = default; Quaternion Dt0 = hq0, Dt1 = hq0, Ds0 = hq0, Ds1 = hq0;
        for (int s = 0; s < 2; s++)
        {
            ref var F = ref feet[s]; int T = s == 0 ? TL : TR; var hip = H + Dh * sk.off[T]; var Dt = Dh * P[T]; var kn = hip + Dt * sk.off[T + 1]; var Ds = Dt * P[T + 1]; var an = kn + Ds * sk.off[T + 2]; var Df = Ds * P[T + 2]; an.y += sag;
            if (travel.sqrMagnitude > 0) { float a = Vector3.Dot(an - H, travel); an += travel * (a * (warp - 1) * gw); }
            // which part of the sole is on the floor, and where
            var dir = Df * (sk.roll[s] - sk.heel[s]); float len = dir.magnitude, pitch = Mathf.Asin(Mathf.Clamp(dir.y / len, -1, 1)) * Mathf.Rad2Deg, fy = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; Vector3 c = pitch > .5f ? sk.heel[s] : Vector3.Lerp(sk.roll[s], sk.toe[s], Smooth(8, 52, -pitch)); float yw = yaw + fy; bool on = !air && (s == 0 ? conL : conR) > .5f && F.step <= 0;
            bool push = launchT < Hold && (!launchRun || s == (airMir ? 0 : 1)); if (launchT < Hold) on = push; if (v > .05f || gw < .05f) F.late = v > .05f && !F.on && gw > .25f; if (F.late && v <= .05f) on = false; if (F.free > 0) { F.free -= dt; on = false; } else if (gw > .25f && F.step <= 0 && (F.o.sqrMagnitude > .36f * .36f * size * size || Mathf.Abs(F.oy) > 64)) { F.free = .2f; on = false; }
            float sy2 = scl.y; if (F.valid && on && F.on && !carried)
            {
                F.oy = Mathf.Clamp(F.oy - Mathf.DeltaAngle(F.yw, yw), -95, 95); var wf = rot * (Ry(F.oy) * Df); var slip = W(an) + F.o + wf * (c * sy2) - (F.wa + F.wf * (c * sy2)); var dc = c - F.c; if (dc.sqrMagnitude < .0012f) { float wy = yaw + F.oy + fy - yaw0[s]; slip -= Ry(wy) * (dc * sy2) - F.wf * (dc * sy2); } slip.y = 0; F.o -= slip; F.ro = F.o; F.roy = F.oy; F.rt = 0;
            }
            else if (F.step <= 0) { F.rt += dt / Mathf.Lerp(.26f, .19f, gw); float e = 1 - Smooth(0, 1, F.rt); F.o = F.ro * e; F.oy = F.roy * e; }
            float om = F.o.magnitude; if (om > .55f) F.o *= .55f / om;
            if (F.step > 0) { F.step += dt / F.stepLen; if (F.step >= 1) { F.step = 0; F.o = F.ro = Vector3.zero; F.oy = F.roy = 0; } else { float e = Smooth(0, 1, F.step); F.o = F.so * (1 - e); F.oy = F.soy * (1 - e); } }
            F.valid = true; F.c = c; F.yw = yw; F.on = on; F.wa = W(an) + F.o; Df = Ry(F.oy) * Df; F.wf = rot * Df; var ol = irot * F.o; an += new Vector3(ol.x / scl.x, 0, ol.z / scl.z);
            float lift = F.step > 0 ? Mathf.Sin(Mathf.PI * Mathf.Pow(F.step, .8f)) * Mathf.Clamp(.035f + F.so.magnitude * .16f + Mathf.Abs(F.soy) * .0006f, .03f, .085f) : 0; F.lf = Mathf.MoveTowards(F.lf, F.late && v <= .05f ? .045f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(gw * 1.05f)) : 0, dt * .5f); an.y += F.lf * sk.ratio; if (lift > 0) { an.y += lift * sk.ratio; float tip = Mathf.Sin(F.step * 2 * Mathf.PI) * 13; Df = Exp((Df * Vector3.right) * (tip * Mathf.Deg2Rad * Mathf.Clamp01(F.so.magnitude * 5 + Mathf.Abs(F.soy) * .02f))) * Df; }
            // the ground under this foot
            float want = airW > .5f ? floatG : 0; var gn = Vector3.up; if (!air && !carried && ground != null)
            {
                var cw = W(an + Df * c); if (ground(W(an + Df * sk.roll[s]), .6f, .8f, out var at, out var nm)) { want = at.y - root; gn = nm; } if (ground(W(an + Df * sk.heel[s]), .6f, .8f, out at, out nm) && at.y - root > want + .012f) { want = at.y - root; gn = nm; } if (!on && gw > .3f && velW.sqrMagnitude > .3f && ground(cw + Vector3.ClampMagnitude(velW * .16f, .33f), .55f, .75f, out at, out nm) && at.y - root > want + .02f) { want = Mathf.Min(at.y - root, want + .42f); }
            }
            if (want < -.10f && things != null && !air && !carried && things(W(an + Df * sk.roll[s]), .3f, .4f, out var on2, out var nm2) && on2.y - root > want + .02f) { want = on2.y - root; gn = nm2; }
            want = Mathf.Clamp(want, -.48f, .48f); F.g = Follow(F.g, want, on ? 22 : want > F.g ? 26 : 13, dt); F.gn = Vector3.Slerp(F.gn.sqrMagnitude > .1f ? F.gn : Vector3.up, gn, 1 - Mathf.Exp(-dt * 14)); float gk = air ? 0 : 1 - airW; an.y += Mathf.Lerp(F.g, floatG, airW) / scl.y * (1 - swimW); var gl = irot * F.gn; if (gl.y < .9995f && gl.y > .5f && gk > 0) { float tk = on ? 1 : .45f; var q = Quaternion.SlerpUnclamped(Quaternion.identity, FromTo(Vector3.up, gl), tk * gk); var cp = an + Df * c; an = cp + q * (an - cp); Df = q * Df; }
            if (push) { float hw = 1 - Smooth(Hold * .3f, Hold, launchT); float rise = (pos.y - launchY) / scl.y; an.y -= rise * hw; float sole = Mathf.Min((Df * sk.toe[s]).y, (Df * sk.heel[s]).y) + an.y + rise - floatG / scl.y; if (sole < 0) an.y -= sole * hw; }
            if (s == 0) { t0 = hip; an0 = an; hq0 = Df; k0 = kn; Dt0 = Dt; Ds0 = Ds; } else { t1 = hip; an1 = an; hq1 = Df; k1 = kn; Dt1 = Dt; Ds1 = Ds; } if (on || gw < .3f) { low = stance == 0 ? F.g : Mathf.Min(low, F.g); hi = Mathf.Min(hi, F.g); stance++; }
        }
        if (launchT >= .09f) launchY = pos.y;
        // hips: down to the lower foot, smoothly; down further when a leg would have to be longer than it is
        if (swimW > .3f) pelvisTo = 0; else if (air) pelvisTo = floatG; else if (stance > 0) pelvisTo = Mathf.Clamp(low, -.42f, .10f); if (grounded && airW <= 0 && swimW <= 0) floatG = Follow(floatG, Mathf.Clamp(Mathf.Max(feet[0].g, feet[1].g), -.12f, .03f), 6, dt); pelvis = Follow(pelvis, pelvisTo, 11, dt); float dh = (Mathf.Lerp(pelvis, floatG, airW) + stepY * (1 - airW)) / scl.y; H.y += dh; t0.y += dh; t1.y += dh; k0.y += dh; k1.y += dh; float Lm = sk.leg * .9965f; need = 0; if (launchT < Hold) reach = Follow(reach, 0, 30, dt); else if (!air) { float n0 = Need(t0, an0, Lm, feet[0].on || gw < .3f), n1 = Need(t1, an1, Lm, feet[1].on || gw < .3f), lim = .085f * sk.ratio + Mathf.Abs(feet[0].g - feet[1].g) + Mathf.Abs(pelvis) * .5f; if (gw > .25f && clip == null) { if (n0 > lim && feet[0].o.sqrMagnitude > .003f) feet[0].free = .18f; if (n1 > lim && feet[1].o.sqrMagnitude > .003f) feet[1].free = .18f; n0 = Mathf.Min(n0, lim); n1 = Mathf.Min(n1, lim); } need = Mathf.Max(n0, n1); } reach = Mathf.Max(need, Follow(reach, need, 8, dt)); reach = Mathf.Min(reach, .34f); if (reach > 1e-4f) { H.y -= reach; t0.y -= reach; t1.y -= reach; k0.y -= reach; k1.y -= reach; }
        Solve(0, t0, k0, an0, Dt0, Ds0, hq0, Dh); Solve(1, t1, k1, an1, Dt1, Ds1, hq1, Dh);
        // standing: step when turned too far, moved too far, or once to stand properly
        if (loco && grounded && !air && gw < .2f && !carried && swimW < .1f && !(lay[1].c != null && lay[1].pin)) Steps2(dt);
    }
    float launchY; static float Need(Vector3 hip, Vector3 an, float L, bool weight) { if (!weight) return 0; float dx = an.x - hip.x, dz = an.z - hip.z, h2 = Mathf.Min(dx * dx + dz * dz, L * L * .96f); return Mathf.Max(0, hip.y - an.y - Mathf.Sqrt(L * L - h2)); }
    void Solve(int s, Vector3 hip, Vector3 kn, Vector3 an, Quaternion Dt, Quaternion Ds, Quaternion Df, Quaternion Dh)
    {
        int T = s == 0 ? TL : TR; float l1 = sk.l1, l2 = sk.l2; var d = an - hip; float dl = d.magnitude; if (dl < 1e-4f) return; var u = d / dl; float D = Mathf.Clamp(dl, Mathf.Abs(l1 - l2) + .01f, (l1 + l2) * .9985f); var k = kn - hip; k -= u * Vector3.Dot(k, u); var fr = Dt * Vector3.forward; fr -= u * Vector3.Dot(fr, u); float fm = fr.magnitude; if (fm > 1e-4f) fr /= fm; float bent = Vector3.Dot(k, fr), w = Smooth(.02f, .09f, bent); var pl = (k.sqrMagnitude > 1e-8f ? k.normalized : fr) * w + fr * (1 - w); pl.Normalize();
        float x = (l1 * l1 - l2 * l2 + D * D) / (2 * D), h = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - x * x)); var nk = hip + u * x + pl * h; var nt = FromTo(Dt * sk.off[T + 1], nk - hip) * Dt; var sh = nt * P[T + 1]; var ns = FromTo(sh * sk.off[T + 2], hip + u * D - nk) * sh; var a = Conj(Dh) * nt; var b = Conj(nt) * ns; var c = Conj(ns) * Df; if (ikW < 1) { a = Nlerp(P[T], a, ikW); b = Nlerp(P[T + 1], b, ikW); c = Nlerp(P[T + 2], c, ikW); } P[T] = a; P[T + 1] = b; P[T + 2] = c;
    }
    void Steps2(float dt)
    {
        int other = -1; for (int s = 0; s < 2; s++) if (feet[s].step > 0) other = s; if (other >= 0 && feet[other].step < .72f) return; int best = -1; float be = 0; for (int s = 0; s < 2; s++) { if (feet[s].step > 0) continue; float e = feet[s].o.magnitude / (.13f * sk.ratio) + Mathf.Abs(feet[s].oy) / 34f; if (e > be) { be = e; best = s; } } if (best < 0) return; bool settle = stillT > .10f && stopT > .12f; if (be < 1 && !(settle && be > .30f)) return;
        ref var F = ref feet[best]; F.step = 1e-4f; F.so = F.o; F.soy = F.oy; F.stepLen = Mathf.Clamp(.25f + F.o.magnitude * .32f + Mathf.Abs(F.oy) * .0012f, .25f, .42f) * (Mathf.Abs(yawV) > 140 ? .72f : 1); Steps++;
    }
}
