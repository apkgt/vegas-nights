using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;

// Online mode, the host's side: lets players in, checks everything they send and passes it on to the others. It knows nothing about the
// game's scene; the host's own game talks to it like any other player, only through memory instead of the network.
public sealed class NetServer
{
    sealed class Slot
    {
        public int id; public NetPipe pipe; public NetConn conn; public IPEndPoint ep; public byte[] nonce; public ulong ticket; public string name; public LookMsg look; public PoseMsg pose; public bool posed, local, gone; public byte crew; public int kills, deaths, bad; public double joined, badAt, dropAt; public int drops;
        public readonly NetGate[] gates = new NetGate[64]; public readonly Dictionary<byte, double> invited = new Dictionary<byte, double>(); public uint poseT; public int skip;
    }
    sealed class CarRow { public NetCarInfo i; public double born, used, takenAt; public RideMsg last; public bool moved; }
    readonly Slot[] slots = new Slot[Wire.MAX]; readonly Dictionary<uint, CarRow> cars = new Dictionary<uint, CarRow>(); readonly Dictionary<IPEndPoint, Slot> byAddress = new Dictionary<IPEndPoint, Slot>();
    readonly Dictionary<IPAddress, NetGate> knocks = new Dictionary<IPAddress, NetGate>(), wrong = new Dictionary<IPAddress, NetGate>(); NetGate answers; readonly Dictionary<ulong, double> banned = new Dictionary<ulong, double>(); readonly Dictionary<IPAddress, double> bannedAt = new Dictionary<IPAddress, double>();
    readonly NetSock sock; readonly byte[] secret = Wire.Random(32), salt = Wire.Random(16), key; readonly ulong gameId = Wire.Random64(); readonly NetWriter w = new NetWriter(), h = new NetWriter(); readonly NetReader r = new NetReader(); readonly int findPort;
    public string name; public bool pvp, locked; public int Port => sock != null ? sock.Port : 0; public float timeout = 8; public bool running = true; public double now; double statsAt, clockAt, adAt; float clock = 12, sentClock = -1; public readonly NetClient local;
    public int Refused, Garbage, Unknown, Dropped, Kicked; public const byte R_VERSION = 1, R_FULL = 2, R_PASSWORD = 3, R_KICKED = 4, R_TRIES = 5; public const byte L_LEFT = 0, L_LOST = 1, L_KICKED = 2, L_CLOSED = 3, L_FLOOD = 4;
    public int Players { get { int n = 0; foreach (var s in slots) if (s != null) n++; return n; } } public int Cars => cars.Count;

    // throws when the port is taken. The local player gets number 0 and is in at once
    public NetServer(string name, bool pvp, string password, int port, string playerName, LookMsg look, NetEvents events, int findPort = Wire.FIND)
    {
        this.name = Wire.Clean(name, 24); if (this.name.Length == 0) this.name = "Vegas Nights"; this.pvp = pvp; this.findPort = findPort; locked = !string.IsNullOrEmpty(password); key = Wire.Key(password, salt); sock = new NetSock(port); NetHome.Refresh(); now = Wire.Now;
        MemPipe.Pair(out var a, out var b); var s = new Slot { id = 0, pipe = a, local = true, name = Wire.Name(playerName), look = look, joined = now }; a.on = (d, o, n) => From(s, d, o, n); slots[0] = s; local = NetClient.Local(b, this.name, pvp, s.name, look, events);
    }
    public void SetClock(float hours) => clock = hours;
    public string PeerName(int id) => id >= 0 && id < slots.Length && slots[id] != null ? slots[id].name : null; public float Ping(int id) => id > 0 && id < slots.Length && slots[id] != null ? slots[id].pipe.ping : 0;

