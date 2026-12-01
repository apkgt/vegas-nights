using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// The camera app: you see through the phone (mouse looks, wheel or Page Up / Down zooms), Enter or a click takes a real picture
// of 960 x 1280, F is the flash, Tab or left / right turns it round for a selfie. Also keeps the photos and works out what is on them.
public static class PhoneCam
{
    public const int PW = 960, PH = 1280, KEEP = 24; const float FRAME = .80f, ARM = .52f;
    public static readonly List<PhotoInfo> photos = new List<PhotoInfo>(); public static bool On { get; private set; } public static bool selfie, flash; public static float Age { get; private set; } public static float ZoomNow => zoom;
    static float zoom = 1, zoomTo = 1, cool, blink, fly, said, tagT, squeezeT; static bool owned; static Vector3 setPos, setLook; static Canvas hud; static PhotoInfo pending, flying; static RenderTexture rt; static Light lamp; static readonly List<(Vector3 p, float t)> booms = new List<(Vector3, float)>(); static readonly List<Texture2D> squeeze = new List<Texture2D>(); static Game G => Game.I;

    public static void Reset() { if (On) Exit(); pending = null; booms.Clear(); squeeze.Clear(); if (folder != Folder) { photos.Clear(); read = false; old.Clear(); folder = Folder; } }
    public static void OnBus(string e, object a) { if (e == "boom" && a is Vector3 p) { booms.Add((p, Time.time)); if (booms.Count > 12) booms.RemoveAt(0); } }
    public static void Watch(float dt) { if (cool > 0) cool -= dt; squeezeT -= dt; if (squeezeT <= 0 && squeeze.Count > 0 && !On) { squeezeT = 1.5f; var t = squeeze[0]; squeeze.RemoveAt(0); if (t && t.isReadable && SystemInfo.SupportsTextureFormat(TextureFormat.DXT1)) try { t.Compress(false); t.Apply(false, true); } catch (Exception x) { Debug.LogException(x); } } }

    // ------------------------------------------------------------------ looking through it
    public static void Start()
    {
        if (On || !G || !G.rig || !Phone.IsOpen) return; On = true; selfie = flash = false; if (G.night > .75f) flash = true; zoom = zoomTo = 1; zoomShown = 0; Age = cool = blink = fly = said = tagT = 0; owned = false; hud = G.hud.GetComponent<Canvas>(); if (hud) hud.enabled = false; Build(); root.gameObject.SetActive(true); Labels(); PhoneBody.Hide(true); G.rig.pitch = Mathf.Clamp(G.rig.pitch - 8, -25, 25); Phone.Beep(PhoneArt.Pop, .3f, .9f);
    }
    public static void Exit()
    {
        if (!On) return; On = false; PhoneBody.Hide(false); if (owned && G && G.rig) { G.rig.overrideOn = false; G.rig.pitch = Mathf.Clamp(G.rig.pitch, -30, 40); } owned = false; if (hud) hud.enabled = true; if (root) root.gameObject.SetActive(false); PhoneUI.Dirty(); PhoneUI.StatusSoon();
    }
    public static void Zoom(float f) { if (!On) return; zoomTo = Mathf.Clamp(zoomTo * f, 1, selfie ? 2 : 6); }
    public static void Press(Key k)
    {
        switch (k)
        {
            case Key.Enter: if (cool <= 0) { cool = .55f; Shoot(); } break; case Key.Backspace: case Key.P: Exit(); if (k == Key.P) Phone.Home(); break;
            case Key.PageUp: case Key.UpArrow: Zoom(1.25f); break; case Key.PageDown: case Key.DownArrow: Zoom(.8f); break; case Key.F: flash = !flash; Phone.Tap(); Labels(); break;
            case Key.Tab: case Key.LeftArrow: case Key.RightArrow: selfie = !selfie; zoomTo = 1; Phone.Tap(); Labels(); PhoneBody.Hide(!selfie); Age = Mathf.Min(Age, .3f); break;
        }
    }
    static Vector3 Forward(float pitchK = 1) => Quaternion.Euler(G.rig.pitch * pitchK, G.rig.yaw, 0) * Vector3.forward;
    // where the lens is: at your eyes, out of the car window, or at the end of your arm
    static void Eye(out Vector3 pos, out Vector3 dir)
    {
        var p = G.player; var f = Forward(); if (p.InCar)
        {
            var c = p.car; var s = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); float side = p.Passenger ? -Mathf.Sign(s.x) : Mathf.Sign(s.x); if (c.tracked) { pos = c.transform.position + Vector3.up * 3.1f; dir = f; return; }
            if (selfie) { var hd = c.transform.TransformPoint(new Vector3(p.Passenger ? -s.x : s.x, s.y + .66f, s.z)); var q = Quaternion.Euler(G.rig.pitch * .4f, c.transform.eulerAngles.y + Mathf.Clamp(Mathf.DeltaAngle(c.transform.eulerAngles.y, G.rig.yaw), -35, 35), 0) * Vector3.forward; pos = hd + q * .50f + Vector3.up * .05f; dir = (hd - pos).normalized; return; }
            pos = c.transform.TransformPoint(new Vector3(side * (c.halfWidth + .16f), s.y + .68f, s.z + .25f)); dir = f; return;
        }
        var b = p.transform.position; if (selfie)
        {
            var hd = PhoneBody.Head; f = Forward(.55f); float d = ARM * PhoneBody.Scale; if (Physics.SphereCast(hd, .08f, f, out var h, d + .1f, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) d = Mathf.Max(.30f, h.distance - .08f); pos = hd + f * d + Vector3.up * .07f; dir = (hd + Vector3.up * .055f - pos).normalized; return;
        }
        float bob = Mathf.Sin(Time.time * 9) * Mathf.Min(p.Speed, 4) * .006f; crouch = Mathf.MoveTowards(crouch, p.crouching ? 1 : 0, Time.deltaTime * 4); pos = b + Vector3.up * (Mathf.Lerp(1.63f, 1.12f, crouch) + bob) + Quaternion.Euler(0, G.rig.yaw, 0) * Vector3.forward * .14f; float t = Time.time, k = .12f / zoom; dir = Quaternion.Euler(G.rig.pitch + (Mathf.PerlinNoise(t * .7f, 1) - .5f) * k * 3, G.rig.yaw + (Mathf.PerlinNoise(3, t * .7f) - .5f) * k * 3, 0) * Vector3.forward;
    }
    static float crouch;
    public static float Fov => 2 * Mathf.Atan(Mathf.Tan((selfie ? 33 : 30) * Mathf.Deg2Rad) / zoom) * Mathf.Rad2Deg; static float PhotoFov(float f) => 2 * Mathf.Atan(Mathf.Tan(f * .5f * Mathf.Deg2Rad) * FRAME) * Mathf.Rad2Deg;
    // before the camera rig moves
    public static void Early()
    {
        if (!On) return; var r = G.rig; if (owned && r.overrideOn && (r.ovPos != setPos || r.ovLook != setLook)) { owned = false; Exit(); return; }      // a story scene took the camera
        float dt = Time.unscaledDeltaTime; Age += dt; zoom = Mathf.Lerp(zoom, zoomTo, 1 - Mathf.Exp(-dt * 12)); var m = Mouse.current; if (m != null && G.MouseFree && !G.menu && !G.paused) { var d = m.delta.ReadValue() * (r.sensitivity * Options.Mouse * Mathf.Lerp(1, .85f, zoom > 1 ? 1 : 0) / Mathf.Max(1, zoom * .9f)); if (d.sqrMagnitude > 1e-5f) { r.yaw += d.x; r.pitch = Mathf.Clamp(r.pitch - d.y * .85f * (selfie ? -1 : 1), selfie ? -40 : -75, selfie ? 40 : 70); } }
        if (!G.player.InCar && !G.player.IsDown) G.player.FaceTo(G.player.transform.position + Quaternion.Euler(0, r.yaw, 0) * Vector3.forward * 3, dt * 5); Eye(out var pos, out var dir); setPos = pos; setLook = pos + dir * 8; r.overrideOn = true; r.ovPos = setPos; r.ovLook = setLook; owned = true;
    }
    public static void Late() { if (On && G.cam) G.cam.fieldOfView = Fov; }

