using System.Collections.Generic;
using UnityEngine;

// Pedestrian on the real sidewalks: walks a sidewalk, crosses at the crosswalk to the other side, idles, panics, cowers,
// gets knocked over (ragdoll) and gets back up, bleeds and dies. Police officers, SWAT and soldiers reuse it in Cop mode:
// they chase on foot, arrest at one star and fight with guns from two stars on. People with a mind of their own (talking, friends,
// enemies, dates, witnesses) are in Lead or Ride mode: Mind.cs drives them.
public partial class Ped : MonoBehaviour
{
    public static readonly List<Ped> all = new List<Ped>();
    public enum State { Walk, Idle, Cross, Panic, Knocked, Cop, Cower, Dead, GetUp, Lead, Ride, Held }
    public enum Unit { Civilian, Patrol, Swat, Soldier, Alien }
    public State st; public HumanBody body; public bool cop; public Unit unit; public float hp = 100; public bool Dead => st == State.Dead; public Armed armed; public Gun gun; public Car home; public float hold; public bool temp;
    Rigidbody rb; CapsuleCollider col; Ragdoll rag;
    // people keep to their own line on the sidewalk and step round each other
    float lane = .5f, lat, laneTo, planT, yieldK = 1, yieldTo = 1, blockT; int flips; Vector3 crossO; float asideV; internal Vector3 cP, cV; static int made; internal readonly int cid = ++made; internal bool steady; internal float Along => s; internal float Way => dir; internal void TurnRound() => turnAsk = true; bool turnAsk; int endPlan; float headway = 1; void SetDir(float d) { if (d != dir) { dir = d; headway = 1; turnAsk = false; endPlan = 0; lat = -lat; latV = -latV; laneTo = -laneTo; sideT = -sideT; planT = 0; } }
    internal bool OnFoot => st != State.Held && st != State.Dead && st != State.Knocked && st != State.GetUp && st != State.Ride;
    int path = -1; float s, dir = 1, speed = 1.3f, timer, knockT, crossT, crossLen, deadT; internal float stagger; Vector3 crossA, crossB; int crossTo; float crossS, crossDir; bool frozen, pooled;
    // how people move: they speed up and slow down, turn at a human pace, keep a phone, a bag or a cup in their hand, and walk side by side
    float go, latV, habitT, loudT, startleAt, bumpT, sideT; Vector3 tan0, loudAt, stepVel, stepD = Vector3.forward; int stepF; enum Habit { None, Text, Bag, Cup } Habit habit; bool texting, social, leads; Ped buddy; static Ped lastMade; static int lastFrame; public Ped Buddy => buddy; public float WalkSpeed => go;
    public float DeadFor => st == State.Dead ? deadT : 0;
    public bool InRoad => st == State.Cross || ((st == State.Cop || st == State.Knocked || st == State.Dead || st == State.Lead) && World.OnRoad(transform.position.x, transform.position.z));
    public Vector3 Center => rag ? rag.Center : transform.position + Vector3.up;

