using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[System.Serializable]
public struct Outfit
{
    public Color skin, shirt, pants, shoes, sole, hair, lips, iris;
    public float beard;
    public int style;      // -1 = any style for the gender, otherwise a PeopleLook variant index
    public bool pooled, cop; public int unit;      // unit: 0 civilian, 1 patrol officer, 2 SWAT, 3 soldier
    static readonly Color[] SKINS = { Hex("cd9b7a"), Hex("c48e6b"), Hex("bb8260"), Hex("b07650"), Hex("a06741"), Hex("875434"), Hex("6b4530"), Hex("523322"), Hex("3c2317"), Hex("b67d5a") };
    static readonly Color[] SHIRTS = { Hex("dcdcd8"), Hex("ff6f91"), Hex("2ec4b6"), Hex("ffd166"), Hex("3a86ff"), Hex("1b1b1b"), Hex("e76f51"), Hex("8ecae6"), Hex("ffafcc"), Hex("606c38"), Hex("b5179e"), Hex("d4a373"), Hex("2f3e46"), Hex("9b2226"), Hex("cfd2b4"), Hex("5e548e") };
    static readonly Color[] PANTS = { Hex("2b3a55"), Hex("3d405b"), Hex("c9b79c"), Hex("1d3557"), Hex("cbc5b6"), Hex("6b705c"), Hex("4a4e69"), Hex("283618"), Hex("1b1b1e"), Hex("41587a") };
    static readonly Color[] HAIRS = { Hex("1a1110"), Hex("3b2219"), Hex("6a4e42"), Hex("b89778"), Hex("d6c48d"), Hex("2c1b18"), Hex("9a9a9a"), Hex("4e2a1a"), Hex("0e0c0b") };
    static readonly Color[] SHOES = { Hex("1e1a17"), Hex("d0ccc4"), Hex("3a2a20"), Hex("5a5a5f"), Hex("1d2a44"), Hex("8a1c1c"), Hex("c9b49a") };
    static readonly Color[] IRIS = { Hex("4a2c1a"), Hex("3b2314"), Hex("5d3b1f"), Hex("6b5530"), Hex("4f6a3a"), Hex("3f6f9a"), Hex("6a7b86"), Hex("2a1a10") };
    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    static T Pick<T>(T[] a) => a[UnityEngine.Random.Range(0, a.Length)];
    public static Outfit Random()
    {
        var o = new Outfit { skin = Pick(SKINS), shirt = Pick(SHIRTS), pants = Pick(PANTS), hair = Pick(HAIRS), shoes = Pick(SHOES), iris = Pick(IRIS), style = -1, pooled = true };
        float r = UnityEngine.Random.value; o.beard = r < .4f ? 0 : r < .75f ? .35f : .85f;
        o.sole = UnityEngine.Random.value < .65f ? Hex("d2cfc8") : UnityEngine.Random.value < .5f ? Hex("1a1a1a") : Hex("b98a52");
        o.lips = Color.Lerp(o.skin, Hex("a0474d"), .45f); return o;
    }
    public static Outfit Cop()
    {
        var o = Random(); o.shirt = Hex("22324f"); o.pants = Hex("1b2436"); o.shoes = Hex("0d0d0d"); o.sole = Hex("111111"); o.cop = true; o.unit = 1; o.style = 0; o.beard = Mathf.Min(o.beard, .35f); return o;
    }
    public static Outfit Swat() { var o = Cop(); o.shirt = Hex("1b1d21"); o.pants = Hex("16181b"); o.shoes = Hex("0b0b0c"); o.unit = 2; return o; }
    public static Outfit Soldier() { var o = Cop(); o.shirt = Hex("9a8a66"); o.pants = Hex("94845f"); o.shoes = Hex("6f5a3c"); o.sole = Hex("2a231a"); o.unit = 3; return o; }
    public static Outfit Medic() { var o = Random(); o.shirt = Hex("dfe6ea"); o.pants = Hex("1d2b45"); o.shoes = Hex("101113"); o.sole = Hex("1a1a1a"); o.style = 0; o.pooled = false; return o; }
    public static Outfit Fire() { var o = Random(); o.shirt = Hex("b99a4a"); o.pants = Hex("a68a43"); o.shoes = Hex("121212"); o.sole = Hex("1a1a1a"); o.style = 0; o.pooled = false; return o; }
    public static Outfit Hero() => PeopleLook.Natural(0, new Outfit { skin = Hex("b27b57"), shirt = Hex("dad6cc"), pants = Hex("2d3a52"), shoes = Hex("3a2a20"), sole = Hex("d2cfc8"), hair = Hex("1a1210"), lips = Hex("9a5a4f"), iris = Hex("4a2c1a"), beard = .35f, style = 0, pooled = false });
}

// Per-person look for the Blender people. Each model ships mask textures (clothes, hair, lips, brows, stubble, eyes, AO,
// smoothness) that the PeopleCompose shader turns into an albedo + smoothness map for a given outfit.
public static class PeopleLook
{
    public static readonly string[] NAMES = { "human_m", "human_m2", "human_f", "human_f2" };
    public static bool Female(int v) => v >= 2;
    class Set { public Texture2D m1, m2, m3, m4, n, photo; public Color skin, shirt, pants, shoes, sole, hair; }
    [System.Serializable] class Means { public float[] skin, shirt, pants, shoes, sole, hair; }
    static Set[] sets;
    class Entry { public Material mat; public Outfit outfit; }
    static readonly Dictionary<int, List<Entry>> pool = new Dictionary<int, List<Entry>>();
    const int CIVILIAN_POOL = 10, COP_POOL = 3;
    // b*/f*: getting up from the back / the front - where the hips start (x, z), which way the head points (a) and how long it takes (t)
    [System.Serializable] public class GaitSpeed { public float walk = 1.35f, run = 4.2f, crouch = .9f, bx, bz, ba, bt = 1.8f, fx, fz, fa, ft = 1.8f; }
    public static GaitSpeed G(int v) { Gait(v, out _, out _); return v == 0 ? gait.human_m : v == 1 ? gait.human_m2 : v == 2 ? gait.human_f : gait.human_f2; }
    [System.Serializable] class GaitFile { public GaitSpeed human_m = new GaitSpeed(), human_m2 = new GaitSpeed(), human_f = new GaitSpeed(), human_f2 = new GaitSpeed(); }
    static GaitFile gait;
    // speed at which a model's walk / run clip keeps the feet planted (written by Tools/blender_people.py)
    public static void Gait(int v, out float walk, out float run)
    {
        if (gait == null) { var t = Resources.Load<TextAsset>("People/gait"); gait = t ? JsonUtility.FromJson<GaitFile>(t.text) : new GaitFile(); }
        var g = v == 0 ? gait.human_m : v == 1 ? gait.human_m2 : v == 2 ? gait.human_f : gait.human_f2; walk = g.walk; run = g.run;
    }
    static readonly int Skin = Shader.PropertyToID("_Skin"), Shirt = Shader.PropertyToID("_Shirt"), Pants = Shader.PropertyToID("_Pants"),
        Shoes = Shader.PropertyToID("_Shoes"), Sole = Shader.PropertyToID("_Sole"), HairC = Shader.PropertyToID("_Hair"), Lips = Shader.PropertyToID("_Lips"),
        Iris = Shader.PropertyToID("_Iris"), Beard = Shader.PropertyToID("_Beard");

