using System.Collections.Generic;
using UnityEngine;

public enum Gun { Fists, Pistol, Smg, Shotgun, Rifle, Launcher, Grenade, Plasma, Revolver, Sniper, Minigun, Mgl, Flamer, Sticky, Rail, Emp, Freeze, Orbital, Vapor, Gravity, Singularity, BananaMinigun, BananaGlock }
// how a trigger works: one shot or a burst; barrels that spin up; a stream; something that has to charge; held on a spot; something that is grabbed
public enum GunStyle { Plain, Spin, Stream, Charge, Paint, Grab }

public class GunDef
{
    public string name, model; public float dmg, rpm, spread, aimSpread, kick, reload, range = 160, muzzle = 1; public float butt, blade, lift; public int mag, pellets = 1, price, pack, packPrice; public bool auto, longGun, plasma; public AudioClip snd; public float pitch = 1, hear = 260; public GunStyle style; public Gun id; public int group, pierce; public bool hip, oneHand, thrown, scope, energy; public float push, charge, rate, walk = 1; public Color glow = Color.white;
}

// Weapon data, hitscan ballistics with body-part hits, explosions and projectiles.
public static class Combat
{
    public const int COUNT = 23; public static readonly GunDef[] DEFS = new GunDef[COUNT];
    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>(); static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Game G => Game.I;
    public static GunDef Def(Gun g) => DEFS[(int)g];

    public static void Init()
    {
        DEFS[0] = new GunDef { name = "Fists", dmg = 14, rpm = 130, range = 1.5f, group = 1 };
        DEFS[1] = new GunDef { name = "Pistol", model = "wpn_pistol", dmg = 30, rpm = 330, spread = 1.9f, aimSpread = .5f, kick = 1.2f, reload = 1.35f, mag = 15, price = 450, pack = 30, packPrice = 40, snd = Sfx.ShotPistol, muzzle = .8f, group = 2, oneHand = true };
        DEFS[2] = new GunDef { name = "SMG", model = "wpn_smg", dmg = 21, rpm = 820, spread = 3.0f, aimSpread = 1.1f, kick = .75f, reload = 1.7f, mag = 30, price = 1600, pack = 60, packPrice = 70, snd = Sfx.ShotSmg, auto = true, longGun = true, muzzle = .85f, butt = .24f, blade = 18, lift = .05f, group = 3, oneHand = true };
        DEFS[3] = new GunDef { name = "Pump Shotgun", model = "wpn_shotgun", dmg = 15, rpm = 68, spread = 4.2f, aimSpread = 3.2f, kick = 3.6f, reload = 2.4f, mag = 7, price = 1200, pack = 14, packPrice = 60, snd = Sfx.ShotShotgun, longGun = true, butt = .255f, blade = 40, lift = .055f, pellets = 9, range = 55, muzzle = 1.4f, group = 4 };
        DEFS[4] = new GunDef { name = "Carbine", model = "wpn_rifle", dmg = 34, rpm = 690, spread = 2.4f, aimSpread = .42f, kick = 1.05f, reload = 1.9f, mag = 30, price = 3400, pack = 60, packPrice = 110, snd = Sfx.ShotRifle, auto = true, longGun = true, butt = .28f, blade = 31, lift = .03f, range = 260, muzzle = 1.15f, hear = 420, group = 5 };
        DEFS[5] = new GunDef { name = "Rocket Launcher", model = "wpn_launcher", dmg = 0, rpm = 40, spread = .6f, aimSpread = .15f, kick = 3, reload = 2.8f, mag = 1, price = 14000, pack = 3, packPrice = 900, snd = Sfx.ShotRocket, longGun = true, blade = 12, range = 400, muzzle = 1.6f, hear = 420, group = 6 };
        DEFS[6] = new GunDef { name = "Grenades", model = "wpn_grenade", dmg = 0, rpm = 55, mag = 1, price = 250, pack = 3, packPrice = 250, group = 7, thrown = true };
        DEFS[7] = new GunDef { name = "Plasma Rifle", model = "wpn_plasma", dmg = 52, rpm = 330, spread = 1.5f, aimSpread = .35f, kick = .8f, reload = 1.7f, mag = 28, price = 25000, pack = 56, packPrice = 400, snd = Sfx.ShotPlasma, auto = true, longGun = true, plasma = true, muzzle = 1.1f, butt = .28f, blade = 30, lift = .03f, range = 380, hear = 380, group = 8, glow = new Color(.3f, 1, .6f) };
        // ---- sold openly
        DEFS[8] = new GunDef { name = "Coyote .44", model = "wpn_revolver", dmg = 76, rpm = 112, spread = 2.4f, aimSpread = .34f, kick = 3.3f, reload = 2.5f, mag = 6, price = 1500, pack = 24, packPrice = 70, snd = Sfx.ShotPistol, pitch = .70f, muzzle = 1.35f, hear = 380, range = 190, group = 2, oneHand = true, push = 3.4f };
        // ---- military
        DEFS[9] = new GunDef { name = "Longhorn 50", model = "wpn_sniper", dmg = 170, rpm = 40, spread = 5.5f, aimSpread = .02f, kick = 5.2f, reload = 3.1f, mag = 5, price = 12000, pack = 10, packPrice = 300, snd = Sfx.ShotRifle, pitch = .60f, longGun = true, butt = .324f, blade = 34, lift = .035f, range = 900, muzzle = 2.2f, hear = 720, group = 5, scope = true, pierce = 4, push = 5 };
        DEFS[10] = new GunDef { name = "Cyclone", model = "wpn_minigun", dmg = 17, rpm = 2400, spread = 2.5f, aimSpread = 1.5f, kick = .20f, reload = 4.6f, mag = 200, price = 22000, pack = 400, packPrice = 600, snd = Sfx.ShotSmg, pitch = 1.15f, auto = true, longGun = true, hip = true, range = 250, muzzle = 1.3f, hear = 520, group = 3, style = GunStyle.Spin, charge = .85f, walk = .62f };
        DEFS[11] = new GunDef { name = "Thumper 6", model = "wpn_mgl", dmg = 0, rpm = 140, spread = 1.4f, aimSpread = .5f, kick = 2.6f, reload = 4.0f, mag = 6, price = 14000, pack = 12, packPrice = 700, snd = Sfx.ShotRocket, pitch = 1.5f, longGun = true, butt = .279f, blade = 28, lift = .04f, range = 160, muzzle = 1.1f, hear = 260, group = 6 };
        DEFS[12] = new GunDef { name = "Dragonfly", model = "wpn_flamer", dmg = 15, rpm = 600, spread = 2, aimSpread = 1.2f, kick = .03f, reload = 3.2f, mag = 100, price = 9000, pack = 200, packPrice = 350, longGun = true, butt = .304f, blade = 26, lift = .02f, range = 13, hear = 120, group = 4, style = GunStyle.Stream, rate = 11, walk = .8f, energy = true, glow = new Color(1, .55f, .2f) };
        DEFS[13] = new GunDef { name = "Limpets", model = "wpn_sticky", dmg = 0, rpm = 55, mag = 1, price = 1200, pack = 1, packPrice = 1200, group = 7, thrown = true };
        // ---- top secret
        DEFS[14] = new GunDef { name = "Lance", model = "wpn_rail", dmg = 420, rpm = 60, spread = .3f, aimSpread = .01f, kick = 5.5f, reload = 2.8f, mag = 4, price = 60000, pack = 8, packPrice = 900, snd = Sfx.ShotCannon, pitch = 1.25f, longGun = true, butt = .307f, blade = 30, lift = .03f, range = 500, muzzle = 1.6f, hear = 600, group = 8, style = GunStyle.Charge, charge = .8f, glow = new Color(.35f, .75f, 1f) };
        DEFS[15] = new GunDef { name = "Blackout", model = "wpn_emp", dmg = 0, rpm = 60, spread = .4f, aimSpread = .1f, kick = 2.2f, reload = 2.8f, mag = 3, price = 30000, pack = 6, packPrice = 700, snd = Sfx.PlasmaHit, pitch = .7f, longGun = true, butt = .209f, blade = 28, lift = .03f, range = 120, hear = 420, group = 8, style = GunStyle.Charge, charge = .5f, glow = new Color(.45f, .6f, 1f) };
        DEFS[16] = new GunDef { name = "Absolute Zero", model = "wpn_freeze", dmg = 4, rpm = 600, spread = 1.5f, aimSpread = .6f, kick = .02f, reload = 2.6f, mag = 100, price = 35000, pack = 200, packPrice = 500, longGun = true, butt = .236f, blade = 28, lift = .03f, range = 17, hear = 90, group = 8, style = GunStyle.Stream, rate = 10, energy = true, glow = new Color(.6f, .9f, 1f) };
        DEFS[17] = new GunDef { name = "Skyhammer", model = "wpn_orbital", dmg = 0, rpm = 30, spread = .1f, aimSpread = .02f, kick = .4f, reload = 5.5f, mag = 1, price = 80000, pack = 1, packPrice = 8000, longGun = true, butt = .20f, blade = 8, lift = .02f, range = 600, hear = 900, group = 8, style = GunStyle.Paint, charge = 3, glow = new Color(1f, .25f, .2f) };
        // ---- not from here
        DEFS[18] = new GunDef { name = "Ashmaker", model = "wpn_vapor", dmg = 95, rpm = 150, spread = .9f, aimSpread = .15f, kick = 1.5f, reload = 2.1f, mag = 12, price = 70000, pack = 24, packPrice = 700, snd = Sfx.ShotPlasma, pitch = .62f, longGun = true, butt = .244f, blade = 28, lift = .03f, range = 260, hear = 300, group = 8, glow = new Color(1f, .45f, .95f) };
        DEFS[19] = new GunDef { name = "Tidehand", model = "wpn_gravity", dmg = 0, rpm = 60, spread = .2f, aimSpread = .05f, kick = .8f, reload = 2.4f, mag = 100, price = 55000, pack = 200, packPrice = 400, longGun = true, hip = true, range = 26, hear = 80, group = 8, style = GunStyle.Grab, rate = 6, energy = true, glow = new Color(.55f, .45f, 1f) };
        DEFS[20] = new GunDef { name = "Little Hole", model = "wpn_singularity", dmg = 0, rpm = 55, mag = 1, price = 8000, pack = 1, packPrice = 8000, group = 7, thrown = true, glow = new Color(.7f, .4f, 1f) };
        // ---- the secret monkey shop (Monkeys.cs)
        DEFS[21] = new GunDef { name = "Banana Minigun", model = "wpn_banana_minigun", dmg = 19, rpm = 2400, spread = 2.6f, aimSpread = 1.5f, kick = .2f, reload = 4.2f, mag = 240, price = 18000, pack = 480, packPrice = 500, snd = Sfx.ShotSmg, pitch = 1.35f, auto = true, longGun = true, hip = true, range = 240, muzzle = 1.2f, hear = 480, group = 3, style = GunStyle.Spin, charge = .7f, walk = .66f };
        DEFS[22] = new GunDef { name = "Explosive Banana Glock", model = "wpn_banana_glock", dmg = 0, rpm = 230, spread = 1.4f, aimSpread = .35f, kick = 1.6f, reload = 1.5f, mag = 12, price = 9500, pack = 36, packPrice = 600, snd = Sfx.ShotPistol, pitch = 1.3f, muzzle = .9f, hear = 320, range = 150, group = 2, oneHand = true };
        for (int i = 0; i < COUNT; i++) DEFS[i].id = (Gun)i;
    }

