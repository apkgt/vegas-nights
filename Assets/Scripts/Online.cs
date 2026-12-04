using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Online free roam: the game's side. Starts and joins games, shows the other players and their cars, tells them what we do, and applies
// what they do to us. Players close to each other see the same traffic (driven by one of their games) and each other's police; people on
// the sidewalk are everybody's own. Other players and their cars are solid in all of them. Nothing here trusts what arrives: the network layer has checked and clamped it, and the victim decides what a hit does.
public static class Online
{
    public const double DELAY = .12; public const string NOTE = "Up to eight players in one city: on your network, or over the internet with the host's address.";
    public static bool On { get; private set; } public static bool Hosting => On && server != null; public static bool Guest => On && server == null; public static bool Shield;      // Shield: what explodes right now must not hurt our car
    public static int MeId => Me; public static NetServer server; public static NetClient net; public static readonly NetBody[] bodies = new NetBody[Wire.MAX]; public static readonly Dictionary<uint, NetCar> cars = new Dictionary<uint, NetCar>(); public static int Me => net != null ? net.id : 0; public static int MySeat; public static string Status = ""; public static bool Pvp => net != null && net.pvp; public static bool Joining => net != null && !On;
    public static readonly (string name, BodyPose.P pose, float secs)[] EMOTES = { ("Wave", BodyPose.P.Wave, 2.4f), ("Cheer", BodyPose.P.Cheer, 3.2f), ("Clap", BodyPose.P.Clap, 3.4f), ("Point", BodyPose.P.Point, 3f), ("Hands up", BodyPose.P.Hands, 8f), ("No way!", BodyPose.P.Gasp, 2.6f), ("Talk with your hands", BodyPose.P.Chat, 4f), ("Down on one knee", BodyPose.P.Kneel, 5f) };
    static Game G => Game.I; static readonly NetEvents events = new GameEvents(); static double nextPose, safeUntil, lookAt, sayAt, panicAt, blowAt = -1; static float blowK; static Vector3 lastP; static double lastPt; static string clip0 = ""; static bool wasDead, wasBusy; static LookMsg sentLook; static int lastBy = Wire.NOBODY, lastGun; static double lastByAt = -99; static float fallV; static readonly Dictionary<Car, double> refused = new Dictionary<Car, double>(); static uint lastCar;
    public static bool IsSafe => Wire.Now < safeUntil; public static int Accepts = -1; static double acceptUntil; public static int Invite => Wire.Now < acceptUntil ? Accepts : -1;

    // ------------------------------------------------------------------ names and settings
    static string myName; public static string MyName { get { if (myName == null) myName = Gfx.testing ? "Tester" : PlayerPrefs.GetString("vegas.net.name", ""); if (myName.Length == 0) myName = "Player " + Random.Range(100, 1000); return myName; } set { myName = Wire.Name(value); if (!Gfx.testing) { PlayerPrefs.SetString("vegas.net.name", myName); PlayerPrefs.Save(); } } }
    static string gameName; public static string GameName { get => string.IsNullOrEmpty(gameName) ? Wire.Clean(MyName + "'s Vegas", 24) : gameName; set { gameName = Wire.Clean(value, 24); } }
    public static bool WantPvp = true; public static string HostPassword = "", JoinPassword = "";

