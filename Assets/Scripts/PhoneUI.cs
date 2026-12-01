using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// One sheet of the phone's screen. Boxes, pictures, symbols and texts come from pools and are only touched when a page is drawn
// again, so a still screen costs nothing. Order: boxes, the selection, pictures, symbols, texts.
public class PhoneLayer
{
    public readonly RectTransform root; readonly RectTransform[] sub = new RectTransform[4]; readonly Image fill, ring; Rect now, goal; bool shown; int ringR = -1;
    readonly List<Image> boxes = new List<Image>(), icons = new List<Image>(); readonly List<RawImage> pics = new List<RawImage>(); readonly List<Text> texts = new List<Text>(); int nb, ni, np, nt;

    public PhoneLayer(string n, Transform parent)
    {
        root = PhoneUI.Rect(n, parent, 0, 0, PhoneUI.W, PhoneUI.H); sub[0] = PhoneUI.Rect("boxes", root, 0, 0, 0, 0); fill = PhoneUI.Rect("fill", root, 0, 0, 10, 10).gameObject.AddComponent<Image>(); fill.raycastTarget = false; fill.type = Image.Type.Sliced;
        for (int i = 1; i < 4; i++) sub[i] = PhoneUI.Rect(i == 1 ? "pics" : i == 2 ? "icons" : "texts", root, 0, 0, 0, 0); ring = PhoneUI.Rect("ring", root, 0, 0, 10, 10).gameObject.AddComponent<Image>(); ring.raycastTarget = false; ring.type = Image.Type.Sliced; fill.gameObject.SetActive(false); ring.gameObject.SetActive(false);
    }
    public void Begin() { nb = ni = np = nt = 0; }
    public void End() { Off(boxes, nb); Off(icons, ni); Off(pics, np); Off(texts, nt); }
    static void Off<T>(List<T> l, int n) where T : Component { for (int i = n; i < l.Count; i++) { if (!l[i].gameObject.activeSelf) break; l[i].gameObject.SetActive(false); } }
    T Next<T>(List<T> l, int i, int layer) where T : Graphic
    {
        if (i >= l.Count) { var g = PhoneUI.Rect(typeof(T).Name, sub[layer], 0, 0, 10, 10).gameObject.AddComponent<T>(); g.raycastTarget = false; l.Add(g); }
        var r = l[i]; if (!r.gameObject.activeSelf) r.gameObject.SetActive(true); if (r.rectTransform.localScale != Vector3.one) r.rectTransform.localScale = Vector3.one; return r;
    }
    public Image Box(float x, float y, float w, float h, Color c, float r = 0, Sprite s = null)
    {
        var im = Next(boxes, nb++, 0); Style(im, s ? s : r > 0 ? PhoneArt.Round : PhoneArt.White, r, c); PhoneUI.Place(im.rectTransform, x, y, w, h); return im;
    }
    // a box above the pictures
    public Image Over(float x, float y, float w, float h, Color c, float r = 0, Sprite s = null) { var im = Next(icons, ni++, 2); Style(im, s ? s : r > 0 ? PhoneArt.Round : PhoneArt.White, r, c); PhoneUI.Place(im.rectTransform, x, y, w, h); return im; }
    public Image Icon(Sprite s, float cx, float cy, float size, Color c) { var im = Next(icons, ni++, 2); Style(im, s, 0, c); PhoneUI.Place(im.rectTransform, cx - size / 2, cy - size / 2, size, size); return im; }
    static void Style(Image im, Sprite s, float r, Color c)
    {
        bool sl = r > 0; if (im.sprite != s) im.sprite = s; var t = sl ? Image.Type.Sliced : Image.Type.Simple; if (im.type != t) im.type = t; if (sl) { float m = PhoneArt.BORDER / r; if (im.pixelsPerUnitMultiplier != m) im.pixelsPerUnitMultiplier = m; } im.color = c;
    }
    // the middle of the picture, cut to the box
    public RawImage Pic(Texture t, float x, float y, float w, float h, float alpha = 1)
    {
        var im = Next(pics, np++, 1); im.texture = t; im.color = new Color(1, 1, 1, alpha); float a = t ? t.width / (float)t.height : 1, b = w / h; im.uvRect = a > b ? new Rect(.5f - b / a * .5f, 0, b / a, 1) : new Rect(0, .5f - a / b * .5f, 1, a / b); PhoneUI.Place(im.rectTransform, x, y, w, h); return im;
    }
    public Text Text(string s, float x, float y, float w, float h, int size, Color c, TextAnchor a, bool bold, bool wrap)
    {
        var t = Next(texts, nt++, 3); if (t.font != World.body) t.font = World.body; if (t.fontSize != size) t.fontSize = size; if (t.alignment != a) t.alignment = a; var st = bold ? FontStyle.Bold : FontStyle.Normal; if (t.fontStyle != st) t.fontStyle = st;
        var hz = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow; if (t.horizontalOverflow != hz) t.horizontalOverflow = hz; if (t.verticalOverflow != VerticalWrapMode.Overflow) t.verticalOverflow = VerticalWrapMode.Overflow; t.color = c; t.text = s ?? ""; PhoneUI.Place(t.rectTransform, x, y, w, h); return t;
    }
    // the selected thing: a soft fill and a thin outline that glide from place to place
    public void Select(bool on, Rect r, int rad, Color c, bool snap)
    {
        if (!on) { if (shown) { shown = false; fill.gameObject.SetActive(false); ring.gameObject.SetActive(false); } return; }
        if (!shown) { shown = true; snap = true; fill.gameObject.SetActive(true); ring.gameObject.SetActive(true); }
        rad = Mathf.Clamp(rad, 4, 40); if (rad != ringR) { ringR = rad; ring.sprite = PhoneArt.Ring(rad); fill.sprite = PhoneArt.Round; fill.pixelsPerUnitMultiplier = PhoneArt.BORDER / rad; }
        ring.color = c; fill.color = new Color(c.r, c.g, c.b, .15f); goal = r; if (snap) { now = r; Apply(); }
    }
    public void Glide(float dt)
    {
        if (!shown || now == goal) return; float k = 1 - Mathf.Exp(-dt * 26); now = new Rect(Mathf.Lerp(now.x, goal.x, k), Mathf.Lerp(now.y, goal.y, k), Mathf.Lerp(now.width, goal.width, k), Mathf.Lerp(now.height, goal.height, k));
        if (Mathf.Abs(now.x - goal.x) + Mathf.Abs(now.y - goal.y) + Mathf.Abs(now.width - goal.width) + Mathf.Abs(now.height - goal.height) < .3f) now = goal; Apply();
    }
    void Apply() { PhoneUI.Place(fill.rectTransform, now.x, now.y, now.width, now.height); PhoneUI.Place(ring.rectTransform, now.x, now.y, now.width, now.height); }
}

