using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// A tide table for a state without a sea. The moon is a door.
public class TidesPage : PhonePage
{
    static readonly Color PAPER = Hex("dfe6e6"), INKY = Hex("24414d"), PALE = Hex("6f8a94"), SEA = Hex("8fb7c4"); float pressed = -9; int day; public TidesPage() { selKey = "moon"; }
    public override Color Back => PAPER; public override float Top => 100; public override Color Accent => Hex("2f7f96");
    static readonly string[] FACT = { "Fun fact: the last wave in Nevada was a hand.", "Fun fact: seagulls here are just confused pigeons.", "Fun fact: sand plus water is a beach. We have the sand.", "Fun fact: the moon pulls at everything. Even you." };
    public override void Draw()
    {
        Fixed(true); Box(0, 0, W, 38, Hex("4f8496")); Txt("Tides of Nevada", 22, 46, 270, 25, INKY, true); Txt("Everything you need to know about the sea", 22, 76, 280, 13, PALE); Fixed(false); float y = 2;
        Box(14, y, W - 28, 128, Color.white, 18); Txt(day == 0 ? "Today" : "Tomorrow", 30, y + 12, 150, 15, INKY, true); Right("0.0 m", W - 30, y + 12, 80, 15, PALE, true); Box(30, y + 74, W - 60, 2, SEA, 1); for (int i = 0; i < 13; i++) Box(30 + i * (W - 62) / 12f, y + 70, 1, 10, A(SEA, .7f)); for (int i = 0; i < 4; i++) Mid(new[] { "12 AM", "8 AM", "4 PM", "12 AM" }[i], 14 + i * 76, y + 90, 60, 12, PALE); Mid("high water", W / 2 - 60, y + 46, 120, 12, PALE); Item("day", 14, y, W - 28, 128, 18, () => { day = 1 - day; Dirty(); }); y += 140;
        string[] l = { "High tide|none", "Low tide|all day", "Nearest sea|370 km south-west", "Waves|0", "Sharks|unlikely" }; Box(14, y, W - 28, l.Length * 34 + 12, Color.white, 18); for (int i = 0; i < l.Length; i++) { var f = l[i].Split('|'); Txt(f[0], 30, y + 13 + i * 34, 120, 15, PALE); Right(f[1], W - 30, y + 13 + i * 34, 150, 15, INKY, true); if (i > 0) Box(30, y + 6 + i * 34, W - 60, 1, A(SEA, .4f)); } y += l.Length * 34 + 24;
        bool warm = Time.unscaledTime - pressed < 5; Box(14, y, W - 28, 76, warm ? Hex("1d3a46") : Color.white, 18); Box(28, y + 14, 48, 48, warm ? Hex("e9f3dc") : Hex("eef2f2"), 24); Ico("moon", 52, y + 38, 28, warm ? Hex("1d3a46") : PALE); Txt(warm ? "Press again if you mean it." : "Moon: waxing", 90, y + 14, 200, 16, warm ? Hex("e9f3dc") : INKY, true); Txt(warm ? "The tide goes out." : "Rises whenever it feels like it", 90, y + 38, 200, 13, warm ? Hex("9fc3b4") : PALE); Item("moon", 14, y, W - 28, 76, 18, Moon); y += 88;
        Para(FACT[(int)(Game.I ? Game.I.timeOfDay : 0) % FACT.Length], 26, y, W - 52, 13, PALE, false, TextAnchor.UpperCenter); y += 40; contentH = y;
    }
    void Moon() { if (Time.unscaledTime - pressed < 5) { Market.known = true; Phone.Swap(new NeapBoot(), 1); return; } pressed = Time.unscaledTime; Phone.Beep(PhoneArt.Tone('1'), .3f); Dirty(); }
    float flip; public override void Tick(float dt) { if (pressed > 0 && Time.unscaledTime - pressed > 5 && flip != pressed) { flip = pressed; Dirty(); } }
}

