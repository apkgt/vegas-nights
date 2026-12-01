using System.Collections.Generic;
using UnityEngine;

// The sixth star. The police and the army pull out, the sky turns, and a mothership comes down over the city. Hunter saucers
// chase you, shoot plasma and pull you up in a beam; soldiers beam down, always know where you are and blink closer when you run.
// They stop when the mothership falls, or when nothing of theirs has seen you for a long time.
public static class Aliens
{
    public static bool Active; public static float presence; public static Mothership ship; public static readonly List<Saucer> saucers = new List<Saucer>(); public static readonly List<Ped> foot = new List<Ped>();
    public static int killed, downed; static float time, saucerT, footT, pulseT, panicT, callT; static int pending;
    static Game G => Game.I;
    public static readonly Color GLOW = new Color(.28f, 1f, .56f);
    public static int MaxSaucers => time < 60 ? 2 : time < 140 ? 3 : 4; public static int MaxFoot => time < 25 ? 3 : time < 80 ? 6 : 9;

    public static void Begin()
    {
        if (Active) return; Active = true; Sfx.Play(Sfx.Rumble, .55f); time = 0; killed = downed = 0; saucerT = 5; footT = 9; pulseT = 10; panicT = 0; callT = 4; pending = 0;
        Sfx.Play(Sfx.AlienArrive, .6f); Bus.Emit("aliens.begin"); G.hud.Big("THEY ARE HERE", GLOW, 4.2f); if (!ship) ship = Mothership.Spawn(G.PlayerPos);
    }
    // they leave: the ship climbs away, saucers follow, soldiers vanish where they stand
    public static void End()
    {
        if (!Active) return; Active = false; Bus.Emit("aliens.end", ship && ship.dying); if (ship) ship.Leave(); foreach (var s in saucers) if (s && !s.dead) s.Leave(); foreach (var p in foot.ToArray()) if (p && !p.Dead) { Fx.Blink(p.transform.position); Object.Destroy(p.gameObject); } foot.Clear();
    }
    public static void Tick(float dt)
    {
        presence = Mathf.MoveTowards(presence, Active ? 1 : 0, dt / (Active ? 7f : 9f)); saucers.RemoveAll(x => !x); foot.RemoveAll(x => !x || x.Dead); if (!Active || G.busy) return; time += dt; var pp = G.PlayerPos;
        saucerT -= dt; int up = 0; foreach (var s in saucers) if (!s.dead && !s.leaving) up++; if (saucerT <= 0 && up < MaxSaucers && ship && !ship.dying) { saucerT = up == 0 ? 4 : Random.Range(8f, 13f); Saucer.Spawn(ship.Bay()); }
        footT -= dt; if (footT <= 0 && foot.Count + pending < MaxFoot) { footT = foot.Count < 2 ? 1.4f : Random.Range(2.4f, 4.6f); if (Landing(pp, out var at)) { pending++; BeamDown.Make(at, () => { pending--; if (Active) foot.Add(Ped.SpawnAlien(at)); }); } else footT = .5f; }
        // they can sense you when they are close: hiding only works once they have lost the area
        pulseT -= dt; if (pulseT <= 0) { pulseT = 13; foreach (var s in saucers) if (!s.dead && (s.transform.position - pp).sqrMagnitude < 110 * 110) { G.Seen(); Sfx.At(Sfx.UfoPulse, s.transform.position, .8f, 1, 220); break; } }
        panicT -= dt; if (panicT <= 0) { panicT = 4; G.PanicAround(pp, 110, true); foreach (var c in Car.all) if (c && c.ai && c.ai.mode == CarAI.Mode.Traffic && (c.transform.position - pp).sqrMagnitude < 90 * 90 && Random.value < .4f) c.ai.Flee(); }
        callT -= dt; if (callT <= 0 && foot.Count > 0) { callT = Random.Range(3f, 7f); var a = foot[Random.Range(0, foot.Count)]; if (a) Sfx.At(Sfx.AlienCall, a.transform.position + Vector3.up * 1.7f, .9f, Random.Range(.8f, 1.15f), 110); }
    }
    // open ground near the player, ahead of them when they drive
    static bool Landing(Vector3 pp, out Vector3 at)
    {
        at = pp; var v = G.player.InCar ? G.player.car.rb.linearVelocity : Vector3.zero; v.y = 0; var c = pp + Vector3.ClampMagnitude(v * 3.2f, 130); bool far = v.magnitude > 9;
        for (int i = 0; i < 10; i++)
        {
            float a = Random.value * 6.283f, r = far ? Random.Range(4f, 22f) : Random.Range(15f, 42f); var p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r; if (Ground(p, pp.y, out var g) && !Physics.Raycast(g + Vector3.up * 2.2f, Vector3.up, 90, Game.GroundMask, QueryTriggerInteraction.Ignore)) { at = g; return true; }
        }
        return false;
    }
    // a place to stand: solid ground, no wall or car in the way, not water
    public static bool Ground(Vector3 p, float y, out Vector3 g)
    {
        g = p; if (!Physics.Raycast(new Vector3(p.x, y + 14, p.z), Vector3.down, out var h, 34, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .75f) return false; g = h.point; if (World.Lake(g)) return false; return !Physics.CheckCapsule(g + Vector3.up * .55f, g + Vector3.up * 1.7f, .38f, Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp, QueryTriggerInteraction.Ignore);
    }
    public static void OnKilled(Ped p, bool byPlayer) { foot.Remove(p); Sfx.At(Sfx.AlienDie, p.transform.position + Vector3.up, 1, Random.Range(.85f, 1.1f), 120); if (!byPlayer) return; killed++; G.kills++; G.hud.HitMark(true); G.money += 400; }
    public static void OnSaucerDown(bool byPlayer) { if (!byPlayer) return; downed++; G.hud.HitMark(true); G.money += 5000; G.hud.Toast("SAUCER DOWN  +$5,000", GLOW); saucerT = Mathf.Max(saucerT, 9); }
    public static void OnShipDown() { G.money += 250000; G.hud.Big("MOTHERSHIP DESTROYED", GLOW, 5); G.hud.Toast("+$250,000", new Color(.5f, 1, .6f)); Sfx.Play(Sfx.Jackpot); G.ClearWanted(); }

    // ------------------------------------------------------------------ hull materials
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(); static Texture2D white, black;
    static Texture2D Px(Color c, bool linear) { var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear); t.SetPixel(0, 0, c); t.Apply(); return t; }
    static Material Hull(Color c, float smooth, float metal, float wear)
    {
        if (!white) { white = Px(Color.white, false); black = Px(Color.black, false); } var m = new Material(G.tKit); m.SetTexture("_BaseMap", white); m.SetColor("_BaseColor", c); m.SetTexture("_MetallicGlossMap", Px(new Color(metal, metal, metal, smooth), true)); m.SetFloat("_Smoothness", 1); m.SetTexture("_EmissionMap", black); m.SetColor("_EmissionColor", Color.black); m.SetVector("_SpecColor", new Vector4(wear, 0, 0, 0)); return m;
    }
    public static Material Mat(string n)
    {
        n = n.Replace(" (Instance)", ""); if (mats.TryGetValue(n, out var m) && m) return m;
        switch (n)
        {
            case "UfoHull": m = Hull(new Color(.105f, .112f, .125f), .60f, .92f, 1); break;
            case "UfoPlate": m = Hull(new Color(.27f, .28f, .295f), .56f, .95f, 1); break;
            case "UfoRib": m = Hull(new Color(.032f, .033f, .037f), .42f, .5f, .7f); break;
            case "UfoGlow": m = Mats.Emissive(new Color(.05f, .3f, .15f), GLOW * 3.2f, .7f); break;
            case "UfoLights": m = Mats.Emissive(new Color(.4f, .5f, .45f), new Color(1.5f, 2.3f, 1.9f), .6f); break;
            case "UfoGlass": m = Mats.Lit(new Color(.012f, .03f, .024f), .97f, .25f); break;
            default: m = Hull(new Color(.12f, .125f, .135f), .5f, .9f, 1); break;
        }
        mats[n] = m; return m;
    }
    public static void Dress(GameObject go) { foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = Mat(ms[i] ? ms[i].name : ""); r.sharedMaterials = ms; } }
    // plain stand-ins, used only while a model is missing
    public static GameObject StandIn(float R, float H)
    {
        var g = new GameObject("ufo"); var a = new MB(); a.Cyl(new Vector3(0, -H * .5f, 0), R * .25f, R, H * .5f, 48); a.Cyl(Vector3.zero, R, R * .3f, H * .35f, 48); a.Cyl(new Vector3(0, H * .35f, 0), R * .3f, R * .12f, H * .3f, 32); var b = a.Build("Body", Mat("UfoHull"), g.transform); var c = new MB(); c.Cyl(new Vector3(0, -H * .53f, 0), R * .24f, R * .24f, H * .04f, 32); c.Build("Core", Mat("UfoGlow"), g.transform, false); return g;
    }
    static Texture2D fade; public static Texture2D Fade { get { if (!fade) { var px = new Color32[4 * 64]; for (int y = 0; y < 64; y++) for (int x = 0; x < 4; x++) { float t = y / 63f; px[y * 4 + x] = new Color32(255, 255, 255, (byte)(255 * (.35f + .65f * Mathf.Pow(t, 1.4f)))); } fade = Mats.Tex(4, 64, px, false, false); } return fade; } }
}

