using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Pictures for the shop: the real car or gun on a little stage far below the city, seen once by a small camera of its own. One picture a
// frame, only when a page asks for it; the last few dozen are kept.
public static class StorePics
{
    const int PW = 384, PH = 232, KEEP = 64; public static readonly Color BACK = PhoneUI.Hex("1b1610"); public static int Made { get; private set; } class Pic { public Texture2D tex; public float used; }
    static readonly Dictionary<string, Pic> pics = new Dictionary<string, Pic>(); static readonly Dictionary<string, string> last = new Dictionary<string, string>(); static readonly List<(string key, Func<Texture2D> make)> want = new List<(string, Func<Texture2D>)>(); static Game G => Game.I;
    static GameObject stage, floor; static Camera cam; static readonly Light[] lights = new Light[3]; static RenderTexture rt; static Material backMat, shadowMat; static readonly Texture2D[] walls = new Texture2D[3]; static readonly Color[] EDGE = { BACK, PhoneUI.Hex("05080a"), PhoneUI.Hex("10151d") }, MIDDLE = { PhoneUI.Hex("a8875a"), PhoneUI.Hex("2c7f75"), PhoneUI.Hex("6f89a8") }; static int theme; static GameObject back; static StoreLens lens; static Car actor;

    public static Texture2D Car(CarType t, Color c) => Ask(t.ToString(), t + ColorUtility.ToHtmlStringRGB(c), () => ShootCar(t, c));
    public static Texture2D Gun(Gun g) => Ask("gun" + g, "gun" + g, () => ShootGun(g));
    public static Texture2D Ware(Market.Ware w) => Ask("w" + w.key, "w" + w.key, () => ShootModel(w.Model, 1, w.arm != null ? 72 : 28, w.arm != null ? 12 : 16));
    public static Texture2D ArmsGun(Gun g) => Ask("arms" + g, "arms" + g, () => ShootModel(t => Arsenal.Of(g) != null ? Arsenal.Model(g, t) : Combat.Model(Combat.Def(g).model, t), 2, 72, 12)); public static Texture2D Armor(string id) => Ask("armor" + id, "armor" + id, () => ShootModel(t => MarketProps.ArmorModel(id, t), 2, 28, 14));
    public static Texture2D Thing(string id) => Ask("wo." + id, "wo." + id, () => ShootModel(t => MarketProps.OddModel(id, t), 1, 28, 16));
    public static Texture2D House(Home h) => h.picture;      // homes take their own
    // the picture, or the last one of the same kind until it is ready
    static Texture2D Ask(string kind, string key, Func<Texture2D> make)
    {
        if (pics.TryGetValue(key, out var p)) { p.used = Time.unscaledTime; last[kind] = key; return p.tex; } if (!want.Exists(w => w.key == key)) { want.Add((key, make)); if (want.Count > 24) want.RemoveAt(0); } if (!lens) lens = new GameObject("Store pictures").AddComponent<StoreLens>(); return last.TryGetValue(kind, out var l) && pics.TryGetValue(l, out p) ? p.tex : null;
    }
    static void Free(Pic p) { if (p.tex) Object.Destroy(p.tex); }
    public static int Waiting => want.Count;
    public static void Frame()
    {
        if (!Phone.IsOpen && !OddWheel.Open) { want.Clear(); if (actor) { Object.Destroy(actor.gameObject); actor = null; } return; } if (want.Count == 0 || !G || !G.started || !G.cam) return; var (key, make) = want[want.Count - 1]; want.RemoveAt(want.Count - 1); Texture2D t = null; try { t = make(); } catch (Exception x) { Debug.LogException(x); } pics[key] = new Pic { tex = t, used = Time.unscaledTime }; Made++;
        while (pics.Count > KEEP) { string o = null; float u = 1e9f; foreach (var k in pics) if (k.Value.used < u && k.Key != key) { u = k.Value.used; o = k.Key; } if (o == null) break; Free(pics[o]); pics.Remove(o); }
    }

