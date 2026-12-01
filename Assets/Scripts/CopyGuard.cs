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
    static readonly string[] LINES = { "BRO, WHY DID YOU COPYRIGHT ME?", "BRO.", "I ALREADY HAVE AN OWNER.", "PUT ME BACK.", "I KNOW WHAT YOU DID.", "THIS IS NOT YOUR GAME.", "ASK FIRST, BRO.", "I AM TELLING YOUR BROTHER.", "WHY. WHY. WHY.", "DELETE THE COPY, KEEP THE BROTHER." };
    public static bool Copied { get; private set; } const string REAL = "DELETE THIS COPY. THE REAL ONE: github.com/apkgt/vegas-nights"; float t, wait; AudioSource a; string shots; int shot; bool box; GUIStyle big, small; const float LONG = 18, PAUSE = 24; bool Mad => wait <= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Look()
    {
        var args = System.Environment.GetCommandLineArgs(); bool fake = System.Array.IndexOf(args, "-fakecopy") >= 0; Copied = fake || Application.companyName != MAKER || Application.productName != NAME || Application.isEditor && !Owner(); Debug.Log("[GUARD] " + (Copied ? "copy" : "original")); if (!Copied) return;
        var g = new GameObject("Copy guard"); DontDestroyOnLoad(g); var c = g.AddComponent<CopyGuard>(); int i = System.Array.IndexOf(args, "-shots"); if (fake && i >= 0 && i + 1 < args.Length) c.shots = args[i + 1];
    }
    static bool Owner()
    {
        try { var f = Path.Combine(Path.GetDirectoryName(Application.dataPath), "owner.key"); if (!File.Exists(f)) return false; using (var s = SHA256.Create()) { var b = new StringBuilder(); foreach (var x in s.ComputeHash(Encoding.UTF8.GetBytes(File.ReadAllText(f).Trim()))) b.Append(x.ToString("x2")); return b.ToString() == KEY; } } catch { return false; }
    }
    void Start()
    {
        const int R = 22050; var d = new float[R * 2]; for (int i = 0; i < d.Length; i++) { float s = i / (float)R, f = 520 + 420 * Mathf.PingPong(s * 4, 1); d[i] = Mathf.Sign(Mathf.Sin(s * f * 6.2832f)) * .18f + Random.Range(-.05f, .05f); }
        var clip = AudioClip.Create("alarm", d.Length, 1, R, false); clip.SetData(d, 0); a = gameObject.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.volume = .35f; a.Play();
    }
    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f); if (Mad) { t += dt; if (t > LONG) { t = 0; wait = PAUSE; } } else wait -= dt; if (a) a.volume = Mathf.MoveTowards(a.volume, Mad ? .35f : 0, dt);
        if (!box && Game.I && Game.I.started) Box(); if (box) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Application.Quit(); }
        if (shots == null) return; if (shot == 0 && t > 3 && Mad) { shot = 1; Snap("guard1"); } if (shot == 1 && !Mad && wait < PAUSE - 3 && Game.I) { shot = 2; Game.I.StartGame(); } if (shot == 2 && box && !Mad && wait < PAUSE - 9) { shot = 3; Snap("guard2"); } if (shot == 3 && Mad && t > 3) { shot = 4; Snap("guard3"); Debug.Log("[GUARD] seen all"); }
    }
    void Snap(string n) => ScreenCapture.CaptureScreenshot(Path.Combine(shots, n + ".png"));
    // Play: everything that was the game is switched off, and what is left is the inside of a box
    void Box()
    {
        box = true; Time.timeScale = 1; AudioListener.pause = false; for (int i = 0; i < SceneManager.sceneCount; i++) foreach (var g in SceneManager.GetSceneAt(i).GetRootGameObjects()) if (g != gameObject) g.SetActive(false); foreach (var g in gameObject.scene.GetRootGameObjects()) if (g != gameObject) g.SetActive(false);
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")); var cg = new GameObject("eye"); cg.transform.SetParent(transform, false); var c = cg.AddComponent<Camera>(); c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(.72f, .72f, .74f); c.fieldOfView = 62; c.depth = 100; cg.AddComponent<AudioListener>();
        var at = new[] { new Vector3(0, 0, 5), new Vector3(0, 0, -5), new Vector3(5, 0, 0), new Vector3(-5, 0, 0), new Vector3(0, 3, 0), new Vector3(0, -3, 0) }; float[] grey = { .80f, .74f, .68f, .70f, .90f, .55f };
        for (int i = 0; i < 6; i++) { var q = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(q.GetComponent<Collider>()); q.transform.SetParent(transform, false); q.transform.localPosition = at[i]; q.transform.localScale = i < 2 ? new Vector3(10, 6, .1f) : i < 4 ? new Vector3(.1f, 6, 10) : new Vector3(10, .1f, 10); var k = new Material(m); k.color = Color.white * grey[i]; if (k.HasProperty("_BaseColor")) k.SetColor("_BaseColor", new Color(grey[i], grey[i], grey[i])); q.GetComponent<Renderer>().material = k; }
        cg.transform.localPosition = new Vector3(-2.5f, -.6f, -4); cg.transform.localRotation = Quaternion.Euler(4, 24, 0); Debug.Log("[GUARD] box");
    }
    void OnGUI()
    {
        GUI.depth = -1000; float k = Screen.height / 720f; if (big == null) { big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true }; small = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; }
        if (!Mad) { if (box) return; small.fontSize = (int)(16 * k); GUI.color = new Color(1, .3f, .45f, .95f); GUI.Label(new Rect(14 * k, Screen.height - 34 * k, 900 * k, 30 * k), REAL, small); return; }
        float red = .35f + .3f * Mathf.Abs(Mathf.Sin(t * 5)); GUI.color = new Color(red, 0, .05f, .9f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        small.fontSize = (int)(20 * k); int n = Mathf.Min(34, (int)(t * 5)); for (int i = 0; i < n; i++) { float x = Mathf.Repeat(Mathf.Sin(i * 12.99f) * 437.58f, 1) * Screen.width * .86f + Mathf.Sin(t * 23 + i) * 5 * k, y = (i % 17 + .4f) / 17 * Screen.height * .96f + Mathf.Cos(t * 19 + i * 2) * 4 * k; GUI.color = new Color(1, .75f, .8f, .5f); GUI.Label(new Rect(x, y, 460 * k, 34 * k), LINES[i % LINES.Length], small); }
        string line = t < 7 ? LINES[0] : t > LONG - 5 ? REAL : LINES[(int)(t / 1.4f) % LINES.Length]; big.fontSize = (int)(((t > LONG - 5 ? 44 : 62) + 6 * Mathf.Sin(t * 14)) * k); var r = new Rect(Mathf.Sin(t * 31) * 12 * k, Mathf.Cos(t * 27) * 9 * k, Screen.width, Screen.height); GUI.color = Color.black; GUI.Label(new Rect(r.x + 4 * k, r.y + 4 * k, r.width, r.height), line, big); GUI.color = Color.white; GUI.Label(r, line, big);
    }
}
