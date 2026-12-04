using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Online mode, the bytes: what is sent, how numbers are packed (always little-endian, so Mac and Windows understand each other) and how
// everything that arrives is checked. A reader never throws and never trusts: numbers are clamped, text is cleaned, short or long
// messages are marked bad and thrown away by whoever reads them. No Unity scene code in here, so it also runs in a plain test program.
public static class Wire
{
    public const int VERSION = 4, PORT = 7777, FIND = 7778, MAX = 8, MTU = 1200, NAME = 16, CHAT = 120, SAY = 120, GUNS = Combat.COUNT, CARTYPES = 11; public const byte NOBODY = 255;
    // kinds of datagram: the handshake, the connection itself, and games looking for each other on the local network
    public const byte HELLO = 1, CHALLENGE = 2, LOGIN = 3, WELCOME = 4, REFUSE = 5, DATA = 6, BYE = 7, ADVERT = 8, ASK = 9;
    static readonly Stopwatch watch = Stopwatch.StartNew(); public static double Now => watch.Elapsed.TotalSeconds; public static uint Ms => (uint)(watch.Elapsed.TotalMilliseconds);
    static readonly RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();
    public static byte[] Random(int n) { var b = new byte[n]; lock (rng) rng.GetBytes(b); return b; }
    public static ulong Random64() { ulong v = BitConverter.ToUInt64(Random(8), 0); return v == 0 ? 1 : v; }
    public static uint Random32() { uint v = BitConverter.ToUInt32(Random(4), 0); return v == 0 ? 1 : v; }

    // ------------------------------------------------------------------ passwords: only a salted, stretched hash answers the host's challenge
    public static byte[] Sha(byte[] a) { using (var h = new SHA256Managed()) return h.ComputeHash(a); }
    static byte[] Join(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; Buffer.BlockCopy(a, 0, r, 0, a.Length); Buffer.BlockCopy(b, 0, r, a.Length, b.Length); return r; }
    public static byte[] Hmac(byte[] key, byte[] data)
    {
        if (key.Length > 64) key = Sha(key); var i = new byte[64]; var o = new byte[64]; for (int k = 0; k < 64; k++) { byte q = k < key.Length ? key[k] : (byte)0; i[k] = (byte)(q ^ 0x36); o[k] = (byte)(q ^ 0x5c); } return Sha(Join(o, Sha(Join(i, data))));
    }
    public static byte[] Key(string password, byte[] salt) { var k = Hmac(salt, Encoding.UTF8.GetBytes(password ?? "")); for (int i = 0; i < 2500; i++) k = Hmac(salt, k); return k; }
    public static byte[] Proof(byte[] key, byte[] nonce, byte[] cookie) => Hmac(key, Join(Encoding.ASCII.GetBytes("vegas.login"), Join(nonce, cookie)));
    public static bool Same(byte[] a, byte[] b) { if (a == null || b == null || a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }

    // ------------------------------------------------------------------ text from outside: no tags, no control or invisible characters, no line breaks
    public static string Clean(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return ""; var b = new StringBuilder(); bool gap = false; int marks = 0;
        foreach (char c in s)
        {
            if (b.Length >= max) break; var k = char.GetUnicodeCategory(c); if (char.IsWhiteSpace(c)) { if (b.Length > 0 && !gap) { gap = true; b.Append(' '); } continue; }
            if (c == '<' || c == '>' || k == UnicodeCategory.Control || k == UnicodeCategory.Format || k == UnicodeCategory.Surrogate || k == UnicodeCategory.PrivateUse || k == UnicodeCategory.OtherNotAssigned || k == UnicodeCategory.EnclosingMark) continue;
            if (k == UnicodeCategory.NonSpacingMark || k == UnicodeCategory.SpacingCombiningMark) { if (++marks > 1) continue; } else marks = 0; gap = false; b.Append(c);
        }
        return b.ToString().TrimEnd();
    }
    public static string Name(string s) { s = Clean(s, NAME); return s.Length == 0 ? "Player" : s; }
    // names of animation clips: letters and digits only
    public static string Clip(string s) { if (string.IsNullOrEmpty(s) || s.Length > 16) return ""; foreach (char c in s) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) return ""; return s; }
    // "1.2.3.4", "1.2.3.4:7777", "some.name:7777"
    public static bool Address(string s, out string host, out int port) { host = ""; port = PORT; s = (s ?? "").Trim(); if (s.Length == 0 || s.Length > 80) return false; int i = s.LastIndexOf(':'); if (i >= 0) { if (!int.TryParse(s.Substring(i + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535) return false; s = s.Substring(0, i); } foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '.' || c == '-')) return false; host = s; return s.Length > 0; }

