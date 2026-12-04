using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// A cab: comes to the player, waits a minute, takes him wherever he wants through real traffic with the meter running, and wants to be paid.
public class TaxiUnit : ServiceUnit
{
    public enum S { Coming, Waiting, Choosing, Riding, Stopping, Owing, Angry }
    public S s; public float fare, wait = 60, owe, fade; public Vector3 dest; public string destName = ""; public bool hurry, roam, hired, fled, kicked; public int paid, trips; float lineT, oweT, quietT, forceT, healthMark, markT, shortT, askT; int line, fading, tries, talks; bool honked, chosen, asked; ServiceCrew fist; Action atBlack; List<int> order;
    public override Color Dot => new Color(1f, .82f, .15f); protected override Outfit Dress() => Outfit.Random(); protected override string Word => "CAB"; public bool Riding => s == S.Choosing || s == S.Riding || s == S.Stopping; bool Inside => G.player.car == car && G.player.Passenger; const string WHO = "Driver", CO = "Rattlesnake Cabs"; static Contact C => Contacts.Get("taxi");
    public override string Status => s == S.Coming ? ai && ai.Going ? Services.Span(ai.Eta) + " away" : "On the way" : s == S.Waiting ? $"Outside, waits {Mathf.CeilToInt(wait)} s" : Riding ? "You are in it" : s == S.Owing ? "Wants to be paid" : s == S.Angry ? "Furious" : null;
    static readonly string[] CHAT = { "Been driving this road nineteen years. Still don't know where it ends.", "You here to win or here to forget?", "My last fare paid me in casino chips. From a casino that closed.", "See that tower? My cousin lost his boat in there. He lives in the desert.", "Don't put your feet on that. I sleep there.", "Hot out. Every day I say it, every day I'm right.", "You look like somebody who tips.", "I had a guy in here last night, whole wedding in the back. Groom was crying. Happy crying, I think.",
        "They're always digging up this street. I think they lost something.", "I don't gamble. I drive in this traffic, that's enough.", "You ever see the lights from the mountain? Looks like somebody dropped a jewellery store.", "I used to be a magician. Then I disappeared from my own show.", "Traffic's not bad tonight. By which I mean it's terrible.", "Lady left a parrot in here once. It knew my name. I never told it my name.", "I know a shortcut. It's longer, but nobody else is on it.", "You want the air on? It's broken, I just like asking.", "Every cab in this town is yellow and not one of them is clean.", "I could have been a dealer. Cards, I mean." };

