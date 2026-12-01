using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Swaps the flat walls around the camera for real 3D: shop fronts with furnished interiors at street level, and recessed windows,
// balconies, mullions and sills above, with the rooms of the facade shader behind the glass.
public static class NearWalls
{
    class Edge { public World.WallEdge e; public GameObject go; public Mesh mesh; public int c0 = -1, c1, r1; public readonly List<(string mod, Matrix4x4 m, Vector3 p)> inst = new List<(string, Matrix4x4, Vector3)>(); public bool keep; }
    class Win { public string name; public Rect[] open; public bool full; public float depth; }
    static readonly Dictionary<string, Win> W = new Dictionary<string, Win>(); static readonly Dictionary<int, Edge> active = new Dictionary<int, Edge>(); static readonly Stack<Edge> pool = new Stack<Edge>(); static readonly List<int> drop = new List<int>();
    static readonly Dictionary<(int, int, string), int[]> facTris = new Dictionary<(int, int, string), int[]>(); static readonly HashSet<(int, int, string)> dirtyFac = new HashSet<(int, int, string)>();
    class Shop { public int id; public World.ShopUnit u; public Matrix4x4 m; public Vector3 c; public Kit.Mod mod; public float d; }
    static readonly Dictionary<int, Shop> shops = new Dictionary<int, Shop>(); static Light[] shopLights; static float tick; static Vector3 lastPos = Vector3.one * 1e6f; static Transform root; static bool ready;
    static Rect R(float x0, float z0, float x1, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);
    static void Def(string n, float depth, params Rect[] o) { if (Kit.Get(n) != null) W[n] = new Win { name = n, open = o, depth = depth, full = o.Length == 1 && o[0].width > 3.9f && o[0].height > 3.5f }; }
    public static int ActiveEdges => active.Count; public static int ActiveShops => shops.Count;

