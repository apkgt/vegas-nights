using System.Collections.Generic;
using UnityEngine;

// On the street: cash machines (hack them, shoot them, blow them up) and the armoured van that drives around town.
public static partial class Robbery
{
    static void Street(float dt) { Atms(dt); Van(dt); }

    // ------------------------------------------------------------------ cash machines
    static float atmT, atmHold, atmSeen; static RobPlace atm; static GameObject atmBox; static VaultTarget atmTarget; static readonly Dictionary<RobPlace, float> atmHurt = new Dictionary<RobPlace, float>();
    static RobPlace AtmAt(Vector3 at) { foreach (var p in places) if (p.kind == RobKind.Atm && (p.pos - at).sqrMagnitude < 1) return p; var n = new RobPlace { kind = RobKind.Atm, name = "Cash machine", pos = at, till = at + Vector3.up * 1.1f, value = Most(RobKind.Atm), Out = -World.FromRoad(at) }; places.Add(n); return n; }
    static bool Wall(RobPlace p) => p.name != "Cash machine";
    static void Atms(float dt)
    {
        atmT -= dt; var pp = G.PlayerPos;
        if (atmT <= 0)
        {
            atmT = .35f;
            // the machine we knew about is gone: something knocked it out of the ground
            if (atm != null && !Wall(atm) && !atm.Closed) { if (FindAtm(atm.pos, .8f, out _)) atmSeen = Time.time; else if (Time.time - atmSeen < 1.2f && (atm.pos - pp).sqrMagnitude < 34 * 34) Burst(atm, true); }
            if (FindAtm(pp, 22, out var at)) AtmAt(at); RobPlace best = null; float bd = 26 * 26; foreach (var p in places) if (p.kind == RobKind.Atm && !p.Closed) { float d = (p.pos - pp).sqrMagnitude; if (d < bd) { bd = d; best = p; } } if (best != atm) atmSeen = -9; atm = best; PlaceBox();
        }
        if (atm == null || atm.Closed || job != null || !OnFoot || (pp - atm.pos).sqrMagnitude > 2.4f) { atmHold = 0; return; }
        prompt = "Hold <b>E</b> to hack the cash machine"; if (!EHeld) { atmHold = 0; return; } atmHold += dt; hold = atmHold / .7f; if (atmHold < .7f) return; atmHold = 0; job = new HackJob(atm); G.hud.Prompt(null);
    }
    // cash machines are street furniture: close to the player each has a solid box of exactly this size
    static readonly Collider[] boxes = new Collider[160];
    static bool FindAtm(Vector3 p, float r, out Vector3 at)
    {
        at = p; var m = Kit.Get("atm"); if (m == null) return false; var size = m.b.size * .96f; float bd = r * r; bool ok = false; int n = Physics.OverlapSphereNonAlloc(p, r, boxes, 1 << Game.LProp, QueryTriggerInteraction.Ignore); for (int i = 0; i < n; i++) { var b = boxes[i] as BoxCollider; if (!b || (b.size - size).sqrMagnitude > 4e-4f) continue; var q = b.transform.position; float d = (q - p).sqrMagnitude; if (d < bd) { bd = d; at = q; ok = true; } }
        return ok;
    }
    // what bullets and blasts hit: an invisible box round the nearest machine
    static void PlaceBox()
    {
        if (!atmBox) { atmBox = new GameObject("atm target") { layer = Game.LCar }; var c = atmBox.AddComponent<BoxCollider>(); c.isTrigger = true; atmTarget = atmBox.AddComponent<VaultTarget>(); atmTarget.bullet = d => AtmHit(d, false); atmTarget.hit = p => AtmHit(p * 4, true); }
        bool on = atm != null && !atm.Closed; if (atmBox.activeSelf != on) atmBox.SetActive(on); if (!on) return; var b = atmBox.GetComponent<BoxCollider>(); if (Wall(atm)) { b.size = new Vector3(1.5f, 2.1f, .5f); atmBox.transform.SetPositionAndRotation(atm.pos - atm.Out * .55f + Vector3.up * 1.4f, Quaternion.LookRotation(atm.Out)); } else { b.size = new Vector3(.95f, 1.75f, .95f); atmBox.transform.SetPositionAndRotation(atm.pos + Vector3.up * .88f, Quaternion.identity); }
    }
    static void AtmHit(float d, bool boom) { if (atm == null || atm.Closed) return; atmHurt.TryGetValue(atm, out float h); h += d; atmHurt[atm] = h; if (!boom) { Fx.Scrape(atm.pos + Vector3.up * 1.2f, atm.Out, 6); if (Random.value < .3f) Sfx.At(Sfx.Hiss, atm.pos, .4f, 1.6f, 20); } if (h > 400) Burst(atm, false); }
    public static void Burst(RobPlace p, bool flung)
    {
        if (p.Closed) return; p.cooldown = CLOSED; atmHurt.Remove(p); int sum = Amount(p), n = Random.Range(4, 8); var info = new RobInfo { place = p.name, kind = "atm", pos = p.pos }; Vector3 from = p.till + p.Out * .3f; Sfx.At(Sfx.CrashSmall, from, 1, 1.1f, 60); Fx.Scrape(from, p.Out, 18); for (int i = 0; i < 5; i++) Fx.Smoke(from, p.Out * Random.Range(.5f, 1.5f), .5f, .35f, 1.6f);
        for (int i = 0; i < n; i++) { int part = i == n - 1 ? sum - (sum / n) * (n - 1) : sum / n; LootBag.Throw(from, (p.Out + Random.insideUnitSphere * .9f) * Random.Range(1.2f, 3.2f) + Vector3.up * Random.Range(1.5f, 4f), part, info, true); } if (!flung || Flat(p.pos, G.PlayerPos) < 18) G.RobHeat(1, "CASH MACHINE BROKEN OPEN", p.pos); Bus.Emit("crime", "robbery:atm"); if (atmBox) atmBox.SetActive(false);
    }

