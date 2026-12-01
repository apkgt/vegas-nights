using System.Collections.Generic;
using UnityEngine;

// Getting in and out of a vehicle as a motion: walk to the door, pull it open, one leg in, sit down under the roof, the other leg, close the
// door; and the same backwards. For the game the person is inside (or outside) from the first moment; this only moves the body, so it can be
// cut short at any time: when the car drives off, when somebody is in a hurry, or when nobody is near enough to see it.
[DefaultExecutionOrder(62)]
public class Boarding : MonoBehaviour
{
    const float OPEN = 64; static readonly HashSet<Transform> used = new HashSet<Transform>();
    HumanBody b; Car c; Transform ct, door; bool leaving, rear, done, heardOpen, heardShut; int side, phase; float t, e, ang, hz, dlen, rush = 1, hip, yawDoor; Quaternion rot0, seatLR, endR; Vector3 seatLP, handle, pull, E, endP, foot0In, foot0Out, foot0Mid; readonly Vector3[] foot1 = new Vector3[2]; readonly List<Vector3> way = new List<Vector3>(); float wHandle, wPull, walked, wayLen, vmax, v, ankle; Transform spine, chest, neck; readonly Transform[] arm = new Transform[6], leg = new Transform[6];

    public static int Count; void Awake() => Count++;      // how many are at it right now
    public static Boarding Of(HumanBody b) { if (!b || Count <= 0) return null; var x = b.GetComponent<Boarding>(); return x && !x.done ? x : null; }
    public static bool Active(HumanBody b) => Of(b);
    // still on the way in: the car cannot be driven yet; still in the seat or getting up: the legs are not free yet
    public bool Entering => !leaving && (phase < 2 || phase == 2 && e < .82f); public bool Rising => leaving && phase < 3; public void Hurry(float k = 1.7f) => rush = Mathf.Max(rush, k);
    public static bool Worth(Car c, Vector3 at)
    {
        var G = Game.I; if (!c || c.dead || c.tracked || !G || !G.cam || c.transform.up.y < .75f || c.rb && c.rb.linearVelocity.magnitude > 2.2f) return false; float z = G.cam.fieldOfView / 60; return (G.cam.transform.position - c.transform.position).magnitude * z < 42 && (at - c.transform.position).magnitude < c.halfLength + 5;
    }
    // call after Car.Seat: the body sits in the car now and is put back to where it came from
    public static void In(HumanBody b, Car c, Vector3 seat, Vector3 fromP, Quaternion fromR, bool rear) { if (b.mover == null) return; Stop(b); var x = b.gameObject.AddComponent<Boarding>(); x.seatLP = b.transform.localPosition; x.seatLR = b.transform.localRotation; x.Begin(b, c, seat, rear); x.WalkIn(fromP, fromR); }
    // call when the body stands where it will end up; seatP and seatR: where it sat
    public static void Out(HumanBody b, Car c, Vector3 seat, Vector3 seatP, Quaternion seatR, bool rear)
    {
        // only out of the own door: nobody climbs across the car
        if (b.mover == null || c.transform.InverseTransformPoint(b.transform.position).x * (seat.x > .01f ? 1 : -1) < c.halfWidth - .05f) { b.Play("Idle", .12f); return; } Stop(b); var x = b.gameObject.AddComponent<Boarding>(); x.leaving = true; x.endP = b.transform.position; x.endR = b.transform.rotation; x.seatLP = c.transform.InverseTransformPoint(seatP); x.seatLR = Quaternion.Inverse(c.transform.rotation) * seatR; x.mine = b.transform.parent && b.transform.parent.GetComponent<Player>(); x.Begin(b, c, seat, rear); x.phase = 1; x.e = 1; b.boarding = 2; b.Play("Sit", 0); x.Place(1); b.mover.Resume(0, false);
    }
    // somebody who has just been put beside the car and came from this seat (0 driver, 1 beside the driver, 2 and 3 behind)
    public static void From(HumanBody b, Car c, int seat) { if (!b || b.mover == null || !Worth(c, b.transform.position)) return; var s = Ped.SeatAt(c, seat); var lean = Quaternion.Euler(-4, 0, 0); Out(b, c, s, c.transform.TransformPoint(s - lean * new Vector3(0, b.hipHeight, 0)), c.transform.rotation * lean, seat >= 2); }
    public static void Stop(HumanBody b) { var x = Of(b); if (x) x.Finish(); }

