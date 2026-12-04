using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Police (3 stars) and army (5 stars) helicopters: fly in over the rooftops, find an orbit with a clear view of the player,
// light them up at night, shoot, and can be shot down - they spin out of the sky and explode where they land.
public class Helicopter : MonoBehaviour, IShootable
{
    public static readonly List<Helicopter> all = new List<Helicopter>();
    public bool military, dead, crashed; public float hp, maxHp; public bool Leaving => leaving; public bool los;
    Vector3 vel, acc; float yaw; Transform main, tail, gunL, gunR, exhaust, spotT; Quaternion main0, tail0; float rotA, spin = 1, yawRate; Light lamp; Transform beam; Material beamMat; AudioSource rotor;
    float angle, pickT, losT, shotT, rocketT, smokeT, deadT, leaveT, dustT, fireT; int burst; bool leaving, byPlayer; Vector3 aimAt, desired; float roofT, roof; Rigidbody rb; Renderer disc;
    static Game G => Game.I;
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Texture2D beamTex, discTex;

    public static Material Mat(string n, bool mil)
    {
        n = n.Replace(" (Instance)", ""); string key = n + (mil ? "M" : "P"); if (mats.TryGetValue(key, out var m) && m) return m;
        if (n == "Paint") m = mil ? Mats.Lit(new Color(.735f, .64f, .485f), .26f) : Mats.Paint(new Color(.92f, .93f, .94f));
        else if (n == "Paint2") m = mil ? Mats.Lit(new Color(.60f, .51f, .375f), .24f) : Mats.Paint(new Color(.07f, .13f, .33f));
        else if (n == "NavRed") m = Mats.Emissive(new Color(.7f, .04f, .04f), new Color(5, .1f, .1f), .8f);
        else if (n == "NavGreen") m = Mats.Emissive(new Color(.04f, .6f, .15f), new Color(.1f, 4, .7f), .8f);
        else m = Car.Common(n);
        mats[key] = m; return m;
    }
    public static Helicopter Spawn(bool mil, Vector3 around)
    {
        var pf = mil ? G.heliMilitary : G.heliPolice; if (!pf) { Debug.LogWarning("[HELI] no model"); return null; }
        float a = Random.value * 6.283f; var pos = around + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 290 + Vector3.up * 120; pos.y = Mathf.Max(pos.y, Roof(pos) + 30);
        var go = new GameObject(mil ? "Army helicopter" : "Police helicopter"); go.transform.position = pos;
        var model = Instantiate(pf, go.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0) * model.transform.localRotation;
        var h = go.AddComponent<Helicopter>(); h.military = mil; h.maxHp = h.hp = mil ? 820 : 430; h.Setup(); h.angle = a; h.yaw = Mathf.Atan2(around.x - pos.x, around.z - pos.z) * Mathf.Rad2Deg; all.Add(h); return h;
    }
    static float Roof(Vector3 p) => Physics.Raycast(new Vector3(p.x, 420, p.z), Vector3.down, out var h, 440, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0;

    void Setup()
    {
        var b = new Bounds(); bool first = true; Transform body = null;
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = Mat(ms[i] ? ms[i].name : "", military); r.sharedMaterials = ms;
            if (r.name == "Body") { body = r.transform; b = new Bounds(); var mb = r.GetComponent<MeshFilter>().sharedMesh.bounds; for (int k = 0; k < 8; k++) { var c = transform.InverseTransformPoint(r.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)))); if (first) { b = new Bounds(c, Vector3.zero); first = false; } else b.Encapsulate(c); } }
        }
        Transform F(string n) => HumanBody.Find(transform, n);
        main = F("MainRotor"); tail = F("TailRotor"); gunL = F("GunL"); gunR = F("GunR"); exhaust = F("Exhaust"); spotT = F("Spot"); if (main) main0 = main.localRotation; if (tail) tail0 = tail.localRotation;
        // fuselage (front) and tail boom, so bullets hit what they look like they hit
        void Box(Vector3 c, Vector3 s) { var x = gameObject.AddComponent<BoxCollider>(); x.center = c; x.size = s; }
        float L = b.size.z, zf = b.max.z; Box(new Vector3(0, b.center.y - .1f, zf - L * .25f), new Vector3(Mathf.Min(b.size.x, 2.2f), b.size.y * .7f, L * .48f)); Box(new Vector3(0, b.center.y + .2f, zf - L * .74f), new Vector3(.7f, .9f, L * .5f));
        rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; Game.SetLayer(gameObject, Game.LCar);
        rotor = Sfx.Loop(gameObject, military ? Sfx.RotorBig : Sfx.Rotor, .95f, military ? 520 : 440); rotor.pitch = military ? .92f : 1.05f; rotor.dopplerLevel = .25f;
        // blurred rotor disc
        if (main)
        {
            if (!discTex) { const int S = 128; var px = new Color32[S * S]; for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float dx = (x + .5f) / S * 2 - 1, dy = (y + .5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy); float a = r > 1 ? 0 : Mathf.Clamp01((1 - r) * 14) * Mathf.Clamp01((r - .05f) * 8) * Mathf.Lerp(.75f, .35f, r) * (.8f + .2f * Mathf.Sin(r * 40)); px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255)); } discTex = Mats.Tex(S, S, px, false, false); }
            float R = 5; var mf = main.GetComponentInChildren<MeshFilter>(); if (mf) R = Mathf.Max(mf.sharedMesh.bounds.extents.x, mf.sharedMesh.bounds.extents.z);
            var q = new MB(); q.Quad(new Vector3(-R, 0, -R), new Vector3(-R, 0, R), new Vector3(R, 0, R), new Vector3(R, 0, -R)); q.Quad(new Vector3(R, 0, -R), new Vector3(R, 0, R), new Vector3(-R, 0, R), new Vector3(-R, 0, -R));
            var dm = new Material(G.tPartAlpha); dm.SetTexture("_BaseMap", discTex); dm.SetColor("_BaseColor", new Color(.05f, .05f, .05f, .34f)); var dg = q.Build("disc", dm, transform, false); dg.transform.position = main.position + Vector3.up * .06f; dg.layer = Game.LFx; disc = dg.GetComponent<Renderer>();
        }
        var sp = spotT ? spotT.position : transform.position + Vector3.down * .3f;
        var lg = new GameObject("Searchlight"); lg.transform.SetParent(transform, false); lg.transform.position = sp; lamp = lg.AddComponent<Light>(); lamp.type = LightType.Spot; lamp.range = 190; lamp.spotAngle = 10.5f; lamp.innerSpotAngle = 7; lamp.color = new Color(.93f, .96f, 1f); lamp.intensity = 0; lamp.shadows = LightShadows.None;
        if (!beamTex) { var px = new Color32[4 * 64]; for (int y = 0; y < 64; y++) for (int x = 0; x < 4; x++) { float t = y / 63f; px[y * 4 + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Pow(1 - t, 1.5f))); } beamTex = Mats.Tex(4, 64, px, false, false); }
        var cone = new MB(); cone.Cyl(Vector3.zero, .004f, 1, 1, 28, false); beamMat = Mats.Additive(new Color(.75f, .82f, 1f, .06f), beamTex); var bg = cone.Build("beam", beamMat, lg.transform, false); bg.transform.localRotation = Quaternion.Euler(90, 0, 0); beam = bg.transform; bg.SetActive(false);
        aimAt = G.PlayerPos; shotT = Random.Range(2.5f, 4f); rocketT = Random.Range(4f, 7f);
    }

    public void Leave() { leaving = true; }
    void OnDestroy() { all.Remove(this); }

    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return;
        rotA += dt * 1420 * spin; if (main) main.localRotation = Quaternion.AngleAxis(rotA, Vector3.up) * main0; if (tail) tail.localRotation = Quaternion.AngleAxis(rotA * 2.3f, Vector3.right) * tail0;
        if (disc) disc.enabled = spin > .5f;
        if (crashed) { Wreck(dt); return; }
        if (dead) { Fall(dt); return; } if (offT > 0) { NoPower(dt); return; }
        var target = G.Pursuit; var pl = G.PlayerPos + Vector3.up * 1.1f; var pos = transform.position; var flat = target - pos; flat.y = 0; float dist = flat.magnitude;
        // line of sight
        losT -= dt; if (losT <= 0) { losT = .25f; los = !leaving && !Oddities.Hidden && Vector3.Distance(pos, pl) < 210 && !Physics.Linecast(pos + Vector3.down * 1.2f, pl, Game.GroundMask, QueryTriggerInteraction.Ignore); if (los) G.Seen(); }
        // where to be: an orbit point with open air and a view of the target
        float R = military ? 48 : 36, alt = military ? 40 : 31; pickT -= dt;
        if (leaving) { leaveT += dt; desired = pos + (pos - G.PlayerPos).normalized * 80 + Vector3.up * 20; desired.y = Mathf.Max(desired.y, 130); if (leaveT > 16 || (pos - G.PlayerPos).magnitude > 420) { Destroy(gameObject); return; } }
        else if (dist > 130) { desired = target - flat.normalized * R; desired.y = Mathf.Max(target.y + 70, 0); }
        else if (pickT <= 0)
        {
            pickT = 1.1f; float best = -1e9f; var pick = desired; float pickA = angle;
            for (int i = 0; i < 14; i++)
            {
                float a = angle + (i - 4) * .30f; var c = target + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R * Random.Range(.85f, 1.15f); c.y = target.y + alt + Mathf.Sin(Time.time * .2f + i) * 3; float rf = Roof(c); float sc = -Mathf.Abs(i - 5) * .8f;
                if (rf > c.y - 9) { sc -= 12 + (rf - c.y) * .1f; c.y = rf + 14; }
                if (Physics.Linecast(c, target + Vector3.up * 1.4f, Game.GroundMask, QueryTriggerInteraction.Ignore)) sc -= 9; sc -= Vector3.Distance(c, pos) * .02f;
                if (sc > best) { best = sc; pick = c; pickA = a; }
            }
            desired = pick; angle = pickA;
        }
        // stay clear of roofs and towers ahead
        roofT -= dt; if (roofT <= 0) { roofT = .2f; roof = Mathf.Max(Roof(pos), Mathf.Max(Roof(pos + vel * .9f), Roof(pos + vel * 1.8f))); }
        var want = desired; want.y = Mathf.Max(want.y, roof + 13); var to = want - pos; float max = leaving ? 45 : dist > 130 ? 46 : 22; var wv = Vector3.ClampMagnitude(to * .55f, max); if (roof + 9 > pos.y) { wv.x *= .35f; wv.z *= .35f; wv.y = Mathf.Max(wv.y, 11); }
        var na = Vector3.ClampMagnitude((wv - vel) * 1.1f, 10); acc = Vector3.Lerp(acc, na, 1 - Mathf.Exp(-dt * 2.2f)); vel += acc * dt; vel = Vector3.ClampMagnitude(vel, 52);
        pos += vel * dt; var wob = new Vector3(Mathf.Sin(Time.time * .9f + angle), Mathf.Sin(Time.time * 1.3f) * .6f, Mathf.Cos(Time.time * .7f)) * .25f * dt; transform.position = pos + wob;
        var look = los || dist < 130 ? pl - pos : vel; look.y = 0; float wantYaw = look.sqrMagnitude > 1 ? Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg : yaw; if (leaving) wantYaw = Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg;
        yaw = Mathf.SmoothDampAngle(yaw, wantYaw, ref yawRate, .9f, 75); var up = (Vector3.up * 9.81f + new Vector3(acc.x, 0, acc.z) * .75f + new Vector3(vel.x, 0, vel.z) * .07f).normalized; var f = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(f, up), up), 1 - Mathf.Exp(-dt * 4));
        // searchlight follows the player, or sweeps the last known spot
        var goal = los ? pl : target + new Vector3(Mathf.Sin(Time.time * .7f) * 12, 0, Mathf.Cos(Time.time * .53f) * 12); aimAt = Vector3.Lerp(aimAt, goal, 1 - Mathf.Exp(-dt * (los ? 3.2f : 1.2f)));
        float on = G.night > .2f && !leaving && dist < 170 ? 1 : 0; lamp.enabled = on > 0; beam.gameObject.SetActive(on > 0);
        if (on > 0) { var sd = aimAt - lamp.transform.position; lamp.transform.rotation = Quaternion.LookRotation(sd); lamp.intensity = 7200 * Mathf.Clamp01(G.night * 1.4f); float len = sd.magnitude * .985f; beam.localScale = new Vector3(Mathf.Tan(4.6f * Mathf.Deg2Rad) * len, len, Mathf.Tan(4.6f * Mathf.Deg2Rad) * len); beamMat.SetColor("_BaseColor", new Color(.75f, .82f, 1f, .075f * G.night)); }
        if (!leaving && los && G.Lethal && !G.busy) Attack(pl, dt);
        if (hp < maxHp * .5f) { smokeT -= dt; if (smokeT <= 0) { smokeT = .06f; bool bad = hp < maxHp * .25f; Fx.Smoke(exhaust ? exhaust.position : pos + Vector3.up, vel * .3f + Vector3.down, bad ? 1.1f : .7f, bad ? .12f : .45f, 2); if (bad) Fx.Fire(exhaust ? exhaust.position : pos + Vector3.up, vel * .5f, .5f); } }
        // rotor wash
        dustT -= dt; float gy = roof; if (dustT <= 0 && pos.y - gy < 22) { dustT = .05f; float a = Random.value * 6.283f; var gp = new Vector3(pos.x + Mathf.Cos(a) * 7, gy + .3f, pos.z + Mathf.Sin(a) * 7); Fx.Dust(gp, new Vector3(Mathf.Cos(a), .12f, Mathf.Sin(a)) * 9, 1.4f, .22f * Mathf.Clamp01((22 - (pos.y - gy)) / 12)); }
    }

    void Attack(Vector3 pl, float dt)
    {
        shotT -= dt; rocketT -= dt; float d = Vector3.Distance(pl, transform.position); if (d > 150) return;
        var gun = gunL && gunR ? (Vector3.Dot(pl - transform.position, transform.right) > 0 ? gunR : gunL) : gunL ? gunL : transform; var m = gun ? gun.position : transform.position + Vector3.down * .8f; float ps = G.player.InCar ? G.player.car.rb.linearVelocity.magnitude : G.player.Speed;
        if (shotT <= 0)
        {
            if (burst <= 0) burst = military ? Random.Range(12, 24) : Random.Range(3, 7); burst--; shotT = burst > 0 ? (military ? .085f : .13f) : Random.Range(military ? 1.4f : 1.6f, military ? 2.6f : 3.4f);
            Combat.Fire(Combat.Def(Gun.Rifle), m, (pl + Vector3.up * Random.Range(-.3f, .2f) - m).normalized, (military ? 1.5f : 1.8f) + ps * .075f, military ? .30f : .24f, this, null, false);
        }
        if (military && rocketT <= 0 && d > 26)
        {
            rocketT = Random.Range(6.5f, 10f); var lead = (G.player.InCar ? G.player.car.rb.linearVelocity : Vector3.zero) * (d / 68f) * .7f; var aim = pl + lead + new Vector3(Random.Range(-3f, 3f), -.8f, Random.Range(-3f, 3f)); Sfx.At(Sfx.ShotRocket, m, 1, 1.1f, 420); var r = Rocket.Launch(m, (aim - m).normalized, false, this, null, 68); r.radius = 6; r.power = 210;
        }
    }

    // the engine is out: down it comes, turning; whoever is still in the air when the power returns gets away
    [System.NonSerialized] public float offT; [System.NonSerialized] public bool offMine;
    void NoPower(float dt)
    {
        offT -= dt; spin = Mathf.MoveTowards(spin, .30f, dt * .22f); rotor.pitch = Mathf.MoveTowards(rotor.pitch, .42f, dt * .25f); lamp.enabled = false; beam.gameObject.SetActive(false); vel = Vector3.MoveTowards(vel, new Vector3(vel.x * .7f, -12.5f, vel.z * .7f), dt * 7.5f); yaw += 62 * dt; var next = transform.position + vel * dt; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(13 + Mathf.Sin(offT * 3) * 7, yaw, 12 * Mathf.Sin(offT * 2.1f)), dt * 2); if (Random.value < dt * 10) ExoticFx.Arc(transform.position + Random.insideUnitSphere * 1.6f, .8f, new Color(.65f, .8f, 1, 1)); if (offT <= 0) { spin = 1; rotor.pitch = military ? .92f : 1.05f; }
        if (Physics.SphereCast(transform.position, 1.2f, vel.normalized, out var h, vel.magnitude * dt + .9f, Game.GroundMask, QueryTriggerInteraction.Ignore) || next.y < .8f) { Damage(99999, offMine, transform.position); return; } transform.position = next;
    }

    // ------------------------------------------------------------------ damage
    public void Bullet(float dmg, Vector3 at, bool mine) => Damage(dmg, mine, at);
    public void Blast(float power, bool mine) => Damage(power * 1.4f, mine, transform.position);
    void Damage(float d, bool mine, Vector3 at)
    {
        if (dead) return; hp -= d; if (mine) byPlayer = true; if (hp > 0) return;
        dead = true; deadT = 0; leaving = false; lamp.enabled = false; beam.gameObject.SetActive(false); yawRate = Random.value < .5f ? 260 : -260; Fx.Explosion(transform.position + Vector3.up, 3); if (G) G.OnHeliDown(this, byPlayer);
    }
    void Fall(float dt)
    {
        deadT += dt; spin = Mathf.MoveTowards(spin, .35f, dt * .25f); vel += Vector3.down * 7.5f * dt; vel.x *= 1 - dt * .25f; vel.z *= 1 - dt * .25f; yaw += yawRate * dt * Mathf.Clamp01(deadT * 1.2f); rotor.pitch = Mathf.MoveTowards(rotor.pitch, .45f, dt * .3f);
        var next = transform.position + vel * dt; smokeT -= dt; if (smokeT <= 0) { smokeT = .035f; Fx.Smoke(transform.position + Vector3.up, vel * .2f, 1.5f, .08f, 3); Fx.Fire(transform.position + Vector3.up * .8f + Random.insideUnitSphere, vel * .6f, 1.1f); }
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(22 + Mathf.Sin(deadT * 2) * 12, yaw, 26 * Mathf.Sin(deadT * 1.6f)), dt * 3);
        if (Physics.SphereCast(transform.position, 1.2f, vel.normalized, out var h, vel.magnitude * dt + .9f, Game.GroundMask, QueryTriggerInteraction.Ignore) || next.y < .8f) Crash(h.collider ? h.point : new Vector3(next.x, .3f, next.z), h.collider ? h.normal : Vector3.up); else transform.position = next;
    }
    void Crash(Vector3 p, Vector3 n)
    {
        crashed = true; deadT = 0; spin = 0; Combat.Explode(p + Vector3.up * .6f, 10, 420, byPlayer); Destroy(rotor); Sfx.Loop(gameObject, Sfx.FireLoop, 1, 90);
        var burnt = Mats.Lit(new Color(.20f, .175f, .155f), .16f); foreach (var r in GetComponentsInChildren<MeshRenderer>()) { if (r == disc || r.name == "beam") { r.enabled = false; continue; } var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = burnt; r.sharedMaterials = ms; }
        if (main) { main.SetParent(null, true); foreach (var c in main.GetComponentsInChildren<Collider>()) Destroy(c); var mr = main.gameObject.AddComponent<Rigidbody>(); mr.linearVelocity = Vector3.up * 12 + Random.insideUnitSphere * 8; mr.angularVelocity = Random.insideUnitSphere * 9; var bc = main.gameObject.AddComponent<BoxCollider>(); bc.size = new Vector3(8, .12f, .4f); main.gameObject.layer = Game.LCar; Destroy(main.gameObject, 40); main = null; }
        vel = n.y > .5f ? new Vector3(vel.x, 0, vel.z) * .15f : Vector3.ProjectOnPlane(vel, n) * .2f;
    }
    void Wreck(float dt)
    {
        deadT += dt; var p = transform.position; float gy = Physics.Raycast(p + Vector3.up, Vector3.down, out var h, 300, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0; vel += Vector3.down * 9.8f * dt; vel.x *= 1 - dt * 2; vel.z *= 1 - dt * 2; p += vel * dt; if (p.y < gy + .35f) { p.y = gy + .35f; if (vel.y < -6 && fireT <= 0) { fireT = 3; Fx.Explosion(p, 5); } vel.y = 0; }
        if (fireT > 0) fireT -= dt; transform.position = p; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(8, yaw, 28), dt * 4); smokeT -= dt;
        if (deadT < 35 && smokeT <= 0) { smokeT = .06f; var q = transform.TransformPoint(new Vector3(Random.Range(-1f, 1f), 1, Random.Range(-3f, 2.5f))); Fx.Fire(q, Vector3.up * 1.2f, Random.Range(.9f, 1.9f)); if (Random.value < .6f) Fx.Smoke(q + Vector3.up, Vector3.up * 2.6f, 1.6f, .16f, 3.8f); if (Random.value < .1f) Fx.Light(q + Vector3.up, new Color(1, .55f, .22f), 22, 18, .3f); }
        if (deadT > 70) Destroy(gameObject);
    }
}
