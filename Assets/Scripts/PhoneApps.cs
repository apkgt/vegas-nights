using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// The pages of all the apps except the social one and the camera.
public class HomePage : PhonePage
{
    public override bool Wall => true; public override float Top => 0; public override Color Accent => Color.white;
    public override bool Digit(char c) { int i = c == '0' ? 9 : c - '1'; if (i < 0 || i >= Phone.APPS.Length) return false; Phone.Launch(Phone.APPS[i].id); return true; }
    static int Badges(string id) => id == "messages" ? Contacts.Unread : id == "phone" ? PhoneCall.missed : id == "yowl" ? Yowl.news : 0;
    public override void Draw()
    {
        var G = Game.I; Fixed(true); Box(14, 46, W - 28, 100, new Color(0, 0, 0, .36f), 26); string t = Clock(G.timeOfDay); int sp = t.IndexOf(' '); Txt(t.Substring(0, sp), 30, 54, 160, 50, INK); Txt(t.Substring(sp + 1), 32 + Width(t.Substring(0, sp), 50, false), 84, 40, 17, A(INK, .8f)); Txt(System.DateTime.Now.ToString("dddd, d MMMM", System.Globalization.CultureInfo.InvariantCulture), 31, 113, 190, 15, A(INK, .85f));
        bool ufo = Aliens.presence > .3f; int deg = Mathf.RoundToInt(32 + 8 * Mathf.Sin((G.timeOfDay - 9) / 24 * 2 * Mathf.PI)); Ico(ufo ? "saucer" : G.night > .55f ? "moon" : "sun", W - 56, 82, 38, ufo ? GREEN : G.night > .55f ? Hex("cfd8ff") : GOLD); Mid(ufo ? "Invasion" : deg + "°", W - 96, 112, 80, 16, INK, true);
        // four in a row; the more rows there are, the closer they stand
        int rows = (Phone.APPS.Length + 3) / 4; float rh = rows <= 3 ? 97 : rows == 4 ? 82 : 70, ic = rows <= 3 ? 60 : rows == 4 ? 52 : 44, lh = rows <= 4 ? 13 : 11; for (int i = 0; i < Phone.APPS.Length; i++)
        {
            var a = Phone.APPS[i]; float cx = 49.5f + i % 4 * 71, y = 160 + i / 4 * rh, h2 = ic / 2; L.Icon(PhoneArt.App(a.id), cx, y + h2, ic, Color.white); Mid(a.name, cx - 34.5f, y + ic + 3.2f, 71, (int)lh, new Color(0, 0, 0, .65f), true); Mid(a.name, cx - 35.5f, y + ic + 2, 71, (int)lh, INK, true); Badge(cx + h2 - 5, y + 5, Badges(a.id)); Item("app." + a.id, cx - h2 - 3, y - 3, ic + 6, ic + 6, (int)h2 + 3, () => Phone.Launch(a.id));
        }
        // under the apps: the balance, or whatever is being brought to you
        float wy = 160 + rows * rh + (rows <= 3 ? 4 : -2), wh = rows <= 3 ? 50 : 42; var jobs = Deliveries; bool job = jobs.Count > 0; Box(14, wy, W - 28, wh, new Color(0, 0, 0, .36f), 18); if (job) { Ico(jobs[0].icon, 38, wy + wh / 2, 20, jobs[0].c); Txt(jobs[0].name, 60, wy + wh / 2 - 19, 220, 14, INK, true); Txt(jobs[0].status, 60, wy + wh / 2, 222, 13, A(INK, .85f)); if (jobs.Count > 1) Badge(W - 32, wy + 14, jobs.Count); } else { Txt("Balance", 32, wy + wh / 2 - 9, 100, 14, A(INK, .75f)); Right(G.money >= 10000000 ? "$" + (G.money / 1000000) + "M" : "$" + G.money.ToString("N0"), W - 32, wy + wh / 2 - 14, 180, 22, INK, true); } Item("widget", 14, wy, W - 28, wh, 18, () => Phone.Launch(job ? jobs[0].app : "wallet"));
        // the last thing that happened
        Contact from = null; foreach (var c in Contacts.all) if (c.unread > 0 && c.messages.Count > 0 && (from == null || c.unread > from.unread)) from = c; bool buzz = from == null && Yowl.lastBuzz != null; float ly = wy + wh + 10, lhh = Mathf.Clamp(612 - ly, 62, 104), tx = ly + (lhh > 90 ? 16 : 8); int ln = lhh > 96 ? 3 : lhh > 76 ? 2 : 1; Box(14, ly, W - 28, lhh, new Color(0, 0, 0, .36f), 22); float my = ly + lhh / 2;
        if (from != null) { Avatar(from.name, from.color, 48, my, 42); Txt(from.name, 78, tx, 200, 16, INK, true); { string txt = "Photo"; for (int i = from.messages.Count - 1; i >= 0; i--) if (!from.messages[i].mine) { txt = from.messages[i].text ?? txt; break; } Para(Short(txt, 15, 200, ln), 78, tx + 22, 206, 15, A(INK, .85f)); } Item("last", 18, ly + 3, W - 36, lhh - 6, 20, () => Phone.Push(new ThreadPage(from))); }
        else if (buzz) { L.Icon(PhoneArt.App("yowl"), 48, my, 44, Color.white); Txt("Yowl", 78, tx, 200, 16, INK, true); Para(Short(Yowl.lastBuzz, 15, 200, ln), 78, tx + 22, 206, 15, A(INK, .85f)); Item("last", 18, ly + 3, W - 36, lhh - 6, 20, () => Phone.Launch("yowl")); }
        else { Ico("star", 48, my, 34, GOLD); Txt(PhoneCam.photos.Count == 0 ? "Say cheese" : "All quiet", 78, tx, 200, 16, INK, true); Para(Short(PhoneCam.photos.Count == 0 ? "Take your first photo and howl about it on Yowl." : "No news. Around here that never lasts.", 15, 200, ln), 78, tx + 22, 206, 15, A(INK, .85f)); Item("last", 18, ly + 3, W - 36, lhh - 6, 20, () => Phone.Launch(PhoneCam.photos.Count == 0 ? "camera" : "yowl")); }
    }
    // everything that is on its way to you, whoever sends it
    static List<(string icon, string name, string status, Color c, string app)> Deliveries { get { var l = new List<(string, string, string, Color, string)>(); if (Arms.Line != null) l.Add(("send", Arms.NAME, Arms.Line, Arms.ACC, "arms")); foreach (var o in Market.orders) if (o.Live) l.Add((o.express ? "send" : "box", o.name, Market.Status(o), PhoneMarket.TEAL, "neap")); foreach (var j in StoreWorld.Jobs) l.Add((j.icon, j.name, j.status, Store.ACC, "store")); return l; } }
    // cuts a text so that it fills at most n lines
    public static string Short(string s, int size, float w, int n) { if (string.IsNullOrEmpty(s)) return ""; float max = size * 1.22f * n + 4; if (Tall(s, size, w) <= max) return s; int k = s.Length; while (k > 6 && Tall(s.Substring(0, k) + "…", size, w) > max) k -= 5; return s.Substring(0, Mathf.Max(1, k)).TrimEnd() + "…"; }
    public static string Status(Contact c)
    {
        string s = null; if (c.status != null) try { s = c.status(); } catch (Exception x) { Debug.LogException(x); } if (!string.IsNullOrEmpty(s)) return s; if (c.dead) return "No longer with us"; if (c.kind == "service" || c.kind == "shop") return "Available"; if (c.love >= 60) return "Sweetheart"; if (c.love >= 25) return "Dating";
        return c.relation >= 60 ? "Close friend" : c.relation >= 20 ? "Friend" : c.relation > -20 ? "Acquaintance" : c.relation > -60 ? "Holds a grudge" : "Wants you gone";
    }
    public static bool Service(Contact c) => c.kind == "service" || c.kind == "shop";
    public static void Row(Contact c, float y, Action act, string sub = null, int badge = 0, string key = null)
    {
        Avatar(c.name, c.color, 40, y + 31, 44, c.dead); float w = W - 74 - (badge != 0 ? 60 : 40); Txt(c.name, 74, y + 11, w, 18, INK, true); Txt(sub ?? Status(c), 74, y + 34, w, 15, DIM); if (badge > 0) Badge(W - 36, y + 43, badge); else if (badge < 0) { } else if (Service(c)) Ico(c.id == "police" ? "shield" : c.id == "ambulance" ? "medic" : c.id == "fire" ? "flame" : "star", W - 34, y + 31, 18, FAINT); else if (c.relation < -20) Ico("skull", W - 34, y + 31, 20, RED); else if (c.love >= 25 || c.relation >= 40) Ico("heart", W - 34, y + 31, 20, PINK); else Ico("chev", W - 34, y + 31, 15, FAINT);
        Item(key ?? c.id, 8, y, W - 16, 62, 16, act);
    }
}

