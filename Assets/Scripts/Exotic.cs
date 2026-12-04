using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

// The triggers of the unusual weapons: barrels that spin up, streams of fire and cold, things that charge, the sky, gravity. Player calls
// Trigger() while a key is held and Late() after the arms have been posed; the runner at the bottom does the rest.
public static class Exotic
{
    static Game G => Game.I; static Player P => Game.I.player; public static float charge, spin, scopeW, zoom = 1; static bool want, wantNow; static float acc, fuel, coldT, hold; static GunDef last; static AudioSource loop, loop2; static AudioClip loopClip; static Light glow; static GameObject ball; static Material ballM;
    public static bool Scoped => scopeW > .6f; public static float Walk { get { if (!P) return 1; var d = Combat.Def(P.gun); return d.walk * (d.style == GunStyle.Spin && spin > .2f ? .8f : 1); } } public static string Bar { get; private set; } public static float BarK { get; private set; }
    public static void Reset() { charge = spin = acc = fuel = hold = 0; want = wantNow = false; Tidal.Drop(); Skyhammer.Reset(); Limpet.Clear(); Quiet(); Emp.Clear(); ExoticFx.Clear(); scopeW = 0; }

    // ------------------------------------------------------------------ from the player. True: this weapon looks after its own trigger
    public static bool Trigger(Player p, GunDef d, bool pressed, bool held)
    {
        int i = (int)d.id; if (d.thrown) { Thrown(p, d, pressed, held); return true; } if (d.style == GunStyle.Plain) return false; if (!held && !pressed) return true; p.Ready(1.2f); if (p.Reloading) return true; if (p.clip[i] <= 0) { if (p.ammo[i] > 0) p.Reload(); else if (pressed) Sfx.Play(Sfx.Dry, .7f); return true; } want = true; return true;
    }
    static void Thrown(Player p, GunDef d, bool pressed, bool held)
    {
        if (d.id == Gun.Sticky) { if (held) hold += Time.deltaTime; else { if (hold > 0 && hold < .4f) p.Toss(Gun.Sticky); hold = 0; } if (hold >= .55f && Limpet.Count > 0) { hold = -99; Limpet.Detonate(); } if (hold < -50 && !held) hold = 0; return; } if (pressed) p.Toss(d.id);
    }
    // after the arms are posed: what really leaves the muzzle
    public static void Late(Player p, float dt)
    {
        var d = Combat.Def(p.gun); if (d != last) { if (last != null) Quiet(); last = d; charge = spin = 0; Tidal.Drop(); Skyhammer.Reset(); } bool ready = !p.InCar && !p.IsDown && p.armed.AimW > .74f && !p.Reloading; wantNow = want; want = false; Bar = null; BarK = 0; if (d.thrown) { if (d.id == Gun.Sticky && Limpet.Count > 0) Bar = "G  DETONATE"; return; } var m = p.armed.MuzzlePos; var eye = p.transform.position + Vector3.up * 1.45f; if (!p.InCar && Physics.Linecast(eye, m, out _, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) m = eye; var dir = (p.AimPoint - m).normalized; int i = (int)d.id;
        switch (d.style)
        {
            case GunStyle.Spin:
                {
                    bool on = wantNow && p.clip[i] > 0 && !p.InCar && !p.IsDown && !p.Reloading; spin = Mathf.MoveTowards(spin, on ? 1 : 0, dt / (on ? d.charge : 1.5f)); p.armed.spinV = spin * spin * 2600; Loop(spin > .02f ? XSfx.Spinner : null, .55f * spin, .4f + spin * .85f); if (spin > 0 && spin < 1) { Bar = "SPIN"; BarK = spin; }
                    if (on && spin >= 1 && ready) { acc = Mathf.Min(acc + dt * d.rpm / 60, 5); int n = 0; while (acc >= 1 && p.clip[i] > 0 && n < 5) { acc -= 1; n++; p.clip[i]--; float sp = (p.Aiming ? d.aimSpread : d.spread) + p.Speed * .14f; Combat.Fire(d, m, dir, sp, 1, p, null, true); } if (n > 0) { p.armed.Kick(d.kick * n); G.rig.Kick(d.kick * .5f * n); p.Bang(); Loop2(XSfx.GunLoop, .9f, 1); if (Random.value < .8f) Shells(p, n); } } else { acc = 0; Loop2(null, 0, 1); } if (!on && loop2 && loop2.isPlaying && spin < 1) Loop2(null, 0, 1); break;
                }
            case GunStyle.Stream:
                {
                    bool on = wantNow && ready && p.clip[i] > 0; bool ice = d.id == Gun.Freeze; Loop(on ? ice ? XSfx.ColdLoop : XSfx.FlameLoop : null, on ? .8f : 0, 1); if (!on) { if (d.id == Gun.Flamer && p.armed.ModelT && !p.InCar && Random.value < dt * 22) ExoticFx.Pilot(m); break; }
                    fuel += dt * d.rate; while (fuel >= 1 && p.clip[i] > 0) { fuel -= 1; p.clip[i]--; } p.armed.Kick(d.kick); p.Bang(); Stream.Run(d, m, Combat.Spread(dir, d.aimSpread), dt, true, p); break;
                }
            case GunStyle.Charge:
                {
                    bool on = wantNow && ready && p.clip[i] > 0 && p.Cooled; charge = Mathf.MoveTowards(charge, on ? 1 : 0, dt / (on ? d.charge : .35f)); Loop(charge > .02f ? XSfx.ChargeLoop : null, .7f * charge, .55f + charge * 1.1f); Muzzle(m, dir, d.glow, charge); if (charge > 0) { Bar = "CHARGE"; BarK = charge; }
                    if (charge >= 1) { charge = 0; p.clip[i]--; p.Cool(60f / d.rpm); p.armed.Kick(d.kick); G.rig.Kick(d.kick * .7f); p.Bang(); if (d.id == Gun.Rail) Lance(m, dir, true, p, null); else Blackout(m, dir, true); if (p.ammo[i] > 0 && p.clip[i] <= 0) p.Reload(); } break;
                }
            case GunStyle.Paint: { bool on = wantNow && ready && p.clip[i] > 0; Skyhammer.Paint(p, d, m, on, dt); if (Skyhammer.Progress > 0) { Bar = Skyhammer.Blocked ? "NO CLEAR SKY" : "HOLD STEADY"; BarK = Skyhammer.Progress; } break; }
            case GunStyle.Grab: { bool on = wantNow && ready && p.clip[i] > 0; Tidal.Run(p, d, m, dir, on, dt); if (Tidal.Holding) { fuel += dt * d.rate; while (fuel >= 1 && p.clip[i] > 0) { fuel -= 1; p.clip[i]--; } Loop(XSfx.TideLoop, .65f, 1 + .1f * Mathf.Sin(Time.time * 5)); } else Loop(on ? XSfx.TideLoop : null, .3f, .8f); break; }
        }
        if (glow && d.style != GunStyle.Charge) Muzzle(m, dir, d.glow, 0);
    }
    static float shellT; static void Shells(Player p, int n) { shellT -= Time.deltaTime; if (shellT > 0) return; shellT = .04f; var t = p.armed.ModelT; if (t) Fx.Shell(t.position + t.right * -.06f + t.forward * .1f, t.right * -1.5f - Vector3.up * .3f); }
    // sounds that go on
    static void Loop(AudioClip c, float vol, float pitch) => Play(ref loop, "loop", c, vol, pitch); static void Loop2(AudioClip c, float vol, float pitch) => Play(ref loop2, "loop2", c, vol, pitch);
    static void Play(ref AudioSource s, string n, AudioClip c, float vol, float pitch)
    {
        if (!c) { if (s && s.isPlaying) { s.volume = Mathf.MoveTowards(s.volume, 0, Time.deltaTime * 6); if (s.volume <= .01f) s.Stop(); } return; } if (!s) { var g = new GameObject("weapon " + n); s = Sfx.Loop(g, c, 0, 160); s.minDistance = 3; s.dopplerLevel = 0; } if (s.clip != c) { s.clip = c; s.Play(); } if (!s.isPlaying) s.Play(); s.transform.position = P.transform.position + Vector3.up * 1.3f; s.volume = Mathf.MoveTowards(s.volume, vol, Time.deltaTime * 9); s.pitch = pitch;
    }
    static void Quiet() { if (loop) { loop.Stop(); loop.volume = 0; } if (loop2) { loop2.Stop(); loop2.volume = 0; } if (glow) glow.enabled = false; if (ball) ball.SetActive(false); }
    // energy gathering at the muzzle
    static void Muzzle(Vector3 m, Vector3 dir, Color c, float k)
    {
        if (k <= .01f) { if (glow) glow.enabled = false; if (ball) ball.SetActive(false); return; } if (!glow) { glow = new GameObject("charge light").AddComponent<Light>(); glow.type = LightType.Point; glow.shadows = LightShadows.None; } if (!ball) { ballM = ExoticFx.Make(2, c, 6, 1, 1); ball = ExoticFx.Ball(null, ballM, .1f); } glow.enabled = true; glow.color = c; glow.range = 5 + 4 * k; glow.intensity = 5 * k * k; glow.transform.position = m; ball.SetActive(true); ballM.SetColor("_Color", c * (1.2f + 2 * k)); ball.transform.position = m + dir * .05f; ball.transform.localScale = Vector3.one * (.05f + .16f * k + .02f * Mathf.Sin(Time.time * 40)); if (Random.value < k * Time.deltaTime * 60) { var o = Random.onUnitSphere; ExoticFx.Ember(m + o * .45f, -o * 1.6f, .03f, .25f, c); } if (Random.value < k * .25f) ExoticFx.Arc(m, .25f, c);
    }

    // ------------------------------------------------------------------ the shots themselves (also called for other players)
    public static readonly Color RAIL = new Color(.35f, .75f, 1f), ASH = new Color(1f, .45f, .95f);
    public static void Lance(Vector3 m, Vector3 dir, bool mine, object shooter, Car own)
    {
        Vector3 end = mine ? Combat.Through(m, dir, 500, 420, 99, true, shooter, own, true, Burnt) : m + dir * 500; LanceFx(m, end, dir); if (mine) { Online.Beamed(Gun.Rail, m, end); G.ShotHeard(m); G.Strange(m, 60, 6, "UNKNOWN WEAPON FIRED"); Ped.Loud(m, 90); }
    }
    static void Burnt(Vector3 p, Vector3 n, bool metal) { Fx.Mark(p, n, metal ? .35f : .6f); for (int i = 0; i < 6; i++) ExoticFx.Ember(p + n * .05f, n * Random.Range(1f, 5f) + Random.insideUnitSphere * 2, .05f, Random.Range(.3f, .8f), RAIL); Fx.Light(p + n * .4f, RAIL, 5, 6, .25f); }
    public static void LanceFx(Vector3 m, Vector3 end, Vector3 dir)
    {
        ExoticFx.Beam(m, end, RAIL * 2.2f, .30f, .42f, 0, 1.3f); ExoticFx.Beam(m, end, new Color(.75f, .9f, 1) * 1.6f, .10f, .55f, .10f); ExoticFx.Beam(m, m + dir * Mathf.Min(60, Vector3.Distance(m, end)), RAIL * 1.4f, .07f, .35f, .35f); ExoticFx.Shell(m, RAIL * 1.1f, .03f, .36f, .14f, false, 1); Fx.Light(m, RAIL, 26, 22, .22f); Fx.Light(m + dir * 14, RAIL, 12, 16, .22f); float len = Vector3.Distance(m, end); for (int i = 0; i < 26; i++) { var q = m + dir * Random.Range(0, Mathf.Min(len, 70)); ExoticFx.Ember(q + Random.insideUnitSphere * .15f, Random.insideUnitSphere * 1.6f + dir * 2, Random.Range(.03f, .07f), Random.Range(.4f, 1.0f), RAIL); }
        Sfx.At(Sfx.ShotCannon, m, .85f, 1.35f, 650); Sfx.At(XSfx.Zap, m, .9f, 1.1f, 420); if (G.rig && (G.cam.transform.position - m).sqrMagnitude < 400) G.rig.shake = Mathf.Max(G.rig.shake, .35f);
    }
    public static void Blackout(Vector3 m, Vector3 dir, bool mine)
    {
        var end = Combat.AimRay(m, dir, 120, null, out _); BlackoutFx(m, end); Emp.Burst(end, 26, mine); if (mine) { Online.Beamed(Gun.Emp, m, end); G.Strange(m, 30, 8, "POWER CUT"); Ped.Loud(m, 50); }
    }
    public static void BlackoutFx(Vector3 m, Vector3 end) { var c = new Color(.5f, .65f, 1f); ExoticFx.Beam(m, end, c * 1.8f, .22f, .30f, .28f); ExoticFx.Beam(m, end, Color.white, .07f, .22f, .5f); Fx.Light(m, c, 9, 10, .18f); Sfx.At(XSfx.Zap, m, .9f, 1.3f, 300); }
    public static void Vapor(Vector3 m, Vector3 dir, GunDef g, object shooter, Car own, bool mine)
    {
        var end = Combat.AimRay(m, dir, g.range, own, out var target); VaporFx(m, end); if (!mine) return; Online.Beamed(Gun.Vapor, m, end); G.Strange(m, 40, 6, "UNKNOWN WEAPON FIRED"); Ped.Loud(m, 45);
        if (target) { if (target.Essential) target.Shot(60, end, dir, target.body.Bone("chest"), true, false); else AshAway.Vanish(target, dir, true, ASH); return; }
        if (!Physics.Raycast(m, dir, out var h, g.range, Combat.HitMask, QueryTriggerInteraction.Collide)) { Strike(end, dir, g); return; } Strike(end, dir, g);
    }
    static readonly Collider[] near = new Collider[24];
    static void Strike(Vector3 end, Vector3 dir, GunDef g)
    {
        Car car = null; IShootable sh = null; int n = Physics.OverlapSphereNonAlloc(end, .35f, near, 1 << Game.LCar | 1 << Game.LRag | 1 << Game.LPed, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var c = near[i]; var far = c.GetComponent<NetBody>(); if (far) { far.Bullet(end - dir * 2, dir, 4, 95, true, out _); continue; } var rag = c.GetComponentInParent<Ragdoll>(); if (rag) { var rp = rag.GetComponent<Ped>(); if (rp && !rp.Essential) { AshAway.Vanish(rp, dir, true, ASH); continue; } } var b = c.GetComponentInParent<Car>(); if (b) car = b; else { var s = c.GetComponentInParent<IShootable>(); if (s != null) sh = s; }
        }
        if (car && !car.dead) { if (car.net) Online.Through(car, end - dir * 2, dir, 80); car.Bullet(60, end, true); if (car && !car.dead) { car.Damage(car.tracked ? 45 : 95, true); if (!car.tracked && car.dmg) car.dmg.Blast(end, 130); } Melt(end, -dir); G.hud.HitMark(car && car.dead, true); } else if (sh != null) { sh.Bullet(140, end, true); Melt(end, -dir); } else if (Physics.Raycast(end - dir * .4f, dir, out var h, 1, Game.GroundMask, QueryTriggerInteraction.Ignore)) { Melt(h.point, h.normal); Fx.Mark(h.point, h.normal, .5f); }
    }
    static void Melt(Vector3 p, Vector3 n) { for (int i = 0; i < 14; i++) ExoticFx.Ember(p, n * Random.Range(.5f, 3.5f) + Random.insideUnitSphere * 2.4f, Random.Range(.03f, .08f), Random.Range(.4f, 1.1f), Random.value < .5f ? ASH : new Color(1, .6f, .25f)); Fx.Light(p + n * .3f, ASH, 6, 7, .3f); Fx.Smoke(p, n * .6f + Vector3.up * .5f, .4f, .3f, 1.2f); Sfx.At(Sfx.PlasmaHit, p, .7f, .7f, 110); }
    public static void VaporFx(Vector3 m, Vector3 end) { ExoticFx.Beam(m, end, ASH * 2f, .20f, .26f, 0, 1.1f); ExoticFx.Beam(m, end, new Color(1, .75f, .4f) * 1.5f, .09f, .34f, .06f); Fx.Light(m, ASH, 7, 8, .14f); Fx.Light(end, ASH, 6, 8, .2f); Sfx.At(Sfx.ShotPlasma, m, .85f, .62f, 320); Sfx.At(XSfx.BeamShot, m, .6f, .9f, 200); }

    // ------------------------------------------------------------------ the scope
    public static void Scope(Player p, float dt) { bool on = p.Aiming && Combat.Def(p.gun).scope && p.armed.AimW > .85f && !p.Reloading && !p.IsDown && !p.InCar && p.armed.boltT < .25f; scopeW = Mathf.MoveTowards(scopeW, on ? 1 : 0, dt * (on ? 6 : 9)); if (on) { var m = Mouse.current; if (m != null && G.MouseFree) { float w = m.scroll.ReadValue().y; if (w > .1f) zoom = Mathf.Min(1, zoom + .25f); else if (w < -.1f) zoom = Mathf.Max(0, zoom - .25f); } } bool hide = scopeW > .6f; if (hide != hid) { hid = hide; p.body.SetVisible(!hide); } ShowGun(p, !hide); ArmorLook.Veil(hide); }
    // the gun stays in the hands (the arms need it), it is only not drawn
    static readonly List<Renderer> veiled = new List<Renderer>(); static void ShowGun(Player p, bool on) { if (!on) { var t = p.armed.ModelT; if (!t || veiled.Count > 0) return; foreach (var r in t.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; veiled.Add(r); } } else if (veiled.Count > 0) { foreach (var r in veiled) if (r) r.enabled = true; veiled.Clear(); } }
    static bool hid; public static float ScopeFov => Mathf.Lerp(17, 6.5f, zoom);

    public static void Tick(float dt)
    {
        ExoticFx.Tick(dt); Emp.Tick(dt); if (!G || !G.player) return; Armor.Tick(dt); if (!G.started || G.busy) { if (scopeW > 0) { scopeW = 0; if (hid) { hid = false; P.body.SetVisible(true); ShowGun(P, true); ArmorLook.Veil(false); } } want = false; if (loop && loop.isPlaying) Loop(null, 0, 1); if (loop2 && loop2.isPlaying) Loop2(null, 0, 1); Tidal.Drop(); return; } Scope(P, dt); Skyhammer.Tick(dt); Tidal.Draw();
    }
    public static void Step() { if (G && G.started && G.player) Tidal.Step(); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot() { var g = new GameObject("Exotic"); Object.DontDestroyOnLoad(g); g.AddComponent<ExoticRunner>(); }
}
[DefaultExecutionOrder(90)] public class ExoticRunner : MonoBehaviour { void Update() { if (Game.I) Exotic.Tick(Time.deltaTime); } void FixedUpdate() { if (Game.I) Exotic.Step(); } }

public partial class Game
{
    float strangeT;
    // a weapon nobody has seen before: people run, and whoever sees it calls it in
    public void Strange(Vector3 at, float r, float h, string why) { PanicAround(at, r, true); if (strangeT > Time.time) return; strangeT = Time.time + .8f; if (Emp.Silent && wanted < 4) h *= .25f; if (wanted > 0) AddHeat(h * .2f); else if (Witness(at, r + 15)) AddHeat(h, why); }
}

// Fire and cold: a stream that bends a little, spreads, and does something to everything it touches.
public static class Stream
{
    static readonly RaycastHit[] hits = new RaycastHit[24]; static float tick; static readonly HashSet<object> seen = new HashSet<object>(); static Game G => Game.I;
    public static void Run(GunDef d, Vector3 m, Vector3 dir, float dt, bool mine, object shooter)
    {
        bool ice = d.id == Gun.Freeze; float n = dt * (ice ? 105 : 120); while (n > 0) { if (Random.value < n) { if (ice) ExoticFx.Cold(m + dir * Random.Range(0, .3f), dir * Random.Range(16f, 24f), 1.1f, .5f); else ExoticFx.Flame(m + dir * Random.Range(0, .25f), dir * Random.Range(15.5f, 19.5f) + Vector3.up * .6f); } n -= 1; }
        if (ice) { float L = Physics.Raycast(m, dir, out var q, d.range, Combat.HitMask, QueryTriggerInteraction.Ignore) ? q.distance : d.range; if (Random.value < dt * 30) ExoticFx.Beam(m, m + dir * L, new Color(.30f, .62f, 1f) * .55f, .13f, .07f); if (Random.value < dt * 14) Fx.Light(m + dir * Mathf.Min(3, L * .5f), new Color(.6f, .9f, 1), 4, 8, .1f); } else if (Random.value < dt * 26) { Fx.Light(m + dir * Random.Range(2f, 6f), new Color(1, .58f, .22f), 16, 13, .11f); }
        if (mine) { Online.Streamed(d.id, m, dir); G.Strange(m, ice ? 22 : 34, ice ? 4 : 7, ice ? "UNKNOWN WEAPON" : "FLAME THROWER"); } tick -= dt; if (tick > 0) return; tick = .07f; float k = .07f / dt; _ = k; seen.Clear(); var p = m; var v = dir * 18; float left = d.range; int people = 0;
        for (int s = 0; s < 6 && left > 0; s++)
        {
            var step = v * .12f; float len = Mathf.Min(step.magnitude, left); var sd = step.normalized; float r = .18f + s * .12f; int c = Physics.SphereCastNonAlloc(p, r, sd, hits, len, Combat.HitMask, QueryTriggerInteraction.Collide); bool stop = false; System.Array.Sort(hits, 0, c, cmp);
            for (int i = 0; i < c && !stop; i++)
            {
                var h = hits[i]; var go = h.collider.gameObject; int layer = go.layer; float fall = 1 - s * .10f; if (layer == Game.LPlayer) { if (mine || G.player.InCar || !seen.Add(G.player)) continue; G.HurtBullet(ice ? 2 : 4, m); continue; }
                if (layer == Game.LPed || layer == Game.LRag)
                {
                    var far = go.GetComponent<NetBody>(); if (far) { if (mine && seen.Add(far) && Online.CanHurt(far.id)) { Online.AddHit(far.id, ice ? 2.5f : 4, far.Chest, sd, 0); G.hud.HitMark(false); } continue; } var ped = go.GetComponentInParent<Ped>(); if (!ped || ReferenceEquals(ped, shooter) || !seen.Add(ped)) continue; if (people++ > 3) continue; if (ice) { Frozen.On(ped, .115f * fall, mine); if (mine && !ped.Dead) G.hud.HitMark(false); } else Ablaze.On(ped, .34f * fall, mine); continue;
                }
                if (layer == Game.LCar) { var car = h.collider.GetComponentInParent<Car>(); object key = car ? car : (object)h.collider.GetComponentInParent<IShootable>(); if (key != null && seen.Add(key)) { if (car) { if (!car.dead) { if (ice) Iced.On(car, .085f, mine); else { car.Damage(car.tracked ? 1 : 9, mine); if (Random.value < .5f) ExoticFx.Lick(h.point == Vector3.zero ? car.EnginePos : h.point, Vector3.up * .8f, .7f); if (car.ai && car.ai.mode == CarAI.Mode.Traffic) car.ai.Flee(); } if (mine) G.hud.HitMark(false, true); } } else ((IShootable)key).Bullet(ice ? 6 : 9, h.point, mine); } if (s > 0 || h.distance > .05f) stop = true; continue; }
                if (h.collider.isTrigger) continue; if (h.distance <= 0 && h.point == Vector3.zero) continue; stop = true; if (ice) { ExoticFx.Douse(h.point, 1.3f); if (Random.value < .3f) ExoticFx.Cold(h.point + h.normal * .2f, h.normal * 1.2f + Random.insideUnitSphere, 1, .3f); } else if (h.normal.y > .45f || Random.value < .3f) ExoticFx.Burn(h.point, h.normal, Random.Range(.6f, .95f), h.normal.y > .45f ? 7.5f : 2.5f, mine); if (layer == Game.LProp) Props.Shot(h.collider, h.point, sd, 4);
            }
            if (stop) break; p += sd * len; left -= len; v += Vector3.down * (ice ? .5f : 2.6f) * .12f;
        }
        // what falls short drips down
        if (!ice && Random.value < .35f && Physics.Raycast(p, Vector3.down, out var g, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) ExoticFx.Burn(g.point, g.normal, .6f, 5, mine);
    }
    static readonly System.Collections.Generic.IComparer<RaycastHit> cmp = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));
}

// 40 mm grenades of the Thumper: in an arc, go off when they hit something. Too close they bounce once.
public class Shell40 : MonoBehaviour
{
    Vector3 v; float t, puff; bool mine, fused; object who; Car own; float fuse;
    public static void Launch(Vector3 p, Vector3 dir, bool byPlayer, object shooter, Car own, string model = "prop_shell", float scale = 2.4f, float speed = 58) { var go = new GameObject("shell 40"); go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(dir)); var mdl = Combat.Model(model, go.transform); if (mdl) mdl.transform.localScale = Vector3.one * scale; var s = go.AddComponent<Shell40>(); s.v = dir * speed + Vector3.up * 1.4f; s.mine = byPlayer; s.who = shooter; s.own = own; if (byPlayer) Online.Threw(4, p, s.v); }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; v += Vector3.down * 11 * dt; puff -= dt; if (puff <= 0) { puff = .03f; Fx.Smoke(transform.position, Vector3.zero, .16f, .8f, .7f); } if (fused) { fuse -= dt; if (fuse <= 0) { Go(transform.position); return; } } var step = v * dt; float len = step.magnitude; if (len < 1e-4f) return;
        if (Physics.SphereCast(transform.position, .06f, step / len, out var h, len + .03f, Combat.HitMask, QueryTriggerInteraction.Collide))
        {
            var car = h.collider.GetComponentInParent<Car>(); bool self = mine && h.collider.gameObject.layer == Game.LPlayer || own && car == own || h.collider.isTrigger && h.collider.gameObject.layer != Game.LPed || who is Component w && w && h.collider.transform.IsChildOf(w.transform); if (!self) { if (t < .11f && h.collider.gameObject.layer != Game.LPed) { if (!fused) { fused = true; fuse = .9f; } v = Vector3.Reflect(v, h.normal) * .32f; transform.position = h.point + h.normal * .08f; Sfx.At(Sfx.Clang, h.point, .5f, 1.4f, 30); return; } if (!fused || h.collider.gameObject.layer == Game.LPed) { Go(h.point + h.normal * .15f); return; } v = Vector3.Reflect(v, h.normal) * .4f; transform.position = h.point + h.normal * .08f; return; }
        }
        transform.position += step; transform.rotation = Quaternion.LookRotation(v); if (t > 7 || transform.position.y < -5) Go(transform.position);
    }
    void Go(Vector3 p) { Combat.Explode(p, 5.6f, 260, mine); Destroy(gameObject); }
}

