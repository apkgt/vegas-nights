using System.Collections.Generic;
using UnityEngine;

// Physics body for a person: capsules on the bones joined by limited joints (knees and elbows only bend the right way).
// Built when someone is shot, blown up or hit by a car. The living get back up from wherever they ended, the dead stay.
public class Ragdoll : MonoBehaviour
{
    class Part { public Transform t; public Rigidbody rb; public Collider c; }
    readonly List<Part> parts = new List<Part>(); HumanBody h; Transform hips, chest, head; float still, age; bool frozen; CapsuleCollider cap;
    static PhysicsMaterial phys;
    readonly List<(Transform t, Vector3 p)> rest = new List<(Transform, Vector3)>(); Transform hipsRest; public bool Rising => blend >= 0;
    readonly List<(Transform t, Quaternion q)> pose = new List<(Transform, Quaternion)>(); Vector3 hipPos; float blend = -1, upT; string clip; System.Action done; float upLen = 1.8f;
    public bool Settled => still > .7f && age > 1.4f; public float Age => age; public Vector3 Center => hips ? hips.position : transform.position;

    public static Ragdoll Go(HumanBody body, Vector3 vel, Vector3 spin)
    {
        var r = body.GetComponent<Ragdoll>(); if (r && r.blend < 0 && r.parts.Count > 0) { foreach (var p in r.parts) if (p.rb) p.rb.linearVelocity += vel * .5f; r.still = 0; return r; }
        if (!r) r = body.gameObject.AddComponent<Ragdoll>(); r.Build(body, vel, spin); return r;
    }
    // Solid shapes sized from the skeleton itself. They live on their own layer, which collides with itself, so an arm stops
    // at the ribs instead of sinking into them.
    Part Body(string bone, float mass)
    {
        var t = HumanBody.Find(transform, bone); if (!t) return null; var rb = t.gameObject.AddComponent<Rigidbody>(); rb.mass = mass; rb.linearDamping = .08f; rb.angularDamping = 1.6f; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; rb.maxDepenetrationVelocity = 3; rb.solverIterations = 22; rb.solverVelocityIterations = 6; rb.maxAngularVelocity = 18;
        t.gameObject.layer = Game.LRag; var p = new Part { t = t, rb = rb }; parts.Add(p); var bump = t.GetComponent<BodyBump>(); if (!bump) bump = t.gameObject.AddComponent<BodyBump>(); bump.body = h; return p;
    }
    static float Scale(Transform t) => Mathf.Max(1e-4f, (Mathf.Abs(t.lossyScale.x) + Mathf.Abs(t.lossyScale.y) + Mathf.Abs(t.lossyScale.z)) / 3f);
    GameObject Shape(Part p, Vector3 center, Quaternion rot) { var g = new GameObject("shape") { layer = Game.LRag }; g.transform.SetParent(p.t, false); g.transform.SetPositionAndRotation(center, rot); float s = Scale(p.t); g.transform.localScale = Vector3.one / s; shapes.Add(g); return g; }
    void Box(Part p, Vector3 center, Quaternion rot, Vector3 size) { if (p == null) return; var c = Shape(p, center, rot).AddComponent<BoxCollider>(); c.size = size; c.sharedMaterial = phys; if (!p.c) p.c = c; }
    void Cap(Part p, Vector3 a, Vector3 b, float r, float trimA, float trimB)
    {
        if (p == null) return; var d = b - a; float len = d.magnitude; if (len < 1e-3f) return; d /= len; a += d * trimA; b -= d * trimB; len = Vector3.Distance(a, b); var c = Shape(p, (a + b) * .5f, Quaternion.FromToRotation(Vector3.up, d)).AddComponent<CapsuleCollider>(); c.direction = 1; c.radius = r; c.height = len + r * 2; c.sharedMaterial = phys; if (!p.c) p.c = c;
    }
    void Ball(Part p, Vector3 c, float r) { if (p == null) return; var s = Shape(p, c, Quaternion.identity).AddComponent<SphereCollider>(); s.radius = r; s.sharedMaterial = phys; if (!p.c) p.c = s; }
    // Joint with limits per axis (degrees) and muscles that hold the pose for a moment and then let go.
    void Link(Part p, Part parent, Vector3 axisW, Vector3 axis2W, float lowX, float highX, float y, float z, float spring)
    {
        if (p == null || parent == null) return; var j = p.t.gameObject.AddComponent<ConfigurableJoint>(); j.connectedBody = parent.rb; j.axis = p.t.InverseTransformDirection(axisW); j.secondaryAxis = p.t.InverseTransformDirection(axis2W);
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked; j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Limited; j.lowAngularXLimit = new SoftJointLimit { limit = lowX }; j.highAngularXLimit = new SoftJointLimit { limit = highX }; j.angularYLimit = new SoftJointLimit { limit = y }; j.angularZLimit = new SoftJointLimit { limit = z };
        j.rotationDriveMode = RotationDriveMode.Slerp; j.projectionMode = JointProjectionMode.PositionAndRotation; j.projectionDistance = .02f; j.projectionAngle = 12; j.enablePreprocessing = false; j.enableCollision = false; muscles.Add((j, spring)); Tone(j, spring, 1);
    }
    static void Tone(ConfigurableJoint j, float spring, float k) => j.slerpDrive = new JointDrive { positionSpring = spring * k, positionDamper = 1.2f + spring * .05f * k, maximumForce = 400 };
    // Knee or elbow: bends one way only, from the straight limb to `max` degrees of flexion.
    void Bend(Part p, Part parent, Vector3 dirW, float max, float spring)
    {
        if (p == null || parent == null) return; var up = (p.t.position - parent.t.position).normalized; var ch = p.t.childCount > 0 ? p.t.GetChild(0) : null; var low = ch ? (ch.position - p.t.position).normalized : up; var axis = Vector3.Cross(up, low); float flex = Vector3.Angle(up, low);
        if (axis.sqrMagnitude < .01f || Vector3.Dot(Vector3.Cross(up, dirW), axis) < 0 && flex < 12) axis = Vector3.Cross(up, dirW); if (axis.sqrMagnitude < 1e-4f) axis = transform.right; axis.Normalize(); if (Vector3.Dot(Quaternion.AngleAxis(20, axis) * up - up, dirW) < 0 && flex < 12) axis = -axis;
        var ax2 = Vector3.Cross(axis, low).normalized; Link(p, parent, axis, ax2, -Mathf.Max(4, max - flex), flex + 1, 5, 8, spring);
    }
    readonly List<GameObject> shapes = new List<GameObject>(); readonly List<(ConfigurableJoint j, float spring)> muscles = new List<(ConfigurableJoint, float)>(); float tone;
    void Build(HumanBody body, Vector3 vel, Vector3 spin)
    {
        h = body; if (!phys) phys = new PhysicsMaterial("body") { dynamicFriction = .7f, staticFriction = .8f, bounciness = .01f, frictionCombine = PhysicsMaterialCombine.Average };
        Clear(); age = still = 0; tone = 1; blend = -1; frozen = false; rest.Clear(); foreach (var t in h.anim.GetComponentsInChildren<Transform>()) if (t != h.anim.transform) rest.Add((t, t.localPosition)); h.anim.enabled = false; h.SetOffscreen(true); cap = GetComponent<CapsuleCollider>(); if (cap) cap.enabled = false;
        Transform B(string n) => HumanBody.Find(transform, n); Vector3 P(string n) { var t = B(n); return t ? t.position : transform.position + Vector3.up; }
        Part pH = Body("hips", 13), pS = Body("spine", 9), pC = Body("chest", 16), pN = Body("head", 5), uL = Body("upperarm.L", 2.4f), uR = Body("upperarm.R", 2.4f), fL = Body("forearm.L", 1.9f), fR = Body("forearm.R", 1.9f), tL = Body("thigh.L", 8.5f), tR = Body("thigh.R", 8.5f), sL = Body("shin.L", 4), sR = Body("shin.R", 4), oL = Body("foot.L", 1.2f), oR = Body("foot.R", 1.2f);
        hips = pH?.t; chest = pC?.t; head = pN?.t; if (!hips || !chest) return;
        // trunk
        Vector3 shL = P("upperarm.L"), shR = P("upperarm.R"), hpL = P("thigh.L"), hpR = P("thigh.R"), nk = P("neck"), cp = chest.position, hp = hips.position, sp = P("spine"); float sw = Vector3.Distance(shL, shR), hw = Vector3.Distance(hpL, hpR), k = Mathf.Clamp(sw / .36f, .75f, 1.2f);
        Quaternion Frame(Vector3 up, Vector3 rt) { up.Normalize(); var f = Vector3.Cross(rt.normalized, up); return Quaternion.LookRotation(f, up); }
        var qc = Frame(nk - cp, shR - shL); float ch = Vector3.Distance(nk, cp); Box(pC, Vector3.Lerp(cp, nk, .46f), qc, new Vector3(sw * .84f, ch * 1.02f, .215f * k));
        var qs = Frame(cp - sp, shR - shL); float sh = Vector3.Distance(cp, sp); Box(pS, Vector3.Lerp(sp, cp, .5f), qs, new Vector3(sw * .80f, sh * .96f, .20f * k));
        var qh = Frame(sp - hp, hpR - hpL); Box(pH, hp + qh * new Vector3(0, .015f, -.005f) * k, qh, new Vector3(hw + .15f * k, .20f * k, .205f * k));
        var hd = P("head"); Ball(pN, hd + (hd - nk).normalized * .085f * k, .1f * k);
        // limbs; the capsules stop short of the joints so neighbours do not fight
        void Limbs(Part u, Part f, Part th, Part s, Part o, string sd)
        {
            Vector3 a = P("upperarm." + sd), e = P("forearm." + sd), w = P("hand." + sd), kn = P("shin." + sd), an = P("foot." + sd), hj = P("thigh." + sd); Cap(u, a, e, .046f * k, .05f * k, .012f * k); Cap(f, e, w, .037f * k, .012f * k, 0); var hb = B("hand." + sd); if (hb) { var fwd = (w - e).normalized; Cap(f, w, w + fwd * .13f * k, .034f * k, .02f * k, .02f * k); }
            Cap(th, hj, kn, .074f * k, .085f * k, .03f * k); Cap(s, kn, an, .051f * k, .03f * k, .03f * k); var ft = B("foot." + sd); if (ft && o != null) { var sf = transform.forward; Box(o, an + sf * .06f * k - Vector3.up * .035f * k, Quaternion.LookRotation(sf, Vector3.up), new Vector3(.085f, .065f, .24f) * k); }
        }
        Limbs(uL, fL, tL, sL, oL, "L"); Limbs(uR, fR, tR, sR, oR, "R");
        // adjacent-but-one parts overlap by nature: shoulders against the spine, thighs against each other's hip box
        void Skip(Part a, Part b) { if (a == null || b == null) return; foreach (var x in a.t.GetComponentsInChildren<Collider>(true)) if (x.transform.parent == a.t) foreach (var y in b.t.GetComponentsInChildren<Collider>(true)) if (y.transform.parent == b.t) Physics.IgnoreCollision(x, y); }
        Skip(pH, pS); Skip(pS, pC); Skip(pH, pC); Skip(pN, pC); Skip(uL, pC); Skip(uR, pC); Skip(tL, pH); Skip(tR, pH); Skip(tL, pS); Skip(tR, pS); Skip(uL, fL); Skip(uR, fR); Skip(tL, sL); Skip(tR, sR); Skip(sL, oL); Skip(sR, oR); Skip(tL, oL); Skip(tR, oR); Skip(tL, tR);
        var R = (shR - shL).normalized; var U = (nk - hp).normalized; var F = Vector3.Cross(R, U).normalized;
        Link(pS, pH, R, U, -28, 14, 16, 12, 55); Link(pC, pS, R, U, -24, 12, 18, 12, 55); Link(pN, pC, R, U, -40, 34, 38, 24, 14);
        Arm(uL, -1); Arm(uR, 1); void Arm(Part u, int side) => Link(u, pC, R, (P(side < 0 ? "forearm.L" : "forearm.R") - u.t.position).normalized, -48, 130, 60, 66, 9);
        Link(tL, pH, R, (P("shin.L") - hpL).normalized, -22, 88, 20, 28, 26); Link(tR, pH, R, (P("shin.R") - hpR).normalized, -22, 88, 20, 28, 26);
        Bend(fL, uL, F, 138, 7); Bend(fR, uR, F, 138, 7); Bend(sL, tL, -F, 132, 18); Bend(sR, tR, -F, 132, 18); Link(oL, sL, R, F, -32, 20, 10, 12, 6); Link(oR, sR, R, F, -32, 20, 10, 12, 6);
        foreach (var p in parts) { p.rb.linearVelocity = vel + Vector3.Cross(spin, p.t.position - hp); p.rb.angularVelocity = spin * .4f; }
    }
    // a limb came off: its bodies, joints and shapes go
    public void Detach(Transform root)
    {
        for (int i = parts.Count - 1; i >= 0; i--) { var p = parts[i]; if (!p.t || p.t != root && !p.t.IsChildOf(root)) continue; foreach (var j in p.t.GetComponents<Joint>()) DestroyImmediate(j); foreach (var g in shapes) if (g && g.transform.parent == p.t) g.SetActive(false); if (p.rb) DestroyImmediate(p.rb); parts.RemoveAt(i); } muscles.RemoveAll(m => !m.j); rest.RemoveAll(x => !x.t || x.t != root && x.t.IsChildOf(root));
    }
    public Rigidbody Nearest(Vector3 p) { Rigidbody b = null; float bd = 1e9f; foreach (var x in parts) if (x.rb) { float d = x.c ? (x.c.ClosestPoint(p) - p).sqrMagnitude : (x.t.position - p).sqrMagnitude; if (d < bd) { bd = d; b = x.rb; } } return b; }
    public void Impulse(Vector3 at, Vector3 imp) { var rb = Nearest(at); if (rb) rb.AddForceAtPosition(imp, at, ForceMode.Impulse); }
    void Clear()
    {
        foreach (var p in parts) { if (!p.t) continue; foreach (var j in p.t.GetComponents<Joint>()) DestroyImmediate(j); if (p.rb) DestroyImmediate(p.rb); }
        foreach (var g in shapes) if (g) DestroyImmediate(g); shapes.Clear(); muscles.Clear(); parts.Clear();
    }
    void FixedUpdate()
    {
        if (parts.Count == 0 || frozen) return; age += Time.fixedDeltaTime;
        // the body goes limp: muscles fade over the first second
        float want = Mathf.Lerp(1, .04f, Mathf.Clamp01(age / .9f)); if (Mathf.Abs(want - tone) > .05f || want <= .04f && tone > .04f) { tone = want; foreach (var (j, sp) in muscles) if (j) Tone(j, sp, tone); }
 float v = 0; foreach (var p in parts) if (p.rb) v = Mathf.Max(v, p.rb.linearVelocity.magnitude);
        still = v < .35f ? still + Time.fixedDeltaTime : 0;
        if (hips && hips.position.y < -6) { foreach (var p in parts) if (p.rb) { p.rb.position += Vector3.up * 8; p.rb.linearVelocity = Vector3.zero; } }
    }
    // The dead stop costing physics once they have come to rest.
    public void Freeze() { if (frozen) return; frozen = true; foreach (var p in parts) if (p.rb) { p.rb.isKinematic = true; } }