// Phone: contacts, recent calls, dial pad.
public class DialerPage : PhonePage
{
    int tab; string num = ""; public DialerPage(int tab = 0) { this.tab = tab; } public override float Bottom => TABS; public override float Top => tab == 2 ? 40 : 92; public override Color Accent => GREEN;
    void Go(int t) { tab = t; sel = 0; selKey = null; scroll = scrollTo = 0; fresh = true; if (t == 1) PhoneCall.missed = 0; Dirty(); }
    public override bool Side(int d) { int t = Mathf.Clamp(tab + d, 0, 2); if (t == tab) return false; Phone.Tap(); Go(t); return true; }
    public override bool Digit(char c) { if (tab != 2) { Go(2); } if (num.Length < 14) num += c; Phone.Beep(PhoneArt.Tone(c), .5f); selKey = "call"; Dirty(); return true; }
    public override bool Erase() { if (tab != 2 || num.Length == 0) return false; num = num.Substring(0, num.Length - 1); Dirty(); return true; }
    public override void Draw()
    {
        if (tab == 0)
        {
            Header("Contacts"); float y = 0; var list = new List<Contact>(); foreach (var c in Contacts.all) if (!c.hidden) list.Add(c); if (list.Count == 0) Empty("people", "Nobody yet", "People you meet and services you use end up in here.");
            list.Sort((a, b) => { int k = HomePage.Service(a).CompareTo(HomePage.Service(b)); return k != 0 ? k : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase); }); int sec = -1;
            foreach (var c in list) { int s = HomePage.Service(c) ? 1 : 0; if (s != sec) { sec = s; Txt(s == 1 ? "SERVICES" : "PEOPLE", 20, y + 6, 200, 13, FAINT, true); y += 28; } var cc = c; if (Near(y, 62)) HomePage.Row(c, y, () => Phone.Push(new ContactPage(cc))); else Item(c.id, 8, y, W - 16, 62, 16, () => Phone.Push(new ContactPage(cc))); y += 64; }
            contentH = y + 12;
        }
        else if (tab == 1)
        {
            Header("Recents"); float y = 0; if (PhoneCall.recents.Count == 0) Empty("clock", "No calls yet", "Calls you make and miss show up here."); int i = 0;
            foreach (var r in PhoneCall.recents) { var rr = r; var col = r.kind == 2 ? RED : INK; Avatar(r.name, r.color, 40, y + 31, 44); Txt(r.name, 74, y + 11, 176, 18, col, true); Txt((r.kind == 0 ? "Outgoing" : r.kind == 1 ? "Incoming" : r.kind == 2 ? "Missed" : "No answer") + (r.number != r.name ? "  " + r.number : ""), 74, y + 34, 170, 14, DIM); Right(Ago(r.hour), W - 20, y + 12, 60, 14, DIM); Ico(r.kind == 0 || r.kind == 3 ? "out" : "in", W - 30, y + 42, 14, r.kind == 2 ? RED : GREEN); Item("r" + i++, 8, y, W - 16, 62, 16, () => { var c = r.id != null ? Contacts.Get(rr.id) : null; if (c != null) PhoneCall.Start(c); else PhoneCall.Dial(rr.number); }); y += 64; }
            contentH = y + 12;
        }
        else
        {
            Mid(num.Length == 0 ? "Dial a number" : Fmt(num), 16, 16, W - 32, num.Length > 11 ? 26 : 32, num.Length == 0 ? FAINT : INK); string match = null; foreach (var c in Contacts.all) if (!c.hidden && num.Length >= 3 && PhoneCall.Number(c).Replace("-", "").EndsWith(num) && num != "911") match = c.name; Mid(match ?? (num == "911" ? "Emergency" : ""), 16, 62, W - 32, 15, num == "911" ? RED : GREEN, true);
            const string K = "123456789*0#"; string[] sub = { "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "", "+", "" };
            for (int i = 0; i < 12; i++) { char ch = K[i]; float cx = W / 2 + (i % 3 - 1) * 90, cy = 134 + i / 3 * 84; Box(cx - 36, cy - 36, 72, 72, CARD, 36); L.Text(ch.ToString(), cx - 36, cy - 30, 72, 40, 31, INK, TextAnchor.MiddleCenter, false, false); L.Text(sub[i], cx - 36, cy + 9, 72, 16, 12, DIM, TextAnchor.MiddleCenter, true, false); Item("k" + ch, cx - 36, cy - 36, 72, 72, 36, () => { if (num.Length < 14) num += ch; Phone.Beep(PhoneArt.Tone(ch), .5f); }); }
            Box(W / 2 - 36, 434, 72, 72, GREEN, 36); Ico("call", W / 2, 470, 34, Color.white); Item("call", W / 2 - 36, 434, 72, 72, 36, () => { if (num.Length > 0) { PhoneCall.Dial(num); num = ""; } else if (PhoneCall.recents.Count > 0) num = PhoneCall.recents[0].number.Replace("-", ""); });
            if (num.Length > 0) { Ico("erase", W / 2 + 90, 470, 30, DIM); Item("erase", W / 2 + 62, 442, 56, 56, 20, () => Erase()); } contentH = 514;
        }
        Tabs("t", new[] { ("people", "Contacts"), ("clock", "Recents"), ("dialer", "Keypad") }, tab, GREEN, Go, 1, tab == 1 ? 0 : PhoneCall.missed);
    }
    static string Fmt(string n) => n.Length > 6 && n.Length <= 10 && n.IndexOfAny(new[] { '*', '#' }) < 0 ? n.Length <= 7 ? n.Substring(0, 3) + "-" + n.Substring(3) : n.Substring(0, 3) + "-" + n.Substring(3, 3) + "-" + n.Substring(6) : n;
}

