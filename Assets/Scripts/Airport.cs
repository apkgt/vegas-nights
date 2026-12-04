using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The island's airport is alive: airliners come in on the long east-west runways on a three-degree glide path, flare, touch down,
// roll out and turn off; others line up on the diagonal runways and take off. The tower talks to every one of them. Before a
// landing (and before a take-off roll) the tower checks the runway: a car, a person or another aircraft on it, and the landing
// plane is told to go around: it climbs away, flies a circuit and tries again once the runway is clear; a departure holds short.
// Made-up airlines. Only while the player is within reach of the airport.
public static class Airport
{
    static Game G => Game.I;
    public class Rwy { public string name; public Vector3 a, b, dir, side; public float len, w, y; public bool landing; public Airliner busyBy; public float blockedT; public string why = ""; public bool Blocked; }
    public static readonly List<Rwy> runways = new List<Rwy>(); public static readonly List<Airliner> planes = new List<Airliner>(); public static Vector3 center, tower;
    public static int Arrivals, Landings, GoArounds, Departures, Takeoffs, Holds, Radio; public static bool Live; static float spawnT = 6, checkT; static int next;
    public static readonly (string name, string call, Color body, Color tail, Color stripe)[] LINES =
    {
        ("Desert Air", "Desert Air", new Color(.95f, .94f, .9f), new Color(.92f, .45f, .08f), new Color(.75f, .2f, .05f)),
        ("Silverline", "Silverline", new Color(.78f, .8f, .83f), new Color(.08f, .18f, .45f), new Color(.1f, .3f, .7f)),
        ("Neon Pacific", "Neon", new Color(.97f, .97f, .97f), new Color(.85f, .1f, .55f), new Color(.05f, .65f, .7f)),
        ("Mesa Jet", "Mesa", new Color(.96f, .95f, .92f), new Color(.7f, .07f, .06f), new Color(.15f, .15f, .17f)),
        ("Coyote Air", "Coyote", new Color(.93f, .9f, .82f), new Color(.42f, .25f, .1f), new Color(.85f, .65f, .2f)),
    };
    public static void Init()
    {
        foreach (var p in planes) if (p) Object.Destroy(p.gameObject); planes.Clear(); runways.Clear(); Arrivals = Landings = GoArounds = Departures = Takeoffs = Holds = Radio = 0; spawnT = 6; Live = false;
        var ix = IslandTiles.index; if (ix != null && ix.runways != null && ix.runways.Length > 0) foreach (var r in ix.runways) Add(r.name, new Vector3(r.a[0], 0, r.a[r.a.Length - 1]), new Vector3(r.b[0], 0, r.b[r.b.Length - 1]), r.w);
        else { Add("08L", new Vector3(-317, 0, -5980), new Vector3(2897, 0, -5980), 46); Add("08R", new Vector3(-393, 0, -5809), new Vector3(2837, 0, -5775), 42); Add("01L", new Vector3(113, 0, -5951), new Vector3(1265, 0, -3535), 46); Add("01R", new Vector3(-196, 0, -5960), new Vector3(993, 0, -3410), 40); }
        tower = ix != null && ix.tower != null && ix.tower.Length >= 2 ? new Vector3(ix.tower[0], 0, ix.tower[ix.tower.Length - 1]) : new Vector3(2329, 0, -5035);
        center = Vector3.zero; foreach (var r in runways) center += (r.a + r.b) * .5f; if (runways.Count > 0) center /= runways.Count;
    }
    static void Add(string name, Vector3 a, Vector3 b, float w)
    {
        var d = b - a; d.y = 0; var r = new Rwy { name = name.Split('-')[0], a = a, b = b, len = d.magnitude, w = w, dir = d.normalized }; r.side = Vector3.Cross(Vector3.up, r.dir); r.landing = Mathf.Abs(r.dir.x) > Mathf.Abs(r.dir.z); runways.Add(r);
    }
    public static float GroundY(Rwy r)
    {
        if (r.y != 0) return r.y; float s = 0; int n = 0; for (int i = 1; i < 6; i++) { var p = Vector3.Lerp(r.a, r.b, i / 6f); if (Physics.Raycast(new Vector3(p.x, 400, p.z), Vector3.down, out var h, 800, Game.GroundMask, QueryTriggerInteraction.Ignore)) { s += h.point.y; n++; } else if (IslandTiles.Ground(p, out float y, 400)) { s += y; n++; } }
        if (n == 0) return 1.5f; r.y = s / n + .05f; if (Mathf.Abs(r.y) < .01f) r.y = .011f; return r.y;
    }
    public static Rwy Find(string n) => runways.Find(r => r.name == n);