    // ------------------------------------------------------------------ every frame
    public void Tick(double t)
    {
        if (!running) return; now = t; int guard = 1200; while (guard-- > 0 && sock.Get(out var g)) try { Datagram(g); } catch (Exception x) { Garbage++; Complain(x); }
        foreach (var s in slots) { if (s == null) continue; if (!s.local && s.pipe.broken) { Drop(s, L_LOST); continue; } s.pipe.Tick(now); }
        if (now > statsAt) { statsAt = now + 1; Stats(); Wheels(); Tidy(); } if (now > clockAt || Mathf.Abs(Mathf.DeltaAngle(clock * 15, sentClock * 15)) > 1.5f) { clockAt = now + .5; sentClock = clock; w.Start(NetM.Clock).F32(clock); All(w, false, 0); }
        if (now > adAt) { adAt = now + 1; Advertise(); } ActTick();
    }
    int complaints; void Complain(Exception x) { if (complaints++ < 20) Debug.LogWarning("[NET] " + x.GetType().Name + " " + x.Message); }
    void Advertise()
    {
        NetAdvert.W(h, name, sock.Port, Players, pvp, locked, gameId); if (!NetHome.Quiet) { foreach (var (_, cast) in NetHome.Nics) sock.Send(h.b, h.n, new IPEndPoint(cast, findPort)); sock.Send(h.b, h.n, new IPEndPoint(IPAddress.Broadcast, findPort)); } sock.Send(h.b, h.n, new IPEndPoint(IPAddress.Loopback, findPort));
    }
    public void Stop()
    {
        if (!running) return; for (int k = 0; k < 3; k++) foreach (var s in slots) if (s != null && !s.local) Bye(s, L_CLOSED); running = false; sock.Dispose();
    }
    void Bye(Slot s, byte why) { if (s.conn == null) return; h.Reset(); h.U8((byte)'V').U8((byte)'N').U8(Wire.BYE).U64(s.conn.Token).U8(why); sock.Send(h.b, h.n, s.ep); }