// Limpets: stick to whatever they touch, blink, and go off together.
public class Limpet : MonoBehaviour
{
    public static readonly List<Limpet> all = new List<Limpet>(); public static int Count { get { all.RemoveAll(x => !x); return all.Count; } } static Game G => Game.I; Rigidbody rb; GameObject led; bool mine, stuck; float t, beep; Light li; Transform host; Vector3 lp; Quaternion lr; bool hadHost; static readonly Collider[] near = new Collider[16];
    public static void Throw(Vector3 p, Vector3 v, bool byPlayer)
    {
        var go = new GameObject("limpet") { layer = Game.LFx }; go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(v)); Combat.Model("wpn_sticky", go.transform); var x = go.AddComponent<Limpet>(); x.mine = byPlayer; foreach (var q in go.GetComponentsInChildren<Transform>()) if (q.name == "Led") x.led = q.gameObject; x.rb = go.AddComponent<Rigidbody>(); x.rb.mass = .6f; x.rb.linearVelocity = v; x.rb.angularVelocity = Random.insideUnitSphere * 8; x.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; x.li = go.AddComponent<Light>(); x.li.type = LightType.Point; x.li.range = 1.6f; x.li.color = new Color(1, .1f, .05f); x.li.intensity = 0; x.li.shadows = LightShadows.None; all.Add(x); if (byPlayer) Online.Threw(5, p, v); if (Count > 10) { var o = all[0]; o.Boom(); }
    }
    void Update()
    {
        t += Time.deltaTime; beep -= Time.deltaTime; bool blink = Mathf.Repeat(t, .8f) < .14f; li.intensity = blink ? 3.5f : 0; if (led && led.activeSelf != blink) led.SetActive(blink); if (beep <= 0 && stuck) { beep = .8f; Sfx.At(Sfx.Click, transform.position, .25f, 2.2f, 14); } if (t > 180) { Destroy(gameObject); return; }
        if (stuck) { if (hadHost) { if (!host || !host.gameObject.activeInHierarchy) { stuck = hadHost = false; transform.SetParent(null, true); rb.isKinematic = false; } else transform.SetPositionAndRotation(host.TransformPoint(lp), host.rotation * lr); } return; }
        // flies: sticks to the first thing it meets, also to people
        var v = rb.linearVelocity; float len = v.magnitude * Time.deltaTime + .08f; if (v.sqrMagnitude < .04f && t > .5f) { if (Physics.Raycast(transform.position + Vector3.up * .05f, Vector3.down, out var g, .3f, Game.GroundMask, QueryTriggerInteraction.Ignore)) Stick(g.point, g.normal, null); return; }
        var dir = v.normalized; if (!Physics.SphereCast(transform.position - dir * .05f, .06f, dir, out var h, len + .05f, Combat.HitMask, QueryTriggerInteraction.Collide)) return; int layer = h.collider.gameObject.layer; if (layer == Game.LPlayer && mine && t < .6f) return; if (layer == Game.LPed) { var ped = h.collider.GetComponent<Ped>(); if (!ped || ped.Dead || !ped.body.HitTest(transform.position - dir * .5f, dir, len + 1.4f, out var bone, out var pt, out _)) return; Stick(pt, -dir, bone); ped.Panic(transform.position, true); return; } if (h.collider.isTrigger) return; Stick(h.point, h.normal, h.collider.attachedRigidbody || layer == Game.LCar || layer == Game.LRag ? h.collider.transform : null);
    }
    void Stick(Vector3 p, Vector3 n, Transform to) { stuck = true; rb.isKinematic = true; transform.SetPositionAndRotation(p + n * .072f, Quaternion.LookRotation(-n, Mathf.Abs(n.y) > .9f ? Vector3.forward : Vector3.up)); host = to; hadHost = to; if (to) { lp = to.InverseTransformPoint(transform.position); lr = Quaternion.Inverse(to.rotation) * transform.rotation; } Sfx.At(Sfx.Clang, p, .5f, 1.6f, 25); }
    void Boom() { all.Remove(this); Combat.Explode(transform.position - transform.forward * .1f, 6.4f, 310, mine); Destroy(gameObject); }
    public static void Detonate() { var pl = G.player; if (pl && pl.gun == Gun.Sticky && pl.ammo[(int)Gun.Sticky] <= 0) pl.Select(pl.has[1] ? Gun.Pistol : Gun.Fists); var l = new List<Limpet>(all); all.Clear(); int i = 0; foreach (var x in l) if (x) G.StartCoroutine(x.After(i++ * .09f)); if (i > 0) Sfx.Play(Sfx.Click, .7f, 1.5f); }
    System.Collections.IEnumerator After(float s) { if (s > 0) yield return new WaitForSeconds(s); if (this) Boom(); }
    public static void Clear() { foreach (var x in all) if (x) Destroy(x.gameObject); all.Clear(); } void OnDestroy() { all.Remove(this); }
}

