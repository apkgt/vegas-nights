using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum RobKind { Mart, Clothes, Dealer, Paint, Guns, Casino, Gas, Bank, Jeweller, Atm, Van }

// One place that can be robbed. value is what it holds on a good day, cooldown the seconds until it opens again after a robbery.
public class RobPlace
{
    public RobKind kind; public string name; public Vector3 pos; public float cooldown; public int value;
    public StoreSpot store; public Room room; public Vector3 clerkPos, till, spot, door, Out = Vector3.forward; public float clerkYaw;
    public readonly List<RobActor> people = new List<RobActor>(); public RobActor clerk; public bool peopled, clerkGone, alarmed, tillEmpty; public GameObject tape; public float share = 1;
    public bool Closed => cooldown > 0; public bool Street => kind == RobKind.Atm || kind == RobKind.Van;
    public string Letter => kind == RobKind.Bank ? "B" : kind == RobKind.Jeweller ? "J" : kind == RobKind.Gas ? "F" : kind == RobKind.Atm ? "A" : kind == RobKind.Van ? "V" : "$";
    public Color Colour => kind == RobKind.Bank ? new Color(.45f, 1f, .75f) : kind == RobKind.Jeweller ? new Color(.75f, .85f, 1f) : kind == RobKind.Gas ? new Color(1f, .75f, .35f) : kind == RobKind.Atm ? new Color(.6f, .8f, 1f) : new Color(1f, .9f, .4f);
    public bool Near(Vector3 p, float r) { float x = p.x - pos.x, z = p.z - pos.z; return x * x + z * z < r * r; }
}

// What you are in the middle of. The HUD shows these fields.
public abstract class RobJob
{
    public RobPlace place; public RobInfo info; public string stage = "", hint = ""; public float bar = -1, fear = -1, timer = -1, age; public int cash = -1; public bool over; public Color tone = new Color(1f, .82f, .48f);
    protected RobJob(RobPlace p) { place = p; info = new RobInfo { place = p.name, kind = p.kind.ToString().ToLower(), pos = p.pos }; }
    protected static Game G => Game.I;
    public abstract void Tick(float dt); public virtual void Abort(string why) { over = true; }
}

// Robberies: who can be robbed, the hold-up itself, the bag of money, the call to the police, and whether you get away with it.
// Other parts: RobberyPlaces.cs (where), RobberyPeople.cs (who), RobberyBank.cs (the big one), RobberyStreet.cs (ATMs, armoured van).
public static partial class Robbery
{
    public static readonly List<RobPlace> places = new List<RobPlace>(); public static RobJob job; public static bool inited;
    // money in the bag that is not yours yet, and what it adds up to over the years
    public static int hot, total, jobsDone, best; public static readonly List<RobInfo> haul = new List<RobInfo>();
    public static string prompt; public static float hold = -1;      // the line above the prompt of the HUD, and a ring that fills while E is held
    static Game G => Game.I; static bool wasBusy; static float quietT, peopleT, spawnT, aimT, shoutT; static RobPlace aimAt;
    // the automated test presses these
    public static bool ctlE, ctlEDown, calm;      // calm: no clerk pulls a gun

    public struct Rule { public int lo, hi, s0, s1; public float delay, fill, gunman, alarm; }
    static readonly Rule[] RULES = {
        new Rule { lo = 260, hi = 950, s0 = 1, s1 = 2, delay = 8, fill = 9, gunman = .15f, alarm = .30f },         // Mart
        new Rule { lo = 420, hi = 1250, s0 = 1, s1 = 2, delay = 9, fill = 10, gunman = .08f, alarm = .35f },       // Clothes
        new Rule { lo = 1500, hi = 4200, s0 = 2, s1 = 2, delay = 7, fill = 12, gunman = .10f, alarm = .45f },      // Dealer
        new Rule { lo = 400, hi = 1400, s0 = 1, s1 = 2, delay = 9, fill = 10, gunman = .15f, alarm = .25f },       // Paint
        new Rule { lo = 700, hi = 1900, s0 = 2, s1 = 3, delay = 5, fill = 11, gunman = .35f, alarm = .35f },       // Guns
        new Rule { lo = 9000, hi = 22000, s0 = 3, s1 = 4, delay = 2, fill = 20, gunman = 0, alarm = .9f },         // Casino
        new Rule { lo = 300, hi = 1150, s0 = 2, s1 = 2, delay = 7, fill = 9, gunman = .18f, alarm = .30f },        // Gas
        new Rule { lo = 60000, hi = 180000, s0 = 4, s1 = 4, delay = 0, fill = 25, gunman = 0, alarm = 1 },         // Bank
        new Rule { lo = 6000, hi = 16000, s0 = 3, s1 = 3, delay = 4, fill = 14, gunman = .06f, alarm = .65f },     // Jeweller
        new Rule { lo = 200, hi = 900, s0 = 1, s1 = 1 }, new Rule { lo = 12000, hi = 30000, s0 = 3, s1 = 3 } };    // ATM, van
    public static Rule Rules(RobKind k) => RULES[(int)k]; public static int Most(RobKind k) => RULES[(int)k].hi; public static float FillTime(RobKind k) => RULES[(int)k].fill; public static float DelayOf(RobKind k) => RULES[(int)k].delay;
    public static int StarsOf(RobKind k) { var r = RULES[(int)k]; return Random.Range(r.s0, r.s1 + 1); }
    public static int Amount(RobPlace p) { var r = RULES[(int)p.kind]; return Mathf.Max(20, Mathf.RoundToInt(Random.Range(r.lo, (float)r.hi) * p.share / 10f) * 10); }
    public const float CLOSED = 480;      // a robbed place opens again after 8 minutes

