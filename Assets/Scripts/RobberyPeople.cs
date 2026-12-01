using System.Collections.Generic;
using UnityEngine;

// The people in a place that can be robbed: the clerk behind the counter, bank tellers, security guards and customers. The body is an
// ordinary Ped (so bullets, cars and blasts work as usual) parked in its GetUp state, in which it does nothing by itself; this drives it.
// As soon as something knocks it over it is an ordinary passer-by again.
[DefaultExecutionOrder(70)]
public class RobActor : MonoBehaviour
{
    public enum Role { Clerk, Teller, Guard, Customer }
    public enum Mood { Work, Hands, Fill, Alarm, Cower, Kneel, Fight, Flee, Loose }
    public static readonly List<RobActor> all = new List<RobActor>();
    public Ped ped; public HumanBody body; public Role role; public Mood mood; public RobPlace place; public Vector3 post; public float postYaw, fear, react = 1; public bool controlled, hurt, paused, surrendered; public Gun gun = Gun.Pistol; public float unseen;
    public bool Alive => this && ped && !ped.Dead; public bool Here => Alive && mood != Mood.Loose && mood != Mood.Flee; public Vector3 Chest => transform.position + Vector3.up * (mood == Mood.Kneel || mood == Mood.Cower ? .75f : 1.22f);
    // where the bag is held open, at the edge of the counter
    public Vector3 BagSpot { get { var f = place.Out; var r = Vector3.Cross(Vector3.up, f); var b = post + f * .42f - r * .32f; b.y = place.till.y; return b; } }
    Armed armed; Transform upL, foL, haL, upR, foR, haR, head; float handsW, reachW, t, shotT, strafeT, side = 1, lastHp, losT, seeT, fleeT, throwT; bool los, deadDone; int leg; Mood before; static Game G => Game.I;

