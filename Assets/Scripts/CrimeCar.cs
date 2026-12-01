using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// A police car on a call that has nothing to do with the player: comes with the siren on, the officers get out, deal with whoever did it,
// put them into the back and drive away. Whoever drives off is chased.
public class CrimeCar
{
    public enum St { Coming, Here, Boarding, Chase, Leaving }
    static Game G => Game.I; public St st; public Car car; public CarAI ai; public CrimeScene scene; public bool done, swat; public readonly List<CrimeMan> crew = new List<CrimeMan>(), prisoners = new List<CrimeMan>(); float t, stT, retT, idleT, sayT; int hops; bool pulling, follow; Vector3 goal; CrimeChase chase; bool afterChase; Car drafted;
    static float D2(Vector3 a, Vector3 b) => CrimeScene.D2(a, b); Vector3 At => car.transform.position; bool Unseen => !Crime.Seen(At);
    public bool Gone => done || !car || st == St.Leaving && stT > 4;

    // a patrol that is driving about close by, else one from out of sight
    public static CrimeCar Send(CrimeScene s, bool swat)
    {
        var to = s.Point; Car c = null; float bd = 270; if (!swat) foreach (var o in Car.all) if (o && o.type == CarType.Police && o.ai && o.ai.mode == CarAI.Mode.Traffic && !o.ai.parked && !o.playerDriven && !o.owned && o.driver && !o.driverDead && !o.dead && !o.net && !G.police.Contains(o) && Crime.UnitOf(o) == null) { float d = D2(o.transform.position, to); if (d < bd) { bd = d; c = o; } }
        if (!c)
        {
            int best = -1; float len = 1e9f; for (int i = 0; i < 16; i++)
            {
                int e = World.RandomEdgeNear(to, i < 10 ? 95 : 140, i < 10 ? 230 : 360); if (e < 0) continue; foreach (int k in new[] { e, World.edges[e].rev })
                {
                    if (k < 0) continue; var E = World.edges[k]; if (!ServiceRoute.Kerb(E) || E.cls > 4 || E.len < 10) continue; var q = E.At(E.len * .5f) + E.right * E.LaneOffset(0); if (Crime.Seen(q) || D2(q, G.PlayerPos) < 70) continue; bool free = true; foreach (var o in Car.all) if (o && (o.transform.position - q).sqrMagnitude < 130) { free = false; break; } if (!free) continue;
                    var path = ServiceRoute.Plan(new List<int> { k }, E.len * .5f, 8, to, null, out float te, out bool full, false); if (path == null || !full) continue; float l = te - E.len * .5f; for (int z = 0; z < path.Count - 1; z++) l += World.edges[path[z]].len; if (l < len) { len = l; best = k; }
                }
                if (best >= 0 && i > 5) break;
            }
            if (best < 0) return null; var B = World.edges[best]; c = Car.Spawn(swat ? CarType.Suv : CarType.Police, B.At(B.len * .5f), 0, swat ? new Color(.025f, .026f, .03f) : new Color(.06f, .06f, .07f), true); CarAI.Place(c, best, 0, B.len * .5f); var a = c.gameObject.AddComponent<CarAI>(); a.Init(CarAI.Mode.Traffic, best, 0, B.speed); c.SetDriver(HumanBody.Create(false, swat ? Outfit.Swat() : Outfit.Cop(), c.transform.position, 0));
        }
        c.SetSiren(true); var u = new CrimeCar { car = c, ai = c.ai, scene = s, swat = swat, goal = to }; if (!c.ai.Goto(to, true, x => u.There())) { u.Remove(true); return null; } return u;
    }
    void There() { if (done || st != St.Coming) return; To(St.Here); Out(); }
    void To(St s) { st = s; stT = 0; idleT = 0; }
    void Out()
    {
        car.QuietSiren(); if (ai) ai.parked = true; int n = swat ? 4 : 2; if (crew.Count > 0) { foreach (var k in crew) if (k && k.Riding && !prisoners.Contains(k)) k.Rise(); return; }
        for (int i = 0; i < n; i++) { var p = Services.DoorSpot(car, i); var k = CrimeMan.Make(scene, CrimeMan.Side.Cop, p, car.transform.eulerAngles.y + (i % 2 == 0 ? -90 : 90), Gun.Fists, false, swat ? Ped.Unit.Swat : Ped.Unit.Patrol); if (!k) continue; k.unit = this; if (swat) { k.p.hp = k.hp0 = 150; k.Draw(i == 0 ? Gun.Rifle : Gun.Smg); } crew.Add(k); if (i < 4) Boarding.From(k.body, car, i < 2 ? i : 5 - i); }
        if (car.driver && !car.driverDead) { Object.Destroy(car.driver.gameObject); car.driver = null; } Bus.Emit("npc.crime", "police:there");
        // somebody has seen where he went
        if (Random.value < .6f) { Ped w = null; float bd = 24; foreach (var q in Ped.all) if (q && q.Free && D2(q.transform.position, At) < bd) { bd = D2(q.transform.position, At); w = q; } if (w) { var ww = w; Crime.Later(2.5f, () => { if (ww && ww.Free) Npcs.Bark(ww, CrimeLines.Pick(CrimeLines.SAW)); }); } }
    }

