using System.Collections.Generic;
using UnityEngine;

// The road surface. Every road of the map is a strip with its own width and height profile; where strips meet or run into each other on
// one level, the less important one is cut away, so that no piece of road ever lies on another. Walls, barriers, bridge decks and
// pillars follow from the outline of what is left, painted lines and sidewalks stop where another road begins.
public static partial class World
{
    sealed class RStrip { public MapRoad r; public int ri, n; public Vector3[] Q, S, L, R; public float[] s, hl, hr; public int[] at; public float maxY; }
    sealed class RPoly { public Vector2[] v; public Vector2 a0, a1, b0, b1; public float y0, y1, x0, x1, z0, z1; public int road, seg, rank, cls; public bool deck, solid; public List<Vector2[]> bits; }
    static RStrip[] strips; static readonly List<RPoly> polys = new List<RPoly>(); static readonly Dictionary<long, List<int>> polyGrid = new Dictionary<long, List<int>>(); const float PCELL = 20, DECK = 1.0f;
    static int[] armAt, armRoad, armIdx; static sbyte[] armDir;      // node -> the road ends and passings that meet there

    static Vector2 V2(Vector3 p) => new Vector2(p.x, p.z);
    static Vector3 ArmDir(int a) { var p = data.roads[armRoad[a]].p; int i = armIdx[a]; return Flat(nodes[p[i + armDir[a]]] - nodes[p[i]]).normalized; }

