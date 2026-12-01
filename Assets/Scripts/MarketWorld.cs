using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The people of Neap in the street: they drive up or come walking, look round, walk up to you with a case, show you what is in it, take the
// cash and go. They wait outside when you are indoors, stay away from the police, run when shots fall, can be robbed, and some are not who they say.
public static class MarketWorld
{
    static Game G => Game.I; public static readonly List<Deal> deals = new List<Deal>(); public static readonly List<MarketDrop> drops = new List<MarketDrop>(); static float squadT = -1; public static float boomT = -99; public static Vector3 boomAt; public static int Squads;
    public static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    public static void Reset() { foreach (var d in deals.ToArray()) d.Vanish(); deals.Clear(); foreach (var d in drops) d.Remove(); drops.Clear(); foreach (var u in Services.units.ToArray()) if (u is MarketUnit || u is MarketSquad) u.Remove(); squadT = -1; MarketDrone.Reset(); MarketHost.Ensure(); Bus.on -= OnBus; Bus.on += OnBus; }
    static void OnBus(string e, object a) { if (e == "boom" && a is Vector3 p) { boomT = Time.time; boomAt = p; } }
    // why nobody comes right now
    public static string Hold(bool drone)
    {
        if (G.busy || G.player.IsDown) return "Waiting for you to stand up"; if (Aliens.Active) return "Waits for a clear sky"; if (Story.Running) return "Waits until your job is done"; if (drone) return null; if (G.wanted > 0) return "Too hot. They wait until you are alone.";
        var c = G.player.InCar ? G.player.car : null; if (c && c.rb && c.rb.linearVelocity.magnitude > 9) return "Pull over, so they can find you"; if (!World.SnapToWalk(G.PlayerPos, 120, out _, out _) && World.NearestEdge(G.PlayerPos, 330, true, 6, out _, out _) < 0) return "Waits until you are near a street"; return null;
    }
    public static bool PoliceNear(Vector3 p) { foreach (var q in Ped.all) if (q && q.cop && !q.Dead && !q.Alien && (q.transform.position - p).sqrMagnitude < 26 * 26) return true; foreach (var c in Car.all) if (c && c.police && c.siren && !c.dead && (c.transform.position - p).sqrMagnitude < 34 * 34) return true; return false; }

    // ------------------------------------------------------------------ sending somebody
    public static bool Send(Market.Order o)
    {
        var w = o.Ware; var s = w.seller; if (o.trap > 0 || s.style == Market.Style.Car || s.style == Market.Style.Pair || s.style == Market.Style.Suits) { o.line = "Getting in the car"; StoreWorld.Send(new StoreWorld.Trip { kind = "market", key = w.key, name = o.name, delay = .1f, launch = e => o.Live && Launch(o, e), failed = () => Market.Again(o, "Nobody gets through to you", 15) }); return true; }
        if (!Npcs.HiddenAny(G.PlayerPos, 24, 46, out var p, out float y) && !Npcs.HiddenAny(G.PlayerPos, 18, 70, out p, out y)) return false; var m = ServiceCrew.Make(p, y, Look(s), s.female); if (!m) return false; Dress(m.body, s); var d = new Deal(o) { step = 1 }; d.men.Add(m); d.TakeBox(); deals.Add(d); o.line = null; return true;
    }
    public static void CallOff(Market.Order o) { foreach (var d in deals) if (d.o == o && !d.over) d.Leave(); foreach (var u in Services.units) if (u is MarketUnit m && m.o == o && !m.done && !m.leaving) m.CallOff(); StoreWorld.Forget("market", o.key); }
    static Color H(string h) => PhoneUI.Hex(h);
    public static Outfit Look(Market.Seller s)
    {
        var o = Outfit.Random(); o.pooled = false; void C(string shirt, string pants, string shoes, string hair = null) { o.shirt = H(shirt); o.pants = H(pants); o.shoes = H(shoes); if (hair != null) o.hair = H(hair); }
        switch (s.id) { case "night": C("5c2b60", "2a2230", "1a1416", "b9b6b2"); break; case "hank": C("6b4a2a", "3b3a30", "3a2a20"); o.beard = .85f; break; case "static": C("1f7a80", "1b1b1e", "d0ccc4", "c24d8a"); break; case "crumbs": C("4c5034", "3a3d2a", "2c241a"); o.beard = .6f; break; case "bolt": C("b4482a", "2b3a55", "2a2018", "4e2a1a"); break; case "maybe": C("e9e9e4", "5a6270", "2a2a2c"); o.beard = .35f; break; case "quiet": C("10161a", "10161a", "101012", "0e0c0b"); o.skin = H("6f8f7c"); o.lips = H("566f60"); o.beard = 0; break; case "blank": C("0e0f12", "0c0d10", "08080a", "1a1110"); o.beard = 0; break; }
        return o;
    }
    public static void Dress(HumanBody b, Market.Seller s) { if (s.style == Market.Style.Lab) MarketProps.Coat(b); else if (s.style == Market.Style.Cloak) MarketProps.Cloak(b); }
    static Car Spawn(CarType t, Color c, int edge, bool female, Outfit look) { var E = World.edges[edge]; int lane = E.lanes - 1; var v = Car.Spawn(t, E.At(E.len * .5f) + E.right * E.LaneOffset(lane), Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg, c); CarAI.Place(v, edge, lane, E.len * .5f); StoreWorld.Wheel(v, edge, female, look); return v; }
    public static HumanBody Rider(Car c, int seat, bool female, Outfit look) { var h = HumanBody.Create(female, look, c.transform.position, 0); c.Seat(h, Ped.SeatAt(c, seat)); return h; }
    static bool Launch(Market.Order o, int edge)
    {
        var s = o.Ware.seller; bool trap = o.trap > 0; var look = trap ? Plain() : Look(s); var c = Spawn(trap ? CarType.Sedan : s.car, trap ? new Color(.16f, .17f, .19f) : s.paint, edge, !trap && s.female, look); var u = new MarketUnit { o = o, s = s, look = look, female = !trap && s.female, id = "easygone.neap" };
        if (trap) { u.mates.Add((Rider(c, 1, false, Plain()), 1)); u.mates.Add((Rider(c, 2, false, Plain()), 2)); } else if (s.style == Market.Style.Pair || s.style == Market.Style.Suits) u.mates.Add((Rider(c, 1, s.female, Look(s)), 1));
        Services.units.Add(u); u.Begin(c, G.PlayerPos, false); if (!u.done) { o.line = null; return true; } Services.units.Remove(u); if (c) { Car.all.Remove(c); Object.Destroy(c.gameObject); } return false;
    }
    static Outfit Plain() { var o = Outfit.Random(); o.pooled = false; o.shirt = H(new[] { "2f3336", "3b2f2a", "24303c", "44403a" }[Random.Range(0, 4)]); o.pants = H("24262c"); return o; }
    // they have not forgotten
    public static void Squad() { squadT = squadT > 0 ? squadT : Random.Range(26f, 42f); } public static void SquadNow() { squadT = .01f; }
    static bool LaunchSquad(int edge) { var c = Spawn(CarType.Suv, new Color(.03f, .035f, .04f), edge, false, Plain()); var u = new MarketSquad { id = "easygone.squad" }; int n = Market.robbed > 1 ? 2 : 1; for (int i = 1; i <= n; i++) u.mates.Add((Rider(c, i, Random.value < .3f, Plain()), i)); Services.units.Add(u); u.Begin(c, G.PlayerPos, false); if (!u.done) { Squads++; return true; } Services.units.Remove(u); if (c) { Car.all.Remove(c); Object.Destroy(c.gameObject); } return false; }