    // ------------------------------------------------------------------ the tower
    // anything on the runway: cars, people, the player, a lorry, another aircraft on the ground
    public static bool Occupied(Rwy r, Airliner except, out string why)
    {
        why = ""; float y = GroundY(r); var mid = (r.a + r.b) * .5f; mid.y = y; float hl = r.len * .5f + 40, hw = r.w * .5f + 12;
        bool In(Vector3 p) { var d = p - mid; return Mathf.Abs(Vector3.Dot(d, r.dir)) < hl && Mathf.Abs(Vector3.Dot(d, r.side)) < hw && Mathf.Abs(d.y) < 12; }
        foreach (var c in Car.all) if (c && In(c.transform.position)) { why = G.player && G.player.car == c ? "your car" : "a vehicle"; return true; }
        if (G.player && !G.player.InCar && In(G.player.transform.position)) { why = "a person"; return true; }
        foreach (var p in Ped.all) if (p && !p.Dead && In(p.transform.position)) { why = "a person"; return true; }
        foreach (var s in Semis.all) if (s && In(s.transform.position)) { why = "a truck"; return true; }
        foreach (var o in planes) if (o && o != except && o.OnGround && !(o.rwy == r && !o.landing) && In(o.transform.position)) { why = "traffic"; return true; }
        return false;
    }
    public static bool Near => G && G.player && (Flat(G.PlayerPos) - Flat(center)).sqrMagnitude < 4200 * 4200;
    public static void Say(string who, string line) { if (!G || !G.hud || !Near) return; Radio++; G.hud.Say(who, line, 3.2f); Debug.Log($"[ATC] {who}: {line}"); }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    public static void Tick(float dt)
    {
        for (int i = planes.Count - 1; i >= 0; i--) if (!planes[i]) planes.RemoveAt(i);
        if (!G || !G.started || !World.Island || runways.Count == 0) { Live = false; return; }
        Live = (Flat(G.PlayerPos) - Flat(center)).sqrMagnitude < 7000 * 7000;
        if ((checkT -= dt) <= 0) { checkT = .5f; foreach (var r in runways) { bool was = r.Blocked; r.Blocked = Occupied(r, null, out r.why); if (r.Blocked && !was) { r.blockedT = 0; if (Near && Lands().Exists(p => p.rwy == r)) Say("TOWER", $"All stations, runway {r.name} is blocked by {r.why}."); } else if (!r.Blocked && was) Say("TOWER", $"Runway {r.name} is clear again."); if (r.Blocked) r.blockedT += .5f; } }
        if (!Live) { foreach (var p in planes.ToArray()) if (p && !p.Seen) Object.Destroy(p.gameObject); return; }
        if ((spawnT -= dt) <= 0 && planes.Count < 4)
        {
            spawnT = Random.Range(35f, 70f); bool arrive = next++ % 3 != 2;
            if (arrive) { var r = Random.value < .5f ? Find("08L") : Find("08R"); if (r != null && !planes.Exists(p => p.rwy == r && p.state <= Airliner.S.Final && p.Dist > 4000)) Spawn(r, true, 7500); }
            else { var r = Random.value < .5f ? Find("01L") : Find("01R"); if (r != null && !planes.Exists(p => p.rwy == r && p.OnGround)) Spawn(r, false, 0); }
        }
    }
    static List<Airliner> Lands() => planes.FindAll(p => p && p.landing && p.state <= Airliner.S.Flare);
    public static Airliner Spawn(Rwy r, bool landing, float dist)
    {
        if (r == null) return null; int k = Random.Range(0, LINES.Length); var go = PlaneModel.Build(k); var p = go.AddComponent<Airliner>(); p.Begin(r, landing, dist, LINES[k].call + " " + Random.Range(11, 990), k); planes.Add(p); if (landing) Arrivals++; else Departures++; return p;
    }
}

