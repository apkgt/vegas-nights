using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// A floor plan (RobberyLayouts.cs) turned into meshes once and shared by every place that uses it: the modelled shop front with its
// door left out, the furniture pushed around, our own blocks, and the solid boxes people bump into.
public class RoomKind
{
    public string id; public int mod = -1; public float depth;
    public readonly List<(string name, Vector3 p, float yaw)> marks = new List<(string, Vector3, float)>(); public readonly List<(Vector3 p, float range, float power)> lights = new List<(Vector3, float, float)>();
    public readonly List<(Vector3 a, Vector3 b)> cols = new List<(Vector3, Vector3)>(), wins = new List<(Vector3, Vector3)>();
    readonly List<(Vector3 a, Vector3 b)> drop = new List<(Vector3, Vector3)>(), glass = new List<(Vector3, Vector3)>(); readonly List<(Vector3 a, Vector3 b, float dz)> move = new List<(Vector3, Vector3, float)>();
    readonly List<(string mat, Vector3 a, Vector3 b, bool small)> boxes = new List<(string, Vector3, Vector3, bool)>(); readonly List<(string mat, Vector3 c, float r, float h, int seg)> cyls = new List<(string, Vector3, float, float, int)>();
    Mesh op0, op1, gl0, gl1; bool made; static readonly Dictionary<string, RoomKind> kinds = new Dictionary<string, RoomKind>();

