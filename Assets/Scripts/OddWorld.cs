using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// What the strange things look like and do in the world. (What they mean for you is in Oddities.)

// Glowing soles.
public static class OddBoots
{
    static readonly List<GameObject> soles = new List<GameObject>(); static Material m;
    public static void Start() { Off(); var b = Game.I.player.body; if (!m) m = Mats.Unlit(new Color(.35f, 2.2f, 3.2f)); foreach (var n in new[] { "foot.L", "foot.R" }) { var f = b.Bone(n); if (!f) continue; var g = new GameObject("sole"); var mb = new MB(); mb.BoxC(Vector3.zero, new Vector3(.09f, .02f, .25f), .25f, true, true); mb.Build("glow", m, g.transform, false); g.transform.SetPositionAndRotation(new Vector3(f.position.x, b.transform.position.y + .012f, f.position.z) + b.transform.forward * .05f, b.transform.rotation); g.transform.SetParent(f, true); var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 1.6f; l.intensity = .8f; l.color = new Color(.4f, .85f, 1); l.shadows = LightShadows.None; Game.SetLayer(g, Game.LPlayer); soles.Add(g); } }
    public static void Off() { foreach (var s in soles) if (s) Object.Destroy(s); soles.Clear(); }
}

// Two tanks on the back; flames, light and noise while they push.
public class OddJet : MonoBehaviour
{
    static OddJet I; Transform chest; MeshRenderer[] rs; AudioSource snd; Light li; Material flame; Transform[] jets; float k; static Game G => Game.I; public static bool Worn => I;
    public static void Start() { Off(); var b = G.player.body; var ch = b.Bone("chest"); if (!ch) return; var g = new GameObject("Skyhook Two"); MarketProps.OddModel("jet", g.transform); g.transform.SetPositionAndRotation(ch.position - b.transform.forward * .20f + Vector3.down * .16f, b.transform.rotation); g.transform.SetParent(ch, true); Game.SetLayer(g, Game.LPlayer); I = g.AddComponent<OddJet>(); I.chest = ch; I.Build(); }
    public static void Off() { if (I) Destroy(I.gameObject); I = null; Oddities.jet = false; }
    void Build() { flame = Mats.Additive(new Color(1.2f, .7f, .3f, .5f)); jets = new Transform[2]; for (int i = 0; i < 2; i++) { var m = new MB(); m.Cyl(Vector3.zero, .012f, .065f, .62f, 14, false); var g = m.Build("flame", flame, transform, false); g.transform.localPosition = new Vector3(i == 0 ? -.10f : .10f, -.64f, 0); g.layer = Game.LFx; jets[i] = g.transform; } li = new GameObject("jet light").AddComponent<Light>(); li.transform.SetParent(transform, false); li.transform.localPosition = new Vector3(0, -.4f, -.1f); li.type = LightType.Point; li.range = 9; li.color = new Color(1, .62f, .28f); li.shadows = LightShadows.None; snd = Sfx.Loop(gameObject, Sfx.AirLoop ? Sfx.AirLoop : Sfx.FireLoop, 0, 90); }
    void LateUpdate()
    {
        var p = G ? G.player : null; if (!p || !p.body || !chest) { Off(); return; } bool see = !p.InCar; rs ??= GetComponentsInChildren<MeshRenderer>(true); foreach (var r in rs) if (r && r.enabled != see) r.enabled = see; k = Mathf.MoveTowards(k, Oddities.Thrust && see ? 1 : 0, Time.deltaTime * 7); float f = k * (.85f + .15f * Mathf.Sin(Time.time * 61)); foreach (var j in jets) { j.gameObject.SetActive(k > .02f); j.localScale = new Vector3(.7f + .3f * f, .25f + .9f * f, .7f + .3f * f); j.localPosition = new Vector3(j.localPosition.x, -.10f - .62f * (.25f + .9f * f), 0); } li.intensity = 5 * f; if (snd) { snd.volume = .75f * k; snd.pitch = .8f + .5f * k; } if (k > .3f) for (int i = 0; i < 2; i++) { var at = transform.TransformPoint(new Vector3(i == 0 ? -.10f : .10f, -.55f, 0)); if (Random.value < Time.deltaTime * 40) Fx.Fire(at, Vector3.down * 6 + Random.insideUnitSphere, .16f); if (Random.value < Time.deltaTime * 14) Fx.Smoke(at + Vector3.down * .5f, Vector3.down * 2, .35f, .5f, 1.2f); }
        // it leans the way it flies
        if (see && !p.Grounded && !p.IsDown && k > .05f) { var v = p.cc.velocity; v.y = 0; var l = p.transform.InverseTransformDirection(v); p.body.transform.localRotation = Quaternion.Slerp(p.body.transform.localRotation, Quaternion.Euler(Mathf.Clamp(l.z * 1.7f, -18, 26), 0, Mathf.Clamp(-l.x * 1.5f, -20, 20)), Time.deltaTime * 4); } else if (see && !p.IsDown && p.body.transform.parent == p.transform) p.body.transform.localRotation = Quaternion.Slerp(p.body.transform.localRotation, Quaternion.identity, Time.deltaTime * 8);
    }
    void OnDestroy() { if (flame) Destroy(flame); var p = G ? G.player : null; if (p && p.body && p.body.transform.parent == p.transform && !p.InCar && !p.IsDown) p.body.transform.localRotation = Quaternion.identity; }
}

