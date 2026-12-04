using System.Collections.Generic;
using UnityEngine;

// The sound of the car you are in: real engine recordings (idle, mid, high) crossfaded and pitched to the revs, tyres on the road,
// three kinds of skid, scraping and loose panels, and the gear lever. The roadster whines like the electric car it is.
public class CarAudio : MonoBehaviour
{
    Car c; AudioSource idle, mid, high, road, skid, skid2, dirt, scrape, rattle; float f = 55, load, dip, lo = 52, hi = 215, scrapeV; int lastGear = 1; bool heavy, tank;
    AudioSource Src(AudioClip clip, float blend = .35f)
    {
        if (!clip) return null; var s = gameObject.AddComponent<AudioSource>(); s.clip = clip; s.loop = true; s.volume = 0; s.spatialBlend = blend; s.dopplerLevel = 0; s.minDistance = 4; s.maxDistance = 120; s.time = Random.value * clip.length * .9f; s.Play(); return s;
    }
    public static CarAudio On(Car c)
    {
        var a = c.gameObject.AddComponent<CarAudio>(); a.c = c; a.tank = c.type == CarType.Tank; a.heavy = c.type == CarType.Truck || c.type == CarType.FireTruck || c.type == CarType.Ambulance;
        if (c.electric) { a.idle = a.Src(Sfx.Ev); a.mid = a.Src(Sfx.EvPod); }
        else if (a.tank) { a.idle = a.Src(Sfx.TankLoop); a.mid = a.Src(Sfx.Diesel); }
        else if (a.heavy) { a.lo = 36; a.hi = 108; a.idle = a.Src(Sfx.TruckLoop); a.mid = a.Src(Sfx.Diesel); }
        else { if (c.type == CarType.Sport) { a.lo = 62; a.hi = 325; } else if (c.type == CarType.Police) a.hi = 245; a.idle = a.Src(c.type == CarType.Sport ? Sfx.EngSport : Sfx.Engine); a.mid = a.Src(Sfx.EngMid); a.high = a.Src(Sfx.EngHigh); }
        a.road = a.Src(Sfx.Road); a.skid = a.Src(Sfx.Skid); a.skid2 = a.Src(Sfx.Skid2); a.dirt = a.Src(Sfx.SkidDirt); a.scrape = a.Src(Sfx.Scrape); a.rattle = a.Src(Sfx.Rattle); return a;
    }
    public void Off() { foreach (var s in new[] { idle, mid, high, road, skid, skid2, dirt, scrape, rattle }) if (s) Destroy(s); Destroy(this); }
    static float S(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    static void V(AudioSource s, float v, float p) { if (!s) return; s.volume = Mathf.Lerp(s.volume, v, 1 - Mathf.Exp(-Time.deltaTime * 16)); s.pitch = p; }
    void Update()
    {
        float dt = Time.deltaTime, sp = c.rb ? c.rb.linearVelocity.magnitude : 0; load = Mathf.MoveTowards(load, c.dead ? 0 : Mathf.Abs(c.throttle), dt * 5); dip = Mathf.MoveTowards(dip, 0, dt * 4); float on = c.dead || c.Sinking ? 0 : 1; bool ground = c.AnyWheel;
        if (c.gear != lastGear) { if (!c.electric && !tank && c.gear > lastGear) { dip = .8f; Sfx.Play(Sfx.Gear, .16f, Random.Range(.95f, 1.1f)); } lastGear = c.gear; }
        if (c.electric) { float r = Mathf.Clamp01(c.rpm01); V(idle, on * (.05f + .26f * r + .16f * load), .42f + 1.55f * r); V(mid, on * (.07f * (1 - r) + .10f * load), .7f + .7f * r); }
        else if (tank) { V(idle, on * (.5f + .3f * load), .78f + .45f * c.rpm01); V(mid, on * (.18f + .3f * load), .75f + .5f * c.rpm01); }
        else
        {
            f = Mathf.Lerp(f, Mathf.Lerp(lo, hi, Mathf.Pow(Mathf.Clamp01(c.rpm01), 1.05f)), 1 - Mathf.Exp(-dt * 15)); float k = on * (1 - dip * .55f);
            if (heavy) { float w = S(45, 85, f); V(idle, k * (1 - w * .6f) * (.34f + .25f * load), f / 41f); V(mid, k * w * (.30f + .35f * load), f / 48f); }
            else { float wi = 1 - S(76, 112, f), wh = S(150, 214, f), wm = (1 - wi) * (1 - wh); V(idle, k * wi * (.34f + .22f * load), Mathf.Clamp(f / 60f, .7f, 1.9f)); V(mid, k * wm * (.30f + .34f * load), Mathf.Clamp(f / 103f, .6f, 2f)); V(high, k * wh * (.26f + .40f * load), Mathf.Clamp(f / 186f, .6f, 2f)); }
        }
        V(road, ground ? Mathf.Clamp01((sp - 3) / 42f) * .34f : 0, .72f + sp * .009f);
        bool sand = c.OnSand; float sl = ground ? Mathf.Clamp01((c.slip - 1.6f) / 6f) : 0; V(skid, sand ? 0 : sl * .42f * (1 - .35f * S(.5f, 1, sl)), .86f + Mathf.Clamp(sp, 0, 45) * .006f); V(skid2, sand ? 0 : S(.35f, 1, sl) * .34f, .92f + sp * .003f); V(dirt, sand && ground ? Mathf.Clamp01(sp / 26f) * (.12f + .4f * sl) : 0, .85f + sp * .006f);
        scrapeV = Mathf.MoveTowards(scrapeV, 0, dt * 5); V(scrape, scrapeV * .7f, .85f + sp * .008f); V(rattle, c.dmg && ground ? Mathf.Clamp01((70 - c.health) / 70f) * Mathf.Clamp01(sp / 22f) * .35f : 0, .8f + sp * .012f);
    }
    void OnCollisionStay(Collision col) { if (col.contactCount > 0 && col.relativeVelocity.magnitude > 2.5f && col.gameObject.layer != Game.LRag) scrapeV = Mathf.Max(scrapeV, Mathf.Clamp01(col.relativeVelocity.magnitude / 18f)); }
}

// Other people's cars: the nearest few get an engine you hear coming and going.
public static class TrafficAudio
{
    const int N = 9; static AudioSource[] src; static Car[] who; static float t; static readonly List<(float d, Car c)> near = new List<(float, Car)>(); static Game G => Game.I;
    public static void Tick(float dt)
    {
        if (src == null || !src[0]) { src = new AudioSource[N]; who = new Car[N]; for (int i = 0; i < N; i++) { var go = new GameObject("Traffic sound"); src[i] = Sfx.Loop(go, Sfx.EngLow, 0, 70); src[i].dopplerLevel = .9f; src[i].minDistance = 3; } }
        var cam = G.cam.transform.position; t -= dt;
        if (t <= 0)
        {
            t = .25f; near.Clear(); foreach (var c in Car.all) { if (!c || c.dead || c.playerDriven || c.display || !c.ai || c.Sinking) continue; float d = (c.transform.position - cam).sqrMagnitude; if (d < 62 * 62) near.Add((d, c)); } near.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < N; i++) { bool keep = false; if (who[i]) for (int k = 0; k < Mathf.Min(N, near.Count); k++) if (near[k].c == who[i]) { keep = true; break; } if (!keep) who[i] = null; }
            for (int k = 0; k < Mathf.Min(N, near.Count); k++) { var c = near[k].c; bool has = false; int free = -1; for (int i = 0; i < N; i++) { if (who[i] == c) has = true; if (!who[i] && free < 0) free = i; } if (has || free < 0) continue; who[free] = c; var s = src[free]; var clip = c.type == CarType.Tank ? Sfx.TankLoop : c.type == CarType.Truck || c.Emergency ? Sfx.TruckLoop : (c.GetHashCode() & 1) == 0 ? Sfx.EngLow : Sfx.EngMid; s.volume = 0; s.transform.position = c.transform.position; if (s.clip != clip && clip) { s.clip = clip; s.time = Random.value * clip.length * .8f; s.Play(); } s.maxDistance = c.type == CarType.Truck || c.type == CarType.Tank || c.Emergency ? 130 : 70; }
        }
        for (int i = 0; i < N; i++) { var s = src[i]; var c = who[i]; float v = 0, p = 1; if (c) { float sp = c.rb.linearVelocity.magnitude; s.transform.position = c.transform.position; bool big = c.type == CarType.Truck || c.type == CarType.Tank; v = (big ? .5f : .16f) + Mathf.Clamp01(sp / 16f) * (big ? .4f : .5f) + Mathf.Max(0, c.throttle) * .12f; p = (big ? .85f : .72f) + sp * (big ? .02f : .021f) + c.rpm01 * .15f; } s.volume = Mathf.MoveTowards(s.volume, v, dt * 1.6f); s.pitch = Mathf.Lerp(s.pitch, p, 1 - Mathf.Exp(-dt * 6)); }
    }
}

