using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// One shift of one kind of work. Every kind is a small game of its own; what they share is here: how well it goes, what is earned, people
// who turn up for a moment, marks on the map, carried things.
public abstract class JobShift
{
    public Jobs.Job job; public float left, span, t, bar = -1; public bool paused; public int done, planned, earned, tips, fines; public string note, line = "", sub = "", barText; public object station;
    protected static Game G => Game.I; protected static Player P => G.player; protected static Vector3 Flat(Vector3 v) { v.y = 0; return v; } protected static float Dist(Vector3 a, Vector3 b) => Flat(a - b).magnitude; protected static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; protected static Vector3 Dir(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward; protected static string Pick(string[] a) => a[Random.Range(0, a.Length)]; protected static T Pick<T>(List<T> a) => a[Random.Range(0, a.Count)];
    protected float good, weight; protected int Lvl => job.m.level; public virtual float Far => 0; public virtual bool CanEnd => true; public virtual float Quality => weight > 0 ? good / weight : 0;
    public abstract void Begin(); public abstract void Tick(float dt); public virtual void End() { Clean(); }
    public virtual bool Boss(Ped p) => false; public virtual bool Own(Ped p) => p && people.Contains(p); public virtual void Heard(string e, object a) { } public virtual void Bumped(Car c, Collision k) { }
    public abstract IEnumerator Demo(bool well);      // the automated test: plays it, well or badly
    protected JobPlace Place => job.place; protected static bool EDown => Jobs.EDown; protected static bool EHeld => Jobs.EHeld; protected static void Ask(string s) => Jobs.prompt = s;
    protected bool OnFoot => !P.InCar && !P.IsDown && !G.busy && !G.menu && !Talk.Active && !G.hud.Talking;
    // a task is over: how well (0 to 1), what it pays (before the bonus of your rank), what they gave on top
    protected void Task(float q, int pay, int tip, string what) { q = Mathf.Clamp01(q); done++; Count(q); earned += pay; tips += Mathf.Max(0, tip); if (pay + tip > 0) Sfx.Play(Sfx.Cash, .4f, 1.1f); JobUI.Pop($"{what}  +${Mathf.RoundToInt(pay * job.Mult)}" + (tip > 0 ? $"  tip ${tip}" : ""), q > .7f ? JobUI.GREEN : q > .4f ? JobUI.GOLD : JobUI.RED); Bus.Emit("job.task", job.id); }
    protected void Count(float q, float w = 1) { good += Mathf.Clamp01(q) * w; weight += w; }
    public void Bad(string why) { JobUI.Pop(why, JobUI.RED); Sfx.Play(Sfx.Dry, .5f, .6f); note = why + "."; }
    public void Stain() { Count(.2f, .8f); Bad("There is blood on your clothes"); if (job.person != null && job.person.Alive && Dist(job.person.ped.transform.position, P.transform.position) < 14) Npcs.Bark(job.person.ped, "Is that blood? In front of the customers?"); }
    protected void Good(string what) { JobUI.Pop(what, JobUI.GREEN); Sfx.Play(Sfx.Chime, .45f, 1.6f); }
    protected int Tip(float q, int most) => q < .45f ? 0 : Mathf.RoundToInt(most * Mathf.Pow((q - .35f) / .65f, 1.4f) * Random.Range(.75f, 1.2f));

    // something to decide: two or three answers with the keys U, I and O
    (string label, Action act)[] choice; string choiceText; float choiceT; public bool Choosing => choice != null; static readonly Key[] KEYS = { Key.U, Key.I, Key.O };
    protected void Choose(string text, float sec, params (string label, Action act)[] o) { choice = o; choiceText = text; choiceT = sec; Sfx.Play(Sfx.Chime, .4f, 1.3f); }
    public void PickChoice(int i) { if (choice == null || i < 0 || i >= choice.Length) return; var a = choice[i].act; choice = null; a?.Invoke(); }
    public void ChoiceTick(float dt) { if (choice == null) return; choiceT -= dt; if (choiceT <= 0) { choice = null; return; } if (G.menu || G.hud.Talking || Phone.IsOpen) return; float w = 720, h = 64 + choice.Length * 48, x = (JobUI.W - w) / 2, y = JobUI.H - 330 - h; JobUI.Box(x, y, w, h, JobUI.DARK); JobUI.Text(x + 24, y + 14, w - 48, 34, choiceText, 23, JobUI.GOLD, TextAnchor.UpperLeft, false, true); JobUI.Bar(x + 24, y + 50, w - 48, 5, choiceT / 14f, JobUI.SOFT); for (int i = 0; i < choice.Length; i++) if (JobUI.Button(x + 20, y + 62 + i * 46, w - 40, 40, choice[i].label, KEYS[i], JobUI.LIGHT, true, 21)) { PickChoice(i); return; } }

    // ------------------------------------------------------------------ people
    protected readonly List<Ped> people = new List<Ped>(); static readonly List<Person> voices = new List<Person>();
    protected Ped Bring(Person q, Vector3 pos, float yaw) { var p = Ped.SpawnPerson(q, pos, yaw); p.mind.Set(global::Job.Scene); people.Add(p); return p; }
    // they go their way again
    protected void Send(Ped p) { if (!p) return; people.Remove(p); if (p.Dead) return; p.enabled = true; JobHands.Off(p.body); if (p.st == Ped.State.Ride) { p.Unseat(); if (p.mind != null) p.mind.Set(global::Job.Leave); return; } p.Resume(); }
    // the subtitle in the right voice
    protected void Say(Person q, string text) { if (q == null) return; if (!Npcs.people.Contains(q)) { Npcs.people.Add(q); voices.Add(q); } G.hud.Say(q.name, text); if (q.Alive && q.ped.mind != null && q.ped.st != Ped.State.Ride) q.ped.mind.Pose.Set(BodyPose.P.Chat, 1.2f + text.Length * .03f); }
    // Somebody to serve. Now and then it is somebody you know (kind "friend", "partner", "ex"), a celebrity or somebody with a birthday.
    protected Person Somebody(out string kind, float odd = .22f)
    {
        kind = ""; if (Random.value < odd)
        {
            float r = Random.value; if (r < .5f) { var l = Npcs.people.FindAll(q => !q.dead && !q.Alive && !q.enemy && !q.story && !q.essential && (q.friend || q.partner || q.dating || q.ex) && !Friends.Busy(q)); if (l.Count > 0) { var q = Pick(l); kind = q.ex ? "ex" : q.partner || q.dating ? "partner" : "friend"; return q; } } var c = Npcs.Roll(Random.value < .5f); kind = r < .7f ? "celebrity" : r < .86f ? "birthday" : "rude"; if (kind == "celebrity") { c.job = Pick(Jobs.FAMOUS); c.look.shirt = Outfit.Hex(Random.value < .5f ? "0d0d10" : "e9e4da"); } c.named = true; return c;
        }
        var x = Npcs.Roll(Random.value < .5f); x.named = true; return x;
    }
    protected static void Release(Person q, int rel = 2) { if (q != null && q.Close) Npcs.Like(q, rel, q.partner || q.dating ? 1 : 0); }

    // ------------------------------------------------------------------ marks on the map, things that belong to the shift
    readonly List<string> marks = new List<string>(); protected readonly List<GameObject> things = new List<GameObject>(); protected readonly List<Car> cars = new List<Car>();
    protected void Mark(string id, string name, Vector3 pos, string letter, bool goal = false, Color? c = null) { id = "job." + id; if (!marks.Contains(id)) marks.Add(id); var m = Friends.markers.Find(x => x.id == id); if (m != null && m.goal == goal && m.letter == letter) { if (goal && (m.pos - pos).sqrMagnitude > 9) Gps.Set(pos); m.name = name; m.pos = pos; return; } Friends.Put(id, name, pos, c ?? job.color, letter, goal); }
    protected void Unmark(string id) { id = "job." + id; marks.Remove(id); Friends.Drop(id); }
    protected GameObject Thing(GameObject g) { things.Add(g); return g; }
    protected void Clean()
    {
        foreach (var m in marks) Friends.Drop(m); marks.Clear(); foreach (var p in people.ToArray()) if (p) { if (!p.Dead && !G.NpcSees(p.transform.position) && p.who != null && !p.who.Close && p.st != Ped.State.Ride) { p.who.ped = null; Object.Destroy(p.gameObject); } else Send(p); } people.Clear(); foreach (var g in things) if (g) Object.Destroy(g); things.Clear(); foreach (var c in cars) JobCar.Drop(c); cars.Clear(); foreach (var q in voices) if (!q.known) Npcs.people.Remove(q); voices.Clear(); if (G.player) JobHands.Off(G.player.body);
    }
    // walk over there (a test does not wait for it)
    protected IEnumerator Wait(Func<bool> f, float most) { for (float w = 0; w < most && !f() && Jobs.shift == this; w += Time.deltaTime) yield return null; }
    protected IEnumerator Sec(float s) { for (float w = 0; w < s && Jobs.shift == this; w += Time.deltaTime) yield return null; }
    protected void Stand(Vector3 p, float yaw) { if (P.InCar) P.ExitCar(true); P.Teleport(p + Vector3.up * .05f, yaw); G.rig.yaw = yaw; }
    protected void PutCar(Car c, Vector3 p, float yaw) { foreach (var o in Car.all.ToArray()) if (o && o != c && !o.owned && !o.rare && !cars.Contains(o) && Dist(o.transform.position, p) < 7) { Car.all.Remove(o); Object.Destroy(o.gameObject); } c.transform.SetPositionAndRotation(p + Vector3.up * .2f, Quaternion.Euler(0, yaw, 0)); c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = c.rb.angularVelocity = Vector3.zero; }
}

// ------------------------------------------------------------------ work at a counter: you stand there, the camera looks over your shoulder, the mouse and a few keys do the work
public abstract class CounterShift : JobShift
{
    protected Vector3 spot, cam, look; protected float yaw, fov = 46, idle; protected string enter = "Go behind the counter"; protected bool On => station != null; public override float Far => 24; float esc;
    protected void Set(Vector3 at, float y, Vector3 camLocal, Vector3 lookLocal) { spot = at; yaw = y; var q = Quaternion.Euler(0, y, 0); cam = at + q * camLocal; look = at + q * lookLocal; }
    public override void Tick(float dt)
    {
        if (!On) { bar = -1; line = enter; sub = "Customers will not wait for ever."; if (Dist(P.transform.position, spot) < 2.2f && OnFoot) { Ask($"<b>E</b>   {enter}"); if (EDown) Enter(); } else if (OnFoot) Mark("post", job.title, spot, "W"); idle += dt; Away(dt); return; }
        idle = 0; if (G.busy || P.IsDown || P.InCar || Robbery.job != null) { Leave(); return; } P.Hold(.2f); G.rig.overrideOn = true; G.rig.ovPos = Vector3.Lerp(G.rig.ovPos, cam, 1 - Mathf.Exp(-dt * 6)); G.rig.ovLook = Vector3.Lerp(G.rig.ovLook, look, 1 - Mathf.Exp(-dt * 6)); G.rig.ovFov = fov; var v = P.transform.position; if (Dist(v, spot) > .12f) P.Nudge(spot, dt); P.FaceTo(spot + Dir(yaw) * 3, dt); Work(dt);
        if (On && JobUI.Button(JobUI.W - 260, JobUI.H - 74, 220, 46, "Step away", Key.Backspace, new Color(1, 1, 1, .12f), true, 20)) Leave();
    }
    protected virtual void Away(float dt) { } protected abstract void Work(float dt);
    public virtual void Enter() { if (On) return; if (Phone.IsOpen) Phone.Close(); if (P.InCar) P.ExitCar(true); station = this; P.Teleport(spot + Vector3.up * .03f, yaw); G.rig.yaw = yaw; G.rig.ovPos = G.cam.transform.position; G.rig.ovLook = G.cam.transform.position + G.cam.transform.forward * 3; G.SetMenu(true); JobUI.Swallow(); Unmark("post"); }
    public virtual void Leave() { if (!On) return; station = null; G.rig.overrideOn = false; G.SetMenu(false); JobHands.Off(P.body); }
    public override void End() { Leave(); Clean(); }
    protected Vector3 L(float x, float y, float z) => spot + Quaternion.Euler(0, yaw, 0) * new Vector3(x, y, z);
}

// ------------------------------------------------------------------ work with a vehicle of the company
public abstract class DriveShift : JobShift
{
    public Car van; protected JobRide ride = new JobRide(); protected float health0 = 100; int dents0; float awayT; protected bool Driving => van && P.Driving && P.car == van; protected float Speed => van ? van.rb.linearVelocity.magnitude : 0; public override bool CanEnd => !Busy; protected virtual bool Busy => false;
    protected void Vehicle(CarType type, Color paint, string sign, Color ink, Action<Deco, Bounds> dress)
    {
        Vector3 at = Place.car; float yaw = Place.carYaw; van = JobCar.Make(type, at, yaw, paint, sign, ink, dress); cars.Add(van); health0 = van.health; Mark("car", "Your vehicle", at, "C", true); ride.Start(van);
    }
    // the vehicle: wrecked, left behind, scratched
    protected bool CarOk(float dt)
    {
        if (!van || van.dead || van.Sinking || van.health < 22) { fines += 250; note = "You wrecked the company car."; job.m.rating = Mathf.Max(0, job.m.rating - .5f); job.m.warns++; Jobs.Finish(true); G.hud.Toast("THE COMPANY CAR IS WRECKED", JobUI.RED); return false; }
        float gap = Dist(P.transform.position, van.transform.position); if (Driving) { awayT = 0; Unmark("car"); } else if (gap > 14) Mark("car", "Your vehicle", van.transform.position, "C"); if (Driving) awayT = 0; else if (gap > 90) { awayT += dt; if (awayT > 2) Ask($"Go back to your vehicle   {Mathf.CeilToInt(Mathf.Max(0, 45 - awayT))}"); if (awayT > 45) { note = "You left the company car behind."; fines += 60; Jobs.Finish(true); return false; } } else awayT = Mathf.Max(0, awayT - dt);
        return true;
    }
    protected int Damage() { int d = Mathf.RoundToInt((health0 - van.health) * 2.2f); return van.dmg ? Mathf.Max(d, (van.dmg.Dents - dents0) * 6) : d; }
    protected void Repairs() { if (!van) return; int d = Damage(); if (d > 15) { fines += Mathf.Min(220, d); if (note == null) note = $"Damage to the vehicle: ${Mathf.Min(220, d)}."; } }
    public override void End() { if (van && P.car == van && Mathf.Abs(van.Speed) < 6) P.ExitCar(); Clean(); }
    protected bool Stopped(Vector3 at, float r) => Driving && Dist(van.transform.position, at) < r && Speed < 1.2f;
    // the test: gets in, and stands there with the car
    protected IEnumerator DriveTo(Vector3 at, float yaw, bool rough) { if (!van) yield break; if (!Driving) { if (P.InCar) P.ExitCar(true); P.EnterCar(van); yield return null; } if (rough) { van.rb.linearVelocity = van.transform.forward * 16; yield return Sec(.5f); van.dmg.Hit(van.transform.position + van.transform.forward * van.halfLength, -van.transform.forward, 9, 1, 1); ride.Shake(.4f); } PutCar(van, at, yaw); yield return Sec(.6f); }
}

// How it feels to sit in the back: braking, bends, bumps.
public class JobRide
{
    Car c; Vector3 last, acc; float t, crash; public float comfort = 1, worst; public int jolts; public string why;
    public void Start(Car car) { c = car; comfort = 1; worst = 0; jolts = 0; why = null; t = 0; last = car && car.rb ? car.rb.linearVelocity : Vector3.zero; acc = Vector3.zero; }
    public void Start2() { if (c && c.rb) { last = c.rb.linearVelocity; acc = Vector3.zero; } }      // standing: nothing is felt
    public void Shake(float k) { comfort = Mathf.Max(0, comfort - k); jolts++; why = "crash"; }
    // what was just felt, or null
    public string Tick(float dt)
    {
        if (!c || !c.rb || dt <= 0) return null; t -= dt; crash -= dt; var v = c.rb.linearVelocity; var a = (v - last) / Mathf.Max(dt, .004f); last = v; a.y *= .5f; acc = Vector3.Lerp(acc, Vector3.ClampMagnitude(a, 40), 1 - Mathf.Exp(-dt * 7)); float lat = Mathf.Abs(Vector3.Dot(acc, c.transform.right)), lon = Vector3.Dot(acc, c.transform.forward), up = Mathf.Abs(acc.y); float over = Mathf.Max(lat - 6.2f, Mathf.Max(-lon - 7, Mathf.Max(lon - 6.5f, up - 4.5f))); worst = Mathf.Max(worst, over); if (over > 0) comfort = Mathf.Max(0, comfort - Mathf.Min(over, 10) * dt * .055f); if (!c.AnyWheel) comfort = Mathf.Max(0, comfort - dt * .15f); if (over > 1.2f && t <= 0) { t = 5; jolts++; return why = -lon > lat && -lon > 7 ? "brake" : lat > 6 ? "bend" : up > 4 ? "bump" : "fast"; } return null;
    }
    public bool Crash(Car x, Collision k) { if (x != c || crash > 0) return false; float s = k.relativeVelocity.magnitude; if (s < 3.5f) return false; crash = 1.2f; comfort = Mathf.Max(0, comfort - Mathf.Clamp01(s / 22) * .5f); jolts++; why = "crash"; return true; }
}

// ------------------------------------------------------------------ company vehicles: an ordinary car with a box on its back, signs and stripes
public static class JobCar
{
    public static readonly List<Car> all = new List<Car>();
    public static Bounds Size(Car c)
    {
        var b = new Bounds(new Vector3(0, .8f, 0), new Vector3(c.halfWidth * 2, 1.2f, c.halfLength * 2)); bool first = true; foreach (var f in c.GetComponentsInChildren<MeshFilter>()) { if (!f.sharedMesh || f.name.StartsWith("job ")) continue; var m = f.sharedMesh.bounds; for (int i = 0; i < 8; i++) { var p = c.transform.InverseTransformPoint(f.transform.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); if (Mathf.Abs(p.x) > 2 || Mathf.Abs(p.z) > 5 || p.y > 4) continue; if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p); } } return b;
    }
    public static Car Make(CarType type, Vector3 pos, float yaw, Color paint, string sign, Color ink, Action<Deco, Bounds> dress)
    {
        foreach (var o in Car.all.ToArray()) if (o && !o.owned && !o.rare && o != Game.I.player.car && (o.transform.position - pos).sqrMagnitude < 30) { Car.all.Remove(o); Object.Destroy(o.gameObject); }
        var c = Car.Spawn(type, pos, yaw, paint); c.owned = true; c.handbrake = true; all.RemoveAll(x => !x); all.Add(c); var b = Size(c); if (dress != null) JobProps.Make("job body", d => dress(d, b), c.transform);
        if (!string.IsNullOrEmpty(sign)) { float w = Mathf.Min(1.7f, b.size.z * .42f); foreach (int s in new[] { -1, 1 }) Sign(c, new Vector3(s * (b.extents.x + .025f), b.min.y + b.size.y * .42f, -.1f), w, .24f, sign, ink, s < 0 ? 90 : -90); }
        return c;
    }
    public static void Sign(Car c, Vector3 at, float w, float h, string s, Color ink, float yaw) => RoomKind.Sign(c.transform, at, w, h, s, ink, yaw);
    // nobody needs it any more: gone if nobody looks, otherwise just a parked car
    public static void Drop(Car c) { if (!c) return; all.Remove(c); c.owned = false; var G = Game.I; if (G.player && G.player.car == c || c.dead) return; foreach (var p in Ped.all) if (p && p.rideCar == c) p.Unseat(true); if (c.driver) return; if (!G.NpcSees(c.transform.position) || (G.PlayerPos - c.transform.position).sqrMagnitude > 90 * 90) { Car.all.Remove(c); Object.Destroy(c.gameObject); } else { c.handbrake = true; Friends.Later(25, () => Late(c)); } }
    static void Late(Car c) { if (!c || c.owned || c.dead || Game.I.player.car == c) return; if (Game.I.NpcSees(c.transform.position)) { Friends.Later(20, () => Late(c)); return; } Car.all.Remove(c); Object.Destroy(c.gameObject); }
    // a closed box behind the driver (parcels, rubbish)
    public static void Box(Deco d, Bounds b, string mat, string stripe, float top, float front)
    {
        float x = b.extents.x + .05f, z0 = b.min.z - .06f, y0 = b.min.y + b.size.y * .34f; d.Box(mat, -x, x, y0, top, z0, front); d.Box(stripe, -x - .006f, x + .006f, y0 + .12f, y0 + .24f, z0 - .006f, front + .006f); d.Box("kit:PaintBlack", -x + .03f, x - .03f, y0 - .07f, y0, z0 + .02f, front - .02f); d.Box("kit:SteelDark", -.012f, .012f, y0 + .02f, top - .04f, z0 - .012f, z0); foreach (int s in new[] { -1, 1 }) { d.Box("kit:PaintRed", s * (x - .12f) - .06f, s * (x - .12f) + .06f, y0 + .06f, y0 + .2f, z0 - .012f, z0); d.Rod("kit:Steel", new Vector3(s * .08f, y0 + .5f, z0 - .03f), new Vector3(s * .08f, y0 + .95f, z0 - .03f), .012f); d.Box("kit:LightWarm", s * (x - .08f) - .05f, s * (x - .08f) + .05f, top - .08f, top - .03f, z0 - .012f, z0); }
    }
    public static void Beacon(Deco d, float y, float z, float w) { d.Box("kit:PaintBlack", -w, w, y, y + .05f, z - .09f, z + .09f); foreach (int s in new[] { -1, 1 }) d.Cyl("emit:warm", s * (w - .12f), y + .05f, z, .08f, .07f, .12f, 14); }
}

