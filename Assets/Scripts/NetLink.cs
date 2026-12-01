using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

// Online mode, the wire itself: a UDP socket whose own thread only receives (the game never waits for the network), and a connection on
// top of it with a small reliable-ordered channel for events next to the stream of states that may get lost.
public sealed class NetSock : IDisposable
{
    public struct Gram { public IPEndPoint from; public byte[] b; public int n; }
    readonly Socket s; readonly Thread thread; volatile bool run = true; readonly ConcurrentQueue<Gram> q = new ConcurrentQueue<Gram>(); int waiting; readonly Dictionary<IPAddress, int> second = new Dictionary<IPAddress, int>(); int secondAt; readonly int perSource; readonly int minLen;
    public int Port { get; private set; } public long Received, Dropped;
    // port 0: any free one. reuse: several programs on this computer may listen on the same port (only for finding games)
    public NetSock(int port, bool reuse = false, int perSource = 900)
    {
        this.perSource = perSource; minLen = 3; s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            if (reuse) s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); else if (Environment.OSVersion.Platform == PlatformID.Win32NT) s.ExclusiveAddressUse = true; s.EnableBroadcast = true; try { s.ReceiveBufferSize = 1 << 19; s.SendBufferSize = 1 << 18; } catch { }
            // Windows reports "nobody listens there" on the next receive: not wanted
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) try { s.IOControl(unchecked((int)0x9800000C), new byte[4], null); } catch { }
            s.Bind(new IPEndPoint(IPAddress.Any, port)); Port = ((IPEndPoint)s.LocalEndPoint).Port; s.Blocking = false;
        }
        catch { s.Close(); throw; }
        thread = new Thread(Loop) { IsBackground = true, Name = "Vegas net" }; thread.Start();
    }
    void Loop()
    {
        var buf = new byte[2048]; EndPoint ep = new IPEndPoint(IPAddress.Any, 0);
        while (run)
        {
            try
            {
                if (!s.Poll(100000, SelectMode.SelectRead)) continue; int n = s.ReceiveFrom(buf, 0, buf.Length, SocketFlags.None, ref ep); Interlocked.Increment(ref Received); var from = (IPEndPoint)ep;
                // looks like one of ours, and not more than anybody needs from one address
                if (n < minLen || n > Wire.MTU + 100 || buf[0] != (byte)'V' || buf[1] != (byte)'N' || !Fair(from.Address) || waiting > 3000) { Interlocked.Increment(ref Dropped); continue; }
                var c = new byte[n]; Buffer.BlockCopy(buf, 0, c, 0, n); Interlocked.Increment(ref waiting); q.Enqueue(new Gram { from = from, b = c, n = n });
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { if (!run) return; Thread.Sleep(1); }
            catch (Exception) { if (!run) return; Thread.Sleep(5); }
        }
    }
    bool Fair(IPAddress a) { int t = Environment.TickCount / 1000; if (t != secondAt) { secondAt = t; second.Clear(); } if (!second.TryGetValue(a, out int k)) { if (second.Count > 400) return false; k = 0; } second[a] = k + 1; return k < perSource; }
    public bool Get(out Gram g) { if (!q.TryDequeue(out g)) return false; Interlocked.Decrement(ref waiting); return true; }
    public bool Send(byte[] b, int n, IPEndPoint to) { if (!run || to == null) return false; try { s.SendTo(b, 0, n, SocketFlags.None, to); return true; } catch { return false; } }
    public void Dispose() { if (!run) return; run = false; try { s.Close(); } catch { } if (Thread.CurrentThread != thread) thread.Join(250); }
}

// What a server or a client talks through: a connection over the network, or straight memory between the host's game and its own server.
public abstract class NetPipe
{
    public Action<byte[], int, int> on; public float ping; public double heard; public bool broken; public string why = "";
    public abstract void Send(byte[] b, int n, bool reliable); public abstract void Tick(double now); public virtual void Close() { }
    public void Send(NetWriter w, bool reliable) { if (w.full) throw new InvalidOperationException("message too long"); Send(w.b, w.n, reliable); }
}
public sealed class MemPipe : NetPipe
{
    MemPipe other; readonly Queue<byte[]> inbox = new Queue<byte[]>(); public static void Pair(out MemPipe a, out MemPipe b) { a = new MemPipe(); b = new MemPipe { other = a }; a.other = b; }
    public override void Send(byte[] b, int n, bool reliable) { if (other == null || other.broken || other.inbox.Count > 8000) return; var c = new byte[n]; Buffer.BlockCopy(b, 0, c, 0, n); other.inbox.Enqueue(c); }
    public override void Tick(double now) { heard = now; int guard = 4000; while (inbox.Count > 0 && guard-- > 0) { var c = inbox.Dequeue(); on?.Invoke(c, 0, c.Length); } }
    public override void Close() { broken = true; inbox.Clear(); }
}

