using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Small things that make it real:
//  - ATMs by the doors of marts and casinos, their screens behind a privacy filter (Vegas/PrivacyScreen): bright from the front, black
//    glass from the side.
//  - A guyed radio mast with its lattice, guy wires and anchors, red lights that blink, a shelter and a cable bridge, copper grounding
//    cables clamped to every leg and run to ground rods, base plates held down with lug nuts.
//  - Sunlight that bounces: standing under a roof (a garage, a car port, a parking deck) in daylight, the sunny ground outside the
//    opening throws warm light in.
//  - Reflections of the street you stand in: a box-projected probe at street level around the player (cars included), so windows,
//    paint, sunglasses and wet asphalt mirror what is really next to them; the big probe above keeps the sky and the far city.
public static class Details
{
    static Game G => Game.I;
    class Spot { public StoreSpot s; public GameObject go; public bool tried; }
    static readonly List<Spot> spots = new List<Spot>(); static readonly List<Renderer> beacons = new List<Renderer>(); static readonly List<Light> beaconLights = new List<Light>();
    public static int ATMs, Nuts, GroundCables, Wires; public static Transform tower; public static ReflectionProbe street; public static Light bounce; public static float BounceNow => bounce ? bounce.intensity : 0; public static bool UnderRoof;
    static float atmT, towerT, probeT, bounceT, blinkT, bounceGoal; static Vector3 probeCell = Vector3.one * 1e9f; static int towerTries; static Material mBody, mTrim, mKey, mGreen, mSlot, mScreen, mSteel, mGalv, mConcrete, mCopper, mRed, mRedOff, mHut, mWire; static Texture2D screenTex; static Font font;

