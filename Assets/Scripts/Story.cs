using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Somebody in a story scene: stands, looks at you, walks to a spot, sits in a car.
public class Actor : MonoBehaviour
{
    public static readonly List<Actor> all = new List<Actor>(); void OnEnable() { all.Add(this); } void OnDisable() { all.Remove(this); }
    public static Actor MakeCustom(string who, string file, Vector3 pos, float yaw, string skin = null, bool shades = false) { if (Physics.Raycast(pos + Vector3.up * 3, Vector3.down, out var h, 9, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = h.point.y; var b = HumanBody.CreateCustom(file, pos, yaw, skin, shades); if (!b) return null; Game.SetLayer(b.gameObject, Game.LPed); var a = b.gameObject.AddComponent<Actor>(); a.body = b; a.who = who; a.headT = b.Bone("head"); a.neckT = b.Bone("neck"); b.Play("Idle", 0); return a; }
    public HumanBody body; public string who; Vector3? goal; float sp = 1.4f; Car seat; Transform headT, neckT; public bool lookAtPlayer = true; static Game G => Game.I;
    public static Actor Make(string who, bool female, Outfit o, Vector3 pos, float yaw) { if (Physics.Raycast(pos + Vector3.up * 3, Vector3.down, out var h, 9, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = h.point.y; var b = HumanBody.Create(female, o, pos, yaw); Game.SetLayer(b.gameObject, Game.LPed); var a = b.gameObject.AddComponent<Actor>(); a.body = b; a.who = who; a.headT = b.Bone("head"); a.neckT = b.Bone("neck"); b.Play("Idle", 0); return a; }
    public void WalkTo(Vector3 p, float speed = 1.4f) { goal = p; sp = speed; } public bool Walking => goal.HasValue;
    public void SitIn(Car c, bool back) { seat = c; goal = null; var s = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); c.Seat(body, new Vector3(-s.x, s.y, back ? s.z - .86f : s.z)); }
    public void GetOut(Vector3 p) { seat = null; transform.SetParent(null, true); transform.SetPositionAndRotation(p, Quaternion.identity); body.Play("Idle", .1f); }
    void Update()
    {
        if (seat) return; float dt = Time.deltaTime; if (goal.HasValue) { var d = goal.Value - transform.position; d.y = 0; if (d.magnitude < .35f) { goal = null; body.Locomote(0); } else { transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), dt * 7); var p = transform.position + d.normalized * sp * dt; if (Physics.Raycast(p + Vector3.up * 1.4f, Vector3.down, out var h, 5, Game.GroundMask, QueryTriggerInteraction.Ignore)) p.y = h.point.y; transform.position = p; body.Locomote(sp); } return; }
        body.Locomote(0); if (!lookAtPlayer) return; var to = G.PlayerPos - transform.position; to.y = 0; if (to.magnitude < 12 && to.magnitude > .4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), dt * 3);
    }
}

// Story mode: twelve missions. The next one is offered by a phone call, starts at its marker, and is a list of steps; each step knows
// its objective, its marker and when it is done. Dying or being arrested fails the mission and puts you back at the marker.
public static partial class Story
{
    public class Step { public string text; public Func<Vector3?> at; public Action enter, exit; public Func<float, bool> tick; public Func<string> extra, fail; public float limit; }
    public class Mission { public string id, title, who, call, brief; public Func<Vector3> at; public int pay; public Action<List<Step>> build; }
    public static bool Running => cur != null; public static bool On { get; private set; } public static Mission Current => cur; public static int StepIndex => step; public static string Objective { get; private set; } = ""; public static string Extra { get; private set; } = ""; public static Vector3? Marker { get; private set; } public static Vector3? StartMarker => On && cur == null && next != null && called ? next.at() : (Vector3?)null;
    static Mission cur, next; static readonly List<Step> steps = new List<Step>(); static int step; static float stepT, limitT, waitT, gpsT; static bool called; static readonly List<Object> objs = new List<Object>(); static GameObject pillar; static Material pillarM; static bool testing; static Game G => Game.I; static Hud H => Game.I.hud;
    // events that steps listen to
    static readonly HashSet<string> seen = new HashSet<string>(); static object lastArg; static int robCount; static PhotoInfo lastPhoto; static string robKind;
    static void Heard(string e, object a) { seen.Add(e); lastArg = a; if (e == "robbed" && a is RobInfo r) { robCount++; robKind = r.kind; } if (e == "photo") lastPhoto = a as PhotoInfo; }
    static bool Once(string e) => seen.Remove(e);
    static readonly Color YEL = new Color(1, .82f, .30f);

