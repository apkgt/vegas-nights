using System.Collections.Generic;
using UnityEngine;

// Small physical things the street does to you, ticked once a frame: the wind of big trucks going past, standing on cars, thuds.
public static class Feel
{
    static Game G => Game.I;
    public static int CarHits, Stomps, Gusts; public static float LastGust;
    static readonly Dictionary<Object, float> passed = new Dictionary<Object, float>();
    public static void Init() { CarTop.Init(); CarHits = Stomps = Gusts = 0; passed.Clear(); }
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; var pl = G.player;
        CarTop.Tick(pl); Wind(pl, dt); pl.FeelTick(dt);
    }
    public static void Thud(Vector3 p, float k) { Sfx.At(Sfx.CrashSmall ? Sfx.CrashSmall : Sfx.Clang, p, Mathf.Clamp(.25f + .3f * k, .2f, .9f), Random.Range(.78f, .95f), 35); }
    public static void Creak(Vector3 p) { Sfx.At(Sfx.Clang ? Sfx.Clang : Sfx.CrashSmall, p, .12f, Random.Range(.45f, .55f), 18); }

    // ------------------------------------------------------------------ air pushed by heavy vehicles
    // A lorry at speed pushes a wall of air ahead and to the sides and drags a wake behind: standing a metre or two from the lane
    // it shoves you sideways as the cab goes by and pulls you along after the trailer. Fire engines and army trucks do it too.
    public static float Heavy(Car c) => !c ? 0 : c.type == CarType.FireTruck ? 1 : c.type == CarType.Truck ? .85f : c.type == CarType.Ambulance ? .45f : c.type == CarType.Suv || c.type == CarType.Pickup ? .18f : 0;
    static void Wind(Player pl, float dt)
    {
        if (pl.InCar || pl.IsDown || dt <= 0) return; var pp = pl.transform.position + Vector3.up;
        foreach (var c in Car.all) { if (!c || !c.rb || c.dead) continue; float m = Heavy(c); if (m <= 0) continue; Push(pl, pp, c, c.transform, c.rb.linearVelocity, c.halfLength, c.halfWidth, m, dt); }
        foreach (var s in Semis.all) if (s) Push(pl, pp, s, s.transform, s.Velocity, s.HalfLength, s.HalfWidth, 1.25f, dt);
        if (passed.Count > 40) { var old = new List<Object>(); foreach (var kv in passed) if (Time.time - kv.Value > 20 || !kv.Key) old.Add(kv.Key); foreach (var o in old) passed.Remove(o); }
    }
    static void Push(Player pl, Vector3 pp, Object who, Transform t, Vector3 v, float hl, float hw, float mass, float dt)
    {
        float s = v.magnitude; if (s < 9) return; var rel = pp - t.position; if (rel.sqrMagnitude > (hl + 12) * (hl + 12) || Mathf.Abs(rel.y) > 4) return;
        var fwd = v / s; var right = Vector3.Cross(Vector3.up, fwd).normalized; float along = Vector3.Dot(rel, fwd), lat = Vector3.Dot(rel, right), gap = Mathf.Abs(lat) - hw;
        if (gap > 5 || gap < -.3f || along > hl + 5 || along < -hl - 9) return;
        float near = Mathf.Pow(1 - Mathf.Clamp01(gap / 5), 2), fast = Mathf.Clamp01((s - 9) / 21), k = near * fast * mass;
        // ahead of and beside the cab: pushed away; beside and behind the trailer: sucked in and dragged along
        float bow = Mathf.Clamp01(1 - Mathf.Abs(along - hl * .6f) / (hl * .9f + 2)), wake = Mathf.Clamp01(1 - Mathf.Abs(along + hl + 2) / 7);
        var push = right * Mathf.Sign(lat) * (bow * 13 - wake * 5) * k + fwd * (bow * 3 + wake * 9) * k; push.y = 0;
        pl.Gust(push * dt); if (k > .05f) { G.rig.shake = Mathf.Max(G.rig.shake, .03f * k); LastGust = Time.time; }
        if (k > .25f && (!passed.TryGetValue(who, out var last) || Time.time - last > 6))
        {
            passed[who] = Time.time; Gusts++; if (Sfx.WindGust) Sfx.At(Sfx.WindGust, pp, Mathf.Clamp01(.35f + k * .5f), Random.Range(1.05f, 1.25f), 40);
            if (k > .6f && pl.body) pl.body.Hit(push.sqrMagnitude > .01f ? push.normalized : right * Mathf.Sign(lat), Mathf.Clamp(k * .7f, .4f, 1f), Random.Range(.5f, .8f));
            BodyLife.Startle(pl.body);
        }
    }
}

