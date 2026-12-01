using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// What the homes are made of: wood, boards, tiles, brick, rugs and pictures are painted by code (on other threads, while the city
// loads); plaster, concrete and gravel are the scanned ones the city uses.
public static class HomeArt
{
    struct Pic { public int w, h; public Color32[] px; }
    static readonly Dictionary<string, Task<Pic>> jobs = new Dictionary<string, Task<Pic>>(); static readonly Dictionary<string, Texture2D> done = new Dictionary<string, Texture2D>();
    static readonly string[] ALL = { "wood:oak", "wood:dark", "wood:walnut", "wood:white", "wood:teak", "floor:oak", "floor:walnut", "floor:tile", "floor:marble", "deck", "brick", "roof", "rug0", "rug1", "rug2", "rug3", "art" };
    public static void Start() { foreach (var n in ALL) { string k = n; if (!jobs.ContainsKey(k)) jobs[k] = Task.Run(() => Paint(k)); } }
    public static Texture2D Get(string k)
    {
        if (done.TryGetValue(k, out var t) && t) return t; if (!jobs.TryGetValue(k, out var j)) jobs[k] = j = Task.Run(() => Paint(k)); Pic p; try { p = j.Result; } catch (Exception x) { Debug.LogException(x); p = new Pic { w = 1, h = 1, px = new[] { new Color32(128, 120, 110, 255) } }; }
        t = Mats.Tex(p.w, p.h, p.px, false, k != "art" && !k.StartsWith("rug")); t.name = k; done[k] = t; return t;
    }