// A footstep every time a foot really comes down: the player and the people closest to the camera.
public static class Footsteps
{
    class Foot { public Transform t; public bool up; public float low = 9; }
    class Walker { public HumanBody b; public Foot l, r; public float last; }
    public static int Count; static readonly List<Walker> list = new List<Walker>(); static float t; static Game G => Game.I;
    static Walker Make(HumanBody b) { var l = b.Bone("foot.L"); var r = b.Bone("foot.R"); return l && r ? new Walker { b = b, l = new Foot { t = l }, r = new Foot { t = r } } : null; }
    public static void Tick(float dt)
    {
        t -= dt; var cam = G.cam.transform.position;
        if (t <= 0)
        {
            t = .4f; list.RemoveAll(w => !w.b || (w.b != G.player.body && (w.b.transform.position - cam).sqrMagnitude > 17 * 17)); if (!list.Exists(w => w.b == G.player.body)) { var w = Make(G.player.body); if (w != null) list.Add(w); }
            if (list.Count < 9) foreach (var p in Ped.all) { if (list.Count >= 9) break; if (!p || p.Dead || (p.transform.position - cam).sqrMagnitude > 15 * 15 || list.Exists(w => w.b == p.body)) continue; var w2 = Make(p.body); if (w2 != null) list.Add(w2); }
        }
        foreach (var w in list)
        {
            if (!w.b || !w.b.anim || !w.b.anim.enabled) continue; bool me = w.b == G.player.body; if (me && (G.player.InCar || G.player.IsDown || G.player.Swimming || !G.player.Grounded)) continue; w.last -= dt; Step(w, w.l, me, dt); Step(w, w.r, me, dt);
        }
    }
    static void Step(Walker w, Foot f, bool me, float dt)
    {
        float y = f.t.position.y - w.b.transform.position.y; f.low = Mathf.Min(f.low + dt * .02f, y); if (!f.up) { if (y > f.low + .055f) f.up = true; return; } if (y > f.low + .022f || w.last > 0) return; f.up = false; w.last = .16f; var p = f.t.position; float sp = me ? G.player.Speed : w.b.GaitSpeed; if (sp < .3f) return; if (me) { Count++; Gore.Stepped(p, w.b.transform.forward); } Feet.Step(w.b, f.t == w.l.t, p, w.b.transform.forward, me, sp); bool crouch = w.b.crouch; bool soft = Mathf.Abs(p.x) > World.BX || Mathf.Abs(p.z) > World.BZ; float v = (crouch ? .07f : Mathf.Lerp(.16f, .42f, (sp - 1) / 5f)) * (me ? .8f : 1) * (w.b.alien ? 1.5f : 1); Sfx.At(soft ? Sfx.StepDirt : Sfx.Step, p, v, Random.Range(.9f, 1.1f) * (w.b.alien ? .72f : w.b.female ? 1.1f : 1), w.b.alien ? 34 : 20);
    }
}

