using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// The shop's screens. All of them share the colours, the balance at the top, and buttons that ask again before anything expensive.
public abstract class StoreBase : PhonePage
{
    public override Color Back => Store.PAGE; public override Color Accent => Store.ACC; protected static Game G => Game.I; protected static readonly Color DARK = Hex("1c1408"); string sure; float sureT; int pics = -1;
    protected bool Sure(string key) { if (sure == key && sureT > 0) { sure = null; sureT = 0; return true; } sure = key; sureT = 3.4f; Phone.Tap(); Dirty(); return false; }
    protected bool Asks(string key) => sure == key && sureT > 0;
    public override void Tick(float dt) { if (sureT > 0 && (sureT -= dt) <= 0) { sure = null; Dirty(); } if (pics != StorePics.Made) { pics = StorePics.Made; Dirty(); } }
    public static string D(int n) => (n < 0 ? "-$" : "$") + Math.Abs((long)n).ToString("N0"); protected static string Cash => D(G.money);
    protected static void Head(string title) { Fixed(true); Ico("back", 24, 70, 17, DIM); float w = W - 56; int s = Width(title, 24, true) <= w ? 24 : Width(title, 20, true) <= w ? 20 : 17; Txt(title, 40, 69 - s * .62f, w, s, INK, true); Right(Cash, W - 20, 36, 140, 14, GREEN, true); Fixed(false); }
    protected static void Good(string text, string icon = "check") => Answer(Store.NAME, text, Store.ACC, icon);
    protected static void Bad(string text) => Answer(Store.NAME, text ?? "That did not work.", RED, "cross");
    protected static void Picture(Texture2D t, string icon, float x, float y, float w, float h) { Box(x, y, w, h, StorePics.BACK, 0); if (t) Pic(t, x, y, w, h); else Ico(icon, x + w / 2, y + h / 2, Mathf.Min(56, h * .5f), A(Color.white, .14f)); }
    protected static void Meter(string label, float v, float y, Color c) { Txt(label, 22, y, 88, 14, DIM); Box(112, y + 5, W - 134, 8, A(Color.white, .10f), 4); Box(112, y + 5, Mathf.Max(8, (W - 134) * Mathf.Clamp01(v)), 8, c, 4); }
    // a wide button with a price on its right
    protected static void Act(string key, string icon, string label, string right, ref float y, Color c, Action a, bool on = true)
    {
        Box(12, y, W - 24, 48, on ? Store.CARDY2 : Store.CARDY, 15); Ico(icon, 38, y + 24, 20, on ? c : FAINT); float rw = right != null ? Width(right, 16, true) + 12 : 0; Txt(label, 62, y + 14, W - 98 - rw, 16, on ? INK : FAINT, true); if (right != null) Right(right, W - 26, y + 14, 130, 16, on ? Store.GLOW : FAINT, true); Item(key, 12, y, W - 24, 48, 15, a); y += 54;
    }
    protected static void Swatches(ref float y, int on)
    {
        for (int i = 0; i < Shops.COLORS.Length; i++) { float cx = 36 + i % 6 * 48, cy = y + 22 + i / 6 * 46; if (i == on) Box(cx - 20, cy - 20, 40, 40, A(Color.white, .9f), 20); else Box(cx - 17.5f, cy - 17.5f, 35, 35, A(Color.white, .22f), 17.5f); Box(cx - 16, cy - 16, 32, 32, Shops.COLORS[i], 16); if (i == on) Ico("check", cx, cy, 15, Shops.COLORS[i].grayscale > .55f ? new Color(0, 0, 0, .8f) : Color.white); Item("col" + i, cx - 21, cy - 21, 42, 42, 21, null); } y += 96;
    }
    protected static int Swatch(string key) => key != null && key.StartsWith("col") && int.TryParse(key.Substring(3), out int i) ? Mathf.Clamp(i, 0, Shops.COLORS.Length - 1) : -1;
    protected static void Go(Vector3 p, string what) { Gps.Set(p); Good(what + " is on your GPS.", "pin"); }
}

