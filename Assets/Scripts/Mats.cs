using UnityEngine;

// Material factory (clones editor-made URP templates so every shader variant ships in the build)
// plus procedural textures: building facades, asphalt, concrete, sand, palettes, UI sprites.
public static class Mats
{
    static Game G => Game.I;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap"),
        Smooth = Shader.PropertyToID("_Smoothness"), Metal = Shader.PropertyToID("_Metallic"), Bump = Shader.PropertyToID("_BumpMap"),
        BumpScale = Shader.PropertyToID("_BumpScale"), Emis = Shader.PropertyToID("_EmissionColor"), EmisMap = Shader.PropertyToID("_EmissionMap"),
        MetalMap = Shader.PropertyToID("_MetallicGlossMap");

    public static Material Lit(Color c, float smooth = .3f, float metal = 0f)
    {
        var m = new Material(G.tLit); m.SetColor(BaseColor, c); m.SetFloat(Smooth, smooth); m.SetFloat(Metal, metal); return m;
    }
    public static Material LitTex(Texture2D tex, Vector2 tile, Texture2D nrm = null, float smooth = .2f, float nscale = 1f, Color? tint = null)
    {
        var m = new Material(nrm ? G.tLitNormal : G.tLit);
        m.SetTexture(BaseMap, tex); m.SetTextureScale(BaseMap, tile); m.SetColor(BaseColor, tint ?? Color.white);
        if (nrm) { m.SetTexture(Bump, nrm); m.SetFloat(BumpScale, nscale); }
        m.SetFloat(Smooth, smooth); m.SetFloat(Metal, 0); return m;
    }
    public static Material Double(Color c, float smooth = .25f)
    {
        var m = new Material(G.tLitDouble); m.SetColor(BaseColor, c); m.SetFloat(Smooth, smooth); return m;
    }
    public static Material Emissive(Color baseC, Color emission, float smooth = .5f, float metal = 0f)
    {
        var m = new Material(G.tLitEmissive); m.SetColor(BaseColor, baseC); m.SetColor(Emis, emission); m.SetFloat(Smooth, smooth); m.SetFloat(Metal, metal); return m;
    }
    public static Material FacadeMat(Texture2D albedo, Texture2D emission, Texture2D metalSmooth)
    {
        var m = new Material(G.tFacade);
        m.SetTexture(BaseMap, albedo); m.SetColor(BaseColor, Color.white);
        m.SetTexture(EmisMap, emission); m.SetColor(Emis, Color.black);
        m.SetTexture(MetalMap, metalSmooth); m.SetFloat(Metal, 1f); m.SetFloat(Smooth, 1f);
        m.SetFloat("_GlossMapScale", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
        return m;
    }
    // Photo-scanned ground (Poly Haven CC0, packed by Tools/blender_ground.py): colour, normal, smoothness and AO at real
    // scale - one repeat every `tile` metres on a mesh whose UV unit is `meshUv` metres - times a large soft variation map
    // (one repeat every `macroTile` metres) so the repeat does not show.
    public static Material Ground(string id, float meshUv, float tile, string macro, float macroTile, Color tint, float smooth = 1f, float nscale = 1f)
    {
        Texture2D T(string s) => Resources.Load<Texture2D>("Ground/" + s);
        var m = new Material(G.tGround) { name = id };
        m.SetTexture(BaseMap, T(id + "_a")); m.SetTextureScale(BaseMap, Vector2.one * (meshUv / tile)); m.SetColor(BaseColor, tint);
        m.SetTexture(Bump, T(id + "_n")); m.SetFloat(BumpScale, nscale);
        m.SetTexture(MetalMap, T(id + "_ms")); m.SetFloat(Metal, 1f); m.SetFloat(Smooth, smooth);
        m.SetTexture("_OcclusionMap", T(id + "_o")); m.SetFloat("_OcclusionStrength", 1f);
        m.SetTexture(EmisMap, T(id + "_a")); m.SetColor(Emis, Color.black);
        if (macro != null) { m.SetTexture("_DetailAlbedoMap", T(macro)); m.SetTextureScale("_DetailAlbedoMap", Vector2.one * (tile / macroTile)); }
        return m;
    }
    // Nevada licence plate from the 2 x 4 atlas made by Tools/blender_plates.py.
    static Texture2D plates;
    public static Material Plate(int i)
    {
        if (!plates) plates = Resources.Load<Texture2D>("Cars/plates");
        if (!plates) return Lit(new Color(.93f, .93f, .9f), .45f);
        var m = LitTex(plates, new Vector2(.5f, .25f), null, .5f);
        m.SetTextureOffset(BaseMap, new Vector2((i % 2) * .5f, (i / 2) * .25f)); return m;
    }
    // Facade baked by Tools/blender_facades.py: albedo, metallic/smoothness, normal, parallax height and night emission.
    static int rooms = -1;
    static bool Rooms()
    {
        if (rooms >= 0) return rooms == 1; var d = Resources.Load<Texture2D>("Facades/interiors_day"); var n = Resources.Load<Texture2D>("Facades/interiors_night"); var c = Resources.Load<Texture2D>("Facades/curtains");
        Shader.SetGlobalTexture("_VegasRoomDay", d ? d : Texture2D.blackTexture); Shader.SetGlobalTexture("_VegasRoomNight", n ? n : Texture2D.blackTexture); Shader.SetGlobalTexture("_VegasCurtains", c ? c : Texture2D.blackTexture);
        rooms = d && n ? 1 : 0; if (rooms == 0) Debug.LogWarning("[WORLD] no room pictures"); return rooms == 1;
    }
    public static Material FacadeTex(string name, float parallax, bool glassTower = false)
    {
        Texture2D T(string s) => Resources.Load<Texture2D>("Facades/" + name + s);
        var m = new Material(G.tFacade2) { name = name };
        m.SetTexture(BaseMap, T("_a")); m.SetColor(BaseColor, Color.white);
        m.SetTexture(EmisMap, T("_e")); m.SetColor(Emis, Color.black);
        m.SetTexture(MetalMap, T("_ms")); m.SetFloat(Metal, 1f); m.SetFloat(Smooth, 1f);
        m.SetFloat("_GlossMapScale", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
        m.SetTexture("_BumpMap", T("_n")); m.SetFloat(BumpScale, 1f);
        m.SetTexture("_ParallaxMap", T("_h")); m.SetFloat("_Parallax", parallax);
        // rooms behind the windows: bays per texture repeat, sill of the curtain walls, how clear the glass is
        bool shop = name.StartsWith("shop"); m.SetVector("_SpecColor", new Vector4(shop ? 4 : 8, shop ? 1 : 8, glassTower ? .264f : 0, Rooms() ? shop ? 1f : glassTower ? .5f : .9f : 0)); int st = !shop && int.TryParse(name.Substring(3), out int sn) ? sn : 0; m.SetFloat("_Cutoff", (st == 6 || st == 7 || st == 1 || st == 4 || st == 10 ? 1 : st <= 5 ? 2 : 0) / 4f);
        // photographed stucco on the painted walls (masked by _d): one repeat per 2 m; a facade tile is 32 x 28.8 m, a shop band 32 x 4.5 m
        m.SetTexture("_DetailMask", T("_d")); m.SetTexture("_DetailAlbedoMap", Resources.Load<Texture2D>("Ground/white_stucco_d"));
        m.SetTexture("_DetailNormalMap", Resources.Load<Texture2D>("Ground/white_stucco_n")); m.SetFloat("_DetailNormalMapScale", 1f);
        m.SetTextureScale("_DetailAlbedoMap", new Vector2(16f, name.StartsWith("shop") ? 2.25f : 14.4f));
        return m;
    }
    // Tileable ripple normals (sum of integer-frequency waves so it wraps), stored as RG = slope.
    static Texture2D waterN;
    public static Texture2D WaterNormals()
    {
        if (waterN) return waterN;
        const int S = 256, Wn = 28; var px = new Color32[S * S]; var r = new System.Random(5);
        var kx = new int[Wn]; var ky = new int[Wn]; var amp = new float[Wn]; var ph = new float[Wn];
        for (int i = 0; i < Wn; i++)
        {
            float a = (float)(r.NextDouble() * Mathf.PI * 2), k = 2 + Mathf.Pow((float)r.NextDouble(), 1.6f) * 16;
            kx[i] = Mathf.RoundToInt(Mathf.Cos(a) * k); ky[i] = Mathf.RoundToInt(Mathf.Sin(a) * k); if (kx[i] == 0 && ky[i] == 0) kx[i] = 1;
            amp[i] = 1f / Mathf.Sqrt(kx[i] * kx[i] + ky[i] * ky[i]); ph[i] = (float)(r.NextDouble() * Mathf.PI * 2);
        }
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float u = x * Mathf.PI * 2 / S, v = y * Mathf.PI * 2 / S, dx = 0, dy = 0;
                for (int i = 0; i < Wn; i++) { float c = Mathf.Cos(kx[i] * u + ky[i] * v + ph[i]) * amp[i]; dx += c * kx[i]; dy += c * ky[i]; }
                var n = new Vector3(-dx * .055f, -dy * .055f, 1).normalized;
                px[y * S + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
            }
        waterN = Tex(S, S, px, true, true); return waterN;
    }
    public static Material Water(bool pool)
    {
        var m = new Material(G.mWater); m.SetTexture("_NormalTex", WaterNormals());
        if (pool)
        {
            m.SetColor("_DeepColor", new Color(.05f, .34f, .45f)); m.SetColor("_TileColor", new Color(.62f, .86f, .93f));
            m.SetFloat("_Tiles", 1); m.SetFloat("_Depth", 1.6f); m.SetFloat("_Absorb", .3f); m.SetFloat("_WaveScale", 3.2f); m.SetFloat("_WaveStrength", .32f); m.SetFloat("_WaveSpeed", .5f);
        }
        else
        {
            m.SetColor("_DeepColor", new Color(.02f, .09f, .1f)); m.SetColor("_TileColor", new Color(.18f, .22f, .19f));
            m.SetFloat("_Tiles", 0); m.SetFloat("_Depth", 3.5f); m.SetFloat("_Absorb", .55f); m.SetFloat("_WaveScale", 11f); m.SetFloat("_WaveStrength", .26f); m.SetFloat("_WaveSpeed", .45f);
        }
        return m;
    }
    public static Material Unlit(Color hdr) { var m = new Material(G.tUnlit); m.SetColor(BaseColor, hdr); return m; }
    public static Material Additive(Color c, Texture2D tex = null)
    {
        var m = new Material(G.tAdditive); m.SetColor(BaseColor, c); if (tex) m.SetTexture(BaseMap, tex); return m;
    }
    public static Material Glass(Color c) { var m = new Material(G.tGlass); m.SetColor(BaseColor, c); return m; }
    public static Material Paint(Color c) { var m = new Material(G.tPaint); m.SetColor(BaseColor, c); return m; }
    public static void SetEmission(Material m, Color c) => m.SetColor(Emis, c);
    public static void SetColor(Material m, Color c) => m.SetColor(BaseColor, c);

    // ------------------------------------------------------------------ texture helpers
    public static Texture2D Tex(int w, int h, Color32[] px, bool linear = false, bool repeat = true, bool keepReadable = false, FilterMode filter = FilterMode.Trilinear)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
        t.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp; t.filterMode = filter; t.anisoLevel = 8;
        t.SetPixels32(px); t.Apply(true, !keepReadable); return t;
    }
    static uint hs = 2463534242;
    static float Rnd() { hs ^= hs << 13; hs ^= hs >> 17; hs ^= hs << 5; return (hs & 0xFFFFFF) / 16777216f; }
    static float Hash(int x, int y, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
    static float VNoise(float x, float y, int s, int period)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int x0 = ((xi % period) + period) % period, y0 = ((yi % period) + period) % period, x1 = (x0 + 1) % period, y1 = (y0 + 1) % period;
        float a = Hash(x0, y0, s), b = Hash(x1, y0, s), c = Hash(x0, y1, s), d = Hash(x1, y1, s);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }
    static float Fbm(float x, float y, int s, int period, int oct = 4)
    {
        float v = 0, amp = .5f, f = 1; for (int o = 0; o < oct; o++) { v += VNoise(x * f, y * f, s + o * 17, period * (int)f) * amp; amp *= .5f; f *= 2; }
        return v;
    }
    public static Texture2D NormalFromHeight(float[] h, int S, float strength)
    {
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float dx = h[y * S + (x + 1) % S] - h[y * S + (x - 1 + S) % S], dy = h[((y + 1) % S) * S + x] - h[((y - 1 + S) % S) * S + x];
                var n = new Vector3(-dx * strength, -dy * strength, 1).normalized;
                px[y * S + x] = new Color32((byte)((n.x * .5f + .5f) * 255), (byte)((n.y * .5f + .5f) * 255), (byte)((n.z * .5f + .5f) * 255), 255);
            }
        return Tex(S, S, px, true);
    }

