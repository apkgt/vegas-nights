using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static PhoneUI;

// Easygone, the shop in your phone (easy come, easy gone): cars that are driven to your kerb, homes, shares, presents, food, guns and a
// bodyguard. Here: what there is, what you own, paying and saving. PhoneStorePages are the screens, PhoneStoreWorld the drivers and
// couriers, PhoneStoreShares the businesses, PhoneStoreGuard the hired hand, PhoneStoreTour the sightseeing flight.
public static class Store
{
    public const string NAME = "Easygone"; public static readonly Color ACC = Hex("ffb648"), PAGE = Hex("14110c"), CARDY = Hex("231d14"), CARDY2 = Hex("35291a"), GLOW = Hex("ffe3b0"); static Game G => Game.I; static Contact me; static bool ready;

    // ------------------------------------------------------------------ cars (prices as at Desert Motors; speed in km/h, the rest 0 to 1)
    public class Model { public CarType type; public string name, text; public int price; public float speed, grip, hull; }
    public static readonly Model[] CARS =
    {
        new Model { type = CarType.Taxi, name = "Retired Cab", price = 7000, speed = 223, grip = .42f, hull = .30f, text = "Nineteen years of gossip in the seats. The meter is off. Probably." },
        new Model { type = CarType.Sedan, name = "Meridian LX", price = 9500, speed = 223, grip = .42f, hull = .30f, text = "Four doors, zero drama. Your dentist drives one." },
        new Model { type = CarType.Suv, name = "Trailmaster", price = 16000, speed = 209, grip = .33f, hull = .42f, text = "Big enough to lose an argument in." },
        new Model { type = CarType.Ambulance, name = "Siesta Van", price = 19500, speed = 166, grip = .30f, hull = .50f, text = "A retired ambulance. The bed is included, the patients are not." },
        new Model { type = CarType.Pickup, name = "Mesa 1500", price = 24000, speed = 194, grip = .26f, hull = .41f, text = "Hauls gravel, couches and regrets." },
        new Model { type = CarType.Police, name = "Ex-Interceptor", price = 29000, speed = 252, grip = .64f, hull = .38f, text = "From a police auction. They did not check the glovebox." },
        new Model { type = CarType.Sport, name = "Vortex GT", price = 48000, speed = 331, grip = 1, hull = .27f, text = "All-wheel drive. Zero to court date in under four seconds." },
        new Model { type = CarType.Truck, name = "Dune Hauler", price = 62000, speed = 108, grip = .18f, hull = .88f, text = "Army surplus. The army says it was never surplus." },
        new Model { type = CarType.FireTruck, name = "Big Red", price = 85000, speed = 130, grip = .20f, hull = 1, text = "A whole fire engine. Nobody will ask why." },
    };
    static readonly Model ROADSTER = new Model { type = CarType.Roadster, name = "The Roadster", speed = 425, grip = 1, hull = .37f, text = "Found, not bought. It hisses when it is happy." };
    public static Model Of(CarType t) { foreach (var m in CARS) if (m.type == t) return m; return t == CarType.Roadster ? ROADSTER : CARS[1]; }
    public static readonly string[] COLORS = { "Crimson", "Midnight Black", "Pearl White", "Royal Blue", "Gunmetal", "Gold Rush", "Racing Green", "Sunset Orange", "Royal Purple", "Ice Blue", "Desert Sand", "Neon Pink" };
    public static int Nearest(Color c) { int b = 0; float bd = 9; for (int i = 0; i < Shops.COLORS.Length; i++) { var k = Shops.COLORS[i]; float d = Mathf.Abs(k.r - c.r) + Mathf.Abs(k.g - c.g) + Mathf.Abs(k.b - c.b); if (d < bd) { bd = d; b = i; } } return b; }