    static void Load()
    {
        if (sets != null) return;
        sets = new Set[NAMES.Length];
        for (int i = 0; i < NAMES.Length; i++)
        {
            string b = "People/" + NAMES[i];
            sets[i] = new Set { m1 = Resources.Load<Texture2D>(b + "_m1"), m2 = Resources.Load<Texture2D>(b + "_m2"), m3 = Resources.Load<Texture2D>(b + "_m3"),
                                m4 = Resources.Load<Texture2D>(b + "_m4"), n = Resources.Load<Texture2D>(b + "_n"), photo = Resources.Load<Texture2D>(b + "_photo") };
            var js = Resources.Load<TextAsset>(b + "_means"); if (js) { var q = JsonUtility.FromJson<Means>(js.text); Color C(float[] v) => new Color(v[0], v[1], v[2]); sets[i].skin = C(q.skin); sets[i].shirt = C(q.shirt); sets[i].pants = C(q.pants); sets[i].shoes = C(q.shoes); sets[i].sole = C(q.sole); sets[i].hair = C(q.hair); } else sets[i].photo = null;
            if (!sets[i].m1 || !sets[i].m3 || !sets[i].n) Debug.LogError("[PEOPLE] missing textures for " + NAMES[i]);
        }
    }

    // the colours the pictures were taken with
    public static Outfit Natural(int v, Outfit o) { Load(); var s = sets[v]; if (!s.photo) return o; o.skin = s.skin.gamma; o.shirt = s.shirt.gamma; o.pants = s.pants.gamma; o.shoes = s.shoes.gamma; o.sole = s.sole.gamma; o.hair = s.hair.gamma; return o; }
    public static RenderTexture Compose(int v, Outfit o, int size, RenderTexture into = null)
    {
        Load(); var s = sets[v]; var m = Game.I.mCompose;
        m.SetTexture("_M1", s.m1); m.SetTexture("_M2", s.m2); m.SetTexture("_M3", s.m3); m.SetTexture("_M4", s.m4);
        m.SetColor(Skin, o.skin); m.SetColor(Shirt, o.shirt); m.SetColor(Pants, o.pants); m.SetColor(Shoes, o.shoes); m.SetColor(Sole, o.sole);
        m.SetColor(HairC, o.hair); m.SetColor(Lips, o.lips); m.SetColor(Iris, o.iris); m.SetFloat(Beard, Female(v) ? 0 : o.beard); m.SetFloat("_Camo", o.unit == 3 ? 1 : 0); m.SetTexture("_Photo", s.photo ? s.photo : Texture2D.grayTexture); m.SetFloat("_PhotoOn", s.photo ? 1 : 0); m.SetColor("_RefSkin", s.photo ? s.skin.gamma : Color.white);
        var rt = into;
        if (!rt)
        {
            rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { useMipMap = true, autoGenerateMips = true, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = NAMES[v] + "_look" };
            rt.Create();
        }
        Graphics.Blit(null, rt, m);
        return rt;
    }

    public static Material MakeMaterial(int v, Texture albedo)
    {
        Load(); var s = sets[v];
        var mat = new Material(Game.I.tPerson) { name = NAMES[v] };
        mat.SetTexture("_BaseMap", albedo); mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", s.n); mat.SetFloat("_BumpScale", 1f);
        mat.SetTexture("_OcclusionMap", s.m3); mat.SetFloat("_OcclusionStrength", .62f);      // baked with the arms down: raised arms must not show a black armpit
        mat.SetFloat("_Smoothness", 1f); mat.SetFloat("_Metallic", 0f);
        mat.SetTexture("_M1", s.m1); mat.SetTexture("_M3", s.m3); mat.SetVector("_SpecColor", new Vector4(1f, .55f, 0, 0));      // skin scattering, cloth sheen
        return mat;
    }

    // Crowds share a handful of ready-made looks per model (one material and texture each).
    public static readonly HashSet<Material> PooledSet = new HashSet<Material>();
    public static Material Pooled(int v, int unit, out Outfit outfit)
    {
        bool cop = unit > 0; int key = v * 4 + unit;
        if (!pool.TryGetValue(key, out var list)) pool[key] = list = new List<Entry>();
        int cap = cop ? COP_POOL : CIVILIAN_POOL;
        if (list.Count < cap)
        {
            var o = unit == 3 ? Outfit.Soldier() : unit == 2 ? Outfit.Swat() : cop ? Outfit.Cop() : Outfit.Random();
            var e = new Entry { outfit = o, mat = MakeMaterial(v, Compose(v, o, Gfx.Q >= 2 ? 1024 : 512)) };
            list.Add(e); PooledSet.Add(e.mat); outfit = o; return e.mat;
        }
        var pick = list[Random.Range(0, list.Count)]; outfit = pick.outfit; return pick.mat;
    }

