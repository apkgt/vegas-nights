using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

// Is every lane one clean, free strip of road? -autotest -roads -shots <dir>. Walks along every lane of the playable area by physics
// (one surface, nothing in the way, no step, enough headroom, no sidewalk on it), measures how much road surface lies on other road
// surface, and takes pictures of the places named in <dir>/../roads_places.txt and of the worst ones it found itself.
public partial class Game
{
    class RoadBad { public string what, name = ""; public Vector3 p; public int edge; public float v; }
    readonly List<RoadBad> roadBad = new List<RoadBad>(); readonly Dictionary<string, int> roadSum = new Dictionary<string, int>(); int roadSamples, roadEdges;
    void RoadNote(string what, Vector3 p, int e, float v = 0) { roadSum.TryGetValue(what, out int n); roadSum[what] = n + 1; roadBad.Add(new RoadBad { what = what, p = p, edge = e, v = v }); }
    readonly Dictionary<string, int> roadSolid = new Dictionary<string, int>(); void RoadWhat(string n) { roadSolid.TryGetValue(n, out int k); roadSolid[n] = k + 1; }
    static readonly RaycastHit[] roadHits = new RaycastHit[16]; static readonly Collider[] roadCols = new Collider[8];
    static bool IsRoad(Collider c) => c && c.name.StartsWith("road ");

