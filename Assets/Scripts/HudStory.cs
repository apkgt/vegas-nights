using UnityEngine;
using UnityEngine.UI;

// The objective line of story missions.
public partial class Hud
{
    GameObject objPanel; Text objText, objExtra; string objShown;
    void BuildStory() { var b = Img(gameRoot.transform, round, new Color(0, 0, 0, .55f), new Vector2(.5f, 1), new Vector2(0, -78), new Vector2(760, 62), Image.Type.Sliced); objPanel = b.gameObject; objText = T(b.transform, "", fb, 24, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, .5f), new Vector2(0, 0), new Vector2(740, 56), false); objText.supportRichText = true; objText.horizontalOverflow = HorizontalWrapMode.Wrap; objPanel.SetActive(false); }
    void StoryTick()
    {
        string s = Story.On && !string.IsNullOrEmpty(Story.Objective) ? Story.Objective + (string.IsNullOrEmpty(Story.Extra) ? "" : $"   <color=#ffd25a>{Story.Extra}</color>") : ""; if (s == objShown) return; objShown = s; objPanel.SetActive(s != ""); objText.text = s; if (s != "") objPanel.GetComponent<RectTransform>().sizeDelta = new Vector2(Mathf.Clamp(120 + s.Length * 11, 420, 1000), s.Length > 84 ? 88 : 62);
    }
}
