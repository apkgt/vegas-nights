using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// What homes draw: the line that says what E does, small houses on the minimap and on the big map (mint: yours, gold ring: where you
// live, blue: for sale). Built the first time it is needed.
public partial class Hud
{
    bool homesBuilt; GameObject homeAsk; Text homeAskT; static Sprite houseSprite; readonly List<(Home h, Pin pin, Image ring)> homePins = new List<(Home, Pin, Image)>(); readonly List<(Image dot, Image roof)> homeBlips = new List<(Image, Image)>();
    static readonly Color HOME = new Color(.45f, .95f, .72f), SALE = new Color(.55f, .78f, 1f);
    public string HomesBig => big ? big.text : ""; public string HomesAsk => homeAsk && homeAsk.activeSelf ? homeAskT.text : null; public int HomePins => homePins.Count;
    static Sprite House()
    {
        if (houseSprite) return houseSprite; const int S = 48; var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, name = "house" }; var px = new Color32[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float u = Mathf.Abs(x - 23.5f), a = 0; if (y >= 6 && y < 24) a = u < 13.5f && !(u < 4 && y < 18) ? 1 : 0; else if (y >= 22) a = Mathf.Clamp01((42 - y) - u * .95f + 1); px[y * S + x] = new Color(1, 1, 1, a); }
        t.SetPixels32(px); t.Apply(); return houseSprite = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(.5f, .5f));
    }
    void BuildHomes()
    {
        homesBuilt = true; var a = Img(gameRoot.transform, round, new Color(0, 0, 0, .66f), new Vector2(.5f, 0), new Vector2(0, 244), new Vector2(760, 52), Image.Type.Sliced); homeAsk = a.gameObject; homeAskT = T(a.transform, "", fb, 24, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(740, 48), false); homeAskT.supportRichText = true; homeAsk.SetActive(false);
        foreach (var h in Homes.all) { AddPin(h.pos, h.name, SALE, ""); var p = pins[pins.Count - 1]; var ring = Img(p.rt, circle, new Color(1f, .85f, .4f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(32, 32)); ring.transform.SetAsFirstSibling(); Img(p.dot.transform, House(), new Color(.05f, .07f, .08f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(19, 19)); homePins.Add((h, p, ring)); } if (bigArrow) bigArrow.SetAsLastSibling();
    }
    // called by Homes.Tick
    public void HomesTick(float dt)
    {
        if (!homesBuilt) BuildHomes(); var G = Game.I; string ask = G.menu || Talking || G.mapOpen || G.busy && !Homes.Offered ? null : Homes.prompt; bool q = !string.IsNullOrEmpty(ask); if (homeAsk.activeSelf != q) homeAsk.SetActive(q); if (q && homeAskT.text != ask) { homeAskT.text = ask; homeAsk.GetComponent<Image>().rectTransform.sizeDelta = new Vector2(Mathf.Clamp(80 + homeAskT.preferredWidth, 360, 1100), 52); }
        foreach (var (h, pin, ring) in homePins) { bool live = Homes.Main == h; pin.dot.color = h.owned ? HOME : SALE; if (ring.gameObject.activeSelf != live) ring.gameObject.SetActive(live); pin.name = h.owned ? live ? h.name + "  (you live here)" : h.name + "  (yours)" : $"{h.name}  (for sale: ${h.price:N0})"; if (pin.label.text != pin.name) pin.label.text = pin.name; }
        var mc = G.mapCam; int n = 0; if (mc && arrow) foreach (var h in Homes.all)
            {
                float d = (h.pos - G.PlayerPos).sqrMagnitude, far = h.owned ? 600 : 320; if (d > far * far) continue; var v = mc.WorldToViewportPoint(h.pos); var p = new Vector2(v.x - .5f, v.y - .5f); if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > .47f) continue;
                if (n >= homeBlips.Count) { var dot = Img(arrow.parent, circle, SALE, new Vector2(.5f, .5f), Vector2.zero, new Vector2(18, 18)); homeBlips.Add((dot, Img(dot.transform, House(), new Color(.05f, .07f, .08f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(13, 13)))); } var b = homeBlips[n++]; if (!b.dot.gameObject.activeSelf) b.dot.gameObject.SetActive(true); b.dot.color = h.owned ? HOME : SALE; b.dot.rectTransform.anchoredPosition = p * 320;
            }
        for (int i = n; i < homeBlips.Count; i++) if (homeBlips[i].dot.gameObject.activeSelf) homeBlips[i].dot.gameObject.SetActive(false);
    }
}