// One connection. Every datagram carries a secret number agreed in the handshake (others cannot join in), the number of the last reliable
// message that arrived in order, which of the next 32 are there already, and two time stamps for the ping. Reliable messages are sent
// again until they are confirmed.
//   'V' 'N' DATA  token 8  packet 2  ack 2  mask 4  stamp 2  echo 2  hold 2   then messages:  1 length 2 bytes   or   2 number 2 length 2 bytes
public sealed class NetConn : NetPipe
{
    const int HEAD = 25, WINDOW = 200, QUEUE = 1500, AHEAD = 6000; class Rel { public ushort seq; public byte[] d; public double sent; public int tries; }
    readonly Action<byte[], int> wire; readonly ulong token; readonly List<Rel> flight = new List<Rel>(); readonly Queue<byte[]> wait = new Queue<byte[]>(), loose = new Queue<byte[]>(); readonly Dictionary<ushort, byte[]> early = new Dictionary<ushort, byte[]>();
    ushort nextSeq = 1, expect = 1, packet, lastPacket, lastStamp; ulong seen; bool any, ackDue; double lastSent = -9, stampAt; float rtt = .12f, vary = .05f; readonly NetWriter w = new NetWriter(Wire.MTU + 64); readonly NetReader r = new NetReader();
    public float timeout = 8; public int bad, dup, resent, lost; public ulong Token => token; public bool Busy => flight.Count + wait.Count > 0; public int Backlog => flight.Count + wait.Count;
    public NetConn(ulong token, Action<byte[], int> wire) { this.token = token; this.wire = wire; heard = Wire.Now; }