    // ------------------------------------------------------------------ from the car into the street, and back again
    public static ServiceCrew Out(Car car, HumanBody h, int seat)
    {
        if (!h || !car) return null; if (seat == 0) { if (car.driverDead) return null; car.driver = null; } var go = h.gameObject; go.transform.SetParent(null, true); go.transform.SetPositionAndRotation(Services.DoorSpot(car, seat == 2 ? 3 : seat == 3 ? 2 : seat), Quaternion.Euler(0, car.transform.eulerAngles.y + (seat == 1 || seat == 2 ? 90 : -90), 0)); h.SetShadows(true); h.SetVisible(true); Boarding.From(h, car, seat); if (!Boarding.Active(h)) { h.Play("Idle", .1f); Sfx.At(Sfx.DoorOpen, car.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, car.transform.position, .8f, 1, 40, .6f); } return ServiceCrew.Take(Ped.Adopt(h));
    }
    public static void Seat(Car car, ServiceCrew c, int seat)
    {
        var h = c.body; var p = c.ped; var p0 = h.transform.position; var r0 = h.transform.rotation; var mh = h.GetComponent<MarketHands>(); if (mh) { if (mh.box) Object.Destroy(mh.box.gameObject); Object.Destroy(mh); } var bp = h.GetComponent<BodyPose>(); if (bp) bp.Set(BodyPose.P.None); var ar = h.GetComponent<Armed>(); if (ar) Object.Destroy(ar); c.enabled = false; p.enabled = false; Object.Destroy(c); Object.Destroy(p); var rb = h.GetComponent<Rigidbody>(); if (rb) Object.Destroy(rb); var col = h.GetComponent<CapsuleCollider>(); if (col) Object.Destroy(col);
        if (seat == 0) { car.SetDriver(h); car.driverDead = false; } else car.Seat(h, Ped.SeatAt(car, seat)); if (Boarding.Worth(car, p0)) Boarding.In(h, car, Ped.SeatAt(car, seat), p0, r0, seat >= 2); else { Sfx.At(Sfx.DoorOpen, car.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, car.transform.position, .9f, 1, 45, .55f); }
    }
    public static Ped Foe(ServiceCrew c, Gun g) { if (!c || !c.Ok) return null; var p = c.ped; c.Release(); if (!p || p.Dead) return null; p.temp = false; p.foe = true; p.Arm(g); p.Lead().Fight(null, true); return p; }
    public static void Cop(ServiceCrew c) { if (!c || !c.Ok) return; var p = c.ped; c.Release(); if (!p || p.Dead) return; p.TurnCop(); if (!G.cops.Contains(p)) G.cops.Add(p); }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        for (int i = deals.Count - 1; i >= 0; i--) { if (i >= deals.Count) continue; var d = deals[i]; if (d.unit == null) { try { d.Tick(dt); } catch (Exception x) { Debug.LogException(x); d.Vanish(); } } if (d.over && (d.unit == null || d.unit.done)) deals.RemoveAt(i); }
        for (int i = drops.Count - 1; i >= 0; i--) if (!drops[i].Tick(dt)) drops.RemoveAt(i); MarketDrone.Tick(dt);
        if (squadT > 0 && (squadT -= dt) <= 0) { if (G.busy || Aliens.Active || G.wanted > 0 || Story.Running || G.hud.Talking) squadT = 4; else { squadT = -1; StoreWorld.Send(new StoreWorld.Trip { kind = "squad", key = "squad", name = "", delay = .1f, launch = LaunchSquad, failed = () => squadT = 20 }); } }
    }
    // what the E key would do here, if anything
    public static (string text, Action act) Use()
    {
        Deal best = null; float bd = 3.8f; foreach (var d in deals) { if (d.over || d.Prompt == null) continue; float q = D2(d.Man.Pos, G.PlayerPos); if (q < bd + (G.player.InCar ? 1.5f : 0)) { bd = q; best = d; } } if (best != null) return (best.Prompt, best.Press); if (G.player.InCar) return (null, null);
        foreach (var d in drops) if (D2(d.At, G.PlayerPos) < 1.9f && Mathf.Abs(d.At.y - G.PlayerPos.y) < 2) return ($"Press <b>E</b> to take the {d.w.name}", d.Take); return MarketDrone.Use();
    }
}

// A body that somebody else made becomes a person in the street.
public partial class Ped { public static Ped Adopt(HumanBody h) { var p = h.gameObject.AddComponent<Ped>(); p.body = h; p.lookStyle = -1; p.Setup(); p.st = State.Cross; return p; }
    // plain clothes, real badge
    public void TurnCop() { temp = false; cop = true; unit = Unit.Patrol; hp = 100; gun = Gun.Pistol; armed = Armed.On(body); armed.Equip(Gun.Pistol); react = Random.Range(.7f, 1.2f); st = State.Cop; }
}

// Asks for the E key at the very end of the frame, after cabs and doors had their turn.
[DefaultExecutionOrder(310)]
public class MarketHost : MonoBehaviour
{
    static MarketHost me; public static bool takes, ctlE; public static void Ensure() { if (!me && Game.I) me = Game.I.gameObject.AddComponent<MarketHost>(); }
    void LateUpdate()
    {
        takes = false; var G = Game.I; if (!G || !G.started || !G.player || !G.hud || G.paused || G.mapOpen || G.menu || G.busy || G.hud.Talking || G.player.IsDown || G.player.Swimming) { ctlE = false; return; } (string text, Action act) u = default; try { u = MarketWorld.Use(); } catch (Exception x) { Debug.LogException(x); } if (u.act == null) { ctlE = false; return; }
        if (!ctlE && Services.TakesE) return; takes = true; Services.TakesE = true; G.hud.Prompt(u.text); var k = Keyboard.current; bool press = ctlE || k != null && !G.rig.overrideOn && k.eKey.wasPressedThisFrame; ctlE = false; if (press) u.act();
    }
}