    public static void Asphalt(out Texture2D albedo, out Texture2D normal)
    {
        const int S = 512; var px = new Color32[S * S]; var h = new float[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float n = Fbm(x / 64f, y / 64f, 3, 8), grain = Rnd(), patch = Fbm(x / 160f, y / 160f, 9, 3, 2);
                float v = .20f + n * .07f + (grain - .5f) * .09f - (patch > .62f ? .035f : 0);
                float stone = Rnd() > .985f ? .12f : 0; v += stone;
                px[y * S + x] = new Color(v, v * .99f, v * .97f, 1); h[y * S + x] = grain * .6f + n * .4f + stone * 2;
            }
        for (int k = 0; k < 9; k++)
        { // cracks
            float cx = Rnd() * S, cy = Rnd() * S, a = Rnd() * 6.28f;
            for (int i = 0; i < 120; i++)
            {
                a += (Rnd() - .5f) * .6f; cx += Mathf.Cos(a) * 1.5f; cy += Mathf.Sin(a) * 1.5f;
                int ix = ((int)cx % S + S) % S, iy = ((int)cy % S + S) % S; int idx = iy * S + ix;
                px[idx] = new Color32(28, 28, 28, 255); h[idx] -= .8f;
            }
        }
        albedo = Tex(S, S, px); normal = NormalFromHeight(h, S, 2.2f);
    }
    public static void Concrete(out Texture2D albedo, out Texture2D normal, Color baseC, int tiles = 4)
    {
        const int S = 256; var px = new Color32[S * S]; var h = new float[S * S]; int cell = S / tiles;
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float n = Fbm(x / 32f, y / 32f, 5, 8), g = Rnd();
                bool joint = x % cell < 2 || y % cell < 2;
                float v = .9f + n * .12f + (g - .5f) * .07f - (joint ? .25f : 0);
                px[y * S + x] = new Color(baseC.r * v, baseC.g * v, baseC.b * v, 1); h[y * S + x] = (joint ? -1f : 0) + g * .25f + n * .3f;
            }
        albedo = Tex(S, S, px); normal = NormalFromHeight(h, S, 1.6f);
    }
    public static void Sand(out Texture2D albedo, out Texture2D normal)
    {
        const int S = 256; var px = new Color32[S * S]; var h = new float[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float n = Fbm(x / 40f, y / 40f, 11, 6), g = Rnd(), rip = Mathf.Sin((x + n * 30) * .25f) * .5f + .5f;
                float v = .92f + n * .14f + (g - .5f) * .1f;
                px[y * S + x] = new Color(.80f * v, .66f * v, .47f * v, 1); h[y * S + x] = rip * .5f + g * .3f;
            }
        albedo = Tex(S, S, px); normal = NormalFromHeight(h, S, 1.2f);
    }
    public static Texture2D Grass()
    {
        const int S = 256; var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float n = Fbm(x / 30f, y / 30f, 21, 8), g = Rnd();
                px[y * S + x] = new Color(.235f + n * .10f + g * .06f, .285f + n * .09f + g * .06f, .125f + n * .03f + g * .04f, 1);      // irrigated desert lawn: olive, not emerald
            }
        return Tex(S, S, px);
    }
    public static Texture2D Radial(int S = 128, float pow = 1.6f)
    {
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(S / 2f, S / 2f)) / (S / 2f);
                byte a = (byte)(255 * Mathf.Pow(Mathf.Clamp01(1 - d), pow));
                px[y * S + x] = new Color32(255, 255, 255, a);
            }
        return Tex(S, S, px, false, false);
    }

    // style: deco (pastel stucco) or tower (curtain-wall glass)
    public struct Facade { public Color wall, glass, frame; public bool tower; }
    public static Material MakeFacade(Facade st, int seed)
    {
        const int S = 512, B = 64; hs = (uint)(seed * 7919 + 13);
        var col = new Color32[S * S]; var em = new Color32[S * S]; var ms = new Color32[S * S];
        Color wall = st.wall;
        for (int i = 0; i < S * S; i++)
        {
            float g = (Rnd() - .5f) * .05f;
            col[i] = new Color(wall.r + g, wall.g + g, wall.b + g, 1); em[i] = new Color32(0, 0, 0, 255);
            ms[i] = st.tower ? new Color32(110, 0, 0, 120) : new Color32(0, 0, 0, 40);
        }
        for (int by = 0; by < 8; by++) for (int bx = 0; bx < 8; bx++)
            {
                int x0 = bx * B, y0 = by * B; int wx, wy, ww, wh;
                if (st.tower) { wx = x0 + 3; wy = y0 + 5; ww = B - 6; wh = B - 9; } else { wx = x0 + 13; wy = y0 + 14; ww = B - 26; wh = B - 31; }
                float tint = .95f + Rnd() * .45f; bool lit = Rnd() < (st.tower ? .45f : .34f); bool warm = Rnd() < (st.tower ? .35f : .8f);
                float bright = .5f + Rnd() * .5f; float blind = Rnd() < .45f ? Rnd() * .6f : 0;
                for (int y = wy; y < wy + wh; y++)
                {
                    float vy = (y - wy) / (float)wh; // 0 bottom .. 1 top
                    for (int x = wx; x < wx + ww; x++)
                    {
                        int i = y * S + x; float k = (.7f + vy * .65f) * tint;
                        col[i] = new Color(st.glass.r * k, st.glass.g * k, st.glass.b * k, 1);
                        ms[i] = new Color32(st.tower ? (byte)215 : (byte)110, 0, 0, st.tower ? (byte)245 : (byte)232);
                        if (lit && vy < 1 - blind && x > wx && x < wx + ww - 1)
                        {
                            Color e = warm ? new Color(1f, .74f, .43f) : new Color(.8f, .9f, 1f);
                            float b2 = bright * (.75f + .25f * vy);
                            em[i] = new Color(e.r * b2, e.g * b2, e.b * b2, 1);
                        }
                    }
                }
                if (!st.tower)
                {
                    for (int x = wx - 3; x < wx + ww + 3; x++) { for (int t = 0; t < 4; t++) col[(wy - 4 + t) * S + x] = st.frame; for (int t = 0; t < 2; t++) col[(wy + wh + t) * S + x] = st.frame; }
                    for (int y = wy; y < wy + wh; y++) { col[y * S + wx + ww / 2] = st.frame; col[y * S + wx + ww / 2 + 1] = st.frame; }
                    for (int x = wx - 5; x < wx + ww + 5; x++) for (int t = 0; t < 3; t++) { int i = (wy + wh + 6 + t) * S + x; Color c = col[i]; col[i] = new Color(c.r * .72f, c.g * .72f, c.b * .72f, 1); }
                }
                else
                {
                    for (int y = wy; y < wy + wh; y++) { int i = y * S + wx + ww / 2; Color c = col[i]; col[i] = new Color(c.r * .6f, c.g * .6f, c.b * .6f, 1); }
                }
            }
        return FacadeMat(Tex(S, S, col), Tex(S, S, em), Tex(S, S, ms, true));
    }

    public static Texture2D Palette(Color[] c)
    {
        var t = new Texture2D(8, 1, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        t.SetPixels(c); t.Apply(false, false); return t;
    }

    // UI sprites
    public static Sprite StarSprite()
    {
        const int S = 64; var px = new Color32[S * S]; var poly = new Vector2[10];
        for (int i = 0; i < 10; i++) { float a = Mathf.PI / 2 + i * Mathf.PI / 5, r = i % 2 == 0 ? 30 : 12.5f; poly[i] = new Vector2(32 + Mathf.Cos(a) * r, 32 + Mathf.Sin(a) * r); }
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 3; sy++) for (int sx = 0; sx < 3; sx++) if (Inside(poly, new Vector2(x + (sx + .5f) / 3f, y + (sy + .5f) / 3f))) hits++;
                px[y * S + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 9));
            }
        var t = Tex(S, S, px, false, false); return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f), 100);
    }
    // dark red frame for taking damage: transparent in the middle, full at the edges
    public static Sprite VignetteSprite()
    {
        const int S = 256; var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float u = Mathf.Abs((x + .5f) / S * 2 - 1), v = Mathf.Abs((y + .5f) / S * 2 - 1), d = Mathf.Pow(Mathf.Pow(u, 3.2f) + Mathf.Pow(v, 3.2f), 1 / 3.2f), n = Fbm(x / 18f, y / 18f, 44, 14, 3) - .45f;
                float a = Mathf.Clamp01((d - .62f + n * .16f) / .45f); px[y * S + x] = new Color32(255, 255, 255, (byte)(255 * a * a * (3 - 2 * a)));
            }
        var t = Tex(S, S, px, false, false); return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f), 100);
    }
    // arc at the top of a circle: points to where a shot came from
    public static Sprite ArcSprite()
    {
        const int S = 256; var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float dx = x + .5f - S / 2f, dy = y + .5f - S / 2f, r = Mathf.Sqrt(dx * dx + dy * dy) / (S / 2f), an = Mathf.Abs(Mathf.Atan2(dx, dy)) * Mathf.Rad2Deg;
                float a = Mathf.Clamp01(1 - Mathf.Abs(r - .9f) / .065f) * Mathf.Clamp01((24 - an) / 10f); px[y * S + x] = new Color32(255, 255, 255, (byte)(255 * a));
            }
        var t = Tex(S, S, px, false, false); return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f), 100);
    }
    public static Sprite ArrowSprite()
    {
        const int S = 64; var px = new Color32[S * S];
        var poly = new[] { new Vector2(32, 62), new Vector2(56, 4), new Vector2(32, 18), new Vector2(8, 4) };
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 3; sy++) for (int sx = 0; sx < 3; sx++) if (Inside(poly, new Vector2(x + (sx + .5f) / 3f, y + (sy + .5f) / 3f))) hits++;
                px[y * S + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 9));
            }
        var t = Tex(S, S, px, false, false); return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f), 100);
    }
    static bool Inside(Vector2[] p, Vector2 q)
    {
        bool c = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
        return c;
    }
    public static Sprite RoundSprite(int S = 64, float radius = 16, bool circle = false)
    {
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float a;
                if (circle) a = Mathf.Clamp01(S / 2f - Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(S / 2f, S / 2f)) + .5f);
                else
                {
                    float dx = Mathf.Max(radius - (x + .5f), 0, (x + .5f) - (S - radius)), dy = Mathf.Max(radius - (y + .5f), 0, (y + .5f) - (S - radius));
                    a = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + .5f);
                }
                px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        var t = Tex(S, S, px, false, false);
        return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, circle ? Vector4.zero : new Vector4(radius, radius, radius, radius));
    }
}
