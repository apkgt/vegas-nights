using System.Collections.Generic;
using UnityEngine;

// Crash damage. Metal bends where it is hit, the bonnet, boot and doors spring open, swing about and fall off, bumpers drop,
// windows shatter, lights go out and tyres go flat. Works on every vehicle; models with separate panels get all of it.
public class CarDamage : MonoBehaviour
{
    class Skin { public MeshFilter mf; public Mesh orig, mesh; public Vector3[] v, o; public Transform t; public bool dirty; }
    class Panel { public Transform t; public Quaternion rot0; public Vector3 pos0; public float hp = 1, ang, angV, limit; public bool open, off; public int kind; public Vector3 axis; }      // kind 0 bonnet, 1 boot, 2 left door, 3 right door, 4 bumper
    readonly List<Skin> skins = new List<Skin>(); readonly List<Panel> panels = new List<Panel>(); readonly List<Renderer> glass = new List<Renderer>();
    Car car; Vector3 lastVel; public readonly bool[] lightOut = new bool[2]; public int Dents { get; private set; } public int Loose { get; private set; } public int Broken { get; private set; }

    public void Init(Car c)
    {
        car = c;
        foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || mf.name.StartsWith("Wheel") || mf.name.Contains("Track") || !mf.sharedMesh.isReadable) continue;
            if (mf.name.StartsWith("Glass_")) { var r = mf.GetComponent<Renderer>(); if (r) glass.Add(r); continue; }
            skins.Add(new Skin { mf = mf, orig = mf.sharedMesh, t = mf.transform });
        }
        void P(string n, int kind, float limit) { var t = HumanBody.Find(transform, n); if (t) panels.Add(new Panel { t = t, rot0 = t.localRotation, pos0 = t.localPosition, kind = kind, limit = limit }); }
        P("Hood", 0, 68); P("Trunk", 1, c.type == CarType.Pickup ? 92 : 75); P("Door_FL", 2, 72); P("Door_RL", 2, 70); P("Door_FR", 3, 72); P("Door_RR", 3, 70); P("Bumper_F", 4, 0); P("Bumper_R", 4, 0);
    }
    static bool Near(Transform t, Vector3 p, float r) { var mr = t.GetComponent<Renderer>(); return mr ? (mr.bounds.ClosestPoint(p) - p).sqrMagnitude < r * r : (t.position - p).sqrMagnitude < r * r; }

    // How far each side has been pushed in so far (front, rear, left, right, roof), in metres.
    readonly float[] crush = new float[5]; static readonly float[] MAXCRUSH = { .62f, .55f, .30f, .30f, .24f };
    // A hit: world contact point, direction into the car, closing speed, share of the energy this car takes, and how wide the contact is.
    // The metal between the contact and the firewall folds up like a crumple zone. Returns how far the collision box should give way.
    public float Hit(Vector3 p, Vector3 dir, float vn, float massK, float span)
    {
        if (car.tracked) return 0; float e = Mathf.Max(0, vn - 2.6f) * massK; if (e <= 0) return 0; dir.Normalize();
        var l = transform.InverseTransformPoint(p); var ld = transform.InverseTransformDirection(dir); int side = Mathf.Abs(ld.y) > .72f ? 4 : Mathf.Abs(ld.z) > Mathf.Abs(ld.x) * .8f ? (ld.z < 0 ? 0 : 1) : ld.x > 0 ? 2 : 3;
        float stiff = car.type == CarType.Truck ? .25f : 1, want = Mathf.Min(e * .021f * stiff, MAXCRUSH[side] - crush[side]); float cover = Mathf.Clamp01(span / (side < 2 ? car.halfWidth * 1.5f : car.halfLength * 1.1f)); float D = Mathf.Max(want, Mathf.Min(.05f, e * .004f));
        if (D > .006f) Deform(p, dir, D, Mathf.Lerp(.34f + D * .5f, car.halfWidth * 1.3f, cover), Mathf.Clamp(D * 3.4f, .25f, 1.5f));
        if (want > 0) crush[side] += want * Mathf.Lerp(.45f, 1, cover);
        if (e > 3 && Mathf.Abs(l.z) > car.halfLength * .5f && l.z > 0) { if (cover > .7f) lightOut[0] = lightOut[1] = true; else lightOut[l.x < 0 ? 0 : 1] = true; }
        foreach (var q in panels) { if (q.off || !Near(q.t, p, .5f + e * .03f + cover * .4f)) continue; q.hp -= e * (q.kind == 4 ? .05f : q.kind == 0 && side == 0 ? .055f : .04f); if (q.hp < .62f && !q.open && q.kind != 4) { q.open = true; q.angV = Random.Range(30, 110); Loose++; } if (q.hp < .05f || q.kind == 4 && q.hp < .35f) Detach(q, dir * -1.5f + Vector3.up * Random.Range(.5f, 2.2f)); }
        if (e > 4.5f) foreach (var g in glass) if (g.enabled && Near(g.transform, p, .4f + e * .06f + cover * .4f) && Random.value < e * .075f) Shatter(g, dir);
        if (e > 5) { Fx.Scrape(p, dir, e * .6f); if (side == 0 && crush[0] > .28f && !leak) { leak = true; } }
        return want * Mathf.Lerp(.35f, 1, cover);
    }
    // a fist, a boot, somebody standing or landing on it: a small local dent where it happened (k 0.3 a step .. 3 a hard landing)
    public void Dent(Vector3 p, Vector3 dir, float k) { if (car.tracked) return; k = Mathf.Clamp(k, .1f, 3.5f); Deform(p, dir.normalized, .011f * k, .07f + .05f * k, .1f + .03f * k); }
    bool leak; float steamT; public float Crush(int side) => crush[side]; public bool Shut(Transform t) { foreach (var q in panels) if (q.t == t) return !q.open && !q.off; return true; }
    public void BulletAt(Vector3 p, Vector3 dir)
    {
        foreach (var g in glass) if (g.enabled && Near(g.transform, p, .14f)) { Shatter(g, dir); return; }
        car.TyreHit(p); if (Random.value < .3f) Deform(p, dir, .016f, .05f, .12f);
    }
    public void Blast(Vector3 from, float power)
    {
        var d = (transform.position - from); d.y *= .4f; d.Normalize(); for (int i = 0; i < 3; i++) Deform(transform.position - d * car.halfWidth + Random.insideUnitSphere * .9f + Vector3.up * .7f, (d + Random.insideUnitSphere * .4f).normalized, Mathf.Clamp(power * .0011f, .02f, .3f), .7f, .8f);
        foreach (var g in glass) if (g.enabled && Random.value < power * .006f) Shatter(g, d); foreach (var q in panels) { if (q.off) continue; q.hp -= power * .004f * Random.value; if (q.hp < .55f && q.kind != 4) q.open = true; if (q.hp < .1f) Detach(q, d * 5 + Vector3.up * 3); }
    }
    public void Wreck()
    {
        for (int i = 0; i < 9; i++) Deform(transform.position + transform.rotation * new Vector3(Random.Range(-1f, 1f) * car.halfWidth, Random.Range(.5f, 1.4f), Random.Range(-1f, 1f) * car.halfLength), (Random.insideUnitSphere + Vector3.down * .5f).normalized, Random.Range(.06f, .24f), .8f, .7f);
        foreach (var g in glass) if (g.enabled) Shatter(g, Vector3.up); foreach (var q in panels) if (!q.off) { if (Random.value < .55f) Detach(q, Vector3.up * Random.Range(4f, 10f) + Random.insideUnitSphere * 5); else q.open = true; }
    }

    static float Nz(float a, float b) => Mathf.PerlinNoise(a + 100, b + 100) - .5f;
    // Everything within `radius` of the line of impact and `depth` behind the contact is folded up: the skin moves the full amount,
    // the firewall not at all, with buckles in between.
    void Deform(Vector3 p, Vector3 dir, float amount, float radius, float depth)
    {
        Dents++; if (Game.I && Game.I.cam && (Game.I.cam.transform.position - p).sqrMagnitude > 75 * 75) return; float R2 = radius + Mathf.Max(.22f, radius * .45f); var up = transform.up;
        foreach (var s in skins)
        {
            if (!s.mf || s.t.parent == null || !s.t.gameObject.activeInHierarchy) continue; var mr = s.mf.GetComponent<Renderer>(); if (mr && (mr.bounds.ClosestPoint(p + dir * depth * .4f) - (p + dir * depth * .4f)).sqrMagnitude > (R2 + depth) * (R2 + depth)) continue;
            float sc = Mathf.Max(1e-4f, Mathf.Abs(s.t.lossyScale.x)); Vector3 lp = s.t.InverseTransformPoint(p), ld = s.t.InverseTransformDirection(dir), lu = s.t.InverseTransformDirection(up), lr = Vector3.Cross(lu, ld); bool any = false;
            if (s.v == null) { s.o = s.orig.vertices; s.v = (Vector3[])s.o.Clone(); }
            var v = s.v; var o = s.o; float max = .72f / sc, inv = 1 / sc;
            for (int i = 0; i < v.Length; i++)
            {
                float dx = (v[i].x - lp.x) * sc, dy = (v[i].y - lp.y) * sc, dz = (v[i].z - lp.z) * sc, along = dx * ld.x + dy * ld.y + dz * ld.z; if (along > depth || along < -.45f) continue;
                float lx = dx - ld.x * along, ly = dy - ld.y * along, lz = dz - ld.z * along, lat = Mathf.Sqrt(lx * lx + ly * ly + lz * lz); if (lat > R2) continue;
                float wl = lat < radius ? 1 : 1 - (lat - radius) / (R2 - radius); wl = wl * wl * (3 - 2 * wl); float wd = 1 - Mathf.Clamp01(along / depth); float w = wl * wd; if (w < .004f) continue;
                float ox = o[i].x * sc, oy = o[i].y * sc, oz = o[i].z * sc, n1 = Nz(ox * 4.1f + oy * 2.7f, oz * 4.1f - oy * 3.3f), n2 = Nz(ox * 9.3f - oz * 3.1f, oy * 8.7f + oz * 6.1f), fold = Mathf.Sin(along * 17f + n1 * 5f) * .5f + n2;
                var mv = ld * (amount * w * (1 + n1 * .55f)) + lu * (amount * w * fold * .30f) + lr * (amount * w * (n1 + n2) * .30f); var nv = v[i] + mv * inv; var off = nv - o[i]; float m = off.magnitude; if (m > max) nv = o[i] + off * (max / m); v[i] = nv; any = true;
            }
            if (any) s.dirty = true;
        }
    }
    // Meshes are rebuilt at most once a frame, however many hits a crash has.
    void LateUpdate()
    {
        foreach (var s in skins) { if (!s.dirty || !s.mf) continue; s.dirty = false; if (!s.mesh) { s.mesh = Instantiate(s.orig); s.mesh.MarkDynamic(); s.mf.sharedMesh = s.mesh; } s.mesh.vertices = s.v; s.mesh.RecalculateNormals(); s.mesh.RecalculateBounds(); }
        if (leak && car && !car.dead) { steamT -= Time.deltaTime; if (steamT <= 0) { steamT = .11f; Fx.Dust(car.EnginePos + Random.insideUnitSphere * .2f, Vector3.up * 1.4f + car.rb.linearVelocity * .4f, Random.Range(.35f, .7f), .16f); } }
    }
    public void BreakWindshield(Vector3 dir) { foreach (var g in glass) if (g && g.enabled && g.name == "Glass_Windshield") Shatter(g, dir); }
    void Shatter(Renderer g, Vector3 dir) { Broken++; var b = g.bounds; g.enabled = false; Fx.Glass(b, dir, car.rb ? car.rb.linearVelocity : Vector3.zero); Sfx.At(b.size.magnitude > 1.2f ? Sfx.GlassBig : Sfx.GlassBreak, b.center, .8f, Random.Range(.9f, 1.15f), 70); }
    void Detach(Panel q, Vector3 kick)
    {
        if (q.off) return; q.off = true; Loose++; var t = q.t; var go = Instantiate(t.gameObject, t.position, t.rotation); go.transform.localScale = t.lossyScale; go.name = "debris " + t.name; t.gameObject.SetActive(false); foreach (var g in t.GetComponentsInChildren<Renderer>(true)) if (glass.Contains(g)) g.enabled = false;
        var mf = go.GetComponent<MeshFilter>(); if (!mf) { Destroy(go); return; } var bc = go.AddComponent<BoxCollider>(); bc.center = mf.sharedMesh.bounds.center; bc.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * .04f); var rb = go.AddComponent<Rigidbody>(); rb.mass = q.kind == 4 ? 9 : 19; rb.linearVelocity = (car.rb ? car.rb.GetPointVelocity(t.position) : Vector3.zero) + kick; rb.angularVelocity = Random.insideUnitSphere * 6; rb.angularDamping = .3f; go.layer = Game.LRag; foreach (Transform c in go.transform) c.gameObject.layer = Game.LRag; Destroy(go, 45); Sfx.At(Sfx.Clang, t.position, .8f, .7f, 80);
    }
    // Loose panels are moved by the car's own motion and by the wind.
    void Update()
    {
        if (!car || !car.rb || panels.Count == 0) return; float dt = Time.deltaTime; if (dt <= 0) return; var vel = car.rb.linearVelocity; var acc = transform.InverseTransformDirection((vel - lastVel) / dt); lastVel = vel; acc = Vector3.ClampMagnitude(acc, 60); float fwd = Vector3.Dot(vel, transform.forward), yaw = Vector3.Dot(car.rb.angularVelocity, transform.up);
        foreach (var q in panels)
        {
            if (!q.open || q.off) continue; float a = 0;
            switch (q.kind)
            {
                case 0: a = -42 + Mathf.Max(0, fwd) * Mathf.Max(0, fwd) * .42f - acc.y * 3; break;                        // wind gets under the bonnet
                case 1: a = -24 + Mathf.Max(0, -fwd) * 4 + Mathf.Abs(acc.z) * 1.5f + (car.type == CarType.Pickup ? 60 : 0); break;
                case 2: a = -acc.z * -3.2f + acc.x * 4.5f + yaw * 60 - Mathf.Max(0, fwd) * 3.2f; break;
                case 3: a = -acc.z * -3.2f - acc.x * 4.5f - yaw * 60 - Mathf.Max(0, fwd) * 3.2f; break;
            }
            q.angV += (a * 4 - q.angV * 1.6f) * dt; q.ang += q.angV * dt; if (q.ang < 1.5f) { q.ang = 1.5f; q.angV = Mathf.Abs(q.angV) * .25f; } if (q.ang > q.limit) { q.ang = q.limit; q.angV *= -.3f; if (q.kind == 0 && fwd > 24 && Random.value < .02f) { Detach(q, Vector3.up * 5 - transform.forward * 2); continue; } }
            var ax = q.kind == 0 ? transform.right : q.kind == 1 ? (car.type == CarType.Pickup ? -transform.right : -transform.right) : transform.up; float sg = q.kind == 0 ? -1 : q.kind == 1 ? (car.type == CarType.Pickup ? 1 : -1) : q.kind == 2 ? 1 : -1;
            q.t.localRotation = Quaternion.AngleAxis(sg * q.ang, q.t.parent.InverseTransformDirection(ax)) * q.rot0;
        }
    }
    public void Repair()
    {
        foreach (var s in skins) if (s.v != null && s.mf) { s.mf.sharedMesh = s.orig; if (s.mesh) Destroy(s.mesh); s.mesh = null; s.v = s.o = null; s.dirty = false; }
        foreach (var q in panels) { q.off = q.open = false; q.hp = 1; q.ang = q.angV = 0; q.t.gameObject.SetActive(true); q.t.localRotation = q.rot0; } foreach (var g in glass) g.enabled = true; lightOut[0] = lightOut[1] = false; Dents = Loose = Broken = 0; leak = false; for (int i = 0; i < 5; i++) crush[i] = 0;
    }
    void OnDestroy() { foreach (var s in skins) if (s.mesh) Destroy(s.mesh); }
}
