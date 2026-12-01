using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Random = System.Random;

// What is on: five television channels drawn by code, twelve pictures a second, only on sets that are switched on and in view.
public class HomeTv
{
    const int W = 128, H = 72; public readonly Transform t; readonly Texture2D tex; readonly Color32[] px = new Color32[W * H]; readonly Material mat; readonly Renderer rend; readonly AudioSource snd; public bool On { get; private set; } public int channel; public int Frames { get; private set; } float next, noise; int seed = 7;
    public static readonly string[] NAMES = { "KDRY News 4", "Desert Drift", "Spin It Big", "Coyote Theatre", "Weather Now" };
    public HomeTv(Transform p, Vector3 at, float yaw, float w, float h)
    {
        var g = new GameObject("tv picture"); t = g.transform; t.SetParent(p, false); t.localPosition = at; t.localRotation = Quaternion.Euler(0, yaw, 0); var mb = new MB(); mb.Quad(new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(-w / 2, -h / 2, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0)); var m = RoomKind.ToMesh(mb, "tv"); g.AddComponent<MeshFilter>().sharedMesh = m; rend = g.AddComponent<MeshRenderer>(); rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "tv" }; mat = Mats.Unlit(Color.white); mat.SetTexture("_BaseMap", tex); rend.sharedMaterial = mat; rend.enabled = false; snd = Sfx.Loop(g, Sfx.Murmur ? Sfx.Murmur : Sfx.City, 0, 14); snd.Stop();
    }
    public void Set(bool on, int ch = -1) { if (ch >= 0) channel = ch % NAMES.Length; On = on; rend.enabled = on; noise = .28f; next = 0; if (!on) { snd.Stop(); return; } HomeRadio.Channel(channel, out var c, out float v, out float pitch); snd.clip = c; snd.pitch = pitch; snd.volume = v; if (c) { snd.time = UnityEngine.Random.value * c.length * .8f; snd.Play(); } }
    public void Tick(float dt, float bright)
    {
        if (!On) return; next -= dt; if (next > 0) return; next = 1 / 12f; noise -= 1 / 12f; Frames++; float time = Time.time; if (noise > 0) Static(); else switch (channel) { case 0: News(time); break; case 1: Race(time); break; case 2: Show(time); break; case 3: West(time); break; default: Weather(time); break; } tex.SetPixels32(px); tex.Apply(false); mat.SetColor("_BaseColor", Color.white * bright);
    }
    public Color32 Sample(int x, int y) => px[y * W + x];

    // ------------------------------------------------------------------ drawing
    float Rnd() { unchecked { seed = seed * 1103515245 + 12345; return (seed >> 16 & 0x7fff) / 32768f; } }
    static Color32 C(int h) => new Color32((byte)(h >> 16), (byte)(h >> 8), (byte)h, 255);
    void Dot(int x, int y, Color32 c) { if ((uint)x < W && (uint)y < H) px[y * W + x] = c; }
    void Box(float x, float y, float w, float h, Color32 c) { int x0 = Mathf.Max(0, (int)x), x1 = Mathf.Min(W, (int)(x + w)), y0 = Mathf.Max(0, (int)y), y1 = Mathf.Min(H, (int)(y + h)); for (int j = y0; j < y1; j++) for (int i = x0; i < x1; i++) px[j * W + i] = c; }
    void Disc(float x, float y, float r, Color32 c) { for (int j = (int)(y - r); j <= y + r; j++) for (int i = (int)(x - r); i <= x + r; i++) if ((i - x) * (i - x) + (j - y) * (j - y) <= r * r) Dot(i, j, c); }
    void Sky(int lo, int hi, int y0 = 0) { Color32 a = C(lo), b = C(hi); for (int y = y0; y < H; y++) { var c = Color32.Lerp(a, b, (y - y0) / (float)(H - y0)); for (int x = 0; x < W; x++) px[y * W + x] = c; } }
    void Static() { for (int i = 0; i < px.Length; i++) { byte v = (byte)(40 + Rnd() * 190); px[i] = new Color32(v, v, v, 255); } }
    // blocks that read as lettering from the sofa
    void Letters(float x, float y, int n, Color32 c, int s, float size = 1) { for (int i = 0; i < n; i++) { int h = Mathf.Abs(i * 7919 + s * 104729); if (h % 6 == 0) { x += 2 * size; continue; } float w = (1 + h % 3) * size; Box(x, y, w, (2 + h % 2) * size, c); x += w + size; } }
    void News(float t)
    {
        Sky(0x16386b, 0x0a1a3a); for (int i = 0; i < 14; i++) { int h = 14 + i * 37 % 23; Box(i * 10 - 3, 18, 8, h, C(0x0d1530)); for (int k = 0; k < h / 4; k++) if ((i * 5 + k * 3) % 4 != 0) Box(i * 10 - 1 + k % 2 * 3, 20 + k * 4, 2, 2, C(0xe8c66a)); } Disc(92, 48 + Mathf.Sin(t * .6f), 12, C(0x1f5f9a)); Disc(92, 48 + Mathf.Sin(t * .6f), 8, C(0x2f86c8));
        float nod = Mathf.Sin(t * 3.1f) * .6f, talk = Mathf.Abs(Mathf.Sin(t * 9)) > .5f ? 1.6f : .7f; Box(30, 16, 34, 16, C(0x22262e)); Disc(47, 31, 13, C(0x22262e)); Box(44, 16, 6, 18, C(0xe9e6df)); Box(46, 18, 2, 12, C(0xa3222a)); Disc(47, 44 + nod, 8, C(0xc08a63)); Disc(47, 48 + nod, 8, C(0x33231b)); Disc(47, 43 + nod, 7, C(0xc08a63)); Box(43, 45 + nod, 2, 1, C(0x22160f)); Box(50, 45 + nod, 2, 1, C(0x22160f)); Box(45, 39 + nod - talk * .5f, 5, talk, C(0x7a2d2a)); Box(16, 10, 96, 8, C(0x6f7f95)); Box(16, 16, 96, 2, C(0xaebccd));
        Box(0, 0, W, 9, C(0xb01e2a)); Box(0, 9, 34, 5, C(0xf2f2f2)); Letters(2, 10, 9, C(0xb01e2a), 3); float sc = Mathf.Repeat(t * 22, 260); for (int k = 0; k < 3; k++) Letters(W - sc + k * 130, 3, 26, C(0xffffff), k + 1); Box(100, 60, 24, 8, C(0xb01e2a)); Letters(103, 62, 6, C(0xffffff), 5);
    }
    void Race(float t)
    {
        Sky(0xf7b267, 0x4f7fb8, 34); float bend = Mathf.Sin(t * .7f) * 20; for (int i = 0; i < 9; i++) { float mx = Mathf.Repeat(i * 23 - bend * .5f, 190) - 30; for (int k = 0; k < 10; k++) Box(mx + k, 34, 22 - k * 2, 2 + k * .8f, C(0x7b4a3a)); }
        for (int y = 0; y < 34; y++) { float d = 34f / (34 - y + .5f) , z = d * 6 + t * 46, half = 4 + (34 - y) * 1.9f, cx = 64 + bend * (y / 34f) * (y / 34f) * 1.6f; bool st = Mathf.Repeat(z, 8) < 4; for (int x = 0; x < W; x++) { float q = (x - cx) / half; Color32 c = Mathf.Abs(q) < 1 ? Mathf.Abs(q) < .03f && st ? C(0xf2e9c9) : Mathf.Abs(q) > .9f ? C(st ? 0xc23b2e : 0xefe9dc) : C(st ? 0x4a4a4e : 0x46464a) : C(st ? 0xcf9b62 : 0xc08d57); px[y * W + x] = c; } }
        float rx = 64 + Mathf.Sin(t * 1.3f) * 12; void Car(float x, float y, float s, int col) { Box(x - 9 * s, y, 18 * s, 5 * s, C(col)); Box(x - 6 * s, y + 5 * s, 12 * s, 4 * s, C(0x1b2026)); Box(x - 5 * s, y + 6 * s, 10 * s, 2 * s, C(0x7fb6d8)); Box(x - 9 * s, y - 1.5f * s, 4 * s, 2 * s, C(0x111111)); Box(x + 5 * s, y - 1.5f * s, 4 * s, 2 * s, C(0x111111)); Box(x - 8 * s, y + 2 * s, 3 * s, 1.5f * s, C(0xff3b2a)); Box(x + 5 * s, y + 2 * s, 3 * s, 1.5f * s, C(0xff3b2a)); }
        float far = Mathf.Repeat(t * .16f, 1); Car(64 + bend * .5f + 14 * (1 - far) , 27 - far * 24, .25f + far * .9f, 0x2f6fd0); Car(rx, 4, 1.1f, 0xd8232a); Box(4, 62, 30, 7, C(0x101216)); Letters(6, 64, 8, C(0xffd23a), (int)(t * 3)); Box(98, 62, 26, 7, C(0x101216)); Letters(100, 64, 7, C(0xffffff), 4);
    }
    void Show(float t)
    {
        Sky(0x3b0f52, 0x160425); for (int i = 0; i < 16; i++) { float a = i * .39f + t * .25f; for (int r = 20; r < 80; r++) { int x = (int)(64 + Mathf.Cos(a) * r), y = (int)(36 + Mathf.Sin(a) * r); if (i % 2 == 0) Dot(x, y, C(0x6b1f86)); } } int[] col = { 0xe63946, 0xf4c430, 0x2a9d8f, 0x3a86ff, 0xf77f00, 0x8e44ad, 0x43aa8b, 0xffffff }; float spin = t * 2.2f + Mathf.Sin(t * .5f) * 3;
        for (int y = 8; y < 64; y++) for (int x = 36; x < 92; x++) { float dx = x - 64, dy = y - 36, r = dx * dx + dy * dy; if (r > 27 * 27) continue; if (r > 25 * 25) { px[y * W + x] = C((int)(Mathf.Atan2(dy, dx) * 8 + t * 6) % 2 == 0 ? 0xffe9a0 : 0xb8862b); continue; } int k = Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(dy, dx) + spin, 6.2831853f) / 6.2831853f * 16); px[y * W + x] = r < 36 ? C(0xf0d27a) : C(col[k % 8]); }
        Box(62, 60, 4, 8, C(0xffffff)); Disc(18, 34, 6, C(0xd6a27c)); Box(11, 8, 14, 20, C(0x1c2d5a)); Box(16, 12, 4, 15, C(0xf2f2f2)); Disc(18, 38, 5.5f, C(0x2a1b14)); float w = Mathf.Sin(t * 5) * 4; Box(25, 22 + w, 10, 3, C(0x1c2d5a)); Disc(36, 23 + w, 2.4f, C(0xd6a27c)); bool win = Mathf.Repeat(t, 6) > 4.4f; if (win) { Box(20, 2, 88, 10, C(Mathf.Repeat(t * 5, 1) < .5f ? 0xffd23a : 0xff5aa0)); Letters(30, 5, 22, C(0x22062e), 9, 1.2f); for (int i = 0; i < 24; i++) Dot((int)(i * 37.7f + t * 9) % W, H - 1 - (int)Mathf.Repeat(i * 13 + t * 40, H), C(col[i % 8])); } Box(96, 10, 28, 12, C(0x0d0216)); Letters(99, 14, 8, C(0x7dffa8), (int)(t * 2), 1.2f);
    }
    void West(float t)
    {
        Sky(0xf08a4b, 0x51306b, 16); Disc(84, 34, 12, C(0xffe3a0)); for (int x = 0; x < W; x++) { float m = 22 + (Mathf.PerlinNoise(x * .03f + t * .06f, 2) > .55f ? 12 : 0) + Mathf.PerlinNoise(x * .2f + t * .4f, 7) * 2; for (int y = 10; y < m; y++) Dot(x, y, C(0x8a3f35)); float g = 13 + Mathf.PerlinNoise(x * .05f + t * .5f, 4) * 5; for (int y = 0; y < g; y++) Dot(x, y, C(0x2b1418)); }
        for (int i = 0; i < 3; i++) { float cx = Mathf.Repeat(i * 67 - t * 16, 170) - 20; Box(cx, 12, 4, 22, C(0x1c0d12)); Box(cx - 6, 20, 3, 9, C(0x1c0d12)); Box(cx - 6, 19, 7, 3, C(0x1c0d12)); Box(cx + 7, 23, 3, 8, C(0x1c0d12)); Box(cx + 3, 22, 6, 3, C(0x1c0d12)); }
        float b = Mathf.Abs(Mathf.Sin(t * 6)) * 2.4f, g2 = Mathf.Sin(t * 12) * 4; Box(44, 20 + b, 22, 7, C(0x120709)); Box(62, 26 + b, 7, 8, C(0x120709)); Box(66, 31 + b, 7, 4, C(0x120709)); Box(40, 22 + b, 5, 2, C(0x120709)); Box(46 + g2 * .5f, 12 + b, 2, 9, C(0x120709)); Box(50 - g2 * .5f, 12 + b, 2, 9, C(0x120709)); Box(60 + g2 * .5f, 12 + b, 2, 9, C(0x120709)); Box(63 - g2 * .5f, 12 + b, 2, 9, C(0x120709)); Box(52, 27 + b, 6, 10, C(0x120709)); Disc(55, 40 + b, 3, C(0x120709)); Box(50, 41 + b, 11, 1.6f, C(0x120709)); Box(53, 42 + b, 5, 3, C(0x120709)); Box(0, 0, W, 5, C(0)); Box(0, 67, W, 5, C(0)); for (int i = 0; i < 12; i++) Dot((int)(Rnd() * W), (int)(Rnd() * H), C(0xffe9c0));
    }
    void Weather(float t)
    {
        Sky(0x2f7fb8, 0x8fd0f0); Box(8, 8, 74, 56, C(0x2b8f5a)); for (int y = 8; y < 64; y++) for (int x = 8; x < 82; x++) { float n = Mathf.PerlinNoise(x * .06f, y * .06f); if (n > .58f) Dot(x, y, C(0xc9a35a)); else if (n < .3f) Dot(x, y, C(0x2f6fb8)); }
        Disc(28, 46, 6 + Mathf.Sin(t * 3) * .5f, C(0xffd23a)); for (int i = 0; i < 8; i++) { float a = i * .785f + t * .5f; Dot((int)(28 + Mathf.Cos(a) * 9), (int)(46 + Mathf.Sin(a) * 9), C(0xffe680)); } for (int i = 0; i < 3; i++) { float cx = Mathf.Repeat(i * 31 + t * 6, 90), cy = 24 + i * 9; Disc(cx, cy, 5, C(0xf4f7fa)); Disc(cx + 6, cy + 1, 6, C(0xf4f7fa)); Disc(cx + 12, cy, 4, C(0xe3e9ee)); }
        Box(86, 8, 38, 56, C(0x123a5e)); for (int i = 0; i < 4; i++) { float y = 52 - i * 13; Disc(93, y + 3, 3.4f, i == 2 ? C(0xdfe7ee) : C(0xffd23a)); Letters(100, y + 2, 3, C(0xffffff), i + (int)(t / 6)); Letters(110, y + 2, 3, C(0xffb070), i + 4); } float px0 = 60 + Mathf.Sin(t * .8f) * 5; Box(px0 - 5, 0, 12, 22, C(0x7a2f5a)); Disc(px0 + 1, 27, 5, C(0xe0b08c)); Disc(px0 + 1, 31, 5, C(0x5a3018)); Disc(px0 + 1, 26, 4.4f, C(0xe0b08c)); Box(px0 - 13, 16 + Mathf.Sin(t * 2) * 5, 10, 3, C(0x7a2f5a)); Box(0, 0, W, 6, C(0x0d2a46)); Letters(W - Mathf.Repeat(t * 18, 220), 2, 34, C(0xffffff), 6);
    }
}

