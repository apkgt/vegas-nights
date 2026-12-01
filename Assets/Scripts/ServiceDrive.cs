using System.Collections.Generic;
using UnityEngine;

// Cars with somewhere to go: taxis, ambulances, fire trucks, patrol cars on a call, or anybody else's ride. They drive an exact line over
// the real roads (ServiceRoute), stop at red, keep their distance, go round what stands in the way and pull up at the kerb. With a siren
// they are faster and take whatever gap there is while everybody else makes room.
//   ai.Goto(target, urgent, done)   drive there (again while driving: the new target); false = no road leads there
//   ai.PullOver(done)               stop at the next good place at the kerb     ai.Cruise()   back to ordinary traffic
//   ai.RouteLeft, ai.Eta            metres and seconds to go                    ai.Jam        seconds without getting anywhere
//   ai.Quote(target, ...)           how long it would take, without going       ai.AtKerb     it stands at the kerb, parallel to it, where one may
public partial class CarAI
{
    public static readonly List<CarAI> sirens = new List<CarAI>();
    public Vector3 goal; public bool urgent, arrived; System.Action<CarAI> onArrive; ServiceTrack trk; public Car Car => car ? car : car = GetComponent<Car>();
    int ti, backs, again; float stall, takenT, widen, sMe, latNow, latWant, latT, jamT, jamS, jam, hopT, pullT, offT, endT, waitT, backT, turnT, avoidT, wb = 2.8f, rearZ = -1.4f, lockDeg = 36, outThr, outSteer; bool outHold, dims, heavy, holdRed; readonly List<int> pre = new List<int>(); readonly HashSet<int> avoid = new HashSet<int>();
    struct Obs { public Car c; public float s, lat, hw, hl, va, vl; public bool still; }
    readonly List<Obs> obs = new List<Obs>();
    public bool Going => mode == Mode.Goto && trk != null && !arrived; public float RouteLeft => trk == null ? 0 : Mathf.Max(0, trk.end - sMe); public float Jam => jam; public bool AtRed => holdRed;
    public float Eta => Going ? RouteLeft / (urgent ? 13f : 8.5f) + (holdRed ? 8 : 0) : 0;
    // where it will stop: at the kerb, facing along the street
    public Vector3 KerbPoint => trk == null ? transform.position : trk.At(trk.end); public Vector3 KerbDir => trk == null ? transform.forward : trk.d[Mathf.Clamp((int)trk.end, 0, trk.n - 1)];
    public ServiceTrack Track => trk;
    // how it stands now: beside the kerb, parallel to it, in a place where one may stop
    public float KerbGap { get { if (edge < 0 || edge >= World.edges.Count || !Car) return 99; var E = World.edges[edge]; return Mathf.Abs(ServiceRoute.KerbOff(E, car.halfWidth) - Vector3.Dot(Flat(transform.position - E.pa), E.right)); } }
    public bool AtKerb { get { if (KerbGap > .8f) return false; var E = World.edges[edge]; float t = Vector3.Dot(Flat(transform.position - E.pa), E.dir); if (Vector3.Angle(Flat(transform.forward), E.dir) > 9) return false; return ServiceRoute.MayStop(edge, t, 1.5f) || t < 1 && Behind(E, t) || t > E.len - 1 && Beyond(E, t); } }
    static bool Behind(REdge E, float t) { foreach (int i in World.EdgesNear(E.pa, 3)) { var p = World.edges[i]; if (p.b == E.a && p.traffic && Vector3.Dot(p.dir, E.dir) > .98f && ServiceRoute.MayStop(i, p.len + t, 1.5f)) return true; } return false; }
    static bool Beyond(REdge E, float t) { foreach (int i in World.outEdges[E.b]) { var p = World.edges[i]; if (p.traffic && Vector3.Dot(p.dir, E.dir) > .98f && ServiceRoute.MayStop(i, t - E.len, 1.5f)) return true; } return false; }

