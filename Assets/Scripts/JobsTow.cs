using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// A car on the hook: the near end hangs in the air behind the truck, the other end rolls after it like a trailer.
public class JobTow : MonoBehaviour
{
    public Car truck, load; Vector3 back; float L, side = 1, lift; bool was; public float Sway { get; private set; }
    public static JobTow Hook(Car truck, Car load)
    {
        var t = load.gameObject.AddComponent<JobTow>(); t.truck = truck; t.load = load; var h = t.Point; t.side = (load.transform.position + load.transform.forward * load.halfLength - h).sqrMagnitude < (load.transform.position - load.transform.forward * load.halfLength - h).sqrMagnitude ? 1 : -1; t.L = load.halfLength * 1.62f; t.back = load.transform.position - load.transform.forward * (t.side * load.halfLength * .62f); t.was = load.rb.isKinematic; load.rb.isKinematic = true; foreach (var a in truck.GetComponentsInChildren<Collider>()) foreach (var b in load.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(a, b, true); return t;
    }
    Vector3 Point => truck.transform.TransformPoint(new Vector3(0, .62f, -truck.halfLength - .25f));
    void FixedUpdate()
    {
        if (!truck || !load) { Destroy(this); return; } float dt = Time.fixedDeltaTime; lift = Mathf.MoveTowards(lift, 1, dt * .8f); var h = Point; var d = h - back; d.y = 0; if (d.sqrMagnitude < .01f) d = truck.transform.forward; d.Normalize(); var old = back; back = h - d * L; float g = back.y; if (Physics.Raycast(new Vector3(back.x, h.y + 2.5f, back.z), Vector3.down, out var hit, 8, Game.GroundMask, QueryTriggerInteraction.Ignore)) g = hit.point.y; back.y = Mathf.Lerp(old.y, g, 1 - Mathf.Exp(-dt * 14)); Sway = Vector3.Angle(d, truck.transform.forward); float nose = Mathf.Lerp(0, 8.5f, lift); var rot = Quaternion.LookRotation(d * side, Vector3.up) * Quaternion.Euler(-nose * side, 0, 0); var c = back + d * (load.halfLength * .62f); c.y = back.y + Mathf.Sin(nose * Mathf.Deg2Rad) * load.halfLength * .62f + .02f; load.rb.MovePosition(c); load.rb.MoveRotation(rot);
    }
    // the truck was put somewhere else: the load comes along at once
    public void Sync() { if (!truck || !load) return; var f = truck.transform.forward; f.y = 0; f.Normalize(); back = Point - f * L; back.y = load.transform.position.y; load.transform.position = back + f * (load.halfLength * .62f); load.rb.position = load.transform.position; }
    public void Off() { if (load && load.rb) { load.rb.isKinematic = was; load.handbrake = true; if (truck) foreach (var a in truck.GetComponentsInChildren<Collider>()) foreach (var b in load.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(a, b, false); load.rb.linearVelocity = Vector3.zero; } Destroy(this); }
}

// The tow truck: find the car, back up to it, hook it on, drive softly, let it down in the yard. The owners have opinions.
public class TowShift : DriveShift
{
    static readonly string[] OWNER = { "Hey! HEY! That is my car!", "I was gone for two minutes!", "You cannot do this to me!", "Put it down or I call my cousin!" };
    static readonly string[] PLEAD = { "Please. I have to pick up my mother.", "Here is eighty. You never saw it." };
    static readonly string[] THANKFUL = { "You are a saint. A saint with a hook.", "Thank you, thank you, thank you." };
    static readonly string[] ANGRY = { "I hope your hook falls off!", "I remember faces!" };
    static readonly string[] STUCK = { "It just died. Right here. Like my marriage.", "There was smoke, then a noise, then nothing.", "Thank God you are here. It is a thousand degrees." };
    static readonly string[] ASLEEP = { "Who? What? Is it Monday?" };
    static readonly string[] EXTOW = { "Of all the tow trucks. Fine. Take it." };
    Car target; Person who; Ped owner; string kind = "", trouble = ""; int step; Vector3 spot; float spotYaw, hookT, wait = 2, ownT, sway; JobTow tow; bool asked, told; protected override bool Busy => step >= 2; Vector3 Rear => van.transform.position - van.transform.forward * (van.halfLength + .5f); Vector3 Drop => Place.Has("drop") ? Place.P("drop") : Place.pos;
    public override void Begin()
    {
        Vehicle(CarType.Pickup, new Color(.65f, .22f, .1f), "HOOK & CROOK", new Color(1, .84f, .35f), (d, b) => { float z = b.min.z + .25f, y = b.min.y + b.size.y * .52f; d.Box("kit:SteelDark", -.55f, .55f, y, y + .16f, z - .1f, z + 1.2f); foreach (int s in new[] { -1, 1 }) { d.Rod("kit:PaintYellow", new Vector3(s * .34f, y + .1f, z + 1.0f), new Vector3(s * .2f, y + 1.25f, z - .35f), .055f); d.Rod("kit:PaintYellow", new Vector3(s * .34f, y + .1f, z + .1f), new Vector3(s * .22f, y + 1.1f, z - .2f), .04f); } d.Rod("kit:PaintYellow", new Vector3(-.22f, y + 1.25f, z - .35f), new Vector3(.22f, y + 1.25f, z - .35f), .06f); d.Rod("kit:PaintBlack", new Vector3(0, y + 1.25f, z - .36f), new Vector3(0, y - .05f, z - .42f), .012f); d.Cyl("kit:Steel", 0, y - .16f, z - .42f, .06f, .06f, .1f, 12); for (int i = 0; i < 6; i++) d.Box(i % 2 == 0 ? "kit:PaintYellow" : "kit:PaintBlack", -.75f + i * .25f, -.5f + i * .25f, b.min.y + .42f, b.min.y + .56f, b.min.z - .02f, b.min.z); JobCar.Beacon(d, b.max.y + .02f, b.center.z + .3f, .5f); }); line = "Get into the tow truck"; sub = "It is in the yard.";
    }
    public override void Tick(float dt)
    {
        if (!CarOk(dt)) return; bar = -1; barText = null; if (step == 0) { wait -= dt; line = Driving || done > 0 ? "Waiting for a call" : "Get into the tow truck"; if (wait <= 0 && (Driving || done > 0)) Call(); return; }
        if (!target || target.dead) { Bad("The car is gone"); Count(.3f, .5f); Over(); return; } Owner(dt);
        if (step == 1)
        {
            float d = Dist(Rear, target.transform.position), end = target.halfLength + 1.5f; line = trouble == "broken" ? "Help a stranded driver" : "Tow a badly parked car"; sub = $"{JobDoors.Address(spot)}, {Dist(van.transform.position, spot):0} m"; if (Dist(van.transform.position, spot) < 26) { sub = "Back up to it, then get out at the hook."; float a = Mathf.Min(Vector3.Angle(-Flat(van.transform.forward), Flat(target.transform.forward)), Vector3.Angle(-Flat(van.transform.forward), -Flat(target.transform.forward))); bool near = d < end, straight = a < 42 && Vector3.Dot(Flat(target.transform.position - van.transform.position).normalized, -van.transform.forward) > .6f; JobUI.Tag(Rear + Vector3.up * 1.2f, near && straight ? "good" : $"{Mathf.Max(0, d - end):0.0} m, {a:0} degrees", near && straight ? JobUI.GREEN : JobUI.GOLD, 18, 60); if (OnFoot && near && straight && Dist(P.transform.position, Rear) < 2.6f) { Ask("Hold <b>E</b>   Hook it on"); if (EHeld) { hookT += dt; bar = hookT / 2.2f; barText = "winch"; if (Time.frameCount % 20 == 0) Sfx.At(Sfx.Clang, Rear, .3f, 1.3f, 20); JobHands.On(P.body).Set(JobHands.P.Reach); JobHands.On(P.body).a = Rear + Vector3.up * .55f; if (hookT > 2.2f) Hook(); } else { hookT = Mathf.Max(0, hookT - dt); JobHands.Off(P.body); } } }
            return;
        }
        sway = Mathf.Max(sway, tow ? tow.Sway : 0); float far = Dist(van.transform.position, Drop); line = "To the yard"; sub = $"{far:0} m. Softly, it swings."; ride.Tick(dt); bar = ride.comfort; barText = "on the hook"; if (far < 13 && Speed < 1) { if (!OnFoot) sub = "Get out and let it down."; else if (Dist(P.transform.position, Rear) < 3) { Ask("<b>E</b>   Let it down"); if (EDown) Down(); } }
    }
    void Call()
    {
        kind = ""; trouble = Random.value < .45f ? "broken" : "parked"; who = Somebody(out kind, .3f); bool ok = false; for (int i = 0; i < 40 && !ok; i++) { int e = World.RandomEdgeNear(van.transform.position, 120, 420 + Lvl * 60); if (e < 0) continue; var E = World.edges[e]; if (E.len < 26 || E.cls < 2 || E.pa.y > 1 || E.pb.y > 1) continue; var p = E.At(E.len * Random.Range(.35f, .65f)) + E.right * (E.halfW - 1.15f); bool block = false; foreach (var c in Car.all) if (c && Dist(c.transform.position, p) < 8 && (c.owned || c.display)) block = true; if (block || World.Lake(p)) continue; spot = p; spotYaw = Yaw(E.dir) + Random.Range(-7f, 7f); ok = true; } if (!ok) { wait = 4; return; }
        target = JobCar.Make(new[] { CarType.Sedan, CarType.Suv, CarType.Sport, CarType.Sedan }[Random.Range(0, 4)], spot, spotYaw, Color.HSVToRGB(Random.value, Random.Range(.2f, .8f), Random.Range(.3f, .85f)), null, Color.white, null); cars.Add(target); target.handbrake = true; step = 1; hookT = 0; asked = told = false; ownT = 0; sway = 0; Mark("tow", trouble == "broken" ? "Stranded driver" : "Badly parked car", spot, "T", true); Sfx.Play(Sfx.Chime, .6f, 1.1f); JobUI.Pop(trouble == "broken" ? $"Call: {who.name} is stranded" : "Call: somebody blocks a driveway", JobUI.BLUE);
    }
    void Owner(float dt)
    {
        if (owner && owner.Dead) owner = null; float d = Dist(P.transform.position, spot); if (trouble == "broken" && !owner && step == 1 && d < 80 && (d > 24 || !G.NpcSees(spot))) { var side = Dir(spotYaw + 90); owner = Bring(who, spot + side * 2.4f, spotYaw - 90); } if (trouble == "broken" && target && step == 1 && Time.frameCount % 9 == 0) Fx.Smoke(target.EnginePos, Vector3.up * .7f, .4f, .8f, 1.6f); if (!owner || owner.mind == null) { if (trouble == "parked" && step == 1 && hookT > 1.2f && !owner && !asked && Random.value < .02f + (done > 0 ? .03f : 0)) Comes(); return; }
        if (owner.mind.job == global::Job.Scene) { owner.Halt(); if (d < 25) owner.Turn(P.transform.position, dt); } if (trouble == "broken" && d < 14 && !told) { told = true; Npcs.Bark(owner, kind == "ex" ? Pick(EXTOW) : Pick(STUCK)); if (Random.value < .4f) Choose("They ask you to have a look at the engine.", 16, ("Hit it with a wrench", () => { if (Random.value < .35f + Lvl * .05f) { Say(who, "It runs! How did you do that?"); Task(1, 45, 30, "Fixed on the spot"); if (target) { target.burning = false; target.Repair(); } var p = owner; Friends.Later(2, () => { if (p && target) p.Sit(target, 0); }); Over(); } else { Say(who, "Now it makes a new noise."); Sfx.At(Sfx.Hiss, target.EnginePos, .7f, 1, 40); } }), ("\"I only tow.\"", () => { }), ("Share your water", () => { Say(who, "You are a good one."); Npcs.Like(who, 6); Count(1, .3f); })); }
        if (trouble == "parked" && owner) { ownT += dt; if (owner.mind.job == global::Job.Go) owner.mind.goal = P.transform.position; if (Dist(owner.transform.position, P.transform.position) < 3 && !asked) { asked = true; Plead(); } }
    }
    void Comes() { if (!Npcs.HiddenAny(P.transform.position, 10, 40, out var pos, out float yaw) && !Npcs.Beside(P.transform.position, 8, 14, out pos, out yaw, out _)) return; owner = Bring(who, pos, yaw); Npcs.Bark(owner, Pick(OWNER)); owner.mind.GoTo(P.transform.position, 3.6f, () => { if (owner) owner.mind.Set(global::Job.Scene); }, 1.8f); }
    void Plead()
    {
        Npcs.Bark(owner, kind == "ex" ? Pick(EXTOW) : Pick(PLEAD)); Choose("They want it back.", 18, ("\"Rules are rules.\"", () => { Npcs.Bark(owner, Pick(ANGRY)); Count(1, .4f); if (kind == "rude" || Random.value < .15f) { G.Hurt(8); G.hurtFlash = .4f; JobUI.Pop("They punched you and ran", JobUI.RED); } Npcs.Like(who, -6); Send(owner); owner = null; }), ("Let them have it for the fee ($60)", () => { if (tow) tow.Off(); tow = null; Npcs.Bark(owner, Pick(THANKFUL)); Task(.85f, 40, 20, "Paid on the spot"); Npcs.Like(who, 8); var p = owner; var c = target; Friends.Later(1.2f, () => { if (p && c) p.Sit(c, 0); }); Over(); }), ("Take the eighty and drive off", () => { tips += 80; Count(.45f); JobUI.Pop("Eighty in the pocket. Nobody saw it, you hope", JobUI.GOLD); if (Random.value < .35f) { job.m.warns++; fines += 60; Bad("The boss heard about it"); } if (tow) tow.Off(); tow = null; Over(); }));
    }
    void Hook() { step = 2; hookT = 0; JobHands.Off(P.body); tow = JobTow.Hook(van, target); ride.Start(van); Sfx.At(Sfx.Clang, Rear, .8f, .9f, 40); Unmark("tow"); Mark("yard", "The yard", Drop, "Y", true); if (owner && trouble == "broken") { if (Random.value < .5f) { var p = owner; p.mind.GoTo(Ped.DoorAt(van, 1), 2, () => { if (p && van && Speed < 1) p.Sit(van, 1); }, .8f); } else { Send(owner); owner = null; } } if (trouble == "parked" && Random.value < .22f) Friends.Later(8, () => { if (Jobs.shift == this && step == 2) { G.hud.Say("Somebody in the car", Pick(ASLEEP)); Choose("Somebody was asleep on the back seat.", 14, ("Stop and let them out", () => { Count(1, .5f); tips += 10; Good("They are grateful: +$10"); }), ("\"Next stop: the yard.\"", () => { Count(.5f, .5f); })); } }); }
    void Down() { float q = Mathf.Clamp01(ride.comfort * .7f + .3f - Mathf.Max(0, sway - 70) * .01f); if (tow) tow.Off(); tow = null; Sfx.At(Sfx.Clang, Rear, .6f, .8f, 40); int pay = 46 + Mathf.RoundToInt(Dist(spot, Drop) * .06f); Task(q, pay, trouble == "broken" ? Tip(q, 35) : 0, trouble == "broken" ? "Stranded car" : "Towed car"); if (owner) { if (trouble == "broken") Say(who, Pick(THANKFUL)); if (owner.st == Ped.State.Ride) owner.Unseat(); var p = owner; Friends.Later(3, () => { if (p) Send(p); }); Release(who, 4); } Over(); }
    void Over() { if (owner && step < 2) { var p = owner; Friends.Later(4, () => { if (p) Send(p); }); } owner = null; Unmark("tow"); Unmark("yard"); if (target) { var c = target; cars.Remove(c); Friends.Later(20, () => JobCar.Drop(c)); } target = null; step = 0; wait = Random.Range(3f, 6f); }
    public override void Bumped(Car c, Collision k) { if (step == 2 && (c == van || c == target)) ride.Crash(van, k); }
    public override void End() { if (tow) tow.Off(); base.End(); }
    public override IEnumerator Demo(bool well)
    {
        yield return DriveTo(Place.car, Place.carYaw, false); for (int n = 0; n < (well ? 2 : 1) && Jobs.shift == this; n++)
        {
            wait = 0; yield return Wait(() => step == 1, 4); if (step != 1) yield break; var f = target.transform.forward; PutCar(van, target.transform.position + f * (target.halfLength + van.halfLength + 1.3f), target.transform.eulerAngles.y); yield return Sec(.8f); P.ExitCar(true); yield return Sec(.3f); Stand(Rear + van.transform.right * .9f, van.transform.eulerAngles.y - 90); for (float w = 0; w < 5 && step == 1; w += Time.deltaTime) { Jobs.ctlHeld = true; yield return null; } Jobs.ctlHeld = false; PickChoice(0); if (step != 2) { if (target && step == 1) Hook(); } yield return Sec(1.2f); if (step != 2) continue; if (!well) { ride.Shake(.9f); sway = 120; } yield return DriveTo(Drop, van.transform.eulerAngles.y, false); if (tow) tow.Sync(); yield return Sec(1.2f); P.ExitCar(true); yield return Sec(.3f); Stand(Rear + van.transform.right * 1.2f, 0); yield return Sec(.3f); PickChoice(0); if (step == 2) Down(); yield return Sec(.8f);
        }
    }
}

// The limousine: show the visitors the city. Drive like on eggs, stop at the sights, and know something about them.
public class LimoShift : DriveShift
{
    class Sight { public string name; public Vector3 at, look; public string ask; public string[] a; }      // the first answer is right
    static readonly string[] WELCOME = { "Show us everything. Slowly.", "We have three hours and no idea. Surprise us.", "My husband wants to see lights. I want to see a bathroom." };
    static readonly string[] WOW = { "Would you look at that!", "Take a picture. Take ten.", "It is bigger than on the postcard." };
    static readonly string[] RIGHTLINE = { "Really? I did not know that!", "You know your city.", "I will tell that at home." };
    static readonly string[] WRONGLINE = { "Are you sure? The book says something else.", "Hm. That sounds made up." };
    static readonly string[] BADRIDE = { "My champagne! It is on my shirt!", "Are there seat belts for the glasses?", "We paid for a limousine, not for a rodeo." };
    static readonly string[] FAREWELL = { "The best tour we ever had. This is for you.", "Wonderful. We will ask for you next year." };
    static readonly string[] MEHBYE = { "Well. We have seen it now.", "Thank you, I suppose." };
    static readonly string[] PROPOSE = { "Stop here. I have to ask her something. Now." };
    readonly List<Sight> sights = new List<Sight>(); int cur; Person a, b; Ped pa, pb; int step; Vector3 pick; bool asked; float talkT, waitT; int right, knows; string kind = ""; protected override bool Busy => step >= 2 && step < 4; bool proposed;
    public override void Begin() { Vehicle(CarType.Suv, new Color(.03f, .03f, .035f), null, Color.white, (d, bo) => { foreach (int s in new[] { -1, 1 }) { d.Box("kit:Chrome", s * (bo.extents.x + .012f) - .012f, s * (bo.extents.x + .012f) + .012f, bo.min.y + bo.size.y * .40f, bo.min.y + bo.size.y * .43f, bo.min.z + .3f, bo.max.z - .4f); d.Rod("kit:Chrome", new Vector3(s * (bo.extents.x - .12f), bo.min.y + bo.size.y * .5f, bo.max.z - .35f), new Vector3(s * (bo.extents.x - .12f), bo.min.y + bo.size.y * .5f + .42f, bo.max.z - .35f), .007f); d.Box("kit:PaintRed", s * (bo.extents.x - .12f) - .004f, s * (bo.extents.x - .12f) + .004f, bo.min.y + bo.size.y * .5f + .22f, bo.min.y + bo.size.y * .5f + .42f, bo.max.z - .62f, bo.max.z - .35f); } }); JobCar.Sign(van, new Vector3(0, JobCar.Size(van).min.y + .55f, JobCar.Size(van).min.z - .02f), .7f, .1f, "VELVET MILE", new Color(1, .84f, .45f), 0); line = "Get into the limousine"; Sights(); planned = 0; }
    void Sights()
    {
        var l = new List<Sight>(); void S(string n, Vector3 at, string ask, params string[] an) { if (World.NearestEdge(at, 160, true, 4, out float t, out _) < 0) return; JobDoors.Kerb(at, out var k, out _); if (Dist(k, at) > 190) return; int e = World.NearestEdge(at, 160, true, 4, out t, out _); var E = World.edges[e]; k = E.At(Mathf.Clamp(t, 3, Mathf.Max(3, E.len - 3))) + E.right * (E.halfW - 1.2f); l.Add(new Sight { name = n, at = k, look = at, ask = ask, a = an }); }
        S("the giant sphere", World.sphereCentre, "What are all those lights on it?", "Over a million little lamps.", "Painted glass.", "Candles, mostly."); if (World.ferris) S("the big wheel", World.ferris.position, "How long does one turn take?", "About half an hour.", "Two minutes.", "All night."); if (World.jets.Count > 0) S("the fountains", World.jets[World.jets.Count / 2].position, "Where does the water go?", "Round and round, the same water.", "Into the sea.", "Into the casinos."); int n = 0; foreach (var s in World.stores) if (s.kind == StoreKind.Casino && n < 5) { n++; S(s.name, s.pos, "Why are there no clocks in there?", "So you forget the time.", "They were stolen.", "Clocks bring bad luck."); } S("Downtown", new Vector3(1500, 0, 3900), "What was here first, the Strip or this?", "This. The old town is older.", "The Strip, of course.", "A shopping mall."); S("the Arts District", new Vector3(700, 0, 2250), "Who painted all these walls?", "Local artists, a new one every year.", "The fire department.", "Nobody knows."); var shore = World.LakeShore(World.spawn, 2, 6, 4); if (shore.Count > 3) S("the lake", shore[3], "Is that lake natural?", "No. It was dug, this is a desert.", "Yes, very old.", "It is a swimming pool.");
        l.Sort((x, y) => Dist(x.at, Place.pos).CompareTo(Dist(y.at, Place.pos))); int want = 3 + (Lvl >= 3 ? 1 : 0); var at0 = Place.pos; while (sights.Count < want && l.Count > 0) { Sight best = null; float bd = 1e9f; foreach (var x in l) { float d = Dist(x.at, at0) + Random.Range(0, 350f); if (Dist(x.at, at0) > 90 && d < bd) { bd = d; best = x; } } if (best == null) break; l.Remove(best); sights.Add(best); at0 = best.at; } pick = Place.pos - Place.body.t.forward * 1.6f;
    }
    public override void Tick(float dt)
    {
        if (!CarOk(dt)) return; bar = -1; barText = null; if (step == 0)
        {
            line = Driving ? "Pick up your guests" : "Get into the limousine"; sub = "They wait at the stand. Stop in front of them."; JobDoors.Kerb(Place.pos, out var k, out _); Mark("pick", "Your guests", k, "G", true); if (!pa && Dist(P.transform.position, pick) < 70) { a = Somebody(out kind, .4f); b = Npcs.Roll(Random.value < .5f); b.named = true; var r = Place.body.t.right; pa = Bring(a, pick + r * .5f, Yaw(-Place.body.t.forward)); pb = Bring(b, pick - r * .6f, Yaw(-Place.body.t.forward)); } if (pa && pa.mind != null && pa.mind.job == global::Job.Scene) { pa.Halt(); pa.Turn(van.transform.position, dt); } if (pb && pb.mind != null && pb.mind.job == global::Job.Scene) { pb.Halt(); pb.Turn(van.transform.position, dt); }
            if (pa && pb && Driving && Speed < 1 && Dist(van.transform.position, k) < 14) { step = 1; waitT = 0; Go(pa, 2); Go(pb, 3); Unmark("pick"); }
        }
        else if (step == 1) { waitT += dt; line = "They are getting in"; sub = "Wait a moment."; foreach (var p in new[] { pa, pb }) if (p && p.st != Ped.State.Ride && waitT > 9) p.Sit(van, p == pa ? 2 : 3); if (pa && pb && pa.st == Ped.State.Ride && pb.st == Ped.State.Ride && waitT > 1.5f) { step = 2; ride.Start(van); Say(a, Pick(WELCOME)); talkT = 14; Aim(); } }
        else if (step == 2)
        {
            if (cur >= sights.Count) { Aim(); return; } var s = sights[cur]; float d = Dist(van.transform.position, s.at); line = s.name; sub = $"Stop {cur + 1} of {sights.Count}, {d:0} m"; bar = ride.comfort; barText = "comfort"; var f = ride.Tick(dt); if (f != null && !G.hud.Speaking) Say(Random.value < .5f ? a : b, Pick(BADRIDE)); talkT -= dt; if (talkT <= 0 && d > 60) { talkT = Random.Range(16f, 24f); if (!G.hud.Speaking) Say(Random.value < .5f ? a : b, Pick(WOW)); }
            if (Stopped(s.at, 16)) { step = 3; waitT = 0; asked = false; Say(a, Pick(WOW)); }
        }
        else if (step == 3)
        {
            var s = sights[cur]; waitT += dt; line = s.name; sub = "Tell them something about it."; bar = ride.comfort; barText = "comfort"; ride.Start2(); if (!asked && waitT > 2.2f) { asked = true; if (cur == 1 && !proposed && kind == "" && Random.value < .3f) { proposed = true; Say(a, Pick(PROPOSE)); Choose("He wants to propose, right here.", 20, ("Turn the music on and look away", () => { Task(1, 20, 40, "She said yes"); done--; Say(b, "Yes! Yes! Of course!"); Next(); }), ("\"We are behind schedule.\"", () => { Count(.3f, .8f); Say(a, "You have no heart."); Next(); })); return; } int[] o = { 0, 1, 2 }; for (int i = 2; i > 0; i--) { int k = Random.Range(0, i + 1); int x = o[i]; o[i] = o[k]; o[k] = x; } Say(b, s.ask); var acts = new (string, Action)[3]; for (int i = 0; i < 3; i++) { int k = o[i]; acts[i] = ($"\"{s.a[k]}\"", () => Answer(k == 0)); } answer = Array.IndexOf(o, 0); Choose(s.ask, 18, acts); } if (asked && !Choosing && waitT > 24) Answer(false); if (Speed > 3 && !Choosing && asked) Next();
        }
        else if (step == 4) { float d = Dist(van.transform.position, back); line = "Back to the hotel"; sub = $"{d:0} m"; bar = ride.comfort; barText = "comfort"; var f = ride.Tick(dt); if (f != null && !G.hud.Speaking) Say(a, Pick(BADRIDE)); if (Stopped(back, 16)) Home(); }
    }
    int answer; Vector3 back; void Go(Ped p, int seat) { p.mind.GoTo(Ped.DoorAt(van, seat), 2, () => { if (p && van && Dist(p.transform.position, van.transform.position) < 5 && Speed < 2) p.Sit(van, seat); else if (p) p.mind.Set(global::Job.Scene); }, .8f); }
    void Answer(bool ok) { knows++; if (ok) { right++; Say(b, Pick(RIGHTLINE)); Good("They like that"); } else Say(b, Pick(WRONGLINE)); Task(ok ? .75f + .25f * ride.comfort : .35f + .2f * ride.comfort, 34, 0, sights[cur].name); Next(); }
    void Next() { if (step != 3) return; step = 2; cur++; if (left < 35) cur = sights.Count; Aim(); }
    void Aim() { if (cur < sights.Count) { Mark("sight", sights[cur].name, sights[cur].at, (cur + 1).ToString(), true); return; } step = 4; JobDoors.Kerb(Place.pos, out back, out _); Mark("sight", "Back to the hotel", back, "H", true); }
    void Home() { float q = Mathf.Clamp01(.6f * ride.comfort + .4f * right / Mathf.Max(1, knows)); Task(q, 40, Tip(q, kind == "celebrity" ? 220 : 110), "The tour"); Say(a, q > .65f ? Pick(FAREWELL) : Pick(MEHBYE)); Release(a, 4); foreach (var p in new[] { pa, pb }) if (p) { p.Unseat(); var x = p; Friends.Later(4, () => { if (x) Send(x); }); } pa = pb = null; Unmark("sight"); if (left > 100) { step = 0; cur = 0; right = knows = 0; proposed = false; } else { step = 5; left = Mathf.Min(left, .5f); } }
    public override bool CanEnd => step < 1 || step > 4; public override void Bumped(Car c, Collision k) { if (step >= 2 && step < 5 && ride.Crash(c, k) && !G.hud.Speaking) Say(a, Pick(BADRIDE)); }
    public override IEnumerator Demo(bool well)
    {
        yield return DriveTo(Place.car, Place.carYaw, false); JobDoors.Kerb(Place.pos, out var k, out float y); yield return DriveTo(k, y, false); yield return Wait(() => step >= 1, 6); yield return Wait(() => step == 2, 13); int guard = 0; while (step == 2 && cur < sights.Count && guard++ < (well ? 6 : 2) && Jobs.shift == this) { if (!well) ride.Shake(.35f); PutCar(van, sights[cur].at, van.transform.eulerAngles.y); yield return Wait(() => step == 3, 3); yield return Wait(() => Choosing || step != 3, 5); yield return Sec(.6f); PickChoice(proposed && !asked ? 0 : well ? answer : (answer + 1) % 3); yield return Sec(.5f); if (!well && guard == 2) { cur = sights.Count; Aim(); } } if (step == 4) { PutCar(van, back, van.transform.eulerAngles.y); yield return Wait(() => step != 4, 4); } yield return Sec(1);
    }
}