// The water goes out: a few lines of green text, then the market.
public class NeapBoot : PhonePage
{
    float t; int shown; static readonly string[] LINES = { "tides 3.0.7 closing", "draining", "handshake with nobody ... ok", "your name: forgotten", "cameras in range: asleep", "low water", "N E A P" };
    public override Color Back => PhoneMarket.PAGE; public override Color Accent => PhoneMarket.TEAL; public override float Top => 60;
    public override void Draw() { float y = 12; for (int i = 0; i < Mathf.Min(shown, LINES.Length); i++) { bool last = i == LINES.Length - 1; if (last) Mid(LINES[i], 0, y + 60, W, 40, PhoneMarket.TEAL, true); else Txt("> " + LINES[i], 24, y, W - 48, 15, A(PhoneMarket.TEAL, .45f + .55f * i / LINES.Length)); y += 26; } contentH = y; }
    public override void Tick(float dt) { t += dt; int n = (int)(t / .17f); if (n != shown) { shown = n; if (n <= LINES.Length) Phone.Beep(PhoneArt.Tone((char)('1' + n % 9)), .18f); Dirty(); } if (t > 1.9f) Go(); }
    void Go() { if (ReferenceEquals(Phone.Page, this)) Phone.Swap(new MarketPage(), 1); }
}

// Colours and building blocks of the market's pages.
public abstract class PhoneMarket : StoreBase
{
    public static readonly Color TEAL = Hex("4fe3c1"), PAGE = Hex("05080a"), CARDN = Hex("0b1114"), CARDN2 = Hex("101a1e"), SOFT = Hex("9fb8b2"), DARKT = Hex("04211b");
    public override Color Back => PAGE; public override Color Accent => TEAL;
    protected static void Frame(float x, float y, float w, float h, Color line, Color fill, float r = 14) { Box(x, y, w, h, line, r); Box(x + 1, y + 1, w - 2, h - 2, fill, r - 1); }
    protected static void Top0(string title) { Fixed(true); Txt(">", 20, 46, 20, 22, TEAL, true); int ts = Width(title, 22, true) < 172 ? 22 : 18; Txt(title, 38, 57 - ts * .5f, 186, ts, INK, true); Right(Cash, W - 18, 50, 90, 16, TEAL, true); Box(18, 82, W - 36, 1, A(TEAL, .22f)); Fixed(false); }
    protected static void Yes(string text, string icon = "check") => Answer(Market.NAME, text, TEAL, icon); protected static void No(string text) => Answer(Market.NAME, text ?? "Not today.", RED, "cross");
    protected static void Danger(int n, float x, float y, Color c) { for (int i = 0; i < 5; i++) Box(x + i * 11, y, 8, 8, i < n ? c : A(Color.white, .12f), 2); }
    protected static void Shot(Market.Ware w, float x, float y, float ww, float h) { var t = StorePics.Ware(w); Box(x, y, ww, h, PAGE, 0); if (t) Pic(t, x, y, ww, h); else Ico("box", x + ww / 2, y + h / 2, 34, A(TEAL, .2f)); }
    protected static string Wait(float s) => s > 90 ? Mathf.CeilToInt(s / 60) + " minutes" : Mathf.CeilToInt(s) + " seconds";
}

