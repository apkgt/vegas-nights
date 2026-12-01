using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The numbers you can call: a cab that really drives to you and takes you places, an ambulance, the fire department and the police.
// Ambulance and fire engine also come by themselves when somebody saw what happened (ServiceScene).
//   Services.Init()  adds the contacts (again after Contacts.Reset)      Services.Tick(dt)  every frame      Services.Call("taxi")  from code
public static class Services
{
    static Game G => Game.I; public static bool Auto = true, TakesE;                                                     // TakesE: the E key belongs to a cab right now
    public static readonly List<(Vector3 pos, Color color, float size)> blips = new List<(Vector3, Color, float)>(); public static readonly List<ServiceUnit> units = new List<ServiceUnit>();
    class Order { public string id; public Vector3 pos; public bool auto; public float delay, len = 1e9f, t; public int tries, edge = -1; }
    static readonly List<Order> orders = new List<Order>(); static bool wasBusy; public static int falseAlarms, fines; static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    public static TaxiUnit Cab { get { foreach (var u in units) if (u is TaxiUnit x && !x.leaving && !x.done) return x; return null; } }
    public static bool Active(string id) { foreach (var u in units) if (u.id == id && !u.leaving && !u.done) return true; foreach (var o in orders) if (o.id == id) return true; return false; }
    public static ServiceUnit Get(string id) { foreach (var u in units) if (u.id == id && !u.done) return u; return null; }

    public static void Init()
    {
        Clear(); Auto = !Gfx.testing; Contacts.Add(new Contact { id = "taxi", name = "Rattlesnake Cabs", kind = "service", color = new Color(1f, .78f, .12f), status = () => StatusOf("taxi"), onCall = c => CallTaxi(), options = c => TaxiOptions() });
        Contacts.Add(new Contact { id = "ambulance", name = "Ambulance", kind = "service", color = new Color(.92f, .25f, .25f), status = () => StatusOf("ambulance"), onCall = c => CallAmbulance() });
        Contacts.Add(new Contact { id = "fire", name = "Fire Department", kind = "service", color = new Color(1f, .45f, .15f), status = () => StatusOf("fire"), onCall = c => CallFire() });
        Contacts.Add(new Contact { id = "police", name = "Police", kind = "service", color = new Color(.3f, .5f, 1f), status = () => StatusOf("police"), onCall = c => CallPolice() });
        ServiceRunner.Ensure();
    }
    // everything that is under way is gone
    public static void Clear() { foreach (var u in units.ToArray()) u.Remove(); units.Clear(); orders.Clear(); blips.Clear(); ServiceScene.Reset(); wasBusy = false; falseAlarms = fines = 0; TakesE = false; }
    public static void Call(string id) { var c = Contacts.Get(id); if (c == null || c.onCall == null) return; Bus.Emit("call", c); c.onCall(c); }

    // ------------------------------------------------------------------ what is said on the phone
    public static string Span(float s) => s < 8 ? "a few seconds" : s < 55 ? Mathf.RoundToInt(s / 5) * 5 + " seconds" : s < 100 ? "a minute" : Mathf.RoundToInt(s / 60) + " minutes";
    static string StatusOf(string id) { foreach (var u in units) if (u.id == id && !u.done && !u.leaving) return u.Status; foreach (var o in orders) if (o.id == id) return "Sending somebody"; return null; }
    static bool Coming(string id, string who, out ServiceUnit u) { u = null; foreach (var x in units) if (x.id == id && !x.done && !x.leaving) u = x; if (u != null) { G.hud.Say(who, u.phase == 0 ? $"They are on their way. {Cap(Span(u.ai ? u.ai.Eta : 10))} at most." : "They are with you already."); return true; } foreach (var o in orders) if (o.id == id) { G.hud.Say(who, "Somebody is getting in the car right now."); return true; } return false; }
    static string Cap(string s) => char.ToUpper(s[0]) + s.Substring(1);
    static void CallTaxi()
    {
        string who = "Rattlesnake Cabs"; var cab = Cab; if (cab != null) { G.hud.Say(who, cab.phase == 0 ? $"He is {Span(cab.ai ? cab.ai.Eta : 10)} away from you." : cab.Riding ? "You are calling from the back seat, aren't you." : "He is right there. Yellow car. With a sign on it."); return; } if (Active("taxi")) { G.hud.Say(who, "We are finding you a driver."); return; }
        if (G.wanted >= 2) { G.hud.Say(who, "With half the police force behind you? No driver of mine goes near that."); return; } if (Aliens.Active) { G.hud.Say(who, "There are things in the sky. We are closed."); return; } if (!Reachable(G.PlayerPos)) { G.hud.Say(who, "There is no road out where you are. Walk to a street and call again."); return; }
        G.hud.Say(who, new[] { "One cab, coming up. Stay by the kerb.", "Somebody's on the way. Yellow car, hard to miss.", "Sure. Give us a minute and don't wander off." }[Random.Range(0, 3)]); Send("taxi", G.PlayerPos, false);
    }
    static List<(string label, Action act)> TaxiOptions() { var l = new List<(string, Action)>(); var cab = Cab; if (cab != null && !cab.Riding && cab.phase < 2) l.Add(("Cancel the cab", () => { cab.Cancel("Suit yourself. I'll tell him."); })); else if (cab == null && Active("taxi")) l.Add(("Forget it", () => { orders.RemoveAll(o => o.id == "taxi"); G.hud.Say("Rattlesnake Cabs", "Fine."); })); return l; }
    static void CallAmbulance()
    {
        if (Coming("ambulance", "Emergency", out var u)) { if (u is AmbulanceUnit a && a.auto) a.auto = false; return; } if (G.wanted >= 3) { G.hud.Say("Emergency", "We cannot send a crew into a shooting. Get somewhere safe and call again."); return; } if (!Reachable(G.PlayerPos)) { G.hud.Say("Emergency", "We cannot reach you there. Try to get to a road."); return; }
        G.hud.Say("Emergency", G.health < 70 ? "Stay where you are and keep breathing. An ambulance is on its way." : "An ambulance is on its way. Do not move anybody."); Send("ambulance", G.PlayerPos, false);
    }
    static void CallFire()
    {
        if (Coming("fire", "Fire Department", out _)) return; if (G.wanted >= 3) { G.hud.Say("Fire Department", "Not while they are shooting out there."); return; } if (!Reachable(G.PlayerPos)) { G.hud.Say("Fire Department", "There is no road to you. We need a road."); return; }
        var at = BurningNear(G.PlayerPos, 140, out bool any); G.hud.Say("Fire Department", any ? "We can see the smoke from here. Engine is rolling." : "Engine is rolling. This had better be a real fire."); Send("fire", at, false);
    }
    static void CallPolice()
    {
        if (Crime.Called(G.PlayerPos)) { G.hud.Say("Police", "We have a car on the way to you. Stay back and keep your head down."); return; } if (Coming("police", "Police", out _)) return; if (Aliens.Active) { G.hud.Say("Police", "Everybody is gone. I am only the night janitor."); return; } if (!Reachable(G.PlayerPos)) { G.hud.Say("Police", "We don't patrol out there. Get back to town."); return; }
        G.hud.Say("Police", G.wanted > 0 ? "You, of all people? Stay right where you are. Officers are very much on their way." : ServiceScene.NearestFoe(G.PlayerPos, 70) ? "Keep your head down. A car is coming." : "A car is coming to you."); Send("police", G.PlayerPos, false);
    }
    static bool Reachable(Vector3 p) => World.NearestEdge(p, 330, true, 6, out _, out _) >= 0;
    // the closest thing on fire: a wreck, a burning car, a crashed helicopter or saucer
    public static Vector3 BurningNear(Vector3 p, float r, out bool any)
    {
        any = false; var at = p; foreach (var c in Car.all) if (c && (c.dead && c.WreckAge < 70 || c.burning)) { float d = D2(c.transform.position, p); if (d < r) { r = d; at = c.transform.position; any = true; } } foreach (var f in ServiceFire.all) if (f && !f.Out) { float d = D2(f.Pos, p); if (d < r) { r = d; at = f.Pos; any = true; } } return at;
    }

