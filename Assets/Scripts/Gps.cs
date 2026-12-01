using System.Collections.Generic;
using UnityEngine;

// The waypoint: the route line on the minimap and the big map, the column of light at the goal, and the distance.
public static class Gps
{
    public static Vector3? target; public static float distance; public static int Recalcs; static List<Vector3> route = new List<Vector3>(); static GameObject ribbon, beam; static Mesh mesh; static Material beamMat; static float t, far; static int seg; static float width = 9;
    static Game G => Game.I;
    public static readonly Color COL = new Color(.80f, .28f, 1f);
    public static int Points => route.Count;

    public static void Set(Vector3 p)
    {
        p.y = 0; target = p; Recalc();
        if (!beam) { var mb = new MB(); mb.Cyl(Vector3.zero, 1.3f, 1.3f, 150, 18, false); beamMat = Mats.Additive(new Color(COL.r, COL.g, COL.b, .20f)); beam = mb.Build("waypoint", beamMat, null, false); beam.layer = Game.LFx; }
        float y = Physics.Raycast(new Vector3(p.x, 60, p.z), Vector3.down, out var h, 90, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0; beam.transform.position = new Vector3(p.x, y, p.z); beam.SetActive(true);
    }
    public static void Clear() { target = null; route.Clear(); if (ribbon) ribbon.SetActive(false); if (beam) beam.SetActive(false); }
    static void Recalc()
    {
        if (!target.HasValue) return; Recalcs++; route = World.Route(G.PlayerPos, target.Value, out distance); seg = 0; far = 0; Rebuild();
    }
    static Vector3 F(Vector3 v) { v.y = 0; return v; }
    // how far the player is from the line, and which piece of it they are on
    static float Track(Vector3 p)
    {
        float best = 1e9f; int bs = seg; int to = Mathf.Min(route.Count - 2, seg + 14); for (int i = Mathf.Max(0, seg - 1); i <= to; i++) { Vector3 a = F(route[i]), ab = F(route[i + 1]) - a; float k = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0; float d = Vector3.Distance(a + ab * k, p); if (d < best - .5f) { best = d; bs = i; } }
        seg = bs; return best;
    }
    public static void Tick(float dt, bool mapOpen, float mapH)
    {
        if (!target.HasValue) return; var p = F(G.PlayerPos); t -= dt;
        if (beam && beam.activeSelf && G.cam) { float d = Vector3.Distance(F(G.cam.transform.position), F(target.Value)); beamMat.SetColor("_BaseColor", new Color(COL.r, COL.g, COL.b, .05f + .22f * Mathf.Clamp01(d / 120f))); float w = 1 + Mathf.Clamp(d / 260f, 0, 9); beam.transform.localScale = new Vector3(w, 1, w); }
        if (!mapOpen && Vector3.Distance(p, F(target.Value)) < (G.player.InCar ? 16 : 8)) { Clear(); Sfx.Play(Sfx.Chime, .5f, 1.1f); G.hud.Toast("YOU HAVE ARRIVED", new Color(.85f, .6f, 1f)); return; }
        float w2 = mapOpen ? Mathf.Max(9, mapH * .013f) : 9; bool wide = Mathf.Abs(w2 - width) > width * .08f; if (wide) width = w2; if (t > 0 && !wide) return; t = .3f;
        if (route.Count < 2) { Recalc(); return; }
        float off = Track(p); far = off > 42 ? far + .3f : 0; if (far > 1.1f && !mapOpen) { Recalc(); return; }
        distance = Vector3.Distance(p, F(route[Mathf.Min(seg + 1, route.Count - 1)])); for (int i = seg + 1; i < route.Count - 1; i++) distance += Vector3.Distance(F(route[i]), F(route[i + 1])); Rebuild();
    }
    static readonly List<Vector3> V = new List<Vector3>(); static readonly List<int> Tr = new List<int>(); static readonly List<Vector3> line = new List<Vector3>();
    static void Rebuild()
    {
        if (!ribbon)
        {
            ribbon = new GameObject("GPS route") { layer = World.MapLayer }; mesh = new Mesh { name = "gps", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.MarkDynamic(); ribbon.AddComponent<MeshFilter>().sharedMesh = mesh; var mr = ribbon.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mats.Unlit(COL * 1.15f); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        line.Clear(); var p = F(G.PlayerPos); line.Add(p); for (int i = seg + 1; i < route.Count; i++) { var q = F(route[i]); if ((q - line[line.Count - 1]).sqrMagnitude > 1) line.Add(q); }
        ribbon.SetActive(line.Count > 1); if (line.Count < 2) return; V.Clear(); Tr.Clear(); float h = width * .5f;
        for (int i = 0; i < line.Count; i++)
        {
            Vector3 d0 = i > 0 ? (line[i] - line[i - 1]).normalized : (line[1] - line[0]).normalized, d1 = i < line.Count - 1 ? (line[i + 1] - line[i]).normalized : d0; var d = d0 + d1; if (d.sqrMagnitude < .05f) d = d1; d.Normalize(); var n = new Vector3(d.z, 0, -d.x); float k = h / Mathf.Max(.45f, Mathf.Abs(Vector3.Dot(n, new Vector3(d0.z, 0, -d0.x)))); var up = Vector3.up * 320;
            V.Add(line[i] - n * k + up); V.Add(line[i] + n * k + up); if (i > 0) { int v = i * 2; Tr.Add(v - 2); Tr.Add(v); Tr.Add(v - 1); Tr.Add(v - 1); Tr.Add(v); Tr.Add(v + 1); }
        }
        mesh.Clear(); mesh.SetVertices(V); mesh.SetTriangles(Tr, 0); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 40000);
    }
}