// The front page: cars, homes, shares, everything else.
public class StorePage : StoreBase
{
    static readonly (string icon, string label)[] TAB = { ("car", "Cars"), ("house", "Homes"), ("chart", "Shares"), ("gift", "More") }; int tab; public StorePage(int tab = 0) { this.tab = tab; } public override float Bottom => TABS; public int Tab => tab;
    public void Go(int t) { tab = t; sel = 0; selKey = null; scroll = scrollTo = 0; fresh = true; Dirty(); }
    public override bool Side(int d) { int t = Mathf.Clamp(tab + d, 0, 3); if (t == tab) return false; Phone.Tap(); Go(t); return true; }
    public override bool Digit(char c) { int i = c - '1'; if (i < 0 || i > 3) return false; Go(i); return true; }
    public override void Draw()
    {
        Fixed(true); Ico("bag", 31, 62, 25, Store.ACC); Txt("EASYGONE", 50, 47, 160, 26, Store.ACC, true); Right(Cash, W - 18, 57, 120, 17, GREEN, true); Fixed(false); float y = 2; int n = 0;
        foreach (var j in StoreWorld.Jobs) { var jj = j; Box(12, y, W - 24, 46, A(Store.ACC, .16f), 15); Ico(j.icon, 36, y + 23, 20, Store.ACC); Txt(j.name, 60, y + 5, W - 90, 15, INK, true); Txt(j.status, 60, y + 24, W - 90, 13, Store.GLOW); Item("job" + n++, 12, y, W - 24, 46, 15, () => { if (jj.placed) Go(jj.at, jj.name); else Good(jj.status, jj.icon); }); y += 52; }
        if (n > 0) y += 4; Act("promo", "gift", "Discount codes", Promo.Label, ref y, GREEN, () => Phone.Push(new PromoPage())); if (tab == 0) Cars(ref y); else if (tab == 1) Houses(ref y); else if (tab == 2) Market(ref y); else More(ref y); contentH = y + 8; Tabs("t", TAB, tab, Store.ACC, Go);
    }
    void Cars(ref float y)
    {
        int on = 0, bad = 0; foreach (var o in Store.garage) { if (o.coming) on++; if (o.wreck) bad++; } int c = Store.garage.Count; Box(12, y, W - 24, 62, Store.CARDY2, 18); Ico("key", 42, y + 31, 28, Store.ACC); Txt("My cars", 70, y + 10, 180, 18, INK, true); Txt(c == 0 ? "None yet. That can change." : c + (c == 1 ? " car" : " cars") + (on > 0 ? $", {on} coming" : "") + (bad > 0 ? $", {bad} wrecked" : ""), 70, y + 34, 200, 14, DIM); Ico("chev", W - 34, y + 31, 15, FAINT); Item("garage", 12, y, W - 24, 62, 18, () => Phone.Push(new GaragePage())); y += 70;
        // the fighter jet, on top of the list
        if (Near(y, 222))
        {
            Box(12, y, W - 24, 214, Store.CARDY, 18); Picture(Store.JetPic, "car", 16, y + 6, W - 32, 146); Txt(Store.JET_NAME, 26, y + 158, 170, 18, INK, true);
            Right(Store.JetOwned ? "Yours" : D(Store.JET_PRICE), W - 26, y + 158, 170, 18, Store.JetOwned ? GREEN : Store.ACC, true); Txt("Fighter jet  ·  610 km/h", 26, y + 182, 190, 13, DIM); Right("only here", W - 26, y + 182, 110, 13, FAINT);
        }
        Item("jet", 12, y, W - 24, 214, 18, () => Phone.Push(new JetPage())); y += 222;
        foreach (var m in Store.CARS)
        {
            var mm = m; if (Near(y, 164)) { Box(12, y, W - 24, 160, Store.CARDY, 18); Picture(StorePics.Car(m.type, ShowColor(m)), "car", 16, y + 6, W - 32, 112); Txt(m.name, 26, y + 122, 150, 18, INK, true); Right(D(m.price), W - 26, y + 122, 120, 18, Store.ACC, true); Txt($"{m.speed:0} km/h", 26, y + 142, 120, 13, DIM); Right("delivered", W - 26, y + 142, 120, 13, FAINT); }
            Item("m" + m.type, 12, y, W - 24, 160, 18, () => Phone.Push(new ModelPage(mm))); y += 168;
        }
    }
    static Color ShowColor(Store.Model m) => Shops.COLORS[m.type == CarType.Taxi ? 5 : m.type == CarType.Sport ? 0 : m.type == CarType.Police ? 1 : m.type == CarType.FireTruck ? 0 : m.type == CarType.Suv ? 4 : m.type == CarType.Pickup ? 3 : m.type == CarType.Truck ? 10 : 2];
    void Houses(ref float y)
    {
        if (Homes.all.Count == 0) { Empty("house", "Nothing for sale today", "The estate agents are all at the buffet. Homes appear here as soon as they come back."); y += 280; return; }
        foreach (bool mine in new[] { true, false }) foreach (var h in Homes.all)
            {
                if (h.owned != mine) continue; var hh = h; if (Near(y, 196))
                {
                    Box(12, y, W - 24, 190, Store.CARDY, 18); Picture(StorePics.House(h), "house", 16, y + 6, W - 32, 124); bool main = Homes.Main == h; Txt(h.name, 26, y + 134, 168, 18, INK, true); Right(main ? "You live here" : h.owned ? "Yours" : D(h.price), W - 26, y + 135, 130, main || h.owned ? 15 : 18, main || h.owned ? GREEN : Store.ACC, true); Ico("pin", 32, y + 168, 13, DIM); Txt(h.area, 44, y + 159, 148, 14, DIM); Ico("bed", W - 52, y + 168, 17, DIM); Right(h.beds.ToString(), W - 26, y + 159, 20, 15, INK, true);
                }
                Item("h" + h.id, 12, y, W - 24, 190, 18, () => Phone.Push(new HousePage(hh))); y += 198;
            }
    }
    void Market(ref float y)
    {
        int worth = Shares.Worth, day = Shares.Tomorrow; Box(12, y, W - 24, 86, Store.CARDY2, 18); Txt("Your shares", 26, y + 10, 150, 14, DIM); Txt(D(worth), 25, y + 28, 170, 28, INK, true); Txt(day > 0 ? $"Pays {D(day)} at 9 in the morning" : "Own a piece. It pays every morning.", 26, y + 62, W - 52, 14, day > 0 ? GREEN : DIM); y += 96;
        foreach (bool mine in new[] { true, false }) foreach (var b in Shares.all)
            {
                if (b.own > 0 != mine) continue; var bb = b; if (Near(y, 72))
                {
                    Box(12, y, W - 24, 68, Store.CARDY, 16); Box(22, y + 13, 42, 42, A(b.c, .22f), 21); Ico(b.icon, 43, y + 34, 22, b.c); Txt(b.name, 74, y + 11, 164, 14, INK, true); Spark(b, W - 70, y + 11, 46, 18); Txt($"${b.price:0.00}", 74, y + 37, 64, 15, INK, true); Txt($"{(b.Change >= 0 ? "+" : "")}{b.Change * 100:0.0}%", 134, y + 38, 54, 14, b.Change >= 0 ? GREEN : RED, true); Right(b.own > 0 ? $"{b.own}: {D(b.Value)}" : $"{b.rate * 100:0.0}% a day", W - 24, y + 38, 102, 13, b.Boss ? Store.ACC : b.own > 0 ? Store.GLOW : DIM);
                }
                Item("b" + b.id, 12, y, W - 24, 68, 16, () => Phone.Push(new SharePage(bb))); y += 74;
            }
    }
    public static void Spark(Shares.Biz b, float x, float y, float w, float h)
    {
        int n = Mathf.Min(18, b.hist.Count); if (n < 2) return; float lo = 1e9f, hi = 0; for (int i = b.hist.Count - n; i < b.hist.Count; i++) { lo = Mathf.Min(lo, b.hist[i]); hi = Mathf.Max(hi, b.hist[i]); } if (hi - lo < b.price * .01f) { hi += b.price * .005f; lo -= b.price * .005f; } var c = b.hist[b.hist.Count - 1] >= b.hist[b.hist.Count - n] ? GREEN : RED; float bw = w / n; for (int i = 0; i < n; i++) { float k = (b.hist[b.hist.Count - n + i] - lo) / (hi - lo), bh = 2 + (h - 2) * k; Box(x + i * bw, y + h - bh, bw - .8f, bh, A(c, .35f + .65f * i / n)); }
    }
    void More(ref float y)
    {
        int have = 0; foreach (var k in Goods.All) have += k.Value; var t = new (string key, string art, string name, string sub, Func<PhonePage> page)[]
        {
            ("presents", "flowers", "Presents", "Nine ways to say it", () => new PresentsPage()), ("pockets", "pockets", "My pockets", have == 0 ? "Empty" : have == 1 ? "1 thing" : have + " things", () => new PocketsPage()), ("food", "burger", "Food", "Somebody brings it", () => new FoodPage()), ("guns", "guns", "Guns", "And armour", () => new GunsPage()),
            ("guard", "guard", "Bodyguard", StoreGuard.Active ? StoreGuard.LeftText : "From " + D(StoreGuard.PRICE), () => new ServicePage("guard")), ("limo", "limo", "Black car", D(StoreWorld.LIMO) + " pick-up", () => new ServicePage("limo")), ("tour", "tour", "Sky tour", D(StoreTour.PRICE) + " a flight", () => new ServicePage("tour")), ("wallet", "parcel", "Purchases", "What it all cost", () => new WalletPage()),
        };
        for (int i = 0; i < t.Length; i++) { var (key, art, name, sub, page) = t[i]; float x = 12 + i % 2 * 147, yy = y + i / 2 * 132; Box(x, yy, 141, 126, Store.CARDY, 18); L.Icon(PhoneArt.Good(art), x + 70, yy + 44, 66, Color.white); Mid(name, x + 4, yy + 80, 133, 16, INK, true); Mid(sub, x + 4, yy + 102, 133, 13, DIM); Item(key, x, yy, 141, 126, 18, () => Phone.Push(page())); } y += (t.Length + 1) / 2 * 132;
    }
}