// One contact: call, text, whatever else this person offers.
public class ContactPage : PhonePage
{
    readonly Contact c; public ContactPage(Contact c) { this.c = c; } public override float Top => 0; public override Color Accent => GREEN;
    public override void Draw()
    {
        Box(0, 0, W, 290, A(c.color, .55f), 0, PhoneArt.Fade); Avatar(c.name, c.color, W / 2, 112, 104, c.dead); Mid(c.name, 16, 174, W - 32, 26, INK, true); Mid(HomePage.Status(c), 16, 207, W - 32, 16, A(INK, .85f)); Mid(PhoneCall.Number(c), 16, 230, W - 32, 14, DIM);
        Round("call", "Call", "call", 56, 266, GREEN, () => PhoneCall.Start(c)); Round("text", "Text", "bubble", W / 2, 266, BLUE, () => Phone.Push(new ThreadPage(c))); Round("pic", "Send photo", "photo", W - 56, 266, ORANGE, () => { if (PhoneCam.photos.Count > 0) { PhoneTexts.SendPhoto(c, PhoneCam.photos[0]); Phone.Push(new ThreadPage(c)); } else Phone.Launch("camera"); }); float y = 362;
        if (!HomePage.Service(c)) { PeoplePage.Meter(c, 24, y, W - 48); y += 60; }
        List<(string label, Action act)> o = null; if (c.options != null && !c.dead) try { o = c.options(c); } catch (Exception x) { Debug.LogException(x); }
        if (o != null) for (int i = 0; i < o.Count; i++) { var a = o[i].act; Button("o" + i, o[i].label, 16, y, W - 32, 48, CARD2, () => { try { a?.Invoke(); } catch (Exception x) { Debug.LogException(x); } }); y += 56; }
        contentH = y + 22;
    }
    static void Round(string key, string label, string icon, float cx, float y, Color col, Action act) { Box(cx - 29, y, 58, 58, col, 29); Ico(icon, cx, y + 29, 27, Color.white); Mid(label, cx - 48, y + 63, 96, 14, A(INK, .9f)); Item(key, cx - 29, y, 58, 58, 29, act); }
}

