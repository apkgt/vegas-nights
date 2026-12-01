using System.Collections.Generic;
using UnityEngine;

// Who is where on foot. Once a frame everybody is entered in a grid; whoever walks looks a few metres ahead in it and at what stands in the
// way, chooses early on which side to pass, follows somebody slower, lets the other one go first where it is narrow, and nobody stands
// inside anybody else.
public static class Crowd
{
    public struct One { public Vector3 p, v; public int id; public Ped ped; public bool player; }
    public static One[] all = new One[160]; public static int Count; static int[] next = new int[160]; static readonly Dictionary<long, int> head = new Dictionary<long, int>(); const float CELL = 6; static int frame = -1; public const float ROOM = .79f;      // ROOM: closer than this to nobody's centre
    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z; static int C(float x) => Mathf.FloorToInt(x / CELL);
    public static void Clear() { Count = 0; head.Clear(); }
    public static void Add(One o) { if (Count >= all.Length) { System.Array.Resize(ref all, Count * 2); System.Array.Resize(ref next, Count * 2); } long k = Key(C(o.p.x), C(o.p.z)); next[Count] = head.TryGetValue(k, out int h) ? h : -1; head[k] = Count; all[Count++] = o; }
    public static readonly int[] near = new int[48];
    public static int Near(Vector3 p, float r)
    {
        int n = 0; float r2 = r * r; int x0 = C(p.x - r), x1 = C(p.x + r), z0 = C(p.z - r), z1 = C(p.z + r); for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (head.TryGetValue(Key(x, z), out int i)) for (; i >= 0; i = next[i]) { float dx = all[i].p.x - p.x, dz = all[i].p.z - p.z; if (dx * dx + dz * dz < r2 && n < near.Length) near[n++] = i; } return n;
    }

