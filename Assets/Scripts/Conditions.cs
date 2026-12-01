using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// What the unusual weapons do to people and things: on fire, frozen stiff, turned to ash, without power.

// Somebody on fire: flames on the body, screams, running, then down; the clothes char. Fire on somebody frozen thaws them.
public class Ablaze : MonoBehaviour
{
    Ped p; HumanBody b; float heat, age, hurt, next, fall, charK; bool mine; Renderer[] rs; readonly List<Transform> bones = new List<Transform>(); AudioSource snd; static int count; public static int Count => count;
    public static bool Is(Ped p) => p && p.GetComponent<Ablaze>();
    public static void On(Ped p, float add, bool mine)
    {
        if (!p || !p.body || p.st == Ped.State.Ride || p.Dead && p.DeadFor > 8) return; var f = p.GetComponent<Frozen>(); if (f) { f.Warm(add * 1.2f); return; } var a = p.GetComponent<Ablaze>(); if (!a) { if (count > 14) { p.Sear(6 * add, mine, Vector3.zero); return; } a = p.gameObject.AddComponent<Ablaze>(); a.Begin(p, mine); }
        a.heat = Mathf.Min(6.5f, a.heat + add * 2.2f); a.mine |= mine;
    }
    public void Cool(float s) { heat -= s; }
    void Begin(Ped q, bool m)
    {
        count++; p = q; b = q.body; mine = m; heat = .6f; fall = Random.Range(1.7f, 3.0f); rs = b.GetComponentsInChildren<Renderer>(); foreach (var n in new[] { "hips", "chest", "head", "upperarm.L", "upperarm.R", "forearm.L", "forearm.R", "thigh.L", "thigh.R", "shin.L", "shin.R" }) { var t = b.Bone(n); if (t) bones.Add(t); }
        snd = Sfx.Loop(gameObject, Sfx.FireLoop, .55f, 32); if (!p.Dead) { Places.Scream(p, true); if (p.st != Ped.State.Knocked) p.Panic(Game.I.PlayerPos, true); }
    }
    void Update()
    {
        if (!p || !b) { Destroy(this); return; } float dt = Time.deltaTime; age += dt; heat -= dt; next -= dt; hurt -= dt; bool wet = World.Lake(p.Center) && p.Center.y < .6f; if (wet) heat -= dt * 8; float k = Mathf.Clamp01(heat);
        if (heat > 0 && next <= 0 && bones.Count > 0 && Game.I.cam && (Game.I.cam.transform.position - p.Center).sqrMagnitude < 80 * 80) { next = .045f; for (int i = 0; i < 2; i++) { var t = bones[Random.Range(0, bones.Count)]; if (t && t.localScale.x > .5f) ExoticFx.Lick(t.position + Random.insideUnitSphere * .10f, Vector3.up * Random.Range(.7f, 1.5f), Random.Range(.28f, .5f) * (.5f + .5f * k)); } if (Random.value < .12f) Fx.Smoke(p.Center + Vector3.up * .5f, Vector3.up * 1.3f, .5f, .18f, 1.8f); if (Random.value < .10f) Fx.Light(p.Center + Vector3.up * .3f, new Color(1, .55f, .22f), 5, 7, .22f); }
        if (heat > 0) charK = Mathf.MoveTowards(charK, .9f, dt * .22f); foreach (var r in rs) ExoticFx.Tint(r, new Color(.15f, .12f, .105f), charK);
        if (hurt <= 0 && heat > 0 && !p.Dead) { hurt = .25f; p.Sear(5.2f, mine, Vector3.zero); if (Random.value < .10f) Places.Scream(p, true); }
        if (heat > 0 && !p.Dead && age > fall && p.st != Ped.State.Knocked && p.st != Ped.State.GetUp && p.st != Ped.State.Ride) { fall = age + 6; p.Knock(p.transform.forward * 2.4f + Vector3.up * .6f, Random.insideUnitSphere * 2); }
        if (snd) snd.volume = .55f * k; if (heat < -.4f) { if (snd) Destroy(snd); if (p.Dead || charK > .1f && heat > -30 && !p.Dead) { snd = null; enabled = !p.Dead && heat > -3; if (p.Dead) { count = Mathf.Max(0, count - 1); over = true; enabled = false; return; } } if (heat < -3) { foreach (var r in rs) ExoticFx.Tint(r, new Color(.15f, .12f, .105f), charK * .4f); Destroy(this); } }
    }
    bool over; void OnDestroy() { if (!over) count = Mathf.Max(0, count - 1); if (snd) Destroy(snd); }
}