// The front page of Neap.
public class MarketPage : PhoneMarket
{
    static readonly string[] TALK = { "Somebody on Fremont sells a door without a wall. Somebody else bought the wall.", "Do not buy from a man called Trustworthy Steve.", "Rule one: cash. Rule two: no questions. Rule three: what was rule two?", "A courier without a case is not a courier.", "If the radio in their car whispers, walk away.", "Two men waiting in the back seat never mean well.", "The moon is hollow. We checked. It is nice in there." }; float turn; int talk;
    public override float Top => 88;
    public override void Draw()
    {
        Fixed(true); Txt("N E A P", 20, 40, 170, 32, TEAL, true); Txt("everything washes up here", 21, 72, 190, 12, SOFT); Right(Cash, W - 18, 52, 120, 18, TEAL, true); Fixed(false); float y = 8;
        Frame(12, y, W - 24, 62, A(TEAL, .30f), CARDN); Txt("You are", 26, y + 10, 60, 13, SOFT); Txt(Market.Rank[Market.Level].ToUpperInvariant(), 78, y + 8, 110, 17, TEAL, true); Right(Market.Discount > 0 ? $"{Mathf.RoundToInt(Market.Discount * 100)}% off" : "full price", W - 26, y + 9, 90, 15, INK, true); Box(26, y + 40, W - 52, 6, A(Color.white, .10f), 3); Box(26, y + 40, Mathf.Max(6, (W - 52) * Market.Progress), 6, TEAL, 3); y += 70;
        if (Market.Angry) { Frame(12, y, W - 24, 54, RED, Hex("1c090b")); Ico("skull", 36, y + 27, 22, RED); Txt("They are angry with you", 58, y + 8, 220, 15, INK, true); Txt("Half as much again for " + Wait(Market.AngryLeft), 58, y + 29, 220, 13, RED); y += 62; }
        int k = 0; foreach (var o in Market.orders) { var oo = o; Frame(12, y, W - 24, 50, A(TEAL, .55f), CARDN2); Ico(o.express ? "send" : "box", 36, y + 25, 20, TEAL); Txt(o.name, 58, y + 7, W - 90, 15, INK, true); Txt(Market.Status(o), 58, y + 27, W - 90, 13, TEAL); Item("ord" + k++, 12, y, W - 24, 50, 14, () => Phone.Push(new MarketOrdersPage())); y += 56; }
        var shelves = new List<int>(); for (int i = 0; i < 4; i++) if (Market.Count((Market.Shelf)i) > 0) shelves.Add(i); for (int i = 0; i < shelves.Count; i++)
        {
            int s = shelves[i]; var d = Market.SHELVES[s]; Frame(12, y, W - 24, 74, A(d.c, .45f), CARDN); Box(12, y, 5, 74, d.c, 2); Box(28, y + 14, 46, 46, A(d.c, .16f), 23); Ico(s == 0 ? "eye" : s == 1 ? "gun" : s == 2 ? "saucer" : "shield", 51, y + 37, 26, d.c); Txt(d.name, 88, y + 14, 176, 17, INK, true); Txt(d.sub, 88, y + 39, 170, 13, SOFT); Right(Market.Count((Market.Shelf)s).ToString(), W - 28, y + 24, 40, 20, d.c, true); Item("shelf" + s, 12, y, W - 24, 74, 14, () => Phone.Push(new ShelfPage((Market.Shelf)s))); y += 82;
        }
        float half = (W - 32) / 2; Frame(12, y, Oddities.ALL.Length > 0 ? half : W - 24, 50, A(TEAL, .3f), CARDN); Mid("MY ORDERS", 12, y + 17, Oddities.ALL.Length > 0 ? half : W - 24, 14, TEAL, true); Item("orders", 12, y, Oddities.ALL.Length > 0 ? half : W - 24, 50, 14, () => Phone.Push(new MarketOrdersPage())); if (Oddities.ALL.Length > 0) { Frame(20 + half, y, half, 50, A(TEAL, .3f), CARDN); Mid("MY THINGS", 20 + half, y + 17, half, 14, TEAL, true); Item("things", 20 + half, y, half, 50, 14, () => Phone.Push(new ThingsPage())); } y += 60;
        y += Para("> " + TALK[talk], 22, y, W - 44, 13, A(TEAL, .6f)) + 12; contentH = y;
    }
    public override void Tick(float dt) { base.Tick(dt); turn += dt; if (turn > 7) { turn = 0; talk = (talk + 1) % TALK.Length; Dirty(); } }
}

// One section.
public class ShelfPage : PhoneMarket
{
    readonly Market.Shelf s; public ShelfPage(Market.Shelf s) { this.s = s; } Color C => Market.SHELVES[(int)s].c; public override Color Accent => C;
    public override void Draw()
    {
        Top0(Market.SHELVES[(int)s].name); float y = 4; foreach (var w in Market.Stock)
        {
            if (w.shelf != s) continue; var ww = w; if (Near(y, 176)) { Frame(12, y, W - 24, 168, A(C, .35f), CARDN); Shot(w, 14, y + 2, W - 28, 112); Txt(w.name, 26, y + 118, 160, 17, INK, true); Right(D(w.Price), W - 26, y + 118, 110, 17, G.money >= w.Price ? C : FAINT, true); Danger(w.danger, 26, y + 146, C); Right(w.Full ? "you have it" : w.More ? w.Amount : w.seller.name, W - 26, y + 142, 170, 13, w.More ? C : SOFT); }
            Item(w.key, 12, y, W - 24, 168, 14, () => Phone.Push(new WarePage(ww))); y += 176;
        }
        contentH = y + 8;
    }
}

