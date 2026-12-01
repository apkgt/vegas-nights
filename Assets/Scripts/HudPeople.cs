using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// What people put on the screen: the talk hint next to somebody, words over the heads of passers-by, the bar over a witness who is on
// the phone, an incoming call, and the short fade to black.
public partial class Hud
{
    class NpcBarkTag { public Image box; public Text text; public Ped who; public float t, len; public Transform head; public Color c; }
    class NpcCallTag { public Image back, fill; public Text text; }
    readonly List<NpcBarkTag> npcBarks = new List<NpcBarkTag>(); readonly List<NpcCallTag> npcCalls = new List<NpcCallTag>(); readonly List<Image> npcBlips = new List<Image>(); Image npcTag, npcFadeImg; Text npcTagText, npcRingName, npcRingHint; GameObject npcRingPanel; float npcFadeA, npcFadeGoal, npcFadeRate = 1; bool npcBuilt;
    public string NpcBarkText { get { foreach (var b in npcBarks) if (b.t > 0) return b.text.text; return null; } } public bool NpcRinging => npcRingPanel && npcRingPanel.activeSelf; public float NpcFadeLevel => npcFadeA;

    void BuildNpc()
    {
        npcBuilt = true; var C = new Vector2(.5f, .5f);
        npcTag = Img(gameRoot.transform, round, new Color(0, 0, 0, .66f), C, Vector2.zero, new Vector2(150, 40), Image.Type.Sliced); npcTag.name = "talk hint"; npcTagText = T(npcTag.transform, "", fb, 21, TextAnchor.MiddleCenter, Color.white, C, Vector2.zero, new Vector2(300, 40), false); npcTag.gameObject.SetActive(false);
        for (int i = 0; i < 6; i++) { var b = Img(gameRoot.transform, round, new Color(0, 0, 0, .55f), C, Vector2.zero, new Vector2(200, 40), Image.Type.Sliced); b.name = "bark"; var t = T(b.transform, "", fb, 20, TextAnchor.MiddleCenter, Color.white, C, Vector2.zero, new Vector2(360, 60), false); t.horizontalOverflow = HorizontalWrapMode.Wrap; b.gameObject.SetActive(false); npcBarks.Add(new NpcBarkTag { box = b, text = t }); }
        for (int i = 0; i < 2; i++) { var b = Img(gameRoot.transform, round, new Color(0, 0, 0, .7f), C, Vector2.zero, new Vector2(150, 14), Image.Type.Sliced); b.name = "call bar"; var f = Img(b.transform, round, new Color(1, .35f, .3f), new Vector2(0, .5f), new Vector2(2, 0), new Vector2(146, 10), Image.Type.Sliced); f.rectTransform.pivot = new Vector2(0, .5f); var t = T(b.transform, "Calling the police", fb, 16, TextAnchor.LowerCenter, new Color(1, .75f, .7f), new Vector2(.5f, 1), new Vector2(0, 18), new Vector2(240, 20)); b.gameObject.SetActive(false); npcCalls.Add(new NpcCallTag { back = b, fill = f, text = t }); }
        var r = Img(gameRoot.transform, round, new Color(.04f, .05f, .07f, .92f), new Vector2(1, .5f), new Vector2(-44, -40), new Vector2(420, 112), Image.Type.Sliced); npcRingPanel = r.gameObject; T(r.transform, "INCOMING CALL", fb, 16, TextAnchor.UpperLeft, new Color(1, 1, 1, .6f), new Vector2(0, 1), new Vector2(24, -12), new Vector2(300, 20), false); npcRingName = T(r.transform, "", fd, 32, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(24, -34), new Vector2(380, 40), false); npcRingHint = T(r.transform, "<b>Y</b>  Answer", fb, 20, TextAnchor.LowerLeft, Color.white, new Vector2(0, 0), new Vector2(24, 10), new Vector2(380, 26), false); npcRingPanel.SetActive(false);
        npcFadeImg = Img(transform, null, new Color(0, 0, 0, 0), C, Vector2.zero, new Vector2(6000, 6000)); npcFadeImg.name = "fade"; npcFadeImg.gameObject.SetActive(false);
    }
    bool NpcOnScreen(Vector3 w, out Vector2 p) { p = default; var s = Game.I.cam.WorldToScreenPoint(w); if (s.z < .25f) return false; RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)gameRoot.transform, s, null, out p); var r = ((RectTransform)gameRoot.transform).rect; return Mathf.Abs(p.x) < r.width * .5f + 60 && Mathf.Abs(p.y) < r.height * .5f + 40; }
    // words over somebody's head
    public void NpcBark(Ped who, string line, Color c)
    {
        if (!npcBuilt) BuildNpc(); if (!who || string.IsNullOrEmpty(line)) return; Voice.Bark(who, line); NpcBarkTag b = null; foreach (var x in npcBarks) if (x.t > 0 && x.who == who) b = x; if (b == null) foreach (var x in npcBarks) if (x.t <= 0) { b = x; break; } if (b == null) { b = npcBarks[0]; foreach (var x in npcBarks) if (x.t > b.t) b = x; }
        b.who = who; b.head = who.body.Bone("head"); b.c = c; b.t = 0.001f; b.len = 1.5f + line.Length * .05f; b.text.text = line; float w = Mathf.Min(360, b.text.preferredWidth + 6); b.text.rectTransform.sizeDelta = new Vector2(w, 60); b.box.rectTransform.sizeDelta = new Vector2(w + 24, b.text.preferredHeight + 14);
    }
    public void NpcRing(string who, bool on) { if (!npcBuilt) BuildNpc(); npcRingPanel.SetActive(on); if (on) npcRingName.text = who; }
    public void NpcFade(float to, float seconds) { if (!npcBuilt) BuildNpc(); npcFadeGoal = to; npcFadeRate = 1 / Mathf.Max(.01f, seconds); }
    public void NpcTick(float dt)
    {
        if (!npcBuilt) BuildNpc(); var G = Game.I; var cam = G.cam.transform;
        string lb = G.menu || Talking || G.busy ? null : Npcs.TargetLabel(); bool on = lb != null && Npcs.target; Vector2 sp = default; if (on) on = NpcOnScreen(Npcs.target.transform.position + Vector3.up * 1.38f + cam.right * .42f, out sp); if (npcTag.gameObject.activeSelf != on) npcTag.gameObject.SetActive(on);
        if (on) { if (npcTagText.text != lb) { npcTagText.text = lb; npcTag.rectTransform.sizeDelta = new Vector2(npcTagText.preferredWidth + 34, 40); } npcTag.rectTransform.anchoredPosition = sp + new Vector2(npcTag.rectTransform.sizeDelta.x * .5f, 0); }
        foreach (var b in npcBarks)
        {
            bool show = b.t > 0 && b.who && !b.who.Dead; if (b.t > 0) { b.t += dt; if (b.t > b.len) { b.t = 0; show = false; } } Vector2 q = default; float d = 0; if (show) { var at = b.head ? b.head.position : b.who.transform.position + Vector3.up * 1.65f; d = Vector3.Distance(cam.position, at); show = d < 30 && NpcOnScreen(at + Vector3.up * .34f, out q); }
            if (b.box.gameObject.activeSelf != show) b.box.gameObject.SetActive(show); if (!show) continue; float a = Mathf.Clamp01(b.t * 6) * Mathf.Clamp01((b.len - b.t) * 3) * Mathf.Clamp01((30 - d) / 8); b.box.color = new Color(0, 0, 0, .58f * a); b.text.color = new Color(b.c.r, b.c.g, b.c.b, a); b.box.rectTransform.anchoredPosition = q + new Vector2(0, b.box.rectTransform.sizeDelta.y * .5f); float s = Mathf.Lerp(1f, .62f, Mathf.Clamp01((d - 5) / 22)); b.box.rectTransform.localScale = new Vector3(s, s, 1);
        }
        int n = 0; foreach (var p in Ped.all) { if (n >= npcCalls.Count) break; if (!p || p.mind == null || p.mind.job != Job.Call || p.mind.Calling <= 0) continue; if (!NpcOnScreen(p.transform.position + Vector3.up * 2.15f, out var q)) continue; var k = npcCalls[n++]; if (!k.back.gameObject.activeSelf) k.back.gameObject.SetActive(true); k.back.rectTransform.anchoredPosition = q; k.fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(4, 146 * p.mind.Calling), 10); }
        for (int i = n; i < npcCalls.Count; i++) if (npcCalls[i].back.gameObject.activeSelf) npcCalls[i].back.gameObject.SetActive(false);
        // dates, favours, friends and enemies on the minimap
        int bl = 0; var mc = G.mapCam; if (mc && arrow) foreach (var m in Friends.markers)
            {
                var v = mc.WorldToViewportPoint(m.At); var q = new Vector2(v.x - .5f, v.y - .5f); float mx = Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)); if (mx > .47f) { if (!m.goal && !(m.ped && m.ped.foe)) continue; q *= .46f / mx; }
                if (bl >= npcBlips.Count) npcBlips.Add(Img(arrow.parent, circle, Color.white, new Vector2(.5f, .5f), Vector2.zero, new Vector2(12, 12))); var im = npcBlips[bl++]; if (!im.gameObject.activeSelf) im.gameObject.SetActive(true); im.color = m.color; float sz = m.goal ? 15 + 2 * Mathf.Sin(Time.time * 5) : 11; im.rectTransform.sizeDelta = new Vector2(sz, sz); im.rectTransform.anchoredPosition = q * 320;
            }
        for (int i = bl; i < npcBlips.Count; i++) if (npcBlips[i].gameObject.activeSelf) npcBlips[i].gameObject.SetActive(false);
        if (npcRingPanel.activeSelf) { float s = 1 + .02f * Mathf.Sin(Time.unscaledTime * 18); npcRingPanel.transform.localScale = new Vector3(s, s, 1); }
        if (npcFadeA != npcFadeGoal) { npcFadeA = Mathf.MoveTowards(npcFadeA, npcFadeGoal, Time.unscaledDeltaTime * npcFadeRate); npcFadeImg.gameObject.SetActive(npcFadeA > .002f); if (npcFadeA > .002f) { npcFadeImg.transform.SetAsLastSibling(); npcFadeImg.color = new Color(0, 0, 0, npcFadeA); } }
    }
}
