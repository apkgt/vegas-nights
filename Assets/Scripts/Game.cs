using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class Pickup { public Vector3 pos; public bool active; public float timer; public GameObject go; public int value; }

public partial class Game : MonoBehaviour
{
    public static Game I;
    public const int LCar = 8, LPed = 9, LPlayer = 10, LFx = 12, LRag = 13, LProp = 14, GroundMask = 1;
    public ComputeShader rays; [Header("Blender models")] public GameObject carRoadster, carAmbulance, carFireTruck, alienModel, ufoScout, ufoMother; public GameObject carSedan, carSport, carSuv, carPolice, carTaxi, palm, lamp, cactus;
    public GameObject[] kitModels = new GameObject[0], propModels = new GameObject[0]; public GameObject[] humans;   // human_m, human_m2, human_f, human_f2
    [Header("Material templates")] public Material tKitGlass, mKitBake, tKit, tLeaf, tBark, tLit, tLitNormal, tLitEmissive, tFacade, tGlass, tLitDouble, tPaint, tUnlit, tAdditive, tPerson, mCompose, tFacade2, tGround, mWater, tHair, mSky, mSkyLut, mJet, mIsland, mLiquid, mScreen;
    public Light sun; public Volume volume; public Camera cam; public ScriptableRendererFeature ssao;
    [System.NonSerialized] public Player player; [System.NonSerialized] public Hud hud; [System.NonSerialized] public CameraRig rig;
    [System.NonSerialized] public Camera mapCam; [System.NonSerialized] public RenderTexture mapTex;
    public float timeOfDay = 17.25f; [System.NonSerialized] public float night, gold;
    [System.NonSerialized] public int money = 2500; [System.NonSerialized] public float health = 100; [System.NonSerialized] public int wanted;
    [System.NonSerialized] public bool evading, started, menu, paused, busy, autoDrive, mapOpen;
    public readonly List<Car> police = new List<Car>(); public readonly List<Ped> cops = new List<Ped>(); public readonly List<Pickup> pickups = new List<Pickup>();
    float evadeT, bustT, copT, hurtT, envT, lampT, probeT, recycleT;
    Light moon; Light[] lampPool; ReflectionProbe probe; ColorAdjustments colorAdj; Bloom bloom; Material pickupMat, pickupBeam;
    bool autotest; string shotDir; Car heroCar;