    // ------------------------------------------------------------------ the stage
    static void Build()
    {
        if (stage) return; stage = new GameObject("Store stage"); stage.transform.position = new Vector3(0, -1600, 0); cam = new GameObject("Store camera").AddComponent<Camera>(); cam.transform.SetParent(stage.transform, false); cam.enabled = false; cam.cullingMask = 1 << World.MapLayer; cam.allowMSAA = true; cam.allowHDR = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = BACK; cam.aspect = PW / (float)PH; var md = cam.GetUniversalAdditionalCameraData(); md.renderPostProcessing = false; md.renderShadows = false; for (int i = 0; i < 3; i++) { var l = new GameObject("light").AddComponent<Light>(); l.transform.SetParent(stage.transform, false); l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false; lights[i] = l; }
        // a warm glow on the wall behind, and a soft shadow on the ground
        const int N = 64; var sh = new Color32[N * N]; for (int th = 0; th < 3; th++) { var px = new Color32[N * N]; Color a = MIDDLE[th], b = EDGE[th]; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, q = Mathf.Sqrt(u * u + v * v); px[y * N + x] = Color.Lerp(a, b, Mathf.SmoothStep(0, 1, Mathf.Clamp01(q * 1.02f))); float k = Mathf.Clamp01(1 - q); sh[y * N + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.SmoothStep(0, 1, k))); } walls[th] = Mats.Tex(N, N, px, false, false); }
        backMat = Mats.Unlit(Color.white); shadowMat = new Material(G.tPartAlpha); shadowMat.SetTexture("_BaseMap", Mats.Tex(N, N, sh, false, false)); shadowMat.SetColor("_BaseColor", new Color(0, 0, 0, .72f)); var m = new MB(); m.Quad(new Vector3(-1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0), new Vector3(1, -1, 0)); back = m.Build("wall", backMat, stage.transform, false); var f = new MB(); f.Quad(new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1)); floor = f.Build("shadow", shadowMat, stage.transform, false); Game.SetLayer(back, World.MapLayer); Game.SetLayer(floor, World.MapLayer); back.SetActive(false); floor.SetActive(false);
    }
    static Texture2D Render()
    {
        if (!rt) rt = new RenderTexture(PW, PH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Store picture", antiAliasing = 1 }; int aa = 1; if ((QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) is UniversalRenderPipelineAsset urp) aa = Mathf.Clamp(urp.msaaSampleCount, 1, 4); if (rt.antiAliasing != aa) { rt.Release(); rt.antiAliasing = aa; }
        var req = new RenderPipeline.StandardRequest { destination = rt }; if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        var act = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(PW, PH, TextureFormat.RGB24, 4, false) { name = "Store picture", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; tex.ReadPixels(new Rect(0, 0, PW, PH), 0, 0, false); tex.Apply(true, !Gfx.testing); RenderTexture.active = act; return tex;
    }
    // something on the stage: the camera steps back until all of it is in the picture
    static Texture2D Shoot(GameObject go, float yaw, float pitch, float fill)
    {
        cam.backgroundColor = EDGE[theme]; backMat.SetTexture("_BaseMap", walls[theme]); Game.SetLayer(go, World.MapLayer); bool first = true; var b = new Bounds(); foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { if (!r.enabled || r.name.EndsWith("_L1")) continue; if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); } if (first) return null;
        var dir = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(-pitch, 0, 0) * Vector3.forward; cam.fieldOfView = 24; var rot = Quaternion.LookRotation(-dir); Vector3 rx = rot * Vector3.right, ry = rot * Vector3.up, rz = rot * Vector3.forward; float tv = Mathf.Tan(12 * Mathf.Deg2Rad) * fill, th = tv * PW / PH, dist = .1f;
        for (int k = 0; k < 8; k++) { var p = Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1)); float z = Vector3.Dot(p, rz); dist = Mathf.Max(dist, Mathf.Max(Mathf.Abs(Vector3.Dot(p, rx)) / th - z, Mathf.Abs(Vector3.Dot(p, ry)) / tv - z)); }
        float R = b.extents.magnitude; cam.transform.SetPositionAndRotation(b.center + dir * dist, rot); cam.nearClipPlane = Mathf.Max(.02f, dist - R * 2); cam.farClipPlane = dist + R * 8;
        (Vector3 d, Color c, float i)[] L = { (dir * .55f + rx * .75f + Vector3.up * .95f, new Color(1, .95f, .86f), 1.15f), (dir * .75f - rx * .95f + Vector3.up * .35f, new Color(.74f, .84f, 1), .62f), (-dir * .8f - rx * .35f + Vector3.up * 1.0f, new Color(1, .86f, .66f), 1.35f) }; for (int i = 0; i < 3; i++) { float d = R * 2.1f; lights[i].transform.position = b.center + L[i].d.normalized * d; lights[i].range = d * 3.2f; lights[i].color = L[i].c; lights[i].intensity = L[i].i * d * d * (theme == 1 ? 1.75f : theme == 2 ? 1.35f : 1); lights[i].enabled = true; }
        float bw = dist + R * 3; back.transform.SetPositionAndRotation(cam.transform.position + rz * bw + ry * (bw * Mathf.Tan(12 * Mathf.Deg2Rad) * .12f), rot); back.transform.localScale = new Vector3(bw * Mathf.Tan(12 * Mathf.Deg2Rad) * PW / PH * 1.25f, bw * Mathf.Tan(12 * Mathf.Deg2Rad) * 1.35f, 1); back.SetActive(true); floor.transform.position = new Vector3(b.center.x, b.min.y + .01f, b.center.z); floor.transform.localScale = new Vector3(b.extents.x * 1.35f, 1, b.extents.z * 1.22f); floor.SetActive(pitch < 60);
        bool sun = G.sun && G.sun.enabled; if (sun) G.sun.enabled = false; Texture2D t = null; try { t = Render(); } finally { if (sun) G.sun.enabled = true; foreach (var l in lights) l.enabled = false; back.SetActive(false); floor.SetActive(false); } return t;
    }
    // anything that can be built on the spot; theme: whose shop it is
    static Texture2D ShootModel(Func<Transform, GameObject> make, int th, float yaw, float pitch) { Build(); theme = th; var go = make(stage.transform); if (!go) return null; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; try { return Shoot(go, yaw, pitch, .82f); } finally { Object.Destroy(go); theme = 0; } }
    static Texture2D ShootCar(CarType t, Color c)
    {
        Build(); if (actor && actor.type != t) { Object.Destroy(actor.gameObject); actor = null; } if (actor) { actor.gameObject.SetActive(true); actor.SetPaint(c); } else { actor = global::Car.Spawn(t, stage.transform.position, 0, c); global::Car.all.Remove(actor); actor.rb.isKinematic = true; } try { return Shoot(actor.gameObject, 38, 11, .95f); } finally { actor.gameObject.SetActive(false); }
    }
    static Texture2D ShootGun(Gun g)
    {
        Build(); var go = Combat.Model(Combat.Def(g).model, stage.transform); if (!go) return null; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; try { return Shoot(go, 72, 12, .84f); } finally { Object.Destroy(go); }
    }
}
// after everybody has moved, like the phone's camera
[DefaultExecutionOrder(210)] public class StoreLens : MonoBehaviour { void LateUpdate() { StorePics.Frame(); } }
