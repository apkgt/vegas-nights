using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// What shoes and tyres leave behind and pick up. Puddles lie in the gutters (and wherever a hydrant has been knocked over); step in
// one and the next dozen steps leave wet prints that dry off in under a minute. Walk in the desert sand and your shoes carry its
// mud: prints with the tread of the sole, onto the pavement too, for a few minutes. Broken glass (car windows, shop windows,
// bottles) lies where it fell and crunches under every step. A wheel spinning in a puddle throws a fan of water out behind it.
public static class Feet
{
    static Game G => Game.I;
    public static int Prints, WetPrints, MudPrints, Crunches, Splashes, WheelSplashes; public static int PuddleCount => puddles.Count; public static int GlassCount => glass.Count;
    class State { public int wet, mud; public float shoes; }
    static readonly Dictionary<HumanBody, State> feet = new Dictionary<HumanBody, State>();
    public class Puddle { public Vector3 p; public float r; public int seed; public float until; public GameObject go; public bool tried; }
    static readonly List<Puddle> puddles = new List<Puddle>(); static readonly List<(Vector3 p, float r, float until)> glass = new List<(Vector3, float, float)>();
    static readonly List<(DecalProjector d, float t, float life, float a)> prints = new List<(DecalProjector, float, float, float)>(); static int printNext; const int PRINTS = 150;
    static Material wetL, wetR, mudL, mudR, shardsM, deepM, rimM; static Mesh shapeTmp; static AudioClip crunch; static bool built; static float showT, cleanT;

