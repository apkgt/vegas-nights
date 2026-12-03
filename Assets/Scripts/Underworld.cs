using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static PhoneUI;

// Contracts (a hitman for somebody you can see, somebody you know, or another player online) and street races that other drivers offer you
// at a red light, or when they pull up beside you.
public static class Underworld
{
    static Game G => Game.I; public static readonly Color RED2 = Hex("ff4d5e"), DARKR = Hex("140b0e"), CARD3 = Hex("24141a"), CARD4 = Hex("341c24"); public const string HIT = "HITCONTRACT:";
    // ------------------------------------------------------------------ contracts
    public class Job { public string who; public Ped target, killer; public Person person; public int price; public float t, limit = 180; public bool done, far, online; }
    public static readonly List<Job> jobs = new List<Job>(); public static int Done, Failed;
    public static int Price(Ped p) => p ? p.cop ? 2500 : 800 : 0; public static int Price(Person q) => 1200 + Mathf.Max(0, q.relation) * 15 + (q.friend ? 600 : 0); public const int PLAYER = 3000;
    public static Ped Visible() { Ped best = null; float bd = 70; var cam = G.cam.transform; foreach (var p in Ped.all) { if (!p || p.Dead || p.Down || p.Essential || p.Alien || p.st == Ped.State.Ride || HumanShield.Is(p)) continue; var d = p.transform.position - cam.position; float m = d.magnitude; if (m > bd || Vector3.Angle(cam.forward, d) > 28) continue; bd = m; best = p; } return best; }
    public static List<Person> Known() => Npcs.people.FindAll(q => q.known && !q.dead && !q.story && !q.essential && q.named);
    public static string Hire(Ped p, Person q, int player, out Job job)
    {
        job = null; int price = player >= 0 ? PLAYER : q != null ? Price(q) : Price(p); if (G.money < Promo.Cash(price)) return $"Half up front is not how this works. ${price:N0}."; if (jobs.Count >= 2) return "Two at a time. Wait.";
        if (player >= 0) { if (!Online.On || Online.net == null) return "They are not around."; G.money -= Promo.Cash(price); Online.net.SendChat(HIT + player + ":" + Online.net.NameOf(Online.MeId)); job = new Job { who = Online.net.NameOf(player), price = price, online = true, limit = 150 }; jobs.Add(job); Note(price, job.who); return "The contract is out."; }
        if (q != null && q.Alive && q.ped) p = q.ped; if (q == null && (!p || p.Dead)) return "Lost sight of them.";
        G.money -= Promo.Cash(price); job = new Job { who = q != null ? q.name : "the stranger", target = p, person = q, price = price, far = !p }; if (p) job.killer = Send(p); jobs.Add(job); Note(price, job.who); return job.far ? "Leave it with us. You will hear." : "Someone is on the way.";
    }
    static void Note(int price, string who) { if (price > 0) PhoneWallet.Note("Contract: " + who, -Promo.Cash(price)); Sfx.Play(Sfx.Cash, .5f, .7f); }
    // the one who does it: comes from behind, armed, leaves when it is done
    static Ped Send(Ped target)
    {
        var at = target.transform.position - target.transform.forward * 26 + Vector3.right * 6; if (World.SnapToWalk(at, 60, out int w, out float s)) at = World.walks[w].Eval(s, out _); var q = Npcs.Roll(false); var k = Ped.SpawnPerson(q, at, 0); k.foe = false; k.hp = 160; k.Arm(Random.value < .5f ? Gun.Pistol : Gun.Smg); k.mind.Fight(target, false); return k;
    }
    // a contract on you, from another player
    public static bool Net(int from, string text)
    {
        if (!text.StartsWith(HIT)) return false; var p = text.Substring(HIT.Length).Split(':'); if (p.Length < 2 || !int.TryParse(p[0], out int target) || target != Online.MeId) return true;
        var pos = G.PlayerPos - G.player.transform.forward * 28; Modules.Goon(pos, Random.value < .5f ? Gun.Smg : Gun.Pistol, 170); G.hud.Big("A HITMAN IS AFTER YOU", RED2, 3); G.hud.Toast("Paid for by " + p[1], RED2); return true;
    }
    public static void Tick(float dt)
    {
        for (int i = jobs.Count - 1; i >= 0; i--)
        {
            var j = jobs[i]; j.t += dt; bool dead = j.target ? j.target.Dead : false;
            if (j.online) { if (j.t > 40) { Tell("The contract on " + j.who + " is running. Pay was taken."); jobs.RemoveAt(i); Done++; } continue; }
            if (j.far) { if (j.t > 75) { if (j.person != null) { j.person.dead = true; if (j.person.Alive && j.person.ped) j.person.ped.KillNow(); } Tell(j.who + ": it is done."); Done++; jobs.RemoveAt(i); } continue; }
            if (dead) { Tell(j.who + ": it is done."); Done++; Leave(j); jobs.RemoveAt(i); if (Random.value < .15f) G.AddWanted(1, "CONTRACT KILLING"); continue; }
            if (!j.killer || j.killer.Dead || j.t > j.limit || !j.target) { int back = j.price / 2; G.money += back; Tell($"It went wrong. ${back:N0} back."); Failed++; Leave(j); jobs.RemoveAt(i); continue; }
            if (j.killer.mind != null && j.killer.mind.job != global::Job.Fight) j.killer.mind.Fight(j.target, false);
        }
        Race(dt);
    }
    static void Leave(Job j) { if (j.killer && !j.killer.Dead && j.killer.mind != null) { j.killer.mind.from = j.killer.transform.position; j.killer.mind.Set(global::Job.Leave); } }
    static void Tell(string s) => Notify.Push("Unknown number", s, RED2);