// A column of light that sets somebody down.
public class BeamDown : MonoBehaviour
{
    float t; System.Action done; Material m; Light l; const float LEN = 1.25f;
    public static void Make(Vector3 p, System.Action done)
    {
        var go = new GameObject("beam down"); go.transform.position = p; var b = go.AddComponent<BeamDown>(); b.done = done; b.m = Mats.Additive(new Color(.3f, 1f, .6f, 0)); var mb = new MB(); mb.Cyl(Vector3.zero, .85f, .85f, 170, 20, false); var g = mb.Build("column", b.m, go.transform, false); g.layer = Game.LFx;
        b.l = go.AddComponent<Light>(); b.l.type = LightType.Point; b.l.range = 14; b.l.color = Aliens.GLOW; b.l.shadows = LightShadows.None; b.l.intensity = 0; Sfx.At(Sfx.Blink, p, 1, .8f, 160);
    }
    void Update()
    {
        t += Time.deltaTime; float k = Mathf.Clamp01(t / LEN), a = Mathf.Sin(k * Mathf.PI); m.SetColor("_BaseColor", new Color(.3f, 1f, .6f, .42f * a)); transform.localScale = new Vector3(.35f + .65f * a, 1, .35f + .65f * a); l.intensity = 7 * a;
        if (Random.value < Time.deltaTime * 50) Fx.Glow(transform.position + new Vector3(Random.Range(-.6f, .6f), Random.Range(0, 3f), Random.Range(-.6f, .6f)), Vector3.up * Random.Range(1f, 4f), Random.Range(.08f, .25f), .5f, Aliens.GLOW);
        if (k > .55f && done != null) { var d = done; done = null; d(); Fx.Blink(transform.position); } if (k >= 1) Destroy(gameObject);
    }
    void OnDestroy() { if (m) Destroy(m); }
}

