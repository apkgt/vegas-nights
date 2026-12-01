using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

// A door that swings open for its owner, or a garage door that tilts up under the ceiling. Locked for everybody else.
public class HomeDoor
{
    public Transform pivot; public BoxCollider box; public bool shutter; public Vector3 at; public float open; float yaw; bool going;
    public HomeDoor(Transform t, float y) { pivot = t; yaw = y; }
    public void Tick(float dt, bool want)
    {
        float to = want ? 1 : 0; if (Mathf.Approximately(open, to)) { going = false; return; } if (!going) { going = true; Sfx.At(shutter ? Sfx.Rattle : want ? Sfx.DoorOpen : Sfx.DoorClose, at + Vector3.up, shutter ? .5f : .55f, shutter ? .8f : .9f, 30); }
        open = Mathf.MoveTowards(open, to, dt * (shutter ? .7f : 2.6f)); float k = open * open * (3 - 2 * open); pivot.localRotation = Quaternion.Euler(shutter ? -87 * k : 0, yaw - (shutter ? 0 : 102 * k), 0); box.enabled = open < .06f;
    }
    public void Snap(bool o) { open = o ? 1 : 0; pivot.localRotation = Quaternion.Euler(shutter ? -87 * open : 0, yaw - (shutter ? 0 : 102 * open), 0); box.enabled = !o; going = false; }
}