    // One car of yours. car is its body in the city; pos, yaw and health are kept for the times when there is none.
    public class Owned
    {
        public CarType type; public Color paint; public int paid; public Vector3 pos; public float yaw, health = 100; public Car car; public bool wreck, sunk, gift, rare, coming, moving; public float lost;
        public Model Kind => Of(type); public string Name => gift ? "My first Vortex" : Kind.name; public Vector3 At => car ? car.transform.position : pos; public bool Mine => car && G.player && G.player.car == car;
    }
    public static readonly List<Owned> garage = new List<Owned>(); public const int ROOM = 12, VALET = 40, PAINT = 350;
    static float Far(Vector3 a) { a -= G.PlayerPos; a.y = 0; return a.magnitude; }
    public static string Street(Vector3 p) { string s = World.Location(p, out var d); return string.IsNullOrEmpty(s) ? d : s; }
    public static string Where(Owned o) => o.sunk ? "At the bottom of a lake" : o.wreck ? "Burnt out" : StoreWorld.StatusOf(o) ?? (o.Mine ? "You are sitting in it" : Street(o.At) + ", " + Hud.Dist(Far(o.At)));
    static int Tens(float v) => Mathf.Max(0, Mathf.RoundToInt(v / 10) * 10);
    public static int SellPrice(Owned o) => o.gift || o.rare ? 0 : o.wreck ? Tens(o.Kind.price * .04f) : Tens(o.Kind.price * .55f * Mathf.Lerp(.35f, 1, 1 - StoreWorld.Damage(o)));
    public static int RepairPrice(Owned o) { float d = StoreWorld.Damage(o); return d < .01f ? 0 : Tens(40 + d * Mathf.Max(400, o.Kind.price * .09f)); }
    public static int RebuildPrice(Owned o) => o.gift ? 4000 : Tens(Mathf.Max(600, o.Kind.price * .18f));

    public static bool BuyCar(Model m, int color, out string why)
    {
        if (garage.Count >= ROOM) { why = "Your garage is full. Sell something first."; return false; } if (!Pay(m.price, m.name, out why)) return false;
        var o = new Owned { type = m.type, paint = Shops.COLORS[color], paid = m.price, pos = G.PlayerPos }; garage.Add(o); StoreWorld.Bring(o, true); return true;
    }
    public static bool Bring(Owned o, out string why)
    {
        why = null; if (o.wreck) why = "That one needs more than a driver."; else if (o.coming) why = "It is already on its way."; else if (o.Mine) why = "You are sitting in it."; else if (o.car && o.car.burning) why = "It is on fire. Nobody gets in there."; else if (o.car && Far(o.At) < 30) why = "It is right there. Turn around."; else if (StoreWorld.Taken(o)) why = "Somebody is sitting in it."; if (why != null) return false;
        if (!Pay(VALET, "Valet: " + o.Name, out why)) return false; StoreWorld.Bring(o, false); return true;
    }
    public static bool Repair(Owned o, out string why) { int p = RepairPrice(o); why = o.wreck ? "There is nothing left to repair." : p == 0 ? "It is as good as new." : G.wanted > 0 ? "Our mechanics do not work during a chase." : null; if (why != null || !Pay(p, "Repair: " + o.Name, out why)) return false; StoreWorld.Repair(o); return true; }
    public static bool Repaint(Owned o, int color, out string why) { why = o.wreck ? "Paint will not help it now." : G.wanted > 0 ? "Our painters do not work during a chase." : Nearest(o.paint) == color && Same(o.paint, Shops.COLORS[color]) ? "It has that colour already." : null; if (why != null || !Pay(PAINT, "New paint: " + o.Name, out why)) return false; StoreWorld.Paint(o, Shops.COLORS[color]); return true; }
    static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < .02f;
    public static bool Rebuild(Owned o, out string why) { why = !o.wreck || o.rare ? "Not this one." : null; if (why != null || !Pay(RebuildPrice(o), "Rebuilt: " + o.Name, out why)) return false; o.wreck = o.sunk = false; o.health = 100; o.car = null; o.pos = G.PlayerPos; StoreWorld.Bring(o, true); return true; }
    public static bool Sell(Owned o, out string why)
    {
        why = o.gift ? "You never sell your first car." : o.rare ? "Nobody could afford it." : o.coming ? "Wait until it has arrived." : o.Mine ? "Get out of it first." : null; if (why != null) return false; int p = SellPrice(o); garage.Remove(o); StoreWorld.Sold(o); Earn(p, "Sold: " + o.Name); return true;
    }

    // ------------------------------------------------------------------ the fighter jet: one of them, sold here and nowhere else
    public const string JET_NAME = "Desert Wraith"; public const int JET_PRICE = 150_000_000, JET_BRING = 25_000;
    public static bool JetOwned => Save.data != null && Save.data.jet;
    static Texture2D jetPic; public static Texture2D JetPic => jetPic ? jetPic : jetPic = Resources.Load<Texture2D>("Exotic/jet_shop");
    public static bool BuyJet(out string why)
    {
        if (JetOwned) { why = "You already have one. One is plenty."; return false; }
        if (!Pay(JET_PRICE, "Fighter jet: " + JET_NAME, out why)) return false;
        Save.data.jet = true; if (!Flight.Deliver()) Flight.ParkOwned(true); return true;
    }
    public static bool BringJet(out string why)
    {
        why = !JetOwned ? "You do not own one yet." : Flight.InOwnedJet ? "You are sitting in it." : G.wanted > 0 ? "Not during a chase." : null; if (why != null) return false;
        if (!Pay(JET_BRING, "Jet delivery: " + JET_NAME, out why)) return false;
        if (!Flight.Deliver()) { why = "No long, clear road near you for a take-off. Try one of the big boulevards."; Earn(JET_BRING, "Refund: jet delivery"); return false; }
        return true;
    }