public class Airliner : MonoBehaviour
{
    public enum S { Approach, Final, Flare, Rollout, TaxiOff, Parked, Lineup, Roll, Climb, GoAround, Circuit, Gone }
    public S state; public Airport.Rwy rwy; public bool landing; public string call; public float speed, D; public int livery;
    public bool OnGround => state == S.Flare && alt < 3 || state == S.Rollout || state == S.TaxiOff || state == S.Parked || state == S.Lineup || state == S.Roll;
    public float Dist => D; public bool Seen { get { var c = Game.I.cam; if (!c) return false; var v = c.WorldToViewportPoint(transform.position); return v.z > 0 && v.z < 6000 && v.x > -.2f && v.x < 1.2f && v.y > -.2f && v.y < 1.2f; } }
    float alt, heading, bank, pitch, holdT, waitT, gear = 1, vy; int wp; readonly List<Vector3> path = new List<Vector3>(); bool cleared, asked; Vector3 joinOff; AudioSource jet; Transform gearT; Light[] strobes; float strobeT;
    const float GS = .0524f;      // three degrees
    public const float GH = 3.35f;   // the origin of the model above the runway when its wheels are on it
    static Game G => Game.I;
    Vector3 Thr => rwy.a + rwy.dir * 160; Vector3 Touch => rwy.a + rwy.dir * 420;

