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
    public class Job { public string who; public Ped target; public readonly List<Ped> killers = new List<Ped>(); public int count = 1, sent; public Person person; public int price, paid; public float t, limit = 180; public bool done, far, online; }
    public static readonly List<Job> jobs = new List<Job>(); public static int Done, Failed; public const int WAVE = 30; // most out at once; the rest follow as these fall
    static long incoming; static readonly List<Ped> goons = new List<Ped>(); static string payer; public static long Incoming => incoming;
    public static int Price(Ped p) => p ? p.cop ? 2500 : 800 : 0; public static int Price(Person q) => 1200 + Mathf.Max(0, q.relation) * 15 + (q.friend ? 600 : 0); public const int PLAYER = 3000;
    public static Ped Visible() { Ped best = null; float bd = 70; var cam = G.cam.transform; foreach (var p in Ped.all) { if (!p || p.Dead || p.Down || p.Essential || p.Alien || p.st == Ped.State.Ride || HumanShield.Is(p)) continue; var d = p.transform.position - cam.position; float m = d.magnitude; if (m > bd || Vector3.Angle(cam.forward, d) > 28) continue; bd = m; best = p; } return best; }
    public static List<Person> Known() => Npcs.people.FindAll(q => q.known && !q.dead && !q.story && !q.essential && q.named);
    public static string Hire(Ped p, Person q, int player, out Job job) => Hire(p, q, player, 1, out job);
    // as many as you pay for: there is no limit, on hitmen or on contracts
    public static string Hire(Ped p, Person q, int player, int n, out Job job)
    {
        job = null; n = Mathf.Max(1, n); long total = (long)(player >= 0 ? PLAYER : q != null ? Price(q) : Price(p)) * n; if (total > int.MaxValue) return "That is more money than there is in this city."; int price = (int)total; if (G.money < Promo.Cash(price)) return $"{n:N0} cost ${price:N0}. Half up front is not how this works.";
        if (player >= 0) { if (!Online.On || Online.net == null) return "They are not around."; int paid0 = Promo.Cash(price); G.money -= paid0; Online.net.SendChat(HIT + player + ":" + Online.net.NameOf(Online.MeId).Replace(":", " ") + ":" + n); job = new Job { who = Online.net.NameOf(player), price = price, online = true, limit = 150, count = n, paid = paid0 }; jobs.Add(job); Note(price, job.who); return "The contract is out."; }
        if (q != null && q.Alive && q.ped) p = q.ped; if (q == null && (!p || p.Dead)) return "Lost sight of them.";
        int paid = Promo.Cash(price); G.money -= paid; job = new Job { who = q != null ? q.name : "the stranger", target = p, person = q, price = price, paid = paid, far = !p, count = n }; if (p) Top(job, WAVE); jobs.Add(job); Note(price, job.who); return job.far ? "Leave it with us. You will hear." : n == 1 ? "Someone is on the way." : n <= WAVE ? n + " of them are on the way." : $"{n:N0} of them. {WAVE} go in first, the rest follow.";
    }
    static void Top(Job j, int most) { int w = Mathf.Min(j.count, WAVE); while (most-- > 0 && j.killers.Count < WAVE && j.sent < j.count && j.target && !j.target.Dead) { j.killers.Add(Send(j.target, j.sent % w, w)); j.sent++; } }
    static void Note(int price, string who) { if (price > 0) PhoneWallet.Note("Contract: " + who, -Promo.Cash(price)); Sfx.Play(Sfx.Cash, .5f, .7f); }
    // the one who does it: comes from behind, armed, leaves when it is done
    static Ped Send(Ped target, int i, int n)
    {
        float a = i * 6.2832f / Mathf.Max(1, n) + Random.Range(-.3f, .3f), d = 24 + i % 4 * 5; var at = target.transform.position + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * d; if (n == 1) at = target.transform.position - target.transform.forward * 26 + Vector3.right * 6; if (World.SnapToWalk(at, 60, out int w, out float s)) at = World.walks[w].Eval(s, out _); var q = Npcs.Roll(false); var k = Ped.SpawnPerson(q, at, 0); k.foe = false; k.hp = 160; k.Arm(Random.value < .5f ? Gun.Pistol : Gun.Smg); k.mind.Fight(target, false); return k;
    }
    // a contract on you, from another player
    public static bool Net(int from, string text)
    {
        if (!text.StartsWith(HIT)) return false; var p = text.Substring(HIT.Length).Split(':'); if (p.Length < 2 || !int.TryParse(p[0], out int target) || target != Online.MeId) return true;
        long n = p.Length > 2 && long.TryParse(p[2], out long c) ? System.Math.Max(1, c) : 1; payer = p[1]; bool first = incoming == 0; incoming += n; Goons(n == 1 ? 1 : WAVE, first && n == 1); G.hud.Big(n == 1 ? "A HITMAN IS AFTER YOU" : $"{n:N0} HITMEN ARE AFTER YOU", RED2, 3); G.hud.Toast("Paid for by " + p[1], RED2); return true;
    }
    // the ones paid to come for you: never more than WAVE at once, the next one arrives when one goes down
    static void Goons(int most, bool behind)
    {
        goons.RemoveAll(k => !k || k.Dead); for (int i = 0; i < most && incoming > 0 && goons.Count < WAVE; i++) { float a = Random.value * 6.2832f; var pos = G.PlayerPos + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (28 + i % 4 * 4); if (behind) pos = G.PlayerPos - G.player.transform.forward * 28; goons.Add(Modules.Goon(pos, Random.value < .5f ? Gun.Smg : Gun.Pistol, 170)); incoming--; }
    }
    static float goonT; public static void CallOff() { incoming = 0; goons.Clear(); }
    public static void Tick(float dt)
    {
        if (incoming > 0 || goons.Count > 0) { if (G.player.IsDown && G.health <= 0) { incoming = 0; goons.Clear(); } else if ((goonT -= dt) <= 0) { goonT = .7f; Goons(2, false); if (incoming == 0 && goons.Count == 0) G.hud.Toast("Nobody else is coming. The contract from " + payer + " ran out.", RED2); } }
        for (int i = jobs.Count - 1; i >= 0; i--)
        {
            var j = jobs[i]; j.t += dt; bool dead = j.target ? j.target.Dead : false;
            if (j.online) { if (j.t > 40) { Tell("The contract on " + j.who + " is running. Pay was taken."); jobs.RemoveAt(i); Done++; } continue; }
            if (j.far) { if (j.t > 75) { if (j.person != null) { j.person.dead = true; if (j.person.Alive && j.person.ped) j.person.ped.KillNow(); } Tell(j.who + ": it is done."); Done++; jobs.RemoveAt(i); } continue; }
            if (dead) { int spare = j.count - j.sent, back = (int)((long)j.paid * spare / j.count); G.money += back; Tell(j.who + ": it is done." + (back > 0 ? $" {spare:N0} were not needed: ${back:N0} back." : "")); Done++; Leave(j); jobs.RemoveAt(i); if (Random.value < .15f) G.AddWanted(1, "CONTRACT KILLING"); continue; }
            j.killers.RemoveAll(k => !k || k.Dead); Top(j, 2); if (j.killers.Count == 0 && j.sent >= j.count || j.t > j.limit || !j.target) { int back = j.paid / 2 + (int)((long)j.paid * (j.count - j.sent) / j.count / 2); G.money += back; Tell($"It went wrong. ${back:N0} back."); Failed++; Leave(j); jobs.RemoveAt(i); continue; }
            foreach (var k in j.killers) if (k.mind != null && k.mind.job != global::Job.Fight) k.mind.Fight(j.target, false);
        }
        Race(dt);
    }
    static void Leave(Job j) { foreach (var k in j.killers) if (k && !k.Dead && k.mind != null) { k.mind.from = k.transform.position; k.mind.Set(global::Job.Leave); } }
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
    public override Color Back => Underworld.DARKR; public override Color Accent => Underworld.RED2; static Game G => Game.I; float d; static int many = 1; public override void Tick(float dt) { if ((d += dt) > 1) { d = 0; Dirty(); } }
    public override void Draw()
    {
        Fixed(true); Ico("back", 24, 70, 17, DIM); Txt("Contracts", 40, 56, 190, 22, INK, true); Right("$" + G.money.ToString("N0"), W - 16, 60, 110, 16, GREEN, true); Fixed(false); float y = 2;
        Box(12, y, W - 24, 56, Underworld.CARD4, 14); Txt("HITMEN PER JOB", 24, y + 8, 160, 12, FAINT, true); Txt(many.ToString(), 24, y + 24, 80, 22, INK, true); float bx = W - 214; foreach (var (l, dv) in new[] { ("-", -1), ("+1", 1), ("+5", 5), ("+25", 25) }) { int dd = dv; Button("n" + l, l, bx, y + 11, 44, 34, Underworld.CARD3, () => { many = Mathf.Max(1, many + dd); Phone.Tap(); Dirty(); }, null, INK); bx += 49; } y += 62; Button("ntype", "Type a number", 12, y, W - 24, 40, Underworld.CARD3, () => Phone.Push(new TypePage("How many hitmen?", many.ToString(), 5, s => { if (int.TryParse(new string(System.Array.FindAll(s.ToCharArray(), char.IsDigit)), out int n) && n > 0) many = n; })), null, DIM); y += 48;
        foreach (var j in Underworld.jobs) { Box(12, y, W - 24, 48, Underworld.CARD4, 14); Txt((j.count > 1 ? j.count + " on " : "") + j.who, 24, y + 7, 200, 15, INK, true); Txt(j.online ? "out there" : j.far ? "being taken care of" : $"on it, {(int)(j.limit - j.t)} s left", 24, y + 26, 220, 13, Underworld.RED2); y += 54; }
        Txt("SOMEBODY YOU CAN SEE", 20, y, 260, 12, FAINT, true); y += 18; var v = Underworld.Visible(); Box(12, y, W - 24, 58, Underworld.CARD3, 14);
        if (v) { var pv = v; Txt(v.cop ? "The officer in front of you" : "The person in front of you", 24, y + 9, 200, 15, INK, true); Txt($"${Underworld.Price(v) * many:N0}", 24, y + 30, 100, 14, Underworld.RED2, true); Button("see", "Hire", W - 96, y + 12, 72, 34, Underworld.RED2, () => Do(pv, null, -1), null, INK); } else Para("Point your camera at somebody first.", 24, y + 18, W - 60, 14, DIM); y += 66;
        var known = Underworld.Known(); Txt("SOMEBODY YOU KNOW", 20, y, 260, 12, FAINT, true); y += 18; if (known.Count == 0) { Para("You do not know anybody well enough yet.", 24, y, W - 48, 14, DIM); y += 30; }
        foreach (var q in known) { var qq = q; Box(12, y, W - 24, 52, Underworld.CARD3, 14); Txt(q.name, 24, y + 7, 180, 15, INK, true); Txt((q.friend ? "a friend" : q.relation < 0 ? "no friend of yours" : "you know them") + $"   ${Underworld.Price(q) * many:N0}", 24, y + 27, 200, 13, DIM); Button("k" + q.id, "Hire", W - 96, y + 9, 72, 34, Underworld.RED2, () => Do(null, qq, -1), null, INK); y += 58; }
        Txt("ANOTHER PLAYER", 20, y + 4, 260, 12, FAINT, true); y += 22; int n = 0; if (Online.On && Online.net != null) for (int i = 0; i < Online.bodies.Length; i++) { if (i == Online.MeId || !Online.bodies[i]) continue; int id = i; n++; Box(12, y, W - 24, 52, Underworld.CARD3, 14); Txt(Online.net.NameOf(i), 24, y + 7, 180, 15, INK, true); Txt($"${Underworld.PLAYER * many:N0}", 24, y + 27, 100, 13, DIM); Button("pl" + i, "Hire", W - 96, y + 9, 72, 34, Underworld.RED2, () => Do(null, null, id), null, INK); y += 58; }
        if (n == 0) { Para("Play online and the other players show up here.", 24, y, W - 48, 14, DIM); y += 30; } contentH = y + 10;
    }
    void Do(Ped p, Person q, int pl) { string r = Underworld.Hire(p, q, pl, many, out _); Answer("Contracts", r, Underworld.RED2, "cross"); Dirty(); }
}
