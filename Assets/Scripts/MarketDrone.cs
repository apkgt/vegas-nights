using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Everything that comes through the air: the delivery drones of Silver State Arms (a box on a cable, it opens by itself), the express drone
// of Neap (a box with a parachute) and the runner who comes when no drone can fly to you.
public static class MarketDrone
{
    static Game G => Game.I; static readonly List<DroneRun> runs = new List<DroneRun>(); static readonly List<ChuteRun> chutes = new List<ChuteRun>(); static readonly List<RunnerRun> runners = new List<RunnerRun>(); static Material hull, dark, rotor, red, white, cable, silk, silk2; public static int Landed, Runners; public static bool walk;      // walk: the automated test wants the runner
    public static bool Busy => runs.Exists(r => !r.down) || runners.Count > 0; public static float Eta { get { foreach (var r in runs) if (!r.down) return r.Eta; foreach (var r in runners) return r.Eta; return -1; } }
    public static void Reset() { foreach (var r in runs) r.Remove(); runs.Clear(); foreach (var c in chutes) c.Remove(); chutes.Clear(); foreach (var r in runners) r.Remove(); runners.Clear(); }
    public static IEnumerable<Arms.Item> Under { get { foreach (var r in runs) if (!r.given) foreach (var i in r.load) yield return i; foreach (var r in runners) if (!r.given) foreach (var i in r.load) yield return i; } }
    public static void Tick(float dt)
    {
        for (int i = runs.Count - 1; i >= 0; i--) if (!runs[i].Tick(dt)) { runs[i].Remove(); runs.RemoveAt(i); } for (int i = chutes.Count - 1; i >= 0; i--) if (!chutes[i].Tick(dt)) { chutes[i].Remove(); chutes.RemoveAt(i); } for (int i = runners.Count - 1; i >= 0; i--) if (!runners[i].Tick(dt)) { runners[i].Remove(); runners.RemoveAt(i); }
    }
    public static (string text, Action act) Use() { foreach (var c in chutes) if (c.Ready && MarketWorld.D2(c.At, G.PlayerPos) < 2 && Mathf.Abs(c.At.y - G.PlayerPos.y) < 2) return ($"Press <b>E</b> to open the box", c.Open); return (null, null); }
    static readonly List<(Vector3 pos, Color c)> waiting = new List<(Vector3, Color)>(); public static List<(Vector3 pos, Color c)> Waiting { get { waiting.Clear(); foreach (var r in runs) if (r.down && !r.given) waiting.Add((r.At, new Color(.75f, .85f, 1))); foreach (var c in chutes) if (c.Ready && !c.taken) waiting.Add((c.At, PhoneMarket.TEAL)); foreach (var d in MarketWorld.drops) if (d.box) waiting.Add((d.At, PhoneMarket.TEAL)); foreach (var d in MarketWorld.deals) if (d.unit == null && !d.over && d.Man) waiting.Add((d.Man.Pos, PhoneMarket.TEAL)); return waiting; } }