    public Vector3 PlayerPos => player ? (player.InCar ? player.car.transform.position : player.transform.position) : Vector3.zero;
    public static void SetLayer(GameObject g, int l) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = l; }
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    static float D2(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }

    void Awake()
    {
        I = this;
        Time.fixedDeltaTime = 1f / 90f; Time.maximumDeltaTime = .08f; Application.targetFrameRate = 120; QualitySettings.vSyncCount = 1;
        QualitySettings.realtimeReflectionProbes = true;      // off in the template: without it glass, water and paint mirror a fixed daytime sky, even at night
        Physics.IgnoreLayerCollision(LPed, LPed); Physics.IgnoreLayerCollision(LPed, LPlayer); Physics.IgnoreLayerCollision(LCar, LPlayer); Physics.IgnoreLayerCollision(LPlayer, LPlayer); Physics.IgnoreLayerCollision(LRag, LPed); Physics.IgnoreLayerCollision(LRag, LPlayer); Physics.defaultSolverIterations = 8;
        var display = Font.CreateDynamicFontFromOSFont(new[] { "Impact", "Arial Black", "Helvetica Neue" }, 64);
        var body = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Helvetica", "Arial" }, 32);
        World.display = display; World.body = body;
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++) { if (args[i] == "-autotest") autotest = true; if (args[i] == "-shots" && i + 1 < args.Length) shotDir = args[i + 1]; }
        if (autotest) money = 60000;
        Debug.Log($"[RT] ray tracing {SystemInfo.supportsRayTracing}, shaders {SystemInfo.supportsRayTracingShaders}, inline {SystemInfo.supportsInlineRayTracing}, compute {SystemInfo.supportsComputeShaders}");
        Gfx.testing = autotest; if (!autotest && !Screen.fullScreen && Screen.width < 1200) Screen.SetResolution(Mathf.Min(1600, Display.main.systemWidth), Mathf.Min(900, Display.main.systemHeight - 60), FullScreenMode.Windowed); Options.LoadVolume(); cam.gameObject.AddComponent<Limiter>(); cam.cullingMask = 0; StartCoroutine(Boot(args, display, body));
    }
    public Car HeroCar => heroCar; [System.NonSerialized] public bool ready;
    IEnumerator Boot(string[] args, Font display, Font body)
    {
        var load = Loading.Show(display, body); yield return null; yield return null; load.Step(.05f, "Loading sounds"); yield return null;
        Sfx.Init(gameObject); Combat.Init(); Gfx.Load(); load.Step(.16f, "Loading buildings"); yield return null; var t0 = Time.realtimeSinceStartup;
        Kit.Init(); Props.Define(); load.Step(.24f, "Building Las Vegas"); yield return null; yield return null; World.Build(); if (Options.Island && IslandTiles.Available) { load.Step(.6f, "Loading the island"); yield return null; if (IslandTiles.Init(mIsland, World.root)) World.HideCity(); } load.Step(.72f, "Furnishing the streets"); yield return null; if (!World.Island) NearWalls.Init(); else IslandTiles.Ready(World.spawn, 260);
        Debug.Log($"[WORLD] built in {Time.realtimeSinceStartup - t0:0.0}s"); SetupLighting(); Fx.Init(this); rig = cam.GetComponent<CameraRig>(); if (!rig) rig = cam.gameObject.AddComponent<CameraRig>(); load.Step(.82f, "Dressing people"); yield return null;
        t0 = Time.realtimeSinceStartup; PeopleLook.Warm(); Debug.Log($"[PEOPLE] looks ready in {Time.realtimeSinceStartup - t0:0.00}s"); load.Step(.9f, "Opening the casinos"); yield return null; SpawnWorld(); Gfx.Apply(); cam.cullingMask = ~(1 << World.MapLayer); cam.farClipPlane = 30000; Robbery.Build(); Homes.Build(); JobPlaces.Raise(); hud = Hud.Create(display, body); hud.ShowTitle(true); ready = true; CityRays.Apply(); load.Done(); yield return null;
        if (autotest) AudioTap.Install(cam.gameObject, shotDir);
        if (autotest && System.Array.IndexOf(args, "-film") >= 0) FilmOn();
        if (autotest) StartCoroutine(System.Array.IndexOf(args, "-fly") >= 0 ? FlyTest() : System.Array.IndexOf(args, "-pete") >= 0 ? PeteTest() : System.Array.IndexOf(args, "-rampage") >= 0 ? RampageTest() : System.Array.IndexOf(args, "-isle") >= 0 ? IslandTest() : System.Array.IndexOf(args, "-streets") >= 0 ? StreetsTest() : System.Array.IndexOf(args, "-underworld") >= 0 ? UnderworldTest() : System.Array.IndexOf(args, "-appyard") >= 0 ? AppyardTest() : System.Array.IndexOf(args, "-boss") >= 0 ? BossTest() : System.Array.IndexOf(args, "-traffic") >= 0 ? TrafficTest() : System.Array.IndexOf(args, "-shield") >= 0 ? ShieldTest() : System.Array.IndexOf(args, "-crime") >= 0 ? CrimeTest() : System.Array.IndexOf(args, "-jobs") >= 0 ? JobsTest() : System.Array.IndexOf(args, "-strange") >= 0 ? StrangeTest() : System.Array.IndexOf(args, "-guns") >= 0 ? GunsTest() : System.Array.IndexOf(args, "-jobs") >= 0 ? JobsTest() : System.Array.IndexOf(args, "-market") >= 0 ? MarketTest() : System.Array.IndexOf(args, "-guns") >= 0 ? GunsTest() : System.Array.IndexOf(args, "-jobs") >= 0 ? JobsTest() : System.Array.IndexOf(args, "-market") >= 0 ? MarketTest() : System.Array.IndexOf(args, "-guns") >= 0 ? GunsTest() : System.Array.IndexOf(args, "-roads") >= 0 ? RoadsTest() : System.Array.IndexOf(args, "-online") >= 0 ? OnlineTest() : System.Array.IndexOf(args, "-nethost") >= 0 || System.Array.IndexOf(args, "-netjoin") >= 0 ? OnlinePair() : System.Array.IndexOf(args, "-move") >= 0 ? MoveTest() : System.Array.IndexOf(args, "-rays") >= 0 ? RaysTest() : System.Array.IndexOf(args, "-homes") >= 0 ? HomesTest() : System.Array.IndexOf(args, "-rob") >= 0 ? RobberyTest() : System.Array.IndexOf(args, "-story") >= 0 ? StoryTest() : System.Array.IndexOf(args, "-stand") >= 0 ? StandTest() : System.Array.IndexOf(args, "-voice") >= 0 ? VoiceTest() : System.Array.IndexOf(args, "-trailer") >= 0 ? TrailerTest() : System.Array.IndexOf(args, "-services") >= 0 ? ServicesTest() : System.Array.IndexOf(args, "-friends") >= 0 ? FriendsTest() : System.Array.IndexOf(args, "-phone") >= 0 ? PhoneTest() : System.Array.IndexOf(args, "-sound") >= 0 ? SoundTest() : System.Array.IndexOf(args, "-diag") >= 0 ? Diag() : System.Array.IndexOf(args, "-visit") >= 0 ? VisitTest() : System.Array.IndexOf(args, "-probe") >= 0 ? ProbeTest() : System.Array.IndexOf(args, "-combat") >= 0 ? CombatTest() : System.Array.IndexOf(args, "-perf") >= 0 ? PerfTest() : System.Array.IndexOf(args, "-people") >= 0 ? PeopleTest() : System.Array.IndexOf(args, "-cars") >= 0 ? CarsTest() : System.Array.IndexOf(args, "-look") >= 0 ? LookTest() : System.Array.IndexOf(args, "-drive") >= 0 ? DriveTest() : System.Array.IndexOf(args, "-chase") >= 0 ? ChaseTest() : System.Array.IndexOf(args, "-anim") >= 0 ? AnimTest() : System.Array.IndexOf(args, "-play") >= 0 ? PlayTest() : AutoTest());
    }

    void SetupLighting()
    {
        Sky.Init(this);
        var mg = new GameObject("Moon"); moon = mg.AddComponent<Light>(); moon.type = LightType.Directional; moon.color = new Color(.55f, .65f, 1f); moon.intensity = 0; moon.shadows = LightShadows.None;
        probe = new GameObject("Reflections").AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = Gfx.ProbeSize; probe.size = new Vector3(20000, 4000, 20000); probe.importance = 1; probe.boxProjection = false; probe.farClipPlane = 2500;
        probe.cullingMask = ~((1 << LPed) | (1 << LPlayer) | (1 << LCar) | (1 << World.MapLayer) | (1 << LFx) | (1 << LRag)); probe.clearFlags = ReflectionProbeClearFlags.Skybox; probe.hdr = true;
        lampPool = new Light[64];
        for (int i = 0; i < lampPool.Length; i++)
        {
            var l = new GameObject("Streetlight").AddComponent<Light>(); l.type = LightType.Point; l.range = 24; l.intensity = 0; l.color = new Color(1f, .78f, .5f); l.shadows = LightShadows.None; l.enabled = false; lampPool[i] = l;
        }
        if (volume && volume.profile) { volume.profile.TryGet(out colorAdj); volume.profile.TryGet(out bloom); }
        pickupMat = Mats.Emissive(new Color(.15f, .7f, .3f), new Color(.6f, 3f, 1.2f), .6f);
        pickupBeam = Mats.Additive(new Color(.25f, 1f, .5f, .22f));
        // minimap: an orthographic camera that only sees the flat map layer
        mapTex = new RenderTexture(512, 512, 16) { antiAliasing = 4, name = "Minimap" };
        mapCam = new GameObject("Map Camera").AddComponent<Camera>(); mapCam.orthographic = true; mapCam.orthographicSize = 120;
        mapCam.cullingMask = 1 << World.MapLayer; mapCam.clearFlags = CameraClearFlags.SolidColor; mapCam.backgroundColor = World.Hex("a5845c");
        mapCam.nearClipPlane = 1; mapCam.farClipPlane = 2000; mapCam.targetTexture = mapTex; mapCam.depth = -10; mapCam.allowHDR = false; mapCam.allowMSAA = true;
        var md = mapCam.GetUniversalAdditionalCameraData(); md.renderPostProcessing = false; md.renderShadows = false;
    }

    void SpawnWorld()
    {
        player = Player.Create(World.spawn, World.spawnYaw);
        heroCar = Car.Spawn(CarType.Sport, World.heroPos, World.heroYaw, Shops.COLORS[0]); heroCar.owned = true; heroCar.handbrake = true; RareCar.Place();
        for (int i = 0; i < Gfx.Traffic; i++) SpawnTraffic(i < 3 ? CarType.Police : RandomType(), World.spawn, 25, 320);
        for (int i = 0; i < 18; i++) if (World.RandomParking(World.spawn, 20, 300, out var pp, out var yaw)) { var c = Car.Spawn(RandomType(), pp, yaw, RandomColor()); c.handbrake = true; }
        foreach (var dc in World.displayCars) { var c = Car.Spawn(dc.type, dc.pos, dc.yaw, RandomColor()); c.SetDisplay(true); c.transform.position = dc.pos; c.rb.position = dc.pos; }
        for (int i = 0; i < Gfx.Peds; i++) if (World.RandomWalkNear(World.spawn, 3, 260, out int path, out float s)) Ped.Spawn(path, s, Random.value < .45f, Outfit.Random());
        for (int i = 0; i < 18; i++)
        {
            var pk = new Pickup(); var go = new GameObject("Cash"); var box = new MB(); box.BoxC(new Vector3(0, 1, 0), new Vector3(.7f, .32f, .34f));
            box.Build("stack", pickupMat, go.transform, false);
            var beam = new MB(); beam.Cyl(Vector3.zero, .55f, .55f, 40, 14, false); beam.Build("beam", pickupBeam, go.transform, false);
            pk.go = go; pickups.Add(pk); RespawnPickup(pk, World.spawn);
        }
    }
    static readonly CarType[] MIX = { CarType.Sedan, CarType.Sedan, CarType.Suv, CarType.Sport, CarType.Taxi, CarType.Pickup, CarType.Sedan, CarType.Suv, CarType.Taxi, CarType.Sedan, CarType.Pickup };
    static CarType RandomType() => MIX[Random.Range(0, MIX.Length)];
    // Traffic is mostly white, black, grey and silver. White is 31 % of new cars in North America (Axalta 2025 colour
    // popularity report); the other weights are estimates. A little shade variation so not every white car is the same white.
    static readonly (float w, Color c)[] TRAFFIC_PAINT = {
        (27, new Color(.92f, .92f, .91f)),   // white
        (5,  new Color(.95f, .94f, .89f)),   // pearl white
        (21, new Color(.05f, .05f, .055f)),  // black
        (12, new Color(.22f, .23f, .24f)),   // dark grey
        (7,  new Color(.42f, .43f, .44f)),   // grey
        (10, new Color(.63f, .64f, .65f)),   // silver
        (8,  new Color(.06f, .16f, .38f)),   // blue
        (2,  new Color(.22f, .36f, .56f)),   // light blue
        (6,  new Color(.52f, .04f, .05f)),   // red
        (2,  new Color(.30f, .22f, .15f)),   // brown
        (1,  new Color(.56f, .49f, .37f)),   // beige
        (1,  new Color(.10f, .22f, .14f)),   // green
        (1,  new Color(.85f, .62f, .10f)),   // yellow
        (1,  new Color(.85f, .35f, .08f)),   // orange
    };
    static Color RandomColor()
    {
        float tot = 0; foreach (var p in TRAFFIC_PAINT) tot += p.w;
        float r = Random.value * tot; var pick = TRAFFIC_PAINT[0].c;
        foreach (var p in TRAFFIC_PAINT) { if ((r -= p.w) <= 0) { pick = p.c; break; } }
        float k = Random.Range(.94f, 1.05f);
        return new Color(Mathf.Clamp01(pick.r * k), Mathf.Clamp01(pick.g * k), Mathf.Clamp01(pick.b * k));
    }

    Car SpawnTraffic(CarType type, Vector3 around, float rmin, float rmax)
    {
        int e = World.RandomEdgeNear(around, rmin, rmax); return e < 0 ? null : SpawnTrafficAt(e, type);
    }
    Car SpawnTrafficAt(int e, CarType type)
    {
        var c = Car.Spawn(type, World.edges[e].pa, 0, type == CarType.Police ? new Color(.06f, .06f, .07f) : type == CarType.Taxi ? new Color(1f, .78f, .1f) : RandomColor());
        int lane = Random.Range(0, World.edges[e].lanes);
        CarAI.Place(c, e, lane, Random.Range(0f, World.edges[e].len));
        var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, lane, Random.Range(.8f, 1.05f) * World.edges[e].speed); c.ambient = true;
        c.SetDriver(HumanBody.Create(Random.value < .4f, type == CarType.Police ? Outfit.Cop() : Outfit.Random(), c.transform.position, 0));
        return c;
    }

    void RespawnPickup(Pickup pk, Vector3 around)
    {
        if (!World.RandomWalkNear(around, 60, 330, out int path, out float s)) { pk.active = false; pk.timer = 5; pk.go.SetActive(false); return; }
        var p = World.walks[path].Eval(s, out _); p.y = World.CURB;
        pk.pos = p; pk.active = true; pk.value = Random.Range(2, 11) * 100; pk.go.SetActive(true); pk.go.transform.position = p;
    }

    // ------------------------------------------------------------------ main loop
    void Update()
    {
        if (!ready) return; float dt = Time.deltaTime; var k = Keyboard.current; var m = Mouse.current; hud.MenuTick();
        if (!started) { if (!hud.MenuOpen) hud.OpenMenu(false); }
        else
        {
            if (k != null)
            {
                if (mapOpen) { if (k.escapeKey.wasPressedThisFrame || k.mKey.wasPressedThisFrame) SetMap(false); }
                else if (k.mKey.wasPressedThisFrame && !menu && !paused && !busy) SetMap(true);
                else if (k.escapeKey.wasPressedThisFrame && !menu && !hud.Talking && (!paused || hud.MenuPage == "main")) { if (pauseFrame != Time.frameCount && hud.EscFrame != Time.frameCount) SetPaused(!paused); }
                if (k.tabKey.wasPressedThisFrame && !Phone.IsOpen && !Online.On) hud.ToggleHelp();
            }
            if (!menu && !paused && m != null && m.leftButton.wasPressedThisFrame) LockCursor(true);
            if (menu) Shops.Update();
            if (!paused || Online.On)
            {
                UpdateWanted(dt); Aliens.Tick(dt); RareCar.Tick(dt); if (!mapOpen) Gps.Tick(dt, false, 0); Story.Tick(dt); Modules.Tick(dt); saveT -= dt; if (saveT <= 0) { saveT = 60; if (!autotest && !busy) SaveNow(); } UpdatePickups(dt); UpdateDrops(dt); UpdateHealth(dt); Recycle(dt);
                if (player.Driving && !menu && !paused)
                {
                    var st = Shops.Nearby(player.car.transform.position, true);
                    if (st != null && Mathf.Abs(player.car.Speed) < 3) { hud.Prompt($"Press <b>E</b> for {st.name}"); if (k != null && k.eKey.wasPressedThisFrame && !MarketHost.takes) Shops.Open(st); }
                    else if (!(player.car.rare && player.car.thr)) hud.Prompt(null); else if (!RareCar.Tip) hud.Prompt(null);
                }
            }
        }
        if (World.ferris) World.ferris.Rotate(Vector3.right, dt * .9f, Space.Self);
        UpdateFountains(); Fx.Tick(dt);
        UpdateEnvironment(dt);
        hud.Tick(this);
        bool hornHeld = started && !menu && !paused && player.InCar && k != null && k.hKey.isPressed && !(player.Driving && Oddities.ZooHorn);
        Sfx.HornOn(hornHeld);
        Places.Tick(dt); TrafficAudio.Tick(dt); if (started) Footsteps.Tick(dt);
    }

    void LateUpdate()
    {
        if (!ready) return; if (cam) { Kit.Begin(); Kit.Frustum(cam); double q0 = Time.realtimeSinceStartupAsDouble; if (!World.Island) NearWalls.Draw(cam); double q1 = Time.realtimeSinceStartupAsDouble; Props.Draw(cam, night); double q2 = Time.realtimeSinceStartupAsDouble; Kit.Flush(cam.transform.position); tWalls += q1 - q0; tProps += q2 - q1; }
        if (!mapCam || !player) return;
        var p = PlayerPos; mapCam.transform.SetPositionAndRotation(new Vector3(p.x, 800, p.z), Quaternion.Euler(90, rig ? rig.yaw : 0, 0));
        mapCam.orthographicSize = Mathf.Lerp(mapCam.orthographicSize, player.InCar ? 120 + Mathf.Abs(player.car.Speed) * 2.5f : 85, Time.deltaTime * 2);
    }

    void UpdateFountains()
    {
        if (World.jets.Count == 0) return;
        float t = (Time.time + Date.jetShift) % 150f; bool show = t < 45; float env = show ? Mathf.Clamp01(t / 2f) * Mathf.Clamp01((45 - t) / 3f) : 0;
        for (int i = 0; i < World.jets.Count; i++)
        {
            float h = env * (Mathf.Sin(Time.time * 2.1f + i * .45f) * .5f + .5f) * (i % 4 == 0 ? 75 : 32) + .01f;
            var j = World.jets[i]; j.localScale = new Vector3(1, h, 1); j.gameObject.SetActive(h > .05f);
        }
    }

    public void StartGame() => StartGame(GameMode.Free, true);
    // from the menu: pick up where this mode was left, or begin again
    public void StartGame(GameMode mode, bool fresh)
    {
        Bus.Clear(); Contacts.Reset(); Feed.Reset(); Notify.items.Clear(); Save.Reset(); Story.Reset(); hud.ClearSubs(); hud.CloseMenu(); Modules.Init(); Save.Load(mode, fresh); ClearWanted(); if (player.InCar) player.ExitCar(true); player.Revive(); busy = false; health = 100; Exotic.Reset(); Armor.Reset(); armor = 0; if (!autotest) money = Save.data.money; Feed.followers = Save.data.followers; if (Save.data.started) timeOfDay = Save.data.hour;
        if (Save.data.started) for (int i = 1; i < Combat.COUNT; i++) { bool sh = i < Save.data.has.Length && Save.data.has[i]; player.has[i] = sh; player.clip[i] = 0; player.ammo[i] = 0; if (sh) player.Give((Gun)i, i < Save.data.ammo.Length ? Save.data.ammo[i] : 0); } if (Save.data.started) Armor.Read(Save.data); player.Select(Gun.Fists); if (!Save.data.started || mode == GameMode.Story) player.Teleport(World.spawn, World.spawnYaw); if (Save.data.roadster && RareCar.car) { RareCar.found = true; RareCar.car.owned = true; }
        Living.Init();
        started = true; hud.ShowTitle(false); LockCursor(true); saveT = 60; hud.Toast(mode == GameMode.Story ? "STORY" : "WELCOME TO LAS VEGAS", new Color(1, .82f, .48f)); if (mode == GameMode.Story) Story.Begin();
    }
    float saveT; int pauseFrame;
    void SaveNow() { var d = Save.data; d.money = money; d.hour = timeOfDay; d.followers = Feed.followers; d.roadster = RareCar.driven; if (d.has.Length < Combat.COUNT) d.has = new bool[Combat.COUNT]; if (d.ammo.Length < Combat.COUNT) d.ammo = new int[Combat.COUNT]; for (int i = 1; i < Combat.COUNT; i++) { d.has[i] = player.has[i]; d.ammo[i] = player.ammo[i] + player.clip[i]; } Armor.Write(d); Save.Write(); }
    public void ToMenu() { SaveNow(); Story.Reset(); SetPaused(false); ClearWanted(); hud.EndTalk(); hud.ClearSubs(); if (player.InCar) player.ExitCar(true); Gps.Clear(); started = false; LockCursor(false); hud.ShowTitle(true); hud.OpenMenu(false); }
    public void ApplyGfx()
    {
        if (probe) { int res = Gfx.ProbeSize; if (probe.resolution != res) { probe.resolution = res; probeT = 0; } }
        if (!player) return;
        Vector3 pp = PlayerPos;
        // people
        var civ = Ped.all.FindAll(p => p && !p.cop && p.st != Ped.State.Knocked && !p.Dead && !p.temp && p.st != Ped.State.GetUp);
        civ.Sort((a, b) => D2(b.transform.position, pp).CompareTo(D2(a.transform.position, pp)));
        for (int i = 0; i < civ.Count - Gfx.Peds; i++) Destroy(civ[i].gameObject);
        for (int i = civ.Count; i < Gfx.Peds; i++) if (World.RandomWalkNear(pp, 40, 260, out int path, out float s)) Ped.Spawn(path, s, Random.value < .45f, Outfit.Random());
        // traffic
        var cars = Car.all.FindAll(c => c && c.ai && !c.net && !c.police && !c.playerDriven && !c.owned && !c.dead && c.ai.mode == CarAI.Mode.Traffic);
        cars.Sort((a, b) => D2(b.transform.position, pp).CompareTo(D2(a.transform.position, pp)));
        for (int i = 0; i < cars.Count - (Gfx.Traffic - 3); i++) { Car.all.Remove(cars[i]); Destroy(cars[i].gameObject); }
        if (!Online.Follower) for (int i = cars.Count; i < Gfx.Traffic - 3; i++) SpawnTraffic(RandomType(), pp, 80, 320);
    }
    // the automated test must never grab the mouse of whoever is using the computer
    public bool MouseFree => autotestKeys || Cursor.lockState == CursorLockMode.Locked;
    public void LockCursor(bool on) { if (autotest) return; Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on; }
    public void SetMenu(bool on) { menu = on; LockCursor(!on); hud.Prompt(null); if (!on) hud.HideMenu(); }
    void OnApplicationFocus(bool f) { if (autotest) Debug.Log("[APP] focus " + f + " t=" + Time.realtimeSinceStartup.ToString("0.0")); }
    void OnApplicationQuit() { Debug.Log("[APP] quit t=" + Time.realtimeSinceStartup.ToString("0.0") + " paused=" + paused); }
    public void SetMap(bool on) { if (mapOpen == on) return; mapOpen = on; paused = on; Time.timeScale = on && !Online.On ? 0 : 1; LockCursor(!on); AudioListener.pause = on && !Online.On; hud.ShowMap(on); if (on) hud.Prompt(null); }
    public void SetPaused(bool p) { if (autotest) Debug.Log("[APP] paused " + p + " t=" + Time.realtimeSinceStartup.ToString("0.0")); paused = p; pauseFrame = Time.frameCount; Time.timeScale = p && !Online.On ? 0 : 1; if (p) hud.OpenMenu(true); else hud.CloseMenu(); LockCursor(!p); AudioListener.pause = p && !Online.On; }

    // ------------------------------------------------------------------ environment
    void UpdateEnvironment(float dt)
    {
        bool fast = started && !menu && !Online.Guest && Keyboard.current != null && Keyboard.current.tKey.isPressed;
        timeOfDay = Mathf.Repeat(timeOfDay + dt / 60f * (fast ? 60 : 1), 24);
        float a = (timeOfDay - 6) / 12 * Mathf.PI;
        Vector3 sd = new Vector3(Mathf.Cos(a), Mathf.Sin(a) * .9f, -Mathf.Sin(a) * .42f).normalized;
        float elev = Mathf.Asin(sd.y) * Mathf.Rad2Deg;
        float day = Smooth(-5, 12, elev); night = Smooth(3, -9, elev); gold = Smooth(28, 3, elev) * Smooth(-6, 2, elev);
        sun.transform.rotation = Quaternion.LookRotation(-sd);
        Sky.Tick(this, sd, elev, night, sun); sun.shadows = elev > -1 ? LightShadows.Soft : LightShadows.None;
        moon.transform.rotation = Quaternion.LookRotation(sd); moon.intensity = .11f * night;
        RenderSettings.fogDensity = Mathf.Lerp(.000085f, .00012f, night);
        // the sky turns when the visitors come
        float ap = Aliens.presence; if (ap > 0) { RenderSettings.fogDensity *= 1 + ap * 1.6f; sun.intensity *= 1 - ap * .38f; } if (colorAdj) { colorAdj.colorFilter.overrideState = true; colorAdj.colorFilter.value = Color.Lerp(Color.white, new Color(.83f, 1f, .90f), ap); }
        if (colorAdj) colorAdj.postExposure.value = Sky.Exposure(elev) - ap * .18f * (1 - night);
        if (bloom) { bloom.intensity.value = Mathf.Lerp(.3f, .8f, night); bloom.threshold.value = Mathf.Lerp(1.1f, .95f, night); }
        if (dbg != 0)
        {
            if ((dbg & 1) != 0) probe.intensity = 0; if ((dbg & 2) != 0) sun.intensity = .003f; if ((dbg & 4) != 0) moon.intensity = 0;
            if ((dbg & 8) != 0) RenderSettings.ambientSkyColor = RenderSettings.ambientEquatorColor = RenderSettings.ambientGroundColor = Color.black;
        }
        World.TickSignals(); Props.Tick(dt); IslandTiles.Tick(dt); Living.Tick(dt);
        World.beaconMat.SetColor("_BaseColor", Mathf.Repeat(Time.time * 1.2f, 1) < .5f ? new Color(6, .05f, .05f) : new Color(.3f, .01f, .01f));
        envT -= dt;
        if (envT <= 0)
        {
            envT = .25f;
            Kit.Glow(Mathf.Lerp(.22f, 1f, night)); Shader.SetGlobalFloat("_VegasDay", .30f * Mathf.Clamp01(1 - night * 1.15f));
            foreach (var mf in World.facadeMats) mf.SetColor("_EmissionColor", Color.white * ((dbg & 16) != 0 ? 0 : night * 1.5f + gold * .1f));
            for (int i = 0; i < World.neonMats.Count; i++) World.neonMats[i].SetColor("_BaseColor", World.NEON[i] * Mathf.Lerp(1.3f, 3.4f, Mathf.Max(night, gold * .5f)));
            foreach (var (lm, lk) in World.lampMats) Mats.SetEmission(lm, new Color(1f, .80f, .56f) * (lk * night));
            for (int i = 0; i < World.crownMats.Count; i++) Mats.SetEmission(World.crownMats[i], World.CROWN[i] * Mathf.Lerp(0f, 1.7f, Mathf.Max(night, gold * .35f)));
            foreach (var l in World.leds) if (l) l.SetBright(Mathf.Lerp(1.05f, 1.7f, night));
            foreach (var smt in World.signMats) smt.color = Color.white * Mathf.Lerp(1f, 1.6f, night);
            World.bulbMat.SetColor("_BaseColor", new Color(1f, .85f, .6f) * Mathf.Lerp(.6f, 5f, night));
            Mats.SetEmission(World.storeGlowMat, new Color(1.4f, 1.25f, 1f) * Mathf.Lerp(.07f, 1.35f, night));
            if (Car.headMat) Mats.SetEmission(Car.headMat, new Color(1f, .97f, .9f) * (night * 4f + .05f));
            if (World.skyBeam) World.skyBeam.enabled = night > .3f;
            if (World.wheelNeonMat) World.wheelNeonMat.SetColor("_BaseColor", Color.HSVToRGB(Mathf.Repeat(Time.time * .04f, 1), .85f, 1) * Mathf.Lerp(1.5f, 4.5f, night));
        }
        lampT -= dt;
        if (lampT <= 0)
        {
            lampT = .5f; Vector3 c = cam.transform.position; bool on = night > .12f;
            var near = new List<(float, Vector3)>();
            foreach (var p in World.lampLights) { float d = (p - c).sqrMagnitude; if (d < 170 * 170) near.Add((d, p)); }
            near.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            for (int i = 0; i < lampPool.Length; i++)
            {
                var l = lampPool[i]; bool use = on && i < near.Count && i < Gfx.Lamps; l.enabled = use;
                if (use) { l.transform.position = near[i].Item2 + Vector3.down * .3f; l.intensity = 34f * night; }
            }
        }
        probeT -= dt;
        if (probeT <= 0) { probeT = Gfx.ProbeInterval; probe.transform.position = cam.transform.position + Vector3.up * 28; probe.RenderProbe(); }
    }

    // ------------------------------------------------------------------ gameplay
    void UpdateHealth(float dt) { hurtT -= dt; if (hurtT <= 0 && health < 60) health = Mathf.Min(60, health + dt * 2); }

    void UpdatePickups(float dt)
    {
        Vector3 pp = PlayerPos; float r = player.InCar ? 3.2f : 2.1f;
        foreach (var pk in pickups)
        {
            if (!pk.active) { pk.timer -= dt; if (pk.timer <= 0) RespawnPickup(pk, pp); continue; }
            if (D2(pk.pos, pp) > 700) { RespawnPickup(pk, pp); continue; }
            pk.go.transform.GetChild(0).localRotation = Quaternion.Euler(0, Time.time * 120, 0);
            pk.go.transform.GetChild(0).localPosition = Vector3.up * Mathf.Sin(Time.time * 3 + pk.pos.x) * .15f;
            if (D2(pk.pos, pp) < r && Mathf.Abs(pk.pos.y - pp.y) < 3)
            {
                pk.active = false; pk.go.SetActive(false); pk.timer = 45; money += pk.value; Sfx.Play(Sfx.Cash); hud.Toast($"+${pk.value:N0}", new Color(.5f, 1, .6f));
            }
        }
    }

    static bool Visible(Component c) { foreach (var r in c.GetComponentsInChildren<Renderer>()) if (r.isVisible) return true; return false; }
    void Recycle(float dt)
    {
        recycleT -= dt; if (recycleT > 0 || noRecycle) return; recycleT = 1;
        Vector3 pp = PlayerPos; int policeCars = 0; bool follow = Online.On && Online.Follower, group = Online.On && !follow && Online.Members.Count > 1;   // online: a follower has no traffic of its own, a leader drives it for the whole group
        foreach (var c in Car.all.ToArray())
        {
            if (!c || c.net || c.playerDriven || c.owned || c.rare || c.display || c.dead || c.Military || (c.ai && c.ai.parked) || Crime.Uses(c)) continue;
            float d = D2(c.transform.position, pp);
            if (c.ai)
            {
                if (follow && c.ai.mode == CarAI.Mode.Traffic) continue; if (c.police) policeCars++; if (c.burning || c.health < 40) { if (d > 260 && !Visible(c)) { Car.all.Remove(c); Destroy(c.gameObject); } continue; }
                bool far = c.ai.mode == CarAI.Mode.Traffic && (group ? Online.Nearest(c.transform.position) : d) > 340, deadEnd = c.ai.deadEndT > 8;
                if ((far || deadEnd) && !Visible(c))
                {
                    if (c.police && policeCars > 3) { Destroy(c.gameObject); continue; }
                    int e = group ? Online.RoadNear(pp) : World.RandomEdgeNear(pp, 110, 320); if (e < 0) continue;
                    int lane = Random.Range(0, World.edges[e].lanes);
                    CarAI.Place(c, e, lane, Random.Range(0f, World.edges[e].len)); c.ai.Init(CarAI.Mode.Traffic, e, lane, Random.Range(.8f, 1.05f) * World.edges[e].speed);
                }
            }
            else if (d > 360 && !Visible(c))
            {
                if (World.RandomParking(pp, 120, 340, out var pos, out var yaw)) { c.transform.SetPositionAndRotation(pos + Vector3.up * .2f, Quaternion.Euler(0, yaw, 0)); c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = Vector3.zero; }
            }
        }
        // online, unless another game drives our traffic: as many cars as the group needs, on roads near its players
        if (Online.On && !follow)
        {
            int want = Online.TrafficFor(Gfx.Traffic - 3), n = 0; foreach (var c in Car.all) if (c && c.ambient && c.ai && !c.police && !c.dead && c.ai.mode == CarAI.Mode.Traffic && !c.ai.parked && !c.playerDriven && (!c.net || c.net.Mine)) n++;
            for (int i = 0; i < 6 && n < want; i++) { int e = Online.RoadNear(pp); if (e < 0) break; SpawnTrafficAt(e, RandomType()); n++; }
            if (n > want + 4) { int cut = 3; foreach (var c in Car.all.ToArray()) if (cut > 0 && Online.OwnTraffic(c) && !c.police && Online.Nearest(c.transform.position) > 300 && !Visible(c)) { Car.all.Remove(c); Destroy(c.gameObject); cut--; } }
        }
        foreach (var p in Ped.all.ToArray())
        {
            if (!p || p.cop || p.temp || p.st != Ped.State.Walk && p.st != Ped.State.Idle && p.st != Ped.State.Panic) continue;
            if (D2(p.transform.position, pp) > 250 && !Visible(p) && World.RandomWalkNear(pp, 70, 230, out int path, out float s)) p.SetPath(path, s, Random.value < .5f ? 1 : -1);
        }
        CleanUp(pp);
    }

    // ------------------------------------------------------------------ events
    public void OnCarImpact(Car car, Collision c, float imp)
    {
        if (!car.playerDriven) return;
        rig.shake = Mathf.Max(rig.shake, Mathf.Clamp(imp / 30f, .08f, .8f));
                var other = c.rigidbody ? c.rigidbody.GetComponent<Car>() : null;
        if (other && (other.police || other.Military) && imp > 6 && !other.dead) AddHeat(8, "ASSAULTING AN OFFICER");
        TrafficLaw.Crashed(other, imp); if (imp > 17) Hurt((imp - 17) * 1.3f);
        PanicAround(car.transform.position, 22);
    }
    public void OnPedHit(Ped p, Car car, bool wasCop)
    {
        PanicAround(p.transform.position, 26);
        if (!car.playerDriven) return;
        Sfx.Play(Sfx.Fall, .8f, Random.Range(.9f, 1.1f)); rig.shake = Mathf.Max(rig.shake, .15f);
        if (Crime.Fair(p)) Crime.Struck(p, p.Dead); else if (!p.Dead) AddHeat(wasCop ? 15 : 10, wasCop ? "OFFICER STRUCK" : "PEDESTRIAN STRUCK");
    }
    public void PlayerHitByCar(Car c, float spd) { deathVel = c.rb.linearVelocity * .8f; Sfx.Play(Sfx.Fall, .9f); Fx.Blood(PlayerPos + Vector3.up * 1.1f, c.rb.linearVelocity.normalized, .6f, null); Hurt(spd * 2.4f); }
    public void Carjacked(Car c) { AddHeat(c.tracked ? 60 : c.Military ? 40 : c.police ? 24 : 10, c.Military ? "MILITARY VEHICLE STOLEN" : c.police ? "POLICE CAR STOLEN" : "CARJACKING"); police.Remove(c); }
    public void EjectDriver(HumanBody d, Car c, bool dead = false)
    {
        Vector3 at = c.transform.position - c.transform.right * (c.halfWidth + .7f) + Vector3.up * .5f;
        Destroy(d.gameObject);
        Voice.Me("me.steal", .75f, 12); bool cop = c.police || c.Military; var pd = Ped.SpawnThrown(at, -c.transform.right * 3.5f + Vector3.up * 2, cop ? c.Military ? 3 : c.type == CarType.Suv ? 2 : 1 : 0); if (dead) pd.hp = 0; if (dead) pd.KillNow();
    }
    public void Horn(Car c)
    {
        foreach (var o in Car.all)
            if (o && o.ai && o.ai.mode == CarAI.Mode.Traffic && (o.transform.position - c.transform.position).sqrMagnitude < 900 && Vector3.Dot(o.transform.position - c.transform.position, c.transform.forward) > 0) o.ai.Honk();
    }
    public void PanicAround(Vector3 at, float r, bool shots = false) { int n = 0; foreach (var p in Ped.all) if (p && !p.cop && D2(p.transform.position, at) < r) { p.Panic(at, shots); if (p.st == Ped.State.Panic || p.st == Ped.State.Cower) { n++; if (Random.value < .12f) Places.Scream(p, false); } } Places.Crowd(at, n, shots); }

    // ------------------------------------------------------------------ automated screenshots (run the app with -autotest -shots <dir>)
    int fpsF; float fpsT; int dbg;      // dbg: 1 probe off, 2 sun off, 4 moon off, 8 ambient off, 16 window glow off
    IEnumerator Diag()
    {
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d);
        yield return new WaitForSeconds(2f); StartGame(); yield return new WaitForSeconds(1f);
        var views = new[] { ("strip", World.spawn + Vector3.up * 1.7f, new Vector3(-640, 60, -2330)), ("aerial", World.spawn + new Vector3(-350, 260, -650), World.spawn + new Vector3(150, 30, 900)),
                            ("lux", new Vector3(-520, 60, -3550), new Vector3(-750, 45, -3760)) };
        foreach (var v in views)
            foreach (var h in new[] { 6.3f, 9f, 12.5f, 16.6f, 17.4f, 17.9f, 18.3f, 21.6f }) { timeOfDay = h; yield return new WaitForSeconds(1.2f); timeOfDay = h; yield return Aerial($"sky_{v.Item1}_{h:00.0}", v.Item2, v.Item3); }
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.5f); Application.Quit();
    }
    IEnumerator Shot(string name)
    {
        if (Application.isBatchMode) yield break;
        if (adClips != null && adClips.ContainsKey(name)) { yield return FilmShot(name, null, null); yield break; }
        yield return new WaitForEndOfFrame();
        if (string.IsNullOrEmpty(shotDir)) yield break;
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, name + ".png"));
        int smrVis = 0, smrAll = 0, lights = 0; foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) { smrAll++; if (r.isVisible) smrVis++; }
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.enabled && l.intensity > 0) lights++;
        Debug.Log("[AUTOTEST] shot " + name + " avgfps=" + ((Time.frameCount - fpsF) / Mathf.Max(.01f, Time.realtimeSinceStartup - fpsT)).ToString("0") + " fps=" + (1f / Time.smoothDeltaTime).ToString("0") + " focus=" + Application.isFocused + " pos=" + PlayerPos.ToString("0") + $" peds={Ped.all.Count} cars={Car.all.Count} smr={smrVis}/{smrAll} lights={lights} rt={FindObjectsByType<RenderTexture>(FindObjectsSortMode.None).Length} frame={Time.frameCount} t={Time.realtimeSinceStartup:0}");
        yield return null; fpsF = Time.frameCount; fpsT = Time.realtimeSinceStartup;       // avgfps covers the time since the previous shot
    }
    IEnumerator Aerial(string name, Vector3 pos, Vector3 look)
    {
        rig.overrideOn = true; rig.ovPos = pos; rig.ovLook = look; yield return new WaitForSeconds(1.5f); yield return Shot(name); rig.overrideOn = false;
    }
    IEnumerator AutoTest()
    {
        Debug.Log("[AUTOTEST] start"); fpsF = Time.frameCount; fpsT = Time.realtimeSinceStartup;
        foreach (var d in InputSystem.devices) InputSystem.DisableDevice(d);        // keys and clicks in the test window do nothing
        yield return new WaitForSeconds(3f); yield return Shot("01_title");
        StartGame(); rig.yaw = World.spawnYaw; yield return new WaitForSeconds(2.5f); yield return Shot("02_on_foot");
        player.EnterCar(heroCar); yield return new WaitForSeconds(1.2f); yield return Shot("03_in_car");
        int e = World.NearestEdge(heroCar.transform.position, 40, true, 5, out _, out _);
        if (e >= 0) { var ai = heroCar.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, e, World.edges[e].lanes - 1, 20); autoDrive = true; }
        yield return new WaitForSeconds(7f); yield return Shot("04_driving_strip");
        yield return new WaitForSeconds(5f); yield return Shot("05_driving_strip2");
        autoDrive = false; if (heroCar.ai) Destroy(heroCar.ai); player.car.throttle = 0; player.car.brakeHold = true; yield return new WaitForSeconds(2f);
        var s = World.spawn;
        yield return Aerial("06_aerial_strip_day", s + new Vector3(-350, 260, -650), s + new Vector3(150, 30, 900));
        yield return Aerial("07_aerial_downtown", s + new Vector3(600, 420, 1200), s + new Vector3(1200, 0, 4200));
        timeOfDay = 21.5f; yield return new WaitForSeconds(2.5f);
        yield return Aerial("08_aerial_strip_night", s + new Vector3(-350, 260, -650), s + new Vector3(150, 30, 900));
        yield return Shot("09_night_drive");
        player.ExitCar(); rig.yaw = World.spawnYaw; rig.pitch = 8; yield return new WaitForSeconds(2f); yield return Shot("10_night_on_foot");
        var casino = World.stores.Find(x => x.kind == StoreKind.Casino);
        if (casino != null) { player.Teleport(casino.pos, 0); yield return new WaitForSeconds(1.5f); Shops.Open(casino); yield return new WaitForSeconds(.5f); yield return Shot("11_casino_menu"); Shops.Close(); }
        timeOfDay = 13f;
        var dealer = World.stores.Find(x => x.kind == StoreKind.Dealer);
        if (dealer != null) { player.Teleport(dealer.pos, 0); rig.yaw = 0; yield return new WaitForSeconds(2.5f); yield return Shot("12_dealer_day"); }
        player.Teleport(World.spawn, World.spawnYaw); rig.yaw = World.spawnYaw; rig.pitch = 22; rig.far = true; yield return new WaitForSeconds(2.5f); yield return Shot("13_strip_day_foot");
        // close-ups of the new buildings, cars and people in daylight
        timeOfDay = 12.5f; rig.far = false; yield return new WaitForSeconds(1f);
        if (World.NearestWall(World.spawn, 400, 10, out var wp, out var wn, out _))
        {
            var side = Vector3.Cross(Vector3.up, wn);
            yield return Aerial("14_facade_close", wp + wn * 28 + Vector3.up * 9f + side * 6, wp + Vector3.up * 9f);
            yield return Aerial("15_facade_street", wp + wn * 5 + Vector3.up * 1.7f + side * 12, wp + Vector3.up * 3.5f - side * 4);
        }
        var hc = heroCar.transform;
        yield return Aerial("16_car_front", hc.position + hc.forward * 5.2f + hc.right * 3.2f + Vector3.up * 1.75f, hc.position + Vector3.up * .5f);
        yield return Aerial("17_car_rear", hc.position - hc.forward * 5.4f - hc.right * 2.8f + Vector3.up * 1.9f, hc.position + Vector3.up * .5f);
        Ped near = null; float nd = 1e9f;
        foreach (var pd in Ped.all) { if (!pd || pd.cop) continue; float d = (pd.transform.position - player.transform.position).sqrMagnitude; if (d < nd) { nd = d; near = pd; } }
        if (near)
        {
            rig.overrideOn = true;
            for (float t = 0; t < 1.4f; t += Time.deltaTime)
            {
                var tr = near.transform; rig.ovPos = tr.position + tr.forward * 2.4f + tr.right * .9f + Vector3.up * 1.55f; rig.ovLook = tr.position + Vector3.up * 1.15f;
                yield return null;
            }
            yield return Shot("18_people"); rig.overrideOn = false;
        }
        // water, settings screen and the graphics presets
        if (World.NearestArea(2, World.spawn, 3000, out var sh, out var ce))
        {
            var dir = (ce - sh); dir.y = 0; dir.Normalize();
            yield return Aerial("19_lake_day", sh - dir * 5 + Vector3.up * 2.2f, sh + dir * 40 + Vector3.up * .5f);
            timeOfDay = 20.6f; yield return new WaitForSeconds(1.5f);
            yield return Aerial("20_lake_night", sh - dir * 5 + Vector3.up * 2.2f, sh + dir * 40 + Vector3.up * .5f);
            timeOfDay = 12.5f; yield return new WaitForSeconds(1f);
        }
        if (World.NearestArea(3, World.spawn, 6000, out var ps, out var pc))
        {
            var dir = (pc - ps); dir.y = 0; dir.Normalize();
            yield return Aerial("21_pool", ps - dir * 4 + Vector3.up * 4f, ps + dir * 6);
        }
        if (World.fuelStations.Count > 0)
        {
            int bi = 0; float bd = float.MaxValue;
            for (int i = 0; i < World.fuelStations.Count; i++) { float d = (World.fuelStations[i] - World.spawn).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
            var fs = World.fuelStations[bi]; var fa = World.fuelDirs[bi]; var fp = Vector3.Cross(Vector3.up, fa);
            yield return Aerial("25_gas_station", fs + fa * 22 + fp * 14 + Vector3.up * 5.5f, fs + Vector3.up * 2f);
            timeOfDay = 21f; yield return new WaitForSeconds(1.5f);
            yield return Aerial("26_gas_station_night", fs + fa * 22 + fp * 14 + Vector3.up * 5.5f, fs + Vector3.up * 2f);
            timeOfDay = 12.5f; yield return new WaitForSeconds(1f);
        }
        // the real resorts: Bellagio / Cosmopolitan / Aria from the east, the Campanile, the Sphere and the crowns at night
        yield return Aerial("27_resorts_day", new Vector3(-150, 160, -2000), new Vector3(-760, 70, -2260));
        yield return Aerial("28_campanile", new Vector3(-280, 45, -1075), new Vector3(-345, 55, -994));
        if (World.sphereR > 0)
        {
            var sc = World.sphereCentre;
            yield return Aerial("29_sphere_day", sc + new Vector3(-290, 80, -330), sc + Vector3.up * 15);
            timeOfDay = 21.5f; yield return new WaitForSeconds(2f);
            yield return Aerial("30_sphere_night", sc + new Vector3(-290, 80, -330), sc + Vector3.up * 15);
        }
        timeOfDay = 21.5f; yield return new WaitForSeconds(1f);
        yield return Aerial("31_strip_crowns_night", new Vector3(450, 380, -2050), new Vector3(-700, 60, -2700));
        if (SphereLED.I)
            for (int i = 0; i < 5; i++)
            {
                SphereLED.I.Show(i); var sc = World.sphereCentre;
                yield return Aerial("32_sphere_" + new[] { "eye", "emoji", "moon", "plasma", "earth" }[i], sc + new Vector3(-250, 40, -90), sc + Vector3.up * 10);
            }
        yield return Aerial("33_floodlit_night", new Vector3(-560, 45, -1950), new Vector3(-840, 60, -1900));
        timeOfDay = 17.9f; yield return new WaitForSeconds(1f);
        yield return Aerial("34_sunset_street", World.spawn + Vector3.up * 1.7f, new Vector3(-640, 60, -2330));
        timeOfDay = 12.5f; yield return new WaitForSeconds(1f);
        yield return Aerial("35_planet_hollywood", new Vector3(-560, 60, -2100), new Vector3(-326, 65, -2252));
        yield return Aerial("36_luxor_black_glass", new Vector3(-520, 60, -3550), new Vector3(-750, 45, -3760));
        // photo-scanned ground and walls up close
        int re = World.NearestEdge(World.spawn, 80, true, 5, out float rt, out _);
        if (re >= 0)
        {
            var ed = World.edges[re]; var rp = ed.At(rt);
            yield return Aerial("37_road_close", rp + Vector3.up * 1.0f, rp + ed.dir * 7f + Vector3.up * .1f);
        }
        yield return Aerial("38_sidewalk_close", World.spawn + Vector3.up * 1.3f, World.spawn + Quaternion.Euler(0, World.spawnYaw, 0) * Vector3.forward * 4f);
        yield return Aerial("39_desert", new Vector3(World.BX + 220, 5f, 0), new Vector3(World.BX + 420, 0f, 160));
        if (World.NearestWall(World.spawn, 400, 10, out var wp2, out var wn2, out _))
            yield return Aerial("40_stucco_wall", wp2 + wn2 * 2.6f + Vector3.up * 7.2f, wp2 + Vector3.up * 7f + Vector3.Cross(Vector3.up, wn2) * 1.6f);
        yield return Aerial("41_roofs", World.spawn + new Vector3(60, 170, 120), World.spawn + new Vector3(230, 8, 190));
        foreach (var pd in Ped.all)
        {
            if (!pd || pd.cop) continue; Renderer cap = null; foreach (var r in pd.GetComponentsInChildren<Renderer>()) if (r.name == "Acc_Cap" && r.enabled && r.gameObject.activeInHierarchy) cap = r;
            if (!cap) continue;
            rig.overrideOn = true;
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { var tr = pd.transform; rig.ovPos = tr.position + tr.forward * .75f + tr.right * .35f + Vector3.up * 1.72f; rig.ovLook = tr.position + Vector3.up * 1.62f; yield return null; }
            yield return Shot("42_cap"); rig.overrideOn = false; break;
        }
        var pkc = Car.Spawn(CarType.Pickup, heroCar.transform.position + heroCar.transform.forward * 11, heroCar.transform.eulerAngles.y, new Color(.10f, .16f, .30f)); pkc.handbrake = true; yield return new WaitForSeconds(1f); var pt = pkc.transform;
        yield return Aerial("43_pickup_front", pt.position + pt.forward * 6.2f + pt.right * 3.6f + Vector3.up * 1.9f, pt.position + Vector3.up * .7f);
        yield return Aerial("44_pickup_rear", pt.position - pt.forward * 6.4f - pt.right * 3.2f + Vector3.up * 2.4f, pt.position + Vector3.up * .7f);
        int bj = -1; float bjd = 1e9f; for (int i = 0; i < World.junctions.Count; i++) { float d = D2(World.junctions[i].c, World.spawn); if (d < bjd) { bjd = d; bj = i; } }
        if (bj >= 0)
        {
            var ed = World.edges[World.junctions[bj].app[0]]; var sp = ed.pb - ed.dir * 26 + ed.right * ed.LaneOffset(0); Debug.Log($"[AUTOTEST] junction {World.junctions[bj].c} approaches {World.junctions[bj].app.Count}");
            yield return Aerial("45_signals_day", sp + Vector3.up * 1.9f, ed.pb + ed.dir * 22 + Vector3.up * 4.5f); yield return Aerial("46_signals_above", World.junctions[bj].c + new Vector3(-34, 30, -40), World.junctions[bj].c);
            timeOfDay = 21f; yield return new WaitForSeconds(1.5f); yield return Aerial("47_signals_night", sp + Vector3.up * 1.9f, ed.pb + ed.dir * 22 + Vector3.up * 4.5f); timeOfDay = 12.5f; yield return new WaitForSeconds(1f);
        }
        if (World.GravelRoof(World.spawn, out var gr)) yield return Aerial("48_gravel_roof", gr + new Vector3(-3.5f, 2.2f, -4.5f), gr + new Vector3(1.5f, 0, 2f));
        if (World.NearestWall(World.spawn + new Vector3(900, 0, 300), 600, 5, out var wp3, out var wn3, out _)) yield return Aerial("49_paved_block", wp3 + wn3 * 34 + Vector3.up * 15f, wp3 + Vector3.up * 1f);
        player.Teleport(World.spawn, World.spawnYaw); rig.yaw = World.spawnYaw; rig.pitch = 14; rig.far = false; yield return new WaitForSeconds(1.5f);
        SetPaused(true); yield return null; yield return null; yield return Shot("22_settings"); SetPaused(false);
        Gfx.Set(GfxLevel.Low); yield return new WaitForSeconds(3f); yield return Shot("23_gfx_low");
        Gfx.Set(GfxLevel.Ultra); yield return new WaitForSeconds(3f); yield return Shot("24_gfx_ultra");
        Gfx.Set(GfxLevel.High);
        Debug.Log("[AUTOTEST] done"); yield return new WaitForSeconds(.5f);
        Application.Quit();
    }
}
