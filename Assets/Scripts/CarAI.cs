using UnityEngine;

// Traffic that follows the real Las Vegas road network (lanes, one-way carriageways, ramps), and police pursuit.
// Cars with somewhere to go (Mode.Goto), making room for sirens and going round parked emergency vehicles: ServiceDrive.cs.
public partial class CarAI : MonoBehaviour
{
    public enum Mode { Traffic, Police, Goto }
    public Mode mode; public int edge = -1, next = -1, lane; public float cruise = 13f; public float deadEndT;
    Car car; float stuck, blocked, honk, rev, revSteer;
    public bool parked, waiting; public float standoff = 7; float losT, fleeT; public bool los; bool dry = true; float dodge;
    public void Flee() { if (mode != Mode.Traffic || parked) return; fleeT = 14; cruise = Mathf.Max(cruise, 27); honk = 14; }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    public static int PickNext(int e, Vector3? toward)
    {
        var E = World.edges[e]; var outs = World.outEdges[E.b];
        int best = -1; float bestScore = float.MinValue;
        for (int pass = 0; pass < 2 && best < 0; pass++)
            foreach (int o in outs)
            {
                var O = World.edges[o];
                if (!O.traffic) continue;
                if (pass == 0 && O.b == E.a) continue;                    // no U-turns unless it's a dead end
                float score;
                if (toward.HasValue) score = -Vector3.Distance(Flat(O.pb), Flat(toward.Value)) + Random.value * 15;
                else
                {
                    float turn = Vector3.Angle(E.dir, O.dir);
                    score = Random.value * 3 + (O.road == E.road ? 4 : 0) + (O.name == E.name && !string.IsNullOrEmpty(O.name) ? 2 : 0) - turn / 60f - (O.cls >= 6 ? 4 : 0) + (O.cls <= 2 ? 1 : 0);
                }
                if (score > bestScore) { bestScore = score; best = o; }
            }
        return best;
    }

    public static void Place(Car c, int e, int lane, float t)
    {
        var E = World.edges[e]; t = Mathf.Clamp(t, 0, E.len);
        var p = E.At(t) + E.right * E.LaneOffset(lane) + Vector3.up * .25f;
        var rot = Quaternion.LookRotation(E.dir);
        c.transform.SetPositionAndRotation(p, rot);
        if (c.rb) { c.rb.position = p; c.rb.rotation = rot; c.rb.linearVelocity = E.dir * Mathf.Min(E.speed, 10) * .6f; c.rb.angularVelocity = Vector3.zero; }
    }

    // How fast the bends ahead can be taken: the radius of every bend in the next hundred metres, and room to slow down for it.
    float CurveSpeed(REdge E, float t)
    {
        float dist = E.len - t, v = 99; int e = next; var prev = E;
        for (int i = 0; i < 9 && e >= 0 && dist < 110; i++)
        {
            var N = World.edges[e]; float ang = Vector3.Angle(prev.dir, N.dir) * Mathf.Deg2Rad; if (ang > .03f && ang < 1.0f) { float R = (Mathf.Min(prev.len, 40) + Mathf.Min(N.len, 40)) * .5f / ang, vb = Mathf.Sqrt(4.2f * R); v = Mathf.Min(v, Mathf.Sqrt(vb * vb + 2 * 3.2f * Mathf.Max(0, dist - 4))); }
            dist += N.len; prev = N; int nx = -1, cnt = 0; float best = 30; foreach (int o in World.outEdges[N.b]) { var O = World.edges[o]; if (!O.traffic || O.b == N.a) continue; cnt++; float a = Vector3.Angle(N.dir, O.dir) - (O.road == N.road ? 20 : 0); if (a < best) { best = a; nx = o; } } e = nx;
        }
        return v;
    }
    public void Init(Mode m, int e, int laneIdx, float cruiseSpeed)
    {
        car = GetComponent<Car>(); car.ai = this; EndGoto(); shift = 0; around = null; mode = m; edge = e; lane = Mathf.Clamp(laneIdx, 0, World.edges[e].lanes - 1); cruise = cruiseSpeed; deadEndT = 0;
        next = PickNext(edge, m == Mode.Police ? Game.I.Pursuit : (Vector3?)null); parked = false;
    }