// One model: picture, what it can do, a colour, and the button.
public class ModelPage : StoreBase
{
    readonly Store.Model m; int color; string last; public ModelPage(Store.Model m) { this.m = m; color = UnityEngine.Random.Range(0, Shops.COLORS.Length); selKey = "buy"; }
    public override void Tick(float dt) { base.Tick(dt); if (selKey != last) { last = selKey; int i = Swatch(last); if (i >= 0 && i != color) { color = i; Dirty(); } } }
    public override void Draw()
    {
        Head(m.name); Picture(StorePics.Car(m.type, Shops.COLORS[color]), "car", 0, 0, W, 168); float y = 176; y += Para(m.text, 20, y, W - 40, 15, DIM) + 12; Meter("Speed", m.speed / 340, y, Store.ACC); Meter("Handling", m.grip, y + 22, Store.ACC); Meter("Strength", m.hull, y + 44, Store.ACC); y += 74;
        Button("buy", Asks("buy") ? "Sure? Press again" : "Buy it  " + D(Promo.Price(m.price)), 12, y, W - 24, 52, G.money >= Promo.Price(m.price) ? Store.ACC : Store.CARDY2, Buy, "bag", G.money >= Promo.Price(m.price) ? DARK : DIM); y += 64; Txt("Colour: " + Store.COLORS[color], 20, y, W - 40, 15, INK, true); y += 24; Swatches(ref y, color);
        Para("A driver brings it to where you are, hands you the keys and walks home. He likes walking.", 20, y, W - 40, 13, FAINT); contentH = y + 46;
    }
    void Buy()
    {
        if (G.money < Promo.Price(m.price)) { Bad($"You need {D(Promo.Price(m.price) - G.money)} more."); return; } if (!Sure("buy")) return; if (!Store.BuyCar(m, color, out var why)) { Bad(why); return; } Good($"A {Store.COLORS[color].ToLower()} {m.name} is on its way.", "car"); Phone.Swap(new OwnedPage(Store.garage[Store.garage.Count - 1]), 1);
    }
}

