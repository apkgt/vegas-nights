using System.Collections.Generic;
using UnityEngine;

// Where the street furniture and planting goes: along the real streets, in front of shops, round pools and behind buildings.
public static partial class World
{
    static readonly List<(MapRoad r, Vector3[] P)> streets = new List<(MapRoad, Vector3[])>();
    static readonly List<int> tmpN = new List<int>();
    // Nothing built within r metres, and not on a carriageway.
    static bool FreeSpot(Vector3 p, float r, float roadGap = .25f)
    {
        var q = new Vector2(p.x, p.z); tmpN.Clear(); tmpN.AddRange(GridNear(bldGrid, 80, p, 1));
        foreach (int bi in tmpN) { var poly = bpoly[bi]; if (poly == null || data.buildings[bi].m > 3f || (bcen[bi] - p).sqrMagnitude > 250 * 250) continue; if (InPoly(q, poly)) return false; for (int i = 0; i < poly.Length; i++) if ((ClosestOnSeg(q, poly[i], poly[(i + 1) % poly.Length]) - q).sqrMagnitude < r * r) return false; }
        tmpN.Clear(); tmpN.AddRange(GridNear(edgeGrid, 40, p, 16)); foreach (int ei in tmpN) { var e = edges[ei]; if (e.pa.y > 2.5f) continue; float t = Mathf.Clamp(Vector3.Dot(Flat(p - e.pa), e.dir), 0, e.len); float d = Vector3.Distance(Flat(e.pa + e.dir * t), Flat(p)); if (d < e.halfW + r * .5f + roadGap) return false; }
        return true;
    }
    // direction from the nearest carriageway towards a point beside it
    public static Vector3 FromRoad(Vector3 p) { int e = NearestEdge(p, 40, false, 9, out float t, out _); if (e < 0) return Vector3.forward; var d = Flat(p - (edges[e].pa + edges[e].dir * t)); return d.sqrMagnitude > .01f ? d.normalized : edges[e].right; }
    static Vector3 G(Vector3 p, float y = 0) => new Vector3(p.x, y, p.z);
    // never on a road
    static void PAdd(string name, Vector3 p, float yaw, float scale = 1) { if (!RoadAt(p, .15f)) Props.Add(name, p, yaw, scale); }
    static void StreetProps()
    {
        float t0 = Time.realtimeSinceStartup; var rr = new System.Random(77); float F() => (float)rr.NextDouble(); float FR(float a, float b) => a + (b - a) * F(); string One(params string[] s) => s[rr.Next(s.Length)];
        foreach (var (r, P) in streets)
        {
            bool strip = r.n != null && r.n.Contains("Las Vegas Boulevard"); if (r.c == 0 || r.c == 5 || r.c > 5) continue; var cum = Cum(P); var cuts = Cuts(r, cum); float hw = r.w / 2; int cls = r.c;
            foreach (float sd in new[] { -1f, 1f })
            {
                float nBench = FR(10, 40), nBin = FR(5, 60), nHyd = FR(20, 90), nPlant = FR(3, 30), nBol = FR(8, 50), nNews = FR(20, 100), nBus = FR(60, 420), nTree = FR(2, 30), nShrub = FR(0, 5), nUtil = FR(30, 150); int bol = 0;
                for (int i = 0; i < P.Length - 1; i++)
                {
                    float L = cum[i + 1] - cum[i]; if (L < .2f) continue; Vector3 d = Flat(P[i + 1] - P[i]) / L, rt = new Vector3(d.z, 0, -d.x) * sd; float face = Mathf.Atan2(rt.x, rt.z) * Mathf.Rad2Deg;      // -Z towards the road
                    for (float s = 0; s < L; s += 1.6f)
                    {
                        float g = cum[i] + s; var c = Vector3.Lerp(P[i], P[i + 1], s / L); if (c.y > .3f || !InBounds(c, 0)) continue; c = Flat(c); bool clear = Clear(cuts, g); if (!clear) continue;
                        if (strip)
                        {
                            if (bol > 0) { bol--; var bp = c + rt * (hw + .55f) + Vector3.up * CURB; if (!Props.Taken(bp, .95f)) PAdd("bollard", bp, face); } else if (g >= nBol) { nBol = g + FR(34, 70); bol = 6; }
                            if (g >= nBench) { nBench = g + FR(36, 58); var p = c + rt * (hw + 3.35f); if (FreeSpot(p, .7f) && !Props.Taken(p, 1.7f)) PAdd("bench", p + Vector3.up * CURB, face); }
                            if (g >= nPlant) { nPlant = g + FR(22, 36); var p = c + rt * (hw + 4.1f); if (FreeSpot(p, .7f) && !Props.Taken(p, 1.6f)) PAdd("planter_round", p + Vector3.up * .01f, FR(0, 360)); }
                            if (g >= nNews) { nNews = g + FR(90, 150); var np = c + rt * (hw + 1.0f) + Vector3.up * CURB; if (!Props.Taken(np + d * .62f, 2.2f)) for (int k = 0; k < 3; k++) PAdd("newspaper_box", np + d * (k * .62f), face + 180); }
                        }
                        if (cls <= 2 && g >= nBin) { nBin = g + (strip ? FR(55, 85) : FR(120, 200)); var p = c + rt * (hw + (strip ? 3.5f : 3.4f)); if (FreeSpot(p, .4f)) { PAdd("trash_can", p + Vector3.up * CURB, face); if (strip && F() < .6f) PAdd("recycle_bin", p + d * .85f + Vector3.up * CURB, face); } }
                        if (cls <= 4 && g >= nHyd) { var hp = c + rt * (hw + .78f) + Vector3.up * CURB; if (!Props.Taken(hp, 1.8f)) { nHyd = g + FR(95, 150); PAdd("fire_hydrant", hp, face); } }
                        if (cls <= 2 && g >= nBus) { nBus = g + FR(380, 620); var p = c + rt * (hw + 2.95f); if (FreeSpot(p, 1.2f) && !Props.Taken(p, 3f)) PAdd("bus_stop", p + Vector3.up * CURB, face); }
                        if (cls <= 3 && g >= nUtil) { nUtil = g + FR(120, 220); var p = c + rt * (hw + 4.7f); if (FreeSpot(p, .8f)) PAdd("utility_box", p, face); }
                        if (g >= nTree) { nTree = g + (strip ? FR(26, 44) : cls <= 2 ? FR(20, 34) : cls == 3 ? FR(24, 40) : FR(34, 70)); var p = c + rt * (hw + FR(4.9f, 5.8f)); if (FreeSpot(p, 1.5f, .8f) && !Props.Taken(p, 1.8f)) PAdd(cls <= 2 && F() < .45f ? "palm_date" : "tree_mesquite", G(p), FR(0, 360), FR(.75f, 1.12f)); }
                        if (g >= nShrub) { nShrub = g + (strip ? FR(2.2f, 4.5f) : cls <= 2 ? FR(3.5f, 8) : cls == 3 ? FR(5, 13) : FR(9, 26)); var p = c + rt * (hw + FR(4.5f, 6.1f)); if (FreeSpot(p, .7f, .5f) && !Props.Taken(p, 1.1f)) { string n = strip ? One("bougainvillea_hedge", "boxwood", "agave", "grass_tuft", "oleander", "yucca") : One("desert_shrub", "agave", "yucca", "grass_tuft", "oleander", "desert_shrub", "boxwood"); PAdd(n, G(p), n == "bougainvillea_hedge" ? face : FR(0, 360), n == "bougainvillea_hedge" ? 1 : FR(.75f, 1.2f)); } }
                    }
                }
            }
        }
        // in front of shops
        foreach (var u in shopUnits)
        {
            var p = u.pos + u.nrm * 2.5f; float yaw = Mathf.Atan2(u.nrm.x, u.nrm.z) * Mathf.Rad2Deg; float h = F();
            if ((u.kind == 0 || u.kind == 5 || u.kind == 10) && h < .55f) foreach (float o in new[] { -2.1f, 2.1f }) { var q = p + u.dir * o; if (!FreeSpot(q, 1.3f, .6f)) continue; PAdd("cafe_table", G(q, CURB), FR(0, 360)); for (int k = 0; k < 3; k++) { float a = k * 120 + FR(-20, 20); var off = Quaternion.Euler(0, a, 0) * Vector3.forward * .72f; PAdd("cafe_chair", G(q + off, CURB), a); } if (F() < .6f) PAdd("umbrella", G(q, CURB), FR(0, 360)); }
            else if (u.kind == 2 && h < .6f) { var q = u.pos + u.nrm * .55f + u.dir * (u.w * .5f - .6f); if (FreeSpot(q, .3f)) PAdd(F() < .6f ? "vending_machine" : "atm", G(q, CURB), yaw + 180); }
            else if (h > .82f) { var q = u.pos + u.nrm * .75f + u.dir * (u.w * .5f); if (FreeSpot(q, .3f)) PAdd("planter_round", G(q, .01f), FR(0, 360)); }
        }
        // round the pools
        foreach (var a in data.areas)
        {
            if (a.k != 3) continue; int n = a.p.Length / 2; if (n < 3) continue; var poly = new Vector2[n]; for (int i = 0; i < n; i++) poly[i] = new Vector2(a.p[2 * i], a.p[2 * i + 1]); float ar = Area(poly); if (Mathf.Abs(ar) < 70) continue; if (ar < 0) System.Array.Reverse(poly); var o1 = Offset(poly, 2.1f); var o2 = Offset(poly, 4.6f); float c1 = 2, c2 = 4;
            for (int i = 0; i < n; i++) { var A = o1[i]; var B = o1[(i + 1) % n]; float L = Vector2.Distance(A, B); for (; c1 < L; c1 += 5.5f) { var q = A + (B - A) / L * c1; var p = new Vector3(q.x, .02f, q.y); if (FreeSpot(p, .8f)) { PAdd("umbrella", p, FR(0, 360)); PAdd("cafe_chair", p + new Vector3(FR(-.9f, .9f), 0, FR(-.9f, .9f)), FR(0, 360)); } } c1 -= L; A = o2[i]; B = o2[(i + 1) % n]; L = Vector2.Distance(A, B); for (; c2 < L; c2 += 9) { var q = A + (B - A) / L * c2; var p = new Vector3(q.x, 0, q.y); if (FreeSpot(p, 1)) PAdd(F() < .5f ? "palm_date" : "palm_fan", p, FR(0, 360), FR(.7f, 1.05f)); } c2 -= L; }
        }
        // service yards behind buildings
        for (int bi = 0; bi < bpoly.Length; bi++)
        {
            var poly = bpoly[bi]; if (poly == null) continue; var b = data.buildings[bi]; if (b.k == 1 || b.k == 3 || b.m > 1 || Mathf.Abs(Area(poly)) < 260 || F() > .45f) continue; int i = rr.Next(poly.Length); Vector2 A = poly[i], B = poly[(i + 1) % poly.Length]; float L = Vector2.Distance(A, B); if (L < 12) continue; var d = (B - A) / L; var nrm = new Vector2(d.y, -d.x); var m = A + d * L * FR(.3f, .7f) + nrm * 1.15f; var p = new Vector3(m.x, .01f, m.y); if (!FreeSpot(p, .9f, 3)) continue; bool shopHere = false; foreach (int si in Near(shopGrid, p, 8)) if ((shopUnits[si].pos - p).sqrMagnitude < 36) shopHere = true; if (shopHere) continue;
            float yaw = Mathf.Atan2(-nrm.x, -nrm.y) * Mathf.Rad2Deg; PAdd("dumpster", p, yaw); var dir = new Vector3(d.x, 0, d.y); if (F() < .7f) PAdd(One("pallet", "cardboard_boxes", "barrel_drum"), p + dir * 2.1f, FR(0, 360)); if (F() < .5f) PAdd(One("cardboard_boxes", "pallet", "barrel_drum", "traffic_cone"), p - dir * 2.0f, FR(0, 360));
        }
        // stop signs where a side street meets a main one without signals
        foreach (var e in edges) { if (!e.traffic || e.cls < 3 || e.sig >= 0 || e.len < 14 || e.pb.y > .3f) continue; bool main = false; foreach (int oi in outEdges[e.b]) if (edges[oi].cls < e.cls && edges[oi].cls >= 1 && edges[oi].traffic) main = true; if (!main || F() > .8f) continue; var p = Flat(e.pb) - e.dir * (maxW[e.b] * .5f + 2.2f) + e.right * (e.halfW + .9f); if (!InBounds(p, 0)) continue; PAdd("stop_sign", p + Vector3.up * CURB, Mathf.Atan2(e.dir.x, e.dir.z) * Mathf.Rad2Deg); }
        Debug.Log($"[PROPS] {Props.Count} pieces of street furniture and planting in {Time.realtimeSinceStartup - t0:0.0} s");
    }
}
