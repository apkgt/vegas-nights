using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The city's own criminals: when and where something happens near the player, what the player gets for helping or filming, and what is
// said about it afterwards. The crimes themselves are in CrimeKinds.cs and CrimeHeist.cs, the people in CrimeMan.cs, the police in CrimeCar.cs.
//   Crime.Init() a new game   Crime.Tick(dt) every frame   Crime.Level 0 off, 1 normal, 2 wild   Crime.Force(kind) from code
public static class Crime
{
    public const int MAXMEN = 14, MAXCARS = 4; public static readonly string[] NAMES = { "OFF", "NORMAL", "WILD" };
    static Game G => Game.I; static int level = -1; public static int Picked; public static int Level { get { if (level < 0) level = Gfx.testing ? 1 : PlayerPrefs.GetInt("vegas.crime", 1); return level; } set { level = (value % 3 + 3) % 3; if (!Gfx.testing) PlayerPrefs.SetInt("vegas.crime", level); if (level == 0) Clear(); } }
    public static readonly List<CrimeScene> scenes = new List<CrimeScene>(); public static bool Auto = true, told; public static int total, solved, stopped; static float smallT, bigT, bankT, quietT, photoT, dealT; static Action<string, object> ear; static readonly List<(float at, Action act)> later = new List<(float, Action)>(); static string lastKind = "";
    public static float D2(Vector3 a, Vector3 b) => CrimeScene.D2(a, b);