    // ------------------------------------------------------------------ strips
    static void MakeArms()
    {
        int n = nodes.Length; armAt = new int[n + 1]; foreach (var r in data.roads) { if (r.p == null) continue; for (int i = 0; i < r.p.Length; i++) armAt[r.p[i] + 1] += (i > 0 ? 1 : 0) + (i < r.p.Length - 1 ? 1 : 0); }
        for (int i = 0; i < n; i++) armAt[i + 1] += armAt[i]; int m = armAt[n]; armRoad = new int[m]; armIdx = new int[m]; armDir = new sbyte[m]; var fill = new int[n];
        for (int ri = 0; ri < data.roads.Length; ri++) { var p = data.roads[ri].p; if (p == null) continue; for (int i = 0; i < p.Length; i++) for (int d = -1; d <= 1; d += 2) { if (i + d < 0 || i + d >= p.Length) continue; int k = armAt[p[i]] + fill[p[i]]++; armRoad[k] = ri; armIdx[k] = i; armDir[k] = (sbyte)d; } }
    }
    static int Arms(int node) => armAt[node + 1] - armAt[node];
    // this road's end runs straight on into another road's end: the arm of that road (or -1). Where more roads meet, the main ones find each other
    static int Ahead(int ri, bool end)
    {
        var r = data.roads[ri]; int last = r.p.Length - 1, node = end ? r.p[last] : r.p[0], me = -1; if (Arms(node) < 2) return -1; for (int a = armAt[node]; a < armAt[node + 1]; a++) if (armRoad[a] == ri && armIdx[a] == (end ? last : 0)) me = a; if (me < 0) return -1; var d = ArmDir(me); int best = -1; float bs = -9; bool two = Arms(node) == 2;
        for (int a = armAt[node]; a < armAt[node + 1]; a++)
        {
            if (armRoad[a] == ri) continue; var o = data.roads[armRoad[a]]; if (o.c == 7 != (r.c == 7) || armIdx[a] != 0 && armIdx[a] != o.p.Length - 1) continue; float dot = -Vector3.Dot(d, ArmDir(a)); if (dot < (two ? .55f : .93f) || !two && o.c != r.c) continue; if (r.o != 0 && o.o != 0 && Away(me, r) == Away(a, o)) continue; float sc = dot * 4 + (o.c == r.c ? 1 : 0) + (o.n == r.n ? .5f : 0) - Mathf.Abs(o.w - r.w) * .02f; if (sc > bs) { bs = sc; best = a; }
        }
        return best;
    }
    static bool Away(int arm, MapRoad r) => r.o > 0 == armDir[arm] > 0;
    static int Onward(int ri, bool end)
    {
        int a = Ahead(ri, end); if (a < 0) return -1; var o = data.roads[armRoad[a]]; bool oe = armIdx[a] != 0; if (o.p.Length > 1 && o.p[0] == o.p[o.p.Length - 1]) return -1; int b = Ahead(armRoad[a], oe); return b >= 0 && armRoad[b] == ri && armIdx[b] == (end ? data.roads[ri].p.Length - 1 : 0) ? a : -1;
    }
    static RStrip MakeStrip(int ri)
    {
        var r = data.roads[ri]; if (r.p == null || r.p.Length < 2) return null; bool any = false; foreach (int k in r.p) if (InBounds(nodes[k], 600)) any = true; if (!any) return null;
        int onA = Onward(ri, false), onB = Onward(ri, true); float hw = r.w / 2, ha = onA >= 0 ? Mathf.Min(hw, data.roads[armRoad[onA]].w / 2) : hw, hb = onB >= 0 ? Mathf.Min(hw, data.roads[armRoad[onB]].w / 2) : hw;
        var Q = new List<Vector3>(); var at = new int[r.p.Length]; bool prof = r.k != null && r.k.Length == r.p.Length - 1 && r.y != null; float total = 0; for (int i = 1; i < r.p.Length; i++) total += Vector3.Distance(Flat(nodes[r.p[i]]), Flat(nodes[r.p[i - 1]]));
        float tk = r.c == 0 || r.c == 5 ? 22 : 9, tm = r.c == 0 ? 70 : 38, ta = Mathf.Min(Mathf.Clamp((hw - ha) * tk, 0, tm), total * .45f), tb = Mathf.Min(Mathf.Clamp((hw - hb) * tk, 0, tm), total * .45f);
        if (prof)
        {
            int q = 0; for (int i = 0; i < r.p.Length - 1; i++) { var a = nodes[r.p[i]]; var b = nodes[r.p[i + 1]]; at[i] = Q.Count; for (int j = 0; j < r.k[i]; j++) { var p = Vector3.Lerp(a, b, j / (float)r.k[i]); p.y = r.y[q++]; Q.Add(p); } } at[r.p.Length - 1] = Q.Count; var z = nodes[r.p[r.p.Length - 1]]; z.y = r.y[q]; Q.Add(z);
        }
        else
        {
            float acc = 0; for (int i = 0; i < r.p.Length - 1; i++)
            {
                var a = nodes[r.p[i]]; var b = nodes[r.p[i + 1]]; at[i] = Q.Count; Q.Add(a); float L = Vector3.Distance(Flat(a), Flat(b));
                void Ins(float s) { if (s > acc + .5f && s < acc + L - .5f) Q.Add(Vector3.Lerp(a, b, (s - acc) / L)); } if (ta > 1) Ins(ta); if (tb > 1) Ins(total - tb); acc += L;
            }
            at[r.p.Length - 1] = Q.Count; Q.Add(nodes[r.p[r.p.Length - 1]]);
        }
        int n = Q.Count; var t = new RStrip { r = r, ri = ri, n = n, Q = Q.ToArray(), at = at, s = new float[n], hl = new float[n], hr = new float[n], S = new Vector3[n], L = new Vector3[n], R = new Vector3[n] };
        for (int i = 0; i < n; i++) { if (i > 0) t.s[i] = t.s[i - 1] + Vector3.Distance(Flat(t.Q[i]), Flat(t.Q[i - 1])); t.maxY = Mathf.Max(t.maxY, t.Q[i].y); } total = t.s[n - 1]; bool cut = prof && r.e != null && r.e.Length == 2 * n;
        for (int i = 0; i < n; i++)
        {
            float h = hw; if (ta > 0) h = Mathf.Min(h, Mathf.Lerp(ha, hw, t.s[i] / ta)); if (tb > 0) h = Mathf.Min(h, Mathf.Lerp(hb, hw, (total - t.s[i]) / tb)); t.hl[i] = t.hr[i] = h; if (cut) { t.hl[i] = Mathf.Max(h * .3f, Mathf.Min(h, hw - r.e[i])); t.hr[i] = Mathf.Max(h * .3f, Mathf.Min(h, hw - r.e[n + i])); }
            Vector3 d0 = i > 0 ? Dir(t.Q[i - 1], t.Q[i]) : onA >= 0 ? -ArmDir(onA) : Vector3.zero, d1 = i < n - 1 ? Dir(t.Q[i], t.Q[i + 1]) : onB >= 0 ? ArmDir(onB) : Vector3.zero; var d = d0 + d1; if (d.sqrMagnitude < 1e-4f) d = d1.sqrMagnitude > 0 ? d1 : d0; d.Normalize(); var rt = new Vector3(d.z, 0, -d.x); var e = d1.sqrMagnitude > 0 ? d1 : d0; float m = 1f / Mathf.Max(.45f, Vector3.Dot(rt, new Vector3(e.z, 0, -e.x))); t.S[i] = rt * Mathf.Min(m, 2f);
            t.L[i] = t.Q[i] - t.S[i] * t.hl[i]; t.R[i] = t.Q[i] + t.S[i] * t.hr[i];
        }
        return t;
    }
    static Vector3 Dir(Vector3 a, Vector3 b) { var d = Flat(b - a); float L = d.magnitude; return L > 1e-4f ? d / L : Vector3.zero; }

