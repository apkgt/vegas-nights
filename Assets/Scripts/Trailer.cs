using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

// Films the advert: runs the game through a list of shots and writes every frame as a picture (no HUD), always 30 frames a second of
// game time however long a frame takes. Run the app with -autotest -trailer -shots <dir>; Tools/make_ad.py cuts the pictures together.
public partial class Game
{
    RenderTexture adRT; Texture2D adTex; static Vector3 Hand(float t, float a) => new Vector3(Mathf.PerlinNoise(t * 1.3f, 3) - .5f, Mathf.PerlinNoise(7, t * 1.1f) - .5f, Mathf.PerlinNoise(t * .9f, t * .4f) - .5f) * a;
    IEnumerator Film(string id, float sec, System.Action<float, float> move, float fov = 50, int w = 1920, int h = 1080, int still = -1, int warm = 8)
    {
        if (!adRT || adRT.width != w || adRT.height != h) { if (adRT) adRT.Release(); adRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); adTex = new Texture2D(w, h, TextureFormat.RGB24, false); }
        if (still < 0 && File.Exists(Path.Combine(shotDir, id + "_0040.jpg"))) { Debug.Log("[AD] have " + id); yield break; }      // filmed before
        if (move != null) { rig.overrideOn = true; rig.ovFov = fov; } cam.targetTexture = adRT; Time.captureFramerate = 30; int n = still >= 0 ? still + 1 : Mathf.RoundToInt(sec * 30);
        for (int i = -warm; i < n; i++)
        {
            float t = Mathf.Max(0, i) / 30f; move?.Invoke(t, sec > 0 ? t / sec : 0); yield return new WaitForEndOfFrame();
            if (i >= 0 && (still < 0 || i == still)) { RenderTexture.active = adRT; adTex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false); RenderTexture.active = null; File.WriteAllBytes(Path.Combine(shotDir, still >= 0 ? id + ".jpg" : $"{id}_{i:0000}.jpg"), adTex.EncodeToJPG(still >= 0 ? 98 : 84)); }
            yield return null;
        }
        Time.captureFramerate = 0; cam.targetTexture = null; rig.ovFov = 60; Debug.Log($"[AD] {id} {n} frames, peds {Ped.all.Count} cars {Car.all.Count}");
    }
    // clips taken while another test runs: which of its pictures, under which name, how long
    static System.Collections.Generic.Dictionary<string, (string id, float sec)> adClips;
    void FilmOn()
    {
        adClips = new System.Collections.Generic.Dictionary<string, (string, float)> {
            ["sv01_taxi_coming"] = ("taxia", 2.6f), ["sv02_taxi_waiting"] = ("taxib", 1.6f), ["sv05_riding_side"] = ("taxic", 2.6f), ["sv10_ambulance_coming"] = ("amba", 2f), ["sv12_treating"] = ("ambb", 2.6f), ["sv20_firetruck_coming"] = ("firea", 2.2f), ["sv22_hoses"] = ("fireb", 2.6f), ["sv32_police_fight"] = ("helpa", 2.2f),
            ["r03_hands_up"] = ("marta", 2.4f), ["r13_casino_cage"] = ("casinoa", 2f), ["r14_casino_guards"] = ("casinob", 2.2f), ["r16_jeweller_inside"] = ("jewela", 2f), ["r20_bank_front"] = ("banka", 2f), ["r21_bank_lobby"] = ("bankb", 2f), ["r23_bank_control"] = ("bankc", 2.6f), ["r24_drill"] = ("bankd", 2.8f), ["r25_vault_open"] = ("banke", 2f), ["r27_grabbing"] = ("bankf", 2.6f), ["r28_getaway"] = ("bankg", 2f), ["r42_van_open"] = ("vana", 2.6f), ["r50_gun_store"] = ("gunsa", 2.2f), ["r53_carbine"] = ("gunsb", 2f),
            ["f02_face_to_face"] = ("talka", 2.4f), ["f04_following"] = ("frienda", 2.4f), ["f05_in_the_car"] = ("friendb", 2.2f), ["f08_friend_fights"] = ("friendc", 2.2f), ["f07_enemy"] = ("enemya", 2f), ["f11_date_hello"] = ("datea", 2.4f), ["f12_lake_walk"] = ("dateb", 2.8f), ["f14_kiss"] = ("datec", 2.4f),
            ["p02_in_hand"] = ("phonea", 2.4f), ["p22_at_the_ear"] = ("phoneb", 2.2f), ["p44_selfie"] = ("phonec", 2.4f),
            ["v02_mothership"] = ("shipa", 3f), ["v12_beam"] = ("beama", 3f), ["v16_ship_down0"] = ("shipb", 2.6f), ["v16_ship_down2"] = ("shipc", 2.6f), ["v08_alien_shot"] = ("aliena", 1.4f), ["v10_saucer_falling"] = ("saucera", 2.2f) };
        Options.RayTracing = true; CityRays.Apply(); Options.Gore = 0; pickupBeam.color = Color.clear; pickupBeam.SetColor("_BaseColor", Color.clear);
    }
    IEnumerator FilmShot(string name, System.Func<Vector3> pos, System.Func<Vector3> look)
    {
        var (id, sec) = adClips[name]; bool o = rig.overrideOn; var q = rig.ovPos; var l = rig.ovLook;
        if (pos != null) yield return Film(id, sec, (t, u) => { rig.ovPos = pos() + Hand(t, .06f); rig.ovLook = look(); }, 46, warm: 3);
        else if (o) { var fw = (l - q).normalized; var side = Vector3.Cross(Vector3.up, fw); yield return Film(id, sec, (t, u) => { rig.ovPos = q + side * Mathf.Lerp(-.25f, .25f, u) + fw * Mathf.Lerp(0, .4f, u) + Hand(t, .04f); rig.ovLook = l; }, 52, warm: 3); }
        else yield return Film(id, sec, null, 60, warm: 3);
        rig.overrideOn = o; rig.ovPos = q; rig.ovLook = l;
    }
    void ClearRoad(Vector3 p, float r, Car keep) { foreach (var o in Car.all.ToArray()) if (o && o != keep && !o.owned && D2(o.transform.position, p) < r) { Car.all.Remove(o); Destroy(o.gameObject); } }
    void PutCar(Car c, Vector3 p, float yaw) { c.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0)); c.rb.position = p; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = Vector3.zero; c.rb.angularVelocity = Vector3.zero; }
    int adEdge; void KeepLane(Car c, float v)
    {
        var E = World.edges[adEdge]; var q = c.transform.position; float t = Vector3.Dot(q - E.pa, E.dir), at = t + 9 + Mathf.Max(0, c.Speed) * .42f; Vector3 aim = E.pa + E.right * E.LaneOffset(0) + E.dir * Mathf.Min(at, E.len);
        if (at > E.len) { int n = Onward(adEdge); if (n >= 0) { var N = World.edges[n]; aim = N.pa + N.right * N.LaneOffset(0) + N.dir * Mathf.Min(at - E.len, N.len); if (t > E.len - .5f) adEdge = n; } }
        var to = aim - q; to.y = 0; c.steer = Mathf.Clamp(Vector3.SignedAngle(c.transform.forward, to, Vector3.up) / 20f, -1, 1); c.throttle = c.Speed < v ? 1 : 0;
    }
    int Onward(int e) { var E = World.edges[e]; int best = -1; float bd = .86f; foreach (int n in World.outEdges[E.b]) { var N = World.edges[n]; float d = Vector3.Dot(N.dir, E.dir); if (N.traffic && N.lanes > 0 && d > bd) { bd = d; best = n; } } return best; }
    // the longest straight piece of a big road near the start
    int StraightRoad(out float run)
    {
        int best = -1; run = 0; for (int i = 0; i < World.edges.Count; i++) { var E = World.edges[i]; if (!E.traffic || E.cls > 3 || E.lanes < 2 || E.pa.y > .6f || E.pb.y > .6f || D2(E.pa, World.spawn) > 700) continue; float L = E.len; int e = i; var d0 = E.dir; for (int k = 0; k < 30; k++) { int n = Onward(e); if (n < 0 || Vector3.Dot(World.edges[n].dir, d0) < .985f || World.edges[n].pb.y > .6f) break; e = n; L += World.edges[n].len; if (L > 520) break; } if (L > run) { run = L; best = i; } }
        return best;
    }
    IEnumerator TrailerTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); Options.RayTracing = true; CityRays.Apply(); StartGame(); godMode = true; hud.gameObject.SetActive(true); yield return new WaitForSeconds(3); var p = player; var f = Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward; var r = Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.right; string only = null; var args = System.Environment.GetCommandLineArgs(); int oi = System.Array.IndexOf(args, "-only"); if (oi >= 0 && oi + 1 < args.Length) only = args[oi + 1]; bool On(string id) => only == null || only.Contains(id);
        // the road next to the start, straight
        pickupBeam.color = Color.clear; pickupBeam.SetColor("_BaseColor", Color.clear); int re = StraightRoad(out float run); if (re < 0) re = World.NearestEdge(World.heroPos, 300, true, 3, out _, out _); var E = World.edges[re]; Debug.Log($"[AD] road {E.name} straight for {run:0} m"); Vector3 lane = E.At(12) + E.right * E.LaneOffset(0); float laneYaw = Quaternion.LookRotation(E.dir).eulerAngles.y;
        // an open crossing near the start, no trees in the way
        Vector3 open = World.spawn, od = f; { float bd = 1e9f; foreach (var q in World.edges) { float dd = D2(q.pb, World.spawn); if (q.sig >= 0 && q.lanes >= 2 && q.traffic && dd < bd) { bd = dd; open = q.pb + q.dir * 13; od = q.dir; } } } var os = Vector3.Cross(Vector3.up, od); float oyaw = Quaternion.LookRotation(od).eulerAngles.y; Options.Gore = 0; Debug.Log($"[AD] crossing {open}");
        // 1 the Strip from the air, at night
        if (On("city")) { timeOfDay = 18.35f; yield return new WaitForSeconds(4); var a = World.spawn + new Vector3(-350, 260, -650); var b = World.spawn + new Vector3(-285, 232, -545); var look = World.spawn + new Vector3(150, 30, 900); yield return Film("city", 3.4f, (t, u) => { rig.ovPos = Vector3.Lerp(a, b, u) + Hand(t, .5f); rig.ovLook = look; }, 52, warm: 30); }
        if (On("street")) { int se = World.NearestEdge(World.heroPos, 200, true, 3, out float st, out _); if (se >= 0) { var S = World.edges[se]; timeOfDay = 18.12f; p.Teleport(World.spawn, World.spawnYaw); yield return new WaitForSeconds(3); var s0 = S.At(Mathf.Max(0, st - 30)) + S.right * S.LaneOffset(0) + Vector3.up * 1.25f; yield return Film("street", 3, (t, u) => { rig.ovPos = s0 + S.dir * t * 9 + Hand(t, .05f); rig.ovLook = rig.ovPos + S.dir * 20 + Vector3.up * 2.6f; }, 60, warm: 20); } }
        if (On("lake") && World.NearestArea(2, World.spawn, 3000, out var sh, out var ce)) { timeOfDay = 17.5f; var ld = ce - sh; ld.y = 0; ld.Normalize(); var ls = Vector3.Cross(Vector3.up, ld); yield return new WaitForSeconds(3); yield return Film("lakeb", 3, (t, u) => { rig.ovPos = sh + ld * 22 + ls * Mathf.Lerp(-6, 6, u) + Vector3.up * 1.5f; rig.ovLook = sh + ld * 120 + Vector3.up * 14; }, 62, warm: 30); }
        if (On("sphere") && World.sphereR > 0) { timeOfDay = 19.2f; var sc = World.sphereCentre; yield return new WaitForSeconds(3); yield return Film("sphere", 3, (t, u) => { rig.ovPos = sc + Quaternion.Euler(0, Mathf.Lerp(-10, 14, u), 0) * new Vector3(-250, 60, -260); rig.ovLook = sc + Vector3.up * 12; }, 50, warm: 30); }
        if (On("wheel") && World.ferris) { timeOfDay = 18.5f; var wc = World.ferris.position; yield return new WaitForSeconds(3); yield return Film("wheel", 2.6f, (t, u) => { rig.ovPos = wc + Quaternion.Euler(0, Mathf.Lerp(40, 58, u), 0) * new Vector3(0, 10, -210); rig.ovLook = wc; }, 52, warm: 30); }
        if (On("desert")) { timeOfDay = 17.55f; var dq = new Vector3(World.BX + 220, 0, 0); dq.y = World.GroundH(dq.x, dq.z) + 3; yield return new WaitForSeconds(2); yield return Film("desert", 2.6f, (t, u) => { rig.ovPos = dq + new Vector3(0, 0, t * 4); rig.ovLook = dq + new Vector3(200, 0, 160); }, 58, warm: 30); }
        // 2 the player walks towards the camera, golden hour
        if (On("hero")) { timeOfDay = 16.6f; p.Teleport(World.spawn, World.spawnYaw); yield return new WaitForSeconds(3); p.ctlMove = f * .55f; yield return new WaitForSeconds(.8f); yield return Film("hero", 3, (t, u) => { p.ctlMove = f * .55f; var hd = p.transform.position + Vector3.up * 1.62f; rig.ovPos = hd + PF * Mathf.Lerp(2.1f, 1.25f, u) + PR * .42f + Vector3.up * -.02f + Hand(t, .05f); rig.ovLook = hd + Vector3.down * Mathf.Lerp(.18f, .03f, u) + PR * -.08f; }, 38); p.ctlMove = Vector3.zero; }
        // 3 the red sports car, sunset
        if (On("drive"))
        {
            timeOfDay = 16.9f; var c = heroCar; adEdge = re; ClearRoad(lane, 320, c); PutCar(c, lane + Vector3.up * .4f, laneYaw); p.Teleport(lane + E.right * 3, laneYaw); yield return new WaitForSeconds(1.5f); p.EnterCar(c); autoDrive = true; c.handbrake = false; for (float t = 0; t < 1.8f; t += Time.deltaTime) { KeepLane(c, 45); yield return null; } ClearRoad(c.transform.position, 260, c);
            yield return Film("drive1", 2.6f, (t, u) => { KeepLane(c, 45); rig.ovPos = c.transform.position + c.transform.right * Mathf.Lerp(4.6f, 3.4f, u) + c.transform.forward * Mathf.Lerp(3.2f, 1.2f, u) + Vector3.up * .55f + Hand(t * 2, .10f); rig.ovLook = c.transform.position + c.transform.forward * .5f + Vector3.up * .45f; }, 48);
            yield return Film("drive2", 2.2f, (t, u) => { KeepLane(c, 45); rig.ovPos = c.transform.position - c.transform.forward * Mathf.Lerp(5.4f, 6.4f, u) + Vector3.up * 1.05f + Hand(t * 2, .14f); rig.ovLook = c.transform.position + c.transform.forward * 6 + Vector3.up * .9f; }, 58);
            c.throttle = 0; c.brakeHold = true; yield return new WaitForSeconds(2.5f); c.brakeHold = false; autoDrive = false; p.ExitCar(true); ClearWanted();
        }
        // 4 the rare one: thrusters and flight
        if (On("road"))
        {
            timeOfDay = 17.3f; var rc = RareCar.car; adEdge = re; PutCar(rc, lane + Vector3.up * .4f, laneYaw); ClearRoad(lane, 260, rc); p.Teleport(lane + E.right * 3, laneYaw); yield return new WaitForSeconds(2); p.EnterCar(rc); autoDrive = true; rc.handbrake = false; yield return new WaitForSeconds(.6f);
            yield return Film("road1", 2.4f, (t, u) => { KeepLane(rc, t > .4f ? 90 : 0); rc.thr.boost = t > .4f; rig.ovPos = rc.transform.position - rc.transform.forward * Mathf.Lerp(4.2f, 5.6f, u) + rc.transform.right * Mathf.Lerp(2.4f, .6f, u) + Vector3.up * .75f + Hand(t * 2, .12f); rig.ovLook = rc.transform.position + rc.transform.forward * 1.5f + Vector3.up * .55f; }, 55);
            PutCar(rc, lane + Vector3.up * .4f, laneYaw); rc.thr.boost = false; rc.throttle = 0; yield return new WaitForSeconds(.8f); for (float t = 0; t < 1.1f; t += Time.deltaTime) { rc.thr.lift = true; yield return null; }
            yield return Film("road2", 3.2f, (t, u) => { rc.thr.lift = true; rc.thr.boost = t > .9f; rc.throttle = t > .9f ? .5f : 0; rc.steer = t > 1.8f ? .4f : 0; float a = Mathf.Lerp(-25, 60, u) * Mathf.Deg2Rad; rig.ovPos = rc.transform.position + rc.transform.right * (Mathf.Cos(a) * 7.5f) + rc.transform.forward * (Mathf.Sin(a) * 7.5f) + Vector3.down * Mathf.Lerp(1.4f, .2f, u); rig.ovLook = rc.transform.position + Vector3.up * .3f; }, 52);
            rc.thr.lift = rc.thr.boost = false; rc.throttle = rc.steer = 0; autoDrive = false; yield return new WaitForSeconds(3); if (p.InCar) p.ExitCar(true); ClearWanted();
        }
        // 5 the cab you called
        if (On("taxi"))
        {
            timeOfDay = 17.6f; p.Teleport(World.spawn, World.spawnYaw); yield return new WaitForSeconds(3); Services.Call("taxi"); Car cab = null; for (float t = 0; t < 90 && !cab; t += Time.deltaTime) { foreach (var x in Car.all) if (x && x.ai && x.ai.mode == CarAI.Mode.Goto && D2(x.transform.position, PlayerPos) < 42) cab = x; yield return null; }
            Debug.Log("[AD] cab " + (cab ? D2(cab.transform.position, PlayerPos).ToString("0") : "never came")); if (cab) yield return Film("taxi", 3.2f, (t, u) => { var m = (cab.transform.position + p.transform.position) / 2; var d = cab.transform.position - p.transform.position; d.y = 0; d.Normalize(); rig.ovPos = p.transform.position - d * 2.7f + Vector3.Cross(Vector3.up, d) * 1.0f + Vector3.up * 1.55f + Hand(t, .06f); rig.ovLook = Vector3.Lerp(p.transform.position + Vector3.up * 1.3f, cab.transform.position + Vector3.up * .8f, .72f); }, 46); Services.Clear();
        }
        // 6 a firefight and an explosion
        if (On("war"))
        {
            timeOfDay = 15.8f; p.Teleport(open, oyaw); ClearRoad(open, 60, null); for (int g = 1; g < 7; g++) p.Give((Gun)g, 300); p.Select(Gun.Rifle); yield return new WaitForSeconds(2); ClearRoad(open, 60, null); p.ctlAim = true; p.ctlAt = open + od * 40 + Vector3.up * 1.4f; yield return new WaitForSeconds(1);
            yield return Film("war1", 1.8f, (t, u) => { p.ctlAim = true; p.ctlFire = t > .25f; rig.ovPos = p.transform.position - od * Mathf.Lerp(1.5f, 1.2f, u) - os * 1.25f + Vector3.up * 1.55f + Hand(t * 3, .08f); rig.ovLook = p.transform.position + od * 3.2f + Vector3.up * 1.42f; }, 46); p.ctlFire = false;
            var w1 = Car.Spawn(CarType.Sedan, open + od * 15 + os * 2.5f + Vector3.up * .5f, oyaw + 70, new Color(.8f, .8f, .82f)); var w2 = Car.Spawn(CarType.Suv, open + od * 21 - os * 3.5f + Vector3.up * .5f, oyaw - 40, new Color(.1f, .12f, .18f)); yield return new WaitForSeconds(1.5f); bool b1 = false, b2 = false;
            yield return Film("war2", 2.6f, (t, u) => { if (t > .35f && !b1) { b1 = true; Combat.Explode(w1.transform.position + Vector3.up * .3f, 7, 260, true); } if (t > 1.05f && !b2) { b2 = true; Combat.Explode(w2.transform.position + Vector3.up * .3f, 7, 260, true); } rig.ovPos = p.transform.position - od * 2.6f + os * 1.0f + Vector3.up * 1.35f + Hand(t * 4, b1 ? .22f * Mathf.Max(0, 1.6f - t) : .04f); rig.ovLook = p.transform.position + od * 12 + Vector3.up * 1.9f; }, 54); p.ctlAim = false; p.ctlAt = null; ClearWanted(); p.Select(Gun.Fists);
        }
        // 7 the police: in a car down the road with sirens behind, then the helicopter
        if (On("cops"))
        {
            timeOfDay = 17.75f; var c = heroCar; adEdge = re; ClearRoad(lane, 320, c); PutCar(c, lane + Vector3.up * .4f, laneYaw); p.Teleport(lane + E.right * 3, laneYaw); yield return new WaitForSeconds(1.5f); p.EnterCar(c); autoDrive = true; c.handbrake = false;
            var chase = new System.Collections.Generic.List<Car>(); for (int i = 0; i < 4; i++) { var pc = Car.Spawn(i == 2 ? CarType.Suv : CarType.Sedan, lane - E.dir * (10 + i * 8) + E.right * ((i % 2) * 3.4f) + Vector3.up * .4f, laneYaw, i % 2 == 0 ? Color.white : Color.black, true); pc.SetSiren(true); pc.handbrake = false; chase.Add(pc); }
            yield return new WaitForSeconds(1f); for (float t = 0; t < 2.4f; t += Time.deltaTime) { KeepLane(c, 30); foreach (var pc in chase) if (pc) { pc.throttle = pc.Speed < 31 ? 1 : 0; pc.steer = Mathf.Clamp(Vector3.SignedAngle(pc.transform.forward, E.dir, Vector3.up) / 20f, -1, 1); } yield return null; }
            for (int i = 0; i < chase.Count; i++) { var pc = chase[i]; if (!pc) continue; var q = c.transform.position - c.transform.forward * (8.5f + i * 6.5f) + c.transform.right * (i % 2 == 0 ? -1.2f : 2.4f) + Vector3.up * .1f; pc.transform.SetPositionAndRotation(q, c.transform.rotation); pc.rb.position = q; pc.rb.rotation = c.transform.rotation; pc.rb.linearVelocity = c.rb.linearVelocity; }
            yield return Film("copsb", 2.8f, (t, u) => { health = 100; KeepLane(c, 30); foreach (var pc in chase) if (pc) { pc.throttle = pc.Speed < 32 ? 1 : 0; pc.steer = Mathf.Clamp(Vector3.SignedAngle(pc.transform.forward, E.dir, Vector3.up) / 20f, -1, 1); } rig.ovPos = c.transform.position + c.transform.forward * Mathf.Lerp(6.2f, 7.4f, u) - c.transform.right * Mathf.Lerp(1.8f, 3.2f, u) + Vector3.up * Mathf.Lerp(.8f, 1.5f, u) + Hand(t * 2, .14f); rig.ovLook = c.transform.position - c.transform.forward * 6 + Vector3.up * .7f; }, 46);
            c.throttle = 0; c.brakeHold = true; foreach (var pc in chase) if (pc) { Car.all.Remove(pc); Destroy(pc.gameObject); } yield return new WaitForSeconds(2); c.brakeHold = false; autoDrive = false; p.ExitCar(true); ClearWanted();
            p.Teleport(open, oyaw); ClearRoad(open, 50, null); yield return new WaitForSeconds(1); SetStars(4); Helicopter he = null; for (float t = 0; t < 26 && !(he && D2(he.transform.position, PlayerPos) < 60); t += Time.deltaTime) { Seen(); health = 100; foreach (var x in Helicopter.all) if (x && !x.dead) he = x; yield return null; }
            if (he) yield return Film("helib", 1.8f, (t, u) => { Seen(); health = 100; var d = he.transform.position - PlayerPos; d.y = 0; d.Normalize(); var hf = he.transform.forward; hf.y = 0; hf.Normalize(); rig.ovPos = he.transform.position + hf * Mathf.Lerp(15, 12, u) + Vector3.Cross(Vector3.up, hf) * 7 + Vector3.up * 1.5f + Hand(t * 2, .3f); rig.ovLook = he.transform.position + Vector3.down * 1.5f; }, 52); ClearWanted(); yield return new WaitForSeconds(2);
        }
        // 7b five stars: the army
        if (On("army"))
        {
            timeOfDay = 16.9f; p.Teleport(open, oyaw); ClearRoad(open, 60, null); yield return new WaitForSeconds(1.5f); SetStars(5); Car tank = null; for (float t = 0; t < 30 && !(tank && D2(tank.transform.position, PlayerPos) < 55); t += Time.deltaTime) { Seen(); health = 100; foreach (var c in police) if (c && c.tracked) tank = c; yield return null; }
            if (tank) yield return Film("army", 2.6f, (t, u) => { Seen(); health = 100; if (!tank) return; var d = tank.transform.position - PlayerPos; d.y = 0; d.Normalize(); rig.ovPos = p.transform.position - d * 2.9f + Vector3.Cross(Vector3.up, d) * 1.1f + Vector3.up * 1.5f + Hand(t * 3, .1f); rig.ovLook = Vector3.Lerp(p.transform.position + Vector3.up * 1.3f, tank.transform.position + Vector3.up * 1.2f, .8f); }, 48); Debug.Log("[AD] tank " + (bool)tank); ClearWanted(); yield return new WaitForSeconds(2);
        }
        // 8 six stars
        if (On("ufo"))
        {
            Saucer.noBeam = true; timeOfDay = 18.05f; p.Teleport(open, oyaw); ClearRoad(open, 50, null); yield return new WaitForSeconds(1.5f); SetStars(6); for (float t = 0; t < 15; t += Time.deltaTime) { Seen(); health = 100; yield return null; } var ship = Aliens.ship;
            if (ship) yield return Film("ufo1", 3.2f, (t, u) => { Seen(); health = 100; var d = ship.transform.position - PlayerPos; d.y = 0; d.Normalize(); var s = Vector3.Cross(Vector3.up, d); rig.ovPos = PlayerPos - d * Mathf.Lerp(150, 120, u) + s * 40 + Vector3.up * Mathf.Lerp(9, 16, u); rig.ovLook = ship.transform.position + Vector3.down * 40; }, 60);
            Saucer sc = null; foreach (var x in Aliens.saucers) if (x && !x.dead) { sc = x; break; } if (sc) yield return Film("ufo2", 1.8f, (t, u) => { Seen(); health = 100; if (!sc) return; rig.ovPos = sc.transform.position + Quaternion.Euler(0, 40 + u * 25, 0) * sc.transform.forward * 18 + Vector3.down * 4; rig.ovLook = sc.transform.position; }, 50);
            Ped al = null; foreach (var x in Aliens.foot) if (x && !x.Dead) { al = x; break; } if (al) yield return Film("ufo3", 1.8f, (t, u) => { Seen(); health = 100; if (!al) return; rig.ovPos = al.transform.position + al.transform.forward * Mathf.Lerp(2.6f, 1.7f, u) + al.transform.right * .5f + Vector3.up * 1.5f; rig.ovLook = al.transform.position + Vector3.up * 1.42f; }, 42);
            if (ship) yield return Film("ufo5", 2.6f, (t, u) => { Seen(); health = 100; var d = ship.transform.position - PlayerPos; d.y = 0; d.Normalize(); p.transform.rotation = Quaternion.LookRotation(d); rig.ovPos = p.transform.position + Vector3.Cross(Vector3.up, d) * 5.5f - d * 2 + Vector3.up * Mathf.Lerp(1.2f, 2.2f, u) + Hand(t * 3, .2f); rig.ovLook = p.transform.position + d * 4 + Vector3.up * 1.6f; }, 58);
            // the poster
            if (ship) { if (heroCar) PutCar(heroCar, p.transform.position + (ship.transform.position - PlayerPos).normalized * 4, 0); yield return new WaitForSeconds(1); var d0 = ship.transform.position - PlayerPos; d0.y = 0; d0.Normalize(); var sd = Vector3.Cross(Vector3.up, d0); if (heroCar) { PutCar(heroCar, p.transform.position + d0 * 2.2f - sd * 2.4f + Vector3.up * .3f, Quaternion.LookRotation(-d0 * .4f - sd).eulerAngles.y); } yield return new WaitForSeconds(1.2f); System.Action<float, float> still = (t, u) => { Seen(); health = 100; p.transform.rotation = Quaternion.LookRotation(d0); rig.ovPos = p.transform.position - d0 * 3.4f + sd * .9f + Vector3.up * .85f; rig.ovLook = p.transform.position + d0 * 20 + Vector3.up * 7.2f; }; yield return Film("poster_wide", 1, still, 58, 2560, 1440, 20); yield return Film("poster_tall", 1, (t, u) => { still(t, u); rig.ovPos = p.transform.position - d0 * 4.6f + sd * .4f + Vector3.up * .8f; rig.ovLook = p.transform.position + d0 * 20 + Vector3.up * 8.2f; }, 74, 1440, 2160, 20); }
            ClearWanted();
        }
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.5f); Application.Quit();
    }
}