// The fighter jet: buy it once, then have it brought to the nearest long road.
public class JetPage : StoreBase
{
    public JetPage() { selKey = Store.JetOwned ? "bring" : "buy"; }
    public override void Draw()
    {
        Head(Store.JET_NAME); Picture(Store.JetPic, "car", 0, 0, W, 180); float y = 188;
        y += Para("A twin-engine fighter jet, the only one for sale in the state. Takes off from any long straight road and does 610 km/h with the afterburner lit. The missiles are for looks. The lawyers insisted.", 20, y, W - 40, 15, DIM) + 12;
        Meter("Speed", 1, y, Store.ACC); Meter("Handling", .8f, y + 22, Store.ACC); Meter("Strength", .45f, y + 44, Store.ACC); y += 74;
        if (!Store.JetOwned)
        {
            int p = Promo.Price(Store.JET_PRICE); bool can = G.money >= p;
            Button("buy", Asks("buy") ? "Sure? Press again" : "Buy it  " + D(p), 12, y, W - 24, 52, can ? Store.ACC : Store.CARDY2, Buy, "bag", can ? DARK : DIM); y += 64;
            y += Para("A pilot flies it to the nearest long straight road and leaves it there with the engines warm. Hold W, then SPACE past 120 km/h to take off.", 20, y, W - 40, 13, FAINT) + 8;
        }
        else
        {
            Act("bring", "car", "Bring it to me", D(Store.JET_BRING), ref y, Store.ACC, Bring);
            if (Flight.owned && !Flight.owned.dead) Act("where", "pin", "Where is it?", null, ref y, Store.ACC, () => Go(Flight.owned.transform.position, "Your jet"));
            y += Para(Flight.owned && Flight.owned.dead ? "It is a wreck right now. The insurance parks a new one at the airport, or we bring one to you." : "It waits at the airport when you are not flying it.", 20, y, W - 40, 13, FAINT) + 8;
        }
        contentH = y + 10;
    }
    void Buy()
    {
        int p = Promo.Price(Store.JET_PRICE); if (G.money < p) { Bad($"You need {D(p - G.money)} more."); return; } if (!Sure("buy")) return;
        if (!Store.BuyJet(out var why)) { Bad(why); return; } selKey = "bring"; Good("Your " + Store.JET_NAME + " is ready. It is on your GPS.", "check"); Dirty();
    }
    void Bring() { if (!Store.BringJet(out var why)) { Bad(why); return; } Good("Your jet is waiting on the nearest long road. It is on your GPS.", "pin"); Dirty(); }
}

// What you own on wheels.
public class GaragePage : StoreBase
{
    public override void Draw()
    {
        Head("My cars"); float y = 2; if (Store.garage.Count == 0) { Empty("car", "No cars yet", "Buy one and a driver brings it to you. Cars from Desert Motors end up in here as well."); contentH = 280; return; } int n = 0;
        foreach (var o in Store.garage) { var oo = o; if (Near(y, 94)) { Box(12, y, W - 24, 90, Store.CARDY, 18); Picture(o.wreck ? null : StorePics.Car(o.type, o.paint), o.wreck ? "skull" : "car", 18, y + 8, 118, 74); Txt(o.Name, 146, y + 10, 140, 16, INK, true); Para(HomePage.Short(Store.Where(o), 13, 136, 2), 146, y + 32, 138, 13, o.wreck ? RED : o.coming ? Store.ACC : DIM); if (!o.wreck) { float h = 1 - StoreWorld.Damage(o); Box(146, y + 72, 128, 6, A(Color.white, .10f), 3); Box(146, y + 72, Mathf.Max(6, 128 * h), 6, h > .6f ? GREEN : h > .3f ? Store.ACC : RED, 3); } } Item("o" + n++, 12, y, W - 24, 90, 18, () => Phone.Push(new OwnedPage(oo))); y += 98; }
        contentH = y + 6;
    }
}
public class OwnedPage : StoreBase
{
    readonly Store.Owned o; public OwnedPage(Store.Owned o) { this.o = o; selKey = "way"; }
    public override void Draw()
    {
        if (!Store.garage.Contains(o)) { Head("My cars"); Empty("car", "Gone", "Somebody else loves it now."); contentH = 260; return; } Head(o.gift ? "Vortex GT" : o.Kind.name); Picture(o.wreck ? null : StorePics.Car(o.type, o.paint), o.wreck ? "skull" : "car", 0, 0, W, 150); float y = 158, d = StoreWorld.Damage(o); string why;
        Ico(o.wreck ? "skull" : o.coming ? "clock" : "pin", 28, y + 10, 16, o.wreck ? RED : o.coming ? Store.ACC : DIM); Txt(Store.Where(o), 44, y, W - 62, 16, o.wreck ? RED : o.coming ? Store.ACC : INK, true); y += 26; if (!o.wreck) { Meter("Condition", 1 - d, y, d < .4f ? GREEN : d < .7f ? Store.ACC : RED); y += 26; }
        y += 4; if (o.wreck)
        {
            if (!o.rare) Act("fix", "wrench", Asks("fix") ? "Sure? Press again" : "Have it rebuilt", D(Store.RebuildPrice(o)), ref y, Store.ACC, () => { if (!Sure("fix")) return; if (Store.Rebuild(o, out why)) Good("They are hammering. It is on its way."); else Bad(why); }); if (!o.gift && !o.rare) Act("sell", "trash", Asks("sell") ? "Sure? Press again" : "Sell the scrap", D(Store.SellPrice(o)), ref y, Store.ACC, Sell); contentH = y + 8; return;
        }
        Act("way", "pin", "Show me the way", null, ref y, Store.ACC, () => { if (o.car || !o.coming) Go(o.At, "Your car"); else Good("No driver yet. Give us a moment.", "clock"); }, o.car || !o.coming); Act("bring", "car", o.coming ? "On its way" : "Bring it to me", o.coming ? null : D(Store.VALET), ref y, Store.ACC, () => { if (Store.Bring(o, out why)) Good("A driver is getting in.", "car"); else Bad(why); }, !o.coming && !o.Mine);
        int rp = Store.RepairPrice(o); Act("fix", "wrench", rp == 0 ? "As good as new" : "Repair it", rp == 0 ? null : D(rp), ref y, Store.ACC, () => { if (Store.Repair(o, out why)) Good("Not a scratch left.", "wrench"); else Bad(why); }, rp > 0); Act("paint", "brush", "New paint", D(Store.PAINT), ref y, Store.ACC, () => Phone.Push(new PaintPage(o)));
        if (!o.gift && !o.rare) Act("sell", "out", Asks("sell") ? "Sure? Press again" : "Sell it", D(Store.SellPrice(o)), ref y, Store.ACC, Sell); else { Para(o.gift ? "Your first car. Not for sale, not for anything." : "One of a kind. You could not sell it if you tried.", 20, y + 2, W - 40, 13, FAINT); y += 36; } contentH = y + 8;
    }
    void Sell() { if (!Sure("sell")) return; int p = Store.SellPrice(o); if (Store.Sell(o, out var why)) { Good($"Sold for {D(p)}."); Phone.Pop(); } else Bad(why); }
}
public class PaintPage : StoreBase
{
    readonly Store.Owned o; int color; string last; public PaintPage(Store.Owned o) { this.o = o; color = Store.Nearest(o.paint); selKey = "col" + color; }
    public override void Tick(float dt) { base.Tick(dt); if (selKey != last) { last = selKey; int i = Swatch(last); if (i >= 0 && i != color) { color = i; Dirty(); } } }
    public override void Draw()
    {
        Head("New paint"); Picture(StorePics.Car(o.type, Shops.COLORS[color]), "car", 0, 0, W, 168); float y = 178; Txt(Store.COLORS[color], 20, y, W - 40, 18, INK, true); y += 28; Swatches(ref y, color); y += 2;
        Button("do", $"Paint it  {D(Store.PAINT)}", 12, y, W - 24, 52, G.money >= Store.PAINT ? Store.ACC : Store.CARDY2, () => { if (Store.Repaint(o, color, out var why)) { Good("Do not touch it for an hour.", "brush"); Phone.Pop(); } else Bad(why); }, "brush", G.money >= Store.PAINT ? DARK : DIM); contentH = y + 66;
    }
}