    void Dims()
    {
        if (dims) return; dims = true; Transform f = transform.Find("Wheel_FL"), b = transform.Find("Wheel_RL"); if (f && b && f.localPosition.z - b.localPosition.z > 1) { wb = f.localPosition.z - b.localPosition.z; rearZ = b.localPosition.z; } else { wb = Car.halfLength * 1.2f; rearZ = -wb * .5f; }
        heavy = Car.type == CarType.FireTruck || Car.type == CarType.Truck; lockDeg = Car.type == CarType.Sport ? 33 : Car.type == CarType.Roadster ? 34 : Car.type == CarType.Truck ? 32 : Car.type == CarType.FireTruck || Car.type == CarType.Sedan || Car.type == CarType.Taxi ? 36 : 35;
    }
    public bool Goto(Vector3 target, bool fast = false, System.Action<CarAI> done = null)
    {
        if (!Car || Car.dead) return false; Car.ai = this; bool still = Car.rb.linearVelocity.magnitude < .6f; if (!FindRoute(target, fast)) return false;
        bool same = mode == Mode.Goto && !arrived; goal = target; urgent = fast; onArrive = done; arrived = false; parked = false; mode = Mode.Goto; deadEndT = 0; fleeT = 0; honk = 0; stuck = blocked = rev = 0; waiting = holdRed = false; around = null; endT = waitT = offT = 0; if (!same) { jam = jamT = 0; backs = again = 0; avoid.Clear(); } jamS = takenT = 0; pullT = still && !fast ? 3 : 0; car.handbrake = false;
        if (fast && car.siren) { if (!sirens.Contains(this)) sirens.Add(this); } else sirens.Remove(this); return true;
    }
    // change of pace on the way
    public void Hurry(bool on) { if (!Going || on == urgent) return; var t = goal; var d = onArrive; float j = jam; if (Goto(t, on, d)) { jam = j; pullT = 0; } }
    void EndGoto() { sirens.Remove(this); trk = null; arrived = urgent = holdRed = false; onArrive = null; outThr = outSteer = 0; }
    // join ordinary traffic from where it is
    public void Cruise(float speed = 13)
    {
        if (!Car) return; Vector3 pos = transform.position, fwd = Flat(transform.forward).normalized; int e = StartEdge(pos, fwd); EndGoto(); mode = Mode.Traffic; parked = false; deadEndT = 0; car.handbrake = false; cruise = speed; around = null; if (e < 0) { if (edge < 0) { parked = true; return; } e = edge; }
        edge = e; var E = World.edges[e]; float x = Vector3.Dot(Flat(pos - E.pa), E.right), bd = 1e9f; lane = 0; for (int k = 0; k < E.lanes; k++) { float q = Mathf.Abs(E.LaneOffset(k) - x); if (q < bd) { bd = q; lane = k; } }
        shift = Mathf.Clamp(x - E.LaneOffset(lane), -3, 3); next = PickNext(edge, null);
    }
    // how many seconds until it could stop there, and how far from it (metres to walk); false: no way, or only a place far off
    public bool Quote(Vector3 target, out float secs, out float walk)
    {
        secs = 999; walk = 999; if (!Car || car.dead) return false; if (!Way(target, false, -1, out var path, out _, out _, out _, out bool full) || !full) return false; secs = ServiceRoute.cost; walk = ServiceRoute.walk; return true;
    }
    // stop at the next good place at the kerb; now: at the side of the road as soon as it can, wherever that is
    public void PullOver(System.Action<CarAI> done = null, bool now = false)
    {
        if (!now) { float b = Mathf.Max(0, Car.Speed), far = b * b / 7 + 24; var at = Going ? trk.At(Mathf.Min(trk.end, sMe + far)) : transform.position + Flat(transform.forward).normalized * far; if (Goto(at, false, done)) return; }
        float v = Mathf.Max(0, Car.Speed), need = v * v / 5f + 8; if (trk == null || mode != Mode.Goto) { var f = transform.position + Flat(transform.forward).normalized * need; if (!Goto(f, false, done)) { parked = true; arrived = true; done?.Invoke(this); return; } }
        onArrive = done; arrived = false; float stop = Mathf.Min(trk.end, sMe + need); int si = Mathf.Clamp((int)stop, 1, trk.n - 1); trk.end = stop; for (int i = si; i < trk.n; i++) trk.v[i] = 0; for (int i = si - 1; i >= 0; i--) trk.v[i] = Mathf.Min(trk.v[i], Mathf.Sqrt(trk.v[i + 1] * trk.v[i + 1] + 5)); latWant = Mathf.Max(0, trk.hi[si]); latT = 99;
    }
    // the road edge it is on: the one it drives already, else the closest one that points the way the car does
    int StartEdge(Vector3 pos, Vector3 fwd)
    {
        if (edge >= 0 && edge < World.edges.Count) { var e = World.edges[edge]; float t = Vector3.Dot(Flat(pos - e.pa), e.dir); var q = e.pa + e.dir * Mathf.Clamp(t, 0, e.len); if (e.traffic && t > -6 && t < e.len + 6 && Vector3.Distance(Flat(q), Flat(pos)) < e.halfW + 3 && Vector3.Dot(e.dir, fwd) > .35f && Mathf.Abs(e.At(t).y - pos.y) < 3) return edge; }
        for (float r = 40; r < 900; r *= 2.6f)
        {
            int best = -1; float bs = 1e9f; foreach (int i in World.EdgesNear(pos, r)) { var e = World.edges[i]; if (!e.traffic || e.len < .5f) continue; float t = Mathf.Clamp(Vector3.Dot(Flat(pos - e.pa), e.dir), 0, e.len); var q = e.At(t); float d = Vector3.Distance(Flat(q), Flat(pos)); if (d > r || Mathf.Abs(q.y - pos.y) > 3) continue; float s = Mathf.Max(0, d - e.halfW) + d * .12f + (1 - Vector3.Dot(e.dir, fwd)) * 8 + (e.cls == 6 ? 1.5f : 0); if (s < bs) { bs = s; best = i; } }
            if (best >= 0) return best;
        }
        return -1;
    }
    bool FindRoute(Vector3 target, bool fast, int forced = -1)
    {
        if (!Way(target, fast, forced, out var path, out float t0, out float x0, out float tEnd, out _)) return false;
        trk = ServiceTrack.Build(path, t0, x0, tEnd, car.halfWidth, car.halfLength, Mathf.Clamp(wb * 1.35f, 4, 8), heavy ? 2.2f : fast ? car.type == CarType.Ambulance ? 3.0f : 3.8f : 2.5f, heavy ? 2.2f : fast ? 3.2f : 2.3f, heavy ? 20 : car.type == CarType.Ambulance ? 26 : fast ? 32 : 29, fast, Parks(fast)); ti = 0; sMe = 0; latNow = latWant = 0; latT = 0; jamS = 0; return true;
    }
    // emergency vehicles stop right at the scene, everybody else at a proper place
    bool Parks(bool fast) => !(fast && car.siren);
    bool Way(Vector3 target, bool fast, int forced, out List<int> path, out float t0, out float x0, out float tEnd, out bool full)
    {
        path = null; t0 = x0 = tEnd = 0; full = false; Dims(); Vector3 pos = transform.position, fwd = Flat(transform.forward).normalized; float sp = Mathf.Max(0, car.Speed); int e0 = forced >= 0 ? forced : StartEdge(pos, fwd); if (e0 < 0) return false; var E0 = World.edges[e0];
        t0 = Mathf.Clamp(Vector3.Dot(Flat(pos - E0.pa), E0.dir), 0, E0.len); x0 = Mathf.Clamp(Vector3.Dot(Flat(pos - E0.pa), E0.right), -25, 25); float need = sp * sp / 7 + (sp > 1 ? 6 : 0), have = E0.len - t0; pre.Clear(); pre.Add(e0);
        for (int g = 0; have < need && g < 40; g++) { int nx = Following(pre[pre.Count - 1]); if (nx < 0 || pre.Contains(nx)) break; pre.Add(nx); have += World.edges[nx].len; }
        path = ServiceRoute.Plan(pre, t0, need, target, avoid, out tEnd, out full, Parks(fast), x0, car); return path != null;
    }
    int Following(int e)
    {
        if (trk != null) { int i = trk.edges.IndexOf(e); if (i >= 0 && i + 1 < trk.edges.Count) return trk.edges[i + 1]; } else if (e == edge && next >= 0) return next;
        int best = -1; float ba = 1e9f; var E = World.edges[e]; foreach (int o in World.outEdges[E.b]) { var O = World.edges[o]; if (!O.traffic || O.b == E.a) continue; float a = Vector3.Angle(E.dir, O.dir) - (O.road == E.road ? 20 : 0); if (a < ba) { ba = a; best = o; } } return best;
    }
    void Arrive() { arrived = true; parked = true; waiting = holdRed = false; sirens.Remove(this); car.throttle = 0; car.steer = 0; car.brakeHold = true; outThr = 0; outHold = true; var cb = onArrive; onArrive = null; cb?.Invoke(this); }
    void Out(float thr, float steer, bool hold) { car.throttle = outThr = thr; car.steer = outSteer = steer; car.brakeHold = outHold = hold; car.handbrake = false; }
    // a passenger's menus must not touch the pedals
    void LateUpdate() { if (mode != Mode.Goto || !car || car.playerDriven || car.dead || !Game.I || !Game.I.player || Game.I.player.car != car) return; car.throttle = parked ? 0 : outThr; car.brakeHold = parked || outHold; }
    void OnDestroy() { sirens.Remove(this); }