// ------------------------------------------------------------------ things made of simple shapes (the same palettes as the rooms)
public static class JobProps
{
    static readonly Dictionary<string, GameObject> store = new Dictionary<string, GameObject>(); static Transform shelf;
    public static GameObject Make(string name, Action<Deco> draw, Transform parent = null, bool inside = false, bool solid = false, int layer = 0)
    {
        int h = 17; foreach (char c in name) h = h * 31 + c; var d = new Deco(h & 0xffff); draw(d); var go = new GameObject(name) { layer = layer }; if (parent) go.transform.SetParent(parent, false); var all = new Dictionary<string, MB>();
        foreach (var kv in d.parts)
        {
            string key = kv.Key; int c = key.IndexOf(':'); string g = c > 0 ? key.Substring(0, c) : key, v = c > 0 ? key.Substring(c + 1) : ""; bool kit = g == "kit", plain = HomeMats.Plain(g); if (!kit && !plain) { all[key] = kv.Value; continue; } string to = kit ? "kit" : g; if (!all.TryGetValue(to, out var m)) all[to] = m = new MB(); var uv = kit ? Kit.Uv(v, inside ? Kit.LIT_ROW : 0) : HomeMats.Cell(v); int o = m.v.Count; m.v.AddRange(kv.Value.v); m.n.AddRange(kv.Value.n); for (int i = 0; i < kv.Value.v.Count; i++) m.uv.Add(uv); foreach (int i in kv.Value.t) m.t.Add(i + o);
        }
        foreach (var kv in all) { if (kv.Value.t.Count == 0) continue; string key = kv.Key; bool bumpy = key.StartsWith("paint") || key.StartsWith("stucco") || key == "concrete" || key == "gravel" || key == "floor:concrete"; var g = new GameObject("job " + key) { layer = layer }; g.transform.SetParent(go.transform, false); g.AddComponent<MeshFilter>().sharedMesh = bumpy ? kv.Value.ToMesh(key) : RoomKind.ToMesh(kv.Value, key); g.AddComponent<MeshRenderer>().sharedMaterial = key == "kit" ? Kit.Mat : HomeMats.Get(key, inside); }
        if (solid) foreach (var (c, s, y) in d.solids) { var o = new GameObject("solid") { layer = layer }; o.transform.SetParent(go.transform, false); o.transform.localPosition = c; o.transform.localRotation = Quaternion.Euler(0, y, 0); o.AddComponent<BoxCollider>().size = s; }
        return go;
    }
    // the same thing again: the meshes are shared
    public static GameObject Copy(string name, Action<Deco> draw, bool inside = false, bool solid = false, int layer = 0) { if (!shelf) { shelf = new GameObject("Job props").transform; shelf.gameObject.SetActive(false); store.Clear(); } if (!store.TryGetValue(name, out var o) || !o) store[name] = o = Make(name, draw, shelf, inside, solid, layer); var g = Object.Instantiate(o); g.name = name; g.transform.SetParent(null); return g; }
    public static GameObject Parcel(int kind) => Copy("parcel" + kind, d => { float w = .3f + kind * .06f, h = .22f + kind % 2 * .1f, l = .26f + kind % 3 * .05f; d.Box("kit:Cardboard", -w / 2, w / 2, 0, h, -l / 2, l / 2); d.Box("kit:Paper", -.03f, .03f, h, h + .002f, -l / 2, l / 2); d.Box("kit:PaintWhite", w * .05f, w * .4f, h * .3f, h * .75f, -l / 2 - .002f, -l / 2); d.Box("kit:PaintBlack", w * .09f, w * .3f, h * .38f, h * .5f, -l / 2 - .003f, -l / 2 - .002f); if (kind % 2 == 1) d.Box("kit:PaintRed", -w * .42f, -w * .1f, h * .3f, h * .7f, -l / 2 - .002f, -l / 2); });
    public static GameObject HotBag() => Copy("hotbag", d => { d.Box("kit:PaintRed", -.23f, .23f, 0, .24f, -.21f, .21f); d.Box("kit:PaintBlack", -.235f, .235f, .2f, .22f, -.215f, .215f); d.Box("kit:Reflective", -.2f, .2f, .07f, .12f, -.213f, -.21f); d.Rod("kit:PaintBlack", new Vector3(-.1f, .27f, 0), new Vector3(.1f, .27f, 0), .012f); d.Rod("kit:PaintBlack", new Vector3(-.1f, .24f, 0), new Vector3(-.1f, .27f, 0), .01f); d.Rod("kit:PaintBlack", new Vector3(.1f, .24f, 0), new Vector3(.1f, .27f, 0), .01f); });
    public static GameObject Bin(int kind) => Copy("bin" + kind, d => { string m = kind == 1 ? "kit:PaintBlue" : kind == 2 ? "kit:PaintGreen" : "kit:PlasticBlack"; d.Tri4(m, new Vector3(-.27f, .1f, -.3f), new Vector3(-.31f, .98f, -.36f), new Vector3(.31f, .98f, -.36f), new Vector3(.27f, .1f, -.3f)); d.Tri4(m, new Vector3(.27f, .1f, .26f), new Vector3(.31f, .98f, .34f), new Vector3(-.31f, .98f, .34f), new Vector3(-.27f, .1f, .26f)); d.Tri4(m, new Vector3(-.27f, .1f, .26f), new Vector3(-.31f, .98f, .34f), new Vector3(-.31f, .98f, -.36f), new Vector3(-.27f, .1f, -.3f)); d.Tri4(m, new Vector3(.27f, .1f, -.3f), new Vector3(.31f, .98f, -.36f), new Vector3(.31f, .98f, .34f), new Vector3(.27f, .1f, .26f)); d.Box(m, -.33f, .33f, .98f, 1.03f, -.38f, .37f); d.Rod("kit:PaintBlack", new Vector3(-.26f, .97f, .41f), new Vector3(.26f, .97f, .41f), .016f); foreach (int s in new[] { -1, 1 }) d.Slab("kit:Rubber", s * .26f, .1f, .24f, .06f, .2f, .2f, 45); d.Box(m, -.26f, .26f, .08f, .12f, -.29f, .25f); });
    public static GameObject Broom() => Copy("broom", d => { d.Box("kit:PaintRed", -.22f, .22f, .06f, .1f, -.03f, .03f); d.Box("kit:WoodDark", -.21f, .21f, 0, .06f, -.028f, .028f); d.Rod("kit:Wood", new Vector3(0, .1f, 0), new Vector3(0, 1.42f, 0), .013f); });
    public static GameObject Bag(int kind) => Copy("trash" + kind, d => { d.Soft("kit:PlasticBlack", 0, .24f, 0, .46f, .48f, .42f, .14f, 0, kind * 25, 4); d.Soft("kit:PlasticBlack", 0, .51f, 0, .1f, .1f, .1f, .03f); });
    public static GameObject Litter(int kind) => Copy("litter" + kind, d => { var r = new System.Random(kind * 7 + 3); for (int i = 0; i < 9; i++) { float a = (float)r.NextDouble() * 6.28f, s = (float)r.NextDouble() * .42f; string m = new[] { "kit:Paper", "kit:PaintRed", "kit:Cardboard", "kit:PaintWhite", "kit:Alu", "kit:PaintGreen" }[r.Next(6)]; if (i % 3 == 0) d.Cyl(m, Mathf.Cos(a) * s, 0, Mathf.Sin(a) * s, .035f, .042f, .1f, 10); else d.Slab(m, Mathf.Cos(a) * s, .012f + i * .002f, Mathf.Sin(a) * s, .13f, .006f, .09f, (float)r.NextDouble() * 14, (float)r.NextDouble() * 180, (float)r.NextDouble() * 10); } });
    public static GameObject Cone() => Copy("cone", d => { d.Box("kit:PaintOrange", -.19f, .19f, 0, .03f, -.19f, .19f); d.Cyl("kit:PaintOrange", 0, .03f, 0, .15f, .03f, .62f, 16); d.Cyl("kit:PaintWhite", 0, .24f, 0, .105f, .08f, .12f, 16); d.Cyl("kit:PaintWhite", 0, .44f, 0, .065f, .048f, .08f, 16); });
    public static GameObject Plate(int dish) => Copy("plate" + dish, d => { d.Cyl("kit:PaintWhite", 0, 0, 0, .09f, .135f, .018f, 26); string[] a = { "kit:PaintRed", "kit:PaintGreen", "kit:PaintYellow", "kit:WoodDark", "kit:PaintOrange", "kit:Cardboard" }; for (int i = 0; i < 5; i++) { float q = i * 1.257f; d.Soft(a[(dish + i % 3) % 6], Mathf.Cos(q) * .045f, .03f, Mathf.Sin(q) * .045f, .07f, .035f, .06f, .015f, 0, i * 40); } });
    public static GameObject Tray() => Copy("tray", d => { d.Cyl("kit:PaintBlack", 0, 0, 0, .2f, .215f, .014f, 30); d.Cyl("kit:SteelDark", 0, .012f, 0, .19f, .19f, .003f, 30); });
    public static GameObject Glass(string liquid) => Copy("drink" + liquid, d => { d.Cyl("glass", 0, 0, 0, .035f, .042f, .14f, 16, false); d.Cyl(liquid, 0, .006f, 0, .032f, .038f, .1f, 16); d.Cyl("kit:GlassFrost", 0, 0, 0, .034f, .035f, .008f, 16); });
    public static GameObject Sack() => Copy("sack", d => { d.Soft("kit:Paper", 0, .09f, 0, .56f, .18f, .36f, .07f); d.Box("kit:PaintBlue", -.15f, .15f, .176f, .181f, -.1f, .1f); });
    public static GameObject Beam() => Copy("plank", d => { d.Box("wood:oak", -1.1f, 1.1f, 0, .06f, -.1f, .1f); });
    public static GameObject Tyre() => Copy("tyre", d => { d.Lathe("kit:Rubber", 0, 0, 0, 24, .2f, 0, .3f, .0f, .335f, .03f, .335f, .19f, .3f, .22f, .2f, .22f, .2f, 0); d.Cyl("kit:Alu", 0, .03f, 0, .2f, .2f, .15f, 20); });
}

