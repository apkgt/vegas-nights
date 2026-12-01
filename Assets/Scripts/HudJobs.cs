using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

// What work draws on the screen: boxes, texts, buttons and bars, asked for anew every frame (top left is 0, 0; a screen is about 1920 x 1080).
// The automated test presses buttons by their label (JobUI.press).
public static class JobUI
{
    class Cell { public RectTransform rt, trt; public Image im; public Text tx; public bool on, img; }
    static Canvas canvas; static CanvasScaler scaler; static readonly List<Cell> cells = new List<Cell>(); static int n; static Font fd, fb; static Sprite round, circle, star; static float scale = 1; static Vector2 mouse; static bool click, held; static int lastFrame;
    public static float W { get; private set; } = 1920; public static float H { get; private set; } = 1080; public static Vector2 Mouse => mouse; public static bool Click => click; public static bool Held => held; public static string press; public static readonly List<string> labels = new List<string>(), was = new List<string>(); static int swallow;
    public static readonly Color DARK = new Color(.04f, .045f, .06f, .9f), LIGHT = new Color(1, 1, 1, .08f), INK = new Color(1, 1, 1, .95f), SOFT = new Color(1, 1, 1, .66f), GOLD = new Color(1, .82f, .48f), GREEN = new Color(.45f, 1f, .6f), RED = new Color(1, .45f, .4f), BLUE = new Color(.5f, .78f, 1f);
    // hidden as soon as nobody asks for anything any more: pause, map, main menu
    class Shade : MonoBehaviour { void LateUpdate() { bool on = canvas && Game.I && Game.I.started && !Game.I.paused && !Game.I.mapOpen && Time.frameCount - lastFrame < 3; if (canvas && canvas.enabled != on) canvas.enabled = on; } }
    static void Build()
    {
        fd = World.display; fb = World.body; round = Mats.RoundSprite(64, 18); circle = Mats.RoundSprite(64, 0, true); star = Mats.StarSprite(); var go = new GameObject("Work HUD"); go.AddComponent<Shade>(); canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 11; scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f; cells.Clear();
    }
    public static void Begin()
    {
        if (!canvas) Build(); n = 0; lastFrame = Time.frameCount; var G = Game.I; bool show = !G.mapOpen && !G.paused; scale = canvas.scaleFactor > .01f ? canvas.scaleFactor : 1; W = Screen.width / scale; H = Screen.height / scale; var m = UnityEngine.InputSystem.Mouse.current; mouse = new Vector2(-1, -1); click = held = false; if (m != null && show && Cursor.lockState != CursorLockMode.Locked) { var p = m.position.ReadValue(); mouse = new Vector2(p.x / scale, H - p.y / scale); click = m.leftButton.wasPressedThisFrame && swallow <= 0; held = m.leftButton.isPressed; } if (swallow > 0) swallow--; was.Clear(); was.AddRange(labels); labels.Clear();
    }
    public static void End() { for (int i = n; i < cells.Count; i++) if (cells[i].on) { cells[i].on = false; cells[i].rt.gameObject.SetActive(false); } press = null; }
    public static void Swallow() { swallow = 2; click = false; }      // the click that opened this does not press anything in it
    public static void Off() { n = 0; if (canvas) End(); }
    static Cell Next(bool img)
    {
        if (n >= cells.Count)
        {
            var c = new Cell(); var g = new GameObject("cell", typeof(RectTransform)); g.transform.SetParent(canvas.transform, false); c.rt = (RectTransform)g.transform; c.rt.anchorMin = c.rt.anchorMax = c.rt.pivot = new Vector2(0, 1); c.im = g.AddComponent<Image>(); c.im.raycastTarget = false; var t = new GameObject("text", typeof(RectTransform)); t.transform.SetParent(g.transform, false); c.trt = (RectTransform)t.transform; c.trt.anchorMin = Vector2.zero; c.trt.anchorMax = Vector2.one; c.trt.offsetMin = c.trt.offsetMax = Vector2.zero; c.tx = t.AddComponent<Text>(); c.tx.raycastTarget = false; c.tx.supportRichText = true; c.on = true; c.img = true; cells.Add(c);
        }
        var r = cells[n++]; if (!r.on) { r.on = true; r.rt.gameObject.SetActive(true); } if (r.im.enabled != img) r.im.enabled = img; if (r.tx.enabled == img) r.tx.enabled = !img; return r;
    }
    static void Place(Cell c, float x, float y, float w, float h) { var p = new Vector2(x, -y); var s = new Vector2(w, h); if (c.rt.anchoredPosition != p) c.rt.anchoredPosition = p; if (c.rt.sizeDelta != s) c.rt.sizeDelta = s; if (c.rt.localEulerAngles.z != 0) c.rt.localRotation = Quaternion.identity; }
    public static void Box(float x, float y, float w, float h, Color c, bool rounded = true) { var q = Next(true); Place(q, x, y, w, h); q.im.sprite = rounded && w > 12 && h > 12 ? round : null; q.im.type = Image.Type.Sliced; q.im.pixelsPerUnitMultiplier = 1; q.im.color = c; }
    public static void Disc(float x, float y, float r, Color c) { var q = Next(true); Place(q, x - r, y - r, r * 2, r * 2); q.im.sprite = circle; q.im.type = Image.Type.Simple; q.im.color = c; }
    public static void Star(float x, float y, float r, Color c) { var q = Next(true); Place(q, x - r, y - r, r * 2, r * 2); q.im.sprite = star; q.im.type = Image.Type.Simple; q.im.color = c; }
    public static void Pic(float x, float y, float w, float h, Sprite s, Color c, float turn = 0) { var q = Next(true); Place(q, x, y, w, h); q.im.sprite = s; q.im.type = Image.Type.Simple; q.im.color = c; if (turn != 0) q.rt.localRotation = Quaternion.Euler(0, 0, turn); }
    public static void Text(float x, float y, float w, float h, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, bool display = false, bool bold = false, bool wrap = true)
    {
        var q = Next(false); Place(q, x, y, w, h); var t = q.tx; var f = display ? fd : fb; if (t.font != f) t.font = f; if (t.fontSize != size) t.fontSize = size; if (t.alignment != a) t.alignment = a; t.color = c; var st = bold ? FontStyle.Bold : FontStyle.Normal; if (t.fontStyle != st) t.fontStyle = st; var hw = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow; if (t.horizontalOverflow != hw) t.horizontalOverflow = hw; if (t.verticalOverflow != VerticalWrapMode.Overflow) t.verticalOverflow = VerticalWrapMode.Overflow; if (t.text != s) t.text = s;
    }
    public static void Bar(float x, float y, float w, float h, float v, Color c) { Box(x, y, w, h, new Color(1, 1, 1, .14f)); v = Mathf.Clamp01(v); if (v > .005f) Box(x, y, Mathf.Max(h, w * v), h, c); }
    public static bool Over(float x, float y, float w, float h) => mouse.x >= x && mouse.x < x + w && mouse.y >= y && mouse.y < y + h;
    public static bool Down(Key k) { var kb = Keyboard.current; return k != Key.None && kb != null && kb[k].wasPressedThisFrame && !Game.I.paused; }
    // a button: the mouse, its key, or the test
    public static bool Button(float x, float y, float w, float h, string label, Key key = Key.None, Color? tint = null, bool on = true, int size = 24)
    {
        var c = tint ?? new Color(1, 1, 1, .14f); bool over = on && Over(x, y, w, h); if (!on) c.a *= .4f; else if (over) c = Color.Lerp(c, new Color(1, 1, 1, c.a), .25f); Box(x, y, w, h, c); string k = key == Key.None ? "" : $"<b>{Name(key)}</b>  "; float lum = c.r * .3f + c.g * .59f + c.b * .11f; Text(x, y, w, h, k + label, size, on ? lum * c.a > .5f ? new Color(.06f, .06f, .08f) : INK : new Color(1, 1, 1, .35f), TextAnchor.MiddleCenter); if (!on) return false; labels.Add(label); bool hit = over && click || Down(key) || press == label; if (hit) { if (press == label) press = null; Sfx.Play(Sfx.Click, .45f); click = false; } return hit;
    }
    public static string Name(Key k) { if (k >= Key.Digit1 && k <= Key.Digit9) return ((int)(k - Key.Digit1) + 1).ToString(); switch (k) { case Key.Digit0: return "0"; case Key.Space: return "Space"; case Key.Enter: return "Enter"; case Key.Backspace: return "Back"; case Key.LeftArrow: return "Left"; case Key.RightArrow: return "Right"; case Key.UpArrow: return "Up"; case Key.DownArrow: return "Down"; default: return k.ToString(); } }
    // where something in the world is on this screen
    public static bool At(Vector3 w, out Vector2 p) { p = default; var G = Game.I; var s = G.cam.WorldToScreenPoint(w); if (s.z < .2f) return false; p = new Vector2(s.x / scale, H - s.y / scale); return p.x > -60 && p.y > -40 && p.x < W + 60 && p.y < H + 40; }
    // a label over something in the world
    public static void Tag(Vector3 w, string s, Color c, int size = 20, float far = 40)
    {
        if (!At(w, out var p)) return; float d = Vector3.Distance(Game.I.cam.transform.position, w); if (d > far) return; float a = Mathf.Clamp01((far - d) / (far * .25f)), wd = s.Length * size * .56f + 24; Box(p.x - wd / 2, p.y - size * .9f, wd, size * 1.8f, new Color(0, 0, 0, .62f * a)); c.a *= a; Text(p.x - wd / 2, p.y - size * .9f, wd, size * 1.8f, s, size, c, TextAnchor.MiddleCenter, false, false, false);
    }
    public static void Panel(float x, float y, float w, float h, string title, Color tint) { Box(x, y, w, h, DARK); Box(x, y + 14, 8, h - 28, tint); if (title != null) Text(x + 30, y + 18, w - 60, 40, title, 34, tint, TextAnchor.UpperLeft, true); }
    // short notes that float up next to the work panel
    static readonly List<(string s, Color c, float t)> pops = new List<(string, Color, float)>(); public static string LastPop = "";
    public static void Pop(string s, Color c) { LastPop = s; pops.Insert(0, (s, c, Time.unscaledTime)); if (pops.Count > 4) pops.RemoveAt(4); }
    public static void Pops(float x, float y) { for (int i = pops.Count - 1; i >= 0; i--) { float a = Time.unscaledTime - pops[i].t; if (a > 4) { pops.RemoveAt(i); continue; } float k = Mathf.Clamp01(a * 6) * Mathf.Clamp01((4 - a) * 2); float yy = y + i * 38; var c = pops[i].c; c.a *= k; Box(x, yy, 430, 34, new Color(0, 0, 0, .55f * k)); Text(x + 18, yy, 400, 34, pops[i].s, 21, c, TextAnchor.MiddleLeft, false, true, false); } }
}