    public void Begin(Airport.Rwy r, bool land, float dist, string c, int k)
    {
        rwy = r; landing = land; call = c; livery = k; gearT = transform.Find("gear"); jet = Sfx.Loop(gameObject, Jet(), .9f, 2600); if (jet) { jet.minDistance = 60; jet.dopplerLevel = .5f; jet.rolloffMode = AudioRolloffMode.Logarithmic; }
        strobes = GetComponentsInChildren<Light>(); float y = Ground;
        if (land) { state = S.Final; D = dist; speed = 78; Place(PathAt(D), rwy.dir, 0); Airport.Say("TOWER", $"{call}, runway {rwy.name}, continue approach."); }
        else { state = S.Lineup; D = 0; speed = 0; Place(rwy.a + rwy.dir * 60 + Vector3.up * (y + GH), rwy.dir, 0); holdT = 6; }
    }
    float Ground => Airport.GroundY(rwy);
    Vector3 PathAt(float d) { var p = Thr - rwy.dir * d; p.y = Ground + 15 + d * GS; return p; }
    void Place(Vector3 p, Vector3 fwd, float roll)
    {
        alt = p.y - Ground; heading = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg; transform.SetPositionAndRotation(p, Quaternion.Euler(-pitch, heading, -roll));
    }
    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; var r = rwy; float gy = Ground; var pos = transform.position;
        switch (state)
        {
            case S.Final:
                {
                    // ask the tower at 3 km; a blocked runway any time before touchdown sends the plane round again
                    if (!asked && D < 3200) { asked = true; if (r.Blocked) { GoAround(); return; } cleared = true; Airport.Say("TOWER", $"{call}, wind calm, runway {r.name}, cleared to land."); }
                    if (asked && r.Blocked && D > -250) { GoAround(); return; }
                    speed = Mathf.MoveTowards(speed, D > 2500 ? 76 : 70, 2 * dt); D -= speed * dt; gear = Mathf.MoveTowards(gear, 1, dt * .3f); pitch = Mathf.MoveTowards(pitch, 2.5f, dt * 2);
                    joinOff = Vector3.MoveTowards(joinOff, Vector3.zero, 22 * dt); var p = PathAt(Mathf.Max(D, -260)) + joinOff; if (D < 0) { state = S.Flare; vy = -speed * GS; joinOff = Vector3.zero; }
                    Place(p, r.dir, Mathf.Sin(Time.time * .4f + call.Length) * 1.2f); break;
                }
            case S.Flare:
                {
                    // the nose comes up, the sink rate goes nearly to nothing, the mains touch with a puff of smoke
                    speed = Mathf.MoveTowards(speed, 66, 2 * dt); float h = pos.y - (gy + GH); vy = Mathf.MoveTowards(vy, -Mathf.Clamp(h * .45f, .6f, 4f), 3.2f * dt); pitch = Mathf.MoveTowards(pitch, 5.5f, 3 * dt); var p = pos + r.dir * speed * dt; p.y += vy * dt;
                    if (p.y <= gy + GH) { p.y = gy + GH; state = S.Rollout; Airport.Landings++; for (int i = -1; i <= 1; i += 2) for (int k = 0; k < 6; k++) Fx.TyreSmoke(p + r.side * i * 3.8f - r.dir * 1.2f + Vector3.down * (GH - .3f), -r.dir * speed * .2f, 1); Sfx.At(Sfx.Skid2 ? Sfx.Skid2 : Sfx.Skid, p, .9f, .5f, 400); Airport.Say(call, "Down and rolling."); }
                    Place(p, r.dir, 0); break;
                }
            case S.Rollout:
                {
                    speed = Mathf.MoveTowards(speed, 11, (speed > 30 ? 2.6f : 1.6f) * dt); pitch = Mathf.MoveTowards(pitch, 0, 2.5f * dt); var p = pos + r.dir * speed * dt; p.y = gy + GH + pitch * .05f; Place(p, r.dir, 0);
                    if (speed < 12) { state = S.TaxiOff; holdT = 0; Airport.Say("TOWER", $"{call}, vacate at the next taxiway, contact ground. Welcome to the island."); }
                    break;
                }
            case S.TaxiOff:
                {
                    // a slow right turn off the runway onto the taxiway, then park and disappear when nobody is looking
                    holdT += dt; float turn = Mathf.Clamp01(holdT / 9f); var off = r.side; var other = Airport.runways.Find(x => x != r && x.landing); if (other != null && Vector3.Dot((other.a + other.b) * .5f - (r.a + r.b) * .5f, r.side) > 0) off = -r.side; var fwd = Vector3.Slerp(r.dir, off, turn).normalized; speed = Mathf.MoveTowards(speed, holdT > 14 ? 0 : 9, 2 * dt); var p = pos + fwd * speed * dt; p.y = gy + GH; Place(p, fwd, 0);
                    if (holdT > 22 && (!Seen || holdT > 120)) { state = S.Gone; Destroy(gameObject); }
                    break;
                }
            case S.Lineup:
                {
                    // a departure: wait for the runway to be clear, then the take-off roll
                    holdT -= dt; Place(r.a + r.dir * 60 + Vector3.up * (gy + GH), r.dir, 0);
                    if (holdT <= 0)
                    {
                        if (Airport.Occupied(r, this, out string why)) { if (waitT <= 0) { Airport.Holds++; Airport.Say("TOWER", $"{call}, hold position, runway {r.name} is not clear. {Upper(why)} on the runway."); } waitT += dt; holdT = 4; if (waitT > 200) Destroy(gameObject); }
                        else { state = S.Roll; Airport.Say("TOWER", $"{call}, runway {r.name}, cleared for take-off."); Airport.Say(call, $"Cleared for take-off {r.name}, {call}."); }
                    }
                    break;
                }
            case S.Roll:
                {
                    speed += 2.4f * dt; var p = pos + r.dir * speed * dt; p.y = gy + GH; if (speed > 72) { pitch = Mathf.MoveTowards(pitch, 9, 3 * dt); if (pitch > 6) { state = S.Climb; vy = 0; Airport.Takeoffs++; path.Clear(); path.Add(r.b + r.dir * 9000 + Vector3.up * (gy + 1400)); wp = 0; } }
                    Place(p, r.dir, 0); JetBlast(); break;
                }
            case S.Climb: case S.GoAround: case S.Circuit:
                {
                    Fly(dt); gear = Mathf.MoveTowards(gear, 0, dt * .15f);
                    if (state == S.Climb && (Flat(transform.position) - Flat(Airport.center)).magnitude > 9000) { Destroy(gameObject); return; }
                    break;
                }
        }
        if (gearT) gearT.localScale = Vector3.one * Mathf.Max(.001f, gear);
        if (jet) { jet.pitch = .7f + speed / 160f + (state == S.Roll || state == S.Climb || state == S.GoAround ? .25f : 0); jet.volume = state == S.Roll || state == S.GoAround ? 1 : .75f; }
        strobeT += dt; if (strobes != null) foreach (var l in strobes) if (l && l.name == "strobe") l.enabled = Mathf.Repeat(strobeT, 1.2f) < .08f;
    }
    static string Upper(string s) => string.IsNullOrEmpty(s) ? "Something" : char.ToUpper(s[0]) + s.Substring(1);
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public void GoAround()
    {
        var r = rwy; Airport.GoArounds++; state = S.GoAround; asked = false; cleared = false; float gy = Ground;
        Airport.Say("TOWER", $"{call}, go around, I say again, go around. {Upper(r.why)} on runway {r.name}.");
        Airport.Say(call, $"Going around, {call}.");
        // straight ahead and up, a wide circuit on the sea side, back onto a long final
        var s = r.side; path.Clear();
        path.Add(r.b + r.dir * 2500 + Vector3.up * (gy + 450)); path.Add(r.b + r.dir * 3500 + s * 3500 + Vector3.up * (gy + 600));
        path.Add(Thr - r.dir * 6500 + s * 3500 + Vector3.up * (gy + 600)); path.Add(Thr - r.dir * 8200 + s * 1200 + Vector3.up * (gy + 15 + 7400 * GS)); path.Add(Thr - r.dir * 7200 + Vector3.up * (gy + 15 + 7200 * GS)); wp = 0; speed = Mathf.Max(speed, 72);
    }
    // free flight to the next waypoint: standard-rate turns with bank, climbs and descents of at most 12 m/s
    void Fly(float dt)
    {
        if (wp >= path.Count) { if (state == S.Climb) return; state = S.Final; D = Vector3.Dot(Thr - transform.position, rwy.dir); D = Mathf.Max(D, 3400); asked = false; joinOff = transform.position - PathAt(D); Airport.Say(call, $"{call}, established on final {rwy.name}, again."); return; }
        var tgt = path[wp]; var pos = transform.position; var to = tgt - pos; var flat = Flat(to); float want = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, dh = Mathf.DeltaAngle(heading, want), rate = Mathf.Clamp(dh * .5f, -3.2f, 3.2f);
        heading += rate * dt; bank = Mathf.MoveTowards(bank, rate * 8, 10 * dt); speed = Mathf.MoveTowards(speed, state == S.Climb ? 110 : 82, 2 * dt);
        float climb = Mathf.Clamp(to.y * .08f, -9, 12); vy = Mathf.MoveTowards(vy, climb, 3 * dt); pitch = Mathf.MoveTowards(pitch, Mathf.Atan2(vy, speed) * Mathf.Rad2Deg + 2, 4 * dt);
        var fwd = Quaternion.Euler(0, heading, 0) * Vector3.forward; var p = pos + fwd * speed * dt + Vector3.up * vy * dt; alt = p.y - Ground; transform.SetPositionAndRotation(p, Quaternion.Euler(-pitch, heading, -bank));
        if (flat.magnitude < (wp == path.Count - 1 ? 500 : 900)) wp++;
    }
    // standing behind a jet at full power on the ground hurts
    void JetBlast()
    {
        var pl = G.player; if (!pl || pl.InCar || pl.IsDown) return; var rel = pl.transform.position - transform.position; float behind = -Vector3.Dot(rel, rwy.dir), lat = Mathf.Abs(Vector3.Dot(rel, rwy.side));
        if (behind > 15 && behind < 140 && lat < 18) { float k = Mathf.Clamp01(1 - behind / 140) * Mathf.Clamp01(speed / 30 + .4f); pl.Gust(Vector3.ProjectOnPlane(rel, Vector3.up).normalized * k * 14 * Time.deltaTime); G.rig.shake = Mathf.Max(G.rig.shake, .05f * k); }
    }
    // the sound of a jet: a roar of filtered noise with the fan's whine in it, loopable
    static AudioClip jetClip;
    public static AudioClip Jet()
    {
        if (jetClip) return jetClip; const int SR = 22050; int n = SR * 2; var d = new float[n]; var rnd = new System.Random(3); float lp = 0, lp2 = 0;
        for (int i = 0; i < n; i++) { float w = (float)rnd.NextDouble() * 2 - 1; lp += (w - lp) * .08f; lp2 += (lp - lp2) * .2f; float t = i / (float)SR; d[i] = lp2 * 2.4f + Mathf.Sin(t * 2 * Mathf.PI * 2200) * .05f + Mathf.Sin(t * 2 * Mathf.PI * 3310) * .03f + w * .04f; }
        int f = 1200; for (int i = 0; i < f; i++) { float k = i / (float)f; d[i] = d[i] * k + d[n - f + i] * (1 - k); } var c = AudioClip.Create("jet", n - f, 1, SR, false); var o = new float[n - f]; System.Array.Copy(d, o, n - f); c.SetData(o, 0); return jetClip = c;
    }
}

