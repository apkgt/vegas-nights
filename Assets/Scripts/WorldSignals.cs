using System.Collections.Generic;
using UnityEngine;

// Traffic signals. Wherever two of the real main streets cross, every approach gets a mast arm with working lamps on a
// two-phase cycle, a stop bar, and traffic that obeys it.
public static partial class World
{
    public class Junction { public Vector3 c; public float offset; public readonly List<int> app = new List<int>(); }
    public static readonly List<Junction> junctions = new List<Junction>();
    const float CYCLE = 46, GREEN = 18, YELLOW = 3.6f; const int GROUPS = 4;
    static readonly Material[,,] lampM = new Material[GROUPS, 2, 3]; static readonly int[,] lampState = new int[GROUPS, 2];
    static readonly Color[] LAMP_ON = { new Color(.2f, 3.4f, 1.5f), new Color(4.2f, 2.3f, .25f), new Color(4.6f, .16f, .1f) }, LAMP_OFF = { new Color(.03f, .12f, .06f), new Color(.16f, .10f, .02f), new Color(.17f, .02f, .02f) };

    static int StateAt(int group, int phase, float time) { float t = Mathf.Repeat(time + group * CYCLE / GROUPS - phase * CYCLE * .5f, CYCLE); return t < GREEN ? 0 : t < GREEN + YELLOW ? 1 : 2; }
    // 0 green, 1 yellow, 2 red for traffic arriving on this road segment
    public static int Signal(REdge e) => e.sig < 0 ? 0 : StateAt(e.sig % GROUPS, e.phase, Time.time);
    public static Material SignalLamp(int g, int p, int c) => lampM[g, p, c];
    public static float StopDist(REdge e) => maxW[e.b] * .5f + 4.2f;
    public static void TickSignals()
    {
        for (int g = 0; g < GROUPS; g++) for (int p = 0; p < 2; p++)
            {
                int s = StateAt(g, p, Time.time); if (lampState[g, p] == s + 1) continue; lampState[g, p] = s + 1;
                for (int c = 0; c < 3; c++) if (lampM[g, p, c]) Mats.SetEmission(lampM[g, p, c], c == s ? LAMP_ON[c] : Color.black);
            }
    }