    // ------------------------------------------------------------------ starting, joining, leaving
    public static bool Host(int port = Wire.PORT, int findPort = Wire.FIND)
    {
        Close(null); if (!G || !G.ready) return false; try { server = new NetServer(GameName, WantPvp, HostPassword, port, MyName, MyLook(), events, findPort); } catch (Exception x) { server = null; Status = $"UDP port {port} is taken. Is another game being hosted on this computer?"; Debug.LogWarning("[ONLINE] " + x.Message); return false; }
        net = server.local; Debug.Log($"[ONLINE] hosting on port {server.Port}, pvp {WantPvp}"); Enter(); return true;
    }
    public static void Join(string address, int port, string password = "") { Close(null); if (!G || !G.ready) return; Status = "Connecting to " + address + " ..."; net = NetClient.Join(address, port, MyName, password, MyLook(), events); Debug.Log($"[ONLINE] joining {address}:{port}"); }
    public static bool JoinTyped(string typed, string password = "") { if (!Wire.Address(typed, out var h, out int p)) { Status = "That is not an address. It looks like 192.168.1.20 or name.example.com:7777"; return false; } if (!Gfx.testing) PlayerPrefs.SetString("vegas.net.last", typed.Trim()); Join(h, p, password); return true; }
    static void Enter()
    {
        Array.Clear(bodies, 0, bodies.Length); Array.Clear(gifts, 0, gifts.Length); Array.Clear(fired, 0, fired.Length); for (int i = 0; i < Wire.MAX; i++) askedAt[i] = sentAt[i] = giftAt[i] = -99; cars.Clear(); refused.Clear(); lines.Clear(); later.Clear(); pings.Clear(); On = true; Status = ""; Follower = false; Leader = Me; flipT = followT = 0; Members.Clear(); wasDead = wasBusy = false; lastBy = Wire.NOBODY; Accepts = -1; shotOn = false; hitN = 0; clip0 = ""; blowAt = -1; act = default; actDone = false; actPaid = false; Car.bump -= Bump; Car.bump += Bump; G.StartGame(GameMode.Online, false); safeUntil = Wire.Now + 6; nextPose = lookAt = 0; lastPt = 0; lastCar = 0; sentLook = default;
        if (Guest) { if (net.near.HasValue) G.player.Teleport(Beside(net.near.Value), 0); for (int i = 0; i < bodies.Length; i++) if (i != Me && net.members[i] != null) Add(i); foreach (var c in new List<NetCarInfo>(net.cars.Values)) Put(c); if (net.clockAt >= 0) G.timeOfDay = net.clock; }
        Print(Hosting ? $"You are hosting \"{net.game}\" on port {server.Port}." : $"You are in \"{net.game}\".", GOLD); Print(Pvp ? "Players can hurt each other. Crews cannot." : "Players cannot hurt each other.", GREY); Print("Enter: chat     Tab: players     Y: give, crew, places     B: emotes", GREY);
    }
    // ends the session. msg: shown on the menu (null: nothing to say)
    public static void Close(string msg)
    {
        bool was = On; On = false; Follower = false; Members.Clear(); Car.bump -= Bump; if (chat.on) { chat.End(); G.menu = false; } freeAt = shutAt = -1; talkMine = false; target = null; foreach (var k in new List<NetCar>(cars.Values)) { if (!k) continue; if (k.remote) Remove(k); else Object.Destroy(k); } cars.Clear(); for (int i = 0; i < bodies.Length; i++) { if (bodies[i]) { bodies[i].GetOut(true); Object.Destroy(bodies[i].gameObject); } bodies[i] = null; }
        foreach (var g in ghosts) if (g) Object.Destroy(g); ghosts.Clear(); if (was && act.phase == 2 && act.kind == 2 && G && G.player) G.ClearWanted(); act = default; var n = net; var s = server; net = null; server = null; if (n != null) n.Leave(); if (s != null) s.Stop(); if (was && G && G.hud) G.hud.OnlineHide(); if (was) Debug.Log("[ONLINE] closed " + msg);
        if (msg != null && G && G.hud) { Status = msg; if (was && G.started) { Shut(); G.ToMenu(); } G.hud.OnlineMessage(msg); }
    }
    // a shop, the phone, the map, a conversation: closed before the menu comes
    static void Shut() { if (Shops.open != null) Shops.Close(); Homes.CloseMenu(); if (Phone.IsOpen) Phone.Close(); if (G.mapOpen) G.SetMap(false); Talk.Close(); }
    static Vector3 Beside(Vector3 p) { if (World.RandomWalkNear(p, 8, 26, out int w, out float s) || World.RandomWalkNear(p, 20, 70, out w, out s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; return q; } return World.spawn; }
    // back on your feet a few streets away, not on the other side of town
    public static Vector3 RespawnAt() { var p = G.PlayerPos; if (World.RandomWalkNear(p, 70, 150, out int w, out float s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; if (!World.Lake(q)) return q; } return World.hospital; }

    public static LookMsg MyLook() => G && G.player ? NetBody.From(G.player.outfit, G.player.body.variant) : new LookMsg { skin = new Color(.7f, .5f, .35f), shirt = Color.white, pants = Color.gray, shoes = Color.black, sole = Color.white, hair = Color.black, lips = new Color(.6f, .35f, .3f), iris = Color.black };
    public static NetCar CarOf(uint id) => id != 0 && cars.TryGetValue(id, out var c) && c ? c : null; public static NetClock Clock(int id) => id >= 0 && id < bodies.Length && bodies[id] ? bodies[id].clock : null; public static int DriverOf(NetCar k) { if (!k) return Wire.NOBODY; if (k.Mine) return G.player.Driving && G.player.car == k.car ? Me : Wire.NOBODY; for (int i = 0; i < bodies.Length; i++) if (bodies[i] && net.members[i] != null && net.members[i].posed && net.members[i].pose.car == k.id && net.members[i].pose.seat == 0) return i; return Wire.NOBODY; }
    static bool Posed(int i, out PoseMsg p) { p = default; if (net == null || i < 0 || i >= net.members.Length || net.members[i] == null || !net.members[i].posed) return false; p = net.members[i].pose; return true; }
    // may we hurt them / may they hurt us
    public static bool CanHurt(int id) => On && Pvp && id != Me && !net.Friend(id) && Posed(id, out var p) && !p.Is(NetBit.DEAD) && !p.Is(NetBit.SAFE); public static bool CanBeHurt(int by) => On && Pvp && by != Me && !net.Friend(by) && !IsSafe && !G.busy && net.members[by] != null; public static bool CanHurtCar(NetCar k) => On && k && !k.Mine && (k.traffic && k.npc || Pvp && !net.Friend(k.owner));

    // ------------------------------------------------------------------ every frame, also in the menu: before the game (Early) and after the camera (Late)
    public static void Early(float dt)
    {
        double t = Wire.Now; if (net == null) { Flags(); return; } server?.Tick(t); net?.Tick(t); if (net == null) return; if (!On) { if (net.state == NetClient.S.Password && G.hud) G.hud.OnlineAskPassword(net.why); return; } if (!G.started) { Close(null); return; }
        CarsTick(t); Streets(t); Keys(); Deaths(t); for (int i = later.Count - 1; i >= 0; i--) if (t >= later[i].at) { var q = later[i]; later.RemoveAt(i); if (bodies[q.from]) bodies[q.from].Fired(q.shot); } for (int i = pings.Count - 1; i >= 0; i--) if (t > pings[i].until) pings.RemoveAt(i); ActTick(dt); Melee();
    }
    public static void Late(float dt)
    {
        if (!On || net == null || !G.player) return; double t = Wire.Now; var p = G.player; if (Hosting) server.SetClock(G.timeOfDay); else if (net.clockAt >= 0) G.timeOfDay = Mathf.Repeat(net.clock + (float)(t - net.clockAt) / 60f, 24);
        // the body that stands still behind a menu still falls, the car it sits in rolls on while you type
        if (p.Driving && Typing && p.car) p.car.brakeHold = false; if ((G.paused || G.menu || G.hud.Talking) && !p.InCar && !p.IsDown && !G.busy && !p.Swimming && p.cc.enabled) { if (p.cc.isGrounded) fallV = 1; else fallV += 20 * dt; p.cc.Move(Vector3.down * Mathf.Min(fallV, 30) * dt); } else fallV = 0;
        FlushShot(); FlushHits(); if (t >= nextPose) { nextPose = Math.Max(t, nextPose + .05); SendPose(t); } foreach (var k in cars.Values) if (k && k.Mine && k.car && !k.car.dead && k.Due((float)t)) net.SendRide(k.Capture());
        if (t > lookAt) { lookAt = t + .7; var l = MyLook(); if (!l.Same(sentLook)) { sentLook = l; net.SendLook(l); } foreach (var k in cars.Values) if (k && k.Mine && k.car && !k.car.dead) { bool mend = k.car.health > k.hp + 18; if (mend || k.car.paint != k.paint) { k.paint = k.car.paint; net.SendPaint(k.id, k.paint, mend); } k.hp = k.car.health; } }
        string c = p.IsDown || p.InCar ? "" : Special(p.body.Current); if (c != clip0) { clip0 = c; net.SendAnim(c, Once(c)); } if (emoteT > 0) { emoteT -= dt; var bp = BodyPose.On(p.body); if (p.Speed > .8f || p.Aiming || p.InCar || p.IsDown) { emoteT = 0; bp.Set(BodyPose.P.None); } }
    }
    // clips the legs do not choose by themselves
    static readonly string[] LEGS = { "Idle", "Walk", "Run", "Jog", "Sprint", "Crouch", "Sit", "GetUp", "Strafe", "Turn", "Stop", "Start", "Vault", "Climb" }, BLOWS = { "Punch", "Jab", "Cross", "Hook", "Kick", "Upper" }, ONCE = { "Jump", "Land", "Roll", "Throw", "Hit", "Stagger", "Swing", "Slap" };
    public static bool IsBlow(string c) { foreach (var l in BLOWS) if (c.StartsWith(l, StringComparison.Ordinal)) return true; return false; }
    static string Special(string c) { if (string.IsNullOrEmpty(c) || IsBlow(c)) return ""; foreach (var l in LEGS) if (c.StartsWith(l, StringComparison.Ordinal)) return ""; return Wire.Clip(c); }
    static bool Once(string c) { foreach (var l in ONCE) if (c.StartsWith(l, StringComparison.Ordinal)) return true; return false; }
    static void SendPose(double t)
    {
        var p = G.player; var m = new PoseMsg { t = Wire.Ms, gun = (byte)p.gun, hp = (byte)Mathf.Clamp(Mathf.CeilToInt(G.health), 0, 100), armor = (byte)Mathf.Clamp(G.armor, 0, 100), stars = (byte)Mathf.Clamp(G.wanted, 0, 6) }; ushort f = 0; var at = p.transform.position;
        if (p.crouching) f |= NetBit.CROUCH; if (p.Swimming) f |= NetBit.SWIM; string cur = p.body.Current ?? ""; if ((!p.Grounded || cur.StartsWith("Vault") || cur.StartsWith("Climb")) && !p.InCar && !p.Swimming && !p.IsDown) f |= NetBit.AIR; if (p.armed && p.armed.aiming) f |= NetBit.AIM; if (p.Reloading) f |= NetBit.RELOAD; if (p.IsDown) { f |= NetBit.DOWN; var rag = p.body.GetComponent<Ragdoll>(); if (rag && rag.Rising) f |= NetBit.RISE; } if (Dead) f |= NetBit.DEAD; if (Phone.IsOpen && !Phone.RingOnly) f |= PhoneCall.Live ? NetBit.CALL : PhoneCam.On ? NetBit.FILM : NetBit.PHONE; if (Typing) f |= NetBit.TYPING; if (IsSafe) f |= NetBit.SAFE; if (G.paused) f |= NetBit.MENU; if (!Visible(p.body)) f |= NetBit.HIDDEN;
        if (p.InCar && p.car.net) { if (p.Passenger && p.car.net.Mine && !NetMoves.AtDoor(p.body)) MySeat = SeatIn(p.car); m.car = p.car.net.id; m.seat = (byte)(p.Driving ? 0 : Mathf.Clamp(MySeat, 1, 3)); at = p.car.transform.position; m.v = p.car.rb.linearVelocity; m.yaw = p.car.transform.eulerAngles.y; f &= unchecked((ushort)~NetBit.HIDDEN); }
        else { if (p.InCar) f |= NetBit.HIDDEN; float dt = (float)(t - lastPt); m.v = lastPt > 0 && dt > .01f && dt < .5f && lastCar == 0 && !p.InCar ? (at - lastP) / dt : Vector3.zero; if (m.v.sqrMagnitude > 60 * 60) m.v = Vector3.zero; m.yaw = p.transform.eulerAngles.y; }
        lastP = at; lastPt = t; lastCar = m.car; m.p = at; m.flags = f; var d = p.AimPoint - (at + Vector3.up * 1.45f); if (d.sqrMagnitude < .05f) d = p.transform.forward; d.Normalize(); m.aimYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; m.aimPitch = Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg; net.SendPose(m);
    }
    // which seat of a cab or a friend's car we sit in: 1 in front, 2 behind it, 3 behind the driver
    static int SeatIn(Car c) { var s = Ped.SeatAt(c, 0); var l = G.player.body.transform.localPosition; return l.z > s.z - .45f ? 1 : l.x * s.x < 0 ? 2 : 3; }
    static SkinnedMeshRenderer face; static HumanBody faceOf; static bool Visible(HumanBody b) { if (faceOf != b || !face) { faceOf = b; face = null; foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == "Human") face = r; } return !face || face.enabled; }
    public static bool Dead => G.busy && G.health <= 0;

    // ------------------------------------------------------------------ cars: ours become shared the moment somebody sits in them
    static void CarsTick(double t)
    {
        var p = G.player; var c = p.InCar ? p.car : null; if (c && !c.dead && !c.net && !(refused.TryGetValue(c, out double until) && t < until) && Wire.Finite(c.transform.position)) { var k = NetCar.Share(c, Wire.Random32(), Me); cars[k.id] = k; k.driver = p.Driving ? Me : Wire.NOBODY; net.SendCar(new NetCarInfo { id = k.id, type = (byte)c.type, driver = (byte)k.driver, paint = c.paint, p = c.rb.position, q = c.rb.rotation, flags = (byte)((c.police && c.type != CarType.Police ? NetCarInfo.POLICE : 0) | (c.ai && c.driver ? NetCarInfo.NPC : 0)) }); net.SendRide(k.Capture()); if (p.Passenger) MySeat = SeatIn(c); }
        // the wheel of a car somebody left: ours from now on
        if (c && c.net && c.net.remote && p.Driving) { var k = c.net; if (t - k.takeAt > 2) { k.takeAt = t; k.owner = Me; k.SetRemote(false); c.handbrake = false; net.SendTake(k.id, true); } }
        List<NetCar> gone = null; foreach (var k in cars.Values)
        {
            if (!k || !k.car) continue; if (k.Mine && k.car.dead && !k.deadSent) { k.deadSent = true; net.SendDead(k.id); } if (!k.Mine || k.car.dead) continue; bool inside = p.car == k.car; if (!inside) foreach (var b in bodies) if (b && b.now.car == k.id) inside = true; if (inside) { k.usedAt = t; continue; } if (k.traffic && k.car.ai) continue;
            // a cab that has driven on, or something we left long ago far from everybody
            bool chauffeur = k.car.ai && k.car.driver; if (t - k.usedAt > (chauffeur ? 12 : 150) && (chauffeur || Alone(k.car.transform.position, 120))) (gone ?? (gone = new List<NetCar>())).Add(k);
        }
        if (gone != null) foreach (var k in gone) { net.SendGone(k.id); cars.Remove(k.id); Object.Destroy(k); }
        // whoever rides along with us is told where by their own game; we only must not sit on somebody's lap
        if (p.Passenger && c && c.net && MySeat > 0) foreach (var b in bodies) if (b && b.Ride == c.net && b.Seat == MySeat && b.id < Me) { int s = c.net.FreeSeat(); if (s > 0) SitAt(c, s); else p.EndRide(); break; }
        if (p.Passenger && c && c.Sinking) { var q = c.transform.position; p.EndRide(); p.Teleport(new Vector3(q.x, .1f, q.z), c.transform.eulerAngles.y); }
    }
    // our traffic car, stolen by somebody else: its driver lands on the street here too
    static void ThrowOut(Car c) { var d = c.driver; c.driver = null; c.driverDead = false; var at = c.transform.position - c.transform.right * (c.halfWidth + .7f) + Vector3.up * .5f; Object.Destroy(d.gameObject); Ped.SpawnThrown(at, -c.transform.right * 3.5f + Vector3.up * 2, c.police ? c.type == CarType.Suv ? 2 : 1 : 0); }

    // ------------------------------------------------------------------ the streets: players close to each other see the same traffic and the same police. In every group of players near each other
    // the game with the lowest number drives the traffic for all of them and the others put theirs away; every game shows its police to whoever is near
    public const float GROUP = 400, SHARE = 320, UNSHARE = 390;
    public static bool Follower { get; private set; } public static int Leader { get; private set; }
    public static readonly List<Vector3> Members = new List<Vector3>();   // the players whose traffic our game drives, us first
    static double streetAt; static float flipT, followT; static readonly Vector3?[] spots = new Vector3?[Wire.MAX]; static readonly bool[] grouped = new bool[Wire.MAX]; static readonly Queue<int> reach = new Queue<int>();
    static void Streets(double t)
    {
        if (t < streetAt) return; streetAt = t + .5;
        for (int i = 0; i < Wire.MAX; i++) { spots[i] = null; grouped[i] = false; if (i == Me) spots[i] = G.PlayerPos; else if (bodies[i] && Posed(i, out var ps) && Wire.Finite(ps.p)) spots[i] = ps.p; }
        grouped[Me] = true; reach.Clear(); reach.Enqueue(Me); while (reach.Count > 0) { int a = reach.Dequeue(); for (int b = 0; b < Wire.MAX; b++) if (!grouped[b] && spots[b].HasValue && Flat(spots[a].Value - spots[b].Value) < GROUP) { grouped[b] = true; reach.Enqueue(b); } }
        int lead = Me; Members.Clear(); Members.Add(G.PlayerPos); for (int i = 0; i < Wire.MAX; i++) if (grouped[i] && i != Me) { Members.Add(spots[i].Value); if (i < lead) lead = i; }
        // a second of patience before anybody changes sides, so two players at the edge do not swap traffic back and forth
        bool want = lead != Me; if (want != Follower) { flipT += .5f; if (flipT >= 1.5f) { flipT = 0; Follower = want; followT = 0; } } else flipT = 0; Leader = Follower ? lead : Me; if (Follower) followT += .5f;
        // a follower's own traffic makes way: what nobody is looking at at once, the rest a few seconds later
        if (Follower) foreach (var c in Car.all.ToArray()) if (OwnTraffic(c) && (followT > 5 || !Seen(c))) { Car.all.Remove(c); Object.Destroy(c.gameObject); }
        // and what we had shared before we knew we follow goes too, on every computer
        if (Follower) { List<NetCar> drop = null; foreach (var k in cars.Values) if (k && k.Mine && k.traffic && k.car && k.car.ambient && k.car.ai && !k.car.playerDriven && (followT > 5 || !Seen(k.car))) (drop ?? (drop = new List<NetCar>())).Add(k); if (drop != null) foreach (var k in drop) { var c = k.car; Unshare(k); Car.all.Remove(c); Object.Destroy(c.gameObject); } }
        // our traffic and police that somebody else is near: shared. Shared traffic nobody else is near any more: ours alone again
        foreach (var c in Car.all.ToArray())
        {
            if (!c || c.net || c.dead || !c.ai || c.playerDriven || c.display || !Wire.Finite(c.transform.position)) continue; bool police = c.ai.mode == CarAI.Mode.Police; if (!police && (c.ai.mode != CarAI.Mode.Traffic || !c.ambient || Follower || c.ai.parked || !c.driver || c.driverDead)) continue;   // police: roadblocks too
            if (refused.TryGetValue(c, out double until) && t < until || !Others(c.transform.position, SHARE)) continue;
            var k = NetCar.Share(c, Wire.Random32(), Me); k.traffic = true; cars[k.id] = k; net.SendCar(new NetCarInfo { id = k.id, type = (byte)c.type, driver = Wire.NOBODY, paint = c.paint, p = c.rb.position, q = c.rb.rotation, flags = (byte)(NetCarInfo.TRAFFIC | NetCarInfo.NPC | (c.police && c.type != CarType.Police ? NetCarInfo.POLICE : 0)) }); net.SendRide(k.Capture());
        }
        List<NetCar> alone = null; foreach (var k in cars.Values) if (k && k.Mine && k.traffic && k.car && k.car.ai && !k.car.playerDriven && !Others(k.car.transform.position, UNSHARE)) (alone ?? (alone = new List<NetCar>())).Add(k); if (alone != null) foreach (var k in alone) Unshare(k);
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    // where the other players are (for the island's ground around them)
    public static IEnumerable<Vector3> OthersAt() { for (int i = 0; i < Wire.MAX; i++) if (i != Me && spots[i].HasValue) yield return spots[i].Value; }
    static bool Others(Vector3 p, float d) { for (int i = 0; i < Wire.MAX; i++) if (i != Me && spots[i].HasValue && Flat(spots[i].Value - p) < d) return true; return false; }
    static bool Seen(Car c) { foreach (var r in c.GetComponentsInChildren<Renderer>()) if (r.isVisible) return true; return false; }
    public static bool OwnTraffic(Car c) => c && c.ambient && !c.net && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.ai.parked && !c.playerDriven && !c.owned && !c.rare && !c.display && !c.dead && !c.Military && c != G.HeroCar && c != Underworld.rival && !Crime.Uses(c);
    // a shared car of ours becomes ours alone (it is about to be moved, or nobody else is near)
    public static void Unshare(NetCar k) { if (!k || net == null) return; net.SendGone(k.id); cars.Remove(k.id); if (k.car) refused[k.car] = Wire.Now + 3; Object.Destroy(k); }
    // for the traffic our game drives: how far the nearest of our group is, a road near one of them that we cannot see, and how many cars
    public static float Nearest(Vector3 p) { float d = Flat(G.PlayerPos - p); foreach (var m in Members) d = Mathf.Min(d, Flat(m - p)); return d; }
    public static int RoadNear(Vector3 me)
    {
        for (int k = 0; k < 6; k++) { var m = Members.Count > 1 && Random.value < .6f ? Members[Random.Range(1, Members.Count)] : me; bool mine = Flat(m - me) < 1; int e = World.RandomEdgeNear(m, mine ? 110 : 120, 320); if (e >= 0 && Flat(World.edges[e].pa - me) > 110) return e; } return -1;
    }
    public static int TrafficFor(int one) { int spots0 = 0; for (int i = 0; i < Members.Count; i++) { bool apart = true; for (int j = 0; j < i; j++) if (Flat(Members[i] - Members[j]) < 250) apart = false; if (apart) spots0++; } return Mathf.Min(one * 2, one + Mathf.RoundToInt(one * .6f * Mathf.Max(0, spots0 - 1))); }
    static bool Alone(Vector3 p, float d) { if ((G.PlayerPos - p).sqrMagnitude < d * d) return false; foreach (var b in bodies) if (b && (b.At - p).sqrMagnitude < d * d) return false; return true; }
    static void Put(NetCarInfo i) { if (cars.ContainsKey(i.id) || (i.flags & NetCarInfo.DEAD) != 0 || i.owner == Me) return; cars[i.id] = NetCar.Make(i); }
    static void Remove(NetCar k) { cars.Remove(k.id); if (!k) return; k.Empty(); if (k.car) { Car.all.Remove(k.car); Object.Destroy(k.car.gameObject); } }
    // the car object itself was destroyed (cleared away, gone under)
    public static void Lost(NetCar k) { if (!On || net == null || !cars.TryGetValue(k.id, out var o) || o != k) return; cars.Remove(k.id); if (k.Mine) net.SendGone(k.id); }
    // F at a car: true when that was everything there is to do (ride along, or no room), false: get in the ordinary way
    public static bool Enter(Car c)
    {
        if (!On || !c.net || !c.net.remote) return false; var k = c.net; int d = DriverOf(k);
        // somebody else's traffic: stolen like our own, the driver comes out
        if (k.traffic && k.npc && d == Wire.NOBODY) { if (c.rb.linearVelocity.magnitude > 9) { G.hud.Toast("TOO FAST", GREY); return true; } k.Hijack(); net.SendTake(k.id, true); if (!c.police) G.Carjacked(c); return false; }
        if (d == Wire.NOBODY && !k.npc) return false; int s = k.FreeSeat(); if (s < 0) { G.hud.Toast("NO ROOM", GREY); return true; } if (c.rb.linearVelocity.magnitude > 7) { G.hud.Toast("TOO FAST", GREY); return true; } MySeat = s; G.player.RideIn(c, s != 1); if (G.player.car == c && s == 3) SitAt(c, s); return true;
    }
    static void SitAt(Car c, int s) { MySeat = s; NetMoves.Stop(G.player.body); c.Seat(G.player.body, Ped.SeatAt(c, s)); NetMoves.Moved(G.player.body); }
    // our own car touches a parked one that another computer looks after: we look after it from now on, so it can be pushed. And what hits
    // a shared car leaves its mark everywhere
    static double dentAt; static void Bump(Car c, Collision k)
    {
        if (!On || !c.net || c.net.remote || k.contactCount == 0) return; var o = k.rigidbody ? k.rigidbody.GetComponent<Car>() : null; if (o && o.net && o.net.remote && DriverOf(o.net) == Wire.NOBODY && !o.net.npc && !o.dead && G.player.car == c && Wire.Now - o.net.takeAt > 1) { o.net.takeAt = Wire.Now; o.net.owner = Me; o.net.SetRemote(false); net.SendTake(o.net.id, false); }
        float v = k.relativeVelocity.magnitude; if (v < 4 || Wire.Now < dentAt) return; dentAt = Wire.Now + .08; var ct = k.GetContact(0); float span = 0; for (int i = 1; i < k.contactCount; i++) span = Mathf.Max(span, Vector3.Distance(k.GetContact(i).point, ct.point)); net.SendDent(new DentMsg { car = c.net.id, at = c.transform.InverseTransformPoint(ct.point), dir = c.transform.InverseTransformDirection(ct.normal), speed = Mathf.Abs(Vector3.Dot(k.relativeVelocity, ct.normal)), span = span });
    }
    // run over by a shared car: only if its driver may hurt us
    public static bool Struck(Car c) { if (!On || !c.net || !c.net.remote) return true; int d = DriverOf(c.net); if (d == Wire.NOBODY && c.net.traffic && c.net.npc) return true;   // somebody else's traffic: it hurts, and nobody gets the blame
         if (d == Wire.NOBODY) d = c.net.owner; if (d == Me || !CanBeHurt(d)) return false; lastBy = d; lastGun = 250; lastByAt = Wire.Now; return true; }

    // ------------------------------------------------------------------ what we do to others (called from Combat)
    static ShotMsg shot; static bool shotOn;
    public static void Pellet(GunDef g, Vector3 m, Vector3 end) { if (!On) return; int i = Array.IndexOf(Combat.DEFS, g); if (i <= 0) return; if (shotOn && (shot.gun != i || (shot.m - m).sqrMagnitude > 1e-4f)) FlushShot(); if (!shotOn) { shotOn = true; shot = new ShotMsg { gun = (byte)i, m = m, quiet = GunMods.Silenced(g) }; } if (shot.n == 0) shot.e0 = end; else if (shot.n == 1) shot.e1 = end; else if (shot.n == 2) shot.e2 = end; else if (shot.n == 3) shot.e3 = end; if (shot.n < 4) shot.n++; }
    static void FlushShot() { if (!shotOn) return; shotOn = false; net.SendShot(shot); }
    public static void Threw(int kind, Vector3 p, Vector3 v) { if (!On) return; Attack(); net.SendThrow(new ThrowMsg { kind = (byte)kind, p = p, v = v }); }
    // beams go out once, streams ten times a second
    static double streamAt; public static void Beamed(Gun g, Vector3 a, Vector3 b) { if (!On) return; Attack(); net.SendBeam(new BeamMsg { gun = (byte)g, a = a, b = b }); } public static void Streamed(Gun g, Vector3 a, Vector3 dir) { if (!On || Wire.Now < streamAt) return; streamAt = Wire.Now + .1; Attack(); net.SendBeam(new BeamMsg { gun = (byte)g, a = a, b = a + dir * 12 }); }
    // what somebody else's unusual weapon looks like here. Nothing here hurts anybody: hits and explosions come as messages of their own
    static void Theirs(NetBody b, BeamMsg m)
    {
        var d = m.b - m.a; float len = d.magnitude; if (len < .2f) return; d /= len; if (b.armed.gun == (Gun)m.gun) b.armed.Kick(1);
        switch ((Gun)m.gun) { case Gun.Rail: Exotic.LanceFx(m.a, m.b, d); break; case Gun.Emp: Exotic.BlackoutFx(m.a, m.b); if (CanBeHurt(b.id) || (m.b - G.PlayerPos).sqrMagnitude > 34 * 34) Emp.Burst(m.b, 26, false); break; case Gun.Vapor: Exotic.VaporFx(m.a, m.b); break; case Gun.Orbital: SkyBeam.Call(m.b, false, true); break; case Gun.Flamer: for (int i = 0; i < 8; i++) ExoticFx.Flame(m.a + d * Random.Range(0, 1f), d * Random.Range(15f, 19f)); Fx.Light(m.a + d * 4, new Color(1, .58f, .22f), 14, 12, .14f); Sfx.At(Sfx.Hiss, m.a, .35f, .6f, 60); break; case Gun.Freeze: for (int i = 0; i < 7; i++) ExoticFx.Cold(m.a + d * Random.Range(0, 1f), d * Random.Range(17f, 23f), 1, .4f); ExoticFx.Beam(m.a, m.b, new Color(.45f, .8f, 1f) * .9f, .16f, .14f, .05f); break; case Gun.Gravity: ExoticFx.Beam(m.a, m.b, new Color(.55f, .45f, 1f) * 1.6f, .14f, .3f, .1f); break; }
    }
    // whoever attacks is no longer safe
    static void Attack() { if (IsSafe) safeUntil = Wire.Now; }
    public static void Boomed(Vector3 p, float radius, float power, Car car) { if (!On || car && car.net) return; net.SendBoom(new BoomMsg { p = p, radius = radius, power = power }); }
    static readonly HitMsg[] hit = new HitMsg[Wire.MAX]; static int hitN; static readonly float[] hitTop = new float[Wire.MAX];
    public static void AddHit(int id, float dmg, Vector3 at, Vector3 dir, byte limb, byte kind = HitMsg.BULLET) { if (!CanHurt(id) || dmg <= 0) return; int g = kind == HitMsg.FIST ? 0 : (int)G.player.gun; if (kind == HitMsg.BULLET && HitMsg.Most(HitMsg.BULLET, (byte)g) <= 0) g = 4; if (hit[id].dmg <= 0) { hit[id] = new HitMsg { to = (byte)id, kind = kind, gun = (byte)g, limb = limb, at = at, dir = dir }; hitTop[id] = 0; hitN++; } hit[id].dmg += dmg; if (dmg > hitTop[id]) { hitTop[id] = dmg; hit[id].limb = limb; hit[id].at = at; hit[id].dir = dir; } }
    static void FlushHits() { if (hitN == 0) return; hitN = 0; for (int i = 0; i < hit.Length; i++) if (hit[i].dmg > 0) { net.SendHit(hit[i]); hit[i].dmg = 0; } }
    // a round in a ragdoll
    public static void Rag(Ragdoll r, float dmg, Vector3 at, Vector3 dir) { if (!On || !r) return; var b = r.GetComponent<NetBody>(); if (b && CanHurt(b.id)) { AddHit(b.id, dmg, at, dir, 0); G.hud.HitMark(false); } }
    // a round through a shared car: whoever sits behind that panel
    public static void Through(Car c, Vector3 from, Vector3 dir, float dmg) { if (!On) return; foreach (var b in bodies) if (b && b.Ride && b.Ride.car == c && CanHurt(b.id) && b.body.HitTest(from, dir, 400, out var bone, out var pt, out float mult)) { Fx.Blood(pt, dir, mult > 2 ? 1.4f : .8f, bone); AddHit(b.id, dmg * mult * .6f, pt, dir, NetBody.Limb(bone, mult)); G.hud.HitMark(false); } }
    // a blow of ours (Player calls this): the others see it, and whoever stands in front of us when it lands feels it
    public static void Blow(string clip, float after, float k) { if (!On) return; Attack(); net.SendAnim(clip, true); blowAt = Wire.Now + after; blowK = k; }
    static void Melee()
    {
        if (blowAt < 0 || Wire.Now < blowAt) return; blowAt = -1; var p = G.player; if (p.InCar || p.IsDown || G.busy) return; NetBody best = null; float bd = 1.85f; var o = p.transform.position; foreach (var b in bodies) { if (!b || b.Down || b.Seated || !b.shown) continue; var v = b.transform.position - o; if (Mathf.Abs(v.y) > 1.5f) continue; v.y = 0; float d = v.magnitude; if (d < bd && (d < .6f || Vector3.Dot(v / Mathf.Max(d, .01f), p.transform.forward) > .45f)) { bd = d; best = b; } }
        if (best) { Sfx.At(Sfx.Punch, best.transform.position, .9f, Random.Range(.9f, 1.1f), 30); if (CanHurt(best.id)) { AddHit(best.id, Combat.Def(Gun.Fists).dmg * blowK, best.Chest, p.transform.forward, 0, HitMsg.FIST); G.hud.HitMark(false); } }
    }
    public static void Said(string text) { if (!On || string.IsNullOrEmpty(text) || text.Length > Wire.SAY || Wire.Now < sayAt) return; sayAt = Wire.Now + .8; net.SendSay(text); }

    // ------------------------------------------------------------------ the city notices them
    public static float Crowd(Vector3 me, Vector3 fwd, Vector3 side) { if (!On) return 0; float a = 0; foreach (var b in bodies) { if (!b || b.Seated || !b.shown) continue; var r = b.transform.position - me; float ah = Vector3.Dot(r, fwd), la = Vector3.Dot(r, side); if (ah > -.2f && ah < 2.2f && Mathf.Abs(la) < .8f) a += (la > 0 ? -1 : 1) * (.85f - Mathf.Abs(la)); } return a; }
    public static float Room(Vector3 pos, Vector3 fwd, Vector3 right) { float v = 99; if (!On) return v; foreach (var b in bodies) { if (!b || b.Seated || !b.shown) continue; var r = b.At - pos; float ah = Vector3.Dot(r, fwd); if (ah > 0 && ah < 15 && Mathf.Abs(Vector3.Dot(r, right)) < 2.2f && Mathf.Abs(r.y) < 3) v = Mathf.Min(v, Mathf.Max(0, (ah - 5) * .8f)); } return v; }
    static void Alarm(Vector3 at, float r) { if (Wire.Now < panicAt) return; panicAt = Wire.Now + .3; G.PanicAround(at, r, true); foreach (var c in Car.all) if (c && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.police && (c.transform.position - at).sqrMagnitude < 26 * 26 && Random.value < .2f) c.ai.Flee(); }
    // did that round end in somebody (for the blood everybody sees)?
    public static bool FleshAt(Vector3 e, int by) { if (!Pvp) return false; if (by != Me && !G.player.InCar && (e - G.player.transform.position - Vector3.up).sqrMagnitude < 1) return true; foreach (var b in bodies) if (b && b.id != by && !b.Seated && (e - b.Chest).sqrMagnitude < .9f) return true; return false; }

    // ------------------------------------------------------------------ what happens to us
    static void Deaths(double t)
    {
        bool d = Dead; if (d && !wasDead) { int by = t - lastByAt < 9 && lastBy != Wire.NOBODY && net.members[lastBy] != null ? lastBy : Wire.NOBODY; net.SendKilled(by, by == Wire.NOBODY ? 0 : lastGun); lastBy = Wire.NOBODY; } wasDead = d; if (wasBusy && !G.busy) safeUntil = t + 5; wasBusy = G.busy; if (G.player.lastShot > 0 && Time.time - G.player.lastShot < .3f) Attack();
    }
    static readonly List<(double at, int from, ShotMsg shot)> later = new List<(double, int, ShotMsg)>(); static readonly List<GameObject> ghosts = new List<GameObject>();
    public class Pin { public int from, kind; public Vector3 p; public double until; public string label; } public static readonly List<Pin> pings = new List<Pin>();
    static void Add(int id) { if (bodies[id]) Object.Destroy(bodies[id].gameObject); var m = net.members[id]; bodies[id] = NetBody.Make(id, m.look, m.posed ? m.pose.p : new Vector3(0, -60, 0), 0); if (m.posed) bodies[id].Take(m.pose); }
    public static void Remake(int id) { if (!On || id < 0 || id >= bodies.Length || !bodies[id] || net.members[id] == null) return; bodies[id].GetOut(true); Add(id); }

    class GameEvents : NetEvents
    {
        public override void Entered(NetClient c) { if (c == net && !On) Online.Enter(); }
        public override void Joined(int id) { if (!On) return; Add(id); Print(net.NameOf(id) + " joined.", GREEN); Sfx.Play(Sfx.Chime, .4f, 1.2f); }
        public override void Left(int id, byte why) { if (!On) return; Print(net.NameOf(id) + (why == NetServer.L_KICKED ? " was asked to leave." : why == NetServer.L_LOST ? " lost the connection." : why == NetServer.L_FLOOD ? " was thrown out." : " left."), GREY); if (bodies[id]) { bodies[id].GetOut(true); Object.Destroy(bodies[id].gameObject); bodies[id] = null; } }
        public override void Looks(int id) { if (On && bodies[id]) bodies[id].Dress(net.members[id].look); }
        public override void Posed(int id, PoseMsg p) { if (On && bodies[id]) bodies[id].Take(p); }
        public override void Rode(int id, RideMsg r) { if (On && cars.TryGetValue(r.id, out var k) && k) k.Take(r); }
        public override void CarNew(NetCarInfo c) { if (On) Put(c); }
        public override void CarOwner(uint id, int owner, int driver)
        {
            if (!On) return; if (!cars.TryGetValue(id, out var k) || !k) { if (owner != Me && net.cars.TryGetValue(id, out var i)) Put(i); return; } k.Handover(owner, driver); bool mine = owner == Me; if (mine == k.remote) k.SetRemote(!mine); if (!mine && k.traffic && k.car && k.car.driver && k.car.driver != G.player.body) ThrowOut(k.car); if (!mine && G.player.Driving && G.player.car == k.car && driver != Me) { G.player.ExitCar(true); G.hud.Toast(net.NameOf(driver).ToUpperInvariant() + " WAS FASTER", GREY); }
        }
        public override void CarGone(uint id) { if (!On || !cars.TryGetValue(id, out var k)) return; if (!k) { cars.Remove(id); return; } if (k.remote) { Remove(k); return; } cars.Remove(id); if (k.car) refused[k.car] = Wire.Now + 20; Object.Destroy(k); }
        public override void CarDead(int from, uint id) { if (On && cars.TryGetValue(id, out var k) && k && k.remote) { cars.Remove(id); k.Explode(CanBeHurt(from)); Object.Destroy(k); } }
        public override void CarPaint(uint id, Color c, bool mend) { if (On && cars.TryGetValue(id, out var k) && k && k.remote) k.Mend(c, mend); }
        public override void Dented(int from, DentMsg d) { if (On && cars.TryGetValue(d.car, out var k) && k && k.remote && k.owner == from) k.Dent(d); }
        public override void Shot(int from, ShotMsg s) { if (!On || !bodies[from]) return; if ((s.m - G.cam.transform.position).sqrMagnitude > 700 * 700) return; if (later.Count < 200) later.Add((Wire.Now + .07, from, s)); Alarm(s.m, s.quiet ? 9 : 46); Fire(from); }
        public override void Beam(int from, BeamMsg m) { if (!On || !bodies[from] || (m.a - G.cam.transform.position).sqrMagnitude > 700 * 700) return; Theirs(bodies[from], m); Alarm(m.a, m.gun == 12 || m.gun == 16 ? 14 : 40); Fire(from); }
        public override void Thrown(int from, ThrowMsg t) { if (!On || ghosts.Count > 60) return; ghosts.RemoveAll(g => !g); NetGhost.Make(t, bodies[from], ghosts); Alarm(t.p, 40); Fire(from); }
        public override void Boom(int from, BoomMsg b)
        {
            if (!On) return; NetGhost.Clear(b.p, ghosts); bool may = CanBeHurt(from); float h0 = G.health + G.armor; bool busy = G.busy, keep = Shield; Vector3 near = G.PlayerPos; if (!may) { G.busy = true; Shield = true; }
            try { Combat.Explode(b.p, b.radius, b.power, false, may ? null : G.player.InCar ? G.player.car : null); } finally { if (!may) { G.busy = busy; Shield = keep; } }
            if (may && G.health + G.armor < h0 - .5f) { lastBy = from; lastGun = 5; lastByAt = Wire.Now; if (Dead) Deaths(Wire.Now); } if ((b.p - near).sqrMagnitude < 90 * 90) Alarm(b.p, 60);
        }
        // the victim decides: armour, knock-down, death
        public override void Hit(int from, HitMsg h)
        {
            if (!On || !CanBeHurt(from) || !bodies[from]) return; var p = G.player; lastBy = from; lastGun = h.gun; lastByAt = Wire.Now; var src = bodies[from].At + Vector3.up * 1.2f;
            if (h.kind == HitMsg.FIST) { Sfx.At(Sfx.Punch, G.PlayerPos + Vector3.up, .9f, Random.Range(.9f, 1.1f), 30); G.HurtBullet(Mathf.Min(h.dmg, 25) * .8f, src); if (!G.busy && !p.InCar && Random.value < .28f) p.Collapse(h.dir * 3.2f + Vector3.up, false); }
            else
            {
                float d = Mathf.Min(h.dmg * .5f, h.gun == 3 ? 95 : 80); var bone = p.body.Bone(h.limb == 1 ? "head" : h.limb == 2 ? "upperarm.R" : h.limb == 3 ? "thigh.R" : "chest"); if (bone) Fx.Blood(bone.position, h.dir, h.limb == 1 ? 1.5f : .9f, bone); Sfx.At(Sfx.Flesh, G.PlayerPos + Vector3.up, .8f, Random.Range(.9f, 1.1f), 45); G.HurtBullet(d, src); if (!G.busy && !p.InCar && !p.IsDown && d > 34 && Random.value < .35f) p.Collapse(h.dir * 2.4f, false);
            }
            if (Dead) Deaths(Wire.Now);
        }
        public override void CarHit(int from, CarHitMsg h)
        {
            if (!On || !cars.TryGetValue(h.car, out var k) || !k || k.remote || !k.car || k.car.dead || !(k.traffic && k.car.ai) && !CanBeHurt(from)) return; var at = k.car.transform.TransformPoint(Vector3.ClampMagnitude(h.at, 12)); lastBy = G.player.car == k.car ? from : lastBy; if (G.player.car == k.car) { lastGun = h.gun; lastByAt = Wire.Now; } k.car.Bullet(Mathf.Min(h.dmg, 160), at, false); Sfx.At(Sfx.Clang, at, .5f, Random.Range(.8f, 1.3f), 60); if (G.player.car == k.car && !k.car.tracked && Random.value < .22f) G.HurtBullet(Mathf.Min(h.dmg, 60) * .18f, bodies[from] ? bodies[from].At : at); if (Dead) Deaths(Wire.Now);
        }
        public override void Emote(int from, int kind) { if (On && bodies[from]) bodies[from].Emote(kind); }
        public override void Anim(int from, string clip, bool once) { if (On && bodies[from]) bodies[from].Clip(clip, once); }
        public override void Say(int from, string text) { if (On && bodies[from]) { bodies[from].Say(text); said = text; saidBy = from; } }
        public override void Chat(int from, string text) { if (!On) return; if (Underworld.Net(from, text)) return; Print($"<b>{net.NameOf(from)}:</b> {text}", net.Friend(from) || from == Me ? CREW : Color.white); if (from != Me) Sfx.Play(Sfx.Click, .35f, 1.6f); }
        public override void Killed(int who, int by, int gun)
        {
            if (!On) return; string how = gun == 250 ? "ran over" : gun == 0 ? "knocked out" : gun == 5 ? "blew up" : "shot"; Print(by == Wire.NOBODY ? net.NameOf(who) + " died." : $"{net.NameOf(by)} {how} {net.NameOf(who)}.", by == Me || who == Me ? GOLD : GREY); if (by == Me) { G.hud.HitMark(true); G.hud.Toast($"{how.ToUpperInvariant()} {net.NameOf(who).ToUpperInvariant()}", new Color(1, .4f, .35f)); }
        }
        public override void Money(int from, int n) { if (!On) return; if (Wire.Now - giftAt[from] > 300) { giftAt[from] = Wire.Now; gifts[from] = 0; } gifts[from] += n; if (gifts[from] > 300000) return; G.money += n; G.hud.Toast($"+${n:N0}  FROM {net.NameOf(from).ToUpperInvariant()}", new Color(.5f, 1, .6f)); Print($"{net.NameOf(from)} gave you ${n:N0}.", GREEN); Sfx.Play(Sfx.Cash, .8f); }
        public override void Ping(int from, int kind, Vector3 p) { if (!On || Wire.Now - sentAt[from] < 2) return; sentAt[from] = Wire.Now; pings.RemoveAll(x => x.from == from && x.kind == kind); pings.Add(new Pin { from = from, kind = kind, p = p, until = Wire.Now + 120, label = net.NameOf(from) + (kind == 1 ? "'s car" : kind == 2 ? " is here" : "'s place") }); Notify.Push(net.NameOf(from), kind == 1 ? "sent you the place of a car" : "marked a place for you", CREW); if (!Gps.target.HasValue) Gps.Set(p); }
        public override void Invited(int from) { if (!On || Wire.Now - askedAt[from] < 6) return; askedAt[from] = Wire.Now; Accepts = from; acceptUntil = Wire.Now + 45; Notify.Push(net.NameOf(from), "asks you to join the crew. Press J.", CREW); Print(net.NameOf(from) + " asks you to join the crew. Press J.", CREW); }
        public override void Crew(int id) { if (!On) return; int c = net.members[id].crew; if (id == Me) Print(c == 0 ? "You are on your own now." : "You are in a crew. You cannot hurt each other, and always see each other.", CREW); else if (c != 0 && net.Friend(id)) Print(net.NameOf(id) + " is in your crew.", CREW); }
        public override void Rules() { if (On) Print(Pvp ? "The host: players can hurt each other." : "The host: players cannot hurt each other.", GOLD); }
        public override void Act(ActMsg a) { if (On) Online.Act(a); }
        public override void Ended(string why) { Close(why); }
    }
    static readonly double[] askedAt = new double[Wire.MAX], sentAt = new double[Wire.MAX], giftAt = new double[Wire.MAX]; static readonly int[] gifts = new int[Wire.MAX]; public static string said; public static int saidBy = -1; public static readonly double[] fired = new double[Wire.MAX]; static void Fire(int id) => fired[id] = Wire.Now;

    // ------------------------------------------------------------------ races and the visitors
    public static ActMsg act; public static double actAt; static bool actDone, actPaid; public static string Result; public static int Place; static int count0 = -1;
    public static bool Taking { get { for (int i = 0; i < act.n; i++) if (act.who[i] == Me) return true; return false; } }
    static void Act(ActMsg a)
    {
        int was = act.phase, wasKind = act.kind; act = a; bool fresh = was != a.phase; double t = Wire.Now; if (a.phase == 0) { if (was == 2 && wasKind == 2) G.ClearWanted(); Result = null; return; }
        if (a.phase == 1 && fresh) { actAt = t + a.left; actDone = actPaid = false; Result = null; count0 = -1; if (a.kind == 1 && Taking) Gps.Set(a.goal); G.hud.Toast(a.kind == 1 ? "RACE TO THE MARK" : "THE VISITORS ARE COMING", GOLD); Print(a.kind == 1 ? "A race: whoever gets to the mark on your map first." : "Stay alive for three minutes. The last one standing wins.", GOLD); Sfx.Play(Sfx.Chime, .6f, .8f); }
        else if (a.phase == 2 && fresh) { actAt = t; if (Taking) { G.hud.Big("GO!", GOLD, 1.4f); Sfx.Play(Sfx.Jackpot, .5f, 1.3f); if (a.kind == 2) G.SetStars(6); else if (!Gps.target.HasValue) Gps.Set(a.goal); } }
        else if (a.phase == 3 && fresh)
        {
            if (a.kind == 2) G.ClearWanted(); Place = -1; var b = new System.Text.StringBuilder(); for (int i = 0; i < a.n; i++) { if (a.who[i] == Me) Place = i; string time = $"{a.ms[i] / 60000}:{a.ms[i] / 1000 % 60:00}.{a.ms[i] / 100 % 10}"; b.Append($"{i + 1}.  {net.NameOf(a.who[i])}     {(a.kind == 1 ? a.done[i] ? time : "did not finish" : a.done[i] ? "still standing" : time)}\n"); } Result = b.ToString();
            if (Place >= 0 && !actPaid) { actPaid = true; int pay = a.kind == 1 ? a.done[Place] ? Place == 0 ? 5000 : Place == 1 ? 2500 : 1000 : 0 : Mathf.Min(180, (int)(a.ms[Place] / 1000)) * 40 + (a.done[Place] ? 2500 : 0); if (pay > 0) { G.money += pay; G.hud.Toast($"+${pay:N0}", new Color(.5f, 1, .6f)); Sfx.Play(Sfx.Cash, .8f); } if (Place == 0 && a.n > 1 && (a.done[0] || a.kind == 2)) G.hud.Big("YOU WIN", GOLD, 2.6f); }
        }
    }
    static void ActTick(float dt)
    {
        if (act.phase == 1) { int s = Mathf.CeilToInt((float)(actAt - Wire.Now)); if (s != count0 && s > 0 && s <= 3) { G.hud.Big(s.ToString(), Color.white, .9f); Sfx.Play(Sfx.Click, .8f, .7f); } count0 = s; }
        if (act.phase != 2 || actDone || !Taking) return; uint ms = (uint)((Wire.Now - actAt) * 1000);
        if (act.kind == 1) { var d = G.PlayerPos - act.goal; d.y = 0; if (d.magnitude < 18) { actDone = true; net.SendActDone(1, ms); G.hud.Big("FINISH", GOLD, 2); Sfx.Play(Sfx.Jackpot, .7f); if (Gps.target.HasValue && (Gps.target.Value - act.goal).sqrMagnitude < 400) Gps.Clear(); } }
        else if (G.busy) { actDone = true; net.SendActDone(2, ms); } else if (G.wanted < 6 && Wire.Now - actAt > 3) G.SetStars(6);
    }
    public static bool StartRace() { if (!Hosting || act.phase != 0) return false; if (!Gps.target.HasValue) { Status = "Set a waypoint on the map first (M)."; return false; } net.SendActStart(1, Gps.target.Value); return true; }
    public static bool StartSurvive() { if (!Hosting || act.phase != 0) return false; net.SendActStart(2, G.PlayerPos); return true; }

    // ------------------------------------------------------------------ talking: a line at the bottom left, the menu next to a player, emotes
    public static readonly Color GOLD = new Color(1f, .82f, .48f), GREY = new Color(.8f, .8f, .82f), GREEN = new Color(.55f, 1f, .65f), CREW = new Color(.45f, .85f, 1f); public static Color ColorOf(int id) => Color.HSVToRGB(Mathf.Repeat(.08f + id * .137f, 1), .62f, 1);
    public class Line { public string text; public Color c; public double at; } public static readonly List<Line> lines = new List<Line>(); public static readonly NetText chat = new NetText { max = Wire.CHAT }; static int freeAt = -1, shutAt = -1; static bool talkMine; public static bool Typing => chat.on; static float emoteT; public static NetBody target;
    public static void Print(string s, Color c) { lines.Add(new Line { text = s, c = c, at = Wire.Now }); if (lines.Count > 60) lines.RemoveAt(0); }
    public static bool CanType => On && G.started && !G.menu && !G.paused && !G.mapOpen && !G.hud.Talking && !Phone.IsOpen && !(Services.Cab != null && Services.Cab.Riding);
    public static void StartTyping() { if (!CanType) return; chat.Begin(""); G.menu = true; G.hud.Prompt(null); }
    public static void StopTyping() { if (!chat.on) return; chat.End(); freeAt = Time.frameCount + 1; }
    public static void SendTyped() { var t = Wire.Clean(chat.text, Wire.CHAT); StopTyping(); if (t.Length > 0 && On) net.SendChat(t); }
    static double tabAt;      // Tab: held it shows the players, a tap hides the help line as everywhere else
    static void Keys()
    {
        // the key that ended the line must not do anything else in the same frame
        if (shutAt >= 0 && Time.frameCount >= shutAt) { shutAt = -1; if (talkMine && G.hud.Talking) G.hud.EndTalk(); talkMine = false; } if (talkMine && !G.hud.Talking) talkMine = false;
        if (freeAt >= 0 && Time.frameCount >= freeAt) { freeAt = -1; if (!chat.on && Shops.open == null) G.menu = false; } var k = Keyboard.current; if (k == null) return; if (talkMine && k.escapeKey.wasPressedThisFrame) shutAt = Time.frameCount + 1; if (chat.on) { G.menu = true; if (k.escapeKey.wasPressedThisFrame) StopTyping(); else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) SendTyped(); else chat.Tick(); return; }
        if (freeAt >= 0) return; if (CanType && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.slashKey.wasPressedThisFrame)) { StartTyping(); chat.skip = true; return; }
        bool free = !G.menu && !G.paused && !G.mapOpen && !G.hud.Talking && !G.busy && !Phone.IsOpen; target = free ? Near() : null; if (!free) return; if (k.tabKey.wasPressedThisFrame) tabAt = Wire.Now; if (k.tabKey.wasReleasedThisFrame && Wire.Now - tabAt < .25) G.hud.ToggleHelp(); if (k.jKey.wasPressedThisFrame && Invite >= 0) Accept(); if (k.bKey.wasPressedThisFrame && !G.player.InCar && !G.player.IsDown && !G.player.Swimming) EmoteMenu(); if (k.yKey.wasPressedThisFrame && target && Friends.ringing == null && !(Npcs.target && (Npcs.target.transform.position - G.PlayerPos).sqrMagnitude < (target.At - G.PlayerPos).sqrMagnitude)) PlayerMenu(target.id);
    }
    static NetBody Near() { var p = G.player; if (p.IsDown) return null; var pp = G.PlayerPos; var cf = G.cam.transform.forward; cf.y = 0; NetBody best = null; float bs = 1e9f; foreach (var b in bodies) { if (!b || !b.shown) continue; var v = b.At - pp; v.y = 0; float d = v.magnitude; bool same = p.InCar && b.Ride && b.Ride.car == p.car; if (!same && (d > 3.2f || p.InCar)) continue; float a = d < .6f || same ? 0 : Vector3.Angle(cf, v); if (a > 55) continue; float s = d + a * .03f; if (s < bs) { bs = s; best = b; } } return best; }
    public static void Accept() { int f = Invite; if (f < 0) return; Accepts = -1; net.SendCrew(1, f); }
    static void Menu(string who, string line, List<(string label, Action act)> all, int page = 0)
    {
        talkMine = true; if (all.Count <= 4) { G.hud.Talk(who, line, all); return; } int pages = (all.Count + 2) / 3; page %= pages; var o = new List<(string, Action)>(); for (int i = page * 3; i < all.Count && i < page * 3 + 3; i++) o.Add(all[i]); o.Add(("<color=#ffd27a>More ...</color>", () => Menu(who, line, all, page + 1))); talkMine = true; G.hud.Talk(who, line, o);
    }
    public static void EmoteMenu() { var l = new List<(string, Action)>(); for (int i = 0; i < EMOTES.Length; i++) { int k = i; l.Add((EMOTES[i].name, () => DoEmote(k))); } Menu("Emotes", "", l); }
    public static void DoEmote(int k) { var p = G.player; if (p.InCar || p.IsDown) return; var e = EMOTES[k]; var bp = BodyPose.On(p.body); bp.at = p.transform.position + Vector3.up * 1.5f + G.cam.transform.forward * 20; bp.Set(e.pose, e.secs); emoteT = e.secs; if (On) net.SendEmote(k); }
    public static List<(string label, Action act)> PlayerActions(int id)
    {
        var l = new List<(string, Action)>(); string n = net.NameOf(id); bool friend = net.Friend(id); foreach (int m in new[] { 100, 1000, 10000 }) { int k = m; if (G.money >= k) l.Add(($"Give ${k:N0}", () => Give(id, k))); } if (friend) l.Add(("Leave the crew", () => net.SendCrew(2, 0))); else l.Add(("Ask them into your crew", () => { net.SendCrew(0, id); Print("Asked " + n + " to join your crew.", CREW); }));
        l.Add(("Send the place where you are", () => Send(id, 2, G.PlayerPos))); if (Gps.target.HasValue) l.Add(("Send your waypoint", () => Send(id, 0, Gps.target.Value))); var c = MyCar(); if (c) l.Add(("Send the place of your car", () => Send(id, 1, c.transform.position))); l.Add(("Wave", () => DoEmote(0))); return l;
    }
    static Car MyCar() { Car best = null; float bd = 1e9f; foreach (var c in Car.all) if (c && !c.dead && c != G.player.car && (c.owned || c.net && c.net.Mine)) { float d = (c.transform.position - G.PlayerPos).sqrMagnitude; if (d < bd) { bd = d; best = c; } } return best; }
    public static void PlayerMenu(int id) { var m = net.members[id]; if (m == null) return; Menu(m.name, net.Friend(id) ? "In your crew." : Pvp ? "Not in your crew." : "What is it?", PlayerActions(id)); }
    static double giveAt; public static bool Give(int id, int n) { if (!On || n <= 0 || G.money < n || net.members[id] == null || id == Me) return false; if (Wire.Now < giveAt) { G.hud.Toast("ONE MOMENT", GREY); return false; } giveAt = Wire.Now + 1.2; G.money -= n; net.SendMoney(id, n); G.hud.Toast($"-${n:N0}  TO {net.NameOf(id).ToUpperInvariant()}", GOLD); Sfx.Play(Sfx.Cash, .6f, .9f); return true; }
    public static void Send(int id, int kind, Vector3 p) { if (!On || net.members[id] == null) return; net.SendPing(id, kind, p); G.hud.Toast("SENT TO " + net.NameOf(id).ToUpperInvariant(), CREW); }
    public static void Kick(int id) { if (Hosting) net.SendKick(id); }

