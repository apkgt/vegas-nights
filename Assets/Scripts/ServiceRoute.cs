using System.Collections.Generic;
using UnityEngine;

// Where to drive. The quickest way over the real roads for a car that is already on one of them, to the kerb nearest to a point:
// one-way streets, no U-turns except at dead ends, turns and signals cost time. It stops where one may stop: not on a crossing, in a
// junction, in the queue at a light, in a bend or in front of a side street, and only where there is room to get over to the kerb before.
public static class ServiceRoute
{
    static float[] g, rest; static int[] from, stamp, done; static int run; static readonly List<(float f, int e)> heap = new List<(float, int)>(); static readonly Dictionary<int, float> goals = new Dictionary<int, float>(); static readonly List<Car> still = new List<Car>(); static Vector3 aim; static bool anywhere;
    public const float HL = 2.7f, HW = 1, SIDE = .13f, SWING = .3f, RUN = 12;      // half an ordinary car; metres sideways per metre: between lanes at speed, to the kerb at the end; straight along it before stopping
    public static float cost, walk;                                                // of the last plan: seconds until somebody is at the car, metres to walk there
    static Vector3 F(Vector3 v) { v.y = 0; return v; }
    static void Push(float f, int e) { heap.Add((f, e)); int i = heap.Count - 1; while (i > 0) { int p = (i - 1) / 2; if (heap[p].f <= heap[i].f) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; } }
    static (float f, int e) Pop()
    {
        var top = heap[0]; int last = heap.Count - 1; heap[0] = heap[last]; heap.RemoveAt(last); int i = 0;
        while (true) { int l = i * 2 + 1, r = l + 1, m = i; if (l < heap.Count && heap[l].f < heap[m].f) m = l; if (r < heap.Count && heap[r].f < heap[m].f) m = r; if (m == i) break; (heap[m], heap[i]) = (heap[i], heap[m]); i = m; }
        return top;
    }
    // a street somebody can be picked up on: no freeways, ramps or bridges
    public static bool Kerb(REdge e) => e.traffic && e.cls >= 1 && e.cls <= 6 && e.cls != 5 && e.len > .5f && e.pa.y < .6f && e.pb.y < .6f;
    static float Cost(REdge e, float d) => d / (e.cls == 6 ? 4.5f : Mathf.Clamp(e.speed, 5, 28));
    static float Turn(REdge a, REdge b) { float ang = Vector3.SignedAngle(a.dir, b.dir, Vector3.up), m = Mathf.Abs(ang); return m < 28 ? 0 : m > 130 ? 14 : ang > 0 ? 1.5f : 4f; }

    // the left edge of a carriageway, measured from its middle: where the one for the other direction lies over it, they share the ground
    static float[] leftB;
    public static float Left(int ei)
    {
        var E = World.edges; if (leftB == null || leftB.Length != E.Count) { leftB = new float[E.Count]; for (int i = 0; i < leftB.Length; i++) leftB[i] = float.NaN; } if (!float.IsNaN(leftB[ei])) return leftB[ei];
        var e = E[ei]; float b = e.baseOff; if (e.rev < 0 && e.baseOff < 0) { var mid = e.At(e.len * .5f); foreach (int oi in World.EdgesNear(mid, 30)) { var o = E[oi]; if (!o.traffic || oi == ei || Vector3.Dot(o.dir, e.dir) > -.85f) continue; float t = Vector3.Dot(F(mid - o.pa), o.dir); if (t < -2 || t > o.len + 2) continue; var q = o.At(t); if (Mathf.Abs(q.y - mid.y) > 2) continue; float sep = -Vector3.Dot(F(q - mid), e.right); if (sep < .5f || sep > 30) continue; float over = e.halfW + o.halfW - sep; if (over > 0) b = Mathf.Max(b, e.baseOff + Mathf.Min(over * .5f, e.halfW * .7f)); } }
        return leftB[ei] = b;
    }