    // ------------------------------------------------------------------ sending somebody: a few possible starting points are compared, one a frame, then the car sets off from the best
    public static bool Send(string id, Vector3 pos, bool auto)
    {
        if (Active(id)) return false; orders.Add(new Order { id = id, pos = pos, auto = auto, delay = id == "taxi" ? .6f : auto ? Random.Range(2f, 5f) : Random.Range(1.5f, 3f) });
        if (id == "fire") { foreach (var c in Car.all) if (c && c.dead && c.WreckAge < 62 && D2(c.transform.position, pos) < 70) { var f = ServiceFire.On(c.transform, c, Mathf.Clamp(c.halfWidth, .9f, 1.4f)); if (f && c.WreckAge > 24) f.power = Mathf.Min(f.power, .7f); } foreach (var f in ServiceFire.all) if (f && D2(f.Pos, pos) < 80) f.keep = true; }
        return true;
    }
    static void Work(Order o, float dt)
    {
        o.t += dt; o.delay -= dt; if (o.delay > 0) return; if (o.id == "taxi") { o.pos = G.PlayerPos; if (o.tries == 0 && Hire(o)) { orders.Remove(o); return; } }
        if (o.tries < 14) { o.tries++; Candidate(o); if (o.tries < 14 && !(o.edge >= 0 && o.tries > 5 && o.len < D2(World.edges[o.edge].pa, o.pos) * 1.35f + 40)) return; }
        orders.Remove(o); if (o.edge < 0) { Failed(o); return; } var E = World.edges[o.edge]; int lane = E.lanes - 1; var mid = E.At(E.len * .5f) + E.right * E.LaneOffset(lane);
        var type = o.id == "taxi" ? CarType.Taxi : o.id == "ambulance" ? CarType.Ambulance : o.id == "fire" ? CarType.FireTruck : CarType.Police; var col = o.id == "taxi" ? new Color(1f, .78f, .1f) : o.id == "ambulance" ? new Color(.93f, .93f, .92f) : o.id == "fire" ? new Color(.60f, .035f, .03f) : new Color(.06f, .06f, .07f);
        var c = Car.Spawn(type, mid, 0, col); CarAI.Place(c, o.edge, lane, E.len * .5f); var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, o.edge, lane, E.speed); Outfit of = o.id == "taxi" ? Outfit.Random() : o.id == "ambulance" ? Outfit.Medic() : o.id == "fire" ? Outfit.Fire() : Outfit.Cop(); if (o.id == "ambulance" || o.id == "fire") of.pooled = false; c.SetDriver(HumanBody.Create(o.id == "taxi" && Random.value < .3f, of, c.transform.position, 0));
        if (o.id != "taxi") c.SetSiren(true); var u = Make(o.id); units.Add(u); u.Begin(c, o.pos, o.auto); if (u.done) { units.Remove(u); Failed(o); }
    }
    static ServiceUnit Make(string id) { ServiceUnit u = id == "taxi" ? new TaxiUnit() : id == "ambulance" ? new AmbulanceUnit() : id == "fire" ? (ServiceUnit)new FireUnit() : new PoliceUnit(); u.id = id; return u; }
    static void Failed(Order o) { if (o.auto) return; var c = Contacts.Get(o.id); if (c != null) G.hud.Say(c.name, o.id == "taxi" ? "Sorry, nobody can get to you right now. Try again from another street." : "All our people are out. Try again in a moment."); }
    // a street out of sight from which the way there is short
    static void Candidate(Order o)
    {
        bool far = o.tries > 9; var centre = o.pos; int e = World.RandomEdgeNear(centre, far ? 150 : 115, far ? 380 : 250); if (e < 0) return; float cd(Vector3 q) => G.cam ? Vector3.Distance(G.cam.transform.position, q) : 999;
        foreach (int k in new[] { e, World.edges[e].rev })
        {
            if (k < 0) continue; var E = World.edges[k]; if (!ServiceRoute.Kerb(E) || E.cls > 4 || E.len < 10) continue; var q = E.At(E.len * .5f) + E.right * E.LaneOffset(E.lanes - 1); float d = D2(q, o.pos); if (d < 90 || cd(q) < 80 || G.ServiceInView(q) && cd(q) < 240) continue; bool free = true; foreach (var c in Car.all) if (c && (c.transform.position - q).sqrMagnitude < 130) { free = false; break; } if (!free) continue;
            var path = ServiceRoute.Plan(new List<int> { k }, E.len * .5f, 8, o.pos, null, out float tEnd, out bool full, o.id == "taxi"); if (path == null || !full) continue; float len = -E.len * .5f + tEnd; for (int i = 0; i < path.Count - 1; i++) len += World.edges[path[i]].len; if (G.ServiceInView(q)) len += 300; len += Mathf.Max(0, ServiceRoute.walk - 15) * 5; if (len < o.len) { o.len = len; o.edge = k; }
        }
    }
    // a cab that happens to be driving about close by
    static bool Hire(Order o)
    {
        // the one that can be at a kerb close by first: not somebody in the wrong lane who would have to go round the block
        var near = new List<Car>(); foreach (var c in Car.all) if (c && c.type == CarType.Taxi && !c.dead && !c.burning && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.ai.parked && c.driver && !c.driverDead && c.health >= 60 && !c.owned && !c.display && !c.net && c.ai.edge >= 0 && D2(c.transform.position, o.pos) < 250) near.Add(c); near.Sort((a, b) => (a.transform.position - o.pos).sqrMagnitude.CompareTo((b.transform.position - o.pos).sqrMagnitude));
        Car best = null; float bs = 70; for (int i = 0; i < near.Count && i < 5; i++) if (near[i].ai.Quote(o.pos, out float secs, out float walk) && walk < 60 && secs < bs) { bs = secs; best = near[i]; }
        if (!best) return false; var u = (TaxiUnit)Make("taxi"); u.hired = true; units.Add(u); u.Begin(best, o.pos, false); if (u.done) { units.Remove(u); return false; } return true;
    }

    // somebody is on the way to this body or wreck: it must not be tidied away meanwhile
    public static bool Needs(Vector3 p) { foreach (var u in units) if (!u.done && !u.leaving && (u.id == "ambulance" || u.id == "fire") && D2(u.spot, p) < 60) return true; foreach (var o in orders) if (o.id != "taxi" && D2(o.pos, p) < 60) return true; return false; }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; if (Contacts.Get("taxi") == null) Init(); if (G.busy && !wasBusy) foreach (var u in units.ToArray()) u.PlayerDown(); wasBusy = G.busy; ServiceScene.Watch(); ServiceScene.Tick(dt);
        for (int i = orders.Count - 1; i >= 0; i--) if (i < orders.Count) Work(orders[i], dt); for (int i = units.Count - 1; i >= 0; i--) { if (i >= units.Count) continue; var u = units[i]; if (!u.done) try { u.Tick(dt); } catch (Exception x) { Debug.LogException(x); if (++u.errors > 3) try { u.Remove(); } catch (Exception) { u.done = true; } } if (u.done) units.Remove(u); }
        blips.Clear(); foreach (var u in units) if (!u.done && u.car && (!u.leaving || D2(u.car.transform.position, G.PlayerPos) < 90) && G.player.car != u.car) blips.Add((u.car.transform.position, u.Dot, u is TaxiUnit ? 15 : 14));
    }
    // a place to stand beside a vehicle: 0 driver's door, 1 the other front door, 2 and 3 the back ones
    public static Vector3 DoorSpot(Car c, int i)
    {
        var t = c.transform; float z = (c.seat ? c.seat.localPosition.z : .1f) + .2f, side = i % 2 == 0 ? -1 : 1, w = c.halfWidth + .62f; if (i > 1) z -= 1.5f; Vector3 r = t.right, f = t.forward; var tries = new[] { t.position + r * (side * w) + f * z, t.position + r * (side * w) + f * (z - 1.7f), t.position - r * (side * w) + f * z, t.position - f * (c.halfLength + .9f) + r * side * .5f, t.position + f * (c.halfLength + .9f) };
        foreach (var q in tries) { var p = ServiceCrew.Floor(q); if (Mathf.Abs(p.y - t.position.y) < 2.5f && !World.Lake(p) && !Physics.CheckCapsule(p + Vector3.up * .45f, p + Vector3.up * 1.5f, .27f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) return p; } return ServiceCrew.Floor(tries[0]);
    }
}