// ------------------------------------------------------------------ what the arms do at work: carrying, pushing, sweeping, reaching for something on the counter. The thing they carry goes along.
[DefaultExecutionOrder(57)]
public class JobHands : MonoBehaviour
{
    public enum P { None, Box, Tray, Push, Broom, Reach, Both, Signal, Low, Shoulder }
    HumanBody h; Transform spine, chest, head, uL, fL, hL, uR, fR, hR; bool ok, axes; float w, sc = 1, t; P cur, next; Vector3 fgR, plR, fgL, plL, sa, sb; public GameObject prop; public Vector3 a, b; public int sig; public float work, dist = .72f, high = .96f, sag; public P Now => next;
    public static JobHands On(HumanBody x) { var j = x.GetComponent<JobHands>(); if (!j) { j = x.gameObject.AddComponent<JobHands>(); j.Setup(x); } return j; }
    public static JobHands Of(HumanBody x) => x ? x.GetComponent<JobHands>() : null;
    public static void Off(HumanBody x) { var j = Of(x); if (j) j.Set(P.None); }
    void Setup(HumanBody x) { h = x; Transform F(string n) => HumanBody.Find(x.transform, n); spine = F("spine"); chest = F("chest"); head = F("head"); uL = F("upperarm.L"); fL = F("forearm.L"); hL = F("hand.L"); uR = F("upperarm.R"); fR = F("forearm.R"); hR = F("hand.R"); ok = spine && chest && head && uL && fL && hL && uR && fR && hR; sc = x.hipHeight / .96f; x.layered = true; axes = x.HandAxes(true, out fgR, out plR) && x.HandAxes(false, out fgL, out plL); }
    public void Set(P p, GameObject o = null) { if (prop && prop != o) Destroy(prop); prop = o; if (next != p) t = 0; next = p; if (p != P.None) enabled = true; }
    public GameObject Let() { var o = prop; prop = null; next = P.None; return o; }      // puts it down: whoever asks gets the thing
    static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .004f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize(); float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var elbow = a.position + dir * x + pl * hh;
        a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation, w); b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    void R(Vector3 to, Vector3 pole, float k) => IK(uR, fR, hR, to, pole, k); void L(Vector3 to, Vector3 pole, float k) => IK(uL, fL, hL, to, pole, k);
    void HR(Vector3 fingers, Vector3 palm, float k) { if (axes) hR.rotation = Quaternion.Slerp(hR.rotation, Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(fgR, plR)), k); } void HL(Vector3 fingers, Vector3 palm, float k) { if (axes) hL.rotation = Quaternion.Slerp(hL.rotation, Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(fgL, plL)), k); }
    void Bend(float x, float y, Vector3 r) { spine.rotation = Quaternion.AngleAxis(x, r) * spine.rotation; chest.rotation = Quaternion.AngleAxis(y, r) * chest.rotation; }
    void Prop(Vector3 p, Quaternion q) { if (prop) prop.transform.SetPositionAndRotation(p, q); }
    void OnDestroy() { if (prop) Destroy(prop); }
    void LateUpdate()
    {
        float dt = Time.deltaTime; t += dt; if (cur != next) { w = Mathf.MoveTowards(w, 0, dt * 6); if (w <= 0 || cur == P.None) { cur = next; w = cur == P.None ? 0 : w; } } else w = Mathf.MoveTowards(w, cur == P.None ? 0 : 1, dt * 4.5f); if (w <= .001f && cur == P.None && next == P.None) { enabled = false; return; } if (!ok || !h.anim || !h.anim.enabled) return;
        float k = Mathf.SmoothStep(0, 1, w); Vector3 f = transform.forward, r = transform.right, u = Vector3.up, me = transform.position, c = chest.position; sag = Mathf.MoveTowards(sag, 0, dt * 2); sa = Vector3.Lerp(sa, a, 1 - Mathf.Exp(-dt * 12)); sb = Vector3.Lerp(sb, b, 1 - Mathf.Exp(-dt * 12)); if ((sa - a).sqrMagnitude > 4) sa = a; if ((sb - b).sqrMagnitude > 4) sb = b; var face = Quaternion.LookRotation(f, u);
        switch (cur)
        {
            case P.Box: { var p = c + (f * .37f - u * (.20f + sag * .2f)) * sc; R(p + (r * .19f - f * .02f - u * .02f) * sc, r * .7f - u, k); L(p + (-r * .19f - f * .02f - u * .02f) * sc, -r * .7f - u, k); HR((f * .8f + u * .25f).normalized, -r, k * .8f); HL((f * .8f + u * .25f).normalized, r, k * .8f); Bend(-3 * k, -3 * k, r); Prop(p - u * .12f, face); break; }
            case P.Low: { var p = c + (f * .30f - u * .46f) * sc; R(p + r * .2f * sc, r - u, k); L(p - r * .2f * sc, -r - u, k); Bend(5 * k, 4 * k, r); Prop(p - u * .1f, face); break; }
            case P.Shoulder: { var p = uR.position + (u * .13f - f * .02f) * sc; R(p + (f * .26f + u * .06f + r * .08f) * sc, r - u * .4f, k); HR((u * .6f - f * .5f).normalized, -f, k * .5f); Bend(0, 4 * k, r); Prop(p + u * .02f, face * Quaternion.Euler(0, 90, 0)); break; }
            case P.Tray: { var p = c + (f * .30f + r * .24f + u * .06f) * sc; R(p - u * .02f, r * .6f - u, k); HR((f * .75f + r * .5f).normalized, u, k); Prop(hR.position + (f * .07f + r * .03f + u * .035f) * sc, face); break; }
            case P.Push: { var p = me + f * dist; float y = me.y + high; R(new Vector3(p.x, y, p.z) + r * .2f - f * .28f, r * .5f - u, k); L(new Vector3(p.x, y, p.z) - r * .2f - f * .28f, -r * .5f - u, k); Bend(6 * k, 5 * k, r); Prop(p, face); break; }
            case P.Broom: { float s = work > 0 ? Mathf.Sin(t * 7) : 0; var top = c + (f * .20f + r * .12f + u * .02f) * sc; var foot = me + f * (.72f + s * .22f) + r * (.05f - s * .1f); foot.y = me.y + .02f; var ax = (top - foot).normalized; R(top - ax * .04f, r - u * .6f, k); L(Vector3.Lerp(foot, top, .55f), -r - u * .6f, k); Bend((8 + s * 4) * k, 6 * k, r); Prop(foot, Quaternion.LookRotation(Vector3.Cross(r, ax), ax)); break; }
            case P.Reach: R(sa, r * .7f - u, k); HR((sa - uR.position).normalized, (-u - r * .2f).normalized, k * .5f); if (prop) Prop(hR.position + (hR.rotation * fgR * .08f + hR.rotation * plR * .03f) * sc, face); break;
            case P.Both: R(sa, r * .7f - u, k); L(sb, -r * .7f - u, k); break;
            // crane signals: 1 up (arm raised, circling), 2 down (arm low, circling), 3 left, 4 right, 5 stop (both arms out), 6 hook on (thumbs together)
            case P.Signal: { float s = t * 6; Vector3 ci = (r * Mathf.Cos(s) + f * Mathf.Sin(s)) * .07f; Vector3 hp = head.position; if (sig == 1) { R(hp + (r * .22f + u * .34f) * sc + ci, r - f, k); HR(u, f, k); } else if (sig == 2) { R(c + (r * .42f - u * .34f + f * .1f) * sc + ci, r - f, k); HR(-u, f, k); } else if (sig == 3) { L(uL.position - r * .55f * sc + f * .05f, -u, k); HL(-r, f, k); R(c + (f * .26f - u * .2f + r * .1f) * sc, r - u, k); } else if (sig == 4) { R(uR.position + r * .55f * sc + f * .05f, -u, k); HR(r, f, k); L(c + (f * .26f - u * .2f - r * .1f) * sc, -r - u, k); } else if (sig == 5) { R(uR.position + r * .55f * sc, -u, k); L(uL.position - r * .55f * sc, -u, k); HR(r, -u, k); HL(-r, -u, k); } else if (sig == 6) { R(c + (f * .33f + r * .05f + u * .05f) * sc, r - u, k); L(c + (f * .33f - r * .05f + u * .05f) * sc, -r - u, k); } break; }
        }
    }
}

