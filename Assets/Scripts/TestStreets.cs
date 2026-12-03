using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Online streets: -autotest -streets -shots <dir>. First the game hosts and a robot stands near it: the robot is told about our traffic and our
// police. Then the game joins the robot's game: the robot's traffic is what we see, ours makes way, and the robot's cars can be stolen.
public partial class Game
{
    IEnumerator StreetsTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); while (!hud.MenuOpen) yield return null; yield return new WaitForSecondsRealtime(1.5f);
        const int PORT = 28777, FIND = 28778; NetHome.Quiet = true; var robots = new List<NetBot>(); NetServer box = null; bool loop = true;
        IEnumerator Loop() { while (loop) { box?.Tick(Wire.Now); foreach (var b in robots.ToArray()) b.Tick(); yield return null; } }
        StartCoroutine(Loop()); int Told(NetBot b) { int n = 0; foreach (var c in b.c.cars.Values) if ((c.flags & NetCarInfo.TRAFFIC) != 0) n++; return n; }
        int Own() { int n = 0; foreach (var c in Car.all) if (Online.OwnTraffic(c)) n++; return n; }

        // ---- we host, a robot stands 150 m away
        Check("hosts", Online.Host(PORT, FIND), Online.Status); yield return new WaitForSeconds(2); godMode = true; var p = player;
        Vector3 there = PlayerPos + Vector3.forward * 150; if (World.RandomWalkNear(PlayerPos, 130, 170, out int w0, out float s0)) { there = World.walks[w0].Eval(s0, out _); there.y = World.CURB; }
        var bot = new NetBot(there); bot.Join(PORT, "Rex", 91); robots.Add(bot); yield return OnWait(() => bot.In, 6); Check("a robot joins", bot.In); yield return new WaitForSeconds(3);
        Check("our game drives the traffic for both", !Online.Follower && Online.Leader == Online.MeId && Online.Members.Count == 2, $"{Online.Follower} {Online.Leader} {Online.Members.Count}");
        yield return OnWait(() => Told(bot) >= 5, 6); Check("the robot is told about our traffic", Told(bot) >= 5, Told(bot) + " cars");
        int r0 = bot.rides; yield return new WaitForSeconds(2); Check("and where every car drives", bot.rides - r0 > 40, (bot.rides - r0) + " updates in 2 s");
        // police after us: the robot sees them, sirens on
        int sir0 = bot.sirens; AddWanted(3, "TEST"); yield return OnWait(() => bot.sirens - sir0 > 10, 30); Check("police chasing us are seen by the other player", bot.sirens - sir0 > 10, $"{bot.sirens - sir0} siren updates, {wanted} stars"); Check("our stars go with us", bot.lastPose.stars > 0 || wanted == 0, bot.lastPose.stars.ToString());
        ClearWanted(); yield return new WaitForSeconds(1);
        // the robot walks away: what we shared is ours alone again
        bot.pose.p = PlayerPos + new Vector3(1200, 0, 0); yield return new WaitForSeconds(4); int still = 0; foreach (var k in Online.cars.Values) if (k && k.Mine && k.traffic && k.car && k.car.ai) still++; Check("when the robot is far, nothing of ours is shared", still == 0, still + " still shared");
        Online.Close(null); robots.Remove(bot); bot.c.Leave(); yield return new WaitForSeconds(1);

        // ---- we join a robot's game: its traffic, not ours
        var hb = new NetBot(PlayerPos + Vector3.right * 4); box = new NetServer("Robot Town", true, "", PORT + 2, "Hana", Online.MyLook(), hb, FIND + 2) { timeout = 4 }; hb.c = box.local; hb.entered = true; robots.Add(hb); yield return new WaitForSeconds(.5f);
        Online.Join("127.0.0.1", PORT + 2); yield return OnWait(() => Online.On, 8); Check("joins the robot's game", Online.Guest, Online.Status);
        if (Online.On)
        {
            godMode = true; hb.pose.p = PlayerPos + Vector3.right * 4; yield return new WaitForSeconds(4); yield return OnWait(() => Online.Follower && Own() == 0, 8); Check("the robot's game drives the traffic, ours follows", Online.Follower && Online.Leader == 0, $"{Online.Follower} {Online.Leader}"); Check("our own traffic makes way", Own() == 0, Own() + " left");
            int e = World.NearestEdge(PlayerPos, 80, true, 5, out _, out _); var E = World.edges[Mathf.Max(0, e)]; var cp = E.At(Mathf.Min(20, E.len * .5f)) + E.right * E.LaneOffset(0) + Vector3.up * .3f; var cq = Quaternion.LookRotation(E.dir);
            hb.c.SendCar(new NetCarInfo { id = 5500, type = (byte)CarType.Sedan, driver = Wire.NOBODY, paint = new Color(.7f, .1f, .1f), p = cp, q = cq, flags = (byte)(NetCarInfo.TRAFFIC | NetCarInfo.NPC) }); hb.ride = new RideMsg { id = 5500, p = cp, q = cq, hp = 100, flags = NetBit.NPC }; hb.driving = true;
            yield return OnWait(() => Online.CarOf(5500) && Online.CarOf(5500).car.driver, 5); var k5 = Online.CarOf(5500); Check("the robot's car is here, somebody at the wheel", k5 && k5.remote && k5.traffic && k5.car.driver, k5 ? $"{k5.remote} {k5.traffic} {(bool)k5.car.driver}" : "none");
            if (k5)
            {
                p.Teleport(k5.car.transform.position - k5.car.transform.right * 2.6f, 0); yield return new WaitForSeconds(.4f); int o0 = hb.owners, peds0 = Ped.all.Count; p.EnterCar(k5.car); hb.driving = false; yield return new WaitForSeconds(1);
                Check("we steal it like one of ours", p.Driving && p.car == k5.car && k5.Mine, $"{p.Driving} {k5.Mine}"); Check("the robot's game hears it is ours", hb.owners > o0, (hb.owners - o0).ToString()); Check("its driver lands on the street", Ped.all.Count > peds0, (Ped.all.Count - peds0).ToString()); p.ExitCar(true); ClearWanted();
            }
            // the robot goes far away: we drive our own traffic again
            hb.pose.p = PlayerPos + new Vector3(1500, 0, 0); yield return new WaitForSeconds(3); Check("when the robot is far, our game leads again", !Online.Follower); yield return new WaitForSeconds(7); Check("and our traffic comes back", Own() >= 10, Own() + " cars");
        }
        loop = false; Online.Close(null); box.Stop(); Debug.Log($"[STREETS] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSecondsRealtime(.6f); Application.Quit();
    }
}