    // ------------------------------------------------------------------ signals: a siren coming turns its own light green and the others red
    static int Light(REdge e) { if (e.sig >= 0) foreach (var s in sirens) { if (!s) continue; int l = s.Preempt(e); if (l >= 0) return l; } return World.Signal(e); }
    int Preempt(REdge e)
    {
        if (trk == null) return -1; foreach (var (ss, ee) in trk.stops) { float st = ss - sMe; if (st < -28) continue; if (st > 115) break; var m = World.edges[ee]; if (m.sig != e.sig) continue; return ReferenceEquals(e, m) || Vector3.Dot(e.dir, m.dir) > .7f ? 0 : 2; }
        return -1;
    }

    // ------------------------------------------------------------------ driving
    void GotoStep(float dt)
    {
        var tr = trk; if (tr == null) { Out(0, 0, true); return; }
        // the door first: somebody is still getting in
        var rider = Game.I.player; if (rider && rider.car == car) { var bd = Boarding.Of(rider.body); if (bd && bd.Entering) { Out(0, 0, true); waiting = false; return; } }
        Vector3 pos = transform.position, fwd = Flat(transform.forward).normalized; float sp = car.Speed, asp = Mathf.Abs(sp); ti = tr.Near(pos, ti, 3, 10); Vector3 d = tr.d[ti], r = new Vector3(d.z, 0, -d.x), rel = Flat(pos - tr.p[ti]); sMe = ti + Vector3.Dot(rel, d); float off = Vector3.Dot(rel, r), left = tr.end - sMe;
        edge = tr.e[ti]; next = tr.k[ti] + 1 < tr.edges.Count ? tr.edges[tr.k[ti] + 1] : -1; lane = World.edges[edge].lanes - 1; if (avoid.Count > 0) { avoidT -= dt; if (avoidT <= 0) avoid.Clear(); }
        // lost the line (pushed off, spun round): find a new one
        bool lost = Mathf.Abs(off - latNow) > 13 || Vector3.Dot(rel, rel) > 300 || Vector3.Dot(fwd, d) < -.25f && turnT <= 0; offT = lost ? offT + dt : 0; if (turnT > 0) turnT -= dt; if (offT > 1.6f) { offT = 0; if (FindRoute(goal, urgent)) return; }
        float vt = Mathf.Min(tr.v[ti], tr.v[Mathf.Min(tr.n - 1, ti + 1 + (int)(asp * .12f))]); if (tr.park && left < 4) vt = 4; float short_ = tr.park ? .35f : .5f; vt = left > short_ ? Mathf.Min(vt, .35f + Mathf.Sqrt(2 * 2.2f * (left - short_))) : 0; waiting = holdRed = false;
        bool loud = urgent && sirens.Contains(this);      // with a siren: slow at red, then go
        foreach (var (ss, ee) in tr.stops)
        {
            float st = ss - sMe - car.halfLength; if (st < -2.5f || st > 60) continue; var S = World.edges[ee]; int sg = loud ? World.Signal(S) : Light(S);
            if (loud) { if (sg == 2) vt = Mathf.Min(vt, Mathf.Sqrt(49 + 7 * Mathf.Max(0, st))); } else if (sg == 2 || sg == 1 && !urgent && st > sp * sp / 8f) { vt = Mathf.Min(vt, Mathf.Max(0, st * .5f)); if (st < 45) holdRed = true; }
        }
        if (holdRed && asp < 3) waiting = true; float vFree = vt;
        // everybody else on the road, measured along the line
        float reach = Mathf.Clamp(16 + sp * sp / 7f + asp, 32, 85); obs.Clear(); float nearGap = 99; bool still = false, wedge = false; int ahead = (int)reach + 4; float behind = 99;
        foreach (var o in Car.all)
        {
            if (!o || o == car) continue; Vector3 q = o.transform.position - pos; if (q.x > reach || q.x < -reach || q.z > reach || q.z < -reach || q.y > 4 || q.y < -4) continue;
            int j = tr.Near(o.transform.position, ti, 14, ahead); Vector3 dj = tr.d[j], rj = new Vector3(dj.z, 0, -dj.x), qr = Flat(o.transform.position - tr.p[j]); float lat = Vector3.Dot(qr, rj); if (lat > 20 || lat < -20) continue;
            float so = j + Vector3.Dot(qr, dj) - sMe, across = Mathf.Abs(Vector3.Dot(o.transform.forward, rj)), hw = Mathf.Lerp(o.halfWidth, o.halfLength, across), hl = Mathf.Lerp(o.halfLength, o.halfWidth, across); Vector3 ov = o.rb ? o.rb.linearVelocity : Vector3.zero; float va = Vector3.Dot(ov, dj), vl = Vector3.Dot(ov, rj);
            var b = new Obs { c = o, s = so, lat = lat, hw = hw, hl = hl, va = va, vl = vl, still = Mathf.Abs(va) + Mathf.Abs(vl) < 1 && (o.dead || o.display || !o.ai && !o.playerDriven || o.ai && o.ai.parked || jam > 10 && !(o.ai && o.ai.waiting) || stall > 2.5f && so > 0 && so < car.halfLength + hl + 8) }; obs.Add(b);
            // beside us where the line is about to go: let it by first
            if (!urgent && va > 1.5f && so < car.halfLength + hl + 2 && so > -car.halfLength - hl - 1 - Mathf.Max(0, va - sp) && Mathf.Abs(lat - off) > car.halfWidth + hw - .1f) { int z = Mathf.Min(tr.n - 1, ti + 5 + (int)(asp * .9f)); if (Mathf.Abs(Vector3.Dot(Flat(o.transform.position - tr.p[z]), new Vector3(tr.d[z].z, 0, -tr.d[z].x))) < car.halfWidth + hw + .2f && (so > -1.5f || va > sp + .5f)) vt = Mathf.Min(vt, Mathf.Max(2, Mathf.Min(va, sp) - 1.6f)); }
            float gap = so - car.halfLength - hl; if (so < 0) { if (-so - car.halfLength - hl < behind && Mathf.Abs(lat - off) < car.halfWidth + hw) behind = -so - car.halfLength - hl; continue; }
            if (gap > -2.5f && gap < reach && Mathf.Abs(lat - latNow) < car.halfWidth + hw + (b.still ? .3f : .42f))
            {
                float os = Mathf.Max(0, va), room = b.still && left > 22 ? 6 : 2.2f, safe = Mathf.Max(0, gap - room - Mathf.Max(0, sp - os) * .25f); vt = Mathf.Min(vt, Mathf.Sqrt(os * os + 2 * (urgent ? 4.6f : 4) * safe)); if (gap < room + .2f) vt = Mathf.Min(vt, os * .8f); if (gap < nearGap) { nearGap = gap; still = b.still; } if (so < 15 && o.ai && o.ai.waiting && asp < 3 && !urgent) waiting = true;
            }
            else if (gap > -1 && gap < 3 && Mathf.Abs(lat - off) < car.halfWidth + hw + .12f) { vt = Mathf.Min(vt, gap < .5f ? 0 : 1.5f); if (gap < .5f) wedge = true; nearGap = Mathf.Min(nearGap, gap); }      // swinging out: not yet clear of it
            else if (urgent && gap > -4 && gap < 14 && va > -1 && Mathf.Abs(lat - latNow) < car.halfWidth + hw + 1.1f) vt = Mathf.Min(vt, Mathf.Max(6.5f, va + 7));      // close past somebody: not too fast
            else if (across > .55f && so < 8 + asp * 1.6f + 6 && Mathf.Abs(lat) < 17 && !waiting)
            {
                // about to cross in front: the car on the right goes first, and whoever is faster is not cut off
                float w = car.halfWidth + hw + .45f, rl = lat - latNow; if (rl * vl > -1.5f) continue; float tO = (Mathf.Abs(rl) - w) / Mathf.Abs(vl), tM = gap / Mathf.Max(2.5f, sp); bool go = urgent && Mathf.Abs(rl) > 9; if (!go && tO < 2.6f && Mathf.Abs(tO - tM) < 1.5f && (rl > 0 || tO < tM - .3f || urgent) && gap > .5f) vt = Mathf.Min(vt, Mathf.Sqrt(2 * 3.6f * Mathf.Max(0, gap - 1.8f)));
            }
        }
        // people on the road
        Vector3 path = Flat(tr.At(sMe + Mathf.Max(7, asp * .8f), latNow) - pos); path = path.sqrMagnitude > 1 ? path.normalized : fwd; float see = 9 + asp * 1.1f + sp * sp / 11f; bool person = false;
        foreach (var p in Ped.all)
        {
            if (!p || p.Dead && p.transform.position.y < -5) continue; Vector3 q = p.transform.position - pos; if (q.x > see || q.x < -see || q.z > see || q.z < -see || q.y > 3 || q.y < -3) continue; bool down = p.st == Ped.State.Knocked || p.Dead; if (!p.InRoad && !down && p.st != Ped.State.Panic) continue; q.y = 0;
            float ah = Vector3.Dot(q, fwd); if (ah < 0 || ah > see) continue; Vector3 ax = Vector3.Lerp(fwd, path, Mathf.Clamp01((ah - 4) / 14f)).normalized; float lat = Mathf.Abs(q.x * ax.z - q.z * ax.x); if (lat < car.halfWidth + (down ? .9f : 1.5f)) { vt = Mathf.Min(vt, Mathf.Sqrt(2 * 4.8f * Mathf.Max(0, ah - car.halfLength - 2.2f))); person = true; }
        }
        var pl = Game.I.player; if (pl && !pl.InCar) { Vector3 q = pl.transform.position - pos; float ah = Vector3.Dot(q, fwd), lat = Mathf.Abs(Vector3.Dot(q, new Vector3(fwd.z, 0, -fwd.x))); if (ah > 0 && ah < 8 + asp * 1.6f && lat < car.halfWidth + .9f && Mathf.Abs(q.y) < 3) { vt = Mathf.Min(vt, Mathf.Sqrt(2 * 4.2f * Mathf.Max(0, ah - car.halfLength - 1.8f))); person = true; } }
        // pulling out: let others pass first
        if (pullT > 0) { pullT -= dt; foreach (var b in obs) if (b.s < 3 && b.s > -26 && b.va > 3 && b.lat > -3.2f && b.lat < 2.5f && b.s + b.va * 1.8f > -5) { Out(0, 0, true); return; } }
        latT -= dt; if (latT <= 0) { latT = .13f; PickDodge(vFree, asp, left, still && nearGap < 45); } latNow = Mathf.MoveTowards(latNow, latWant, Mathf.Clamp(.22f * asp + (stall > .5f ? .8f : .2f), .2f, urgent ? 2.8f : 1.9f) * dt);
        if (Mathf.Abs(latNow - off) > 1.2f) vt = Mathf.Min(vt, Mathf.Max(5, asp * .97f)); if (latNow < tr.lo[ti] - .5f) vt = Mathf.Min(vt, 12);
        // steer at a point ahead of the rear axle
        float Ld = Mathf.Clamp(3.4f + .5f * asp, Mathf.Max(4.2f, wb * 1.15f), 24); Vector3 rear = pos + fwd * rearZ, to = Flat(tr.At(sMe + rearZ + Ld, latNow) - rear); float ld = Mathf.Max(2, to.magnitude), al = Vector3.SignedAngle(fwd, to, Vector3.up), delta = Mathf.Abs(al) > 85 ? Mathf.Sign(al) * 60 : Mathf.Atan2(2 * wb * Mathf.Sin(al * Mathf.Deg2Rad), ld) * Mathf.Rad2Deg, steer = Mathf.Clamp(delta / (lockDeg * Mathf.Lerp(1, .2f, Mathf.Clamp01(asp / 42f))), -1, 1); if (Mathf.Abs(al) > 32) vt = Mathf.Min(vt, 3.4f);
        // there
        bool stopped = asp < .5f; if (left < 1.1f && stopped || left < -2 && asp < 2) { Arrive(); return; }
        if (left < 16 && stopped && vt < .7f && !holdRed)
        {
            // something is in the way just before it: fine if it stands well at the kerb, else another place
            endT += dt; if (!tr.park ? endT > (left < 7 ? 1.2f : 3) : endT > 1 && left < 2.2f || endT > 3.5f && !waiting && AtKerb || endT > 50) { Arrive(); return; } if (tr.park && endT > 7 && !waiting && again < 4) { again++; endT = 0; if (FindRoute(goal, urgent)) return; }
        }
        else endT = 0;
        if (tr.park && left < 42 && left > 3)
        {
            bool taken = false; foreach (var b in obs) if (b.still && b.c != car && Mathf.Abs(b.s - left) < car.halfLength + b.hl + .5f && Mathf.Abs(b.lat) < car.halfWidth + b.hw + .1f) taken = true; takenT = taken ? takenT + dt : 0; if (takenT > .5f && again < 4) { again++; takenT = 0; if (FindRoute(goal, urgent)) return; }
        }
        // backing out of a tight spot
        if (widen > 0) widen -= dt; stall = asp < .4f && rev <= 0 && !holdRed && !person && nearGap < (still ? 8 : 4.5f) && (!waiting || urgent) ? stall + dt : Mathf.Max(0, stall - dt * (asp > 1 ? 1.5f : 0)); if (stall > (urgent ? 4 : 9) && rev <= 0) { stall = 2.6f; widen = 9; backs++; backT = 16; if (behind > 2.6f) { rev = Mathf.Clamp(behind * .5f, 1.2f, 2.2f); revSteer = 0; } }
        if (rev > 0) { rev -= dt; if (behind < .8f) rev = 0; Out(-.75f, revSteer, false); return; } backT -= dt; if (backT <= 0) backs = 0;
        if ((vt > 1.5f || wedge) && asp < .5f && !person) { blocked += dt; if (blocked > (wedge ? 1.2f : 1.9f)) { blocked = 0; if (behind > 2.2f) { rev = 1.5f; revSteer = -steer; } backs++; backT = 16; } } else blocked = Mathf.Max(0, blocked - dt);
        Unjam(dt, tr, left, person); if (trk != tr) return;
        if (!waiting && !holdRed && stopped && nearGap < 4) { waitT += dt; if (waitT > 6) { waitT = 0; Sfx.At(Sfx.Honk, pos + Vector3.up, .8f, Random.Range(.95f, 1.05f), 90); } } else waitT = Mathf.Max(0, waitT - dt * .5f);
        float err = vt - sp; Out(Mathf.Clamp(err * (err < 0 ? .5f : .35f), -1, urgent || heavy ? 1 : asp < 9 ? .85f : .66f), steer, vt < .5f && sp < 1.5f);
    }
    // which way past what is ahead: every sideways position there is room for, judged by what is in it
    void PickDodge(float v, float asp, float left, bool still)
    {
        var tr = trk; if (!urgent && !still && latWant == 0 && Mathf.Abs(latNow) < .05f) return; int a = ti, z = Mathf.Min(tr.n - 1, ti + 14); bool held = still || stall > 1 || widen > 0; float lo = -9, hi = 9, opp = -9; for (int i = a; i <= z; i += 2) { lo = Mathf.Max(lo, tr.lo[i]); hi = Mathf.Min(hi, tr.hi[i]); opp = Mathf.Max(opp, tr.opp[i]); }
        if (left < 26) { lo = Mathf.Max(lo, -1.2f); opp = lo; hi = Mathf.Min(hi, .2f); if (!still) { latWant = 0; return; } } lo = Mathf.Min(lo, 0); hi = Mathf.Max(hi, 0); opp = Mathf.Min(opp, lo); bool wide = urgent && car.siren || jam > 7 || stall > 1.2f; float own = lo; if (held) { lo = Mathf.Min(lo, -2.7f); opp = Mathf.Min(opp, lo); hi = Mathf.Max(hi, widen > 0 ? 1.8f : .7f); if (widen > 0) { lo -= .8f; opp -= .8f; } } float from = wide ? opp : lo, best = 0, bc = 1e9f, cur = 1e9f; v = Mathf.Max(v, 5);
        for (float D = from; D <= hi + .01f; D += .4f) { float q = Mathf.Abs(D) < .2f ? 0 : D, c = DodgeCost(q, v, asp, own); if (c < bc) { bc = c; best = q; } if (Mathf.Abs(q - latWant) < .21f) cur = Mathf.Min(cur, c); } { float c = DodgeCost(0, v, asp, own); if (c < bc) { bc = c; best = 0; } if (Mathf.Abs(latWant) < .21f) cur = Mathf.Min(cur, c); }
        if (bc < cur - .35f) latWant = best;
    }
    float DodgeCost(float D, float v, float asp, float lo)
    {
        float c = Mathf.Abs(D) * .3f + Mathf.Abs(D - latNow) * .22f + (D < lo - .05f ? 2.2f : 0);
        foreach (var o in obs)
        {
            float over = car.halfWidth + o.hw + (o.still ? .4f : .5f) - Mathf.Abs(o.lat - D); if (over <= 0) continue; float end = car.halfLength + o.hl;
            if (o.s > -end - 2 && o.s < end + 1.5f && Mathf.Abs(D - latNow) > .5f) { c += 12; continue; }                       // right next to us
            if (o.s < 0) { if (o.va > asp + 1 && o.s > -14 && Mathf.Abs(D - latNow) > .8f) c += 6; continue; }                   // somebody is passing
            if (o.s > 85) continue; if (o.va < -1) { float t = (o.s - end) / (asp + -o.va + .5f); if (t < 5.5f) c += 15 - t * 1.2f; continue; }      // oncoming
            float slow = 1 - Mathf.Clamp01(Mathf.Max(0, o.va) / v); if (o.still) slow = 1; else if (!urgent) slow *= .4f; if (slow > .12f) c += (2.5f + 7 * (1 - Mathf.Clamp01((o.s - end) / 48f))) * slow * Mathf.Clamp01(over * 2.5f + .3f);
        }
        return c;
    }
    // no way through: turn round, or, while nobody is looking, be a bit further on
    void Unjam(float dt, ServiceTrack tr, float left, bool person)
    {
        jamT += dt; if (jamT >= 2) { float prog = sMe - jamS; jam = prog > 2.5f ? Mathf.Max(0, jam - 5) : holdRed || waiting ? jam : jam + jamT; jamS = sMe; jamT = 0; } hopT -= dt;
        if (backs >= 3 && jam > 6 || jam > 20 && hopT <= 0 && !person)
        {
            var E = World.edges[edge]; backs = 0; hopT = 14; if (E.rev >= 0 && World.edges[E.rev].traffic && left > 30) { avoid.Add(edge); for (int i = tr.k[ti]; i < Mathf.Min(tr.edges.Count, tr.k[ti] + 4); i++) avoid.Add(tr.edges[i]); avoidT = 45; var keep = trk; if (FindRoute(goal, urgent, E.rev)) { turnT = 9; return; } trk = keep; }
        }
        if (jam > 13 && left > 24 && hopT <= 4 && !(Game.I.player && Game.I.player.car == car)) { hopT = 6; Hop(22, false); }
    }
    bool Hidden(Vector3 p) { var G = Game.I; return !G.cam || (G.cam.transform.position - p).sqrMagnitude > 30 * 30 && !G.ServiceInView(p); }
    // moved along the route (unless somebody would see it)
    public bool Hop(float far, bool force)
    {
        if (trk == null || !force && !Hidden(transform.position)) return false;
        for (float s = sMe + far; s < Mathf.Min(trk.end - 6, sMe + far + 90); s += 8)
        {
            int i = Mathf.Clamp((int)s, 0, trk.n - 1); var q = trk.p[i]; bool free = true; foreach (var o in Car.all) if (o && o != car && (o.transform.position - q).sqrMagnitude < 81) { free = false; break; } if (!free || !force && !Hidden(q)) continue;
            Put(q, trk.d[i], Mathf.Min(trk.v[i], 7)); ti = i; sMe = jamS = i; latNow = latWant = 0; jam = 0; return true;
        }
        return false;
    }
    void Put(Vector3 q, Vector3 dir, float speed)
    {
        float y = Physics.Raycast(q + Vector3.up * 3, Vector3.down, out var h, 8, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : q.y; var at = new Vector3(q.x, y + .12f, q.z); var rot = Quaternion.LookRotation(dir); transform.SetPositionAndRotation(at, rot); car.rb.position = at; car.rb.rotation = rot; car.rb.linearVelocity = dir * speed; car.rb.angularVelocity = Vector3.zero;
    }
    // straight to the kerb at the end (the drive is skipped)
    public void JumpToGoal()
    {
        if (trk == null) return; float s = trk.end; bool Free(float x) { var q = trk.At(x); foreach (var o in Car.all) if (o && o != car && (o.transform.position - q).sqrMagnitude < Mathf.Pow(car.halfLength + o.halfLength + .8f, 2)) return false; return true; }
        // the place itself, else another good one before it, else whoever is in the way is gone
        if (!Free(s)) { float at = -1; for (int pass = 0; pass < 2 && at < 0; pass++) for (float x = s - 3; x > Mathf.Max(8, s - 45) && at < 0; x -= 3) { int i = Mathf.Clamp((int)x, 0, trk.n - 1); var E = World.edges[trk.e[i]]; var r = Flat(trk.p[i] - E.pa); if ((pass > 0 ? !trk.park : Mathf.Abs(Vector3.Dot(r, E.right) - ServiceRoute.KerbOff(E, car.halfWidth)) < .6f && ServiceRoute.MayStop(trk.e[i], Vector3.Dot(r, E.dir))) && Free(x)) at = x; } if (at > 0) s = at; else Sweep(trk.At(s)); }
        trk.end = s; Put(trk.At(s), KerbDir, 0); sMe = s; ti = Mathf.Clamp((int)s, 0, trk.n - 1); latNow = latWant = 0; if (!arrived) Arrive();
    }

    // ordinary traffic that happens to stand there (nobody sees it)
    void Sweep(Vector3 q)
    {
        foreach (var o in Car.all.ToArray()) if (o && o != car && o.ai && o.ai.mode == Mode.Traffic && !o.police && !o.playerDriven && !o.display && !o.dead && (o.transform.position - q).sqrMagnitude < Mathf.Pow(car.halfLength + o.halfLength + .8f, 2)) { if (!o.owned && !o.rare && !o.net) { Car.all.Remove(o); Destroy(o.gameObject); } }
    }

    // ------------------------------------------------------------------ ordinary traffic: room for a siren, and round a parked emergency vehicle or cab
    float shift, roomV = 99; Car around; bool aroundOk; float aroundX;
    void SetLane(REdge E, int k) { if (k == lane) return; shift += E.LaneOffset(Mathf.Min(lane, E.lanes - 1)) - E.LaneOffset(k); lane = k; }
    bool LaneFree(REdge E, float x, Vector3 pos, float back, float fore, Car but)
    {
        foreach (var o in Car.all) { if (!o || o == car || o == but) continue; Vector3 q = Flat(o.transform.position - pos); float s = Vector3.Dot(q, E.dir); if (s < -back || s > fore) continue; if (Mathf.Abs(Vector3.Dot(Flat(o.transform.position - E.pa), E.right) - x) < car.halfWidth + o.halfWidth + .4f && Mathf.Abs(o.transform.position.y - pos.y) < 4) return false; }
        return true;
    }
    void MakeRoom(Vector3 pos, Vector3 fwd, float dt)
    {
        var E = World.edges[edge]; int ln = Mathf.Min(lane, E.lanes - 1); float want = 0; bool room = false, left = false; if (fleeT <= 0)
            foreach (var s in sirens)
            {
                if (!s || s == this || s.parked || !s.car) continue; Vector3 rel = Flat(pos - s.transform.position); if (rel.sqrMagnitude > 85 * 85) continue; Vector3 sf = Flat(s.transform.forward).normalized, sr = new Vector3(sf.z, 0, -sf.x); float along = Vector3.Dot(rel, sf), side = Vector3.Dot(rel, sr), same = Vector3.Dot(fwd, sf);
                if (same > .4f && along > -5 && along < 72 && Mathf.Abs(side) < 16) { room = true; if (side < -1.2f && along < 50) left = true; roomV = Mathf.Min(roomV, along < 38 ? 3 : 6); }      // it already passes on the right: stay put
                else if (same < -.4f && along > -3 && along < 65 && Mathf.Abs(side) < 14 && E.rev >= 0) { room = true; roomV = Mathf.Min(roomV, 5); }
                else if (Mathf.Abs(same) <= .4f && along > 0 && along < 55 && Mathf.Abs(side) > 6 && Mathf.Abs(side) < 45 && Vector3.Dot(fwd, sr) * side < 0) roomV = Mathf.Min(roomV, Mathf.Max(0, (Mathf.Abs(side) - 8 - car.halfLength) * .5f));
            }
        if (room && !left)
        {
            if (ln == 0 && E.lanes > 1 && LaneFree(E, E.LaneOffset(1), pos, 8, 9, null)) { SetLane(E, 1); ln = 1; } want = ln == E.lanes - 1 ? Mathf.Max(0, E.baseOff + E.lanes * E.laneW - car.halfWidth - .1f - E.LaneOffset(ln)) : Mathf.Min(.6f, E.laneW * .5f - car.halfWidth);
        }
        if (around)
        {
            var o = around; Vector3 q = Flat(o.transform.position - pos); float so = Vector3.Dot(q, E.dir), xo = Vector3.Dot(Flat(o.transform.position - E.pa), E.right), need = car.halfWidth + o.halfWidth + .5f, ends = car.halfLength + o.halfLength; aroundX = need;
            if (Mathf.Abs(car.Speed) < 3) waiting = true;      // whoever queues behind waits as well
            if (!o || o.dead || !o.ai || !o.ai.parked || o.ai.mode != Mode.Goto || so < -ends - 1 || so > 60 || Mathf.Abs(Vector3.Dot(fwd, E.dir)) < .6f) around = null;
            else
            {
                int best = -1; for (int k = 0; k < E.lanes; k++) if (Mathf.Abs(E.LaneOffset(k) - xo) > need && (best < 0 || Mathf.Abs(k - ln) < Mathf.Abs(best - ln)) && (k == ln || LaneFree(E, E.LaneOffset(k), pos, 9, Mathf.Max(10, so + 5), o))) best = k;
                if (best >= 0) { if (best != ln) SetLane(E, best); aroundOk = true; roomV = Mathf.Min(roomV, so < 25 ? 7 : 11); }
                else
                {
                    float x = xo - need; bool clear = E.rev >= 0 && E.baseOff == 0 && x > -World.edges[E.rev].lanes * World.edges[E.rev].laneW + car.halfWidth + .2f; bool pass = aroundOk && shift < -.4f; if (clear && !pass) clear = so > ends + 5 && LaneFree(E, Mathf.Min(x, -car.halfWidth), pos, 1, 62, o) && LaneFree(E, x - .3f, pos, 1, so + ends + 6, o);
                    aroundOk = clear; if (clear) { want = x - E.LaneOffset(ln) - (so > ends ? .8f : 0); roomV = Mathf.Min(roomV, so > ends + 2 && Mathf.Abs(car.Speed) < 2.5f && shift - want > .7f ? .4f : 5); } else roomV = Mathf.Min(roomV, Mathf.Sqrt(5 * Mathf.Max(0, so - ends - 11)));
                }
            }
        }
        shift = Mathf.MoveTowards(shift, want, Mathf.Clamp(.24f * Mathf.Abs(car.Speed) + (around && aroundOk ? .45f : .08f), .08f, 1.7f) * dt);
    }
    // how fast past a parked vehicle that is not cleared yet
    float Squeeze(Car o, float gap)
    {
        var E = World.edges[edge]; float dx = Mathf.Abs(Vector3.Dot(Flat(o.transform.position - transform.position), E.right)); if (dx > aroundX - .3f) return 99; float miss = aroundX - dx; if (gap < .9f) { if (rev <= 0 && Mathf.Abs(car.Speed) < .3f && LaneFree(E, Vector3.Dot(Flat(transform.position - E.pa), E.right), transform.position, 10, -2, o)) { rev = .9f; revSteer = 0; } return 0; } return gap < miss / .26f ? 1.6f : 6;
    }
}