    void Begin(HumanBody body, Car car, Vector3 seat, bool back)
    {
        b = body; c = car; ct = c.transform; rear = back; side = seat.x > .01f ? 1 : -1; hip = b.hipHeight; Transform F(string n) => HumanBody.Find(b.transform, n); spine = F("spine"); chest = F("chest"); neck = F("neck"); string[] an = { "upperarm.L", "forearm.L", "hand.L", "upperarm.R", "forearm.R", "hand.R" }, ln = { "thigh.L", "shin.L", "foot.L", "thigh.R", "shin.R", "foot.R" }; for (int i = 0; i < 6; i++) { arm[i] = F(an[i]); leg[i] = F(ln[i]); }
        string lr = side < 0 ? "L" : "R"; door = HumanBody.Find(ct, (rear ? "Door_R" : "Door_F") + lr); if (!door && rear) door = HumanBody.Find(ct, "Door_F" + lr); var dmg = c.GetComponent<CarDamage>(); if (door && (!door.gameObject.activeInHierarchy || used.Contains(door) || dmg && !dmg.Shut(door))) door = null; hz = seat.z + .55f; dlen = 1.05f;
        var mf = door ? door.GetComponent<MeshFilter>() : null; if (door && mf && mf.sharedMesh)
        {
            used.Add(door); rot0 = door.localRotation; var bb = mf.sharedMesh.bounds; Vector3 lo = Vector3.one * 99, hi = -lo; for (int i = 0; i < 8; i++) { var p = ct.InverseTransformPoint(door.TransformPoint(bb.center + Vector3.Scale(bb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            hz = ct.InverseTransformPoint(door.position).z; dlen = Mathf.Clamp(hz - lo.z, .6f, 1.5f); float hx = side < 0 ? lo.x : hi.x, y = Mathf.Lerp(lo.y, hi.y, .56f); handle = door.InverseTransformPoint(ct.TransformPoint(new Vector3(hx, y, lo.z + .12f))); pull = door.InverseTransformPoint(ct.TransformPoint(new Vector3(hx - side * .10f, y, Mathf.Lerp(lo.z, hz, .42f))));
        }
        else door = null;
        E = new Vector3(side * (c.halfWidth + .40f), 0, door ? Mathf.Max(hz - dlen - .14f, -c.halfLength - .2f) : seat.z - .05f); E.y = Floor(E); yawDoor = -side * 36; ankle = b.AnkleHeight; for (int s = 0; s < 2; s++) foot1[s] = seatLP + seatLR * b.SeatFoot(s);
        // where the feet stand outside: in front of the door, then beside the sill; which foot is which depends on the side
        foot0In = E + new Vector3(-side * .10f, ankle, 0); foot0Out = E + new Vector3(side * .10f, ankle, -.04f); foot0Mid = new Vector3(side * (c.halfWidth + .17f), E.y + ankle, Mathf.Lerp(seat.z, hz, .25f));
    }
    float Floor(Vector3 local) { var w = ct.TransformPoint(local.x, .6f, local.z) + Vector3.up * .8f; return Physics.Raycast(w, Vector3.down, out var h, 4, Game.GroundMask, QueryTriggerInteraction.Ignore) ? ct.InverseTransformPoint(h.point).y : ct.InverseTransformPoint(new Vector3(w.x, b.transform.position.y, w.z)).y; }
    void WalkIn(Vector3 p, Quaternion r)
    {
        phase = 0; b.boarding = 1; b.transform.SetPositionAndRotation(p, r); b.mover.Resume(.22f, true); b.Locomote(0); b.SetShadows(true); var s = ct.InverseTransformPoint(p); way.Clear(); way.Add(s); float hw = c.halfWidth + .48f, hl = c.halfLength + .45f;
        if (s.x * side < c.halfWidth - .05f)
        {
            // on the other side or at an end: round the nearer end
            float own = Mathf.Abs(s.x) > c.halfWidth - .05f ? Mathf.Sign(s.x) : 0; float end = Mathf.Abs(s.z - hl) + Mathf.Abs(E.z - hl) < Mathf.Abs(s.z + hl) + Mathf.Abs(E.z + hl) ? 1 : -1; if (Mathf.Abs(s.z) > c.halfLength - .1f) end = Mathf.Sign(s.z); if (own != 0 && own != side) way.Add(new Vector3(own * hw, 0, end * hl)); way.Add(new Vector3(side * hw, 0, end * hl));
        }
        way.Add(E); wayLen = 0; for (int i = 1; i < way.Count; i++) wayLen += Flat(way[i] - way[i - 1]).magnitude; vmax = Mathf.Clamp(wayLen / .72f, 1.8f, 5.2f); v = 0; walked = 0; if (wayLen < .06f) phase = 1;
    }
    static Vector3 Flat(Vector3 q) { q.y = 0; return q; }
    Vector3 At(float d, out Vector3 dir) { dir = Vector3.forward; for (int i = 1; i < way.Count; i++) { var q = Flat(way[i] - way[i - 1]); float l = q.magnitude; if (l < 1e-4f) continue; dir = q / l; if (d <= l || i == way.Count - 1) return way[i - 1] + dir * Mathf.Min(d, l); d -= l; } return way[way.Count - 1]; }
    static float S(float x, float a, float z) { x = Mathf.Clamp01((x - a) / (z - a)); return x * x * (3 - 2 * x); } static float Bump(float u, float a, float z) => u <= a || u >= z ? 0 : Mathf.Sin((u - a) / (z - a) * Mathf.PI);
    static float DL(float a, float z, float k) => Mathf.LerpAngle(a, z, k);

    // the body between the open door (0) and the seat (1), in the car's own space
    void Place(float k)
    {
        float y0 = E.y + hip * .985f; var seatPel = seatLP + seatLR * new Vector3(0, hip, 0); var mid = new Vector3(side * (c.halfWidth + .10f), 0, Mathf.Lerp(seatPel.z, hz, .2f)); float a = S(k, 0, .34f), m = S(k, .20f, .82f); var p = Vector3.Lerp(new Vector3(E.x, 0, E.z), mid, a); p = Vector3.Lerp(p, seatPel, m); p.y = Mathf.Lerp(y0, seatPel.y, S(k, .22f, .88f)) + Mathf.Max(0, seatPel.y - y0) * 0;
        float yaw = DL(DL(DL(yawDoor, -side * 4, S(k, 0, .3f)), side * 22, S(k, .28f, .55f)), 0, S(k, .55f, .95f)); var r = Quaternion.Slerp(Quaternion.Euler(0, yaw, 0), seatLR, S(k, .55f, 1)); b.transform.SetPositionAndRotation(ct.TransformPoint(p - r * new Vector3(0, hip, 0)), ct.rotation * r);
    }
    void SetDoor(float a) { ang = a; if (door) door.localRotation = Quaternion.AngleAxis((side < 0 ? 1 : -1) * a, door.parent.InverseTransformDirection(ct.up)) * rot0; }
    void Update()
    {
        float dt = Time.deltaTime; if (done || dt <= 0) return; if (!b || !c || c.dead || !b.anim.enabled || !ct.gameObject.activeInHierarchy || !leaving && b.transform.parent != ct) { Finish(); return; } float sp = c.rb ? c.rb.linearVelocity.magnitude : 0; if (sp > 1.6f || ct.up.y < .6f) rush = Mathf.Max(rush, sp > 5 ? 9 : 4.5f);
        // somebody has put the person somewhere else meanwhile (a scene, a teleport): then that counts
        if (leaving && placed && !mine && (b.transform.position - lastP).magnitude > 1.1f + sp * dt * 2) { done = true; if (door) { used.Remove(door); door.localRotation = rot0; } b.boarding = 0; if (b.Current == "Sit") b.Play("Idle", .15f); b.Moved(); Destroy(this); return; }
        dt *= rush; t += dt; if (leaving) Leave(dt); else Enter(dt); if (!done) { lastP = b.transform.position; placed = true; }
    }
    void Enter(float dt)
    {
        if (phase == 0)
        {
            float left = wayLen - walked; v = Mathf.MoveTowards(v, Mathf.Min(vmax, Mathf.Sqrt(2 * 5f * Mathf.Max(0, left)) + .12f), dt * 9); walked += v * dt; var q = At(walked, out var dir); q.y = Floor(q); var to = left < .45f ? ct.rotation * Quaternion.Euler(0, yawDoor, 0) : Quaternion.LookRotation(Flat(ct.rotation * dir)); b.transform.SetPositionAndRotation(ct.TransformPoint(q), Quaternion.RotateTowards(b.transform.rotation, Quaternion.Euler(0, to.eulerAngles.y, 0), dt * 520)); b.Locomote(v); if (left < .25f) { Shout(true); SetDoor(OPEN * .25f * S(left, .25f, 0)); } if (walked >= wayLen - .01f) { phase = 1; t = 0; b.Locomote(0); }
            return;
        }
        if (phase == 1)
        {
            b.transform.SetPositionAndRotation(ct.TransformPoint(E), Quaternion.RotateTowards(b.transform.rotation, Quaternion.Euler(0, ct.eulerAngles.y + yawDoor, 0), dt * 400)); Shout(true); float T = door ? .34f : .08f; SetDoor(Mathf.Max(ang, OPEN * Mathf.Lerp(.25f, 1, S(t, .04f, T + .12f)))); if (t >= T) { phase = 2; t = 0; e = 0; b.boarding = 2; b.Play("Sit", .8f); } return;
        }
        if (phase == 2)
        {
            if (ang < OPEN) SetDoor(Mathf.Min(OPEN, ang + dt * 120)); e = Mathf.Min(1, e + dt / .88f); Place(e); if (e >= 1) { phase = 3; t = 0; b.boarding = 0; b.transform.localPosition = seatLP; b.transform.localRotation = seatLR; } return;
        }
        // the door, while the car may already roll
        SetDoor(OPEN * (1 - S(t, .06f, .42f))); if (t > .36f) Shout(false); if (t > .5f) Finish();
    }
    void Leave(float dt)
    {
        if (phase == 1) { Place(1); if (t > .10f) Shout(true); SetDoor(OPEN * S(t, .10f, .46f)); if (t > (door ? .36f : .05f)) { phase = 2; t = 0; e = 1; b.Play("Idle", .7f); } return; }
        if (phase == 2) { if (ang < OPEN) SetDoor(Mathf.Min(OPEN, ang + dt * 160)); e = Mathf.Max(0, e - dt / .80f); Place(e); if (e <= 0) { phase = 3; t = 0; b.boarding = 1; b.mover.Teleported(); from = b.transform.position; fromR = b.transform.rotation; } return; }
        // upright again: the door goes shut behind them and they step to their place
        End(out var p, out var r); float k = S(t, 0, .62f); b.transform.SetPositionAndRotation(Vector3.Lerp(from, p, k), Quaternion.Slerp(fromR, r, k)); SetDoor(OPEN * (1 - S(t, .10f, .52f))); if (t > .46f) Shout(false); if (t > .64f) Finish();
    }
    Vector3 from, lastP; bool placed, mine; Quaternion fromR = Quaternion.identity; void End(out Vector3 p, out Quaternion r) { var par = b.transform.parent; if (par && par.GetComponent<Player>()) { p = par.position; r = par.rotation; } else { p = endP; r = endR; } }
    void Shout(bool open) { if (open ? heardOpen : heardShut) return; if (open) heardOpen = true; else heardShut = true; Sfx.At(open ? Sfx.DoorOpen : Sfx.DoorClose, ct.position, .8f, open ? 1 : Random.Range(.95f, 1.05f), 40); }
    void Finish()
    {
        if (done) return; done = true; if (door) { used.Remove(door); var dmg = c ? c.GetComponent<CarDamage>() : null; if (!dmg || dmg.Shut(door)) door.localRotation = rot0; } if (heardOpen && !heardShut && c) Shout(false);
        if (b)
        {
            b.boarding = 0; if (leaving) { End(out var p, out var r); if (b.anim.enabled) { b.transform.SetPositionAndRotation(p, r); if (b.Current == "Sit") b.Play("Idle", .15f); } }
            else if (c && b.transform.parent == ct) { b.transform.localPosition = seatLP; b.transform.localRotation = seatLR; if (b.anim.enabled && b.Current != "Sit") b.Play("Sit", .15f); if (!c.playerDriven || c.driver != b) b.SetShadows(false); }
        }
        Destroy(this);
    }
    void OnDestroy() { Count--; if (!done && door) { used.Remove(door); door.localRotation = rot0; } if (!done && b) b.boarding = 0; }

    // ------------------------------------------------------------------ arms, legs and back on top of the pose
    static void Reach(Transform a, Transform m, Transform z, Vector3 to, Vector3 pole, float w)
    {
        if (!a || !m || !z || w <= 0) return; float la = Vector3.Distance(a.position, m.position), lb = Vector3.Distance(m.position, z.position); var at = to - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .004f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize(); float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var el = a.position + dir * x + pl * hh; var zr = z.rotation; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(m.position - a.position, el - a.position) * a.rotation, w); m.rotation = Quaternion.Slerp(m.rotation, Quaternion.FromToRotation(z.position - m.position, a.position + dir * d - m.position) * m.rotation, w); z.rotation = Quaternion.Slerp(z.rotation, zr, w * .5f);
    }
    void Hand(bool left, Vector3 to, float w) { int i = left ? 0 : 3; Reach(arm[i], arm[i + 1], arm[i + 2], to, Vector3.down + b.transform.right * (left ? -.6f : .6f), w); }
    void LateUpdate()
    {
        if (done || !b || !b.anim.enabled || !c || !spine || !leg[0]) return; bool outerLeft = side < 0;
        if (phase == 2)
        {
            // ducks under the roof
            float duck = Mathf.Pow(Bump(e, .10f, 1.02f), .8f), low = c.halfWidth > 0 && seatLP.y + hip < .55f ? 1.3f : 1; var rt = b.transform.right; spine.rotation = Quaternion.AngleAxis(15 * duck * low, rt) * Quaternion.AngleAxis(side * 7 * duck, b.transform.forward) * spine.rotation; chest.rotation = Quaternion.AngleAxis(12 * duck * low, rt) * Quaternion.AngleAxis(side * 5 * duck, b.transform.forward) * chest.rotation; neck.rotation = Quaternion.AngleAxis(5 * duck, rt) * neck.rotation;
            // feet: the inner one over the sill first, the outer one follows when the body sits
            float wIn = S(e, .12f, .54f), wOut = S(e, .60f, .97f); int inner = outerLeft ? 1 : 0, outer = 1 - inner; var pi = Vector3.Lerp(foot0In, foot1[inner], wIn) + Vector3.up * (.17f * Bump(e, .12f, .54f)); var po = Vector3.Lerp(foot0Out, foot0Mid, S(e, 0, .20f)) + Vector3.up * (.07f * Bump(e, 0, .20f)); po = Vector3.Lerp(po, foot1[outer], wOut) + Vector3.up * (.17f * Bump(e, .60f, .97f)); float w = S(e, 0, .06f) * (1 - S(e, .96f, 1)); var kn = b.transform.forward + b.transform.up * .25f; Reach(leg[inner * 3], leg[inner * 3 + 1], leg[inner * 3 + 2], ct.TransformPoint(pi), kn - b.transform.right * (side * -.05f), w); Reach(leg[outer * 3], leg[outer * 3 + 1], leg[outer * 3 + 2], ct.TransformPoint(po), kn + b.transform.right * (side * .18f), w);
        }
        // the hands: one on the handle outside, the other on the inside; they let go softly
        if (!door) return; float hIn = 0, hOut = 0; if (phase == 2) hOut = e > .04f && e < .46f ? .85f : 0; else if (phase == 1) { if (leaving) hOut = t < .30f ? 1 : 0; else hIn = t < .26f ? 1 : 0; } else if (phase == 3) { if (leaving) hIn = t > .04f && t < .36f ? 1 : 0; else hOut = t < .36f ? 1 : 0; }
        float dt = Time.deltaTime * Mathf.Min(rush, 2); wHandle = Mathf.MoveTowards(wHandle, hIn, dt * 6); wPull = Mathf.MoveTowards(wPull, hOut, dt * 6); if (wHandle > 0) Hand(!outerLeft, door.TransformPoint(handle), S(wHandle, 0, 1)); if (wPull > 0) Hand(outerLeft, door.TransformPoint(pull), S(wPull, 0, 1));
    }
}
