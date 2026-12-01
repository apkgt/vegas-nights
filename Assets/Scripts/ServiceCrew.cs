using System.Collections.Generic;
using UnityEngine;

// Somebody at work in the street: a paramedic, a firefighter, an officer on a call, an angry cabbie. The Ped underneath still bleeds,
// falls over and dies like everybody else; while it is on its feet this decides where it goes and what it does.
[DefaultExecutionOrder(40)]
public class ServiceCrew : MonoBehaviour
{
    public Ped ped; public HumanBody body; public bool led; public int seat;                                             // led: something else moves the body (a stretcher)
    public bool Ok => ped && !ped.Dead; public bool Fit => Ok && ped.st != Ped.State.Knocked && ped.st != Ped.State.GetUp;
    public Vector3 Pos => transform.position; public bool There { get; private set; } public float Stuck { get; private set; } public bool Hurt => !Ok || ped.hp < hp0 - 2 || !Fit;
    // in the middle of getting in or out of a vehicle; sitting in one; sitting there for good
    public bool Busy => Boarding.Active(body); public bool Riding => ped && ped.st == Ped.State.Ride; public bool Seated => Riding && (!Busy || inT > 7); Car inCar; float inT; Collider col; bool off;
    public ServiceArms arms; float hp0 = 100, speed = 1.5f, stop = .8f, pace, steerT, steerA, sideW = 1, checkT, act; Vector3 lastP; Vector3? goal, look; string pose;
    const int SOLID = Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp; static readonly float[] FAN = { 0, 28, -28, 56, -56, 84, -84, 114, -114, 150, -150 };
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    // a new person in these clothes (their own, not one of the shared looks of the crowd)
    public static ServiceCrew Make(Vector3 pos, float yaw, Outfit o, bool female = false)
    {
        if (World.walks.Count == 0) return null; if (!World.SnapToWalk(pos, 400, out int w, out float s)) { w = 0; s = 0; } o.pooled = false; Ped p;
        if (o.cop) { p = Ped.SpawnCop(pos, Ped.Unit.Patrol); p.gun = Gun.Pistol; p.armed.Equip(Gun.Fists); } else p = Ped.Spawn(w, s, female, o); p.transform.SetPositionAndRotation(Floor(pos), Quaternion.Euler(0, yaw, 0)); return Take(p);
    }
    public static ServiceCrew Take(Ped p) { var c = p.gameObject.GetComponent<ServiceCrew>(); if (!c) c = p.gameObject.AddComponent<ServiceCrew>(); c.ped = p; c.body = p.body; c.hp0 = p.hp; p.st = Ped.State.Cross; p.enabled = false; c.lastP = p.transform.position; return c; }
    // the same body that sat at the wheel stands in the street; nothing is left in the car
    public static ServiceCrew FromDriver(Car car)
    {
        var h = car.driver; if (!h || car.driverDead) return null; car.driver = null; var pos = Services.DoorSpot(car, 0); var go = h.gameObject; go.transform.SetParent(null, true); go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, car.transform.eulerAngles.y - 90, 0)); h.SetShadows(true); Boarding.From(h, car, 0); if (!Boarding.Active(h)) h.Play("Idle", .1f); var p = go.AddComponent<Ped>(); p.body = h; go.SendMessage("Setup", SendMessageOptions.DontRequireReceiver);
        if (!Ped.all.Contains(p)) { float yaw = go.transform.eulerAngles.y; Destroy(go); return Make(pos, yaw, Outfit.Random()); } Sfx.At(Sfx.DoorOpen, car.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, car.transform.position, .8f, 1, 40, .6f); return Take(p);
    }
    public static Vector3 Floor(Vector3 p) { p.y = Physics.Raycast(p + Vector3.up * 1.6f, Vector3.down, out var h, 6, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : Mathf.Max(0, p.y); return p; }
    // off duty: from now on an ordinary passer-by (officers holster first)
    public void Release() { Unride(); if (arms) Destroy(arms); if (Ok) { ped.enabled = true; if (Fit) { ped.st = Ped.State.Cop; ped.StandDown(); } else { ped.temp = true; ped.cop = false; } } Destroy(this); }

    // back on the street at once
    public void Unride() { if (col && off) { off = false; col.enabled = true; } if (!Riding) return; if (inCar && inCar.driver == body) inCar.driver = null; inCar = null; ped.Unseat(true); ped.st = Ped.State.Cross; }
    // into a vehicle, by the door as in Services.DoorSpot; false: nobody is there to see it
    public bool GetIn(Car c, int door)
    {
        if (!Fit || Riding || Busy || !c || c.dead || door > 3 || !Boarding.Worth(c, Pos)) return false; if (door == 0) { if (c.driver) return false; c.driver = body; c.driverDead = false; } if (arms) arms.Set(ServiceArms.P.None); Halt(); inCar = c; inT = 0; ped.Sit(c, door < 2 ? door : 5 - door); return true;
    }
    // from now on simply a body in that seat
    public HumanBody Stay()
    {
        if (!Riding) return null; Boarding.Stop(body); var b = body; var p = ped; ped = null; if (p.armed) { p.armed.Show(false); p.armed.aiming = false; } if (arms) Destroy(arms); Ped.all.Remove(p); var rb = p.GetComponent<Rigidbody>(); var cc = p.GetComponent<CapsuleCollider>(); Destroy(p); if (cc) Destroy(cc); if (rb) Destroy(rb); inCar = null; Destroy(this); return b;
    }

    public void Go(Vector3 p, float sp, float near) { if (!goal.HasValue || (goal.Value - p).sqrMagnitude > .2f) { There = false; Stuck = 0; checkT = 0; } goal = p; speed = sp; stop = near; pose = null; look = null; }
    public void Halt(Vector3? at = null) { goal = null; pose = null; look = at; }
    public void Pose(string clip, Vector3 at) { goal = null; pose = clip; look = at; }
    public void Arms(ServiceArms.P p) { if (!arms) { if (p == ServiceArms.P.None) return; arms = ServiceArms.On(body); } arms.Set(p); }
    public bool Sees(Vector3 p, float max) => (p - Pos).sqrMagnitude < max * max && !Physics.Linecast(Pos + Vector3.up * 1.55f, p, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore);

    void Update()
    {
        if (inCar && !Riding) { if (inCar.driver == body) inCar.driver = null; inCar = null; }      // thrown out again
        if (!ped || ped.Dead) { if (ped) ped.enabled = true; if (arms) { Destroy(arms); arms = null; } return; } float dt = Time.deltaTime; if (Riding) { inT += dt; ped.enabled = false; if (arms) arms.Set(ServiceArms.P.None); return; }
        // the traffic that happens to pass does not count while the body is being moved through the door
        if (!col) col = GetComponent<CapsuleCollider>(); bool busy = Busy; if (col && busy && !off && col.enabled) { off = true; col.enabled = false; } else if (col && off && !busy) { off = false; col.enabled = true; }
        if (!Fit) { ped.enabled = true; if (arms) arms.Set(ServiceArms.P.None); pace = 0; return; }
        if (ped.enabled || ped.st != Ped.State.Cross) { ped.enabled = false; ped.st = Ped.State.Cross; }      // (back) on its feet
        if (led) return; if (busy) { pace = 0; lastP = Pos; checkT = 0; return; } if (act > 0) { act -= dt; return; }      // in the middle of a punch
        if (goal.HasValue)
        {
            var d = Flat(goal.Value - Pos); float m = d.magnitude; if (m <= stop) { There = true; Stand(dt); return; } if (There && m < stop + .35f) { Stand(dt); return; } There = false; Walk(d / Mathf.Max(.01f, m), m < 2 ? Mathf.Min(speed, 2.6f) : speed, dt);
            checkT += dt; if (checkT > 1.2f) { if (Flat(Pos - lastP).magnitude < .35f) { Stuck += checkT; sideW = -sideW; steerT = 0; } else Stuck = Mathf.Max(0, Stuck - checkT * .5f); checkT = 0; lastP = Pos; } return;
        }
        Stand(dt);
    }
    void Stand(float dt)
    {
        pace = 0; if (look.HasValue) Face(look.Value - Pos, dt * .8f); if (pose != null && body.Has(pose)) body.Play(pose, .25f); else body.Locomote(0); var p = transform.position; if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var g, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) { p.y = Mathf.MoveTowards(p.y, g.point.y, 3 * dt); transform.position = p; }
    }
    public void Face(Vector3 d, float dt) { d.y = 0; if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Mathf.Min(1, dt * 9)); }
    // steers round walls, vehicles and furniture, slides along what it touches, follows the ground, stays out of the water
    void Walk(Vector3 want, float sp, float dt)
    {
        var pos = transform.position; pace = Mathf.MoveTowards(pace, sp, dt * (sp > pace ? 7 : 12)); steerT -= dt; if (steerT <= 0) { steerT = Random.Range(.09f, .14f); steerA = Steer(pos, want, pace); }
        var d = Quaternion.AngleAxis(steerA, Vector3.up) * want; float step = pace * dt;
        for (int k = 0; k < 2; k++) if (Physics.SphereCast(pos + Vector3.up * .85f, .27f, d, out var h, .1f + step, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f) { var n = h.normal; n.y = 0; if (n.sqrMagnitude < .05f) break; n.Normalize(); var sl = Vector3.ProjectOnPlane(d, n); if (sl.magnitude < .1f) { step = 0; break; } step *= Mathf.Clamp01(sl.magnitude + .2f); d = sl.normalized; }
        if (World.Lake(pos + d * .7f)) step = 0; var to = pos + d * step; if (Physics.Raycast(to + Vector3.up * 1.3f, Vector3.down, out var g, 5, Game.GroundMask, QueryTriggerInteraction.Ignore)) to.y = Mathf.MoveTowards(pos.y, g.point.y, 4 * dt); else to.y = Mathf.Max(0, pos.y - 6 * dt);
        transform.position = to; Face(step > 0 ? d : want, dt); body.Locomote(step > 0 ? pace : 0);
    }
    float Steer(Vector3 pos, Vector3 want, float sp)
    {
        float L = 1 + sp * .45f, best = -99, ba = 0; var o = pos + Vector3.up * .85f;
        foreach (float a0 in FAN) { float a = a0 * sideW, c = L; var d = Quaternion.AngleAxis(a, Vector3.up) * want; if (Physics.SphereCast(o, .29f, d, out var h, L, SOLID, QueryTriggerInteraction.Ignore) && h.normal.y < .6f) c = h.distance; float sc = Mathf.Cos(a * Mathf.Deg2Rad) + c / L * 1.35f - (c < .25f ? 1.5f : 0) - (World.Lake(pos + d * Mathf.Min(c, 1.6f)) ? 4 : 0); if (sc > best + .001f) { best = sc; ba = a; } if (a0 == 0 && c >= L) break; }
        if (ba != 0) sideW = Mathf.Sign(ba); return ba;
    }

    // ------------------------------------------------------------------ an officer against somebody who attacks people (not the player: that is the wanted system's job)
    float fireT, losT, seen, swayT, sway = 1; bool los; int burst;
    public bool Fight(Ped q, float dt)
    {
        if (!q || q.Dead || !Fit || Busy || Riding) { if (ped && ped.armed) ped.armed.aiming = false; return false; } bool gun = q.armed && q.armed.Held != Gun.Fists; var chest = q.Center + Vector3.up * (q.st == Ped.State.Knocked || q.st == Ped.State.GetUp ? 0 : .25f); var d = Flat(chest - Pos); float m = d.magnitude;
        if (q.st == Ped.State.Knocked || q.st == Ped.State.GetUp) { if (ped.armed) { ped.armed.aimPoint = chest; ped.armed.aiming = gun && m < 12; } if (m > 2.6f) Go(q.Center, 4.6f, 1.3f); else { goal = null; look = chest; } return m < 3.4f; }
        losT -= dt; if (losT <= 0) { losT = Random.Range(.15f, .3f); los = Sees(chest, 60); } seen = los ? seen + dt : Mathf.Max(0, seen - dt * 2);
        if (gun)
        {
            if (ped.armed.Held != Gun.Pistol) ped.armed.Equip(Gun.Pistol); ped.armed.aimPoint = chest; ped.armed.aiming = m < 42;
            if (!los || m > 17) { Go(q.transform.position, 4.6f, 12); return false; } goal = null; swayT -= dt; if (swayT <= 0) { swayT = Random.Range(.8f, 1.8f); sway = -sway; } Face(d, dt); fireT -= dt;
            if (seen > .6f && fireT <= 0 && ped.armed.AimW > .8f)
            {
                var mz = ped.armed.MuzzlePos; var to = chest + Vector3.up * Random.Range(-.2f, .2f) - mz; if (Blocked(mz, to)) { fireT = .25f; Go(Pos + Vector3.Cross(Vector3.up, d.normalized) * sway * 2.5f, 2.4f, .4f); return false; }
                var def = Combat.Def(Gun.Pistol); Combat.Fire(def, mz, to.normalized, 2.8f, .45f, ped, null, false); ped.armed.Kick(def.kick); fireT = Random.Range(.4f, .85f);
            }
            return false;
        }
        // unarmed: run them down
        if (ped.armed) ped.armed.aiming = false; if (m > 1.5f) { Go(q.transform.position, 6f, 1.2f); return false; }
        goal = null; Face(d, dt); fireT -= dt; if (fireT <= 0) { fireT = 1.1f; act = .5f; body.PlayOnce(Random.value < .5f ? "PunchR" : "PunchL", .08f); q.Punched(26, d.normalized, false); if (!q.Dead && q.st != Ped.State.Knocked) q.Knock(d.normalized * 2.6f, Vector3.zero); } return false;
    }
    // is the player, an officer or a passer-by in the line of fire?
    bool Blocked(Vector3 m, Vector3 to)
    {
        float L = to.magnitude; if (L < .5f) return false; var d = to / L; bool In(Vector3 c) { var r = c - m; float k = Vector3.Dot(r, d); return k > .4f && k < L + 6 && (r - d * k).magnitude < .65f; } var G = Game.I; if (In(G.PlayerPos + Vector3.up * (G.player.InCar ? .8f : 1.1f))) return true; foreach (var p in Ped.all) if (p && p != ped && !p.Dead && p.cop && In(p.transform.position + Vector3.up)) return true; return false;
    }
    // an angry driver: after the player with his fists
    public void Chase(float dt)
    {
        if (Busy || Riding) return; var G = Game.I; var pp = G.PlayerPos; var d = Flat(pp - Pos); float m = d.magnitude; if (G.player.InCar || m > 1.35f) { Go(pp, 5.5f, 1.05f); return; } if (act > 0) { Face(d, dt); fireT -= dt; return; } goal = null; look = pp; fireT -= dt;
        if (fireT <= 0 && !G.player.IsDown && !G.busy) { fireT = Random.Range(.9f, 1.4f); act = .5f; body.PlayOnce(Random.value < .5f ? "PunchR" : "PunchL", .08f); Sfx.At(Sfx.Punch, pp + Vector3.up, .9f, Random.Range(.9f, 1.1f), 30); G.Hurt(5); }
    }
    void OnDestroy() { if (arms) Destroy(arms); }
}

