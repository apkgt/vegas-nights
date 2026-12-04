using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public enum CarType { Sedan, Sport, Suv, Police, Taxi, Pickup, Truck, Tank, Roadster, Ambulance, FireTruck }

// Vehicle physics at 90 steps a second on a Rigidbody. Each wheel has its own spring, damper, bump stop and anti-roll bar, its own
// spin, and a combined-slip tyre (Pacejka curve, load sensitivity). Engine torque curve, automatic gearbox, locking differential,
// ABS, traction and stability control, downforce and drag.
public class Car : MonoBehaviour
{
    public static readonly List<Car> all = new List<Car>();
    public CarType type; public bool police; public Rigidbody rb; public BoxCollider box;
    public float throttle, steer; public bool handbrake, brakeHold;
    public bool playerDriven, owned, display, siren, rare, electric, ambient; public Thrusters thr; [System.NonSerialized] public Flight fly; [System.NonSerialized] public float grip = 1, offT; public bool AnyWheel => W[0].grounded || W[1].grounded || W[2].grounded || W[3].grounded; public bool Emergency => type == CarType.Ambulance || type == CarType.FireTruck; public bool Low => type == CarType.Sport || type == CarType.Roadster;
    public CarAI ai; public HumanBody driver; public Transform seat; public Color paint;
    // online: a car everybody can see. Remote: somebody else's computer drives it, NetCar moves it and tells the wheels how fast
    [System.NonSerialized] public NetCar net; public bool Remote => net && net.remote; public void NetDouse() { burning = false; if (fireSrc) { Destroy(fireSrc); fireSrc = null; } }
    public void NetWheels(float steer01, float speed, float skid, bool air, float dt)
    {
        steerDeg = Mathf.MoveTowards(steerDeg, steer01 * steerMax * Mathf.Lerp(1f, .3f, Mathf.Clamp01(Mathf.Abs(speed) / 42f)), 190 * dt);
        for (int i = 0; i < 4; i++) { W[i].spin += speed / Mathf.Max(.2f, W[i].r) * Mathf.Rad2Deg * dt; W[i].w = speed / Mathf.Max(.2f, W[i].r); W[i].offset = 0; W[i].comp = W[i].lastComp = 0; W[i].grounded = !air; W[i].surface = 0; W[i].skid = W[i].front ? 0 : skid; if (W[i].t) W[i].contact = W[i].t.position - transform.up * W[i].r; W[i].normal = transform.up; }
    }
    public float Speed => rb ? Vector3.Dot(rb.linearVelocity, transform.forward) : 0;
    // one wheel as the road sees it: where it touches, how fast its tread moves against the ground (spin), whether it is down
    public bool WheelAt(int i, out Vector3 contact, out float slip) { contact = W[i].contact; slip = W[i].w * W[i].r - Speed; return W[i].grounded && W[i].t; }
    public int WheelCount => W != null ? W.Length : 0;
    public float Kmh => Mathf.Abs(Speed) * 3.6f;
    public float rpm01; public int gear = 1; public float slip; public float health = 100;
    public float halfLength = 2.3f, halfWidth = .95f;

    struct Wheel { public Transform t; public Vector3 rest; public Quaternion rot0; public bool front; public float comp, lastComp, spin, offset; public bool grounded; public Vector3 contact, normal; public int surface; public float skid, w, load, kappa, r; public bool flat; }
    readonly Wheel[] W = new Wheel[4];
    // drivetrain: torque curve, gearbox, differential, brakes with ABS, traction and stability control
    float torquePk = 330, redline = 6400, finalDrive = 3.6f, brakeT = 4600, cdA = .68f, clA = .05f, kp = .10f, ap = .14f, rearBias = 1, shiftT, engineRpm = 850, tcs = 1, engineLag; int gearN = 1; float[] ratios = { 3.6f, 2.15f, 1.45f, 1.08f, .86f, .69f };
    public float EngineRpm => engineRpm; public float Redline => redline;
    float cgH = .5f, mass, maxSpeed, mu, steerMax, wheelR = .34f, springK, damper, steerDeg; public CarDamage dmg;
    const float SUSP = .3f; bool awd;
    Material paintMat, tailMat, sirenRMat, sirenBMat;
    Light[] heads; Light sirenLight; AudioSource sirenSrc;
    float flipT, lightT, lastImpact;
    static PhysicsMaterial carPhys;
    static readonly Dictionary<string, Material> shared = new Dictionary<string, Material>();
    public static Material headMat;

    public static Car Spawn(CarType t, Vector3 pos, float yaw, Color col, bool police = false)
    {
        var G = Game.I;
        GameObject prefab = t == CarType.Ambulance ? (G.carAmbulance ? G.carAmbulance : G.carSuv) : t == CarType.FireTruck ? (G.carFireTruck ? G.carFireTruck : G.carPickup) : t == CarType.Roadster ? (G.carRoadster ? G.carRoadster : G.carSport) : t == CarType.Sport ? G.carSport : t == CarType.Suv ? G.carSuv : t == CarType.Police ? G.carPolice : t == CarType.Taxi ? G.carTaxi : t == CarType.Pickup ? G.carPickup : t == CarType.Truck ? G.truckMilitary : t == CarType.Tank ? G.tankModel : G.carSedan;
        if (!prefab) { Debug.LogWarning("[CAR] no model for " + t); prefab = t >= CarType.Pickup ? G.carSuv : G.carSedan; }
        // Blender models face -Z after import: flip them into a +Z-facing root
        var model = Instantiate(prefab, Vector3.zero, Quaternion.Euler(0, 180, 0));
        var go = new GameObject(t + " car"); var kids = new List<Transform>();
        foreach (Transform ch in model.transform) kids.Add(ch);
        foreach (var ch in kids) ch.SetParent(go.transform, true);
        Destroy(model);
        var c = go.AddComponent<Car>(); c.type = t; c.police = t == CarType.Police || police; c.Setup(col); if (t == CarType.Roadster) c.thr = Thrusters.Add(c);
        go.transform.SetPositionAndRotation(pos + Vector3.up * .15f, Quaternion.Euler(0, yaw, 0));
        c.rb.position = go.transform.position; c.rb.rotation = go.transform.rotation;
        all.Add(c); return c;
    }

