using System.Collections.Generic;
using UnityEngine;

// On and beside the road surface (WorldRoads.cs): painted lines, crosswalks, sidewalks, kerbs, lamps and palms. Everything stops where
// another road begins.
public static partial class World
{
    static void BuildRoads()
    {
        float t0 = Time.realtimeSinceStartup; int nN = nodes.Length; outEdges = new List<int>[nN]; for (int i = 0; i < nN; i++) outEdges[i] = new List<int>(); maxW = new float[nN]; foreach (var r in data.roads) if (r.p != null) foreach (var n in r.p) maxW[n] = Mathf.Max(maxW[n], r.w);
        polys.Clear(); polyGrid.Clear(); roadIdx = null; MakeArms(); strips = new RStrip[data.roads.Length]; for (int ri = 0; ri < strips.Length; ri++) strips[ri] = MakeStrip(ri); float t1 = Time.realtimeSinceStartup; MakePolys(); CutPolys(); float t2 = Time.realtimeSinceStartup; EmitPolys(); Pillars(); Abutments(); float t3 = Time.realtimeSinceStartup;
        for (int ri = 0; ri < strips.Length; ri++)
        {
            var t = strips[ri]; if (t == null) continue; var r = t.r; if (r.c != 7) RoadEdges(ri, t); Paint(t); if (r.c >= 1 && r.c <= 4 && r.b == 0) Sidewalks(t); Furniture(t); var P = new Vector3[r.p.Length]; for (int i = 0; i < P.Length; i++) P[i] = nodes[r.p[i]]; MapRibbon(r, P); if (r.n != null && r.n.Contains("Las Vegas Boulevard")) foreach (var q in P) stripLine.Add(new Vector2(q.x, q.z));
        }
        stripLine.Sort((a, b) => a.y.CompareTo(b.y)); Corners(); Debug.Log($"[WORLD] road surface: {polys.Count} pieces; strips {t1 - t0:0.00} s, cutting {t2 - t1:0.00} s, surface {t3 - t2:0.00} s, lines and sidewalks {Time.realtimeSinceStartup - t3:0.00} s");
    }