// A page of an app. Draw() says what is on it (top left is 0,0); everything that can be chosen is an Item.
public abstract class PhonePage
{
    public int sel; public string selKey; public float scroll, scrollTo, drawnAt; public bool fresh = true;
    public virtual float Top => 92; public virtual float Bottom => 0; public virtual Color Back => PhoneUI.BG; public virtual bool Wall => false; public virtual Color Accent => PhoneUI.BLUE;
    public abstract void Draw();
    public virtual void Tick(float dt) { }
    public virtual bool Side(int dir) => false;      // left / right when there is nothing to go to
    public virtual bool Digit(char c) => false;
    public virtual bool Erase() => false;            // backspace, before it goes back a page
    public virtual bool Paging(int dir) => false;    // page up / down
    public virtual void Enter() { }
    public virtual void Leave() { }
}

// The glass, the frame, the drawing calls the pages use, and moving the selection about.
public static class PhoneUI
{
    public const float W = 312, H = 664; public static readonly Color BG = Hex("0d0f15"), CARD = Hex("1a1d27"), CARD2 = Hex("252a37"), INK = Color.white, DIM = Hex("97a1b3"), FAINT = Hex("5d6678"), BLUE = Hex("4aa3ff"), GREEN = Hex("34d17a"), RED = Hex("ff4f5e"), GOLD = Hex("ffcf6b"), PINK = Hex("ff5c9a"), ORANGE = Hex("ff8f3f");
    public static RectTransform canvasRT, body, page; public static Canvas canvas; static CanvasGroup pageCG; static RectTransform view; static RawImage wall; static Image back; static PhoneLayer content, chrome, status, banner; static Text measure, hint; static Image hintBack; static int wallId = -1;
    public static PhoneLayer L; public static float contentH; public static float ViewH { get; private set; } public static int Draws;
    public struct Hot { public Rect r; public bool fix; public int rad; public Action act; public string key; }
    public static readonly List<Hot> hots = new List<Hot>(); static PhonePage cur; static bool dirty, fixedNow; static float slide; static int slideDir;
    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    public static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