// What the hands do on top of whatever the legs do: hold a hose, carry a stretcher, hold up a phone and film.
[DefaultExecutionOrder(75)]
public class ServiceArms : MonoBehaviour
{
    public enum P { None, Hose, CarryFront, CarryBack, Film, Talk } P cur, want; float w; public Vector3 aim; HumanBody h; Transform upL, foL, haL, upR, foR, haR, chest, head; GameObject prop; P propFor; public Transform Prop => prop ? prop.transform : null;
    public static ServiceArms On(HumanBody b) { var a = b.GetComponent<ServiceArms>(); if (a) return a; a = b.gameObject.AddComponent<ServiceArms>(); a.h = b; a.upL = b.Bone("upperarm.L"); a.foL = b.Bone("forearm.L"); a.haL = b.Bone("hand.L"); a.upR = b.Bone("upperarm.R"); a.foR = b.Bone("forearm.R"); a.haR = b.Bone("hand.R"); a.chest = b.Bone("chest"); a.head = b.Bone("head"); return a; }
    public void Set(P p) { want = p; }
    // where the water leaves the nozzle
    public Vector3 Tip => prop && cur == P.Hose ? prop.transform.position + prop.transform.forward * .34f : transform.position + Vector3.up * 1.2f + transform.forward * .7f;
    static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        if (!a || !b || !c) return; float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .003f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize();
        float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var el = a.position + dir * x + pl * hh; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, el - a.position) * a.rotation, w); b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    // what is in the hands (built once, then copied)
    static GameObject hoseP, phoneP;
    static GameObject Proto(P p)
    {
        if (p == P.Hose)
        {
            if (hoseP) return hoseP; hoseP = new GameObject("nozzle"); var mb = new MB(); mb.Cyl(Vector3.zero, .042f, .03f, .34f, 10); mb.Build("pipe", Mats.Lit(new Color(.55f, .56f, .58f), .7f, 1), hoseP.transform).transform.localRotation = Quaternion.Euler(90, 0, 0); var m2 = new MB(); m2.Cyl(new Vector3(0, -.22f, 0), .038f, .038f, .22f, 10); m2.BoxC(new Vector3(0, .05f, -.07f), new Vector3(.03f, .035f, .12f)); m2.Build("grip", Mats.Lit(new Color(.55f, .06f, .05f), .35f), hoseP.transform).transform.localRotation = Quaternion.Euler(90, 0, 0); hoseP.SetActive(false); return hoseP;
        }
        if (phoneP) return phoneP; phoneP = new GameObject("phone"); var c = new MB(); c.BoxC(Vector3.zero, new Vector3(.15f, .074f, .009f)); c.Build("case", Mats.Lit(new Color(.03f, .03f, .035f), .5f), phoneP.transform, false); var s = new MB(); s.BoxC(new Vector3(0, 0, -.006f), new Vector3(.138f, .064f, .002f)); s.Build("screen", Mats.Emissive(new Color(.02f, .02f, .03f), new Color(.5f, .6f, .75f), .9f), phoneP.transform, false); phoneP.SetActive(false); return phoneP;
    }
    void Hold(P p) { if (propFor == p) return; propFor = p; if (prop) Destroy(prop); prop = null; if (p == P.Hose || p == P.Film) prop = Instantiate(Proto(p)); }
    void LateUpdate()
    {
        if (!h || !h.anim || !h.anim.enabled || !chest || !head) { if (prop) prop.SetActive(false); return; } float dt = Time.deltaTime; if (want != cur) { w = Mathf.MoveTowards(w, 0, dt * 5); if (w <= 0) cur = want; } else w = Mathf.MoveTowards(w, cur == P.None ? 0 : 1, dt * 4); if (cur == P.None || w <= 0) { if (propFor != P.None) Hold(P.None); return; } Hold(cur); if (prop) prop.SetActive(w > .3f);
        float k = Mathf.SmoothStep(0, 1, w), sc = h.hipHeight / .96f; Vector3 f = transform.forward, r = transform.right, u = Vector3.up;
        switch (cur)
        {
            case P.Hose:
                { var o = chest.position + (f * .40f - u * .10f + r * .04f) * sc; var d = (aim - o); if (Vector3.Dot(d, f) < .2f) d = f; d.Normalize(); if (prop) { prop.transform.SetPositionAndRotation(o, Quaternion.LookRotation(d)); } IK(upR, foR, haR, o - d * .16f + r * .03f, u * -1 + r * .7f, k); IK(upL, foL, haL, o + d * .14f - r * .03f, u * -1 - r * .7f, k); break; }
            case P.CarryFront: IK(upR, foR, haR, transform.position + (u * .80f + r * .27f - f * .12f) * sc, r * .5f - f, k); IK(upL, foL, haL, transform.position + (u * .80f - r * .27f - f * .12f) * sc, -r * .5f - f, k); break;
            case P.CarryBack: IK(upR, foR, haR, transform.position + (u * .80f + r * .27f + f * .16f) * sc, r * .5f - f, k); IK(upL, foL, haL, transform.position + (u * .80f - r * .27f + f * .16f) * sc, -r * .5f - f, k); break;
            case P.Film: { var at = head.position + (f * .40f - u * .03f) * sc; IK(upR, foR, haR, at + (r * .095f - u * .04f) * sc, r * .7f - u, k); IK(upL, foL, haL, at + (-r * .095f - u * .04f) * sc, -r * .7f - u, k); if (prop) prop.transform.SetPositionAndRotation(at + f * .03f, Quaternion.LookRotation(f)); break; }
            case P.Talk: { float s = Mathf.Sin(Time.time * 3.1f + transform.position.x) * .05f; IK(upR, foR, haR, chest.position + (f * .33f + r * .16f - u * (.12f + s)) * sc, r * .5f - u, k * .9f); break; }
        }
    }
    void OnDestroy() { if (prop) Destroy(prop); }
}

