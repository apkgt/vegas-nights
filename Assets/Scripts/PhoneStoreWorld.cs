using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The shop's drivers and couriers, and the bodies of your cars. Whatever is bought comes through the real traffic from a street out of
// sight (the same way as a cab). Cars you own are kept as records in Store.garage; here they get a body, are watched, parked and moved.
public static class StoreWorld
{
    public const int LIMO = 180; static Game G => Game.I; static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    public struct Job { public string icon, name, status; public Vector3 at; public bool placed; }
    // something paid for that still has to find its way: kind car, food, guns or limo
    public class Trip { public string kind, key, name, wait; public Store.Owned own; public bool fresh; public Action give; public int paid, tries, rounds, edge = -1; public float delay, len = 1e9f; public Func<int, bool> launch; public Action failed; }      // launch: somebody else's driver sets off from this street
    static readonly List<Trip> trips = new List<Trip>(); static readonly List<Store.Owned> place = new List<Store.Owned>(); static TaxiUnit black; static float watchT, placeT; public static int Delivered;

    // ------------------------------------------------------------------ what is under way
    public static List<Job> Jobs
    {
        get
        {
            var l = new List<Job>(); foreach (var x in trips) if (x.launch == null) l.Add(new Job { icon = x.kind == "food" ? "burger" : x.kind == "guns" ? "box" : "car", name = x.name, status = x.wait ?? "Finding a driver", placed = false });
            foreach (var u in Services.units) if (!u.done && !u.leaving && u.car) { if (u is CarDelivery c) l.Add(new Job { icon = "car", name = c.o.Kind.name, status = c.Status, at = u.car.transform.position, placed = true }); else if (u is StoreCourier s && !s.given && s.trip != null) l.Add(new Job { icon = s.trip.kind == "food" ? "burger" : "box", name = s.trip.name, status = s.Status, at = u.car.transform.position, placed = true }); else if (u == black && !black.Riding) l.Add(new Job { icon = "car", name = "Black car", status = u.Status, at = u.car.transform.position, placed = true }); } return l;
        }
    }
    public static IEnumerable<Trip> Parcels { get { foreach (var x in trips) if (x.kind == "food" || x.kind == "guns") yield return x; foreach (var u in Services.units) if (u is StoreCourier s && !s.given && s.trip != null && !s.done) yield return s.trip; } }
    public static string StatusOf(Store.Owned o) { foreach (var x in trips) if (x.own == o) return x.wait ?? "Finding a driver"; foreach (var u in Services.units) if (u is CarDelivery c && c.o == o && !u.done && u.phase == 0) return c.Status; return null; }
    public static string LimoLine { get { foreach (var x in trips) if (x.kind == "limo") return x.wait ?? "Finding your driver"; if (black != null && !black.done && !black.leaving) return black.Riding ? "You are in it" : "Your car: " + black.Status; return null; } }

