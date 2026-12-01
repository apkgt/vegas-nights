using UnityEngine;

// Last stage of the sound: catches peaks so a hail of explosions gets dense instead of distorted.
public class Limiter : MonoBehaviour
{
    float g = 1;
    void OnAudioFilterRead(float[] d, int ch)
    {
        for (int i = 0; i + ch <= d.Length; i += ch) { float p = 0; for (int c = 0; c < ch; c++) { float a = d[i + c]; if (a < 0) a = -a; if (a > p) p = a; } float want = p > .88f ? .88f / p : 1; if (want < g) g += (want - g) * .35f; else g += (1 - g) * .000035f; for (int c = 0; c < ch; c++) { float v = d[i + c] * g; d[i + c] = v > .97f ? .97f : v < -.97f ? -.97f : v; } }
    }
}
