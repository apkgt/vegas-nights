using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// What the unusual weapons look like: beams, pulses, columns of light, flame jets, frost, ash, black holes. Everything is pooled and
// draws with Resources/Exotic/M_Energy, M_Frost and M_Ash.
public static class ExoticFx
{
    static Game G => Game.I; static Material energy, frost, ash; static Transform root; static bool ready; static Mesh sphere, quad, tube;
    public static Material Energy => energy ? energy : energy = Resources.Load<Material>("Exotic/M_Energy"); public static Material FrostMat => frost ? frost : frost = Resources.Load<Material>("Exotic/M_Frost"); public static Material AshMat => ash ? ash : ash = Resources.Load<Material>("Exotic/M_Ash");
    static readonly int COLOR = Shader.PropertyToID("_Color"), LEN = Shader.PropertyToID("_Len"), CORE = Shader.PropertyToID("_Core"), AMOUNT = Shader.PropertyToID("_Amount"), BASE = Shader.PropertyToID("_BaseColor");
    public static Material Make(float mode, Color c, float speed = 4, float core = 1, float noise = .6f) { var m = new Material(Energy); m.SetFloat("_Mode", mode); m.SetColor(COLOR, c); m.SetFloat("_Speed", speed); m.SetFloat(CORE, core); m.SetFloat("_Noise", noise); return m; }
    static Mesh Prim(PrimitiveType t) { var g = GameObject.CreatePrimitive(t); var m = g.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(g); return m; }
    static ParticleSystem jet, glow, jetCore, licks, lickGlow, snow, flakes, embers, bolts;