// Somewhere to walk to: straight when nothing is in the way, otherwise along the sidewalks.
public class MarketFeet
{
    List<Vector3> path; int i; Vector3 goal; float again, openT; bool open; static float D(Vector3 a, Vector3 b) => MarketWorld.D2(a, b);
    // the corner of a car that has to be rounded on the way, if it stands in between
    static bool Cross(Vector3 a, Vector3 b, float w, float l) { float t0 = 0, t1 = 1, dx = b.x - a.x, dz = b.z - a.z; bool Clip(float p, float q) { if (Mathf.Abs(p) < 1e-5f) return q >= 0; float r = q / p; if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; } else { if (r < t0) return false; if (r < t1) t1 = r; } return true; } return Clip(-dx, a.x + w) && Clip(dx, w - a.x) && Clip(-dz, a.z + l) && Clip(dz, l - a.z) && t1 > t0 + 1e-3f; }
    public static bool Round(Car c, Vector3 from, Vector3 to, out Vector3 via)
    {
        via = to; if (!c) return false; var t = c.transform; Vector3 a = t.InverseTransformPoint(from), b = t.InverseTransformPoint(to); float w = c.halfWidth + .22f, l = c.halfLength + .22f; if (Mathf.Abs(a.x) < w && Mathf.Abs(a.z) < l || !Cross(a, b, w, l)) return false; float W = c.halfWidth + .75f, L = c.halfLength + .75f, best = 1e9f; for (int i = 0; i < 4; i++) { var q = new Vector3((i & 1) * 2 - 1, 0, (i & 2) - 1); q = new Vector3(q.x * W, a.y, q.z * L); if (Cross(a, q, w, l)) continue; float s = new Vector2(a.x - q.x, a.z - q.z).magnitude + new Vector2(b.x - q.x, b.z - q.z).magnitude + (Cross(q, b, w, l) ? 4 : 0); if (new Vector2(a.x - q.x, a.z - q.z).magnitude < .55f) s += 6; if (s < best) { best = s; via = t.TransformPoint(q); via.y = from.y; } }
        return best < 1e8f;
    }
    public void Go(ServiceCrew c, Vector3 to, float sp, float near, float dt, Car car = null)
    {
        if (car && Round(car, c.Pos, to, out var corner)) { path = null; c.Go(corner, sp, .35f); return; }
        float d = D(c.Pos, to); openT -= dt; if (openT <= 0) { openT = .35f; open = d < 42 && Ped.Open(c.Pos, to); } if (open || d < 5) { path = null; c.Go(to, sp, near); return; } again -= dt; if (path == null || again <= 0 || D(goal, to) > 6) { path = World.FootRoute(c.Pos, to); i = 0; goal = to; again = 6; } while (i < path.Count - 1 && D(path[i], c.Pos) < 1.4f) i++; c.Go(path[i], sp, .7f);
    }
}

// A case that lies in the street because whoever carried it could not any more.
public class MarketDrop
{
    public Market.Ware w; public MarketCase box; public float t = 240; bool taken; float openT; public Vector3 At => box ? box.transform.position : Vector3.one * 9999; static Game G => Game.I;
    public bool Tick(float dt) { t -= dt; if (!box) return false; if (taken) { openT += dt; if (openT > .55f && box.goods) { var g = box.Take(); g.SetActive(true); MarketFly.Go(g, () => box ? box.slot.position : g.transform.position, () => MarketHands.On(G.player.body).Right, .4f, () => { w.Give(); }); } if (openT > 7) { Remove(); return false; } return true; } if (t <= 0) { Remove(); return false; } return true; }
    public void Take() { if (taken) return; taken = true; if (box) box.open = true; BodyPose.On(G.player.body).Set(BodyPose.P.Give, 1f); } public void Remove() { if (box) Object.Destroy(box.gameObject); }
}

// One meeting, from the moment somebody is on the way to you until they are gone.
public class Deal
{
    static Game G => Game.I; public readonly Market.Order o; public readonly Market.Seller s; public readonly Market.Ware w; public readonly List<ServiceCrew> men = new List<ServiceCrew>(); public MarketCase box; public MarketUnit unit; public int step; public float t, total; public bool over, gave, opened, testRob; public int trap => o.trap; public Deal(Market.Order ord) { o = ord; w = o.Ware; s = w.seller; }
    readonly MarketFeet feet = new MarketFeet(); Vector3 seenAt; float bestD = 1e9f, lateT, steerA, carryT, carryBest = 1e9f; float waitT, hotT, robT, speakT, crateY; bool told, toldOut, crateUp, barked, cashOn, itemOn, said; Vector3 crateDir, side; int hands; GameObject loose; public ServiceCrew Man => men.Count > 0 ? men[0] : null; static float D2(Vector3 a, Vector3 b) => MarketWorld.D2(a, b);
    MarketCase.Kind Kind => w.armor != null && w.armor.id == "rampart" ? MarketCase.Kind.Flat : w.heavy && (s.style == Market.Style.Suits || s.style == Market.Style.Pair) ? MarketCase.Kind.Crate : s.box; bool Crate => Kind == MarketCase.Kind.Crate && trap <= 0; string Who => trap > 0 ? "Seller" : s.name; MarketHands Hands(ServiceCrew c) => MarketHands.On(c.body);
    void Say(string line) { var m = Man; if (!m) return; if (D2(m.Pos, G.PlayerPos) < 26) G.hud.Say(Who, line); m.body.Talk(1.2f + line.Length * .045f); speakT = 1.1f + line.Length * .052f; }
    bool Spoken(float dt) { speakT -= dt; return speakT <= 0 && !G.hud.Speaking || speakT < -4; }
    // the case comes out of the car (or they had it all along)
    public void TakeBox() { if (box || Kind == MarketCase.Kind.None || trap > 0) return; box = MarketCase.Make(Kind, Market.SHELVES[(int)w.shelf].c); box.Fill(w.Model); var m = Man; box.transform.SetPositionAndRotation(m.Pos + Vector3.up * .8f, m.transform.rotation); var h = Hands(m); h.box = box; h.Set(MarketHands.M.Carry); }

