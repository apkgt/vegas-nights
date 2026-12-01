using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// The full-screen city map (M): drag or WASD to move, wheel to zoom, click to set a waypoint with a GPS route, right click to
// clear it. The game is paused while it is open.
public partial class Hud
{
    class Pin { public Vector3 pos; public string name; public RectTransform rt; public Image dot; public Text label; }
    GameObject mapPanel; RawImage bigImg; RectTransform bigRT, pinRoot, labelRoot, bigArrow, wayPin, rarePin; Image rareRing; Text mapTitle, mapSub, mapTip, rareLabel, wayText; Camera bigCam; RenderTexture bigTex; int camMask;
    Vector2 mapC, dragMouse, dragC; float mapH = 900, mapHT = 900; bool pressed, dragged; readonly List<Pin> pins = new List<Pin>(); readonly List<Text> streetT = new List<Text>(); readonly List<Image> live = new List<Image>(); List<(string name, Vector3 pos, float ang, int cls)> streets; Pin hover;
    public bool MapOpen => mapPanel && mapPanel.activeSelf; public Vector2 MapCentre { get => mapC; set => mapC = value; } public float MapZoom { get => mapH; set => mapH = mapHT = value; } public int MapPins => pins.Count;
    static readonly Color INK = new Color(.06f, .06f, .075f, .94f), ALIEN = new Color(.35f, 1f, .6f);
    static readonly (string t, Vector3 p)[] DISTRICTS = { ("THE STRIP", new Vector3(-430, 0, -1300)), ("DOWNTOWN", new Vector3(1450, 0, 4000)), ("ARTS DISTRICT", new Vector3(700, 0, 2250)), ("PARADISE", new Vector3(1500, 0, -1800)), ("WEST STRIP", new Vector3(-1750, 0, -1500)) };
    readonly List<Text> districtT = new List<Text>();