    // ------------------------------------------------------------------ where it can come down
    public static bool Sky(Vector3 p, float h = 45) => !Physics.Raycast(p + Vector3.up * .6f, Vector3.up, h, Game.GroundMask, QueryTriggerInteraction.Ignore);
    public static bool Spot(out Vector3 at, float min = 1.7f)
    {
        var c = G.player.InCar ? G.player.car : null; var o = G.PlayerPos; float y0 = G.rig.yaw; for (int ring = 0; ring < 4; ring++) for (int i = 0; i < 8; i++)
            {
                float a = (y0 + new[] { 20, -20, 60, -60, 110, -110, 160, -160 }[i]) * Mathf.Deg2Rad, r = (c ? c.halfLength * .55f + 1.5f : min) + ring * 2.2f; var q = o + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r; if (!Physics.Raycast(q + Vector3.up * 1.6f, Vector3.down, out var h, 5, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(h.point.y - o.y) > 1.6f || h.normal.y < .85f || World.Lake(h.point) || !Sky(h.point)) continue; if (Physics.CheckBox(h.point + Vector3.up * .5f, new Vector3(.4f, .35f, .4f), Quaternion.identity, Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp, QueryTriggerInteraction.Ignore)) continue; if (Physics.Linecast(o + Vector3.up * 1.2f, h.point + Vector3.up * .8f, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; at = h.point; return true;
            }
        at = o; return false;
    }
    // a way through the air to a point over the spot
    public static Vector3 From(Vector3 over, float dist) { var f = G.cam.transform.forward; f.y = 0; f = f.sqrMagnitude > .01f ? f.normalized : Vector3.forward; foreach (float a in new[] { 150f, -150, 110, -110, 180, 70, -70, 35, -35, 0 }) { var q = over + Quaternion.AngleAxis(a, Vector3.up) * f * dist + Vector3.up * 16; if (!Physics.Linecast(q, over + Vector3.up * 2, Game.GroundMask, QueryTriggerInteraction.Ignore)) return q; } return over + Vector3.up * 70; }

    // ------------------------------------------------------------------ the quick shop
    public static void Quick(List<Arms.Item> load) { foreach (var r in runs) if (!r.down && r.Takes) { r.load.AddRange(load); return; } foreach (var r in runners) if (!r.given) { r.load.AddRange(load); return; } if (!walk && !Homes.Indoors && Spot(out var at)) runs.Add(new DroneRun(load, at)); else runners.Add(new RunnerRun(load)); }
    public static bool Express(Market.Order o) { if (Homes.Indoors || !Spot(out var at, 3.4f)) { o.line = "No sky above you. Step outside."; return false; } chutes.Add(new ChuteRun(o, at)); return true; }

    // ------------------------------------------------------------------ models
    static void Mats0() { if (hull) return; hull = Mats.Lit(new Color(.72f, .74f, .77f), .6f, .3f); dark = Mats.Lit(new Color(.04f, .04f, .045f), .4f); rotor = Mats.Additive(new Color(.5f, .55f, .6f, .10f)); red = Mats.Emissive(new Color(.3f, .02f, .02f), new Color(3, .15f, .1f), .5f); white = Mats.Emissive(new Color(.3f, .3f, .3f), new Color(1.6f, 2f, 2.6f), .5f); cable = Mats.Lit(new Color(.03f, .03f, .03f), .2f); silk = Mats.Double(new Color(.07f, .09f, .10f), .1f); silk2 = Mats.Double(new Color(.10f, .55f, .47f), .1f); }
    public static GameObject Drone(bool market)
    {
        Mats0(); var g = new GameObject("drone"); var t = g.transform; var a = new MB(); a.BoxC(new Vector3(0, 0, 0), new Vector3(.46f, .13f, .62f), .25f, true, true); a.BoxC(new Vector3(0, .085f, -.04f), new Vector3(.30f, .05f, .40f)); a.Build("hull", market ? dark : hull, t); var b = new MB(); for (int i = 0; i < 4; i++) { float x = i % 2 == 0 ? -1 : 1, z = i < 2 ? -1 : 1; b.BoxR(new Vector3(x * .36f, .02f, z * .40f), new Vector3(.40f, .035f, .05f), Quaternion.Euler(0, x * z > 0 ? -42 : 42, 0)); b.Cyl(new Vector3(x * .52f, .01f, z * .56f), .045f, .04f, .09f, 10); b.BoxC(new Vector3(x * .16f, -.15f, z * .20f), new Vector3(.02f, .18f, .02f)); } foreach (float x in new[] { -.16f, .16f }) b.BoxC(new Vector3(x, -.24f, 0), new Vector3(.025f, .025f, .54f)); b.Build("arms", dark, t); var l = new MB(); l.BoxC(new Vector3(0, .01f, .315f), new Vector3(.22f, .03f, .01f)); l.Build("front", white, t, false); var r = new MB(); r.BoxC(new Vector3(0, .01f, -.315f), new Vector3(.22f, .03f, .01f)); r.Build("rear", red, t, false); if (!market) { var s = new MB(); foreach (float x in new[] { -.232f, .232f }) s.BoxC(new Vector3(x, 0, 0), new Vector3(.004f, .05f, .5f)); s.Build("stripe", red, t, false); }
        for (int i = 0; i < 4; i++) { float x = i % 2 == 0 ? -1 : 1, z = i < 2 ? -1 : 1; var d = new MB(); d.Cyl(Vector3.zero, .27f, .27f, .004f, 22); var o = d.Build("rotor", rotor, t, false); o.transform.localPosition = new Vector3(x * .52f, .105f, z * .56f); var bl = new MB(); bl.BoxC(Vector3.zero, new Vector3(.52f, .008f, .035f)); bl.Build("blade", dark, o.transform, false); } var li = new GameObject("lamp").AddComponent<Light>(); li.transform.SetParent(t, false); li.transform.localPosition = new Vector3(0, -.3f, .2f); li.type = LightType.Spot; li.spotAngle = 55; li.range = 16; li.intensity = 6; li.transform.localRotation = Quaternion.Euler(90, 0, 0); li.shadows = LightShadows.None; li.color = market ? new Color(.5f, 1, .85f) : new Color(.9f, .95f, 1);
        Game.SetLayer(g, Game.LFx); var hum = Sfx.Loop(g, Sfx.Rotor, .30f, 70); if (hum) hum.pitch = 2.1f; return g;
    }
    public static void Spin(GameObject g, float dt) { foreach (Transform c in g.transform) if (c.name == "rotor") c.localRotation *= Quaternion.Euler(0, dt * 2300, 0); }
    public static LineRenderer Cable() { Mats0(); var l = new GameObject("cable").AddComponent<LineRenderer>(); l.sharedMaterial = cable; l.positionCount = 2; l.widthMultiplier = .012f; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.gameObject.layer = Game.LFx; return l; }
    public static GameObject Chute(Transform parent)
    {
        Mats0(); var g = new GameObject("chute"); g.transform.SetParent(parent, false); const int S = 16, R = 5; Vector3 P(int i, int j) { float a = i * Mathf.PI * 2 / S, e = Mathf.Lerp(.12f, Mathf.PI / 2, j / (float)R); return new Vector3(Mathf.Cos(a) * Mathf.Cos(e) * 1.15f, 2.1f + Mathf.Sin(e) * .8f, Mathf.Sin(a) * Mathf.Cos(e) * 1.15f); } var m = new MB[] { new MB(), new MB() }; for (int j = 0; j < R; j++) for (int i = 0; i < S; i++) m[i / 2 % 2].Quad(P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j)); MarketProps.Soft(m[0], "silk", silk, g.transform, true); MarketProps.Soft(m[1], "silk", silk2, g.transform, true); for (int i = 0; i < 4; i++) { float a = (i + .5f) * Mathf.PI / 2; var l = Cable(); l.transform.SetParent(g.transform, false); l.useWorldSpace = false; l.SetPosition(0, new Vector3(0, .24f, 0)); l.SetPosition(1, new Vector3(Mathf.Cos(a) * 1.12f, 2.2f, Mathf.Sin(a) * 1.12f)); } return g;
    }
}

// Comes in, lowers a box on a cable beside you, flies off. The box opens when you walk up to it.
public class DroneRun
{
    static Game G => Game.I; public readonly List<Arms.Item> load; public bool down, given; GameObject drone; MarketCase box; LineRenderer line; Vector3 spot, from, vel; float t, flyT, hang = 1.1f, openT, waitT; int phase; const float H = 7.2f; bool told; Vector3 home;
    public Vector3 At => box ? box.transform.position : spot; public bool Takes => phase < 2; public float Eta => phase == 0 ? Mathf.Max(1, 2.4f - t + 5) : phase == 1 ? 3 : 2;
    public DroneRun(List<Arms.Item> l, Vector3 s) { load = new List<Arms.Item>(l); spot = s; }
    public bool Tick(float dt)
    {
        t += dt; if (phase == 0) { if (t < 2.2f) return true; if (!MarketDrone.Spot(out var s)) s = spot; spot = s; from = MarketDrone.From(spot + Vector3.up * H, 46); drone = MarketDrone.Drone(false); drone.transform.position = from; box = MarketCase.Make(MarketCase.Kind.Parcel, new Color(.8f, .9f, 1)); line = MarketDrone.Cable(); phase = 1; flyT = 0; }
        if (drone) MarketDrone.Spin(drone, dt); var over = spot + Vector3.up * H; var dp = drone ? drone.transform.position : over;
        switch (phase)
        {
            case 1:
                // you may have walked on
                if (MarketWorld.D2(G.PlayerPos, spot) > (G.player.InCar ? 9 : 6) && MarketDrone.Spot(out var ns)) { spot = ns; over = spot + Vector3.up * H; } flyT += dt; { var d = over - dp; float m = d.magnitude; float sp = Mathf.Clamp(m * 1.5f, 1.5f, 22); vel = Vector3.Lerp(vel, d.normalized * sp, 1 - Mathf.Exp(-dt * 4)); dp += vel * dt; Pose(dp, vel); bool still = !G.player.InCar || G.player.car.rb.linearVelocity.magnitude < 4; if (m < .6f && still || flyT > 26) phase = 2; if (flyT > 9 && m > 30) { dp = over + Vector3.up * 25; drone.transform.position = dp; } } break;
            case 2: Pose(Vector3.Lerp(dp, over, 1 - Mathf.Exp(-dt * 5)), Vector3.zero); hang = Mathf.MoveTowards(hang, H - .02f, dt * 4.6f); if (hang >= H - .03f) { phase = 3; down = true; MarketDrone.Landed++; box.transform.SetPositionAndRotation(spot + Vector3.up * .01f, Quaternion.Euler(0, G.rig.yaw + 180, 0)); Sfx.At(Sfx.Fall, spot, .5f, 1.4f, 25); if (line) Object.Destroy(line.gameObject); vel = Vector3.up * 2; home = from + Vector3.up * 20; } break;
            default:
                if (drone) { var d = home - dp; vel = Vector3.Lerp(vel, (d.normalized + Vector3.up * .25f) * 24, 1 - Mathf.Exp(-dt * 1.4f)); Pose(dp + vel * dt, vel); if (d.magnitude < 6 || (dp - spot).magnitude > 90) Object.Destroy(drone); } break;
        }
        if (!down && box && drone) { var q = drone.transform.position + Vector3.down * hang; box.transform.SetPositionAndRotation(q + new Vector3(Mathf.Sin(t * 2.3f), 0, Mathf.Cos(t * 1.9f)) * (.02f * hang), Quaternion.Euler(0, drone.transform.eulerAngles.y, 0)); if (line) { line.SetPosition(0, drone.transform.position + Vector3.down * .08f); line.SetPosition(1, box.transform.position + Vector3.up * box.size.y); } }
        if (!down) return true; waitT += dt; float far = MarketWorld.D2(G.PlayerPos, At); bool near = far < (G.player.InCar ? G.player.car.halfLength + 2.2f : 2.1f) && Mathf.Abs(G.PlayerPos.y - At.y) < 2.5f && !G.busy && (!G.player.InCar || G.player.car.rb.linearVelocity.magnitude < 3); if (near && openT <= 0) { openT = .01f; box.open = true; } if (openT > 0) { openT += dt; if (openT > .5f && !given) { given = true; Fx.Light(At + Vector3.up * .5f, new Color(.8f, .9f, 1), 1.5f, 4, .4f); Arms.Open(load, At); } return openT < 5 || drone; }
        if (!told && far > 30) { told = true; Arms.Tell("Your box is on the ground, " + Hud.Dist(far) + " behind you."); } if (waitT > 200 || far > 600) { given = true; foreach (var i in load) Store.Refund(i.paid, i.name); Arms.Tell("Nobody opened the box. Your money is back."); return false; } return true;
    }
    void Pose(Vector3 p, Vector3 v) { var f = v; f.y = 0; var tr = drone.transform; tr.position = p; if (f.sqrMagnitude > 1) tr.rotation = Quaternion.Slerp(tr.rotation, Quaternion.LookRotation(f) * Quaternion.Euler(Mathf.Clamp(f.magnitude * 1.1f, 0, 18), 0, 0), 1 - Mathf.Exp(-Time.deltaTime * 4)); else tr.rotation = Quaternion.Slerp(tr.rotation, Quaternion.Euler(0, tr.eulerAngles.y, 0), 1 - Mathf.Exp(-Time.deltaTime * 3)); }
    public void Remove() { if (drone) Object.Destroy(drone); if (box) Object.Destroy(box.gameObject); if (line) Object.Destroy(line.gameObject); }
}

// Neap's express: passes overhead, lets go of a box, the parachute opens.
public class ChuteRun
{
    static Game G => Game.I; readonly Market.Order o; readonly Market.Ware w; GameObject drone, chute; MarketCase box; Vector3 spot, from, to; float t, waitT, openT; int phase; public bool taken; bool itemOn; const float H = 30;
    public Vector3 At => box ? box.transform.position : spot; public bool Ready => phase == 3 && !taken;
    public ChuteRun(Market.Order ord, Vector3 s) { o = ord; w = o.Ware; spot = s; o.line = "The drone is in the air"; }
    public bool Tick(float dt)
    {
        t += dt; switch (phase)
        {
            case 0: if (t < 4) return true; { if (MarketDrone.Spot(out var s, 3.4f)) spot = s; var d = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward; from = spot - d * 75 + Vector3.up * (H + 12); to = spot + d * 110 + Vector3.up * (H + 26); drone = MarketDrone.Drone(true); drone.transform.position = from; box = MarketCase.Make(MarketCase.Kind.Parcel, PhoneMarket.TEAL); box.Fill(w.Model); phase = 1; t = 0; } return true;
            case 1: { float k = t / 4.2f; var p = Vector3.Lerp(from, spot + Vector3.up * H, k); Fly(p, spot + Vector3.up * H - from, dt); box.transform.position = p + Vector3.down * .45f; if (k < 1) return true; phase = 2; t = 0; chute = MarketDrone.Chute(box.transform); chute.transform.localScale = new Vector3(.15f, .4f, .15f); Sfx.At(Sfx.AirPop, p, 1, .8f, 90); o.line = "Look up"; return true; }
            case 2:
                {
                    if (drone) { var p = drone.transform.position; Fly(p + (to - p).normalized * dt * 20, to - p, dt); if (t > 6) Object.Destroy(drone); } float open = Mathf.Clamp01(t * 1.6f); chute.transform.localScale = new Vector3(Mathf.Lerp(.15f, 1, open), Mathf.Lerp(.4f, 1, open), Mathf.Lerp(.15f, 1, open)); var b = box.transform; float v = Mathf.Lerp(13, 5.2f, open); if (MarketWorld.D2(G.PlayerPos, spot) > 14 && b.position.y > spot.y + 8 && MarketDrone.Spot(out var ns, 3.4f)) spot = ns; var q = Vector3.MoveTowards(new Vector3(b.position.x, 0, b.position.z), new Vector3(spot.x, 0, spot.z), dt * 5); float sw = Mathf.Sin(t * 1.6f); b.position = new Vector3(q.x, b.position.y - v * dt, q.z); b.rotation = Quaternion.Euler(sw * 7, b.eulerAngles.y + dt * 12, Mathf.Cos(t * 1.3f) * 6); if (b.position.y > spot.y + .02f) return true;
                    b.position = spot + Vector3.up * .01f; b.rotation = Quaternion.Euler(0, G.rig.yaw + 180, 0); Object.Destroy(chute, 2.5f); chute.AddComponent<ChuteFall>(); chute.transform.SetParent(null, true); Sfx.At(Sfx.Fall, spot, .8f, 1.1f, 40); Fx.Dust(spot, Vector3.up * .4f, .6f, .3f); phase = 3; t = 0; o.here = true; o.line = "It is on the ground"; Market.Tell(w.name + " is down. Open it before somebody else does."); return true;
                }
            default:
                if (drone) Object.Destroy(drone, 1); if (!taken) { waitT += dt; if (waitT > 240 || MarketWorld.D2(G.PlayerPos, spot) > 700) { Market.Fail(o, "Somebody else opened the box"); Store.Refund(o.price / 2, o.name); return false; } return true; } openT += dt; if (openT > .5f && !itemOn) { itemOn = true; var g = box.Take(); if (g) { g.SetActive(true); var a = g.transform.position; MarketFly.Go(g, () => a, () => MarketHands.On(G.player.body).Right, .45f, () => { w.Give(); Market.Done(o); }); } else { w.Give(); Market.Done(o); } } return openT < 6;
        }
    }
    void Fly(Vector3 p, Vector3 d, float dt) { MarketDrone.Spin(drone, dt); d.y = 0; drone.transform.SetPositionAndRotation(p, Quaternion.LookRotation(d.sqrMagnitude > .01f ? d : Vector3.forward) * Quaternion.Euler(14, 0, 0)); }
    public void Open() { if (taken) return; taken = true; openT = 0; if (box) box.open = true; BodyPose.On(G.player.body).Set(BodyPose.P.Give, 1); }
    public void Remove() { if (drone) Object.Destroy(drone); if (chute) Object.Destroy(chute); if (box) Object.Destroy(box.gameObject); if (o.Live && o.express) { Store.Refund(o.price, o.name); Market.Fail(o, "The drone was lost"); } }
}
public class ChuteFall : MonoBehaviour { float t; void Update() { t += Time.deltaTime; transform.localScale = new Vector3(1 + t * .25f, Mathf.Max(.05f, 1 - t * .55f), 1 + t * .25f); transform.position += new Vector3(.35f, 0, .2f) * Time.deltaTime; } }

// Where no drone can fly somebody brings it on foot, fast.
public class RunnerRun
{
    static Game G => Game.I; public readonly List<Arms.Item> load; public bool given; ServiceCrew man; MarketCase box; readonly MarketFeet feet = new MarketFeet(); float t, at = -1, lost; int phase; public float Eta => Mathf.Max(2, 18 - t); public RunnerRun(List<Arms.Item> l) { load = new List<Arms.Item>(l); }
    Vector3 Door(out bool inside) { inside = Homes.Indoors && Homes.At != null && !Homes.At.owned; if (Homes.Indoors && Homes.At != null) { var d = Homes.At.door != Vector3.zero ? Homes.At.door : Homes.At.pos; return ServiceCrew.Floor(d); } return G.PlayerPos; }
    public bool Tick(float dt)
    {
        t += dt; if (phase == 0)
        {
            if (t < 3) return true; var to = Door(out _); if (!Npcs.HiddenAny(to, 14, 34, out var p, out float y) && !Npcs.HiddenAny(to, 20, 60, out p, out y)) { if (t < 14) return true; Give(); return false; } var o = Outfit.Random(); o.pooled = false; o.shirt = PhoneUI.Hex("c9ccd2"); o.pants = PhoneUI.Hex("22324f"); man = ServiceCrew.Make(p, y, o, Random.value < .4f); if (!man) { Give(); return false; } box = MarketCase.Make(MarketCase.Kind.Parcel, Color.white); var h = MarketHands.On(man.body); h.box = box; h.Set(MarketHands.M.Show); MarketDrone.Runners++; phase = 1; return true;
        }
        if (phase == 1)
        {
            if (!man || !man.Ok || man.Hurt) { given = true; foreach (var i in load) Store.Refund(i.paid, i.name); Arms.Tell("Something happened to our runner. Your money is back."); return false; } var to = Door(out _); bool home = Homes.Indoors; float d = MarketWorld.D2(man.Pos, G.PlayerPos); bool car = G.player.InCar; if (car) to = Services.DoorSpot(G.player.car, 0); feet.Go(man, to, d > 5 ? 5.2f : 3, car ? 1.2f : 1.6f, dt); bool there = MarketWorld.D2(man.Pos, to) < (car ? 1.8f : 2.1f); if (home && there) { lost += dt; man.Halt(G.PlayerPos); if (lost > 1 && at < 0) { at = 0; G.hud.Say("Runner", Market.Pick(Market.OUTSIDE)); } if (d > 4 && lost < 40) return true; } if (!there && t < 55) return true; if (t >= 55 && d > 8) { Give(); phase = 2; at = 0; return true; } man.Halt(G.PlayerPos); box.open = true; at = 0; phase = 2; G.hud.Say("Runner", Market.Pick(Market.RUNNER)); return true;
        }
        at += dt; if (!given && at > .7f) { if (!G.player.InCar) BodyPose.On(G.player.body).Set(BodyPose.P.Give, 1); Give(); } if (at > 2.4f) { if (man && man.Ok) { var b = box; var h = MarketHands.On(man.body); if (b) { b.open = false; h.Set(MarketHands.M.Carry); man.ped.gameObject.AddComponent<MarketKeep>().box = b; box = null; } man.Release(); man = null; } return false; } return true;
    }
    void Give() { if (given) return; given = true; Arms.Open(load, G.PlayerPos); }
    public void Remove() { if (man) Object.Destroy(man.gameObject); if (box) Object.Destroy(box.gameObject); }
}
