using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Flying with the real keys: a helicopter takes off, flies, turns, hovers and lands; a jet takes off from a road, banks,
// lights the afterburner and nose-dives into the ground: -autotest -fly
public partial class Game
{
    void FlyKeys(params Key[] k) { InputSystem.QueueStateEvent(vk, new KeyboardState(k)); }
    IEnumerator FlyTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); if (Application.isBatchMode) Application.targetFrameRate = 60;
        yield return new WaitForSeconds(2f); StartGame(); godMode = true; timeOfDay = 15; yield return new WaitForSeconds(9f); var p = player;
        Check("parked helicopters and jets are waiting", Flight.all.Count >= 1, $"{Flight.all.Count} parked, airport runways {Airport.runways.Count}");
        foreach (var f in Flight.all) Debug.Log($"[FLY] parked {f.kind} at {f.transform.position}, {(f.transform.position - p.transform.position).magnitude:0} m away");

        // ---------------------------------------------------------------- helicopter
        EasterEggs.Cheat("CHOPPER"); yield return null; Flight heli = null; foreach (var f in Flight.all) if (f.kind == Flight.Kind.Heli && (f.transform.position - p.transform.position).sqrMagnitude < 60 * 60) heli = f;
        Check("CHOPPER puts a helicopter next to you", heli); if (!heli) { FlyEnd(); yield break; }
        var hc = heli.car; rig.overrideOn = true; rig.ovFov = 50; rig.ovPos = hc.transform.position + hc.transform.forward * 9 + hc.transform.right * 6 + Vector3.up * 3.5f; rig.ovLook = hc.transform.position + Vector3.up * 1.4f; yield return null; yield return Shot("heli_parked"); rig.overrideOn = false;
        p.Teleport(hc.transform.position - hc.transform.right * 3.5f, hc.transform.eulerAngles.y + 90); yield return new WaitForSeconds(.4f); p.EnterCar(hc); yield return new WaitForSeconds(3f);
        Check("you get into the helicopter", p.car == hc && heli.Pilot); yield return Shot("heli_inside");
        FlyKeys(Key.Space); float t; for (t = 0; t < 5; t += Time.deltaTime) yield return null;
        Check("SPACE takes it up", heli.Airborne && heli.Altitude > 12, $"alt {heli.Altitude:0.0} rotor {heli.rotor:0.00}"); yield return Shot("heli_up");
        var a0 = hc.transform.position; FlyKeys(Key.W); for (t = 0; t < 5; t += Time.deltaTime) yield return null; var a1 = hc.transform.position; a1.y = a0.y;
        Check("W flies it forward", (a1 - a0).magnitude > 60, $"{(a1 - a0).magnitude:0} m, {hc.Kmh:0} km/h"); yield return Shot("heli_forward");
        float y0 = hc.transform.eulerAngles.y; FlyKeys(Key.D); for (t = 0; t < 2; t += Time.deltaTime) yield return null; Check("D turns it", Mathf.Abs(Mathf.DeltaAngle(y0, hc.transform.eulerAngles.y)) > 60, $"{Mathf.DeltaAngle(y0, hc.transform.eulerAngles.y):0} deg");
        FlyKeys(); for (t = 0; t < 4; t += Time.deltaTime) yield return null; Check("let go and it hovers", Mathf.Abs(hc.rb.linearVelocity.y) < 1.5f && hc.rb.linearVelocity.magnitude < 8, $"v {hc.rb.linearVelocity}");
        int land0 = Flight.landings, crash0 = Flight.crashes; FlyKeys(Key.LeftCtrl); for (t = 0; t < 25 && heli.Airborne; t += Time.deltaTime) yield return null; FlyKeys(); yield return new WaitForSeconds(1f);
        Check("CTRL brings it down to a soft landing", !heli.Airborne && Flight.landings > land0 && Flight.crashes == crash0 && !hc.dead, $"{t:0} s"); yield return Shot("heli_landed");
        FlyKeys(Key.F); yield return null; FlyKeys(); yield return new WaitForSeconds(2.5f); Check("F gets you out", !p.InCar);

        // ---------------------------------------------------------------- jet: only from the shop
        EasterEggs.Cheat("JETSET"); yield return null; int free = 0; foreach (var f in Flight.all) if (f.kind == Flight.Kind.Plane) free++;
        Check("no free jets: none parked and JETSET only points at the shop", free == 0, $"{free} jets");
        money = Store.JET_PRICE + 40000; int m0 = money; string why = null;
        Phone.Open("store"); yield return PhoneFrames(3); yield return new WaitForSeconds(.6f); yield return Shot("shop_cars");
        PhoneUI.Press("jet"); yield return PhoneFrames(3); Check("the jet has its own page in the shop", Phone.Page is JetPage); yield return new WaitForSeconds(.4f); yield return Shot("shop_jet");
        PhoneUI.Press("buy"); yield return PhoneFrames(2); PhoneUI.Press("buy"); yield return PhoneFrames(3); yield return new WaitForSeconds(.4f); yield return Shot("shop_bought"); Phone.Close(); yield return new WaitForSeconds(.5f);
        bool bought = Save.data.jet;
        Check("Easygone sells the Desert Wraith for $150,000,000", bought && m0 - money == Store.JET_PRICE, $"paid {m0 - money:N0}");
        var jet = Flight.owned ? Flight.owned.fly : null; Check("it is delivered to a long road near you", jet && (jet.transform.position - p.transform.position).magnitude < 2600, jet ? $"{(jet.transform.position - p.transform.position).magnitude:0} m away" : "none");
        Check("buying it twice is refused", !Store.BuyJet(out _)); if (!jet) { FlyEnd(); yield break; }
        var skin = jet.GetComponentsInChildren<MeshRenderer>(); int camo = 0; foreach (var r in skin) if (r.name == "Body" && r.sharedMaterial && r.sharedMaterial.mainTexture) camo++;
        Check("it is the modelled fighter with its painted skin", camo == 1 && HumanBody.Find(jet.transform, "Gear"), $"{skin.Length} parts");
        var jc = jet.car; foreach (var c in Car.all.ToArray()) if (c && c != jc && !c.fly && !c.playerDriven && (c.transform.position - jc.transform.position).sqrMagnitude < 500 * 500) { Car.all.Remove(c); Destroy(c.gameObject); }
        rig.overrideOn = true; rig.ovFov = 50; rig.ovPos = jc.transform.position + jc.transform.forward * 14 + jc.transform.right * 9 + Vector3.up * 3.5f; rig.ovLook = jc.transform.position + Vector3.up * 1.2f; yield return null; yield return Shot("jet_parked"); rig.overrideOn = false;
        p.Teleport(jc.transform.position - jc.transform.right * 3f, jc.transform.eulerAngles.y + 90); yield return new WaitForSeconds(.4f); p.EnterCar(jc); yield return new WaitForSeconds(3f);
        Check("you get into the jet", p.car == jc && jet.Pilot); int to0 = Flight.takeoffs;
        FlyKeys(Key.W); for (t = 0; t < 14 && jet.speed < 37; t += Time.deltaTime) yield return null; Check("W speeds it down the road", jet.speed >= 37, $"{jet.speed * 3.6f:0} km/h after {t:0.0} s");
        FlyKeys(Key.W, Key.Space); for (t = 0; t < 3 && !jet.Airborne; t += Time.deltaTime) yield return null; yield return new WaitForSeconds(1.2f); yield return Shot("jet_takeoff");
        for (t = 0; t < 2.5f; t += Time.deltaTime) yield return null; FlyKeys(Key.W); for (t = 0; t < 2.5f; t += Time.deltaTime) yield return null;
        Check("SPACE lifts it off and it climbs", Flight.takeoffs > to0 && jet.Airborne && jet.Altitude > 15, $"alt {jet.Altitude:0} speed {jet.speed * 3.6f:0} km/h"); yield return Shot("jet_flying");
        y0 = jc.transform.eulerAngles.y; FlyKeys(Key.W, Key.D); for (t = 0; t < 3; t += Time.deltaTime) yield return null; yield return Shot("jet_bank");
        Check("D banks it into a turn", Mathf.Abs(Mathf.DeltaAngle(y0, jc.transform.eulerAngles.y)) > 35 && jet.Airborne, $"{Mathf.DeltaAngle(y0, jc.transform.eulerAngles.y):0} deg, alt {jet.Altitude:0}");
        FlyKeys(Key.W, Key.LeftShift); for (t = 0; t < 4; t += Time.deltaTime) yield return null; Check("SHIFT lights the afterburner", jet.speed > 70, $"{jet.speed * 3.6f:0} km/h"); yield return Shot("jet_afterburner");
        crash0 = Flight.crashes; FlyKeys(Key.W, Key.LeftCtrl); for (t = 0; t < 30 && Flight.crashes == crash0; t += Time.deltaTime) yield return null; FlyKeys(); yield return new WaitForSeconds(.5f); yield return Shot("jet_crash");
        Check("a nose-dive into the ground ends in a fireball", Flight.crashes > crash0 && jc.dead, $"{t:0} s, top altitude {Flight.topAlt:0} m");
        yield return new WaitForSeconds(3f); FlyEnd();
    }
    void FlyEnd() { FlyKeys(); rig.overrideOn = false; Debug.Log($"[FLY] takeoffs {Flight.takeoffs} landings {Flight.landings} crashes {Flight.crashes}"); Debug.Log($"[FLY] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); Application.Quit(); }
}