// Cars only collide with the world and with each other, so nobody could stand on one. For the few cars closest to the player on foot
// a twin follows each of them: a kinematic body made of thin slabs that trace its bonnet, windscreen, roof and boot, on a layer only
// the player collides with.
public class CarTop : MonoBehaviour
{
    public const int Layer = 15; const int N = 16;
    static readonly Dictionary<Car, float[]> profiles = new Dictionary<Car, float[]>(); static readonly List<CarTop> pool = new List<CarTop>(); static Transform root;
    public Car car; Rigidbody rb; readonly BoxCollider[] boxes = new BoxCollider[N];
    public static void Init() { for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(Layer, i, i != Game.LPlayer); }
    // height of the car's top (car space) along its length
    public static float[] Profile(Car c)
    {
        if (!c) return null; if (profiles.TryGetValue(c, out var pr)) return pr; if (profiles.Count > 60) { var dead = new List<Car>(); foreach (var k in profiles.Keys) if (!k) dead.Add(k); foreach (var k in dead) profiles.Remove(k); }
        pr = new float[N]; for (int i = 0; i < N; i++) pr[i] = -1; float L = c.halfLength, W = c.halfWidth * .72f; var ct = c.transform;
        foreach (var mf in c.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh || !mf.sharedMesh.isReadable || mf.name.StartsWith("Wheel") || mf.name.Contains("Track") || mf.name.StartsWith("debris")) continue; var r = mf.GetComponent<Renderer>(); if (!r || !r.enabled) continue;
            var m = mf.transform.localToWorldMatrix; var v = mf.sharedMesh.vertices; var w2c = ct.worldToLocalMatrix * m;
            for (int i = 0; i < v.Length; i += 2) { var q = w2c.MultiplyPoint3x4(v[i]); if (Mathf.Abs(q.x) > W || Mathf.Abs(q.z) > L) continue; int b = Mathf.Clamp((int)((q.z + L) / (2 * L) * N), 0, N - 1); if (q.y > pr[b]) pr[b] = q.y; }
        }
        for (int i = 0; i < N; i++) if (pr[i] < 0) pr[i] = i > 0 ? pr[i - 1] : -1; for (int i = N - 1; i >= 0; i--) if (pr[i] < 0 && i < N - 1) pr[i] = pr[i + 1];
        profiles[c] = pr; return pr;
    }
    public static float TopAt(Car c, float[] pr, float z) { int b = Mathf.Clamp((int)((z + c.halfLength) / (2 * c.halfLength) * N), 0, N - 1); return pr[b]; }
    // the player's feet are on or above the car's top: leave them there instead of pushing them out sideways
    public static bool Standing(Car c, Vector3 feet)
    {
        if (!c || c.rb && c.rb.linearVelocity.sqrMagnitude > 9) return false; var pr = Profile(c); if (pr == null) return false; var l = c.transform.InverseTransformPoint(feet);
        if (Mathf.Abs(l.x) > c.halfWidth + .45f || Mathf.Abs(l.z) > c.halfLength + .45f) return false; float h = TopAt(c, pr, l.z); return h > .3f && l.y > h - .4f;
    }
    // the car whose top is under these feet, and the point on it
    public static Car Under(Vector3 feet, out Vector3 at)
    {
        at = feet; if (!Physics.Raycast(feet + Vector3.up * .25f, Vector3.down, out var h, .55f, 1 << Layer, QueryTriggerInteraction.Ignore)) return null;
        var t = h.collider.attachedRigidbody ? h.collider.attachedRigidbody.GetComponent<CarTop>() : null; if (!t || !t.car || !t.car.dmg) return null; at = h.point; return t.car;
    }
    // a car right in front, close enough to climb: how high its top is there (world y)
    public static Car Beside(Vector3 p, Vector3 fwd, out float top)
    {
        top = 0; Car best = null; float bd = 1.6f;
        foreach (var c in Car.all)
        {
            if (!c || !c.box || (c.transform.position - p).sqrMagnitude > 64) continue; var l = c.transform.InverseTransformPoint(p); var lf = c.transform.InverseTransformDirection(fwd);
            float dx = Mathf.Abs(l.x) - c.halfWidth, dz = Mathf.Abs(l.z) - c.halfLength, d = Mathf.Max(dx, dz); if (d > bd || d < -.5f) continue;
            // facing it
            var into = dx > dz ? new Vector3(-Mathf.Sign(l.x), 0, 0) : new Vector3(0, 0, -Mathf.Sign(l.z)); if (Vector3.Dot(lf, into) < .35f) continue;
            var pr = Profile(c); if (pr == null) continue; float h = TopAt(c, pr, Mathf.Clamp(l.z, -c.halfLength * .95f, c.halfLength * .95f)); if (dx > dz) { int b = Mathf.Clamp((int)((l.z + c.halfLength) / (2 * c.halfLength) * N), 0, N - 1); h = pr[b]; }
            best = c; bd = d; top = c.transform.TransformPoint(new Vector3(0, h, 0)).y;
        }
        return best;
    }
    public static void Tick(Player pl)
    {
        if (!root) { root = new GameObject("Car tops").transform; pool.Clear(); }
        bool on = !pl.InCar && !pl.IsDown; var p = pl.transform.position; int n = 0;
        if (on) foreach (var c in Car.all)
            {
                if (n >= 4) break; if (!c || !c.box || c == pl.car || c.tracked || (c.transform.position - p).sqrMagnitude > 11 * 11 || c.rb && c.rb.linearVelocity.sqrMagnitude > 36) continue;
                var t = n < pool.Count ? pool[n] : Make(); if (t.car != c) t.Fit(c); n++;
            }
        for (int i = n; i < pool.Count; i++) if (pool[i].car) { pool[i].car = null; pool[i].gameObject.SetActive(false); }
    }
    static CarTop Make()
    {
        var go = new GameObject("car top") { layer = Layer }; go.transform.SetParent(root, false); var t = go.AddComponent<CarTop>(); t.rb = go.AddComponent<Rigidbody>(); t.rb.isKinematic = true; t.rb.interpolation = RigidbodyInterpolation.None;
        for (int i = 0; i < N; i++) { t.boxes[i] = go.AddComponent<BoxCollider>(); } pool.Add(t); return t;
    }
    void Fit(Car c)
    {
        car = c; var pr = Profile(c); gameObject.SetActive(true); float L = c.halfLength, bl = 2 * L / N;
        for (int i = 0; i < N; i++) { float h = pr[i]; var b = boxes[i]; b.enabled = h > .35f; if (!b.enabled) continue; b.center = new Vector3(0, h - .12f, -L + bl * (i + .5f)); b.size = new Vector3(c.halfWidth * 1.7f, .24f, bl + .02f); }
        transform.SetPositionAndRotation(c.rb ? c.rb.position : c.transform.position, c.rb ? c.rb.rotation : c.transform.rotation); rb.position = transform.position; rb.rotation = transform.rotation;
    }
    void FixedUpdate() { if (!car) { gameObject.SetActive(false); return; } rb.MovePosition(car.rb ? car.rb.position : car.transform.position); rb.MoveRotation(car.rb ? car.rb.rotation : car.transform.rotation); }
}