    IEnumerator RoadsTest()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d); vk = InputSystem.AddDevice<Keyboard>(); InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; vk.MakeCurrent(); yield return new WaitForSeconds(2f); StartGame(); timeOfDay = 13; godMode = true; autotestKeys = true; Chatter.off = true; yield return new WaitForSeconds(1);
        var args = Environment.GetCommandLineArgs(); bool only = Array.IndexOf(args, "-picsonly") >= 0;
        bool tr = Array.IndexOf(args, "-traffic") >= 0; if (tr) yield return RoadTraffic(); else { if (!only) { yield return RoadLanes(); yield return RoadArea(); RoadReport(); } yield return RoadPics(); }
        Debug.Log($"[ROADS] {checks - failed}/{checks} checks passed"); Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.3f); Application.Quit();
    }
    // traffic on and round the motorways: does it move, does it stay on the road (-roads -traffic)
    IEnumerator RoadTraffic()
    {
        int allN = 0, allStuck = 0, allFell = 0; float allV = 0; foreach (var at in new[] { new Vector3(-1185, 0, -2300), new Vector3(-1185, 0, -900), new Vector3(-1180, 0, -500), new Vector3(460, 0, 2480), new Vector3(640, 0, 3180), new Vector3(850, 0, 4300), new Vector3(640, 0, 4900) })
        {
            if (World.SnapToWalk(at, 700, out int wp, out float ws)) { var q = World.walks[wp].Eval(ws, out _); q.y = World.CURB + .05f; player.Teleport(q, 0); } rig.overrideOn = true; rig.ovPos = at + new Vector3(0, 110, -70); rig.ovLook = at; rig.ovFov = 60; yield return new WaitForSeconds(6); var slow = new Dictionary<Car, float>(); var stuck = new HashSet<Car>(); var fell = new HashSet<Car>(); int n = 0; float sum = 0; var seen = new HashSet<Car>();
            for (float t = 0; t < 24; t += .5f)
            {
                yield return new WaitForSeconds(.5f); foreach (var c in Car.all) { if (!c || !c.ai || c.ai.mode != CarAI.Mode.Traffic || c.ai.parked || c.ai.edge < 0 || c.dead) continue; var E = World.edges[c.ai.edge]; float v = c.rb.linearVelocity.magnitude; seen.Add(c); float tt = Mathf.Clamp(Vector3.Dot(c.transform.position - E.pa, E.dir), 0, E.len), y = E.At(tt).y; if (c.transform.position.y < y - 1.4f) fell.Add(c); if (E.cls == 0 || E.cls == 5) { n++; sum += v; if (v < .8f && !c.ai.waiting) { slow.TryGetValue(c, out float s0); slow[c] = s0 + .5f; if (s0 > 9 && stuck.Add(c)) Debug.Log($"[ROADS] stuck at {c.transform.position.ToString("0.0")} class {E.cls} up {c.transform.up.y:0.0}"); } else slow[c] = 0; } }
            }
            foreach (var c in fell) if (c) Debug.Log($"[ROADS] below its road at {c.transform.position.ToString("0.0")}"); Debug.Log($"[ROADS] traffic at {at.ToString("0")}: {seen.Count} cars, on motorways and ramps {(n > 0 ? sum / n : 0):0.0} m/s, stuck {stuck.Count}, below their road {fell.Count}"); allN += seen.Count; allStuck += stuck.Count; allFell += fell.Count; allV += n > 0 ? sum / n : 0; yield return Shot($"rd_traffic_{at.x:0}_{at.z:0}");
        }
        rig.overrideOn = false; Check("traffic stays on the roads", allFell <= 1, $"{allFell} of {allN}"); Check("nobody is stuck on the motorway", allStuck <= 3, $"{allStuck} of {allN}");
    }
    IEnumerator RoadLanes()
    {
        float t0 = Time.realtimeSinceStartup, slice = t0; int mask = GroundMask;
        for (int ei = 0; ei < World.edges.Count; ei++)
        {
            var E = World.edges[ei]; if (!E.traffic || E.len < 1 || !World.InBounds(E.pa, 0) || !World.InBounds(E.pb, 0)) continue; roadEdges++; float step = E.cls >= 6 ? 6 : 3; var q = Quaternion.LookRotation(E.dir);
            for (int l = 0; l < E.lanes; l++)
            {
                float off = E.LaneOffset(l), last = float.NaN, lastT = 0, n = Mathf.Max(1, Mathf.Floor(E.len / step));
                for (int k = 0; k <= (int)n; k++)
                {
                    float t = E.len * Mathf.Clamp(k / n, .02f, .98f); var p = E.At(t) + E.right * off; roadSamples++; float y0 = p.y + .02f, surf = float.NaN; int roads = 0; float second = 0; bool other = false;
                    // everything from just under a low ceiling down to a little below
                    float from = y0 + 4.5f; for (int g = 0; g < 5; g++)
                    {
                        if (!Physics.Raycast(new Vector3(p.x, from, p.z), Vector3.down, out var h, from - (y0 - 4.5f), mask, QueryTriggerInteraction.Ignore)) break; float dy = h.point.y - y0; from = h.point.y - .015f;
                        if (IsRoad(h.collider)) { roads++; if (Mathf.Abs(dy) < .35f && float.IsNaN(surf)) surf = h.point.y; else if (Mathf.Abs(dy) < 4.4f && !float.IsNaN(surf) || dy > .35f) second = Mathf.Abs(dy) > Mathf.Abs(second) ? dy : second; }
                        else if (dy > .30f) other = true;
                    }
                    if (float.IsNaN(surf)) RoadNote("no road surface", p, ei); if (roads > 1 && second != 0) RoadNote(Mathf.Abs(second) < 1.5f ? "second surface close" : "second surface under 4.4 m", p, ei, second);
                    if (other) RoadNote("something on the lane", p, ei);
                    if (Physics.Raycast(new Vector3(p.x, y0 + .3f, p.z), Vector3.up, out var up, 4.2f, mask, QueryTriggerInteraction.Ignore)) RoadNote("low ceiling", p, ei, up.distance + .3f);
                    int nc = Physics.OverlapBoxNonAlloc(new Vector3(p.x, y0 + 1.1f, p.z), new Vector3(.95f, .75f, .75f), roadCols, q, mask, QueryTriggerInteraction.Ignore); if (nc > 0) { string nm = roadCols[0].name; int sp = nm.IndexOf(' '); RoadNote("solid in the lane", p, ei); RoadWhat((sp > 0 ? nm.Substring(0, sp) : nm) + (E.cls >= 6 ? " (service)" : "")); roadBad[roadBad.Count - 1].name = nm; }
                    if (!float.IsNaN(surf)) { if (!float.IsNaN(last)) { float ds = Mathf.Max(.5f, t - lastT), st = Mathf.Abs(surf - last); if (st / ds > .105f) RoadNote("step or steep", p, ei, st / ds); } last = surf; lastT = t; } else last = float.NaN;
                    if (p.y < .3f && E.cls <= 5 && World.WalkOn(p, 1.65f)) RoadNote("sidewalk on the lane", p, ei);
                }
            }
            if (Time.realtimeSinceStartup - slice > .25f) { yield return null; slice = Time.realtimeSinceStartup; }
        }
        Debug.Log($"[ROADS] {roadEdges} edges, {roadSamples} lane samples in {Time.realtimeSinceStartup - t0:0.0} s");
    }
    // how much road surface lies on road surface of the same level (within 1.5 m), in square metres
    float areaSame, areaFight, areaStep; readonly Dictionary<(int, int), float> areaAt = new Dictionary<(int, int), float>();
    IEnumerator RoadArea()
    {
        float t0 = Time.realtimeSinceStartup; const float T = 100, C = .5f; const int N = (int)(T / C); var tris = new Dictionary<(int, int), List<Vector3>>(); int nt = 0;
        foreach (var mc in FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
        {
            if (!IsRoad(mc)) continue; var m = mc.sharedMesh; var v = m.vertices; var ix = m.triangles; for (int i = 0; i + 2 < ix.Length; i += 3)
            {
                Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]]; if (Vector3.Cross(b - a, c - a).y <= 1e-4f) continue; nt++; int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / T), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / T), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / T), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / T);
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) { if (!tris.TryGetValue((x, z), out var l)) tris[(x, z)] = l = new List<Vector3>(); l.Add(a); l.Add(b); l.Add(c); }
            }
        }
        yield return null; var H = new float[N * N]; var H2 = new float[N * N]; var hit = new byte[N * N]; float slice = Time.realtimeSinceStartup; double covered = 0;
        foreach (var kv in tris)
        {
            var (tx, tz) = kv.Key; float ox = tx * T, oz = tz * T; if (Mathf.Abs(ox + T / 2) > World.BX || Mathf.Abs(oz + T / 2) > World.BZ) continue; for (int i = 0; i < H.Length; i++) { H[i] = H2[i] = float.NaN; hit[i] = 0; }
            var l = kv.Value; for (int i = 0; i < l.Count; i += 3)
            {
                Vector3 a = l[i], b = l[i + 1], c = l[i + 2]; float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(den) < 1e-5f) continue; float id = 1 / den;
                int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - ox) / C - .5f)), x1 = Mathf.Min(N - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - ox) / C - .5f)), z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - oz) / C - .5f)), z1 = Mathf.Min(N - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - oz) / C - .5f));
                for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float px = ox + (x + .5f) * C, pz = oz + (z + .5f) * C, u = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * id, w = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * id, s = 1 - u - w; if (u < 1e-4f || w < 1e-4f || s < 1e-4f) continue; float y = u * a.y + w * b.y + s * c.y; int k = z * N + x;
                        if (float.IsNaN(H[k])) { H[k] = y; covered++; continue; } float d = Mathf.Abs(y - H[k]); bool same = d < 1.5f; if (!same) { if (float.IsNaN(H2[k])) { H2[k] = y; continue; } d = Mathf.Abs(y - H2[k]); same = d < 1.5f; }
                        if (same && hit[k] == 0) { hit[k] = 1; areaSame += C * C; if (d < .006f) areaFight += C * C; else areaStep += C * C; var key = ((int)Mathf.Floor(px / 20), (int)Mathf.Floor(pz / 20)); areaAt.TryGetValue(key, out float ar); areaAt[key] = ar + C * C; }
                    }
            }
            if (Time.realtimeSinceStartup - slice > .25f) { yield return null; slice = Time.realtimeSinceStartup; }
        }
        Debug.Log($"[ROADS] {nt} road triangles, {covered * C * C / 1e6:0.00} km2 of road, {areaSame:0} m2 lie on other road surface of the same level ({areaFight:0} m2 at exactly the same height, {areaStep:0} m2 with a step), {Time.realtimeSinceStartup - t0:0.0} s");
    }
    readonly List<(Vector3 p, int n, string what)> roadWorst = new List<(Vector3, int, string)>();
    void RoadReport()
    {
        foreach (var kv in roadSum) Debug.Log($"[ROADS] {kv.Key}: {kv.Value} samples"); { var sl = new List<KeyValuePair<string, int>>(roadSolid); sl.Sort((x, y) => y.Value.CompareTo(x.Value)); string so = ""; for (int i = 0; i < Mathf.Min(60, sl.Count); i++) so += $" {sl[i].Key} {sl[i].Value}"; Debug.Log("[ROADS] solid things:" + so); } int Cnt(string w) => roadSum.TryGetValue(w, out int n) ? n : 0;
        var cells = new Dictionary<(int, int), Dictionary<string, int>>(); var rep = new Dictionary<(int, int), Vector3>(); foreach (var b in roadBad) { var k = (Mathf.FloorToInt(b.p.x / 40), Mathf.FloorToInt(b.p.z / 40)); if (!cells.TryGetValue(k, out var d)) { cells[k] = d = new Dictionary<string, int>(); rep[k] = b.p; } d.TryGetValue(b.what, out int n); d[b.what] = n + 1; }
        var l = new List<(int n, (int, int) k)>(); foreach (var kv in cells) { int n = 0; foreach (var x in kv.Value.Values) n += x; l.Add((n, kv.Key)); } l.Sort((a, b) => b.n.CompareTo(a.n));
        for (int i = 0; i < Mathf.Min(40, l.Count); i++) { var d = cells[l[i].k]; string s = ""; foreach (var kv in d) s += $" {kv.Key} {kv.Value}"; roadWorst.Add((rep[l[i].k], l[i].n, s)); Debug.Log($"[ROADS] worst {i}: {rep[l[i].k].ToString("0.0")} {l[i].n}:{s}"); }
        var al = new List<(float a, (int, int) k)>(); foreach (var kv in areaAt) al.Add((kv.Value, kv.Key)); al.Sort((a, b) => b.a.CompareTo(a.a)); for (int i = 0; i < Mathf.Min(25, al.Count); i++) Debug.Log($"[ROADS] area {i}: {al[i].a:0} m2 at {al[i].k.Item1 * 20 + 10},{al[i].k.Item2 * 20 + 10}");
        // for looking at them in detail elsewhere
        if (!string.IsNullOrEmpty(shotDir)) { var sb = new System.Text.StringBuilder(); foreach (var b in roadBad) sb.Append(b.what).Append('\t').Append(b.p.x.ToString("0.0")).Append('\t').Append(b.p.y.ToString("0.00")).Append('\t').Append(b.p.z.ToString("0.0")).Append('\t').Append(b.edge).Append('\t').Append(World.edges[b.edge].cls).Append('\t').Append(b.v.ToString("0.00")).Append('\t').Append(b.name).Append('\n'); File.WriteAllText(Path.Combine(shotDir, "bad.tsv"), sb.ToString()); }
        Check("no road surface on another", areaSame < 400, $"{areaSame:0} m2"); Check("every lane has its surface", Cnt("no road surface") < roadSamples / 5000, $"{Cnt("no road surface")}"); Check("nothing solid in a lane", Cnt("solid in the lane") + Cnt("something on the lane") < roadSamples / 3000, $"{Cnt("solid in the lane")} + {Cnt("something on the lane")}"); Check("headroom", Cnt("low ceiling") + Cnt("second surface under 4.4 m") < roadSamples / 5000, $"{Cnt("low ceiling")} + {Cnt("second surface under 4.4 m")}"); Check("no second surface close by", Cnt("second surface close") < roadSamples / 5000, $"{Cnt("second surface close")}"); Check("no steps", Cnt("step or steep") < roadSamples / 4000, $"{Cnt("step or steep")}"); Check("no sidewalk on a lane", Cnt("sidewalk on the lane") < roadSamples / 3000, $"{Cnt("sidewalk on the lane")}");
    }
    IEnumerator RoadPics()
    {
        hud.gameObject.SetActive(false); player.Teleport(World.spawn, 0); if (string.IsNullOrEmpty(shotDir)) yield break; var list = new List<(string n, Vector3 p, Vector3 l, float fov)>(); string f = Path.Combine(shotDir, "..", "roads_places.txt");
        if (File.Exists(f)) foreach (var line in File.ReadAllLines(f)) { var c = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (c.Length < 7 || c[0].StartsWith("#")) continue; float F(int i) => float.Parse(c[i], System.Globalization.CultureInfo.InvariantCulture); list.Add((c[0], new Vector3(F(1), F(2), F(3)), new Vector3(F(4), F(5), F(6)), c.Length > 7 ? F(7) : 55)); }
        for (int i = 0; i < Mathf.Min(8, roadWorst.Count); i++) { var w = roadWorst[i].p; list.Add(($"worst{i:00}_top", w + new Vector3(0, 70, -34), w, 50)); }
        rig.overrideOn = true; foreach (var (n, p, l, fov) in list) { rig.ovPos = p; rig.ovLook = l; rig.ovFov = fov; if (World.SnapToWalk(l, 600, out int wp, out float ws)) { var wq = World.walks[wp].Eval(ws, out _); wq.y = World.CURB + .05f; player.Teleport(wq, 0); } yield return new WaitForSeconds(1.1f); yield return Shot("rd_" + n); yield return new WaitForSeconds(.25f); }
        rig.overrideOn = false; rig.ovFov = 60;
    }
}