// The work panel, the line that says what E does, the pay slip at the end and the employers on the map.
public static partial class Jobs
{
    static string shownPrompt;
    static void Panel(float dt, Keyboard k)
    {
        var s = shift; bool hide = G.busy || G.mapOpen || G.paused || PhoneCam.On && s == null || G.menu && (s == null || s.station == null); if (hide) return; G.hud.JobsTick(dt);
        if (!string.IsNullOrEmpty(prompt) && !G.hud.Talking && (s == null || s.station == null)) { float w = Mathf.Clamp(prompt.Length * 12.5f + 60, 320, 1000); JobUI.Box((JobUI.W - w) / 2, JobUI.H - 300, w, 52, new Color(0, 0, 0, .66f)); JobUI.Text((JobUI.W - w) / 2, JobUI.H - 300, w, 52, prompt, 24, Color.white, TextAnchor.MiddleCenter, false, false, false); }
        if (s != null && !PhoneCam.On)
        {
            var j = s.job; bool two = !string.IsNullOrEmpty(s.sub), bar = s.bar >= 0; float h = 132 + (two ? 58 : 0) + (bar ? 30 : 0); JobUI.Box(40, 40, 430, h, JobUI.DARK); JobUI.Box(40, 54, 8, h - 28, j.color); JobUI.Text(66, 52, 380, 32, j.title.ToUpper(), 28, j.color, TextAnchor.UpperLeft, true, false, false); string clock = s.paused ? "PAUSED" : s.planned > 0 ? $"{Mathf.Min(s.done, s.planned)} / {s.planned}" : $"{Mathf.Max(0, (int)(s.left / 60))}:{Mathf.Max(0, (int)(s.left % 60)):00}"; JobUI.Text(66, 52, 386, 32, clock, 28, s.paused ? JobUI.RED : s.planned <= 0 && s.left < 20 ? JobUI.RED : Color.white, TextAnchor.UpperRight, true, false, false); JobUI.Text(66, 86, 300, 24, j.Rank, 18, JobUI.SOFT); JobUI.Text(66, 86, 386, 24, $"${Mathf.RoundToInt(s.earned * j.Mult) + s.tips - s.fines:N0}", 22, JobUI.GREEN, TextAnchor.UpperRight, false, true);
            JobUI.Text(66, 116, 386, 30, s.line, 22, Color.white, TextAnchor.UpperLeft, false, true); float y = 148; if (two) { JobUI.Text(66, y, 386, 56, s.sub, 19, JobUI.SOFT); y += 58; } if (bar) { JobUI.Bar(66, y + 6, 384, 14, s.bar, s.bar > .5f ? JobUI.GREEN : s.bar > .25f ? JobUI.GOLD : JobUI.RED); if (s.barText != null) JobUI.Text(66, y - 14, 384, 20, s.barText, 15, JobUI.SOFT, TextAnchor.UpperRight); } JobUI.Pops(40, 52 + h); if (s.paused) JobUI.Text(66, 40 + h, 420, 26, "The police are after you. Lose them first.", 18, JobUI.RED);
            if (s.station == null && quitT > .1f) { JobUI.Bar(JobUI.W / 2 - 150, JobUI.H - 340, 300, 16, quitT / 1.4f, JobUI.RED); JobUI.Text(JobUI.W / 2 - 200, JobUI.H - 372, 400, 26, "Ending the shift early", 20, Color.white, TextAnchor.UpperCenter); }
        }
        else if (showing != null) SlipTick(dt, k); else JobUI.Pops(40, 60);
    }
    // the pay slip
    static void SlipTick(float dt, Keyboard k)
    {
        slipT -= dt; var x = showing; if (slipT <= 0 || x == null) { showing = null; return; } float w = 520, h = 520, X = JobUI.W - w - 40, Y = 300; JobUI.Box(X, Y, w, h, new Color(.95f, .93f, .88f, .97f)); var ink = new Color(.12f, .12f, .14f); var soft = new Color(.12f, .12f, .14f, .6f); JobUI.Text(X + 30, Y + 22, w - 60, 40, "PAY SLIP", 36, ink, TextAnchor.UpperLeft, true); JobUI.Text(X + 30, Y + 26, w - 60, 30, Clock(x.at), 24, soft, TextAnchor.UpperRight); JobUI.Text(X + 30, Y + 66, w - 60, 28, $"{x.job}, {x.rank.ToLower()}", 22, soft); JobUI.Box(X + 30, Y + 102, w - 60, 2, soft, false);
        float y = Y + 114; void Row(string a, string b, Color c, bool big = false) { JobUI.Text(X + 30, y, w - 60, 30, a, big ? 28 : 22, c, TextAnchor.UpperLeft, false, big); JobUI.Text(X + 30, y, w - 60, 30, b, big ? 28 : 22, c, TextAnchor.UpperRight, false, big); y += big ? 42 : 32; } var bad = new Color(.75f, .12f, .1f); var good = new Color(.08f, .45f, .2f);
        Row($"{x.hours:0.0} hours", $"${x.wage:N0}", ink); Row($"{x.done} done", $"${x.tasks:N0}", ink); Row("Tips", $"${x.tips:N0}", ink); if (x.bonus > 0) Row("Bonus", $"+${x.bonus:N0}", good); if (x.fine > 0) Row("Deductions", $"-${x.fine:N0}", bad); JobUI.Box(X + 30, y + 2, w - 60, 2, soft, false); y += 12; Row("Paid out", $"${x.total:N0}", good, true); y += 6;
        JobUI.Text(X + 30, y, 200, 28, "Work", 22, ink); JobUI.Bar(X + 130, y + 8, w - 160, 14, x.quality, x.quality > .7f ? good : x.quality > .4f ? new Color(.8f, .55f, .1f) : bad); y += 36; JobUI.Text(X + 30, y, 200, 28, "Standing", 22, ink); float v = Mathf.Lerp(x.before, x.after, Mathf.SmoothStep(0, 1, Mathf.Clamp01((14 - slipT - 1) * .8f))); for (int i = 0; i < 5; i++) { JobUI.Star(X + 160 + i * 44, y + 16, 18, new Color(0, 0, 0, .14f)); if (v > i) JobUI.Star(X + 160 + i * 44, y + 16, 18 * Mathf.Clamp01(v - i), new Color(.9f, .62f, .1f)); } JobUI.Text(X + 30, y, w - 60, 28, $"{v:0.0}", 22, ink, TextAnchor.UpperRight); y += 40; if (!string.IsNullOrEmpty(x.note)) JobUI.Text(X + 30, y, w - 60, 52, x.note, 19, soft); if (x.raise) JobUI.Text(X + 30, Y + h - 76, w - 60, 28, "You are being promoted!", 22, good, TextAnchor.UpperLeft, false, true);
        JobUI.Text(X + 30, Y + h - 38, w - 60, 24, "Backspace closes this", 17, soft, TextAnchor.UpperRight); if (k != null && k.backspaceKey.wasPressedThisFrame || ctlSlip) { ctlSlip = false; showing = null; }
    }
    public static bool ctlSlip;
}

