using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Random = UnityEngine.Random;

// Neap, the black market behind the tide table in your phone: what there is, who sells it, what they think of you and what you have
// ordered. MarketWorld brings it to you, MarketDrone drops it, PhoneMarket shows it, MarketLines is what they say.
public static partial class Market
{
    public const string NAME = "Neap"; static Game G => Game.I; public enum Shelf { Strange, Military, Alien, Secret } public const int MOST = 3;
    public static readonly (string name, string sub, Color c)[] SHELVES = { ("STRANGE THINGS", "nobody knows why", PhoneUI.Hex("b98bff")), ("MILITARY", "fell off a truck", PhoneUI.Hex("e8b84a")), ("ALIEN", "fell off something else", PhoneUI.Hex("5dff9b")), ("TOP SECRET", "you are not reading this", PhoneUI.Hex("ff5c5c")) };

    // ------------------------------------------------------------------ what there is: every gun and armour that no shop dares to sell, and the strange things
    public class Ware
    {
        public string key, name, text, stats; public Shelf shelf; public int danger; public Seller seller; public bool small, heavy; public Arsenal.Item arm; public Armor.Item armor; public Odd odd;
        public Gun Gun => arm != null ? arm.gun : global::Gun.Fists;
        // you have it already: this is more rounds, or mending it
        public bool More => arm != null ? Arsenal.Owned(arm.gun) : armor != null && Armor.Has(armor.id);
        public bool Full => armor != null && (Armor.Has(armor.id) && Armor.Left(armor.id) > .985f || Better(armor.id)) || odd != null && odd.keep && Oddities.Has(odd.id);
        public int List => arm != null ? More ? arm.packPrice : arm.price : armor != null ? More ? armor.refill : armor.price : odd.price;
        public int Price => Tens(List * (1 - Discount) * (Angry ? 1.5f : 1));
        public string Amount => arm != null ? (More ? "+" : arm.thrown ? "" : "with ") + Rounds(arm, More ? arm.pack : Load(arm)) : armor != null ? More ? "mended" : $"{armor.points:0} points" : odd.Amount;
        public string Title => arm != null && More && !arm.thrown ? name + (Combat.Def(arm.gun).energy ? " cells" : " rounds") : armor != null && More ? name + " repair" : name;
        public void Give() { if (arm != null) { bool more = More; Arsenal.Give(arm.gun, more ? arm.pack : Load(arm)); } else if (armor != null) Armor.Give(armor.id); else if (odd != null) Oddities.Get(odd); }
        public GameObject Model(Transform t) => arm != null ? Arsenal.Model(arm.gun, t) : armor != null ? MarketProps.ArmorModel(armor.id, t) : MarketProps.OddModel(odd.id, t);
    }
    // rounds that come with a new gun, and how they are counted
    public static int Load(Arsenal.Item i) => Arsenal.First(i.gun);
    public static string Rounds(Arsenal.Item i, int n) { var d = Combat.Def(i.gun); if (i.thrown) return n + (n == 1 ? " piece" : " pieces"); if (d.energy) { int k = Mathf.Max(1, n / Mathf.Max(1, d.mag)); return k + (k == 1 ? " cell" : " cells"); } return n + (n == 1 ? " round" : " rounds"); }
    // suits replace each other: nobody sells you a thinner one than you wear
    static readonly string[] Suits = { "vest", "plate", "bulwark", "exo" }; public static bool Better(string id) { int i = Array.IndexOf(Suits, id); if (i < 0) return false; for (int k = i + 1; k < Suits.Length; k++) if (Armor.Has(Suits[k])) return true; return false; }
    static readonly List<Ware> stock = new List<Ware>(); static int made = -1;
    public static List<Ware> Stock
    {
        get
        {
            int n = Arsenal.ALL.Length * 1000 + Armor.ALL.Length * 100 + Oddities.ALL.Length; if (made == n) return stock; made = n; stock.Clear();
            foreach (var o in Oddities.ALL) stock.Add(new Ware { key = "o." + o.id, name = o.name, text = o.text, stats = o.stats, shelf = Shelf.Strange, danger = o.danger, odd = o, small = o.small, seller = SELLERS[Mathf.Clamp(o.seller, 0, 2)] });
            foreach (var i in Arsenal.ALL) if (i.kind != Arsenal.Kind.Normal) stock.Add(new Ware { key = "g." + i.gun, name = i.name, text = i.text, stats = i.stats, shelf = On(i.kind), danger = Danger(i.gun), arm = i, small = i.thrown, heavy = Heavy(i.gun), seller = For(On(i.kind), Heavy(i.gun), (int)i.gun) });
            foreach (var a in Armor.ALL) if (a.kind != Arsenal.Kind.Normal) stock.Add(new Ware { key = "a." + a.id, name = a.name, text = a.text, stats = ArmorStats(a), shelf = On(a.kind), danger = a.id == "exo" || a.id == "halo" ? 3 : 2, armor = a, heavy = a.id == "bulwark" || a.id == "exo", small = a.id == "halo", seller = For(On(a.kind), a.id == "bulwark" || a.id == "exo", a.price) });
            return stock;
        }
    }
    static Shelf On(Arsenal.Kind k) => k == Arsenal.Kind.Alien ? Shelf.Alien : k == Arsenal.Kind.Secret ? Shelf.Secret : Shelf.Military;
    static bool Heavy(Gun g) => g == global::Gun.Minigun || g == global::Gun.Launcher || g == global::Gun.Mgl || g == global::Gun.Flamer;
    static int Danger(Gun g) => g == global::Gun.Orbital || g == global::Gun.Singularity ? 5 : g == global::Gun.Minigun || g == global::Gun.Mgl || g == global::Gun.Flamer || g == global::Gun.Rail || g == global::Gun.Vapor ? 4 : 3;
    static string ArmorStats(Armor.Item a) => a.id == "rampart" ? $"Holds {a.points:0}. Stops everything from the front." : a.id == "halo" ? $"{a.points:0} points, comes back by itself." : a.id == "exo" ? $"{a.points:0} points. Punch harder, jump higher, fall softer." : $"{a.points:0} points. Explosions hurt half.";
    public static Ware Find(string key) { foreach (var w in Stock) if (w.key == key) return w; return null; }
    public static int Count(Shelf s) { int n = 0; foreach (var w in Stock) if (w.shelf == s) n++; return n; }
    public static int Tens(float v) => Mathf.Max(10, Mathf.RoundToInt(v / 10) * 10);