// A call going on.
public class CallPage : PhonePage
{
    UnityEngine.UI.Image r0, r1; public override float Top => 0; public override float Bottom => PhoneCall.phase == 4 ? 190 : 110; public override Color Back => Color.Lerp(PhoneCall.color, new Color(.02f, .025f, .04f), .80f); public override Color Accent => Color.white;
    public override bool Erase() { PhoneCall.HangUp(); return true; }
    public override bool Digit(char ch) { PhoneCall.Choose(ch - '1'); return true; }
    public override void Draw()
    {
        r0 = r1 = null; Box(0, 0, W, 330, A(PhoneCall.color, .50f), 0, PhoneArt.Fade); bool live = PhoneCall.phase == 2, ring = PhoneCall.phase == 1 || PhoneCall.phase == 4; bool small = live && PhoneCall.opts.Count > 2; float cy = small ? 104 : 168, d = small ? 84 : 120; if (ring) { r0 = Box(W / 2 - 60, cy - 60, 120, 120, A(Color.white, .14f), 60); r1 = Box(W / 2 - 60, cy - 60, 120, 120, A(Color.white, .14f), 60); }
        Avatar(PhoneCall.name, PhoneCall.color, W / 2, cy, d); float y = cy + d / 2 + 16; Mid(PhoneCall.name, 14, y, W - 28, 27, INK, true); y += 36; bool bad = PhoneCall.phase == 3; Mid(PhoneCall.state ?? "", 14, y, W - 28, 17, bad ? Hex("ffb3b8") : A(INK, .82f)); y += 30; if (PhoneCall.number != null && PhoneCall.number != PhoneCall.name && !live) { Mid(PhoneCall.number, 14, y, W - 28, 14, A(INK, .55f)); y += 26; }
        if (PhoneCall.caption != null) { float h = Tall(PhoneCall.caption, 17, W - 76); Box(22, y, W - 44, h + 26, A(Color.black, .32f), 18); Para(PhoneCall.caption, 38, y + 12, W - 76, 17, INK, false, TextAnchor.UpperCenter); y += h + 38; }
        if (live) for (int i = 0; i < PhoneCall.opts.Count; i++) { int k = i; Button("c" + i, PhoneCall.opts[i].label, 18, y, W - 36, 50, A(Color.white, .16f), () => PhoneCall.Choose(k)); y += 58; }
        contentH = y + 10; Fixed(true);
        if (PhoneCall.phase == 4) { Big("no", "Decline", "hang", 84, RED, PhoneCall.Decline); Big("yes", "Answer", "call", W - 84, GREEN, PhoneCall.Answer); Mid("Backspace", 34, H - 62, 100, 13, A(INK, .5f)); Mid("Enter", W - 134, H - 62, 100, 13, A(INK, .5f)); if (fresh) selKey = "yes"; }
        else if (!bad) { Box(W / 2 - 36, H - 100, 72, 72, RED, 36); Ico("hang", W / 2, H - 64, 36, Color.white); Item("end", W / 2 - 36, H - 100, 72, 72, 36, PhoneCall.HangUp); if (live && PhoneCall.opts.Count > 0 && selKey == "end" && !moved) { selKey = "c0"; moved = true; } }
    }
    bool moved; static void Big(string key, string label, string icon, float cx, Color c, Action act) { Box(cx - 37, H - 172, 74, 74, c, 37); Ico(icon, cx, H - 135, 36, Color.white); Mid(label, cx - 50, H - 90, 100, 15, INK); Item(key, cx - 37, H - 172, 74, 74, 37, act); }
    public override void Tick(float dt)
    {
        if (!r0 || !r1) return; float t = Time.unscaledTime * .75f; for (int i = 0; i < 2; i++) { float k = Mathf.Repeat(t + i * .5f, 1); var im = i == 0 ? r0 : r1; var rt = im.rectTransform; float s = 1 + k * .9f; rt.localScale = new Vector3(s, s, 1); rt.anchoredPosition = new Vector2(W / 2 - 60 - (s - 1) * 60, -(168 - 60) + (s - 1) * 60); im.color = A(Color.white, .20f * (1 - k)); }
    }
}