    // ------------------------------------------------------------------ models
    static Material Mat(string n)
    {
        n = n.Replace(" (Instance)", ""); if (mats.TryGetValue(n, out var m) && m) return m;
        switch (n)
        {
            case "UfoHull": case "UfoPlate": case "UfoRib": case "UfoGlow": case "UfoGlass": case "UfoLights": m = Aliens.Mat(n); break;
            case "GunMetal": m = Mats.Lit(new Color(.085f, .088f, .095f), .62f, .9f); break;
            case "GunSteel": m = Mats.Lit(new Color(.55f, .56f, .58f), .74f, 1f); break;
            case "GunPolymer": m = Mats.Lit(new Color(.045f, .045f, .048f), .38f); break;
            case "GunWood": m = Mats.Lit(new Color(.28f, .15f, .075f), .48f); break;
            case "GunBrass": m = Mats.Lit(new Color(.80f, .60f, .24f), .78f, 1f); break;
            case "GunOlive": m = Mats.Lit(new Color(.21f, .22f, .13f), .34f); break;
            case "GunGlass": m = Mats.Lit(new Color(.03f, .05f, .09f), .96f, .6f); break;
            case "GunRed": m = Mats.Lit(new Color(.6f, .05f, .04f), .5f); break;
            case "GunHazard": m = Mats.Lit(new Color(.92f, .62f, .06f), .45f); break;
            case "GunAmber": m = Mats.Emissive(new Color(.30f, .13f, .02f), new Color(3.2f, 1.15f, .10f), .6f); break;
            case "GunBlue": m = Mats.Emissive(new Color(.02f, .12f, .30f), new Color(.10f, .75f, 3.2f), .6f); break;
            case "GunIce": m = Mats.Emissive(new Color(.45f, .60f, .68f), new Color(.75f, 1.6f, 2.2f), .7f); break;
            case "GunCarbon": m = Mats.Lit(new Color(.055f, .057f, .062f), .60f, .25f); break;
            case "GunYellow": m = Mats.Lit(new Color(.78f, .52f, .06f), .45f); break;
            case "GunWhite": m = Mats.Lit(new Color(.80f, .80f, .77f), .52f); break;
            case "GunRubber": m = Mats.Lit(new Color(.048f, .048f, .050f), .16f); break;
            case "GunCopper": m = Mats.Lit(new Color(.82f, .42f, .22f), .72f, 1f); break;
            case "GunChrome": m = Mats.Lit(new Color(.95f, .95f, .96f), .94f, 1f); break;
            case "AlienShell": case "AlienHull": m = Mats.Lit(new Color(.12f, .115f, .15f), .72f, .85f); break;
            case "AlienFlesh": m = Mats.Lit(new Color(.20f, .16f, .22f), .58f, .1f); break;
            case "AlienPlate": m = Mats.Lit(new Color(.30f, .29f, .36f), .66f, .9f); break;
            default: m = n.IndexOf("Glow", System.StringComparison.OrdinalIgnoreCase) >= 0 ? Glow(n) : n.IndexOf("Screen", System.StringComparison.OrdinalIgnoreCase) >= 0 ? Mats.Emissive(new Color(.02f, .03f, .035f), new Color(.2f, .9f, .55f) * 1.4f, .85f) : Mats.Lit(new Color(.1f, .1f, .105f), .5f, .5f); break;
        }
        mats[n] = m; return m;
    }
    // glowing parts: the colour is in the name of the material
    static Material Glow(string n)
    {
        n = n.ToLowerInvariant(); var c = n.Contains("cyan") || n.Contains("ice") || n.Contains("cold") ? new Color(.35f, .9f, 1f) : n.Contains("green") ? new Color(.3f, 1f, .55f) : n.Contains("red") ? new Color(1f, .14f, .1f) : n.Contains("violet") || n.Contains("purple") ? new Color(.62f, .38f, 1f) : n.Contains("pink") || n.Contains("magenta") ? new Color(1f, .4f, .9f) : n.Contains("orange") || n.Contains("amber") || n.Contains("fire") ? new Color(1f, .5f, .12f) : n.Contains("white") ? new Color(.95f, .97f, 1f) : n.Contains("yellow") ? new Color(1f, .85f, .25f) : new Color(.35f, .6f, 1f);
        return Mats.Emissive(c * .25f, c * 3.4f, .7f);
    }
    public static GameObject Model(string name, Transform parent)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!prefabs.TryGetValue(name, out var pf)) { pf = G.weaponModels == null ? null : System.Array.Find(G.weaponModels, x => x && x.name == name); prefabs[name] = pf; }
        GameObject go;
        if (pf)
        {
            go = Object.Instantiate(pf);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) { string mn = ms[i] ? ms[i].name : ""; ms[i] = Mat(mn.StartsWith("UfoGlow") && name == "wpn_vapor" ? "GlowPink" : mn.StartsWith("UfoGlow") && name != "wpn_plasma" && name.StartsWith("wpn_") ? "GlowViolet" : mn); } r.sharedMaterials = ms; }
        }
        else if (go = Bananas.Make(name)) { }
        else { go = new GameObject(name); var mb = new MB(); mb.BoxC(new Vector3(0, .03f, .12f), new Vector3(.035f, .06f, .36f)); mb.Build("stub", Mat("GunMetal"), go.transform, false); }
        // Blender models point along -Z after import: wrap so the barrel points along +Z
        var wrap = new GameObject(name); go.transform.SetParent(wrap.transform, false); if (pf) go.transform.localRotation = Quaternion.Euler(0, 180, 0) * go.transform.localRotation;
        wrap.transform.SetParent(parent, false); return wrap;
    }

    // ------------------------------------------------------------------ hits
    static readonly RaycastHit[] hits = new RaycastHit[32];
    public const int HitMask = Game.GroundMask | 1 << Game.LCar | 1 << Game.LPed | 1 << Game.LPlayer | 1 << Game.LRag | 1 << Game.LProp;
    static readonly System.Comparison<RaycastHit> byDist = (a, b) => a.distance.CompareTo(b.distance);
    static readonly List<RaycastHit> sorted = new List<RaycastHit>();

    // One bullet. shooter: the body that fires (ignored), own: its vehicle (ignored). Returns where it ended.
    public static Vector3 Bullet(Vector3 from, Vector3 dir, float range, float dmg, object shooter, Car own, bool byPlayer, bool fx = true)
    {
        int n = Physics.RaycastNonAlloc(from, dir, hits, range, HitMask, QueryTriggerInteraction.Collide); sorted.Clear();
        for (int i = 0; i < n; i++) sorted.Add(hits[i]); sorted.Sort(byDist);
        foreach (var h in sorted)
        {
            var go = h.collider.gameObject; int layer = go.layer;
            if (layer == Game.LPlayer)
            {
                if (byPlayer || ReferenceEquals(shooter, G.player) || G.player.InCar) continue;
                if (fx) Fx.Blood(h.point, dir, .7f, null); G.HurtBullet(dmg, from); return h.point;
            }
            if (layer == Game.LPed || layer == Game.LRag)
            {
                var rag = h.collider.GetComponentInParent<Ragdoll>();
                if (rag && h.collider.attachedRigidbody && !h.collider.isTrigger)
                {
                    if (byPlayer) Online.Rag(rag, dmg, h.point, dir); h.collider.attachedRigidbody.AddForceAtPosition(dir * dmg * 3.2f, h.point, ForceMode.Impulse);
                    if (fx) { var rp = rag.GetComponent<Ped>(); Fx.Green = rp && rp.Alien; Fx.Blood(h.point, dir, .8f, h.collider.transform); Fx.Green = false; } Sfx.At(Sfx.Flesh, h.point, .6f, Random.Range(.9f, 1.15f), 40); return h.point;
                }
                var far = go.GetComponent<NetBody>(); if (far) { if (byPlayer && far.Bullet(from, dir, range, dmg, fx, out var fp)) return fp; continue; } var ped = go.GetComponent<Ped>(); if (!ped || ReferenceEquals(shooter, ped) || ped.Dead || byPlayer && HumanShield.Is(ped) || ped.Alien && (shooter is Ped sp0 && sp0 && sp0.Alien || shooter is Saucer)) continue;
                if (!ped.body.HitTest(from, dir, range, out var bone, out var pt, out float mult)) continue; if (Frozen.Strike(ped, dmg * mult, pt, dir, byPlayer)) return pt;
                if (fx) { Fx.Green = ped.Alien; Fx.Blood(pt, dir, mult > 2 ? 1.7f : 1f, bone); Fx.Green = false; Sfx.At(Sfx.Flesh, pt, .8f, Random.Range(.9f, 1.1f), 45); }
                ped.Shot(dmg * mult, pt, dir, bone, byPlayer, mult > 2); Shove(ped, dir); return pt;
            }
            if (layer == Game.LCar)
            {
                var car = h.collider.GetComponentInParent<Car>(); if (car && car == own) continue; if (shooter is Component sc && sc && h.collider.transform.IsChildOf(sc.transform)) continue;
                if (fx) { Fx.Impact(h, dir); if (Random.value < .5f) Sfx.At(Sfx.Clang, h.point, .5f, Random.Range(.8f, 1.3f), 60); }
                if (car) { if (byPlayer && car.net) Online.Through(car, from, dir, dmg); car.Bullet(dmg, h.point, byPlayer); if (car.playerDriven && !byPlayer && Random.value < .4f) G.HurtBullet(dmg * .45f, from); }
                else { var tgt = h.collider.GetComponentInParent<IShootable>(); if (tgt != null) tgt.Bullet(dmg, h.point, byPlayer); }
                return h.point;
            }
            if (h.collider.isTrigger) continue;
            Props.Shot(h.collider, h.point, dir, dmg);
            if (fx) { Fx.Impact(h, dir); if (Random.value < .12f) Sfx.At(Sfx.Ricochet, h.point, .5f, Random.Range(.85f, 1.2f), 70); }
            return h.point;
        }
        return from + dir * range;
    }

    // heavy rounds throw people over
    static float push; static void Shove(Ped p, Vector3 dir) { if (push <= 0 || !p || p.Dead || p.st == Ped.State.Knocked || p.st == Ped.State.GetUp || p.st == Ped.State.Ride) return; p.Knock(dir * push + Vector3.up * (.5f + push * .22f), Vector3.zero); }

    // A round (or a beam) that goes on through what it meets: people, cars, thin things; walls: through everything. left: how many things it
    // gets through. Returns where it ended.
    static readonly RaycastHit[] many = new RaycastHit[96]; static readonly List<RaycastHit> line = new List<RaycastHit>(); static readonly HashSet<object> gone = new HashSet<object>();
    public static Vector3 Through(Vector3 from, Vector3 dir, float range, float dmg, int left, bool walls, object shooter, Car own, bool byPlayer, System.Action<Vector3, Vector3, bool> mark = null)
    {
        int n = Physics.RaycastNonAlloc(from, dir, many, range, HitMask, QueryTriggerInteraction.Collide); line.Clear(); gone.Clear(); for (int i = 0; i < n; i++) line.Add(many[i]); line.Sort(byDist); var list = line.ToArray();
        foreach (var h in list)
        {
            if (!h.collider) continue; var go = h.collider.gameObject; int layer = go.layer;
            if (layer == Game.LPlayer) { if (byPlayer || ReferenceEquals(shooter, G.player) || G.player.InCar || !gone.Add(G.player)) continue; Fx.Blood(h.point, dir, 1, null); G.HurtBullet(dmg, from); continue; }
            if (layer == Game.LPed || layer == Game.LRag)
            {
                var rag = h.collider.GetComponentInParent<Ragdoll>();
                if (rag && h.collider.attachedRigidbody && !h.collider.isTrigger) { if (!gone.Add(rag)) continue; if (byPlayer) Online.Rag(rag, dmg, h.point, dir); h.collider.attachedRigidbody.AddForceAtPosition(dir * Mathf.Min(dmg * 3.2f, 900), h.point, ForceMode.Impulse); var rp = rag.GetComponent<Ped>(); Fx.Green = rp && rp.Alien; Fx.Blood(h.point, dir, 1.2f, h.collider.transform); Fx.Green = false; Sfx.At(Sfx.Flesh, h.point, .7f, Random.Range(.8f, 1f), 50); }
                else
                {
                    var far = go.GetComponent<NetBody>(); if (far) { if (byPlayer && gone.Add(far)) far.Bullet(from, dir, range, dmg, true, out _); continue; } var ped = go.GetComponent<Ped>(); if (!ped || ReferenceEquals(shooter, ped) || ped.Dead || byPlayer && HumanShield.Is(ped) || !gone.Add(ped)) continue; if (!ped.body.HitTest(from, dir, range, out var bone, out var pt, out float mult)) { gone.Remove(ped); continue; }
                    if (!Frozen.Strike(ped, dmg * mult, pt, dir, byPlayer)) { Fx.Green = ped.Alien; Fx.Blood(pt, dir, 1.9f, bone); Fx.Green = false; Sfx.At(Sfx.Flesh, pt, .9f, Random.Range(.8f, 1f), 60); ped.Shot(dmg * mult, pt, dir, bone, byPlayer, mult > 2); Shove(ped, dir); }
                }
                dmg *= .82f; if (--left <= 0) return h.point; continue;
            }
            if (layer == Game.LCar)
            {
                var car = h.collider.GetComponentInParent<Car>(); if (car && car == own) continue; if (shooter is Component sc && sc && h.collider.transform.IsChildOf(sc.transform)) continue; object key = car ? car : (object)h.collider.GetComponentInParent<IShootable>(); if (key == null) key = h.collider; Fx.Impact(h, dir); mark?.Invoke(h.point, h.normal, true); if (!gone.Add(key)) continue; Sfx.At(Sfx.Clang, h.point, .9f, Random.Range(.6f, .9f), 110);
                if (car) { if (byPlayer && car.net) Online.Through(car, from, dir, dmg); car.Bullet(dmg * .8f, h.point, byPlayer); if (car && !car.dead) { if ((car.EnginePos - h.point).sqrMagnitude < 1.4f * 1.4f || walls) car.Damage(dmg * (car.tracked ? .12f : walls ? .75f : .5f), byPlayer); if (car.rb && !car.rb.isKinematic) car.rb.AddForceAtPosition(dir * Mathf.Min(car.rb.mass, 2600) * dmg * .0022f, h.point, ForceMode.Impulse); } } else { var tgt = h.collider.GetComponentInParent<IShootable>(); if (tgt != null) tgt.Bullet(dmg * 1.4f, h.point, byPlayer); }
                dmg *= .72f; if (--left <= 0) return h.point; continue;
            }
            if (h.collider.isTrigger) continue; Props.Shot(h.collider, h.point, dir, dmg); Fx.Impact(h, dir); mark?.Invoke(h.point, h.normal, false); if (Random.value < .4f) Sfx.At(Sfx.Ricochet, h.point, .6f, Random.Range(.7f, 1f), 90);
            if (layer == Game.LProp) { if (--left <= 0) return h.point; dmg *= .9f; continue; }
            if (!walls) return h.point; if (Physics.Raycast(h.point + dir * 7, -dir, out var back, 7.2f, Game.GroundMask, QueryTriggerInteraction.Ignore) && back.distance > .02f && (back.point - h.point).sqrMagnitude > .01f) { Fx.Impact(back, dir); mark?.Invoke(back.point, back.normal, false); }
        }
        return from + dir * range;
    }

    // What the camera is pointing at (same rules as a bullet: exact limbs, own vehicle ignored).
    public static Vector3 AimRay(Vector3 from, Vector3 dir, float range, Car own, out Ped target)
    {
        target = null; int n = Physics.RaycastNonAlloc(from, dir, hits, range, HitMask, QueryTriggerInteraction.Collide); sorted.Clear(); for (int i = 0; i < n; i++) sorted.Add(hits[i]); sorted.Sort(byDist);
        foreach (var h in sorted)
        {
            int layer = h.collider.gameObject.layer; if (layer == Game.LPlayer) continue;
            if (layer == Game.LPed || layer == Game.LRag)
            {
                if (!h.collider.isTrigger) return h.point; var far = h.collider.GetComponent<NetBody>(); if (far) { if (far.body.HitTest(from, dir, range, out _, out var fp, out _)) return fp; continue; } var ped = h.collider.GetComponent<Ped>(); if (!ped || ped.Dead || HumanShield.Is(ped) || !ped.body.HitTest(from, dir, range, out _, out var pt, out _)) continue; target = ped; return pt;
            }
            if (layer == Game.LCar) { var c = h.collider.GetComponentInParent<Car>(); if (c && c == own) continue; return h.point; }
            if (h.collider.isTrigger) continue; return h.point;
        }
        return from + dir * range;
    }
    public static Vector3 Spread(Vector3 d, float deg)
    {
        if (deg <= 0) return d; var q = Random.insideUnitCircle * Mathf.Tan(deg * Mathf.Deg2Rad) * .7f; var r = Vector3.Cross(Vector3.up, d); if (r.sqrMagnitude < 1e-4f) r = Vector3.right; r.Normalize();
        return (d + r * q.x + Vector3.Cross(d, r) * q.y).normalized;
    }

    // A whole trigger pull from a muzzle.
    public static void Fire(GunDef g, Vector3 muzzle, Vector3 dir, float spreadDeg, float dmgMul, object shooter, Car own, bool byPlayer)
    {
        if (g.id == Gun.BananaGlock) { Fx.Muzzle(muzzle, dir, g.muzzle); Sfx.At(g.snd, muzzle, .85f, Random.Range(1.25f, 1.4f), g.hear); Shell40.Launch(muzzle, Spread(dir, spreadDeg), byPlayer, shooter, own, "prop_banana", 1.25f, 74); if (byPlayer) G.ShotHeard(muzzle); return; }
        if (g.id == Gun.Vapor) { Exotic.Vapor(muzzle, Spread(dir, spreadDeg), g, shooter, own, byPlayer); return; } if (g.id == Gun.Mgl) { Fx.Muzzle(muzzle, dir, g.muzzle); Sfx.At(Sfx.AirPop ? Sfx.AirPop : g.snd, muzzle, .9f, Random.Range(.62f, .7f), g.hear); Shell40.Launch(muzzle, Spread(dir, spreadDeg), byPlayer, shooter, own); if (byPlayer) G.ShotHeard(muzzle); return; }
        bool hush = byPlayer && GunMods.Silenced(g), spin = g.style == GunStyle.Spin; if (!g.plasma) Fx.Muzzle(muzzle, dir, hush ? g.muzzle * .22f : g.muzzle); if (!(spin && byPlayer)) Sfx.At(hush ? Sfx.Punch : g.snd, muzzle, hush ? .5f : byPlayer ? .8f : .75f, (hush ? 1.7f : g.pitch) * Random.Range(.95f, 1.05f), hush ? 40 : g.hear); if (byPlayer && (g.id == Gun.Revolver || g.id == Gun.Sniper)) Sfx.At(Sfx.ShotShotgun, muzzle, g.id == Gun.Sniper ? .75f : .4f, g.id == Gun.Sniper ? .62f : 1.1f, g.hear); push = byPlayer ? g.push : 0;
        if (g.plasma) { Plasma.Fire(muzzle, Spread(dir, spreadDeg), g.dmg * dmgMul, shooter, own, byPlayer); if (byPlayer) { Online.Threw(3, muzzle, dir * 110); G.ShotHeard(muzzle); } return; }
        if (g == DEFS[5]) { Rocket.Launch(muzzle, Spread(dir, spreadDeg), byPlayer, shooter, own); return; }
        for (int i = 0; i < g.pellets; i++)
        {
            var d = Spread(dir, spreadDeg); var end = g.pierce > 0 ? Through(muzzle, d, g.range, g.dmg * dmgMul, g.pierce, false, shooter, own, byPlayer) : Bullet(muzzle, d, g.range, g.dmg * dmgMul, shooter, own, byPlayer);
            if (byPlayer) Online.Pellet(g, muzzle, end); if (g.id == Gun.BananaMinigun && i == 0 && Random.value < .55f) Bananas.Fly(muzzle, end); if (i < 2 && (g.pellets == 1 ? Random.value < (spin ? .45f : .6f) : true)) Fx.Tracer(muzzle, end);
        }
        push = 0;
        if (!hush) Ped.Loud(muzzle, 55); if (hush) G.QuietShot(muzzle); else if (byPlayer) G.ShotHeard(muzzle); else G.PanicAround(muzzle, 30);
    }

    // ------------------------------------------------------------------ explosions
    static readonly Collider[] near = new Collider[128]; static readonly HashSet<object> hitOnce = new HashSet<object>();
    public static void Explode(Vector3 p, float radius, float power, bool byPlayer, Car ignore = null)
    {
        Fx.Explosion(p, radius); if (byPlayer) Online.Boomed(p, radius, power, ignore); Bus.Emit("boom", p); Ped.Loud(p, 110); if (!G.player.InCar && (G.PlayerPos - p).sqrMagnitude < 26 * 26) G.player.body.Startle(.6f); G.PanicAround(p, 60); hitOnce.Clear(); Props.Blast(p, radius);
        int n = Physics.OverlapSphereNonAlloc(p, radius * 1.15f, near, 1 << Game.LCar | 1 << Game.LPed | 1 << Game.LPlayer | 1 << Game.LRag, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var c = near[i]; if (!c) continue; var q = c.bounds.center; float d = Vector3.Distance(c.ClosestPoint(p), p), k = Mathf.Clamp01(1 - d / radius); if (k <= 0) continue;
            var dir = (q - p + Vector3.up * .6f).normalized;
            var ped = c.GetComponent<Ped>(); if (ped && !ped.Dead) { if (hitOnce.Add(ped) && !Frozen.Strike(ped, power * k, q, dir, byPlayer)) ped.Blast(power * k, p, dir * (4 + 11 * k), byPlayer); continue; }
            var car = c.GetComponentInParent<Car>();
            if (car) { if (car != ignore && hitOnce.Add(car)) { if (car.rb && !car.rb.isKinematic) { car.rb.AddForce((dir + Vector3.up * .5f) * Mathf.Min(car.rb.mass, 3500) * 7f * k, ForceMode.Impulse); car.rb.AddTorque(Random.insideUnitSphere * Mathf.Min(car.rb.mass, 3500) * 3f * k, ForceMode.Impulse); } car.Blast(power * k, byPlayer); } continue; }
            var sh = c.GetComponentInParent<IShootable>(); if (sh != null) { if (hitOnce.Add(sh)) sh.Blast(power * k, byPlayer); continue; }
            if (c.gameObject.layer == Game.LPlayer) { if (hitOnce.Add(G.player) && !G.player.InCar) G.BlastPlayer(power * k * .55f, dir * (3 + 6 * k)); continue; }
            var rb = c.attachedRigidbody; if (rb && !rb.isKinematic) rb.AddForce(dir * 60 * k, ForceMode.Impulse);
        }
        if (G.player.InCar && hitOnce.Contains(G.player.car)) { float d = Vector3.Distance(G.player.car.transform.position, p), k = Mathf.Clamp01(1 - d / radius); G.HurtBullet(power * k * .22f, p); }
    }
}