    public static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z); public static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    public static Vector3 Limit(Vector3 p) => new Vector3(Mathf.Clamp(p.x, -3600, 3600), Mathf.Clamp(p.y, -80, 620), Mathf.Clamp(p.z, -5750, 5750));
    public static Vector3 Slow(Vector3 v, float max) { float m = v.x * v.x + v.y * v.y + v.z * v.z; if (m <= max * max) return v; m = max / (float)Math.Sqrt(m); return new Vector3(v.x * m, v.y * m, v.z * m); }
    public static bool Later(uint a, uint b) => (int)(a - b) > 0;
}

// Messages inside a connection. Every one starts with its kind and the player it is from (the host writes that, whatever the sender claimed).
public enum NetM : byte
{
    Pose = 1, Ride, Clock, Shot, Stats,                                                  // sent often, may get lost
    Look = 10, Chat, Hit, CarHit, Boom, Throw, Emote, Say, Anim,                            // must arrive, in order
    Beam = 19,                                                                             // a beam or a stream, may get lost
    CarNew = 20, CarTake, CarGone, CarDent, CarDead, CarPaint, CarOwner,
    Killed = 30, Money, Ping, Crew, CrewSet,
    Roster = 40, Joined, Left, Rules,
    Kick = 50, ActStart, ActStop, Act, ActDone, SetRules
}

// What a player is doing (PoseMsg.flags) and what a car is doing (RideMsg.flags).
public static class NetBit
{
    public const ushort CROUCH = 1, SWIM = 2, AIR = 4, AIM = 8, RELOAD = 16, DOWN = 32, DEAD = 64, RISE = 128, PHONE = 256, HIDDEN = 512, TYPING = 1024, SAFE = 2048, MENU = 4096, CALL = 8192, FILM = 16384;
    public const ushort HAND = 1, BRAKE = 2, SIREN = 4, BURN = 8, BOOST = 16, LIFT = 32, DRIVER = 64, NPC = 128, AIRBORNE = 256, HORN = 512, SINK = 1024;
}

