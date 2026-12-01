using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Every boss can be talked to with Y, and the interview gets you the job: -autotest -boss
public partial class Game
{
    IEnumerator BossTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); if (Application.isBatchMode) Application.targetFrameRate = 60; yield return new WaitForSeconds(2f); StartGame(); godMode = true; yield return new WaitForSeconds(2f); var p = player;
        foreach (var j in Jobs.All)
        {
            if (j.place == null) continue; ClearWanted(); Jobs.always = false; timeOfDay = Mathf.Repeat(j.open + 1.5f, 24); var q = j.place; p.Teleport(q.boss + Vector3.back * 22 + Vector3.up * .3f, 0); for (float t = 0; t < 6 && !(j.person != null && j.person.Alive); t += Time.deltaTime) yield return null; bool here = j.person != null && j.person.Alive; if (!here) { Check(j.id + ": the boss is there", false); continue; }
            var b = j.person.ped; bool seen = false, talk = false; for (int k = 0; k < 8 && !talk; k++) { var dir = Quaternion.Euler(0, b.transform.eulerAngles.y + (k % 2 == 0 ? 1 : -1) * (k / 2) * 40, 0) * Vector3.forward; p.Teleport(b.transform.position + dir * 1.5f + Vector3.up * .05f, 0); rig.yaw = Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg; yield return new WaitForSeconds(.5f); seen |= Npcs.target == b; if (Npcs.target != b) continue; yield return Tap(Key.Y); yield return new WaitForSeconds(.4f); talk = Talk.Active; }
            Check($"{j.id}: Y talks to {j.boss}", seen && talk, $"seen {seen}, talk {talk}, job {(b.mind != null ? b.mind.job.ToString() : "-")}"); if (j.id == "bar" && talk)
            {
                yield return Tap(Key.Digit1); yield return new WaitForSeconds(.5f); yield return Tap(Key.Digit1); yield return new WaitForSeconds(.5f); Check("the interview starts", Jobs.Asking); for (int k = 0; k < 6 && Jobs.Asking; k++) { var a = Jobs.BestAnswer; yield return Tap(Key.Digit1 + a); yield return new WaitForSeconds(.6f); } yield return new WaitForSeconds(.5f); Check("and gets you the job", j.m.hired, $"hired {j.m.hired}");
            }
            Talk.Close(); yield return new WaitForSeconds(.2f);
        }
        Debug.Log($"[BOSS] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
}