public interface IShootable { void Bullet(float dmg, Vector3 at, bool byPlayer); void Blast(float power, bool byPlayer); }

// Rocket: flies straight with a smoke trail, explodes on contact.
public class Rocket : MonoBehaviour
{
    Vector3 v; float life = 6, puff; bool mine; object who; Car own; public float radius = 7.5f, power = 420; public bool smokey = true;
    public static Rocket Launch(Vector3 p, Vector3 dir, bool byPlayer, object shooter, Car own, float speed = 70)
    {
        var go = new GameObject("rocket"); go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(dir)); Combat.Model("prop_rocket", go.transform);
        var r = go.AddComponent<Rocket>(); r.v = dir * speed; r.mine = byPlayer; r.who = shooter; r.own = own; if (byPlayer) Online.Threw(own && own.tracked ? 2 : 1, p, dir * speed); return r;
    }
    void Update()
    {
        float dt = Time.deltaTime; life -= dt; v += Vector3.down * 1.2f * dt; var step = v * dt; puff -= dt;
        if (smokey && puff <= 0) { puff = .022f; Fx.Smoke(transform.position - v.normalized * .4f, -v * .02f, .5f, .75f, 1.6f); Fx.Fire(transform.position - v.normalized * .3f, -v * .05f, .28f); }
        if (Physics.SphereCast(transform.position, .12f, step.normalized, out var h, step.magnitude + .05f, Combat.HitMask, QueryTriggerInteraction.Collide))
        {
            var car = h.collider.GetComponentInParent<Car>(); bool self = (mine && h.collider.gameObject.layer == Game.LPlayer) || (own && car == own) || (h.collider.isTrigger && h.collider.gameObject.layer != Game.LPed) || (who is Ped w && h.collider.GetComponent<Ped>() == w) || (who is Component wc && wc && h.collider.transform.IsChildOf(wc.transform));
            if (!self) { Combat.Explode(h.point + h.normal * .2f, radius, power, mine); Destroy(gameObject); return; }
        }
        transform.position += step; transform.rotation = Quaternion.LookRotation(v);
        if (life <= 0 || transform.position.y < -5) { Combat.Explode(transform.position, radius, power, mine); Destroy(gameObject); }
    }
}