    public override void Send(byte[] b, int n, bool reliable)
    {
        if (broken || n < 1 || n > Wire.MTU - HEAD - 8) return; var c = new byte[n]; Buffer.BlockCopy(b, 0, c, 0, n);
        if (!reliable) { if (loose.Count > 120) { loose.Dequeue(); lost++; } loose.Enqueue(c); return; }
        if (wait.Count > QUEUE) { broken = true; why = "The connection is too slow."; return; } wait.Enqueue(c);
    }
    uint Mask() { uint m = 0; if (early.Count > 0) for (int i = 0; i < 32; i++) if (early.ContainsKey((ushort)(expect + 1 + i))) m |= 1u << i; return m; }
    bool Fits(int k) => w.n + k <= Wire.MTU;
    public override void Tick(double now)
    {
        if (broken) return; if (now - heard > timeout) { broken = true; why = "Connection lost."; return; }
        while (wait.Count > 0 && flight.Count < WINDOW) flight.Add(new Rel { seq = nextSeq++, d = wait.Dequeue(), sent = -9 });
        bool fresh = false; foreach (var m in flight) if (m.tries == 0 || now - m.sent > Again(m)) { fresh = true; break; }
        if (!fresh && loose.Count == 0 && !(ackDue && now - lastSent > .03) && now - lastSent < .2) return; if (now - lastSent < .012) return;
        for (int k = 0; k < 8; k++)
        {
            w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.DATA).U64(token).U16(++packet).U16((ushort)(expect - 1)).U32(Mask()).U16((ushort)(long)(now * 1000)).U16(lastStamp).U16(any ? (ushort)Math.Min(60000, (now - stampAt) * 1000) : (ushort)65535); bool more = false;
            foreach (var m in flight) { if (m.tries > 0 && now - m.sent <= Again(m)) continue; if (!Fits(m.d.Length + 5)) { more = true; break; } w.U8(2).U16(m.seq).U16((ushort)m.d.Length).Raw(m.d); if (m.tries > 0) resent++; m.tries++; m.sent = now; }
            while (loose.Count > 0) { if (!Fits(loose.Peek().Length + 3)) { more = true; break; } var d = loose.Dequeue(); w.U8(1).U16((ushort)d.Length).Raw(d); }
            wire(w.b, w.n); lastSent = now; ackDue = false; if (!more) break;
        }
    }
    double Again(Rel m) => Math.Min(1.2, Math.Max(.09, rtt + vary * 3 + .03) * (1 + m.tries * .4));

    // a datagram of this connection arrived (whoever calls this has checked where it came from)
    public void Receive(byte[] b, int n, double now)
    {
        if (broken || n < HEAD || b[2] != Wire.DATA) { bad++; return; } r.Set(b, 3, n - 3); if (r.U64() != token) { bad++; return; } ushort pk = r.U16(), ack = r.U16(); uint mask = r.U32(); ushort stamp = r.U16(), echo = r.U16(), hold = r.U16();
        // the same packet twice, one from long ago, or a number the other side cannot have got to yet
        if (any) { int d = (short)(pk - lastPacket); if (d > AHEAD) { bad++; return; } if (d > 0) { seen = d >= 64 ? 0 : seen << d; seen |= 1; lastPacket = pk; } else { if (d <= -64 || (seen >> -d & 1) != 0) { dup++; return; } seen |= 1ul << -d; } } else { lastPacket = pk; seen = 1; }
        bool newest = !any || pk == lastPacket; any = true; heard = now; if (newest) { lastStamp = stamp; stampAt = now; }
        if (hold != 65535) { float t = ((ushort)((ushort)(long)(now * 1000) - echo) - hold) * .001f; if (t >= 0 && t < 5) { vary += (Math.Abs(t - rtt) - vary) * .2f; rtt += (t - rtt) * .15f; ping = rtt; } }
        for (int i = flight.Count - 1; i >= 0; i--) { int d = (short)(flight[i].seq - ack); if (d <= 0 || d >= 2 && d <= 33 && (mask >> (d - 2) & 1) != 0) flight.RemoveAt(i); }
        while (r.Left > 0 && !broken)
        {
            byte tag = r.U8(); if (tag == 1) { int len = r.U16(); if (len < 1 || len > r.Left) { bad++; return; } int at = n - r.Left; r.Skip(len); on?.Invoke(b, at, len); }
            else if (tag == 2)
            {
                ushort seq = r.U16(); int len = r.U16(); if (r.bad || len < 1 || len > r.Left) { bad++; return; } int at = n - r.Left; r.Skip(len); ackDue = true; int d = (short)(seq - expect); if (d < 0) { dup++; continue; } if (d > WINDOW + 60) { bad++; continue; }
                if (d == 0) { expect++; on?.Invoke(b, at, len); while (early.Count > 0 && early.TryGetValue(expect, out var e)) { early.Remove(expect); expect++; on?.Invoke(e, 0, e.Length); } }
                else if (!early.ContainsKey(seq)) { var c = new byte[len]; Buffer.BlockCopy(b, at, c, 0, len); early[seq] = c; }
            }
            else { bad++; return; }
        }
    }
    public override void Close() { broken = true; }
}

// The addresses of this computer. Asking the system can take a moment, so it happens on another thread. Quiet: an automated test talks to
// this computer only (no broadcast, so no system asks for permission).
public static class NetHome
{
    static volatile List<(IPAddress ip, IPAddress cast)> nics = new List<(IPAddress, IPAddress)>(); static double at = -99; static Task busy; public static bool Quiet; public static bool Ready { get; private set; }
    public static List<(IPAddress ip, IPAddress cast)> Nics { get { Refresh(); return nics; } }
    public static void Refresh() { double now = Wire.Now; if (now - at < 12 || busy != null && !busy.IsCompleted) return; at = now; busy = Task.Run(Look); }
    static void Look()
    {
        var l = new List<(IPAddress, IPAddress)>(); void Add(IPAddress ip, IPAddress mask) { if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) return; foreach (var (o, _) in l) if (o.Equals(ip)) return; var a = ip.GetAddressBytes(); if (a[0] == 0 || a[0] == 169 && a[1] == 254) return; var m = mask != null ? mask.GetAddressBytes() : null; if (m == null || m.Length != 4 || m[0] == 0) m = new byte[] { 255, 255, 255, 0 }; var c = new byte[4]; for (int i = 0; i < 4; i++) c[i] = (byte)(a[i] | ~m[i]); l.Add((ip, new IPAddress(c))); }
        try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) try { if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue; foreach (var u in n.GetIPProperties().UnicastAddresses) { IPAddress m = null; try { m = u.IPv4Mask; } catch { } Add(u.Address, m); } } catch { } } catch { }
        // the address the system would use to get out (nothing is sent)
        try { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) { s.Connect(new IPEndPoint(new IPAddress(new byte[] { 192, 0, 2, 1 }), 9)); Add(((IPEndPoint)s.LocalEndPoint).Address, null); } } catch { }
        nics = l; Ready = true;
    }
}