// One home. Buying and selling is up to Homes; here it only shows in the wallet.
public class HousePage : StoreBase
{
    readonly Home h; public HousePage(Home h) { this.h = h; selKey = h.owned ? "way" : "buy"; }
    public override void Draw()
    {
        Head(h.name); Picture(StorePics.House(h), "house", 0, 0, W, 176); float y = 186; Ico("pin", 28, y + 10, 16, DIM); Txt(h.area, 42, y, 170, 16, INK, true); Ico("bed", W - 60, y + 10, 20, DIM); Right(h.beds.ToString(), W - 26, y, 30, 17, INK, true); y += 28; if (!string.IsNullOrEmpty(h.text)) y += Para(h.text, 20, y, W - 40, 15, DIM) + 10;
        bool main = Homes.Main == h; if (main) { Box(12, y, W - 24, 34, A(GREEN, .16f), 12); Mid("You live here", 12, y + 7, W - 24, 16, GREEN, true); y += 42; }
        if (!h.owned) { Button("buy", Asks("buy") ? "Sure? Press again" : "Buy it  " + D(Promo.Price(h.price)), 12, y, W - 24, 52, G.money >= Promo.Price(h.price) ? Store.ACC : Store.CARDY2, Buy, "house", G.money >= Promo.Price(h.price) ? DARK : DIM); y += 60; }
        Act("way", "pin", "Show me the way", null, ref y, Store.ACC, () => Go(h.door != Vector3.zero ? h.door : h.pos, h.name)); if (h.owned && !main) Act("main", "house", "Live here", null, ref y, Store.ACC, () => { Homes.Main = h; G.HomeSave(); Good($"{h.name} is your main home now.", "house"); }); if (h.owned) Act("sell", "out", Asks("sell") ? "Sure? Press again" : "Sell it", D(h.Worth), ref y, Store.ACC, Sell); contentH = y + 8;
    }
    void Buy()
    {
        if (G.money < Promo.Price(h.price)) { Bad($"You need {D(Promo.Price(h.price) - G.money)} more."); return; } if (!Sure("buy")) return; int m = G.money; Homes.quiet = true; bool ok; string why; try { ok = Homes.Buy(h, out why); } finally { Homes.quiet = false; } if (!ok) { Bad(why); return; } PhoneWallet.Note(h.name, G.money - m); Sfx.Play(Sfx.Cash, .8f); Bus.Emit("store.bought", h.name); Good($"{h.name} is yours.", "house");
    }
    void Sell() { if (!Sure("sell")) return; int m = G.money; if (!Homes.Sell(h)) { Bad("Not now."); return; } PhoneWallet.Note("Sold: " + h.name, G.money - m); Sfx.Play(Sfx.Cash, .8f); Good($"Sold for {D(G.money - m)}."); }
}