    // ------------------------------------------------------------------ street races
    public static Car rival; static Vector3 finish; static float cool = 30, side, stillT, wait, raceT, count = -1; public static bool Offering => wait > 0; public static bool Racing => count >= 0; static int bet; public static int Won, Lost; static Car mine;
    static void Race(float dt)
    {
        var p = G.player; cool -= dt; if (Racing) { RaceTick(dt); return; }
        if (wait > 0) { wait -= dt; if (!p.Driving || !rival || rival.dead) { wait = 0; return; } G.hud.Prompt($"They want to race. ${bet}  <b>E</b> yes"); if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame || Auto) { Auto = false; Go(); } else if (wait <= 0 || p.car.rb.linearVelocity.magnitude > 6) { wait = 0; G.hud.Prompt(null); cool = 40; } return; }
        if (cool > 0 || !p.Driving || p.car.police || p.car.tracked || G.wanted > 0 || TrafficLaw.state != TrafficLaw.S.None || G.autoDrive) return; var c = p.car; float sp = c.rb.linearVelocity.magnitude; stillT = sp < .8f ? stillT + dt : 0; side = sp > 6 && sp < 18 ? side + dt : 0; if (stillT < 1.4f && side < 3) return;
        foreach (var o in Car.all)
        {
            if (!o || o == c || o.dead || !o.ai || o.ai.mode != CarAI.Mode.Traffic || o.police || o.Military || !o.driver || o.driverDead || o.type == CarType.Truck || o.type == CarType.Taxi) continue; var d = o.transform.position - c.transform.position; float lat = Mathf.Abs(Vector3.Dot(d, c.transform.right)), lon = Vector3.Dot(d, c.transform.forward); if (lat < 1.8f || lat > 7 || Mathf.Abs(lon) > 5 || Vector3.Dot(o.transform.forward, c.transform.forward) < .85f || Mathf.Abs(o.rb.linearVelocity.magnitude - sp) > 3) continue;
            stillT = side = 0; cool = 90; if (Random.value > (sp < 1 ? .45f : .2f)) return; Offer(o); return;
        }
    }
    public static bool Auto; public static void Offer(Car o) { rival = o; bet = Mathf.Clamp(G.money / 10 / 50 * 50, 100, 1000); wait = 9; Sfx.At(Sfx.EngStart, o.transform.position, .9f, 1.2f, 40); G.hud.Toast("The driver next to you revs the engine.", Hex("ffd24a")); }
    static void Go()
    {
        wait = 0; var c = G.player.car; mine = c; float best = 0; finish = c.transform.position + c.transform.forward * 700; for (int k = 0; k < 14; k++) { int e = World.RandomEdgeNear(c.transform.position, 550, 900); if (e < 0) continue; var E = World.edges[e]; if (!E.traffic || E.cls > 3) continue; var m = E.At(E.len / 2); float s = Vector3.Dot((m - c.transform.position).normalized, c.transform.forward); if (s > best) { best = s; finish = m; } }
        Gps.Set(finish); count = 3.5f; raceT = 0; G.hud.Prompt(null); if (rival.ai) { rival.ai.parked = true; } G.hud.Toast($"Race to the marker. ${bet} on it.", Hex("ffd24a"));
    }
    static void RaceTick(float dt)
    {
        var p = G.player; if (count > 0) { int was = Mathf.CeilToInt(count); count -= dt; int n = Mathf.CeilToInt(count); if (n != was && n > 0) { G.hud.Big(n.ToString(), Hex("ffd24a"), .8f); Sfx.Play(Sfx.Click, .8f, .8f); } if (count <= 0) { count = 0; G.hud.Big("GO!", GREEN, 1); if (rival && rival.ai) { rival.ai.parked = false; rival.ai.Goto(finish, true); } } return; }
        raceT += dt; float me = Flat(p.transform.position - finish), them = rival ? Flat(rival.transform.position - finish) : 1e9f;
        if (me < 16) { End(true); return; } if (them < 16) { End(false); return; } if (!p.InCar || p.car != mine || raceT > 160 || !rival || rival.dead) { End(false, true); return; }
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    static void End(bool win, bool off = false) { count = -1; Gps.Clear(); if (win) { G.money += bet; Won++; G.hud.Big("YOU WIN", GREEN, 2.5f); G.hud.Toast($"+${bet}", GREEN); Sfx.Play(Sfx.Cash, .8f); } else { G.money = Mathf.Max(0, G.money - bet); Lost++; G.hud.Big(off ? "RACE OFF" : "YOU LOST", RED2, 2.5f); G.hud.Toast($"-${bet}", RED2); } if (rival && rival.ai) { rival.ai.mode = CarAI.Mode.Traffic; rival.ai.cruise = 13; } rival = null; cool = 120; }
    // the rival gets a bit more from its engine than ordinary traffic, otherwise it would never win
    public static void Fixed()
    {
        if (count != 0 || !rival || rival.dead || !rival.rb) return; var v = rival.rb.linearVelocity; float sp = Vector3.Dot(v, rival.transform.forward); if (rival.throttle > .4f && sp > 3 && sp < 27) rival.rb.AddForce(rival.transform.forward * rival.rb.mass * 3.2f, ForceMode.Force);
    }
}
public class UnderworldHost : MonoBehaviour { void FixedUpdate() => Underworld.Fixed(); }
// the app: one dark screen, three ways to pick somebody
public class HitPage : PhonePage
{
    public override Color Back => Underworld.DARKR; public override Color Accent => Underworld.RED2; static Game G => Game.I; float d; public override void Tick(float dt) { if ((d += dt) > 1) { d = 0; Dirty(); } }
    public override void Draw()
    {
        Fixed(true); Ico("back", 24, 70, 17, DIM); Txt("Contracts", 40, 56, 190, 22, INK, true); Right("$" + G.money.ToString("N0"), W - 16, 60, 110, 16, GREEN, true); Fixed(false); float y = 2;
        foreach (var j in Underworld.jobs) { Box(12, y, W - 24, 48, Underworld.CARD4, 14); Txt(j.who, 24, y + 7, 200, 15, INK, true); Txt(j.online ? "out there" : j.far ? "being taken care of" : $"on it, {(int)(j.limit - j.t)} s left", 24, y + 26, 220, 13, Underworld.RED2); y += 54; }
        Txt("SOMEBODY YOU CAN SEE", 20, y, 260, 12, FAINT, true); y += 18; var v = Underworld.Visible(); Box(12, y, W - 24, 58, Underworld.CARD3, 14);
        if (v) { var pv = v; Txt(v.cop ? "The officer in front of you" : "The person in front of you", 24, y + 9, 200, 15, INK, true); Txt($"${Underworld.Price(v):N0}", 24, y + 30, 100, 14, Underworld.RED2, true); Button("see", "Hire", W - 96, y + 12, 72, 34, Underworld.RED2, () => Do(pv, null, -1), null, INK); } else Para("Point your camera at somebody first.", 24, y + 18, W - 60, 14, DIM); y += 66;
        var known = Underworld.Known(); Txt("SOMEBODY YOU KNOW", 20, y, 260, 12, FAINT, true); y += 18; if (known.Count == 0) { Para("You do not know anybody well enough yet.", 24, y, W - 48, 14, DIM); y += 30; }
        foreach (var q in known) { var qq = q; Box(12, y, W - 24, 52, Underworld.CARD3, 14); Txt(q.name, 24, y + 7, 180, 15, INK, true); Txt((q.friend ? "a friend" : q.relation < 0 ? "no friend of yours" : "you know them") + $"   ${Underworld.Price(q):N0}", 24, y + 27, 200, 13, DIM); Button("k" + q.id, "Hire", W - 96, y + 9, 72, 34, Underworld.RED2, () => Do(null, qq, -1), null, INK); y += 58; }
        Txt("ANOTHER PLAYER", 20, y + 4, 260, 12, FAINT, true); y += 22; int n = 0; if (Online.On && Online.net != null) for (int i = 0; i < Online.bodies.Length; i++) { if (i == Online.MeId || !Online.bodies[i]) continue; int id = i; n++; Box(12, y, W - 24, 52, Underworld.CARD3, 14); Txt(Online.net.NameOf(i), 24, y + 7, 180, 15, INK, true); Txt($"${Underworld.PLAYER:N0}", 24, y + 27, 100, 13, DIM); Button("pl" + i, "Hire", W - 96, y + 9, 72, 34, Underworld.RED2, () => Do(null, null, id), null, INK); y += 58; }
        if (n == 0) { Para("Play online and the other players show up here.", 24, y, W - 48, 14, DIM); y += 30; } contentH = y + 10;
    }
    void Do(Ped p, Person q, int pl) { string r = Underworld.Hire(p, q, pl, out _); Answer("Contracts", r, Underworld.RED2, "cross"); Dirty(); }
}
