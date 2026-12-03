using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Everything that grows out of knowing people: hanging out, help in a fight, calls and favours, dates, jealousy, grudges and the
// enemies who come looking for you. Markers for the map are in Friends.markers.
public static class Friends
{
    public class Mark { public string id, name, letter; public Vector3 pos; public Color color; public bool goal; public Ped ped; public Vector3 At => ped ? ped.transform.position : pos; }      // At: where it is now (people move)
    public static readonly List<Mark> markers = new List<Mark>(); public static readonly List<Ped> fighters = new List<Ped>(); public static readonly List<Person> crew = new List<Person>(); public static Date date; public static Favor favor; public static Person ringing;
    static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } static readonly Color PINK = new Color(1f, .45f, .65f), BLUE = new Color(.45f, .75f, 1f), RED = new Color(1f, .35f, .3f);
    public static void Reset()
    {
        foreach (var m in markers) if (m.goal && Gps.target.HasValue && Flat(Gps.target.Value - m.pos).magnitude < 3) Gps.Clear(); markers.Clear(); fighters.Clear(); crew.Clear(); date?.Unhook(); date = null; favor = null; ringing = null; ringYes = ringNo = null; later.Clear(); drivers.Clear(); cars.Clear(); attacker = null; busyWas = false; pending = null; willing.Clear(); kissing = false; menu = ""; menuOf = null; jealousT = foeT = 0; textT = 60; favT = 140; engageT = lineT = 0; if (G && G.hud) { G.hud.NpcRing("", false); G.hud.NpcFade(0, .1f); }
    }
    public static Mark Put(string id, string name, Vector3 pos, Color c, string letter, bool goal = false) { Drop(id); var m = new Mark { id = id, name = name, pos = pos, color = c, letter = letter, goal = goal }; markers.Add(m); if (goal) Gps.Set(pos); return m; }
    public static void Drop(string id) { foreach (var m in markers) if (m.id == id && m.goal && Gps.target.HasValue && Flat(Gps.target.Value - m.pos).magnitude < 3) Gps.Clear(); markers.RemoveAll(m => m.id == id); }
    // something that happens in a while
    static readonly List<(float at, Action a)> later = new List<(float, Action)>(); public static void Later(float sec, Action a) => later.Add((Time.time + sec, a));
    static float textT = 60, favT = 140, engageT, lineT, ringT, ringBell, chatT; static bool busyWas; static Action ringYes, ringNo; static string ringLine;

    // ------------------------------------------------------------------ talking without a conversation
    public static void Line(Ped p, string key, bool force = false)
    {
        if (!p || p.Dead) return; var q = p.who; string l = Lines.Get(key, q); if (q == null || !q.named && !q.known) { Npcs.Bark(p, l); return; } if (!force && (G.hud.Speaking || Time.time < lineT)) { Npcs.Bark(p, l); return; } lineT = Time.time + 2.5f; G.hud.Say(q.First, l); if (p.st == Ped.State.Lead && p.mind != null && p.mind.job != Job.Fight) p.mind.Pose.Set(BodyPose.P.Chat, 1.6f);
    }
    public static void Say(Person q, string key) => Phone(q, key);
    static void Phone(Person q, string key, string w = null) => G.hud.Say(q.name, Lines.Get(key, q, w));

    // ------------------------------------------------------------------ company
    public static bool IsCrew(Ped p) => p && p.who != null && crew.Contains(p.who);
    public static int Slot(Ped p) { int i = 0; foreach (var q in crew) { if (q.ped == p) return i; if (q.Alive) i++; } return i; }
    public static bool Busy(Person q) => crew.Contains(q) || date != null && date.q == q || favor != null && favor.q == q;
    // puts their body somewhere out of sight
    public static bool Near(Person q, float rmin, float rmax)
    {
        if (q.Alive) return true; if (q.dead || !Npcs.HiddenAny(G.PlayerPos, rmin, rmax, out var pos, out float yaw) && (G.PlayerPos.y > 2.5f || !Npcs.Hidden(G.PlayerPos, rmin, rmax, out pos, out yaw))) return false; Ped.SpawnPerson(q, pos, yaw); return true;
    }
    public static void Join(Person q)
    {
        if (q == null || !q.Alive) return; if (!crew.Contains(q)) { crew.Add(q); q.hang = q.hangGain = 0; } var m = q.ped.Lead(); if (q.ped.st == Ped.State.Ride) { m.job = Job.Follow; return; } m.waitHere = false; m.side = q.partner || q.dating || date != null && date.q == q; m.onTick = null; m.Set(Job.Follow); m.arriving = q.coming = Flat(q.ped.transform.position - G.PlayerPos).magnitude > 9;
    }
    public static bool HangOut(Person q, bool phone = true)
    {
        if (q == null || q.dead || q.enemy) return false; if (q.argue > 0 && phone) { Phone(q, "argue.call"); return false; } if (Wedding.now != null && Wedding.now.q == q) { if (phone) Phone(q, "date.wait"); return false; } if (crew.Contains(q)) { if (q.Alive) Join(q); return true; } if (date != null && date.q == q || favor != null && favor.q == q) { if (phone) Phone(q, date != null && date.q == q ? "date.wait" : "favor.yes"); return false; } if (Company >= 3) { if (phone) G.hud.Say(q.name, "You already have a crowd with you. Another time!"); return false; }
        bool near = q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 60; if (!Npcs.always && !q.married && !q.best && phone) { if (q.relation < 25) { if (phone) Phone(q, "hang.no"); return false; } if (Time.time < q.busyUntil) { if (phone) Phone(q, "call.busy"); return false; } if (!near && q.relation < 70 && Random.value < .14f) { q.busyUntil = Time.time + Random.Range(60f, 150f); if (phone) Phone(q, "call.busy"); return false; } }
        if (q.Alive && !near) { if (q.ped.Down) return false; Object.Destroy(q.ped.gameObject); q.ped = null; } if (!Near(q, 30, 75)) { if (phone) Phone(q, "call.busy"); return false; } if (phone) Phone(q, "hang.yes"); Join(q); return true;
    }
    public static void Dismiss(Person q, string key = "hang.bye")
    {
        if (!crew.Remove(q)) return; q.helping = q.coming = false; fighters.Remove(q.ped); if (q.Alive) { if (key != null) Line(q.ped, key, true); q.ped.Holster(); if (q.ped.st == Ped.State.Ride) q.ped.Unseat(); if (!q.ped.Down) q.ped.Lead().Set(Job.Leave); } if (q.hang > 45 && q.friend && q.contact != null) Later(Random.Range(20f, 45f), () => { if (!q.dead && q.friend) Contacts.Receive(q.contact, Lines.Get(q.partner ? "text.partner" : "text.after", q)); }); Contacts.Changed();
    }
    public static void Arrived(Ped p) { var q = p.who; if (q == null) return; q.coming = false; Line(p, q.argue > 0 ? "argue." + q.argue : q.helping ? "help.here" : date != null && date.q == q ? "hang.back" : "hang.here", true); Contacts.Changed(); if (q.partner || q.dating || q.relation > 50) Npcs.Pose(p, BodyPose.P.Wave, 1.4f); }
    public static void LeftBehind(Ped p)
    {
        var q = p.who; if (q == null) return; if (date != null && date.q == q) { date.Stranded(); return; } if (favor != null && favor.q == q) { p.mind.Set(Job.Stand); return; } crew.Remove(q); Line(p, "hang.left", true); Npcs.Like(q, -4); p.mind.Set(Job.Leave); if (q.contact != null) Later(9, () => { if (!q.dead) Contacts.Receive(q.contact, Lines.Get("text.left", q)); });
    }
    // too far behind (a taxi ride, the hospital): turns up again round the corner, or calls it a day
    public static void CatchUp(Ped p)
    {
        var q = p.who; if (q == null) { Npcs.Release(p); return; } if (G.player.InCar) { if (Flat(p.transform.position - G.PlayerPos).magnitude > 160 && !G.NpcSees(p.transform.position) && !(date != null && date.q == q)) { Dismiss(q, null); } return; }
        if (!G.NpcSees(p.transform.position) && (Npcs.HiddenAny(G.PlayerPos, 20, 50, out var pos, out _) || G.PlayerPos.y < 2.5f && Npcs.Hidden(G.PlayerPos, 24, 55, out pos, out _))) { p.transform.position = pos; p.mind.Set(Job.Follow); p.mind.arriving = true; }
    }
    // friends with you, not counting the bodyguards you pay for
    public static int Company { get { int n = 0; foreach (var x in crew) if (!StoreGuard.Is(x)) n++; return n; } }
    public static int FreeSeat(Car c, Ped me)
    {
        if (!c || c.tracked || c.dead) return -1; int max = c.Low || c.type == CarType.Truck ? 1 : 3, taken = -1; if (G.player.car == c) taken = G.player.Passenger ? G.player.body.transform.localPosition.z < Ped.SeatAt(c, 0).z - .45f ? 2 : 1 : 0;
        for (int i = 1; i <= max; i++) { if (i == taken) continue; bool busy = false; foreach (var q in Ped.all) if (q && q != me && q.rideCar == c && q.rideSeat == i) busy = true; if (!busy) return i; } return -1;
    }
    public static void Seated(Ped p) { var q = p.who; if (q == null) return; q.coming = false; if (p.mind != null) p.mind.arriving = false; if (favor != null && favor.q == q) favor.Seated(); else if (date != null && date.q == q) date.Seated(); else if (Random.value < .6f) Later(1.6f, () => { if (p && p.st == Ped.State.Ride) Line(p, "hang.car"); }); }

    // ------------------------------------------------------------------ help in a fight
    public static bool CanHelp(Person q) => q != null && !q.dead && !q.enemy && q.argue == 0 && (Npcs.always || q.best || q.relation >= 60 && !(q.nature == Nature.Shy && q.relation < 80));
    public static bool Fighter(Person q) => q.helping || q.relation >= 62 && q.nature != Nature.Shy;
    static Gun WeaponOf(Person q) => q.relation >= 88 ? Gun.Rifle : q.gun == Gun.Fists ? Gun.Pistol : q.gun;
    public static bool Help(Person q, bool phone = true)
    {
        if (!CanHelp(q)) { if (phone) Phone(q, "help.no"); return false; } q.helping = true; if (q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 70) { if (phone) Phone(q, "help.yes"); Join(q); q.ped.hp = Mathf.Max(q.ped.hp, 130); q.ped.Arm(WeaponOf(q)); return true; }
        if (q.Alive && q.ped.Down || Company >= 4 && !StoreGuard.Is(q)) { q.helping = false; return false; } if (q.Alive) { Object.Destroy(q.ped.gameObject); q.ped = null; }
        // by car when the fight is on a street, on foot otherwise
        if (Random.value < .55f && ByCar(q, 95, 190, 8, out var c, out var pos, out float yaw)) { var pd = Ped.SpawnPerson(q, pos + Vector3.up * .3f, yaw); pd.hp = 140; pd.Arm(WeaponOf(q)); crew.Add(q); q.coming = true; pd.mind.Set(Job.Scene); Drive(c, pd, () => G.PlayerPos, 18, 24, false, () => { if (!pd || pd.Dead) return; pd.Unseat(); Join(q); }); if (phone) Phone(q, "help.car"); return true; }
        if (!Near(q, 28, 62)) { q.helping = false; if (phone) Phone(q, "call.busy"); return false; } q.ped.hp = 140; q.ped.Arm(WeaponOf(q)); Join(q); if (phone) Phone(q, "help.yes"); return true;
    }
    // a car on a road out of sight, for somebody who is coming
    static bool ByCar(Person q, float rmin, float rmax, float clear, out Car car, out Vector3 pos, out float yaw)
    {
        car = null; pos = default; yaw = 0; int e = G.NpcRoad(G.PlayerPos, rmin, rmax); if (e < 0) return false; var E = World.edges[e]; if (Vector3.Dot(E.dir, G.PlayerPos - E.pa) < 0 && E.rev >= 0 && World.edges[E.rev].traffic) E = World.edges[E.rev]; pos = E.At(E.len * .5f) + E.right * E.LaneOffset(E.lanes - 1) + Vector3.up * .2f; yaw = Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg; foreach (var o in Car.all) if (o && (o.transform.position - pos).sqrMagnitude < clear * clear) return false;
        var types = new[] { CarType.Sedan, CarType.Suv, CarType.Pickup, CarType.Sedan }; car = Car.Spawn(types[Mathf.Abs(q.seed) % 4], pos, yaw, Color.HSVToRGB(Mathf.Repeat(Mathf.Abs(q.seed % 997) * .013f, 1), .35f, .45f)); car.rb.linearVelocity = E.dir * 6; cars.Add(car); return true;
    }
    static readonly List<NpcDriver> drivers = new List<NpcDriver>(); static readonly List<Car> cars = new List<Car>(); static Ped attacker; static float attackT, flashWas, carT;
    static void Drive(Car c, Ped who, Func<Vector3> goal, float stop, float cruise, bool chase, Action arrived) { drivers.Add(NpcDriver.Drive(c, who, goal, stop, cruise, chase, arrived)); }
    // who is attacking you (or this friend)?
    public static Ped Threat(Ped me)
    {
        Ped best = null; float bs = 1e9f; var pp = G.PlayerPos; foreach (var q in Ped.all)
        {
            if (!q || q == me || q.Dead || q.Down) continue; bool hostile = q.Alien ? Aliens.Active : q.cop ? G.wanted >= 2 || q.HurtAgo < 6 && fighters.Contains(q.hurtBy) : q.foe && q.mind != null && q.mind.job == Job.Fight || q == attacker && Time.time < attackT && !(q.who != null && q.who.Close); if (!hostile) continue; float d = Flat(q.transform.position - me.transform.position).magnitude, dp = Flat(q.transform.position - pp).magnitude; if (d > 46 || dp > 60) continue; float s = d + dp * .35f - (me.hurtBy == q && me.HurtAgo < 5 ? 15 : 0); if (s < bs) { bs = s; best = q; }
        }
        return best;
    }
    // whoever has just hit the player, whatever they are (a guard, a clerk with a shotgun)
    static void Attacker()
    {
        if (G.hurtFlash > flashWas + .12f && G.hurtFrom != Vector3.zero) { Ped b = null; float bd = 2.6f; foreach (var q in Ped.all) { if (!q || q.Dead || q.Down || !q.armed && !q.foe || IsCrew(q)) continue; float d = Flat(q.transform.position - G.hurtFrom).magnitude; if (d < bd) { bd = d; b = q; } } if (b) { attacker = b; attackT = Time.time + 12; } } flashWas = G.hurtFlash;
        if (Time.time > carT) { carT = Time.time + 4; for (int i = cars.Count - 1; i >= 0; i--) { var c = cars[i]; if (!c || c.playerDriven || c.owned || c.dead) { cars.RemoveAt(i); continue; } bool used = c.driver || c.GetComponent<NpcDriver>(); foreach (var q in Ped.all) if (q && q.rideCar == c) used = true; if (used || Flat(c.transform.position - G.PlayerPos).magnitude < 140 || G.NpcSees(c.transform.position)) continue; cars.RemoveAt(i); Car.all.Remove(c); Object.Destroy(c.gameObject); } }
    }
    // friends who see you kill somebody for nothing
    public static void Shocked(Ped victim) { foreach (var q in crew.ToArray()) if (q.Alive && q.ped != victim && Flat(q.ped.transform.position - victim.transform.position).magnitude < 25) { Npcs.Like(q, q.nature == Nature.Hot || q.nature == Nature.Grumpy ? -4 : -10, -6); if (Life.Dear(q) && Random.value < .5f) Life.Upset(q, 3); if (q.Alive && Time.time > chatT) { chatT = Time.time + 8; Line(q.ped, "hang.kill", true); } } if (date != null && date.q.Alive && date.q.ped != victim && date.step > 0) { Npcs.Like(date.q, -20, -25); date.Finish(false, true); } }
    static void Engage()
    {
        foreach (var q in crew.ToArray())
        {
            if (!q.Alive || q.ped.Down) continue; var p = q.ped; var m = p.mind; if (m == null || m.job != Job.Follow && !(m.job == Job.Stand && q.helping)) continue; var th = Threat(p); if (!th) continue; bool ride = p.st == Ped.State.Ride;
            if (!Fighter(q) || date != null && date.q == q && q.nature != Nature.Hot) { if (Flat(th.transform.position - p.transform.position).magnitude < 26) m.Alarm(th.transform.position, true); continue; }
            if (p.gun == Gun.Fists || !p.armed || p.armed.Held == Gun.Fists) p.Arm(WeaponOf(q)); if (ride && p.gun != Gun.Pistol && p.gun != Gun.Smg) p.Arm(Gun.Pistol); if (!fighters.Contains(p)) fighters.Add(p); m.arriving = q.coming = false; m.Fight(th, false); if (Time.time > chatT) { chatT = Time.time + 7; Line(p, "hang.fight"); }
        }
    }
    public static void Retarget(Mind m)
    {
        var p = m.p; if (p.foe) { Ped best = null; float d0 = Flat(G.PlayerPos - p.transform.position).magnitude * .6f; foreach (var f in fighters) if (f && !f.Dead && f.st == Ped.State.Lead) { float d = Flat(f.transform.position - p.transform.position).magnitude; if (p.hurtBy == f && p.HurtAgo < 4) d *= .25f; if (d < d0) { d0 = d; best = f; } } m.target = best; m.vsPlayer = best == null; if (m.vsPlayer && Flat(G.PlayerPos - p.transform.position).magnitude > (p.who != null && p.who.enemy || p.gun != Gun.Fists ? 130 : 42) || m.t > 45 && !(p.who != null && p.who.enemy) && p.gun == Gun.Fists) GiveUp(p); return; }
        var t = Threat(p); if (t) m.target = t; else if (m.target && (m.target.Dead || m.target.Down || Flat(m.target.transform.position - p.transform.position).magnitude > 55 || m.target.cop && G.wanted < 2 && !m.target.Alien)) m.target = null; m.vsPlayer = false;
    }
    static void GiveUp(Ped p) { var q = p.who; p.foe = false; p.Holster(); p.mind.Set(Job.Leave); if (q != null && q.enemy) q.nextAt = Time.time + Random.Range(200f, 380f); }
    public static void FightOver(Ped p)
    {
        fighters.Remove(p); var q = p.who; if (p.armed) p.armed.aiming = false;
        if (p.foe) { if (G.busy) Line(p, "foe.win"); GiveUp(p); p.mind.hurry = true; return; }
        if (q != null && crew.Contains(q)) { bool was = q.helping; q.helping = false; p.Holster(); if (p.st == Ped.State.Ride) p.mind.job = Job.Follow; else Join(q); Npcs.Like(q, 4); if (Time.time > chatT) { chatT = Time.time + 6; Line(p, "help.done"); } if (was) q.hang = 0; return; } p.Holster(); Npcs.Release(p);
    }
    // a led person has been hurt
    public static void LedHurt(Ped p, float dmg, bool byPlayer, Ped by)
    {
        var q = p.who; if (q == null || p.hp <= 0) return; bool mine = crew.Contains(q);
        if (p.foe) { if ((p.hp < 34 && !q.avenger && q.nature != Nature.Proud && Random.value < (p.gun == Gun.Fists ? .7f : .4f) || q.rival && p.hp < 55) && p.mind != null && !p.Down) { if (q.rival) Life.Beaten(q); else Line(p, "foe.flee"); ScaredOff(q); p.foe = false; p.Holster(); p.mind.from = G.PlayerPos; p.mind.Set(Job.Flee); p.mind.span = 12; } else if (Random.value < .3f) Line(p, "foe.hurt"); if (favor != null) favor.CreepHurt(p); return; }
        if (byPlayer) { if (mine) { Line(p, "hang.hit", true); if (q.relation < 5) Dismiss(q, "bye.cold"); } if (favor != null && favor.creep == p) favor.CreepHurt(p); return; }
        if (!mine) return; if (Time.time > chatT) { chatT = Time.time + 4; Line(p, "hang.hurt"); }
        if (p.hp < 30 && !p.Down && p.mind != null) { crew.Remove(q); fighters.Remove(p); q.helping = false; Line(p, "help.leave", true); p.Holster(); if (p.st == Ped.State.Ride) return; p.mind.from = by ? by.transform.position : G.PlayerPos; p.mind.Set(Job.Flee); p.mind.span = 14; if (q.contact != null) Later(Random.Range(60f, 110f), () => { if (!q.dead) Contacts.Receive(q.contact, Lines.Get("text.patched", q)); }); }
    }
    public static bool Alarm(Ped p, Vector3 at, bool shots) { var q = p.who; if (q == null) return false; if (date != null && date.q == q && shots) date.Scare(); return crew.Contains(q) && Fighter(q) && !(date != null && date.q == q); }
    public static void Taunt(Ped p) { var q = p.who; if (q == null) return; q.named = true; G.hud.Say(q.First, Lines.Get("foe.taunt", q)); }
    public static void Died(Person q, bool byPlayer)
    {
        crew.Remove(q); if (ringing == q) StopRing(); bool loved = q.friend || q.partner || q.dating; if (date != null && date.q == q) date.Finish(false, true); if (favor != null && favor.q == q) favor.Close(false); if (favor != null && favor.creep && favor.creep.who == q) favor.CreepDied(byPlayer); if (q.enemy) { q.enemy = false; G.hud.Toast("ENEMY DOWN", new Color(1, .8f, .5f)); Drop("foe." + q.id); } if (!loved) return; int texts = 0;
        foreach (var o in Npcs.people.ToArray()) { if (o == q || o.dead || o.enemy || !o.friend || o.contact == null) continue; Npcs.Like(o, byPlayer ? -26 : -8, byPlayer ? -15 : -2); bool first = texts++ < 2; if (first) { var f = q.First; Later(Random.Range(14f, 60f), () => { if (!o.dead) Contacts.Receive(o.contact, Lines.Get(byPlayer ? "text.griefyou" : "text.grief", o, null, null, f)); }); } if (byPlayer && (first || Random.value < .3f) && o.relation < 15 && Random.value < .5f) Grudge(o, 0); }
    }

    // ------------------------------------------------------------------ grudges and enemies
    public static int Enemies { get { int n = 0; foreach (var q in Npcs.people) if (q.enemy && !q.dead) n++; return n; } }
    public static int PriceOf(Person q) => 150 + 100 * q.wave + (q.avenger ? 400 : 0) + q.robs * 80;
    // from now on they are after you; you hear from them first
    public static void Grudge(Person q, float soon)
    {
        if (q == null || q.dead || q.enemy || q.story || Enemies >= 5) return; Npcs.Know(q); if (q.partner || q.married) Life.Part(q, true); q.enemy = true; q.friend = q.partner = q.dating = q.told = q.engaged = q.home = q.best = q.rival = false; q.argue = 0; q.wave = q.scared = 0; q.relation = Mathf.Min(q.relation, -55); q.love = 0; q.textAt = Time.time + (soon > 0 ? soon : Random.Range(35f, 110f)); q.nextAt = q.textAt + Random.Range(60f, 170f);
        if (crew.Contains(q)) Dismiss(q, "bye.enemy"); if (date != null && date.q == q) date.Finish(false, true); if (favor != null && favor.q == q) favor.Close(false); var c = Npcs.Card(q); c.hidden = !q.number; c.relation = q.relation; c.love = 0; Bus.Emit("enemy.new", c); Contacts.Changed();
    }
    // somebody who loved the person you killed
    public static Person Avenger(Person victim)
    {
        if (Enemies >= 4) return null; bool f = victim != null && victim.female; var q = Npcs.Roll(Random.value < .4f); q.avenger = q.named = true; q.relation = -80; var b = f ? new[] { "sister", "best friend", "cousin", "wife" } : new[] { "brother", "best friend", "cousin", "husband" }; q.bond = b[Random.Range(0, 3)]; Grudge(q, 0); return q;
    }
    public static void Peace(Person q)
    {
        q.enemy = q.told = q.avenger = false; q.wave = q.scared = 0; q.relation = Mathf.Max(q.relation, -8); if (q.contact != null) { q.contact.hidden = false; q.contact.relation = q.relation; } Drop("foe." + q.id); if (q.Alive) { q.ped.foe = false; q.ped.Holster(); } Contacts.Changed();
    }
    public static void ScaredOff(Person q) { if (!q.enemy) return; q.scared++; q.nextAt = Time.time + Random.Range(420f, 640f); if (q.scared >= 2 && !q.avenger) Peace(q); }
    static void Ready(Ped p, Gun g, float hp) { p.foe = true; p.hp = hp; p.gun = Gun.Fists; if (g != Gun.Fists) p.Arm(g); }
    // they come for you: fists first, then a pistol, an SMG, and in the end two of them in a car
    public static bool Strike(Person q)
    {
        if (q.dead || !q.enemy) return false; int lv = Mathf.Min(3, q.wave + (q.avenger ? 1 : 0)); if (q.Alive) { if (q.ped.Down) return false; if (G.NpcSees(q.ped.transform.position)) { var m0 = q.ped.Lead(); Ready(q.ped, lv == 0 ? Gun.Fists : lv == 1 ? Gun.Pistol : Gun.Smg, 100 + lv * 12); m0.reach = lv == 0 ? 3.2f : 8.5f; m0.Set(Job.Confront); Struck(q); return true; } Object.Destroy(q.ped.gameObject); q.ped = null; }
        if (lv >= 3 && ByCar(q, 90, 185, 8, out var c, out var pos, out float yaw))
        {
            var a = Ped.SpawnPerson(q, pos + Vector3.up * .3f, yaw); Ready(a, Gun.Pistol, 125); a.mind.Set(Job.Fight); a.mind.vsPlayer = true; var h = Npcs.Roll(false); var b = Ped.SpawnPerson(h, pos + Vector3.up * .3f, yaw); Ready(b, Gun.Smg, 110); b.Sit(c, 1); b.mind.Set(Job.Fight); b.mind.vsPlayer = true;
            Drive(c, a, () => G.PlayerPos, 17, 30, true, () => { foreach (var x in new[] { a, b }) if (x && !x.Dead && x.mind != null) { if (x.st == Ped.State.Ride) x.Unseat(); x.mind.Fight(null, true); } if (a && !a.Dead) G.hud.Say(q.First, Lines.Get("foe.taunt.car", q)); }); Struck(q); return true;
        }
        if (!Npcs.HiddenAny(G.PlayerPos, 28, 58, out var p2, out float y2)) return false; var pd = Ped.SpawnPerson(q, p2, y2); var g = lv == 0 ? Gun.Fists : lv == 1 ? Gun.Pistol : Gun.Smg; Ready(pd, g, 100 + lv * 12); pd.mind.reach = lv == 0 ? 3.2f : 8.5f; pd.mind.Set(Job.Confront); Struck(q); return true;
    }
    static void Struck(Person q) { q.wave++; q.nextAt = Time.time + Random.Range(400f, 680f); }
    static float foeT;
    static void Foes()
    {
        if (Time.time < foeT) return; foeT = Time.time + 1; bool calm = !Story.Running && G.wanted < 3 && !Aliens.Active && !G.busy && !G.menu && !Talk.Active && !G.hud.Talking && !kissing && World.InBounds(G.PlayerPos, 100) && (!G.player.InCar || G.player.car.rb.linearVelocity.magnitude < 14); int near = 0; foreach (var q in Npcs.people) if (q.enemy && q.Alive && q.ped.foe) near++;
        foreach (var q in Npcs.people.ToArray())
        {
            bool with = q.Alive && crew.Contains(q); if (with && !markers.Exists(m => m.id == "crew." + q.id)) Put("crew." + q.id, q.name, q.ped.transform.position, q.partner || q.dating ? PINK : BLUE, "♦").ped = q.ped; else if (!with) Drop("crew." + q.id); if (!q.enemy || q.dead) { Drop("foe." + q.id); continue; } bool out1 = q.Alive && q.ped.foe; if (out1 && !markers.Exists(m => m.id == "foe." + q.id)) Put("foe." + q.id, q.name, q.ped.transform.position, RED, "!").ped = q.ped; else if (!out1) Drop("foe." + q.id);
            if (!q.told && Time.time > q.textAt) { q.told = true; var c = Npcs.Card(q); c.hidden = false; Contacts.Receive(c, Lines.Get(q.avenger ? "foe.avenge" : "foe.text", q, null, null, q.bond)); if (q.nextAt < Time.time + 45) q.nextAt = Time.time + Random.Range(60f, 150f); Contacts.Changed(); }
            else if (q.told && Time.time > q.nextAt && calm && near == 0 && date == null && Random.value < .25f) { if (Strike(q)) near++; else q.nextAt = Time.time + 25; }
        }
    }

    // ------------------------------------------------------------------ on the phone
    public static Favor pending; static float pendingT; static readonly HashSet<string> willing = new HashSet<string>();
    public static void Answer(Person q)
    {
        if (q.dead) { G.hud.Say("", "Nobody picks up."); return; } menu = ""; q.saw = Life.clock; if (q.enemy) { Phone(q, "call.enemy"); return; } if (q.rival) { Phone(q, "rival.hello"); return; } if (q.argue > 0) { Phone(q, "argue.call"); return; } if (q.relation < -12) { Phone(q, "call.angry"); return; } Phone(q, q.partner || q.dating ? "call.partner" : "call.friend");
    }
    // the buttons on the phone; some open a short list of their own
    static string menu = ""; static Person menuOf; static float menuT;
    public static List<(string label, Action act)> Options(Person q)
    {
        var o = new List<(string, Action)>(); void A(string l, Action a) => o.Add((l, () => { menu = ""; a(); Contacts.Changed(); })); void M(string l, string m) => o.Add((l, () => { menu = m; menuOf = q; menuT = Time.unscaledTime; Contacts.Changed(); })); if (q.dead) return o; if (menuOf != q || Time.unscaledTime - menuT > 40) menu = "";
        if (q.enemy)
        {
            A("Apologise", () => { bool ok = Npcs.always || !q.avenger && Random.value < .3f + q.scared * .15f; Phone(q, ok ? "foe.peace" : "sorry.no"); if (ok) Peace(q); }); if (G.money >= PriceOf(q)) A($"Pay ${PriceOf(q)}", () => { bool ok = Npcs.always || Random.value < (q.avenger ? .45f : .8f); if (!ok) { Phone(q, "pay.no"); return; } int pr = PriceOf(q); G.money -= pr; Sfx.Play(Sfx.Cash, .7f); G.hud.Say(q.name, Lines.Get("pay.ok", q, null, "$" + pr)); Peace(q); });
            A("Threaten", () => { bool ok = Random.value < .2f + G.kills * .01f + (q.nature == Nature.Shy ? .3f : 0); Phone(q, ok ? "scare.ok" : "scare.no"); if (ok) ScaredOff(q); else q.nextAt = Mathf.Min(q.nextAt, Time.time + 50); }); A("Insult", () => { Phone(q, "bye.enemy"); q.nextAt = Mathf.Min(q.nextAt, Time.time + 40); }); return o;
        }
        if (q.rival) { A("Back off.", () => Life.Answer(q, "back")); A("Come and say that to my face.", () => { Phone(q, "hang.yes"); q.nextAt = Mathf.Min(q.nextAt, Time.time + 8); }); A("Let me buy you a drink. ($20)", () => Life.Answer(q, "drink")); return o; }
        bool open = q.partner || q.dating || willing.Contains(q.id);
        switch (menu)
        {
            case "date": foreach (var (kind, label) in Date.KINDS) if (Date.Offered(kind)) { string k = kind; A(label, () => PhoneDate(q, k)); } M("Back", ""); return o;
            case "love": A("I love you.", () => Sweet(q, "I love you.", "text.love.you", "flirt.love", 2)); A("I miss you.", () => Sweet(q, "I miss you.", "text.miss.you", "flirt.partner", 1)); A("Nobody is like you.", () => Sweet(q, "Nobody is like you.", "text.love.you", "compliment.best", 1)); M("Back", ""); return o;
            case "money": if (G.money >= 100) A("Send $100", () => { G.money -= 100; Sfx.Play(Sfx.Cash, .6f); Contacts.Sent(Npcs.Card(q), "Sent you $100."); Npcs.Like(q, 7); Phone(q, "send.thanks"); }); foreach (var id in Life.GIFTS) if (Goods.Has(id)) { string g = id; A($"Send {g} ({Goods.Count(g)})", () => Courier(q, g)); } if (G.money >= 60) A("Order a present ($60)", () => { G.money -= 60; Sfx.Play(Sfx.Cash, .6f); Courier(q, null); }); if (q.debt > 0) { if (G.money >= q.debt) A($"Pay back ${q.debt}", () => { Life.PayBack(q, out var l); G.hud.Say(q.name, l); }); } else A("Can you lend me some money?", () => { Life.Lend(q, out var l); G.hud.Say(q.name, l); }); M("Back", ""); return o;
            case "us": if (q.partner && !q.home && Life.HasHome) A("Move in with me", () => { if (Npcs.always || q.love >= 60 && q.argue == 0) { Life.MoveIn(q); Phone(q, "steady.home.yes"); } else Phone(q, "steady.home.no"); }); if (q.engaged && Wedding.now == null) A("Let's get married today", () => { if (Wedding.Plan(q)) Phone(q, "steady.wed.plan"); else Phone(q, "call.busy"); }); if (Wedding.now != null && Wedding.now.q == q) A("I need more time", () => { Wedding.now.Close(); Phone(q, "steady.home.no"); Npcs.Like(q, -4, -6); }); if (q.dating && !q.partner && q.dates >= 2) A("Be my " + (q.female ? "girlfriend" : "boyfriend") + "?", () => { if (q.love >= 60) { Steady(q); Phone(q, "steady.yes"); } else Phone(q, "steady.no"); }); A(q.married ? "I want a divorce" : "I think we should break up", () => BreakUp(q)); M("Back", ""); return o;
        }
        if (q.argue > 0) foreach (var (l, a) in Life.Answers(q)) A(l, a);
        if (pending != null && pending.q == q && Time.time < pendingT) A("I'm on my way", () => { var f = pending; pending = null; Phone(q, "favor.yes"); f.Accept(); }); if (favor != null && favor.q == q) A("I can't make it", () => { Phone(q, "favor.no"); favor.Close(false); Npcs.Like(q, -3); }); if (date != null && date.q == q && date.step == 0) A("Cancel the date", () => { Phone(q, "break.sad"); Npcs.Like(q, -4, -5); date.Finish(false, true); });
        if (crew.Contains(q)) A("Let's split up", () => Dismiss(q)); else if (q.argue == 0) A(q.married ? "Come and join me" : "Hang out", () => HangOut(q)); if (date == null && open && q.argue == 0) M("Let's go on a date ...", "date"); else if (date == null && !open && q.relation >= 15) A("Ask out", () => AskOut(q)); if (Life.Dear(q) && q.argue == 0) M("Say something sweet ...", "love");
        A("Where are you?", () => { if (q.home && (q.athome || !q.Alive && Life.AtHome(q))) { G.hud.Say(q.name, "At home. Our home. I like saying that."); if (Life.Door(out var door)) Gps.Set(door); return; } string w = q.Alive ? Talk.Street(q.ped.transform.position) : string.IsNullOrEmpty(q.town) ? q.town = Pick("the Arts District", "Downtown", "Paradise", "the West Strip", "the Strip") : q.town; Phone(q, q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 250 ? "where.near" : "where.far", w); if (q.Alive) Gps.Set(q.ped.transform.position); });
        A("Ask for help", () => Help(q)); if (Life.CanWatch(q) && Life.lookout != q) A("Be my lookout", () => { if (crew.Contains(q) || HangOut(q, false)) { Life.lookout = q; Phone(q, "best.look.yes"); } else Phone(q, "call.busy"); }); M("Money and presents ...", "money"); if (q.partner || q.dating) M("About us ...", "us");
        A("Insult", () => { q.insults++; Phone(q, "insult.phone"); Npcs.Like(q, -12, -8); if (q.insults > 2 && (q.nature == Nature.Hot || q.nature == Nature.Proud)) Grudge(q, 0); }); return o;
    }
    // a few kind words on the phone; they count once in a while
    static void Sweet(Person q, string said, string text, string line, int love) { var c = Npcs.Card(q); q.saw = Life.clock; bool fresh = Time.time > q.sweet; q.sweet = Time.time + 240; if (fresh) { Life.Nice(q); Npcs.Like(q, 1, love); } if (PhoneCall.Live) { Phone(q, line); return; } var last = c.messages.Count > 0 ? c.messages[c.messages.Count - 1] : null; if (last == null || !last.mine || last.text != said) Contacts.Sent(c, said); Later(Random.Range(3f, 7f), () => { if (!q.dead) Contacts.Receive(c, Lines.Get(text, q)); }); }
    // a present that somebody brings to their door; null: the shop chooses
    static void Courier(Person q, string id)
    {
        if (id != null && !Goods.Take(id)) return; q.gifts++; int like = id == null ? 0 : Life.Liking(q, id), k = id == null ? -1 : Array.IndexOf(Life.GIFTS, id), again = k >= 0 ? q.given[k]++ : 0; float s = (like > 0 ? 1.6f : like < 0 ? .4f : 1) * (again > 2 ? .4f : 1); Npcs.Like(q, Mathf.RoundToInt((q.gifts > 6 ? 5 : 8) * s), Npcs.Into(q) ? Mathf.RoundToInt(5 * s) : 0); Life.Nice(q); Later(Random.Range(8f, 20f), () => { if (!q.dead) Contacts.Receive(Npcs.Card(q), Lines.Get("send.gift", q)); }); G.hud.Toast("A COURIER IS ON THE WAY", PINK);
    }
    // the end, said by you. Returns what they answer
    public static string BreakUp(Person q, bool say = true)
    {
        bool wed = q.married, hot = q.nature == Nature.Hot || q.nature == Nature.Proud; willing.Remove(q.id); Life.Part(q, false); string l = Lines.Get(wed ? "break.divorce" : hot ? "break.angry" : q.nature == Nature.Romantic || q.nature == Nature.Shy ? "break.sad" : "break.friend", q); if (say) G.hud.Say(q.name, l); Npcs.Like(q, q.nature == Nature.Chill ? -6 : hot || wed ? -24 : -14, -45); Contacts.Changed(); if (hot && Random.value < .25f) Grudge(q, 0); return l;
    }
    static string Pick(params string[] a) => a[Random.Range(0, a.Length)];
    public static bool AskOut(Person q)
    {
        if (!Npcs.Into(q)) { q.rejected++; Npcs.Like(q, q.rejected > 1 ? -4 : -1, -1); Phone(q, q.rejected > 2 ? "flirt.pushy" : "ask.orient"); return false; } if (q.relation < -8) { Phone(q, "ask.angry"); return false; } if (Npcs.always || q.love >= 30 && q.relation >= 20) { willing.Add(q.id); G.hud.Say(q.name, Lines.Get("ask.yes", q) + " " + Lines.Get("ask.where", q)); return true; } q.rejected++; Npcs.Like(q, q.rejected > 2 ? -5 : 0, -2); Phone(q, q.rejected > 2 ? "flirt.pushy" : "ask.no"); return false;
    }
    static void PhoneDate(Person q, string kind) { if (Plan(q, kind)) { willing.Remove(q.id); Phone(q, "date.wait"); } else Phone(q, "ask.busy"); }
    // text messages the player types: they answer in their own words
    public static bool OnText(Contact c, string text)
    {
        var q = c != null ? Npcs.Get(c.id) : null; if (q == null || q.dead || q.story) return false; string s = (text ?? "").ToLowerInvariant(), k; if (s.StartsWith("photo:")) return false;
        q.saw = Life.clock; if (q.enemy) k = "foe.text"; else if (q.rival) k = "rival.back.no"; else if (q.argue > 0) { if (s.Contains("sorry")) { bool ok = Life.Reason(q, "sorry", .2f, out k); string said = k; Later(Random.Range(3f, 6f), () => { if (q.dead) return; Contacts.Receive(c, said); if (ok) Life.MakeUp(q); }); return true; } k = "text.argue." + q.argue; } else if (q.relation < -12) k = s.Contains("sorry") ? "sorry.no" : "call.angry"; else if (s.Contains("sorry")) { k = "sorry.ok"; if (q.relation < 40) Npcs.Like(q, 1); } else if (Life.Dear(q) && (s.Contains("love") || s.Contains("miss"))) { Sweet2(q); k = s.Contains("miss") ? "text.miss.you" : "text.love.you"; } else if (s.Contains("where")) { Later(Random.Range(3f, 6f), () => { if (!q.dead) Contacts.Receive(c, Lines.Get(q.Alive ? "where.near" : "where.far", q, q.Alive ? Talk.Street(q.ped.transform.position) : string.IsNullOrEmpty(q.town) ? "Paradise" : q.town)); }); return true; }
        else if (s.Contains("on my way") && pending != null && pending.q == q && Time.time < pendingT) { var f = pending; pending = null; f.Accept(); k = "favor.yes"; } else k = q.partner || q.dating && q.love > 40 ? "text.partner" : q.friend ? "text.friend" : "how"; Later(Random.Range(3f, 6.5f), () => { if (!q.dead) Contacts.Receive(c, Lines.Get(k, q)); }); return true;
    }
    static void Sweet2(Person q) { if (Time.time < q.sweet) return; q.sweet = Time.time + 240; Life.Nice(q); Npcs.Like(q, 1, 1); }
    static void Texts()
    {
        if (Time.time < textT) return; textT = Time.time + 8; if (G.busy || Aliens.Active || G.hud.Talking) return; Person pick = null; int n = 0; foreach (var q in Npcs.people) { if (q.dead || q.enemy || q.argue > 0 || !q.friend || q.story || q.contact == null || Busy(q) || Time.time < q.textAt) continue; n++; if (Random.Range(0, n) == 0) pick = q; } if (pick == null) return; var p = pick; p.textAt = Time.time + Random.Range(190f, 460f); textT = Time.time + Random.Range(55f, 120f);
        bool miss = p.lastSeen > 0 && Time.time - p.lastSeen > 900 && Random.value < .5f; Contacts.Receive(p.contact, Lines.Get(miss ? "text.miss" : p.home && Random.value < .6f ? G.timeOfDay > 22 || G.timeOfDay < 4 ? "text.home.late" : "text.home" : p.engaged && Random.value < .4f ? "text.engaged" : p.married && Random.value < .3f ? "text.married" : p.best && Random.value < .6f ? "text.best" : p.partner || p.dating && p.love > 40 ? "text.partner" : p.favors > 0 && Random.value < .2f ? "text.thanks" : "text.friend", p)); if (miss) Npcs.Like(p, -1); if (Random.value < .25f) Feed.Add(new Post { author = p.name, handle = "@" + p.First.ToLowerInvariant() + Mathf.Abs(p.seed % 90), text = Lines.Get(p.partner || p.dating ? "post.love" : "post.friend", p), color = Npcs.Tint(p), likes = Random.Range(2, 160) });
    }
    // a friend rings: Y to answer
    // set to Phone.Incoming when the phone is there: (contact, line, answers, missed)
    public static Action<Contact, string, List<(string label, Action act)>, Action> ringer;
    static List<(string label, Action act)> Replies(Person q, Action y, Action n) => new List<(string, Action)> { ("Sure. I'm on my way.", () => { pending = null; G.hud.Say(q.name, Lines.Get("favor.yes", q)); y?.Invoke(); }), ("Sorry, I can't.", () => { pending = null; G.hud.Say(q.name, Lines.Get("favor.no", q)); Npcs.Like(q, -2); n?.Invoke(); }) };
    static void Missed(Person q, string line) { if (q.contact == null || q.dead) return; Contacts.Receive(q.contact, line); pendingT = Time.time + 170; }
    public static void Ring(Person q, string line, Action yes, Action no) { if (ringer != null) { ringer(Npcs.Card(q), line, Replies(q, yes, no), () => Missed(q, line)); return; } ringing = q; ringLine = line; ringYes = yes; ringNo = no; ringT = 14; ringBell = 0; G.hud.NpcRing(q.name, true); }
    static void StopRing() { ringing = null; G.hud.NpcRing("", false); }
    public static void PickUp()
    {
        var q = ringing; if (q == null) return; var l = ringLine; var y = ringYes; var n = ringNo; StopRing(); G.hud.Talk(q.name, l, Replies(q, y, n));
    }
    static void Requests(float dt)
    {
        if (ringing != null) { ringT -= dt; ringBell -= dt; if (ringBell <= 0) { ringBell = 1.9f; Sfx.Play(Sfx.Chime, .45f, 1.35f); } if (ringT <= 0 || G.busy) { var q = ringing; StopRing(); Missed(q, ringLine); } return; }
        if (Time.time < favT) return; favT = Time.time + 15; if (Story.Running || favor != null || date != null || G.wanted >= 2 || Aliens.Active || G.busy || G.menu || Talk.Active || G.hud.Talking || crew.Count > 0) return; Person pick = null; int n = 0; foreach (var q in Npcs.people) { if (q.dead || q.enemy || q.story || q.argue > 0 || !q.friend || q.relation < 40 || q.contact == null || Busy(q) || q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 90) continue; n++; if (Random.Range(0, n) == 0) pick = q; } if (pick == null) return; favT = Time.time + Random.Range(200f, 340f);
        if (pick.best && Random.value < .5f) { var b = pick; Ring(b, Lines.Get("best.call", b), () => HangOut(b, false), null); return; }
        var f = Favor.Make(pick, Pick("meet", "ride", "beat")); if (f == null) return; pending = f; Ring(pick, f.Ask, () => { pending = null; f.Accept(); }, () => pending = null);
    }

    // ------------------------------------------------------------------ love
    public static bool Plan(Person q, string kind) { if (date != null || Wedding.now != null || q == null || q.dead || q.enemy || !Date.Place(kind, out var at, out var place)) return false; if (favor != null && favor.q == q) favor.Close(false); date = new Date(q, kind, at, place); date.Begin(); return true; }
    public static void Steady(Person q) { q.partner = q.dating = true; q.ex = false; q.saw = q.nice = Life.clock; Npcs.Befriend(q); Npcs.Like(q, 8, 8); G.hud.Toast($"YOU AND {q.First.ToUpper()} ARE TOGETHER", PINK); Sfx.Play(Sfx.Chime, .6f, 1.2f); Contacts.Changed(); Jealous(q, q.ped, .5f); }
    // the others you are seeing find out
    static float jealousT;
    public static void Jealous(Person q, Ped here, float chance)
    {
        if (Time.time < jealousT) return; foreach (var o in Npcs.people.ToArray())
        {
            if (o == q || o.dead || o.enemy || !(o.partner || o.dating && o.love >= 35)) continue; jealousT = Time.time + 40; bool sees = o.Alive && here && !o.ped.Down && Flat(o.ped.transform.position - here.transform.position).magnitude < 24 && !Physics.Linecast(o.ped.transform.position + Vector3.up * 1.6f, here.transform.position + Vector3.up * 1.5f, Game.GroundMask, QueryTriggerInteraction.Ignore);
            if (sees) { G.hud.Say(o.First, Lines.Get("jealous.seen", o)); Npcs.Like(o, -22, -32); if (crew.Contains(o)) Dismiss(o, null); Split(o, q); Life.Upset(o, 2, false); } else if (Random.value < chance && o.contact != null) { string f = q.First; Later(Random.Range(40f, 110f), () => { if (o.dead || o.enemy || !(o.partner || o.dating)) return; Contacts.Receive(o.contact, Lines.Get("jealous.text", o, null, null, f)); Npcs.Like(o, -10, -20); Split(o, q); Life.Upset(o, 2, false); }); }
        }
    }
    static void Split(Person o, Person q) { if (o.love >= 28 || !(o.partner || o.dating)) return; Life.Part(o, true); string f = q.First; Later(Random.Range(6f, 16f), () => { if (o.dead || o.contact == null) return; Contacts.Receive(o.contact, Lines.Get("jealous.leave", o, null, null, f)); Contacts.Changed(); if (o.nature == Nature.Hot && o.relation < 0) Grudge(o, 0); }); }
    // face to face, a short quiet moment, and the lights go down (the scenes for two are in Love.cs)
    public static bool kissing; public static void Kiss(Ped p, Action done) => Love.Kiss(p, done);

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        for (int i = later.Count - 1; i >= 0; i--) if (Time.time >= later[i].at) { var a = later[i].a; later.RemoveAt(i); a(); } fighters.RemoveAll(p => !p || p.Dead); drivers.RemoveAll(d => !d);
        crew.RemoveAll(q => q.dead || !q.ped); Attacker(); if (G.busy && !busyWas) PlayerDown(); busyWas = G.busy;
        foreach (var d in drivers) if (d.who && d.Life > 45 && Flat(d.transform.position - G.PlayerPos).magnitude > 45) { var p = d.who; var c = d.car; d.End(); if (p && !p.Dead && p.st == Ped.State.Ride) { p.Unseat(); var q = p.who; if (p.foe) p.mind.Fight(null, true); else if (q != null) Join(q); } break; }
        engageT -= dt; if (engageT <= 0) { engageT = .35f; if (!G.busy) Engage(); }
        foreach (var q in crew.ToArray())
        {
            if (!q.Alive || q.ped.mind == null) continue; var m = q.ped.mind; float d = Flat(q.ped.transform.position - G.PlayerPos).magnitude; q.lastSeen = Time.time; if (m.waitHere && d > 190 && !G.NpcSees(q.ped.transform.position)) { Dismiss(q, null); continue; } if (d > 20 || m.arriving) continue; q.hang += dt; if (q.hang - q.hangGain * 22 > 22 && q.hangGain < 12) { q.hangGain++; Npcs.Like(q, 1, (q.dating || q.partner) && q.hangGain % 2 == 0 ? 1 : 0); }
            if (m.job != Job.Follow || m.hand) continue; m.chatT -= dt; if (m.chatT > 0 || G.hud.Speaking || G.hud.Talking) continue; m.chatT = Random.Range(26f, 54f); if (date != null && date.q == q) continue; bool ride = q.ped.st == Ped.State.Ride; float v = ride && q.ped.rideCar ? q.ped.rideCar.rb.linearVelocity.magnitude : 0; Line(q.ped, G.wanted > 0 ? "hang.wanted" : ride ? v > 31 ? "hang.fast" : "hang.car" : G.night > .5f && Random.value < .4f ? "hang.night" : G.night < .2f && G.timeOfDay > 11 && G.timeOfDay < 17 && Random.value < .3f ? "hang.day" : "hang.walk");
        }
        if (!hooked) { hooked = true; Car.bump += Bump; } favor?.Tick(dt); date?.Tick(dt); Texts(); Requests(dt); Foes();
    }
    static bool hooked; static float bumpT;
    static void Bump(Car c, Collision k)
    {
        if (!G || !G.player || G.player.car != c || k.relativeVelocity.magnitude < 6 || Time.time < bumpT) return; bool with = false; foreach (var q in crew) if (q.Alive && q.ped.rideCar == c) with = true; if (favor != null && favor.q.Alive && favor.q.ped.rideCar == c) with = true; if (!with) return; bumpT = Time.time + 3; if (date != null && date.Crash()) return; foreach (var q in crew) if (q.Alive && q.ped.rideCar == c) { Line(q.ped, "hang.crash"); return; } if (favor != null && favor.q.Alive) Line(favor.q.ped, "hang.crash");
    }
    static void PlayerDown()
    {
        var was = crew.ToArray(); foreach (var q in was) { crew.Remove(q); q.helping = q.coming = false; fighters.Remove(q.ped); if (q.Alive) { if (q.ped.st == Ped.State.Ride) q.ped.Unseat(); if (!q.ped.Down && q.ped.mind != null && q.ped.mind.job != Job.Fight) q.ped.mind.Set(Job.Leave); } } if (date != null) date.Finish(false, true); if (favor != null) favor.Close(false); Person f = null; foreach (var q in Npcs.people) if (q.friend && !q.dead && q.contact != null && (f == null || q.relation + q.love > f.relation + f.love)) f = q; if (f != null && Random.value < .8f) { var q = f; Later(13, () => { if (!q.dead) Contacts.Receive(q.contact, Lines.Get("text.hospital", q)); }); }
    }
}