// You are still there, only made of warm air.
public class OddCloak : MonoBehaviour
{
    static OddCloak I; readonly List<(Renderer r, Material[] m, UnityEngine.Rendering.ShadowCastingMode s)> was = new List<(Renderer, Material[], UnityEngine.Rendering.ShadowCastingMode)>(); Material air; float t;
    public static void Start() { Off(); var b = Game.I.player.body; I = b.gameObject.AddComponent<OddCloak>(); I.Put(); }
    public static void Off() { if (I) { I.Back(); Destroy(I); } I = null; }
    void Put() { air = Mats.Glass(new Color(.55f, .72f, .78f, .10f)); foreach (var r in GetComponentsInChildren<Renderer>(true)) { if (r is ParticleSystemRenderer || r is LineRenderer || r.gameObject.layer == Game.LFx) continue; var m = r.sharedMaterials; was.Add((r, m, r.shadowCastingMode)); var n = new Material[m.Length]; for (int i = 0; i < n.Length; i++) n[i] = air; r.sharedMaterials = n; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; } for (int i = 0; i < 26; i++) Fx.Glow(transform.position + new Vector3(Random.Range(-.4f, .4f), Random.Range(0, 1.9f), Random.Range(-.4f, .4f)), Random.insideUnitSphere * .6f, .06f, .7f, new Color(.6f, .9f, 1)); }
    void Back() { foreach (var (r, m, s) in was) if (r) { r.sharedMaterials = m; r.shadowCastingMode = s; } was.Clear(); if (air) Destroy(air); }
    void Update() { t += Time.deltaTime; float a = .07f + .05f * Mathf.PerlinNoise(t * 3, 0) + (Mathf.PerlinNoise(t * 1.3f, 7) > .82f ? .22f : 0); air.SetColor("_BaseColor", new Color(.55f, .75f, .82f, a)); if (Random.value < Time.deltaTime * 5) Fx.Glow(transform.position + new Vector3(Random.Range(-.35f, .35f), Random.Range(.1f, 1.8f), Random.Range(-.35f, .35f)), Vector3.up * .3f, .03f, .5f, new Color(.6f, .95f, 1)); }
}

// The other you: runs where you were looking, and everybody runs after it.
public class OddHolo : MonoBehaviour
{
    static OddHolo I; ServiceCrew man; readonly MarketFeet feet = new MarketFeet(); Vector3 goal; float t, flick; Light li; static Game G => Game.I; public static bool Alive => I && I.man && I.man.Ok; public static Vector3 At => I ? I.transform.position : G.PlayerPos;
    public static void Start()
    {
        End(); var p = G.player; var o = p.outfit; o.pooled = false; var f = Quaternion.Euler(0, G.rig.yaw, 0) * Vector3.forward; var m = ServiceCrew.Make(G.PlayerPos + f * 1.2f, G.rig.yaw, o, p.body.female); if (!m) return; I = m.gameObject.AddComponent<OddHolo>(); I.man = m; I.goal = G.PlayerPos + f * 70; if (World.SnapToWalk(I.goal, 60, out int w, out float s)) { I.goal = World.walks[w].Eval(s, out _); I.goal.y = World.CURB; } I.li = new GameObject("holo light").AddComponent<Light>(); I.li.transform.SetParent(m.transform, false); I.li.transform.localPosition = Vector3.up; I.li.type = LightType.Point; I.li.range = 3; I.li.color = new Color(.5f, 1, .95f); I.li.shadows = LightShadows.None; Burst(m.transform.position); Sfx.At(Sfx.Blink, m.transform.position, .8f, 1.3f, 60);
    }
    static void Burst(Vector3 p) { for (int i = 0; i < 30; i++) Fx.Glow(p + new Vector3(Random.Range(-.4f, .4f), Random.Range(0, 1.9f), Random.Range(-.4f, .4f)), Random.insideUnitSphere, .07f, .6f, new Color(.5f, 1, .95f)); Fx.Light(p + Vector3.up, new Color(.5f, 1, .95f), 4, 6, .2f); }
    public static void End() { if (!I) return; var i = I; I = null; Burst(i.transform.position); Sfx.At(Sfx.Blink, i.transform.position, .7f, .8f, 60); Destroy(i.gameObject); }
    void Update() { if (!man || !man.Ok) { if (I == this) { I = null; Oddities.Stop("holo"); } return; } t += Time.deltaTime; if (Mathf.Repeat(t, 6) < 4.2f) feet.Go(man, goal, 5.6f, 2, Time.deltaTime); else { man.Halt(G.PlayerPos); BodyPose.On(man.body).Set(BodyPose.P.Wave, 1); } if (MarketWorld.D2(man.Pos, goal) < 4) { if (World.RandomWalkNear(man.Pos, 30, 80, out int w, out float s)) { goal = World.walks[w].Eval(s, out _); goal.y = World.CURB; } } flick -= Time.deltaTime; if (flick <= 0) { flick = Random.Range(.05f, .9f); li.intensity = Random.Range(.4f, 1.8f); if (Random.value < .5f) Fx.Glow(man.Pos + Vector3.up * Random.Range(.2f, 1.8f), Vector3.up * .5f, .05f, .5f, new Color(.5f, 1, .95f)); } }
}

