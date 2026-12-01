using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// One place to live. pos: the door, for the map; door: where somebody stands in front of it; doorYaw: the way they look when they go in.
public class Home
{
    public string id, name, area, text; public int price, beds; public Vector3 pos, door; public float doorYaw; public bool owned;
    // for the phone: this texture is there at once and gets its real picture a moment after somebody asked for it the first time
    Texture2D pic; public Texture2D picture => pic ? pic : pic = Homes.Frame(this);
    public HomeBody body, lobby; public int safe, snacks = Homes.SNACKS; public float snackT; public readonly List<GameObject> sale = new List<GameObject>(), marked = new List<GameObject>(); public readonly List<(Vector3 pos, float yaw)> slots = new List<(Vector3, float)>(); public Vector4[] rooms, terrace;
    public bool Roof => lobby != null; public HomeBody Entry => lobby ?? body; public int Worth => Mathf.RoundToInt(price * .8f / 100f) * 100;
}

// Places to live: nine rooms, flats and houses all over the city, bought on the phone or at the door, walked into like any shop.
// Other parts: HomesPlans/HomesDeco (what they look like), HomesBuild (putting them up), HomesSites (where), HomesLife (living there),
// HomesMedia (TV and radio), HudHomes (prompt and map).
public static partial class Homes
{
    public static readonly List<Home> all = new List<Home>(); public static bool quiet; public static Home Main;      // where you live: wake up there, the partner may live there too
    public const int SNACKS = 4; static Game G => Game.I; static Transform root; static bool built;
    // the home you are standing in, whoever owns it; in one of your own; with a roof over your head
    public static Home At { get; private set; } public static bool Indoors { get; private set; } public static bool Inside => At != null && At.owned;