    public void Tick(float dt)
    {
        t += dt; stT += dt; crew.RemoveAll(k => !k || !k.p); if (!car || car.dead || car.Sinking || car.playerDriven || G.police.Contains(car)) { Lost(); return; } var to = scene.Point; float d = D2(At, to);
        switch (st)
        {
            case St.Coming:
                if (scene.Fleeing && D2(At, scene.getaway.transform.position) < 130) { if (Chasing()) return; } retT -= dt; if (retT <= 0 && D2(to, goal) > 22) { retT = 2.5f; goal = to; ai.Goto(to, true, x => There()); } if (d < 30 && car.rb.linearVelocity.magnitude < 12 && !scene.Fleeing && Clear(to)) { if (!pulling) { pulling = true; ai.PullOver(x => There(), true); goal = to; } if (car.rb.linearVelocity.magnitude < 2) There(); } else if (d > 45) pulling = false;
                if ((stT > 45 || ai.Jam > 18) && hops < 3 && Unseen) { hops++; if (Unseen && !Crime.Seen(ai.KerbPoint)) ai.JumpToGoal(); else ai.Hop(45, false); } if (stT > 110 || scene.phase == CrimeScene.Phase.Over && scene.arrests + scene.dead == 0 && scene.Left == 0 && d > 60) Leave(); break;
            case St.Here: Here(dt); break;
            case St.Boarding: if (Board(dt)) { if (follow) { follow = false; To(St.Coming); Ready(); car.SetSiren(true); pulling = false; goal = scene.Point; if (!ai.Goto(goal, true, x => There())) Leave(); } else if (afterChase) Chasing(); else Leave(); } break;
            case St.Chase: ChaseTick(dt); break;
            case St.Leaving: if (D2(At, G.PlayerPos) > 120 && Unseen || D2(At, G.PlayerPos) > 320 || stT > 80 && Unseen) Remove(true); break;
        }
    }
    bool Clear(Vector3 p) => !Physics.Linecast(At + Vector3.up * 1.6f, p + Vector3.up * 1.5f, Game.GroundMask, QueryTriggerInteraction.Ignore);