// A game that can be seen on the local network.
public class NetGame { public string name; public IPEndPoint at; public int players, max, version; public bool pvp, locked; public ulong id; public double seen; }
public static class NetAdvert
{
    public static void W(NetWriter w, string name, int port, int players, bool pvp, bool locked, ulong id) { w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.ADVERT).U16((ushort)Wire.VERSION).U16((ushort)port).U8(players).U8(Wire.MAX).Flag(pvp).Flag(locked).U64(id).Str(name, 24); }
    public static NetGame R(NetSock.Gram g) { if (g.n < 20 || g.b[2] != Wire.ADVERT) return null; var r = new NetReader(g.b, 3, g.n - 3); var a = new NetGame { version = r.U16() }; int port = r.U16(); a.players = r.U8(); a.max = r.U8(); a.pvp = r.Flag(); a.locked = r.Flag(); a.id = r.U64(); a.name = r.Str(24); if (!r.Done || port == 0 || a.max > 64 || a.players > a.max) return null; if (a.name.Length == 0) a.name = "Game"; a.at = new IPEndPoint(g.from.Address, port); return a; }
}
// Looks for games: listens for the announcements hosts send out every second, and asks around itself as well (some networks and firewalls
// let only one of the two through).
public sealed class NetFinder : IDisposable
{
    readonly NetSock ear, mouth; readonly int hostPort; double askAt; public readonly List<NetGame> games = new List<NetGame>(); public int version; readonly NetWriter w = new NetWriter(64);
    public NetFinder(int findPort = Wire.FIND, int hostPort = Wire.PORT) { this.hostPort = hostPort; try { ear = new NetSock(findPort, true, 120); } catch { ear = null; } try { mouth = new NetSock(0, false, 120); } catch { mouth = null; } NetHome.Refresh(); }
    public void Tick(double now)
    {
        foreach (var s in new[] { ear, mouth }) { if (s == null) continue; int guard = 60; while (guard-- > 0 && s.Get(out var g)) { var a = NetAdvert.R(g); if (a != null) Add(a, now); } }
        int n0 = games.Count; games.RemoveAll(g => now - g.seen > 3.6); if (games.Count != n0) version++;
        if (mouth != null && now > askAt) { askAt = now + 1.1; w.Reset(); w.U8((byte)'V').U8((byte)'N').U8(Wire.ASK).U16((ushort)Wire.VERSION); if (!NetHome.Quiet) { foreach (var (_, cast) in NetHome.Nics) mouth.Send(w.b, w.n, new IPEndPoint(cast, hostPort)); mouth.Send(w.b, w.n, new IPEndPoint(IPAddress.Broadcast, hostPort)); } mouth.Send(w.b, w.n, new IPEndPoint(IPAddress.Loopback, hostPort)); }
    }
    // the same game may answer from several of its addresses: the local one is kept
    void Add(NetGame a, double now)
    {
        foreach (var g in games) if (g.id == a.id) { if (g.players != a.players || g.name != a.name || g.pvp != a.pvp || g.locked != a.locked) version++; bool keep = IPAddress.IsLoopback(g.at.Address) || !IPAddress.IsLoopback(a.at.Address); if (!keep) g.at = a.at; g.players = a.players; g.name = a.name; g.pvp = a.pvp; g.locked = a.locked; g.version = a.version; g.seen = now; return; }
        if (games.Count >= 24) return; a.seen = now; games.Add(a); version++;
    }
    public void Dispose() { ear?.Dispose(); mouth?.Dispose(); }
}
