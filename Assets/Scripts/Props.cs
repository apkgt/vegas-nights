using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Street furniture and plants: tens of thousands of pieces drawn by instancing, solid near the player, and breakable. Lamp posts shear
// off, hydrants turn into fountains, bins and benches fly.
public static class Props
{
    public class Kind { public string name; public Kit.Mod mod; public float d0, d1, d2, r, h, mass, brk; public int mode, shape; public bool leaf, shadow; public Vector3 boxC, boxS; }      // mode 0 solid, 1 tumbles, 2 snaps at its break line; shape 0 none, 1 capsule, 2 box
    struct Inst { public Matrix4x4 m; public Vector3 p; public int kind; public byte state; public int lamp; public float brokenAt; }
    static readonly Dictionary<string, int> kindIx = new Dictionary<string, int>(); static readonly List<Kind> kinds = new List<Kind>(); static Inst[] inst = new Inst[4096]; static int count; static readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(), gridFar = new Dictionary<long, List<int>>(), gridNear = new Dictionary<long, List<int>>(); const float CELL = 32, FCELL = 96;
    class Col { public GameObject go; public CapsuleCollider cap; public BoxCollider box; public int id; } static readonly Dictionary<int, Col> cols = new Dictionary<int, Col>(); static readonly Stack<Col> pool = new Stack<Col>(); static readonly Dictionary<Collider, int> byCol = new Dictionary<Collider, int>();
    static readonly List<(Vector3 p, float t)> geysers = new List<(Vector3, float)>(); static float colT, restT; static Transform root; static Material bark; static readonly Dictionary<string, Material> leafMats = new Dictionary<string, Material>(); public static Material propMat; public static int Count => count; public static int Broken;

