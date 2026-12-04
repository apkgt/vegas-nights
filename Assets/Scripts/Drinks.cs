using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Glass bottles with something in them. The drink is a real volume: its surface is a plane that stays level whichever way the
// bottle is held (solved for the amount left in the bottle's own shape), sloshes on a spring when the bottle is swung or stopped,
// fizzes harder after a shake, and goes down with every sip. Some people on the street carry one; the 24/7 Mart sells them.
// An empty bottle gets tossed and breaks where it lands (glass that crunches, a sticky little puddle).
public static class Drinks
{
    static Game G => Game.I;
    public static readonly (string name, Color liquid, Color top, Color glass, Color label)[] KINDS =
    {
        ("cola", new Color(.16f, .055f, .02f, .93f), new Color(.32f, .16f, .07f, .95f), new Color(.72f, .85f, .82f, .22f), new Color(.75f, .06f, .05f)),
        ("orange", new Color(.95f, .42f, .03f, .85f), new Color(1f, .62f, .2f, .9f), new Color(.85f, .9f, .92f, .2f), new Color(.1f, .35f, .75f)),
        ("lime", new Color(.78f, .9f, .45f, .55f), new Color(.88f, .96f, .62f, .65f), new Color(.25f, .55f, .3f, .32f), new Color(.95f, .9f, .85f)),
        ("root", new Color(.3f, .12f, .03f, .9f), new Color(.5f, .3f, .12f, .92f), new Color(.38f, .2f, .06f, .45f), new Color(.85f, .7f, .3f)),
        ("beer", new Color(.78f, .5f, .08f, .8f), new Color(.98f, .95f, .86f, .97f), new Color(.30f, .16f, .04f, .5f), new Color(.92f, .86f, .7f)),      // Party Pete's: brown glass, foam on top
    };
    public const int BEER = 4;
    // inner radius along the height (metres): base, body, shoulder, neck, lip
    public static readonly Vector2[] PROFILE = { new Vector2(0, .0285f), new Vector2(.004f, .0295f), new Vector2(.118f, .0295f), new Vector2(.148f, .026f), new Vector2(.172f, .017f), new Vector2(.188f, .0118f), new Vector2(.228f, .0105f), new Vector2(.233f, .012f), new Vector2(.237f, .012f) };
    static Mesh glassMesh, liquidMesh, labelMesh; static readonly Material[] glassM = new Material[8], labelM = new Material[8]; static Material liquidBase;
    public static Bottle playerBottle; public static int Made, Sips, Broken; static float handsBusy;

