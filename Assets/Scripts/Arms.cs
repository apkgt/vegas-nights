using System;
using System.Collections.Generic;
using UnityEngine;

// Silver State Arms on your phone: ordinary guns, rounds, armour, first aid and attachments. One press and it is bought; a drone brings it.
public static class Arms
{
    public const string NAME = "Silver State Arms"; static Game G => Game.I; public static readonly Color ACC = PhoneUI.Hex("9cc4ff");
    public class Item { public string key, name; public int paid; public Action give; }
    // something on the shelf right now: what one press costs and does
    public class Offer { public string key, name, sub, kind; public int price; public bool done; public string note; public Gun gun; public string armor; public Action give; }
    static readonly Gun[] OLD = { Gun.Pistol, Gun.Smg, Gun.Shotgun, Gun.Rifle, Gun.Grenade };
    public static List<Gun> Guns { get { var l = new List<Gun>(); foreach (var i in Arsenal.ALL) if (i.kind == Arsenal.Kind.Normal) l.Add(i.gun); if (l.Count == 0) l.AddRange(OLD); return l; } }
    public static bool Owned(Gun g) => Arsenal.Of(g) != null ? Arsenal.Owned(g) : g == Gun.Grenade ? G.player.ammo[6] > 0 : G.player.has[(int)g]; public static int Rounds(Gun g) => Arsenal.Of(g) != null ? Arsenal.Rounds(g) : G.player.ammo[(int)g] + G.player.clip[(int)g];
    static bool Thrown(Gun g) { var i = Arsenal.Of(g); return i != null ? i.thrown : g == Gun.Grenade; }
    public static string Name(Gun g) => Arsenal.Of(g)?.name ?? Combat.Def(g).name; public static string Text(Gun g) => Arsenal.Of(g)?.text ?? GunStore.Info(g);
    static int Pack(Gun g) => Arsenal.Of(g)?.pack ?? Combat.Def(g).pack; static int PackPrice(Gun g) => Arsenal.Of(g)?.packPrice ?? Combat.Def(g).packPrice; static int Full(Gun g) { var i = Arsenal.Of(g); return i != null ? i.price : g == Gun.Grenade ? Combat.Def(g).packPrice : Combat.Def(g).price; }
    static int Load(Gun g) { var i = Arsenal.Of(g); return i != null ? Market.Load(i) : g == Gun.Grenade ? Combat.Def(g).pack : Combat.Def(g).mag * 3; }
    public static int Most(Gun g) => g == Gun.Pistol ? 180 : g == Gun.Revolver ? 72 : g == Gun.Shotgun ? 84 : g == Gun.Grenade ? 12 : 360;
    static void Hand(Gun g, int n) { if (Arsenal.Of(g) != null) Arsenal.Give(g, n); else Store.GiveGun(g, n); }