    void FixedUpdate()
    {
        if (!car || (car.playerDriven && !Game.I.autoDrive) || car.display || edge < 0) return;
        if (parked) { car.throttle = 0; car.steer = 0; car.brakeHold = true; return; }
        float dt = Time.fixedDeltaTime; if (mode == Mode.Goto) { GotoStep(dt); return; }
        Vector3 pos = transform.position, fwd = Flat(transform.forward).normalized, right = new Vector3(fwd.z, 0, -fwd.x);
        Vector3? toward = mode == Mode.Police ? Game.I.Pursuit : (Vector3?)null;
        float pd = toward.HasValue ? Vector3.Distance(Flat(toward.Value), Flat(pos)) : 999;
        if (mode == Mode.Police)
        {
            losT -= dt; if (losT <= 0) { losT = .3f; var pl0 = Game.I.PlayerPos; los = !Oddities.Hidden && Vector3.Distance(pl0, pos) < 120 && !Physics.Linecast(pos + Vector3.up * 1.5f, pl0 + Vector3.up * 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore); if (los) Game.I.Seen(); dry = !World.LakeBetween(pos, pl0); }
        }
        if (fleeT > 0) fleeT -= dt; waiting = false;
        Vector3 target = pos + fwd * 10; float targetSpeed = cruise; roomV = 99; if (mode != Mode.Traffic) shift = 0; else if (sirens.Count > 0 || shift != 0 || around) MakeRoom(pos, fwd, dt);
        if (mode == Mode.Police && dry && (los ? pd < 70 : pd < 16))
        {
            // in sight: drive straight at the target; ram a moving car, stop short of someone on foot so the crew can get out
            var pc = Game.I.player && Game.I.player.InCar ? Game.I.player.car : null; float ps = pc ? pc.rb.linearVelocity.magnitude : 0, stop = pc && ps > 4 ? (standoff > 12 ? standoff : 0) : standoff;
            target = toward.Value + (pc ? Flat(pc.rb.linearVelocity) * Mathf.Clamp(pd / 40f, 0, .7f) : Vector3.zero); targetSpeed = Mathf.Clamp((pd - stop) * .75f + ps, 0, 54); if (pd < stop) targetSpeed = 0;
        }
        else
        {
            for (int guard = 0; guard < 4; guard++)
            {
                var E = World.edges[edge]; int ln = Mathf.Min(lane, E.lanes - 1);
                Vector3 A = E.pa + E.right * (E.LaneOffset(ln) + shift);
                float t = Vector3.Dot(Flat(pos - A), E.dir);
                targetSpeed = Mathf.Min(cruise, mode == Mode.Police || fleeT > 0 ? 60 : E.speed);
                if (t > E.len - 2.5f)
                {
                    if (next < 0)
                    {
                        if (E.rev >= 0 && World.edges[E.rev].traffic) { edge = E.rev; lane = 0; next = PickNext(edge, toward); continue; }
                        targetSpeed = 0; deadEndT += dt; target = E.pb; break;
                    }
                    edge = next; next = PickNext(edge, toward); lane = Mathf.Min(lane, World.edges[edge].lanes - 1); continue;
                }
                float look = t + 7 + Mathf.Abs(car.Speed) * .45f;
                if (look <= E.len || next < 0) target = A + E.dir * Mathf.Min(look, E.len) + Vector3.up * E.At(look).y;
                else
                {
                    var N = World.edges[next]; int nl = Mathf.Min(lane, N.lanes - 1);
                    target = N.pa + N.right * (N.LaneOffset(nl) + shift) + N.dir * Mathf.Min(look - E.len, N.len);
                }
                if (mode == Mode.Traffic && fleeT <= 0)
                {
                    // stop for a red light (or a yellow one there is room to stop for)
                    float toNode = E.len - t; REdge S = E.sig >= 0 ? E : next >= 0 && World.edges[next].sig >= 0 && toNode < 40 ? World.edges[next] : null;
                    if (S != null)
                    {
                        float stop = (S == E ? toNode : toNode + S.len) - World.StopDist(S) - car.halfLength; int sg = Light(S);
                        if (stop > -2.5f && (sg == 2 || sg == 1 && stop > car.Speed * car.Speed / 8f)) { targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0, stop * .5f)); if (stop < 45) waiting = car.Speed < 3; }
                    }
                }
                if (mode == Mode.Traffic || fleeT > 0) targetSpeed = Mathf.Min(targetSpeed, CurveSpeed(E, t));
                if (next >= 0)
                {
                    float ang = Vector3.Angle(E.dir, World.edges[next].dir);
                    if (E.len - t < 28 && ang > 18) targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(14, 5.5f, Mathf.Clamp01((ang - 18) / 70f)));
                }
                break;
            }
        }
        targetSpeed = Mathf.Min(targetSpeed, roomV); Vector3 to = Flat(target - pos);
        float diff = Vector3.SignedAngle(fwd, to, Vector3.up);
        float steer = Mathf.Clamp(diff / 22f, -1, 1);
        if (mode == Mode.Police || fleeT > 0)
        {
            // swerve around other vehicles
            float ahead = 7 + Mathf.Abs(car.Speed) * .75f; dodge = Mathf.MoveTowards(dodge, 0, dt * 2);
            if (Physics.SphereCast(pos + Vector3.up * .9f + fwd * car.halfLength, .95f, fwd, out var oh, ahead, 1 << Game.LCar, QueryTriggerInteraction.Ignore))
            {
                var oc = oh.collider.GetComponentInParent<Car>();
                if (oc && oc != car && !(Game.I.player && oc == Game.I.player.car)) { float lat = Vector3.Dot(oh.point - pos, right); dodge = Mathf.MoveTowards(dodge, lat > 0 ? -.75f : .75f, dt * 9); if (oh.distance < 5) targetSpeed = Mathf.Min(targetSpeed, 9); }
            }
            steer = Mathf.Clamp(steer + dodge, -1, 1);
            foreach (var p in Ped.all) { if (!p || !p.cop || p.Dead) continue; Vector3 rel = p.transform.position - pos; if (Mathf.Abs(rel.x) > 16 || Mathf.Abs(rel.z) > 16) continue; float ah = Vector3.Dot(rel, fwd), lat = Vector3.Dot(rel, right); if (ah > 0 && ah < 5 + Mathf.Abs(car.Speed) * .6f && Mathf.Abs(lat) < 1.9f) { targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0, (ah - 4) * 1.1f)); steer = Mathf.Clamp(steer + (lat > 0 ? -.35f : .35f), -1, 1); } }
        }
        targetSpeed *= 1 - Mathf.Min(Mathf.Abs(diff) * Mathf.Deg2Rad, 1.2f) * .45f;
        if (mode == Mode.Traffic && honk <= 0)
        {
            float sp = Mathf.Max(0, car.Speed), reach = Mathf.Clamp(12 + sp * sp / 9f + sp * .8f, 22, 62); Vector3 path = to.sqrMagnitude > 1 ? to.normalized : fwd;
            foreach (var o in Car.all)
            {
                if (o == car || !o) continue; Vector3 rel = o.transform.position - pos; if (Mathf.Abs(rel.x) > reach || Mathf.Abs(rel.z) > reach || Mathf.Abs(rel.y) > 4) continue; rel.y = 0;
                // measured along the way this car is about to go: straight ahead for the first few metres, then towards its target
                float ah = Vector3.Dot(rel, fwd); if (ah <= 0) continue; float bend = Mathf.Clamp01((ah - 4) / 14f); Vector3 ax = Vector3.Lerp(fwd, path, bend).normalized; float lat = Mathf.Abs(rel.x * ax.z - rel.z * ax.x), oSide = Mathf.Abs(Vector3.Dot(o.transform.forward, right)), wide = car.halfWidth + Mathf.Lerp(o.halfWidth, o.halfLength, oSide) + .45f; float gap = ah - car.halfLength - Mathf.Lerp(o.halfLength, o.halfWidth, oSide);
                if (o.ai && o.ai.mode == Mode.Goto && o.ai.parked && lat < wide + .6f && ah < 48 && !around) { around = o; aroundOk = false; }
                if (o == around && aroundOk) { targetSpeed = Mathf.Min(targetSpeed, Squeeze(o, gap)); continue; }
                if (ah < reach && lat < wide)
                {
                    float os = Vector3.Dot(o.rb ? o.rb.linearVelocity : Vector3.zero, fwd), safe = Mathf.Max(0, gap - 2.2f - Mathf.Max(0, sp - Mathf.Max(0, os)) * .25f); targetSpeed = Mathf.Min(targetSpeed, Mathf.Sqrt(Mathf.Max(0, os) * Mathf.Max(0, os) + 2 * 4.2f * safe)); if (gap < 2.4f) targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0, os) * .8f); if (ah < 14 && o.ai && o.ai.waiting && car.Speed < 3) waiting = true;
                }
                else if (oSide > .55f && o.rb && ah < 8 + sp * 1.6f && lat < 16 && !waiting)
                {
                    // somebody is about to cross in front: the car on the right goes first, and whoever is faster is not cut off
                    float lv = Vector3.Dot(o.rb.linearVelocity, right), side = Vector3.Dot(rel, right); if (side * lv > -1.5f) continue; float tO = (Mathf.Abs(side) - wide) / Mathf.Abs(lv), tM = gap / Mathf.Max(2.5f, sp); if (tO < 2.6f && Mathf.Abs(tO - tM) < 1.5f && (side > 0 || tO < tM - .3f) && gap > .5f) targetSpeed = Mathf.Min(targetSpeed, Mathf.Sqrt(2 * 3.6f * Mathf.Max(0, gap - 1.8f)));
                }
            }
            float see = 9 + sp * 1.1f + sp * sp / 11f;
            foreach (var p in Ped.all)
            {
                if (!p || p.Dead && p.transform.position.y < -5) continue; Vector3 rel = p.transform.position - pos; if (Mathf.Abs(rel.x) > see || Mathf.Abs(rel.z) > see || Mathf.Abs(rel.y) > 3) continue; bool down = p.st == Ped.State.Knocked || p.Dead; if (!p.InRoad && !down && p.st != Ped.State.Panic) continue; rel.y = 0;
                float ah = Vector3.Dot(rel, fwd); if (ah < 0 || ah > see) continue; Vector3 ax = Vector3.Lerp(fwd, path, Mathf.Clamp01((ah - 4) / 14f)).normalized; float lat = Mathf.Abs(rel.x * ax.z - rel.z * ax.x);
                if (lat < car.halfWidth + (down ? .9f : 1.9f)) targetSpeed = Mathf.Min(targetSpeed, Mathf.Sqrt(2 * 4.8f * Mathf.Max(0, ah - car.halfLength - 2.2f)));
            }
            targetSpeed = Mathf.Min(targetSpeed, Online.Room(pos, fwd, right)); var pl = Game.I.player;
            if (pl && !pl.InCar)
            {
                Vector3 rel = pl.transform.position - pos; float ah = Vector3.Dot(rel, fwd), lat = Mathf.Abs(Vector3.Dot(rel, right));
                if (ah > 0 && ah < 15 && lat < 2.2f && Mathf.Abs(rel.y) < 3) targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0, (ah - 5f) * .8f));
            }
        }
        if (honk > 0) honk -= dt;
        if (!waiting && Mathf.Abs(car.Speed) < .6f && targetSpeed < 1) { stuck += dt; if (stuck > 6) { if (!around) honk = 1.6f; stuck = 0; } } else stuck = 0;
        if (rev > 0) { rev -= dt; car.throttle = -1; car.steer = revSteer; car.handbrake = false; car.brakeHold = false; return; }
        if (targetSpeed > 4 && Mathf.Abs(car.Speed) < 1.2f) { blocked += dt; if (blocked > 2.2f) { rev = 1.3f; revSteer = -steer; blocked = 0; } }
        else blocked = Mathf.Max(0, blocked - dt);
        car.steer = steer;
        float err = targetSpeed - car.Speed; car.throttle = Mathf.Clamp(err * (err < 0 ? .5f : .35f), -1, mode == Mode.Traffic && fleeT <= 0 ? .62f : 1);
        car.brakeHold = targetSpeed < .5f && car.Speed < 1.5f;
        car.handbrake = false;
    }
    public void Honk() => honk = 1.2f;
}
