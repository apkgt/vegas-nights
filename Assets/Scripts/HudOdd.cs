using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The strange things on the screen: little bars for whatever is running, and the quick wheel (hold Z, wheel or arrows, let go).
public partial class Hud
{
    class OddChip { public Image box, bar, dot; public Text name; } readonly List<OddChip> oddChips = new List<OddChip>(); RectTransform oddWheel; readonly List<(Image box, RawImage pic, Text name)> oddSlots = new List<(Image, RawImage, Text)>(); Text oddHint, oddName; bool oddBuilt; const int SLOTS = 7;
    void OddBuild()
    {
        oddBuilt = true; for (int i = 0; i < 5; i++) { var c = new OddChip(); c.box = Img(gameRoot.transform, round, new Color(0, 0, 0, .58f), new Vector2(.5f, 0), new Vector2(0, 250), new Vector2(188, 42), Image.Type.Sliced); c.dot = Img(c.box.transform, circle, Color.white, new Vector2(0, .5f), new Vector2(18, 4), new Vector2(12, 12)); c.name = T(c.box.transform, "", fb, 17, TextAnchor.MiddleLeft, Color.white, new Vector2(0, .5f), new Vector2(32, 5), new Vector2(150, 24), false); c.bar = Img(c.box.transform, round, Color.white, new Vector2(0, 0), new Vector2(12, 6), new Vector2(164, 5), Image.Type.Sliced); c.bar.rectTransform.pivot = new Vector2(0, 0); c.box.gameObject.SetActive(false); oddChips.Add(c); }
        oddWheel = RT("odd wheel", gameRoot.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 250), new Vector2(1100, 210)); for (int i = 0; i < SLOTS; i++) { var b = Img(oddWheel, round, new Color(.03f, .05f, .06f, .8f), new Vector2(.5f, .5f), new Vector2((i - SLOTS / 2) * 152, 12), new Vector2(142, 112), Image.Type.Sliced); var r = new GameObject("pic").AddComponent<RawImage>(); r.transform.SetParent(b.transform, false); r.raycastTarget = false; r.rectTransform.sizeDelta = new Vector2(130, 78); r.rectTransform.anchoredPosition = new Vector2(0, 12); var n = T(b.transform, "", fb, 15, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, 0), new Vector2(0, 5), new Vector2(136, 22), false); oddSlots.Add((b, r, n)); }
        oddName = T(oddWheel, "", fd, 32, TextAnchor.MiddleCenter, new Color(.8f, .65f, 1), new Vector2(.5f, 1), new Vector2(0, -2), new Vector2(900, 40)); oddHint = T(oddWheel, "", fb, 19, TextAnchor.MiddleCenter, new Color(1, 1, 1, .85f), new Vector2(.5f, 0), new Vector2(0, 4), new Vector2(1000, 26)); oddWheel.gameObject.SetActive(false);
    }
    public bool OddWheelOn => oddBuilt && oddWheel.gameObject.activeSelf; public int OddChips { get { int n = 0; foreach (var c in oddChips) if (c.box.gameObject.activeSelf) n++; return n; } }
    static readonly Color CHIPV = new Color(.73f, .55f, 1);
    public void OddTick(bool show)
    {
        if (!oddBuilt) OddBuild(); int n = 0; void Chip(string name, float k, Color c, bool low = false) { if (n >= oddChips.Count) return; var h = oddChips[n++]; if (!h.box.gameObject.activeSelf) h.box.gameObject.SetActive(true); if (h.name.text != name) h.name.text = name; h.dot.color = h.bar.color = low && Mathf.Repeat(Time.unscaledTime * 3, 1) < .5f ? new Color(1, .4f, .35f) : c; h.bar.rectTransform.sizeDelta = new Vector2(164 * Mathf.Clamp01(k), 5); }
        if (show) { foreach (var r in Oddities.runs) Chip(r.odd.name, 1 - r.t / Mathf.Max(.1f, r.span), r.c, r.span - r.t < 4); if (Oddities.jet) Chip("Skyhook Two", Oddities.fuel, new Color(1, .7f, .35f), Oddities.fuel < .15f); if (Oddities.boxFloat > 0) Chip("No gravity", Oddities.boxFloat / 25, CHIPV, Oddities.boxFloat < 4); if (OddEgg.one) Chip("Warm Egg", OddEgg.one.t / OddEgg.NEED, Aliens.GLOW); if (Oddities.itch > 0) Chip("It itches", Oddities.itch / 5, new Color(1, .35f, .3f), true); }
        for (int i = n; i < oddChips.Count; i++) if (oddChips[i].box.gameObject.activeSelf) oddChips[i].box.gameObject.SetActive(false); for (int i = 0; i < n; i++) oddChips[i].box.rectTransform.anchoredPosition = new Vector2((i - (n - 1) * .5f) * 196, OddWheel.Open ? 478 : 250);
    }
    public void OddWheelDraw(bool on, List<Odd> l, int sel)
    {
        if (!oddBuilt) OddBuild(); if (oddWheel.gameObject.activeSelf != on) oddWheel.gameObject.SetActive(on); if (!on) return; int half = SLOTS / 2; for (int i = 0; i < SLOTS; i++)
        {
            int k = sel + i - half; bool wrap = l.Count >= SLOTS; if (wrap) k = (k % l.Count + l.Count) % l.Count; bool has = k >= 0 && k < l.Count; var (b, pic, name) = oddSlots[i]; if (b.gameObject.activeSelf != has) b.gameObject.SetActive(has); if (!has) continue; var o = l[k]; bool mid = i == half; b.color = mid ? new Color(.20f, .13f, .30f, .95f) : new Color(.03f, .05f, .06f, .78f); b.rectTransform.localScale = Vector3.one * (mid ? 1.12f : .92f); var t = StorePics.Thing(o.id); pic.enabled = t; pic.texture = t; pic.color = new Color(1, 1, 1, mid ? 1 : .7f); int left = Oddities.Left(o.id); string s = o.keep ? Oddities.State(o.id) : "x" + left; if (name.text != s) name.text = s;
        }
        var sl = l[Mathf.Clamp(sel, 0, l.Count - 1)]; oddName.text = sl.name; string why = Oddities.Why(sl); oddHint.text = why ?? sl.how; oddHint.color = why != null ? new Color(1, .6f, .5f) : new Color(1, 1, 1, .85f);
    }
}