    // ------------------------------------------------------------------ the door
    void Datagram(NetSock.Gram g)
    {
        byte kind = g.b[2]; if (kind == Wire.DATA) { if (byAddress.TryGetValue(g.from, out var s) && !s.gone) { int b0 = s.conn.bad; s.conn.Receive(g.b, g.n, now); if (s.conn.bad != b0) Bad(s); } else Unknown++; return; }
        if (kind == Wire.BYE) { if (byAddress.TryGetValue(g.from, out var s) && g.n == 12) { r.Set(g.b, 3, 9); if (r.U64() == s.conn.Token) Drop(s, L_LEFT); } return; }
        if (kind == Wire.ASK) { if (answers.Pass(now, 20, 10) && g.n == 5) { NetAdvert.W(h, name, sock.Port, Players, pvp, locked, gameId); sock.Send(h.b, h.n, g.from); } return; }
        if (kind != Wire.HELLO && kind != Wire.LOGIN) { Garbage++; return; }
        if (knocks.Count > 500) knocks.Clear(); knocks.TryGetValue(g.from.Address, out var gate); bool ok = gate.Pass(now, 12, 24); knocks[g.from.Address] = gate; if (!ok) { Dropped++; return; }
        if (kind == Wire.HELLO) Hello(g); else Login(g);
    }
    // a question that proves the address is real; nothing is remembered yet
    byte[] Cookie(IPEndPoint ep, byte[] nonce, long bucket) { var q = new NetWriter(64); q.Raw(ep.Address.GetAddressBytes()).U16((ushort)ep.Port).Raw(nonce).U64((ulong)bucket); var d = new byte[q.n]; Buffer.BlockCopy(q.b, 0, d, 0, q.n); var c = Wire.Hmac(secret, d); var r16 = new byte[16]; Buffer.BlockCopy(c, 0, r16, 0, 16); return r16; }
    void Hello(NetSock.Gram g)
    {
        // a question is never shorter than its answer, so nobody can use this computer to flood another one
        if (g.n < 200) { Garbage++; return; } r.Set(g.b, 3, g.n - 3); int ver = r.U16(); var nonce = r.Raw(16); if (r.bad) { Garbage++; return; } if (ver != Wire.VERSION) { Refuse(g.from, nonce, R_VERSION); return; }
        h.Reset(); h.U8((byte)'V').U8((byte)'N').U8(Wire.CHALLENGE).Raw(nonce).Raw(Cookie(g.from, nonce, (long)(now / 10))).Raw(salt).Flag(locked).U16((ushort)Wire.VERSION); sock.Send(h.b, h.n, g.from);
    }
    void Refuse(IPEndPoint ep, byte[] nonce, byte why) { Refused++; h.Reset(); h.U8((byte)'V').U8((byte)'N').U8(Wire.REFUSE).Raw(nonce).U8(why); sock.Send(h.b, h.n, ep); }
    void Login(NetSock.Gram g)
    {
        r.Set(g.b, 3, g.n - 3); int ver = r.U16(); var nonce = r.Raw(16); var cookie = r.Raw(16); var proof = r.Raw(32); ulong ticket = r.U64(); string who = r.Str(Wire.NAME); var look = LookMsg.R(r); if (!r.Done || ver != Wire.VERSION) { Garbage++; return; }
        // the answer to our welcome got lost: say it again
        if (byAddress.TryGetValue(g.from, out var old)) { if (Wire.Same(old.nonce, nonce)) Welcome(old); return; }
        long bucket = (long)(now / 10); if (!Wire.Same(cookie, Cookie(g.from, nonce, bucket)) && !Wire.Same(cookie, Cookie(g.from, nonce, bucket - 1))) { Garbage++; return; }
        if (locked)
        {
            if (wrong.Count > 500) wrong.Clear(); wrong.TryGetValue(g.from.Address, out var gate); if (!Wire.Same(proof, Wire.Proof(key, nonce, cookie))) { bool may = gate.Pass(now, .2f, 5); wrong[g.from.Address] = gate; Refuse(g.from, nonce, may ? R_PASSWORD : R_TRIES); return; }
        }
        if (banned.TryGetValue(ticket, out double until) && now < until || bannedAt.TryGetValue(g.from.Address, out until) && now < until) { Refuse(g.from, nonce, R_KICKED); return; }
        // the same player again after a crash or a lost connection: the old one makes room
        foreach (var o in slots) if (o != null && !o.local && o.ticket == ticket) { Drop(o, L_LOST); break; }
        int id = -1; for (int i = 1; i < slots.Length; i++) if (slots[i] == null) { id = i; break; } if (id < 0) { Refuse(g.from, nonce, R_FULL); return; }
        who = Wire.Name(who); string plain = who; for (int k = 2; k < 12 && Taken(who); k++) who = (plain.Length > Wire.NAME - 2 ? plain.Substring(0, Wire.NAME - 2) : plain) + " " + k;
        var ep = g.from; var s = new Slot { id = id, ep = ep, nonce = nonce, ticket = ticket, name = who, look = look, joined = now }; s.conn = new NetConn(Wire.Random64(), (b, n) => sock.Send(b, n, ep)) { timeout = timeout }; s.pipe = s.conn; s.conn.on = (d, o, n) => From(s, d, o, n); slots[id] = s; byAddress[ep] = s; Welcome(s); Introduce(s);
    }
    bool Taken(string n) { foreach (var s in slots) if (s != null && string.Equals(s.name, n, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    void Welcome(Slot s) { h.Reset(); h.U8((byte)'V').U8((byte)'N').U8(Wire.WELCOME).Raw(s.nonce).U64(s.conn.Token).U8((byte)s.id); sock.Send(h.b, h.n, s.ep); }
    void Introduce(Slot s)
    {
        // who is here, every car they share, what is going on
        w.Start(NetM.Roster, s.id).Flag(pvp).Str(name, 24).U8(Players); foreach (var o in slots) if (o != null) { w.U8(o.id).Str(o.name, Wire.NAME); o.look.W(w); w.U8(o.crew).U16((ushort)o.kills).U16((ushort)o.deaths); }
        var at = slots[0] != null && slots[0].posed ? slots[0].pose.p : new Vector3(0, -500, 0); w.Flag(at.y > -400).Vec(at); s.pipe.Send(w, true); foreach (var c in cars.Values) { w.Start(NetM.CarNew, c.i.owner); c.i.W(w); s.pipe.Send(w, true); } w.Start(NetM.Clock).F32(clock); s.pipe.Send(w, true); if (act.phase > 0) { w.Start(NetM.Act); act.W(w); s.pipe.Send(w, true); }
        w.Start(NetM.Joined, s.id).Str(s.name, Wire.NAME); s.look.W(w); w.U8(s.crew); All(w, true, s.id);
    }
    void Drop(Slot s, byte why)
    {
        if (s.gone || s.local) return; s.gone = true; if (why != L_LEFT) for (int k = 0; k < 2; k++) Bye(s, why); s.pipe.Close(); byAddress.Remove(s.ep); slots[s.id] = null;
        // what they drove stays; the host looks after it from now on
        foreach (var c in cars.Values) { bool ch = false; if (c.i.owner == s.id) { c.i.owner = 0; ch = true; } if (c.i.driver == s.id) { c.i.driver = Wire.NOBODY; ch = true; } if (ch) { c.used = now; c.moved = false; w.Start(NetM.CarOwner).U32(c.i.id).U8(c.i.owner).U8(c.i.driver); All(w, true); } }
        foreach (var o in slots) o?.invited.Remove((byte)s.id); LeaveCrew(s); w.Start(NetM.Left, s.id).U8(why); All(w, true); if (act.phase > 0) ActLeft(s.id);
    }
    void Bad(Slot s) { s.bad++; if (now - s.badAt > 10) { s.badAt = now; s.bad = 1; } if (s.bad > 60 && !s.local) { Kicked++; Drop(s, L_FLOOD); } }

    // ------------------------------------------------------------------ sending on
    void All(NetWriter m, bool reliable, int except = -1) { foreach (var s in slots) if (s != null && s.id != except) s.pipe.Send(m, reliable); }
    Slot At(int id) => id >= 0 && id < slots.Length ? slots[id] : null;
    bool Friendly(Slot a, Slot b) => a.crew != 0 && a.crew == b.crew;
    void Stats() { w.Start(NetM.Stats).U8(Players); foreach (var s in slots) if (s != null) w.U8(s.id).U16((ushort)Mathf.Clamp(Mathf.RoundToInt(s.pipe.ping * 1000), 0, 9999)).U16((ushort)s.kills).U16((ushort)s.deaths).U8(s.crew); All(w, false); }
    // how often each kind of message may come from one player: per second, and how many at once
    static void Rate(NetM m, out float per, out float burst) { switch (m) { case NetM.Pose: per = 45; burst = 30; break; case NetM.Ride: per = 800; burst = 400; break; case NetM.Shot: per = 32; burst = 24; break; case NetM.Hit: per = 30; burst = 20; break; case NetM.CarHit: per = 30; burst = 20; break; case NetM.CarDent: per = 14; burst = 14; break; case NetM.Beam: per = 14; burst = 16; break; case NetM.Boom: per = 5f; burst = 14; break; case NetM.Killed: per = .5f; burst = 3; break; case NetM.Throw: per = 8; burst = 10; break; case NetM.Chat: per = 1.2f; burst = 5; break; case NetM.Money: per = 1; burst = 2; break; case NetM.Say: per = 1.2f; burst = 4; break; case NetM.Emote: per = 2; burst = 4; break; case NetM.Anim: per = 12; burst = 16; break; case NetM.Look: per = 1; burst = 4; break; case NetM.CarNew: per = 2; burst = 8; break; case NetM.Ping: per = 1; burst = 3; break; case NetM.Crew: per = 2; burst = 4; break; default: per = 6; burst = 10; break; } }

    void From(Slot s, byte[] b, int off, int len)
    {
        if (s.gone) return; r.Set(b, off, len); var m = (NetM)r.U8(); r.U8(); if ((int)m >= s.gates.Length || r.bad) { Bad(s); return; } if (!s.local) { Rate(m, out float per, out float burst); if (!s.gates[(int)m].Pass(now, per, burst)) { Dropped++; s.drops++; if (now - s.dropAt > 10) { s.dropAt = now; s.drops = 1; } if (s.drops > 3000) { Kicked++; Drop(s, L_FLOOD); } return; } }
        try { if (!Handle(s, m)) Bad(s); } catch (Exception x) { Complain(x); Bad(s); }
    }
    // true: understood (even if it is not allowed right now). Whatever goes on to the others is written anew from checked values
    bool Handle(Slot s, NetM m)
    {
        switch (m)
        {
            case NetM.Pose:
                {
                    var p = PoseMsg.R(r); if (!r.Done) return false; if (s.posed && !Wire.Later(p.t, s.poseT)) return true;
                    // in a car: only in one that exists and is near, and at the wheel only of one's own
                    if (p.car != 0) { if (!cars.TryGetValue(p.car, out var row) || (row.i.p - p.p).sqrMagnitude > 60 * 60) p.car = 0; else if (p.seat == 0 && row.i.owner != s.id) p.seat = 1; } s.pose = p; s.poseT = p.t; s.posed = true; w.Start(NetM.Pose, s.id); p.W(w); s.skip++;
                    // far away players are sent less often
                    foreach (var o in slots) { if (o == null || o == s) continue; if (o.posed && !o.local && s.crew != o.crew | s.crew == 0) { float d = (o.pose.p - p.p).sqrMagnitude; if (d > 900 * 900 && s.skip % 5 != 0 || d > 350 * 350 && s.skip % 2 != 0) continue; } o.pipe.Send(w, false); }
                    return true;
                }
            case NetM.Ride:
                {
                    var c = RideMsg.R(r); if (!r.Done) return false; if (!cars.TryGetValue(c.id, out var row) || row.i.owner != s.id || (row.i.flags & NetCarInfo.DEAD) != 0 && c.hp > 0) return true; if (row.moved && !Wire.Later(c.t, row.last.t)) return true; row.last = c; row.moved = true; row.i.p = c.p; row.i.q = c.q; byte drv = c.Is(NetBit.DRIVER) ? (byte)s.id : Wire.NOBODY; if (row.i.driver != drv && now - row.takenAt > .6) row.i.driver = drv; if (drv != Wire.NOBODY || c.Is(NetBit.NPC)) row.used = now;
                    w.Start(NetM.Ride, s.id); c.W(w); foreach (var o in slots) { if (o == null || o == s) continue; if (o.posed && !o.local && (o.pose.p - c.p).sqrMagnitude > 500 * 500 && (c.t / 50) % 3 != 0) continue; o.pipe.Send(w, false); }
                    return true;
                }
            case NetM.Shot: { var q = ShotMsg.R(r); if (!r.Done) return false; if (q.gun == 0 || q.gun == 5 || q.gun == 6 || q.gun > 10 || !Near(s, q.m, 60)) return true; w.Start(NetM.Shot, s.id); q.W(w); foreach (var o in slots) if (o != null && o != s && (!o.posed || (o.pose.p - q.m).sqrMagnitude < 650 * 650)) o.pipe.Send(w, false); return true; }
            case NetM.Look: { var q = LookMsg.R(r); if (!r.Done) return false; s.look = q; w.Start(NetM.Look, s.id); q.W(w); All(w, true, s.id); return true; }
            case NetM.Chat: { string t = r.Str(Wire.CHAT); if (!r.Done) return false; if (t.Length == 0) return true; w.Start(NetM.Chat, s.id).Str(t, Wire.CHAT); All(w, true); return true; }
            case NetM.Say: { string t = r.Str(Wire.SAY); if (!r.Done) return false; if (t.Length == 0) return true; w.Start(NetM.Say, s.id).Str(t, Wire.SAY); Nearby(s, 120, true); return true; }
            case NetM.Emote: { byte k = r.Below(32); if (!r.Done) return false; w.Start(NetM.Emote, s.id).U8(k); All(w, true, s.id); return true; }
            case NetM.Anim: { string t = r.Str(16); bool once = r.Flag(); if (!r.Done) return false; w.Start(NetM.Anim, s.id).Str(Wire.Clip(t), 16).Flag(once); All(w, true, s.id); return true; }
            case NetM.Hit:
                {
                    var q = HitMsg.R(r); if (!r.Done) return false; var v = At(q.to); if (!pvp || v == null || v == s || Friendly(s, v) || !s.posed || !v.posed || s.pose.Is(NetBit.DEAD) || v.pose.Is(NetBit.DEAD) || (v.pose.p - s.pose.p).sqrMagnitude > (q.kind == HitMsg.FIST ? 36 : 520 * 520) || (q.at - v.pose.p).sqrMagnitude > 40 * 40) return true;
                    q.dmg = Mathf.Min(q.dmg, HitMsg.Most(q.kind, q.gun)); if (q.dmg <= 0) return true; w.Start(NetM.Hit, s.id); q.W(w); v.pipe.Send(w, true); return true;
                }
            case NetM.CarHit: { var q = CarHitMsg.R(r); if (!r.Done) return false; if (!cars.TryGetValue(q.car, out var row) || row.i.owner == s.id) return true; bool npc = (row.i.flags & NetCarInfo.TRAFFIC) != 0 && row.i.driver == Wire.NOBODY; if (!pvp && !npc) return true; var o = At(row.i.owner); if (o == null || !npc && Friendly(s, o)) return true; w.Start(NetM.CarHit, s.id); q.W(w); o.pipe.Send(w, true); return true; }
            case NetM.Boom: { var q = BoomMsg.R(r); if (!r.Done) return false; if (!Near(s, q.p, 700)) return true; w.Start(NetM.Boom, s.id); q.W(w); All(w, true, s.id); return true; }
            case NetM.Beam: { var q = BeamMsg.R(r); if (!r.Done) return false; if (!BeamMsg.Ok(q.gun) || !Near(s, q.a, 60) || (q.a - q.b).sqrMagnitude > 620 * 620) return true; w.Start(NetM.Beam, s.id); q.W(w); foreach (var o in slots) if (o != null && o != s && (!o.posed || (o.pose.p - q.a).sqrMagnitude < 650 * 650)) o.pipe.Send(w, false); return true; }
            case NetM.Throw: { var q = ThrowMsg.R(r); if (!r.Done) return false; if (!Near(s, q.p, 60)) return true; w.Start(NetM.Throw, s.id); q.W(w); All(w, true, s.id); return true; }
            case NetM.CarNew:
                {
                    var c = NetCarInfo.R(r); if (!r.Done) return false; if (c.id == 0 || cars.ContainsKey(c.id) || !Near(s, c.p, 200)) return true; int mine = 0; foreach (var o in cars.Values) if (o.i.owner == s.id) mine++; if (cars.Count >= 160 || mine >= 60 && !s.local) { w.Start(NetM.CarGone).U32(c.id); s.pipe.Send(w, true); return true; }
                    c.owner = (byte)s.id; if (c.driver != s.id) c.driver = Wire.NOBODY; c.flags &= 15; cars[c.id] = new CarRow { i = c, born = now, used = now, takenAt = now }; w.Start(NetM.CarNew, s.id); c.W(w); All(w, true, s.id); return true;
                }
            case NetM.CarTake:
                {
                    uint id = r.U32(); bool drive = r.Flag(); if (!r.Done) return false; if (!cars.TryGetValue(id, out var row) || (row.i.flags & NetCarInfo.DEAD) != 0) { w.Start(NetM.CarGone).U32(id); s.pipe.Send(w, true); return true; }
                    // somebody is at the wheel already (or it is on the other side of town): the car stays theirs
                    if (!Near(s, row.i.p, 120) || row.i.driver != Wire.NOBODY && row.i.driver != s.id && At(row.i.driver) != null || row.moved && row.last.Is(NetBit.NPC) && row.i.owner != s.id && (row.i.flags & NetCarInfo.TRAFFIC) == 0) { w.Start(NetM.CarOwner).U32(id).U8(row.i.owner).U8(row.i.driver); s.pipe.Send(w, true); return true; }
                    row.i.owner = (byte)s.id; row.i.driver = drive ? (byte)s.id : Wire.NOBODY; row.used = row.takenAt = now; row.moved = false; w.Start(NetM.CarOwner).U32(id).U8(row.i.owner).U8(row.i.driver); All(w, true); return true;
                }
            case NetM.CarGone: { uint id = r.U32(); if (!r.Done) return false; if (!cars.TryGetValue(id, out var row) || row.i.owner != s.id && !s.local) return true; cars.Remove(id); w.Start(NetM.CarGone, s.id).U32(id); All(w, true, s.id); return true; }
            case NetM.CarDead: { uint id = r.U32(); if (!r.Done) return false; if (!cars.TryGetValue(id, out var row) || row.i.owner != s.id || (row.i.flags & NetCarInfo.DEAD) != 0) return true; row.i.flags |= NetCarInfo.DEAD; row.i.driver = Wire.NOBODY; row.used = now; w.Start(NetM.CarDead, s.id).U32(id); All(w, true, s.id); return true; }
            case NetM.CarDent: { var q = DentMsg.R(r); if (!r.Done) return false; if (!cars.TryGetValue(q.car, out var row) || row.i.owner != s.id) return true; w.Start(NetM.CarDent, s.id); q.W(w); foreach (var o in slots) if (o != null && o != s && (!o.posed || (o.pose.p - row.i.p).sqrMagnitude < 160 * 160)) o.pipe.Send(w, false); return true; }
            case NetM.CarPaint: { uint id = r.U32(); var col = r.Col(); bool mend = r.Flag(); if (!r.Done) return false; if (!cars.TryGetValue(id, out var row) || row.i.owner != s.id) return true; row.i.paint = col; w.Start(NetM.CarPaint, s.id).U32(id).Col(col).Flag(mend); All(w, true, s.id); return true; }
            case NetM.Killed: { byte by = r.U8(), gun = r.U8(); if (!r.Done) return false; s.deaths = Math.Min(9999, s.deaths + 1); var k = At(by); if (k == null || k == s || !pvp) by = Wire.NOBODY; else k.kills = Math.Min(9999, k.kills + 1); w.Start(NetM.Killed, s.id).U8(by).U8(gun); All(w, true); Stats(); return true; }
            case NetM.Money: { byte to = r.Below(Wire.MAX); uint n = r.U32(); if (!r.Done) return false; var o = At(to); if (o == null || o == s || n < 1 || n > 100000) return true; w.Start(NetM.Money, s.id).U8(to).U32(n); o.pipe.Send(w, true); return true; }
            case NetM.Ping: { byte to = r.U8(), kind = r.Below(3); var p = r.Pos(); if (!r.Done) return false; w.Start(NetM.Ping, s.id).U8(to).U8(kind).Vec(p); if (to == Wire.NOBODY) { foreach (var o in slots) if (o != null && o != s && Friendly(s, o)) o.pipe.Send(w, true); } else { var o = At(to); if (o != null && o != s) o.pipe.Send(w, true); } return true; }
            case NetM.Crew: return Crew(s);
            case NetM.Kick: { byte id = r.Below(Wire.MAX); if (!r.Done) return false; var o = At(id); if (!s.local || o == null || o.local) return true; if (banned.Count > 200) banned.Clear(); if (bannedAt.Count > 200) bannedAt.Clear(); banned[o.ticket] = now + 60; if (!IPAddress.IsLoopback(o.ep.Address)) bannedAt[o.ep.Address] = now + 60; Kicked++; Drop(o, L_KICKED); return true; }
            case NetM.SetRules: { bool p = r.Flag(); if (!r.Done) return false; if (!s.local) return true; pvp = p; w.Start(NetM.Rules).Flag(pvp).Str(name, 24); All(w, true); return true; }
            case NetM.ActStart: { byte k = r.Below(3); var p = r.Pos(); if (!r.Done) return false; if (s.local && k > 0 && act.phase == 0) ActBegin(k, p); return true; }
            case NetM.ActStop: { if (!r.Done) return false; if (s.local) ActEnd(); return true; }
            case NetM.ActDone: { byte k = r.Below(3); uint ms = r.U32(); if (!r.Done) return false; ActDone(s, k, ms); return true; }
            default: return false;
        }
    }
    static bool Near(Slot s, Vector3 p, float d) => s.posed && (s.pose.p - p).sqrMagnitude < d * d;
    void Nearby(Slot s, float d, bool reliable) { foreach (var o in slots) if (o != null && o != s && (!o.posed || !s.posed || (o.pose.p - s.pose.p).sqrMagnitude < d * d)) o.pipe.Send(w, reliable); }
    // cars nobody is in any more and nobody is near
    void Wheels() { List<uint> old = null; foreach (var kv in cars) { var c = kv.Value; if (c.i.driver != Wire.NOBODY) continue; float limit = (c.i.flags & NetCarInfo.DEAD) != 0 ? 50 : cars.Count > 40 ? 60 : 240; if (now - c.used < limit) continue; bool near = false; foreach (var s in slots) if (s != null && s.posed && (s.pose.p - c.i.p).sqrMagnitude < 140 * 140) near = true; if (!near) (old ?? (old = new List<uint>())).Add(kv.Key); } if (old != null) foreach (uint id in old) { cars.Remove(id); w.Start(NetM.CarGone).U32(id); All(w, true); } }
    void Tidy() { foreach (var s in slots) { if (s == null || s.invited.Count == 0) continue; List<byte> old = null; foreach (var kv in s.invited) if (now > kv.Value) (old ?? (old = new List<byte>())).Add(kv.Key); if (old != null) foreach (byte b in old) s.invited.Remove(b); } }

    // ------------------------------------------------------------------ crews: op 0 invite, 1 accept, 2 leave
    bool Crew(Slot s)
    {
        byte op = r.Below(3), who = r.U8(); if (!r.Done) return false; var o = At(who);
        if (op == 0) { if (o == null || o == s || Friendly(s, o)) return true; o.invited[(byte)s.id] = now + 60; w.Start(NetM.Crew, s.id).U8(0).U8(who); o.pipe.Send(w, true); }
        else if (op == 1) { if (o == null || o == s || !s.invited.TryGetValue(who, out double until) || now > until) return true; s.invited.Remove(who); if (o.crew == 0) { o.crew = FreeCrew(); Tell(o); } if (s.crew != o.crew) { LeaveCrew(s); s.crew = o.crew; Tell(s); } }
        else LeaveCrew(s);
        return true;
    }
    byte FreeCrew() { for (byte k = 1; k < 200; k++) { bool used = false; foreach (var s in slots) if (s != null && s.crew == k) used = true; if (!used) return k; } return 1; }
    void Tell(Slot s) { w.Start(NetM.CrewSet, s.id).U8(s.crew); All(w, true); }
    void LeaveCrew(Slot s) { byte c = s.crew; if (c == 0) return; s.crew = 0; if (!s.gone) Tell(s); Slot last = null; int n = 0; foreach (var o in slots) if (o != null && o != s && o.crew == c) { n++; last = o; } if (n == 1) { last.crew = 0; Tell(last); } }

    // ------------------------------------------------------------------ games for everybody: a race to a point, or staying alive
    ActMsg act = new ActMsg { who = new byte[0], ms = new uint[0], done = new bool[0] }; double actAt, firstAt, actSent; public int ActPhase => act.phase; public float raceLimit = 600, lastCall = 45, surviveLimit = 180, countdown = 5;
    void ActBegin(byte kind, Vector3 goal)
    {
        var l = new List<byte>(); foreach (var s in slots) if (s != null && s.posed) l.Add((byte)s.id); act = new ActMsg { kind = kind, phase = 1, goal = goal, n = (byte)l.Count, who = l.ToArray(), ms = new uint[l.Count], done = new bool[l.Count] }; actAt = now + countdown; firstAt = 0; ActTell(countdown);
    }
    double TimeLeft() { double left = (act.kind == 1 ? raceLimit : surviveLimit) - (now - actAt); return firstAt > 0 && act.kind == 1 ? Math.Min(left, firstAt + lastCall - now) : left; }
    void ActTell(double left) { act.left = (ushort)Mathf.Clamp((float)left, 0, 65000); w.Start(NetM.Act); act.W(w); All(w, true); actSent = now; }
    void ActTick()
    {
        if (act.phase == 0) return; if (act.phase == 1) { if (now >= actAt) { act.phase = 2; actAt = now; ActTell(act.kind == 1 ? raceLimit : surviveLimit); } else if (now - actSent > 1) ActTell(actAt - now); return; }
        if (act.phase == 3) { if (now > actAt) ActEnd(); return; }
        double left = TimeLeft(); int open = 0; for (int i = 0; i < act.n; i++) if (!act.done[i]) open++;
        if (left <= 0 || open == 0 || act.kind == 2 && act.n > 1 && open <= 1) ActResults(); else if (now - actSent > 2) ActTell(left);
    }
    void ActDone(Slot s, byte kind, uint ms)
    {
        if (act.phase != 2 || kind != act.kind) return; for (int i = 0; i < act.n; i++) if (act.who[i] == s.id && !act.done[i])
            {
                // a race is only over for somebody who is really there
                if (kind == 1 && !s.local && (!s.posed || Flat(s.pose.p, act.goal) > 90)) return; act.done[i] = true; act.ms[i] = (uint)Math.Max(1, (now - actAt) * 1000); if (firstAt <= 0) firstAt = now; ActTell(TimeLeft()); return;
            }
    }
    static float Flat(Vector3 a, Vector3 b) => Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));
    void ActLeft(int id) { int k = -1; for (int i = 0; i < act.n; i++) if (act.who[i] == id) k = i; if (k < 0) return; var who = new List<byte>(act.who); var ms = new List<uint>(act.ms); var dn = new List<bool>(act.done); who.RemoveAt(k); ms.RemoveAt(k); dn.RemoveAt(k); act.who = who.ToArray(); act.ms = ms.ToArray(); act.done = dn.ToArray(); act.n--; }
    // race: first home first. survive: whoever lasted longest; those still standing got to the end
    void ActResults()
    {
        uint end = (uint)((now - actAt) * 1000); var order = new List<int>(); for (int i = 0; i < act.n; i++) { if (act.kind == 2 && !act.done[i]) act.ms[i] = end; order.Add(i); }
        order.Sort((a, b) => act.kind == 1 ? act.done[a] != act.done[b] ? (act.done[a] ? -1 : 1) : act.ms[a].CompareTo(act.ms[b]) : act.ms[b].CompareTo(act.ms[a])); var m = act; act.who = order.ConvertAll(i => m.who[i]).ToArray(); act.ms = order.ConvertAll(i => m.ms[i]).ToArray(); act.done = order.ConvertAll(i => m.kind == 2 ? !m.done[i] : m.done[i]).ToArray(); act.phase = 3; actAt = now + 12; ActTell(12);
    }
    void ActEnd() { if (act.phase == 0) return; act.phase = 0; act.kind = 0; act.n = 0; ActTell(0); }
}
