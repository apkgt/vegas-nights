using System.Collections.Generic;
using UnityEngine;

// Every gun that can be bought or carried, by kind, and the groups on the number keys (the same key again takes the next one of its group).
public static class Arsenal
{
    public enum Kind { Normal, Military, Alien, Secret }
    public class Item { public Gun gun; public Kind kind; public string name, text, stats; public int price, pack, packPrice; public bool thrown; public string model; }
    static Item[] all; public static Item[] ALL => all ?? (all = Make()); public static Item Of(Gun g) { foreach (var i in ALL) if (i.gun == g) return i; return null; }
    static Game G => Game.I;
    static readonly (Gun g, Kind k, string text)[] LIST =
    {
        (Gun.Pistol, Kind.Normal, "Fifteen rounds of 9 mm. Can be fired from a car."), (Gun.Revolver, Kind.Normal, "Six rounds that knock people off their feet. Can be fired from a car."), (Gun.Smg, Kind.Normal, "Fast and compact, thirty rounds. Can be fired from a car."), (Gun.Shotgun, Kind.Normal, "Seven shells. Nobody argues with it up close."), (Gun.Rifle, Kind.Normal, "Accurate automatic carbine with a thirty-round magazine."), (Gun.Launcher, Kind.Normal, "One rocket at a time. Stops cars, helicopters, tanks and vault doors."), (Gun.Grenade, Kind.Normal, "Three seconds. Throw it with G."),
        (Gun.Sniper, Kind.Military, "Half an inch of argument at nine hundred metres. Goes through people, doors and engine blocks. Aim for the scope, mouse wheel for the zoom."), (Gun.Minigun, Kind.Military, "Six barrels, forty rounds a second. Give it a moment to spin up and walk slowly."), (Gun.Mgl, Kind.Military, "Six grenades in a drum, as fast as you can pull."), (Gun.Flamer, Kind.Military, "Fuel, pressure and a pilot light. The street keeps burning for a while."), (Gun.Sticky, Kind.Military, "Throw it on anything. Hold the button or press G to set them all off."),
        (Gun.Rail, Kind.Secret, "Project HALO, shelf nine. Charges for a second and goes through everything on the line."), (Gun.Emp, Kind.Secret, "Whatever runs on electricity stops for twelve seconds. Helicopters hate it."), (Gun.Freeze, Kind.Secret, "A cold that should not exist outdoors. People stop where they stand. Hit them."), (Gun.Orbital, Kind.Secret, "Hold the dot on one spot under open sky for three seconds. Stand back. Further."),
        (Gun.Plasma, Kind.Alien, "Dropped by the visitors. Green, hot and loud."), (Gun.Vapor, Kind.Alien, "Turns people into glowing ash and cars into puddles."), (Gun.Gravity, Kind.Alien, "Takes hold of a car, a person or anything loose. Right mouse throws it."), (Gun.Singularity, Kind.Alien, "Throw it. Three seconds later there is a hole where things used to be."),
    };
    static Item[] Make()
    {
        var l = new List<Item>(); foreach (var (g, k, text) in LIST) { var d = Combat.Def(g); int rounds = g == Gun.Grenade ? 3 : d.thrown ? d.pack : d.energy ? d.mag * 2 : d.mag * 3; l.Add(new Item { gun = g, kind = k, name = g == Gun.Plasma ? "Plasma Rifle" : d.name, text = text, price = d.price, pack = d.pack, packPrice = d.packPrice, thrown = d.thrown, model = d.model, stats = Stats(d, rounds) }); } return l.ToArray();
    }
    static string Stats(GunDef d, int rounds) => d.thrown ? $"{d.pack} in the box" : d.energy ? $"{d.mag / 10} seconds a cell" : d.style == GunStyle.Paint ? "one shot a cell" : d.style == GunStyle.Charge ? $"{d.mag} shots a cell" : $"{d.mag} rounds" + (d.rpm > 600 ? $", {d.rpm / 60:0} a second" : "");
    // rounds that come with a new gun
    public static int First(Gun g) { var d = Combat.Def(g); return g == Gun.Grenade ? 3 : d.thrown ? d.pack : d.energy ? d.mag * 2 : d.mag * 3; }
    public static bool Owned(Gun g) => G && G.player && (Combat.Def(g).thrown ? G.player.ammo[(int)g] > 0 : G.player.has[(int)g]); public static int Rounds(Gun g) => G && G.player ? G.player.ammo[(int)g] + G.player.clip[(int)g] : 0;
    public static void Give(Gun g, int rounds)
    {
        if (!G || !G.player) return; var d = Combat.Def(g); bool had = Owned(g); G.player.Give(g, rounds); Sfx.Play(d.longGun ? Sfx.ReloadRifle : Sfx.Reload, .7f); string n = d.name.ToUpper(); G.hud.Toast(had || d.thrown ? $"{n}  +{(d.energy ? rounds / d.mag + (rounds / d.mag == 1 ? " CELL" : " CELLS") : rounds.ToString())}" : n, new Color(1, .72f, .35f));
    }
    public static GameObject Model(Gun g, Transform parent) => Combat.Model(Combat.Def(g).model, parent);

    // ------------------------------------------------------------------ groups on the number keys
    public static readonly Gun[][] GROUPS = { null, new[] { Gun.Fists }, new[] { Gun.Pistol, Gun.Revolver, Gun.BananaGlock }, new[] { Gun.Smg, Gun.Minigun, Gun.BananaMinigun }, new[] { Gun.Shotgun, Gun.Flamer }, new[] { Gun.Rifle, Gun.Sniper }, new[] { Gun.Launcher, Gun.Mgl }, new[] { Gun.Grenade, Gun.Sticky, Gun.Singularity }, new[] { Gun.Plasma, Gun.Vapor, Gun.Gravity, Gun.Rail, Gun.Emp, Gun.Freeze, Gun.Orbital } }; static readonly Gun[] lastOf = new Gun[9];
    public static bool Usable(Player p, Gun g) => p.has[(int)g] && (!Combat.Def(g).thrown || p.ammo[(int)g] > 0 || g == Gun.Sticky && Limpet.Count > 0);
    public static Gun Next(Player p, int group)
    {
        var l = GROUPS[group]; int at = System.Array.IndexOf(l, p.gun); if (at < 0) { if (System.Array.IndexOf(l, lastOf[group]) >= 0 && Usable(p, lastOf[group])) return lastOf[group]; at = -1; } for (int k = 1; k <= l.Length; k++) { var g = l[(at + k + l.Length) % l.Length]; if (Usable(p, g)) return g; } return p.gun;
    }
    public static void Took(Gun g) { int k = Combat.Def(g).group; if (k > 0 && k < 9) lastOf[k] = g; }
}
