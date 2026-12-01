using UnityEngine;
using UnityEngine.UI;

// Animated casino billboard built from a world-space canvas. Brightness is pushed above 1 at night so bloom picks it up.
public class LedScreen : MonoBehaviour
{
    static readonly string[] MSGS = { "JACKPOT", "777", "LIVE TONIGHT", "BUFFET $19", "SLOTS", "POKER", "$1,000,000", "SHOW 9PM", "WIN BIG", "BLACKJACK", "ROULETTE", "OPEN 24/7" };
    public string title; Image bg; Image[] bars; Text big; Material mat; float timer, phase, hue; int msg;
    public static Font displayFont;

    public static LedScreen Create(Transform parent, Vector3 pos, Quaternion rot, float w, float h, string title)
    {
        var go = new GameObject("LED " + title); go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localRotation = rot;
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(w * 20, h * 20); go.transform.localScale = Vector3.one * .05f;
        var s = go.AddComponent<LedScreen>(); s.title = title;
        s.mat = new Material(Shader.Find("UI/Default"));
        s.bg = World.UIImage(go.transform, "bg", s.mat, Vector2.zero, Vector2.one);
        s.bars = new Image[6];
        for (int i = 0; i < 6; i++) s.bars[i] = World.UIImage(go.transform, "bar", s.mat, new Vector2(0, i / 6f), new Vector2(1, (i + 1) / 6f));
        s.big = World.UIText(go.transform, title, displayFont, Mathf.Clamp((int)(w * 7), 20, 90), s.mat, TextAnchor.MiddleCenter);
        s.phase = Random.value * 20; s.hue = Random.value; s.msg = Random.Range(0, MSGS.Length);
        s.bg.color = Color.HSVToRGB(s.hue, .9f, .3f); foreach (var b in s.bars) b.color = new Color(0, 0, 0, 0); s.big.text = title.Replace(' ', '\n');
        return s;
    }

    public void SetBright(float k) { if (mat) mat.color = new Color(k, k, k, 1); }

    void Update()
    {
        timer -= Time.deltaTime; if (timer > 0) return; timer = .1f;
        var cam = Camera.main; if (cam && (cam.transform.position - transform.position).sqrMagnitude > 450 * 450) { timer = 1; return; }
        float t = Time.time + phase; int scene = (int)(t / 3.2f) % 4; float k = (t / 3.2f) % 1f;
        float h0 = (hue + t * .05f) % 1f;
        bg.color = Color.HSVToRGB(h0, .9f, scene == 3 ? .1f : .3f);
        for (int i = 0; i < bars.Length; i++)
        {
            bool on = scene == 3 || scene == 2;
            float hh = (h0 + i * .08f + (scene == 3 ? t * .6f : 0)) % 1f;
            bars[i].color = on ? Color.HSVToRGB(hh, 1f, scene == 3 ? (Mathf.Sin(t * 6 + i) * .5f + .5f) : .25f) : new Color(0, 0, 0, 0);
        }
        switch (scene)
        {
            case 0: big.text = title.Replace(' ', '\n'); big.color = Color.white; break;
            case 1: big.text = MSGS[(msg + (int)(t / 12.8f)) % MSGS.Length]; big.color = new Color(1f, .85f, .3f); break;
            case 2: big.text = k < .6f ? $"{Random.Range(1, 10)} {Random.Range(1, 10)} {Random.Range(1, 10)}" : "7 7 7"; big.color = new Color(1f, .3f, .4f); break;
            default: big.text = "WIN"; big.color = Color.white; break;
        }
    }
}
