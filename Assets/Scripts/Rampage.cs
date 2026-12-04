using System.Collections.Generic;
using UnityEngine;

// THIRTY: one man on a rampage across the city. Heavy guns on foot, rockets for crowds, stolen cars to run people down;
// SWAT teams come for him as the count goes up. Take him down for a bounty: a few minutes later he is back.
// Off when crime is switched off in the options; he stays away while a story mission runs.
public static class Rampage
{
    static Game G => Game.I;
    public static Ped man; public static int kills, total; public static bool forceNear, ignoreYou;
    static Car car; static NpcDriver drv; static Ped victim; static Vector3 roam; static int mode;      // mode 0 on foot, 1 walking to a car, 2 driving
    static float nextT = 60, pickT, gunT, jackT, modeT, deadT, rocketT = -99, boomT = -99, relocT, swatT, tauntT, slowT; static Vector3 boomAt; static int wave; static bool chaseYou;
    static readonly List<Ped> swat = new List<Ped>();
    public static bool On => man && !man.Dead; public static bool Driving => On && mode == 2 && man.st == Ped.State.Ride; public static int Mode => mode;
    static readonly Color RED = new Color(1, .16f, .12f), GOLD = new Color(1, .82f, .3f);
    static readonly Gun[] KIT = { Gun.Rifle, Gun.Minigun, Gun.Shotgun, Gun.Rifle, Gun.Minigun, Gun.Smg };
    static readonly string[] TAUNTS = { "That all you got?", "Come get some!", "Big mistake.", "Nobody stops me!", "You're next!", "Keep running!" };