// A floor plan put up in the city: the hull and everything solid from the start, the furniture when somebody comes near.
public class HomeBody
{
    public readonly Deco d; public readonly GameObject go; public readonly Transform t; public readonly List<HomeDoor> doors = new List<HomeDoor>(); public readonly Room room; public readonly List<HomeTv> tvs = new List<HomeTv>(); public bool Ready => inner && todo.Count == 0; public bool On => inner && inner.activeSelf;
    GameObject inner; readonly Queue<System.Action> todo = new Queue<System.Action>(); static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    // depth: of a flat behind a shop front (its windows can be shot out), 0 for a building of its own
    public HomeBody(Deco plan, Vector3 pos, Quaternion rot, float kx, float depth, string name, Transform parent)
    {
        d = plan; go = new GameObject("Home " + name); t = go.transform; t.SetParent(parent, false); t.SetPositionAndRotation(pos, rot); t.localScale = new Vector3(kx, 1, 1); bool flat = depth > 0;
        var kind = new RoomKind { id = "HOME", mod = flat ? 97 : -1, depth = depth }; room = new Room { kind = kind, go = go, t = t }; Room.all.Add(room);
        var hull = new List<Renderer>(); foreach (var kv in Group(d.hull)) { var r = Put(t, kv.Key, kv.Value, kv.Key.StartsWith("paint") || kv.Key.StartsWith("floor")); if (!r) continue; hull.Add(r); if (kv.Key == "glass") room.panes.Add(r); } d.hull.Clear();
        if (hull.Count > 0) { var lg = go.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(.006f, hull.ToArray()) }); lg.RecalculateBounds(); }
        var solid = Child("solid", 0); foreach (var (c, s, y) in d.solids) Box(solid, c, s, y); GameObject win = null, glass = null;
        foreach (var (c, s, y) in d.panes) { bool front = flat && c.z < .4f && Mathf.Abs(y) < 1; if (front) { if (!win) win = Child("panes", Game.LFx); kind.wins.Add((c - s * .5f, c + s * .5f)); } else if (!glass) glass = Child("glass", Game.LFx); Box(front ? win : glass, c, s, y); } room.win = win;
        foreach (var m in d.marks) if (m.name.StartsWith("leaf ") || m.name.StartsWith("shutter ")) Leaf(m.name.Split(' '), m.p, m.yaw);
    }
    GameObject Child(string n, int layer) { var g = new GameObject(n) { layer = layer }; g.transform.SetParent(t, false); return g; }
    static void Box(GameObject g, Vector3 c, Vector3 s, float yaw)
    {
        float y = Mathf.Repeat(yaw, 360); int q = Mathf.RoundToInt(y / 90); if (Mathf.Abs(y - q * 90) < .5f) { var b = g.AddComponent<BoxCollider>(); b.center = c; b.size = q % 2 == 1 ? new Vector3(s.z, s.y, s.x) : s; return; }
        var o = new GameObject("turned") { layer = g.layer }; o.transform.SetParent(g.transform, false); o.transform.localPosition = c; o.transform.localRotation = Quaternion.Euler(0, yaw, 0); o.AddComponent<BoxCollider>().size = s;
    }

    // ------------------------------------------------------------------ meshes: everything from the palettes goes into one mesh, the rest is one per material
    static Dictionary<string, MB> Group(Dictionary<string, MB> parts, bool inside = false)
    {
        var res = new Dictionary<string, MB>(); foreach (var kv in parts) { string key = kv.Key; int c = key.IndexOf(':'); string g = c > 0 ? key.Substring(0, c) : key, v = c > 0 ? key.Substring(c + 1) : ""; bool kit = g == "kit", plain = HomeMats.Plain(g); if (!kit && !plain) { res[key] = kv.Value; continue; } string to = kit ? "kit" : g; if (!res.TryGetValue(to, out var m)) res[to] = m = new MB(); Append(m, kv.Value, kit ? Kit.Uv(v, inside ? Kit.LIT_ROW : 0) : HomeMats.Cell(v)); }
        return res;
    }
    static void Append(MB to, MB from, Vector2 uv) { int o = to.v.Count; to.v.AddRange(from.v); to.n.AddRange(from.n); for (int i = 0; i < from.v.Count; i++) to.uv.Add(uv); foreach (int i in from.t) to.t.Add(i + o); }
    static Renderer Put(Transform p, string key, MB m, bool inside)
    {
        if (m.t.Count == 0) return null; bool bumpy = key.StartsWith("paint") || key.StartsWith("stucco") || key == "concrete" || key == "gravel" || key == "floor:concrete"; var mesh = bumpy ? m.ToMesh(key) : RoomKind.ToMesh(m, key); var g = new GameObject(key); g.transform.SetParent(p, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = key == "kit" ? Kit.Mat : HomeMats.Get(key, inside);
        r.shadowCastingMode = key == "glass" || key == "water" || key.StartsWith("emit") || key == "art" || key == "mirror" || key == "gravel" || key.StartsWith("rug") ? ShadowCastingMode.Off : ShadowCastingMode.On; return r;
    }
    void Leaf(string[] a, Vector3 p, float yaw)
    {
        bool shutter = a[0] == "shutter"; float w = F(a[1]), h = F(a[2]); string mat = a.Length > 3 ? a[3] : "wood:oak"; var pv = new GameObject(a[0]).transform; pv.SetParent(t, false); pv.localPosition = p + Quaternion.Euler(0, yaw, 0) * (shutter ? new Vector3(0, h, 0) : new Vector3(-w * .5f, 0, 0)); pv.localRotation = Quaternion.Euler(0, yaw, 0); var q = new Deco(5);
        if (shutter) { q.Box(mat, -w / 2, w / 2, -h, 0, -.03f, .03f); for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) q.Box(mat, -w / 2 + (k + .08f) * w / 4, -w / 2 + (k + .92f) * w / 4, -h + (i + .14f) * h / 4, -h + (i + .86f) * h / 4, -.045f, -.03f); q.Box("kit:SteelDark", -.16f, .16f, -h + .06f, -h + .1f, -.06f, -.045f); }
        else
        {
            q.Box(mat, 0, w, .012f, h, -.024f, .024f); foreach (float z in new[] { -.032f, .024f }) { q.Box(mat, .11f, w - .11f, .16f, h * .46f, z, z + .008f); q.Box(mat, .11f, w - .11f, h * .53f, h - .13f, z, z + .008f); }
            foreach (int s in new[] { -1, 1 }) { q.Box("kit:Brass", w - .115f, w - .055f, .93f, 1.09f, s * .024f - .004f, s * .024f + .004f); q.Rod("kit:Brass", new Vector3(w - .085f, 1.01f, s * .03f), new Vector3(w - .085f, 1.01f, s * .062f), .009f); q.Rod("kit:Brass", new Vector3(w - .085f, 1.01f, s * .062f), new Vector3(w - .2f, 1.01f, s * .062f), .009f); } q.Box("kit:Brass", w / 2 - .02f, w / 2 + .02f, 1.5f, 1.54f, -.034f, -.03f);
        }
        foreach (var kv in Group(q.parts)) Put(pv, kv.Key, kv.Value, false); var b = pv.gameObject.AddComponent<BoxCollider>(); b.center = shutter ? new Vector3(0, -h / 2, 0) : new Vector3(w / 2, h / 2, 0); b.size = new Vector3(w, h, .12f); doors.Add(new HomeDoor(pv, yaw) { shutter = shutter, at = t.TransformPoint(p), box = b });
    }

    // ------------------------------------------------------------------ the furniture: a few pieces per frame while you walk up, all at once if it has to be there
    public void Show(bool on) { if (on && !inner) Begin(); if (inner && inner.activeSelf != on) inner.SetActive(on); }
    void Begin()
    {
        inner = Child("inside", 0); var it = inner.transform; foreach (var kv in Group(d.parts, true)) { string key = kv.Key; var m = kv.Value; todo.Enqueue(() => { Put(it, key, m, true); m.v.Clear(); m.n.Clear(); m.uv.Clear(); m.t.Clear(); }); } d.parts.Clear();
        foreach (var m in d.marks) { if (m.name.StartsWith("tv ")) { var a = m.name.Split(' '); var p = m.p; float yaw = m.yaw, w = F(a[1]), h = F(a[2]); todo.Enqueue(() => tvs.Add(new HomeTv(it, p, yaw, w, h))); } }
    }
    public void Step(int n) { while (n-- > 0 && todo.Count > 0) todo.Dequeue()(); }
    public void Finish() { Show(true); Step(9999); }

    // ------------------------------------------------------------------ places in it
    public bool Has(string n) { foreach (var m in d.marks) if (m.name == n) return true; return false; }
    public int Count(string n) { int c = 0; foreach (var m in d.marks) if (m.name == n) c++; return c; }
    public Vector3 P(string n, int i = 0) { foreach (var m in d.marks) if (m.name == n && i-- == 0) return t.TransformPoint(m.p); return t.position; }
    public float Yaw(string n, int i = 0) { foreach (var m in d.marks) if (m.name == n && i-- == 0) return t.eulerAngles.y + m.yaw; return t.eulerAngles.y; }
    public Vector3 Local(Vector3 w) => t.InverseTransformPoint(w);
}