    // ------------------------------------------------------------------ the armoured van
    public class VanState { public Car car; public RobPlace place; public int hits; public bool blown, alerted, out_, spilled; public float stillT, sinceHit, leftT; public GameObject shell, box, doorL, doorR; public HumanBody mate; public int cash; public RobInfo info; }
    public static VanState van; static float vanT = 45; static Material armour, stripe, vanDark, lampMat;
    static void Van(float dt)
    {
        if (van == null) { vanT -= dt; if (vanT > 0 || G.wanted >= 4 || Aliens.Active) return; vanT = 8; SpawnVan(); return; } var v = van; var c = v.car;
        if (!c) { EndVan(); return; } v.place.pos = c.transform.position; float d = FlatDist(c.transform.position, G.PlayerPos); if (v.box) { var t = c.transform; v.box.transform.SetPositionAndRotation(t.TransformPoint(new Vector3(0, 1.25f, -c.halfLength - .02f)), t.rotation); }
        if (c.dead && !v.spilled) { Spill(v, .5f); G.RobHeat(3, "ARMOURED VAN DESTROYED", c.transform.position); } if (c.playerDriven && !v.out_) GetOut(v);
        if (c.dead || v.blown || c.playerDriven) { v.leftT += dt; if (v.leftT > 25 && d > 160 || d > 420) { EndVan(); return; } }
        else if (d > 460 && !v.alerted) { Car.all.Remove(c); Object.Destroy(c.gameObject); EndVan(); return; }
        if (v.alerted && !v.out_) { v.sinceHit += dt; float sp = c.rb.linearVelocity.magnitude; v.stillT = sp < 2 ? v.stillT + dt : 0; if (v.blown && sp > 3 && c.ai) c.ai.parked = true; if (v.stillT > 1.1f || c.burning) GetOut(v); }
    }
    static void EndVan() { if (van != null) { if (van.box) Object.Destroy(van.box); places.Remove(van.place); } van = null; vanT = Random.Range(170f, 290f); }
    public static bool SpawnVan(Vector3? near = null)
    {
        float at = 0; int e = near.HasValue ? World.NearestEdge(near.Value, 60, true, 4, out at, out _) : G.RobEdge(); if (e < 0) return false; var E = World.edges[e]; if (!near.HasValue) at = E.len * .5f; var c = Car.Spawn(CarType.Suv, E.pa, 0, new Color(.10f, .12f, .13f)); int lane = E.lanes - 1; CarAI.Place(c, e, lane, at); var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, lane, Mathf.Min(E.speed, 13)); c.hull *= 2.4f;
        HumanBody Man() { var h = HumanBody.Create(false, Outfit.Random(), c.transform.position, 0); RobActor.Dress(h, RobKind.Van, true); return h; } c.SetDriver(Man());
        var v = van = new VanState { car = c, cash = Amount(new RobPlace { kind = RobKind.Van }) }; v.place = new RobPlace { kind = RobKind.Van, name = "Armoured van", pos = c.transform.position, value = Most(RobKind.Van) }; v.info = new RobInfo { place = "Armoured van", kind = "van", pos = v.place.pos }; places.Add(v.place); v.mate = Man(); var s = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); c.Seat(v.mate, new Vector3(-s.x, s.y, s.z)); Dress(v); return true;
    }
    // the armoured body: a steel box over the back of the car, two doors with handles, stripes, lamps, the firm's name
    static void Dress(VanState v)
    {
        if (!armour) { armour = Mats.Paint(new Color(.115f, .135f, .145f)); stripe = Mats.Lit(new Color(.80f, .66f, .18f), .5f, .3f); vanDark = Mats.Lit(new Color(.03f, .032f, .035f), .4f, .6f); lampMat = Mats.Emissive(new Color(.9f, .45f, .05f), new Color(2.2f, 1f, .1f), .7f); }
        var c = v.car; float w = c.halfWidth * 1.02f, L = c.halfLength; var g = v.shell = new GameObject("armoured body"); g.transform.SetParent(c.transform, false); g.layer = Game.LCar; float z0 = -L - .01f, z1 = L * .12f, y0 = .78f, y1 = 2.28f; var b = new MB(); b.Box(new Vector3(-w, y0, z0 + .05f), new Vector3(w, y1, z1), .25f, true, true); b.BoxR(new Vector3(0, y1 - .20f, z1 + .16f), new Vector3(w * 1.9f, .05f, .62f), Quaternion.Euler(32, 0, 0)); b.Build("shell", armour, g.transform);
        var k = new MB(); foreach (float sx in new[] { -1f, 1f }) { k.Box(new Vector3(sx * w - .012f, y0 + .55f, z0 + .9f), new Vector3(sx * w + .012f, y0 + .95f, z0 + 1.7f), .25f, true, true); foreach (float z in new[] { z0 + .4f, z0 + 1.2f, z0 + 2.0f }) k.Box(new Vector3(sx * w - .02f, y0, z - .025f), new Vector3(sx * w + .02f, y1, z + .025f), .25f, true, true); } k.Box(new Vector3(-w - .02f, y1 - .03f, z0 + .04f), new Vector3(w + .02f, y1 + .035f, z1 + .01f), .25f, true, true); k.Box(new Vector3(-w, .5f, z0 - .12f), new Vector3(w, .64f, z0 + .1f), .25f, true, true); k.Build("trim", vanDark, g.transform);
        var s = new MB(); foreach (float sx in new[] { -1f, 1f }) s.Box(new Vector3(sx * w - .006f, y0 + .28f, z0 + .06f), new Vector3(sx * w + .006f, y0 + .42f, z1), .25f, true, true); s.Build("stripe", stripe, g.transform, false); var lm = new MB(); foreach (float sx in new[] { -1f, 1f }) lm.BoxC(new Vector3(sx * w * .8f, y1 + .07f, z0 + .3f), new Vector3(.16f, .08f, .1f)); lm.Build("lamps", lampMat, g.transform, false);
        GameObject Door(float sx) { var d = new GameObject("back door"); d.transform.SetParent(g.transform, false); d.transform.localPosition = new Vector3(sx * w * .98f, 0, z0); var m = new MB(); float a = sx < 0 ? 0 : -w * .965f, e = sx < 0 ? w * .965f : 0; m.Box(new Vector3(a, y0 + .02f, -.03f), new Vector3(e, y1 - .06f, .04f), .25f, true, true); m.Build("panel", armour, d.transform); var h = new MB(); float hx = sx < 0 ? w * .86f : -w * .86f; h.BoxC(new Vector3(hx, y0 + .7f, -.06f), new Vector3(.05f, .34f, .04f), .25f, true, true); foreach (float y in new[] { y0 + .2f, y0 + .75f, y0 + 1.25f }) h.BoxC(new Vector3(sx < 0 ? .03f : -.03f, y, -.045f), new Vector3(.07f, .16f, .05f), .25f, true, true); h.Build("iron", vanDark, d.transform); return d; }
        v.doorL = Door(-1); v.doorR = Door(1); foreach (float sx in new[] { -1f, 1f }) RoomKind.Sign(g.transform, new Vector3(sx * (w + .03f), y0 + 1.16f, (z0 + z1) * .5f), 1.9f, .3f, "SILVERLINE SECURE", new Color(.95f, .86f, .55f), sx > 0 ? -90 : 90); Game.SetLayer(g, Game.LCar);
        var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, (1.55f + y1) * .5f, (z0 + z1) * .5f + .05f); bc.size = new Vector3(w * 1.94f, y1 - 1.55f, z1 - z0 - .12f);
        v.box = new GameObject("van doors") { layer = Game.LCar }; var t = v.box.AddComponent<BoxCollider>(); t.isTrigger = true; t.size = new Vector3(w * 1.9f, 1.7f, .34f); var vt = v.box.AddComponent<VaultTarget>(); vt.bullet = dm => VanHit(v, dm < 20 ? .5f : 1, false); vt.hit = p => VanHit(v, p, true);
    }
    static float vanShots; static void VanHit(VanState v, float k, bool boom)
    {
        if (v != van || v.blown || !v.car) return; if (!v.alerted) { v.alerted = true; vanShots = 0; G.RobHeat(2, "ARMOURED VAN ATTACKED", v.car.transform.position); G.hud.Say("Van driver", "We're taking fire! Move, move!"); if (v.car.ai) v.car.ai.Flee(); } if (boom) { if (k < 45) return; BlowDoors(v); return; }
        vanShots += k; v.hits = Mathf.FloorToInt(vanShots); Fx.Scrape(v.box.transform.position + Random.insideUnitSphere * .4f, -v.car.transform.forward, 5); if (v.hits >= 25) BlowDoors(v); else if (v.hits % 5 == 0) G.hud.Toast($"BACK DOORS {v.hits * 4} %", new Color(1, .85f, .5f));
    }
    public static void BlowDoors(VanState v)
    {
        if (v.blown || !v.car) return; v.blown = true; v.alerted = true; var t = v.car.transform; Vector3 at = t.TransformPoint(new Vector3(0, 1.3f, -v.car.halfLength)), back = -t.forward; Fx.Scrape(at, back, 22); for (int i = 0; i < 8; i++) Fx.Smoke(at + Random.insideUnitSphere * .5f, back * Random.Range(.5f, 2f), .9f, .35f, 2.2f); Fx.Light(at + back, new Color(1, .6f, .3f), 20, 9, .3f); Sfx.At(Sfx.CrashBig, at, 1, .85f, 120);
        foreach (var d in new[] { v.doorL, v.doorR }) if (d) { d.transform.SetParent(null, true); Game.SetLayer(d, Game.LRag); var r = d.AddComponent<Rigidbody>(); r.mass = 60; var c = d.AddComponent<BoxCollider>(); c.center = new Vector3(d == v.doorL ? .45f : -.45f, 1.5f, 0); c.size = new Vector3(.9f, 1.3f, .08f); r.linearVelocity = v.car.rb.linearVelocity * .5f + back * Random.Range(3f, 6f) + Vector3.up * 2.5f + t.right * (d == v.doorL ? -1.6f : 1.6f); r.angularVelocity = Random.insideUnitSphere * 4; Object.Destroy(d, 40); }
        Spill(v, 1); G.RobHeat(3, "ARMOURED VAN ROBBED", at); Bus.Emit("crime", "robbery:van"); if (v.car.ai) v.car.ai.parked = true;
    }
    static void Spill(VanState v, float share)
    {
        if (v.spilled || !v.car) return; v.spilled = true; int sum = (int)(v.cash * share / 100) * 100, n = 6; var t = v.car.transform; var from = t.TransformPoint(new Vector3(0, 1.2f, -v.car.halfLength - .5f)); for (int i = 0; i < n; i++) { int part = i == n - 1 ? sum - sum / n * (n - 1) : sum / n; LootBag.Throw(from + t.right * Random.Range(-.6f, .6f) + Vector3.up * (i * .12f), v.car.rb.linearVelocity * .25f - t.forward * Random.Range(1.5f, 4.5f) + t.right * Random.Range(-1.5f, 1.5f) + Vector3.up * Random.Range(1f, 3f), part, v.info); } v.info.pos = from; places.Remove(v.place);
    }
    static void GetOut(VanState v)
    {
        if (v.out_) return; v.out_ = true; v.alerted = true; var c = v.car; if (c.ai) c.ai.parked = true; bool drv = c.driver && !c.driverDead && !c.playerDriven; if (drv) { Object.Destroy(c.driver.gameObject); c.driver = null; } if (v.mate) Object.Destroy(v.mate.gameObject); if (c.dead) return; var t = c.transform; v.place.door = t.position; v.place.Out = t.right;
        for (int i = 0; i < 2; i++) { if (i == 0 && !drv) continue; float sd = i == 0 ? -1 : 1; var p = t.position + t.right * sd * (c.halfWidth + .75f) + t.forward * .4f; p.y = Physics.Raycast(p + Vector3.up * 2, Vector3.down, out var h, 5, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0; var a = RobActor.Spawn(v.place, RobActor.Role.Guard, p, t.eulerAngles.y); if (!a) continue; a.gun = i == 0 ? Gun.Shotgun : Gun.Smg; a.ped.hp = 140; a.Draw(a.gun); }
    }
}
public partial class Game { public int RobEdge() => HiddenEdge(PlayerPos, 130, 300); }

