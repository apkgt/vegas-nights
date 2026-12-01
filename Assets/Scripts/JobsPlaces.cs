using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Where a job is: the room, yard or stand, the notice board, where the boss stands, where the company car is parked.
public class JobPlace
{
    public string id; public HomeBody body; public Vector3 pos, board, boss, car; public float bossYaw, carYaw; public int n; public bool room, lot, pal, met; public Ped mate; public Person mateWho;
    public bool Has(string m) => body.Has(m); public int Count(string m) => body.Count(m); public Vector3 P(string m, int i = 0) => body.P(m, i); public float Yaw(string m, int i = 0) => body.Yaw(m, i);
    public Vector3 Out => Has("out") ? P("out") : board; public Vector3 In => Has("in") ? P("in") : board;
}

// Puts the places up in the city (once, after the homes have taken their shop fronts), shows the furniture when you come near, and keeps the
// boss and a colleague there during opening hours.
public static class JobPlaces
{
    class Spec { public string id, kind, sign; public Vector3 at; public float reach = 1300, w = 15.6f, d = 13.4f, door; public Action<Deco> plan; public Color ink = Color.white; public string[] jobs; public int n; }
    static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } static readonly Dictionary<string, JobPlace> places = new Dictionary<string, JobPlace>(); static bool built; static Transform root; public static int Rooms, Lots, Stands;
    static Spec R(string id, string sign, Vector3 at, float depth, float door, Action<Deco> plan, Color ink) => new Spec { id = id, kind = "room", sign = sign, at = at, d = depth, door = door, plan = plan, ink = ink };
    static Spec L(string id, string sign, Vector3 at, float w, float d, Action<Deco> plan, Color ink) => new Spec { id = id, kind = "lot", sign = sign, at = at, w = w, d = d, plan = plan, ink = ink };
    static Spec T(string id, string sign, Vector3 at, char kind, Color ink) => new Spec { id = id, kind = "stand", sign = sign, at = at, w = 3.2f, d = 2, plan = d => JobPlans.Stand(d, kind), ink = ink };
    static List<Spec> Specs()
    {
        var sp = World.spawn; Vector3 casino = sp, hotel = sp + new Vector3(0, 0, -400); float b = 1e9f, b2 = 1e9f; foreach (var s in World.stores) if (s.kind == StoreKind.Casino) { float d = (s.pos - sp).sqrMagnitude; if (d < b) { b2 = b; hotel = casino; b = d; casino = s.pos; } else if (d < b2) { b2 = d; hotel = s.pos; } } var shore = sp; { var l = World.LakeShore(sp, 1.6f, 40, 3); if (l.Count > 0) shore = l[l.Count / 2]; } Color Y = new Color(1, .84f, .35f), K = new Color(.08f, .09f, .1f), W = new Color(.97f, .95f, .9f), P = new Color(1, .5f, .7f), G2 = new Color(.6f, 1, .7f);
        return new List<Spec> {
            R("bar", "THE CROOKED STRAW", new Vector3(700, 0, 2250), JobPlans.BarD, 2.6f, JobPlans.Bar, P), R("till", "QUAIL CORNER MARKET", sp + new Vector3(500, 0, 500), JobPlans.MarketD, -2.4f, JobPlans.Market, W), R("dealer", "THE PAPER ACE", new Vector3(1500, 0, 3900), JobPlans.CardsD, -2.5f, JobPlans.Cards, Y), R("pizza", "MAMA LAVA", new Vector3(650, 0, 1250), JobPlans.PizzaD, 2.2f, JobPlans.Pizza, Y), R("waiter", "CACTUS & CANDLE", new Vector3(1400, 0, 3500), JobPlans.DinerD, 2.4f, JobPlans.Diner, Y),
            R("photo", "THE DAILY DUNE", new Vector3(900, 0, 2500), JobPlans.OfficeD, -2.4f, d => JobPlans.Office(d, "stucco:b9c4cc", "kit:PaintBlack", "paint:e6e8ea", "wood:oak", true), W), R("guard", "HAWK & LANTERN", new Vector3(1500, 0, -1800), JobPlans.OfficeD, -2.4f, d => JobPlans.Office(d, "stucco:2f3640", "kit:PaintBlue", "paint:cfd4da", "floor:concrete", false), new Color(.6f, .8f, 1)),
            L("cab", "DUST DEVIL CABS", sp + new Vector3(900, 0, 200), 15.6f, 13.4f, d => JobPlans.Depot(d, "stucco:e0b83a", "kit:PaintBlack", 'c'), Y), L("parcel", "TUMBLEWEED PARCEL", sp + new Vector3(-900, 0, 900), 15.6f, 13.4f, d => JobPlans.Depot(d, "stucco:8a6a48", "wood:dark", 'p'), Y), L("trash", "CITY WORKS", sp + new Vector3(1500, 0, 1500), 15.6f, 13.4f, d => JobPlans.Depot(d, "stucco:8fa08a", "kit:PaintGreen", 'g', true), G2), L("tow", "HOOK & CROOK TOWING", sp + new Vector3(-1300, 0, -700), 15.6f, 13.4f, d => JobPlans.Depot(d, "stucco:a35a3a", "kit:PaintBlack", 't'), Y),
            L("fix", "GREASY ANGEL GARAGE", sp + new Vector3(1200, 0, -900), 15.6f, 13.6f, JobPlans.Garage, K), L("build", "PLUMB & LEVEL", new Vector3(1900, 0, 2900), 17.6f, 16.2f, JobPlans.Site, K),
            T("valet", "VALET", casino, 'v', W), T("limo", "VELVET MILE", hotel, 'l', Y), T("life", "BLUE WHISTLE", shore, 's', new Color(.1f, .2f, .5f)), T("medic", "FIRST AID", World.hospital, 'm', new Color(.8f, .1f, .1f)) };
    }
    // the second job at a yard, and stands named differently
    static string Home(string job) => job == "clean" ? "trash" : job;

    public static void Raise()
    {
        if (built) return; built = true; float t0 = Time.realtimeSinceStartup; places.Clear(); Rooms = Lots = Stands = 0; root = new GameObject("Work").transform; Physics.SyncTransforms();
        foreach (var s in Specs()) try { Put(s); } catch (Exception x) { Debug.LogException(x); }
        try { if (Rooms > 0) Robbery.OpenAgain(); } catch (Exception x) { Debug.LogException(x); } Physics.SyncTransforms(); Debug.Log($"[JOBS] {places.Count} places: {Rooms} rooms, {Lots} yards, {Stands} stands in {Time.realtimeSinceStartup - t0:0.00} s");
    }
    static void Put(Spec s)
    {
        HomeBody b = null; bool room = false, lot = false; if (s.kind == "room") { var u = Robbery.HomeFront(s.at, s.reach, s.d + .15f, s.door); if (u != null) { var d = new Deco(70 + s.id.Length); s.plan(d); b = new HomeBody(d, u.pos, Quaternion.LookRotation(-u.nrm), u.w / 8f, s.d + .15f, s.sign, root); room = true; Rooms++; } }
        if (b == null && s.kind != "stand") { float w = s.kind == "room" ? 8.6f : s.w, dep = s.kind == "room" ? s.d + .6f : s.d; foreach (float far in new[] { s.reach, s.reach * 2 }) if (World.FindLot(s.at, far, w, dep, 1.2f, Mathf.Min(6.5f, w * .45f), out var at, out var into)) { var d = new Deco(90 + s.id.Length); s.plan(d); b = new HomeBody(d, at, Quaternion.LookRotation(into), 1, 0, s.sign, root); lot = true; Lots++; break; } }
        if (b == null && s.kind == "stand" && Pavement(s, out var p, out var look)) { var d = new Deco(50 + s.id.Length); s.plan(d); b = new HomeBody(d, p, Quaternion.LookRotation(-look), 1, 0, s.sign, root); Stands++; }
        if (b == null) { Debug.LogWarning("[JOBS] no place for " + s.id); return; } b.room.kind.lights.AddRange(b.d.lights); foreach (var m in b.d.marks) if (m.name == "sign") b.room.signs.Add(RoomKind.Sign(b.t, m.p, s.kind == "stand" ? 1.9f : s.kind == "room" ? 5.6f : 4.2f, s.kind == "stand" ? .22f : .62f, s.sign, s.ink, m.yaw).transform.parent.gameObject); else if (m.name == "wanted") b.room.signs.Add(RoomKind.Sign(b.t, m.p, .62f, .3f, "HELP WANTED", new Color(.55f, .06f, .05f), m.yaw).transform.parent.gameObject);
        var q = new JobPlace { id = s.id, body = b, room = room, lot = lot }; Fill(q); places[s.id] = q;
    }
    static void Fill(JobPlace q)
    {
        var b = q.body; int n = Mathf.Min(q.n, Mathf.Max(0, b.Count("read") - 1)), k = Mathf.Min(q.n, Mathf.Max(0, b.Count("boss") - 1)); q.board = b.P("read", n); q.boss = b.P("boss", k); q.bossYaw = b.Yaw("boss", k); q.pos = b.Has("out") ? b.P("out") : q.board; q.pos.y = World.CURB; if (q.lot && b.Has("car")) { q.car = b.P("car", Mathf.Min(q.n, b.Count("car") - 1)); q.carYaw = b.Yaw("car", Mathf.Min(q.n, b.Count("car") - 1)); } else { var not = new List<Vector3>(); World.FindParking(q.pos, 70, not, out q.car, out q.carYaw); }
    }
    // a stand on the pavement: the back to the houses, the front to the road, nothing in the way
    static bool Pavement(Spec s, out Vector3 p, out Vector3 look)
    {
        p = s.at; look = Vector3.forward; if (s.id == "life") { var c = Vector3.zero; bool lake = World.NearestArea(2, s.at, 900, out var shore, out c); p = s.at; p.y = World.CURB; var v = lake ? Flat(shore - p) : Vector3.forward; if (v.magnitude < .3f) v = Flat(c - p); look = v.normalized; for (int i = 0; i < 12; i++) { var q = p + Vector3.Cross(Vector3.up, look) * ((i + 1) / 2 * (i % 2 == 0 ? 4 : -4)) - look * 1.2f; if (!World.Lake(q) && !Physics.CheckBox(q + Vector3.up * 1.6f, new Vector3(1.3f, 1.2f, 1.2f), Quaternion.LookRotation(look), Game.GroundMask, QueryTriggerInteraction.Ignore) && !Props.Taken(q, 1)) { p = q; return true; } } return true; }
        for (int ring = 0; ring < 14; ring++) for (int i = 0; i < 8; i++)
            {
                var a = s.at + Quaternion.Euler(0, i * 45 + ring * 13, 0) * Vector3.forward * (ring * 6); if (!World.SnapToWalk(a, 30, out int w, out float ss)) continue; var q = World.walks[w].Eval(ss, out var tan); q.y = World.CURB; var away = World.FromRoad(q); foreach (float o in new[] { 1.9f, 1.2f, .6f }) { var z = q + away * o; if (World.Built(z) || World.Lake(z) || World.OnRoad(z.x, z.z) || Props.Taken(z, 1.4f) || Physics.CheckBox(z + Vector3.up * 1.5f, new Vector3(1.7f, 1.1f, .9f), Quaternion.LookRotation(away), Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; p = z; look = -away; return true; }
            }
        if (World.SnapToWalk(s.at, 400, out int w2, out float s2)) { p = World.walks[w2].Eval(s2, out _); p.y = World.CURB; look = -World.FromRoad(p); return true; } return false;
    }

    // ------------------------------------------------------------------ a game starts: which job is where
    public static void Build(List<Jobs.Job> jobs)
    {
        Raise(); foreach (var j in jobs.ToArray()) { if (!places.TryGetValue(Home(j.id), out var q)) { Debug.LogWarning("[JOBS] " + j.id + " has no place"); jobs.Remove(j); continue; } if (j.id == "clean") { var two = new JobPlace { id = j.id, body = q.body, room = q.room, lot = q.lot, n = 1 }; Fill(two); places[j.id] = two; q = two; } j.place = q; j.pos = q.pos; }
    }
    public static void Clear() { foreach (var j in Jobs.All) { if (j.person != null && j.person.ped) Object.Destroy(j.person.ped.gameObject); if (j.person != null) j.person.ped = null; if (j.place != null && j.place.mate) Object.Destroy(j.place.mate.gameObject); } Goal(null); }
    public static void Goal(Vector3? p) { if (p == null) Friends.Drop("job.goal"); else Friends.Put("job.goal", "Work", p.Value, Jobs.COL, "W", true); }

    // ------------------------------------------------------------------ every frame
    static float lookT, peopleT;
    public static void Tick(float dt)
    {
        var c = G.cam.transform.position; lookT -= dt; bool look = lookT <= 0; if (look) lookT = .25f; foreach (var q in places.Values) { var b = q.body; if (look) { float d = (b.t.position - c).magnitude; if (d < 76) b.Show(true); else if (d > 100 && b.On) { b.Show(false); if (b.room.Broken) b.room.Mend(); } } if (b.On && !b.Ready) b.Step(3); }
        peopleT -= dt; if (peopleT <= 0) { peopleT = .4f; foreach (var j in Jobs.All) { if (j.place == null) continue; Staff(j); } } foreach (var j in Jobs.All) { if (j.person != null && j.person.Alive) Stand(j.person.ped, j.place.boss, j.place.bossYaw, dt); var q = j.place; if (q == null || !q.mate || q.mate.Dead || q.n > 0 || Jobs.shift != null && Jobs.shift.Own(q.mate)) continue; Stand(q.mate, q.P("mate"), q.Yaw("mate"), dt); if (!q.met && Flat(q.mate.transform.position - G.PlayerPos).magnitude < 3.2f && !G.player.InCar && !G.hud.Speaking) { q.met = true; Npcs.Bark(q.mate, Jobs.Pick(q.pal ? Jobs.PALS : Jobs.MATES)); } }
    }
    static void Staff(Jobs.Job j)
    {
        var q = j.place; float d = Flat(q.boss - G.PlayerPos).magnitude; bool open = Jobs.always || j.OpenAt(G.timeOfDay) || j.m.interview > 0 && Jobs.Now > j.m.interview - 1.2f || j.m.slot > 0 && Jobs.Now > j.m.slot - 1.2f || Jobs.Working == j; if (j.person == null) Make(j); var p = j.person.ped;
        if (p && p.Dead) { if (p.DeadFor > 20 && d > 40) { Object.Destroy(p.gameObject); j.person.ped = null; } return; }
        if (!p && d < 62 && open && Aliens_Off && d > 2.2f) { p = Ped.SpawnPerson(j.person, q.boss, q.bossYaw); p.mind.Set(global::Job.Scene); } else if (p && (d > 110 || !open && d > 14 && !G.NpcSees(p.transform.position)) && Talk.ped != p) { Object.Destroy(p.gameObject); j.person.ped = null; }
        if (!q.Has("mate") || q.n > 0) return; if (!q.mate && d < 55 && open && (d > 9 || !G.NpcSees(q.P("mate")))) { if (q.mateWho == null) { var pals = Npcs.people.FindAll(x => x.friend && !x.dead && !x.story && !x.enemy && !x.Alive && !Friends.Busy(x)); if (pals.Count > 0 && Random.value < .15f) { q.mateWho = pals[Random.Range(0, pals.Count)]; q.pal = true; } } if (q.mateWho != null && (q.mateWho.dead || q.mateWho.Alive)) q.mateWho = null; if (q.mateWho == null) { var keep = Random.state; Random.InitState(j.seed + 7); q.mateWho = Npcs.Roll(j.seed % 2 == 0); Random.state = keep; q.mateWho.look.shirt = Outfit.Hex(j.shirt ?? "444444"); if (j.pants != null) q.mateWho.look.pants = Outfit.Hex(j.pants); q.mateWho.job = j.title.ToLower(); q.mateWho.named = true; } q.mate = Ped.SpawnPerson(q.mateWho, q.P("mate"), q.Yaw("mate")); q.mate.mind.Set(global::Job.Scene); if (Random.value < .5f && !q.pal) BodyPose.On(q.mate.body).Set(BodyPose.P.Text, 12); } else if (q.mate && (d > 100 || !open && d > 14 && !G.NpcSees(q.mate.transform.position)) && !(Jobs.shift != null && Jobs.shift.Own(q.mate)) && Talk.ped != q.mate) { Object.Destroy(q.mate.gameObject); q.mate = null; }
    }
    static bool Aliens_Off => !Aliens.Active;
    static void Make(Jobs.Job j)
    {
        var keep = Random.state; Random.InitState(j.seed); var q = Npcs.Roll(j.bossF); Random.state = keep; q.id = "boss." + j.id; q.name = j.boss; q.nature = j.nature; q.named = q.story = q.essential = true; q.job = "runs " + j.employer; q.age = Mathf.Clamp(q.age, 32, 62); q.mood = 4; q.style = -1; j.person = q;
    }
    // stays where it belongs, turns to you when you come close
    static void Stand(Ped p, Vector3 at, float yaw, float dt)
    {
        if (p.Down || p.Dead || p.st == Ped.State.Ride || p.st == Ped.State.Panic || Talk.ped == p) return; if (p.mind == null) p.Lead().Set(global::Job.Scene); if (p.mind.job == global::Job.Go) return; if (p.mind.job != global::Job.Scene) { if (p.mind.job == global::Job.Stand || p.mind.job == global::Job.Leave) p.mind.Set(global::Job.Scene); else return; } float d = Flat(p.transform.position - at).magnitude; if (d > 1.1f && d < 60) { p.mind.GoTo(at, 1.4f, () => { if (p.mind != null) p.mind.Set(global::Job.Scene); }, .35f); return; } p.Halt(); float me = Flat(G.PlayerPos - p.transform.position).magnitude; p.Turn(me < 4.5f && !G.player.InCar ? G.PlayerPos : p.transform.position + Quaternion.Euler(0, yaw, 0) * Vector3.forward, dt); p.mind.gaze = me < 6 && !G.player.InCar ? G.PlayerPos + Vector3.up * 1.6f : (Vector3?)null;
    }
}