    static void Init()
    {
        if (ready && root) return; ready = true; root = new GameObject("Exotic fx").transform; lines.Clear(); pulses.Clear(); fires.Clear(); sphere = Prim(PrimitiveType.Sphere); quad = Prim(PrimitiveType.Quad); var mb = new MB(); mb.Cyl(Vector3.zero, 1, 1, 1, 36, false); tube = mb.ToMesh("column", true);
        AnimationCurve Grow(float a, float b) => new AnimationCurve(new Keyframe(0, a, 0, (b - a) * 2f), new Keyframe(1, b, 0, 0));
        // soft clouds of fire that glow, a bright stretched core near the nozzle, some real flames in between and dark smoke at the end
        jet = System("flame cloud", PartT(G.tPartAlpha, "T_Flame", 1.75f), 900, -.22f, true, Grow(.16f, 1.5f), .10f, Grad((0, new Color(1, .95f, .85f, 0)), (.06f, new Color(1, .95f, .82f, .72f)), (.40f, new Color(1, .78f, .55f, .72f)), (.75f, new Color(.85f, .42f, .25f, .42f)), (1, new Color(.28f, .10f, .06f, 0))));
        glow = System("flame glow", PartT(G.tPartAdd, "T_Flame", 1.15f), 700, -.22f, true, Grow(.18f, 1.55f), .10f, Grad((0, new Color(1, .9f, .7f, 0)), (.05f, new Color(1, .85f, .6f, .55f)), (.5f, new Color(1, .55f, .25f, .38f)), (1, new Color(.4f, .06f, .02f, 0))));
        jetCore = System("flame core", Part(G.tPartAdd, "spark", 2.0f), 500, -.05f, false, Grow(.35f, 1.0f), .04f, Grad((0, new Color(.45f, .62f, 1, .7f)), (.16f, new Color(1, .84f, .58f, .6f)), (.6f, new Color(1, .42f, .12f, .3f)), (1, new Color(.5f, .1f, .02f, 0))), true);
        licks = System("flame licks", PartT(G.tPartAlpha, "T_Lick", 1.8f), 900, -.16f, true, Grow(.5f, 1.1f), .10f, Grad((0, new Color(1, .95f, .85f, 0)), (.14f, new Color(1, .95f, .85f, .85f)), (.6f, new Color(1, .8f, .6f, .7f)), (1, new Color(.7f, .3f, .15f, 0))));
        lickGlow = System("lick glow", PartT(G.tPartAdd, "T_Lick", 1.2f), 600, -.16f, true, Grow(.5f, 1.15f), .10f, Grad((0, new Color(1, .8f, .5f, 0)), (.14f, new Color(1, .75f, .4f, .5f)), (1, new Color(.7f, .2f, .05f, 0))));
        snow = System("cold gas", Part(G.tPartAlpha, "smoke", 1.35f), 900, .01f, true, Grow(.22f, 1.6f), .10f, Grad((0, new Color(1, 1, 1, .0f)), (.07f, new Color(.95f, .98f, 1, .8f)), (.5f, new Color(.92f, .97f, 1, .45f)), (1, new Color(.9f, .95f, 1, 0))));
        flakes = System("ash flakes", Part(G.tPartLit, "drop", 1), 1400, -.035f, false, Grow(1, .35f), .05f, Grad((0, Color.white), (.7f, Color.white), (1, new Color(1, 1, 1, 0)))); embers = System("embers", Part(G.tPartAdd, "spark", 2.8f), 1200, -.06f, false, Grow(1, .2f), .04f, Grad((0, Color.white), (.6f, Color.white), (1, new Color(1, 1, 1, 0)))); var no = embers.noise; no.enabled = true; no.strength = .8f; no.frequency = .9f; var nf = flakes.noise; nf.enabled = true; nf.strength = .55f; nf.frequency = .7f;
        bolts = System("arcs", Part(G.tPartAdd, "spark", 3f), 600, .25f, false, Grow(1, .3f), .02f, Grad((0, Color.white), (1, new Color(1, 1, 1, 0))), true);
    }
    static Gradient Grad(params (float t, Color c)[] k) { var g = new Gradient(); var ck = new GradientColorKey[k.Length]; var ak = new GradientAlphaKey[k.Length]; for (int i = 0; i < k.Length; i++) { ck[i] = new GradientColorKey(new Color(k[i].c.r, k[i].c.g, k[i].c.b), k[i].t); ak[i] = new GradientAlphaKey(k[i].c.a, k[i].t); } g.SetKeys(ck, ak); return g; }
    static Material Part(Material template, string tex, float boost) { var m = new Material(template); m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Fx/" + tex)); m.SetColor(BASE, new Color(boost, boost, boost, 1)); return m; }
    static Material PartT(Material template, string res, float boost) { var m = new Material(template); m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Exotic/" + res)); m.SetColor(BASE, new Color(boost, boost, boost, 1)); return m; }
    static ParticleSystem System(string name, Material mat, int max, float gravity, bool sheet, AnimationCurve size, float drag, Gradient col, bool stretch = false)
    {
        var go = new GameObject("Fx " + name) { layer = Game.LFx }; go.transform.SetParent(root, false); var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); var m = ps.main; m.loop = false; m.playOnAwake = false; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = max; m.gravityModifier = gravity; m.startSpeed = 0; m.duration = 1; var e = ps.emission; e.enabled = false; var sh = ps.shape; sh.enabled = false;
        if (sheet) { var t = ps.textureSheetAnimation; t.enabled = true; t.numTilesX = 4; t.numTilesY = 4; t.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, .999f)); } var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1, size); if (drag > 0) { var l = ps.limitVelocityOverLifetime; l.enabled = true; l.dampen = drag; l.limit = .5f; } var c = ps.colorOverLifetime; c.enabled = true; c.color = col;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard; if (stretch) { r.lengthScale = 1.4f; r.velocityScale = .04f; } r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 4; ps.Play(); return ps;
    }
    static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, float size, float life, Color c, float spin = 0, float tilt = -1) { var e = new ParticleSystem.EmitParams { position = p, velocity = v, startSize = size, startLifetime = life, startColor = c, rotation = tilt < 0 ? Random.Range(0, 360f) : Random.Range(-tilt, tilt), angularVelocity = spin, applyShapeToPosition = false }; ps.Emit(e, 1); }
    static Vector3 Rnd(float r) => Random.insideUnitSphere * r;

    // ------------------------------------------------------------------ beams that flash and fade
    class Line { public LineRenderer r; public Material m; public float t, dur, w, jit; public Vector3 a, b; public int n; public Color c; } static readonly List<Line> lines = new List<Line>();
    static LineRenderer NewLine(string n, Material m, int pts) { var r = new GameObject(n) { layer = Game.LFx }.AddComponent<LineRenderer>(); r.transform.SetParent(root, false); r.sharedMaterial = m; r.positionCount = pts; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.textureMode = LineTextureMode.Stretch; r.numCapVertices = 2; r.alignment = LineAlignment.View; return r; }
    public static void Beam(Vector3 a, Vector3 b, Color c, float width, float dur, float jitter = 0, float core = 1)
    {
        Init(); Line l = null; foreach (var x in lines) if (x.t >= x.dur) { l = x; break; } if (l == null) { if (lines.Count >= 26) return; l = new Line { m = Make(0, c) }; l.r = NewLine("beam", l.m, 2); lines.Add(l); }
        float len = Vector3.Distance(a, b); l.n = jitter > 0 ? Mathf.Clamp((int)(len / 1.1f) + 2, 4, 40) : 2; l.a = a; l.b = b; l.c = c; l.w = width; l.t = 0; l.dur = dur; l.jit = jitter; l.m.SetColor(COLOR, c); l.m.SetFloat(LEN, len); l.m.SetFloat(CORE, core); l.r.positionCount = l.n; l.r.enabled = true; Shape(l, 1);
    }
    static void Shape(Line l, float k)
    {
        l.r.widthMultiplier = l.w * Mathf.Pow(Mathf.Max(0, k), .6f); l.r.startColor = l.r.endColor = new Color(1, 1, 1, k); var d = l.b - l.a; Vector3 s = Vector3.Cross(d, Vector3.up); if (s.sqrMagnitude < 1e-4f) s = Vector3.right; s.Normalize(); var u = Vector3.Cross(s, d).normalized;
        for (int i = 0; i < l.n; i++) { float f = i / (float)(l.n - 1), e = Mathf.Sin(f * Mathf.PI); var p = l.a + d * f; if (l.jit > 0) p += (s * Random.Range(-1f, 1f) + u * Random.Range(-1f, 1f)) * (l.jit * Mathf.Min(1, e * 3)); l.r.SetPosition(i, p); }
    }
    // ------------------------------------------------------------------ pulses: a shell that grows, with a ring on the ground
    class Pulse { public GameObject go; public Material m, rm; public Transform ring; public float t, dur, r0, r1; public Color c; } static readonly List<Pulse> pulses = new List<Pulse>();
    public static void Shell(Vector3 p, Color c, float r0, float r1, float dur, bool ground = true, float noise = .6f)
    {
        Init(); Pulse q = null; foreach (var x in pulses) if (x.t >= x.dur) { q = x; break; }
        if (q == null) { if (pulses.Count >= 10) return; q = new Pulse { m = Make(2, c, 2, 1, noise), rm = Make(4, c, 2) }; q.go = new GameObject("pulse") { layer = Game.LFx }; q.go.transform.SetParent(root, false); q.go.AddComponent<MeshFilter>().sharedMesh = sphere; Plain(q.go.AddComponent<MeshRenderer>(), q.m); var g = new GameObject("ring") { layer = Game.LFx }; g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = quad; Plain(g.AddComponent<MeshRenderer>(), q.rm); q.ring = g.transform; pulses.Add(q); }
        q.t = 0; q.dur = dur; q.r0 = r0; q.r1 = r1; q.c = c; q.go.transform.position = p; q.go.SetActive(true); bool flat = ground && Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var h, 7, Game.GroundMask, QueryTriggerInteraction.Ignore); q.ring.gameObject.SetActive(flat); if (flat) { Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out h, 7, Game.GroundMask, QueryTriggerInteraction.Ignore); q.ring.SetPositionAndRotation(h.point + h.normal * .12f, Quaternion.LookRotation(-h.normal)); }
    }
    public static void Plain(MeshRenderer r, Material m) { r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; }
    public static GameObject Ball(Transform parent, Material m, float radius) { Init(); var g = new GameObject("ball") { layer = Game.LFx }; g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = sphere; Plain(g.AddComponent<MeshRenderer>(), m); g.transform.localScale = Vector3.one * radius * 2; return g; }
    public static GameObject Card(Transform parent, Material m, float size) { Init(); var g = new GameObject("card") { layer = Game.LFx }; g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = quad; Plain(g.AddComponent<MeshRenderer>(), m); g.transform.localScale = Vector3.one * size; return g; }
    public static GameObject Column(Transform parent, Material m) { Init(); var g = new GameObject("column") { layer = Game.LFx }; g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = tube; Plain(g.AddComponent<MeshRenderer>(), m); return g; }
    // a beam that is there as long as somebody keeps setting it
    public class Ray
    {
        LineRenderer r; readonly Material m; int frame = -9; public Ray(Color c, float speed = 5, float core = 1, float noise = .6f) { Init(); m = Make(0, c, speed, core, noise); r = NewLine("ray", m, 2); r.enabled = false; }
        public void Set(Vector3 a, Vector3 b, float w0, float w1, float sag = 0, int n = 2, float jitter = 0)
        {
            if (!r) { Init(); r = NewLine("ray", m, 2); } frame = Time.frameCount; r.enabled = true; r.positionCount = n; r.startWidth = w0; r.endWidth = w1; m.SetFloat(LEN, Vector3.Distance(a, b)); for (int i = 0; i < n; i++) { float f = n > 1 ? i / (float)(n - 1) : 0, e = Mathf.Sin(f * Mathf.PI); r.SetPosition(i, Vector3.Lerp(a, b, f) + Vector3.up * (-sag * e) + (jitter > 0 ? Rnd(jitter * e) : Vector3.zero)); }
        }
        public void Tint(Color c) => m.SetColor(COLOR, c); public void Tick() { if (r && r.enabled && Time.frameCount - frame > 1) r.enabled = false; } public void Off() { if (r) r.enabled = false; }
    }

    // ------------------------------------------------------------------ flames
    public static void Flame(Vector3 p, Vector3 v, float k = 1) { Init(); Emit(jet, p, v + Rnd(v.magnitude * .055f), Random.Range(1.2f, 1.9f) * k, Random.Range(.55f, .9f), Color.white, Random.Range(-80, 80)); if (Random.value < .65f) Emit(glow, p, v * 1.02f + Rnd(v.magnitude * .05f), Random.Range(1.3f, 2.1f) * k, Random.Range(.5f, .8f), Color.white, Random.Range(-80, 80)); if (Random.value < .35f) Emit(jetCore, p, v * 1.08f + Rnd(v.magnitude * .03f), Random.Range(.12f, .26f) * k, Random.Range(.18f, .34f), Color.white); if (Random.value < .10f) Fx.Smoke(p + v * .62f + Rnd(.4f), v * .10f + Vector3.up * 1.6f, .9f, .12f, 1.9f); if (Random.value < .25f) Emit(embers, p, v * .8f + Rnd(2), Random.Range(.02f, .05f), Random.Range(.5f, 1.1f), new Color(1, .6f, .2f, 1)); }
    public static void Lick(Vector3 p, Vector3 v, float size) { Init(); float s = size * Random.Range(1.5f, 2.2f); var q = p + Vector3.up * s * .30f; Emit(licks, q, v * .5f + Rnd(.12f), s, Random.Range(.35f, .65f), Color.white, Random.Range(-14, 14), 16); if (Random.value < .6f) Emit(lickGlow, q, v * .5f + Rnd(.12f), s * 1.1f, Random.Range(.3f, .5f), Color.white, 0, 14); if (Random.value < .3f) Emit(glow, p, v + Rnd(.2f), size * 1.9f, Random.Range(.3f, .5f), new Color(1, 1, 1, .7f), Random.Range(-60, 60)); if (Random.value < .12f) Emit(embers, p, v + Rnd(.8f) + Vector3.up * .6f, Random.Range(.015f, .035f), Random.Range(.6f, 1.3f), new Color(1, .55f, .18f, 1)); }
    public static void Pilot(Vector3 p) { Init(); Emit(licks, p + Vector3.up * .02f, Vector3.up * .10f, Random.Range(.06f, .085f), Random.Range(.10f, .18f), new Color(.75f, .85f, 1, 1), 0, 10); Emit(lickGlow, p + Vector3.up * .02f, Vector3.up * .10f, .07f, .12f, new Color(.5f, .7f, 1, 1), 0, 10); }
    public static void Cold(Vector3 p, Vector3 v, float k = 1, float a = .5f) { Init(); Emit(snow, p, v + Rnd(v.magnitude * .05f), Random.Range(.5f, .9f) * k, Random.Range(.45f, .85f), new Color(.88f, .95f, 1, a), Random.Range(-60, 60)); if (Random.value < .5f) Emit(embers, p, v * .9f + Rnd(1.2f), Random.Range(.012f, .03f), Random.Range(.4f, .9f), new Color(.7f, .92f, 1, .9f)); }
    public static void Ember(Vector3 p, Vector3 v, float size, float life, Color c) { Init(); Emit(embers, p, v, size, life, c); }
    public static void Flake(Vector3 p, Vector3 v, float size, float life, float grey) { Init(); Emit(flakes, p, v, size, life, new Color(grey, grey * .98f, grey * .95f, 1), Random.Range(-200, 200)); }
    public static void Arc(Vector3 p, float r, Color c) { Init(); Emit(bolts, p + Rnd(r * .3f), Rnd(r * 7), Random.Range(.03f, .06f), Random.Range(.1f, .3f), c); }
    // a body falls to ash: flakes and embers from its surface
    static Mesh baked; static readonly List<Vector3> verts = new List<Vector3>();
    public static void Crumble(HumanBody b, Vector3 wind, int n, Color glow)
    {
        Init(); if (!baked) baked = new Mesh(); SkinnedMeshRenderer s = null; foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.name == "Human") s = r; if (!s) foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.enabled && !r.name.StartsWith("Hair")) { s = r; break; } if (!s || !s.sharedMesh.isReadable) return; s.BakeMesh(baked, true); baked.GetVertices(verts); if (verts.Count == 0) return; var m = s.transform.localToWorldMatrix;
        for (int i = 0; i < n; i++) { var p = m.MultiplyPoint3x4(verts[Random.Range(0, verts.Count)]); if (Random.value < .72f) Emit(flakes, p, wind * Random.Range(.4f, 1.3f) + Rnd(.5f) + Vector3.up * Random.Range(-.2f, .9f), Random.Range(.012f, .045f), Random.Range(1.2f, 3.2f), Color.Lerp(new Color(.07f, .065f, .06f, 1), new Color(.5f, .48f, .45f, 1), Random.value * Random.value), Random.Range(-220, 220)); else Emit(embers, p, wind * Random.Range(.4f, 1.2f) + Rnd(.6f) + Vector3.up * Random.Range(.1f, 1.2f), Random.Range(.015f, .04f), Random.Range(.5f, 1.6f), glow); }
    }

    // ------------------------------------------------------------------ burning ground
    class Patch { public Vector3 p, n; public float t, life, size, next; public bool mine; public Light l; } static readonly List<Patch> fires = new List<Patch>(); static float fireHurt; static readonly List<Light> fireLights = new List<Light>(); static AudioSource crackle; public static int Fires => fires.Count;
    public static void Burn(Vector3 p, Vector3 n, float size, float life, bool mine)
    {
        Init(); if (World.Lake(p)) return; Patch best = null; foreach (var f in fires) if ((f.p - p).sqrMagnitude < size * size * .36f) best = f; if (best != null) { best.life = Mathf.Max(best.life, best.t + life * .8f); best.size = Mathf.Min(1.6f, best.size + .03f); best.mine |= mine; return; }
        if (fires.Count >= 46) fires.RemoveAt(0); fires.Add(new Patch { p = p, n = n, life = life * Random.Range(.85f, 1.2f), size = size, mine = mine }); if (Random.value < .6f) Fx.Mark(p, n, size * Random.Range(1.5f, 2.2f));
    }
    public static void Douse(Vector3 p, float r) { for (int i = fires.Count - 1; i >= 0; i--) if ((fires[i].p - p).sqrMagnitude < r * r) fires.RemoveAt(i); }
    static void TickFires(float dt)
    {
        fireHurt -= dt; bool hurt = fireHurt <= 0; if (hurt) fireHurt = .3f; int lit = 0; var cam = G.cam ? G.cam.transform.position : Vector3.zero; Vector3 near = cam; float nd = 1e9f;
        for (int i = fires.Count - 1; i >= 0; i--)
        {
            var f = fires[i]; f.t += dt; if (f.t > f.life) { fires.RemoveAt(i); continue; } float k = Mathf.Clamp01(f.t * 3) * Mathf.Clamp01((f.life - f.t) / 1.6f); float d2 = (f.p - cam).sqrMagnitude; f.next -= dt; if (f.next <= 0 && d2 < 110 * 110) { f.next = Random.Range(.045f, .09f); var q = f.p + Vector3.ProjectOnPlane(Rnd(f.size * .75f), f.n) + f.n * .05f; Lick(q, Vector3.up * Random.Range(.7f, 1.5f), f.size * Random.Range(.55f, .95f) * (.4f + .6f * k)); if (Random.value < .10f) Fx.Smoke(q + Vector3.up * .8f, Vector3.up * 1.4f, .7f * f.size, .22f, 2.2f); }
            if (d2 < nd) { nd = d2; near = f.p; } if (lit < 4 && i % 3 == 0 && d2 < 70 * 70) { while (fireLights.Count <= lit) { var l = new GameObject("fire light").AddComponent<Light>(); l.transform.SetParent(root, false); l.type = LightType.Point; l.shadows = LightShadows.None; l.color = new Color(1, .55f, .22f); fireLights.Add(l); } var fl = fireLights[lit++]; if (fl) { fl.enabled = true; fl.transform.position = f.p + Vector3.up * .7f; fl.range = 9; fl.intensity = 7 * k * Random.Range(.75f, 1.15f); } }
            if (!hurt || k < .3f) continue; foreach (var p in Ped.all) if (p && !p.Dead && p.st != Ped.State.Ride && Mathf.Abs(p.Center.y - f.p.y) < 2 && Flat(p.Center - f.p) < f.size * .95f) Ablaze.On(p, .55f, f.mine); if (!G.player.InCar && !G.busy && Flat(G.PlayerPos - f.p) < f.size * .8f && Mathf.Abs(G.PlayerPos.y - f.p.y) < 1.5f) G.HurtBullet(4, f.p); foreach (var c in Car.all) if (c && !c.dead && !c.tracked && (c.transform.position - f.p).sqrMagnitude < (c.halfWidth + f.size) * (c.halfWidth + f.size) && Random.value < .5f) c.Damage(3, f.mine);
        }
        for (int i = lit; i < fireLights.Count; i++) if (fireLights[i]) fireLights[i].enabled = false;
        if (fires.Count > 0 && nd < 60 * 60) { if (!crackle) { var g = new GameObject("crackle"); g.transform.SetParent(root, false); crackle = Sfx.Loop(g, Sfx.FireLoop, 0, 60); } crackle.transform.position = near; crackle.volume = Mathf.MoveTowards(crackle.volume, Mathf.Clamp01(.25f + fires.Count * .03f), dt); if (!crackle.isPlaying) crackle.Play(); } else if (crackle && crackle.isPlaying) { crackle.volume -= dt; if (crackle.volume <= .01f) crackle.Stop(); }
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    // ------------------------------------------------------------------ overlays on renderers
    public static void Overlay(Renderer r, Material m) { var a = r.sharedMaterials; foreach (var x in a) if (x == m) return; var b = new Material[a.Length + 1]; a.CopyTo(b, 0); b[a.Length] = m; r.sharedMaterials = b; }
    public static void Strip(Renderer r, Material m) { if (!r) return; var l = new List<Material>(r.sharedMaterials); if (l.Remove(m)) r.sharedMaterials = l.ToArray(); }
    public static void Amount(Material m, float k) => m.SetFloat(AMOUNT, k);
    static MaterialPropertyBlock mpb; public static void Tint(Renderer r, Color c, float k) { if (!r) return; if (mpb == null) mpb = new MaterialPropertyBlock(); if (k <= 0) { r.SetPropertyBlock(null); return; } r.GetPropertyBlock(mpb); mpb.SetColor(BASE, Color.Lerp(Color.white, c, k)); r.SetPropertyBlock(mpb); }

    public static void Tick(float dt)
    {
        if (!ready || !root) return;
        foreach (var l in lines) if (l.t < l.dur) { l.t += dt; float k = 1 - l.t / l.dur; if (k <= 0) { l.r.enabled = false; continue; } Shape(l, k); }
        foreach (var q in pulses) if (q.t < q.dur) { q.t += dt; float f = Mathf.Clamp01(q.t / q.dur), e = 1 - (1 - f) * (1 - f), r = Mathf.Lerp(q.r0, q.r1, e); if (f >= 1) { q.go.SetActive(false); q.ring.gameObject.SetActive(false); continue; } q.go.transform.localScale = Vector3.one * r * 2; q.ring.localScale = Vector3.one * r * 2.1f; var c = q.c * (1 - f); c.a = 1; q.m.SetColor(COLOR, c); q.rm.SetColor(COLOR, c * 1.4f); }
        if (fires.Count > 0 || crackle && crackle.isPlaying) TickFires(dt);
    }
    public static void Clear() { fires.Clear(); foreach (var l in lines) { l.t = l.dur; if (l.r) l.r.enabled = false; } foreach (var q in pulses) { q.t = q.dur; if (q.go) q.go.SetActive(false); if (q.ring) q.ring.gameObject.SetActive(false); } }
}