    class Plot { public string id, name, sign, text, number; public int kind, price, beds = 1; public Vector3 at, view; public float reach, depth, doorX, w, d, h0, h1, lift, back; public System.Action<Deco> plan; public Vector4[] rooms, terrace; public string ext, trim; public Color ink = new Color(1f, .88f, .62f); }
    static Vector4[] R(params float[] v) { var l = new Vector4[v.Length / 4]; for (int i = 0; i < l.Length; i++) l[i] = new Vector4(v[i * 4], v[i * 4 + 1], v[i * 4 + 2], v[i * 4 + 3]); return l; }
    static readonly Plot[] PLOTS = {
        new Plot { id = "motel", name = "Dusty Palm Motel", sign = "DUSTY PALM MOTEL", number = "7", text = "Room 7, for good. One bed, one hot plate, and a neon sign that never sleeps.", price = 14500, at = new Vector3(-1750, 0, -1500), reach = 1200, depth = 6.6f, doorX = 1.9f, plan = HomePlans.Motel, rooms = R(-3.9f, 3.9f, .12f, 6.5f), ink = new Color(1f, .45f, .72f) },
        new Plot { id = "studio", name = "Foundry Studio", sign = "FOUNDRY STUDIO", number = "114", text = "A brick workshop turned into one big room. Leather sofa, black kitchen, downtown at the door.", price = 68000, at = new Vector3(1500, 0, 3900), reach = 1200, depth = 8.75f, doorX = -2.8f, plan = HomePlans.Studio, rooms = R(-3.9f, 3.9f, .12f, 8.6f) },
        new Plot { id = "loft", name = "Marigold Loft", sign = "MARIGOLD LOFT", number = "32", text = "Painters lived here and left the light on. Easels included, in the middle of the Arts District.", price = 112000, at = new Vector3(700, 0, 2250), reach = 1200, depth = 8.75f, doorX = 2.8f, plan = HomePlans.Loft, rooms = R(-3.9f, 3.9f, .12f, 8.6f), ink = new Color(1f, .78f, .35f) },
        new Plot { id = "larkspur", name = "Larkspur Place 1A", sign = "LARKSPUR PLACE", number = "1A", text = "Two rooms, a real kitchen and a dressing room on a quiet street in Paradise.", price = 185000, at = new Vector3(1500, 0, -1800), reach = 1200, depth = 10.95f, doorX = 2.8f, plan = d => HomePlans.Flat(d, false), rooms = R(-3.9f, 3.9f, .12f, 10.8f) },
        new Plot { id = "saffron", name = "Saffron Court 5", sign = "SAFFRON COURT", number = "5", text = "Walnut floors, a marble counter and a striped awning. North end, a short walk to the Strip.", price = 236000, at = new Vector3(650, 0, 1250), reach = 1200, depth = 10.95f, doorX = 2.8f, plan = d => HomePlans.Flat(d, true), rooms = R(-3.9f, 3.9f, .12f, 10.8f), ink = new Color(.98f, .95f, .88f) },
        new Plot { id = "juniper", kind = 1, name = "Juniper House", sign = "JUNIPER HOUSE", number = "218", text = "A house of your own: driveway, garage for two, garden with a hot tub and a grill.", price = 415000, at = new Vector3(2650, 0, 2370), reach = 900, w = 21, d = 19.5f, plan = d => HomePlans.House(d, false), rooms = R(-8.3f, 3.3f, 6.2f, 14.8f, 3.5f, 9.5f, 6.8f, 13.2f), ink = new Color(.95f, .9f, .8f) },
        new Plot { id = "sandstone", kind = 1, name = "Sandstone House", sign = "SANDSTONE HOUSE", number = "47", text = "The same plan, the better finish: walnut, leather, marble. Two cars inside, two on the drive.", price = 568000, at = new Vector3(-1520, 0, 1280), reach = 1100, w = 21, d = 19.5f, plan = d => HomePlans.House(d, true), rooms = R(-8.3f, 3.3f, 6.2f, 14.8f, 3.5f, 9.5f, 6.8f, 13.2f), ink = new Color(.95f, .9f, .8f) },
        new Plot { id = "cobalt", kind = 2, name = "Cobalt Sky Loft", sign = "COBALT SKY", number = "R", text = "On the roof, above downtown. Take the lift up to your own terrace.", price = 890000, at = new Vector3(1500, 0, 3900), reach = 900, w = 15.2f, d = 15.2f, h0 = 18, h1 = 110, lift = 3.4f, back = 8, view = new Vector3(1750, 0, 4400), plan = HomePlans.Sky, ext = "stucco:2f4664", trim = "kit:StoneLight", rooms = R(-6.4f, 6.4f, -1.1f, 6.2f), terrace = R(-7.4f, 7.4f, -8, -1.1f), ink = new Color(.72f, .86f, 1f) },
        new Plot { id = "halcyon", kind = 2, name = "The Halcyon Penthouse", sign = "THE HALCYON", number = "PH", text = "The top of the Strip: glass on three sides, pool table, bar, piano, hot tub. Nobody looks down on you.", price = 1950000, at = new Vector3(-600, 0, -2300), reach = 900, w = 22.5f, d = 18.8f, h0 = 70, h1 = 200, lift = 3.6f, back = 9, view = new Vector3(-450, 0, -1700), plan = HomePlans.Pent, ext = "kit:StoneDark", trim = "kit:StoneLight", rooms = R(-10, 10, -1.1f, 9), terrace = R(-11, 11, -9, -1.1f), ink = new Color(1f, .86f, .52f) } };

