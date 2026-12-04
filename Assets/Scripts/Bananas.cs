using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Smooth little meshes made in code: tubes along a curve and squashed balls. Bananas, the biker dog and his motorcycle are made of them.
public class Shape
{
    readonly List<Vector3> v = new List<Vector3>(); readonly List<int> t = new List<int>();
    public int Count => v.Count;
    // a tube along path(0..1) with radius r(s); the ends are closed
    public Shape Tube(System.Func<float, Vector3> path, System.Func<float, float> r, int along = 14, int around = 10, float sx = 1, float sy = 1)
    {
        int b0 = v.Count; Vector3 prevN = Vector3.zero;
        for (int i = 0; i <= along; i++)
        {
            float s = i / (float)along; var p = path(s); var tg = (path(Mathf.Min(1, s + .01f)) - path(Mathf.Max(0, s - .01f))).normalized; if (tg.sqrMagnitude < 1e-6f) tg = Vector3.forward;
            var n = i == 0 ? Vector3.Cross(tg, Mathf.Abs(tg.y) < .9f ? Vector3.up : Vector3.right).normalized : Vector3.ProjectOnPlane(prevN, tg).normalized; prevN = n; var bn = Vector3.Cross(tg, n);
            float rr = Mathf.Max(r(s), 1e-4f);
            for (int k = 0; k < around; k++) { float a = k * Mathf.PI * 2 / around; v.Add(p + (n * Mathf.Cos(a) * sy + bn * Mathf.Sin(a) * sx) * rr); }
        }
        for (int i = 0; i < along; i++) for (int k = 0; k < around; k++) { int k2 = (k + 1) % around, a = b0 + i * around + k, b = b0 + i * around + k2, c = b0 + (i + 1) * around + k2, d = b0 + (i + 1) * around + k; t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
        int c0 = v.Count; v.Add(path(0)); int c1 = v.Count; v.Add(path(1)); int last = b0 + along * around;
        for (int k = 0; k < around; k++) { int k2 = (k + 1) % around; t.Add(c0); t.Add(b0 + k); t.Add(b0 + k2); t.Add(c1); t.Add(last + k2); t.Add(last + k); }
        return this;
    }
    public Shape Line(Vector3 a, Vector3 b, float r, int around = 8) => Tube(s => Vector3.Lerp(a, b, s), s => r, 1, around);
    public Shape Blob(Vector3 c, Vector3 radii, Quaternion q, int nu = 14, int nv = 9)
    {
        int b0 = v.Count;
        for (int j = 0; j <= nv; j++) { float th = Mathf.PI * j / nv; for (int i = 0; i < nu; i++) { float ph = Mathf.PI * 2 * i / nu; v.Add(c + q * new Vector3(radii.x * Mathf.Sin(th) * Mathf.Cos(ph), radii.y * Mathf.Cos(th), radii.z * Mathf.Sin(th) * Mathf.Sin(ph))); } }
        for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) { int i2 = (i + 1) % nu, a = b0 + j * nu + i, b = b0 + j * nu + i2, cc = b0 + (j + 1) * nu + i2, d = b0 + (j + 1) * nu + i; t.Add(a); t.Add(b); t.Add(cc); t.Add(a); t.Add(cc); t.Add(d); }
        return this;
    }
    public Shape Blob(Vector3 c, Vector3 radii) => Blob(c, radii, Quaternion.identity);
    public Shape Ball(Vector3 c, float r) => Blob(c, Vector3.one * r, Quaternion.identity, 10, 7);
    public Shape Box(Vector3 c, Vector3 size, Quaternion q)
    {
        int b0 = v.Count; var h = size / 2;
        for (int i = 0; i < 8; i++) v.Add(c + q * new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
        int[] f = { 0, 2, 3, 1, 4, 5, 7, 6, 0, 1, 5, 4, 2, 6, 7, 3, 0, 4, 6, 2, 1, 3, 7, 5 };
        for (int k = 0; k < 24; k += 4) { t.Add(b0 + f[k]); t.Add(b0 + f[k + 1]); t.Add(b0 + f[k + 2]); t.Add(b0 + f[k]); t.Add(b0 + f[k + 2]); t.Add(b0 + f[k + 3]); }
        return this;
    }
    // a wheel standing in the y-z plane (axle along x)
    public Shape Wheel(Vector3 c, float r, float w, int seg = 20) => Tube(s => c + new Vector3((s - .5f) * w, 0, 0), s => r, 1, seg);
    public Mesh Mesh(string name)
    {
        var m = new Mesh { name = name, indexFormat = v.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
    }
    public GameObject Build(string name, Material mat, Transform parent, bool shadows = true)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); if (v.Count == 0) return go; go.AddComponent<MeshFilter>().sharedMesh = Mesh(name);
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; return go;
    }
}

