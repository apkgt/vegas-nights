using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static PhoneUI;

// Shares in the businesses of the city. Prices drift, news on Yowl and what really happens move them, and at nine every morning they
// pay. Rob a place you own a piece of and you have robbed yourself: the price falls and the next mornings pay less.
public static class Shares
{
    public const int TOTAL = 1000, BOSS = 500, PAYHOUR = 9; const float FEE = .02f; static Game G => Game.I;
    public class Biz
    {
        public string id, name, what, icon; public Color c; public float basis, price, open, rate; public string[] kinds, good, bad; public int own; public float cost, hurt, jolt; public readonly List<float> hist = new List<float>(); public readonly List<(string text, float by, float hour)> news = new List<(string, float, float)>();
        public float Change => open > 0 ? price / open - 1 : 0; public bool Boss => own >= BOSS; public int Value => Mathf.FloorToInt(price * own); public float PerDay => price * rate * (Boss ? 1.25f : 1) * (1 - Mathf.Min(.9f, hurt)); public int Daily => Mathf.FloorToInt(PerDay * own);
    }
    static Biz B(string id, string name, string icon, string col, float price, float rate, string kinds, string what, string[] good, string[] bad) => new Biz { id = id, name = name, icon = icon, c = Hex(col), basis = price, price = price, open = price, rate = rate, kinds = kinds.Split(','), what = what, good = good, bad = bad };
    public static readonly List<Biz> all = new List<Biz>
    {
        B("mart", "24/7 Mart", "burger", "e5484d", 42, .030f, "mart", "Corner stores that never sleep. Neither do the hot dogs.", new[] { "24/7 Mart sells its millionth hot dog. Nobody asks about the first one.", "24/7 Mart buys a second microwave for every store. Analysts call it bold." }, new[] { "Slushie machines at 24/7 Mart are down again. Grown men weep.", "Man finds his own wallet in a 24/7 Mart hot dog. Shares slip." }),
        B("cab", "Rattlesnake Cabs", "car", "f5c518", 28, .032f, "cab", "Yellow cars, long stories.", new[] { "Rattlesnake Cabs fixes the air conditioning in one car. Riders fight over it.", "Every cab in town is taken tonight. Rattlesnake is smiling." }, new[] { "Rattlesnake driver takes a shortcut through a fountain. Again.", "Survey: riders would rather walk than hear the boat story again." }),
        B("casino", "Double Down Casinos", "star", "d9a441", 118, .024f, "casino", "The house always wins. Now you are a brick of it.", new[] { "Double Down reports record losses. Not theirs. Ours.", "A whale lands at Double Down and leaves as a goldfish." }, new[] { "Dentist wins four jackpots in one night. Double Down checks the machines twice.", "Double Down dealer deals himself a holiday. Cameras missed it." }),
        B("gas", "Desert Fuel Group", "flame", "f97316", 36, .028f, "gas", "Every gas station from here to the hills.", new[] { "Heat wave: everybody drives two blocks. Desert Fuel sells out of ice and gas.", "Desert Fuel adds premium air for tyres. People pay." }, new[] { "Desert Fuel pump gives gas for free for one hour. The hour lasts all day.", "Clean restroom found at Desert Fuel. Costs blamed." }),
        B("guns", "Silver State Arms", "gun", "94a3b8", 64, .026f, "guns", "Nine kinds of no.", new[] { "Silver State Arms runs a two-for-one. The line has a line.", "Strange lights in the sky. Silver State Arms opens early." }, new[] { "Silver State Arms background check finds a goat with a permit.", "Quiet week in town. Silver State Arms sells one sling." }),
        B("chapel", "Quick Decisions Chapel", "heart", "ec4899", 17, .036f, "chapel", "Thirty-minute weddings, five-minute refunds.", new[] { "Quick Decisions Chapel marries a couple in the drive-through. Fries included.", "Valentine crowd at the chapel. Organist asks for a raise." }, new[] { "Quick Decisions Chapel marries the wrong two people. They seem happy, which is worse.", "Three refunds before lunch at the chapel." }),
        B("motors", "Desert Motors", "key", "38bdf8", 75, .022f, "dealer", "New cars, old tricks.", new[] { "Desert Motors sells a sports car to a man with no road.", "Desert Motors lot empty by noon. The balloon man is worried." }, new[] { "Desert Motors test drive ends in a swimming pool.", "Inflatable tube man at Desert Motors files for overtime." }),
        B("bank", "Copper State Bankers", "shield", "34d399", 152, .019f, "bank,atm,van", "The banks, their cash machines and the armoured vans between them.", new[] { "Copper State Bankers invent a fee for noticing fees.", "Bank vault door voted best door. Third year running." }, new[] { "Bank leaves the vault on the latch. Only overnight, they say.", "Cash machine on the Strip apologises and eats nine cards." }),
        B("gems", "Carat & Stick Jewellers", "star", "a78bfa", 96, .021f, "jeweller", "Shiny things behind thick glass.", new[] { "Carat & Stick sells a ring you can see from space. Visitors take note.", "Apology season. Carat & Stick cannot keep up." }, new[] { "Carat & Stick diamond turns out to be very good glass.", "Four engagements called off in one day. Carat & Stick takes back four rings." }),
        B("threads", "Threads Clothing", "user", "f472b6", 24, .029f, "clothes", "Loud shirts for quiet people.", new[] { "Everybody on the Strip wears the flamingo shirt. Threads orders more flamingos.", "Threads sequin jacket seen on a mayor." }, new[] { "Threads trousers split at a wedding. On camera. Twice.", "Moths." }),
        B("yowl", "Yowl", "coyote", "ff7a4d", 58, .014f, "yowl", "The app you are addicted to. Somebody earns on that.", new[] { "Yowl is down for a minute. The city goes outside, hates it, comes back.", "Yowl adds a second button. Users call it genius." }, new[] { "Yowl update makes every coyote upside down.", "Grandmother posts in capitals until Yowl servers melt." }),
        B("easy", "Easygone", "bag", "ffb648", 88, .020f, "easygone", "Us. Every dollar you spend here comes back a little.", new[] { "Easygone courier delivers a couch by unicycle. Five stars.", "Easygone now delivers deliveries." }, new[] { "Easygone drops four hundred rubber ducks on the interstate.", "Easygone courier found asleep in a parcel. Addressed to himself." }),
    };
    public static Biz Get(string id) => all.Find(b => b.id == id);
    static float tickT, newsT, hour = -1, boomT, paidAt = -9999; public static int lastPaid, paidEver; static int newsAt; const int KEEP = 44;

