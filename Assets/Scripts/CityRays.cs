using System.Collections.Generic;
using UnityEngine;

// Ray tracing (Options.RayTracing): the city as data for the tracer, and the switch. Works on any graphics chip with compute shaders.
public static partial class CityRays
{
    public static bool On => ready && Options.RayTracing && Game.I && Game.I.rays && SystemInfo.supportsComputeShaders && !World.Island; static bool ready; public static int Segments; public static float BuildMs;      // off on the island: its walls are the old city's and would mirror buildings that are not there
    public static ComputeBuffer cells, refs, segA, segB, segC, cars; public static Vector4 grid; public static Vector2Int size; public static float maxH; public static int carCount; static readonly Vector4[] carData = new Vector4[40 * 3]; const float CELL = 20;
    public static void Apply() { if (Options.RayTracing && !ready && SystemInfo.supportsComputeShaders) Build(); Shader.SetGlobalVector("_CityRayOn", new Vector4(On ? 1 : 0, 5, 0, 0)); }
    static void Build()
    {
        var t0 = Time.realtimeSinceStartup; var A = new List<Vector4>(); var B = new List<Vector4>(); var C = new List<Vector4>(); maxH = 10; foreach (var w in World.RayWalls()) { A.Add(new Vector4(w.a.x, w.a.y, w.b.x, w.b.y)); B.Add(new Vector4(w.y0, w.y1, w.bay, w.floor)); C.Add(new Vector4(w.col.r, w.col.g, w.col.b, w.tower ? 1 : 0)); maxH = Mathf.Max(maxH, w.y1); }
        float ox = -World.BX - 400, oz = -World.BZ - 400; size = new Vector2Int(Mathf.CeilToInt((World.BX + 400) * 2 / CELL), Mathf.CeilToInt((World.BZ + 400) * 2 / CELL)); grid = new Vector4(ox, oz, CELL, 0); int n = size.x * size.y; var count = new int[n]; var hit = new List<(int cell, int seg)>(A.Count * 2);
        for (int s = 0; s < A.Count; s++) { var v = A[s]; float x0 = (v.x - ox) / CELL, z0 = (v.y - oz) / CELL, x1 = (v.z - ox) / CELL, z1 = (v.w - oz) / CELL; int last = -1, steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(z1 - z0)) * 3)); for (int i = 0; i <= steps; i++) { float k = i / (float)steps; int cx = Mathf.FloorToInt(Mathf.Lerp(x0, x1, k)), cz = Mathf.FloorToInt(Mathf.Lerp(z0, z1, k)); if (cx < 0 || cz < 0 || cx >= size.x || cz >= size.y) continue; int c = cz * size.x + cx; if (c == last) continue; last = c; hit.Add((c, s)); count[c]++; } }
        var start = new uint[n * 2]; uint sum = 0; for (int i = 0; i < n; i++) { start[i * 2] = sum; start[i * 2 + 1] = (uint)count[i]; sum += (uint)count[i]; } var fill = new int[n]; var R = new uint[Mathf.Max(1, hit.Count)]; foreach (var (c, s) in hit) R[start[c * 2] + fill[c]++] = (uint)s;
        cells = new ComputeBuffer(n, 8); cells.SetData(start); refs = new ComputeBuffer(R.Length, 4); refs.SetData(R); segA = new ComputeBuffer(A.Count, 16); segA.SetData(A); segB = new ComputeBuffer(A.Count, 16); segB.SetData(B); segC = new ComputeBuffer(A.Count, 16); segC.SetData(C); cars = new ComputeBuffer(40 * 3, 16); Segments = A.Count; ready = true; BuildMs = (Time.realtimeSinceStartup - t0) * 1000; Debug.Log($"[RT] {A.Count} walls in {n} cells, {hit.Count} references, {BuildMs:0} ms"); Application.quitting += Free;
    }
    static void Free() { foreach (var b in new[] { cells, refs, segA, segB, segC, cars }) b?.Release(); ready = false; }
    static readonly List<(float d, Car c)> near = new List<(float, Car)>();
    public static void Cars(Vector3 cam)
    {
        near.Clear(); foreach (var c in Car.all) if (c && c.box) { float d = (c.transform.position - cam).sqrMagnitude; if (d < 130 * 130) near.Add((d, c)); } near.Sort((a, b) => a.d.CompareTo(b.d)); carCount = Mathf.Min(40, near.Count);
        for (int i = 0; i < carCount; i++) { var c = near[i].c; var p = c.transform.TransformPoint(c.box.center); var e = c.box.size * .5f; var col = c.dead ? new Color(.05f, .05f, .05f) : c.paint.linear; carData[i * 3] = new Vector4(p.x, p.y, p.z, c.transform.eulerAngles.y * Mathf.Deg2Rad); carData[i * 3 + 1] = new Vector4(e.x * .96f, e.y * .92f, e.z * .97f, 0); carData[i * 3 + 2] = new Vector4(col.r, col.g, col.b, 0); } cars.SetData(carData);
    }
}
public struct RayWall { public Vector2 a, b; public float y0, y1, bay, floor; public Color col; public bool tower; }
public static partial class World
{
    // every outside wall of every building, with the window grid of its facade
    public static IEnumerable<RayWall> RayWalls()
    {
        var look = new Dictionary<int, (float bay, float fh, int style)>(); foreach (var w in wallEdges) if (!look.ContainsKey(w.bld)) look[w.bld] = (w.bayW, w.fh, w.style);
        for (int i = 0; i < bpoly.Length; i++)
        {
            var p = bpoly[i]; if (p == null || bh[i] < 2.2f || data.buildings[i].k == 3) continue; float bay = 3.4f, fh = 3.4f; var col = new Color(.42f, .38f, .33f); bool tower = false; if (look.TryGetValue(i, out var l)) { bay = l.bay > 0 ? l.bay : bay; fh = l.fh > 0 ? l.fh : fh; col = WallColour(l.style).linear; tower = IsGlass(l.style); }
            for (int k = 0; k < p.Length; k++) { var a = p[k]; var b = p[(k + 1) % p.Length]; if ((a - b).sqrMagnitude < .25f) continue; yield return new RayWall { a = a, b = b, y0 = data.buildings[i].m, y1 = bh[i], bay = bay, floor = fh, col = col, tower = tower }; }
        }
    }
}
