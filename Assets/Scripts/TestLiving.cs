using System.Collections;
using UnityEngine;

// The living city, tested on the island (part of -isle): people that are all different, a workout and sweat, dents from fists and
// feet, a lorry's gust, a bottle drunk down and tossed, bruises where a body hits, wet and muddy prints, glass underfoot, tyre marks
// that stay, splashes from a wheel, the airport (landing, go-around for a car on the runway, a departure held, a take-off), an ATM
// from the front and the side, the radio mast, sunlight bounced under a roof, and the driver behind at a green light.
public partial class Game
{
    static float GroundAt(Vector3 p) => Physics.Raycast(new Vector3(p.x, p.y + 60, p.z), Vector3.down, out var h, 260, GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : p.y;
    IEnumerator Cam(Vector3 pos, Vector3 look, float wait = .8f, float fov = 60) { rig.overrideOn = true; rig.ovPos = pos; rig.ovLook = look; rig.ovFov = fov; yield return new WaitForSeconds(wait); }
    void CamOff() { rig.overrideOn = false; rig.ovFov = 60; }
    void Walk(Vector3 dir, float pace) { player.ctlMove = dir; player.testPace = pace; }
    void Stand() { player.ctlMove = Vector3.zero; player.testPace = 0; }

    IEnumerator LivingTest()
    {
        var p = player; if (p.InCar) p.ExitCar(true); CamOff(); timeOfDay = 13; yield return new WaitForSeconds(1.5f);
        // a long, flat, quiet road to work by
        int be = -1; foreach (var q in World.edges) if (q.traffic && q.cls >= 2 && q.cls <= 4 && q.len > 120 && q.ys == null && q.sig < 0 && World.InBounds(q.pa, 0)) { int i = World.edges.IndexOf(q); if (be < 0 || q.len > World.edges[be].len) be = i; }
        if (be < 0) be = 0; var E = World.edges[be]; float s = E.len * .5f; Vector3 Kerb(float at, float off) { var k = E.At(at) + E.right * (E.halfW + off); k.y = GroundAt(k) + .05f; return k; }
        float yaw = Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg; p.Teleport(Kerb(s, 2), yaw); yield return new WaitForSeconds(2);

        // ---- people: no two alike
        int twins = BodyLife.Twins(); Check("people are all different", BodyLife.Varied > 0 && twins == 0, $"{BodyLife.Varied} varied, {BodyLife.Rerolled} rolled again, {twins} twins, {BodyLife.Shades} in sunglasses, {Ped.all.Count} people");

        // ---- a workout: squats, and the sweat comes up
        float sw0 = BodyLife.SweatOf(p.body); BodyLife.StartWorkout(); yield return new WaitForSeconds(10);
        var head = p.body.Bone("head"); var hp = head ? head.position : p.transform.position + Vector3.up * 1.6f;
        yield return Cam(hp + p.transform.forward * 1.1f + p.transform.right * .4f + Vector3.up * .05f, hp - Vector3.up * .35f, .5f, 45); yield return Shot("live_01_sweat"); CamOff();
        float sw1 = BodyLife.SweatOf(p.body); Check("a workout brings out sweat", BodyLife.Reps > 0 && sw1 > sw0 + .1f, $"{BodyLife.Reps} squats, sweat {sw0:0.00} -> {sw1:0.00}");
        Walk(E.dir, 1.2f); yield return new WaitForSeconds(.6f); Stand(); Check("moving ends the workout", !BodyLife.WorkingOut);

        // ---- a parked car: punched, kicked, stood on
        var cp = Kerb(s + 8, -1.4f); var tc = Car.Spawn(CarType.Sedan, cp + Vector3.up * .3f, yaw, new Color(.55f, .08f, .08f)); yield return new WaitForSeconds(1.2f);
        var side = tc.transform.position - tc.transform.right * (tc.halfWidth + .75f); side.y = GroundAt(side) + .05f; float fy = Mathf.Atan2(tc.transform.right.x, tc.transform.right.z) * Mathf.Rad2Deg;
        p.Teleport(side, fy); rig.yaw = fy; yield return new WaitForSeconds(1);
        int d0 = tc.dmg ? tc.dmg.Dents : 0, h0 = Feel.CarHits; for (int i = 0; i < 4; i++) { p.transform.rotation = Quaternion.Euler(0, fy, 0); rig.yaw = fy; p.ctlFirePressed = true; yield return new WaitForSeconds(.9f); }
        Check("punches dent a car where they land", Feel.CarHits > h0 && tc.dmg && tc.dmg.Dents > d0, $"{Feel.CarHits - h0} blows landed, {(tc.dmg ? tc.dmg.Dents - d0 : 0)} dents");
        yield return Cam(side + Vector3.up * 1.4f - tc.transform.right * .4f + tc.transform.forward * 1.6f, tc.transform.position + Vector3.up * .7f, .4f, 50); yield return Shot("live_02_dents"); CamOff();
        int st0 = Feel.Stomps; p.Teleport(tc.transform.position + Vector3.up * 2.2f, yaw); yield return new WaitForSeconds(1.5f);
        bool onTop = !p.IsDown && p.transform.position.y > tc.transform.position.y + .6f && CarTop.Standing(tc, p.transform.position);
        Walk(tc.transform.forward, 1.0f); yield return new WaitForSeconds(1.2f); Walk(-tc.transform.forward, 1.0f); yield return new WaitForSeconds(1.2f); Stand();
        Check("you can stand and walk on a car, and it dents underfoot", onTop && Feel.Stomps > st0, $"on top {onTop}, y {p.transform.position.y - tc.transform.position.y:0.00} above the car, {Feel.Stomps - st0} steps dented");
        yield return Cam(tc.transform.position + tc.transform.forward * 5 + Vector3.up * 3.2f + tc.transform.right * 3, p.transform.position, .3f); yield return Shot("live_03_on_car"); CamOff();
        p.Teleport(Kerb(s, 2), yaw); yield return new WaitForSeconds(1);

        // ---- a body that falls hard: bruises and grazes where it hit
        int m0 = BodyMarks.Made; p.Collapse(-E.right * 7 + Vector3.up * 2.5f, false); yield return new WaitForSeconds(2.2f);
        var hipsT = p.body.Bone("hips"); var bp = hipsT ? hipsT.position : p.transform.position; yield return Cam(bp + Vector3.up * 1.3f + E.dir * 1.2f, bp, .3f, 50); yield return Shot("live_04_marks"); CamOff();
        Check("a hard fall leaves marks where the body hit", BodyMarks.Made > m0 && BodyMarks.On(p.body) > 0, $"{BodyMarks.Made - m0} marks: {BodyMarks.Bruises} bruises, {BodyMarks.Grazes} grazes, {BodyMarks.Cuts} cuts; car dents from bodies {BodyMarks.CarDents}");
        yield return new WaitForSeconds(4); BodyMarks.Heal(p.body);

        // ---- a puddle, then wet prints; glass that crunches
        var here = Kerb(s - 10, 2); p.Teleport(here, yaw); yield return new WaitForSeconds(1); Feet.Spill(here + E.dir * 1.5f, 2.2f); int w0 = Feet.WetPrints, sp0 = Feet.Splashes;
        Walk(E.dir, 1.3f); yield return new WaitForSeconds(6); Stand();
        yield return Cam(p.transform.position - E.dir * 1 + Vector3.up * 2.2f + E.right * 1.5f, p.transform.position - E.dir * 4, .3f); yield return Shot("live_05_wet_prints"); CamOff();
        Check("a puddle leaves wet footprints after it", Feet.Splashes > sp0 && Feet.WetPrints > w0, $"{Feet.Splashes - sp0} splashes, {Feet.WetPrints - w0} wet prints, {Feet.PuddleCount} puddles near");
        int c0 = Feet.Crunches; Feet.GlassAt(p.transform.position + E.dir * 1.5f, 1.6f); Walk(E.dir, 1.2f); yield return new WaitForSeconds(3); Stand();
        Check("broken glass crunches underfoot", Feet.Crunches > c0, $"{Feet.Crunches - c0} crunches");

        // ---- a car sliding: tyre marks that stay, and a splash where a wheel spins in water
        var slideAt = E.At(s - 40) + E.right * E.LaneOffset(0); slideAt.y = GroundAt(slideAt) + .5f; var sc = Car.Spawn(CarType.Sedan, slideAt, yaw, Color.white); yield return new WaitForSeconds(1);
        Feet.Spill(sc.transform.position + E.dir * 4, 4); int k0 = Fx.SkidQuads, ws0 = Feet.WheelSplashes;
        for (float t = 0; t < 1.6f && sc; t += Time.fixedDeltaTime) { var v = E.dir * 9 + E.right * 7; v.y = sc.rb.linearVelocity.y; sc.rb.linearVelocity = v; sc.rb.angularVelocity = Vector3.up * 2.5f; yield return new WaitForFixedUpdate(); }
        yield return new WaitForSeconds(1); int marks = Fx.SkidQuads - k0;
        yield return Cam(slideAt + Vector3.up * 7 - E.right * 6 - E.dir * 6, slideAt + E.dir * 6, .3f); yield return Shot("live_06_tyre_marks"); CamOff();
        Check("a slide leaves tyre marks", marks > 0, $"{marks} pieces of mark");
        Check("a sliding wheel throws water out of a puddle", Feet.WheelSplashes > ws0, $"{Feet.WheelSplashes - ws0} wheel splashes");
        float tod = timeOfDay; timeOfDay = Mathf.Repeat(timeOfDay + 14, 24); yield return new WaitForSeconds(3); Check("the tyre marks are still there the next day", Fx.SkidQuads >= k0 + marks, $"{Fx.SkidQuads} pieces of mark kept"); timeOfDay = tod;

        // ---- a lorry on the motorway: the gust as it passes
        int me = -1; foreach (var q in World.edges) if (Semis.Motorway(q) && q.len > 260 && q.ys == null) { int i = World.edges.IndexOf(q); if (me < 0 || q.len > World.edges[me].len) me = i; }
        if (me >= 0)
        {
            var M = World.edges[me]; var stand = M.At(M.len * .75f) + M.right * (M.halfW + 1.2f); stand.y = GroundAt(stand) + .05f; p.Teleport(stand, Mathf.Atan2(-M.right.x, -M.right.z) * Mathf.Rad2Deg); yield return new WaitForSeconds(1.5f);
            int g0 = Feel.Gusts; var truck = Semis.Spawn(me, M.len * .75f - 150, Mathf.Max(0, M.lanes - 1), 27); Vector3 at0 = p.transform.position; bool shot = false;
            for (float t = 0; t < 12 && Feel.Gusts == g0; t += .1f) { if (!shot && truck && Vector3.Distance(truck.transform.position, stand) < 35) { shot = true; yield return Shot("live_07_lorry"); } yield return new WaitForSeconds(.1f); }
            Debug.Log($"[TEST] lorry: player at {p.transform.position}, stand {stand}, lorry {(truck ? truck.transform.position.ToString() : "gone")}, lanes {M.lanes}, halfW {M.halfW:0.0}");
            yield return new WaitForSeconds(1); float pushed = Vector3.Distance(Flat(p.transform.position), Flat(at0));
            Check("a passing lorry's gust shoves you", truck && Feel.Gusts > g0, $"{Feel.Gusts - g0} gusts, last {Feel.LastGust:0.00}, moved {pushed:0.00} m, {Semis.all.Count} lorries");
        }
        else Check("there is a motorway for the lorries", false);

        // ---- a bottle of soda: it empties as you drink, then you toss it and it breaks
        p.Teleport(Kerb(s, 2), yaw); yield return new WaitForSeconds(1); Drinks.GivePlayer(); yield return new WaitForSeconds(1.5f);
        var bt = Drinks.playerBottle; float l0 = bt ? bt.level : -1; for (int i = 0; i < 4; i++) { BodyPose.On(p.body).Sip(); yield return new WaitForSeconds(2.4f); }
        hp = p.body.Bone("head") ? p.body.Bone("head").position : p.transform.position + Vector3.up * 1.6f; yield return Cam(hp + p.transform.forward * 1.2f - p.transform.right * .3f - Vector3.up * .25f, hp - Vector3.up * .45f + p.transform.right * .2f, .2f, 40); yield return Shot("live_08_bottle"); CamOff();
        float l1 = bt ? bt.level : -1; Check("the bottle empties as you drink", bt && l1 < l0 - .1f, $"level {l0:0.00} -> {l1:0.00}");
        int br0 = Drinks.Broken; if (bt) bt.level = .01f; yield return new WaitForSeconds(4); Check("an empty bottle is tossed and breaks", !Drinks.playerBottle && Drinks.Broken > br0, $"{Drinks.Broken - br0} broken");

        // ---- an ATM by a shop door, from in front and from the side
        StoreSpot shop = null; float sd = 1e12f; foreach (var st in World.stores) if (st.kind == StoreKind.Mart || st.kind == StoreKind.Casino) { float d = (st.pos - PlayerPos).sqrMagnitude; if (d < sd) { sd = d; shop = st; } }
        if (shop != null) { var sp2 = shop.pos; sp2.y = GroundAt(sp2) + .05f; p.Teleport(sp2 + World.FromRoad(shop.pos) * -3, yaw); }
        GameObject atm = null; for (int i = 0; i < 12 && !atm; i++) { yield return new WaitForSeconds(.5f); atm = Details.NearestATM(PlayerPos); if (atm && (atm.transform.position - PlayerPos).sqrMagnitude > 300 * 300) atm = null; }
        if (!atm) { var f = p.transform.forward; atm = Details.BuildATM(p.transform.position + f * 3, -f); }
        Check("ATMs stand by the shops", Details.ATMs > 0, $"{Details.ATMs} ATMs");
        var at = atm.transform; var scr = at.position + Vector3.up * 1.12f;
        p.Teleport(at.position + at.forward * 5 + at.right * 2, 0); yield return new WaitForSeconds(.5f);
        yield return Cam(scr + at.forward * .95f + Vector3.up * .25f, scr, .6f, 50); yield return Shot("live_09_atm_front");
        yield return Cam(scr + at.forward * .35f + at.right * .95f + Vector3.up * .15f, scr, .6f, 50); yield return Shot("live_10_atm_side"); CamOff();

        Check("a street-level reflection probe follows you", Details.street && Details.street.boxProjection, Details.street ? $"at {Details.street.transform.position}" : "none");

        // ---- the driver behind, at a green light
        yield return GreenLightTest();

        // ---- the airport: a landing, a go-around because of a car on the runway, a departure held, then one cleared
        yield return AirportTest();

        // ---- the radio mast near the airport
        for (int i = 0; i < 10 && !Details.tower; i++) yield return new WaitForSeconds(1);
        Check("a radio mast stands near the airport", Details.tower && Details.Nuts == 12 && Details.GroundCables == 3 && Details.Wires == 9, Details.tower ? $"at {Details.tower.position}: {Details.Nuts} lug nuts, {Details.GroundCables} ground cables, {Details.Wires} guy wires" : "none");
        if (Details.tower)
        {
            var tw = Details.tower.position; p.Teleport(tw + new Vector3(14, 0, 14) + Vector3.up * .2f, 0); yield return new WaitForSeconds(1.5f);
            yield return Cam(tw + new Vector3(70, 25, 90), tw + Vector3.up * 45, 1.2f, 60); yield return Shot("live_14_mast");
            yield return Cam(tw + new Vector3(1.9f, 1.5f, 1.7f), tw + Vector3.up * .3f, .6f, 55); yield return Shot("live_15_mast_base"); CamOff();
        }
        Stand(); CamOff();
    }

    // a garage with its door open toward the sun: three walls and a roof
    static GameObject Garage(Vector3 at, Vector3 sunDir)
    {
        var flat = -sunDir; flat.y = 0; if (flat.sqrMagnitude < .01f) flat = Vector3.forward; var go = new GameObject("test garage"); go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(flat.normalized));
        var m = Mats.Lit(new Color(.75f, .73f, .7f), .2f);
        void Box(Vector3 c, Vector3 size) { var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.transform.SetParent(go.transform, false); b.transform.localPosition = c; b.transform.localScale = size; b.GetComponent<Renderer>().sharedMaterial = m; }
        Box(new Vector3(0, 2.7f, -1), new Vector3(6.4f, .2f, 7.4f)); Box(new Vector3(-3.1f, 1.3f, -1), new Vector3(.2f, 2.6f, 7.4f)); Box(new Vector3(3.1f, 1.3f, -1), new Vector3(.2f, 2.6f, 7.4f)); Box(new Vector3(0, 1.3f, -4.6f), new Vector3(6.4f, 2.6f, .2f));
        return go;
    }

