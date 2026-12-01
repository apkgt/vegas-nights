using System.Collections.Generic;
using System.Text;
using UnityEngine;

// How people move. MotionLib holds the clips (made from motion capture and key poses by Tools/anim_build.py: one file for the men, one for
// the women, Resources/People/human_*_anim.bytes), MotionSkel knows how a model's bones lie, and Mover is the body of one person: it mixes
// walking, jogging, running and sprinting in step, plants the feet on the real ground, steps when it has to turn, and lays gestures, looks
// and blows on top. Everything is worked out in the skeleton's own space (x right, y up, z forward, metres) and written to the bones once.
// A pose is one rotation per bone, relative to its parent and measured from the rest pose, so it does not matter how a bone is rolled.
public class MotionClip
{
    public string name; public bool loop, gait; public int n; public float fps, len, stride, speed; public Vector3[] hips; public Quaternion[] q; public byte[] con;
    public bool L(int f) => (con[f] & 3) != 0; public bool R(int f) => (con[f] & 12) != 0;
}

public class MotionLib
{
    public const int B = 17, HIPS = 0, SPINE = 1, CHEST = 2, NECK = 3, HEAD = 4, UL = 5, FL = 6, HL = 7, UR = 8, FR = 9, HR = 10, TL = 11, SL = 12, OL = 13, TR = 14, SR = 15, OR = 16;
    public static readonly string[] BONES = { "hips", "spine", "chest", "neck", "head", "upperarm.L", "forearm.L", "hand.L", "upperarm.R", "forearm.R", "hand.R", "thigh.L", "shin.L", "foot.L", "thigh.R", "shin.R", "foot.R" };
    public static readonly int[] PAR = { -1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15 }, MIR = { 0, 1, 2, 3, 4, 8, 9, 10, 5, 6, 7, 14, 15, 16, 11, 12, 13 };
    public readonly Vector3[] head = new Vector3[B], heel = new Vector3[2], roll = new Vector3[2], toe = new Vector3[2], tip = new Vector3[2]; public float leg; readonly Dictionary<string, MotionClip> clips = new Dictionary<string, MotionClip>();
    public MotionClip this[string n] => n != null && clips.TryGetValue(n, out var c) ? c : null; public int Count => clips.Count; public IEnumerable<MotionClip> All => clips.Values;
    static readonly MotionLib[] made = new MotionLib[2]; static readonly bool[] tried = new bool[2];
    // the old clip names that other parts of the game still use
    static readonly Dictionary<string, string> ALIAS = new Dictionary<string, string> { ["PunchR"] = "Cross", ["PunchL"] = "Jab" };
    public MotionClip Find(string n) => this[n] ?? (ALIAS.TryGetValue(n, out var a) ? this[a] : null);
    public static MotionLib Of(int variant)
    {
        int k = variant >= 2 ? 1 : 0; if (tried[k]) return made[k]; tried[k] = true; var t = Resources.Load<TextAsset>(k == 0 ? "People/human_m_anim" : "People/human_f_anim"); if (!t) { Debug.LogError("[MOTION] Resources/People/human_" + (k == 0 ? "m" : "f") + "_anim.bytes is missing"); return null; }
        try { made[k] = Parse(t.bytes); } catch (System.Exception x) { Debug.LogError("[MOTION] cannot read the clips: " + x.Message); } return made[k];
    }
    public static MotionLib Parse(byte[] b)
    {
        var m = new MotionLib(); int p = 4; if (b.Length < 64 || Encoding.ASCII.GetString(b, 0, 4) != "VGM2") throw new System.Exception("not a motion file"); int I() { int v = System.BitConverter.ToInt32(b, p); p += 4; return v; } float F() { float v = System.BitConverter.ToSingle(b, p); p += 4; return v; } Vector3 V() { float x = F(), y = F(), z = F(); return new Vector3(x, y, z); } float S() { float v = System.BitConverter.ToInt16(b, p); p += 2; return v; }
        int nb = I(); if (nb != B) throw new System.Exception(nb + " bones"); m.leg = F(); for (int i = 0; i < B; i++) m.head[i] = V(); for (int s = 0; s < 2; s++) { m.heel[s] = V(); m.roll[s] = V(); m.toe[s] = V(); m.tip[s] = V(); }
        int nc = I(); for (int c = 0; c < nc; c++)
        {
            int nl = b[p++]; var k = new MotionClip { name = Encoding.ASCII.GetString(b, p, nl) }; p += nl; int fl = b[p++]; k.loop = (fl & 1) != 0; k.gait = (fl & 2) != 0; k.n = I(); k.fps = F(); k.stride = F(); k.len = (k.loop ? k.n : k.n - 1) / k.fps; k.speed = k.gait ? k.stride / k.len : 0; k.hips = new Vector3[k.n]; k.q = new Quaternion[k.n * B]; k.con = new byte[k.n];
            for (int i = 0; i < k.n; i++) { float x = S() / 8000, y = S() / 8000, z = S() / 8000; k.hips[i] = new Vector3(x, y, z); }
            for (int i = 0; i < k.q.Length; i++) { float x = S() / 32767, y = S() / 32767, z = S() / 32767, w = S() / 32767; k.q[i] = new Quaternion(x, y, z, w); }
            for (int i = 0; i < k.n; i++) k.con[i] = b[p++]; m.clips[k.name] = k;
        }
        return m;
    }
}