// The egg: pulses, warms up, shakes, and then there is somebody.
public class OddEgg : MonoBehaviour
{
    public static OddEgg one; public const float NEED = 120; public float t; Light li; Material shell; Transform body; static Game G => Game.I;
    public static void Put(Vector3 at) { var g = new GameObject("egg"); one = g.AddComponent<OddEgg>(); g.transform.position = ServiceCrew.Floor(at); MarketProps.OddModel("egg", g.transform); one.body = g.transform.GetChild(0); one.li = new GameObject("light").AddComponent<Light>(); one.li.transform.SetParent(g.transform, false); one.li.transform.localPosition = Vector3.up * .3f; one.li.type = LightType.Point; one.li.range = 4; one.li.color = Aliens.GLOW; one.li.shadows = LightShadows.None; }
    public static void Away() { if (one) Destroy(one.gameObject); one = null; }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; float k = Mathf.Clamp01(t / NEED), beat = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * Mathf.Lerp(1.2f, 7, k * k))), 6); li.intensity = .4f + 2.2f * k * beat + .6f * k; float sh = k > .75f ? (k - .75f) * 4 : 0; body.localRotation = Quaternion.Euler(Mathf.Sin(t * 31) * 7 * sh, 0, Mathf.Cos(t * 27) * 7 * sh); body.localScale = Vector3.one * (1 + .03f * beat); if (Random.value < dt * 6 * k) Fx.Glow(transform.position + Vector3.up * .3f + Random.insideUnitSphere * .22f, Vector3.up * .6f, .04f, .8f, Aliens.GLOW); if (t < NEED) return;
        for (int i = 0; i < 40; i++) Fx.Glow(transform.position + Vector3.up * .3f, Random.insideUnitSphere * 3, .10f, .8f, Aliens.GLOW); Fx.Light(transform.position + Vector3.up * .5f, Aliens.GLOW, 8, 9, .35f); Sfx.At(Sfx.GlassBreak, transform.position, .7f, 1.5f, 40); Sfx.At(Sfx.AlienCall, transform.position, .8f, 2.2f, 60); one = null; Oddities.pet = true; OddGlim.Born(transform.position + Vector3.up * .4f); G.hud.Toast("IT IS LOOKING AT YOU. ITS NAME IS GLIM.", Aliens.GLOW); Bus.Emit("odd.hatched", null); Destroy(gameObject);
    }
}

// Glim: a small glowing thing that floats beside you, lights the way and goes red when somebody means you harm.
public class OddGlim : MonoBehaviour
{
    public static OddGlim one; static bool asleep; Light li; Material glow; Transform body, eyeL, eyeR; Vector3 vel; float t, blinkT, chirp, moodT, spin; bool mad; static Game G => Game.I;
    public static void Born(Vector3 at) { asleep = false; Away(); var g = new GameObject("Glim"); g.transform.position = at; one = g.AddComponent<OddGlim>(); one.Build(); }
    public static void Away() { if (one) Destroy(one.gameObject); one = null; }
    public static void Toggle() { asleep = !asleep; if (asleep) { if (one) { Fx.Light(one.transform.position, Aliens.GLOW, 3, 4, .2f); Away(); } G.hud.Toast("GLIM SLEEPS IN YOUR POCKET", Aliens.GLOW); } else { Keep(); G.hud.Toast("GLIM IS AWAKE", Aliens.GLOW); } Sfx.Play(Sfx.AlienCall, .4f, 2.4f); }
    public static void Keep() { if (asleep || one || !G.player || G.busy) return; Born(G.PlayerPos + Vector3.up * 2 - G.player.transform.forward); }
    void Build()
    {
        glow = Mats.Emissive(new Color(.05f, .3f, .18f), Aliens.GLOW * 2.4f, .6f); body = new GameObject("body").transform; body.SetParent(transform, false); var m = new MB(); Ball(m, Vector3.zero, new Vector3(.12f, .105f, .12f)); MarketProps.Soft(m, "skin", glow, body, false); var f = new MB(); foreach (float s in new[] { -1f, 1f }) { f.Tri(new Vector3(s * .10f, .02f, 0), new Vector3(s * .24f, .11f, -.05f), new Vector3(s * .12f, -.03f, -.06f)); f.Tri(new Vector3(s * .12f, -.03f, -.06f), new Vector3(s * .24f, .11f, -.05f), new Vector3(s * .10f, .02f, 0)); } f.Build("fins", glow, body, false); var tail = new MB(); tail.Cyl(new Vector3(0, -.02f, -.2f), .012f, .03f, .12f, 8); var tg = tail.Build("tail", glow, body, false); tg.transform.localRotation = Quaternion.Euler(70, 0, 0);
        var dark = Mats.Lit(new Color(.01f, .015f, .012f), .9f); Transform Eye(float x) { var e = new MB(); Ball(e, Vector3.zero, new Vector3(.030f, .038f, .02f)); var g = MarketProps.Soft(e, "eye", dark, body, false); g.transform.localPosition = new Vector3(x, .022f, .103f); var h = new MB(); Ball(h, Vector3.zero, Vector3.one * .009f); var hg = MarketProps.Soft(h, "shine", Mats.Unlit(new Color(1.6f, 1.8f, 1.7f)), g.transform, false); hg.transform.localPosition = new Vector3(.008f, .014f, .018f); return g.transform; } eyeL = Eye(-.045f); eyeR = Eye(.045f); li = gameObject.AddComponent<Light>(); li.type = LightType.Point; li.range = 11; li.color = Aliens.GLOW; li.shadows = LightShadows.None; Game.SetLayer(gameObject, Game.LFx); blinkT = 2; chirp = 4;
    }
    public static void Ball(MB m, Vector3 c, Vector3 r, int seg = 14, int rows = 9) { Vector3 P(int i, int j) { float a = i * Mathf.PI * 2 / seg, e = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, j / (float)rows); return c + new Vector3(Mathf.Cos(a) * Mathf.Cos(e) * r.x, Mathf.Sin(e) * r.y, Mathf.Sin(a) * Mathf.Cos(e) * r.z); } for (int j = 0; j < rows; j++) for (int i = 0; i < seg; i++) m.Quad(P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j)); }
    void Update()
    {
        var p = G ? G.player : null; if (!p || !G.started) { Away(); return; } float dt = Mathf.Min(Time.deltaTime, .05f); t += dt; var b = p.InCar ? p.car.transform.position + Vector3.up * (1.9f + (p.car.tracked ? 1 : 0)) - p.car.transform.forward * .4f : p.transform.position + p.transform.right * .75f - p.transform.forward * .35f + Vector3.up * 1.75f; b += new Vector3(Mathf.Sin(t * 1.3f) * .10f, Mathf.Sin(t * 2.1f) * .09f, Mathf.Cos(t * 1.1f) * .10f); var d = b - transform.position; if (d.magnitude > 45) { transform.position = b; vel = Vector3.zero; } vel = Vector3.Lerp(vel, d * 5 + (p.InCar ? p.car.rb.linearVelocity : p.cc.velocity), 1 - Mathf.Exp(-dt * 7)); transform.position += vel * dt;
        // who does it look at
        moodT -= dt; if (moodT <= 0) { moodT = .5f; bool m = false; foreach (var q in Ped.all) if (q && !q.Dead && (q.foe || q.cop && G.wanted > 0) && (q.transform.position - transform.position).sqrMagnitude < 30 * 30) m = true; foreach (var dl in MarketWorld.deals) if (!dl.over && dl.trap > 0 && dl.Man && MarketWorld.D2(dl.Man.Pos, G.PlayerPos) < 22) m = true; if (m && !mad) Sfx.At(Sfx.AlienCall, transform.position, .5f, 1.7f, 30); mad = m; } var col = mad ? new Color(1, .22f, .15f) : Aliens.GLOW; li.color = Color.Lerp(li.color, col, dt * 4); li.intensity = Mathf.Lerp(.7f, 2.6f, G.night) * (.9f + .1f * Mathf.Sin(t * 3)); Mats.SetEmission(glow, li.color * (2.2f + .5f * Mathf.Sin(t * 3))); if (Random.value < dt * 5) Fx.Glow(transform.position + Random.insideUnitSphere * .12f, Vector3.down * .25f, .035f, .9f, li.color);
        var look = vel.magnitude > 2.5f ? vel : G.cam.transform.position - transform.position; look.y *= .4f; if (look.sqrMagnitude > .01f) body.rotation = Quaternion.Slerp(body.rotation, Quaternion.LookRotation(look), dt * 5); blinkT -= dt; float e = blinkT < .12f ? .1f : 1; if (blinkT <= 0) blinkT = Random.Range(1.4f, 4.5f); eyeL.localScale = eyeR.localScale = new Vector3(1, e, 1); chirp -= dt; if (chirp <= 0) { chirp = Random.Range(14f, 34f); Sfx.At(Sfx.AlienCall, transform.position, .28f, Random.Range(2.1f, 2.7f), 22); }
    }
    void OnDestroy() { if (glow) Destroy(glow); if (one == this) one = null; }
}