    // ------------------------------------------------------------------ the kerb
    // how far right of the middle of the road a car of this half width stands there: half a metre from the kerb stone
    public static float KerbOff(REdge e, float hw) { float l = e.LaneOffset(e.lanes - 1), k = e.halfW - hw - .45f; return k >= l ? k : Mathf.Min(l, Mathf.Max(k, e.halfW - hw - .1f)); }
    static bool Covers(REdge o, Vector3 q) { var r = F(q - o.pa); float t = Vector3.Dot(r, o.dir); return t > -.3f && t < o.len + .3f && Mathf.Abs(Vector3.Dot(r, o.right)) < o.halfW - .1f; }
    // do two rectangles on the ground touch?
    static bool Touch(Vector3 a, Vector3 ad, float al, float aw, Vector3 b, Vector3 bd, float bl, float bw)
    {
        var ar = new Vector3(ad.z, 0, -ad.x); var br = new Vector3(bd.z, 0, -bd.x); var d = F(b - a); float dd = Mathf.Abs(Vector3.Dot(ad, bd)), dr = Mathf.Abs(Vector3.Dot(ad, br));
        return Mathf.Abs(Vector3.Dot(d, ad)) < al + bl * dd + bw * dr && Mathf.Abs(Vector3.Dot(d, ar)) < aw + bl * dr + bw * dd && Mathf.Abs(Vector3.Dot(d, bd)) < bl + al * dd + aw * dr && Mathf.Abs(Vector3.Dot(d, br)) < bw + al * dr + aw * dd;
    }
    // from the end of this stretch to the next stop line straight ahead (negative: the line comes before the end)
    static float ToSignal(int ei)
    {
        var E = World.edges; float d = 0; int cur = ei; for (int k = 0; k < 8 && d < 70; k++)
        {
            var c = E[cur]; if (c.sig >= 0) return d - World.StopDist(c); int nx = -1; float ba = 32; foreach (int o in World.outEdges[c.b]) { var O = E[o]; if (!O.traffic || o == c.rev || O.b == c.a) continue; float a = Vector3.Angle(c.dir, O.dir) - (O.road == c.road ? 15 : 0); if (a < ba) { ba = a; nx = o; } } if (nx < 0) break; cur = nx; d += E[nx].len;
        }
        return 999;
    }
    struct Zebra { public Vector3 c, d; public float w; }
    static List<(float a, float b)>[] calmSpots, anySpots;
    // the pieces of a stretch where the middle of an ordinary car may stand at the kerb. calm: well before the queue at a light.
    public static List<(float a, float b)> Spots(int ei, bool calm)
    {
        var E = World.edges; if (calmSpots == null || calmSpots.Length != E.Count) { calmSpots = new List<(float, float)>[E.Count]; anySpots = new List<(float, float)>[E.Count]; } if (calmSpots[ei] == null) Find(ei); return calm ? calmSpots[ei] : anySpots[ei];
    }
    static void Find(int ei)
    {
        var E = World.edges; var calm = calmSpots[ei] = new List<(float a, float b)>(); var any = anySpots[ei] = new List<(float a, float b)>(); var e = E[ei]; if (!Kerb(e) || World.outEdges == null) return; float K = KerbOff(e, HW); var zones = new List<(float at, float r)>(); var zebras = new List<Zebra>(); var other = new List<REdge>(); REdge next = null, prev = null; float an = 36, ap = 36; var near = World.EdgesNear(e.At(e.len * .5f), e.len * .5f + 34);
        foreach (int oi in near) { var o = E[oi]; if (!o.traffic || oi == ei || oi == e.rev) continue; float a = Vector3.Angle(o.dir, e.dir) - (o.road == e.road ? 12 : 0); if (o.b == e.a && a < ap) { ap = a; prev = o; } if (o.a == e.b && a < an) { an = a; next = o; } }
        foreach (int oi in near)
        {
            var o = E[oi]; if (Mathf.Min(o.pa.y, o.pb.y) > 1.5f) continue; bool flat = o.pa.y < .3f && o.pb.y < .3f; float dot = Mathf.Abs(Vector3.Dot(o.dir, e.dir));
            for (int k = 0; k < 2; k++)
            {
                int n = k == 0 ? o.a : o.b; if (!World.Meeting(n)) continue; var N = k == 0 ? o.pa : o.pb; var r = F(N - e.pa); float w = World.NodeWidth(n) * .5f, at = Vector3.Dot(r, e.dir), lat = Mathf.Abs(Vector3.Dot(r, e.right));
                if (o.road == e.road && lat < e.halfW + 2 || dot > .94f && lat < 2.5f) zones.Add((at, w + (e.cls <= 4 ? 2.6f : 1) + HL + .5f)); else if (lat < e.halfW + .3f && o.traffic) zones.Add((at, w + HL + .3f)); if (flat && o.cls >= 1 && o.cls <= 4) zebras.Add(new Zebra { c = F(N + o.dir * ((k == 0 ? 1 : -1) * (w + 1.1f))), d = o.dir, w = o.halfW - .4f });
            }
            if (oi == ei || oi == e.rev || !o.traffic || o == next && an < 25 || o == prev && ap < 25) continue; var m = o.At(o.len * .5f); float mt = Mathf.Clamp(Vector3.Dot(F(m - e.pa), e.dir), 0, e.len); if (Vector3.Distance(F(e.pa + e.dir * mt), F(m)) > o.len * .5f + e.halfW + o.halfW + 6) continue;
            // (the same street further on, or its other direction, is not in the way)
            if (dot > .9f && o.road == e.road) continue; if (dot > .96f) { float t0 = Vector3.Dot(F(o.pa - e.pa), e.dir), t1 = Vector3.Dot(F(o.pb - e.pa), e.dir); if (Mathf.Max(t0, t1) < 1.5f || Mathf.Min(t0, t1) > e.len - 1.5f) { var q = t0 > e.len * .5f == t0 < t1 ? o.pa : o.pb; if (Mathf.Abs(Vector3.Dot(F(q - e.pa), e.right)) < 1.5f) continue; } }
            other.Add(o);
        }
        // a bend, or a place where the road gets narrower: not across it; an end: not right at it
        float front = next == null ? HL + 1 : Vector3.Angle(next.dir, e.dir) > 6.5f || KerbOff(next, HW) < K - .35f ? HL + 3 : 0, back = prev == null ? 0 : Vector3.Angle(prev.dir, e.dir) > 6.5f || KerbOff(prev, HW) < K - .35f ? HL + 3 : 0, sig = ToSignal(ei); int steps = Mathf.Max(1, Mathf.FloorToInt(e.len)); float ca = -1, cl = 0, aa = -1, al = 0;
        for (int k = 0; k <= steps; k++)
        {
            float t = Mathf.Min(e.len, k * e.len / steps), room = sig < 900 ? e.len - t + sig - HL : 999; bool ok = t >= back && e.len - t >= front && !(room > -26 && room < 8); if (ok) foreach (var (at, r) in zones) if (Mathf.Abs(at - t) < r) { ok = false; break; }
            if (ok)
            {
                var b = F(e.pa) + e.dir * t; var c = b + e.right * K; foreach (var z in zebras) if (Touch(c, e.dir, HL + .5f, HW + .1f, z.c, z.d, 1.5f, z.w)) { ok = false; break; }
                if (ok) foreach (var o in other)
                {
                    if (Mathf.Abs(Vector3.Dot(o.dir, e.dir)) > .994f) { for (int i = -1; i <= 1 && ok; i++) if (Covers(o, b + e.dir * (i * HL) + e.right * (e.halfW + .5f)) || Covers(o, b + e.dir * (i * HL) + e.right * (e.halfW + 2))) ok = false; }
                    else for (int i = -1; i <= 1 && ok; i++) if (Covers(o, c + e.dir * (i * (HL + 1)) + e.right * (HW + .3f)) || Covers(o, c + e.dir * (i * (HL + 1)) - e.right * (HW * .6f)) || Covers(o, b + e.dir * (i * HL) + e.right * (e.halfW + 1.2f))) ok = false;
                    if (!ok) break;
                }
            }
            if (ok) { if (aa < 0) aa = t; al = t; } else if (aa >= 0) { any.Add((aa, al)); aa = -1; } if (ok && !(room > -26 && room < 24)) { if (ca < 0) ca = t; cl = t; } else if (ca >= 0) { calm.Add((ca, cl)); ca = -1; }
        }
        if (aa >= 0) any.Add((aa, al)); if (ca >= 0) calm.Add((ca, cl));
    }
    // may an ordinary car stand here?
    public static bool MayStop(int ei, float t, float tol = 1, bool calm = false) { foreach (var (a, b) in Spots(ei, calm)) if (t > a - tol && t < b + tol) return true; return false; }
    // somebody is parked there already
    static bool Taken(REdge e, float t) { var q = e.At(t) + e.right * KerbOff(e, HW); foreach (var c in still) { var r = c.transform.position - q; if (Mathf.Abs(r.y) > 3) continue; float al = Mathf.Abs(Vector3.Dot(c.transform.forward, e.dir)), la = 1 - al; if (Mathf.Abs(Vector3.Dot(r, e.dir)) < HL + Mathf.Lerp(c.halfWidth, c.halfLength, al) + 1 && Mathf.Abs(Vector3.Dot(r, e.right)) < HW + Mathf.Lerp(c.halfWidth, c.halfLength, la) + .25f) return true; } return false; }
    // what stopping there costs the person: walking, and crossing the street
    static float Walk(REdge e, float t, out float d)
    {
        var m = F(e.At(t)); d = Mathf.Max(0, Vector3.Distance(m + e.right * (e.halfW + .4f), F(aim)) - .6f); bool across = Vector3.Dot(F(aim) - m, e.right) < -1; return d / 1.4f + (across ? (e.rev >= 0 ? 4 + e.halfW * .8f : 3 + e.halfW * .5f) + (e.cls <= 2 ? 14 : e.cls == 3 ? 5 : 0) : 0) + (e.cls == 6 ? 6 : 0);
    }
    // where on this stretch to stop, at least `lo` metres along it
    static bool Pick(int ei, float lo, out float t, out float c)
    {
        t = c = 0; if (!goals.TryGetValue(ei, out float at)) return false; var e = World.edges[ei]; if (anywhere) { t = at; float side = Vector3.Dot(F(aim) - F(e.pa + e.dir * at), e.right), d = Mathf.Max(0, Vector3.Distance(F(e.pa + e.dir * at), F(aim)) - e.halfW); c = d / 1.4f + (side < -1 ? e.rev >= 0 ? 4 + e.halfW * .8f : 3 + e.halfW * .5f : 0) + (e.cls == 6 ? 4 : 0); return true; }
        bool any = false; for (int pass = 0; pass < 2; pass++) foreach (var (a, b) in Spots(ei, pass == 0))
            {
                float from = Mathf.Max(a, lo); if (from > b) continue; float best = Mathf.Clamp(at, from, b), x = best; bool ok = !Taken(e, best); for (float k = 1.5f; k < 60 && !ok; k += 1.5f) { if (best + k > b && best - k < from) break; if (best + k <= b && !Taken(e, best + k)) { x = best + k; ok = true; } else if (best - k >= from && !Taken(e, best - k)) { x = best - k; ok = true; } }
                if (!ok) continue; float q = Walk(e, x, out _) + (pass == 0 ? 0 : 45); if (!any || q < c) { any = true; t = x; c = q; }
            }
        return any;
    }
    // every stretch of kerb close to the point
    static readonly List<(float d, int e)> cand = new List<(float, int)>();
    static void FindGoals(Vector3 p, bool park, Car me)
    {
        goals.Clear(); aim = p; anywhere = !park; still.Clear(); if (park) foreach (var c in Car.all) if (c && c != me && (c.dead || c.display || !c.ai && !c.playerDriven || c.ai && c.ai.parked) && (c.transform.position - p).sqrMagnitude < 200 * 200) still.Add(c);
        for (float r = park ? 120 : 70; r < 1300 && goals.Count == 0; r *= 2)
        {
            cand.Clear(); foreach (int i in World.EdgesNear(p, r)) { var e = World.edges[i]; if (!Kerb(e)) continue; float t = Mathf.Clamp(Vector3.Dot(F(p - e.pa), e.dir), 0, e.len); cand.Add((Mathf.Max(0, Vector3.Distance(F(e.pa + e.dir * t), F(p)) - e.halfW), i)); } if (cand.Count == 0) continue; cand.Sort((x, y) => x.d.CompareTo(y.d)); float best = park ? 1e9f : cand[0].d; if (!park && best > r) continue;
            foreach (var (d, i) in cand)
            {
                var e = World.edges[i]; float at = Vector3.Dot(F(p - e.pa), e.dir); if (!park) { if (d <= best + 26) goals[i] = Mathf.Clamp(at, 0, e.len); continue; }
                if (d > best + 75 || d > r) break; var l = Spots(i, false); if (l.Count == 0) continue; goals[i] = Mathf.Clamp(at, 0, e.len); foreach (var (a, b) in l) best = Mathf.Min(best, Vector3.Distance(F(e.At(Mathf.Clamp(at, a, b))) + e.right * e.halfW, F(p)));
            }
        }
    }
    // metres it takes from the beginning of b until the car is at the kerb and parallel to it, coming from a with so many still to do
    static float Rest(REdge a, REdge b, float r)
    {
        float ang = Vector3.SignedAngle(a.dir, b.dir, Vector3.up), m = Mathf.Abs(ang), kb = KerbOff(b, HW), last = b.LaneOffset(b.lanes - 1); if (m > 130) return Mathf.Max(0, kb - b.LaneOffset(Mathf.Min(b.lanes - 1, 3))) / SIDE + 36; if (m > 40) return Mathf.Max(0, kb - last) / SWING + (ang > 0 ? a.halfW * .9f + 18 : 24);
        if (ang < 0 && (m > 30 || m > 9 && a.road != b.road && a.cls != b.cls)) return Mathf.Max(0, kb - b.LaneOffset(0)) / SIDE + RUN; float wide = Mathf.Max(0, kb - KerbOff(a, HW)); return wide > .15f ? Mathf.Max(r, RUN) + wide / SWING : r;
    }
    // pre: the edges it cannot avoid driving (the first one from t0, sideways at x0), need: metres it takes to stop. Returns the edges to
    // drive and where to stop on the last one. park: at a proper place at the kerb, else right there.
    public static List<int> Plan(List<int> pre, float t0, float need, Vector3 goal, ICollection<int> avoid, out float tEnd, out bool full, bool park = true, float x0 = float.NaN, Car me = null)
    {
        tEnd = 0; full = true; cost = walk = 0; var E = World.edges; if (pre.Count == 0 || World.outEdges == null) return null; FindGoals(goal, park, me); if (goals.Count == 0) return null;
        // already there, or it is just ahead
        float s = 0, secs = 0, bestC = float.MaxValue, todo = 0, T = 0; int bestE = -1, bestFrom = -1, here = -1; if (park) { var e0 = E[pre[0]]; float d = Mathf.Max(0, KerbOff(e0, HW) - (float.IsNaN(x0) ? e0.LaneOffset(e0.lanes - 1) : x0)); todo = d / SIDE + (d > .4f ? RUN : 4); }
        for (int i = 0; i < pre.Count; i++)
        {
            var e = E[pre[i]]; float at = i == 0 ? t0 : 0; if (i > 0 && park) todo = Rest(E[pre[i - 1]], e, todo);
            if (park) { if (Pick(pre[i], at + Mathf.Max(0, Mathf.Max(todo, need - s)), out float t, out float c)) { c += secs + Cost(e, t - at); if (c < bestC) { bestC = c; here = i; T = t; } } }
            else if (goals.TryGetValue(pre[i], out float gt) && s + gt - at > -3) { float stop = Mathf.Max(s + gt - at, need), t = stop - s + at; if (t <= e.len + .01f && Pick(pre[i], 0, out _, out float c)) { c += (stop - (s + gt - at)) / 1.4f; if (c < bestC) { bestC = c; here = i; T = Mathf.Clamp(t, 0, e.len); } } }
            s += e.len - at; secs += Cost(e, e.len - at); todo -= e.len - at;
        }
        if (!park && here >= 0) { if (bestC < 34) { tEnd = T; cost = bestC; return pre.GetRange(0, here + 1); } bestC += s / 12; }
        if (g == null || g.Length != E.Count) { g = new float[E.Count]; rest = new float[E.Count]; from = new int[E.Count]; stamp = new int[E.Count]; done = new int[E.Count]; run = 0; }
        run++; heap.Clear(); int start = pre[pre.Count - 1]; var gp = F(goal); float H(int e) => Vector3.Distance(F(E[e].pb), gp) / 14f;
        stamp[start] = run; g[start] = park ? secs : 0; rest[start] = todo; from[start] = -1; Push(g[start] + H(start), start); int closest = start, guard = 0; float cd = H(start);
        while (heap.Count > 0 && guard++ < 45000)
        {
            var (f, e) = Pop(); if (f >= bestC) break; if (done[e] == run) continue; done[e] = run; float ge = g[e]; var A = E[e]; float h = H(e); if (h < cd) { cd = h; closest = e; }
            bool others = false; foreach (int o in World.outEdges[A.b]) if (E[o].traffic && o != A.rev && E[o].b != A.a) { others = true; break; }
            foreach (int o in World.outEdges[A.b])
            {
                var O = E[o]; if (!O.traffic || done[o] == run && !(park && o == start)) continue; bool back = o == A.rev || O.b == A.a; if (back && others) continue;
                float c = ge + (back ? 45 : Turn(A, O)) + (A.sig >= 0 ? 5 : 0) + (avoid != null && avoid.Contains(o) ? 150 : 0), r = park && (O.pb - goal).sqrMagnitude < 400 * 400 ? Rest(A, O, rest[e]) : 0;
                if (Pick(o, Mathf.Max(0, r), out float t, out float gc)) { float tot = c + Cost(O, t) + gc; if (tot < bestC) { bestC = tot; bestE = o; bestFrom = e; tEnd = t; } }
                if (done[o] == run) continue; float n = c + Cost(O, O.len); if (stamp[o] == run && g[o] <= n) continue; stamp[o] = run; g[o] = n; rest[o] = r - O.len; from[o] = e; Push(n + H(o), o);
            }
        }
        cost = bestC; if (bestE < 0 && here >= 0) { tEnd = T; if (park) Walk(E[pre[here]], tEnd, out walk); return pre.GetRange(0, here + 1); } if (bestE >= 0 && park) Walk(E[bestE], tEnd, out walk);
        var way = new List<int>(); int cur; if (bestE >= 0) { way.Add(bestE); cur = bestFrom; }
        else
        {
            // not reachable: as close as the roads go
            full = false; cur = closest; tEnd = E[cur].len; if (park) { float bd = 1e9f; for (float r = 150; r < 1300 && bd > 1e8f; r *= 2) foreach (int i in World.EdgesNear(goal, r)) if (done[i] == run && i != start) foreach (var (a, b) in Spots(i, false)) { if (b < rest[i] + E[i].len) continue; float t = Mathf.Clamp(Vector3.Dot(F(goal - E[i].pa), E[i].dir), Mathf.Max(a, rest[i] + E[i].len), b), q = Vector3.Distance(F(E[i].At(t)), gp); if (q < bd) { bd = q; cur = i; tEnd = t; } } }
            if (cur == start) return null;
        }
        int gd = 0; while (cur >= 0 && cur != start && gd++ < 40000) { way.Add(cur); cur = from[cur]; }
        way.Reverse(); var res = new List<int>(pre); res.AddRange(way); return res;
    }
}

