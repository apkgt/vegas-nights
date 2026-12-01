using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// One crime from beginning to end: who does it, who suffers, what is taken, who has seen it, and the police who come. What happens in it is
// a script (an iterator, so it reads like a story); as soon as something goes wrong everybody in it thinks for himself.
public abstract class CrimeScene
{
    public enum Phase { Quiet, Hot, Escape, Over }
    protected static Game G => Game.I; public abstract string What { get; } public string kind, where = "the street"; public Vector3 pos; public Phase phase; public readonly List<CrimeMan> gang = new List<CrimeMan>(), folk = new List<CrimeMan>(), cops = new List<CrimeMan>(); public readonly List<CrimeCar> units = new List<CrimeCar>(); public readonly List<Car> cars = new List<Car>(); public Car getaway; public RobPlace place; public bool reported, done, news, hero, forced, playerSaw, playerHelped; public float t, hotT, reportT = -1, lastShot = -99, seeT, endT, calmT; public int arrests, dead, got, want = 1, taken, reward; public string why = ""; protected float brainT;
    readonly Stack<IEnumerator> stack = new Stack<IEnumerator>(); public static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); } protected static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public bool Shooting => Time.time - lastShot < 14; public int Left { get { int n = 0; foreach (var m in gang) if (m && m.Alive && !m.arrested && !m.away) n++; return n; } } public int Loose { get { int n = 0; foreach (var m in gang) if (m && m.Able && !m.away) n++; return n; } }
    // where the police should go: to the people who did it
    public Vector3 Point { get { if (Fleeing) return getaway.transform.position; Vector3 b = pos; float bd = 1e9f; foreach (var m in gang) if (m && m.Alive && !m.arrested && !m.away) { float d = D2(m.Pos, pos); if (d < bd) { bd = d; b = m.Pos; } } return b; } }
    public bool Fleeing => driving && getaway && !getaway.dead && !getaway.playerDriven;
    // false: not possible here
    public abstract bool Prepare(); protected abstract IEnumerator Script();

    public bool Begin() { if (!Prepare()) { Remove(); return false; } if (where == "the street") { string st = World.Location(pos, out var dist); where = string.IsNullOrEmpty(st) ? dist : st; } stack.Push(Script()); return true; }
    protected IEnumerator Wait(float s) { for (float e = 0; e < s; e += Time.deltaTime) yield return null; }
    protected IEnumerator Until(Func<bool> ok, float max) { for (float e = 0; e < max && !ok(); e += Time.deltaTime) yield return null; }
    protected IEnumerator Walk(CrimeMan m, Vector3 to, float sp, float near, float max) { if (!m || !m.Able) yield break; m.Go(to, sp, near); yield return Until(() => !m || !m.Able || m.There || m.Stuck && m.t > 8, max); }
    bool Step()
    {
        while (stack.Count > 0) { var top = stack.Peek(); bool more; try { more = top.MoveNext(); } catch (Exception x) { Debug.LogException(x); stack.Clear(); return false; } if (!more) { if (stack.Count > 0 && stack.Peek() == top) stack.Pop(); continue; } if (top.Current is IEnumerator sub) { stack.Push(sub); continue; } return true; }
        return false;
    }

    // ------------------------------------------------------------------ every frame
    public void Tick(float dt)
    {
        t += dt; gang.RemoveAll(m => !m); folk.RemoveAll(m => !m); cops.RemoveAll(m => !m); for (int i = gang.Count - 1; i >= 0; i--) if (!gang[i].p) gang.RemoveAt(i);
        if (G && G.player && D2(G.PlayerPos, pos) < 70 && phase >= Phase.Hot && !playerSaw && G.ServiceInView(pos)) playerSaw = true;
        if (phase == Phase.Hot || phase == Phase.Escape) { hotT += dt; Witnesses(dt); Brains(dt); } if (reportT > 0) { reportT -= dt; if (reportT <= 0) Dispatch(); }
        for (int i = units.Count - 1; i >= 0; i--) { var u = units[i]; try { u.Tick(dt); } catch (Exception x) { Debug.LogException(x); u.done = true; } if (u.done) units.RemoveAt(i); }
        if (phase < Phase.Escape && !Step()) { if (phase == Phase.Hot) Escape(); else if (phase == Phase.Quiet) Finish(); }
        if (phase == Phase.Escape) EscapeTick(dt); if (phase == Phase.Over) OverTick(dt);
    }
    // it starts: from now on people who see it are frightened, and somebody will call
    protected void Hot(float panic = 18) { if (phase != Phase.Quiet) return; phase = Phase.Hot; hotT = 0; if (panic > 0) G.PanicAround(pos, panic); Bus.Emit("npc.crime", "npc:" + kind); }
    public void Escape()
    {
        if (phase >= Phase.Escape) return; if (phase == Phase.Quiet) Hot(0); phase = Phase.Escape; stack.Clear(); endT = 0; OnEscape();
    }
    // how they leave: with the car if there is one, else on foot; may be changed
    protected virtual void OnEscape() { if (getaway && !getaway.dead) foreach (var m in gang) if (m.Able && !m.Riding) m.wantsOut = true; foreach (var m in gang) if (m.Able && !m.Riding && (!getaway || D2(m.Pos, getaway.transform.position) > 60)) m.Set(CrimeMan.Act.Flee); }
    void EscapeTick(float dt)
    {
        endT += dt; var d = getaway; int inside = 0, coming = 0; CrimeMan driver = null; if (d && !d.dead && !d.playerDriven) foreach (var m in gang) { if (!m.Alive || m.arrested || m.gaveUp) continue; if (m.p.rideCar == d) { inside++; if (m.p.rideSeat == 0) driver = m; } else if (m.wantsOut && m.Able) { coming++; ToCar(m, d); } }
        if (d && driver && !driving && (coming == 0 || endT > 16 && inside > 0 || Shooting && inside >= coming)) { bool busy = false; foreach (var m in gang) if (m.Riding && m.Busy) busy = true; if (!busy) DriveOff(); }
        if (driving) Getaway(dt);
        // away for good, or everybody is dealt with
        foreach (var m in gang) { if (!m.Alive || m.arrested || m.gaveUp || m.away) continue; float far = D2(m.Pos, G.PlayerPos); bool copNear = m.Cop(45) || ChasedBy(m), hunted = endT < 100 && Hunted(m); if (!copNear && !hunted && (far > 170 || endT > 20 && far > 60) && !G.ServiceInView(m.Pos) || far > 310) m.away = true; else if (endT > 75 && !copNear && !hunted && !G.ServiceInView(m.Pos)) m.away = true; else if (!m.Riding && endT > 26 && !copNear && !hunted && m.act == CrimeMan.Act.Flee && !Shooting && D2(m.Pos, pos) > 55) m.away = true; }
        if (Left == 0) calmT += dt; else calmT = 0; if (calmT > 2 || endT > 260) Finish();
    }
    bool ChasedBy(CrimeMan m) { foreach (var u in units) if (u.st == CrimeCar.St.Chase && u.car && D2(u.car.transform.position, m.Pos) < 220) return true; return false; }
    // somebody is on the way to him
    bool Hunted(CrimeMan m) { if (reportT > 0 && tries < 4) return true; foreach (var u in units) if (u.car && u.st != CrimeCar.St.Leaving && D2(u.car.transform.position, m.Pos) < 260) return true; return false; }
    protected bool driving; float carT;
    void ToCar(CrimeMan m, Car c)
    {
        int seat = -1; bool[] used = new bool[4]; foreach (var o in gang) if (o.Riding && o.p.rideCar == c) used[o.p.rideSeat] = true; for (int i = 0; i < 4; i++) if (!used[i]) { bool mine = true; foreach (var o in gang) if (o != m && o.wantsOut && o.Able && !o.Riding && D2(o.Pos, Ped.DoorAt(c, i)) < D2(m.Pos, Ped.DoorAt(c, i)) - .5f && seat < 0 && i == 0) mine = false; if (mine || i > 0) { seat = i; break; } } if (seat < 0) { m.wantsOut = false; m.Set(CrimeMan.Act.Flee); return; }
        var door = Ped.DoorAt(c, seat); if (m.act == CrimeMan.Act.Fight && !(m.t > 4)) return; if (D2(m.Pos, door) < 1.2f || D2(m.Pos, c.transform.position) < c.halfLength + .9f && m.Stuck) { m.Sit(c, seat); return; } m.Go(door, 5.3f, .7f); if (endT > 32) { m.wantsOut = false; m.Set(CrimeMan.Act.Flee); }
    }
    protected void DriveOff()
    {
        driving = true; carT = 0; var c = getaway; c.handbrake = c.brakeHold = false; var ai = c.ai ? c.ai : c.gameObject.AddComponent<CarAI>(); int e = World.NearestEdge(c.transform.position, 60, true, 6, out _, out _); if (e < 0) { foreach (var m in gang) if (m.Riding) m.Rise(); getaway = null; driving = false; return; } var E = World.edges[e]; if (Vector3.Dot(E.dir, c.transform.forward) < -.2f && E.rev >= 0) e = E.rev; ai.Init(CarAI.Mode.Traffic, e, 0, 18); ai.Cruise(22); ai.Flee(); foreach (var m in gang) if (m.Riding) { m.Say(CrimeLines.OUTRUN, .5f); break; } Sfx.At(Sfx.EngStart, c.transform.position, .7f, 1, 60); if (!reported && reportT < 0 && Random.value < .5f) Report("CAR SPEEDING AWAY", 1);
    }
    // driving: fast while somebody is after them, calmer later; shot up or stopped they get out
    protected virtual void Getaway(float dt)
    {
        var c = getaway; carT += dt; if (!c || c.dead || c.playerDriven) { driving = false; getaway = null; return; } bool hunted = false; foreach (var u in units) if (u.st == CrimeCar.St.Chase || u.car && D2(u.car.transform.position, c.transform.position) < 90) hunted = true; if (c.ai) { if (hunted && Time.frameCount % 60 == 0) c.ai.Flee(); else if (!hunted) c.ai.cruise = 16; }
        bool stopped = c.rb.linearVelocity.magnitude < 1.2f; boxT = stopped && carT > 6 && (hunted || !(c.ai && c.ai.waiting)) ? boxT + dt : 0; bool cop = false; foreach (var u in units) if (u.car && D2(u.car.transform.position, c.transform.position) < 14) cop = true; foreach (var k in cops) if (k.Able && D2(k.Pos, c.transform.position) < 16) cop = true;
        if (boxT > (cop ? 2.2f : hunted ? 12 : 30) || c.health < 22 || c.burning || carT > 12 && cop && stopped) { driving = false; getaway = null; if (c.ai) { Object.Destroy(c.ai); c.ai = null; } c.handbrake = true; c.throttle = 0; foreach (var m in gang) if (m.Riding && m.p.rideCar == c) { m.Rise(Random.value < .3f); m.wantsOut = false; m.Set(CrimeMan.Act.Flee); if (m.nerve < .35f && cop) m.GiveUp(); } if (!cars.Contains(c)) cars.Add(c); }
    }
    float boxT;

    // ------------------------------------------------------------------ what goes through their heads
    void Brains(float dt)
    {
        brainT -= dt; if (brainT > 0) return; float step = .45f - brainT; brainT = .45f; bool copsHere = false; foreach (var k in cops) if (k.Able && !k.Riding) copsHere = true; var pl = G.player; bool aimed = Npcs.Drawn && pl.Aiming;
        foreach (var m in gang)
        {
            if (!m.Able || m.Riding || m.away) continue; var cop = m.Cop(40); bool seesCop = cop && !Physics.Linecast(m.Pos + Vector3.up * 1.5f, cop.Pos + Vector3.up * 1.4f, Game.GroundMask, QueryTriggerInteraction.Ignore);
            // the player points a gun at them
            if (aimed && (Npcs.Aimed == m.p || pl.Target == m.p) && D2(m.Pos, G.PlayerPos) < 22) { if (phase < Phase.Escape) Escape(); m.seenCop = Time.time; float yield_ = (m.Armed ? .22f : .55f) + (1 - m.nerve) * .35f; if (Random.value < yield_ * step * 1.6f) { m.GiveUp(); Held(); continue; } if (m.Armed && m.nerve > .45f && Random.value < step * .9f) { m.Say(CrimeLines.SHOOT); m.FightPlayer(); continue; } if (!m.Armed && Random.value < step * .5f) m.Set(CrimeMan.Act.Flee); continue; }
            // shot at or hit by the player
            if (m.p.hurtByPlayer && m.p.HurtAgo < 1.2f && m.act != CrimeMan.Act.Fight) { playerHelped = true; if (phase < Phase.Escape) Escape(); if (m.Armed && m.nerve > .3f) m.FightPlayer(); else if (Random.value < .4f) { m.GiveUp(); Held(); } else m.Set(CrimeMan.Act.Flee); continue; }
            if (m.p.hp < m.hp0 * .35f && Random.value < step * (1.1f - m.nerve) * .7f) { m.GiveUp(); continue; }
            if (!cop) foreach (var u in units) if (u.car && u.st != CrimeCar.St.Leaving && D2(u.car.transform.position, m.Pos) < 38 && !Physics.Linecast(m.Pos + Vector3.up * 1.5f, u.car.transform.position + Vector3.up * 1.3f, Game.GroundMask, QueryTriggerInteraction.Ignore)) { if (phase < Phase.Escape && !HoldOut(m)) { m.Say(CrimeLines.COPS); Escape(); } m.seenCop = Time.time; break; }
            if (cop && seesCop)
            {
                if (phase < Phase.Escape && Time.time - m.seenCop > 4) { m.Say(CrimeLines.COPS); if (!HoldOut(m)) Escape(); } m.seenCop = Time.time; float d = D2(cop.Pos, m.Pos); int against = 0, with = 0; foreach (var k in cops) if (k.Able && D2(k.Pos, m.Pos) < 30) against++; foreach (var o in gang) if (o.Able && o.Armed && D2(o.Pos, m.Pos) < 25) with++; float fear = .06f + against * .05f - with * .04f + (1 - m.nerve) * .22f + (d < 9 ? .12f : 0) + (m.p.hp < 50 ? .15f : 0); if (m.act != CrimeMan.Act.Fight && Random.value < Mathf.Max(.01f, fear) * step) { m.GiveUp(); continue; }
                if (m.Armed && (m.act != CrimeMan.Act.Fight || m.foe == null || m.foe.Dead)) { bool run = m.wantsOut && !Shooting && Random.value < .7f; if (!run && m.nerve > (Shooting ? .25f : .55f)) { m.Say(CrimeLines.SHOOT, .5f); m.Fight(cop.p); } else if (!m.wantsOut && m.act != CrimeMan.Act.Flee) m.Set(CrimeMan.Act.Flee); }
                else if (!m.Armed && !m.wantsOut && m.act != CrimeMan.Act.Flee && phase == Phase.Escape) m.Set(CrimeMan.Act.Flee);
            }
            else if (m.act == CrimeMan.Act.Fight && !m.foePlayer && (m.foe == null || m.foe.Dead) && phase == Phase.Escape) { if (!m.wantsOut) m.Set(CrimeMan.Act.Flee); else m.Stand(); }
            else if (phase == Phase.Escape && m.act == CrimeMan.Act.Stand && !m.wantsOut) m.Set(CrimeMan.Act.Flee);
            if (m.foePlayer && (G.busy || D2(m.Pos, G.PlayerPos) > 60)) { m.foePlayer = false; m.p.foe = false; m.Set(CrimeMan.Act.Flee); }
        }
        // whoever gave up and is left alone thinks again
        foreach (var m in gang) if (m.Alive && m.gaveUp && !m.cuffed && !m.arrested && !m.Down) { bool held = aimed && Npcs.Aimed == m.p && D2(m.Pos, G.PlayerPos) < 18; if (m.Cop(45) || held || reported && m.t < 45 && D2(m.Pos, G.PlayerPos) < 16) { if (m.act != CrimeMan.Act.Hands && m.act != CrimeMan.Act.Kneel) m.Set(CrimeMan.Act.Hands); var near = m.Cop(45); m.look = near ? near.transform : G.player.transform; } else if (m.t > 11) { m.gaveUp = false; m.Set(CrimeMan.Act.Flee); if (phase < Phase.Escape) Escape(); } }
    }
    // the player has one of them: somebody is bound to call
    void Held() { playerHelped = hero = true; if (!reported) { Report("A PASSER-BY HAS HIM", 1); if (reportT > 0) reportT += 2; } if (!Crime.told) { Crime.told = true; G.hud.Toast("KEEP YOUR GUN ON HIM UNTIL THE POLICE ARE THERE", new Color(.6f, .85f, 1)); } }
    // they stay and bargain (banks)
    protected virtual bool HoldOut(CrimeMan m) => false;
    public virtual void OnDead(CrimeMan m) { if (m.side == CrimeMan.Side.Crook) { dead++; if (m.p.hurtByPlayer && m.p.HurtAgo < 3) { playerHelped = true; } Services.Send("ambulance", m.p.Center, true); if (phase == Phase.Hot) Escape(); } else if (m.side == CrimeMan.Side.Cop) { want = Mathf.Min(want + 1, 4); Report("OFFICER DOWN", 3); } else Services.Send("ambulance", m.p.Center, true); }
    public void OnShot(CrimeMan m) { if (m.side == CrimeMan.Side.Crook) { if (Time.time - lastShot > 14) foreach (var k in cops) if (k.Able) { k.Say(CrimeLines.COVER); break; } lastShot = Time.time; if (!reported) Report("SHOTS FIRED", 2); G.PanicAround(m.Pos, 40, true); } }

    // ------------------------------------------------------------------ somebody sees it
    void Witnesses(float dt)
    {
        seeT -= dt; if (seeT > 0 || reported || reportT > 0) return; seeT = .7f; int calls = 0; foreach (var f in folk) if (f.act == CrimeMan.Act.Phone) calls++; if (calls > 0 || hotT < 1) return; foreach (var q in Ped.all) { if (!q || q.Dead || !q.Civilian || q.Down || q.mind != null && q.mind.job != Job.Film || CrimeMan.Of(q) || q.who != null && q.who.Close) continue; float d = D2(q.transform.position, pos); if (d > 32 || d < 3 || Random.value > .14f || Physics.Linecast(q.transform.position + Vector3.up * 1.6f, pos + Vector3.up * 1.4f, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; var m = CrimeMan.Take(this, CrimeMan.Side.Folk, q); m.Set(CrimeMan.Act.Phone); return; }
        if (hotT > 25 && Loose > 0 && Random.value < .03f) Report("SUSPICIOUS BEHAVIOUR", 1);
    }
    // the police hear about it: a car or more is on its way a moment later
    public void Report(string reason, int cars_)
    {
        want = Mathf.Clamp(Mathf.Max(want, cars_), 1, 4); if (reported) { if (units.Count + Coming < want && reportT <= 0) reportT = Random.Range(3f, 7f); return; } reported = true; why = reason; reportT = forced ? .6f : Random.Range(2.5f, 6f);
    }
    int Coming, tries; void Dispatch() { if (phase == Phase.Over || ++tries > 12) return; int n = want - units.Count; if (n <= 0 || Crime.Units >= Crime.MAXCARS) return; var u = CrimeCar.Send(this, false); if (u != null) { units.Add(u); if (units.Count == 1) Crime.Dispatched(this); } if (want > units.Count) reportT = Random.Range(2f, 5f); }

    // ------------------------------------------------------------------ the end
    public void Finish() { if (phase == Phase.Over) return; phase = Phase.Over; endT = 0; stack.Clear(); Crime.Ended(this); if (place != null && taken > 0 && !place.Street) { place.cooldown = Mathf.Max(place.cooldown, 210); } }
    void OverTick(float dt)
    {
        endT += dt; foreach (var f in folk.ToArray()) if (f && f.act != CrimeMan.Act.Phone && endT > 3) f.Release(); bool busy = false; foreach (var u in units) if (!u.done && endT < 190) busy = true; foreach (var m in gang) if (m && m.Alive && !m.away && m.gaveUp && !m.arrested) busy = busy && endT < 60;
        foreach (var m in gang.ToArray()) { if (!m || !m.p) continue; if (m.away && (m.Riding ? Hidden(m.Pos, 120) : Hidden(m.Pos, 40))) Gone(m); else if (m.away && !m.Riding && m.act != CrimeMan.Act.Flee) m.Release(true); }
        if (!busy && endT > 4 || endT > 200) { foreach (var m in gang) if (m && !m.away && !m.arrested && m.Alive && !Hidden(m.Pos, 50)) { if (endT < 120) return; } done = true; Remove(); }
    }
    static bool Hidden(Vector3 p, float far) => !G.cam || !G.ServiceInView(p) && D2(p, G.PlayerPos) > far;
    void Gone(CrimeMan m) { var c = m.p.rideCar; if (c && c == getaway) { foreach (var o in gang) if (o && o != m && o.p && o.p.rideCar == c) Object.Destroy(o.gameObject); getaway = null; Drop(c); } if (m) Object.Destroy(m.gameObject); }
    protected static void Drop(Car c) { if (!c || c.playerDriven || c.owned) return; Car.all.Remove(c); Object.Destroy(c.gameObject); }
    // everything that belongs to it goes (somebody nobody looks at disappears, the others become passers-by)
    public virtual void Remove()
    {
        phase = Phase.Over; done = true; foreach (var u in units) u.Remove(false); units.Clear(); foreach (var m in gang) if (m && m.p) { if (m.p.Dead) Object.Destroy(m); else if (m.arrested || m.Riding || Hidden(m.Pos, 30)) { if (!m.Riding || m.p.rideCar) Object.Destroy(m.gameObject); } else m.Release(true); } foreach (var m in folk) if (m) m.Release(); foreach (var m in cops) if (m && m.p) { if (m.p.Dead) Object.Destroy(m); else if (Hidden(m.Pos, 30) || m.Riding) Object.Destroy(m.gameObject); else m.Release(); }
        foreach (var c in cars) if (c && !c.playerDriven && !c.owned && !c.dead) { if (Hidden(c.transform.position, 40)) Drop(c); else if (!c.ai) c.handbrake = true; } if (getaway && !cars.Contains(getaway) && !getaway.playerDriven && !getaway.dead && getaway.ai && Hidden(getaway.transform.position, 60)) Drop(getaway); gang.Clear(); folk.Clear(); cops.Clear(); cars.Clear(); getaway = null;
    }

    // ------------------------------------------------------------------ places out of sight
    // a spot on a sidewalk near a point that the player cannot see, r0 to r1 metres away from it
    protected static bool Hide(Vector3 at, float r0, float r1, out Vector3 p) { p = at; Vector3 any = at; bool ok = false; for (int i = 0; i < 24; i++) { var q = at + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * Random.Range(r0, r1); if (!World.SnapToWalk(q, 14, out int w, out float s)) continue; q = World.walks[w].Eval(s, out _); q.y = World.CURB; if (Crime.Seen(q)) { continue; } any = q; ok = true; if (D2(q, G.PlayerPos) > 35) break; } if (ok) p = any; return ok; }
    // a car for them at the kerb
    protected Car ParkedCar(Vector3 nearTo, CarType type, Color col, float r0, float r1, bool hidden)
    {
        var l = new List<(float d, int e)>(); foreach (int i in World.EdgesNear(nearTo, r1 + 20)) { var e = World.edges[i]; if (!ServiceRoute.Kerb(e) || e.cls > 4 || e.len < 6) continue; float x0 = Mathf.Clamp(Vector3.Dot(Flat(nearTo - e.pa), e.dir), 0, e.len), d0 = D2(e.At(x0) + e.right * e.halfW, nearTo); if (d0 < r1) l.Add((r0 > 30 ? Mathf.Abs(d0 - Mathf.Lerp(r0, r1, Random.value)) : d0, i)); } l.Sort((x, y) => x.d.CompareTo(y.d));
        int best = -1, n = 0; float bt = 0; foreach (var (_, i) in l) { if (++n > 36 || best >= 0) break; var e = World.edges[i]; foreach (var (a, b) in ServiceRoute.Spots(i, false)) { float x = Mathf.Clamp(Vector3.Dot(Flat(nearTo - e.pa), e.dir), a, b); var q = e.At(x) + e.right * ServiceRoute.KerbOff(e, 1); float d = D2(q, nearTo); if (d < r0 || d > r1 || hidden && Crime.Seen(q)) continue; bool free = true; foreach (var c in Car.all) if (c && (c.transform.position - q).sqrMagnitude < 49) { free = false; break; } if (free) { best = i; bt = x; break; } } }
        if (best < 0) return null; var E = World.edges[best]; var p = E.At(bt) + E.right * ServiceRoute.KerbOff(E, 1) + Vector3.up * .25f; var car = Car.Spawn(type, p, Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg, col); car.handbrake = true; var ai = car.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, best, E.lanes - 1, 12); ai.mode = CarAI.Mode.Goto; ai.arrived = ai.parked = true; cars.Add(car); return car;
    }
}