    public override void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; hp0 = healthMark = c.health; hadDriver = true; s = S.Coming; lineT = 6; if (!ai.Goto(to, false, Pickup)) { if (!hired) Remove(); done = true; } }
    void Pickup(CarAI a)
    {
        if (done || leaving || s != S.Coming) return;
        // stopped short in a bad place: he looks for a better one
        if (!ai.AtKerb && tries < 2 && D2(G.PlayerPos, At) > 9 && ai.Quote(spot, out float secs, out _) && secs < 70) { tries++; if (ai.Goto(spot, false, Pickup)) return; }
        float d = D2(G.PlayerPos, At); bool street = d > 27; s = S.Waiting; phase = 1; wait = 60 + Mathf.Clamp(d - 20, 0, 60) * .6f; goT = 0; Honk(); Bus.Emit("taxi.arrived", car); Notify.Push(CO, street ? $"Your cab is here, {Mathf.RoundToInt(d / 5) * 5} metres down the street." : "Your cab is here.", Dot); if (street) G.hud.Say(WHO, "I'm just down the street. Couldn't stop any closer."); else G.hud.Say(WHO, "Somebody call a cab?");
    }
    void Honk() { Sfx.At(Sfx.Honk, At + Vector3.up, 1, 1.05f, 130); Sfx.At(Sfx.Honk, At + Vector3.up, .9f, 1.05f, 130, .45f); }
    public void Cancel(string line) { if (leaving || done || Riding) return; if (line != null) G.hud.Say(CO, line); Leave(); }
    void Leave() { if (leaving || done) return; if (Inside) LetOut(); leaving = true; goT = 0; fading = 0; fade = 0; if (!car || car.dead || !ai) { done = true; return; } if (!car.driver && !car.driverDead) car.SetDriver(HumanBody.Create(false, Outfit.Random(), At, 0)); ai.Cruise(); if (hired) done = true; }
    // out on the kerb side, next to the back door
    void LetOut()
    {
        if (!Inside) return; var pl = G.player; var p = Services.DoorSpot(car, 3); if (car.rb.linearVelocity.magnitude < 1.5f && !car.burning && Vector3.Dot(p - At, car.transform.right) > 0) { pl.ExitCar(); return; } float yaw = car.transform.eulerAngles.y + 90; pl.EndRide(); pl.Teleport(p + Vector3.up * .04f, yaw);
    }
    static bool GettingIn { get { var b = Boarding.Of(G.player.body); return b && b.Entering; } }

    protected override void Run(float dt)
    {
        if (lineT > 0) lineT -= dt; markT -= dt; float lost = healthMark - car.health; if (lost > (Riding ? 15 : 7) && !fled) { healthMark = car.health; if (Frighten()) return; } else if (car.health > healthMark || markT <= 0) { healthMark = car.health; markT = 8; }
        if (car.driverDead) { if (Inside && car.rb.linearVelocity.magnitude < 2.5f) LetOut(); if (!Inside) done = true; return; } if (Riding && !Inside && s != S.Stopping) { if (G.player.car == null || G.player.car != car) { Stepped(); return; } }
        switch (s)
        {
            case S.Coming: Come(dt); break; case S.Waiting: Wait(dt); break; case S.Choosing: Choose(dt); break; case S.Riding: Ride(dt); break; case S.Stopping: Stop(dt); break; case S.Owing: Owe(dt); break; case S.Angry: Angry(dt); break;
        }
    }
    void Come(float dt)
    {
        retT -= dt; float far = D2(G.PlayerPos, spot); if (G.wanted >= 2) { Contacts.Receive(C, "Our driver saw the sirens and turned round. Nothing personal."); Leave(); return; } if (D2(G.PlayerPos, At) > 650 || far > 420) { Contacts.Receive(C, "You are not where you said you are. Call again when you stand still."); Leave(); return; }
        bool close = ai.Going && ai.RouteLeft < 32 && D2(ai.KerbPoint, G.PlayerPos) < 62; if (retT <= 0 && far > 26 && !close && !(G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 8)) { retT = 2.5f; var old = spot; spot = G.PlayerPos; if (!ai.Goto(spot, false, Pickup)) spot = old; }
        // held up for good: a shortcut while nobody is looking
        if ((t > 100 || ai.Jam > 22) && jumped < 3 && Unseen) { jumped++; if (D2(ai.KerbPoint, G.PlayerPos) > 22 && !G.ServiceInView(ai.KerbPoint)) ai.JumpToGoal(); else ai.Hop(40, false); } if (t > 210) { Contacts.Receive(C, "Our driver cannot get through to you. Sorry about that."); Leave(); }
    }
    void Wait(float dt)
    {
        float d = D2(G.PlayerPos, At); wait -= dt * (d > 110 ? 3 : 1); if (wait < 26 && !honked) { honked = true; Honk(); if (d < 60) G.hud.Say(WHO, "Meter's itching, friend. You coming?"); } if (G.wanted >= 2) { Contacts.Receive(C, "Police all over the place. Our driver left."); Leave(); return; } if (wait <= 0) { Contacts.Receive(C, "Our driver waited a minute. Nobody came. He is gone."); Leave(); }
    }
    // close enough to open the door
    public bool CanBoard { get { var p = G.player; if (s != S.Waiting || !p || p.InCar || p.IsDown || G.busy || car.rb.linearVelocity.magnitude > .8f) return false; var q = p.transform.position + Vector3.up; return Vector3.Distance(car.box.ClosestPoint(q), q) < 2.3f && Shops.Nearby(p.transform.position, false) == null; } }
    public bool Board()
    {
        if (!CanBoard) return false; if (G.money < 5) { G.hud.Say(WHO, "Let me see some money first. ...That's what I thought."); Contacts.Receive(C, "No money, no ride."); Leave(); return false; } G.player.RideIn(car, true); if (!Inside) return false; s = S.Choosing; phase = 2; fare = 4; chosen = false; askT = 0; healthMark = car.health; lineT = 14; asked = false; tries = 0; if (Gps.target.HasValue) Start(); return true;
    }
    void Start() { asked = true; if (Gps.target.HasValue) { Take(Gps.target.Value, "your waypoint"); return; } Menu("Where to?"); }
    static StoreSpot Closest(StoreKind k, Vector3 p) { StoreSpot b = null; float bd = 1e9f; foreach (var x in World.stores) if (x.kind == k) { float d = D2(x.pos, p); if (d < bd && d > 60) { bd = d; b = x; } } return b; }
    void Menu(string ask)
    {
        var l = new List<(string, Action)>(); if (Gps.target.HasValue && D2(Gps.target.Value, dest) > 12) l.Add(("To my waypoint", () => Take(Gps.target.Value, "your waypoint"))); var cs = Closest(StoreKind.Casino, At); var gs = Closest(StoreKind.Guns, At); if (cs != null) l.Add(($"{cs.name} casino", () => Take(cs.pos, cs.name))); if (gs != null) l.Add((gs.name, () => Take(gs.pos, gs.name))); if (l.Count < 3) l.Add(("The hospital", () => Take(World.hospital, "the hospital"))); if (l.Count < 4) l.Add(("Just drive around", Roam)); chosen = false; G.hud.Talk(WHO, ask, l, () => { if (!chosen && s == S.Choosing && askT < 0) askT = 0; });
    }
    public bool Take(Vector3 p, string name)
    {
        if (!Inside) return false; chosen = true; roam = false; if (!ai.Goto(p, hurry, Dest)) { G.hud.Say(WHO, "No road goes there. Pick something else."); if (s == S.Riding) return false; s = S.Choosing; askT = 3; return false; } dest = p; destName = name; s = S.Riding;
        G.hud.Say(WHO, trips++ == 0 ? name == "the hospital" ? "Hospital, sure. Try not to bleed on the seat." : $"{Upper(name)}. You got it." : $"Changing our mind, are we? {Upper(name)}, fine."); return true;
    }
    static string Upper(string x) => string.IsNullOrEmpty(x) ? x : char.ToUpper(x[0]) + x.Substring(1);
    public void Roam()
    {
        if (!Inside) return; chosen = true; bool first = !roam; roam = true; destName = "nowhere in particular"; for (int i = 0; i < 8; i++) { int e = World.RandomEdgeNear(At, 350, 900); if (e < 0 || World.edges[e].cls == 0 || World.edges[e].cls == 5) continue; var p = World.edges[e].At(World.edges[e].len * .5f); if (ai.Goto(p, hurry, x => Roam())) { dest = p; s = S.Riding; if (first) G.hud.Say(WHO, "Scenic route. My favourite. Costs the same as the ugly one."); return; } }
        s = S.Choosing; askT = 3;
    }
    void Choose(float dt) { if (G.hud.Talking) return; if (!asked) { if (!GettingIn) Start(); return; } if (askT >= 0) { askT += dt; if (askT > 9) { askT = -1; Menu("I can't drive to nowhere. Where to?"); wait -= 10; if (wait < -30) { G.hud.Say(WHO, "Come on. Out."); LetOut(); Leave(); } } } else askT = 0; }
    // E on the way
    public void Talk()
    {
        if (!Inside || G.hud.Talking || s != S.Riding && s != S.Choosing) return; if (s == S.Choosing) { Menu("Where to?"); return; } var l = new List<(string, Action)>(); if (Gps.target.HasValue && (roam || D2(Gps.target.Value, dest) > 12)) l.Add(("Take me to my waypoint instead", () => Take(Gps.target.Value, "your waypoint"))); l.Add(("Somewhere else", () => Menu("Where to, then?"))); if (!hurry) l.Add(("Step on it! (+$20)", Hurry)); l.Add(("Let me out here", PullUp)); if (l.Count < 4) l.Add(("Nothing, keep going", null)); G.hud.Talk(WHO, "Yeah?", l);
    }
    public void Hurry() { if (hurry || s != S.Riding) return; hurry = true; fare += 20; ai.Hurry(true); G.hud.Say(WHO, "For twenty? Hold on to something."); }
    public void PullUp() { if (s != S.Riding) return; s = S.Stopping; forceT = 0; ai.PullOver(Dest); G.hud.Say(WHO, "Here? You're the boss."); }
    void Ride(float dt)
    {
        float v = Mathf.Abs(car.Speed); fare += v * dt / 60f + (v < 1 ? dt / 15f : 0); if (G.wanted >= 2) { G.hud.Say(WHO, "Are those sirens for you? Nope. Out you go."); kicked = true; s = S.Stopping; forceT = 0; ai.PullOver(Dest); return; } if (fading != 0) return; if (roam && ai.Going && ai.RouteLeft < 70) { Roam(); return; }
        if (lineT <= 0 && !G.hud.Speaking && !G.hud.Talking && talks < 1 && line >= 1 && Random.value < .5f) { talks++; lineT = Random.Range(45f, 70f); RideTalk.RunTaxi(WHO, RideTalk.Pick(true), 0, () => s == S.Riding && Inside); }
        if (lineT <= 0 && !G.hud.Speaking && !G.hud.Talking) { if (order == null || line >= order.Count) { order = new List<int>(); for (int i = 0; i < CHAT.Length; i++) order.Insert(Random.Range(0, order.Count + 1), i); line = 0; } lineT = Random.Range(17f, 30f); G.hud.Say(WHO, ai.AtRed && Random.value < .4f ? "Longest light in the state, this one." : hurry && Random.value < .4f ? "Don't look at the mirror. I don't." : CHAT[order[line++]]); }
        // stuck for good: black out and be round the next corner
        shortT = ai.Jam > 26 ? shortT + dt : 0; if (shortT > 2) { shortT = 0; G.hud.Say(WHO, "This isn't moving. I know a way round."); Black(() => { if (!ai.Hop(45, true)) ai.JumpToGoal(); }); } if (!ai.Going && !ai.arrived && !ai.parked) { if (!roam) ai.Goto(dest, hurry, Dest); else Roam(); }
    }
    // the ride is skipped: the clock and the meter go on
    public bool CanSkip => s == S.Riding && !roam && Inside && fading == 0 && ai.Going && ai.RouteLeft > 25;
    public void Skip() { if (!CanSkip) return; Black(() => { float left = ai.RouteLeft, sec = ai.Eta * 1.2f + 4; fare += left / 60f + sec * .08f; G.timeOfDay = Mathf.Repeat(G.timeOfDay + sec / 60f, 24); ai.JumpToGoal(); }); }
    void Black(Action a) { if (fading != 0) return; fading = 1; fade = 0; atBlack = a; }
    void Fading(float dt) { if (fading > 0) { fade = Mathf.MoveTowards(fade, 1, dt / .45f); if (fade >= 1) { fading = -1; var a = atBlack; atBlack = null; a?.Invoke(); } } else if (fading < 0) { fade = Mathf.MoveTowards(fade, 0, dt / .7f); if (fade <= 0) fading = 0; } }
    public void FadeTick(float dt) { if (s != S.Riding && fading > 0) fading = -1; Fading(dt); }
    // arrived (or pulled over)
    void Dest(CarAI a)
    {
        if (done || leaving) return; if (!Inside) { if (s != S.Owing && s != S.Angry) Stepped(); return; } if (s == S.Riding && !roam && !ai.AtKerb && tries < 1 && fading == 0 && ai.Quote(dest, out float secs, out _) && secs < 60) { tries++; if (ai.Goto(dest, hurry, Dest)) return; } s = S.Stopping; int f = Mathf.Max(1, Mathf.RoundToInt(fare)); if (kicked) f = Mathf.Min(f, G.money);
        if (G.money >= f) { G.money -= f; paid += f; G.hud.Toast($"FARE  -${f}", new Color(1, .85f, .45f)); Sfx.Play(Sfx.Cash, .8f); if (!kicked) G.hud.Say(WHO, $"That's ${f}. " + new[] { "Watch the door.", "Have a good one.", "Don't lose it all at once.", "Call me when you win." }[Random.Range(0, 4)]); }
        else { int have = G.money; G.money = 0; paid += have; G.hud.Say(WHO, $"${have}? That's all you've got? I'm calling the cops."); G.AddHeat(Mathf.Max(0, 10.5f - G.heat), "FARE DODGER"); }
        LetOut(); Bus.Emit("taxi.done", car); quietT = 0; s = S.Stopping; stopped = true;
    }
    bool stopped;
    void Stop(float dt)
    {
        if (stopped) { quietT = Boarding.Active(G.player.body) && quietT < 6 ? Mathf.Min(quietT + dt * .2f, 6) : quietT + dt; if (quietT > 2.2f && !Boarding.Active(G.player.body) && fading == 0 || quietT > 7) Leave(); return; } forceT += dt; float v = car.rb.linearVelocity.magnitude, lim = kicked ? 13 : 32; if (!Inside) { Stepped(); return; } if (forceT > lim && v < 4 || forceT > lim + 12) Dest(ai);
        if (fled && (v < 1.5f || forceT > 7)) { LetOut(); Run2(); }
    }
    void Run2() { if (leaving || done) return; Contacts.Receive(C, "Our driver says you are bad for his paint. He is not coming back."); Leave(); if (ai && ai.mode == CarAI.Mode.Traffic) ai.Flee(); }
    // shot at or rammed: he wants out of here
    bool Frighten()
    {
        if (s == S.Angry || s == S.Owing && fist) return false; fled = true; if (Inside) { G.hud.Say(WHO, "Are you crazy? Out! Get out of my cab!"); s = S.Stopping; forceT = 0; stopped = false; kicked = true; ai.PullOver(null, true); return true; } if (Near(60)) G.hud.Say(WHO, "Not today! I've got kids!"); Run2(); return true;
    }
    // the player got out by himself (F) before paying
    void Stepped()
    {
        if (done || leaving || stopped) return; if (kicked || fled) { Run2(); return; } if (G.busy) { Leave(); return; } if (fare < 5.5f || s == S.Choosing) { G.hud.Say(WHO, "Make up your mind next time."); Leave(); return; } s = S.Owing; owe = Mathf.Max(1, Mathf.RoundToInt(fare)); oweT = 10; ai.PullOver(null, true); G.hud.Say(WHO, $"Hey! That's ${owe:0}!");
    }
    public bool CanPay => s == S.Owing && !G.player.InCar && !G.player.IsDown && !G.busy && D2(G.PlayerPos, At) < 8;
    public void Pay() { if (!CanPay) return; int f = Mathf.Min(G.money, Mathf.RoundToInt(owe)); G.money -= f; paid += f; G.hud.Toast($"FARE  -${f}", new Color(1, .85f, .45f)); Sfx.Play(Sfx.Cash, .8f); G.hud.Say(WHO, f < owe ? "Well, it's something." : "There. Was that so hard?"); Bus.Emit("taxi.done", car); Leave(); }
    void Owe(float dt) { oweT -= dt; float d = D2(G.PlayerPos, At); if (oweT > 0 && d < 15 && !G.player.Driving) return; Dodged(); }
    // ran off: the police hear about it, and he comes after you
    void Dodged()
    {
        G.AddHeat(Mathf.Max(3, 10.5f - G.heat), "FARE DODGER"); G.hud.Say(WHO, "Come back here! I know your face!"); Bus.Emit("crime", "fare"); if (G.player.InCar || D2(G.PlayerPos, At) > 45 || car.rb.linearVelocity.magnitude > 2) { Honk(); Leave(); return; } fist = ServiceCrew.FromDriver(car); if (!fist) { Honk(); Leave(); return; } hadDriver = false; crew.Add(fist); fist.seat = 0; s = S.Angry; goT = 0; ai.parked = true;
    }
    void Angry(float dt)
    {
        if (!fist || !fist.Ok) { if (fist) fist.Release(); crew.Clear(); Object.Destroy(ai); car.ai = null; car.handbrake = true; done = true; return; } bool hurt = fist.Hurt; if (goT < 15 && !hurt && !G.player.InCar && !G.busy && D2(G.PlayerPos, At) < 45) { fist.Chase(dt); if (Random.value < dt * .25f && !G.hud.Speaking) G.hud.Say(WHO, new[] { "Pay me!", "Nineteen years! Nobody does that to me!", "You cheap little...!" }[Random.Range(0, 3)]); return; }
        if (!fist.Riding) fist.Go(Services.DoorSpot(car, 0), hurt ? 5.5f : 2.2f, .8f);
        if (goT > 40 || fist.There || fist.Riding || fist.Stuck > 6) { if (!fist.Riding && !fist.There && G.ServiceInView(fist.Pos)) { if (goT < 60) return; fist.Release(); } else if (!Enter(fist)) return; else hadDriver = true; crew.Clear(); fist = null; Leave(); }
    }
    // stolen: they hear about it
    void Stolen() { if (car && car.playerDriven) Contacts.Receive(C, "Did you just steal our cab? That is not how this works."); }
    public override void PlayerDown() { if (s == S.Angry) { if (fist) Object.Destroy(fist.gameObject); crew.Clear(); } fading = 0; fade = 0; if (!leaving && !done) { if (Inside) G.player.EndRide(); Leave(); } }
    protected override void OnLost() { fading = 0; fade = 0; if (G.player.car == car && G.player.Passenger) { if (car && car.dead) G.player.BlownOut(car); else if (!car || car.rb.linearVelocity.magnitude < 3 || car.burning) G.player.EndRide(); else return; } Stolen(); base.OnLost(); }
    public override void Remove() { if (car && G && G.player && G.player.car == car) G.player.EndRide(); base.Remove(); }
    public string Meter => $"${fare:0.00}"; public string Way => s == S.Choosing ? "Where to?" : roam ? "Just driving around" : ai && ai.Going ? (ai.RouteLeft > 950 ? $"{ai.RouteLeft / 1000f:0.0} km" : $"{Mathf.CeilToInt(ai.RouteLeft / 10f) * 10} m") + " to " + destName : destName;
}