    static void K(string n, float d0, float d1, float d2, int shape, float r, float h, int mode, float brk, float mass, bool shadow = true)
    {
        var m = Kit.Get(n); if (m == null) return; var k = new Kind { name = n, mod = m, d0 = d0, d1 = d1, d2 = d2, shape = shape, r = r, h = h, mode = mode, brk = brk, mass = mass, shadow = shadow, boxC = m.b.center, boxS = m.b.size };
        foreach (var p in m.lods[0].special) if (p.mat.StartsWith("Frond") || p.mat == "LeafSmall" || p.mat == "Bark" || p.mat == "GrassBlade" || p.mat == "Flower") k.leaf = true; kindIx[n] = kinds.Count; kinds.Add(k);
    }
    static Texture2D T(string n) => Resources.Load<Texture2D>("Props/" + n);
    static Material Leaf(string mat, Kind k)
    {
        float H = Mathf.Max(.4f, k.mod.b.max.y); bool palm = k.name.StartsWith("palm"), tree = k.name.StartsWith("tree"); string key = mat + (palm ? "p" : tree ? "t" : "s") + Mathf.RoundToInt(H * 2); if (leafMats.TryGetValue(key, out var m)) return m;
        if (mat == "Bark") { m = new Material(Game.I.tBark); var a = T("bark_palm"); if (a && palm) { m.SetTexture("_BaseMap", a); m.SetColor("_BaseColor", new Color(.92f, .86f, .78f)); } else m.SetColor("_BaseColor", new Color(.36f, .29f, .23f)); }
        else if (mat == "GrassBlade" || mat == "Flower" || mat == "AgaveGreen") { m = new Material(Game.I.tLeaf); m.SetTexture("_BaseMap", Kit.Mat.GetTexture("_BaseMap")); m.SetFloat("_Cutoff", .1f); }
        else { m = new Material(Game.I.tLeaf); m.SetTexture("_BaseMap", T(mat == "FrondFan" ? "frond_fan" : mat == "FrondDate" ? "frond_date" : "leaf_small")); if (mat == "LeafSmall") m.SetColor("_BaseColor", new Color(1f, 1f, .95f) * 1.1f); }
        m.name = key; m.enableInstancing = true; m.SetVector("_SpecColor", new Vector4(H, palm ? .26f : tree ? .12f : .02f, mat == "Bark" ? 0 : palm ? .10f : tree ? .05f : .02f, mat == "Bark" ? 0 : .55f)); leafMats[key] = m; return m;
    }
    public static bool Has(string n) => kindIx.ContainsKey(n);
    public static int Add(string n, Vector3 p, float yaw, float scale = 1, int lamp = -1) { if (!kindIx.TryGetValue(n, out int k)) return -1; return Add(k, Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one * scale), lamp); }
    static int Add(int kind, Matrix4x4 m, int lamp)
    {
        if (count == inst.Length) System.Array.Resize(ref inst, count * 2); Vector3 p = m.GetColumn(3); inst[count] = new Inst { m = m, p = p, kind = kind, lamp = lamp }; long key = Key(p); if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>(); l.Add(count); bool farKind = kinds[kind].d2 > 200; if (farKind) key = ((long)(Mathf.FloorToInt(p.x / FCELL) + 100000) << 32) | (uint)(Mathf.FloorToInt(p.z / FCELL) + 100000); var g = farKind ? gridFar : gridNear; if (!g.TryGetValue(key, out l)) g[key] = l = new List<int>(); l.Add(count); return count++;
    }
    // is something solid already standing within r metres?
    public static bool Taken(Vector3 p, float r)
    {
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (grid.TryGetValue(Key(p + new Vector3(x, 0, z) * r), out var l)) foreach (int i in l) if (kinds[inst[i].kind].shape != 0) { var d = inst[i].p - p; d.y = 0; if (d.sqrMagnitude < r * r) return true; }
        return false;
    }
    static long Key(Vector3 p) => ((long)(Mathf.FloorToInt(p.x / CELL) + 100000) << 32) | (uint)(Mathf.FloorToInt(p.z / CELL) + 100000);
    public static void Define()
    {
        if (kinds.Count > 0) return; root = new GameObject("Props").transform; propMat = new Material(Kit.Mat) { name = "props" };
        K("palm_fan", 48, 150, 900, 1, .22f, 7, 0, 0, 0); K("palm_date", 48, 140, 800, 1, .34f, 5, 0, 0, 0); K("tree_mesquite", 45, 120, 420, 1, .16f, 4, 0, 0, 0); K("street_lamp", 60, 420, 420, 1, .13f, 7, 2, 8.5f, 150);
        K("fire_hydrant", 30, 90, 90, 1, .16f, .8f, 2, 4.5f, 40); K("bollard", 26, 80, 80, 1, .11f, 1.0f, 0, 0, 0); K("trash_can", 30, 100, 100, 1, .30f, 1.1f, 2, 2.5f, 26); K("recycle_bin", 30, 100, 100, 1, .30f, 1.1f, 1, 2.5f, 26); K("bench", 34, 110, 110, 2, 0, 0, 1, 5.5f, 70); K("bus_stop", 50, 190, 190, 2, 0, 0, 1, 11f, 420);
        K("newspaper_box", 28, 80, 80, 2, 0, 0, 2, 3.5f, 35); K("mailbox", 28, 80, 80, 2, 0, 0, 1, 6.5f, 70); K("parking_meter", 28, 90, 90, 1, .07f, 1.3f, 2, 3.5f, 16); K("utility_box", 34, 110, 110, 2, 0, 0, 0, 0, 0); K("traffic_cone", 28, 90, 90, 2, 0, 0, 1, .6f, 3); K("barrier_plastic", 34, 110, 110, 2, 0, 0, 1, 2.5f, 40); K("barrier_concrete", 40, 150, 150, 2, 0, 0, 0, 0, 0);
        K("street_sign_post", 34, 120, 120, 1, .05f, 2.6f, 1, 4.5f, 22); K("stop_sign", 40, 160, 160, 1, .05f, 2.3f, 1, 4.5f, 20); K("bike_rack", 28, 80, 80, 2, 0, 0, 0, 0, 0); K("vending_machine", 34, 110, 110, 2, 0, 0, 1, 7f, 240); K("atm", 30, 90, 90, 2, 0, 0, 1, 8f, 200); K("dumpster", 40, 130, 130, 2, 0, 0, 1, 4f, 360); K("pallet", 26, 80, 80, 2, 0, 0, 1, 1.2f, 18); K("cardboard_boxes", 26, 80, 80, 2, 0, 0, 1, .8f, 9); K("barrel_drum", 28, 90, 90, 1, .3f, .9f, 1, 1.6f, 30);
        K("cafe_table", 28, 80, 80, 1, .36f, .75f, 1, 1.6f, 16); K("cafe_chair", 26, 70, 70, 2, 0, 0, 1, 1.2f, 6); K("umbrella", 40, 140, 140, 1, .04f, 2.2f, 1, 2.5f, 18); K("planter_round", 34, 110, 110, 1, .55f, .7f, 0, 0, 0); K("billboard", 120, 900, 900, 2, 0, 0, 0, 0, 0); K("manhole", 22, 60, 60, 0, 0, 0, 0, 0, 0, false); K("drain_grate", 22, 60, 60, 0, 0, 0, 0, 0, 0, false);
        foreach (var n in new[] { "agave", "yucca", "bougainvillea_hedge", "boxwood", "desert_shrub", "oleander" }) K(n, 24, 80, 130, 0, 0, 0, 0, 0, 0); K("grass_tuft", 16, 45, 60, 0, 0, 0, 0, 0, 0, false);
    }

    // ------------------------------------------------------------------ traffic signals: pole, arm cut to the width of the road, one head per lane
    class Sig { public Vector3 p; public Quaternion rot; public float arm; public float[] heads; public int group, phase; } static readonly List<Sig> sigs = new List<Sig>(); static bool sigInit; static Kit.Mod sPole, sArm, sHead, sSide; static readonly Mesh[] sLamp = new Mesh[3]; static readonly Vector3 HEAD = new Vector3(-7.35f, 6.36f, -.20f);
    public static bool Signals { get { if (sigInit) return sPole != null && sArm != null && sHead != null && sSide != null; sigInit = true; sPole = Kit.Sub("traffic_signal", "signal pole", t => !t.parent || t.name == "Pole" || t.name == "Pole_L1"); sArm = Kit.Sub("traffic_signal", "signal arm", t => t.name == "Arm" || t.name == "Arm_L1"); sHead = Kit.Sub("traffic_signal", "signal head", t => t.name == "Head" || t.name == "Head_L1"); sSide = Kit.Sub("traffic_signal", "signal side", t => t.name == "Head_3" || t.name == "Head_3_L1"); string[] n = { "Lamp_G", "Lamp_Y", "Lamp_R" }; for (int i = 0; i < 3; i++) { int q = i; var m = Kit.Sub("traffic_signal", n[q], t => t.name == n[q]); if (m != null && m.lods[0].special.Count > 0) sLamp[i] = m.lods[0].special[0].mesh; } return sPole != null && sArm != null && sHead != null && sSide != null; } }
    public static void AddSignal(Vector3 pole, Vector3 travel, float arm, float[] heads, int group, int phase) => sigs.Add(new Sig { p = pole, rot = Quaternion.LookRotation(travel), arm = arm, heads = heads, group = group, phase = phase });
    static void DrawSignals(Vector3 cp, float q)
    {
        foreach (var s in sigs)
        {
            float d = (s.p - cp).magnitude / q; if (d > 420 || !Kit.Sees(s.p + Vector3.up * 4, 16)) continue; int lod = d < 45 ? 0 : 1; bool sh = d < 70; var tr = Matrix4x4.TRS(s.p, s.rot, Vector3.one); float k = s.arm / 8.07f; Kit.Draw(sPole.lods[lod].opaque, propMat, tr, sh); Kit.Draw(sArm.lods[lod].opaque, propMat, tr * Matrix4x4.Scale(new Vector3(k, 1, 1)), sh); Kit.Draw(sSide.lods[lod].opaque, propMat, tr, sh); var side = tr * Matrix4x4.Translate(new Vector3(-.02f, 3.62f, -.34f) - HEAD); for (int c = 0; c < 3; c++) Kit.Draw(sLamp[c], World.SignalLamp(s.group, s.phase, c), side, false);
            bool dark = Emp.Dark(s.p); foreach (float x in s.heads) { var h = tr * Matrix4x4.Translate(new Vector3(-x, 6.066f + .04f * x / k, HEAD.z) - HEAD); Kit.Draw(sHead.lods[lod].opaque, propMat, h, sh); if (!dark) for (int c = 0; c < 3; c++) Kit.Draw(sLamp[c], World.SignalLamp(s.group, s.phase, c), h, false); }
        }
    }

    // ------------------------------------------------------------------ drawing
    public static void Draw(Camera cam, float night)
    {
        if (kinds.Count == 0) return; propMat.SetVector("_SpecColor", new Vector4(1, .5f, Mathf.Lerp(.02f, 1.1f, night), 0)); var cp = cam.transform.position; float q = new[] { .55f, .8f, 1f, 1.5f }[Gfx.Q]; if (sigs.Count > 0) DrawSignals(cp, q);
        // things that are only seen close up, then palms, trees and lamps which are seen from far away
        Cells(gridNear, CELL, 195 * q, cp, q); Cells(gridFar, FCELL, 900 * Mathf.Min(q, 1.15f), cp, q);
    }
    static void Cells(Dictionary<long, List<int>> g, float cell, float far, Vector3 cp, float q)
    {
        int n = Mathf.CeilToInt(far / cell), cx = Mathf.FloorToInt(cp.x / cell), cz = Mathf.FloorToInt(cp.z / cell); float half = cell * .71f + 12;
        for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++)
            {
                if (x * x + z * z > n * n + 2) continue; if (!g.TryGetValue(((long)(cx + x + 100000) << 32) | (uint)(cz + z + 100000), out var l)) continue; var cc = new Vector3((cx + x + .5f) * cell, 6, (cz + z + .5f) * cell); float cd = new Vector2(cc.x - cp.x, cc.z - cp.z).magnitude; if (cd > half + 20 && !Kit.Sees(cc, half)) continue;
                for (int i = 0; i < l.Count; i++)
                {
                    ref var it = ref inst[l[i]]; if (it.state == 1) continue; var k = kinds[it.kind]; float dx = it.p.x - cp.x, dy = it.p.y - cp.y, dz = it.p.z - cp.z, d2 = dx * dx + dy * dy + dz * dz, lim = k.d2 * q; if (d2 > lim * lim) continue; float d = Mathf.Sqrt(d2) / q; if (d > 14 && (cd <= half + 20 || cell > 50) && !Kit.Sees(it.p + Vector3.up * k.mod.b.center.y, k.mod.b.extents.magnitude + 5)) continue;
                    var mod = it.state == 2 && k.mod.rest != null ? k.mod.rest : k.mod; int lod = d < k.d0 ? 0 : d < k.d1 ? 1 : 2; var L = mod.lods[lod]; bool sh = k.shadow && d < (k.leaf ? 150 : 48);
                    Kit.Draw(L.opaque, propMat, it.m, sh); Kit.Draw(L.glass, Kit.glassMat, it.m, false); for (int s = 0; s < L.special.Count; s++) { var sp = L.special[s]; if (sp.mat[0] == 'L' && sp.mat[1] == 'a') continue; Kit.Draw(sp.mesh, sp.mat == "BillboardFace" ? propMat : sp.m ? sp.m : sp.m = Leaf(sp.mat, k), it.m, sh); }
                }
            }
    }
    // ------------------------------------------------------------------ collisions
    public static void Tick(float dt)
    {
        if (kinds.Count == 0) return; var pp = Game.I.PlayerPos; colT -= dt;
        if (colT <= 0)
        {
            colT = .25f; const float RAD = 64; int c0 = Mathf.FloorToInt((pp.x - RAD) / CELL), c1 = Mathf.FloorToInt((pp.x + RAD) / CELL), z0 = Mathf.FloorToInt((pp.z - RAD) / CELL), z1 = Mathf.FloorToInt((pp.z + RAD) / CELL); tmp.Clear(); foreach (var kv in cols) if ((inst[kv.Key].p - pp).sqrMagnitude > (RAD + 12) * (RAD + 12) || inst[kv.Key].state != 0) tmp.Add(kv.Key); foreach (int id in tmp) Free(id);
            for (int x = c0; x <= c1; x++) for (int z = z0; z <= z1; z++) if (grid.TryGetValue(((long)(x + 100000) << 32) | (uint)(z + 100000), out var l)) foreach (int id in l) { if (inst[id].state != 0 || cols.ContainsKey(id) || kinds[inst[id].kind].shape == 0) continue; if ((inst[id].p - pp).sqrMagnitude < RAD * RAD) Make(id); }
        }
        // broken street furniture is replaced once nobody is around to see it
        restT -= dt; if (restT <= 0) { restT = 4; for (int i = brokenIds.Count - 1; i >= 0; i--) { int id = brokenIds[i]; if (Time.time - inst[id].brokenAt > 70 && (inst[id].p - pp).sqrMagnitude > 260 * 260) { inst[id].state = 0; brokenIds.RemoveAt(i); if (inst[id].lamp >= 0) Lamp(inst[id].lamp, true); } } }
        for (int i = geysers.Count - 1; i >= 0; i--)
        {
            var g = geysers[i]; if (Time.time > g.t) { geysers.RemoveAt(i); continue; } if ((g.p - pp).sqrMagnitude > 160 * 160) continue; float k = Mathf.Clamp01((g.t - Time.time) / 4); for (int q = 0; q < 3; q++) Fx.Water(g.p + Random.insideUnitSphere * .08f, (Vector3.up * Random.Range(8.5f, 11.5f) + Random.insideUnitSphere * .9f) * (.4f + .6f * k), Random.Range(.35f, .7f));
            foreach (var c in Car.all) if (c && c.rb && !c.rb.isKinematic && (c.transform.position - g.p).sqrMagnitude < 5) c.rb.AddForceAtPosition(Vector3.up * 5200 * k * dt / Time.fixedDeltaTime * .4f, g.p); var pl = Game.I.player; if (pl && !pl.InCar && !pl.IsDown && (pl.transform.position - g.p).sqrMagnitude < .7f) pl.Launch(Vector3.up * 7.5f);
        }
    }
    static readonly List<int> tmp = new List<int>(), brokenIds = new List<int>(); static readonly List<Vector3> lampHome = new List<Vector3>();
    static void Lamp(int first, bool on) { for (int j = first; j < first + 1 && j < World.lampLights.Count; j++) { while (lampHome.Count <= j) lampHome.Add(World.lampLights[lampHome.Count]); World.lampLights[j] = on ? lampHome[j] : new Vector3(0, -5000, 0); } }
    static void Make(int id)
    {
        var k = kinds[inst[id].kind]; var c = pool.Count > 0 ? pool.Pop() : New(); c.id = id; c.go.SetActive(true); var m = inst[id].m; c.go.transform.SetPositionAndRotation(inst[id].p, m.rotation); float s = m.lossyScale.x; Collider act;
        if (k.shape == 1) { c.cap.enabled = true; c.box.enabled = false; c.cap.radius = k.r * s; c.cap.height = Mathf.Max(k.h * s, k.r * 2.1f); c.cap.center = new Vector3(0, k.h * s * .5f, 0); act = c.cap; }
        else { c.box.enabled = true; c.cap.enabled = false; if (k.name == "bus_stop") { c.box.center = new Vector3(k.boxC.x, k.boxC.y, k.boxC.z + k.boxS.z * .42f) * s; c.box.size = new Vector3(k.boxS.x, k.boxS.y, .16f) * s; } else { c.box.center = k.boxC * s; c.box.size = k.boxS * (s * .96f); } act = c.box; }
        cols[id] = c; byCol[act] = id;
    }
    static Col New() { var go = new GameObject("prop") { layer = Game.LProp }; go.transform.SetParent(root, false); var c = new Col { go = go, cap = go.AddComponent<CapsuleCollider>(), box = go.AddComponent<BoxCollider>() }; return c; }
    static void Free(int id) { if (!cols.TryGetValue(id, out var c)) return; byCol.Remove(c.cap); byCol.Remove(c.box); c.go.SetActive(false); cols.Remove(id); pool.Push(c); }
    public static bool Is(Collider c) => byCol.ContainsKey(c);
    // A vehicle ran into something. Returns the share of its speed it loses if the thing gave way, or -1 if it stood firm.
    public static float Hit(Collider col, Vector3 vel, Vector3 at, Collider carCol, float carMass, bool tank = false)
    {
        if (!byCol.TryGetValue(col, out int id)) return -1; var k = kinds[inst[id].kind]; float sp = vel.magnitude; if (tank) { if (k.name == "billboard") return -1; if (sp < 2) vel = (vel.sqrMagnitude > .01f ? vel.normalized : (inst[id].p - at).normalized) * 2; sp = vel.magnitude; BreakIt(id, vel, at, carCol); return .03f; } if (k.mode == 0 || sp < k.brk) return -1; BreakIt(id, vel, at, carCol); float e = k.mass * sp * .55f / (carMass + k.mass) / Mathf.Max(sp, 1) + k.mass * 55f / (carMass * Mathf.Max(sp * sp, 1)); return Mathf.Clamp(e, .004f, .5f);
    }
    public static bool Nearest(string n, Vector3 p, out Vector3 at) { at = p; if (!kindIx.TryGetValue(n, out int k)) return false; float bd = 1e9f; for (int i = 0; i < count; i++) if (inst[i].kind == k && inst[i].state == 0) { float d = (inst[i].p - p).sqrMagnitude; if (d < bd) { bd = d; at = inst[i].p; } } return bd < 1e8f; }
    // a bullet: light things jump, hydrants spring a leak, lamps go out
    public static void Shot(Collider col, Vector3 at, Vector3 dir, float dmg)
    {
        if (!byCol.TryGetValue(col, out int id)) return; var k = kinds[inst[id].kind]; if (k.mode == 0) return; if (k.mass < 45 && Random.value < dmg / (12 + k.mass * 2.2f) || k.name == "fire_hydrant" && Random.value < dmg * .006f) BreakIt(id, dir * Mathf.Clamp(dmg * 1.4f / Mathf.Max(4, k.mass) * 4, 1.2f, 7), at, null);
    }
    // someone on foot walks into it
    public static void Push(Collider col, Vector3 vel, Vector3 at) { if (!byCol.TryGetValue(col, out int id)) return; var k = kinds[inst[id].kind]; if (k.mode != 0 && k.mass <= 20 && k.brk <= 1.7f && vel.magnitude > 2.6f) BreakIt(id, vel * .55f, at, null); }
    static readonly Collider[] blast = new Collider[64];
    public static void Blast(Vector3 p, float r) { int n = Physics.OverlapSphereNonAlloc(p, r, blast, 1 << Game.LProp, QueryTriggerInteraction.Ignore); for (int i = 0; i < n; i++) if (byCol.TryGetValue(blast[i], out int id) && kinds[inst[id].kind].mode > 0) { var d = inst[id].p - p; float k = 1 - Mathf.Clamp01(d.magnitude / r); BreakIt(id, (d.normalized + Vector3.up * .5f) * (4 + 12 * k), inst[id].p + Vector3.up * .4f, null); } }
    static void BreakIt(int id, Vector3 vel, Vector3 at, Collider carCol)
    {
        ref var it = ref inst[id]; var k = kinds[it.kind]; Broken++; bool snap = k.mode == 2 && k.mod.brk != null; it.state = (byte)(snap ? 2 : 1); it.brokenAt = Time.time; brokenIds.Add(id); Free(id); var mod = snap ? k.mod.brk : k.mod; var b = mod.b;
        var go = new GameObject("broken " + k.name) { layer = Game.LRag }; go.transform.SetPositionAndRotation(it.p, it.m.rotation); go.transform.localScale = it.m.lossyScale; var L = mod.lods[0]; void Piece(Mesh m, Material mat) { if (!m) return; var c = new GameObject("part") { layer = Game.LRag }; c.transform.SetParent(go.transform, false); c.AddComponent<MeshFilter>().sharedMesh = m; c.AddComponent<MeshRenderer>().sharedMaterial = mat; } Piece(L.opaque, propMat); Piece(L.glass, Kit.glassMat); foreach (var s in L.special) Piece(s.mesh, s.mat.StartsWith("Lamp") || s.mat == "BillboardFace" ? propMat : Leaf(s.mat, k));
        bool tall = b.size.y > b.size.x * 2.2f && b.size.y > 1.6f; if (tall) { var c = go.AddComponent<CapsuleCollider>(); c.radius = Mathf.Max(.06f, Mathf.Min(k.r > 0 ? k.r : .1f, .2f)); c.height = b.size.y * .96f; c.center = new Vector3(0, b.center.y, 0); if (b.size.x > 1.2f) { var h = go.AddComponent<BoxCollider>(); h.center = new Vector3(b.center.x, b.max.y - .25f, b.center.z); h.size = new Vector3(b.size.x, .3f, Mathf.Max(.15f, b.size.z * .6f)); } } else { var c = go.AddComponent<BoxCollider>(); c.center = b.center; c.size = Vector3.Max(b.size * .94f, Vector3.one * .06f); }
        if (carCol) foreach (var c in go.GetComponents<Collider>()) Physics.IgnoreCollision(c, carCol);
        var rb = go.AddComponent<Rigidbody>(); rb.mass = k.mass > 0 ? Mathf.Max(2, k.mass) : k.leaf ? 600 : 120; rb.angularDamping = .25f; float sp = vel.magnitude; var dir = vel / Mathf.Max(sp, .01f);
        if (tall && (k.name == "street_lamp" || k.mode == 0)) { rb.linearVelocity = dir * sp * .35f + Vector3.up * .8f; rb.angularVelocity = Vector3.Cross(Vector3.up, dir) * -Mathf.Clamp(sp * .10f, .5f, 2.2f); }      // knocked out at the foot, the top falls back over the car
        else { rb.linearVelocity = dir * sp * Random.Range(.75f, 1.05f) + Vector3.up * Random.Range(.08f, .22f) * sp; rb.angularVelocity = Random.insideUnitSphere * Mathf.Clamp(sp * .5f, 1, 9); }
        Object.Destroy(go, 60); Fx.Scrape(at, -dir, Mathf.Clamp(sp, 4, 20)); Sfx.At(k.mass > 100 ? Sfx.Crash : Sfx.Clang, at, Mathf.Clamp01(.3f + sp / 25f), Random.Range(.8f, 1.15f), 110);
        if (L.glass) Fx.Glass(new Bounds(it.p + Vector3.up * b.center.y, b.size), dir, vel * .4f);
        if (k.name == "fire_hydrant") { geysers.Add((it.p + Vector3.up * .25f, Time.time + 38)); Feet.Spill(it.p + Vector3.right * 1.2f, 3.4f); Sfx.At(Sfx.Hiss, it.p, 1, .7f, 90); { var gs = new GameObject("geyser sound"); gs.transform.position = it.p + Vector3.up; Sfx.Loop(gs, Sfx.Hydrant, .9f, 70); Object.Destroy(gs, 37); } } if (it.lamp >= 0) Lamp(it.lamp, false); if (k.name.StartsWith("palm") || k.leaf) Fx.Dust(at, Vector3.up, 1, .3f);
    }
}