// The Little Hole: thrown, opens in the air, swallows what is near for three seconds and bursts.
public class Hole : MonoBehaviour
{
    const float R = 13; static Game G => Game.I; Rigidbody rb; bool mine, open; float t, next, ringA; GameObject ball, disc, disc2; Light li; AudioSource snd; static readonly Collider[] near = new Collider[96]; readonly HashSet<object> seen = new HashSet<object>(); public static int Swallowed; public bool ghost;
    public static Hole Throw(Vector3 p, Vector3 v, bool byPlayer, bool ghost = false)
    {
        var go = new GameObject("little hole") { layer = Game.LFx }; go.transform.position = p; Combat.Model("wpn_singularity", go.transform); var x = go.AddComponent<Hole>(); x.mine = byPlayer; x.ghost = ghost; x.rb = go.AddComponent<Rigidbody>(); x.rb.mass = .5f; x.rb.linearVelocity = v; x.rb.collisionDetectionMode = CollisionDetectionMode.Continuous; var c = go.AddComponent<SphereCollider>(); c.radius = .07f; x.li = go.AddComponent<Light>(); x.li.type = LightType.Point; x.li.range = 4; x.li.color = new Color(.7f, .45f, 1); x.li.intensity = 2; x.li.shadows = LightShadows.None; go.layer = Game.LRag; if (byPlayer) Online.Threw(6, p, v); return x;
    }
    void OnCollisionEnter(Collision c) { if (!open && t > .25f) Open(); }
    void Open()
    {
        open = true; t = 0; rb.isKinematic = true; foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.enabled = false; foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false; var p = transform.position; if (Physics.Raycast(p + Vector3.up * .3f, Vector3.down, out var h, 3, Game.GroundMask, QueryTriggerInteraction.Ignore)) p.y = Mathf.Max(p.y, h.point.y + 1.9f); transform.position = p; transform.rotation = Quaternion.identity;
        var bm = ExoticFx.Make(5, new Color(.55f, .3f, 1f) * 1.6f); bm.SetFloat("_Src", 1); bm.SetFloat("_Dst", 0); bm.renderQueue = 3040; ball = ExoticFx.Ball(transform, bm, .1f); disc = ExoticFx.Card(transform, ExoticFx.Make(1, new Color(.75f, .45f, 1f) * 1.5f, 5), 1); disc.transform.localRotation = Quaternion.Euler(72, 0, 12); disc2 = ExoticFx.Card(transform, ExoticFx.Make(1, new Color(1f, .6f, .35f) * .9f, -3), 1); disc2.transform.localRotation = Quaternion.Euler(58, 0, -30); li.range = 22; li.intensity = 8; snd = Sfx.Loop(gameObject, XSfx.TideLoop, 1, 140); snd.pitch = .5f; Sfx.At(Sfx.UfoPulse ? Sfx.UfoPulse : Sfx.Boom, p, 1, .6f, 250); ExoticFx.Shell(p, new Color(.7f, .45f, 1) * 1.3f, R, .4f, .5f, false); if (mine) { G.Strange(p, 70, 30, "SOMETHING IS TEARING THE STREET APART"); Ped.Loud(p, 90); }
    }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; if (!open) { li.intensity = 2 + Mathf.Sin(t * 30); if (t > 1.15f) Open(); if (transform.position.y < -10) Destroy(gameObject); return; } float k = Mathf.Clamp01(t * 2.2f) * Mathf.Clamp01((3.35f - t) * 5), s = .62f * k * (1 + .05f * Mathf.Sin(t * 47)); ball.transform.localScale = Vector3.one * Mathf.Max(.01f, s * 2); var cam = G.cam.transform; disc.transform.localScale = Vector3.one * s * 8.2f; disc2.transform.localScale = Vector3.one * s * 6; disc.transform.Rotate(0, 0, 160 * dt, Space.Self); li.intensity = (7 + 4 * Mathf.PerlinNoise(t * 9, 0)) * k; if (snd) snd.pitch = .5f + t * .18f; float sh = Mathf.Clamp01(1 - Vector3.Distance(transform.position, cam.position) / 45); G.rig.shake = Mathf.Max(G.rig.shake, .22f * sh * k);
        for (int i = 0; i < 4; i++) { var o = Random.onUnitSphere; float r = Random.Range(2.5f, R * .8f); var q = transform.position + o * r; ExoticFx.Ember(q, (-o * 1.1f + Vector3.Cross(Vector3.up, o) * .9f) * r * 1.5f, Random.Range(.02f, .06f), .62f, Random.value < .6f ? new Color(.75f, .5f, 1f) : new Color(1, .75f, .5f)); } if (Random.value < dt * 20) { var o = Random.insideUnitCircle.normalized; var q = transform.position + new Vector3(o.x, 0, o.y) * Random.Range(3f, 9f); if (Physics.Raycast(q + Vector3.up * 2, Vector3.down, out var h, 7, Game.GroundMask, QueryTriggerInteraction.Ignore)) Fx.Dust(h.point + Vector3.up * .1f, (transform.position - h.point) * .9f, .8f, .3f); }
        next -= dt; if (next <= 0) { next = .5f; if (!ghost) Props.Blast(transform.position, 6.5f); } var pl = G.player; if (!ghost && !pl.InCar && !pl.IsDown && !G.busy && pl.cc.enabled) { var d = transform.position - (pl.transform.position + Vector3.up); float m = d.magnitude; if (m < R - 2) { pl.cc.Move(d / Mathf.Max(m, .1f) * (dt * 6.2f * (1 - m / (R - 2)))); if (m < 1.5f) G.HurtBullet(70 * dt, transform.position); } }
        if (t > 3.3f) Burst();
    }
    void FixedUpdate()
    {
        if (!open) return; var p = transform.position; int n = Physics.OverlapSphereNonAlloc(p, R, near, 1 << Game.LCar | 1 << Game.LPed | 1 << Game.LRag, QueryTriggerInteraction.Collide); seen.Clear();
        for (int i = 0; i < n; i++)
        {
            var c = near[i]; if (!c) continue; var ped = c.GetComponent<Ped>(); if (ped) { if (!seen.Add(ped) || ped.Dead || ped.st == Ped.State.Ride || ped.st == Ped.State.Knocked) continue; var f = Frozen.Of(ped); if (f && f.Solid) { f.Shatter(p - ped.Center, mine); continue; } float dp = (ped.Center - p).magnitude; if (dp < R - 1.5f) ped.Knock((p - ped.Center).normalized * 4 + Vector3.up * 2, Random.insideUnitSphere * 3); continue; }
            var car = c.GetComponentInParent<Car>(); if (car) { if (!seen.Add(car) || !car.rb || car.rb.isKinematic || car.Remote) continue; Pull(car.rb, car.transform.position + Vector3.up * .6f, car.tracked ? 5 : 30, 2.4f); if ((car.transform.position - p).sqrMagnitude < 7 && !car.dead) car.Damage(3.2f, mine); continue; }
            var rb = c.attachedRigidbody; if (!rb || rb.isKinematic || !seen.Add(rb)) continue; float d = Pull(rb, rb.worldCenterOfMass, 46, 3); if (d > 1.1f) continue; var rag = rb.GetComponentInParent<Ragdoll>(); if (rag) { var who = rag.GetComponent<Ped>(); if (who && seen.Add(who)) Swallow(who); } else if (rb.mass < 60 && !rb.GetComponent<Hole>() && !rb.GetComponent<Limpet>()) Destroy(rb.gameObject);
        }
    }
    float Pull(Rigidbody rb, Vector3 at, float a, float swirl) { var d = transform.position - at; float m = d.magnitude, k = Mathf.Clamp01(1 - m / R); var dir = d / Mathf.Max(m, .05f); rb.AddForce(dir * (a * (.25f + .75f * k)) + Vector3.Cross(Vector3.up, dir) * (swirl * (1 + 3 * k)) + Vector3.up * 7, ForceMode.Acceleration); rb.linearVelocity *= 1 - Time.fixedDeltaTime * (m < 2.5f ? 4f : .6f); rb.angularVelocity += Random.insideUnitSphere * .4f * k; return m; }
    void Swallow(Ped q) { if (q.Essential || q.GetComponent<AshAway>()) return; Swallowed++; if (!q.Dead) q.Sear(9999, mine, Vector3.zero); if (!q.Dead) return; foreach (var r in q.GetComponentsInChildren<Renderer>()) r.enabled = false; foreach (var r in q.GetComponentsInChildren<Rigidbody>()) if (r.gameObject != q.gameObject) { r.isKinematic = true; r.detectCollisions = false; } foreach (var d in q.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>()) d.gameObject.SetActive(false); Destroy(q.gameObject, 2); Fx.Light(transform.position, new Color(.7f, .45f, 1), 9, 10, .2f); Sfx.At(Sfx.Blink, transform.position, .7f, .6f, 60); for (int i = 0; i < 18; i++) ExoticFx.Ember(transform.position, Random.onUnitSphere * Random.Range(1f, 5f), .05f, .5f, new Color(.8f, .55f, 1)); }
    void Burst() { var p = transform.position; ExoticFx.Shell(p, new Color(.75f, .5f, 1) * 2, .5f, 14, .5f, true, 1); Fx.Light(p, new Color(.75f, .5f, 1), 60, 30, .4f); if (!ghost) Combat.Explode(p, 8.5f, 380, mine); Destroy(gameObject); }
}

