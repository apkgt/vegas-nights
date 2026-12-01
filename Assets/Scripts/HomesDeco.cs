using System.Collections.Generic;
using UnityEngine;

// Walls and furniture out of simple shapes: one mesh per material, and next to it the solid boxes people bump into, window panes, lamps
// and marks (where somebody stands to use something). Nothing here touches the scene. Every piece has its back at z = 0 and looks along
// +z; At(...) says where that is, End() goes back.
public class Deco
{
    public readonly Dictionary<string, MB> parts = new Dictionary<string, MB>(), hull = new Dictionary<string, MB>(); public bool shell;      // hull: walls, roof, ground (while shell is set), always there; parts: what is inside, only while you are close
    public readonly List<(Vector3 c, Vector3 s, float yaw)> solids = new List<(Vector3, Vector3, float)>(), panes = new List<(Vector3, Vector3, float)>();
    public readonly List<(Vector3 p, float range, float power)> lights = new List<(Vector3, float, float)>(); public readonly List<(string name, Vector3 p, float yaw)> marks = new List<(string, Vector3, float)>();
    Vector3 o; float yaw, cs = 1, sn; readonly Stack<(Vector3 o, float yaw)> st = new Stack<(Vector3, float)>(); readonly System.Random rnd; public Deco(int seed) { rnd = new System.Random(seed); }
    float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble(); string One(params string[] s) => s[rnd.Next(s.Length)];