// Plasma: a bolt you can see coming. Exact hits use the same rules as bullets; it also scorches whatever is next to the impact.
public class Plasma : MonoBehaviour
{
    static readonly Stack<Plasma> pool = new Stack<Plasma>(); static int alive; Vector3 d; float v, dmg, life, splash, size; object who; Car own; bool mine; LineRenderer lr; Light li;
    static Game G => Game.I; public static int Alive => alive;
    public static void Fire(Vector3 p, Vector3 dir, float dmg, object who, Car own, bool mine, float speed = 110, float size = 1, float splash = 1.5f)
    {
        if (alive > 90) return; Plasma b = null; while (pool.Count > 0 && !b) b = pool.Pop();
        if (!b)
        {
            var go = new GameObject("plasma") { layer = Game.LFx }; b = go.AddComponent<Plasma>(); b.lr = go.AddComponent<LineRenderer>(); b.lr.sharedMaterial = Fx.PlasmaMat; b.lr.positionCount = 2; b.lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; b.lr.numCapVertices = 3;
            b.lr.startColor = new Color(.25f, 1f, .5f, 0); b.lr.endColor = new Color(.75f, 1f, .85f, 1); b.li = go.AddComponent<Light>(); b.li.type = LightType.Point; b.li.color = Aliens.GLOW; b.li.shadows = LightShadows.None;
        }
        b.gameObject.SetActive(true); alive++; b.transform.position = p; b.d = dir.normalized; b.v = speed; b.dmg = dmg; b.who = who; b.own = own; b.mine = mine; b.size = size; b.splash = splash; b.life = 420 / speed; b.lr.widthMultiplier = .16f * size; b.li.range = 7 * size; b.li.intensity = 1.6f * size; b.Draw(.4f); Fx.PlasmaMuzzle(p, dir, size);
    }
    void Draw(float len) { lr.SetPosition(0, transform.position - d * len * 2.6f * size); lr.SetPosition(1, transform.position); }
    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; life -= dt; float step = v * dt; var p = transform.position; var end = Combat.Bullet(p, d, step, dmg, who, own, mine, true); var full = p + d * step;
        if ((end - full).sqrMagnitude > .0004f || life <= 0) { if (life > 0) Hit(end); Off(); return; }
        transform.position = full; Draw(.42f); if (Random.value < .6f) Fx.Glow(full, Random.insideUnitSphere * .4f, .16f * size, .16f, Aliens.GLOW);
    }
    void Hit(Vector3 p)
    {
        var n = -d; bool solid = Physics.Raycast(p - d * .4f, d, out var h, .9f, Game.GroundMask, QueryTriggerInteraction.Ignore); if (solid) n = h.normal; Fx.PlasmaHit(p, n, size, solid && Random.value < .6f); Sfx.At(Sfx.PlasmaHit, p, .7f, Random.Range(.9f, 1.15f), 130); if (splash <= 0) return;
        if (!mine) { var pl = G.player; if (!pl.InCar && !G.busy) { float k = 1 - Vector3.Distance(p, G.PlayerPos + Vector3.up) / (splash * size + .6f); if (k > 0) G.HurtBullet(dmg * .22f * k, p); } }
        else foreach (var q in Ped.all) { if (!q || q.Dead || q.cop && q.unit != Ped.Unit.Alien && !mine) continue; float k = 1 - Vector3.Distance(p, q.transform.position + Vector3.up) / (splash * size + .4f); if (k > .2f) { q.Shot(dmg * .3f * k, p, (q.transform.position + Vector3.up - p).normalized, null, true, false); break; } }
    }
    void Off() { alive--; gameObject.SetActive(false); pool.Push(this); }
}