    public static RoomKind Get(string id, string tint = "PaintRed") { string key = id + " " + tint; if (!kinds.TryGetValue(key, out var k)) { kinds[key] = k = new RoomKind { id = id }; k.Parse(RoomData.Text(id).Replace("A!", tint)); } return k; }
    static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    static (Vector3 a, Vector3 b) Box(string[] t, int i) => (new Vector3(F(t[i]), F(t[i + 2]), F(t[i + 4])), new Vector3(F(t[i + 1]), F(t[i + 3]), F(t[i + 5])));
    void Parse(string text)
    {
        foreach (var raw in text.Split(new[] { ';', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries); if (t.Length < 2) continue; var cmd = t[0]; var off = new List<Vector3> { Vector3.zero }; bool rep = false;
            if (cmd.IndexOf('*') > 0)
            {
                var parts = cmd.Split('*'); cmd = parts[0]; rep = true;
                for (int i = 1; i < parts.Length; i++) { var q = parts[i].Split(':'); int n = int.Parse(q[0]); var d = new Vector3(F(q[1]), F(q[2]), F(q[3])); var l = new List<Vector3>(); foreach (var o in off) for (int k = 0; k < n; k++) l.Add(o + d * k); off = l; }
            }
            switch (cmd)
            {
                case "mod": mod = int.Parse(t[1]); break;
                case "depth": depth = F(t[1]); break;
                case "D": drop.Add(Box(t, 1)); break;
                case "M": { var b = Box(t, 1); move.Add((b.a, b.b, F(t[7]))); break; }
                case "b": case "B": { var b = Box(t, 2); foreach (var o in off) { boxes.Add((t[1], b.a + o, b.b + o, rep)); if (cmd == "B") cols.Add((b.a + o, b.b + o)); } break; }
                case "g": glass.Add(Box(t, 1)); break;
                case "C": cols.Add(Box(t, 1)); break;
                case "W": wins.Add(Box(t, 1)); break;
                case "y": cyls.Add((t[1], new Vector3(F(t[2]), F(t[3]), F(t[4])), F(t[5]), F(t[6]), t.Length > 7 ? int.Parse(t[7]) : 14)); break;
                case "L": lights.Add((new Vector3(F(t[1]), F(t[2]), F(t[3])), F(t[4]), F(t[5]))); break;
                case "P": marks.Add((t[1], new Vector3(F(t[2]), F(t[3]), F(t[4])), F(t[5]))); break;
            }
        }
    }

    // ------------------------------------------------------------------ meshes
    static bool In(Vector3 p, Vector3 a, Vector3 b) => p.x >= a.x && p.x <= b.x && p.y >= a.y && p.y <= b.y && p.z >= a.z && p.z <= b.z;
    Vector3 Moved(Vector3 p) { foreach (var m in move) if (In(p, m.a, m.b)) { p.z += m.dz; return p; } return p; }
    // both: every face gets a back, so the front also looks right from the inside
    void Carve(MB o, Mesh src, bool both)
    {
        if (!src) return; var v = src.vertices; var n = src.normals; var uv = src.uv; var t = src.triangles; var map = new int[v.Length]; var back = new int[v.Length]; for (int i = 0; i < v.Length; i++) map[i] = back[i] = -1;
        int V(int k, bool b) { var m = b ? back : map; if (m[k] >= 0) return m[k]; m[k] = o.v.Count; o.v.Add(Moved(v[k])); o.n.Add(b ? -n[k] : n[k]); o.uv.Add(uv.Length > k ? uv[k] : Vector2.zero); return m[k]; }
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector3 p0 = v[t[i]], p1 = v[t[i + 1]], p2 = v[t[i + 2]]; bool gone = false; foreach (var d in drop) if (In(p0, d.a, d.b) && In(p1, d.a, d.b) && In(p2, d.a, d.b)) { gone = true; break; }
            if (gone) continue; o.t.Add(V(t[i], false)); o.t.Add(V(t[i + 1], false)); o.t.Add(V(t[i + 2], false)); if (both) { o.t.Add(V(t[i], true)); o.t.Add(V(t[i + 2], true)); o.t.Add(V(t[i + 1], true)); }
        }
    }
    static void Paint(MB o, int from, Vector2 uv) { for (int i = from; i < o.uv.Count; i++) o.uv[i] = uv; }
    // like the kit itself: what is inside is painted from the row that glows a little after dark
    Vector2 Uv(string mat, float z) => Kit.Uv(mat, mod >= 0 && z > .07f ? Kit.LIT_ROW : 0);
    void Blocks(MB o, bool far)
    {
        foreach (var b in boxes) { if (far && b.small) continue; int s = o.v.Count; o.Box(b.a, b.b, .25f, true, true); Paint(o, s, Uv(b.mat, (b.a.z + b.b.z) * .5f)); }
        foreach (var c in cyls) { int s = o.v.Count; o.Cyl(c.c, c.r, c.r, c.h, c.seg); Paint(o, s, Uv(c.mat, c.c.z)); }
    }
    public static Mesh ToMesh(MB b, string name)
    {
        if (b.t.Count == 0) return null; var m = new Mesh { name = name, indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(b.v); m.SetNormals(b.n); m.SetUVs(0, b.uv); m.SetTriangles(b.t, 0); m.RecalculateBounds(); return m;
    }
    void Make()
    {
        if (made) return; made = true; var k = mod >= 0 ? Kit.Get($"shop_{mod:00}") : null;
        var a = new MB(); if (k != null) Carve(a, k.lods[0].opaque, true); Blocks(a, false); op0 = ToMesh(a, id + " room"); var b = new MB(); if (k != null) Carve(b, k.lods[1].opaque, false); Blocks(b, true); op1 = ToMesh(b, id + " room far");
        var c = new MB(); if (k != null) Carve(c, k.lods[0].glass, true); foreach (var g in glass) c.Box(g.a, g.b, .25f, true, true); gl0 = ToMesh(c, id + " glass"); var d = new MB(); if (k != null) Carve(d, k.lods[1].glass, true); gl1 = ToMesh(d, id + " glass far");
    }
    // where the kit's own sign boards are
    static Rect SignRect(int m, out float z) { z = -.185f; if (m == 3) { z = -.10f; return Rect.MinMaxRect(-2.82f, 4f, 2.82f, 4.24f); } if (m == 9) { z = -.07f; return Rect.MinMaxRect(-2.8f, 3.65f, 2.8f, 4.16f); } return Rect.MinMaxRect(-2.8f, 3.5f, 2.8f, 4.15f); }
    static Material signMat; static Material SignMat { get { if (!signMat) { signMat = new Material(Shader.Find("UI/Default")); World.signMats.Add(signMat); } return signMat; } }
    public static Text Sign(Transform parent, Vector3 at, float w, float h, string txt, Color ink, float yaw = 0)
    {
        var go = new GameObject("Sign " + txt); go.transform.SetParent(parent, false); go.transform.localPosition = at; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * .01f; var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace; ((RectTransform)go.transform).sizeDelta = new Vector2(w * 100, h * 100);
        var tg = new GameObject("text"); tg.transform.SetParent(go.transform, false); var t = tg.AddComponent<Text>(); t.font = World.display; t.material = SignMat; t.alignment = TextAnchor.MiddleCenter; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.text = txt; t.color = ink; t.raycastTarget = false; t.fontSize = Mathf.Max(8, (int)Mathf.Min(h * 74, w * 100 / Mathf.Max(1, txt.Length * .62f)));
        var r = t.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; return t;
    }

    // pos: the middle of the front on the ground, rot: looking into the building, kx: how much wider than the 8 m module
    public Room Build(Vector3 pos, Quaternion rot, float kx, string name, Color ink, Transform parent)
    {
        Make(); var R = new Room { kind = this, go = new GameObject("Room " + id + " " + name) }; var t = R.t = R.go.transform; t.SetParent(parent, false); t.SetPositionAndRotation(pos, rot); t.localScale = new Vector3(kx, 1, 1);
        Renderer Part(string n, Mesh m, Material mat, bool shadow) { if (!m) return null; var g = new GameObject(n); g.transform.SetParent(t, false); g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; return r; }
        Renderer o0 = Part("near", op0, Kit.Mat, true), o1 = Part("far", op1, Kit.Mat, true), g0 = Part("glass", gl0, Kit.glassMat, false), g1 = Part("glass far", gl1, Kit.glassMat, false);
        var l0 = new List<Renderer>(); var l1 = new List<Renderer>(); if (o0) l0.Add(o0); if (g0) { l0.Add(g0); R.panes.Add(g0); } if (o1) l1.Add(o1); if (g1) { l1.Add(g1); R.panes.Add(g1); }
        if (l0.Count > 0 && l1.Count > 0) { var lg = R.go.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(.17f, l0.ToArray()), new LOD(.002f, l1.ToArray()) }); lg.RecalculateBounds(); }
        var cg = new GameObject("solid"); cg.transform.SetParent(t, false); foreach (var c in cols) { var bc = cg.AddComponent<BoxCollider>(); bc.center = (c.a + c.b) * .5f; bc.size = c.b - c.a; }
        if (wins.Count > 0) { R.win = new GameObject("panes") { layer = Game.LFx }; R.win.transform.SetParent(t, false); foreach (var c in wins) { var bc = R.win.AddComponent<BoxCollider>(); bc.center = (c.a + c.b) * .5f; bc.size = c.b - c.a; } }
        if (mod >= 0) { var sr = SignRect(mod, out float z); R.label = Sign(t, new Vector3(sr.center.x, sr.center.y, z), sr.width, sr.height, name.ToUpper(), ink); R.signs.Add(R.label.transform.parent.gameObject); }
        else foreach (var m in marks) if (m.name == "sign") { R.label = Sign(t, m.p, id == "COUNTER" ? 1.8f : id == "CAGE" ? 4.4f : 3.3f, id == "COUNTER" ? .34f : .46f, name.ToUpper(), ink); R.signs.Add(R.label.transform.parent.gameObject); }
        Room.all.Add(R); return R;
    }
}