// Prints for a while; the notes jump out at you.
public class OddPrinter : MonoBehaviour
{
    public static OddPrinter one; float t, next = 1.2f; int total, done; bool risk, told; static Game G => Game.I; public static int lastRun;
    public static void Put(Vector3 at) { var g = new GameObject("press"); one = g.AddComponent<OddPrinter>(); g.transform.SetPositionAndRotation(ServiceCrew.Floor(at), Quaternion.Euler(0, G.rig.yaw + 180, 0)); MarketProps.OddModel("printer", g.transform); one.total = Random.Range(8, 16); one.risk = Random.value < .25f; lastRun = 0; Sfx.At(Sfx.Throb, at, .6f, 1.3f, 30); G.hud.Toast("IT IS PRINTING. LOOK INNOCENT.", new Color(.5f, 1, .6f)); }
    public static void Away() { if (one) Destroy(one.gameObject); one = null; }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; transform.localScale = new Vector3(1, 1 + Mathf.Sin(t * 22) * .015f, 1); if (t >= next && done < total) { next = t + .8f; done++; var from = transform.position + Vector3.up * .42f; bool near = MarketWorld.D2(G.PlayerPos, transform.position) < 9 && !G.player.InCar; var c = MarketProps.Cash(); Vector3 to = from + transform.forward * .8f + Random.insideUnitSphere * .3f; if (near) MarketFly.Go(c, () => from, () => MarketHands.On(G.player.body).Chest0, .55f, () => { G.money += 100; lastRun += 100; Sfx.Play(Sfx.Click, .5f, 1.4f); }, .5f, .6f); else MarketFly.Go(c, () => from, () => to, .6f, null, .4f); Sfx.At(Sfx.Wheel, transform.position, .35f, 1.5f, 18); } if (done < total) return; if (risk && !told) { told = true; G.AddHeat(Mathf.Max(6, 11 - G.heat), "SOMEBODY SAW YOU PRINTING MONEY"); } if (t < next + 1.2f) return; if (lastRun > 0) PhoneWallet.Note("Copycat Press", lastRun); G.hud.Toast($"+${lastRun:N0}, STILL WARM", new Color(.5f, 1, .6f)); Fx.Smoke(transform.position + Vector3.up * .4f, Vector3.up, .5f, .4f); one = null; Destroy(gameObject);
    }
}