    public static void Init() { Clear(); Auto = !Gfx.testing; smallT = 50; bigT = 110; bankT = Random.Range(500f, 1100f); total = solved = stopped = 0; if (ear == null) ear = Heard; Bus.on -= ear; Bus.on += ear; later.Clear(); }
    public static void Clear() { foreach (var s in scenes.ToArray()) try { s.Remove(); } catch (Exception x) { Debug.LogException(x); } scenes.Clear(); foreach (var m in CrimeMan.all.ToArray()) if (m && m.p && !m.p.Dead) Object.Destroy(m.gameObject); }
    // ------------------------------------------------------------------ for everybody else
    public static CrimeMan Of(Ped p) => CrimeMan.Of(p); public static bool Seen(Vector3 p) { float d = G.cam ? Vector3.Distance(G.cam.transform.position, p) : 999; return d < 26 || d < 190 && G.ServiceInView(p); }
    public static int Men { get { int n = 0; foreach (var m in CrimeMan.all) if (m && m.p && !m.p.Dead && m.side != CrimeMan.Side.Folk) n++; return n; } } public static int Units { get { int n = 0; foreach (var s in scenes) n += s.units.Count; return n; } }
    public static CrimeCar UnitOf(Car c) { foreach (var s in scenes) foreach (var u in s.units) if (u.car == c) return u; return null; }
    public static bool Uses(Car c) { if (!c) return false; foreach (var s in scenes) { if (s.getaway == c || s.cars.Contains(c)) return true; foreach (var u in s.units) if (u.car == c) return true; } return false; }
    // one of them, in the middle of it: whoever stops him has nothing to fear from the police (but not once he has given up)
    public static bool Fair(Ped p) { var m = CrimeMan.Of(p); return m && m.side == CrimeMan.Side.Crook && m.scene != null && m.scene.phase >= CrimeScene.Phase.Hot && !m.cuffed && !(m.gaveUp && m.t > 1.2f); }
    // the player hit one of them
    public static void Struck(Ped p, bool died) { var m = CrimeMan.Of(p); if (!m || m.scene == null) return; m.scene.playerHelped = true; if (m.scene.phase < CrimeScene.Phase.Escape) m.scene.Escape(); if (died) m.scene.hero = true; }
    // shooting here is nobody's business but theirs
    public static bool Excused(Vector3 at) { foreach (var s in scenes) if ((s.phase == CrimeScene.Phase.Hot || s.phase == CrimeScene.Phase.Escape) && D2(s.Point, at) < 75 && (s.Shooting || s.playerHelped)) return true; return false; }
    public static bool Busy(RobPlace p) { foreach (var s in scenes) if (s.place == p && s.phase < CrimeScene.Phase.Over) return true; return false; }
    // the player phones the police: is something going on that they would be told about?
    public static bool Called(Vector3 at) { CrimeScene b = null; float bd = 160; foreach (var s in scenes) if (s.phase == CrimeScene.Phase.Hot || s.phase == CrimeScene.Phase.Escape) { float d = D2(s.Point, at); if (d < bd) { bd = d; b = s; } } if (b == null) return false; b.playerHelped = true; b.reward = Mathf.Max(b.reward, 100); b.Report("YOU CALLED IT IN", 2); return true; }
    public static void Later(float s, Action a) => later.Add((Time.time + s, a));

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; for (int i = later.Count - 1; i >= 0; i--) if (Time.time >= later[i].at) { var a = later[i].act; later.RemoveAt(i); try { a(); } catch (Exception x) { Debug.LogException(x); } }
        for (int i = scenes.Count - 1; i >= 0; i--) { var s = scenes[i]; try { s.Tick(dt); } catch (Exception x) { Debug.LogException(x); try { s.Remove(); } catch (Exception) { s.done = true; } } if (s.done) scenes.RemoveAt(i); }
        if (Level == 0 || !Auto) return; bool calm = !G.busy && !G.paused && !G.menu && G.wanted < 2 && !Aliens.Active && !Robbery.calm && Robbery.job == null && !Story.Running && Dates() && G.player.transform.position.y < 30; quietT = calm ? quietT + dt : 0; if (quietT < 4) return; float k = Level == 2 ? .3f : 1; smallT -= dt / k; bigT -= dt / k; bankT -= dt / k;
        int live = 0; foreach (var s in scenes) if (s.phase != CrimeScene.Phase.Over) live++; if (live >= (Level == 2 ? 3 : 2) || Men > MAXMEN - 5) return;
        if (bankT <= 0 && live == 0) { bankT = 120; if (Start("bank")) { bankT = Random.Range(2700f, 3900f); bigT = 260; return; } }
        if (bigT <= 0) { bigT = 12; if (Start(Draw(true))) bigT = Random.Range(180f, 300f); } else if (smallT <= 0) { smallT = 8; if (Start(Draw(false))) smallT = Random.Range(55f, 100f); }
    }
    static bool Dates() => Friends.date == null && Homes.Inside == null;
    static readonly (string k, float w)[] BIG = { ("store", 3), ("cartheft", 2.2f), ("carjack", 2.4f), ("mugging", 1.8f), ("atm", 1), ("gang", 1.1f), ("race", 1.2f), ("casino", .8f), ("jeweller", .8f), ("deal", .8f), ("hitrun", 1), ("jackyou", .5f) }, SMALL = { ("pickpocket", 2), ("snatch", 2), ("brawl", 2), ("cartheft", .6f), ("mugging", .6f), ("fence", .7f) };
    static string Draw(bool big) { var l = big ? BIG : SMALL; float s = 0; foreach (var (n, w) in l) s += n == lastKind ? w * .3f : w; float r = Random.value * s; foreach (var (n, w) in l) { r -= n == lastKind ? w * .3f : w; if (r <= 0) return n; } return l[0].k; }
    static bool Start(string k) { for (int i = 0; i < 2; i++) if (Force(k, false) != null) { lastKind = k; return true; } return false; }
    static CrimeScene Create(string k)
    {
        switch (k) { case "cartheft": return new CarTheft(); case "carjack": return new CarJack(); case "jackyou": return new JackYou(); case "mugging": return new Mugging(); case "snatch": return new BagSnatch(); case "pickpocket": return new PickPocket(); case "brawl": return new Brawl(); case "gang": return new GangFight(); case "race": return new StreetRace(); case "deal": return new HandOver(); case "hitrun": return new HitRun(); case "fence": return new Fence(); case "atm": return new AtmBreak(); case "store": return new StoreJob2(RobKind.Mart); case "casino": return new StoreJob2(RobKind.Casino); case "jeweller": return new StoreJob2(RobKind.Jeweller); case "bank": return new BankHeist(); } return null;
    }
    public static readonly string[] KINDS = { "pickpocket", "snatch", "brawl", "mugging", "cartheft", "carjack", "atm", "store", "jeweller", "casino", "gang", "race", "deal", "hitrun", "bank", "fence", "jackyou" };
    // starts one now (null: nothing suitable near)
    public static CrimeScene Force(string k, bool forced = true) { var s = Create(k); if (s == null) return null; s.kind = k; s.forced = forced; try { if (!s.Begin()) return null; } catch (Exception x) { Debug.LogException(x); try { s.Remove(); } catch (Exception) { } return null; } scenes.Add(s); total++; return s; }

    // ------------------------------------------------------------------ what comes of it
    static string Fill(string t, CrimeScene s) { string who = "a suspect"; foreach (var m in s.gang) if (m && m.who != null && m.arrested) who = m.who.name; return char.ToUpper(string.Format(t, s.What, s.where, who)[0]) + string.Format(t, s.What, s.where, who).Substring(1); }
    static void Post(string text) { bool f = Random.value < .5f; string n = Npcs.NewName(f); Feed.Add(new Post { author = n, handle = "@" + n.Split(' ')[0].ToLowerInvariant() + Random.Range(10, 99), text = text, color = Color.HSVToRGB(Random.value, .5f, .9f), likes = Random.Range(5, 900) }); }
    static void News(string text) { Notify.Push("Channel 9 News", text, new Color(.55f, .8f, 1)); Feed.Add(new Post { author = "Channel 9 News", handle = "@channel9", text = text, color = new Color(.55f, .8f, 1), likes = Random.Range(200, 4000) }); }
    public static void Dispatched(CrimeScene s) { if (D2(s.pos, G.PlayerPos) < 120 && (s.playerSaw || s.playerHelped)) G.hud.Toast(s.why == "YOU CALLED IT IN" ? "POLICE ON THEIR WAY" : s.why + ": POLICE ON THEIR WAY", new Color(.6f, .8f, 1)); if (s.playerSaw || Random.value < .4f) { string t = Fill(CrimeLines.Pick(CrimeLines.POST_SAW), s); Later(Random.Range(5f, 15f), () => Post(t)); } Bus.Emit("npc.crime", "dispatch:" + s.kind); }
    public static void Arrested(CrimeMan m, CrimeScene s) { s.arrests++; solved++; var here = m.Pos; Later(9, () => { foreach (var b in LootBag.all.ToArray()) if (b && b.info != null && b.info.kind == "recovered" && D2(b.transform.position, here) < 40 && D2(b.transform.position, G.PlayerPos) > 4) Object.Destroy(b.gameObject); }); if (D2(m.Pos, G.PlayerPos) < 70) G.hud.Toast(m.who != null ? m.who.name.ToUpper() + " ARRESTED" : "ARRESTED", new Color(.5f, .7f, 1)); if (m.who != null && m.who.known) Npcs.Like(m.who, s.playerHelped ? -10 : 0); Bus.Emit("npc.crime", "arrest"); if (s.hero && s.arrests == 1) { foreach (var k in s.cops) if (k.Able && D2(k.Pos, G.PlayerPos) < 25) { k.Say(CrimeLines.THANKS); break; } } }
    public static void Ended(CrimeScene s)
    {
        int away = 0; foreach (var m in s.gang) if (m && m.Alive && !m.arrested && !m.gaveUp) away++; bool near = s.playerSaw || s.playerHelped; float big = s.kind == "bank" || s.kind == "casino" || s.kind == "gang" || s.kind == "jeweller" ? 1 : s.kind == "store" ? .6f : .25f; if (s.hotT <= 0) return;
        if (s.arrests > 0 || s.dead > 0 && away == 0) { if (near || Random.value < big) { string t = Fill(CrimeLines.Pick(s.hero ? CrimeLines.NEWS_HERO : s.dead > 0 && s.arrests == 0 ? CrimeLines.NEWS_DEAD : CrimeLines.NEWS_CAUGHT), s); Later(6, () => News(t)); } if (s.arrests > 0 && near) { string t = Fill(CrimeLines.Pick(CrimeLines.POST_CAUGHT), s); Later(14, () => Post(t)); } }
        else if (away > 0 && (near || Random.value < big * .6f)) { string t = Fill(CrimeLines.Pick(CrimeLines.NEWS_AWAY), s); Later(9, () => News(t)); if (near) { string u = Fill(CrimeLines.Pick(CrimeLines.POST_AWAY), s); Later(16, () => Post(u)); } }
        // whoever helped is thanked
        int pay = (s.hero ? 250 + 150 * Mathf.Max(1, s.arrests) + s.taken / 12 : 0) + (s.reward > 0 && s.arrests > 0 ? s.reward : 0); if (pay > 0) { pay = Mathf.Min(pay, 6000) / 10 * 10; stopped++; int p0 = pay; Later(4, () => { G.money += p0; G.hud.Toast($"REWARD  +${p0:N0}", new Color(.6f, 1, .7f)); Sfx.Play(Sfx.Cash, .8f); Notify.Push("Police", s.hero ? "The city thanks you. There is something on your account." : "Your call helped us. Thank you.", new Color(.5f, .7f, 1)); Feed.followers += s.hero ? 25 : 4; }); Bus.Emit("npc.crime", "stopped"); }
        Bus.Emit("npc.crime", $"over:{s.kind}");
    }
    // a photo of it is worth something
    static void Heard(string e, object a)
    {
        if (e == "photo" && a is PhotoInfo f && !f.selfie && Time.time > photoT) { foreach (var s in scenes) { if (s.phase != CrimeScene.Phase.Hot && s.phase != CrimeScene.Phase.Escape || D2(s.Point, G.PlayerPos) > 85) continue; var v = s.Point - G.PlayerPos; v.y = 0; var cf = G.cam.transform.forward; cf.y = 0; if (Vector3.Angle(v, cf) > 48 || !G.ServiceInView(s.Point) && D2(s.Point, G.PlayerPos) > 12) continue; photoT = Time.time + 25; f.subjects.Add("crime"); int pay = (s.kind == "bank" ? 900 : s.kind == "gang" || s.kind == "casino" ? 500 : s.kind == "store" || s.kind == "jeweller" ? 350 : 150) + (s.units.Count > 0 ? 100 : 0); string w = s.What; Later(7, () => { G.money += pay; G.hud.Toast($"PICTURE SOLD  +${pay}", new Color(.6f, 1, .7f)); Sfx.Play(Sfx.Cash, .7f); Notify.Push("Channel 9 News", $"Great shot of the {w}. We bought it.", new Color(.55f, .8f, 1)); Feed.followers += 12; }); break; } }
        else if (e == "call" && a is Contact c && c.id == "police") Called(G.PlayerPos);
    }
}
