using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// Shop menus: 24/7 Mart (food/health), Threads (outfits), Desert Motors (buy cars), Paint & Go (respray, lose wanted), casinos (slots,
// roulette, blackjack). Silver State Arms has its own panel (GunStore.cs). With a gun in your hand every menu also offers to rob the place.
public static class Shops
{
    class Item { public string name, desc; public int price; public bool color, rob; public System.Func<string> buy; }
    public static StoreSpot open; static readonly List<Item> items = new List<Item>(); static int sel, colorIdx, openFrame; static string status = "";
    static float spinT; static string spinText = ""; static System.Func<string> spinDone;
    static readonly string[] SYM = { "7", "BAR", "CHERRY", "BELL", "LEMON", "STAR" };
    public static readonly Color[] COLORS = { Hex("c8143f"), Hex("111214"), Hex("f2f2f0"), Hex("1f4fa8"), Hex("8a8f96"), Hex("e3b505"), Hex("1d6b45"), Hex("ff6a13"), Hex("5b2a86"), Hex("7fd3e8"), Hex("caa472"), Hex("ff3f8e") };
    static readonly string[] COLOR_NAMES = { "Crimson", "Midnight Black", "Pearl White", "Royal Blue", "Gunmetal", "Gold Rush", "Racing Green", "Sunset Orange", "Royal Purple", "Ice Blue", "Desert Sand", "Neon Pink" };
    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    static Game G => Game.I;

    public static StoreSpot Nearby(Vector3 p, bool inCar)
    {
        foreach (var s in World.stores)
        {
            if ((s.kind == StoreKind.Paint) != inCar) continue;
            float dx = p.x - s.pos.x, dz = p.z - s.pos.z; if (dx * dx + dz * dz > 400) continue; if ((dx * dx + dz * dz < s.radius * s.radius || Robbery.AtCounter(s, p)) && !Robbery.Hides(s)) return s;
        }
        return null;
    }

    public static void Open(StoreSpot s)
    {
        if (Robbery.Hides(s)) return; open = s; sel = 0; status = ""; openFrame = Time.frameCount; colorIdx = Random.Range(0, COLORS.Length); spinT = 0;
        if (s.kind == StoreKind.Guns) { G.SetMenu(true); Sfx.Play(Sfx.Chime, .6f); GunStore.Begin(s); return; }
        Build(); G.SetMenu(true); Sfx.Play(Sfx.Chime, .6f); Refresh();
    }
    public static void Close() { open = null; GunStore.End(); G.SetMenu(false); }

    static Item Add(string n, int price, string desc, System.Func<string> buy, bool color = false) { var it = new Item { name = n, price = price, desc = desc, buy = buy, color = color }; items.Add(it); return it; }
    static string Heal(int amt) { if (G.health >= 100) return "You're already at full health."; G.health = Mathf.Min(100, G.health + amt); return $"+{amt} health"; }