// Cold. First hoarfrost, then stiff as a statue where they stand; a hard blow shatters them, otherwise they thaw after a while.
public class Frozen : MonoBehaviour
{
    public float k; public bool Solid { get; private set; } Ped p; HumanBody b; Material m; Renderer[] rs; float hold, crack; bool mine, wet; readonly List<MonoBehaviour> off = new List<MonoBehaviour>(); readonly List<Rigidbody> held = new List<Rigidbody>(); public static int Shattered;
    public static Frozen Of(Ped p) => p ? p.GetComponent<Frozen>() : null;
    public static void On(Ped p, float add, bool mine)
    {
        if (!p || !p.body || p.Dead || p.st == Ped.State.Ride) return; var a = p.GetComponent<Ablaze>(); if (a) { a.Cool(add * 9); return; } var f = p.GetComponent<Frozen>(); if (!f) { f = p.gameObject.AddComponent<Frozen>(); f.Begin(p); } f.mine |= mine; f.k = Mathf.Min(1.15f, f.k + add); f.hold = 12; if (f.k >= 1 && !f.Solid) f.Stiffen();
    }
    void Begin(Ped q) { p = q; b = q.body; m = new Material(ExoticFx.FrostMat); rs = b.GetComponentsInChildren<SkinnedMeshRenderer>(); foreach (var r in rs) if (r.enabled && !r.name.StartsWith("HairCards")) ExoticFx.Overlay(r, m); if (q.st != Ped.State.Knocked) q.Panic(Game.I.PlayerPos, false); }
    void Stiffen()
    {
        Solid = true; Sfx.At(Sfx.GlassBreak, p.Center, .45f, .45f, 40); Sfx.At(Sfx.Hiss, p.Center, .5f, 1.4f, 35); if (p.armed) p.armed.aiming = false; b.LookAt(null);
        // whatever drives this person stands still: its own mind, a crew, a robbery, gestures
        foreach (var c in GetComponents<MonoBehaviour>()) if (c != this && c.enabled && !(c is HumanBody) && !(c is Ragdoll) && !(c is Armed)) { c.enabled = false; off.Add(c); } if (p.enabled) { p.enabled = false; off.Add(p); }
        if (p.st == Ped.State.Knocked) { foreach (var r in GetComponentsInChildren<Rigidbody>()) if (r.gameObject != gameObject && !r.isKinematic) { r.isKinematic = true; held.Add(r); } } else b.anim.enabled = false; if (mine && Game.I) Game.I.hud.HitMark(false, true);
    }
    void Release() { if (!Solid) return; Solid = false; foreach (var c in off) if (c) c.enabled = true; off.Clear(); foreach (var r in held) if (r) r.isKinematic = false; held.Clear(); if (b && b.anim && p && p.st != Ped.State.Knocked && !p.Dead) { b.anim.enabled = true; b.Moved(); } }
    public void Warm(float s) { k -= s; hold = Mathf.Min(hold, 1); }
    void Update()
    {
        float dt = Time.deltaTime; if (!p || !b) { Destroy(this); return; } if (p.Dead) { Solid = false; off.Clear(); held.Clear(); k = Mathf.MoveTowards(k, .55f, dt * .1f); ExoticFx.Amount(m, Mathf.Clamp01(k)); return; }
        hold -= dt; if (hold <= 0) k -= dt * (Solid ? .12f : .35f); ExoticFx.Amount(m, Mathf.Clamp01(k)); if (!Solid) p.stagger = Mathf.Max(p.stagger, k > .5f ? .2f : 0); if (Solid && Random.value < dt * 5) ExoticFx.Cold(p.Center + Random.insideUnitSphere * .5f, Vector3.down * .4f, .5f, .22f);
        if (Solid && k < .55f) { Release(); Fx.Splash(p.transform.position, .35f); p.Knock(Vector3.up * .4f, Vector3.zero); } if (k <= 0) { Destroy(this); }
    }
    // a blow, a bullet, a blast, a car. True: they were frozen and that was it
    public static bool Strike(Ped p, float dmg, Vector3 at, Vector3 dir, bool byPlayer)
    {
        var f = Of(p); if (!f || !f.Solid) return false; f.crack += dmg; if (f.crack < 14) { Sfx.At(Sfx.GlassBreak, at, .5f, Random.Range(1.2f, 1.6f), 30); for (int i = 0; i < 4; i++) ExoticFx.Cold(at, dir * 1.5f + Random.insideUnitSphere, .4f, .4f); return true; } f.Shatter(dir, byPlayer || f.mine); return true;
    }
    public static bool Struck(Ped p, Car car) { var f = Of(p); if (!f || !f.Solid) return false; f.Shatter(car.rb ? car.rb.linearVelocity : Vector3.zero, car.playerDriven || f.mine); return true; }
    public void Shatter(Vector3 dir, bool byPlayer)
    {
        if (!Solid || !p) return; var c = p.Center; var v = Vector3.ClampMagnitude(dir, 9); var at = new List<Vector3>(); foreach (var n in new[] { "hips", "spine", "chest", "head", "upperarm.L", "upperarm.R", "forearm.L", "forearm.R", "thigh.L", "thigh.R", "shin.L", "shin.R", "foot.L", "foot.R" }) { var t = b.Bone(n); if (t) at.Add(t.position); } Release(); p.Sear(9999, byPlayer, v * .2f); if (p && !p.Dead) { Destroy(this); return; }      // people the story needs are only knocked out
        Shattered++; Sfx.At(Sfx.GlassBig, c, 1, Random.Range(1.05f, 1.25f), 90); Sfx.At(Sfx.GlassBreak, c, .8f, .7f, 60); foreach (var q in at) { IceBits.Spawn(q, v * .45f + Random.insideUnitSphere * 2.2f, 2, p.Alien); for (int i = 0; i < 2; i++) ExoticFx.Cold(q, v * .25f + Random.insideUnitSphere * 1.2f, .8f, .35f); } if (Gore.Full && !p.Alien) Fx.Blood(c, v.sqrMagnitude > .1f ? v.normalized : Vector3.up, .6f, null);
        foreach (var r in p.GetComponentsInChildren<Renderer>()) r.enabled = false; foreach (var r in p.GetComponentsInChildren<Rigidbody>()) if (r.gameObject != p.gameObject) { r.isKinematic = true; r.detectCollisions = false; } foreach (var d in p.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>()) d.gameObject.SetActive(false); Destroy(p.gameObject, 2.5f);
    }
    void OnDestroy() { if (Solid) Release(); if (rs != null) foreach (var r in rs) ExoticFx.Strip(r, m); if (m) Destroy(m); }
}