// Tidehand: takes hold of a car, a person or a loose thing and carries it through the air.
public static class Tidal
{
    static Game G => Game.I; static Car car; static Ragdoll rag; static Ped ped; static Rigidbody rb; static float dist, tryT; static Vector3 goal; static ExoticFx.Ray a, b; static GameObject ring; static Light li; static Vector3 muzzle; static bool held; public static bool Holding => car || rb; public static Rigidbody Body => rb; static readonly RaycastHit[] hits = new RaycastHit[24]; static readonly Color C = new Color(.55f, .45f, 1f);
    public static void Run(Player p, GunDef d, Vector3 m, Vector3 dir, bool on, float dt)
    {
        muzzle = m; held = on; if (!Holding) { tryT -= dt; if (on && tryT <= 0) { tryT = .12f; Grab(p, d, m, dir); } if (!Holding) return; } if (!Alive() || !on && p.clip[(int)d.id] <= 0) { Drop(); return; } var cam = G.cam.transform; goal = Vector3.Lerp(goal, p.transform.position + Vector3.up * 1.5f + cam.forward * dist, 1 - Mathf.Exp(-dt * 14)); if (goal.y < World.GroundH(goal.x, goal.z) + 1) goal.y = World.GroundH(goal.x, goal.z) + 1;
        var ms = Mouse.current; bool toss = p.ctlAimPressed || ms != null && G.MouseFree && ms.rightButton.wasPressedThisFrame && !Gfx.testing; if (toss) { Throw(dir); return; } if (!on) Drop();
    }
    static bool Alive() => car ? car.rb && !car.Remote : rb;
    static void Grab(Player p, GunDef d, Vector3 m, Vector3 dir)
    {
        int n = Physics.SphereCastNonAlloc(m - dir * .3f, .45f, dir, hits, d.range, Combat.HitMask, QueryTriggerInteraction.Collide); float bd = 1e9f; RaycastHit best = default; bool any = false; for (int i = 0; i < n; i++) { var h = hits[i]; int l = h.collider.gameObject.layer; if (l == Game.LPlayer || h.collider.isTrigger && l != Game.LPed || h.distance <= 0 && h.point == Vector3.zero && l == 0) continue; if (h.distance < bd) { bd = h.distance; best = h; any = true; } } if (!any) return; var c = best.collider; int layer = c.gameObject.layer; car = null; rag = null; ped = null; rb = null;
        if (layer == Game.LCar) { car = c.GetComponentInParent<Car>(); if (!car || !car.rb || car.rb.isKinematic || car.Remote || car.display) { car = null; return; } rb = car.rb; if (car.ai && car.ai.mode == CarAI.Mode.Traffic) car.ai.Flee(); dist = Mathf.Clamp(bd, 5.5f + car.halfLength, 10); if (!car.owned && !car.dead) G.Strange(car.transform.position, 30, 6, "VEHICLE STOLEN OUT OF THE AIR"); }
        else if (layer == Game.LPed) { ped = c.GetComponent<Ped>(); if (!ped || ped.Dead || ped.st == Ped.State.Ride) { ped = null; return; } var f = Frozen.Of(ped); if (f && f.Solid) { ped = null; return; } if (ped.st != Ped.State.Knocked) ped.Knock(Vector3.up * 1.5f, Vector3.zero); rag = ped.body.GetComponent<Ragdoll>(); rb = rag ? rag.Nearest(ped.Center) : null; dist = Mathf.Clamp(bd, 3.4f, 7); G.Strange(ped.Center, 25, 6, "ASSAULT"); }
        else if (layer == Game.LRag) { rb = c.attachedRigidbody; rag = c.GetComponentInParent<Ragdoll>(); if (rag) ped = rag.GetComponent<Ped>(); if (!rb || rb.isKinematic) { rb = null; rag = null; ped = null; return; } dist = Mathf.Clamp(bd, 3, 7); }
        else if (layer == Game.LProp) { Props.Shot(c, best.point, -dir, 400); return; } else return;
        if (rb) { goal = rb.worldCenterOfMass; Sfx.At(Sfx.Blink, best.point, .8f, .7f, 70); ExoticFx.Shell(rb.worldCenterOfMass, C * 1.2f, .3f, car ? 2.6f : 1.1f, .3f, false, 1); }
    }
    public static void Step()
    {
        if (!Holding || !rb || rb.isKinematic) return; var at = rb.worldCenterOfMass; var want = Vector3.ClampMagnitude((goal - at) * 5.5f, car ? 16 : 14); var acc = Vector3.ClampMagnitude((want - rb.linearVelocity) * 9, 70) - Physics.gravity; float heavy = car ? Mathf.Clamp01(3600f / Mathf.Max(1, car.rb.mass)) : 1; rb.AddForce(acc * (car && car.tracked ? .12f : heavy), ForceMode.Acceleration); rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.up * .5f, Time.fixedDeltaTime * 1.6f);
        if (rag) foreach (var r in rag.GetComponentsInChildren<Rigidbody>()) if (r != rb && !r.isKinematic) { r.AddForce(-Physics.gravity * .92f, ForceMode.Acceleration); r.linearVelocity = Vector3.Lerp(r.linearVelocity, rb.linearVelocity, Time.fixedDeltaTime * 2.5f); }
    }
    static void Throw(Vector3 dir)
    {
        if (!rb) { Drop(); return; } float v = car ? (car.tracked ? 5 : 27) : 24; var p = rb.worldCenterOfMass; if (rag) foreach (var r in rag.GetComponentsInChildren<Rigidbody>()) { if (!r.isKinematic) r.linearVelocity = dir * v; } else rb.linearVelocity = dir * v + Vector3.up * 1.5f; rb.angularVelocity += Random.insideUnitSphere * (car ? 2 : 6); ExoticFx.Shell(p, C * 1.6f, .4f, car ? 3.2f : 1.6f, .28f, false, 1); Sfx.At(Sfx.AirPop ? Sfx.AirPop : Sfx.Boom, p, 1, .7f, 120); Fx.Light(p, C, 10, 12, .2f); G.rig.Kick(1.4f); Online.Beamed(Gun.Gravity, muzzle, p); tryT = .5f; Drop();
    }
    public static void Drop() { car = null; rb = null; rag = null; ped = null; held = false; if (ring) ring.SetActive(false); if (li) li.enabled = false; a?.Off(); b?.Off(); }
    public static void Draw()
    {
        a?.Tick(); b?.Tick(); if (!Holding || !rb) { if (ring && ring.activeSelf) ring.SetActive(false); if (li) li.enabled = false; return; } if (a == null) { a = new ExoticFx.Ray(C * 1.7f, 7); b = new ExoticFx.Ray(new Color(.5f, .9f, 1) * 1.3f, -9); } var p = rb.worldCenterOfMass; var mid = (muzzle + p) * .5f; _ = mid; a.Set(muzzle, p, .10f, .26f, -.25f, 14, .03f); b.Set(muzzle, p, .05f, .12f, .18f, 14, .06f); if (!ring) { ring = new GameObject("tide ring"); for (int i = 0; i < 3; i++) { var q = ExoticFx.Card(ring.transform, ExoticFx.Make(4, C * (i == 0 ? 1.8f : 1.1f), 3), 1 - .09f * i); q.transform.localRotation = Quaternion.Euler(i == 0 ? 90 : 62, i * 75, 0); } li = new GameObject("tide light").AddComponent<Light>(); li.type = LightType.Point; li.shadows = LightShadows.None; li.color = C; }
        ring.SetActive(true); ring.transform.position = p; ring.transform.Rotate(20 * Time.deltaTime, 130 * Time.deltaTime, 0); float s = car ? car.halfLength * 2.5f : 2; ring.transform.localScale = Vector3.one * s * (1 + .04f * Mathf.Sin(Time.time * 9)); li.enabled = true; li.transform.position = p + Vector3.up * .5f; li.range = s * 2.4f; li.intensity = 4; if (Random.value < Time.deltaTime * 40) ExoticFx.Ember(p + Random.onUnitSphere * s * .5f, Random.insideUnitSphere * .6f + Vector3.up * .5f, .03f, .7f, C); if (Random.value < Time.deltaTime * 8) Fx.Dust(new Vector3(p.x, World.GroundH(p.x, p.z) + .1f, p.z) + Random.insideUnitSphere * s * .3f, Vector3.up * 1.2f, .5f, .25f);
    }
}