    // ------------------------------------------------------------------ presents, medicine, food (ids as in Goods)
    public class Thing { public string id, name, text; public int price, heal; public float run; }
    public static readonly Thing[] GOODS =
    {
        new Thing { id = "flowers", name = "Flowers", price = 35, text = "Real ones. They wilt with dignity." }, new Thing { id = "chocolate", name = "Chocolates", price = 18, text = "Heart-shaped box, hip-shaped results." }, new Thing { id = "teddy", name = "Teddy bear", price = 45, text = "Has seen things. Says nothing." },
        new Thing { id = "perfume", name = "Perfume", price = 120, text = "Smells like rain and money." }, new Thing { id = "tickets", name = "Show tickets", price = 160, text = "Two seats, row C, magician optional." }, new Thing { id = "watch", name = "Gold watch", price = 950, text = "Runs five minutes late, like you." },
        new Thing { id = "ring", name = "Diamond ring", price = 2400, text = "One question, one knee, one rock." }, new Thing { id = "medkit", name = "Medkit", price = 80, text = "Puts you back together. Open your pockets to use it." }, new Thing { id = "armor", name = "Body armour", price = 650, text = "Takes the bullet for you. Open your pockets to put it on." },
    };
    public static readonly Thing[] FOOD =
    {
        new Thing { id = "burger", name = "Double Regret Burger", price = 14, heal = 45, text = "Two patties, one nap." }, new Thing { id = "pizza", name = "Sunburn Pizza", price = 18, heal = 60, text = "Red, hot and peeling." }, new Thing { id = "tacos", name = "Three Fat Tacos", price = 11, heal = 35, text = "Nobody stops at two." },
        new Thing { id = "noodles", name = "Midnight Noodles", price = 13, heal = 40, text = "Best after bad decisions." }, new Thing { id = "shake", name = "Rhinestone Shake", price = 8, heal = 20, text = "Pink, loud and sweet." }, new Thing { id = "coffee", name = "Getaway Coffee", price = 6, heal = 10, run = 60, text = "You run faster for a minute." },
    };
    public static Thing Good(string id) { foreach (var t in GOODS) if (t.id == id) return t; return null; }
    public static bool BuyGood(Thing t, out string why) { if (!Pay(t.price, t.name, out why)) return false; Goods.Add(t.id); return true; }
    public static bool Use(string id, out string why)
    {
        why = null; if (id == "medkit") { if (!Goods.Has(id)) why = "You have none left."; else if (G.health >= 100) why = "You are fine. Save it."; if (why != null) return false; Goods.Take(id); G.health = 100; G.hurtFlash = 0; Sfx.Play(Sfx.Chime, .5f, 1.2f); G.hud.Toast("PATCHED UP", new Color(.6f, 1, .7f)); return true; }
        if (id == "armor") { bool real = Armor.Of("vest") != null; if (!Goods.Has(id)) why = "You have none left."; else if (real && Market.Better("vest")) why = "You wear something better."; else if (real ? Armor.Has("vest") && Armor.Left("vest") > .985f : G.armor >= 100) why = "Your vest is still good."; if (why != null) return false; Goods.Take(id); if (real) { Armor.Give("vest"); return true; } G.armor = 100; Sfx.Play(Sfx.Chime, .5f, .9f); G.hud.Toast("VEST ON", new Color(.6f, .8f, 1)); return true; }
        why = Good(id) != null ? "Give it to somebody you like." : "Nothing happens."; return false;
    }
    public static void Eat(Thing t) { float h = G.health; G.health = Mathf.Min(100, G.health + t.heal); if (t.run > 0) G.player.sprintBoost = Mathf.Max(G.player.sprintBoost, t.run); int n = Mathf.RoundToInt(G.health - h); G.hud.Toast(n > 0 ? $"+{n} HEALTH" : t.run > 0 ? "WIDE AWAKE" : "DELICIOUS", new Color(.6f, 1, .7f)); Sfx.Play(Sfx.Chime, .45f, 1.15f); }
    public static bool Order(Thing t, out string why) { if (!StoreWorld.CanOrder(out why) || !Pay(t.price, t.name, out why)) return false; StoreWorld.Courier("food", t.id, t.name, t.price, () => Eat(t)); return true; }