// How the bones of a model lie at rest, found out from the skin's bind pose (so it does not matter how the file was imported).
public class MotionSkel
{
    public readonly Vector3[] off = new Vector3[MotionLib.B], heel = new Vector3[2], roll = new Vector3[2], toe = new Vector3[2]; public readonly Quaternion[] A = new Quaternion[MotionLib.B], C = new Quaternion[MotionLib.B]; public float leg, l1, l2, ratio = 1, fit; public Vector3 hO, hX = Vector3.right, hY = Vector3.up, hZ = Vector3.forward; public Quaternion toModel = Quaternion.identity; public bool ok;
    // straight from the clip file: a bare skeleton (the offline tests)
    public static MotionSkel Plain(MotionLib lib) { var s = new MotionSkel(); for (int i = 0; i < MotionLib.B; i++) { s.A[i] = s.C[i] = Quaternion.identity; s.off[i] = MotionLib.PAR[i] < 0 ? lib.head[0] : lib.head[i] - lib.head[MotionLib.PAR[i]]; } s.Finish(lib); s.ok = true; return s; }
    void Finish(MotionLib lib)
    {
        l1 = off[MotionLib.SL].magnitude; l2 = off[MotionLib.OL].magnitude; leg = l1 + l2; ratio = leg / lib.leg; for (int s = 0; s < 2; s++) { heel[s] = lib.heel[s] * ratio; roll[s] = lib.roll[s] * ratio; toe[s] = lib.toe[s] * ratio; }
    }
    static Quaternion Rot(Matrix4x4 m) { Vector3 f = m.GetColumn(2), u = m.GetColumn(1); return f.sqrMagnitude < 1e-12f ? Quaternion.identity : Quaternion.LookRotation(f.normalized, u.normalized); }
    public static MotionSkel Of(Transform model, SkinnedMeshRenderer smr, Transform[] bones, MotionLib lib)
    {
        var sk = new MotionSkel(); var all = smr.bones; var bp = smr.sharedMesh.bindposes; var toM = model.worldToLocalMatrix * smr.transform.localToWorldMatrix; var G = new Quaternion[MotionLib.B]; var P = new Vector3[MotionLib.B];
        for (int i = 0; i < MotionLib.B; i++) { int k = System.Array.IndexOf(all, bones[i]); if (k < 0 || k >= bp.Length) return sk; var m = toM * bp[k].inverse; P[i] = m.GetColumn(3); G[i] = Rot(m); }
        // which way round is the model: the turn (out of 24) that puts its joints where the clip file has them
        float size = (P[MotionLib.HEAD] - P[0]).magnitude; if (size < 1e-4f) return sk; float s = (lib.head[MotionLib.HEAD] - lib.head[0]).magnitude / size, best = 1e9f; var Q = Quaternion.identity; Vector3[] ax = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var f in ax) foreach (var u in ax) { if (Mathf.Abs(Vector3.Dot(f, u)) > .1f) continue; var q = Quaternion.LookRotation(f, u); float e = 0; for (int i = 0; i < MotionLib.B; i++) e = Mathf.Max(e, (q * P[i] * s - lib.head[i]).magnitude); if (e < best) { best = e; Q = q; } }
        sk.fit = best; var iq = Quaternion.Inverse(Q); sk.toModel = iq; var par = bones[0].parent; var pm = par.worldToLocalMatrix * model.localToWorldMatrix; var gp = Quaternion.Inverse(Rot(pm));
        for (int i = 0; i < MotionLib.B; i++) { int p = MotionLib.PAR[i]; sk.off[i] = Q * (p < 0 ? P[0] : P[i] - P[p]); sk.A[i] = Quaternion.Inverse(p < 0 ? gp : G[p]) * iq; sk.C[i] = Q * G[i]; }
        sk.hO = pm.MultiplyPoint3x4(Vector3.zero); sk.hX = pm.MultiplyVector(iq * Vector3.right); sk.hY = pm.MultiplyVector(iq * Vector3.up); sk.hZ = pm.MultiplyVector(iq * Vector3.forward); sk.Finish(lib); sk.ok = best < .05f; return sk;
    }
}

