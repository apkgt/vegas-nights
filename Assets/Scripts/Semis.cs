using System.Collections.Generic;
using UnityEngine;

// Lorries on the motorway: an articulated cab and a box trailer that keep to the inside lane at motorway speed, slow down for
// whatever is in front of them, and push the air about (Feel.Wind). They exist only on motorways and only near the player,
// three at most. Made-up hauliers on the trailers.
public class Semis : MonoBehaviour
{
    public static readonly List<Semis> all = new List<Semis>(); public static int Made; static float spawnT; static Game G => Game.I;
    static readonly string[] FIRMS = { "MOJAVE FREIGHT", "DUSTLINE HAULING", "SILVER SAGE LOGISTICS", "RED MESA EXPRESS", "COYOTE CARRIERS", "LONG HORIZON LINES" };
    static readonly Color[] CABS = { new Color(.62f, .05f, .04f), new Color(.05f, .12f, .32f), new Color(.92f, .92f, .9f), new Color(.08f, .08f, .09f), new Color(.85f, .55f, .05f), new Color(.1f, .32f, .18f) };
    public Vector3 Velocity { get; private set; } public float HalfLength = 9.6f, HalfWidth = 1.3f; public float Speed => speed;
    int edge, lane; float s, speed, want = 27, yaw; Transform[] wheels; AudioSource eng; bool hitPlayer;

