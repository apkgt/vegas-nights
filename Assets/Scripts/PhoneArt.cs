using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// Everything on the phone that is not text or a photo, made by code: the little white symbols, the app icons, the wallpapers and
// the sounds. Shapes are distance functions in a -1 .. 1 square (y up), so they stay crisp at every size. All of it is worked out on
// another thread while the city loads. (What the shop sells is drawn in PhoneStoreArt.)
public static partial class PhoneArt
{
    const int CELL = 64, COLS = 8, BIG = 128, BROWS = 6;      // room for nineteen app icons
    public const float BORDER = 60;      // corner of the round sprite, in its own pixels: radius r = pixelsPerUnitMultiplier BORDER / r
    static Texture2D small, big; static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
    public static Sprite Round, RoundTop, White, Fade, Soft;
    public static readonly string[] WALLS = { "Neon Dusk", "High Desert", "Green Felt", "Midnight", "Hot Pink", "Visitors" }, RINGS = { "Neon Pulse", "High Roller", "Dust Devil", "Old Bell", "Little Green" };

    // ------------------------------------------------------------------ distance functions
    static float C(float x, float y, float cx, float cy, float r) { x -= cx; y -= cy; return Mathf.Sqrt(x * x + y * y) - r; }
    static float B(float x, float y, float cx, float cy, float w, float h, float r = 0) { float qx = Mathf.Abs(x - cx) - w + r, qy = Mathf.Abs(y - cy) - h + r, ox = Mathf.Max(qx, 0), oy = Mathf.Max(qy, 0); return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0) - r; }
    static float S(float x, float y, float ax, float ay, float bx, float by, float r) { float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay, t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy)); px -= dx * t; py -= dy * t; return Mathf.Sqrt(px * px + py * py) - r; }
    static float O(float x, float y, float cx, float cy, float R, float t) => Mathf.Abs(C(x, y, cx, cy, R)) - t;
    static float E(float x, float y, float cx, float cy, float rx, float ry) { float k = Mathf.Min(rx, ry); x = (x - cx) / rx; y = (y - cy) / ry; return (Mathf.Sqrt(x * x + y * y) - 1) * k; }
    static float P(float x, float y, params float[] p)
    {
        int n = p.Length / 2; float d = 1e9f; bool inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++) { float ax = p[j * 2], ay = p[j * 2 + 1], bx = p[i * 2], by = p[i * 2 + 1]; d = Mathf.Min(d, S(x, y, ax, ay, bx, by, 0)); if ((by > y) != (ay > y) && x < (ax - bx) * (y - by) / (ay - by) + bx) inside = !inside; }
        return inside ? -d : d;
    }
    static float U(float a, float b) => a < b ? a : b; static float U(float a, float b, float c) => U(U(a, b), c); static float U(float a, float b, float c, float d) => U(U(a, b), U(c, d));
    static float Cut(float a, float b) => Mathf.Max(a, -b);
    static float Handset(float x, float y, float deg)
    {
        float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a), u = x * c + y * s, v = -x * s + y * c;
        float arc = Mathf.Max(O(u, v, 0, -.52f, .74f, .15f), -.02f - v); return U(arc, B(u, v, -.60f, -.10f, .21f, .25f, .11f), B(u, v, .60f, -.10f, .21f, .25f, .11f));
    }
    static float Bubble(float x, float y) => U(B(x, y, 0, .12f, .80f, .58f, .30f), P(x, y, -.50f, -.30f, -.60f, -.82f, .02f, -.40f));
    static float Person(float x, float y, float cx, float k) => U(C(x, y, cx, .34f * k, .27f * k), Mathf.Max(E(x, y, cx, -.62f * k, .50f * k, .60f * k), -.62f * k - y));
    static float Gear(float x, float y) { float d = C(x, y, 0, 0, .56f); for (int i = 0; i < 4; i++) { float a = i * Mathf.PI / 4, c = Mathf.Cos(a), s = Mathf.Sin(a); d = U(d, B(x * c + y * s, -x * s + y * c, 0, 0, .15f, .80f, .06f)); } return Cut(d, C(x, y, 0, 0, .25f)); }
    static float Paw(float x, float y) => U(U(E(x, y, 0, -.32f, .46f, .38f), C(x, y, -.60f, .06f, .19f), C(x, y, .60f, .06f, .19f)), C(x, y, -.24f, .46f, .21f), C(x, y, .24f, .46f, .21f));
    static float Heart(float x, float y) => U(C(x, y, -.34f, .24f, .39f), C(x, y, .34f, .24f, .39f), P(x, y, -.66f, .03f, 0, -.76f, .66f, .03f, 0, .34f));
    static float Saucer(float x, float y) => U(E(x, y, 0, -.08f, .86f, .26f), Cut(E(x, y, 0, .10f, .42f, .46f), E(x, y, 0, -.16f, .92f, .30f)));
    static float Pin(float x, float y) => Cut(U(C(x, y, 0, .30f, .48f), P(x, y, -.42f, .06f, 0, -.84f, .42f, .06f)), C(x, y, 0, .30f, .19f));
    static float StarShape(float x, float y, float r) { var p = new float[20]; for (int i = 0; i < 10; i++) { float a = Mathf.PI / 2 + i * Mathf.PI / 5, q = i % 2 == 0 ? r : r * .44f; p[i * 2] = Mathf.Cos(a) * q; p[i * 2 + 1] = Mathf.Sin(a) * q; } return P(x, y, p); }
    // a coyote's head, nose up, howling
    static readonly float[] COYOTE = { -.62f, -.86f, -.58f, -.30f, -.44f, .02f, -.60f, .40f, -.30f, .24f, -.16f, .30f, -.20f, .66f, .06f, .30f, .30f, .48f, .62f, .78f, .70f, .70f, .44f, .34f, .56f, .40f, .66f, .34f, .34f, .02f, .18f, -.22f, .16f, -.50f, .28f, -.86f };

    static readonly (string n, Func<float, float, float> f)[] GLYPHS =
    {
        ("back", (x, y) => U(S(x, y, .28f, .62f, -.36f, 0, .12f), S(x, y, -.36f, 0, .28f, -.62f, .12f))), ("chev", (x, y) => U(S(x, y, -.28f, .62f, .36f, 0, .12f), S(x, y, .36f, 0, -.28f, -.62f, .12f))),
        ("heart", Heart), ("skull", (x, y) => Cut(U(C(x, y, 0, .16f, .62f), B(x, y, 0, -.52f, .34f, .28f, .12f)), U(U(C(x, y, -.26f, .10f, .17f), C(x, y, .26f, .10f, .17f), P(x, y, -.09f, -.26f, 0, -.08f, .09f, -.26f)), S(x, y, -.12f, -.56f, -.12f, -.9f, .04f), S(x, y, .12f, -.56f, .12f, -.9f, .04f)))),
        ("call", (x, y) => Handset(x, y, -132)), ("hang", (x, y) => Handset(x, y, 0)), ("chat", (x, y) => Cut(Bubble(x, y), U(C(x, y, -.36f, .12f, .11f), C(x, y, 0, .12f, .11f), C(x, y, .36f, .12f, .11f)))), ("bubble", Bubble),
        ("camera", (x, y) => U(Cut(U(B(x, y, 0, -.10f, .84f, .54f, .18f), B(x, y, 0, .44f, .34f, .20f, .10f)), C(x, y, 0, -.10f, .36f)), C(x, y, 0, -.10f, .23f))),
        ("flip", (x, y) => U(Mathf.Max(O(x, y, 0, 0, .58f, .10f), .16f - Mathf.Abs(y - x * .25f)), P(x, y, .28f, .18f, .88f, .18f, .58f, -.22f), P(x, y, -.28f, -.18f, -.88f, -.18f, -.58f, .22f))),
        ("bolt", (x, y) => P(x, y, .16f, .88f, -.52f, -.10f, -.06f, -.10f, -.18f, -.88f, .52f, .16f, .06f, .16f)),
        ("trash", (x, y) => U(Cut(B(x, y, 0, -.22f, .46f, .58f, .12f), U(S(x, y, -.18f, .08f, -.18f, -.52f, .05f), S(x, y, .18f, .08f, .18f, -.52f, .05f))), B(x, y, 0, .54f, .66f, .08f, .06f), B(x, y, 0, .70f, .22f, .10f, .06f))),
        ("send", (x, y) => Cut(P(x, y, -.86f, .10f, .84f, .80f, .22f, -.84f, -.10f, -.16f), S(x, y, -.10f, -.16f, .50f, .44f, .06f))),
        ("plus", (x, y) => U(B(x, y, 0, 0, .66f, .12f, .10f), B(x, y, 0, 0, .12f, .66f, .10f))), ("pin", Pin),
        ("wallet", (x, y) => U(Cut(B(x, y, 0, -.06f, .82f, .58f, .18f), B(x, y, .58f, -.08f, .40f, .22f, .12f)), C(x, y, .46f, -.08f, .10f), Cut(P(x, y, -.66f, .44f, .46f, .88f, .56f, .44f), B(x, y, 0, -.06f, .9f, .5f)))),
        ("people", (x, y) => U(Person(x + .22f, y, 0, 1), Cut(Person(x - .42f, y - .02f, 0, .82f), Person(x + .22f, y, 0, 1.22f)))), ("user", (x, y) => Person(x, y - .04f, 0, 1.16f)), ("gear", Gear),
        ("star", (x, y) => StarShape(x, y, .9f)), ("paw", Paw), ("sun", (x, y) => { float d = C(x, y, 0, 0, .38f); for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4, c = Mathf.Cos(a), s = Mathf.Sin(a); d = U(d, S(x, y, c * .60f, s * .60f, c * .82f, s * .82f, .08f)); } return d; }),
        ("moon", (x, y) => Cut(C(x, y, -.04f, 0, .72f), C(x, y, .30f, .22f, .60f))), ("saucer", (x, y) => Cut(Saucer(x, y), U(C(x, y, -.46f, -.08f, .08f), C(x, y, 0, -.14f, .08f), C(x, y, .46f, -.08f, .08f)))),
        ("photo", (x, y) => U(Cut(B(x, y, 0, 0, .84f, .70f, .18f), B(x, y, 0, 0, .70f, .56f, .10f)), P(x, y, -.66f, -.52f, -.24f, .10f, .06f, -.28f, .30f, .02f, .66f, -.52f), C(x, y, .32f, .28f, .14f))),
        ("check", (x, y) => U(S(x, y, -.58f, .02f, -.18f, -.42f, .13f), S(x, y, -.18f, -.42f, .62f, .46f, .13f))), ("cross", (x, y) => U(S(x, y, -.5f, -.5f, .5f, .5f, .13f), S(x, y, -.5f, .5f, .5f, -.5f, .13f))),
        ("out", (x, y) => U(S(x, y, -.5f, -.5f, .46f, .46f, .10f), S(x, y, .46f, .46f, -.18f, .46f, .10f), S(x, y, .46f, .46f, .46f, -.18f, .10f))), ("in", (x, y) => U(S(x, y, .5f, .5f, -.46f, -.46f, .10f), S(x, y, -.46f, -.46f, .18f, -.46f, .10f), S(x, y, -.46f, -.46f, -.46f, .18f, .10f))),
        ("medic", (x, y) => U(B(x, y, 0, 0, .72f, .24f, .08f), B(x, y, 0, 0, .24f, .72f, .08f))), ("flame", (x, y) => Cut(U(E(x, y, 0, -.28f, .56f, .56f), P(x, y, -.52f, -.14f, -.30f, .34f, -.12f, .16f, .06f, .90f, .46f, .16f, .54f, -.20f)), E(x, y, .02f, -.46f, .22f, .30f))),
        ("shield", (x, y) => Cut(P(x, y, -.66f, .66f, 0, .88f, .66f, .66f, .60f, -.14f, .34f, -.58f, 0, -.88f, -.34f, -.58f, -.60f, -.14f), StarShape(x, y - .02f, .42f))),
        ("erase", (x, y) => Cut(P(x, y, -.88f, 0, -.40f, .54f, .84f, .54f, .84f, -.54f, -.40f, -.54f), U(S(x, y, -.04f, -.22f, .40f, .22f, .08f), S(x, y, -.04f, .22f, .40f, -.22f, .08f)))),
        ("feed", (x, y) => U(U(C(x, y, -.62f, .5f, .13f), C(x, y, -.62f, 0, .13f), C(x, y, -.62f, -.5f, .13f)), S(x, y, -.22f, .5f, .72f, .5f, .11f), S(x, y, -.22f, 0, .72f, 0, .11f), S(x, y, -.22f, -.5f, .72f, -.5f, .11f))),
        ("note", (x, y) => U(E(x, y, -.34f, -.52f, .30f, .22f), S(x, y, -.10f, -.50f, -.10f, .66f, .08f), P(x, y, -.14f, .80f, .50f, .46f, .50f, .18f, -.14f, .46f))),
        ("mute", (x, y) => U(Cut(U(Mathf.Max(E(x, y, 0, -.06f, .54f, .72f), -.46f - y), B(x, y, 0, -.48f, .66f, .07f, .06f)), S(x, y, -.8f, .66f, .8f, -.74f, .16f)), S(x, y, -.7f, .7f, .78f, -.72f, .07f))),
        ("clock", (x, y) => U(O(x, y, 0, 0, .66f, .10f), S(x, y, 0, 0, 0, .40f, .08f), S(x, y, 0, 0, .28f, -.14f, .08f))), ("dialer", (x, y) => { float d = 9; for (int i = 0; i < 9; i++) d = U(d, C(x, y, (i % 3 - 1) * .58f, (i / 3 - 1) * .58f, .17f)); return d; }),
        ("coyote", (x, y) => P(x, y, COYOTE)), ("eye", (x, y) => U(Cut(Mathf.Max(C(x, y, 0, -.46f, .96f), C(x, y, 0, .46f, .96f)), C(x, y, 0, 0, .36f)), C(x, y, 0, 0, .20f))), ("car", (x, y) => U(Cut(U(B(x, y, 0, -.16f, .86f, .26f, .16f), P(x, y, -.62f, .06f, -.36f, .50f, .34f, .50f, .62f, .06f)), U(C(x, y, -.48f, -.40f, .24f), C(x, y, .48f, -.40f, .24f))), C(x, y, -.48f, -.40f, .16f), C(x, y, .48f, -.40f, .16f))),
        ("house", (x, y) => Cut(U(P(x, y, -.92f, -.02f, 0, .84f, .92f, -.02f, .72f, -.10f, -.72f, -.10f), B(x, y, 0, -.40f, .64f, .44f, .08f), B(x, y, .50f, .52f, .12f, .26f, .03f)), B(x, y, 0, -.56f, .17f, .30f, .05f))), ("chart", (x, y) => U(B(x, y, -.56f, -.46f, .18f, .36f, .07f), B(x, y, 0, -.26f, .18f, .56f, .07f), B(x, y, .56f, -.02f, .18f, .80f, .07f))),
        ("gift", (x, y) => U(Cut(U(B(x, y, 0, .20f, .78f, .16f, .06f), B(x, y, 0, -.44f, .66f, .42f, .08f)), B(x, y, 0, -.3f, .09f, .68f)), Cut(U(O(x, y, -.25f, .56f, .20f, .08f), O(x, y, .25f, .56f, .20f, .08f)), B(x, y, 0, .20f, .9f, .10f)))),
        ("bag", (x, y) => U(P(x, y, -.66f, .26f, .66f, .26f, .80f, -.84f, -.80f, -.84f), Cut(Mathf.Max(O(x, y, 0, .30f, .36f, .09f), .18f - y), P(x, y, -.66f, .20f, .66f, .20f, .80f, -.84f, -.80f, -.84f)))), ("wrench", (x, y) => Cut(U(S(x, y, -.56f, -.56f, .26f, .26f, .17f), C(x, y, .42f, .42f, .42f)), U(S(x, y, .46f, .46f, .9f, .9f, .19f), C(x, y, -.56f, -.56f, .08f)))),
        ("brush", (x, y) => U(S(x, y, .74f, .74f, .16f, .10f, .13f), P(x, y, .10f, .24f, .28f, .00f, -.10f, -.42f, -.46f, -.66f, -.86f, -.74f, -.62f, -.42f, -.40f, -.10f))), ("key", (x, y) => U(O(x, y, -.44f, .30f, .30f, .13f), S(x, y, -.20f, .10f, .72f, -.62f, .10f), U(S(x, y, .44f, -.40f, .26f, -.62f, .08f), S(x, y, .66f, -.58f, .48f, -.80f, .08f)))),
        ("up", (x, y) => P(x, y, 0, .62f, -.76f, -.50f, .76f, -.50f)), ("down", (x, y) => P(x, y, 0, -.62f, -.76f, .50f, .76f, .50f)), ("bed", (x, y) => U(B(x, y, 0, -.26f, .86f, .18f, .06f), B(x, y, -.46f, .10f, .28f, .14f, .10f), S(x, y, -.82f, -.66f, -.82f, .56f, .08f), S(x, y, .82f, -.66f, .82f, .04f, .08f))),
        ("gun", (x, y) => U(Cut(B(x, y, .04f, .30f, .84f, .20f, .05f), S(x, y, -.40f, .34f, .70f, .34f, .03f)), P(x, y, -.74f, .16f, -.26f, .16f, -.42f, -.78f, -.90f, -.70f), O(x, y, -.04f, .00f, .20f, .06f))), ("burger", (x, y) => U(Mathf.Max(E(x, y, 0, .10f, .80f, .64f), .16f - y), B(x, y, 0, -.06f, .86f, .10f, .09f), B(x, y, 0, -.50f, .76f, .22f, .18f))),
        ("box", (x, y) => Cut(B(x, y, 0, 0, .78f, .70f, .08f), U(S(x, y, -.9f, .22f, -.24f, .22f, .05f), S(x, y, .24f, .22f, .9f, .22f, .05f), U(S(x, y, -.22f, .8f, -.22f, .06f, .05f), S(x, y, .22f, .8f, .22f, .06f, .05f), S(x, y, -.22f, .06f, .22f, .06f, .05f))))),
        ("heli", (x, y) => U(U(Cut(E(x, y, -.22f, -.16f, .50f, .34f), B(x, y, -.48f, -.06f, .16f, .10f, .06f)), S(x, y, .20f, -.10f, .84f, .00f, .08f), S(x, y, .86f, -.18f, .86f, .24f, .06f)), U(S(x, y, -.88f, .46f, .50f, .46f, .06f), S(x, y, -.20f, .46f, -.20f, .10f, .06f), S(x, y, -.62f, -.68f, .20f, -.68f, .06f)), S(x, y, -.46f, -.68f, -.38f, -.40f, .04f), S(x, y, .04f, -.68f, -.06f, -.40f, .04f))),
    };
    // colour icons: casino chips. A striped rim, a disc with a vertical gradient, then shapes painted on top of each other
    class AppArt { public string n; public Color a, b; public (Func<float, float, float> f, Color c)[] on; }
    static Color H(string h, float a = 1) { int v = Convert.ToInt32(h, 16); return new Color((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f, a); }
    static AppArt[] Apps() => new[]
    {
        new AppArt { n = "phone", a = H("5cf08f"), b = H("0f9d53"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Handset(x * 1.62f, y * 1.62f, -132) / 1.62f, Color.white) } },
        new AppArt { n = "messages", a = H("6cc6ff"), b = H("1f5fe0"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Bubble(x * 1.5f, y * 1.5f) / 1.5f, Color.white), ((x, y) => U(C(x, y, -.24f, .08f, .075f), C(x, y, 0, .08f, .075f), C(x, y, .24f, .08f, .075f)), H("2f74ea")) } },
        new AppArt { n = "camera", a = H("6b7385"), b = H("262a35"), on = new (Func<float, float, float>, Color)[] { ((x, y) => U(B(x, y, 0, -.06f, .62f, .40f, .14f), B(x, y, 0, .34f, .26f, .16f, .08f)), H("f2f4f8")), ((x, y) => C(x, y, 0, -.06f, .29f), H("262a35")), ((x, y) => C(x, y, 0, -.06f, .22f), H("39c0ff")), ((x, y) => C(x, y, -.07f, .02f, .07f), H("e9f8ff")), ((x, y) => C(x, y, .46f, .20f, .06f), H("ff4d4d")) } },
        new AppArt { n = "gallery", a = H("ffd27a"), b = H("ff7a59"), on = new (Func<float, float, float>, Color)[] { ((x, y) => B(x, y, 0, 0, .64f, .50f, .10f), Color.white), ((x, y) => B(x, y, 0, 0, .55f, .41f, .05f), H("58c9f3")), ((x, y) => C(x, y, .26f, .16f, .12f), H("fff1a8")), ((x, y) => Mathf.Max(P(x, y, -.60f, -.41f, -.18f, .18f, .24f, -.41f), B(x, y, 0, 0, .55f, .41f, .05f)), H("2b7a5b")), ((x, y) => Mathf.Max(P(x, y, -.06f, -.41f, .28f, -.02f, .66f, -.41f), B(x, y, 0, 0, .55f, .41f, .05f)), H("3da374")) } },
        new AppArt { n = "yowl", a = H("ff9a3c"), b = H("c81e7a"), on = new (Func<float, float, float>, Color)[] { ((x, y) => C(x, y, .22f, .22f, .42f), H("ffe9a8")), ((x, y) => P(x * 1.22f + .14f, y * 1.22f + .18f, COYOTE) / 1.22f, H("3a0f33")), ((x, y) => C(x, y, -.20f, .02f, .04f), H("ffe9a8")) } },
        new AppArt { n = "map", a = H("e9e2c4"), b = H("b7d39a"), on = new (Func<float, float, float>, Color)[] { ((x, y) => S(x, y, -1.1f, -.62f, .2f, 1.1f, .13f), Color.white), ((x, y) => S(x, y, -.9f, .78f, 1.1f, -.36f, .10f), H("ffd45e")), ((x, y) => U(C(x, y, .10f, .24f, .30f), P(x, y, -.16f, .10f, .10f, -.52f, .36f, .10f)), H("e5383b")), ((x, y) => C(x, y, .10f, .24f, .12f), Color.white) } },
        new AppArt { n = "wallet", a = H("3fd0a8"), b = H("0b6b5d"), on = new (Func<float, float, float>, Color)[] { ((x, y) => P(x, y, -.50f, .26f, .34f, .60f, .46f, .26f), H("c9f7d8")), ((x, y) => B(x, y, 0, -.08f, .62f, .40f, .12f), H("f6efe0")), ((x, y) => B(x, y, .46f, -.08f, .26f, .15f, .10f), H("0b6b5d")), ((x, y) => C(x, y, .38f, -.08f, .06f), H("ffd45e")) } },
        new AppArt { n = "people", a = H("ff86b3"), b = H("d42a68"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Person((x - .30f) * 1.75f, y * 1.75f, 0, 1) / 1.75f, H("ffd3e2")), ((x, y) => Person((x + .18f) * 1.5f, y * 1.5f, 0, 1) / 1.5f, Color.white), ((x, y) => Heart((x - .34f) * 3.1f, (y - .46f) * 3.1f) / 3.1f, H("ffe14d")) } },
        new AppArt { n = "work", a = H("8be0c0"), b = H("1d7f6a"), on = new (Func<float, float, float>, Color)[] { ((x, y) => O(x, y, 0, .34f, .22f, .06f), H("fff6e6")), ((x, y) => B(x, y, 0, -.10f, .62f, .40f, .10f), H("fff6e6")), ((x, y) => B(x, y, 0, -.06f, .62f, .045f), H("1d7f6a")), ((x, y) => B(x, y, 0, -.08f, .11f, .10f, .04f), H("ffd45e")) } },
        new AppArt { n = "settings", a = H("a6adba"), b = H("4c5361"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Gear(x * 1.28f, y * 1.28f) / 1.28f, H("f4f5f7")), ((x, y) => O(x, y, 0, 0, .31f, .03f), H("4c5361")) } },
        new AppArt { n = "store", a = H("ffd65c"), b = H("ea7a00"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Wing(Mathf.Abs(x), y), H("fffaf0")), ((x, y) => B(x, y, 0, -.02f, .46f, .30f, .06f), H("1f7a4a")), ((x, y) => Mathf.Abs(B(x, y, 0, -.02f, .39f, .23f, .05f)) - .016f, H("8fe0ae")), ((x, y) => C(x, y, 0, -.02f, .165f), H("e6f7dc")), ((x, y) => Dollar(x * 5.2f, (y + .02f) * 5.2f) / 5.2f, H("1f7a4a")) } },
        new AppArt { n = "arms", a = H("8fa6c8"), b = H("24344f"), on = new (Func<float, float, float>, Color)[] { ((x, y) => O(x, y, 0, 0, .50f, .055f), H("f1f5fb")), ((x, y) => U(S(x, y, -.74f, 0, -.30f, 0, .045f), S(x, y, .30f, 0, .74f, 0, .045f), S(x, y, 0, .30f, 0, .74f, .045f), S(x, y, 0, -.74f, 0, -.30f, .045f)), H("f1f5fb")), ((x, y) => StarShape(x, y + .01f, .24f), H("e5484d")) } },
        new AppArt { n = "tides", a = H("cfeaf2"), b = H("6ba6bb"), on = new (Func<float, float, float>, Color)[] { ((x, y) => Cut(C(x, y, .22f, .34f, .30f), C(x, y, .36f, .42f, .25f)), H("fff7dc")), ((x, y) => Mathf.Max(y - (-.08f + .075f * Mathf.Sin(x * 6.5f)), -.95f - y), H("3f87a0")), ((x, y) => Mathf.Max(y - (-.36f + .075f * Mathf.Sin(x * 6.5f + 2)), -.95f - y), H("2a6a83")), ((x, y) => Mathf.Max(y - (-.62f + .06f * Mathf.Sin(x * 6.5f + 4)), -.95f - y), H("1b5068")) } },
    };
    // three feathers of a wing to the right, and a dollar sign
    static float Wing(float x, float y) => U(S(x, y, .30f, .02f, .86f, .42f, .10f), S(x, y, .34f, -.06f, .84f, .14f, .09f), S(x, y, .36f, -.14f, .70f, -.12f, .08f));
    static float Dollar(float x, float y) => U(x > .02f && y < .26f ? .3f : O(x, y, 0, .26f, .28f, .09f), x < -.02f && y > -.26f ? .3f : O(x, y, 0, -.26f, .28f, .09f), S(x, y, 0, -.72f, 0, .72f, .07f));

    // ------------------------------------------------------------------ painting
    static Task paint; static Color32[] smallPx, bigPx; static readonly Color32[][] wallPx = new Color32[6][];
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] static void Early() { paint = Task.Run(() => { smallPx = PaintSmall(); bigPx = PaintBig(); goodsPx = PaintGoods(); for (int i = 0; i < wallPx.Length; i++) wallPx[i] = PaintWall(i); Warm(); }); }
    static Color32[] PaintSmall()
    {
        var px = new Color32[COLS * CELL * COLS * CELL]; int k = 0; float half = CELL / 2f; for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 0);
        foreach (var g in GLYPHS) { int ox = k % COLS * CELL, oy = k / COLS * CELL; k++; for (int y = 0; y < CELL; y++) for (int x = 0; x < CELL; x++) { float d = g.f((x + .5f - half) / half, (y + .5f - half) / half); px[(oy + y) * COLS * CELL + ox + x].a = (byte)(255 * Mathf.Clamp01(.5f - d * half)); } }
        return px;
    }
    // round box, round-topped box, plain white, the app icons, a fade and a soft blob
    static Color32[] PaintBig()
    {
        int N = BIG * 4; var bp = new Color32[N * BIG * BROWS]; for (int i = 0; i < bp.Length; i++) bp[i] = new Color32(255, 255, 255, 0);
        void Cell(int i, Func<int, int, Color32> f) { int ox = i % 4 * BIG, oy = i / 4 * BIG; for (int y = 0; y < BIG; y++) for (int x = 0; x < BIG; x++) bp[(oy + y) * N + ox + x] = f(x, y); }
        Cell(0, (x, y) => new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(.5f - B(x + .5f - 64, y + .5f - 64, 0, 0, 62, 62, BORDER - 2)))));
        Cell(1, (x, y) => new Color32(255, 255, 255, (byte)(255 * (y < 64 ? Mathf.Clamp01(62.5f - Mathf.Abs(x + .5f - 64)) : Mathf.Clamp01(.5f - B(x + .5f - 64, y + .5f - 64, 0, 0, 62, 62, BORDER - 2))))));
        Cell(2, (x, y) => new Color32(255, 255, 255, 255)); Cell(12, (x, y) => new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01((y - 12) / 103f)))); Cell(13, (x, y) => { float q = Mathf.Clamp01(1 - C(x + .5f, y + .5f, 64, 64, 0) / 62); return new Color32(255, 255, 255, (byte)(255 * q * q)); });
        int c = 3; foreach (var ap in Apps())
        {
            var art = ap; Cell(c, (x, y) =>
            {
                float u = (x + .5f - 64) / 62, v = (y + .5f - 64) / 62, q = Mathf.Sqrt(u * u + v * v), edge = Mathf.Clamp01((1 - q) * 62 + .5f); if (edge <= 0) return new Color32(255, 255, 255, 0); var cream = H("fff3d9"); var col = Color.Lerp(art.b, Color.black, .30f);
                float turn = Mathf.Repeat(Mathf.Atan2(v, u) / (2 * Mathf.PI) * 8 + .5f, 1), dash = Mathf.Clamp01((.21f - Mathf.Abs(turn - .5f)) * .785f * q * 62 + .5f) * Mathf.Clamp01((q - .835f) * 62 + .5f) * Mathf.Clamp01((.975f - q) * 62 + .5f); col = Color.Lerp(col, cream, dash * .95f); col = Color.Lerp(col, cream, .55f * Mathf.Clamp01(.5f - (Mathf.Abs(q - .80f) - .010f) * 62));
                float disc = Mathf.Clamp01((.775f - q) * 62 + .5f); var face = Color.Lerp(art.b, art.a, v * .62f + .5f); face = Color.Lerp(face, Color.white, .12f * Mathf.Clamp01((v - .28f) * 3)); if (disc > 0) foreach (var (f, fc) in art.on) { float a = Mathf.Clamp01(.5f - f(u / .80f, v / .80f) * .80f * 62) * fc.a; if (a > 0) face = Color.Lerp(face, fc, a); }
                col = Color.Lerp(col, face, disc); col.a = edge; return col;
            }); c = c == 11 ? 14 : c + 1;      // 12 and 13 are taken
        }
        return bp;
    }
    public static void Init()
    {
        if (small) return; sprites.Clear(); try { paint?.Wait(); } catch (Exception x) { Debug.LogException(x); } if (smallPx == null) smallPx = PaintSmall(); if (bigPx == null) bigPx = PaintBig(); int k = 0, c = 3;
        small = Tex(COLS * CELL, COLS * CELL, smallPx, true); foreach (var g in GLYPHS) { sprites[g.n] = Sprite.Create(small, new Rect(k % COLS * CELL, k / COLS * CELL, CELL, CELL), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect); k++; }
        big = Tex(BIG * 4, BIG * BROWS, bigPx, true); Rect At(int i) => new Rect(i % 4 * BIG, i / 4 * BIG, BIG, BIG); smallPx = bigPx = null;
        Round = Sprite.Create(big, At(0), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(BORDER, BORDER, BORDER, BORDER)); RoundTop = Sprite.Create(big, At(1), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(BORDER, 4, BORDER, BORDER));
        White = Sprite.Create(big, new Rect(2 * BIG + 32, 32, 64, 64), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect); Fade = Sprite.Create(big, new Rect(16, 3 * BIG + 12, 96, 104), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect); Soft = Sprite.Create(big, At(13), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect); foreach (var ap in Apps()) { sprites["app." + ap.n] = Sprite.Create(big, At(c), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect); c = c == 11 ? 14 : c + 1; } InitGoods();
    }
    static Texture2D Tex(int w, int h, Color32[] px, bool mips) { var t = new Texture2D(w, h, TextureFormat.RGBA32, mips, false) { wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear }; t.SetPixels32(px); t.Apply(mips, true); return t; }
    public static Sprite G(string n) => sprites.TryGetValue(n, out var s) ? s : White;
    public static Sprite App(string n) { if (n == "appyard" && !sprites.ContainsKey("app.appyard")) sprites["app.appyard"] = Yard(); if (n == "hit" && !sprites.ContainsKey("app.hit")) sprites["app.hit"] = Scope(); return G("app." + n); }
    // the Appyard badge: four little tiles on a blue chip, one of them lit
    // Contracts: a red ring with cross hairs on black
    static Sprite Scope() { const int N = 128; var t = new Texture2D(N, N, TextureFormat.RGBA32, true); var p = new Color32[N * N]; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = x - 63.5f, dy = y - 63.5f, r = Mathf.Sqrt(dx * dx + dy * dy); Color c = new Color(.09f, .05f, .07f); if (r > 30 && r < 38 || r < 5 || (Mathf.Abs(dx) < 3 || Mathf.Abs(dy) < 3) && r > 12 && r < 52) c = new Color(1, .3f, .37f); c.a = Mathf.Clamp01(63 - r); p[y * N + x] = c; } t.SetPixels32(p); t.Apply(true); return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100); }
    static Sprite Yard() { const int N = 128; var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear }; var p = new Color32[N * N]; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = x - 63.5f, dy = y - 63.5f, r = Mathf.Sqrt(dx * dx + dy * dy), al = Mathf.Clamp01(63 - r); Color c = r > 55 ? ((int)((Mathf.Atan2(dy, dx) + 6.4f) * 4) % 2 == 0 ? Color.white : new Color(.30f, .34f, .85f)) : Color.Lerp(new Color(.36f, .42f, 1), new Color(.55f, .32f, .95f), y / 128f); for (int k = 0; k < 4; k++) { float cx = k % 2 == 0 ? 46 : 82, cy = k < 2 ? 46 : 82; if (Mathf.Abs(x - cx) < 14 && Mathf.Abs(y - cy) < 14) c = k == 3 ? new Color(1, .82f, .3f) : new Color(1, 1, 1); } c.a = al; p[y * N + x] = c; } t.SetPixels32(p); t.Apply(true); return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(.5f, .5f), 100); }
    // outline of a rounded box with a line of constant width, one sprite per radius
    static readonly Dictionary<int, Sprite> rings = new Dictionary<int, Sprite>();
    public static Sprite Ring(int r, float line = 2.6f)
    {
        if (rings.TryGetValue(r, out var s) && s) return s; int R = r * 2, n = R * 2 + 8; var px = new Color32[n * n]; float h = n / 2f;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float d = B(x + .5f - h, y + .5f - h, 0, 0, h - 1, h - 1, R); px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(.5f - d) * Mathf.Clamp01(.5f + d + line * 2))); }
        s = Sprite.Create(Tex(n, n, px, false), new Rect(0, 0, n, n), new Vector2(.5f, .5f), 200, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R)); rings[r] = s; return s;
    }

    // ------------------------------------------------------------------ wallpapers (half the screen's size, soft on purpose)
    static readonly Texture2D[] walls = new Texture2D[6];
    static float N2(int x, int y) { unchecked { uint n = (uint)(x * 374761393 + y * 668265263); n = (n ^ (n >> 13)) * 1274126177u; return ((n ^ (n >> 16)) & 0xffff) / 65535f; } }
    static Color Grad(float t, params Color[] c) { t = Mathf.Clamp01(t) * (c.Length - 1); int i = Mathf.Min(c.Length - 2, (int)t); return Color.Lerp(c[i], c[i + 1], t - i); }
    const int WW = 156, WH = 332;
    public static Texture2D Wallpaper(int i) { i = Mathf.Clamp(i, 0, walls.Length - 1); if (walls[i]) return walls[i]; var px = wallPx[i] ?? PaintWall(i); wallPx[i] = null; return walls[i] = Tex(WW, WH, px, false); }
    static Color32[] PaintWall(int i)
    {
        const int w = WW, h = WH; var px = new Color32[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h; Color c;
                float Stars(float thr) { int sx = x / 2, sy = y / 2; float n = N2(sx, sy); return n > thr ? (n - thr) / (1 - thr) : 0; }
                switch (i)
                {
                    case 0:      // skyline at dusk with neon edges
                        c = Grad(v, H("ff8a4c"), H("f0497d"), H("6a2a9c"), H("1b1447"), H("0a0a24")); c += Color.white * Stars(.994f) * Mathf.Clamp01(v * 2 - 1.1f) * .8f;
                        { int b = x / 13; float top = .10f + N2(b, 7) * .22f + (b == 5 ? .16f : 0); if (v < top) { bool lit = N2(x / 3, y / 4) > .72f && x % 3 != 0 && y % 4 != 0; c = lit ? Color.Lerp(H("ffd27a"), H("ff5fa8"), N2(b, 3)) * .85f : Color.Lerp(H("0b0818"), H("231041"), v * 3); if (top - v < .006f) c = N2(b, 9) > .5f ? H("38f0ff") : H("ff3fa4"); } }
                        break;
                    case 1:      // dunes
                        { c = Grad(v, H("f9c784"), H("fcdca0"), H("8fd0e8"), H("3f8fd0")); float d = C(u * .47f, v, .34f, .70f, .055f); c = Color.Lerp(c, H("fff6d0"), Mathf.Clamp01(.5f - d * 160)); c = Color.Lerp(c, H("fff0c0"), Mathf.Clamp01(.35f - d * 4) * .5f); for (int k = 0; k < 4; k++) { float e = .46f - k * .115f + .035f * Mathf.Sin(u * (4 + k * 1.7f) + k * 2.1f) + .015f * Mathf.Sin(u * 13 + k); if (v < e) c = Color.Lerp(Grad(k / 3f, H("e7a86a"), H("d98b4e"), H("b5673a"), H("7c4128")), Color.white, .10f * Mathf.Clamp01(1 - (e - v) * 12)); } }
                        break;
                    case 2:      // card table
                        { float d = Mathf.Sqrt((u - .5f) * (u - .5f) + (v - .55f) * (v - .55f) * 2); c = Color.Lerp(H("1f8f5a"), H("08331f"), Mathf.Clamp01(d * 1.25f)); c *= .93f + .14f * N2(x, y); float gx = Mathf.Repeat(u * 3 + (Mathf.FloorToInt(v * 6) % 2) * .5f, 1) * 2 - 1, gy = Mathf.Repeat(v * 6, 1) * 2 - 1; int kind = (Mathf.FloorToInt(u * 3) + Mathf.FloorToInt(v * 6)) % 4; float s = kind == 0 ? Heart(gx * 1.9f, gy * 1.9f) : kind == 1 ? Mathf.Abs(gx * 1.3f) + Mathf.Abs(gy) - .46f : kind == 2 ? U(U(Heart(gx * 1.9f, -gy * 1.9f), P(gx * 1.9f, gy * 1.9f, -.25f, -.8f, .25f, -.8f, 0, 0)), 9) : U(C(gx * 1.9f, gy * 1.9f, 0, .42f, .34f), C(gx * 1.9f, gy * 1.9f, -.38f, -.12f, .34f), C(gx * 1.9f, gy * 1.9f, .38f, -.12f, .34f), P(gx * 1.9f, gy * 1.9f, -.25f, -.8f, .25f, -.8f, 0, 0)); c = Color.Lerp(c, H("5fd39a"), Mathf.Clamp01(.5f - s * 14) * .16f); }
                        break;
                    case 3: c = Grad(v, H("05060f"), H("0d1638"), H("16245c"), H("0a1030")); c += new Color(.75f, .85f, 1) * Stars(.985f) * .9f; c += H("3b6cff") * (.22f * Mathf.Exp(-Mathf.Pow((v - .42f - .10f * Mathf.Sin(u * 5)) * 9, 2))) + H("8b4dff") * (.18f * Mathf.Exp(-Mathf.Pow((v - .55f - .08f * Mathf.Sin(u * 4 + 2)) * 8, 2))); break;
                    case 4: { c = Grad(v + .08f * Mathf.Sin(u * 5), H("ff9a3c"), H("ff3f8e"), H("a21caf"), H("3b0764")); float s = Mathf.Repeat((u + v * 2.1f) * 7, 1); c = Color.Lerp(c, Color.white, s < .5f ? .035f : 0); } break;
                    default:     // something over the hills
                        { c = Grad(v, H("03130c"), H("06281a"), H("0c4a33"), H("04140f")); c += new Color(.7f, 1, .85f) * Stars(.988f) * .7f; float e = .16f + .05f * Mathf.Sin(u * 6 + 1) + .02f * Mathf.Sin(u * 17); float beam = Mathf.Clamp01(1 - Mathf.Abs(u - .5f) / (.06f + (.66f - v) * .42f)); if (v < .66f) c += H("58ffb0") * (beam * beam * .34f * Mathf.Clamp01(v * 1.6f)); float s = Saucer((u - .5f) * 3.6f, (v - .68f) * 7.6f); c = Color.Lerp(c, Color.Lerp(H("1c2a26"), H("9affd0"), Mathf.Clamp01((.70f - v) * 22)), Mathf.Clamp01(.5f - s * 30)); if (v < e) c = H("010704"); }
                        break;
                }
                c.a = 1; px[y * w + x] = c;
            }
        return px;
    }

    // ------------------------------------------------------------------ sounds
    const int SR = 22050; static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(); static readonly ConcurrentDictionary<string, float[]> waves = new ConcurrentDictionary<string, float[]>(); [ThreadStatic] static bool ahead;
    static AudioClip Make(string n, float len, Func<float, float> f)
    {
        if (!ahead && clips.TryGetValue(n, out var c) && c) return c; if (ahead || !waves.TryRemove(n, out var d)) { int k = (int)(len * SR); d = new float[k]; for (int i = 0; i < k; i++) d[i] = Mathf.Clamp(f(i / (float)SR), -1, 1) * Mathf.Clamp01(Mathf.Min(i, k - i) / 90f); } if (ahead) { waves[n] = d; return null; }
        c = AudioClip.Create(n, d.Length, 1, SR, false); c.SetData(d, 0); clips[n] = c; return c;
    }
    static void Warm() { ahead = true; try { for (int i = 0; i < RINGS.Length; i++) Ringtone(i); foreach (char ch in KEYS) Tone(ch); _ = RingBack; _ = Ended; _ = Buzz; _ = Pop; _ = Whoosh; _ = Shutter; } finally { ahead = false; } }
    static float Sin(float f, float t) => Mathf.Sin(2 * Mathf.PI * f * t); static float Semi(float n) => 440 * Mathf.Pow(2, n / 12f);
    // notes: (start in steps, semitones from A4); every note is a decaying voice
    static Func<float, float> Tune(float step, float decay, Func<float, float, float> voice, params (int at, int n)[] notes) => t => { float s = 0; foreach (var (at, n) in notes) { float q = t - at * step; if (q >= 0 && q < .8f) s += voice(Semi(n), q) * Mathf.Exp(-q * decay) * Mathf.Clamp01(q * 300); } return s * .34f; };
    public static AudioClip Ringtone(int i)
    {
        switch (i)
        {
            case 1: return Make("ring1", 2.6f, Tune(.11f, 6.5f, (f, t) => Sin(f, t) + .35f * Sin(f * 2.76f, t) * Mathf.Exp(-t * 9) + .2f * Sin(f * 5.4f, t) * Mathf.Exp(-t * 16), (0, 3), (1, 7), (2, 10), (3, 15), (4, 12), (5, 15), (6, 19), (8, 15), (9, 19), (10, 22), (12, 27)));
            case 2: return Make("ring2", 2.8f, Tune(.16f, 9, (f, t) => Sin(f * .5f, t) + .6f * Sin(f * 2, t) * Mathf.Exp(-t * 30), (0, 0), (1, 0), (2, 3), (3, 5), (4, 3), (5, 0), (6, -2), (8, 0), (9, 0), (10, 3), (11, 7), (12, 5), (13, 3)));
            case 3: return Make("ring3", 2.4f, t => { float g = t < 1.0f || t > 1.25f && t < 2.2f ? 1 : 0; float trem = .55f + .45f * Mathf.Sign(Sin(20, t)); return g * trem * (.28f * Sin(1480, t) + .22f * Sin(1975, t) + .12f * Sin(3120, t)); });
            case 4: return Make("ring4", 2.8f, t => { float f = 520 + 190 * Sin(.9f, t) + 60 * Sin(5.5f, t); float ph = 520 * t - 190 / (2 * Mathf.PI * .9f) * Mathf.Cos(2 * Mathf.PI * .9f * t) - 60 / (2 * Mathf.PI * 5.5f) * Mathf.Cos(2 * Mathf.PI * 5.5f * t); return .32f * Mathf.Sin(2 * Mathf.PI * ph) * (.8f + .2f * Sin(5.5f, t)) + .06f * Mathf.Sin(4 * Mathf.PI * ph) * (f > 0 ? 1 : 0); });
            default: return Make("ring0", 2.4f, Tune(.10f, 8, (f, t) => .7f * Sin(f, t) + .3f * Mathf.Sign(Sin(f, t)) * Mathf.Exp(-t * 14) + .25f * Sin(f * .5f, t), (0, 0), (2, 3), (3, 7), (4, 10), (6, 7), (7, 10), (8, 12), (10, 15), (12, 12), (13, 10), (14, 7), (15, 3)));
        }
    }
    public static AudioClip RingBack => Make("ringback", 1.1f, t => .16f * (Sin(440, t) + Sin(480, t)));
    public static AudioClip Ended => Make("ended", .72f, t => Mathf.Repeat(t, .24f) < .13f ? .16f * (Sin(480, t) + Sin(620, t)) : 0);
    public static AudioClip Buzz => Make("buzz", .42f, t => Mathf.Repeat(t, .21f) < .15f ? .5f * Sin(148, t) + .2f * Sin(296, t) : 0);
    public static AudioClip Pop => Make("pop", .22f, t => .35f * (t < .09f ? Sin(880, t) * Mathf.Exp(-t * 18) : Sin(1320, t - .09f) * Mathf.Exp(-(t - .09f) * 22)));
    public static AudioClip Whoosh => Make("whoosh", .28f, t => .30f * Sin(500 + 1800 * t, t) * Mathf.Exp(-t * 12) + .05f * (N2((int)(t * SR), 3) - .5f) * Mathf.Sin(Mathf.PI * t / .28f));
    public static AudioClip Shutter => Make("shutter", .20f, t => { float k(float at, float dec) { float q = t - at; return q < 0 ? 0 : Mathf.Exp(-q * dec); } float n = N2((int)(t * SR), 11) * 2 - 1; return n * (.75f * k(.002f, 190) + .55f * k(.072f, 150)) + .25f * Sin(2400, t) * k(.002f, 120) + .2f * Sin(1700, t) * k(.072f, 110); });
    static readonly float[] ROW = { 697, 770, 852, 941 }, COL = { 1209, 1336, 1477 }; const string KEYS = "123456789*0#";
    public static AudioClip Tone(char ch) { int i = Mathf.Max(0, KEYS.IndexOf(ch)); return Make("tone" + i, .13f, t => .18f * (Sin(ROW[i / 3], t) + Sin(COL[i % 3], t))); }
}
