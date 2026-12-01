using System.Collections.Generic;
using UnityEngine;

// Where you can rob somebody. Stores, gas stations, casinos, banks and jewellers move into real shop fronts of the block they are on,
// with a door that is open and a room behind it; where no front is free there is a counter at the door or a booth.
public static partial class Robbery
{
    static Transform root; static readonly List<World.ShopUnit> taken = new List<World.ShopUnit>(); static readonly List<(World.ShopUnit u, float depth)> used = new List<(World.ShopUnit, float)>(); static int walkIns, booths;
    static readonly Color RED = new Color(.75f, .05f, .05f), PINK = new Color(1f, .78f, .84f), ORANGE = new Color(1f, .62f, .3f), GOLD = new Color(1f, .82f, .35f), INK = new Color(.12f, .14f, .2f), CREAM = new Color(.96f, .88f, .64f);

    // builds the rooms: once, after World.Build and before the HUD is made (the store positions it moves are used for map pins)
    static bool built; public static void Build()
    {
        if (built) return; built = true; places.Clear(); RobActor.all.Clear(); LootBag.all.Clear(); Room.all.Clear(); taken.Clear(); used.Clear(); walkIns = booths = 0;
        float t0 = Time.realtimeSinceStartup; root = new GameObject("Robbery").transform; bool kit = Kit.Get("shop_01") != null && Kit.Get("shop_02") != null && Kit.Get("shop_03") != null && Kit.Get("shop_08") != null && Kit.Get("shop_09") != null; Physics.SyncTransforms();
        if (kit)
        {
            Try(() => Bank("Sagebrush Trust", World.spawn)); Try(() => Bank("Ocotillo Savings", new Vector3(1450, 0, 4000))); Try(() => Bank("Meridian & Lark Bank", new Vector3(1500, 0, -1800))); Try(() => Bank("Copper Mesa Bank", new Vector3(700, 0, 2250)));
            Try(() => Jeweller("Halo & Finch", World.spawn + new Vector3(0, 0, 420))); Try(() => Jeweller("The Opal Room", new Vector3(1400, 0, 3850))); Try(() => Jeweller("Kestrel Diamonds", new Vector3(-250, 0, 250)));
        }
        foreach (var s in World.stores.ToArray()) { var st = s; Try(() => Store(st, kit)); }
        for (int i = 0; i < World.fuelStations.Count; i++) { int k = i; Try(() => Gas(World.fuelStations[k], World.fuelDirs[k], kit)); }
        Try(() => World.OpenShops(taken)); Physics.SyncTransforms(); if (!G.GetComponent<CarryBag>()) G.gameObject.AddComponent<CarryBag>();
        Debug.Log($"[ROB] {places.Count} places: {walkIns} walk-in, {booths} counters and booths, {places.FindAll(p => p.kind == RobKind.Bank).Count} banks, {places.FindAll(p => p.kind == RobKind.Gas).Count} gas stations, in {Time.realtimeSinceStartup - t0:0.00} s");
    }
    // a game starts (Modules.Init): everything is open again, nothing in the bag; what was saved is read right after this
    public static void Init() { inited = true; Try(Fresh); }
    static void Fresh()
    {
        Build(); if (job != null) { job.Abort("busy"); job = null; } phone.Clear(); haul.Clear(); told.Clear(); waiting.Clear(); hot = total = jobsDone = best = 0; scene = null; sceneT = 0; prompt = null; hold = -1; lastGun = Gun.Fists; wasBusy = false; vanT = 60;
        foreach (var p in places.ToArray()) { if (p.kind == RobKind.Van) continue; p.clerkGone = p.tillEmpty = p.alarmed = false; p.cooldown = 0; p.share = 1; Empty(p); if (p.tape) Object.Destroy(p.tape); if (p.room != null) p.room.Mend(); BankReset(p); } foreach (var b in LootBag.all.ToArray()) if (b) Object.Destroy(b.gameObject); if (van != null) { var c = van.car; if (c && !c.playerDriven) { Car.all.Remove(c); Object.Destroy(c.gameObject); } EndVan(); vanT = 60; } atmHurt.Clear(); GunMods.Reset(); Hook();
    }
    // the way to a bank that is open (story, map)
    public static Vector3? NearestBank(Vector3 from) { RobPlace best = null; float bd = 1e9f; foreach (var p in places) { if (p.kind != RobKind.Bank) continue; float d = Flat(p.pos, from) + p.cooldown * 100; if (d < bd) { bd = d; best = p; } } return best == null ? (Vector3?)null : new Vector3(best.door.x, World.CURB, best.door.z); }
    // standing at the counter inside counts as being at the store (its own position is the door)
    public static bool AtCounter(StoreSpot s, Vector3 p) { var q = PlaceOf(s); if (q == null || q.room == null || !q.room.WalkIn) return false; var c = s.kind == StoreKind.Casino ? q.room.P("play") : q.spot; float x = p.x - c.x, z = p.z - c.z, r = s.kind == StoreKind.Casino ? 3 : 1.9f; return x * x + z * z < r * r && Mathf.Abs(p.y - c.y) < 2; }
    static void Try(System.Action a) { try { a(); } catch (System.Exception x) { Debug.LogException(x); } }
    static string Title(string s) => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());

    // ------------------------------------------------------------------ finding a shop front
    static bool Clash(World.ShopUnit u, float depth)
    {
        foreach (var (v, d) in used)
        {
            if (v == u) return true; if ((v.pos - u.pos).sqrMagnitude > 32 * 32) continue; for (int i = -3; i <= 3; i++) { for (float z = .3f; z < d; z += .9f) if (World.InRoom(v.pos + v.dir * (v.w * .16f * i) - v.nrm * z, u, depth)) return true; for (float z = .3f; z < depth; z += .9f) if (World.InRoom(u.pos + u.dir * (u.w * .16f * i) - u.nrm * z, v, d)) return true; }
        }
        return false;
    }
    static readonly int[] PLAIN = { 8, 9, 11, 1, 7 };      // kinds without tables in front
    static World.ShopUnit Front(Vector3 at, float maxD, float depth, float doorX, bool street = false, bool plain = false)
    {
        var l = new List<(float d, World.ShopUnit u)>(); foreach (int id in World.Near(World.shopGrid, at, maxD)) { var u = World.shopUnits[id]; if (u.off || u.pos.y > .06f || !World.InBounds(u.pos, -20)) continue; float d = Flat(u.pos, at); if (d > maxD) continue; if (plain && System.Array.IndexOf(PLAIN, u.kind) < 0) d += 70; l.Add((d, u)); }
        l.Sort((a, b) => a.d.CompareTo(b.d)); int n = 0;
        foreach (var (d, u) in l) { if (++n > 260) break; if (Clash(u, depth) || street && World.NearestEdge(u.pos + u.nrm * 9, 22, true, 4, out _, out _) < 0 || !World.FrontClear(u, doorX * u.w / 8f) || !World.RoomFits(u, depth)) continue; return u; }
        return null;
    }
    static Room Open(World.ShopUnit u, string kind, string name, Color ink, string tint = "PaintRed") { var k = RoomKind.Get(kind, tint); var r = k.Build(u.pos, Quaternion.LookRotation(-u.nrm), u.w / 8f, name, ink, root); r.unit = u; u.off = true; taken.Add(u); used.Add((u, k.depth)); walkIns++; return r; }
    static RobPlace Add(RobKind kind, string name, Room r, StoreSpot s = null)
    {
        var p = new RobPlace { kind = kind, name = name, room = r, store = s, value = Most(kind), clerkPos = r.P("clerk"), clerkYaw = r.Yaw("clerk"), till = r.P("till"), spot = r.P("spot"), door = r.P("door"), Out = r.Out }; p.pos = p.spot; places.Add(p); return p;
    }
    static float Depth(string id) => RoomKind.Get(id).depth;

    // ------------------------------------------------------------------ the kinds
    static void Store(StoreSpot s, bool kit)
    {
        switch (s.kind)
        {
            case StoreKind.Mart: if (!kit || !Walk(s, RobKind.Mart, "MART", 75, 2.36f, "24/7 MART", RED)) Counter(s, RobKind.Mart, "PaintRed"); break;
            case StoreKind.Clothes: if (!kit || !Walk(s, RobKind.Clothes, "CLOTHES", 75, 0, "THREADS", PINK)) Counter(s, RobKind.Clothes, "PaintBlack"); break;
            case StoreKind.Guns: if (!kit || !Walk(s, RobKind.Guns, "GUNS", 80, 0, "SILVER STATE ARMS", ORANGE)) Counter(s, RobKind.Guns, "WoodDark"); break;
            case StoreKind.Dealer: Counter(s, RobKind.Dealer, "PaintBlue"); break;
            case StoreKind.Casino: Casino(s, kit); break;
            case StoreKind.Paint: PaintBooth(s); break;
        }
    }
    // the store moves into a shop front close by; its own big sign goes along if that is more than next door
    static bool Walk(StoreSpot s, RobKind kind, string plan, float maxD, float doorX, string sign, Color ink)
    {
        var u = Front(s.pos, maxD, Depth(plan), doorX, false, kind == RobKind.Guns); if (u == null) return false; var old = s.pos; var r = Open(u, plan, sign, ink); Add(kind, s.name, r, s); AtDoor(s, r);
        if (Flat(old, u.pos) > 18) { var sg = World.SignNear(sign, old, 9); if (sg) sg.SetPositionAndRotation(u.pos + u.nrm * .3f + Vector3.up * 5.3f, Quaternion.LookRotation(-u.nrm)); } return true;
    }
    static void AtDoor(StoreSpot s, Room r) { var d = r.P("door") + r.Out * -.25f; s.pos = new Vector3(d.x, World.CURB, d.z); s.radius = 1.35f; }
    static void Counter(StoreSpot s, RobKind kind, string tint)
    {
        if (!World.StoreDoor(s.pos, out var door, out var outw)) return; var rot = Quaternion.LookRotation(-outw); var rt = rot * Vector3.right; var k = RoomKind.Get("COUNTER", tint); var at = door; bool ok = false;
        foreach (float off in new[] { 0f, -4.1f, 1.6f, -5.7f }) { at = door + rt * off; var c = at + rt * 2.05f + outw * 1.1f + Vector3.up * .78f; if (Physics.CheckBox(c, new Vector3(1f, .35f, .4f), rot, Game.GroundMask, QueryTriggerInteraction.Ignore) || Props.Taken(c, 1.1f) || World.Lake(c)) continue; ok = true; break; }
        if (!ok) return; var r = k.Build(new Vector3(at.x, 0, at.z), rot, 1, kind == RobKind.Dealer ? "CASH OFFICE" : "PAY HERE", Color.white, root); booths++; Add(kind, s.name, r, s);
    }
    // space for a booth: nothing built, no street, no furniture. fwd looks from the front into the booth.
    static bool BoothFits(Vector3 at, Vector3 fwd, float w, float d)
    {
        var rot = Quaternion.LookRotation(fwd); var c = at + fwd * (d * .5f); if (!World.InBounds(c, -10)) return false; var rt = rot * Vector3.right; foreach (float x in new[] { -.5f, 0, .5f }) foreach (float z in new[] { -.55f, .5f, 1f }) if (!World.ClearSpot(at + rt * (x * w) + fwd * (z * d), .5f, .5f)) return false;
        return !Physics.CheckBox(c + Vector3.up * 1.6f, new Vector3(w * .5f + .2f, 1.2f, d * .5f + .5f), rot, Game.GroundMask, QueryTriggerInteraction.Ignore) && !Props.Taken(c, 2.2f) && !Props.Taken(at - fwd * 1.1f, .9f);
    }
    static Room Booth(Vector3 at, Vector3 fwd, string plan, string tint, string name, Color ink) { var k = RoomKind.Get(plan, tint); booths++; return k.Build(new Vector3(at.x, 0, at.z), Quaternion.LookRotation(fwd), 1, name, ink, root); }
    static void Casino(StoreSpot s, bool kit)
    {
        var u = kit ? Front(s.pos, 150, Depth("CASINO"), 0) : null; if (u != null) { var r = Open(u, "CASINO", s.name, GOLD); Add(RobKind.Casino, s.name, r, s); AtDoor(s, r); RoomKind.Sign(r.t, new Vector3(0, 2.88f, 5.58f), 3.2f, .5f, "CASHIER", GOLD); return; }
        for (float rad = 4; rad < 22; rad += 2) for (int i = 0; i < 20; i++) { float a = i * Mathf.PI * 2 / 20; var dir = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); var at = new Vector3(s.pos.x, 0, s.pos.z) + dir * rad; if (!BoothFits(at, dir, 4.4f, 2.5f)) continue; Add(RobKind.Casino, s.name, Booth(at, dir, "CAGE", "PaintRed", "CASHIER", GOLD), s); return; }
    }
    static void PaintBooth(StoreSpot s)
    {
        int e = World.NearestEdge(s.pos, 14, true, 4, out float t, out _); if (e < 0) return; var E = World.edges[e]; float sd = Vector3.Dot(s.pos - E.At(t), E.right) >= 0 ? 1 : -1;
        foreach (float off in new[] { 0f, 6f, -6f, 12f, -12f, 19f, -19f }) foreach (float back in new[] { 4.6f, 6.5f, 9f }) { var at = E.At(Mathf.Clamp(t + off, 2, Mathf.Max(2, E.len - 2))) + E.right * sd * (E.halfW + back); at.y = 0; if (!BoothFits(at, E.right * sd, 3.2f, 2.3f)) continue; Add(RobKind.Paint, s.name, Booth(at, E.right * sd, "BOOTH", "PaintOrange", "PAINT & GO", Color.white), s); return; }
    }
    static void Gas(Vector3 mid, Vector3 along, bool kit)
    {
        string brand = World.FuelName(mid, out _), name = Title(brand); foreach (var p in places) if (p.kind == RobKind.Mart && p.room != null && p.room.WalkIn && Flat(p.pos, mid) < 46) { p.kind = RobKind.Gas; p.name = name + " Mart"; p.value = Most(RobKind.Gas); return; }
        var u = kit ? Front(mid, 56, Depth("MART"), 2.36f) : null; if (u != null) { var r = Open(u, "MART", brand + " MART", RED); var s = new StoreSpot { kind = StoreKind.Mart, name = name + " Mart" }; Add(RobKind.Gas, s.name, r, s); AtDoor(s, r); World.stores.Add(s); return; }
        string tint = brand.StartsWith("JACK") ? "PaintBlue" : brand.StartsWith("OASIS") ? "PaintGreen" : "PaintRed"; mid.y = 0; var side = Vector3.Cross(Vector3.up, along);
        for (float rad = 9; rad < 26; rad += 1.5f) for (int i = 0; i < 24; i++) { float a = (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * Mathf.PI * 2 / 24; var dir = (side * Mathf.Cos(a) + along * Mathf.Sin(a)).normalized; var at = mid + dir * rad; if (!BoothFits(at, dir, 3.2f, 2.3f)) continue; Add(RobKind.Gas, name, Booth(at, dir, "BOOTH", tint, brand, Color.white)); return; }
    }
    static void Bank(string name, Vector3 at)
    {
        var u = Front(at, 900, Depth("BANK"), 0, true, true) ?? Front(at, 900, Depth("BANK"), 0); if (u == null) { Debug.LogWarning("[ROB] no room for " + name); return; } var r = Open(u, "BANK", name, INK); var p = Add(RobKind.Bank, name, r); p.pos = r.P("spot"); RoomKind.Sign(r.t, new Vector3(-1.2f, 2.95f, 6.49f), 3.4f, .42f, name.ToUpper(), new Color(.95f, .86f, .6f));
        places.Add(new RobPlace { kind = RobKind.Atm, name = name + " ATM", pos = r.P("atm"), value = Most(RobKind.Atm), Out = r.Out, till = r.P("atm") - r.Out * .6f + Vector3.up * 1.2f });
    }
    static void Jeweller(string name, Vector3 at) { var u = Front(at, 700, Depth("JEWEL"), 0, true, true) ?? Front(at, 700, Depth("JEWEL"), 0); if (u == null) return; var r = Open(u, "JEWEL", name, CREAM); Add(RobKind.Jeweller, name, r); }

    // the real weapon models on the rack and in the glass counter, while you are close enough to see them
    static readonly Dictionary<RobPlace, GameObject> racks = new Dictionary<RobPlace, GameObject>(); static float rackT;
    static void Racks(float dt)
    {
        rackT -= dt; if (rackT > 0) return; rackT = .6f;
        foreach (var p in places)
        {
            if (p.kind != RobKind.Guns || p.room == null || !p.room.WalkIn) continue; bool on = p.Near(G.PlayerPos, racks.ContainsKey(p) ? 64 : 48); if (!on && racks.TryGetValue(p, out var g)) { Object.Destroy(g); racks.Remove(p); } if (!on || racks.ContainsKey(p)) continue; var root2 = new GameObject("gun rack"); root2.transform.SetParent(p.room.go.transform.parent, false); racks[p] = root2;
            Gun[] wall = { Gun.Rifle, Gun.Shotgun, Gun.Rifle, Gun.Smg, Gun.Shotgun, Gun.Launcher, Gun.Smg, Gun.Rifle }, glass = { Gun.Pistol, Gun.Pistol, Gun.Smg, Gun.Pistol, Gun.Pistol }; int gone = p.Closed ? 3 : 0;
            void Hang(string mark, int i, Gun gun, bool flat) { var m = Combat.Model(Combat.Def(gun).model, root2.transform); if (!m) return; m.transform.SetPositionAndRotation(p.room.P(mark) + (flat ? Vector3.up * .03f : Vector3.zero), p.room.t.rotation * Quaternion.Euler(0, flat ? 78 + i * 9 : 90, 0) * (flat ? Quaternion.Euler(0, 0, 88) : Quaternion.identity)); }
            for (int i = gone; i < wall.Length; i++) if (p.room.Has("rack" + i)) Hang("rack" + i, i, wall[i], false); for (int i = gone; i < glass.Length; i++) if (p.room.Has("gun" + i)) Hang("gun" + i, i, glass[i], true);
        }
    }

    // ------------------------------------------------------------------ more guards; guns from the gun store
    public static void Reinforce(RobPlace p, int n)
    {
        for (int i = 0; i < n; i++)
        {
            Vector3 best = Vector3.zero; bool ok = false; for (int k = 0; k < 14 && !ok; k++) { best = p.door + p.Out * Random.Range(6f, 20f) + Vector3.Cross(Vector3.up, p.Out) * Random.Range(-18f, 18f); best.y = Physics.Raycast(new Vector3(best.x, 4, best.z), Vector3.down, out var g, 8, Game.GroundMask, QueryTriggerInteraction.Ignore) ? g.point.y : 0; if (best.y > .6f || Physics.CheckCapsule(best + Vector3.up * .5f, best + Vector3.up * 1.5f, .35f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) continue; ok = k > 8 || !G.RobInView(best); }
            if (!ok) continue; var a = RobActor.Spawn(p, RobActor.Role.Guard, best, Random.Range(0, 360f)); if (!a) continue; a.gun = Random.value < .4f ? Gun.Smg : Gun.Pistol; p.people.Add(a); a.Draw(a.gun);
        }
    }
    public static List<Gun> GunPick() { var l = new List<Gun> { Gun.Pistol, Gun.Smg, Gun.Shotgun, Gun.Rifle }; int n = Random.Range(2, 4); while (l.Count > n) l.RemoveAt(Random.Range(0, l.Count)); return l; }
    public static void GiveGuns() { var l = GunPick(); foreach (var g in l) G.player.Give(g, Combat.Def(g).mag * 2); Sfx.Play(Sfx.Reload, .7f); G.hud.Toast($"GRABBED {l.Count} GUNS", new Color(1f, .72f, .35f)); }
}
public partial class Game { public bool RobInView(Vector3 p) => InView(p); }
