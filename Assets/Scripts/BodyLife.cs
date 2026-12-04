using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Bodies that work: running, fighting, swimming and working out make a person sweat (glossy skin, beads, damp patches on the shirt,
// drying off over minutes; a shower or a swim resets it); thighs, calves and upper arms swell with every stride and every blow.
// And nobody is a clone: everyone in the crowd gets their own turn of their clothes' colours, skin tone and head size, some wear
// mirrored sunglasses, and two people side by side never come out alike.
public static class BodyLife
{
    class Life
    {
        public HumanBody b; public float sweat, exert, wet, punch, shown = -1, check; public Vector4 vary; public MaterialPropertyBlock mpb; public bool pooled, flexing, cut;
        public Transform uaL, uaR, faL, faR, thL, thR, shL, shR, ftL, ftR; public GameObject shades;
    }
    static readonly Dictionary<HumanBody, Life> lives = new Dictionary<HumanBody, Life>(); static readonly List<HumanBody> gone = new List<HumanBody>();
    static readonly int SweatId = Shader.PropertyToID("_Sweat"), VaryId = Shader.PropertyToID("_Vary"); static Game G => Game.I;
    public static int Varied, Rerolled, Shades, Reps; public static bool WorkingOut => workT > 0; static float workT, repT, cleanT; static int reps0;

    static Life Get(HumanBody b) { if (!b || b.alien) return null; if (!lives.TryGetValue(b, out var l)) l = New(b); return l; }
    public static void Exert(HumanBody b, float k) { var l = Get(b); if (l != null) l.exert = Mathf.Min(1.3f, l.exert + k); if (l != null) l.punch = 1; }
    public static void Startle(HumanBody b) { if (b) b.Startle(.7f); }
    public static void Soak(HumanBody b) { var l = Get(b); if (l != null) { l.wet = 1; l.sweat = 0; } }
    public static void Dry(HumanBody b) { var l = Get(b); if (l != null) { l.wet = l.sweat = l.exert = 0; } }
    public static float SweatOf(HumanBody b) { var l = Get(b); return l == null ? 0 : Mathf.Max(l.sweat, l.wet * .9f); }
    public static Vector4 VaryOf(HumanBody b) { var l = Get(b); return l == null ? Vector4.zero : l.vary; }
    public static bool HasShades(HumanBody b) { var l = Get(b); return l != null && l.shades; }
    public static void Init() { lives.Clear(); Varied = Rerolled = Shades = Reps = 0; workT = 0; }

    static Life New(HumanBody b)
    {
        var l = new Life { b = b, mpb = new MaterialPropertyBlock() }; lives[b] = l; Transform F(string n) => HumanBody.Find(b.transform, n);
        l.uaL = F("upperarm.L"); l.uaR = F("upperarm.R"); l.faL = F("forearm.L"); l.faR = F("forearm.R"); l.thL = F("thigh.L"); l.thR = F("thigh.R"); l.shL = F("shin.L"); l.shR = F("shin.R"); l.ftL = F("foot.L"); l.ftR = F("foot.R");
        var r0 = b.BodyRenderers[0] ? b.BodyRenderers[0] : b.BodyRenderers[1]; l.pooled = r0 && PeopleLook.PooledSet.Contains(r0.sharedMaterial) && (!G || !G.player || b != G.player.body);
        if (l.pooled)
        {
            // their own colours; and not the same as anybody close by wearing the same clothes
            for (int tries = 0; tries < 8; tries++)
            {
                l.vary = new Vector4(Random.Range(-Mathf.PI, Mathf.PI) * (Random.value < .15f ? 0 : 1), Random.Range(-Mathf.PI, Mathf.PI) * (Random.value < .35f ? .15f : 1), Random.Range(-.22f, .18f), Random.Range(-.09f, .09f));
                if (!Twin(l)) break; Rerolled++;
            }
            Varied++; var head = F("head"); if (head && head.localScale.x > .5f) head.localScale = Vector3.one * Random.Range(.965f, 1.045f);
            if (Random.value < .16f) Glasses(l);
        }
        l.shown = -1; return l;
    }
    // somebody within 60 m in the same clothes whose colours came out nearly the same
    static bool Twin(Life l)
    {
        var r = l.b.BodyRenderers[0]; var m = r ? r.sharedMaterial : null; var p = l.b.transform.position;
        foreach (var o in lives.Values) { if (o == l || !o.b || !o.pooled) continue; var r2 = o.b.BodyRenderers[0]; if (!r2 || r2.sharedMaterial != m || (o.b.transform.position - p).sqrMagnitude > 60 * 60) continue; if (Ang(o.vary.x, l.vary.x) < .55f && Ang(o.vary.y, l.vary.y) < .55f && Mathf.Abs(o.vary.z - l.vary.z) < .1f) return true; }
        return false;
    }
    static float Ang(float a, float b) => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, b * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
    public static int Twins() { int n = 0; foreach (var l in lives.Values) if (l.b && l.pooled && Twin(l)) n++; return n; }

    // ------------------------------------------------------------------ mirrored sunglasses, sized and placed from the model's own (hidden) glasses
    static Material frameM, lensM; static Mesh shadesMesh, lensMesh;
    static void Glasses(Life l)
    {
        var acc = System.Array.Find(l.b.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == "Acc_Glasses"); var head = HumanBody.Find(l.b.transform, "head"); if (!acc || !head || !acc.sharedMesh) return;
        var baked = new Mesh(); acc.BakeMesh(baked, true); var v = baked.vertices; Object.Destroy(baked); if (v.Length < 8) return; var m = acc.transform.localToWorldMatrix;
        Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f; var bt = l.b.transform; foreach (var q in v) { var w = bt.InverseTransformPoint(m.MultiplyPoint3x4(q)); mn = Vector3.Min(mn, w); mx = Vector3.Max(mx, w); }
        var size = mx - mn; if (size.x < .08f || size.x > .25f) return; var front = new Vector3((mn.x + mx.x) * .5f, (mn.y + mx.y) * .5f + size.y * .08f, mx.z);
        if (!frameM) { frameM = Mats.Lit(new Color(.02f, .02f, .022f), .8f, .3f); lensM = Mats.Lit(new Color(.16f, .13f, .09f), .97f, 1f); }
        if (!shadesMesh) MakeShades();
        var go = new GameObject("shades"); go.transform.SetParent(bt, false); go.transform.localPosition = front; go.transform.localRotation = Quaternion.identity; float s = Mathf.Clamp(size.x / .145f, .85f, 1.2f); go.transform.localScale = Vector3.one * s;
        var f = new GameObject("frame"); f.transform.SetParent(go.transform, false); f.AddComponent<MeshFilter>().sharedMesh = shadesMesh; var fr = f.AddComponent<MeshRenderer>(); fr.sharedMaterial = frameM; fr.shadowCastingMode = ShadowCastingMode.Off;
        var lz = new GameObject("lenses"); lz.transform.SetParent(go.transform, false); lz.AddComponent<MeshFilter>().sharedMesh = lensMesh; var lr = lz.AddComponent<MeshRenderer>(); lr.sharedMaterial = lensM; lr.shadowCastingMode = ShadowCastingMode.Off;
        go.transform.SetParent(head, true); Game.SetLayer(go, Game.LPed); l.shades = go; Shades++;
    }
    static void MakeShades()
    {
        // two wrap-around lenses, a bridge, the rims and the arms back over the ears (metres, +z forward, origin between the eyes)
        var L = new MB(); var F = new MB(); const int S = 14;
        for (int side = -1; side <= 1; side += 2)
        {
            var c = new Vector3(side * .036f, 0, 0); var pts = new Vector3[S];
            for (int i = 0; i < S; i++) { float a = i * Mathf.PI * 2 / S; float x = Mathf.Cos(a) * .029f, y = Mathf.Sin(a) * (a > Mathf.PI ? .021f : .019f); float z = -Mathf.Abs(side * .036f + x) * .22f; pts[i] = c + new Vector3(x, y, z); }
            var mid = c + new Vector3(0, -.001f, .002f); for (int i = 0; i < S; i++) { var a = pts[i]; var b = pts[(i + 1) % S]; L.Tri(mid, b, a); L.Tri(mid, a, b); }
            for (int i = 0; i < S; i++) { var a = pts[i]; var b = pts[(i + 1) % S]; var d = (b - a); F.BoxR((a + b) * .5f + Vector3.forward * .001f, new Vector3(.004f, .004f, d.magnitude + .002f), Quaternion.LookRotation(d.normalized, Vector3.forward)); }
            F.BoxR(new Vector3(side * .068f, .008f, -.05f), new Vector3(.004f, .006f, .1f), Quaternion.Euler(0, side * -6, 0));
        }
        F.BoxR(new Vector3(0, .008f, .001f), new Vector3(.016f, .004f, .004f), Quaternion.identity);
        shadesMesh = F.ToMesh("shades frame", true); lensMesh = L.ToMesh("shades lenses", true);
    }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (!G || !G.cam || dt <= 0) return; var cam = G.cam.transform.position; var pl = G.player;
        if ((cleanT -= dt) <= 0) { cleanT = 2; gone.Clear(); foreach (var k in lives.Keys) if (!k) gone.Add(k); foreach (var k in gone) lives.Remove(k); }
        foreach (var b in HumanBody.all) if (b && !b.alien && !lives.ContainsKey(b)) New(b);
        Workout(pl, dt);
        foreach (var l in lives.Values)
        {
            var b = l.b; if (!b) continue; bool me = pl && b == pl.body; float d2 = (b.transform.position - cam).sqrMagnitude; if (!me && d2 > 70 * 70) continue;
            float sp = me ? (pl.InCar ? 0 : pl.Speed) : b.GaitSpeed;
            // effort: running, sprinting, swimming, blows; it fades, the sweat it brought out more slowly
            float work = sp > 4.6f ? (sp - 4.2f) * .016f : 0; if (me && pl.Swimming) { l.wet = 1; work += .01f; } if (me && workT > 0) work += .022f;
            l.exert = Mathf.Clamp(l.exert + (work - .0045f) * dt, 0, 1.3f); float want = Mathf.Clamp01(l.exert * 1.15f);
            l.sweat = Mathf.MoveTowards(l.sweat, want, (want > l.sweat ? .045f : .0035f) * dt); l.wet = Mathf.Max(0, l.wet - dt * .0065f);
            float shine = Mathf.Max(l.sweat, l.wet * .9f);
            if (Mathf.Abs(shine - l.shown) > .015f || l.shown < 0) { l.shown = shine; Apply(l, shine); }
            l.punch = Mathf.Max(0, l.punch - dt * 2.2f);
            Flex(l, sp, me, d2 < 22 * 22);
        }
    }
    static void Apply(Life l, float sweat)
    {
        foreach (var r in l.b.BodyRenderers)
        {
            if (!r) continue; if (sweat < .005f && !l.pooled) { r.SetPropertyBlock(null); continue; }
            r.GetPropertyBlock(l.mpb); l.mpb.SetFloat(SweatId, sweat); l.mpb.SetVector(VaryId, l.vary); r.SetPropertyBlock(l.mpb);
        }
    }
    // muscles: thighs and calves swell as each leg pushes off, upper arms with the opposite leg and with every punch
    static void Flex(Life l, float sp, bool me, bool near)
    {
        var b = l.b; bool can = near && !l.cut && b.mover != null && b.anim && b.anim.enabled && !b.InCar;
        if (can) foreach (var t in new[] { l.faL, l.faR, l.shL, l.shR, l.ftL, l.ftR, l.uaL, l.uaR, l.thL, l.thR }) if (t && t.localScale.x < .5f) { l.cut = true; can = false; break; }
        if (!can) { if (l.flexing) { l.flexing = false; if (!l.cut) foreach (var t in new[] { l.uaL, l.uaR, l.faL, l.faR, l.thL, l.thR, l.shL, l.shR, l.ftL, l.ftR }) if (t) t.localScale = Vector3.one; } return; }
        l.flexing = true; float run = Mathf.Clamp01((sp - 2.2f) / 4.5f), effort = .6f + .4f * Mathf.Clamp01(l.exert * 2), ph = b.mover.Phase * Mathf.PI * 2, a = .028f * run * effort;
        float tl = 1 + a * Mathf.Max(0, Mathf.Sin(ph)), tr = 1 + a * Mathf.Max(0, Mathf.Sin(ph + Mathf.PI)), cl = 1 + a * .9f * Mathf.Max(0, Mathf.Sin(ph - 1.2f)), cr = 1 + a * .9f * Mathf.Max(0, Mathf.Sin(ph + Mathf.PI - 1.2f));
        float pk = l.punch * .045f, al = 1 + a * .6f * Mathf.Max(0, Mathf.Sin(ph + Mathf.PI)) + pk * .6f, ar = 1 + a * .6f * Mathf.Max(0, Mathf.Sin(ph)) + pk;
        void Chain(Transform up, Transform mid, Transform end, float ku, float km) { if (up) up.localScale = Vector3.one * ku; if (mid) mid.localScale = Vector3.one * (km / ku); if (end) end.localScale = Vector3.one / km; }
        Chain(l.thL, l.shL, l.ftL, tl, cl); Chain(l.thR, l.shR, l.ftR, tr, cr);
        if (l.uaL) l.uaL.localScale = Vector3.one * al; if (l.faL) l.faL.localScale = Vector3.one / al; if (l.uaR) l.uaR.localScale = Vector3.one * ar; if (l.faR) l.faR.localScale = Vector3.one / ar;
    }

    // ------------------------------------------------------------------ a workout anywhere: K for squats until you stop or move
    static void Workout(Player pl, float dt)
    {
        var kb = Keyboard.current; if (!pl || !G.started || G.menu || G.paused || G.busy) { workT = 0; return; }
        bool can = !pl.InCar && !pl.IsDown && !pl.Swimming && pl.Grounded;
        if (kb != null && kb[Key.K].wasPressedThisFrame && can && !G.hud.Talking) { if (workT > 0) Stop(pl); else { workT = 1; repT = 0; reps0 = Reps; G.hud.Toast("WORKOUT  -  squats. K or any move to stop", new Color(.6f, 1, .7f)); } }
        if (workT <= 0) return; if (!can || pl.Speed > .6f) { Stop(pl); return; }
        repT += dt; bool down = (repT % 1.3f) < .65f; if (pl.crouching != down) { pl.crouching = down; if (!down) { Reps++; Exert(pl.body, .03f); if ((Reps - reps0) % 10 == 0) G.hud.Toast($"{Reps - reps0} squats", new Color(.6f, 1, .7f)); } }
    }
    public static void StartWorkout() { workT = 1; repT = 0; reps0 = Reps; }
    static void Stop(Player pl) { workT = 0; if (pl) pl.crouching = false; if (Reps - reps0 > 0 && G.hud) G.hud.Toast($"Workout done: {Reps - reps0} squats", new Color(.6f, 1, .7f)); }
}