// One person's habits: which walk, how it stands, how the arms swing. Drawn from a number, so the same person moves the same way again.
public class MotionStyle
{
    public string walk = "Walk", run = "Run", idle = "Idle"; public string[] idles = { "Idle" }, fidgets = { }; public float pace = 1, arms = 1, hunch, chin, tilt, slouch, sway = 1, stiff, talk = 1; public bool old, mirror; public float wide;
    static float R(float a, float b) => Random.Range(a, b); static T Pick<T>(params T[] a) => a[Random.Range(0, a.Length)];
    static readonly string[] FIDGET = { "Watch", "LookAround", "Shift", "Peer", "Shade" };
    public static MotionStyle Player(bool female) => new MotionStyle { walk = "Walk", run = "Run", idle = "Idle", idles = new[] { "Idle", "IdleLook" }, fidgets = new[] { "LookAround", "Shift" } };
    public static MotionStyle Officer() => new MotionStyle { walk = Pick("Walk", "WalkCool", "WalkBrisk"), run = Pick("Run", "RunB"), idle = Pick("Idle", "IdleB"), idles = new[] { "Idle", "IdleB", "IdleLook" }, fidgets = new[] { "LookAround" }, pace = R(.97f, 1.05f), arms = R(.85f, 1.05f), chin = R(-1, 2), mirror = Random.value < .5f };
    public static MotionStyle Draw(bool female, float age = 0, int mood = 0)
    {
        var s = new MotionStyle(); s.old = age > 57 || age <= 0 && Random.value < .10f; float r = Random.value;
        if (mood < 0) s.walk = r < .7f ? "WalkSad" : "WalkSlow"; else if (mood > 0) s.walk = r < .6f ? "WalkHappy" : "WalkQuick"; else if (s.old) s.walk = r < .6f ? "WalkSlow" : "Walk";
        else if (female) s.walk = r < .34f ? "Walk" : r < .52f ? "WalkHips" : r < .66f ? "WalkSlow" : r < .80f ? "WalkBrisk" : r < .90f ? "WalkHappy" : r < .96f ? "WalkQuick" : "WalkSad";
        else s.walk = r < .30f ? "Walk" : r < .46f ? "WalkSlow" : r < .60f ? "WalkBrisk" : r < .74f ? "WalkCool" : r < .84f ? "WalkMacho" : r < .91f ? "WalkHappy" : r < .96f ? "WalkQuick" : "WalkSad";
        s.run = Random.value < .5f ? "Run" : "RunB"; s.mirror = Random.value < .5f; s.arms = R(.72f, 1.22f); s.pace = R(.94f, 1.07f); s.hunch = R(-2.5f, 5); s.chin = R(-4, 4); s.tilt = R(-3.5f, 3.5f); s.slouch = R(-1, 3); s.sway = R(.7f, 1.3f); s.talk = R(.7f, 1.25f); s.wide = R(-.1f, .25f);
        if (s.old) { s.hunch += R(6, 13); s.chin -= 4; s.pace *= .9f; s.arms *= .7f; s.slouch += 3; s.stiff = R(.3f, .7f); }
        if (s.walk == "WalkSad") { s.idles = new[] { "IdleSad", "Idle" }; s.idle = "IdleSad"; }
        else { float q = Random.value; s.idle = female ? q < .36f ? "Idle" : q < .52f ? "IdleFold" : q < .66f ? "IdleFold2" : q < .72f ? "IdleHips2" : q < .88f ? "IdleB" : "IdleLook" : q < .42f ? "Idle" : q < .66f ? "IdleB" : q < .72f ? "IdleHips2" : q < .76f ? "IdleHips" : q < .90f ? "IdleLook" : "IdleFold"; s.idles = new[] { s.idle, s.idle, "Idle", Pick("IdleLook", "IdleLook2", "IdleB") }; }
        s.fidgets = new[] { Pick(FIDGET), Pick(FIDGET), "LookAround" }; return s;
    }
    // how fast this person likes to walk (m/s on a body of size 1)
    public float Likes(MotionLib lib) { var c = lib[walk]; float v = c != null ? c.speed : 1.3f; return Mathf.Lerp(v, 1.25f, v < 1 ? .38f : .12f) * pace; }
}
