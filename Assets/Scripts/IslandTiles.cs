using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

// The player's own island map (made in Blender, packed by Tools/island_split.py, island_pack.py and island_ship.py): 250 m tiles in
// three levels of detail streamed in around the camera, ground to stand and drive on around every player, the desert and coast ring
// around the city and the ocean. The old city keeps its roads, pavements and shops as data (traffic, people and missions use them)
// but is not drawn and does not collide while the island is on.
public static class IslandTiles
{
    [Serializable] public class Sec { public int nv, ni, raw, off, len; public float[] lo, hi; public bool Has => nv > 0 && ni > 0; }
    [Serializable] public class CellRow { public int x, z, tris; public float ox, oz; public Sec l0, l1, l2, col; }
    [Serializable] public class TerRow { public int k; public float ox, oz; public Sec s, col; }
    [Serializable] public class Runway { public string name; public float[] a, b; public float w; }
    [Serializable] public class Index { public CellRow[] cells; public TerRow[] terrain; public Runway[] runways; public float[] tower; public float ocean; }

    public static Index index; public static bool On; public static float Ocean = -11; static string dir; static Material mat; static Transform root;
    class Cell
    {
        public CellRow row; public Vector3 o; public Bounds b; public readonly Mesh[] lod = new Mesh[3]; public readonly GameObject[] go = new GameObject[3]; public readonly bool[] busy = new bool[3];
        public int shown = -1; public Mesh col; public MeshCollider mc; public bool colBusy; public float dCam, dNear;
        public Sec S(int l) => l == 0 ? row.l0 : l == 1 ? row.l1 : row.l2;
    }
    static Cell[] cells; static readonly Dictionary<long, Cell> byKey = new Dictionary<long, Cell>();
    // finished background work, put into the scene on the main thread (a few per frame)
    struct Done { public Cell c; public int lod; public Mesh.MeshDataArray data; public bool col; public Mesh baked; public Exception err; }
    static readonly Queue<Done> done = new Queue<Done>(); static readonly object gate = new object(); static int running; static float tickT;
    public static int Loaded0, Loaded1, Colliders, Errors; public static float R0 = 280, R1 = 950, RC = 430;
    static bool smallNormals = true;
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
    public static bool Available { get { var d = Path.Combine(Application.streamingAssetsPath, "Island"); return File.Exists(Path.Combine(d, "index.json")) && Directory.Exists(Path.Combine(d, "tiles")); } }

    // ------------------------------------------------------------------ start
    public static bool Init(Material m, Transform parent)
    {
        if (!Available || !m) return false;
        var t0 = Time.realtimeSinceStartup; dir = Path.Combine(Application.streamingAssetsPath, "Island"); index = JsonUtility.FromJson<Index>(File.ReadAllText(Path.Combine(dir, "index.json"))); Ocean = index.ocean != 0 ? index.ocean : -11;
        if (!Globals()) { Debug.LogWarning("[ISLAND] textures missing"); return false; }
        mat = m; root = new GameObject("Island").transform; root.SetParent(parent, false); On = true; Quality();
        cells = new Cell[index.cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            var r = index.cells[i]; var c = new Cell { row = r, o = new Vector3(r.ox, 0, r.oz) }; var s = r.l0.Has ? r.l0 : r.l1;
            c.b = s.lo != null && s.lo.Length == 3 ? new Bounds(c.o + (new Vector3(s.lo[0], s.lo[1], s.lo[2]) + new Vector3(s.hi[0], s.hi[1], s.hi[2])) * .5f, new Vector3(s.hi[0] - s.lo[0], s.hi[1] - s.lo[1], s.hi[2] - s.lo[2]) + Vector3.one) : new Bounds(c.o, new Vector3(250, 400, 250));
            cells[i] = c; byKey[Key(r.x, r.z)] = c;
        }
        Terrain(); OceanPlane();
        // the far version of everything at once, so the whole island is there from the first frame
        foreach (var c in cells) if (c.row.l2.Has) Load(c, 2);
        Pump(true); Debug.Log($"[ISLAND] {cells.Length} tiles, far level ready in {Time.realtimeSinceStartup - t0:0.0}s, errors {Errors}");
        return true;
    }
    public static void Quality() { int q = Gfx.Q; R0 = new[] { 170f, 230f, 280f, 360f }[q]; R1 = new[] { 620f, 800f, 950f, 1300f }[q]; }