// Three radio stations with music of our own, composed by code on another thread the first time somebody turns a radio on.
public static class HomeRadio
{
    const int SR = 22050; public static readonly string[] NAMES = { "Mesa Lounge 88.3", "Dust Devil Surf 97.7", "Neon FM 104.1" }; static readonly Task<float[]>[] jobs = new Task<float[]>[3]; static readonly AudioClip[] clips = new AudioClip[3];
    public static void Start() { for (int i = 0; i < 3; i++) if (jobs[i] == null && !clips[i]) { int k = i; jobs[k] = Task.Run(() => k == 0 ? Lounge() : k == 1 ? Surf() : Neon()); } }
    public static AudioClip Clip(int i) { if (clips[i]) return clips[i]; Start(); if (!jobs[i].IsCompleted) return null; float[] d; try { d = jobs[i].Result; } catch (Exception x) { Debug.LogException(x); return null; } var c = AudioClip.Create(NAMES[i], d.Length, 1, SR, false); c.SetData(d, 0); clips[i] = c; jobs[i] = null; return c; }
    // what a television channel sounds like
    public static void Channel(int ch, out AudioClip c, out float vol, out float pitch) { pitch = 1; vol = .22f; switch (ch) { case 0: c = Clip(2); vol = .10f; pitch = .9f; break; case 1: c = Sfx.EngSport ? Sfx.EngSport : Sfx.EngHigh; vol = .16f; pitch = 1.15f; break; case 2: c = Sfx.Murmur; vol = .34f; break; case 3: c = Sfx.Wind; vol = .25f; pitch = .8f; break; default: c = Clip(0); vol = .14f; break; } if (!c) { c = Sfx.Murmur; vol = .16f; } }