// Broken ice: sharp little pieces that slide, melt and are gone.
public class IceBits : MonoBehaviour
{
    static Mesh[] shapes; static Material ice, pink; static readonly List<IceBits> live = new List<IceBits>(); float t, s;
    static void Init()
    {
        if (shapes != null && shapes[0]) return; shapes = new Mesh[4]; for (int k = 0; k < 4; k++) { var r = new System.Random(k * 31 + 7); var mb = new MB(); var v = new Vector3[8]; for (int i = 0; i < 8; i++) v[i] = new Vector3(((i & 1) * 2 - 1) * (.5f + .5f * (float)r.NextDouble()), ((i >> 1 & 1) * 2 - 1) * (.4f + .6f * (float)r.NextDouble()), ((i >> 2 & 1) * 2 - 1) * (.5f + .7f * (float)r.NextDouble())) * .5f; void Q(int a, int b, int c, int d) { mb.Tri(v[a], v[b], v[c]); mb.Tri(v[a], v[c], v[d]); } Q(0, 2, 3, 1); Q(5, 7, 6, 4); Q(4, 6, 2, 0); Q(1, 3, 7, 5); Q(2, 6, 7, 3); Q(4, 0, 1, 5); shapes[k] = mb.ToMesh("ice", true); }
        ice = Mats.Lit(new Color(.74f, .87f, .95f), .86f); pink = Mats.Lit(new Color(.80f, .50f, .50f), .8f);
    }
    public static void Spawn(Vector3 at, Vector3 v, int n, bool alien, float size = 1)
    {
        Init(); for (int i = 0; i < n; i++)
        {
            live.RemoveAll(x => !x); if (live.Count > 90) { Destroy(live[0].gameObject); live.RemoveAt(0); } var g = new GameObject("ice") { layer = Game.LRag }; g.transform.SetPositionAndRotation(at + Random.insideUnitSphere * .07f, Random.rotation); float s = Random.Range(.05f, .14f) * size; g.transform.localScale = Vector3.one * s; g.AddComponent<MeshFilter>().sharedMesh = shapes[Random.Range(0, 4)]; g.AddComponent<MeshRenderer>().sharedMaterial = Gore.Full && !alien && Random.value < .3f ? pink : ice; var c = g.AddComponent<BoxCollider>(); c.size = Vector3.one * .8f; var rb = g.AddComponent<Rigidbody>(); rb.mass = .6f; rb.linearVelocity = v + Random.insideUnitSphere * 1.6f + Vector3.up * .8f; rb.angularVelocity = Random.insideUnitSphere * 12; rb.angularDamping = .6f; var x = g.AddComponent<IceBits>(); x.s = s; live.Add(x);
        }
    }
    void Update() { t += Time.deltaTime; if (t > 6) { float q = 1 - (t - 6) / 4; if (q <= .05f) { Destroy(gameObject); return; } transform.localScale = Vector3.one * s * q; } }
}