    // ------------------------------------------------------------------ every frame (Modules.Tick)
    public static void Tick(float dt)
    {
        // a mistake in here must never stop the rest of the game
        try { Frame(dt); } catch (System.Exception x) { if (Time.unscaledTime > errT) { errT = Time.unscaledTime + 3; Debug.LogException(x); } }
    }
    static float errT;
    static void Frame(float dt)
    {
        if (!inited) Init(); if (!G.started || !G.player) return; shoutT -= dt; ReadKeys(); fired = FiredNow(); prompt = null; hold = -1;
        Losses(); Calls(dt); People(dt); Cooldowns(dt); Windows();
        if (job != null) { job.age += dt; job.Tick(dt); if (job.over) job = null; } else Look(dt);
        Street(dt); Siege(dt); Secure(dt); Room.Lamps(dt); Racks(dt); BankTick(dt); GunMods.Tick(dt); G.hud.RobTick(dt);
    }
    static bool eDown, eHeld, fired; public static bool EDown => eDown; public static bool EHeld => eHeld; public static bool Fired => fired;
    static void ReadKeys()
    {
        var k = Keyboard.current; bool ok = OnFoot && !G.menu && !G.mapOpen && !G.hud.Talking, keys = ok && k != null && !G.rig.overrideOn && !Services.TakesE; eDown = ok && ctlEDown || keys && k.eKey.wasPressedThisFrame; eHeld = ok && (ctlE || ctlEDown) || keys && k.eKey.isPressed; ctlEDown = false;
    }
    public static bool OnFoot => G.player && !G.paused && !G.player.InCar && !G.player.IsDown && !G.busy && !G.player.Swimming;
    public static bool Armed { get { var g = G.player.gun; return g != Gun.Fists && !Combat.Def(g).thrown; } }
    // a round has just left the player's gun
    static Gun lastGun; static int lastClip; static bool FiredNow() { var p = G.player; int n = p.clip[(int)p.gun]; bool f = p.gun == lastGun && p.gun != Gun.Fists && !Combat.Def(p.gun).thrown && n < lastClip; lastGun = p.gun; lastClip = n; return f; }
    // is the gun really on this person: up, close enough, and nothing solid in between
    public static bool Threat => OnFoot && Armed && !G.menu && !G.hud.Talking && (G.player.Aiming || G.player.armed && G.player.armed.aiming);
    public static bool Aimed(RobActor a, float max = 15)
    {
        if (!Threat || !a || !a.Alive) return false; var p = G.player; var eye = p.transform.position + Vector3.up * (p.crouching ? 1f : 1.5f); var c = a.Chest; var to = c - eye; float d = to.magnitude; if (d > max) return false; if (p.Target && p.Target == a.ped) return true;
        var dir = (p.AimPoint - eye).normalized; float al = Vector3.Dot(to, dir); if (al < .1f || (to - dir * al).magnitude > .42f + d * .045f) return false; return !Physics.Linecast(eye, c + Vector3.up * .2f, out _, Game.GroundMask, QueryTriggerInteraction.Ignore);
    }
    static Vector3 Feet => G.player.transform.position;
    public static float FlatDist(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); } static float Flat(Vector3 a, Vector3 b) => FlatDist(a, b);

    // ------------------------------------------------------------------ starting one
    static void Look(float dt)
    {
        RobActor t = null; foreach (var a in RobActor.all) if (a && a.place != null && !a.place.Closed && a.Here && a.role != RobActor.Role.Customer && Aimed(a, 13)) { t = a; break; }
        if (t) { if (aimAt != t.place) { aimAt = t.place; aimT = 0; } aimT += dt; if (aimT > .22f) Begin(t.place); return; } aimT = 0; aimAt = null;
        // a customer with a gun in the face does not wait for an explanation
        foreach (var a in RobActor.all) if (a && a.Here && a.role == RobActor.Role.Customer && a.mood == RobActor.Mood.Work && Aimed(a, 10)) a.Set(Random.value < .5f ? RobActor.Mood.Cower : RobActor.Mood.Flee);
        if (fired) foreach (var a in RobActor.all) if (a && a.Here && a.mood == RobActor.Mood.Work && (a.transform.position - Feet).sqrMagnitude < 15 * 15 && SameSpace(a.transform.position)) { if (a.role == RobActor.Role.Customer) a.Set(Random.value < .4f ? RobActor.Mood.Cower : RobActor.Mood.Flee); else if (a.role != RobActor.Role.Guard) { a.fear = .6f; a.Set(RobActor.Mood.Hands); if (!a.place.alarmed && Random.value < .5f) { a.place.alarmed = true; a.PressAlarm(); Call(a.place, 11, 1, "SHOTS FIRED"); } } else a.Draw(a.gun); }
        // told to: the bank has no till to walk up to
        if (Armed && OnFoot) foreach (var p in places) if (p.kind == RobKind.Bank && !p.Closed && p.peopled && p.room != null && p.room.Inside(Feet)) { prompt = "Press <b>E</b> to hold up the bank"; if (eDown) Begin(p); break; }
        // the first few times: how it is done
        if (tips < 3 && tipT < Time.time && Armed && OnFoot) foreach (var a in RobActor.all) if (a && a.role == RobActor.Role.Clerk && a.mood == RobActor.Mood.Work && !a.place.Closed && (a.transform.position - Feet).sqrMagnitude < 36 && SameSpace(a.transform.position)) { tips++; tipT = Time.time + 120; G.hud.Toast("AIM AT THE CLERK TO ROB THE PLACE", new Color(1f, .72f, .35f)); break; }
        if (job == null) Till();
    }
    static int tips; static float tipT;
    static bool SameSpace(Vector3 p) => Room.At(p) == Room.At(Feet);
    public static RobPlace PlaceOf(StoreSpot s) { foreach (var p in places) if (p.store == s) return p; return null; }
    // Shops.cs asks: is there anybody to sell you something?
    public static bool Hides(StoreSpot s) { var p = PlaceOf(s); return p != null && (p.Closed || job != null && job.place == p || p.clerkGone || Threat && p.clerk && Aimed(p.clerk)); }
    public static bool CanRob(StoreSpot s) { var p = PlaceOf(s); return p != null && !p.Closed && Armed && OnFoot && job == null; }
    public static void BeginAt(StoreSpot s) { var p = PlaceOf(s); if (p != null) Begin(p); }
    public static void Begin(RobPlace p)
    {
        if (p == null || p.Closed || job != null || G.busy) return; if (!p.peopled) FillWithPeople(p, true); else Flush(p); job = p.kind == RobKind.Bank ? (RobJob)new BankJob(p) : new StoreJob(p); G.hud.Prompt(null); G.PanicAround(p.pos, 12); Bus.Emit("crime", "robbery:" + p.kind.ToString().ToLower());
        foreach (var a in p.people) if (a && a.Here && a.role == RobActor.Role.Customer && a.mood == RobActor.Mood.Work) { bool run = Random.value < .4f; a.Set(run ? RobActor.Mood.Flee : RobActor.Mood.Cower); if (run && !p.alarmed) Call(p, 17, 1, "ROBBERY REPORTED"); }
    }
    public static bool Shout(string[] lines) { if (shoutT > 0) return false; shoutT = .9f; if (!G.hud.Speaking) G.hud.Say("You", lines[Random.Range(0, lines.Length)], 1.6f); Sfx.At(Sfx.Grunt, Feet + Vector3.up * 1.6f, .5f, .92f, 30); return true; }
    // the till of a place whose clerk is gone
    static void Till()
    {
        if (!OnFoot) return; foreach (var p in places) { if (!p.clerkGone || p.tillEmpty || p.Closed || p.kind == RobKind.Bank || !p.Near(Feet, 12) || Flat(p.till, Feet) > 2.1f) continue; prompt = "Hold <b>E</b> to empty the till"; if (eHeld) { job = new StoreJob(p, true); } return; }
    }

    // ------------------------------------------------------------------ the police are called
    class Report { public RobPlace p; public float t; public int stars; public string why; }
    static readonly List<Report> phone = new List<Report>();
    public static int CallsPending => phone.Count; public static float NextCall { get { float m = -1; foreach (var c in phone) if (m < 0 || c.t < m) m = c.t; return m; } }
    public static void Call(RobPlace p, float delay, int stars, string why) { if (Crime.Busy(p)) return; foreach (var c in phone) if (c.p == p) { c.t = Mathf.Min(c.t, delay); if (stars > c.stars) { c.stars = stars; c.why = why; } return; } phone.Add(new Report { p = p, t = delay, stars = stars, why = why }); }
    static void Calls(float dt)
    {
        for (int i = phone.Count - 1; i >= 0; i--) { var c = phone[i]; c.t -= dt; if (c.t > 0) continue; phone.RemoveAt(i); if (G.busy) continue; G.RobHeat(c.stars, c.why, c.p.pos); Bus.Emit("crime", "call:" + c.p.kind.ToString().ToLower()); }
    }
    public static void Hasten(RobPlace p, float by) { foreach (var c in phone) if (c.p == p) c.t = Mathf.Max(1, c.t - by); }

    // ------------------------------------------------------------------ loot
    public static void Took(RobInfo info, int amount, bool announce = true)
    {
        if (amount <= 0) return; hot += amount; quietT = 0; bool first = !haul.Contains(info); if (first) { info.amount = 0; info.clean = false; haul.Add(info); } info.amount += amount; if (!announce) return; Sfx.Play(Sfx.Cash); G.hud.Toast($"+${amount:N0}", new Color(1f, .72f, .35f)); if (first) Announce(info);
    }
    static readonly HashSet<RobInfo> told = new HashSet<RobInfo>();
    public static void Announce(RobInfo info) { if (info.amount > 0 && told.Add(info)) Bus.Emit("robbed", info); }
    // without stars and without anybody on the phone to the police the money is yours. "robbed" has gone out once when the bag was taken;
    // "robbed.clean" follows with the same RobInfo (clean set, final amount).
    static void Secure(float dt)
    {
        if (hot <= 0) { quietT = 0; return; } bool calm = G.wanted == 0 && !G.busy && phone.Count == 0 && (job == null || job.place.Street || Flat(job.place.pos, Feet) > 60); quietT = calm ? quietT + dt : 0; if (quietT < 3.5f) return;
        G.money += hot; total += hot; jobsDone++; best = Mathf.Max(best, hot); Sfx.Play(hot >= 5000 ? Sfx.Jackpot : Sfx.Cash); if (hot >= 5000) G.hud.Big("GOT AWAY", new Color(.45f, 1f, .6f), 2.6f); G.hud.Toast($"THE MONEY IS YOURS   +${hot:N0}", new Color(.5f, 1, .6f)); Notify.Push("Robbery", $"${hot:N0} is clean. You have stolen ${total:N0} so far.", new Color(.5f, 1, .6f)); hot = 0;
        foreach (var i in haul) { i.clean = true; Announce(i); Bus.Emit("robbed.clean", i); } haul.Clear();
    }
    // busted, killed or taken by the visitors: whatever was in the bag is gone, and the job is over
    static void Losses()
    {
        if (G.busy && !wasBusy) { if (job != null) { job.Abort("busy"); job = null; } phone.Clear(); if (hot > 0) { Notify.Push("Robbery", $"You lost the ${hot:N0} you were carrying.", new Color(1, .45f, .4f)); hot = 0; } haul.Clear(); foreach (var a in RobActor.all) if (a) a.Calm(); } wasBusy = G.busy;
    }

    // nothing is going on around this person any more
    public static bool Quiet(RobActor a) => (job == null || job.place != a.place) && G.wanted == 0 && (!Threat || Flat(a.transform.position, Feet) > 25);

    // ------------------------------------------------------------------ the people inside
    static void People(float dt)
    {
        peopleT -= dt; spawnT -= dt; if (peopleT <= 0)
        {
            peopleT = .3f; var pp = G.PlayerPos;
            foreach (var p in places)
            {
                if (p.Street) continue; float x = p.pos.x - pp.x, z = p.pos.z - pp.z, d2 = x * x + z * z;
                if (p.peopled && (d2 > 72 * 72 || p.Closed && d2 > 34 * 34)) { Empty(p); continue; } if (p.Closed || d2 > 42 * 42) continue;
                // the clerk has gone missing without anybody hurting them: start over
                if (p.peopled && !p.clerk && !p.clerkGone && (job == null || job.place != p) && !Waiting(p)) Empty(p); if (p.peopled || Crew() > 15) continue; FillWithPeople(p, false);
            }
        }
        // one new body at a time, so nothing stutters
        if (spawnT <= 0 && waiting.Count > 0) { spawnT = .12f; var w = waiting.Dequeue(); if (w.p.peopled && !w.p.Closed) Put(w.p, w.role, w.at, w.yaw); }
    }
    static readonly Queue<(RobPlace p, RobActor.Role role, Vector3 at, float yaw)> waiting = new Queue<(RobPlace, RobActor.Role, Vector3, float)>();
    static void Put(RobPlace p, RobActor.Role role, Vector3 at, float yaw) { var a = RobActor.Spawn(p, role, at, yaw); if (!a) return; p.people.Add(a); if ((role == RobActor.Role.Clerk || role == RobActor.Role.Teller) && !p.clerk) p.clerk = a; if (role == RobActor.Role.Guard) a.gun = p.kind == RobKind.Casino && Random.value < .4f ? Gun.Smg : Gun.Pistol; }
    static void FillWithPeople(RobPlace p, bool now)
    {
        p.peopled = true; p.people.RemoveAll(a => !a); void Q(RobActor.Role r, Vector3 at, float yaw) { if (now) Put(p, r, at, yaw); else waiting.Enqueue((p, r, at, yaw)); }
        if (!p.clerkGone) Q(p.kind == RobKind.Bank ? RobActor.Role.Teller : RobActor.Role.Clerk, p.clerkPos, p.clerkYaw); var r = p.room; if (r == null) return; if (r.Has("clerk2") && p.kind == RobKind.Bank) Q(RobActor.Role.Teller, r.P("clerk2"), r.Yaw("clerk2")); int g = Mathf.Min(r.Count("guard"), p.kind == RobKind.Casino ? 2 : 1); for (int i = 0; i < g; i++) Q(RobActor.Role.Guard, r.P("guard", i), r.Yaw("guard", i));
        int n = r.Count("cust"); for (int i = 0; i < n; i++) if (Random.value < (p.kind == RobKind.Bank || p.kind == RobKind.Casino ? .8f : .45f)) Q(RobActor.Role.Customer, r.P("cust", i), r.Yaw("cust", i));
    }
    static int Crew() { int n = 0; foreach (var a in RobActor.all) if (a && a.mood != RobActor.Mood.Loose) n++; return n; }
    static bool Waiting(RobPlace p) { foreach (var w in waiting) if (w.p == p) return true; return false; }
    // whoever is still queued for this place comes now
    static void Flush(RobPlace p) { int n = waiting.Count; for (int i = 0; i < n; i++) { var w = waiting.Dequeue(); if (w.p == p) Put(w.p, w.role, w.at, w.yaw); else waiting.Enqueue(w); } }
    static void Empty(RobPlace p) { if (p.clerkGone && !p.Closed) Close(p); foreach (var a in p.people) if (a && a.mood != RobActor.Mood.Loose) Object.Destroy(a.gameObject); p.people.Clear(); p.clerk = null; p.peopled = false; if (!p.Closed) p.alarmed = false; }
    public static void OnActorDead(RobActor a) { if (a.place == null) return; if (a == a.place.clerk && a.role == RobActor.Role.Clerk) { a.place.clerkGone = true; Call(a.place, 14, 2, "ARMED ROBBERY"); } foreach (var o in a.place.people) if (o && o.Here && o != a && o.role == RobActor.Role.Customer && o.mood == RobActor.Mood.Work) o.Set(Random.value < .5f ? RobActor.Mood.Cower : RobActor.Mood.Flee); }
    public static void OnActorDown(RobActor a) { if (a.place != null && a == a.place.clerk && a.role == RobActor.Role.Clerk) { a.place.clerkGone = true; Call(a.place, 10, 1, "ASSAULT"); } }

    // ------------------------------------------------------------------ closed, taped off, open again
    public static void Close(RobPlace p) { p.cooldown = CLOSED; p.alarmed = false; }
    static float coolT;
    static void Cooldowns(float dt)
    {
        coolT -= dt; if (coolT > 0) return; float d = .5f - coolT; coolT = .5f;
        foreach (var p in places)
        {
            if (p.Street) { if (p.cooldown > 0) p.cooldown -= d; continue; } if (p.cooldown <= 0) continue; p.cooldown -= d; float away = Flat(p.pos, G.PlayerPos);
            if (p.cooldown <= 0) { p.clerkGone = p.tillEmpty = p.alarmed = false; p.share = 1; if (p.room != null) p.room.Mend(); if (p.tape) Object.Destroy(p.tape); BankReset(p); } else if (!p.tape && away > 26 && !(p.room != null && p.room.Inside(G.PlayerPos, 1))) p.tape = Tape(p);
        }
    }
    static Material tapeMat, boardMat;
    static GameObject Tape(RobPlace p)
    {
        var go = new GameObject("Police tape"); var rot = Quaternion.LookRotation(-p.Out); var at = p.room != null && p.room.WalkIn ? p.room.t.position + p.room.t.right * p.room.t.InverseTransformPoint(p.room.P("door")).x - p.Out * .02f + p.Out * .1f : p.spot - p.Out * .7f; go.transform.SetPositionAndRotation(new Vector3(at.x, 0, at.z), rot); if (!tapeMat) { tapeMat = Mats.Double(new Color(.95f, .78f, .05f), .3f); boardMat = Mats.Lit(new Color(.92f, .92f, .9f), .3f); }
        float w = p.room != null && p.room.WalkIn ? 1.05f : 1.6f; var mb = new MB(); foreach (float y in new[] { .75f, 1.35f }) mb.BoxR(new Vector3(0, y, 0), new Vector3(w * 2, .08f, .004f), Quaternion.Euler(0, 0, y < 1 ? 7 : -8)); mb.BoxR(new Vector3(0, 1.05f, 0), new Vector3(w * 2.1f, .08f, .004f), Quaternion.Euler(0, 0, 14)); mb.Build("tape", tapeMat, go.transform, false); var sg = new MB(); sg.BoxC(new Vector3(0, 1.6f, -.02f), new Vector3(.62f, .3f, .02f)); sg.Build("board", boardMat, go.transform, false); RoomKind.Sign(go.transform, new Vector3(0, 1.6f, -.035f), .58f, .26f, "CLOSED", new Color(.75f, .05f, .05f));
        foreach (float x in new[] { -w, w }) { var post = new MB(); post.Cyl(new Vector3(x, 0, 0), .03f, .03f, 1.5f, 8); post.Build("post", boardMat, go.transform, false); } if (p.room != null && p.room.WalkIn) { var b = new GameObject("shut") { layer = Game.LFx }; b.transform.SetParent(go.transform, false); var bc = b.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.2f, 0); bc.size = new Vector3(w * 2, 2.4f, .12f); } return go;
    }
    // bullets and the shop windows
    static void Windows()
    {
        if (fired) { Vector3 a = G.player.armed.MuzzlePos, b = G.player.AimPoint; foreach (var r in Room.all) if ((r.t.position - a).sqrMagnitude < 45 * 45 && r.ThroughPane(a, b)) r.Shatter((b - a).normalized); }
        if (G.hurtFlash > .3f && G.hurtFrom != Vector3.zero) { var r = Room.At(G.PlayerPos); if (r != null && r.ThroughPane(G.hurtFrom + Vector3.up * .2f, G.PlayerPos + Vector3.up * 1.2f)) r.Shatter((G.PlayerPos - G.hurtFrom).normalized); }
    }
    // inside the place you are robbing you cannot hide: they surround it
    static RobPlace scene; static float sceneT; public static void Scene(RobPlace p) { scene = p; sceneT = 150; }
    static void Siege(float dt)
    {
        if (sceneT > 0) { sceneT -= dt; if (sceneT <= 0) scene = null; } if (job != null && G.wanted > 0) Scene(job.place); bool on = scene != null && scene.room != null && G.wanted > 0 && G.wanted < Game.STARS && scene.room.Inside(G.PlayerPos, .4f); G.RobSiege(on ? scene.room : null, on ? scene.door : Vector3.zero, dt);
    }
    // for saves
    [System.Serializable] class Kept { public int total, jobs, best; public int[] mods; }
    static string Key => "vegas.rob." + Save.mode;
    static void Hook()
    {
        Save.writing -= Write; Save.reading -= Read; Save.writing += Write; Save.reading += Read;
    }
    static void Write(SaveData d) => PlayerPrefs.SetString(Key, JsonUtility.ToJson(new Kept { total = total, jobs = jobsDone, best = best, mods = GunMods.Raw() }));
    static void Read(SaveData d) { total = jobsDone = best = 0; GunMods.Reset(); if (!d.started || Gfx.testing || !PlayerPrefs.HasKey(Key)) return; var k = JsonUtility.FromJson<Kept>(PlayerPrefs.GetString(Key)); if (k == null) return; total = k.total; jobsDone = k.jobs; best = k.best; GunMods.Restore(k.mods); }
}