public partial class Game
{
    // what the services need to know about the view and about witnesses
    public bool ServiceInView(Vector3 p) => InView(p); public bool ServiceWitness(Vector3 p, float r) => Witness(p, r);
}

// Somebody on a job with a vehicle: drives there, gets out, does it, gets back in, leaves.
public abstract class ServiceUnit
{
    protected static Game G => Game.I; public string id; public Car car; public CarAI ai; public bool auto, done, leaving, hadDriver; public Vector3 spot; public float t; public int phase, aboard = 2; public readonly List<ServiceCrew> crew = new List<ServiceCrew>(); protected float boardT, goT, retT, hp0; protected int jumped; public int errors; protected readonly List<HumanBody> riders = new List<HumanBody>();      // (riders: crew that has got back in and can be seen sitting there)
    public abstract Color Dot { get; } protected abstract Outfit Dress(); protected abstract void Run(float dt); protected virtual void OnThere() { } protected virtual string Word => "VEHICLE";
    public virtual string Status => phase == 0 ? ai && ai.Going ? Services.Span(ai.Eta) + " away" : "On the way" : "At the scene"; protected static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); } protected Vector3 At => car.transform.position;
    public bool Lost => !car || car.dead || car.burning || car.Sinking || car.playerDriven || !ai || car.ai != ai; protected bool Near(float r) => D2(At, G.PlayerPos) < r; protected bool Unseen => !G.ServiceInView(At) && D2(At, G.cam.transform.position) > 45;

    public virtual void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; auto = isAuto; hadDriver = true; hp0 = c.health; if (!ai.Goto(to, true, There)) { Remove(); done = true; } }
    protected void There(CarAI a) { if (done || leaving || phase != 0) return; phase = 1; goT = 0; car.QuietSiren(); Bus.Emit("service.arrived", id); OnThere(); }
    public void Tick(float dt)
    {
        t += dt; goT += dt; if (Lost) { OnLost(); return; } float d = D2(At, G.PlayerPos);
        if (leaving) { if (d > 150 && Unseen || d > 330 || goT > 70 && Unseen && d > 60) Remove(); return; }
        if (d > (phase > 0 ? 380 : 620) && Unseen && (phase > 0 || auto)) { Remove(); return; }
        if (phase == 0 && !(this is TaxiUnit))
        {
            // cannot get through: a shortcut while nobody looks, or give up
            if ((t > 80 || ai.Jam > 25) && jumped < 2 && Unseen && !G.ServiceInView(ai.KerbPoint)) { jumped++; if (D2(ai.KerbPoint, G.PlayerPos) > 25) { ai.JumpToGoal(); return; } ai.Hop(40, false); } if (t > 200) { Depart(false); return; }
        }
        Run(dt);
    }
    protected virtual void OnLost()
    {
        if (Gfx.testing) Debug.Log($"[SERVICE] {Word} lost: car {car}, dead {car && car.dead}, burning {car && car.burning}, sinking {car && car.Sinking}, player {car && car.playerDriven}, ai {ai}");
        if (car && car.playerDriven) { if (!hadDriver && !car.police) G.AddHeat(12, Word + " STOLEN"); for (int i = 0; i < riders.Count; i++) if (riders[i]) { var c = ServiceCrew.Make(Services.DoorSpot(car, i + 1), car.transform.eulerAngles.y + 90, Dress()); if (c) crew.Add(c); } foreach (var c in crew) if (c && c.Ok) G.hud.Say("Crew", "Hey! That's ours!"); } Unload(); Scatter(); done = true;
    }
    protected void Unload() { foreach (var b in riders) if (b) Object.Destroy(b.gameObject); riders.Clear(); }
    protected void Scatter() { foreach (var c in crew.ToArray()) if (c) { var p = c.ped; var at = car ? At : c.Pos; c.Release(); if (p && !p.Dead) p.Panic(at, false); } crew.Clear(); }
    public virtual void PlayerDown() { }
    public virtual void Remove()
    {
        done = true; foreach (var c in crew) if (c) { if (c.Ok) Object.Destroy(c.gameObject); else c.Release(); } crew.Clear(); Unload(); if (!car || car.playerDriven || car.dead) return; if (G && G.player && G.player.car == car) G.player.EndRide(); Car.all.Remove(car); Object.Destroy(car.gameObject);
    }
    // the crew gets out
    protected void Out(int n)
    {
        for (int i = 0; i < n; i++) { var c = ServiceCrew.Make(Services.DoorSpot(car, i), car.transform.eulerAngles.y + (i % 2 == 0 ? -90 : 90), Dress(), this is AmbulanceUnit && i == 1); if (!c) continue; c.seat = i; crew.Add(c); aboard--; if (i < 4) Boarding.From(c.body, car, i < 2 ? i : 5 - i); } if (car.driver && !car.driverDead) { Object.Destroy(car.driver.gameObject); car.driver = null; } hadDriver = false; Sfx.At(Sfx.DoorOpen, At, .9f, 1, 45); Sfx.At(Sfx.DoorClose, At, .9f, .95f, 45, .7f);
    }
    // everybody back in; true when all who still can are in
    protected bool Board(float dt)
    {
        boardT += dt; bool all = true;
        for (int i = crew.Count - 1; i >= 0; i--)
        {
            var c = crew[i]; if (!c || !c.Ok) { if (c) c.Release(); crew.RemoveAt(i); continue; } if (c.Riding) { if (Enter(c)) { aboard++; crew.RemoveAt(i); } else all = false; continue; } if (c.Busy) { all = false; continue; } if (boardT > 45) { c.Release(); crew.RemoveAt(i); continue; } if (!c.Fit) { all = false; continue; } c.led = false; c.Arms(ServiceArms.P.None); if (c.ped.armed) { c.ped.armed.aiming = false; if (c.ped.armed.Held != Gun.Fists) c.ped.armed.Equip(Gun.Fists); } c.Go(Services.DoorSpot(car, c.seat), 4.8f, .75f); bool stuck = c.Stuck > 4 || boardT > 22;
            if (c.There || stuck && (D2(c.Pos, At) < car.halfLength + 2.5f || !G.ServiceInView(c.Pos))) { if (Enter(c)) { aboard++; crew.RemoveAt(i); } else all = false; } else all = false;
        }
        return all;
    }
    // into the vehicle: as a motion if somebody can see it, and then they are seen sitting there; true once they are in
    protected bool Enter(ServiceCrew c, int door = -1)
    {
        if (door < 0) door = c.seat; if (c.Riding) { if (!c.Seated) return false; var b = c.Stay(); if (b && car.driver != b) riders.Add(b); return true; } if (c.GetIn(car, door)) return false; Sfx.At(Sfx.DoorOpen, At, .8f, 1, 40); Sfx.At(Sfx.DoorClose, At, .9f, Random.Range(.95f, 1.05f), 45, .55f); Object.Destroy(c.gameObject); return true;
    }
    protected void Depart(bool siren)
    {
        if (leaving) return; leaving = true; goT = 0; if (aboard <= 0 && !car.driver) { Object.Destroy(ai); car.ai = null; car.handbrake = true; car.SetSiren(false); Scatter(); done = true; return; }
        if (!car.driver) { var o = Dress(); o.pooled = o.cop; car.SetDriver(HumanBody.Create(false, o, At, 0)); car.driverDead = false; } hadDriver = true; car.SetSiren(siren); if (!siren || !ai.Goto(World.hospital, true, null)) ai.Cruise(Mathf.Min(14, World.edges[Mathf.Max(0, ai.edge)].speed));
    }
    protected bool CrewHurt() { bool h = false; foreach (var c in crew) if (!c || c.Hurt) h = true; return h; }
    protected void Say(string who, string line, float r = 24) { if (Near(r)) G.hud.Say(who, line); }
    // keep going to somebody who moves
    protected void Follow(Vector3 to, float dt, float by) { retT -= dt; if (retT > 0 || D2(to, spot) < by) return; retT = 3; var old = spot; spot = to; if (!ai.Goto(to, true, There)) spot = old; }
}