    public static void Init()
    {
        feet.Clear(); Prints = WetPrints = MudPrints = Crunches = Splashes = WheelSplashes = 0; glass.Clear();
        foreach (var pz in puddles) if (pz.go) Object.Destroy(pz.go); puddles.Clear(); built = false;
    }
    // ------------------------------------------------------------------ puddles in the gutters of the streets (the same ones every game)
    static void Build()
    {
        built = true; var E = World.edges;
        for (int e = 0; e < E.Count; e++)
        {
            var q = E[e]; if (q.rev >= 0 && q.rev < e) continue; if (!q.traffic || q.cls < 1 || q.cls > 4 || q.ys != null || q.len < 30 || Mathf.Abs(q.pa.y) > .6f || Mathf.Abs(q.pb.y) > .6f) continue;
            uint h = (uint)e * 2654435761u ^ 0x9E3779B9u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; if (h % 100 >= 11) continue;
            float s = q.len * (.15f + .7f * ((h >> 8) % 1000) / 1000f), side = ((h >> 20) & 1) == 0 ? 1 : -1; var p = q.At(s) + q.right * side * Mathf.Max(1.2f, q.halfW - .75f);
            puddles.Add(new Puddle { p = p, r = .8f + ((h >> 4) % 100) / 100f * 1.4f, seed = (int)(h & 0xffff), until = float.MaxValue });
        }
    }
    // a hydrant knocked over, a pool overflowing: a big puddle for ten minutes
    public static void Spill(Vector3 p, float r) { puddles.Add(new Puddle { p = p, r = r, seed = Random.Range(0, 99999), until = Time.time + 600 }); }
    public static bool InPuddle(Vector3 p, out Puddle which)
    {
        which = null; foreach (var q in puddles) { float dx = q.p.x - p.x, dz = q.p.z - p.z; if (dx * dx + dz * dz < q.r * q.r * .8f && Mathf.Abs(q.p.y - p.y) < 1.2f) { which = q; return true; } }
        return false;
    }
    static void Show(float dt)
    {
        if ((showT -= dt) > 0) return; showT = .5f; if (!G.cam) return; var cam = G.cam.transform.position;
        if (!deepM) { deepM = Mats.Lit(new Color(.018f, .021f, .026f), .985f, 0); rimM = Mats.Lit(new Color(.045f, .047f, .05f), .72f, 0); }
        for (int i = puddles.Count - 1; i >= 0; i--)
        {
            var q = puddles[i]; if (Time.time > q.until) { if (q.go) Object.Destroy(q.go); puddles.RemoveAt(i); continue; }
            float dx = q.p.x - cam.x, dz = q.p.z - cam.z; bool near = dx * dx + dz * dz < 230 * 230;
            if (near && !q.go && !q.tried) Make(q); else if (!near && q.go) { Object.Destroy(q.go); q.go = null; q.tried = false; }
        }
    }
    static void Make(Puddle q)
    {
        q.tried = true; if (!Physics.Raycast(q.p + Vector3.up * 4, Vector3.down, out var h, 9, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .96f) return; q.p = h.point;
        var r = new System.Random(q.seed); const int S = 20; var inner = new MB(); var rim = new MB(); var rad = new float[S]; float ph = (float)r.NextDouble() * 10, stretch = 1 + (float)r.NextDouble() * .9f;
        for (int i = 0; i < S; i++) rad[i] = q.r * (.72f + .28f * Mathf.PerlinNoise(ph + i * .37f, ph * 2) + .12f * Mathf.Sin(i * 1.7f + ph));
        Vector3 P(int i, float k) { float a = i * Mathf.PI * 2 / S; return new Vector3(Mathf.Cos(a) * rad[i % S] * k * stretch, 0, Mathf.Sin(a) * rad[i % S] * k); }
        for (int i = 0; i < S; i++) { inner.Tri(Vector3.up * .012f, P(i + 1, .82f) + Vector3.up * .012f, P(i, .82f) + Vector3.up * .012f); rim.Quad(P(i, .82f) + Vector3.up * .011f, P(i + 1, .82f) + Vector3.up * .011f, P(i + 1, 1.08f) + Vector3.up * .006f, P(i, 1.08f) + Vector3.up * .006f); }
        var go = new GameObject("puddle"); go.transform.position = q.p; go.transform.rotation = Quaternion.Euler(0, (q.seed % 360), 0);
        var a = inner.Build("water", deepM, go.transform, false, true); var b = rim.Build("damp", rimM, go.transform, false, true); q.go = go;
        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    // bare ground: in the old city everything past its edge is desert; on the island, the sand and earth of its terrain (not the paved tiles)
    public static bool Soft(Vector3 p)
    {
        if (!World.Island) return Mathf.Abs(p.x) > World.BX || Mathf.Abs(p.z) > World.BZ;
        return Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var h, 1.6f, Game.GroundMask, QueryTriggerInteraction.Ignore) && h.collider && h.collider.name.StartsWith("Terrain");
    }
    // ------------------------------------------------------------------ a foot comes down (from Footsteps)
    public static void Step(HumanBody b, bool left, Vector3 p, Vector3 fwd, bool me, float sp)
    {
        if (!b || !G) return; if (!feet.TryGetValue(b, out var st)) feet[b] = st = new State();
        if (InPuddle(p, out _)) { st.wet = 14; Splashes++; Fx.Water(p + Vector3.up * .05f, fwd * sp * .3f + Vector3.up * 1.2f, .25f); Sfx.At(Sfx.Splash, p, Mathf.Clamp(.06f + sp * .03f, .05f, .25f), Random.Range(1.5f, 1.9f), 18); }
        else if (me && G.player.Swimming) st.wet = 18;
        if (Soft(p) && !World.Lake(p)) st.mud = 12;
        // glass underfoot
        foreach (var g in glass) { float dx = g.p.x - p.x, dz = g.p.z - p.z; if (dx * dx + dz * dz < g.r * g.r && Mathf.Abs(g.p.y - p.y) < 1) { Crunch(p, sp); break; } }
        if (st.wet > 0 || st.mud > 0)
        {
            bool mud = st.mud > 0; float k = mud ? Mathf.Clamp01(st.mud / 6f) : Mathf.Clamp01(st.wet / 10f); if (mud) st.mud--; else st.wet--;
            Print(p, fwd, left, mud, k);
        }
    }
    static void Print(Vector3 p, Vector3 fwd, bool left, bool mud, float k)
    {
        if (!G.cam || (p - G.cam.transform.position).sqrMagnitude > 60 * 60) return; if (!Physics.Raycast(p + Vector3.up * .35f, Vector3.down, out var h, 1, Game.GroundMask, QueryTriggerInteraction.Ignore)) return; if (!wetL) MakePrintMats();
        DecalProjector d; int slot;
        if (prints.Count < PRINTS) { d = NewPrint(); prints.Add((d, 0, 0, 0)); slot = prints.Count - 1; }
        else { printNext = (printNext + 1) % PRINTS; slot = printNext; d = prints[slot].d; if (!d) d = NewPrint(); }
        var f = Vector3.ProjectOnPlane(fwd, h.normal).normalized; if (f.sqrMagnitude < .1f) f = Vector3.forward;
        d.transform.SetPositionAndRotation(h.point + h.normal * .1f, Quaternion.LookRotation(-h.normal, f)); d.material = mud ? (left ? mudL : mudR) : (left ? wetL : wetR);
        d.pivot = Vector3.zero; d.size = new Vector3(.115f, .29f, .24f); float a = mud ? Mathf.Lerp(.45f, .95f, k) : Mathf.Lerp(.25f, .7f, k); d.fadeFactor = a; d.gameObject.SetActive(true);
        prints[slot] = (d, 0, mud ? 360 : 45, a); Prints++; if (mud) MudPrints++; else WetPrints++;
    }
    static DecalProjector NewPrint() { var go = new GameObject("print") { layer = Game.LFx }; var d = go.AddComponent<DecalProjector>(); d.drawDistance = 60; d.startAngleFade = 180; d.endAngleFade = 180; return d; }
    static void Crunch(Vector3 p, float sp)
    {
        if (!crunch) crunch = MakeCrunch(); Crunches++; Sfx.At(crunch, p, Mathf.Clamp(.18f + sp * .07f, .15f, .65f), Random.Range(.85f, 1.2f), 22);
        if (Random.value < .5f) Fx.Glow(p + Vector3.up * .02f, Random.insideUnitSphere * .3f + Vector3.up * .2f, .02f, .25f, new Color(.8f, .95f, 1f, .8f));
    }
    // glass came down here: shards on the ground, and a place that crunches
    public static void GlassAt(Vector3 c, float r)
    {
        if (!G || !G.cam) return; var ground = c; if (Physics.Raycast(c + Vector3.up * .3f, Vector3.down, out var h, 6, Game.GroundMask, QueryTriggerInteraction.Ignore)) ground = h.point; else return;
        glass.Add((ground, r, Time.time + 900)); if (glass.Count > 80) glass.RemoveAt(0);
        if (!shardsM) MakePrintMats(); int n = Mathf.Clamp(Mathf.RoundToInt(r * 2.2f), 1, 4);
        for (int i = 0; i < n; i++) { var at = ground + new Vector3(Random.Range(-r, r) * .6f, .5f, Random.Range(-r, r) * .6f); if (!Physics.Raycast(at, Vector3.down, out var g, 2, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; var go = new GameObject("glass shards") { layer = Game.LFx }; var d = go.AddComponent<DecalProjector>(); d.material = shardsM; d.drawDistance = 50; d.startAngleFade = 180; d.endAngleFade = 180; go.transform.SetPositionAndRotation(g.point + g.normal * .1f, Quaternion.LookRotation(-g.normal, Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward)); float s = Random.Range(.6f, 1.2f) * Mathf.Min(1.4f, r); d.size = new Vector3(s, s, .24f); d.pivot = Vector3.zero; Object.Destroy(go, 900); }
    }
    public static bool OnGlass(Vector3 p) { foreach (var g in glass) { float dx = g.p.x - p.x, dz = g.p.z - p.z; if (dx * dx + dz * dz < g.r * g.r && Mathf.Abs(g.p.y - p.y) < 1) return true; } return false; }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (!G || !G.started) return; if (!built) Build(); Show(dt);
        if ((cleanT -= dt) <= 0) { cleanT = 3; var dead = new List<HumanBody>(); foreach (var k in feet.Keys) if (!k) dead.Add(k); foreach (var k in dead) feet.Remove(k); for (int i = glass.Count - 1; i >= 0; i--) if (Time.time > glass[i].until) glass.RemoveAt(i); }
        for (int i = 0; i < prints.Count; i++) { var q = prints[i]; if (!q.d || q.life <= 0) continue; q.t += dt; float k = Mathf.Clamp01((q.life - q.t) / (q.life * .5f)); q.d.fadeFactor = q.a * k; if (q.t >= q.life) { q.d.gameObject.SetActive(false); q.life = 0; } prints[i] = q; }
        Wheels(dt);
    }
    // a wheel in a puddle: rolling through throws a sheet of water sideways, spinning throws a rooster tail out behind that wheel
    static void Wheels(float dt)
    {
        if (!G.cam) return; var cam = G.cam.transform.position;
        foreach (var c in Car.all)
        {
            if (!c || !c.rb || c.tracked || (c.transform.position - cam).sqrMagnitude > 90 * 90) continue; float v = c.rb.linearVelocity.magnitude;
            for (int i = 0; i < c.WheelCount; i++)
            {
                if (!c.WheelAt(i, out var at, out float slip) || !InPuddle(at, out _)) continue; float spin = Mathf.Abs(slip); if (v < 3 && spin < 2) continue;
                if (Random.value > dt * (18 + spin * 6 + v)) continue; WheelSplashes++;
                var f = c.transform.forward; float dir = Mathf.Sign(slip + c.Speed); var back = -f * dir;
                if (spin > 2) for (int k = 0; k < 3; k++) Fx.Water(at + Vector3.up * .15f + back * .35f, back * (2.5f + spin * .55f) + Vector3.up * (1.4f + spin * .25f) + c.rb.linearVelocity * .4f + Random.insideUnitSphere * .6f, Random.Range(.25f, .5f));
                if (v > 3) { var side = c.transform.right * Mathf.Sign(c.transform.InverseTransformPoint(at).x); Fx.Water(at + Vector3.up * .1f + side * .2f, side * (1 + v * .12f) + Vector3.up * (.8f + v * .07f) + c.rb.linearVelocity * .55f, Random.Range(.3f, .6f)); }
                if (Random.value < .2f) Sfx.At(Sfx.Splash, at, Mathf.Clamp(.08f + v * .012f + spin * .02f, .05f, .4f), Random.Range(1.1f, 1.5f), 35);
            }
        }
    }

    // ------------------------------------------------------------------ looks and sounds, all made here
    static void MakePrintMats()
    {
        Material M(Texture2D t) { var m = new Material(G.mDecal); m.SetTexture("Base_Map", t); m.SetFloat("Normal_Blend", 0); return m; }
        wetL = M(Sole(true, false)); wetR = M(Sole(false, false)); mudL = M(Sole(true, true)); mudR = M(Sole(false, true)); shardsM = M(Shards());
    }
    // a shoe sole, heel at the bottom, toe at the top, chevron lugs; wet: dark water, mud: brown with the tread pressed in
    static Texture2D Sole(bool left, bool mud)
    {
        const int W = 64, H = 160; var px = new Color32[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float u = (x + .5f) / W, v = (y + .5f) / H; if (left) u = 1 - u; float fu = (u - .5f - (v - .5f) * .07f);
                float fore = Sq((fu - .02f) / .46f) + Sq((v - .7f) / .29f), heel = Sq((u - .5f) / .38f) + Sq((v - .17f) / .16f), arch = v > .25f && v < .55f ? Sq((u - .56f) / .3f) : 9;
                float inside = Mathf.Min(fore, Mathf.Min(heel, arch)), edge = Mathf.Clamp01((1 - inside) * 6); if (edge <= 0) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }
                bool lug = Mathf.Repeat(v * 15 + Mathf.Abs(u - .5f) * 5, 1) < .5f || (heel < 1 && Mathf.Repeat(v * 22, 1) < .45f); float rim = inside > .7f ? 1 : 0;
                float noise = Mathf.PerlinNoise(x * .21f + (mud ? 5 : 0), y * .21f); float a; Color c;
                if (mud) { a = edge * (lug || rim > 0 ? .95f : .55f) * (.75f + noise * .25f); c = lug ? new Color(.27f, .18f, .1f) : new Color(.38f, .27f, .16f); }
                else { a = edge * (lug || rim > 0 ? .7f : .3f) * (.6f + noise * .4f); c = new Color(.03f, .035f, .042f); }
                px[y * W + x] = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(Mathf.Clamp01(a) * 255));
            }
        var t = Mats.Tex(W, H, px, false, false); t.wrapMode = TextureWrapMode.Clamp; return t;
    }
    static float Sq(float x) => x * x;
    // bits of broken glass: pale specks and slivers that catch the light
    static Texture2D Shards()
    {
        const int S = 128; var px = new Color32[S * S]; var r = new System.Random(11);
        for (int i = 0; i < 260; i++)
        {
            float cx = (float)r.NextDouble() * S, cy = (float)r.NextDouble() * S, d = Mathf.Sqrt(Sq(cx - S / 2f) + Sq(cy - S / 2f)) / (S / 2f); if (d > .95f || r.NextDouble() < d * .7f) continue; float len = 1 + (float)r.NextDouble() * (r.NextDouble() < .2 ? 7 : 2.5f), ang = (float)r.NextDouble() * 6.28f, b = .65f + (float)r.NextDouble() * .35f;
            for (float t = 0; t < len; t += .5f) { int x = (int)(cx + Mathf.Cos(ang) * t), y = (int)(cy + Mathf.Sin(ang) * t); if (x < 0 || y < 0 || x >= S || y >= S) continue; px[y * S + x] = new Color32((byte)(200 * b), (byte)(228 * b), (byte)(235 * b), (byte)(235 * b)); }
        }
        var tx = Mats.Tex(S, S, px, false, false, false, FilterMode.Bilinear); tx.wrapMode = TextureWrapMode.Clamp; return tx;
    }
    static AudioClip MakeCrunch()
    {
        const int SR = 44100; int n = (int)(SR * .3f); var d = new float[n]; var r = new System.Random(5);
        for (int k = 0; k < 46; k++)
        {
            int at = (int)(Mathf.Pow((float)r.NextDouble(), 1.5f) * n * .8f); float amp = .25f + (float)r.NextDouble() * .75f, f = 2500 + (float)r.NextDouble() * 7000; int len = 60 + r.Next(420);
            for (int i = 0; i < len && at + i < n; i++) { float e = Mathf.Exp(-i / (len * .22f)); d[at + i] += amp * e * (((float)r.NextDouble() * 2 - 1) * .65f + Mathf.Sin(i * f / SR * 6.283f) * .35f); }
        }
        float mx = .001f; foreach (var x in d) mx = Mathf.Max(mx, Mathf.Abs(x)); for (int i = 0; i < n; i++) d[i] = d[i] / mx * .9f;
        var c = AudioClip.Create("glass crunch", n, 1, SR, false); c.SetData(d, 0); return c;
    }
}
