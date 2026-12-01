using System.Collections.Generic;
using UnityEngine;

// Gore (Options.Gore: 0 none, 1 blood, 2 full). Limbs really come off: the part is cut out of the skinned body as it is posed,
// becomes a physics object with raw ends, and the stump bleeds. Heads can burst, blasts leave pieces, pools leave footprints.
public static class Gore
{
    public static bool Blood => Options.Gore > 0; public static bool Full => Options.Gore > 1; static Game G => Game.I;
    static Material flesh, bone, fleshGreen; static readonly List<GameObject> gibs = new List<GameObject>(); static Mesh[] chunkMesh; static Mesh discMesh, boneMesh;
    static Material Flesh(bool alien) { if (alien) return fleshGreen ? fleshGreen : fleshGreen = Mats.Lit(new Color(.05f, .22f, .11f), .62f); return flesh ? flesh : flesh = Mats.Lit(new Color(.26f, .022f, .018f), .62f); }
    static Material Bone => bone ? bone : bone = Mats.Lit(new Color(.70f, .63f, .50f), .35f);
    // which bones may come off, how thick the stump is, and what hangs on them
    static readonly (string bone, float r, float mass)[] LIMBS = { ("forearm.L", .045f, 2.2f), ("forearm.R", .045f, 2.2f), ("upperarm.L", .058f, 4f), ("upperarm.R", .058f, 4f), ("shin.L", .060f, 4.5f), ("shin.R", .060f, 4.5f), ("thigh.L", .085f, 10f), ("thigh.R", .085f, 10f), ("head", .062f, 5f) };

    // ------------------------------------------------------------------ called from damage code
    // a killing bullet: shotguns up close and heavy hits take the limb, rifles and plasma may burst the head
    public static void Killed(Ped p, Vector3 at, Vector3 dir, float dmg, Transform hitBone, bool head)
    {
        if (!Full || !p || !p.body) return; var near = G.PlayerPos - p.transform.position; if (near.sqrMagnitude < 2.4f * 2.4f) Splatter(dir);
        if (head && dmg > 60 && Random.value < (dmg > 110 ? .8f : .32f)) { BurstHead(p, dir); return; }
        if (dmg < 70 || Random.value > .55f) return; var t = hitBone ? Limb(hitBone.name) : null; if (t != null) Cut(p, t, dir * 3.5f + Vector3.up * 1.5f);
    }
    // a blast kills: the closer, the more pieces
    public static void Blasted(Ped p, Vector3 from, float power)
    {
        if (!Full || !p || !p.body) return; float k = power / 140f; int n = k > 1.5f ? Random.Range(2, 5) : k > .8f ? Random.Range(1, 3) : Random.value < .35f ? 1 : 0; var pool = new List<string> { "forearm.L", "forearm.R", "upperarm.L", "upperarm.R", "shin.L", "shin.R", "thigh.L", "thigh.R" }; var d = (p.Center - from).normalized;
        for (int i = 0; i < n; i++) { var b = pool[Random.Range(0, pool.Count)]; pool.RemoveAll(x => x == b || x.EndsWith(b.Substring(b.Length - 2)) && (x[0] == b[0] || b.StartsWith("upper") && x.StartsWith("fore") || b.StartsWith("fore") && x.StartsWith("upper") || b.StartsWith("thigh") && x.StartsWith("shin") || b.StartsWith("shin") && x.StartsWith("thigh"))); Cut(p, b, d * Random.Range(4f, 9f) + Vector3.up * Random.Range(3f, 6f)); if (pool.Count == 0) break; }
        Chunks(p.Center, d * 5 + Vector3.up * 3, Mathf.Clamp(Mathf.RoundToInt(k * 5), 2, 10), p.Alien); if (k > 2f && Random.value < .4f) BurstHead(p, d);
    }
    // hit by something very fast
    public static void Struck(Ped p, Vector3 v) { if (!Full || v.magnitude < 24 || Random.value > .45f) return; Cut(p, Random.value < .5f ? (Random.value < .5f ? "shin.L" : "shin.R") : Random.value < .5f ? "forearm.L" : "forearm.R", v * .5f + Vector3.up * 3); Chunks(p.Center, v * .4f + Vector3.up * 2, 3, p.Alien); }
    static string Limb(string b) { if (b.StartsWith("hand")) return "forearm" + b.Substring(4); if (b.StartsWith("foot")) return "shin" + b.Substring(4); foreach (var l in LIMBS) if (l.bone == b) return b; return null; }