    // ------------------------------------------------------------------ noise that repeats
    static float H(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; } }
    static int Mod(int a, int n) { a %= n; return a < 0 ? a + n : a; }
    static float N(float x, float y, int s, int px, int py)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); float fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); int x0 = Mod(xi, px), y0 = Mod(yi, py), x1 = (x0 + 1) % px, y1 = (y0 + 1) % py;
        float a = H(x0, y0, s), b = H(x1, y0, s), c = H(x0, y1, s), d = H(x1, y1, s); return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }
    static float F(float x, float y, int s, int px, int py, int o = 4) { float v = 0, a = .5f; for (int i = 0; i < o; i++) { v += N(x, y, s + i * 17, px, py) * a; a *= .5f; x *= 2; y *= 2; px *= 2; py *= 2; } return v; }
    static float C01(float v) => v < 0 ? 0 : v > 1 ? 1 : v; static float Step(float a, float b, float x) { x = C01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    static Color Rgb(int h) => new Color((h >> 16 & 255) / 255f, (h >> 8 & 255) / 255f, (h & 255) / 255f); static Color Mix(Color a, Color b, float k) { k = C01(k); return new Color(a.r + (b.r - a.r) * k, a.g + (b.g - a.g) * k, a.b + (b.b - a.b) * k); } static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k);
    static Color32 Q(Color c) => new Color32((byte)(C01(c.r) * 255), (byte)(C01(c.g) * 255), (byte)(C01(c.b) * 255), 255);
    static Pic Fill(int w, int h, Func<int, int, Color> f) { var px = new Color32[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = Q(f(x, y)); return new Pic { w = w, h = h, px = px }; }

    static Pic Paint(string k)
    {
        switch (k)
        {
            case "wood:oak": return Grain(Rgb(0xb78a58), .30f, 1); case "wood:dark": return Grain(Rgb(0x50382a), .34f, 2); case "wood:walnut": return Grain(Rgb(0x74503a), .36f, 3); case "wood:white": return Grain(Rgb(0xe9e7e0), .05f, 4); case "wood:teak": return Grain(Rgb(0x9a6c40), .30f, 5);
            case "floor:oak": return Planks(Rgb(0xb08a60), 8, .55f, 11); case "floor:walnut": return Planks(Rgb(0x6e4c36), 8, .5f, 12); case "deck": return Planks(Rgb(0x8f6a46), 8, .25f, 13);
            case "floor:tile": return Fill(256, 256, (x, y) => { int tx = x / 128, ty = y / 128, gx = x % 128, gy = y % 128; if (gx < 3 || gy < 3) return Rgb(0xa5a199); float e = Math.Min(Math.Min(gx - 3, 127 - gx), Math.Min(gy - 3, 127 - gy)); return Mul(Rgb(0xdcd9d1), .95f + H(tx, ty, 5) * .06f + (F(x / 32f, y / 32f, 6, 8, 8) - .5f) * .07f - (e < 3 ? .05f : 0)); });
            case "floor:marble": return Fill(512, 512, (x, y) => { int tx = x / 256, ty = y / 256, gx = x % 256, gy = y % 256; if (gx < 2 || gy < 2) return Rgb(0xb9b5ad); int s = 40 + tx * 7 + ty * 13; float u = gx / 64f, v = gy / 64f, w = F(u + s, v, s, 64, 64) * 3.2f; float vein = Math.Abs((float)Math.Sin((u * .9f + v * 1.3f + w) * 2.2f)); vein = Step(.16f, 0, vein); float cloud = F(u * .7f, v * .7f, s + 3, 64, 64); return Mix(Mul(Rgb(0xe9e6df), .94f + cloud * .1f), Rgb(0x8f8b86), vein * .55f * cloud * 1.6f); });
            case "brick": return Fill(256, 256, (x, y) => { int row = y / 32, off = row % 2 * 32, bx = Mod(x - off, 256) / 64, gx = Mod(x - off, 64), gy = y % 32; float n = F(x / 16f, y / 16f, 21, 16, 16); if (gx < 4 || gy < 4) return Mul(Rgb(0xb7a893), .86f + n * .22f); float t = H(bx, row, 22); return Mul(Mix(Rgb(0x8e4a36), Rgb(0x6f3427), t), .78f + n * .44f + (H(bx, row, 23) > .86f ? .2f : 0)); });
            case "roof": return Fill(256, 256, (x, y) => { int cx = x / 32, cy = y / 32; float a = (x % 32 + .5f) / 32f, b = (y % 32 + .5f) / 32f; float round = .62f + .38f * (float)Math.Sin(a * Math.PI), lip = b < .1f ? .62f : 1 - b * .10f, t = .86f + H(cx, cy, 31) * .22f, n = .93f + F(x / 16f, y / 16f, 32, 16, 16) * .14f; float v = round * lip * t * n; return new Color(v, v, v); });
            case "rug0": return Rug(Rgb(0x7c1f1c), Rgb(0xe7d3a8), Rgb(0x1f3350), Rgb(0xc58a3a), 0); case "rug1": return Rug(Rgb(0x23304a), Rgb(0xd9d2c0), Rgb(0x8b9bb0), Rgb(0xb5722f), 1); case "rug2": return Rug(Rgb(0xd8cfbd), Rgb(0x5c5346), Rgb(0xa79a83), Rgb(0x8c5a3c), 2); case "rug3": return Rug(Rgb(0x6b2f4a), Rgb(0xe9d8c4), Rgb(0x2f5d62), Rgb(0xd8a03a), 3);
            default: return Pictures();
        }
    }
    // the grain runs up and down, one metre to the picture
    static Pic Grain(Color c, float k, int s) => Fill(256, 256, (x, y) => { float u = x / 256f, v = y / 256f, w = F(u * 6, v * 2, s * 50, 6, 2, 3); float ring = .5f + .5f * (float)Math.Sin((u * 14 + w * 2.6f) * 6.2831853f), fine = F(u * 96, v * 4, s * 50 + 7, 96, 4, 2); return Mul(c, 1 - k * .5f + k * (ring * .35f + fine * .65f)); });
    static Pic Planks(Color c, int n, float seam, int s) => Fill(256, 256, (x, y) =>
    {
        int w = 256 / n, p = x / w, gx = x % w; int joint = (int)(H(p, 1, s) * 256), yy = Mod(y - joint, 256); float tone = .84f + H(p, yy < 128 ? 2 : 3, s) * .26f; float fine = F(x / 256f * 90 + p * 9.7f, yy / 256f * 4, s + 5, 90, 4, 3), wave = F(x / 256f * 16 + p * 3.1f, yy / 256f * 3, s + 8, 16, 3, 2); float v = tone * (.80f + fine * .26f + wave * .14f); if (gx < 1 || s == 13 && gx < 3) v *= seam; if (yy < 2 || yy >= 128 && yy < 130) v *= .5f + seam * .5f; return Mul(c, v);
    });
    static Pic Rug(Color a, Color b, Color c, Color d, int kind)
    {
        const int W = 256, HH = 384; return Fill(W, HH, (x, y) =>
        {
            float u = (x + .5f) / W, v = (y + .5f) / HH, ex = Math.Min(u, 1 - u) * W, ey = Math.Min(v, 1 - v) * HH, e = Math.Min(ex, ey), weave = .90f + .10f * H(x, y, 60 + kind) + ((x + y) % 2 == 0 ? .03f : 0); Color q = a;
            if (kind == 1) { float z = Math.Abs(Mod(x, 64) - 32) / 32f; float band = (v * 12 + z * .8f) % 1f; q = band < .12f ? b : band > .5f && band < .56f ? c : a; if (e < 14) q = e < 4 ? d : b; }
            else if (kind == 2) { float dx = Mod(x, 64) - 32, dy = Mod(y, 64) - 32, m = Math.Abs(dx) + Math.Abs(dy); q = m < 6 ? d : m > 20 && m < 23 ? b : Math.Abs(m - 31) < 1.4f ? c : a; if (e < 10) q = c; if (e < 4) q = b; }
            else if (kind == 3) { float r = (float)Math.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f) * 2.25f); int ring = (int)(r * 14); q = ring % 4 == 0 ? a : ring % 4 == 1 ? b : ring % 4 == 2 ? c : d; if (r > .62f) q = a; if (e < 12) q = e < 4 ? d : b; }
            else
            {
                float dx = Math.Abs(u - .5f) * 2, dy = Math.Abs(v - .5f) * 2; float m = dx / .62f + dy / .78f; if (m < 1) { q = m < .30f ? d : m < .36f ? b : m < .62f ? c : m < .68f ? b : a; float px = Math.Abs(Mod(x, 24) - 12) + Math.Abs(Mod(y, 24) - 12); if (m > .68f && px < 4) q = d; } else { float px = Math.Abs(Mod(x, 40) - 20) + Math.Abs(Mod(y, 40) - 20); if (px < 5) q = d; else if (px > 9 && px < 11) q = b; }
                if (e < 34) { q = c; int t = Mod((int)(ex < ey ? y : x), 24) - 12; if (Math.Abs(t) + Math.Abs(e - 17) < 9) q = d; if (Math.Abs(t) + Math.Abs(e - 17) < 4) q = b; if (e > 31 || e < 4) q = b; }
            }
            return Mul(q, weave);
        });
    }

    // ------------------------------------------------------------------ eight pictures for the walls, side by side
    static Pic Pictures() => Fill(1024, 512, (x, y) => { int i = x / 256 + y / 256 * 4; float u = (x % 256 + .5f) / 256f, v = (y % 256 + .5f) / 256f; var c = Picture(i, u, v); return Mul(c, .95f + .07f * F(u * 40, v * 40, 90 + i, 64, 64, 2)); });
    static float Dist(float u, float v, float a, float b) => (float)Math.Sqrt((u - a) * (u - a) + (v - b) * (v - b));
    static float Pill(float u, float v, float x, float y0, float y1, float r) { float y = v < y0 ? y0 : v > y1 ? y1 : v; return Dist(u, v, x, y) - r; }
    static float Wave(float u, float a, int s) => a + .05f * (float)Math.Sin(u * 7 + s) + .03f * (float)Math.Sin(u * 17 + s * 2.3f);
    static Color Picture(int i, float u, float v)
    {
        switch (i)
        {
            case 0:      // the sun goes down behind the mesas
                {
                    var c = Mix(Rgb(0xf6b25a), Rgb(0x6a3d78), Step(.25f, 1, v)); float s = Dist(u, v, .6f, .46f); if (s < .13f) c = Rgb(0xfff0bd); else c = Mix(c, Rgb(0xffcf7a), Step(.34f, .13f, s) * .6f); float m = .40f + (u > .08f && u < .34f ? .13f : 0) + (u > .78f && u < .92f ? .2f : 0) + .012f * (float)Math.Sin(u * 60); if (v < m) c = Rgb(0xa1462f); if (v < Wave(u, .24f, 3)) c = Rgb(0x6b2b2a); if (v < Wave(u, .12f, 8)) c = Rgb(0x35181f); return c;
                }
            case 1:      // the city at night
                {
                    var c = Mix(Rgb(0x33205c), Rgb(0x0b0f2b), Step(.2f, 1, v)); int col = (int)(u * 16); float h = .28f + H(col, 2, 7) * .5f; if (v < h && v > .2f) { c = Rgb(0x11122a); int wx = (int)(u * 96), wy = (int)(v * 64); if (wx % 2 == 0 && wy % 2 == 0 && H(wx, wy, 9) > .45f) c = H(wx, wy, 10) > .8f ? Rgb(0xff5aa0) : H(wx, wy, 10) > .6f ? Rgb(0x5ad1ff) : Rgb(0xffd27a); } if (v <= .2f) { float r = .4f - v; float hh = .28f + H(col, 2, 7) * .5f; c = r < hh && H((int)(u * 60), (int)(v * 40), 3) > .5f ? Rgb(0x4a2f6e) : Rgb(0x14143a); } return c;
                }
            case 2: { var c = Rgb(0xefe6d2); if (Dist(u, v, .38f, .58f) < .25f) c = Rgb(0x2f7f86); if (Dist(u, v, .64f, .46f) < .21f) c = Dist(u, v, .38f, .58f) < .25f ? Rgb(0x1c4a4f) : Rgb(0xe0a23a); if (Dist(u, v, .5f, .26f) < .12f) c = Rgb(0xd9614a); if (Math.Abs(u - v * .6f - .18f) < .006f) c = Rgb(0x2a2a2e); return c; }
            case 3:      // a cactus and the moon
                {
                    var c = Mix(Rgb(0x2f6a70), Rgb(0x13303d), v); float m = Dist(u, v, .66f, .7f); if (m < .14f) c = Rgb(0xf6ecc9); else c = Mix(c, Rgb(0x8fc0b8), Step(.4f, .14f, m) * .35f); if (H((int)(u * 70), (int)(v * 70), 4) > .985f && v > .4f) c = Rgb(0xdfeee6); float p = Math.Min(Pill(u, v, .42f, .1f, .66f, .062f), Math.Min(Pill(u, v, .27f, .36f, .52f, .04f), Math.Min(Pill(u, v, .56f, .32f, .46f, .04f), Math.Min(v > .32f && v < .39f && u > .27f && u < .42f ? -1 : 1, v > .28f && v < .35f && u > .42f && u < .56f ? -1 : 1)))); if (p < 0) c = Mul(Rgb(0x1d4b36), .85f + .3f * (float)Math.Abs(Math.Sin(u * 90))); if (v < Wave(u, .16f, 5)) c = Rgb(0x0c1c22); return c;
                }
            case 4:      // poppies
                {
                    var c = Mix(Rgb(0xf3efe2), Rgb(0xdfe9df), v); for (int k = 0; k < 6; k++) { float fx = .14f + k * .145f, fy = .46f + H(k, 1, 2) * .34f; if (v < fy && Math.Abs(u - fx - .02f * (float)Math.Sin(v * 9 + k)) < .007f) c = Rgb(0x4f7a45); }
                    for (int k = 0; k < 6; k++) { float fx = .14f + k * .145f, fy = .46f + H(k, 1, 2) * .34f, a = (float)Math.Atan2(v - fy, u - fx), d = Dist(u, v, fx, fy), r = .085f + .016f * (float)Math.Sin(a * 4 + k); if (d < r) c = d < .022f ? Rgb(0x241a1c) : Mix(Rgb(0xd63a2f), Rgb(0xf07a4a), d / r * (.6f + .4f * (float)Math.Sin(a * 9))); } return c;
                }
            case 5:      // blue mountains and a lake
                {
                    var c = Mix(Rgb(0xf8d9b0), Rgb(0x7fb0d0), Step(.45f, 1, v)); if (Dist(u, v, .3f, .78f) < .07f) c = Rgb(0xfff6dc); int[] cols = { 0xa9c3d6, 0x6f97b8, 0x47708f, 0x2a4c66 }; for (int k = 0; k < 4; k++) { float h = .62f - k * .085f + .20f * (F(u * (3 + k) + k * 5, .5f, 70 + k, 64, 64) - .5f); if (v < h && v > .28f) c = Rgb(cols[k]); } if (v <= .28f) { c = Mix(Rgb(0x8fb6cc), Rgb(0x2c5670), Step(.28f, 0, v)); if (Math.Sin(v * 190 + Math.Sin(u * 22) * 2) > .86) c = Mul(c, 1.18f); } return c;
                }
            case 6:      // quarter circles
                {
                    int cx = (int)(u * 4), cy = (int)(v * 4); float a = u * 4 - cx, b = v * 4 - cy; int[] p = { 0xe9dfc9, 0xd9563f, 0x22405c, 0xe3a93b, 0x3f7f78, 0x2a2a2e }; int bg = p[(int)(H(cx, cy, 3) * 5.99f)], fg = p[(int)(H(cx, cy, 4) * 5.99f)]; if (bg == fg) fg = 0xf6f1e4; int r = (int)(H(cx, cy, 5) * 4); float qx = (r & 1) == 0 ? a : 1 - a, qy = (r & 2) == 0 ? b : 1 - b; return Rgb(qx * qx + qy * qy < 1 ? fg : bg);
                }
            default: { var c = Rgb(0xf1e7d4); int[] w = { 0x1f3f5f, 0x2f6f8f, 0x67a9b5, 0xc9a24a, 0x143049, 0x3f8f95 }; for (int k = 0; k < 6; k++) if (v < Wave(u + k * .37f, .78f - k * .14f, k * 2)) { c = Rgb(w[k]); if (v > Wave(u + k * .37f, .78f - k * .14f, k * 2) - .012f) c = Rgb(0xf6edda); } return c; }
        }
    }
}