    public static void Init() { Bus.on -= OnBus; Bus.on += OnBus; Clear(); nextT = Random.Range(50f, 90f); total = 0; }
    static void Clear()
    {
        if (drv) drv.End(); drv = null; if (man) Object.Destroy(man.gameObject); man = null; car = null; victim = null; mode = 0; kills = 0; wave = 0;
        foreach (var s in swat) if (s) Object.Destroy(s.gameObject); swat.Clear();
    }
    public static bool Blip(out Vector3 at) { at = On ? man.transform.position : Vector3.zero; return On; }
    public static void Test() { forceNear = true; nextT = 0; }
    public static void ForceJack() { jackT = 0; pickT = 0; }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return;
        if (Crime.Level == 0) { if (man || swat.Count > 0) Clear(); return; }
        Swat(dt);
        if (!man) { nextT -= dt; if (nextT <= 0) { if (Story.Running || G.busy || Gfx.testing && !forceNear) nextT = 20; else Spawn(); } return; }
        var pos = man.transform.position;
        if (man.Dead) { deadT += dt; if (deadT > 30 && (!G.NpcSees(pos) || deadT > 120)) { Object.Destroy(man.gameObject); man = null; car = null; drv = null; } return; }
        if (Story.Running && !G.NpcSees(pos)) { Clear(); nextT = 120; return; }
        float dp = Flat(G.PlayerPos - pos); if (man.gun == Gun.Launcher) rocketT = Time.time;
        // far behind you: he turns up somewhere near again, never in sight
        relocT -= dt; if (relocT <= 0) { relocT = 3; if (dp > 420 && mode != 2 && !G.NpcSees(pos) && Npcs.Hidden(G.PlayerPos, 110, 190, out var np, out float ny)) { man.transform.SetPositionAndRotation(np, Quaternion.Euler(0, ny, 0)); man.body.Moved(); victim = null; mode = 0; car = null; } }
        if (mode == 2) { DriveTick(dt); return; }
        if (man.Down || man.st == Ped.State.Ride || man.mind == null) return;      // knocked over, or still climbing out of a car
        if (mode == 1) { modeT -= dt; if (modeT <= 0 || !car || car.dead || car.playerDriven) { Debug.Log($"[RAMPAGE] gave up on the car ({(car ? Flat(Ped.DoorAt(car, 0) - pos).ToString("0.0") + " m, job " + man.mind.job : "gone")})"); mode = 0; car = null; } else return; }
        gunT -= dt; jackT -= dt; pickT -= dt; if (gunT <= 0) Weapon(); if (pickT > 0) return; pickT = .5f;
        var m = man.mind;
        // you: close by, or the one who hurt him
        bool you = !ignoreYou && !G.busy && (dp < 22 || man.hurtByPlayer && man.HurtAgo < 15 && dp < 80);
        if (you) { if (dp < 18 && man.gun == Gun.Launcher) man.Arm(Gun.Rifle); if (m.job != Job.Fight || !m.vsPlayer) m.Fight(null, true); return; }
        if (jackT <= 0 && FindCar(pos, out var c)) { StartJack(c); return; }
        victim = Victim(pos, 55);
        if (victim) { if (man.gun == Gun.Launcher && Flat(victim.transform.position - pos) < 13) man.Arm(Gun.Rifle); if (m.job != Job.Fight || m.target != victim || m.vsPlayer) m.Fight(victim, false); return; }      // no rockets at arm's length
        // nobody close: off to where people are
        if (m.job != Job.Go || Flat(roam - pos) < 4) { roam = Roam(); m.GoTo(roam, 3.6f, null, 2f); }
    }

    static void Spawn()
    {
        var pp = G.PlayerPos; float a = forceNear ? 12 : 85, b = forceNear ? 26 : 160;
        if (!Npcs.Hidden(pp, a, b, out var pos, out float yaw)) { nextT = 8; return; }
        var h = HumanBody.CreateCustom("thirty", pos, yaw); if (!h) { nextT = 1e9f; return; }
        var q = Npcs.Roll(false); q.name = "Thirty"; q.named = false; q.nature = Nature.Hot;
        man = Ped.SpawnWild(h, q); man.hp = 1500; man.Arm(Gun.Rifle); man.mind.calm = 1e9f;
        kills = 0; wave = 0; mode = 0; car = null; drv = null; deadT = 0; gunT = Random.Range(10f, 16f); jackT = Random.Range(30f, 50f); pickT = 0; swatT = 0; chaseYou = false;
        G.hud.Big(total > 0 ? "THIRTY IS BACK" : "THIRTY IS ON A RAMPAGE", RED, 3.5f); G.hud.Toast("FOLLOW THE RED BLIP", RED);
        Debug.Log($"[RAMPAGE] THIRTY at {pos}");
    }

    static Ped Victim(Vector3 at, float r)
    {
        Ped best = null; float bs = 1e9f;
        foreach (var q in Ped.all)
        {
            if (!q || q == man || q.Dead || !q.enabled || q.st == Ped.State.Ride || q.st == Ped.State.Held || q.Essential || Friends.IsCrew(q)) continue;
            float d = Flat(q.transform.position - at); if (d > r) continue;
            float s = d - (swat.Contains(q) ? 25 : 0) - (q.cop ? 8 : 0) + (q.Down ? 30 : 0); if (s < bs) { bs = s; best = q; }
        }
        return best;
    }
    static int Crowd(Vector3 at) { int n = 0; foreach (var q in Ped.all) if (q && q != man && !q.Dead && (q.transform.position - at).sqrMagnitude < 64) n++; return n; }
    static void Weapon()
    {
        gunT = Random.Range(14f, 24f); var g = KIT[Random.Range(0, KIT.Length)];
        if (victim && Crowd(victim.transform.position) >= 3 || Random.value < .22f) { g = Gun.Launcher; gunT = Random.Range(7f, 11f); }      // a crowd: rockets
        if (g == Gun.Launcher && Flat(G.PlayerPos - man.transform.position) < 20) g = Gun.Rifle;
        if (man.gun != g) man.Arm(g);
    }
    static Vector3 Roam()
    {
        var to = G.PlayerPos + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * Random.Range(25f, 60f);
        if (World.SnapToWalk(to, 80, out int w, out float s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; return q; }
        return to;
    }

    // ------------------------------------------------------------------ cars
    // any traffic car, with its driver or left standing in the panic
    static bool Fits(Car c) => c && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.driverDead && !c.dead && !c.net && !c.owned && !c.police && !c.Military && !c.Emergency && !c.playerDriven && c.type != CarType.Truck && !c.Sinking && !Crime.Uses(c) && !ServiceCrew.FromDriver(c) && !c.GetComponent<NpcDriver>();
    public static string CarsNear() { if (!On) return "-"; int a = 0, f = 0; var at = man.transform.position; foreach (var c in Car.all) if (c && Flat(c.transform.position - at) < 60) { a++; if (Fits(c)) f++; } return f + "/" + a; }
    static bool FindCar(Vector3 at, out Car best)
    {
        best = null; float bs = 1e9f; foreach (var c in Car.all) { if (!Fits(c)) continue; float d = Flat(c.transform.position - at); if (d > 60) continue; float s = d + Mathf.Abs(c.Speed) * 3; if (s < bs) { bs = s; best = c; } } return best;
    }
    static void StartJack(Car c) { car = c; mode = 1; modeT = 16; jackT = Random.Range(55f, 85f); c.ai.parked = true; man.mind.GoTo(Ped.DoorAt(c, 0), 5.4f, Board, 1.1f); Debug.Log($"[RAMPAGE] goes for a {c.type} {Flat(c.transform.position - man.transform.position):0} m away"); }
    static void Board()
    {
        if (!On || mode != 1 || !car || car.dead || car.playerDriven || Flat(Ped.DoorAt(car, 0) - man.transform.position) > 3) { Debug.Log($"[RAMPAGE] no car: {(car ? Flat(Ped.DoorAt(car, 0) - man.transform.position).ToString("0.0") + " m from the door" : "gone")}"); mode = 0; car = null; return; }
        if (car.driver) { G.EjectDriver(car.driver, car); car.driver = null; }
        var ai = car.ai; car.ai = null; if (ai) Object.Destroy(ai);
        victim = null; chaseYou = false; roam = Roam(); drv = NpcDriver.Drive(car, man, Goal, -100, 26, true, null); mode = 2; modeT = Random.Range(35f, 55f); pickT = 0; slowT = 0;
        G.hud.Toast("THIRTY STOLE A CAR", RED); Debug.Log("[RAMPAGE] drives off");
    }
    static Vector3 Goal() => chaseYou ? G.PlayerPos : victim && !victim.Dead && !victim.Down && victim.st != Ped.State.Ride ? victim.transform.position : roam;
    static void DriveTick(float dt)
    {
        modeT -= dt; if (car) slowT = Mathf.Abs(car.Speed) < 1 ? slowT + dt : 0;
        if (!drv || !car || car.dead || man.rideCar != car || modeT <= 0 || slowT > 7)
        {
            if (drv) drv.End(); drv = null; mode = 0; car = null; jackT = Random.Range(45f, 75f); return;      // out he gets (Mind.RideTick)
        }
        pickT -= dt; if (pickT > 0) return; pickT = 1.2f;
        var p = car.transform.position; var f = car.transform.forward; float dp = Flat(G.PlayerPos - p);
        chaseYou = !ignoreYou && !G.busy && !G.player.InCar && dp < 45 && (man.hurtByPlayer && man.HurtAgo < 20 || Random.value < .25f || chaseYou);
        if (chaseYou) return;
        Ped best = null; float bs = 1e9f;
        foreach (var q in Ped.all)
        {
            if (!q || q == man || q.Dead || q.Down || !q.enabled || q.st == Ped.State.Ride || q.Essential || Friends.IsCrew(q)) continue;
            var r = q.transform.position - p; float d = Flat(r); if (d > 70 || d < 3) continue; float s = d - Vector3.Dot(f, r.normalized) * 30; if (s < bs) { bs = s; best = q; }
        }
        victim = best; if (!victim && Flat(roam - p) < 15) roam = Roam();
    }

    // ------------------------------------------------------------------ SWAT
    static void Swat(float dt)
    {
        for (int i = swat.Count - 1; i >= 0; i--)
        {
            var s = swat[i]; if (!s) { swat.RemoveAt(i); continue; }
            if (s.Dead || !On) { if (s.Dead && s.DeadFor < 40) continue; if (!G.NpcSees(s.transform.position) || Flat(s.transform.position - G.PlayerPos) > 120) { Object.Destroy(s.gameObject); swat.RemoveAt(i); } continue; }
            if (s.Down || s.st == Ped.State.Ride) continue; var m = s.mind ?? s.Lead(); if (m.job != Job.Fight || m.target != man) m.Fight(man, false);
        }
        if (!On) return; swatT -= dt; if (swatT > 0) return;
        int want = kills >= 45 ? 4 : kills >= 25 ? 3 : kills >= 12 ? 2 : kills >= 5 ? 1 : 0;
        if (want > wave) { wave++; swatT = 20; Team(wave >= 3 ? 4 : 3); }
        else if (kills >= 45 && swat.Count < 4) { swatT = 45; Team(4); }      // they keep coming while he keeps killing
    }
    static void Team(int n)
    {
        var at = man.transform.position; int made = 0;
        for (int i = 0; i < n * 3 && made < n; i++)
        {
            if (!Npcs.Hidden(at, 30, 60, out var p, out _)) continue;
            var s = Ped.SpawnCop(p, Ped.Unit.Swat); s.hp = 180; s.Arm(Gun.Rifle); s.Lead().Fight(man, false); swat.Add(s); made++;
        }
        if (made > 0) G.hud.Toast("SWAT IS MOVING IN ON THIRTY", new Color(.5f, .7f, 1));
    }

    // ------------------------------------------------------------------ hits and kills
    public static void Hurt(Ped p, bool byPlayer, Ped by)
    {
        if (p != man || p.Dead) return; var m = p.mind; if (m == null) return;
        if (mode == 2) { if (byPlayer) chaseYou = !ignoreYou && !G.player.InCar; return; }
        if (byPlayer && !ignoreYou) { if (!p.Down && (m.job != Job.Fight || !m.vsPlayer)) m.Fight(null, true); if (Time.time > tauntT) { tauntT = Time.time + 12; G.hud.Say("THIRTY", TAUNTS[Random.Range(0, TAUNTS.Length)]); } }
        else if (by && by != p && !by.Dead && (m.job != Job.Fight || !m.target || m.target.Dead)) m.Fight(by, false);
    }
    static void OnBus(string e, object a)
    {
        if (e == "boom") { if (man && a is Vector3 b && Time.time - rocketT < 4 && (b - man.transform.position).sqrMagnitude < 110 * 110) { boomAt = b; boomT = Time.time; } return; }
        if (e != "ped.killed" || !man || !(a is Ped d)) return;
        if (d == man) { Fell(); return; }
        bool his = d.hurtBy == man || Time.time - boomT < 1.2f && (d.transform.position - boomAt).sqrMagnitude < 15 * 15 || car && mode == 2 && (d.transform.position - car.transform.position).sqrMagnitude < 9 * 9;
        if (!his) return; kills++; total++;
        if (kills % 10 == 0) G.hud.Toast($"THIRTY HAS KILLED {kills} PEOPLE", RED);
    }
    static void Fell()
    {
        deadT = 0; nextT = Random.Range(150f, 240f); if (drv) drv.End(); drv = null; mode = 0;
        if (man.hurtByPlayer) { G.money += 50000; G.hud.Big("YOU TOOK DOWN THIRTY", GOLD, 4); G.hud.Toast("BOUNTY  +$50,000", GOLD); } else G.hud.Toast("THIRTY IS DOWN", GOLD);
        Debug.Log($"[RAMPAGE] THIRTY down after {kills} kills (by you: {man.hurtByPlayer})");
    }
}

public partial class Ped
{
    // somebody with a model and a mind of their own, out to hurt everyone (Rampage.cs)
    public static Ped SpawnWild(HumanBody h, Person q)
    {
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.Setup(); pd.speed = h.Likes; pd.who = q; q.ped = pd; pd.mind = new Mind(pd); pd.st = State.Lead; pd.wild = pd.foe = true; return pd;
    }
}