    int plateIdx = -1, trimIdx = -1;
    static Material Shared(string k, System.Func<Material> make) { if (!shared.TryGetValue(k, out var m)) shared[k] = m = make(); return m; }
    // parts every vehicle shares (also used by the helicopters)
    public static Material Common(string n)
    {
        switch (n.Replace(" (Instance)", ""))
        {
            case "Glass": return Shared("Glass", () => Mats.Glass(new Color(.02f, .03f, .036f, .8f)));
            case "Chrome": return Shared("Chrome", () => Mats.Lit(new Color(.95f, .95f, .96f), .94f, 1f));
            case "Rubber": return Shared("Rubber", () => Mats.Lit(new Color(.035f, .035f, .035f), .12f));
            case "Rim": return Shared("Rim", () => Mats.Lit(new Color(.72f, .73f, .76f), .78f, 1f));
            case "Interior": return Shared("Interior", () => Mats.Lit(new Color(.075f, .07f, .065f), .22f));
            case "Lens": return Shared("Lens", () => Mats.Glass(new Color(.86f, .88f, .9f, .14f)));
            case "Reflector": return Shared("Reflector", () => Mats.Lit(new Color(.86f, .87f, .9f), .93f, 1f));
            case "Headlight": return Shared("Head", () => Mats.Emissive(new Color(.92f, .92f, .94f), Color.black, .96f));
            case "Metal": return Shared("VehMetal", () => Mats.Lit(new Color(.56f, .56f, .57f), .62f, 1f));
            case "DarkMetal": return Shared("VehDark", () => Mats.Lit(new Color(.16f, .16f, .165f), .52f, .85f));
            case "Camo1": return Shared("Camo1", () => Mats.Lit(new Color(.527f, .425f, .303f), .24f));
            case "Camo2": return Shared("Camo2", () => Mats.Lit(new Color(.349f, .349f, .26f), .24f));
            default: return Shared("Trim", () => Mats.Lit(new Color(.035f, .035f, .04f), .38f, .1f));
        }
    }
    Material MapMat(string n)
    {
        n = n.Replace(" (Instance)", "");
        switch (n)
        {
            case "Paint" when Military: return Shared("MilPaint", () => Mats.Lit(new Color(.735f, .64f, .485f), .26f));
            case "Paint2" when Military: return Shared("MilPaint2", () => Mats.Lit(new Color(.60f, .51f, .375f), .24f));
            case "Rim" when Military: return Shared("MilRim", () => Mats.Lit(new Color(.60f, .51f, .375f), .28f));
            case "Camo1": return Shared("Camo1", () => Mats.Lit(new Color(.527f, .425f, .303f), .24f));
            case "Camo2": return Shared("Camo2", () => Mats.Lit(new Color(.349f, .349f, .26f), .24f));
            case "Metal": return Shared("VehMetal", () => Mats.Lit(new Color(.56f, .56f, .57f), .62f, 1f));
            case "DarkMetal": return Shared("VehDark", () => Mats.Lit(new Color(.16f, .16f, .165f), .52f, .85f));
            case "Paint": return paintMat ??= Mats.Paint(paint);
            case "Paint2" when type == CarType.Ambulance: return Shared("AmbulanceStripe", () => Mats.Paint(new Color(.05f, .14f, .46f)));
            case "Paint2": return Shared("Paint2", () => Mats.Paint(new Color(.93f, .93f, .93f)));
            case "Glass": return Shared("Glass", () => Mats.Glass(new Color(.02f, .03f, .036f, .74f)));
            case "GlassClear": return Shared("GlassClear", () => Mats.Glass(new Color(.05f, .065f, .065f, .30f)));
            case "Leather": { if (trimIdx < 0) trimIdx = Random.value < .55f ? 0 : Random.value < .5f ? 1 : type == CarType.Sport ? 3 : 2; int li = trimIdx; return Shared("Leather" + li, () => Mats.Lit(li == 0 ? new Color(.16f, .15f, .145f) : li == 1 ? new Color(.46f, .33f, .22f) : li == 2 ? new Color(.52f, .48f, .42f) : new Color(.40f, .06f, .05f), .44f)); }
            case "Fabric": return Shared("SeatFabric", () => Mats.Lit(new Color(.19f, .19f, .20f), .08f));
            case "Screen": return Shared("DashScreen", () => Mats.Emissive(new Color(.02f, .03f, .04f), new Color(.16f, .34f, .55f), .92f));
            case "Carbon": return Shared("Carbon", () => Mats.Lit(new Color(.13f, .13f, .14f), .86f, .35f));
            case "Mesh": return Shared("GrilleMesh", () => Mats.Lit(new Color(.10f, .10f, .105f), .46f, .5f));
            case "Chrome": return Shared("Chrome", () => Mats.Lit(new Color(.95f, .95f, .96f), .94f, 1f));
            case "Trim": return Shared("Trim", () => Mats.Lit(new Color(.035f, .035f, .04f), .38f, .1f));
            case "Rubber": return Shared("Rubber", () => Mats.Lit(new Color(.035f, .035f, .035f), .12f));
            case "Rim": return Shared("Rim", () => Mats.Lit(new Color(.72f, .73f, .76f), .78f, 1f));
            case "Headlight": return headMat = Shared("Head", () => Mats.Emissive(new Color(.92f, .92f, .94f), Color.black, .96f));
            case "Taillight": return tailMat ??= Mats.Emissive(new Color(.45f, .02f, .02f), Color.black, .9f);
            case "Signal": return Shared("Signal", () => Mats.Emissive(new Color(1f, .5f, .05f), new Color(.35f, .14f, 0), .9f));
            case "Interior": return Shared("Interior", () => Mats.Lit(new Color(.075f, .07f, .065f), .22f));
            case "Plate": { if (plateIdx < 0) plateIdx = Random.Range(0, 8); int pi = plateIdx; return Shared("Plate" + pi, () => Mats.Plate(pi)); }
            case "Nozzle": return Shared("Nozzle", () => Mats.Lit(new Color(.40f, .35f, .33f), .74f, 1f));
            case "Gold": return Shared("GoldStrap", () => Mats.Lit(new Color(.83f, .62f, .24f), .82f, 1f));
            case "Caliper": return Shared("Caliper", () => Mats.Lit(new Color(.78f, .07f, .04f), .65f, .3f));
            case "Lens": return Shared("Lens", () => Mats.Glass(new Color(.86f, .88f, .9f, .14f)));
            case "Reflector": return Shared("Reflector", () => Mats.Lit(new Color(.86f, .87f, .9f), .93f, 1f));
            case "DRL": return Shared("DRL", () => Mats.Emissive(new Color(.95f, .96f, 1f), new Color(2.6f, 2.7f, 3f), .9f));
            case "Disc": return Shared("Disc", () => Mats.Lit(new Color(.34f, .34f, .35f), .55f, 1f));
            case "SirenRed": return sirenRMat ??= Mats.Emissive(new Color(.5f, 0, 0), Color.black, .8f);
            case "SirenBlue": return sirenBMat ??= Mats.Emissive(new Color(0, .1f, .6f), Color.black, .8f);
            case "TaxiSign": return Shared("Taxi", () => Mats.Emissive(new Color(1f, .85f, .3f), new Color(1.6f, 1.25f, .3f), .5f));
            default: return Shared("Trim", () => Mats.Lit(new Color(.035f, .035f, .04f), .38f, .1f));
        }
    }