// One material per surface. Inside, every surface also gives back a little of the light that would bounce about in a real room.
public static class HomeMats
{
    static readonly Dictionary<string, Material> all = new Dictionary<string, Material>(); static readonly List<(Material m, Color c)> glow = new List<(Material, Color)>(); static readonly List<(Material m, Color c)> lamps = new List<(Material, Color)>();
    static Texture2D pal; static readonly Dictionary<string, int> cell = new Dictionary<string, int>(); const int PAL = 32;
    static Color Hex(string h) => ColorUtility.TryParseHtmlString("#" + h, out var c) ? c : Color.gray;
    // where a plain colour lives in the little palette
    public static Vector2 Cell(string hex)
    {
        if (!pal) { pal = new Texture2D(PAL, PAL, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "home palette" }; cell.Clear(); }
        if (!cell.TryGetValue(hex, out int i)) { cell[hex] = i = cell.Count; pal.SetPixel(i % PAL, i / PAL, Hex(hex)); pal.Apply(false); } return new Vector2((i % PAL + .5f) / PAL, (i / PAL + .5f) / PAL);
    }
    public static bool Plain(string group) => group == "fab" || group == "leather" || group == "carpet";
    static Material Tex(Texture2D t, Vector2 tile, Color tint, float smooth, bool inside)
    {
        var m = new Material(inside ? Game.I.tLitEmissive : Game.I.tLit); m.SetTexture("_BaseMap", t); m.SetTextureScale("_BaseMap", tile); m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0); if (inside) { m.SetTexture("_EmissionMap", t); Bounce(m, tint); } return m;
    }
    // the scanned plaster is about 81 % white
    static Color Plaster(string h) { var c = Hex(h); return new Color(c.r / .81f, c.g / .81f, c.b / .81f); }
    static void Bounce(Material m, Color tint) { glow.Add((m, tint.linear)); }
    static Material Ground(string id, float meshUv, float tile, string macro, float macroTile, Color tint, float smooth, float bump, bool inside) { var m = Mats.Ground(id, meshUv, tile, macro, macroTile, tint, smooth, bump); if (inside) Bounce(m, tint); return m; }
    public static Material Get(string key, bool inside)
    {
        string k = key + (inside ? " in" : ""); if (all.TryGetValue(k, out var m) && m) return m; int c = key.IndexOf(':'); string g = c > 0 ? key.Substring(0, c) : key, v = c > 0 ? key.Substring(c + 1) : ""; m = Make(g, v, key, inside); m.name = "home " + k; all[k] = m; return m;
    }
    static Material Make(string g, string v, string key, bool inside)
    {
        switch (g)
        {
            case "fab": case "leather": case "carpet": Cell("888888"); return Tex(pal, Vector2.one, Color.white, g == "leather" ? .42f : .06f, inside);
            case "paint": return Ground("white_stucco", 1, 1.7f, null, 1, Plaster(v), .45f, .30f, inside);
            case "stucco": return Ground("white_stucco", 1, 2.3f, "macro_concrete", 14, Plaster(v), .55f, .9f, false);
            case "concrete": return Ground("concrete_pavement_02", 1, 2.4f, "macro_concrete", 24, new Color(.96f, .95f, .93f), .7f, 1, false);
            case "gravel": return Ground("sandy_gravel", 6.25f, 2.6f, "macro_sand", 30, new Color(1f, .95f, .88f), .7f, 1, false);
            case "wood": return Tex(HomeArt.Get(key), Vector2.one, Color.white, v == "white" ? .5f : .38f, inside);
            case "floor": if (v == "concrete") return Ground("concrete_pavement_02", 1, 3, null, 1, new Color(.82f, .81f, .8f), .85f, .4f, inside); return Tex(HomeArt.Get(key), v == "tile" ? Vector2.one / .6f : v == "marble" ? Vector2.one / 1.2f : new Vector2(1 / 1.12f, 1 / 1.4f), Color.white, v == "marble" ? .86f : v == "tile" ? .7f : .48f, inside);
            case "deck": return Tex(HomeArt.Get(key), new Vector2(1 / .96f, 1 / 1.8f), Color.white, .3f, false);
            case "brick": return Tex(HomeArt.Get(key), new Vector2(1 / .88f, 1 / .6f), Color.white, .1f, inside);
            case "roof": return Tex(HomeArt.Get("roof"), Vector2.one * (2 / 1.6f), Hex(v), .18f, false);
            case "art": return Tex(HomeArt.Get("art"), Vector2.one, Color.white, .12f, inside);
            case "mirror": { var m = Mats.Lit(new Color(.62f, .65f, .67f), .94f, 1); return m; }
            case "glass": return Kit.glassMat;
            case "water": return Mats.Glass(new Color(.18f, .55f, .62f, .6f));
            case "emit": { bool warm = v == "warm"; var e = warm ? new Color(1f, .70f, .40f) : new Color(1f, .96f, .88f); var m = Mats.Emissive(warm ? new Color(.95f, .86f, .70f) : Color.white, e, .3f); lamps.Add((m, e)); return m; }
            default: if (g.StartsWith("rug")) return Tex(HomeArt.Get(key), Vector2.one, Color.white, .03f, inside); Debug.LogWarning("[HOMES] no material " + key); return Mats.Lit(Color.magenta);
        }
    }
    // called now and then: lamps are brighter after dark, and then the rooms live from their light
    public static void Tick(float night) { float k = Mathf.Lerp(.10f, .30f, night); foreach (var (m, c) in glow) if (m) Mats.SetEmission(m, c * k); float l = Mathf.Lerp(.9f, 2.1f, night); foreach (var (m, c) in lamps) if (m) Mats.SetEmission(m, c * l); }
}