    // ------------------------------------------------------------------ orders
    static bool Reachable(Vector3 p) => World.NearestEdge(p, 330, true, 6, out _, out _) >= 0;
    static string Trouble() => Aliens.Active ? "Nobody drives while that thing is up there." : G.wanted >= 3 ? "Too many sirens. Nobody delivers into that." : !Reachable(G.PlayerPos) ? "No road near you. Walk to a street first." : null;
    public static bool CanOrder(out string why) { int n = 0; foreach (var _ in Parcels) n++; why = G.busy ? "Not right now." : n >= 3 ? "Three orders at once is our limit." : Trouble(); return why == null; }
    public static void Courier(string kind, string key, string name, int paid, Action give) => trips.Add(new Trip { kind = kind, key = key, name = name, paid = paid, give = give, delay = 1.2f });
    public static void Send(Trip x) => trips.Add(x); public static void Forget(string kind, string key) => trips.RemoveAll(x => x.kind == kind && x.key == key);
    public static void Bring(Store.Owned o, bool fresh) { o.coming = true; trips.Add(new Trip { kind = "car", name = o.Kind.name, own = o, fresh = fresh, delay = 1 }); }
    public static bool Limo(out string why)
    {
        foreach (var x in trips) if (x.kind == "limo") { why = "One is on its way already."; return false; } if (Services.Cab != null || Services.Active("taxi")) { why = "You have a cab coming already."; return false; } if (G.wanted >= 2) { why = "Not with the police behind you."; return false; } if (G.player.InCar && G.player.Passenger) { why = "You are in a car already."; return false; } why = G.busy ? "Not right now." : Trouble(); if (why != null || !Store.Pay(LIMO, "Rattlesnake Black", out why)) return false; trips.Add(new Trip { kind = "limo", name = "Black car", paid = LIMO, delay = 1 }); return true;
    }
    static void Work(Trip x, float dt)
    {
        x.delay -= dt; if (x.delay > 0) return; if (G.busy || G.hud.Talking) { x.delay = 1.5f; return; } x.wait = Aliens.Active ? "Waits for a clear sky" : G.wanted >= 3 ? "Waits for the sirens to stop" : !Reachable(G.PlayerPos) ? "Waits until you are near a road" : null; if (x.wait != null) { x.delay = 2; x.tries = 0; x.edge = -1; x.len = 1e9f; return; }
        if (x.tries < 16) { x.tries++; Candidate(x); if (x.tries < 16 && !(x.edge >= 0 && x.tries > 6 && x.len < D2(World.edges[x.edge].pa, G.PlayerPos) * 1.4f + 40)) return; } if (x.edge >= 0 && Start(x)) { trips.Remove(x); return; } x.rounds++; x.tries = 0; x.edge = -1; x.len = 1e9f; x.delay = 2; if (x.rounds < 3) return;
        trips.Remove(x); if (x.launch != null) { x.failed?.Invoke(); return; } if (x.own != null) Drop(x.own, x.fresh); else { Store.Refund(x.paid, x.name); Store.Tell($"Nobody can get through to you. {x.name}: your money is back."); }
    }
    // a street out of sight from which the way to the player is short
    static void Candidate(Trip x)
    {
        bool far = x.tries > 9; var to = G.PlayerPos; int e = World.RandomEdgeNear(to, far ? 150 : 115, far ? 380 : 260); if (e < 0) return; float Eye(Vector3 q) => G.cam ? Vector3.Distance(G.cam.transform.position, q) : 999;
        foreach (int k in new[] { e, World.edges[e].rev })
        {
            if (k < 0) continue; var E = World.edges[k]; if (!ServiceRoute.Kerb(E) || E.cls > 4 || E.len < 12) continue; var q = E.At(E.len * .5f) + E.right * E.LaneOffset(E.lanes - 1); if (D2(q, to) < 90 || Eye(q) < 80 || G.ServiceInView(q) && Eye(q) < 240) continue; bool free = true; foreach (var c in Car.all) if (c && (c.transform.position - q).sqrMagnitude < 140) { free = false; break; } if (!free) continue;
            var path = ServiceRoute.Plan(new List<int> { k }, E.len * .5f, 8, to, null, out float tEnd, out bool full); if (path == null || !full) continue; float len = -E.len * .5f + tEnd; for (int i = 0; i < path.Count - 1; i++) len += World.edges[path[i]].len; if (G.ServiceInView(q)) len += 300; if (len < x.len) { x.len = len; x.edge = k; }
        }
    }
    public static CarAI Wheel(Car c, int edge, bool female, Outfit look)
    {
        var E = World.edges[edge]; var ai = c.ai ? c.ai : c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, edge, E.lanes - 1, E.speed); c.handbrake = c.brakeHold = false; if (c.driver && c.driver != G.player.body) { Object.Destroy(c.driver.gameObject); c.driver = null; } c.driverDead = false; c.SetDriver(HumanBody.Create(female, look, c.transform.position, 0)); return ai;
    }
    static bool Start(Trip x)
    {
        if (x.launch != null) return x.launch(x.edge);
        var E = World.edges[x.edge]; int lane = E.lanes - 1; var mid = E.At(E.len * .5f) + E.right * E.LaneOffset(lane); float yaw = Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg; bool female = Random.value < .35f; var look = Outfit.Random();
        if (x.kind == "car")
        {
            var o = x.own; if (o.wreck || !Store.garage.Contains(o)) { o.coming = false; return true; } var c = o.car; if (c && (c.dead || c.Sinking || c.burning || G.player.car == c)) { o.coming = false; return true; }
            if (!c) { c = Body(o, mid, yaw); CarAI.Place(c, x.edge, lane, E.len * .5f); Wheel(c, x.edge, female, look); }
            else if (Seen(c)) { int near = World.NearestEdge(c.transform.position, 70, true, 6, out _, out _); Wheel(c, near >= 0 ? near : x.edge, female, look); }      // somebody might be looking at it: he drives off from where it stands
            else { if (!c.ai && c.rb) c.rb.linearVelocity = Vector3.zero; CarAI.Place(c, x.edge, lane, E.len * .5f); Wheel(c, x.edge, female, look); }
            var u = new CarDelivery { o = o, fresh = x.fresh, female = female, look = look, id = "easygone.car" }; Services.units.Add(u); u.Begin(c, G.PlayerPos, false); if (u.done) { Services.units.Remove(u); Unman(c); return false; } return true;
        }
        if (x.kind == "limo") { if (Services.Cab != null) { Store.Refund(x.paid, x.name); return true; } var c = Car.Spawn(CarType.Suv, mid, yaw, new Color(.02f, .02f, .024f)); CarAI.Place(c, x.edge, lane, E.len * .5f); Wheel(c, x.edge, female, look); var u = new TaxiUnit { id = "taxi" }; Services.units.Add(u); u.Begin(c, G.PlayerPos, false); if (u.done) { Services.units.Remove(u); return false; } black = u; return true; }
        var v = Car.Spawn(x.kind == "guns" ? CarType.Suv : CarType.Sedan, mid, yaw, x.kind == "guns" ? new Color(.05f, .055f, .06f) : Color.HSVToRGB(Random.Range(.02f, .14f), .75f, .85f)); CarAI.Place(v, x.edge, lane, E.len * .5f); Wheel(v, x.edge, female, look); var s = new StoreCourier { trip = x, female = female, look = look, id = "easygone.food" }; Services.units.Add(s); s.Begin(v, G.PlayerPos, false); if (s.done) { Services.units.Remove(s); if (v) { Car.all.Remove(v); Object.Destroy(v.gameObject); } return false; } return true;
    }
    static bool Seen(Car c) => G.cam && (D2(c.transform.position, G.cam.transform.position) < 45 || G.ServiceInView(c.transform.position));
    static void Unman(Car c) { if (!c || c.playerDriven) return; if (c.driver) { Object.Destroy(c.driver.gameObject); c.driver = null; } c.handbrake = true; if (c.ai) c.ai.parked = true; }
    // the car is there: whoever drove it gets out by himself
    public static void Arrived(Store.Owned o, Car c, bool fresh) { o.coming = false; Keep(o); Delivered++; bool far = D2(c.transform.position, G.PlayerPos) > 70; if (far && !Gps.target.HasValue) Gps.Set(c.transform.position); Store.Tell(far ? $"Your {o.Kind.name} is as close to you as the road goes." : fresh ? $"Your {o.Kind.name} is here." : $"Your {o.Kind.name} is back with you."); Bus.Emit("store.delivered", o.Kind.name); if (Phone.IsOpen) PhoneUI.Dirty(); }
    // no driver made it: the car is simply standing at a kerb near by
    public static void Drop(Store.Owned o, bool fresh)
    {
        o.coming = false; var c = o.car; float hl = c ? c.halfLength : 2.4f, hw = c ? c.halfWidth : 1; if (!Kerb(G.PlayerPos, 25, 180, true, hl, hw, c, out var pos, out float yaw, out int e) && !Kerb(G.PlayerPos, 55, 320, false, hl, hw, c, out pos, out yaw, out e)) { if (fresh) { Store.garage.Remove(o); Store.Refund(o.paid, o.Kind.name); if (c && !c.playerDriven) { Car.all.Remove(c); Object.Destroy(c.gameObject); c = o.car = null; } } Store.Tell($"We could not get your {o.Kind.name} to you." + (fresh ? " Your money is back." : "")); if (c) Unman(c); return; }
        Unman(c); if (!c) c = Body(o, pos, yaw); else Move(c, pos, yaw); Park(c, e); Keep(o); Delivered++; Store.Tell($"Your {o.Kind.name} is parked on {Store.Street(pos)}. It is on your GPS."); Gps.Set(pos); Bus.Emit("store.delivered", o.Kind.name);
    }

    // ------------------------------------------------------------------ bodies
    static float Floor(Vector3 p) => Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var h, 8, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : Mathf.Max(0, p.y);
    public static Car Body(Store.Owned o, Vector3 pos, float yaw) { pos.y = Floor(pos) + .05f; var c = Car.Spawn(o.type, pos, yaw, o.paint); c.owned = true; c.handbrake = true; if (o.health < 99) c.health = Mathf.Clamp(o.health, 12, 100); o.car = c; o.lost = 0; return c; }
    static void Move(Car c, Vector3 pos, float yaw) { pos.y = Floor(pos) + .2f; var r = Quaternion.Euler(0, yaw, 0); c.transform.SetPositionAndRotation(pos, r); if (c.rb) { c.rb.position = pos; c.rb.rotation = r; if (!c.rb.isKinematic) c.rb.linearVelocity = c.rb.angularVelocity = Vector3.zero; } }
    // parked on purpose: traffic goes round it
    static void Park(Car c, int edge) { c.handbrake = true; if (edge < 0 || c.playerDriven) return; var ai = c.ai ? c.ai : c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, edge, World.edges[edge].lanes - 1, 10); ai.mode = CarAI.Mode.Goto; ai.arrived = ai.parked = true; }
    static void Keep(Store.Owned o) { if (!o.car) return; o.pos = o.car.transform.position; o.yaw = o.car.transform.eulerAngles.y; o.health = o.car.health; }
    static bool Free(Vector3 p, float yaw, float hl, float hw, Car me, float gap = 0)      // gap: cars may stand this close, side by side
    {
        foreach (var c in Car.all) if (c && c != me) { float r = gap > 0 ? gap : hl + c.halfLength + .7f; if ((c.transform.position - p).sqrMagnitude < r * r) return false; } return !World.Lake(p) && !Physics.CheckBox(new Vector3(p.x, p.y + 1.05f, p.z), new Vector3(hw + (gap > 0 ? 0 : .1f), .55f, hl + (gap > 0 ? 0 : .2f)), Quaternion.Euler(0, yaw, 0), Game.GroundMask | 1 << Game.LProp, QueryTriggerInteraction.Ignore);
    }
    // a place to park at the side of a street
    static bool Kerb(Vector3 p, float rmin, float rmax, bool hidden, float hl, float hw, Car me, out Vector3 pos, out float yaw, out int edge)
    {
        pos = p; yaw = 0; edge = -1; float best = 1e9f; foreach (int i in World.EdgesNear(p, rmax))
        {
            var e = World.edges[i]; if (!ServiceRoute.Kerb(e) || e.cls < 2 || e.len < 24) continue; float off = e.baseOff + e.lanes * e.laneW - hw - .3f, y = Mathf.Atan2(e.dir.x, e.dir.z) * Mathf.Rad2Deg;
            for (float t = 11; t < e.len - 11; t += 9) { var q = e.At(t) + e.right * off; float d = D2(q, p); if (d < rmin || d > rmax) continue; float s = d + Random.value * 14 + (e.cls <= 3 ? 18 : 0); if (s >= best) continue; if (hidden && G.cam && (D2(q, G.cam.transform.position) < 40 || G.ServiceInView(q)) || !Free(q, y, hl, hw, me)) continue; best = s; pos = q; yaw = y; edge = i; }
        }
        return edge >= 0;
    }
    public static bool Taken(Store.Owned o) { if (!o.car) return false; foreach (var p in Ped.all) if (p && !p.Dead && p.rideCar == o.car) return true; return false; }
    // 0 as new, 1 about to burn
    public static float Damage(Store.Owned o) { if (o.wreck) return 1; var c = o.car; float h = c ? c.health : o.health, d = 1 - Mathf.Clamp01(h / 100); if (c && c.dmg) d = Mathf.Max(d, Mathf.Min(.35f, c.dmg.Dents * .006f + c.dmg.Loose * .05f + c.dmg.Broken * .03f)); return d; }
    public static void Repair(Store.Owned o) { o.health = 100; if (o.car) o.car.Repair(); }
    public static void Paint(Store.Owned o, Color c) { o.paint = c; if (o.car) o.car.SetPaint(c); }
    // it belongs to somebody else now
    public static void Sold(Store.Owned o) { var c = o.car; o.car = null; if (!c) return; c.owned = false; if (c.dead || Seen(c)) return; foreach (var p in Ped.all) if (p && p.rideCar == c) return; Car.all.Remove(c); Object.Destroy(c.gameObject); }

    // ------------------------------------------------------------------ a new game, a loaded game
    public static void Reset()
    {
        foreach (var u in Services.units.ToArray()) if (u is CarDelivery || u is StoreCourier) { if (u is StoreCourier s) s.trip = null; u.Remove(); } trips.Clear(); place.Clear(); black = null; Delivered = 0; foreach (var o in Store.garage) { var c = o.car; o.car = null; if (!c || o.rare || c == G.HeroCar) continue; if (G.player && G.player.car == c) { if (G.player.Passenger) G.player.EndRide(); else G.player.ExitCar(true); } Car.all.Remove(c); Object.Destroy(c.gameObject); }
    }
    public static void Loaded()
    {
        place.Clear(); placeT = .4f; if (!G) return; G.StoreFirstCar(); var hero = G.HeroCar; foreach (var o in Store.garage) { if (o.gift && hero && !hero.dead) { o.car = hero; o.wreck = o.sunk = false; hero.owned = true; hero.SetPaint(o.paint); place.Add(o); } else if (!o.wreck) place.Add(o); }
    }
    // the body may be there already (Homes puts back what you parked at home)
    static Car There(Store.Owned o) { foreach (var c in Car.all) { if (!c || !c.owned || c.rare || c.dead || c.type != o.type || c == G.HeroCar || D2(c.transform.position, o.pos) > 9) continue; bool used = false; foreach (var x in Store.garage) if (x.car == c) used = true; if (!used) return c; } return null; }
    // cars stand near your home; without one they are where you left them
    static void Put(Store.Owned o)
    {
        var c = o.car; if (!c && (c = There(o))) { o.car = c; Keep(o); return; } if (c && Homes.Main == null) return; float hl = c ? c.halfLength : o.type == CarType.FireTruck || o.type == CarType.Truck ? 4.2f : 2.5f, hw = c ? c.halfWidth : 1.05f; var home = Homes.Main; Vector3 pos; float yaw; int e = -1;
        if (home != null) { var d = home.door != Vector3.zero ? home.door : home.pos; if (c && (Homes.IsParked(c) || D2(c.transform.position, d) < 150)) return; for (int i = home.slots.Count - 1; i >= 0; i--) { var (sp, sy) = home.slots[i]; if (!Free(sp, sy, hl, hw, c, 2.5f)) continue; if (c) Move(c, sp, sy); else c = Body(o, sp, sy); Keep(o); return; } if (Kerb(d, 5, 130, false, hl, hw, c, out pos, out yaw, out e) || World.RandomParking(d, 0, 160, out pos, out yaw)) { if (c) Move(c, pos, yaw); else c = Body(o, pos, yaw); Park(c, e); Keep(o); return; } }
        if (c) return; bool way = o.moving; o.moving = false; if (way) o.pos = G.PlayerPos; if (!way && World.InBounds(o.pos, 100) && o.pos != Vector3.zero && Free(o.pos, o.yaw, hl, hw, null)) { Park(Body(o, o.pos, o.yaw), -1); Keep(o); return; } var at = World.InBounds(o.pos, 0) && o.pos != Vector3.zero ? o.pos : World.spawn; if (Kerb(at, 0, 160, false, hl, hw, null, out pos, out yaw, out e)) Park(Body(o, pos, yaw), e); else if (World.RandomParking(at, 0, 400, out pos, out yaw)) Body(o, pos, yaw); else if (Kerb(World.spawn, 10, 300, false, hl, hw, null, out pos, out yaw, out e)) Park(Body(o, pos, yaw), e); Keep(o);
    }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; for (int i = trips.Count - 1; i >= 0; i--) if (i < trips.Count) Work(trips[i], dt); if (place.Count > 0 && (placeT -= dt) <= 0) { placeT = .05f; var o = place[0]; place.RemoveAt(0); if (Store.garage.Contains(o)) try { Put(o); } catch (Exception x) { Debug.LogException(x); } } watchT -= dt; if (watchT <= 0) { watchT = .4f; if (place.Count == 0) Watch(.4f); }
    }
    static void Watch(float dt)
    {
        if (black != null && (black.done || black.leaving)) black = null; var hero = G.HeroCar;
        // cars that became yours some other way (Desert Motors, the roadster, the one you came with)
        foreach (var c in Car.all)
        {
            if (!c || !c.owned || c.display || c.dead || c.Sinking || c.tracked) continue; bool known = false; foreach (var o in Store.garage) if (o.car == c) { known = true; break; } if (known) continue; if (c == hero) { var g = Store.garage.Find(o => o.gift); if (g != null) { if (!g.car) { g.car = c; g.wreck = g.sunk = g.coming = false; } continue; } }
            // a car of yours whose body was exchanged (put back at home)
            var lost = Store.garage.Find(o => !o.car && !o.wreck && !o.coming && !o.gift && o.type == c.type && o.rare == c.rare && D2(o.pos, c.transform.position) < 12); if (lost != null) { lost.car = c; lost.lost = 0; continue; }
            Store.garage.Insert(c == hero ? 0 : Store.garage.Count, new Store.Owned { type = c.type, paint = c.paint, paid = c == hero || c.rare ? 0 : Store.Of(c.type).price, car = c, gift = c == hero, rare = c.rare, pos = c.transform.position, yaw = c.transform.eulerAngles.y, health = c.health });
        }
        for (int i = Store.garage.Count - 1; i >= 0; i--)
        {
            var o = Store.garage[i]; var c = o.car; if (o.wreck) continue;
            if (c)
            {
                if (c.dead || c.Sinking) { Wrecked(o, c.Sinking); continue; } if (!c.owned) { Store.garage.RemoveAt(i); continue; } Keep(o); o.paint = c.paint;
                // (the delivery itself went missing: somebody else removed it)
                if (o.coming && StatusOf(o) == null) o.coming = false; continue;
            }
            // its body was tidied away: it is put back when nobody is looking, close to where it was
            o.car = null; if (o.rare) { Store.garage.RemoveAt(i); continue; } if (o.coming) { if (StatusOf(o) == null) o.coming = false; continue; } if (o.gift) { o.wreck = true; continue; } if (D2(o.pos, G.PlayerPos) > 190 || G.ServiceInView(o.pos) && D2(o.pos, G.PlayerPos) < 120) continue; o.lost += dt; if (o.lost < 1) continue; if (Free(o.pos, o.yaw, 2.4f, 1, null)) Body(o, o.pos, o.yaw); else Put(o);
        }
    }
    static void Wrecked(Store.Owned o, bool sunk) { if (o.rare) { Store.garage.Remove(o); return; } Keep(o); o.wreck = true; o.sunk = sunk; o.coming = false; o.car = null; Store.Tell(sunk ? $"Your {o.Kind.name} is swimming. We can have it rebuilt." : $"Your {o.Kind.name} is a wreck. We can have it rebuilt."); }
    // a delivery that was blown up on the way costs you nothing the first time
    public static void Lost(Store.Owned o, bool fresh, bool dead, bool byPlayer)
    {
        o.coming = false; if (!dead) { Keep(o); Store.Tell($"Your driver is gone. The {o.Kind.name} is on {Store.Street(o.At)}."); Gps.Set(o.At); return; } if (!fresh || byPlayer) return; o.wreck = o.sunk = false; o.car = null; o.health = 100; Store.Tell($"Your {o.Kind.name} never made it. We are sending another one."); Bring(o, false);
    }
}