    // The living: stand up from here. onDone is called when they are on their feet again.
    public void GetUp(System.Action onDone)
    {
        if (blend >= 0 || !hips || !chest) return; done = onDone;
        bool faceUp = Vector3.Dot(ChestForward(), Vector3.up) > 0; clip = faceUp ? "GetUpBack" : "GetUpFront";
        pose.Clear(); foreach (var t in h.GetComponentsInChildren<Transform>()) if (t != transform && !t.GetComponent<Renderer>()) pose.Add((t, t.localRotation));
        Restore(); var hp = hips.position; var along = (head ? head.position : chest.position) - hips.position; along.y = 0; if (along.sqrMagnitude < .01f) along = transform.forward; along.Normalize();
        Clear(); var fw = faceUp ? -along : along;                                  // on the back the head points backwards
        var gg = PeopleLook.G(h.variant); float sc = Mathf.Max(.5f, h.anim.transform.lossyScale.y); Vector3 off = (faceUp ? new Vector3(gg.bx, 0, gg.bz) : new Vector3(gg.fx, 0, gg.fz)) * sc; float headYaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg, rootYaw = headYaw - (faceUp ? gg.ba : gg.fa); upLen = faceUp ? gg.bt : gg.ft; var rq = Quaternion.Euler(0, rootYaw, 0); fw = rq * Vector3.forward;
        float gy = Physics.Raycast(hp + Vector3.up * .8f, Vector3.down, out var g, 4, Game.GroundMask, QueryTriggerInteraction.Ignore) ? g.point.y : 0;
        var parentPos = new Vector3(hp.x, gy, hp.z) - rq * off; transform.SetPositionAndRotation(parentPos, Quaternion.LookRotation(fw)); hipPos = hp;
        h.anim.enabled = true; h.PlayOnce(clip); blend = 0; upT = 0; if (cap) cap.enabled = true;
    }
    Vector3 ChestForward()
    {
        var sl = HumanBody.Find(transform, "upperarm.L"); var sr = HumanBody.Find(transform, "upperarm.R"); if (!sl || !sr || !hips) return Vector3.up;
        return Vector3.Cross(sr.position - sl.position, chest.position - hips.position).normalized;      // right x up = forward (Unity is left-handed)
    }
    void LateUpdate()
    {
        if (blend < 0) return; float dt = Time.deltaTime; upT += dt; blend = Mathf.Min(1, blend + dt / .55f); float k = Mathf.SmoothStep(0, 1, blend);
        if (blend < 1)
        {
            foreach (var (t, q) in pose) if (t) t.localRotation = Quaternion.Slerp(q, t.localRotation, k);
            if (hips) hips.position = Vector3.Lerp(hipPos, hips.position, k);
        }
        if (upT > upLen - .05f)
        {
            h.Play("Idle", .4f); h.SetOffscreen(false); blend = -1; pose.Clear(); var cb = done; Destroy(this); cb?.Invoke();
        }
    }
    // physics may have pulled the bones slightly apart: put them back on their joints (rotations are left alone)
    void Restore() { foreach (var (t, p) in rest) if (t && t != hips) t.localPosition = p; }
    void OnDestroy() { Clear(); Restore(); }
}