// One business: the chart, what it pays, and the dealing.
public class SharePage : StoreBase
{
    readonly Shares.Biz b; public SharePage(Shares.Biz b) { this.b = b; selKey = "b10"; }
    public override void Draw()
    {
        Head(b.name); float y = 0; Box(12, y, W - 24, 150, Store.CARDY, 18); Txt($"${b.price:0.00}", 26, y + 10, 150, 26, INK, true); Right($"{(b.Change >= 0 ? "+" : "")}{b.Change * 100:0.0}% today", W - 26, y + 18, 120, 15, b.Change >= 0 ? GREEN : RED, true); Chart(22, y + 48, W - 44, 92); y += 158;
        y += Para(b.what, 20, y, W - 40, 14, DIM) + 8; void Row(string l, string r, Color c) { Txt(l, 22, y, 170, 14, DIM); Right(r, W - 22, y, 150, 15, c, true); y += 22; } Row("Pays per share a day", $"${b.PerDay:0.00}", b.hurt > .02f ? ORANGE : GREEN); Row("You own", b.own == 0 ? "nothing" : $"{b.own} of {Shares.TOTAL}" + (b.Boss ? " (boss)" : ""), b.own > 0 ? Store.GLOW : DIM); if (b.own > 0) { Row("Worth", D(b.Value), INK); int gain = b.Value - Mathf.RoundToInt(b.cost); Row(gain >= 0 ? "You are up" : "You are down", D(Mathf.Abs(gain)), gain >= 0 ? GREEN : RED); Row("Tomorrow morning", "+" + D(b.Daily), GREEN); }
        y += 6; float w = (W - 36) / 3f; int[] N = { 1, 10, 100 }; Txt("BUY", 20, y, 100, 13, FAINT, true); Right("2% fee when you sell", W - 20, y, 170, 13, FAINT); y += 20; for (int i = 0; i < 3; i++) { int n = N[i]; float x = 12 + i * (w + 6); Deal("b" + n, "+" + n, D(Shares.Cost(b, n)), x, y, w, G.money >= Shares.Cost(b, n) && b.own < Shares.TOTAL, GREEN, () => { if (Shares.Buy(b, n, out var why)) Phone.Beep(PhoneArt.Pop, .4f); else Bad(why); }); } y += 62;
        if (b.own > 0) { Txt("SELL", 20, y, 100, 13, FAINT, true); y += 20; for (int i = 0; i < 3; i++) { int n = i == 2 ? b.own : N[i]; float x = 12 + i * (w + 6); Deal("s" + i, i == 2 ? "all" : "-" + n, D(Shares.Return(b, Mathf.Min(n, b.own))), x, y, w, b.own >= n, RED, () => { if (Shares.Sell(b, n, out var why)) Phone.Beep(PhoneArt.Pop, .4f, .8f); else Bad(why); }); } y += 62; }
        if (b.news.Count > 0) { Txt("NEWS", 20, y, 100, 13, FAINT, true); y += 22; foreach (var (text, by, hour) in b.news) { Ico(by >= 0 ? "up" : "down", 28, y + 9, 12, by >= 0 ? GREEN : RED); y += Para(text, 44, y, W - 64, 14, INK) + 2; Txt(Ago(hour) == "now" ? "just now" : Ago(hour) + " ago", 44, y, 120, 12, FAINT); y += 24; } } contentH = y + 8;
    }
    void Deal(string key, string a, string p, float x, float y, float w, bool on, Color c, Action act) { Box(x, y, w, 54, on ? A(c, .20f) : Store.CARDY, 14); Mid(a, x, y + 7, w, 18, on ? INK : FAINT, true); Mid(p, x, y + 31, w, 13, on ? Store.GLOW : FAINT); Item(key, x, y, w, 54, 14, act); }
    void Chart(float x, float y, float w, float h)
    {
        int n = b.hist.Count; if (n < 2) return; float lo = 1e9f, hi = 0; foreach (var v in b.hist) { lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); } float pad = Mathf.Max((hi - lo) * .12f, b.price * .004f); lo -= pad; hi += pad; float bw = w / n; Box(x, y + h * (1 - (b.open - lo) / (hi - lo)), w, 1, A(Color.white, b.open > lo && b.open < hi ? .18f : 0));
        for (int i = 0; i < n; i++) { float k = (b.hist[i] - lo) / (hi - lo); bool up = i == 0 || b.hist[i] >= b.hist[i - 1]; Box(x + i * bw, y + h * (1 - k), bw - 1.2f, Mathf.Max(2, h * k), A(up ? GREEN : RED, .20f)); Box(x + i * bw, y + h * (1 - k), bw - 1.2f, 2.4f, up ? GREEN : RED); }
    }
}