// A hold-up at a till: frighten the clerk, keep the gun up while the bag is filled, catch the bag, go.
public class StoreJob : RobJob
{
    enum Step { Threat, Fill, Throw, Till, Done }
    Step step; float f, filled, boost, away, throwT, gunAt = 9, calm, said; int sum; bool silent, alarmNow, guns; RobActor C => place.clerk; GameObject bag;
    static readonly string[] SHOUT = { "Hands where I can see them!", "Open the register! Now!", "Open the damn register!", "Don't make me ask twice, dammit!", "Don't be a hero!", "Everything in the bag! Move!", "Look at me! Nobody gets hurt!" }, HURRY = { "Faster!", "Come on, come on!", "Hurry the hell up!", "Move your ass!", "The big bills too!", "Keep going!", "I don't have all night!" };
    static readonly string[] SCARED = { "Okay, okay! Don't shoot!", "Oh shit, oh shit, okay!", "Don't shoot, dammit, I just work here!", "Please, I've got kids!", "Take it easy! Please!", "I'm just filling in for Dale tonight!", "Whatever you want, man!" }, GIVE = { "Here! Take it! Just go!", "Take the damn money!", "That's all of it, I swear!", "There! Now get out of here!", "Take it, take it!" };
    public StoreJob(RobPlace p, bool self = false) : base(p)
    {
        var r = Robbery.Rules(p.kind); sum = Robbery.Amount(p); guns = p.kind == RobKind.Guns; silent = Random.value < r.alarm; if (!Robbery.calm && Random.value < r.gunman) gunAt = Random.Range(.45f, .85f); tone = p.kind == RobKind.Jeweller ? new Color(.75f, .85f, 1f) : new Color(1f, .82f, .48f);
        if (self) { step = Step.Till; return; } if (C && C.Here && C.mood != RobActor.Mood.Fight) { C.Set(RobActor.Mood.Hands); C.fear = .1f; } Robbery.Shout(SHOUT); said = 2.2f; if (p.kind == RobKind.Casino) alarmNow = true; foreach (var a in p.people) if (a && a.role == RobActor.Role.Guard && a.Here) a.Draw(a.gun);
    }
    public override void Abort(string why) { over = true; if (bag) Object.Destroy(bag); if (C && C.Here && why != "busy") C.Set(RobActor.Mood.Cower); }
    public override void Tick(float dt)
    {
        var feet = G.PlayerPos; float dist = Robbery.FlatDist(feet, place.clerkPos); bool aim = C && Robbery.Aimed(C, 16), clerkOk = C && C.Here; if (said > 0) { said -= dt; if (said <= 0 && clerkOk && step <= Step.Fill && C.mood != RobActor.Mood.Fight) C.Speak(SCARED[Random.Range(0, SCARED.Length)]); } boost = Mathf.Max(0, boost - dt);
        if (Robbery.Fired && dist < 18) { boost = 4; f += .4f; Robbery.Hasten(place, 4); if (clerkOk && !place.alarmed) { place.alarmed = true; Robbery.Call(place, 12, Robbery.StarsOf(place.kind), "ARMED ROBBERY"); } }
        if (step < Step.Throw && (place.clerkGone || !C || !C.Alive || C.mood == RobActor.Mood.Loose)) { if (bag) Object.Destroy(bag); if (!C && !place.clerkGone) { Finish(false); return; } place.clerkGone = true; step = Step.Till; filled *= .6f; }
        if (step != Step.Done && (G.player.InCar || dist > 24)) { away += dt * 2; } else if (aim || step == Step.Throw || Robbery.EHeld && step == Step.Till) away = 0; else away += dt;
        switch (step)
        {
            case Step.Threat:
                if (C.mood == RobActor.Mood.Fight) { stage = "THE CLERK IS FIGHTING BACK"; hint = "Get down or take him out"; fear = bar = -1; cash = -1; if (C.ped.hp < 40 && aim && Random.value < dt * 1.6f) { C.Speak("Okay! Okay! I'm done!"); C.Surrender(); gunAt = 9; f = Mathf.Max(f, .6f); } if (dist > 30) Finish(false); return; }
                f += (aim ? .26f : -.10f) * dt; if (Robbery.EDown && dist < 16 && Robbery.Shout(SHOUT)) f += aim ? .2f : .08f; f = Mathf.Clamp01(f); C.fear = f; if (C.mood == RobActor.Mood.Work && aim) C.Set(RobActor.Mood.Hands);
                if (f > gunAt) { gunAt = 9; C.Speak(place.kind == RobKind.Gas ? "Not at my station!" : "Not in my store!"); C.Draw(Gun.Shotgun); Robbery.Call(place, 9, Robbery.StarsOf(place.kind), "ARMED ROBBERY"); return; }
                if (alarmNow) { alarmNow = false; place.alarmed = true; Robbery.Call(place, 3, Robbery.StarsOf(place.kind), "CASINO ROBBERY"); }
                stage = "SCARE THE CLERK"; hint = aim ? "Keep the gun on them      <b>E</b> shout" : "Aim at the clerk"; fear = f; bar = -1; cash = -1; if (f >= 1) { step = Step.Fill; C.Set(RobActor.Mood.Fill); MakeBag(); }
                if (away > 7) Finish(false); break;
            case Step.Fill:
                if (Robbery.EDown && dist < 16 && Robbery.Shout(HURRY)) boost = Mathf.Max(boost, 2.2f); bool work = aim || away < 1.1f || boost > 1.5f; C.paused = !work; C.fear = 1; if (C.mood != RobActor.Mood.Fill && C.mood != RobActor.Mood.Alarm) C.Set(RobActor.Mood.Fill);
                if (work) { filled += dt / Robbery.FillTime(place.kind) * (boost > 0 ? 1.7f : 1); calm += dt; if (calm > .34f) { calm = 0; Sfx.At(Sfx.Click, place.till, .4f, Random.Range(.8f, 1.2f), 14); } }
                if (silent && filled > .35f) { silent = false; place.alarmed = true; C.PressAlarm(); Robbery.Call(place, 9, Robbery.StarsOf(place.kind), "SILENT ALARM"); if (!aim) G.hud.Toast("SOMETHING CLICKED UNDER THE COUNTER", new Color(1, .7f, .5f)); }
                stage = work ? "FILLING THE BAG" : "THE CLERK HAS STOPPED"; hint = work ? "<b>E</b> hurry them up" : "Aim at the clerk again"; bar = Mathf.Clamp01(filled); fear = -1; cash = (int)(sum * bar / 10) * 10; if (bag) bag.transform.localScale = Vector3.one * (.75f + .3f * bar);
                if (filled >= 1) { step = Step.Throw; throwT = .55f; C.paused = false; C.Set(RobActor.Mood.Hands); C.Throw(); C.Speak(GIVE[Random.Range(0, GIVE.Length)]); } else if (away > 9) Finish(false); break;
            case Step.Throw:
                throwT -= dt; stage = "CATCH"; hint = ""; bar = 1; if (throwT > .2f) break; if (bag) { Object.Destroy(bag); bag = null; } { var to = feet - place.till; to.y = 0; var land = place.till + to.normalized * Mathf.Clamp(to.magnitude * .7f, 1.2f, 3.2f); var v = LootBag.Arc(place.till + Vector3.up * .5f, new Vector3(land.x, feet.y + .2f, land.z), .62f); var b = LootBag.Throw(place.till + Vector3.up * .5f, v, sum, info); if (guns) b.guns.AddRange(Robbery.GunPick()); } Finish(true); break;
            case Step.Till:
                if (Robbery.FlatDist(feet, place.till) > 2.4f) { stage = "NOBODY IS WATCHING THE TILL"; hint = "Go to the counter"; bar = filled; fear = -1; cash = -1; if (away > 14 || dist > 26) { over = true; } break; }
                bool held = Robbery.EHeld; if (held) { filled += dt / (Robbery.FillTime(place.kind) * 1.6f); calm += dt; if (calm > .4f) { calm = 0; Sfx.At(Sfx.Click, place.till, .5f, Random.Range(.8f, 1.2f), 14); } away = 0; } stage = "EMPTYING THE TILL"; hint = "Hold <b>E</b>"; bar = Mathf.Clamp01(filled); fear = -1; cash = (int)(sum * bar / 10) * 10;
                if (filled >= 1) { place.tillEmpty = true; Robbery.Took(info, sum); if (guns) Robbery.GiveGuns(); Finish(true); } else if (away > 14) over = true; break;
        }
    }
    void MakeBag() { bag = LootBag.Model(); bag.transform.SetPositionAndRotation(C.BagSpot, Quaternion.LookRotation(place.Out)); }
    // the clerk calls the police once you turn away; the place shuts for a while
    void Finish(bool paid)
    {
        step = Step.Done; over = true; if (bag) Object.Destroy(bag); Robbery.Call(place, paid ? Robbery.DelayOf(place.kind) : 4, Robbery.StarsOf(place.kind), place.kind == RobKind.Casino ? "CASINO ROBBERY" : place.kind == RobKind.Jeweller ? "JEWELLERY HEIST" : "ARMED ROBBERY"); if (paid || Robbery.FlatDist(G.PlayerPos, place.pos) > 12) Robbery.Close(place); else { place.share = .7f; }
        if (C && C.Here && C.mood != RobActor.Mood.Fight) C.Set(RobActor.Mood.Cower); Robbery.Scene(place); if (paid && place.kind == RobKind.Casino) Robbery.Reinforce(place, 3);
    }
}

