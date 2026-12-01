using System.Collections.Generic;
using UnityEngine;

// GPS: the fastest way along the real road network (A* over the road graph, one-way streets respected).
public static partial class World
{
    static float[] rG; static int[] rFrom, rStamp, rClosed; static int rRun; static readonly List<(float f, int n)> heap = new List<(float, int)>();
    static void Push(float f, int n) { heap.Add((f, n)); int i = heap.Count - 1; while (i > 0) { int p = (i - 1) / 2; if (heap[p].f <= heap[i].f) break; (heap[p], heap[i]) = (heap[i], heap[p]); i = p; } }
    static (float f, int n) Pop()
    {
        var top = heap[0]; int last = heap.Count - 1; heap[0] = heap[last]; heap.RemoveAt(last); int i = 0;
        while (true) { int l = i * 2 + 1, r = l + 1, m = i; if (l < heap.Count && heap[l].f < heap[m].f) m = l; if (r < heap.Count && heap[r].f < heap[m].f) m = r; if (m == i) break; (heap[m], heap[i]) = (heap[i], heap[m]); i = m; }
        return top;
    }
    public static List<Vector3> Route(Vector3 from, Vector3 to, out float length)
    {
        var pts = new List<Vector3>(); length = Vector3.Distance(Flat(from), Flat(to)); if (nodes == null || outEdges == null) return pts;
        int es = NearestEdge(from, 120, true, 9, out float ts, out _), eg = NearestEdge(to, 240, true, 9, out float tg, out _); if (es < 0) es = NearestEdge(from, 700, false, 9, out ts, out _); if (eg < 0) eg = NearestEdge(to, 900, false, 9, out tg, out _);
        if (es < 0 || eg < 0) { pts.Add(from); pts.Add(to); return pts; }
        var S = edges[es]; var E = edges[eg]; var sp = S.At(ts); var gp = E.At(tg); pts.Add(from); pts.Add(sp);
        if (es == eg && tg >= ts || S.rev == eg && eg >= 0 && (S.len - tg) >= ts || es == eg && S.rev >= 0) { pts.Add(gp); pts.Add(to); Measure(pts, out length); return pts; }
        if (rG == null || rG.Length != nodes.Length) { rG = new float[nodes.Length]; rFrom = new int[nodes.Length]; rStamp = new int[nodes.Length]; rClosed = new int[nodes.Length]; rRun = 0; }
        rRun++; heap.Clear(); const float VMAX = 34f; float H(int n) => Vector3.Distance(Flat(nodes[n]), Flat(gp)) / VMAX; float Cost(REdge e, float d) => d / Mathf.Clamp(e.speed, 6, VMAX) + (e.cls >= 5 ? d * .03f : 0);
        void Open(int n, float g, int via) { if (rStamp[n] == rRun && rG[n] <= g) return; rStamp[n] = rRun; rG[n] = g; rFrom[n] = via; Push(g + H(n), n); }
        Open(S.b, Cost(S, S.len - ts), -1 - es); if (S.rev >= 0) Open(S.a, Cost(S, ts) + 1.5f, -1 - es);
        float best = float.MaxValue; int bestNode = -1, guard = 0;
        while (heap.Count > 0 && guard++ < 400000)
        {
            var (f, n) = Pop(); if (f >= best) break; if (rClosed[n] == rRun) continue; rClosed[n] = rRun; float g = rG[n];
            if (n == E.a && g + Cost(E, tg) < best) { best = g + Cost(E, tg); bestNode = n; } if (E.rev >= 0 && n == E.b && g + Cost(E, E.len - tg) < best) { best = g + Cost(E, E.len - tg); bestNode = n; }
            foreach (int ei in outEdges[n]) { var e = edges[ei]; if (rClosed[e.b] == rRun) continue; Open(e.b, g + Cost(e, e.len) * (e.traffic ? 1 : 2.5f), ei); }
        }
        if (bestNode < 0) { pts.Add(gp); pts.Add(to); Measure(pts, out length); return pts; }
        var back = new List<Vector3>(); int c = bestNode; guard = 0; while (guard++ < 20000) { back.Add(nodes[c]); int via = rFrom[c]; if (via < 0) break; c = edges[via].a; } back.Reverse(); pts.AddRange(back); pts.Add(gp); pts.Add(to);
        Measure(pts, out length); return pts;
    }
    static void Measure(List<Vector3> p, out float len) { len = 0; for (int i = 1; i < p.Count; i++) len += Vector3.Distance(Flat(p[i]), Flat(p[i - 1])); }

    // street names for the big map: a few spots along every named street
    public static List<(string name, Vector3 pos, float ang, int cls)> StreetLabels()
    {
        var res = new List<(string, Vector3, float, int)>(); var seen = new Dictionary<string, List<Vector3>>();
        var order = new List<int>(); for (int i = 0; i < edges.Count; i++) if (edges[i].traffic && !string.IsNullOrEmpty(edges[i].name) && edges[i].len > 25 && InBounds(edges[i].pa, 0)) order.Add(i);
        order.Sort((a, b) => edges[a].cls != edges[b].cls ? edges[a].cls.CompareTo(edges[b].cls) : edges[b].len.CompareTo(edges[a].len));
        foreach (int i in order)
        {
            var e = edges[i]; string n = Pretty(e.name); var m = e.At(e.len * .5f); if (!seen.TryGetValue(n, out var l)) seen[n] = l = new List<Vector3>(); float gap = e.cls <= 2 ? 1100 : e.cls <= 4 ? 900 : 700; bool near = false; foreach (var q in l) if ((q - m).sqrMagnitude < gap * gap) { near = true; break; } if (near) continue;
            l.Add(m); float a = Mathf.Atan2(e.dir.z, e.dir.x) * Mathf.Rad2Deg; if (a > 90) a -= 180; if (a < -90) a += 180; res.Add((n, m, a, e.cls));
        }
        return res;
    }
}