// Nine presents, in your pocket at once.
public class PresentsPage : StoreBase
{
    public override void Draw()
    {
        Head("Presents"); float y = 0; var on = Store.Good(selKey) ?? Store.GOODS[0]; for (int i = 0; i < Store.GOODS.Length; i++) { var t = Store.GOODS[i]; float x = 10 + i % 3 * 99, yy = y + i / 3 * 126; bool can = G.money >= t.price; Box(x, yy, 94, 120, Store.CARDY, 16); L.Icon(PhoneArt.Good(t.id), x + 47, yy + 42, 60, can ? Color.white : new Color(1, 1, 1, .45f)); Mid(t.name, x + 2, yy + 77, 90, 13, INK, true); Mid(D(t.price), x, yy + 96, 94, 14, can ? Store.ACC : FAINT, true); Badge(x + 80, yy + 13, Goods.Count(t.id)); Item(t.id, x, yy, 94, 120, 16, () => { if (Store.BuyGood(t, out var why)) Good($"{t.name}: in your pocket.", "gift"); else Bad(why); }); }
        y += 384; Txt(on.name, 20, y, W - 40, 17, INK, true); Para(on.text, 20, y + 24, W - 40, 15, DIM); contentH = y + 72; shown = selKey;
    }
    string shown; public override void Tick(float dt) { base.Tick(dt); if (selKey != shown) Dirty(); }
}
public class PocketsPage : StoreBase
{
    public override void Draw()
    {
        Head("My pockets"); float y = 2; int n = 0; foreach (var t in Store.GOODS)
        {
            int c = Goods.Count(t.id); if (c <= 0) continue; n++; bool use = t.id == "medkit" || t.id == "armor"; Box(12, y, W - 24, 76, Store.CARDY, 16); L.Icon(PhoneArt.Good(t.id), 50, y + 38, 54, Color.white); Txt(t.name + (c > 1 ? "  x" + c : ""), 90, y + 14, 130, 17, INK, true); Txt(t.id == "medkit" ? $"Health {Mathf.CeilToInt(G.health)}" : t.id == "armor" ? $"Armour {Mathf.RoundToInt(G.armor)}" : "To give away", 90, y + 40, 130, 14, DIM); if (use) { Box(W - 86, y + 20, 62, 36, Store.ACC, 12); L.Text("Use", W - 86, y + 20, 62, 36, 16, DARK, TextAnchor.MiddleCenter, true, false); }
            Item(t.id, 12, y, W - 24, 76, 16, () => { if (Store.Use(t.id, out var why)) Good(t.id == "medkit" ? "Good as new." : "Feels heavy. Feels right.", "medic"); else if (use) Bad(why); else Good(why, "gift"); }); y += 84;
        }
        foreach (var k in Goods.All) { if (Store.Good(k.Key) != null) continue; n++; Box(12, y, W - 24, 60, Store.CARDY, 16); L.Icon(PhoneArt.Good("parcel"), 46, y + 30, 44, Color.white); Txt(PhoneWallet.Nice(k.Key) + (k.Value > 1 ? "  x" + k.Value : ""), 84, y + 19, 190, 17, INK, true); Item("x" + k.Key, 12, y, W - 24, 60, 16, null); y += 68; }
        if (n == 0) { Empty("gift", "Nothing but lint", "Presents you buy wait in here until you give them to somebody."); y = 280; Button("buy", "Buy something", 56, y, W - 112, 48, Store.ACC, () => Phone.Swap(new PresentsPage(), 1), "gift", DARK); y += 56; } contentH = y + 8;
    }
}
public class FoodPage : StoreBase
{
    public override void Draw()
    {
        Head("Food"); float y = 2; foreach (var t in Store.FOOD) { var tt = t; bool can = G.money >= t.price; Box(12, y, W - 24, 78, Store.CARDY, 16); L.Icon(PhoneArt.Good(t.id), 50, y + 39, 58, Color.white); Txt(t.name, 88, y + 9, 160, 15, INK, true); Txt(t.text, 88, y + 32, 190, 13, DIM); Txt(t.run > 0 ? "+10 health, faster feet" : $"+{t.heal} health", 88, y + 52, 160, 14, GREEN, true); Right(D(t.price), W - 26, y + 9, 60, 17, can ? Store.ACC : FAINT, true); Item(t.id, 12, y, W - 24, 78, 16, () => { if (Store.Order(tt, out var why)) Good("Somebody is bringing it.", "burger"); else Bad(why); }); y += 86; } Para("Stay near a street. The courier walks the last bit, and not one step further.", 20, y, W - 40, 13, FAINT); contentH = y + 44;
    }
}
public class GunsPage : StoreBase
{
    public override void Draw()
    {
        Head("Guns"); float y = 2; Box(12, y, W - 24, 56, A(Arms.ACC, .18f), 16); Ico("send", 38, y + 28, 20, Arms.ACC); Txt(Arms.NAME, 62, y + 9, 190, 16, INK, true); Txt("Everything in ten seconds, by drone", 62, y + 31, 210, 13, Arms.ACC); Ico("chev", W - 34, y + 28, 15, FAINT); Item("quick", 12, y, W - 24, 56, 16, () => Phone.Push(new ArmsPage())); y += 64; Txt("OR BY COURIER", 20, y, W - 40, 13, FAINT, true); y += 24; foreach (var g in Store.GUNS) { var gg = g; int p = Store.GunPrice(g); bool can = G.money >= p; var d = Combat.Def(g); Box(12, y, W - 24, 78, Store.CARDY, 16); Picture(StorePics.Gun(g), "gun", 18, y + 7, 100, 64); Txt(d.name, 128, y + 10, 150, 16, INK, true); Txt(Store.GunText(g), 128, y + 33, 150, 14, DIM); Txt(D(p), 128, y + 53, 100, 16, can ? Store.ACC : FAINT, true); Item("g" + g, 12, y, W - 24, 78, 16, () => { if (Store.OrderGun(gg, out var why)) Good("Wrapped like a lamp. On its way.", "box"); else Bad(why); }); y += 86; }
        foreach (var a in Armor.ALL) { if (a.kind != Arsenal.Kind.Normal) continue; var aa = a; bool has = Armor.Has(a.id), whole = has && Armor.Left(a.id) > .985f || Market.Better(a.id); int p = has ? a.refill : a.price; Box(12, y, W - 24, 78, Store.CARDY, 16); Picture(StorePics.Armor(a.id), "shield", 18, y + 7, 100, 64); Txt(a.name, 128, y + 10, 156, 16, INK, true); Txt(whole ? "On you, whole" : has ? $"Mend it ({Mathf.RoundToInt(Armor.Left(a.id) * 100)} %)" : a.id == "helmet" ? "For your head" : $"{a.points:0} points", 128, y + 33, 156, 14, whole ? GREEN : DIM); if (!whole) Txt(D(p), 128, y + 53, 100, 16, G.money >= p ? Store.ACC : FAINT, true); Item("ar" + a.id, 12, y, W - 24, 78, 16, () => { if (Store.OrderArmor(aa, out var why)) Good("Heavy parcel. On its way.", "shield"); else Bad(why); }); y += 86; }
        var v = Store.Good("armor"); Box(12, y, W - 24, 78, Store.CARDY, 16); L.Icon(PhoneArt.Good("armor"), 66, y + 39, 60, Color.white); Txt(v.name, 128, y + 10, 150, 16, INK, true); Txt("In your pockets at once", 128, y + 33, 156, 14, DIM); Txt(D(v.price), 128, y + 53, 100, 16, G.money >= v.price ? Store.ACC : FAINT, true); Item("armor", 12, y, W - 24, 78, 16, () => { if (Store.BuyGood(v, out var why)) Good("In your pockets. Put it on there.", "shield"); else Bad(why); }); contentH = y + 88;
    }
}