// Two paramedics: whoever is hurt, then the dead; the player if he called and looks it.
public class AmbulanceUnit : ServiceUnit
{
    public override Color Dot => Mathf.Repeat(Time.time * 3, 1) < .5f ? Color.white : new Color(1, .2f, .2f); protected override Outfit Dress() => Outfit.Medic(); protected override string Word => "AMBULANCE"; public int helped, loaded; public bool treated; Ped cur; float work, idle; ServiceStretcher bed; Vector3 axis; readonly HashSet<Ped> skip = new HashSet<Ped>(); bool said;
    protected override void OnThere() { Out(2); }
    protected override void Run(float dt)
    {
        if (phase == 0) { if (!auto && !G.player.InCar && !G.busy && (G.health < 70 || D2(spot, G.PlayerPos) < 60)) Follow(G.PlayerPos, dt, 32); return; }
        if (phase == 2) { if (Board(dt)) Depart(loaded > 0); return; }
        bool hurt = CrewHurt(); if (goT > 170 || crew.Count == 0 || hurt || G.wanted >= 4 && Near(60)) { if (Gfx.testing) { string w = ""; foreach (var q in crew) w += q ? $" [{q.ped.st} hp {q.ped.hp:0}]" : " [gone]"; Debug.Log($"[SERVICE] ambulance leaves: {goT:0} s, crew {crew.Count}{w}, hurt {hurt}, stars {G.wanted}"); } phase = 2; boardT = 0; if (cov) { cov.Drop(); cov = null; } if (bed) { bed.Drop(); bed = null; } if (hurt) Say("Paramedic", "We're out of here! Go, go!", 60); return; } if (bed) return; if (bed is object) { bed = null; cur = null; } var a = crew[0]; var b = crew.Count > 1 ? crew[1] : null; if (a.Busy) return;      // still getting out
        if (!auto && !treated && G.health < 70 && !G.player.InCar && !G.busy && D2(At, G.PlayerPos) < 75) { Player(a, b, dt); return; }
        if (cur && (!cur.gameObject.activeSelf || D2(cur.Center, At) > 70)) cur = null; if (!cur) { cur = Next(); work = 0; if (!cur) { idle += dt; a.Arms(ServiceArms.P.None); a.Halt(G.PlayerPos); b?.Halt(At); if (!said && idle > 1 && helped == 0 && loaded == 0 && !treated) { said = true; Say("Paramedic", auto ? "Where did they go?" : "Nobody hurt here? Good. Don't waste our time."); } if (idle > 3) { phase = 2; boardT = 0; } return; } idle = 0; }
        var c = cur.Center; bool dead = cur.Dead; if (work <= 0) { var h = cur.body.Bone("head"); var hp = cur.body.Bone("hips"); axis = h && hp ? h.position - hp.position : Vector3.forward; axis.y = 0; axis = axis.sqrMagnitude > .01f ? axis.normalized : Vector3.forward; } var side = Vector3.Cross(Vector3.up, axis); if (Vector3.Dot(a.Pos - c, side) < 0) side = -side; Vector3 pa = c + side * .72f + axis * .25f, pb = c - side * .72f + axis * .2f;
        bool ra = a.There && D2(a.Pos, pa) < 1.1f, rb = !b || b.There && D2(b.Pos, pb) < 1.1f || b.Stuck > 3; if (work <= 0) { a.Go(pa, 5.2f, .45f); b?.Go(pb, 5.2f, .45f); if (a.Stuck > 7) { skip.Add(cur); cur = null; return; } if (!ra && !(D2(a.Pos, c) < 1.6f && a.Stuck > 1.5f)) return; if (!rb && D2(b.Pos, c) > 6) return; }
        work += dt; a.Pose("Cower", c); if (rb || work > 1) b?.Pose("Cower", c);
        if (!dead && !ServiceDown.Is(cur)) { skip.Add(cur); cur = null; return; }      // came round alone
        if (!dead) { if (work > 6) { var d = cur.GetComponent<ServiceDown>(); if (d) d.helped = true; helped++; Say("Paramedic", new[] { "Easy now. You'll be fine.", "There you go. Slowly.", "Welcome back. Can you stand?" }[Random.Range(0, 3)]); skip.Add(cur); cur = null; } return; }
        if (work < 2.4f) return; if (loaded >= 4 || b == null || !b.Fit) { skip.Add(cur); cur = null; return; } if (!cov) { cov = ServiceStretcher.Make(c, axis, a, b, car); } float k = (work - 2.4f) / 1.5f; cov.Cover(k); if (k < 1) return; Object.Destroy(cur.gameObject); cur = null; bed = cov; cov = null; bed.loaded = () => loaded++; bed.Lift(); Say("Paramedic", "Nothing we can do for this one.");
    }
    ServiceStretcher cov;
    Ped Next()
    {
        Ped best = null; float bd = 1e9f; foreach (var d in ServiceDown.all) if (d && d.ped && !skip.Contains(d.ped)) { float q = D2(d.ped.Center, At); if (q < 48 && q < bd) { bd = q; best = d.ped; } } if (best) return best;
        foreach (var p in Ped.all) if (p && p.Dead && !p.Alien && p.DeadFor > 1.5f && !skip.Contains(p) && p.Center.y < At.y + 6) { float q = D2(p.Center, At); if (q < 48 && q < bd) { bd = q; best = p; } } return best;
    }
    void Player(ServiceCrew a, ServiceCrew b, float dt)
    {
        var pp = G.PlayerPos; var d = a.Pos - pp; d.y = 0; float m = d.magnitude; if (m > 1.75f) { work = 0; a.Go(pp, 5.2f, 1.15f); b?.Go(pp + Vector3.Cross(Vector3.up, d.normalized) * 1.4f, 5, .8f); if (a.Stuck > 8) treated = true; return; } a.Halt(pp); a.Arms(ServiceArms.P.Talk); b?.Halt(pp); if (G.player.Speed > 1.6f) return; if (work <= 0) G.hud.Say("Paramedic", G.health < 30 ? "Sit tight. This looks worse than it is. No, actually it doesn't." : "Hold still, this will sting."); work += dt; if (work < 3.2f) return;
        work = 0; treated = true; helped++; a.Arms(ServiceArms.P.None); G.health = 100; G.hurtFlash = 0; int fee = Mathf.Min(G.money, 150); G.money -= fee; G.hud.Toast($"PATCHED UP  -${fee}", new Color(.6f, 1, .7f)); Sfx.Play(Sfx.Cash, .7f); G.hud.Say("Paramedic", fee < 150 ? "We'll send you a bill for the rest." : "Good as new. Try not to do that again.");
    }
    public override void Remove() { if (cov) Object.Destroy(cov.gameObject); if (bed) Object.Destroy(bed.gameObject); base.Remove(); }
    protected override void OnLost() { if (cov) Object.Destroy(cov.gameObject); base.OnLost(); }
}

