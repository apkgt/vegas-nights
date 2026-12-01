using System.Collections.Generic;
using UnityEngine;

// Cold-gas thrusters of the roadster: a billion PSI in the tank, a thousand of them used every second they fire.
// Shift: rear thrusters (front ones when you brake, side ones in a corner). Q: the ones underneath lift the car off the ground;
// in the air the pedals pitch it and the steering turns it, and it levels itself.
public class Thrusters : MonoBehaviour
{
    public const double FULL = 1e9, USE = 1000; public double psi = FULL; public bool boost, lift; public bool Firing { get; private set; } public double used; public float Thrust { get; private set; }
    Car car; Rigidbody rb; class Nozzle { public Vector3 p, d; public float size, on; public Transform core; } readonly List<Nozzle> rear = new List<Nozzle>(), front = new List<Nozzle>(), left = new List<Nozzle>(), right = new List<Nozzle>(), under = new List<Nozzle>(); Material coreM; AudioSource hiss; Light glow; float gasT, rampB, rampL, popT; bool was;
    static Game G => Game.I;
    public bool Airborne => !car.AnyWheel;

    public static Thrusters Add(Car c)
    {
        var t = c.gameObject.AddComponent<Thrusters>(); t.car = c; t.rb = c.rb; t.coreM = Mats.Additive(new Color(.75f, .88f, 1f, .5f), Aliens.Fade);
        void Get(List<Nozzle> l, string pre, int n, Vector3 d, float size, Vector3[] fallback) { for (int i = 0; i < n; i++) { var e = HumanBody.Find(c.transform, pre + i); var p = e ? c.transform.InverseTransformPoint(e.position) : fallback[i % fallback.Length]; l.Add(new Nozzle { p = p, d = d.normalized, size = size * (pre == "Thr_R" && i == 4 ? 1.6f : 1) }); } }
        float L = c.halfLength, W = c.halfWidth; Get(t.rear, "Thr_R", 5, new Vector3(0, -.04f, -1), .12f, new[] { new Vector3(-.34f, .42f, -L), new Vector3(.34f, .42f, -L), new Vector3(-.18f, .42f, -L), new Vector3(.18f, .42f, -L), new Vector3(0, .42f, -L) });
        Get(t.front, "Thr_F", 2, new Vector3(0, -.05f, 1), .09f, new[] { new Vector3(-.5f, .32f, L), new Vector3(.5f, .32f, L) }); Get(t.left, "Thr_L", 2, new Vector3(-1, -.35f, 0), .09f, new[] { new Vector3(-W, .26f, .75f), new Vector3(-W, .26f, -.8f) }); Get(t.right, "Thr_S", 2, new Vector3(1, -.35f, 0), .09f, new[] { new Vector3(W, .26f, .75f), new Vector3(W, .26f, -.8f) });
        Get(t.under, "Thr_D", 4, Vector3.down, .12f, new[] { new Vector3(-.6f, .16f, 1.1f), new Vector3(.6f, .16f, 1.1f), new Vector3(-.6f, .16f, -1.1f), new Vector3(.6f, .16f, -1.1f) });
        foreach (var l in new[] { t.rear, t.front, t.left, t.right, t.under }) foreach (var n in l) { var mb = new MB(); mb.Cyl(Vector3.zero, n.size * 1.5f, n.size * .42f, 1, 14, false); var g = mb.Build("jet", t.coreM, c.transform, false); g.layer = Game.LFx; g.transform.localPosition = n.p; n.core = g.transform; g.SetActive(false); }
        var lg = new GameObject("jet light"); lg.transform.SetParent(c.transform, false); lg.transform.localPosition = new Vector3(0, .6f, -L - .8f); t.glow = lg.AddComponent<Light>(); t.glow.type = LightType.Point; t.glow.range = 9; t.glow.color = new Color(.75f, .88f, 1); t.glow.shadows = LightShadows.None; t.glow.intensity = 0; return t;
    }
    void FixedUpdate()
    {
        if (car && car.Remote && !car.dead) { Shown(); return; } if (!car || car.dead || !car.playerDriven) { boost = lift = Firing = false; rampB = rampL = 0; return; } float dt = Time.fixedDeltaTime; bool dry = psi <= 0; Vector3 f = transform.forward, up = transform.up, v = rb.linearVelocity; float sp = v.magnitude, fwd = Vector3.Dot(v, f); bool air = !car.AnyWheel;
        bool b = boost && !dry, l = lift && !dry, brake = b && car.throttle < -.1f && fwd > 2; rampB = Mathf.MoveTowards(rampB, b ? 1 : 0, dt * 9); rampL = Mathf.MoveTowards(rampL, l ? 1 : 0, dt * 5);
        // ahead, or against the direction of travel
        if (rampB > 0) { if (brake) rb.AddForce(-f * 24 * rampB, ForceMode.Acceleration); else rb.AddForce(f * 27 * rampB * Mathf.Clamp01((150 - fwd) / 35f), ForceMode.Acceleration); if (!air && Mathf.Abs(car.steer) > .1f && sp > 8) { rb.AddForce(transform.right * car.steer * 8 * rampB, ForceMode.Acceleration); rb.AddTorque(up * car.steer * .9f * rampB, ForceMode.Acceleration); } if (!air) rb.AddForce(-up * 6 * rampB, ForceMode.Acceleration); }
        // up; gentler as it climbs, and never out of the sky
        if (rampL > 0) { float cap = Mathf.Clamp01((430 - transform.position.y) / 60f), climb = Mathf.Clamp01((16 - v.y) / 10f); rb.AddForce(Vector3.up * (9.81f + 9 * climb) * rampL * cap, ForceMode.Acceleration); }
        else if (air && rampB > 0) rb.AddForce(Vector3.up * 5.2f * rampB, ForceMode.Acceleration);
        if (air && (rampL > 0 || rampB > 0))
        {
            var av = rb.angularVelocity; float yaw = car.steer * 1.5f, pitch = -car.throttle * .42f; var flat = Vector3.ProjectOnPlane(f, Vector3.up).normalized; if (flat.sqrMagnitude < .1f) flat = f; var want = Quaternion.LookRotation(Quaternion.AngleAxis(-pitch * 40, Vector3.Cross(Vector3.up, flat)) * flat) * Quaternion.Euler(0, 0, -car.steer * 24); var q = want * Quaternion.Inverse(transform.rotation); q.ToAngleAxis(out float ang, out var ax); if (ang > 180) ang -= 360; if (!float.IsNaN(ax.x) && Mathf.Abs(ang) > .01f) rb.AddTorque(ax * (ang * Mathf.Deg2Rad) * 11 - av * 4.4f + Vector3.up * yaw * 4.4f, ForceMode.Acceleration);
            if (l || b) { var h = Vector3.ProjectOnPlane(v, Vector3.up); var side = Vector3.Project(h, transform.right); rb.AddForce(-side * .9f, ForceMode.Acceleration); if (l && !b) rb.AddForce(flat * car.throttle * 7 - h * .12f, ForceMode.Acceleration); }
        }
        Firing = b || l; Thrust = Mathf.Max(rampB, rampL); if (Firing) { double n = System.Math.Min(psi, USE * dt); psi -= n; used += n; }
        void Set(List<Nozzle> list, float k) { foreach (var n in list) n.on = k; }
        Set(rear, brake ? 0 : rampB); Set(front, brake ? rampB : 0); Set(under, rampL); float st = air ? car.steer * Mathf.Max(rampL, rampB) : car.steer * rampB * (sp > 8 ? 1 : 0); Set(left, Mathf.Clamp01(st)); Set(right, Mathf.Clamp01(-st));
    }
    // online: the flames of a roadster somebody else flies (boost and lift come over the network)
    void Shown()
    {
        float dt = Time.fixedDeltaTime, sp = rb.linearVelocity.magnitude; rampB = Mathf.MoveTowards(rampB, boost ? 1 : 0, dt * 9); rampL = Mathf.MoveTowards(rampL, lift ? 1 : 0, dt * 5); bool brake = boost && car.throttle < -.1f && Vector3.Dot(rb.linearVelocity, transform.forward) > 2; Firing = boost || lift; Thrust = Mathf.Max(rampB, rampL);
        foreach (var n in rear) n.on = brake ? 0 : rampB; foreach (var n in front) n.on = brake ? rampB : 0; foreach (var n in under) n.on = rampL; float st = car.steer * rampB * (sp > 8 ? 1 : 0); foreach (var n in left) n.on = Mathf.Clamp01(st); foreach (var n in right) n.on = Mathf.Clamp01(-st);
    }
    void Update()
    {
        float dt = Time.deltaTime; bool on = Firing && car && !car.dead; if (dt <= 0) return; if (on && !was) { Sfx.At(Sfx.AirPop, transform.position, .9f, 1, 120); if (!car.Remote) G.rig.shake = Mathf.Max(G.rig.shake, .16f); } else if (!on && was) Sfx.At(Sfx.AirOff, transform.position, .5f, 1.1f, 60); was = on;
        if (on && !hiss) { hiss = Sfx.Loop(gameObject, Sfx.AirLoop, 0, 180); hiss.spatialBlend = .5f; } if (hiss) { hiss.volume = Mathf.MoveTowards(hiss.volume, on ? .55f + .4f * Thrust : 0, dt * 6); hiss.pitch = .92f + .18f * Thrust; if (!on && hiss.volume <= 0) { Destroy(hiss); hiss = null; } }
        glow.intensity = Mathf.MoveTowards(glow.intensity, on && rear[0].on > 0 ? 6 + 8 * G.night : 0, dt * 60); gasT -= dt; bool puff = gasT <= 0; if (puff) gasT = .016f; var cam = G.cam ? (G.cam.transform.position - transform.position).sqrMagnitude < 160 * 160 : false;
        foreach (var l in new[] { rear, front, left, right, under })
            foreach (var n in l)
            {
                bool f = n.on > .05f && on; if (n.core.gameObject.activeSelf != f) n.core.gameObject.SetActive(f); if (!f) continue; var d = transform.TransformDirection(n.d); n.core.rotation = Quaternion.FromToRotation(Vector3.down, d) * Quaternion.Euler(0, Random.value * 360, 0); float len = (n.size * 9 + .35f) * n.on * Random.Range(.8f, 1.15f); n.core.position = transform.TransformPoint(n.p) + d * len; n.core.localScale = new Vector3(1, len, 1);
                if (puff && cam) { var p = transform.TransformPoint(n.p); Fx.Gas(p + d * .15f, d * Random.Range(15f, 24f) * n.on + rb.linearVelocity * .92f, n.size * 2.6f, .28f, .42f); if (Random.value < .5f) Fx.Gas(p + d * (len + .3f), d * 8 + rb.linearVelocity * .5f, n.size * 6, .7f, .16f); }
            }
        if (on && under[0].on > .1f && Physics.Raycast(transform.position, Vector3.down, out var h, 9, Game.GroundMask, QueryTriggerInteraction.Ignore) && Random.value < dt * 40) { float a = Random.value * 6.283f; Fx.Dust(h.point + Vector3.up * .15f + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.2f, new Vector3(Mathf.Cos(a), .15f, Mathf.Sin(a)) * 9, 1.1f, .3f * (1 - h.distance / 9)); }
    }
    void OnDestroy() { if (coreM) Destroy(coreM); }
}