public class Grenade : MonoBehaviour
{
    float fuse = 3; bool mine;
    public static void Throw(Vector3 p, Vector3 v, bool byPlayer)
    {
        var go = new GameObject("grenade"); go.transform.position = p; Combat.Model("wpn_grenade", go.transform); go.layer = Game.LCar;
        var rb = go.AddComponent<Rigidbody>(); rb.mass = .4f; rb.linearVelocity = v; rb.angularVelocity = Random.insideUnitSphere * 12; rb.angularDamping = 1.2f; rb.linearDamping = .15f; rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        var c = go.AddComponent<SphereCollider>(); c.radius = .06f; c.sharedMaterial = new PhysicsMaterial { bounciness = .32f, dynamicFriction = .6f, staticFriction = .6f }; go.AddComponent<Grenade>().mine = byPlayer; if (byPlayer) Online.Threw(0, p, v);
    }
    void Update() { fuse -= Time.deltaTime; if (fuse <= 0) { Combat.Explode(transform.position + Vector3.up * .2f, 8, 330, mine); Destroy(gameObject); } }
}

// Puts a weapon into a person's hands and drives the arms: drawn from the hip or the back, carried low when nobody is threatened, held
// across the chest while running, aimed with the barrel really pointing at the target, swaying with breath and steps, kicking, reloaded
// magazine by magazine or shell by shell, with the left hand on the fore-end (two-bone IK on top of whatever the legs are doing).
[DefaultExecutionOrder(60)]
public class Armed : MonoBehaviour
{
    public Gun gun; public bool aiming, wantBodyTwist = true; public Vector3 aimPoint; public float reloadT; public float punchT; public float spinV, boltT; public Transform ModelT => model && model.activeSelf ? model.transform : null;      // spinV: how fast the barrels turn (degrees a second)
    Transform turn, crane; Quaternion turn0, crane0; Vector3 turnAxis, craneAxis; float turnA, turnTo; bool barrels;
    readonly List<Transform> claws = new List<Transform>(); readonly List<Quaternion> claw0 = new List<Quaternion>(); readonly List<Vector3> clawAx = new List<Vector3>(); float clawA; public float clawOpen;      // the fingers of the Tidehand
    HumanBody h; Transform spine, chest, neck, head, upL, foL, haL, upR, foR, haR; Transform wR, wL; GameObject model, mag; Transform muzzle, left, shell; GunDef def; static Material magM;
    Quaternion gripRotR, gripRotL; Vector3 gripPosR, gripPosL; float aimW, recoil, recoilV, kickY, carryW, readyW, readyT, runW, drawT, pumpT, throwT = 9, seed, fadeW; bool ok, throwLeft; float scale = 1; Vector3 keepP; Quaternion keepR; bool kept;