    public void Tick(float dt)
    {
        if (over) return; t += dt; total += dt; var m = Man; if (!m || !m.Ok) { Killed(); return; } seenAt = m.Pos; if (step < 4 && m.Hurt) { Attacked(); return; }
        if (step < 4 && trap <= 0 && Shots(m.Pos)) { Flee(); return; } if (step > 0 && step < 4 && Robbed(dt)) return; if (step < 4 && trap <= 0 && Heat(dt)) return;
        switch (step) { case 0: Arrive(dt); break; case 1: Walk(dt); break; case 2: Talk(dt); break; case 3: Offer(dt); break; case 4: Swap(dt); break; case 5: if (Spoken(dt) || t > 4) Leave(); break; case 6: Demand(dt); break; }
    }
    // out of the car: looks left, looks right, takes the case
    void Arrive(float dt)
    {
        var m = Man; if (Boarding.Active(m.body)) return; var c = unit.car; var rear = ServiceCrew.Floor(c.transform.position - c.transform.forward * (c.halfLength + .75f));
        if (Crate)
        {
            var b = men.Count > 1 ? men[1] : null; if (b && Boarding.Active(b.body)) return; var rr = c.transform.right; m.Go(rear + rr * 1.05f, 2.2f, .45f); if (b) b.Go(rear - rr * 1.05f, 2.2f, .45f); if (!(D2(m.Pos, rear + rr * 1.05f) < .8f && (!b || D2(b.Pos, rear - rr * 1.05f) < .8f)) && t < 9) return; if (!box) { box = MarketCase.Make(MarketCase.Kind.Crate, Market.SHELVES[(int)w.shelf].c); box.Fill(w.Model); crateDir = rr; crateY = .78f; box.transform.position = rear + Vector3.up * crateY; crateUp = true; foreach (var q in men) { q.led = true; var h = Hands(q); h.box = box; h.Set(MarketHands.M.Crate); } Sfx.At(Sfx.DoorClose, c.transform.position, .7f, .7f, 40); } step = 1; t = 0; return;
        }
        if (t < 2.1f) { var f = m.transform.forward; m.Halt(); m.body.LookAt(m.Pos + Vector3.up * 1.6f + Quaternion.Euler(0, t < 1.1f ? -75 : 75, 0) * f * 5); return; } m.body.LookAt(null); if (trap > 0) { step = 1; t = 0; return; }
        m.Go(rear + c.transform.right * .2f, 2f, .7f); if (D2(m.Pos, rear) > 1.2f && t < 8) return; m.Halt(c.transform.position); if (side == Vector3.zero) { side = Vector3.one; t = 2.2f; Sfx.At(Sfx.DoorOpen, c.transform.position, .8f, .85f, 40); BodyPose.On(m.body).Set(BodyPose.P.Give, .9f); } if (t < 3.1f) return; TakeBox(); Sfx.At(Sfx.DoorClose, c.transform.position, .8f, .85f, 40); step = 1; t = 0;
    }
    Vector3 Spot(out float near, out bool inside) { var pc = G.player.InCar ? G.player.car : null; inside = !pc && Homes.Indoors && Homes.At != null; near = pc ? 1.05f : inside ? 1.6f : Crate ? 2.5f : 1.8f; if (inside) { var d = Homes.At.door != Vector3.zero ? Homes.At.door : Homes.At.pos; return ServiceCrew.Floor(d); } return pc ? Services.DoorSpot(pc, 0) : G.PlayerPos; }
    void Walk(float dt)
    {
        var m = Man; waitT += dt; var pc = G.player.InCar ? G.player.car : null; bool moving = pc && pc.rb.linearVelocity.magnitude > 2; float d = D2(m.Pos, G.PlayerPos); var to = Spot(out float near, out bool inside); o.line = unit != null ? "Walking up to you" : d > 25 ? "Coming on foot" : "Almost there";
        if (trap == 1 && !barked && d < 16) { barked = true; Npcs.Bark(m.ped, "kssht ... unit four, stand by ... kssht", new Color(.6f, .8f, 1)); Sfx.At(Sfx.Hiss, m.Pos, .5f, 1.9f, 30); } if (trap > 0 && Oddities.Itch(d)) { }
        if ((waitT > 80 || d > 190) && d > 12 && !inside && !(toldOut && waitT < 130)) { Market.Again(o, "They could not find you", 12); Leave(); return; } if (G.busy || G.player.IsDown || moving) { if (!crateUp) m.Halt(G.PlayerPos); return; }
        if (crateUp) { if (Carry(to, near, dt)) Set(); return; } feet.Go(m, to, d > 16 ? 3.3f : s.style == Market.Style.Lab ? 2.1f : 1.75f, near, dt, unit?.car);
        // no closer for a while: round the next corner when nobody looks, otherwise they wait for you where they are
        if (d < bestD - .5f) { bestD = d; lateT = 0; } else if (d > bestD + 12) bestD = d; else lateT += dt; if (lateT > 8 && d > near + 1.2f) { if (!G.NpcSees(m.Pos) && Npcs.HiddenAny(G.PlayerPos, 5, 18, out var hid, out float hy)) { m.transform.SetPositionAndRotation(hid, Quaternion.Euler(0, hy, 0)); bestD = D2(hid, G.PlayerPos); lateT = 0; } else if (lateT > 13 && d < 26 && !toldOut && !pc) { toldOut = true; waitT = Mathf.Min(waitT, 20); Say(Market.Pick(Market.OUTSIDE)); Market.Tell($"{Who} cannot get closer and is waiting for you."); } }
        if (s.style == Market.Style.Lab && Mathf.Repeat(total, 3.2f) < 1.1f) m.body.LookAt(m.Pos + Vector3.up * 1.6f + m.transform.right * (Mathf.Repeat(total, 6.4f) < 3.2f ? 5 : -5) + m.transform.forward); else m.body.LookAt(d < 9 ? G.PlayerPos + Vector3.up * 1.6f : (Vector3?)null);
        float q = D2(m.Pos, to); if (inside) { if (q < near + .6f || m.Stuck > 3 && q < 6) { m.Halt(G.PlayerPos); if (!toldOut) { toldOut = true; waitT = 0; Say(Market.Pick(Market.OUTSIDE)); Market.Tell($"{Who} is waiting at the door."); } if (waitT > 70) { Market.Again(o, "You did not come out", 20); Leave(); } } return; }
        if (!(q < near + .45f || m.Stuck > 3 && d < 3.4f || toldOut && d < 5 && Ped.Open(m.Pos, to)) || G.menu || G.hud.Talking) return; m.Halt(G.PlayerPos); step = 2; t = 0; o.here = true; said = false;
    }
    // two people with a crate between them
    bool Carry(Vector3 to, float near, float dt)
    {
        if (!box || men.Count < 2 || !men[1] || !men[1].Fit || !men[0].Fit) return true; var pos = box.transform.position; var d = to - pos; d.y = 0; float dist = d.magnitude; if (dist < near || waitT > 60 && dist < 9) return true; d /= Mathf.Max(dist, .01f); float best = -9, ba = 0; if (dist < carryBest - .4f) { carryBest = dist; carryT = 0; } else carryT += dt; if (carryT > 11) { if (dist < 22) return true; carryBest = 1e9f; carryT = 0; } if (unit != null && MarketFeet.Round(unit.car, pos, to, out var corner)) { var dc = corner - pos; dc.y = 0; if (dc.sqrMagnitude > .01f) d = dc.normalized; } foreach (float a in new[] { 0f, 28, -28, 56, -56, 84, -84, 115, -115 }) { var v = Quaternion.AngleAxis(a, Vector3.up) * d; float cl = 2.2f; if (Physics.SphereCast(pos + Vector3.up * .2f - v * .1f, .34f, v, out var h, 2.2f, Ped.SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f) cl = h.distance; float sc = Mathf.Cos(a * Mathf.Deg2Rad) + cl / 2.2f * 1.2f + (a != 0 && steerA * a > 0 ? .22f : 0); if (sc > best) { best = sc; ba = a; } if (a == 0 && cl >= 2.2f) break; } steerA = ba == 0 ? Mathf.MoveTowards(steerA, 0, dt * 30) : ba;
        crateDir = Vector3.RotateTowards(crateDir, Quaternion.AngleAxis(ba, Vector3.up) * d, dt * 1.5f, 0); crateDir.y = 0; crateDir.Normalize(); float sp = 1.35f * Mathf.Clamp01(Vector3.Dot(crateDir, d) + .35f); pos += crateDir * sp * dt; pos.y = Mathf.Lerp(pos.y, ServiceCrew.Floor(pos).y + .60f + Mathf.Sin(total * 7) * .012f, 1 - Mathf.Exp(-dt * 6)); box.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.Cross(crateDir, Vector3.up), Vector3.up)); Place(sp, dt); return false;
    }
    void Place(float sp, float dt)
    {
        float L = box.size.x / 2; for (int i = 0; i < 2 && i < men.Count; i++) { var c = men[i]; if (!c || !c.Ok) continue; float k = i == 0 ? 1 : -1; var at = box.transform.position + crateDir * (k * (L + .36f)); at = ServiceCrew.Floor(at); var q = c.transform.position; c.transform.position = Vector3.MoveTowards(q, at, dt * Mathf.Max(2.4f, sp + 1.2f)); c.Face(crateDir, dt); float v = dt > 0 ? (c.transform.position - q).magnitude / dt : 0; c.body.Locomote(Mathf.Min(v, 2)); Hands(c).at = box.transform.position + crateDir * (k * (L + .05f)) + Vector3.up * (box.size.y * .55f); }
    }
    void Set() { crateUp = false; var p = ServiceCrew.Floor(box.transform.position); box.transform.SetPositionAndRotation(p + Vector3.up * .01f, Face(p)); Sfx.At(Sfx.Fall, p, .8f, .8f, 35); foreach (var c in men) if (c) { c.led = false; Hands(c).Set(MarketHands.M.None); c.Halt(G.PlayerPos); } step = 2; t = 0; o.here = true; said = false; }
    // the customer's side towards you
    Quaternion Face(Vector3 p) { var d = G.PlayerPos - p; d.y = 0; return Quaternion.LookRotation(d.sqrMagnitude > .01f ? d : Vector3.forward); }
    void Talk(float dt)
    {
        var m = Man; m.Halt(G.PlayerPos); Away(); if (over) return; m.body.LookAt(G.PlayerPos + Vector3.up * 1.6f); if (!said) { said = true; Say(Market.Pick(trap > 0 ? Market.TRAPHI : s.hi)); if (trap <= 0) BodyPose.On(m.body).Set(BodyPose.P.Chat, 1.6f); return; } if (t < 1.1f || !Spoken(dt) && t < 7) return;
        if (!opened) { opened = true; t = 1.2f; if (box) { if (!Crate) Hands(m).Set(MarketHands.M.Show); box.open = true; } else if (trap <= 0 && Kind == MarketCase.Kind.None) { Hands(m).Set(MarketHands.M.Palms); loose = new GameObject("offered"); var md = w.Model(loose.transform); if (md) MarketProps.Lay(loose.transform, md.transform, new Vector3(.8f, .4f, .4f)); Game.SetLayer(loose, Game.LFx); } Say(Market.Pick(trap > 0 ? Market.TRAPHI : s.show)); step = 3; waitT = 0; return; }
    }
    // the object of the Quiet One floats above its hands
    void Float() { if (!loose || itemOn) return; var h = Hands(Man); loose.transform.SetPositionAndRotation(h.at + Vector3.up * (.06f + Mathf.Sin(Time.time * 2) * .025f), Quaternion.Euler(0, Time.time * 40, 0)); if (Random.value < Time.deltaTime * 14) Fx.Glow(loose.transform.position + Random.insideUnitSphere * .22f, Vector3.up * .3f, .05f, .6f, new Color(.4f, 1, .65f)); }
    void Away() { float d = D2(Man.Pos, G.PlayerPos); waitT += Time.deltaTime; if (d > 34 || waitT > 70 && d > 7) { if (trap > 0) { Market.Fail(o, "You walked away from it"); Market.Text("Good eyes. That was not one of ours. The next one is on time, we promise."); Market.Like(1); } else { Say(Market.Pick(Market.SULK)); Market.Fail(o, "You let them stand there", 1); } Leave(); } }
    void Offer(float dt) { var m = Man; m.Halt(G.PlayerPos); m.body.LookAt(G.PlayerPos + Vector3.up * 1.6f); Float(); Spoken(dt); Away(); }
    public string Prompt => step == 3 && t > .9f ? trap > 0 ? $"Press <b>E</b> to show the cash  ({Cash(o.price)})" : $"Press <b>E</b> to pay {Cash(o.price)} and take the {w.name}" : step == 6 && trap == 2 && t > .5f ? $"Press <b>E</b> to hand over {Cash(Mathf.Min(G.money, o.price))}      or fight" : null; static string Cash(int n) => "$" + n.ToString("N0");
    public void Press()
    {
        if (step == 6) { Robbers(true); return; } if (step != 3) return; if (trap > 0) { Spring(); return; }
        if (G.money < o.price) { Say(Market.Pick(Market.POOR)); Market.Fail(o, "You came without the cash", 1); Leave(); return; } step = 4; t = 0; cashOn = itemOn = false; if (!G.player.InCar) BodyPose.On(G.player.body).Set(BodyPose.P.Give, 1.1f); Man.Halt(G.PlayerPos);
    }
    Vector3 MyHand() { var p = G.player; return p.InCar ? p.car.transform.position - p.car.transform.right * (p.car.halfWidth + .02f) + p.car.transform.up * .55f + p.car.transform.forward * .1f : MarketHands.On(p.body).Right; }
    void Swap(float dt)
    {
        var m = Man; m.Halt(G.PlayerPos); Float(); if (!G.player.InCar) G.player.Hold(.12f); if (!G.player.InCar) G.player.FaceTo(m.Pos, dt);
        if (!cashOn && t > .4f) { cashOn = true; var c = MarketProps.Cash(); Sfx.At(Sfx.Cash, m.Pos + Vector3.up, .6f, 1, 20); MarketFly.Go(c, MyHand, () => m ? Hands(m).Right : MyHand(), .42f, () => { if (gave) return; gave = true; int pay = Mathf.Min(G.money, o.price); G.money -= pay; PhoneWallet.Note(o.name, -pay); Sfx.Play(Sfx.Cash, .7f); if (Man) Say(Market.Pick(Market.COUNT)); }, .12f, .6f); }
        if (!itemOn && t > 1.7f) { itemOn = true; GameObject g = loose; loose = null; if (!g && box) g = box.Take(); if (!g) g = new GameObject("goods"); g.SetActive(true); var from = g.transform.position; if (!G.player.InCar) BodyPose.On(G.player.body).Set(BodyPose.P.Give, .9f); MarketFly.Go(g, () => from, MyHand, .5f, () => { if (!o.Live) return; w.Give(); Market.Done(o); }, .16f, .9f); }
        if (t < 2.9f) return; if (o.Live) { w.Give(); Market.Done(o); } if (box) box.open = false; if (!Crate && box) Hands(m).Set(MarketHands.M.Carry); else Hands(m).Set(MarketHands.M.None); Say(Market.Pick(s.bye)); step = 5; t = 0;
    }

    // ------------------------------------------------------------------ when it goes wrong
    static bool Shots(Vector3 at) => Time.time - G.player.lastShot < .25f && G.player.lastShot > 0 && D2(G.PlayerPos, at) < 45 || Time.time - MarketWorld.boomT < .4f && D2(MarketWorld.boomAt, at) < 50;
    bool Heat(float dt)
    {
        if (G.wanted > 0) { Say(Market.Pick(Market.HOT)); Market.Again(o, "Too hot. Call me when you are alone.", 18); Market.Text("Too hot. Call me when you are alone."); Leave(); return true; } if (step == 0 || !MarketWorld.PoliceNear(Man.Pos)) { hotT = Mathf.Max(0, hotT - dt); return false; }
        hotT += dt; if (!crateUp) Man.Halt(); if (hotT > 7) { Say(Market.Pick(Market.HOT)); Market.Again(o, "Too hot. Call me when you are alone.", 18); Leave(); return true; } return hotT > .6f && step == 1;
    }
    bool Robbed(float dt)
    {
        var p = G.player; var m = Man; bool aim = !p.InCar && p.Aiming && p.gun != Gun.Fists && !Combat.Def(p.gun).thrown && p.Target && D2(p.transform.position, m.Pos) < 16; if (aim) { aim = false; foreach (var c in men) if (c && c.ped == p.Target) aim = true; } robT = aim ? robT + dt : 0; if (robT < .75f && !testRob) return false; robT = 0; testRob = false;
        if (trap == 1) { Spring(); return true; } if (trap == 2) { Robbers(false); return true; } bool tough = (s.style == Market.Style.Car || s.style == Market.Style.Suits) && Random.value < .35f && !Gfx.testing; if (tough) { Say("Bad idea, friend!"); Throw(false); Market.Fail(o, "They pulled a gun on you"); Market.Anger("You pointed a gun at " + s.name + "."); foreach (var c in men.ToArray()) MarketWorld.Foe(c, Gun.Pistol); men.Clear(); End(); return true; }
        Say(Market.Pick(Market.YIELD)); Throw(true); Market.Fail(o, "You robbed them"); Market.Anger("You robbed " + s.name + "."); foreach (var c in men) if (c && c.Ok) { var q = c.ped; var bp = BodyPose.On(c.body); bp.Set(BodyPose.P.Hands, 3.4f); c.Release(); if (q) { var mind = q.Lead(); mind.Set(Job.Hands); } } men.Clear(); End(); return true;
    }
    // the case is on the ground now
    void Throw(bool yours) { if (crateUp) { crateUp = false; foreach (var c in men) if (c) c.led = false; } foreach (var c in men) if (c && c.body) { var h = c.body.GetComponent<MarketHands>(); if (h) { h.Set(MarketHands.M.None); h.box = null; } } var at = Man ? Man.Pos + (Man.Ok ? Man.transform.forward * .7f : Vector3.zero) : seenAt; if (box) { if (box.kind != MarketCase.Kind.Crate) box.Drop(at); else box.Drop(box.transform.position); box.open = false; MarketWorld.drops.Add(new MarketDrop { w = w, box = box }); box = null; } else if (trap <= 0) { if (loose) Object.Destroy(loose); loose = null; var b = MarketCase.Make(MarketCase.Kind.Parcel, Color.green); b.Fill(w.Model); b.Drop(at); MarketWorld.drops.Add(new MarketDrop { w = w, box = b }); } }
    void Killed() { var m = Man; bool mine = m && m.ped ? m.ped.hurtByPlayer : Time.time - G.player.lastShot < 4; if (trap > 0) { Market.Fail(o, "That was not one of ours"); Others(); End(); return; } if (!gave || o.Live) { Throw(true); Market.Fail(o, mine ? "You killed the courier" : "The courier did not make it"); if (mine) Market.Anger("You killed " + s.name + "'s courier."); else Market.Tell($"Somebody got your courier. If you find the case, it is yours."); } Others(); End(); }
    void Attacked() { var m = Man; bool mine = m.ped && m.ped.hurtByPlayer; if (trap == 1) { Spring(); return; } if (trap == 2) { Robbers(false); return; } if (mine) { Throw(true); Market.Fail(o, "You beat up the courier"); Market.Anger("You hurt " + s.name + "."); Say(Market.Pick(Market.YIELD)); } else { Say(Market.Pick(Market.SCARED)); Market.Again(o, "They got hurt on the way", 25); Drop(); } Others(); End(); }
    void Flee() { Say(Market.Pick(Market.SCARED)); Market.Again(o, "Shots. They ran.", 22); Drop(); Others(); End(); }
    void Drop() { if (crateUp) foreach (var c in men) if (c) c.led = false; crateUp = false; if (box && box.kind == MarketCase.Kind.Crate) Object.Destroy(box.gameObject, 1); else if (box) { } box = null; if (loose) Object.Destroy(loose); loose = null; }
    void Others() { foreach (var c in men) if (c && c.Ok) { var h = c.body.GetComponent<MarketHands>(); if (h && !h.box) h.Set(MarketHands.M.None); c.led = false; var q = c.ped; c.Release(); if (q && !q.Dead) q.Panic(G.PlayerPos, true); } men.Clear(); }
    // the case is full of police
    void Spring()
    {
        if (trap == 1) { Say(Market.Pick(Market.REVEAL)); foreach (var c in men) MarketWorld.Cop(c); if (unit != null) foreach (var c in unit.AllOut()) MarketWorld.Cop(c); men.Clear(); G.AddWanted(2, "UNDERCOVER POLICE"); Market.Fail(o, "It was the police"); Market.Text("That was not one of ours. Somebody reads our mail. No hard feelings, ten percent less hate."); Market.Like(1); End(); return; }
        Say(Market.Pick(Market.WALLET)); step = 6; t = 0; if (unit != null) foreach (var c in unit.AllOut()) men.Add(c); foreach (var c in men) if (c && c.Ok) { c.ped.gun = Gun.Pistol; c.ped.armed = Armed.On(c.body); c.ped.armed.Equip(Gun.Pistol); } Sfx.At(Sfx.Reload, Man.Pos, .8f, 1, 20);
    }
    void Demand(float dt) { foreach (var c in men) if (c && c.Ok && c.Fit) { c.Halt(G.PlayerPos); c.Face(G.PlayerPos - c.Pos, dt); if (c.ped.armed) { c.ped.armed.aimPoint = G.PlayerPos + Vector3.up * 1.2f; c.ped.armed.aiming = !Boarding.Active(c.body); } } bool bad = t > 8 || D2(Man.Pos, G.PlayerPos) > 13 || Time.time - G.player.lastShot < .2f || G.player.Aiming && t > 1.2f; foreach (var c in men) if (!c || c.Hurt) bad = true; if (bad) Robbers(false); }
    void Robbers(bool pay)
    {
        if (pay) { int n = Mathf.Min(G.money, o.price); G.money -= n; PhoneWallet.Note("Robbed at a meeting", -n); var c = MarketProps.Cash(); var m = Man; MarketFly.Go(c, MyHand, () => m ? Hands(m).Right : MyHand(), .4f); Say(Market.Pick(Market.SMART)); Market.Fail(o, "They were robbers"); Market.Text("Those were not ours. We are ashamed. Mostly jealous."); Market.Like(2); foreach (var q in men) if (q && q.Ok && q.ped.armed) { q.ped.armed.aiming = false; q.ped.armed.Equip(Gun.Fists); } if (unit != null) unit.hurry = true; over = true; return; }
        Say(Market.Pick(Market.WRONG)); if (unit != null) foreach (var c in unit.AllOut()) men.Add(c); foreach (var c in men) MarketWorld.Foe(c, Gun.Pistol); men.Clear(); Market.Fail(o, "They were robbers"); End();
    }
    void End() { over = true; men.Clear(); if (loose) Object.Destroy(loose); }
    // done here: back to the car, or away down the street
    public void Leave()
    {
        if (over) return; over = true; if (loose) Object.Destroy(loose); o.here = false; if (crateUp) Set(); if (Crate && box) { Object.Destroy(box.gameObject, 45); foreach (var c in men) if (c) { var h = c.body.GetComponent<MarketHands>(); if (h) { h.box = null; h.Set(MarketHands.M.None); } } box = null; } else if (box) { box.open = false; var h = Hands(Man); h.Set(MarketHands.M.Carry); } foreach (var c in men) if (c && c.Ok) c.body.LookAt(null); if (unit != null) return;
        foreach (var c in men) if (c) { if (s.style == Market.Style.Cloak) { Fx.Blink(c.Pos); Sfx.At(Sfx.Blink, c.Pos, 1, .9f, 80); Object.Destroy(c.gameObject); continue; } var b = box; c.Release(); if (c.ped) c.ped.gameObject.AddComponent<MarketKeep>().box = b; } men.Clear();
    }
    public void Vanish() { over = true; if (box) Object.Destroy(box.gameObject); if (loose) Object.Destroy(loose); foreach (var c in men) if (c) Object.Destroy(c.gameObject); men.Clear(); }
}
// the case goes where its owner goes
public class MarketKeep : MonoBehaviour { public MarketCase box; void OnDestroy() { if (box) Destroy(box.gameObject); } }