// Messages
public class ThreadsPage : PhonePage
{
    public override void Draw()
    {
        Header("Messages", Contacts.Unread > 0 ? Contacts.Unread + " new" : null); float y = 0; var l = new List<Contact>(); foreach (var c in Contacts.all) if (!c.hidden && c.messages.Count > 0) l.Add(c); if (l.Count == 0) Empty("chat", "No messages", "Text somebody from their page in Contacts.");
        l.Sort((a, b) => { int u = (b.unread > 0).CompareTo(a.unread > 0); return u != 0 ? u : PhoneTexts.Order(b).CompareTo(PhoneTexts.Order(a)); });
        foreach (var c in l) { var cc = c; var m = c.messages[c.messages.Count - 1]; HomePage.Row(c, y, () => Phone.Push(new ThreadPage(cc)), (m.mine ? "You: " : "") + (string.IsNullOrEmpty(m.text) ? "Photo" : m.text), c.unread > 0 ? c.unread : -1); Right(Ago(m.hour), W - 22, y + 10, 60, 13, c.unread > 0 ? BLUE : FAINT); y += 64; }
        Button("new", "New message", 16, y + 12, W - 32, 48, CARD2, () => Phone.Push(new SendPage(null)), "plus"); contentH = y + 76;
    }
}
public class ThreadPage : PhonePage
{
    readonly Contact c; int seen; public string Name => c.name; public ThreadPage(Contact c) { this.c = c; seen = -1; } public override float Top => 88;
    public override void Draw()
    {
        if (c.unread > 0) { c.unread = 0; Contacts.Changed(); } Fixed(true); Box(0, 0, W, 88, Hex("12141c")); Avatar(c.name, c.color, 40, 62, 38, c.dead); Txt(c.name, 68, 44, 210, 18, INK, true); Txt(HomePage.Status(c), 68, 65, 220, 13, DIM); Fixed(false); float y = 12;
        if (c.messages.Count == 0) { Mid("Say something", 20, 20, W - 40, 15, FAINT); y = 52; }
        for (int i = Mathf.Max(0, c.messages.Count - 40); i < c.messages.Count; i++)
        {
            var m = c.messages[i]; var col = m.mine ? Hex("2f7cf6") : CARD2; if (m.photo) { float ph = 190, pw = 142, px = m.mine ? W - 14 - pw : 14; if (Near(y, ph)) { Box(px - 3, y - 3, pw + 6, ph + 6, col, 14); Pic(m.photo, px, y, pw, ph); } y += ph + 12; }
            if (!string.IsNullOrEmpty(m.text)) { float w = Mathf.Min(214, Width(m.text, 16, false) + 8), h = Tall(m.text, 16, w), bw = w + 28, x = m.mine ? W - 12 - bw : 12; if (Near(y, h)) { Box(x, y, bw, h + 20, col, 18); Para(m.text, x + 14, y + 10, w, 16, INK); } y += h + 26; }
            if (i == c.messages.Count - 1 || Mathf.Abs(c.messages[i + 1].hour - m.hour) > .5f) { if (m.mine) Right(Clock(m.hour), W - 18, y, 120, 12, FAINT); else Txt(Clock(m.hour), 18, y, 120, 12, FAINT); y += 20; }
        }
        y += 8; if (c.dead) { Mid("This number is no longer in service", 16, y, W - 32, 14, FAINT); contentH = y + 34; return; }
        Txt("REPLY", 20, y, 100, 12, FAINT, true); y += 20; int n = 0; void Opt(string key, string label, Action act, string icon = null, Color? col = null) { Button(key, label, 16, y, W - 32, 44, col ?? CARD2, act, icon); y += 50; n++; }
        if (c.options != null) { List<(string label, Action act)> o = null; try { o = c.options(c); } catch (Exception x) { Debug.LogException(x); } if (o != null) for (int i = 0; i < o.Count && i < 4; i++) { var op = o[i]; Opt("o" + i, op.label, () => { Contacts.Sent(c, op.label); try { op.act?.Invoke(); } catch (Exception x) { Debug.LogException(x); } End(); }, null, Hex("21406e")); } }
        if (!HomePage.Service(c)) foreach (var s in PhoneTexts.Quick(c)) { var t = s; Opt("q" + t, t, () => { PhoneTexts.Send(c, t); End(); }); }
        Opt("pic", PhoneCam.photos.Count > 0 ? "Send latest photo" : "Take a photo", () => { if (PhoneCam.photos.Count > 0) { PhoneTexts.SendPhoto(c, PhoneCam.photos[0]); End(); } else Phone.Launch("camera"); }, "camera"); contentH = y + 12;
        // stay at the newest message
        if (c.messages.Count != seen) { seen = c.messages.Count; scrollTo = Mathf.Max(0, contentH - ViewH); if (fresh) { scroll = scrollTo; selKey = hots.Count > 0 ? hots[0].key : null; } }
    }
    void End() { Dirty(); seen = -1; }
    public override bool Paging(int d) { ScrollBy(d * 260); return true; }
}