// One such place in the world.
public class Room
{
    public static readonly List<Room> all = new List<Room>(); public RoomKind kind; public GameObject go, win; public Transform t; public World.ShopUnit unit; public Text label; public readonly List<Renderer> panes = new List<Renderer>(); public readonly List<GameObject> signs = new List<GameObject>(); public bool Broken { get; private set; } public bool WalkIn => kind.mod >= 0;
    public bool Has(string n) { foreach (var m in kind.marks) if (m.name == n) return true; return false; }
    public int Count(string n) { int c = 0; foreach (var m in kind.marks) if (m.name == n) c++; return c; }
    (string name, Vector3 p, float yaw) Mark(string n, int i) { foreach (var m in kind.marks) if (m.name == n && i-- == 0) return m; return (n, Vector3.zero, 0); }
    public Vector3 P(string n, int i = 0) => t.TransformPoint(Mark(n, i).p);
    public float Yaw(string n, int i = 0) => t.eulerAngles.y + Mark(n, i).yaw;
    public Vector3 Out => -t.forward;      // towards the street
    public Vector3 Local(Vector3 w) => t.InverseTransformPoint(w);
    public bool Inside(Vector3 w, float m = 0) { if (!WalkIn || (w - t.position).sqrMagnitude > 16 * 16) return false; var l = Local(w); return Mathf.Abs(l.x) < 3.95f + m && l.z > .15f - m && l.z < kind.depth + m && l.y > -1 && l.y < 4; }
    public static Room At(Vector3 w) { foreach (var r in all) if (r.Inside(w)) return r; return null; }
    // a shot or a blast takes the windows out
    public void Shatter(Vector3 dir)
    {
        if (Broken || kind.wins.Count == 0 || !WalkIn) return; Broken = true; foreach (var p in panes) if (p) p.enabled = false; if (win) win.SetActive(false);
        foreach (var w in kind.wins) { if ((w.b - w.a).y < .8f) continue; Vector3 a = t.TransformPoint(w.a), b = t.TransformPoint(w.b); var bo = new Bounds((a + b) * .5f, Vector3.zero); bo.Encapsulate(a); bo.Encapsulate(b); Fx.Glass(bo, dir, dir * 2); } Sfx.At(Sfx.GlassBig, t.position + Vector3.up * 1.5f, 1, Random.Range(.92f, 1.06f), 90);
    }
    public void Mend() { if (!Broken) return; Broken = false; foreach (var p in panes) if (p) p.enabled = true; if (win) win.SetActive(true); }
    // does a straight line go through one of the windows?
    public bool ThroughPane(Vector3 a, Vector3 b)
    {
        if (Broken || !WalkIn) return false; Vector3 la = Local(a), lb = Local(b); foreach (var w in kind.wins) { float z = (w.a.z + w.b.z) * .5f; if ((la.z - z) * (lb.z - z) >= 0) continue; float k = (z - la.z) / (lb.z - la.z); var q = Vector3.Lerp(la, lb, k); if (q.x > w.a.x && q.x < w.b.x && q.y > w.a.y && q.y < w.b.y) return true; }
        return false;
    }