    // ------------------------------------------------------------------ dealing
    public static int Cost(Biz b, int n) => Mathf.CeilToInt(b.price * n - .0001f); public static int Return(Biz b, int n) => Mathf.FloorToInt(b.price * n * (1 - FEE));
    public static bool Buy(Biz b, int n, out string why)
    {
        n = Mathf.Min(n, TOTAL - b.own); if (n <= 0) { why = "You own all of it. There is no more."; return false; } int p = Cost(b, n); if (!Store.Pay(p, $"{n} x {b.name}", out why, false)) return false; bool boss = b.Boss; b.own += n; b.cost += p; if (b.Boss && !boss) { G.hud.Toast("YOU RUN " + b.name.ToUpper(), b.c); Store.Tell($"You own more than half of {b.name}. They call you boss now and pay you a quarter more."); } return true;
    }
    public static bool Sell(Biz b, int n, out string why) { n = Mathf.Min(n, b.own); why = n <= 0 ? "You have none of these." : null; if (why != null) return false; int r = Return(b, n); b.cost -= b.cost * n / b.own; b.own -= n; if (b.own == 0) b.cost = 0; Store.Earn(r, $"Sold {n} x {b.name}"); return true; }
    public static int Worth { get { int v = 0; foreach (var b in all) v += b.Value; return v; } }
    public static int Tomorrow { get { int v = 0; foreach (var b in all) v += b.Daily; return v; } }

