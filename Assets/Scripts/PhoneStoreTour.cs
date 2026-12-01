using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

// The sky tour: a little helicopter flies a loop round the Strip with the player in it (so that the streets below stay full of life), the
// camera goes along, the pilot talks. Afterwards you stand where you stood. F lands early.
public class StoreTour : MonoBehaviour
{
    public const int PRICE = 900; const float TIME = 74; static Game G => Game.I; static StoreTour me; public static bool Flying => me; public static float Height => me && me.heli ? me.heli.position.y : 0;
    Transform heli, rotor, tail; Quaternion rotor0, tail0; Vector3 home, centre, at, vel; float homeYaw, t, spin, start, holdT; bool landing, hidden; readonly float[] alt = new float[96]; AudioSource snd; static Material red, red2;
    public static bool Begin(out string why)
    {
        var p = G.player; why = me ? "You are up there already." : G.busy || p.IsDown || G.hud.Talking ? "Not right now." : p.InCar ? "Get out of the car first." : p.Swimming ? "Swim ashore first." : G.wanted > 0 ? "Not with the police after you." : Aliens.Active ? "The sky is taken." : Story.Running ? "Finish your job first." : Friends.date != null ? "Not in the middle of a date." : G.rig.overrideOn && !PhoneCam.On ? "Not right now." : Homes.Inside || Physics.Raycast(p.transform.position + Vector3.up * 2.2f, Vector3.up, 30, Game.GroundMask, QueryTriggerInteraction.Ignore) ? "Step outside first." : !G.heliPolice ? "The helicopter is at the garage." : null;
        if (why != null || !Store.Pay(PRICE, "Sky tour", out why)) return false; Phone.Close(); me = new GameObject("Sky tour").AddComponent<StoreTour>(); me.StartCoroutine(me.Fly()); return true;
    }
    public static void Stop() { if (me) me.Land(); }
    IEnumerator Fly()
    {
        var p = G.player; home = p.transform.position; homeYaw = p.transform.eulerAngles.y; G.hud.NpcFade(1, .55f); for (float f = 0; f < .7f; f += Time.deltaTime) { p.Hold(.4f); if (G.busy || p.IsDown || p.InCar) { Land(); yield break; } yield return null; }
        centre = World.spawn; centre.y = 0; start = Random.value * 6.283f; Roofs(); Build(); hidden = true; p.body.SetVisible(false); p.armed.Show(false); Move(0); G.hud.NpcFade(0, 1.1f); int said = 0;
        for (t = 0; t < TIME && !landing; t += Time.deltaTime)
        {
            if (G.busy || G.wanted > 0 || p.IsDown || p.InCar || G.menu || !G.started) { Land(); yield break; } if ((holdT -= Time.deltaTime) <= 0) { holdT = .25f; p.Hold(.6f); G.hud.Prompt("Press <b>F</b> to land"); } var k = Keyboard.current; if (k != null && k.fKey.wasPressedThisFrame && t > 1 && !G.paused) break; Move(Time.deltaTime); if (t > TIME - 1) G.hud.NpcFade(1, .8f);
            if (said == 0 && t > 2) { said++; G.hud.Say("Pilot", "Welcome aboard. If you feel sick, look at the horizon. If I feel sick, pray."); } else if (said == 1 && t > 16) { said++; G.hud.Say("Pilot", "Down there, four billion dollars of other people's money."); } else if (said == 2 && t > 30) { said++; G.hud.Say("Pilot", "That light on the panel? Been on since March. We call it Kevin."); } else if (said == 3 && t > 44) { said++; G.hud.Say("Pilot", "They say you can see this town from space. Space can not stop looking."); } else if (said == 4 && t > 58) { said++; G.hud.Say("Pilot", "I love this bit. The wind does all the work and I get the tip."); } yield return null;
        }
        G.hud.NpcFade(1, .4f); for (float f = 0; f < .5f; f += Time.deltaTime) { p.Hold(.4f); Move(Time.deltaTime); yield return null; } Land();
    }
    // roofs along the loop: high enough over all of them, without jumps
    Vector3 Loop(float a) => centre + new Vector3(Mathf.Cos(a) * 370, 0, Mathf.Sin(a) * 720);
    void Roofs()
    {
        int n = alt.Length; var r = new float[n]; for (int i = 0; i < n; i++) { var q = Loop(i * Mathf.PI * 2 / n); for (int j = -1; j < 2; j++) { var s = q + (q - centre).normalized * j * 14; if (Physics.Raycast(new Vector3(s.x, 600, s.z), Vector3.down, out var h, 640, Game.GroundMask, QueryTriggerInteraction.Ignore)) r[i] = Mathf.Max(r[i], h.point.y); } } var m = new float[n]; for (int i = 0; i < n; i++) { for (int j = -4; j <= 4; j++) m[i] = Mathf.Max(m[i], r[(i + j + n) % n]); m[i] = Mathf.Max(88, m[i] + 26); } for (int i = 0; i < n; i++) { float s = 0; for (int j = -6; j <= 6; j++) s += m[(i + j + n) % n]; alt[i] = Mathf.Max(s / 13, r[i] + 20); }
    }
    Vector3 Point(float a) { var p = Loop(a); float f = Mathf.Repeat(a / (Mathf.PI * 2), 1) * alt.Length; int i = (int)f % alt.Length; p.y = Mathf.Lerp(alt[i], alt[(i + 1) % alt.Length], f - Mathf.Floor(f)); return p; }
    void Build()
    {
        if (!red) { red = Mats.Paint(new Color(.50f, .035f, .045f)); red2 = Mats.Emissive(new Color(.7f, .04f, .04f), new Color(5, .1f, .1f), .8f); } var go = new GameObject("Tour helicopter"); go.transform.SetParent(transform, false); var model = Object.Instantiate(G.heliPolice, go.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.Euler(0, 180, 0) * model.transform.localRotation;
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) { string n = ms[i] ? ms[i].name.Replace(" (Instance)", "") : ""; ms[i] = n == "Paint" || n == "Paint2" ? red : n.StartsWith("Nav") ? red2 : Car.Common(n); } r.sharedMaterials = ms; } foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        heli = go.transform; rotor = HumanBody.Find(heli, "MainRotor"); tail = HumanBody.Find(heli, "TailRotor"); if (rotor) rotor0 = rotor.localRotation; if (tail) tail0 = tail.localRotation; snd = Sfx.Loop(go, Sfx.Rotor, .5f, 300); if (snd) snd.pitch = 1.05f; at = Point(start);
    }
    void Move(float dt)
    {
        float a = start + t / TIME * Mathf.PI * 2; at = Point(a); var ahead = Point(a + .03f) - at; vel = Vector3.Lerp(vel, ahead.normalized, dt <= 0 ? 1 : 1 - Mathf.Exp(-dt * 2)); var f = vel.normalized; Vector3 inn = centre - at; inn.y = 0; inn.Normalize(); var up = (Vector3.up + inn * .22f).normalized; at += Vector3.up * Mathf.Sin(t * .9f) * .7f; var look = Vector3.ProjectOnPlane(new Vector3(f.x, f.y - .06f, f.z), up); heli.SetPositionAndRotation(at, Quaternion.LookRotation(look.sqrMagnitude > .01f ? look : inn, up)); spin += dt * 1420; if (rotor) rotor.localRotation = Quaternion.AngleAxis(spin, Vector3.up) * rotor0; if (tail) tail.localRotation = Quaternion.AngleAxis(spin * 2.3f, Vector3.right) * tail0;
        var p = G.player; if (p.cc.enabled) p.cc.enabled = false; p.transform.position = at + Vector3.down * .9f; p.transform.rotation = Quaternion.Euler(0, heli.eulerAngles.y, 0);
        // five places to look from
        var fl = new Vector3(f.x, 0, f.z).normalized; Vector3 eye, to; int shot = (int)(t / (TIME / 5)); switch (shot) { case 0: eye = at - fl * 15 + Vector3.up * 4.2f - inn * 5; to = at + fl * 24 + inn * 8; break; case 1: eye = at - inn * 12.5f + Vector3.up * 2.6f + fl * 2; to = at + inn * 30 + Vector3.down * 9; break; case 2: eye = at + fl * 4.6f + Vector3.down * .9f; to = eye + fl * 40 + inn * 26 + Vector3.down * 15; break; case 3: eye = at + fl * 15 - inn * 7 + Vector3.down * 3.2f; to = at + inn * 2 + Vector3.up * .6f; break; default: eye = at - fl * 25 + Vector3.up * 9 - inn * 9; to = centre + Vector3.up * 70 + fl * 120; break; }
        var rig = G.rig; rig.overrideOn = true; rig.ovPos = eye; rig.ovLook = to;
    }
    // back on the ground, wherever the flight ended
    void Land()
    {
        if (landing) return; landing = true; var p = G.player; G.rig.overrideOn = false; G.hud.Prompt(null); if (hidden) { hidden = false; p.body.SetVisible(true); if (!p.InCar && !p.IsDown) { if (!G.busy) { p.Teleport(home + Vector3.up * .05f, homeYaw); G.rig.yaw = homeYaw; } else p.cc.enabled = true; } p.armed.Show(!p.InCar); } G.hud.NpcFade(0, .8f); if (me == this) me = null; Destroy(gameObject);
    }
    void OnDestroy() { if (me == this) { me = null; landing = true; if (G && G.rig) G.rig.overrideOn = false; if (hidden && G && G.player) { G.player.body.SetVisible(true); G.player.cc.enabled = true; } } }
}