    public static void Tick(float dt)
    {
        for (int i = all.Count - 1; i >= 0; i--) if (!all[i]) all.RemoveAt(i);
        if (!G || !G.started || G.busy) return; var p = G.PlayerPos;
        foreach (var r in all.ToArray()) if ((r.transform.position - p).sqrMagnitude > 900 * 900) Destroy(r.gameObject);
        if ((spawnT -= dt) > 0 || all.Count >= 3) return; spawnT = Random.Range(5f, 11f);
        for (int k = 0; k < 24; k++)
        {
            int e = World.RandomEdgeNear(p, 260, 650); if (e < 0) continue; var E = World.edges[e]; if (!Motorway(E)) continue;
            float s0 = Random.Range(0, E.len); var at = E.At(s0); bool seen = G.cam && Vector3.Dot(G.cam.transform.forward, at - G.cam.transform.position) > 0 && (at - G.cam.transform.position).sqrMagnitude < 400 * 400; if (seen) continue;
            Spawn(e, s0, E.lanes - 1); return;
        }
    }
    public static bool Motorway(REdge E) => E.cls == 0 && E.lanes >= 2 && E.len > 40;
    public static Semis Spawn(int e, float s0, int lane, float speed0 = 24)
    {
        var go = Build(Random.Range(0, 1 << 20)); var r = go.AddComponent<Semis>(); r.edge = e; r.s = s0; r.lane = lane; r.speed = speed0; r.want = Random.Range(25f, 29f); r.wheels = go.GetComponentsInChildren<Transform>(); r.Place(0, true);
        var src = Sfx.Loop(go, Sfx.Diesel ? Sfx.Diesel : Sfx.TruckLoop, .55f, 140); if (src) { src.minDistance = 8; src.dopplerLevel = .6f; } r.eng = src; all.Add(r); Made++; return r;
    }
    void Update()
    {
        float dt = Time.deltaTime; if (dt <= 0 || edge < 0) return; var E = World.edges[edge];
        // what is in front, in this lane
        var pos = transform.position; var fwd = transform.forward; float look = 14 + speed * 1.6f, limit = want;
        foreach (var c in Car.all) { if (!c || !c.rb) continue; var rel = c.transform.position - pos; if (rel.sqrMagnitude > look * look * 1.5f) continue; float ah = Vector3.Dot(rel, fwd) - HalfLength - c.halfLength, lat = Mathf.Abs(Vector3.Dot(rel, transform.right)); if (ah < -2 || ah > look || lat > 2.3f || Mathf.Abs(rel.y) > 4) continue; float ov = Mathf.Max(0, Vector3.Dot(c.rb.linearVelocity, fwd)); limit = Mathf.Min(limit, Mathf.Sqrt(ov * ov + 2 * 3.5f * Mathf.Max(0, ah - 6))); }
        foreach (var o in all) { if (!o || o == this) continue; var rel = o.transform.position - pos; float ah = Vector3.Dot(rel, fwd) - 2 * HalfLength, lat = Mathf.Abs(Vector3.Dot(rel, transform.right)); if (ah < -2 || ah > look || lat > 2.3f) continue; limit = Mathf.Min(limit, Mathf.Sqrt(o.speed * o.speed + 2 * 3.5f * Mathf.Max(0, ah - 8))); }
        var pl = G.player; if (pl && !pl.InCar && !pl.IsDown) { var rel = pl.transform.position - pos; float ah = Vector3.Dot(rel, fwd) - HalfLength, lat = Mathf.Abs(Vector3.Dot(rel, transform.right)); if (ah > -1 && ah < look && lat < 2.2f && Mathf.Abs(rel.y) < 3) limit = Mathf.Min(limit, Mathf.Sqrt(2 * 4.5f * Mathf.Max(0, ah - 4))); }
        foreach (var p in Ped.all) { if (!p || p.Dead) continue; var rel = p.transform.position - pos; if (rel.sqrMagnitude > look * look * 1.5f) continue; float ah = Vector3.Dot(rel, fwd) - HalfLength, lat = Mathf.Abs(Vector3.Dot(rel, transform.right)); if (ah > -1 && ah < look && lat < 2.2f && Mathf.Abs(rel.y) < 3) limit = Mathf.Min(limit, Mathf.Sqrt(2 * 4.5f * Mathf.Max(0, ah - 4))); }
        speed = Mathf.MoveTowards(speed, limit, (limit < speed ? 4.2f : 1.1f) * dt); s += speed * dt;
        int guard = 0; while (s > E.len && guard++ < 4) { s -= E.len; int nx = Next(edge); if (nx < 0) { Destroy(gameObject); return; } edge = nx; E = World.edges[edge]; lane = Mathf.Min(lane, E.lanes - 1); }
        Place(dt, false);
        if (wheels != null) { float spin = speed / .52f * Mathf.Rad2Deg * dt; foreach (var w in wheels) if (w && w.name == "wheel") w.Rotate(spin, 0, 0, Space.Self); }
        if (eng) eng.pitch = .75f + speed / 45f;
        // the player standing in the way
        if (pl && !pl.InCar && !pl.IsDown && speed > 4)
        {
            var l = transform.InverseTransformPoint(pl.transform.position + Vector3.up); if (Mathf.Abs(l.x) < HalfWidth + .3f && Mathf.Abs(l.z) < HalfLength && l.y > -1 && l.y < 4)
            { pl.Collapse(Velocity * .7f + Vector3.up * (2 + speed * .12f) + transform.right * Mathf.Sign(l.x) * 3, false); G.Hurt(Mathf.Clamp(speed * 2.2f, 10, 75)); Sfx.At(Sfx.Flesh, pl.transform.position, .9f, .8f, 50); }
        }
    }
    int Next(int e)
    {
        var E = World.edges[e]; var outs = World.outEdges[E.b]; int best = -1; float bd = 999;
        foreach (int o in outs) { var O = World.edges[o]; if (o == E.rev || O.cls != 0) continue; float a = Vector3.Angle(E.dir, O.dir); if (a < bd) { bd = a; best = o; } }
        return best >= 0 && bd < 40 ? best : CarAI.PickNext(e, null);
    }
    void Place(float dt, bool snap)
    {
        var E = World.edges[edge]; var p = E.At(s) + E.right * E.LaneOffset(lane); var ahead = E.At(Mathf.Min(s + 6, E.len)) + E.right * E.LaneOffset(lane); var d = ahead - p; if (s + 6 > E.len) d = E.dir;
        float ty = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; yaw = snap ? ty : Mathf.MoveTowardsAngle(yaw, ty, 30 * dt); float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        var last = transform.position; transform.SetPositionAndRotation(p, Quaternion.Euler(pitch, yaw, 0)); if (!snap && dt > 0) Velocity = (p - last) / dt; else Velocity = transform.forward * speed;
    }

