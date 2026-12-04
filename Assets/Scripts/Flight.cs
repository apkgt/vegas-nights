using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// Helicopters and planes you can fly. Each one is a Car underneath (F gets in and out, the chase camera, the speedometer and the
// police all work as for cars), with its own model, its own sound and a flight model in place of the wheels.
//   Helicopter: SPACE up, CTRL down, W/S forward/back, A/D turn, SHIFT faster. Let go of everything and it hovers.
//   Plane: W more throttle, S less (and brakes on the ground), A/D bank and turn, SPACE nose up, CTRL nose down, SHIFT afterburner.
//   Take off past 120 km/h with SPACE; land slow, level and gently, or it ends in a fireball.
// Parked ones wait at the airport and near where you start; type CHOPPER or JETSET for one right where you are.
public class Flight : MonoBehaviour
{
    public enum Kind { Heli, Plane }
    public static readonly List<Flight> all = new List<Flight>(); void OnEnable() { all.Add(this); } void OnDisable() { all.Remove(this); }
    static Game G => Game.I;
    public Kind kind; public Car car; public bool up, down, boost; public float rotor, power, speed;
    public bool Airborne { get; private set; } public float Altitude { get; private set; }
    public float CamScale => kind == Kind.Heli ? 1.9f : 2.7f; public float CamUp => kind == Kind.Heli ? 2.6f : 3.0f;
    public bool Pilot => car && !car.dead && G && G.player && G.player.car == car && !G.player.Passenger;
    public static int takeoffs, landings, crashes; public static float topAlt;
    const float VR = 34, STALL = 27;   // take-off speed and the speed below which a plane stops flying (m/s)
    Rigidbody rb; float pitch, roll, yaw, nose, rotA, askT, hideT; Transform mainR, tailR, glow, glow2, gear; Quaternion main0, tail0; AudioSource snd; bool wasIn; Renderer[] hide;
    static PhysicsMaterial slick;

