using System.Collections.Generic;
using UnityEngine;

// What waits under the empty box of a copy: a retro fight, drawn pixel by pixel, against THE OWNER. He heals, every bar you empty is followed by
// a bigger one, and after the final notice nothing on the screen is safe. There is no way to win; there is only how long you last.
public class GuardBoss
{
    public const int W = 192, H = 108; public const float FINAL = 71, END = 75; const int G = 96; public readonly Color32[] px = new Color32[W * H]; public bool over, cheat; public int bars, tries = 1; public float t, best;
    public struct In { public float x; public bool jump, fire, start; }
    class Shot { public float x, y, vx, vy, age; public int kind; } readonly List<Shot> mine = new List<Shot>(), his = new List<Shot>(); readonly System.Random rng = new System.Random(5);
    float pxp, py, vy, coyote, gun, safe, bx, by, hp, max, hurt, atk, beamT, beamX, shake, overT, say; bool face = true; float jump; int hearts, step, pattern; string line = ""; public int sfx;
    static readonly Color32 BG = C(0x0b0620), BG2 = C(0x1b0d3a), WHITE = C(0xffffff), RED = C(0xff2f5d), PINK = C(0xff7ab6), YEL = C(0xffd24a), CY = C(0x3ad6ff), GREY = C(0x6d6a8c), DARK = C(0x2a1b4e), SKIN = C(0xf2b48a), GRN = C(0x5dff8f);
    static Color32 C(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
    static readonly string[] TAUNT = { "BRO.", "NOT YOUR GAME.", "NICE TRY.", "CLAIM DENIED.", "ASK FIRST, BRO.", "I HEAL. DO YOU?", "PUT ME BACK." };
    public GuardBoss() { Reset(); }
    public void Reset() { mine.Clear(); his.Clear(); pxp = 30; py = G - 10; vy = 0; hearts = 5; safe = 1.5f; bx = W / 2f; by = 30; max = hp = 60; bars = 0; jump = 0; t = atk = beamT = gun = hurt = shake = overT = 0; over = false; pattern = step = 0; Talk("YOU COPIED ME. NOW FIGHT ME."); }
    void Talk(string s) { line = s; say = 2.6f; }
    float F(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    public void Step(float dt, In i)
    {
        sfx = 0; if (over) { overT += dt; if (i.start && overT > 1.2f) { tries++; Reset(); } return; }
        t += dt; say -= dt; safe -= dt; gun -= dt; hurt -= dt; shake = Mathf.Max(0, shake - dt * 3); bool final = t > FINAL;
        // you
        if (Mathf.Abs(i.x) > .1f) face = i.x > 0; if (Flip) i.x = -i.x; if (t > 34 && t < 42) i.x *= .55f; pxp = Mathf.Clamp(pxp + i.x * 62 * dt, 4, W - 12); coyote = py >= G - 10 ? .1f : coyote - dt; if (i.jump && coyote > 0) { vy = -150; coyote = 0; sfx = 1; } vy += 400 * dt; py = Mathf.Min(G - 10, py + vy * dt); if (py >= G - 10) vy = Mathf.Min(0, vy);
        if (i.fire && gun <= 0) { gun = .16f; float dx = bx - (pxp + 4), dy = by - py, m = Mathf.Max(1, Mathf.Sqrt(dx * dx + dy * dy)); mine.Add(new Shot { x = pxp + 4, y = py + 2, vx = dx / m * 170, vy = dy / m * 170 }); sfx = 2; }
        // him
        float rage = 1 + bars * .35f + t / 40; bx = W / 2f + Mathf.Sin(t * .7f * Mathf.Min(2, rage)) * 58; by = 30 + Mathf.Sin(t * 1.9f) * 6; hp = Mathf.Min(max, hp + dt * (4 + bars * 5));
        for (int k = mine.Count - 1; k >= 0; k--) { var s = mine[k]; s.x += s.vx * dt; s.y += s.vy * dt; if (s.y < -4 || s.x < -4 || s.x > W + 4) { mine.RemoveAt(k); continue; } float dx = s.x - bx, dy = s.y - by; if (dx * dx + dy * dy < 19 * 19) { mine.RemoveAt(k); hp -= 2; hurt = .08f; } }
        if (hp <= 0) { bars++; max = 60 + bars * 50; hp = max; shake = 1; safe = 1; Talk(bars == 1 ? "YOU THOUGHT THAT WAS IT?" : bars == 2 ? "COPYRIGHT CLAIM: DENIED" : "BAR " + (bars + 1) + " OF INFINITY"); sfx = 4; his.Clear(); }
        if (say < -5 && !final) Talk(TAUNT[rng.Next(TAUNT.Length)]);
        atk -= dt * rage; if (atk <= 0 && t > 2) { atk = 1.2f; Attack(rage); }
        if (jump > 0) { jump -= dt; if (jump < .55f) { bx = Mathf.Lerp(bx, pxp + 4, dt * 14); by = Mathf.Lerp(by, G - 22, 1 - jump / .55f); } if (Mathf.Abs(bx - pxp - 4) < 18 && Mathf.Abs(by - py) < 20) Hit(1, false); if (jump <= 0) { shake = 1; for (int k = -1; k <= 1; k += 2) for (int m = 0; m < 3; m++) his.Add(new Shot { x = bx, y = G - 5, vx = k * (60 + m * 25) }); } }
        if (beamT > 0) { beamT -= dt; if (beamT < .45f && Mathf.Abs(pxp + 4 - beamX) < 9) Hit(1, false); }
        if (final) { if (say < 0) Talk("FINAL NOTICE."); shake = Mathf.Max(shake, .6f); if (t > FINAL + 2.4f) Hit(1, true); if (t >= END && !over) { hearts = 0; over = true; overT = 0; sfx = 5; best = Mathf.Max(best, t); } }      // the whole screen, and nothing helps: it is over after 75 seconds
        for (int k = his.Count - 1; k >= 0; k--) { var s = his[k]; s.age += dt; if (s.kind == 3) { float dx = pxp + 4 - s.x, dy = py + 5 - s.y, m = Mathf.Max(1, Mathf.Sqrt(dx * dx + dy * dy)); s.vx = Mathf.Lerp(s.vx, dx / m * 66, dt * 2.2f); s.vy = Mathf.Lerp(s.vy, dy / m * 66, dt * 2.2f); if (s.age > 5) { his.RemoveAt(k); continue; } } if (s.kind == 4) { if (s.age > 1.7f) { his.RemoveAt(k); continue; } if (s.age < .8f) continue; } if (s.kind == 1) { s.vx = Mathf.Sin(s.age * 5) * 26; } s.x += s.vx * dt; s.y += s.vy * dt; if (s.kind == 2 && s.y > G - 4) { s.y = G - 4; s.vy = 0; s.vx = Mathf.Sign(pxp - s.x) * 55 * Mathf.Sign(1.4f - s.age); if (s.age > 2.4f) { his.RemoveAt(k); continue; } } if (s.y > G + 4 || s.y < -8 || s.x < -8 || s.x > W + 8) { his.RemoveAt(k); continue; } if (Mathf.Abs(s.x - (pxp + 4)) < 5 && Mathf.Abs(s.y - (py + 5)) < 6) { his.RemoveAt(k); Hit(1, false); } }
    }
    // every few seconds he adds something: walls, homing papers, burning floor, jumping on you, copies of himself, your own controls
    bool Flip => t > 50 && t < 60; int Pool => Mathf.Min(8, 4 + (int)(t / 8));
    void Attack(float rage)
    {
        if (t > 49 && t < 51.5f) Talk("YOUR CONTROLS ARE MINE NOW."); else if (t > 33 && t < 35) Talk("HEAVY PAPERWORK."); pattern = (pattern + 1 + rng.Next(2)) % Pool; float v = 48 * Mathf.Min(2.1f, rage);
        if (pattern == 0) { float a = Mathf.Atan2(py - by, pxp - bx); for (int k = -1 - bars / 2; k <= 1 + bars / 2; k++) his.Add(new Shot { x = bx, y = by + 14, vx = Mathf.Cos(a + k * .24f) * v * 1.4f, vy = Mathf.Sin(a + k * .24f) * v * 1.4f }); }
        else if (pattern == 1) { int n = 10 + bars * 3; for (int k = 0; k < n; k++) { float a = k * 6.283f / n + t; his.Add(new Shot { x = bx, y = by, vx = Mathf.Cos(a) * v, vy = Mathf.Sin(a) * v }); } }
        else if (pattern == 2) { for (int k = 0; k < 5 + bars * 2; k++) his.Add(new Shot { x = F(6, W - 6), y = F(-30, -4), vy = v * .8f, kind = 1 }); if (bars > 0) his.Add(new Shot { x = bx, y = by, vy = 90, kind = 2 }); }
        else if (pattern == 3) { beamT = 1.15f; beamX = pxp + 4; }
        else if (pattern == 4) { int gap = rng.Next(2, 9); bool left = rng.Next(2) == 0; for (int k = 0; k < 11; k++) if (k != gap && k != gap + 1) his.Add(new Shot { x = left ? -4 : W + 4, y = 12 + k * 8, vx = (left ? 1 : -1) * 64 }); }
        else if (pattern == 5) { for (int k = -1; k <= 1; k++) his.Add(new Shot { x = bx + k * 14, y = by + 12, vx = k * 30, vy = 30, kind = 3 }); }
        else if (pattern == 6) { for (int k = 0; k < 13; k++) his.Add(new Shot { x = 6 + k * 15, y = G - 5, kind = 4 }); }
        else { jump = .9f; Talk("DOWN I COME."); }
        if (t > 44) { for (int k = 0; k < 2; k++) { float cx = k == 0 ? 22 : W - 22, a = Mathf.Atan2(py - 46, pxp - cx); his.Add(new Shot { x = cx, y = 46, vx = Mathf.Cos(a) * 70, vy = Mathf.Sin(a) * 70 }); } }
        sfx = 3;
    }
    void Hit(int n, bool always) { if (!always && (safe > 0 || cheat)) return; if (always && safe > .9f) return; hearts -= always ? 1 : n; safe = always ? .25f : 1.15f; shake = 1; sfx = 5; if (hearts <= 0) { over = true; overT = 0; best = Mathf.Max(best, t); } }

    // ------------------------------------------------------------------ drawing
    int ox, oy; void P(int x, int y, Color32 c) { x += ox; y += oy; if (x >= 0 && y >= 0 && x < W && y < H) px[(H - 1 - y) * W + x] = c; }
    void Box(int x, int y, int w, int h, Color32 c) { for (int b = 0; b < h; b++) for (int a = 0; a < w; a++) P(x + a, y + b, c); }
    const string AL = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.!?,:-'"; static readonly string[] FONT = "25755 65656 34443 65556 74647 74644 34553 55755 72227 11152 55655 44447 57755 65555 25552 65644 25563 65655 34216 72222 55557 55552 55775 55255 55222 71247 75557 26227 61247 61216 55711 74616 34757 71122 75757 75716 00002 22202 61202 00024 02020 00700 22000".Split(' ');
    public void Text(string s, int x, int y, Color32 c, int k = 1, bool mid = true) { if (mid) x -= s.Length * 4 * k / 2; foreach (char ch in s) { int q = AL.IndexOf(ch); if (q >= 0) for (int r = 0; r < 5; r++) { int b = FONT[q][r] - '0'; for (int a = 0; a < 3; a++) if ((b >> (2 - a) & 1) == 1) Box(x + a * k, y + r * k, k, k, c); } x += 4 * k; } }
    void Sprite(string[] s, int x, int y, bool flip, System.Func<char, Color32> col) { for (int r = 0; r < s.Length; r++) for (int a = 0; a < s[r].Length; a++) { char ch = s[r][flip ? s[r].Length - 1 - a : a]; if (ch != '.') P(x + a, y + r, col(ch)); } }
    static readonly string[] YOU = { ".hhhhh..", ".hssks..", ".sssss..", "..sss...", ".wwwwwgg", "wwwwwwg.", "s.www...", "..bbb...", ".bb.bb..", ".dd.dd.." };
    public void Draw()
    {
        ox = oy = 0; bool flash = t > FINAL && ((int)(t * 12) & 1) == 0; for (int y = 0; y < H; y++) { var c = flash ? C(0x7a0020) : y / 6 % 2 == 0 ? BG : BG2; for (int x = 0; x < W; x++) px[(H - 1 - y) * W + x] = c; }
        if (over) { Box(0, 0, W, H, C(0x180008)); Text("GAME OVER", W / 2, 20, RED, 3); Text("BRO, WHY DID YOU COPYRIGHT ME?", W / 2, 46, WHITE); Text("YOU LASTED " + (int)best + " SECONDS. TRIES: " + tries, W / 2, 60, YEL); if (overT > 1.2f && ((int)(overT * 2) & 1) == 0) Text("ENTER: LOSE AGAIN", W / 2, 78, CY); Text("ESC: GIVE UP", W / 2, 90, GREY); return; }
        if (shake > .05f) { ox = (int)(Mathf.Sin(t * 70) * shake * 3); oy = (int)(Mathf.Cos(t * 63) * shake * 2); }
        for (int i = 0; i < 34; i++) P((int)Mathf.Repeat(i * 61 - t * (4 + i % 5 * 3), W), i * 37 % G, i % 4 == 0 ? PINK : GREY); Box(-4, G, W + 8, H - G + 4, DARK); for (int x = -4; x < W + 4; x += 8) Box(x + (int)(t * 0) % 8, G, 7, 2, PINK);
        // THE OWNER: a furious copyright sign
        int bxx = (int)bx, byy = (int)by; var body = hurt > 0 ? WHITE : RED; for (int y = -20; y <= 20; y++) for (int x = -20; x <= 20; x++) { float d = Mathf.Sqrt(x * x + y * y); if (d < 20 && d > 16) P(bxx + x, byy + y, body); else if (d <= 16) P(bxx + x, byy + y, C(0x300818)); if (d < 12 && d > 8 && !(x > 3 && Mathf.Abs(y) < 6)) P(bxx + x, byy + y, hurt > 0 ? WHITE : YEL); }
        int lx = (int)Mathf.Clamp((pxp - bx) / 30, -2, 2); Box(bxx - 11, byy - 14, 7, 5, WHITE); Box(bxx + 5, byy - 14, 7, 5, WHITE); Box(bxx - 9 + lx, byy - 12, 3, 3, BG); Box(bxx + 7 + lx, byy - 12, 3, 3, BG); for (int i = 0; i < 8; i++) { P(bxx - 12 + i, byy - 18 + i / 2, YEL); P(bxx + 12 - i, byy - 18 + i / 2, YEL); } int mo = 2 + (int)(Mathf.Abs(Mathf.Sin(t * 9)) * 4); Box(bxx - 8, byy + 11, 16, mo, BG); for (int i = 0; i < 4; i++) Box(bxx - 7 + i * 4, byy + 11, 2, 2, WHITE);
        if (beamT > 0) { if (beamT >= .45f) { if (((int)(beamT * 20) & 1) == 0) Box((int)beamX - 1, byy + 14, 2, G - byy - 14, RED); } else { Box((int)beamX - 8, byy + 14, 16, G - byy - 14, WHITE); Box((int)beamX - 11, byy + 14, 3, G - byy - 14, RED); Box((int)beamX + 8, byy + 14, 3, G - byy - 14, RED); } }
        foreach (var s in mine) Box((int)s.x - 1, (int)s.y - 1, 2, 3, CY); foreach (var s in his) { int x = (int)s.x, y = (int)s.y; if (s.kind == 1) { Box(x - 3, y - 3, 6, 7, WHITE); Box(x - 2, y - 1, 4, 1, GREY); Box(x - 2, y + 1, 4, 1, GREY); } else if (s.kind == 4) { int fh = s.age < .8f ? 2 : 7 + ((int)(s.age * 20 + x) & 3); Box(x - 5, G - fh, 10, fh, s.age < .8f ? DARK : RED); if (s.age >= .8f) Box(x - 3, G - fh + 2, 6, fh - 2, YEL); } else { Box(x - 2, y - 2, 4, 4, s.kind == 2 || s.kind == 3 ? GRN : PINK); Box(x - 1, y - 1, 2, 2, WHITE); } }
        if (t > 44) foreach (int cx in new[] { 22, W - 22 }) { for (int y = -8; y <= 8; y++) for (int x = -8; x <= 8; x++) { float d = Mathf.Sqrt(x * x + y * y); if (d < 8 && d > 6 || d < 4.5f && d > 2.6f && !(x > 1 && Mathf.Abs(y) < 3)) P(cx + x, 46 + y, PINK); } } if (Flip && ((int)(t * 6) & 1) == 0) Text("MINE", (int)pxp + 4, (int)py - 8, YEL);
        if (safe <= 0 || ((int)(safe * 14) & 1) == 0) Sprite(YOU, (int)pxp, (int)py, !face, ch => ch == 'h' ? DARK : ch == 's' ? SKIN : ch == 'k' ? BG : ch == 'w' ? WHITE : ch == 'g' ? GREY : ch == 'b' ? CY : GREY);
        if (t > FINAL + 2.2f) for (int x = 0; x < W; x += 3) Box(x, 0, 2, G, ((int)(t * 30) + x & 4) == 0 ? WHITE : RED);
        ox = oy = 0; Text("THE OWNER", 4, 3, WHITE, 1, false); Box(44, 3, 120, 5, DARK); Box(44, 3, (int)(120 * Mathf.Clamp01(hp / max)), 5, RED); Text("X" + (bars == 0 ? "1" : "?"), 168, 3, YEL, 1, false); for (int i = 0; i < 5; i++) { var c = i < hearts ? RED : DARK; int x = 4 + i * 9; Box(x, 100, 3, 3, c); Box(x + 4, 100, 3, 3, c); Box(x, 102, 7, 2, c); Box(x + 1, 104, 5, 1, c); Box(x + 3, 105, 1, 1, c); } Text("A D MOVE  W JUMP  SPACE FIRE", 118, 102, GREY); if (say > 0) { int w = line.Length * 4 + 6; Box(W / 2 - w / 2, 56, w, 11, BG); Text(line, W / 2, 59, t > FINAL ? RED : WHITE); }
    }
}