// The bag: a real thing that flies, lands and lies there until you walk over it.
public class LootBag : MonoBehaviour
{
    public static readonly List<LootBag> all = new List<LootBag>(); public int cash; public RobInfo info; public readonly List<Gun> guns = new List<Gun>(); float t; bool small; GameObject beam; static Material cloth, strap, paper, note, glow; static Mesh bagMesh, strapMesh;
    static void Assets()
    {
        if (cloth) return; cloth = Mats.Lit(new Color(.075f, .10f, .075f), .22f); strap = Mats.Lit(new Color(.02f, .02f, .022f), .3f); paper = Mats.Lit(new Color(.86f, .84f, .76f), .2f); note = Mats.Lit(new Color(.30f, .42f, .28f), .2f); glow = Mats.Additive(new Color(1f, .62f, .25f, .20f));
        // a duffel bag: a rounded tube lying on its side, with straps and handles
        var b = new MB(); const int S = 14; float[] xs = { -.30f, -.28f, -.20f, 0, .20f, .28f, .30f }, rs = { .04f, .115f, .145f, .155f, .145f, .115f, .04f };
        for (int i = 0; i + 1 < xs.Length; i++) for (int k = 0; k < S; k++) { float a0 = k * Mathf.PI * 2 / S, a1 = (k + 1) * Mathf.PI * 2 / S; Vector3 P(int j, float a) => new Vector3(xs[j], .145f + Mathf.Sin(a) * rs[j] * (Mathf.Sin(a) < 0 ? .88f : 1), Mathf.Cos(a) * rs[j] * 1.06f); b.Quad(P(i, a0), P(i + 1, a0), P(i + 1, a1), P(i, a1)); }
        bagMesh = b.ToMesh("bag", true); var s = new MB(); foreach (float x in new[] { -.13f, .13f }) for (int k = 0; k < 12; k++) { float a = k * Mathf.PI * 2 / 12; s.BoxR(new Vector3(x, .145f + Mathf.Sin(a) * .158f, Mathf.Cos(a) * .165f), new Vector3(.035f, .012f, .09f), Quaternion.Euler(a * -Mathf.Rad2Deg + 90, 0, 0)); } for (int k = 0; k < 7; k++) { float u = k / 6f; s.BoxR(new Vector3(Mathf.Lerp(-.13f, .13f, u), .30f + Mathf.Sin(u * 3.14f) * .09f, .02f), new Vector3(.055f, .022f, .025f), Quaternion.Euler(0, 0, Mathf.Cos(u * 3.14f) * 48)); } strapMesh = s.ToMesh("straps");
    }
    public static GameObject Model(bool loose = false)
    {
        Assets(); var go = new GameObject(loose ? "cash" : "bag"); void Part(Mesh m, Material mat) { var c = new GameObject("part"); c.transform.SetParent(go.transform, false); c.AddComponent<MeshFilter>().sharedMesh = m; c.AddComponent<MeshRenderer>().sharedMaterial = mat; }
        if (!loose) { Part(bagMesh, cloth); Part(strapMesh, strap); return go; } var a = new MB(); var b = new MB(); for (int i = 0; i < 3; i++) { var q = Quaternion.Euler(0, i * 37, 0); var p = new Vector3(0, .025f + i * .045f, 0); a.BoxR(p, new Vector3(.16f, .042f, .07f), q); b.BoxR(p, new Vector3(.035f, .044f, .072f), q); } a.Build("notes", note, go.transform); b.Build("bands", paper, go.transform, false); return go;
    }
    public static Vector3 Arc(Vector3 a, Vector3 b, float time) { var v = (b - a) / time; v.y = (b.y - a.y) / time + 4.905f * time; return v; }
    public static LootBag Throw(Vector3 at, Vector3 vel, int cash, RobInfo info, bool loose = false)
    {
        var go = Model(loose); Game.SetLayer(go, Game.LRag); go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, Random.Range(0, 360f), 0)); var c = go.AddComponent<BoxCollider>(); if (loose) { c.center = new Vector3(0, .07f, 0); c.size = new Vector3(.17f, .13f, .1f); } else { c.center = new Vector3(0, .145f, 0); c.size = new Vector3(.58f, .27f, .28f); }
        var rb = go.AddComponent<Rigidbody>(); rb.mass = loose ? .6f : 5; rb.linearDamping = .1f; rb.angularDamping = .6f; rb.collisionDetectionMode = CollisionDetectionMode.Continuous; rb.linearVelocity = vel; rb.angularVelocity = Random.insideUnitSphere * 3; var l = go.AddComponent<LootBag>(); l.cash = cash; l.info = info; l.small = loose; l.beam = Beam(go.transform); all.Add(l); return l;
    }
    static GameObject Beam(Transform t) { var mb = new MB(); mb.Cyl(Vector3.zero, .34f, .22f, 2.3f, 14, false); var g = mb.Build("beam", glow, null, false); g.layer = Game.LFx; return g; }
    void OnDestroy() { all.Remove(this); if (beam) Destroy(beam); }
    void Update()
    {
        var G = Game.I; if (!G || !G.player) return; t += Time.deltaTime; var p = transform.position; if (beam) { beam.transform.position = new Vector3(p.x, p.y, p.z); beam.SetActive(t > 1); } if (t > 150 || p.y < -8) { Destroy(gameObject); return; }
        if (t < .35f || G.busy || G.player.IsDown) return; var pp = G.PlayerPos; float dx = pp.x - p.x, dz = pp.z - p.z, r = G.player.InCar ? 2.9f : 1.25f; if (G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 9) return; if (dx * dx + dz * dz > r * r || Mathf.Abs(pp.y - p.y) > 2) return;
        Robbery.Took(info, cash); foreach (var g in guns) { G.player.Give(g, Combat.Def(g).mag * 2); } if (guns.Count > 0) { G.hud.Toast($"+${cash:N0} AND {guns.Count} GUNS", new Color(1f, .72f, .35f)); Sfx.Play(Sfx.Reload, .6f); } else if (!small) Sfx.Play(Sfx.Fall, .3f, 1.4f); Destroy(gameObject);
    }
}

