using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class Hud : MonoBehaviour
{
    Font fd, fb; Sprite round, circle, star;
    Text money, clock, toast, prompt, big, loc, locSub, spd, gearT, help, titleHint, menuTitle, menuDesc, menuFooter, wantedHint;
    Image[] stars = new Image[6]; GameObject airPanel; Text airPsi, airUse; Image airFill; readonly Image[] wantBtn = new Image[7]; Image healthFill, rpmFill, menuSel, promptBack, bigBack;
    RectTransform arrow, north; RawImage mapImg; readonly List<Image> storeBlips = new List<Image>(); float locT;
    GameObject speedo, title, pausePanel, menuPanel, gameRoot;
    readonly List<Text> menuRows = new List<Text>(); readonly List<Image> dyn = new List<Image>();
    float toastT, bigT, zoom = 1.6f;
    // combat
    RectTransform cross; readonly Image[] ticks = new Image[4], marks = new Image[4]; Image dot, hurt, armorFill, armorBack, hurtArc, cannonFill; Text wName, wAmmo; float markT, starPop; Color markC; bool markKill;
    readonly Image[] gfxBtn = new Image[4]; readonly Text[] gfxTxt = new Text[4]; Text gfxDesc;
    static readonly Color GOLD = new Color(1f, .82f, .48f), PINK = new Color(1f, .25f, .56f), GREEN = new Color(.45f, 1f, .6f);

    public static Hud Create(Font display, Font body)
    {
        var go = new GameObject("HUD"); var h = go.AddComponent<Hud>(); h.fd = display; h.fb = body; h.Build(); return h;
    }

    RectTransform RT(string n, Transform p, Vector2 amin, Vector2 amax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(n, typeof(RectTransform)); go.transform.SetParent(p, false); var rt = (RectTransform)go.transform;
        rt.anchorMin = amin; rt.anchorMax = amax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
    }
    Text T(Transform p, string s, Font f, int size, TextAnchor a, Color c, Vector2 anchor, Vector2 pos, Vector2 sz, bool shadow = true)
    {
        var rt = RT("txt", p, anchor, anchor, anchor, pos, sz); var t = rt.gameObject.AddComponent<Text>();
        t.font = f; t.fontSize = size; t.alignment = a; t.color = c; t.text = s; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        if (shadow) { var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, .85f); sh.effectDistance = new Vector2(2, -3); }
        return t;
    }
    Image Img(Transform p, Sprite sp, Color c, Vector2 anchor, Vector2 pos, Vector2 sz, Image.Type type = Image.Type.Simple)
    {
        var rt = RT("img", p, anchor, anchor, anchor, pos, sz); var i = rt.gameObject.AddComponent<Image>(); i.sprite = sp; i.color = c; i.type = type; i.raycastTarget = false; return i;
    }

    void Build()
    {
        round = Mats.RoundSprite(64, 18); circle = Mats.RoundSprite(64, 0, true); star = Mats.StarSprite();
        var cv = gameObject.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 10;
        var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
        var root = RT("game", transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero); gameRoot = root.gameObject;
        // top right: clock, money, wanted
        clock = T(root, "18:00", fd, 30, TextAnchor.UpperRight, new Color(1, 1, 1, .9f), new Vector2(1, 1), new Vector2(-40, -26), new Vector2(300, 40));
        money = T(root, "$0", fd, 64, TextAnchor.UpperRight, GREEN, new Vector2(1, 1), new Vector2(-40, -62), new Vector2(520, 80));
        for (int i = 0; i < 6; i++) stars[i] = Img(root, star, new Color(1, 1, 1, .2f), new Vector2(1, 1), new Vector2(-40 - (5 - i) * 50, -150), new Vector2(44, 44));
        wName = T(root, "", fd, 30, TextAnchor.UpperRight, new Color(1, 1, 1, .92f), new Vector2(1, 1), new Vector2(-40, -236), new Vector2(500, 36));
        wAmmo = T(root, "", fd, 38, TextAnchor.UpperRight, GOLD, new Vector2(1, 1), new Vector2(-40, -270), new Vector2(500, 44));
        hurt = Img(root, null, new Color(.55f, 0, 0, 0), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero); hurt.rectTransform.anchorMin = Vector2.zero; hurt.rectTransform.anchorMax = Vector2.one; hurt.rectTransform.sizeDelta = new Vector2(60, 60); hurt.sprite = Mats.VignetteSprite();
        hurtArc = Img(root, Mats.ArcSprite(), new Color(1, .1f, .08f, 0), new Vector2(.5f, .5f), Vector2.zero, new Vector2(420, 420));
        cross = RT("crosshair", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(10, 10));
        for (int i = 0; i < 4; i++)
        {
            ticks[i] = Img(cross, null, Color.white, new Vector2(.5f, .5f), Vector2.zero, i < 2 ? new Vector2(13, 2.4f) : new Vector2(2.4f, 13)); var o = ticks[i].gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, .55f); o.effectDistance = new Vector2(1, -1);
            marks[i] = Img(cross, null, new Color(1, 1, 1, 0), new Vector2(.5f, .5f), new Vector2(i % 2 == 0 ? -13 : 13, i < 2 ? 13 : -13), new Vector2(17, 2.8f)); marks[i].rectTransform.localRotation = Quaternion.Euler(0, 0, i == 0 || i == 3 ? -45 : 45);
        }
        dot = Img(cross, circle, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(4, 4));
        wantedHint = T(root, "", fb, 20, TextAnchor.UpperRight, new Color(1, .85f, .85f), new Vector2(1, 1), new Vector2(-40, -200), new Vector2(500, 30));
        // minimap
        var frame = Img(root, round, new Color(0, 0, 0, .85f), new Vector2(0, 0), new Vector2(40, 70), new Vector2(320, 320), Image.Type.Sliced);
        frame.rectTransform.pivot = Vector2.zero; frame.rectTransform.anchoredPosition = new Vector2(40, 70);
        frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        var mrt = RT("map", frame.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        mapImg = mrt.gameObject.AddComponent<RawImage>(); mapImg.texture = Game.I.mapTex; mapImg.raycastTarget = false;
        foreach (var s in World.stores)
        {
            Color c = s.kind == StoreKind.Mart ? GREEN : s.kind == StoreKind.Clothes ? PINK : s.kind == StoreKind.Dealer ? new Color(.3f, .9f, 1f) : s.kind == StoreKind.Paint ? new Color(1f, .6f, .2f) : s.kind == StoreKind.Guns ? new Color(1f, .35f, .3f) : GOLD;
            string l = s.kind == StoreKind.Mart ? "M" : s.kind == StoreKind.Clothes ? "C" : s.kind == StoreKind.Dealer ? "D" : s.kind == StoreKind.Paint ? "P" : s.kind == StoreKind.Guns ? "G" : "$";
            var b = Img(frame.transform, circle, c, new Vector2(.5f, .5f), Vector2.zero, new Vector2(16, 16));
            var t = T(b.transform, l, fb, 11, TextAnchor.MiddleCenter, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(16, 16), false); t.fontStyle = FontStyle.Bold;
            storeBlips.Add(b);
        }
        var arrowImg = Img(frame.transform, Mats.ArrowSprite(), Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(30, 30));
        var ash = arrowImg.gameObject.AddComponent<Shadow>(); ash.effectColor = new Color(0, 0, 0, .9f); ash.effectDistance = new Vector2(1.5f, -1.5f);
        arrow = arrowImg.rectTransform;
        north = T(frame.transform, "N", fd, 22, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, 138), new Vector2(30, 30)).rectTransform;
        var hb = Img(root, round, new Color(0, 0, 0, .7f), new Vector2(0, 0), new Vector2(40, 46), new Vector2(320, 14), Image.Type.Sliced); hb.rectTransform.pivot = Vector2.zero; hb.rectTransform.anchoredPosition = new Vector2(40, 46);
        healthFill = Img(hb.transform, round, new Color(.35f, .9f, .45f), new Vector2(0, .5f), new Vector2(2, 0), new Vector2(316, 10), Image.Type.Sliced); healthFill.rectTransform.pivot = new Vector2(0, .5f);
        armorBack = Img(root, round, new Color(0, 0, 0, .7f), new Vector2(0, 0), new Vector2(40, 28), new Vector2(320, 12), Image.Type.Sliced); armorBack.rectTransform.pivot = Vector2.zero; armorBack.rectTransform.anchoredPosition = new Vector2(40, 28);
        armorFill = Img(armorBack.transform, round, new Color(.35f, .62f, 1f), new Vector2(0, .5f), new Vector2(2, 0), new Vector2(316, 8), Image.Type.Sliced); armorFill.rectTransform.pivot = new Vector2(0, .5f);
        loc = T(root, "", fd, 30, TextAnchor.LowerLeft, Color.white, new Vector2(0, 0), new Vector2(380, 92), new Vector2(700, 40));
        locSub = T(root, "", fb, 18, TextAnchor.LowerLeft, new Color(1, 1, 1, .75f), new Vector2(0, 0), new Vector2(380, 66), new Vector2(700, 30));
        // speedometer
        speedo = RT("speedo", root, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-44, 40), new Vector2(360, 170)).gameObject;
        spd = T(speedo.transform, "0", fd, 108, TextAnchor.LowerRight, Color.white, new Vector2(1, 0), new Vector2(0, 46), new Vector2(360, 120));
        T(speedo.transform, "KM/H", fb, 20, TextAnchor.LowerRight, new Color(1, 1, 1, .7f), new Vector2(1, 0), new Vector2(0, 28), new Vector2(200, 26));
        gearT = T(speedo.transform, "1", fd, 30, TextAnchor.LowerLeft, GOLD, new Vector2(1, 0), new Vector2(-300, 54), new Vector2(60, 40));
        var rb = Img(speedo.transform, round, new Color(1, 1, 1, .15f), new Vector2(1, 0), new Vector2(0, 8), new Vector2(260, 10), Image.Type.Sliced); rb.rectTransform.pivot = new Vector2(1, 0);
        rpmFill = Img(rb.transform, round, PINK, new Vector2(0, .5f), Vector2.zero, new Vector2(0, 10), Image.Type.Sliced); rpmFill.rectTransform.pivot = new Vector2(0, .5f);
        speedo.SetActive(false);
        // air tank of the roadster
        airPanel = RT("air", root, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-44, 224), new Vector2(430, 96)).gameObject; T(airPanel.transform, "AIR TANK", fb, 18, TextAnchor.LowerRight, new Color(.75f, .9f, 1f, .85f), new Vector2(1, 0), new Vector2(0, 66), new Vector2(300, 24)); airPsi = T(airPanel.transform, "", fd, 40, TextAnchor.LowerRight, Color.white, new Vector2(1, 0), new Vector2(0, 18), new Vector2(430, 48)); airUse = T(airPanel.transform, "", fb, 18, TextAnchor.LowerLeft, new Color(.6f, .9f, 1f), new Vector2(1, 0), new Vector2(-260, 66), new Vector2(170, 24));
        var ab = Img(airPanel.transform, round, new Color(1, 1, 1, .15f), new Vector2(1, 0), new Vector2(0, 4), new Vector2(380, 10), Image.Type.Sliced); ab.rectTransform.pivot = new Vector2(1, 0); airFill = Img(ab.transform, round, new Color(.55f, .88f, 1f), new Vector2(0, .5f), Vector2.zero, new Vector2(380, 10), Image.Type.Sliced); airFill.rectTransform.pivot = new Vector2(0, .5f); airPanel.SetActive(false);
        // messages
        toast = T(root, "", fd, 44, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, 1), new Vector2(0, -230), new Vector2(1400, 60));
        promptBack = Img(root, round, new Color(0, 0, 0, .62f), new Vector2(.5f, 0), new Vector2(0, 180), new Vector2(560, 54), Image.Type.Sliced);
        prompt = T(promptBack.transform, "", fb, 24, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(540, 50), false); promptBack.gameObject.SetActive(false);
        bigBack = Img(root, null, new Color(0, 0, 0, .45f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(4000, 300)); bigBack.gameObject.SetActive(false);
        big = T(root, "", fd, 170, TextAnchor.MiddleCenter, new Color(1, .3f, .35f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(1600, 220));
        help = T(root, "WASD move · Shift sprint · Ctrl crouch · Space jump / handbrake · F vehicle · E shop / rob · <b>P phone</b> · <b>M map</b> · <b>Y talk</b> · Z strange things · C camera · T time · Tab hide · Esc pause\nRight mouse aim · Left mouse fire · R reload · 1-8 or wheel weapons · G grenade", fb, 18, TextAnchor.UpperLeft, new Color(1, 1, 1, .8f), new Vector2(0, 1), new Vector2(36, -26), new Vector2(1300, 56));
        // store menu
        var mp = Img(root, round, new Color(.04f, .04f, .06f, .92f), new Vector2(1, .5f), new Vector2(-60, 40), new Vector2(620, 700), Image.Type.Sliced); mp.rectTransform.pivot = new Vector2(1, .5f);
        menuPanel = mp.gameObject;
        menuTitle = T(mp.transform, "", fd, 46, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(36, -26), new Vector2(560, 60));
        menuSel = Img(mp.transform, round, new Color(1, 1, 1, .14f), new Vector2(0, 1), new Vector2(20, -120), new Vector2(580, 44), Image.Type.Sliced); menuSel.rectTransform.pivot = new Vector2(0, 1);
        for (int i = 0; i < 10; i++) menuRows.Add(T(mp.transform, "", fb, 25, TextAnchor.MiddleLeft, Color.white, new Vector2(0, 1), new Vector2(40, -142 - i * 46), new Vector2(540, 40), false));
        menuDesc = T(mp.transform, "", fb, 20, TextAnchor.UpperLeft, new Color(1, 1, 1, .78f), new Vector2(0, 0), new Vector2(36, 110), new Vector2(548, 60), false);
        menuDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        menuFooter = T(mp.transform, "", fb, 19, TextAnchor.LowerLeft, new Color(1, 1, 1, .6f), new Vector2(0, 0), new Vector2(36, 24), new Vector2(560, 60), false);
        menuPanel.SetActive(false);
        // pause
        var pp = Img(transform, null, new Color(0, 0, 0, .6f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(5000, 5000)); pausePanel = pp.gameObject;
        T(pp.transform, "PAUSED", fd, 120, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, 60), new Vector2(1200, 160));
        T(pp.transform, "Esc  resume      Q  quit to desktop", fb, 28, TextAnchor.MiddleCenter, new Color(1, 1, 1, .8f), new Vector2(.5f, .5f), new Vector2(0, -40), new Vector2(1200, 50));
        // settings: graphics quality
        T(pp.transform, "SETTINGS  ·  GRAPHICS QUALITY", fd, 34, TextAnchor.MiddleCenter, GOLD, new Vector2(.5f, .5f), new Vector2(0, -140), new Vector2(1200, 50));
        for (int i = 0; i < 4; i++)
        {
            gfxBtn[i] = Img(pp.transform, round, new Color(1, 1, 1, .15f), new Vector2(.5f, .5f), new Vector2(-345 + i * 230, -215), new Vector2(210, 70), Image.Type.Sliced);
            gfxTxt[i] = T(gfxBtn[i].transform, Gfx.NAMES[i], fd, 32, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(210, 70), false);
        }
        gfxDesc = T(pp.transform, "", fb, 22, TextAnchor.MiddleCenter, new Color(1, 1, 1, .85f), new Vector2(.5f, .5f), new Vector2(0, -285), new Vector2(1400, 34));
        T(pp.transform, "Click a level or press 1 - 4 (Left / Right also work)", fb, 18, TextAnchor.MiddleCenter, new Color(1, 1, 1, .55f), new Vector2(.5f, .5f), new Vector2(0, -322), new Vector2(1200, 30));
        T(pp.transform, "Map data © OpenStreetMap contributors", fb, 18, TextAnchor.MiddleCenter, new Color(1, 1, 1, .45f), new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(1200, 30));
        T(pp.transform, "WANTED LEVEL  ·  TRY IT", fd, 30, TextAnchor.MiddleCenter, GOLD, new Vector2(.5f, .5f), new Vector2(0, -376), new Vector2(1200, 44));
        for (int i = 0; i < 7; i++) { wantBtn[i] = Img(pp.transform, round, i == 6 ? new Color(.25f, .8f, .45f, .55f) : new Color(1, 1, 1, .15f), new Vector2(.5f, .5f), new Vector2(-330 + i * 110, -434), new Vector2(98, 56), Image.Type.Sliced); T(wantBtn[i].transform, i == 0 ? "NONE" : i == 6 ? "6 ★" : i + " ★", fd, i == 0 ? 22 : 28, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(98, 56), false); }
        RefreshGfx();
        pausePanel.SetActive(false);
        // title
        var tp = Img(transform, null, new Color(.02f, .01f, .05f, .55f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(5000, 5000)); title = tp.gameObject;
        var t1 = T(tp.transform, "VEGAS", fd, 260, TextAnchor.MiddleCenter, GOLD, new Vector2(.5f, .5f), new Vector2(0, 170), new Vector2(1600, 300));
        var o1 = t1.gameObject.AddComponent<Outline>(); o1.effectColor = new Color(1, .3f, .55f, .55f); o1.effectDistance = new Vector2(5, -5);
        T(tp.transform, "N  I  G  H  T  S", fd, 90, TextAnchor.MiddleCenter, PINK, new Vector2(.5f, .5f), new Vector2(0, 10), new Vector2(1600, 120));
        T(tp.transform, "NEON · DESERT · SIRENS", fb, 24, TextAnchor.MiddleCenter, new Color(1, 1, 1, .8f), new Vector2(.5f, .5f), new Vector2(0, -70), new Vector2(1200, 40));
        titleHint = T(tp.transform, "PRESS ENTER OR CLICK TO PLAY", fd, 40, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, -160), new Vector2(1200, 60));
        T(tp.transform, "Real Las Vegas street & building data © OpenStreetMap contributors (ODbL)", fb, 18, TextAnchor.MiddleCenter, new Color(1, 1, 1, .55f), new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(1400, 30));
        T(tp.transform, "WASD walk / drive    ·    Mouse look    ·    Shift sprint    ·    Space jump / handbrake\nRight mouse aim    ·    Left mouse fire / punch    ·    R reload    ·    1 - 7 or wheel: weapons    ·    G grenade\nF enter / exit vehicle    ·    E shops & casinos    ·    H horn    ·    M map    ·    C camera    ·    T fast-forward time    ·    Esc settings", fb, 22, TextAnchor.MiddleCenter, new Color(1, 1, 1, .75f), new Vector2(.5f, .5f), new Vector2(0, -272), new Vector2(1600, 110));
        BuildMap(); BuildTalk(); BuildMenu(); BuildStory();
    }

    public void ShowTitle(bool on) { title.SetActive(false); gameRoot.SetActive(!on); }
    public void ShowPause(bool on) { pausePanel.SetActive(on); if (on) RefreshGfx(); }
    public void RefreshGfx()
    {
        for (int i = 0; i < 4; i++)
        {
            bool sel = i == Gfx.Q;
            gfxBtn[i].color = sel ? GOLD : new Color(1, 1, 1, .15f); gfxTxt[i].color = sel ? new Color(.08f, .05f, .02f) : Color.white;
        }
        gfxDesc.text = Gfx.DESC[Gfx.Q];
    }
    public int GfxButtonAt(Vector2 screen)
    {
        for (int i = 0; i < 4; i++) if (RectTransformUtility.RectangleContainsScreenPoint(gfxBtn[i].rectTransform, screen, null)) return i;
        return -1;
    }
    public int WantedButtonAt(Vector2 screen) { for (int i = 0; i < 7; i++) if (RectTransformUtility.RectangleContainsScreenPoint(wantBtn[i].rectTransform, screen, null)) return i; return -1; }
    public void StarPop() { starPop = 1; }
    public void HitMark(bool kill, bool car = false) { if (markKill && markT > .1f && !kill) return; markT = kill ? .32f : .16f; markKill = kill; markC = kill ? new Color(1, .18f, .12f) : car ? new Color(1, .85f, .5f) : Color.white; }
    public void ToggleHelp() { help.gameObject.SetActive(!help.gameObject.activeSelf); }
    public void Toast(string s, Color? c = null) { toast.text = s; toast.color = c ?? Color.white; toastT = 2.8f; }
    public void Big(string s, Color c, float t) { big.text = s; big.color = c; bigT = t; bigBack.gameObject.SetActive(true); }
    string lastPrompt;
    public void Prompt(string s)
    {
        if (s == lastPrompt) return; lastPrompt = s;
        if (string.IsNullOrEmpty(s)) { promptBack.gameObject.SetActive(false); return; }
        promptBack.gameObject.SetActive(true); prompt.text = s; prompt.supportRichText = true;
    }
    public void ShowMenu(string titleS, Color accent, List<string> rows, int sel, string desc, string footer)
    {
        menuPanel.SetActive(true); menuTitle.text = titleS; menuTitle.color = accent;
        int start = Mathf.Clamp(sel - 7, 0, Mathf.Max(0, rows.Count - 10));
        for (int i = 0; i < menuRows.Count; i++)
        {
            int idx = start + i; menuRows[i].text = idx < rows.Count ? rows[idx] : "";
            menuRows[i].color = idx == sel ? Color.white : new Color(1, 1, 1, .7f);
            if (idx == sel) menuSel.rectTransform.anchoredPosition = new Vector2(20, -120 - i * 46);
        }
        menuDesc.text = desc; menuFooter.text = footer;
    }
    public void HideMenu() { menuPanel.SetActive(false); }

    public void Tick(Game G)
    {
        float dt = Time.unscaledDeltaTime; if (!G.paused) TalkTick(dt); StoryTick(); if (MapOpen) { MapTick(G); return; }
        if (title.activeSelf) titleHint.color = new Color(1, 1, 1, .55f + .45f * Mathf.Sin(Time.unscaledTime * 3));
        if (toastT > 0) { toastT -= dt; var c = toast.color; c.a = Mathf.Clamp01(toastT * 2); toast.color = c; }
        if (bigT > 0) { bigT -= dt; if (bigT <= 0) { big.text = ""; bigBack.gameObject.SetActive(false); } }
        int hh = (int)G.timeOfDay, mm = (int)((G.timeOfDay - hh) * 60);
        clock.text = $"{(hh % 12 == 0 ? 12 : hh % 12)}:{mm:00} {(hh < 12 ? "AM" : "PM")}";
        money.text = "$" + G.money.ToString("N0");
        bool flash = G.wanted > 0 && G.evading && Mathf.Repeat(Time.time * 2.5f, 1f) < .5f;
        bool six = G.wanted >= Game.STARS; for (int i = 0; i < 6; i++) stars[i].color = i < G.wanted ? (flash ? new Color(1, 1, 1, .35f) : six ? Color.Lerp(ALIEN, Color.white, .5f + .5f * Mathf.Sin(Time.time * 5 - i)) : Color.white) : new Color(1, 1, 1, i == 5 ? .08f : .16f);
        wantedHint.text = G.wanted > 0 ? (G.evading ? "Out of sight, keep hiding" : six ? $"They are hunting you: bring down the mothership ({Mathf.CeilToInt((Aliens.ship ? Aliens.ship.Hull : 0) * 100)} %)" : G.wanted >= 5 ? "The army is after you: break their line of sight" : "Lose the cops: get out of their sight") : "";
        healthFill.rectTransform.sizeDelta = new Vector2(316 * Mathf.Clamp01(G.health / 100f), 10);
        healthFill.color = G.health > 35 ? new Color(.35f, .9f, .45f) : new Color(1, .3f, .3f);
        armorBack.gameObject.SetActive(G.armor > .5f); armorFill.rectTransform.sizeDelta = new Vector2(316 * Mathf.Clamp01(G.armor / Mathf.Max(1, Armor.Max)), 8);
        // stars pop when a new one lights up
        starPop = Mathf.MoveTowards(starPop, 0, dt * 1.6f); for (int i = 0; i < 6; i++) stars[i].rectTransform.localScale = Vector3.one * (i == G.wanted - 1 ? 1 + starPop * .7f : 1);
        // blood-red edges and where the shot came from
        float low = G.health < 30 && !G.busy ? (.25f + .12f * Mathf.Sin(Time.unscaledTime * 5)) * (1 - G.health / 30f) : 0; hurt.color = new Color(.5f, .005f, .005f, Mathf.Max(G.hurtFlash * .75f, low));
        bool dir = G.hurtFlash > .05f && G.hurtFrom != Vector3.zero; if (dir) { var v = G.hurtFrom - G.PlayerPos; float a = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg - (G.rig ? G.rig.yaw : 0); hurtArc.rectTransform.localRotation = Quaternion.Euler(0, 0, -a); } hurtArc.color = new Color(1, .12f, .08f, dir ? Mathf.Clamp01(G.hurtFlash * 1.3f) : 0);
        // weapon, ammunition, crosshair and hit marker
        var pl = G.player;
        if (pl)
        {
            var g = pl.gun; var def = Combat.Def(g); bool tank = pl.InCar && pl.car.tracked; bool oneHand = def.oneHand; bool show = tank || g != Gun.Fists; wName.text = tank ? "MAIN GUN" : show ? def.name.ToUpper() : ""; int gi = (int)g;
            wAmmo.text = tank ? (pl.car.CannonReady >= 1 ? "READY" : "LOADING") : def.thrown ? pl.ammo[gi].ToString() : show ? (pl.Reloading ? "RELOADING" : def.energy ? $"{pl.clip[gi]}% <color=#ffffff99>/ {Mathf.CeilToInt(pl.ammo[gi] / (float)def.mag)}</color>" : $"{pl.clip[gi]} <color=#ffffff99>/ {pl.ammo[gi]}</color>") : ""; WeaponTick(pl, def, dt);
            bool ch = !pl.IsDown && !G.busy && !G.menu && !Exotic.Scoped && (tank || pl.Aiming || (!pl.InCar && g != Gun.Fists)); if (pl.InCar && !tank && !(oneHand && pl.Aiming)) ch = false; cross.gameObject.SetActive(ch || markT > 0);
            float gap = tank ? 14 : (pl.Aiming ? def.aimSpread : def.spread) * 6.2f + pl.Bloom * 6 + pl.Speed * 1.8f + 6; var cc = pl.Target ? new Color(1, .25f, .2f, .95f) : new Color(1, 1, 1, ch ? (pl.Aiming || tank ? .92f : .5f) : 0); if (!ch) cc.a = 0;
            ticks[0].rectTransform.anchoredPosition = new Vector2(-gap - 6, 0); ticks[1].rectTransform.anchoredPosition = new Vector2(gap + 6, 0); ticks[2].rectTransform.anchoredPosition = new Vector2(0, gap + 6); ticks[3].rectTransform.anchoredPosition = new Vector2(0, -gap - 6); foreach (var t in ticks) t.color = cc; dot.color = cc;
            if (markT > 0) markT -= dt; float ma = Mathf.Clamp01(markT * 9); foreach (var t in marks) t.color = new Color(markC.r, markC.g, markC.b, ma);
        }
        var pos = G.PlayerPos; locT -= dt;
        if (locT <= 0) { locT = .25f; loc.text = World.Location(pos, out var dist).ToUpper(); locSub.text = dist.ToUpper() + " · LAS VEGAS"; }
        var p = G.player;
        speedo.SetActive(p && p.InCar);
        if (p && p.InCar) { spd.text = Mathf.RoundToInt(p.car.Kmh).ToString(); gearT.text = p.car.Speed < -.5f ? "R" : p.car.electric ? "D" : p.car.gear.ToString(); rpmFill.rectTransform.sizeDelta = new Vector2(260 * p.car.rpm01, 10); }
        var th = p && p.InCar ? p.car.thr : null; if (airPanel.activeSelf != (bool)th) airPanel.SetActive(th); if (th) { airPsi.text = ((long)System.Math.Ceiling(th.psi)).ToString("N0") + " <size=22>PSI</size>"; airUse.text = th.Firing ? "-1,000 PSI / s" : ""; airFill.rectTransform.sizeDelta = new Vector2(Mathf.Max(4, 380 * (float)(th.psi / Thrusters.FULL)), 10); airFill.color = th.Firing ? Color.Lerp(new Color(.55f, .88f, 1f), Color.white, .5f + .5f * Mathf.Sin(Time.time * 30)) : new Color(.55f, .88f, 1f); }
        wayText.text = Gps.target.HasValue ? "◆  " + Dist(Gps.distance) : "";
        // minimap (rendered by the map camera); blips placed by projecting world positions into it
        var mc = G.mapCam; if (!mc) return;
        Vector2 VP(Vector3 w, bool clamp, out bool inside)
        {
            var v = mc.WorldToViewportPoint(w); var q = new Vector2(v.x - .5f, v.y - .5f); inside = Mathf.Abs(q.x) <= .48f && Mathf.Abs(q.y) <= .48f;
            if (clamp) { float mx = Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)); if (mx > .46f) q *= .46f / mx; }
            return q * 320;
        }
        float camYaw = G.rig ? G.rig.yaw : 0;
        for (int i = 0; i < storeBlips.Count && i < World.stores.Count; i++) { var bp = VP(World.stores[i].pos, false, out bool ins); storeBlips[i].gameObject.SetActive(ins); if (ins) storeBlips[i].rectTransform.anchoredPosition = bp; }
        var nv = VP(pos + Vector3.forward * 5000, false, out _); north.anchoredPosition = nv.sqrMagnitude > 1 ? nv.normalized * 138 : new Vector2(0, 138);
        float py = p ? (p.InCar ? p.car.transform.eulerAngles.y : p.transform.eulerAngles.y) : 0;
        arrow.localRotation = Quaternion.Euler(0, 0, camYaw - py);
        int k = 0;
        void Blip(Vector3 w, Color c, float size, bool clamp)
        {
            var bp = VP(w, clamp, out bool ins); if (!ins && !clamp) return;
            if (k >= dyn.Count) { var im = Img(arrow.parent, circle, c, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 12); dyn.Add(im); }
            var b = dyn[k++]; b.gameObject.SetActive(true); b.color = c; b.rectTransform.sizeDelta = Vector2.one * size; b.rectTransform.anchoredPosition = bp;
        }
        bool fl = Mathf.Repeat(Time.time * 3, 1) < .5f;
        foreach (var c in G.police) if (c) Blip(c.transform.position, c.Military ? (fl ? new Color(.55f, .75f, .2f) : new Color(.9f, .85f, .4f)) : fl ? new Color(1, .2f, .25f) : new Color(.25f, .45f, 1), c.tracked ? 17 : 13, true);
        if (Rampage.Blip(out var rp)) Blip(rp, fl ? new Color(1, .05f, .05f) : new Color(.5f, 0, 0), 21, true);
        foreach (var h in Helicopter.all) if (h && !h.dead) Blip(h.transform.position, fl ? new Color(1, 1, 1) : h.military ? new Color(.55f, .75f, .2f) : new Color(.25f, .45f, 1), 18, true); foreach (var b in Services.blips) Blip(b.pos, b.color, b.size, true); foreach (var b in MarketDrone.Waiting) Blip(b.pos, b.c, 13, true);
        if (Story.Marker.HasValue) Blip(Story.Marker.Value, new Color(1, .82f, .3f), 18, true); else if (Story.StartMarker.HasValue) Blip(Story.StartMarker.Value, fl ? new Color(1, .82f, .3f) : Color.white, 18, true);
        if (Gps.target.HasValue) Blip(Gps.target.Value, Gps.COL, 17, true); if (RareCar.found && RareCar.car && !RareCar.car.owned) Blip(RareCar.car.transform.position, new Color(1, .3f, .25f), 15, true);
        if (Aliens.ship) Blip(Aliens.ship.transform.position, new Color(ALIEN.r, ALIEN.g, ALIEN.b, .4f), 46, true); foreach (var u in Aliens.saucers) if (u && !u.dead) Blip(u.transform.position, fl ? ALIEN : Color.white, 17, true); foreach (var a in Aliens.foot) if (a && !a.Dead) Blip(a.transform.position, ALIEN, 9, true);
        foreach (var w in G.drops) if (w.go) Blip(w.go.transform.position, new Color(1, .6f, .25f), 8, false);
        foreach (var c in G.cops) if (c) Blip(c.transform.position, fl ? new Color(1, .2f, .25f) : new Color(.25f, .45f, 1), 9, true);
        foreach (var pk in G.pickups) if (pk.active) Blip(pk.pos, GREEN, 10, false);
        foreach (var c in Car.all) if (c && c.owned && (!p || c != p.car)) Blip(c.transform.position, PINK, 12, true);
        arrow.SetAsLastSibling();
        for (int i = k; i < dyn.Count; i++) dyn[i].gameObject.SetActive(false);
    }
}