    static bool Globals()
    {
        Texture Arr(string n) => Resources.Load<Texture2DArray>("Island/" + n);
        var aB = Arr("islA_bc"); if (!aB) return false;
        Shader.SetGlobalTexture("_IslABc", aB); Shader.SetGlobalTexture("_IslAN", Arr("islA_n")); Shader.SetGlobalTexture("_IslAO", Arr("islA_o"));
        Shader.SetGlobalTexture("_IslBBc", Arr("islB_bc")); Shader.SetGlobalTexture("_IslBN", Arr("islB_n")); Shader.SetGlobalTexture("_IslBO", Arr("islB_o"));
        var e = Arr("islE"); if (e) Shader.SetGlobalTexture("_IslE", e);
        var js = Resources.Load<TextAsset>("Island/materials"); var M = new Vector4[512]; var T = new Vector4[512];
        if (js) { var tb = JsonUtility.FromJson<MatTable>(js.text); for (int i = 0; i < tb.rows.Length && i < 512; i++) { var r = tb.rows[i]; M[i] = new Vector4(r.a, r.s, r.g, r.e); T[i] = new Vector4(r.r, r.gr, r.b, r.rough); names[i] = r.name; } }
        Shader.SetGlobalVectorArray("_IslMat", M); Shader.SetGlobalVectorArray("_IslTint", T); return true;
    }
    [Serializable] class MatRow { public float a, s, g, e, r, gr, b, rough; public string name; }
    [Serializable] class MatTable { public MatRow[] rows; }
    static readonly string[] names = new string[512];
    public static string MaterialName(int id) => id >= 0 && id < 512 ? names[id] : null;