// Your car, brought by somebody: he drives up, gets out, hands you the keys and walks away.
public class CarDelivery : ServiceUnit
{
    public Store.Owned o; public bool fresh, female; public Outfit look; ServiceCrew man; float stepT, seekT; int step; bool told, pulled; public bool OnFoot => step > 0;
    public override Color Dot => Store.ACC; protected override Outfit Dress() => look; protected override string Word => "CAR"; public override string Status => phase == 0 ? ai && ai.Going ? Services.Span(ai.Eta) + " away" : "On the way" : "It is here";
    public override void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; hadDriver = true; aboard = 1; hp0 = c.health; if (!ai.Goto(to, false, There)) done = true; }
    protected override void OnThere() { stepT = 0; StoreWorld.Arrived(o, car, fresh); }
    protected override void Run(float dt)
    {
        stepT += dt; if (phase == 0)
        {
            // where the player is now; if there is no way through, it is left at a kerb
            seekT -= dt; bool fast = G.player.InCar && G.player.car && G.player.car.rb.linearVelocity.magnitude > 9; if (seekT <= 0 && !fast && D2(G.PlayerPos, spot) > 28) { seekT = 2.5f; var old = spot; spot = G.PlayerPos; if (!ai.Goto(spot, false, There)) spot = old; } if (G.wanted >= 4 && !told) { told = true; Say("Driver", "That is a lot of police. I will be quick.", 60); } if ((t > 140 || D2(G.PlayerPos, At) > 800) && Unseen) { done = true; StoreWorld.Drop(o, fresh); return; } if (t > 172 && !pulled) { pulled = true; ai.PullOver(There); } return;
        }
        switch (step)
        {
            case 0: if (stepT < .7f) return; man = car.driver && !car.driverDead ? ServiceCrew.FromDriver(car) : null; hadDriver = false; aboard = 0; car.handbrake = true; step = 1; stepT = 0; if (!man) { Finish(); return; } man.seat = 0; crew.Add(man); break;
            case 1:
                if (!man || !man.Ok || !man.Fit || man.Hurt) { Finish(); return; } bool near = !G.player.InCar && !G.player.IsDown && !G.busy && D2(G.PlayerPos, man.Pos) < 24; if (near && stepT < 10 && man.Stuck < 4) { man.Go(G.PlayerPos, 1.7f, 1.6f); if (D2(man.Pos, G.PlayerPos) > 2.4f) return; BodyPose.On(man.body).Set(BodyPose.P.Give, 1.2f); Sfx.At(Sfx.Chime, man.Pos + Vector3.up, .3f, 1.8f, 14); }
                man.Halt(G.PlayerPos); step = 2; stepT = 0; if (!near) return; switch (Random.Range(0, 5)) { case 0: Say("Driver", "Your keys. I adjusted nothing. Except the seat. And the mirrors."); break; case 1: Say("Driver", "Here you go. She pulls a little to the left. So do I."); break; case 2: Say("Driver", "Sign here. Kidding. Nobody signs anything in this town."); break; case 3: Say("Driver", "Full tank, clean mats, one very small burrito stain."); break; default: Say("Driver", "All yours. I only hit one thing, and it was soft."); break; } break;
            case 2: if (!man || !man.Ok || stepT > 2.6f) Finish(); break;
        }
    }
    void Finish() { done = true; foreach (var c in crew) if (c) c.Release(); crew.Clear(); if (car && !car.playerDriven) { car.handbrake = true; if (ai) ai.parked = true; } }
    protected override void OnLost()
    {
        if (phase > 0) { Finish(); return; } done = true; if (car && car.playerDriven) { o.coming = false; StoreWorld.Delivered++; G.hud.Say("Driver", "Hey! You could have just asked!"); Bus.Emit("store.delivered", o.Kind.name); } else StoreWorld.Lost(o, fresh, !car || car.dead || car.burning || car.Sinking, !fresh); Scatter();
    }
    public override void Remove()
    {
        done = true; foreach (var c in crew) if (c) { if (c.Ok) Object.Destroy(c.gameObject); else c.Release(); } crew.Clear(); if (!car || car.playerDriven) return; if (car.driver) { Object.Destroy(car.driver.gameObject); car.driver = null; } car.handbrake = true; if (car.ai) car.ai.parked = true; if (phase == 0 && o != null) o.coming = false;
    }
}