// Keys, prompts and the meter: runs after everybody else so that its line is the one on screen.
[DefaultExecutionOrder(300)]
public class ServiceRunner : MonoBehaviour
{
    static ServiceRunner me; float hold; bool faded, fresh;
    public static void Ensure() { if (!me && Game.I) me = Game.I.gameObject.AddComponent<ServiceRunner>(); }
    void LateUpdate()
    {
        var G = Game.I; Services.TakesE = false; if (!G || !G.started || !G.hud || !G.player) return; var cab = Services.Cab; bool free = !G.paused && !G.mapOpen && !G.menu && !G.busy && !G.hud.Talking; var k = Keyboard.current; if (G.paused) return;
        if (cab != null) cab.FadeTick(Time.deltaTime); float f = cab != null ? cab.fade : 0; if (f > 0 || faded) { G.hud.ServiceFade(f); faded = f > 0; }
        if (cab == null || !cab.car) { G.hud.CabMeter(false); hold = 0; return; } bool ride = cab.Riding && G.player.car == cab.car; G.hud.CabMeter(ride, cab.Meter, cab.Way, (cab.s == TaxiUnit.S.Riding ? "<b>E</b>  talk" : cab.s == TaxiUnit.S.Choosing ? "<b>E</b>  choose" : "") + (cab.CanSkip ? "     hold <b>Enter</b>  skip the drive" : "") + (cab.car.rb.linearVelocity.magnitude < 4 ? "     <b>F</b>  get out" : ""), hold); if (!free) { hold = 0; fresh = false; return; }
        if (cab.CanBoard) { Services.TakesE = true; G.hud.Prompt("Press <b>E</b> to ride      <b>F</b> to steal it"); if (k != null && k.eKey.wasPressedThisFrame) cab.Board(); return; }
        if (cab.CanPay) { Services.TakesE = true; G.hud.Prompt($"Press <b>E</b> to pay ${cab.owe:0}"); if (k != null && k.eKey.wasPressedThisFrame) cab.Pay(); return; }
        if (!ride || k == null) { hold = 0; return; } Services.TakesE = true; if (G.player.armed) G.player.armed.Show(false); if (k.eKey.wasPressedThisFrame && Shops.open == null) { cab.Talk(); return; }
        bool enter = k.enterKey.isPressed || k.numpadEnterKey.isPressed; if (!enter) fresh = true; hold = enter && fresh && cab.CanSkip ? hold + Time.deltaTime : 0;      // (a key still down from the conversation does not count)
         if (hold > .75f) { hold = 0; fresh = false; cab.Skip(); }
    }
}