    // ------------------------------------------------------------------ the officers
    void Here(float dt)
    {
        sayT -= dt; bool able = false; foreach (var k in crew) if (k.Able) able = true; if (!able && stT > 2) { scene.Report("OFFICERS DOWN", Mathf.Min(4, scene.want + 1)); To(St.Leaving); return; }
        // they have driven off: after them
        if (scene.Fleeing && D2(At, scene.getaway.transform.position) > 18 && prisoners.Count == 0) { bool leading = false; foreach (var k in crew) if (k.led) leading = true; if (!leading) { afterChase = true; To(St.Boarding); return; } }
        bool work = false; foreach (var k in crew) if (k.Able && !k.Riding && !k.Busy) work |= Officer(k, dt); if (work) idleT = 0; else idleT += dt;
        // gone on foot: after them along the streets
        if (idleT > 1.5f && prisoners.Count == 0 && scene.phase == CrimeScene.Phase.Escape && scene.Left > 0 && hops < 5 && D2(scene.Point, At) > 50 && D2(scene.Point, At) < 320) { hops++; follow = true; afterChase = true; To(St.Boarding); return; }
        if (idleT > 4 || scene.phase == CrimeScene.Phase.Over && idleT > 1.5f) { bool mine = false; foreach (var m in scene.gang) if (m && m.Alive && m.gaveUp && !m.arrested) mine = true; if (!mine) { if (Random.value < .5f) foreach (var k in crew) if (k.Able) { k.Say(CrimeLines.MOVE); break; } afterChase = false; To(St.Boarding); } }
    }
    // true: something to do
    bool Officer(CrimeMan k, float dt)
    {
        if (k.led) { Lead(k, k.led, dt); return true; }
        // whoever attacks them has to do with them
        if (k.p.hurtByPlayer && k.p.HurtAgo < 8 && G.wanted > 0 && !G.busy && D2(k.Pos, G.PlayerPos) < 60) { if (!k.foePlayer || k.act != CrimeMan.Act.Fight) k.FightPlayer(); return true; } if (k.foePlayer) { k.foePlayer = false; k.p.foe = false; k.Stand(scene.pos); }
        CrimeMan s = null; float bd = 1e9f; foreach (var m in scene.gang)
        {
            if (!m || !m.Alive || m.arrested || m.away || m.cuffed && m.guard && m.guard != k && m.guard.Able) continue; float d = D2(k.Pos, m.Pos); if (d > 120) continue; if (m.guard && m.guard != k && m.guard.Able) d += 40; if (m.gaveUp) d -= 12; foreach (var o in crew) if (o != k && o.Able && o.foe == m.p) d += 8; if (d < bd) { bd = d; s = m; }
        }
        if (!s) { if (k.act == CrimeMan.Act.Fight || k.act == CrimeMan.Act.Chase || k.act == CrimeMan.Act.Aim) k.Stand(scene.pos); else if (k.act == CrimeMan.Act.Go && k.There) k.Stand(scene.pos); return false; }
        float dd = D2(k.Pos, s.Pos); if (s.gaveUp && !s.Riding) { Arrest(k, s, dd, dt); return true; }
        if (s.Riding) { if (dd > 13) k.Go(s.Pos, 4.6f, 11); else k.Aim(s.p.rideCar ? s.p.rideCar.transform : s.transform); Shout(k, CrimeLines.FREEZE, 3); return true; }
        bool fire = s.Armed && (scene.Shooting || s.act == CrimeMan.Act.Fight) && !s.Down; if (fire) { if (k.foe != s.p || k.act != CrimeMan.Act.Fight) k.Fight(s.p); return true; }
        if (s.Down) { k.look = s.transform; k.Go(s.p.Center, 4.6f, 1.6f); if (dd < 3 && !s.gaveUp) s.Caught(); return true; }
        if (s.act == CrimeMan.Act.Flee) { if (k.act != CrimeMan.Act.Chase || k.foe != s.p) { k.foe = s.p; k.foePlayer = false; k.Set(CrimeMan.Act.Chase); Shout(k, CrimeLines.RUNNER, 4); } return dd < 110; }
        k.look = s.transform; bool see = Sees(k, s); if (dd > 13 || !see) k.Go(s.Pos, 4.8f, see ? 10 : 1.6f); else k.Aim(s.transform); Shout(k, CrimeLines.FREEZE, 2.6f); s.seenCop = Time.time; return true;
    }
    static bool Sees(CrimeMan k, CrimeMan s) => !Physics.Linecast(k.Pos + Vector3.up * 1.5f, s.Pos + Vector3.up * 1.3f, Game.GroundMask, QueryTriggerInteraction.Ignore);
    void Shout(CrimeMan k, string[] l, float every) { if (sayT > 0) return; sayT = every + Random.value; k.Say(l); }
    // hands up, on the knees, cuffs
    void Arrest(CrimeMan k, CrimeMan s, float d, float dt)
    {
        s.guard = k; s.look = k.transform; if (s.cuffed) { k.led = s; return; } if (s.Down) { k.look = s.transform; k.Go(s.p.Center, 3.5f, 1.7f); return; }
        if (d > 5.5f) { k.cuffT = 0; k.look = s.transform; k.Go(s.Pos, d > 14 ? 4.6f : 2.4f, 1.2f); Shout(k, CrimeLines.FREEZE, 3); return; }
        if (s.act != CrimeMan.Act.Kneel) { Shout(k, CrimeLines.KNEES, 2.5f); s.Set(CrimeMan.Act.Kneel); k.Aim(s.transform); k.cuffT = -1.1f; return; } k.cuffT += dt; if (k.cuffT < 0) { k.Aim(s.transform); return; }
        var behind = s.Pos - s.transform.forward * .72f; if (D2(k.Pos, behind) > .55f && k.cuffT < 7) { k.look = null; k.Go(behind, 1.7f, .35f); return; } if (k.p.gun != Gun.Fists && k.p.armed.Held != Gun.Fists) k.p.armed.Equip(Gun.Fists); k.Set(CrimeMan.Act.Work); k.lookAt = s.Pos + s.transform.forward; k.look = null; k.body.crouch = true; k.Arms.Set(CrimeArms.P.Reach); k.workT += dt; if (k.workT < 2.4f) return; k.workT = 0; k.Arms.Set(CrimeArms.P.None); k.body.crouch = false; s.Cuff(); Shout(k, CrimeLines.CUFF, 2); k.led = s; s.Say(CrimeLines.ARRESTED); Bus.Emit("npc.crime", "cuffs");
    }
    // to the car, into the back
    void Lead(CrimeMan k, CrimeMan s, float dt)
    {
        if (!s || !s.Alive) { k.led = null; Armed(k); return; } if (s.Down) { k.Go(s.p.Center, 3, 1.5f); return; } k.leadT += dt; int seat = prisoners.Count > 0 && prisoners[0] != s ? 3 : 2; if (s.Riding) { k.Stand(s.Pos); k.Arms.Set(CrimeArms.P.None); if (!s.Busy && k.leadT > 1) { s.arrested = true; k.led = null; k.leadT = 0; Armed(k); Crime.Arrested(s, scene); } return; }
        var door = Ped.DoorAt(car, seat); if (D2(s.Pos, door) < 1.15f || k.leadT > 34 || s.Stuck && D2(s.Pos, At) < car.halfLength + 2) { if (!prisoners.Contains(s)) prisoners.Add(s); s.Sit(car, seat); k.leadT = 0; Sfx.At(Sfx.DoorOpen, door, .8f, 1, 30); return; }
        if (s.t < 1 && s.act == CrimeMan.Act.Cuffed) { k.Stand(s.Pos); return; } s.Go(door, 1.4f, .7f); var side = s.Pos - s.transform.forward * .45f - s.transform.right * .42f; k.look = null; k.Go(side, D2(k.Pos, side) > 2 ? 2.6f : 1.6f, .18f); var gr = k.Arms; gr.at = s.body.Bone("upperarm.L"); gr.Set(D2(k.Pos, side) < .8f ? CrimeArms.P.Grip : CrimeArms.P.None);
    }
    void Armed(CrimeMan k) { if (k.Alive && k.p.armed && k.p.armed.Held == Gun.Fists) k.p.armed.Equip(k.p.gun); k.Arms.Set(CrimeArms.P.None); }