    // ------------------------------------------------------------------ building
    public static RectTransform Rect(string n, Transform p, float x, float y, float w, float h)
    {
        var go = new GameObject(n, typeof(RectTransform)); var rt = (RectTransform)go.transform; rt.SetParent(p, false); rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1); Place(rt, x, y, w, h); return rt;
    }
    public static void Place(RectTransform rt, float x, float y, float w, float h) { var p = new Vector2(x, -y); var s = new Vector2(w, h); if (rt.anchoredPosition != p) rt.anchoredPosition = p; if (rt.sizeDelta != s) rt.sizeDelta = s; }
    static Image Plain(string n, Transform p, float x, float y, float w, float h, Color c, float r, Sprite s = null) { var im = Rect(n, p, x, y, w, h).gameObject.AddComponent<Image>(); im.raycastTarget = false; im.color = c; im.sprite = s ? s : r > 0 ? PhoneArt.Round : PhoneArt.White; if (r > 0) { im.type = Image.Type.Sliced; im.pixelsPerUnitMultiplier = PhoneArt.BORDER / r; } return im; }
    public static void Build()
    {
        PhoneArt.Init(); var go = new GameObject("Phone UI"); canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 12; var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f; canvasRT = (RectTransform)go.transform;
        body = Rect("body", canvasRT, 0, 0, W, H); body.anchorMin = body.anchorMax = new Vector2(1, 0); body.pivot = new Vector2(.5f, 0);
        Plain("shadow", body, -56, -46, W + 112, H + 122, new Color(0, 0, 0, .55f), 0, PhoneArt.Soft); metal.Clear(); metal.Add(Plain("buttons", body, -13, 128, 8, 38, Hex("3a3e48"), 3)); metal.Add(Plain("buttons", body, -13, 178, 8, 38, Hex("3a3e48"), 3)); metal.Add(Plain("buttons", body, W + 5, 150, 8, 66, Hex("3a3e48"), 3));
        metal.Add(Plain("metal", body, -11, -11, W + 22, H + 22, Hex("4b505c"), 51)); Gild(gilt); Plain("edge", body, -9.4f, -9.4f, W + 18.8f, H + 18.8f, Hex("191b21"), 49.5f); Plain("bezel", body, -8, -8, W + 16, H + 16, Hex("030406"), 48);
        var scr = Plain("screen", body, 0, 0, W, H, Color.black, 40); scr.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        wall = Rect("wallpaper", scr.transform, 0, 0, W, H).gameObject.AddComponent<RawImage>(); wall.raycastTarget = false; back = Plain("back", scr.transform, 0, 0, W, H, BG, 0);
        page = Rect("page", scr.transform, 0, 0, W, H); pageCG = page.gameObject.AddComponent<CanvasGroup>(); pageCG.interactable = pageCG.blocksRaycasts = false; view = Rect("view", page, 0, 92, W, H - 92); view.gameObject.AddComponent<RectMask2D>();
        content = new PhoneLayer("content", view); chrome = new PhoneLayer("chrome", page); status = new PhoneLayer("status", scr.transform); banner = new PhoneLayer("banner", scr.transform); Place(banner.root, 0, -110, W, H);
        Plain("shine", scr.transform, 0, 0, W, 150, new Color(1, 1, 1, .035f), 0, PhoneArt.Fade);
        hintBack = Plain("hint", canvasRT, 0, 0, 10, 24, new Color(0, 0, 0, .45f), 12); var hr = hintBack.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(1, 0); hr.pivot = new Vector2(.5f, 0); hint = Label(hr, 15); hint.rectTransform.anchorMin = Vector2.zero; hint.rectTransform.anchorMax = Vector2.one; hint.rectTransform.sizeDelta = Vector2.zero; hint.alignment = TextAnchor.MiddleCenter; hint.color = new Color(1, 1, 1, .85f);
        measure = Label(canvasRT, 14); body.gameObject.SetActive(false); hintBack.gameObject.SetActive(false); canvas.enabled = false; cur = null; hots.Clear(); wallId = -1; texH.Clear(); fits.Clear();
    }
    static readonly List<Image> metal = new List<Image>(); static bool gilt; public static void Gild(bool on) { gilt = on; foreach (var m in metal) if (m) m.color = on ? m.name == "metal" ? Hex("e2b24a") : Hex("b98a2c") : m.name == "metal" ? Hex("4b505c") : Hex("3a3e48"); }
    public static Text Label(Transform p, int size) { var t = Rect("text", p, 0, 0, 100, 20).gameObject.AddComponent<Text>(); t.font = World.body; t.fontSize = size; t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.color = Color.white; return t; }
    public static void Wallpaper(int i) { if (wallId == i) return; wallId = i; wall.texture = PhoneArt.Wallpaper(i); }
    public static void Hint(string s, float x, float y, float scale) { bool on = !string.IsNullOrEmpty(s); if (hintBack.gameObject.activeSelf != on) hintBack.gameObject.SetActive(on); if (!on) return; if (hint.text != s) { hint.text = s; hintBack.rectTransform.sizeDelta = new Vector2(Width(s, 15, false) + 28, 25); } hintBack.rectTransform.anchoredPosition = new Vector2(x, y); hintBack.rectTransform.localScale = Vector3.one * scale; }

    // ------------------------------------------------------------------ measuring text
    static readonly Dictionary<(string, int, int, bool), float> texH = new Dictionary<(string, int, int, bool), float>(); static readonly Dictionary<(string, int, int, bool), string> fits = new Dictionary<(string, int, int, bool), string>();
    static TextGenerationSettings Set(int size, bool bold, float w) { var s = measure.GetGenerationSettings(new Vector2(w, 0)); s.fontSize = size; s.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; s.horizontalOverflow = w > 0 ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow; s.verticalOverflow = VerticalWrapMode.Overflow; return s; }
    public static float Width(string s, int size, bool bold) => string.IsNullOrEmpty(s) ? 0 : measure.cachedTextGeneratorForLayout.GetPreferredWidth(s, Set(size, bold, 0)) / measure.pixelsPerUnit;
    public static float Tall(string s, int size, float w, bool bold = false)
    {
        if (string.IsNullOrEmpty(s)) return 0; var k = (s, size, (int)w, bold); if (texH.TryGetValue(k, out float h)) return h; if (texH.Count > 700) texH.Clear(); h = measure.cachedTextGeneratorForLayout.GetPreferredHeight(s, Set(size, bold, w)) / measure.pixelsPerUnit; texH[k] = h; return h;
    }
    public static string Fit(string s, int size, float w, bool bold = false)
    {
        if (string.IsNullOrEmpty(s)) return ""; if (s.IndexOf('\n') >= 0) s = s.Replace('\n', ' '); var k = (s, size, (int)w, bold); if (fits.TryGetValue(k, out var f)) return f; if (fits.Count > 700) fits.Clear();
        f = s; if (Width(s, size, bold) > w) { int lo = 0, hi = s.Length; while (lo < hi) { int m = (lo + hi + 1) / 2; if (Width(s.Substring(0, m) + "…", size, bold) <= w) lo = m; else hi = m - 1; } f = s.Substring(0, lo).TrimEnd() + "…"; }
        fits[k] = f; return f;
    }

    // ------------------------------------------------------------------ what pages draw with
    public static Image Box(float x, float y, float w, float h, Color c, float r = 0, Sprite s = null) => L.Box(x, y, w, h, c, r, s);
    public static Image Over(float x, float y, float w, float h, Color c, float r = 0, Sprite s = null) => L.Over(x, y, w, h, c, r, s);
    public static Image Ico(string n, float cx, float cy, float size, Color c) => L.Icon(PhoneArt.G(n), cx, cy, size, c);
    public static RawImage Pic(Texture t, float x, float y, float w, float h, float a = 1) => L.Pic(t, x, y, w, h, a);
    public static Text Txt(string s, float x, float y, float w, int size, Color c, bool bold = false, TextAnchor a = TextAnchor.UpperLeft) => L.Text(Fit(s, size, w, bold), x, y, w, size * 1.3f, size, c, a, bold, false);
    public static Text Mid(string s, float x, float y, float w, int size, Color c, bool bold = false) => Txt(s, x, y, w, size, c, bold, TextAnchor.UpperCenter);
    public static Text Right(string s, float xr, float y, float w, int size, Color c, bool bold = false) => Txt(s, xr - w, y, w, size, c, bold, TextAnchor.UpperRight);
    public static float Para(string s, float x, float y, float w, int size, Color c, bool bold = false, TextAnchor a = TextAnchor.UpperLeft) { float h = Tall(s, size, w, bold); L.Text(s, x, y, w, h + 2, size, c, a, bold, true); return h; }
    public static void Item(string key, float x, float y, float w, float h, int rad, Action act) => hots.Add(new Hot { key = key, r = new Rect(x, y, w, h), fix = fixedNow, rad = rad, act = act });
    public static void Fixed(bool on) { fixedNow = on; L = on ? chrome : content; }
    // only what is near the window needs to be drawn
    public static bool Near(float y, float h) => y + h > cur.drawnAt - 420 && y < cur.drawnAt + ViewH + 420;
    public static void Header(string title, string right = null, string icon = null)
    {
        Fixed(true); float x = 20; if (icon != null) { Ico(icon, 24, 66, 18, DIM); x = 40; } Txt(title, x, 50, right != null ? 190 : 260, 25, INK, true); if (right != null) Right(right, W - 18, 58, 120, 15, DIM); Fixed(false);
    }
    public static void Avatar(string name, Color c, float cx, float cy, float size, bool dead = false)
    {
        Box(cx - size / 2, cy - size / 2, size, size, dead ? FAINT : Color.Lerp(c, Color.black, .08f), size / 2); if (dead) { Ico("skull", cx, cy, size * .55f, A(Color.black, .55f)); return; }
        string ini = ""; foreach (var w in (name ?? "?").Split(' ')) if (w.Length > 0 && ini.Length < 2 && char.IsLetterOrDigit(w[0])) ini += char.ToUpperInvariant(w[0]); int fs = Mathf.RoundToInt(size * .40f); bool light = c.grayscale > .62f; L.Text(ini, cx - size / 2, cy - size / 2, size, size, fs, light ? new Color(0, 0, 0, .75f) : Color.white, TextAnchor.MiddleCenter, true, false);
    }
    public static void Badge(float cx, float cy, int n) { if (n <= 0) return; string s = n > 99 ? "99" : n.ToString(); float w = Mathf.Max(20, 12 + s.Length * 8); Over(cx - w / 2, cy - 10, w, 20, RED, 10); L.Text(s, cx - w / 2, cy - 10, w, 20, 13, Color.white, TextAnchor.MiddleCenter, true, false); }
    public static void Button(string key, string label, float x, float y, float w, float h, Color c, Action act, string icon = null, Color? ink = null)
    {
        Box(x, y, w, h, c, Mathf.Min(16, h / 2)); var tc = ink ?? Color.white; float tw = icon != null ? Mathf.Min(Width(label, 16, true), w - 46) : 0, x0 = x + w / 2 - (tw + 26) / 2; if (icon != null) Ico(icon, x0 + 9, y + h / 2, 18, tc);
        if (icon != null) L.Text(Fit(label, 16, w - 46, true), x0 + 26, y, w, h, 16, tc, TextAnchor.MiddleLeft, true, false); else L.Text(Fit(label, 16, w - 16, true), x, y, w, h, 16, tc, TextAnchor.MiddleCenter, true, false); Item(key, x, y, w, h, (int)Mathf.Min(16, h / 2), act);
    }
    // bar with the sections of an app at the bottom of the glass
    public const float TABS = 70; public static void Tabs(string prefix, (string icon, string label)[] t, int on, Color c, Action<int> go, int badge = -1, int count = 0)
    {
        Fixed(true); Box(0, H - TABS, W, TABS, Hex("12141c")); Box(0, H - TABS, W, 1, A(Color.white, .08f)); float w = W / t.Length;
        for (int i = 0; i < t.Length; i++) { int k = i; var col = i == on ? c : DIM; Ico(t[i].icon, w * (i + .5f), H - TABS + 24, 24, col); Mid(t[i].label, w * i, H - TABS + 41, w, 13, col, i == on); if (i == badge) Badge(w * (i + .5f) + 16, H - TABS + 14, count); Item(prefix + i, w * i + 12, H - TABS + 5, w - 24, 56, 14, () => go(k)); }
        Fixed(false);
    }
    public static void Empty(string icon, string a, string b) { Ico(icon, W / 2, 130, 56, FAINT); Mid(a, 20, 176, W - 40, 18, DIM, true); Para(b, 36, 206, W - 72, 15, FAINT, false, TextAnchor.UpperCenter); }
    public static string Clock(float h) { int hh = (int)h % 24, mm = (int)((h - Mathf.Floor(h)) * 60); return $"{(hh % 12 == 0 ? 12 : hh % 12)}:{mm:00} {(hh < 12 ? "AM" : "PM")}"; }
    public static string Ago(float hour) { float d = Game.I ? Mathf.Repeat(Game.I.timeOfDay - hour, 24) : 0; if (d > 23.9f) d = 0; return d < 1 / 30f ? "now" : d < 1 ? $"{Mathf.Max(1, (int)(d * 60))}m" : $"{(int)d}h"; }

    // ------------------------------------------------------------------ pages
    public static void Dirty() { dirty = true; }
    public static void Show(PhonePage p, int dir) { if (cur != null && cur != p) cur.Leave(); bool same = cur == p; cur = p; dirty = true; if (!same && p != null) { p.Enter(); slide = 1; slideDir = dir; page.anchoredPosition = new Vector2(dir * 46, 0); pageCG.alpha = 0; } }
    public static PhonePage Current => cur;
    static float MaxScroll => Mathf.Max(0, contentH - ViewH);
    static void DrawPage()
    {
        dirty = false; Draws++; var p = cur; if (p == null) return; bool wallOn = p.Wall; if (back.gameObject.activeSelf == wallOn) back.gameObject.SetActive(!wallOn); if (!wallOn) back.color = p.Back;
        ViewH = H - p.Top - p.Bottom; Place(view, 0, p.Top, W, ViewH); p.drawnAt = p.scroll; hots.Clear(); contentH = 0; content.Begin(); chrome.Begin(); Fixed(false); try { p.Draw(); } catch (Exception x) { Debug.LogException(x); } Fixed(false); content.End(); chrome.End();
        // keep the same thing selected
        if (p.selKey != null) { int f = hots.FindIndex(x => x.key == p.selKey); if (f >= 0) p.sel = f; }
        p.sel = Mathf.Clamp(p.sel, 0, Mathf.Max(0, hots.Count - 1)); if (hots.Count > 0) p.selKey = hots[p.sel].key; p.scrollTo = Mathf.Clamp(p.scrollTo, 0, MaxScroll); if (p.fresh) { p.fresh = false; Reveal(); p.scroll = p.scrollTo; ScrollNow(); if (Mathf.Abs(p.scroll - p.drawnAt) > 200) { DrawPage(); return; } Mark(true); } else Mark(false);
    }
    static void ScrollNow() { var v = new Vector2(0, cur.scroll); if (content.root.anchoredPosition != v) content.root.anchoredPosition = v; }
    static void Mark(bool snap)
    {
        bool any = hots.Count > 0; var h = any ? hots[cur.sel] : default; var c = cur.Accent; content.Select(any && !h.fix, h.r, h.rad, c, snap); chrome.Select(any && h.fix, h.r, h.rad, c, snap);
    }
    public static void Pick(string key) { if (cur == null) return; cur.selKey = key; int f = hots.FindIndex(x => x.key == key); if (f >= 0) { cur.sel = f; Reveal(); Mark(false); } }
    public static bool Press(string key) { if (dirty) DrawPage(); int f = hots.FindIndex(x => x.key == key); if (f < 0) return false; cur.sel = f; cur.selKey = key; Activate(); return true; }
    public static void Activate() { if (dirty) DrawPage(); if (cur == null || hots.Count == 0) return; var h = hots[Mathf.Clamp(cur.sel, 0, hots.Count - 1)]; try { h.act?.Invoke(); } catch (Exception x) { Debug.LogException(x); } dirty = true; }
    static Rect OnGlass(Hot h) => h.fix ? h.r : new Rect(h.r.x, h.r.y + cur.Top - cur.scrollTo, h.r.width, h.r.height);
    static void Reveal()
    {
        if (cur == null || hots.Count == 0) return; var h = hots[cur.sel]; if (h.fix) return; float t = h.r.yMin - 14, b = h.r.yMax + 14; if (h.r.height > ViewH - 20) { cur.scrollTo = Mathf.Clamp(t, 0, MaxScroll); return; }
        bool first = true; foreach (var o in hots) if (!o.fix && o.r.yMin < h.r.yMin - 4) { first = false; break; } if (first) t = Mathf.Min(t, h.r.yMin - ViewH * .4f); if (t < cur.scrollTo) cur.scrollTo = Mathf.Max(0, t); if (b > cur.scrollTo + ViewH) cur.scrollTo = Mathf.Min(MaxScroll, b - ViewH); cur.scrollTo = Mathf.Clamp(cur.scrollTo, 0, MaxScroll);
    }
    // to the nearest item that way; long items and long texts scroll first
    public static bool Move(int dx, int dy)
    {
        if (cur == null) return false; if (dirty) DrawPage(); if (hots.Count == 0) { if (dy != 0) ScrollBy(dy * 110); else if (dx != 0) return cur.Side(dx); return true; }
        var me = hots[cur.sel]; var a = OnGlass(me);
        if (dy != 0 && !me.fix) { float lo = cur.scrollTo, hi = cur.scrollTo + ViewH; if (dy > 0 && me.r.yMax > hi + 6) { ScrollBy(Mathf.Min(me.r.yMax - hi + 14, ViewH * .6f)); return true; } if (dy < 0 && me.r.yMin < lo - 6) { ScrollBy(-Mathf.Min(lo - me.r.yMin + 14, ViewH * .6f)); return true; } }
        int best = -1; float bc = 1e9f;
        for (int pass = 0; pass < 2 && best < 0; pass++)
            for (int i = 0; i < hots.Count; i++)
            {
                if (i == cur.sel || (hots[i].fix != me.fix) != (pass == 1)) continue; var b = OnGlass(hots[i]); float gap, side;
                if (dy != 0) { gap = dy > 0 ? b.yMin - a.yMax : a.yMin - b.yMax; side = Mathf.Max(0, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax)) + Mathf.Abs(b.center.x - a.center.x) * .15f; if (pass == 1 && hots[i].fix && gap < -6) { if ((b.center.y > H * .5f) != dy > 0) continue; gap = 0; } if (pass == 1 && !hots[i].fix && (b.yMax < cur.Top || b.yMin > H - cur.Bottom)) side += 300; }
                else { gap = dx > 0 ? b.xMin - a.xMax : a.xMin - b.xMax; side = Mathf.Max(0, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax)) * 3 + Mathf.Abs(b.center.y - a.center.y) * .3f; if (pass == 1 || Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax) > 4) continue; }
                if (gap < -6) continue; float cost = gap + side * 2; if (cost < bc) { bc = cost; best = i; }
            }
        if (best >= 0) { cur.sel = best; cur.selKey = hots[best].key; Reveal(); Mark(false); Phone.Tap(); return true; }
        if (dy > 0 && cur.scrollTo < MaxScroll - 1) { ScrollBy(120); return true; } if (dy < 0 && cur.scrollTo > 1) { ScrollBy(-120); return true; }
        return dx != 0 && cur.Side(dx);
    }
    public static void ScrollBy(float d) { if (cur != null) cur.scrollTo = Mathf.Clamp(cur.scrollTo + d, 0, MaxScroll); }
    public static void ScrollEnd() { if (cur == null) return; if (dirty) DrawPage(); cur.scrollTo = MaxScroll; }

    // every frame while the phone is out
    public static void Tick(float dt)
    {
        if (cur == null) return; if (dirty) DrawPage(); cur.Tick(dt); if (cur == null) return;
        if (cur.scroll != cur.scrollTo) { cur.scroll = Mathf.Abs(cur.scroll - cur.scrollTo) < .4f ? cur.scrollTo : Mathf.Lerp(cur.scroll, cur.scrollTo, 1 - Mathf.Exp(-dt * 16)); ScrollNow(); if (Mathf.Abs(cur.scroll - cur.drawnAt) > 300) DrawPage(); } else ScrollNow();
        if (slide > 0) { slide = Mathf.MoveTowards(slide, 0, dt * 5.5f); float e = slide * slide; page.anchoredPosition = new Vector2(slideDir * 46 * e, 0); pageCG.alpha = 1 - e; }
        content.Glide(dt); chrome.Glide(dt); Status(dt); Banner(dt);
    }

    // ------------------------------------------------------------------ status bar and notifications
    static float statusT; static string statusKey; public static void StatusSoon() { statusT = 0; statusKey = null; }
    static void Status(float dt)
    {
        statusT -= dt; if (statusT > 0) return; statusT = .4f; var G = Game.I; int bars = Phone.Signal, bat = Mathf.RoundToInt(Phone.battery); string t = Clock(G.timeOfDay).Replace(" AM", "").Replace(" PM", ""); bool wide = cur != null && cur.Wall; string key = t + bars + "/" + bat + Phone.silent + (Phone.charging ? "c" : "") + Contacts.Unread; if (key == statusKey) return; statusKey = key;
        status.Begin(); var o = L; L = status; Box(W / 2 - 7.5f, 12, 15, 15, Color.black, 7.5f); Box(W / 2 - 3, 16.5f, 6, 6, Hex("1a2c4c"), 3); L.Text(t, 24, 8, 80, 24, 15, INK, TextAnchor.MiddleLeft, true, false);
        float x = W - 92; if (Phone.silent) Ico("mute", x - 12, 20, 14, A(INK, .8f)); for (int i = 0; i < 4; i++) { float h = 4 + i * 2.6f; Box(x + i * 5.2f, 26 - h, 3.6f, h, i < bars ? INK : A(INK, .28f), 1.4f); }
        Txt("6G", x + 22, 12, 24, 12, A(INK, .85f), true); Box(W - 46, 14.5f, 24, 12, A(INK, .42f), 4); Box(W - 44.6f, 15.9f, 21.2f, 9.2f, Hex("0b0d12"), 3); Box(W - 43.8f, 16.7f, Mathf.Max(3, 19.6f * bat / 100f), 7.6f, Phone.charging ? GREEN : bat <= 20 ? RED : INK, 2.4f); Box(W - 21, 18, 2, 5, A(INK, .42f)); if (Phone.charging) Ico("bolt", W - 34, 20.5f, 11, Color.black);
        status.End(); L = o;
    }
    class Note { public string title, text, icon; public Color c; public float t; } static readonly Queue<Note> notes = new Queue<Note>(); static Note showing; static float bannerY = -110;
    public static void Pop(string title, string text, Color c, string icon = null) { if (notes.Count < 4) notes.Enqueue(new Note { title = title, text = text, c = c, icon = icon, t = 3.6f }); }
    // the answer to what was just pressed: instead of whatever is still showing or waiting
    public static void Answer(string title, string text, Color c, string icon = null) { notes.Clear(); if (showing != null) { showing = null; banner.Begin(); banner.End(); } notes.Enqueue(new Note { title = title, text = text, c = c, icon = icon, t = 2.6f }); }
    public static void ClearNotes() { notes.Clear(); showing = null; bannerY = -110; if (banner != null) { PhoneUI.Place(banner.root, 0, bannerY, W, H); banner.Begin(); banner.End(); } }
    static void Banner(float dt)
    {
        if (showing == null && notes.Count > 0)
        {
            showing = notes.Dequeue(); banner.Begin(); var o = L; L = banner; float h = Mathf.Min(Tall(showing.text, 14, 218), 36); Box(8, 8, W - 16, 48 + h, new Color(.11f, .12f, .16f, .985f), 22); Box(20, 22, 36, 36, showing.c, 18); if (showing.icon != null) Ico(showing.icon, 38, 40, 20, showing.c.grayscale > .62f ? new Color(0, 0, 0, .8f) : Color.white); else L.Text(showing.title.Length > 0 ? showing.title.Substring(0, 1).ToUpperInvariant() : "", 20, 22, 36, 36, 18, showing.c.grayscale > .62f ? new Color(0, 0, 0, .8f) : Color.white, TextAnchor.MiddleCenter, true, false);
            Txt(showing.title, 66, 18, 218, 15, INK, true); string body2 = showing.text; if (Tall(body2, 14, 218) > 37) { int n = body2.Length; while (n > 8 && Tall(body2.Substring(0, n) + "…", 14, 218) > 37) n -= 6; body2 = body2.Substring(0, n).TrimEnd() + "…"; } Para(body2, 66, 37, 218, 14, A(INK, .85f)); banner.End(); L = o;
        }
        float goal = -110; if (showing != null) { showing.t -= dt; goal = showing.t > .3f ? 0 : -110; if (showing.t <= 0) { showing = null; banner.Begin(); banner.End(); } }
        if (bannerY != goal) { bannerY = Mathf.Abs(bannerY - goal) < .5f ? goal : Mathf.Lerp(bannerY, goal, 1 - Mathf.Exp(-dt * 14)); Place(banner.root, 0, bannerY, W, H); }
    }
}