    // ------------------------------------------------------------------ instruments
    static double Hz(int midi) => 440 * Math.Pow(2, (midi - 69) / 12.0);
    static void Keys(float[] d, double at, double len, int midi, float v) { int s = (int)(at * SR), n = (int)(len * SR); double w = 2 * Math.PI * Hz(midi) / SR; for (int i = 0; i < n; i++) { double t = i / (double)SR, e = Math.Exp(-t * 1.5) * Math.Min(1, (n - i) / 900.0) * Math.Min(1, i / 120.0); double x = Math.Sin(w * i) + .35 * Math.Sin(w * 2 * i) * Math.Exp(-t * 4) + .12 * Math.Sin(w * 7 * i) * Math.Exp(-t * 9); d[(s + i) % d.Length] += (float)(x * e * v * (1 + .10 * Math.Sin(t * 31))); } }
    static void Bass(float[] d, double at, double len, int midi, float v) { int s = (int)(at * SR), n = (int)(len * SR); double w = 2 * Math.PI * Hz(midi) / SR; for (int i = 0; i < n; i++) { double t = i / (double)SR, e = Math.Exp(-t * 2.4) * Math.Min(1, (n - i) / 500.0) * Math.Min(1, i / 60.0); d[(s + i) % d.Length] += (float)((Math.Sin(w * i) + .3 * Math.Sin(2 * w * i) + .1 * Math.Sin(3 * w * i)) * e * v); } }
    static void Pluck(float[] d, double at, double len, int midi, float v, float bright, Random r) { int s = (int)(at * SR), n = (int)(len * SR), p = Math.Max(2, (int)(SR / Hz(midi))); var buf = new float[p]; for (int i = 0; i < p; i++) buf[i] = (float)(r.NextDouble() * 2 - 1); int k = 0; float last = 0; for (int i = 0; i < n; i++) { float x = buf[k], nx = buf[(k + 1) % p]; buf[k] = (x * bright + nx * (1 - bright)) * .9965f; k = (k + 1) % p; last += (x - last) * .7f; float trem = 1 + .22f * (float)Math.Sin(i * 2 * Math.PI * 6.2 / SR); d[(s + i) % d.Length] += last * v * trem * Math.Min(1, (n - i) / 700f); } }
    static void Saw(float[] d, double at, double len, int midi, float v, double cut) { int s = (int)(at * SR), n = (int)(len * SR); double ph = 0, ph2 = 0, st = Hz(midi) / SR; float l1 = 0, l2 = 0; for (int i = 0; i < n; i++) { ph += st; if (ph > 1) ph -= 1; ph2 += st * 1.007; if (ph2 > 1) ph2 -= 1; float x = (float)(ph + ph2 - 1), c = (float)(cut * (.35 + .65 * Math.Exp(-i / (SR * .16)))); l1 += (x - l1) * c; l2 += (l1 - l2) * c; d[(s + i) % d.Length] += l2 * v * Math.Min(1, (n - i) / 300f) * Math.Min(1, i / 40f); } }
    static void Kick(float[] d, double at, float v) { int s = (int)(at * SR), n = (int)(.28 * SR); double ph = 0; for (int i = 0; i < n; i++) { double t = i / (double)SR; ph += 2 * Math.PI * (46 + 120 * Math.Exp(-t * 34)) / SR; d[(s + i) % d.Length] += (float)(Math.Sin(ph) * Math.Exp(-t * 11) * v); } }
    static void Noise(float[] d, double at, double len, float v, float tone, double decay, Random r) { int s = (int)(at * SR), n = (int)(len * SR); float l = 0; for (int i = 0; i < n; i++) { float x = (float)(r.NextDouble() * 2 - 1); l += (x - l) * tone; d[(s + i) % d.Length] += (x - l) * v * (float)Math.Exp(-i / (double)SR * decay); } }
    static float[] Level(float[] d) { float pk = .01f; foreach (var x in d) pk = Math.Max(pk, Math.Abs(x)); for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Tanh(d[i] / pk * 1.35) * .78f; return d; }
    // slow chords, a walking bass and brushes
    static float[] Lounge()
    {
        double beat = 60 / 84.0; int bars = 16; var d = new float[(int)(bars * 4 * beat * SR)]; var r = new Random(3); int[][] ch = { new[] { 53, 57, 60, 64 }, new[] { 52, 55, 59, 62 }, new[] { 50, 53, 57, 60 }, new[] { 55, 59, 62, 65 } }; int[] root = { 41, 40, 38, 43 }, mel = { 72, 71, 69, 67, 69, 72, 74, 76, 74, 72, 69, 67, 65, 67, 69, 71 };
        for (int b = 0; b < bars; b++) { double t0 = b * 4 * beat; var c = ch[b % 4]; foreach (var m in c) { Keys(d, t0 + r.NextDouble() * .012, beat * 2.2, m, .16f); Keys(d, t0 + beat * 2.5, beat * 1.4, m, .11f); } int[] walk = { 0, 4, 7, 9 }; for (int q = 0; q < 4; q++) { Bass(d, t0 + q * beat, beat * .95, root[b % 4] + walk[(q + b) % 4] - (q == 0 ? walk[(q + b) % 4] : 0), .30f); Noise(d, t0 + q * beat, .16, .035f, .35f, 16, r); Noise(d, t0 + (q + .67) * beat, .09, q % 2 == 1 ? .05f : .022f, .3f, 34, r); } if (b % 4 != 3) for (int q = 0; q < 3; q++) if (r.NextDouble() < .78) Keys(d, t0 + (q + (q == 1 ? .67 : 0)) * beat, beat * 1.3, mel[(b * 3 + q) % mel.Length], .13f); } return Level(d);
    }
    // a twanging guitar over tom-toms
    static float[] Surf()
    {
        double beat = 60 / 152.0; int bars = 16; var d = new float[(int)(bars * 4 * beat * SR)]; var r = new Random(9); int[] root = { 40, 40, 45, 40, 43, 45, 47, 40 }, riff = { 0, 0, 3, 5, 7, 5, 3, 0, 0, 3, 5, 6, 5, 3, 0, -2 };
        for (int b = 0; b < bars; b++) { double t0 = b * 4 * beat; int ro = root[b % 8]; for (int q = 0; q < 8; q++) { Pluck(d, t0 + q * beat * .5, beat * .9, ro + 12 + riff[(q + b % 2 * 8) % 16], .30f, .55f, r); if (b % 8 >= 4) Pluck(d, t0 + q * beat * .5 + .004, beat * .6, ro + 24 + riff[(q * 2 + b) % 16], .14f, .5f, r); } for (int q = 0; q < 4; q++) { Bass(d, t0 + q * beat, beat * .85, ro, .26f); if (q % 2 == 0) Kick(d, t0 + q * beat, .5f); else { Noise(d, t0 + q * beat, .18, .24f, .12f, 22, r); Noise(d, t0 + (q + .5) * beat, .12, .12f, .12f, 28, r); } Noise(d, t0 + (q + .5) * beat, .05, .05f, .6f, 60, r); } } return Level(d);
    }
    // machines at night
    static float[] Neon()
    {
        double beat = 60 / 108.0; int bars = 16; var d = new float[(int)(bars * 4 * beat * SR)]; var r = new Random(21); int[] root = { 45, 41, 48, 43 }; int[][] arp = { new[] { 0, 7, 12, 15 }, new[] { 0, 7, 12, 16 }, new[] { 0, 7, 12, 16 }, new[] { 0, 7, 11, 14 } }; int[] lead = { 76, 74, 72, 69, 72, 74, 76, 79, 77, 76, 72, 74, 71, 67, 71, 74 };
        for (int b = 0; b < bars; b++) { double t0 = b * 4 * beat; int c = b % 4; for (int q = 0; q < 16; q++) { Saw(d, t0 + q * beat * .25, beat * .22, root[c] - 12 + (q % 8 == 6 ? 12 : 0), .30f, .16); Saw(d, t0 + q * beat * .25, beat * .24, root[c] + 12 + arp[c][q % 4], .09f, .34); } foreach (int m in new[] { 0, 3 + (c == 0 ? 0 : 1), 7 }) Saw(d, t0, beat * 4, root[c] + 12 + m, .07f, .08); for (int q = 0; q < 4; q++) { Kick(d, t0 + q * beat, .55f); if (q % 2 == 1) Noise(d, t0 + q * beat, .24, .26f, .1f, 15, r); Noise(d, t0 + (q + .5) * beat, .06, .07f, .6f, 50, r); } if (b >= 8) Saw(d, t0, beat * 1.8, lead[b % 16], .12f, .3); if (b >= 8) Saw(d, t0 + beat * 2, beat * 1.8, lead[(b + 5) % 16], .11f, .3); } return Level(d);
    }
}