    // ------------------------------------------------------------------ guns, at the gun store's prices
    public static readonly Gun[] GUNS = { Gun.Pistol, Gun.Smg, Gun.Shotgun, Gun.Rifle, Gun.Launcher, Gun.Grenade };
    static bool Got(Gun g) => g == Gun.Grenade || G.player.has[(int)g];
    public static int GunPrice(Gun g) { var d = Combat.Def(g); return Got(g) ? d.packPrice : d.price; }
    public static int GunRounds(Gun g) { var d = Combat.Def(g); return Got(g) ? d.pack : d.mag * 3; }
    public static string GunText(Gun g) => g == Gun.Grenade ? $"{GunRounds(g)} of them" : Got(g) ? $"{GunRounds(g)} rounds" : $"with {GunRounds(g)} rounds";
    public static bool OrderGun(Gun g, out string why) { int n = GunRounds(g); string name = Combat.Def(g).name + (Got(g) && g != Gun.Grenade ? " rounds" : ""); int p = GunPrice(g); if (!StoreWorld.CanOrder(out why) || !Pay(p, name, out why)) return false; StoreWorld.Courier("guns", g + ":" + n, name, p, () => GiveGun(g, n)); return true; }
    // armour by courier, at the gun shop's prices; worn already: it is mended
    public static bool OrderArmor(Armor.Item a, out string why) { bool has = Armor.Has(a.id); int p = has ? a.refill : a.price; if (Market.Better(a.id)) { why = "You wear something better."; return false; } if (has && Armor.Left(a.id) > .985f) { why = "It is whole."; return false; } foreach (var x in StoreWorld.Parcels) if (x.key == "armor:" + a.id) { why = "It is on its way already."; return false; } if (!StoreWorld.CanOrder(out why) || !Pay(p, a.name, out why)) return false; StoreWorld.Courier("guns", "armor:" + a.id, a.name, p, () => Armor.Give(a.id)); return true; }
    public static void GiveGun(Gun g, int n) { G.player.Give(g, n); Sfx.Play(Sfx.Reload, .7f); G.hud.Toast($"{Combat.Def(g).name.ToUpper()}  +{n}", new Color(1, .72f, .35f)); }

    // ------------------------------------------------------------------ paying: every purchase has its own line in the Wallet
    public static bool Pay(int price, string label, out string why, bool counts = true)
    {
        int full = price; price = Promo.Price(price); if (price < full) Promo.Use(); why = G.money >= price ? null : $"You need ${price - G.money:N0} more."; if (why != null) { Sfx.Play(Sfx.Dry, .4f); return false; } G.money -= price; PhoneWallet.Note(label, -price); Sfx.Play(Sfx.Cash, .7f); Bus.Emit("store.bought", label); if (counts) Shares.Spent(price); if (Oddities.Gold && price >= 20) { int back = Mathf.Max(1, price / 20); G.money += back; PhoneWallet.Note("Gold cash back", back); } return true;
    }
    public static void Earn(int n, string label) { if (n <= 0) return; G.money += n; PhoneWallet.Note(label, n); Sfx.Play(Sfx.Cash, .7f); }
    public static void Refund(int n, string label) => Earn(n, "Refund: " + label);
    public static void Tell(string text) { Notify.Push(NAME, text, ACC); }

    // ------------------------------------------------------------------ the number in your contacts
    static string StatusLine() { var l = StoreWorld.Jobs; return l.Count == 0 ? "Always open" : l.Count == 1 ? l[0].name + ": " + l[0].status : l.Count + " deliveries on the way"; }
    static void Answer(Contact c)
    {
        var l = StoreWorld.Jobs; if (l.Count > 0) { G.hud.Say(NAME, l[0].name + ". " + Cap(l[0].status) + "."); return; }
        if (G.wanted >= 3) G.hud.Say("Easygone", "We can hear the sirens from here. Call back when they are gone."); else if (UnityEngine.Random.value < .5f) G.hud.Say("Easygone", "Easygone, easy come. What do you want, and how fast?"); else G.hud.Say("Easygone", "Easygone. If you can afford it, you do not need it. We sell it anyway.");
    }
    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    static List<(string label, Action act)> Options(Contact c)
    {
        var l = new List<(string, Action)>(); string why; Owned best = null; float bd = 1e9f; foreach (var o in garage) if (!o.wreck && !o.coming && !o.Mine && Far(o.At) > 30 && Far(o.At) < bd) { bd = Far(o.At); best = o; }
        if (best != null) l.Add(($"Bring my {best.Kind.name}  (${VALET})", () => G.hud.Say(NAME, Bring(best, out why) ? "A driver is on the way to it." : why))); l.Add(("A burger, please  ($14)", () => { if (Order(FOOD[0], out why)) G.hud.Say("Easygone", "One burger, coming up. Stay near a street."); else G.hud.Say(NAME, why); })); if (StoreGuard.Active) l.Add(("Send my bodyguard home", () => { StoreGuard.SendHome(); G.hud.Say("Easygone", "We will pass it on. Stay away from windows."); })); return l;
    }