// The bodyguard, the black car, the flight: one page each, the same shape.
public class ServicePage : StoreBase
{
    readonly string id; public ServicePage(string id) { this.id = id; selKey = "go"; }
    public override void Draw()
    {
        bool guard = id == "guard", limo = id == "limo"; Head(guard ? "Bodyguard" : limo ? "Black car" : "Sky tour"); Box(W / 2 - 80, 4, 160, 160, Store.CARDY, 80); L.Icon(PhoneArt.Good(id), W / 2, 84, 124, Color.white); float y = 178; int price = guard ? StoreGuard.PRICE : limo ? StoreWorld.LIMO : StoreTour.PRICE; string state = guard ? StoreGuard.Active ? StoreGuard.Line : null : limo ? StoreWorld.LimoLine : StoreTour.Flying ? "You are up there right now" : null;
        y += Para(guard ? "Dark suit, quiet shoes. Walks with you, rides with you and shoots at whoever shoots at you. Eight minutes at a time. Hire as many as you like." : limo ? "Rattlesnake Black: the same drivers, but they wear a tie and the seats are clean. Picks you up, takes you anywhere. The ride itself goes on the meter." : "Seventy seconds over the Strip with a pilot who never stops talking. You land where you took off. Usually.", 22, y, W - 44, 15, DIM, false, TextAnchor.UpperCenter) + 14;
        if (state != null) { float h = Tall(state, 15, W - 56) + 18; Box(12, y, W - 24, h, A(Store.ACC, .16f), 14); Para(state, 28, y + 9, W - 56, 15, Store.GLOW, true, TextAnchor.UpperCenter); y += h + 10; }
        if (guard) { foreach (var (n, k) in new[] { (1, "g1"), (5, "g5"), (10, "g10") }) { int nn = n; Button(k, (nn == 1 ? "Hire one  " : $"Hire {nn}  ") + D(StoreGuard.PRICE * nn), 12, y, W - 24, nn == 1 ? 52 : 46, G.money >= StoreGuard.PRICE * nn ? Store.ACC : Store.CARDY2, () => { if (StoreGuard.Hire(nn, out var why)) Good(nn == 1 ? "On the way to you." : nn + " are on the way to you.", "shield"); else Bad(why); }, "shield", DARK); y += nn == 1 ? 60 : 54; } Button("gn", "Hire any number ...", 12, y, W - 24, 46, Store.CARDY2, () => Phone.Push(new TypePage("How many bodyguards?", "", 5, s => { if (int.TryParse(new string(System.Array.FindAll(s.ToCharArray(), char.IsDigit)), out int n) && n > 0) { if (StoreGuard.Hire(n, out var why)) Good(n + " are on the way to you.", "shield"); else Bad(why); } })), "shield", INK); y += 54; if (StoreGuard.Active) { Button("more", $"Eight more minutes for all  {D(StoreGuard.PRICE * StoreGuard.Count)}", 12, y, W - 24, 46, Store.CARDY2, () => { if (StoreGuard.Extend(out var why)) Good("Eight more minutes.", "shield"); else Bad(why); }, "clock", INK); y += 54; } }
        else { string label = limo ? "Send it  " : "Take off  "; Button("go", label + D(price), 12, y, W - 24, 52, G.money >= price ? Store.ACC : Store.CARDY2, () => { string why; if (guard ? StoreGuard.Hire(out why) : limo ? StoreWorld.Limo(out why) : StoreTour.Begin(out why)) { if (guard || limo) Good(guard ? StoreGuard.He + " is on the way to you." : "Your driver is on the way.", guard ? "shield" : "car"); } else Bad(why); }, guard ? "shield" : limo ? "car" : "heli", G.money >= price ? DARK : DIM); y += 60; }
        if (guard && StoreGuard.Active) { Button("home", Asks("home") ? "Sure? Press again" : "No longer needed", 12, y, W - 24, 46, Store.CARDY2, () => { if (Sure("home")) { string he = StoreGuard.He; StoreGuard.SendHome(); Good(he + (StoreGuard.Count > 1 ? " nod and walk off." : " nods and walks off."), "shield"); } }, "out"); y += 54; } contentH = y + 8;
    }
}