// The car of a seller: through the traffic to your kerb, waits while they talk to you, takes them away again.
public class MarketUnit : ServiceUnit
{
    public Market.Order o; public Market.Seller s; public Outfit look; public bool female, hurry; public readonly List<(HumanBody h, int seat)> mates = new List<(HumanBody, int)>(); public Deal deal; float stepT, seekT, lineT; bool gone; readonly List<(ServiceCrew c, int seat)> team = new List<(ServiceCrew, int)>();
    public override Color Dot => PhoneMarket.TEAL; protected override Outfit Dress() => look; protected override string Word => "CAR"; public override string Status => phase == 0 ? ai && ai.Going ? Services.Span(ai.Eta) + " away" : "On the way" : "Here";
    public override void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; hadDriver = true; aboard = 1; hp0 = c.health; if (!ai.Goto(to, false, There)) done = true; }
    protected override void OnThere() { stepT = 0; }
    public void CallOff() { if (phase == 0) Depart(false); else if (deal != null) deal.Leave(); }
    // everybody who is still sitting in it gets out now
    public List<ServiceCrew> AllOut() { var l = new List<ServiceCrew>(); if (car) foreach (var (h, seat) in mates) if (h && h.transform.IsChildOf(car.transform)) { var c = MarketWorld.Out(car, h, seat); if (c) { c.seat = seat; l.Add(c); team.Add((c, seat)); } } mates.Clear(); return l; }
    protected override void Run(float dt)
    {
        stepT += dt; if (o != null && !o.Live && phase == 0) { Depart(false); return; } if (phase == 0)
        {
            if ((lineT -= dt) <= 0) { lineT = .5f; o.line = Status; } seekT -= dt; bool fast = G.player.InCar && G.player.car && G.player.car.rb.linearVelocity.magnitude > 9; if (seekT <= 0 && !fast && D2(G.PlayerPos, spot) > 26) { seekT = 2.5f; var old = spot; spot = G.PlayerPos; if (!ai.Goto(spot, false, There)) spot = old; }
            if (o.trap <= 0 && G.wanted > 0 || Aliens.Active) { if (D2(At, G.PlayerPos) < 160) { Market.Again(o, "Too hot. Call me when you are alone.", 18); Market.Text("Too hot. Call me when you are alone."); Depart(false); return; } } if (t > 150 || D2(G.PlayerPos, At) > 900) { Market.Again(o, "They could not find you", 15); Depart(false); } return;
        }
        if (phase == 2) { Back(dt); return; }
        if (deal == null)
        {
            if (stepT < .7f) return; car.handbrake = true; hadDriver = false; aboard = 0; var m = MarketWorld.Out(car, car.driver, 0); if (!m) { Market.Again(o, "Nobody got out", 10); done = true; return; } m.seat = 0; team.Add((m, 0)); crew.Add(m); deal = new Deal(o) { unit = this }; deal.men.Add(m); if (o.trap <= 0 && mates.Count > 0) foreach (var c in AllOut()) { crew.Add(c); if (s.style == Market.Style.Pair || o.Ware.heavy) deal.men.Add(c); else Guard(c); } MarketWorld.deals.Add(deal); return;
        }
        deal.Tick(dt); if (deal.over) { phase = 2; boardT = 0; foreach (var c in deal.men) if (c && !crew.Contains(c)) crew.Add(c); }
    }
    // the second suit: beside the car, a hand at the ear
    void Guard(ServiceCrew c) { c.Go(car.transform.position + car.transform.right * (car.halfWidth + 1.1f) + car.transform.forward * (car.halfLength - .2f), 1.8f, .4f); BodyPose.On(c.body).Set(BodyPose.P.Call, 60); }
    void Back(float dt)
    {
        boardT += dt; bool all = true; for (int i = team.Count - 1; i >= 0; i--)
        {
            var (c, seat) = team[i]; if (!c) { team.RemoveAt(i); continue; } if (!c.Ok || !crew.Contains(c) && boardT > 1 && c.ped && (c.ped.foe || c.ped.cop)) { team.RemoveAt(i); continue; } if (boardT > 40) { c.Release(); team.RemoveAt(i); continue; } if (!c.Fit) { all = false; continue; } c.led = false; var bp = c.body.GetComponent<BodyPose>(); if (bp && bp.Now != BodyPose.P.None) bp.Set(BodyPose.P.None); var door = Services.DoorSpot(car, seat == 2 ? 3 : seat == 3 ? 2 : seat); float sp = hurry ? 5.4f : boardT > 10 ? 3.6f : 1.9f; if (MarketFeet.Round(car, c.Pos, door, out var corner)) c.Go(corner, sp, .35f); else c.Go(door, sp, .6f);
            if (c.There || D2(c.Pos, door) < .9f || (c.Stuck > 4 || boardT > 24) && (D2(c.Pos, At) < car.halfLength + 2.5f || !G.ServiceInView(c.Pos))) { aboard++; crew.Remove(c); MarketWorld.Seat(car, c, seat); team.RemoveAt(i); } else all = false;
        }
        if (!all) return; if (!gone) { gone = true; boardT = 0; } foreach (var h in car.GetComponentsInChildren<HumanBody>()) if (Boarding.Active(h) && boardT < 5) return; if (car.driver) aboard = Mathf.Max(1, aboard); Depart(false);
    }
    protected override void OnLost() { if (o != null && o.Live && (deal == null || !deal.over)) { if (car && car.playerDriven && deal == null) { Market.Fail(o, "You took the car and the goods"); o.Ware?.Give(); Market.Anger("You stole " + s.name + "'s car."); } else if (deal == null) Market.Again(o, "They had an accident", 20); } if (deal != null && !deal.over) { if (car && !car.dead && car.playerDriven) deal.Leave(); else if (o.Live) { Market.Again(o, "Their car is gone", 20); deal.Leave(); } } foreach (var (h, seat) in mates) if (h) { if (car && !car.dead && !car.burning) { var c = MarketWorld.Out(car, h, seat); if (c) crew.Add(c); } } mates.Clear(); base.OnLost(); }
    public override void Remove() { if (deal != null && !deal.over) deal.Vanish(); foreach (var (c, seat) in team) if (c && !crew.Contains(c)) crew.Add(c); if (o != null && o.Live && o.sent) Market.Again(o, "They lost you", 10); base.Remove(); }
    public override void PlayerDown() { if (deal != null && !deal.over) { Market.Again(o, "You were not well", 25); deal.Leave(); } else if (phase == 0 && !leaving) { Market.Again(o, "You were not well", 25); Depart(false); } }
}

