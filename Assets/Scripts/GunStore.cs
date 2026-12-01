using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Silver State Arms: one page per kind of weapon (Up/Down), what you can do with it (Left/Right, Enter): buy, ammunition, attachments.
// The weapon turns in front of a little camera of its own far below the city. The panel itself is in RobberyHud.cs.
public static class GunStore
{
    public class Cat { public string name; public Gun gun; public bool armor, rob; }
    public class Act { public string label, note; public int price; public bool done; public System.Func<string> buy; }
    public static readonly List<Cat> cats = new List<Cat>(); public static readonly List<Act> acts = new List<Act>(); public static int cat, act; public static bool Open { get; private set; } public static string Status => checkT > 0 ? "Running the background check" + new string('.', 1 + (int)(Time.unscaledTime * 4) % 3) : status; public static StoreSpot store;
    static string status = "", after; static float checkT; static int frame; static Game G => Game.I; public static Cat Now => cats[Mathf.Clamp(cat, 0, cats.Count - 1)];
    static readonly string[] CHECK = { "Clean. Suspiciously clean.", "They asked whether you are nice. I said you seem nice.", "Passed. The fax machine says hello.", "Nothing on file. The file is on fire, but there is nothing on it.", "Approved. Please read the manual. Nobody does." };

    public static void Begin(StoreSpot s) { try { Fill(s); } catch (System.Exception x) { Debug.LogException(x); Shops.Close(); } }
    static void Fill(StoreSpot s)
    {
        store = s; Open = true; cat = act = 0; status = ""; checkT = 0; frame = Time.frameCount; cats.Clear(); cats.Add(new Cat { name = "Pistol", gun = Gun.Pistol }); cats.Add(new Cat { name = "Revolver", gun = Gun.Revolver }); cats.Add(new Cat { name = "SMG", gun = Gun.Smg }); cats.Add(new Cat { name = "Shotgun", gun = Gun.Shotgun }); cats.Add(new Cat { name = "Carbine", gun = Gun.Rifle }); cats.Add(new Cat { name = "Launcher", gun = Gun.Launcher }); cats.Add(new Cat { name = "Grenades", gun = Gun.Grenade }); if (G.player.has[(int)Gun.Plasma]) cats.Add(new Cat { name = "Plasma", gun = Gun.Plasma }); cats.Add(new Cat { name = "Body armor", armor = true }); if (Robbery.CanRob(s)) cats.Add(new Cat { name = "Rob the place", rob = true });
        Build(); G.hud.ShowGuns(true);
    }
    public static void End() { if (!Open) return; Open = false; if (cam) cam.enabled = false; foreach (var l in lights) if (l) l.enabled = false; G.hud.ShowGuns(false); }
    public static string Info(Gun g) => g == Gun.Pistol ? "Fifteen rounds of 9 mm. Can be fired from a car." : g == Gun.Revolver ? "Six rounds that knock people off their feet. Can be fired from a car." : g == Gun.Smg ? "Fast and compact, thirty rounds. Can be fired from a car." : g == Gun.Shotgun ? "Seven shells. Nobody argues with it up close." : g == Gun.Rifle ? "Accurate automatic carbine with a thirty-round magazine." : g == Gun.Launcher ? "One rocket at a time. Stops cars, helicopters, tanks and vault doors." : g == Gun.Grenade ? "Pull, throw, run. Press G to throw one at any time." : "The visitors left it. We only sell what we think it eats.";
    public static string Text => Now.rob ? "Everything in here is worth money, and you are the one holding the gun." : Now.armor ? "Stops most of a bullet until it wears out." : Info(Now.gun);
    public static string Carried { get { var c = Now; if (c.rob || c.armor) return c.armor ? (Armor.suit.Length > 0 ? $"{Armor.Of(Armor.suit).name}: {Mathf.RoundToInt(G.armor)} of {Armor.Max:0}" : "Nothing under your shirt") + (Armor.helmet > 0 ? ", helmet" : "") : ""; int i = (int)c.gun; if (c.gun == Gun.Grenade) return $"You carry {G.player.ammo[6]}"; return G.player.has[i] ? $"{G.player.clip[i]} loaded, {G.player.ammo[i]} spare" : "Not yours yet"; } }
    static int Most(Gun g) => g == Gun.Launcher ? 9 : g == Gun.Shotgun ? 84 : g == Gun.Pistol ? 180 : 360;
    static void Build()
    {
        acts.Clear(); var c = Now; var p = G.player; void A(string label, string note, int price, System.Func<string> buy, bool done = false) => acts.Add(new Act { label = label, note = note, price = price, buy = buy, done = done });
        if (c.rob) A("HOLD IT UP", "two or three guns and the till", 0, () => { var s = store; Shops.Close(); Robbery.BeginAt(s); return ""; });
        else if (c.armor) foreach (var it in Armor.ALL) { if (it.kind != Arsenal.Kind.Normal) continue; var q = it; bool got = Armor.Has(q.id), full = got && Armor.Left(q.id) > .98f, worse = q.id == "vest" && (Armor.suit == "plate" || Armor.suit == "bulwark" || Armor.suit == "exo") || q.id == "plate" && (Armor.suit == "bulwark" || Armor.suit == "exo"); A(q.name.ToUpper(), got ? "mend it" : q.id == "helmet" ? "three head shots" : $"{q.points:0} points", got ? q.refill : q.price, () => { Armor.Give(q.id); return q.name + " fitted."; }, full || worse); }
        else if (c.gun == Gun.Grenade) { var d = Combat.Def(Gun.Grenade); A("THREE", "+3 grenades", d.packPrice, () => { p.Give(Gun.Grenade, 3); return "+3 grenades"; }, p.ammo[6] >= 24); int need = Mathf.Max(0, 12 - p.ammo[6]); A("A DOZEN", $"+{need} grenades", Mathf.CeilToInt(need / 3f) * d.packPrice, () => { p.Give(Gun.Grenade, need); return $"+{need} grenades"; }, need == 0); }
        else
        {
            var g = c.gun; int i = (int)g; var d = Combat.Def(g);
            if (!p.has[i]) A("BUY", $"with {d.mag * 3} rounds", d.price, () => { p.Give(g, d.mag * 3); p.Select(g); checkT = 1.1f; after = CHECK[Random.Range(0, CHECK.Length)] + $" {d.name} bought, with {d.mag * 3} rounds."; return after; });
            else
            {
                int have = p.clip[i] + p.ammo[i], need = Mathf.Max(0, Most(g) - have), packs = Mathf.CeilToInt(need / (float)Mathf.Max(1, d.pack)); A("AMMO", $"+{d.pack} rounds", d.packPrice, () => { p.Give(g, d.pack); return $"+{d.pack} rounds"; }, have >= Most(g) * 3); A("FILL UP", need > 0 ? $"+{need} rounds" : "nothing more fits", packs * d.packPrice, () => { p.Give(g, need); return $"+{need} rounds"; }, need == 0);
                void M(GunMod m, string n, string note) { if (!GunMods.Fits(g, m)) return; bool got = GunMods.Has(g, m); A(n, got ? "fitted" : note, GunMods.Price(g, m), () => { GunMods.Fit(g, m); dirty = true; return $"{char.ToUpper(n[0])}{n.Substring(1).ToLower()} fitted to the {d.name.ToLower()}."; }, got); } M(GunMod.Suppressor, "SUPPRESSOR", "hardly anybody hears it"); M(GunMod.Magazine, "EXTENDED MAG", $"{Mathf.CeilToInt(d.mag * 1.5f)} rounds"); M(GunMod.Sight, "REFLEX SIGHT", "half the spread");
            }
        }
        act = Mathf.Clamp(act, 0, acts.Count - 1); Preview();
    }
    public static void Pick(int c) { if (c < 0 || c >= cats.Count) return; if (c != cat) { cat = c; act = 0; status = ""; Build(); Sfx.Play(Sfx.Click, .5f); } }
    public static void PickAct(int a) { if (a < 0 || a >= acts.Count) return; if (a == act) Buy(); else { act = a; Sfx.Play(Sfx.Click, .5f); } }
    public static void Buy()
    {
        if (acts.Count == 0) return; var a = acts[act]; if (a.done) { status = a.note == "fitted" ? "Already fitted." : "You have all you can carry."; Sfx.Play(Sfx.Dry, .5f); return; } if (G.money < Promo.Cash(a.price)) { status = "Not enough cash."; Sfx.Play(Sfx.Dry, .5f); return; } string n = $"{Now.name} {a.label}".ToLower(); int price = a.price; var r = a.buy(); if (r == null) { status = "You do not need that."; return; } if (!Open) return; G.money -= price; status = r; Sfx.Play(Sfx.Cash, .7f); Bus.Emit("store.bought", n); Build();
    }
    public static void Update() { try { Keys(); } catch (System.Exception x) { Debug.LogException(x); Shops.Close(); } }
    static void Keys()
    {
        if (!Open) return; checkT -= Time.unscaledDeltaTime; Turn(); var k = Keyboard.current; if (k == null || Time.frameCount == frame) return;
        if (k.escapeKey.wasPressedThisFrame || k.eKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame) { Shops.Close(); return; } int n = cats.Count; if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) Pick((cat + 1) % n); if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) Pick((cat + n - 1) % n);
        if (acts.Count > 1) { if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) { act = (act + 1) % acts.Count; Sfx.Play(Sfx.Click, .5f); } if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) { act = (act + acts.Count - 1) % acts.Count; Sfx.Play(Sfx.Click, .5f); } }
        if (k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Buy(); else { var m = Mouse.current; if (m != null && m.leftButton.wasPressedThisFrame && !Gfx.testing) { G.hud.GunsAt(m.position.ReadValue(), out int c, out int a); if (c >= 0) Pick(c); else if (a >= 0) PickAct(a); } }
    }

    // ------------------------------------------------------------------ the preview
    static GameObject root, pivot, model; static Camera cam; static readonly Light[] lights = new Light[3]; public static RenderTexture tex; static string shown; static bool dirty; static Material cloth, plate;
    static void Preview()
    {
        if (!root)
        {
            root = new GameObject("Gun preview"); root.transform.position = new Vector3(0, -3000, 0); pivot = new GameObject("pivot"); pivot.transform.SetParent(root.transform, false); tex = new RenderTexture(832, 528, 16) { antiAliasing = 4, name = "Gun preview" }; cam = new GameObject("Gun camera").AddComponent<Camera>(); cam.transform.SetParent(root.transform, false); cam.cullingMask = 1 << World.MapLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.052f, .055f, .064f, 1); cam.fieldOfView = 22; cam.nearClipPlane = .05f; cam.farClipPlane = 12; cam.targetTexture = tex; cam.depth = -12; cam.allowHDR = false; cam.allowMSAA = true; var md = cam.GetUniversalAdditionalCameraData(); md.renderPostProcessing = false; md.renderShadows = false;
            (Vector3 p, Color c, float i)[] L = { (new Vector3(.9f, 1.3f, -1.5f), new Color(1f, .93f, .82f), 7f), (new Vector3(-1.4f, .7f, 1.2f), new Color(.62f, .78f, 1f), 9f), (new Vector3(-1.1f, .2f, -1.6f), new Color(1f, .8f, .6f), 2.5f) }; for (int i = 0; i < 3; i++) { var l = new GameObject("light").AddComponent<Light>(); l.transform.SetParent(root.transform, false); l.transform.localPosition = L[i].p; l.type = LightType.Point; l.range = 6; l.color = L[i].c; l.intensity = L[i].i; l.shadows = LightShadows.None; lights[i] = l; }
        }
        cam.enabled = true; foreach (var l in lights) l.enabled = true; var c = Now; string want = c.rob ? "rob" : c.armor ? "armor" : Combat.Def(c.gun).model; if (want == shown && model && !dirty) return; shown = want; dirty = false; if (model) Object.Destroy(model); pivot.transform.localRotation = Quaternion.identity; model = c.armor ? Vest() : c.rob ? LootBag.Model() : Combat.Model(want, pivot.transform); if (!model) return; model.transform.SetParent(pivot.transform, false); model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity; if (!c.armor && !c.rob) GunMods.Dress(model.transform, c.gun); Game.SetLayer(model, World.MapLayer);
        bool first = true; var b = new Bounds(); foreach (var r in model.GetComponentsInChildren<MeshRenderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); } if (first) return; model.transform.localPosition = pivot.transform.position - b.center; float size = Mathf.Max(b.size.x, b.size.z, b.size.y * 1.5f), d = size * .62f / Mathf.Tan(11 * Mathf.Deg2Rad) / 1.45f + size * .4f; cam.transform.localPosition = new Vector3(0, d * .16f, -d); cam.transform.localRotation = Quaternion.LookRotation(-cam.transform.localPosition); float k = Mathf.Max(.35f, size); for (int i = 0; i < 3; i++) lights[i].intensity = new[] { 7f, 9f, 2.5f }[i] * Mathf.Clamp(k, .5f, 1.4f);
    }
    static void Turn() { if (pivot) pivot.transform.localRotation = Quaternion.Euler(0, 90 + Mathf.Sin(Time.unscaledTime * .55f) * 62, Mathf.Sin(Time.unscaledTime * .8f) * 2); }
    static GameObject Vest()
    {
        if (!cloth) { cloth = Mats.Lit(new Color(.055f, .06f, .07f), .18f); plate = Mats.Lit(new Color(.10f, .105f, .12f), .3f); } var g = new GameObject("vest"); var a = new MB(); foreach (float z in new[] { -.11f, .11f }) { a.BoxC(new Vector3(0, 0, z), new Vector3(.40f, .44f, .055f), .25f, true, true); foreach (float x in new[] { -.135f, .135f }) a.BoxC(new Vector3(x, .25f, z * .9f), new Vector3(.09f, .12f, .05f), .25f, true, true); } foreach (float x in new[] { -.135f, .135f }) a.BoxC(new Vector3(x, .31f, 0), new Vector3(.09f, .035f, .24f), .25f, true, true); foreach (float x in new[] { -.205f, .205f }) a.BoxC(new Vector3(x, -.06f, 0), new Vector3(.03f, .26f, .22f), .25f, true, true); a.Build("cloth", cloth, g.transform); var b = new MB(); foreach (float z in new[] { -.145f, .145f }) { b.BoxC(new Vector3(0, .04f, z), new Vector3(.27f, .27f, .03f), .25f, true, true); foreach (float x in new[] { -.11f, 0, .11f }) b.BoxC(new Vector3(x, -.15f, z), new Vector3(.085f, .11f, .04f), .25f, true, true); } b.Build("plates", plate, g.transform); return g;
    }
}