    // ------------------------------------------------------------------ taking the picture (at the end of the frame, when everything stands where it will be drawn)
    public static PhotoInfo Shoot() { if (pending == null) pending = new PhotoInfo { selfie = On && selfie }; return pending; }
    public static void Develop()
    {
        if (pending == null || !G || !G.cam) return; var info = pending; pending = null; var cam = G.cam; float fov0 = cam.fieldOfView, fov = PhotoFov(On ? Fov : 60); bool light = On && flash && G.night > .12f;
        if (!rt) rt = new RenderTexture(PW, PH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Photo", antiAliasing = 1 }; int aa = 1; if ((QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) is UniversalRenderPipelineAsset urp) aa = Mathf.Clamp(urp.msaaSampleCount, 1, 4); if (rt.antiAliasing != aa) { rt.Release(); rt.antiAliasing = aa; }
        if (light)
        {
            if (!lamp) { lamp = new GameObject("Phone flash").AddComponent<Light>(); lamp.type = LightType.Spot; lamp.spotAngle = 105; lamp.innerSpotAngle = 60; lamp.range = 26; lamp.color = new Color(1, .97f, .92f); lamp.shadows = LightShadows.None; }
            float d = Physics.Raycast(cam.transform.position, cam.transform.forward, out var h, 9, Game.GroundMask | 1 << Game.LCar | 1 << Game.LPed, QueryTriggerInteraction.Collide) ? h.distance : 9; if (info.selfie) d = .7f; foreach (var p in Ped.all) if (p) { var v = p.transform.position + Vector3.up * 1.3f - cam.transform.position; float q = v.magnitude; if (q < d && q > .5f && Vector3.Angle(v, cam.transform.forward) < fov * .5f) d = q; }
            lamp.intensity = Mathf.Clamp(d * d * 1.25f, .5f, 60); lamp.transform.SetPositionAndRotation(cam.transform.position + cam.transform.up * .04f, cam.transform.rotation); lamp.enabled = true;
        }
        MotionBlur mb = null; bool mb0 = false; if (G.volume && G.volume.profile && G.volume.profile.TryGet(out mb)) { mb0 = mb.active; mb.active = false; }
        try
        {
            cam.fieldOfView = fov; cam.aspect = PW / (float)PH; var req = new RenderPipeline.StandardRequest { destination = rt }; if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req); else { var t0 = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = t0; }
            var act = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(PW, PH, TextureFormat.RGB24, 5, false) { name = "Photo", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; tex.ReadPixels(new Rect(0, 0, PW, PH), 0, 0, false); tex.Apply(true, false); RenderTexture.active = act; info.tex = tex;
        }
        catch (Exception x) { Debug.LogException(x); }
        cam.fieldOfView = fov0; cam.ResetAspect(); if (mb) mb.active = mb0; if (lamp) lamp.enabled = false; if (!info.tex) return;
        info.pos = G.PlayerPos; string st = World.Location(info.pos, out var dist); info.place = string.IsNullOrEmpty(st) ? dist : st + ", " + dist; if (info.selfie) info.subjects.Add("selfie"); Find(info.subjects, cam.transform.position, cam.transform.rotation, fov, PW / (float)PH, 8); Store(info); photos.Insert(0, info); squeeze.Add(info.tex);
        while (photos.Count > KEEP) { var o = photos[photos.Count - 1]; photos.RemoveAt(photos.Count - 1); Free(o); } SaveIndex(); Phone.Beep(PhoneArt.Shutter, .75f); if (On) { blink = 1; flying = info; fly = 0; said = 2.6f; tagT = .1f; Labels(); } Bus.Emit("photo", info);
    }
    static void Free(PhotoInfo p) { if (!p.tex) return; foreach (var q in Feed.posts) if (q.photo == p.tex) return; foreach (var c in Contacts.all) foreach (var m in c.messages) if (m.photo == p.tex) return; squeeze.Remove(p.tex); UnityEngine.Object.Destroy(p.tex); }

    // ------------------------------------------------------------------ the folder
    [Serializable] class Rec { public string file, place; public bool selfie; public Vector3 pos; public List<string> subjects = new List<string>(); } [Serializable] class Index { public List<Rec> list = new List<Rec>(); }
    static string folder; static bool read; static float loadT; static readonly List<Rec> old = new List<Rec>();
    public static string Folder => Path.Combine(Application.persistentDataPath, Gfx.testing ? "Photos/Test" : "Photos");
    static void Store(PhotoInfo p)
    {
        try { Directory.CreateDirectory(Folder); string f = Path.Combine(Folder, "vegas_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture) + ".jpg"); File.WriteAllBytes(f, p.tex.EncodeToJPG(88)); p.file = f; } catch (Exception x) { Debug.LogWarning("[PHONE] photo not saved: " + x.Message); }
    }
    static void ReadIndex() { if (read) return; read = true; folder = Folder; try { string f = Path.Combine(Folder, "photos.json"); if (File.Exists(f)) { var ix = JsonUtility.FromJson<Index>(File.ReadAllText(f)); if (ix != null && ix.list != null) foreach (var r in ix.list) if (r != null && !string.IsNullOrEmpty(r.file) && !photos.Exists(p => p.file == r.file) && File.Exists(r.file)) old.Add(r); } } catch (Exception x) { Debug.LogWarning("[PHONE] " + x.Message); } }
    static void SaveIndex()
    {
        ReadIndex(); var ix = new Index(); foreach (var p in photos) if (!string.IsNullOrEmpty(p.file)) ix.list.Add(new Rec { file = p.file, place = p.place, selfie = p.selfie, pos = p.pos, subjects = new List<string>(p.subjects) }); foreach (var r in old) ix.list.Add(r); while (ix.list.Count > 200) ix.list.RemoveAt(ix.list.Count - 1); try { Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "photos.json"), JsonUtility.ToJson(ix)); } catch (Exception x) { Debug.LogWarning("[PHONE] " + x.Message); }
    }
    // pictures of earlier sessions come back one by one while the gallery is open
    public static void LoadOld() { if (!Gfx.testing) ReadIndex(); }
    public static bool LoadStep()
    {
        if (old.Count == 0 || photos.Count >= KEEP || Gfx.testing) return false; loadT -= Time.unscaledDeltaTime; if (loadT > 0) return false; loadT = .06f; var r = old[0]; old.RemoveAt(0);
        try { var t = new Texture2D(2, 2, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; if (!t.LoadImage(File.ReadAllBytes(r.file))) { UnityEngine.Object.Destroy(t); return false; } var p = new PhotoInfo { tex = t, file = r.file, place = r.place, selfie = r.selfie, pos = r.pos }; if (r.subjects != null) p.subjects.AddRange(r.subjects); photos.Add(p); squeeze.Add(t); return true; } catch (Exception x) { Debug.LogWarning("[PHONE] " + x.Message); return false; }
    }
    public static void Delete(PhotoInfo p) { photos.Remove(p); try { if (!string.IsNullOrEmpty(p.file) && File.Exists(p.file)) File.Delete(p.file); } catch (Exception x) { Debug.LogWarning("[PHONE] " + x.Message); } SaveIndex(); Free(p); }

    // ------------------------------------------------------------------ what is on it: positions against the view, then a line of sight
    class Mark { public string name; public Vector3 p; public float r, h, far; } static List<Mark> marks; static readonly List<(float v, string s)> found = new List<(float, string)>(); static readonly HashSet<string> dup = new HashSet<string>();
    static void Marks()
    {
        marks = new List<Mark>(); if (World.sphereR > 0) marks.Add(new Mark { name = "the giant sphere", p = World.sphereCentre, r = World.sphereR, h = World.sphereR * .7f, far = 1500 }); if (World.ferris) marks.Add(new Mark { name = "the big wheel", p = World.ferris.position, r = 74, h = 55, far = 1400 });
        if (World.data != null && World.data.buildings != null) foreach (var b in World.data.buildings)
            {
                string n = b.k == 5 ? "the replica tower" : b.n == "Stratosphere Tower" ? "the observation tower" : b.n == "The Campanile" ? "the bell tower" : b.r == 1 && b.h > 80 ? "the black pyramid" : null; if (n == null || b.p == null || b.p.Length < 6) continue; Vector3 c = Vector3.zero; int k = b.p.Length / 2; for (int i = 0; i < k; i++) c += new Vector3(b.p[i * 2], 0, b.p[i * 2 + 1]); c /= k; float r = 0; for (int i = 0; i < k; i++) r = Mathf.Max(r, Vector3.Distance(c, new Vector3(b.p[i * 2], 0, b.p[i * 2 + 1])));
                marks.Add(new Mark { name = n, p = c + Vector3.up * b.h * .5f, r = Mathf.Max(6, r), h = b.h * .38f, far = 900 });
            }
    }
    static Vector3 vp; static Quaternion vi; static float tv, th;
    static bool In(Vector3 w, float slack, out float dist) { var l = vi * (w - vp); dist = l.z; if (l.z < .25f) return false; return Mathf.Abs(l.x) < l.z * th + slack && Mathf.Abs(l.y) < l.z * tv + slack; }
    static bool Sees(Vector3 w, float slack = .4f) { if (!Physics.Linecast(vp, w, out var h, Game.GroundMask, QueryTriggerInteraction.Ignore)) return true; return (h.point - w).sqrMagnitude < slack * slack; }
    static string Many(int n, string one, string many) => n == 1 ? one : n + " " + many;
    public static void Find(List<string> into, Vector3 pos, Quaternion rot, float fovV, float aspect, int max)
    {
        if (marks == null) Marks(); vp = pos; vi = Quaternion.Inverse(rot); tv = Mathf.Tan(fovV * .5f * Mathf.Deg2Rad); th = tv * aspect; float k = Mathf.Clamp(.46f / tv, .6f, 6); found.Clear(); int casts = 0; void Add(float v, string s) => found.Add((v, s));
        // visitors
        var ship = Aliens.ship; if (ship) { var c = ship.transform.position; var r = rot * Vector3.right; for (int i = -1; i < 2; i++) { var q = c + r * i * 70; if (In(q, 30, out float d) && Sees(q + Vector3.down * 20, 60)) { Add(100, "the mothership"); break; } } }
        int n = 0; foreach (var s in Aliens.saucers) if (s && In(s.transform.position, 4, out float d) && d < 520 && Sees(s.transform.position, 5)) n++; if (n > 0) Add(90, Many(n, "a flying saucer", "flying saucers")); n = 0; foreach (var a in Aliens.foot) if (a && !a.Dead && In(a.transform.position + Vector3.up * 1.2f, .2f, out float d) && d < 60 * k && Sees(a.transform.position + Vector3.up * 1.5f)) n++; if (n > 0) Add(86, Many(n, "an alien", "aliens"));
        // trouble
        foreach (var (p, t) in booms) if (Time.time - t < 7 && In(p + Vector3.up * 2, 5, out float d) && d < 260 && Sees(p + Vector3.up * 3, 4)) { Add(70, "an explosion"); break; }
        int pol = 0, swat = 0, army = 0, tank = 0, plain = 0, taxi = 0, sport = 0, amb = 0, fire = 0, burn = 0; bool rare = false; var own = G.player.InCar ? G.player.car : null;
        foreach (var c in Car.all)
        {
            if (!c || c == own && !selfie || c.display) continue; var q = c.transform.position + Vector3.up * .8f; if (!In(q, 1.2f, out float d) || d > (c.rare ? 110 : 75) * k || casts > 46) continue; casts++; if (!Sees(q + Vector3.up * .5f, 2.4f)) continue;
            if (c.burning || c.dead && c.WreckAge < 35) burn++; if (c.rare) rare = true; else if (c.tracked) tank++; else if (c.type == CarType.Truck) army++; else if (c.police) { if (c.type == CarType.Suv) swat++; else pol++; } else if (c.type == CarType.Ambulance) amb++; else if (c.type == CarType.FireTruck) fire++; else if (c.type == CarType.Taxi) taxi++; else if (c.type == CarType.Sport) sport++; else plain++;
        }
        int cops = 0, people = 0, hurt = 0, sol = 0; foreach (var p in Ped.all)
        {
            if (!p || p.Alien) continue; var q = p.Dead ? p.Center : p.transform.position + Vector3.up * 1.25f; if (!In(q, .25f, out float d) || d > 46 * k || casts > 90) continue; casts++; if (!Sees(q, .7f)) continue; if (p.Dead) hurt++; else if (p.unit == Ped.Unit.Soldier) sol++; else if (p.unit == Ped.Unit.Swat) swat++; else if (p.cop) cops++; else people++;
        }
        foreach (var h in Helicopter.all) if (h && !h.crashed && In(h.transform.position, 3, out float d) && d < 260 * k && Sees(h.transform.position, 4)) { Add(52, h.military ? "an army helicopter" : "a police helicopter"); break; }
        if (rare) Add(66, "the rare roadster"); if (G.wanted >= 2 && pol + cops + swat > 1) Add(60, "a police chase"); if (tank > 0) Add(56, Many(tank, "a tank", "tanks")); if (burn > 0) Add(50, Many(burn, "a burning car", "burning cars")); if (army + sol > 0) Add(46, sol > 0 ? "soldiers" : "an army truck"); if (swat > 0) Add(44, "a SWAT team"); if (hurt > 0) Add(40, "a crime scene"); if (pol + cops > 0) Add(34, pol > 0 ? Many(pol, "a police car", "police cars") : Many(cops, "a police officer", "police officers"));
        // friends
        if (Phone.Locate != null) foreach (var c in Contacts.all) { if (c.hidden || c.dead) continue; Transform t = null; try { t = Phone.Locate(c); } catch (Exception x) { Debug.LogException(x); } if (t && In(t.position + Vector3.up * 1.4f, .3f, out float d) && d < 46 * k && Sees(t.position + Vector3.up * 1.4f, .7f)) Add(48, c.name); }
        // places: the big ones by how much of the picture they fill, shops and casinos by their sign
        foreach (var m in marks) { float d0 = Vector3.Distance(pos, m.p); if (d0 > m.far * Mathf.Min(2, k) || d0 < m.r * .8f) continue; bool see = false; for (int i = -1; i < 2 && !see; i++) { var q = m.p + Vector3.up * m.h * i; see = In(q, m.r * .4f, out _) && Sees(q, m.r * 1.25f + 8); } if (see) Add(42 + Mathf.Min(16, m.r / d0 * 60), m.name); }
        bool jets = false; foreach (var j in World.jets) if (j && j.gameObject.activeInHierarchy && In(j.position + Vector3.up * 4, 4, out float d) && d < 420 && Sees(j.position + Vector3.up * 8, 8)) { jets = true; break; } if (jets) Add(45, "the fountain show");
        dup.Clear(); foreach (var s in World.stores) { float far = (s.kind == StoreKind.Casino ? 150 : 42) * k; if ((s.pos - pos).sqrMagnitude > far * far) continue; var q = s.pos + Vector3.up * (s.kind == StoreKind.Casino ? 5 : 2.4f); string nice = PhoneWallet.Nice(s.name); if (In(q, s.kind == StoreKind.Casino ? 4 : 1.5f, out float d) && Sees(q, 6) && dup.Add(nice)) Add(s.kind == StoreKind.Casino ? 38 - d * .02f : 16, nice); }
        // the rest
        if (sport > 0) Add(30, Many(sport, "a sports car", "sports cars")); if (amb > 0) Add(28, "an ambulance"); if (fire > 0) Add(28, "a fire truck"); if (people >= 9) Add(27, "a crowd of " + people); else if (people > 0) Add(14 + people, Many(people, "1 person", "people")); if (taxi > 0) Add(10, Many(taxi, "a taxi", "taxis")); if (plain > 0) Add(6, Many(plain, "a car", "cars"));
        var fw = rot * Vector3.forward; if (G.gold > .3f && G.sun && Vector3.Dot(fw, -G.sun.transform.forward) > .55f) Add(32, "the sunset"); else if (G.night > .6f) Add(9, "city lights"); for (float q = 12; q < 75; q += 9) if (fw.y < .1f && World.Lake(pos + new Vector3(fw.x, 0, fw.z).normalized * q)) { Add(12, "the lake"); break; } if (!World.InBounds(pos, 0)) Add(11, "the desert");
        found.Sort((a, b) => b.v.CompareTo(a.v)); foreach (var f in found) { if (into.Count >= max) break; if (!into.Contains(f.s)) into.Add(f.s); }
    }

    // ------------------------------------------------------------------ the screen of the camera
    static RectTransform root, frame, shutter, focus, lastBox; static Image[] dim = new Image[4], grid = new Image[4]; static Image blinkIm, barT, barB, sideL, sideR, shutIn, boltIm, flipIm; static RawImage lastPic, flyPic; static Text zoomT, modeT, tagText, keysT, savedT, subW, subL; static Image subBox; static string subShown; static Vector2 laid; static readonly List<string> tags = new List<string>(); static string tagStr = ""; static int zoomShown;
    static Image Im(string n, Transform p, Color c, Sprite s = null, float r = 0) { var i = PhoneUI.Rect(n, p, 0, 0, 10, 10).gameObject.AddComponent<Image>(); i.raycastTarget = false; i.color = c; i.sprite = s ? s : PhoneArt.White; if (r > 0) { i.type = Image.Type.Sliced; i.pixelsPerUnitMultiplier = PhoneArt.BORDER / r; } Centre(i.rectTransform); return i; }
    static void Centre(RectTransform r) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); } static void Put(RectTransform r, float x, float y, float w, float h) { r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); }
    static Text Tx(Transform p, int size, TextAnchor a, bool bold = false) { var t = PhoneUI.Label(p, size); t.alignment = a; if (bold) t.fontStyle = FontStyle.Bold; Centre(t.rectTransform); var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(0, 0, 0, .8f); s.effectDistance = new Vector2(1.5f, -1.5f); return t; }
    static void Build()
    {
        if (root) return; root = PhoneUI.Rect("camera", PhoneUI.canvasRT, 0, 0, 0, 0); root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one; root.pivot = new Vector2(.5f, .5f); root.anchoredPosition = Vector2.zero; root.sizeDelta = Vector2.zero; for (int i = 0; i < 4; i++) dim[i] = Im("dim", root, new Color(0, 0, 0, .58f)); frame = PhoneUI.Rect("frame", root, 0, 0, 10, 10); Centre(frame);
        var blk = PhoneUI.Hex("08090c"); sideL = Im("side", frame, blk); sideR = Im("side", frame, blk); barT = Im("top", frame, blk, PhoneArt.RoundTop, 44); barB = Im("bottom", frame, blk); for (int i = 0; i < 4; i++) grid[i] = Im("grid", frame, new Color(1, 1, 1, .26f)); focus = Im("focus", frame, new Color(1, .86f, .4f, .9f), PhoneArt.Ring(10)).rectTransform; focus.GetComponent<Image>().type = Image.Type.Sliced;
        tagText = Tx(frame, 20, TextAnchor.LowerCenter); zoomT = Tx(frame, 20, TextAnchor.MiddleCenter, true); savedT = Tx(frame, 20, TextAnchor.MiddleCenter, true); modeT = Tx(frame, 19, TextAnchor.MiddleCenter, true); modeT.supportRichText = true; boltIm = Im("flash", frame, Color.white, PhoneArt.G("bolt")); flipIm = Im("flip", frame, Color.white, PhoneArt.G("flip")); shutter = Im("shutter", frame, Color.white, PhoneArt.Round, 34).rectTransform; Im("gap", shutter, blk, PhoneArt.Round, 29).rectTransform.sizeDelta = new Vector2(58, 58); shutIn = Im("button", shutter, Color.white, PhoneArt.Round, 26); shutIn.rectTransform.sizeDelta = new Vector2(52, 52);
        lastBox = Im("last", frame, new Color(1, 1, 1, .25f), PhoneArt.Round, 10).rectTransform; lastPic = PhoneUI.Rect("pic", lastBox, 0, 0, 10, 10).gameObject.AddComponent<RawImage>(); lastPic.raycastTarget = false; Centre(lastPic.rectTransform); blinkIm = Im("blink", frame, Color.black); flyPic = PhoneUI.Rect("fly", frame, 0, 0, 10, 10).gameObject.AddComponent<RawImage>(); flyPic.raycastTarget = false; Centre(flyPic.rectTransform); keysT = Tx(root, 19, TextAnchor.LowerLeft); keysT.lineSpacing = 1.25f; subBox = Im("subtitle", root, new Color(0, 0, 0, .7f), PhoneArt.Round, 16); subW = Tx(subBox.transform, 19, TextAnchor.UpperCenter, true); subW.color = PhoneUI.GOLD; subL = Tx(subBox.transform, 23, TextAnchor.UpperCenter); subL.horizontalOverflow = HorizontalWrapMode.Wrap; subBox.gameObject.SetActive(false); subShown = null; laid = Vector2.zero;
    }
    static void Lay(Vector2 s)
    {
        laid = s; float H = s.y, fh = H * FRAME, fw = fh * .75f, top = (H - fh) / 2, side = Mathf.Max(0, (s.x - fw) / 2 - 12); Put(dim[0].rectTransform, -(s.x - side) / 2, 0, side, H); Put(dim[1].rectTransform, (s.x - side) / 2, 0, side, H); float tb = Mathf.Min(top, 74); Put(dim[2].rectTransform, 0, H / 2 - (top - tb) / 2, fw + 24, top - tb); Put(dim[3].rectTransform, 0, fh / 2 + tb / 2, fw + 24, tb);
        Put(frame, 0, 0, fw, fh); Put(barT.rectTransform, 0, fh / 2 + tb / 2, fw + 24, tb); Put(barB.rectTransform, 0, -fh / 2 - top / 2, fw + 24, top); Put(sideL.rectTransform, -fw / 2 - 6, 0, 12, fh + 2); Put(sideR.rectTransform, fw / 2 + 6, 0, 12, fh + 2); for (int i = 0; i < 2; i++) { Put(grid[i].rectTransform, (i - .5f) * fw / 3, 0, 1.4f, fh); Put(grid[i + 2].rectTransform, 0, (i - .5f) * fh / 3, fw, 1.4f); }
        Put(focus, 0, 0, 92, 92); Put(tagText.rectTransform, 0, -fh / 2 + 44, fw - 40, 60); tagText.horizontalOverflow = HorizontalWrapMode.Wrap; Put(zoomT.rectTransform, 0, fh / 2 + tb * .42f, 120, 30); Put(boltIm.rectTransform, -fw / 2 + 34, fh / 2 + tb * .42f, 30, 30); Put(flipIm.rectTransform, fw / 2 - 34, fh / 2 + tb * .42f, 30, 30); Put(modeT.rectTransform, 0, -fh / 2 - 17, 400, 26); float by = -fh / 2 - top * .62f; Put(shutter, 0, by, 68, 68); Put(lastBox, -fw / 2 + 56, by, 52, 68); Put(lastPic.rectTransform, 0, 0, 46, 62); Put(savedT.rectTransform, 0, fh / 2 - 40, fw, 30); Put(blinkIm.rectTransform, 0, 0, fw, fh); Put(keysT.rectTransform, fw / 2 + 150, -H / 2 + 130, 240, 190); Put(subBox.rectTransform, 0, -fh / 2 + 118, Mathf.Min(760, s.x - 60), 88); Put(subW.rectTransform, 0, -2, 720, 72); Put(subL.rectTransform, 0, -14, Mathf.Min(720, s.x - 100), 48);
    }
    static void Labels()
    {
        if (!root) return; modeT.text = selfie ? "<color=#ffffff88>PHOTO</color>      <color=#ffd566>SELFIE</color>" : "<color=#ffd566>PHOTO</color>      <color=#ffffff88>SELFIE</color>"; boltIm.color = flash ? new Color(1, .84f, .3f) : new Color(1, 1, 1, .45f); keysT.text = "Enter / click   take it\nWheel   zoom\nTab   " + (selfie ? "photo" : "selfie") + "\nF   flash " + (flash ? "off" : "on") + "\nBackspace   back"; lastPic.texture = photos.Count > 0 ? photos[0].tex : null; lastBox.gameObject.SetActive(photos.Count > 0);
    }
    public static void Draw(float u)
    {
        if (!On || !root) return; var s = PhoneUI.canvasRT.rect.size; if (s != laid) Lay(s); int z = Mathf.RoundToInt(zoom * 10); if (z != zoomShown) { zoomShown = z; zoomT.text = (z / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x"; } tagT -= u; if (tagT <= 0) { tagT = .55f; tags.Clear(); if (selfie) tags.Add("you"); var c = G.cam.transform; Find(tags, c.position, c.rotation, PhotoFov(Fov), .75f, 5); var t = string.Join("   ·   ", tags); if (t != tagStr || tagText.text != t) { tagStr = t; tagText.text = t; } }
        var st = G.hud.SubText; if (!ReferenceEquals(st, subShown)) { subShown = st; bool on = !string.IsNullOrEmpty(st); subBox.gameObject.SetActive(on); if (on) { subW.text = G.hud.SubWho; subL.text = st; } } if (blink > 0) { blink = Mathf.MoveTowards(blink, 0, u * (flash ? 4 : 8)); var bc = flash && G.night > .12f ? Color.white : Color.black; bc.a = blink; blinkIm.color = bc; } else if (blinkIm.color.a > 0) blinkIm.color = Color.clear; float pop = Mathf.Max(0, 1 - (Age - 0) * 3); focus.localScale = Vector3.one * (1 + pop * .4f + blink * .15f);
        if (flying != null) { fly += u * 3.4f; float k = 1 - Mathf.Pow(1 - Mathf.Clamp01(fly), 3); var f = frame.sizeDelta; var to = lastBox.anchoredPosition; flyPic.texture = flying.tex; flyPic.color = new Color(1, 1, 1, fly < .12f ? 0 : 1); flyPic.rectTransform.anchoredPosition = Vector2.Lerp(Vector2.zero, to, k); flyPic.rectTransform.sizeDelta = Vector2.Lerp(f * .96f, new Vector2(46, 62), k); if (fly >= 1.15f) { flying = null; Labels(); } } if (flyPic.enabled != (flying != null)) flyPic.enabled = flying != null;
        if (said > 0) { said -= u; string t = photos.Count > 0 ? "Saved to Gallery" : ""; if (savedT.text != t) savedT.text = t; savedT.color = new Color(1, 1, 1, Mathf.Clamp01(said * 1.5f)); } else if (savedT.text != "") savedT.text = ""; shutIn.rectTransform.localScale = Vector3.one * (cool > .35f ? .84f : 1);
    }
}

// Runs before the camera rig.
[DefaultExecutionOrder(-10)]
public class PhoneEarly : MonoBehaviour { void LateUpdate() { if (Game.I) { Phone.Frame(); PhoneCam.Early(); } } }
// Runs when everything else is in place: takes the picture.
[DefaultExecutionOrder(200)]
public class PhoneLens : MonoBehaviour { void LateUpdate() { if (Game.I) PhoneCam.Develop(); } }

// The real phone in the right hand: forearm up and head down while you use it, at the ear during a call, at arm's length for a
// selfie. The bones are posed on top of whatever the legs are doing (after the clips, the head levelling and the gun arms).
[DefaultExecutionOrder(80)]
public class PhoneBody : MonoBehaviour
{
    static PhoneBody I; HumanBody body; Transform chest, neck, head, upR, foR, haR; Vector3 dL, nL, gL; GameObject model; Light glow; float w, ear, arm, scale = 1; bool ok; static bool hide; readonly List<(Renderer r, ShadowCastingMode m)> hidden = new List<(Renderer, ShadowCastingMode)>(); static Game G => Game.I;
    struct Pose { public Vector3 c, z, y, pole; public float phi, grip; }
    static Pose Mix(Pose a, Pose b, float t) => new Pose { c = Vector3.Lerp(a.c, b.c, t), z = Vector3.Slerp(a.z, b.z, t), y = Vector3.Slerp(a.y, b.y, t), pole = Vector3.Slerp(a.pole, b.pole, t), phi = Mathf.Lerp(a.phi, b.phi, t), grip = Mathf.Lerp(a.grip, b.grip, t) };
    public static Vector3 Head => I && I.head ? I.head.position : G.PlayerPos + Vector3.up * 1.62f; public static float Scale => I ? I.scale : 1; public static bool Holding => I && I.model && I.model.activeSelf; public static float Weight => I ? I.w : 0; public static Vector3 HandPos => I && I.haR ? I.haR.position : Vector3.zero;
    // a phone of solid gold, in the hand and round the screen
    static Material shellM; static bool gilt; public static void Gild(bool on) { gilt = on; if (shellM) { Mats.SetColor(shellM, on ? new Color(1f, .74f, .26f) : new Color(.02f, .021f, .025f)); shellM.SetFloat("_Metallic", on ? 1 : .55f); } PhoneUI.Gild(on); }
    // while you look through the camera your own body only casts a shadow
    public static void Hide(bool on) { hide = on; if (!on && I) I.Restore(); }
    void Awake() { I = this; } void OnDestroy() { Restore(); }
    void Restore() { foreach (var (r, m) in hidden) if (r) r.shadowCastingMode = m; hidden.Clear(); }
    void Bind(HumanBody b)
    {
        body = b; if (model) Destroy(model); Transform F(string n) => HumanBody.Find(b.transform, n); chest = F("chest"); neck = F("neck"); head = F("head"); upR = F("upperarm.R"); foR = F("forearm.R"); haR = F("hand.R"); Transform g = F("wpn.R"), f = F("wpnf.R"), n = F("wpnn.R"), u = F("wpnu.R"); ok = chest && neck && head && upR && foR && haR && g && f && (n || u); if (!ok) { Debug.LogWarning("[PHONE] hand bones missing on " + b.name); return; }
        var iq = Quaternion.Inverse(haR.rotation); var d = (f.position - g.position).normalized; var nw = n ? n.position - g.position : Vector3.Cross(d, u.position - g.position); nw = (nw - d * Vector3.Dot(nw, d)).normalized; dL = iq * d; nL = iq * nw; gL = iq * (g.position - haR.position); scale = b.hipHeight / .96f;
        model = new GameObject("phone"); var mb = new MB(); mb.BoxC(Vector3.zero, new Vector3(.074f, .154f, .0085f), .25f, true, true); mb.BoxC(new Vector3(-.018f, .052f, .0058f), new Vector3(.026f, .032f, .0035f), .25f, true, true); mb.Build("body", shellM = Mats.Lit(new Color(.02f, .021f, .025f), .82f, .55f), model.transform); Gild(gilt); var sb = new MB(); sb.BoxC(new Vector3(0, 0, -.0046f), new Vector3(.068f, .146f, .0008f), .25f, true, true); sb.Build("glass", Mats.Emissive(new Color(.03f, .04f, .07f), new Color(.45f, .62f, 1f) * .9f, .9f), model.transform, false); Game.SetLayer(model, Game.LPlayer);
        glow = new GameObject("phone light").AddComponent<Light>(); glow.transform.SetParent(model.transform, false); glow.transform.localPosition = new Vector3(0, .02f, -.12f); glow.type = LightType.Point; glow.range = 1.3f; glow.color = new Color(.62f, .76f, 1f); glow.shadows = LightShadows.None; glow.intensity = 0; model.SetActive(false);
    }
    static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .003f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize();
        float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var elbow = a.position + dir * x + pl * hh; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation, w); b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    void LateUpdate()
    {
        if (!G || !G.player) return; PhoneCam.Late(); var p = G.player; if (!body || body != p.body) { Restore(); body = null; ok = false; if (p.body) Bind(p.body); } if (!ok) return; float dt = Time.deltaTime;
        // the renderers come and go with the outfit, so keep checking while the camera is open
        bool mask = hide && PhoneCam.On && !p.InCar; if (mask) { if (hidden.Count == 0) foreach (var r in body.GetComponentsInChildren<Renderer>()) if (r.shadowCastingMode != ShadowCastingMode.ShadowsOnly) { hidden.Add((r, r.shadowCastingMode)); r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; } } else if (hidden.Count > 0) Restore();
        if (p.IsDown || p.InCar || !body.anim || !body.anim.enabled) { w = 0; if (model && model.activeSelf) model.SetActive(false); return; }
        bool use = Phone.IsOpen && !Phone.RingOnly; w = Mathf.MoveTowards(w, use ? 1 : 0, dt * 3.4f); bool live = PhoneCall.Live || PhoneCall.phase == 1; ear = Mathf.MoveTowards(ear, live ? 1 : 0, dt * 2.6f); arm = Mathf.MoveTowards(arm, PhoneCam.On ? 1 : 0, dt * 4); if (PhoneCam.On && PhoneCam.selfie && PhoneCam.Age < .05f) arm = 1;
        bool show = w > .22f && !PhoneCam.On; if (model.activeSelf != show) model.SetActive(show); if (w <= .001f) return; float s = Mathf.SmoothStep(0, 1, w), e = Mathf.SmoothStep(0, 1, ear), a2 = Mathf.SmoothStep(0, 1, arm); Vector3 f = body.transform.forward, r2 = body.transform.right, up = Vector3.up;
        // the head first, the hand follows it
        float nod = (1 - e) * (1 - a2) * s; neck.rotation = Quaternion.AngleAxis(8 * nod, r2) * neck.rotation; head.rotation = Quaternion.AngleAxis(-6 * e * s, f) * Quaternion.AngleAxis(15 * nod, r2) * head.rotation; if (PhoneCam.On && PhoneCam.selfie) { float look = G.rig.pitch * .55f * .7f; neck.rotation = Quaternion.AngleAxis(look * .4f, r2) * neck.rotation; head.rotation = Quaternion.AngleAxis(look * .6f, r2) * head.rotation; }
        var hp = head.position; var eye = hp + (up * .06f + f * .09f) * scale; Pose q = default; { var c = chest.position + (f * .33f + up * .06f + r2 * .05f) * scale; q = new Pose { c = c, z = ((c - eye).normalized + f * .35f).normalized, y = (up + f * .2f).normalized, pole = (-up + r2 * .45f - f * .1f).normalized, phi = 52, grip = -.030f }; }
        if (e > 0) { var y = (up * .72f - f * .62f).normalized; q = Mix(q, new Pose { c = hp + (r2 * .106f + up * .075f) * scale - y * .062f * scale, z = (r2 + f * .25f - up * .12f).normalized, y = y, pole = (-up + r2 * .5f).normalized, phi = 86, grip = -.056f }, e); }
        if (a2 > 0)
        {
            Pose t; if (PhoneCam.selfie && PhoneCam.On) { var lens = G.rig.ovPos; var c = lens + r2 * .15f - up * .10f; t = new Pose { c = c, z = (c - hp).normalized, y = up, pole = (-up + r2 * .4f).normalized, phi = 62, grip = -.03f }; } else { var c = eye + (f * .34f - up * .02f + r2 * .02f) * scale; t = new Pose { c = c, z = f, y = up, pole = (-up + r2 * .6f).normalized, phi = 56, grip = -.03f }; } q = Mix(q, t, a2);
        }
        Vector3 Z = q.z.normalized, Y = (q.y - Z * Vector3.Dot(q.y, Z)).normalized, X = Vector3.Cross(Y, Z); float ph = q.phi * Mathf.Deg2Rad; var d = (-X * Mathf.Cos(ph) + Y * Mathf.Sin(ph)).normalized; var Q = Quaternion.LookRotation(d, -Z) * Quaternion.Inverse(Quaternion.LookRotation(dL, nL)); var G0 = q.c + (Y * q.grip + Z * .006f) * scale; var wrist = G0 - Q * gL;
        IK(upR, foR, haR, wrist, q.pole, s); var ax = (haR.position - foR.position).normalized; Vector3 n1 = Vector3.ProjectOnPlane(haR.rotation * nL, ax), n2 = Vector3.ProjectOnPlane(-Z, ax); if (n1.sqrMagnitude > 1e-4f && n2.sqrMagnitude > 1e-4f) foR.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(n1, n2, ax) * .6f * s, ax) * foR.rotation; haR.rotation = Quaternion.Slerp(haR.rotation, Q, s);
        var R = Quaternion.LookRotation(Z, Y); var iq = Quaternion.Inverse(Q); model.transform.SetPositionAndRotation(haR.position + haR.rotation * (iq * (q.c - wrist)), haR.rotation * (iq * R)); if (show) { float want = s * (.10f + .45f * G.night) * (1 - e * .8f); if (Mathf.Abs(glow.intensity - want) > .01f) glow.intensity = want; }
    }
}
