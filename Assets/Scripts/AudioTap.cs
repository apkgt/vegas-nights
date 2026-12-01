using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Automated tests only: records what would come out of the speakers (and keeps the speakers quiet) so the mix can be checked.
public class AudioTap : MonoBehaviour
{
    static AudioTap I; readonly List<float[]> got = new List<float[]>(); volatile bool rec; int rate; string dir, name; static readonly object gate = new object();
    public static void Install(GameObject listener, string dir) { if (I) return; I = listener.AddComponent<AudioTap>(); I.dir = dir; I.rate = AudioSettings.outputSampleRate; }
    public static void Begin(string n) { if (!I) return; lock (gate) { I.got.Clear(); I.name = n; I.rec = true; } }
    public static void End()
    {
        if (!I || !I.rec) return; List<float[]> l; lock (gate) { I.rec = false; l = new List<float[]>(I.got); I.got.Clear(); } int n = 0; foreach (var b in l) n += b.Length; float pk = 0; double sum = 0; int clip = 0; foreach (var b in l) foreach (var v in b) { float a = Mathf.Abs(v); if (a > pk) pk = a; if (a > 1) clip++; sum += v * v; }
        Debug.Log($"[SOUND] {I.name}: {n / 2f / I.rate:0.0} s, loudness {20 * Mathf.Log10(Mathf.Sqrt((float)(sum / Mathf.Max(1, n))) + 1e-6f):0.0} dB, peak {pk:0.00}, samples over full scale {clip}"); if (string.IsNullOrEmpty(I.dir)) return;
        using (var w = new BinaryWriter(File.Create(Path.Combine(I.dir, I.name + ".wav")))) { w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(I.rate); w.Write(I.rate * 4); w.Write((short)4); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2); foreach (var b in l) foreach (var v in b) w.Write((short)(Mathf.Clamp(v, -1, 1) * 32767)); }
    }
    void OnAudioFilterRead(float[] data, int ch) { if (rec) { var c = ch == 2 ? (float[])data.Clone() : null; if (c != null) lock (gate) got.Add(c); } System.Array.Clear(data, 0, data.Length); }
}