    // everybody on foot, once a frame
    static Vector3 plP, plV; static int SOLID => Ped.SOLID;
    public static void Refresh()
    {
        int f = Time.frameCount; if (frame == f) return; frame = f; Clear(); float dt = Time.deltaTime; var G = Game.I; if (Apart == null) { Apart = Keep; free = Open; } if (!G) return; float k = Mathf.Min(1, dt * 14);
        Vector3 Vel(Vector3 was, Vector3 now, Vector3 v) { if (dt < 1e-4f) return v; var d = (now - was) / dt; d.y = 0; return d.sqrMagnitude > 144 ? Vector3.zero : Vector3.Lerp(v, d, k); }
        foreach (var p in Ped.all) { if (!p || !p.OnFoot) continue; var q = p.transform.position; p.cV = Vel(p.cP, q, p.cV); p.cP = q; Add(new One { p = q, v = p.cV, id = p.cid, ped = p }); }
        var pl = G.player; if (pl && !pl.InCar && !pl.IsDown) { var q = pl.transform.position; plV = Vel(plP, q, plV); plP = q; Add(new One { p = q, v = plV, id = -1, player = true }); }
        if (Online.On) foreach (var b in Online.bodies) if (b && !b.Seated && b.shown) Add(new One { p = b.transform.position, v = b.transform.forward * b.Speed, id = -100 - b.id, player = true });
    }
    static float Open(Vector3 from, Vector3 dir, float len) => Physics.CapsuleCast(from - Vector3.up * .4f, from + Vector3.up * .4f, .27f, dir, out var h, len, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f ? h.distance : len;      // from the shins up
    static bool Keep(Ped me, in One o)
    {
        if (!me) return true; var m = me.mind; if (o.player) return m == null || m.job != Job.Scene && m.job != Job.Fight && !m.hand && Talk.ped != me; var n = o.ped ? o.ped.mind : null; return !(m != null && (m.job == Job.Scene || m.mate == o.ped) || n != null && (n.job == Job.Scene || n.mate == me));
    }
    // the player slides round people instead of walking through them
    public static Vector3 PlayerPush(Vector3 p)
    {
        var sum = Vector3.zero; int n = Near(p, .6f); for (int q = 0; q < n; q++) { ref var o = ref all[near[q]]; if (o.ped == null || !Keep(o.ped, new One { player = true })) continue; var r = p - o.p; if (Mathf.Abs(r.y) > 1.4f) continue; r.y = 0; float d = r.magnitude; if (d > .56f || d < .02f) continue; sum += r / d * Mathf.Min(2.6f, (.56f - d) * 12); } return Vector3.ClampMagnitude(sum, 2.6f);
    }

    // ------------------------------------------------------------------ choosing a way
    // how far it is free from here in this direction (people not counted)
    public delegate float FreeFn(Vector3 from, Vector3 dir, float len); public static FreeFn free;
    public struct Walker { public int id, mate; public Vector3 p, f, sd; public float lat, lane, pref, v, v0, wide; public bool look; public Ped me; }      // f, sd: along the way and to the right of it; lat: where across the way; pref: where they like to walk; mate: whom they walk with
    static readonly float[] T = { 0, .2f, .45f, .75f, 1.1f, 1.5f, 2f, 2.6f, 3.2f }, cand = new float[12], cost = new float[12], slow = new float[12]; static readonly bool[] seen = new bool[12]; const float SHIFT = .8f;
    public static void Plan(ref Walker w, out float lane, out float yield)
    {
        int n = Near(w.p, 6.2f), nc = 0; float wide = w.wide; void Cand(float c) { c = Mathf.Clamp(c, -wide, wide); for (int i = 0; i < nc; i++) if (Mathf.Abs(cand[i] - c) < .12f) return; seen[nc] = false; cand[nc++] = c; }
        Cand(w.lane); Cand(w.pref); Cand(w.lat); for (int i = 0; i < 7; i++) Cand(Mathf.Lerp(-w.wide, w.wide, i / 6f)); float v = Mathf.Max(w.v, w.v0 * .6f);
        for (int c = 0; c < nc; c++)
        {
            float k = .34f * Mathf.Abs(cand[c] - w.pref) + (c > 0 ? .55f + .45f * Mathf.Abs(cand[c] - w.lane) : 0) + .12f * Mathf.Abs(cand[c] - w.lat), y = 1, sh = cand[c] - w.lat; for (int q = 0; q < n; q++)
            {
                ref var o = ref all[near[q]]; if (o.id == w.id || o.id == w.mate || !Keeps(w.me, o)) continue; var r = o.p - w.p; if (Mathf.Abs(r.y) > 1.4f) continue; float a = Vector3.Dot(r, w.f), b = Vector3.Dot(r, w.sd); if (a < -.5f) continue; float va = Vector3.Dot(o.v, w.f), vb = Vector3.Dot(o.v, w.sd), dm = 9, tm = 0; if (a > 4.4f && va > -.2f) continue;
                for (int t = 0; t < T.Length; t++) { float x = a + (va - v) * T[t], my = Mathf.MoveTowards(0, sh, SHIFT * T[t]), yy = b + vb * T[t] - my, d = x * x + yy * yy; if (d < dm * dm) { dm = Mathf.Sqrt(d); tm = T[t]; } }
                float room = o.player ? 1.06f : .97f; if (dm < room) { float m = (room - dm) / room; k += (.5f + 6f * m) * (1 - tm * .2f); if (dm < ROOM && a > .15f) { float g = va > .25f ? Mathf.Clamp01((va + (a - 1.15f) * .9f) / Mathf.Max(.3f, w.v0)) : Mathf.Clamp01((a - .95f) / 1.3f); if (va < .25f && o.ped != null && !o.player && o.v.sqrMagnitude > .02f && w.id < o.id) g = Mathf.Max(g, .5f); y = Mathf.Min(y, Mathf.Lerp(g, 1, Mathf.Clamp01((tm - 1.2f) * .8f))); } }
                // oncoming people are passed on the right
                if (va < -.3f && Mathf.Abs(b - sh) < 1.1f && sh < b) k += .22f;
            }
            cost[c] = k; slow[c] = y;
        }
        // (a way once chosen is kept unless another one is clearly better: nobody weaves about)
        // what stands in the way: looked at only for the ways that are about to be taken
        int best = 0; for (int turn = 0; turn < 5; turn++)
        {
            best = 0; for (int c = 1; c < nc; c++) if (cost[c] < cost[best]) best = c; if (!w.look || free == null || seen[best]) break; seen[best] = true; float sh = cand[best] - w.lat; var go = w.f * Mathf.Max(1.1f, Mathf.Abs(sh) * 1.25f) + w.sd * sh; float l1 = go.magnitude; var from = w.p + Vector3.up * .85f; float f1 = free(from, go / l1, l1), f2 = f1 < l1 - .01f ? 0 : free(from + go, w.f, 2.6f), all_ = f1 + f2, full = l1 + 2.6f; if (all_ < full - .05f) { cost[best] += 1.2f + 4.5f * (1 - all_ / full); slow[best] = Mathf.Min(slow[best], Mathf.Clamp01((all_ - .3f) / 1.1f)); } else break;
        }
        lane = cand[best]; yield = slow[best];
    }
    // across the way: a spring that bends and never jumps
    public static float Slide(float x, float to, ref float v, float max, float dt) { float w = 4f; for (float r = Mathf.Min(dt, .12f); r > 1e-5f; r -= .02f) { float h = Mathf.Min(r, .02f), a = Mathf.Clamp(w * w * (to - x) - 2 * w * v, -5.5f, 5.5f); v = Mathf.Clamp(v + a * h, -max, max); x += v * h; } return x; }
    // ------------------------------------------------------------------ nobody inside anybody
    // which way and how fast somebody has to give way right now (metres a second)
    public static Vector3 Push(Ped me, int id, int mate, Vector3 p, float want = ROOM)
    {
        var sum = Vector3.zero; int n = Near(p, want + .08f); for (int q = 0; q < n; q++)
        {
            ref var o = ref all[near[q]]; if (o.id == id || !Keeps(me, o)) continue; var r = p - o.p; if (Mathf.Abs(r.y) > 1.4f) continue; r.y = 0; float d = r.magnitude, room = o.id == mate ? Mathf.Min(.64f, want) : o.player ? want + .06f : want; if (d >= room) continue; var dir = d > .02f ? r / d : Quaternion.Euler(0, id % 360, 0) * Vector3.forward; sum += dir * Mathf.Min(2f, (room - d) * 9) * (o.player || o.v.sqrMagnitude < .01f ? 1 : .7f);
        }
        return Vector3.ClampMagnitude(sum, 1.7f);
    }
    // people who belong together, or play a scene together, may touch
    static bool Keeps(Ped me, in One o) => Apart == null || Apart(me, o); public delegate bool ApartFn(Ped me, in One o); public static ApartFn Apart;
}