// Text messages the player sends, and what comes back when nobody else answers.
public static class PhoneTexts
{
    class Reply { public Contact c; public string text; public float t; } static readonly List<Reply> due = new List<Reply>(); static readonly Dictionary<string, int> order = new Dictionary<string, int>(); static int clock; static readonly HashSet<string> told = new HashSet<string>(); static readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    public static void Reset() { due.Clear(); order.Clear(); told.Clear(); counts.Clear(); clock = 0; }
    public static int Order(Contact c) => order.TryGetValue(c.id, out int o) ? o : 0;
    static readonly string[] QUICK = { "Hey, what's up?", "On my way.", "Can't talk right now.", "Thanks, I owe you one.", "Sorry about earlier.", "Where are you?", "You won't believe my day.", "Deal." };
    public static IEnumerable<string> Quick(Contact c) { int n = c.messages.Count; for (int i = 0; i < 3; i++) yield return QUICK[(n + i * 3) % QUICK.Length]; }
    static readonly string[] NICE = { "Ha, good to hear from you!", "Same old desert, same old me.", "Anytime. You know that.", "Let's do something soon.", "I was just talking about you. All good things. Mostly.", "Drinks on you next time.", "Okay but drive carefully. For once." };
    static readonly string[] COOL = { "Who is this? Oh. Hi.", "Busy, talk later.", "Okay.", "If you say so.", "New phone, old friends. Remind me?", "Sure, sure." };
    static readonly string[] COLD = { "Lose this number.", "You have some nerve.", "I read that. I'm not answering that. This doesn't count.", "Sleep with one eye open.", "Nope.", "I told you not to text me." };
    static readonly string[] WARM = { "Thinking about you too.", "You always know when to text me.", "Come by tonight?", "Stop, I'm smiling in public.", "My place has air conditioning. Just saying." };
    static T Any<T>(T[] a) => a[UnityEngine.Random.Range(0, a.Length)];
    static void Later(Contact c, string s) { due.Add(new Reply { c = c, text = s, t = UnityEngine.Random.Range(2.2f, 5.5f) }); }
    public static void Send(Contact c, string text)
    {
        order[c.id] = ++clock; Contacts.Sent(c, text); Phone.Beep(PhoneArt.Whoosh, .35f, 1.2f); Bus.Emit("message.sent", c); bool done = false; if (Phone.onText != null) foreach (Func<Contact, string, bool> f in Phone.onText.GetInvocationList()) try { done |= f(c, text); } catch (Exception x) { Debug.LogException(x); }
        if (done || c.dead) return; if (HomePage.Service(c)) { if (told.Add(c.id)) Later(c, "This number does not read texts. Please call."); return; } Later(c, c.relation < -20 ? Any(COLD) : c.love >= 25 ? Any(WARM) : c.relation >= 20 ? Any(NICE) : Any(COOL));
    }
    public static void SendPhoto(Contact c, PhotoInfo p)
    {
        order[c.id] = ++clock; Contacts.Sent(c, null, p.tex); Phone.Beep(PhoneArt.Whoosh, .35f, 1.2f); Bus.Emit("photo.sent", c); bool done = false; if (Phone.onText != null) foreach (Func<Contact, string, bool> f in Phone.onText.GetInvocationList()) try { done |= f(c, "photo:" + string.Join(", ", p.subjects)); } catch (Exception x) { Debug.LogException(x); }
        if (done || c.dead || HomePage.Service(c)) return; int s = Yowl.Score(p); string r = c.relation < -20 ? "Do not send me pictures." : s >= 70 ? "WHAT is that?! Please tell me you are running." : s >= 45 ? "Are you okay?? Get away from there!" : s >= 18 ? "Wow. Okay, that is a great shot." : p.selfie ? "Looking good! Is that your new phone?" : "Nice. A bit blurry. Like my weekend.";
        Later(c, r); if (s >= 18 && c.relation >= -20 && !counts.ContainsKey(c.id + p.file)) { counts[c.id + p.file] = 1; c.relation = Mathf.Min(100, c.relation + (s >= 45 ? 3 : 1)); }
    }
    public static void Tick(float dt) { for (int i = due.Count - 1; i >= 0; i--) { due[i].t -= dt; if (due[i].t > 0) continue; var d = due[i]; due.RemoveAt(i); if (!d.c.dead) { order[d.c.id] = ++clock; Contacts.Receive(d.c, d.text); } } }
}

// Who gets it: a photo, or a new message
public class SendPage : PhonePage
{
    readonly PhotoInfo photo; public SendPage(PhotoInfo p) { photo = p; }
    public override void Draw()
    {
        Header(photo != null ? "Send photo to" : "New message"); float y = 0; foreach (var c in Contacts.all) { if (c.hidden || c.dead || photo != null && HomePage.Service(c)) continue; var cc = c; HomePage.Row(c, y, () => { if (photo != null) { PhoneTexts.SendPhoto(cc, photo); Phone.Beep(PhoneArt.Pop, .4f); } Phone.Swap(new ThreadPage(cc), 1); }); y += 64; }
        if (y == 0) Empty("people", "Nobody to send it to", "Make some friends first. It is a big city."); contentH = y + 12;
    }
}

