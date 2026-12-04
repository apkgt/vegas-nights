using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Injuries where the body really hit something. Every limb of a falling, thrown or run-over body reports what it struck: a hard
// knock leaves a bruise (red at first, then purple), sliding along the ground a graze in the direction of the slide, glass or a
// very fast hit a cut. The marks ride on the bone that was hit, then fade over minutes (a shower takes them off at once).
// The car that was hit gets a dent at the same spot.
public static class BodyMarks
{
    public enum Kind { Bruise, Graze, Cut }
    class Mark { public DecalProjector d; public HumanBody b; public Kind k; public float t, life, size; }
    static readonly List<Mark> marks = new List<Mark>(); static Material[] mats; static Game G => Game.I; const int MAX = 64;
    public static int Made, Bruises, Grazes, Cuts, CarDents; public static int Count => marks.Count;
    public static int On(HumanBody b) { int n = 0; foreach (var m in marks) if (m.b == b && m.d) n++; return n; }
    public static void Init() { foreach (var m in marks) if (m.d) Object.Destroy(m.d.gameObject); marks.Clear(); Made = Bruises = Grazes = Cuts = CarDents = 0; }

    // a part of a ragdoll hit something
    public static void Struck(HumanBody b, Transform bone, Collision c)
    {
        if (!b || !bone || c.contactCount == 0 || b.alien) return; var cp = c.GetContact(0); var rv = c.relativeVelocity; float n = Mathf.Abs(Vector3.Dot(rv, cp.normal)), tan = (rv - cp.normal * Vector3.Dot(rv, cp.normal)).magnitude;
        var car = c.collider ? c.collider.GetComponentInParent<Car>() : null; bool glass = c.collider && c.collider.name.StartsWith("Glass");
        if (car && car.dmg && n > 3.2f && !car.tracked) { car.dmg.Dent(cp.point, -cp.normal, Mathf.Clamp((n - 2.5f) * .45f, .3f, 2.6f)); CarDents++; }
        if (n < 3.4f && tan < 4.2f) return; var outward = -cp.normal; if (outward.sqrMagnitude < .5f) outward = Vector3.up;
        Kind k = (glass || (car && n > 11)) && Random.value < .7f ? Kind.Cut : tan > n * 1.15f && tan > 4 ? Kind.Graze : Kind.Bruise;
        float strength = Mathf.Clamp01((Mathf.Max(n, tan * .8f) - 3) / 9f);
        Add(b, bone, cp.point, outward, k, strength, tan > .5f ? (rv - cp.normal * Vector3.Dot(rv, cp.normal)).normalized : Vector3.zero);
    }
    public static void Add(HumanBody b, Transform bone, Vector3 at, Vector3 outward, Kind k, float strength, Vector3 slide)
    {
        if (!G || !G.cam || (at - G.cam.transform.position).sqrMagnitude > 90 * 90) return; if (mats == null) Make();
        // the same spot again: make that one bigger instead of stacking
        foreach (var m in marks) if (m.d && m.b == b && m.k == k && (m.d.transform.position - at).sqrMagnitude < .07f * .07f) { m.size = Mathf.Min(m.size * 1.15f, .2f); m.t = Mathf.Min(m.t, 2); m.d.size = new Vector3(m.size * (k == Kind.Graze ? 1.4f : 1), m.size, .14f); return; }
        if (marks.Count >= MAX) { var old = marks[0]; if (old.d) Object.Destroy(old.d.gameObject); marks.RemoveAt(0); }
        int mine = 0; Mark first = null; foreach (var m in marks) if (m.b == b) { mine++; if (first == null) first = m; } if (mine >= 12 && first != null) { if (first.d) Object.Destroy(first.d.gameObject); marks.Remove(first); }
        var go = new GameObject("mark " + k) { layer = Game.LFx }; var d = go.AddComponent<DecalProjector>(); d.material = mats[(int)k]; d.drawDistance = 40; d.fadeScale = .9f; d.startAngleFade = 180; d.endAngleFade = 180;
        float size = k == Kind.Cut ? Mathf.Lerp(.05f, .1f, strength) : k == Kind.Graze ? Mathf.Lerp(.07f, .15f, strength) : Mathf.Lerp(.055f, .12f, strength);
        var up = slide.sqrMagnitude > .1f ? Vector3.ProjectOnPlane(slide, outward).normalized : Vector3.ProjectOnPlane(Random.onUnitSphere, outward).normalized; if (up.sqrMagnitude < .1f) up = Vector3.Cross(outward, Vector3.right).normalized;
        go.transform.SetPositionAndRotation(at + outward * .045f, Quaternion.LookRotation(-outward, up)); go.transform.SetParent(bone, true);
        var ls = bone.lossyScale; go.transform.localScale = new Vector3(1 / Mathf.Max(.01f, ls.x), 1 / Mathf.Max(.01f, ls.y), 1 / Mathf.Max(.01f, ls.z));
        d.pivot = Vector3.zero; d.size = new Vector3(size * (k == Kind.Graze ? 1.4f : 1), size, .14f); d.fadeFactor = 0;
        marks.Add(new Mark { d = d, b = b, k = k, t = 0, size = size, life = (k == Kind.Bruise ? 200 : k == Kind.Graze ? 260 : 320) * (.7f + strength * .6f) });
        Made++; if (k == Kind.Bruise) Bruises++; else if (k == Kind.Graze) Grazes++; else Cuts++;
        if (k == Kind.Cut && Gore.Blood) Fx.Spurt(at, outward, .4f);
    }
    public static void Heal(HumanBody b) { for (int i = marks.Count - 1; i >= 0; i--) if (marks[i].b == b) { if (marks[i].d) Object.Destroy(marks[i].d.gameObject); marks.RemoveAt(i); } }
    public static void Tick(float dt)
    {
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            var m = marks[i]; if (!m.d || !m.b) { if (m.d) Object.Destroy(m.d.gameObject); marks.RemoveAt(i); continue; } m.t += dt;
            // bruises come up over a few seconds, everything fades out over its last minute
            float inK = m.k == Kind.Bruise ? Mathf.Clamp01(m.t / 6f) : Mathf.Clamp01(m.t / .3f), outK = Mathf.Clamp01((m.life - m.t) / 60f); m.d.fadeFactor = inK * outK * (m.k == Kind.Bruise ? .85f : 1);
            if (m.t >= m.life) { Object.Destroy(m.d.gameObject); marks.RemoveAt(i); }
        }
    }

    // ------------------------------------------------------------------ the three looks, drawn here (RGBA, alpha is how strong)
    static void Make()
    {
        mats = new Material[3]; for (int k = 0; k < 3; k++) { var m = new Material(G.mDecal); m.SetTexture("Base_Map", Tex((Kind)k)); m.SetFloat("Normal_Blend", 0); mats[k] = m; }
    }
    static float N(float x, float y) => Mathf.PerlinNoise(x, y);
    static Texture2D Tex(Kind k)
    {
        const int S = 128; var px = new Color32[S * S]; var r = new System.Random((int)k * 31 + 7);
        float[] sx = new float[9], sy = new float[9]; for (int i = 0; i < 9; i++) { sx[i] = (float)r.NextDouble(); sy[i] = (float)r.NextDouble(); }
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
            {
                float u = x / (float)S - .5f, v = y / (float)S - .5f, d = Mathf.Sqrt(u * u + v * v) * 2, n1 = N(x * .06f + 3, y * .06f + 7), n2 = N(x * .19f + 11, y * .19f + 2); Color c; float a;
                if (k == Kind.Bruise)
                {
                    // dark purple-red middle, blue-violet ring, a yellow edge; mottled
                    float e = Mathf.Clamp01(1 - d * (1.05f + (n1 - .5f) * .7f)); a = Mathf.SmoothStep(0, 1, e) * (.55f + n2 * .45f) * .78f;
                    c = Color.Lerp(new Color(.62f, .5f, .18f), Color.Lerp(new Color(.30f, .16f, .42f), new Color(.42f, .06f, .14f), Mathf.Clamp01(e * 1.6f - .4f)), Mathf.Clamp01(e * 2.2f));
                }
                else if (k == Kind.Graze)
                {
                    // rubbed raw along the slide (v), fine parallel scratches, little dots of blood
                    float e = Mathf.Clamp01(1 - Mathf.Sqrt(u * u * 4 + v * v * 1.2f) * (1.1f + (n1 - .5f) * .8f) * 1.6f); float lines = 0; for (int i = 0; i < 9; i++) { float lx = (sx[i] - .5f) * .7f; lines = Mathf.Max(lines, Mathf.Clamp01(1 - Mathf.Abs(u - lx - v * .08f) * 160) * (Mathf.Abs(v) < .2f + sy[i] * .25f ? 1 : 0)); }
                    float dots = N(x * .5f, y * .5f) > .72f ? 1 : 0; a = Mathf.Clamp01(e * .75f + lines * .9f * Mathf.Clamp01(e * 3) + dots * e * .6f);
                    c = Color.Lerp(new Color(.72f, .32f, .26f), new Color(.45f, .03f, .03f), Mathf.Clamp01(lines + dots * .8f));
                }
                else
                {
                    // a thin dark line, slightly ragged, with a red halo and a drip
                    float w = Mathf.Abs(v - Mathf.Sin(u * 9) * .015f - (n1 - .5f) * .02f), len = Mathf.Clamp01((.42f - Mathf.Abs(u)) * 12); float line = Mathf.Clamp01(1 - w * 90) * len, halo = Mathf.Clamp01(1 - w * 18) * len * .45f;
                    float drip = (u > .05f && u < .09f && v < 0 && v > -.22f) ? Mathf.Clamp01(1 - Mathf.Abs(u - .07f) * 120) * Mathf.Clamp01((v + .22f) * 8) : 0; a = Mathf.Clamp01(line + halo + drip * .9f);
                    c = Color.Lerp(new Color(.6f, .12f, .1f), new Color(.22f, .01f, .01f), Mathf.Clamp01(line * 1.3f + drip));
                }
                px[y * S + x] = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(Mathf.Clamp01(a) * 255));
            }
        var t = Mats.Tex(S, S, px, false, false); t.wrapMode = TextureWrapMode.Clamp; return t;
    }
}

// On every part of a ragdoll: tells BodyMarks what it hit.
public class BodyBump : MonoBehaviour
{
    public HumanBody body; float last;
    void OnCollisionEnter(Collision c) { if (Time.time - last < .12f || !body) return; if (c.relativeVelocity.sqrMagnitude < 9) return; last = Time.time; BodyMarks.Struck(body, transform, c); }
}