// One thing: picture, what it does, who sells it, what people say, and the button.
public class WarePage : PhoneMarket
{
    readonly Market.Ware w; public WarePage(Market.Ware w) { this.w = w; selKey = "buy"; } Color C => Market.SHELVES[(int)w.shelf].c; public override Color Accent => C; float drawT;
    public override void Draw()
    {
        Top0(Market.SHELVES[(int)w.shelf].name); float y = 4; Frame(12, y, W - 24, 178, A(C, .4f), CARDN); Shot(w, 14, y + 2, W - 28, 174); y += 188; Txt(w.name, 20, y, W - 40, 23, INK, true); y += 32; Txt("DANGER", 20, y, 60, 12, SOFT, true); Danger(w.danger, 80, y + 3, C); Right(w.Full ? "You have it, whole" : w.Amount, W - 20, y - 2, 140, 14, w.More ? C : SOFT, w.More); y += 26; y += Para(w.text, 20, y, W - 40, 15, SOFT) + 8; if (!string.IsNullOrEmpty(w.stats)) y += Para("> " + w.stats, 20, y, W - 40, 14, A(C, .9f)) + 10;
        int p = w.Price; bool can = G.money >= p; var live = Live(); if (live != null) { Frame(12, y, W - 24, 52, TEAL, CARDN2); Ico("box", 36, y + 26, 20, TEAL); Txt("On its way", 58, y + 7, 200, 15, INK, true); Txt(Market.Status(live), 58, y + 28, 224, 13, TEAL); Item("live", 12, y, W - 24, 52, 14, () => Phone.Push(new MarketOrdersPage())); y += 60; }
        if (!w.Full) { Button("buy", Asks("buy") ? "Sure? Press again" : (w.More ? w.arm != null ? "More rounds  " : "Have it mended  " : "Order  ") + D(p), 12, y, W - 24, 52, can ? C : CARDN2, () => { if (p > 2000 && !Sure("buy")) return; if (Market.Place(w, false, out var why)) { Yes("Somebody is on the way. Have the cash ready.", "box"); Dirty(); } else No(why); }, "wallet", can ? DARKT : DIM); y += 56; Mid("You pay when they hand it over", 12, y, W - 24, 12, FAINT); y += 22; if (w.small) { Button("fly", Asks("fly") ? "Sure? Press again" : "Express drone  " + D(p + Market.DRONE), 12, y, W - 24, 46, CARDN2, () => { if (p > 2000 && !Sure("fly")) return; if (Market.Place(w, true, out var why)) { Yes("Look up in about fifteen seconds.", "send"); Dirty(); } else No(why); }, "send", G.money >= p + Market.DRONE ? TEAL : DIM); y += 54; } } else { Frame(12, y, W - 24, 46, A(C, .4f), CARDN); Mid("It is yours", 12, y + 14, W - 24, 15, C, true); y += 54; }
        y += 6; var s = w.seller; Frame(12, y, W - 24, 66, A(s.c, .35f), CARDN); Avatar(s.name, s.c, 44, y + 33, 42); Txt(s.name, 76, y + 10, 150, 16, INK, true); Para(HomePage.Short(s.about, 12, W - 112, 2), 76, y + 31, W - 112, 12, SOFT); Right(s.stars.ToString("0.0"), W - 26, y + 10, 50, 15, s.c, true); y += 76;
        foreach (var (who, stars, text) in Market.Reviews(w)) { float h = Tall(text, 14, W - 60); Box(12, y, W - 24, h + 40, CARDN, 12); Txt(who, 26, y + 8, 170, 13, A(C, .85f), true); for (int i = 0; i < 5; i++) Ico("star", W - 80 + i * 13, y + 16, 11, i < stars ? GOLD : A(Color.white, .15f)); Para(text, 26, y + 28, W - 60, 14, SOFT); y += h + 48; } contentH = y + 4;
    }
    Market.Order Live() { foreach (var o in Market.orders) if (o.Live && o.key == w.key) return o; return null; }
    public override void Tick(float dt) { base.Tick(dt); drawT += dt; if (drawT > .5f && Live() != null) { drawT = 0; Dirty(); } }
}

// What is on its way, and what came of the others.
public class MarketOrdersPage : PhoneMarket
{
    float t; public override void Draw()
    {
        Top0("MY ORDERS"); float y = 4; int n = 0; foreach (var o in Market.orders)
        {
            var oo = o; var w = o.Ware; var c = w != null ? Market.SHELVES[(int)w.shelf].c : TEAL; Frame(12, y, W - 24, 112, A(c, .5f), CARDN2); if (w != null) Shot(w, 14, y + 2, 112, 76); Txt(o.name, 136, y + 10, 148, 16, INK, true); Para(HomePage.Short(Market.Status(o), 13, 146, 2), 136, y + 32, 148, 13, TEAL); Txt(o.paid ? "Paid" : D(o.price) + " in cash", 26, y + 86, 130, 14, SOFT, true); bool can = !o.here; Box(W - 108, y + 78, 88, 28, can ? CARDN : PAGE, 10); L.Text(Asks("c" + n) ? "Sure?" : "Call it off", W - 108, y + 78, 88, 28, 13, can ? RED : FAINT, TextAnchor.MiddleCenter, true, false); int k = n; Item("o" + n++, 12, y, W - 24, 112, 14, () => { if (oo.here) { No("They are standing in front of you."); return; } if (!Sure("c" + k)) return; Market.Cancel(oo); Yes("Called off.", "cross"); }); y += 120;
        }
        if (n == 0) { Frame(12, y, W - 24, 70, A(TEAL, .2f), CARDN); Mid("Nothing on its way", 12, y + 14, W - 24, 16, INK, true); Mid("Order something terrible.", 12, y + 40, W - 24, 13, SOFT); y += 82; }
        if (Market.past.Count > 0) { Txt("HISTORY", 20, y + 4, 100, 12, FAINT, true); y += 26; foreach (var o in Market.past) { Box(12, y, W - 24, 46, CARDN, 12); Ico(o.done ? "check" : "cross", 34, y + 23, 16, o.done ? TEAL : RED); Txt(o.name, 54, y + 6, 150, 14, INK, true); Txt(o.done ? "Yours" : o.line ?? "Fell through", 54, y + 25, 220, 12, SOFT); Right(D(o.price), W - 26, y + 6, 80, 14, SOFT); Item("p" + y, 12, y, W - 24, 46, 12, null); y += 52; } } contentH = y + 8;
    }
    public override void Tick(float dt) { base.Tick(dt); t += dt; if (t > .5f) { t = 0; Dirty(); } }
}