    IEnumerator GarageTest(Vector3 gp)
    {
        var p = player; timeOfDay = 13; gp.y = GroundAt(gp); var gar = Garage(gp, sun ? sun.transform.forward : Vector3.down);
        p.Teleport(gp + Vector3.up * .05f, 0); yield return new WaitForSeconds(2.5f);
        Check("sunlight bounces in under a roof", Details.UnderRoof && Details.BounceNow > .05f, $"under a roof {Details.UnderRoof}, bounce {Details.BounceNow:0.00}");
        yield return Cam(gp + gar.transform.forward * -2.4f + Vector3.up * 1.8f + gar.transform.right * 1.2f, gp + gar.transform.forward * 2.5f + Vector3.up * .8f, .3f, 70); yield return Shot("live_11_garage_bounce"); CamOff(); Destroy(gar);
    }

    IEnumerator GreenLightTest()
    {
        var p = player; int ge = -1; float bestLen = 0;
        foreach (var q in World.edges) if (q.traffic && q.sig >= 0 && q.cls >= 1 && q.cls <= 4 && q.len > 70 && q.ys == null && q.lanes >= 1 && World.InBounds(q.pa, 0) && Mathf.Abs(q.pb.y) < .5f) { if (q.len > bestLen) { bestLen = q.len; ge = World.edges.IndexOf(q); } }
        Check("a road with a traffic light", ge >= 0); if (ge < 0) yield break;
        var E = World.edges[ge]; float yaw = Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg;
        // the player's car near the stop line, a driver behind
        // go there first: the island's ground only loads around the player, cars placed far away fall through
        if (p.InCar) p.ExitCar(true); p.Teleport(E.At(E.len - 22) + E.right * (E.LaneOffset(0) + 6), 0); IslandTiles.Ready(E.At(E.len - 22), 120); yield return new WaitForSeconds(2);
        foreach (var c in Car.all.ToArray()) if (c && c.ai && (c.transform.position - E.At(E.len - 20)).sqrMagnitude < 40 * 40) Destroy(c.gameObject);
        var mine = Car.Spawn(CarType.Sedan, Vector3.zero, yaw, new Color(.15f, .3f, .6f)); CarAI.Place(mine, ge, 0, E.len - 15); yield return new WaitForSeconds(.5f);
        p.EnterCar(mine); yield return new WaitForSeconds(1.5f); Boarding.Stop(p.body);
        var back = Car.Spawn(CarType.Suv, Vector3.zero, yaw, new Color(.85f, .85f, .8f)); CarAI.Place(back, ge, 0, E.len - 28); var ai = back.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Traffic, ge, 0, 9); back.ambient = true; back.SetDriver(HumanBody.Create(false, Outfit.Random(), back.transform.position, 0));
        // wait for a fresh green
        float w = 0; while (World.Signal(E) == 0 && w < 30) { w += .25f; yield return new WaitForSeconds(.25f); } while (World.Signal(E) != 0 && w < 75) { w += .25f; yield return new WaitForSeconds(.25f); }
        wanted = 0; int h0 = StreetMoods.Honks, s0 = StreetMoods.Stepped, p0 = StreetMoods.PullOuts; bool shot = false; float logT = 0;
        for (float t = 0; t < 26 && StreetMoods.PullOuts == p0; t += .2f)
        {
            if (!shot && StreetMoods.MadStage == 1 && t > 11.5f) { shot = true; yield return Cam(mine.transform.position - mine.transform.right * 6 + mine.transform.forward * 4 + Vector3.up * 2.5f, mine.transform.position - mine.transform.forward * 5, .2f); yield return Shot("live_12_green_light"); CamOff(); }
            if ((logT -= .2f) <= 0 && p.car) { logT = 1; var bh = StreetMoods.Behind(p.car); string bd = bh ? Vector3.Distance(bh.transform.position, p.car.transform.position).ToString("0.0") : "none"; string bk = back ? Vector3.Distance(back.transform.position, p.car.transform.position).ToString("0.0") + " m, speed " + back.Speed.ToString("0.0") : "gone"; Debug.Log($"[TEST] green: light {World.Signal(E)}, at green {StreetMoods.AtGreen(p.car)}, ahead {StreetMoods.CarAhead(p.car)}, behind {bd}, back car {bk}, driving {p.Driving}, wanted {wanted}, idle {StreetMoods.GreenIdle:0.0}"); }
            yield return new WaitForSeconds(.2f);
        }
        Check("at a green light the driver behind honks", StreetMoods.Honks > h0, $"{StreetMoods.Honks - h0} honks, idle {StreetMoods.GreenIdle:0.0}s, light {World.Signal(E)}");
        Check("then gets out and pulls you out of your car", StreetMoods.Stepped > s0 && StreetMoods.PullOuts > p0 && !p.InCar, $"got out {StreetMoods.Stepped - s0}, pulled out {StreetMoods.PullOuts - p0}, player in car {p.InCar}");
        yield return new WaitForSeconds(1.2f); yield return Cam(p.transform.position + Vector3.up * 2.6f - mine.transform.right * 4 + mine.transform.forward * 3, p.transform.position, .2f); yield return Shot("live_13_pulled_out"); CamOff();
        for (int i = 0; i < 30 && StreetMoods.MadStage > 0; i++) yield return new WaitForSeconds(.5f);
        Check("and goes back to their car", StreetMoods.MadStage == 0, $"stage {StreetMoods.MadStage}");
        yield return new WaitForSeconds(3);
    }

    IEnumerator AirportTest()
    {
        var p = player; if (p.InCar) p.ExitCar(true); yield return new WaitForSeconds(1);
        var r8L = Airport.Find("08L"); var r8R = Airport.Find("08R"); var r1L = Airport.Find("01L"); var r1R = Airport.Find("01R");
        Check("the airport has its four runways", r8L != null && r8R != null && r1L != null && r1R != null, $"{Airport.runways.Count} runways");
        if (r8L == null || r8R == null || r1L == null || r1R == null) yield break;
        // stand by the apron, south of the long runway
        var stand = (r8L.a + r8L.b) * .5f + new Vector3(0, 0, -140); stand.y = GroundAt(stand) + .1f; p.Teleport(stand, 0); yield return new WaitForSeconds(3);
        yield return GarageTest(stand + new Vector3(60, 0, 0)); p.Teleport(stand, 0); yield return new WaitForSeconds(1);
        foreach (var o in Airport.planes.ToArray()) if (o) Destroy(o.gameObject);
        int l0 = Airport.Landings, g0 = Airport.GoArounds, hd0 = Airport.Holds, t0 = Airport.Takeoffs;
        // a car parked on 08R and on 01R: one arrival must go around, one departure must hold
        var y8 = Airport.GroundY(r8R); var blockA = Car.Spawn(CarType.Pickup, Vector3.Lerp(r8R.a, r8R.b, .6f) + Vector3.up * (y8 + .5f), 90, Color.white);
        var y1 = Airport.GroundY(r1R); var blockB = Car.Spawn(CarType.Pickup, Vector3.Lerp(r1R.a, r1R.b, .5f) + Vector3.up * (y1 + .5f), 30, new Color(.9f, .5f, .1f));
        foreach (var bk in new[] { blockA, blockB }) if (bk && bk.rb) { bk.rb.isKinematic = true; bk.rb.linearVelocity = Vector3.zero; }
        yield return new WaitForSeconds(1.5f); Debug.Log($"[TEST] runway blockers: 08R {r8R.Blocked} ({r8R.why}) at {(blockA ? blockA.transform.position.ToString() : "gone")}, ground {r8R.y:0.00}; 01R {r1R.Blocked} ({r1R.why})");
        var land = Airport.Spawn(r8L, true, 2700); var round = Airport.Spawn(r8R, true, 3600); var held = Airport.Spawn(r1R, false, 0);
        bool shotA = false, shotB = false;
        for (float t = 0; t < 110; t += .25f)
        {
            if (!shotA && land && land.Dist < 900 && land.Dist > 500) { shotA = true; var th = r8L.a + r8L.dir * 160; th.y = GroundAt(th); yield return Cam(th + r8L.dir * 250 - r8L.side * 120 + Vector3.up * 14, land.transform.position, .1f, 45); yield return Shot("live_16_landing"); CamOff(); }
            if (!shotB && round && round.state == Airliner.S.GoAround && Airport.GoArounds > g0 && t > 6) { shotB = true; yield return Cam(round.transform.position - round.transform.forward * 140 + Vector3.up * 25 + round.transform.right * 60, round.transform.position, .1f, 50); yield return Shot("live_17_go_around"); CamOff(); }
            if (Airport.Landings > l0 && Airport.GoArounds > g0 && Airport.Holds > hd0 && shotB) break; yield return new WaitForSeconds(.25f);
        }
        Check("a plane lands on the clear runway", Airport.Landings > l0, $"{Airport.Landings - l0} landed, 08L {(land ? land.state.ToString() : "gone")}");
        Check("a car on the runway sends the incoming plane around", Airport.GoArounds > g0 && round && (round.state == Airliner.S.GoAround || round.state == Airliner.S.Climb), $"{Airport.GoArounds - g0} go-arounds, 08R {(round ? round.state + $" at {round.transform.position.y:0} m" : "gone")}, blocked by {r8R.why}");
        Check("a departure holds while its runway is blocked", Airport.Holds > hd0 && held && held.state == Airliner.S.Lineup, $"{Airport.Holds - hd0} holds, 01R {(held ? held.state.ToString() : "gone")}, blocked by {r1R.why}");
        // the runway is cleared: the held one goes
        if (blockB) Destroy(blockB.gameObject); if (blockA) Destroy(blockA.gameObject); yield return new WaitForSeconds(1.2f); Check("the tower sees the runway clear again", !r1R.Blocked && !r8R.Blocked, $"01R {r1R.Blocked}, 08R {r8R.Blocked}");
        bool shotC = false; for (float t = 0; t < 60 && Airport.Takeoffs == t0; t += .25f) { if (!shotC && held && held.state == Airliner.S.Roll && held.speed > 62) { shotC = true; yield return Cam(held.transform.position + held.transform.forward * 260 - r1R.side * 90 + Vector3.up * 8, held.transform.position, .1f, 40); yield return Shot("live_18_takeoff"); CamOff(); } yield return new WaitForSeconds(.25f); }
        Check("once clear, it takes off", Airport.Takeoffs > t0, $"{Airport.Takeoffs - t0} take-offs, the tower said {Airport.Radio} things");
        yield return new WaitForSeconds(2);
        yield return Cam(Airport.tower + new Vector3(-500, 160, -380), (r8L.a + r8L.b) * .5f, 1.5f, 60); yield return Shot("live_19_airport"); CamOff();
    }
}