    void Setup(Color col)
    {
        Game.SetLayer(gameObject, Game.LCar); phase = Random.value * 10; uid = nextUid++;
        paint = col;
        switch (type)
        {
            case CarType.Sport: hull = 230; mass = 1420; maxSpeed = 92; mu = 1.42f; steerMax = 33; springK = 46000; damper = 4600; cgH = .44f; awd = true; rearBias = .66f; torquePk = 720; redline = 8200; finalDrive = 3.9f; ratios = new[] { 3.1f, 2.1f, 1.55f, 1.18f, .94f, .76f, .62f }; brakeT = 6800; cdA = .66f; clA = .26f; kp = .085f; ap = .115f; tcs = .55f; break;
            case CarType.Roadster: hull = 340; mass = 1880; maxSpeed = 118; mu = 1.58f; steerMax = 34; springK = 56000; damper = 5700; cgH = .38f; awd = true; rearBias = .55f; electric = true; torquePk = 1720; redline = 19000; finalDrive = 6.2f; ratios = new[] { 1f }; brakeT = 8400; cdA = .56f; clA = .30f; kp = .085f; ap = .112f; tcs = .85f; break;
            case CarType.Ambulance: hull = 420; mass = 4300; maxSpeed = 46; mu = .98f; steerMax = 35; springK = 88000; damper = 10500; cgH = .82f; rearBias = 1; torquePk = 900; redline = 4600; finalDrive = 4.1f; brakeT = 12500; cdA = 2.0f; clA = 0; break;
            case CarType.FireTruck: hull = 900; mass = 13500; maxSpeed = 36; mu = .92f; steerMax = 36; springK = 270000; damper = 32000; cgH = 1.05f; rearBias = 1; torquePk = 2100; redline = 2900; finalDrive = 6.0f; brakeT = 36000; cdA = 4.2f; clA = 0; break;
            case CarType.Suv: hull = 360; mass = 2050; maxSpeed = 58; mu = 1.0f; steerMax = 35; springK = 44000; damper = 5200; cgH = .62f; awd = true; rearBias = .5f; torquePk = 440; redline = 6000; finalDrive = 3.5f; brakeT = 6200; cdA = .95f; clA = .04f; break;
            case CarType.Pickup: mass = 2350; maxSpeed = 54; mu = .95f; steerMax = 35; springK = 48000; damper = 5600; cgH = .62f; hull = 350; torquePk = 560; redline = 5600; finalDrive = 3.4f; brakeT = 6600; cdA = 1.15f; clA = 0; break;
            case CarType.Truck: mass = 6400; maxSpeed = 30; mu = .9f; steerMax = 32; springK = 150000; damper = 17000; cgH = .95f; awd = true; rearBias = .5f; hull = 800; torquePk = 1250; redline = 3200; finalDrive = 6.2f; brakeT = 19000; cdA = 2.6f; clA = 0; break;
            case CarType.Tank: mass = 22000; maxSpeed = 17; mu = 1.3f; steerMax = 0; springK = 400000; damper = 52000; cgH = .75f; awd = true; rearBias = .5f; hull = 2600; tracked = true; wheelR = .5f; torquePk = 5200; redline = 3000; finalDrive = 7.5f; brakeT = 70000; cdA = 4; clA = 0; kp = .12f; ap = .2f; break;
            case CarType.Police: hull = 320; mass = 1720; maxSpeed = 70; mu = 1.2f; steerMax = 35; springK = 41000; damper = 4600; cgH = .50f; awd = true; rearBias = .6f; torquePk = 560; redline = 6600; finalDrive = 3.5f; brakeT = 6200; cdA = .74f; clA = .08f; break;
            default: mass = 1520; maxSpeed = 62; mu = 1.06f; steerMax = 36; springK = 33000; damper = 3900; cgH = .52f; rearBias = 0; torquePk = 330; redline = 6400; finalDrive = 3.8f; brakeT = 5000; cdA = .66f; clA = .04f; break;
        }
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            var ms = r.sharedMaterials;
            bool wind = r.name == "Glass_Windshield"; for (int i = 0; i < ms.Length; i++) ms[i] = MapMat(wind && ms[i] && ms[i].name.StartsWith("Glass") ? "GlassClear" : ms[i] ? ms[i].name : "");
            r.sharedMaterials = ms; r.shadowCastingMode = ShadowCastingMode.On;
        }
        var near = new List<Renderer>(); var far = new List<Renderer>();
        foreach (var r in GetComponentsInChildren<MeshRenderer>()) (r.name.EndsWith("_L1") ? far : near).Add(r);
        if (far.Count > 0)
        {
            var lg = gameObject.AddComponent<LODGroup>();
            int tri = 0; foreach (var r in near) { var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) for (int q = 0; q < mf.sharedMesh.subMeshCount; q++) tri += (int)mf.sharedMesh.GetIndexCount(q) / 3; }
            lg.SetLODs(new[] { new LOD(tri > 60000 ? .24f : .11f, near.ToArray()), new LOD(.006f, far.ToArray()) });
            lg.RecalculateBounds();
        }
        seat = HumanBody.Find(transform, "Seat");
        turret = HumanBody.Find(transform, "Turret"); barrel = HumanBody.Find(transform, "Barrel"); muzzleT = HumanBody.Find(transform, "Muzzle"); mgT = HumanBody.Find(transform, "MGMuzzle"); gunMount = HumanBody.Find(transform, "GunMount");
        if (!turret) turret = gunMount; if (turret) turretRot0 = turret.localRotation; if (barrel) barrelRot0 = barrel.localRotation;
        string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
        for (int i = 0; i < 4; i++)
        {
            var w = transform.Find(names[i]); W[i].t = w; W[i].front = i < 2;
            if (w) { W[i].rest = w.localPosition; W[i].rot0 = w.localRotation; var mf = w.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) wheelR = W[i].r = mf.sharedMesh.bounds.extents.y; }
        }
        var bb = new Bounds(Vector3.zero, new Vector3(1.9f, 1.4f, 4.6f)); bool first = true;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            string pn = mf.name; if (!mf.sharedMesh || pn.StartsWith("Wheel") || pn.EndsWith("_L1") || pn.Contains("Track") || pn == "Barrel" || pn == "Turret" || pn == "GunMount" || pn == "Antenna" || (Military && pn != "Body" && pn != "Hull")) continue; var mb = mf.sharedMesh.bounds; var rel = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int k = 0; k < 8; k++) { var p = rel.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))); if (first) { bb = new Bounds(p, Vector3.zero); first = false; } else bb.Encapsulate(p); }
        }
        // mirrors and aerials do not count towards the collision box
        var bodyT = transform.Find("Body"); var bodyF = bodyT ? bodyT.GetComponent<MeshFilter>() : null; if (bodyF && bodyF.sharedMesh && HumanBody.Find(transform, "Door_FL")) { var rel = transform.worldToLocalMatrix * bodyT.localToWorldMatrix; var mb = bodyF.sharedMesh.bounds; float w = 0; for (int k = 0; k < 8; k++) w = Mathf.Max(w, Mathf.Abs(rel.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))).x)); if (w > .6f) { var e = bb.extents; e.x = w; bb.extents = e; bb.center = new Vector3(0, bb.center.y, bb.center.z); } }
        halfLength = bb.extents.z; halfWidth = bb.extents.x;
        if (tracked) for (int i = 0; i < 4; i++) W[i].rest = new Vector3((i % 2 == 0 ? -1 : 1) * Mathf.Max(1f, halfWidth - .35f), .5f, (i < 2 ? 1 : -1) * halfLength * .58f);
        for (int i = 0; i < 4; i++) if (W[i].r <= 0) W[i].r = wheelR;
        if (!carPhys) carPhys = new PhysicsMaterial("car") { dynamicFriction = .15f, staticFriction = .2f, bounciness = .05f, frictionCombine = PhysicsMaterialCombine.Minimum };
        box = gameObject.AddComponent<BoxCollider>();
        float bottom = wheelR * .9f, top = bb.max.y - .1f;
        box.center = new Vector3(bb.center.x, (bottom + top) / 2, bb.center.z); box.size = new Vector3(bb.size.x * .96f, top - bottom, bb.size.z * .97f);
        box.sharedMaterial = carPhys; boxC0 = box.center; boxS0 = box.size;
        rb = gameObject.AddComponent<Rigidbody>(); rb.mass = mass; rb.linearDamping = .01f; rb.angularDamping = .12f;
        rb.interpolation = RigidbodyInterpolation.Interpolate; rb.centerOfMass = new Vector3(0, cgH, .05f); rb.maxAngularVelocity = 9; { float lx = halfWidth * 2, ly = 1.25f, lz = halfLength * 2; rb.inertiaTensorRotation = Quaternion.identity; rb.inertiaTensor = new Vector3(mass * (ly * ly + lz * lz), mass * (lx * lx + lz * lz), mass * (lx * lx + ly * ly)) / 12f * 1.05f; } if (tracked) rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        dmg = gameObject.AddComponent<CarDamage>(); dmg.Init(this);
        heads = new Light[2];
        for (int i = 0; i < 2; i++)
        {
            var lg = new GameObject("Headlight"); lg.transform.SetParent(transform, false);
            lg.transform.localPosition = new Vector3((i == 0 ? -1 : 1) * halfWidth * .62f, .72f, bb.max.z - .05f); lg.transform.localRotation = Quaternion.Euler(4.5f, 0, 0);
            var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.range = 55; l.spotAngle = 62; l.innerSpotAngle = 16; l.intensity = 0; l.color = new Color(1f, .95f, .85f); l.shadows = LightShadows.None; l.enabled = false;
            heads[i] = l;
        }
        if (police && type < CarType.Truck || Emergency)
        {
            var sg = new GameObject("Siren Light"); sg.transform.SetParent(transform, false); sg.transform.localPosition = new Vector3(0, 1.75f, -.3f);
            sirenLight = sg.AddComponent<Light>(); sirenLight.type = LightType.Point; sirenLight.range = 22; sirenLight.intensity = 0; sirenLight.shadows = LightShadows.None;
        }
    }

    public void SetPaint(Color c) { paint = c; if (paintMat) Mats.SetColor(paintMat, c); }
    public void SetDisplay(bool on) { display = on; rb.isKinematic = on; }

    CarAudio sound; public void SetPlayerAudio(bool on) { if (fly) on = false; if (on && !sound) sound = CarAudio.On(this); if (!on && sound) { sound.Off(); sound = null; } }
    public bool OnSand => W[2].grounded && W[2].surface == 1 || W[3].grounded && W[3].surface == 1;
    public void SetSiren(bool on)
    {
        siren = on;
        if (on && !sirenSrc) { sirenSrc = gameObject.AddComponent<AudioSource>(); sirenSrc.clip = Sfx.Siren; sirenSrc.loop = true; sirenSrc.spatialBlend = 1; sirenSrc.minDistance = 12; sirenSrc.maxDistance = 260; sirenSrc.rolloffMode = AudioRolloffMode.Linear; sirenSrc.volume = .55f; sirenSrc.dopplerLevel = .6f; sirenSrc.Play(); }
        if (!on && sirenSrc) { Destroy(sirenSrc); sirenSrc = null; }
    }

    public void QuietSiren() { if (sirenSrc) { Destroy(sirenSrc); sirenSrc = null; } }

    public void SetDriver(HumanBody h) { driver = h; if (h) Seat(h, seat ? seat.localPosition : new Vector3(-.38f, .6f, -.3f)); }
    // sits somebody down at a point in the car (its own space)
    public void Seat(HumanBody h, Vector3 sp)
    {
        h.transform.SetParent(transform, false);
        var lean = Quaternion.Euler(Low ? -14 : type < CarType.Pickup ? -4 : 0, 0, 0); h.transform.localRotation = lean; h.transform.localPosition = sp - lean * new Vector3(0, h.hipHeight, 0) + Vector3.down * (Low ? .03f : 0);      // low cars are driven lying back
        h.Play("Sit", 0f); h.SetShadows(false);
    }

    // Peak at slip 1, falling to 70 % when the tyre slides: the shape every real tyre has (Pacejka's "magic formula").
    static float MF(float x) => Mathf.Sin(1.5f * Mathf.Atan(1.732f * x));
    float Torque(float rpm) { float x = rpm / redline; if (x > 1.03f) return 0; if (electric) { float b = redline * .28f; return rpm < b ? torquePk : torquePk * b / rpm; } return torquePk * (x < .16f ? Mathf.Lerp(.45f, .66f, x / .16f) : x < .36f ? Mathf.Lerp(.66f, .9f, (x - .16f) / .2f) : x < .62f ? Mathf.Lerp(.9f, 1f, (x - .36f) / .26f) : x < .84f ? Mathf.Lerp(1f, .95f, (x - .62f) / .22f) : Mathf.Lerp(.95f, .74f, (x - .84f) / .19f)); }

    void FixedUpdate() { double q = Time.realtimeSinceStartupAsDouble; Step(); Game.tCar += Time.realtimeSinceStartupAsDouble - q; }
    void Step()
    {
        if (display || rb.isKinematic || sinkT >= 0) return; if (Remote) { preVel = rb.linearVelocity; preAng = rb.angularVelocity; return; }
        if (fly && fly.Step(Time.fixedDeltaTime)) { preVel = rb.linearVelocity; preAng = rb.angularVelocity; return; }
        if (dead) { throttle = 0; handbrake = true; }
        preVel = rb.linearVelocity; preAng = rb.angularVelocity; float dt = Time.fixedDeltaTime; Vector3 up = transform.up, fwdB = transform.forward, vel = rb.linearVelocity; float spd = Speed, aspd = Mathf.Abs(spd), vmag = vel.magnitude;
        // steering: less lock at speed, and the wheels follow the direction of travel a little when the tail steps out
        float lockDeg = steerMax * Mathf.Lerp(1f, .2f, Mathf.Clamp01(aspd / 42f)), want = steer * lockDeg;
        if (playerDriven && spd > 6 && !tracked) { float beta = Mathf.Atan2(Vector3.Dot(vel, transform.right), Mathf.Max(3, Vector3.Dot(vel, fwdB))) * Mathf.Rad2Deg; if (Mathf.Abs(beta) > 2.5f) want += Mathf.Clamp(beta, -32, 32) * .55f; want = Mathf.Clamp(want, -steerMax, steerMax); }
        steerDeg = Mathf.MoveTowards(steerDeg, want, (playerDriven ? 190 : 170) * dt);
        // pedals
        float gas = 0, brake = 0; bool reverse = gearN < 0;
        if (throttle > .01f) { if (spd < -1f) brake = throttle; else { gas = throttle; reverse = false; } }
        else if (throttle < -.01f) { if (spd > 1f) brake = -throttle; else { gas = -throttle * .7f; reverse = true; } }
        if (brakeHold) { brake = 1; gas = 0; } if (offT > 0) { offT -= dt; gas = 0; }      // no power
        engineLag = Mathf.MoveTowards(engineLag, gas, dt * (gas > engineLag ? 5.5f : 9f));
        // suspension
        float pre = mass * 9.81f * .25f - springK * SUSP * .45f; int grounded = 0, driven = 0; float wSum = 0; float antiRoll = springK * .32f;
        for (int i = 0; i < 4; i++)
        {
            Vector3 origin = transform.TransformPoint(W[i].rest + Vector3.up * SUSP * .55f); W[i].lastComp = W[i].comp; float len = SUSP + W[i].r, rl = W[i].flat ? len - W[i].r * .28f : len;
            if (Physics.Raycast(origin, -up, out RaycastHit hit, rl, Game.GroundMask, QueryTriggerInteraction.Ignore)) { bool was = W[i].grounded; W[i].grounded = true; float raw = rl - hit.distance; if (was && !tracked) { float expect = W[i].lastComp + Mathf.Max(0, -Vector3.Dot(rb.GetPointVelocity(origin), up)) * dt; raw = Mathf.Min(raw, expect + (1.5f + vmag * .11f) * dt); } W[i].comp = raw; W[i].contact = hit.point; W[i].normal = hit.normal; W[i].surface = World.Sand(hit.collider, hit.point) ? 1 : 0; grounded++; }
            else { W[i].grounded = false; W[i].comp = 0; }
            W[i].offset = W[i].comp - SUSP * .45f - (W[i].flat ? wheelR * .2f : 0); bool dr = awd || (rearBias > .5f) != W[i].front; if (dr) { driven++; wSum += W[i].w; }
        }
        float wAvg = driven > 0 ? wSum / driven : 0;
        // engine and gearbox
        if (shiftT > 0) shiftT -= dt; if (reverse) gearN = -1; else if (gearN < 1) gearN = 1;
        float ratio = (gearN < 0 ? -3.3f : ratios[gearN - 1]) * finalDrive, rpmW = Mathf.Abs(wAvg * ratio) * 9.549f, launch = 900 + engineLag * redline * .30f; if (electric) engineRpm = rpmW; else engineRpm = Mathf.Lerp(engineRpm, Mathf.Clamp(Mathf.Max(rpmW, Mathf.Lerp(850, launch, Mathf.Clamp01(1 - rpmW / Mathf.Max(1, launch)))), 800, redline * 1.04f), 1 - Mathf.Exp(-dt * 18));
        if (gearN > 0 && shiftT <= 0)
        {
            float upAt = redline * Mathf.Lerp(.50f, .95f, engineLag), dnAt = redline * Mathf.Lerp(.20f, .46f, engineLag);
            if (rpmW > upAt && gearN < ratios.Length && grounded > 1 && Mathf.Abs(wAvg * wheelR) < vmag * 1.4f + 4) { gearN++; shiftT = .22f; } else if (gearN > 1 && rpmW < dnAt) { gearN--; shiftT = .16f; }
        }
        float tq = shiftT > .06f ? 0 : Torque(engineRpm) * engineLag; float wheelTq = tq * ratio * .9f; if (engineLag < .03f && !brakeHold) wheelTq -= Mathf.Sign(wAvg) * torquePk * .075f * Mathf.Clamp01(rpmW / 1800f) * Mathf.Abs(ratio);
        if (vmag > maxSpeed && Mathf.Sign(wheelTq) == Mathf.Sign(spd)) wheelTq *= Mathf.Clamp01(1 - (vmag - maxSpeed) * .25f);
        slip = 0; float fzStatic = mass * 9.81f * .25f, share = mass * .25f / dt; int steps = 0;
        for (int i = 0; i < 4; i++)
        {
            bool dr = awd || (rearBias > .5f) != W[i].front; float T = 0; if (dr) { T = wheelTq / driven; if (awd) T *= W[i].front ? (1 - rearBias) * 2 : rearBias * 2; T -= Mathf.Clamp((W[i].w - wAvg) * 38f, -700, 700); }
            float Iw = wheelR * wheelR * (tracked ? 120 : 11) + (dr ? .22f * ratio * ratio / driven : 0); float bt = brakeT * brake * (W[i].front ? .62f : .38f) + (handbrake && !W[i].front ? brakeT * .8f : 0);
            W[i].skid = 0; W[i].kappa = 0;
            if (!W[i].grounded) { W[i].load = 0; W[i].w += T / Iw * dt; W[i].w = Mathf.MoveTowards(W[i].w, 0, (bt / Iw + .4f) * dt); W[i].w = Mathf.Clamp(W[i].w, -260, 260); W[i].spin += W[i].w * Mathf.Rad2Deg * dt; continue; }
            float cv = (W[i].comp - W[i].lastComp) / dt, stop = Mathf.Max(0, W[i].comp - SUSP * .82f); float susp = W[i].comp * springK + pre + stop * springK * 5f + cv * (cv > 0 ? damper * .8f : damper * 1.2f) + (W[i].comp - W[i ^ 1].comp) * antiRoll; susp = Mathf.Clamp(susp, 0, mass * 9.81f * 2.6f); W[i].load = susp;
            rb.AddForceAtPosition(W[i].normal * susp, W[i].contact);
            Quaternion sq = W[i].front ? Quaternion.AngleAxis(steerDeg, up) : Quaternion.identity; Vector3 fwd = Vector3.ProjectOnPlane(sq * fwdB, W[i].normal).normalized, right = Vector3.Cross(W[i].normal, fwd); Vector3 pv = tracked ? vel : rb.GetPointVelocity(W[i].contact); float vx = Vector3.Dot(pv, fwd), vy = Vector3.Dot(pv, right);
            // load sensitivity, surface, flat tyre
            float m = mu * grip * (1 - .09f * Mathf.Clamp(susp / fzStatic - 1, -1, 2)) * (W[i].surface == 1 ? .66f : 1) * (W[i].flat ? .55f : 1), Fmax = m * susp, vr = Mathf.Max(Mathf.Abs(vx), 3f);
            float kap = (W[i].w * wheelR - vx) / vr;
            // ABS and traction control work on the torque
            if (bt > 0 && !handbrake && Mathf.Abs(vx) > 2.5f && kap * Mathf.Sign(vx) < -.13f) bt *= .25f; if (dr && tcs > 0 && T * vx >= 0 && kap * Mathf.Sign(T) > kp * 1.5f && vmag > 1) T *= Mathf.Lerp(1, Mathf.Clamp01(1 - (Mathf.Abs(kap) - kp * 1.5f) * 4), tcs);
            float sx = kap / kp, sy = (vy / vr) / ap, sn = Mathf.Sqrt(sx * sx + sy * sy), F = sn > 1e-4f ? Fmax * MF(sn) / sn : 0, Fx = F * sx, Fy = -F * sy;
            // wheel speed, integrated implicitly so stiff tyres stay stable
            float dF = Fmax * 2.598f / kp * wheelR / vr * Mathf.Clamp01(1.4f - sn * .55f); float wNew = (W[i].w * (Iw + dt * dF * wheelR) + dt * (T - Fx * wheelR)) / (Iw + dt * dF * wheelR); float bmax = bt / Iw * dt; wNew = bt > 0 ? Mathf.MoveTowards(wNew, 0, bmax * Iw / (Iw + dt * dF * wheelR) * 1.0f + (Mathf.Abs(vx) < 1.2f ? 50 : 0)) : wNew; W[i].w = Mathf.Clamp(wNew, -300, 300);
            kap = (W[i].w * wheelR - vx) / vr; sx = kap / kp; sn = Mathf.Sqrt(sx * sx + sy * sy); F = sn > 1e-4f ? Fmax * MF(sn) / sn : 0; Fx = F * sx; Fy = -F * sy; W[i].kappa = kap;
            // nearly standing: static friction instead of slip
            if (vmag < 1.6f) { float cap = share * .42f; if (gas < .02f) Fx = Mathf.Clamp(-vx * cap * .6f, -Fmax, Fmax) * (bt > 0 || handbrake && !W[i].front ? 1 : .25f); Fy = Mathf.Clamp(-vy * cap, -Fmax, Fmax); }
            Fx = Mathf.Clamp(Fx, -Fmax, Fmax); float roll = -Mathf.Clamp(vx, -1, 1) * susp * (W[i].surface == 1 ? .075f : W[i].flat ? .06f : .013f) * (1 + Mathf.Abs(vx) * .01f); rb.AddForceAtPosition(fwd * (Fx + roll) + right * Fy, W[i].contact + up * (tracked ? .5f : .06f));
            if (!tracked && vmag > 3f) W[i].skid = Mathf.Clamp01((sn - 1.25f) * .45f); if (!W[i].front) slip = Mathf.Max(slip, Mathf.Max(0, sn - .9f) * 3.2f); W[i].spin += W[i].w * Mathf.Rad2Deg * dt; steps++;
        }
        // air
        rb.AddForce(-vel * vmag * .61f * cdA); if (grounded > 0) rb.AddForce(-up * Mathf.Min(vmag * vmag * .61f * clA * 10f, mass * 6)); else rb.angularVelocity *= 1 - dt * .4f;
        if (tracked && grounded > 1) { float wantYaw = steer * .95f * (spd < -.8f ? -1 : 1), curYaw = Vector3.Dot(rb.angularVelocity, up); rb.AddTorque(up * (wantYaw - curYaw) * 5.5f, ForceMode.Acceleration); }
        // stability control: brakes the spin when the car slides further than the driver asked for
        else if (grounded > 2 && aspd > 8 && !handbrake) { float beta = Mathf.Atan2(Vector3.Dot(vel, transform.right), Mathf.Abs(spd)), ex = Mathf.Abs(beta) - .16f; if (ex > 0) rb.AddTorque(up * (Mathf.Sign(beta) * ex * (playerDriven ? 3.2f : 7f) - Vector3.Dot(rb.angularVelocity, up) * (playerDriven ? .5f : 1.4f)), ForceMode.Acceleration); }
        gear = Mathf.Max(1, gearN); rpm01 = Mathf.Lerp(rpm01, Mathf.Clamp01((engineRpm - 700) / (redline - 700)), .4f);
    }

    void Update()
    {
        UpdateDamage(Time.deltaTime); CheckLake(Time.deltaTime);
        for (int i = 0; i < 4; i++)
        {
            if (!W[i].t) continue;
            W[i].t.localPosition = W[i].rest + Vector3.up * Mathf.Lerp(W[i].t.localPosition.y - W[i].rest.y, W[i].offset, .5f);
            W[i].t.localRotation = Quaternion.Euler(0, W[i].front ? steerDeg : 0, 0) * Quaternion.Euler(W[i].spin, 0, 0) * W[i].rot0;
        }
        // tyre marks and smoke
        if (!display && !tracked && Game.I && Game.I.cam && (Game.I.cam.transform.position - transform.position).sqrMagnitude < 90 * 90)
            for (int i = 0; i < 4; i++)
            {
                bool on = W[i].grounded && W[i].skid > .06f && W[i].surface == 0; if (on) { Fx.Skid(uid * 4 + i, W[i].contact + W[i].normal * .034f, transform.right, .21f, W[i].skid); if (W[i].skid > .3f && Random.value < Time.deltaTime * 26) Fx.TyreSmoke(W[i].contact + Vector3.up * .1f, rb.linearVelocity, W[i].skid); } else Fx.SkidEnd(uid * 4 + i);
                if (W[i].grounded && W[i].surface == 1 && Mathf.Abs(Speed) > 6 && Random.value < Time.deltaTime * 10) Fx.Dust(W[i].contact + Vector3.up * .15f, rb.linearVelocity * .08f + Vector3.up * .5f, Random.Range(.6f, 1.2f), .28f);
            }
        float night = Game.I ? Game.I.night : 0;
        bool braking = (throttle < -.05f && Speed > 1) || brakeHold || handbrake;
        if (tailMat) Mats.SetEmission(tailMat, braking ? new Color(5f, .12f, .08f) : new Color(1.1f, .03f, .02f) * night);
        lightT -= Time.deltaTime;
        if (lightT <= 0)
        {
            lightT = .4f; var cam = Game.I ? Game.I.cam : null;
            bool on = !dead && offT <= 0 && sinkT < 0 && night > .25f && cam && (cam.transform.position - transform.position).sqrMagnitude < 130 * 130 && (playerDriven || ai || net && net.lit);
            int hi = 0; foreach (var l in heads) { bool hon = on && !(dmg && dmg.lightOut[hi]); hi++; if (!hon) { l.enabled = false; continue; } l.enabled = on; l.intensity = on ? (playerDriven ? 46f : 28f) * night : 0; l.range = playerDriven ? 70 : 45; }
        }
        if (police || Emergency)
        {
            bool a = siren && Mathf.Repeat(Time.time * 3.2f, 1f) < .5f;
            if (sirenRMat) Mats.SetEmission(sirenRMat, siren && a ? new Color(9, 0, 0) : Color.black);
            if (sirenBMat) Mats.SetEmission(sirenBMat, siren && !a ? new Color(0, .5f, 9) : Color.black);
            if (sirenLight) { sirenLight.intensity = siren ? Mathf.Lerp(2.2f, 24, night) : 0; sirenLight.color = a ? new Color(1, .1f, .1f) : new Color(.1f, .3f, 1); }
        }
        // self-righting after a rollover
        if (!display && !dead && !Remote && Vector3.Dot(transform.up, Vector3.up) < .35f && rb.linearVelocity.magnitude < 2.5f) { flipT += Time.deltaTime; if (flipT > 2.5f) Unflip(); }
        else flipT = 0;
    }
    public void Unflip()
    {
        flipT = 0; var e = transform.eulerAngles; transform.SetPositionAndRotation(transform.position + Vector3.up * 1.2f, Quaternion.Euler(0, e.y, 0));
        rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
    }

    void OnCollisionStay(Collision c) { if (tracked && !dead && Mathf.Abs(throttle) > .1f && Props.Is(c.collider)) Props.Hit(c.collider, transform.forward * (throttle > 0 ? 2.5f : -2.5f), c.contactCount > 0 ? c.GetContact(0).point : transform.position, box, mass, true); }
    public static System.Action<Car, Collision> bump;
    void OnCollisionEnter(Collision c)
    {
        bump?.Invoke(this, c);
        float imp = c.relativeVelocity.magnitude; var oc = c.rigidbody ? c.rigidbody.GetComponent<Car>() : null;
        if (Props.Is(c.collider)) { float lose = Props.Hit(c.collider, preVel, c.contactCount > 0 ? c.GetContact(0).point : transform.position, box, mass, tracked); if (lose >= 0) { rb.linearVelocity = preVel * (1 - lose); rb.angularVelocity = preAng; if (c.contactCount > 0) dmg.Hit(c.GetContact(0).point, c.GetContact(0).normal, preVel.magnitude * .45f + 2, tracked ? 0 : .5f, .3f); if (playerDriven && Game.I) { Game.I.rig.shake = Mathf.Max(Game.I.rig.shake, .18f); } return; } }
        if (oc && oc.tracked && !tracked && imp > 1.6f) Damage(hull * .36f, oc.playerDriven);      // run over by a tank
        if (imp > 2.6f && !tracked && c.contactCount > 0)
        {
            // crumple zone: the metal gives way, the collision box with it, and part of the speed carries on into the crush until it is used up
            Vector3 mid = Vector3.zero, n = Vector3.zero; int nc = c.contactCount; float span = 0; for (int i = 0; i < nc; i++) { var ct = c.GetContact(i); mid += ct.point; n += ct.normal; } mid /= nc; n.Normalize(); for (int i = 0; i < nc; i++) { var d0 = c.GetContact(i).point - mid; d0.y = 0; span = Mathf.Max(span, d0.magnitude * 2); }
            float vn = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n)), mk = oc ? Mathf.Clamp(oc.rb.mass / (rb.mass + oc.rb.mass) * 2, .4f, 1.7f) * .62f : c.rigidbody ? Mathf.Clamp01(c.rigidbody.mass / mass) * .8f : 1; if (Game.I && Game.I.player && Game.I.player.car == this) CrashOut.Check(this, preVel, n, vn * Mathf.Clamp01(mk)); if (n.y < .75f || vn > 7) { float give = dmg.Hit(mid, n, vn, mk, span); if (give > .004f) { Give(n, give); if (n.y < .6f) { var dv = preVel - rb.linearVelocity; rb.linearVelocity += dv * .5f; rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, preAng, .35f); } } }
        }
        if (imp < 3.5f || Time.time - lastImpact < .25f) return;
        lastImpact = Time.time; float k = tracked ? .05f : type == CarType.Truck ? .35f : 1;
        Damage(hull * Mathf.Max(0, imp - 4) * .009f * k, playerDriven || (oc && oc.playerDriven));
        if (imp > 6 && c.contactCount > 0) { var ct = c.GetContact(0); Fx.Scrape(ct.point, ct.normal, imp); if (!playerDriven) Sfx.At(imp > 13 ? Sfx.CrashBig : imp > 6.5f ? Sfx.Crash : Sfx.CrashSmall, ct.point, Mathf.Clamp01(.25f + imp / 24f), Random.Range(.9f, 1.1f), 60 + imp * 8); }
        if (Game.I) Game.I.OnCarImpact(this, c, imp);
    }

    Vector3 preVel, preAng, boxC0, boxS0;
    void Give(Vector3 n, float d)
    {
        var l = transform.InverseTransformDirection(n); var c = box.center; var sz = box.size; if (Mathf.Abs(l.y) > .72f) { sz.y = Mathf.Max(boxS0.y - .24f, sz.y - d); c.y = boxC0.y - (boxS0.y - sz.y) / 2; }
        else if (Mathf.Abs(l.z) > Mathf.Abs(l.x) * .8f) { d = Mathf.Min(d, sz.z - boxS0.z + 1.15f); if (d <= 0) return; sz.z -= d; c.z += (l.z < 0 ? -1 : 1) * d / 2; } else { d = Mathf.Min(d, sz.x - boxS0.x + .5f); if (d <= 0) return; sz.x -= d; c.x += (l.x < 0 ? -1 : 1) * d / 2; }
        box.center = c; box.size = sz;
    }
    // ------------------------------------------------------------------ damage
    public bool dead, burning, tracked; public bool Military => type == CarType.Truck || type == CarType.Tank; public float hull = 260; public int crew;
    static int nextUid; int uid; [System.NonSerialized] public float phase; float burnT, smokeT, wreckT; bool byPl; AudioSource fireSrc; public bool driverDead;
    public Vector3 EnginePos => transform.TransformPoint(new Vector3(0, tracked ? 1.4f : .95f, halfLength * (tracked ? -.6f : .62f)));
    public void Bullet(float dmg, Vector3 at, bool byPlayer)
    {
        if (dead) return; if (Remote) { net.Bullet(dmg, at, byPlayer); return; } Damage(dmg * (tracked ? .02f : type == CarType.Truck ? .3f : .42f), byPlayer); this.dmg.BulletAt(at, (transform.position + Vector3.up * .7f - at).normalized);
        if (driver && !playerDriven && !driverDead && !tracked)
        {
            // rounds through the glass can hit the driver
            var l = transform.InverseTransformPoint(at); var sl = (seat ? transform.InverseTransformPoint(seat.position) : new Vector3(-.38f, .6f, -.3f)) + Vector3.up * .42f; var dl = l - sl;
            if (Mathf.Abs(dl.y) < .45f && dl.magnitude < 1.2f && Random.value < .012f * dmg) KillDriver(byPlayer, at);
        }
        if (ai && !driverDead && ai.mode == CarAI.Mode.Traffic) ai.Flee();
        if (byPlayer && Game.I) Game.I.OnCarShot(this);
    }
    public void TyreHit(Vector3 p) { for (int i = 0; i < 4; i++) if (W[i].t && !W[i].flat && !tracked && (W[i].t.position - p).sqrMagnitude < (wheelR + .12f) * (wheelR + .12f)) { W[i].flat = true; Sfx.At(Sfx.TireBurst, p, 1, Random.Range(.9f, 1.1f), 120); Sfx.At(Sfx.Hiss, p, .9f, 1, 60); Fx.Dust(p, transform.up * .5f, .4f, .4f); return; } }
    public void Blast(float power, bool byPlayer) { if (!dead && !(Online.Shield && (net || owned))) { if (!tracked) dmg.Blast(transform.position + Random.insideUnitSphere * 2, power); Damage(power * (tracked ? .6f : 1.1f), byPlayer); if (ai && ai.mode == CarAI.Mode.Traffic) ai.Flee(); } }
    public void Damage(float d, bool byPlayer)
    {
        if (dead || d <= 0 || net && net.remote || Online.Shield && (net || owned)) return; health -= d / hull * 100f; if (byPlayer) byPl = true;
        if (health <= 0 && !burning) { burning = true; burnT = health < -55 ? .05f : tracked ? 1.5f : Random.Range(2.6f, 5f); if (ai && !tracked) { if (ai.mode == CarAI.Mode.Traffic) ai.Flee(); } }
    }
    void KillDriver(bool byPlayer, Vector3 at)
    {
        driverDead = true; Fx.Blood(at, (driver.transform.position + Vector3.up * .6f - at).normalized, 1.2f, driver.Bone("head")); Sfx.At(Sfx.Flesh, at, .8f, 1, 50);
        bool cop = ai && ai.mode == CarAI.Mode.Police; if (ai) { Destroy(ai); ai = null; } throttle = Random.value < .4f ? .25f : 0; steer = Random.Range(-.4f, .4f); brakeHold = false; handbrake = false; rollT = 2.4f;
        driver.Slump(); if (Game.I) Game.I.OnDriverKilled(this, cop, byPlayer);
        if (crew > 1 && cop) { crew--; Game.I.Deploy(this); }
    }
    float rollT, lakeT, sinkT = -1; public bool Sinking => sinkT >= 0;
    // driven into a lake: the engine dies and it goes under
    void CheckLake(float dt)
    {
        if (display) return;
        if (sinkT >= 0)
        {
            sinkT += dt; rb.linearVelocity = new Vector3(rb.linearVelocity.x * (1 - dt * 1.4f), -Mathf.Min(1.1f, .25f + sinkT * .3f), rb.linearVelocity.z * (1 - dt * 1.4f)); rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, transform.right * .12f, dt * 2); if (Random.value < dt * 14) Fx.Wake(transform.position + new Vector3(Random.Range(-1.2f, 1.2f), .3f - transform.position.y, Random.Range(-1.5f, 1.5f)), Vector3.up * .4f);
            if (sinkT > 1.1f && playerDriven) { var p = Game.I.player; p.ExitCar(true); var q = transform.position; p.Teleport(new Vector3(q.x, .1f, q.z), transform.eulerAngles.y); } if (sinkT > 5 && !playerDriven) { all.Remove(this); Destroy(gameObject); } return;
        }
        lakeT -= dt; if (lakeT > 0) return; lakeT = .2f; if (transform.position.y > 1.3f || !World.Lake(transform.position)) return;
        sinkT = 0; Fx.Splash(transform.position, 3); Sfx.At(Sfx.Splash, transform.position, 1, .7f, 120); if (ai) { Destroy(ai); ai = null; } throttle = 0; box.enabled = false; rb.useGravity = false; SetSiren(false); health = Mathf.Min(health, 100); burning = false; owned = false; foreach (var l in heads) if (l) l.enabled = false;
        if (driver && !playerDriven) { var at = transform.position - transform.right * (halfWidth + .8f); Destroy(driver.gameObject); driver = null; }
    }
    void UpdateDamage(float dt)
    {
        if (rollT > 0) { rollT -= dt; if (rollT <= 0) { throttle = 0; handbrake = true; } }
        if (!dead && health < 48)
        {
            smokeT -= dt;
            if (smokeT <= 0) { bool bad = health < 24; smokeT = bad ? .075f : .17f; Fx.Smoke(EnginePos, Vector3.up * 1.3f + rb.linearVelocity * .35f, bad ? .75f : .45f, bad ? .12f : .55f, bad ? 2.6f : 1.6f); if (burning) { Fx.Fire(EnginePos + Random.insideUnitSphere * .35f, Vector3.up * .8f + rb.linearVelocity * .6f, .8f); Fx.Fire(EnginePos + Random.insideUnitSphere * .5f, Vector3.up * .6f + rb.linearVelocity * .6f, .6f); } }
        }
        if (burning && !dead) { if (!fireSrc) fireSrc = Sfx.Loop(gameObject, Sfx.FireLoop, .8f, 60); burnT -= dt; if (burnT <= 0) Explode(); }
        if (dead)
        {
            wreckT += dt; smokeT -= dt;
            if (wreckT < 26 && smokeT <= 0)
            {
                smokeT = .075f; float k = Mathf.Clamp01((26 - wreckT) / 10); var p = transform.TransformPoint(new Vector3(Random.Range(-.5f, .5f) * halfWidth, .9f, Random.Range(-.55f, .75f) * halfLength));
                Fx.Fire(p, Vector3.up * 1.1f, Random.Range(.7f, 1.5f) * (.4f + .6f * k)); if (Random.value < .5f) Fx.Smoke(p + Vector3.up, Vector3.up * 2.2f, 1.2f, .16f, 3.4f); if (Random.value < .12f) Fx.Light(p + Vector3.up * .6f, new Color(1, .55f, .22f), 14 * k, 14, .3f);
            }
            else if (wreckT >= 26 && fireSrc) { Destroy(fireSrc); fireSrc = null; }
            else if (wreckT >= 26 && wreckT < 60 && smokeT <= 0) { smokeT = .3f; Fx.Smoke(EnginePos, Vector3.up * 1.1f, .8f, .25f, 3f); }
        }
    }
    public float WreckAge => dead ? wreckT : 0;
    public void Explode()
    {
        if (dead) return; dead = true; burning = false; health = 0; var p = transform.position + Vector3.up * (tracked ? 1.4f : .8f); if (ai) { Destroy(ai); ai = null; }
        bool was = playerDriven, cop = police || Military; if (was) { playerDriven = false; Game.I.player.BlownOut(this); } else if (driver) { Destroy(driver.gameObject); driver = null; }
        throttle = 0; steer = 0; handbrake = true; brakeHold = false; display = false; rb.isKinematic = false; SetSiren(false); SetPlayerAudio(false);
        Combat.Explode(p, tracked ? 8.5f : 6.8f, tracked ? 340 : 270, byPl, this); Sfx.At(Sfx.Boom, p, .8f, .75f, 600);
        rb.AddForce(Vector3.up * mass * (tracked ? 1.2f : 6.2f) + Random.insideUnitSphere * mass, ForceMode.Impulse); rb.AddTorque(Random.insideUnitSphere * mass * (tracked ? .5f : 2.6f), ForceMode.Impulse);
        if (!fireSrc) fireSrc = Sfx.Loop(gameObject, Sfx.FireLoop, 1, 90);
        var burnt = Shared("Burnt", () => Mats.Lit(new Color(.20f, .175f, .155f), .16f)); var gone = Shared("NoGlass", () => { var g = Mats.Glass(new Color(0, 0, 0, 0)); g.SetFloat("_Smoothness", 0); g.SetFloat("_Metallic", 0); g.SetFloat("_SpecularHighlights", 0); return g; });
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) { string mn = ms[i] ? ms[i].name : ""; ms[i] = ms[i] && ms[i].renderQueue >= 3000 ? gone : burnt; }
            r.sharedMaterials = ms;
        }
        dmg.Wreck(); for (int i = 0; i < 4; i++) if (W[i].t && !tracked && Random.value < .35f) { var wt = W[i].t; var wg = Instantiate(wt.gameObject, wt.position, wt.rotation); var sc = wg.AddComponent<SphereCollider>(); sc.radius = wheelR; var wb = wg.AddComponent<Rigidbody>(); wb.mass = 22; wb.linearVelocity = Vector3.up * Random.Range(5f, 10f) + Random.insideUnitSphere * 6; wb.angularVelocity = transform.right * 20; wg.layer = Game.LRag; Destroy(wg, 40); wt.gameObject.SetActive(false); }
        foreach (var l in heads) if (l) l.enabled = false; if (sirenLight) sirenLight.enabled = false; sirenRMat = sirenBMat = tailMat = paintMat = null;
        if (turret && tracked) { var t = turret; t.SetParent(null, true); t.gameObject.layer = Game.LCar; var tb = t.gameObject.AddComponent<Rigidbody>(); tb.mass = 4000; tb.linearVelocity = Vector3.up * 9 + Random.insideUnitSphere * 3; tb.angularVelocity = Random.insideUnitSphere * 3; var bc = t.gameObject.AddComponent<BoxCollider>(); bc.size = new Vector3(2.6f, .9f, 3f); bc.center = Vector3.up * .4f; Destroy(t.gameObject, 60); turret = null; }
        if (Game.I) Game.I.OnCarDestroyed(this, cop, byPl, was);
    }
    public void Repair() { if (dead) return; dmg.Repair(); box.center = boxC0; box.size = boxS0; for (int i = 0; i < 4; i++) W[i].flat = false; health = 100; burning = false; if (fireSrc) { Destroy(fireSrc); fireSrc = null; } }

    // ------------------------------------------------------------------ tank gun and truck-mounted gun
    public Transform turret, barrel, muzzleT, mgT, gunMount; Quaternion turretRot0, barrelRot0; float tYaw, tPitch, cannonT, mgTime; public float CannonReady => Mathf.Clamp01(1 - cannonT / 3.2f);
    public Vector3 GunDir => barrel && muzzleT ? (muzzleT.position - barrel.position).normalized : transform.forward;
    public float AimGun(Vector3 target, float dt, float rate = 42)
    {
        if (!turret) return 180; var l = transform.InverseTransformPoint(target) - transform.InverseTransformPoint(barrel ? barrel.position : turret.position);
        float wy = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, wp = Mathf.Clamp(Mathf.Atan2(l.y, new Vector2(l.x, l.z).magnitude) * Mathf.Rad2Deg, -9, 22);
        tYaw = Mathf.MoveTowardsAngle(tYaw, wy, rate * dt); tPitch = Mathf.MoveTowards(tPitch, wp, 18 * dt); turret.localRotation = Quaternion.Euler(0, tYaw, 0) * turretRot0;
        if (barrel) { var tf = Quaternion.Euler(0, tYaw, 0) * Vector3.forward; var rt = transform.TransformDirection(Vector3.Cross(Vector3.up, tf)); barrel.localRotation = Quaternion.AngleAxis(-tPitch, barrel.parent.InverseTransformDirection(rt)) * barrelRot0; }
        return Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(tYaw, wy)), Mathf.Abs(tPitch - wp));
    }
    public bool FireCannon(bool byPlayer)
    {
        if (cannonT > 0 || !muzzleT || dead) return false; cannonT = 3.2f; var p = muzzleT.position; var d = GunDir; Fx.Muzzle(p, d, 4.5f); for (int i = 0; i < 10; i++) Fx.Smoke(p + d * i * .25f, d * (5 - i * .3f) + Random.insideUnitSphere, 1.1f, .6f, 1.6f); Fx.Light(p, new Color(1, .75f, .4f), 160, 40, .12f);
        Sfx.At(Sfx.ShotCannon, p, 1, Random.Range(.93f, 1.05f), 900); var r = Rocket.Launch(p + d * .4f, d, byPlayer, null, this, 190); r.smokey = false; r.radius = 7.5f; r.power = 460; rb.AddForceAtPosition(-d * mass * 1.1f, turret ? turret.position : p, ForceMode.Impulse);
        if (Game.I && Game.I.rig) Game.I.rig.shake = Mathf.Max(Game.I.rig.shake, Mathf.Clamp01(1.1f - Vector3.Distance(p, Game.I.cam.transform.position) / 70f)); if (byPlayer) Game.I.ShotHeard(p); return true;
    }
    public bool FireMG(bool byPlayer, Vector3 at, float spread = 1.4f)
    {
        if (mgTime > 0 || !mgT || dead) return false; mgTime = .095f; var p = mgT.position; Combat.Fire(Combat.Def(Gun.Rifle), p, (at - p).normalized, spread, byPlayer ? 1 : .3f, null, this, byPlayer); return true;
    }
    public bool GunTick(float every) { if (mgTime > 0) return false; mgTime = every; return true; }
    void LateUpdate() { if (cannonT > 0) cannonT -= Time.deltaTime; if (mgTime > 0) mgTime -= Time.deltaTime; }

    void OnDestroy() { all.Remove(this); }
}