    public static GameObject NearestATM(Vector3 p) { GameObject best = null; float bd = 1e12f; foreach (var s in spots) if (s.go) { float d = (s.go.transform.position - p).sqrMagnitude; if (d < bd) { bd = d; best = s.go; } } return best; }
    public static void Init()
    {
        foreach (var s in spots) if (s.go) Object.Destroy(s.go); spots.Clear(); if (tower) Object.Destroy(tower.gameObject); tower = null; beacons.Clear(); beaconLights.Clear(); ATMs = Nuts = GroundCables = Wires = 0; towerTries = 0; towerT = 3;
        foreach (var s in World.stores) if (s.kind == StoreKind.Mart || s.kind == StoreKind.Casino) spots.Add(new Spot { s = s });
        if (!street && Gfx.Q >= 1)
        {
            street = new GameObject("Street reflections").AddComponent<ReflectionProbe>(); street.mode = ReflectionProbeMode.Realtime; street.refreshMode = ReflectionProbeRefreshMode.ViaScripting; street.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            street.resolution = 128; street.size = new Vector3(96, 40, 96); street.center = new Vector3(0, 17, 0); street.boxProjection = true; street.importance = 2; street.blendDistance = 10; street.nearClipPlane = .3f; street.farClipPlane = 220; street.hdr = true;
            street.cullingMask = ~((1 << Game.LPlayer) | (1 << World.MapLayer) | (1 << Game.LFx) | (1 << Game.LRag) | (1 << Game.LPed)); street.clearFlags = ReflectionProbeClearFlags.Skybox;
        }
        probeCell = Vector3.one * 1e9f;
        if (!bounce) { bounce = new GameObject("Sun bounce").AddComponent<Light>(); bounce.type = LightType.Point; bounce.shadows = LightShadows.None; bounce.range = 13; bounce.intensity = 0; bounce.renderMode = LightRenderMode.ForcePixel; }
    }

    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; var pp = G.PlayerPos;
        if ((atmT -= dt) <= 0) { atmT = 1; foreach (var s in spots) if (!s.tried && (s.s.pos - pp).sqrMagnitude < 260 * 260) { s.tried = true; s.go = PlaceATM(s.s); } }
        if (!tower && (towerT -= dt) <= 0 && towerTries < 40) { towerT = 2; towerTries++; PlaceTower(pp); }
        blinkT += dt; bool on = Mathf.Repeat(blinkT, 1.6f) < .55f; for (int i = 0; i < beacons.Count; i++) if (beacons[i]) beacons[i].sharedMaterial = on ? mRed : mRedOff; foreach (var l in beaconLights) if (l) l.enabled = on && G.night > .2f;
        Street(dt, pp); Bounce(dt);
    }

    // ------------------------------------------------------------------ reflections of the street
    static void Street(float dt, Vector3 pp)
    {
        if (!street) return; probeT -= dt; var cell = new Vector3(Mathf.Round(pp.x / 24) * 24, 0, Mathf.Round(pp.z / 24) * 24); float gy = pp.y - (G.player.InCar ? .5f : 0);
        if (Physics.Raycast(new Vector3(pp.x, pp.y + 2, pp.z), Vector3.down, out var h, 30, Game.GroundMask, QueryTriggerInteraction.Ignore)) gy = h.point.y; cell.y = gy;
        // a new block (or a new floor): move the box there at once; otherwise refresh it now and then for moving cars and the time of day
        bool moved = (cell - probeCell).sqrMagnitude > 4; if (moved || probeT <= 0) { if (moved) { probeCell = cell; street.transform.position = cell + Vector3.up * 1.7f; } probeT = moved ? 1.2f : 2.5f; street.RenderProbe(); }
    }

    // ------------------------------------------------------------------ sunlight bounced off the sunny ground into a covered space
    static readonly Vector3[] DIRS = new Vector3[12];
    static void Bounce(float dt)
    {
        if (!bounce) return; if ((bounceT -= dt) <= 0)
        {
            bounceT = .3f; bounceGoal = 0; UnderRoof = false; var sun = G.sun; var p = G.player.transform.position + Vector3.up * 1.3f;
            float elev = sun ? -sun.transform.forward.y : 0;
            if (sun && sun.enabled && elev > .06f && !G.player.InCar && Physics.Raycast(p, Vector3.up, out _, 8, Game.GroundMask, QueryTriggerInteraction.Ignore))
            {
                UnderRoof = true; int lit = 0; Vector3 sum = Vector3.zero, spot = Vector3.zero;
                for (int i = 0; i < DIRS.Length; i++)
                {
                    float a = i * Mathf.PI * 2 / DIRS.Length; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); if (Physics.Raycast(p, d, 5.5f, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    // through the opening: is the ground out there in the sun?
                    var o = p + d * 5; if (!Physics.Raycast(o + Vector3.up * 1.5f, Vector3.down, out var f, 8, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; if (Physics.Raycast(f.point + Vector3.up * .15f, -sun.transform.forward, 300, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    lit++; sum += d; spot += f.point;
                }
                if (lit > 0)
                {
                    var dir = sum.normalized; if (dir.sqrMagnitude < .1f) dir = (spot / lit - p).normalized; dir.y = 0; dir.Normalize();
                    // the light sits at the bright patch just inside the opening, low down, and spreads into the room
                    float into = 0; if (Physics.Raycast(p, dir, out var w, 9, Game.GroundMask, QueryTriggerInteraction.Ignore)) into = w.distance; else into = 4; var at = p + dir * Mathf.Min(into, 4) * .7f; at.y = p.y - .9f;
                    bounce.transform.position = at; bounceGoal = sun.intensity * .55f * Mathf.Clamp01(elev * 2.5f) * Mathf.Clamp01(lit / 4f);
                    var c = sun.color * new Color(.86f, .72f, .55f); bounce.color = c;
                }
            }
        }
        bounce.intensity = Mathf.MoveTowards(bounce.intensity, bounceGoal, dt * 2); bounce.enabled = bounce.intensity > .01f;
    }

    // ------------------------------------------------------------------ ATMs
    static void Kit()
    {
        if (mBody) return; mBody = Mats.Lit(new Color(.2f, .21f, .23f), .45f, .6f); mTrim = Mats.Lit(new Color(.62f, .64f, .66f), .7f, 1); mKey = Mats.Lit(new Color(.78f, .78f, .76f), .5f, .2f); mSlot = Mats.Lit(new Color(.02f, .02f, .02f), .3f);
        mGreen = Mats.Emissive(new Color(.1f, .55f, .35f), new Color(.15f, 1.6f, .8f)); mSteel = Mats.Lit(new Color(.55f, .56f, .58f), .55f, .9f); mGalv = Mats.Lit(new Color(.68f, .7f, .72f), .45f, .85f); mConcrete = Mats.Lit(new Color(.58f, .56f, .52f), .15f);
        mCopper = Mats.Lit(new Color(.78f, .45f, .24f), .62f, 1); mRed = Mats.Emissive(new Color(1, .1f, .05f), new Color(9, .4f, .2f)); mRedOff = Mats.Lit(new Color(.35f, .04f, .03f), .7f); mHut = Mats.Lit(new Color(.82f, .8f, .74f), .25f); mWire = Mats.Lit(new Color(.3f, .31f, .32f), .5f, .8f);
        mScreen = G.mScreen ? new Material(G.mScreen) : Mats.Emissive(new Color(.1f, .3f, .6f), new Color(.3f, .8f, 1.6f)); mScreen.SetTexture("_MainTex", ScreenTex()); mScreen.SetTexture("_BaseMap", ScreenTex());
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }
    // the bank's welcome page: a blue screen, a header, four buttons, lines of small text
    static Texture2D ScreenTex()
    {
        if (screenTex) return screenTex; const int W = 256, H = 192; var px = new Color32[W * H]; var r = new System.Random(4);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float v = y / (float)H; Color c = Color.Lerp(new Color(.02f, .1f, .28f), new Color(.05f, .28f, .62f), v);
                if (y > H - 34 && y < H - 8 && x > 14 && x < W - 14) c = new Color(.92f, .95f, 1);                      // header bar
                bool btn = false; for (int b = 0; b < 4; b++) { int by = 24 + b * 30; if (y > by && y < by + 22 && (x > 10 && x < 104 || x > W - 104 && x < W - 10)) btn = true; }
                if (btn) c = new Color(.85f, .9f, .98f);
                px[y * W + x] = c;
            }
        // "text": rows of little dark blocks on the header and the buttons, light ones in the middle
        void Words(int x0, int x1, int y0, Color32 col) { int x = x0; while (x < x1 - 4) { int w = 3 + r.Next(9); for (int yy = y0; yy < y0 + 5; yy++) for (int xx = x; xx < Mathf.Min(x + w, x1); xx++) px[yy * W + xx] = col; x += w + 3; } }
        Words(40, W - 40, H - 24, new Color32(20, 40, 90, 255)); for (int b = 0; b < 4; b++) { int by = 24 + b * 30 + 9; Words(18, 96, by, new Color32(25, 45, 95, 255)); Words(W - 96, W - 18, by, new Color32(25, 45, 95, 255)); }
        for (int l = 0; l < 3; l++) Words(112, W - 112, 80 + l * 14, new Color32(200, 220, 255, 255));
        screenTex = Mats.Tex(W, H, px, false, false); screenTex.wrapMode = TextureWrapMode.Clamp; return screenTex;
    }
    static GameObject PlaceATM(StoreSpot s)
    {
        var away = World.FromRoad(s.pos); away.y = 0; if (away.sqrMagnitude < .1f) return null; away.Normalize(); var side = Vector3.Cross(Vector3.up, away);
        foreach (float sx in new[] { 2.6f, -2.6f, 3.6f, -3.6f })
            for (float back = 1.2f; back >= -.4f; back -= .4f)
            {
                var at = s.pos + side * sx + away * back; if (!Physics.Raycast(at + Vector3.up * 3, Vector3.down, out var h, 8, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; at.y = h.point.y;
                if (Physics.CheckBox(at + Vector3.up * .95f, new Vector3(.45f, .8f, .4f), Quaternion.LookRotation(-away), Game.GroundMask | (1 << Game.LProp), QueryTriggerInteraction.Ignore)) continue;
                // its back to a wall would be best, but free standing is fine too
                return BuildATM(at, -away);
            }
        return null;
    }
    public static GameObject BuildATM(Vector3 at, Vector3 front)
    {
        Kit(); var go = new GameObject("ATM"); go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(front, Vector3.up));
        var B = new MB(); B.BoxC(new Vector3(0, .78f, -.02f), new Vector3(.8f, 1.56f, .55f)); B.BoxC(new Vector3(0, 1.08f, .26f), new Vector3(.66f, .5f, .04f)); B.Build("body", mBody, go.transform, true);
        var T = new MB(); T.BoxC(new Vector3(0, 1.36f, .33f), new Vector3(.68f, .04f, .16f)); T.BoxR(new Vector3(-.33f, 1.14f, .34f), new Vector3(.03f, .44f, .14f), Quaternion.identity); T.BoxR(new Vector3(.33f, 1.14f, .34f), new Vector3(.03f, .44f, .14f), Quaternion.identity);
        T.BoxR(new Vector3(0, .9f, .33f), new Vector3(.4f, .03f, .2f), Quaternion.Euler(18, 0, 0)); T.BoxC(new Vector3(0, .02f, -.02f), new Vector3(.84f, .04f, .6f)); T.Build("trim", mTrim, go.transform, false);
        // the keypad: twelve keys on a sloping shelf
        var K = new MB(); var tilt = Quaternion.Euler(18, 0, 0); for (int row = 0; row < 4; row++) for (int col = 0; col < 3; col++) { var lp = new Vector3((col - 1) * .055f, .025f, (1.5f - row) * .042f); K.BoxR(new Vector3(0, .9f, .33f) + tilt * lp, new Vector3(.044f, .02f, .034f), tilt); }
        K.Build("keys", mKey, go.transform, false);
        var S = new MB(); S.BoxC(new Vector3(0, .7f, .265f), new Vector3(.32f, .035f, .02f)); S.BoxC(new Vector3(.2f, .98f, .275f), new Vector3(.09f, .02f, .03f)); S.Build("slots", mSlot, go.transform, false);
        var Gn = new MB(); Gn.BoxC(new Vector3(.2f, 1.0f, .282f), new Vector3(.1f, .012f, .02f)); Gn.BoxC(new Vector3(0, 1.66f, -.02f), new Vector3(.84f, .18f, .58f)); Gn.Build("light", mGreen, go.transform, false);
        // the screen under its hood, leaning back a little
        var sq = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(sq.GetComponent<Collider>()); sq.name = "screen"; sq.transform.SetParent(go.transform, false); sq.transform.localPosition = new Vector3(0, 1.1f, .325f); sq.transform.localRotation = Quaternion.Euler(8, 180, 0); sq.transform.localScale = new Vector3(.46f, .345f, 1);
        var sr = sq.GetComponent<MeshRenderer>(); sr.sharedMaterial = mScreen; sr.shadowCastingMode = ShadowCastingMode.Off;
        if (font) { var tg = new GameObject("ATM sign"); tg.transform.SetParent(go.transform, false); tg.transform.localPosition = new Vector3(0, 1.66f, .272f); tg.transform.localRotation = Quaternion.Euler(0, 180, 0); var tm = tg.AddComponent<TextMesh>(); tm.font = font; tm.text = "ATM  24h"; tm.fontSize = 64; tm.characterSize = .022f; tm.anchor = TextAnchor.MiddleCenter; tm.color = Color.white; tm.fontStyle = FontStyle.Bold; tg.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, .85f, 0); bc.size = new Vector3(.82f, 1.7f, .6f); Game.SetLayer(go, Game.LProp); ATMs++; return go;
    }

    // ------------------------------------------------------------------ the radio mast
    static void PlaceTower(Vector3 pp)
    {
        Vector3? best = null;
        if (World.Island)
        {
            // open flat ground near the airport, else near the player: everything within 32 m within a metre and a half of the middle
            var a = Airport.runways.Count > 0 ? Airport.tower : new Vector3(2329, 0, -5035); Vector3[] tries = { a + new Vector3(420, 0, 260), a + new Vector3(520, 0, -380), a + new Vector3(-260, 0, 620), a + new Vector3(640, 0, 700), pp + new Vector3(300, 0, 300), pp + new Vector3(-350, 0, 250), pp + new Vector3(250, 0, -320) };
            int start = towerTries % tries.Length; for (int k = 0; k < tries.Length && best == null; k++) { var t = tries[(start + k) % tries.Length]; if ((t - pp).sqrMagnitude > 2200 * 2200) continue; if (Flat(t, out float y)) best = new Vector3(t.x, y, t.z); }
        }
        else
        {
            // the old city: the highest dune in the desert north-east of the Strip
            float top = -1e9f; for (int i = 0; i < 160; i++) { float ang = i * .0393f, rad = 900 + (i % 8) * 140; var t = new Vector3(World.BX + Mathf.Cos(ang) * rad, 0, World.BZ * .3f + Mathf.Sin(ang) * rad); float y = World.GroundH(t.x, t.z); if (y > top) { top = y; best = new Vector3(t.x, y, t.z); } }
        }
        if (best.HasValue) { tower = BuildTower(best.Value).transform; Debug.Log($"[DETAILS] radio mast at {best.Value} (nuts {Nuts}, ground cables {GroundCables}, guy wires {Wires})"); }
    }
    static bool Flat(Vector3 c, out float y)
    {
        y = 0; if (!Physics.Raycast(new Vector3(c.x, 600, c.z), Vector3.down, out var h, 900, Game.GroundMask, QueryTriggerInteraction.Ignore)) return false; y = h.point.y; if (y < IslandTiles.Ocean + 2) return false;
        for (int i = 0; i < 16; i++) { float a = i * Mathf.PI / 8, r = i < 8 ? 14 : 32; var q = new Vector3(c.x + Mathf.Cos(a) * r, 600, c.z + Mathf.Sin(a) * r); if (!Physics.Raycast(q, Vector3.down, out var g, 900, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(g.point.y - y) > 1.5f) return false; }
        return true;
    }
    // a thin bar from a to b
    static void Bar(MB m, Vector3 a, Vector3 b, float t) { var d = b - a; if (d.sqrMagnitude < 1e-6f) return; m.BoxR((a + b) * .5f, new Vector3(t, t, d.magnitude), Quaternion.LookRotation(d)); }
    public static GameObject BuildTower(Vector3 at)
    {
        Kit(); var go = new GameObject("Radio mast"); go.transform.position = at; var T = go.transform; const float H = 92, S = 2.2f; const int SEG = 30;
        // three legs at the corners of a triangle, braced in a zigzag on every face
        var L = new MB(); Vector3[] leg = new Vector3[3]; for (int i = 0; i < 3; i++) { float a = i * Mathf.PI * 2 / 3 + Mathf.PI / 2; leg[i] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (S / Mathf.Sqrt(3)); }
        for (int i = 0; i < 3; i++) L.Cyl(leg[i] + Vector3.up * .5f, .06f, .05f, H - .5f, 6, true);
        float sh = (H - .5f) / SEG; for (int k = 0; k < SEG; k++) for (int i = 0; i < 3; i++) { var a = leg[i] + Vector3.up * (.5f + k * sh); var b = leg[(i + 1) % 3] + Vector3.up * (.5f + k * sh); Bar(L, a, b, .035f); Bar(L, (k & 1) == 0 ? a : b, ((k & 1) == 0 ? b : a) + Vector3.up * sh, .028f); }
        L.Build("lattice", mGalv, T, true, true);
        // antennas at the top: panels on arms, a whip, a dish halfway up
        var A = new MB(); for (int i = 0; i < 3; i++) { var o = leg[i].normalized; A.BoxR(Vector3.up * (H - 3) + o * 1.1f, new Vector3(.32f, 1.9f, .12f), Quaternion.LookRotation(o)); Bar(A, leg[i] + Vector3.up * (H - 3), leg[i] + o * .9f + Vector3.up * (H - 3), .06f); }
        A.Cyl(Vector3.up * H, .05f, .02f, 7, 6, true); A.Build("antennas", mHut, T, true, true);
        var Dsh = new MB(); Dsh.Cyl(Vector3.zero, .05f, .7f, .35f, 16, false, true); var dish = Dsh.Build("dish", mHut, T, true, true); dish.transform.localPosition = leg[0] * 1.3f + Vector3.up * 48; dish.transform.localRotation = Quaternion.Euler(90, 30, 0);
        // red lights: 30, 60 and 92 m, blinking; the top one lights up the night
        for (int k = 1; k <= 3; k++) { float y = k == 3 ? H + 7.2f : k * 30; var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(g.GetComponent<Collider>()); g.name = "beacon"; g.transform.SetParent(T, false); g.transform.localPosition = (k == 3 ? Vector3.zero : leg[1] * 1.15f) + Vector3.up * y; g.transform.localScale = Vector3.one * (k == 3 ? .45f : .3f); var r = g.GetComponent<Renderer>(); r.sharedMaterial = mRed; r.shadowCastingMode = ShadowCastingMode.Off; beacons.Add(r); if (k == 3) { var l = g.AddComponent<Light>(); l.color = new Color(1, .12f, .05f); l.range = 45; l.intensity = 4; l.shadows = LightShadows.None; beaconLights.Add(l); } }
        // guy wires: three levels to three anchors 52 m out, each anchor a concrete block with a turnbuckle
        var W = new MB(); var An = new MB(); var Tb = new MB(); float[] lv = { 30, 60, 86 };
        for (int i = 0; i < 3; i++)
        {
            var o = leg[i].normalized; var anchor = o * 52; float gy = 0; if (Physics.Raycast(at + anchor + Vector3.up * 40, Vector3.down, out var gh, 120, Game.GroundMask, QueryTriggerInteraction.Ignore)) gy = gh.point.y - at.y; anchor.y = gy;
            An.BoxC(anchor + Vector3.up * .15f, new Vector3(1.6f, .6f, 1.6f)); Tb.BoxR(anchor + Vector3.up * .5f - o * .2f, new Vector3(.4f, .08f, .08f), Quaternion.LookRotation(o));
            foreach (float h in lv) { var top = leg[i] + Vector3.up * h; var lo = anchor + Vector3.up * .55f; Bar(W, top, lo, .028f); Wires++; Tb.BoxR(Vector3.Lerp(lo, top, 1.8f / Vector3.Distance(lo, top)), new Vector3(.07f, .07f, .5f), Quaternion.LookRotation(top - lo)); }
        }
        W.Build("guy wires", mWire, T, false, true); An.Build("anchors", mConcrete, T, true); Tb.Build("turnbuckles", mSteel, T, false, true);
        // the base: a concrete pier, a steel plate under every leg, four lug nuts on threaded studs on every plate
        var C = new MB(); C.BoxC(new Vector3(0, -.2f, 0), new Vector3(3.4f, .9f, 3.4f)); C.Build("pier", mConcrete, T, true);
        var P = new MB(); var N = new MB(); for (int i = 0; i < 3; i++)
        {
            P.BoxC(leg[i] + Vector3.up * .27f, new Vector3(.48f, .03f, .48f)); P.BoxC(leg[i] + Vector3.up * .38f, new Vector3(.16f, .2f, .16f));
            for (int n = 0; n < 4; n++) { var q = leg[i] + new Vector3(n % 2 == 0 ? -.17f : .17f, .285f, n < 2 ? -.17f : .17f); N.Cyl(q, .028f, .028f, .03f, 6, true); N.Cyl(q + Vector3.up * .03f, .011f, .011f, .04f, 8, true); Nuts++; }
        }
        P.Build("base plates", mSteel, T, false, true); N.Build("lug nuts", mGalv, T, false, true);
        // grounding: a copper cable clamped to each leg, sagging down to a ground rod a metre and a half out, and a ring between the rods
        var Cu = new MB(); Vector3[] rod = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            var o = leg[i].normalized; var clamp = leg[i] + Vector3.up * .75f + o * .07f; rod[i] = leg[i] + o * 1.9f + Vector3.up * .26f; Cu.BoxR(clamp, new Vector3(.12f, .06f, .05f), Quaternion.LookRotation(o));
            Vector3 prev = clamp; for (int s = 1; s <= 8; s++) { float t = s / 8f; var p = Vector3.Lerp(clamp, rod[i] + Vector3.up * .12f, t); p.y -= Mathf.Sin(t * Mathf.PI) * .14f; p += Vector3.Cross(o, Vector3.up) * Mathf.Sin(t * 6) * .02f; Bar(Cu, prev, p, .018f); prev = p; }
            Cu.Cyl(rod[i] - Vector3.up * .1f, .016f, .016f, .32f, 8, true); Cu.BoxC(rod[i] + Vector3.up * .14f, new Vector3(.06f, .05f, .06f)); GroundCables++;
        }
        for (int i = 0; i < 3; i++) Bar(Cu, rod[i] + Vector3.up * .02f, rod[(i + 1) % 3] + Vector3.up * .02f, .014f);
        Cu.Build("grounding", mCopper, T, false, true);
        // the equipment shelter and the cable bridge to the mast
        var Hs = new MB(); var hut = new Vector3(0, 0, -6.5f); Hs.BoxC(hut + Vector3.up * 1.35f, new Vector3(3.6f, 2.7f, 2.6f)); Hs.BoxC(hut + Vector3.up * 2.75f, new Vector3(3.8f, .1f, 2.8f)); Hs.Build("shelter", mHut, T, true);
        var Br = new MB(); Bar(Br, hut + new Vector3(0, 2.4f, 1.3f), leg[2] * 0 + new Vector3(0, 2.4f, -.7f), .3f); for (int k = 0; k < 3; k++) Bar(Br, hut + new Vector3(0, 0, 1.6f + k * 1.6f), hut + new Vector3(0, 2.3f, 1.6f + k * 1.6f), .08f); Br.BoxC(hut + new Vector3(-.9f, 1.0f, 1.31f), new Vector3(.9f, 2.0f, .04f)); Br.Build("bridge", mSteel, T, false, true);
        // a fence round the base
        var F = new MB(); const float FR = 9; for (int k = 0; k < 16; k++) { float a0 = k * Mathf.PI / 8, a1 = (k + 1) * Mathf.PI / 8; var p0 = new Vector3(Mathf.Cos(a0) * FR, 0, Mathf.Sin(a0) * FR); var p1 = new Vector3(Mathf.Cos(a1) * FR, 0, Mathf.Sin(a1) * FR); F.Cyl(p0, .035f, .035f, 2.1f, 6, true); Bar(F, p0 + Vector3.up * 2.05f, p1 + Vector3.up * 2.05f, .03f); Bar(F, p0 + Vector3.up * 1.0f, p1 + Vector3.up * 1.0f, .02f); }
        F.Build("fence", mGalv, T, false, true);
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) if (r.name != "pier" && r.name != "shelter" && r.name != "lattice" && r.name != "anchors") r.shadowCastingMode = ShadowCastingMode.Off;
        var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, H * .5f, 0); col.size = new Vector3(S, H, S); var hc = go.AddComponent<BoxCollider>(); hc.center = hut + Vector3.up * 1.35f; hc.size = new Vector3(3.6f, 2.7f, 2.6f);
        return go;
    }
}