    public static Bottle Make(int kind, HumanBody owner = null)
    {
        kind = Mathf.Clamp(kind, 0, KINDS.Length - 1); if (!glassMesh) Meshes(); var k = KINDS[kind];
        if (!glassM[kind]) { glassM[kind] = Mats.Glass(k.glass); labelM[kind] = Mats.Lit(k.label, .35f); }
        if (!liquidBase) liquidBase = G.mLiquid ? G.mLiquid : new Material(Shader.Find("Vegas/Liquid"));
        var go = new GameObject("bottle " + k.name); var b = go.AddComponent<Bottle>(); b.kind = kind; b.owner = owner;
        var lq = new GameObject("drink"); lq.transform.SetParent(go.transform, false); lq.AddComponent<MeshFilter>().sharedMesh = liquidMesh; var lr = lq.AddComponent<MeshRenderer>(); b.mat = new Material(liquidBase); b.mat.SetColor("_Color", k.liquid); b.mat.SetColor("_Top", k.top); b.mat.renderQueue = 2995; lr.sharedMaterial = b.mat; lr.shadowCastingMode = ShadowCastingMode.Off; b.liquid = lr;
        var gl = new GameObject("glass"); gl.transform.SetParent(go.transform, false); gl.AddComponent<MeshFilter>().sharedMesh = glassMesh; var gr = gl.AddComponent<MeshRenderer>(); gr.sharedMaterial = glassM[kind]; gr.shadowCastingMode = ShadowCastingMode.On;
        var la = new GameObject("label"); la.transform.SetParent(go.transform, false); la.AddComponent<MeshFilter>().sharedMesh = labelMesh; la.AddComponent<MeshRenderer>().sharedMaterial = labelM[kind];
        Game.SetLayer(go, Game.LPed); Made++; return b;
    }
    static void Meshes()
    {
        glassMesh = Lathe(PROFILE, .0024f, true, false, "bottle glass"); liquidMesh = Lathe(System.Array.ConvertAll(PROFILE, p => new Vector2(Mathf.Clamp(p.x, .004f, .226f), p.y - .0012f)), 0, true, false, "bottle drink");
        labelMesh = Lathe(new[] { new Vector2(.048f, .0322f), new Vector2(.108f, .0322f) }, 0, false, false, "bottle label");
    }
    // a surface of revolution around +y through the profile points (height, radius), optionally with a flat bottom
    static Mesh Lathe(Vector2[] prof, float grow, bool bottom, bool top, string name)
    {
        const int S = 20; var mb = new MB();
        for (int j = 0; j + 1 < prof.Length; j++)
        {
            float y0 = prof[j].x, y1 = prof[j + 1].x, r0 = prof[j].y + grow, r1 = prof[j + 1].y + grow; if (y1 - y0 < 1e-5f) continue;
            for (int i = 0; i < S; i++) { float a0 = i * Mathf.PI * 2 / S, a1 = (i + 1) * Mathf.PI * 2 / S; Vector3 A(float a, float r, float y) => new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); mb.Quad(A(a0, r0, y0), A(a0, r1, y1), A(a1, r1, y1), A(a1, r0, y0)); }
        }
        if (bottom) { float y = prof[0].x, r = prof[0].y + grow; for (int i = 0; i < S; i++) { float a0 = i * Mathf.PI * 2 / S, a1 = (i + 1) * Mathf.PI * 2 / S; mb.Tri(new Vector3(0, y, 0), new Vector3(Mathf.Cos(a0) * r, y, Mathf.Sin(a0) * r), new Vector3(Mathf.Cos(a1) * r, y, Mathf.Sin(a1) * r)); } }
        return mb.ToMesh(name, true);
    }

    // ------------------------------------------------------------------ the player's bottle
    public static string GivePlayer()
    {
        var pl = G.player; if (!pl || !pl.body) return "No hands free";
        if (playerBottle) { playerBottle.level = 1; playerBottle.fizz = 1; return "Another one. Hold C to drink"; }
        var bp = BodyPose.On(pl.body); bp.bottle = true; bp.manualSip = true; playerBottle = null; handsBusy = 0;
        if (bp.Held) { Object.Destroy(bp.Held); bp.Drop(); }
        return "Cold soda in a glass bottle. Hold C to drink";
    }
    public static bool PlayerHas => G && G.player && G.player.body && BodyPose.On(G.player.body).bottle;
    public static void Tick(float dt)
    {
        var pl = G ? G.player : null; if (!pl || !pl.body || !G.started) return; var bp = pl.body.GetComponent<BodyPose>(); if (!bp || !bp.bottle) return;
        if (bp.Held && !playerBottle) playerBottle = bp.Held.GetComponent<Bottle>();
        bool free = !pl.InCar && !pl.IsDown && !pl.Swimming && pl.gun == Gun.Fists && !G.hud.Talking && !Phone.IsOpen && !BodyLife.WorkingOut;
        var mouse = Mouse.current; if (mouse != null && mouse.leftButton.isPressed) handsBusy = 1.2f; handsBusy -= dt; if (handsBusy > 0) free = false;
        if (!free) { if (bp.Now == BodyPose.P.Cup) bp.Set(BodyPose.P.None); return; }
        if (bp.Now != BodyPose.P.Cup) bp.Set(BodyPose.P.Cup);
        var kb = Keyboard.current; if (kb != null && kb[Key.C].isPressed && !G.MouseFree) bp.Sip();
        if (playerBottle && playerBottle.Empty && !bp.Sipping) { var gone = playerBottle; playerBottle = null; Toss(gone, pl.transform.forward * 4 + Vector3.up * 2.5f + pl.transform.right * 1.2f); bp.Drop(); bp.bottle = false; bp.manualSip = false; bp.Set(BodyPose.P.None); playerBottle = null; G.hud.Toast("Empty. Tossed it.", new Color(.7f, .9f, 1)); }
    }
    // throw it away: it flies, and breaks where it lands
    public static void Toss(Bottle b, Vector3 v)
    {
        if (!b) return; b.transform.SetParent(null, true); b.thrown = true; Game.SetLayer(b.gameObject, Game.LRag);
        foreach (var c0 in b.GetComponentsInChildren<Collider>()) c0.enabled = false; var col = b.gameObject.GetComponent<CapsuleCollider>() ?? b.gameObject.AddComponent<CapsuleCollider>(); col.enabled = true; col.center = new Vector3(0, .12f, 0); col.height = .24f; col.radius = .032f;
        var rb = b.gameObject.GetComponent<Rigidbody>() ?? b.gameObject.AddComponent<Rigidbody>(); if (!rb) return; rb.isKinematic = false; rb.mass = .4f; rb.linearVelocity = v; rb.angularVelocity = Random.insideUnitSphere * 9; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; Object.Destroy(b.gameObject, 12);
    }
}

public class Bottle : MonoBehaviour
{
    public int kind; public float level = 1, fizz = .6f; public HumanBody owner; public Material mat; public Renderer liquid; public bool thrown;
    public bool Empty => level <= .015f;
    Vector3 lastPos, lastVel, slosh, sloshV; bool first = true; readonly Vector3[] C = new Vector3[16]; readonly float[] R = new float[16], A = new float[16];
    public Vector3 Surface { get; private set; } public float PlaneD { get; private set; }
    static readonly int PlaneId = Shader.PropertyToID("_Plane"), FizzId = Shader.PropertyToID("_Fizz"), LevelId = Shader.PropertyToID("_Level");

