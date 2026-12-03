using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Contracts and street races: -autotest -underworld
public partial class Game
{
    IEnumerator UnderworldTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); if (Application.isBatchMode) Application.targetFrameRate = 60; yield return new WaitForSeconds(2f); StartGame(); godMode = true; money = 20000; timeOfDay = 13; yield return new WaitForSeconds(2f); var p = player;
        // somebody you can see
        World.SnapToWalk(p.transform.position, 200, out int wp, out float ws); var t = Ped.Spawn(wp, ws, false, Outfit.Random()); t.st = Ped.State.Idle; yield return null; p.Teleport(t.transform.position - t.transform.forward * 6, t.transform.eulerAngles.y); rig.yaw = t.transform.eulerAngles.y; yield return new WaitForSeconds(.6f); int m0 = money; var seen = Underworld.Visible(); string r = Underworld.Hire(t, null, -1, out var job); Check("hire on somebody you see", job != null && job.killer && money == m0 - Promo.Cash(Underworld.Price(t)), r + (seen == t ? ", seen" : ", not the one seen"));
        for (float w = 0; w < 75 && !t.Dead; w += Time.deltaTime) { ClearWanted(); yield return null; } yield return null; yield return null; Check("the hitman does it", t.Dead && Underworld.Done == 1, $"dead {t.Dead}, done {Underworld.Done}, failed {Underworld.Failed}");
        // somebody you know, wherever they are
        var q = Npcs.Roll(true); q.id = "test.known"; q.name = "Test Person"; q.known = q.named = true; Npcs.people.Add(q); r = Underworld.Hire(null, q, -1, out job); Check("hire on somebody you know", job != null && job.far, r); Time.timeScale = 5; for (float w = 0; w < 90 && !q.dead; w += Time.deltaTime) yield return null; Time.timeScale = 1; Check("they are dealt with", q.dead && Underworld.Done == 2);
        // a contract from another player, on you
        ClearWanted(); int foes = 0; foreach (var x in Ped.all) if (x && x.foe && !x.Dead) foes--; bool took = Underworld.Net(1, Underworld.HIT + Online.MeId + ":Rival"); yield return new WaitForSeconds(.5f); foreach (var x in Ped.all) if (x && x.foe && !x.Dead) foes++; Check("a contract on you sends somebody", took && foes == 1, $"foes {foes}"); Check("ordinary chat is left alone", !Underworld.Net(1, "hello")); foreach (var x in Ped.all.ToArray()) if (x && x.foe) x.KillNow(); ClearWanted();
        // a street race
        int be = -1; foreach (var q2 in World.edges) if (q2.traffic && q2.cls >= 1 && q2.cls <= 3 && q2.len > 160 && q2.lanes >= 2 && q2.ys == null) { int i = World.edges.IndexOf(q2); if (be < 0 || q2.len > World.edges[be].len) be = i; } var E = World.edges[be]; foreach (var o in Car.all.ToArray()) if (o && !o.display && o != heroCar) { Car.all.Remove(o); Destroy(o.gameObject); }
        var me = Car.Spawn(CarType.Sedan, E.At(10) + E.right * E.LaneOffset(0) + Vector3.up * .3f, Quaternion.LookRotation(E.dir).eulerAngles.y, Color.gray); var rv = SpawnTrafficAt(be, CarType.Sport); CarAI.Place(rv, be, 1, 10); yield return new WaitForSeconds(.6f); p.EnterCar(me); yield return new WaitForSeconds(1.6f); Boarding.Stop(p.body); m0 = money; Underworld.Offer(rv); Check("a driver offers a race", Underworld.Offering && Underworld.rival == rv); Underworld.Auto = true; yield return new WaitForSeconds(.3f); Check("you take it", Underworld.Racing);
        var r0 = rv.transform.position; yield return new WaitForSeconds(4.5f + 6); float moved = Vector3.Distance(r0, rv.transform.position); Check("the rival races off", moved > 25, $"{moved:0} m in 6 s"); var fin = Gps.target; Check("the finish is marked", fin.HasValue); if (fin.HasValue) { me.rb.isKinematic = true; me.transform.position = fin.Value + Vector3.up * .5f; yield return new WaitForSeconds(.4f); me.rb.isKinematic = false; } yield return new WaitForSeconds(.4f); Check("first at the marker wins the bet", !Underworld.Racing && Underworld.Won == 1 && money > m0, $"${m0} -> ${money}");
        Debug.Log($"[UNDERWORLD] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
}