    // ------------------------------------------------------------------ painted lines
    // another, more important road lies over this point (or, any: any other road)
    static bool OtherRoad(Vector2 p, float y, int ri, int rank, bool any, int maxCls = 9)
    {
        if (!polyGrid.TryGetValue(Key(Mathf.FloorToInt(p.x / PCELL), Mathf.FloorToInt(p.y / PCELL)), out var l)) return false; foreach (int i in l) { var q = polys[i]; if (q.road == ri || q.road < 0 || q.cls > maxCls || !any && q.rank > rank || p.x < q.x0 || p.x > q.x1 || p.y < q.z0 || p.y > q.z1 || !In(q.v, p, 0)) continue; if (Mathf.Abs(YAt(q, p) - y) < 1.2f) return true; } return false;
    }
    static bool AnyOther(Vector3 a, Vector3 b, float m, int ri, int maxCls)
    {
        float x0 = Mathf.Min(a.x, b.x) - m, x1 = Mathf.Max(a.x, b.x) + m, z0 = Mathf.Min(a.z, b.z) - m, z1 = Mathf.Max(a.z, b.z) + m; for (int x = Mathf.FloorToInt(x0 / PCELL); x <= Mathf.FloorToInt(x1 / PCELL); x++) for (int z = Mathf.FloorToInt(z0 / PCELL); z <= Mathf.FloorToInt(z1 / PCELL); z++) if (polyGrid.TryGetValue(Key(x, z), out var l)) foreach (int i in l) { var q = polys[i]; if (q.road == ri || q.cls > maxCls || q.x1 < x0 || q.x0 > x1 || q.z1 < z0 || q.z0 > z1) continue; return true; }
        return false;
    }
    static bool[] BusySegs(RStrip t)
    {
        var b = new bool[t.n]; for (int j = 0; j < t.n - 1; j++)
        {
            float m = Mathf.Max(Mathf.Max(t.hl[j], t.hr[j]), Mathf.Max(t.hl[j + 1], t.hr[j + 1])) + 1.6f, x0 = Mathf.Min(t.Q[j].x, t.Q[j + 1].x) - m, x1 = Mathf.Max(t.Q[j].x, t.Q[j + 1].x) + m, z0 = Mathf.Min(t.Q[j].z, t.Q[j + 1].z) - m, z1 = Mathf.Max(t.Q[j].z, t.Q[j + 1].z) + m; float lo = Mathf.Min(t.Q[j].y, t.Q[j + 1].y) - 2, hi = Mathf.Max(t.Q[j].y, t.Q[j + 1].y) + 2;
            foreach (int i in PolysNear(x0, z0, x1, z1)) { var q = polys[i]; if (q.road == t.ri || q.road < 0 || Mathf.Max(q.y0, q.y1) < lo || Mathf.Min(q.y0, q.y1) > hi) continue; b[j] = true; break; }
        }
        return b;
    }
    struct Line { public int kind, k; public string mat; public bool dash, edge; }      // kind 0: from the middle, 1: lane border of a one-way road, 2: right edge, 3: left edge
    static void Paint(RStrip t)
    {
        var r = t.r; if (r.c >= 6) return; int n = t.n; var cuts = new List<(float s, float trim)>(); for (int i = 0; i < r.p.Length; i++) if (CrossAt(t.ri, i, true, out float tr, out _)) cuts.Add((t.s[t.at[i]], tr));
        var lines = new List<Line>(); int lpd = Mathf.Max(1, r.l / 2);
        if (r.o == 0)
        {
            if (r.l >= 2) { if (r.c <= 3) { lines.Add(new Line { kind = 0, k = -13, mat = "yellow" }); lines.Add(new Line { kind = 0, k = 13, mat = "yellow" }); } else lines.Add(new Line { kind = 0, k = 0, mat = "yellow", dash = true }); }
            if (r.c <= 3) for (int k = 1; k < lpd; k++) { lines.Add(new Line { kind = 4, k = k, mat = "white", dash = true }); lines.Add(new Line { kind = 4, k = -k, mat = "white", dash = true }); }
            if (r.c <= 2) { lines.Add(new Line { kind = 2, mat = "white", edge = true }); lines.Add(new Line { kind = 3, mat = "white", edge = true }); }
        }
        else
        {
            bool rev = r.o < 0; for (int k = 1; k < r.l; k++) lines.Add(new Line { kind = 1, k = k, mat = "white", dash = true }); if (r.c <= 2 || r.c == 5) { lines.Add(new Line { kind = rev ? 2 : 3, mat = "yellow", edge = true }); lines.Add(new Line { kind = rev ? 3 : 2, mat = "white", edge = true }); }
        }
        if (lines.Count == 0) return; var busy = BusySegs(t); int rank = RankOf(r, t.ri); var pts = new Vector3[n]; Vector3 up = Vector3.up * .045f;
        foreach (var ln in lines)
        {
            for (int j = 0; j < n; j++) { float w = t.hl[j] + t.hr[j], off = ln.kind == 0 ? ln.k * .01f : ln.kind == 1 ? -t.hl[j] + .3f + ln.k * (w - .6f) / r.l : ln.kind == 2 ? t.hr[j] - .35f : ln.kind == 3 ? -t.hl[j] + .35f : ln.k * (Mathf.Min(t.hl[j], t.hr[j]) - .3f) / lpd; pts[j] = t.Q[j] + t.S[j] * off + up; }
            float outw = ln.kind == 2 ? 1 : -1;
            for (int j = 0; j < n - 1; j++)
            {
                Vector3 a = pts[j], b = pts[j + 1]; float L = t.s[j + 1] - t.s[j]; if (L < .05f || !InBounds(a, 300) && !InBounds(b, 300)) continue; var d = Dir(a, b); if (d == Vector3.zero) continue; var rt = new Vector3(d.z, 0, -d.x); var mb = Chunk((a + b) / 2, ln.mat);
                void Strip(float s0, float s1) { Vector3 p0 = Vector3.Lerp(a, b, s0 / L), p1 = Vector3.Lerp(a, b, s1 / L); mb.Quad(p0 - rt * .065f, p1 - rt * .065f, p1 + rt * .065f, p0 + rt * .065f); }
                // 0 nothing, 1 line, 2 short dashes (a lane joins or leaves here)
                int At(float s) { var p = Vector3.Lerp(a, b, s / L); if (OtherRoad(V2(p), p.y - .045f, t.ri, rank, false)) return 0; if (!ln.edge) return 1; var q = p + rt * (outw * 1.0f); if (!OtherRoad(V2(q), q.y - .045f, t.ri, rank, true, r.c == 0 || r.c == 5 ? 5 : 6)) return 1; return r.c == 0 || r.c == 5 ? 2 : 0; }
                void Plain(float s0, float s1) { if (s1 - s0 < .12f) return; if (!busy[j]) { Strip(s0, s1); return; } int m = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 1.2f)); float run = -1; for (int k = 0; k <= m; k++) { int v = k < m ? At(s0 + (s1 - s0) * (k + .5f) / m) : 0; float s = s0 + (s1 - s0) * k / m; if (v == 2) { float g = Mathf.Repeat(t.s[j] + s, 3.6f); if (g < 1.2f) v = 1; else v = 0; } if (v == 1) { if (run < 0) run = s; } else if (run >= 0) { Strip(run, s); run = -1; } } }
                if (ln.dash) { for (float s = Mathf.Ceil(t.s[j] / 9f) * 9f - t.s[j] - 9; s < L; s += 9) { float s0 = Mathf.Max(0, s), s1 = Mathf.Min(s + 3, L); if (s1 - s0 > .15f && Clear(cuts, t.s[j] + (s0 + s1) / 2)) Plain(s0, s1); } }
                else
                {
                    float s = 0; while (s < L)
                    {
                        float e = L; bool ok = Clear(cuts, t.s[j] + s); foreach (var c in cuts) { float lo = c.s - c.trim - t.s[j], hi = c.s + c.trim - t.s[j]; if (ok && lo > s && lo < e) e = lo; if (!ok && s >= lo && s < hi) e = Mathf.Min(e, hi); }
                        e = Mathf.Max(e, s + .05f); if (ok) Plain(s, Mathf.Min(e, L)); s = e;
                    }
                }
            }
        }
        // crosswalks: over side streets where they meet a main street, and over both where main streets cross
        if (r.c < 1 || r.c > 4 || r.b == 1) return;
        for (int i = 0; i < r.p.Length; i++)
        {
            if (nodes[r.p[i]].y > .1f || !CrossAt(t.ri, i, true, out float trim, out int main) || main > 3 || r.c < main && main == 3 && r.c <= 1) continue; if (r.c <= 3 && main > 3) continue;
            foreach (float sg in new[] { -1f, 1f })
            {
                // not in the middle of a crossing of divided streets
                bool inside = false; for (int k = i + (int)sg; k >= 0 && k < r.p.Length && Mathf.Abs(t.s[t.at[k]] - t.s[t.at[i]]) < 42; k += (int)sg) if (CrossAt(t.ri, k, true, out _, out int mk) && mk <= 3) { inside = true; break; } if (inside) continue;
                float s = t.s[t.at[i]] + sg * (trim - 1.3f); if (s < .5f || s > t.s[n - 1] - .5f) continue; int j = 1; while (j < n - 1 && t.s[j] < s) j++; float L = t.s[j] - t.s[j - 1]; if (L < .1f) continue; float f = (s - t.s[j - 1]) / L; var p = Vector3.Lerp(t.Q[j - 1], t.Q[j], f); if (p.y > .1f) continue; var d = Dir(t.Q[j - 1], t.Q[j]); var rt = new Vector3(d.z, 0, -d.x); float hl = Mathf.Lerp(t.hl[j - 1], t.hl[j], f), hr = Mathf.Lerp(t.hr[j - 1], t.hr[j], f); var mb = Chunk(p, "white");
                for (float o = -hl + .7f; o <= hr - .6f; o += 1.25f) { var q = p + rt * o; if (OtherRoad(V2(q), q.y, t.ri, rank, true, 5)) continue; q += up; mb.Quad(q - d * 1.5f - rt * .3f, q + d * 1.5f - rt * .3f, q + d * 1.5f + rt * .3f, q - d * 1.5f + rt * .3f); }
            }
        }
    }

    // ------------------------------------------------------------------ sidewalks
    static void Sidewalks(RStrip t)
    {
        int start = 0; for (int i = 1; i < t.r.p.Length; i++) { if (!CrossAt(t.ri, i, true, out _, out _) && i < t.r.p.Length - 1) continue; Piece(t, start, i); start = i; }
    }
    static List<Vector3> Beside(RStrip t, int a, int b, float sd, float off) { var l = new List<Vector3>(); for (int j = a; j <= b; j++) { var p = Flat(t.Q[j] + t.S[j] * (sd * ((sd < 0 ? t.hl[j] : t.hr[j]) + off))); if (l.Count == 0 || (l[l.Count - 1] - p).sqrMagnitude > .01f) l.Add(p); } return l; }
    static void Piece(RStrip t, int i0, int i1)
    {
        int a = t.at[i0], b = t.at[i1]; for (int j = a; j <= b; j++) if (t.Q[j].y > .3f) return; if (!InBounds(t.Q[a], 0) && !InBounds(t.Q[b], 0)) return; float t0 = 0, t1 = 0; if (CrossAt(t.ri, i0, true, out float tr, out _)) t0 = tr; if (CrossAt(t.ri, i1, true, out tr, out _)) t1 = tr; bool strip = t.r.n != null && t.r.n.Contains("Las Vegas Boulevard");
        var made = new List<(int id, float side)>(); foreach (float sd in new[] { -1f, 1f })
        {
            var line = Trim(Beside(t, a, b, sd, 2.1f), t0, t1); if (line == null) continue; foreach (var part in OffRoads(line)) { int id = AddWalk(part, strip); made.Add((id, sd)); WalkRibbon(part); }
            var full = Beside(t, a, b, sd, 3.2f); for (int k = 0; k + 1 < full.Count; k++) Band(full[k], full[k + 1], Side(full, k).normalized * 3.4f, Side(full, k + 1).normalized * 3.4f, .008f, "pave", 6);
            var kerb = Trim(Beside(t, a, b, sd, .12f), t0, t1); if (kerb != null) Kerb(kerb, t.ri);
        }
        // the sidewalk on the other side, if it is as long: people cross to it at the ends
        foreach (var (id, sd) in made) foreach (var (o, so) in made) { if (so == sd || walks[id].pair >= 0) continue; var x = walks[id]; var y = walks[o]; float far = t.r.w + 8; if (Vector3.Distance(x.pts[0], y.pts[0]) < far && Vector3.Distance(x.pts[x.pts.Length - 1], y.pts[y.pts.Length - 1]) < far) walks[id].pair = o; }
    }
    // the parts of a path that do not lead along or over another street (driveways are crossed)
    static List<List<Vector3>> OffRoads(List<Vector3> l)
    {
        var o = new List<List<Vector3>>(); List<Vector3> cur = null; void End() { if (cur != null && cur.Count >= 2) { float L = 0; for (int i = 1; i < cur.Count; i++) L += Vector3.Distance(cur[i], cur[i - 1]); if (L > 5) o.Add(cur); } cur = null; }
        for (int i = 0; i + 1 < l.Count; i++) { float L = Vector3.Distance(l[i], l[i + 1]); if (!AnyOther(l[i], l[i + 1], 1.2f, -1, 5)) { if (cur == null) cur = new List<Vector3> { l[i] }; cur.Add(l[i + 1]); continue; } int m = Mathf.Max(1, Mathf.CeilToInt(L / 1.5f)); bool was = false; for (int k = 0; k <= m; k++) { var p = Vector3.Lerp(l[i], l[i + 1], k / (float)m); bool on = RoadAt(p, .9f, 5); if (on) End(); else { if (cur == null) cur = new List<Vector3> { p }; else if (k == m) cur.Add(p); else if (was && k < m && RoadAt(Vector3.Lerp(l[i], l[i + 1], (k + 1) / (float)m), .9f, 5)) cur.Add(p); } was = !on; } }
        End(); return o;
    }
    static readonly List<Vector2[]> bandBits = new List<Vector2[]>();
    // a flat strip on the ground, without the parts that roads cover
    static void Band(Vector3 a, Vector3 b, Vector3 sa, Vector3 sb, float y, string key, float uvs)
    {
        var v = new[] { V2(a - sa), V2(a + sa), V2(b + sb), V2(b - sb) }; if (AreaOf(v) < 0) System.Array.Reverse(v); if (AreaOf(v) < .05f || !Convex(v)) return; bandBits.Clear(); bandBits.Add(v); float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f; foreach (var p in v) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
        var near = PolysNear(x0, z0, x1, z1); for (int i = 0; i < near.Count; i++) { var q = polys[near[i]]; if (q.cls == 7 || q.deck || Mathf.Min(q.y0, q.y1) > 2) continue; Minus(bandBits, q.v); if (bandBits.Count == 0) return; }
        var mb = Chunk((a + b) / 2, key); foreach (var p in bandBits) for (int i = 1; i + 1 < p.Length; i++) { Vector3 u = new Vector3(p[0].x, y, p[0].y), w = new Vector3(p[i].x, y, p[i].y), x = new Vector3(p[i + 1].x, y, p[i + 1].y); mb.TriUV(u, x, w, UV(u, uvs), UV(x, uvs), UV(w, uvs)); }
    }
    static void WalkRibbon(List<Vector3> pts) { for (int i = 0; i < pts.Count - 1; i++) Band(pts[i], pts[i + 1], Side(pts, i).normalized * 1.7f, Side(pts, i + 1).normalized * 1.7f, CURB, "walk", 4); }
    // Kerb stone: 16 cm wide, 11 cm high, along the road edge, lowered to nothing where a road comes out.
    static void Kerb(List<Vector3> pts, int ri)
    {
        const float H = .115f, W2 = .08f; var mb = Chunk(pts[0], "pave"); Vector3 U(Vector3 v, float y) => new Vector3(v.x, y, v.z);
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            float len = Vector3.Distance(pts[i], pts[i + 1]); if (len < .05f) continue; var s0 = Side(pts, i).normalized * W2; var s1 = Side(pts, i + 1).normalized * W2; bool alone = !AnyOther(pts[i], pts[i + 1], .4f, ri, 6); int m = alone ? 1 : Mathf.Max(1, Mathf.CeilToInt(len / 1.2f)), run = -1;
            for (int k = 0; k <= m; k++)
            {
                bool ok = k < m && (alone || !RoadAt(Vector3.Lerp(pts[i], pts[i + 1], (k + .5f) / m), .25f, 6, ri)); if (ok) { if (run < 0) run = k; continue; } if (run < 0) continue; float f0 = run / (float)m, f1 = k / (float)m; run = -1; Vector3 a = Vector3.Lerp(pts[i], pts[i + 1], f0), b = Vector3.Lerp(pts[i], pts[i + 1], f1), sa = Vector3.Lerp(s0, s1, f0), sb = Vector3.Lerp(s0, s1, f1); Vector3 l0 = a - sa, l1 = b - sb, r0 = a + sa, r1 = b + sb; float L = Vector3.Distance(a, b) / 6f; Vector2 u0 = new Vector2(0, 0), u1 = new Vector2(L, 0), v0 = new Vector2(0, .03f), v1 = new Vector2(L, .03f);
                mb.Quad(U(l0, H), U(l1, H), U(r1, H), U(r0, H), u0, u1, v1, v0); mb.Quad(U(r0, 0), U(r0, H), U(r1, H), U(r1, 0), u0, v0, v1, u1); mb.Quad(U(l1, 0), U(l1, H), U(l0, H), U(l0, 0), u1, v1, v0, u0);
            }
        }
    }
    // paved corners where streets that have sidewalks meet
    static void Corners()
    {
        for (int n = 0; n < nodes.Length; n++)
        {
            if (Arms(n) < 3 || nodes[n].y > .3f || !InBounds(nodes[n], 0)) continue; int st = 0; float w = 0; bool cross = false; for (int a = armAt[n]; a < armAt[n + 1]; a++) { var r = data.roads[armRoad[a]]; if (r.c < 1 || r.c > 4 || r.b == 1) continue; st++; w = Mathf.Max(w, r.w); for (int b = a + 1; b < armAt[n + 1]; b++) { var o = data.roads[armRoad[b]]; if (o.c >= 1 && o.c <= 4) { float g = Vector3.Angle(ArmDir(a), ArmDir(b)); if (g > 35 && g < 145) cross = true; } } } if (st < 3 || !cross) continue;
            var c = Flat(nodes[n]); float R = w / 2 + 7f; for (int k = 0; k < 8; k++) { float a0 = k * Mathf.PI / 4, a1 = (k + 1) * Mathf.PI / 4, am = (a0 + a1) / 2; Vector3 P(float a, float r) => c + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r; BandPoly(new[] { V2(c), V2(P(a0, R)), V2(P(am, R)), V2(P(a1, R)) }, .007f, "pave", 6); }
        }
    }
    static void BandPoly(Vector2[] v, float y, string key, float uvs)
    {
        if (AreaOf(v) < 0) System.Array.Reverse(v); bandBits.Clear(); bandBits.Add(v); float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f; foreach (var p in v) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); } var near = PolysNear(x0, z0, x1, z1); for (int i = 0; i < near.Count; i++) { var q = polys[near[i]]; if (q.cls == 7 || q.deck || Mathf.Min(q.y0, q.y1) > 2) continue; Minus(bandBits, q.v); if (bandBits.Count == 0) return; }
        var mb = Chunk(new Vector3(v[0].x, 0, v[0].y), key); foreach (var p in bandBits) for (int i = 1; i + 1 < p.Length; i++) { Vector3 u = new Vector3(p[0].x, y, p[0].y), w = new Vector3(p[i].x, y, p[i].y), x = new Vector3(p[i + 1].x, y, p[i + 1].y); mb.TriUV(u, x, w, UV(u, uvs), UV(x, uvs), UV(w, uvs)); }
    }

    // ------------------------------------------------------------------ lamps and palms
    static void Furniture(RStrip t)
    {
        var r = t.r; var P = new Vector3[r.p.Length]; for (int i = 0; i < P.Length; i++) P[i] = nodes[r.p[i]]; streets.Add((r, P)); bool strip = r.n != null && r.n.Contains("Las Vegas Boulevard"); bool lamps = r.c <= 3; float lampStep = r.c == 0 ? 62 : 44, palmStep = strip ? 17 : r.c <= 2 && r.c > 0 ? 38 : 0; if (!lamps && palmStep == 0) return; var cum = Cum(P); var cuts = Cuts(r, cum); float hw = r.w / 2; float nextLamp = RR(5, lampStep), nextPalm = RR(3, Mathf.Max(palmStep, 1)); int side = 1;
        for (int i = 0; i < P.Length - 1; i++)
        {
            float L = cum[i + 1] - cum[i]; if (L < .2f) continue; Vector3 d = Flat(P[i + 1] - P[i]) / L, rt = new Vector3(d.z, 0, -d.x);
            for (float s = 0; s < L; s += 2)
            {
                float g = cum[i] + s; var p = Vector3.Lerp(P[i], P[i + 1], s / L); if (p.y > .3f || !InBounds(p, 0) || !Clear(cuts, g)) continue;
                if (lamps && g >= nextLamp)
                {
                    float sd = r.o != 0 ? 1 : (side = -side); var pos = Flat(p) + rt * sd * (hw + .9f); if (RoadAt(pos, .5f)) { if (r.o != 0) { sd = -1; pos = Flat(p) + rt * sd * (hw + .9f); } if (RoadAt(pos, .5f)) { nextLamp = g + 5; goto palms; } } nextLamp = g + lampStep; var arm = -rt * sd; furniture.Add((Matrix4x4.TRS(pos, Quaternion.Euler(0, Mathf.Atan2(-arm.z, arm.x) * Mathf.Rad2Deg, 0), Vector3.one), true));
                }
                palms:
                if (palmStep > 0 && g >= nextPalm)
                {
                    nextPalm = g + palmStep * RR(.85f, 1.15f); foreach (var sd in new[] { -1f, 1f }) { if (!strip && R() < .5f) continue; var pos = Flat(p) + rt * sd * (hw + .7f) + d * RR(-1, 1); float sc = RR(.85f, 1.3f); if (RoadAt(pos, .55f)) continue; furniture.Add((Matrix4x4.TRS(pos, Quaternion.Euler(0, RR(0, 360), 0), Vector3.one * sc), false)); }
                }
            }
        }
    }
}