// The duffel bag on your back while there is a lot of somebody else's money in it.
public class CarryBag : MonoBehaviour
{
    GameObject bag; Transform chest; void LateUpdate()
    {
        var G = Game.I; if (!G || !G.player || !G.player.body) return; bool want = Robbery.hot >= 4000 && !G.player.InCar && !G.player.IsDown && !G.player.Swimming; if (want && !bag) { bag = LootBag.Model(); chest = G.player.body.Bone("chest"); } if (bag && bag.activeSelf != want) bag.SetActive(want); if (!want || !chest) return;
        var f = G.player.transform.forward; var up = (G.player.body.Bone("neck") ? (G.player.body.Bone("neck").position - chest.position).normalized : Vector3.up); bag.transform.SetPositionAndRotation(chest.position - f * .27f - up * .10f, Quaternion.LookRotation(-f, up) * Quaternion.Euler(0, 0, 62)); bag.transform.localScale = Vector3.one * .92f;
    }
}

public partial class Game
{
    readonly HashSet<Car> siege = new HashSet<Car>(); float siegeT;
    // a crime is reported: at least this many stars. If you are long gone, they start looking where it happened.
    public void RobHeat(int stars, string why, Vector3 at) { if (busy) return; if (wanted < stars) AddWanted(stars - wanted, why); else AddHeat(6); if (D2(PlayerPos, at) > 60) { lastSeen = at; seenT = 3.2f; } }
    // the police around the building you are in: they know you are in there, gather at the door and come in
    public void RobSiege(Room r, Vector3 door, float dt)
    {
        siegeT -= dt; if (seenT > 2.5f && siegeT <= 0 && r == null && wanted > 0) { siegeT = .5f; var q = Room.At(lastSeen); if (q != null) lastSeen = q.P("door"); }
        if (r == null) { if (siege.Count > 0) { foreach (var c in siege) if (c && c.ai && c.driver && !c.playerDriven) c.ai.parked = false; siege.Clear(); } return; }
        // they collect at the door; now and then the ones who are there go in
        if (seenT > 2.45f) { bool go = false; if (Mathf.Repeat(Time.time, 11) < 4.5f) foreach (var c in cops) if (c && D2(c.transform.position, door) < 3.6f) go = true; lastSeen = go ? PlayerPos : door; seenT = 2.55f; } if (siegeT > 0) return; siegeT = .4f;
        foreach (var c in police.ToArray())
        {
            if (!c || c.tracked || !c.ai || c.crew <= 0) continue; float d = D2(c.transform.position, door); if (d > 46) continue; float v = c.rb.linearVelocity.magnitude; if (!c.ai.parked && v < 17 && !Physics.Linecast(c.transform.position + Vector3.up * 1.6f, door + Vector3.up * 1.5f, GroundMask, QueryTriggerInteraction.Ignore)) { c.ai.parked = true; siege.Add(c); } if (v < 3 && c.ai.parked) Deploy(c);
        }
    }
}