// A hose from the engine's pump to the nozzle, lying on the ground.
public class ServiceHose : MonoBehaviour
{
    LineRenderer lr; public ServiceCrew who; public Car car; public int side; static Material mat; const int N = 18; AudioSource snd; Transform port; public bool on; float press, drop;
    public static ServiceHose Make(ServiceCrew c, Car car, int side) { if (!mat) mat = Mats.Lit(new Color(.60f, .47f, .16f), .15f); var go = new GameObject("hose"); var h = go.AddComponent<ServiceHose>(); h.who = c; h.car = car; h.side = side; h.lr = go.AddComponent<LineRenderer>(); h.lr.sharedMaterial = mat; h.lr.positionCount = N; h.lr.widthMultiplier = .07f; h.lr.numCornerVertices = 3; h.lr.numCapVertices = 2; h.lr.useWorldSpace = true; h.snd = Sfx.Loop(go, Sfx.Hydrant, 0, 55); h.port = HumanBody.Find(car.transform, side == 0 ? "Hose_L" : "Hose_R"); return h; }
    void LateUpdate()
    {
        if (!who || !car || !who.Fit) { Destroy(gameObject); return; } float dt = Time.deltaTime; press = Mathf.MoveTowards(press, on ? 1 : 0, dt * 1.8f); var a = port ? port.position : car.transform.position + car.transform.right * (side == 0 ? -1 : 1) * (car.halfWidth + .05f) + Vector3.up * .8f; var grip = who.arms && who.arms.Prop ? who.arms.Prop.position - who.arms.Prop.forward * .2f : who.Pos + Vector3.up * .9f; var b = who.Pos - who.transform.forward * .6f; var outw = (a - car.transform.position); outw.y = 0; outw.Normalize(); var bend = Vector3.Cross(Vector3.up, (b - a).normalized);
        for (int i = 0; i < N; i++) { float k = i / (float)(N - 1); Vector3 p; if (k < .12f) p = Vector3.Lerp(a, a + outw * .45f + Vector3.down * (a.y - car.transform.position.y - .08f), Mathf.SmoothStep(0, 1, k / .12f)); else if (k > .9f) p = Vector3.Lerp(new Vector3(b.x, who.Pos.y + .06f, b.z), grip, Mathf.SmoothStep(0, 1, (k - .9f) / .1f)); else { float q = (k - .12f) / .78f; var s = a + outw * .45f; p = Vector3.Lerp(s, b, q) + bend * Mathf.Sin(q * 7.5f + side * 2) * .45f * Mathf.Sin(q * Mathf.PI); p.y = Mathf.Lerp(car.transform.position.y, who.Pos.y, q) + .06f; } lr.SetPosition(i, p); }
        transform.position = who.Pos; if (snd) snd.volume = .75f * press;
    }
    // a stream through the air: drops all along the arc it takes
    public void Spray(Vector3 at)
    {
        on = true; if (press < .25f) return; var m = who.arms ? who.arms.Tip : who.Pos + Vector3.up * 1.2f; var to = at - m; float dist = new Vector2(to.x, to.z).magnitude, T = Mathf.Clamp(dist / (11.5f * press), .2f, 1.1f); var v = to / T + Vector3.up * (.5f * 9.81f * T); drop += Time.deltaTime * 150 * press; int n = Mathf.Min(14, (int)drop); drop -= n;
        for (int i = 0; i < n; i++) { float s = Random.value * T; var p = m + v * s + Vector3.down * (.5f * 9.81f * s * s); Fx.Water(p, (v + Vector3.down * 9.81f * s) * .75f, Mathf.Lerp(.10f, .42f, s / T) * Random.Range(.7f, 1.2f)); } if (Random.value < Time.deltaTime * 9) Fx.Splash(at + Random.insideUnitSphere * .5f, .35f);
    }
}

