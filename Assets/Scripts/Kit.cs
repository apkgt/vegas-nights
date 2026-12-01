using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Building modules and street furniture made in Blender (Tools/blender_buildkit.py, Tools/blender_props.py), prepared for drawing in
// large numbers: every module becomes one opaque mesh (all its plain materials in one palette), one glass mesh and a few special parts.
public static class Kit
{
    struct Pal { public Color c, e; public float metal, smooth; }
    static readonly Dictionary<string, Pal> PAL = new Dictionary<string, Pal>(); static readonly Dictionary<string, int> idx = new Dictionary<string, int>();
    const int PW = 64, PH = 32; public const int LIT_ROW = 30;
    static Texture2D palA, palM, palE; static Material baseMat; static readonly Dictionary<int, Material> rowMats = new Dictionary<int, Material>(); public static Material glassMat, frostMat;
    // colours are linear, as in Blender
    static void P(string n, float r, float g, float b, float metal, float rough, float glow = 0) { if (PAL.ContainsKey(n)) return; idx[n] = PAL.Count; PAL[n] = new Pal { c = new Color(r, g, b), metal = metal, smooth = 1 - rough, e = new Color(r, g, b) * glow }; }

    public class Part { public Material m; public string name; public Mesh mesh; public string mat; public Matrix4x4 local; public int lod; }
    public class Lod { public Mesh opaque, glass; public List<Part> special = new List<Part>(); public int tris; }
    public class Mod { public string name; public Lod[] lods = new Lod[3]; public Bounds b; public List<(string name, Matrix4x4 m)> marks = new List<(string, Matrix4x4)>(); public Mod brk, rest; }
    public static readonly Dictionary<string, Mod> mods = new Dictionary<string, Mod>();
    static readonly HashSet<string> SPECIAL = new HashSet<string> { "FrondFan", "FrondDate", "LeafSmall", "Bark", "GrassBlade", "Flower", "AgaveGreen", "LampRed", "LampYellow", "LampGreen", "BillboardFace" };

