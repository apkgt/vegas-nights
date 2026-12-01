using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Building walls. Every straight wall carries a whole number of window bays and floors, so no window is ever cut by a corner or the
// roof line. Walls and shop fronts near the camera are swapped for real 3D modules made in Blender (NearWalls below).
public static partial class World
{
    public class WallEdge { public Vector3 a, dir, nrm; public float len, y0, fh, bayW, u0, v0; public int cols, rows, style, vi, ti, bld; public (int, int, string) key; }
    public class ShopUnit { public Vector3 pos, dir, nrm; public float w; public int kind, quad, bld; public ShopCell cell; public bool off, hidden; }
    public class ShopCell { public MB mb = new MB(); public Mesh mesh; public int[] tris; public bool dirty; public string key; }
    public static readonly List<WallEdge> wallEdges = new List<WallEdge>(); public static readonly List<ShopUnit> shopUnits = new List<ShopUnit>();
    public static readonly Dictionary<long, List<int>> wallGrid = new Dictionary<long, List<int>>(), shopGrid = new Dictionary<long, List<int>>();
    public static readonly Dictionary<(int, int, string), Mesh> facMeshes = new Dictionary<(int, int, string), Mesh>();
    static readonly Dictionary<(int, int, string), ShopCell> shopCells = new Dictionary<(int, int, string), ShopCell>();
    public const float WG = 40;