    static Material alienMat;
    public static Material AlienMat()
    {
        if (alienMat) return alienMat; var d = Resources.Load<Texture2D>("People/human_alien_d");
        if (!d) { alienMat = MakeMaterial(0, Compose(0, new Outfit { skin = Outfit.Hex("4c6a5c"), shirt = Outfit.Hex("15191b"), pants = Outfit.Hex("121517"), shoes = Outfit.Hex("0c0d0e"), sole = Outfit.Hex("0c0d0e"), hair = Outfit.Hex("2c3a34"), lips = Outfit.Hex("3a4f45"), iris = Outfit.Hex("0c120f") }, 512)); return alienMat; }
        var m = new Material(Game.I.tPerson) { name = "alien" }; var k = Resources.Load<Texture2D>("People/human_alien_m"); m.SetTexture("_BaseMap", d); m.SetColor("_BaseColor", Color.white); m.SetTexture("_BumpMap", Resources.Load<Texture2D>("People/human_alien_n")); m.SetFloat("_BumpScale", 1); m.SetTexture("_OcclusionMap", Texture2D.whiteTexture); m.SetFloat("_OcclusionStrength", .8f); m.SetFloat("_Smoothness", 1); m.SetFloat("_Metallic", 0); m.SetTexture("_M1", k); m.SetTexture("_M3", Texture2D.blackTexture); m.SetVector("_SpecColor", new Vector4(1.15f, 0, 0, 1)); m.SetColor("_EmissionColor", Aliens.GLOW * 2.6f);
        return alienMat = m;
    }
    // a one-off model: its own colour, normal and mask maps (red = cloth, blue = not skin)
    static readonly Dictionary<string, Material> customMats = new Dictionary<string, Material>(); static Texture2D clear;
    public static Material CustomMat(string file)
    {
        if (customMats.TryGetValue(file, out var m) && m) return m;
        if (!clear) { clear = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "clear" }; var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = new Color(1, 1, 1, 0); clear.SetPixels(px); clear.Apply(); }
        m = new Material(Game.I.tPerson) { name = file }; m.SetTexture("_BaseMap", Resources.Load<Texture2D>("People/" + file + "_d")); m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BumpMap", Resources.Load<Texture2D>("People/" + file + "_n")); m.SetFloat("_BumpScale", 1f); m.SetTexture("_OcclusionMap", clear); m.SetFloat("_OcclusionStrength", 0f);
        m.SetFloat("_Smoothness", 1f); m.SetFloat("_Metallic", 0f); m.SetTexture("_M1", Resources.Load<Texture2D>("People/" + file + "_m")); m.SetTexture("_M3", clear); m.SetVector("_SpecColor", new Vector4(1f, .55f, 0, 0));
        return customMats[file] = m;
    }
    static readonly Dictionary<int, Material> hairMats = new Dictionary<int, Material>();
    static Texture2D strands;
    public static Material HairMat(Color c)
    {
        Color32 k32 = c; int key = k32.r << 16 | k32.g << 8 | k32.b;
        if (hairMats.TryGetValue(key, out var m) && m) return m;
        if (!strands) strands = Resources.Load<Texture2D>("People/hair_strands");
        m = new Material(Game.I.tHair) { name = "hair" };
        m.SetTexture("_BaseMap", strands); m.SetColor("_BaseColor", Color.Lerp(c, Color.white, .06f));
        hairMats[key] = m; return m;
    }

    // Accessories: shared materials per colour
    static readonly Dictionary<string, Material> accMats = new Dictionary<string, Material>();
    static readonly Color[] CAPS = { Outfit.Hex("1d2b4f"), Outfit.Hex("9b1c1c"), Outfit.Hex("151515"), Outfit.Hex("efece4"), Outfit.Hex("b59a6d"), Outfit.Hex("4b5a2e") };
    static readonly Color[] PACKS = { Outfit.Hex("1b1b1d"), Outfit.Hex("22304f"), Outfit.Hex("5d6168"), Outfit.Hex("8c1f22"), Outfit.Hex("4f5a36") };
    public static Material AccMat(string kind, int idx, int unit = 0)
    {
        bool cop = unit > 0; string key = kind + idx + "u" + unit;
        if (accMats.TryGetValue(key, out var m) && m) return m;
        if (kind == "Acc_Glasses") m = Mats.Lit(new Color(.018f, .018f, .022f), .93f, .45f);
        else if (kind == "Acc_Cap") m = Mats.Lit(cop ? Outfit.Hex("141d33") : CAPS[idx % CAPS.Length], .22f);
        else if (kind == "Acc_Helmet") m = Mats.Lit(unit == 3 ? Outfit.Hex("8f8160") : new Color(.028f, .03f, .033f), .24f);
        else if (kind == "Acc_Vest") m = Mats.Lit(unit == 3 ? Outfit.Hex("857656") : unit == 2 ? new Color(.035f, .037f, .04f) : new Color(.035f, .042f, .062f), .16f);
        else m = Mats.Lit(PACKS[idx % PACKS.Length], .3f);
        accMats[key] = m; return m;
    }

    public static void Warm()
    {
        for (int v = 0; v < NAMES.Length; v++) for (int i = 0; i < CIVILIAN_POOL; i++) Pooled(v, 0, out _);
        for (int u = 1; u <= 3; u++) for (int i = 0; i < 2; i++) Pooled(0, u, out _);
        Pooled(2, 1, out _);
    }
}

