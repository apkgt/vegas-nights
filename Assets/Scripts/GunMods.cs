using System.Collections.Generic;
using UnityEngine;

[System.Flags] public enum GunMod { None = 0, Suppressor = 1, Magazine = 2, Sight = 4 }

// Attachments bought at Silver State Arms, kept per gun:
//   suppressor  hardly anybody hears the shot (Combat.Fire asks Silenced(), Game.QuietShot replaces ShotHeard)
//   magazine    half as many rounds again; topped up when a reload ends
//   sight       tighter aim
// They also show on the gun in your hands.
public static class GunMods
{
    static readonly int[] mods = new int[Combat.COUNT]; static readonly float[] spread0 = new float[Combat.COUNT]; static int version = 1; static float t; static bool wasReloading; static readonly Dictionary<Transform, int> dressed = new Dictionary<Transform, int>(); static Material black, glass, red; static Game G => Game.I;
    public static bool Has(Gun g, GunMod m) => (mods[(int)g] & (int)m) != 0;
    public static bool Fits(Gun g, GunMod m) => m == GunMod.Suppressor ? g == Gun.Pistol || g == Gun.Smg || g == Gun.Rifle : g == Gun.Pistol || g == Gun.Smg || g == Gun.Shotgun || g == Gun.Rifle || m == GunMod.Sight && g == Gun.Revolver;
    public static int Price(Gun g, GunMod m) { int i = (int)g; if (g == Gun.Revolver) return 360; if (i > 7) return 0; if (m == GunMod.Suppressor) return new[] { 0, 650, 900, 0, 1400, 0, 0, 0 }[i]; if (m == GunMod.Magazine) return new[] { 0, 250, 480, 420, 800, 0, 0, 0 }[i]; return new[] { 0, 320, 450, 380, 700, 0, 0, 0 }[i]; }
    public static void Fit(Gun g, GunMod m) { if (!Fits(g, m)) return; mods[(int)g] |= (int)m; version++; Apply(); }
    public static void Reset() { for (int i = 0; i < mods.Length; i++) mods[i] = 0; version++; Apply(); }
    public static int[] Raw() => (int[])mods.Clone();
    public static void Restore(int[] a) { if (a == null) return; for (int i = 0; i < mods.Length && i < a.Length; i++) mods[i] = a[i]; version++; Apply(); }
    // rounds in a full magazine
    public static int Mag(Gun g) { var d = Combat.Def(g); return d == null ? 1 : Has(g, GunMod.Magazine) ? Mathf.CeilToInt(d.mag * 1.5f) : d.mag; }
    // is this shot of the player's a quiet one?
    public static bool Silenced(GunDef d) => G && G.player && G.player.gun != Gun.Fists && Combat.Def(G.player.gun) == d && Has(G.player.gun, GunMod.Suppressor);
    // only the player's aim uses aimSpread, so the sight can sit in the weapon's own numbers
    static void Apply() { for (int i = 1; i < mods.Length; i++) { var d = Combat.DEFS[i]; if (d == null) continue; if (spread0[i] <= 0) spread0[i] = d.aimSpread; d.aimSpread = spread0[i] * ((mods[i] & (int)GunMod.Sight) != 0 ? .5f : 1); } }

