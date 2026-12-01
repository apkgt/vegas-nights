using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Subtitles and conversations: Say() shows a line for a while, Talk() offers up to four answers (1-4, or arrows and Enter).
public partial class Hud
{
    GameObject talkPanel, subPanel; Text talkName, talkLine, subName, subLine; readonly Text[] talkOpt = new Text[4]; readonly Image[] talkBox = new Image[4]; List<(string label, Action act)> talkOpts; int talkSel; float subT, talkAt; Action talkClose; readonly Queue<(string who, string text, float t)> subs = new Queue<(string, string, float)>(); readonly List<(Image box, Text a, Text b)> notes = new List<(Image, Text, Text)>();
    public bool Talking => talkPanel && talkPanel.activeSelf; public string TalkLine => Talking ? talkLine.text : null; public int TalkCount => talkOpts == null ? 0 : talkOpts.Count;

    void BuildTalk()
    {
        var sp = Img(gameRoot.transform, round, new Color(0, 0, 0, .58f), new Vector2(.5f, 0), new Vector2(0, 92), new Vector2(980, 84), Image.Type.Sliced); subPanel = sp.gameObject; subName = T(sp.transform, "", fb, 20, TextAnchor.UpperCenter, GOLD, new Vector2(.5f, 1), new Vector2(0, -8), new Vector2(940, 26), false); subName.fontStyle = FontStyle.Bold; subLine = T(sp.transform, "", fb, 25, TextAnchor.MiddleCenter, Color.white, new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(940, 50), false); subLine.horizontalOverflow = HorizontalWrapMode.Wrap; subPanel.SetActive(false);
        var tp = Img(gameRoot.transform, round, new Color(.04f, .04f, .055f, .93f), new Vector2(.5f, 0), new Vector2(0, 92), new Vector2(900, 330), Image.Type.Sliced); talkPanel = tp.gameObject; talkName = T(tp.transform, "", fd, 34, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(32, -20), new Vector2(820, 40), false); talkLine = T(tp.transform, "", fb, 25, TextAnchor.UpperLeft, Color.white, new Vector2(0, 1), new Vector2(32, -64), new Vector2(836, 70), false); talkLine.horizontalOverflow = HorizontalWrapMode.Wrap;
        for (int i = 0; i < 4; i++) { talkBox[i] = Img(tp.transform, round, new Color(1, 1, 1, .08f), new Vector2(0, 1), new Vector2(24, -140 - i * 46), new Vector2(852, 42), Image.Type.Sliced); talkOpt[i] = T(talkBox[i].transform, "", fb, 23, TextAnchor.MiddleLeft, Color.white, new Vector2(0, .5f), new Vector2(18, 0), new Vector2(820, 40), false); }
        talkPanel.SetActive(false);
        for (int i = 0; i < 3; i++) { var b = Img(gameRoot.transform, round, new Color(.05f, .05f, .07f, .88f), new Vector2(0, 0), new Vector2(40, 436 + i * 92), new Vector2(400, 82), Image.Type.Sliced); var a = T(b.transform, "", fb, 20, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(20, -12), new Vector2(360, 26), false); a.fontStyle = FontStyle.Bold; var c = T(b.transform, "", fb, 19, TextAnchor.UpperLeft, new Color(1, 1, 1, .92f), new Vector2(0, 1), new Vector2(20, -38), new Vector2(362, 44), false); c.horizontalOverflow = HorizontalWrapMode.Wrap; c.verticalOverflow = VerticalWrapMode.Truncate; b.gameObject.SetActive(false); notes.Add((b, a, c)); }
    }
    // a line of speech; several in a row are shown one after the other
    public void Say(string who, string text, float seconds = 0) { subs.Enqueue((who, text, seconds > 0 ? seconds : 1.8f + text.Length * .055f)); }
    public bool Speaking => subT > 0 || subs.Count > 0; public void ClearSubs() { if (subT > 0) Voice.Hush(); subs.Clear(); subT = 0; if (subPanel) subPanel.SetActive(false); }
    public void Talk(string who, string line, List<(string label, Action act)> options, Action onClose = null)
    {
        talkOpts = options ?? new List<(string, Action)>(); if (talkOpts.Count == 0) talkOpts.Add(("Bye", null)); talkSel = 0; talkClose = onClose; talkName.text = who; talkLine.text = line; talkPanel.SetActive(true); talkAt = Time.unscaledTime; ClearSubs(); Prompt(null); DrawTalk(); Voice.Line(who, line);
    }
    public void EndTalk() { if (!Talking) return; talkPanel.SetActive(false); Voice.Hush(); var c = talkClose; talkClose = null; talkOpts = null; c?.Invoke(); }
    public void PickTalk(int i) { if (!Talking || i < 0 || i >= talkOpts.Count) return; var a = talkOpts[i].act; talkPanel.SetActive(false); var c = talkClose; talkClose = null; Sfx.Play(Sfx.Click, .5f); a?.Invoke(); if (!Talking) c?.Invoke(); }
    void DrawTalk() { for (int i = 0; i < 4; i++) { bool on = i < talkOpts.Count; talkBox[i].gameObject.SetActive(on); if (!on) continue; talkOpt[i].text = $"<b>{i + 1}</b>   {talkOpts[i].label}"; talkBox[i].color = i == talkSel ? new Color(1, .82f, .48f, .28f) : new Color(1, 1, 1, .08f); } var r = ((RectTransform)talkPanel.transform); r.sizeDelta = new Vector2(900, 152 + Mathf.Min(4, talkOpts.Count) * 46); }
    void TalkTick(float dt)
    {
        for (int i = Notify.items.Count - 1; i >= 0; i--) { Notify.items[i].t -= dt; if (Notify.items[i].t <= 0) Notify.items.RemoveAt(i); }
        for (int i = 0; i < notes.Count; i++) { int k = Notify.items.Count - 1 - i; bool on = k >= 0; if (notes[i].box.gameObject.activeSelf != on) notes[i].box.gameObject.SetActive(on); if (!on) continue; var it = Notify.items[k]; notes[i].a.text = it.title; notes[i].a.color = it.color; notes[i].b.text = it.text; notes[i].box.rectTransform.anchoredPosition = new Vector2(40 - Mathf.Clamp01(it.t - 5.2f) * 900 - Mathf.Clamp01(.3f - it.t) * 900, 436 + i * 92); }
        if (subT > 0) { subT -= dt; if (subT <= 0) subPanel.SetActive(false); } if (subT <= 0 && subs.Count > 0 && !Talking) { var s = subs.Dequeue(); subT = Mathf.Max(s.t, Voice.Line(s.who, s.text) + .25f); subName.text = s.who; subLine.text = s.text; subPanel.SetActive(true); }
        if (!Talking) return; var k2 = Keyboard.current; if (k2 == null || Time.unscaledTime - talkAt < .15f || Game.I.paused) return;
        if (k2.downArrowKey.wasPressedThisFrame) { talkSel = (talkSel + 1) % talkOpts.Count; DrawTalk(); } if (k2.upArrowKey.wasPressedThisFrame) { talkSel = (talkSel - 1 + talkOpts.Count) % talkOpts.Count; DrawTalk(); }
        if (k2.enterKey.wasPressedThisFrame || k2.numpadEnterKey.wasPressedThisFrame) PickTalk(talkSel); else if (k2.digit1Key.wasPressedThisFrame) PickTalk(0); else if (k2.digit2Key.wasPressedThisFrame) PickTalk(1); else if (k2.digit3Key.wasPressedThisFrame) PickTalk(2); else if (k2.digit4Key.wasPressedThisFrame) PickTalk(3); else if (k2.backspaceKey.wasPressedThisFrame) EndTalk();
    }
}