// Badly hurt and lying there until somebody helps (or, after a long while, coming round alone).
public class ServiceDown : MonoBehaviour
{
    public static readonly List<ServiceDown> all = new List<ServiceDown>(); public Ped ped; public float t; public bool helped; public const float HP = 32;
    public static ServiceDown On(Ped p) { var d = p.GetComponent<ServiceDown>(); if (!d) { d = p.gameObject.AddComponent<ServiceDown>(); d.ped = p; all.Add(d); } return d; }
    public static bool Is(Ped p) => p && p.GetComponent<ServiceDown>();
    void Update()
    {
        t += Time.deltaTime; if (!ped || ped.Dead || ped.st != Ped.State.Knocked) { if (ped) ped.enabled = true; Destroy(this); return; } ped.enabled = false; if (helped || t > 110) { ped.hp = Mathf.Max(ped.hp, 60); ped.enabled = true; Destroy(this); }
    }
    void OnDestroy() { all.Remove(this); if (ped && ped.st == Ped.State.Knocked) ped.enabled = true; }
}

// A passer-by who stops to look at what happened; some of them film it.
[DefaultExecutionOrder(40)]
public class ServiceGawker : MonoBehaviour
{
    public static readonly List<ServiceGawker> all = new List<ServiceGawker>(); Ped ped; public Vector3 at; float t, span, shift; bool film; ServiceArms arms;
    public static void On(Ped p, Vector3 at, float span, bool film) { var g = p.gameObject.AddComponent<ServiceGawker>(); g.ped = p; g.at = at; g.span = span; g.film = film; g.shift = Random.Range(.2f, .9f); p.st = Ped.State.Idle; p.enabled = false; all.Add(g); }
    public void Stop() { span = 0; }
    void Update()
    {
        t += Time.deltaTime; if (!ped || ped.st != Ped.State.Idle || ped.enabled || t > span) { if (ped) { ped.enabled = true; if (ped.st == Ped.State.Idle) ped.st = Ped.State.Walk; } Destroy(this); return; }
        var d = at - transform.position; d.y = 0; if (t > shift && d.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Mathf.Min(1, Time.deltaTime * 4)); ped.body.Locomote(0); if (film && t > shift + .8f) { if (!arms) arms = ServiceArms.On(ped.body); arms.Set(t > span - .7f ? ServiceArms.P.None : ServiceArms.P.Film); }
    }
    void OnDestroy() { all.Remove(this); if (arms) Destroy(arms); if (ped && !ped.enabled && ped.st != Ped.State.Knocked) ped.enabled = true; }
}