// Turned to ash by the Ashmaker or from the sky: the body glows, is eaten away and drifts off.
public class AshAway : MonoBehaviour
{
    float t, next; Material m; HumanBody b; Vector3 wind; Color glow; public static int Gone;
    // true: they are gone
    public static bool Vanish(Ped p, Vector3 dir, bool mine, Color glow)
    {
        if (!p || !p.body || p.GetComponent<AshAway>()) return p; var f = Frozen.Of(p); if (f && f.Solid) { f.Shatter(dir, mine); return true; } if (p.st == Ped.State.Ride) p.Unseat(true); if (!p.Dead) { p.Sear(9999, mine, dir * 1.2f + Vector3.up * .5f); if (!p.Dead) return false; } var a = p.gameObject.AddComponent<AshAway>(); a.Begin(p, dir, glow); return true;
    }
    void Begin(Ped p, Vector3 dir, Color g)
    {
        Gone++; b = p.body; glow = g; wind = Vector3.ClampMagnitude(dir, 1) * 1.6f; m = new Material(ExoticFx.AshMat); m.SetColor("_Edge", new Color(g.r * 5f + 1, g.g * 4f + .4f, g.b * 4f, 1)); foreach (var r in p.GetComponentsInChildren<Renderer>()) { if (!r.enabled || r is ParticleSystemRenderer) continue; if (r.name.StartsWith("HairCards")) { r.enabled = false; continue; } var a = new Material[r.sharedMaterials.Length]; for (int i = 0; i < a.Length; i++) a[i] = m; r.sharedMaterials = a; r.SetPropertyBlock(null); } foreach (var d in p.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>()) d.gameObject.SetActive(false);
        foreach (var r in p.GetComponentsInChildren<Rigidbody>()) if (!r.isKinematic) { r.linearDamping = 2.2f; r.angularDamping = 4; } ExoticFx.Crumble(b, wind, 60, glow); Fx.Light(p.Center, glow, 6, 8, .35f); Sfx.At(Sfx.Hiss, p.Center, .8f, .75f, 60); Sfx.At(Sfx.FireLoop, p.Center, .3f, 1.6f, 25);
    }
    void Update()
    {
        t += Time.deltaTime; next -= Time.deltaTime; if (!b) { Destroy(this); return; } float k = t / 1.15f; ExoticFx.Amount(m, Mathf.Clamp01(k) * 1.15f); if (next <= 0 && k < 1) { next = .05f; ExoticFx.Crumble(b, wind, 15, glow); }
        if (k >= 1 && t < 90) { t = 99; foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false; foreach (var r in GetComponentsInChildren<Rigidbody>()) if (r.gameObject != gameObject) { r.isKinematic = true; r.detectCollisions = false; } Vector3 c = b.Bone0 ? b.Bone0.position : transform.position; for (int i = 0; i < 26; i++) ExoticFx.Flake(c + Random.insideUnitSphere * .45f, wind * .5f + Vector3.up * Random.Range(0, .8f), Random.Range(.02f, .05f), Random.Range(1.5f, 3.5f), Random.Range(.06f, .4f)); if (Physics.Raycast(c + Vector3.up * .3f, Vector3.down, out var h, 3, Game.GroundMask, QueryTriggerInteraction.Ignore)) Fx.Mark(h.point, h.normal, Random.Range(.8f, 1.1f)); Destroy(gameObject, 1.5f); }
    }
    void OnDestroy() { if (m) Destroy(m); }
}