    // ------------------------------------------------------------------ what they think of you: discounts and faster feet, and what happens when you rob them
    public static int rep; static float angry; public static bool known, hinted; public static int deals, robbed;
    static readonly int[] NEED = { 0, 4, 10, 20, 36 }; public static readonly string[] Rank = { "Dry", "Damp", "Wet", "Soaked", "Drowned" }; static readonly float[] OFF = { 0, .04f, .08f, .12f, .18f }, FAST = { 1, .85f, .72f, .6f, .5f };
    public static int Level { get { int l = 0; for (int i = 0; i < NEED.Length; i++) if (rep >= NEED[i]) l = i; return l; } } public static float Discount => OFF[Level]; public static float Feet => FAST[Level]; public static bool Angry => angry > 0; public static float AngryLeft => angry;
    public static float Progress { get { int l = Level; return l >= NEED.Length - 1 ? 1 : Mathf.Clamp01((rep - NEED[l]) / (float)(NEED[l + 1] - NEED[l])); } }
    public const float DAY = 24 * 60;      // a game day in seconds
    public static void Like(int n) { int l = Level; rep = Mathf.Clamp(rep + n, 0, 60); if (Level > l) Text($"You are {Rank[Level].ToLowerInvariant()} now. {Mathf.RoundToInt(Discount * 100)} percent off, and we walk faster."); }
    public static void Anger(string why) { robbed++; rep = Mathf.Max(0, rep - 6); angry = DAY; Text(why + " Everything costs half as much again until tomorrow. And somebody is on the way to say hello."); MarketWorld.Squad(); }
    public static void Text(string t) { var c = Contacts.Get("neap"); if (c != null) Contacts.Receive(c, t); else Notify.Push(NAME, t, PhoneMarket.TEAL); }
    public static void Tell(string t) => Notify.Push(NAME, t, PhoneMarket.TEAL);

    // ------------------------------------------------------------------ orders: the cash changes hands when you meet (only the drone wants it first)
    public class Order { public string key, name, line; public int price, trap = -1, tries; public bool express, paid, sent, here, done, failed; public float t, hour; public Ware Ware => Find(key); public bool Live => !done && !failed; }
    public static readonly List<Order> orders = new List<Order>(), past = new List<Order>(); public const int DRONE = 350;
    public static string Status(Order o) => o.done ? "Yours" : o.failed ? o.line ?? "Fell through" : o.here ? "Here. Look around." : o.sent ? o.line ?? "On the way" : o.line ?? (o.express ? "The drone is warming up" : "Finding somebody brave");
    public static bool Place(Ware w, bool express, out string why)
    {
        int live = 0; foreach (var o in orders) if (o.Live) live++; why = G.busy ? "Not right now." : live >= MOST ? "Three at once is all anybody can carry." : w.armor != null && Better(w.armor.id) ? "You wear something better." : w.Full ? "You have that, and it is whole." : null; if (why != null) return false; int p = w.Price;
        foreach (var o in orders) if (o.Live && o.key == w.key && (w.armor != null || w.odd != null && w.odd.keep)) { why = "One is on its way to you already."; return false; }
        if (express) { if (!w.small) { why = "Too big for a drone."; return false; } p += DRONE; if (!Store.Pay(p, w.Title, out why, false)) return false; }
        else if (G.money < (p = Promo.Cash(p))) { why = $"They want cash when they meet you. You are ${p - G.money:N0} short."; return false; }
        orders.Add(new Order { key = w.key, name = w.Title, price = p, express = express, paid = express, t = express ? 3 : Random.Range(8f, 24f) * Feet, hour = G.timeOfDay }); Sfx.Play(Sfx.Chime, .3f, .6f); return true;
    }
    public static void Cancel(Order o) { if (!o.Live || o.here) return; if (o.paid) { Store.Refund(o.price, o.name); } Fail(o, "You called it off", o.sent ? 1 : 0); MarketWorld.CallOff(o); }
    public static void Done(Order o) { if (!o.Live) return; o.done = true; deals++; Like(1 + Mathf.Min(4, o.price / 6000)); File(o); Bus.Emit("market.done", o.name); }
    public static void Fail(Order o, string line, int cost = 0) { if (!o.Live) return; o.failed = true; o.line = line; if (cost > 0) Like(-cost); File(o); }
    static void File(Order o) { orders.Remove(o); past.Insert(0, o); while (past.Count > 12) past.RemoveAt(past.Count - 1); if (Phone.IsOpen) PhoneUI.Dirty(); }
    // back in the queue: they come again when it is quieter
    public static void Again(Order o, string line, float wait) { if (!o.Live) return; o.sent = o.here = false; o.line = line; o.t = wait; o.tries++; if (o.tries > 5) { if (o.paid) Store.Refund(o.price, o.name); Fail(o, "Nobody could get to you"); Tell($"We gave up on {o.name}. You are a hard person to find."); } }
    // one in twelve of the dangerous ones is not what it seems: 1 the police, 2 robbers
    public static int force = -1;      // the automated test decides
    public static int Trap(Ware w) { if (force >= 0) { int f = force; force = -1; return f; } if (w.shelf != Shelf.Military && w.shelf != Shelf.Secret || deals < 1 || Gfx.testing) return 0; return Random.value < 1 / 12f ? Random.value < .5f ? 1 : 2 : 0; }