    // ------------------------------------------------------------------ making one
    public static Car Make(Kind k, Vector3 pos, float yaw, Color col)
    {
        var c = Car.Spawn(CarType.Sedan, pos, yaw, col); if (!c) return null;
        // the sedan underneath is only the plumbing (seat, doors, hud, damage): nobody sees it
        var hidden = new List<Renderer>(); foreach (var r in c.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden.Add(r); }
        foreach (var l in c.GetComponentsInChildren<Light>(true)) l.cullingMask = 0;
        foreach (var x in c.GetComponentsInChildren<Collider>(true)) if (x != c.box) x.enabled = false;
        var f = c.gameObject.AddComponent<Flight>(); f.kind = k; f.car = c; f.rb = c.rb; f.yaw = yaw; f.hide = hidden.ToArray(); c.fly = f; c.rare = true; c.owned = false;
        if (!slick) slick = new PhysicsMaterial("aircraft") { dynamicFriction = .05f, staticFriction = .05f, bounciness = 0, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
        c.box.sharedMaterial = slick;
        if (!c.seat) { c.seat = new GameObject("Seat").transform; c.seat.SetParent(c.transform, false); }
        if (k == Kind.Heli) f.BuildHeli(col); else f.BuildPlane(col);
        f.snd = Sfx.Loop(c.gameObject, k == Kind.Heli ? Sfx.Rotor : Airliner.Jet(), 0, k == Kind.Heli ? 460 : 620); if (f.snd) { f.snd.dopplerLevel = .3f; f.snd.volume = 0; }
        c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; return c;
    }

    void BuildHeli(Color col)
    {
        var pf = G.heliPolice ? G.heliPolice : G.heliMilitary; Bounds b = new Bounds(); Bounds body = new Bounds(); bool any = false, anyBody = false;
        if (pf)
        {
            var m = Instantiate(pf, transform, false); m.name = "helicopter model"; m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.Euler(0, 180, 0) * m.transform.localRotation;
            foreach (var r in m.GetComponentsInChildren<MeshRenderer>())
            {
                var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) { string n = ms[i] ? ms[i].name.Replace(" (Instance)", "") : ""; ms[i] = n == "Paint" ? Mats.Paint(col) : Helicopter.Mat(n, false); } r.sharedMaterials = ms; r.shadowCastingMode = ShadowCastingMode.On;
                foreach (var p in Corners(r)) { var q = transform.InverseTransformPoint(p); if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q); if (r.name == "Body") { if (!anyBody) { body = new Bounds(q, Vector3.zero); anyBody = true; } else body.Encapsulate(q); } }
            }
            foreach (var n in new[] { "GunL", "GunR", "Spot" }) { var t = HumanBody.Find(m.transform, n); if (t) t.gameObject.SetActive(false); }
            foreach (var l in m.GetComponentsInChildren<Light>(true)) l.enabled = false;
            m.transform.localPosition = new Vector3(0, -b.min.y, 0); b.center += Vector3.up * -b.min.y; body.center += Vector3.up * -(b.min.y - 0);
            mainR = HumanBody.Find(m.transform, "MainRotor"); tailR = HumanBody.Find(m.transform, "TailRotor"); if (mainR) main0 = mainR.localRotation; if (tailR) tail0 = tailR.localRotation;
        }
        if (!any) b = new Bounds(new Vector3(0, 1.4f, 0), new Vector3(2.4f, 2.8f, 11)); if (!anyBody) body = new Bounds(new Vector3(0, 1.3f, 1), new Vector3(2.2f, 2.2f, 4.2f));
        car.box.center = new Vector3(0, body.center.y, body.center.z); car.box.size = new Vector3(Mathf.Min(body.size.x, 2.4f), Mathf.Max(body.size.y, 1.6f), Mathf.Max(body.size.z, 3));
        car.box.center = new Vector3(0, car.box.size.y * .5f, car.box.center.z);   // skids on the ground
        car.halfLength = car.box.size.z * .5f + 1; car.halfWidth = car.box.size.x * .5f + .3f;
        car.seat.localPosition = new Vector3(-.32f, Mathf.Max(.55f, body.min.y + .62f), body.center.z + body.size.z * .2f);
    }
    static IEnumerable<Vector3> Corners(Renderer r) { var e = r.bounds; for (int i = 0; i < 8; i++) yield return e.center + Vector3.Scale(e.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)); }

    static GameObject jetPf; static bool jetTried; static Material jBelly, jAccent, jGlass, jMetal, jDark, jTire, jRed, jGreen, jCamo, jFrame, jBurnt, jLight, jMissile, jSeat, jHud, jLamp;
    void BuildPlane(Color col)
    {
        if (!jetTried) { jetTried = true; jetPf = Resources.Load<GameObject>("Exotic/jet"); if (!jetPf) Debug.LogWarning("[FLY] no jet model, using the simple one"); }
        if (jetPf && BuildJet(col)) return;
        var root = new GameObject("plane model").transform; root.SetParent(transform, false);
        var paint = Mats.Paint(col); var white = Mats.Paint(new Color(.93f, .93f, .95f)); var dark = Mats.Lit(new Color(.08f, .08f, .09f), .5f, .6f); var glass = Mats.Glass(new Color(.12f, .16f, .22f, .55f)); var tire = Mats.Lit(new Color(.03f, .03f, .03f), .25f);
        float R(float s) => s < .16f ? Mathf.Lerp(.08f, .6f, Mathf.Sqrt(s / .16f)) : s < .62f ? .6f : Mathf.Lerp(.6f, .3f, (s - .62f) / .38f);
        new Shape().Tube(s => new Vector3(0, 1.25f + (s > .62f ? (s - .62f) * .5f : 0), 4.6f - s * 9.2f), R, 22, 16, 1, 1.05f).Build("fuselage", paint, root);
        new Shape().Blob(new Vector3(0, 1.74f, 1.55f), new Vector3(.44f, .4f, 1.15f)).Build("canopy", glass, root);
        new Shape().Box(new Vector3(-2.25f, 1.02f, -.5f), new Vector3(3.9f, .13f, 1.9f), Quaternion.Euler(0, -16, -4)).Box(new Vector3(2.25f, 1.02f, -.5f), new Vector3(3.9f, .13f, 1.9f), Quaternion.Euler(0, 16, 4)).Build("wings", white, root);
        new Shape().Box(new Vector3(-1.15f, 1.6f, -3.9f), new Vector3(1.9f, .08f, .85f), Quaternion.Euler(0, -22, 0)).Box(new Vector3(1.15f, 1.6f, -3.9f), new Vector3(1.9f, .08f, .85f), Quaternion.Euler(0, 22, 0)).Box(new Vector3(0, 2.35f, -3.85f), new Vector3(.1f, 1.55f, 1.25f), Quaternion.Euler(-30, 0, 0)).Build("tail", paint, root);
        new Shape().Box(new Vector3(-4.1f, 1.18f, -.95f), new Vector3(.18f, .16f, .7f), Quaternion.identity).Build("light L", Mats.Emissive(new Color(.9f, .1f, .1f), new Color(3, .2f, .2f)), root);
        new Shape().Box(new Vector3(4.1f, 1.18f, -.95f), new Vector3(.18f, .16f, .7f), Quaternion.identity).Build("light R", Mats.Emissive(new Color(.1f, .9f, .2f), new Color(.2f, 3, .4f)), root);
        new Shape().Tube(s => new Vector3(0, 1.48f, -4.55f - s * .35f), s => .3f - s * .04f, 2, 14).Box(new Vector3(-.62f, 1.1f, .2f), new Vector3(.3f, .45f, 1.3f), Quaternion.identity).Box(new Vector3(.62f, 1.1f, .2f), new Vector3(.3f, .45f, 1.3f), Quaternion.identity).Build("engine", dark, root);
        new Shape().Line(new Vector3(0, .32f, 2.7f), new Vector3(0, .9f, 2.7f), .05f).Line(new Vector3(-1.05f, .34f, -.7f), new Vector3(-.5f, .85f, -.6f), .06f).Line(new Vector3(1.05f, .34f, -.7f), new Vector3(.5f, .85f, -.6f), .06f).Build("gear legs", dark, root);
        new Shape().Wheel(new Vector3(0, .3f, 2.7f), .3f, .16f).Wheel(new Vector3(-1.1f, .34f, -.7f), .34f, .2f).Wheel(new Vector3(1.1f, .34f, -.7f), .34f, .2f).Build("tires", tire, root);
        glow = new Shape().Ball(Vector3.zero, .27f).Build("afterburner", Mats.Additive(new Color(1f, .55f, .2f, .9f)), root, false).transform; glow.localPosition = new Vector3(0, 1.48f, -4.95f); glow.localScale = Vector3.zero;
        car.box.center = new Vector3(0, .95f, -.1f); car.box.size = new Vector3(1.9f, 1.9f, 8.6f); car.halfLength = 4.8f; car.halfWidth = 1.2f;
        car.seat.localPosition = new Vector3(0, 1.0f, 1.35f);
    }

    // the modelled sport jet (keep/jet/jet_build.py): named material slots, Seat / NozzleL / NozzleR markers, a Gear that folds away
    bool BuildJet(Color col)
    {
        var m = Instantiate(jetPf, transform, false); m.name = "plane model"; m.transform.localPosition = Vector3.zero;
        var nzL = HumanBody.Find(m.transform, "NozzleL"); var nzR = HumanBody.Find(m.transform, "NozzleR"); var bodyT = HumanBody.Find(m.transform, "Body");
        if (!nzL || !nzR || !bodyT) { Debug.LogWarning("[FLY] jet model incomplete"); Destroy(m); return false; }
        if (transform.InverseTransformPoint(nzL.position).z > 0) m.transform.localRotation = Quaternion.Euler(0, 180, 0) * m.transform.localRotation;   // nose forward
        if (!jBelly)
        {
            jBelly = Mats.Paint(new Color(.62f, .63f, .65f)); jAccent = Mats.Paint(new Color(.05f, .05f, .06f)); jGlass = Mats.Glass(new Color(.1f, .14f, .2f, .5f)); jMetal = Mats.Lit(new Color(.55f, .56f, .58f), .7f, 1);
            jDark = Mats.Lit(new Color(.03f, .03f, .035f), .3f, .4f); jTire = Mats.Lit(new Color(.03f, .03f, .03f), .25f); jRed = Mats.Emissive(new Color(.9f, .1f, .1f), new Color(3, .2f, .2f)); jGreen = Mats.Emissive(new Color(.1f, .9f, .2f), new Color(.2f, 3, .4f));
            var skin = Resources.Load<Texture2D>("Exotic/jet_d"); jCamo = skin ? Mats.LitTex(skin, Vector2.one, null, .42f) : Mats.Lit(new Color(.34f, .36f, .39f), .4f);
            jGlass = Mats.Glass(new Color(.62f, .47f, .18f, .42f)); jFrame = Mats.Lit(new Color(.16f, .17f, .18f), .35f); jBurnt = Mats.Lit(new Color(.24f, .21f, .19f), .55f, 1); jLight = Mats.Lit(new Color(.4f, .42f, .44f), .35f);
            jMissile = Mats.Lit(new Color(.85f, .85f, .83f), .45f); jSeat = Mats.Lit(new Color(.12f, .13f, .11f), .2f); jHud = Mats.Glass(new Color(.2f, .7f, .35f, .3f)); jLamp = Mats.Emissive(new Color(1, .95f, .85f), new Color(4, 3.8f, 3.4f));
        }
        var paint = Mats.Paint(col); Bounds b = new Bounds(), body = new Bounds(); bool any = false;
        foreach (var r in m.GetComponentsInChildren<MeshRenderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                string n = ms[i] ? ms[i].name.Replace(" (Instance)", "") : "";
                ms[i] = n == "Camo" ? jCamo : n == "Frame" ? jFrame : n == "Burnt" ? jBurnt : n == "Light" ? jLight : n == "Missile" ? jMissile : n == "Seat" ? jSeat : n == "Hud" ? jHud : n == "Lamp" ? jLamp
                    : n == "Belly" ? jBelly : n == "Accent" ? jAccent : n == "Glass" ? jGlass : n == "Metal" ? jMetal : n == "Dark" ? jDark : n == "Tire" ? jTire : n == "NavL" ? jRed : n == "NavR" ? jGreen : n == "Paint" ? paint : jLight;
            }
            r.sharedMaterials = ms; r.shadowCastingMode = r.name == "Canopy" || r.name == "Cockpit" || r.name.StartsWith("Nav") ? ShadowCastingMode.Off : ShadowCastingMode.On;
            foreach (var p in Corners(r)) { var q = transform.InverseTransformPoint(p); if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q); }
            if (r.name == "Body") { var e = r.bounds; body = new Bounds(transform.InverseTransformPoint(e.center), e.size); }
        }
        m.transform.localPosition = new Vector3(0, -b.min.y, 0); body.center += Vector3.up * -b.min.y;      // wheels on the ground
        // red light on the left wing, green on the right, whichever way the model came in
        var nl = HumanBody.Find(m.transform, "NavL"); var nr = HumanBody.Find(m.transform, "NavR");
        if (nl && nr && transform.InverseTransformPoint(nl.position).x > 0) { nl.GetComponent<Renderer>().sharedMaterial = jGreen; nr.GetComponent<Renderer>().sharedMaterial = jRed; }
        gear = HumanBody.Find(m.transform, "Gear");
        glow = Glow(nzL); glow2 = Glow(nzR);
        var st = HumanBody.Find(m.transform, "Seat"); car.seat.localPosition = st ? transform.InverseTransformPoint(st.position) : new Vector3(0, 1.28f, 1.8f);
        float len = Mathf.Clamp(body.size.z - 1f, 6, 15);
        car.box.center = new Vector3(0, 1.1f, body.center.z); car.box.size = new Vector3(2.4f, 2.2f, len); car.halfLength = len * .5f + .6f; car.halfWidth = 1.5f;
        return true;
    }
    Transform Glow(Transform at)
    {
        var g = new Shape().Ball(Vector3.zero, .28f).Build("afterburner", Mats.Additive(new Color(1f, .55f, .2f, .9f)), transform, false).transform;
        g.localPosition = transform.InverseTransformPoint(at.position) + Vector3.back * .12f; g.localScale = Vector3.zero; return g;
    }

    // ------------------------------------------------------------------ flying (Car.Step asks here first; false: the car code carries on, as for a wreck)
    public bool Step(float dt)
    {
        if (!car || car.dead) { Airborne = false; return false; }
        bool pilot = Pilot; var pos = rb.position; Altitude = Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var h, 600, Game.GroundMask, QueryTriggerInteraction.Ignore) ? pos.y - h.point.y : 99;
        if (pilot && Airborne) topAlt = Mathf.Max(topAlt, Altitude);
        bool ok = kind == Kind.Heli ? Heli(dt, pilot) : Plane(dt, pilot); if (!ok) return false;
        rb.MoveRotation(kind == Kind.Heli ? Quaternion.Euler(pitch, yaw, roll) : Quaternion.Euler(-nose, yaw, roll)); rb.angularVelocity = Vector3.zero; return true;
    }

    bool Heli(float dt, bool pilot)
    {
        rotor = Mathf.MoveTowards(rotor, pilot ? 1 : 0, dt / (pilot ? 2.6f : 7f));
        float f = pilot ? car.throttle : 0, st = pilot ? car.steer : 0, lift = pilot ? (up ? 1 : 0) - (down ? 1 : 0) : 0; var v = rb.linearVelocity;
        if (!Airborne)
        {
            rb.useGravity = true; pitch = Mathf.MoveTowards(pitch, 0, 40 * dt); roll = Mathf.MoveTowards(roll, 0, 40 * dt); float k = 1 - Mathf.Clamp01(dt * 4); rb.linearVelocity = new Vector3(v.x * k, v.y, v.z * k);
            yaw += st * 28 * rotor * dt; if (rotor > .85f && lift > 0) { Airborne = true; takeoffs++; rb.linearVelocity = new Vector3(0, 2.5f, 0); }
            speed = 0; return true;
        }
        rb.useGravity = false; float maxH = boost ? 62 : 40; yaw += st * 64 * dt;
        var fw = Quaternion.Euler(0, yaw, 0) * Vector3.forward; var rt = Quaternion.Euler(0, yaw, 0) * Vector3.right;
        var wantH = fw * (f * maxH * (f < 0 ? .35f : 1)); float wantY = lift > 0 ? 10 : lift < 0 ? -8 : 0; if (rotor < .85f) wantY = -7; if (rb.position.y > 680) wantY = Mathf.Min(wantY, 0);
        var hv = new Vector3(v.x, 0, v.z); hv = Vector3.Lerp(hv, wantH, 1 - Mathf.Exp(-dt * (Mathf.Abs(f) > .1f ? .8f : 1.25f))); float vy = Mathf.Lerp(v.y, wantY, 1 - Mathf.Exp(-dt * 2.6f));
        rb.linearVelocity = new Vector3(hv.x, vy, hv.z); speed = hv.magnitude;
        float fs = Vector3.Dot(hv, fw), ss = Vector3.Dot(hv, rt), acc = Vector3.Dot(wantH - hv, fw);
        pitch = Mathf.Lerp(pitch, Mathf.Clamp(fs * .26f + acc * .45f, -14, 26), 1 - Mathf.Exp(-dt * 3)); roll = Mathf.Lerp(roll, Mathf.Clamp(-st * 15 * Mathf.Clamp01(fs / 12f + .35f) - ss * .5f, -26, 26), 1 - Mathf.Exp(-dt * 3));
        if (Altitude < .4f && vy <= .3f && lift <= 0) { if (v.y < -13) { Crash(); return false; } Airborne = false; landings++; }
        return true;
    }

    bool Plane(float dt, bool pilot)
    {
        float thr = pilot ? car.throttle : 0, st = pilot ? car.steer : 0, pIn = pilot ? (up ? 1 : 0) - (down ? 1 : 0) : 0;
        if (thr > .05f) power = Mathf.MoveTowards(power, 1, dt * .45f); else if (thr < -.05f) power = Mathf.MoveTowards(power, 0, dt * .7f); if (!pilot) power = Mathf.MoveTowards(power, 0, dt * .5f);
        bool ab = pilot && boost && power > .5f; float acc = power * (ab ? 25 : 11.5f) - speed * speed * (11.5f / (110f * 110f)) - Mathf.Sin(nose * Mathf.Deg2Rad) * 9.81f;
        if (!Airborne) { acc -= .6f; if (thr < -.05f && power < .05f) acc -= 9; }
        speed = Mathf.Max(0, speed + acc * dt); var v = rb.linearVelocity;
        if (!Airborne)
        {
            rb.useGravity = true; roll = Mathf.MoveTowards(roll, 0, 60 * dt); nose = Mathf.MoveTowards(nose, 0, 30 * dt);
            yaw += st * 38 * Mathf.Clamp01(speed / 3f) * (1 - .8f * Mathf.Clamp01((speed - 10) / 24f)) * dt;
            var hv = Quaternion.Euler(0, yaw, 0) * Vector3.forward * speed; rb.linearVelocity = new Vector3(hv.x, Mathf.Min(v.y, 0), hv.z);
            if (speed > VR && pIn > 0) { Airborne = true; takeoffs++; nose = 3; rb.linearVelocity = hv + Vector3.up * 3; }
            return true;
        }
        rb.useGravity = false; float stall = Mathf.Clamp01((STALL - speed) / 10f);
        nose += pIn * 40 * dt; if (pIn == 0) nose = Mathf.MoveTowards(nose, 0, 7 * dt); if (stall > 0) nose = Mathf.MoveTowards(nose, -32, 45 * stall * dt); nose = Mathf.Clamp(nose, -70, 70);
        roll = Mathf.MoveTowards(roll, -st * 62, 115 * dt); yaw += 9.81f * Mathf.Tan(Mathf.Clamp(-roll, -75, 75) * Mathf.Deg2Rad) / Mathf.Max(speed, 20) * Mathf.Rad2Deg * 2.4f * dt;
        var nv = Quaternion.Euler(-nose, yaw, 0) * Vector3.forward * speed + Vector3.down * (stall * 15); rb.linearVelocity = nv;
        if (Altitude < .55f && nv.y <= .5f) { if (nv.y > -7.5f && Mathf.Abs(roll) < 25 && nose > -15) { Airborne = false; landings++; nose = 0; } else { Crash(); return false; } }
        return true;
    }

    void Crash(string why = "ground") { crashes++; Airborne = false; Debug.Log($"[FLY] crash {kind} ({why})"); if (car && !car.dead) car.Explode(); }
    // touching the ground is for Heli()/Plane() to judge (a landing or not); anything else is a crash if it is hit hard
    void OnCollisionEnter(Collision c)
    {
        if (!car || car.dead || !Airborne || c.contactCount == 0) return; var n = c.GetContact(0).normal; if (n.y > .6f) return;
        float imp = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n)); if (imp > (kind == Kind.Heli ? 11 : 14)) Crash(c.collider ? c.collider.name : "something");
    }

    // the F key: high up it asks first (and the second press jumps)
    public bool MayLeave()
    {
        if (!Airborne || Altitude < 4) return true; if (Time.time - askT < 2.2f) return true; askT = Time.time; G.hud.Toast("YOU ARE FLYING!  PRESS F AGAIN TO JUMP OUT", new Color(1, .6f, .3f)); return false;
    }

    void Update()
    {
        if (!car) return; float dt = Time.deltaTime; bool inNow = Pilot;
        if (inNow && !wasIn) { G.hud.Big(kind == Kind.Heli ? "HELICOPTER" : "DESERT WRAITH", new Color(.6f, .85f, 1f), 2.2f); G.hud.Say("", kind == Kind.Heli ? "SPACE up  ·  CTRL down  ·  W/S forward/back  ·  A/D turn  ·  SHIFT fast  ·  F get out" : "W throttle up  ·  S down  ·  A/D turn  ·  SPACE nose up (take off past 120 km/h)  ·  CTRL nose down  ·  SHIFT afterburner", 9); }
        wasIn = inNow;
        if (kind == Kind.Heli) { rotA += dt * 1420 * rotor; if (mainR) mainR.localRotation = Quaternion.AngleAxis(rotA, Vector3.up) * main0; if (tailR) tailR.localRotation = Quaternion.AngleAxis(rotA * 2.3f, Vector3.right) * tail0; }
        else
        {
            float g = car.dead ? 0 : boost && Pilot && power > .5f ? 1.25f + Random.value * .25f : power * .45f; var gs = new Vector3(1, 1, 1 + g * 2.5f) * g;
            if (glow) glow.localScale = Vector3.Lerp(glow.localScale, gs, 1 - Mathf.Exp(-dt * 10)); if (glow2) glow2.localScale = glow ? glow.localScale : gs;
            if (gear && !car.dead) { bool show = gear.gameObject.activeSelf; if (Airborne && Altitude > 5) show = false; else if (!Airborne || Altitude < 3.5f) show = true; if (show != gear.gameObject.activeSelf) gear.gameObject.SetActive(show); }
        }
        if (snd) { float a = car.dead ? 0 : kind == Kind.Heli ? rotor : Mathf.Max(power, Pilot ? .25f : 0); snd.volume = Mathf.MoveTowards(snd.volume, a * (kind == Kind.Heli ? .95f : .75f), dt); snd.pitch = kind == Kind.Heli ? .55f + .5f * rotor : .55f + .55f * power + (boost && Pilot ? .2f : 0); }
        hideT -= dt; if (hideT <= 0) { hideT = 1; foreach (var r in hide) if (r && r.enabled) r.enabled = false; }
    }

    // ------------------------------------------------------------------ where they wait
    class Spot { public Kind k; public Vector3 p; public float yaw; public Car c; }
    static readonly List<Spot> spots = new List<Spot>(); static float spotT, hintT; static bool placed;
    static readonly Color[] COLS = { new Color(.85f, .1f, .1f), new Color(.1f, .3f, .85f), new Color(1f, .75f, .1f), new Color(.12f, .12f, .13f), new Color(.95f, .95f, .97f) };
    public static void Init() { foreach (var s in spots) Drop(s.c); spots.Clear(); Drop(owned); owned = null; hasHangar = false; placed = false; spotT = 6; hintT = 25; takeoffs = landings = crashes = 0; topAlt = 0; }
    static void Drop(Car c) { if (!c || G.player && G.player.car == c) return; Car.all.Remove(c); Object.Destroy(c.gameObject); }
    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started || World.edges.Count == 0) return;
        if (!placed) { spotT -= dt; if (spotT > 0) return; placed = true; Places(); }
        hintT -= dt; if (hintT <= 0 && hintT > -1) { hintT = -5; if (!Gfx.testing) G.hud.Toast("NEW: FLY HELICOPTERS (AIRPORT, OR TYPE CHOPPER)  -  FIGHTER JET AT EASYGONE IN YOUR PHONE", new Color(.6f, .85f, 1f)); }
        spotT -= dt; if (spotT > 0) return; spotT = 5; var pp = G.PlayerPos;
        // your jet: back at the airport when it is lost or wrecked and you are far away
        if (Store.JetOwned && (!owned || owned.dead && Flat(owned.transform.position - pp) > 300 && G.player.car != owned) && hasHangar && Flat(hangar - pp) > 160) ParkOwned(false);
        foreach (var s in spots)
        {
            float d = Flat(pp - s.p); if (d < 160 || G.NpcSees(s.p)) continue;
            if (s.c && !s.c.dead && Flat(s.c.transform.position - s.p) < 8) continue;
            if (s.c && (s.c.dead || Flat(s.c.transform.position - pp) > 400) && G.player.car != s.c) { Drop(s.c); s.c = null; }
            if (!s.c) s.c = Make(s.k, s.p, s.yaw, COLS[Random.Range(0, COLS.Length)]);
        }
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
    static void Places()
    {
        // at the airport: two jets and a helicopter beside the first runway
        if (Airport.runways.Count > 0)
        {
            var r = Airport.runways[0]; float ry = Mathf.Atan2(r.dir.x, r.dir.z) * Mathf.Rad2Deg; int got = 0;
            foreach (float side in new[] { 1f, -1f }) foreach (float along in new[] { .12f, .2f, .3f, .4f })
                {
                    if (got >= 2) break; var p = r.a + r.dir * (r.len * along) + r.side * side * (r.w * .5f + 26); if (!Open(p, 10, out var g)) continue;
                    if (got == 0) { hangar = g; hangarYaw = ry; hasHangar = true; } else spots.Add(new Spot { k = Kind.Heli, p = g, yaw = ry }); got++;
                }
        }
        // near where you start: a helicopter on open ground
        for (int i = 0; i < 160; i++) { float a = Random.value * 6.283f, d = Random.Range(25f, 170f); var p = World.heroPos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * d; if (Open(p, 7.5f, out var g)) { spots.Add(new Spot { k = Kind.Heli, p = g, yaw = Random.Range(0, 360f) }); break; } }
        foreach (var s in spots) s.c = Make(s.k, s.p, s.yaw, COLS[Random.Range(0, COLS.Length)]);
        Debug.Log($"[FLY] {spots.Count} parked aircraft (airport runways {Airport.runways.Count})");
    }
    // flat, clear ground off the road, r metres around
    static bool Open(Vector3 p, float r, out Vector3 g)
    {
        g = p; if (!Physics.Raycast(new Vector3(p.x, 600, p.z), Vector3.down, out var h, 900, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .97f || World.Lake(h.point)) return false; g = h.point;
        for (int i = 0; i < 8; i++) { float a = i * .785f; var q = g + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r; if (World.OnRoad(q.x, q.z) || World.Lake(q) || !Physics.Raycast(q + Vector3.up * 30, Vector3.down, out var h2, 60, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(h2.point.y - g.y) > .45f) return false; }
        if (World.OnRoad(g.x, g.z)) return false;
        return !Physics.CheckBox(g + Vector3.up * 4.2f, new Vector3(r, 3.5f, r), Quaternion.identity, Game.GroundMask | (1 << Game.LCar) | (1 << Game.LProp), QueryTriggerInteraction.Ignore);
    }

    // the jet from the shop
    public static Car owned; static Vector3 hangar; static float hangarYaw; static bool hasHangar;
    public static bool InOwnedJet => owned && G.player && G.player.car == owned;
    public static Car Deliver()
    {
        if (InOwnedJet) return owned; var c = SpawnNear(Kind.Plane); if (!c) return null;
        if (owned && owned != c) Drop(owned); owned = c; return c;
    }
    public static void ParkOwned(bool tell)
    {
        if (!hasHangar || InOwnedJet) return; if (owned) Drop(owned); owned = Make(Kind.Plane, hangar, hangarYaw, Color.gray);
        if (tell && owned) { Gps.Set(hangar); G.hud.Toast("YOUR JET WAITS AT THE AIRPORT  -  IT IS ON YOUR GPS", new Color(1f, .71f, .28f)); }
    }

    // CHOPPER: a helicopter right where you are (the jet uses the same search for a long straight road) (a jet on the nearest long straight road, so it can take off)
    public static Car SpawnNear(Kind k)
    {
        var pp = G.PlayerPos; var col = COLS[Random.Range(0, COLS.Length)];
        if (k == Kind.Heli)
        {
            for (int i = 0; i < 120; i++) { float a = Random.value * 6.283f, d = Random.Range(9f, 45f); var p = pp + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * d; if (Open(p, 6.5f, out var g)) return Make(k, g, Random.Range(0, 360f), col); }
            for (int i = 0; i < 12; i++) { int e = World.RandomEdgeNear(pp, 10, 60); if (e < 0) continue; var E = World.edges[e]; return Make(k, E.At(E.len * .5f), Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg, col); }
            return null;
        }
        var cands = new List<(float d, int e)>();
        for (int e = 0; e < World.edges.Count; e++) { var E = World.edges[e]; if (!E.traffic || E.len < 40) continue; float d = Flat(E.pa - pp); if (d < 2500) cands.Add((d, e)); }
        cands.Sort((x, y) => x.d.CompareTo(y.d)); int tries = 0;
        foreach (var (d, e) in cands)
        {
            if (++tries > 500) break; if (!Runway(e, 380, out var ra, out var rd)) continue;
            var jc = Make(k, ra, Mathf.Atan2(rd.x, rd.z) * Mathf.Rad2Deg, col); if (jc && d > 60) Gps.Set(ra); Debug.Log($"[FLY] jet runway {d:0} m away, edge {e}"); return jc;
        }
        Debug.Log("[FLY] no clear runway near, using the nearest long road");
        int best = -1; float bd = 1e9f;
        for (int e = 0; e < World.edges.Count; e++) { var E = World.edges[e]; if (E.len < 170 || !E.traffic) continue; float d = Flat(E.pa - pp); if (d < bd) { bd = d; best = e; } }
        if (best < 0) return null; var B = World.edges[best]; var at = B.pa + B.dir * 14; if (Physics.Raycast(at + Vector3.up * 20, Vector3.down, out var gh, 40, Game.GroundMask, QueryTriggerInteraction.Ignore)) at = gh.point;
        var c = Make(k, at, Mathf.Atan2(B.dir.x, B.dir.z) * Mathf.Rad2Deg, col); if (c && bd > 60) Gps.Set(at); return c;
    }
    // straight on for `need` metres from edge e0 (following edges that carry on in the same direction), level, nothing overhead, nothing in the way
    static bool Runway(int e0, float need, out Vector3 at, out Vector3 dir)
    {
        var E0 = World.edges[e0]; at = E0.pa; dir = E0.dir; var d0 = E0.dir; d0.y = 0; d0.Normalize(); float L = 0; int e = e0; var pts = new List<Vector3>();
        for (int guard = 0; guard < 14; guard++)
        {
            var C = World.edges[e]; var cd = C.dir; cd.y = 0; if (Vector3.Dot(cd.normalized, d0) < .996f) return false;
            for (float s = 0; s < C.len; s += 15) pts.Add(C.At(s)); L += C.len; if (L >= need) break;
            int nx = -1; if (World.outEdges != null && C.b >= 0 && C.b < World.outEdges.Length && World.outEdges[C.b] != null)
                foreach (int o in World.outEdges[C.b]) { var od = World.edges[o].dir; od.y = 0; if (o != C.rev && Vector3.Dot(od.normalized, d0) > .996f) { nx = o; break; } }
            if (nx < 0) return false; e = nx;
        }
        if (L < need || pts.Count < 4) return false;
        int open = ~((1 << Game.LCar) | (1 << Game.LPed)); float y0 = pts[0].y, y1 = pts[pts.Count - 1].y;
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i]; if (Mathf.Abs(p.y - Mathf.Lerp(y0, y1, i / (pts.Count - 1f))) > 1.2f || Mathf.Abs(y1 - y0) > 8) return false;
            if (World.Lake(p) || Physics.Raycast(p + Vector3.up * 2.5f, Vector3.up, 90, open, QueryTriggerInteraction.Ignore)) return false;
        }
        if (Physics.SphereCast(pts[0] + Vector3.up * 2.6f, .9f, (pts[pts.Count - 1] - pts[0]).normalized, out _, need - 10, Game.GroundMask | (1 << Game.LProp), QueryTriggerInteraction.Ignore)) return false;
        at = pts[0] + d0 * 8; if (Physics.Raycast(at + Vector3.up * 20, Vector3.down, out var h, 40, Game.GroundMask, QueryTriggerInteraction.Ignore)) at = h.point; dir = d0; return true;
    }
}