// The little saucer: comes down over the next car, lifts it, flies it over the roofs and sets it down in front of you.
public class OddTow : MonoBehaviour
{
    public static OddTow one; public static Car lastCar; Car car; Transform ring, cone; Material coneM; Light li; AudioSource hum; int phase; float t, hold, yaw; Vector3 vel, drop; RigidbodyInterpolation ip; CarAI ai; bool driverOut; static Game G => Game.I; const float UP = 7;
    public static Car Find() { Car best = null; float bd = 190; foreach (var c in Car.all) { if (!c || c.dead || c.display || c.net || c.owned || c.rare || c.tracked || c.burning || c.Sinking || c.playerDriven || c.police || c.Emergency || c.Military || c.type == CarType.Truck || c.rb == null || c.rb.isKinematic) continue; bool unit = false; foreach (var u in Services.units) if (u.car == c) unit = true; if (unit) continue; float d = MarketWorld.D2(c.transform.position, G.PlayerPos); if (d < 9) continue; float s = d * (c.type == CarType.Sport ? .5f : 1) + c.rb.linearVelocity.magnitude * 2; if (s < bd && MarketDrone.Sky(c.transform.position + Vector3.up * 1.5f, 40)) { bd = s; best = c; } } return best; }
    public static void Away() { if (one) { one.Free(false); Destroy(one.gameObject); } one = null; }
    public static void Call()
    {
        Away(); var g = new GameObject("tow saucer"); one = g.AddComponent<OddTow>(); one.car = Find(); one.Build(); var c = one.car ? one.car.transform.position : G.PlayerPos; g.transform.position = c + Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward * 60 + Vector3.up * 70; lastCar = one.car;
    }
    void Build()
    {
        bool real = G.ufoScout; var m = real ? Instantiate(G.ufoScout, transform, false) : Aliens.StandIn(7.5f, 4.2f); m.transform.SetParent(transform, false); m.transform.localPosition = Vector3.zero; if (real) { m.transform.localRotation = Quaternion.Euler(0, 180, 0) * m.transform.localRotation; Aliens.Dress(m); } m.transform.localScale *= .42f; foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c); ring = HumanBody.Find(transform, "Ring"); coneM = Mats.Additive(new Color(.35f, 1f, .6f, .16f), Aliens.Fade); var cm = new MB(); cm.Cyl(Vector3.zero, 2.6f, .6f, 1, 32, false); cone = cm.Build("beam", coneM, transform, false).transform; cone.gameObject.SetActive(false); li = new GameObject("light").AddComponent<Light>(); li.transform.SetParent(transform, false); li.transform.localPosition = Vector3.down * 2; li.type = LightType.Point; li.range = 18; li.color = Aliens.GLOW; li.intensity = 4; li.shadows = LightShadows.None; Game.SetLayer(gameObject, Game.LFx); hum = Sfx.Loop(gameObject, Sfx.UfoLoop, .5f, 160); if (hum) hum.pitch = 1.5f;
    }
    void Free(bool there) { if (!car || !car.rb) return; if (car.rb.isKinematic) { car.rb.isKinematic = false; car.rb.interpolation = ip; car.rb.linearVelocity = car.rb.angularVelocity = Vector3.zero; } if (!there && ai) { ai.enabled = true; car.brakeHold = car.handbrake = false; } }
    void Fly(Vector3 to, float max, float dt) { var d = to - transform.position; vel = Vector3.Lerp(vel, Vector3.ClampMagnitude(d * 1.6f, max), 1 - Mathf.Exp(-dt * 3)); transform.position += vel * dt; yaw += dt * 25; var l = new Vector3(vel.z, 0, -vel.x) * .7f; transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(Mathf.Clamp(l.x, -16, 16), yaw, Mathf.Clamp(l.z, -16, 16)), dt * 3); }
    void Beam(bool on, float len) { if (cone.gameObject.activeSelf != on) cone.gameObject.SetActive(on); if (!on) return; cone.position = transform.position + Vector3.down * len; cone.rotation = Quaternion.identity; cone.localScale = new Vector3(1, len, 1); coneM.SetColor("_BaseColor", new Color(.35f, 1f, .6f, .14f + .05f * Mathf.Sin(Time.time * 9))); }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; if (ring) ring.localRotation *= Quaternion.Euler(0, dt * 220, 0); li.intensity = 4 + Mathf.Sin(t * 6); if (phase < 3 && (!car || car.dead || car.playerDriven || t > 60)) { Free(false); ai = null; phase = 4; t = 0; }
        switch (phase)
        {
            case 0: { var c = car.transform.position; float top = c.y + UP; Fly(new Vector3(c.x, top, c.z) + car.rb.linearVelocity * .25f, 34, dt); if (MarketWorld.D2(transform.position, c) > 2.2f || Mathf.Abs(transform.position.y - top) > 2.5f) { if (car.ai && MarketWorld.D2(transform.position, c) < 18) { ai = car.ai; ai.enabled = false; car.throttle = 0; car.brakeHold = true; car.handbrake = true; } return; } phase = 1; hold = 0; ai = car.ai; if (ai) ai.enabled = false; ip = car.rb.interpolation; car.rb.interpolation = RigidbodyInterpolation.None; car.rb.linearVelocity = car.rb.angularVelocity = Vector3.zero; car.rb.isKinematic = true; Sfx.At(Sfx.BeamTone ? Sfx.BeamTone : Sfx.Charge, c, .8f, 1.2f, 100); G.PanicAround(c, 18); return; }
            case 1: { hold += dt; float k = Mathf.SmoothStep(0, 1, hold / 2.2f); var c = car.transform; var want = transform.position + Vector3.down * Mathf.Lerp(UP, 3.1f, k); c.position = Vector3.Lerp(c.position, want, 1 - Mathf.Exp(-dt * 3)); c.Rotate(0, dt * 30 * k, 0, Space.World); Beam(true, Mathf.Max(1, transform.position.y - c.position.y)); if (hold < 2.4f) return; phase = 2; hold = 0; Pick(); return; }
            case 2:
                {
                    var c = car.transform; var to = drop + Vector3.up * UP; float far = MarketWorld.D2(transform.position, to); float roof = far > 12 ? Roof() : 0; var goal = new Vector3(to.x, Mathf.Max(to.y, far > 12 ? Mathf.Max(roof + 10, 26) : to.y), to.z); if (far > 12 && transform.position.y < goal.y - 6) goal = new Vector3(Mathf.Lerp(transform.position.x, goal.x, .25f), goal.y, Mathf.Lerp(transform.position.z, goal.z, .25f)); Fly(goal, 26, dt); c.position = Vector3.Lerp(c.position, transform.position + Vector3.down * 3.1f, 1 - Mathf.Exp(-dt * 7)); var rq = Quaternion.Euler(Mathf.Sin(t * 1.4f) * 4, c.eulerAngles.y + dt * 14, Mathf.Cos(t * 1.1f) * 4); c.rotation = Quaternion.Slerp(c.rotation, rq, dt * 3); Beam(true, 3); if (far > 1.6f || Mathf.Abs(transform.position.y - to.y) > 1.2f) { if (far > 14 && MarketWorld.D2(drop, G.PlayerPos) > 25) Pick(); return; } phase = 3; hold = 0; return;
                }
            case 3: { hold += dt; var c = car.transform; float floor = ServiceCrew.Floor(drop).y + .25f; c.position = Vector3.MoveTowards(c.position, new Vector3(drop.x, floor, drop.z), dt * 2.6f); c.rotation = Quaternion.Slerp(c.rotation, Quaternion.Euler(0, c.eulerAngles.y, 0), dt * 4); Beam(true, Mathf.Max(1, transform.position.y - c.position.y)); Fly(drop + Vector3.up * (UP + .5f), 6, dt); if (c.position.y > floor + .03f && hold < 6) return; Free(true); car.handbrake = true; car.brakeHold = false; if (car.driver && !car.driverDead) { var h = car.driver; car.driver = null; G.EjectDriver(h, car, false); } if (ai) { Destroy(ai); car.ai = null; } Sfx.At(Sfx.AirPop, c.position, .8f, .9f, 60); if (!car.owned && G.wanted == 0) G.AddHeat(3.5f, "A CAR FLEW AWAY"); G.hud.Toast("DELIVERED. NO SIGNATURE NEEDED.", Aliens.GLOW); Bus.Emit("odd.towed", car); phase = 4; t = 0; return; }
            default: Beam(false, 0); Fly(transform.position + Vector3.up * 60 + transform.forward * 40, 20 + t * 22, dt); if (t > 5) { if (one == this) one = null; Destroy(gameObject); } return;
        }
    }
    float Roof() { float r = 0; for (int i = 0; i < 3; i++) { var p = transform.position + new Vector3(vel.x, 0, vel.z) * (i * .7f); if (Physics.Raycast(new Vector3(p.x, 260, p.z), Vector3.down, out var h, 270, Game.GroundMask, QueryTriggerInteraction.Ignore)) r = Mathf.Max(r, h.point.y); } return r; }
    void Pick() { var f = Quaternion.Euler(0, G.rig.yaw, 0) * Vector3.forward; drop = G.PlayerPos + f * 6; for (int i = 0; i < 16; i++) { var q = G.PlayerPos + Quaternion.Euler(0, G.rig.yaw + (i % 2 == 0 ? 1 : -1) * (i / 2) * 24, 0) * Vector3.forward * (5.5f + i * .25f); if (!Physics.Raycast(q + Vector3.up * 2, Vector3.down, out var h, 5, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .9f || World.Lake(h.point) || !MarketDrone.Sky(h.point, 40)) continue; if (Physics.CheckBox(h.point + Vector3.up * 1.2f, new Vector3(1.3f, .8f, 2.6f), Quaternion.identity, Game.GroundMask | 1 << Game.LProp | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) continue; drop = h.point; return; } }
    void OnDestroy() { if (coneM) Destroy(coneM); if (phase >= 1 && phase < 4) Free(false); if (one == this) one = null; }
}

// Paint that cannot decide. (The colour the car really has stays written down: shops and other players see that one.)
public class OddPaint : MonoBehaviour
{
    Car car; Color real; Light li; float t; Material strip; public static void On(Car c) { if (!c) return; var o = c.GetComponent<OddPaint>(); if (!o) o = c.gameObject.AddComponent<OddPaint>(); o.car = c; o.t = 0; o.real = c.paint; o.Build(); }
    public static bool Is(Car c) => c && c.GetComponent<OddPaint>();
    void Build() { if (li) return; li = new GameObject("underglow").AddComponent<Light>(); li.transform.SetParent(transform, false); li.transform.localPosition = new Vector3(0, .35f, 0); li.type = LightType.Point; li.range = 7; li.shadows = LightShadows.None; strip = Mats.Additive(new Color(1, 1, 1, .5f)); var m = new MB(); float w = car.halfWidth - .05f, l = car.halfLength * .62f; foreach (float x in new[] { -w, w }) { m.BoxC(new Vector3(x, .22f, 0), new Vector3(.03f, .03f, l * 2)); } m.BoxC(new Vector3(0, .24f, car.halfLength - .12f), new Vector3(w * 1.3f, .025f, .03f)); m.BoxC(new Vector3(0, .24f, -car.halfLength + .12f), new Vector3(w * 1.3f, .025f, .03f)); var g = m.Build("strips", strip, transform, false); g.layer = Game.LFx; }
    void Update() { if (!car || car.dead) { if (li) Destroy(li.gameObject); Destroy(this); return; } if (car.paint != real) real = car.paint; t += Time.deltaTime; var c = Color.HSVToRGB(Mathf.Repeat(t * .07f + Mathf.Sin(t * .9f) * .06f, 1), .86f, 1); float b = .75f + .25f * Mathf.Sin(t * 2.6f); car.SetPaint(c * b); car.paint = real; li.color = c; li.intensity = 2.4f + Mathf.Sin(t * 2.6f); strip.SetColor("_BaseColor", new Color(c.r * 1.6f, c.g * 1.6f, c.b * 1.6f, .6f)); if (car.rb && car.rb.linearVelocity.magnitude > 6 && Random.value < Time.deltaTime * 22) Fx.Glow(transform.position - transform.forward * car.halfLength + transform.right * Random.Range(-.8f, .8f) + Vector3.up * .3f, Vector3.up * .4f, .12f, .9f, c); }
    void OnDestroy() { if (strip) Destroy(strip); if (car && !car.dead) car.SetPaint(real); }
}

// The whirlwind: walks off in the direction it was thrown and takes everything loose along.
public class OddDevil : MonoBehaviour
{
    float t, life = 18, a, next; Vector3 dir; AudioSource wind; Material funnel; Transform[] rings; readonly HashSet<Ped> thrown = new HashSet<Ped>(); static Game G => Game.I; public static int Thrown;
    public static OddDevil Let(Vector3 at) { var g = new GameObject("dust devil"); g.transform.position = ServiceCrew.Floor(at); var d = g.AddComponent<OddDevil>(); d.dir = Quaternion.Euler(0, G.rig.yaw, 0) * Vector3.forward; d.Build(); Thrown = 0; Sfx.At(Sfx.GlassBreak, at, .8f, 1.1f, 40); G.hud.Toast("IT IS ANGRY ABOUT THE JAR", new Color(.9f, .75f, .5f)); return d; }
    void Build() { wind = Sfx.Loop(gameObject, Sfx.Wind, .9f, 120); if (wind) wind.pitch = 1.5f; funnel = Mats.Additive(new Color(.36f, .30f, .22f, .10f)); rings = new Transform[4]; for (int i = 0; i < 4; i++) { var m = new MB(); m.Cyl(Vector3.zero, .5f + i * .55f, .75f + i * .8f, 2.1f, 26, false); var g = m.Build("funnel", funnel, transform, false); g.transform.localPosition = Vector3.up * (i * 1.7f); g.layer = Game.LFx; rings[i] = g.transform; } }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; float k = Mathf.Clamp01(t * 1.2f) * Mathf.Clamp01((life - t) * .6f); if (t > life) { Destroy(gameObject); return; } dir = Quaternion.Euler(0, (Mathf.PerlinNoise(t * .5f, 3) - .5f) * 130 * dt, 0) * dir; var p = transform.position + dir * (4.2f * dt); if (Physics.Raycast(transform.position + Vector3.up, dir, 1.6f, Game.GroundMask, QueryTriggerInteraction.Ignore)) dir = Quaternion.Euler(0, 130, 0) * dir; else { p.y = Mathf.Lerp(p.y, ServiceCrew.Floor(p).y, dt * 6); transform.position = p; } transform.localScale = Vector3.one * Mathf.Max(.01f, k); if (wind) wind.volume = .9f * k; for (int i = 0; i < rings.Length; i++) { rings[i].localRotation = Quaternion.Euler(Mathf.Sin(t * 3 + i) * 5, t * (340 - i * 40), Mathf.Cos(t * 2.4f + i) * 5); }
        for (int i = 0; i < 3; i++) { a += 1.7f; float h = Random.value, r = Mathf.Lerp(.5f, 3, h); Fx.Dust(transform.position + new Vector3(Mathf.Cos(a) * r, h * 7 * k, Mathf.Sin(a) * r), new Vector3(-Mathf.Sin(a), .5f, Mathf.Cos(a)) * 7, .9f * k, .20f); }
        foreach (var c in Car.all) { if (!c || !c.rb || c.rb.isKinematic || c.net && !c.net.Mine || c.tracked) continue; var d = transform.position - c.transform.position; d.y = 0; float m = d.magnitude; if (m > 6.5f) continue; float f = (1 - m / 6.5f) * k; var tan = Vector3.Cross(Vector3.up, d.normalized); c.rb.AddForce((Vector3.up * 17 + tan * 15 + d.normalized * 7) * f, ForceMode.Acceleration); c.rb.AddTorque(Vector3.up * 2.4f * f + Random.insideUnitSphere * f, ForceMode.Acceleration); if (c.ai && c.ai.mode == CarAI.Mode.Traffic) c.ai.Flee(); }
        next -= dt; if (next > 0) return; next = .12f; foreach (var q in Ped.all.ToArray()) { if (!q || q.Dead || q.st == Ped.State.Ride || thrown.Contains(q)) continue; var d = q.transform.position - transform.position; d.y = 0; float m = d.magnitude; if (m < 2.8f) { thrown.Add(q); Thrown++; var tan = Vector3.Cross(Vector3.up, d.sqrMagnitude > .01f ? d.normalized : Vector3.forward); q.Knock(Vector3.up * 8 + tan * 5 + d.normalized * 2, Random.insideUnitSphere * 6); } else if (m < 15 && !q.Down) q.Panic(transform.position); }
        var pl = G.player; if (!pl.InCar && !pl.IsDown && !G.busy && MarketWorld.D2(pl.transform.position, transform.position) < 2.1f && t > 2) { pl.Collapse(Vector3.up * 8 + Random.onUnitSphere * 3, false); G.Hurt(5); }
    }
    void OnDestroy() { if (funnel) Destroy(funnel); }
}

