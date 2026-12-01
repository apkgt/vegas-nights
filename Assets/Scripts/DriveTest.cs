using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Automated driving test on a flat proving ground: run the app with -autotest -drive -shots <dir>.
public partial class Game
{
    static readonly WaitForFixedUpdate FU = new WaitForFixedUpdate();
    bool noRecycle;
    IEnumerator DriveTest()
    {
        noRecycle = true;         foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 13.2f; godMode = true; yield return new WaitForSeconds(.5f);
        var pad = new GameObject("Proving ground"); pad.transform.position = new Vector3(0, 600, 0); var pb = pad.AddComponent<BoxCollider>(); pb.size = new Vector3(3000, 4, 6000); pb.center = new Vector3(0, -2, 0);
        var vis = GameObject.CreatePrimitive(PrimitiveType.Plane); Destroy(vis.GetComponent<Collider>()); vis.transform.SetParent(pad.transform, false); vis.transform.localScale = new Vector3(60, 1, 60); vis.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(.2f, .2f, .21f), .12f);
        var types = new[] { CarType.Sedan, CarType.Sport, CarType.Suv, CarType.Police, CarType.Taxi, CarType.Pickup, CarType.Truck, CarType.Tank };
        var cars = new List<Car>(); for (int i = 0; i < types.Length; i++) { var c = Car.Spawn(types[i], new Vector3(-200 + i * 55, 600.1f, -2800), 0, new Color(.4f, .05f, .05f)); c.owned = true; cars.Add(c); }
        for (float t = 0; t < 2; t += Time.fixedDeltaTime) yield return FU;
        foreach (var c in cars) Debug.Log($"[DRIVE] {c.type} settles: y {c.transform.position.y - 600:0.000} speed {c.rb.linearVelocity.magnitude:0.000} tilt {Vector3.Angle(c.transform.up, Vector3.up):0.00}");
        // acceleration
        int n = cars.Count; var t100 = new float[n]; var t60 = new float[n]; var top = new float[n]; var maxG = new int[n]; var wheelie = new float[n]; float time = 0; var qm = new float[n]; var z0 = new float[n]; for (int i = 0; i < n; i++) z0[i] = cars[i].transform.position.z;
        while (time < 36) { time += Time.fixedDeltaTime; for (int i = 0; i < n; i++) { var c = cars[i]; c.handbrake = false; c.brakeHold = false; c.steer = Mathf.Clamp(-Mathf.DeltaAngle(0, c.transform.eulerAngles.y) * .04f, -1, 1); c.throttle = 1; float s = c.rb.linearVelocity.magnitude; if (t60[i] == 0 && s > 26.82f) t60[i] = time; if (t100[i] == 0 && s > 27.78f) t100[i] = time; if (qm[i] == 0 && c.transform.position.z - z0[i] > 402.3f) qm[i] = time; top[i] = Mathf.Max(top[i], s); maxG[i] = Mathf.Max(maxG[i], c.gear); wheelie[i] = Mathf.Max(wheelie[i], Vector3.Angle(c.transform.up, Vector3.up)); } yield return FU; }
        for (int i = 0; i < n; i++) Debug.Log($"[DRIVE] {types[i]} 0-60 mph {t60[i]:0.0} s, 0-100 km/h {t100[i]:0.0} s, quarter mile {qm[i]:0.0} s, top {top[i] * 3.6f:0} km/h, gears used {maxG[i]}, worst pitch/roll {wheelie[i]:0.0} deg");
        // braking from 100 km/h
        for (int i = 0; i < n; i++) { var c = cars[i]; c.transform.SetPositionAndRotation(new Vector3(-200 + i * 55, 600.05f, -2000), Quaternion.identity); c.rb.position = c.transform.position; c.rb.rotation = Quaternion.identity; c.rb.angularVelocity = Vector3.zero; c.rb.linearVelocity = Vector3.forward * Mathf.Min(top[i] * .95f, 27.78f); c.throttle = 0; c.steer = 0; }
        for (float t = 0; t < .5f; t += Time.fixedDeltaTime) yield return FU; var b0 = new float[n]; var v0 = new float[n]; var bd = new float[n]; var bt = new float[n]; for (int i = 0; i < n; i++) { b0[i] = cars[i].transform.position.z; v0[i] = cars[i].rb.linearVelocity.magnitude; }
        for (float t = 0; t < 9; t += Time.fixedDeltaTime) { for (int i = 0; i < n; i++) { var c = cars[i]; c.throttle = 0; c.brakeHold = true; if (bd[i] == 0 && c.rb.linearVelocity.magnitude < .25f) { bd[i] = c.transform.position.z - b0[i]; bt[i] = t; } } yield return FU; }
        for (int i = 0; i < n; i++) Debug.Log($"[DRIVE] {types[i]} brakes {v0[i] * 3.6f:0}-0 km/h in {bd[i]:0.0} m, {bt[i]:0.0} s ({(bd[i] > 0 ? v0[i] * v0[i] / (2 * bd[i]) / 9.81f : 0):0.00} g), yaw {Mathf.DeltaAngle(0, cars[i].transform.eulerAngles.y):0.0}, sideways {Mathf.Abs(cars[i].transform.position.x - (-200 + i * 55)):0.00} m");
        // skidpad: hold a speed, full lock ramped in
        for (int i = 0; i < n; i++) { var c = cars[i]; c.brakeHold = false; c.transform.SetPositionAndRotation(new Vector3(-1100 + i * 280, 600.05f, 0), Quaternion.identity); c.rb.position = c.transform.position; c.rb.rotation = Quaternion.identity; c.rb.angularVelocity = Vector3.zero; c.rb.linearVelocity = Vector3.forward * Mathf.Min(top[i] * .8f, 18); }
        var lat = new float[n]; var rollA = new float[n]; var beta = new float[n]; float cnt = 0;
        for (float t = 0; t < 9; t += Time.fixedDeltaTime) { for (int i = 0; i < n; i++) { var c = cars[i]; c.steer = Mathf.Clamp01(t * .5f) * .55f; float s = c.rb.linearVelocity.magnitude; c.throttle = s < Mathf.Min(top[i] * .8f, 18) ? .55f : 0; if (t > 4) { lat[i] += Mathf.Abs(s * c.rb.angularVelocity.y) / 9.81f; rollA[i] = Mathf.Max(rollA[i], Mathf.Abs(Mathf.DeltaAngle(0, c.transform.eulerAngles.z))); beta[i] = Mathf.Max(beta[i], Vector3.Angle(c.rb.linearVelocity, c.transform.forward)); } } if (t > 4) cnt++; yield return FU; }
        for (int i = 0; i < n; i++) Debug.Log($"[DRIVE] {types[i]} skidpad {lat[i] / cnt:0.00} g at {cars[i].rb.linearVelocity.magnitude * 3.6f:0} km/h, roll {rollA[i]:0.0} deg, slide angle {beta[i]:0.0} deg");
        // emergency lane change at 108 km/h, then a handbrake turn at 60 km/h
        foreach (bool hb in new[] { false, true })
        {
            for (int i = 0; i < n; i++) { var c = cars[i]; c.transform.SetPositionAndRotation(new Vector3(-1100 + i * 280, 600.05f, -800), Quaternion.identity); c.rb.position = c.transform.position; c.rb.rotation = Quaternion.identity; c.rb.angularVelocity = Vector3.zero; c.rb.linearVelocity = Vector3.forward * Mathf.Min(top[i] * .9f, hb ? 16.7f : 30); c.steer = 0; c.playerDriven = true; c.handbrake = false; }
            var wb = new float[n]; var wt = new float[n]; for (float t = 0; t < 5; t += Time.fixedDeltaTime) { for (int i = 0; i < n; i++) { var c = cars[i]; if (hb) { c.steer = t < 1.1f ? 1 : 0; c.handbrake = t > .15f && t < 1.1f; c.throttle = 0; } else { c.throttle = .3f; c.steer = t < .55f ? .8f : t < 1.1f ? -.8f : t < 1.4f ? .3f : 0; } wb[i] = Mathf.Max(wb[i], c.rb.linearVelocity.magnitude > 3 ? Vector3.Angle(c.rb.linearVelocity, c.transform.forward) : 0); wt[i] = Mathf.Max(wt[i], Vector3.Angle(c.transform.up, Vector3.up)); } yield return FU; }
            for (int i = 0; i < n; i++) { var c = cars[i]; c.handbrake = false; Debug.Log($"[DRIVE] {types[i]} {(hb ? "handbrake turn" : "lane change")}: worst slide {wb[i]:0} deg, worst tilt {wt[i]:0.0} deg, ends at {c.rb.linearVelocity.magnitude * 3.6f:0} km/h turned {Mathf.DeltaAngle(0, c.transform.eulerAngles.y):0} deg, upright {c.transform.up.y:0.00}"); c.playerDriven = false; }
        }
        // a drift photo
        { var c = cars[1]; c.playerDriven = true; c.transform.SetPositionAndRotation(new Vector3(0, 600.05f, -250), Quaternion.identity); c.rb.position = c.transform.position; c.rb.rotation = Quaternion.identity; c.rb.angularVelocity = Vector3.zero; c.rb.linearVelocity = Vector3.forward * 19; rig.overrideOn = true; for (float t = 0; t < 1.5f; t += Time.deltaTime) { c.steer = t < .9f ? 1 : -.3f; c.handbrake = t > .2f && t < .75f; c.throttle = t > .75f ? 1 : 0; rig.ovPos = c.transform.position + new Vector3(7, 2.2f, 5); rig.ovLook = c.transform.position + Vector3.up * .5f; yield return null; } yield return Shot("d01_drift"); c.playerDriven = false; c.throttle = 0; c.handbrake = true; }
        // crashes into a wall
        var wall = new GameObject("Wall"); wall.transform.position = new Vector3(0, 600, 60); var wb2 = wall.AddComponent<BoxCollider>(); wb2.size = new Vector3(240, 6, 2); wb2.center = new Vector3(0, 3, 0); var wv = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(wv.GetComponent<Collider>()); wv.transform.SetParent(wall.transform, false); wv.transform.localScale = new Vector3(240, 6, 2); wv.transform.localPosition = new Vector3(0, 3, 0); wv.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(.62f, .6f, .56f), .1f);
        foreach (var c in cars) { Car.all.Remove(c); Destroy(c.gameObject); } yield return null; int shot = 2;
        foreach (var (ty, kmh, off) in new[] { (CarType.Sedan, 35f, 0f), (CarType.Sedan, 65f, 0f), (CarType.Sport, 100f, 18f), (CarType.Suv, 80f, 0f), (CarType.Police, 120f, -12f), (CarType.Pickup, 70f, 25f) })
        {
            var c = Car.Spawn(ty, new Vector3(-60 + shot * 18, 600.05f, 30), off, new Color(.12f, .2f, .42f)); c.owned = true; yield return null; c.rb.linearVelocity = c.transform.forward * kmh / 3.6f; float h0 = c.health; Vector3 p0 = c.transform.position; rig.overrideOn = true; rig.ovPos = new Vector3(p0.x + 5.5f, 602.0f, 52); rig.ovLook = new Vector3(p0.x, 600.7f, 58); for (float t = 0; t < .3f; t += Time.deltaTime) yield return null;
            float wt = 0; while (wt < 2.5f && c.rb.linearVelocity.magnitude > kmh / 3.6f * .6f) { wt += Time.deltaTime; yield return null; } yield return new WaitForSeconds(.07f); yield return Shot($"d{shot:00}_crash_{ty}_{kmh:0}_moment"); for (float t = 0; t < 1.6f; t += Time.deltaTime) { rig.ovPos = c.transform.position + c.transform.right * 2.9f + c.transform.forward * 1.2f + Vector3.up * 2.1f; rig.ovLook = c.transform.position + c.transform.forward * 1.75f + Vector3.up * .6f; yield return null; } yield return Shot($"d{shot:00}_crash_{ty}_{kmh:0}_after");
            Debug.Log($"[DRIVE] {ty} into a wall at {kmh:0} km/h: health {h0:0}->{c.health:0}, dents {c.dmg.Dents}, loose panels {c.dmg.Loose}, windows {c.dmg.Broken}, crushed {c.dmg.Crush(0) * 100:0} cm, rebound {c.rb.linearVelocity.magnitude:0.0} m/s, upright {c.transform.up.y:0.00}"); shot++; c.handbrake = true;
        }
        // a bullet-riddled car, then one blown up
        { var c = Car.Spawn(CarType.Sedan, new Vector3(40, 600.05f, 0), 30, new Color(.6f, .6f, .62f)); c.owned = true; yield return new WaitForSeconds(.8f); for (int i = 0; i < 26; i++) { var from = c.transform.position + c.transform.right * 8 + Vector3.up * 1.3f; var to = c.transform.position + c.transform.forward * Random.Range(-1.8f, 1.8f) + Vector3.up * Random.Range(.35f, 1.35f); if (Physics.Raycast(from, to - from, out var hit, 20, 1 << LCar) && hit.rigidbody && hit.rigidbody.TryGetComponent<Car>(out var hc)) hc.Bullet(3, hit.point, false); } yield return new WaitForSeconds(.4f); rig.ovPos = c.transform.position + c.transform.right * 4.4f + Vector3.up * 1.6f + c.transform.forward * 1.5f; rig.ovLook = c.transform.position + Vector3.up * .6f; yield return null; yield return Shot("d20_shot_up"); Debug.Log($"[DRIVE] shot-up sedan: windows {c.dmg.Broken}, dents {c.dmg.Dents}"); c.Explode(); yield return new WaitForSeconds(.25f); rig.ovPos = c.transform.position + new Vector3(9, 3.5f, 9); rig.ovLook = c.transform.position + Vector3.up; yield return Shot("d21_explode"); yield return new WaitForSeconds(3.2f); rig.ovPos = c.transform.position + new Vector3(5, 2.4f, 5); rig.ovLook = c.transform.position + Vector3.up * .6f; yield return null; yield return Shot("d22_wreck"); }
        // city traffic
        noRecycle = false; rig.overrideOn = false; Destroy(pad); Destroy(wall); player.Teleport(World.spawn, World.spawnYaw); yield return new WaitForSeconds(6); float sum = 0, f0 = Time.frameCount, r0 = Time.realtimeSinceStartup; int ns = 0, flips = 0, air = 0; var seen = new HashSet<Car>(); var why = new Dictionary<string, int>(); Car.bump = (c, col) => { if (!c || !c.ai || c.ai.mode != CarAI.Mode.Traffic || col.relativeVelocity.magnitude < 3) return; var o = col.rigidbody ? col.rigidbody.GetComponent<Car>() : null; string k = o ? o.ai ? o.ai.edge == c.ai.edge ? "same road" : Vector3.Dot(o.transform.forward, c.transform.forward) < -.5f ? "head on" : Mathf.Abs(Vector3.Dot(o.transform.forward, c.transform.forward)) < .5f ? "crossing" : "merging" : "parked car" : Props.Is(col.collider) ? "prop" : "static " + col.collider.name.Split(' ')[0]; why.TryGetValue(k, out int q); why[k] = q + 1; };
        for (float t = 0; t < 45; t += Time.deltaTime) { foreach (var c in Car.all) { if (!c || !c.ai || c.ai.mode != CarAI.Mode.Traffic) continue; sum += Mathf.Abs(c.Speed); ns++; if (c.transform.up.y < .5f && seen.Add(c)) flips++; if (c.transform.position.y > 25) air++; } yield return null; }
        Car.bump = null; foreach (var kv in why) Debug.Log($"[DRIVE] city bumps over 3 m/s: {kv.Key} x{kv.Value}"); int hurt = 0; foreach (var c in Car.all) if (c && c.ai && c.health < 97) hurt++; Debug.Log($"[DRIVE] city: mean traffic speed {sum / Mathf.Max(1, ns):0.0} m/s, rolled over {flips}, crashed {hurt} of {Car.all.Count}, {(Time.frameCount - f0) / (Time.realtimeSinceStartup - r0):0} fps");
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }

    // ------------------------------------------------------------------ a look at buildings and streets: -autotest -look
    IEnumerator View(string name, Vector3 pos, Vector3 look, float hold = 1.3f) { rig.overrideOn = true; rig.ovPos = pos; rig.ovLook = look; player.Teleport(new Vector3(pos.x, World.CURB, pos.z), 0); yield return new WaitForSeconds(hold); rig.ovPos = pos; rig.ovLook = look; yield return Shot(name); Debug.Log($"[LOOK] {name}: walls {NearWalls.ActiveEdges} shops {NearWalls.ActiveShops} draws {Kit.Draws} instances {Kit.Instances} fps {1 / Mathf.Max(.001f, Time.smoothDeltaTime):0}"); }
    IEnumerator LookTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 13.6f; godMode = true; yield return new WaitForSeconds(1.5f); hud.gameObject.SetActive(false); player.body.gameObject.SetActive(false); var sp = World.spawn; var fw = Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward; var rt = Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.right;
        var spots = new List<(string n, Vector3 p, Vector3 l)>(); spots.Add(("street", sp + Vector3.up * 1.7f, sp + fw * 30 + Vector3.up * 3.5f)); spots.Add(("street_back", sp + Vector3.up * 1.7f, sp - fw * 30 + Vector3.up * 4f)); spots.Add(("street_low", sp + rt * 2 + Vector3.up * .8f, sp + fw * 12 + Vector3.up * 1.2f)); spots.Add(("aerial", sp + Vector3.up * 32 - fw * 40, sp + fw * 60));
        var done = new HashSet<int>(); var us = new List<World.ShopUnit>(World.shopUnits); us.RemoveAll(u => u.off); us.Sort((a, b) => D2(a.pos, sp).CompareTo(D2(b.pos, sp))); int sh = 0; foreach (var u in us) { if (!done.Add(u.kind)) continue; spots.Add(($"shop{u.kind:00}", u.pos + u.nrm * 7.5f + u.dir * 2.2f + Vector3.up * 1.75f, u.pos + Vector3.up * 1.95f)); if (++sh >= 12) break; }
        if (us.Count > 0) { var u = us[0]; spots.Add(("row", u.pos + u.nrm * 3.2f - u.dir * 9 + Vector3.up * 1.7f, u.pos + u.dir * 14 + Vector3.up * 3)); spots.Add(("inside", u.pos + u.nrm * 1.6f + Vector3.up * 1.6f, u.pos - u.nrm * 2 + Vector3.up * 1.4f)); }
        foreach (var set in new[] { new[] { 0, 3 }, new[] { 2, 5 }, new[] { 1, 4 }, new[] { 6, 7 }, new[] { 11, 15, 21, 25, 9 }, new[] { 22, 23, 24, 8, 26 }, new[] { 16, 18 }, new[] { 17 }, new[] { 13 } })
        {
            World.WallEdge best = null; float bd = 1e9f; foreach (var e in World.wallEdges) { if (System.Array.IndexOf(set, e.style) < 0 || e.cols < 4 || e.rows < 2 || e.y0 > 6) continue; var m = e.a + e.dir * e.len * .5f; float d = D2(m, sp); var o = m + e.nrm * 13; if (d < bd && !Physics.Linecast(new Vector3(o.x, 2, o.z), new Vector3(m.x, e.y0 + 2, m.z) + e.nrm * .6f, GroundMask)) { bd = d; best = e; } }
            if (best != null) { var m = best.a + best.dir * best.len * .5f; spots.Add(($"win_style{best.style:00}", m + best.nrm * 11 + best.dir * 5 - Vector3.up * best.y0 + Vector3.up * 1.8f, m + Vector3.up * 4.2f)); spots.Add(($"win_style{best.style:00}_close", m + best.nrm * 4.2f + best.dir * 1.6f + Vector3.up * 2.2f, m + Vector3.up * 2f)); }
        }
        foreach (var (n, p, l) in spots) yield return View("k_" + n, p, l); NearWalls.flat = true; foreach (var (n, p, l) in spots) if (n == "row" || n == "shop00" || n == "shop03") yield return View("f_" + n, p + (p - l).normalized * 6, l); NearWalls.flat = false; timeOfDay = 21.3f; yield return new WaitForSeconds(1.5f);
        foreach (var (n, p, l) in spots) if (n.StartsWith("street") || n == "row" || n.StartsWith("shop0") || n.StartsWith("win_style") && !n.EndsWith("close") || n == "aerial") yield return View("n_" + n, p, l, 1.1f);
        timeOfDay = 14; yield return new WaitForSeconds(1);
        // breaking things: run down whatever stands along the kerb
        noRecycle = true; hud.gameObject.SetActive(true); player.body.gameObject.SetActive(true); foreach (var (k, kmh) in new[] { ("street_lamp", 70f), ("fire_hydrant", 45f), ("trash_can", 40f), ("bench", 55f) })
        {
            if (!Props.Nearest(k, sp, out var at)) { Debug.Log("[LOOK] no " + k); continue; } player.Teleport(at + Vector3.up * .1f + new Vector3(6, 0, 6), 0); yield return new WaitForSeconds(.8f); var dir = World.FromRoad(at); var c = Car.Spawn(CarType.Sedan, at - dir * 7.5f + Vector3.up * .05f, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, new Color(.5f, .52f, .55f)); c.owned = true; foreach (var o in Car.all) if (o && o != c && D2(o.transform.position, at) < 18) { o.transform.position += Vector3.up * -60; if (o.rb) o.rb.isKinematic = true; } yield return null; float v0 = kmh / 3.6f; c.rb.linearVelocity = dir * v0; rig.overrideOn = true; int b0 = Props.Broken; for (float t = 0; t < 1.5f && Props.Broken == b0; t += Time.deltaTime) { c.throttle = .4f; rig.ovPos = at + Vector3.Cross(Vector3.up, dir) * 6 + dir * 2 + Vector3.up * 1.8f; rig.ovLook = at + Vector3.up * 1.4f; yield return null; }
            float v1 = c.rb.linearVelocity.magnitude; Debug.Log($"[LOOK] hit {k} at {kmh:0} km/h: broke {Props.Broken > b0}, speed {v0 * 3.6f:0} -> {v1 * 3.6f:0} km/h, dents {c.dmg.Dents}"); yield return new WaitForSeconds(.3f); yield return Shot($"b_{k}_1"); yield return new WaitForSeconds(.9f); c.brakeHold = true; yield return Shot($"b_{k}_2"); yield return new WaitForSeconds(.5f); Car.all.Remove(c); Destroy(c.gameObject);
        }
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }

    // ------------------------------------------------------------------ the cars from close up: -autotest -cars
    IEnumerator CarsTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); godMode = true; noRecycle = true; hud.gameObject.SetActive(false); player.body.gameObject.SetActive(false); timeOfDay = 15.6f; yield return new WaitForSeconds(1); rig.overrideOn = true;
        Vector3 at = World.heroPos + Quaternion.Euler(0, World.heroYaw, 0) * Vector3.forward * 9; foreach (var c in Car.all) if (c && c != heroCar && D2(c.transform.position, at) < 60) { c.transform.position += Vector3.down * 60; if (c.rb) c.rb.isKinematic = true; } if (heroCar) { heroCar.transform.position += Vector3.down * 60; heroCar.rb.isKinematic = true; }
        var cols = new[] { new Color(.05f, .16f, .38f), new Color(.62f, .03f, .03f), new Color(.82f, .82f, .80f), new Color(.06f, .06f, .07f), new Color(1f, .78f, .1f), new Color(.18f, .2f, .22f) }; int i = 0;
        foreach (var ty in new[] { CarType.Sedan, CarType.Sport, CarType.Suv, CarType.Police, CarType.Taxi, CarType.Pickup })
        {
            timeOfDay = 15.6f; var c = Car.Spawn(ty, at, World.heroYaw + 12, cols[i++]); c.owned = true; c.handbrake = true; c.SetDriver(HumanBody.Create(i % 2 == 0, Outfit.Random(), at, 0)); yield return new WaitForSeconds(1.1f); var t = c.transform; Debug.Log($"[CARS] {ty}: driver's head top at {t.InverseTransformPoint(c.driver.Bone("head").position).y + .2f:0.00} m"); float L = c.halfLength; IEnumerator S(string n, Vector3 p, Vector3 l, float fov = 60) { rig.ovPos = t.TransformPoint(p); rig.ovLook = t.TransformPoint(l); yield return new WaitForSeconds(.45f); yield return Shot(n); }
            yield return S($"v_{ty}_1", new Vector3(-2.7f, 1.25f, L + 2.6f), new Vector3(0, .55f, .3f)); yield return S($"v_{ty}_2", new Vector3(2.9f, 1.45f, -L - 2.5f), new Vector3(0, .6f, -.2f)); yield return S($"v_{ty}_3", new Vector3(-5.2f, 1.0f, 0), new Vector3(0, .6f, 0)); yield return S($"v_{ty}_4", new Vector3(-1.55f, .75f, L - .35f), new Vector3(-.75f, .45f, L - 1.4f)); yield return S($"v_{ty}_5", new Vector3(-2.1f, c.seat ? c.seat.localPosition.y + .75f : 1.35f, 1.3f), new Vector3(-.2f, c.seat ? c.seat.localPosition.y + .45f : .9f, -.1f)); yield return S($"v_{ty}_8", new Vector3(.1f, c.seat ? c.seat.localPosition.y + .85f : 1.4f, 2.0f), new Vector3(-.25f, c.seat ? c.seat.localPosition.y + .4f : .9f, -.2f));
            timeOfDay = 20.6f; c.playerDriven = true; yield return new WaitForSeconds(.9f); yield return S($"v_{ty}_6n", new Vector3(-2.9f, 1.2f, L + 3.0f), new Vector3(0, .55f, .3f)); c.throttle = -1; yield return S($"v_{ty}_7n", new Vector3(2.7f, 1.3f, -L - 2.6f), new Vector3(0, .6f, -.2f)); c.playerDriven = false; Debug.Log($"[CARS] {ty}: half length {c.halfLength:0.00} half width {c.halfWidth:0.00} y {t.position.y:0.000} box {c.box.center} {c.box.size} renderers {c.GetComponentsInChildren<Renderer>().Length}"); Car.all.Remove(c); Destroy(c.gameObject); yield return null;
        }
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }

    // ------------------------------------------------------------------ people from close up: -autotest -people
    IEnumerator PeopleTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); godMode = true; hud.gameObject.SetActive(false); timeOfDay = 9.8f; yield return new WaitForSeconds(1); rig.overrideOn = true; player.body.gameObject.SetActive(false); var ld = sun.transform.forward; ld.y = 0; ld.Normalize();
        var at = World.spawn + Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward * 7; var rt = Quaternion.LookRotation(-ld) * Vector3.right; var made = new List<HumanBody>(); var hero = HumanBody.Create(false, Outfit.Hero(), at - rt * 2.4f, 0); made.Add(hero);
        for (int v = 0; v < 4; v++) { var o = Outfit.Random(); o.style = v; made.Add(HumanBody.Create(PeopleLook.Female(v), o, at + rt * (-1.2f + v * 1.2f), 0)); } made.Add(HumanBody.Create(false, Outfit.Cop(), at + rt * 3.6f, 0)); foreach (var h in made) h.transform.rotation = Quaternion.LookRotation(-ld + rt * .25f);
        yield return new WaitForSeconds(1.2f); var mid = at + rt * .6f; rig.ovPos = mid - ld * 4.6f + Vector3.up * 1.35f; rig.ovLook = mid + Vector3.up * .95f; yield return new WaitForSeconds(.4f); yield return Shot("h_group");
        for (int i = 0; i < made.Count; i++)
        {
            var h = made[i]; var head = h.Bone("head"); var f = h.transform.forward; var r = h.transform.right; IEnumerator S(string n, Vector3 p, Vector3 l) { rig.ovPos = p; rig.ovLook = l; yield return new WaitForSeconds(.3f); yield return Shot(n); }
            yield return S($"h{i}_face", head.position + f * .62f + r * .22f + Vector3.up * .10f, head.position + Vector3.up * .085f); yield return S($"h{i}_body", h.transform.position + f * 2.1f + r * .7f + Vector3.up * 1.1f, h.transform.position + Vector3.up * .92f); yield return S($"h{i}_back", h.transform.position - f * 1.5f + r * 1.2f + Vector3.up * 1.4f, h.transform.position + Vector3.up * 1.15f);
        }
        { var h = made[1]; var hand = h.Bone("hand.R"); if (hand) { rig.ovPos = hand.position + h.transform.right * .45f + h.transform.forward * .25f + Vector3.up * .1f; rig.ovLook = hand.position; yield return new WaitForSeconds(.3f); yield return Shot("h1_hand"); } rig.ovPos = h.transform.position + h.transform.forward * .8f + Vector3.up * .35f; rig.ovLook = h.transform.position + Vector3.up * .08f; yield return new WaitForSeconds(.3f); yield return Shot("h1_shoes"); }
        timeOfDay = 19.2f; yield return new WaitForSeconds(1); rig.ovPos = mid - ld * 4.6f + Vector3.up * 1.35f; rig.ovLook = mid + Vector3.up * .95f; yield return Shot("h_group_dusk");
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }

    // ------------------------------------------------------------------ speed at each quality level: -autotest -perf
    public static double tCar, tProps, tWalls, tPed; public static int nCar;
    IEnumerator PerfTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); godMode = true; timeOfDay = 14f; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; yield return new WaitForSeconds(2);
        var sp = World.spawn; var us = new List<World.ShopUnit>(World.shopUnits); us.RemoveAll(u => u.off); us.Sort((a, b) => D2(a.pos, sp).CompareTo(D2(b.pos, sp))); var shop = us[0]; var res = Physics.Raycast(sp + Vector3.up, Vector3.down, out _) ? 0 : 0;
        var rec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, "Main Thread", 60); var tris = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count", 60); var batches = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count", 60);
        foreach (var lv in new[] { GfxLevel.Low, GfxLevel.Medium, GfxLevel.High, GfxLevel.Ultra })
        {
            Gfx.Set(lv); QualitySettings.vSyncCount = 0; yield return new WaitForSeconds(2);
            foreach (var (n, p, l) in new[] { ("strip", sp + Vector3.up * 1.7f, sp + Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward * 30 + Vector3.up * 4), ("shops", shop.pos + shop.nrm * 9 + Vector3.up * 1.7f, shop.pos + shop.dir * 10 + Vector3.up * 2.5f) })
            {
                player.Teleport(new Vector3(p.x, World.CURB, p.z), 0); rig.overrideOn = true; rig.ovPos = p; rig.ovLook = l; yield return new WaitForSeconds(2.5f); int f0 = Time.frameCount; float t0 = Time.realtimeSinceStartup; tCar = tProps = tWalls = tPed = 0; float worst = 0; while (Time.realtimeSinceStartup - t0 < 5) { worst = Mathf.Max(worst, Time.unscaledDeltaTime); yield return null; } float dt = Time.realtimeSinceStartup - t0; int fr = Time.frameCount - f0;
                Debug.Log($"[PERF] {lv} {n}: {fr / dt:0.0} fps, worst frame {worst * 1000:0} ms, main thread {(rec.Valid ? rec.LastValue / 1e6 : 0):0.0} ms, car physics {tCar * 1000 / fr:0.00} ms, props {tProps * 1000 / fr:0.00} ms, walls {tWalls * 1000 / fr:0.00} ms, draws {Kit.Draws} instances {Kit.Instances}, triangles {(tris.Valid ? tris.LastValue / 1000 : 0)}k, setpass {(batches.Valid ? batches.LastValue : 0)}");
            }
        }
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
}