    // ------------------------------------------------------------------ starting, saving, loading
    public static void Init()
    {
        StoreTour.Stop(); StoreWorld.Reset(); StoreGuard.Reset(); garage.Clear(); Shares.Reset(); gifts.Clear(); Save.writing -= Write; Save.writing += Write; Save.reading -= Read; Save.reading += Read;
        me = Contacts.Add(new Contact { id = "easygone", name = NAME, kind = "shop", color = ACC, female = true, status = StatusLine, onCall = Answer, options = Options }); Market.Init(); ready = true;
    }
    public static void OnBus(string e, object a) { Shares.OnBus(e, a); }
    public static void Tick(float dt) { if (!ready) Init(); if (gifts.Count > 0 && G.started && !G.busy) { foreach (var f in gifts) f(); gifts.Clear(); Tell("Your last order was waiting for you."); } Shares.Tick(dt); StoreWorld.Tick(dt); StoreGuard.Tick(dt); Market.Tick(dt); }
    static readonly List<Action> gifts = new List<Action>(); static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string F(float f) => f.ToString("0.##", IC); static float P(string s) => float.TryParse(s, NumberStyles.Float, IC, out float f) ? f : 0;
    public static string Pack(Owned o) { var p = o.At; return string.Join("|", "car", o.type.ToString(), ColorUtility.ToHtmlStringRGB(o.paint), F(p.x), F(p.y), F(p.z), F(o.car ? o.car.transform.eulerAngles.y : o.yaw), F(o.car ? o.car.health : o.health), o.paid.ToString(IC), (o.gift ? "g" : "") + (o.wreck ? "w" : "") + (o.sunk ? "s" : "") + (o.coming ? "m" : "")); }
    public static Owned Unpack(string s)
    {
        var f = s.Split('|'); if (f.Length < 10 || f[0] != "car" || !Enum.TryParse(f[1], out CarType t) || t == CarType.Roadster || t == CarType.Tank) return null; var o = new Owned { type = t, paint = Hex(f[2]), pos = new Vector3(P(f[3]), P(f[4]), P(f[5])), yaw = P(f[6]), health = Mathf.Clamp(P(f[7]), 12, 100), paid = (int)P(f[8]), gift = f[9].Contains("g"), wreck = f[9].Contains("w"), sunk = f[9].Contains("s"), moving = f[9].Contains("m") }; return o;
    }
    public static void Write(SaveData d) { d.cars.Clear(); foreach (var o in garage) if (!o.rare) d.cars.Add(Pack(o)); foreach (var j in StoreWorld.Parcels) d.cars.Add("order|" + j.kind + "|" + j.key + "|" + j.name); Shares.Write(d); Market.Write(d); }
    public static void Read(SaveData d)
    {
        garage.Clear(); gifts.Clear(); d.cars ??= new List<string>(); d.shares ??= new List<string>(); foreach (var s in d.cars)
        {
            if (s.StartsWith("car|")) { var o = Unpack(s); if (o != null && garage.Count < ROOM) garage.Add(o); continue; }
            var f = s.Split('|'); if (f.Length < 4 || f[0] != "order") continue; if (f[1] == "food") { foreach (var t in FOOD) if (t.id == f[2]) { var x = t; gifts.Add(() => Eat(x)); } } else if (f[1] == "guns") { int i = f[2].IndexOf(':'); if (f[2].StartsWith("armor:")) { string id = f[2].Substring(6); if (Armor.Of(id) != null) gifts.Add(() => Armor.Give(id)); } else if (i > 0 && Enum.TryParse(f[2].Substring(0, i), out Gun g) && int.TryParse(f[2].Substring(i + 1), out int n)) gifts.Add(() => GiveGun(g, n)); }
        }
        Shares.Read(d); StoreWorld.Loaded(); Market.Read(d);
    }
}