// Gallery
public class GalleryPage : PhonePage
{
    public override Color Accent => ORANGE; public override void Enter() { PhoneCam.LoadOld(); }
    public override void Draw()
    {
        var l = PhoneCam.photos; Header("Gallery", l.Count > 0 ? l.Count + (l.Count == 1 ? " photo" : " photos") : null); if (l.Count == 0) { Empty("photo", "No photos yet", "Open the camera and take one."); Button("cam", "Open camera", 56, 270, W - 112, 48, ORANGE, () => Phone.Launch("camera"), "camera"); contentH = 330; return; }
        for (int i = 0; i < l.Count; i++) { int k = i; float x = 6 + i % 3 * 101, y = 2 + i / 3 * 101; Box(x, y, 98, 98, CARD, 8); if (l[i].tex && Near(y, 98)) { Pic(l[i].tex, x + 2, y + 2, 94, 94); if (l[i].selfie) Ico("user", x + 84, y + 14, 14, A(Color.white, .9f)); } Item(l[i].file ?? "p" + i, x, y, 98, 98, 8, () => Phone.Push(new PhotoPage(l[k]))); }
        contentH = 4 + (l.Count + 2) / 3 * 101 + 10;
    }
    public override void Tick(float dt) { if (PhoneCam.LoadStep()) Dirty(); }
}
public class PhotoPage : PhonePage
{
    PhotoInfo p; float sure; public PhotoPage(PhotoInfo p) { this.p = p; } public override float Top => 40; public override float Bottom => 84; public override Color Back => Color.black; public override Color Accent => ORANGE;
    public override bool Paging(int d) { var l = PhoneCam.photos; int i = l.IndexOf(p) + d; if (i < 0 || i >= l.Count) return true; p = l[i]; sure = 0; scroll = scrollTo = 0; Phone.Tap(); Dirty(); return true; }
    public override bool Side(int d) => Paging(d);
    public override void Draw()
    {
        var l = PhoneCam.photos; int i = l.IndexOf(p); if (i < 0) { if (l.Count == 0) { Mid("Deleted", 16, 100, W - 32, 18, DIM); return; } p = l[0]; i = 0; }
        if (p.tex) Pic(p.tex, 0, 4, W, W * 4 / 3f); float y = W * 4 / 3f + 16; Txt(string.IsNullOrEmpty(p.place) ? "Las Vegas" : p.place, 18, y, 220, 18, INK, true); Right($"{i + 1} / {l.Count}", W - 18, y + 2, 70, 14, DIM); y += 26; if (p.subjects.Count > 0) y += Para(string.Join("  ·  ", p.subjects), 18, y, W - 36, 15, DIM); y += 8; Txt("Page Up / Page Down for more", 18, y, W - 36, 13, FAINT); contentH = y + 24; Fixed(true); Box(0, H - 84, W, 84, Hex("0b0c11"));
        Act("post", "paw", "Yowl", 54, ORANGE, () => Phone.Push(new ComposePage(p))); Act("send", "send", "Send", W / 2, BLUE, () => Phone.Push(new SendPage(p))); Act("del", "trash", sure > 0 ? "Sure?" : "Delete", W - 54, sure > 0 ? RED : DIM, () => { if (sure <= 0) { sure = 3; return; } sure = 0; int k = l.IndexOf(p); PhoneCam.Delete(p); if (l.Count == 0) Phone.Pop(); else p = l[Mathf.Clamp(k, 0, l.Count - 1)]; });
    }
    static void Act(string key, string icon, string label, float cx, Color c, Action a) { Ico(icon, cx, H - 56, 26, c); Mid(label, cx - 45, H - 36, 90, 14, A(INK, .85f)); Item(key, cx - 44, H - 78, 88, 64, 14, a); }
    public override void Tick(float dt) { if (sure > 0) { sure -= dt; if (sure <= 0) Dirty(); } }
}

// Wallet
public class WalletPage : PhonePage
{
    public override Color Accent => GREEN;
    public override void Draw()
    {
        var G = Game.I; Header("Wallet"); Box(14, 4, W - 28, 132, Hex("0f7a5f"), 24); Box(14, 4, W - 28, 66, A(Color.white, .07f), 24); L.Icon(PhoneArt.G("star"), W - 46, 38, 26, A(Color.white, .35f)); Txt("Balance", 34, 22, 160, 15, A(INK, .85f)); Txt("$" + G.money.ToString("N0"), 33, 44, W - 70, 40, INK, true); Txt("SILVER STATE SAVINGS", 34, 106, 170, 12, A(INK, .7f), true); Right("•••• 7702", W - 34, 104, 100, 14, A(INK, .8f));
        Txt("LAST CHANGES", 20, 154, 200, 13, FAINT, true); float y = 178; if (PhoneWallet.list.Count == 0) { Para("Nothing yet. Money in this town never sits still for long.", 22, y, W - 44, 15, DIM); y += 50; } int i = 0;
        foreach (var t in PhoneWallet.list) { if (Near(y, 56)) { bool up = t.amount >= 0; Box(16, y, 40, 40, A(up ? GREEN : RED, .18f), 20); Ico(up ? "in" : "out", 36, y + 20, 16, up ? GREEN : RED); string amt = (up ? "+$" : "-$") + Math.Abs((long)t.amount).ToString("N0"); Txt(t.label, 68, y + 1, W - 96 - Width(amt, 18, true), 16, INK, true); Txt(Ago(t.hour) == "now" ? "just now" : Ago(t.hour) + " ago", 68, y + 22, 130, 13, DIM); Right(amt, W - 20, y + 9, 130, 18, up ? GREEN : Hex("ffa0a6"), true); } Item("w" + i++, 8, y - 6, W - 16, 52, 14, null); y += 56; }
        contentH = y + 8;
    }
}

