using System.Collections.Generic;
using UnityEngine;

// The bank: the vault behind its steel door (drilled or blown open), the cash in it, the alarm, and the three-stage job.
public static partial class Robbery
{
    public const int VAULT = 180000; const float DRILL = 45, GRAB = 25;
    class BankState { public RobPlace p; public GameObject root, drill; public Transform door; public bool open, blown; public float ang, hp = 900, bellT; public readonly List<GameObject> cash = new List<GameObject>(); public AudioSource bell, whine, grind; public VaultTarget target; public Light spark; }
    static readonly Dictionary<RobPlace, BankState> vaults = new Dictionary<RobPlace, BankState>(); static float bankT; static AudioClip bellClip; static Mesh brickMesh, bandMesh; static Material steel, dark, brass, noteMat, paperMat, drillMat;
    static void BankTick(float dt)
    {
        bankT -= dt; if (bankT <= 0) { bankT = .5f; foreach (var p in places) if (p.kind == RobKind.Bank && p.room != null && p.room.WalkIn && p.Near(G.PlayerPos, 75) && !vaults.ContainsKey(p)) vaults[p] = BuildVault(p); }
        foreach (var b in vaults.Values)
        {
            if (b.open && b.ang < 92) { b.ang = Mathf.Min(92, b.ang + dt * (b.blown ? 240 : 46) * Mathf.Clamp01(.25f + (92 - b.ang) / 40f)); b.door.localRotation = Quaternion.Euler(0, -b.ang, 0); }
            if (b.bellT > 0) { b.bellT -= dt; if (!b.bell) b.bell = Sfx.Loop(b.root, Bell(), .8f, 110); b.bell.volume = .8f; if (b.bellT <= 0 && b.bell) { Object.Destroy(b.bell); b.bell = null; } }
        }
    }
    // a hammer bell: fourteen strikes a second
    static AudioClip Bell()
    {
        if (bellClip) return bellClip; const int SR = 44100; var d = new float[SR]; float[] f = { 1480, 2230, 2960, 4010 }, a = { .5f, .34f, .22f, .12f }; for (int i = 0; i < SR; i++) { float t = i / (float)SR, q = Mathf.Repeat(t, 1 / 14f), s = 0; for (int k = 0; k < 4; k++) s += Mathf.Sin(2 * Mathf.PI * f[k] * t) * a[k]; d[i] = s * (.35f + .65f * Mathf.Exp(-q * 34)) * .5f; } bellClip = AudioClip.Create("alarm bell", SR, 1, SR, false); bellClip.SetData(d, 0); return bellClip;
    }
    static void Mats0()
    {
        if (steel) return; steel = Mats.Lit(new Color(.52f, .53f, .55f), .62f, 1f); dark = Mats.Lit(new Color(.10f, .105f, .11f), .5f, .85f); brass = Mats.Lit(new Color(.80f, .60f, .24f), .76f, 1f); noteMat = Mats.Lit(new Color(.30f, .42f, .28f), .2f); paperMat = Mats.Lit(new Color(.86f, .84f, .76f), .2f); drillMat = Mats.Lit(new Color(.85f, .42f, .06f), .45f, .2f);
        var a = new MB(); var b = new MB(); for (int i = 0; i < 2; i++) for (int k = 0; k < 3; k++) { var c = new Vector3(-.07f + i * .14f, .055f, -.07f + k * .07f); a.BoxC(c, new Vector3(.132f, .11f, .064f)); b.BoxC(c, new Vector3(.03f, .112f, .066f)); } brickMesh = RoomKind.ToMesh(a, "bricks"); bandMesh = RoomKind.ToMesh(b, "bands");
    }
    static BankState BuildVault(RobPlace p)
    {
        Mats0(); var t = p.room.t; var b = new BankState { p = p, root = new GameObject("Vault") }; b.root.transform.SetParent(t, false); b.root.transform.localPosition = new Vector3(2.5f, 1.4f, 6.2f);
        // the door, hung on its right edge, opening into the lobby
        var dg = new GameObject("vault door"); b.door = dg.transform; b.door.SetParent(t, false); b.door.localPosition = new Vector3(3.55f, 0, 6.42f); var s = new MB(); s.Box(new Vector3(-2.09f, .07f, -.02f), new Vector3(-.01f, 2.34f, .22f), .25f, true, true); s.Box(new Vector3(-1.94f, .22f, -.075f), new Vector3(-.16f, 2.19f, -.02f), .25f, true, true); s.Build("slab", steel, b.door);
        var k = new MB(); foreach (var (x, y) in new[] { (-1.84f, .32f), (-1.84f, 2.09f), (-.26f, .32f), (-.26f, 2.09f), (-1.84f, 1.2f), (-.26f, 1.2f) }) k.BoxC(new Vector3(x, y, -.09f), new Vector3(.09f, .09f, .04f), .25f, true, true); k.Ring(new Vector3(-1.05f, 1.2f, -.085f), Vector3.right, Vector3.up, .70f, .07f, 40); foreach (float y in new[] { .45f, .95f, 1.45f, 1.95f }) k.BoxC(new Vector3(-2.11f, y, .1f), new Vector3(.12f, .1f, .1f), .25f, true, true); k.Build("trim", dark, b.door);
        var w = new MB(); w.Ring(new Vector3(-1.05f, 1.2f, -.25f), Vector3.right, Vector3.up, .33f, .045f, 30); for (int i = 0; i < 5; i++) { float a = i * Mathf.PI * 2 / 5; var d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0); w.BoxR(new Vector3(-1.05f, 1.2f, -.25f) + d * .2f, new Vector3(.036f, .4f, .036f), Quaternion.Euler(0, 0, -a * Mathf.Rad2Deg)); } w.BoxC(new Vector3(-1.05f, 1.2f, -.16f), new Vector3(.12f, .12f, .2f), .25f, true, true); w.Build("wheel", brass, b.door);
        var bc = dg.AddComponent<BoxCollider>(); bc.center = new Vector3(-1.05f, 1.2f, .09f); bc.size = new Vector3(2.08f, 2.27f, .26f); var tg = new GameObject("vault target") { layer = Game.LCar }; tg.transform.SetParent(b.door, false); var tc = tg.AddComponent<BoxCollider>(); tc.isTrigger = true; tc.center = new Vector3(-1.05f, 1.2f, .08f); tc.size = new Vector3(2.08f, 2.27f, .34f); b.target = tg.AddComponent<VaultTarget>(); b.target.hit = (pow) => VaultHit(b, pow);
        // the money
        void Brick(Vector3 at, float yaw) { var g = new GameObject("cash"); g.transform.SetParent(t, false); g.transform.localPosition = at; g.transform.localRotation = Quaternion.Euler(0, yaw, 0); foreach (var (m, mt) in new[] { (brickMesh, noteMat), (bandMesh, paperMat) }) { var c = new GameObject("part"); c.transform.SetParent(g.transform, false); c.AddComponent<MeshFilter>().sharedMesh = m; var r = c.AddComponent<MeshRenderer>(); r.sharedMaterial = mt; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; } b.cash.Add(g); }
        for (int j = 0; j < 2; j++) { for (int i = 0; i < 4; i++) for (int z = 0; z < 3; z++) Brick(new Vector3(1.64f + i * .31f, .54f + j * .113f, 8.7f + z * .3f), Random.Range(-4f, 4f)); for (int i = 0; i < 6; i++) Brick(new Vector3(1.15f + i * .36f, .35f + j * .113f, 10.25f), Random.Range(-5f, 5f)); } return b;
    }
    static void VaultHit(BankState b, float pow)
    {
        if (b.open) return; b.hp -= pow; if (pow > 60 && job == null && !b.p.alarmed) { b.p.alarmed = true; b.bellT = 120; Call(b.p, 6, 3, "BANK ALARM"); } if (b.hp > 0) { if (pow > 60 && job is BankJob) G.hud.Toast($"VAULT DOOR {Mathf.CeilToInt(Mathf.Clamp01(b.hp / 900f) * 100)} %", new Color(1, .8f, .5f)); return; } Open(b, true);
    }
    static void Open(BankState b, bool blown) { if (b.open) return; b.open = true; b.blown = blown; StopDrill(b); Sfx.At(Sfx.CrashBig, b.root.transform.position, 1, .7f, 90); Sfx.At(Sfx.Clang, b.root.transform.position, 1, .6f, 70, .5f); if (blown) for (int i = 0; i < 8; i++) Fx.Smoke(b.root.transform.position + Random.insideUnitSphere, Random.insideUnitSphere, 1.2f, .4f, 2.6f); if (b.p.room != null) b.p.room.Shatter(b.p.Out); }
    static void StopDrill(BankState b) { if (b.whine) Object.Destroy(b.whine); if (b.grind) Object.Destroy(b.grind); b.whine = b.grind = null; if (b.spark) b.spark.enabled = false; }
    static void BankReset(RobPlace p) { if (p.kind != RobKind.Bank || !vaults.TryGetValue(p, out var b)) return; b.open = b.blown = false; b.ang = 0; b.hp = 900; b.door.localRotation = Quaternion.identity; b.bellT = .01f; StopDrill(b); if (b.drill) Object.Destroy(b.drill); foreach (var c in b.cash) if (c) c.SetActive(true); }
    // the thermal drill on its tripod
    static void SetDrill(BankState b)
    {
        if (b.drill) return; Mats0(); var g = b.drill = new GameObject("thermal drill"); g.transform.SetParent(b.p.room.t, false); g.transform.localPosition = new Vector3(2.32f, 0, 5.92f); var o = new MB(); o.BoxC(new Vector3(0, 1.2f, 0), new Vector3(.24f, .26f, .5f), .25f, true, true); o.BoxC(new Vector3(.34f, .16f, -.15f), new Vector3(.3f, .28f, .4f)); o.Build("body", drillMat, g.transform);
        var d = new MB(); d.BoxC(new Vector3(0, 1.2f, .3f), new Vector3(.1f, .1f, .16f), .25f, true, true); d.BoxR(new Vector3(0, 1.2f, .42f), new Vector3(.034f, .034f, .18f), Quaternion.Euler(0, 0, 45)); d.BoxC(new Vector3(0, 1.36f, -.1f), new Vector3(.16f, .06f, .2f)); foreach (float a in new[] { 20f, 140f, 260f }) { var q = Quaternion.Euler(0, a, 0); var foot = q * new Vector3(0, 0, .42f); d.BoxR(new Vector3(0, 1.08f, 0) * .5f + foot * .5f + Vector3.up * .02f, new Vector3(.035f, 1.14f, .035f), Quaternion.LookRotation(Vector3.Cross(q * Vector3.right, foot - Vector3.up * 1.08f), Vector3.up * 1.08f - foot)); } d.Build("legs", dark, g.transform); var sl = new GameObject("glow"); sl.transform.SetParent(g.transform, false); sl.transform.localPosition = new Vector3(0, 1.2f, .34f); b.spark = sl.AddComponent<Light>(); b.spark.type = LightType.Point; b.spark.color = new Color(1f, .62f, .25f); b.spark.range = 5; b.spark.shadows = LightShadows.None;
        b.whine = Sfx.Loop(g, Sfx.EvPod ? Sfx.EvPod : Sfx.Ev, .5f, 45); b.whine.pitch = 1.5f; b.grind = Sfx.Loop(g, Sfx.Scrape ? Sfx.Scrape : Sfx.Skid, .35f, 45); b.grind.pitch = 1.3f; Sfx.At(Sfx.Clang, g.transform.position + Vector3.up, .6f, .9f, 30);
    }

    // ------------------------------------------------------------------ the job
    public class BankJob : RobJob
    {
        public enum Stage { Control, Vault, Cash } public Stage st; BankState b; float aimG, alarmT, outT, drilled, jamFix, heatT, stT, saidT, aimedT; bool drilling, jammed, started3; readonly List<float> jams = new List<float>(); public int Grabbed { get; private set; }
        static readonly string[] SHOUT = { "Everybody on the floor! Now!", "Nobody move, dammit! This is a robbery!", "On the fucking floor! All of you!", "Nobody move! Hands up!", "Phones down! Get on your knees!", "Stay calm and you all go home!" };
        public BankJob(RobPlace p) : base(p) { tone = new Color(.45f, 1f, .75f); if (!vaults.TryGetValue(p, out b)) vaults[p] = b = BuildVault(p); alarmT = Random.Range(8f, 12f); int n = Random.Range(1, 3); for (int i = 0; i < n; i++) jams.Add(Random.Range(.2f + i * .35f, .5f + i * .35f)); Shout(SHOUT); foreach (var a in p.people) if (a && a.Here && a.role == RobActor.Role.Teller) a.Set(RobActor.Mood.Hands); }
        IEnumerable<RobActor> Staff() { foreach (var a in place.people) if (a && a.role != RobActor.Role.Customer) yield return a; }
        static bool Handled(RobActor a) => !a.Alive || a.mood == RobActor.Mood.Loose || a.controlled;
        bool Inside => place.room.Inside(G.PlayerPos, .2f);
        Vector3 VaultSpot => place.room.P("drill"); Vector3 L(Vector3 v) => place.room.t.TransformPoint(v);
        public override void Abort(string why) { over = true; StopDrill(b); if (why == "busy") { place.cooldown = 120; b.bellT = Mathf.Min(b.bellT, 5); return; } if (Grabbed > 0) Announce(info); Call(place, 2, 3, "BANK ROBBERY"); Close(place); b.bellT = Mathf.Min(b.bellT, 25); }
        void Alarm(float delay, int stars, string say) { if (place.alarmed) return; place.alarmed = true; b.bellT = 200; Call(place, delay, stars, "BANK ALARM"); G.hud.Toast(say, new Color(1, .45f, .4f)); }
        public override void Tick(float dt)
        {
            stT += dt; timer = -1; fear = -1; bar = -1; cash = -1; outT = Inside ? 0 : outT + dt; float away = FlatDist(G.PlayerPos, place.door);
            switch (st) { case Stage.Control: Control(dt); if (outT > 12 || away > 34) Abort("left"); break; case Stage.Vault: Drill(dt); if (outT > 16 || away > 38) Abort("left"); break; case Stage.Cash: Cash(dt); break; }
            if (over || !Inside) return; if (place.alarmed && G.wanted > 0) { heatT += dt; if (heatT > 10) { heatT = 0; G.AddHeat(st == Stage.Cash ? 8 : 4); } }
        }
        // ---- a: nobody reaches for anything
        void Control(float dt)
        {
            int all = 0, ok = 0; bool shout = EDown && Inside && Shout(SHOUT); if (Fired) Alarm(5, 3, "THEY HEARD THE SHOT"); RobActor worst = null; aimedT += dt;
            foreach (var a in Staff())
            {
                all++; if (Handled(a)) { ok++; continue; } bool aim = Aimed(a, 22);
                if (a.role == RobActor.Role.Guard)
                {
                    if (a.mood == RobActor.Mood.Fight) { if (a.ped.hp < 42 && aim && Random.value < dt * 2) a.Surrender(); continue; } a.react -= dt; if (aim) { aimG += dt; if (aimG > .4f) { aimG = 0; if (Random.value < .78f) { a.Surrender(); a.Speak("All right! All right. Easy."); } else { a.Draw(a.gun); a.Speak("Not today!"); } } } else if (a.react <= 0) { a.Draw(a.gun); a.Speak("Drop it!"); } else if (a.mood == RobActor.Mood.Work) a.transform.rotation = Quaternion.Slerp(a.transform.rotation, Quaternion.LookRotation(new Vector3(G.PlayerPos.x - a.transform.position.x, 0, G.PlayerPos.z - a.transform.position.z)), dt * 5); continue;
                }
                a.fear = Mathf.Clamp01(a.fear + (aim ? .5f : -.02f) * dt + (shout ? aim ? .22f : .13f : 0) + (Fired ? .35f : 0)); if (a.mood == RobActor.Mood.Work) a.Set(RobActor.Mood.Hands); if (a.fear >= 1) { a.Set(RobActor.Mood.Kneel); ok++; Sfx.At(a.body.female ? Sfx.ScreamW : Sfx.Grunt, a.transform.position + Vector3.up, .4f, 1.1f, 25); continue; } if (!aim && (!worst || a.fear < worst.fear)) worst = a;
            }
            alarmT -= dt; if (alarmT <= 0 && worst && !place.alarmed) { worst.PressAlarm(); Alarm(9, 2, "A TELLER HIT THE SILENT ALARM"); }
            stage = $"CONTROL THE ROOM   {ok} / {all}"; hint = "Aim at the staff      <b>E</b> shout"; bar = all > 0 ? ok / (float)all : 1; if (ok >= all && stT > 1) { st = Stage.Vault; stT = 0; G.hud.Toast("THE ROOM IS YOURS", tone); foreach (var a in place.people) if (a && a.Here && a.role == RobActor.Role.Customer && a.mood == RobActor.Mood.Work) a.Set(RobActor.Mood.Cower); }
        }
        // ---- b: 45 seconds of drilling, or something that goes bang
        void Drill(float dt)
        {
            if (b.open) { Opened(); return; } bool near = FlatDist(G.PlayerPos, VaultSpot) < 2.3f; if (!place.alarmed && stT > 14) Alarm(8, 2, "SOMEBODY OUTSIDE CALLED IT IN"); if (!started3 && drilled > .4f) { started3 = true; Call(place, 1, 3, "BANK ROBBERY"); }
            if (!drilling) { stage = "GET THROUGH THE VAULT DOOR"; hint = "Set up the thermal drill, or blow the door (three rockets)"; bar = 1 - Mathf.Clamp01(b.hp / 900f); if (bar < .02f) bar = -1; if (near) { prompt = "Press <b>E</b> to set up the thermal drill"; if (EDown) { drilling = true; SetDrill(b); G.hud.Say("You", "Forty-five seconds. Keep them on the floor."); } } return; }
            if (!jammed && jams.Count > 0 && drilled > jams[0]) { jams.RemoveAt(0); jammed = true; jamFix = 0; Sfx.At(Sfx.Clang, b.root.transform.position, 1, .75f, 60); G.hud.Toast("THE DRILL HAS JAMMED", new Color(1, .6f, .35f)); }
            if (b.whine) { b.whine.volume = Mathf.MoveTowards(b.whine.volume, jammed ? .1f : .5f, dt); b.whine.pitch = Mathf.MoveTowards(b.whine.pitch, jammed ? .6f : 1.5f + Mathf.Sin(Time.time * 7) * .05f, dt * 2); b.grind.volume = jammed ? 0 : .3f + Random.value * .12f; }
            var tip = b.drill.transform.TransformPoint(new Vector3(0, 1.2f, .48f)); if (b.spark) { b.spark.enabled = !jammed; b.spark.intensity = Random.Range(1.5f, 5f); }
            if (jammed) { stage = "THE DRILL HAS JAMMED"; hint = "Hold <b>E</b> at the drill to clear it"; bar = drilled; timer = DRILL * (1 - drilled); if (Random.value < dt * 6) Fx.Smoke(tip, Vector3.up * .5f, .25f, .4f, 1.2f); if (near) { prompt = "Hold <b>E</b> to clear the jam"; if (EHeld) { jamFix += dt; hold = jamFix / .9f; if (jamFix > .9f) { jammed = false; Sfx.At(Sfx.Pump, tip, .8f, .8f, 30); } } else jamFix = 0; } return; }
            drilled += dt / DRILL; if (Random.value < dt * 22) Fx.Scrape(tip, -b.p.room.t.forward, Random.Range(4f, 7f)); if (Random.value < dt * 5) Fx.Smoke(tip, Vector3.up * .6f, .3f, .55f, 1.4f); stage = "DRILLING"; hint = "Hold the room until it is through"; bar = Mathf.Clamp01(drilled); timer = DRILL * Mathf.Max(0, 1 - drilled); if (drilled >= 1) Open(b, false);
        }
        void Opened() { st = Stage.Cash; stT = 0; StopDrill(b); G.hud.Big("VAULT OPEN", tone, 2.2f); if (!place.alarmed) { place.alarmed = true; b.bellT = 200; } Call(place, 1, 4, "BANK ROBBERY"); }
        // ---- c: as much as you dare
        float part; void Cash(float dt)
        {
            var l = place.room.Local(G.PlayerPos); bool inVault = l.z > 7.3f && Inside; bar = Grabbed / (float)VAULT; cash = Grabbed; stage = Grabbed >= VAULT ? "THE BAG IS FULL" : Grabbed > 0 ? "FILL THE BAG" : "TAKE THE MONEY"; hint = Grabbed >= VAULT ? "Get out and lose the police" : inVault ? "Hold <b>E</b> to grab the cash" : Grabbed > 0 ? "Go back for more, or get out" : "Into the vault";
            if (inVault && Grabbed < VAULT) { prompt = "Hold <b>E</b> to grab the cash"; if (EHeld) { part += VAULT / GRAB * dt; int n = (int)(part / 100) * 100; if (n > 0) { n = Mathf.Min(n, VAULT - Grabbed); part -= n; Grabbed += n; Took(info, n, false); int left = Mathf.CeilToInt(b.cash.Count * (1 - Grabbed / (float)VAULT)); for (int i = 0; i < b.cash.Count; i++) if (b.cash[i] && b.cash[i].activeSelf != i < left) b.cash[i].SetActive(i < left); } saidT -= dt; if (saidT <= 0) { saidT = .28f; Sfx.Play(Sfx.Cash, .35f, Random.Range(.9f, 1.15f)); } } }
            if (!Inside && FlatDist(G.PlayerPos, place.door) > 4.5f) { if (Grabbed > 0) { over = true; Announce(info); Close(place); b.bellT = Mathf.Min(b.bellT, 60); G.hud.Toast("LOSE THE POLICE TO KEEP THE MONEY", tone); Scene(place); } else if (outT > 10) Abort("left"); }
        }
        // for the automated test
        public void TestControl() { foreach (var a in Staff()) if (!Handled(a)) { if (a.role == RobActor.Role.Guard) a.Surrender(); else a.Set(RobActor.Mood.Kneel); } }
        public void TestSkipDrill() { drilling = true; SetDrill(b); jams.Clear(); jammed = false; drilled = .995f; } public bool VaultOpen => b.open; public float DrillLeft => DRILL * (1 - drilled);
    }
}

// What bullets, rockets and grenades hit on the vault door (and on cash machines and the armoured van).
public class VaultTarget : MonoBehaviour, IShootable
{
    public System.Action<float> hit; public System.Action<float> bullet;
    public void Bullet(float dmg, Vector3 at, bool byPlayer) { if (!byPlayer) return; if (bullet != null) bullet(dmg); else hit?.Invoke(dmg * .03f); }
    public void Blast(float power, bool byPlayer) { hit?.Invoke(power); }
}