// Hold Z: what you have; wheel, arrows or numbers choose; let go: it is used.
public static class OddWheel
{
    public static bool Open { get; private set; } static float held, rep; static int sel; static List<Odd> list = new List<Odd>(); static Game G => Game.I; public static string Chosen => Open && list.Count > 0 ? list[Mathf.Clamp(sel, 0, list.Count - 1)].id : null;
    public static bool ctlZ;      // the automated test holds the key
    static bool Can => G.started && !G.menu && !G.paused && !G.mapOpen && !G.busy && !G.hud.Talking && !Phone.IsOpen && !G.player.IsDown && !G.rig.overrideOn;
    public static void Step(int d) { if (!Open || list.Count == 0) return; sel = ((sel + d) % list.Count + list.Count) % list.Count; Sfx.Play(Sfx.Click, .3f, 1.3f); }
    public static void Tick()
    {
        var k = Keyboard.current; bool z = ctlZ || k != null && k.zKey.isPressed; float u = Time.unscaledDeltaTime; if (!Can) { if (Open) Close(false); held = 0; return; }
        if (z) { held += u; if (!Open && held > .12f) { list = Oddities.Mine; if (list.Count == 0) { if (held < .12f + u * 1.5f) { G.hud.Toast("NOTHING STRANGE IN YOUR POCKETS", new Color(.8f, .65f, 1)); } return; } Open = true; sel = Mathf.Max(0, list.FindIndex(o => o.id == Oddities.last)); Sfx.Play(Sfx.Click, .35f, .9f); } }
        else { if (Open) Close(held > .2f); held = 0; }
        if (!Open) return; if (k != null) { if (k.rightArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) Step(1); if (k.leftArrowKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) Step(-1); for (int i = 0; i < 9; i++) if (k[Key.Digit1 + i].wasPressedThisFrame && i < list.Count) { sel = i; Sfx.Play(Sfx.Click, .3f, 1.3f); } if (k.backspaceKey.wasPressedThisFrame) { Close(false); held = -99; return; } } var m = Mouse.current; if (m != null && G.MouseFree) { float w = m.scroll.ReadValue().y; rep -= u; if (Mathf.Abs(w) > .01f && rep <= 0) { rep = .06f; Step(w > 0 ? -1 : 1); } if (m.rightButton.wasPressedThisFrame) { Close(false); held = -99; return; } }
        G.hud.OddWheelDraw(true, list, sel);
    }
    static void Close(bool use) { if (!Open) return; Open = false; G.hud.OddWheelDraw(false, null, 0); if (!use || list.Count == 0) return; var o = list[Mathf.Clamp(sel, 0, list.Count - 1)]; if (!Oddities.Use(o.id, out var why)) G.hud.Toast(why.ToUpperInvariant(), new Color(1, .6f, .5f)); }
    // keys the rest of the game must leave alone while it is open
    public static bool Takes(Key key) => Open && (key == Key.UpArrow || key == Key.DownArrow || key == Key.LeftArrow || key == Key.RightArrow || key >= Key.Digit1 && key <= Key.Digit9);
}