// The strange things you own: what is left of them, and the button.
public class ThingsPage : PhoneMarket
{
    static readonly Color VIO = Hex("b98bff"); float t; public override Color Accent => VIO;
    public override void Draw()
    {
        Top0("MY THINGS"); float y = 4; var l = Oddities.Mine; foreach (var o in l)
        {
            var oo = o; var run = Oddities.On(o.id); string why = run == null ? Oddities.Why(o) : null; bool on = run != null || o.id == "jet" && Oddities.jet || o.id == "gold" && Oddities.Gold || o.id == "glim" && OddGlim.one; if (Near(y, 92)) { Frame(12, y, W - 24, 86, A(VIO, on ? .9f : .35f), on ? Hex("170f24") : CARDN); var p = StorePics.Thing(o.id); if (p) Pic(p, 14, y + 2, 118, 82); else Ico("eye", 72, y + 42, 30, A(VIO, .3f)); Txt(o.name, 142, y + 9, 144, 15, INK, true); Para(HomePage.Short(on && run != null ? $"{Mathf.CeilToInt(run.span - run.t)} seconds left" : why ?? o.how, 12, 142, 2), 142, y + 30, 144, 12, on ? VIO : why != null ? FAINT : SOFT); Txt(o.keep ? Oddities.State(o.id) : "x" + Oddities.Left(o.id), 142, y + 62, 80, 14, VIO, true); if (run != null) { Box(142, y + 79, 140, 3, A(Color.white, .12f), 1.5f); Box(142, y + 79, Mathf.Max(2, 140 * (1 - run.t / Mathf.Max(.1f, run.span))), 3, VIO, 1.5f); } if (o.id != "ink" && o.id != "horn") { string b = o.id == "jet" || o.id == "gold" ? on ? "Off" : "On" : o.id == "glim" ? on ? "Sleep" : "Wake" : run != null && o.id != "drops" ? "Stop" : "Use"; bool can = why == null; Box(W - 82, y + 59, 60, 22, can ? VIO : CARDN2, 9); L.Text(b, W - 82, y + 59, 60, 22, 13, can ? Hex("14082a") : FAINT, TextAnchor.MiddleCenter, true, false); } }
            Item(o.id, 12, y, W - 24, 86, 14, () => { if (Oddities.On(oo.id) != null) { Oddities.Stop(oo.id); Dirty(); return; } if (Oddities.Use(oo.id, out var w)) { if (oo.foot && oo.id != "jet" || oo.id == "tow" || oo.id == "devil") Phone.Close(); else Yes(oo.how, "eye"); } else No(w); }); y += 94;
        }
        if (l.Count == 0) { Frame(12, y, W - 24, 96, A(VIO, .25f), CARDN); Mid("Nothing strange yet", 12, y + 18, W - 24, 16, INK, true); Para("Buy something from STRANGE THINGS. It arrives in the hands of somebody stranger.", 34, y + 44, W - 68, 13, SOFT, false, TextAnchor.UpperCenter); y += 106; } else { y += Para("> In the street: hold Z, choose with the wheel or the arrows, let go.", 22, y + 4, W - 44, 13, A(VIO, .7f)) + 14; } contentH = y + 4;
    }
    public override void Tick(float dt) { base.Tick(dt); t += dt; if (t > .5f) { t = 0; Dirty(); } }
}
