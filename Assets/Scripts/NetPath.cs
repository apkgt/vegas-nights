using System;
using UnityEngine;

// Tells how far another computer's clock is from ours: the message that travelled fastest decides, slow drift is followed.
public sealed class NetClock
{
    double off; bool on; int late; public bool Known => on;
    public void Heard(double here, uint theirMs) { double d = here - theirMs * .001; if (!on) { on = true; off = d; return; } if (d < off) { off += (d - off) * .5; late = 0; } else { double e = d - off; late = e > .4 ? late + 1 : 0; if (late > 24) { off = d; late = 0; } else off += Math.Min(e, .2) * .012; } }
    public double Theirs(double here) => here - off;
}

// What arrived about one thing, in order of time, and which moment of it is shown: a little in the past (so there is nearly always a next
// position to move to), running smoothly, drawn towards where it should be.
public sealed class NetTrack<T> where T : struct
{
    const int SIZE = 40; readonly T[] a = new T[SIZE]; readonly uint[] t = new uint[SIZE]; int n; double play; bool on; public int Count => n; public T Newest => n > 0 ? a[n - 1] : default;
    public void Clear() { n = 0; on = false; }
    public bool Add(uint time, T x) { if (n > 0 && !Wire.Later(time, t[n - 1])) return false; if (n == SIZE) Drop(1); t[n] = time; a[n++] = x; return true; }
    void Drop(int k) { Array.Copy(a, k, a, 0, n - k); Array.Copy(t, k, t, 0, n - k); n -= k; }
    // x and y: before and after the moment shown, f how far between them, h how many seconds apart. Nothing newer there: h is 0 and over says
    // how long ago x was
    public bool Look(NetClock clock, double now, double dt, double delay, out T x, out T y, out float f, out float h, out float over)
    {
        x = y = default; f = h = over = 0; if (n == 0 || clock == null || !clock.Known) return false; double want = clock.Theirs(now) - delay; if (!on) { on = true; play = want; } else { play += dt; double e = want - play; if (Math.Abs(e) > .35) play = want; else play += e * Math.Min(1, dt * 3.5); }
        int i = n - 1; while (i > 0 && t[i] * .001 > play) i--; x = a[i]; if (i == n - 1) { y = x; over = (float)(play - t[i] * .001); return true; }
        y = a[i + 1]; h = Math.Max(.001f, (t[i + 1] - t[i]) * .001f); f = Mathf.Clamp01((float)(play - t[i] * .001) / h); if (i > 8) Drop(i - 2); return true;
    }
    // a soft curve through two points with their speeds
    public static Vector3 Curve(Vector3 a, Vector3 va, Vector3 b, Vector3 vb, float h, float k) { float k2 = k * k, k3 = k2 * k; return a * (2 * k3 - 3 * k2 + 1) + va * ((k3 - 2 * k2 + k) * h) + b * (-2 * k3 + 3 * k2) + vb * ((k3 - k2) * h); }
    // did it jump (respawn, teleport) rather than move?
    public static bool Jumped(Vector3 a, Vector3 va, Vector3 b, Vector3 vb, float h, float slack) { float c = slack + (va.magnitude + vb.magnitude) * h; return (b - a).sqrMagnitude > c * c; }
}