    void BuildMap()
    {
        var bg = Img(transform, null, new Color(.05f, .05f, .06f, 1), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero); bg.rectTransform.anchorMin = Vector2.zero; bg.rectTransform.anchorMax = Vector2.one; bg.rectTransform.sizeDelta = Vector2.zero; mapPanel = bg.gameObject; mapPanel.name = "map";
        bigRT = RT("big", bg.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero); bigImg = bigRT.gameObject.AddComponent<RawImage>(); bigImg.raycastTarget = false;
        labelRoot = RT("labels", bg.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero); pinRoot = RT("pins", bg.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        foreach (var d in DISTRICTS) { var t = T(labelRoot, d.t, fd, 46, TextAnchor.MiddleCenter, new Color(1, 1, 1, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(700, 60)); districtT.Add(t); }
        // rumour circle of the rare car
        rareRing = Img(pinRoot, circle, new Color(1, .25f, .2f, .16f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(100, 100)); rarePin = RT("rare", pinRoot, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(40, 40));
        var rb = Img(rarePin, circle, new Color(.9f, .12f, .12f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(36, 36)); var rq = T(rb.transform, "?", fd, 28, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(36, 36), false); rq.fontStyle = FontStyle.Bold; rareLabel = T(rarePin, "", fb, 18, TextAnchor.UpperCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, -34), new Vector2(360, 28));
        foreach (var s in World.stores)
        {
            Color c = s.kind == StoreKind.Mart ? GREEN : s.kind == StoreKind.Clothes ? PINK : s.kind == StoreKind.Dealer ? new Color(.3f, .9f, 1f) : s.kind == StoreKind.Paint ? new Color(1f, .6f, .2f) : s.kind == StoreKind.Guns ? new Color(1f, .35f, .3f) : GOLD;
            AddPin(s.pos, s.name, c, s.kind == StoreKind.Mart ? "M" : s.kind == StoreKind.Clothes ? "C" : s.kind == StoreKind.Dealer ? "D" : s.kind == StoreKind.Paint ? "P" : s.kind == StoreKind.Guns ? "G" : "$");
        }
        AddPin(World.hospital, "Hospital", new Color(1, 1, 1), "H", new Color(.85f, .1f, .1f)); AddPin(World.policeHQ, "Police headquarters", new Color(.3f, .5f, 1f), "★");
        wayPin = RT("way", pinRoot, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(30, 30)); var wd = Img(wayPin, null, Gps.COL, new Vector2(.5f, .5f), Vector2.zero, new Vector2(24, 24)); wd.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); var wo = wd.gameObject.AddComponent<Outline>(); wo.effectColor = new Color(0, 0, 0, .8f); wo.effectDistance = new Vector2(2, -2); wayPin.gameObject.SetActive(false);
        var ar = Img(pinRoot, Mats.ArrowSprite(), Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(44, 44)); var sh = ar.gameObject.AddComponent<Outline>(); sh.effectColor = new Color(0, 0, 0, .9f); sh.effectDistance = new Vector2(2, -2); bigArrow = ar.rectTransform;
        // frame: title, legend, help
        var top = Img(bg.transform, null, new Color(0, 0, 0, .62f), new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 104)); top.rectTransform.anchorMin = new Vector2(0, 1); top.rectTransform.anchorMax = new Vector2(1, 1); top.rectTransform.pivot = new Vector2(.5f, 1); top.rectTransform.sizeDelta = new Vector2(0, 104);
        mapTitle = T(top.transform, "LAS VEGAS", fd, 58, TextAnchor.MiddleLeft, GOLD, new Vector2(0, .5f), new Vector2(44, 8), new Vector2(900, 70)); mapSub = T(top.transform, "", fb, 22, TextAnchor.MiddleLeft, new Color(1, 1, 1, .8f), new Vector2(0, .5f), new Vector2(46, -34), new Vector2(1200, 30));
        var bot = Img(bg.transform, null, new Color(0, 0, 0, .62f), new Vector2(.5f, 0), Vector2.zero, new Vector2(0, 54)); bot.rectTransform.anchorMin = Vector2.zero; bot.rectTransform.anchorMax = new Vector2(1, 0); bot.rectTransform.pivot = new Vector2(.5f, 0); bot.rectTransform.sizeDelta = new Vector2(0, 54);
        T(bot.transform, "Drag or WASD  move      Scroll  zoom      Click  set waypoint      Right click  clear      Space  find me      M / Esc  close", fb, 22, TextAnchor.MiddleCenter, new Color(1, 1, 1, .9f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(1700, 40));
        (string n, Color c, string l)[] leg = { ("You", Color.white, "▲"), ("24/7 Mart", GREEN, "M"), ("Clothes", PINK, "C"), ("Car dealer", new Color(.3f, .9f, 1f), "D"), ("Paint & repair", new Color(1f, .6f, .2f), "P"), ("Gun shop", new Color(1f, .35f, .3f), "G"), ("Casino", GOLD, "$"), ("Bank", new Color(.45f, 1f, .75f), "B"), ("Jeweller", new Color(.75f, .85f, 1f), "J"), ("Gas station", new Color(1f, .75f, .35f), "F"), ("Your home", HOME, ""), ("Home for sale", SALE, ""), ("Hospital", Color.white, "H"), ("Police", new Color(.3f, .5f, 1f), "★"), ("Your car", PINK, "●"), ("Rare car rumour", new Color(.9f, .12f, .12f), "?"), ("Waypoint", Gps.COL, "◆") };
        var lp = Img(bg.transform, round, INK, new Vector2(1, 1), new Vector2(-34, -132), new Vector2(250, 34 + leg.Length * 34), Image.Type.Sliced);
        for (int i = 0; i < leg.Length; i++) { var d = Img(lp.transform, circle, leg[i].c, new Vector2(0, 1), new Vector2(18, -18 - i * 34), new Vector2(26, 26)); T(d.transform, leg[i].l, fb, 15, TextAnchor.MiddleCenter, leg[i].c.grayscale > .45f ? Color.black : Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(26, 26), false).fontStyle = FontStyle.Bold; T(lp.transform, leg[i].n, fb, 19, TextAnchor.MiddleLeft, new Color(1, 1, 1, .92f), new Vector2(0, 1), new Vector2(56, -18 - i * 34), new Vector2(180, 26), false); }
        mapTip = T(bg.transform, "", fb, 22, TextAnchor.LowerLeft, Color.white, new Vector2(0, 0), new Vector2(44, 70), new Vector2(900, 34));
        mapPanel.SetActive(false);
        wayText = T(gameRoot.transform, "", fb, 20, TextAnchor.LowerLeft, new Color(.9f, .7f, 1f), new Vector2(0, 0), new Vector2(44, 396), new Vector2(400, 28));
    }
    void AddPin(Vector3 pos, string name, Color c, string letter, Color? ink = null)
    {
        var rt = RT("pin", pinRoot, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(30, 30)); var d = Img(rt, circle, c, new Vector2(.5f, .5f), Vector2.zero, new Vector2(26, 26)); var o = d.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, .7f); o.effectDistance = new Vector2(1.5f, -1.5f);
        T(d.transform, letter, fb, 15, TextAnchor.MiddleCenter, ink ?? Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(26, 26), false).fontStyle = FontStyle.Bold; var lb = T(rt, name, fb, 17, TextAnchor.UpperCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, -26), new Vector2(260, 24)); lb.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f); lb.enabled = false; pins.Add(new Pin { pos = pos, name = name, rt = rt, dot = d, label = lb });
    }

    public void ShowMap(bool on)
    {
        if (!mapPanel) return; var G = Game.I; mapPanel.SetActive(on); gameRoot.SetActive(!on && G.started);
        if (!bigCam)
        {
            bigCam = new GameObject("Big Map Camera").AddComponent<Camera>(); bigCam.orthographic = true; bigCam.cullingMask = 1 << World.MapLayer; bigCam.clearFlags = CameraClearFlags.SolidColor; bigCam.backgroundColor = World.Hex("8f7450"); bigCam.nearClipPlane = 1; bigCam.farClipPlane = 2000; bigCam.depth = -11; bigCam.allowHDR = false; bigCam.allowMSAA = true; bigCam.enabled = false;
            var md = bigCam.GetUniversalAdditionalCameraData(); md.renderPostProcessing = false; md.renderShadows = false; streets = World.StreetLabels(); Debug.Log($"[MAP] {streets.Count} street labels, {pins.Count} places");
        }
        if (on)
        {
            int w = Mathf.Min(Screen.width, 2560), h = Mathf.Max(1, Mathf.RoundToInt(w * (Screen.height / (float)Mathf.Max(1, Screen.width)))); if (!bigTex || bigTex.width != w || bigTex.height != h) { if (bigTex) { bigTex.Release(); Destroy(bigTex); } bigTex = new RenderTexture(w, h, 16) { antiAliasing = 4, name = "Big map" }; }
            bigCam.targetTexture = bigTex; bigImg.texture = bigTex; var p = G.PlayerPos; mapC = new Vector2(p.x, p.z); mapH = mapHT = 900; pressed = dragged = false; camMask = G.cam.cullingMask; G.cam.cullingMask = 0;
        }
        else if (camMask != 0) { G.cam.cullingMask = camMask; camMask = 0; }
        bigCam.enabled = on; G.mapCam.enabled = !on;
    }
    Vector2 MapPos(Vector3 w) { var v = bigCam.WorldToViewportPoint(w); var r = bigRT.rect; return new Vector2((v.x - .5f) * r.width, (v.y - .5f) * r.height); }
    Vector3 MapWorld(Vector2 screen) { RectTransformUtility.ScreenPointToLocalPointInRectangle(bigRT, screen, null, out var l); var r = bigRT.rect; float k = mapH * 2 / r.height; return new Vector3(mapC.x + l.x * k, 0, mapC.y + l.y * k); }
    bool Seen(Vector2 p, float m) { var r = bigRT.rect; return Mathf.Abs(p.x) < r.width * .5f + m && Mathf.Abs(p.y) < r.height * .5f + m; }

    void MapTick(Game G)
    {
        float dt = Time.unscaledDeltaTime; var m = Mouse.current; var k = Keyboard.current; Vector2 mp = m != null ? m.position.ReadValue() : Vector2.zero; bool live2 = m != null && (!Gfx.testing || Screen.width < 0);
        if (live2)
        {
            float sc = m.scroll.ReadValue().y; if (Mathf.Abs(sc) > .01f) { var w0 = MapWorld(mp); mapHT = Mathf.Clamp(mapHT * (sc > 0 ? .86f : 1.16f), 130, 5600); float old = mapH; mapH = Mathf.Lerp(mapH, mapHT, .6f); var w1 = MapWorld(mp); mapC += new Vector2(w0.x - w1.x, w0.z - w1.z); }
            if (m.leftButton.wasPressedThisFrame) { pressed = true; dragged = false; dragMouse = mp; dragC = mapC; }
            if (pressed && m.leftButton.isPressed) { var d = mp - dragMouse; if (d.magnitude > 7) dragged = true; if (dragged) { float kk = mapH * 2 / Screen.height; mapC = dragC - d * kk; } }
            if (pressed && m.leftButton.wasReleasedThisFrame) { pressed = false; if (!dragged) { if (hover != null) { Gps.Set(hover.pos); } else Gps.Set(MapWorld(mp)); Sfx.Play(Sfx.Click, .6f); } }
            if (m.rightButton.wasPressedThisFrame) { Gps.Clear(); Sfx.Play(Sfx.Click, .4f, .8f); }
        }
        if (k != null)
        {
            Vector2 mv = new Vector2((k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0), (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0)); mapC += mv * mapH * 1.5f * dt;
            if (k.eKey.isPressed || k.equalsKey.isPressed) mapHT = Mathf.Clamp(mapHT * (1 - dt * 1.6f), 130, 5600); if (k.qKey.isPressed || k.minusKey.isPressed) mapHT = Mathf.Clamp(mapHT * (1 + dt * 1.6f), 130, 5600); if (k.spaceKey.wasPressedThisFrame) { var pp = G.PlayerPos; mapC = new Vector2(pp.x, pp.z); }
        }
        mapH = Mathf.Lerp(mapH, mapHT, 1 - Mathf.Exp(-dt * 12)); mapC.x = Mathf.Clamp(mapC.x, -World.BX - 300, World.BX + 300); mapC.y = Mathf.Clamp(mapC.y, -World.BZ - 300, World.BZ + 300);
        bigCam.transform.SetPositionAndRotation(new Vector3(mapC.x, 800, mapC.y), Quaternion.Euler(90, 0, 0)); bigCam.orthographicSize = mapH; Gps.Tick(dt, true, mapH);
        var at = MapWorld(mp); string st = World.Location(live2 ? at : new Vector3(mapC.x, 0, mapC.y), out var dist); mapSub.text = (string.IsNullOrEmpty(st) ? "" : st + "  ·  ") + dist + (Gps.target.HasValue ? $"      Waypoint {Dist(Gps.distance)}" : "");
        // districts fade out as you zoom in, street names fade in
        for (int i = 0; i < districtT.Count; i++) { var q = MapPos(DISTRICTS[i].p); districtT[i].rectTransform.anchoredPosition = q; float a = Mathf.Clamp01((mapH - 650) / 500f) * Mathf.Clamp01((6200 - mapH) / 800f); districtT[i].color = new Color(1, 1, 1, .62f * a); districtT[i].enabled = a > .02f && Seen(q, 300); }
        int n = 0; var rect = bigRT.rect; int maxCls = mapH > 2600 ? 1 : mapH > 1500 ? 2 : mapH > 900 ? 3 : mapH > 480 ? 4 : 9;
        foreach (var s in streets)
        {
            if (n >= 90) break; if (s.cls > maxCls) continue; var q = MapPos(s.pos); if (!Seen(q, 80)) continue;
            if (n >= streetT.Count) { var nt = T(labelRoot, "", fb, 17, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(320, 24), false); var ol = nt.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, .75f); ol.effectDistance = new Vector2(1.3f, -1.3f); streetT.Add(nt); }
            bool clash = false; for (int j = 0; j < n && !clash; j++) { var o = streetT[j].rectTransform.anchoredPosition - q; clash = Mathf.Abs(o.x) < 130 && Mathf.Abs(o.y) < 20; } if (clash) continue;
            var t = streetT[n++]; t.enabled = true; if (t.text != s.name) t.text = s.name; t.rectTransform.anchoredPosition = q; t.rectTransform.localRotation = Quaternion.Euler(0, 0, s.ang); t.fontSize = s.cls <= 2 ? 18 : 15; t.color = new Color(1, 1, 1, s.cls <= 2 ? .95f : .78f);
        }
        for (int i = n; i < streetT.Count; i++) streetT[i].enabled = false;
        // places
        hover = null; float hb = 24; RectTransformUtility.ScreenPointToLocalPointInRectangle(bigRT, mp, null, out var lm); float ps = Mathf.Lerp(1.15f, .62f, Mathf.Clamp01((mapH - 400) / 3200f));
        foreach (var p in pins) { var q = MapPos(p.pos); bool on = Seen(q, 20); if (p.rt.gameObject.activeSelf != on) p.rt.gameObject.SetActive(on); if (!on) continue; p.rt.anchoredPosition = q; float d = Vector2.Distance(q, lm); if (live2 && d < hb) { hb = d; hover = p; } p.rt.localScale = Vector3.one * ps; p.label.enabled = mapH < 420; }
        if (hover != null) { hover.rt.localScale = Vector3.one * Mathf.Max(1.35f, ps); hover.label.enabled = true; hover.rt.SetAsLastSibling(); }
        mapTip.text = hover != null ? hover.name : "";
        // you, the waypoint, the rumour, and everything that moves
        var pl = G.player; bigArrow.anchoredPosition = MapPos(G.PlayerPos); bigArrow.localRotation = Quaternion.Euler(0, 0, -(pl.InCar ? pl.car.transform.eulerAngles.y : pl.transform.eulerAngles.y)); bigArrow.localScale = Vector3.one * (1 + .08f * Mathf.Sin(Time.unscaledTime * 5));
        wayPin.gameObject.SetActive(Gps.target.HasValue); if (Gps.target.HasValue) wayPin.anchoredPosition = MapPos(Gps.target.Value);
        bool rumour = RareCar.Rumour(out var rc, out var rr, out var exact); rareRing.gameObject.SetActive(rumour && !exact); rarePin.gameObject.SetActive(rumour);
        if (rumour) { var q = MapPos(rc); rarePin.anchoredPosition = q; rareRing.rectTransform.anchoredPosition = q; rareRing.rectTransform.sizeDelta = Vector2.one * (rr * rect.height / mapH); rareRing.color = new Color(1, .22f, .2f, .15f + .07f * Mathf.Sin(Time.unscaledTime * 3)); rareLabel.text = exact ? "Tesla Roadster" : mapH < 1500 ? "Something rare is hidden around here" : "Rare car"; }
        int b = 0; bool fl = Mathf.Repeat(Time.unscaledTime * 3, 1) < .5f;
        void Dot(Vector3 w, Color c, float size) { var q = MapPos(w); if (!Seen(q, 20)) return; if (b >= live.Count) { var im = Img(pinRoot, circle, c, new Vector2(.5f, .5f), Vector2.zero, Vector2.one * 12); live.Add(im); } var d = live[b++]; d.gameObject.SetActive(true); d.color = c; d.rectTransform.sizeDelta = Vector2.one * size; d.rectTransform.anchoredPosition = q; }
        if (Story.Marker.HasValue) Dot(Story.Marker.Value, new Color(1, .82f, .3f), 26); else if (Story.StartMarker.HasValue) Dot(Story.StartMarker.Value, new Color(1, .82f, .3f), fl ? 30 : 24);
        foreach (var mk in Friends.markers) Dot(mk.At, mk.color, mk.goal ? 18 : 12); foreach (var c in Car.all) if (c && c.owned && (!pl || c != pl.car)) Dot(c.transform.position, PINK, 16); foreach (var c in G.police) if (c) Dot(c.transform.position, c.Military ? new Color(.55f, .75f, .2f) : fl ? new Color(1, .2f, .25f) : new Color(.25f, .45f, 1), 13);
        foreach (var c in G.cops) if (c) Dot(c.transform.position, fl ? new Color(1, .2f, .25f) : new Color(.25f, .45f, 1), 8); foreach (var h in Helicopter.all) if (h && !h.dead) Dot(h.transform.position, Color.white, 15); foreach (var u in Aliens.saucers) if (u && !u.dead) Dot(u.transform.position, ALIEN, 18); foreach (var a in Aliens.foot) if (a && !a.Dead) Dot(a.transform.position, ALIEN, 9); if (Aliens.ship) Dot(Aliens.ship.transform.position, new Color(ALIEN.r, ALIEN.g, ALIEN.b, .45f), Mathf.Max(30, 240 * rect.height / (mapH * 2)));
        for (int i = b; i < live.Count; i++) live[i].gameObject.SetActive(false); bigArrow.SetAsLastSibling();
    }
    public static string Dist(float m) => m < 950 ? $"{Mathf.RoundToInt(m / 10f) * 10} m" : $"{m / 1000f:0.0} km";
}
