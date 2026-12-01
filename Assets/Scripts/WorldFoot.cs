using System.Collections.Generic;
using UnityEngine;

// Walking routes: along the real sidewalks and over the crosswalks (A* over the ends of the sidewalk pieces).
public static partial class World
{
    static readonly Dictionary<int, List<(int n, float c)>> footLinks = new Dictionary<int, List<(int, float)>>();
    static Vector3 FootEnd(int n) { var w = walks[n >> 1]; return (n & 1) == 0 ? w.pts[0] : w.pts[w.pts.Length - 1]; }
    // from the end of one piece of sidewalk: its own other end, and every other end within a street's width
    static List<(int n, float c)> FootNext(int n)
    {
        if (footLinks.TryGetValue(n, out var l)) return l; l = new List<(int, float)> { (n ^ 1, walks[n >> 1].len) }; var p = FootEnd(n); var cand = new List<int>(GridNear(walkGrid, 50, p, 42));
        foreach (int w in cand) { if (w == n >> 1) continue; for (int e = 0; e < 2; e++) { int m = w * 2 + e; float d = Vector3.Distance(p, FootEnd(m)); if (d < 42) l.Add((m, d * 1.35f + 1.5f)); } }
        footLinks[n] = l; return l;
    }
    static Vector3 Kerb3(Vector3 v) { v.y = CURB; return v; }
    static void FootAlong(List<Vector3> pts, int w, float a, float b)
    {
        var W = walks[w]; pts.Add(Kerb3(W.Eval(a, out _))); if (b > a) { for (int i = 0; i < W.pts.Length; i++) if (W.cum[i] > a + .5f && W.cum[i] < b - .5f) pts.Add(Kerb3(W.pts[i])); } else for (int i = W.pts.Length - 1; i >= 0; i--) if (W.cum[i] < a - .5f && W.cum[i] > b + .5f) pts.Add(Kerb3(W.pts[i])); pts.Add(Kerb3(W.Eval(b, out _)));
    }
    static readonly Dictionary<int, float> fG = new Dictionary<int, float>(); static readonly Dictionary<int, int> fFrom = new Dictionary<int, int>(); static readonly HashSet<int> fDone = new HashSet<int>();
    public static List<Vector3> FootRoute(Vector3 from, Vector3 to)
    {
        var pts = new List<Vector3>(); if (Flat(to - from).magnitude < 9 || !SnapToWalk(from, 160, out int w0, out float s0) || !SnapToWalk(to, 160, out int w1, out float s1)) { pts.Add(to); return pts; }
        if (w0 == w1) { FootAlong(pts, w0, s0, s1); pts.Add(to); return pts; }
        fG.Clear(); fFrom.Clear(); fDone.Clear(); heap.Clear(); var goal = walks[w1].Eval(s1, out _); float H(int n) => Vector3.Distance(FootEnd(n), goal);
        void Open(int n, float g, int via) { if (fG.TryGetValue(n, out float o) && o <= g) return; fG[n] = g; fFrom[n] = via; Push(g + H(n), n); }
        Open(w0 * 2, s0, -1); Open(w0 * 2 + 1, walks[w0].len - s0, -1); float best = float.MaxValue; int last = -1, guard = 0;
        while (heap.Count > 0 && guard++ < 2600)
        {
            var (f, n) = Pop(); if (f >= best) break; if (!fDone.Add(n)) continue; float g = fG[n]; if (n >> 1 == w1) { float e = g + ((n & 1) == 0 ? s1 : walks[w1].len - s1); if (e < best) { best = e; last = n; } }
            foreach (var (m, c) in FootNext(n)) if (!fDone.Contains(m)) Open(m, g + c, n);
        }
        if (last < 0) { pts.Add(Kerb3(walks[w0].Eval(s0, out _))); pts.Add(Kerb3(goal)); pts.Add(to); return pts; }
        var chain = new List<int>(); for (int n = last, k = 0; n >= 0 && k < 800; n = fFrom[n], k++) chain.Add(n); chain.Reverse();
        FootAlong(pts, w0, s0, (chain[0] & 1) == 0 ? 0 : walks[w0].len);
        for (int i = 1; i < chain.Count; i++) if (chain[i] >> 1 == chain[i - 1] >> 1) FootAlong(pts, chain[i] >> 1, (chain[i - 1] & 1) == 0 ? 0 : walks[chain[i] >> 1].len, (chain[i] & 1) == 0 ? 0 : walks[chain[i] >> 1].len); else pts.Add(Kerb3(FootEnd(chain[i])));
        FootAlong(pts, w1, (last & 1) == 0 ? 0 : walks[w1].len, s1); pts.Add(to); return pts;
    }
    public static bool OnSidewalk(Vector3 p, float d) => SnapToWalk(p, d, out int w, out float s) && Flat(walks[w].Eval(s, out _) - p).magnitude < d;
    // is this spot inside a building? (Tall ones are hollow: a ray from above may start inside and find a floor.) Canopies and what
    // stands on pillars do not count.
    public static bool Built(Vector3 p) { var v = new Vector2(p.x, p.z); foreach (int bi in GridNear(bldGrid, 80, p, 1)) { var b = data.buildings[bi]; if (bpoly[bi] != null && b.m < 2.4f && b.k != 3 && b.k != 5 && InPoly(v, bpoly[bi])) return true; } return false; }
    // solid ground at about this height (up to `rise` above or below) with room for a person
    public static bool Floor(Vector3 p, float y, float rise, out Vector3 g)
    {
        g = p; if (!Physics.Raycast(new Vector3(p.x, y + rise, p.z), Vector3.down, out var h, rise * 2 + .4f, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .75f) return false; g = h.point; return !Lake(g) && !Physics.CheckCapsule(g + Vector3.up * .55f, g + Vector3.up * 1.6f, .32f, Ped.SOLID, QueryTriggerInteraction.Ignore);
    }
    // nothing in the way from a to just before b. Walls can be looked through from behind, so it has to be open from both ends
    public static bool OpenWay(Vector3 a, Vector3 b, float slack = .3f) { var v = b - a; v.y = 0; float L = v.magnitude; if (L < slack + .6f) return true; var c = b - v * (slack / L); return Ped.Open(a, c) && Ped.Open(c, a); }
    // How far somebody has to walk from here to there, straight or along the sidewalks. -1: too far, or a wall or water lies on the way.
    public static float FootWay(Vector3 from, Vector3 to, float most, float slack = .3f)
    {
        float d = Flat(to - from).magnitude; if (d > most) return -1; if (d < 41 && OpenWay(from, to, slack)) return d; var r = FootRoute(from, to); if (r.Count < 3) return -1; float L = 0; var p = from;
        for (int i = 0; i < r.Count; i++)
        {
            var v = Flat(r[i] - p); float l = v.magnitude; L += l; if (L > most) return -1; if (i == 0 || i == r.Count - 1) { if (l > 1.6f && !OpenWay(p, r[i], i == 0 ? .3f : slack)) return -1; } else for (float k = 4; k < l; k += 6) { var q = p + v * (k / l); if (Built(q) || Lake(q)) return -1; } p = r[i];
        }
        return L;
    }
    // a stretch of the shore of the nearest lake: points on dry land a few metres from the water
    public static List<Vector3> LakeShore(Vector3 at, float off, int n, float step)
    {
        var res = new List<Vector3>(); if (lakes == null) BuildLakes(); LakeArea best = null; int bi = 0; float bd = 1e9f; var q = new Vector2(at.x, at.z);
        foreach (var l in lakes) { if (Mathf.Abs(Area(l.p)) < 3000) continue; for (int i = 0; i < l.p.Length; i++) { float d = (l.p[i] - q).sqrMagnitude; if (d < bd) { bd = d; bi = i; best = l; } } }
        if (best == null) return res; var poly = best.p; float sg = Area(poly) > 0 ? 1 : -1; int k = bi; var p = poly[bi]; float left = 0;
        for (int guard = 0; guard < 4000 && res.Count < n; guard++)
        {
            var a = poly[k]; var b = poly[(k + 1) % poly.Length]; float L = Vector2.Distance(a, b); if (L < .01f) { k = (k + 1) % poly.Length; continue; } var e = (b - a) / L; var o = new Vector2(e.y, -e.x) * sg;
            for (; left < L && res.Count < n; left += step) { var v = a + e * left + o * off; var w = new Vector3(v.x, CURB, v.y); if (!Lake(w) && !InsideBuilding(v)) res.Add(w); }
            left -= L; k = (k + 1) % poly.Length; if (k == bi) break;
        }
        return res;
    }
    static bool InsideBuilding(Vector2 v) { foreach (int bi in GridNear(bldGrid, 80, new Vector3(v.x, 0, v.y), 1)) { var poly = bpoly[bi]; if (poly != null && InPoly(v, poly)) return true; } return false; }
}