    // ------------------------------------------------------------------ cutting
    class Cache { public int[] tris; public BoneWeight[] w; public Transform[] bones; } static readonly Dictionary<Mesh, (int[] t, BoneWeight[] w)> cache = new Dictionary<Mesh, (int[], BoneWeight[])>();
    // bodies and joints cannot be taken apart in the middle of a physics step (hit by a car, a rocket lands): do it right after
    static System.Collections.IEnumerator After(System.Action a) { yield return null; a(); }
    public static bool Cut(Ped p, string boneName, Vector3 vel)
    {
        if (Time.inFixedTimeStep) { G.StartCoroutine(After(() => { if (p) Cut(p, boneName, vel); })); return true; }
        var t = p.body.Bone(boneName); if (!t || t.localScale.x < .5f) return false; var sub = new HashSet<Transform>(t.GetComponentsInChildren<Transform>(true)); float r = .05f, mass = 3; foreach (var l in LIMBS) if (l.bone == boneName) { r = l.r; mass = l.mass; } float sc = Mathf.Max(.5f, t.lossyScale.y);
        var rag = p.GetComponentInChildren<Ragdoll>(); if (!rag) rag = p.body.GetComponent<Ragdoll>(); var go = new GameObject("limb " + boneName) { layer = Game.LRag }; go.transform.SetPositionAndRotation(t.position, t.rotation); bool any = false; Vector3 far = t.position; float fd = 0;
        foreach (var smr in p.body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.name.StartsWith("Acc_") && !smr.enabled || smr.name.EndsWith("_L1") || smr.name.EndsWith("_L2")) continue; if (smr.name.StartsWith("HairCards") && (boneName != "head" || !smr.enabled)) continue; var sm = smr.sharedMesh; if (!sm || !sm.isReadable) continue;
            if (!cache.TryGetValue(sm, out var c)) cache[sm] = c = (sm.triangles, sm.boneWeights); if (c.w == null || c.w.Length == 0) continue; var bones = smr.bones; var inB = new bool[bones.Length]; bool has = false; for (int i = 0; i < bones.Length; i++) if (bones[i] && sub.Contains(bones[i])) { inB[i] = true; has = true; } if (!has) continue;
            var baked = new Mesh(); smr.BakeMesh(baked, true); var V = baked.vertices; var N = baked.normals; var U = sm.uv; var map = new int[V.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1; var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nu = new List<Vector2>(); var nt = new List<int>(); var l2w = smr.transform.localToWorldMatrix; var w2l = go.transform.worldToLocalMatrix; float W(int i) { var b = c.w[i]; return (inB[b.boneIndex0] ? b.weight0 : 0) + (inB[b.boneIndex1] ? b.weight1 : 0) + (inB[b.boneIndex2] ? b.weight2 : 0) + (inB[b.boneIndex3] ? b.weight3 : 0); }
            for (int i = 0; i < c.t.Length; i += 3) { int a = c.t[i], b = c.t[i + 1], d = c.t[i + 2]; if (W(a) + W(b) + W(d) < 1.65f) continue; for (int k = 0; k < 3; k++) { int vi = c.t[i + k]; if (map[vi] < 0) { map[vi] = nv.Count; var wp = l2w.MultiplyPoint3x4(V[vi]); nv.Add(w2l.MultiplyPoint3x4(wp)); nn.Add(w2l.MultiplyVector(l2w.MultiplyVector(N[vi])).normalized); nu.Add(U.Length > vi ? U[vi] : Vector2.zero); float q = (wp - t.position).sqrMagnitude; if (q > fd) { fd = q; far = wp; } } nt.Add(map[vi]); } }
            Object.Destroy(baked); if (nt.Count < 9) continue; var m = new Mesh { name = "limb" }; m.SetVertices(nv); m.SetNormals(nn); m.SetUVs(0, nu); m.SetTriangles(nt, 0); m.RecalculateTangents(); m.RecalculateBounds(); var part = new GameObject(smr.name) { layer = Game.LRag }; part.transform.SetParent(go.transform, false); part.AddComponent<MeshFilter>().sharedMesh = m; part.AddComponent<MeshRenderer>().sharedMaterial = smr.sharedMaterial; any = true;
        }
        if (!any) { Object.Destroy(go); return false; } bool alien = p.Alien; var axis = (far - t.position).normalized; float len = Mathf.Sqrt(fd);
        Stump(go.transform, t.position + axis * .012f, -axis, r * sc * .92f, alien, true);
        var cap = go.AddComponent<CapsuleCollider>(); cap.radius = r * sc; cap.height = Mathf.Max(r * 2.2f, len); cap.direction = 1; var cg = new GameObject("c"); Object.Destroy(cg); cap.center = go.transform.InverseTransformPoint((t.position + far) * .5f); var la = go.transform.InverseTransformDirection(axis); cap.direction = Mathf.Abs(la.x) > Mathf.Abs(la.y) && Mathf.Abs(la.x) > Mathf.Abs(la.z) ? 0 : Mathf.Abs(la.y) > Mathf.Abs(la.z) ? 1 : 2;
        var rb = go.AddComponent<Rigidbody>(); rb.mass = mass; rb.linearVelocity = vel + Random.insideUnitSphere * 1.5f; rb.angularVelocity = Random.insideUnitSphere * 9; rb.angularDamping = 1.2f; rb.collisionDetectionMode = CollisionDetectionMode.Continuous; var sp = go.AddComponent<Bleeder>(); sp.local = go.transform.InverseTransformPoint(t.position); sp.dir = go.transform.InverseTransformDirection(-axis); sp.life = 2.6f; sp.power = .6f; sp.alien = alien; Keep(go, 45);
        // the body: hide what is gone, drop its physics, cap the stump
        if (rag) rag.Detach(t); foreach (var col in t.GetComponentsInChildren<Collider>()) col.enabled = false; t.localScale = Vector3.one * .001f; var par = t.parent; Stump(par, t.position - axis * .004f, axis, r * sc, alien, false); var bl = par.gameObject.AddComponent<Bleeder>(); bl.local = par.InverseTransformPoint(t.position); bl.dir = par.InverseTransformDirection(axis); bl.life = boneName == "head" ? 6.5f : 5; bl.power = boneName.StartsWith("thigh") || boneName == "head" ? 1.5f : 1; bl.alien = alien;
        Fx.Green = alien; Fx.Blood(t.position, axis, 2f, null); Fx.Green = false; Sfx.At(Sfx.Flesh, t.position, 1, .62f, 60); return true;
    }
    static void Stump(Transform parent, Vector3 at, Vector3 n, float r, bool alien, bool small)
    {
        if (!discMesh) { var mb = new MB(); const int S = 14; for (int i = 0; i < S; i++) { float a0 = i * 6.2832f / S, a1 = (i + 1) * 6.2832f / S, w0 = .9f + .18f * Mathf.Sin(i * 2.3f), w1 = .9f + .18f * Mathf.Sin((i + 1) % S * 2.3f); mb.Tri(new Vector3(0, .22f, 0), new Vector3(Mathf.Cos(a1) * w1, 0, Mathf.Sin(a1) * w1), new Vector3(Mathf.Cos(a0) * w0, 0, Mathf.Sin(a0) * w0)); } discMesh = mb.ToMesh("stump", true); var bm = new MB(); bm.Cyl(Vector3.zero, .26f, .20f, .62f, 9); boneMesh = bm.ToMesh("bone", true); }
        var g = new GameObject("stump"); g.transform.position = at; g.transform.rotation = Quaternion.FromToRotation(Vector3.up, n); g.transform.localScale = Vector3.one * r; g.transform.SetParent(parent, true); g.AddComponent<MeshFilter>().sharedMesh = discMesh; g.AddComponent<MeshRenderer>().sharedMaterial = Flesh(alien); var b = new GameObject("bone"); b.transform.SetParent(g.transform, false); b.AddComponent<MeshFilter>().sharedMesh = boneMesh; b.AddComponent<MeshRenderer>().sharedMaterial = alien ? Flesh(true) : Bone;
    }
    public static void BurstHead(Ped p, Vector3 dir)
    {
        if (Time.inFixedTimeStep) { G.StartCoroutine(After(() => { if (p) BurstHead(p, dir); })); return; }
        var t = p.body.Bone("head"); if (!t || t.localScale.x < .5f) return; var at = t.position + Vector3.up * .06f; var rag = p.body.GetComponent<Ragdoll>(); if (rag) rag.Detach(t); foreach (var col in t.GetComponentsInChildren<Collider>()) col.enabled = false; t.localScale = Vector3.one * .001f; foreach (var smr in p.body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (smr.name.StartsWith("HairCards") || smr.name == "Acc_Cap" || smr.name == "Acc_Glasses" || smr.name == "Acc_Helmet") smr.enabled = false; p.body.NoHair();
        var up = (t.position - t.parent.position).normalized; Stump(t.parent, t.position - up * .01f, up, .062f, p.Alien, false); var bl = t.parent.gameObject.AddComponent<Bleeder>(); bl.local = t.parent.InverseTransformPoint(t.position); bl.dir = t.parent.InverseTransformDirection(up); bl.life = 6; bl.power = 1.6f; bl.alien = p.Alien; Fx.Green = p.Alien; for (int i = 0; i < 3; i++) Fx.Blood(at, (dir + Random.insideUnitSphere * .7f).normalized, 2.2f, null); Fx.Green = false; Chunks(at, dir * 4 + Vector3.up * 2, 7, p.Alien, .5f); Sfx.At(Sfx.Flesh, at, 1, .55f, 70); Sfx.At(Sfx.Splash, at, .35f, 1.7f, 30);
    }
    // ------------------------------------------------------------------ pieces
    public static void Chunks(Vector3 at, Vector3 vel, int n, bool alien, float size = 1)
    {
        if (!Full) return; if (chunkMesh == null || !chunkMesh[0]) { chunkMesh = new Mesh[4]; for (int k = 0; k < 4; k++) { var v = new List<Vector3>(); var mb = new MB(); var rnd = new System.Random(k * 17 + 3); var pts = new Vector3[6]; Vector3[] ax = { Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.down, Vector3.back }; for (int i = 0; i < 6; i++) pts[i] = ax[i] * (.6f + .6f * (float)rnd.NextDouble()) + new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f) * .5f; int[] f = { 0, 1, 2, 1, 3, 2, 3, 4, 2, 4, 0, 2, 1, 0, 5, 3, 1, 5, 4, 3, 5, 0, 4, 5 }; for (int i = 0; i < f.Length; i += 3) mb.Tri(pts[f[i]], pts[f[i + 2]], pts[f[i + 1]]); chunkMesh[k] = mb.ToMesh("chunk", true); } }
        for (int i = 0; i < n; i++) { var go = new GameObject("chunk") { layer = Game.LRag }; go.transform.SetPositionAndRotation(at + Random.insideUnitSphere * .15f, Random.rotation); float s = Random.Range(.018f, .055f) * size; go.transform.localScale = Vector3.one * s; go.AddComponent<MeshFilter>().sharedMesh = chunkMesh[Random.Range(0, 4)]; go.AddComponent<MeshRenderer>().sharedMaterial = Random.value < .2f && !alien ? Bone : Flesh(alien); var c = go.AddComponent<SphereCollider>(); c.radius = .7f; var rb = go.AddComponent<Rigidbody>(); rb.mass = .25f; rb.linearVelocity = vel * Random.Range(.4f, 1.2f) + Random.insideUnitSphere * 3.2f; rb.angularVelocity = Random.insideUnitSphere * 14; rb.linearDamping = .2f; var b = go.AddComponent<Bleeder>(); b.life = .9f; b.power = .25f; b.alien = alien; b.dir = Vector3.up; Keep(go, 22); }
    }
    static void Keep(GameObject go, float life) { gibs.RemoveAll(x => !x); gibs.Add(go); if (gibs.Count > 70) { Object.Destroy(gibs[0]); gibs.RemoveAt(0); } Object.Destroy(go, life); }
    // close kills end up on you
    static void Splatter(Vector3 dir) { var pl = G.player; if (!pl || pl.InCar) return; var b = pl.body.Bone(Random.value < .6f ? "chest" : "head"); if (b) Fx.BodyDecal(b.position + pl.transform.forward * .14f + Random.insideUnitSphere * .08f, pl.transform.forward, Random.Range(.16f, .30f), b); }

