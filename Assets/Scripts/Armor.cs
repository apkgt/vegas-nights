using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// What you wear: one suit (vest, plate carrier, bomb suit or powered frame), a helmet, an army shield in the left hand and an energy field.
// G.armor stays the number that everybody reads; Armor says how much it can be, what it stops and what it looks like.
public static class Armor
{
    public class Item { public string id, name, text; public Arsenal.Kind kind; public int price, refill; public float points; }
    public static readonly Item[] ALL =
    {
        new Item { id = "vest", name = "Kevlar vest", kind = Arsenal.Kind.Normal, price = 400, refill = 150, points = 50, text = "A soft vest under the shirt. Takes the worst of it." },
        new Item { id = "plate", name = "Plate carrier", kind = Arsenal.Kind.Normal, price = 1600, refill = 500, points = 100, text = "Ceramic plates, front and back. Heavy, worth it." },
        new Item { id = "helmet", name = "Ballistic helmet", kind = Arsenal.Kind.Normal, price = 900, refill = 300, points = 3, text = "Three hits to the head that do not count." },
        new Item { id = "bulwark", name = "Bulwark suit", kind = Arsenal.Kind.Military, price = 12000, refill = 2500, points = 250, text = "Made for people who walk towards bombs. Explosions hurt half as much. Running is a memory." },
        new Item { id = "rampart", name = "Rampart shield", kind = Arsenal.Kind.Military, price = 9000, refill = 2200, points = 400, text = "An army shield with a window. Stops everything from the front, with a pistol in the other hand." },
        new Item { id = "exo", name = "Titan frame", kind = Arsenal.Kind.Secret, price = 45000, refill = 6000, points = 300, text = "A powered frame nobody is supposed to have. Harder punches, higher jumps, falls that do not matter." },
        new Item { id = "halo", name = "Halo field", kind = Arsenal.Kind.Alien, price = 40000, refill = 5000, points = 150, text = "A field that swallows what hits it and fills up again when you are left alone." },
    };
    public static Item Of(string id) { foreach (var i in ALL) if (i.id == id) return i; return null; }
    static Game G => Game.I; static readonly string[] SUITS = { "vest", "plate", "bulwark", "exo" };
    public static string suit = ""; public static int helmet; public static float shield, halo; public static bool hasShield, hasHalo, stowed; static float haloT, flash, crackT; public static float Max => suit.Length > 0 ? Of(suit).points : 100; public static float ShieldK => Mathf.Clamp01(shield / 400); public static float HaloK => Mathf.Clamp01(halo / 150); public static int Blocked, Saved; public static bool inBlast;
    public static bool Exo => suit == "exo" && G.armor > 0; public static bool Bulwark => suit == "bulwark" && G.armor > 0;
    public static bool Has(string id) => id == "helmet" ? helmet > 0 : id == "rampart" ? hasShield : id == "halo" ? hasHalo : suit == id;
    public static float Left(string id) => id == "helmet" ? helmet / 3f : id == "rampart" ? hasShield ? ShieldK : 0 : id == "halo" ? hasHalo ? 1 : 0 : suit == id && G ? Mathf.Clamp01(G.armor / Of(id).points) : 0;
    public static void Give(string id)
    {
        var it = Of(id); if (it == null || !G) return; bool had = Has(id); if (id == "helmet") helmet = 3; else if (id == "rampart") { hasShield = true; shield = 400; stowed = false; } else if (id == "halo") { hasHalo = true; halo = 150; } else { suit = id; G.armor = it.points; } Sfx.Play(Sfx.Clang, .4f, .7f); G.hud.Toast((had ? "MENDED: " : "") + it.name.ToUpper(), new Color(.45f, .75f, 1f)); Dress();
    }
    public static void Reset() { suit = ""; helmet = 0; shield = halo = 0; hasShield = hasHalo = stowed = false; if (G) G.armor = 0; Dress(); }
    // a vest found, fitted or given by a mission: the old way of setting G.armor
    public static void Watch() { if (!G || !G.player) return; if (suit.Length == 0 && G.armor > 0) { suit = G.armor > 50 ? "plate" : "vest"; Dress(); } if (suit.Length > 0 && G.armor <= 0) { suit = ""; Dress(); } if (suit.Length > 0 && G.armor > Max) G.armor = Max; if (suit == "vest" && G.armor > 50) { suit = "plate"; Dress(); } }

