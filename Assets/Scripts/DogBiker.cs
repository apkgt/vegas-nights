using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// BIKER DOG: a dog in goggles and a red bandana riding a red motorcycle round the city. He keeps to his lane, stops behind cars,
// leans into the corners, barks at you if you stand in the road, pulls a wheelie now and then, and runs over whoever does not move.
public static class DogBiker
{
    static Game G => Game.I;
    static GameObject bike; static Transform body, wheelF, wheelR, tail, tongue, head; static AudioSource engine;
    static int e = -1, lane; static float s, speed, lean, nextT = 15, relocT, barkT, wheelieT, wheelie, spin, yawPrev, hitT; static Vector3 pos; public static bool forceNear, chase; public static int honks, runOver, wheelies;
    public static bool On => bike; public static Vector3 Pos => bike ? bike.transform.position : Vector3.zero; public static float Speed => speed;
    public static readonly Color TAN = new Color(1f, .78f, .45f);
    static readonly string[] BARKS = { "WOOF! Outta the road!", "BARK BARK! Move it, human!", "Grrr... beep beep!", "Woof woof! Born to ride!", "Arf! Nice shoes. MOVE." };

    public static void Init() { if (bike) Object.Destroy(bike); bike = null; e = -1; nextT = Random.Range(12f, 28f); honks = runOver = wheelies = 0; chase = false; }
    public static void Test() { forceNear = true; nextT = 0; }
    public static bool Blip(out Vector3 at) { at = Pos; return On; }
    public static void Wheelie() { wheelieT = 3.2f; wheelies++; }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return;
        if (!bike) { nextT -= dt; if (nextT <= 0) { if (G.busy || Gfx.testing && !forceNear) nextT = 10; else Spawn(); } return; }
        float dp = Flat(G.PlayerPos - pos);
        relocT -= dt; if (relocT <= 0) { relocT = 3; if (dp > 380 && !chase && !G.NpcSees(pos)) Place(90, 220, true); }
        if (e < 0) return; Ride(dt);
    }
    public static void Spawn() { if (!bike) Build(); if (!Place(forceNear ? 14 : 70, forceNear ? 40 : 170, false)) { nextT = 4; Object.Destroy(bike); bike = null; return; } Debug.Log($"[DOG] biker dog at {pos}"); }
    public static bool Place(float a, float b, bool hidden)
    {
        for (int k = 0; k < 12; k++)
        {
            int ne = World.RandomEdgeNear(G.PlayerPos, a, b); if (ne < 0 || !World.edges[ne].traffic) continue; var E = World.edges[ne]; float t = Random.Range(0, E.len);
            var p = E.At(t); if (hidden && G.NpcSees(p)) continue;
            e = ne; lane = 0; s = t; speed = 4; pos = At(e, s); bike.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(E.dir)); yawPrev = bike.transform.eulerAngles.y; return true;
        }
        return false;
    }
    static Vector3 At(int ed, float t) { var E = World.edges[ed]; var p = E.At(Mathf.Clamp(t, 0, E.len)) + E.right * E.LaneOffset(Mathf.Min(lane, E.lanes - 1)); if (Physics.Raycast(p + Vector3.up * 3, Vector3.down, out var h, 8, Game.GroundMask, QueryTriggerInteraction.Ignore)) p.y = h.point.y; return p; }

    static void Ride(float dt)
    {
        var E = World.edges[e]; float want = Mathf.Min(E.speed, 16) * (chase ? 1.5f : 1.1f); var f = bike.transform.forward; var r = bike.transform.right; float gap = 99; bool you = false;
        foreach (var c in Car.all) { if (!c) continue; var d = c.transform.position - pos; float ah = Vector3.Dot(d, f); if (ah < 0 || ah > 20 || Mathf.Abs(Vector3.Dot(d, r)) > 2.2f) continue; gap = Mathf.Min(gap, ah - 2.5f); }
        if (!G.player.InCar) { var d = G.PlayerPos - pos; float ah = Vector3.Dot(d, f); if (ah > 0 && ah < 12 && Mathf.Abs(Vector3.Dot(d, r)) < 1.4f) { gap = Mathf.Min(gap, ah); you = true; } }
        if (gap < 20) want = Mathf.Min(want, Mathf.Max(0, (gap - 4) * 1.3f));
        if (you && speed < 3 && Time.time > barkT) { barkT = Time.time + 5; honks++; G.hud.Say("BIKER DOG", BARKS[Random.Range(0, BARKS.Length)]); if (Sfx.Horn) Sfx.At(Sfx.Horn, pos, .7f, 1.6f, 60); }
        speed = Mathf.MoveTowards(speed, want, (want > speed ? 3.5f : 10) * dt);
        s += speed * dt;
        while (s > World.edges[e].len) { s -= World.edges[e].len; int n = CarAI.PickNext(e, null); if (n < 0) { Place(40, 120, false); return; } e = n; }
        var to = At(e, s); pos = Vector3.Lerp(pos, to, 1 - Mathf.Exp(-dt * 7)); var dir = World.edges[e].dir; dir.y = 0;
        var rot = Quaternion.RotateTowards(bike.transform.rotation, Quaternion.LookRotation(dir), (40 + speed * 9) * dt); float yaw = rot.eulerAngles.y, yawRate = Mathf.DeltaAngle(yawPrev, yaw) / Mathf.Max(dt, 1e-4f); yawPrev = yaw;
        lean = Mathf.Lerp(lean, Mathf.Clamp(-yawRate * speed * .03f, -28, 28), 1 - Mathf.Exp(-dt * 5));
        if (wheelieT <= 0 && speed > 10 && Random.value < dt * .02f) Wheelie();
        wheelieT -= dt; wheelie = Mathf.MoveTowards(wheelie, wheelieT > 0 && speed > 5 ? 1 : 0, dt * 1.6f);
        bike.transform.SetPositionAndRotation(pos, rot); body.localRotation = Quaternion.Euler(-wheelie * 24, 0, lean); body.localPosition = new Vector3(0, 0, -.72f) ;
        spin += speed / .33f * Mathf.Rad2Deg * dt; wheelF.localRotation = wheelR.localRotation = Quaternion.Euler(spin, 0, 0);
        if (tail) tail.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 11) * 25, 0); if (tongue) tongue.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 17) * 10, Mathf.Sin(Time.time * 9) * 12, 0);
        if (head) head.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * .7f) * 14 + (you ? 0 : 0), lean * -.4f);
        if (engine) { engine.pitch = .8f + speed * .06f; engine.volume = .25f + speed * .012f; }
        // whoever is in the way when he is going fast goes flying
        hitT -= dt; if (speed > 6 && hitT <= 0)
        {
            var front = pos + f * 1f + Vector3.up * .8f;
            if (!G.player.InCar && !G.player.IsDown && (G.PlayerPos + Vector3.up - front).sqrMagnitude < 1.1f * 1.1f) { hitT = 2; runOver++; G.player.Collapse(f * speed * .5f + Vector3.up * 3.5f, false); G.Hurt(8); G.hud.Toast("YOU GOT RUN OVER BY A DOG ON A MOTORCYCLE", TAN); G.hud.Say("BIKER DOG", "WOOF! Told ya to move!"); speed *= .5f; }
            foreach (var q in Ped.all) { if (!q || q.Dead || q.Down || q.st == Ped.State.Ride) continue; if ((q.Center - front).sqrMagnitude < 1f) { hitT = 1; runOver++; q.Knock(f * speed * .55f + Vector3.up * 3, Random.insideUnitSphere * 4); speed *= .6f; break; } }
        }
    }

    // ------------------------------------------------------------------ the model: a red motorcycle along +z, the dog on top
    static void Build()
    {
        bike = new GameObject("Biker Dog"); var T = bike.transform; var b = new GameObject("bike").transform; b.SetParent(T, false); body = b; b.localPosition = new Vector3(0, 0, -.72f);
        var root = new GameObject("lean").transform; root.SetParent(b, false); root.localPosition = new Vector3(0, 0, .72f);
        Material red = Mats.Lit(new Color(.75f, .06f, .05f), .85f, .2f), chrome = Mats.Lit(new Color(.85f, .86f, .88f), .92f, 1), rubber = Mats.Lit(new Color(.03f, .03f, .03f), .2f), dark = Mats.Lit(new Color(.12f, .12f, .13f), .5f, .6f), seat = Mats.Lit(new Color(.05f, .04f, .04f), .35f);
        Material fur = Mats.Lit(new Color(.74f, .52f, .3f), .2f), furD = Mats.Lit(new Color(.42f, .26f, .13f), .2f), black = Mats.Lit(new Color(.02f, .02f, .02f), .7f), band = Mats.Lit(new Color(.8f, .08f, .07f), .3f), pink = Mats.Lit(new Color(.95f, .45f, .55f), .6f), glass = Mats.Lit(new Color(.05f, .1f, .12f), .95f, .5f);
        Material lamp = Mats.Emissive(new Color(1, .95f, .8f), new Color(4, 3.6f, 2.4f), .9f), tl = Mats.Emissive(new Color(.6f, .02f, .02f), new Color(3, .1f, .05f), .9f);
        wheelR = new GameObject("wheel R").transform; wheelR.SetParent(root, false); wheelR.localPosition = new Vector3(0, .33f, -.72f);
        wheelF = new GameObject("wheel F").transform; wheelF.SetParent(root, false); wheelF.localPosition = new Vector3(0, .33f, .74f);
        foreach (var w in new[] { wheelR, wheelF })
        {
            new Shape().Wheel(Vector3.zero, .33f, .13f, 24).Build("tyre", rubber, w); var hub = new Shape().Wheel(Vector3.zero, .2f, .14f, 18); for (int i = 0; i < 6; i++) { float a = i * 60 * Mathf.Deg2Rad; hub.Line(Vector3.zero, new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)) * .27f, .012f, 5); } hub.Build("rim", chrome, w);
        }
        var fr = new Shape();
        fr.Line(new Vector3(0, .33f, -.72f), new Vector3(0, .78f, -.22f), .03f).Line(new Vector3(0, .78f, -.22f), new Vector3(0, .95f, .5f), .035f).Line(new Vector3(0, .95f, .5f), new Vector3(0, .42f, .12f), .035f).Line(new Vector3(0, .42f, .12f), new Vector3(0, .33f, -.72f), .03f);
        fr.Line(new Vector3(.08f, 1.0f, .56f), new Vector3(.08f, .33f, .74f), .028f).Line(new Vector3(-.08f, 1.0f, .56f), new Vector3(-.08f, .33f, .74f), .028f);
        fr.Line(new Vector3(-.34f, 1.1f, .5f), new Vector3(.34f, 1.1f, .5f), .016f).Line(new Vector3(0, 1.0f, .55f), new Vector3(0, 1.1f, .5f), .02f);
        fr.Tube(s => new Vector3(.17f, .34f + .04f * s, .12f - .98f * s), s => .04f + .012f * s, 4, 10).Build("frame", chrome, root);
        new Shape().Box(new Vector3(0, .45f, -.02f), new Vector3(.28f, .3f, .42f), Quaternion.identity).Wheel(new Vector3(0, .45f, .1f), .14f, .34f, 14).Build("engine", dark, root);
        new Shape().Blob(new Vector3(0, .9f, .3f), new Vector3(.17f, .11f, .27f), Quaternion.Euler(-8, 0, 0)).Tube(s => new Vector3(0, .5f + .15f * Mathf.Sin(s * Mathf.PI), -.95f + .5f * s), s => .07f, 8, 10, 2.2f, .4f)
            .Tube(s => new Vector3(0, .55f + .1f * Mathf.Sin(s * Mathf.PI), .55f + .38f * s), s => .07f, 8, 10, 2.2f, .4f).Build("tank", red, root);
        new Shape().Blob(new Vector3(0, .83f, -.28f), new Vector3(.16f, .06f, .3f)).Ball(new Vector3(-.34f, 1.1f, .5f), .03f).Ball(new Vector3(.34f, 1.1f, .5f), .03f).Build("seat", seat, root);
        new Shape().Blob(new Vector3(0, .98f, .72f), new Vector3(.09f, .09f, .05f)).Build("lamp", lamp, root); new Shape().Box(new Vector3(0, .72f, -.86f), new Vector3(.12f, .05f, .03f), Quaternion.identity).Build("tail light", tl, root);
        // the dog: sits upright on the seat, paws on the bars, goggles, a red bandana, a wagging tail and his tongue out in the wind
        var dog = new GameObject("dog").transform; dog.SetParent(root, false);
        new Shape().Blob(new Vector3(0, 1.12f, -.2f), new Vector3(.17f, .26f, .16f), Quaternion.Euler(18, 0, 0)).Blob(new Vector3(0, .9f, -.24f), new Vector3(.18f, .12f, .2f))
            .Tube(s => new Vector3(.12f, 1.27f - .2f * s, -.07f + .57f * s), s => .048f, 6, 8).Tube(s => new Vector3(-.12f, 1.27f - .2f * s, -.07f + .57f * s), s => .048f, 6, 8)
            .Ball(new Vector3(.3f, 1.1f, .5f), .055f).Ball(new Vector3(-.3f, 1.1f, .5f), .055f)
            .Tube(s => new Vector3(.16f, .88f - .2f * s, -.2f + .3f * s), s => .06f, 4, 8).Tube(s => new Vector3(.18f, .68f - .2f * s, .1f), s => .045f, 3, 8).Ball(new Vector3(.19f, .47f, .14f), .05f)
            .Tube(s => new Vector3(-.16f, .88f - .2f * s, -.2f + .3f * s), s => .06f, 4, 8).Tube(s => new Vector3(-.18f, .68f - .2f * s, .1f), s => .045f, 3, 8).Ball(new Vector3(-.19f, .47f, .14f), .05f)
            .Build("dog body", fur, dog);
        new Shape().Blob(new Vector3(0, 1.36f, -.06f), new Vector3(.15f, .045f, .14f)).Tube(s => new Vector3(0, 1.33f - .1f * s, .06f + .03f * s), s => .05f * (1 - s * .7f), 4, 8, 1, .4f).Build("bandana", band, dog);
        head = new GameObject("head").transform; head.SetParent(dog, false); head.localPosition = new Vector3(0, 1.44f, -.04f);
        new Shape().Blob(new Vector3(0, .06f, 0), new Vector3(.13f, .12f, .14f)).Blob(new Vector3(0, .02f, .14f), new Vector3(.065f, .06f, .1f)).Build("head", fur, head);
        new Shape().Blob(new Vector3(.12f, .06f, -.02f), new Vector3(.035f, .1f, .06f), Quaternion.Euler(0, 0, 20)).Blob(new Vector3(-.12f, .06f, -.02f), new Vector3(.035f, .1f, .06f), Quaternion.Euler(0, 0, -20)).Build("ears", furD, head);
        new Shape().Ball(new Vector3(0, .05f, .24f), .028f).Line(new Vector3(-.13f, .12f, .04f), new Vector3(.13f, .12f, .04f), .012f).Build("nose", black, head);
        new Shape().Blob(new Vector3(.05f, .12f, .12f), new Vector3(.035f, .03f, .02f)).Blob(new Vector3(-.05f, .12f, .12f), new Vector3(.035f, .03f, .02f)).Build("goggles", glass, head);
        tongue = new GameObject("tongue").transform; tongue.SetParent(head, false); tongue.localPosition = new Vector3(.02f, -.02f, .19f); new Shape().Blob(new Vector3(0, -.01f, .04f), new Vector3(.025f, .008f, .05f), Quaternion.Euler(30, 0, 0)).Build("tongue", pink, tongue);
        tail = new GameObject("tail").transform; tail.SetParent(dog, false); tail.localPosition = new Vector3(0, .92f, -.4f); new Shape().Tube(s => new Vector3(0, .18f * Mathf.Sin(s * 1.6f), -.25f * s), s => .04f * (1 - s * .6f), 8, 8).Build("tail", fur, tail);
        foreach (var r in bike.GetComponentsInChildren<Renderer>()) r.gameObject.layer = Game.LProp;
        if (Sfx.EngSport || Sfx.Engine) { engine = bike.AddComponent<AudioSource>(); engine.clip = Sfx.EngSport ? Sfx.EngSport : Sfx.Engine; engine.loop = true; engine.spatialBlend = 1; engine.minDistance = 4; engine.maxDistance = 70; engine.volume = .3f; engine.Play(); }
    }
}