    // ------------------------------------------------------------------ where
    Vector3 P(Vector3 v) => new Vector3(o.x + v.x * cs + v.z * sn, o.y + v.y, o.z - v.x * sn + v.z * cs); Vector3 D(Vector3 v) => new Vector3(v.x * cs + v.z * sn, v.y, -v.x * sn + v.z * cs);
    void Turn(Vector3 p, float y) { o = p; yaw = y; cs = Mathf.Cos(y * Mathf.Deg2Rad); sn = Mathf.Sin(y * Mathf.Deg2Rad); }
    public void At(float x, float y, float z, float a = 0) { st.Push((o, yaw)); Turn(P(new Vector3(x, y, z)), yaw + a); }
    public void End() { var s = st.Pop(); Turn(s.o, s.yaw); }
    public void Mark(string n, float x, float y, float z, float a = 0) => marks.Add((n, P(new Vector3(x, y, z)), yaw + a));
    public void Lamp(float x, float y, float z, float range, float power) => lights.Add((P(new Vector3(x, y, z)), range, power));
    public void Solid(float x0, float x1, float y0, float y1, float z0, float z1) => solids.Add((P(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)), new Vector3(x1 - x0, y1 - y0, z1 - z0), yaw));
    public void Pane(float x0, float x1, float y0, float y1, float z0, float z1) => panes.Add((P(new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)), new Vector3(x1 - x0, y1 - y0, z1 - z0), yaw));

    // ------------------------------------------------------------------ shapes
    MB M(string mat) { var d = shell ? hull : parts; if (!d.TryGetValue(mat, out var m)) d[mat] = m = new MB(); return m; }
    void Done(MB m, int i) { for (; i < m.v.Count; i++) { m.v[i] = P(m.v[i]); m.n[i] = D(m.n[i]); } }
    public void Box(string mat, float x0, float x1, float y0, float y1, float z0, float z1, bool solid = false) { var m = M(mat); int i = m.v.Count; m.Box(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), 1, true, true); Done(m, i); if (solid) Solid(x0, x1, y0, y1, z0, z1); }
    public void Slab(string mat, float x, float y, float z, float w, float h, float l, float ax, float ay = 0, float az = 0) { var m = M(mat); int i = m.v.Count; m.BoxR(new Vector3(x, y, z), new Vector3(w, h, l), Quaternion.Euler(ax, ay, az)); Done(m, i); }
    public void Rod(string mat, Vector3 a, Vector3 b, float r) { var d = b - a; if (d.sqrMagnitude < 1e-6f) return; var m = M(mat); int i = m.v.Count; m.BoxR((a + b) / 2, new Vector3(r * 2, r * 2, d.magnitude), Quaternion.LookRotation(d, Mathf.Abs(d.y) > d.magnitude * .9f ? Vector3.right : Vector3.up)); Done(m, i); }
    public void Cyl(string mat, float x, float y, float z, float r0, float r1, float h, int seg = 16, bool cap = true, bool inside = false) { var m = M(mat); int i = m.v.Count; m.Cyl(new Vector3(x, y, z), r0, r1, h, seg, cap); if (inside) m.Cyl(new Vector3(x, y, z), r0, r1, h, seg, false, false); Done(m, i); }
    // a box with round edges: cushions, mattresses, basins
    static readonly Vector3[] AX = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back }, AU = { Vector3.up, Vector3.forward, Vector3.forward, Vector3.right, Vector3.right, Vector3.up }, AV = { Vector3.forward, Vector3.up, Vector3.right, Vector3.forward, Vector3.up, Vector3.right };
    public void Soft(string mat, float x, float y, float z, float w, float h, float l, float r, float ax = 0, float ay = 0, float az = 0, int n = 2)
    {
        var m = M(mat); int i0 = m.v.Count; var q = Quaternion.Euler(ax, ay, az); var c = new Vector3(x, y, z); Vector3 hs = new Vector3(w, h, l) / 2; r = Mathf.Min(r, Mathf.Min(hs.x, Mathf.Min(hs.y, hs.z))); int k = 2 * (n + 1);
        for (int f = 0; f < 6; f++)
        {
            Vector3 W = AX[f], U = AU[f], V = AV[f]; float hu = Mathf.Abs(Vector3.Dot(hs, U)), hv = Mathf.Abs(Vector3.Dot(hs, V)), hw = Mathf.Abs(Vector3.Dot(hs, W)); int s = m.v.Count;
            for (int j = 0; j < k; j++) for (int i = 0; i < k; i++)
                {
                    float gu = i <= n ? -1 + i / (float)n : (i - n - 1) / (float)n, gv = j <= n ? -1 + j / (float)n : (j - n - 1) / (float)n, bu = i <= n ? r - hu : hu - r, bv = j <= n ? r - hv : hv - r;
                    var dir = (U * gu + V * gv + W).normalized; var p = U * bu + V * bv + W * (hw - r) + dir * r; m.v.Add(c + q * p); m.n.Add(q * dir); m.uv.Add(new Vector2(Vector3.Dot(p, U), Vector3.Dot(p, V)));
                }
            for (int j = 0; j + 1 < k; j++) for (int i = 0; i + 1 < k; i++) { int a = s + j * k + i, b = a + 1, d = a + k + 1, e = a + k; m.t.Add(a); m.t.Add(b); m.t.Add(d); m.t.Add(a); m.t.Add(d); m.t.Add(e); }
        }
        Done(m, i0);
    }
    // turned on a lathe: pairs of radius and height, from below
    public void Lathe(string mat, float x, float y, float z, int seg, params float[] p)
    {
        var m = M(mat); int i0 = m.v.Count, n = p.Length / 2; var nn = new Vector2[n - 1]; for (int i = 0; i + 1 < n; i++) nn[i] = new Vector2(p[i * 2 + 3] - p[i * 2 + 1], p[i * 2] - p[i * 2 + 2]).normalized;
        for (int i = 0; i + 1 < n; i++)
        {
            var lo = i > 0 && Vector2.Dot(nn[i - 1], nn[i]) > .6f ? (nn[i - 1] + nn[i]).normalized : nn[i]; var hi = i + 2 < n && Vector2.Dot(nn[i + 1], nn[i]) > .6f ? (nn[i + 1] + nn[i]).normalized : nn[i]; int s = m.v.Count;
            for (int k = 0; k <= seg; k++) { float a = k * Mathf.PI * 2 / seg, ca = Mathf.Cos(a), sa = Mathf.Sin(a); m.v.Add(new Vector3(x + ca * p[i * 2], y + p[i * 2 + 1], z + sa * p[i * 2])); m.v.Add(new Vector3(x + ca * p[i * 2 + 2], y + p[i * 2 + 3], z + sa * p[i * 2 + 2])); m.n.Add(new Vector3(ca * lo.x, lo.y, sa * lo.x)); m.n.Add(new Vector3(ca * hi.x, hi.y, sa * hi.x)); m.uv.Add(new Vector2(k / (float)seg, p[i * 2 + 1])); m.uv.Add(new Vector2(k / (float)seg, p[i * 2 + 3])); }
            for (int k = 0; k < seg; k++) { int a = s + k * 2; m.t.Add(a); m.t.Add(a + 1); m.t.Add(a + 3); m.t.Add(a); m.t.Add(a + 3); m.t.Add(a + 2); }
        }
        Done(m, i0);
    }
    public void Ball(string mat, float x, float y, float z, float r, int seg = 10) { var p = new float[14]; for (int i = 0; i < 7; i++) { float a = -Mathf.PI / 2 + Mathf.PI * i / 6; p[i * 2] = Mathf.Max(0, Mathf.Cos(a) * r); p[i * 2 + 1] = Mathf.Sin(a) * r; } Lathe(mat, x, y, z, seg, p); }
    // a curved sheet: curtains, throws, leaves
    public void Sheet(string mat, int nu, int nv, System.Func<float, float, Vector3> f, bool both = true, float us = 1, float vs = 1)
    {
        var m = M(mat); int i0 = m.v.Count; Vector3 N(float u, float v) { const float e = .004f; return Vector3.Cross(f(u + e, v) - f(u - e, v), f(u, v + e) - f(u, v - e)).normalized; }
        for (int sd = 0; sd < (both ? 2 : 1); sd++)
        {
            int s = m.v.Count; for (int j = 0; j <= nv; j++) for (int i = 0; i <= nu; i++) { float u = i / (float)nu, v = j / (float)nv; m.v.Add(f(u, v)); m.n.Add(N(u, v) * (sd == 0 ? 1 : -1)); m.uv.Add(new Vector2(u * us, v * vs)); }
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { int a = s + j * (nu + 1) + i, b = a + 1, d = a + nu + 2, e = a + nu + 1; if (sd == 0) { m.t.Add(a); m.t.Add(b); m.t.Add(d); m.t.Add(a); m.t.Add(d); m.t.Add(e); } else { m.t.Add(a); m.t.Add(d); m.t.Add(b); m.t.Add(a); m.t.Add(e); m.t.Add(d); } }
        }
        Done(m, i0);
    }
    // a flat picture facing +z, with a part of its texture
    public void Face(string mat, float x0, float x1, float y0, float y1, float z, float u0 = 0, float v0 = 0, float u1 = 1, float v1 = 1) { var m = M(mat); int i = m.v.Count; m.Quad(new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), new Vector3(x0, y0, z), new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0)); Done(m, i); }
    public void Flat(string mat, float x0, float x1, float z0, float z1, float y, float k = 1) { var m = M(mat); int i = m.v.Count; m.Quad(new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), new Vector2(x0 * k, z0 * k), new Vector2(x0 * k, z1 * k), new Vector2(x1 * k, z1 * k), new Vector2(x1 * k, z0 * k)); Done(m, i); }
    public void Tri4(string mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float k = 1) { var m = M(mat); int i = m.v.Count; float w = Vector3.Distance(a, d), h = Vector3.Distance(a, b); m.Quad(a, b, c, d, new Vector2(0, 0), new Vector2(0, h * k), new Vector2(w * k, h * k), new Vector2(w * k, 0)); Done(m, i); }

    // ------------------------------------------------------------------ walls: from a to b, the room is on the left (+z), the wall lies behind the line. Openings: d door, w window, g large glass, o plain gap
    public struct Op { public char k; public float s, w, y0, y1; }
    public static Op Door(float s, float w = .96f, float h = 2.12f) => new Op { k = 'd', s = s, w = w, y0 = 0, y1 = h }; public static Op Gap(float s, float w, float h) => new Op { k = 'o', s = s, w = w, y0 = 0, y1 = h }; public static Op Win(float s, float w, float y0, float y1) => new Op { k = 'w', s = s, w = w, y0 = y0, y1 = y1 }; public static Op Glass(float s, float w, float y1) => new Op { k = 'g', s = s, w = w, y0 = .06f, y1 = y1 };
    public string frame = "kit:PaintWhite", skirt = "kit:PaintWhite";
    public void Wall(float ax, float az, float bx, float bz, float y0, float y1, float t, string outer, string inner, float ext, params Op[] ops)
    {
        float dx = bx - ax, dz = bz - az, L = Mathf.Sqrt(dx * dx + dz * dz); At(ax, 0, az, Mathf.Atan2(-dz, dx) * Mathf.Rad2Deg); System.Array.Sort(ops, (p, q) => p.s.CompareTo(q.s)); float x = -ext;
        void Piece(float x0, float x1, float a, float b, bool foot) { if (x1 - x0 < .004f || b - a < .004f) return; Box(outer, x0, x1, a, b, -t, -t / 2); Box(inner, x0, x1, a, b, -t / 2, 0); Solid(x0, x1, a, b, -t, 0); if (foot && skirt != null) { Box(skirt, Mathf.Max(0, x0), Mathf.Min(L, x1), y0, y0 + .085f, 0, .014f); if (outer == inner) Box(skirt, Mathf.Max(0, x0), Mathf.Min(L, x1), y0, y0 + .085f, -t - .014f, -t); } }
        foreach (var p in ops)
        {
            float x0 = p.s - p.w / 2, x1 = p.s + p.w / 2, o0 = y0 + p.y0, o1 = y0 + p.y1; Piece(x, x0, y0, y1, true); Piece(x0, x1, y0, o0, p.y0 > .1f); Piece(x0, x1, o1, y1, false); x = x1; if (p.k == 'o') continue;
            float f = p.k == 'g' ? .05f : .07f, e = p.k == 'g' ? 0 : .022f; Box(frame, x0 - e, x0 + f, o0 - e, o1 + e, -t - e, e); Box(frame, x1 - f, x1 + e, o0 - e, o1 + e, -t - e, e); Box(frame, x0 + f, x1 - f, o1 - f, o1 + e, -t - e, e); if (p.k == 'd') continue;
            Box(frame, x0 + f, x1 - f, o0 - e, o0 + f, -t - e, e); Box("glass", x0 + f, x1 - f, o0 + f, o1 - f, -t * .5f - .006f, -t * .5f + .006f); Pane(x0, x1, o0, o1, -t * .5f - .05f, -t * .5f + .05f); int mull = Mathf.Max(0, Mathf.RoundToInt(p.w / (p.k == 'g' ? 1.9f : 1.15f)) - 1); for (int i = 1; i <= mull; i++) { float mx = Mathf.Lerp(x0, x1, i / (mull + 1f)); Box(frame, mx - .025f, mx + .025f, o0 + f, o1 - f, -t * .5f - .03f, -t * .5f + .03f); }
            if (p.k == 'w') { Box("kit:StoneLight", x0 - .06f, x1 + .06f, o0 - .06f, o0 - .02f, -t - .07f, -t * .5f); Box(frame, x0 - .06f, x1 + .06f, o0 - .05f, o0 - .012f, 0, .13f); }
        }
        Piece(x, L + ext, y0, y1, true); End();
    }
    public void Floor(string mat, float x0, float x1, float z0, float z1, float y = 0) { Box(mat, x0, x1, y - .03f, y, z0, z1); Solid(x0, x1, y - .4f, y, z0, z1); }
    public void Ceiling(string mat, float x0, float x1, float z0, float z1, float y) { Box(mat, x0, x1, y, y + .14f, z0, z1); Solid(x0, x1, y, y + .3f, z0, z1); }
    // curtains on both sides of a window in the wall at z = 0
    public void Curtains(float x0, float x1, float y0, float y1, string mat, float open = .22f, string rail = "kit:Brass")
    {
        float w = (x1 - x0) * open; Rod(rail, new Vector3(x0 - .22f, y1 + .06f, .10f), new Vector3(x1 + .22f, y1 + .06f, .10f), .012f); Ball(rail, x0 - .23f, y1 + .06f, .10f, .03f, 8); Ball(rail, x1 + .23f, y1 + .06f, .10f, .03f, 8);
        foreach (int sd in new[] { -1, 1 }) { float a = sd < 0 ? x0 - .18f : x1 + .18f - w, ph = R(0, 6); Sheet(mat, Mathf.Max(10, (int)(w / .022f)), 5, (u, v) => new Vector3(a + u * w, y0 + v * (y1 + .04f - y0), .10f + Mathf.Sin(u * w / .13f * 6.283f + ph) * (.035f + .012f * (1 - v))), true, w, y1 - y0); }
    }

    // ------------------------------------------------------------------ bedroom
    public void Bed(float x, float z, float a, float w, string wood, string cover, string accent, bool padded = false)
    {
        At(x, 0, z, a); float l = 2.05f, hw = w / 2; Mark("bed", hw + .62f, 0, 1.35f, -90); Mark("lie", w > 1.3f ? w * .2f : 0, .66f, 1.9f); Solid(-hw - .06f, hw + .06f, 0, .62f, 0, l + .1f);
        if (padded) for (int i = 0; i < 3; i++) Soft(accent, (i - 1) * (w + .2f) / 3, .72f, .07f, (w + .2f) / 3 - .012f, 1.06f, .12f, .05f); else { Box(wood, -hw - .07f, hw + .07f, .2f, 1.02f, .0f, .055f); Box(wood, -hw - .09f, hw + .09f, 1.02f, 1.07f, -.0f, .075f); for (int i = 0; i < 5; i++) Box(wood, -hw + .05f + i * (w - .1f) / 5 + .02f, -hw + .05f + (i + 1) * (w - .1f) / 5 - .02f, .5f, .96f, .055f, .07f); }
        Box(wood, -hw - .05f, hw + .05f, .15f, .33f, .06f, l + .09f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .14f, l }) Box(wood, sx * hw - .04f, sx * hw + .04f, 0, .15f, lz - .04f, lz + .04f);
        Soft("fab:efece3", 0, .42f, l / 2 + .07f, w, .24f, l, .07f); Soft(cover, 0, .525f, 1.33f, w + .12f, .13f, 1.54f, .06f); foreach (int sx in new[] { -1, 1 }) Soft(cover, sx * (hw + .05f), .41f, 1.35f, .055f, .28f, 1.46f, .026f); Soft(cover, 0, .41f, l + .085f, w + .1f, .28f, .055f, .026f); Soft("fab:fbfaf5", 0, .56f, .64f, w + .1f, .075f, .30f, .036f);
        int n = w > 1.3f ? 2 : 1; for (int i = 0; i < n; i++) { float px = n == 1 ? 0 : (i == 0 ? -1 : 1) * w * .245f; Soft("fab:f7f4ec", px, .665f, .25f, w / n * .86f, .16f, .44f, .075f, -30); if (w > 1.3f) Soft(accent, px * .8f, .71f, .50f, .42f, .13f, .38f, .06f, -38, i == 0 ? 8 : -8); }
        Soft(accent, 0, .59f, 1.82f, w + .16f, .045f, .5f, .02f); End();
    }
    public void Nightstand(float x, float z, float a, string wood, bool lamp = true, string knob = "kit:Brass")
    {
        At(x, 0, z, a); Solid(-.24f, .24f, 0, .52f, 0, .42f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .05f, .37f }) Box(wood, sx * .2f - .02f, sx * .2f + .02f, 0, .12f, lz - .02f, lz + .02f); Box(wood, -.24f, .24f, .12f, .5f, .01f, .40f); Box(wood, -.25f, .25f, .5f, .53f, 0, .42f);
        foreach (float y in new[] { .15f, .33f }) { Box(wood, -.215f, .215f, y, y + .155f, .40f, .414f); Ball(knob, 0, y + .08f, .425f, .014f, 8); } if (lamp) TableLamp(0, .53f, .2f); else { Box("kit:PaintRed", -.12f, .04f, .53f, .555f, .12f, .3f); Box("kit:PaintWhite", -.1f, .05f, .555f, .575f, .13f, .29f); } End();
    }
    public void TableLamp(float x, float y, float z, string b = "kit:Brass") { Lathe(b, x, y, z, 14, 0, 0, .075f, 0, .078f, .015f, .03f, .035f, .02f, .08f, .05f, .14f, .045f, .18f, .012f, .22f, .01f, .30f); Cyl("emit:warm", x, y + .25f, z, .14f, .095f, .19f, 18, false, true); Lamp(x, y + .38f, z + .06f, 4.6f, 2.0f); }
    public void FloorLamp(float x, float z, string pole = "kit:PaintBlack") { Lathe(pole, x, 0, z, 18, 0, 0, .16f, 0, .16f, .02f, .02f, .035f, .012f, .05f, .012f, 1.4f); Cyl("emit:warm", x, 1.32f, z, .21f, .15f, .30f, 20, false, true); Lamp(x, 1.55f, z, 6, 3.0f); Solid(x - .1f, x + .1f, 0, 1.5f, z - .1f, z + .1f); }
    public void Pendant(float x, float y, float z, float top, string shade = "kit:PaintBlack", float r = .2f) { Rod("kit:PaintBlack", new Vector3(x, y + .16f, z), new Vector3(x, top, z), .006f); Lathe(shade, x, y, z, 20, r, 0, r * .93f, .06f, r * .55f, .14f, .03f, .17f, 0, .17f); Lathe("emit:warm", x, y + .01f, z, 16, 0, 0, r * .9f, 0); Ball("emit:warm", x, y + .03f, z, .045f, 8); Lamp(x, y - .12f, z, 6.5f, 3.2f); }
    public void Spot(float x, float y, float z, float power = 2.6f) { Cyl("kit:PaintWhite", x, y - .035f, z, .09f, .09f, .035f, 18); Lathe("emit:white", x, y - .036f, z, 16, 0, 0, .07f, 0); if (power > 0) Lamp(x, y - .3f, z, 7, power); }
    // flat ceiling lamp (its glass glows, seen from below)
    public void Dome(float x, float y, float z, float power = 3) { Lathe("emit:warm", x, y - .11f, z, 22, 0, 0, .10f, .008f, .17f, .035f, .2f, .085f, .2f, .11f); Cyl("kit:Brass", x, y - .02f, z, .22f, .22f, .02f, 22); Lamp(x, y - .35f, z, 7.5f, power); }
    public void Wardrobe(float x, float z, float a, float w, float h, string wood, string knob = "kit:Brass", bool mirror = true)
    {
        At(x, 0, z, a); int n = Mathf.Max(2, Mathf.RoundToInt(w / .55f)); Solid(-w / 2, w / 2, 0, h, 0, .62f); Box("kit:PaintBlack", -w / 2 + .03f, w / 2 - .03f, 0, .07f, .04f, .55f); Box(wood, -w / 2, w / 2, .07f, h, 0, .58f); Box(wood, -w / 2 - .02f, w / 2 + .02f, h, h + .04f, 0, .62f);
        for (int i = 0; i < n; i++) { float x0 = -w / 2 + i * w / n + .008f, x1 = -w / 2 + (i + 1) * w / n - .008f; Box(wood, x0, x1, .085f, h - .012f, .58f, .602f); if (mirror && i == n / 2) { Box("kit:Alu", x0 + .06f, x1 - .06f, .2f, h - .14f, .602f, .606f); Face("mirror", x0 + .075f, x1 - .075f, .215f, h - .155f, .608f); } else { Box(wood, x0 + .06f, x1 - .06f, .18f, h * .42f, .602f, .611f); Box(wood, x0 + .06f, x1 - .06f, h * .42f + .06f, h - .12f, .602f, .611f); } float kx = i % 2 == 0 ? x1 - .035f : x0 + .035f; Rod(knob, new Vector3(kx, h * .5f - .08f, .625f), new Vector3(kx, h * .5f + .08f, .625f), .008f); }
        Mark("wardrobe", 0, 0, 1.15f, 180); End();
    }
    public void Safe(float x, float y, float z, float a)
    {
        At(x, y, z, a); Solid(-.26f, .26f, 0, .6f, 0, .5f); Soft("kit:SteelDark", 0, .3f, .24f, .52f, .58f, .46f, .02f, 0, 0, 0, 1); Box("kit:Steel", -.215f, .215f, .06f, .54f, .47f, .495f); Box("kit:SteelDark", -.2f, .2f, .075f, .525f, .495f, .5f); foreach (float hy in new[] { .14f, .44f }) Rod("kit:Steel", new Vector3(-.225f, hy - .05f, .49f), new Vector3(-.225f, hy + .05f, .49f), .016f);
        Slab("kit:Brass", .0f, .36f, .505f, .11f, .11f, .012f, 0, 0, 45); Slab("kit:Brass", .0f, .36f, .506f, .11f, .11f, .012f, 0, 0, 0); Slab("kit:PaintBlack", 0, .36f, .515f, .07f, .07f, .01f, 0, 0, 22); Rod("kit:Chrome", new Vector3(-.09f, .2f, .52f), new Vector3(.09f, .2f, .52f), .011f); Rod("kit:Chrome", new Vector3(0, .2f, .49f), new Vector3(0, .2f, .525f), .014f); Mark("safe", 0, -y, 1.05f, 180); End();
    }

    // ------------------------------------------------------------------ living room
    public void Sofa(float x, float z, float a, float w, string mat, string accent, string leg = "wood:dark", bool mark = true)
    {
        At(x, 0, z, a); float hw = w / 2; int n = Mathf.Max(1, Mathf.RoundToInt(w / .78f)); Solid(-hw - .16f, hw + .16f, 0, .5f, 0, .95f); Solid(-hw - .16f, hw + .16f, .5f, .84f, 0, .26f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .1f, .84f }) Cyl(leg, sx * (hw + .04f), 0, lz, .022f, .03f, .13f, 10);
        Soft(mat, 0, .22f, .47f, w + .3f, .2f, .9f, .05f); Soft(mat, 0, .52f, .1f, w + .3f, .66f, .19f, .07f); foreach (int sx in new[] { -1, 1 }) Soft(mat, sx * (hw + .085f), .40f, .48f, .17f, .46f, .88f, .07f);
        for (int i = 0; i < n; i++) { float cx = -hw + (i + .5f) * w / n; Soft(mat, cx, .38f, .54f, w / n - .014f, .18f, .7f, .065f); Soft(mat, cx, .62f, .25f, w / n - .02f, .46f, .2f, .08f, -11); }
        if (accent != null) { Soft(accent, -hw + .2f, .60f, .42f, .42f, .40f, .14f, .065f, -22, 14, 6); if (n > 1) Soft(accent, hw - .22f, .60f, .42f, .40f, .40f, .14f, .065f, -22, -16, -5); } if (mark) Mark("sofa", 0, 0, 1.32f, 180); End();
    }
    public void CoffeeTable(float x, float z, float a, float w, float l, string wood, bool glass = false)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, .42f, -l / 2, l / 2); Box(glass ? "glass" : wood, -w / 2, w / 2, .385f, .42f, -l / 2, l / 2); foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box(glass ? "kit:Chrome" : wood, sx * (w / 2 - .05f) - .022f, sx * (w / 2 - .05f) + .022f, 0, .385f, sz * (l / 2 - .05f) - .022f, sz * (l / 2 - .05f) + .022f); Box(wood, -w / 2 + .05f, w / 2 - .05f, .12f, .14f, -l / 2 + .05f, l / 2 - .05f);
        Box(One("kit:PaintBlue", "kit:PaintRed", "kit:PaintGreen"), -.3f, -.06f, .42f, .445f, -.11f, .06f); Box("kit:PaintWhite", -.28f, -.05f, .445f, .465f, -.1f, .06f); Lathe("kit:PaintWhite", .18f, .42f, .04f, 14, 0, 0, .035f, 0, .04f, .09f, .034f, .09f, .03f, .015f, 0, .015f); Slab("kit:PaintBlack", .02f, .43f, -.12f, .05f, .02f, .16f, 0, 24, 0); End();
    }
    // a flat screen on its board; the picture is added in the game (mark "tv", its size in the name)
    public void TvBoard(float x, float z, float a, float w, string wood, float tv = 1.45f, bool wall = false)
    {
        At(x, 0, z, a); int n = Mathf.Max(2, Mathf.RoundToInt(w / .6f)); Solid(-w / 2, w / 2, 0, .5f, 0, .42f); Box(wood, -w / 2, w / 2, .1f, .48f, .02f, .40f); Box(wood, -w / 2 - .015f, w / 2 + .015f, .48f, .505f, 0, .42f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .08f, .34f }) Cyl("kit:PaintBlack", sx * (w / 2 - .1f), 0, lz, .014f, .022f, .1f, 8);
        for (int i = 0; i < n; i++) { float x0 = -w / 2 + i * w / n + .008f, x1 = -w / 2 + (i + 1) * w / n - .008f; Box(wood, x0, x1, .115f, .465f, .40f, .415f); Box("kit:PaintBlack", (x0 + x1) / 2 - .05f, (x0 + x1) / 2 + .05f, .42f, .432f, .415f, .422f); }
        Screen(0, wall ? .78f : .60f, wall ? .03f : .17f, tv); if (!wall) { Box("kit:PaintBlack", -.22f, .22f, .505f, .52f, .1f, .3f); Box("kit:PaintBlack", -.03f, .03f, .52f, .66f, .17f, .19f); } Box("kit:PlasticBlack", -.42f, .42f, .505f, .565f, .32f, .40f); Box("kit:PaintWhite", w / 2 - .42f, w / 2 - .12f, .505f, .56f, .1f, .34f); Cyl(One("kit:PaintGreen", "kit:Bronze", "kit:PaintBlue"), -w / 2 + .2f, .505f, .2f, .05f, .075f, .16f, 14); Tuft(-w / 2 + .2f, .64f, .2f, .22f, 9); End();
    }
    public void Screen(float x, float y, float z, float w) { float h = w * .5625f; Box("kit:PaintBlack", x - w / 2 - .016f, x + w / 2 + .016f, y, y + h + .032f, z, z + .04f); Box("kit:GlassDark", x - w / 2, x + w / 2, y + .016f, y + .016f + h, z + .04f, z + .0415f); Mark(System.FormattableString.Invariant($"tv {w:0.000} {h:0.000}"), x, y + .016f + h / 2, z + .046f); }
    public void OldTv(float x, float y, float z, float a)
    {
        At(x, y, z, a); Soft("kit:PlasticBlack", 0, .29f, .24f, .74f, .56f, .42f, .04f); Soft("kit:PlasticBlack", 0, .28f, .05f, .5f, .4f, .2f, .06f); Box("kit:PaintBlack", -.335f, .335f, .055f, .535f, .44f, .46f); Box("kit:GlassDark", -.29f, .29f, .1f, .52f, .46f, .462f); Box("kit:SteelDark", -.30f, .30f, .06f, .09f, .46f, .465f); Rod("kit:Chrome", new Vector3(-.05f, .57f, .2f), new Vector3(-.32f, .95f, .12f), .005f); Rod("kit:Chrome", new Vector3(.05f, .57f, .2f), new Vector3(.3f, .98f, .12f), .005f); Mark("tv 0.560 0.400", 0, .31f, .466f); End();
    }
    public void Chest(float x, float z, float a, float w, float h, string wood, string knob = "kit:Brass")
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, h, 0, .46f); Box(wood, -w / 2, w / 2, .08f, h - .03f, .01f, .42f); Box(wood, -w / 2 - .02f, w / 2 + .02f, h - .03f, h, 0, .46f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .05f, .38f }) Box(wood, sx * (w / 2 - .05f) - .02f, sx * (w / 2 - .05f) + .02f, 0, .08f, lz - .02f, lz + .02f); int rows = Mathf.Max(2, Mathf.RoundToInt(h / .26f)), cols = w > .9f ? 2 : 1;
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) { float x0 = -w / 2 + c * w / cols + .015f, x1 = -w / 2 + (c + 1) * w / cols - .015f, y0 = .1f + r * (h - .14f) / rows, y1 = .1f + (r + 1) * (h - .14f) / rows - .02f; Box(wood, x0, x1, y0, y1, .42f, .436f); foreach (float k in cols == 2 ? new[] { .5f } : new[] { .25f, .75f }) Ball(knob, Mathf.Lerp(x0, x1, k), (y0 + y1) / 2, .447f, .015f, 8); } End();
    }
    public void Bench(float x, float z, float a, float w)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, .92f, 0, .62f); Box("wood:oak", -w / 2, w / 2, .86f, .92f, 0, .62f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .06f, .54f }) Box("wood:oak", sx * (w / 2 - .06f) - .04f, sx * (w / 2 - .06f) + .04f, 0, .86f, lz - .04f, lz + .04f); Box("wood:oak", -w / 2 + .1f, w / 2 - .1f, .2f, .23f, .04f, .56f); Box("kit:PaintRed", -w * .32f, -w * .12f, .92f, 1.16f, .12f, .42f); Box("kit:PaintBlack", -w * .31f, -w * .13f, 1.0f, 1.012f, .42f, .424f); Box("kit:PaintBlue", w * .1f, w * .28f, .23f, .55f, .1f, .5f); Box("kit:Cardboard", -w * .3f, -w * .05f, .23f, .5f, .1f, .48f); Box("kit:SteelDark", w * .28f, w * .38f, .92f, 1.06f, .3f, .5f);
        Box("wood:oak", -w / 2, w / 2, 1.2f, 2.0f, 0, .02f); for (int i = 0; i < 9; i++) { float tx = -w / 2 + .14f + i * (w - .28f) / 8, th = R(.2f, .42f); Box(One("kit:Steel", "kit:SteelDark"), tx - .012f, tx + .012f, 1.86f - th, 1.86f, .03f, .045f); Box(One("kit:PaintRed", "kit:PaintBlack", "kit:PaintYellow", "kit:WoodDark"), tx - .02f, tx + .02f, 1.86f - th - .12f, 1.86f - th, .025f, .055f); } End();
    }
    public void Tyres(float x, float z) { Solid(x - .34f, x + .34f, 0, .7f, z - .34f, z + .34f); for (int i = 0; i < 3; i++) Lathe("kit:Rubber", x, i * .23f, z, 24, .2f, 0, .3f, .0f, .335f, .03f, .335f, .19f, .3f, .22f, .2f, .22f, .2f, 0); }
    public void Shelf(float x, float z, float a, float w, float h, string wood, int rows = 5)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, h, 0, .34f); Box(wood, -w / 2, -w / 2 + .03f, 0, h, 0, .32f); Box(wood, w / 2 - .03f, w / 2, 0, h, 0, .32f); Box(wood, -w / 2 + .03f, w / 2 - .03f, 0, h, 0, .015f); for (int i = 0; i <= rows; i++) { float y = .06f + i * (h - .09f) / rows; Box(wood, -w / 2 + .03f, w / 2 - .03f, y, y + .025f, .015f, .32f); }
        string[] C = { "kit:PaintRed", "kit:PaintBlue", "kit:PaintGreen", "kit:PaintWhite", "kit:PaintYellow", "kit:WoodDark", "kit:PaintOrange", "kit:StoneLight", "kit:PaintBlack", "kit:FabricRed" };
        for (int i = 0; i < rows; i++)
        {
            float y = .085f + i * (h - .09f) / rows, sh = (h - .09f) / rows - .03f, bx = -w / 2 + .05f, end = w / 2 - .06f; int what = rnd.Next(5);
            if (what == 0) { float cx = R(-.1f, .1f); Lathe(One("kit:PaintBlue", "kit:Bronze", "kit:PaintWhite", "kit:PaintOrange"), cx, y, .17f, 16, 0, 0, .05f, 0, .09f, .08f, .07f, .15f, .035f, .18f, .045f, .2f, 0, .2f); Box(One(C), cx - .36f, cx - .16f, y, y + .04f, .06f, .28f); Box(One(C), cx - .34f, cx - .17f, y + .04f, y + .075f, .07f, .27f); bx = cx + .16f; }
            else if (what == 1) { Soft("kit:Cardboard", -w * .22f, y + .09f, .16f, w * .34f, .18f, .26f, .02f, 0, 0, 0, 1); bx = 0; }
            else if (what == 2) { Box("wood:oak", -w * .3f - .11f, -w * .3f + .11f, y, y + .26f, .14f, .16f); Face("art", -w * .3f - .09f, -w * .3f + .09f, y + .02f, y + .24f, .162f, .25f * rnd.Next(4), .5f * rnd.Next(2), .25f * rnd.Next(1, 2), 1); bx = -w * .3f + .18f; }
            while (bx < end) { float bw = R(.02f, .05f), bh = Mathf.Min(sh - .02f, R(.18f, .29f)); if (rnd.NextDouble() < .06f) { bx += R(.05f, .18f); continue; } if (bx + bw > end) break; Box(One(C), bx, bx + bw - .002f, y, y + bh, .05f, .05f + R(.15f, .2f)); bx += bw; }
        }
        End();
    }
    public void Rug(float x, float z, float a, float w, float l, int kind) { At(x, 0, z, a); Box("kit:Fabric", -w / 2, w / 2, 0, .010f, -l / 2, l / 2); var m = M("rug" + kind); int i = m.v.Count; m.Quad(new Vector3(-w / 2, .0115f, -l / 2), new Vector3(-w / 2, .0115f, l / 2), new Vector3(w / 2, .0115f, l / 2), new Vector3(w / 2, .0115f, -l / 2)); Done(m, i); End(); }
    // a picture on the wall: one of eight
    public void Art(float x, float y, float z, float a, float w, float h, int k, string fr = "wood:dark") { At(x, y, z, a); Box(fr, -w / 2 - .035f, w / 2 + .035f, -h / 2 - .035f, h / 2 + .035f, .002f, .028f); Box("kit:PaintWhite", -w / 2, w / 2, -h / 2, h / 2, .028f, .03f); Face("art", -w / 2 + .03f, w / 2 - .03f, -h / 2 + .03f, h / 2 - .03f, .0315f, k % 4 * .25f + .002f, k / 4 * .5f + .002f, k % 4 * .25f + .248f, k / 4 * .5f + .498f); End(); }
    public void Mirror(float x, float y, float z, float a, float w, float h, string fr = "kit:Brass") { At(x, y, z, a); Box(fr, -w / 2 - .03f, w / 2 + .03f, -h / 2 - .03f, h / 2 + .03f, .002f, .02f); Face("mirror", -w / 2, w / 2, -h / 2, h / 2, .022f); End(); }
    void Tuft(float x, float y, float z, float r, int n)
    {
        for (int i = 0; i < n; i++) { float a = i * 137.5f * Mathf.Deg2Rad + R(-.3f, .3f), len = r * R(.75f, 1.25f), up = R(.5f, 1.25f), w = len * R(.13f, .2f); float ca = Mathf.Cos(a), sa = Mathf.Sin(a); Sheet("kit:Plant", 2, 4, (u, v) => { float t = v * len, q = (u - .5f) * 2 * w * Mathf.Sin(Mathf.Clamp(v, .02f, .98f) * 3.1416f); return new Vector3(x + ca * t * .8f - sa * q, y + up * t * (1.35f - v * .75f), z + sa * t * .8f + ca * q); }); }
    }
    public void Plant(float x, float z, float h, string pot = "kit:PaintWhite")
    {
        Lathe(pot, x, 0, z, 18, 0, 0, h * .12f, 0, h * .17f, h * .27f, h * .155f, h * .27f, h * .145f, h * .24f, 0, h * .24f); Solid(x - h * .14f, x + h * .14f, 0, h * .6f, z - h * .14f, z + h * .14f); int n = 5; for (int i = 0; i < n; i++) { float a = i * 2.4f, q = h * .05f; Rod("kit:WoodDark", new Vector3(x, h * .22f, z), new Vector3(x + Mathf.Cos(a) * q, h * R(.45f, .62f), z + Mathf.Sin(a) * q), h * .008f); Tuft(x + Mathf.Cos(a) * q, h * (.42f + i * .05f), z + Mathf.Sin(a) * q, h * .42f, 6); }
    }
    // a small wooden radio with a dial (mark "radio")
    public void Radio(float x, float y, float z, float a) { At(x, y, z, a); Soft("wood:oak", 0, .1f, .07f, .34f, .2f, .13f, .03f, 0, 0, 0, 1); Box("kit:Fabric", -.14f, .03f, .03f, .17f, .135f, .139f); Box("kit:LightWarm", .05f, .15f, .12f, .16f, .135f, .139f); foreach (float kx in new[] { .075f, .125f }) Slab("kit:Brass", kx, .07f, .145f, .03f, .03f, .016f, 0, 0, 30); Rod("kit:Chrome", new Vector3(.12f, .2f, .05f), new Vector3(.25f, .44f, .03f), .004f); Mark("radio", 0, -y, .95f, 180); Mark("sound", 0, .1f, .15f); End(); }

    // ------------------------------------------------------------------ kitchen and dining
    // one letter per 60 cm, from the left: F fridge, B doors, D drawers, S sink, H cooker, W washing machine, T tall cupboard
    public void Kitchen(float x, float z, float a, string mods, string front, string top, string knob = "kit:Steel", string wall = "floor:tile", bool upper = true, float ceil = 2.6f)
    {
        At(x, 0, z, a); int n = mods.Length; float W = .6f, L = n * W, tops = -1, topEnd = 0;
        for (int i = 0; i < n; i++)
        {
            float x0 = -L / 2 + i * W, x1 = x0 + W; char k = mods[i]; if (k != 'F' && k != 'T') { if (tops < 0) tops = i; topEnd = i + 1; }
            if (k == 'F')
            {
                Solid(x0, x1, 0, 1.9f, 0, .68f); Soft("kit:Alu", (x0 + x1) / 2, .97f, .33f, W - .02f, 1.8f, .62f, .015f, 0, 0, 0, 1); Box("kit:Alu", x0 + .012f, x1 - .012f, .08f, 1.18f, .64f, .685f); Box("kit:Alu", x0 + .012f, x1 - .012f, 1.195f, 1.87f, .64f, .685f); Rod("kit:Chrome", new Vector3(x0 + .07f, .6f, .72f), new Vector3(x0 + .07f, 1.12f, .72f), .011f); Rod("kit:Chrome", new Vector3(x0 + .07f, 1.26f, .72f), new Vector3(x0 + .07f, 1.6f, .72f), .011f); foreach (float hy in new[] { .63f, 1.09f, 1.29f, 1.57f }) Rod("kit:Chrome", new Vector3(x0 + .07f, hy, .68f), new Vector3(x0 + .07f, hy, .722f), .008f);
                Box("kit:PaintYellow", x0 + .25f, x0 + .33f, 1.4f, 1.48f, .685f, .688f); Box("kit:PaintWhite", x0 + .36f, x0 + .47f, 1.36f, 1.5f, .685f, .688f); Mark("fridge", (x0 + x1) / 2, 0, 1.3f, 180); continue;
            }
            if (k == 'T') { Solid(x0, x1, 0, 2.1f, 0, .62f); Box(front, x0, x1, .1f, 2.1f, 0, .58f); Box(front, x0 + .006f, x1 - .006f, .11f, 1.2f, .58f, .6f); Box(front, x0 + .006f, x1 - .006f, 1.21f, 2.09f, .58f, .6f); Rod(knob, new Vector3(x0 + .06f, .9f, .62f), new Vector3(x0 + .06f, 1.1f, .62f), .008f); Rod(knob, new Vector3(x0 + .06f, 1.3f, .62f), new Vector3(x0 + .06f, 1.5f, .62f), .008f); continue; }
            Solid(x0, x1, 0, .92f, 0, .62f); Box("kit:PaintBlack", x0, x1, 0, .1f, .03f, .53f); Box(front, x0, x1, .1f, .87f, 0, .57f);
            if (k == 'D') foreach (var (y0, y1) in new[] { (.11f, .36f), (.37f, .62f), (.63f, .86f) }) { Box(front, x0 + .006f, x1 - .006f, y0, y1, .57f, .59f); Rod(knob, new Vector3(x0 + .17f, y1 - .05f, .61f), new Vector3(x1 - .17f, y1 - .05f, .61f), .008f); }
            else if (k == 'H') { Box("kit:GlassDark", x0 + .02f, x1 - .02f, .2f, .68f, .57f, .6f); Box("kit:Steel", x0 + .006f, x1 - .006f, .72f, .86f, .57f, .6f); Rod("kit:Chrome", new Vector3(x0 + .08f, .665f, .63f), new Vector3(x1 - .08f, .665f, .63f), .01f); for (int q = 0; q < 4; q++) Slab("kit:PaintBlack", x0 + .12f + q * .12f, .79f, .61f, .04f, .04f, .03f, 0, 0, 20 * q); }
            else if (k == 'W') { Box("kit:PaintWhite", x0 + .008f, x1 - .008f, .03f, .86f, .0f, .6f); Lathe("kit:PaintBlack", 0, 0, 0, 4, 0, 0, .001f, .001f); At((x0 + x1) / 2, .42f, .6f); for (int q = 0; q < 16; q++) { float g = q * Mathf.PI / 8, g2 = (q + 1) * Mathf.PI / 8; Rod("kit:Steel", new Vector3(Mathf.Cos(g) * .19f, Mathf.Sin(g) * .19f, .015f), new Vector3(Mathf.Cos(g2) * .19f, Mathf.Sin(g2) * .19f, .015f), .018f); } Slab("kit:GlassDark", 0, 0, .004f, .34f, .34f, .01f, 0, 0, 45); Slab("kit:GlassDark", 0, 0, .0045f, .34f, .34f, .01f, 0, 0, 0); End(); Box("kit:PaintBlack", x0 + .34f, x1 - .05f, .75f, .81f, .6f, .604f); }
            else { Box(front, x0 + .006f, x1 - .006f, .11f, .86f, .57f, .59f); Rod(knob, new Vector3(x1 - .06f, .62f, .61f), new Vector3(x1 - .06f, .8f, .61f), .008f); if (k == 'S') Box("kit:PaintBlack", x0 + .297f, x0 + .303f, .11f, .86f, .59f, .592f); }
        }
        if (tops >= 0)
        {
            float t0 = -L / 2 + tops * W, t1 = -L / 2 + topEnd * W; Box(top, t0 - .01f, t1 + .01f, .87f, .91f, 0, .625f); Box(wall, t0, t1, .91f, 1.46f, 0, .012f);
            for (int i = (int)tops; i < topEnd; i++)
            {
                float x0 = -L / 2 + i * W, x1 = x0 + W, mx = x0 + W / 2; char k = mods[i];
                if (k == 'S') { Box("kit:Steel", x0 + .07f, x1 - .07f, .911f, .914f, .1f, .52f); Box("kit:SteelDark", x0 + .11f, x1 - .11f, .9142f, .916f, .14f, .48f); Rod("kit:Chrome", new Vector3(mx, .91f, .08f), new Vector3(mx, 1.2f, .08f), .012f); Rod("kit:Chrome", new Vector3(mx, 1.2f, .08f), new Vector3(mx, 1.22f, .26f), .011f); Rod("kit:Chrome", new Vector3(mx, 1.22f, .26f), new Vector3(mx, 1.14f, .28f), .011f); }
                if (k == 'H') { Box("kit:GlassDark", x0 + .02f, x1 - .02f, .91f, .917f, .06f, .55f); foreach (var (rx, rz, rr) in new[] { (.16f, .18f, .075f), (.43f, .18f, .09f), (.16f, .42f, .09f), (.43f, .42f, .07f) }) Cyl("kit:SteelDark", x0 + rx, .917f, rz, rr, rr, .0015f, 20); Lathe("kit:Steel", x0 + .43f, .919f, .18f, 18, 0, 0, .09f, 0, .1f, .02f, .1f, .12f, .09f, .125f, 0, .13f); Rod("kit:PaintBlack", new Vector3(x0 + .52f, 1.02f, .2f), new Vector3(x0 + .66f, 1.03f, .28f), .011f); if (upper) { Box("kit:Steel", x0, x1, 1.55f, 1.63f, 0, .48f); Box("kit:Steel", x0 + .17f, x1 - .17f, 1.63f, Mathf.Min(ceil, 2.3f), 0, .3f); Box("emit:white", x0 + .1f, x1 - .1f, 1.545f, 1.55f, .15f, .3f); } }
                else if (upper) { Solid(x0, x1, 1.46f, 2.12f, 0, .36f); Box(front, x0, x1, 1.46f, 2.12f, 0, .33f); Box(front, x0 + .006f, x1 - .006f, 1.47f, 2.11f, .33f, .35f); Rod(knob, new Vector3(x0 + .06f, 1.52f, .37f), new Vector3(x0 + .06f, 1.68f, .37f), .007f); Box("emit:warm", x0 + .04f, x1 - .04f, 1.452f, 1.46f, .04f, .08f); }
                if (k == 'D') { Soft("kit:PaintBlack", mx, 1.04f, .24f, .46f, .26f, .34f, .02f, 0, 0, 0, 1); Box("kit:GlassDark", mx - .2f, mx + .1f, .94f, 1.13f, .41f, .415f); Box("kit:Screen", mx + .13f, mx + .2f, 1.08f, 1.12f, .41f, .415f); }
                if (k == 'B') { Lathe("kit:PaintWhite", mx - .08f, .91f, .3f, 18, 0, 0, .06f, 0, .13f, .07f, .125f, .07f, .055f, .015f, 0, .015f); for (int q = 0; q < 5; q++) Ball(One("kit:PaintRed", "kit:PaintOrange", "kit:PaintYellow", "kit:PaintGreen"), mx - .08f + Mathf.Cos(q * 1.26f) * .06f, .975f + (q == 4 ? .04f : 0), .3f + Mathf.Sin(q * 1.26f) * .06f, .038f, 8); Lathe("kit:Chrome", mx + .19f, .91f, .2f, 16, 0, 0, .075f, 0, .08f, .02f, .065f, .17f, .02f, .2f, 0, .2f); Rod("kit:PaintBlack", new Vector3(mx + .24f, .96f, .24f), new Vector3(mx + .25f, 1.08f, .25f), .009f); }
            }
            Lamp((t0 + t1) / 2, 1.6f, .55f, 4.5f, 1.8f);
        }
        End();
    }
    public void Island(float x, float z, float a, float w, string front, string top, int stools, string seat)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, .93f, -.45f, .45f); Box("kit:PaintBlack", -w / 2 + .04f, w / 2 - .04f, 0, .1f, -.34f, .34f); Box(front, -w / 2, w / 2, .1f, .88f, -.38f, .3f); Box(top, -w / 2 - .06f, w / 2 + .06f, .88f, .93f, -.45f, .52f); int n = Mathf.RoundToInt(w / .6f); for (int i = 0; i < n; i++) { float x0 = -w / 2 + i * w / n + .008f, x1 = -w / 2 + (i + 1) * w / n - .008f; Box(front, x0, x1, .115f, .865f, -.4f, -.38f); Rod("kit:Steel", new Vector3(x0 + .12f, .8f, -.42f), new Vector3(x1 - .12f, .8f, -.42f), .008f); }
        for (int i = 0; i < stools; i++) Stool(-w / 2 + (i + .5f) * w / stools, .72f, seat); Lathe("kit:PaintGreen", w * .3f, .93f, 0, 18, 0, 0, .07f, 0, .16f, .08f, .15f, .08f, .06f, .015f, 0, .015f); for (int q = 0; q < 6; q++) Ball(q % 2 == 0 ? "kit:PaintYellow" : "kit:PaintOrange", w * .3f + Mathf.Cos(q * 1.05f) * .075f, 1.0f, Mathf.Sin(q * 1.05f) * .075f, .04f, 8); End();
    }
    public void Stool(float x, float z, string seat) { Solid(x - .15f, x + .15f, 0, .7f, z - .15f, z + .15f); Soft(seat, x, .69f, z, .36f, .08f, .36f, .036f); foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Rod("kit:PaintBlack", new Vector3(x + sx * .2f, 0, z + sz * .2f), new Vector3(x + sx * .12f, .66f, z + sz * .12f), .011f); foreach (int s in new[] { -1, 1 }) { Rod("kit:PaintBlack", new Vector3(x - .18f, .22f, z + s * .18f), new Vector3(x + .18f, .22f, z + s * .18f), .008f); Rod("kit:PaintBlack", new Vector3(x + s * .18f, .22f, z - .18f), new Vector3(x + s * .18f, .22f, z + .18f), .008f); } }
    public void Chair(float x, float z, float a, string seat, string leg = "wood:oak") { At(x, 0, z, a); Solid(-.2f, .2f, 0, .46f, -.2f, .2f); Soft(seat, 0, .455f, 0, .44f, .06f, .43f, .028f); Soft(seat, 0, .74f, -.21f, .42f, .36f, .05f, .024f, -9); foreach (int sx in new[] { -1, 1 }) { Rod(leg, new Vector3(sx * .19f, 0, .19f), new Vector3(sx * .17f, .44f, .16f), .016f); Rod(leg, new Vector3(sx * .19f, 0, -.22f), new Vector3(sx * .17f, .9f, -.235f), .016f); } End(); }
    public void Table(float x, float z, float a, float w, float l, string wood, int chairs, string seat, bool round = false)
    {
        At(x, 0, z, a); if (round) { Solid(-w * .36f, w * .36f, 0, .75f, -w * .36f, w * .36f); Cyl(wood, 0, .715f, 0, w / 2, w / 2, .035f, 32); Lathe(wood, 0, 0, 0, 20, 0, 0, w * .26f, 0, w * .25f, .025f, .05f, .06f, .04f, .7f); } else { Solid(-w / 2, w / 2, 0, .75f, -l / 2, l / 2); Box(wood, -w / 2, w / 2, .715f, .75f, -l / 2, l / 2); Box(wood, -w / 2 + .07f, w / 2 - .07f, .64f, .715f, -l / 2 + .07f, l / 2 - .07f); foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box(wood, sx * (w / 2 - .08f) - .03f, sx * (w / 2 - .08f) + .03f, 0, .7f, sz * (l / 2 - .08f) - .03f, sz * (l / 2 - .08f) + .03f); }
        for (int i = 0; i < chairs; i++)
        {
            float cx, cz, ca; if (round) { ca = i * 360f / chairs; cx = -Mathf.Sin(ca * Mathf.Deg2Rad) * (w / 2 + .16f); cz = -Mathf.Cos(ca * Mathf.Deg2Rad) * (w / 2 + .16f); } else if (chairs > 4 && i >= chairs - 2) { bool e = i == chairs - 1; cx = 0; cz = (e ? 1 : -1) * (l / 2 + .18f); ca = e ? 180 : 0; } else { int per = (chairs > 4 ? chairs - 2 : chairs) / 2, row = i % Mathf.Max(1, per); bool r = i >= per; cx = (r ? 1 : -1) * (w / 2 + .16f); cz = (row + .5f) * l / Mathf.Max(1, per) - l / 2; ca = r ? -90 : 90; }
            Chair(cx, cz, ca + R(-6, 6), seat, wood); float px = cx * (round ? .52f : Mathf.Abs(cx) > .01f ? .48f : 0), pz = cz * (round ? .52f : Mathf.Abs(cx) > .01f ? 1 : .68f); Cyl("kit:PaintWhite", px, .75f, pz, .12f, .13f, .012f, 22);
        }
        Lathe(One("kit:PaintBlue", "kit:PaintWhite", "kit:Bronze"), 0, .75f, 0, 16, 0, 0, .045f, 0, .07f, .06f, .04f, .16f, .05f, .2f, .04f, .2f, 0, .1f); Tuft(0, .93f, 0, .2f, 8); for (int i = 0; i < 4; i++) { float g = i * 1.7f; Ball(One("kit:PaintRed", "kit:PaintYellow", "kit:PaintOrange"), Mathf.Cos(g) * .08f, 1.08f + i * .03f, Mathf.Sin(g) * .08f, .03f, 8); } End();
    }

    // ------------------------------------------------------------------ bathroom
    public void Shower(float x, float z, float a, float w = .95f)
    {
        At(x, 0, z, a); float h = w / 2; Solid(-h, h, 0, .05f, 0, w); Soft("kit:PaintWhite", 0, .025f, h, w, .06f, w, .025f, 0, 0, 0, 1); Box("kit:SteelDark", -.05f, .05f, .055f, .058f, h - .05f, h + .05f); Box("glass", -h, -h + .012f, .05f, 2.05f, .02f, w); Pane(-h - .02f, -h + .03f, .05f, 2.05f, 0, w); Box("glass", -h, -h + .34f, .05f, 2.05f, w - .012f, w); Pane(-h, -h + .34f, .05f, 2.05f, w - .03f, w + .02f); Rod("kit:Chrome", new Vector3(-h, 2.05f, 0), new Vector3(-h, 2.05f, w), .012f); Rod("kit:Chrome", new Vector3(-h, 2.05f, w), new Vector3(h, 2.05f, w), .012f); Rod("kit:Chrome", new Vector3(-h, .05f, w), new Vector3(-h, 2.05f, w), .012f);
        Rod("kit:Chrome", new Vector3(0, 1.05f, .03f), new Vector3(0, 2.12f, .03f), .01f); Rod("kit:Chrome", new Vector3(0, 2.12f, .03f), new Vector3(0, 2.15f, .34f), .01f); Lathe("kit:Chrome", 0, 2.12f, .36f, 18, 0, 0, .1f, 0, .1f, .012f, .02f, .03f, 0, .03f); Box("kit:Chrome", -.09f, .09f, 1.03f, 1.08f, .02f, .06f); Mark("shower", .14f, 0, w + .42f, 180); Mark("spray", 0, 2.1f, .36f); End();
    }
    public void Toilet(float x, float z, float a) { At(x, 0, z, a); Solid(-.2f, .2f, 0, .45f, 0, .7f); Soft("kit:PaintWhite", 0, .6f, .1f, .4f, .38f, .18f, .04f); Soft("kit:PaintWhite", 0, .81f, .1f, .42f, .03f, .2f, .014f, 0, 0, 0, 1); Soft("kit:PaintWhite", 0, .2f, .4f, .26f, .4f, .44f, .1f); Soft("kit:PaintWhite", 0, .37f, .44f, .38f, .1f, .5f, .05f); Soft("kit:PaintWhite", 0, .43f, .45f, .37f, .035f, .47f, .016f); Box("kit:Chrome", -.04f, .04f, .825f, .835f, .07f, .13f); Cyl("kit:PaintWhite", .32f, .6f, .06f, .055f, .055f, .1f, 14); End(); }
    public void Basin(float x, float z, float a, float w, string front, string top = "floor:marble")
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, .86f, 0, .48f); Box(front, -w / 2, w / 2, .18f, .8f, 0, .45f); int n = Mathf.Max(1, Mathf.RoundToInt(w / .5f)); for (int i = 0; i < n; i++) { float x0 = -w / 2 + i * w / n + .006f, x1 = -w / 2 + (i + 1) * w / n - .006f; Box(front, x0, x1, .19f, .79f, .45f, .468f); Rod("kit:Chrome", new Vector3((x0 + x1) / 2 - .06f, .72f, .49f), new Vector3((x0 + x1) / 2 + .06f, .72f, .49f), .007f); } Box(top, -w / 2 - .01f, w / 2 + .01f, .8f, .835f, 0, .48f);
        Lathe("kit:PaintWhite", 0, .835f, .25f, 24, 0, .0f, .11f, 0, .2f, .08f, .215f, .1f, .2f, .1f, .12f, .02f, 0, .015f); Rod("kit:Chrome", new Vector3(0, .835f, .05f), new Vector3(0, 1.02f, .05f), .012f); Rod("kit:Chrome", new Vector3(0, 1.02f, .05f), new Vector3(0, 1.0f, .19f), .011f); Lathe("kit:PaintGreen", w / 2 - .1f, .835f, .12f, 12, 0, 0, .028f, 0, .03f, .12f, .012f, .14f, .012f, .18f, 0, .18f); Mirror(0, 1.48f, 0, 0, Mathf.Min(w, .9f), .8f, "kit:Chrome"); Box("emit:white", -.28f, .28f, 1.95f, 1.99f, .02f, .07f); Lamp(0, 1.9f, .35f, 4, 2.2f); End();
    }
    public void Towel(float x, float y, float z, float a, string mat) { At(x, y, z, a); Rod("kit:Chrome", new Vector3(-.3f, 0, .06f), new Vector3(.3f, 0, .06f), .009f); Soft(mat, 0, -.2f, .07f, .42f, .44f, .035f, .016f, 0, 0, 0, 1); End(); }

    // ------------------------------------------------------------------ work and play
    public void Desk(float x, float z, float a, float w, string wood, string seat)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, .75f, 0, .64f); Box(wood, -w / 2, w / 2, .71f, .745f, 0, .65f); foreach (int sx in new[] { -1, 1 }) { Box("kit:PaintBlack", sx * (w / 2 - .05f) - .02f, sx * (w / 2 - .05f) + .02f, 0, .71f, .04f, .08f); Box("kit:PaintBlack", sx * (w / 2 - .05f) - .02f, sx * (w / 2 - .05f) + .02f, 0, .71f, .56f, .6f); Box("kit:PaintBlack", sx * (w / 2 - .05f) - .02f, sx * (w / 2 - .05f) + .02f, .67f, .71f, .08f, .56f); }
        Box("kit:PaintBlack", -.31f, .31f, .86f, 1.22f, .16f, .185f); Box("kit:Screen", -.295f, .295f, .875f, 1.205f, .185f, .187f); Box("kit:PaintBlack", -.03f, .03f, .745f, .9f, .14f, .17f); Box("kit:PaintBlack", -.12f, .12f, .745f, .755f, .08f, .24f); Box("kit:PlasticBlack", -.22f, .22f, .745f, .765f, .36f, .5f); Box("kit:PlasticBlack", .28f, .34f, .745f, .77f, .38f, .48f); Box("kit:Paper", -w / 2 + .12f, -w / 2 + .33f, .745f, .76f, .2f, .5f); TableLamp(w / 2 - .16f, .745f, .18f, "kit:PaintBlack"); Chair(.05f, 1.0f, 180, seat, "kit:PaintBlack"); End();
    }
    public void Easel(float x, float z, float a, int k) { At(x, 0, z, a); Solid(-.35f, .35f, 0, 1.5f, -.3f, .3f); foreach (int sx in new[] { -1, 1 }) Rod("wood:oak", new Vector3(sx * .42f, 0, .22f), new Vector3(sx * .07f, 1.85f, -.02f), .02f); Rod("wood:oak", new Vector3(0, 0, -.5f), new Vector3(0, 1.75f, -.04f), .02f); Box("wood:oak", -.45f, .45f, .72f, .75f, .06f, .16f); End(); At(x, 1.16f, z + 0, a); Slab("kit:PaintWhite", 0, 0, .085f, .8f, .78f, .03f, -8); var m = M("art"); int i = m.v.Count; var q = Quaternion.Euler(-8, 0, 0); Vector3 G(float gx, float gy) => new Vector3(0, 0, .085f) + q * new Vector3(gx, gy, .017f); m.Quad(G(.38f, -.37f), G(.38f, .37f), G(-.38f, .37f), G(-.38f, -.37f), new Vector2(k % 4 * .25f, k / 4 * .5f), new Vector2(k % 4 * .25f, k / 4 * .5f + .5f), new Vector2(k % 4 * .25f + .25f, k / 4 * .5f + .5f), new Vector2(k % 4 * .25f + .25f, k / 4 * .5f)); Done(m, i); End(); }
    public void PoolTable(float x, float z, float a)
    {
        At(x, 0, z, a); Solid(-.72f, .72f, 0, .84f, -1.3f, 1.3f); Box("wood:dark", -.7f, .7f, .55f, .74f, -1.27f, 1.27f); Box("fab:0f6b4f", -.62f, .62f, .74f, .79f, -1.19f, 1.19f); foreach (int s in new[] { -1, 1 }) { Soft("wood:dark", s * .68f, .81f, 0, .14f, .1f, 2.66f, .03f, 0, 0, 0, 1); Soft("wood:dark", 0, .81f, s * 1.25f, 1.48f, .1f, .14f, .03f, 0, 0, 0, 1); Box("fab:0f6b4f", s * .6f - .02f, s * .6f + .02f, .79f, .835f, -1.17f, 1.17f); Box("fab:0f6b4f", -.6f, .6f, .79f, .835f, s * 1.17f - .02f, s * 1.17f + .02f); foreach (int q in new[] { -1, 1 }) { Box("wood:dark", s * .58f - .07f, s * .58f + .07f, 0, .55f, q * 1.12f - .07f, q * 1.12f + .07f); Cyl("kit:PaintBlack", s * .6f, .791f, q * 1.17f, .06f, .06f, .05f, 14); } Cyl("kit:PaintBlack", s * .62f, .791f, 0, .055f, .055f, .05f, 14); }
        string[] C = { "kit:PaintYellow", "kit:PaintBlue", "kit:PaintRed", "kit:PaintOrange", "kit:PaintGreen", "kit:PaintBlack", "kit:PaintWhite" }; int b = 0; for (int r = 0; r < 4; r++) for (int i = 0; i <= r; i++) Ball(C[b++ % 6], (i - r * .5f) * .06f, .818f, .45f + r * .052f, .028f, 8); Ball("kit:PaintWhite", .12f, .818f, -.55f, .028f, 8); Rod("wood:oak", new Vector3(.12f, .845f, -.65f), new Vector3(.5f, .9f, -1.75f), .012f); End();
    }
    public void Bar(float x, float z, float a, float w, string front, string top)
    {
        At(x, 0, z, a); Solid(-w / 2, w / 2, 0, 1.1f, 1.25f, 1.75f); Box(front, -w / 2, w / 2, 0, 1.05f, 1.32f, 1.66f); Box(top, -w / 2 - .05f, w / 2 + .05f, 1.05f, 1.1f, 1.25f, 1.78f); Box("emit:warm", -w / 2 + .05f, w / 2 - .05f, 1.03f, 1.045f, 1.66f, 1.68f); int n = Mathf.RoundToInt(w / .7f); for (int i = 0; i < n; i++) Stool(-w / 2 + (i + .5f) * w / n, 2.05f, "leather:3a2418");
        Solid(-w / 2, w / 2, 0, 2.1f, 0, .36f); Box(front, -w / 2, w / 2, 0, .9f, 0, .36f); Box(top, -w / 2, w / 2, .9f, .93f, 0, .38f); Face("mirror", -w / 2 + .03f, w / 2 - .03f, .95f, 2.05f, .012f); foreach (float y in new[] { 1.25f, 1.65f, 2.05f }) { Box(front, -w / 2, w / 2, y, y + .025f, .0f, .22f); Box("emit:warm", -w / 2 + .04f, w / 2 - .04f, y - .008f, y, .02f, .04f); }
        foreach (float y in new[] { .93f, 1.275f, 1.675f }) for (float bx = -w / 2 + .1f; bx < w / 2 - .08f; bx += R(.09f, .15f)) { string c = One("kit:PaintGreen", "kit:GlassDark", "kit:Bronze", "kit:PaintBlue", "kit:LightWarm", "kit:PaintRed"); float s = R(.85f, 1.1f); Lathe(c, bx, y, .11f, 10, 0, 0, .035f * s, 0, .036f * s, .17f * s, .013f, .22f * s, .013f, .28f * s, 0, .28f * s); } Lamp(0, 2.0f, .8f, 5, 2.2f); End();
    }
    public void Piano(float x, float z, float a) { At(x, 0, z, a); Solid(-.75f, .75f, 0, 1.2f, 0, .62f); Soft("kit:PaintBlack", 0, .62f, .2f, 1.48f, 1.2f, .36f, .02f, 0, 0, 0, 1); Box("kit:PaintBlack", -.74f, .74f, .62f, .7f, .36f, .66f); Box("kit:PaintWhite", -.66f, .66f, .7f, .72f, .46f, .62f); for (int i = 0; i < 36; i++) if (i % 7 != 2 && i % 7 != 6) Box("kit:PaintBlack", -.65f + i * .0367f + .022f, -.65f + i * .0367f + .044f, .72f, .733f, .46f, .55f); foreach (int s in new[] { -1, 1 }) { Box("kit:PaintBlack", s * .7f - .04f, s * .7f + .04f, 0, .62f, .56f, .64f); Box("kit:PaintBlack", s * .72f - .03f, s * .72f + .03f, .62f, .78f, .36f, .66f); } Box("kit:Paper", -.2f, .2f, .84f, 1.1f, .385f, .39f); Soft("leather:161616", 0, .46f, 1.0f, .6f, .08f, .34f, .03f); foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) Box("kit:PaintBlack", sx * .25f - .02f, sx * .25f + .02f, 0, .43f, 1.0f + sz * .12f - .02f, 1.0f + sz * .12f + .02f); End(); }
    public void Guitar(float x, float y, float z, float a) { At(x, y, z, a); Soft("wood:oak", 0, .28f, .06f, .36f, .4f, .1f, .05f, -8); Soft("wood:oak", 0, .56f, .02f, .28f, .28f, .1f, .05f, -8); Slab("kit:PaintBlack", 0, .34f, .115f, .1f, .1f, .004f, -8, 0, 45); Slab("wood:dark", 0, .86f, -.03f, .05f, .62f, .03f, -8); Slab("wood:dark", 0, 1.2f, -.075f, .08f, .16f, .025f, -8); End(); }

    // ------------------------------------------------------------------ outside
    public void Railing(float ax, float az, float bx, float bz, bool glass = true)
    {
        float dx = bx - ax, dz = bz - az, L = Mathf.Sqrt(dx * dx + dz * dz); At(ax, 0, az, Mathf.Atan2(-dz, dx) * Mathf.Rad2Deg); int n = Mathf.Max(1, Mathf.RoundToInt(L / 1.5f)); Solid(0, L, 0, 1.08f, -.05f, .05f); Pane(0, L, 1.08f, 2.6f, -.06f, .06f); Box("kit:Steel", 0, L, 1.05f, 1.1f, -.03f, .03f); for (int i = 0; i <= n; i++) { float x = i * L / n; Box("kit:Steel", x - .02f, x + .02f, 0, 1.05f, -.02f, .02f); if (i == n) break; if (glass) Box("glass", x + .05f, x + L / n - .05f, .08f, 1.0f, -.006f, .006f); else for (int k = 1; k < 6; k++) Box("kit:Steel", x, x + L / n, k * .17f, k * .17f + .015f, -.008f, .008f); } End();
    }
    public void Lounger(float x, float z, float a, string mat) { At(x, 0, z, a); Solid(-.34f, .34f, 0, .4f, 0, 1.95f); Box("wood:teak", -.33f, .33f, .22f, .27f, .5f, 1.95f); foreach (int sx in new[] { -1, 1 }) foreach (float lz in new[] { .15f, 1.8f }) Box("wood:teak", sx * .29f - .025f, sx * .29f + .025f, 0, .24f, lz - .025f, lz + .025f); Box("wood:teak", -.33f, .33f, .22f, .26f, 0, .5f); Soft(mat, 0, .32f, 1.24f, .62f, .1f, 1.42f, .045f); Soft(mat, 0, .50f, .30f, .62f, .1f, .68f, .045f, 38); Soft("fab:f6f3ea", 0, .68f, .16f, .4f, .1f, .24f, .045f, 38); End(); }
    public void Parasol(float x, float z, string cloth) { Cyl("kit:PaintWhite", x, 0, z, .24f, .22f, .08f, 18); Cyl("wood:teak", x, .08f, z, .025f, .025f, 2.35f, 10); Solid(x - .15f, x + .15f, 0, 2, z - .15f, z + .15f); int n = 8; for (int i = 0; i < n; i++) { float a = i * 6.2832f / n, b = (i + 1) * 6.2832f / n; Vector3 p = new Vector3(x + Mathf.Cos(a) * 1.4f, 2.12f, z + Mathf.Sin(a) * 1.4f), q = new Vector3(x + Mathf.Cos(b) * 1.4f, 2.12f, z + Mathf.Sin(b) * 1.4f), t = new Vector3(x, 2.5f, z); string c = i % 2 == 0 ? cloth : "fab:f6f3ea"; var m = M(c); int s = m.v.Count; m.Tri(p, t, q); m.Tri(p, q, t); Done(m, s); } }
    public void HotTub(float x, float z, float r = 1.15f) { Solid(x - r * .86f, x + r * .86f, 0, .8f, z - r * .86f, z + r * .86f); Cyl("wood:teak", x, 0, z, r, r, .8f, 28, false); Lathe("kit:PaintWhite", x, .8f, z, 28, r + .04f, 0, r + .04f, .05f, r - .16f, .05f, r - .16f, -.4f); Cyl("water", x, .7f, z, r - .16f, r - .16f, .01f, 28); Lamp(x, 1.0f, z, 4, 1.4f); for (int i = 0; i < 2; i++) Box("wood:teak", x - .45f, x + .45f, .0f + i * .2f, .2f + i * .2f, z - r - .55f + i * .25f, z - r - .02f); }
    public void Planter(float x, float z, float a, float w, float h = .5f, float plant = .55f) { At(x, 0, z, a); Solid(-w / 2, w / 2, 0, h + .4f, -.22f, .22f); Box("kit:StoneDark", -w / 2, w / 2, 0, h, -.22f, .22f); Box("kit:Soil", -w / 2 + .04f, w / 2 - .04f, h, h + .01f, -.18f, .18f); for (float px = -w / 2 + .22f; px < w / 2 - .1f; px += .36f) Tuft(px, h - .02f, R(-.05f, .05f), plant * R(.8f, 1.1f), 11); End(); }
    public void Grill(float x, float z, float a) { At(x, 0, z, a); Solid(-.6f, .6f, 0, 1, 0, .6f); Box("kit:SteelDark", -.4f, .4f, .12f, .84f, .06f, .54f); Soft("kit:PaintBlack", 0, .98f, .3f, .8f, .34f, .5f, .12f); Box("kit:Steel", -.75f, -.4f, .84f, .87f, .08f, .52f); Box("kit:Steel", .4f, .75f, .84f, .87f, .08f, .52f); Rod("kit:Chrome", new Vector3(-.3f, 1.0f, .58f), new Vector3(.3f, 1.0f, .58f), .014f); for (int i = 0; i < 3; i++) Slab("kit:Chrome", -.2f + i * .2f, .78f, .55f, .05f, .05f, .03f, 0, 0, 20); End(); }
    public void LiftDoors(float x, float z, float a, string wall = "kit:StoneDark") { At(x, 0, z, a); Solid(-.75f, .75f, 0, 2.5f, -.1f, .06f); Box("kit:Brass", -.68f, -.6f, 0, 2.26f, -.02f, .06f); Box("kit:Brass", .6f, .68f, 0, 2.26f, -.02f, .06f); Box("kit:Brass", -.68f, .68f, 2.2f, 2.28f, -.02f, .06f); Box("kit:Steel", -.6f, -.004f, 0, 2.2f, 0, .03f); Box("kit:Steel", .004f, .6f, 0, 2.2f, 0, .03f); Box("kit:PaintBlack", -.004f, .004f, 0, 2.2f, 0, .02f); Box("kit:PaintBlack", .8f, .9f, 1.05f, 1.28f, 0, .015f); Box("emit:warm", .835f, .865f, 1.18f, 1.21f, .015f, .02f); Box("kit:PaintBlack", -.16f, .16f, 2.36f, 2.46f, 0, .03f); Box("kit:LightWarm", -.05f, .05f, 2.38f, 2.44f, .03f, .034f); Mark("lift", 0, 0, .95f, 180); End(); }
}
