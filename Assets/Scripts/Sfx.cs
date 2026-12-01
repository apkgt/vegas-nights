using System.Collections.Generic;
using UnityEngine;

// Real recordings from Resources/Sfx (see README for the sources); a synthesised stand-in is used only when a file is missing.
public static class Sfx
{
    const int SR = 44100;
    public static AudioClip Engine, Skid, Siren, Horn, Crash, Chime, City, Wind, Spin, Jackpot, Click, Cash;
    public static AudioClip ShotPistol, ShotSmg, ShotShotgun, ShotRifle, ShotRocket, ShotCannon, Boom, Flesh, Clang, Ricochet, Punch, Reload, Dry, Rotor, Diesel, FireLoop, Splash, GlassBreak, Hiss;
    public static AudioClip EngLow, EngMid, EngHigh, EngSport, Road, EvPod, TruckLoop, TankLoop, Skid2, SkidDirt, Scrape, Rattle, Gear, EngStart, DoorOpen, DoorClose, TireBurst, Honk, ReloadRifle, ReloadShotgun, Pump, ShellDrop, CrashSmall, CrashBig, GlassBig, Fall, ScreamW, ScreamM, Grunt, CrowdPanic, CrowdHorror, Murmur, Step, StepDirt, Hydrant, Fountain, Swim, WindGust, CityFar, CityBusy, Cafe, Lobby, CasinoLoop, Roulette, RotorBig, FireBig, Throb, Rumble, Charge, AirOff, Wheel, BeamTone;
    public static AudioClip ShotPlasma, PlasmaHit, Blink, UfoLoop, UfoPulse, MotherLoop, BeamLoop, AlienCall, AlienDie, AlienArrive, AirLoop, AirPop, Ev;
    static AudioSource[] pool; static int poolNext;
    static AudioSource oneShot, horn;
    static System.Random r = new System.Random(5);
    static float N() => (float)(r.NextDouble() * 2 - 1);