// Hunter saucer: dashes round the player, keeps a line of sight, fires bolts, and hovers overhead to pull cars and people up.
public class Saucer : MonoBehaviour, IShootable
{
    public static bool noBeam; public bool dead, leaving, los; public float hp = 460, maxHp = 460; Vector3 vel, acc, desired, beamG; float yaw, yawRate, pickT, losT, shotT = 3, beamCd, beamT, beamDmg, smokeT, deadT, leaveT, roofT, roof, ringV = 60, fireT, hitT, ringA; int burst, side, phase; bool byPlayer, crashed; Transform ring, core, gunL, gunR, beamP; Quaternion ring0; Light lamp, beamL; Transform cone; Material coneM; AudioSource hum, beamS; Rigidbody rb;
    static Game G => Game.I; public bool Beaming => phase == 2;
    static float Roof(Vector3 p) => Physics.Raycast(new Vector3(p.x, 430, p.z), Vector3.down, out var h, 450, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0;
    public static Saucer Spawn(Vector3 pos)
    {
        var go = new GameObject("Saucer"); go.transform.position = pos; bool real = G.ufoScout; var m = real ? Instantiate(G.ufoScout, go.transform, false) : Aliens.StandIn(7.5f, 4.2f); m.transform.SetParent(go.transform, false); m.transform.localPosition = Vector3.zero; if (real) { m.transform.localRotation = Quaternion.Euler(0, 180, 0) * m.transform.localRotation; Aliens.Dress(m); }
        var s = go.AddComponent<Saucer>(); s.Setup(); Aliens.saucers.Add(s); return s;
    }
    void Setup()
    {
        Transform F(string n) => HumanBody.Find(transform, n); ring = F("Ring"); if (ring) ring0 = ring.localRotation; core = F("Core"); gunL = F("Gun_L"); gunR = F("Gun_R"); beamP = F("Beam"); float R = 7.2f, H = 3.4f; var body = F("Body"); if (body) { var mr = body.GetComponent<MeshRenderer>(); if (mr) { R = Mathf.Max(mr.bounds.extents.x, mr.bounds.extents.z); H = mr.bounds.size.y; } }
        for (int i = 0; i < 3; i++) { var c = new GameObject("hit"); c.transform.SetParent(transform, false); c.transform.localRotation = Quaternion.Euler(0, i * 60, 0); c.AddComponent<BoxCollider>().size = new Vector3(R * 1.82f, H * .42f, R * .98f); } var d = new GameObject("hit"); d.transform.SetParent(transform, false); var sc = d.AddComponent<SphereCollider>(); sc.radius = H * .5f; sc.center = Vector3.up * H * .12f;
        rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; Game.SetLayer(gameObject, Game.LCar); hum = Sfx.Loop(gameObject, Sfx.UfoLoop, .55f, 320); hum.dopplerLevel = .5f; hum.pitch = Random.Range(.92f, 1.08f);
        var lg = new GameObject("core light"); lg.transform.SetParent(transform, false); lg.transform.localPosition = new Vector3(0, -2.4f, 0); lamp = lg.AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 30; lamp.color = Aliens.GLOW; lamp.intensity = 7; lamp.shadows = LightShadows.None;
        var cm = new MB(); cm.Cyl(Vector3.zero, 3.4f, 1.1f, 1, 40, false); coneM = Mats.Additive(new Color(.35f, 1f, .6f, .16f), Aliens.Fade); var cg = cm.Build("beam", coneM, transform, false); cg.layer = Game.LFx; cone = cg.transform; cg.SetActive(false);
        var bl = new GameObject("beam light"); bl.transform.SetParent(transform, false); beamL = bl.AddComponent<Light>(); beamL.type = LightType.Point; beamL.range = 16; beamL.color = Aliens.GLOW; beamL.shadows = LightShadows.None; beamL.intensity = 0;
        beamCd = Random.Range(9f, 15f); desired = transform.position + Vector3.down * 40; vel = Vector3.down * 20;
    }
    public void Leave() { leaving = true; EndBeam(); }
    void OnDestroy() { Aliens.saucers.Remove(this); if (coneM) Destroy(coneM); }

    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; if (ring && !crashed) { ringA += ringV * dt; ring.localRotation = Quaternion.AngleAxis(ringA, Vector3.up) * ring0; } if (hitT > 0) hitT -= dt;
        if (crashed) { Wreck(dt); return; } if (dead) { Fall(dt); return; } if (offT > 0) { NoPower(dt); return; }
        var pos = transform.position; var target = G.Pursuit; var pl = G.PlayerPos + Vector3.up * 1.1f; var flat = target - pos; flat.y = 0; float dist = flat.magnitude;
        losT -= dt; if (losT <= 0) { losT = .2f; los = !leaving && !Oddities.Hidden && (pos - pl).magnitude < 190 && !Physics.Linecast(pos + Vector3.down * 2.4f, pl, Game.GroundMask, QueryTriggerInteraction.Ignore); if (los) G.Seen(); }
        float max = 40; pickT -= dt;
        if (leaving) { leaveT += dt; desired = pos + Vector3.up * 200 + vel.normalized * 30; max = 40 + leaveT * 60; if (leaveT > 9) { Destroy(gameObject); return; } }
        else if (phase > 0) { Beam(dt, pl, ref max); }
        else if (dist > 110) { desired = target - flat.normalized * 30; desired.y = target.y + 46; max = 92; }
        else if (pickT <= 0)
        {
            pickT = Random.Range(1.2f, 2.6f); float best = -1e9f; var pick = desired;
            for (int i = 0; i < 9; i++) { float a = Random.value * 6.283f; var c = target + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Random.Range(20f, 40f); c.y = target.y + Random.Range(12f, 25f); float rf = Roof(c), sc = Random.value * 3; if (rf > c.y - 5) { sc -= 8 + (rf - c.y) * .12f; c.y = rf + 8; } if (Physics.Linecast(c + Vector3.down * 2, target + Vector3.up * 1.4f, Game.GroundMask, QueryTriggerInteraction.Ignore)) sc -= 10; foreach (var o in Aliens.saucers) if (o && o != this && !o.dead && (o.transform.position - c).sqrMagnitude < 400) sc -= 6; sc -= Mathf.Abs(Vector3.Distance(c, pos) - 24) * .04f; if (sc > best) { best = sc; pick = c; } }
            desired = pick;
        }
        if (!leaving && phase == 0) { beamCd -= dt; if (beamCd <= 0 && !noBeam && los && !G.busy && dist < 75 && !Physics.Raycast(pl + Vector3.up, Vector3.up, 26, Game.GroundMask, QueryTriggerInteraction.Ignore)) { phase = 1; beamT = 4.5f; beamDmg = 0; } }
        // clear of roofs and of the other saucers
        roofT -= dt; if (roofT <= 0) { roofT = .12f; roof = Mathf.Max(Roof(pos), Mathf.Max(Roof(pos + vel * .5f), Roof(pos + vel * 1.0f))); } var want = desired; want.y = Mathf.Max(want.y, roof + 6); var wv = Vector3.ClampMagnitude((want - pos) * 1.5f, max); if (roof + 4.5f > pos.y) { wv.x *= .3f; wv.z *= .3f; wv.y = Mathf.Max(wv.y, 18); }
        foreach (var o in Aliens.saucers) if (o && o != this && !o.crashed) { var df = pos - o.transform.position; float q = df.magnitude; if (q < 18 && q > .1f) wv += df / q * (18 - q) * 1.6f; }
        var v0 = vel; vel = Vector3.MoveTowards(vel, wv, (phase == 2 ? 14 : 46) * dt); acc = Vector3.Lerp(acc, (vel - v0) / dt, 1 - Mathf.Exp(-dt * 6)); pos += vel * dt + new Vector3(Mathf.Sin(Time.time * 1.7f + yaw), Mathf.Sin(Time.time * 2.3f), Mathf.Cos(Time.time * 1.9f)) * .35f * dt; transform.position = pos;
        var look = pl - pos; look.y = 0; float wy = look.sqrMagnitude > 1 ? Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg : yaw; yaw = Mathf.SmoothDampAngle(yaw, wy, ref yawRate, .5f, 160); var up = (Vector3.up * 15 + Vector3.ProjectOnPlane(acc, Vector3.up) * .55f + Vector3.ProjectOnPlane(vel, Vector3.up) * .10f).normalized; var f = Quaternion.Euler(0, yaw, 0) * Vector3.forward; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(f, up), up), 1 - Mathf.Exp(-dt * 7));
        lamp.intensity = (5 + 2.5f * Mathf.Sin(Time.time * 5 + yaw * .01f)) * (hitT > 0 ? 2.2f : 1); ringV = Mathf.Lerp(ringV, phase == 2 ? 420 : 70 + vel.magnitude * 4, dt * 2); hum.pitch = Mathf.Lerp(hum.pitch, .85f + vel.magnitude * .009f + (phase == 2 ? .25f : 0), dt * 3);
        if (!leaving && los && phase != 2 && !G.busy) Attack(pl, dt);
        if (hp < maxHp * .5f) { smokeT -= dt; if (smokeT <= 0) { smokeT = .06f; Fx.Smoke(pos + Random.insideUnitSphere * 2.5f, vel * .2f, 1.2f, hp < maxHp * .25f ? .08f : .35f, 2); if (Random.value < .5f) Fx.Glow(pos + Random.insideUnitSphere * 4, Random.insideUnitSphere * 6, .3f, .4f, Aliens.GLOW); } }
        if (roof > pos.y - 16 && Random.value < dt * 14) { float a = Random.value * 6.283f; Fx.Dust(new Vector3(pos.x + Mathf.Cos(a) * 5, roof + .3f, pos.z + Mathf.Sin(a) * 5), new Vector3(Mathf.Cos(a), .1f, Mathf.Sin(a)) * 7, 1.3f, .16f); }
    }
    void Attack(Vector3 pl, float dt)
    {
        shotT -= dt; float d = Vector3.Distance(pl, transform.position); if (shotT > 0 || d > 130) return; if (burst <= 0) burst = Random.Range(4, 9); burst--; shotT = burst > 0 ? .14f : Random.Range(1.9f, 3.4f); var g = side++ % 2 == 0 ? gunL : gunR; var m = g ? g.position : transform.position + transform.forward * 5 + Vector3.down * 1.4f;
        var pv = G.player.InCar ? G.player.car.rb.linearVelocity : G.player.cc.velocity; var aim = pl + pv * (d / 105f) * Random.Range(.55f, 1.05f) + Random.insideUnitSphere * (1.1f + d * .024f + pv.magnitude * .05f) + Vector3.down * .2f; Sfx.At(Sfx.ShotPlasma, m, .9f, Random.Range(.8f, .92f), 320); Plasma.Fire(m, aim - m, 7.5f, this, null, false, 100, 1.35f, 1.4f);
    }
    // ------------------------------------------------------------------ tractor beam
    void Beam(float dt, Vector3 pl, ref float max)
    {
        beamT -= dt; var pos = transform.position; float flat = new Vector2(pl.x - pos.x, pl.z - pos.z).magnitude;
        if (phase == 1) { desired = pl + Vector3.up * 15; max = 60; if (flat < 3 && Mathf.Abs(pos.y - desired.y) < 5) { phase = 2; beamT = 6; cone.gameObject.SetActive(true); if (beamS) Destroy(beamS); beamS = Sfx.Loop(gameObject, Sfx.BeamLoop, .7f, 160); } else if (beamT <= 0 || G.busy) EndBeam(); return; }
        // the beam drags behind you: run or drive out of it, or shoot the saucer until it lets go
        desired = new Vector3(pl.x, Mathf.Max(desired.y, roof + 10), pl.z); max = G.player.InCar ? 10f : 4.6f; var from = beamP ? beamP.position : pos + Vector3.down * 2; float len = Physics.Raycast(from, Vector3.down, out var h, 60, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.distance : 30; beamG = from + Vector3.down * len;
        cone.position = beamG; cone.rotation = Quaternion.Euler(0, Time.time * 90, 0); float puls = 1 + .06f * Mathf.Sin(Time.time * 22); cone.localScale = new Vector3(puls, len, puls); coneM.SetColor("_BaseColor", new Color(.35f, 1f, .6f, .17f + .05f * Mathf.Sin(Time.time * 31))); beamL.transform.position = beamG + Vector3.up * 3; beamL.intensity = 4.5f;
        for (int i = 0; i < 2; i++) if (Random.value < dt * 40) { float a = Random.value * 6.283f, r = Random.Range(.3f, 3f); Fx.Glow(beamG + new Vector3(Mathf.Cos(a) * r, Random.Range(0, 3f), Mathf.Sin(a) * r), Vector3.up * Random.Range(4f, 11f), Random.Range(.06f, .2f), 1, Aliens.GLOW); } if (Random.value < dt * 10) Fx.Dust(beamG + Random.insideUnitSphere * 2, Vector3.up * 3, 1, .25f);
        var P = G.player; if (!P.InCar && !P.IsDown && !G.busy)
        {
            var to = new Vector3(pos.x - P.transform.position.x, 0, pos.z - P.transform.position.z); if (to.magnitude < 3.3f) { P.Launch(Vector3.up * 3.7f); if (P.cc.enabled) P.cc.Move(to * Mathf.Min(1, dt * 1.1f)); if (from.y - P.transform.position.y < 4.2f) { EndBeam(); G.Abducted(); return; } }
        }
        if (Random.value < dt * 3) foreach (var q in Ped.all) if (q && !q.Dead && !q.cop && q.st != Ped.State.Knocked && new Vector2(q.transform.position.x - beamG.x, q.transform.position.z - beamG.z).magnitude < 3.2f) { q.Knock(Vector3.up * Random.Range(6f, 9f), Random.insideUnitSphere * 3); break; }
        if (beamT <= 0 || beamDmg > 120 || G.busy) EndBeam();
    }
    void FixedUpdate()
    {
        if (phase != 2) return; var P = G.player; foreach (var c in Car.all) { if (!c || !c.rb || c.rb.isKinematic || c.tracked) continue; var p = c.transform.position; var to = new Vector3(beamG.x - p.x, 0, beamG.z - p.z); if (to.sqrMagnitude > 4.3f * 4.3f || p.y > transform.position.y - 5) continue; float lift = P.car == c ? 15.5f : 13.5f; c.rb.AddForce(Vector3.up * (lift - c.rb.linearVelocity.y * 1.2f) + to * 2.2f - Vector3.ProjectOnPlane(c.rb.linearVelocity, Vector3.up) * .7f, ForceMode.Acceleration); c.rb.AddTorque(Random.insideUnitSphere * .5f, ForceMode.Acceleration); }
    }
    void EndBeam() { if (phase == 0) return; phase = 0; beamCd = Random.Range(10f, 17f); cone.gameObject.SetActive(false); beamL.intensity = 0; if (beamS) Destroy(beamS); pickT = 0; }

    // without power a saucer is a plate: it tumbles until the power is back or the ground comes
    [System.NonSerialized] public float offT; [System.NonSerialized] public bool offMine;
    void NoPower(float dt)
    {
        offT -= dt; if (phase > 0) EndBeam(); lamp.intensity = Mathf.PerlinNoise(Time.time * 20, yaw) > .72f ? 5 : 0; ringV = Mathf.MoveTowards(ringV, 0, dt * 90); hum.pitch = Mathf.MoveTowards(hum.pitch, .3f, dt * .4f); vel += Vector3.down * 7 * dt; vel = new Vector3(vel.x * (1 - dt * .5f), Mathf.Max(vel.y, -16), vel.z * (1 - dt * .5f)); yaw += 90 * dt; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(18 + Mathf.Sin(offT * 2.5f) * 10, yaw, 20 * Mathf.Sin(offT * 1.7f)), dt * 2.5f); if (Random.value < dt * 14) ExoticFx.Arc(transform.position + Random.insideUnitSphere * 4, 1.2f, Aliens.GLOW); var next = transform.position + vel * dt;
        if (Physics.SphereCast(transform.position, 1.6f, vel.normalized, out var h, vel.magnitude * dt + 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore) || next.y < 1) { Damage(99999, offMine); return; } transform.position = next;
    }

    // ------------------------------------------------------------------ damage
    public void Bullet(float dmg, Vector3 at, bool mine) { hitT = .12f; if (Random.value < .5f) Fx.Glow(at, Random.insideUnitSphere * 5, .25f, .25f, Aliens.GLOW); Damage(dmg, mine); }
    public void Blast(float power, bool mine) => Damage(power * 1.35f, mine);
    void Damage(float d, bool mine)
    {
        if (dead) return; hp -= d; beamDmg += d; if (mine) byPlayer = true; if (hp > 0) return; dead = true; deadT = 0; EndBeam(); lamp.intensity = 0; yawRate = Random.value < .5f ? 320 : -320; Fx.Explosion(transform.position, 4); for (int i = 0; i < 30; i++) Fx.Glow(transform.position, Random.onUnitSphere * Random.Range(4f, 20f), .4f, .8f, Aliens.GLOW); Aliens.OnSaucerDown(byPlayer);
    }
    void Fall(float dt)
    {
        deadT += dt; vel += Vector3.down * 8.5f * dt; vel.x *= 1 - dt * .2f; vel.z *= 1 - dt * .2f; yaw += yawRate * dt; hum.pitch = Mathf.MoveTowards(hum.pitch, .3f, dt * .4f); smokeT -= dt; if (smokeT <= 0) { smokeT = .035f; Fx.Smoke(transform.position + Random.insideUnitSphere * 3, vel * .2f, 1.8f, .07f, 3); Fx.Fire(transform.position + Random.insideUnitSphere * 2, vel * .6f, 1.3f); Fx.Glow(transform.position + Random.insideUnitSphere * 4, Random.insideUnitSphere * 8, .3f, .5f, Aliens.GLOW); }
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(24 + Mathf.Sin(deadT * 3) * 14, yaw, 30 * Mathf.Sin(deadT * 1.9f)), dt * 3); var next = transform.position + vel * dt;
        if (Physics.SphereCast(transform.position, 1.6f, vel.normalized, out var h, vel.magnitude * dt + 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore) || next.y < 1) Crash(h.collider ? h.point : new Vector3(next.x, .3f, next.z)); else transform.position = next;
    }
    void Crash(Vector3 p)
    {
        crashed = true; deadT = 0; Combat.Explode(p + Vector3.up, 12, 430, byPlayer); Fx.PlasmaHit(p + Vector3.up, Vector3.up, 6); if (hum) Destroy(hum); Sfx.Loop(gameObject, Sfx.FireLoop, 1, 90); var burnt = Mats.Lit(new Color(.11f, .105f, .10f), .18f, .4f); foreach (var r in GetComponentsInChildren<MeshRenderer>()) { if (r.gameObject == cone.gameObject) continue; var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = burnt; r.sharedMaterials = ms; } vel = new Vector3(vel.x, 0, vel.z) * .2f; if (byPlayer && Random.value < .6f) G.DropWeapon(Gun.Plasma, p + new Vector3(Random.Range(-6f, 6f), 1, Random.Range(-6f, 6f)));
    }
    void Wreck(float dt)
    {
        deadT += dt; var p = transform.position; float gy = Physics.Raycast(p + Vector3.up * 2, Vector3.down, out var h, 300, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0; vel += Vector3.down * 9.8f * dt; vel.x *= 1 - dt * 2; vel.z *= 1 - dt * 2; p += vel * dt; if (p.y < gy + .9f) { p.y = gy + .9f; vel.y = 0; } transform.position = p; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(13, yaw, 19), dt * 4); smokeT -= dt;
        if (deadT < 32 && smokeT <= 0) { smokeT = .07f; var q = transform.TransformPoint(new Vector3(Random.Range(-4f, 4f), .6f, Random.Range(-4f, 4f))); Fx.Fire(q, Vector3.up * 1.2f, Random.Range(.9f, 1.8f)); if (Random.value < .6f) Fx.Smoke(q + Vector3.up, Vector3.up * 2.6f, 1.7f, .14f, 3.6f); if (Random.value < .15f) Fx.Glow(q, Vector3.up * 3 + Random.insideUnitSphere * 3, .3f, .6f, Aliens.GLOW); } if (deadT > 45) Destroy(gameObject);
    }
}