// Ice on a vehicle: the tyres slip, and fully frozen it stops running.
public class Iced : MonoBehaviour
{
    public float k; Car c; float age; Renderer[] rs; Material m;
    public static void On(Car c, float add, bool mine)
    {
        if (!c || c.dead) return; if (c.net && c.net.remote) return; if (c.burning && add > 0) { c.NetDouse(); c.health = Mathf.Max(c.health, 3); } var i = c.GetComponent<Iced>(); if (!i) { i = c.gameObject.AddComponent<Iced>(); i.c = c; i.m = new Material(ExoticFx.FrostMat); i.m.SetFloat("_Scale", 3.2f); i.rs = c.GetComponentsInChildren<MeshRenderer>(); foreach (var r in i.rs) if (r.enabled && r.name != "Fx" && r.gameObject.layer != Game.LFx) ExoticFx.Overlay(r, i.m); } i.k = Mathf.Min(1.2f, i.k + add); i.age = 0; if (i.k >= 1 && c.offT < 2) { c.offT = 5; Sfx.At(Sfx.GlassBreak, c.transform.position, .6f, .4f, 50); } if (c.ai && c.ai.mode == CarAI.Mode.Traffic) c.ai.Flee();
    }
    void Update() { if (!c || c.dead) { Destroy(this); return; } age += Time.deltaTime; if (age > 6) k -= Time.deltaTime * .14f; float a = Mathf.Clamp01(k); c.grip = Mathf.Lerp(1, .07f, a); ExoticFx.Amount(m, a); foreach (var r in rs) ExoticFx.Tint(r, new Color(.86f, .94f, 1f), a * .35f); if (k <= 0) Destroy(this); }
    void OnDestroy() { if (c) c.grip = 1; if (rs != null) foreach (var r in rs) { ExoticFx.Strip(r, m); ExoticFx.Tint(r, Color.white, 0); } if (m) Destroy(m); }
}