// A small favour for a friend: meet them, give them a ride, or chase somebody off.
public class Favor
{
    public Person q; public string kind, place, place2; public Vector3 at, to; public Ped creep; public int step; public float t, walkT; bool said; static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } static readonly Color COL = new Color(.45f, .85f, 1f);
    public string Ask => Lines.Get("favor." + kind, q, place);
    static bool Spot(Vector3 around, float rmin, float rmax, out Vector3 at, out string name)
    {
        at = around; name = ""; var l = new List<StoreSpot>(); foreach (var s in World.stores) { float d = Flat(s.pos - around).magnitude; if (s.kind != StoreKind.Paint && d > rmin && d < rmax) l.Add(s); } if (l.Count == 0) { if (!World.RandomWalkNear(around, rmin, rmax, out int w0, out float s0)) return false; at = World.walks[w0].Eval(s0, out _); at.y = World.CURB; name = Talk.Street(at); return true; }
        var st = l[UnityEngine.Random.Range(0, l.Count)]; at = st.pos; name = Talk.Title(st.name) + " on " + Talk.Street(st.pos); if (World.SnapToWalk(st.pos, 45, out int w, out float s1)) { var W = World.walks[w]; float k = Mathf.Clamp(s1 + (s1 > W.len * .5f ? -5.5f : 5.5f), 0, W.len); at = W.Eval(k, out _); at.y = World.CURB; } return true;
    }
    public static Favor Make(Person q, string kind)
    {
        var f = new Favor { q = q, kind = kind }; if (!Spot(Game.I.PlayerPos, 140, 620, out f.at, out f.place)) return null; if (kind == "ride") { if (!Spot(f.at, 420, 1300, out f.to, out f.place2)) return null; if (World.RandomWalkNear(Game.I.PlayerPos, 140, 460, out int w, out float s)) { f.at = World.walks[w].Eval(s, out _); f.at.y = World.CURB; f.place = Talk.Street(f.at); } } return f;
    }
    public void Accept() { if (Friends.favor != null || q.dead) return; Friends.favor = this; t = 0; step = 0; Friends.Put("favor", q.First, at, COL, "♦", true); G.hud.Toast(kind == "meet" ? $"MEET {q.First.ToUpper()}" : kind == "ride" ? $"PICK UP {q.First.ToUpper()}" : $"HELP {q.First.ToUpper()}", COL); Contacts.Changed(); }
    void Bodies(float d)
    {
        if (!q.Alive) { if (d > 95 || d > 55 && G.NpcSees(at)) return; Ped.SpawnPerson(q, at, UnityEngine.Random.Range(0, 360f)); q.ped.mind.Set(Job.Stand); } else if (Flat(q.ped.transform.position - at).magnitude > 60 && !G.NpcSees(q.ped.transform.position) && !q.ped.Down) { q.ped.transform.position = at; q.ped.Lead().Set(Job.Stand); } else if (q.ped.mind == null) q.ped.Lead().GoTo(at, 1.5f, () => q.ped.mind.Set(Job.Stand), 1, true);
        if (kind == "beat" && !creep && step == 0 && q.Alive) { var h = Npcs.Roll(false); h.nature = Nature.Hot; h.named = false; var p = q.ped.transform.position + q.ped.transform.forward * 1.2f; for (int i = 0; i < 12; i++) { var c = q.ped.transform.position + Quaternion.Euler(0, i * 30, 0) * q.ped.transform.forward * 2.3f; if (Aliens.Ground(c, 0, out var g) && g.y < 1.5f && !World.OnRoad(g.x, g.z)) { p = g; break; } } creep = Ped.SpawnPerson(h, p, Quaternion.LookRotation(Flat(q.ped.transform.position - p) + Vector3.forward * .001f).eulerAngles.y); creep.mind.Set(Job.Stand); creep.hp = 90; }
    }
    public void Tick(float dt)
    {
        t += dt; if (q.dead) { Close(false); return; } var pl = G.player; float d = Flat(at - G.PlayerPos).magnitude; if (step == 0 && d < 100) Bodies(d); var p = q.ped; float dp = p ? Flat(p.transform.position - G.PlayerPos).magnitude : 999; if (t > (step == 0 ? 480 : 540)) { if (q.contact != null) Contacts.Receive(q.contact, Lines.Get("favor.late", q)); Npcs.Like(q, -6); Close(false); return; } if (!p || p.Dead || p.Down) return;
        if (kind == "meet") { if (dp < 4.2f && !pl.InCar && !Talk.Active && !G.hud.Talking && !G.menu && step == 0) { step = 1; Talk.Ask(p, Lines.Get("favor.meet.talk", q), new List<(string, Action)> { ("Tell me everything.", () => Done(12)), ("You can always call me.", () => Done(9)), ("Here, take $40. It'll get better.", () => { if (G.money >= 40) { G.money -= 40; Done(15); } else Done(7); }), ("I've only got a minute.", () => Done(3)) }); } return; }
        if (kind == "ride")
        {
            if (step == 0) { if (p.mind == null) return; bool car = pl.InCar && pl.Driving; if (car && Flat(pl.car.transform.position - p.transform.position).magnitude < 14 && pl.car.rb.linearVelocity.magnitude < 3) { if (p.mind.job != Job.Follow) p.mind.Set(Job.Follow); } else if (car && p.mind.job == Job.Follow && Flat(pl.car.transform.position - p.transform.position).magnitude > 30) p.mind.Set(Job.Stand); else if (!pl.InCar && dp < 4 && !said) { said = true; Friends.Line(p, "favor.ride.car", true); } return; }
            if (p.st != Ped.State.Ride && p.mind != null && p.mind.job != Job.Follow) p.mind.Set(Job.Follow); if (p.st == Ped.State.Ride && p.rideCar && Flat(p.rideCar.transform.position - to).magnitude < 24 && p.rideCar.rb.linearVelocity.magnitude < 2.2f) { p.Unseat(); Friends.Line(p, "favor.ride.done", true); G.money += 60; G.hud.Toast("+$60", new Color(.5f, 1, .6f)); Sfx.Play(Sfx.Cash, .6f); Done(14); } return;
        }
        if (step == 1 && creep && !creep.Dead && !creep.foe && !creep.Down) { step = 0; creep.Lead().Set(Job.Stand); return; }      // you walked off: he is still there
        if (step == 0 && creep && !creep.Dead && Flat(creep.transform.position - G.PlayerPos).magnitude < 6.5f && !pl.InCar) { step = 1; G.hud.Say("Loudmouth", Lines.Get("favor.beat.him")); creep.foe = true; creep.gun = Gun.Fists; creep.Lead().Fight(null, true); }
    }
    public void Seated() { if (kind != "ride" || step != 0) return; step = 1; t = 0; Friends.Put("favor", q.First, to, COL, "♦", true); G.hud.Say(q.First, Lines.Get("favor.ride.in", q, place2)); }
    public void CreepDied(bool byPlayer) { if (kind != "beat") return; creep = null; if (!byPlayer) { Done(5); return; } if (q.Alive) Friends.Line(q.ped, "favor.beat.dead", true); Npcs.Like(q, -10); Close(false); }
    public void CreepHurt(Ped p) { if (kind != "beat" || p != creep || p.Dead || p.hp <= 0) return; if (p.hp < 48) { p.foe = false; if (p.mind != null) { p.mind.from = G.PlayerPos; p.mind.Set(Job.Flee); p.mind.span = 14; } creep = null; if (q.Alive) Friends.Line(q.ped, "favor.beat.done", true); Done(16); } }
    void Done(int rel) { q.favors++; Npcs.Like(q, rel, Npcs.Into(q) && q.love > 0 ? 3 : 0); if (q.contact != null) { var x = q; Friends.Later(UnityEngine.Random.Range(50f, 100f), () => { if (!x.dead && x.friend) Contacts.Receive(x.contact, Lines.Get("text.thanks", x)); }); } G.hud.Toast($"{q.First.ToUpper()} LIKES YOU MORE", COL); Close(true); }
    public void Close(bool ok) { if (Friends.favor == this) Friends.favor = null; Friends.Drop("favor"); if (creep && !creep.Dead && creep.mind != null) { creep.foe = false; creep.mind.Set(Job.Leave); } creep = null; if (q.Alive && !q.ped.Down && !Friends.crew.Contains(q)) { if (q.ped.st == Ped.State.Ride) q.ped.Unseat(); if (Talk.ped != q.ped && q.ped.mind != null) q.ped.mind.Set(Job.Leave); else if (q.ped.mind != null) { var x = q; Friends.Later(1, () => { if (x.Alive && x.ped.mind != null && Talk.ped != x.ped && !Friends.crew.Contains(x)) x.ped.mind.Set(Job.Leave); }); } } Contacts.Changed(); }
}

