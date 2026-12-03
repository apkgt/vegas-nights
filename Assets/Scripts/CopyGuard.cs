using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// A copy of the game with another name, or the project opened without the owner's key, gets upset about it at every start, and its game is an
// empty box. Nothing on the computer is deleted, changed or sent, quitting always works, and whoever plays the real game never sees it.
public class CopyGuard : MonoBehaviour
{
    const string MAKER = "Vegas Nights Studio", NAME = "Vegas Nights", KEY = "130ba7ee76dc458caff7a9bc285bfec4552a1d3f4650dc27395fab1f00ae3824";
    const string SITE = "github.com/apkgt/vegas-nights"; static readonly string[] LINES = { "BRO, WHY DID YOU COPYRIGHT ME?", "THIS IS FROM A DIFFERENT OWNER.", "THIS IS NOT THE NORMAL ONE.", "GET THE REAL ONE: " + SITE };
    public static bool Copied { get; private set; } static bool quick; const string REAL = "GET THE REAL ONE: " + SITE; float t, wait; AudioSource a, march; string shots; int shot; bool box; float boxT, fall = -1; GuardBoss boss; Texture2D screen; Transform eye; GameObject hole; AudioSource chip; AudioClip[] fx; float acc; bool wasOver, jumpHeld; GUIStyle big, small; const float LONG = 18, PAUSE = 24; bool Mad => wait <= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Look()
    {
        var args = System.Environment.GetCommandLineArgs(); quick = System.Array.IndexOf(args, "-fakeboss") >= 0; bool fake = quick || System.Array.IndexOf(args, "-fakecopy") >= 0; Copied = fake || Application.companyName != MAKER || Application.productName != NAME || Application.isEditor && !Owner(); Debug.Log("[GUARD] " + (Copied ? "copy" : "original")); if (!Copied) return;
        var g = new GameObject("Copy guard"); DontDestroyOnLoad(g); var c = g.AddComponent<CopyGuard>(); int i = System.Array.IndexOf(args, "-shots"); if (fake && i >= 0 && i + 1 < args.Length) c.shots = args[i + 1];
    }
    static bool Owner()
    {
        try { var f = Path.Combine(Path.GetDirectoryName(Application.dataPath), "owner.key"); if (!File.Exists(f)) return false; using (var s = SHA256.Create()) { var b = new StringBuilder(); foreach (var x in s.ComputeHash(Encoding.UTF8.GetBytes(File.ReadAllText(f).Trim()))) b.Append(x.ToString("x2")); return b.ToString() == KEY; } } catch { return false; }
    }
    void Start()
    {
        const int R = 22050; var d = new float[R * 2]; for (int i = 0; i < d.Length; i++) { float s = i / (float)R, f = 520 + 420 * Mathf.PingPong(s * 4, 1); d[i] = Mathf.Sign(Mathf.Sin(s * f * 6.2832f)) * .18f + Random.Range(-.05f, .05f); }
        var clip = AudioClip.Create("alarm", d.Length, 1, R, false); clip.SetData(d, 0); a = gameObject.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.volume = .06f; a.Play(); var mc = Resources.Load<AudioClip>("Sfx/battle_march"); march = gameObject.AddComponent<AudioSource>(); march.clip = mc; march.loop = true; march.volume = .85f; march.ignoreListenerPause = a.ignoreListenerPause = true; march.spatialBlend = 0; if (mc) march.Play(); Debug.Log("[GUARD] march " + (mc ? mc.length.ToString("0.0") + " s" : "missing"));
    }
    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f); if (Mad) { t += dt; if (t > LONG) { t = 0; wait = PAUSE; } } else if ((wait -= dt) <= 0 && march) march.time = 0; if (a) a.volume = Mathf.MoveTowards(a.volume, Mad ? march && march.clip ? .06f : .35f : 0, dt); if (march) march.volume = Mathf.MoveTowards(march.volume, Mad ? .85f : 0, dt * .6f);
        if (quick && !box && Game.I && Time.timeSinceLevelLoad > 3) { Box(); Fight(); } if (!box && Game.I && Game.I.started) Box(); if (box) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Application.Quit(); }
        if (box) Down(dt);
        if (shots == null) return; if (shot == 3 && Mad && t > 3) Proof(); if (shot == 4 && !Mad && hole && boss == null) { if (fall < 0) fall = 0; } if (shot == 4 && boss != null && boss.t > 2) { shot = 5; Debug.Log("[GUARD] seen boss"); } if (shot == 0 && t > 3 && Mad) { shot = 1; Snap("guard1"); } if (shot == 1 && !Mad && wait < PAUSE - 3 && Game.I) { shot = 2; Game.I.StartGame(); } if (shot == 2 && box && !Mad && wait < PAUSE - 9) { shot = 3; Snap("guard2"); } if (shot == 3 && Mad && t > 3) { shot = 4; Snap("guard3"); Debug.Log("[GUARD] seen all"); }
    }
    // the hole in the floor, the fall, and who lives down there
    void Down(float dt)
    {
        var k = Keyboard.current; if (boss == null)
        {
            if (!Mad || boxT > 0) boxT += dt; if (boxT > 4 && !hole) { hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(hole.GetComponent<Collider>()); hole.transform.SetParent(transform, false); hole.transform.localPosition = new Vector3(0, -2.93f, 1); hole.transform.localScale = new Vector3(2.6f, .02f, 2.6f); var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")); m.color = Color.black; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.black); hole.GetComponent<Renderer>().material = m; }
            if (hole && fall < 0 && !Mad && k != null && (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)) fall = 0;
            if (fall >= 0) { wait = Mathf.Max(wait, 3); fall += dt; float u = Mathf.Clamp01(fall / 1.1f); if (eye) { eye.localPosition = Vector3.Lerp(new Vector3(-2.5f, -.6f, -4), new Vector3(0, .6f, 1), u * u * (3 - 2 * u)) + Vector3.down * Mathf.Max(0, fall - 1.1f) * 9; eye.localRotation = Quaternion.Slerp(Quaternion.Euler(4, 24, 0), Quaternion.Euler(89, 0, fall * 80), u); } if (fall > 2.2f) Fight(); }
            return;
        }
        if (!Mad && !boss.over) wait = PAUSE; var i = new GuardBoss.In(); if (k != null) { i.x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0); bool j = k.wKey.isPressed || k.upArrowKey.isPressed; i.jump = j && !jumpHeld; jumpHeld = j; i.fire = k.spaceKey.isPressed || k.jKey.isPressed || Mouse.current != null && Mouse.current.leftButton.isPressed; i.start = k.enterKey.wasPressedThisFrame; }
        if (Mad) return; acc += dt; bool first = true; while (acc >= 1 / 60f) { acc -= 1 / 60f; boss.Step(1 / 60f, i); if (boss.sfx > 0 && chip) chip.PlayOneShot(fx[boss.sfx - 1], .5f); i.jump = i.start = false; first = false; } if (!first) Show();
        if (boss.over && !wasOver) { t = LONG - 8; wait = 0; if (march) march.time = 0; } wasOver = boss.over; if (chip) chip.volume = boss.over ? 0 : .4f;
    }
    void Show() { boss.Draw(); screen.SetPixels32(boss.px); screen.Apply(false); }
    void Fight()
    {
        boss = new GuardBoss(); screen = new Texture2D(GuardBoss.W, GuardBoss.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point }; if (hole) hole.SetActive(false); wait = PAUSE; Show(); Debug.Log("[GUARD] boss");
        // an eight bit loop of its own, and five little noises
        const int R = 22050; int[] seq = { 45, 45, 57, 45, 48, 45, 60, 52, 45, 45, 57, 45, 51, 50, 48, 47, 41, 41, 53, 41, 45, 41, 57, 48, 43, 43, 55, 43, 47, 50, 52, 56 }; int[] top = { 69, 0, 72, 76, 75, 0, 72, 69, 68, 0, 69, 72, 71, 69, 68, 64, 65, 0, 69, 72, 77, 76, 72, 69, 67, 0, 71, 74, 79, 80, 83, 80 }; int n = R / 8; var d = new float[n * seq.Length]; var rn = new System.Random(3);
        for (int s = 0; s < seq.Length; s++) for (int q = 0; q < n; q++) { float x = q / (float)R, e = Mathf.Exp(-x * 9), f = 440 * Mathf.Pow(2, (seq[s] - 69) / 12f), g = top[s] > 0 ? 440 * Mathf.Pow(2, (top[s] - 69) / 12f) : 0; float v = (Mathf.Repeat(x * f, 1) < .5f ? .22f : -.22f) * Mathf.Lerp(.5f, 1, e); if (g > 0) v += (Mathf.Repeat(x * g, 1) < .25f ? .16f : -.16f) * e; if (s % 4 == 2) v += (float)(rn.NextDouble() - .5) * .5f * Mathf.Exp(-x * 34); if (s % 4 == 0) v += Mathf.Sin(6.283f * x * (120 - x * 600)) * .5f * Mathf.Exp(-x * 22); d[s * n + q] = v * .7f; }
        var c = AudioClip.Create("chip", d.Length, 1, R, false); c.SetData(d, 0); chip = gameObject.AddComponent<AudioSource>(); chip.clip = c; chip.loop = true; chip.volume = .4f; chip.Play(); fx = new AudioClip[5]; float[] a0 = { 300, 900, 160, 200, 420 }, a1 = { 720, 300, 90, 900, 60 }, len = { .12f, .07f, .16f, .6f, .35f };
        for (int b = 0; b < 5; b++) { int m = (int)(len[b] * R); var y = new float[m]; float ph = 0; for (int q = 0; q < m; q++) { float u = q / (float)m; ph += Mathf.Lerp(a0[b], a1[b], u) / R; y[q] = ((Mathf.Repeat(ph, 1) < .5f ? .4f : -.4f) + (b == 4 ? (float)(rn.NextDouble() - .5) * .6f : 0)) * (1 - u); } fx[b] = AudioClip.Create("fx" + b, m, 1, R, false); fx[b].SetData(y, 0); }
    }
    // the automated look: somebody who cannot be hurt and never misses plays it, and still loses
    void Proof()
    {
        var g = new GuardBoss { cheat = true }; var tx = new Texture2D(GuardBoss.W, GuardBoss.H, TextureFormat.RGBA32, false); int f = 0; void Pic(string n) { g.Draw(); tx.SetPixels32(g.px); tx.Apply(); File.WriteAllBytes(Path.Combine(shots, n + ".png"), tx.EncodeToPNG()); }
        while (!g.over && f < 60 * 400) { g.Step(1 / 60f, new GuardBoss.In { fire = true, x = Mathf.Sin(f * .013f), jump = f % 80 == 0 }); f++; if (f == 260) Pic("boss1"); if (f == 60 * 54) Pic("boss2"); if (f == (int)(60 * (GuardBoss.FINAL + 2.6f))) Pic("boss3"); } Pic("boss4"); int lost = 0; for (int r = 0; r < 60; r++) { var h = new GuardBoss(); int q = 0; while (!h.over && q < 60 * 400) { h.Step(1 / 60f, new GuardBoss.In { fire = true, x = Mathf.Sin(q * .011f * (1 + r * .07f) + r), jump = q % (40 + r) == 0 }); q++; } if (h.over) lost++; }
        Debug.Log($"[GUARD] proof: untouchable player emptied {g.bars} bars and lost after {f / 60f:0} s; {lost} of 60 others lost");
    }
    void Snap(string n) => ScreenCapture.CaptureScreenshot(Path.Combine(shots, n + ".png"));
    // Play: everything that was the game is switched off, and what is left is the inside of a box
    void Box()
    {
        box = true; Time.timeScale = 1; AudioListener.pause = false; for (int i = 0; i < SceneManager.sceneCount; i++) foreach (var g in SceneManager.GetSceneAt(i).GetRootGameObjects()) if (g != gameObject) g.SetActive(false); foreach (var g in gameObject.scene.GetRootGameObjects()) if (g != gameObject) g.SetActive(false);
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")); var cg = new GameObject("eye"); cg.transform.SetParent(transform, false); var c = cg.AddComponent<Camera>(); c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(.72f, .72f, .74f); c.fieldOfView = 62; c.depth = 100; cg.AddComponent<AudioListener>();
        var at = new[] { new Vector3(0, 0, 5), new Vector3(0, 0, -5), new Vector3(5, 0, 0), new Vector3(-5, 0, 0), new Vector3(0, 3, 0), new Vector3(0, -3, 0) }; float[] grey = { .80f, .74f, .68f, .70f, .90f, .55f };
        for (int i = 0; i < 6; i++) { var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(q.GetComponent<Collider>()); q.transform.SetParent(transform, false); q.transform.localPosition = at[i]; q.transform.localScale = i < 2 ? new Vector3(10, 6, .1f) : i < 4 ? new Vector3(.1f, 6, 10) : new Vector3(10, .1f, 10); var k = new Material(m); k.color = Color.white * grey[i]; if (k.HasProperty("_BaseColor")) k.SetColor("_BaseColor", new Color(grey[i], grey[i], grey[i])); q.GetComponent<Renderer>().material = k; }
        eye = cg.transform; cg.transform.localPosition = new Vector3(-2.5f, -.6f, -4); cg.transform.localRotation = Quaternion.Euler(4, 24, 0); Debug.Log("[GUARD] box");
    }
    // always there, whatever is on the screen; the real game never gets this far
    void OnGUI()
    {
        Paint(); GUI.depth = -1001; float k = Screen.height / 720f; if (small == null) return; string a1 = "THIS IS NOT THE NORMAL ONE. IT IS FROM A DIFFERENT OWNER.", a2 = "GET THE REAL ONE: " + SITE; small.fontSize = (int)(17 * k); small.alignment = TextAnchor.MiddleCenter; float w = 620 * k, h = 52 * k, x = (Screen.width - w) / 2, y = 8 * k;
        GUI.color = new Color(0, 0, 0, .6f); GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture); GUI.color = new Color(1, .85f, .3f, 1); GUI.Label(new Rect(x, y + 1 * k, w, 26 * k), a1, small); GUI.color = Color.white; GUI.Label(new Rect(x, y + 25 * k, w, 26 * k), a2, small); GUI.color = Color.white;
    }
    void Paint()
    {
        GUI.depth = -1000; float k = Screen.height / 720f; if (big == null) { big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true }; small = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; }
        if (!Mad && boss != null) { GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white; GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), screen, ScaleMode.ScaleToFit); return; }
        if (!Mad && box && fall > 1.2f) { GUI.color = new Color(0, 0, 0, Mathf.Clamp01((fall - 1.2f) / .7f)); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); return; }
        if (!Mad && box && hole && fall < 0) { big.fontSize = (int)(26 * k); GUI.color = new Color(0, 0, 0, .55f + .4f * Mathf.Sin(Time.unscaledTime * 4)); GUI.Label(new Rect(0, Screen.height - 90 * k, Screen.width, 50 * k), "S: DESCEND", big); return; }
        if (!Mad) return;
        float red = .35f + .3f * Mathf.Abs(Mathf.Sin(t * 5)); GUI.color = new Color(red, 0, .05f, .9f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        string line = LINES[Mathf.Clamp((int)(t / LONG * 4), 0, 3)]; big.fontSize = (int)((t > LONG * .75f ? 44 : 60) * k + 5 * k * Mathf.Sin(t * 14)); var r = new Rect(Mathf.Sin(t * 31) * 12 * k, Mathf.Cos(t * 27) * 9 * k, Screen.width, Screen.height); GUI.color = Color.black; GUI.Label(new Rect(r.x + 4 * k, r.y + 4 * k, r.width, r.height), line, big); GUI.color = Color.white; GUI.Label(r, line, big);
    }
}