// No power: cars roll out, sirens and lights die, helicopters and saucers drop, street lights and signals go out, the radio is silent.
public static class Emp
{
    public const float SECS = 12; class Zone { public Vector3 p; public float r, until, t0; public readonly List<(int i, Vector3 at)> lamps = new List<(int, Vector3)>(); } static readonly List<Zone> zones = new List<Zone>(); class Cut { public Car c; public bool siren, loud; public float next; } static readonly List<Cut> cuts = new List<Cut>(); static Game G => Game.I; public static int Hit;
    // is the power out here? (flickers at the beginning and at the end)
    public static bool Dark(Vector3 p) { foreach (var z in zones) { float dx = p.x - z.p.x, dz = p.z - z.p.z; if (dx * dx + dz * dz > z.r * z.r) continue; float a = Time.time - z.t0, b = z.until - Time.time; if ((a < .7f || b < .9f) && Mathf.PerlinNoise(Time.time * 17, p.x * .37f) > .5f) continue; return true; } return false; }
    // nobody can call for help over a dead radio
    public static bool Silent => zones.Count > 0 && G && G.player && Dark(G.PlayerPos);
    public static void Burst(Vector3 p, float r, bool mine)
    {
        Hit = 0; Fx.Light(p + Vector3.up, new Color(.5f, .65f, 1f), 40, r * 1.6f, .45f); ExoticFx.Shell(p, new Color(.45f, .6f, 1f) * 1.6f, 1, r, .55f, true, 1); ExoticFx.Shell(p, new Color(.8f, .85f, 1f), .3f, r * .55f, .32f, false, 1); Sfx.At(XSfx.Zap, p, 1, Random.Range(.8f, .95f), 320); Sfx.At(Sfx.Boom, p, .5f, 1.5f, 260); for (int i = 0; i < 26; i++) ExoticFx.Arc(p + Random.insideUnitSphere * r * .3f, 1.6f, new Color(.65f, .8f, 1f, 1)); if (G.rig) G.rig.shake = Mathf.Max(G.rig.shake, Mathf.Clamp01(.8f - Vector3.Distance(p, G.cam.transform.position) / 60));
        foreach (var c in Car.all) if (c && !c.dead && !c.display && (c.transform.position - p).sqrMagnitude < (r + 2) * (r + 2)) Kill(c, SECS);
        foreach (var h in Helicopter.all) if (h && !h.dead && (h.transform.position - p).sqrMagnitude < (r + 14) * (r + 14)) { h.offT = SECS; h.offMine |= mine; Hit++; } foreach (var s in Aliens.saucers) if (s && !s.dead && (s.transform.position - p).sqrMagnitude < (r + 14) * (r + 14)) { s.offT = SECS; s.offMine |= mine; Hit++; } if (Aliens.ship && (Aliens.ship.transform.position - p).magnitude < 260) Aliens.ship.Blast(260, mine);
        var z = new Zone { p = p, r = r + 10, t0 = Time.time, until = Time.time + SECS }; for (int i = 0; i < World.lampLights.Count; i++) { var l = World.lampLights[i]; if (l.y > -100 && (l - p).sqrMagnitude < z.r * z.r) { z.lamps.Add((i, l)); World.lampLights[i] = new Vector3(0, -5000, 0); ExoticFx.Arc(l, 1, new Color(1, .9f, .6f, 1)); } } zones.Add(z); if (mine) G.hud.HitMark(Hit > 0);
    }
    public static void Kill(Car c, float secs)
    {
        if (!c || c.dead || c.net && c.net.remote) return; Hit++; bool fresh = c.offT <= 0; c.offT = Mathf.Max(c.offT, secs); if (!fresh) return; cuts.Add(new Cut { c = c, siren = c.siren, loud = c.playerDriven }); c.SetSiren(false); if (c.playerDriven) c.SetPlayerAudio(false); Sfx.At(XSfx.Zap, c.transform.position, .5f, Random.Range(1.2f, 1.6f), 50); for (int i = 0; i < 5; i++) ExoticFx.Arc(c.EnginePos, .8f, new Color(.65f, .8f, 1, 1));
    }
    public static void Tick(float dt)
    {
        for (int i = zones.Count - 1; i >= 0; i--) if (Time.time > zones[i].until) { foreach (var (k, at) in zones[i].lamps) if (k < World.lampLights.Count) World.lampLights[k] = at; zones.RemoveAt(i); }
        for (int i = cuts.Count - 1; i >= 0; i--)
        {
            var q = cuts[i]; if (!q.c || q.c.dead) { cuts.RemoveAt(i); continue; } if (q.c.offT > 0) { if (q.c.siren) q.c.SetSiren(false); if (q.c.thr) q.c.thr.boost = q.c.thr.lift = false; q.next -= dt; if (q.next <= 0) { q.next = Random.Range(.25f, .9f); ExoticFx.Arc(q.c.transform.TransformPoint(new Vector3(Random.Range(-.7f, .7f), .8f, Random.Range(-1.5f, 1.8f))), .5f, new Color(.6f, .75f, 1, 1)); } continue; }
            if (q.siren && q.c.police && G.wanted > 0) q.c.SetSiren(true); if (q.c.playerDriven) q.c.SetPlayerAudio(true); cuts.RemoveAt(i);
        }
    }
    public static void Clear() { foreach (var z in zones) foreach (var (k, at) in z.lamps) if (k < World.lampLights.Count) World.lampLights[k] = at; zones.Clear(); foreach (var q in cuts) if (q.c) q.c.offT = 0; cuts.Clear(); }
}