    public static Armed On(HumanBody b) { var a = b.GetComponent<Armed>(); if (!a) { a = b.gameObject.AddComponent<Armed>(); a.Setup(b); } return a; }
    void Setup(HumanBody b)
    {
        h = b; Transform F(string n) => HumanBody.Find(b.transform, n); seed = Random.value * 50; b.layered = true; def = Combat.Def(Gun.Fists);
        spine = F("spine"); chest = F("chest"); neck = F("neck"); head = F("head"); upL = F("upperarm.L"); foL = F("forearm.L"); haL = F("hand.L"); upR = F("upperarm.R"); foR = F("forearm.R"); haR = F("hand.R");
        wR = F("wpn.R"); wL = F("wpn.L"); Transform fR = F("wpnf.R"), uR = F("wpnu.R"), fL = F("wpnf.L"), nL = F("wpnn.L");
        ok = spine && chest && upL && foL && haL && upR && foR && haR && wR && wL && fR && uR && fL && nL; if (!ok) { Debug.LogWarning("[ARMED] weapon bones missing on " + b.name); return; }
        gripPosR = haR.InverseTransformPoint(wR.position); gripRotR = Quaternion.Inverse(haR.rotation) * Quaternion.LookRotation(fR.position - wR.position, uR.position - wR.position);
        gripPosL = haL.InverseTransformPoint(wL.position); gripRotL = Quaternion.Inverse(haL.rotation) * Quaternion.LookRotation(fL.position - wL.position, nL.position - wL.position);
        scale = b.hipHeight / .96f;
    }
    void OnDestroy() { if (model) Destroy(model); if (mag) Destroy(mag); if (h) h.layered = h.GetComponent<BodyPose>(); }
    public void Equip(Gun g)
    {
        if (g == gun && (model || g == Gun.Fists)) return; gun = g; def = Combat.Def(g); if (model) Destroy(model); model = null; muzzle = left = shell = turn = crane = null; pumpT = boltT = spinV = turnA = turnTo = clawA = clawOpen = 0; claws.Clear(); claw0.Clear(); clawAx.Clear(); posedF = -9; if (mag) mag.SetActive(false);
        if (!ok || string.IsNullOrEmpty(def.model)) return; drawT = def.longGun ? .46f : .34f;
        model = Combat.Model(def.model, haR); model.transform.localPosition = gripPosR; model.transform.localRotation = gripRotR; var ls = haR.lossyScale; model.transform.localScale = new Vector3(1 / Mathf.Max(1e-4f, ls.x), 1 / Mathf.Max(1e-4f, ls.y), 1 / Mathf.Max(1e-4f, ls.z));
        foreach (var t in model.GetComponentsInChildren<Transform>()) { if (t.name == "Muzzle") muzzle = t; else if (t.name == "LeftHand") left = t; else if (t.name == "Shell") shell = t; else if (t.name == "Barrels" || t.name == "Cylinder") { turn = t; turn0 = t.localRotation; barrels = t.name == "Barrels"; turnAxis = t.InverseTransformDirection(model.transform.forward); } else if (t.name == "Crane") { crane = t; crane0 = t.localRotation; craneAxis = t.InverseTransformDirection(model.transform.forward); } else if (t.name.StartsWith("Claw_")) claws.Add(t); }
        if (claws.Count > 0) { var f = model.transform.forward; var mid = Vector3.zero; foreach (var t in claws) mid += t.position / claws.Count; foreach (var t in claws) { claw0.Add(t.localRotation); clawAx.Add(t.InverseTransformDirection(Vector3.Cross(Vector3.ProjectOnPlane(t.position - mid, f).normalized, f))); } }
    }
    public void Show(bool on) { if (model && model.activeSelf != on) { model.SetActive(on); if (on) drawT = Mathf.Max(drawT, .3f); } }
    public float AimW => aimW; public Gun Held => gun; public bool Busy => model && model.activeSelf && (def.longGun || aimW > .05f || readyW > .05f || reloadT > 0) || throwT < .6f; public bool Steady => aiming && model && model.activeSelf;
    // where the muzzle really was when the arms were last posed (shots are fired before this frame's arms are)
    Vector3 muzzleL, shellL, shellR; int posedF = -9; public Vector3 MuzzlePos => Time.frameCount - posedF < 3 ? transform.TransformPoint(muzzleL) : muzzle ? muzzle.position : model ? model.transform.position + model.transform.forward * .3f : transform.position + Vector3.up * 1.4f;
    public void Kick(float k) { recoilV += k * 9; kickY = Mathf.Clamp(kickY + Random.Range(-.5f, .7f) * k, -2.2f, 2.2f); if (gun == Gun.Shotgun) pumpT = .72f; if (gun == Gun.Sniper) boltT = 1.05f; if (gun == Gun.Revolver || gun == Gun.Mgl) turnTo += 60; if (shell && !def.plasma && gun != Gun.Revolver) { bool posed = Time.frameCount - posedF < 3; var sp = posed ? transform.TransformPoint(shellL) : shell.position; var sr = posed ? transform.TransformDirection(shellR) : shell.right; Fx.Shell(sp, sr * -1.6f + Vector3.up * 1.6f); if (Random.value < .6f) Sfx.At(Sfx.ShellDrop, sp + Vector3.down, .3f, Random.Range(.9f, 1.15f), 12, .42f); } }