    // ------------------------------------------------------------------ what moves them
    static void Move(Biz b, float by, string line = null) { b.price = Mathf.Clamp(b.price * (1 + by * .4f), b.basis * .3f, b.basis * 3); b.jolt += by * .6f; if (line == null) return; b.news.Insert(0, (line, by, G ? G.timeOfDay : 0)); while (b.news.Count > 4) b.news.RemoveAt(b.news.Count - 1); }
    static void Both(string id, float by, string line = null) { var b = Get(id); if (b != null) Move(b, by, line); }
    // somebody has read tomorrow's paper
    public static void Tip(Biz b, float by, string line) { Move(b, by / .4f, line); Yowl.Wire(line); }
    public static void Spent(int n) { Both("easy", Mathf.Min(.006f, n / 3000000f)); }
    public static void OnBus(string e, object a)
    {
        switch (e)
        {
            case "robbed": if (a is RobInfo r) Robbed(r); break; case "taxi.done": Both("cab", .012f); break; case "date.done": Both("chapel", .02f); break; case "mission.done": Both("casino", .006f); break; case "boom": if (Time.time > boomT) { boomT = Time.time + 8; Both("gas", -.004f); Both("guns", .003f); } break;
            case "stars": if (a is int s && s >= 4) { Both("casino", -.012f); Both("guns", .014f); } break; case "aliens.begin": foreach (var b in all) Move(b, b.id == "guns" ? .06f : -.06f, "Something is in the sky. Markets would like to go home."); break; case "aliens.end": foreach (var b in all) Move(b, a is bool w && w ? .07f : .03f, a is bool w2 && w2 ? "The sky is open again. So are the markets." : null); break;
            case "post": if (a is Post p && p.mine) Both("yowl", .004f); break; case "wedding": Both("chapel", .05f); Both("gems", .03f); break;
        }
    }
    // a hold-up at one of its places
    static void Robbed(RobInfo r)
    {
        string k = (r.kind ?? "").ToLowerInvariant(); foreach (var b in all)
        {
            if (Array.IndexOf(b.kinds, k) < 0) continue; float size = Mathf.Clamp(r.amount / 60000f, 0, .06f), fall = .035f + size; string line = $"Robbery at {PhoneWallet.Nice(r.place)}. {b.name} shares reach for the antacids."; if (b.own > 0) { fall = fall * 1.5f + .03f + .05f * b.own / TOTAL; b.hurt = Mathf.Min(.9f, b.hurt + .35f); Store.Tell($"You just robbed your own business. {b.name} will pay less for a while."); } Move(b, -fall, line);
        }
    }
    static void News()
    {
        // somebody you own a piece of makes the news more often
        Biz b = null; for (int i = 0; i < 4; i++) { var c = all[UnityEngine.Random.Range(0, all.Count)]; if (b == null || c.own > 0 && UnityEngine.Random.value < .5f) b = c; } bool good = UnityEngine.Random.value < (b.price > b.basis * 1.5f ? .35f : b.price < b.basis * .7f ? .7f : .54f); var l = good ? b.good : b.bad; string line = l[(newsAt++ + UnityEngine.Random.Range(0, l.Length)) % l.Length]; float by = UnityEngine.Random.Range(.025f, .07f) * (good ? 1 : -1); Move(b, by, line); Yowl.Wire(line);
    }
    static void Step()
    {
        foreach (var b in all)
        {
            float pull = (b.basis / b.price - 1) * .006f, noise = (UnityEngine.Random.value + UnityEngine.Random.value - 1) * .011f, j = Mathf.Abs(b.jolt) < .002f ? b.jolt : b.jolt * .45f; b.jolt -= j; b.price = Mathf.Clamp(b.price * (1 + pull + noise + j), b.basis * .3f, b.basis * 3); b.hist.Add(b.price); if (b.hist.Count > KEEP) b.hist.RemoveAt(0); b.hurt = Mathf.Max(0, b.hurt - .0012f);
        }
        if (Phone.IsOpen) Dirty();
    }
    // nine o'clock: everything you own pays (less when the last time was only a moment ago, somebody who sleeps all day sells nothing)
    public static void Pay()
    {
        int sum = 0, n = 0; foreach (var b in all) { b.open = b.price; if (b.own > 0) { sum += b.Daily; n++; } } sum = Mathf.FloorToInt(sum * Mathf.Clamp((Time.time - paidAt) / 300, .1f, 1)); lastPaid = sum; if (sum <= 0) return; paidAt = Time.time; paidEver += sum; Store.Earn(sum, n == 1 ? "Your share paid" : "Your shares paid"); G.hud.Toast($"SHARES  +${sum:N0}", new Color(.5f, 1, .6f)); Store.Tell($"Good morning. Your {(n == 1 ? "business" : n + " businesses")} paid ${sum:N0}.");
    }
    public static void Tick(float dt)
    {
        // the clock may also jump (sleep, a long ride): paid once for every nine o'clock that was passed on the way
        float h = G.timeOfDay; if (hour < 0) hour = h; float go = Mathf.Repeat(h - hour, 24); if (go > 0 && go < 15) { if (Mathf.Repeat(PAYHOUR - hour, 24) is float left && left > 0 && left <= go) Pay(); } hour = h;
        tickT -= dt; if (tickT <= 0) { tickT = 9; Step(); } newsT -= dt; if (newsT <= 0) { newsT = UnityEngine.Random.Range(75f, 130f); News(); }
    }