// Wraps an instance of a Blender person: three LOD meshes on one skeleton, moved by a Mover (Mover.cs). The old Animation component stays
// only as the switch that says whether the body is animated (off while it is a ragdoll); if the clip file should ever be missing it plays
// the old clips of the model file again.
[DefaultExecutionOrder(-50)]
public class HumanBody : MonoBehaviour
{
    public static readonly List<HumanBody> all = new List<HumanBody>();
    public Animation anim; public Material mat, hairMat; public float hipHeight = .95f; public bool female; public int variant;
    SkinnedMeshRenderer[] smrs; readonly List<SkinnedMeshRenderer> hairR = new List<SkinnedMeshRenderer>(); readonly SkinnedMeshRenderer[] bodyR = new SkinnedMeshRenderer[3]; public SkinnedMeshRenderer[] BodyRenderers => bodyR;
    RenderTexture own; string cur; bool visible = true; readonly Dictionary<string, string> map = new Dictionary<string, string>();
    static readonly string[] CLIPS = { "Idle", "Walk", "Run", "Sit", "GetUpBack", "GetUpFront", "Cower", "CrouchWalk", "CrouchIdle", "PunchR", "PunchL" };
    float walkV = 1.35f, runV = 4.2f, crouchV = .9f; public bool crouch, alien; [System.NonSerialized] public string custom, customSkin; [System.NonSerialized] public bool customShades; static readonly Dictionary<string, MotionSkel> customSkels = new Dictionary<string, MotionSkel>();      // custom: a one-off model of its own (Resources/People/<custom>)
    // ------------------------------------------------------------------ moving
    public Mover mover; public MotionStyle style; MotionSkel sk; readonly Transform[] bones = new Transform[MotionLib.B]; static readonly MotionSkel[] skels = new MotionSkel[6]; Transform model, lastPar; Car car; float wait; bool ticked; int lod, turn; [System.NonSerialized] public bool layered, close, turning; [System.NonSerialized] public int mood, boarding;      // layered: somebody adds arms or aiming on top every frame; close: always full quality; mood: 0 calm, 1 lively, 2 angry, 3 sad; boarding: 1 walks to a car door, 2 is being moved in or out
    public bool Sitting => cur == "Sit"; public int Lod => lod; public Car InCar => car; Transform hips0; public Transform Bone0 => hips0 ? hips0 : hips0 = Find(transform, "hips");
    static bool Ground(Vector3 p, float up, float down, out Vector3 at, out Vector3 n) { if (Physics.Raycast(p + Vector3.up * up, Vector3.down, out var h, up + down, Game.GroundMask, QueryTriggerInteraction.Ignore)) { at = h.point; n = h.normal; return true; } at = p; n = Vector3.up; return false; }
    static bool Things(Vector3 p, float up, float down, out Vector3 at, out Vector3 n) { if (Physics.Raycast(p + Vector3.up * up, Vector3.down, out var h, up + down, 1 << Game.LCar | 1 << Game.LProp, QueryTriggerInteraction.Ignore)) { at = h.point; n = h.normal; return true; } at = p; n = Vector3.up; return false; }
    void Motion()
    {
        var lib = MotionLib.Of(alien ? 0 : variant); SkinnedMeshRenderer r0 = null; foreach (var r in bodyR) if (r) { r0 = r; break; } if (lib == null || !anim || !r0 || !r0.sharedMesh) return; model = anim.transform; for (int i = 0; i < MotionLib.B; i++) if (!(bones[i] = Find(model, MotionLib.BONES[i]))) return;
        if (custom != null) { customSkels.TryGetValue(custom, out var cs0); skels[5] = cs0; }      // one skeleton per model file: a fitted rig is not the stock one
        int k = custom != null ? 5 : alien ? 4 : variant; if (skels[k] == null) { var q = MotionSkel.Of(model, r0, bones, lib); bool turned = Quaternion.Angle(model.localRotation * q.toModel, Quaternion.identity) < 1; skels[k] = q; if (!q.ok || !turned) { q.ok = false; Debug.LogWarning($"[MOTION] the skeleton of {name} does not match the clips ({q.fit * 100:0.0} cm, {(turned ? "" : "turned")}): old animations"); } }
        if (custom != null) customSkels[custom] = skels[5];
        if (!skels[k].ok) return; sk = skels[k]; anim.playAutomatically = false; anim.Stop(); anim.clip = null; style = style ?? MotionStyle.Draw(female); mover = new Mover(lib, sk, style) { scl = model.localScale }; if (Mover.ground == null) { Mover.ground = Ground; Mover.things = Things; }
    }
    public float MotionScale => sk != null ? sk.ratio * model.localScale.y : 1;
    public void SetStyle(MotionStyle s) { style = s; if (mover != null) { mover.st = s; mover.Use(); } }
    // how fast this person walks when nobody is in a hurry
    public float Likes => mover != null ? Mathf.Clamp(style.Likes(mover.lib) * sk.ratio * model.localScale.y, .72f, 1.75f) : 1.3f;
    // which way the fingers and the palm of a hand look, in the hand bone's own axes
    public bool HandAxes(bool right, out Vector3 finger, out Vector3 palm)
    {
        finger = palm = Vector3.up; if (sk == null) return false; string e = right ? ".R" : ".L"; var b = bones[right ? MotionLib.HR : MotionLib.HL]; Transform o = Find(model, "wpn" + e), f = Find(model, "wpnf" + e), n = Find(model, "wpnn" + e); if (!o || !f || !n) return false;
        finger = b.InverseTransformDirection(f.position - o.position).normalized; palm = b.InverseTransformDirection(n.position - o.position).normalized; return true;
    }
    void Write()
    {
        var P = mover.P; for (int i = 1; i < MotionLib.B; i++) bones[i].localRotation = sk.A[i] * P[i] * sk.C[i]; var h = mover.H; bones[0].SetLocalPositionAndRotation(sk.hO + sk.hX * h.x + sk.hY * h.y + sk.hZ * h.z, sk.A[0] * P[0] * sk.C[0]);
    }
    void LateUpdate()
    {
        if (mover == null || !anim.enabled) return; float dt = Time.deltaTime; if (dt <= 0 && ticked) { Write(); return; } wait += dt;
        if (transform.parent != lastPar) { lastPar = transform.parent; car = lastPar ? lastPar.GetComponentInParent<Car>() : null; } var cam = Game.I ? Game.I.cam : null; float d2 = 0; if (cam) { float z = cam.fieldOfView / 60; d2 = (cam.transform.position - transform.position).sqrMagnitude * z * z; }
        if (close) lod = 0; else { lod = d2 < 15 * 15 ? 0 : d2 < 34 * 34 ? 1 : d2 < 70 * 70 ? 2 : 3; if (ticked && d2 > 12 * 12) { bool seen = false; foreach (var r in bodyR) if (r && r.isVisible) { seen = true; break; } if (!seen) lod = 4; } }
        // far away every second or fourth frame is enough; out of sight now and then, so that nobody is caught in an old pose
        turn++; int n = lod < 2 ? 1 : lod == 2 ? 2 : lod == 3 ? 4 : 12; if (ticked && n > 1 && turn % n != 0) { if (layered || lod < 4) Write(); return; }
        mover.near = lod == 0; mover.mid = lod < 2; mover.crouch = crouch; mover.carried = boarding == 0 ? car : boarding == 2; mover.noFeet = boarding == 2 || cur == "Sit" || cur == "GetUpBack" || cur == "GetUpFront" || cur == "Vault" || cur == "ClimbUp"; if (guardT > 0 && Time.time > guardT) { guardT = 0; if (Guarding) mover.StopLayer(0, .45f); } if (cur == "Sit" && car && car.driver == this) mover.steer = Mathf.MoveTowards(mover.steer, Mathf.Clamp(car.steer, -1, 1), wait * 3.5f); else mover.steer = 0; if (lod < 2) Speak(wait); else if (mover.look.HasValue && lod > 2) mover.look = null; ticked = true; mover.Tick(Mathf.Min(wait, .25f), transform.position, transform.rotation); wait = 0; Write();
    }
    // Hands and head move with what is said; people with their hands full only use the head.
    Mouth mouth; float mouthT, gestT, talkEnd; int lastG; Armed arms; BodyPose pose; public bool Speaking => mouth && mouth.enabled || Time.time < talkEnd; static readonly string[] CALM = { "TalkA1", "TalkA2", "TalkA4", "TalkA5", "TalkA6" }, LIVELY = { "TalkA3", "TalkB1", "TalkB2", "TalkB3", "TalkB4", "TalkB5" }, ANGRY = { "Angry1", "Angry2", "Angry3", "Angry4", "Angry5" };
    void Speak(float dt)
    {
        mouthT -= dt; if (mouthT <= 0) { mouthT = .3f; if (!mouth) mouth = GetComponent<Mouth>(); if (!arms) arms = GetComponent<Armed>(); if (!pose) pose = GetComponent<BodyPose>(); } gestT -= dt; bool aim = arms && arms.Busy; mover.aimed = aim; if (!Speaking) { gestT = Mathf.Min(gestT, .15f); return; } if (gestT > 0 || mover.Busy(0) || mover.Busy(1) || cur == "Cower" || !anim.enabled) return; bool full = aim || pose && pose.Weight > .2f && pose.Now != BodyPose.P.Chat || car || crouch, walk = GaitSpeed > .4f;
        var set = mood == 2 ? ANGRY : mood == 1 || Random.value < .22f && mood == 0 ? LIVELY : CALM; int i = Random.Range(0, set.Length); if (i == lastG) i = (i + 1) % set.Length; lastG = i; if (mood == 3) full |= Random.value < .6f; mover.Layered(0, set[i], full ? 4 : 0, .3f, .45f, Random.Range(.88f, 1.08f), false, Random.value < .5f, (full ? .85f : walk ? .6f : .95f) * style.talk); gestT = Random.Range(.2f, mood == 2 ? .5f : 1.6f);
    }
    // talks for a while without a recorded voice (a chat across the street)
    public void Talk(float seconds, int how = -1) { talkEnd = Mathf.Max(talkEnd, Time.time + seconds); if (how >= 0) mood = how; } public void Hush() { talkEnd = 0; if (mover != null && mover.Busy(0) && mover.LayerName(0).Length > 4 && (mover.LayerName(0).StartsWith("Talk") || mover.LayerName(0).StartsWith("Angry"))) mover.StopLayer(0, .4f); }
    public bool Gesture(string clip, int mask = 0, float fade = .25f, float gain = 1, bool mirror = false) => mover != null && mover.Layered(0, clip, mask, fade, .4f, 1, false, mirror, gain); public void EndGesture(float fade = .3f) { mover?.StopLayer(0, fade); } public bool Gesturing => mover != null && mover.Busy(0);
    // something the body does while the legs may go on walking: a punch, a kick, a flinch
    public bool Act(string clip, float rate = 1, float fadeIn = .07f, float fadeOut = .22f, bool mirror = false, float start = 0) => mover != null && mover.Layered(1, clip, 3, fadeIn, fadeOut, rate, false, mirror, 1, true, start); public bool Acting => mover != null && mover.Busy(1);
    // fists up and knees soft for a while
    float guardT; public void Guard(float seconds) { if (mover == null) return; if (mover.LayerName(0) != "Guard") mover.Layered(0, "Guard", 3, .12f, .4f, 1, true); guardT = Time.time + seconds; } public bool Guarding => mover != null && mover.LayerName(0) == "Guard";
    public void LookAt(Vector3? at, float w = 1) { if (mover == null) return; mover.look = at; mover.lookW = w; }
    public void Hit(Vector3 dir, float k, float up = .6f) => mover?.Hit(dir, k, up); public void Startle(float k) => mover?.Startle(k);
    public void JumpPrep() => mover?.JumpPrep(); public void Launch(bool running) => mover?.Launch(running); public void Landed(float impact) => mover?.Landed(impact); public void Air(bool grounded, float vy) { if (mover == null) return; mover.grounded = grounded; mover.vy = vy; } public bool Swim { set { if (mover != null) mover.swim = value; } }
    // where the heel and the ball of a foot are (the test measures sliding with it)
    public Vector3 Sole(int s, bool ball) { if (sk == null) { var o = Bone(s == 0 ? "foot.L" : "foot.R"); return o ? o.position : transform.position; } int b = s == 0 ? MotionLib.OL : MotionLib.OR; return bones[b].position + bones[b].rotation * (Quaternion.Inverse(sk.C[b]) * (ball ? sk.roll[s] : sk.heel[s])) * model.localScale.y; }
    public void Moved() => mover?.Teleported(); public float AnkleHeight => sk != null ? -sk.heel[0].y * model.localScale.y : .08f; public Vector3 SeatFoot(int side) => mover == null ? new Vector3(side == 0 ? -.15f : .15f, hipHeight - .45f, .5f) : Vector3.Scale(model.localScale, mover.Ankle(mover.lib.Find("SitRide"), 0, side));
    // the visitors share the human skeleton and clips; they are taller and built differently
    public static HumanBody CreateAlien(Vector3 pos, float yaw)
    {
        var G = Game.I; var model = Instantiate(G.alienModel ? G.alienModel : G.humans[0]); var go = new GameObject("Alien"); model.transform.SetParent(go.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0); go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); float s = 1.13f * Random.Range(.97f, 1.04f); model.transform.localScale = new Vector3(s, s, s);
        var h = go.AddComponent<HumanBody>(); h.variant = 0; h.alien = true; h.Init(Outfit.Soldier()); return h;
    }

    // somebody with a model of their own (same skeleton and clips as everybody else)
    public static HumanBody CreateCustom(string file, Vector3 pos, float yaw, string skin = null, bool shades = false)
    {
        var prefab = Resources.Load<GameObject>("People/" + file); if (!prefab) { Debug.LogWarning("[PEOPLE] no model People/" + file); return null; }
        var model = Instantiate(prefab); var go = new GameObject(file); model.transform.SetParent(go.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); if (!model.GetComponentInChildren<Animation>()) model.AddComponent<Animation>();
        var h = go.AddComponent<HumanBody>(); h.variant = 0; h.custom = file; h.customSkin = skin; h.customShades = shades; h.Init(Outfit.Random()); return h;
    }
    public static HumanBody Create(bool female, Outfit o, Vector3 pos, float yaw)
    {
        int v = o.style >= 0 && PeopleLook.Female(o.style) == female ? o.style : (female ? 2 : 0) + (Random.value < .5f ? 1 : 0);
        if (o.cop) v = female ? 2 : 0;
        var G = Game.I; var prefab = G.humans[v];
        var model = Instantiate(prefab); var go = new GameObject(female ? "Woman" : "Man");
        model.transform.SetParent(go.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
        if (o.pooled)
        {
            // everyone is a little different: height +-6 %, build from slim to heavy
            float hgt = Random.Range(.94f, 1.06f), build = Mathf.Lerp(.93f, 1.12f, Random.value * Random.value * .6f + Random.value * .4f);
            model.transform.localScale = new Vector3(hgt * build, hgt, hgt * build);
        }
        var h = go.AddComponent<HumanBody>(); h.female = female; h.variant = v; h.Init(o); return h;
    }

    void Init(Outfit o)
    {
        anim = GetComponentInChildren<Animation>();
        smrs = GetComponentsInChildren<SkinnedMeshRenderer>();
        Outfit look = o;
        PeopleLook.Gait(variant, out walkV, out runV); crouchV = PeopleLook.G(variant).crouch;
        if (custom != null) mat = PeopleLook.CustomMat(customSkin ?? custom); else if (alien) mat = PeopleLook.AlienMat(); else if (o.pooled) mat = PeopleLook.Pooled(variant, o.unit, out look);
        else { own = PeopleLook.Compose(variant, o, Gfx.Q >= 2 ? 4096 : 2048); mat = PeopleLook.MakeMaterial(variant, own); }
        hairMat = PeopleLook.HairMat(look.hair);
        var body = new SkinnedMeshRenderer[3]; var hair = new SkinnedMeshRenderer[3]; var acc = new List<Renderer>();
        bool glasses = custom != null && customShades;      // the old sunglasses are too crude for the new faces; a custom model brings its own
        bool helmet = custom == null && o.unit >= 2, vest = o.unit >= 2 || (o.unit == 1 && Random.value < .7f);
        bool cap = o.pooled && !female && !helmet && Random.value < (o.cop ? .6f : .22f);      // short-haired models only: long hair would be cut off under it
        bool pack = o.pooled && !o.cop && Random.value < .14f;
        if (cap || helmet || variant == 1) noCards = true;      // the crew cut reads better as a shell than as tiny strand cards
        foreach (var r in smrs)
        {
            if (alien && (r.name.StartsWith("Acc_") || r.name.StartsWith("HairCards"))) { r.enabled = false; continue; }
            if (r.name.StartsWith("Acc_"))
            {
                bool on = r.name == "Acc_Glasses" ? glasses : r.name == "Acc_Cap" ? cap : r.name == "Acc_Helmet" ? helmet : r.name == "Acc_Vest" ? vest : pack;
                r.enabled = on; r.updateWhenOffscreen = false; r.skinnedMotionVectors = false;
                if (on) { r.sharedMaterial = PeopleLook.AccMat(r.name, Random.Range(0, 6), o.unit); acc.Add(r); }
                continue;
            }
            if (!alien && r.name == "Human") r.sharedMesh = MouthRig.For(variant, r.sharedMesh);
            bool isHair = r.name.StartsWith("HairCards");
            r.sharedMaterial = isHair ? hairMat : mat; r.updateWhenOffscreen = false; r.shadowCastingMode = ShadowCastingMode.On; r.skinnedMotionVectors = false;
            int lod = r.name.EndsWith("_L2") ? 2 : r.name.EndsWith("_L1") ? 1 : 0;
            if (isHair) { hair[lod] = r; hairR.Add(r); } else body[lod] = bodyR[lod] = r;
        }
        if (body[0] && body[1] && body[2])
        {
            Renderer[] Set(int i) { var l = new List<Renderer> { body[i] }; if (hair[i]) l.Add(hair[i]); if (i < 2) l.AddRange(acc); return l.ToArray(); }
            var lg = gameObject.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(.2f, Set(0)), new LOD(.055f, Set(1)), new LOD(.005f, Set(2)) });
            lg.RecalculateBounds();
        }
        ApplyGfx(); all.Add(this);
        if (anim)
        {
            foreach (AnimationState st in anim)
            {
                string sn = st.name.Substring(st.name.LastIndexOf('|') + 1); foreach (var c in CLIPS) if (sn == c) map[c] = st.name;
                st.wrapMode = WrapMode.Loop;
            }
            anim.cullingType = AnimationCullingType.BasedOnRenderers;
        }
        style = o.unit > 0 || o.cop ? MotionStyle.Officer() : null; Motion(); if (mover != null) { cur = "Idle"; mover.near = false; mover.Tick(0, transform.position, transform.rotation); Write(); } else { Play("Idle", 0); if (anim) anim.Sample(); }      // the file's own pose can be any clip's: measure the hips standing
        var hips = Find(transform, "hips"); if (mover != null) hipHeight = sk.off[0].y * model.localScale.y; else if (hips) hipHeight = transform.InverseTransformPoint(hips.position).y; if (mover != null) return;
        if (!alien) Planted.On(this); if (anim) { foreach (AnimationState st in anim) st.enabled = false; cur = null; Play("Idle", 0); }
        if (anim && map.TryGetValue("Idle", out var idle)) anim[idle].time = Random.Range(0f, anim[idle].length);
    }

    public static Transform Find(Transform t, string n)
    {
        if (t.name == n) return t;
        for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), n); if (r) return r; }
        return null;
    }


    // somebody else's skin on this skeleton (the bones are found by name): the monkey suit. Wear(null) puts the old one back.
    Mesh[] wornMesh; Transform[][] wornBones; Transform[] wornRoot; Material wornMat; public string Worn { get; private set; }
    public bool Wear(string file, string skin = null)
    {
        if (file == Worn) return true;
        if (file == null)
        {
            if (wornMesh == null) return true; for (int i = 0; i < 3; i++) { var r = bodyR[i]; if (!r) continue; r.sharedMesh = wornMesh[i]; r.bones = wornBones[i]; r.rootBone = wornRoot[i]; r.sharedMaterial = wornMat; }
            mat = wornMat; Worn = null; noCards = wornCards; ApplyGfx(); foreach (var r in smrs) if (r && r.name.StartsWith("Acc_") && wornAcc.Contains(r)) r.enabled = true; wornAcc.Clear(); return true;
        }
        var prefab = Resources.Load<GameObject>("People/" + file); if (!prefab) return false; var src = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if (wornMesh == null) { wornMesh = new Mesh[3]; wornBones = new Transform[3][]; wornRoot = new Transform[3]; for (int i = 0; i < 3; i++) if (bodyR[i]) { wornMesh[i] = bodyR[i].sharedMesh; wornBones[i] = bodyR[i].bones; wornRoot[i] = bodyR[i].rootBone; } wornMat = mat; wornCards = noCards; }
        var m = PeopleLook.CustomMat(skin ?? file); var root = anim ? anim.transform : transform;
        for (int i = 0; i < 3; i++)
        {
            var r = bodyR[i]; if (!r) continue; SkinnedMeshRenderer f = null;
            foreach (var x in src) { if (x.name.StartsWith("Acc_")) continue; int l = x.name.EndsWith("_L2") ? 2 : x.name.EndsWith("_L1") ? 1 : 0; if (l == i) { f = x; break; } }
            if (!f) continue; var bs = new Transform[f.bones.Length]; for (int b = 0; b < bs.Length; b++) { bs[b] = f.bones[b] ? Find(root, f.bones[b].name) : null; if (!bs[b]) bs[b] = r.rootBone; }
            r.sharedMesh = f.sharedMesh; r.bones = bs; if (f.rootBone) r.rootBone = Find(root, f.rootBone.name) ?? r.rootBone; r.sharedMaterial = m;
        }
        mat = m; Worn = file; noCards = true; ApplyGfx(); foreach (var r in smrs) if (r && r.name.StartsWith("Acc_") && r.enabled) { r.enabled = false; wornAcc.Add(r); }
        return true;
    }
    bool wornCards; readonly List<Renderer> wornAcc = new List<Renderer>();
    bool noCards; public void NoHair() { noCards = true; ApplyGfx(); }
    public void ApplyGfx() { foreach (var r in hairR) if (r) r.enabled = Gfx.HairCards && visible && !noCards; }
    public static void ApplyGfxAll() { foreach (var h in all) if (h) h.ApplyGfx(); }
    public void SetOutfit(Outfit o)
    {
        o.pooled = false;
        hairMat = PeopleLook.HairMat(o.hair); foreach (var r in hairR) if (r) r.sharedMaterial = hairMat;
        if (own) PeopleLook.Compose(variant, o, own.width, own);
        else { own = PeopleLook.Compose(variant, o, Gfx.Q >= 2 ? 4096 : 2048); mat = PeopleLook.MakeMaterial(variant, own); foreach (var r in smrs) if (!r.name.StartsWith("HairCards")) r.sharedMaterial = mat; }
    }
    public void Play(string c, float fade = .2f)
    {
        if (cur == c || !anim) return; if (mover != null) { if (c == "Walk" || c == "Run") return; cur = c; if (c == "Idle") { mover.Stand(fade); return; } var k = mover.lib.Find(c == "Sit" ? SeatClip() : c); if (k != null) mover.PlayClip(k, fade, true); return; }
        cur = c; if (!map.TryGetValue(c, out var n)) return;
        if (fade <= 0) anim.Play(n); else anim.CrossFade(n, fade);
    }
    // hands on the wheel, or on the lap
    string SeatClip() { var c = transform.parent ? transform.parent.GetComponentInParent<Car>() : null; if (!c && boarding == 2) return "SitRide"; return c && c.driver == this ? "SitDrive" : c ? "SitRide" : "Sit"; }
    public string Current => cur; public float BodyScale => anim ? anim.transform.lossyScale.y : 1;
    // puts the body into one moment of the old idle clip (0..1), used once to measure it
    public bool SampleIdle(float k) { if (mover != null || !anim || !map.TryGetValue("Idle", out var n)) return false; foreach (AnimationState st in anim) { st.enabled = st.name == n; st.weight = st.enabled ? 1 : 0; } anim[n].normalizedTime = k; anim.Sample(); return true; }
    public float GaitSpeed { get; private set; }
    // how fast the body is meant to move: straight ahead (negative: backwards), or in its own directions (x right, y forward). The legs follow
    // what the body really does.
    public void Locomote(float speed) { if (mover != null) Locomote(new Vector2(0, speed)); else LocomoteOld(speed); }
    public void Locomote(Vector2 v)
    {
        if (boarding == 2) return; if (mover == null) { LocomoteOld(v.magnitude * (v.y < -.2f * v.magnitude ? -1 : 1)); return; } float a = v.magnitude; GaitSpeed = a; cur = crouch ? a < .2f ? "CrouchIdle" : "CrouchWalk" : a < .25f ? "Idle" : a < 2.15f ? "Walk" : "Run"; mover.Go(v);
    }
    void LocomoteOld(float speed)
    {
        GaitSpeed = Mathf.Abs(speed);
        // clip rate = speed / (native speed x body size), so the feet stay planted; negative = walking backwards
        float a = Mathf.Abs(speed), sc = anim ? Mathf.Max(.5f, anim.transform.lossyScale.y) : 1, sg = speed < 0 ? -1 : 1;
        if (crouch) { if (a < .2f) Play("CrouchIdle", .25f); else { Play("CrouchWalk", .25f); if (map.TryGetValue("CrouchWalk", out var cw)) anim[cw].speed = sg * Mathf.Clamp(a / (crouchV * sc), .5f, 2.2f); } return; }
        if (a < .25f) Play("Idle", .3f);
        else if (a < 2.15f) { Play("Walk"); if (map.TryGetValue("Walk", out var w)) anim[w].speed = sg * Mathf.Clamp(a / (walkV * sc), .5f, 2.4f); }
        else { Play("Run"); if (map.TryGetValue("Run", out var r)) anim[r].speed = sg * Mathf.Clamp(a / (runV * sc), .62f, 1.85f); }
    }
    // once: a blow goes on top of whatever the legs do, getting up takes the whole body and stays on its last frame
    public void PlayOnce(string c, float fade = 0)
    {
        if (mover != null) { if (c == "PunchR" || c == "PunchL") { Act(c, 1, Mathf.Max(.05f, fade)); return; } var k = mover.lib.Find(c); if (k == null) return; cur = c; mover.Teleported(); mover.PlayClip(k, fade, true, true); return; }
        cur = c; if (map.TryGetValue(c, out var n)) { anim[n].wrapMode = WrapMode.ClampForever; anim[n].time = 0; anim[n].speed = 1; if (fade > 0) anim.CrossFade(n, fade); else { anim.Stop(); anim.Play(n); } }
    }
    public float ClipLength(string c) => mover != null ? mover.lib.Find(c)?.len ?? 0 : map.TryGetValue(c, out var n) ? anim[n].length : 0; public bool Has(string c) => mover != null ? mover.lib.Find(c) != null : map.ContainsKey(c);
    public void SetOffscreen(bool on) { foreach (var r in smrs) if (r) r.updateWhenOffscreen = on; }
    // ------------------------------------------------------------------ body-part hit test for bullets: limbs as capsules
    struct Limb { public Transform a, b; public float r, mult; }
    Limb[] limbs;
    void BuildLimbs()
    {
        Limb L(string a, string b, float r, float m) => new Limb { a = Find(transform, a), b = b != null ? Find(transform, b) : null, r = r, mult = m };
        limbs = new[] { L("head", null, .115f, 4f), L("neck", "head", .065f, 2.2f), L("chest", "neck", .165f, 1.15f), L("hips", "chest", .15f, 1f), L("upperarm.L", "forearm.L", .058f, .55f), L("upperarm.R", "forearm.R", .058f, .55f),
                        L("forearm.L", "hand.L", .05f, .5f), L("forearm.R", "hand.R", .05f, .5f), L("thigh.L", "shin.L", .09f, .7f), L("thigh.R", "shin.R", .09f, .7f), L("shin.L", "foot.L", .062f, .55f), L("shin.R", "foot.R", .062f, .55f) };
    }
    public bool HitTest(Vector3 o, Vector3 d, float range, out Transform bone, out Vector3 pt, out float mult)
    {
        if (limbs == null) BuildLimbs(); bone = null; pt = o; mult = 1; float best = range;
        foreach (var l in limbs)
        {
            if (!l.a) continue; Vector3 p = l.a.position, q = l.b ? l.b.position : p + (p - (Find2("neck") ?? l.a).position).normalized * .1f;
            // closest approach of the ray to the segment
            Vector3 u = q - p, w = o - p; float uu = Vector3.Dot(u, u), ud = Vector3.Dot(u, d), uw = Vector3.Dot(u, w), dw = Vector3.Dot(d, w), den = uu - ud * ud;
            float s = den > 1e-6f ? Mathf.Clamp01((uw - ud * dw) / den) : 0, t = s * ud - dw; if (t < 0) continue;
            float dist = Vector3.Distance(p + u * s, o + d * t); if (dist > l.r) continue; float tt = t - Mathf.Sqrt(l.r * l.r - dist * dist) * .8f;
            if (tt < best) { best = tt; bone = l.a; mult = l.mult; pt = o + d * tt; }
        }
        return bone;
    }
    Transform neckT; Transform Find2(string n) { if (!neckT) neckT = Find(transform, n); return neckT; }
    public Transform Bone(string n) => Find(transform, n);
    public void Slump() { layered = true; if (!GetComponent<Slumped>()) gameObject.AddComponent<Slumped>(); }
    public void SetShadows(bool on) { foreach (var r in smrs) if (r) r.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off; }
    public void SetVisible(bool on) { visible = on; foreach (var r in smrs) if (r && !r.name.StartsWith("Acc_")) r.enabled = on; ApplyGfx(); }
    void OnDestroy() { all.Remove(this); if (own) { own.Release(); Destroy(own); if (mat) Destroy(mat); } }
}

// A dead driver: slumped over the wheel.
public class Slumped : MonoBehaviour
{
    Transform spine, chest, neck; float w; void Start() { spine = HumanBody.Find(transform, "spine"); chest = HumanBody.Find(transform, "chest"); neck = HumanBody.Find(transform, "neck"); }
    void LateUpdate()
    {
        w = Mathf.MoveTowards(w, 1, Time.deltaTime * 2.5f); var r = transform.right;
        if (spine) spine.rotation = Quaternion.AngleAxis(20 * w, r) * spine.rotation; if (chest) chest.rotation = Quaternion.AngleAxis(16 * w, r) * Quaternion.AngleAxis(9 * w, transform.forward) * chest.rotation; if (neck) neck.rotation = Quaternion.AngleAxis(38 * w, r) * Quaternion.AngleAxis(14 * w, transform.forward) * neck.rotation;
    }
}