// Where you are: traffic hum, the busy Strip, the desert wind, casinos and cafes behind their doors, the fountains.
public static class Places
{
    static AudioSource near, busy, far, wind, gust, murmur, menuS; static AudioSource[] doors; static int[] doorOf; static AudioSource fountain; static float t, screamT, crowdT; static Game G => Game.I;
    static AudioSource Bed(AudioClip c) { if (!c) return null; var s = G.gameObject.AddComponent<AudioSource>(); s.clip = c; s.loop = true; s.volume = 0; s.spatialBlend = 0; s.time = Random.value * c.length * .8f; s.Play(); return s; }
    static void V(AudioSource s, float v, float dt, float p = 1) { if (!s) return; s.volume = Mathf.MoveTowards(s.volume, v, dt * .5f); s.pitch = p; }
    static float S(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    public static void Tick(float dt)
    {
        if (!near) { near = Bed(Sfx.City); busy = Bed(Sfx.CityBusy); far = Bed(Sfx.CityFar); wind = Bed(Sfx.Wind); gust = Bed(Sfx.WindGust); murmur = Bed(Sfx.Murmur); menuS = Bed(Sfx.CasinoLoop); doors = new AudioSource[3]; doorOf = new[] { -1, -1, -1 }; for (int i = 0; i < 3; i++) { var go = new GameObject("Door sound"); doors[i] = Sfx.Loop(go, Sfx.CasinoLoop, 0, 26); doors[i].dopplerLevel = 0; doors[i].minDistance = 3; } var fg = new GameObject("Fountain sound"); fountain = Sfx.Loop(fg, Sfx.Fountain, 0, 150); fountain.dopplerLevel = 0; fountain.minDistance = 14; }
        var cam = G.cam.transform.position; var p = G.started ? G.PlayerPos : cam; float outside = Mathf.Max(Mathf.Abs(p.x) - World.BX, Mathf.Abs(p.z) - World.BZ), town = 1 - S(-150, 420, outside), high = S(25, 160, cam.y), calm = G.started ? 1 : .6f; World.Location(p, out var dist); bool strip = dist == "The Strip" || dist == "Downtown"; float inCar = G.player && G.player.InCar ? .62f : 1, sp = G.player && G.player.InCar ? G.player.car.rb.linearVelocity.magnitude : 0, hush = 1 - Aliens.presence * .55f;
        V(near, calm * town * (1 - high * .7f) * (strip ? .20f : .27f) * inCar * hush, dt); V(busy, calm * town * (1 - high) * (strip ? .20f : .05f) * inCar * hush, dt); V(far, calm * Mathf.Lerp(.16f, .30f, high) * (town * .8f + .2f) * hush, dt); V(wind, (1 - town) * .30f + high * .34f + Mathf.Clamp01((sp - 14) / 55f) * .5f, dt * 2, .85f + Mathf.Clamp01(sp / 70f) * .4f); V(gust, (1 - town) * .16f + high * .14f, dt);
        t -= dt;
        if (t <= 0 && G.started)
        {
            t = .5f; int n = 0; for (int i = 0; i < 3; i++) doorOf[i] = -1; var best = new List<(float d, int i)>(); for (int i = 0; i < World.stores.Count; i++) { float d = (World.stores[i].pos - p).sqrMagnitude; if (d < 34 * 34) best.Add((d, i)); } best.Sort((a, b) => a.d.CompareTo(b.d)); foreach (var b in best) { if (n >= 3) break; doorOf[n] = b.i; n++; }
            for (int i = 0; i < 3; i++) { if (doorOf[i] < 0) continue; var st = World.stores[doorOf[i]]; var clip = st.kind == StoreKind.Casino ? (doorOf[i] % 2 == 0 ? Sfx.CasinoLoop : Sfx.Roulette) : st.kind == StoreKind.Mart || st.kind == StoreKind.Clothes ? Sfx.Lobby : st.kind == StoreKind.Guns || st.kind == StoreKind.Paint ? null : Sfx.Cafe; doors[i].transform.position = st.pos + Vector3.up * 2; if (doors[i].clip != clip && clip) { doors[i].clip = clip; doors[i].time = Random.value * clip.length * .8f; doors[i].Play(); } if (!clip) doorOf[i] = -1; }
            // the fountains that are running
            Vector3 fc = Vector3.zero; float bd = 1e9f; foreach (var j in World.jets) if (j && j.gameObject.activeSelf) { float d = (j.position - cam).sqrMagnitude; if (d < bd) { bd = d; fc = j.position; } } if (bd < 160 * 160) fountain.transform.position = fc; fon = bd < 160 * 160;
        }
        for (int i = 0; i < 3; i++) if (doors[i]) doors[i].volume = Mathf.MoveTowards(doors[i].volume, doorOf[i] >= 0 && !G.menu ? .7f : 0, dt); fountain.volume = Mathf.MoveTowards(fountain.volume, fon ? .9f : 0, dt * .7f);
        // inside a shop's menu the room is all around you
        var room = G.menu && Shops.open != null ? Shops.open.kind == StoreKind.Casino ? Sfx.CasinoLoop : Shops.open.kind == StoreKind.Mart || Shops.open.kind == StoreKind.Clothes ? Sfx.Lobby : Sfx.Cafe : null; if (room && menuS.clip != room) { menuS.clip = room; menuS.Play(); } V(menuS, room ? .42f : 0, dt * 2);
        int crowd = 0; foreach (var q in Ped.all) if (q && !q.Dead && q.st != Ped.State.Panic && (q.transform.position - cam).sqrMagnitude < 20 * 20) crowd++; V(murmur, Mathf.Clamp01((crowd - 3) / 10f) * .16f * inCar * hush, dt);
        screamT -= dt; crowdT -= dt;
    }
    static bool fon;
    public static void Scream(Ped p, bool hurt)
    {
        if (screamT > 0 || !p || p.Alien) return; screamT = hurt ? .35f : Random.Range(.25f, .8f); Sfx.At(p.body.female ? Sfx.ScreamW : hurt ? Sfx.ScreamM : Random.value < .5f ? Sfx.ScreamM : Sfx.Grunt, p.transform.position + Vector3.up * 1.6f, hurt ? .9f : .7f, Random.Range(.92f, 1.1f), 75);
    }
    public static void Crowd(Vector3 at, int n, bool shots) { if (crowdT > 0 || n < 7) return; crowdT = 16; Sfx.At(shots ? Sfx.CrowdPanic : Sfx.CrowdHorror, at + Vector3.up * 1.5f, .75f, Random.Range(.95f, 1.05f), 110); }
}