    // ------------------------------------------------------------------ starting and saving: id=own=cost=price=open=hurt
    public static void Reset()
    {
        foreach (var b in all) { b.price = b.open = b.basis * UnityEngine.Random.Range(.92f, 1.1f); b.own = 0; b.cost = b.hurt = b.jolt = 0; b.news.Clear(); Fill(b); } tickT = 9; newsT = 50; hour = -1; boomT = 0; paidAt = -9999; lastPaid = paidEver = 0;
    }
    // some days of history, so that a chart is not empty on the first morning
    static void Fill(Biz b) { b.hist.Clear(); float p = b.price; for (int i = 0; i < KEEP; i++) { b.hist.Insert(0, p); p = Mathf.Clamp(p * (1 + (UnityEngine.Random.value + UnityEngine.Random.value - 1) * .016f + (p / b.basis - 1) * -.006f), b.basis * .4f, b.basis * 2.4f); } }
    static readonly CultureInfo IC = CultureInfo.InvariantCulture; static float P(string s) => float.TryParse(s, NumberStyles.Float, IC, out float f) ? f : 0; static string F(float f) => f.ToString("0.###", IC);
    public static void Write(SaveData d) { d.shares.Clear(); foreach (var b in all) d.shares.Add(string.Join("=", b.id, b.own.ToString(IC), F(b.cost), F(b.price), F(b.open), F(b.hurt))); }
    public static void Read(SaveData d)
    {
        if (d.shares == null) return; foreach (var s in d.shares) { var f = s.Split('='); if (f.Length < 6) continue; var b = Get(f[0]); if (b == null || !int.TryParse(f[1], out int n)) continue; b.own = Mathf.Clamp(n, 0, TOTAL); b.cost = P(f[2]); float p = P(f[3]); if (p > 0) b.price = Mathf.Clamp(p, b.basis * .3f, b.basis * 3); float o = P(f[4]); b.open = o > 0 ? o : b.price; b.hurt = Mathf.Clamp(P(f[5]), 0, .9f); Fill(b); }
        hour = -1;
    }
}
