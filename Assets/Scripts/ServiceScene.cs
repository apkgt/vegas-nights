using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// A fire in the street: a burning wreck (car, helicopter, saucer) or a car whose engine burns. While a fire engine is on its way it keeps
// burning; water makes it smaller until it is out.
public class ServiceFire : MonoBehaviour
{
    public static readonly List<ServiceFire> all = new List<ServiceFire>(); public Car car; Transform anchor; public float power = 1, age, wet; public bool keep, claimed, reported; float emitT, lightT; AudioSource snd; Vector3 at; float size = 1;
    static Game G => Game.I; public bool Out => power <= 0; public Vector3 Pos => anchor ? anchor.position : at; public Vector3 Aim => Pos + Vector3.up * .9f;
    static readonly HashSet<int> over = new HashSet<int>();      // what has been put out does not catch fire again
    public static ServiceFire On(Transform a, Car c, float size) { foreach (var x in all) if (x && x.anchor == a) return x; if (over.Contains(a.GetHashCode()) && !(c && !c.dead)) return null; var go = new GameObject("fire"); go.transform.position = a.position; var f = go.AddComponent<ServiceFire>(); f.anchor = a; f.car = c; f.at = a.position; f.size = size; all.Add(f); return f; }
    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; age += dt; if (anchor) { at = anchor.position; transform.position = at; } else if (car is object && !car) { if (!claimed && !keep) { Destroy(gameObject); return; } } bool alive = car && !car.dead;
        if (alive && !car.burning) { Destroy(gameObject); return; }
        if (power <= 0) { if (snd) { Destroy(snd); snd = null; } wet -= dt; if (emitT <= 0) { emitT = .22f; Fx.Smoke(at + Random.insideUnitSphere * size, Vector3.up * 1.2f, .9f, .75f, 2.6f); } emitT -= dt; if (age > 400 || wet < -14) Destroy(gameObject); return; }
        // the wreck's own flames last 26 seconds; this takes over from there as long as somebody is coming to put it out
        bool own = car ? car.dead && car.WreckAge < 24 || alive : age < 32; if (!own) { if (!keep && !claimed) { Destroy(gameObject); return; } if (age > 260) power = Mathf.MoveTowards(power, 0, dt * .05f); }
        if (!snd && !own) snd = Sfx.Loop(gameObject, Sfx.FireLoop, .9f, 80); if (snd) snd.volume = .9f * power; emitT -= dt; lightT -= dt; if (G.cam && (G.cam.transform.position - at).sqrMagnitude > 220 * 220) return;
        if (!own && emitT <= 0) { emitT = .07f; float s = size * (.5f + .5f * power); var p = at + new Vector3(Random.Range(-1f, 1f) * s, .7f, Random.Range(-1f, 1f) * s * 1.6f); Fx.Fire(p, Vector3.up * 1.1f, Random.Range(.6f, 1.4f) * (.35f + .65f * power) * Mathf.Sqrt(size)); if (Random.value < .5f) Fx.Smoke(p + Vector3.up, Vector3.up * 2.2f, 1.2f, wet > 0 ? .6f : .16f, 3.2f); }
        if (!own && lightT <= 0) { lightT = .12f; if (Random.value < .5f) Fx.Light(at + Vector3.up, new Color(1, .55f, .22f), 12 * power, 13, .26f); } if (wet > 0) wet -= dt;
    }
    // water hits it
    public void Douse(float k)
    {
        wet = 1; if (Random.value < Time.deltaTime * 26) Fx.Smoke(Aim + Random.insideUnitSphere * size * .9f, Vector3.up * 2.4f, 1f, .88f, 1.8f); if (car && car.dead && car.WreckAge < 24) k *= .35f; power -= k; if (power > 0) return; power = 0; wet = 0; if (anchor && !(car && !car.dead)) over.Add(anchor.GetHashCode());
        if (car && !car.dead) { car.burning = false; car.health = Mathf.Max(car.health, 14); } if (car) foreach (var a in car.GetComponents<AudioSource>()) if (a && a.clip == Sfx.FireLoop) Destroy(a); Sfx.At(Sfx.Hiss, at, .9f, .8f, 70);
    }
    void OnDestroy() { all.Remove(this); }
}