    // ------------------------------------------------------------------ the model (all lengths in metres, +z forward, origin at the middle of the rig on the road)
    static Material chrome, rubber, dark, glass, white, rim, lamp, tail; static Font font;
    static GameObject Build(int seed)
    {
        var rnd = new System.Random(seed); int f = rnd.Next(FIRMS.Length); var cabC = CABS[rnd.Next(CABS.Length)]; var band = CABS[(f + 2) % CABS.Length];
        if (!chrome) { chrome = Mats.Lit(new Color(.92f, .92f, .94f), .95f, 1); rubber = Mats.Lit(new Color(.03f, .03f, .03f), .15f); dark = Mats.Lit(new Color(.06f, .06f, .065f), .35f); glass = Mats.Glass(new Color(.03f, .05f, .07f, .85f)); white = Mats.Lit(new Color(.88f, .88f, .86f), .45f); rim = Mats.Lit(new Color(.75f, .76f, .78f), .8f, 1); lamp = Mats.Emissive(new Color(1, 1, .95f), new Color(2, 2, 1.8f), .9f); tail = Mats.Emissive(new Color(.6f, .02f, .02f), new Color(1.6f, .05f, .03f), .8f); }
        var go = new GameObject("Semi " + FIRMS[f]); var paint = Mats.Paint(cabC); var bandM = Mats.Lit(band, .5f);
        MB P = new MB(), C = new MB(), R = new MB(), D = new MB(), Gl = new MB(), Wh = new MB(), B = new MB(), L = new MB(), T = new MB();
        // cab: bonnet, cabin, sleeper, bumper, grille, mirrors, stacks, tanks
        float z0 = 9.6f;      // front of the rig
        P.BoxC(new Vector3(0, 1.55f, z0 - .9f), new Vector3(2.3f, 1.05f, 1.7f)); P.BoxC(new Vector3(0, 2.35f, z0 - 2.8f), new Vector3(2.45f, 2.3f, 2.1f)); P.BoxC(new Vector3(0, 2.55f, z0 - 4.4f), new Vector3(2.45f, 2.7f, 1.2f));
        P.BoxC(new Vector3(0, 3.7f, z0 - 3.1f), new Vector3(2.3f, .5f, 1.6f));      // roof fairing
        C.BoxC(new Vector3(0, .82f, z0 - .05f), new Vector3(2.45f, .38f, .22f)); C.BoxC(new Vector3(0, 1.55f, z0 - .02f), new Vector3(1.5f, .95f, .06f));
        for (int s = -1; s <= 1; s += 2) { C.Cyl(new Vector3(s * 1.08f, 1.6f, z0 - 4.95f), .09f, .09f, 2.9f, 10); C.BoxC(new Vector3(s * 1.4f, 2.7f, z0 - 1.9f), new Vector3(.08f, .5f, .2f)); D.Cyl(new Vector3(s * 1.1f, .55f, z0 - 3.6f), .32f, .32f, .01f, 12, false); }
        for (int s = -1; s <= 1; s += 2) { C.BoxC(new Vector3(s * 1.05f, .85f, z0 - 3.4f), new Vector3(.5f, .55f, 1.4f)); }
        Gl.BoxC(new Vector3(0, 2.95f, z0 - 1.72f), new Vector3(2.25f, .85f, .06f)); for (int s = -1; s <= 1; s += 2) Gl.BoxC(new Vector3(s * 1.23f, 2.85f, z0 - 2.6f), new Vector3(.04f, .7f, 1.1f));
        L.BoxC(new Vector3(-.85f, 1.2f, z0 + .02f), new Vector3(.35f, .2f, .05f)); L.BoxC(new Vector3(.85f, 1.2f, z0 + .02f), new Vector3(.35f, .2f, .05f));
        D.BoxC(new Vector3(0, 1.05f, z0 - 6.2f), new Vector3(1.1f, .25f, 3.2f));      // chassis and fifth wheel
        // trailer: a white box with the firm's colour band, frame under it, lights at the back
        float t0 = z0 - 5.4f, tl = 13.6f; B.BoxC(new Vector3(0, 2.55f, t0 - tl / 2), new Vector3(2.55f, 2.75f, tl)); R.BoxC(new Vector3(0, 1.05f, t0 - tl / 2), new Vector3(2.4f, .2f, tl));
        for (int s = -1; s <= 1; s += 2) T.BoxC(new Vector3(s * 1.15f, 1.15f, t0 - tl - .01f), new Vector3(.25f, .12f, .04f));
        var bandMB = new MB(); for (int s = -1; s <= 1; s += 2) bandMB.BoxC(new Vector3(s * 1.282f, 1.55f, t0 - tl / 2), new Vector3(.02f, .35f, tl - .4f));
        // wheels: steer axle, two drive axles, two trailer axles (dual on each side)
        var wz = new[] { z0 - 1.3f, z0 - 5.0f, z0 - 6.35f, t0 - tl + 2.2f, t0 - tl + 3.5f }; var wheelRoots = new List<GameObject>();
        foreach (var z in wz) for (int s = -1; s <= 1; s += 2) { var w = new GameObject("wheel"); w.transform.SetParent(go.transform, false); w.transform.localPosition = new Vector3(s * 1.05f, .52f, z); var wm = new MB(); wm.Cyl(new Vector3(0, -.17f, 0), .52f, .52f, .34f, 16); var wg = wm.Build("tyre", rubber, w.transform, true); wg.transform.localRotation = Quaternion.Euler(0, 0, 90); var hb = new MB(); hb.Cyl(new Vector3(0, -.18f, 0), .3f, .3f, .36f, 10); var hg = hb.Build("hub", rim, w.transform, false); hg.transform.localRotation = Quaternion.Euler(0, 0, 90); }
        P.Build("cab", paint, go.transform); C.Build("chrome", chrome, go.transform); D.Build("chassis", dark, go.transform); R.Build("frame", dark, go.transform); Gl.Build("glass", glass, go.transform, false); B.Build("trailer", white, go.transform); bandMB.Build("band", bandM, go.transform, false); L.Build("lamps", lamp, go.transform, false); T.Build("tail", tail, go.transform, false);
        // the haulier's name on both sides of the trailer
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font) for (int s = -1; s <= 1; s += 2)
            {
                var tg = new GameObject("firm"); tg.transform.SetParent(go.transform, false); tg.transform.localPosition = new Vector3(s * 1.29f, 2.75f, t0 - tl / 2); tg.transform.localRotation = Quaternion.Euler(0, s > 0 ? -90 : 90, 0);
                var tm = tg.AddComponent<TextMesh>(); tm.font = font; tm.text = FIRMS[f]; tm.fontSize = 64; tm.characterSize = .085f; tm.anchor = TextAnchor.MiddleCenter; tm.color = band; tm.fontStyle = FontStyle.Bold; tg.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        // what it bumps into: the cab and the trailer as solid boxes (kinematic)
        var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate;
        go.layer = Game.LProp; var b1 = go.AddComponent<BoxCollider>(); b1.center = new Vector3(0, 2.0f, z0 - 2.6f); b1.size = new Vector3(2.45f, 3.4f, 5.2f); var b2 = go.AddComponent<BoxCollider>(); b2.center = new Vector3(0, 2.45f, t0 - tl / 2); b2.size = new Vector3(2.55f, 2.95f, tl);
        return go;
    }
    void OnDestroy() { all.Remove(this); }
}