// The people who come when you robbed or killed somebody: they get out with guns in their hands.
public class MarketSquad : ServiceUnit
{
    public readonly List<(HumanBody h, int seat)> mates = new List<(HumanBody, int)>(); float seekT; bool outNow; public override Color Dot => Mathf.Repeat(Time.time * 3, 1) < .5f ? PhoneUI.RED : PhoneMarket.TEAL; protected override Outfit Dress() => Outfit.Random(); protected override string Word => "CAR";
    public override void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; hadDriver = true; aboard = 1; hp0 = c.health; if (!ai.Goto(to, true, There)) done = true; }
    protected override void OnThere() { Storm(); }
    protected override void Run(float dt) { if (outNow) return; seekT -= dt; if (seekT <= 0 && D2(G.PlayerPos, spot) > 18) { seekT = 2; var old = spot; spot = G.PlayerPos; if (!ai.Goto(spot, true, There)) spot = old; } if (!G.player.InCar && D2(At, G.PlayerPos) < 24 && car.rb.linearVelocity.magnitude < 9 || car.health < hp0 - 8 && D2(At, G.PlayerPos) < 60) { Storm(); return; } if (t > 150 || G.busy) Depart(false); }
    void Storm()
    {
        if (outNow) return; outNow = true; car.throttle = 0; car.brakeHold = true; car.handbrake = true; if (Near(60)) G.hud.Say("Neap", Market.Pick(Market.SQUADHI)); var l = new List<ServiceCrew>(); var d = MarketWorld.Out(car, car.driver, 0); if (d) l.Add(d); foreach (var (h, seat) in mates) { var c = MarketWorld.Out(car, h, seat); if (c) l.Add(c); } mates.Clear(); Gun[] g = { Gun.Smg, Gun.Pistol, Gun.Shotgun }; for (int i = 0; i < l.Count; i++) MarketWorld.Foe(l[i], g[i % g.Length]); if (ai) Object.Destroy(ai); car.ai = null; done = true;
    }
    protected override void OnLost() { if (!outNow && car && !car.dead) Storm(); done = true; }
    public override void PlayerDown() { if (!outNow && !leaving) Depart(false); }
}