    // ------------------------------------------------------------------ convex pieces (counter-clockwise seen from above, x to the right, z up)
    static float CrossV(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    static float AreaOf(Vector2[] p) { float a = 0; for (int i = 0; i < p.Length; i++) { var q = p[i + 1 < p.Length ? i + 1 : 0]; a += p[i].x * q.y - q.x * p[i].y; } return a * .5f; }
    static readonly Vector2[] buf0 = new Vector2[64], buf1 = new Vector2[64]; static int bn0, bn1;
    // the part of p left of a->b goes to buf0, the part right of it to buf1
    static void SplitBy(Vector2[] p, int n, Vector2 a, Vector2 b)
    {
        bn0 = bn1 = 0; var d = b - a; float prev = CrossV(d, p[n - 1] - a); var pp = p[n - 1]; float tol = 1e-4f * d.magnitude;
        for (int i = 0; i < n; i++)
        {
            float c = CrossV(d, p[i] - a); if (c > tol && prev < -tol || c < -tol && prev > tol) { var x = pp + (p[i] - pp) * (prev / (prev - c)); if (bn0 < 64) buf0[bn0++] = x; if (bn1 < 64) buf1[bn1++] = x; }
            if (c >= -tol && bn0 < 64) buf0[bn0++] = p[i]; if (c <= tol && bn1 < 64) buf1[bn1++] = p[i]; prev = c; pp = p[i];
        }
    }
    static Vector2[] Take(Vector2[] b, int n) { var r = new Vector2[n]; System.Array.Copy(b, r, n); return r; }
    static Vector2[] Both(Vector2[] a, Vector2[] b) { for (int i = 0; i < b.Length; i++) { SplitBy(a, a.Length, b[i], b[i + 1 < b.Length ? i + 1 : 0]); if (bn0 < 3) return null; a = Take(buf0, bn0); } return a; }
    static void Minus(List<Vector2[]> l, Vector2[] b)
    {
        for (int k = l.Count - 1; k >= 0; k--)
        {
            var a = l[k]; float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f, u0 = 1e9f, u1 = -1e9f, w0 = 1e9f, w1 = -1e9f; foreach (var q in a) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.y); z1 = Mathf.Max(z1, q.y); } foreach (var q in b) { u0 = Mathf.Min(u0, q.x); u1 = Mathf.Max(u1, q.x); w0 = Mathf.Min(w0, q.y); w1 = Mathf.Max(w1, q.y); } if (x1 < u0 || u1 < x0 || z1 < w0 || w1 < z0) continue;
            var parts = new List<Vector2[]>(); bool gone = true; var rest = a; for (int i = 0; i < b.Length; i++) { SplitBy(rest, rest.Length, b[i], b[i + 1 < b.Length ? i + 1 : 0]); if (bn1 >= 3) { var o = Take(buf1, bn1); if (Mathf.Abs(AreaOf(o)) > .004f) parts.Add(o); } if (bn0 < 3) { gone = false; break; } rest = Take(buf0, bn0); }
            if (!gone || Mathf.Abs(AreaOf(rest)) < .004f) continue; l.RemoveAt(k); l.AddRange(parts);
        }
    }
    static bool In(Vector2[] v, Vector2 p, float margin) { for (int i = 0; i < v.Length; i++) { var a = v[i]; var d = v[i + 1 < v.Length ? i + 1 : 0] - a; if (CrossV(d, p - a) < -margin * d.magnitude) return false; } return true; }
    static float LineDist(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; float L = d.magnitude; return L < 1e-4f ? Vector2.Distance(p, a) : Mathf.Abs(CrossV(d, p - a)) / L; }
    static float YAt(RPoly q, Vector2 p) { if (q.y0 == q.y1) return q.y0; float a = LineDist(p, q.a0, q.a1), b = LineDist(p, q.b0, q.b1); return Mathf.Lerp(q.y0, q.y1, a / Mathf.Max(1e-4f, a + b)); }
    static void AddPoly(RPoly q) { q.x0 = q.z0 = 1e9f; q.x1 = q.z1 = -1e9f; foreach (var p in q.v) { q.x0 = Mathf.Min(q.x0, p.x); q.x1 = Mathf.Max(q.x1, p.x); q.z0 = Mathf.Min(q.z0, p.y); q.z1 = Mathf.Max(q.z1, p.y); } int id = polys.Count; polys.Add(q); for (int x = Mathf.FloorToInt(q.x0 / PCELL); x <= Mathf.FloorToInt(q.x1 / PCELL); x++) for (int z = Mathf.FloorToInt(q.z0 / PCELL); z <= Mathf.FloorToInt(q.z1 / PCELL); z++) { var k = Key(x, z); if (!polyGrid.TryGetValue(k, out var l)) polyGrid[k] = l = new List<int>(); l.Add(id); } }
    static void AddShape(Vector2[] v, RPoly like) { if (AreaOf(v) < 0) System.Array.Reverse(v); if (AreaOf(v) < .02f) return; AddPoly(new RPoly { v = v, a0 = like.a0, a1 = like.a1, b0 = like.b0, b1 = like.b1, y0 = like.y0, y1 = like.y1, road = like.road, seg = like.seg, rank = like.rank, cls = like.cls, deck = like.deck, solid = like.solid }); }
    static bool Convex(Vector2[] v) { int s = 0; for (int i = 0; i < v.Length; i++) { float c = CrossV(v[(i + 1) % v.Length] - v[i], v[(i + 2) % v.Length] - v[(i + 1) % v.Length]); if (Mathf.Abs(c) < 1e-5f) continue; int k = c > 0 ? 1 : -1; if (s != 0 && k != s) return false; s = k; } return true; }
    static void MakePolys()
    {
        for (int ri = 0; ri < strips.Length; ri++)
        {
            var t = strips[ri]; if (t == null) continue; for (int j = 0; j < t.n - 1; j++)
            {
                if (!InBounds(t.Q[j], 600) && !InBounds(t.Q[j + 1], 600) || t.s[j + 1] - t.s[j] < .02f) continue; float ya = t.Q[j].y, yb = t.Q[j + 1].y; bool up = Mathf.Max(ya, yb) > .3f; var like = new RPoly { a0 = V2(t.L[j]), a1 = V2(t.R[j]), b0 = V2(t.L[j + 1]), b1 = V2(t.R[j + 1]), y0 = ya, y1 = yb, road = ri, seg = j, cls = t.r.c, rank = RankOf(t.r, ri), deck = up && t.r.b == 1, solid = up && t.r.b == 0 };
                var v = new[] { like.a0, like.a1, like.b1, like.b0 }; if (Convex(v)) AddShape(v, like); else { AddShape(new[] { like.a0, like.a1, like.b1 }, like); AddShape(new[] { like.a0, like.b1, like.b0 }, like); }
            }
        }
        // the open corners between road ends
        for (int n = 0; n < nodes.Length; n++)
        {
            int c = Arms(n); if (c < 2 || !InBounds(nodes[n], 500)) continue; float big = 0, two = 0; bool bend = false; int cls = 9; for (int a = armAt[n]; a < armAt[n + 1]; a++) { var r = data.roads[armRoad[a]]; if (r.c == 7) continue; float h = r.w / 2; if (h > big) { two = big; big = h; } else if (h > two) two = h; cls = Mathf.Min(cls, r.c); for (int b = a + 1; b < armAt[n + 1]; b++) if (data.roads[armRoad[b]].c != 7) { float g = Vector3.Angle(ArmDir(a), ArmDir(b)); if (g < 150 && g > 25) bend = true; } }
            if (!bend || two < .8f) continue; float y = nodes[n].y; const int K = 14; var v = new Vector2[K]; for (int i = 0; i < K; i++) { float a = i * Mathf.PI * 2 / K; v[i] = new Vector2(nodes[n].x + Mathf.Cos(a) * two, nodes[n].z + Mathf.Sin(a) * two); }
            bool br = false; for (int a = armAt[n]; a < armAt[n + 1]; a++) if (data.roads[armRoad[a]].b == 1) br = true; AddShape(v, new RPoly { y0 = y, y1 = y, road = -1 - n, seg = 0, cls = cls, rank = 9 << 26 | n, deck = y > .3f && br, solid = y > .3f && !br });
        }
    }
    // smaller is more important
    static int RankOf(MapRoad r, int ri) { int c = r.c; return c << 26 | (511 - Mathf.Min(511, Mathf.RoundToInt(r.w * 8))) << 14 & 0x3ffffff | ri & 0x3fff; }
    static readonly List<int> pn = new List<int>(); static readonly HashSet<int> pseen = new HashSet<int>();
    static List<int> PolysNear(float x0, float z0, float x1, float z1)
    {
        pn.Clear(); pseen.Clear(); for (int x = Mathf.FloorToInt(x0 / PCELL); x <= Mathf.FloorToInt(x1 / PCELL); x++) for (int z = Mathf.FloorToInt(z0 / PCELL); z <= Mathf.FloorToInt(z1 / PCELL); z++) if (polyGrid.TryGetValue(Key(x, z), out var l)) foreach (int i in l) { var q = polys[i]; if (q.x1 < x0 || q.x0 > x1 || q.z1 < z0 || q.z0 > z1) continue; if (pseen.Add(i)) pn.Add(i); } return pn;
    }
    static void CutPolys()
    {
        for (int i = 0; i < polys.Count; i++) polys[i].bits = new List<Vector2[]> { polys[i].v };
        var over = new List<(int, int)>();
        for (int i = 0; i < polys.Count; i++)
        {
            var A = polys[i]; var l = PolysNear(A.x0, A.z0, A.x1, A.z1); for (int m = 0; m < l.Count; m++)
            {
                int k = l[m]; if (k == i) continue; var B = polys[k]; if (A.road == B.road && Mathf.Abs(A.seg - B.seg) <= 2 && A.seg != B.seg) continue; bool before = B.rank < A.rank || B.rank == A.rank && (B.road < A.road || B.road == A.road && (B.seg < A.seg || B.seg == A.seg && k < i)); bool flat = A.y0 == A.y1 && B.y0 == B.y1 && A.y0 == B.y0; if (flat && !before) continue;
                var x = Both(A.v, B.v); if (x == null) continue; float ar = Mathf.Abs(AreaOf(x)); if (ar < .03f) continue; if (flat) { Minus(A.bits, B.v); continue; }
                var c = Vector2.zero; foreach (var q in x) c += q; c /= x.Length; float ya = YAt(A, c), yb = YAt(B, c), d = yb - ya;
                if (Mathf.Abs(d) < 1.8f) { if (before) Minus(A.bits, B.v); } else if (d > 0 && B.solid) { if (d >= 4.2f) over.Add((k, i)); else Minus(A.bits, B.v); }
            }
        }
        // an embankment with a road through it is a bridge there
        foreach (var (up, low) in over) { polys[up].solid = false; polys[up].deck = true; }
    }
    static bool Covered(Vector2 p, float y, float tol) { if (!polyGrid.TryGetValue(Key(Mathf.FloorToInt(p.x / PCELL), Mathf.FloorToInt(p.y / PCELL)), out var l)) return false; foreach (int i in l) { var q = polys[i]; if (p.x < q.x0 || p.x > q.x1 || p.y < q.z0 || p.y > q.z1 || !In(q.v, p, 0)) continue; if (Mathf.Abs(YAt(q, p) - y) < tol) return true; } return false; }
    // is there a road on the ground here? (margin: how far beside it still counts)
    public static bool RoadAt(Vector3 w, float margin, int maxCls = 6, int notRoad = -1)
    {
        var p = V2(w); for (int dx = -1; dx <= 1; dx += 2) for (int dz = -1; dz <= 1; dz += 2)
            {
                int cx = Mathf.FloorToInt((p.x + dx * margin) / PCELL), cz = Mathf.FloorToInt((p.y + dz * margin) / PCELL); if (dx > -1 && cx == Mathf.FloorToInt((p.x - margin) / PCELL) || dz > -1 && cz == Mathf.FloorToInt((p.y - margin) / PCELL)) continue;
                if (polyGrid.TryGetValue(Key(cx, cz), out var l)) foreach (int i in l) { var q = polys[i]; if (q.cls > maxCls || q.road == notRoad || q.deck || p.x < q.x0 - margin || p.x > q.x1 + margin || p.y < q.z0 - margin || p.y > q.z1 + margin || Mathf.Min(q.y0, q.y1) > 2.5f && !q.solid) continue; if (In(q.v, p, margin)) return true; }
            }
        return false;
    }
    static Vector3 P3(RPoly q, Vector2 p, float dy) => new Vector3(p.x, YAt(q, p) + dy, p.y);
    static void EmitPolys()
    {
        foreach (var q in polys)
        {
            foreach (var b in q.bits)
            {
                if (b.Length < 3) continue; var mid = Vector2.zero; foreach (var p in b) mid += p; mid /= b.Length; var mb = Chunk(new Vector3(mid.x, 0, mid.y), "road"); var a0 = P3(q, b[0], .02f);
                for (int i = 1; i + 1 < b.Length; i++) { var p = P3(q, b[i], .02f); var r = P3(q, b[i + 1], .02f); mb.TriUV(a0, r, p, UV(a0), UV(r), UV(p)); }
                if (Mathf.Max(q.y0, q.y1) <= .12f) continue; if (q.deck) { var cm = Chunk(new Vector3(mid.x, 0, mid.y), "concrete"); var u0 = P3(q, b[0], -DECK); for (int i = 1; i + 1 < b.Length; i++) cm.Tri(u0, P3(q, b[i], -DECK), P3(q, b[i + 1], -DECK)); }
                for (int i = 0; i < b.Length; i++) Outline(q, b[i], b[i + 1 < b.Length ? i + 1 : 0]);
            }
        }
    }
    // one side of a raised piece: where no other road goes on, there is a wall down to the ground (or the edge of a deck) and a barrier
    static void Outline(RPoly q, Vector2 a, Vector2 b)
    {
        float len = Vector2.Distance(a, b); if (len < .05f) return; var d = (b - a) / len; var o = new Vector2(d.y, -d.x); int n = Mathf.Max(1, Mathf.CeilToInt(len / 1.5f)); int run = -1; bool cap = false; if (q.road >= 0 && strips[q.road] != null) { var t = strips[q.road]; var rd = V2(Dir(t.Q[q.seg], t.Q[q.seg + 1])); cap = Mathf.Abs(Vector2.Dot(rd, d)) < .5f; }
        for (int k = 0; k <= n; k++)
        {
            bool open = false; if (k < n) { var m = a + d * (len * (k + .5f) / n); open = !Covered(m + o * .14f, YAt(q, m), .5f); if (open && cap && Covered(m + o * .5f, YAt(q, m), .9f)) open = false; }
            if (open) { if (run < 0) run = k; continue; } if (run < 0) continue; Vector2 p0 = a + d * (len * run / n), p1 = a + d * (len * k / n); run = -1; Wall(q, p0, p1, o, cap);
        }
    }
    static void Wall(RPoly q, Vector2 p0, Vector2 p1, Vector2 o, bool cap)
    {
        Vector3 t0 = P3(q, p0, .02f), t1 = P3(q, p1, .02f); float top = Mathf.Max(t0.y, t1.y); if (top < .14f) return; var mid = (t0 + t1) / 2; var cm = Chunk(mid, "concrete"); Vector3 Low(Vector3 v) => new Vector3(v.x, q.deck ? Mathf.Max(0, v.y - DECK - .02f) : -.02f, v.z); cm.Quad(Low(t0), t0, t1, Low(t1));
        if (cap || top < 1.0f) return; var bm = Chunk(mid, "barrier"); var dd = t1 - t0; float len = dd.magnitude; if (len < .12f) return; bm.BoxR(mid - new Vector3(o.x, 0, o.y) * .16f + Vector3.up * .5f, new Vector3(.3f, 1f, len + .06f), Quaternion.LookRotation(dd / len));
    }
    // piers under bridges, never on a road below
    static void Pillars()
    {
        foreach (var t in strips)
        {
            if (t == null || t.maxY < 2.5f) continue; float next = 12; for (int j = 0; j < t.n - 1; j++)
            {
                float L = t.s[j + 1] - t.s[j]; if (L < .05f) continue; bool deck = t.r.b == 1; if (!deck) continue; while (next <= t.s[j + 1])
                {
                    bool done = false; foreach (float off in new[] { 0f, 2, -2, 4, -4, 6, -6, 8, -8 }) { float s = next + off; if (s < 1 || s > t.s[t.n - 1] - 1) continue; int k = j; while (k > 0 && t.s[k] > s) k--; while (k < t.n - 2 && t.s[k + 1] < s) k++; float f = (s - t.s[k]) / Mathf.Max(.01f, t.s[k + 1] - t.s[k]); var c = Vector3.Lerp(t.Q[k], t.Q[k + 1], f); float top = c.y - DECK; if (top < 1.6f) break; var sd = t.S[k].normalized; float w = t.hl[k] + t.hr[k]; c += sd * (t.hr[k] - t.hl[k]) * .5f; if (w > 14) { var c0 = c + sd * w * .25f; var c1 = c - sd * w * .25f; if (Below(c0, top, 1.7f) || Below(c1, top, 1.7f)) continue; Pier(c0, .8f, top); Pier(c1, .8f, top); } else { if (Below(c, top, 1.8f)) continue; Pier(c, .9f, top); } done = true; break; }
                    next += done ? 26 : 7;
                }
            }
        }
    }
    static void Pier(Vector3 c, float r, float top) => Chunk(c, "concrete").Cyl(new Vector3(c.x, 0, c.z), r, r, top, 10, false);
    static bool Below(Vector3 c, float top, float margin) { var p = V2(c); var l = PolysNear(p.x - margin, p.y - margin, p.x + margin, p.y + margin); foreach (int i in l) { var q = polys[i]; if (In(q.v, p, margin) && YAt(q, p) < top - .8f) return true; } return false; }
    // the end of an embankment under the first span
    static void Abutments()
    {
        foreach (var t in strips)
        {
            if (t == null || t.r.b == 1 || t.maxY < 1.2f) continue; for (int e = 0; e < 2; e++)
            {
                int j = e == 0 ? 0 : t.n - 1; if (t.Q[j].y < 1.2f) continue; int node = t.r.p[e == 0 ? 0 : t.r.p.Length - 1]; bool br = false; for (int a = armAt[node]; a < armAt[node + 1]; a++) if (data.roads[armRoad[a]].b == 1) br = true; if (!br) continue; Vector3 l = t.L[j], r = t.R[j]; l.y = r.y = t.Q[j].y; Vector3 l0 = new Vector3(l.x, 0, l.z), r0 = new Vector3(r.x, 0, r.z); var cm = Chunk(t.Q[j], "concrete"); cm.Quad(l0, l, r, r0); cm.Quad(r0, r, l, l0);
            }
        }
    }

    // ------------------------------------------------------------------ traffic lanes
    static void RoadEdges(int ri, RStrip t)
    {
        var r = t.r; float speed = r.c == 0 ? 29 : r.c == 1 ? 17 : r.c == 2 ? 16 : r.c == 3 ? 14 : r.c == 5 ? 14 : r.c == 4 ? 11 : 7;
        for (int i = 0; i < r.p.Length - 1; i++)
        {
            if (!InBounds(nodes[r.p[i]], 600) && !InBounds(nodes[r.p[i + 1]], 600)) continue; int a = r.p[i], b = r.p[i + 1], f = -1, g = -1; float hl = 99, hr = 99, cl = 99, cr = 99, sl = 0, sr = 0; bool high = false, cut = r.e != null && r.e.Length == 2 * t.n; int c = 0; for (int j = t.at[i]; j <= t.at[i + 1]; j++) { if (t.Q[j].y > .5f) high = true; hl = Mathf.Min(hl, t.hl[j]); hr = Mathf.Min(hr, t.hr[j]); sl += t.hl[j]; sr += t.hr[j]; c++; if (cut) { cl = Mathf.Min(cl, r.w / 2 - r.e[j]); cr = Mathf.Min(cr, r.w / 2 - r.e[t.n + j]); } }
            // on the ground the lanes may run a little past the edge where a road gets narrower; between walls they may not
            if (!high) { hl = Mathf.Min(cl, Mathf.Lerp(hl, sl / c, .35f)); hr = Mathf.Min(cr, Mathf.Lerp(hr, sr / c, .35f)); }
            float w = hl + hr; int lanes = Mathf.Max(1, r.l), lpd; float laneW, off; if (r.o != 0) { while (lanes > 1 && (w - .6f) / lanes < 2.75f) lanes--; lpd = lanes; laneW = Mathf.Max(2.2f, (w - .6f) / lanes); off = -hl + .3f; if (lanes == 1 && laneW > w - .4f) { laneW = w - .4f; off = -hl + .2f; } if (r.o < 0) off = -hr + .3f; }
            else { float h = Mathf.Min(hl, hr); lpd = Mathf.Max(1, r.l / 2); while (lpd > 1 && (h - .3f) / lpd < 2.6f) lpd--; laneW = r.l <= 1 ? Mathf.Max(1.4f, h - .3f) : Mathf.Max(2.2f, (h - .3f) / lpd); off = 0; }
            float[] ys = null; int k = t.at[i + 1] - t.at[i]; if (k > 1) { bool bent = false; ys = new float[k + 1]; for (int j = 0; j <= k; j++) { ys[j] = t.Q[t.at[i] + j].y; if (Mathf.Abs(ys[j] - Mathf.Lerp(t.Q[t.at[i]].y, t.Q[t.at[i + 1]].y, j / (float)k)) > .02f) bent = true; } if (!bent) ys = null; }
            if (r.o >= 0) f = AddEdge(a, b, ri, r, lpd, laneW, off, speed); if (r.o <= 0) g = AddEdge(b, a, ri, r, lpd, laneW, off, speed); if (f >= 0) { edges[f].ys = ys; edges[f].halfW = Mathf.Max(hl, hr); } if (g >= 0) { edges[g].halfW = Mathf.Max(hl, hr); if (ys != null) { var q = (float[])ys.Clone(); System.Array.Reverse(q); edges[g].ys = q; } } if (f >= 0 && g >= 0) { edges[f].rev = g; edges[g].rev = f; }
        }
    }

    // ------------------------------------------------------------------ where a road is crossed
    // real: only by streets (lines and crosswalks stop there); else by anything that drives (furniture keeps clear of it)
    static bool CrossAt(int ri, int i, bool real, out float trim, out int main)
    {
        trim = 0; main = 9; var r = data.roads[ri]; int node = r.p[i]; var d = i < r.p.Length - 1 ? Flat(nodes[r.p[i + 1]] - nodes[node]).normalized : Flat(nodes[node] - nodes[r.p[i - 1]]).normalized; bool hit = false;
        for (int a = armAt[node]; a < armAt[node + 1]; a++) { var o = data.roads[armRoad[a]]; if (armRoad[a] == ri || o.c == 7 || real && (o.c > 4 || o.b == 1 && r.b == 0)) continue; var e = ArmDir(a); float sin = Mathf.Abs(e.x * d.z - e.z * d.x); if (sin < .5f) continue; hit = true; main = Mathf.Min(main, o.c); trim = Mathf.Max(trim, o.w * .5f / sin + (real ? 2.4f : 1.4f)); }
        return hit;
    }
    static List<(float s, float trim)> Cuts(MapRoad r, float[] cum) { var cuts = new List<(float, float)>(); int ri = RoadIndex(r); for (int i = 0; i < r.p.Length; i++) if (CrossAt(ri, i, false, out float tr, out _)) cuts.Add((cum[i], tr)); return cuts; }
    static Dictionary<MapRoad, int> roadIdx; static int RoadIndex(MapRoad r) { if (roadIdx == null) { roadIdx = new Dictionary<MapRoad, int>(); for (int i = 0; i < data.roads.Length; i++) roadIdx[data.roads[i]] = i; } return roadIdx[r]; }
}