    static float hintT;
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; if (angry > 0) { angry -= dt; if (angry <= 0) { angry = 0; Tell("Water under the bridge. Old prices are back."); } }
        if (!hinted && !Gfx.testing) { hintT += dt; if (hintT > 75 && !G.busy && !G.hud.Talking && G.wanted == 0) { hinted = true; Text("You look like somebody who buys things. Open Tides on your phone. Press the moon twice. We never wrote this."); } }
        for (int i = orders.Count - 1; i >= 0; i--) { if (i >= orders.Count) continue; var o = orders[i]; if (!o.Live || o.sent) continue; o.t -= dt; if (o.t > 0) continue; o.t = 1; var w = o.Ware; if (w == null) { Fail(o, "Sold to somebody else"); continue; } string hold = MarketWorld.Hold(o.express); if (hold != null) { o.line = hold; o.t = 2.5f; continue; } if (o.trap < 0) o.trap = o.express ? 0 : Trap(w); o.line = null; o.sent = true; if (o.express) { if (!MarketDrone.Express(o)) { o.sent = false; o.t = 2.5f; } } else if (!MarketWorld.Send(o)) { o.sent = false; o.t = 3; if (++o.tries > 8) Again(o, "Nobody gets through to you", 12); } }
        MarketWorld.Tick(dt); Oddities.Tick(dt); Arms.Tick(dt);
    }

    // ------------------------------------------------------------------ starting, saving
    public static void Init()
    {
        MarketWorld.Reset(); orders.Clear(); past.Clear(); rep = deals = robbed = 0; angry = 0; known = hinted = false; hintT = 0; force = -1; Oddities.Init(); Arms.Init();
        Contacts.Add(new Contact { id = "neap", name = "Unknown number", kind = "shop", color = PhoneMarket.TEAL, status = () => orders.Count == 0 ? "The tide is out" : orders[0].name + ": " + Status(orders[0]), onCall = c => G.hud.Say("Unknown number", orders.Count > 0 ? orders[0].name + ". " + Status(orders[0]) + "." : CALL[Random.Range(0, CALL.Length)]) });
    }
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    public static void Write(SaveData d) { d.market ??= new List<string>(); d.market.Clear(); d.market.Add($"bm|{rep}|{angry.ToString("0", IC)}|{(known ? 1 : 0)}|{(hinted ? 1 : 0)}|{deals}"); foreach (var o in orders) if (o.Live) d.market.Add($"bmo|{o.key}|{o.name}|{o.price}|{(o.express ? 1 : 0)}|{(o.paid ? 1 : 0)}|{o.trap}"); Oddities.Write(d); Arms.Write(d); }
    public static void Read(SaveData d)
    {
        MarketWorld.Reset(); orders.Clear(); past.Clear(); d.market ??= new List<string>(); foreach (var s in d.market)
        {
            var f = s.Split('|'); int N(int i) => i < f.Length && int.TryParse(f[i], NumberStyles.Integer, IC, out int v) ? v : 0;
            if (f[0] == "bm") { rep = Mathf.Clamp(N(1), 0, 60); angry = Mathf.Clamp(N(2), 0, DAY); known = N(3) > 0; hinted = N(4) > 0; deals = N(5); }
            else if (f[0] == "bmo" && f.Length >= 7 && Find(f[1]) != null && orders.Count < MOST) orders.Add(new Order { key = f[1], name = f[2], price = N(3), express = N(4) > 0, paid = N(5) > 0, trap = N(6), t = 15, hour = G ? G.timeOfDay : 0 });
        }
        Oddities.Read(d); Arms.Read(d);
    }
}
