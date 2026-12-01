using System.Collections.Generic;
using UnityEngine;

// Lakes: where the water is, so people swim, cars sink and the police stop at the shore.
public static partial class World
{
    class LakeArea { public Vector2[] p; public float x0, x1, z0, z1; }
    static List<LakeArea> lakes;
    static void BuildLakes()
    {
        lakes = new List<LakeArea>();
        foreach (var a in data.areas)
        {
            if (a.k != 2) continue; int n = a.p.Length / 2; if (n < 3) continue; var l = new LakeArea { p = new Vector2[n], x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f };
            for (int i = 0; i < n; i++) { var v = new Vector2(a.p[2 * i], a.p[2 * i + 1]); l.p[i] = v; l.x0 = Mathf.Min(l.x0, v.x); l.x1 = Mathf.Max(l.x1, v.x); l.z0 = Mathf.Min(l.z0, v.y); l.z1 = Mathf.Max(l.z1, v.y); }
            if (Mathf.Abs(Area(l.p)) > 250) lakes.Add(l);
        }
    }
    public static bool Lake(Vector3 p)
    {
        if (lakes == null) BuildLakes(); if (p.y > 1.2f) return false; var q = new Vector2(p.x, p.z);
        foreach (var l in lakes) if (p.x > l.x0 && p.x < l.x1 && p.z > l.z0 && p.z < l.z1 && InPoly(q, l.p)) return true;
        return false;
    }
    public static bool LakeBetween(Vector3 a, Vector3 b)
    {
        float d = Vector3.Distance(a, b); int n = Mathf.Clamp((int)(d / 8), 1, 14); for (int i = 1; i <= n; i++) { var p = Vector3.Lerp(a, b, i / (float)n); p.y = 0; if (Lake(p)) return true; }
        return false;
    }
}