// Two firefighters with a hose each.
public class FireUnit : ServiceUnit
{
    public override Color Dot => Mathf.Repeat(Time.time * 3, 1) < .5f ? new Color(1, .35f, .1f) : new Color(1, .85f, .4f); protected override Outfit Dress() => Outfit.Fire(); protected override string Word => "FIRE ENGINE"; public int put; readonly ServiceFire[] at = new ServiceFire[2]; readonly ServiceHose[] hose = new ServiceHose[2]; readonly float[] wait = new float[2]; float idle; bool said;
    protected override void OnThere() { Out(2); Keep(true); for (int i = 0; i < crew.Count; i++) hose[i] = ServiceHose.Make(crew[i], car, i); }
    void Keep(bool on) { foreach (var f in ServiceFire.all) if (f && D2(f.Pos, spot) < 85) { f.keep = on; if (!on) f.claimed = false; } }
    ServiceFire Nearest() { ServiceFire b = null; float bd = 62; foreach (var f in ServiceFire.all) if (f && !f.Out && f.Pos.y < At.y + 12) { float d = D2(f.Pos, At); if (d < bd) { bd = d; b = f; } } return b; }
    protected override void Run(float dt)
    {
        if (phase == 0) { Keep(true); return; } if (phase == 2) { Hoses(); if (Board(dt)) Depart(false); return; } bool hurt = CrewHurt(); if (goT > 160 || crew.Count == 0 || hurt) { if (hurt) Say("Firefighter", "Fall back! Leave it!", 60); Back(); return; } bool any = false;
        for (int i = 0; i < crew.Count && i < 2; i++)
        {
            var c = crew[i]; if (!c || !c.Fit) continue; if (c.Busy) { any = true; continue; } var f = at[i]; if (!f || f.Out) { if (f) put++; at[i] = f = Nearest(); wait[i] = 0; if (hose[i]) hose[i].on = false; } if (!f) { c.Arms(ServiceArms.P.None); c.Halt(At); continue; } any = true; f.claimed = f.keep = true;
            var fp = f.Pos; var d = c.Pos - fp; d.y = 0; float m = d.magnitude; var away = At - fp; away.y = 0; away = away.sqrMagnitude > 1 ? away.normalized : Vector3.forward; var stand = fp + Quaternion.AngleAxis(i == 0 ? 24 : -24, Vector3.up) * away * 6.6f; bool sees = !Physics.Linecast(c.Pos + Vector3.up * 1.3f, f.Aim, Game.GroundMask, QueryTriggerInteraction.Ignore);
            bool ready = wait[i] > 0 ? sees && m < 10.5f && m > 2.6f : sees && m < 9.5f && m > 3.2f && (c.There || c.Stuck > 2);
            if (!ready) { wait[i] = 0; if (hose[i]) hose[i].on = false; if (m < 3.2f) stand = fp + (m > .1f ? d / m : away) * 6; c.Go(stand, 4.6f, .7f); c.Arms(m < 22 ? ServiceArms.P.Hose : ServiceArms.P.None); if (c.arms) c.arms.aim = c.Pos + c.transform.forward * 6 + Vector3.up; if (c.Stuck > 12) { f.keep = f.claimed = false; at[i] = null; if (!sees) f.power = 0; } continue; }
            wait[i] += dt; c.Halt(fp); c.Arms(ServiceArms.P.Hose); if (c.arms) c.arms.aim = f.Aim + new Vector3(Mathf.Sin(Time.time * 2.3f + i), Mathf.Sin(Time.time * 1.7f) * .3f, Mathf.Cos(Time.time * 1.9f + i)) * .7f; if (wait[i] > .6f && hose[i]) { hose[i].Spray(c.arms ? c.arms.aim : f.Aim); f.Douse(dt * .095f); }
        }
        if (any) { idle = 0; return; } idle += dt; if (!said && idle > .8f) { said = true; Say("Firefighter", put > 0 ? "That's out. Let's roll it up." : auto ? "Burned itself out already." : "Where's the fire? Very funny.", 40); } if (idle > 3.2f) Back();
    }
    void Back() { Keep(false); phase = 2; boardT = 0; Hoses(); }
    // water off; rolled up a moment later
    void Hoses() { for (int i = 0; i < 2; i++) if (hose[i]) { hose[i].on = false; if (boardT > 1.2f) Object.Destroy(hose[i].gameObject); } }
    public override void Remove() { Keep(false); foreach (var h in hose) if (h) Object.Destroy(h.gameObject); base.Remove(); }
    protected override void OnLost() { Keep(false); foreach (var h in hose) if (h) Object.Destroy(h.gameObject); base.OnLost(); }
}