    // ------------------------------------------------------------------ back in, away, after somebody
    bool Board(float dt)
    {
        bool all = true; int seat = 0; foreach (var k in crew) { if (!k.Able) continue; if (k.Riding) { if (k.Busy) all = false; seat = Mathf.Max(seat, k.p.rideSeat + 1); continue; } if (k.led) { Lead(k, k.led, dt); all = false; continue; } int s = Free(k); if (s < 0) { k.Release(); return false; } k.look = null; var door = Ped.DoorAt(car, s); if (D2(k.Pos, door) < 1.1f || stT > 14 && D2(k.Pos, At) < car.halfLength + 2) { if (k.p.armed && k.p.armed.aiming) k.p.armed.aiming = false; k.Arms.Set(CrimeArms.P.None); k.Sit(car, s); } else k.Go(door, afterChase ? 5 : 2.4f, .6f); all = false; if (stT > 30) { k.Release(); return false; } }
        bool any = false; foreach (var k in crew) if (k.Riding) any = true; return all && any || stT > 34;
    }
    int Free(CrimeMan me) { for (int i = 0; i < 4; i++) { bool used = false; foreach (var k in crew) if (k && k != me && k.Riding && k.p.rideSeat == i) used = true; foreach (var m in prisoners) if (m && m.Riding && m.p.rideSeat == i) used = true; if (i >= 2 && prisoners.Count > 0) continue; if (!used) return i; } return -1; }
    void Ready() { if (!ai || car.ai != ai) { ai = car.ai ? car.ai : car.gameObject.AddComponent<CarAI>(); car.ai = ai; } ai.enabled = true; ai.parked = false; car.handbrake = car.brakeHold = false; if (ai.edge < 0) { int e = World.NearestEdge(At, 60, true, 6, out _, out _); if (e >= 0) ai.Init(CarAI.Mode.Traffic, e, 0, 13); } }
    void Leave() { if (st == St.Leaving) return; To(St.Leaving); if (chase) Object.Destroy(chase); Ready(); car.SetSiren(false); ai.Cruise(13); bool driver = car.driver; foreach (var k in crew) if (k.Riding) driver = true; if (!driver) { ai.parked = true; car.handbrake = true; } foreach (var k in crew.ToArray()) if (k && !k.Riding && k.Able) k.Release(); }
    bool Chasing()
    {
        if (!scene.Fleeing) { Leave(); return false; } To(St.Chase); Ready(); car.SetSiren(true); if (!chase) { chase = car.gameObject.AddComponent<CrimeChase>(); chase.car = car; chase.ai = ai; } chase.quarry = scene.getaway; return true;
    }
    void ChaseTick(float dt)
    {
        var q = scene.Fleeing ? scene.getaway : null; if (!q) { if (chase) { Object.Destroy(chase); chase = null; } Ready(); bool near = false; foreach (var m in scene.gang) if (m && m.Alive && !m.arrested && !m.away && D2(m.Pos, At) < 130) near = true; if (near) { To(St.Coming); goal = Vector3.one * 1e6f; if (D2(scene.Point, At) < 34) { ai.parked = true; There(); } else { retT = 0; if (!ai.Goto(scene.Point, true, x => There())) Leave(); } } else Leave(); return; }
        float d = D2(At, q.transform.position); if (chase) chase.quarry = q; if (d > 420 || stT > 150) { Leave(); return; } if ((d > 160 || ai.Jam > 14) && Unseen && hops < 6 && stT > 6) { hops++; ai.Hop(60, false); }
        // he has stopped: out
        if (d < 17 && q.rb.linearVelocity.magnitude < 1.5f && car.rb.linearVelocity.magnitude < 4) { if (chase) { Object.Destroy(chase); chase = null; } Ready(); ai.parked = true; car.brakeHold = true; To(St.Here); Out(); }
    }
    void Lost()
    {
        foreach (var m in prisoners) if (m && m.Riding && m.Alive) { m.Rise(true); m.cuffed = m.gaveUp = m.arrested = false; m.Arms.Set(CrimeArms.P.None); m.Set(CrimeMan.Act.Flee); } foreach (var k in crew) if (k && k.p) { if (k.Riding) { if (!car || G.police.Contains(car)) Object.Destroy(k.gameObject); else k.Rise(true); } } if (car && G.police.Contains(car)) { if (!car.driver && !car.dead) { car.SetDriver(HumanBody.Create(false, Outfit.Cop(), At, 0)); car.driverDead = false; } if (ai) ai.enabled = true; } if (chase) Object.Destroy(chase); done = true;
    }
    // all: whoever sits in it goes with it
    public void Remove(bool all)
    {
        if (done) return; done = true; if (chase) Object.Destroy(chase); foreach (var k in crew) if (k && k.p) { if (k.Riding || all && Crime.Seen(k.Pos) == false) Object.Destroy(k.gameObject); else if (k.Alive) k.Release(); } foreach (var m in prisoners) if (m && m.Riding) Object.Destroy(m.gameObject); if (!car || car.playerDriven || car.dead) return; if (Unseen || all) { Car.all.Remove(car); Object.Destroy(car.gameObject); } else { if (!car.driver) car.SetDriver(HumanBody.Create(false, swat ? Outfit.Swat() : Outfit.Cop(), At, 0)); car.driverDead = false; car.SetSiren(false); Ready(); ai.Cruise(13); }
    }
}