// An airliner of about 38 m with two engines under the wings, built from boxes and surfaces of revolution. Gear under "gear".
public static class PlaneModel
{
    static Material grey, dark, window, metal, rubber, navR, navG, white; static Font font;
    public static GameObject Build(int k)
    {
        var L = Airport.LINES[k]; if (!grey) { grey = Mats.Lit(new Color(.72f, .74f, .76f), .55f, .4f); dark = Mats.Lit(new Color(.08f, .08f, .09f), .4f); window = Mats.Lit(new Color(.02f, .025f, .03f), .9f, .2f); metal = Mats.Lit(new Color(.6f, .61f, .63f), .85f, 1); rubber = Mats.Lit(new Color(.03f, .03f, .03f), .15f); navR = Mats.Emissive(new Color(1, .1f, .05f), new Color(6, .2f, .1f)); navG = Mats.Emissive(new Color(.1f, 1, .2f), new Color(.2f, 6, .4f)); white = Mats.Emissive(Color.white, new Color(8, 8, 8)); }
        var body = Mats.Lit(L.body, .6f, .1f); var tail = Mats.Lit(L.tail, .55f, .1f); var stripe = Mats.Lit(L.stripe, .55f, .1f);
        var go = new GameObject("Airliner " + L.name);
        // fuselage: z from -19 (tail) to +19 (nose), radius 1.95, the tail cone sweeps up
        var F = new MB(); const int S = 18; var rings = new List<(float z, float r, float y)> { (19f, .05f, -.35f), (18.6f, .55f, -.3f), (17.8f, 1.05f, -.22f), (16.6f, 1.55f, -.12f), (15f, 1.88f, -.03f), (13f, 1.95f, 0), (-8f, 1.95f, 0), (-12f, 1.75f, .25f), (-15.5f, 1.2f, .6f), (-18.2f, .55f, .95f), (-19.2f, .2f, 1.1f) };
        for (int j = 0; j + 1 < rings.Count; j++) for (int i = 0; i < S; i++)
            {
                float a0 = i * Mathf.PI * 2 / S, a1 = (i + 1) * Mathf.PI * 2 / S; var A = rings[j]; var B = rings[j + 1];
                Vector3 P((float z, float r, float y) q, float a) => new Vector3(Mathf.Cos(a) * q.r, q.y + Mathf.Sin(a) * q.r * 1.04f, q.z);
                F.Quad(P(A, a0), P(A, a1), P(B, a1), P(B, a0));
            }
        F.Build("fuselage", body, go.transform, true, true);
        // windows: a dark band along each side, the cockpit glass
        var W = new MB(); for (int s = -1; s <= 1; s += 2) W.BoxR(new Vector3(s * 1.93f, .55f, 0), new Vector3(.05f, .28f, 25), Quaternion.identity); W.BoxR(new Vector3(0, .62f, 16.1f), new Vector3(2.3f, .42f, .9f), Quaternion.Euler(-28, 0, 0)); W.Build("windows", window, go.transform, false);
        var St = new MB(); for (int s = -1; s <= 1; s += 2) St.BoxR(new Vector3(s * 1.94f, -.35f, -1), new Vector3(.05f, .18f, 33), Quaternion.identity); St.Build("stripe", stripe, go.transform, false);
        // wings: swept back 25 degrees, five degrees of dihedral, winglets
        var Wg = new MB();
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 rootLE = new Vector3(s * 1.6f, -1.1f, 4.5f), rootTE = new Vector3(s * 1.6f, -1.1f, -2.2f), tipLE = new Vector3(s * 17.3f, -1.1f + 1.4f, 4.5f - 7.6f), tipTE = new Vector3(s * 17.3f, -1.1f + 1.4f, 4.5f - 9.3f);
            float tr = .42f, tt = .14f; var up = Vector3.up;
            Wing(Wg, rootLE, rootTE, tipLE, tipTE, tr, tt, s);
            Wg.BoxR(tipTE + (tipLE - tipTE) * .5f + up * 1.0f, new Vector3(.12f, 2.0f, 1.4f), Quaternion.Euler(0, 0, s * -8));
            // horizontal tail
            Wing(Wg, new Vector3(s * .8f, .9f, -13.2f), new Vector3(s * .8f, .9f, -17.4f), new Vector3(s * 6.2f, 1.25f, -16.6f), new Vector3(s * 6.2f, 1.25f, -18.4f), .22f, .08f, s);
        }
        Wg.Build("wings", grey, go.transform, true, true);
        // the fin, in the airline's colour
        var Fin = new MB(); Fin.Quad(new Vector3(0, 1.6f, -12.4f), new Vector3(0, 8.2f, -17.0f), new Vector3(0, 8.2f, -19.0f), new Vector3(0, 1.2f, -18.6f)); Fin.Quad(new Vector3(0, 1.2f, -18.6f), new Vector3(0, 8.2f, -19.0f), new Vector3(0, 8.2f, -17.0f), new Vector3(0, 1.6f, -12.4f));
        var finGo = Fin.Build("fin", tail, go.transform, true, true); finGo.transform.localScale = new Vector3(1, 1, 1);
        var FinB = new MB(); for (int s = -1; s <= 1; s += 2) FinB.BoxR(new Vector3(s * .16f, 4.6f, -16), new Vector3(.08f, 6.6f, 4.2f), Quaternion.Euler(-24, 0, 0)); FinB.Build("fin sides", tail, go.transform, false);
        // engines under the wings
        var En = new MB(); var Ec = new MB();
        for (int s = -1; s <= 1; s += 2) { var c = new Vector3(s * 5.8f, -2.2f, 3.2f); En.Cyl(Vector3.zero, .95f, .78f, 3.9f, 16, false); Ec.Cyl(Vector3.zero, .7f, .7f, .2f, 16, true); var eng = En.Build("engine", tail, go.transform, true, true); eng.transform.localPosition = c + Vector3.forward * -1.0f; eng.transform.localRotation = Quaternion.Euler(90, 0, 0); var fan = Ec.Build("fan", metal, eng.transform, false, true); fan.transform.localPosition = new Vector3(0, 3.55f, 0); En = new MB(); Ec = new MB(); var py = new MB(); py.BoxR(c + new Vector3(0, 1.2f, .4f), new Vector3(.3f, .7f, 3.4f), Quaternion.identity); py.Build("pylon", grey, go.transform, false); }
        // landing gear (scaled to nothing when it is up)
        var gear = new GameObject("gear").transform; gear.SetParent(go.transform, false); gear.localPosition = new Vector3(0, -1.9f, 0);
        var Gs = new MB(); var Gw = new MB(); Gs.BoxR(new Vector3(0, -.2f, 14.5f), new Vector3(.18f, 1.7f, .18f), Quaternion.identity); for (int s = -1; s <= 1; s += 2) Gs.BoxR(new Vector3(s * 3.8f, -.05f, -1.2f), new Vector3(.25f, 1.8f, .25f), Quaternion.identity);
        void Wheel(Vector3 c, float r) { var w = new MB(); w.Cyl(new Vector3(0, -.14f, 0), r, r, .28f, 12); var g = w.Build("wheel", rubber, gear, false, true); g.transform.localPosition = c; g.transform.localRotation = Quaternion.Euler(0, 0, 90); }
        Wheel(new Vector3(.2f, -1.05f, 14.5f), .38f); Wheel(new Vector3(-.2f, -1.05f, 14.5f), .38f); for (int s = -1; s <= 1; s += 2) { Wheel(new Vector3(s * 3.55f, -.85f, -.75f), .58f); Wheel(new Vector3(s * 4.05f, -.85f, -.75f), .58f); Wheel(new Vector3(s * 3.55f, -.85f, -1.75f), .58f); Wheel(new Vector3(s * 4.05f, -.85f, -1.75f), .58f); }
        Gs.Build("legs", metal, gear, true);
        // lights: red left, green right, white strobes, a landing light
        void Lamp(Vector3 p, Material m, string n, Color c, float range) { var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(g.GetComponent<Collider>()); g.name = n; g.transform.SetParent(go.transform, false); g.transform.localPosition = p; g.transform.localScale = Vector3.one * .35f; g.GetComponent<Renderer>().sharedMaterial = m; if (range > 0) { var l = g.AddComponent<Light>(); l.color = c; l.range = range; l.intensity = 3; l.shadows = LightShadows.None; l.name = n; } }
        Lamp(new Vector3(-17.4f, .4f, -3.2f), navR, "nav", Color.red, 0); Lamp(new Vector3(17.4f, .4f, -3.2f), navG, "nav", Color.green, 0); Lamp(new Vector3(0, 2.05f, 2), white, "strobe", Color.white, 30); Lamp(new Vector3(0, 1.35f, -19.1f), white, "strobe", Color.white, 20);
        // the airline's name on both sides
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font) for (int s = -1; s <= 1; s += 2) { var tg = new GameObject("name"); tg.transform.SetParent(go.transform, false); tg.transform.localPosition = new Vector3(s * 1.99f, 1.15f, 4); tg.transform.localRotation = Quaternion.Euler(0, s > 0 ? -90 : 90, 0); var tm = tg.AddComponent<TextMesh>(); tm.font = font; tm.text = L.name.ToUpper(); tm.fontSize = 80; tm.characterSize = .13f; tm.anchor = TextAnchor.MiddleCenter; tm.color = L.tail; tm.fontStyle = FontStyle.Bold; tg.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>()) mr.shadowCastingMode = mr.name == "name" ? ShadowCastingMode.Off : mr.shadowCastingMode;
        // solid on the ground: cars and people run into it
        var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
        go.layer = Game.LProp; var b1 = go.AddComponent<BoxCollider>(); b1.size = new Vector3(4, 4.2f, 38); b1.center = new Vector3(0, .1f, 0); var b2 = go.AddComponent<BoxCollider>(); b2.size = new Vector3(34, .6f, 6.5f); b2.center = new Vector3(0, -.6f, -.8f);
        return go;
    }
    // a tapered, swept, slightly flattened wing panel: top and bottom skins and the edges
    static void Wing(MB m, Vector3 rLE, Vector3 rTE, Vector3 tLE, Vector3 tTE, float rt, float tt, int s)
    {
        Vector3 u = Vector3.up; Vector3 a = rLE + u * rt * .5f, b = tLE + u * tt * .5f, c = tTE + u * tt * .2f, d = rTE + u * rt * .2f, a2 = rLE - u * rt * .5f, b2 = tLE - u * tt * .5f, c2 = tTE - u * tt * .2f, d2 = rTE - u * rt * .2f;
        if (s > 0) { m.Quad(a, b, c, d); m.Quad(d2, c2, b2, a2); m.Quad(a2, b2, b, a); m.Quad(d, c, c2, d2); m.Quad(b, b2, c2, c); }
        else { m.Quad(d, c, b, a); m.Quad(a2, b2, c2, d2); m.Quad(a, b, b2, a2); m.Quad(d2, c2, c, d); m.Quad(c, c2, b2, b); }
    }
}