    public static RobActor Spawn(RobPlace p, Role role, Vector3 at, float yaw)
    {
        if (World.walks.Count == 0) return null; if (!World.SnapToWalk(at, 600, out int path, out float s)) { path = 0; s = 0; }
        bool fem = role != Role.Guard && Random.value < .45f; var pd = Ped.Spawn(path, s, fem, Outfit.Random()); if (!pd) return null; if (role != Role.Customer) Dress(pd.body, p.kind, role == Role.Guard);
        if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var g, 3, Game.GroundMask, QueryTriggerInteraction.Ignore)) at.y = g.point.y; pd.st = Ped.State.GetUp; pd.hp = role == Role.Guard ? 120 : 75; pd.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        var a = pd.gameObject.AddComponent<RobActor>(); a.ped = pd; a.body = pd.body; a.role = role; a.place = p; a.post = at; a.postYaw = yaw; a.lastHp = pd.hp; a.react = Random.Range(.85f, 1.35f); a.side = Random.value < .5f ? -1 : 1; a.Bones(); all.Add(a); return a;
    }
    // What they wear at work: painted once per model and kind of place and shared. (Clothes of one's own cost a huge texture per person.)
    static readonly Dictionary<int, List<(Material m, Material hair)>> uniforms = new Dictionary<int, List<(Material m, Material hair)>>();
    public static void Dress(HumanBody h, RobKind k, bool guard)
    {
        int key = (guard ? 50 : (int)k) * 4 + h.variant; if (!uniforms.TryGetValue(key, out var l)) uniforms[key] = l = new List<(Material m, Material hair)>(); if (l.Count < (guard || k == RobKind.Mart || k == RobKind.Gas ? 2 : 1)) { var o = Uniform(k, guard); l.Add((PeopleLook.MakeMaterial(h.variant, PeopleLook.Compose(h.variant, o, Gfx.Q >= 1 ? 1024 : 512)), PeopleLook.HairMat(o.hair))); }
        var u = l[Random.Range(0, l.Count)]; foreach (var r in h.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.StartsWith("HairCards")) r.sharedMaterial = u.hair; else if (r.name.StartsWith("Acc_")) r.enabled = false; else r.sharedMaterial = u.m; h.mat = u.m; h.hairMat = u.hair;
    }
    static Outfit Uniform(RobKind k, bool guard)
    {
        var o = Outfit.Random(); o.pooled = false; o.shoes = Outfit.Hex("17161a"); o.sole = Outfit.Hex("1b1b1b");
        if (guard) { o.shirt = Outfit.Hex("2a3038"); o.pants = Outfit.Hex("15171a"); o.beard = Mathf.Min(o.beard, .35f); return o; }
        switch (k)
        {
            case RobKind.Mart: o.shirt = Outfit.Hex("a01f24"); o.pants = Outfit.Hex("2a2b30"); break;
            case RobKind.Gas: o.shirt = Outfit.Hex("1f5aa8"); o.pants = Outfit.Hex("2a2b30"); break;
            case RobKind.Clothes: o.shirt = Outfit.Hex("1a1a1d"); o.pants = Outfit.Hex("202024"); break;
            case RobKind.Casino: o.shirt = Outfit.Hex("6d1020"); o.pants = Outfit.Hex("141417"); break;
            case RobKind.Bank: o.shirt = Outfit.Hex("dfe4ea"); o.pants = Outfit.Hex("1f2735"); break;
            case RobKind.Jeweller: o.shirt = Outfit.Hex("22232a"); o.pants = Outfit.Hex("1c1d22"); break;
            case RobKind.Guns: o.shirt = Outfit.Hex("4a4f34"); o.pants = Outfit.Hex("3a3428"); break;
            case RobKind.Paint: o.shirt = Outfit.Hex("c8722a"); o.pants = Outfit.Hex("34363a"); break;
            case RobKind.Van: o.shirt = Outfit.Hex("2a3038"); o.pants = Outfit.Hex("15171a"); break;
            default: o.shirt = Outfit.Hex("e6e8ea"); o.pants = Outfit.Hex("2c3440"); break;
        }
        return o;
    }
    void Bones() { Transform F(string n) => HumanBody.Find(transform, n); upL = F("upperarm.L"); foL = F("forearm.L"); haL = F("hand.L"); upR = F("upperarm.R"); foR = F("forearm.R"); haR = F("hand.R"); head = F("head"); if (!foL || !haL || !upR || !foR || !haR) upL = null; }
    void OnDestroy() { all.Remove(this); }

    // ------------------------------------------------------------------ orders
    public void Set(Mood m) { if (mood == m || mood == Mood.Loose || !Alive) return; if (mood == Mood.Kneel) body.crouch = false; mood = m; t = 0; if (m != Mood.Fight && armed) { armed.aiming = false; armed.Equip(Gun.Fists); } if (m == Mood.Cower || m == Mood.Flee) Places.Scream(ped, false); if (m == Mood.Flee) { leg = 0; fleeT = 0; } if (m == Mood.Kneel) controlled = true; }
    public void PressAlarm() { if (mood == Mood.Alarm) return; before = mood; mood = Mood.Alarm; t = 0; }
    public void Throw() { throwT = .55f; }
    public void Draw(Gun g) { if (!Alive || mood == Mood.Loose) return; gun = g; if (mood == Mood.Kneel) body.crouch = false; armed = Armed.On(body); ped.armed = armed; armed.Equip(g); mood = Mood.Fight; t = 0; shotT = .55f; seeT = 0; }
    public void Surrender() { if (!Alive) return; surrendered = true; if (armed) { armed.aiming = false; armed.Equip(Gun.Fists); } G.DropWeapon(gun, transform.position + transform.forward * .7f); Set(Mood.Kneel); }
    void Release() { mood = Mood.Loose; ped.temp = true; body.crouch = false; if (armed) { armed.aiming = false; armed.Equip(Gun.Fists); } }
    // done here: from now on an ordinary passer-by who finds the way to the sidewalk
    void Disperse() { Release(); ped.st = Ped.State.Cop; ped.StandDown(); }
    // words over the head
    public void Speak(string line) { if (Alive) Npcs.Bark(ped, line, new Color(1f, .88f, .72f)); }
    public void Calm() { if (mood == Mood.Loose || mood == Mood.Flee || !Alive) return; controlled = surrendered = paused = false; fear = 0; Set(Mood.Work); }

    // ------------------------------------------------------------------ every frame
    void Update()
    {
        if (!ped || !G) return; float dt = Time.deltaTime;
        if (ped.Dead) { if (!deadDone) { deadDone = true; mood = Mood.Loose; if (role == Role.Guard || gun == Gun.Shotgun) G.DropWeapon(gun, transform.position + transform.right * .5f); Robbery.OnActorDead(this); } return; }
        if (mood == Mood.Loose) return; if (ped.st != Ped.State.GetUp) { Release(); Robbery.OnActorDown(this); return; }
        if (ped.hp < lastHp - .5f) { lastHp = ped.hp; hurt = true; if (role == Role.Guard) { if (!surrendered) Draw(gun); } else if (mood != Mood.Fight) { fear = 1; if (role == Role.Customer) Set(Mood.Flee); else if (mood == Mood.Work) Set(Mood.Cower); } }
        t += dt; if (throwT > 0) throwT -= dt; var pp = G.PlayerPos;
        // it is over: people get up again, the van's crew walks away
        if (t > 14 && (mood == Mood.Hands || mood == Mood.Cower || mood == Mood.Kneel || mood == Mood.Fill) && Robbery.Quiet(this)) Calm(); if (mood == Mood.Work && t > 8 && place.kind == RobKind.Van) { Disperse(); return; }
        switch (mood)
        {
            case Mood.Work: { var d = post - transform.position; d.y = 0; if (d.magnitude > .25f) { Step(d, 1.4f, dt); Face(d, dt); body.Locomote(1.4f); } else { body.Locomote(0); Yaw(postYaw, dt * 4); } break; }
            case Mood.Hands: body.Locomote(0); Face(pp - transform.position, dt); break;
            case Mood.Fill: body.Locomote(0); if (paused) Face(pp - transform.position, dt); else Face((place.till - transform.position), dt); break;
            case Mood.Alarm: body.Locomote(0); if (t > 1.1f) { mood = before == Mood.Alarm ? Mood.Hands : before; t = 0; } break;
            case Mood.Cower: body.Play("Cower", .25f); break;
            case Mood.Kneel: body.crouch = true; body.Locomote(0); Face(pp - transform.position, dt * .5f); break;
            case Mood.Flee: Run(dt); break;
            case Mood.Fight: Fight(dt); break;
        }
    }
    void Yaw(float y, float k) { transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, y, 0), Mathf.Min(1, k)); }
    void Face(Vector3 d, float dt) { d.y = 0; if (d.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Mathf.Min(1, dt * 7)); }
    Vector3 Step(Vector3 d, float sp, float dt)
    {
        d.y = 0; if (d.sqrMagnitude < 1e-5f) return Vector3.zero; d.Normalize(); var pos = transform.position; const int mask = Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp;
        for (int k = 0; k < 2; k++) if (Physics.SphereCast(pos + Vector3.up * .95f, .24f, d, out var h, .4f + sp * dt, mask, QueryTriggerInteraction.Ignore)) { var n = h.normal; n.y = 0; if (n.sqrMagnitude < .05f) break; n.Normalize(); var sl = Vector3.ProjectOnPlane(d, n); if (sl.magnitude < .25f) sl = Vector3.Cross(Vector3.up, n) * side; d = sl.normalized; }
        if (World.Lake(pos + d * (.6f + sp * dt))) return Vector3.zero; pos += d * sp * dt; if (Physics.Raycast(pos + Vector3.up * 1.3f, Vector3.down, out var g, 5, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = Mathf.MoveTowards(pos.y, g.point.y, 4 * dt); transform.position = pos; return d;
    }
    // out of the door, then away along the street
    void Run(float dt)
    {
        fleeT += dt; var door = place.door; bool outside = leg == 1; Vector3 goal = !outside ? door : door + place.Out * 14 + Vector3.Cross(Vector3.up, place.Out) * side * 40; var d = goal - transform.position; d.y = 0; if (!outside && d.magnitude < 1f) leg = 1; var m = Step(d, 4.9f, dt); if (m.sqrMagnitude > .01f) Face(m, dt); body.Locomote(4.9f);
        if (outside && d.magnitude < 2 || fleeT > 13) Disperse();
    }
    void Fight(float dt)
    {
        var pl = G.player; if (!armed) { Draw(gun); return; } if (G.busy || !pl) { armed.aiming = false; body.Locomote(0); return; }
        Vector3 pos = transform.position, pp = G.PlayerPos, chest = pp + Vector3.up * (pl.InCar ? .75f : pl.IsDown ? .35f : 1.15f), d = pp - pos; d.y = 0; float dist = d.magnitude;
        losT -= dt; if (losT <= 0) { losT = Random.Range(.12f, .22f); los = dist < 60 && (!Physics.Linecast(pos + Vector3.up * 1.52f, chest, out var h, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) || pl.InCar && h.collider.GetComponentInParent<Car>() == pl.car); if (los && G.wanted > 0) G.Seen(); }
        seeT = los ? seeT + dt : Mathf.Max(0, seeT - dt * 2); unseen = los ? 0 : unseen + dt; armed.aimPoint = chest; armed.aiming = los && dist < 45;
        if (role == Role.Clerk || role == Role.Teller) { body.Locomote(0); Face(d, dt); if (dist > 26) { Set(Mood.Work); return; } }
        else
        {
            strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.8f, 2.2f); side = Random.value < .5f ? -1 : 1; } Vector3 mv = Vector3.zero; float sp = 0;
            if (!los) { mv = Toward(pp) - pos; sp = dist > 1.5f ? 4.4f : 0; } else if (dist > 13) { mv = d; sp = 3.2f; } else if (dist < 3.5f) { mv = -d; sp = 1.7f; } else if (strafeT > 1) { mv = Vector3.Cross(Vector3.up, d.normalized) * side; sp = 1.4f; }
            var m = sp > 0 ? Step(mv, sp, dt) : Vector3.zero; if (los) Ped.LegAim(transform, body, m, d, sp, dt); else { if (m.sqrMagnitude > .01f) Face(m, dt); body.Locomote(sp); }
            if (dist > 75 || unseen > 14) { Set(Mood.Work); return; }
        }
        if (!los || seeT < react * .45f) return; shotT -= dt; if (shotT > 0) return; var g = Combat.Def(gun); var mz = armed.MuzzlePos; var aim = chest + Vector3.up * Random.Range(-.25f, .2f); float ps = pl.InCar ? pl.car.rb.linearVelocity.magnitude : pl.Speed, spread = 3.3f + ps * .22f + (dist > 20 ? .6f : 0);
        Combat.Fire(g, mz, (aim - mz).normalized, g.pellets > 1 ? Mathf.Max(spread, 3.4f) : spread, g.pellets > 1 ? .15f : .2f, ped, null, false); armed.Kick(g.kick); shotT = gun == Gun.Shotgun ? Random.Range(1.3f, 1.9f) : g.auto ? (Random.value < .7f ? 60f / g.rpm : Random.Range(.6f, 1.3f)) : Random.Range(.45f, 1.0f);
    }
    // towards somebody in another room: through that room's door
    Vector3 Toward(Vector3 p) { var ra = Room.At(transform.position); var rb = Room.At(p); if (ra == rb) return p; if (ra != null) return ra.P("door"); var dr = rb.P("door"); return (dr - transform.position).sqrMagnitude < 2.5f ? p : dr; }

    // ------------------------------------------------------------------ the pose, on top of the animation
    static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .003f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize();
        float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var elbow = a.position + dir * x + pl * hh; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation, w); b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    void LateUpdate()
    {
        if (!upL || !ped || ped.Dead || mood == Mood.Loose || !body.anim || !body.anim.enabled) return; float dt = Time.deltaTime; bool up = mood == Mood.Hands || mood == Mood.Kneel || mood == Mood.Fill && paused, reach = throwT > 0 || mood == Mood.Alarm || mood == Mood.Fill && !paused;
        handsW = Mathf.MoveTowards(handsW, up && !reach ? 1 : 0, dt * 3.8f); reachW = Mathf.MoveTowards(reachW, reach ? 1 : 0, dt * 5); Vector3 R = transform.right, U = Vector3.up, F = transform.forward; float len = Vector3.Distance(upR.position, foR.position) + Vector3.Distance(foR.position, haR.position), w = Mathf.SmoothStep(0, 1, handsW);
        if (w > .01f)
            for (int sg = -1; sg <= 1; sg += 2)
            {
                Transform a = sg < 0 ? upL : upR, b = sg < 0 ? foL : foR, c = sg < 0 ? haL : haR; float sh = (Mathf.PerlinNoise(Time.time * 9, sg * 3 + post.x) - .5f) * .06f * Mathf.Clamp01(.3f + fear); var tg = mood == Mood.Kneel && head ? head.position + R * sg * .13f + U * .08f - F * .06f : a.position + (R * sg * .20f + U * .70f + F * .14f) * len + (U + R) * sh; IK(a, b, c, tg, R * sg - U * .12f - F * .1f, w);
            }
        float r = Mathf.SmoothStep(0, 1, reachW); if (r <= .01f || place == null) return;
        if (throwT > 0) { float k = 1 - throwT / .55f; var tg = upR.position + (F * Mathf.Lerp(-.1f, .95f, k) + U * Mathf.Lerp(-.2f, .35f, Mathf.Sin(k * 3.14f))) * len; IK(upR, foR, haR, tg, -U + R * .4f, r); IK(upL, foL, haL, tg - R * .18f, -U - R * .4f, r); return; }
        if (mood == Mood.Alarm) { IK(upL, foL, haL, upL.position + (F * .62f - U * .62f) * len, -R - U * .3f, r); if (up) return; }
        else { float k = Mathf.SmoothStep(0, 1, Mathf.PingPong(Time.time * 1.7f, 1)); var bag = BagSpot + U * .2f; IK(upR, foR, haR, Vector3.Lerp(place.till + U * .04f, bag + U * .1f, k), -U + R * .5f, r); IK(upL, foL, haL, bag, -U - R * .5f, r); }
    }
}