    // Split a footprint into runs: edges that meet at a shallow angle (round towers) form one continuous wall.
    static List<List<int>> Runs(Vector2[] p)
    {
        int n = p.Length; var corner = new bool[n]; int first = -1;
        for (int i = 0; i < n; i++) { Vector2 d0 = (p[i] - p[(i + n - 1) % n]).normalized, d1 = (p[(i + 1) % n] - p[i]).normalized; corner[i] = Vector2.Dot(d0, d1) < .9f; if (corner[i] && first < 0) first = i; }
        var runs = new List<List<int>>(); if (first < 0) first = 0; List<int> cur = null;
        for (int k = 0; k < n; k++) { int i = (first + k) % n; if (cur == null || corner[i]) { cur = new List<int>(); runs.Add(cur); } cur.Add(i); }
        return runs;
    }
    static void BuildingWalls(int bi, Vector2[] p, float y0, float y1, int style, Vector3 cen, float ou, float ov)
    {
        var mb = Chunk(cen, "fac" + style); int n = p.Length, rows = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 3.6f)); float fh = (y1 - y0) / rows, v1 = ov + rows / 8f, uBase = ou; var key = (Mathf.FloorToInt(cen.x / 400f), Mathf.FloorToInt(cen.z / 400f), "fac" + style);
        foreach (var run in Runs(p))
        {
            float tot = 0; foreach (int i in run) tot += Vector2.Distance(p[i], p[(i + 1) % n]); if (tot < .05f) continue; int cols = tot < 2.1f ? 0 : Mathf.Max(1, Mathf.RoundToInt(tot / 4f)); float s = 0;
            foreach (int i in run)
            {
                Vector2 a = p[i], b = p[(i + 1) % n]; float L = Vector2.Distance(a, b); if (L < .05f) continue;
                Vector3 A0 = new Vector3(a.x, y0, a.y), A1 = new Vector3(a.x, y1, a.y), B1 = new Vector3(b.x, y1, b.y), B0 = new Vector3(b.x, y0, b.y);
                if (cols == 0) { float h = y1 - y0; Chunk(cen, "wall" + style).Quad(A0, A1, B1, B0, new Vector2(0, 0), new Vector2(0, h), new Vector2(L, h), new Vector2(L, 0)); continue; }
                float k = cols / 8f / tot, ua = uBase + s * k, ub = uBase + (s + L) * k; int vi = mb.v.Count, ti = mb.t.Count;
                mb.Quad(A0, A1, B1, B0, new Vector2(ua, ov), new Vector2(ua, v1), new Vector2(ub, v1), new Vector2(ub, ov)); s += L;
                if (run.Count == 1 && L > 3.1f && y0 < 30)
                {
                    var d = new Vector3(b.x - a.x, 0, b.y - a.y) / L; int id = wallEdges.Count; wallEdges.Add(new WallEdge { a = A0, dir = d, nrm = new Vector3(d.z, 0, -d.x), len = L, y0 = y0, fh = fh, bayW = L / cols, cols = cols, rows = rows, style = style, u0 = ua, v0 = ov, vi = vi, ti = ti, key = key, bld = bi });
                    for (float t = 0; ; t += WG * .7f) { GridAdd(wallGrid, WG, A0 + d * Mathf.Min(t, L), id); if (t >= L) break; }
                }
            }
            uBase += cols / 8f;
        }
    }
    // Street level of commercial buildings: shop fronts about 8 m wide where they fit, plain wall between them.
    static void ShopBand(int bi, Vector2[] p, float y0, float y1, string mat, int style, Vector3 cen, float ou)
    {
        int n = p.Length; float h = y1 - y0; var wall = Chunk(cen, "wall" + style); var runs = Runs(p); var has = new bool[n]; var order = new List<int>(); var single = new bool[n];
        foreach (var r in runs) if (r.Count == 1) { single[r[0]] = true; order.Add(r[0]); }
        float Len(int i) => Vector2.Distance(p[i], p[(i + 1) % n]); order.Sort((x, y) => Len(y).CompareTo(Len(x)));
        foreach (int i in order) has[i] = false; var plan = new Dictionary<int, (float off, float w, int cnt)>();
        foreach (int i in order)
        {
            float L = Len(i); if (L < 7.9f) continue; float m0 = has[(i + n - 1) % n] ? 3.15f : .35f, m1 = has[(i + 1) % n] ? 3.15f : .35f, free = L - m0 - m1; int cnt = Mathf.FloorToInt(free / 7.5f); if (cnt < 1) continue;
            float w = Mathf.Min(free / cnt, 8.5f), pad = (free - w * cnt) / 2; plan[i] = (m0 + pad, w, cnt); has[i] = true;
        }
        for (int i = 0; i < n; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % n]; float L = Len(i); if (L < .05f) continue; var d2 = (b - a) / L;
            void Plain(float s0, float s1) { if (s1 - s0 < .01f) return; Vector2 q0 = a + d2 * s0, q1 = a + d2 * s1; wall.Quad(new Vector3(q0.x, y0, q0.y), new Vector3(q0.x, y1, q0.y), new Vector3(q1.x, y1, q1.y), new Vector3(q1.x, y0, q1.y), new Vector2(s0, 0), new Vector2(s0, h), new Vector2(s1, h), new Vector2(s1, 0)); }
            if (!plan.TryGetValue(i, out var pl)) { Plain(0, L); continue; }
            Plain(0, pl.off); Plain(pl.off + pl.w * pl.cnt, L);
            for (int k = 0; k < pl.cnt; k++)
            {
                float s0 = pl.off + pl.w * k, s1 = s0 + pl.w; Vector2 q0 = a + d2 * s0, q1 = a + d2 * s1, mid = (q0 + q1) / 2; var pos = new Vector3(mid.x, y0, mid.y); int hh = Hash(bi * 31 + i * 7 + k * 3), kind = hh % 12;
                var ck = (Mathf.FloorToInt(pos.x / 100f), Mathf.FloorToInt(pos.z / 100f), mat); if (!shopCells.TryGetValue(ck, out var cell)) shopCells[ck] = cell = new ShopCell { key = mat };
                int quad = cell.mb.t.Count / 6; float u0 = farShops ? kind % 4 / 4f + .001f : (hh / 12 % 1024) / 4f, u1 = u0 + (farShops ? .248f : .25f), va = farShops ? kind / 4 / 3f + .002f : 0, vb = farShops ? va + .329f : 1; if (farShops && SystemInfo.graphicsUVStartsAtTop && Kit.BakeFlipped) { va = 1 - va; vb = 1 - vb; } cell.mb.Quad(new Vector3(q0.x, y0, q0.y), new Vector3(q0.x, y1, q0.y), new Vector3(q1.x, y1, q1.y), new Vector3(q1.x, y0, q1.y), new Vector2(u0, va), new Vector2(u0, vb), new Vector2(u1, vb), new Vector2(u1, va));
                var d = new Vector3(d2.x, 0, d2.y); int id = shopUnits.Count; shopUnits.Add(new ShopUnit { pos = pos, dir = d, nrm = new Vector3(d.z, 0, -d.x), w = pl.w, kind = kind, quad = quad, cell = cell, bld = bi }); GridAdd(shopGrid, WG, pos, id);
            }
        }
    }
    static void FlushShops()
    {
        foreach (var kv in shopCells)
        {
            var c = kv.Value; if (c.mb.Count == 0) continue; var inf = info[c.key]; var go = c.mb.Build($"shops {kv.Key.Item1},{kv.Key.Item2}", inf.mat, root, true); c.mesh = go.GetComponent<MeshFilter>().sharedMesh; c.mesh.MarkDynamic(); c.tris = c.mb.t.ToArray(); go.AddComponent<MeshCollider>().sharedMesh = c.mesh; c.mb = null;
        }
    }
    public static Material FacadeMat(int style) => info["fac" + style].mat; public static bool IsGlass(int s) => GlassStyle(s); public static Color WallColour(int s) => PARAPET[Mathf.Clamp(s, 0, PARAPET.Length - 1)];
    public static List<int> Near(Dictionary<long, List<int>> g, Vector3 p, float r) => GridNear(g, WG, p, r);
}
