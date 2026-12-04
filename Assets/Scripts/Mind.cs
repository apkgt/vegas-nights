using System.Collections.Generic;
using UnityEngine;

// The half of a Ped that is led by a Mind: walking anywhere (not only on the sidewalk), sitting in cars, shooting at whoever it is told to,
// and being the same person again later (the look comes from a number and an outfit).
public partial class Ped
{
    public Person who; public Mind mind; public bool foe, wild; public int lookSeed, lookStyle = -1, uniform; public static Ped firing;
    public Car rideCar; public int rideSeat; public Ped hurtBy; public bool hurtByPlayer; float hurtAt = -999; public float HurtAgo => Time.time - hurtAt; public float pace; internal float noticeT; internal int harms, scares; int rounds;
    public bool Led => mind != null && (st == State.Lead || st == State.Ride); public bool Essential => who != null && who.essential; public bool Down => st == State.Knocked || st == State.GetUp || st == State.Dead;
    // an ordinary passer-by on the sidewalk who can be spoken to
    public bool Free => enabled && !cop && !temp && uniform == 0 && mind == null && path >= 0 && (st == State.Walk || st == State.Idle); public bool Civilian => enabled && !cop && !temp && uniform == 0;
    public int OnWalk => path; public Vector3 Chest => transform.position + Vector3.up * (st == State.Ride ? .75f : body.crouch ? .75f : 1.15f);