    public static void Tick(float dt)
    {
        var p = G.player; if (!p) return; if (wasReloading && !p.Reloading) { int i = (int)p.gun; int want = Mag(p.gun); var d = Combat.Def(p.gun); if (want > d.mag && p.clip[i] >= d.mag && p.clip[i] < want && p.ammo[i] > 0) { int n = Mathf.Min(want - p.clip[i], p.ammo[i]); p.clip[i] += n; p.ammo[i] -= n; } } wasReloading = p.Reloading;
        t -= dt; if (t > 0) return; t = .2f; if (p.gun == Gun.Fists || mods[(int)p.gun] == 0 || !p.body) return; var hand = p.body.Bone("hand.R"); if (!hand) return; string n2 = Combat.Def(p.gun).model; for (int i = 0; i < hand.childCount; i++) { var c = hand.GetChild(i); if (c.name == n2) Dress(c, p.gun); }
        if (dressed.Count > 24) { var dead = new List<Transform>(); foreach (var k in dressed.Keys) if (!k) dead.Add(k); foreach (var k in dead) dressed.Remove(k); }
    }
    // puts the parts on a weapon model (barrel along +Z)
    public static void Dress(Transform model, Gun g)
    {
        if (!model || dressed.TryGetValue(model, out int v) && v == version) return; dressed[model] = version; var old = model.Find("mods"); if (old) Object.Destroy(old.gameObject); if (mods[(int)g] == 0) return;
        if (!black) { black = Mats.Lit(new Color(.035f, .036f, .038f), .42f, .5f); glass = Mats.Lit(new Color(.05f, .08f, .12f), .95f, .6f); red = Mats.Emissive(new Color(.3f, 0, 0), new Color(2.5f, .1f, .05f), .5f); }
        Transform mz = HumanBody.Find(model, "Muzzle"); Bounds b = new Bounds(); bool first = true; Vector3 low = new Vector3(0, 1e9f, 0); foreach (var mf in model.GetComponentsInChildren<MeshFilter>()) { if (!mf.sharedMesh || mf.transform.parent && mf.transform.parent.name == "mods") continue; var m = model.worldToLocalMatrix * mf.transform.localToWorldMatrix; foreach (var q in mf.sharedMesh.vertices) { var w = m.MultiplyPoint3x4(q); if (first) { b = new Bounds(w, Vector3.zero); first = false; } else b.Encapsulate(w); if (w.y < low.y) low = w; } } if (first) return;
        var root = new GameObject("mods"); root.transform.SetParent(model, false); root.layer = model.gameObject.layer; void Part(string n, MB mb, Material mat, Vector3 at, Quaternion q) { var o = mb.Build(n, mat, root.transform, true); o.layer = root.layer; o.transform.localPosition = at; o.transform.localRotation = q; }
        var tip = mz ? model.InverseTransformPoint(mz.position) : new Vector3(0, b.center.y, b.max.z); float s = g == Gun.Pistol ? .85f : 1;
        if (Has(g, GunMod.Suppressor)) { float L = .17f * s; bool moved = model.Find("shifted"); if (mz && !moved) { mz.position += model.forward * L; new GameObject("shifted").transform.SetParent(model, false); } else if (moved) tip -= new Vector3(0, 0, L); var c = new MB(); c.Cyl(Vector3.zero, .019f * s, .019f * s, L, 14); c.Cyl(new Vector3(0, -.012f, 0), .015f, .015f, .014f, 12); Part("suppressor", c, black, tip, Quaternion.Euler(90, 0, 0)); }
        if (Has(g, GunMod.Magazine)) { var c = new MB(); c.BoxC(new Vector3(0, -.02f, 0), new Vector3(.024f, .05f, g == Gun.Pistol ? .04f : .055f), .25f, true, true); Part("magazine", c, black, low + Vector3.up * .006f, Quaternion.identity); }
        if (Has(g, GunMod.Sight))
        {
            float z = Mathf.Lerp(b.min.z, tip.z, g == Gun.Pistol ? .22f : .46f); var at = new Vector3(0, b.max.y - (g == Gun.Pistol ? .004f : .02f), z); var c = new MB(); c.BoxC(new Vector3(0, .008f, 0), new Vector3(.026f, .016f, .06f), .25f, true, true); foreach (float x in new[] { -.013f, .013f }) c.BoxC(new Vector3(x, .03f, .012f), new Vector3(.004f, .032f, .012f), .25f, true, true); c.BoxC(new Vector3(0, .046f, .012f), new Vector3(.03f, .004f, .012f), .25f, true, true); Part("sight", c, black, at, Quaternion.identity); var l = new MB(); l.BoxC(new Vector3(0, .03f, .012f), new Vector3(.022f, .028f, .001f), .25f, true, true); Part("lens", l, glass, at, Quaternion.identity); var d = new MB(); d.BoxC(new Vector3(0, .03f, .0105f), Vector3.one * .003f, .25f, true, true); Part("dot", d, red, at, Quaternion.identity);
        }
    }
}

public partial class Game
{
    float quietT;
    // a suppressed shot: only people close by notice
    public void QuietShot(Vector3 at)
    {
        PanicAround(at, 11, true); if (quietT > Time.time) return; quietT = Time.time + .6f; bool copNear = false; foreach (var c in cops) if (c && D2(c.transform.position, at) < 22) copNear = true; if (wanted > 0) { if (copNear) AddHeat(.6f); } else if (Witness(at, 12)) AddHeat(2.2f, "SHOTS FIRED");
    }
}
