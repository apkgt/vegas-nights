using UnityEngine;
using UnityEngine.InputSystem;

// Traffic police: a patrol car that sees you speeding, running a red light, driving the wrong way, on the sidewalk or into somebody pulls you
// over. Stop and an officer comes to the window (E pay, X argue); drive on and you are wanted. Speed cameras, parking tickets, licence points.
public static class TrafficLaw
{
    public enum S { None, Signal, Walk, Talk, Back }
    public static S state; public static int Points, Owed, Stops, Fines, Cams, Parkings; public static bool Suspended; public static string Why = ""; public static int Fine; static int pts;
    static Game G => Game.I; static Player P => Game.I.player; static Car cop, mine, last; static ServiceCrew man; static float t, stopT, runT, outT, cool, look, wrongT, walkT, camT, billT, moreT, parkT, crashT, lastT; static int lastE = -1, bill; static bool argued, ticketed, wasIn; static string billWhy;
    const float MPH = 2.237f; static readonly Color BLUE = new Color(.45f, .65f, 1), RED = new Color(1, .5f, .45f), GREEN = new Color(.5f, 1, .6f);

    public static float Parked => parkT; public static string Seen = "";      // for the test
    public static void Init() { state = S.None; cop = mine = last = null; man = null; Points = Owed = Stops = Fines = Cams = Parkings = 0; Suspended = argued = ticketed = wasIn = false; cool = billT = crashT = parkT = 0; lastE = -1; }
    public static float Limit(REdge e) => (e.cls == 0 ? 65 : e.cls <= 2 ? 45 : e.cls == 3 ? 35 : 25) / MPH;
    public static void Crashed(Car other, float imp) { if (other && imp > 6) crashT = 1.5f; }