    public static string SaveLine() { var d = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString("vegas.save.Story", "{}")); Define(); int m = d != null ? Mathf.Clamp(d.storyV < 2 ? 0 : d.mission, 0, all.Count) : 0; while (d != null && d.done != null && m < all.Count && d.done.Contains(all[m].id)) m++; return m >= all.Count ? "The story is finished. Roam as you like." : $"Mission {m + 1} of {all.Count}: {all[m].title}"; }
    public static void Reset() { if (On) Bus.on -= Heard; Clean(); On = false; cur = next = null; Objective = Extra = ""; Marker = null; called = false; seen.Clear(); if (pillar) pillar.SetActive(false); }
    public static void Begin()
    {
        Define(); if (Save.data.storyV < 2) { Save.data.storyV = 2; Save.data.mission = 0; } On = true; Bus.on += Heard; foreach (var c in CAST) if (Save.data.done.Contains("met." + c.id)) Meet(c.id, true); Offer(Save.data.mission == 0 ? 1.5f : 9f);
    }
    static void Offer(float wait) { while (Save.data.mission < all.Count && Save.data.done.Contains(all[Save.data.mission].id)) Save.data.mission++; next = Save.data.mission < all.Count ? all[Save.data.mission] : null; called = false; waitT = wait; if (next == null) { On = true; Objective = ""; } }

    // ------------------------------------------------------------------ people
    public class Person { public string id, name; public bool female; public Color color; public Func<Outfit> look; public string model, skin; public bool shades; }
    static Outfit O(string skin, string shirt, string pants, string hair, int style) { var o = Outfit.Random(); Color C(string h) => Outfit.Hex(h); o.skin = C(skin); o.shirt = C(shirt); o.pants = C(pants); o.hair = C(hair); o.style = style; o.pooled = false; return o; }
    public static readonly Person[] CAST = {
        new Person { id = "mari", name = "Mari Quintero", female = true, color = new Color(1f, .6f, .2f), look = () => O("a06741", "2f3e46", "2b3a55", "1a1110", 2) },
        new Person { id = "theo", name = "Theo Lang", color = new Color(1f, .82f, .2f), look = () => O("cd9b7a", "606c38", "3d405b", "6a4e42", 1) },
        new Person { id = "vivian", name = "Vivian Cross", female = true, color = new Color(.85f, .25f, .45f), look = () => O("c48e6b", "9b2226", "1b1b1e", "0e0c0b", 3) },
        new Person { id = "boyd", name = "Detective Boyd", color = new Color(.35f, .5f, .95f), look = () => O("bb8260", "cfd2b4", "283618", "9a9a9a", 0) },
        new Person { id = "ines", name = "Dr. Ines Okafor", female = true, color = new Color(.4f, .9f, .7f), look = () => O("523322", "dcdcd8", "41587a", "0e0c0b", 2) },
        new Person { id = "gil", name = "Gil Marsh", color = new Color(.6f, .6f, .6f), look = () => O("b07650", "d4a373", "6b705c", "4e2a1a", 1) },
        new Person { id = "pete", name = "Party Pete", color = new Color(1f, .45f, .75f), look = () => O("e0a98a", "1d2d5a", "8a6a44", "dddddd", 0), model = "pete" },
        new Person { id = "bongo", name = "Bongo", color = new Color(.85f, .6f, .35f), look = () => O("6b4a2e", "111111", "111111", "2a1a10", 0), model = "monkey", shades = true } };
    static Person P(string id) => Array.Find(CAST, c => c.id == id);
    // whose face says this line (null: nobody you can see)
    public static HumanBody Face(string who) { if (string.IsNullOrEmpty(who)) return null; foreach (var x in Actor.all) if (x && x.body) { var c = P(x.who) ?? Array.Find(CAST, q => q.name == x.who); if (x.who == who || c != null && (c.name == who || c.name.StartsWith(who))) return x.body; } return null; }
    public static Contact Meet(string id, bool quiet = false) { var p = P(id); var c = Contacts.Add(new Contact { id = "story." + id, name = p.name, kind = "story", female = p.female, color = p.color, relation = 30 }); if (c.onCall == null) c.onCall = x => H.Say(p.name, CallLine(id)); if (!Save.data.done.Contains("met." + id)) Save.data.done.Add("met." + id); return c; }
    static string CallLine(string id) => cur != null ? "Not now. Finish what you are doing." : id == "mari" ? "I'm under a truck. Come by the garage if you need anything." : id == "theo" ? "Meter's running, talk fast. No? Then later." : id == "ines" ? "The readings are getting stronger. Keep your eyes on the sky." : id == "pete" ? "Pete's party line! Leave a message after the... *burp*" : id == "bongo" ? "Ooh ooh. Bongo is eating a banana. Call back after banana." : "You have reached somebody who is busy.";
    static Actor Stand(string id, Vector3 at, float yaw) { var p = P(id); var a = (p.model != null ? Actor.MakeCustom(p.name, p.model, at, yaw, p.skin, p.shades) : null) ?? Actor.Make(p.name, p.female, p.look(), at, yaw); objs.Add(a.gameObject); return a; }
    static T Keep<T>(T o) where T : Object { objs.Add(o); return o; }
    static void Clean()
    {
        foreach (var o in objs) { if (!o) continue; var c = o as Car; if (c) { if (G.player && G.player.car == c) { c.owned = false; continue; } Car.all.Remove(c); Object.Destroy(c.gameObject); } else if (o is Ped pd) Object.Destroy(pd.gameObject); else Object.Destroy(o); }
        objs.Clear(); if (G && G.rig) G.rig.overrideOn = false; if (G && G.hud) { G.hud.ClearSubs(); G.hud.EndTalk(); }
    }

    // ------------------------------------------------------------------ running
    public static void Tick(float dt)
    {
        if (!On) return; if (cur != null && G.busy) { Fail(G.wanted >= 1 && G.health > 0 ? "You were taken" : "You went down"); return; }
        if (cur == null)
        {
            Objective = Extra = ""; Marker = null; if (next != null && !G.busy) { if (!called) { waitT -= dt; if (waitT <= 0 && G.wanted < 3 && !G.menu && !H.Talking) { called = true; if (next.call != null) Ring(next.who, next.call); if (Save.data.mission == 0) Start(next); } } else { var m = next.at(); Show(m, 2.6f); if (Flat(m - G.PlayerPos) < (G.player.InCar ? 8 : 3.2f) && Mathf.Abs(m.y - G.PlayerPos.y) < 5 && G.wanted == 0 && !H.Talking) Start(next); else if (Flat(m - G.PlayerPos) < 12 && G.wanted > 0) H.Prompt("Lose the cops first"); } } else Hide(); return;
        }
        var s = steps[step]; stepT += dt; if (s.limit > 0) { limitT -= dt; if (limitT <= 0) { Fail("Out of time"); return; } }
        Marker = s.at?.Invoke(); if (Marker.HasValue) { Show(Marker.Value, 3); gpsT -= dt; if (gpsT <= 0) { gpsT = 4; if (Flat(Marker.Value - G.PlayerPos) > 70 && (!Gps.target.HasValue || Flat(Gps.target.Value - Marker.Value) > 25)) Gps.Set(Marker.Value); } } else Hide();
        Objective = s.text; var ex = s.extra?.Invoke(); Extra = s.limit > 0 ? $"{Mathf.FloorToInt(limitT / 60)}:{Mathf.FloorToInt(limitT % 60):00}" + (ex != null ? "   " + ex : "") : ex ?? ""; var f = s.fail?.Invoke(); if (f != null) { Fail(f); return; } if (s.tick == null || s.tick(dt)) Next();
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    static void Start(Mission m) { Clean(); cur = m; steps.Clear(); seen.Clear(); robCount = 0; m.build(steps); step = -1; Gps.Clear(); H.Big(m.title.ToUpper(), YEL, 3.2f); Sfx.Play(Sfx.Chime, .7f, .8f); Next(); }
    static void Next()
    {
        if (step >= 0) steps[step].exit?.Invoke(); step++; if (cur == null) return; if (step >= steps.Count) { Passed(); return; } var s = steps[step]; stepT = 0; limitT = s.limit; gpsT = 0; seen.Clear(); Gps.Clear(); s.enter?.Invoke(); if (!string.IsNullOrEmpty(s.text)) H.Toast(s.text, Color.white);
    }
    static void Passed()
    {
        var m = cur; cur = null; Clean(); Hide(); Gps.Clear(); G.money += m.pay; H.Big("MISSION PASSED", new Color(.55f, 1, .6f), 3.6f); if (m.pay > 0) H.Toast($"+${m.pay:N0}", new Color(.5f, 1, .6f)); Sfx.Play(Sfx.Jackpot, .8f); if (!Save.data.done.Contains(m.id)) Save.data.done.Add(m.id); Save.data.mission = all.IndexOf(m) + 1; Bus.Emit("mission.done", m.id); Save.Write(); Offer(14); if (m.id == "here") Credits();
    }
    static void Fail(string why) { var m = cur; cur = null; Clean(); Hide(); Gps.Clear(); H.Big("MISSION FAILED", new Color(1, .35f, .35f), 3.4f); H.Toast(why, new Color(1, .6f, .55f)); next = m; called = true; }
    public static void Abort(string why) { if (cur != null) Fail(why); } public static void Retry() { if (cur == null) return; var m = cur; cur = null; Clean(); Start(m); }
    // for the automated test
    public static void StartForTest(int i) { Define(); testing = true; if (!On) { On = true; Bus.on += Heard; } cur = null; Start(all[i]); } public static void SkipStep() { if (cur != null) Next(); } public static int StepCount => steps.Count; public static int Count { get { Define(); return all.Count; } } public static string Id(int i) { Define(); return all[i].id; } public static string Title(int i) { Define(); return all[i].title; }
    static void Ring(string id, string line) { var c = Meet(id); Modules.Ring(c, line); }
    static void Show(Vector3 p, float r)
    {
        if (!pillar) { var mb = new MB(); mb.Cyl(Vector3.zero, 1, 1, 60, 24, false); pillarM = Mats.Additive(new Color(YEL.r, YEL.g, YEL.b, .22f), Aliens.Fade); pillar = mb.Build("story marker", pillarM, null, false); pillar.layer = Game.LFx; }
        float y = Physics.Raycast(p + Vector3.up * 4, Vector3.down, out var h, 30, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : p.y; pillar.SetActive(true); pillar.transform.position = new Vector3(p.x, y, p.z); float w = r * (.9f + .1f * Mathf.Sin(Time.time * 3)); pillar.transform.localScale = new Vector3(w, 1, w);
    }
    static void Hide() { if (pillar && pillar.activeSelf) pillar.SetActive(false); }
    static void Credits() { H.Big("VEGAS NIGHTS", YEL, 7); H.Say("", "Thank you for playing. The city is yours now.", 7); }

    // ------------------------------------------------------------------ step builders
    static Step Say(params (string who, string line)[] lines) { Step s = null; s = new Step { text = "", enter = () => { foreach (var l in lines) H.Say(P(l.who)?.name ?? l.who, l.line); }, tick = dt => !H.Speaking }; return s; }
    static Step Go(string text, Func<Vector3> at, float r = 5, Func<bool> also = null) => new Step { text = text, at = () => at(), tick = dt => Flat(at() - G.PlayerPos) < (G.player.InCar ? r + 4 : r) && (also == null || also()) };
    static Step Do(string text, Func<bool> done, Func<Vector3?> at = null, Func<string> extra = null) => new Step { text = text, tick = dt => done(), at = at, extra = extra };
    static Step Lose() => new Step { text = "Lose the cops", tick = dt => G.wanted == 0 && stepT > 1.5f };
    // a conversation in close-up, cutting between the two speakers; you stand still while it plays
    static Step Scene(Func<Actor> who, params (bool you, string line)[] lines)
    {
        int i = -1; float t = 0; Vector3 pp = Vector3.zero; return new Step
        {
            text = "", enter = () => { i = -1; t = 0; if (G.player.InCar) G.player.ExitCar(true); },
            tick = dt =>
            {
                var a = who(); if (!a) return true; var pt = G.player.transform; G.player.Hold(.3f); t -= dt; bool skip = UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.enterKey.wasPressedThisFrame && stepT > .4f;
                if (t <= 0 || skip) { i++; if (i >= lines.Length) { G.rig.overrideOn = false; H.ClearSubs(); return true; } H.ClearSubs(); H.Say(lines[i].you ? "Rafe" : a.who, lines[i].line); t = 1.6f + lines[i].line.Length * .052f; }
                Vector3 A = a.transform.position, B = pt.position; var d = B - A; d.y = 0; if (d.magnitude > 3.4f || d.magnitude < 1f) { var want = A + (d.magnitude > .2f ? d.normalized : Vector3.forward) * 1.7f; G.player.Nudge(want, dt); B = pt.position; d = B - A; d.y = 0; } G.player.FaceTo(A, dt);
                var side = Vector3.Cross(Vector3.up, d.normalized); bool you = lines[Mathf.Clamp(i, 0, lines.Length - 1)].you; Vector3 from = you ? A - d.normalized * .55f + side * .62f : B + d.normalized * .55f + side * .62f, look = you ? B : A; G.rig.overrideOn = true; G.rig.ovPos = from + Vector3.up * 1.62f; G.rig.ovLook = look + Vector3.up * 1.56f; return false;
            },
            exit = () => { G.rig.overrideOn = false; }
        };
    }
    static Vector3 Ground(Vector3 p) { if (Physics.Raycast(p + Vector3.up * 40, Vector3.down, out var h, 80, Game.GroundMask, QueryTriggerInteraction.Ignore)) p.y = h.point.y; return p; }
    static Vector3 Walk(Vector3 p) { if (World.SnapToWalk(p, 400, out int w, out float s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; return q; } return p; }
    static StoreSpot Store(StoreKind k, Vector3 near, float min = 0) { StoreSpot b = null; float bd = 1e9f; foreach (var s in World.stores) { if (s.kind != k) continue; float d = Flat(s.pos - near); if (d < min || d > bd) continue; bd = d; b = s; } return b ?? World.stores[0]; }
    static List<Ped> Goons(Vector3 around, int n, Gun gun, float hp, float r = 14) { var l = new List<Ped>(); for (int i = 0; i < n; i++) { float a = i * 6.283f / n + Random.value; var p = Ground(around + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(r * .4f, r)); for (int k = 0; k < 10 && !Aliens.Ground(p, around.y, out _); k++) p = Ground(around + new Vector3(Random.Range(-r, r), 0, Random.Range(-r, r))); if (Aliens.Ground(p, around.y, out var g)) p = g; var pd = Modules.Goon(p, gun, hp); if (pd) { l.Add(pd); objs.Add(pd); } } return l; }
    static int Alive(List<Ped> l) { int n = 0; foreach (var p in l) if (p && !p.Dead) n++; return n; }
    static Vector3? NearestOf(List<Ped> l) { Vector3? b = null; float bd = 1e9f; foreach (var p in l) if (p && !p.Dead) { float d = Flat(p.transform.position - G.PlayerPos); if (d < bd) { bd = d; b = p.transform.position; } } return b; }
    static Step Kill(string text, Func<List<Ped>> l) { int n = 0; return new Step { text = text, enter = () => n = l().Count, tick = dt => Alive(l()) == 0, at = () => NearestOf(l()), extra = () => $"{n - Alive(l())} / {n}" }; }
    static Car RoadCar(CarType t, Vector3 around, float rmin, float rmax, Color c, out int edge) { edge = -1; for (int i = 0; i < 12 && edge < 0; i++) edge = World.RandomEdgeNear(around, rmin, rmax); if (edge < 0) return null; var car = Car.Spawn(t, World.edges[edge].pa, 0, c); CarAI.Place(car, edge, 0, World.edges[edge].len * .5f); objs.Add(car); return car; }

    // ------------------------------------------------------------------ the twelve missions
    static List<Mission> all; static Vector3 garage, boss, desert, lake;
    static void Define()
    {
        if (all != null) return; all = new List<Mission>(); garage = Walk(Store(StoreKind.Paint, World.spawn).pos); var bs = Store(StoreKind.Casino, World.spawn, 350); boss = Walk(bs.pos); lake = Walk(World.spawn + new Vector3(0, 0, 60)); desert = Ground(new Vector3(World.BX + 190, 0, World.spawn.z + 500));
        void M(string id, string title, string who, string call, Func<Vector3> at, int pay, Action<List<Step>> build) => all.Add(new Mission { id = id, title = title, who = who, call = call, at = at, pay = pay, build = build });

        M("bus", "Bus Stop", "mari", null, () => World.spawn, 500, s =>
        {
            Actor mari = null; s.Add(Say(("mari", "Rafe! You really came. Look right, the red car by the kerb is yours for now. Keys are in it."), ("Rafe", "You left a car like that unlocked? In this town?"), ("mari", "Nobody steals from me twice. Get in, the garage is on your map."))); s.Add(Do("Get in the red car", () => G.player.Driving && G.HeroCar && G.player.car == G.HeroCar || G.player.Driving && stepT > 45, () => G.HeroCar ? G.HeroCar.transform.position : (Vector3?)null)); s.Add(Go("Drive to Mari's garage", () => garage, 9)); s.Add(new Step { enter = () => { mari = Stand("mari", garage + new Vector3(1.2f, 0, 1.2f), 0); Meet("mari"); }, tick = dt => stepT > .4f });
            s.Add(Scene(() => mari, (false, "Look at you. Six years, and still the same shirt."), (true, "It is a different shirt. Same colour. I need work, Mari."), (false, "Everybody here needs work. I fix cars. The people who own the cars need other things fixed."), (false, "Here is five hundred and a phone. P takes it out. Call me when you are hungry.")));
        });
        M("fare", "First Fare", "mari", "My cousin Theo drives a cab and hears everything. Meet him at the casino. Take a taxi, not your car: he wants to see if you can sit still.", () => garage, 400, s =>
        {
            Actor theo = null; s.Add(Say(("mari", "Take out the phone, open Phone, call the taxi. Tell the driver where to go. Or walk, if you like blisters."))); s.Add(new Step { text = "Get to the casino: call a taxi with your phone (P)", at = () => boss, tick = dt => Flat(boss - G.PlayerPos) < 14 }); s.Add(new Step { enter = () => { theo = Stand("theo", boss + new Vector3(1.4f, 0, -1), 180); Meet("theo"); }, tick = dt => stepT > .4f && !G.player.InCar, text = "Get out and talk to Theo", at = () => boss });
            s.Add(Scene(() => theo, (false, "Rafe? Theo. Do not shake my hand, people will think we know each other."), (true, "We do not."), (false, "Good answer. The woman who owns this place is Vivian Cross. She pays well and she remembers everything."), (true, "And you are telling me because?"), (false, "Because I drove her detective home last night, and I counted the envelopes."))); s.Add(Say(("theo", "I put my number in your phone. I also put mine under 'Pizza', in case you get arrested.")));
        });
        M("rules", "House Rules", "theo", "Vivian Cross wants to see you. Wear the clean shirt. If she offers you a drink, the answer is yes and then you do not drink it.", () => boss, 1800, s =>
        {
            Actor viv = null, gil = null; Vector3 gp = Walk(World.spawn + new Vector3(260, 0, -420)); bool paid = false; s.Add(new Step { enter = () => { viv = Stand("vivian", boss + new Vector3(1.5f, 0, 0), 0); Meet("vivian"); }, tick = dt => stepT > .3f });
            s.Add(Scene(() => viv, (false, "You are the one who came on the bus. I like that. People on buses have nothing to lose but luggage."), (true, "Theo said you have work."), (false, "A man called Gil Marsh owes my house eight hundred dollars and an apology. I can live without the apology."), (false, "Buy yourself something that makes people listen. Silver State Arms, two streets down."))); s.Add(Do("Buy a gun at Silver State Arms", () => { for (int i = 1; i < 6; i++) if (G.player.has[i]) return true; return false; }, () => Store(StoreKind.Guns, boss).pos)); s.Add(new Step { text = "Find Gil Marsh", enter = () => gil = Stand("gil", gp, 90), at = () => gil ? gil.transform.position : gp, tick = dt => gil && Flat(gil.transform.position - G.PlayerPos) < 4 && !G.player.InCar });
            s.Add(new Step { text = "", enter = () => H.Talk("Gil Marsh", "I know that face. That is a Vivian face. I do not have it, all right?", new List<(string, Action)> { ("(Let him see the gun) Try again.", () => { H.Say("Gil Marsh", "All right, all right! Take it. Nine hundred. Keep the extra and forget me."); G.money += 100; paid = true; }), ("I'll pay it. You owe me instead.", () => { if (G.money >= 800) { G.money -= 800; H.Say("Gil Marsh", "You... what? Nobody does that. I will remember this, I swear."); Save.data.done.Add("gil.friend"); Contacts.Add(new Contact { id = "story.gil", name = "Gil Marsh", relation = 55, color = P("gil").color, kind = "story", onCall = c => H.Say("Gil Marsh", "Anything you need. Well. Almost anything.") }); } else H.Say("Gil Marsh", "With what? You are broker than me! Fine. Take it, just go."); paid = true; }), ("Run, and I told her I never found you.", () => { H.Say("Gil Marsh", "She will know. She always knows. Thank you."); G.money -= Mathf.Min(G.money, 400); Save.data.done.Add("gil.free"); paid = true; }) }, () => { if (!paid) { H.Say("Gil Marsh", "Fine! Here. Eight hundred."); paid = true; } }), tick = dt => paid && !H.Speaking, exit = () => { if (gil) gil.WalkTo(gp + new Vector3(0, 0, 60), 4.5f); } }); s.Add(Go("Go back to Vivian", () => boss, 6)); s.Add(new Step { enter = () => viv = viv ? viv : Stand("vivian", boss + new Vector3(1.5f, 0, 0), 0), tick = dt => !G.player.InCar }); s.Add(Scene(() => viv, (false, "That was quick. Either you are good or Gil is tired."), (true, "Both."), (false, "Then you will hear from me. And Rafe? In my house the house always knows.")));
        });
        M("cheese", "Say Cheese", "theo", "Boyd, the detective, is meeting Vivian's bagman at the lake. Get me a photo and neither of them owns you. Stay back, use the zoom.", () => Walk(World.spawn + new Vector3(-10, 0, 130)), 1500, s =>
        {
            Actor boyd = null, bag = null; Vector3 at = Walk(World.spawn + new Vector3(0, 0, 250)); bool got = false; s.Add(new Step { enter = () => { boyd = Stand("boyd", at, 0); var o = Outfit.Random(); o.shirt = Outfit.Hex("1b1b1b"); bag = Keep(Actor.Make("Bagman", false, o, at + new Vector3(1.3f, 0, .4f), 200)); boyd.lookAtPlayer = false; objs.Add(bag.gameObject); boyd.transform.rotation = Quaternion.LookRotation(bag.transform.position - boyd.transform.position); bag.lookAtPlayer = false; bag.transform.rotation = Quaternion.LookRotation(boyd.transform.position - bag.transform.position); }, tick = dt => stepT > .2f });
            s.Add(new Step { text = "Photograph the deal with your phone's camera (P). Do not get closer than 10 metres", at = () => null, tick = dt => { if (Once("photo") && boyd) { var c = G.cam.transform; var d = boyd.transform.position + Vector3.up * 1.3f - c.position; float an = Vector3.Angle(c.forward, d); if (d.magnitude < 75 && an < 14 && !Physics.Linecast(c.position, boyd.transform.position + Vector3.up * 1.4f, Game.GroundMask, QueryTriggerInteraction.Ignore)) { got = true; H.Say("Theo Lang", "Oh, that is beautiful. Look at his little envelope."); } else H.Toast("They are not in the picture", new Color(1, .7f, .5f)); } return got; }, fail = () => boyd && Flat(boyd.transform.position - G.PlayerPos) < 9.5f ? "They saw you" : null, extra = () => boyd ? $"{Flat(boyd.transform.position - G.PlayerPos):0} m" : null }); s.Add(new Step { text = "Walk away", tick = dt => boyd && Flat(boyd.transform.position - G.PlayerPos) > 60 }); s.Add(Say(("theo", "I am saving copies in three places and my mother's freezer. You did well.")));
        });
        M("change", "Small Change", "mari", "Vivian's people shake down two shops on my street every Friday. If the tills were empty before they came, that would be a shame, wouldn't it?", () => garage, 900, s =>
        {
            s.Add(Say(("mari", "Aim at the clerk and keep your voice down. They are insured. Better than I am."))); s.Add(new Step { text = "Rob two places", enter = () => robCount = 0, tick = dt => robCount >= 2, extra = () => $"{robCount} / 2", at = () => robCount < 2 ? Store(robCount == 0 ? StoreKind.Mart : StoreKind.Clothes, G.PlayerPos).pos : (Vector3?)null }); s.Add(Lose()); s.Add(Go("Bring the money to the garage", () => garage, 9)); s.Add(Say(("mari", "Half for the shops, quietly. Half for you. Do not look at me like that, I am a community institution.")));
        });
        M("pursuit", "Hot Pursuit", "theo", "Vivian's courier just left with the ledgers. Dark SUV, drives like he is late. Make him stop.", () => Walk(World.spawn + new Vector3(60, 0, -120)), 2600, s =>
        {
            Car suv = null; Vector3 drop = Vector3.zero; s.Add(new Step { enter = () => { suv = RoadCar(CarType.Suv, G.PlayerPos, 90, 240, new Color(.03f, .03f, .04f), out int e); if (suv) { suv.SetDriver(HumanBody.Create(false, Outfit.Random(), suv.transform.position, 0)); var ai = suv.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, 0, 26); suv.rare = true; } }, tick = dt => suv, text = "" }); s.Add(new Step { text = "Stop the courier's SUV", at = () => suv ? suv.transform.position : (Vector3?)null, tick = dt => { if (!suv) return true; drop = suv.transform.position; if (suv.ai && stepT > 4 && Mathf.Repeat(stepT, 6) < dt) suv.ai.Flee(); return suv.dead || suv.driverDead || suv.health < 22 || stepT > 5 && suv.rb.linearVelocity.magnitude < 1.2f && suv.health < 60; }, fail = () => suv && Flat(suv.transform.position - G.PlayerPos) > 420 && stepT > 8 ? "The courier got away" : null, extra = () => suv ? $"{Flat(suv.transform.position - G.PlayerPos):0} m" : null, limit = 260 });
            s.Add(new Step { text = "Take the case", at = () => drop, tick = dt => Flat(drop - G.PlayerPos) < 5 && !G.player.InCar || Flat(drop - G.PlayerPos) < 3.5f, exit = () => Sfx.Play(Sfx.Cash) }); s.Add(new Step { text = "Lose anybody who is following you", tick = dt => G.wanted == 0 }); s.Add(Go("Bring the case to the garage", () => garage, 9)); s.Add(Say(("mari", "Ledgers. Names, dates, badge numbers. Boyd is on every page."), ("theo", "This is the part where we either leave town or get very brave.")));
        });
        M("plus", "Plus One", "mari", "Before this gets ugly: you know three people in this city and one of them is me. Go make a friend. I am serious. You will need one.", () => garage, 700, s =>
        {
            bool Has() { foreach (var c in Contacts.all) if (c.kind == "person" && c.relation >= 30) return true; return false; } s.Add(Do("Talk to people (Y) until somebody gives you their number", () => Once("friend.new") || Has())); s.Add(Say(("mari", "Look at you, with a social life. Call them when it matters. People come, you know. Mostly.")));
        });
        M("air", "Air Time", "ines", "We have not met. I am Doctor Okafor. I built a car that should not exist and somebody hid it from me. Find it and I will tell you what is coming.", () => Walk(World.spawn + new Vector3(120, 0, 200)), 5000, s =>
        {
            Actor ines = null; s.Add(Say(("ines", "It is electric, it is red, and it carries a billion PSI of air. The map on your phone shows where the rumours point."))); s.Add(new Step { text = "Find the Roadster: search the red circle on your map (M)", tick = dt => RareCar.driven || G.player.Driving && G.player.car.rare && G.player.car.thr, at = () => RareCar.found && RareCar.car ? RareCar.car.transform.position : RareCar.Rumour(out var c, out _, out _) ? c : (Vector3?)null }); s.Add(new Step { text = "Hold Q: take it 120 metres up", tick = dt => G.player.Driving && G.player.car.thr && G.player.car.transform.position.y > 118, extra = () => $"{Mathf.Max(0, G.PlayerPos.y):0} m" }); s.Add(new Step { enter = () => { ines = Stand("ines", desert, 270); Meet("ines"); }, text = "Fly to Dr. Okafor at the edge of the desert", at = () => desert, tick = dt => Flat(desert - G.PlayerPos) < 16 && G.PlayerPos.y < desert.y + 4 }); s.Add(new Step { text = "Get out", tick = dt => !G.player.InCar, at = () => desert });
            s.Add(Scene(() => ines, (false, "You flew it. I was not certain it would come down again."), (true, "Neither was I. What is it for?"), (false, "For reaching something that does not land. For eleven nights my dish has heard a signal over this city. It is counting."), (true, "Counting what?"), (false, "Down.")));
        });
        M("deposit", "Night Deposit", "mari", "Vivian keeps her real money in a bank, like everybody's grandmother. Take it and she cannot pay for Boyd. Take it all.", () => garage, 8000, s =>
        {
            s.Add(Say(("theo", "Drill, wait, fix the drill, wait. I will be in the car, sweating."))); s.Add(new Step { text = "Rob a bank", tick = dt => Once("robbed") && robKind == "bank", at = () => Modules.Bank(G.PlayerPos) }); s.Add(Lose()); s.Add(Go("Get the money to the garage", () => garage, 9)); s.Add(Say(("mari", "I have never seen that much cash not on fire."), ("mari", "She will come for us now. So we go first.")));
        });
        M("house", "Cleaning House", "theo", "Vivian knows. Boyd knows. They are both at the casino with everybody they could afford. You said you wanted work.", () => Walk(boss + new Vector3(40, 0, 60)), 12000, s =>
        {
            List<Ped> g1 = null, g2 = null; Car viv = null; s.Add(new Step { text = "", enter = () => { G.player.Give(Gun.Rifle, 120); G.armor = 100; g1 = Goons(boss, 8, Gun.Smg, 110, 18); }, tick = dt => stepT > .3f }); s.Add(Kill("Clear Vivian's men", () => g1)); s.Add(new Step { text = "", enter = () => { g2 = Goons(boss + new Vector3(6, 0, 6), 1, Gun.Rifle, 620, 4); g2.AddRange(Goons(boss, 3, Gun.Shotgun, 130, 14)); H.Say("Detective Boyd", "You are resisting arrest, son. Starting now."); }, tick = dt => stepT > .3f }); s.Add(Kill("Take down Detective Boyd and his men", () => g2));
            s.Add(new Step { text = "", enter = () => { viv = RoadCar(CarType.Suv, boss, 40, 130, new Color(.25f, .02f, .05f), out int e); if (viv) { viv.SetDriver(HumanBody.Create(true, P("vivian").look(), viv.transform.position, 0)); var ai = viv.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, 0, 28); viv.rare = true; viv.hull *= 1.6f; } H.Say("Vivian Cross", "You were the best thing that came off that bus. Goodbye, Rafe."); }, tick = dt => viv }); s.Add(new Step { text = "Stop Vivian's car", at = () => viv ? viv.transform.position : (Vector3?)null, tick = dt => { if (viv && viv.ai && Mathf.Repeat(stepT, 5) < dt) viv.ai.Flee(); return !viv || viv.dead || viv.driverDead; }, fail = () => viv && Flat(viv.transform.position - G.PlayerPos) > 600 && stepT > 12 ? "Vivian got away" : null, limit = 320 }); s.Add(Lose()); s.Add(Say(("theo", "It is over. Is it over? It feels over."), ("ines", "Rafe, listen to me. The counting has stopped.")));
        });
        M("signal", "Signal", "ines", "Come to the dish, now, at night. And bring whatever you have left.", () => desert, 6000, s =>
        {
            Actor ines = null; List<Ped> w = null; s.Add(new Step { enter = () => { ines = Stand("ines", desert + new Vector3(2, 0, 1), 270); if (G.night < .3f) G.timeOfDay = 22.5f; }, tick = dt => stepT > .3f && !G.player.InCar, text = "Get out and talk to Dr. Okafor", at = () => desert }); s.Add(Scene(() => ines, (false, "Vivian's last men followed you. They think I am hiding her money."), (true, "Are you?"), (false, "I am hiding a transmitter. Give me two minutes. Please."))); s.Add(new Step { text = "", enter = () => w = Goons(desert + new Vector3(-30, 0, 0), 5, Gun.Smg, 105, 16), tick = dt => stepT > .3f }); s.Add(Kill("Protect Dr. Okafor", () => w)); s.Add(new Step { text = "", enter = () => w = Goons(desert + new Vector3(-24, 0, 22), 6, Gun.Rifle, 120, 18), tick = dt => stepT > .3f }); s.Add(Kill("Hold them off", () => w)); s.Add(new Step { text = "", enter = () => { for (int i = 0; i < 5; i++) Fx.Light(G.PlayerPos + new Vector3(Random.Range(-60, 60), 70, Random.Range(-60, 60)), Aliens.GLOW, 900, 260, 1.6f); Sfx.Play(Sfx.AlienArrive, .6f, .8f); }, tick = dt => stepT > 3 }); s.Add(Say(("ines", "It answered. Oh no. It answered."), ("Rafe", "What did it say?"), ("ines", "It said: we see you.")));
        });
        M("here", "They Are Here", "ines", "Look up. Take the Roadster, take rockets, take everything. The big one is the one that matters.", () => Walk(World.spawn + new Vector3(0, 0, 40)), 100000, s =>
        {
            bool won = false; s.Add(new Step { text = "", enter = () => { G.player.Give(Gun.Launcher, 14); G.player.Give(Gun.Rifle, 200); G.armor = 100; G.SetStars(6); }, tick = dt => stepT > 1 }); s.Add(new Step { text = "Destroy the mothership", at = () => null, tick = dt => { if (Aliens.ship && Aliens.ship.dying) won = true; if (seen.Contains("aliens.end") && won) return true; return won && !Aliens.Active; }, fail = () => !Aliens.Active && !won && stepT > 3 ? "They found somebody else. Try again" : null, extra = () => Aliens.ship ? $"Hull {Mathf.CeilToInt(Aliens.ship.Hull * 100)} %" : "" }); s.Add(new Step { tick = dt => stepT > 5 }); s.Add(Say(("mari", "Is it raining metal? Why is it raining metal?"), ("theo", "Five stars. Would not ride again."), ("ines", "They will know now that somebody lives here. And that he drives like that."), ("Rafe", "Who wants breakfast?")));
        });
        Extras();
    }
}
