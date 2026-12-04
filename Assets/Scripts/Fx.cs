using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// All short-lived effects: blood, sparks, dust, smoke, fire, muzzle flashes, tracers, shell cases, bullet holes, scorch
// marks and flashes of light. Everything is pooled. Textures come from Tools/blender_fx.py.
public static class Fx
{
    static Transform root; static bool ready;
    static ParticleSystem mist, drops, sparks, dust, smoke, fire, flash, shells, chips, glow;
    static readonly List<DecalProjector> decals = new List<DecalProjector>(); static int decalNext; const int DECALS = 220;
    static Material blood, holes, scorch, tracerMat, ichor, plasmaMat; public static bool Green; public static Material PlasmaMat => plasmaMat;
    class Flare { public Light l; public float t, dur, power; }
    static readonly List<Flare> flares = new List<Flare>();
    class Line { public LineRenderer r; public float t; public Vector3 a, b; }
    static readonly List<Line> lines = new List<Line>();
    class Pool { public DecalProjector d; public float t, dur, size; }
    static readonly List<Pool> pools = new List<Pool>();
    static Game G => Game.I;

    static Material Part(Material template, string tex, float boost = 1) { var m = new Material(template); m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Fx/" + tex)); m.SetColor("_BaseColor", new Color(boost, boost, boost, 1)); return m; }
    static ParticleSystem Make(string name, Material mat, int max, float gravity, bool sheet = false, ParticleSystemRenderMode mode = ParticleSystemRenderMode.Billboard, AnimationCurve size = null, float drag = 0, float stretch = 0)
    {
        var go = new GameObject("Fx " + name); go.layer = Game.LFx; go.transform.SetParent(root, false); var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = ps.main; m.loop = false; m.playOnAwake = false; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = max; m.gravityModifier = gravity; m.startSpeed = 0; m.duration = 1;
        var e = ps.emission; e.enabled = false; var sh = ps.shape; sh.enabled = false;
        if (sheet) { var t = ps.textureSheetAnimation; t.enabled = true; t.numTilesX = 4; t.numTilesY = 4; t.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, .999f)); }
        if (size != null) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1, size); }
        if (drag > 0) { var l = ps.limitVelocityOverLifetime; l.enabled = true; l.dampen = drag; l.limit = .4f; }
        var c = ps.colorOverLifetime; c.enabled = true; var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .55f), new GradientAlphaKey(0, 1) }); c.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = mode; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        if (mode == ParticleSystemRenderMode.Stretch) { r.lengthScale = 1.2f; r.velocityScale = stretch; }
        r.maxParticleSize = 4; ps.Play(); return ps;
    }

    public static void Init(Game game)
    {
        if (ready && root) return; ready = true; root = new GameObject("Fx").transform; decals.Clear(); flares.Clear(); lines.Clear(); pools.Clear(); decalNext = 0;
        AnimationCurve Grow(float a, float b) => new AnimationCurve(new Keyframe(0, a, 0, (b - a) * 2.2f), new Keyframe(1, b, 0, 0));
        mist = Make("blood mist", Part(game.tPartLit, "smoke"), 400, .25f, true, ParticleSystemRenderMode.Billboard, Grow(.45f, 1.5f), .12f);
        drops = Make("blood drops", Part(game.tPartLit, "drop"), 900, 1.15f, false, ParticleSystemRenderMode.Stretch, null, 0, .012f);
        sparks = Make("sparks", Part(game.tPartAdd, "spark", 3.2f), 700, .8f, false, ParticleSystemRenderMode.Stretch, Grow(1, .2f), .03f, .03f);
        dust = Make("dust", Part(game.tPartLit, "smoke"), 500, .02f, true, ParticleSystemRenderMode.Billboard, Grow(.4f, 1.6f), .12f);
        smoke = Make("smoke", Part(game.tPartLit, "smoke"), 700, -.06f, true, ParticleSystemRenderMode.Billboard, Grow(.5f, 2f), .06f);
        fire = Make("fire", Part(game.tPartAlpha, "fire", 1.9f), 500, -.08f, true, ParticleSystemRenderMode.Billboard, Grow(.5f, 1.35f), .1f);
        flash = Make("flash", Part(game.tPartAdd, "flash", 2.6f), 120, 0);
        glow = Make("glow", Part(game.tPartAdd, "spark", 1.5f), 700, 0); plasmaMat = Part(game.tPartAdd, "spark", 3.4f); Green = false;
        chips = Make("chips", Part(game.tPartLit, "drop"), 500, 1.3f);
        shells = Make("shells", Part(game.tPartLit, "spark"), 10, 1);
        blood = new Material(game.mDecal); blood.SetTexture("Base_Map", Resources.Load<Texture2D>("Fx/blood")); blood.SetTexture("Normal_Map", Resources.Load<Texture2D>("Fx/blood_n")); blood.SetFloat("Normal_Blend", .85f);
        holes = new Material(game.mDecal); holes.SetTexture("Base_Map", Resources.Load<Texture2D>("Fx/holes")); holes.SetFloat("Normal_Blend", 0);
        scorch = new Material(game.mDecal); scorch.SetTexture("Base_Map", Resources.Load<Texture2D>("Fx/scorch")); scorch.SetFloat("Normal_Blend", 0);
        tracerMat = Part(game.tPartAdd, "spark", 2.4f);
        for (int i = 0; i < 10; i++)
        {
            var l = new GameObject("Fx light").AddComponent<Light>(); l.transform.SetParent(root, false); l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false; flares.Add(new Flare { l = l });
        }
    }

    static Vector3 Rnd(float r) => Random.insideUnitSphere * r;
    static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, float size, float life, Color c, float rot = -999, float spin = 0)
    {
        var e = new ParticleSystem.EmitParams { position = p, velocity = v, startSize = size, startLifetime = life, startColor = c, rotation = rot < -900 ? Random.Range(0, 360f) : rot, angularVelocity = spin, applyShapeToPosition = false };
        ps.Emit(e, 1);
    }

    // ------------------------------------------------------------------ decals
    static DecalProjector Decal(Material m, Vector3 p, Vector3 normal, float size, float depth, Vector2 uvScale, Vector2 uvBias, Transform parent, float spinDeg)
    {
        if (!G || !G.cam || (p - G.cam.transform.position).sqrMagnitude > 160 * 160) return null;
        DecalProjector d;
        if (decals.Count < DECALS) { var go = new GameObject("decal") { layer = Game.LFx }; d = go.AddComponent<DecalProjector>(); d.drawDistance = 110; d.fadeScale = .9f; d.startAngleFade = 180; d.endAngleFade = 180; decals.Add(d); }
        else { d = decals[decalNext % DECALS]; decalNext++; if (!d) { var go = new GameObject("decal") { layer = Game.LFx }; d = go.AddComponent<DecalProjector>(); d.drawDistance = 110; decals[(decalNext - 1) % DECALS] = d; } }
        d.transform.SetParent(parent ? parent : root, true); d.gameObject.SetActive(true);
        d.transform.SetPositionAndRotation(p + normal * (depth * .5f), Quaternion.LookRotation(-normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0, 0, spinDeg));
        var ls = d.transform.parent ? d.transform.parent.lossyScale : Vector3.one; d.transform.localScale = new Vector3(1 / Mathf.Max(.01f, ls.x), 1 / Mathf.Max(.01f, ls.y), 1 / Mathf.Max(.01f, ls.z));
        d.material = m; d.pivot = new Vector3(0, 0, depth * .5f); d.size = new Vector3(size, size, depth); d.uvScale = uvScale; d.uvBias = uvBias; d.fadeFactor = 1; return d;
    }
    // cell of the 4 x 2 blood atlas: 0-1 burst, 2-3 spray, 4 drip, 5 drops, 6-7 pool
    static DecalProjector BloodDecal(int cell, Vector3 p, Vector3 n, float size, Transform parent = null, float spin = -999, float depth = .25f) =>
        Decal(Green ? Ichor() : blood, p, n, size, depth, new Vector2(.25f, .5f), new Vector2((cell % 4) * .25f, (cell / 4) * .5f), parent, spin < -900 ? Random.Range(0, 360f) : spin);

    // ------------------------------------------------------------------ blood
    static readonly Color REDB = new Color(.42f, .015f, .012f, 1), GREENB = new Color(.10f, .62f, .30f, 1); static Color BLOOD => Green ? GREENB : REDB;
    // what the visitors bleed: the same splashes in green
    static Material Ichor()
    {
        if (ichor) return ichor; var src = Resources.Load<Texture2D>("Fx/blood"); var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(src, rt); var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true); t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0); RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
        var px = t.GetPixels32(); for (int i = 0; i < px.Length; i++) { var c = px[i]; float l = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); px[i] = new Color32((byte)Mathf.Min(255, l * .55f), (byte)Mathf.Min(255, 30 + l * 2.6f), (byte)Mathf.Min(255, l * 1.25f), c.a); } t.SetPixels32(px); t.Apply(true, true); ichor = new Material(blood); ichor.SetTexture("Base_Map", t); return ichor;
    }
    public static void Spurt(Vector3 p, Vector3 d, float k)
    {
        for (int i = 0; i < 3; i++) Emit(drops, p, d * Random.Range(1.2f, 3.6f) * (.5f + k) + Rnd(.5f) + Vector3.up * Random.Range(0, .8f), Random.Range(.014f, .04f), Random.Range(.5f, 1.1f), BLOOD); if (Random.value < .35f) Emit(mist, p, d * 1.4f + Rnd(.4f), Random.Range(.10f, .22f), .35f, Green ? new Color(.10f, .55f, .27f, .4f) : new Color(.40f, .02f, .02f, .4f), -999, 40);
        if (Random.value < .22f * k && Physics.Raycast(p + d * Random.Range(.1f, .7f) + Rnd(.2f), Vector3.down, out var g, 3, Game.GroundMask, QueryTriggerInteraction.Ignore)) BloodDecal(Random.value < .5f ? 5 : Random.Range(2, 4), g.point, g.normal, Random.Range(.25f, .6f));
    }
    public static void BodyDecal(Vector3 p, Vector3 n, float size, Transform bone) { BloodDecal(Random.Range(0, 2), p, n, size, bone, -999, .3f); }
    public static void FootPrint(Vector3 p, Vector3 fwd, float k) { if (Physics.Raycast(p + Vector3.up * .4f, Vector3.down, out var h, 1.2f, Game.GroundMask, QueryTriggerInteraction.Ignore)) { var d = BloodDecal(4, h.point, h.normal, .20f, null, -Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, .2f); if (d) { d.size = new Vector3(.11f, .27f, .2f); d.fadeFactor = .25f + .75f * k; } } }
    public static void Blood(Vector3 p, Vector3 dir, float amount, Transform bone)
    {
        if (!Gore.Blood) return; if (Gore.Full) amount *= 1.35f;
        int n = Mathf.RoundToInt(7 * amount);
        for (int i = 0; i < n; i++) Emit(mist, p + Rnd(.05f), dir * Random.Range(.6f, 2.6f) + Rnd(.8f), Random.Range(.16f, .40f), Random.Range(.28f, .6f), Green ? new Color(.10f, .55f, .27f, .5f) : new Color(.40f, .02f, .02f, .5f), -999, Random.Range(-60, 60));
        n = Mathf.RoundToInt(13 * amount);
        for (int i = 0; i < n; i++) Emit(drops, p + Rnd(.04f), dir * Random.Range(1f, 5f) + Rnd(1.6f) + Vector3.up * Random.Range(.2f, 1.6f), Random.Range(.012f, .045f), Random.Range(.5f, 1.1f), BLOOD);
        for (int i = 0; i < 4 * amount; i++) Emit(drops, p, -dir * Random.Range(.5f, 2f) + Rnd(1f), Random.Range(.01f, .03f), .6f, BLOOD);
        // wound on the body
        if (bone) BloodDecal(Random.Range(0, 2), p - dir * .02f, -dir, Random.Range(.16f, .26f) * Mathf.Sqrt(amount), bone, -999, .34f);
        // spray on whatever is behind
        if (Physics.Raycast(p, dir + Rnd(.12f), out var h, 3.2f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore))
            BloodDecal(h.normal.y > .6f ? Random.Range(0, 2) : Random.value < .55f ? Random.Range(0, 2) : 4, h.point, h.normal, Random.Range(.45f, .95f) * amount, h.collider.attachedRigidbody ? h.collider.transform : null, Mathf.Abs(h.normal.y) < .6f ? Random.Range(-12, 12) : -999);
        // and on the ground
        for (int i = 0; i < 2; i++)
            if (Physics.Raycast(p + dir * Random.Range(.2f, 1.3f) + Rnd(.3f), Vector3.down, out var g, 3, Game.GroundMask, QueryTriggerInteraction.Ignore))
                BloodDecal(i == 0 ? Random.Range(2, 4) : 5, g.point, g.normal, Random.Range(.5f, 1.1f) * amount, null, i == 0 ? -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg : -999);
    }
    public static void BloodPool(Vector3 p, float size)
    {
        if (!Gore.Blood) return; if (Gore.Full) { size *= 1.3f; Gore.Wet(p, size * .45f); }
        if (!Physics.Raycast(p + Vector3.up * .4f, Vector3.down, out var h, 2.5f, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .7f) return;
        var d = BloodDecal(Random.Range(6, 8), h.point, h.normal, .05f); if (d) pools.Add(new Pool { d = d, dur = Random.Range(7f, 13f), size = size });
    }

    // ------------------------------------------------------------------ bullets
    public static void Impact(RaycastHit h, Vector3 dir)
    {
        bool metal = h.collider.gameObject.layer == Game.LCar; var n = h.normal; var refl = Vector3.Reflect(dir, n);
        if (metal)
        {
            for (int i = 0; i < 9; i++) Emit(sparks, h.point, refl * Random.Range(2f, 8f) + n * Random.Range(1f, 4f) + Rnd(2.5f), Random.Range(.02f, .045f), Random.Range(.12f, .35f), new Color(1, .68f, .31f, 1));
            Emit(flash, h.point + n * .03f, Vector3.zero, .22f, .05f, new Color(1, .85f, .5f, .8f));
            Decal(holes, h.point, n, .11f, .12f, Vector2.one * .5f, new Vector2(Random.Range(0, 2) * .5f, Random.Range(0, 2) * .5f), h.collider.transform, Random.Range(0, 360f));
        }
        else
        {
            var c = n.y > .7f ? new Color(.62f, .55f, .45f, .55f) : new Color(.68f, .64f, .58f, .55f);
            for (int i = 0; i < 4; i++) Emit(dust, h.point + n * .04f, n * Random.Range(.5f, 2f) + Rnd(.5f), Random.Range(.14f, .34f), Random.Range(.5f, 1.1f), c, -999, Random.Range(-50, 50));
            for (int i = 0; i < 7; i++) Emit(chips, h.point, n * Random.Range(1f, 4f) + refl * Random.Range(0, 2f) + Rnd(1.2f), Random.Range(.012f, .04f), Random.Range(.5f, 1f), new Color(c.r, c.g, c.b, 1));
            if (Random.value < .3f) Emit(sparks, h.point, refl * Random.Range(3f, 9f), .03f, .2f, new Color(1, .71f, .36f, 1));
            Decal(holes, h.point, n, Random.Range(.14f, .2f), .16f, Vector2.one * .5f, new Vector2(Random.Range(0, 2) * .5f, Random.Range(0, 2) * .5f), null, Random.Range(0, 360f));
        }
    }
    // ------------------------------------------------------------------ tyre marks: ten ring-buffer meshes of 1500 quads each, so a
    // night of driving is still on the road the next day (the oldest go only after 15 000 newer ones). Only the mesh being written is rebuilt.
    const int SK = 1500, NCH = 10; static readonly Vector3[][] skV = new Vector3[NCH][]; static readonly Color32[][] skC = new Color32[NCH][]; static readonly bool[] skDirt = new bool[NCH]; static readonly Mesh[] skMesh = new Mesh[NCH];
    static readonly Dictionary<int, (Vector3 l, Vector3 r, float a)> skLast = new Dictionary<int, (Vector3, Vector3, float)>();
    static int skNext; static bool skDirty; static float skT; static Material skMat; public static int SkidQuads => skNext;
    public static void Skid(int key, Vector3 p, Vector3 right, float w, float a) => Skid(key, p, right, w, a, new Color32(9, 9, 10, 150));
    public static void Skid(int key, Vector3 p, Vector3 right, float w, float a, Color32 col)
    {
        Vector3 l = p - right * w * .5f, r = p + right * w * .5f;
        if (skLast.TryGetValue(key, out var q))
        {
            float d = (q.l - l).sqrMagnitude; if (d < .05f) return;
            if (d < 9)
            {
                int ch = (skNext / SK) % NCH, i = (skNext % SK) * 4; skNext++; if (skV[ch] == null) { skV[ch] = new Vector3[SK * 4]; skC[ch] = new Color32[SK * 4]; }
                var V = skV[ch]; var C = skC[ch]; V[i] = q.l; V[i + 1] = l; V[i + 2] = r; V[i + 3] = q.r; var c0 = col; c0.a = (byte)(col.a * q.a); var c1 = col; c1.a = (byte)(col.a * a); C[i] = C[i + 3] = c0; C[i + 1] = C[i + 2] = c1; skDirt[ch] = skDirty = true;
            }
        }
        skLast[key] = (l, r, a);
    }
    public static void SkidEnd(int key) { if (skLast.Count > 0) skLast.Remove(key); }
    static void TickSkids(float dt)
    {
        skT -= dt; if (!skDirty || skT > 0) return; skT = .06f; skDirty = false;
        for (int ch = 0; ch < NCH; ch++)
        {
            if (!skDirt[ch] || skV[ch] == null) continue; skDirt[ch] = false;
            if (!skMesh[ch])
            {
                if (!skMat) { skMat = new Material(G.tPartAlpha); skMat.DisableKeyword("_SOFTPARTICLES_ON"); }
                var m = new Mesh { name = "tyre marks " + ch, indexFormat = IndexFormat.UInt32 }; m.MarkDynamic(); var t = new int[SK * 6]; for (int i = 0; i < SK; i++) { int v = i * 4, k = i * 6; t[k] = v; t[k + 1] = v + 1; t[k + 2] = v + 2; t[k + 3] = v; t[k + 4] = v + 2; t[k + 5] = v + 3; }
                m.vertices = skV[ch]; m.colors32 = skC[ch]; m.triangles = t; skMesh[ch] = m; var go = new GameObject("Tyre marks " + ch) { layer = Game.LFx }; Object.DontDestroyOnLoad(go); go.AddComponent<MeshFilter>().sharedMesh = m; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = skMat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            }
            var mesh = skMesh[ch]; mesh.vertices = skV[ch]; mesh.colors32 = skC[ch]; mesh.RecalculateBounds(); var b = mesh.bounds; b.Expand(1); mesh.bounds = b;
        }
    }
    public static void Scrape(Vector3 p, Vector3 n, float imp)
    {
        int k = Mathf.Clamp((int)(imp * .9f), 4, 26); for (int i = 0; i < k; i++) Emit(sparks, p + Rnd(.15f), n * Random.Range(.5f, 3f) + Rnd(imp * .25f) + Vector3.up * Random.Range(0, 2f), Random.Range(.02f, .05f), Random.Range(.2f, .6f), new Color(1, .65f, .3f, 1));
        if (imp > 9) for (int i = 0; i < Mathf.Min(14, (int)imp - 4); i++) Emit(chips, p + Rnd(.2f), n * Random.Range(1, 4f) + Rnd(2.5f) + Vector3.up * 1.5f, Random.Range(.015f, .06f), Random.Range(.8f, 1.6f), Random.value < .5f ? new Color(.06f, .06f, .065f, 1) : new Color(.55f, .6f, .62f, .9f));
        if (imp > 7) for (int i = 0; i < 3; i++) Emit(dust, p, n * .6f + Rnd(.6f), .5f, 1.1f, new Color(.55f, .53f, .5f, .28f));
    }
    public static void Glass(Bounds b, Vector3 dir, Vector3 vel)
    {
        Feet.GlassAt(b.center, Mathf.Clamp(b.extents.magnitude * .9f + .5f, .6f, 2.2f));
        int n = Mathf.Clamp((int)(b.size.magnitude * 34), 16, 70);
        for (int i = 0; i < n; i++) { var p = b.center + Vector3.Scale(Random.insideUnitSphere, b.extents); Emit(chips, p, vel * .8f + dir * Random.Range(.2f, 2.4f) + Rnd(1.6f) + Vector3.up * Random.Range(0, 1.2f), Random.Range(.012f, .05f), Random.Range(.8f, 1.7f), new Color(.62f, .74f, .74f, .85f)); }
        for (int i = 0; i < 8; i++) Emit(flash, b.center + Vector3.Scale(Random.insideUnitSphere, b.extents), vel * .8f + Rnd(1), Random.Range(.03f, .08f), .25f, new Color(.8f, .9f, 1, .7f));
    }
    public static void Water(Vector3 p, Vector3 v, float size) { Emit(dust, p, v + Rnd(.6f), size, Random.Range(.5f, .9f), new Color(.85f, .92f, .96f, .5f), -999, Random.Range(-60, 60)); Emit(drops, p, v + Rnd(1.2f), Random.Range(.02f, .05f), Random.Range(.7f, 1.3f), new Color(.8f, .9f, .95f, .8f)); }
    public static void Splash(Vector3 p, float k)
    {
        for (int i = 0; i < 26 * k; i++) { float a = Random.value * 6.283f; Emit(drops, p + Vector3.up * .1f, new Vector3(Mathf.Cos(a) * Random.Range(.4f, 2.4f), Random.Range(1.2f, 4.6f), Mathf.Sin(a) * Random.Range(.4f, 2.4f)) * Mathf.Sqrt(k), Random.Range(.02f, .06f), Random.Range(.6f, 1.1f), new Color(.75f, .85f, .9f, .8f)); }
        for (int i = 0; i < 8 * k; i++) Emit(dust, p + Rnd(.5f * k) + Vector3.up * .1f, Rnd(.8f) + Vector3.up * Random.Range(.4f, 1.6f), Random.Range(.4f, .9f) * k, Random.Range(.5f, 1f), new Color(.85f, .9f, .92f, .35f));
    }
    public static void Wake(Vector3 p, Vector3 v) { for (int i = 0; i < 2; i++) Emit(dust, p + Rnd(.3f) + Vector3.up * .05f, -v * .15f + Rnd(.15f), Random.Range(.3f, .6f), Random.Range(.7f, 1.1f), new Color(.82f, .88f, .9f, .25f)); if (Random.value < .5f) Emit(drops, p + Vector3.up * .15f + Rnd(.25f), v * .3f + Vector3.up * 1.1f + Rnd(.5f), .03f, .5f, new Color(.8f, .88f, .92f, .7f)); }
    public static void Dust(Vector3 p, Vector3 v, float size, float alpha) => Emit(dust, p, v + Rnd(.5f), size, Random.Range(.8f, 1.5f), new Color(.66f, .58f, .47f, alpha), -999, Random.Range(-40, 40));
    public static void TyreSmoke(Vector3 p, Vector3 v, float k) => Emit(dust, p, v * .12f + Rnd(.4f) + Vector3.up * .35f, Random.Range(.5f, .9f), Random.Range(.7f, 1.3f), new Color(.78f, .78f, .78f, .30f * k), -999, Random.Range(-40, 40));
    public static void Muzzle(Vector3 p, Vector3 f, float k)
    {
        Emit(flash, p + f * .05f * k, f * .5f, Random.Range(.28f, .42f) * k, .045f, new Color(1, .8f, .53f, 1)); Emit(glow, p + f * .12f * k, Vector3.zero, .34f * k, .05f, new Color(1, .67f, .33f, 1));
        for (int i = 0; i < 2; i++) Emit(dust, p + f * .1f, f * Random.Range(1f, 3f) * k + Rnd(.2f), .10f * k, Random.Range(.3f, .7f), new Color(.7f, .7f, .7f, .22f), -999, 40);
        for (int i = 0; i < 3; i++) Emit(sparks, p, f * Random.Range(4f, 12f) + Rnd(1.5f), .018f, .08f, new Color(1, .75f, .38f, 1));
        Light(p + f * .15f, new Color(1f, .78f, .45f), 5f * k, 9f * k, .06f);
    }
    // ------------------------------------------------------------------ plasma, teleports, cold gas
    public static void Glow(Vector3 p, Vector3 v, float size, float life, Color c) => Emit(glow, p, v, size, life * Random.Range(.7f, 1.2f), c);
    public static void PlasmaMuzzle(Vector3 p, Vector3 f, float k) { Emit(flash, p, f * .5f, .34f * k, .06f, new Color(.4f, 1, .65f, 1)); Emit(glow, p, Vector3.zero, .6f * k, .09f, new Color(.3f, 1, .6f, 1)); Light(p, new Color(.3f, 1, .6f), 2.5f * k, 8 * k, .08f); }
    public static void PlasmaHit(Vector3 p, Vector3 n, float k, bool mark = true)
    {
        Emit(flash, p + n * .05f, Vector3.zero, .8f * k, .09f, new Color(.5f, 1, .7f, 1)); Emit(glow, p, Vector3.zero, 1.5f * k, .16f, new Color(.3f, 1, .55f, .9f)); int m = Mathf.Min(40, Mathf.RoundToInt(9 * k)); for (int i = 0; i < m; i++) Emit(sparks, p, n * Random.Range(1f, 6f) * Mathf.Sqrt(k) + Rnd(4 * Mathf.Sqrt(k)), Random.Range(.02f, .06f) * Mathf.Sqrt(k), Random.Range(.2f, .6f), new Color(.35f, 1, .6f, 1));
        for (int i = 0; i < 3; i++) Emit(smoke, p + Rnd(.2f * k), n * .8f + Rnd(.4f), .35f * k, Random.Range(.5f, 1.1f), new Color(.2f, .3f, .24f, .35f), -999, 30); Light(p + n * .4f, new Color(.3f, 1, .6f), 4 * k, 6 * k, .18f); if (mark) Decal(scorch, p, n, .26f * k, .3f, Vector2.one, Vector2.zero, null, Random.Range(0, 360f));
    }
    public static void Blink(Vector3 feet)
    {
        for (int i = 0; i < 34; i++) { var q = feet + new Vector3(Random.Range(-.45f, .45f), Random.Range(0, 2.1f), Random.Range(-.45f, .45f)); Emit(glow, q, Vector3.up * Random.Range(-1f, 4f) + Rnd(2), Random.Range(.08f, .3f), Random.Range(.2f, .6f), new Color(.35f, 1, .62f, 1)); } Emit(flash, feet + Vector3.up, Vector3.zero, 2.4f, .1f, new Color(.5f, 1, .75f, 1)); Light(feet + Vector3.up, new Color(.3f, 1, .6f), 8, 10, .35f); Sfx.At(Sfx.Blink, feet + Vector3.up, .8f, Random.Range(.95f, 1.15f), 110);
    }
    public static void Mark(Vector3 p, Vector3 n, float size) { Decal(scorch, p, n, size, .35f, Vector2.one, Vector2.zero, null, Random.Range(0, 360f)); }
    public static void Gas(Vector3 p, Vector3 v, float size, float life, float a) => Emit(dust, p, v + Rnd(v.magnitude * .035f), size, life * Random.Range(.8f, 1.2f), new Color(.93f, .96f, 1f, a), -999, Random.Range(-90, 90));
    public static void Shell(Vector3 p, Vector3 v) { for (int i = 0; i < 1; i++) Emit(chips, p, v + Rnd(.4f), .028f, 1.3f, new Color(.85f, .62f, .22f, 1)); }
    public static void Tracer(Vector3 a, Vector3 b)
    {
        Line ln = null; foreach (var x in lines) if (x.t <= 0) { ln = x; break; }
        if (ln == null)
        {
            if (lines.Count > 40) return; var r = new GameObject("tracer") { layer = Game.LFx }.AddComponent<LineRenderer>(); r.transform.SetParent(root, false); r.material = tracerMat; r.positionCount = 2; r.widthMultiplier = .035f; r.shadowCastingMode = ShadowCastingMode.Off;
            r.startColor = new Color(1, .75f, .3f, 0); r.endColor = new Color(1, .78f, .44f, 1); ln = new Line { r = r }; lines.Add(ln);
        }
        ln.a = a; ln.b = b; ln.t = .0001f; ln.r.enabled = true;
    }

    // ------------------------------------------------------------------ fire and explosions
    public static void Light(Vector3 p, Color c, float power, float range, float dur)
    {
        Flare best = flares[0]; foreach (var f in flares) if (f.t <= 0) { best = f; break; }
        best.l.transform.position = p; best.l.color = c; best.l.range = range; best.power = power; best.dur = best.t = dur; best.l.enabled = true; best.l.intensity = power;
    }
    public static void Smoke(Vector3 p, Vector3 v, float size, float dark, float life = 2.2f) => Emit(smoke, p, v + Rnd(.25f), size, life * Random.Range(.8f, 1.2f), new Color(dark, dark, dark, .55f), -999, Random.Range(-25, 25));
    public static void Fire(Vector3 p, Vector3 v, float size) => Emit(fire, p, v + Rnd(.3f), size, Random.Range(.5f, .9f), new Color(1, .9f, .8f, .95f), -999, Random.Range(-30, 30));
    public static void Explosion(Vector3 p, float r)
    {
        Emit(flash, p, Vector3.zero, r * 1.6f, .09f, new Color(1, .85f, .6f, 1)); Emit(glow, p, Vector3.zero, r * 2.6f, .16f, new Color(1, .63f, .31f, .8f));
        for (int i = 0; i < 16; i++) { var d = Random.onUnitSphere; d.y = Mathf.Abs(d.y) * .9f + .1f; Emit(fire, p + d * r * .15f, d * Random.Range(1f, 5f) * r * .35f, Random.Range(.5f, .9f) * r, Random.Range(.45f, 1.0f), new Color(1, .9f, .78f, 1), -999, Random.Range(-60, 60)); }
        for (int i = 0; i < 13; i++) { var d = Random.onUnitSphere; d.y = Mathf.Abs(d.y) * 1.2f + .15f; Emit(smoke, p + d * r * .25f, d * Random.Range(.8f, 3f) * r * .22f + Vector3.up * 2.2f, Random.Range(.5f, .95f) * r, Random.Range(1.8f, 4.2f), new Color(.23f, .215f, .20f, .55f), -999, Random.Range(-20, 20)); }
        for (int i = 0; i < 34; i++) { var d = Random.onUnitSphere; d.y = Mathf.Abs(d.y); Emit(sparks, p, d * Random.Range(6f, 22f), Random.Range(.03f, .09f), Random.Range(.4f, 1.1f), new Color(1, .6f, .25f, 1)); }
        for (int i = 0; i < 26; i++) { var d = Random.onUnitSphere; d.y = Mathf.Abs(d.y); Emit(chips, p, d * Random.Range(4f, 15f), Random.Range(.04f, .16f), Random.Range(.8f, 1.8f), new Color(.09f, .085f, .08f, 1)); }
        for (int i = 0; i < 12; i++) { float a = i / 12f * 6.283f; Emit(dust, p + Vector3.up * .2f, new Vector3(Mathf.Cos(a), .05f, Mathf.Sin(a)) * r * 1.6f, r * .5f, 1.4f, new Color(.55f, .5f, .43f, .5f), -999, 20); }
        Light(p + Vector3.up * .6f, new Color(1f, .62f, .28f), 60 * r, r * 6, .45f);
        if (Physics.Raycast(p + Vector3.up * .5f, Vector3.down, out var h, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) Decal(scorch, h.point, h.normal, r * 1.5f, .5f, Vector2.one, Vector2.zero, null, Random.Range(0, 360f));
        if (G && G.rig) G.rig.shake = Mathf.Max(G.rig.shake, Mathf.Clamp(1.6f - Vector3.Distance(p, G.cam.transform.position) / (r * 9), 0, 1.2f));
        Sfx.At(Sfx.Boom, p, 1, Random.Range(.85f, 1.1f), 700);
    }

    public static void Tick(float dt)
    {
        TickSkids(dt);
        foreach (var f in flares) if (f.t > 0) { f.t -= dt; float k = Mathf.Clamp01(f.t / f.dur); f.l.intensity = f.power * k * k; if (f.t <= 0) f.l.enabled = false; }
        foreach (var l in lines)
            if (l.t > 0)
            {
                l.t += dt; float len = Vector3.Distance(l.a, l.b), head = l.t * 420f; if (head - 9 > len) { l.t = 0; l.r.enabled = false; continue; }
                var d = (l.b - l.a) / Mathf.Max(.01f, len); l.r.SetPosition(0, l.a + d * Mathf.Clamp(head - 9, 0, len)); l.r.SetPosition(1, l.a + d * Mathf.Min(head, len));
            }
        for (int i = pools.Count - 1; i >= 0; i--)
        {
            var p = pools[i]; p.t += dt; float k = 1 - Mathf.Pow(1 - Mathf.Clamp01(p.t / p.dur), 2); if (!p.d) { pools.RemoveAt(i); continue; }
            float s = Mathf.Lerp(.08f, p.size, k); p.d.size = new Vector3(s, s, .25f); if (p.t >= p.dur) pools.RemoveAt(i);
        }
    }
}