    static void Build()
    {
        items.Clear();
        switch (open.kind)
        {
            case StoreKind.Mart:
                Add("Bottled Water", 3, "Ice cold. Restores 10 health.", () => Heal(10));
                Add("Hot Dog", 6, "Gas-station classic. Restores 25 health.", () => Heal(25));
                Add("Breakfast Burrito", 9, "Restores 40 health.", () => Heal(40));
                Add("Glass Bottle Soda", 4, "Cold and fizzy, in real glass. Hold C to drink; toss it when it is empty.", () => Drinks.GivePlayer());
                Add("Energy Drink", 5, "Restores 10 health and boosts sprint speed for a minute.", () => { G.player.sprintBoost = 60; Heal(10); return "Sprint boosted for 60 s"; });
                Add("First Aid Kit", 60, "Restores you to full health.", () => { G.health = 100; return "Fully healed"; });
                Add("Scratch Ticket", 10, "Win up to $1,000.", () =>
                {
                    float r = Random.value; int win = r < .02f ? 1000 : r < .1f ? 100 : r < .4f ? 20 : 0;
                    G.money += win; if (win > 0) Sfx.Play(win >= 100 ? Sfx.Jackpot : Sfx.Cash); return win > 0 ? $"Winner! +${win:N0}" : "No luck this time.";
                });
                break;
            case StoreKind.Clothes:
                void Fit(string n, int p, string shirt, string pants, string shoes) => Add(n, p, "Change into this outfit.", () =>
                { var o = G.player.outfit; o.shirt = Hex(shirt); o.pants = Hex(pants); o.shoes = Hex(shoes); G.player.outfit = o; G.player.body.SetOutfit(o); return "Looking sharp."; });
                Fit("Strip Casual", 80, "f3efe6", "c9b28a", "6b4a2f"); Fit("High Roller", 350, "151517", "1a1a1d", "0b0b0b"); Fit("Desert Rat", 60, "6b7044", "c2a57a", "5a4632");
                Fit("Neon Nights", 120, "ff3f8e", "f2f0ea", "f2f0ea"); Fit("Blue Collar", 45, "1e2f55", "3b5c8a", "2b2118"); Fit("Showman", 500, "d9a520", "111111", "0b0b0b");
                Fit("Track Suit", 90, "b3121e", "b3121e", "f2f2f2"); Fit("Pool Party", 70, "37c6c0", "f4d35e", "f2f2f2");
                void Hair(string n, string c) => Add("Hair dye: " + n, 40, "New hair colour.", () => { var o = G.player.outfit; o.hair = Hex(c); G.player.outfit = o; G.player.body.SetOutfit(o); return "Fresh look."; });
                Hair("Platinum", "e8dcc0"); Hair("Jet Black", "0c0a09"); Hair("Copper", "a0461e");
                break;
            case StoreKind.Dealer:
                void CarItem(string n, CarType t, int p, string d) => Add(n, p, d + "  (Left/Right picks the colour)", () =>
                {
                    var spot = open.spawn + Quaternion.Euler(0, open.spawnYaw, 0) * Vector3.forward * Random.Range(-8f, 8f);
                    var c = Car.Spawn(t, spot, open.spawnYaw, COLORS[colorIdx]); c.owned = true; c.handbrake = true;
                    return $"Your {COLOR_NAMES[colorIdx]} {n} is waiting at the curb outside.";
                }, true);
                CarItem("Meridian LX", CarType.Sedan, 9500, "Reliable four-door sedan.");
                CarItem("Trailmaster", CarType.Suv, 16000, "Big, heavy SUV. Shrugs off traffic.");
                CarItem("Vortex GT", CarType.Sport, 48000, "All-wheel-drive supercar. 0-100 in under 4 s.");
                CarItem("Mesa 1500", CarType.Pickup, 24000, "Crew-cab pickup truck.");
                CarItem("Retired Cab", CarType.Taxi, 7000, "Ex-taxi with plenty of life left.");
                break;
            case StoreKind.Paint:
                Add("Respray & Repair", 200 + 150 * G.wanted, "New paint, full repair, and the cops lose track of you. (Left/Right picks the colour)", () =>
                {
                    var c = G.player.car; if (!c) return "You need a car.";
                    c.SetPaint(COLORS[colorIdx]); c.Repair(); bool had = G.wanted > 0; G.ClearWanted();
                    return had ? "Fresh paint. The cops have lost you." : "Fresh paint, good as new.";
                }, true);
                Add("Repair Only", 120, "Fix the car up.", () => { if (!G.player.car) return "You need a car."; G.player.car.Repair(); return "Repaired."; });
                break;
            case StoreKind.Casino:
                Add("Slots", 10, "Three 7s pay 50x. Any three of a kind pays 10x. Cherries pay out too.", () => Slots(10));
                Add("High-Limit Slots", 100, "Same odds, bigger stakes.", () => Slots(100));
                Add("Roulette: bet on RED", 50, "18 in 37 chance to double your bet.", () => Roulette(50, true));
                Add("Roulette: bet on BLACK", 50, "18 in 37 chance to double your bet.", () => Roulette(50, false));
                Add("Blackjack hand", 100, "Beat the dealer without going over 21. Blackjack pays 3:2.", Blackjack);
                break;
        }
        if (Robbery.CanRob(open)) Add(open.kind == StoreKind.Casino ? "Rob the cage" : "Rob the place", 0, "You are holding a gun. They are holding the money.", () => { var s = open; Close(); Robbery.BeginAt(s); return ""; }).rob = true;
    }