    // in the hand at the lips (q 0..1): only when tipped up far enough does anything come out
    public void Drinking(float q, float dt) { if (q < .72f || Empty) return; float rate = owner && Game.I.player && owner == Game.I.player.body ? .075f : .03f; if (owner) { var bp0 = owner.GetComponent<BodyPose>(); if (bp0) rate *= bp0.sipRate; } level = Mathf.Max(0, level - rate * dt * (q - .6f) * 2.5f); fizz = Mathf.Min(1.4f, fizz + dt * .4f); if (Random.value < dt * 2) Drinks.Sips++; }
    void LateUpdate()
    {
        float dt = Time.deltaTime; if (dt <= 0 || !mat) return; var pos = transform.position;
        if (first) { first = false; lastPos = pos; lastVel = Vector3.zero; }
        var vel = (pos - lastPos) / dt; var acc = Vector3.ClampMagnitude((vel - lastVel) / dt, 40); lastPos = pos; lastVel = vel;
        // the surface leans against sideways acceleration and swings back on a spring
        var target = Vector3.ProjectOnPlane(-acc, Vector3.up) / 9.81f; sloshV += ((target - slosh) * 75 - sloshV * 3.2f) * dt; slosh += sloshV * dt; slosh = Vector3.ClampMagnitude(slosh, .55f);
        fizz = Mathf.MoveTowards(fizz + acc.magnitude * dt * .012f, Empty ? 0 : .3f, dt * .12f); fizz = Mathf.Min(fizz, 1.6f);
        liquid.enabled = !Empty; if (Empty) return;
        var n = (Vector3.up + slosh).normalized; float d = Solve(n); Surface = n; PlaneD = d;
        mat.SetVector(PlaneId, new Vector4(n.x, n.y, n.z, d)); mat.SetFloat(FizzId, fizz); mat.SetFloat(LevelId, level);
    }
    // the height of the surface (along n) that leaves `level` of the bottle below it, in 16 slices along the bottle's own axis
    float Solve(Vector3 n)
    {
        var P = Drinks.PROFILE; float y0 = .004f, y1 = .226f, dh = (y1 - y0) / 16, sc = transform.lossyScale.x; var ax = transform.up; float total = 0, lo = 1e9f, hi = -1e9f;
        for (int i = 0; i < 16; i++) { float y = y0 + dh * (i + .5f); C[i] = transform.TransformPoint(0, y, 0); R[i] = RadiusAt(P, y) * sc; A[i] = Mathf.PI * R[i] * R[i] * dh * sc; total += A[i]; float h = Vector3.Dot(n, C[i]); lo = Mathf.Min(lo, h - R[i]); hi = Mathf.Max(hi, h + R[i]); }
        var np = n - ax * Vector3.Dot(n, ax); float tilt = np.magnitude; float want = level * total; lo -= dh; hi += dh;
        for (int it = 0; it < 16; it++) { float mid = (lo + hi) * .5f; if (Below(n, mid, tilt) < want) lo = mid; else hi = mid; }
        return (lo + hi) * .5f;
    }
    float Below(Vector3 n, float d, float tilt)
    {
        float v = 0; for (int i = 0; i < 16; i++) { float h0 = Vector3.Dot(n, C[i]) - d, k = R[i] * tilt, f; if (k < 1e-5f) f = h0 < 0 ? 1 : 0; else { float w = Mathf.Clamp(h0 / k, -1, 1); f = (Mathf.Acos(w) - w * Mathf.Sqrt(1 - w * w)) / Mathf.PI; } v += A[i] * f; }
        return v;
    }
    static float RadiusAt(Vector2[] P, float y) { for (int j = 0; j + 1 < P.Length; j++) if (y <= P[j + 1].x) return Mathf.Lerp(P[j].y, P[j + 1].y, Mathf.InverseLerp(P[j].x, P[j + 1].x, y)); return P[P.Length - 1].y; }
    void OnCollisionEnter(Collision c)
    {
        if (!thrown || c.relativeVelocity.magnitude < 2.6f) return; thrown = false; var p = transform.position + transform.up * .1f; Drinks.Broken++;
        Fx.Glass(new Bounds(p, Vector3.one * .25f), c.relativeVelocity.normalized * -.5f + Vector3.up * .3f, Vector3.zero); Sfx.At(Sfx.GlassBreak, p, .75f, Random.Range(1.1f, 1.35f), 40);
        if (level > .05f) { for (int i = 0; i < 6; i++) Fx.Water(p, Random.insideUnitSphere * 1.5f + Vector3.up, .18f); Feet.Spill(new Vector3(p.x, p.y - .1f, p.z), .35f + level * .45f); }
        Destroy(gameObject);
    }
}