    // drawing starts with the program, on other threads, so it is done long before the city stands
    static Task<Deco>[] drawn;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] static void Early() { HomeArt.Start(); if (drawn != null) return; drawn = new Task<Deco>[PLOTS.Length]; for (int i = 0; i < PLOTS.Length; i++) { var q = PLOTS[i]; int s = 40 + i; drawn[i] = Task.Run(() => { var d = new Deco(s); q.plan(d); return d; }); } }
    // ------------------------------------------------------------------ building them: once, after the robberies have taken their shop fronts and before the HUD is made
    public static void Build()
    {
        if (built) return; built = true; float t0 = Time.realtimeSinceStartup; Early(); all.Clear(); root = new GameObject("Homes").transform; Physics.SyncTransforms();
        for (int i = 0; i < PLOTS.Length; i++) try { Place(PLOTS[i], drawn[i].Result); drawn[i] = null; } catch (System.Exception x) { Debug.LogException(x); }
        try { Robbery.OpenAgain(); } catch (System.Exception x) { Debug.LogException(x); } HomeMats.Tick(.5f); Physics.SyncTransforms();
        Debug.Log($"[HOMES] {all.Count} of {PLOTS.Length} homes in {Time.realtimeSinceStartup - t0:0.00} s: " + string.Join(", ", all.ConvertAll(h => $"{h.id} ({h.pos.x:0}, {h.pos.z:0})")));
    }
    static void Place(Plot p, Deco d)
    {
        var h = new Home { id = p.id, name = p.name, text = p.text, price = p.price, beds = p.beds, rooms = p.rooms, terrace = p.terrace }; var taken = new List<Vector3>(); foreach (var o in all) foreach (var s in o.slots) taken.Add(s.pos);
        if (p.kind == 0)
        {
            var u = Robbery.HomeFront(p.at, p.reach, p.depth, p.doorX); if (u == null) { Debug.LogWarning("[HOMES] no front for " + p.id); return; } h.body = new HomeBody(d, u.pos, Quaternion.LookRotation(-u.nrm), u.w / 8f, p.depth, p.name, root);
        }
        else if (p.kind == 1) { if (!World.FindLot(p.at, p.reach, p.w, p.d, 3.9f, 9.1f, out var at, out var into)) { Debug.LogWarning("[HOMES] no lot for " + p.id); return; } h.body = new HomeBody(d, at, Quaternion.LookRotation(into), 1, 0, p.name, root); for (int i = 0; i < h.body.Count("slot"); i++) h.slots.Add((h.body.P("slot", i), h.body.Yaw("slot", i))); foreach (var m in d.marks) if (m.name.StartsWith("plant ")) { string n = m.name.Substring(6); Props.Add(n, h.body.t.TransformPoint(m.p), m.yaw, n == "palm_fan" ? .62f : n.StartsWith("tree") ? .7f : .95f); } }
        else
        {
            if (!World.FindRoof(p.at, p.reach, p.h0, p.h1, p.w, p.d, p.view, out var at, out var outw, out var u)) { Debug.LogWarning("[HOMES] no roof for " + p.id); return; } var rot = Quaternion.LookRotation(-outw); h.body = new HomeBody(d, at - outw * (1.5f + p.back) + Vector3.up * p.lift, rot, 1, 0, p.name, root);
            var ld = new Deco(9); HomePlans.Lobby(ld, p.ext, p.trim); h.lobby = new HomeBody(ld, u.pos, Quaternion.LookRotation(-u.nrm), u.w / 8f, 0, p.name + " door", root); Robbery.HomeDoor(u);
        }
        var e = h.Entry; var f = e.P("front"); h.pos = new Vector3(f.x, World.CURB, f.z); var o2 = e.P("out"); h.door = new Vector3(o2.x, World.CURB, o2.z); h.doorYaw = e.t.eulerAngles.y; World.Location(h.door, out var dist); h.area = dist;
        if (h.slots.Count == 0) { World.FindParking(h.door, 80, taken, out var sp, out var sy); h.slots.Add((sp, sy)); }
        Boards(h, p); all.Add(h); Show(h);
    }
    static Material white;
    static void Boards(Home h, Plot p)
    {
        var e = h.Entry; foreach (var m in e.d.marks) { if (m.name == "sign") Lit(e, RoomKind.Sign(e.t, m.p, p.kind == 1 ? 3.2f : 4.2f, p.kind == 1 ? .3f : .5f, p.sign, p.ink, m.yaw)); if (m.name == "number") Lit(e, RoomKind.Sign(e.t, m.p + new Vector3(0, 0, -.012f), .6f, .26f, p.number, p.kind == 1 ? new Color(.2f, .16f, .12f) : new Color(.96f, .93f, .86f), m.yaw)); }
        if (!white) white = Mats.Lit(new Color(.93f, .92f, .89f), .3f); Vector3 f = Vector3.zero; foreach (var m in e.d.marks) if (m.name == "front") f = m.p; var b = new GameObject("for sale"); b.transform.SetParent(e.t, false); b.transform.localPosition = f + new Vector3(0, 1.5f, p.kind == 2 ? -.2f : -.17f); var mb = new MB(); mb.BoxC(Vector3.zero, new Vector3(.84f, .46f, .02f)); mb.Build("board", white, b.transform, false);
        RoomKind.Sign(b.transform, new Vector3(0, .09f, -.014f), .78f, .24f, "FOR SALE", new Color(.75f, .05f, .05f)); RoomKind.Sign(b.transform, new Vector3(0, -.12f, -.014f), .78f, .18f, "$" + h.price.ToString("N0"), new Color(.1f, .1f, .12f)); h.sale.Add(b);
        if (p.kind != 1) foreach (var s in h.slots) { var t = RoomKind.Sign(root, Vector3.zero, 2.6f, .5f, "RESERVED", new Color(.95f, .93f, .85f)); var g = t.transform.parent.gameObject; g.transform.SetPositionAndRotation(s.pos + Vector3.up * .025f, Quaternion.Euler(90, s.yaw, 0)); h.marked.Add(g); }
    }
    static void Lit(HomeBody b, UnityEngine.UI.Text t) => b.room.signs.Add(t.transform.parent.gameObject);
    static void Show(Home h) { foreach (var s in h.sale) if (s) s.SetActive(!h.owned); foreach (var s in h.marked) if (s) s.SetActive(h.owned); }
    public static Home Get(string id) => all.Find(h => h.id == id);

    // ------------------------------------------------------------------ a game starts (Modules.Init), what was saved is read right after this
    public static void Init()
    {
        Build(); CloseMenu(); Main = null; At = null; Indoors = hid = was = busyWas = offer = accepted = false; scene = false; foreach (var k in kept.ToArray()) if (k.car && k.car != G.HeroCar && !k.car.rare) { if (G.player && G.player.car == k.car) G.player.ExitCar(true); Car.all.Remove(k.car); Object.Destroy(k.car.gameObject); } kept.Clear(); outfits.Clear(); worn = false;
        foreach (var h in all) { h.owned = false; h.safe = 0; h.snacks = SNACKS; h.snackT = 0; Show(h); foreach (var b in new[] { h.body, h.lobby }) if (b != null) { foreach (var d in b.doors) d.Snap(false); foreach (var v in b.tvs) v.Set(false); b.room.Mend(); } } StopRadio();
        Save.writing -= Write; Save.writing += Write; Save.reading -= Read; Save.reading += Read; Bus.on -= OnBus; Bus.on += OnBus;
    }
    static void OnBus(string e, object a) { if (e == "store.bought" && a is string s && Outfits.Exists(o => o.name == s)) outfits.Add(s); }

    // ------------------------------------------------------------------ buying and selling
    public static bool Buy(Home h, out string why)
    {
        if (h == null || h.body == null) { why = "That place is gone."; return false; } if (h.owned) { why = "It is already yours."; return false; } int hp = quiet ? Promo.Price(h.price) : Promo.Cash(h.price); if (G.money < hp) { why = $"You need ${hp - G.money:N0} more."; return false; }
        G.money -= hp; if (hp < h.price) Promo.Use(); h.owned = true; h.snacks = SNACKS; if (Main == null) Main = h; Show(h); why = "The keys are yours. Welcome home."; Sfx.Play(Sfx.Cash); Sfx.Play(Sfx.Jackpot, .35f); if (quiet) G.hud.Toast("YOUR NEW HOME", MINT); else G.hud.Big("YOUR NEW HOME", new Color(.55f, .95f, .75f), 2.8f); Notify.Push(h.name, h.slots.Count > 1 ? "The keys are yours. Park your cars in the garage or on the drive." : "The keys are yours. There is a reserved parking space close by.", MINT); Bus.Emit("home.bought", h); G.HomeSave(); return true;
    }
    public static bool Sell(Home h)
    {
        if (h == null || !h.owned || scene) return false; Clear(h); if (At == h) StepOut(h); h.owned = false; G.money += h.Worth + h.safe; if (h.safe > 0) Notify.Push(h.name, $"${h.safe:N0} from the safe came along.", MINT); h.safe = 0; kept.RemoveAll(k => k.home == h); if (Main == h) Main = all.Find(x => x.owned); Show(h); Sfx.Play(Sfx.Cash); G.hud.Toast($"SOLD  +${h.Worth:N0}", MINT); Bus.Emit("home.sold", h); G.HomeSave(); return true;
    }
    // cars in the garage are put out on the drive before the doors are locked
    static void Clear(Home h)
    {
        if (h.slots.Count < 4) return; var used = new List<Vector3>(); foreach (var c in Car.all) if (c && !c.dead && Flat(c.transform.position, h.slots[2].pos) < 12 && h.body.Local(c.transform.position).z < 6.4f) used.Add(c.transform.position); float back = 0; foreach (var c in Car.all.ToArray()) { if (!c || c.dead || !In(h.rooms, h.body.Local(c.transform.position))) continue; Vector3 p = Vector3.zero; float yaw = 0; bool ok = false; for (int i = 2; i < 4 && !ok; i++) { p = h.slots[i].pos; yaw = h.slots[i].yaw; ok = !used.Exists(q => Flat(q, p) < 4); } if (!ok) { back += 5.6f; p = h.slots[2].pos - h.body.t.forward * (3 + back); yaw = h.slots[2].yaw; } used.Add(p); c.transform.SetPositionAndRotation(p + Vector3.up * .15f, Quaternion.Euler(0, yaw, 0)); c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = c.rb.angularVelocity = Vector3.zero; }
    }
    static void StepOut(Home h) { if (!G.player.InCar) { G.player.Teleport(h.door + Vector3.up * .05f, h.doorYaw + 180); G.rig.yaw = h.doorYaw + 180; } At = null; Indoors = false; }
    // where somebody can stand at home ("sofa", "bed", "in"): for a partner who lives with you
    public static (Vector3 pos, float yaw)? Mark(string n) { var h = At != null && At.owned ? At : Main; if (h == null || h.body == null || !h.body.Has(n)) return null; return (h.body.P(n), h.body.Yaw(n) + (n == "sofa" ? 180 : 0)); }
    static readonly Color MINT = new Color(.55f, .95f, .75f), WARM = new Color(1f, .82f, .48f);

    // ------------------------------------------------------------------ every frame (Modules.Tick)
    static float errT; public static string prompt;
    public static void Tick(float dt) { try { Frame(dt); } catch (System.Exception x) { if (Time.unscaledTime > errT) { errT = Time.unscaledTime + 3; Debug.LogException(x); } } }
    static void Frame(float dt)
    {
        if (!G || !G.started || !G.player || !G.cam) return; prompt = null; Keys(); Where(); Near(dt); Doors(dt); Cool(dt); Park(dt); Wake(); Pictures(dt); RadioTick(dt); if (rows != null) MenuTick(); else if (!scene) Life(dt); G.hud.HomesTick(dt);
    }
    static bool eDown; public static bool ctlE;      // the automated test presses E
    static void Keys() { var k = Keyboard.current; bool ok = Robbery.OnFoot && !G.menu && !G.mapOpen && !G.hud.Talking && !scene; eDown = ok && ctlE || ok && k != null && !G.rig.overrideOn && !Services.TakesE && !Jobs.TakesE && Robbery.prompt == null && !Phone.Takes(Key.E) && k.eKey.wasPressedThisFrame; if (!G.busy) ctlE = false; }
    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    static bool In(Vector4[] z, Vector3 l) { if (z != null) foreach (var r in z) if (l.x > r.x && l.x < r.y && l.z > r.z && l.z < r.w) return true; return false; }
    static void Where()
    {
        At = null; Indoors = false; if (G.busy) return; var p = G.PlayerPos; foreach (var h in all) { if ((h.body.t.position - p).sqrMagnitude > 28 * 28) continue; var l = h.body.Local(p); if (l.y < -.7f || l.y > 4.5f) continue; if (In(h.rooms, l)) { At = h; Indoors = true; return; } if (In(h.terrace, l)) { At = h; return; } }
    }

    // ------------------------------------------------------------------ furniture, lamps and pictures only where somebody can see them
    static float nearT, matT, lampT; static Light[] pool; static readonly List<(float d, Vector3 p, float range, float power)> lamps = new List<(float, Vector3, float, float)>();
    static void Near(float dt)
    {
        var c = G.cam.transform.position; nearT -= dt; bool look = nearT <= 0; if (look) nearT = .2f;
        foreach (var h in all)
        {
            var b = h.body; if (look) { float d = (b.t.position - c).magnitude, on = h.Roof ? 150 : 72; if (d < on) b.Show(true); else if (d > on + 24) { if (b.On) { foreach (var v in b.tvs) if (v.On) v.Set(false); b.Show(false); } if (b.room.Broken) b.room.Mend(); } }
            if (!b.On) continue; if (!b.Ready) b.Step(3); float bright = Mathf.Lerp(1.25f, .62f, G.night); foreach (var v in b.tvs) if (v.On && (v.t.position - c).sqrMagnitude < 30 * 30) v.Tick(dt, bright);
        }
        matT -= dt; if (matT <= 0) { matT = .25f; HomeMats.Tick(G.night); } lampT -= dt; if (lampT <= 0) { lampT = .15f; Lamps(c); }
        if (At != null && At.owned && At.snacks < SNACKS) { At.snackT += dt; if (At.snackT > 200) { At.snackT = 0; At.snacks++; } }
    }
    static void Lamps(Vector3 eye)
    {
        if (pool == null || !pool[0]) { pool = new Light[7]; for (int i = 0; i < pool.Length; i++) { var l = new GameObject("Home light").AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false; l.color = new Color(1f, .87f, .70f); pool[i] = l; } }
        lamps.Clear(); void Of(HomeBody b) { if (b == null || (b.t.position - eye).sqrMagnitude > 45 * 45) return; foreach (var l in b.d.lights) { var p = b.t.TransformPoint(l.p); lamps.Add(((p - eye).sqrMagnitude, p, l.range, l.power)); } } foreach (var h in all) { if (h.body.On) Of(h.body); Of(h.lobby); }
        lamps.Sort((a, b) => a.d.CompareTo(b.d)); float k = Mathf.Lerp(.55f, 1, G.night) * 1.75f; for (int i = 0; i < pool.Length; i++) { bool on = i < lamps.Count && lamps[i].d < 26 * 26; pool[i].enabled = on; if (!on) continue; pool[i].transform.position = lamps[i].p; pool[i].range = lamps[i].range; pool[i].intensity = lamps[i].power * k; }
    }
    static void Doors(float dt)
    {
        var pp = G.PlayerPos; bool car = G.player.InCar; foreach (var h in all) foreach (var d in h.body.doors)
            {
                float f = Flat(d.at, pp); if (f > 70) { if (d.open > 0) d.Snap(false); continue; } bool want = false;
                if (h.owned && !G.busy && Mathf.Abs(d.at.y - pp.y) < 2.6f) { if (d.shutter) { want = car ? f < 11 : f < 4.4f; if (!want && d.open > .1f) foreach (var c in Car.all) if (c && Flat(c.transform.position, d.at) < 3.6f) want = true; } else { want = !car && f < 1.8f; if (!want) foreach (var q in Friends.crew) if (q != null && q.ped && Flat(q.ped.transform.position, d.at) < 1.5f) want = true; } } d.Tick(dt, want);
            }
    }

    // ------------------------------------------------------------------ the police look for you somewhere else if nobody saw you come in
    static bool hid, was; public static bool Hidden => hid && was;
    static void Cool(float dt)
    {
        bool inn = Inside && Indoors; if (inn && !was) { hid = G.wanted > 0 && G.SinceSeen > 2.5f; if (G.wanted > 0) G.hud.Toast(hid ? "NOBODY SAW YOU COME IN" : "THEY SAW YOU GO IN", hid ? MINT : new Color(1, .5f, .45f)); HomeRadio.Start(); Bus.Emit("home.entered", At); } was = inn;
        if (inn && hid && G.wanted > 0) { if (G.SinceSeen < .5f) hid = false; else G.HomeHide(dt * 1.9f); }
    }

    // ------------------------------------------------------------------ cars of your own stay where you park them, also until next time
    class Kept { public Home home; public int slot; public Car car; } static readonly List<Kept> kept = new List<Kept>(); static float parkT; public static int Parked => kept.Count; public static bool IsParked(Car c) => kept.Exists(k => k.car == c);
    static void Park(float dt)
    {
        parkT -= dt; if (parkT > 0) return; parkT = .5f; kept.RemoveAll(k => !k.car || k.car.dead || !k.home.owned || Flat(k.car.transform.position, k.home.slots[k.slot].pos) > 7.5f); var pp = G.PlayerPos;
        foreach (var h in all)
        {
            if (!h.owned || Flat(h.slots[0].pos, pp) > 130) continue; for (int i = 0; i < h.slots.Count; i++)
            {
                if (kept.Exists(k => k.home == h && k.slot == i)) continue; foreach (var c in Car.all) { if (!c || c.dead || !c.owned || c.ai || G.player.car == c || c.rb.linearVelocity.sqrMagnitude > .4f || Mathf.Abs(c.transform.position.y - h.slots[i].pos.y) > 3 || Flat(c.transform.position, h.slots[i].pos) > 3.2f || kept.Exists(k => k.car == c)) continue; kept.Add(new Kept { home = h, slot = i, car = c }); G.hud.Toast("PARKED AT " + h.name.ToUpper(), MINT); Sfx.Play(Sfx.Chime, .35f, 1.3f); Bus.Emit("home.parked", c); break; }
            }
        }
    }

    // ------------------------------------------------------------------ after dying or an arrest: home, if that is nearer
    static bool busyWas, offer, accepted, died; public static bool Offered => offer && G.busy && !accepted;
    static void Wake()
    {
        if (G.busy && !busyWas) { CloseMenu(); string big = G.hud.HomesBig; died = big == "HOSPITALIZED"; offer = accepted = false; if (Main != null && Main.owned && (died || big == "BUSTED")) { var p = G.PlayerPos; offer = Flat(p, Main.door) < Flat(p, died ? World.hospital : World.policeHQ); } }
        if (G.busy && offer && !accepted) { prompt = died ? $"Press <b>E</b> to recover at home  ({Main.name})" : $"Press <b>E</b> to go straight home  ({Main.name})"; var k = Keyboard.current; if (ctlE || k != null && k.eKey.wasPressedThisFrame) { ctlE = false; accepted = true; G.hud.NpcFade(1, .8f); } }
        if (!G.busy && busyWas) { ctlE = false; if (accepted && Main != null) G.StartCoroutine(WakeUp(Main)); offer = accepted = false; } busyWas = G.busy;
    }
    static IEnumerator WakeUp(Home h)
    {
        scene = true; h.body.Finish(); G.HomeSkip(died ? 7 : 2); G.player.Teleport(h.body.P("bed") + Vector3.up * .06f, h.body.Yaw("bed") + 180); G.rig.yaw = h.body.Yaw("bed") + 180; G.rig.pitch = 12; G.health = 100; G.player.Hold(1.4f); yield return new WaitForSeconds(.5f); G.hud.NpcFade(0, 1.2f); G.hud.Toast(died ? "YOU SLEPT IT OFF AT HOME" : "HOME AGAIN", MINT); yield return new WaitForSeconds(.6f); scene = false;
    }

    // ------------------------------------------------------------------ a small picture of every home, taken once by a camera of its own
    static readonly Queue<Home> wanted = new Queue<Home>(); static Camera lens; static RenderTexture film; static float picT; const int PW = 256, PH = 160; public static int Taken { get; private set; }
    public static Texture2D Frame(Home h)
    {
        var t = new Texture2D(PW, PH, TextureFormat.RGB24, false) { name = "Home " + h.id, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[PW * PH]; for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++) { float k = y / (float)PH; px[y * PW + x] = Color.Lerp(new Color(.16f, .14f, .18f), new Color(.55f, .42f, .36f), k); } t.SetPixels32(px); t.Apply(false); if (h.body != null) wanted.Enqueue(h); return t;
    }
    static void Pictures(float dt) { picT -= dt; if (wanted.Count == 0 || picT > 0) return; picT = .25f; var h = wanted.Dequeue(); try { Shoot(h, h.picture); } catch (System.Exception x) { Debug.LogException(x); } }
    static void Shoot(Home h, Texture2D into)
    {
        bool was = h.body.On; h.body.Finish(); if (!film) film = new RenderTexture(PW, PH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Home picture", antiAliasing = 4 };
        if (!lens) { lens = new GameObject("Home picture camera").AddComponent<Camera>(); lens.enabled = false; lens.nearClipPlane = .06f; lens.farClipPlane = 4000; lens.fieldOfView = 64; lens.allowHDR = true; lens.allowMSAA = true; var ud = lens.GetUniversalAdditionalCameraData(); ud.renderPostProcessing = true; ud.renderShadows = true; } lens.aspect = PW / (float)PH; lens.cullingMask = ~(1 << World.MapLayer | 1 << Game.LPlayer);
        lens.transform.SetPositionAndRotation(h.body.P("cam"), Quaternion.Euler(9, h.body.Yaw("cam"), 0)); Lamps(lens.transform.position);
        var req = new RenderPipeline.StandardRequest { destination = film }; if (RenderPipeline.SupportsRenderRequest(lens, req)) RenderPipeline.SubmitRenderRequest(lens, req); else { lens.targetTexture = film; lens.Render(); lens.targetTexture = null; }
        var act = RenderTexture.active; RenderTexture.active = film; into.ReadPixels(new Rect(0, 0, PW, PH), 0, 0, false); into.Apply(false); RenderTexture.active = act; Taken++; if (!was) h.body.Show(false); lampT = 0;
    }

    // ------------------------------------------------------------------ saving: lines of our own in SaveData.homes
    static string N(float v) => v.ToString("0.00", CultureInfo.InvariantCulture); static float V(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0; static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c); static Color Col(string h) => ColorUtility.TryParseHtmlString("#" + h, out var c) ? c : Color.gray;
    static void Write(SaveData d)
    {
        d.homes.Clear(); foreach (var h in all) if (h.owned) d.homes.Add($"own|{h.id}|{h.safe}|{h.snacks}"); if (Main != null) d.homes.Add("main|" + Main.id); foreach (var s in outfits) d.homes.Add("fit|" + s); if (worn && G.player) { var o = G.player.outfit; d.homes.Add($"wear|{Hex(o.shirt)}|{Hex(o.pants)}|{Hex(o.shoes)}|{Hex(o.hair)}"); }
        foreach (var k in kept) if (k.car && !k.car.dead) { var t = k.car.transform; d.homes.Add($"car|{k.home.id}|{k.slot}|{k.car.type}|{Hex(k.car.paint)}|{N(t.position.x)}|{N(t.position.y)}|{N(t.position.z)}|{N(t.eulerAngles.y)}|{(k.car == G.HeroCar ? "hero" : k.car.rare ? "rare" : "")}"); }
    }
    static void Read(SaveData d)
    {
        if (d.homes == null) return; foreach (var line in d.homes)
        {
            var a = line.Split('|'); var h = a.Length > 1 ? Get(a[1]) : null;
            if (a[0] == "own" && h != null) { h.owned = true; if (a.Length > 2) int.TryParse(a[2], out h.safe); if (a.Length > 3) int.TryParse(a[3], out h.snacks); Show(h); } else if (a[0] == "main" && h != null && h.owned) Main = h; else if (a[0] == "fit" && a.Length > 1) outfits.Add(a[1]);
            else if (a[0] == "wear" && a.Length > 4 && G.player) { var o = G.player.outfit; o.shirt = Col(a[1]); o.pants = Col(a[2]); o.shoes = Col(a[3]); o.hair = Col(a[4]); G.player.outfit = o; G.player.body.SetOutfit(o); worn = true; }
            else if (a[0] == "car" && h != null && h.owned && a.Length > 9 && int.TryParse(a[2], out int slot) && slot >= 0 && slot < h.slots.Count && System.Enum.TryParse<CarType>(a[3], out var type))
            {
                var p = new Vector3(V(a[5]), V(a[6]), V(a[7])); float yaw = V(a[8]); Car c = null; if (a[9] == "hero") c = G.HeroCar && !G.HeroCar.dead ? G.HeroCar : null; else if (a[9] == "rare") c = RareCar.car && !RareCar.car.dead ? RareCar.car : null;
                if (c) { if (G.player.car == c) G.player.ExitCar(true); c.transform.SetPositionAndRotation(p + Vector3.up * .1f, Quaternion.Euler(0, yaw, 0)); c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = c.rb.angularVelocity = Vector3.zero; } else if (a[9] == "") c = Car.Spawn(type, p, yaw, Col(a[4])); if (!c) continue; c.owned = true; c.handbrake = true; kept.Add(new Kept { home = h, slot = slot, car = c });
            }
        }
        if (Main == null) Main = all.Find(x => x.owned);
    }
    // the automated test saves and loads without touching the real save
    public static SaveData TestSave() { var d = new SaveData(); Write(d); return d; } public static void TestLoad(SaveData d) { Init(); Read(d); }
}

// What homes need from inside the game.
public partial class Game
{
    public void HomeHide(float dt) { if (wanted > 0 && evading) evadeT += dt; }
    public void HomeSkip(float hours) { timeOfDay = Mathf.Repeat(timeOfDay + hours, 24); envT = lampT = probeT = 0; }
    public void HomeSave() { if (!autotest && started) SaveNow(); }
}