    static Color Srgb(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    // wall trim (window surrounds), mullions and spandrel glass of each facade style, so the 3D parts match the painted ones
    static readonly string[] TRIM = { "fff7ea", "efe6d8", "c98f5a", "efe2c9", "8b8f95", "f4ead8", "3a2a1c", "b8c2c8", "d8c9ad", "6e5420", "8a877e", "ece8e1", "cfe3d8", "f2f0ea", "b7bec4", "a9b4be", "f3e9d6", "f3e8d6", "f6f3ea", "f4e8da", "c9d8e8", "5c636b", "f1dcd8", "e7e2d8", "e2d3b7", "4c2018", "d9bd78" };
    static readonly string[] MULL = { "9a9c9e", "9a9c9e", "8c6a48", "9a9c9e", "6b6f75", "9a9c9e", "3a2a1c", "b8c2c8", "8d8672", "6e5420", "6a685f", "4a3220", "cfe3d8", "f2f0ea", "b7bec4", "a9b4be", "8f897c", "8a8272", "9a978f", "9a8d84", "c9d8e8", "5c636b", "9a908e", "8f8c86", "8d8473", "4c2018", "8f7a4a" };
    static readonly string[] SPAN = { "2c3f4a", "2a3a44", "263c4a", "2b3940", "24404c", "283844", "4a3626", "35505a", "2a3842", "7a5c26", "3a4650", "5a3d27", "176448", "e2c98a", "7d8e9c", "4b5a68", "6a7278", "5f574d", "66747f", "4a4f52", "2b5c94", "343940", "56595c", "4f565b", "545a5c", "642a1e", "a8853c" };

    public static void Init()
    {
        P("StoneLight", .64f, .58f, .48f, 0, .55f); P("StoneDark", .055f, .052f, .052f, 0, .26f); P("Stucco", .74f, .63f, .48f, 0, .85f); P("Brick", .33f, .13f, .085f, 0, .85f); P("Concrete", .42f, .41f, .39f, 0, .8f);
        P("Alu", .60f, .61f, .62f, .9f, .38f); P("AluDark", .05f, .052f, .056f, .6f, .4f); P("Bronze", .22f, .13f, .07f, 1, .35f); P("Brass", .78f, .55f, .22f, 1, .22f); P("Chrome", .9f, .9f, .92f, 1, .07f); P("Steel", .50f, .51f, .53f, 1, .34f);
        P("GlassDark", .03f, .04f, .045f, .3f, .05f); P("Wood", .36f, .19f, .09f, 0, .48f); P("WoodDark", .105f, .052f, .028f, 0, .4f); P("Tile", .66f, .63f, .58f, 0, .22f); P("Carpet", .14f, .03f, .045f, 0, .95f);
        P("PaintWhite", .78f, .77f, .74f, 0, .4f); P("PaintBlack", .016f, .016f, .018f, 0, .36f); P("PaintRed", .42f, .02f, .02f, 0, .35f); P("PaintGreen", .02f, .11f, .05f, 0, .37f); P("PaintBlue", .018f, .075f, .26f, 0, .36f); P("PaintYellow", .80f, .40f, .012f, 0, .36f); P("PaintOrange", .88f, .145f, .01f, 0, .42f);
        P("Fabric", .70f, .64f, .53f, 0, .92f); P("FabricRed", .36f, .02f, .03f, 0, .92f); P("LightPanel", 1, .96f, .90f, 0, .4f, 3.2f); P("LightWarm", 1, .66f, .30f, 0, .4f, 5.5f); P("NeonPink", 1, .08f, .42f, 0, .3f, 9f); P("NeonBlue", .08f, .38f, 1, 0, .3f, 9f); P("Screen", .16f, .42f, .95f, 0, .2f, 1.6f);
        P("Plant", .055f, .16f, .035f, 0, .6f); P("Rubber", .018f, .018f, .018f, 0, .85f); P("Plastic", .42f, .43f, .44f, 0, .42f); P("Paper", .80f, .77f, .69f, 0, .9f); P("SteelDark", .085f, .087f, .092f, .85f, .42f); P("Galvanised", .44f, .46f, .48f, .9f, .46f); P("PlasticBlack", .016f, .016f, .017f, 0, .48f);
        P("Reflective", .86f, .86f, .84f, .1f, .22f); P("GlassFrost", .80f, .82f, .82f, 0, .38f); P("LampGlass", 1f, .90f, .74f, 0, .3f, 2.6f); P("Soil", .085f, .055f, .034f, 0, .95f); P("Cardboard", .42f, .27f, .145f, 0, .85f); P("GrassBlade", .20f, .23f, .065f, 0, .6f); P("AgaveGreen", .125f, .205f, .150f, 0, .5f); P("Flower", .62f, .012f, .20f, 0, .5f); P("Trim", .035f, .035f, .04f, 0, .5f); P("Interior", .3f, .28f, .26f, 0, .7f);
        palA = new Texture2D(PW, PH, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "kit palette" }; palM = new Texture2D(PW, PH, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; palE = new Texture2D(PW, PH, TextureFormat.RGBAHalf, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var names = new string[PAL.Count]; foreach (var kv in idx) names[kv.Value] = kv.Key;
        for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++)
            {
                if (x >= names.Length) { palA.SetPixel(x, y, Color.magenta); palM.SetPixel(x, y, new Color(0, 0, 0, .5f)); palE.SetPixel(x, y, Color.black); continue; }
                string n = names[x]; var p = PAL[n]; Color c = p.c.gamma; int st = y - 1; if (st >= 0 && st < TRIM.Length) { if (n == "Stucco") c = World.WallColour(st); else if (n == "StoneLight") c = Srgb(TRIM[st]); else if (n == "Alu" || n == "Bronze") c = Srgb(MULL[st]); else if (n == "GlassDark") c = Srgb(SPAN[st]); }
                c.a = 1; palA.SetPixel(x, y, c); palM.SetPixel(x, y, new Color(p.metal, 0, 0, p.smooth)); var e = p.e; if (y == LIT_ROW && e.maxColorComponent < .01f) e = new Color(p.c.r * .52f, p.c.g * .46f, p.c.b * .38f) * (1 - p.metal * .4f); palE.SetPixel(x, y, e);
            }
        palA.Apply(false, true); palM.Apply(false, true); palE.Apply(false, true);
        baseMat = new Material(Game.I.tKit) { name = "kit" }; baseMat.SetTexture("_BaseMap", palA); baseMat.SetColor("_BaseColor", Color.white); baseMat.SetTexture("_MetallicGlossMap", palM); baseMat.SetFloat("_Smoothness", 1); baseMat.SetFloat("_Metallic", 1); baseMat.SetTexture("_EmissionMap", palE); baseMat.SetColor("_EmissionColor", Color.white); baseMat.enableInstancing = true; rowMats[0] = baseMat; baseMat.SetVector("_SpecColor", new Vector4(1, .55f, .3f, 0));
        Material KG(Color c, float smooth) { var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true); t.SetPixel(0, 0, new Color(0, 0, 0, smooth)); t.Apply(); var m = new Material(Game.I.tKitGlass) { enableInstancing = true, renderQueue = 3000 }; m.SetColor("_BaseColor", c); m.SetTexture("_MetallicGlossMap", t); m.SetColor("_EmissionColor", Color.black); m.SetVector("_SpecColor", new Vector4(0, 0, 0, 1)); return m; }
        glassMat = KG(new Color(.10f, .12f, .12f, .16f), .97f); frostMat = KG(new Color(.80f, .82f, .82f, .72f), .55f);
        foreach (var g in Game.I.kitModels) if (g) Load(g); foreach (var g in Game.I.propModels) if (g) Load(g);
        int t = 0; foreach (var m in mods.Values) if (m.lods[0] != null) t += m.lods[0].tris; Debug.Log($"[KIT] {mods.Count} modules, {t} triangles at full detail");
    }
    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    // a few objects of a model as a module of their own
    public static Mod Sub(string fbx, string name, System.Func<Transform, bool> use) => prefabs.TryGetValue(fbx, out var g) ? Build(g, name, use, false) : null;
    static Texture2D flatM; public static Material Lens(Color c) { if (!flatM) { flatM = new Texture2D(1, 1, TextureFormat.RGBA32, false, true); flatM.SetPixel(0, 0, new Color(0, 0, 0, .88f)); flatM.Apply(); } var m = new Material(Game.I.tKit); m.SetTexture("_MetallicGlossMap", flatM); m.SetColor("_BaseColor", c); m.SetColor("_EmissionColor", Color.black); m.SetVector("_SpecColor", new Vector4(0, 0, 1, 0)); m.enableInstancing = true; return m; }
    public static Mod Get(string n) => mods.TryGetValue(n, out var m) ? m : null;
    public static Material Row(int row) { if (rowMats.TryGetValue(row, out var m)) return m; m = new Material(baseMat) { name = "kit row " + row }; m.SetTextureOffset("_BaseMap", new Vector2(0, row / (float)PH)); rowMats[row] = m; return m; }
    public static Material Mat => baseMat; public static Material StyleMat(int style) => Row(style + 1);
    public static void Glow(float k) { foreach (var m in rowMats.Values) m.SetVector("_SpecColor", new Vector4(1, .55f, k, 0)); }
    public static Vector2 Uv(string mat, int row = 0) => new Vector2(((idx.TryGetValue(mat, out int i) ? i : idx["Plastic"]) + .5f) / PW, (row + .5f) / PH);

    class Acc { public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public List<Vector2> uv = new List<Vector2>(); public List<int> t = new List<int>(); public Mesh Make(string name) { if (t.Count == 0) return null; var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(false); return m; } }
    static string Clean(string n) => n == null ? "" : n.Replace(" (Instance)", "");
    static void Add(Acc a, Mesh m, int sub, Matrix4x4 l, bool palette, string mat, bool shopInside)
    {
        var mv = m.vertices; var mn = m.normals; var mu = m.uv; var mt = m.GetTriangles(sub); var map = new Dictionary<int, int>(); bool flip = l.determinant < 0; var nl = l.inverse.transpose;
        for (int i = 0; i < mt.Length; i++)
        {
            int k = mt[flip ? i - i % 3 + 2 - i % 3 : i]; if (!map.TryGetValue(k, out int j)) { j = a.v.Count; map[k] = j; var p = l.MultiplyPoint3x4(mv[k]); a.v.Add(p); a.n.Add(mn.Length > k ? nl.MultiplyVector(mn[k]).normalized : Vector3.up); a.uv.Add(palette ? Uv(mat, shopInside && p.z > .07f ? LIT_ROW : 0) : mu.Length > k ? mu[k] : Vector2.zero); } a.t.Add(j);
        }
    }
    static int LodOf(string n) => n.EndsWith("_L1") ? 1 : n.EndsWith("_L2") ? 2 : 0;
    static Mod Build(GameObject g, string name, System.Func<Transform, bool> use, bool shop)
    {
        var mod = new Mod { name = name }; var op = new Acc[3]; var gl = new Acc[3]; var sp = new Dictionary<(int, string, string), (Acc a, Matrix4x4 m)>(); bool any = false;
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>(); if (!mesh || !r || !use(mf.transform)) continue; int lod = LodOf(mf.name); var l = mf.transform.localToWorldMatrix; var ms = r.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                string mn = s < ms.Length && ms[s] ? Clean(ms[s].name) : "Plastic"; if (op[lod] == null) { op[lod] = new Acc(); gl[lod] = new Acc(); }
                if (SPECIAL.Contains(mn)) { string pn = mf.name; var key = (lod, mn, mn.StartsWith("Lamp") ? pn : ""); if (!sp.TryGetValue(key, out var q)) sp[key] = q = (new Acc(), Matrix4x4.identity); Add(q.a, mesh, s, l, mn == "GrassBlade" || mn == "Flower" || mn == "AgaveGreen", mn, false); }
                else if (mn == "Glass") Add(gl[lod], mesh, s, l, false, mn, false); else Add(op[lod], mesh, s, l, true, name.StartsWith("street_lamp") && (mn == "GlassFrost" || mn == "LightPanel") ? "LampGlass" : mn, shop);
            }
            any = true;
        }
        if (!any) return null;
        for (int i = 0; i < 3; i++) if (op[i] != null) { var L = mod.lods[i] = new Lod { opaque = op[i].Make(name + " " + i), glass = gl[i].Make(name + " glass " + i) }; L.tris = (op[i].t.Count + gl[i].t.Count) / 3; foreach (var kv in sp) if (kv.Key.Item1 == i) { var m = kv.Value.a.Make(name + " " + kv.Key.Item2); L.special.Add(new Part { name = kv.Key.Item3, mesh = m, mat = kv.Key.Item2, lod = i }); L.tris += kv.Value.a.t.Count / 3; } }
        if (mod.lods[0] == null) return null; for (int i = 1; i < 3; i++) if (mod.lods[i] == null) mod.lods[i] = mod.lods[i - 1];
        bool first = true; void Enc(Mesh m) { if (!m) return; if (first) { mod.b = m.bounds; first = false; } else mod.b.Encapsulate(m.bounds); } Enc(mod.lods[0].opaque); Enc(mod.lods[0].glass); foreach (var p in mod.lods[0].special) Enc(p.mesh);
        return mod;
    }
    static bool Under(Transform t, string n) { for (; t; t = t.parent) if (t.name == n || t.name.StartsWith(n + "_L")) return true; return false; }
    static void Load(GameObject g)
    {
        var mod = Build(g, g.name, t => true, g.name.StartsWith("shop_")); if (mod == null) { Debug.LogWarning("[KIT] empty module " + g.name); return; } mods[g.name] = mod; prefabs[g.name] = g;
        foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (!t.GetComponent<MeshFilter>()) mod.marks.Add((t.name, t.localToWorldMatrix)); else if (t.name == "Break") mod.marks.Add(("Break", t.localToWorldMatrix));
        bool br = false; foreach (var t in g.GetComponentsInChildren<Transform>(true)) if (t.name == "Break") br = true;
        if (br) { mod.brk = Build(g, g.name + " broken off", t => Under(t, "Break"), false); mod.rest = Build(g, g.name + " stump", t => !Under(t, "Break"), false); }
    }

    // ------------------------------------------------------------------ pictures of the shop fronts, for the ones in the distance (4 x 3 cells)
    public static bool BakeFlipped;      // set if the pictures turn out upside down on some graphics API
    public static Material FarShops()
    {
        if (Get("shop_00") == null || !Game.I.mKitBake) return null; const int W = 2048, H = 864; var bake = new Material(Game.I.mKitBake); bake.SetTexture("_Pal", palA); bake.SetTexture("_PalE", palE); bake.SetTexture("_PalM", palM); var rts = new RenderTexture[3];
        var proj = Matrix4x4.Ortho(-4, 4, 0, 4.5f, .1f, 12); var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(new Vector3(0, 0, 6)); var cb = new CommandBuffer { name = "bake shop fronts" };
        for (int p = 0; p < 3; p++)
        {
            var rt = rts[p] = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, p == 2 ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB) { useMipMap = true, autoGenerateMips = true, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "far shops " + p }; rt.Create(); cb.SetRenderTarget(rt); cb.ClearRenderTarget(true, true, p == 0 ? new Color(.12f, .12f, .12f, 1) : p == 1 ? Color.black : new Color(0, 0, 0, .3f));
            for (int k = 0; k < 12; k++) { var m = Get($"shop_{k:00}"); if (m == null) continue; cb.SetViewport(new Rect(k % 4 * (W / 4), k / 4 * (H / 3), W / 4, H / 3)); cb.SetViewProjectionMatrices(view, proj); var mb = new MaterialPropertyBlock(); mb.SetFloat("_Glass", 0); cb.DrawMesh(m.lods[0].opaque, Matrix4x4.identity, bake, 0, p, mb); if (p == 2 && m.lods[0].glass) { var gb = new MaterialPropertyBlock(); gb.SetFloat("_Glass", 1); cb.DrawMesh(m.lods[0].glass, Matrix4x4.identity, bake, 0, p, gb); } }
        }
        Graphics.ExecuteCommandBuffer(cb); cb.Release(); var f = new Material(Game.I.tFacade) { name = "far shops" }; f.SetTexture("_BaseMap", rts[0]); f.SetColor("_BaseColor", Color.white); f.SetTexture("_EmissionMap", rts[1]); f.SetColor("_EmissionColor", Color.black); f.SetTexture("_MetallicGlossMap", rts[2]); f.SetFloat("_Metallic", 1); f.SetFloat("_Smoothness", 1); f.SetFloat("_GlossMapScale", 1); return f;
    }
    // ------------------------------------------------------------------ drawing in bulk
    public class Batch { public Mesh mesh; public RenderParams rp; public Matrix4x4[] m = new Matrix4x4[32]; public int n; public void Add(in Matrix4x4 x) { if (n == m.Length) System.Array.Resize(ref m, n * 2); m[n++] = x; } }
    static readonly Dictionary<(Mesh, Material, bool), Batch> batches = new Dictionary<(Mesh, Material, bool), Batch>(); static readonly List<Batch> all = new List<Batch>(); public static int Draws, Instances;
    public static void Begin() { foreach (var b in all) b.n = 0; }
    public static void Draw(Mesh mesh, Material mat, in Matrix4x4 m, bool shadow, bool shadowOnly = false)
    {
        if (!mesh || !mat) return; var key = (mesh, mat, shadow || shadowOnly); if (!batches.TryGetValue(key, out var b)) { b = new Batch { mesh = mesh, rp = new RenderParams(mat) { shadowCastingMode = shadowOnly ? ShadowCastingMode.ShadowsOnly : shadow ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, layer = 0, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes, lightProbeUsage = LightProbeUsage.Off } }; batches[key] = b; all.Add(b); }
        b.Add(m);
    }
    public static void Flush(Vector3 c)
    {
        Draws = Instances = 0; var bounds = new Bounds(c, Vector3.one * 1600);
        foreach (var b in all) { if (b.n == 0) continue; b.rp.worldBounds = bounds; for (int s = 0; s < b.n; s += 400) { Graphics.RenderMeshInstanced(b.rp, b.mesh, 0, b.m, Mathf.Min(400, b.n - s), s); Draws++; } Instances += b.n; }
    }
    static readonly Plane[] fr = new Plane[6]; public static void Frustum(Camera c) => GeometryUtility.CalculateFrustumPlanes(c, fr);
    public static bool Sees(Vector3 p, float r) { for (int i = 0; i < 6; i++) if (fr[i].GetDistanceToPoint(p) < -r) return false; return true; }
}