public sealed class NetWriter
{
    public readonly byte[] b; public int n; public bool full; public NetWriter(int size = 1400) { b = new byte[size]; }
    public NetWriter Reset() { n = 0; full = false; return this; }
    public NetWriter Start(NetM m, int from = 0) { Reset(); return U8((byte)m).U8((byte)from); }
    bool Room(int k) { if (n + k <= b.Length) return true; full = true; return false; }
    public NetWriter U8(byte v) { if (Room(1)) b[n++] = v; return this; } public NetWriter U8(int v) => U8((byte)Mathf.Clamp(v, 0, 255)); public NetWriter Flag(bool v) => U8((byte)(v ? 1 : 0)); public NetWriter I8(float v) => U8((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(v * 127), -127, 127));
    public NetWriter U16(ushort v) { if (Room(2)) { b[n++] = (byte)v; b[n++] = (byte)(v >> 8); } return this; } public NetWriter I16(float v) => U16((ushort)(short)Mathf.Clamp(Mathf.RoundToInt(v), -32767, 32767));
    public NetWriter U32(uint v) { if (Room(4)) for (int i = 0; i < 4; i++) b[n++] = (byte)(v >> (8 * i)); return this; } public NetWriter U64(ulong v) { if (Room(8)) for (int i = 0; i < 8; i++) b[n++] = (byte)(v >> (8 * i)); return this; }
    public NetWriter F32(float v) => U32((uint)BitConverter.SingleToInt32Bits(v));
    public NetWriter Vec(Vector3 v) => F32(v.x).F32(v.y).F32(v.z);
    public NetWriter Vel(Vector3 v) { v = Wire.Slow(v, 320); return I16(v.x * 100).I16(v.y * 100).I16(v.z * 100); }                    // centimetres a second
    public NetWriter Near(Vector3 v) => I16(v.x * 200).I16(v.y * 200).I16(v.z * 200);                                                   // half centimetres, up to 160 m away
    public NetWriter Dir(Vector3 v) => I16(v.x * 32000).I16(v.y * 32000).I16(v.z * 32000);
    public NetWriter Ang(float deg) => U16((ushort)(Mathf.RoundToInt(deg / 360f * 65536f) & 0xffff));
    public NetWriter Quat(Quaternion q) => I16(q.x * 32000).I16(q.y * 32000).I16(q.z * 32000).I16(q.w * 32000);
    public NetWriter Col(Color c) => U8((int)(Mathf.Clamp01(c.r) * 255 + .5f)).U8((int)(Mathf.Clamp01(c.g) * 255 + .5f)).U8((int)(Mathf.Clamp01(c.b) * 255 + .5f));
    public NetWriter Str(string s, int max) { s = Wire.Clean(s, max); var u = Encoding.UTF8.GetBytes(s); int len = Math.Min(u.Length, 255); while (len > 0 && len < u.Length && (u[len] & 0xC0) == 0x80) len--; U8((byte)len); if (Room(len)) { Buffer.BlockCopy(u, 0, b, n, len); n += len; } return this; }
    public NetWriter Raw(byte[] d, int off, int len) { if (Room(len)) { Buffer.BlockCopy(d, off, b, n, len); n += len; } return this; } public NetWriter Raw(byte[] d) => Raw(d, 0, d.Length);
}

public sealed class NetReader
{
    byte[] b; int i, end; public bool bad; public int Left => end - i;
    public NetReader() { } public NetReader(byte[] d, int off, int len) { Set(d, off, len); }
    public NetReader Set(byte[] d, int off, int len) { b = d; i = off; end = off + len; bad = d == null || off < 0 || len < 0 || end > d.Length; if (bad) { i = end = 0; } return this; }
    // everything understood, nothing left over
    public bool Done => !bad && i == end;
    bool Has(int k) { if (end - i >= k) return true; bad = true; i = end; return false; }
    public byte U8() => Has(1) ? b[i++] : (byte)0; public bool Flag() { byte v = U8(); if (v > 1) bad = true; return v == 1; } public float I8() => (sbyte)U8() / 127f;
    public byte Below(int max) { byte v = U8(); if (v >= max) { bad = true; return 0; } return v; }
    public ushort U16() { if (!Has(2)) return 0; var v = (ushort)(b[i] | b[i + 1] << 8); i += 2; return v; } public short I16() => (short)U16();
    public uint U32() { if (!Has(4)) return 0; uint v = 0; for (int k = 0; k < 4; k++) v |= (uint)b[i++] << (8 * k); return v; } public ulong U64() { if (!Has(8)) return 0; ulong v = 0; for (int k = 0; k < 8; k++) v |= (ulong)b[i++] << (8 * k); return v; }
    public float F32() { float f = BitConverter.Int32BitsToSingle((int)U32()); if (!Wire.Finite(f)) { bad = true; return 0; } return f; }
    public float F32(float lo, float hi) => Mathf.Clamp(F32(), lo, hi);
    public Vector3 Pos() { float x = F32(), y = F32(), z = F32(); return Wire.Limit(new Vector3(x, y, z)); }
    public Vector3 Vel(float max = 170) { float x = I16() * .01f, y = I16() * .01f, z = I16() * .01f; return Wire.Slow(new Vector3(x, y, z), max); }
    public Vector3 Near() { float x = I16() * .005f, y = I16() * .005f, z = I16() * .005f; return new Vector3(x, y, z); }
    public Vector3 Dir() { float x = I16() / 32000f, y = I16() / 32000f, z = I16() / 32000f, m = (float)Math.Sqrt(x * x + y * y + z * z); return m < .05f ? new Vector3(0, 0, 1) : new Vector3(x / m, y / m, z / m); }
    public float Ang() => U16() * (360f / 65536f); public float Pitch() { float a = Ang(); if (a > 180) a -= 360; return Mathf.Clamp(a, -89, 89); }
    public Quaternion Quat() { float x = I16() / 32000f, y = I16() / 32000f, z = I16() / 32000f, w = I16() / 32000f, m = (float)Math.Sqrt(x * x + y * y + z * z + w * w); if (m < .5f) { bad = true; return new Quaternion(0, 0, 0, 1); } return new Quaternion(x / m, y / m, z / m, w / m); }
    public Color Col() { float r = U8() / 255f, g = U8() / 255f, bl = U8() / 255f; return new Color(r, g, bl, 1); }
    public string Str(int max) { int len = U8(); if (!Has(len)) return ""; string s; try { s = Encoding.UTF8.GetString(b, i, len); } catch { s = ""; bad = true; } i += len; return Wire.Clean(s, max); }
    public byte[] Raw(int len) { if (!Has(len)) return new byte[len]; var r = new byte[len]; Buffer.BlockCopy(b, i, r, 0, len); i += len; return r; }
    public void Skip(int k) { if (Has(k)) i += k; }
}