// The exact line for such a drive, a point every metre: which lane, lane changes, rounded corners, how fast each metre can be taken,
// the room on both sides, the stop lines, and the kerb at the end.
public class ServiceTrack
{
    public readonly List<int> edges; public Vector3[] p, d; public float[] v, lo, hi, opp; public int[] e, k; public int n; public float end; public readonly List<(float s, int edge)> stops = new List<(float, int)>(); public float length; public bool park;
    struct Pt { public Vector3 p; public int e, k; public float o, s; }
    struct Smp { public int i; public float t, s, o, lo, hi; public bool first, fresh, last; }
    ServiceTrack(List<int> path) { edges = path; }
    static Vector3 F(Vector3 v) { v.y = 0; return v; }
    static float Cross(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;

    // the nearest point of the line to a place, looking only at this part of it
    public int Near(Vector3 q, int from, int back, int ahead)
    {
        int best = Mathf.Clamp(from, 0, n - 1), a = Mathf.Max(0, from - back), b = Mathf.Min(n - 1, from + ahead); float bd = 1e18f; for (int i = a; i <= b; i++) { float dx = p[i].x - q.x, dz = p[i].z - q.z, dd = dx * dx + dz * dz; if (dd < bd) { bd = dd; best = i; } }
        return best;
    }
    public Vector3 At(float s, float side = 0) { int i = Mathf.Clamp((int)s, 0, n - 1); int j = Mathf.Min(n - 1, i + 1); var q = Vector3.Lerp(p[i], p[j], Mathf.Clamp01(s - i)); return q + new Vector3(d[i].z, 0, -d[i].x) * side; }

    // t0, x0: where on the first edge the car is (along, sideways). hw, hl: half width and length. corner: how widely bends are rounded.
    // park: it ends at a proper place at the kerb, else wherever tEnd is
    public static ServiceTrack Build(List<int> path, float t0, float x0, float tEnd, float hw, float hl, float corner, float aLat, float aBrake, float vMax, bool urgent, bool park = true)
    {
        var E = World.edges; var tr = new ServiceTrack(path) { park = park }; int m = path.Count; var S = new float[m + 1]; S[0] = -t0; for (int i = 0; i < m; i++) S[i + 1] = S[i] + E[path[i]].len; float total = S[m - 1] + tEnd;
        // do not stop in the middle of a junction
        if (!park) for (int i = m - 1; i >= 0 && S[i + 1] > total - 40; i--)
            {
                var e = E[path[i]]; int ways = 0; foreach (int o in World.outEdges[e.b]) if (E[o].traffic && o != e.rev && E[o].cls <= 4) ways++; if (ways < 2) continue; float z = World.StopDist(e) + hl + 1; if (Mathf.Abs(total - S[i + 1]) >= z) continue;
                if (i < m - 1 && S[i + 1] + z - S[m - 1] < E[path[m - 1]].len - 1) total = S[i + 1] + z; else if (S[i + 1] - z > 12) total = S[i + 1] - z;
            }
        while (m > 1 && S[m - 1] >= total) m--; float tLast = Mathf.Clamp(total - S[m - 1], .2f, E[path[m - 1]].len); if (m < path.Count) path.RemoveRange(m, path.Count - m);
        // where it has to turn, and to which side
        var turns = new List<(float s, int side)>(); for (int i = 0; i + 1 < m; i++) { var A = E[path[i]]; var B = E[path[i + 1]]; float a = Vector3.SignedAngle(A.dir, B.dir, Vector3.up); if (Mathf.Abs(a) > 30 || A.road != B.road && Mathf.Abs(a) > 9 && A.cls != B.cls) turns.Add((S[i + 1], a > 0 ? 1 : -1)); }
        // samples along the middle of the road with the sideways position wanted there
        var smp = new List<Smp>(); float oCur = x0, sPrev = 0, along = 7 + corner; int lane = -1, ti = 0; bool fresh = true; float hold = -1, lastLeft = -99, lastLeftA = 0;
        for (int i = 0; i < m; i++)
        {
            var e = E[path[i]]; float a = i == 0 ? t0 : 0, b = i == m - 1 ? tLast : e.len; if (lane < 0) { float bd = 1e9f; for (int k = 0; k < e.lanes; k++) { float q = Mathf.Abs(e.LaneOffset(k) - x0); if (q < bd) { bd = q; lane = k; } } }
            int steps = Mathf.Max(1, Mathf.CeilToInt((b - a) / 2f)); float outer = e.baseOff + e.lanes * e.laneW, kerb = park ? ServiceRoute.KerbOff(e, hw) : Mathf.Max(e.LaneOffset(e.lanes - 1), outer - hw - .25f);
            for (int k = 0; k <= steps; k++)
            {
                float t = Mathf.Lerp(a, b, k / (float)steps), s = S[i] + t, left = total - s; while (ti < turns.Count && turns[ti].s < s - .01f) ti++; bool turning = ti < turns.Count && turns[ti].s - s < 70;
                int want = lane; if (s < hold) { } else if (turning) want = turns[ti].side > 0 ? e.lanes - 1 : 0; else if (left < 120) want = e.lanes - 1; else if (urgent && e.lanes > 1) want = 0; want = Mathf.Clamp(want, 0, e.lanes - 1);
                // lane by lane at speed; over to the kerb in time, and with a swing at the end where the road has just got wider
                lane = want; float o = e.LaneOffset(want), lim = Mathf.Abs(s - sPrev) * ServiceRoute.SIDE; if (!park) { if (left < 30) o = kerb; } else if (!turning) { float min = kerb - ServiceRoute.SIDE * Mathf.Max(0, left - along); if (o < min) o = min; if (oCur < min - .15f) lim = Mathf.Abs(s - sPrev) * ServiceRoute.SWING; }
                bool f = fresh && i > 0; oCur = f ? o : Mathf.Clamp(o, oCur - lim, oCur + lim); fresh = false; sPrev = s;
                float lft = e.rev >= 0 && e.baseOff == 0 ? 0 : ServiceRoute.Left(path[i]); smp.Add(new Smp { i = i, t = t, s = s, o = oCur, lo = Mathf.Min(lft + hw + .05f, e.LaneOffset(e.lanes - 1)), hi = Mathf.Max(Mathf.Max(outer - hw - .05f, e.LaneOffset(e.lanes - 1)), park && left < 60 ? kerb : -99), first = k == 0, fresh = f, last = i == m - 1 && k == steps });
            }
            // sharp turn ahead: the new street starts with its own sideways position (turning right round: further out, or it would not fit)
            if (i + 1 < m)
            {
                float ang = Vector3.SignedAngle(e.dir, E[path[i + 1]].dir, Vector3.up); if (Mathf.Abs(ang) <= 40) continue; int nl = E[path[i + 1]].lanes; bool uTurn = ang < 0 && S[i + 1] - lastLeft < 45 && ang + lastLeftA < -140; fresh = true; float after = total - S[i + 1]; int leftLane = park && after < 150 ? Mathf.Clamp(nl - 1 - Mathf.FloorToInt(Mathf.Max(0, after - 26) / 27f), 0, nl - 1) : 0;
                lane = ang > 0 ? nl - 1 : uTurn ? Mathf.Max(Mathf.Min(nl - 1, 3), leftLane) : leftLane; hold = S[i + 1] + (uTurn ? 25 : 10); if (ang < 0) { lastLeftA = S[i + 1] - lastLeft < 45 ? lastLeftA + ang : ang; lastLeft = S[i + 1]; }
            }
        }
        // where the road gets narrower, be over in time
        for (int k = smp.Count - 2; k >= 0; k--) { var q = smp[k]; var nx = smp[k + 1]; if (!nx.fresh) { float lim = (nx.s - q.s) * .2f; q.hi = Mathf.Min(q.hi, nx.hi + lim); q.lo = Mathf.Max(q.lo, nx.lo - lim); } smp[k] = q; }
        var raw = new List<Pt>(); float skip = -1e9f;
        for (int k = 0; k < smp.Count; k++)
        {
            var q = smp[k]; var e = E[path[q.i]]; float o = q.s < 12 ? q.o : q.lo > q.hi ? (q.lo + q.hi) / 2 : Mathf.Clamp(q.o, q.lo, q.hi); var pt = new Pt { p = e.pa + e.dir * q.t + Vector3.up * (e.At(q.t).y - e.pa.y) + e.right * o, e = path[q.i], k = q.i, o = o, s = q.s };
            if (q.first && q.i > 0 && raw.Count > 0)
            {
                // where the two lane lines meet: cut off what sticks out beyond it
                bool cut = false; float c, u = 0, w = 0; void Meet() { var A = E[raw[raw.Count - 1].e].dir; var D = F(pt.p - raw[raw.Count - 1].p); c = Cross(A, e.dir); if (Mathf.Abs(c) < .06f) { u = w = 0; return; } u = Cross(D, e.dir) / c; w = Cross(D, A) / c; }
                Meet(); for (int g = 0; g < 16 && u < -.05f && u > -30 && raw.Count > 1; g++) { raw.RemoveAt(raw.Count - 1); cut = true; Meet(); }
                if (cut && u > .05f && u < 8 || !cut && u > .05f && u < 12 && w > .05f) { var L = raw[raw.Count - 1]; raw.Add(new Pt { p = L.p + E[L.e].dir * u, e = L.e, k = L.k, o = L.o, s = q.s }); }
                if (w > .05f && w < 30) skip = q.s + w;
            }
            if (q.s < skip && !q.last) continue; raw.Add(pt);
        }
        // a point every metre
        var P = new List<Vector3>(); var Pe = new List<int>(); var Po = new List<float>(); float acc = 0; P.Add(raw[0].p); Pe.Add(raw[0].k); Po.Add(raw[0].o);
        for (int i = 1; i < raw.Count; i++)
        {
            Vector3 a = raw[i - 1].p, b = raw[i].p; float L = Vector3.Distance(F(a), F(b)); if (L < 1e-4f) continue; float t = 1 - acc; while (t <= L) { P.Add(Vector3.Lerp(a, b, t / L)); Pe.Add(raw[i].k); Po.Add(Mathf.Lerp(raw[i - 1].o, raw[i].o, t / L)); t += 1; }
            acc = L - (t - 1);
        }
        if (park && acc > .03f && P.Count > 1) { var z = raw[raw.Count - 1]; P.Add(z.p); Pe.Add(z.k); Po.Add(z.o); }
        if (P.Count < 2) { P.Add(raw[raw.Count - 1].p + E[path[m - 1]].dir * .5f); Pe.Add(m - 1); Po.Add(raw[raw.Count - 1].o); }
        // round it off
        for (int pass = 0; pass < 2; pass++) Smooth(P, Mathf.RoundToInt(corner));
        int core = P.Count; tr.end = 0; var dl = F(P[core - 1] - P[Mathf.Max(0, core - 4)]); dl = dl.sqrMagnitude > .01f ? dl.normalized : E[path[m - 1]].dir; for (int i = 0; i < 16; i++) { P.Add(P[P.Count - 1] + dl); Pe.Add(m - 1); Po.Add(Po[core - 1]); }      // something to steer at behind the goal
        Respace(P, Pe, Po, core, out int endI, out float endAt); int n = P.Count; tr.n = n; tr.p = P.ToArray(); tr.k = Pe.ToArray(); tr.e = new int[n]; for (int i = 0; i < n; i++) tr.e[i] = path[tr.k[i]]; tr.end = tr.length = park ? endAt : endI; tr.d = new Vector3[n]; tr.v = new float[n]; tr.lo = new float[n]; tr.hi = new float[n]; tr.opp = new float[n];
        for (int i = 0; i < n; i++) { var dd = F(P[Mathf.Min(n - 1, i + 1)] - P[Mathf.Max(0, i - 1)]); tr.d[i] = dd.sqrMagnitude > 1e-6f ? dd.normalized : i > 0 ? tr.d[i - 1] : E[path[0]].dir; }
        for (int i = 0; i < n; i++)
        {
            var e = E[tr.e[i]]; float road = Mathf.Min(vMax, e.speed * (urgent ? e.cls == 6 ? 1.4f : 1.55f : 1)); int a = Mathf.Max(0, i - 3), b = Mathf.Min(n - 1, i + 3); float ang = Vector3.Angle(tr.d[a], tr.d[b]) * Mathf.Deg2Rad, R = ang > .004f ? (b - a) / ang : 9999; tr.v[i] = i >= (park ? Mathf.CeilToInt(endAt) : endI) ? 0 : Mathf.Clamp(Mathf.Sqrt(aLat * R), 3.2f, road);
            float o = Po[i]; bool bend = R < 30; float left = e.rev >= 0 && e.baseOff == 0 ? 0 : ServiceRoute.Left(tr.e[i]), right = e.baseOff + e.lanes * e.laneW, far = e.rev >= 0 && e.baseOff == 0 ? -E[e.rev].laneW : left;
            tr.hi[i] = bend ? .3f : Mathf.Max(0, right - hw - .15f - o); tr.lo[i] = bend ? -.3f : Mathf.Min(0, left + hw + .15f - o); tr.opp[i] = bend ? -.6f : Mathf.Min(tr.lo[i], far + hw + .3f - o);
        }
        for (int i = n - 2; i >= 0; i--) tr.v[i] = Mathf.Min(tr.v[i], Mathf.Sqrt(tr.v[i + 1] * tr.v[i + 1] + 2 * aBrake));
        // the stop lines of the signals on the way
        for (int i = 0; i + 1 < m; i++) { var e = E[path[i]]; if (e.sig < 0) continue; var sp = F(e.pb - e.dir * World.StopDist(e)); float bd = 400; int bi = -1; for (int k = 0; k < endI; k++) { if (tr.k[k] != i && tr.k[k] != i - 1 && tr.k[k] != i - 2) continue; float q = Mathf.Abs(Vector3.Dot(F(tr.p[k]) - sp, e.dir)) * 3 + Vector3.Distance(F(tr.p[k]), sp); if (q < bd) { bd = q; bi = k; } } if (bi >= 0) tr.stops.Add((bi, path[i])); }
        return tr;
    }
    static void Smooth(List<Vector3> P, int w)
    {
        int n = P.Count; var sum = new Vector3[n + 1]; for (int i = 0; i < n; i++) sum[i + 1] = sum[i] + (P[i] - P[0]); var o = P[0]; for (int i = 0; i < n; i++) { int k = Mathf.Min(w, Mathf.Min(i, n - 1 - i)); P[i] = o + (sum[i + k + 1] - sum[i - k]) / (2 * k + 1); }
    }
    // rounding moves the points closer together: spread them one metre apart again
    static void Respace(List<Vector3> P, List<int> e, List<float> o, int core, out int endI, out float endAt)
    {
        var q = new List<Vector3> { P[0] }; var qe = new List<int> { e[0] }; var qo = new List<float> { o[0] }; float acc = 0; endI = 0; endAt = 0;
        for (int i = 1; i < P.Count; i++)
        {
            float L = Vector3.Distance(F(P[i - 1]), F(P[i])); if (L > 1e-5f) { float t = 1 - acc; while (t <= L) { q.Add(Vector3.Lerp(P[i - 1], P[i], t / L)); qe.Add(e[i]); qo.Add(Mathf.Lerp(o[i - 1], o[i], t / L)); t += 1; } acc = L - (t - 1); }
            if (i == core - 1) { endI = q.Count - 1; endAt = endI + acc; }
        }
        P.Clear(); P.AddRange(q); e.Clear(); e.AddRange(qe); o.Clear(); o.AddRange(qo); endI = Mathf.Clamp(endI, 1, P.Count - 1); endAt = Mathf.Max(1, endAt); if (P.Count < 2) { P.Add(P[0] + Vector3.forward); e.Add(e[0]); o.Add(o[0]); endI = 1; endAt = 1; }
    }
}

public static partial class World
{
    // all the road edges around a place
    public static List<int> EdgesNear(Vector3 p, float r) => new List<int>(GridNear(edgeGrid, 40, p, r));
    // where three or more arms meet (there are crossings beside it), and how wide the widest road there is
    public static bool Meeting(int node) => data.nd[node] >= 3; public static float NodeWidth(int node) => maxW[node];
}