// Everybody who loves you, and everybody who does not.
public class PeoplePage : PhonePage
{
    public override Color Accent => PINK;
    public static void Marks(Contact c, float x, float y, float size, float gap)
    {
        bool bad = c.relation < 0 && c.love < 10; int v = bad ? c.relation : Mathf.Max(c.relation, c.love), n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(v) / 20f), 0, 5); var on = bad ? RED : c.love >= 25 ? PINK : GOLD; for (int i = 0; i < 5; i++) Ico(bad ? "skull" : "heart", x + i * gap, y, size, i < n ? on : A(Color.white, .13f));
    }
    public static void Meter(Contact c, float x, float y, float w)
    {
        Marks(c, x + 12, y + 12, 22, 27); Right(c.relation > 0 ? "+" + c.relation : c.relation.ToString(), x + w, y + 2, 70, 17, c.relation < 0 ? RED : GOLD, true); Box(x, y + 32, w, 6, A(Color.white, .10f), 3); float k = Mathf.Clamp01(Mathf.Abs(c.relation) / 100f); if (k > .01f) Box(x, y + 32, Mathf.Max(6, w * k), 6, c.relation < 0 ? RED : GOLD, 3); if (c.love > 0) { Box(x, y + 41, w, 4, A(Color.white, .10f), 2); Box(x, y + 41, Mathf.Max(5, w * c.love / 100f), 4, PINK, 2); }
    }
    public override void Draw()
    {
        var l = new List<Contact>(); foreach (var c in Contacts.all) if (!c.hidden && !HomePage.Service(c)) l.Add(c); Header("People", l.Count > 0 ? l.Count.ToString() : null); if (l.Count == 0) Empty("heart", "Nobody yet", "Talk to people on the street. Some will love you. Some will not."); l.Sort((a, b) => { int k = (b.relation + b.love).CompareTo(a.relation + a.love); return k != 0 ? k : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase); }); float y = 0;
        foreach (var c in l) { var cc = c; if (Near(y, 84)) { Box(10, y, W - 20, 82, CARD, 18); Avatar(c.name, c.color, 46, y + 41, 50, c.dead); Txt(c.name, 84, y + 10, 190, 18, INK, true); Txt(HomePage.Status(c), 84, y + 32, 190, 14, DIM); Marks(c, 93, y + 63, 18, 24); Right(c.relation > 0 ? "+" + c.relation : c.relation.ToString(), W - 24, y + 53, 60, 16, c.relation < 0 ? RED : GOLD, true); } Item(c.id, 10, y, W - 20, 82, 18, () => Phone.Push(new ContactPage(cc))); y += 90; }
        contentH = y + 8;
    }
}

// Settings: up and down choose, left and right (or Enter) change.
public class SettingsPage : PhonePage
{
    float preview; public override Color Accent => Hex("c8cfdb"); static readonly string[] KEYS = { "gfx", "ring", "wall", "silent", "gore" };
    void Change(string k, int d)
    {
        int Wrap(int v, int n) => (v + d + n) % n;
        switch (k)
        {
            case "gfx": Gfx.Set((GfxLevel)Wrap(Gfx.Q, Gfx.NAMES.Length)); break;
            case "ring": Phone.ring = Wrap(Phone.ring, PhoneArt.RINGS.Length); Phone.Set("ring", Phone.ring); Phone.Loop(null, 0); Phone.Loop(PhoneArt.Ringtone(Phone.ring), .5f); preview = 2.6f; break;
            case "wall": Phone.wall = Wrap(Phone.wall, PhoneArt.WALLS.Length); Phone.Set("wall", Phone.wall); Wallpaper(Phone.wall); break;
            case "silent": Phone.silent = !Phone.silent; Phone.Set("silent", Phone.silent ? 1 : 0); StatusSoon(); break;
            case "gore": Options.Gore = Wrap(Options.Gore, 3); break;
        }
        Dirty();
    }
    public override bool Side(int d) { if (selKey == null || Array.IndexOf(KEYS, selKey) < 0) return false; Phone.Tap(); Change(selKey, d); return true; }
    public override void Draw()
    {
        Header("Settings"); float y = 4; void Row(string key, string icon, Color c, string label, string val) { Box(12, y, W - 24, 60, CARD, 16); Box(24, y + 12, 36, 36, c, 10); Ico(icon, 42, y + 30, 22, Color.white); Txt(label, 72, y + 9, 200, 16, INK, true); Txt(val, 72, y + 32, 170, 14, DIM); Ico("back", W - 54, y + 30, 12, FAINT); Ico("chev", W - 32, y + 30, 12, FAINT); Item(key, 12, y, W - 24, 60, 16, () => Change(key, 1)); y += 68; }
        Row("gfx", "sun", Hex("3b82f6"), "Graphics quality", PhoneWallet.Nice(Gfx.NAMES[Gfx.Q])); Row("ring", "note", Hex("e2498a"), "Ringtone", PhoneArt.RINGS[Phone.ring]); Row("wall", "photo", Hex("f59e0b"), "Wallpaper", PhoneArt.WALLS[Phone.wall]); Row("silent", "mute", Hex("6b7280"), "Silent mode", Phone.silent ? "On, buzz only" : "Off"); Row("gore", "heart", Hex("b91c1c"), "Blood", Options.Gore == 0 ? "Off" : Options.Gore == 1 ? "Blood" : "Full");
        Pic(PhoneArt.Wallpaper(Phone.wall), W / 2 - 56, y + 8, 112, 150); y += 168; Mid("Saguaro One  ·  NeonOS 4", 16, y, W - 32, 14, DIM); Mid($"My number 702-555-0142  ·  {PhoneCam.photos.Count} photos", 16, y + 20, W - 32, 13, FAINT); contentH = y + 48;
    }
    public override void Tick(float dt) { if (preview > 0) { preview -= dt; if (preview <= 0) Phone.Loop(null, 0); } }
    public override void Leave() { if (preview > 0) { preview = 0; Phone.Loop(null, 0); } }
}
