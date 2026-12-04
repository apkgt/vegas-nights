using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// THIRTY turns up, kills people on foot, takes a car and drives at them: -autotest -rampage
public partial class Game
{
    IEnumerator RampageTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); if (Application.isBatchMode) Application.targetFrameRate = 60; yield return new WaitForSeconds(2f); StartGame(); godMode = true; yield return new WaitForSeconds(4f);
        Rampage.ignoreYou = true; Rampage.Test(); float t = 0;
        while (!Rampage.man && t < 10) { t += Time.deltaTime; yield return null; }
        var m = Rampage.man; Check("THIRTY is in the game", m); if (!m) { End(); yield break; }
        Check("his body moves with the motion clips", m.body.mover != null);
        yield return new WaitForSeconds(.5f); var hd = m.body.Bone("head");
        if (hd) { rig.overrideOn = true; rig.ovFov = 30; rig.ovPos = hd.position + m.transform.forward * 1.6f + Vector3.up * .05f; rig.ovLook = hd.position; yield return null; yield return Shot("rampage_face"); rig.ovPos = m.transform.position + m.transform.forward * 3.8f + Vector3.up * 1.2f; rig.ovLook = m.transform.position + Vector3.up * .95f; rig.ovFov = 45; yield return null; yield return Shot("rampage_body"); }
        int k0 = Rampage.kills, n = 0; float shotAt = 1;
        for (t = 0; t < 50 && m && !m.Dead; t += Time.deltaTime) { Follow(m); if (t > shotAt && n < 6) { shotAt = t + 7; yield return Shot("rampage_" + n++); } yield return null; }
        Check("he kills people on foot", Rampage.kills - k0 >= 3, $"kills {Rampage.kills - k0}, gun {(m ? m.gun.ToString() : "-")}, job {(m && m.mind != null ? m.mind.job.ToString() : "-")}");
        Debug.Log($"[RAMPAGE] traffic cars that fit / all within 60 m: {Rampage.CarsNear()}"); Rampage.ForceJack(); for (t = 0; t < 35 && m && !Rampage.Driving; t += Time.deltaTime) { Follow(m); yield return null; }
        Check("he takes a car", Rampage.Driving, $"mode {Rampage.Mode}");
        for (t = 0, shotAt = 2; t < 30 && m && !m.Dead; t += Time.deltaTime) { Follow(m); if (t > shotAt) { shotAt = t + 7; yield return Shot("rampage_car" + n++); } yield return null; }
        Debug.Log($"[RAMPAGE] kills {Rampage.kills}, swat called {(Rampage.kills >= 5 ? "yes" : "no")}"); End();
    }
    void End() { rig.overrideOn = false; Debug.Log($"[RAMPAGE] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); Application.Quit(); }
    void Follow(Ped m)
    {
        if (!m) return; var c = m.st == Ped.State.Ride && m.rideCar ? m.rideCar.transform : m.transform; var at = c.position + Vector3.up * 1.2f; var want = at - c.forward * 7f + c.right * 2.5f + Vector3.up * 2.6f;
        rig.overrideOn = true; rig.ovFov = 55; rig.ovLook = at; rig.ovPos = (rig.ovPos - want).sqrMagnitude > 900 ? want : Vector3.Lerp(rig.ovPos, want, Time.deltaTime * 2.5f);
    }
}