// The mothership: hangs over the city, sends out saucers, and every now and then burns the spot you are standing on.
public class Mothership : MonoBehaviour, IShootable
{
    public float hp = 5200, maxHp = 5200; public bool dying, leaving; float spinA; Quaternion ring0, iris0; Transform ring, iris, beamP; readonly List<Transform> bays = new List<Transform>(); Vector3 vel; float alt = 320, altT, orbit, dieT, leaveT, boomT, gunT = 20, gunP, hitToast; int gun; Vector3 aim; LineRenderer lr; Light ground, under; AudioSource hum, charge, throb; float R = 120; Material irisM; bool told; float shots;
    static Game G => Game.I; public float Hull => Mathf.Clamp01(hp / maxHp);
    static float Roof(Vector3 p) => Physics.Raycast(new Vector3(p.x, 700, p.z), Vector3.down, out var h, 720, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0;
    public static Mothership Spawn(Vector3 around)
    {
        var go = new GameObject("Mothership"); float a = Random.value * 6.283f; go.transform.position = around + new Vector3(Mathf.Cos(a) * 260, 1300, Mathf.Sin(a) * 260); bool real = G.ufoMother; var m = real ? Instantiate(G.ufoMother, go.transform, false) : Aliens.StandIn(120, 46); m.transform.SetParent(go.transform, false); m.transform.localPosition = Vector3.zero; if (real) Aliens.Dress(m); var s = go.AddComponent<Mothership>(); s.orbit = a; s.Setup(); return s;
    }
    void Setup()
    {
        Transform F(string n) => HumanBody.Find(transform, n); ring = F("Ring"); iris = F("Iris"); if (!iris) iris = F("Core"); if (ring) ring0 = ring.localRotation; if (iris) iris0 = iris.localRotation; beamP = F("Beam"); for (int i = 0; i < 4; i++) { var b = F("Bay_" + i); if (b) bays.Add(b); } float H = 40; var body = F("Body"); if (body) { var mr = body.GetComponent<MeshRenderer>(); if (mr) { R = Mathf.Max(mr.bounds.extents.x, mr.bounds.extents.z); H = mr.bounds.size.y; } }
        for (int i = 0; i < 4; i++) { var c = new GameObject("hit"); c.transform.SetParent(transform, false); c.transform.localRotation = Quaternion.Euler(0, i * 45, 0); c.AddComponent<BoxCollider>().size = new Vector3(R * 1.86f, H * .34f, R * .77f); }
        var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; Game.SetLayer(gameObject, Game.LCar); hum = Sfx.Loop(gameObject, Sfx.MotherLoop, 1, 1500); hum.dopplerLevel = 0; hum.spatialBlend = .75f; if (Sfx.Throb) { throb = Sfx.Loop(gameObject, Sfx.Throb, .8f, 900); throb.dopplerLevel = 0; } foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        lr = gameObject.AddComponent<LineRenderer>(); lr.sharedMaterial = Fx.PlasmaMat; lr.positionCount = 2; lr.enabled = false; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.numCapVertices = 4; lr.startColor = new Color(.5f, 1, .7f, 1); lr.endColor = new Color(.5f, 1, .7f, 1);
        var gl = new GameObject("aim light"); ground = gl.AddComponent<Light>(); ground.type = LightType.Point; ground.range = 30; ground.color = Aliens.GLOW; ground.shadows = LightShadows.None; ground.intensity = 0; var ul = new GameObject("under light"); ul.transform.SetParent(transform, false); ul.transform.localRotation = Quaternion.Euler(90, 0, 0); ul.transform.localPosition = Vector3.down * 20; under = ul.AddComponent<Light>(); under.type = LightType.Spot; under.range = 700; under.spotAngle = 76; under.innerSpotAngle = 20; under.color = new Color(.45f, 1, .7f); under.shadows = LightShadows.None; under.intensity = 0;
    }
    public Vector3 Bay() { if (bays.Count > 0) return bays[Random.Range(0, bays.Count)].position; float a = Random.value * 6.283f; return transform.position + new Vector3(Mathf.Cos(a) * R * .7f, -24, Mathf.Sin(a) * R * .7f); }
    Vector3 Mouth => beamP ? beamP.position : transform.position + Vector3.down * 22;
    public void Leave() { leaving = true; lr.enabled = false; ground.intensity = 0; if (charge) Destroy(charge); }
    void OnDestroy() { if (ground) Destroy(ground.gameObject); if (Aliens.ship == this) Aliens.ship = null; }
    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; spinA += dt; if (ring) ring.localRotation = Quaternion.AngleAxis(spinA * 3.2f, Vector3.up) * ring0; if (iris) iris.localRotation = Quaternion.AngleAxis(-spinA * 9, Vector3.up) * iris0; var pos = transform.position; if (dying) { Die(dt); return; }
        if (leaving) { leaveT += dt; vel = Vector3.MoveTowards(vel, Vector3.up * 240, dt * (10 + leaveT * 26)); transform.position += vel * dt; hum.volume = Mathf.Clamp01(1 - leaveT / 9); if (throb) throb.volume = hum.volume * .8f; under.intensity = Mathf.MoveTowards(under.intensity, 0, dt * 20000); if (leaveT > 13) Destroy(gameObject); return; }
        altT -= dt; if (altT <= 0) { altT = .6f; float rf = 0; for (int i = 0; i < 9; i++) { float a = i * .785f; var q = i == 8 ? pos : pos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R * 1.05f; rf = Mathf.Max(rf, Roof(q)); } alt = Mathf.Max(300, rf + 95); }
        orbit += dt * .035f; var pp = G.PlayerPos; var want = pp + new Vector3(Mathf.Cos(orbit), 0, Mathf.Sin(orbit)) * 190; want.y = alt; var to = want - pos; float far = new Vector2(to.x, to.z).magnitude; var wv = new Vector3(to.x, 0, to.z); wv = Vector3.ClampMagnitude(wv * .25f, far > 500 ? 95 : 26) + Vector3.up * Mathf.Clamp(to.y * .28f, -130, 34); vel = Vector3.Lerp(vel, wv, 1 - Mathf.Exp(-dt * .9f)); transform.position = pos + vel * dt; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(vel.z * .10f, transform.eulerAngles.y, -vel.x * .10f), dt);
        float near = Mathf.Clamp01((900 - (transform.position.y - pp.y)) / 400f); under.intensity = near * Mathf.Lerp(3000, 22000, G.night) * (.85f + .15f * Mathf.Sin(Time.time * 3)); hum.volume = .10f + .38f * near; if (throb) throb.volume = .34f * near; if (near > .2f && !told) { told = true; G.rig.shake = Mathf.Max(G.rig.shake, .5f); } if (near > .3f) G.rig.shake = Mathf.Max(G.rig.shake, .018f);
        Cannon(dt, pp);
        if (hp < maxHp * .55f && Random.value < dt * 6) { var q = transform.position + Random.insideUnitSphere * R * .6f; q.y = transform.position.y + Random.Range(-8f, 10f); Fx.Smoke(q, Vector3.up * 3, 9, .1f, 4); if (hp < maxHp * .3f) Fx.Fire(q, Vector3.up * 4, 6); }
    }
    void Cannon(float dt, Vector3 pp)
    {
        if (G.busy || Aliens.presence < .8f) { if (gun != 0) { gun = 0; lr.enabled = false; ground.intensity = 0; } return; } gunT -= dt; var m = Mouth;
        if (gun == 0) { if (gunT <= 0 && G.SinceSeen < 4) { gun = 1; gunP = 2.6f; aim = pp; if (charge) Destroy(charge); charge = Sfx.Loop(ground.gameObject, Sfx.BeamTone ? Sfx.BeamTone : Sfx.BeamLoop, 1, 260); } return; }
        gunP -= dt; if (gun == 1) aim = Vector3.MoveTowards(aim, pp, dt * (G.player.InCar ? 24 : 9)); var hit = aim; var dir = (aim - m).normalized; if (Physics.Raycast(m, dir, out var h, 900, Game.GroundMask, QueryTriggerInteraction.Ignore)) hit = h.point; ground.transform.position = hit + Vector3.up * 2.5f; lr.enabled = true; lr.SetPosition(0, m); lr.SetPosition(1, hit);
        if (gun < 3) { float k = gun == 1 ? .4f : 1; lr.widthMultiplier = .12f + .25f * k + .1f * Mathf.Sin(Time.time * 40); ground.intensity = 4 + 9 * k * (.5f + .5f * Mathf.Sin(Time.time * 26)); if (Random.value < dt * 30) Fx.Glow(hit + Random.insideUnitSphere * 4, Vector3.up * 5, .25f, .6f, Aliens.GLOW); if (gunP <= 0) { if (gun == 1) { gun = 2; gunP = 1.05f; if (charge) charge.pitch = 1.6f; } else { gun = 3; gunP = .75f; shots++; if (charge) Destroy(charge); Sfx.At(Sfx.ShotCannon, hit, 1, .6f, 700); Combat.Explode(hit + Vector3.up * .5f, 13, 420, false); Fx.PlasmaHit(hit + Vector3.up * .3f, Vector3.up, 9); for (int i = 0; i < 4; i++) Combat.Explode(hit + Quaternion.Euler(0, i * 90 + Random.Range(0, 60), 0) * Vector3.forward * Random.Range(7f, 15f) + Vector3.up * .4f, 5, 160, false); } } }
        else { lr.widthMultiplier = 7.5f * Mathf.Clamp01(gunP / .75f) * (.85f + .15f * Mathf.Sin(Time.time * 60)); ground.intensity = 90 * Mathf.Clamp01(gunP / .75f); if (gunP <= 0) { gun = 0; gunT = Random.Range(22f, 34f) * Mathf.Lerp(.6f, 1, Hull); lr.enabled = false; ground.intensity = 0; } }
    }
    public void Bullet(float dmg, Vector3 at, bool mine) { if (Random.value < .5f) Fx.Glow(at, Random.insideUnitSphere * 8, .6f, .3f, Aliens.GLOW); Damage(dmg * .6f, mine); }
    public void Blast(float power, bool mine) => Damage(power * 1.4f, mine);
    void Damage(float d, bool mine)
    {
        if (dying || !mine) return; hp -= d; if (Time.time > hitToast) { hitToast = Time.time + 4; G.hud.Toast($"MOTHERSHIP HULL {Mathf.CeilToInt(Hull * 100)} %", Aliens.GLOW); } if (hp > 0) return; dying = true; dieT = 0; lr.enabled = false; ground.intensity = 0; if (charge) Destroy(charge); Sfx.Play(Sfx.AlienArrive, 1, .6f);
    }
    void Die(float dt)
    {
        dieT += dt; boomT -= dt; vel = Vector3.Lerp(vel, Vector3.down * (4 + dieT * 2.2f), dt); transform.position += vel * dt; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(7 * Mathf.Sin(dieT), transform.eulerAngles.y, 5 + dieT), dt * .6f); under.intensity = Mathf.MoveTowards(under.intensity, 0, dt * 12000);
        if (boomT <= 0) { boomT = Mathf.Lerp(.34f, .10f, dieT / 9); var q = transform.position + new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)) * R * .75f + Vector3.up * Random.Range(-14f, 14f); Fx.Explosion(q, Random.Range(9f, 22f)); for (int i = 0; i < 8; i++) Fx.Glow(q, Random.onUnitSphere * Random.Range(10f, 50f), 1.6f, 1, Aliens.GLOW); }
        if (dieT > 9) { for (int i = 0; i < 26; i++) { var q = transform.position + Random.insideUnitSphere * R * .7f; Fx.Explosion(q, Random.Range(16f, 34f)); for (int k = 0; k < 10; k++) Fx.Glow(q, Random.onUnitSphere * Random.Range(20f, 90f), 2.6f, 1.6f, Aliens.GLOW); } Fx.Light(transform.position, new Color(.7f, 1, .85f), 9000, 900, 1.6f); G.rig.shake = 1.4f; Sfx.Play(Sfx.Boom, 1, .5f); Aliens.OnShipDown(); Destroy(gameObject); }
    }
}