    // ------------------------------------------------------------------ what there is
    public static Offer GunOffer(Gun g) { bool own = Owned(g) && !Thrown(g); int n = own ? Pack(g) : Load(g); return new Offer { key = "g." + g, kind = "gun", gun = g, name = Name(g), price = own ? PackPrice(g) : Full(g), sub = own ? $"+{n}, you have {Rounds(g)}" : Thrown(g) ? $"{n}, you have {Rounds(g)}" : $"with {n} rounds", give = () => Hand(g, n) }; }
    public static List<Offer> Ammo { get { var l = new List<Offer>(); foreach (var g in Guns) if (Owned(g) || Thrown(g)) { int have = Rounds(g), n = Pack(g); var gg = g; l.Add(new Offer { key = "b." + g, kind = "ammo", gun = g, name = Name(g), sub = $"+{n}   ({have})", price = PackPrice(g), done = have >= Most(g) * 3, note = "You cannot carry more.", give = () => Hand(gg, n) }); } return l; } }
    public static List<Offer> Armour
    {
        get
        {
            var l = new List<Offer>(); foreach (var a in Armor.ALL) { if (a.kind != Arsenal.Kind.Normal) continue; var aa = a; bool has = Armor.Has(a.id), better = Market.Better(a.id); float left = has ? Armor.Left(a.id) : 0; bool whole = has && left > .985f || better; l.Add(new Offer { key = "a." + a.id, kind = "armor", armor = a.id, name = a.name, sub = better ? "You wear better" : whole ? "On you, whole" : has ? $"Mend it ({Mathf.RoundToInt(left * 100)} %)" : a.id == "helmet" ? "For your head" : $"{a.points:0} points", price = has ? a.refill : a.price, done = whole, note = better ? "You wear something better." : "It is whole.", give = () => { if (!Market.Better(aa.id)) Armor.Give(aa.id); else Store.Refund(aa.price, aa.name); } }); }
            if (l.Count == 0) { bool whole = G.armor >= 99.5f; l.Add(new Offer { key = "a.vest", kind = "armor", armor = "vest", name = "Kevlar vest", sub = whole ? "On you, whole" : G.armor > 1 ? $"Mend it ({Mathf.RoundToInt(G.armor)} %)" : "Full protection", price = G.armor > 1 ? 300 : 600, done = whole, note = "It is whole.", give = () => { G.armor = 100; G.hud.Toast("VEST ON", new Color(.6f, .8f, 1)); Sfx.Play(Sfx.Chime, .5f, .9f); } }); }
            l.Add(new Offer { key = "med", kind = "med", name = "First aid", sub = G.health < 100 ? $"Health {Mathf.CeilToInt(G.health)}" : "For later", price = 80, give = () => { if (G.health < 99) { G.health = 100; G.hurtFlash = 0; G.hud.Toast("PATCHED UP", new Color(.6f, 1, .7f)); Sfx.Play(Sfx.Chime, .5f, 1.2f); } else { Goods.Add("medkit"); G.hud.Toast("MEDKIT IN YOUR POCKETS", new Color(.6f, 1, .7f)); } } }); return l;
        }
    }
    static readonly GunMod[] MODS = { GunMod.Suppressor, GunMod.Magazine, GunMod.Sight }; static string ModName(GunMod m) => m == GunMod.Suppressor ? "Suppressor" : m == GunMod.Magazine ? "Long magazine" : "Reflex sight";
    public static List<Offer> Parts { get { var l = new List<Offer>(); foreach (var g in Guns) { if ((int)g > 7 && !Fits(g) || !Owned(g)) continue; foreach (var m in MODS) { bool fits; try { fits = GunMods.Fits(g, m); } catch { fits = false; } if (!fits) continue; bool got = GunMods.Has(g, m); var gg = g; var mm = m; l.Add(new Offer { key = $"m.{g}.{(int)m}", kind = "part", gun = g, name = ModName(m), sub = got ? "Fitted" : "for the " + Name(g).ToLowerInvariant(), price = GunMods.Price(g, m), done = got, note = "Fitted already.", give = () => { GunMods.Fit(gg, mm); G.hud.Toast(ModName(mm).ToUpperInvariant() + " FITTED", new Color(1, .85f, .5f)); Sfx.Play(Sfx.Reload, .6f, 1.2f); } }); } } return l; } }
    static bool Fits(Gun g) { try { foreach (var m in MODS) if (GunMods.Fits(g, m)) return true; } catch { } return false; }
    // rounds for everything you own, in whole packs
    public static Offer Fill
    {
        get { int cost = 0, kinds = 0; var todo = new List<(Gun g, int n)>(); foreach (var g in Guns) { if (!Owned(g) && !Thrown(g)) continue; int need = Most(g) - Rounds(g), pack = Mathf.Max(1, Pack(g)); if (need <= 0) continue; int packs = Mathf.CeilToInt(need / (float)pack); cost += packs * PackPrice(g); kinds++; todo.Add((g, packs * pack)); } return new Offer { key = "fill", kind = "fill", name = "Fill up everything", sub = kinds == 0 ? "You are full" : kinds == 1 ? "One kind of rounds" : kinds + " kinds of rounds", price = cost, done = kinds == 0, note = "Nothing more fits.", give = () => { foreach (var (g, n) in todo) Hand(g, n); G.hud.Toast("EVERYTHING FULL", new Color(1, .85f, .5f)); } }; }
    }
    public static Offer Find(string key)
    {
        if (string.IsNullOrEmpty(key)) return null; if (key == "fill") return Fill; if (key.StartsWith("g.")) { foreach (var g in Guns) if (key == "g." + g) return GunOffer(g); return null; } if (key.StartsWith("b.")) { foreach (var o in Ammo) if (o.key == key) return o; foreach (var g in Guns) if (key == "b." + g) return GunOffer(g); return null; } if (key.StartsWith("m.")) { foreach (var o in Parts) if (o.key == key) return o; return null; } foreach (var o in Armour) if (o.key == key) return o; return null;
    }