// A door that stands in the street with nothing behind it but somewhere else.
public class OddDoor : MonoBehaviour
{
    static OddDoor left; Light li; Transform leaf; float t, shut; static Game G => Game.I;
    static OddDoor Make(Vector3 at, float yaw) { var g = new GameObject("half a door"); g.transform.SetPositionAndRotation(ServiceCrew.Floor(at), Quaternion.Euler(0, yaw + 180, 0)); MarketProps.OddModel("door", g.transform); var d = g.AddComponent<OddDoor>(); d.leaf = HumanBody.Find(g.transform, "leaf"); d.li = new GameObject("light").AddComponent<Light>(); d.li.transform.SetParent(g.transform, false); d.li.transform.localPosition = new Vector3(0, 1.1f, .2f); d.li.type = LightType.Point; d.li.range = 4; d.li.color = new Color(.75f, .5f, 1); d.li.shadows = LightShadows.None; return d; }
    public static void Leave(Vector3 at, float yaw) { Away(); left = Make(at, yaw); Sfx.At(Sfx.DoorClose, at, .7f, .7f, 30); Puff(at); }
    public static void Away() { if (left) Destroy(left.gameObject); left = null; }
    static void Puff(Vector3 p) { for (int i = 0; i < 26; i++) Fx.Glow(p + new Vector3(Random.Range(-.5f, .5f), Random.Range(0, 2.1f), Random.Range(-.5f, .5f)), Random.insideUnitSphere * .5f, .08f, .8f, new Color(.75f, .5f, 1)); Fx.Light(p + Vector3.up, new Color(.75f, .5f, 1), 4, 6, .25f); }
    // in through this half, out through the other
    public static void Through(Vector3 to) { var p = G.player; var here = G.PlayerPos + p.transform.forward * .9f; var d = Make(here, p.transform.eulerAngles.y); d.shut = 2.5f; Puff(here); Sfx.At(Sfx.DoorOpen, here, .8f, .8f, 30); float yaw = p.transform.eulerAngles.y; if (left) { yaw = left.transform.eulerAngles.y; left.shut = 2.5f; left = null; } p.Teleport(ServiceCrew.Floor(to) + Vector3.up * .1f, yaw); G.rig.yaw = yaw; Puff(to); Sfx.Play(Sfx.Blink, .6f, .7f); G.hud.Toast("IN HERE, OUT THERE", new Color(.8f, .65f, 1)); Bus.Emit("odd.door", to); }
    void Update() { t += Time.deltaTime; float open = shut > 0 ? 1 : .25f + .1f * Mathf.Sin(t * 1.3f); if (leaf) leaf.localRotation = Quaternion.Slerp(leaf.localRotation, Quaternion.Euler(0, -open * 95, 0), Time.deltaTime * 5); li.intensity = 1.2f + .5f * Mathf.Sin(t * 2.3f); if (shut > 0 && t > shut) { Puff(transform.position); Destroy(gameObject); } if (Random.value < Time.deltaTime * 4) Fx.Glow(transform.position + new Vector3(Random.Range(-.4f, .4f), Random.Range(.1f, 2f), 0), Vector3.up * .2f, .05f, 1, new Color(.75f, .5f, 1)); }
}