    public static void Init()
    {
        Def("win_00", .205f, R(1.1f, .95f, 2.9f, 2.75f)); Def("win_09", .205f, R(1.1f, .95f, 2.9f, 2.75f)); Def("win_06", .205f, R(1.05f, .9f, 2.95f, 2.8f)); var pair = new[] { R(.5f, .95f, 1.7f, 2.75f), R(2.3f, .95f, 3.5f, 2.75f) }; Def("win_01", .205f, pair); Def("win_07", .205f, pair);
        Def("win_02", .205f, R(.35f, .10f, 1.85f, 3.05f), R(2.15f, .10f, 3.65f, 3.05f)); Def("win_03", .205f, R(.35f, .16f, 3.65f, 3.05f)); Def("win_05", .205f, R(0, 1.0f, 4, 2.6f)); Def("win_08", .205f, R(.88f, .55f, 3.12f, 3.3f)); Def("win_13", .205f, R(.6f, 2.0f, 3.4f, 2.9f));
        foreach (var n in new[] { "win_04", "win_10", "win_11", "win_12" }) Def(n, .058f, R(0, 0, 4, 3.6f));
        root = new GameObject("Near walls").transform; ready = W.Count > 0;
        // keep the hand-placed shop entrances clear
        foreach (var u in World.shopUnits) foreach (var s in World.stores) { var d = s.pos - u.pos; d.y = 0; if (d.sqrMagnitude < 7.6f * 7.6f) u.off = true; }
        shopLights = new Light[8]; for (int i = 0; i < shopLights.Length; i++) { var l = new GameObject("Shop light").AddComponent<Light>(); l.type = LightType.Point; l.range = 8.5f; l.intensity = 0; l.color = new Color(1f, .86f, .66f); l.shadows = LightShadows.None; l.enabled = false; l.transform.SetParent(root, false); shopLights[i] = l; }
        Debug.Log($"[WALLS] {World.wallEdges.Count} straight walls, {World.shopUnits.Count} shop fronts, {W.Count} window types");
    }
    static string Pick(World.WallEdge e, int col, int row)
    {
        int tex = col + Mathf.RoundToInt(e.u0 * 8), h = (e.bld * 7919 + 13) & 0x7fff;
        switch (e.style)
        {
            case 0: case 3: return h % 4 == 0 ? "win_06" : ((col * 31 + row * 17 + h) % 8 == 0) ? "win_09" : "win_00";
            case 2: case 5: return h % 3 == 0 ? "win_07" : "win_01"; case 17: return h % 2 == 0 ? "win_07" : "win_01";
            case 8: case 19: case 22: case 23: case 24: case 26: return h % 2 == 0 ? "win_02" : "win_03";
            case 6: case 7: return "win_04"; case 1: case 4: return "win_05"; case 16: case 18: return "win_08";
            case 9: case 11: case 15: case 21: case 25: return (tex & 1) == 0 ? "win_10" : "win_11"; case 13: return "win_12"; case 10: return row > 0 && (tex & 1) == 0 ? "win_13" : null;
        }
        return null;
    }
    static readonly List<Vector3> v = new List<Vector3>(), nn = new List<Vector3>(); static readonly List<Vector4> tg = new List<Vector4>(); static readonly List<Vector2> uv = new List<Vector2>(); static readonly List<int> tr = new List<int>();
    static void Build(Edge E)
    {
        var e = E.e; v.Clear(); nn.Clear(); tg.Clear(); uv.Clear(); tr.Clear(); E.inst.Clear(); float bw = e.bayW, fh = e.fh; var tan = new Vector4(e.dir.x, 0, e.dir.z, -1);
        // s along the wall and h up in metres, depth behind the wall plane
        void Quad(float s0, float s1, float h0, float h1, float depth)
        {
            if (s1 - s0 < .002f || h1 - h0 < .002f) return; int i = v.Count; Vector3 b = e.a - e.nrm * depth; Vector3 A = b + e.dir * s0 + Vector3.up * h0, B = b + e.dir * s0 + Vector3.up * h1, C = b + e.dir * s1 + Vector3.up * h1, D = b + e.dir * s1 + Vector3.up * h0; v.Add(A); v.Add(B); v.Add(C); v.Add(D); for (int k = 0; k < 4; k++) { nn.Add(e.nrm); tg.Add(tan); }
            float u0 = e.u0 + s0 / bw / 8, u1 = e.u0 + s1 / bw / 8, v0 = e.v0 + h0 / fh / 8, v1 = e.v0 + h1 / fh / 8; uv.Add(new Vector2(u0, v0)); uv.Add(new Vector2(u0, v1)); uv.Add(new Vector2(u1, v1)); uv.Add(new Vector2(u1, v0)); tr.Add(i); tr.Add(i + 1); tr.Add(i + 2); tr.Add(i); tr.Add(i + 2); tr.Add(i + 3);
        }
        float H = e.rows * fh, S0 = E.c0 * bw, S1 = E.c1 * bw, T = E.r1 * fh; Quad(0, S0, 0, H, 0); Quad(S1, e.len, 0, H, 0); Quad(S0, S1, T, H, 0); var rot = Quaternion.LookRotation(-e.nrm); var sc = new Vector3(bw / 4f, fh / 3.6f, 1);
        void Put(string n, float s, float h, Vector3 k) { if (Kit.Get(n) != null) E.inst.Add((n, Matrix4x4.TRS(e.a + e.dir * s + Vector3.up * h, rot, k), e.a + e.dir * s + Vector3.up * (h + 1.5f))); }
        bool own = e.style == 12 || e.style == 14 || e.style == 20; if (own)
        {
            // curtain walls whose panes do not line up with the bays: one long glass plane with the mullions put where the facade has them
            Quad(S0, S1, 0, T, .05f); float mod = e.style == 20 ? 1.4f : 1.5f, off = Mathf.Repeat(e.u0 * 32, 32), m2 = bw / 4; int nm = Mathf.RoundToInt(32 / mod); for (int j = -1; j < 2 + (int)(e.len / m2 / 32); j++) for (int k = 0; k <= nm; k++) { float s = (j * 32 + k * mod - off) * m2; if (s < S0 + .02f || s > S1 - .02f) continue; for (int r = 0; r < E.r1; r++) Put("ext_mullion", s, r * fh, new Vector3(1, fh / 3.6f, 1)); }
            for (int r = 0; r < E.r1; r++) for (int c = E.c0; c < E.c1; c++) Put("ext_transom_4m", c * bw, r * fh, sc);
        }
        else if (e.style <= 5)
        {
            int h0 = (e.bld * 7919 + 13) & 0x7fff; if (e.len > 7 && E.c0 == 0) for (int r = 0; r < E.r1; r++) Put("ext_downpipe", .32f, r * fh, new Vector3(1, fh / 3.6f, 1)); if (h0 % 5 == 0 && e.cols >= 5 && e.rows >= 2) { int c = 1 + h0 / 5 % (e.cols - 2); if (c >= E.c0 && c < E.c1) for (int r = 0; r < E.r1; r++) Put("ext_fire_escape", (c + .5f) * bw, r * fh, new Vector3(1, fh / 3.6f, 1)); }
        }
        for (int r = 0; r < E.r1 && !own; r++) for (int c = E.c0; c < E.c1; c++)
            {
                string n = Pick(e, c, r); float x0 = c * bw, y0 = r * fh; if (n == null || !W.TryGetValue(n, out var w)) { Quad(x0, x0 + bw, y0, y0 + fh, 0); continue; }
                E.inst.Add((n, Matrix4x4.TRS(e.a + e.dir * x0 + Vector3.up * y0, rot, sc), e.a + e.dir * (x0 + bw / 2) + Vector3.up * (y0 + fh / 2)));
                if (w.full) { Quad(x0, x0 + bw, y0, y0 + fh, w.depth); continue; }
                // the wall around the openings, then the glass set back inside them
                var o = w.open; float kx = bw / 4, kz = fh / 3.6f, zl = o[0].yMin * kz, zh = o[0].yMax * kz; Quad(x0, x0 + bw, y0, y0 + zl, 0); Quad(x0, x0 + bw, y0 + zh, y0 + fh, 0); float prev = 0; for (int k = 0; k < o.Length; k++) { Quad(x0 + prev, x0 + o[k].xMin * kx, y0 + zl, y0 + zh, 0); prev = o[k].xMax * kx; Quad(x0 + o[k].xMin * kx, x0 + o[k].xMax * kx, y0 + zl, y0 + zh, w.depth); } Quad(x0 + prev, x0 + bw, y0 + zl, y0 + zh, 0);
            }
        var m = E.mesh; m.Clear(); m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16; m.SetVertices(v); m.SetNormals(nn); m.SetTangents(tg); m.SetUVs(0, uv); m.SetTriangles(tr, 0); m.RecalculateBounds();
    }
    static void HideFlat(World.WallEdge e, bool hide)
    {
        if (!World.facMeshes.TryGetValue(e.key, out var mesh) || !mesh) return; if (!facTris.TryGetValue(e.key, out var t)) facTris[e.key] = t = mesh.triangles;
        int[] q = { 0, 1, 2, 0, 2, 3 }; for (int k = 0; k < 6; k++) t[e.ti + k] = hide ? e.vi : e.vi + q[k]; dirtyFac.Add(e.key);
    }
    static Edge Take() { if (pool.Count > 0) { var p = pool.Pop(); p.go.SetActive(true); p.c0 = -1; return p; } var E = new Edge { go = new GameObject("near wall"), mesh = new Mesh { name = "near wall" } }; E.mesh.MarkDynamic(); E.go.transform.SetParent(root, false); E.go.AddComponent<MeshFilter>().sharedMesh = E.mesh; E.go.AddComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided; return E; }
    static readonly List<int> ids = new List<int>();
    public static bool flat;      // test: show the flat, distant versions
    static void Stream(Vector3 cp)
    {
        float wr = new[] { 0, 26f, 40f, 62f }[Gfx.Q], sr = new[] { 46f, 80f, 130f, 190f }[Gfx.Q]; if (!ready || flat) wr = 0; if (flat) sr = 0;
        // ---- windows
        foreach (var E in active.Values) E.keep = false; ids.Clear(); if (wr > 0) ids.AddRange(World.Near(World.wallGrid, cp, wr + 4)); int built = 0;
        foreach (int id in ids)
        {
            var e = World.wallEdges[id]; var d = cp - e.a; float s = Vector3.Dot(d, e.dir), front = Vector3.Dot(d, e.nrm); if (front < -1f) continue; float sc = Mathf.Clamp(s, 0, e.len); float dist = new Vector2(front, s - sc).magnitude; bool was = active.TryGetValue(id, out var E); if (dist > wr + (was ? 5 : 0)) continue; if (e.y0 > cp.y + wr) continue; if (e.style != 12 && e.style != 14 && e.style != 20 && Pick(e, 0, 1) == null && Pick(e, 1, 1) == null) continue;
            float half = Mathf.Sqrt(Mathf.Max(4, (wr + 6) * (wr + 6) - front * front)); int c0 = Mathf.Clamp(Mathf.FloorToInt((s - half) / e.bayW) / 2 * 2, 0, e.cols), c1 = Mathf.Clamp(Mathf.CeilToInt((s + half) / e.bayW / 2) * 2, 0, e.cols), r1 = Mathf.Clamp(Mathf.CeilToInt((cp.y + wr * .75f + 4 - e.y0) / e.fh), 1, e.rows); if (c1 <= c0) continue;
            if (!was) { if (built > 5) continue; E = Take(); E.e = e; E.go.GetComponent<MeshRenderer>().sharedMaterial = World.FacadeMat(e.style); active[id] = E; HideFlat(e, true); }
            E.keep = true; if (E.c0 != c0 || E.c1 != c1 || E.r1 != r1) { if (E.c0 >= 0 && built > 7) continue; E.c0 = c0; E.c1 = c1; E.r1 = r1; Build(E); built++; }
        }
        drop.Clear(); foreach (var kv in active) if (!kv.Value.keep) drop.Add(kv.Key); foreach (int id in drop) { var E = active[id]; active.Remove(id); HideFlat(E.e, false); E.go.SetActive(false); pool.Push(E); }
        foreach (var k in dirtyFac) { var m = World.facMeshes[k]; m.SetTriangles(facTris[k], 0, false); } dirtyFac.Clear();
        // ---- shops
        ids.Clear(); ids.AddRange(World.Near(World.shopGrid, cp, sr)); var want = keepShops; want.Clear();
        foreach (int id in ids)
        {
            var u = World.shopUnits[id]; if (u.off) continue; var d = cp - u.pos; float dist = d.magnitude; if (dist > sr || Vector3.Dot(d, u.nrm) < -2) continue; want.Add(id);
            if (!shops.TryGetValue(id, out var S)) { var mod = Kit.Get($"shop_{u.kind:00}"); if (mod == null) continue; S = new Shop { id = id, u = u, mod = mod, m = Matrix4x4.TRS(u.pos, Quaternion.LookRotation(-u.nrm), new Vector3(u.w / 8f, 1, 1)), c = u.pos + Vector3.up * 2.2f }; shops[id] = S; Toggle(u, true); }
            S.d = dist;
        }
        drop.Clear(); foreach (var kv in shops) if (!want.Contains(kv.Key)) drop.Add(kv.Key); foreach (int id in drop) { Toggle(shops[id].u, false); shops.Remove(id); }
        foreach (var c in dirtyCells) c.mesh.SetTriangles(c.tris, 0, false); dirtyCells.Clear();
        Boards();
        // ---- light spilling out of the nearest shops after dark
        float night = Game.I.night; near.Clear(); foreach (var s in shops.Values) if (s.d < 45) near.Add(s); near.Sort((a, b) => a.d.CompareTo(b.d));
        for (int i = 0; i < shopLights.Length; i++) { bool on = night > .15f && i < near.Count && i < 2 + Gfx.Q * 2; shopLights[i].enabled = on; if (on) { shopLights[i].transform.position = near[i].u.pos + near[i].u.nrm * 1.3f + Vector3.up * 2.4f; shopLights[i].intensity = 9f * night; } }
    }
    // ---- names on the sign boards
    class Board { public GameObject go; public UnityEngine.UI.Text t; public RectTransform rt; public int id = -1; } static readonly List<Board> boards = new List<Board>(); static readonly Dictionary<int, Board> boardOf = new Dictionary<int, Board>();
    static readonly string[][] NAMES = {
        new[] { "JOSHUA TREE COFFEE", "SUNDIAL CAFE", "MOJAVE BREW", "THE LITTLE KETTLE" }, new[] { "DUNE & THREAD", "VELVET ROW", "CACTUS DENIM", "MISS MARIGOLD" }, new[] { "STRIP STOP MARKET", "CORNER MART", "QUICK PICK", "NIGHT OWL MARKET" }, new[] { "LUCKY JACKAL", "SILVER DICE", "THE GOLD ROOM", "COYOTE CLUB" },
        new[] { "HOTEL MARISOL", "THE ALCOVE HOTEL", "CASA SOLEDAD", "HOTEL PALOMA" }, new[] { "OSTERIA LUNA", "BLUE AGAVE GRILL", "RED MESA STEAKS", "NOODLE HOUSE 88" }, new[] { "DESERT CARE PHARMACY", "GREENLEAF PHARMACY", "HEALTHY HOURS", "CITY CHEMIST" }, new[] { "NEON KEEPSAKES", "GIFTS & TEES", "POSTCARD WORLD", "SOUVENIR CITY" },
        new[] { "AURELIA JEWELERS", "DIAMOND ROW", "THE GILDED HOUR", "SAPPHIRE & SONS" }, new[] { "BASIN & RANGE BANK", "FIRST MESA BANK", "CANYON SAVINGS", "BANK OF THE VALLEY" }, new[] { "THE RUSTY SPUR", "NIGHTJAR BAR", "LAST CALL", "THE BRASS LANTERN" }, new[] { "MERIDIAN PLAZA", "SUITE 400", "ONE OCOTILLO", "PINYON OFFICES" } };
    static readonly Color[] INK = { new Color(.95f, .9f, .8f), new Color(1f, .78f, .84f), new Color(.75f, .05f, .05f), new Color(1f, .82f, .35f), new Color(.98f, .86f, .55f), new Color(.98f, .86f, .62f), new Color(.05f, .42f, .2f), new Color(1f, .95f, .75f), new Color(.95f, .86f, .6f), new Color(.12f, .14f, .2f), new Color(1f, .62f, .3f), new Color(.85f, .9f, .95f) };
    static readonly Rect DEF = Rect.MinMaxRect(-2.8f, 3.5f, 2.8f, 4.15f); static Rect SignRect(int k, out float y) { y = -.185f; if (k == 3) { y = -.10f; return Rect.MinMaxRect(-2.82f, 4f, 2.82f, 4.24f); } if (k == 9) { y = -.07f; return Rect.MinMaxRect(-2.8f, 3.65f, 2.8f, 4.16f); } if (k == 11) { y = -.15f; return Rect.MinMaxRect(-2.8f, 3.75f, 2.8f, 4.18f); } return DEF; }
    static void Boards()
    {
        near.Clear(); foreach (var s in shops.Values) if (s.d < 70) near.Add(s); near.Sort((a, b) => a.d.CompareTo(b.d)); if (near.Count > 22) near.RemoveRange(22, near.Count - 22); var keep = new HashSet<int>(); foreach (var s in near) keep.Add(s.id);
        foreach (var b in boards) if (b.id >= 0 && !keep.Contains(b.id)) { boardOf.Remove(b.id); b.id = -1; b.go.SetActive(false); }
        foreach (var s in near)
        {
            if (boardOf.ContainsKey(s.id)) continue; Board b = null; foreach (var q in boards) if (q.id < 0) { b = q; break; } if (b == null) { b = NewBoard(); boards.Add(b); }
            var r = SignRect(s.u.kind, out float y); float k = s.u.w / 8f; b.id = s.id; boardOf[s.id] = b; b.go.SetActive(true); b.go.transform.SetPositionAndRotation(s.u.pos + s.u.dir * (r.center.x * k) + Vector3.up * r.center.y - s.u.nrm * y, Quaternion.LookRotation(-s.u.nrm)); b.rt.sizeDelta = new Vector2(r.width * k * 100, r.height * 100); var nm = NAMES[s.u.kind]; b.t.text = nm[(s.id * 7 + s.u.bld) % nm.Length]; b.t.fontSize = (int)Mathf.Min(r.height * 74, r.width * k * 100 / (b.t.text.Length * .62f)); b.t.color = INK[s.u.kind];
        }
    }
    static Board NewBoard()
    {
        var go = new GameObject("Shop sign"); go.transform.SetParent(root, false); var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace; var rt = go.GetComponent<RectTransform>(); go.transform.localScale = Vector3.one * .01f; var mat = new Material(Shader.Find("UI/Default")); World.signMats.Add(mat);
        var tg = new GameObject("text"); tg.transform.SetParent(go.transform, false); var t = tg.AddComponent<UnityEngine.UI.Text>(); t.font = World.display; t.material = mat; t.alignment = TextAnchor.MiddleCenter; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; var tr = t.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero; return new Board { go = go, t = t, rt = rt };
    }
    static readonly HashSet<int> keepShops = new HashSet<int>(); static readonly HashSet<World.ShopCell> dirtyCells = new HashSet<World.ShopCell>(); static readonly List<Shop> near = new List<Shop>();
    static void Toggle(World.ShopUnit u, bool hide) { if (u.hidden == hide || u.cell.tris == null) return; u.hidden = hide; int vi = u.quad * 4; int[] q = { 0, 1, 2, 0, 2, 3 }; for (int k = 0; k < 6; k++) u.cell.tris[u.quad * 6 + k] = hide ? vi : vi + q[k]; dirtyCells.Add(u.cell); }

    public static void Draw(Camera cam)
    {
        var cp = cam.transform.position; tick -= Time.deltaTime; if (tick <= 0 || (cp - lastPos).sqrMagnitude > 9) { tick = .2f; lastPos = cp; Stream(cp); }
        float l0 = new[] { 20f, 32f, 46f, 75f }[Gfx.Q];
        foreach (var S in shops.Values) { if (!Kit.Sees(S.c, 7)) continue; bool full = S.d < l0; var L = S.mod.lods[full ? 0 : 1]; Kit.Draw(L.opaque, Kit.Mat, S.m, full && S.d < 30); Kit.Draw(L.glass, Kit.glassMat, S.m, false); }
        foreach (var E in active.Values) { var mat = Kit.StyleMat(E.e.style); foreach (var (n, m, p) in E.inst) if (Kit.Sees(p, 4)) Kit.Draw(Kit.mods[n].lods[0].opaque, mat, m, true); }
    }
}