    public static Ped Spawn(int path, float s, bool female, Outfit o)
    {
        int look = Random.Range(int.MinValue, int.MaxValue); var h = Make(female, o, World.walks[path].Eval(s, out _), 0, look);
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.lookSeed = look; pd.lookStyle = o.style; pd.Setup(); float d = Random.value < .5f ? 1 : -1; pd.speed = h.Likes * Random.Range(.96f, 1.06f); pd.Habits();
        // two who arrive in the same moment sometimes belong together
        if (lastMade && lastFrame == Time.frameCount && lastMade.social && !lastMade.buddy && lastMade.st == State.Walk && (lastMade.transform.position - h.transform.position).sqrMagnitude > 15 * 15 && Random.value < .4f) { path = lastMade.path; s = Mathf.Clamp(lastMade.s, 0, World.walks[path].len); d = lastMade.dir; pd.social = true; pd.Pair(lastMade); }
        pd.SetPath(path, s, d); lastMade = pd; lastFrame = Time.frameCount; return pd;
    }
    public static Ped SpawnCop(Vector3 pos, Unit u = Unit.Patrol)
    {
        var h = HumanBody.Create(false, u == Unit.Soldier ? Outfit.Soldier() : u == Unit.Swat ? Outfit.Swat() : Outfit.Cop(), pos, 0);
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.Setup(); pd.cop = true; pd.unit = u; pd.st = State.Cop;
        pd.hp = u == Unit.Soldier ? 170 : u == Unit.Swat ? 150 : 100; pd.gun = u == Unit.Soldier ? Gun.Rifle : u == Unit.Swat ? (Random.value < .3f ? Gun.Shotgun : Gun.Smg) : Random.value < .12f ? Gun.Shotgun : Gun.Pistol;
        pd.armed = Armed.On(h); pd.armed.Equip(pd.gun); pd.react = Random.Range(.5f, 1.1f); return pd;
    }
    // a visitor: same body code as everybody else, its own mind (AlienUpdate)
    public static Ped SpawnAlien(Vector3 pos)
    {
        var h = HumanBody.CreateAlien(pos, Random.Range(0, 360f)); var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.Setup(); pd.cop = true; pd.unit = Unit.Alien; pd.st = State.Cop; pd.hp = 165; pd.gun = Gun.Plasma; pd.armed = Armed.On(h); pd.armed.Equip(Gun.Plasma); pd.react = Random.Range(.25f, .6f); pd.lastGap = 1e9f; return pd;
    }
    public bool Alien => unit == Unit.Alien; float stuckT, lostT, clawT, blinkCd, lastGap, gapT;
    public static Ped SpawnThrown(Vector3 pos, Vector3 vel, int uniform = 0)
    {
        int look = Random.Range(int.MinValue, int.MaxValue); var h = Make(uniform == 0 && Random.value < .4f, uniform == 3 ? Outfit.Soldier() : uniform == 2 ? Outfit.Swat() : uniform == 1 ? Outfit.Cop() : Outfit.Random(), pos, Random.Range(0, 360f), look);
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.lookSeed = look; pd.uniform = uniform; pd.Setup(); pd.speed = h.Likes;
        pd.Knock(vel, Random.insideUnitSphere * 3); if (uniform == 0) Npcs.Jacked(pd); return pd;
    }
    void Setup()
    {
        Game.SetLayer(gameObject, Game.LPed);
        col = gameObject.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, .9f, 0); col.height = 1.95f; col.radius = .42f; col.isTrigger = true;      // trigger only: exact limbs are tested by HumanBody.HitTest
        rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.mass = 75; rb.interpolation = RigidbodyInterpolation.None;      // moved by hand every frame: smoothing in between would only blur the feet
        all.Add(this); lane = Random.Range(.15f, .95f) * (Random.value < .85f ? 1 : -1);
    }
    void OnDestroy() { all.Remove(this); FreeLook(); Part(); }

    // keep: goes on from where they stand instead of jumping onto the middle of the sidewalk
    public void SetPath(int p, float pos, float d, bool keep = false)
    {
        path = p; s = pos; dir = d; lat = latV = 0; laneTo = lane; planT = 0; yieldK = yieldTo = 1; crossO = Vector3.zero; turnAsk = false; endPlan = 0; headway = 1; st = State.Walk;
        var q = World.walks[path].Eval(s, out var tan); q.y = World.CURB; if (keep) { var at = transform.position; var w = World.walks[path]; s = Mathf.Clamp(s + Vector3.Dot(at - q, tan), 0, w.len); q = w.Eval(s, out tan); q.y = World.CURB; var sd = new Vector3(tan.z, 0, -tan.x) * d; lat = Mathf.Clamp(Vector3.Dot(at - q, sd), -1.5f, 1.5f); q += sd * lat; tan0 = tan * dir; crossO = at - q; crossO.y = 0; if (crossO.sqrMagnitude > 4) crossO = Vector3.zero; transform.position = q + crossO; return; } transform.position = q;
        transform.rotation = Quaternion.LookRotation(tan * dir); tan0 = tan * dir; body.Moved();
    }
    public void Restyle(MotionStyle to) { body.SetStyle(to); speed = body.Likes; }
    public bool Boards => Boarding.Active(body); internal void Wait() { pace = 0; go = 0; }
    void Habits() { if (cop || uniform != 0) return; float r = Random.value; habit = r < .14f ? Habit.Text : r < .25f ? Habit.Bag : r < .36f ? Habit.Cup : Habit.None; if (habit == Habit.Cup && body && Random.value < .45f) BodyPose.On(body).bottle = true; social = Random.value < .45f; habitT = Random.Range(0f, 9f); texting = Random.value < .6f; }
    void Pair(Ped o) { if (buddy || o.buddy || o == this) return; buddy = o; o.buddy = this; leads = false; o.leads = true; sideT = o.lane > 0 ? -1 : 1; }
    void Part() { var o = buddy; buddy = null; if (o && o.buddy == this) o.buddy = null; }
    // the phone, the bag or the cup they carry; put away for anything that matters
    void Carry(float dt)
    {
        if (habit == Habit.None || mind != null) return; bool calm = st == State.Walk || st == State.Idle || st == State.Cross && timer <= 0; habitT -= dt; if (habitT <= 0) { habitT = texting ? Random.Range(7f, 18f) : Random.Range(8f, 22f); texting = !texting; }
        var want = body.Lod > 2 ? BodyPose.P.None : habit == Habit.Bag ? (calm || st == State.Panic ? BodyPose.P.Bag : BodyPose.P.None) : !calm || loudT > 0 ? BodyPose.P.None : habit == Habit.Cup ? BodyPose.P.Cup : texting ? BodyPose.P.Text : BodyPose.P.None; var bp = BodyPose.On(body); if (bp.Now != want && (bp.Now == BodyPose.P.None || bp.Now == BodyPose.P.Text || bp.Now == BodyPose.P.Bag || bp.Now == BodyPose.P.Cup)) bp.Set(want);
    }
    // a bang somewhere: everybody in earshot starts and looks there
    static float loudNext; static Vector3 loudLast; public static void Loud(Vector3 at, float r) { if (Time.time < loudNext && (at - loudLast).sqrMagnitude < 36) return; loudNext = Time.time + .22f; loudLast = at; foreach (var p in all) { if (!p || p.Dead) continue; float d = Vector3.Distance(p.transform.position, at); if (d < r) p.Heard(at, Mathf.Clamp(1.15f - d / r, .15f, 1)); } }
    void Heard(Vector3 at, float k) { if (cop) k *= .25f; loudAt = at + Vector3.up; loudT = Mathf.Max(loudT, Random.Range(1f, 2.6f)); if (Down || st == State.Ride || Time.time < startleAt) return; startleAt = Time.time + Random.Range(.8f, 1.6f); body.Startle(k); }
    // turns at a human pace, easing out
    void Face(Vector3 d, float dt)
    {
        d.y = 0; if (d.sqrMagnitude < 1e-4f) return; var to = Quaternion.LookRotation(d); float a = Quaternion.Angle(transform.rotation, to);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, to, Mathf.Clamp(a * 8, 25, 430) * dt);
    }
    // The body faces the target, the legs go where they go (strafing, backing away). Standing still the trunk turns first and the feet
    // follow with real steps once it has turned far enough.
    public static void LegAim(Transform t, HumanBody b, Vector3 move, Vector3 aim, float speed, float dt)
    {
        aim.y = 0; move.y = 0; if (aim.sqrMagnitude < 1e-4f) aim = t.forward; var to = Quaternion.LookRotation(aim); float so = Vector3.SignedAngle(t.forward, aim, Vector3.up), off = Mathf.Abs(so); bool go = speed > .25f && move.sqrMagnitude > 1e-4f;
        // a rifle is held with the left shoulder forward: less room to the right
        if (go || so > 26 || so < -46) b.turning = true; else if (off < 5) b.turning = false; if (b.turning) t.rotation = Quaternion.RotateTowards(t.rotation, to, Mathf.Clamp(off * (go ? 11 : 7), 20, go ? 620 : 380) * dt);
        if (!go) { b.Locomote(0); return; } var l = Quaternion.Inverse(t.rotation) * move.normalized; b.Locomote(new Vector2(l.x, l.z) * speed);
    }

    void Update()
    {
        float dt = Time.deltaTime; if (Boarding.Count > 0 && st != State.Ride && st != State.Lead && st != State.Dead && st != State.Knocked && Boards) { pace = go = 0; stepVel = Vector3.zero; return; }
        switch (st)
        {
            case State.Dead: deadT += dt; if (!frozen && rag && (rag.Settled || deadT > 14)) { frozen = true; rag.Freeze(); if (!pooled) { pooled = true; Fx.Green = Alien; Fx.BloodPool(rag.Center, Random.Range(1.1f, 1.7f)); Fx.Green = false; } } return;
            case State.Knocked: knockT -= dt; if (knockT <= 0 && rag && (rag.Settled || rag.Age > 7)) { st = State.GetUp; rag.GetUp(OnFeet); } return;
            case State.GetUp: case State.Held: return;
            case State.Cop: if (unit == Unit.Alien) AlienUpdate(dt); else CopUpdate(dt); Coast(dt); return;
            case State.Lead: case State.Ride: if (mind != null) mind.Tick(dt); else if (st == State.Lead) Resume(); return;
            case State.Cower: go = 0; timer -= dt; body.Play("Cower", .35f); if (timer <= 0) { st = State.Panic; timer = 4; } return;
            case State.Idle: timer -= dt; if (timer <= 0) st = State.Walk; if (go > .05f && path >= 0) break; go = 0; Carry(dt); Shy(dt); return;
            case State.Cross:
                Crowd.Refresh(); var shove = Crowd.Push(this, cid, buddy ? buddy.cid : 0, transform.position); float space = Room(crossB - crossA, out float aside); var over = (crossB - crossA).normalized; asideV = Mathf.MoveTowards(asideV, aside, dt * 3); crossO = Vector3.ClampMagnitude(crossO + (shove + new Vector3(over.z, 0, -over.x) * asideV) * dt, 1.3f); Pace((timer > 0 ? 4.6f : Mathf.Max(speed, 1.25f)) * space, dt); Carry(dt); crossT += dt * go * Ahead(crossB - crossA); if (timer > 0) timer -= dt; float f = Mathf.Clamp01(crossT / crossLen);
                transform.position = Vector3.Lerp(crossA, crossB, f) + crossO;
                Face(over * Mathf.Max(.6f, go) + new Vector3(over.z, 0, -over.x) * asideV, dt); body.Locomote(go);
                if (f >= 1) SetPath(crossTo, crossS, crossDir, true);
                return;
        }
        if (path < 0) return;
        var w = World.walks[path];
        bool pair = buddy && buddy.path == path && buddy.dir == dir && buddy.mind == null && mind == null && (buddy.st == State.Walk || buddy.st == State.Idle || buddy.st == State.Cross) && st != State.Panic; if (buddy && !pair && (buddy.st == State.Panic || st == State.Panic || buddy.Down || buddy.Led || buddy.st == State.Cower)) Part();
        float spd = st == State.Panic ? 5.2f : st == State.Idle ? 0 : speed; if (pair && !leads && st == State.Walk) { float gap = (buddy.s - s) * dir - Mathf.Clamp01((.66f - Mathf.Abs(lat - buddy.lat)) * 4) * .9f; spd = Mathf.Clamp(buddy.go + gap * 1.1f, 0, speed * 1.5f); if (buddy.st == State.Idle && Mathf.Abs(gap) < .25f) spd = 0; } else if (pair && st == State.Walk) spd *= Mathf.Lerp(1, .4f, Mathf.Clamp01(((s - buddy.s) * dir - .75f) / 1.1f));      // the one in front waits a little
        // at the end of the block: over the crosswalk, or slow down, turn round and walk back
        float rest = dir > 0 ? w.len - s : s; if (rest > 2) endPlan = 0; else if (rest < 1.4f && endPlan == 0) { if (pair && !leads) { if (buddy.endPlan == 0) buddy.endPlan = EndPlan(w); endPlan = buddy.endPlan; } else endPlan = EndPlan(w); }
        bool turn = false; if (st == State.Walk && (turnAsk || endPlan == 2)) { spd = turnAsk ? 0 : Mathf.Min(spd, Mathf.Sqrt(4.4f * Mathf.Max(0, rest - .04f)) + .1f); turn = turnAsk ? go < .12f : rest < .1f; }
        if (st == State.Panic) { timer -= dt; if (timer <= 0) st = State.Walk; } Pace(spd * (st == State.Panic ? Mathf.Lerp(1, yieldK, .5f) : yieldK), dt); Carry(dt);
        float s1 = s; s += dir * go * Ahead(tan0) * dt;
        if (s <= 0 || s >= w.len || turn)
        {
            s = Mathf.Clamp(s, 0, w.len);
            if (!turn && st == State.Walk && endPlan == 1)
            {
                // cross the street at the crosswalk to the opposite sidewalk, then walk back the other way
                var o = World.walks[w.pair]; bool atEnd = s >= w.len - .01f;
                crossA = transform.position; crossS = atEnd ? o.len : 0; crossB = o.Eval(crossS, out _); crossB.y = World.CURB; crossTo = w.pair; crossDir = atEnd ? -1 : 1;
                crossLen = Mathf.Max(.5f, Vector3.Distance(crossA, crossB)); crossT = 0; timer = 0; crossO = Vector3.zero; asideV = 0; st = State.Cross; if (pair) { var m = buddy; m.crossO = Vector3.zero; m.asideV = 0; m.crossA = m.transform.position; m.crossS = crossS; m.crossB = crossB + (m.transform.position - transform.position); m.crossB.y = crossB.y; m.crossTo = crossTo; m.crossDir = crossDir; m.crossLen = Mathf.Max(.5f, Vector3.Distance(m.crossA, m.crossB)); m.crossT = 0; m.timer = 0; m.st = State.Cross; } return;
            }
            SetDir(-dir); if (pair) buddy.SetDir(dir); if (!steady && Random.value < .3f) { st = State.Idle; timer = Random.Range(1.5f, 4f); }
        }
        var q = w.Eval(s, out var tan); q.y = World.CURB; var side = new Vector3(tan.z, 0, -tan.x) * dir; Crowd.Refresh(); int mate = pair ? buddy.cid : 0;
        // which way round the others and what stands about, and whether to wait; somebody who is stuck tries the other side, then goes back
        planT -= dt; if (planT <= 0)
        {
            int far = body.Lod; planT = far > 2 ? Random.Range(.4f, .7f) : Random.Range(.16f, .24f); float pref = pair ? leads ? Mathf.Clamp(lane, -.42f, .42f) : buddy.lat + sideT * .76f : lane; if (pair && !leads && Mathf.Abs(pref) > 1.42f) sideT = -sideT;
            var wk = new Crowd.Walker { id = cid, mate = mate, p = transform.position, f = tan * dir, sd = side, lat = lat, lane = laneTo, pref = pref, v = go, v0 = Mathf.Max(.5f, spd), wide = 1.42f, look = far < 3, me = this }; Crowd.Plan(ref wk, out laneTo, out yieldTo);
            // two who like company and go the same way walk on together
            if (social && !buddy && !steady && st == State.Walk && mind == null) { var me = transform.position; int n = Crowd.Near(me, 2.4f); for (int i = 0; i < n && !buddy; i++) { var o = Crowd.all[Crowd.near[i]].ped; if (o && o != this && o.social && !o.buddy && o.st == State.Walk && o.path == path && o.dir == dir && o.mind == null && Random.value < .1f) o.Pair(this); } }
        }
        yieldK = Mathf.MoveTowards(yieldK, yieldTo, dt * (yieldTo < yieldK ? 3.5f : 1.6f)); if (go > speed * .7f) flips = 0; blockT = st == State.Walk && spd > .4f && headway < .3f * spd ? blockT + dt : Mathf.Max(0, blockT - dt * 2);
        if (blockT > 1.2f) { blockT = .3f; if (!pair) lane = -lane; laneTo = Mathf.Clamp(-Mathf.Sign(lat) * 1.2f, -1.42f, 1.42f); planT = .8f; yieldTo = .5f; if (++flips >= 3) { flips = 0; SetDir(-dir); if (pair) buddy.SetDir(dir); return; } }
        var push = Crowd.Push(this, cid, mate, transform.position); lat = Crowd.Slide(lat, laneTo, ref latV, st == State.Panic ? 1.7f : .35f + .6f * go, dt); if (push.sqrMagnitude > 1e-4f) { float along = Vector3.Dot(push, tan) * dt; s = Mathf.Clamp(s + along, 0, w.len); q += tan * along; lat += Vector3.Dot(push, side) * dt; } lat = Mathf.Clamp(lat, -1.5f, 1.5f); if (dt > 1e-4f) headway = Mathf.Lerp(headway, (s - s1) * dir / dt, 1 - Mathf.Exp(-4 * dt)); if (crossO != Vector3.zero) crossO = Vector3.MoveTowards(crossO, Vector3.zero, dt * 1.1f); transform.position = q + side * lat + crossO;
        tan0 = tan * dir; Face(tan0 + side * (latV / Mathf.Max(.6f, go)), dt); body.Locomote(Mathf.Max(go * Ahead(tan0), push.magnitude)); Bumped(dt); if (pair && Random.value < dt * .16f) body.Talk(Random.Range(1.8f, 5f), Random.value < .3f ? 1 : 0);
        if (st == State.Walk && !steady && Random.value < dt * .012f) { st = State.Idle; timer = Random.Range(2f, 6f); }
    }

    int EndPlan(WalkPath w) => w.pair >= 0 && Random.value < .6f && !steady ? 1 : 2;
    // somebody who stands gives way to whoever comes too close, with small steps
    void Shy(float dt, float room = Crowd.ROOM)
    {
        if (path < 0 && mind == null) { body.Locomote(0); return; } Crowd.Refresh(); var push = Crowd.Push(this, cid, buddy ? buddy.cid : 0, transform.position, room); if (push.sqrMagnitude < .01f || dt <= 0) { body.Locomote(0); return; } var d = push.normalized; if (Physics.Raycast(transform.position + Vector3.up * .9f, d, .42f, SOLID, QueryTriggerInteraction.Ignore)) { body.Locomote(0); return; }
        if (path >= 0 && st == State.Idle) { var w = World.walks[path]; w.Eval(s, out var tan); var side = new Vector3(tan.z, 0, -tan.x) * dir; s = Mathf.Clamp(s + Vector3.Dot(push, tan) * dt, 0, w.len); lat = Mathf.Clamp(lat + Vector3.Dot(push, side) * dt, -1.5f, 1.5f); laneTo = lat; latV = 0; var q = w.Eval(s, out tan); q.y = World.CURB; transform.position = q + new Vector3(tan.z, 0, -tan.x) * dir * lat + crossO; } else transform.position += push * dt;
        var l = Quaternion.Inverse(transform.rotation) * push; body.Locomote(new Vector2(l.x, l.z));
    }
    // crossing the road: slows down behind somebody who is in the way and steps aside for those who come the other way (side: metres a second to the right)
    float Room(Vector3 way, out float side)
    {
        side = 0; way.y = 0; if (way.sqrMagnitude < .01f) return 1; way.Normalize(); var right = new Vector3(way.z, 0, -way.x); float k = 1; var me = transform.position; int n = Crowd.Near(me, 3.2f); for (int i = 0; i < n; i++)
        {
            ref var o = ref Crowd.all[Crowd.near[i]]; if (o.id == cid || buddy && o.id == buddy.cid) continue; var r = o.p - me; float a = Vector3.Dot(r, way), b = Vector3.Dot(r, right), va = Vector3.Dot(o.v, way); if (a < .1f || Mathf.Abs(b) > .9f || go - va < .15f && a > 1.1f) continue;
            side += (Mathf.Abs(b) < .25f || b < 0 ? 1 : -1) * (1 - Mathf.Abs(b) / .95f) * (1 - a / 3.6f) * 1.5f; if (Mathf.Abs(b) < .6f && a < 1.9f && (va > -.2f || cid < o.id)) k = Mathf.Min(k, Mathf.Clamp01((a - .75f + Mathf.Max(0, va)) / .9f));
        }
        side = Mathf.Clamp(side, -.85f, .85f); return Mathf.Max(k, .12f);
    }
    // speeds up and slows down like somebody with weight; slows down to turn round
    void Pace(float want, float dt) { go = Mathf.MoveTowards(go, want, dt * (want > go ? want > 3 ? 6.5f : 2.6f : go > 3 ? 7f : 3.4f)); }
    float Ahead(Vector3 d) { if (d.sqrMagnitude < 1e-4f) return 1; d.y = 0; return Mathf.Clamp01((Vector3.Dot(transform.forward, d.normalized) + .45f) / 1.2f); }
    // somebody runs into them: a shove, and a look
    void Bumped(float dt)
    {
        var pl = Game.I ? Game.I.player : null; if (!pl || pl.InCar || bumpT > 0 || pl.Speed < 1.6f) return; var r = transform.position - pl.transform.position; if (r.x * r.x + r.z * r.z > .62f * .62f || Mathf.Abs(r.y) > 1) return; bumpT = 1.2f; body.Hit(r, Mathf.Clamp(pl.Speed * .16f, .3f, .9f), .75f); loudAt = pl.transform.position + Vector3.up * 1.6f; loudT = 1.6f; go *= .3f;
    }
    // people notice you: the head turns to the player as they pass, to whoever they talk to, and to anything loud
    void LateUpdate()
    {
        if (loudT > 0) loudT -= Time.deltaTime; if (bumpT > 0) bumpT -= Time.deltaTime; bool lead = mind != null && (st == State.Lead || st == State.Ride); if (cop) { if (st != State.Cop || armed && armed.Steady) body.LookAt(null); return; } if (!lead && st != State.Walk && st != State.Idle && st != State.Cross && st != State.Panic) { body.LookAt(null); return; } var G = Game.I; if (!G || !G.started || !G.player) return;
        bool chat = !lead && chatMate && Time.time < chatEnd, loud = loudT > 0, pal = !lead && !chat && !loud && buddy && (body.Speaking || buddy.body.Speaking); var at = loud && !(lead && mind.looking) ? loudAt : lead && mind.lookAt.HasValue ? mind.lookAt.Value : chat ? chatMate.transform.position + Vector3.up * 1.6f : pal ? buddy.transform.position + Vector3.up * 1.58f : G.player.InCar ? G.player.car.transform.position + Vector3.up : G.PlayerPos + Vector3.up * (G.player.crouching ? 1.1f : 1.6f);
        var to = at - (transform.position + Vector3.up * (st == State.Ride ? 1.1f : 1.6f)); float d = to.magnitude, ang = Vector3.Angle(transform.forward, new Vector3(to.x, 0, to.z));
        bool want = loud && !(lead && mind.looking) ? ang < 120 && Mathf.Repeat(Time.time + lookSeed % 5, 3) < 2.1f : chat ? d > .35f && ang < 115 : pal ? ang < 120 : lead ? mind.looking && d > .35f && ang < 105 : st != State.Panic && d < Npcs.StareRange && d > .6f && ang < 80 && !texting;
        if (want && armed && armed.Steady) want = false; body.LookAt(want ? at : (Vector3?)null, loud ? .85f : pal ? .75f : 1); body.mood = lead && (mind.job == Job.Confront || mind.job == Job.Fight) ? 2 : body.mood == 2 ? 0 : body.mood;
    }
    void CowerFor(float t) { timer = t; }
    public void Panic(Vector3 from, bool shots = false)
    {
        Heard(from, shots ? .9f : .6f);         if (mind != null && (st == State.Lead || st == State.Ride)) { mind.Alarm(from, shots); return; }
        if (st == State.Cross) { timer = 4; return; }
        if (st == State.Held || st == State.Knocked || st == State.Cop || st == State.Dead || st == State.GetUp || st == State.Cower || path < 0) return;
        if (shots && (transform.position - from).sqrMagnitude < 15 * 15 && Random.value < .22f) { st = State.Cower; timer = Random.Range(5f, 10f); return; }
        st = State.Panic; timer = Random.Range(5f, 9f);
        World.walks[path].Eval(s, out var tan); SetDir(Vector3.Dot(tan, transform.position - from) >= 0 ? 1 : -1);
    }

    // ------------------------------------------------------------------ getting hurt
    void OnTriggerEnter(Collider other)
    {
        if (st == State.Knocked || st == State.Dead || st == State.GetUp || st == State.Ride || !other.attachedRigidbody) return;
        var car = other.attachedRigidbody.GetComponent<Car>(); if (car && mind != null && mind.Boarding(car)) return;
        if (car && car.rb.linearVelocity.magnitude > 3.5f) Hit(car);
    }
    public void Hit(Car car)
    {
        if (st == State.Knocked || st == State.Dead || st == State.Ride || Frozen.Struck(this, car)) return;
        bool wasCop = st == State.Cop; Vector3 v = car.rb.linearVelocity; float sp = v.magnitude; hp -= Mathf.Max(0, sp - 3) * 6.5f; Harmed(Mathf.Max(8, (sp - 3) * 6.5f), car.playerDriven, null);
        var vel = v * .85f + Vector3.up * (1.6f + sp * .20f); var spin = Vector3.Cross(Vector3.up, v.normalized) * (2 + sp * .4f) + Random.insideUnitSphere * 2;
        Fx.Green = Alien; if (sp > 7) { Fx.Blood(transform.position + Vector3.up * 1.1f, v.normalized, Mathf.Clamp(sp / 14f, .5f, 1.6f), body.Bone("chest")); Sfx.At(Sfx.Flesh, transform.position, 1, .7f, 60); } Fx.Green = false;
        gDmg = gBlast = 0; if (hp <= 0) { Die(vel, spin, transform.position + Vector3.up, Vector3.zero, car.playerDriven); if (Dead) Gore.Struck(this, v); } else Knock(vel, spin);
        if (Game.I) Game.I.OnPedHit(this, car, wasCop);
    }
    // taken as a shield (HumanShield)
    bool Reacting => mind != null && Civilian && !foe && !(who != null && (who.Close || who.story || who.enemy)) && st == State.Lead && (mind.job == Job.Call || mind.job == Job.Film || mind.job == Job.Flee || mind.job == Job.Leave);      // passers-by who phone, film, run
    public bool CanSeize => (mind == null || Reacting) && !Essential && !Alien && unit <= Unit.Patrol && !Boards && !Frozen.Of(this) && (mind != null || st == State.Walk || st == State.Idle || st == State.Cross || st == State.Panic || st == State.Cower || st == State.Cop);
    public void Seize() { if (mind != null) Resume(); Part(); go = 0; stepVel = Vector3.zero; st = State.Held; body.crouch = false; if (armed) { armed.aiming = false; armed.Show(false); } body.Play("Idle", .2f); Places.Scream(this, true); }
    public void Loose(Vector3 v) { if (st != State.Held) return; if (armed) armed.Show(true); Knock(v, Vector3.zero); }
    public void Knock(Vector3 vel, Vector3 spin)
    {
        if (st == State.Dead) return; if (st == State.Ride) Unseat(true); Part(); go = 0; stepVel = Vector3.zero; st = State.Knocked; knockT = 2.2f; if (armed) armed.aiming = false; body.crouch = false;
        rag = Ragdoll.Go(body, vel, spin); rag.Impulse(transform.position + Vector3.up * 1.2f, vel * 2); Sfx.At(Sfx.Fall, transform.position, Mathf.Clamp(.35f + vel.magnitude * .05f, .4f, 1), Random.Range(.9f, 1.1f), 40, .5f); if (Random.value < .6f) Places.Scream(this, true);
    }
    public void Shot(float dmg, Vector3 at, Vector3 d, Transform bone, bool byPlayer, bool head)
    {
        if (st == State.Dead) return; if (st == State.Held) dmg *= .6f; if (wild && !byPlayer) dmg *= .4f; bool torso = bone && (bone.name == "chest" || bone.name == "hips");
        if (torso && unit >= Unit.Swat) dmg *= .5f; if (head && unit >= Unit.Swat) dmg *= .6f;
        gDmg = dmg; gBone = bone; gHead = head; gDir = d; gBlast = 0; hp -= dmg; Harmed(dmg, byPlayer, byPlayer ? null : firing); if (hp > 0 && Random.value < .7f) Places.Scream(this, true); body.Hit(d, Mathf.Clamp(dmg / 22f, .5f, 1.7f), head ? 1 : bone && (bone.name == "hips" || bone.name.StartsWith("thigh") || bone.name.StartsWith("shin")) ? .1f : .7f); var imp = d * Mathf.Min(140, dmg * 1.9f);
        if (hp <= 0) Die(st == State.Panic || st == State.Cop ? transform.forward * 1.5f : Vector3.zero, Vector3.zero, at, imp, byPlayer);
        else if (st != State.Knocked && st != State.GetUp && st != State.Held)
        {
            if (dmg > 45 && Random.value < .5f) { Knock(d * 2.2f, Vector3.zero); rag.Impulse(at, imp); }
            else if (cop || st == State.Lead) stagger = .32f; else if (st != State.Ride) { if (st != State.Cross) { st = State.Panic; timer = 8; if (path >= 0) { World.walks[path].Eval(s, out var tan); SetDir(Vector3.Dot(tan, d) >= 0 ? 1 : -1); } } speed = Mathf.Min(speed, 1.2f); }
        }
        if (byPlayer && Game.I) Game.I.OnPedShot(this, hp <= 0);
    }
    public void Blast(float power, Vector3 from, Vector3 vel, bool byPlayer)
    {
        if (wild && !byPlayer) power *= .4f; gBlast = power; gFrom = from; hp -= power; Harmed(power, byPlayer, null); Fx.Green = Alien; Fx.Blood(transform.position + Vector3.up, vel.normalized, 1.2f, body.Bone("chest")); Fx.Green = false;
        if (hp <= 0) Die(vel, Random.insideUnitSphere * 8, transform.position + Vector3.up, Vector3.zero, byPlayer); else Knock(vel, Random.insideUnitSphere * 5);
        if (byPlayer && Game.I) Game.I.OnPedShot(this, hp <= 0);
    }
    public void Punched(float dmg, Vector3 d, bool byPlayer)
    {
        if (st == State.Dead || st == State.Ride || st == State.Held) return; hp -= dmg; body.Hit(d, 1.15f, Random.Range(.6f, 1f)); Harmed(dmg, byPlayer, byPlayer ? null : firing); Sfx.At(Sfx.Punch, transform.position, .9f, Random.Range(.9f, 1.1f), 30);
        if (hp <= 0 || Random.value < (st == State.Lead ? .16f : .3f)) { Knock(d * 3.4f + Vector3.up, Vector3.zero); if (hp <= 0) hp = 8; } else if (st == State.Lead) stagger = .28f; else Panic(transform.position - d);
        if (byPlayer && Game.I) Game.I.OnPedShot(this, false);
    }
    // hurt without a wound: fire, cold, energy
    public void Sear(float dmg, bool byPlayer, Vector3 vel) { if (st == State.Dead) return; gDmg = gBlast = 0; hp -= dmg; Harmed(Mathf.Min(dmg, 200), byPlayer, null); if (hp <= 0) Die(vel, Vector3.zero, transform.position + Vector3.up, Vector3.zero, byPlayer); if (byPlayer && Game.I) Game.I.OnPedShot(this, hp <= 0); }
    public void KillNow() => Die(Vector3.zero, Vector3.zero, transform.position, Vector3.zero, false);
    float gDmg, gBlast; Transform gBone; bool gHead; Vector3 gDir, gFrom;
    void Die(Vector3 vel, Vector3 spin, Vector3 at, Vector3 impulse, bool byPlayer)
    {
        if (st == State.Dead) return; if (Essential) { hp = 15; Knock(vel + Vector3.up * .5f, spin); return; } if (st == State.Ride) Unseat(true); Part();      // people the story needs are only knocked out
        bool wasRag = st == State.Knocked; st = State.Dead; deadT = 0; hp = 0; if (armed) { if ((cop || foe) && gun != Gun.Fists && (!Alien || Random.value < .55f)) Game.I.DropWeapon(gun, transform.position + transform.right * .5f); Destroy(armed); armed = null; }
        if (!wasRag) Sfx.At(Sfx.Fall, transform.position, .6f, Random.Range(.9f, 1.1f), 35, .55f); if (!Alien && Random.value < .5f) Sfx.At(body.female ? Sfx.ScreamW : Sfx.Grunt, transform.position + Vector3.up * 1.5f, .7f, Random.Range(.95f, 1.1f), 60);
        rag = Ragdoll.Go(body, vel, spin); if (impulse.sqrMagnitude > 0) rag.Impulse(at, impulse); col.enabled = false; if (gBlast > 0) Gore.Blasted(this, gFrom, gBlast); else if (gDmg > 0) Gore.Killed(this, at, gDir, gDmg, gBone, gHead); Bus.Emit("ped.killed", this);
        if (Game.I) Game.I.OnPedKilled(this, byPlayer); mind = null; Npcs.OnDeath(this, byPlayer);
    }
    // the chase is over: holster and walk away along the sidewalk
    public void StandDown()
    {
        if (st == State.Dead) return; temp = true; cop = false; if (armed) { armed.aiming = false; armed.Equip(Gun.Fists); } hold = 0; home = null; if (st == State.Cop) OnFeet();
    }
    void OnFeet()
    {
        if (this == null) return; rag = null; timer = 0; hp = Mathf.Max(hp, 20); col.enabled = true; var pos = transform.position;
        if (cop) { st = State.Cop; return; }
        if (mind != null) { st = State.Lead; mind.Up(); return; }
        if (World.SnapToWalk(pos, 300, out int p, out float ss))
        {
            // walk back to the sidewalk instead of jumping there
            crossO = Vector3.zero; asideV = 0; crossA = pos; crossTo = p; crossS = ss; crossDir = Random.value < .5f ? 1 : -1; crossB = World.walks[p].Eval(ss, out _); crossB.y = World.CURB; crossLen = Mathf.Max(.5f, Vector3.Distance(crossA, crossB)); crossT = 0; timer = temp ? 0 : 5; st = State.Cross; path = p; s = ss;
        }
        else Destroy(gameObject);
    }

    // ------------------------------------------------------------------ officers and soldiers
    float react, losT, shotT, strafeT, strafeDir = 1, seeT; int burst; bool los;
    // one step towards somewhere: speeds up, bends and stops with some weight, slides along walls, follows the ground
    void Step(Vector3 d, float sp, float dt)
    {
        d.y = 0; if (d.sqrMagnitude < 1e-5f) { d = stepD; sp = 0; } d.Normalize(); if (Time.frameCount - stepF > 2) stepVel = Vector3.zero; stepF = Time.frameCount; stepVel = Vector3.MoveTowards(stepVel, d * sp, dt * (unit == Unit.Alien ? 22 : sp < .1f ? 12 : stepVel.magnitude > 3 ? 14 : 8)); float v = stepVel.magnitude; if (v < .02f) { stepVel = moveDir = Vector3.zero; return; } d = stepVel / v; var pos = transform.position; const int mask = Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp;
        for (int k = 0; k < 2; k++)
            if (Physics.SphereCast(pos + Vector3.up * .95f, .26f, d, out var h, .45f + v * dt, mask, QueryTriggerInteraction.Ignore))
            {
                var n = h.normal; n.y = 0; if (n.sqrMagnitude < .05f) break; n.Normalize(); var sl = Vector3.ProjectOnPlane(d, n); if (sl.magnitude < .25f) sl = Vector3.Cross(Vector3.up, n) * strafeDir; d = sl.normalized;
            }
        if (World.Lake(pos + d * (.6f + v * dt))) { moveDir = stepVel = Vector3.zero; return; }      // nobody wades in after you
        Crowd.Refresh(); var shy = Crowd.Push(this, cid, 0, pos); if (shy.sqrMagnitude > .01f && Physics.Raycast(pos + Vector3.up * .9f, shy.normalized, .42f, SOLID, QueryTriggerInteraction.Ignore)) shy = Vector3.zero;
        pos += (d * v + shy) * dt; stepVel = d * v; stepD = d;
        if (Physics.Raycast(pos + Vector3.up * 1.3f, Vector3.down, out var g, 5, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = Mathf.MoveTowards(pos.y, g.point.y, 4 * dt); else pos.y = Mathf.Max(0, pos.y - 6 * dt);
        transform.position = pos; moveDir = d;
    }
    // nobody stops dead from a run
    void Coast(float dt) { if (stepF == Time.frameCount) return; if (Time.frameCount - stepF > 2) stepVel = Vector3.zero; if (stepVel.sqrMagnitude > .01f) Step(stepVel, 0, dt); else if (st == State.Cop && unit != Unit.Alien) { Crowd.Refresh(); var push = Crowd.Push(this, cid, 0, transform.position); if (push.sqrMagnitude > .02f && !Physics.Raycast(transform.position + Vector3.up * .9f, push.normalized, .42f, SOLID, QueryTriggerInteraction.Ignore)) transform.position += push * dt; } }
    Vector3 moveDir;
    void CopUpdate(float dt)
    {
        var G = Game.I; if (!G || !G.player) return; if (Rival(G, dt)) return;
        Vector3 target = G.Pursuit, pos = transform.position, d = target - pos; d.y = 0; float dist = d.magnitude;
        bool lethal = G.Lethal || unit >= Unit.Swat; var chest = G.player.InCar ? G.player.car.transform.position + Vector3.up * (G.player.car.tracked ? 1.3f : .75f) : G.PlayerPos + Vector3.up * (G.player.IsDown ? .35f : 1.15f); float sight = Mathf.Lerp(95, 62, G.night);
        // the player has driven off: run back to the car
        if (home && !home.dead && home.ai && home.ai.parked && hold <= 0 && G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 6 && dist > 38)
        {
            var door = home.transform.position + (Vector3.Dot(pos - home.transform.position, home.transform.right) > 0 ? 1 : -1) * home.transform.right * (home.halfWidth + .5f); var hd = door - pos; hd.y = 0; armed.aiming = false;
            if (hd.magnitude < 1.3f) { G.Board(this); return; } if (hd.magnitude < 45) { Step(hd, 5.6f, dt); Face(moveDir, dt); body.Locomote(stepVel.magnitude); return; }
        }
        losT -= dt;
        if (losT <= 0)
        {
            losT = Random.Range(.15f, .3f); var eye = pos + Vector3.up * 1.55f; los = !Oddities.Hidden && Vector3.Distance(pos, chest) < sight && (!Physics.Linecast(eye, chest, out var h, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) || (G.player.InCar && h.collider.GetComponentInParent<Car>() == G.player.car));
            if (los) G.Seen();
        }
        armed.aimPoint = chest; seeT = los ? seeT + dt : Mathf.Max(0, seeT - dt * 2);
        if (G.wanted == 0) { armed.aiming = false; body.Locomote(0); return; }
        if (stagger > 0) { stagger -= dt; armed.aiming = lethal && stagger < .12f; body.Locomote(0); return; }
        if (hold > 0)
        {
            // road block: stay behind the car and shoot over it
            if (dist < 70) hold -= dt; armed.aiming = lethal && dist < 120; body.Locomote(0); Face(d, dt); if (lethal && los && dist < 80 && seeT > react * .5f) Shoot(G, chest, dist, dt); return;
        }
        float range = unit == Unit.Soldier ? 75 : unit == Unit.Swat ? 42 : 38, want = unit == Unit.Soldier ? 22 : unit == Unit.Swat ? 10 : 13;
        if (lethal && los && dist < range)
        {
            armed.aiming = true; strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.8f, 2.2f); strafeDir = Random.value < .5f ? -1 : 1; }
            Vector3 mv = Vector3.zero; float sp = 0;
            if (dist > want + 6) { mv = d.normalized; sp = unit == Unit.Patrol ? 2.6f : 3.0f; } else if (dist < 4.5f) { mv = -d.normalized; sp = 1.8f; } else if (strafeT > .9f) { mv = Vector3.Cross(Vector3.up, d.normalized) * strafeDir; sp = 1.5f; }
            Step(mv, sp, dt); LegAim(transform, body, stepVel, d, stepVel.magnitude, dt);
            if (seeT > react) Shoot(G, chest, dist, dt);
        }
        else
        {
            armed.aiming = lethal && los && dist < range + 15; float stop = lethal ? 2 : 1.1f;
            body.LookAt(los ? chest : (Vector3?)null); if (dist > stop) { float sp = dist > 60 ? 6.2f : 5.4f; Step(d, sp, dt); Face(moveDir, dt); body.Locomote(stepVel.magnitude); } else { body.Locomote(0); Face(d, dt); }
            if (!lethal && los && dist < 1.6f) G.CopContact(dt);
        }
    }
    // ------------------------------------------------------------------ the visitors: they always know where you are, run you down, and blink closer when they cannot get through
    void AlienUpdate(float dt)
    {
        var G = Game.I; if (!G || !G.player) return; Vector3 pos = transform.position, target = G.Pursuit, d = target - pos; d.y = 0; float dist = d.magnitude; var chest = G.player.InCar ? G.player.car.transform.position + Vector3.up * .8f : G.PlayerPos + Vector3.up * (G.player.IsDown ? .35f : 1.15f);
        losT -= dt; if (losT <= 0) { losT = Random.Range(.12f, .25f); var eye = pos + Vector3.up * 1.8f; los = !Oddities.Hidden && Vector3.Distance(pos, chest) < 85 && (!Physics.Linecast(eye, chest, out var h, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) || (G.player.InCar && h.collider.GetComponentInParent<Car>() == G.player.car)); if (los) G.Seen(); }
        armed.aimPoint = chest; seeT = los ? seeT + dt : Mathf.Max(0, seeT - dt * 2); lostT = los ? 0 : lostT + dt; blinkCd -= dt; clawT -= dt; if (stagger > 0) { stagger -= dt * 1.6f; body.Locomote(0); return; }
        if (G.busy || !Aliens.Active) { armed.aiming = false; body.Locomote(0); return; } if (Rival(G, dt)) return;
        // blocked, outrun or out of sight for too long: blink
        gapT -= dt; if (gapT <= 0) { gapT = .8f; stuckT = dist > lastGap - 1.2f && dist > 9 ? stuckT + .8f : 0; lastGap = dist; } if (blinkCd <= 0 && (lostT > 2.6f && dist > 8 || stuckT > 2.2f && !los || dist > 58)) { if (Blink(G, dist)) { blinkCd = Random.Range(2.2f, 4f); stuckT = lostT = 0; lastGap = 1e9f; return; } blinkCd = .4f; }
        if (los && dist < 2.0f && !G.player.InCar) { Face(d, dt * 2); body.Locomote(0); armed.aiming = false; if (clawT <= 0) { clawT = .95f; body.Act(Random.value < .4f ? "Cross" : Random.value < .5f ? "Jab" : "Hook"); Sfx.At(Sfx.Punch, chest, .9f, .8f, 30); G.HurtBullet(12, pos); G.player.Launch(Vector3.up * 2.4f); } return; }
        if (los && dist < 60)
        {
            armed.aiming = clawT < .3f; strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.6f, 1.6f); strafeDir = Random.value < .5f ? -1 : 1; } var fwd = d.normalized; var side = Vector3.Cross(Vector3.up, fwd) * strafeDir; Vector3 mv; float sp;
            if (dist > 20) { mv = (fwd + side * .35f).normalized; sp = 6.4f; } else if (dist > 9) { mv = (fwd * .5f + side).normalized; sp = 4.2f; } else { mv = (fwd + side * .4f).normalized; sp = 5.2f; } Step(mv, sp, dt); LegAim(transform, body, stepVel, d, stepVel.magnitude, dt); if (seeT > react) Shoot(G, chest, dist, dt);
        }
        else { armed.aiming = false; if (dist > 1.2f) { Step(d, 7.6f, dt); Face(moveDir, dt); body.Locomote(stepVel.magnitude); } else body.Locomote(0); }
    }
    bool Blink(Game G, float dist)
    {
        var pp = G.PlayerPos; var pv = G.player.InCar ? G.player.car.rb.linearVelocity : Vector3.zero; pv.y = 0; bool fast = pv.magnitude > 9; var c = pp + Vector3.ClampMagnitude(pv * 2.6f, 110); var eye = pp + Vector3.up * 1.3f; if (G.SinceSeen > 6) { c = G.Pursuit; fast = true; }
        for (int i = 0; i < 12; i++) { float a = Random.value * 6.283f, r = fast ? Random.Range(5f, 20f) : Random.Range(11f, 24f); var p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r; if (!Aliens.Ground(p, pp.y, out var g)) continue; if (!fast && i < 9 && Physics.Linecast(g + Vector3.up * 1.6f, eye, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; Fx.Blink(transform.position); transform.position = g; transform.rotation = Quaternion.LookRotation(new Vector3(pp.x - g.x, 0, pp.z - g.z + .01f)); Fx.Blink(g); return true; }
        return false;
    }
    void Shoot(Game G, Vector3 chest, float dist, float dt)
    {
        shotT -= dt; if (shotT > 0 || G.busy || G.player == null) return; var g = Combat.Def(gun); var m = armed.MuzzlePos; var to = chest - m; if (Vector3.Angle(transform.forward, new Vector3(to.x, 0, to.z)) > 100) return;
        float ps = G.player.InCar ? G.player.car.rb.linearVelocity.magnitude : G.player.Speed; float spread = (unit == Unit.Alien ? 2.4f : unit == Unit.Soldier ? 1.7f : unit == Unit.Swat ? 2.1f : 3.2f) + ps * .20f + (dist > 30 ? .6f : 0);
        var aim = chest + Vector3.up * Random.Range(-.25f, .25f); firing = this; Combat.Fire(g, m, (aim - m).normalized, g.pellets > 1 ? Mathf.Max(spread, 3.2f) : spread, g.pellets > 1 ? .16f : unit == Unit.Patrol ? .2f : unit == Unit.Swat ? .24f : unit == Unit.Alien ? .13f : .22f, this, null, false); firing = null; armed.Kick(g.kick);
        if (g.auto) { if (burst <= 0) burst = Random.Range(3, unit == Unit.Soldier ? 7 : 6); burst--; shotT = burst > 0 ? 60f / g.rpm : Random.Range(.6f, 1.5f); } else shotT = gun == Gun.Shotgun ? Random.Range(1.1f, 1.8f) : Random.Range(.38f, .95f);
    }
}