    void Harmed(float dmg, bool byPlayer, Ped by)
    {
        hurtAt = Time.time; hurtByPlayer = byPlayer; hurtBy = by; Bus.Emit("ped.hurt", this); if (!cop) Npcs.OnHarm(this, dmg, byPlayer, by); mind?.Hurt(dmg, byPlayer, by);
    }
    // everybody's height, build, cap and backpack come from a number: the same number gives the same person again
    static HumanBody Make(bool female, Outfit o, Vector3 pos, float yaw, int seed) { var keep = Random.state; Random.InitState(seed); var h = HumanBody.Create(female, o, pos, yaw); Random.state = keep; return h; }
    public static Ped SpawnPerson(Person q, Vector3 pos, float yaw)
    {
        if (!string.IsNullOrEmpty(q.model)) { var hc = HumanBody.CreateCustom(q.model, pos, yaw, q.skin, q.shades); if (hc) { var pc = hc.gameObject.AddComponent<Ped>(); pc.body = hc; pc.Setup(); pc.speed = hc.Likes; pc.who = q; q.ped = pc; pc.mind = new Mind(pc); pc.st = State.Lead; return pc; } }
        var o = q.look; o.pooled = true; o.cop = false; o.unit = 0; o.style = q.style; var h = Make(q.female, o, pos, yaw, q.seed);
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.Dress(q); pd.lookSeed = q.seed; pd.lookStyle = q.style; pd.Setup(); pd.speed = h.Likes; pd.who = q; q.ped = pd; pd.mind = new Mind(pd); pd.st = State.Lead; return pd;
    }
    // their own clothes and colours (one texture each, freed with the body); a cap or backpack keeps its own material
    RenderTexture lookTex; Material lookMat;
    void Dress(Person q)
    {
        var o = q.look; o.pooled = o.cop = false; o.unit = 0; var m = q.mat; if (!m) { lookTex = PeopleLook.Compose(body.variant, o, Gfx.Q >= 1 ? 1024 : 512); lookMat = m = PeopleLook.MakeMaterial(body.variant, lookTex); } var hm = PeopleLook.HairMat(o.hair);
        foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name.StartsWith("HairCards")) r.sharedMaterial = hm; else if (!r.name.StartsWith("Acc_")) r.sharedMaterial = m; body.mat = m; body.hairMat = hm;
    }
    void FreeLook() { if (lookTex) { lookTex.Release(); Destroy(lookTex); } if (lookMat) Destroy(lookMat); }
    // from now on somebody else decides what this person does
    public Mind Lead() { if (mind == null) { mind = new Mind(this); if (habit != Habit.None) { var bp0 = GetComponent<BodyPose>(); if (bp0) bp0.Set(BodyPose.P.None); } Part(); } if (!Down && st != State.Ride) st = State.Lead; return mind; }
    // back to being an ordinary passer-by
    public void Resume()
    {
        if (st == State.Ride) Unseat(); mind = null; foe = false; body.crouch = false; pace = 0; stagger = 0; if (armed) { armed.aiming = false; armed.Equip(Gun.Fists); gun = Gun.Fists; } var bp = GetComponent<BodyPose>(); if (bp) bp.Set(BodyPose.P.None); if (Down) return;
        var pos = transform.position;
        if (World.SnapToWalk(pos, 300, out int w, out float ss))
        {
            var q = World.walks[w].Eval(ss, out var tan); float dd = Vector3.Dot(tan, transform.forward) >= 0 ? 1 : -1; var side = new Vector3(tan.z, 0, -tan.x) * dd; var off = pos - q; off.y = 0;
            if (off.magnitude < 2.6f) { path = w; s = ss; dir = dd; lat = Vector3.Dot(off, side); st = State.Walk; timer = 0; speed = Mathf.Max(1.05f, speed); return; }
        }
        mind = new Mind(this); mind.Set(Job.Leave); st = State.Lead;
    }

    // ------------------------------------------------------------------ walking freely
    public const int SOLID = Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp; static readonly float[] FAN = { 0, 25, -25, 50, -50, 78, -78, 108, -108, 145, -145 }; float steerT, steerA, steerSide = 1; Vector3 dest; static readonly List<Vector3> crowd = new List<Vector3>();
    public void FlipSide() { steerSide = -steerSide; steerT = 0; }
    // stops: from a run it takes a step or two
    int strideF, shyF; Vector3 strideD = Vector3.forward;
    public void Halt()
    {
        steerA = 0; int fr = Time.frameCount; if (strideF == fr) return; if (fr - strideF > 2 || pace < .2f) { pace = 0; if (mind != null && (mind.job == Job.Stand || mind.job == Job.Follow || mind.job == Job.Go || mind.job == Job.Film || mind.job == Job.Hands) && shyF != fr) { shyF = fr; Shy(Time.deltaTime, mind.job == Job.Follow || mind.job == Job.Go ? Crowd.ROOM : .58f); } else body.Locomote(0); return; } body.Locomote(0); strideF = fr; float dt = Time.deltaTime; pace = Mathf.MoveTowards(pace, 0, dt * 9); Advance(strideD, pace * dt);
    }
    public void Freeze() { pace = 0; stepVel = Vector3.zero; go = 0; body.Locomote(0); body.Moved(); }
    bool Advance(Vector3 d, float step)
    {
        var pos = transform.position; if (step <= 0) return false; for (int k = 0; k < 2; k++)
            if (Physics.SphereCast(pos + Vector3.up * .82f, .26f, d, out var h, .1f + step, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f)
            { var n = h.normal; n.y = 0; if (n.sqrMagnitude < .05f) break; n.Normalize(); var sl = Vector3.ProjectOnPlane(d, n); if (sl.magnitude < .08f) { step = 0; break; } step *= sl.magnitude; d = sl.normalized; }
        if (World.Lake(pos + d * .7f)) step = 0; var to = pos + d * step; float dt = Time.deltaTime;
        if (Physics.Raycast(to + Vector3.up * 1.3f, Vector3.down, out var g, 5, Game.GroundMask, QueryTriggerInteraction.Ignore)) to.y = Mathf.MoveTowards(pos.y, g.point.y, 4 * dt); else to.y = Mathf.Max(0, pos.y - 6 * dt);
        transform.position = to; strideD = d; return step > 0;
    }
    public void Turn(Vector3 to, float dt) => Face(to - transform.position, dt * .6f);
    // is there a straight way somebody could walk?
    public static bool Open(Vector3 a, Vector3 b)
    {
        var d = b - a; d.y = 0; float L = d.magnitude; if (L < .5f) return true; if (Mathf.Abs(a.y - b.y) > 2.4f) return false; if (Physics.SphereCast(a + Vector3.up * .85f, .28f, d / L, out var h, L - .25f, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f) return false; return !World.LakeBetween(a, b);
    }
    // One step in the wanted direction: steers round walls, cars, furniture and people, slides along what it touches, follows the
    // ground, stays out of the water. The legs follow what really happened, so nobody walks on the spot.
    public bool Stride(Vector3 want, float sp, float dt, Vector3? to0 = null)
    {
        dest = to0 ?? new Vector3(1e6f, 0, 1e6f);
        want.y = 0; var pos = transform.position; if (sp <= .05f || want.sqrMagnitude < 1e-5f) { Halt(); return false; } want.Normalize(); pace = Mathf.MoveTowards(pace, sp, dt * (sp > pace ? 5f : 11f));
        steerT -= dt; if (steerT <= 0) { steerT = Random.Range(.08f, .13f); steerA = Steer(pos, want, pace); }
        // the way bends, it does not jump; somebody facing the wrong way turns round first
        var d = Quaternion.AngleAxis(steerA, Vector3.up) * want; if (Time.frameCount - strideF > 2) strideD = d; strideF = Time.frameCount; d = Vector3.RotateTowards(strideD, d, dt * Mathf.Lerp(9, 6, pace / 5), 0); d.y = 0; if (d.sqrMagnitude < 1e-4f) d = want; d.Normalize(); Crowd.Refresh(); var shy = Crowd.Push(this, cid, 0, pos); if (shy.sqrMagnitude > .01f) { d = d * Mathf.Max(.4f, pace) + shy; d.y = 0; d.Normalize(); } float k0 = Ahead(d), step = pace * k0 * dt; bool went = Advance(d, step); Face(went ? strideD : want, dt); body.Locomote(went ? pace * k0 : 0); return went || k0 < .2f;
    }
    static bool Near2(Vector3 a, Vector3 b, float r2) { float x = a.x - b.x, z = a.z - b.z; return x * x + z * z < r2; }
    float Steer(Vector3 pos, Vector3 want, float sp)
    {
        crowd.Clear(); foreach (var q in all) if (q && q != this && q.st != State.Ride && !q.Dead) { var c = q.transform.position; if (Near2(c, pos, 4) && !Near2(c, dest, .8f)) crowd.Add(c); } var pl = Game.I.player; if (!pl.InCar && Near2(pl.transform.position, pos, 4) && !Near2(pl.transform.position, dest, .8f)) crowd.Add(pl.transform.position);
        float L = .9f + sp * .5f, best = -99, ba = 0; var o = pos + Vector3.up * .82f;
        foreach (float a0 in FAN)
        {
            float a = a0 * steerSide, c = L; var d = Quaternion.AngleAxis(a, Vector3.up) * want; if (Physics.SphereCast(o, .29f, d, out var h, L, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f) c = h.distance;
            float sc = Mathf.Cos(a * Mathf.Deg2Rad) + c / L * 1.3f - (c < .25f ? 1.5f : 0); bool wet = World.Lake(pos + d * Mathf.Min(c, 1.6f)); if (wet) sc -= 4; bool busy = false;
            foreach (var q in crowd) { var r = q - pos; r.y = 0; float ah = Vector3.Dot(r, d); if (ah < .05f || ah > 1.7f) continue; float la = (r - d * ah).magnitude; if (la > .6f) continue; sc -= .75f * (1 - la / .6f); busy = true; }
            if (sc > best + .001f) { best = sc; ba = a; } if (a0 == 0 && c >= L && !wet && !busy) break;
        }
        if (ba != 0) steerSide = Mathf.Sign(ba); return ba;
    }
    // legs one way, weapon another
    public void Strafe(Vector3 mv, float sp, Vector3 aim, float dt) { if (sp > .05f && mv.sqrMagnitude > 1e-4f) Step(mv, sp, dt); else Coast(dt); pace = stepVel.magnitude; LegAim(transform, body, stepVel, aim, pace, dt); }

    // ------------------------------------------------------------------ in a car
    public static Vector3 SeatAt(Car c, int i) { var s0 = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); return i == 0 ? s0 : i == 1 ? new Vector3(-s0.x, s0.y, s0.z) : new Vector3(i == 2 ? -s0.x : s0.x, s0.y + .02f, s0.z - .86f); }
    public static Vector3 DoorAt(Car c, int i) => c.transform.position + c.transform.right * ((i == 1 || i == 2 ? 1 : -1) * (c.halfWidth + .55f)) + c.transform.forward * (i >= 2 ? -.85f : .15f);
    public void Sit(Car c, int i)
    {
        if (Dead || !c) return; st = State.Ride; rideCar = c; rideSeat = i; pace = 0; stagger = 0; body.crouch = false; if (armed) { armed.aiming = false; armed.Show(false); } col.enabled = false; rb.interpolation = RigidbodyInterpolation.None; rb.detectCollisions = false;
        bool near = Boarding.Worth(c, transform.position); Vector3 p0 = transform.position; var q0 = transform.rotation; Freeze(); c.Seat(body, SeatAt(c, i)); if (near) Boarding.In(body, c, SeatAt(c, i), p0, q0, i >= 2); else { Sfx.At(Sfx.DoorOpen, c.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, c.transform.position, .8f, Random.Range(.95f, 1.05f), 40, .6f); }
    }
    // now: at once, without the motion of getting out
    public void Unseat(bool now = false)
    {
        var c = rideCar; rideCar = null; Vector3 sp0 = transform.position; var sq0 = transform.rotation; transform.SetParent(null, true); body.SetShadows(true); body.SetVisible(true); col.enabled = true; rb.detectCollisions = true; rb.interpolation = RigidbodyInterpolation.None; if (st == State.Ride) st = State.Lead; if (armed) armed.Show(true);
        var spot = transform.position; float yaw = transform.eulerAngles.y;
        if (c)
        {
            var t = c.transform; bool right = rideSeat == 1 || rideSeat == 2; float w = (c.halfWidth + .75f) * (right ? 1 : -1), z = rideSeat >= 2 ? -.85f : .15f; Vector3 r = t.right, f = t.forward; r.y = f.y = 0; if (f.magnitude < .3f) f = new Vector3(t.up.x, 0, t.up.z); f.Normalize(); if (r.magnitude < .3f) r = Vector3.Cross(Vector3.up, f); r.Normalize(); yaw = t.eulerAngles.y + (right ? 90 : -90);
            Vector3[] tries = { t.position + r * w + f * z, t.position + r * w + f * (z - 1.3f), t.position - r * w + f * z, t.position - f * (c.halfLength + .8f), t.position + f * (c.halfLength + .8f), t.position + Vector3.up * 1.9f }; spot = tries[5]; int way = 5;
            for (int i = 0; i < tries.Length; i++) { var q = tries[i]; var v = q; if (Physics.Raycast(q + Vector3.up * 1.6f, Vector3.down, out var g, 6, Game.GroundMask, QueryTriggerInteraction.Ignore)) v.y = g.point.y; if (World.Lake(v) || Physics.CheckCapsule(v + Vector3.up * .45f, v + Vector3.up * 1.5f, .27f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) continue; spot = v; way = i; break; }
            if (!now && t.up.y > .6f && way <= 1 && c.rb && c.rb.linearVelocity.magnitude < 2 && Boarding.Worth(c, spot)) { transform.SetPositionAndRotation(spot, Quaternion.Euler(0, yaw, 0)); Freeze(); Boarding.Out(body, c, SeatAt(c, rideSeat), sp0, sq0, rideSeat >= 2); return; }
            Sfx.At(Sfx.DoorOpen, t.position, .7f, 1, 40); Sfx.At(Sfx.DoorClose, t.position, .8f, Random.Range(.95f, 1.05f), 40, .7f);
        }
        transform.SetPositionAndRotation(spot, Quaternion.Euler(0, yaw, 0)); Freeze(); body.Play("Idle", .12f);
    }

    // ------------------------------------------------------------------ weapons
    public void Arm(Gun g) { gun = g; armed = Armed.On(body); armed.Equip(g); armed.Show(st != State.Ride); rounds = 0; burst = 0; shotT = .4f; }
    public void Holster() { if (!armed) return; armed.aiming = false; armed.Equip(Gun.Fists); }
    bool Ahead(Vector3 m, Vector3 d, float L, Vector3 c) { var r = c - m; float k = Vector3.Dot(r, d); return k > .3f && k < L - .4f && (r - d * k).magnitude < .6f + k * .035f; }
    // would this shot go through somebody on our own side?
    bool Unsafe(Vector3 m, Vector3 at)
    {
        if (cop || wild) return false; var G = Game.I; var d = at - m; float L = d.magnitude; if (L < .5f) return false; d /= L; if (!foe && Ahead(m, d, L, G.PlayerPos + Vector3.up * (G.player.InCar ? .8f : 1.1f))) return true;
        foreach (var q in all) if (q && q != this && !q.Dead && q.mind != null && q.foe == foe && q.st != State.Ride && Ahead(m, d, L, q.Chest)) return true; return false;
    }
    public bool ShootAt(Vector3 at, float spread, float dmg, float dt, Car own = null)
    {
        shotT -= dt; if (shotT > 0 || gun == Gun.Fists || !armed || armed.reloadT > 0 || armed.AimW < .7f) return false; var g = Combat.Def(gun); var m = armed.MuzzlePos; var to = at - m; if (Vector3.Angle(transform.forward, new Vector3(to.x, 0, to.z)) > 105) return false;
        if (Unsafe(m, at)) { shotT = .2f; return false; }
        firing = this; Combat.Fire(g, m, (at + Vector3.up * Random.Range(-.22f, .22f) - m).normalized, g.pellets > 1 ? Mathf.Max(spread, 3.2f) : spread, dmg, this, own, false); firing = null; armed.Kick(g.kick);
        if (++rounds >= Mathf.Max(6, g.mag)) { rounds = 0; armed.reloadT = g.reload; shotT = g.reload + .25f; Sfx.At(g.longGun && gun != Gun.Smg ? Sfx.ReloadRifle : Sfx.Reload, m, .6f, 1, 30); }
        else if (g.auto) { if (burst <= 0) burst = wild ? Random.Range(9, 18) : Random.Range(3, 6); burst--; shotT = burst > 0 ? 60f / g.rpm : wild ? Random.Range(.25f, .55f) : Random.Range(.6f, 1.3f); } else shotT = gun == Gun.Launcher && wild ? Random.Range(1.9f, 2.9f) : gun == Gun.Shotgun ? Random.Range(wild ? .7f : 1.1f, wild ? 1.1f : 1.7f) : Random.Range(.4f, .9f);
        return true;
    }
    // Officers and visitors also fight the player's friends who shoot at them: whoever is closer, or whoever hit them last.
    Ped rival; float rivalT;
    bool Rival(Game G, float dt)
    {
        if (Friends.fighters.Count == 0) { rival = null; return false; } rivalT -= dt;
        if (rivalT <= 0)
        {
            rivalT = Random.Range(.4f, .7f); rival = null; float bd = 34, pd = Vector3.Distance(transform.position, G.PlayerPos); var eye = transform.position + Vector3.up * 1.55f;
            foreach (var q in Friends.fighters) { if (!q || q.Dead || q.st != State.Lead) continue; float d = Vector3.Distance(q.transform.position, transform.position); bool hit = hurtBy == q && HurtAgo < 5; if (d > 45 || !hit && d > pd * .7f) continue; d -= hit ? 18 : 0; if (d < bd && !Physics.Linecast(eye, q.Chest, Game.GroundMask, QueryTriggerInteraction.Ignore)) { bd = d; rival = q; } }
            if (rival && pd < 70 && !Physics.Linecast(eye, G.PlayerPos + Vector3.up * 1.15f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) G.Seen();      // they do not forget about you meanwhile
        }
        if (!rival || rival.Dead || rival.st != State.Lead) return false; if (stagger > 0) { stagger -= dt; armed.aiming = true; body.Locomote(0); return true; }
        var chest = rival.Chest; var v = chest - transform.position; v.y = 0; float dist = v.magnitude; armed.aiming = true; armed.aimPoint = chest; strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.8f, 2.2f); strafeDir = Random.value < .5f ? -1 : 1; }
        Vector3 mv = Vector3.zero; float sp = 0; if (dist > 17) { mv = v; sp = 2.8f; } else if (dist < 4) { mv = -v; sp = 1.8f; } else if (strafeT > .9f) { mv = Vector3.Cross(Vector3.up, v.normalized) * strafeDir; sp = 1.5f; } Strafe(mv, sp, v, dt);
        ShootAt(chest, unit == Unit.Alien ? 2.6f : unit == Unit.Patrol ? 3.4f : 2.4f, unit == Unit.Alien ? .3f : .42f, dt); return true;
    }
}

public enum Job { Stand, Talk, Follow, Go, Fight, Confront, Flee, Call, Film, Hands, Leave, Scene, Chat }

// What a led person is doing right now. The plans (friends, dates, enemies, witnesses) are made in Friends.cs, Foes and Npcs.cs;
// this is how they are carried out with a body.
public class Mind
{
    static Game G => Game.I; public readonly Ped p; public Job job = Job.Stand; public bool looking, sidewalks, side; public Vector3? lookAt; public float t, span = 9999, speed = 1.5f, stop = .9f, yaw = float.NaN; public Vector3 goal, from; public System.Action done, onTick; public Ped mate; public Vector3? gaze; public bool hand, asleep;      // mate: whom they chat with; gaze: what they look at in a scene; hand: hand in hand with the player
    public Person Who => p.who; Vector3 Pos => p.transform.position; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } BodyPose pose; public BodyPose Pose => pose ? pose : pose = BodyPose.On(p.body);
    public Mind(Ped ped) { p = ped; }
    public Mind Set(Job j)
    {
        if (job == Job.Call || job == Job.Film || job == Job.Hands) Pose.Set(BodyPose.P.None); if (job == Job.Fight || job == Job.Confront) { if (p.armed) p.armed.aiming = false; vsPlayer = false; target = null; cover = null; }
        job = j; t = 0; span = 9999; path = null; stuckT = 0; moving = false; p.body.crouch = false; hitT = animT = 0; said = false; holdT = 0; onTick = null; fleeTo = leaveTo = null; mate = null; gaze = null; asleep = false; lateT = 0; lateD = 1e9f; if (j != Job.Go) done = null; return this;
    }
    public void GoTo(Vector3 where, float sp, System.Action then = null, float near = .9f, bool walk = false) { Set(Job.Go); goal = where; speed = sp; done = then; stop = near; sidewalks = walk; }
    public void Post(Vector3 where, float faceYaw) { if (Flat(where - Pos).magnitude > 1.2f) GoTo(where, 1.5f, () => { Set(Job.Stand); yaw = faceYaw; }, .5f); else { Set(Job.Stand); yaw = faceYaw; } }

    public void Tick(float dt)
    {
        t += dt; onTick?.Invoke(); if (p.mind != this || p.Dead) return; looking = gaze.HasValue; lookAt = gaze; if (p.st == Ped.State.Ride) { RideTick(dt); return; }
        if (p.stagger > 0) { p.stagger -= dt; p.Halt(); return; } if (p.Boards) { p.Wait(); return; }
        if (duckT > 0) { duckT -= dt; p.body.crouch = false; p.body.Play("Cower", .25f); if (duckT <= 0) p.body.Play("Idle", .3f); return; }
        switch (job)
        {
            case Job.Stand: if (Aside(dt)) return; p.Halt(); { float d = Flat(G.PlayerPos - Pos).magnitude; if (d < 6.5f) { p.Turn(G.PlayerPos, dt); looking = true; } else if (!float.IsNaN(yaw)) p.Turn(Pos + Quaternion.Euler(0, yaw, 0) * Vector3.forward, dt); } if (t > span) Npcs.Release(p); return;
            case Job.Talk: p.Halt(); p.Turn(G.PlayerPos, dt); looking = true; return;
            case Job.Follow: FollowTick(dt); return;
            case Job.Go: if (MoveTo(goal, speed, dt, stop, sidewalks)) { var d = done; done = null; if (d != null) d(); else { Set(Job.Stand); } } else if (Flat(G.PlayerPos - Pos).magnitude < 5) looking = true; return;
            case Job.Fight: FightTick(dt); return;
            case Job.Confront: ConfrontTick(dt); return;
            case Job.Flee: FleeTick(dt); return;
            case Job.Call: CallTick(dt); return;
            case Job.Film: if (t > .3f) Pose.Set(BodyPose.P.Film); p.body.mood = 0; if (lookAt2 == null && Flat(G.PlayerPos - Pos).magnitude < 3.6f) { var bk = Flat(Pos - G.PlayerPos); p.Strafe(bk, 1.2f, -bk, dt); } else { p.Halt(); p.Turn(lookAt2 ?? G.PlayerPos, dt); } if (t > span) { Pose.Set(BodyPose.P.None); Npcs.Filmed(p); Npcs.Release(p); } return;
            case Job.Hands: { var bk = Flat(Pos - G.PlayerPos); if (bk.magnitude < 2.4f && t > .4f) p.Strafe(bk, .9f, -bk, dt); else { p.Halt(); p.Turn(G.PlayerPos, dt); } } looking = true; Pose.Set(BodyPose.P.Hands); if (Npcs.Aimed == p) holdT = 0; else holdT += dt; if (holdT > 1.4f) { Pose.Set(BodyPose.P.None); from = G.PlayerPos; Set(Job.Flee); span = 9; } return;
            case Job.Leave: LeaveTick(dt); return;
            case Job.Scene: looking = !asleep; return;
            case Job.Chat: ChatTick(dt); return;
        }
    }
    public Vector3? lookAt2;      // what they film instead of you
    // knocked down and up again
    public void Up() { p.body.crouch = false; pace0(); if (job == Job.Talk || job == Job.Film || job == Job.Call || job == Job.Hands || job == Job.Chat) { from = G.PlayerPos; Set(Job.Flee); span = 10; } if (p.armed) p.armed.Show(true); } void pace0() { p.pace = 0; stuckT = 0; path = null; }

    // ------------------------------------------------------------------ getting somewhere
    List<Vector3> path; int pi; Vector3 pathGoal, probe; float pathT, openT, stuckT, probeT, roadT, waitT, duckT, nextDuck; bool open, onRoad, danger; public bool Stuck => stuckT > 4;
    // Straight when nothing is in the way, otherwise along the sidewalks; looks before crossing a road. True once there.
    public bool MoveTo(Vector3 to, float sp, float dt, float near, bool walk = false)
    {
        var pos = Pos; float d = Flat(to - pos).magnitude; if (d <= near && Mathf.Abs(to.y - pos.y) < 3) { p.Halt(); path = null; return true; }
        openT -= dt; bool fresh = openT <= 0; if (fresh) { openT = .28f; open = d < (walk ? 13 : 42) && Ped.Open(pos, to); } var at = to;
        if (!open)
        {
            if (path == null || Flat(pathGoal - to).magnitude > 7 || Time.time > pathT) { path = World.FootRoute(pos, to); pi = 0; pathGoal = to; pathT = Time.time + 7; }
            while (pi < path.Count - 1 && (Flat(path[pi] - pos).magnitude < 1.3f || Flat(path[pi] - pos).magnitude < 4 && Vector3.Dot(Flat(path[pi + 1] - path[pi]), Flat(pos - path[pi])) > 0)) pi++; if (fresh && pi < path.Count - 1 && Flat(path[pi + 1] - pos).magnitude < 24 && Ped.Open(pos, path[pi + 1])) pi++; at = path[pi];
        }
        Walk(at, d < 2.2f ? Mathf.Max(1.1f, sp * d / 2.2f) : sp, dt); Unstick(to, sp, dt); return false;
    }
    void Walk(Vector3 at, float sp, float dt)
    {
        var dir = Flat(at - Pos).normalized; roadT -= dt; if (roadT <= 0) { roadT = .2f; var pos = Pos; onRoad = World.OnRoad(pos.x, pos.z); danger = false; if (!onRoad && job != Job.Fight && job != Job.Flee && job != Job.Confront) { var q = pos + dir * 1.7f; danger = World.OnRoad(q.x, q.z) && CarComing(pos, dir); } }
        if (danger && waitT < 7) { waitT += dt; p.Halt(); p.Turn(at, dt); return; } if (!danger) waitT = 0; p.Stride(dir, onRoad ? Mathf.Max(sp, 2.6f) : sp, dt, at);
    }
    public static bool CarComing(Vector3 pos, Vector3 dir)
    {
        foreach (var c in Car.all) { if (!c || c.dead || !c.rb) continue; var v = Flat(c.rb.linearVelocity); float s = v.magnitude; if (s < 2.5f) continue; var r = Flat(pos + dir * 3 - c.transform.position); if (r.magnitude > 8 + s * 2.4f) continue; float ah = Vector3.Dot(r, v / s); if (ah < -2) continue; if ((r - v / s * ah).magnitude < 4.4f && ah / s < 2.3f) return true; }
        return false;
    }
    // No progress: try the other side, then a new route; somebody nobody is looking at may skip ahead.
    void Unstick(Vector3 to, float sp, float dt)
    {
        probeT += dt; if (probeT < 1) return; float moved = Flat(Pos - probe).magnitude; probe = Pos; probeT = 0; if (waitT > 0) return; stuckT = moved < Mathf.Min(.35f, sp * .3f) ? stuckT + 1 : Mathf.Max(0, stuckT - 1.5f); if (stuckT == 2) { p.FlipSide(); if (path != null && pi < path.Count - 1) pi++; } else if (stuckT == 4) { p.FlipSide(); path = null; open = false; openT = 1.3f; }
        if (stuckT >= 5 && !G.NpcSees(Pos) || stuckT >= 11 && Flat(G.cam.transform.position - Pos).magnitude > 18) { if (Skip(to)) stuckT = 0; }
    }
    bool Skip(Vector3 to)
    {
        var r = World.FootRoute(Pos, to); float y = Pos.y; foreach (var q in r) { if (Flat(q - Pos).magnitude < 4 || Flat(q - G.PlayerPos).magnitude < 7) continue; if (Aliens.Ground(q, Mathf.Max(y, 0), out var g) && !G.NpcSees(g)) { p.transform.position = g; p.Freeze(); path = null; return true; } }
        for (int i = 0; i < 10; i++) { var q = Vector3.Lerp(Pos, to, .4f) + Quaternion.Euler(0, i * 36, 0) * Vector3.forward * 5; if (Flat(q - G.PlayerPos).magnitude > 7 && Aliens.Ground(q, Mathf.Max(y, 0), out var g) && !G.NpcSees(g)) { p.transform.position = g; path = null; return true; } }
        return false;
    }
    // Somebody who is expected (a friend on the way, a date, a rival) and gets no closer for a while turns up round the next corner instead,
    // as long as nobody sees it.
    float lateT, lateD = 1e9f;
    public bool Late(Vector3 to, float dt, float patience)
    {
        float d = Flat(to - Pos).magnitude; if (d < lateD - 1.5f) { lateD = d; lateT = 0; return false; } lateT += dt; if (lateT < patience || d < 5 || p.Down || p.st == Ped.State.Ride) return false; lateT = patience * .55f; if (G.NpcSees(Pos) && Flat(G.cam.transform.position - Pos).magnitude < 24) return false;
        if (!Npcs.HiddenAny(to, 7, 20, out var q, out float y) && (!Npcs.Beside(to, 4.5f, 9, out q, out y, out bool seen) || seen)) return false; Place(q, y); lateD = 1e9f; lateT = 0; return true;
    }
    public void Place(Vector3 at, float y) { p.transform.SetPositionAndRotation(at, Quaternion.Euler(0, y, 0)); path = null; open = false; openT = stuckT = waitT = 0; probe = at; p.Freeze(); }
    // Makes room: for the player walking into them, and in front of shop doors.
    float asideT, doorT; Vector3 asideD;
    bool Aside(float dt)
    {
        if (asideT > 0) { asideT -= dt; p.Stride(asideD, 1.7f, dt); return true; } var pl = G.player; if (pl.InCar) return false; var r = Flat(Pos - pl.transform.position); var v = pl.transform.forward;
        if (r.magnitude < 1.15f && pl.Speed > .8f && Vector3.Dot(r.normalized, v) > .3f) { var sd = Vector3.Cross(Vector3.up, v); asideD = sd * (Vector3.Dot(r, sd) >= 0 ? 1 : -1) + v * .25f; asideT = .6f; return true; }
        if (r.magnitude < .55f) { asideD = r.sqrMagnitude > .01f ? r : p.transform.right; asideT = .35f; return true; }
        doorT -= dt; if (doorT <= 0 && !(Who != null && Who.story)) { doorT = .5f; foreach (var s in World.stores) { if (s.kind == StoreKind.Paint) continue; var o = Flat(Pos - s.pos); float lim = Mathf.Min(s.radius, 3.2f); if (o.magnitude < lim) { asideD = o.sqrMagnitude > .04f ? o : p.transform.right; asideT = Mathf.Clamp((lim + .5f - o.magnitude) / 1.7f, .3f, 2f); return true; } } }
        return false;
    }

    // ------------------------------------------------------------------ following the player
    public bool moving, arriving, waitHere; public float farT, boardT, chatT = 20; float seeT; Vector3 way; bool said;
    public bool Boarding(Car c) => job == Job.Follow && G.player && G.player.car == c && c.rb && c.rb.linearVelocity.magnitude < 7;
    void FollowTick(float dt)
    {
        var pl = G.player; if (G.busy) { p.Halt(); return; } if (pl.InCar) { ToCar(dt); return; } boardT = 0; said = false; Vector3 pp = pl.transform.position, pos = Pos; float d = Flat(pp - pos).magnitude;
        if (waitHere) { if (Aside(dt)) return; p.Halt(); if (d < 7) { looking = true; p.Turn(pp, dt); } return; }
        if (arriving && d < 4.5f) { arriving = false; Friends.Arrived(p); } if (arriving && d > 8 && Late(pp, dt, 10)) return;
        // hand in hand: at the player's right, at the player's pace
        if (hand)
        {
            if (d > 2.6f || pl.Speed > 3.8f || pl.Swimming || pl.crouching || pl.Aiming || Npcs.Drawn || G.wanted >= 2) Love.LetGo(Who, null);
            else { var at = pp + pl.transform.right * .72f; var v = pl.transform.forward * (pl.Speed > .3f ? pl.Speed : 0) + Flat(at - pos) * 2.8f; if (v.magnitude > .24f) p.Stride(v, Mathf.Min(v.magnitude, 3.2f), dt, at); else { p.Halt(); p.Turn(pos + pl.transform.forward, dt); } looking = pl.Speed < .3f; moving = true; return; }
        }
        if (pl.Swimming && d < 14) { p.Halt(); p.Turn(pp, dt); looking = true; if (Time.time > chatW) { chatW = Time.time + 40; Friends.Line(p, "hang.swim"); } return; }
        farT = d > 120 ? farT + dt : 0; if (farT > 5) { farT = 0; Friends.CatchUp(p); return; }
        int k = Friends.Slot(p); Vector3 f = pl.transform.forward, r = pl.transform.right; var slot = pp + (side ? r * .95f + f * (pl.Speed > .5f ? .25f : 0) : k == 0 ? r * 1f - f * .95f : k == 1 ? -r * 1.05f - f * 1.05f : -f * 2.2f); float sd = Flat(slot - pos).magnitude; bool pm = pl.Speed > .4f;
        if (!moving && (d > 3.3f || pm && sd > 1.6f)) moving = true; else if (moving && (!pm && d < 2.4f || sd < .35f)) moving = false;
        if (!moving) { p.body.crouch = pl.crouching && d < 10; if (Aside(dt)) return; p.Halt(); looking = true; if (d < 6) p.Turn(pp, dt); return; }
        float want = arriving ? d > 12 ? 4.6f : 2.4f : d > 18 ? 6.5f : d > 8 ? 5.5f : Mathf.Clamp(pl.Speed + (sd - .5f) * 1.1f, 1.25f, 5.4f); p.body.crouch = pl.crouching && d < 9; if (p.body.crouch) want = Mathf.Min(want, 1.9f);
        seeT -= dt; if (seeT <= 0) { seeT = .22f; route = false; if (d < 50 && Ped.Open(pos, slot)) way = slot; else if (d < 50 && Ped.Open(pos, pp)) way = pp; else if (Npcs.Crumb(pos, out var c)) way = c; else route = true; }
        if (route) MoveTo(pp, want, dt, 1.6f); else { if (!pm && d < 3.2f) want = Mathf.Min(want, 1.6f); Walk(way, want, dt); Unstick(pp, want, dt); }
    }
    bool route; float chatW;
    // the player is in a car: get in on the passenger side, or wait
    void ToCar(float dt)
    {
        var pl = G.player; var c = pl.car; float v = c.rb.linearVelocity.magnitude; int seat = Friends.FreeSeat(c, p); boardT += dt; p.body.crouch = false; if (waitHere) { p.Halt(); return; }
        if (c.dead || seat < 0) { p.Halt(); if (!said && boardT > 1.2f) { said = true; Friends.Line(p, "hang.room"); } if (Flat(c.transform.position - Pos).magnitude > 130) Friends.CatchUp(p); return; }
        var door = Ped.DoorAt(c, seat); float d = Flat(door - Pos).magnitude, dc = Flat(c.transform.position - Pos).magnitude;
        if (v < 3 && (d < .8f || boardT > 4 && dc < c.halfLength + 1.2f && Flat(c.transform.position - Pos).magnitude < 3.6f)) { p.Sit(c, seat); boardT = 0; Friends.Seated(p); return; }
        if (dc > 55 && boardT > 12 || boardT > 50) { Friends.LeftBehind(p); return; } MoveTo(door, d > 6 || v > 1 ? 5.4f : 2.8f, dt, .25f);
    }
    float outT;
    void RideTick(float dt)
    {
        var c = p.rideCar; if (!c) return; looking = G.player.car == c && Mathf.Repeat(Time.time + p.lookSeed % 7, 9) < 3;
        if (c.dead) { p.Unseat(true); p.Blast(Random.Range(70f, 190f), c.transform.position, Vector3.up * 5 + Random.insideUnitSphere * 3, false); return; }
        if (c.Sinking) { p.Unseat(true); if (World.NearestArea(2, Pos, 500, out var sh, out var ctr)) { var o = Flat(sh - ctr).normalized; p.transform.position = new Vector3(sh.x, World.CURB, sh.z) + o * 1.8f; } return; }
        // everybody gets out when nobody is driving any more
        bool driven = G.player.car == c || c.GetComponent<NpcDriver>(); if (!driven && c.rb.linearVelocity.magnitude < 3) { outT += dt; if (outT > .3f + p.rideSeat * .3f) { outT = 0; p.Unseat(); if (job == Job.Fight && p.foe) { vsPlayer = true; target = null; } else if (job == Job.Scene && Friends.IsCrew(p)) Friends.Join(p.who); return; } } else outT = 0;
        if (job == Job.Fight || job == Job.Confront) RideFight(dt);
        if (c.playerDriven && p.rideSeat == 0) { int s = Friends.FreeSeat(c, p); if (s > 0) p.Sit(c, s); else p.Unseat(); }
    }
    // shooting out of the window
    void RideFight(float dt)
    {
        var c = p.rideCar; if (p.gun != Gun.Pistol && p.gun != Gun.Smg || !p.armed || p.rideSeat == 0) return; retargetT -= dt; if (retargetT <= 0) { retargetT = .5f; Friends.Retarget(this); if (job != Job.Fight) return; } if (!vsPlayer && (!target || target.Dead)) { p.armed.aiming = false; p.armed.Show(false); calmT += dt; if (calmT > calm) Friends.FightOver(p); return; } calmT = 0; Aim(out var tp, out var chest, out float ts); float d = Flat(tp - Pos).magnitude; losT -= dt; if (losT <= 0) { losT = .25f; los = d < 34 && !Physics.Linecast(Pos + Vector3.up * 1.2f, chest, Game.GroundMask, QueryTriggerInteraction.Ignore); }
        p.armed.Show(los); p.armed.aiming = los; p.armed.aimPoint = chest; if (los) p.ShootAt(chest, 4.2f + ts * .12f, .22f, dt, c);
    }

    // ------------------------------------------------------------------ fighting
    public Ped target; public bool vsPlayer; float losT, seen, punchT, hitT, animT, retargetT, calmT, strafeT, strafeS = 1, coverT, holdT, coverCd; bool los, lft; Vector3? cover; public float calm = 2.5f;
    public void Fight(Ped q, bool player) { Set(Job.Fight); target = q; vsPlayer = player; calmT = 0; seen = 0; }
    void Aim(out Vector3 tp, out Vector3 chest, out float ts)
    {
        if (vsPlayer || !target) { var pl = G.player; tp = G.PlayerPos; chest = tp + Vector3.up * (pl.InCar ? .8f : pl.IsDown ? .35f : pl.crouching ? .8f : 1.15f); ts = pl.InCar ? pl.car.rb.linearVelocity.magnitude : pl.Speed; }
        else { tp = target.transform.position; chest = target.Down ? target.Center : target.Chest; ts = target.pace; }
    }
    void FightTick(float dt)
    {
        retargetT -= dt; if (retargetT <= 0 && !p.wild) { retargetT = .4f; Friends.Retarget(this); if (p.mind != this || job != Job.Fight) return; }
        bool none = vsPlayer ? G.busy : !target || target.Dead; if (none) { calmT += dt; if (p.armed) p.armed.aiming = false; p.body.crouch = false; p.Halt(); if (calmT > calm && !p.wild) Friends.FightOver(p); return; } calmT = 0; Aim(out var tp, out var chest, out float ts);
        if (p.gun == Gun.Fists || !p.armed) Melee(tp, dt); else GunFight(tp, chest, ts, dt);
    }
    void Melee(Vector3 tp, float dt)
    {
        var v = Flat(tp - Pos); float d = v.magnitude; punchT -= dt; if (animT > 0) animT -= dt; bool car = vsPlayer && G.player.InCar; if (hitT > 0) { hitT -= dt; if (hitT <= 0 && d < (car ? 2.6f : 1.75f)) Land(v.normalized, car); }
        if (d > (car ? 2.2f : 1.25f)) { if (animT <= 0) MoveTo(tp, d > 4 ? 5.4f : 3.4f, dt, car ? 2f : 1.1f); return; } p.Turn(tp, dt * 2); p.pace = 0; if (animT <= 0) p.body.Locomote(0);
        if (punchT <= 0) { punchT = Random.Range(.8f, 1.25f); lft = !lft; float m = Random.value; p.body.Guard(1.8f); p.body.Act(m < .15f ? "Kick" : m < .32f ? "Hook" : lft ? "Jab" : "Cross", 1.15f, .06f, .10f, false, .03f); animT = .5f; hitT = m < .32f ? .28f : .16f; }
    }
    void Land(Vector3 dir, bool car)
    {
        if (car) { Sfx.At(Sfx.Clang, Pos, .5f, .8f, 25); return; } if (!vsPlayer) { if (target && !target.Dead) { Ped.firing = p; target.Punched(p.foe ? 11 : 15, dir, false); Ped.firing = null; } return; }
        if (G.player.IsDown || G.busy) return; Sfx.At(Sfx.Punch, G.PlayerPos + Vector3.up, .9f, Random.Range(.9f, 1.1f), 25); G.HurtBullet(8, Pos);
    }
    void GunFight(Vector3 tp, Vector3 chest, float ts, float dt)
    {
        var pos = Pos; var v = Flat(tp - pos); float d = v.magnitude; var a = p.armed; a.aimPoint = chest; losT -= dt;
        if (losT <= 0) { losT = Random.Range(.15f, .28f); los = !(vsPlayer && Oddities.Hidden) && d < 75 && (!Physics.Linecast(pos + Vector3.up * 1.52f, chest, out var h, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) || vsPlayer && G.player.InCar && h.collider.GetComponentInParent<Car>() == G.player.car); }
        seen = los ? seen + dt : Mathf.Max(0, seen - dt * 2); coverCd -= dt; float spread = p.wild ? 1.5f + ts * .12f + (d > 30 ? .5f : 0) : (p.foe ? 3f : 2.1f) + ts * .2f + (d > 30 ? .7f : 0), dmg = p.wild ? (vsPlayer ? .42f : 1.6f) : p.foe ? .26f : .62f;
        // into cover when hit or empty: behind a car, a wall, a planter; up again to shoot
        if (cover.HasValue)
        {
            coverT -= dt; float cd = Flat(cover.Value - pos).magnitude; if (cd > .6f && coverT > 0) { a.aiming = false; p.body.crouch = false; MoveTo(cover.Value, 4.8f, dt, .5f); return; }
            if (coverT > 0) { p.body.crouch = true; a.aiming = false; p.Strafe(Vector3.zero, 0, v, dt); return; } p.body.crouch = false; cover = null; coverCd = Random.Range(5f, 9f);
        }
        if (!p.wild && coverCd <= 0 && d < 45 && (p.HurtAgo < .8f || a.reloadT > .8f) && FindCover(pos, chest, out var c)) { cover = c; coverT = Random.Range(2.6f, 4f); return; }
        // friends stay near the player
        if (!p.foe && Friends.IsCrew(p) && Flat(G.PlayerPos - pos).magnitude > 26 && d > 12) { a.aiming = los; MoveTo(G.PlayerPos, 5.4f, dt, 8); return; }
        if (!los || d > 36) { a.aiming = false; MoveTo(tp, d > 18 ? 5.4f : 4.2f, dt, 2.5f); return; }
        a.aiming = true; strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.8f, 2.1f); strafeS = Random.value < .5f ? -1 : 1; } Vector3 mv = Vector3.zero; float sp = 0; if (d > 17) { mv = v.normalized; sp = 2.8f; } else if (d < 4.5f) { mv = -v.normalized; sp = 1.8f; } else if (strafeT > .9f) { mv = Vector3.Cross(Vector3.up, v.normalized) * strafeS; sp = 1.5f; }
        p.Strafe(mv, sp, v, dt); if (seen > (p.foe ? .7f : .35f)) p.ShootAt(chest, spread, dmg, dt);
    }
    bool FindCover(Vector3 pos, Vector3 threat, out Vector3 best)
    {
        best = pos; float bs = 1e9f; for (int i = 0; i < 14; i++) { float an = i * 51.4f + Random.value * 20, r = 2 + i * .45f; var q = pos + Quaternion.Euler(0, an, 0) * Vector3.forward * r; if (!Aliens.Ground(q, Mathf.Max(0, pos.y), out var g)) continue; float dt2 = Flat(threat - g).magnitude; if (dt2 < 5) continue; if (!Physics.Linecast(g + Vector3.up * .7f, threat, Ped.SOLID, QueryTriggerInteraction.Ignore)) continue; float s = r + (Physics.Linecast(g + Vector3.up * 1.5f, threat, Game.GroundMask, QueryTriggerInteraction.Ignore) ? 3 : 0); if (s < bs && Ped.Open(pos, g)) { bs = s; best = g; } }
        return bs < 1e8f;
    }
    // An enemy comes up to you, says what they think, and waits a moment: the moment to talk them out of it.
    public float reach = 4.5f, patience = 5f; public bool Facing => job == Job.Confront && said;
    void ConfrontTick(float dt)
    {
        var pl = G.player; Vector3 pp = G.PlayerPos; float d = Flat(pp - Pos).magnitude; vsPlayer = true; if (G.busy) { Set(Job.Leave); return; }
        if (pl.InCar && pl.car.rb.linearVelocity.magnitude > 5 || t > 75) { if (p.gun != Gun.Fists && d < 40) { Fight(null, true); return; } if (t > 75) { Set(Job.Leave); return; } }
        bool near = d < reach && Ped.Open(Pos, pp); if (!said) { if (!near) { MoveTo(pp, d > 22 ? 5.2f : d > 9 ? 3.4f : 2.2f, dt, reach * .8f); if (p.armed) p.armed.aiming = false; return; } said = true; holdT = 0; Friends.Taunt(p); }
        p.Halt(); p.Turn(pp, dt * 1.6f); looking = true; holdT += dt; if (p.armed && p.gun != Gun.Fists) { p.armed.aiming = holdT > .5f; p.armed.aimPoint = pp + Vector3.up * 1.15f; }
        if (holdT > patience || d > reach + 7 || pl.Aiming && Npcs.Aimed == p && holdT > 1.2f) Fight(null, true);
    }
    public void Hurt(float dmg, bool byPlayer, Ped by)
    {
        if (p.Dead) return; if (p.wild) { Rampage.Hurt(p, byPlayer, by); return; } if (job == Job.Confront && byPlayer) { Fight(null, true); return; } if (job == Job.Call || job == Job.Film || job == Job.Hands || job == Job.Talk || job == Job.Chat) { if (Talk.ped == p) Talk.Break(); if (p.mind != this) return; if (job != Job.Fight) { from = G.PlayerPos; Set(Job.Flee); span = 10; } } if (job == Job.Fight && byPlayer && p.foe) { vsPlayer = true; target = null; }
        Friends.LedHurt(p, dmg, byPlayer, by);
    }
    // shots or a crash close by
    public void Alarm(Vector3 at, bool shots)
    {
        if (p.Dead || p.Down || p.foe || job == Job.Fight || job == Job.Confront || job == Job.Flee || job == Job.Scene) return; if (Friends.Alarm(p, at, shots)) return;
        if (p.st == Ped.State.Ride) return; bool mine = Who != null && (Who.friend || Who.partner || Who.dating || Who.story);
        if (!mine && job != Job.Follow) { if (Talk.ped == p) Talk.Break(); if (p.mind != this) { if (p.mind == null) p.Panic(at, shots); return; } from = at; Set(Job.Flee); span = Random.Range(7f, 11f); return; }
        if (shots && duckT <= 0 && Time.time > nextDuck && Flat(at - Pos).magnitude < 24) { nextDuck = Time.time + Random.Range(6f, 10f); duckT = Random.Range(2.2f, 4.2f); if (Random.value < .5f) Friends.Line(p, "hang.duck"); }
    }

    // two passers-by who stop for a word (Chatter.cs says what): up to each other, face to face
    void ChatTick(float dt)
    {
        if (!mate || mate.Dead || mate.Down || mate.mind == null || mate.mind.job != Job.Chat) { if (t > .4f) Npcs.Release(p); else p.Halt(); return; } if (Aside(dt)) return; var v = Flat(mate.transform.position - Pos); float d = v.magnitude; looking = true; lookAt = mate.transform.position + Vector3.up * 1.6f;
        if (d > 1.3f && t < 7) p.Stride(v, d > 2.5f ? 1.7f : 1.15f, dt, mate.transform.position); else if (d < .7f) p.Strafe(-v, .5f, v, dt); else { p.Halt(); p.Turn(mate.transform.position, dt); } if (t > 60) Npcs.Release(p);
    }

    // ------------------------------------------------------------------ strangers
    Vector3? fleeTo;
    void FleeTick(float dt)
    {
        if (t > span && Flat(G.PlayerPos - Pos).magnitude > 12 || t > span + 12) { fleeTo = null; Npcs.Release(p); return; }
        if (!fleeTo.HasValue) { var away = Flat(Pos - from); if (away.sqrMagnitude < .1f) away = -p.transform.forward; var q = Pos + Quaternion.Euler(0, Random.Range(-45f, 45f), 0) * away.normalized * 26; if (World.SnapToWalk(q, 60, out int w, out float s)) { q = World.walks[w].Eval(s, out _); q.y = World.CURB; } fleeTo = q; path = null; }
        if (MoveTo(fleeTo.Value, 5.3f, dt, 1.5f)) fleeTo = null;
    }
    public float Calling => job == Job.Call ? Mathf.Clamp01((t - 2.4f) / 5.2f) : 0; public const float CALL = 7.6f;
    void CallTick(float dt)
    {
        if (t < 1.8f) { var away = Flat(Pos - from); p.Stride(away.sqrMagnitude > .1f ? away : p.transform.forward, 3.4f, dt); return; } p.Halt(); p.Turn(G.PlayerPos, dt * .5f); looking = true; Pose.Set(BodyPose.P.Call);
        if (!said && t > 2.5f) { said = true; Npcs.Bark(p, Lines.Get("bark.call", p.who)); } if (t > CALL) { Pose.Set(BodyPose.P.None); Npcs.Called(p); from = G.PlayerPos; Set(Job.Flee); span = 6; }
    }
    // walks back to the sidewalk and becomes part of the crowd again
    Vector3? leaveTo; public bool hurry;
    void LeaveTick(float dt)
    {
        if (!leaveTo.HasValue) { var pos = Pos; Vector3 q; if (World.SnapToWalk(pos, 300, out int w, out float s)) { q = World.walks[w].Eval(s, out _); q.y = World.CURB; } else q = pos + Flat(pos - G.PlayerPos).normalized * 60; leaveTo = q; }
        if (MoveTo(leaveTo.Value, hurry ? 4.8f : 1.5f, dt, .8f)) { leaveTo = null; if (World.OnSidewalk(Pos, 2.5f)) { p.Resume(); if (hurry && p.mind == null) p.Panic(G.PlayerPos); } }
    }
}