// Skyhammer: a red dot held on one spot under open sky for three seconds; then it burns there.
public static class Skyhammer
{
    static Game G => Game.I; static float k, lost; static Vector3 spot, at; static bool valid; static ExoticFx.Ray ray; public static float Progress => k; public static bool Blocked { get; private set; }
    public static void Reset() { k = 0; Blocked = false; ray?.Off(); } public static void Tick(float dt) => ray?.Tick();
    public static void Paint(Player p, GunDef d, Vector3 m, bool on, float dt)
    {
        if (!on) { k = Mathf.MoveTowards(k, 0, dt * 2); Blocked = false; return; } if (ray == null) ray = new ExoticFx.Ray(new Color(1, .12f, .08f) * 1.5f, 8, 1, .3f); var cam = G.cam.transform; var dir = (p.AimPoint - m).normalized; at = p.AimPoint; if (Physics.Raycast(m, dir, out var h, d.range, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) at = h.point; ray.Set(m, at, .012f, .03f); if (Random.value < dt * 30) ExoticFx.Ember(at, Vector3.zero, .12f, .12f, new Color(1, .2f, .1f)); bool far = (at - m).magnitude >= d.range - 1; Blocked = far || Physics.Raycast(at + Vector3.up * 1.2f + (h.collider ? h.normal * .3f : Vector3.zero), Vector3.up, 400, Game.GroundMask, QueryTriggerInteraction.Ignore);
        if (Blocked) { k = Mathf.MoveTowards(k, .05f, dt); return; } if (k <= .02f || (at - spot).sqrMagnitude > 16) { spot = at; k = Mathf.Max(.02f, k * .25f); } spot = Vector3.Lerp(spot, at, dt * 2); float was = k; k += dt / d.charge; if ((int)(k * 9) != (int)(was * 9)) Sfx.Play(Sfx.Click, .5f, 1 + k);
        if (k >= 1) { k = 0; int i = (int)d.id; p.clip[i]--; p.Bang(); SkyBeam.Call(spot, true); if (p.ammo[i] > 0) p.Reload(); }
    }
}
public class SkyBeam : MonoBehaviour
{
    float t, next, fx; bool mine, ghost, lit; GameObject col, col2, ring; Material m, m2, rm; Light li; AudioSource snd; static Game G => Game.I; static readonly Collider[] near = new Collider[96]; readonly HashSet<object> seen = new HashSet<object>(); static readonly Color C = new Color(1f, .62f, .30f);
    public static void Call(Vector3 p, bool mine, bool ghost = false) { var g = new GameObject("sky beam") { layer = Game.LFx }; g.transform.position = p; var s = g.AddComponent<SkyBeam>(); s.mine = mine; s.ghost = ghost; s.Begin(); if (mine) { Online.Beamed(Gun.Orbital, G.PlayerPos, p); G.hud.Toast("SKYHAMMER INBOUND", new Color(1, .5f, .3f)); } }
    void Begin() { m = ExoticFx.Make(3, C * .25f, 3); m2 = ExoticFx.Make(3, Color.white * .2f, -6, 1.5f); rm = ExoticFx.Make(4, C, 2); col = ExoticFx.Column(transform, m); col2 = ExoticFx.Column(transform, m2); ring = ExoticFx.Card(transform, rm, 1); ring.transform.localPosition = Vector3.up * .15f; ring.transform.localRotation = Quaternion.Euler(90, 0, 0); li = gameObject.AddComponent<Light>(); li.type = LightType.Point; li.color = C; li.range = 10; li.intensity = 0; li.shadows = LightShadows.None; snd = Sfx.Loop(gameObject, XSfx.ChargeLoop, .8f, 500); snd.pitch = .6f; Set(.06f, .01f); }
    void Set(float r, float r2) { col.transform.localScale = new Vector3(r, 420, r); col2.transform.localScale = new Vector3(r2, 420, r2); }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; var p = transform.position;
        if (t < 1.5f) { float k = t / 1.5f; Set(.05f + .10f * k, .03f); m.SetColor("_Color", new Color(1, .25f, .15f) * (.3f + 1.2f * k)); ring.transform.localScale = Vector3.one * Mathf.Lerp(26, 6, k); rm.SetColor("_Color", new Color(1, .3f, .15f) * (1 + k)); li.intensity = 6 * k; li.range = 12; snd.pitch = .6f + 1.2f * k; if (Random.value < dt * 30) ExoticFx.Ember(p + new Vector3(Random.Range(-2f, 2f), .1f, Random.Range(-2f, 2f)), Vector3.up * Random.Range(1f, 4f), .05f, .8f, C); return; }
        if (!lit) { lit = true; if (!ghost) { Combat.Explode(p + Vector3.up, 9, 420, mine); if (mine) G.AddHeat(95, "ORBITAL STRIKE"); } ExoticFx.Shell(p, C * 2, 1, 22, .7f, true, 1); snd.clip = Sfx.MotherLoop ? Sfx.MotherLoop : Sfx.FireLoop; snd.pitch = 1.3f; snd.volume = 1; snd.Play(); Sfx.At(Sfx.Boom, p, 1, .5f, 900); }
        float q = Mathf.Clamp01((t - 1.5f) * 6) * Mathf.Clamp01((5.6f - t) * 2.5f), w = 1 + .05f * Mathf.Sin(t * 60) + .06f * Mathf.PerlinNoise(t * 20, 0); Set(2.9f * q * w, 1.25f * q * w); m.SetColor("_Color", C * 2.2f * q); m2.SetColor("_Color", new Color(1, .95f, .85f) * 2.6f * q); ring.transform.localScale = Vector3.one * (9 + 2 * Mathf.Sin(t * 30)) * q; rm.SetColor("_Color", C * 2 * q); li.range = 60; li.intensity = 70 * q; li.transform.position = p; G.rig.shake = Mathf.Max(G.rig.shake, .9f * q * Mathf.Clamp01(1 - Vector3.Distance(p, G.cam.transform.position) / 110));
        fx -= dt; if (fx <= 0) { fx = .03f; for (int i = 0; i < 5; i++) { float a = Random.value * 6.283f, r = Random.Range(1f, 4f); var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); ExoticFx.Ember(p + o * r + Vector3.up * .2f, o * Random.Range(1f, 7f) + Vector3.up * Random.Range(3f, 14f), Random.Range(.04f, .12f), Random.Range(.6f, 1.6f), C); } Fx.Fire(p + new Vector3(Random.Range(-2.5f, 2.5f), .3f, Random.Range(-2.5f, 2.5f)), Vector3.up * 5, 2.4f); if (Random.value < .5f) Fx.Smoke(p + new Vector3(Random.Range(-4f, 4f), .5f, Random.Range(-4f, 4f)), Vector3.up * 5, 2.6f, .15f, 4); var rd = Random.insideUnitCircle * 6; if (Random.value < .4f && Physics.Raycast(p + new Vector3(rd.x, 3, rd.y), Vector3.down, out var h, 7, Game.GroundMask, QueryTriggerInteraction.Ignore)) ExoticFx.Burn(h.point, h.normal, 1, 9, mine); }
        next -= dt; if (next <= 0 && q > .5f && !ghost) { next = .12f; Hurt(p); } if (t > 5.7f) { if (!ghost) Combat.Explode(p + Vector3.up, 7, 260, mine); Destroy(gameObject); }
    }
    void Hurt(Vector3 p)
    {
        seen.Clear(); int n = Physics.OverlapCapsuleNonAlloc(p, p + Vector3.up * 160, 5.2f, near, 1 << Game.LCar | 1 << Game.LPed | 1 << Game.LRag | 1 << Game.LPlayer, QueryTriggerInteraction.Collide); Props.Blast(p, 7);
        for (int i = 0; i < n; i++)
        {
            var c = near[i]; if (!c) continue; var ped = c.GetComponentInParent<Ped>(); if (ped) { if (!seen.Add(ped)) continue; if (ped.Essential) ped.Knock((ped.Center - p).normalized * 8 + Vector3.up * 5, Vector3.zero); else if (Flat(ped.Center - p) < 3.4f) AshAway.Vanish(ped, Vector3.up, mine, C); else Ablaze.On(ped, 1.6f, mine); continue; } var car = c.GetComponentInParent<Car>(); if (car) { if (!seen.Add(car)) continue; if (!car.dead) car.Damage(car.tracked ? 70 : 90, mine); if (car.rb && !car.rb.isKinematic) car.rb.AddForce(((car.transform.position - p).normalized + Vector3.up * .8f) * Mathf.Min(car.rb.mass, 3000) * 2.2f, ForceMode.Impulse); continue; }
            var s = c.GetComponentInParent<IShootable>(); if (s != null) { if (seen.Add(s)) s.Blast(160, mine); continue; } if (c.gameObject.layer == Game.LPlayer && seen.Add(G.player) && !G.player.InCar) G.HurtBullet(24, p);
        }
        if (G.player.InCar && G.player.car && seen.Contains(G.player.car)) G.HurtBullet(8, p);
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    void OnDestroy() { if (m) Destroy(m); if (m2) Destroy(m2); if (rm) Destroy(rm); }
}