// A soap bubble round you.
public class OddBubble : MonoBehaviour
{
    static OddBubble I; Material m; float t; bool mine; static Game G => Game.I;
    public static void Start() { End(); var g = new GameObject("bubble"); I = g.AddComponent<OddBubble>(); I.m = Mats.Glass(new Color(.75f, .88f, 1, .16f)); var mb = new MB(); OddGlim.Ball(mb, Vector3.zero, new Vector3(1.15f, 1.25f, 1.15f), 28, 18); MarketProps.Soft(mb, "skin", I.m, g.transform, false); var r = new MB(); for (int i = 0; i < 2; i++) r.Ring(Vector3.zero, i == 0 ? Vector3.right : Vector3.forward, Vector3.up, 1.18f, .012f, 40); r.Build("rings", Mats.Additive(new Color(.8f, .6f, 1, .25f)), g.transform, false); Game.SetLayer(g, Game.LFx); I.mine = !G.godMode; G.godMode = true; Sfx.Play(Sfx.Splash, .5f, 1.6f); }
    public static void End() { if (!I) return; if (I.mine) G.godMode = false; for (int i = 0; i < 30; i++) { var d = Random.onUnitSphere; Fx.Water(I.transform.position + d * 1.1f, d * 1.5f, .12f); } Sfx.At(Sfx.Splash, I.transform.position, .6f, 2, 30); Destroy(I.gameObject); I = null; }
    void LateUpdate() { t += Time.deltaTime; var p = G.player; transform.position = G.PlayerPos + Vector3.up * .95f; transform.rotation = Quaternion.Euler(t * 12, t * 20, 0); float s = 1 + Mathf.Sin(t * 4) * .02f + (p.InCar ? 1.2f : 0); transform.localScale = new Vector3(s, s * (1 + Mathf.Sin(t * 5.3f) * .02f), s); var c = Color.HSVToRGB(Mathf.Repeat(t * .12f, 1), .35f, 1); m.SetColor("_BaseColor", new Color(c.r, c.g, c.b, .15f)); foreach (var q in Ped.all) if (q && !q.Dead && q.foe && q.st != Ped.State.Ride && (q.transform.position - G.PlayerPos).sqrMagnitude < 1.5f && q.st != Ped.State.Knocked) q.Knock((q.transform.position - G.PlayerPos).normalized * 4 + Vector3.up * 2, Vector3.zero); }
    void OnDestroy() { if (m) Destroy(m); }
}

public class OddFireworks : MonoBehaviour
{
    float t, next; int n; Vector3 at; public static void Go(Vector3 at) { var g = new GameObject("fireworks"); g.AddComponent<OddFireworks>().at = at; }
    void Update() { t += Time.deltaTime; if (t < next) return; next = t + Random.Range(.25f, .6f); if (n++ > 16) { Destroy(gameObject); return; } var p = at + new Vector3(Random.Range(-14f, 14f), Random.Range(16f, 32f), Random.Range(-14f, 14f)); var c = Color.HSVToRGB(Random.value, .75f, 1); for (int i = 0; i < 46; i++) Fx.Glow(p, Random.onUnitSphere * Random.Range(5f, 9f), Random.Range(.25f, .5f), Random.Range(.8f, 1.5f), c * 1.4f); Fx.Light(p, c, 14, 40, .4f); Sfx.At(Sfx.Boom, p, .5f, Random.Range(1.5f, 2.1f), 220); }
}