    static string Slots(int bet)
    {
        spinT = 1.4f; spinDone = () =>
        {
            int Pick() { float r = Random.value; return r < .08f ? 0 : r < .25f ? 1 : r < .45f ? 2 : r < .63f ? 3 : r < .82f ? 4 : 5; }
            int a = Pick(), b = Pick(), c = Pick(); spinText = $"[ {SYM[a]} | {SYM[b]} | {SYM[c]} ]";
            int win = 0;
            if (a == b && b == c) win = a == 0 ? bet * 50 : bet * 10;
            else { int cherries = (a == 2 ? 1 : 0) + (b == 2 ? 1 : 0) + (c == 2 ? 1 : 0); if (cherries == 2) win = bet * 2; else if (cherries == 1) win = bet; }
            G.money += win; if (win >= bet * 10) Sfx.Play(Sfx.Jackpot); else if (win > 0) Sfx.Play(Sfx.Cash);
            return spinText + (win > 0 ? $"   WIN ${win:N0}" : "   no win");
        };
        return "Spinning…";
    }
    static string Roulette(int bet, bool red)
    {
        spinT = 1.6f; spinDone = () =>
        {
            int n = Random.Range(0, 37); bool isRed = n != 0 && (new[] { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 }).Contains(n);
            bool win = n != 0 && isRed == red; if (win) { G.money += bet * 2; Sfx.Play(Sfx.Cash); }
            return $"Ball lands on {n} {(n == 0 ? "GREEN" : isRed ? "RED" : "BLACK")}" + (win ? $"   WIN ${bet * 2:N0}" : "   house wins");
        };
        return "No more bets…";
    }
    static string Blackjack()
    {
        int Card() { int c = Random.Range(1, 14); return c > 10 ? 10 : c; }
        int Hand(out bool bj) { int a = Card(), b = Card(), t = a + b, aces = (a == 1 ? 1 : 0) + (b == 1 ? 1 : 0); bj = (a == 1 && b == 10) || (b == 1 && a == 10); int tot = t + (aces > 0 && t + 10 <= 21 ? 10 : 0); while (tot < 17) { int c = Card(); t += c; if (c == 1) aces++; tot = t + (aces > 0 && t + 10 <= 21 ? 10 : 0); } return tot; }
        int you = Hand(out bool ybj), dealer = Hand(out bool dbj);
        int win = 0; string res;
        if (ybj && !dbj) { win = 250; res = "BLACKJACK!"; }
        else if (you > 21) res = "Bust.";
        else if (dealer > 21 || you > dealer) { win = 200; res = "You win!"; }
        else if (you == dealer) { win = 100; res = "Push."; }
        else res = "Dealer wins.";
        G.money += win; if (win > 100) Sfx.Play(Sfx.Cash);
        return $"You {you} · Dealer {dealer} — {res}" + (win > 0 ? $" (+${win:N0})" : "");
    }

    public static void Update()
    {
        if (open == null) return; if (GunStore.Open) { GunStore.Update(); return; } var k = Keyboard.current; if (k == null) return;
        if (spinT > 0)
        {
            spinT -= Time.deltaTime; status = "[ " + SYM[Random.Range(0, 6)] + " | " + SYM[Random.Range(0, 6)] + " | " + SYM[Random.Range(0, 6)] + " ]";
            if (Mathf.Repeat(Time.time, .08f) < Time.deltaTime) Sfx.Play(Sfx.Spin, .5f);
            if (spinT <= 0) status = spinDone();
            Refresh(); return;
        }
        if (Time.frameCount == openFrame) return;
        if (k.escapeKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame) { Close(); return; }
        if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) { sel = (sel + 1) % items.Count; status = ""; Sfx.Play(Sfx.Click, .5f); }
        if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) { sel = (sel - 1 + items.Count) % items.Count; status = ""; Sfx.Play(Sfx.Click, .5f); }
        if (items[sel].color && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) { colorIdx = (colorIdx + 1) % COLORS.Length; Sfx.Play(Sfx.Click, .5f); }
        if (items[sel].color && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) { colorIdx = (colorIdx - 1 + COLORS.Length) % COLORS.Length; Sfx.Play(Sfx.Click, .5f); }
        if (k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
        {
            var it = items[sel];
            if (G.money < Promo.Cash(it.price)) { status = "Not enough cash."; }
            else
            {
                G.money -= Promo.Cash(it.price); status = it.buy(); if (!it.rob && open != null && open.kind != StoreKind.Casino) Bus.Emit("store.bought", it.name);
                if (open != null && open.kind == StoreKind.Paint) { Build(); sel = Mathf.Min(sel, items.Count - 1); }
                if (spinT <= 0 && open != null && open.kind != StoreKind.Casino) Sfx.Play(Sfx.Cash, .7f);
            }
        }
        Refresh();
    }

    static void Refresh()
    {
        if (open == null) return;
        var rows = new List<string>();
        foreach (var it in items) rows.Add(it.rob ? $"<color=#ff6b5e>{it.name}</color>" : $"{it.name}   <color=#7dffa8>${it.price:N0}</color>");
        Color accent = open.kind == StoreKind.Casino ? new Color(1, .82f, .48f) : open.kind == StoreKind.Mart ? new Color(.45f, 1, .6f) : open.kind == StoreKind.Clothes ? new Color(1, .3f, .6f) : open.kind == StoreKind.Dealer ? new Color(.35f, .9f, 1) : new Color(1, .6f, .25f);
        string desc = items[sel].desc + (items[sel].color ? $"\nColour: <b>{COLOR_NAMES[colorIdx]}</b>" : "") + (status != "" ? $"\n<color=#ffd27a>{status}</color>" : "");
        G.hud.ShowMenu(open.name.ToUpper(), accent, rows, sel, desc, $"Cash ${G.money:N0}     Up/Down choose · Enter buy · Esc leave");
    }
}