// Draws the bars and the wheel after everybody has moved; the tattoo is drawn here as well.
[DefaultExecutionOrder(312)]
public class OddHost : MonoBehaviour
{
    static OddHost me; static readonly List<Renderer> lines = new List<Renderer>(); static Material ink; static HumanBody inked; public static void Ensure() { if (!me && Game.I) me = Game.I.gameObject.AddComponent<OddHost>(); }
    void LateUpdate()
    {
        var G = Game.I; if (!G || !G.hud || !G.player || !G.ready) return; bool show = G.started && !G.menu && !G.busy; OddWheel.Tick(); G.hud.OddTick(show && !G.paused && !G.mapOpen); Ink();
    }
    // thin lines round both forearms: invisible by day, a faint violet at night, red when somebody lies
    static void Ink()
    {
        var G = Game.I; bool has = Oddities.Has("ink"); var b = G.player.body; if (!has || !b) { foreach (var r in lines) if (r) Destroy(r.gameObject); lines.Clear(); inked = null; return; }
        if (inked != b || lines.Count == 0 || !lines[0]) { foreach (var r in lines) if (r) Destroy(r.gameObject); lines.Clear(); inked = b; if (!ink) ink = Mats.Additive(new Color(.6f, .3f, 1, 0)); foreach (var s in new[] { "L", "R" }) { var f = b.Bone("forearm." + s); var h = b.Bone("hand." + s); if (!f || !h) continue; var d = h.position - f.position; var m = new MB(); for (int i = 0; i < 5; i++) { float k = .25f + i * .14f, r = Mathf.Lerp(.052f, .036f, k); m.Ring(new Vector3(0, d.magnitude * k, 0), Vector3.right, Vector3.forward, r, i % 2 == 0 ? .006f : .003f, 14); } var g = m.Build("ink", ink, null, false); g.layer = Game.LPlayer; g.transform.SetPositionAndRotation(f.position, Quaternion.FromToRotation(Vector3.up, d.normalized)); g.transform.SetParent(f, true); lines.Add(g.GetComponent<Renderer>()); } }
        float n = G.night; bool it = Oddities.itch > 0; var c = it ? new Color(2.4f, .25f, .15f, .9f) * (.6f + .4f * Mathf.Sin(Time.time * 14)) : new Color(.9f, .45f, 1.7f, .55f) * n; bool on = it || n > .08f; foreach (var r in lines) if (r && r.enabled != on) r.enabled = on; if (on) ink.SetColor("_BaseColor", c);
    }
}