    // ------------------------------------------------------------------ getting hit. Returns what is left for the player
    public static bool Facing(Vector3 from) { var p = G.player; if (!hasShield || stowed || !ShieldUp) return false; var d = from - p.transform.position; d.y = 0; return d.sqrMagnitude > .04f && Vector3.Angle(p.transform.forward, d) < (p.crouching ? 80 : 66); }
    public static bool ShieldUp => hasShield && !stowed && shield > 0 && !G.player.InCar && !G.player.IsDown && !G.player.Swimming && !G.player.Reloading && OneHand(G.player.gun); public static bool OneHand(Gun g) => g == Gun.Fists || g == Gun.Pistol || g == Gun.Revolver || g == Gun.Smg;
    public static float Take(float dmg, Vector3 from, bool blast)
    {
        if (dmg <= 0) return 0; if (Facing(from) ) { float q = Mathf.Min(shield, dmg * (blast ? 1.2f : 1)); shield -= q; dmg -= q / (blast ? 1.2f : 1); Blocked++; ArmorLook.Struck(from); if (shield <= 0) { hasShield = false; Sfx.At(Sfx.GlassBig, G.PlayerPos + Vector3.up, 1, .9f, 60); G.hud.Toast("YOUR SHIELD IS GONE", new Color(1, .5f, .4f)); Dress(); } if (dmg <= .01f) return 0; }
        if (hasHalo) { haloT = 5; if (halo > 0) { float q = Mathf.Min(halo, dmg); halo -= q; dmg -= q; flash = 1; ArmorLook.Flash(from, halo > 0); if (halo <= 0) Sfx.At(Sfx.PlasmaHit, G.PlayerPos + Vector3.up, .9f, .6f, 60); if (dmg <= .01f) return 0; } }
        if (blast && Bulwark) dmg *= .5f;
        // the helmet: now and then a round to the head
        if (!blast && helmet > 0 && dmg > 9 && Random.value < .16f) { helmet--; Saved++; Sfx.At(Sfx.Clang, G.PlayerPos + Vector3.up * 1.7f, .9f, 1.3f, 30); if (helmet == 0) { G.hud.Toast("HELMET BROKEN", new Color(1, .6f, .4f)); Dress(); } return 0; }
        float share = suit == "bulwark" || suit == "exo" ? .88f : suit == "plate" ? .78f : .72f, a = Mathf.Min(G.armor, dmg * share); G.armor -= a; return dmg - a;
    }
    public static float Pace => suit == "bulwark" && G.armor > 0 ? .74f : ShieldUp ? .9f : 1; public static float Punch => Exo ? 2.6f : 1; public static float Jump => Exo ? 1.45f : 1; public static float FallSafe => Exo ? 14.2f : 0;      // FallSafe: how fast one may land (10 m)
    public static void Busted() { Reset(); } public static void Died() { Reset(); }
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; Watch(); if (hasHalo && halo < 150) { haloT -= dt; if (haloT <= 0) halo = Mathf.Min(150, halo + dt * 30); } flash = Mathf.MoveTowards(flash, 0, dt * 2); ArmorLook.Tick(dt);
    }
    // ------------------------------------------------------------------ saved: "suit:points", "helmet:n", "shield:n", "halo:n"
    public static void Write(SaveData d) { d.armor.Clear(); if (suit.Length > 0) d.armor.Add($"{suit}:{Mathf.RoundToInt(G.armor)}"); if (helmet > 0) d.armor.Add("helmet:" + helmet); if (hasShield) d.armor.Add("rampart:" + Mathf.RoundToInt(shield)); if (hasHalo) d.armor.Add("halo:" + Mathf.RoundToInt(halo)); }
    public static void Read(SaveData d)
    {
        suit = ""; helmet = 0; hasShield = hasHalo = stowed = false; shield = halo = 0; if (d == null || d.armor == null) { Dress(); return; } foreach (var s in d.armor) { var f = (s ?? "").Split(':'); if (f.Length != 2 || !int.TryParse(f[1], out int n)) continue; if (f[0] == "helmet") helmet = Mathf.Clamp(n, 0, 3); else if (f[0] == "rampart") { hasShield = n > 0; shield = Mathf.Clamp(n, 0, 400); } else if (f[0] == "halo") { hasHalo = true; halo = Mathf.Clamp(n, 0, 150); } else if (System.Array.IndexOf(SUITS, f[0]) >= 0 && n > 0) { suit = f[0]; G.armor = Mathf.Clamp(n, 0, Of(suit).points); } } Dress();
    }
    public static void Dress() => ArmorLook.Dress();
}