    // ------------------------------------------------------------------ bloody footprints
    static readonly List<(Vector3 p, float r, float until)> wet = new List<(Vector3, float, float)>(); static int steps; static bool stepsGreen;
    public static void Wet(Vector3 p, float r) { if (!Full) return; wet.Add((p, r, Time.time + 60)); if (wet.Count > 60) wet.RemoveAt(0); }
    public static void Stepped(Vector3 p, Vector3 fwd) { if (!Full) return; for (int i = wet.Count - 1; i >= 0; i--) { if (Time.time > wet[i].until) { wet.RemoveAt(i); continue; } var d = wet[i].p - p; if (d.x * d.x + d.z * d.z < wet[i].r * wet[i].r) { steps = 9; break; } } if (steps <= 0) return; steps--; Fx.FootPrint(p, fwd, steps / 9f); }
}

// Pulses of blood from a wound.
public class Bleeder : MonoBehaviour
{
    public Vector3 local, dir; public float life = 4, power = 1; public bool alien; float t, next;
    void Update()
    {
        t += Time.deltaTime; if (t > life) { Destroy(this); return; } next -= Time.deltaTime; if (next > 0) return; next = .045f; float k = power * Mathf.Clamp01(1 - t / life) * (.35f + .65f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * 8.5f)), 2)); if (k < .05f) return; Fx.Green = alien; Fx.Spurt(transform.TransformPoint(local), transform.TransformDirection(dir), k); Fx.Green = false;
    }
}