// What the street does about it: the badly hurt stay down, people stop and look, and whoever saw it calls for help.
public static class ServiceScene
{
    static Game G => Game.I; static float downT, sceneT, gawkT, reportT; static readonly Dictionary<Ped, float> seen = new Dictionary<Ped, float>(); static readonly List<Vector3> scenes = new List<Vector3>(); public static float quietAmb, quietFire; static float D2(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    // people with a mind of their own (friends, enemies, story) look after themselves
    static readonly FieldInfo fMind = typeof(Ped).GetField("mind"), fWho = typeof(Ped).GetField("who"), fFoe = typeof(Ped).GetField("foe");
    public static bool Somebody(Ped p) => fMind != null && fMind.GetValue(p) != null || fWho != null && fWho.GetValue(p) != null;
    public static bool Foe(Ped p) => fFoe != null && (bool)fFoe.GetValue(p);
    public static void Reset() { seen.Clear(); quietAmb = quietFire = 0; foreach (var g in ServiceGawker.all.ToArray()) if (g) Object.Destroy(g); foreach (var d in ServiceDown.all.ToArray()) if (d) Object.Destroy(d); foreach (var f in ServiceFire.all.ToArray()) if (f) Object.Destroy(f.gameObject); }

    public static void Tick(float dt)
    {
        quietAmb -= dt; quietFire -= dt; sceneT -= dt; if (sceneT <= 0) { sceneT = .5f; Scenes(); } if (!Services.Auto) return; downT -= dt; if (downT <= 0) { downT = .2f; Downs(); } gawkT -= dt; if (gawkT <= 0) { gawkT = .45f; Gawk(); } reportT -= dt; if (reportT <= 0) { reportT = 1f; Reports(); }
    }
    // hit too hard to get up alone
    static void Downs() { if (ServiceDown.all.Count >= 6) return; foreach (var p in Ped.all) if (p && p.st == Ped.State.Knocked && p.enabled && !p.cop && !p.temp && !p.Alien && p.hp < ServiceDown.HP && p.hp > 0 && !p.GetComponent<ServiceCrew>() && !ServiceDown.Is(p) && !Somebody(p) && !Hostile(p)) { ServiceDown.On(p); if (ServiceDown.all.Count >= 6) return; } }
    static void Scenes()
    {
        scenes.Clear(); var pp = G.PlayerPos; foreach (var c in Car.all) if (c && c.dead && c.WreckAge > 2 && c.WreckAge < 70 && D2(c.transform.position, pp) < 110) { scenes.Add(c.transform.position); if (c.WreckAge < 22) ServiceFire.On(c.transform, c, Mathf.Clamp(c.halfWidth, .9f, 1.4f)); }
        foreach (var c in Car.all) if (c && c.burning && !c.dead) ServiceFire.On(c.transform, c, 1); foreach (var h in Helicopter.all) if (h && h.crashed && h.transform.position.y < 40) { scenes.Add(h.transform.position); ServiceFire.On(h.transform, null, 1.9f); } foreach (var u in Aliens.saucers) if (u && u.dead && u.transform.position.y < 12) ServiceFire.On(u.transform, null, 2.4f);
        foreach (var d in ServiceDown.all) if (d && d.ped) scenes.Add(d.ped.Center); foreach (var p in Ped.all) if (p && p.Dead && p.DeadFor > 2.5f && p.DeadFor < 80 && D2(p.transform.position, pp) < 90) scenes.Add(p.Center);
    }
    // a few passers-by stop at a distance and look; some film it
    static void Gawk()
    {
        for (int i = ServiceGawker.all.Count - 1; i >= 0; i--) { var g = ServiceGawker.all[i]; if (!g) continue; bool still = false; foreach (var s in scenes) if (D2(s, g.at) < 4) { still = true; break; } if (!still && Random.value < .12f) g.Stop(); }
        if (scenes.Count == 0 || ServiceGawker.all.Count >= 9 || Aliens.Active) return; var at = scenes[Random.Range(0, scenes.Count)]; int here = 0; foreach (var g in ServiceGawker.all) if (g && D2(g.at, at) < 12) here++; if (here >= 5) return;
        foreach (var p in Ped.all)
        {
            if (!p || !p.enabled || p.cop || p.temp || p.st != Ped.State.Walk && p.st != Ped.State.Idle || Random.value > .3f) continue; float d = D2(p.transform.position, at); if (d < 6.5f || d > 21 || Mathf.Abs(p.transform.position.y - at.y) > 4) continue; if (p.GetComponent<ServiceCrew>() || p.GetComponent<ServiceGawker>() || Somebody(p)) continue;
            // walking up to it: wait until they are as close as their way takes them
            var to = at - p.transform.position; to.y = 0; if (p.st == Ped.State.Walk && d > 10 && Vector3.Dot(to.normalized, p.transform.forward) > .55f) continue; if (Physics.Linecast(p.transform.position + Vector3.up * 1.6f, at + Vector3.up * .9f, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; ServiceGawker.On(p, at, Random.Range(10f, 30f), Random.value < .38f); return;
        }
    }
    // somebody saw it and calls: after a while help comes by itself (one of each at a time, and never into a shoot-out)
    static void Reports()
    {
        if (G.busy || G.wanted >= 3 || Aliens.Active) return; var pp = G.PlayerPos; var gone = new List<Ped>(); foreach (var k in seen.Keys) if (!k) gone.Add(k); foreach (var k in gone) seen.Remove(k); Vector3? hurt = null; int n = 0;
        foreach (var p in Ped.all)
        {
            if (!p || p.Alien || !(p.Dead && p.DeadFor > 2 || ServiceDown.Is(p))) continue; var c = p.Center; if (D2(c, pp) > 130 || c.y > 25 || World.Lake(c)) continue; if (!seen.ContainsKey(p)) { if (!G.ServiceWitness(c, 34) && !(D2(c, pp) < 30 && G.wanted > 0)) continue; seen[p] = Time.time + Random.Range(11f, 22f); } if (Time.time > seen[p]) { n++; if (!hurt.HasValue || ServiceDown.Is(p)) hurt = c; }
        }
        if (n > 0 && quietAmb <= 0 && !Services.Active("ambulance")) { quietAmb = 40; Services.Send("ambulance", hurt.Value, true); }
        if (quietFire <= 0 && !Services.Active("fire")) foreach (var f in ServiceFire.all) if (f && !f.Out && f.age > 7 && !(f.car && !f.car.dead) && D2(f.Pos, pp) < 140 && f.Pos.y < 20 && (f.reported || G.ServiceWitness(f.Pos, 60))) { f.reported = true; quietFire = 60; Services.Send("fire", f.Pos, true); break; }
    }
    // an attacker the police should deal with: an enemy with a mind of his own, anybody else who points a gun at the player, or whoever just hit him
    static Ped lastFoe; static float lastFoeT = -99; public static Vector3 lastAttack; public static float lastAttackT = -999; static float hurtMark;
    public static void Watch()
    {
        if (G.hurtFlash > hurtMark + .1f && G.hurtFrom != Vector3.zero) { Ped best = null; float bd = 4; foreach (var p in Ped.all) if (p && !p.Dead && !p.cop && !p.Alien && !p.GetComponent<ServiceCrew>()) { float d = D2(p.transform.position, G.hurtFrom); if (d < bd) { bd = d; best = p; } } if (best) { lastFoe = best; lastFoeT = Time.time; lastAttack = best.transform.position; lastAttackT = Time.time; } } hurtMark = G.hurtFlash;
    }
    public static bool Hostile(Ped p)
    {
        if (!p || p.Dead || p.Alien || p.GetComponent<ServiceCrew>()) return false; if (Foe(p)) return true; if (p.cop) return false; if (p == lastFoe && Time.time - lastFoeT < 40) return true;
        if (p.armed && p.armed.aiming && p.armed.Held != Gun.Fists && !Somebody(p)) { var pl = G.PlayerPos + Vector3.up; return (p.armed.aimPoint - pl).sqrMagnitude < 9; } return false;
    }
    public static Ped NearestFoe(Vector3 at, float r) { Ped best = null; foreach (var p in Ped.all) { if (!p || p.Dead) continue; float d = D2(p.transform.position, at); if (d < r && Hostile(p)) { r = d; best = p; } } return best; }
}