    // a nearly straight arm straightens softly, so the elbow never snaps
    static float Soft(float d, float L) { float s = L * .93f; return d <= s ? d : s + (L - s - .002f) * (1 - Mathf.Exp(-(d - s) / (L - s))); }
    public static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Max(Soft(at.magnitude, la + lb), Mathf.Abs(la - lb) + .01f);
        var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize();
        float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var elbow = a.position + dir * x + pl * hh;
        a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation, w);
        b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    static float Ease(float x) => x * x * (3 - 2 * x); static float S(float u, float a, float b) => Ease(Mathf.Clamp01((u - a) / (b - a))); static float Bump(float u, float a, float b) => u <= a || u >= b ? 0 : Mathf.Sin((u - a) / (b - a) * Mathf.PI);
    void LateUpdate()
    {
        if (!ok || !h.anim || !h.anim.enabled) { if (mag) mag.SetActive(false); return; } float dt = Time.deltaTime; for (float r = Mathf.Min(dt, .1f); r > 0; r -= .012f) { float q = Mathf.Min(r, .012f); recoilV += (-recoil * 190 - recoilV * 17) * q; recoil += recoilV * q; }
        kickY = Mathf.MoveTowards(kickY, 0, dt * 9); if (reloadT > 0) reloadT -= dt; if (punchT > 0) punchT -= dt; if (pumpT > 0) pumpT -= dt; if (boltT > 0) boltT -= dt; if (throwT < 1) throwT += dt; if (turn) { if (barrels) turnA = Mathf.Repeat(turnA + spinV * dt, 360); else turnA = Mathf.MoveTowards(turnA, turnTo + (reloadT > 0 && def.reload > 0 ? Bump(1 - reloadT / def.reload, .1f, .9f) * 240 : 0), dt * 520); turn.localRotation = turn0 * Quaternion.AngleAxis(turnA, turnAxis); } if (crane) { float u = reloadT > 0 && def.reload > 0 ? 1 - reloadT / def.reload : 0; crane.localRotation = crane0 * Quaternion.AngleAxis(-78 * S(u, .06f, .20f) * (1 - S(u, .78f, .92f)), craneAxis); }
        if (claws.Count > 0) { clawA = Mathf.Lerp(clawA, clawOpen, 1 - Mathf.Exp(-dt * 9)); for (int i = 0; i < claws.Count; i++) if (claws[i]) claws[i].localRotation = claw0[i] * Quaternion.AngleAxis(-(clawA * 24 + (clawA > .3f ? Mathf.Sin(Time.time * 11 + i * 2.1f) * 3 * clawA : 0)), clawAx[i]); }
        bool hold = model && model.activeSelf; if (drawT > 0) drawT -= dt; float spd = h.mover != null ? h.mover.Speed : h.GaitSpeed, ph = h.mover != null ? h.mover.Phase : 0, gw = h.mover != null ? h.mover.GaitW : 0; readyT = aiming || recoil > .05f ? 2.4f : readyT - dt;
        aimW = Mathf.MoveTowards(aimW, aiming && hold ? 1 : 0, dt * (aiming ? 6.5f : 4.2f)); readyW = Mathf.MoveTowards(readyW, hold && !def.longGun && gun != Gun.Grenade && !aiming && readyT > 0 && spd < 4.4f && !h.Sitting ? 1 : 0, dt * 4); runW = Mathf.MoveTowards(runW, hold && spd > 4.2f ? 1 : 0, dt * 3.6f); carryW = Mathf.MoveTowards(carryW, hold && def.longGun ? 1 : 0, dt * 5);
        float A = Ease(aimW), run = Ease(runW) * (1 - A); var bodyF = transform.forward; var bR = transform.right; var bU = Vector3.up; var eye = chest.position + bU * .15f; var D = aimPoint - eye; if (D.sqrMagnitude < .01f) D = bodyF; D.Normalize();
        if (punchT > 0) { Jab(bodyF); return; }
        // breath and steps move the barrel a little; holding still helps
        float ts = Time.time, sw = Mathf.Lerp(.9f, 2.3f, Mathf.Clamp01(spd / 3)) * (h.crouch ? .6f : 1), step = Mathf.Sin(ph * 12.566f) * gw, sideStep = Mathf.Sin(ph * 6.283f) * gw;
        if (aimW > .001f && wantBodyTwist)
        {
            float yaw = (Mathf.Clamp(Vector3.SignedAngle(bodyF, new Vector3(D.x, 0, D.z), bU), -80, 80) + (hold ? def.blade : 0)) * A, pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(D.y, -1, 1)) * Mathf.Rad2Deg, -55, 60) * A, push = Mathf.Max(0, recoil) * 1.5f * A;
            spine.rotation = Quaternion.AngleAxis(yaw * .45f, bU) * spine.rotation; chest.rotation = Quaternion.AngleAxis(yaw * .55f, bU) * chest.rotation;
            var rt = Vector3.Cross(bU, new Vector3(D.x, 0, D.z).normalized); chest.rotation = Quaternion.AngleAxis(-pitch * .55f - push + 3f * A, rt) * chest.rotation; spine.rotation = Quaternion.AngleAxis(2.5f * A, rt) * spine.rotation;
            if (neck && hold && def.blade > 0) neck.rotation = Quaternion.AngleAxis(-def.blade * .5f * A, bU) * neck.rotation; if (head) head.rotation = Quaternion.AngleAxis((hold ? -def.blade * .5f : 0) * A, bU) * Quaternion.AngleAxis(-pitch * .25f + push * .5f - 4f * A, rt) * (hold && def.longGun && !def.hip && gun != Gun.Launcher ? Quaternion.AngleAxis(-7 * A, D) : Quaternion.identity) * head.rotation;
        }
        if (throwT < .62f) Throw(bodyF, bR);
        if (!hold)
        {
            // the arms sink back instead of jumping when the weapon goes away
            fadeW = Mathf.MoveTowards(fadeW, 0, dt * 5); if (mag) mag.SetActive(false); if (kept && fadeW > 0) { float k = Ease(fadeW); var kr = transform.rotation * keepR; var kp = transform.TransformPoint(keepP); var kh = kr * Quaternion.Inverse(gripRotR); IK(upR, foR, haR, kp - kh * Vector3.Scale(gripPosR, haR.lossyScale), Vector3.down + bR * .55f, k); haR.rotation = Quaternion.Slerp(haR.rotation, kh, k); } return;
        }
        var F = D; var R = Vector3.Cross(bU, F).normalized; var U = Vector3.Cross(F, R);
        // aim pose
        var wob = Quaternion.AngleAxis((Mathf.PerlinNoise(ts * .8f, seed) - .5f) * sw + sideStep * .5f, U) * Quaternion.AngleAxis((Mathf.PerlinNoise(seed, ts * .7f) - .5f) * sw * .8f + step * .35f, R); float back = Mathf.Max(0, recoil);
        Vector3 aimPos, carryPos; Quaternion aimRot = Quaternion.LookRotation(Quaternion.AngleAxis(-recoil * 3.6f, R) * Quaternion.AngleAxis(kickY * .9f, U) * wob * F, Quaternion.AngleAxis(kickY * 1.4f, F) * U), carryRot;
        if (def.hip) { aimPos = h.Bone0.position + (bodyF * .15f + bR * .20f + bU * .12f) * scale + F * .08f * scale - F * back * .05f + (U * step * .006f + R * sideStep * .008f); var hf = aimPoint - aimPos; if (hf.sqrMagnitude > .6f) { hf.Normalize(); aimRot = Quaternion.LookRotation(Quaternion.AngleAxis(-recoil * 1.5f, R) * Quaternion.AngleAxis(kickY * .6f, U) * wob * hf, U); } }
        else if (def.longGun) aimPos = upR.position + (F * (gun == Gun.Launcher ? .10f : def.butt + .062f) + U * (gun == Gun.Launcher ? .06f : def.lift) + R * (gun == Gun.Launcher ? -.04f : .012f)) * scale - F * back * .04f + (U * step * .004f + R * sideStep * .004f);
        else aimPos = Vector3.Lerp(upL.position, upR.position, .56f) + (F * .50f + U * .045f) * scale - F * back * .055f + U * (back * .014f) + (U * step * .005f + R * sideStep * .005f);
        // carried: muzzle down to the left across the body; running: across the chest, muzzle up, rocking with the steps; after a fight a pistol stays in both hands, low
        var cp = chest.position; carryPos = cp + (bodyF * (.18f + step * .006f) - bU * (.11f - step * .010f) + bR * (.13f + sideStep * .012f)) * scale; carryRot = Quaternion.LookRotation((bodyF * .60f - bR * .62f - bU * .50f).normalized, bU + bodyF * .4f);
        if (def.hip) { carryPos = h.Bone0.position + (bodyF * (.16f + step * .006f) + bU * (.10f + step * .010f) + bR * (.22f + sideStep * .012f)) * scale; carryRot = Quaternion.LookRotation((bodyF * .86f - bR * .22f - bU * .42f).normalized, bU); }
        if (run > 0 && !def.hip) { var rp = cp + (bodyF * .23f - bU * (.17f - step * .022f) + bR * (.10f + sideStep * .030f)) * scale; var rr = Quaternion.LookRotation((bodyF * .34f - bR * .80f + bU * (.42f + step * .06f)).normalized, bU + bodyF * .35f + bR * sideStep * .10f); carryPos = Vector3.Lerp(carryPos, rp, run); carryRot = Quaternion.Slerp(carryRot, rr, run); }
        // a moment after aiming the long gun is only lowered a little
        float low = def.longGun && !def.hip ? Mathf.Clamp01(readyT * 1.2f) * (1 - A) * (1 - run) : 0; if (low > 0) { low = Ease(low); carryPos = Vector3.Lerp(carryPos, cp + (bodyF * .13f - bU * .06f + bR * .13f) * scale, low); carryRot = Quaternion.Slerp(carryRot, Quaternion.LookRotation((bodyF * .80f - bR * .12f - bU * .55f).normalized, bU), low); }
        bool loading = reloadT > 0 && def.reload > 0; float u01 = loading ? 1 - Mathf.Clamp01(reloadT / def.reload) : 0, rel = loading ? S(u01, 0, .10f) * (1 - S(u01, .90f, 1f)) : 0;
        var pos = aimPos; var rot = aimRot; float w = A;
        if (def.longGun) { pos = Vector3.Lerp(carryPos, aimPos, A); rot = Quaternion.Slerp(carryRot, aimRot, A); w = Ease(carryW); }
        else if (gun == Gun.Grenade) w = 0;
        else if (readyW > 0) { float q = Ease(readyW); var lp0 = Vector3.Lerp(upL.position, upR.position, .55f) + (bodyF * (.33f + step * .006f) - bU * (.29f - step * .010f) + bR * sideStep * .012f) * scale; var lr0 = Quaternion.LookRotation((bodyF * .72f - bU * .69f).normalized, bU + bodyF * .6f); pos = Vector3.Lerp(lp0, aimPos, A); rot = Quaternion.Slerp(lr0, aimRot, A); w = Mathf.Max(A, q); }
        if (rel > 0)
        {
            // the weapon comes in front of the chest, tipped so that the hand finds the well
            var rp = def.longGun ? cp + (bodyF * .20f - bU * .06f + bR * .13f) * scale : cp + (bodyF * .30f - bU * .04f + bR * .07f) * scale; var rr = gun == Gun.Launcher ? Quaternion.LookRotation((bodyF * .85f - bR * .2f + bU * .2f).normalized, bU) : def.longGun ? Quaternion.LookRotation((bodyF * .78f - bR * .34f + bU * .34f).normalized, (bU - bR * .35f).normalized) : Quaternion.LookRotation((bodyF * .82f - bR * .28f + bU * .42f).normalized, (bU - bR * .45f).normalized);
            if (def.hip) { rp = carryPos + (bodyF * .03f + bU * .05f) * scale; rr = carryRot * Quaternion.Euler(-14, 0, 8); }
            float m = Bump(u01, .10f, .18f) * 4 - Bump(u01, .64f, .74f) * 7 - Bump(u01, .80f, .88f) * 3; rr = rr * Quaternion.Euler(m, 0, 0); float kr = rel * (A > .5f ? .72f : 1); pos = Vector3.Lerp(pos, rp, kr); rot = Quaternion.Slerp(rot, rr, kr); w = Mathf.Max(w, rel);
        }
        // working the bolt
        if (boltT > 0) { float q = Bump(1.05f - boltT, .22f, .98f), q2 = Bump(1.05f - boltT, .45f, .72f); rot = rot * Quaternion.Euler(2.5f * q, 0, -8 * q); pos -= F * (.012f * q + .014f * q2) * scale; }
        // drawing: from beside the hip, where the hanging hand already is
        if (drawT > 0 && w > 0) { float len = def.longGun ? .46f : .34f, q = Ease(Mathf.Clamp01(drawT / len)); var dp = h.Bone0.position + (bR * .24f - bU * .06f + bodyF * .05f) * scale; var dr = Quaternion.LookRotation((-bU * .93f + bodyF * .36f).normalized, bodyF); pos = Vector3.Lerp(pos, dp, q) + (bodyF * .12f + bR * .05f) * (Mathf.Sin(q * Mathf.PI) * scale); rot = Quaternion.Slerp(rot, dr, q); w *= Mathf.Lerp(1, .75f, q); }
        if (w <= .001f) { kept = false; if (mag) mag.SetActive(false); return; }
        var handRot = rot * Quaternion.Inverse(gripRotR); var wrist = pos - handRot * Vector3.Scale(gripPosR, haR.lossyScale);
        var side = Vector3.Lerp(bR, R, A); IK(upR, foR, haR, wrist, Vector3.down + side * .55f, w); haR.rotation = Quaternion.Slerp(haR.rotation, handRot, w); kept = true; fadeW = w; if (w > .6f) { posedF = Time.frameCount; muzzleL = transform.InverseTransformPoint(muzzle ? muzzle.position : model.transform.position + model.transform.forward * .3f); if (shell) { shellL = transform.InverseTransformPoint(shell.position); shellR = transform.InverseTransformDirection(shell.right); } } keepP = transform.InverseTransformPoint(pos); keepR = Quaternion.Inverse(transform.rotation) * rot;
        if (throwT < .62f && throwLeft || !left || (!def.longGun && aimW < .02f && rel <= 0 && readyW <= .001f)) { if (mag) mag.SetActive(false); return; }
        // left hand: under the fore-end for long guns, around the right hand for a pistol; works the weapon while reloading
        var mt = model.transform; var lp = left.position; Vector3 gF = mt.forward, gR = mt.right, gU = mt.up; Quaternion lr; float wl = def.longGun ? w : Mathf.Max(A, Mathf.Max(rel, Ease(readyW))); if (pumpT > 0 && !loading) lp -= gF * (Bump(.72f - pumpT, .30f, .62f) * .085f);
        bool showMag = false; if (loading) lp = Reload(u01, rel, lp, mt, gF, gR, gU, cp, bodyF, bR, bU, out showMag);
        if (gun == Gun.Minigun || gun == Gun.BananaMinigun) lr = Quaternion.LookRotation((gR * .92f - gU * .15f + gF * .25f).normalized, (-gU * .9f + gR * .2f).normalized); else if (def.longGun) lr = Quaternion.LookRotation((gR * .72f + gF * .5f + gU * .12f).normalized, (gU * .85f + gR * .35f).normalized); else lr = Quaternion.LookRotation((gF * .72f - gU * .42f + gR * .35f).normalized, gR);
        if (drawT > 0) wl *= 1 - Ease(Mathf.Clamp01(drawT / .3f)); var lHand = lr * Quaternion.Inverse(gripRotL); var lw = lp - lHand * Vector3.Scale(gripPosL, haL.lossyScale);
        if (def.longGun && !loading) lw = Along(lw, lw + (mt.position + gF * .07f - left.position) * .999f, upL.position, (Vector3.Distance(upL.position, foL.position) + Vector3.Distance(foL.position, haL.position)) * .95f); IK(upL, foL, haL, lw, Vector3.down - side * .5f, wl); haL.rotation = Quaternion.Slerp(haL.rotation, lHand, wl); Magazine(showMag, lp, mt, gU, gF);
    }
    // as far towards the fore-end as the arm reaches
    static Vector3 Along(Vector3 far, Vector3 near, Vector3 sh, float reach)
    {
        var f = far - sh; if (f.magnitude <= reach) return far; var d = near - far; float a = Vector3.Dot(d, d), b = Vector3.Dot(f, d), c = Vector3.Dot(f, f) - reach * reach, q = b * b - a * c; if (a < 1e-6f) return far; float k = q > 0 ? (-b - Mathf.Sqrt(q)) / a : -b / a; return far + d * Mathf.Clamp01(k);
    }
    // Where the left hand is during a reload: to the magazine, down to the belt with it, up with a new one, over the bolt, back. Shotguns
    // take shell after shell, the launcher takes a rocket from the front.
    Vector3 Reload(float u, float rel, Vector3 fore, Transform mt, Vector3 gF, Vector3 gR, Vector3 gU, Vector3 cp, Vector3 bf, Vector3 br, Vector3 bu, out bool showMag)
    {
        var belt = cp + (-bu * .34f - br * .17f + bf * .11f) * scale; showMag = false;
        if (gun == Gun.Shotgun)
        {
            float n = 4, q = Mathf.Clamp01((u - .08f) / .74f) * n, f = q - Mathf.Floor(q); if (u < .08f) return Vector3.Lerp(fore, belt, S(u, 0, .08f)); var port = mt.position - gU * .055f + gF * .10f; if (u > .82f) { var pmp = fore - gF * (Bump(u, .88f, .97f) * .085f); return Vector3.Lerp(belt, pmp, S(u, .82f, .89f)); } showMag = f < .62f; return f < .55f ? Vector3.Lerp(belt, port, S(f, .05f, .5f)) + gF * (S(f, .48f, .58f) * .03f) : Vector3.Lerp(port + gF * .03f, belt, S(f, .62f, .98f));
        }
        if (gun == Gun.Launcher) { var tip = muzzle ? muzzle.position : mt.position + gF * .5f; var bk = cp + (-bf * .10f - bu * .10f - br * .26f) * scale; var p = Vector3.Lerp(fore, bk, S(u, .05f, .28f)); p = Vector3.Lerp(p, tip + gF * .10f, S(u, .36f, .62f)); p = Vector3.Lerp(p, tip - gF * .02f, S(u, .64f, .76f)); showMag = u > .28f && u < .74f; return Vector3.Lerp(p, fore, S(u, .80f, .95f)); }
        var well = def.longGun ? mt.position - gU * .10f + gF * .05f : mt.position - gU * .10f - gF * .015f; var bolt = def.longGun ? mt.position + gU * .035f + gF * .06f - gR * .035f : mt.position + gU * .045f + gF * .02f; var h1 = Vector3.Lerp(fore, well, S(u, .02f, .12f)); h1 = Vector3.Lerp(h1, belt, S(u, .14f, .32f)); h1 = Vector3.Lerp(h1, well - gU * .07f, S(u, .42f, .60f)); h1 = Vector3.Lerp(h1, well, S(u, .61f, .68f)); h1 = Vector3.Lerp(h1, bolt, S(u, .71f, .80f)); h1 -= gF * (Bump(u, .80f, .89f) * .07f); showMag = u > .13f && u < .30f || u > .40f && u < .68f; return Vector3.Lerp(h1, fore, S(u, .89f, .99f));
    }
    void Magazine(bool on, Vector3 at, Transform mt, Vector3 gU, Vector3 gF)
    {
        if (!on) { if (mag && mag.activeSelf) mag.SetActive(false); return; } if (!mag) { if (!magM) magM = Mats.Lit(new Color(.05f, .05f, .055f), .4f, .3f); mag = new GameObject("magazine"); var b = new MB(); b.BoxC(Vector3.zero, new Vector3(1, 1, 1)); b.Build("mag", magM, mag.transform, false); Game.SetLayer(mag, gameObject.layer); }
        if (!mag.activeSelf) mag.SetActive(true); mag.transform.localScale = gun == Gun.Shotgun ? new Vector3(.02f, .02f, .06f) : gun == Gun.Launcher ? new Vector3(.07f, .07f, .30f) : def.longGun ? new Vector3(.024f, .15f, .055f) : new Vector3(.022f, .10f, .032f); mag.transform.SetPositionAndRotation(at + gU * (def.longGun ? .02f : .03f), Quaternion.LookRotation(gF, gU));
    }
    // overarm throw, with the hand that has no gun in it
    void Throw(Vector3 f, Vector3 r)
    {
        float t = throwT, sg = throwLeft ? -1 : 1, up = S(t, 0, .15f), go = S(t, .14f, .28f), end = S(t, .34f, .60f), w = up * (1 - end); var sh = throwLeft ? upL : upR; spine.rotation = Quaternion.AngleAxis(sg * (Mathf.Lerp(24, -22, go)) * w, Vector3.up) * spine.rotation; chest.rotation = Quaternion.AngleAxis(Mathf.Lerp(-8, 12, go) * w, r) * Quaternion.AngleAxis(sg * Mathf.Lerp(14, -14, go) * w, Vector3.up) * chest.rotation;
        var a = sh.position + (-f * .20f + Vector3.up * .30f + r * (sg * .16f)) * scale; var b = sh.position + (f * .56f + Vector3.up * .14f - r * (sg * .04f)) * scale; var c = sh.position + (f * .30f - Vector3.up * .34f - r * (sg * .18f)) * scale; var p = Vector3.Lerp(Vector3.Lerp(a, b, go), c, S(t, .28f, .50f)); IK(sh, throwLeft ? foL : foR, throwLeft ? haL : haR, p, r * sg + Vector3.down * .3f, w);
    }
    public void Toss() { throwT = 0; throwLeft = model && model.activeSelf && gun != Gun.Grenade; }
    // the plain punch of bodies without motion clips
    void Jab(Vector3 bodyF)
    {
        float k = Mathf.Sin(Mathf.Clamp01(punchT / .34f) * Mathf.PI); bool lft = punchLeft; var sh = lft ? upL : upR;
        spine.rotation = Quaternion.AngleAxis((lft ? 24 : -24) * k, Vector3.up) * spine.rotation;
        IK(sh, lft ? foL : foR, lft ? haL : haR, sh.position + (bodyF * Mathf.Lerp(.22f, .62f, k) + Vector3.up * Mathf.Lerp(-.12f, .04f, k)) * scale, Vector3.down + transform.right * (lft ? -.6f : .6f), Mathf.Clamp01(k * 2.2f));
        var other = lft ? upR : upL; IK(other, lft ? foR : foL, lft ? haR : haL, other.position + (bodyF * .24f + Vector3.up * .02f) * scale, Vector3.down, Mathf.Clamp01(k * 2));
    }
    bool punchLeft; public void Punch() { punchT = .34f; punchLeft = !punchLeft; }
}