// ------------------------------------------------------------------ doors somebody can be waiting behind: shop and house fronts on a street, with a number
public struct JobDoor { public Vector3 pos, nrm; public string name; public float yaw => Mathf.Atan2(nrm.x, nrm.z) * Mathf.Rad2Deg; }
public static class JobDoors
{
    static readonly List<int> buf = new List<int>();
    public static List<JobDoor> Find(Vector3 around, float rmin, float rmax, int n, float gap = 30)
    {
        var l = new List<JobDoor>(); buf.Clear(); buf.AddRange(World.Near(World.shopGrid, around, rmax)); for (int i = buf.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); int x = buf[i]; buf[i] = buf[k]; buf[k] = x; } int tries = 0;
        foreach (int id in buf) { if (l.Count >= n || ++tries > 500) break; var u = World.shopUnits[id]; if (u.off || u.pos.y > .06f || !World.InBounds(u.pos, -30)) continue; var p = u.pos + u.nrm * 1.35f; p.y = World.CURB; float d = Vector3.Distance(Flat(p), Flat(around)); if (d < rmin || d > rmax || Close(l, p, gap) || World.Lake(p) || World.NearestEdge(u.pos + u.nrm * 9, 20, true, 5, out _, out _) < 0 || !World.FrontClear(u, 0)) continue; l.Add(new JobDoor { pos = p, nrm = u.nrm, name = Address(p) }); }
        for (int i = 0; l.Count < n && i < 90; i++) { if (!World.RandomWalkNear(around, rmin, rmax, out int w, out float s)) continue; var p = World.walks[w].Eval(s, out _); p.y = World.CURB; if (Close(l, p, gap) || World.Lake(p) || World.Built(p)) continue; var o = World.FromRoad(p); l.Add(new JobDoor { pos = p + o * .4f, nrm = -o, name = Address(p) }); }
        return l;
    }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; } static bool Close(List<JobDoor> l, Vector3 p, float gap) { foreach (var d in l) if ((Flat(d.pos) - Flat(p)).sqrMagnitude < gap * gap) return true; return false; }
    public static string Address(Vector3 p) { string s = World.Location(p, out var d); int n = 100 + Mathf.Abs(Mathf.RoundToInt(p.x * .7f) * 31 + Mathf.RoundToInt(p.z * .7f) * 17) % 880; return $"{n} {(string.IsNullOrEmpty(s) ? d : s)}"; }
    // a place beside the road in front of it, for a car
    public static void Kerb(Vector3 at, out Vector3 p, out float yaw) { p = at; yaw = 0; int e = World.NearestEdge(at, 60, true, 5, out float t, out _); if (e < 0) return; var E = World.edges[e]; float s = Vector3.Dot(at - E.At(t), E.right) >= 0 ? 1 : -1; if (s < 0 && E.rev >= 0) { E = World.edges[E.rev]; t = E.len - t; s = 1; } p = E.At(Mathf.Clamp(t, 3, Mathf.Max(3, E.len - 3))) + E.right * (s * (E.halfW - 1.2f)); yaw = Mathf.Atan2(E.dir.x * s, E.dir.z * s) * Mathf.Rad2Deg; }
}