// What it looks like on the body: the vest and helmet meshes of the model, plates and struts on the bones, the shield in the hand, the field.
public static class ArmorLook
{
    static Game G => Game.I; static string worn = "?"; static readonly List<GameObject> parts = new List<GameObject>(); static GameObject shield, field; static Material fieldM, black, steel, cloth, glass, glow, soft; static float flash; static Transform hand; static readonly List<GameObject> marks = new List<GameObject>();
    static void Mats0() { if (black) return; black = Mats.Lit(new Color(.045f, .047f, .05f), .3f); steel = Mats.Lit(new Color(.30f, .31f, .33f), .6f, .9f); cloth = Mats.Lit(new Color(.13f, .14f, .12f), .15f); soft = Mats.Lit(new Color(.18f, .19f, .21f), .12f); glass = Mats.Glass(new Color(.35f, .45f, .5f, .35f)); glow = Mats.Emissive(new Color(.02f, .05f, .08f), new Color(.2f, .75f, 1.3f) * 1.6f, .6f); }
    public static void Dress()
    {
        if (!G || !G.player || !G.player.body) return; string key = Armor.suit + (Armor.helmet > 0 ? "+h" : "") + (Armor.hasShield ? "+s" : "") + (Armor.hasHalo ? "+o" : ""); if (key == worn && G.player.body == last) return; worn = key; last = G.player.body; Mats0(); foreach (var p in parts) if (p) Object.Destroy(p); parts.Clear(); if (shield) Object.Destroy(shield); shield = null; marks.Clear(); var b = G.player.body; bool vest = Armor.suit.Length > 0 && Armor.suit != "exo", helm = Armor.helmet > 0 || Armor.suit == "bulwark";
        foreach (var r in b.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (r.name == "Acc_Vest") { r.enabled = vest; if (vest) { r.sharedMaterial = Armor.suit == "vest" ? soft : Armor.suit == "bulwark" ? cloth : black; r.updateWhenOffscreen = false; } } else if (r.name == "Acc_Helmet") { r.enabled = helm; if (helm) r.sharedMaterial = Armor.suit == "bulwark" ? cloth : black; } }
        if (Armor.suit == "plate") { Box(b, "chest", new Vector3(0, .06f, .145f), new Vector3(.27f, .27f, .035f), black); Box(b, "chest", new Vector3(0, .06f, -.135f), new Vector3(.27f, .29f, .035f), black); for (int i = -1; i <= 1; i++) Box(b, "chest", new Vector3(i * .085f, -.055f, .175f), new Vector3(.07f, .11f, .035f), cloth); }
        if (Armor.suit == "bulwark")
        {
            Box(b, "chest", new Vector3(0, .07f, .15f), new Vector3(.36f, .34f, .05f), cloth); Box(b, "chest", new Vector3(0, .07f, -.145f), new Vector3(.36f, .36f, .05f), cloth); Box(b, "chest", new Vector3(0, .235f, .03f), new Vector3(.30f, .07f, .24f), black); foreach (var s in new[] { "L", "R" }) { float x = s == "L" ? -1 : 1; Limb(b, "upperarm." + s, "forearm." + s, .078f, cloth, .02f, .80f); Limb(b, "forearm." + s, "hand." + s, .062f, cloth, .02f, .80f); Limb(b, "thigh." + s, "shin." + s, .112f, cloth, .04f, .92f); Limb(b, "shin." + s, "foot." + s, .084f, cloth, .04f, .90f); Cap(b, "shin." + s, .088f); Cap(b, "forearm." + s, .066f); Shoulder(b, s); }
        }
        if (Armor.suit == "exo")
        {
            Box(b, "chest", new Vector3(0, .04f, -.145f), new Vector3(.22f, .34f, .07f), steel); Box(b, "chest", new Vector3(0, .05f, -.185f), new Vector3(.10f, .16f, .02f), glow); Box(b, "hips", new Vector3(0, .02f, -.11f), new Vector3(.30f, .10f, .06f), steel); Box(b, "chest", new Vector3(0, .13f, .13f), new Vector3(.26f, .05f, .03f), steel);
            foreach (var s in new[] { "L", "R" }) { float x = s == "L" ? -1 : 1; Strut(b, "upperarm." + s, "forearm." + s, x * .075f); Strut(b, "forearm." + s, "hand." + s, x * .06f); Strut(b, "thigh." + s, "shin." + s, x * .105f); Strut(b, "shin." + s, "foot." + s, x * .085f); }
        }
        if (Armor.hasShield) { MakeShield(); ArmorArm.On(b); } foreach (var p in parts) Game.SetLayer(p, G.player.gameObject.layer);
    }
    static HumanBody last;
    // the directions of the trunk as it is right now, so that a plate sits right whatever the pose is while it is put on
    static Quaternion Frame(HumanBody b, string bone) { string l = bone == "hips" ? "thigh.L" : "upperarm.L", r = bone == "hips" ? "thigh.R" : "upperarm.R", u = bone == "hips" ? "spine" : "neck", o = bone == "hips" ? "hips" : "chest"; Transform L = b.Bone(l), R = b.Bone(r), U = b.Bone(u), O = b.Bone(o); if (!L || !R || !U || !O) return b.transform.rotation; var rt = (R.position - L.position).normalized; var up = (U.position - O.position).normalized; var f = Vector3.Cross(rt, up); return f.sqrMagnitude < .01f ? b.transform.rotation : Quaternion.LookRotation(f.normalized, up); }
    // a box on a bone, in the directions of the trunk
    static GameObject Part(HumanBody b, string bone, MB mb, Material m, Vector3 at, Quaternion q) { var t = b.Bone(bone); if (!t) return null; var g = mb.Build("armor", m, null, true); g.transform.SetParent(t, true); var fr = Frame(b, bone); g.transform.SetPositionAndRotation(t.position + fr * at, fr * q); var ls = t.lossyScale; g.transform.localScale = new Vector3(1 / Mathf.Max(.01f, ls.x), 1 / Mathf.Max(.01f, ls.y), 1 / Mathf.Max(.01f, ls.z)); parts.Add(g); return g; }
    static void Box(HumanBody b, string bone, Vector3 at, Vector3 size, Material m) { var mb = new MB(); mb.BoxC(Vector3.zero, size, .25f, true, true); Part(b, bone, mb, m, at, Quaternion.identity); }
    static void Limb(HumanBody b, string bone, string next, float r, Material m, float t0, float t1) { var a = b.Bone(bone); var c = b.Bone(next); if (!a || !c) return; var d = c.position - a.position; var mb = new MB(); mb.Cyl(Vector3.zero, r, r * .86f, d.magnitude * (t1 - t0), 12); var g = mb.Build("armor", m, null, true); g.transform.SetParent(a, true); g.transform.SetPositionAndRotation(a.position + d * t0, Quaternion.FromToRotation(Vector3.up, d)); var ls = a.lossyScale; g.transform.localScale = new Vector3(1 / Mathf.Max(.01f, ls.x), 1 / Mathf.Max(.01f, ls.y), 1 / Mathf.Max(.01f, ls.z)); parts.Add(g); }
    static void Round(HumanBody b, string bone, float r, Vector3 off, Vector3 squash, Material m) { var t = b.Bone(bone); if (!t) return; var g = ExoticFx.Ball(null, m, r); g.name = "armor"; var mr = g.GetComponent<MeshRenderer>(); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true; g.transform.SetParent(t, true); g.transform.SetPositionAndRotation(t.position + off, Frame(b, "chest")); var ls = t.lossyScale; g.transform.localScale = new Vector3(squash.x / ls.x, squash.y / ls.y, squash.z / ls.z) * r * 2; parts.Add(g); }
    static void Cap(HumanBody b, string bone, float r) => Round(b, bone, r, Vector3.zero, Vector3.one, black); static void Shoulder(HumanBody b, string s) => Round(b, "upperarm." + s, .105f, Frame(b, "chest") * new Vector3(s == "L" ? -.012f : .012f, .02f, 0), new Vector3(.95f, .9f, 1.05f), black);
    static void Strut(HumanBody b, string bone, string next, float side) { var a = b.Bone(bone); var c = b.Bone(next); if (!a || !c) return; var d = c.position - a.position; var off = Frame(b, "chest") * Vector3.right * side; var mb = new MB(); mb.Cyl(Vector3.zero, .016f, .013f, d.magnitude, 8); mb.Cyl(new Vector3(0, -.025f, 0), .032f, .032f, .05f, 10); var g = mb.Build("armor", steel, null, true); g.transform.SetParent(a, true); g.transform.SetPositionAndRotation(a.position + off, Quaternion.FromToRotation(Vector3.up, d)); var ls = a.lossyScale; g.transform.localScale = new Vector3(1 / Mathf.Max(.01f, ls.x), 1 / Mathf.Max(.01f, ls.y), 1 / Mathf.Max(.01f, ls.z)); parts.Add(g); }
    static void MakeShield()
    {
        shield = new GameObject("rampart"); var mb = new MB(); const int N = 8; const float W = .62f, H = 1.12f, R = .75f; for (int i = 0; i < N; i++) { float a0 = ((float)i / N - .5f) * W / R, a1 = ((float)(i + 1) / N - .5f) * W / R; Vector3 P(float a, float y, float d) => new Vector3(Mathf.Sin(a) * (R - d), y, Mathf.Cos(a) * (R - d) - R); void Seg(float y0, float y1) { mb.Quad(P(a1, y0, 0), P(a1, y1, 0), P(a0, y1, 0), P(a0, y0, 0)); mb.Quad(P(a0, y0, .022f), P(a0, y1, .022f), P(a1, y1, .022f), P(a1, y0, .022f)); mb.Quad(P(a0, y1, 0), P(a1, y1, 0), P(a1, y1, .022f), P(a0, y1, .022f)); mb.Quad(P(a1, y0, 0), P(a0, y0, 0), P(a0, y0, .022f), P(a1, y0, .022f)); } bool win = i >= 2 && i < N - 2; Seg(-.62f, win ? .16f : H - .62f); if (win) Seg(.36f, H - .62f); if (i == 0) mb.Quad(P(a0, -.62f, 0), P(a0, H - .62f, 0), P(a0, H - .62f, .022f), P(a0, -.62f, .022f)); if (i == N - 1) mb.Quad(P(a1, -.62f, .022f), P(a1, H - .62f, .022f), P(a1, H - .62f, 0), P(a1, -.62f, 0)); }
        mb.Build("plate", Mats.Lit(new Color(.085f, .09f, .095f), .42f, .35f), shield.transform, true); var g = new MB(); for (int i = 2; i < N - 2; i++) { float a0 = ((float)i / N - .5f) * W / R, a1 = ((float)(i + 1) / N - .5f) * W / R; Vector3 P(float a, float y) => new Vector3(Mathf.Sin(a) * (R - .011f), y, Mathf.Cos(a) * (R - .011f) - R); g.Quad(P(a1, .16f), P(a1, .36f), P(a0, .36f), P(a0, .16f)); g.Quad(P(a0, .16f), P(a0, .36f), P(a1, .36f), P(a1, .16f)); } g.Build("window", glass, shield.transform, false); var h = new MB(); h.BoxC(new Vector3(0, -.02f, -.06f), new Vector3(.16f, .03f, .03f), .25f, true, true); h.BoxC(new Vector3(0, -.28f, -.055f), new Vector3(.20f, .10f, .02f), .25f, true, true); h.Build("handle", black, shield.transform, true); Game.SetLayer(shield, G.player.gameObject.layer);
    }
    static bool veiled; public static void Veil(bool on) { if (on == veiled) return; veiled = on; foreach (var p in parts) if (p) p.SetActive(!on); if (G.player && G.player.body) foreach (var r in G.player.body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (r.name == "Acc_Vest") r.enabled = !on && Armor.suit.Length > 0 && Armor.suit != "exo"; if (r.name == "Acc_Helmet") r.enabled = !on && (Armor.helmet > 0 || Armor.suit == "bulwark"); } }
    public static void Hide() { if (shield && shield.activeSelf) shield.SetActive(false); }
    // a round against the shield: a mark and sparks
    public static void Struck(Vector3 from) { if (!shield) return; var p = shield.transform.position + shield.transform.right * Random.Range(-.24f, .24f) + Vector3.up * Random.Range(-.35f, .35f); var d = (from - p).normalized; Fx.Scrape(p + d * .05f, d, 6); Sfx.At(Sfx.Clang, p, .8f, Random.Range(.7f, .9f), 45); if (marks.Count < 26) { var m = ExoticFx.Card(shield.transform, black, Random.Range(.02f, .04f)); m.transform.position = p + shield.transform.forward * .012f; m.transform.rotation = shield.transform.rotation * Quaternion.Euler(0, 180, 0); marks.Add(m); } G.rig.shake = Mathf.Max(G.rig.shake, .10f); }
    public static void Flash(Vector3 from, bool holds) { flash = 1; Fx.Light(G.PlayerPos + Vector3.up * 1.2f, new Color(.35f, .8f, 1f), 5, 6, .2f); Sfx.At(Sfx.PlasmaHit, G.PlayerPos + Vector3.up, .4f, holds ? 1.6f : .8f, 30); }
    public static void Tick(float dt)
    {
        var p = G.player; if (!p || !p.body) return; if (p.body != last) { worn = "?"; Dress(); }
        if (Armor.hasHalo && (flash > 0 || Armor.halo < 150)) { if (!field) { fieldM = ExoticFx.Make(2, new Color(.3f, .75f, 1f), 1.5f, 1, 1); field = ExoticFx.Ball(null, fieldM, 1); } field.SetActive(flash > .02f || Random.value < .02f); field.transform.position = p.transform.position + Vector3.up * (p.crouching ? .7f : .95f); field.transform.localScale = new Vector3(1.25f, 2.15f, 1.25f); fieldM.SetColor("_Color", new Color(.3f, .75f, 1f) * (.15f + 1.6f * flash)); } else if (field && field.activeSelf) field.SetActive(false);
        flash = Mathf.MoveTowards(flash, 0, dt * 2.4f);
    }
    // after the arms are posed (Armed calls it): the shield on the left arm or on the back, and the left hand on its grip
    public static void Place(HumanBody b, Transform upL, Transform foL, Transform haL, System.Action<Vector3> reach)
    {
        if (!shield || !G || b != G.player.body) return; var p = G.player; bool show = !p.InCar && !p.IsDown && !p.Swimming; if (shield.activeSelf != show) shield.SetActive(show); if (!show) return; var f = p.transform.forward; var r = p.transform.right; var chest = b.Bone("chest"); if (!chest) return;
        if (!Armor.ShieldUp) { shield.transform.SetPositionAndRotation(chest.position - f * .20f + Vector3.up * -.02f, Quaternion.LookRotation(-f, Vector3.up) * Quaternion.Euler(6, 0, 14)); return; }
        bool peek = p.Aiming; var at = chest.position + f * (peek ? .40f : .44f) + r * (peek ? -.24f : -.12f) + Vector3.up * (p.crouching ? -.02f : peek ? -.05f : .0f); var q = Quaternion.LookRotation((f + r * (peek ? -.12f : .04f)).normalized, Vector3.up) * Quaternion.Euler(-3, 0, 0); reach(at - q * Vector3.forward * .13f - Vector3.up * .03f); shield.transform.SetPositionAndRotation(at, q);
    }
}