// Drives a car along the real streets to somewhere (or after somebody) for one of the people you know. Keeps its lane, slows for bends
// and for whatever is in front, gets unstuck, and stops when it is there.
public class NpcDriver : MonoBehaviour
{
    public Car car; public Ped who; public System.Func<Vector3> goal; public float stopAt = 15, cruise = 18; public bool chase; public System.Action onArrive; readonly List<Vector3> way = new List<Vector3>(); int i; float planT, blocked, rev, revSteer, life, dodge; Vector3 planned; CarAI lamp; bool stopping; public float Life => life; static Game G => Game.I;
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public static NpcDriver Drive(Car c, Ped who, System.Func<Vector3> goal, float stopAt, float cruise, bool chase, System.Action onArrive)
    {
        var d = c.gameObject.AddComponent<NpcDriver>(); d.car = c; d.who = who; d.goal = goal; d.stopAt = stopAt; d.cruise = cruise; d.chase = chase; d.onArrive = onArrive; c.handbrake = c.brakeHold = false; if (who.rideCar != c) who.Sit(c, 0);
        d.lamp = c.gameObject.AddComponent<CarAI>(); c.ai = d.lamp; return d;      // an idle traffic brain: headlights, engine sound, and other drivers treat it as a car with somebody in it
    }
    public void End() { if (car) { if (lamp && car.ai == lamp) car.ai = null; if (!car.playerDriven) { car.throttle = car.steer = 0; car.brakeHold = true; car.handbrake = true; } } if (lamp) Destroy(lamp); Destroy(this); enabled = false; }
    void Plan(Vector3 g)
    {
        planned = g; planT = 3; i = 0; way.Clear(); var r = World.Route(transform.position, g, out _);
        for (int k = 1; k + 2 < r.Count; k++)
        {
            Vector3 a = r[k], b = r[k + 1], d = Flat(b - a); float L = d.magnitude; if (L < .6f) continue; d /= L; var rt = new Vector3(d.z, 0, -d.x); float off = 2.2f; int e = World.NearestEdge((a + b) * .5f, 9, true, 9, out _, out _);
            if (e >= 0) { var E = World.edges[e]; if (Vector3.Dot(E.dir, d) < 0 && E.rev >= 0) E = World.edges[E.rev]; if (Vector3.Dot(E.dir, d) > .5f) off = E.LaneOffset(E.lanes - 1); } way.Add(a + rt * off); way.Add(b + rt * off);
        }
        if (way.Count == 0) way.Add(r.Count > 2 ? r[r.Count - 2] : g);
    }
    void FixedUpdate()
    {
        if (!car || car.dead || car.Sinking || car.playerDriven || !who || who.Dead || who.rideCar != car || lamp && lamp.edge >= 0) { End(); return; }
        float dt = Time.fixedDeltaTime; life += dt; var pos = transform.position; Vector3 fwd = Flat(transform.forward).normalized, right = new Vector3(fwd.z, 0, -fwd.x), g = goal(); float d = Flat(g - pos).magnitude, v = car.Speed, sp = Mathf.Abs(v); planT -= dt; if (way.Count == 0 || planT <= 0 && Flat(g - planned).magnitude > 18 || planT < -14) Plan(g);
        bool see = d < 60 && !Physics.Linecast(pos + Vector3.up * 1.4f, g + Vector3.up * 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore);
        while (i < way.Count - 1 && (Flat(way[i] - pos).magnitude < 5 || Vector3.Dot(Flat(way[i + 1] - way[i]), Flat(pos - way[i])) > 0 && Flat(way[i + 1] - pos).magnitude < Flat(way[i + 1] - way[i]).magnitude)) i++;
        float look = 7 + sp * .5f; var target = way[Mathf.Min(i, way.Count - 1)]; { var from = pos; float left = look; for (int k = i; k < way.Count; k++) { float L = Flat(way[k] - from).magnitude; if (L >= left) { target = from + Flat(way[k] - from).normalized * left; break; } left -= L; from = way[k]; target = from; } }
        bool last = i >= way.Count - 1 && Flat(way[way.Count - 1] - pos).magnitude < 12; if (chase && see && d < 40) target = g;
        // there: in sight and close enough, or as near as the road goes
        bool there = d < stopAt && (see || d < stopAt * .6f) || last && d < stopAt + 35; if (there && !(chase && G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 4)) stopping = true; else if (d > stopAt + 14) stopping = false;
        if (stopping) { car.throttle = v > 1 ? -1 : 0; car.steer = 0; car.brakeHold = sp < 2.5f; if (sp < .6f) { var a = onArrive; End(); a?.Invoke(); } return; }
        var to = Flat(target - pos); float diff = Vector3.SignedAngle(fwd, to, Vector3.up), steer = Mathf.Clamp(diff / 22f, -1, 1), want = cruise; want *= 1 - Mathf.Min(Mathf.Abs(diff) / 70f, .72f); if (i + 1 < way.Count) { float bend = Vector3.Angle(fwd, Flat(way[Mathf.Min(way.Count - 1, i + 1)] - pos)); if (bend > 25 && Flat(way[i] - pos).magnitude < 26) want = Mathf.Min(want, 8); } if (!chase) want = Mathf.Min(want, 4 + Mathf.Sqrt(2 * 3.2f * Mathf.Max(0, d - stopAt)));
        float ahead = 6 + sp * .9f; dodge = Mathf.MoveTowards(dodge, 0, dt * 2);
        if (Physics.SphereCast(pos + Vector3.up * .9f + fwd * car.halfLength, .95f, fwd, out var oh, ahead, 1 << Game.LCar, QueryTriggerInteraction.Ignore)) { var oc = oh.collider.GetComponentInParent<Car>(); if (oc && oc != car && !(chase && oc == G.player.car)) { float lat = Vector3.Dot(oh.point - pos, right), os = oc.rb ? Vector3.Dot(oc.rb.linearVelocity, fwd) : 0; dodge = Mathf.MoveTowards(dodge, lat > 0 ? -.7f : .7f, dt * 7); want = Mathf.Min(want, Mathf.Max(chase ? 6 : os < 1 ? 4 : os, oh.distance * 1.1f)); } }
        foreach (var q in Ped.all) { if (!q || q.Dead || q.st == Ped.State.Ride || chase && q.mind == null) continue; var r = q.transform.position - pos; if (Mathf.Abs(r.x) > 22 || Mathf.Abs(r.z) > 22) continue; float ah = Vector3.Dot(r, fwd), lat = Mathf.Abs(Vector3.Dot(r, right)); if (ah > 0 && ah < 5 + sp * .9f && lat < car.halfWidth + .9f && q.InRoad) want = Mathf.Min(want, Mathf.Max(0, (ah - car.halfLength - 2) * 1.1f)); }
        if (!chase || d > 12) { var pl = G.player; if (!pl.InCar) { var r = pl.transform.position - pos; float ah = Vector3.Dot(r, fwd); if (ah > 0 && ah < 14 && Mathf.Abs(Vector3.Dot(r, right)) < 2.2f && !chase) want = Mathf.Min(want, Mathf.Max(0, (ah - 6) * .8f)); } }
        steer = Mathf.Clamp(steer + dodge, -1, 1); if (rev > 0) { rev -= dt; car.throttle = -1; car.steer = revSteer; car.brakeHold = false; return; } if (want > 4 && sp < 1.1f) { blocked += dt; if (blocked > 2) { rev = 1.4f; revSteer = -steer; blocked = 0; } } else blocked = Mathf.Max(0, blocked - dt);
        car.steer = steer; car.throttle = Mathf.Clamp((want - v) * .4f, -1, 1); car.brakeHold = want < .5f && sp < 1.5f; car.handbrake = false;
    }
}
