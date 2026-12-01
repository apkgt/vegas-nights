using System.Collections.Generic;
using UnityEngine;

// Faces that talk: Tools/mouth_shapes.py worked out how the skin around the mouth moves; here that becomes blend shapes of the people
// models (jaw open, lips wide, lips round), and Mouth moves them to the sound of the voice. Behind the lips sit a dark palate and teeth.
public static class MouthRig
{
    public struct Info { public bool ok; public Vector3 seam, fwd, up; public float hw, scale; public int open, wide, round; }
    static readonly string[] NAMES = { "human_m", "human_m2", "human_f", "human_f2" }; static readonly Mesh[] made = new Mesh[4]; static readonly Info[] infos = new Info[4]; public static string Report = "";
    public static Info Of(int v) => v >= 0 && v < 4 ? infos[v] : default;
    public static Mesh For(int v, Mesh src)
    {
        if (v < 0 || v > 3 || !src) return src; if (made[v]) return made[v]; made[v] = src; var ta = Resources.Load<TextAsset>("People/" + NAMES[v] + "_mouth"); if (!ta || !src.isReadable) return src;
        var b = ta.bytes; var f = new float[b.Length / 4]; System.Buffer.BlockCopy(b, 0, f, 0, f.Length * 4); int n = Mathf.RoundToInt(f[0]); const int H = 11; if (f.Length < H + n * 12) return src; Vector3 bmin = new Vector3(f[1], f[2], f[3]), bmax = new Vector3(f[4], f[5], f[6]); var V = src.vertices; Vector3 umin = V[0], umax = V[0]; foreach (var q in V) { umin = Vector3.Min(umin, q); umax = Vector3.Max(umax, q); }
        // the model file was turned and scaled on import: find out how by comparing sizes and then positions
        Vector3 be = bmax - bmin, ue = umax - umin; int[] Rank(Vector3 e) { var r = new[] { 0, 1, 2 }; System.Array.Sort(r, (x, y) => e[y].CompareTo(e[x])); return r; } var rb = Rank(be); var ru = Rank(ue); var axis = new int[3]; for (int i = 0; i < 3; i++) axis[rb[i]] = ru[i]; float s = ue[ru[0]] / be[rb[0]], cell = .0012f * s;
        var grid = new Dictionary<Vector3Int, List<int>>(); Vector3Int Cell(Vector3 q) => new Vector3Int(Mathf.FloorToInt(q.x / cell), Mathf.FloorToInt(q.y / cell), Mathf.FloorToInt(q.z / cell)); for (int i = 0; i < V.Length; i++) { var k = Cell(V[i]); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i); }
        Vector3 sg = Vector3.one; Vector3 Pt(Vector3 p) { var o = Vector3.zero; for (int i = 0; i < 3; i++) { int a = axis[i]; o[a] = sg[i] > 0 ? umin[a] + (p[i] - bmin[i]) * s : umax[a] - (p[i] - bmin[i]) * s; } return o; } Vector3 Dir(Vector3 d) { var o = Vector3.zero; for (int i = 0; i < 3; i++) o[axis[i]] = d[i] * sg[i] * s; return o; }
        var hits = new List<int>(); void Near(Vector3 q) { hits.Clear(); var c = Cell(q); float tol = .0004f * s; for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (grid.TryGetValue(c + new Vector3Int(x, y, z), out var l)) foreach (int i in l) if ((V[i] - q).sqrMagnitude < tol * tol) hits.Add(i); }
        Vector3 R3(int at) => new Vector3(f[at], f[at + 1], f[at + 2]); int best = -1; var bs = sg; for (int m = 0; m < 8; m++) { sg = new Vector3((m & 1) > 0 ? -1 : 1, (m & 2) > 0 ? -1 : 1, (m & 4) > 0 ? -1 : 1); int ok = 0; for (int i = 0; i < n; i += 5) { Near(Pt(R3(H + i * 12))); if (hits.Count > 0) ok++; } if (ok > best) { best = ok; bs = sg; } } sg = bs;
        var dO = new Vector3[V.Length]; var dW = new Vector3[V.Length]; var dR = new Vector3[V.Length]; int found = 0; for (int i = 0; i < n; i++) { int at = H + i * 12; Near(Pt(R3(at))); if (hits.Count == 0) continue; found++; var o = Dir(R3(at + 3)); var w = Dir(R3(at + 6)); var r = Dir(R3(at + 9)); foreach (int k in hits) { dO[k] = o; dW[k] = w; dR[k] = r; } }
        Report += $"{NAMES[v]} {found}/{n} "; if (found < n * .8f) { Debug.LogWarning($"[MOUTH] {NAMES[v]}: only {found} of {n} points of the face found"); return src; }
        var mesh = Object.Instantiate(src); mesh.name = src.name; mesh.AddBlendShapeFrame("open", 100, dO, null, null); mesh.AddBlendShapeFrame("wide", 100, dW, null, null); mesh.AddBlendShapeFrame("round", 100, dR, null, null); int bc = mesh.blendShapeCount; infos[v] = new Info { ok = true, seam = Pt(new Vector3(f[7], f[8], f[9])), fwd = Dir(Vector3.down).normalized, up = Dir(Vector3.forward).normalized, hw = f[10], scale = s, open = bc - 3, wide = bc - 2, round = bc - 1 }; infos[v].fwd = Dir(new Vector3(0, -1, 0)).normalized; infos[v].up = Dir(new Vector3(0, 0, 1)).normalized; return made[v] = mesh;
    }
    // the dark inside and the upper teeth, in metres around the line between the lips (z out of the face, y up)
    static Mesh palate, teeth; static Material mDark, mTeeth; public static void Inside(Transform head, SkinnedMeshRenderer smr, Info inf, out Transform root, out Transform bowl)
    {
        root = bowl = null; int hi = System.Array.IndexOf(smr.bones, head); if (hi < 0) return; var bp = smr.sharedMesh.bindposes[hi]; var go = new GameObject("mouth"); root = go.transform; root.SetParent(head, false); root.localPosition = bp.MultiplyPoint3x4(inf.seam); root.localRotation = Quaternion.LookRotation(bp.MultiplyVector(inf.fwd), bp.MultiplyVector(inf.up)); root.localScale = Vector3.one * (bp.MultiplyVector(inf.up).magnitude * inf.scale);
        if (!palate)
        {
            var v = new List<Vector3>(); var t = new List<int>(); const int A = 14, B = 8; for (int j = 0; j <= B; j++) for (int i = 0; i <= A; i++) { float a = i * Mathf.PI * 2 / A, c = j * Mathf.PI / B; v.Add(new Vector3(Mathf.Sin(c) * Mathf.Cos(a), Mathf.Cos(c), Mathf.Sin(c) * Mathf.Sin(a))); } for (int j = 0; j < B; j++) for (int i = 0; i < A; i++) { int q = j * (A + 1) + i; t.AddRange(new[] { q, q + 1, q + A + 1, q + 1, q + A + 2, q + A + 1 }); } palate = new Mesh { name = "palate" }; palate.SetVertices(v); palate.SetTriangles(t, 0); palate.RecalculateNormals();
            v.Clear(); t.Clear(); const int S = 12; for (int i = 0; i <= S; i++) { float a = Mathf.Lerp(-1.15f, 1.15f, i / (float)S), x = Mathf.Sin(a), z = Mathf.Cos(a) - 1; v.Add(new Vector3(x, 0, z)); v.Add(new Vector3(x * .985f, -1, z * 1.02f)); } for (int i = 0; i < S; i++) { int q = i * 2; t.AddRange(new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3, q, q + 2, q + 1, q + 2, q + 3, q + 1 }); } teeth = new Mesh { name = "teeth" }; teeth.SetVertices(v); teeth.SetTriangles(t, 0); teeth.RecalculateNormals();
            mDark = Mats.Lit(new Color(.045f, .010f, .010f), .3f); mTeeth = Mats.Lit(new Color(.72f, .68f, .60f), .62f);
        }
        Transform Part(Mesh m, Material mat, Vector3 p, Vector3 sc) { var g = new GameObject(m.name) { layer = head.gameObject.layer }; g.transform.SetParent(go.transform, false); g.transform.localPosition = p; g.transform.localScale = sc; g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g.transform; }
        bowl = Part(palate, mDark, new Vector3(0, -.004f, -.034f), new Vector3(inf.hw * .84f, .006f, .020f)); Part(teeth, mTeeth, new Vector3(0, .0026f, -.0125f), new Vector3(inf.hw * .70f, .0070f, .017f)); go.SetActive(false);
    }
}
public class Mouth : MonoBehaviour
{
    HumanBody body; SkinnedMeshRenderer smr; MouthRig.Info inf; AudioSource src; Transform root, bowl; float open, wide, round, peak, still; static readonly float[] buf = new float[256]; public static int Active; public float Open => open;
    public static void Talk(HumanBody b, AudioSource s)
    {
        if (!b || !s) return; var m = b.GetComponent<Mouth>(); if (!m) { m = b.gameObject.AddComponent<Mouth>(); m.body = b; foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == "Human") m.smr = r; m.inf = MouthRig.Of(b.variant); if (b.alien || !m.smr || m.smr.sharedMesh.blendShapeCount < 3) m.inf.ok = false; }
        if (!m.inf.ok) return; m.src = s; m.peak = .05f; m.still = 0; m.enabled = true; if (!m.root) MouthRig.Inside(b.Bone("head"), m.smr, m.inf, out m.root, out m.bowl); if (m.root) m.root.gameObject.SetActive(true);
    }
    void OnEnable() { Active++; } void OnDisable() { Active--; }
    void LateUpdate()
    {
        float dt = Time.deltaTime, to = 0, tw = 0, tr = 0; if (src && src.isPlaying && src.clip) { src.GetOutputData(buf, 0); float e = 0; int zc = 0; for (int i = 0; i < buf.Length; i++) { e += buf[i] * buf[i]; if (i > 0 && buf[i] * buf[i - 1] < 0) zc++; } float rms = Mathf.Sqrt(e / buf.Length); peak = Mathf.Max(peak * Mathf.Exp(-dt * .5f), rms, .004f); float k = Mathf.Clamp01(rms / peak), hiss = Mathf.Clamp01((zc - 14) / 30f); to = Mathf.Pow(k, .75f) * Mathf.Lerp(.85f, .25f, hiss); tw = Mathf.Clamp01(hiss * 1.2f) * k + .18f * Mathf.PerlinNoise(Time.time * 5, 2) * k; tr = (1 - hiss) * k * Mathf.Clamp01(Mathf.PerlinNoise(Time.time * 4.3f, 9) * 1.7f - .6f); still = 0; } else still += dt;
        open = Mathf.Lerp(open, to, 1 - Mathf.Exp(-dt * (to > open ? 32 : 20))); wide = Mathf.Lerp(wide, tw, 1 - Mathf.Exp(-dt * 16)); round = Mathf.Lerp(round, tr, 1 - Mathf.Exp(-dt * 14)); if (smr) { smr.SetBlendShapeWeight(inf.open, open * 78); smr.SetBlendShapeWeight(inf.wide, wide * 85); smr.SetBlendShapeWeight(inf.round, round * 75); }
        if (bowl) { bowl.localScale = new Vector3(inf.hw * Mathf.Lerp(.70f, .84f, open), .003f + .0095f * open, .020f); bowl.localPosition = new Vector3(0, -.0015f - .0065f * open, -.034f); }
        if (still > .35f) { open = wide = round = 0; if (smr) { smr.SetBlendShapeWeight(inf.open, 0); smr.SetBlendShapeWeight(inf.wide, 0); smr.SetBlendShapeWeight(inf.round, 0); } if (root) root.gameObject.SetActive(false); enabled = false; }
    }
}