// Not more than so many of something a second.
public struct NetGate { double t; float have; bool on; public bool Pass(double now, float perSecond, float burst) { if (!on) { on = true; t = now; have = burst; } have = Math.Min(burst, have + (float)(now - t) * perSecond); t = now; if (have < 1) return false; have -= 1; return true; } }

// ------------------------------------------------------------------ the parts of the game that travel
public struct LookMsg
{
    public Color skin, shirt, pants, shoes, sole, hair, lips, iris; public float beard; public byte style;
    public void W(NetWriter w) { w.Col(skin).Col(shirt).Col(pants).Col(shoes).Col(sole).Col(hair).Col(lips).Col(iris).U8((int)(Mathf.Clamp01(beard) * 255)).U8(style); }
    public static LookMsg R(NetReader r) => new LookMsg { skin = r.Col(), shirt = r.Col(), pants = r.Col(), shoes = r.Col(), sole = r.Col(), hair = r.Col(), lips = r.Col(), iris = r.Col(), beard = r.U8() / 255f, style = r.Below(4) };
    public bool Same(LookMsg o) { bool E(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < .02f; return E(skin, o.skin) && E(shirt, o.shirt) && E(pants, o.pants) && E(shoes, o.shoes) && E(sole, o.sole) && E(hair, o.hair) && E(lips, o.lips) && E(iris, o.iris) && Mathf.Abs(beard - o.beard) < .01f && style == o.style; }
}
public struct PoseMsg
{
    public uint t, car; public ushort flags; public Vector3 p, v; public float yaw, aimYaw, aimPitch; public byte gun, hp, armor, stars, seat; public bool Is(ushort f) => (flags & f) != 0;
    public void W(NetWriter w) { w.U32(t).U16(flags).Vec(p).Vel(v).Ang(yaw).Ang(aimYaw).Ang(aimPitch).U8(gun).U8(hp).U8(armor).U8(stars).U32(car).U8(seat); }
    public static PoseMsg R(NetReader r) => new PoseMsg { t = r.U32(), flags = r.U16(), p = r.Pos(), v = r.Vel(), yaw = r.Ang(), aimYaw = r.Ang(), aimPitch = r.Pitch(), gun = r.Below(Wire.GUNS), hp = (byte)Mathf.Min(100, r.U8()), armor = (byte)Mathf.Min(100, r.U8()), stars = r.Below(7), car = r.U32(), seat = r.Below(4) };
    public Vector3 Aim { get { float y = aimYaw * Mathf.Deg2Rad, p2 = aimPitch * Mathf.Deg2Rad, c = Mathf.Cos(p2); return new Vector3(Mathf.Sin(y) * c, Mathf.Sin(p2), Mathf.Cos(y) * c); } }
}
public struct RideMsg
{
    public uint id, t; public ushort flags; public Vector3 p, v, w; public Quaternion q; public float steer, throttle, rpm, hp, slip, gunYaw, gunPitch; public bool Is(ushort f) => (flags & f) != 0;
    public void W(NetWriter o) { o.U32(id).U32(t).U16(flags).Vec(p).Quat(q).Vel(v).I16(w.x * 500).I16(w.y * 500).I16(w.z * 500).I8(steer).I8(throttle).U8((int)(Mathf.Clamp01(rpm) * 255)).U8((int)(Mathf.Clamp(hp, 0, 100) * 2)).U8((int)(Mathf.Clamp(slip, 0, 12) * 20)).Ang(gunYaw).Ang(gunPitch); }
    public static RideMsg R(NetReader r)
    {
        var c = new RideMsg { id = r.U32(), t = r.U32(), flags = r.U16(), p = r.Pos(), q = r.Quat(), v = r.Vel() }; float x = r.I16() / 500f, y = r.I16() / 500f, z = r.I16() / 500f; c.w = Wire.Slow(new Vector3(x, y, z), 20); c.steer = Mathf.Clamp(r.I8(), -1, 1); c.throttle = Mathf.Clamp(r.I8(), -1, 1); c.rpm = r.U8() / 255f; c.hp = Mathf.Min(100, r.U8() * .5f); c.slip = r.U8() / 20f; c.gunYaw = r.Ang(); c.gunPitch = r.Pitch(); return c;
    }
}
// a car everybody can see: who moves it (owner) and who sits at the wheel (driver, 255 = nobody)
public struct NetCarInfo
{
    public uint id; public byte type, owner, driver, flags; public Color paint; public Vector3 p; public Quaternion q; public const byte POLICE = 1, DEAD = 2, NPC = 4, TRAFFIC = 8;
    public void W(NetWriter w) { w.U32(id).U8(type).U8(owner).U8(driver).U8(flags).Col(paint).Vec(p).Quat(q); }
    public static NetCarInfo R(NetReader r) => new NetCarInfo { id = r.U32(), type = r.Below(Wire.CARTYPES), owner = r.Below(Wire.MAX), driver = r.U8(), flags = r.U8(), paint = r.Col(), p = r.Pos(), q = r.Quat() };
}
// one pull of the trigger: from the muzzle to where the rounds ended (at most four are drawn)
public struct ShotMsg
{
    public byte gun, n; public bool quiet; public Vector3 m, e0, e1, e2, e3; public Vector3 End(int i) => i == 0 ? e0 : i == 1 ? e1 : i == 2 ? e2 : e3;
    public void W(NetWriter w) { w.U8(gun).Flag(quiet).Vec(m).U8(n); for (int i = 0; i < n; i++) w.Vec(End(i)); }
    public static ShotMsg R(NetReader r) { var s = new ShotMsg { gun = r.Below(Wire.GUNS), quiet = r.Flag(), m = r.Pos(), n = r.Below(5) }; for (int i = 0; i < s.n; i++) { var e = r.Pos(); if (i == 0) s.e0 = e; else if (i == 1) s.e1 = e; else if (i == 2) s.e2 = e; else s.e3 = e; } return s; }
}
// somebody's round, fist or car touched somebody: limb 0 body, 1 head, 2 arm, 3 leg
public struct HitMsg
{
    public byte to, kind, gun, limb; public float dmg; public Vector3 at, dir; public const byte BULLET = 0, FIST = 1;
    public void W(NetWriter w) { w.U8(to).U8(kind).U8(gun).U8(limb).U16((ushort)Mathf.Clamp(Mathf.RoundToInt(dmg * 10), 0, 65535)).Vec(at).Dir(dir); }
    public static HitMsg R(NetReader r) => new HitMsg { to = r.Below(Wire.MAX), kind = r.Below(2), gun = r.Below(Wire.GUNS), limb = r.Below(4), dmg = r.U16() * .1f, at = r.Pos(), dir = r.Dir() };
    // the most a single trigger pull of this gun can do (all pellets in the head)
    public static float Most(byte kind, byte gun) => kind == FIST ? 40 : gun == 1 ? 125 : gun == 2 ? 90 : gun == 3 ? 560 : gun == 4 ? 140 : gun == 7 ? 215 : gun == 8 ? 325 : gun == 9 ? 720 : gun == 10 ? 220 : gun == 12 || gun == 16 ? 12 : gun == 14 ? 640 : gun == 18 ? 400 : 0;
}
public struct CarHitMsg { public uint car; public byte gun; public float dmg; public Vector3 at; public void W(NetWriter w) { w.U32(car).U8(gun).U16((ushort)Mathf.Clamp(Mathf.RoundToInt(dmg * 10), 0, 65535)).Near(at); } public static CarHitMsg R(NetReader r) => new CarHitMsg { car = r.U32(), gun = r.Below(Wire.GUNS), dmg = Mathf.Min(r.U16() * .1f, 600), at = r.Near() }; }
public struct BoomMsg { public Vector3 p; public float radius, power; public void W(NetWriter w) { w.Vec(p).U8((int)(Mathf.Clamp(radius, 0, 20) * 10)).U16((ushort)Mathf.Clamp(power, 0, 1000)); } public static BoomMsg R(NetReader r) => new BoomMsg { p = r.Pos(), radius = Mathf.Clamp(r.U8() * .1f, 1, 12), power = Mathf.Min(r.U16(), 480) }; }
// a beam or a stream: from the muzzle to where it ends (Lance, Blackout, Ashmaker, flames, cold, Skyhammer, Tidehand)
public struct BeamMsg
{
    public byte gun; public Vector3 a, b; public void W(NetWriter w) { w.U8(gun).Vec(a).Vec(b); } public static BeamMsg R(NetReader r) => new BeamMsg { gun = r.Below(Wire.GUNS), a = r.Pos(), b = r.Pos() };
    public static bool Ok(byte g) => g == 12 || g >= 14 && g <= 19;
}
// something in the air: 0 grenade, 1 rocket, 2 tank shell, 3 plasma bolt, 4 launcher shell, 5 limpet, 6 little hole
public struct ThrowMsg { public byte kind; public Vector3 p, v; public void W(NetWriter w) { w.U8(kind).Vec(p).Vel(v); } public static ThrowMsg R(NetReader r) => new ThrowMsg { kind = r.Below(7), p = r.Pos(), v = r.Vel(220) }; }
public struct DentMsg { public uint car; public Vector3 at, dir; public float speed, span; public void W(NetWriter w) { w.U32(car).Near(at).Dir(dir).U8((int)(Mathf.Clamp(speed, 0, 60) * 4)).U8((int)(Mathf.Clamp(span, 0, 5) * 50)); } public static DentMsg R(NetReader r) => new DentMsg { car = r.U32(), at = r.Near(), dir = r.Dir(), speed = Mathf.Min(r.U8() * .25f, 60), span = Mathf.Min(r.U8() * .02f, 5) }; }
// a game for everybody: kind 1 race, 2 survive; phase 0 off, 1 countdown, 2 running, 3 results
public struct ActMsg
{
    public byte kind, phase, n; public ushort left; public Vector3 goal; public byte[] who; public uint[] ms; public bool[] done;
    public void W(NetWriter w) { w.U8(kind).U8(phase).U16(left).Vec(goal).U8(n); for (int i = 0; i < n; i++) w.U8(who[i]).U32(ms[i]).Flag(done[i]); }
    public static ActMsg R(NetReader r) { var a = new ActMsg { kind = r.Below(3), phase = r.Below(4), left = r.U16(), goal = r.Pos(), n = r.Below(Wire.MAX + 1) }; a.who = new byte[a.n]; a.ms = new uint[a.n]; a.done = new bool[a.n]; for (int i = 0; i < a.n; i++) { a.who[i] = r.Below(Wire.MAX); a.ms[i] = r.U32(); a.done[i] = r.Flag(); } return a; }
}
