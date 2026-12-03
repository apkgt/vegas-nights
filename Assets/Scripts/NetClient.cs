using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using UnityEngine;

// What happens in a session, for whoever wants to know (the game, or the test's robot).
public abstract class NetEvents
{
    public virtual void Entered(NetClient c) { }                     // we are in, the list of players is known
    public virtual void Joined(int id) { } public virtual void Left(int id, byte why) { } public virtual void Looks(int id) { }
    public virtual void Posed(int id, PoseMsg p) { } public virtual void Rode(int id, RideMsg c) { }
    public virtual void CarNew(NetCarInfo c) { } public virtual void CarOwner(uint id, int owner, int driver) { } public virtual void CarGone(uint id) { } public virtual void CarDead(int from, uint id) { } public virtual void CarPaint(uint id, Color c, bool mend) { }
    public virtual void Dented(int from, DentMsg d) { } public virtual void Shot(int from, ShotMsg s) { } public virtual void Beam(int from, BeamMsg b) { } public virtual void Hit(int from, HitMsg h) { } public virtual void CarHit(int from, CarHitMsg h) { } public virtual void Boom(int from, BoomMsg b) { } public virtual void Thrown(int from, ThrowMsg t) { }
    public virtual void Emote(int from, int kind) { } public virtual void Anim(int from, string clip, bool once) { } public virtual void Say(int from, string text) { } public virtual void Chat(int from, string text) { }
    public virtual void Killed(int who, int by, int gun) { } public virtual void Money(int from, int amount) { } public virtual void Ping(int from, int kind, Vector3 p) { } public virtual void Invited(int from) { } public virtual void Crew(int id) { }
    public virtual void Clock(float hours) { } public virtual void Act(ActMsg a) { } public virtual void Rules() { } public virtual void Ended(string why) { }
}

// Online mode, a player's side: knocks at a host's door, and once inside sends and receives. The same class is used by the game of the
// host (through memory), by everybody else (through the network) and by the robot of the automated test.
public sealed class NetClient
{
    public sealed class Member { public string name; public LookMsg look; public byte crew; public int kills, deaths, ping; public PoseMsg pose; public bool posed; public double at; }
    public enum S { Looking, Knocking, Password, Login, In, Ended } public S state { get; private set; } public string why = ""; public int id; public bool host, pvp; public string game = ""; public readonly Member[] members = new Member[Wire.MAX]; public readonly Dictionary<uint, NetCarInfo> cars = new Dictionary<uint, NetCarInfo>(); public float clock; public double clockAt = -1; public ActMsg act; public Vector3? near;
    readonly NetEvents ev; NetPipe pipe; NetConn conn; NetSock sock; IPEndPoint to; Task<IPAddress[]> dns; int port; string name, password = ""; LookMsg look; readonly byte[] nonce = Wire.Random(16); byte[] cookie, salt, key; bool locked; double since, sentAt; readonly NetWriter w = new NetWriter(); readonly NetReader r = new NetReader(); readonly NetGate[] gates = new NetGate[64]; public float timeout = 8; static readonly ulong ticket0 = Wire.Random64(); public ulong ticket = ticket0; public int Bad, Dropped; public double now;
    public float Ping => pipe != null ? pipe.ping : 0; public bool In => state == S.In; public int Players { get { int n = 0; foreach (var m in members) if (m != null) n++; return n; } } public Member Mine => In ? members[id] : null; public int Resent => conn != null ? conn.resent : 0; public int Backlog => conn != null ? conn.Backlog : 0;
    public string NameOf(int i) => i >= 0 && i < members.Length && members[i] != null ? members[i].name : "Somebody"; public bool Friend(int i) => Mine != null && i != id && i >= 0 && i < members.Length && members[i] != null && Mine.crew != 0 && members[i].crew == Mine.crew;