// Two officers: for a wanted player they are simply more police; otherwise they deal with whoever attacks the player, or ask what is going on.
public class PoliceUnit : ServiceUnit
{
    public override Color Dot => Mathf.Repeat(Time.time * 3, 1) < .5f ? new Color(1, .2f, .25f) : new Color(.25f, .45f, 1); protected override Outfit Dress() => Outfit.Cop(); public int dealt; public bool talked; Ped foe; float talkT, lookT, cuffT; Vector3 look; bool search, asked; ServiceCrew prisoner;
    protected override void OnThere() { if (G.wanted > 0) { Pursue(); return; } Out(2); }
    // now it is the wanted system's business
    void Pursue()
    {
        if (done) return; done = true; if (prisoner) prisoner.Release(); foreach (var c in crew.ToArray()) if (c && c.Ok) { var p = c.ped; c.Unride(); if (c.arms) Object.Destroy(c.arms); Object.Destroy(c); p.enabled = true; if (c.Fit) p.st = Ped.State.Cop; if (p.armed) p.armed.Equip(p.gun); p.home = car; if (!G.cops.Contains(p)) G.cops.Add(p); } bool outside = crew.Count > 0; crew.Clear(); Unload();
        ai.Init(CarAI.Mode.Police, Mathf.Max(0, ai.edge), 0, 40); ai.standoff = G.Lethal ? 15 : 8; ai.parked = outside; car.crew = outside ? Mathf.Max(0, aboard) : 2; if (!outside) car.SetSiren(true); if (!G.police.Contains(car)) G.police.Add(car);
    }
    protected override void Run(float dt)
    {
        if (G.wanted > 0) { Pursue(); return; } if (phase == 0) { var f = ServiceScene.NearestFoe(G.PlayerPos, 75); if (f) Follow(f.transform.position, dt, 25); else if (!G.busy) Follow(G.PlayerPos, dt, 35); return; } if (phase == 2) { if (Board(dt)) Depart(false); return; } if (crew.Count == 0 || goT > 190) { phase = 2; boardT = 0; return; } var a = crew[0]; if (!a || !a.Ok) { crew.RemoveAt(0); return; } var b = crew.Count > 1 ? crew[1] : null; if (!b || !b.Ok) b = null;
        if (prisoner || cuffT > 0) { Prisoner(a, b, dt); return; } if (!foe || foe.Dead) { if (foe && foe.Dead) { dealt++; talked = true; Say("Officer", "Suspect down. Get a medic out here.", 60); Services.Send("ambulance", foe.Center, true); } foe = ServiceScene.NearestFoe(At, 65); if (!foe) foe = ServiceScene.NearestFoe(G.PlayerPos, 55); if (foe) { Say("Officer", "Police! Drop it! Get on the ground!", 70); if (G.hud.Talking && asked) G.hud.EndTalk(); } }
        if (foe) { a.Fight(foe, dt); b?.Fight(foe, dt); if (foe && !foe.Dead) { if (a.Fit && (foe.st == Ped.State.Knocked || foe.st == Ped.State.GetUp) && D2(a.Pos, foe.Center) < 3.6f) cuffT = .01f; if (D2(foe.transform.position, At) > 120) foe = null; } return; } foreach (var c in crew) if (c && c.ped.armed) c.ped.armed.aiming = false;
        if (search) { lookT += dt; a.Go(look, 3.2f, 1.6f); b?.Go(look + (At - look).normalized * 4, 3, 1.4f); if (a.There || a.Stuck > 4) { lookT += dt; if (lookT > 12) { search = false; talked = true; Say("Officer", "Nobody here any more. We'll keep our eyes open."); } } if (lookT > 30) { search = false; talked = true; } return; }
        if (talked) { phase = 2; boardT = 0; return; } if (G.hud.Talking && asked) { a.Halt(G.PlayerPos); b?.Halt(G.PlayerPos); return; } talkT += dt; var pp = G.PlayerPos; float m = D2(a.Pos, pp);
        if (asked || talkT > 26 || m > 70) { if (!asked) { Say("Officer", "Great. Another one who runs off. Back to the car.", 60); Alarm(); } talked = true; return; } float near = G.player.InCar ? G.player.car.halfWidth + 1.6f : 2.1f; a.Go(pp, 1.9f, near); b?.Go(pp + Vector3.Cross(Vector3.up, (pp - At).normalized) * 2 + (At - pp).normalized * 2.4f, 1.9f, .8f); if (m > near + .9f || G.menu || G.busy || G.player.IsDown || G.hud.Talking) return; Ask();
    }
    void Ask()
    {
        asked = true; Bus.Emit("police.asked"); var l = new List<(string, Action)> { ("Somebody attacked me", () => { if (Time.time - ServiceScene.lastAttackT < 150) { search = true; lookT = 0; look = ServiceScene.lastAttack; G.hud.Say("Officer", "Show me. All right, we'll have a look."); } else { G.hud.Say("Officer", "Can you describe them? Tall? Short? ...Right. We'll look around."); search = true; lookT = 6; look = G.PlayerPos + G.player.transform.forward * 16; } }) }; Ped body = null; foreach (var p in Ped.all) if (p && p.Dead && !p.Alien && D2(p.Center, G.PlayerPos) < 60) { body = p; break; }
        if (body) { var at = body.Center; l.Add(("There is a body over there", () => { G.hud.Say("Officer", "Don't touch anything. We'll call it in."); Services.Send("ambulance", at, true); search = true; lookT = 0; look = at; })); } l.Add(("Sorry, false alarm", () => { Alarm(); talked = true; })); l.Add(("Nothing. Just saying hello.", () => { Alarm(); talked = true; })); G.hud.Talk("Officer", "You called? What's the problem?", l, () => { if (!search && !talked) { talked = true; Alarm(); } });
    }
    // the third time it costs
    void Alarm() { Services.falseAlarms++; if (Services.falseAlarms % 3 != 0) { Say("Officer", Services.falseAlarms % 3 == 1 ? "Then don't call us for nothing." : "That's twice. Third time you pay for it.", 60); return; } int f = Mathf.Min(G.money, 100); G.money -= f; Services.fines++; Say("Officer", "That's three. A hundred dollars for wasting police time.", 60); G.hud.Toast($"FINE  -${f}", new Color(1, .45f, .45f)); Sfx.Play(Sfx.Cash, .6f); }
    // kneel on him, cuff him, walk him to the car
    void Prisoner(ServiceCrew a, ServiceCrew b, float dt)
    {
        if (!prisoner)
        {
            if (!foe || foe.Dead) { cuffT = 0; return; } if (a.ped.armed) a.ped.armed.aiming = false; var c = foe.Center; bool near = D2(a.Pos, c) < 1.5f; if (!near) { a.Go(c, 4, 1f); if (foe.st != Ped.State.Knocked && foe.st != Ped.State.GetUp && D2(a.Pos, c) > 4) { cuffT = 0; return; } } else { a.Pose("Cower", c); cuffT += dt; } b?.Halt(c); foe.enabled = foe.st == Ped.State.GetUp || cuffT > 3; if (cuffT > 3.2f && (foe.st == Ped.State.Cross || foe.st == Ped.State.Walk || foe.st == Ped.State.Idle || foe.st == Ped.State.Panic || foe.st == Ped.State.Cop || (int)foe.st > 8)) { prisoner = ServiceCrew.Take(foe); Say("Officer", "You have the right to remain very, very quiet.", 50); } else if (cuffT > 14) { cuffT = 0; foe = null; } return;
        }
        if (!prisoner.Ok) { prisoner = null; foe = null; cuffT = 0; return; } var door = Services.DoorSpot(car, 3); if (!prisoner.Riding) { prisoner.Go(door, 1.5f, .7f); a.Go(prisoner.Pos - prisoner.transform.forward * 1.1f, 1.9f, .4f); } b?.Go(Services.DoorSpot(car, 0), 2, .8f); if (prisoner.There || prisoner.Riding || prisoner.Stuck > 6) { if (!Enter(prisoner, 3)) return; prisoner = null; foe = null; cuffT = 0; dealt++; talked = true; G.hud.Toast("ARRESTED", new Color(.5f, .7f, 1)); }
    }
    public override void Remove() { if (prisoner) Object.Destroy(prisoner.gameObject); base.Remove(); }
    protected override void OnLost() { if (prisoner) prisoner.Release(); if (foe) foe.enabled = true; base.OnLost(); }
}