    // ------------------------------------------------------------------ one press and it is bought
    static readonly List<Item> bag = new List<Item>(); static float gatherT; public static readonly List<string> recent = new List<string>();
    public static bool Coming => bag.Count > 0 || MarketDrone.Busy; public static string Line { get { if (bag.Count > 0) return "Packing your box"; float e = MarketDrone.Eta; return e < 0 ? null : e <= 2.5f ? "It is here" : $"{Mathf.CeilToInt(e)} seconds away"; } }
    public static bool Buy(Offer o, out string why)
    {
        why = o == null ? "Sold out." : o.done ? o.note : G.busy ? "Not right now." : Aliens.Active ? "Nothing flies while that thing is up there." : Waiting(o.key) && (o.kind == "armor" || o.kind == "part" || o.kind == "fill") ? "It is on its way already." : null; if (why != null) { Sfx.Play(Sfx.Dry, .4f); return false; }
        if (!Store.Pay(o.price, o.name + (o.kind == "ammo" || o.kind == "gun" && Owned(o.gun) && !Thrown(o.gun) ? " rounds" : ""), out why)) return false; bag.Add(new Item { key = o.key, name = o.name, paid = o.price, give = o.give }); gatherT = 1.1f; if (o.kind != "part") { recent.Remove(o.key); recent.Insert(0, o.key); while (recent.Count > 4) recent.RemoveAt(4); } return true;
    }
    public static bool Waiting(string key) { foreach (var i in bag) if (i.key == key) return true; foreach (var i in MarketDrone.Under) if (i.key == key) return true; return false; }
    // the box is open: everything in it is yours
    public static void Open(List<Item> load, Vector3 at) { Sfx.At(Sfx.Pump, at, .7f, 1.1f, 25); foreach (var i in load) try { i.give?.Invoke(); } catch (Exception x) { Debug.LogException(x); } Bus.Emit("arms.delivered", load.Count); if (Phone.IsOpen) PhoneUI.Dirty(); }
    public static void Tell(string t) => Notify.Push(NAME, t, ACC);
    public static void Tick(float dt) { if (late.Count > 0) Late(); if (bag.Count == 0) return; if (G.busy || Aliens.Active || G.player.IsDown) return; if ((gatherT -= dt) > 0) return; var l = new List<Item>(bag); bag.Clear(); MarketDrone.Quick(l); }
    public static void Init() { bag.Clear(); recent.Clear(); late.Clear(); gatherT = 0; }
    public static void Write(SaveData d) { if (recent.Count > 0) d.market.Add("arm.r|" + string.Join("|", recent)); foreach (var i in bag) d.market.Add($"arm|{i.key}|{i.paid}"); foreach (var i in MarketDrone.Under) d.market.Add($"arm|{i.key}|{i.paid}"); }
    public static void Read(SaveData d) { bag.Clear(); recent.Clear(); late.Clear(); foreach (var s in d.market) { var f = s.Split('|'); if (f[0] == "arm.r") { for (int i = 1; i < f.Length && i < 5; i++) recent.Add(f[i]); } else if (f[0] == "arm" && f.Length > 1) late.Add((f[1], f.Length > 2 && int.TryParse(f[2], out int p) ? p : 0)); } if (late.Count > 0) gatherT = 6; }
    static readonly List<(string key, int paid)> late = new List<(string, int)>();
    // what was under way when you stopped playing
    static void Late() { if (late.Count == 0 || !G.started || G.busy) return; foreach (var (k, p) in late) { var o = Find(k); if (o != null) bag.Add(new Item { key = k, name = o.name, paid = p, give = o.give }); } late.Clear(); gatherT = 5; }
}