    NetClient(NetEvents e) { ev = e; }
    // the host's own game
    internal static NetClient Local(NetPipe p, string game, bool pvp, string name, LookMsg look, NetEvents e)
    {
        var c = new NetClient(e) { pipe = p, host = true, game = game, pvp = pvp, name = name, look = look, state = S.In }; c.members[0] = new Member { name = name, look = look }; p.on = c.From; return c;
    }
    // another computer. A name is looked up on another thread
    public static NetClient Join(string address, int port, string name, string password, LookMsg look, NetEvents e, ulong ticket = 0)
    {
        var c = new NetClient(e) { name = Wire.Name(name), password = password ?? "", look = look, port = port, state = S.Looking, since = Wire.Now }; if (ticket != 0) c.ticket = ticket; if (IPAddress.TryParse(address, out var ip)) c.Found(ip); else try { c.dns = Dns.GetHostAddressesAsync(address); } catch (Exception) { c.End("That address does not exist."); } return c;
    }
    void Found(IPAddress ip) { if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) { End("Only addresses like 192.168.1.20 work."); return; } try { sock = new NetSock(0); } catch (Exception) { End("No network on this computer."); return; } to = new IPEndPoint(ip, port); state = S.Knocking; since = Wire.Now; sentAt = -9; }
    public void GivePassword(string p) { if (state != S.Password) return; password = p ?? ""; key = null; state = S.Knocking; since = Wire.Now; sentAt = -9; }
    void End(string reason) { if (state == S.Ended) return; bool was = state == S.In; state = S.Ended; why = reason; sock?.Dispose(); pipe?.Close(); ev.Ended(reason); }
    public void Leave()
    {
        if (state == S.Ended) return; if (conn != null && sock != null) { conn.Tick(Wire.Now); w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.BYE).U64(conn.Token).U8(0); for (int k = 0; k < 3; k++) sock.Send(w.b, w.n, to); } state = S.Ended; why = "left"; sock?.Dispose(); pipe?.Close();
    }
    // the plug is pulled: no goodbye (automated test)
    public void Vanish() { if (state == S.Ended) return; state = S.Ended; sock?.Dispose(); pipe?.Close(); }
    public void Raw(byte[] b, int n) { sock?.Send(b, n, to); } public void Junk(byte[] b) { if (In) pipe.Send(b, b.Length, false); } public ulong Token => conn != null ? conn.Token : 0;

    public void Tick(double t)
    {
        now = t; if (state == S.Ended) return;
        if (state == S.Looking) { if (dns != null && dns.IsCompleted) { IPAddress ip = null; if (!dns.IsFaulted && !dns.IsCanceled) foreach (var a in dns.Result) if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { ip = a; break; } dns = null; if (ip == null) { End("That address does not exist."); return; } Found(ip); } else if (now - since > 8) End("That address could not be found."); return; }
        if (sock != null) { int guard = 800; while (guard-- > 0 && state != S.Ended && sock.Get(out var g)) if (g.from.Equals(to)) Datagram(g); else Dropped++; } if (state == S.Ended) return;
        if (state == S.In) { pipe.Tick(now); if (pipe.broken) End(pipe.why.Length > 0 ? pipe.why : "Connection lost."); return; }
        if (state == S.Password) return; if (now - since > 7) { End("No answer. Is the address right, and is UDP port " + port + " open on the host's side?"); return; } if (now - sentAt < .35) return; sentAt = now;
        if (state == S.Knocking) { w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.HELLO).U16((ushort)Wire.VERSION).Raw(nonce); while (w.n < 220) w.U8((byte)0); sock.Send(w.b, w.n, to); }
        else if (state == S.Login)
        {
            if (key == null) key = Wire.Key(password, salt); w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.LOGIN).U16((ushort)Wire.VERSION).Raw(nonce).Raw(cookie).Raw(Wire.Proof(key, nonce, cookie)).U64(ticket).Str(name, Wire.NAME); look.W(w); sock.Send(w.b, w.n, to);
        }
    }
    void Datagram(NetSock.Gram g)
    {
        byte kind = g.b[2]; if (kind == Wire.DATA) { conn?.Receive(g.b, g.n, now); return; }
        r.Set(g.b, 3, g.n - 3); if (kind == Wire.BYE) { if (conn != null && r.U64() == conn.Token) { byte y = r.U8(); if (r.Done) End(y == NetServer.L_KICKED ? "The host asked you to leave." : y == NetServer.L_CLOSED ? "The host has closed the game." : y == NetServer.L_FLOOD ? "The host's computer could not understand this one." : "Connection lost."); } return; }
        var n = r.Raw(16); if (r.bad || !Wire.Same(n, nonce)) return;
        if (kind == Wire.CHALLENGE && state == S.Knocking) { cookie = r.Raw(16); salt = r.Raw(16); locked = r.Flag(); int ver = r.U16(); if (!r.Done) return; if (ver != Wire.VERSION) { End("That game runs another version of Vegas Nights."); return; } if (locked && password.Length == 0) { state = S.Password; return; } state = S.Login; since = now; sentAt = -9; key = null; }
        else if (kind == Wire.REFUSE && (state == S.Knocking || state == S.Login)) { byte y = r.U8(); if (!r.Done) return; if (y == NetServer.R_PASSWORD) { password = ""; state = S.Password; why = "Wrong password."; return; } End(y == NetServer.R_VERSION ? "That game runs another version of Vegas Nights." : y == NetServer.R_FULL ? "That game is full." : y == NetServer.R_KICKED ? "The host asked you to leave. Try again in a minute." : y == NetServer.R_TRIES ? "Too many wrong passwords. Wait a moment." : "The host did not let you in."); }
        else if (kind == Wire.WELCOME && state == S.Login) { ulong token = r.U64(); byte me = r.U8(); if (!r.Done || token == 0 || me < 1 || me >= Wire.MAX) return; id = me; conn = new NetConn(token, (b, k) => sock.Send(b, k, to)) { timeout = timeout }; conn.on = From; pipe = conn; state = S.In; }
    }

    // ------------------------------------------------------------------ what comes from the host: checked just as hard as what comes to the host
    static void Rate(NetM m, out float per, out float burst) { switch (m) { case NetM.Pose: per = 400; burst = 250; break; case NetM.Ride: per = 900; burst = 500; break; case NetM.Shot: per = 160; burst = 120; break; case NetM.Beam: per = 100; burst = 80; break; case NetM.Boom: per = 20; burst = 30; break; case NetM.Throw: per = 40; burst = 40; break; case NetM.Hit: case NetM.CarHit: per = 120; burst = 60; break; case NetM.CarNew: per = 60; burst = 80; break; case NetM.CarGone: case NetM.CarOwner: per = 60; burst = 120; break; case NetM.Chat: per = 10; burst = 30; break; case NetM.Say: per = 8; burst = 16; break; case NetM.Money: per = 4; burst = 8; break; default: per = 60; burst = 80; break; } }
    void From(byte[] b, int off, int len)
    {
        if (state != S.In) return; r.Set(b, off, len); var m = (NetM)r.U8(); int f = r.U8(); if ((int)m >= gates.Length || f >= Wire.MAX || r.bad) { Bad++; return; } Rate(m, out float per, out float burst); if (!gates[(int)m].Pass(now, per, burst)) { Dropped++; return; }
        try { if (!Handle(m, f)) Bad++; } catch (Exception x) { Bad++; if (Bad < 20) Debug.LogWarning("[NET] " + x); }
    }
    bool Handle(NetM m, int f)
    {
        var who = members[f];
        switch (m)
        {
            case NetM.Roster:
                {
                    id = f; pvp = r.Flag(); game = r.Str(24); int n = r.Below(Wire.MAX + 1); var l = new Member[Wire.MAX]; for (int i = 0; i < n; i++) { int k = r.Below(Wire.MAX); l[k] = new Member { name = Wire.Name(r.Str(Wire.NAME)), look = LookMsg.R(r), crew = r.U8(), kills = r.U16(), deaths = r.U16() }; } bool there = r.Flag(); var p = r.Pos(); if (!r.Done || l[f] == null) return false; for (int i = 0; i < l.Length; i++) members[i] = l[i]; near = there ? p : (Vector3?)null; ev.Entered(this); return true;
                }
            case NetM.Joined: { var q = new Member { name = Wire.Name(r.Str(Wire.NAME)), look = LookMsg.R(r), crew = r.U8() }; if (!r.Done) return false; members[f] = q; ev.Joined(f); return true; }
            case NetM.Left: { byte y = r.U8(); if (!r.Done) return false; if (who == null || f == id) return true; ev.Left(f, y); members[f] = null; return true; }
            case NetM.Look: { var q = LookMsg.R(r); if (!r.Done) return false; if (who != null) { who.look = q; ev.Looks(f); } return true; }
            case NetM.Stats: { int n = r.Below(Wire.MAX + 1); for (int i = 0; i < n; i++) { int k = r.Below(Wire.MAX); int ping = r.U16(), kl = r.U16(), dt = r.U16(); byte crew = r.U8(); if (r.bad) return false; var q = members[k]; if (q == null) continue; q.ping = ping; q.kills = kl; q.deaths = dt; } return r.Done; }
            case NetM.Pose: { var p = PoseMsg.R(r); if (!r.Done) return false; if (who == null || f == id) return true; if (who.posed && !Wire.Later(p.t, who.pose.t)) return true; who.pose = p; who.posed = true; who.at = now; ev.Posed(f, p); return true; }
            case NetM.Ride: { var c = RideMsg.R(r); if (!r.Done) return false; if (f == id || !cars.TryGetValue(c.id, out var i) || i.owner != f) return true; i.driver = c.Is(NetBit.DRIVER) ? (byte)f : Wire.NOBODY; i.p = c.p; i.q = c.q; cars[c.id] = i; ev.Rode(f, c); return true; }
            case NetM.CarNew: { var c = NetCarInfo.R(r); if (!r.Done) return false; if (c.id == 0 || cars.Count >= 200 || cars.ContainsKey(c.id) || c.owner == id && !host) return true; cars[c.id] = c; ev.CarNew(c); return true; }
            case NetM.CarOwner: { uint k = r.U32(); byte o = r.Below(Wire.MAX), d = r.U8(); if (!r.Done) return false; if (!cars.TryGetValue(k, out var i)) return true; i.owner = o; i.driver = d; cars[k] = i; ev.CarOwner(k, o, d); return true; }
            case NetM.CarGone: { uint k = r.U32(); if (!r.Done) return false; cars.Remove(k); ev.CarGone(k); return true; }
            case NetM.CarDead: { uint k = r.U32(); if (!r.Done) return false; if (cars.TryGetValue(k, out var i)) { i.flags |= NetCarInfo.DEAD; i.driver = Wire.NOBODY; cars[k] = i; ev.CarDead(f, k); } return true; }
            case NetM.CarPaint: { uint k = r.U32(); var c = r.Col(); bool mend = r.Flag(); if (!r.Done) return false; if (cars.TryGetValue(k, out var i)) { i.paint = c; cars[k] = i; ev.CarPaint(k, c, mend); } return true; }
            case NetM.CarDent: { var d = DentMsg.R(r); if (!r.Done) return false; ev.Dented(f, d); return true; }
            case NetM.Shot: { var q = ShotMsg.R(r); if (!r.Done) return false; if (who != null && f != id) ev.Shot(f, q); return true; }
            case NetM.Hit: { var q = HitMsg.R(r); if (!r.Done) return false; if (who != null && f != id && q.to == id && pvp && !Friend(f)) { q.dmg = Mathf.Min(q.dmg, HitMsg.Most(q.kind, q.gun)); ev.Hit(f, q); } return true; }
            case NetM.CarHit: { var q = CarHitMsg.R(r); if (!r.Done) return false; if (who != null && f != id && pvp && !Friend(f)) ev.CarHit(f, q); return true; }
            case NetM.Boom: { var q = BoomMsg.R(r); if (!r.Done) return false; if (f != id) ev.Boom(f, q); return true; }
            case NetM.Throw: { var q = ThrowMsg.R(r); if (!r.Done) return false; if (f != id) ev.Thrown(f, q); return true; }
            case NetM.Beam: { var q = BeamMsg.R(r); if (!r.Done) return false; if (f != id && BeamMsg.Ok(q.gun)) ev.Beam(f, q); return true; }
            case NetM.Emote: { int k = r.Below(32); if (!r.Done) return false; if (who != null) ev.Emote(f, k); return true; }
            case NetM.Anim: { string t = Wire.Clip(r.Str(16)); bool once = r.Flag(); if (!r.Done) return false; if (who != null) ev.Anim(f, t, once); return true; }
            case NetM.Say: { string t = r.Str(Wire.SAY); if (!r.Done) return false; if (who != null && t.Length > 0) ev.Say(f, t); return true; }
            case NetM.Chat: { string t = r.Str(Wire.CHAT); if (!r.Done) return false; if (who != null && t.Length > 0) ev.Chat(f, t); return true; }
            case NetM.Killed: { int by = r.U8(), gun = r.U8(); if (!r.Done) return false; if (who != null) ev.Killed(f, by < Wire.MAX && members[by] != null ? by : Wire.NOBODY, gun); return true; }
            case NetM.Money: { int t = r.Below(Wire.MAX); uint n = r.U32(); if (!r.Done) return false; if (who != null && t == id && n > 0 && n <= 100000) ev.Money(f, (int)n); return true; }
            case NetM.Ping: { r.U8(); int k = r.Below(3); var p = r.Pos(); if (!r.Done) return false; if (who != null) ev.Ping(f, k, p); return true; }
            case NetM.Crew: { byte op = r.Below(3); r.U8(); if (!r.Done) return false; if (who != null && op == 0) ev.Invited(f); return true; }
            case NetM.CrewSet: { byte c = r.U8(); if (!r.Done) return false; if (who != null) { who.crew = c; ev.Crew(f); } return true; }
            case NetM.Rules: { pvp = r.Flag(); game = r.Str(24); if (!r.Done) return false; ev.Rules(); return true; }
            case NetM.Clock: { float h = r.F32(0, 24); if (!r.Done) return false; clock = h; clockAt = now; ev.Clock(h); return true; }
            case NetM.Act: { var a = ActMsg.R(r); if (!r.Done) return false; act = a; ev.Act(a); return true; }
            default: return false;
        }
    }

    // ------------------------------------------------------------------ what we send
    void Out(bool reliable) { if (In) pipe.Send(w, reliable); }
    NetWriter W(NetM m) => w.Start(m, id);
    public void SendPose(PoseMsg p) { p.W(W(NetM.Pose)); Out(false); if (Mine != null) { Mine.pose = p; Mine.posed = true; } } public void SendRide(RideMsg c) { c.W(W(NetM.Ride)); Out(false); if (cars.TryGetValue(c.id, out var i)) { i.p = c.p; i.q = c.q; i.driver = c.Is(NetBit.DRIVER) ? (byte)id : Wire.NOBODY; cars[c.id] = i; } } public void SendShot(ShotMsg s) { s.W(W(NetM.Shot)); Out(false); } public void SendLook(LookMsg l) { look = l; if (Mine != null) Mine.look = l; l.W(W(NetM.Look)); Out(true); }
    public void SendChat(string t) { W(NetM.Chat).Str(t, Wire.CHAT); Out(true); } public void SendSay(string t) { W(NetM.Say).Str(t, Wire.SAY); Out(true); } public void SendEmote(int k) { W(NetM.Emote).U8(k); Out(true); } public void SendAnim(string clip, bool once) { W(NetM.Anim).Str(Wire.Clip(clip), 16).Flag(once); Out(true); }
    public void SendHit(HitMsg h) { h.W(W(NetM.Hit)); Out(true); } public void SendCarHit(CarHitMsg h) { h.W(W(NetM.CarHit)); Out(true); } public void SendBoom(BoomMsg b) { b.W(W(NetM.Boom)); Out(true); } public void SendBeam(BeamMsg b) { b.W(W(NetM.Beam)); Out(false); } public void SendThrow(ThrowMsg t) { t.W(W(NetM.Throw)); Out(true); } public void SendDent(DentMsg d) { d.W(W(NetM.CarDent)); Out(false); }
    public void SendCar(NetCarInfo c) { c.owner = (byte)id; cars[c.id] = c; c.W(W(NetM.CarNew)); Out(true); } public void SendTake(uint car, bool drive = true) { W(NetM.CarTake).U32(car).Flag(drive); Out(true); } public void SendGone(uint car) { cars.Remove(car); W(NetM.CarGone).U32(car); Out(true); } public void SendDead(uint car) { if (cars.TryGetValue(car, out var i)) { i.flags |= NetCarInfo.DEAD; cars[car] = i; } W(NetM.CarDead).U32(car); Out(true); } public void SendPaint(uint car, Color c, bool mend) { W(NetM.CarPaint).U32(car).Col(c).Flag(mend); Out(true); }
    public void SendKilled(int by, int gun) { W(NetM.Killed).U8(by).U8(gun); Out(true); } public void SendMoney(int to2, int n) { W(NetM.Money).U8(to2).U32((uint)n); Out(true); } public void SendPing(int to2, int kind, Vector3 p) { W(NetM.Ping).U8(to2).U8(kind).Vec(p); Out(true); } public void SendCrew(int op, int who) { W(NetM.Crew).U8(op).U8(who); Out(true); }
    public void SendKick(int who) { W(NetM.Kick).U8(who); Out(true); } public void SendRules(bool p) { W(NetM.SetRules).Flag(p); Out(true); } public void SendActStart(int kind, Vector3 goal) { W(NetM.ActStart).U8(kind).Vec(goal); Out(true); } public void SendActStop() { W(NetM.ActStop); Out(true); } public void SendActDone(int kind, uint ms) { W(NetM.ActDone).U8(kind).U32(ms); Out(true); }
}