    static AudioClip Make(string name, float seconds, System.Func<int, float, float> f)
    {
        int n = (int)(SR * seconds); var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i, i / (float)SR), -1, 1);
        var c = AudioClip.Create(name, n, 1, SR, false); c.SetData(d, 0); return c;
    }

    // ------------------------------------------------------------------ recordings: every file name_0, name_1 ... is one sound with variations
    static readonly Dictionary<string, AudioClip[]> bank = new Dictionary<string, AudioClip[]>(); static readonly Dictionary<AudioClip, AudioClip[]> vars = new Dictionary<AudioClip, AudioClip[]>(); public static int Recorded, Missing;
    static void LoadBank()
    {
        bank.Clear(); vars.Clear(); Missing = 0; var g = new SortedDictionary<string, List<AudioClip>>(System.StringComparer.Ordinal); var all = Resources.LoadAll<AudioClip>("Sfx"); System.Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name)); foreach (var c in all) { int u = c.name.LastIndexOf('_'); string k = u > 0 && u < c.name.Length - 1 && char.IsDigit(c.name[u + 1]) ? c.name.Substring(0, u) : c.name; if (!g.TryGetValue(k, out var l)) g[k] = l = new List<AudioClip>(); l.Add(c); }
        foreach (var kv in g) { var a = kv.Value.ToArray(); bank[kv.Key] = a; foreach (var c in a) vars[c] = a; } Recorded = all.Length;
    }
    static AudioClip Real(string n) { if (bank.TryGetValue(n, out var a) && a.Length > 0 && a[0]) return a[0]; Missing++; Debug.LogWarning("[SFX] no recording: " + n); return null; }
    static AudioClip Any(AudioClip c) => c && vars.TryGetValue(c, out var a) && a.Length > 1 ? a[Random.Range(0, a.Length)] : c;
    static void InitRecorded()
    {
        EngLow = Real("eng_low") ?? Engine; EngMid = Real("eng_mid") ?? Engine; EngHigh = Real("eng_high") ?? Engine; EngSport = Real("eng_sport") ?? Engine; Road = Real("road"); EvPod = Real("ev_pod"); TruckLoop = Real("truck") ?? Diesel; TankLoop = Real("tank") ?? Diesel; Skid2 = Real("skid2"); SkidDirt = Real("skid_dirt"); Scrape = Real("scrape"); Rattle = Real("rattle"); Gear = Real("gear"); EngStart = Real("eng_start"); DoorOpen = Real("door_open"); DoorClose = Real("door_close"); TireBurst = Real("tire") ?? Hiss; Honk = Real("honk") ?? Horn;
        ReloadRifle = Real("reload_rifle") ?? Reload; ReloadShotgun = Real("reload_shotgun") ?? Reload; Pump = Real("pump"); ShellDrop = Real("shell"); CrashSmall = Real("crash_s") ?? Crash; CrashBig = Real("crash_l") ?? Crash; GlassBig = Real("glass_big") ?? GlassBreak; Fall = Real("fall"); ScreamW = Real("scream_w"); ScreamM = Real("scream_m"); Grunt = Real("grunt"); CrowdPanic = Real("crowd_panic"); CrowdHorror = Real("crowd_horror"); Murmur = Real("murmur"); Step = Real("step"); StepDirt = Real("dirt");
        Hydrant = Real("hydrant"); Fountain = Real("fountain"); Swim = Real("swim"); WindGust = Real("wind_gust"); CityFar = Real("city_far"); CityBusy = Real("city_busy"); Cafe = Real("cafe"); Lobby = Real("lobby"); CasinoLoop = Real("casino"); Roulette = Real("roulette"); RotorBig = Real("rotor_big") ?? Rotor; FireBig = Real("fire_big") ?? FireLoop; Throb = Real("throb"); Rumble = Real("rumble"); Charge = Real("charge"); AirOff = Real("air_off"); Wheel = Real("wheel"); BeamTone = Real("beam_tone"); Debug.Log($"[SFX] {Recorded} recordings loaded, {Missing} missing");
    }
    // how fast to play a clip so it lasts this long
    public static float Fit(AudioClip c, float seconds) => c ? Mathf.Clamp(c.length / Mathf.Max(.1f, seconds), .6f, 1.8f) : 1;

    public static void Init(GameObject host)
    {
        LoadBank();
        // V8-ish idle: 50 Hz firing with harmonics and grit (1 s loop, integer cycles so it loops cleanly)
        float lp = 0;
        Engine = Real("eng_idle") ?? Make("engine", 1f, (i, t) =>
        {
            float ph = t * 50f, s = 0;
            for (int h = 1; h <= 9; h++) s += Mathf.Sin(2 * Mathf.PI * ph * h * .5f + h) / h * (h % 2 == 0 ? 1.2f : .7f);
            float fire = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * ph * 2)), 6) * .9f;
            lp += (N() - lp) * .08f;
            return (s * .32f + fire * .5f + lp * .25f) * .55f;
        });
        float bp1 = 0, bp2 = 0;
        Skid = Real("skid") ?? Make("skid", 1f, (i, t) => { bp1 += (N() - bp1) * .35f; bp2 += (bp1 - bp2) * .35f; return (bp1 - bp2) * 1.8f * (.8f + .2f * Mathf.Sin(t * 40)); });
        float sp = 0;
        Siren = Real("siren") ?? Make("siren", 2f, (i, t) => { float f = 720 + 360 * Mathf.Sin(2 * Mathf.PI * .5f * t - Mathf.PI / 2); sp += f / SR; float v = Mathf.Sin(2 * Mathf.PI * sp); return (v > 0 ? 1 : -1) * .18f + v * .22f; });
        Horn = Real("horn") ?? Make("horn", 1f, (i, t) => { float a = Mathf.Sin(2 * Mathf.PI * 415 * t), b = Mathf.Sin(2 * Mathf.PI * 523 * t); return (Mathf.Sign(a) * .5f + a * .3f + Mathf.Sign(b) * .4f) * .22f; });
        float cl = 0;
        Crash = Real("crash_m") ?? Make("crash", .9f, (i, t) => { cl += (N() - cl) * .25f; float env = Mathf.Exp(-t * 6); return (cl * 1.6f + Mathf.Sin(2 * Mathf.PI * 55 * t) * Mathf.Exp(-t * 14) * .9f + N() * .25f * Mathf.Exp(-t * 20)) * env; });
        Chime = Real("bell") ?? Make("chime", .7f, (i, t) => { float s = 0; float[] notes = { 880, 1174.7f, 1568 }; for (int k = 0; k < 3; k++) { float tt = t - k * .08f; if (tt > 0) s += Mathf.Sin(2 * Mathf.PI * notes[k] * tt) * Mathf.Exp(-tt * 7); } return s * .3f; });
        Cash = Real("coin") ?? Make("cash", .5f, (i, t) => { float s = Mathf.Sin(2 * Mathf.PI * (1800 + 600 * Mathf.Sin(t * 60)) * t) * Mathf.Exp(-t * 9); return s * .25f; });
        float b1 = 0, b2 = 0;
        City = Real("city_near") ?? Make("city", 6f, (i, t) => { b1 = (b1 + .02f * N()) / 1.02f; b2 += (N() - b2) * .02f; float hum = Mathf.Sin(2 * Mathf.PI * 60 * t) * .02f; return b1 * 2.2f + b2 * .25f + hum; });
        float w1 = 0;
        Wind = Real("wind") ?? Make("wind", 4f, (i, t) => { w1 += (N() - w1) * .015f; return w1 * 1.4f * (.7f + .3f * Mathf.Sin(t * 1.5707963f)); });
        Spin = Real("spin") ?? Make("spin", .08f, (i, t) => Mathf.Sin(2 * Mathf.PI * 1200 * t) * Mathf.Exp(-t * 50) * .3f);
        Click = Real("click") ?? Make("click", .05f, (i, t) => Mathf.Sin(2 * Mathf.PI * 900 * t) * Mathf.Exp(-t * 80) * .3f);
        Jackpot = Real("jackpot_coins") ?? Make("jackpot", 1.6f, (i, t) => { float s = 0; float[] n = { 523, 659, 784, 1047, 1319, 1568 }; for (int k = 0; k < 6; k++) { float tt = t - k * .11f; if (tt > 0) s += (Mathf.Sin(2 * Mathf.PI * n[k] * tt) + .3f * Mathf.Sin(4 * Mathf.PI * n[k] * tt)) * Mathf.Exp(-tt * 4); } return s * .18f; });

        InitCombat(host); InitVisitors(); InitRecorded();
        oneShot = host.AddComponent<AudioSource>(); oneShot.spatialBlend = 0;
        horn = host.AddComponent<AudioSource>(); horn.clip = Horn; horn.loop = true; horn.volume = .5f; horn.spatialBlend = 0;
    }
    // ------------------------------------------------------------------ positional one-shots (gunshots, hits, explosions)
    // Distant sounds arrive late (340 m/s) and fall off with a natural curve.
    public static void At(AudioClip c, Vector3 p, float vol = 1, float pitch = 1, float maxDist = 120, float delay = 0)
    {
        if (!c || pool == null) return; c = Any(c); var cam = Game.I ? Game.I.cam : null; float d = cam ? Vector3.Distance(cam.transform.position, p) : 0; if (d > maxDist) return;
        AudioSource s = null;
        for (int i = 0; i < pool.Length; i++) { int k = (poolNext + i) % pool.Length; if (!pool[k].isPlaying) { s = pool[k]; poolNext = k + 1; break; } }
        if (!s) { if (vol < .7f) return; s = pool[poolNext % pool.Length]; poolNext++; }
        s.Stop(); s.transform.position = p; s.clip = c; s.volume = vol; s.pitch = pitch; s.maxDistance = maxDist; if (d > 25 || delay > 0) s.PlayDelayed(delay + (d > 25 ? d / 340f : 0)); else s.Play();
    }
    static AnimationCurve falloff;
    public static AudioSource Loop(GameObject on, AudioClip c, float vol, float maxDist)
    {
        var s = on.AddComponent<AudioSource>(); s.clip = c; s.loop = true; s.spatialBlend = 1; s.volume = vol; s.maxDistance = maxDist; s.minDistance = 1; s.rolloffMode = AudioRolloffMode.Custom; s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, falloff); s.dopplerLevel = .4f; s.Play(); return s;
    }
    // A gunshot: shock crack, barrel body, chest thump, then street echoes and a rumbling tail.
    static AudioClip Shot(string name, float len, float crackT, float bodyHz, float bodyT, float thumpHz, float thumpT, float tailT, float tailAmt)
    {
        int n = (int)(SR * len); var d = new float[n]; float l1 = 0, l2 = 0, l3 = 0, k1 = 1 - Mathf.Exp(-2 * Mathf.PI * bodyHz / SR), k2 = 1 - Mathf.Exp(-2 * Mathf.PI * 420f / SR), k3 = 1 - Mathf.Exp(-2 * Mathf.PI * 60f / SR);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR, x = N(); l1 += (x - l1) * k1; l2 += (x - l2) * k2; l3 += (l1 - l3) * k3;
            float crack = x * Mathf.Exp(-t / crackT) + (i < 26 ? 1 - i / 13f : 0), body = (l1 - l3) * 3.2f * Mathf.Exp(-t / bodyT), thump = Mathf.Sin(2 * Mathf.PI * thumpHz * (t + .012f * (1 - Mathf.Exp(-t * 45)))) * Mathf.Exp(-t / thumpT);
            d[i] = (float)System.Math.Tanh(crack * 1.0f + body * 1.5f + thump * 1.25f) + l2 * 3.4f * tailAmt * Mathf.Exp(-t / tailT) * (1 - Mathf.Exp(-t * 55));
        }
        (float at, float g)[] echo = { (.047f, .17f), (.083f, .13f), (.131f, .11f), (.212f, .085f), (.34f, .06f) }; float e1 = 0; var src = (float[])d.Clone();
        foreach (var (at, g) in echo) { int o = (int)(at * SR); e1 = 0; for (int i = o; i < n; i++) { e1 += (src[i - o] - e1) * .16f; d[i] += e1 * g * 2.4f; } }
        float pk = 0; foreach (var v in d) pk = Mathf.Max(pk, Mathf.Abs(v)); for (int i = 0; i < n; i++) d[i] *= .96f / pk * Mathf.Clamp01((n - i) / 2200f);
        var c = AudioClip.Create(name, n, 1, SR, false); c.SetData(d, 0); return c;
    }
    static void InitCombat(GameObject host)
    {
        falloff = new AnimationCurve(new Keyframe(0, 1), new Keyframe(.03f, .85f), new Keyframe(.08f, .52f), new Keyframe(.2f, .25f), new Keyframe(.45f, .085f), new Keyframe(1, 0));
        pool = new AudioSource[56];
        for (int i = 0; i < pool.Length; i++) { var go = new GameObject("Sfx"); go.transform.SetParent(host.transform, false); var a = go.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 1; a.rolloffMode = AudioRolloffMode.Custom; a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, falloff); a.dopplerLevel = 0; pool[i] = a; }
        ShotPistol = Real("pistol") ?? Shot("pistol", .9f, .006f, 2100, .030f, 150, .035f, .16f, .18f);
        ShotSmg = Real("smg") ?? Shot("smg", .6f, .0045f, 2600, .022f, 170, .025f, .12f, .13f);
        ShotShotgun = Real("shotgun") ?? Shot("shotgun", 1.4f, .010f, 1300, .070f, 85, .085f, .30f, .34f);
        ShotRifle = Real("rifle") ?? Shot("rifle", 1.3f, .0075f, 2400, .038f, 120, .045f, .28f, .30f);
        ShotCannon = Real("cannon") ?? Shot("cannon", 2.6f, .016f, 800, .16f, 48, .22f, .75f, .8f);
        float a1 = 0, a2 = 0;
        ShotRocket = Real("rocket") ?? Make("rocket", 1.8f, (i, t) => { float x = N(); a1 += (x - a1) * .34f; a2 += (a1 - a2) * .03f; float env = t < .05f ? t / .05f : Mathf.Exp(-(t - .05f) * 1.7f); return ((a1 - a2) * .9f + (t < .12f ? Mathf.Sin(2 * Mathf.PI * 70 * t) * Mathf.Exp(-t * 22) : 0)) * env; });
        float b1 = 0, b2 = 0, b3 = 0;
        Boom = Real("boom") ?? Make("boom", 3.4f, (i, t) =>
        {
            float x = N(), cut = Mathf.Lerp(.02f, .5f, Mathf.Exp(-t * 5)); b1 += (x - b1) * cut; b2 += (b1 - b2) * .25f; b3 += (x - b3) * .012f;
            float debris = t > .25f && t < 2.2f && r.NextDouble() < .0016 ? N() : 0; float sub = Mathf.Sin(2 * Mathf.PI * (34 + 26 * Mathf.Exp(-t * 7)) * t) * Mathf.Exp(-t * 2.4f);
            return (float)System.Math.Tanh((b1 * 1.9f * Mathf.Exp(-t * 2.0f) + b2 * 1.1f * Mathf.Exp(-t * 1.2f) + b3 * 5f * Mathf.Exp(-t * .9f) + sub * 1.3f + debris * .35f + x * Mathf.Exp(-t * 60)) * 1.15f) * Mathf.Clamp01((3.4f - t) * 2);
        });
        float f1 = 0, f2 = 0;
        Flesh = Real("flesh") ?? Make("flesh", .22f, (i, t) => { f1 += (N() - f1) * .16f; f2 += (f1 - f2) * .4f; return (f2 * 3.2f * Mathf.Exp(-t * 30) + Mathf.Sin(2 * Mathf.PI * 95 * t) * Mathf.Exp(-t * 38) * .7f + N() * .25f * Mathf.Exp(-Mathf.Abs(t - .03f) * 140)) * .9f; });
        float p1 = 0;
        Punch = Real("punch") ?? Make("punch", .25f, (i, t) => { p1 += (N() - p1) * .1f; return (p1 * 4f * Mathf.Exp(-t * 34) + Mathf.Sin(2 * Mathf.PI * 70 * t) * Mathf.Exp(-t * 26) * .9f + N() * .4f * Mathf.Exp(-t * 180)) * .9f; });
        Clang = Real("clang") ?? Make("clang", .5f, (i, t) => { float s = 0; float[] f = { 1430, 2310, 3170, 4270, 5210 }; for (int k = 0; k < 5; k++) s += Mathf.Sin(2 * Mathf.PI * f[k] * t + k) * Mathf.Exp(-t * (16 + k * 6)) / (1 + k * .4f); return (s * .3f + N() * .8f * Mathf.Exp(-t * 130)) * .7f; });
        float rp = 0;
        Ricochet = Real("rico") ?? Make("ricochet", .55f, (i, t) => { float f = 3600 * Mathf.Exp(-t * 2.6f) + 500 + Mathf.Sin(t * 170) * 120; rp += f / SR; return (Mathf.Sin(2 * Mathf.PI * rp) * .35f * Mathf.Exp(-t * 6.5f) + N() * .7f * Mathf.Exp(-t * 110)) * .8f; });
        float Tick(float t, float at, float f, float dec) { float q = t - at; return q < 0 ? 0 : (Mathf.Sin(2 * Mathf.PI * f * q) * .4f + N() * .55f) * Mathf.Exp(-q * dec); }
        Reload = Real("reload_pistol") ?? Make("reload", 1.15f, (i, t) => (Tick(t, .02f, 1900, 90) + Tick(t, .08f, 900, 60) * .7f + Tick(t, .55f, 1200, 70) + Tick(t, .62f, 2300, 110) * .8f + Tick(t, .92f, 1700, 80) + Tick(t, .99f, 2600, 100)) * .55f);
        Dry = Real("dry") ?? Make("dry", .08f, (i, t) => Tick(t, .004f, 2600, 120) * .5f);
        GlassBreak = Real("glass") ?? Make("glass", 1.1f, (i, t) => { float s = 0; for (int k = 0; k < 9; k++) { float at = k * .045f + (k % 3) * .017f, q = t - at; if (q > 0) s += Mathf.Sin(2 * Mathf.PI * (3100 + k * 640 + (k * k % 7) * 210) * q) * Mathf.Exp(-q * (22 + k * 3)) * .5f; } return (s * .5f + N() * (Mathf.Exp(-t * 26) * .9f + (t > .06f && r.NextDouble() < .012 ? .8f : 0) * Mathf.Exp(-t * 5))) * .75f; });
        float h1 = 0; Hiss = Real("hiss") ?? Make("hiss", 1.4f, (i, t) => { float x = N(); h1 += (x - h1) * .5f; return (x - h1) * .8f * Mathf.Exp(-t * 2.2f) * (1 - Mathf.Exp(-t * 60)); });
        float s1 = 0, s2 = 0;
        Splash = Real("splash") ?? Make("splash", .9f, (i, t) => { float x = N(); s1 += (x - s1) * .22f; s2 += (s1 - s2) * .12f; return (s1 - s2) * 1.9f * Mathf.Exp(-t * 4.5f) * (1 - Mathf.Exp(-t * 90)) + s2 * 1.5f * Mathf.Exp(-t * 9); });
        // rotor: 20 blade slaps a second plus turbine whine (whole cycles in one second, so it loops)
        float r1 = 0, r2 = 0;
        Rotor = Real("rotor") ?? Make("rotor", 1f, (i, t) =>
        {
            float ph = Mathf.Repeat(t * 20f, 1), slap = Mathf.Exp(-ph * 7) * (1 - Mathf.Exp(-ph * 60)); float x = N(); r1 += (x - r1) * .11f; r2 += (x - r2) * .45f;
            float thud = Mathf.Sin(2 * Mathf.PI * ph * 2.5f) * slap; return (thud * .75f + r1 * 2.4f * (slap * .9f + .12f) + (r2 * .10f) + Mathf.Sin(2 * Mathf.PI * 1240 * t) * .020f + Mathf.Sin(2 * Mathf.PI * 2480 * t) * .010f) * .75f;
        });
        float d1 = 0, d2 = 0;
        Diesel = Real("diesel") ?? Make("diesel", 1f, (i, t) =>
        {
            float s = 0; for (int h = 1; h <= 10; h++) s += Mathf.Sin(2 * Mathf.PI * 18 * h * t + h * 1.7f) / h; float x = N(); d1 += (x - d1) * .05f; d2 += (x - d2) * .3f;
            float clat = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 9 * t)), 14); return (float)System.Math.Tanh(s * .42f + d1 * 1.9f + d2 * clat * .30f) * .6f;
        });
        float q1 = 0, q2 = 0;
        FireLoop = Real("fire") ?? Make("fireloop", 3f, (i, t) => { float x = N(); q1 += (x - q1) * .03f; q2 += (x - q2) * .25f; float crk = r.NextDouble() < .0009 ? N() : 0; return (q1 * 2.1f + q2 * .12f + crk * .7f) * Mathf.Clamp01(Mathf.Min(t, 3 - t) * 8) * .8f; });
    }
    static void InitVisitors()
    {
        float p0 = 0; ShotPlasma = Real("plasma") ?? Make("plasma", .42f, (i, t) => { float f = 1500 * Mathf.Exp(-t * 11) + 190; p0 += f / SR; return (Mathf.Sin(2 * Mathf.PI * p0) * .55f + Mathf.Sin(4.03f * Mathf.PI * p0) * .25f + N() * .25f * Mathf.Exp(-t * 60)) * Mathf.Exp(-t * 9); });
        float h0 = 0; PlasmaHit = Real("plasma_hit") ?? Make("plasmahit", .5f, (i, t) => { h0 += (N() - h0) * .4f; return (h0 * Mathf.Exp(-t * 12) + Mathf.Sin(2 * Mathf.PI * (420 * Mathf.Exp(-t * 8) + 60) * t) * .5f * Mathf.Exp(-t * 8)) * .8f; });
        Blink = Real("blink") ?? Make("blink", .7f, (i, t) => Mathf.Sin(2 * Mathf.PI * (300 + 1500 * t) * t) * .3f * Mathf.Sin(Mathf.PI * t / .7f) + N() * .1f * Mathf.Exp(-t * 14));
        UfoLoop = Real("ufo") ?? Make("ufo", 2f, (i, t) => { float m = .6f + .4f * Mathf.Sin(2 * Mathf.PI * 5 * t); return (Mathf.Sin(2 * Mathf.PI * 92 * t) * .4f + Mathf.Sin(2 * Mathf.PI * 138.5f * t) * .25f + Mathf.Sin(2 * Mathf.PI * 371 * t) * .08f * m) * m * .7f; });
        UfoPulse = Real("ufo_pulse") ?? Make("ufopulse", 1.2f, (i, t) => Mathf.Sin(2 * Mathf.PI * (700 - 380 * t) * t) * Mathf.Exp(-t * 3) * .4f);
        MotherLoop = Real("mother") ?? Make("mother", 4f, (i, t) => (Mathf.Sin(2 * Mathf.PI * 34 * t) * .5f + Mathf.Sin(2 * Mathf.PI * 51 * t) * .3f + Mathf.Sin(2 * Mathf.PI * 68.25f * t) * .2f) * (.75f + .25f * Mathf.Sin(2 * Mathf.PI * .75f * t)) * .8f);
        BeamLoop = Real("beam") ?? Make("beam", 1f, (i, t) => (Mathf.Sin(2 * Mathf.PI * 220 * t) * .3f + Mathf.Sin(2 * Mathf.PI * 331 * t) * .2f) * (.6f + .4f * Mathf.Sin(2 * Mathf.PI * 14 * t)) * .7f);
        float c0 = 0; AlienCall = Real("alien_call") ?? Make("aliencall", .8f, (i, t) => { c0 += (420 + 260 * Mathf.Sin(t * 38) + 300 * t) / SR; return Mathf.Sin(2 * Mathf.PI * c0) * (.5f + .5f * Mathf.Sin(t * 190)) * Mathf.Sin(Mathf.PI * t / .8f) * .5f; }); AlienDie = Real("alien_die") ?? Make("aliendie", .9f, (i, t) => { c0 += (800 * Mathf.Exp(-t * 2.4f) + 90 * Mathf.Sin(t * 60)) / SR; return Mathf.Sin(2 * Mathf.PI * c0) * Mathf.Exp(-t * 3) * .5f; });
        AlienArrive = Real("arrive") ?? Make("arrive", 5f, (i, t) => (Mathf.Sin(2 * Mathf.PI * 41 * t) * .5f + Mathf.Sin(2 * Mathf.PI * 61.5f * t) * .35f + Mathf.Sin(2 * Mathf.PI * (82 - 4 * t) * t) * .3f) * Mathf.Clamp01(t * 2) * Mathf.Clamp01((5 - t) * .7f) * .8f);
        float a0 = 0; AirLoop = Real("air") ?? Make("air", 2f, (i, t) => { float x = N(); a0 += (x - a0) * .45f; return (x - a0) * .7f; }); AirPop = Real("air_pop") ?? Make("airpop", .5f, (i, t) => { float x = N(); a0 += (x - a0) * .3f; return (x - a0 * .4f) * Mathf.Exp(-t * 9) * .8f; });
        Ev = Real("ev") ?? Make("ev", 1f, (i, t) => (Mathf.Sin(2 * Mathf.PI * 240 * t) * .3f + Mathf.Sin(2 * Mathf.PI * 480 * t) * .14f + Mathf.Sin(2 * Mathf.PI * 720 * t) * .08f) * .5f);
    }
    public static void Play(AudioClip c, float vol = 1f, float pitch = 1f) { if (oneShot && c) { oneShot.pitch = pitch; oneShot.PlayOneShot(Any(c), vol); } }
    // for the tests: what is playing right now
    public static string Playing() { int n = 0, real = 0; var sb = new System.Text.StringBuilder(); foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (a.isPlaying) { n++; if (!a.isVirtual) real++; if (a.volume > .2f) sb.Append($" {(a.clip ? a.clip.name : "?")}:{a.volume:0.00}{(a.isVirtual ? "v" : "")}"); } return $"{n} playing, {real} real:{sb}"; }
    public static void HornOn(bool on) { if (!horn) return; if (on && !horn.isPlaying) horn.Play(); if (!on && horn.isPlaying) horn.Stop(); }
}