    // ------------------------------------------------------------------ started from the command line: -nethost [-netport n] [-netpass x] [-netpvp 0] / -netjoin address, -netname x
    static bool flagged; static string Arg(string[] a, string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length && !a[i + 1].StartsWith("-") ? a[i + 1] : null; }
    public static bool FlagHost, FlagTest; public static string FlagJoin; public static int FlagPort = Wire.PORT;
    public static void ReadFlags() { var a = Environment.GetCommandLineArgs(); FlagTest = Array.IndexOf(a, "-autotest") >= 0; FlagHost = Array.IndexOf(a, "-nethost") >= 0; FlagJoin = Arg(a, "-netjoin"); if (int.TryParse(Arg(a, "-netport"), out int p) && p > 0 && p < 65536) FlagPort = p; var n = Arg(a, "-netname"); if (n != null) myName = Wire.Name(n); var w = Arg(a, "-netpass"); if (w != null) HostPassword = JoinPassword = w; if (Arg(a, "-netpvp") == "0") WantPvp = false; }
    // in a test run the test itself decides when to begin
    static void Flags() { if (flagged || !G || !G.ready || !G.hud) return; flagged = true; ReadFlags(); if (FlagTest) return; if (FlagHost) Host(FlagPort); else if (FlagJoin != null) JoinTyped(FlagJoin.Contains(":") || FlagPort == Wire.PORT ? FlagJoin : FlagJoin + ":" + FlagPort, JoinPassword); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot() { var g = new GameObject("Online"); Object.DontDestroyOnLoad(g); g.AddComponent<OnlineEarly>(); g.AddComponent<OnlineLate>(); }
}

// Before everything else in a frame: what has arrived, and the keys.
[DefaultExecutionOrder(-60)]
public class OnlineEarly : MonoBehaviour { float errT; void Update() { if (!Game.I) return; try { Online.Early(Mathf.Min(.1f, Time.unscaledDeltaTime)); } catch (Exception x) { if (Time.unscaledTime > errT) { errT = Time.unscaledTime + 2; Debug.LogException(x); } } } void OnApplicationQuit() { Online.Close(null); } }
// After the camera has moved: what we send, name tags, chat.
[DefaultExecutionOrder(150)]
public class OnlineLate : MonoBehaviour { float errT; void LateUpdate() { if (!Game.I) return; try { Online.Late(Mathf.Min(.1f, Time.unscaledDeltaTime)); if (Game.I.hud) Game.I.hud.OnlineTick(); } catch (Exception x) { if (Time.unscaledTime > errT) { errT = Time.unscaledTime + 2; Debug.LogException(x); } } } }

// Somebody else's grenade, rocket, shell or plasma bolt in the air: only to be seen. What it does comes as an explosion of its own.
public class NetGhost : MonoBehaviour
{
    int kind; Vector3 v; float life, puff;
    public static void Make(ThrowMsg t, NetBody by, List<GameObject> list)
    {
        if (t.kind == 3) { if (by && !by.Seated && by.armed.gun == Gun.Plasma) by.armed.Kick(.8f); Sfx.At(Sfx.ShotPlasma, t.p, .75f, Random.Range(.95f, 1.05f), 380); } else if (t.kind == 1) { Sfx.At(Sfx.ShotRocket, t.p, .75f, 1, 420); Fx.Muzzle(t.p, t.v.normalized, 1.6f); if (by) by.armed.Kick(3); } else if (t.kind == 2) { Sfx.At(Sfx.ShotCannon, t.p, 1, Random.Range(.93f, 1.05f), 900); Fx.Muzzle(t.p, t.v.normalized, 4.5f); Fx.Light(t.p, new Color(1, .75f, .4f), 160, 40, .12f); }
        var go = new GameObject(new[] { "their grenade", "their rocket", "their shell", "their bolt", "their shell", "their limpet", "their hole" }[t.kind]); go.transform.position = t.p; if (t.v.sqrMagnitude > .1f) go.transform.rotation = Quaternion.LookRotation(t.v); var g = go.AddComponent<NetGhost>(); g.kind = t.kind; g.v = t.v; g.life = t.kind == 0 ? 3.1f : t.kind == 3 ? 3.4f : t.kind == 5 ? 60 : 6; list.Add(go);
        if (t.kind == 6) { Object.Destroy(go); list.Add(Hole.Throw(t.p, t.v, false, true).gameObject); return; } if (t.kind == 4) { Sfx.At(Sfx.AirPop, t.p, .8f, .66f, 220); if (by) by.armed.Kick(2); }
        if (t.kind == 0 || t.kind == 5) { Combat.Model(t.kind == 5 ? "wpn_sticky" : "wpn_grenade", go.transform); go.layer = Game.LCar; var rb = go.AddComponent<Rigidbody>(); rb.mass = .4f; rb.linearVelocity = t.v; rb.angularVelocity = Random.insideUnitSphere * 12; rb.angularDamping = 1.2f; rb.linearDamping = .15f; rb.collisionDetectionMode = CollisionDetectionMode.Continuous; var c = go.AddComponent<SphereCollider>(); c.radius = .06f; c.sharedMaterial = new PhysicsMaterial { bounciness = .32f, dynamicFriction = .6f, staticFriction = .6f }; }
        else if (t.kind == 3) { var lr = go.AddComponent<LineRenderer>(); lr.sharedMaterial = Fx.PlasmaMat; lr.positionCount = 2; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.widthMultiplier = .16f; lr.startColor = new Color(.25f, 1f, .5f, 0); lr.endColor = new Color(.75f, 1f, .85f, 1); var d = t.v.normalized; lr.SetPosition(0, t.p - d); lr.SetPosition(1, t.p); go.layer = Game.LFx; Fx.PlasmaMuzzle(t.p, d, 1); } else Combat.Model("prop_rocket", go.transform);
    }
    // the real thing went off here
    public static void Clear(Vector3 p, List<GameObject> list) { GameObject best = null; float bd = 14 * 14; foreach (var g in list) if (g && !g.GetComponent<LineRenderer>()) { float d = (g.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = g; } } if (best) Destroy(best); }
    void Update()
    {
        float dt = Time.deltaTime; life -= dt; if (life <= 0 || transform.position.y < -20) { Destroy(gameObject); return; } if (kind == 0 || kind == 5) return; if (kind != 3) v += Vector3.down * (kind == 4 ? 11 : 1.2f) * dt; var step = v * dt;
        if (Physics.Raycast(transform.position, v.normalized, out var h, step.magnitude + .05f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) && life < (kind == 3 ? 3.38f : 5.95f)) { if (kind == 3) { Fx.PlasmaHit(h.point, h.normal, 1, false); Sfx.At(Sfx.PlasmaHit, h.point, .7f, Random.Range(.9f, 1.15f), 130); } Destroy(gameObject); return; }
        transform.position += step; if (kind == 3) { var d = v.normalized; var lr = GetComponent<LineRenderer>(); lr.SetPosition(0, transform.position - d * 1.1f); lr.SetPosition(1, transform.position); return; } transform.rotation = Quaternion.LookRotation(v); puff -= dt; if (kind == 1 && puff <= 0) { puff = .022f; Fx.Smoke(transform.position - v.normalized * .4f, -v * .02f, .5f, .75f, 1.6f); Fx.Fire(transform.position - v.normalized * .3f, -v * .05f, .28f); }
    }
}

// A line somebody types into: chat, names, addresses, passwords.
public sealed class NetText
{
    public string text = ""; public int max = 40; public bool on, skip; public Func<char, bool> allow; Keyboard kb; float rep; static Keyboard K => Keyboard.current;
    public void Begin(string s) { text = s ?? ""; on = true; skip = false; Hook(); } public void End() { on = false; Unhook(); }
    void Hook() { if (kb == K) return; Unhook(); kb = K; if (kb != null) kb.onTextInput += Char; } void Unhook() { if (kb != null) kb.onTextInput -= Char; kb = null; }
    void Char(char c) { if (!on) return; if (skip) return; Type(c); }
    public void Type(char c) { if (c < 32 || c == 127 || c >= 0xE000 && c <= 0xF8FF || c == '<' || c == '>' || text.Length >= max || allow != null && !allow(c)) return; text += c; }
    public void Type(string s) { foreach (char c in s) Type(c); }
    // backspace (held: again and again) and pasting; call it every frame while somebody types
    public void Tick()
    {
        skip = false; Hook(); var k = K; if (k == null) return; if (k.backspaceKey.wasPressedThisFrame) { Back(); rep = .42f; } else if (k.backspaceKey.isPressed) { rep -= Time.unscaledDeltaTime; if (rep <= 0) { rep = .04f; Back(); } }
        bool cmd = k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed; if (cmd && k.vKey.wasPressedThisFrame) { var s = GUIUtility.systemCopyBuffer ?? ""; Type(s.Length > 200 ? s.Substring(0, 200) : s); }
    }
    public void Back() { if (text.Length > 0) text = text.Substring(0, text.Length - 1); }
}