// A covered body on a stretcher between two paramedics, on its way into the ambulance.
public class ServiceStretcher : MonoBehaviour
{
    public bool done; public System.Action loaded; ServiceCrew a, b; Car car; float t, y, loadT, steerT, steerA, sideW = 1, stuckT; int step; Transform sheet; Vector3 lastP; static GameObject proto; const int SOLID = Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp;
    public static ServiceStretcher Make(Vector3 at, Vector3 along, ServiceCrew a, ServiceCrew b, Car car)
    {
        if (!proto) Build(); var go = Instantiate(proto); go.name = "stretcher"; go.SetActive(true); along.y = 0; if (along.sqrMagnitude < .01f) along = Vector3.forward; go.transform.SetPositionAndRotation(ServiceCrew.Floor(at) + Vector3.up * .03f, Quaternion.LookRotation(along.normalized)); var s = go.AddComponent<ServiceStretcher>(); s.a = a; s.b = b; s.car = car; s.sheet = go.transform.Find("sheet"); s.Cover(0); return s;
    }
    static void Build()
    {
        proto = new GameObject("stretcher model"); var mb = new MB(); mb.BoxC(new Vector3(-.27f, 0, 0), new Vector3(.035f, .035f, 2.25f)); mb.BoxC(new Vector3(.27f, 0, 0), new Vector3(.035f, .035f, 2.25f)); mb.BoxC(new Vector3(0, .005f, 0), new Vector3(.52f, .012f, 1.9f)); mb.Build("frame", Mats.Lit(new Color(.85f, .62f, .10f), .4f, .2f), proto.transform);
        // a sheet over somebody lying on their back: head, chest, hips, knees, feet
        var sm = new MB(); const int N = 14, M = 8; float H(float z, float x) { float prof = z > .82f ? .16f : z > .62f ? Mathf.Lerp(.20f, .16f, (z - .62f) / .2f) : z > .30f ? .25f : z > -.25f ? Mathf.Lerp(.17f, .25f, (z + .25f) / .55f) : z > -.78f ? .15f : .20f, wid = z > .72f ? .32f : z > -.1f ? .48f : .36f; return .015f + prof * Mathf.Clamp01(1 - Mathf.Pow(Mathf.Abs(x) / wid, 3)); }
        Vector3 P(int i, int j) { float z = Mathf.Lerp(-.98f, .98f, i / (float)N), x = Mathf.Lerp(-.34f, .34f, j / (float)M); return new Vector3(x, Mathf.Abs(x) > .33f || Mathf.Abs(z) > .97f ? 0 : H(z, x * 1.35f), z); }
        for (int i = 0; i < N; i++) for (int j = 0; j < M; j++) sm.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1)); sm.Build("sheet", Mats.Lit(new Color(.80f, .81f, .82f), .06f), proto.transform, true, true); proto.SetActive(false);
    }
    // laid over the body: how far (0..1)
    public void Cover(float k) { if (sheet) { k = Mathf.SmoothStep(0, 1, k); sheet.localScale = new Vector3(1, Mathf.Lerp(.3f, 1, k), Mathf.Lerp(.04f, 1, k)); sheet.localPosition = new Vector3(0, .01f, (1 - k) * -.9f); } }
    public void Lift() { step = 1; t = 0; }
    // left where it is: the paramedics run
    public void Drop() { Free(); step = 9; t = 0; }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; if (step == 0) return; if (step == 9 || !car || car.dead || !a || !b || !a.Fit || !b.Fit || car.playerDriven) { if (step != 9) Drop(); y = Mathf.MoveTowards(y, 0, dt * 2); var q = transform.position; q.y = ServiceCrew.Floor(q).y + .03f + y; transform.position = q; if (t > 25) { done = true; Destroy(gameObject); } return; }
        var f = transform.forward; var pos = transform.position; float ground = ServiceCrew.Floor(pos).y;
        if (step == 1)
        {
            // both take hold and lift
            a.led = b.led = true; Hold(a, pos + f * 1.3f, f, dt, ServiceArms.P.CarryFront, 0, t > .4f); Hold(b, pos - f * 1.3f, f, dt, ServiceArms.P.CarryBack, 0, t > .4f); if (t > .7f) y = Mathf.MoveTowards(y, .74f, dt * .8f); transform.position = new Vector3(pos.x, ground + .03f + y, pos.z); if (y >= .74f) { step = 2; t = 0; lastP = pos; } return;
        }
        var back = car.transform.position - car.transform.forward * (car.halfLength + 1.75f); var door = car.transform.position - car.transform.forward * (car.halfLength - .9f);
        if (step == 2)
        {
            var d = back - pos; d.y = 0; float m = d.magnitude; if (m < .55f) { step = 3; t = 0; return; } d /= m; steerT -= dt; if (steerT <= 0) { steerT = .12f; steerA = Steer(pos, d); } var go = Quaternion.AngleAxis(steerA, Vector3.up) * d; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(go), Mathf.Min(1, dt * 2.2f)); float sp = 1.55f * Mathf.Clamp01(Vector3.Dot(transform.forward, go)); pos += transform.forward * sp * dt; pos.y = ground + .03f + y; transform.position = pos; f = transform.forward;
            Hold(a, pos + f * 1.3f, f, dt, ServiceArms.P.CarryFront, sp, true); Hold(b, pos - f * 1.3f, f, dt, ServiceArms.P.CarryBack, sp, true); stuckT += dt; if (stuckT > 2) { if ((pos - lastP).sqrMagnitude < .3f) { sideW = -sideW; if (t > 25) { step = 3; t = 0; } } stuckT = 0; lastP = pos; } if (t > 45) { step = 3; t = 0; } return;
        }
        if (step == 3)
        {
            // turned to the doors and pushed in
            var cf = car.transform.forward; cf.y = 0; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(cf), Mathf.Min(1, dt * 4)); loadT += dt; var into = door + cf.normalized * 1.6f; into.y = car.transform.position.y + .95f; transform.position = loadT < 1.1f ? Vector3.Lerp(pos, new Vector3(back.x, ground + .03f + y, back.z), dt * 4) : Vector3.MoveTowards(pos, into, dt * 2.2f); var r = car.transform.right; Hold(a, back + r * .75f, cf, dt, ServiceArms.P.None, 0, false); Hold(b, back - r * .75f, cf, dt, ServiceArms.P.None, 0, false); if (loadT > 3.2f) { Sfx.At(Sfx.DoorClose, door, 1, .8f, 50); Free(); done = true; loaded?.Invoke(); Destroy(gameObject); }
        }
    }
    void Hold(ServiceCrew c, Vector3 at, Vector3 f, float dt, ServiceArms.P p, float sp, bool hold) { at = ServiceCrew.Floor(at); var q = c.transform.position; c.transform.position = Vector3.MoveTowards(q, at, dt * Mathf.Max(2.2f, sp + 1)); c.Face(f, dt); float v = dt > 0 ? (c.transform.position - q).magnitude / dt : 0; c.body.Locomote(Mathf.Min(v, 2)); c.Arms(hold ? p : ServiceArms.P.None); }
    float Steer(Vector3 pos, Vector3 want)
    {
        float best = -99, ba = 0; var o = pos; o.y += .12f; foreach (float a0 in new[] { 0f, 30, -30, 60, -60, 95, -95 }) { float ang = a0 * sideW, c = 2.6f; var d = Quaternion.AngleAxis(ang, Vector3.up) * want; foreach (var h in Physics.SphereCastAll(o, .42f, d, 2.6f, SOLID, QueryTriggerInteraction.Ignore)) if (h.distance > 0 && h.distance < c && h.normal.y < .6f) c = h.distance; float sc = Mathf.Cos(ang * Mathf.Deg2Rad) + c / 2.6f; if (sc > best + .001f) { best = sc; ba = ang; } if (a0 == 0 && c >= 2.6f) break; }
        if (ba != 0) sideW = Mathf.Sign(ba); return ba;
    }
    void Free() { if (a) { a.led = false; a.Arms(ServiceArms.P.None); } if (b) { b.led = false; b.Arms(ServiceArms.P.None); } }
    void OnDestroy() { Free(); }
}