    // ------------------------------------------------------------------ a few lamps that follow you from room to room
    static Light[] pool; static float lt; static readonly List<(float d, Vector3 p, float range, float power)> near = new List<(float, Vector3, float, float)>();
    public static void Lamps(float dt)
    {
        lt -= dt; if (lt > 0 || !Game.I.cam) return; lt = .3f; if (pool == null || !pool[0]) { pool = new Light[5]; for (int i = 0; i < pool.Length; i++) { var l = new GameObject("Room light").AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false; l.color = new Color(1f, .90f, .76f); pool[i] = l; } }
        var c = Game.I.cam.transform.position; near.Clear(); foreach (var r in all) { if (!r.go) continue; float d0 = (r.t.position - c).sqrMagnitude; bool on = d0 < 90 * 90; foreach (var s in r.signs) if (s && s.activeSelf != on) s.SetActive(on); if (d0 > 30 * 30) continue; foreach (var l in r.kind.lights) { var p = r.t.TransformPoint(l.p); near.Add(((p - c).sqrMagnitude, p, l.range, l.power)); } }
        near.Sort((a, b) => a.d.CompareTo(b.d)); float k = Mathf.Lerp(.45f, 1, Game.I.night); for (int i = 0; i < pool.Length; i++) { bool on = i < near.Count; pool[i].enabled = on; if (!on) continue; pool[i].transform.position = near[i].p; pool[i].range = near[i].range; pool[i].intensity = near[i].power * k; }
    }
}

