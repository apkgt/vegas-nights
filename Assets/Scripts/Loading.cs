using UnityEngine;
using UnityEngine.UI;

// Shown from the first frame while the city is being built.
public class Loading : MonoBehaviour
{
    Image fill; Text what, tip; CanvasGroup group; float shown, target, gone; bool done;
    static readonly string[] TIPS = { "Press M for the map. Click anywhere on it for a route.", "Press P to take out your phone.", "Somewhere in the city a very rare car is hidden. The map shows the rumour.", "The police give up if nobody sees you for long enough.", "Look at somebody and press Y to talk to them.", "Six stars is not the army's problem any more.", "Aim at a clerk to rob a store. Some of them fight back.", "Call 911 if a car is on fire. Or if you set it on fire.", "Friends come when you call. So do enemies, without calling.", "Hold Q in the roadster to lift off." };
    public static Loading Show(Font display, Font body)
    {
        var go = new GameObject("Loading"); var l = go.AddComponent<Loading>(); var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 100; var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f; l.group = go.AddComponent<CanvasGroup>();
        Image I(Transform p, Color c, Vector2 a, Vector2 b, Vector2 pos, Vector2 size) { var g = new GameObject("i", typeof(RectTransform)); g.transform.SetParent(p, false); var r = (RectTransform)g.transform; r.anchorMin = a; r.anchorMax = b; r.anchoredPosition = pos; r.sizeDelta = size; var i = g.AddComponent<Image>(); i.color = c; i.raycastTarget = false; return i; }
        Text T(Transform p, string s, Font f, int size, Color c, Vector2 a, Vector2 pos, TextAnchor al) { var g = new GameObject("t", typeof(RectTransform)); g.transform.SetParent(p, false); var r = (RectTransform)g.transform; r.anchorMin = r.anchorMax = a; r.anchoredPosition = pos; r.sizeDelta = new Vector2(1600, 400); var t = g.AddComponent<Text>(); t.font = f; t.fontSize = size; t.color = c; t.text = s; t.alignment = al; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false; return t; }
        I(go.transform, new Color(.03f, .02f, .06f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero); for (int i = 0; i < 26; i++) { float k = i / 25f; I(go.transform, new Color(.55f, .12f, .42f, .035f * (1 - k)), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 6 + i * 14), new Vector2(0, 14)); }
        var t1 = T(go.transform, "VEGAS", display, 220, new Color(1, .82f, .48f), new Vector2(.5f, .5f), new Vector2(0, 110), TextAnchor.MiddleCenter); var o = t1.gameObject.AddComponent<Outline>(); o.effectColor = new Color(1, .3f, .55f, .5f); o.effectDistance = new Vector2(4, -4); T(go.transform, "N  I  G  H  T  S", display, 76, new Color(1f, .25f, .56f), new Vector2(.5f, .5f), new Vector2(0, -36), TextAnchor.MiddleCenter);
        var bar = I(go.transform, new Color(1, 1, 1, .14f), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(900, 8)); l.fill = I(bar.transform, new Color(1, .82f, .48f), new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(0, 8)); l.fill.rectTransform.pivot = new Vector2(0, .5f);
        l.what = T(go.transform, "Waking up the city", body, 24, new Color(1, 1, 1, .85f), new Vector2(.5f, 0), new Vector2(0, 186), TextAnchor.MiddleCenter); l.tip = T(go.transform, TIPS[Random.Range(0, TIPS.Length)], body, 22, new Color(1, 1, 1, .6f), new Vector2(.5f, 0), new Vector2(0, 96), TextAnchor.MiddleCenter); return l;
    }
    public void Step(float k, string text) { target = k; what.text = text; shown = Mathf.Max(shown, k - .06f); fill.rectTransform.sizeDelta = new Vector2(900 * shown, 8); }
    public void Done() { done = true; target = 1; }
    void Update() { shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 1.5f); fill.rectTransform.sizeDelta = new Vector2(900 * shown, 8); if (!done || shown < .999f) return; gone += Time.unscaledDeltaTime; group.alpha = 1 - Mathf.Clamp01((gone - .15f) / .7f); if (gone > .9f) Destroy(gameObject); }
}