    public static void Tick(float dt)
    {
        if (!G || !G.started || G.busy || !P) { if (state != S.None && G && G.busy) Drop(false); return; }
        cool -= dt; camT -= dt; crashT -= dt; Parking(dt); if (bill > 0 && (billT -= dt) <= 0) { Pay(bill, billWhy); bill = 0; }
        if (state != S.None) { Run(dt); return; }
        if ((moreT -= dt) <= 0) { moreT = 5; if (G.wanted == 0 && P.Driving && !Online.On) G.MorePatrols(); }
        if ((look -= dt) > 0) return; float step = .12f - look; look = .12f;
        if (G.wanted > 0 || !P.Driving || G.autoDrive || G.menu || G.paused || Oddities.Blind) { lastE = -1; return; }
        var c = P.car; if (c.tracked || c.police || c.siren || c.dead) { lastE = -1; return; }
        Watch(c, step);
    }
    static float lostT;
    // the street under the wheels: one that runs the way the car goes, big ones first, not the little one beside it
    static int EdgeAt(Vector3 p, Vector3 dir, out float at, out float d)
    {
        for (int k = 0; k < 2; k++)
        {
            int e = World.NearestEdge(p, 18, true, k == 0 ? 3 : 9, out at, out d); if (e < 0) continue; var E = World.edges[e]; if (d > E.halfW + 1 || Mathf.Abs(E.At(at).y - p.y) > 4) continue; float dot = Vector3.Dot(E.dir, dir); if (Mathf.Abs(dot) < .7f) continue;
            if (dot < 0 && E.rev >= 0) { e = E.rev; at = World.edges[e].len - at; } return e;
        }
        at = d = 0; return -1;
    }
    static void Log(string t) { if (G.Testing) Debug.Log("[LAW] " + t); }
    static void Watch(Car c, float dt)
    {
        var p = c.transform.position; var v = c.rb.linearVelocity; v.y = 0; float sp = v.magnitude; var dir = sp > 1 ? v / sp : c.transform.forward; int e = EdgeAt(p, dir, out float at, out float d); string why = null; int fine = 0, po = 0; bool red = false, fast = false; float lim = 0;
        if (e >= 0)
        {
            var E = World.edges[e]; lim = Limit(E); fast = sp > lim * 1.25f + 2; if (fast) { why = $"Speeding: {sp * MPH:0} in a {lim * MPH:0} mph zone"; fine = 100 + (int)((sp - lim) * MPH) * 6; po = sp > lim * 1.7f ? 4 : 2; }
            wrongT = E.rev < 0 && d < E.halfW && sp > 8 && Vector3.Dot(E.dir, dir) < -.75f ? wrongT + dt : 0; if (wrongT > 1.4f) { why = "Driving the wrong way"; fine = 300; po = 4; }
            if (lastE >= 0 && lastE != e)
            {
                var L = World.edges[lastE]; bool passed = L.sig >= 0 && lastT > L.len - 30 && sp > 5 && Vector3.Dot(L.dir, dir) > .5f && (p - L.pb).sqrMagnitude < 26 * 26; red = passed && World.Signal(L) == 2; if (red) { why = "Running a red light"; fine = Mathf.Max(fine, 220); po = 3; }
                // every fourth junction has a camera
                if (passed && camT <= 0 && lastE % 4 == 0 && (red || sp > lim * 1.35f + 3)) { camT = 25; Cams++; Fx.Light(L.pb + Vector3.up * 5, Color.white, 26, 9, .12f); Sfx.Play(Sfx.Click, .7f, 1.4f); bill = red ? 180 : 90 + (int)((sp - lim) * MPH) * 3; billT = 6; billWhy = red ? "RED LIGHT CAMERA" : $"SPEED CAMERA {sp * MPH:0} MPH"; }
            }
            lastE = e; lastT = at; lostT = 0;
        }
        else { wrongT = 0; if ((lostT += dt) > 2) lastE = -1; }
        walkT = sp > 7 && !World.OnRoad(p.x, p.z) && World.SnapToWalk(p, 2.5f, out _, out _) ? walkT + dt : 0; if (walkT > .7f) { why = "Driving on the sidewalk"; fine = 350; po = 4; }
        if (crashT > 0) { why = "Reckless driving: you hit a car"; fine = 250; po = 3; crashT = 0; }
        Seen = $"edge {e}, {sp:0} m/s, limit {lim:0}, {why}, cool {cool:0}"; if (cool > 0) return; Car by = null; float far = why == null ? 22 : fast ? 62 : 48, bd = far;
        if (why == null && !(Suspended && sp > 3)) return;
        foreach (var o in Car.all) if (Patrol(o, c)) { float m = Vector3.Distance(o.transform.position, p); if (m < bd && !Physics.Linecast(o.transform.position + Vector3.up * 1.5f, p + Vector3.up * 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore)) { bd = m; by = o; } }
        if (!by) return; if (Suspended) { why = why == null ? "Driving with a suspended licence" : why + ", licence suspended"; fine += 500; } Begin(by, why, fine, po);
    }
    public static bool Patrol(Car o, Car my) => o && o != my && (o.police || o.type == CarType.Police) && !o.dead && o.driver && !o.driverDead && o.ai && o.ai.mode == CarAI.Mode.Traffic && !o.Military && !(o.net && o.net.remote);
    public static void Begin(Car c, string why, int fine, int po)
    {
        cop = c; mine = P.car; Why = why; Fine = fine; pts = po; t = stopT = runT = outT = 0; argued = false; state = S.Signal; Stops++; Log("begin " + why); c.SetSiren(true); c.ai.mode = CarAI.Mode.Police; c.ai.standoff = 13; c.ai.cruise = 40; c.ai.parked = false; G.hud.Big("PULL OVER", BLUE, 2.6f); G.hud.Toast(why, RED);
    }
    static void Run(float dt)
    {
        t += dt; if (!cop || cop.dead || !cop.ai || G.wanted > 0) { Drop(G.wanted > 0 && cop && !cop.dead && cop.ai); return; }
        G.Seen(); if (state == S.Back) { Back(); return; }
        float sp = mine ? mine.rb.linearVelocity.magnitude : 0, d = Vector3.Distance(cop.transform.position, P.transform.position); if (!mine || mine.dead) { Over(); return; }
        outT = P.InCar ? 0 : outT + dt; if (outT > 1 && outT - dt <= 1) G.hud.Toast("GET BACK IN THE CAR", RED); if (outT > 9) { Flee("RESISTING AN OFFICER"); return; }
        if (state == S.Signal)
        {
            G.hud.Prompt("Pull over and stop"); stopT = sp < 1.2f ? stopT + dt : 0; if (t > 9 && sp > 6) runT += dt; if (runT > 7 || d > 220 && t > 12 && sp > 6) { Flee("FAILED TO STOP FOR POLICE"); return; }
            // it cannot get to you (wrong side, traffic): it comes up behind you once nobody is looking
            if (stopT > 4 && d > 26 && (d > 75 || !G.Looks(cop.transform.position))) { int e = EdgeAt(P.transform.position, mine.transform.forward, out float at0, out _); if (e >= 0 && at0 > 18) { CarAI.Place(cop, e, 0, at0 - 15); cop.ai.parked = true; Log("brought up behind"); } }
            if (stopT > 1 && (d < 17 || stopT > 10)) cop.ai.parked = true; if (stopT <= 0) cop.ai.parked = false;
            if (stopT > 1.2f && cop.ai.parked && (cop.rb.linearVelocity.magnitude < .8f || stopT > 13))
            {
                if (d > 45) { if (stopT > 25) Over(); return; }
                man = ServiceCrew.Make(cop.transform.TransformPoint(new Vector3(-cop.halfWidth - .7f, 0, .2f)), cop.transform.eulerAngles.y, Outfit.Cop()); Sfx.At(Sfx.DoorOpen, cop.transform.position, .8f, 1, 40); state = S.Walk; t = 0; Log("officer gets out");
            }
            return;
        }
        if (sp > 3) { Flee("FLED A TRAFFIC STOP"); return; } if (!man || !man.ped || man.ped.Dead) { Flee("OFFICER DOWN"); return; }
        var at = mine.transform.TransformPoint(new Vector3(-mine.halfWidth - .7f, 0, .25f)); at.y = mine.transform.position.y;
        if (state == S.Walk) { G.hud.Prompt("Wait for the officer"); man.Go(at, 1.7f, .45f); if (man.There || (man.transform.position - at).magnitude < 1.4f || t > 16) { man.Halt(P.transform.position); state = S.Talk; t = 0; Log("at the window"); G.hud.Toast($"\"{Why}.\"", BLUE); } return; }
        // at the window
        man.Halt(P.transform.position + Vector3.up); if (Owed >= 2000) { G.hud.Toast("\"You have unpaid tickets. You're under arrest.\"", RED); if (t > 3) { Owed = 0; Drop(false); G.ArrestNow(); } return; }
        G.hud.Prompt($"{Why}     <b>E</b> pay ${Fine:N0}" + (argued ? "" : "     <b>X</b> argue")); var k = Keyboard.current; if (k == null || t < .4f || Phone.Takes(Key.E)) return;
        if (k.eKey.wasPressedThisFrame) { Pay(Fine, "TICKET"); Fines++; AddPoints(); Over(); }
        else if (k.xKey.wasPressedThisFrame && !argued) { argued = true; if (Random.value < .35f) { G.hud.Toast("\"Just a warning this time. Slow down.\"", GREEN); Over(); } else { Fine = Fine * 3 / 2; G.hud.Toast("\"Arguing just made it worse.\"", RED); } }
    }
    static void Pay(int n, string what) { if (G.money >= n) { G.money -= n; G.hud.Toast($"{what}  -${n:N0}", RED); } else { Owed += n; G.hud.Toast($"{what}  ${n:N0} UNPAID, YOU OWE ${Owed:N0}", RED); } Sfx.Play(Sfx.Click, .6f, .9f); }
    static void AddPoints() { if (Suspended) { Suspended = false; Points = 4; G.hud.Toast("LICENCE GIVEN BACK", GREEN); return; } Points += pts; if (Points >= 12) { Suspended = true; G.hud.Big("LICENCE SUSPENDED", RED, 3); } }
    // it is over: the officer walks back and the patrol drives on
    static void Over() { Log($"over {state} t {t:0} d {Vector3.Distance(cop.transform.position, P.transform.position):0} stop {stopT:0}"); state = S.Back; t = 0; cool = 40; G.hud.Prompt(null); }
    static void Back()
    {
        if (man) { var at = cop.transform.TransformPoint(new Vector3(-cop.halfWidth - .6f, 0, .2f)); man.Go(at, 1.7f, .5f); if (!man.There && (man.transform.position - at).magnitude > 1.2f && t < 12) return; Sfx.At(Sfx.DoorClose, cop.transform.position, .8f, 1, 40); Object.Destroy(man.gameObject); man = null; }
        cop.SetSiren(false); cop.ai.parked = false; cop.ai.standoff = 7; cop.ai.mode = CarAI.Mode.Traffic; cop.ai.cruise = 13; state = S.None; cop = mine = null;
    }
    static void Flee(string why) { Log($"flee {why} {state} t {t:0} stop {stopT:0} run {runT:0} out {outT:0}"); G.hud.Prompt(null); Officer(); var c = cop; state = S.None; cool = 30; cop = mine = null; G.AddWanted(1, why); if (c && !c.dead && c.ai) G.PatrolJoin(c); }
    static void Drop(bool chase) { if (state == S.None) return; Log($"drop {state} wanted {G.wanted} cop {(bool)cop} busy {G.busy}"); G.hud.Prompt(null); if (G.wanted > 0) Officer(); else if (man) { Object.Destroy(man.gameObject); man = null; } var c = cop; state = S.None; cool = 20; cop = mine = null; if (!c || c.dead || !c.ai) return; if (chase) G.PatrolJoin(c); else { c.SetSiren(false); c.ai.parked = false; c.ai.mode = CarAI.Mode.Traffic; c.ai.cruise = 13; } }
    // the officer outside becomes one of those who are after you
    static void Officer() { if (!man) return; var p = man.ped; Object.Destroy(man); man = null; if (!p || p.Dead) return; p.enabled = true; p.st = Ped.State.Cop; if (p.armed) p.armed.Equip(p.gun); G.cops.Add(p); }
    static void Parking(float dt)
    {
        if (P.Driving) { last = P.car; wasIn = true; parkT = 0; ticketed = false; return; } if (!wasIn || !last || ticketed || last.dead || last.tracked || state != S.None) return;
        var p = last.transform.position; if ((p - P.transform.position).sqrMagnitude < 18 * 18) return; parkT += dt; if (parkT < 75) return; ticketed = true; if (EdgeAt(p, last.transform.forward, out _, out _) >= 0) { Parkings++; Pay(65, "PARKING TICKET"); }
    }
}
public partial class Game
{
    public bool Testing => autotest; public bool Looks(Vector3 p) => InView(p);
    public void PatrolJoin(Car c) { c.ai.parked = false; c.ai.mode = CarAI.Mode.Police; c.ai.cruise = 40; c.ai.standoff = 8; c.crew = 2; c.SetSiren(true); if (!police.Contains(c)) police.Add(c); }
    public void MorePatrols() { int n = 0; foreach (var c in Car.all) if (TrafficLaw.Patrol(c, null) && D2(c.transform.position, PlayerPos) < 300) n++; if (n >= 2) return; int e = HiddenEdge(PlayerPos, 110, 280); if (e >= 0) SpawnTrafficAt(e, CarType.Police); }
    public void ArrestNow() { if (!busy) Busted(); }
}