// What the rooms need to know about the city: is there space behind a shop front, where is a store's door, and taking a shop front
// out of the flat wall (picture and collider) so that the room behind it can be entered.
public static partial class World
{
    static readonly List<int> rf = new List<int>();
    public static bool RoomFits(ShopUnit u, float depth)
    {
        var P = bpoly[u.bld]; if (P == null || u.pos.y > .06f) return false; float hw = u.w * .5f + .06f; var c = u.pos - u.nrm * (depth * .5f); rf.Clear();
        foreach (int bi in GridNear(bldGrid, 80, c, depth + 6)) if (bi != u.bld && bpoly[bi] != null && data.buildings[bi].m < 4.4f && data.buildings[bi].k != 5) rf.Add(bi);
        for (float z = .35f; z <= depth + .4f; z += .6f) for (int i = -6; i <= 6; i++) { var q = u.pos + u.dir * (hw * i / 6f) - u.nrm * z; var v = new Vector2(q.x, q.z); if (!InPoly(v, P)) return false; foreach (int o in rf) if (InPoly(v, bpoly[o])) return false; }
        // the modelled interiors of other shop fronts of the block
        foreach (int id in Near(shopGrid, c, depth + 8)) { var s = shopUnits[id]; if (s == u || s.off) continue; for (int i = -2; i <= 2; i++) for (int k = 0; k < 3; k++) if (InRoom(s.pos + s.dir * (s.w * .24f * i) - s.nrm * (.3f + k * 1.3f), u, depth)) return false; }
        return true;
    }
    public static bool InRoom(Vector3 p, ShopUnit u, float depth) { var d = p - u.pos; float x = Vector3.Dot(d, u.dir), z = -Vector3.Dot(d, u.nrm); return Mathf.Abs(x) < u.w * .5f + .05f && z > .1f && z < depth + .25f; }
    public static bool ClearSpot(Vector3 p, float r, float gap = .25f) => FreeSpot(p, r, gap) && !Lake(p);
    // nothing in the way in front of a shop front: no wall, no street, no water, no street furniture at the door
    public static bool FrontClear(ShopUnit u, float doorX)
    {
        var f = u.pos + u.nrm * 2.2f; if (!InBounds(f, -15) || Lake(f) || Lake(u.pos + u.nrm * 4)) return false;
        foreach (float x in new[] { -.34f, 0, .34f }) { var q = u.pos + u.dir * (u.w * x) + u.nrm * 2.4f; int e = NearestEdge(q, 14, false, 9, out _, out float d); if (e >= 0 && edges[e].pa.y < 2.5f && d < edges[e].halfW + .7f) return false; }
        if (Physics.CheckBox(u.pos + u.nrm * 2.1f + Vector3.up * 1.55f, new Vector3(u.w * .5f - .5f, 1.1f, 1.75f), Quaternion.LookRotation(u.nrm), Game.GroundMask, QueryTriggerInteraction.Ignore)) return false;
        return !Props.Taken(u.pos + u.dir * doorX + u.nrm * 1.3f, 1.1f);
    }
    // the wall a hand-placed store belongs to: its position is 2.6 m in front of the door
    public static bool StoreDoor(Vector3 at, out Vector3 door, out Vector3 outw)
    {
        door = at; outw = Vector3.forward; float best = .5f; bool ok = false; var q = new Vector2(at.x, at.z);
        foreach (int bi in GridNear(bldGrid, 80, at, 20))
        {
            var p = bpoly[bi]; if (p == null || data.buildings[bi].k == 3) continue;
            for (int i = 0; i < p.Length; i++) { Vector2 a = p[i], b = p[(i + 1) % p.Length]; if ((b - a).sqrMagnitude < .04f) continue; var c = ClosestOnSeg(q, a, b); var d = q - c; float L = d.magnitude, e = Mathf.Abs(L - 2.6f); if (e > best || L < .1f) continue; var t = (b - a).normalized; var n = new Vector2(t.y, -t.x); if (Vector2.Dot(d / L, n) < .94f) continue; best = e; ok = true; door = new Vector3(c.x, 0, c.y); outw = new Vector3(n.x, 0, n.y); }
        }
        return ok;
    }
    public static void OpenShops(List<ShopUnit> units)
    {
        var col = new Dictionary<Mesh, MeshCollider>(); foreach (Transform tr in root) if (tr.name.StartsWith("shops ")) { var mc = tr.GetComponent<MeshCollider>(); var mf = tr.GetComponent<MeshFilter>(); if (mc && mf && mf.sharedMesh) col[mf.sharedMesh] = mc; }
        var cells = new Dictionary<ShopCell, HashSet<int>>();
        foreach (var u in units) { u.off = u.hidden = true; var c = u.cell; if (c == null || c.tris == null || !c.mesh) continue; if (!cells.TryGetValue(c, out var h)) cells[c] = h = new HashSet<int>(); h.Add(u.quad); for (int k = 0; k < 6; k++) c.tris[u.quad * 6 + k] = u.quad * 4; }
        foreach (var kv in cells)
        {
            var c = kv.Key; c.mesh.SetTriangles(c.tris, 0, false); if (!col.TryGetValue(c.mesh, out var mc)) continue; var v = c.mesh.vertices; var t = new List<int>(); for (int q = 0; q < v.Length / 4; q++) { if (kv.Value.Contains(q)) continue; int i = q * 4; t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
            if (t.Count == 0) { mc.enabled = false; continue; } var m = new Mesh { name = "shops solid", indexFormat = v.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.vertices = v; m.SetTriangles(t, 0); mc.sharedMesh = m;
        }
    }
    // the brand of a gas station (its map point, not the canopy, decides)
    public static string FuelName(Vector3 at, out Color col)
    {
        MapPoi best = null; float bd = 90 * 90; foreach (var p in data.pois) if (p.k == "fuel") { float d = (new Vector3(p.x, 0, p.z) - at).sqrMagnitude; if (d < bd) { bd = d; best = p; } }
        int i = best != null ? Hash((int)(best.x * 7 + best.z * 13)) % FUEL.Length : 0; col = FUEL[i].band; return FUEL[i].name;
    }
    // the big sign that belongs to a store's old door
    public static Transform SignNear(string starts, Vector3 at, float r) { Transform best = null; float bd = r * r; foreach (Transform t in root) if (t.name.StartsWith("Sign ") && t.name.Length > 5 && t.name.Substring(5).StartsWith(starts)) { var d = t.position - at; d.y = 0; if (d.sqrMagnitude < bd) { bd = d.sqrMagnitude; best = t; } } return best; }
}
