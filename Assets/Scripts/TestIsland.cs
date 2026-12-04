using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// The island map: -autotest -island -isle -shots <dir>. The island is loaded, the player stands on it, a car drives on its roads, pictures
// from the street and from the air (the Strip, downtown, the airport).
public partial class Game
{
    IEnumerator IslandTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 13; godMode = true; money = 5000; yield return new WaitForSeconds(3f);
        var p = player;
        Check("the island is on", World.Island, $"{IslandTiles.Cells} tiles, {IslandTiles.Errors} errors");
        Check("all its tiles are there", IslandTiles.Cells > 1000 && IslandTiles.Errors == 0, $"{IslandTiles.Cells} tiles, {IslandTiles.Errors} errors");
        yield return new WaitForSeconds(4); Check("the player stands on it", p && Mathf.Abs(PlayerPos.y) < 2 && !p.IsDown, $"y {PlayerPos.y:0.00}");
        Check("detail is loaded around us", IslandTiles.Loaded0 > 0 && IslandTiles.Colliders > 0, $"near {IslandTiles.Loaded0}, mid {IslandTiles.Loaded1}, ground {IslandTiles.Colliders}");
        yield return Shot("isle_01_spawn");
        // a walk along the pavement
        if (World.RandomWalkNear(PlayerPos, 40, 80, out int w, out float s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB + .1f; p.Teleport(q, 0); }
        yield return new WaitForSeconds(3); Check("still standing after a walk somewhere else", Mathf.Abs(PlayerPos.y) < 2.5f, $"y {PlayerPos.y:0.00}");
        // a car on a long road
        int be = -1; foreach (var q in World.edges) if (q.traffic && q.cls >= 1 && q.cls <= 3 && q.len > 150 && Mathf.Abs(q.pa.y) < .3f && Mathf.Abs(q.pb.y) < .3f && q.ys == null && World.InBounds(q.pa, 0)) { int i = World.edges.IndexOf(q); if (be < 0 || q.len > World.edges[be].len) be = i; }
        Check("a long road", be >= 0); if (be < 0) be = 0; var E = World.edges[be];
        p.Teleport(E.At(4) + E.right * (E.LaneOffset(0) + 5), 0); yield return new WaitForSeconds(1);
        var me = Car.Spawn(CarType.Sedan, E.At(8) + E.right * E.LaneOffset(0) + Vector3.up * .4f, Quaternion.LookRotation(E.dir).eulerAngles.y, Color.gray); yield return new WaitForSeconds(.6f);
        p.EnterCar(me); yield return new WaitForSeconds(1.5f); Boarding.Stop(p.body); rig.yaw = me.transform.eulerAngles.y;
        float y0 = me.transform.position.y; var a = me.transform.position;
        for (float t = 0; t < 7; t += Time.fixedDeltaTime) { if (!me || !p.InCar) break; var u = E.dir * 16; u.y = me.rb.linearVelocity.y; me.rb.linearVelocity = u; yield return new WaitForFixedUpdate(); }
        float moved = me ? Vector3.Distance(Flat(me.transform.position), Flat(a)) : 0;
        Check("the car drives on the island's road", me && moved > 60 && me.transform.position.y > -1.5f && me.transform.position.y < y0 + 3, me ? $"{moved:0} m, y {me.transform.position.y:0.00}" : "no car");
        yield return Shot("isle_02_drive");
        // from the air
        yield return IsleAir("isle_03_strip", new Vector3(-700, 260, -2600), new Vector3(-350, 40, -1600));
        yield return IsleAir("isle_04_downtown", new Vector3(900, 300, 2600), new Vector3(400, 30, 3500));
        yield return IsleAir("isle_05_airport", new Vector3(1250, 380, -4600), new Vector3(1300, 0, -5600));
        yield return IsleAir("isle_06_coast", new Vector3(-4300, 200, -500), new Vector3(-5600, -10, -600));
        // everything new in the living city, on the island
        yield return LivingTest();
        Check("no tile failed", IslandTiles.Errors == 0, IslandTiles.Errors + " errors");
        Debug.Log($"[ISLAND] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.4f); Application.Quit();
    }
    IEnumerator IsleAir(string n, Vector3 pos, Vector3 look)
    {
        rig.overrideOn = true; rig.ovPos = pos; rig.ovLook = look; for (int i = 0; i < 30; i++) yield return new WaitForSeconds(.2f);
        yield return Shot(n); Debug.Log($"[ISLAND] {n}: near {IslandTiles.Loaded0}, mid {IslandTiles.Loaded1}, ground {IslandTiles.Colliders}"); rig.overrideOn = false;
    }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
}