// Behind a car that flees: along the roads while it is far, straight at its rear wheel when it is close, in front of it when it is slow.
public class CrimeChase : MonoBehaviour
{
    public Car car, quarry; public CarAI ai; float planT, blocked, rev, revS, dodge; bool manual; static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    void OnDestroy() { if (ai) ai.enabled = true; }
    void FixedUpdate()
    {
        if (!car || !quarry || !ai || car.playerDriven) { Destroy(this); return; } float dt = Time.fixedDeltaTime; Vector3 pos = transform.position, to = Flat(quarry.transform.position - pos); float d = to.magnitude; bool see = d < 46 && !Physics.Linecast(pos + Vector3.up * 1.5f, quarry.transform.position + Vector3.up * 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore);
        if (see != manual) { manual = see; ai.enabled = !manual; planT = 0; if (!manual) ai.Goto(quarry.transform.position, true, null); }
        if (!manual) { planT -= dt; if (planT <= 0 || ai.arrived) { planT = 1.8f; ai.parked = false; var v = Flat(quarry.rb.linearVelocity); ai.Goto(quarry.transform.position + Vector3.ClampMagnitude(v * 1.5f, 30), true, null); } return; }
        Vector3 fwd = Flat(transform.forward).normalized, rt = new Vector3(fwd.z, 0, -fwd.x), qv = Flat(quarry.rb.linearVelocity), qf = Flat(quarry.transform.forward).normalized; float qs = qv.magnitude, sp = car.Speed; var aim = quarry.transform.position + qv * Mathf.Clamp(d / 40f, 0, .6f); if (d < 14 && qs > 6) { float sd = Vector3.Dot(pos - quarry.transform.position, quarry.transform.right) >= 0 ? 1 : -1; aim = quarry.transform.position - qf * quarry.halfLength * .7f + quarry.transform.right * sd * .4f; }
        float diff = Vector3.SignedAngle(fwd, Flat(aim - pos), Vector3.up), want = d < 9 && qs < 4 ? 0 : Mathf.Clamp(qs + (d - 6) * .6f, 4, 46); want *= 1 - Mathf.Min(Mathf.Abs(diff) / 80f, .6f);
        dodge = Mathf.MoveTowards(dodge, 0, dt * 2); if (Physics.SphereCast(pos + Vector3.up * .9f + fwd * car.halfLength, .9f, fwd, out var h, 6 + Mathf.Abs(sp) * .6f, 1 << Game.LCar, QueryTriggerInteraction.Ignore)) { var o = h.collider.GetComponentInParent<Car>(); if (o && o != car && o != quarry) { float lat = Vector3.Dot(h.point - pos, rt); dodge = Mathf.MoveTowards(dodge, lat > 0 ? -.75f : .75f, dt * 8); if (h.distance < 6) want = Mathf.Min(want, 9); } }
        foreach (var p in Ped.all) { if (!p || p.Dead || p.st == Ped.State.Ride) continue; var r = p.transform.position - pos; if (Mathf.Abs(r.x) > 18 || Mathf.Abs(r.z) > 18) continue; float ah = Vector3.Dot(r, fwd), la = Vector3.Dot(r, rt); if (ah > 0 && ah < 4 + Mathf.Abs(sp) * .7f && Mathf.Abs(la) < 1.8f) { want = Mathf.Min(want, Mathf.Max(0, (ah - 4) * 1.2f)); dodge = Mathf.MoveTowards(dodge, la > 0 ? -.5f : .5f, dt * 6); } }
        var pl = Game.I.player; if (pl && !pl.InCar) { var r = pl.transform.position - pos; float ah = Vector3.Dot(r, fwd); if (ah > 0 && ah < 5 + Mathf.Abs(sp) * .8f && Mathf.Abs(Vector3.Dot(r, rt)) < 2) want = Mathf.Min(want, Mathf.Max(0, (ah - 4.5f) * 1.2f)); }
        float steer = Mathf.Clamp(diff / 22f + dodge, -1, 1); if (rev > 0) { rev -= dt; car.throttle = -1; car.steer = revS; car.brakeHold = false; return; } if (want > 4 && Mathf.Abs(sp) < 1.1f) { blocked += dt; if (blocked > 1.8f) { rev = 1.3f; revS = -steer; blocked = 0; } } else blocked = Mathf.Max(0, blocked - dt); car.steer = steer; car.throttle = Mathf.Clamp((want - sp) * .4f, -1, 1); car.brakeHold = want < .5f && Mathf.Abs(sp) < 1.5f; car.handbrake = false;
    }
}