    static void Terrain()
    {
        var path = Path.Combine(dir, "terrain.bin"); if (!File.Exists(path) || index.terrain == null) return; var all = File.ReadAllBytes(path);
        var detN = Resources.Load<Texture2D>("Island/ter/ter_detail_N"); var detO = Resources.Load<Texture2D>("Island/ter/ter_detail_ORM");
        foreach (var t in index.terrain)
        {
            var raw = Inflate(all, t.s.off, t.s.len, t.s.raw); var mesh = Build(raw, t.s, false, $"Terrain {t.k:00}"); var o = new Vector3(t.ox, 0, t.oz);
            var tm = new Material(mat) { name = "Island terrain " + t.k }; tm.EnableKeyword("_TERRAIN"); tm.SetTexture("_Base", Resources.Load<Texture2D>($"Island/ter/ter_sector{t.k:00}_BC")); tm.SetTexture("_DetN", detN); tm.SetTexture("_DetO", detO);
            var go = new GameObject("Terrain " + t.k); go.transform.SetParent(root, false); go.transform.position = o; go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = tm; mr.shadowCastingMode = ShadowCastingMode.Off;
            if (t.col != null && t.col.Has) { var cr = Inflate(all, t.col.off, t.col.len, t.col.raw); var cm = BuildCol(cr, t.col, "Terrain col " + t.k); var cg = new GameObject("Terrain col " + t.k); cg.transform.SetParent(root, false); cg.transform.position = o; cg.AddComponent<MeshCollider>().sharedMesh = cm; }
        }
    }
    public static Transform OceanT;
    static void OceanPlane()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Plane); go.name = "Ocean"; UnityEngine.Object.Destroy(go.GetComponent<Collider>()); go.transform.SetParent(root, false);
        go.transform.position = new Vector3(0, Ocean, 0); go.transform.localScale = new Vector3(9000, 1, 9000); var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = Mats.Water(false); r.shadowCastingMode = ShadowCastingMode.Off; OceanT = go.transform;
    }

    // ------------------------------------------------------------------ streaming
    static readonly List<Vector3> anchors = new List<Vector3>();
    public static void Tick(float dt)
    {
        if (!On) return; Pump(false); if ((tickT -= dt) > 0) return; tickT = .2f;
        var G = Game.I; if (!G || !G.cam) return; var cam = G.cam.transform.position; anchors.Clear(); anchors.Add(G.started && G.player ? G.PlayerPos : cam); anchors.Add(cam);
        if (Online.On) foreach (var k in Online.OthersAt()) anchors.Add(k);
        float hb = Mathf.Max(0, cam.y - 60) * .6f;      // high up, more of the detailed island
        foreach (var c in cells)
        {
            c.dCam = Flat(c.b, cam); float dn = 1e9f; foreach (var a in anchors) dn = Mathf.Min(dn, Flat(c.b, a)); c.dNear = dn;
            int want = c.dCam < R0 + hb * .4f ? 0 : c.dCam < R1 + hb ? 1 : 2;
            for (int l = want; l <= 2; l++) if (!c.lod[l] && !c.busy[l] && c.S(l).Has && running < 6) { Load(c, l); break; }
            int show = -1; for (int l = want; l <= 2; l++) if (c.lod[l]) { show = l; break; }
            if (show < 0) for (int l = want - 1; l >= 0; l--) if (c.lod[l]) { show = l; break; }
            Show(c, show);
            // free what is far again
            if (c.lod[0] && c.dCam > R0 + 160 + hb && c.shown != 0) Free(c, 0); if (c.lod[1] && c.dCam > R1 + 260 + hb && c.shown != 1) Free(c, 1);
            if (c.dNear < RC && !c.mc && !c.colBusy && c.row.col.Has && running < 8) LoadCol(c);
            else if (c.mc && c.dNear > RC + 140) { UnityEngine.Object.Destroy(c.mc.gameObject); UnityEngine.Object.Destroy(c.col); c.mc = null; c.col = null; Colliders--; }
        }
    }
    static float Flat(Bounds b, Vector3 p) { float dx = Mathf.Max(0, Mathf.Abs(p.x - b.center.x) - b.extents.x), dz = Mathf.Max(0, Mathf.Abs(p.z - b.center.z) - b.extents.z); return Mathf.Sqrt(dx * dx + dz * dz); }
    static void Show(Cell c, int l)
    {
        if (c.shown == l) return;
        for (int i = 0; i < 3; i++) if (c.go[i]) c.go[i].SetActive(i == l);
        c.shown = l;
    }
    static void Free(Cell c, int l) { if (c.go[l]) UnityEngine.Object.Destroy(c.go[l]); if (c.lod[l]) UnityEngine.Object.Destroy(c.lod[l]); c.go[l] = null; c.lod[l] = null; if (l == 0) Loaded0--; else if (l == 1) Loaded1--; }

    static string TilePath(CellRow r) => Path.Combine(dir, "tiles", $"{r.x}_{r.z}.tile");
    static byte[] Read(CellRow r, Sec s) { using (var f = new FileStream(TilePath(r), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)) { f.Seek(s.off, SeekOrigin.Begin); var b = new byte[s.len]; int got = 0; while (got < s.len) { int n = f.Read(b, got, s.len - got); if (n <= 0) break; got += n; } return b; } }
    static byte[] Inflate(byte[] src, int off, int len, int raw)
    {
        var o = new byte[raw]; using (var ms = new MemoryStream(src, off, len)) using (var z = new DeflateStream(ms, CompressionMode.Decompress)) { int got = 0; while (got < raw) { int n = z.Read(o, got, raw - got); if (n <= 0) break; got += n; } }
        return o;
    }
    static VertexAttributeDescriptor[] Layout(bool small) => small
        ? new[] { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4, 1), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm16, 2, 1) }
        : new[] { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, 1), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm16, 2, 1) };
    // the tile layout: positions (12 bytes a vertex), then normal snorm8x4 + uv float2 + id unorm16x2 (16 bytes), then the indices
    // the simpler versions sometimes pull a corner far out (a needle into the sky): triangles that leave the full version's box, or are
    // long thin slivers standing up, are dropped (their corners made the same)
    static void Needles(byte[] raw, int nv, int ni, bool big, Sec keep)
    {
        float y0 = keep.lo[1] - 1, y1 = keep.hi[1] + 1, x0 = keep.lo[0] - 2, x1 = keep.hi[0] + 2, z0 = keep.lo[2] - 2, z1 = keep.hi[2] + 2; int ib = nv * 28;
        Vector3 P(int i) => new Vector3(BitConverter.ToSingle(raw, i * 12), BitConverter.ToSingle(raw, i * 12 + 4), BitConverter.ToSingle(raw, i * 12 + 8));
        int I(int k) => big ? BitConverter.ToInt32(raw, ib + k * 4) : BitConverter.ToUInt16(raw, ib + k * 2);
        void Kill(int k) { int a = I(k); for (int j = 1; j < 3; j++) { if (big) { var b = BitConverter.GetBytes(a); Buffer.BlockCopy(b, 0, raw, ib + (k + j) * 4, 4); } else { raw[ib + (k + j) * 2] = (byte)(a & 255); raw[ib + (k + j) * 2 + 1] = (byte)(a >> 8); } } }
        for (int k = 0; k + 2 < ni; k += 3)
        {
            Vector3 a = P(I(k)), b = P(I(k + 1)), c = P(I(k + 2)); bool out_ = false;
            foreach (var v in new[] { a, b, c }) if (v.y < y0 || v.y > y1 || v.x < x0 || v.x > x1 || v.z < z0 || v.z > z1) { out_ = true; break; }
            if (!out_)
            {
                float dy = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y)); if (dy < 12) continue;
                float L = Mathf.Max((a - b).sqrMagnitude, Mathf.Max((b - c).sqrMagnitude, (c - a).sqrMagnitude)), area = Vector3.Cross(b - a, c - a).magnitude * .5f;
                if (area / Mathf.Max(L, 1e-4f) > .02f) continue;
            }
            Kill(k);
        }
    }
    static void Fill(Mesh.MeshData md, byte[] raw, Sec s, bool small, Sec keep = null)
    {
        int nv = s.nv, ni = s.ni; bool big = nv >= 65536; md.SetVertexBufferParams(nv, Layout(small)); md.SetIndexBufferParams(ni, big ? IndexFormat.UInt32 : IndexFormat.UInt16);
        var v0 = md.GetVertexData<byte>(0); NativeArray<byte>.Copy(raw, 0, v0, 0, nv * 12);
        var v1 = md.GetVertexData<byte>(1);
        if (small) NativeArray<byte>.Copy(raw, nv * 12, v1, 0, nv * 16);
        else
        {
            // normals widened to floats: 24 bytes a vertex
            var tmp = new byte[nv * 24]; int src = nv * 12;
            for (int i = 0; i < nv; i++)
            {
                int a = src + i * 16, b = i * 24;
                for (int k = 0; k < 3; k++) { float f = (sbyte)raw[a + k] / 127f; var fb = BitConverter.GetBytes(f); Buffer.BlockCopy(fb, 0, tmp, b + k * 4, 4); }
                Buffer.BlockCopy(raw, a + 4, tmp, b + 12, 12);
            }
            NativeArray<byte>.Copy(tmp, 0, v1, 0, tmp.Length);
        }
        if (keep != null) Needles(raw, nv, ni, big, keep);
        var ib = md.GetIndexData<byte>(); NativeArray<byte>.Copy(raw, nv * 28, ib, 0, ni * (big ? 4 : 2));
        md.subMeshCount = 1; var lo = s.lo != null && s.lo.Length == 3 ? new Vector3(s.lo[0], s.lo[1], s.lo[2]) : Vector3.one * -150; var hi = s.hi != null && s.hi.Length == 3 ? new Vector3(s.hi[0], s.hi[1], s.hi[2]) : Vector3.one * 150;
        md.SetSubMesh(0, new SubMeshDescriptor(0, ni) { bounds = new Bounds((lo + hi) * .5f, hi - lo), vertexCount = nv }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
    }
    static void FillCol(Mesh.MeshData md, byte[] raw, Sec s)
    {
        int nv = s.nv, ni = s.ni; bool big = nv >= 65536; md.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0)); md.SetIndexBufferParams(ni, big ? IndexFormat.UInt32 : IndexFormat.UInt16);
        NativeArray<byte>.Copy(raw, 0, md.GetVertexData<byte>(0), 0, nv * 12); NativeArray<byte>.Copy(raw, nv * 12, md.GetIndexData<byte>(), 0, ni * (big ? 4 : 2));
        md.subMeshCount = 1; md.SetSubMesh(0, new SubMeshDescriptor(0, ni), MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
    }
    static Mesh Build(byte[] raw, Sec s, bool col, string name)
    {
        var arr = Mesh.AllocateWritableMeshData(1);
        try { if (col) FillCol(arr[0], raw, s); else Fill(arr[0], raw, s, smallNormals); }
        catch (Exception e) { if (!col && smallNormals) { smallNormals = false; Debug.LogWarning("[ISLAND] small normals refused, using floats: " + e.Message); arr.Dispose(); return Build(raw, s, col, name); } throw; }
        var m = new Mesh { name = name }; Mesh.ApplyAndDisposeWritableMeshData(arr, m, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers); m.RecalculateBounds(); return m;
    }
    static Mesh BuildCol(byte[] raw, Sec s, string name) => Build(raw, s, true, name);

    static void Load(Cell c, int l)
    {
        var s = c.S(l); if (!s.Has) return; c.busy[l] = true; running++; var arr = Mesh.AllocateWritableMeshData(1); bool small = smallNormals;
        Task.Run(() =>
        {
            var d = new Done { c = c, lod = l, data = arr };
            try { var raw = Inflate(Read(c.row, s), 0, s.len, s.raw); Fill(arr[0], raw, s, small, l > 0 && c.row.l0.Has && c.row.l0.lo != null && c.row.l0.lo.Length == 3 ? c.row.l0 : null); }
            catch (Exception e) { d.err = e; }
            lock (gate) done.Enqueue(d);
        });
    }
    static void LoadCol(Cell c)
    {
        var s = c.row.col; c.colBusy = true; running++; var arr = Mesh.AllocateWritableMeshData(1);
        Task.Run(() =>
        {
            var d = new Done { c = c, col = true, data = arr };
            try { var raw = Inflate(Read(c.row, s), 0, s.len, s.raw); FillCol(arr[0], raw, s); }
            catch (Exception e) { d.err = e; }
            lock (gate) done.Enqueue(d);
        });
    }
    // what the background has finished: meshes into the scene, collision meshes cooked on a worker and then attached
    static readonly Queue<(Cell c, Mesh m)> cooked = new Queue<(Cell, Mesh)>();
    static void Pump(bool all)
    {
        int budget = all ? int.MaxValue : 3; float until = Time.realtimeSinceStartup + (all ? 600 : .004f);
        while (true)
        {
            if (all) { lock (gate) { if (done.Count == 0 && running == 0) break; } if (done.Count == 0) { System.Threading.Thread.Sleep(2); continue; } }
            Done d; lock (gate) { if (done.Count == 0) break; d = done.Dequeue(); }
            running--; var c = d.c;
            if (d.err != null)
            {
                d.data.Dispose(); Errors++; if (Errors < 6) Debug.LogWarning($"[ISLAND] tile {c.row.x}_{c.row.z} {(d.col ? "col" : "l" + d.lod)}: {d.err.Message}");
                if (d.col) c.colBusy = false; else c.busy[d.lod] = false; continue;
            }
            if (d.col)
            {
                var m = new Mesh { name = $"col {c.row.x}_{c.row.z}" }; Mesh.ApplyAndDisposeWritableMeshData(d.data, m, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers); m.RecalculateBounds();
                var id = m.GetEntityId(); running++; Task.Run(() => { try { Physics.BakeMesh(id, false); } catch (Exception) { } lock (gate) cooked.Enqueue((c, m)); });
            }
            else
            {
                var m = new Mesh { name = $"isl {c.row.x}_{c.row.z} l{d.lod}" }; Mesh.ApplyAndDisposeWritableMeshData(d.data, m, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers); m.RecalculateBounds(); m.UploadMeshData(true);
                var go = new GameObject(m.name); go.transform.SetParent(root, false); go.transform.position = c.o; go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                mr.shadowCastingMode = d.lod == 2 ? ShadowCastingMode.Off : ShadowCastingMode.On; mr.receiveShadows = true; mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes; go.SetActive(false);
                c.lod[d.lod] = m; c.go[d.lod] = go; c.busy[d.lod] = false; if (d.lod == 0) Loaded0++; else if (d.lod == 1) Loaded1++; c.shown = -2;
                if (all && d.lod == 2) Show(c, 2);
            }
            if (--budget <= 0 || Time.realtimeSinceStartup > until) break;
        }
        while (true)
        {
            (Cell c, Mesh m) k; lock (gate) { if (cooked.Count == 0) break; k = cooked.Dequeue(); }
            running--; var c = k.c; c.colBusy = false;
            if (c.dNear > RC + 140 && !all) { UnityEngine.Object.Destroy(k.m); continue; }
            var go = new GameObject(k.m.name); go.transform.SetParent(root, false); go.transform.position = c.o; go.layer = 0; c.mc = go.AddComponent<MeshCollider>(); c.mc.sharedMesh = k.m; c.col = k.m; Colliders++;
            if (!all && Time.realtimeSinceStartup > until + .004f) break;
        }
    }
    // ground to stand on all around this point (start, teleports): waits for it
    public static void Ready(Vector3 p, float r)
    {
        if (!On) return; var t0 = Time.realtimeSinceStartup;
        foreach (var c in cells) { c.dNear = Mathf.Min(c.dNear, Flat(c.b, p)); if (Flat(c.b, p) < r && !c.mc && !c.colBusy && c.row.col.Has) LoadCol(c); }
        while (Time.realtimeSinceStartup - t0 < 20)
        {
            Pump(false); bool all = true; foreach (var c in cells) if (Flat(c.b, p) < r && c.row.col.Has && !c.mc) { all = false; break; }
            if (all) break; System.Threading.Thread.Sleep(3);
        }
        Debug.Log($"[ISLAND] ground ready around {p} in {Time.realtimeSinceStartup - t0:0.00}s, colliders {Colliders}");
    }
    // the island's surface right here, from the colliders (or the old city's ground if nothing is loaded there yet)
    public static bool Ground(Vector3 p, out float y, float up = 60)
    {
        y = 0; if (!Physics.Raycast(new Vector3(p.x, p.y + up, p.z), Vector3.down, out var h, up + 200, 1, QueryTriggerInteraction.Ignore)) return false; y = h.point.y; return true;
    }
    public static int Cells => cells?.Length ?? 0; public static Transform Root => root;
}