// Four rolling digits: stop each one on the number above it. Three mistakes and the machine calls for help.
public class HackJob : RobJob
{
    public readonly int[] code = new int[4]; public int at, misses; public float roll, left = 20, flash; float bad; static HackJob cur; public static HackJob Current => cur != null && !cur.over ? cur : null;
    public int Digit => (int)roll % 10; public float Speed => 2.7f + at * .75f;
    public HackJob(RobPlace p) : base(p) { for (int i = 0; i < 4; i++) code[i] = Random.Range(0, 10); roll = Random.Range(0, 10); cur = this; tone = new Color(.6f, .8f, 1f); }
    public override void Abort(string why) { over = true; }
    bool Hit(int d) { if (Digit == d) return true; float f = roll - Mathf.Floor(roll), w = .09f * Speed; return f < w && (Digit + 9) % 10 == d || 1 - f < w * .6f && (Digit + 1) % 10 == d; }
    public override void Tick(float dt)
    {
        roll = Mathf.Repeat(roll + dt * Speed, 10); left -= dt; flash = Mathf.MoveTowards(flash, 0, dt * 3); stage = "STOP EACH DIGIT ON THE NUMBER ABOVE IT"; hint = $"<b>E</b> stop      mistakes {misses} / 3"; timer = left; bar = at / 4f;
        if (!Robbery.OnFoot || (G.PlayerPos - place.pos).sqrMagnitude > 4.4f || G.hurtFlash > .6f) { over = true; return; }
        if (Robbery.EDown && age > .25f) { if (Hit(code[at])) { at++; flash = 1; Sfx.Play(Sfx.Click, .8f, 1.2f + at * .15f); if (at >= 4) { over = true; place.cooldown = Robbery.CLOSED; Robbery.Took(info, Robbery.Amount(place)); Robbery.Call(place, 5, 1, "CASH MACHINE HACKED"); Sfx.Play(Sfx.Jackpot, .5f); return; } roll = Mathf.Repeat(roll + Random.Range(2f, 6f), 10); } else { misses++; flash = -1; Sfx.Play(Sfx.Dry, .9f, .7f); } }
        if (misses >= 3 || left <= 0) { over = true; place.cooldown = 60; G.hud.Toast("LOCKED OUT", new Color(1, .45f, .4f)); Sfx.Play(Sfx.Chime, .6f, .5f); Robbery.Call(place, 4, 1, "CASH MACHINE TAMPERED WITH"); }
    }
}