// Food or a parcel: somebody drives up, walks the last bit, hands it over and drives off again.
public class StoreCourier : ServiceUnit
{
    public StoreWorld.Trip trip; public Outfit look; public bool female, given; ServiceCrew man; GameObject box; float stepT, seekT, waitT; int step; bool called; static Material paper, tape;
    public override Color Dot => Store.GLOW; protected override Outfit Dress() => look; protected override string Word => "DELIVERY CAR"; public override string Status => phase == 0 ? ai && ai.Going ? Services.Span(ai.Eta) + " away" : "On the way" : step < 2 ? "Walking up to you" : "Delivered"; bool Food => trip != null && trip.kind == "food";
    public override void Begin(Car c, Vector3 to, bool isAuto) { car = c; ai = c.ai; spot = to; hadDriver = true; aboard = 1; hp0 = c.health; if (!ai.Goto(to, false, There)) done = true; }
    protected override void OnThere() { stepT = 0; Store.Tell($"{trip?.name ?? "Your order"} is here. Stay where you are."); Sfx.At(Sfx.Honk, At + Vector3.up, .8f, 1.1f, 90); }
    void Parcel()
    {
        var h = man.body.Bone("hand.R"); if (!h) return; if (!paper) { paper = Mats.Lit(new Color(.62f, .43f, .23f), .12f); tape = Mats.Lit(new Color(.95f, .62f, .16f), .35f); } box = new GameObject("parcel"); bool f = Food; var m = new MB(); m.BoxC(Vector3.zero, f ? new Vector3(.24f, .20f, .20f) : new Vector3(.46f, .18f, .26f)); m.Build("box", paper, box.transform, true); var s = new MB(); s.BoxC(Vector3.zero, f ? new Vector3(.05f, .206f, .206f) : new Vector3(.06f, .186f, .266f)); s.Build("tape", tape, box.transform, false); box.transform.SetParent(h, false); box.transform.position = h.position + man.transform.forward * .12f + Vector3.down * .10f; box.transform.rotation = man.transform.rotation;
    }
    void Drop() { if (box) { Object.Destroy(box); box = null; } }
    void Give() { if (given) return; given = true; Drop(); var x = trip; trip = null; if (x == null) return; StoreWorld.Delivered++; try { x.give?.Invoke(); } catch (Exception e) { Debug.LogException(e); } Bus.Emit("store.delivered", x.name); }
    void Back(string line) { if (trip != null && !given) { Store.Refund(trip.paid, trip.name); Store.Tell(line); } trip = null; given = true; }
    protected override void Run(float dt)
    {
        stepT += dt; if (phase == 0)
        {
            seekT -= dt; bool fast = G.player.InCar && G.player.car && G.player.car.rb.linearVelocity.magnitude > 9; if (seekT <= 0 && !fast && D2(G.PlayerPos, spot) > 26) { seekT = 2.5f; var old = spot; spot = G.PlayerPos; if (!ai.Goto(spot, false, There)) spot = old; } if (G.wanted >= 3 && D2(At, G.PlayerPos) < 120 || Aliens.Active) { Back("Your courier saw what is going on and turned round. Your money is back."); Depart(false); return; } if (t > 170 || D2(G.PlayerPos, At) > 900) { Back("Your courier never found you. Your money is back."); Depart(false); } return;
        }
        if (phase == 2) { if (Board(dt)) { if (!car.driver && aboard > 0) { car.SetDriver(HumanBody.Create(female, look, At, 0)); car.driverDead = false; } Depart(false); } return; }
        if (man && (!man.Ok || man.Hurt) && step < 2) { if (man.ped && man.ped.hurtByPlayer) { trip = null; given = true; Store.Tell("You hurt our courier. No delivery, no refund, no love."); } else Back("Your courier got hurt out there. Your money is back."); Drop(); phase = 2; boardT = 0; if (man.Ok) man.ped.Panic(G.PlayerPos, true); return; }
        switch (step)
        {
            case 0: if (stepT < .6f) return; man = car.driver && !car.driverDead ? ServiceCrew.FromDriver(car) : null; hadDriver = false; aboard = 0; car.handbrake = true; if (!man) { Back("Nobody got out. Your money is back."); done = true; return; } man.seat = 0; crew.Add(man); Parcel(); step = 1; stepT = 0; break;
            case 1:
                waitT += dt; float d = D2(man.Pos, G.PlayerPos); var pc = G.player.InCar ? G.player.car : null; bool moving = pc && pc.rb.linearVelocity.magnitude > 2; if ((waitT > 60 || d > 150 && waitT > 8) && (G.player.InCar || d > 14)) { Back(d > 150 ? "You are too far from the road for our courier. Your money is back." : "Your courier waited and left. Your money is back."); Drop(); phase = 2; boardT = 0; return; }
                if (G.busy || G.player.IsDown || moving) { man.Halt(G.PlayerPos); return; } var to = pc ? Services.DoorSpot(pc, 0) : G.PlayerPos; float near = pc ? 1.3f : 1.5f; man.Go(to, d > 14 ? 3.6f : 2f, near); if (!called && d < 12) { called = true; if (Food) Say("Courier", "Somebody order something hot?"); else Say("Courier", "Parcel for you. It is heavier than it looks."); }
                bool there = D2(man.Pos, to) < near + .9f || man.Stuck > 3 && d < 7; if (!there || G.menu || G.hud.Talking) return; man.Halt(G.PlayerPos); BodyPose.On(man.body).Set(BodyPose.P.Give, 1.4f); step = 2; stepT = 0; break;
            case 2:
                man.Halt(G.PlayerPos); if (stepT < .8f) return; if (!given) { bool food = Food; Give(); if (food) switch (Random.Range(0, 4)) { case 0: Say("Courier", "Careful, it is hot. Unlike me, apparently."); break; case 1: Say("Courier", "Enjoy. I only smelled it for nine blocks."); break; case 2: Say("Courier", "That is everything. Napkins cost extra."); break; default: Say("Courier", "Eat it fast. It does not get better."); break; } else switch (Random.Range(0, 3)) { case 0: Say("Courier", "I do not know what is in there and I like it that way."); break; case 1: Say("Courier", "Nice lamp. They always say it is a lamp."); break; default: Say("Courier", "You never saw me. Five stars would be lovely, though."); break; } } if (stepT > 2.2f) { phase = 2; boardT = 0; } break;
        }
    }
    protected override void OnLost() { Drop(); if (trip != null && !given) { if (car && car.playerDriven) { Store.Tell("You took the courier's car. Your order was on the back seat."); Give(); } else Back("Your courier had an accident. Your money is back."); } base.OnLost(); }
    public override void Remove() { Drop(); if (trip != null && !given) Back("Your courier lost you. Your money is back."); base.Remove(); }
    public override void PlayerDown() { if (trip != null && !given) Back("You were not there when the courier came. Your money is back."); Drop(); if (phase == 1) { phase = 2; boardT = 0; } else if (phase == 0 && !leaving) Depart(false); }
}

// The car you begin with is always there when a game starts.
public partial class Game
{
    public void StoreFirstCar() { if (heroCar && !heroCar.dead && !heroCar.Sinking) return; foreach (var c in Car.all) if (c && (c.transform.position - World.heroPos).sqrMagnitude < 30) return; heroCar = Car.Spawn(CarType.Sport, World.heroPos, World.heroYaw, Shops.COLORS[0]); heroCar.owned = true; heroCar.handbrake = true; }
}