// The meter above the speedometer, and the black between two places.
public partial class Hud
{
    GameObject svcCab; Text svcFare, svcTo, svcKeys; Image svcHold, svcFade;
    public void CabMeter(bool on, string fare = null, string to = null, string keys = null, float hold = 0)
    {
        if (!on) { if (svcCab && svcCab.activeSelf) svcCab.SetActive(false); return; }
        if (!svcCab)
        {
            var p = Img(gameRoot.transform, round, new Color(.05f, .045f, .03f, .86f), new Vector2(1, 0), new Vector2(-44, 226), new Vector2(430, 124), Image.Type.Sliced); svcCab = p.gameObject; T(p.transform, "FARE", fd, 24, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(22, -14), new Vector2(120, 30), false); svcFare = T(p.transform, "", fd, 54, TextAnchor.UpperRight, new Color(1f, .55f, .2f), new Vector2(1, 1), new Vector2(-22, -8), new Vector2(300, 60), false);
            svcTo = T(p.transform, "", fb, 20, TextAnchor.UpperLeft, Color.white, new Vector2(0, 1), new Vector2(22, -64), new Vector2(392, 26), false); svcKeys = T(p.transform, "", fb, 17, TextAnchor.LowerLeft, new Color(1, 1, 1, .7f), new Vector2(0, 0), new Vector2(22, 12), new Vector2(392, 24), false); svcKeys.supportRichText = true; svcHold = Img(p.transform, round, GOLD, new Vector2(0, 0), new Vector2(4, 2), new Vector2(0, 5), Image.Type.Sliced); svcHold.rectTransform.pivot = Vector2.zero;
        }
        if (!svcCab.activeSelf) svcCab.SetActive(true); if (svcFare.text != fare) svcFare.text = fare; if (svcTo.text != to) svcTo.text = to; if (svcKeys.text != keys) svcKeys.text = keys; svcHold.rectTransform.sizeDelta = new Vector2(422 * Mathf.Clamp01(hold / .75f), 5);
    }
    public void ServiceFade(float a)
    {
        if (!svcFade) { if (a <= 0) return; svcFade = Img(transform, null, Color.black, new Vector2(.5f, .5f), Vector2.zero, new Vector2(6000, 6000)); } svcFade.gameObject.SetActive(a > 0); svcFade.color = new Color(0, 0, 0, Mathf.SmoothStep(0, 1, a)); svcFade.transform.SetAsLastSibling();
    }
}