    static void BuildSignals()
    {
        Reg("sigpole", Mats.Lit(new Color(.52f, .53f, .54f), .5f, .75f), false, true); Reg("sighead", Mats.Lit(new Color(.03f, .03f, .032f), .35f), false, true);
        for (int g = 0; g < GROUPS; g++) for (int p = 0; p < 2; p++) for (int c = 0; c < 3; c++) { lampM[g, p, c] = Game.I.tKit ? Kit.Lens(LAMP_OFF[c]) : Mats.Emissive(LAMP_OFF[c], Color.black, .85f); Reg($"sl{g}{p}{c}", lampM[g, p, c], false, false); }
        // nodes where two main streets (class 1 to 3) cross at street level
        var inc = new Dictionary<int, List<int>>(); for (int i = 0; i < edges.Count; i++) { var e = edges[i]; if (!e.traffic || e.cls < 1 || e.cls > 3) continue; if (!inc.TryGetValue(e.b, out var l)) inc[e.b] = l = new List<int>(); l.Add(i); }
        var cand = new List<int>();
        foreach (var kv in inc)
        {
            int n = kv.Key; if (nodes[n].y > .3f || !InBounds(nodes[n], -20)) continue; var dirs = new List<Vector3>(); foreach (int i in kv.Value) dirs.Add(edges[i].dir); foreach (int i in outEdges[n]) { var e = edges[i]; if (e.traffic && e.cls >= 1 && e.cls <= 3) dirs.Add(e.dir); }
            bool cross = false; for (int i = 0; i < dirs.Count && !cross; i++) for (int j = i + 1; j < dirs.Count; j++) { float a = Vector3.Angle(dirs[i], dirs[j]); if (a > 50 && a < 130) { cross = true; break; } } if (cross) cand.Add(n);
        }
        // the several nodes of a divided intersection belong together
        var used = new HashSet<int>(); int made = 0;
        foreach (int n0 in cand)
        {
            if (!used.Add(n0)) continue; var cl = new List<int> { n0 }; for (int k = 0; k < cl.Count; k++) foreach (int m in cand) if (!used.Contains(m) && (nodes[m] - nodes[cl[k]]).sqrMagnitude < 38 * 38) { used.Add(m); cl.Add(m); }
            var c = Vector3.zero; foreach (int m in cl) c += nodes[m]; c /= cl.Count; if (cl.Count > 8) continue; var set = new HashSet<int>(cl); var app = new List<int>();
            foreach (int m in cl) foreach (int i in inc[m]) { var e = edges[i]; if (!set.Contains(e.a)) app.Add(i); }
            if (app.Count < 3) continue; int main = app[0]; foreach (int i in app) if (edges[i].cls < edges[main].cls || edges[i].cls == edges[main].cls && edges[i].lanes > edges[main].lanes) main = i;
            int[] cnt = new int[2]; foreach (int i in app) { float a = Vector3.Angle(edges[i].dir, edges[main].dir); if (a > 90) a = 180 - a; edges[i].phase = a < 45 ? 0 : 1; cnt[edges[i].phase]++; } if (cnt[0] == 0 || cnt[1] == 0) continue;
            var j = new Junction { c = c }; int id = junctions.Count; junctions.Add(j); foreach (int i in app) { edges[i].sig = id; j.app.Add(i); Mast(edges[i], cl, id % GROUPS); } made++;
        }
        Debug.Log($"[WORLD] traffic signals at {made} intersections");
    }
    // Nearest low building with a gravel roof (used for camera shots).
    public static bool GravelRoof(Vector3 at, out Vector3 c)
    {
        c = Vector3.zero; float best = 900; for (int i = 0; i < bpoly.Length; i++) { var b = data.buildings[i]; if (bpoly[i] == null || b.k == 1 || b.k == 2 || b.k == 3 || b.r != 0 || bh[i] < 4 || bh[i] > 14 || Hash(b.id) % 5 >= 2 || Mathf.Abs(Area(bpoly[i])) < 500) continue; float d = Vector3.Distance(bcen[i], at); if (d < best) { best = d; c = bcen[i] + Vector3.up * bh[i]; } }
        return best < 900;
    }
    static void Disc(MB mb, Vector3 c, Vector3 n, float r)
    {
        var u = Vector3.Cross(Vector3.up, n).normalized; var v = Vector3.Cross(n, u); const int S = 14; for (int k = 0; k < S; k++) { float a = k * Mathf.PI * 2 / S, b = (k + 1) * Mathf.PI * 2 / S; mb.Tri(c, c + (u * Mathf.Cos(b) + v * Mathf.Sin(b)) * r, c + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r); }
    }
    static void Head(Vector3 p, Vector3 face, int group, int phase)
    {
        var q = Quaternion.LookRotation(face); var hd = Chunk(p, "sighead"); hd.BoxR(p, new Vector3(.36f, 1.12f, .2f), q); hd.BoxR(p - face * .06f, new Vector3(.62f, 1.38f, .03f), q);
        for (int c = 0; c < 3; c++) { var lp = p + Vector3.up * ((c - 1) * .34f); Disc(Chunk(p, $"sl{group}{phase}{c}"), lp + face * .106f, face, .14f); hd.BoxR(lp + Vector3.up * .155f + face * .19f, new Vector3(.30f, .015f, .2f), q); }
    }
    static void Mast(REdge e, List<int> cl, int group)
    {
        float far = 0; foreach (int m in cl) far = Mathf.Max(far, Vector3.Dot(Flat(nodes[m] - e.pb), e.dir) + maxW[m] * .5f); far = Mathf.Clamp(far + 2.6f, 6, 46);
        float outer = e.LaneOffset(e.lanes - 1) + e.laneW * .5f + 2.3f, inner = e.LaneOffset(0); var b = Flat(e.pb); var pole = b + e.dir * far + e.right * outer; var face = -e.dir; { bool ok = false; for (int k = 0; k < 24 && !ok; k++) { var q = b + e.dir * (far + (k % 4) * 2.5f) + e.right * (outer + (k / 4) * 1.5f); if (RoadAt(q, .55f)) continue; pole = q; far += (k % 4) * 2.5f; outer += (k / 4) * 1.5f; ok = true; } if (!ok) return; }      // the pole stands beside the road, not on one
        if (Props.Signals)
        {
            int nh = Mathf.Min(e.lanes, 4); var hs = new float[nh]; for (int k = 0; k < nh; k++) { int lane = nh == e.lanes ? k : Mathf.RoundToInt(k * (e.lanes - 1) / (float)Mathf.Max(1, nh - 1)); hs[k] = outer - e.LaneOffset(lane); } Props.AddSignal(pole + Vector3.up * CURB, e.dir, outer - inner + .9f, hs, group, e.phase);
        }
        else {
        var pm = Chunk(pole, "sigpole"); pm.Cyl(pole, .17f, .13f, 6.6f, 12); pm.Cyl(pole, .3f, .3f, .12f, 12); var tip = b + e.dir * far + e.right * (inner - .4f); float len = outer - inner + .4f; var mid = (pole + tip) / 2 + Vector3.up * 6.15f; pm.BoxR(mid, new Vector3(.16f, .16f, len), Quaternion.LookRotation(e.right));
        int n = Mathf.Min(e.lanes, 3); for (int k = 0; k < n; k++) { int lane = n == e.lanes ? k : Mathf.RoundToInt(k * (e.lanes - 1) / (float)(n - 1)); Head(b + e.dir * far + e.right * e.LaneOffset(lane) + Vector3.up * 5.75f + face * .16f, face, group, e.phase); }
        Head(pole + Vector3.up * 3.6f + face * .26f, face, group, e.phase);
        }
        var go = new GameObject("signal col"); go.transform.SetParent(colRoot, false); go.transform.position = pole + Vector3.up * 3; var cc = go.AddComponent<CapsuleCollider>(); cc.radius = .2f; cc.height = 6.4f;
        // stop bar
        float sd = StopDist(e) - 1.2f; if (e.len > sd + 1) { var s = e.pb - e.dir * sd + Vector3.up * .032f; float r0 = e.LaneOffset(0) - e.laneW * .5f + .15f, r1 = e.LaneOffset(e.lanes - 1) + e.laneW * .5f - .15f; Vector3 L0 = s + e.right * r0, R0 = s + e.right * r1, f = e.dir * .5f; Chunk(s, "white").Quad(L0, L0 + f, R0 + f, R0); }
    }
}