// A date from "see you there" to "good night".
public partial class Date
{
    public Person q; public string kind, place; public Vector3 at; public int step; public float t, total, score, walked, driven; public int bets, wins, crashes, asked, love0; bool late, inShop, warned; int lastMoney; Vector3 lastP; float lakeT, lineT, fastT, awayT, stillT, scareT; bool lake; readonly HashSet<string> seenQ = new HashSet<string>(); static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } public static readonly Color COL = new Color(1f, .45f, .65f);
    public Date(Person p, string k, Vector3 pos, string name) { q = p; kind = k; at = pos; place = name; love0 = p.love; }
    public const float WALK = 60, DRIVE = 900;
    public static bool Place(string kind, out Vector3 at, out string name)
    {
        var pp = Game.I.PlayerPos; at = pp; name = ""; if (kind == "casino" || kind == "market") { var s = Nearest(kind == "casino" ? StoreKind.Casino : StoreKind.Mart, 12); if (s == null) return false; at = Meeting(s); name = Talk.Title(s.name); return true; }
        if (kind != "lake" && kind != "drive" && kind != "hills") return PlaceMore(kind, out at, out name);
        if (kind == "lake") { name = "the lake on the Strip"; bool any = false; foreach (var p in World.LakeShore(World.spawn, 5.5f, 90, 5)) if (Aliens.Ground(p, 0, out var g) && g.y < 1.5f && !World.Lake(g) && !World.OnRoad(g.x, g.z)) { if (!any) at = g; any = true; if (Walkable(g)) { at = g; break; } } return any; }
        if (!World.RandomWalkNear(pp, 45, 130, out int w1, out float s1) && !World.RandomWalkNear(pp, 20, 300, out w1, out s1)) return false; at = World.walks[w1].Eval(s1, out _); at.y = World.CURB; name = Talk.Street(at); return true;
    }
    public void Begin() { t = total = 0; step = 0; q.dating |= q.love >= 45; Friends.Put("date", "Date: " + q.First, at, COL, "♥", true); if (kind == "hills" && !Viewpoint(at, out view)) kind = "drive"; G.hud.Toast(ByCar ? $"PICK {q.First.ToUpper()} UP AT {place.ToUpper()}" : $"MEET {q.First.ToUpper()} AT {place.ToUpper()}", COL); Npcs.Card(q).hidden = false; Contacts.Changed(); }
    public void Unhook() { Over = gone = true; Friends.Drop("date"); }
    Ped P => q.ped;
    // gets them there without popping up in plain sight
    float bringT, hereT, nearT, nearD = 1e9f;
    void Bring(float d, float dt)
    {
        if (d > 130) return; bringT -= dt; if (q.Alive) { if (P.mind != null && (P.mind.job == Job.Follow || P.mind.job == Job.Talk || P.mind.job == Job.Scene || P.mind.job == Job.Go && t < 90)) return; float dp = Flat(P.transform.position - at).magnitude; if (dp > 70 && !G.NpcSees(P.transform.position) && !P.Down) { Object.Destroy(P.gameObject); q.ped = null; return; } if (dp > 2.2f && !P.Down) { var m = P.Lead(); if (m.job != Job.Go) m.GoTo(at, 1.9f, () => { if (P && P.mind != null) P.mind.Set(Job.Stand); }, .8f, dp > 20); } else if (P.mind == null || P.mind.job != Job.Stand) P.Lead().Set(Job.Stand); return; }
        if (bringT > 0) return; bringT = .6f; if (!G.NpcSees(at) && d > 16 || d > 85) { Ped.SpawnPerson(q, at, UnityEngine.Random.Range(0, 360f)); P.mind.Set(Job.Stand); } else if (Npcs.HiddenAny(at, 12, 42, out var pos, out float yaw)) { Ped.SpawnPerson(q, pos, yaw); P.mind.GoTo(at, 1.9f, () => { if (P && P.mind != null) P.mind.Set(Job.Stand); }, .8f); }
    }
    // You are there and they get no closer: they turn up round the next corner, in the end right beside you (the screen blinks if you would
    // see it). A date never fails because somebody could not find a way.
    void Hurry(float d, float dp, float dt)
    {
        if (d > 24 || G.busy || G.menu) { hereT = nearT = 0; nearD = 1e9f; return; } hereT += dt; nearT += dt; if (dp < nearD - .8f) { nearD = dp; nearT = 0; } if (dp < 3.9f || hereT < 9 || nearT < 7 && hereT < 36 || q.Alive && (P.Down || P.st == Ped.State.Ride || Talk.ped == P)) return;
        bool watched = q.Alive && G.NpcSees(P.transform.position) && Flat(P.transform.position - G.cam.transform.position).magnitude < 22, seen = false; if (watched && (nearT < 7 || hereT < 24)) return; nearT = 3.5f; bool car = G.player.InCar; if (!Npcs.HiddenAny(at, 6, 17, out var pos, out float yaw) && (hereT < 16 || !Npcs.Beside(car ? at : G.PlayerPos, car ? 4.5f : 2.4f, 7, out pos, out yaw, out seen))) return;
        if (!seen && !watched) { Turn(pos, yaw); return; } G.hud.NpcFade(1, .2f); Friends.Later(.32f, () => { Turn(pos, yaw); G.hud.NpcFade(0, .4f); });
    }
    void Turn(Vector3 pos, float yaw)
    {
        if (Over || step > 0 || q.dead || q.Alive && (P.Down || P.st == Ped.State.Ride)) return; if (!q.Alive) Ped.SpawnPerson(q, pos, yaw); else { P.Lead(); P.mind.Place(pos, yaw); } nearD = 1e9f; nearT = 0; P.mind.GoTo(G.player.InCar ? at : G.PlayerPos, 1.9f, () => { if (P && P.mind != null) P.mind.Set(Job.Stand); }, 1.6f);
    }
    public void Tick(float dt)
    {
        t += dt; total += dt; var pl = G.player; var pp = G.PlayerPos; if (q.dead) { Finish(false, true); return; } if (scareT > 0) scareT -= dt; if (Scene) { if (G.wanted >= 2 || Aliens.Active) Finish(false, true); return; } if (step > 0 && step < 5 && !q.Alive && !G.busy && !pl.InCar && (bringT -= dt) <= 0) { bringT = 1; if (Friends.Near(q, 14, 40)) Friends.Join(q); }
        if (step > 0 && (G.wanted >= 2 || Aliens.Active) && step < 5) { if (!warned) { warned = true; Friends.Line(P, "date.danger", true); } Npcs.Like(q, -5, -7); Finish(false, true); return; }
        float d = Flat(at - pp).magnitude, dp = q.Alive ? Flat(P.transform.position - pp).magnitude : 999; if (G.menu && step == 2) { Shop(); return; }
        switch (step)
        {
            case 0:
                if (total > 480) { if (q.contact != null) Contacts.Receive(q.contact, Lines.Get("date.noshow", q)); Npcs.Like(q, -10, -14); Life.Upset(q, 4, false); Finish(false, true); return; } late = total > 300; Bring(d, dt); Hurry(d, dp, dt); if (!q.Alive || P.Down || Talk.Active || G.hud.Talking) return;
                if (ByCar) { if (pl.InCar && pl.Driving && Flat(pl.car.transform.position - P.transform.position).magnitude < 15 && pl.car.rb.linearVelocity.magnitude < 3) { Friends.Join(q); } else if (!pl.InCar && dp < 4.2f && !warned) { warned = true; Friends.Line(P, "favor.ride.car", true); Friends.Join(q); } return; }
                if (dp < 3.8f && !pl.InCar && !G.menu && (P.mind == null || P.mind.job != Job.Follow || !P.mind.arriving)) Meet(); return;
            case 1: if (!Talk.Active) Activity(); return;
            case 2: if (kind == "lake") LakeTick(dt, pp, dp); else if (kind == "drive") DriveTick(dt); else if (kind == "hills") HillsTick(dt, pp); else if (Staged) { if (t > 20) { score -= 2; Next(); } } else if (!doubling) { Shop(); if (t > 240 && step == 2) { score -= 2; Next(); } } if (!ByCar && !Staged && dp > 38 && !pl.InCar) { awayT += dt; if (awayT > 14) { Friends.Line(P, "date.walkaway", true); awayT = -20; score -= 3; } } else if (awayT > 0) awayT = 0; return;
            case 3: if (Talk.Active || G.hud.Talking || G.menu) { t = 0; return; } if (t < 2.2f) return; if (ByCar && pl.InCar) { if (pl.car.rb.linearVelocity.magnitude > 2) { if (t > 6 && t < 6.1f) G.hud.Toast("STOP SOMEWHERE QUIET", COL); return; } Question(true); } else if (asked >= 4) { step = 4; t = 0; } else if (dp < 4.5f && q.Alive && P.st == Ped.State.Lead && !pl.InCar) Question(false); else if (t > 70) { step = 4; t = 0; } return;
            case 4: if (Talk.Active || G.hud.Talking || G.menu || Friends.kissing) { t = 0; return; } if (t < 1.6f || !q.Alive) { if (!q.Alive) Finish(false, true); return; } if (pl.InCar) { if (pl.car.rb.linearVelocity.magnitude < 2) EndCar(); return; } if (dp < 4.5f && P.st == Ped.State.Lead) GoodNight(); else if (t > 60) Finish(true, false); return;
            case 5: if (Talk.Active || G.hud.Talking || Friends.kissing || G.menu) { t = 0; return; } if (t > 3) Finish(true, false); return;      // walked away from the goodbye
        }
    }
    void Meet()
    {
        step = 1; t = 0; Friends.Jealous(q, P, .22f); Friends.Join(q); if (P.mind != null) P.mind.arriving = false; q.coming = false; string l = Lines.Get(late ? "date.late" : "date.hello", q); Talk.Ask(P, l, new List<(string, Action)> { ("You look wonderful.", () => { score += q.nature == Nature.Romantic || q.nature == Nature.Proud ? 4 : 3; }), (late ? "I'm sorry, I got held up." : "I've been looking forward to this.", () => { score += q.nature == Nature.Friendly || q.nature == Nature.Shy ? 4 : 2; }), ("So. Ready for trouble?", () => { score += q.nature == Nature.Funny || q.nature == Nature.Hot ? 4 : q.nature == Nature.Shy ? 0 : 2; }) });
    }
    void Activity()
    {
        step = 2; t = 0; lastP = G.PlayerPos; lastMoney = G.money; if (!q.Alive) return; Friends.Join(q); P.mind.arriving = false; q.coming = false; Friends.Drop("date"); if (Staged) { Npcs.Run(Stage(kind == "dinner" ? Dinner : kind == "show" ? Show : kind == "range" ? Range : kind == "wheel" ? Wheel : (Func<IEnumerator>)Fountain)); return; } string l = kind == "casino" ? "date.casino" : kind == "market" ? "date.mart" : kind == "lake" ? "date.lake" : "date.drive"; Friends.Line(P, l, true); G.hud.Toast(kind == "casino" ? "PLAY TOGETHER: WIN SOMETHING" : kind == "market" ? "BUY SOMETHING TO EAT TOGETHER" : kind == "lake" ? "WALK ALONG THE WATER TOGETHER" : "TAKE THEM FOR A DRIVE, NO CRASHING", COL); if (kind == "casino" || kind == "market") { StoreSpot s = null; float bd = 400; foreach (var x in World.stores) if (x.kind == (kind == "casino" ? StoreKind.Casino : StoreKind.Mart)) { float d = Flat(x.pos - at).magnitude; if (d < bd) { bd = d; s = x; } } if (s != null) Gps.Set(s.pos); }
    }
    // in a casino or a shop together: what happens to your money tells how it went
    void Shop()
    {
        var so = Shops.open; bool here = so != null && so.kind == (kind == "casino" ? StoreKind.Casino : StoreKind.Mart) && (kind == "casino" || kind == "market"); if (here) { if (!inShop) { inShop = true; lastMoney = G.money; } if (G.money < lastMoney) bets++; else if (G.money > lastMoney) { wins++; if (G.money - lastMoney >= 100) score += 1; } lastMoney = G.money; return; }
        if (!inShop || G.menu) return; inShop = false; if (kind == "casino") { if (wins > 0) { score += 7 + Mathf.Min(4, wins); Friends.Line(P, "date.win", true); More(); } else if (bets > 0) { score += 3; Friends.Line(P, "date.lose", true); More(); } } else if (bets > 0) { score += 7; Friends.Line(P, "date.mart.eat", true); Next(); }
    }
    void More() { if (doubled) Next(); else Npcs.Run(Double()); }
    void LakeTick(float dt, Vector3 pp, float dp)
    {
        lakeT -= dt; if (lakeT <= 0) { lakeT = .5f; lake = World.NearestArea(2, pp, 90, out _, out _); } float mv = Flat(pp - lastP).magnitude; lastP = pp; if (mv < 2 && dp < 10 && lake && !G.player.InCar && !G.player.Swimming) { float w0 = walked; walked += mv; for (int i = 1; i < 3; i++) if (w0 < WALK * i / 3 && walked >= WALK * i / 3) Friends.Line(P, "date.lake.walk", true); } if (walked >= WALK) { score += 8; Next(); } else if (t > 300) { score -= 2; Next(); }
    }
    void DriveTick(float dt)
    {
        var pl = G.player; bool with = q.Alive && P.st == Ped.State.Ride && pl.car && P.rideCar == pl.car; if (!with) { stillT += dt; if (stillT > 120) { Friends.Line(P, "date.walkaway", true); score -= 5; Next(); } return; } stillT = 0; float v = pl.car.rb.linearVelocity.magnitude; driven += v * dt; lineT -= dt; fastT -= dt;
        if (v > 34 && fastT <= 0) { fastT = 16; Friends.Line(P, "date.drive.fast", true); score += q.nature == Nature.Hot || q.nature == Nature.Funny ? 1.5f : q.nature == Nature.Shy || q.nature == Nature.Grumpy ? -2.5f : -.5f; } else if (lineT <= 0 && v > 5) { lineT = Random(14, 24); Friends.Line(P, "date.drive.talk"); } if (driven >= DRIVE) { score += 9 - crashes * 2; Next(); }
    }
    static float Random(float a, float b) => UnityEngine.Random.Range(a, b);
    public void Seated() { if (!ByCar || step >= 2) return; step = 2; t = 0; lastP = G.PlayerPos; lineT = 9; Friends.Jealous(q, P, .2f); Friends.Drop("date"); bool far = kind == "hills"; Friends.Line(P, far ? "date.hills" : "date.drive", true); if (far) Friends.Put("date", "The view", view, COL, "♥", true); G.hud.Toast(far ? "DRIVE OUT TO THE VIEW" : "TAKE THEM FOR A DRIVE, NO CRASHING", COL); }
    public bool Crash() { if (step != 2 && step != 3 || !q.Alive || P.st != Ped.State.Ride) return false; crashes++; score -= 4; Friends.Line(P, "date.crash", true); if (crashes >= 4) { Npcs.Like(q, -8, -8); if (P.rideCar && P.rideCar.rb.linearVelocity.magnitude < 6) P.Unseat(); Finish(false, true); } return true; }
    public void Scare() { if (scareT > 0 || step == 0) return; scareT = 8; score -= 2; }
    public void Hit() { Friends.Line(P, "date.hit", true); Npcs.Like(q, -15, -25); Finish(false, true); }
    public void Stranded() { if (step == 0) { if (P && P.mind != null) P.mind.Set(Job.Stand); return; } Friends.Line(P, "date.walkaway", true); Npcs.Like(q, -8, -12); Finish(false, true); }
    void Next() { step = 3; t = 0; if (q.Alive) Friends.Join(q); if (q.Alive && P.mind != null) { P.mind.arriving = false; q.coming = false; } }
    // R romantic, H honest, F bold and funny
    static readonly (string key, (string label, char tag)[] a)[] QS = {
        ("dream", new[] { ("Somewhere with snow. And you.", 'R'), ("Nowhere. This is home.", 'H'), ("Anywhere the police don't know me.", 'F') }),
        ("star", new[] { ("Tonight, honestly.", 'R'), ("Somebody helped me when I had nothing.", 'H'), ("I won a pie eating contest by accident.", 'F') }),
        ("fear", new[] { ("I'm scared this is too good to last.", 'R'), ("I'm afraid of ending up alone here.", 'H'), ("I once lost a fight against a vending machine.", 'F') }),
        ("eat", new[] { ("Sweet. Like the company.", 'R'), ("Salty. Always has been.", 'H'), ("Yes.", 'F') }),
        ("city", new[] { ("I think it was to meet you.", 'R'), ("To start over.", 'H'), ("I took the wrong bus.", 'F') }),
        ("rich", new[] { ("Take you somewhere you've never been.", 'R'), ("Pay back everyone I owe.", 'H'), ("Buy the casino and turn the music down.", 'F') }) };
    int Rate(char tag) => Taste(q).IndexOf(tag);
    public int BestAnswer { get { if (curQ < 0) return 0; int b = 0; for (int i = 0; i < 3; i++) if (Rate(QS[curQ].a[i].tag) < Rate(QS[curQ].a[b].tag)) b = i; return b; } }
    int curQ = -1;
    void Question(bool car)
    {
        asked++; for (int i = 0; i < 20; i++) { curQ = UnityEngine.Random.Range(0, QS.Length); if (seenQ.Add(QS[curQ].key)) break; } var o = new List<(string, Action)>(); foreach (var (label, tag) in QS[curQ].a) { char g = tag; o.Add((label, () => Answered(g))); } string l = Lines.Get("date.q." + QS[curQ].key, q); step = 3; t = -99; if (car) G.hud.Talk(q.name, l, o); else if (!Talk.Ask(P, l, o)) { t = 0; asked--; }
    }
    void Answered(char tag) { int r = Rate(tag); score += r == 0 ? 6 : r == 1 ? 3 : -4; G.hud.Say(q.First, Lines.Get(r == 0 ? "date.a.great" : r == 1 ? "date.a.ok" : "date.a.bad", q)); int want = kind == "casino" || kind == "market" || Staged || kind == "hills" ? 1 : 2; step = asked >= want ? 4 : 3; t = 0; }
    void EndCar()
    {
        step = 5; var o = new List<(string, Action)> { ("Good night. I had a great time.", () => Finish(true, false)), ("Let me walk you to the door.", () => { score += 2; step = 4; t = 0; G.hud.Toast("GET OUT OF THE CAR", COL); walkOut = true; }) }; if (walkOut) { step = 4; t = 0; return; } G.hud.Talk(q.name, Lines.Get(score >= 14 ? "date.good" : score >= 5 ? "date.ok" : "date.bad", q), o, () => { if (step == 5) Finish(true, false); });
    }
    bool walkOut;
    void GoodNight()
    {
        step = 5; t = 0; var o = new List<(string, Action)>(); bool warm = score >= 8 && q.love + score >= 32; if (warm || q.partner) o.Add(("Kiss them goodnight", () => { var p = P; Friends.Later(.15f, () => Love.Kiss(p, () => Finish(true, false), q.partner && q.love >= 70)); })); else o.Add(("Hug them goodnight", () => { var p = P; Friends.Later(.15f, () => Love.Hug(p, () => Finish(true, false))); })); bool ask = !q.partner && q.dates >= 1 && q.love + score >= 60; if (ask) { o.Add(("I'd love that.", () => { Friends.Steady(q); G.hud.Say(q.First, Lines.Get("steady.yes", q)); Finish(true, false); })); o.Add(("Let's not rush.", () => { G.hud.Say(q.First, Lines.Get("steady.later", q)); Finish(true, false); })); } o.Add(("Good night.", () => Finish(true, false))); if (!Talk.Ask(P, Lines.Get(ask ? "steady.ask" : score >= 14 ? "date.good" : score >= 5 ? "date.ok" : "date.bad", q), o)) { step = 4; t = 0; }
    }
    public bool Over { get; private set; }
    // ok: it ran its course; quiet: they left, nothing more to say
    public void Finish(bool ok, bool quiet)
    {
        if (Over) return; Over = true; if (Friends.date == this) Friends.date = null; Friends.Drop("date"); var c = q.contact; Friends.crew.Remove(q); q.helping = q.coming = false;
        Love.LetGo(q, null); if (ok) { if (Favourite(q, kind)) score += 3; int lv = Mathf.RoundToInt(Mathf.Clamp(score, -12, 26)); q.dates++; q.saw = Life.clock; if (score > 4) Life.Nice(q); Npcs.Like(q, Mathf.RoundToInt(Mathf.Clamp(score * .45f, -8, 10)), lv); if (score >= 6 && q.love >= 30) q.dating = true; G.hud.Toast(score >= 14 ? "A PERFECT DATE" : score >= 5 ? "A GOOD DATE" : "AN AWKWARD DATE", COL); if (c != null) { c.love = q.love; var x = q; Friends.Later(Random(25, 60), () => { if (!x.dead && !x.enemy) Contacts.Receive(x.contact, Lines.Get(x.dating || x.partner ? "text.partner" : "text.after", x)); }); if (score >= 10) Feed.Add(new Post { author = q.name, handle = "@" + q.First.ToLowerInvariant() + Mathf.Abs(q.seed % 90), text = Lines.Get("post.love", q), color = Npcs.Tint(q), likes = UnityEngine.Random.Range(5, 220) }); } Bus.Emit("date.done", c); }
        if (q.Alive && !P.Down) { if (P.st == Ped.State.Ride && P.rideCar && P.rideCar.rb.linearVelocity.magnitude < 7) P.Unseat(); if (P.st == Ped.State.Lead) { if (Talk.ped == P) Talk.Break(); var m = P.Lead(); m.side = false; if (!quiet && (kind == "hills" && Flat(view - G.PlayerPos).magnitude < 120 || q.married)) { Friends.Join(q); m.arriving = q.coming = false; } else { if (!quiet) Npcs.Pose(P, BodyPose.P.Wave, 1.6f); m.hurry = quiet; m.Set(Job.Leave); } } } Contacts.Changed();
    }
}