public partial class Hud
{
    bool jobsBuilt; readonly List<(Jobs.Job j, Pin pin)> jobPins = new List<(Jobs.Job, Pin)>(); readonly List<Image> jobBlips = new List<Image>(); float jobPinT;
    public int JobPins => jobPins.Count;
    // employers on the big map, and small squares on the minimap for those close by and those you work for
    public void JobsTick(float dt)
    {
        if (!jobsBuilt) { jobsBuilt = true; foreach (var j in Jobs.All) { AddPin(j.pos, j.title, j.color, "W"); var p = pins[pins.Count - 1]; p.dot.rectTransform.sizeDelta = new Vector2(24, 24); jobPins.Add((j, p)); } if (bigArrow) bigArrow.SetAsLastSibling(); }
        var G = Game.I; jobPinT -= dt; if (jobPinT <= 0) { jobPinT = .5f; foreach (var (j, p) in jobPins) { p.pos = j.pos; string n = j.title + (j.m.hired ? "  (you work here)" : "  (work)"); if (p.label.text != n) { p.name = n; p.label.text = n; } p.dot.color = j.m.hired ? Jobs.COL : Color.Lerp(j.color, new Color(.75f, .75f, .8f), .55f); } }
        var mc = G.mapCam; int n2 = 0; if (mc && arrow) foreach (var j in Jobs.All)
            {
                float d = (j.pos - G.PlayerPos).sqrMagnitude, far = j.m.hired ? 600 : 260; if (d > far * far) continue; var v = mc.WorldToViewportPoint(j.pos); var q = new Vector2(v.x - .5f, v.y - .5f); if (Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)) > .47f) continue;
                if (n2 >= jobBlips.Count) { var dot = Img(arrow.parent, round, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(17, 17), Image.Type.Sliced); var t = T(dot.transform, "W", fb, 12, TextAnchor.MiddleCenter, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(17, 17), false); t.fontStyle = FontStyle.Bold; jobBlips.Add(dot); } var b = jobBlips[n2++]; if (!b.gameObject.activeSelf) b.gameObject.SetActive(true); b.color = j.m.hired ? Jobs.COL : Color.Lerp(j.color, Color.white, .25f); b.rectTransform.anchoredPosition = q * 320;
            }
        for (int i = n2; i < jobBlips.Count; i++) if (jobBlips[i].gameObject.activeSelf) jobBlips[i].gameObject.SetActive(false);
    }
}