// Bananas: the banana guns from the secret monkey shop, the explosive bananas the glock fires, the ones the minigun sprays, peels on the street.
public static class Bananas
{
    static Material yellow, brown, tip, black, dark; static Mesh fruit, stem, end, peel;
    public static Material Yellow { get { Mats0(); return yellow; } }
    static void Mats0()
    {
        if (yellow) return; yellow = Mats.Lit(new Color(.96f, .78f, .1f), .5f); brown = Mats.Lit(new Color(.3f, .19f, .07f), .3f); tip = Mats.Lit(new Color(.12f, .09f, .05f), .3f);
        black = Mats.Lit(new Color(.03f, .03f, .035f), .65f, .6f); dark = Mats.Lit(new Color(.16f, .13f, .09f), .5f, .2f);
    }
    // one banana a metre long along +z, bowed up in the middle (scaled down where it is used)
    static void Meshes()
    {
        if (fruit) return;
        System.Func<float, Vector3> arc = s => new Vector3(0, .16f * Mathf.Sin(s * Mathf.PI), s - .5f);
        fruit = new Shape().Tube(arc, s => .095f * Mathf.Pow(Mathf.Sin(Mathf.Lerp(.06f, .94f, s) * Mathf.PI), .55f) + .012f, 18, 5).Mesh("banana");      // five sides: the ridges
        stem = new Shape().Tube(s => new Vector3(0, .02f + .05f * s, .5f + .1f * s), s => .028f, 2, 6).Mesh("banana stem");
        end = new Shape().Ball(new Vector3(0, .0f, -.5f), .022f).Mesh("banana end");
        peel = new Shape().Blob(Vector3.zero, new Vector3(.05f, .012f, .05f)).Tube(s => new Vector3(0, .01f, 0) + Quaternion.Euler(0, 0, 0) * new Vector3(Mathf.Sin(s * 2.2f) * .09f, s * .02f, Mathf.Cos(s * 2.2f) * .09f - .02f), s => .018f * (1 - s * .6f), 8, 5)
            .Tube(s => new Vector3(-Mathf.Sin(s * 2.4f) * .085f, .01f + s * .015f, Mathf.Cos(s * 2.4f) * .085f - .02f), s => .018f * (1 - s * .6f), 8, 5).Tube(s => new Vector3(Mathf.Sin(s * .8f) * .02f, .01f, -s * .11f), s => .018f * (1 - s * .6f), 8, 5).Mesh("banana peel");
    }
    static GameObject Part(Mesh m, Material mat, Transform parent, Vector3 pos, Quaternion rot, float scale)
    {
        var go = new GameObject(m.name); go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = Vector3.one * scale;
        go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On; return go;
    }
    public static Transform Banana(Transform parent, Vector3 pos, Quaternion rot, float len)
    {
        Mats0(); Meshes(); var b = Part(fruit, yellow, parent, pos, rot, len); Part(stem, brown, b.transform, Vector3.zero, Quaternion.identity, 1); Part(end, tip, b.transform, Vector3.zero, Quaternion.identity, 1); return b.transform;
    }
    public static GameObject Peel(Vector3 at, float yaw) { Mats0(); Meshes(); var go = new GameObject("banana peel"); go.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0)); Part(peel, yellow, go.transform, Vector3.zero, Quaternion.identity, 1.3f); return go; }

    // the models (Combat.Model asks here for names no Blender model has): the hand at the origin, the barrel along +z
    public static GameObject Make(string name)
    {
        if (name != "prop_banana" && name != "wpn_banana_glock" && name != "wpn_banana_minigun") return null;
        Mats0(); Meshes(); var go = new GameObject(name); var T = go.transform;
        if (name == "prop_banana") { Banana(T, Vector3.zero, Quaternion.identity, .2f); return go; }
        if (name == "wpn_banana_glock")
        {
            Banana(T, new Vector3(0, .045f, .075f), Quaternion.identity, .25f);                                     // the slide
            Banana(T, new Vector3(0, -.035f, -.012f), Quaternion.Euler(102, 0, 0), .14f);                          // the grip
            new Shape().Tube(s => new Vector3(0, .062f, .2f + s * .03f), s => .011f, 1, 10).Line(new Vector3(0, .0f, .0f), new Vector3(0, -.004f, .05f), .004f).Build("barrel", black, T);
            new Shape().Tube(s => new Vector3(0, -.005f - .02f * Mathf.Sin(s * Mathf.PI), .005f + s * .055f), s => .0045f, 8, 6).Build("guard", dark, T);
            new Shape().Box(new Vector3(0, .085f, .17f), new Vector3(.006f, .012f, .006f), Quaternion.identity).Build("sight", black, T);
            var m = new GameObject("Muzzle").transform; m.SetParent(T, false); m.localPosition = new Vector3(0, .062f, .235f); return go;
        }
        // minigun: six bananas round a spinning axle, a yellow drum, a bunch of bananas for a magazine
        var bar = new GameObject("Barrels").transform; bar.SetParent(T, false); bar.localPosition = new Vector3(0, .03f, .12f);
        for (int i = 0; i < 6; i++) { float a = i * 60 * Mathf.Deg2Rad; var p = new Vector3(Mathf.Cos(a) * .042f, Mathf.Sin(a) * .042f, .27f); Banana(bar, p, Quaternion.Euler(0, 0, i * 60 - 90), .56f).localScale = new Vector3(.36f, .36f, .56f); }
        new Shape().Tube(s => new Vector3(0, 0, .02f + s * .54f), s => .012f, 1, 8).Tube(s => new Vector3(0, 0, .5f + s * .025f), s => .06f, 1, 14).Tube(s => new Vector3(0, 0, .1f + s * .02f), s => .058f, 1, 14).Build("axle", black, bar);
        new Shape().Blob(new Vector3(0, .03f, .02f), new Vector3(.075f, .075f, .13f)).Build("drum", yellow, T);
        new Shape().Tube(s => new Vector3(0, .03f, -.11f + s * .02f), s => .05f, 1, 12).Build("cap", dark, T);
        Banana(T, new Vector3(0, .125f, .03f), Quaternion.Euler(0, 0, 180), .2f);                                   // carrying handle
        for (int i = 0; i < 4; i++) Banana(T, new Vector3(-.095f - (i % 2) * .018f, -.02f + i * .016f, .03f), Quaternion.Euler(-6 + i * 4, -8 + i * 5, 90), .2f);      // the bunch
        new Shape().Tube(s => new Vector3(0, -.03f - s * .08f, -.03f + s * .01f), s => .016f, 2, 8).Build("grip", dark, T);
        var mz = new GameObject("Muzzle").transform; mz.SetParent(T, false); mz.localPosition = new Vector3(0, .03f, .68f);
        var lh = new GameObject("LeftHand").transform; lh.SetParent(T, false); lh.localPosition = new Vector3(0, .125f, .05f);
        return go;
    }

    // a banana that flies along a bullet's path (the minigun)
    static int flying;
    public static void Fly(Vector3 a, Vector3 b) { if (flying > 70) return; var go = new GameObject("flying banana"); go.transform.position = a; Banana(go.transform, Vector3.zero, Quaternion.identity, .17f); var f = go.AddComponent<FlyingBanana>(); f.a = a; f.b = b; f.T = Mathf.Max(.05f, Vector3.Distance(a, b) / 95); flying++; }
    public static void Landed() => flying--;
}

public class FlyingBanana : MonoBehaviour
{
    public Vector3 a, b; public float T; float t; Quaternion spin = Quaternion.identity; Vector3 ax;
    void Start() { ax = Random.onUnitSphere; transform.rotation = Quaternion.LookRotation(b - a); }
    void Update()
    {
        t += Time.deltaTime; transform.position = Vector3.Lerp(a, b, Mathf.Clamp01(t / T)); spin = Quaternion.AngleAxis(1400 * Time.deltaTime, ax) * spin; transform.rotation = Quaternion.LookRotation(b - a) * spin;
        if (t >= T) Destroy(gameObject);
    }
    void OnDestroy() => Bananas.Landed();
}
