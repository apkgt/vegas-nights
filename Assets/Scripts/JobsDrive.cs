using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Places people want to go to.
public static class JobTrips
{
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public static bool Pick(Vector3 from, float a, float b, out string name, out Vector3 at)
    {
        var l = new List<(string n, Vector3 p)>(); foreach (var s in World.stores) { float d = (Flat(s.pos) - Flat(from)).magnitude; if (d > a && d < b && s.kind != StoreKind.Paint) l.Add((s.name, s.pos)); } void Add(string n, Vector3 p) { float d = (Flat(p) - Flat(from)).magnitude; if (d > a && d < b) l.Add((n, p)); } Add("the hospital", World.hospital); Add("the giant sphere", World.sphereCentre + Flat(World.spawn - World.sphereCentre).normalized * (World.sphereR + 25)); foreach (var h in Homes.all) Add(h.name, h.door); foreach (var j in Jobs.All) Add(j.employer, j.pos); if (l.Count > 0 && Random.value < .75f) { var x = l[Random.Range(0, l.Count)]; name = x.n; at = x.p; return true; }
        var doors = JobDoors.Find(from, a, b, 1); if (doors.Count > 0) { name = doors[0].name; at = doors[0].pos; return true; } if (l.Count > 0) { var x = l[Random.Range(0, l.Count)]; name = x.n; at = x.p; return true; } name = "the hospital"; at = World.hospital; return (Flat(at) - Flat(from)).magnitude > 40;
    }
}

// The cab: pick people up at the kerb, drive them softly, get paid by the meter and by how it felt in the back.
public class CabShift : DriveShift
{
    static readonly string[] HELLO = { "Evening. There, please. No rush.", "Finally, a cab. Let's go.", "Take the pretty way, would you?", "Hi there. You know the way?", "My feet hurt. Drive, please." };
    static readonly string[] HURRY = { "I am late for my own wedding. Please hurry!", "My flight goes in half an hour. Step on it, but alive, please.", "I have a job interview. Can you be quick?" };
    static readonly string[] FAMOUSLINE = { "No pictures, please. And no horn. I am not here.", "Drive softly. My hair took three hours.", "You have never seen me. Deal?" };
    static readonly string[] RUDELINE = { "You call this a car? Drive.", "Do not talk to me. Just drive.", "It smells in here. Is that you?" };
    static readonly string[] BIRTHDAY = { "It's my birthday! I am forty and I do not care!", "Birthday night! Sing with me!" };
    static readonly string[] DRUNK = { "Home, James. Slowly. Very slowly.", "Is the street moving or is it me?" };
    static readonly string[] CHAT = { "Do you like driving?", "I lost sixty dollars on a machine with a cactus on it.", "My brother wants to be a cab driver. I told him no.", "Look at those lights. I never get tired of them.", "Have you seen the thing in the sky last week?", "I should have taken the job in the library.", "Is it always this hot here?", "They say the buffet closes soon. A tragedy." };
    static readonly string[] BRAKE = { "Hey! My neck!", "Easy on the brakes!", "Did you see that light at all?" };
    static readonly string[] BEND = { "Whoa, slower in the bends!", "I was sitting on the other side before that corner.", "This is not a race track!" };
    static readonly string[] BUMP = { "My teeth! Watch the kerb!", "Was that a person? Please say it was a kerb." };
    static readonly string[] CRASHED = { "Are you insane? You hit something!", "Let me out of here alive, please!", "I am writing down your number, pal." };
    static readonly string[] SICK = { "Oh no. I think I am going to be sick.", "Stop. Too late. Sorry about the seat." };
    static readonly string[] GOODBYE = { "Best ride in weeks. Keep the change.", "Thank you. You drive like a cloud.", "That was nice. Good night!" };
    static readonly string[] OKBYE = { "Here you go. Thanks.", "Fine. Bye.", "That will do. Take care." };
    static readonly string[] BADBYE = { "Never again. Here is the fare, not a cent more.", "I am going to walk next time.", "You should not be allowed near a wheel." };
    static readonly string[] EX = { "Oh no. You. Of all the cabs. Just drive.", "So this is what you do now. Good for you, I guess." };
    static readonly string[] FRIEND = { "Hey, it's you! I did not know you drive a cab!", "No way! Do I get a discount?" };
    static readonly string[] WAVE = { "Taxi! Over here!", "Cab! Hey, cab!" };
    protected int phase; protected float wait; protected Person who; protected string kind = "", dest = ""; protected Vector3 from, to; protected Ped guest; protected float meter, expect, talkT, rideT; bool ran, late; int fares; float chase; protected override bool Busy => phase >= 2; float noFare;
    public override void Begin() { Vehicle(CarType.Taxi, new Color(.95f, .75f, .1f), "DUST DEVIL CABS", new Color(.1f, .1f, .1f), null); line = "Get into your cab"; sub = "It is in the yard, fresh from the wash."; wait = 2; }
    public override void Tick(float dt)
    {
        if (!CarOk(dt)) return; barText = null; bar = -1; if (chase > 0) { Chase(dt); return; }
        if (phase == 0) { if (!Driving && fares == 0 && wait > 0) { line = "Get into your cab"; return; } wait -= dt; line = "Waiting for a call"; sub = "Drive around, the next one calls soon."; if (wait <= 0) Call(); }
        else if (phase == 1)
        {
            float d = Dist(van.transform.position, from); line = $"Pick up {who.First}"; sub = $"{JobDoors.Address(from)}, {d:0} m. Stop beside them."; noFare += dt; if (!guest && d < 95) { guest = Bring(who, from, Yaw(Flat(van.transform.position - from))); } if (guest && guest.Dead) { Lost("Your fare is gone"); return; }
            if (guest && guest.mind != null) { if (d < 45 && talkT <= 0) { talkT = 9; Npcs.Bark(guest, kind == "ex" ? Pick(EX) : Pick(WAVE)); BodyPose.On(guest.body).Set(BodyPose.P.Wave, 2.5f); } talkT -= dt; if (guest.mind.job == global::Job.Scene) { guest.Halt(); guest.Turn(van.transform.position, dt); } var door = Ped.DoorAt(van, 2); float near = Dist(guest.transform.position, van.transform.position); if (near < 13 && Speed < 1 && Driving) { if (guest.mind.job != global::Job.Go) guest.mind.GoTo(door, 2.4f, () => { if (guest && van && Dist(guest.transform.position, van.transform.position) < 4.5f && Speed < 2) Board(); else if (guest) guest.mind.Set(global::Job.Scene); }, .75f); else guest.mind.goal = door; } else if (guest.mind.job == global::Job.Go && (near > 17 || Speed > 2)) guest.mind.Set(global::Job.Scene); if (near < 16 && Driving && Speed < 1 && guest.mind.job == global::Job.Go) sub = "Wait, they are coming."; }
            if (noFare > 130) Lost("They took another cab");
        }
        else
        {
            rideT += dt; float d = Dist(van.transform.position, to); line = $"To {dest}"; meter += Mathf.Max(0, Speed) * dt * .062f + dt * .05f; sub = $"{d:0} m   meter ${8 + meter:0}" + (late ? "   they are in a hurry" : ""); bar = ride.comfort; barText = "comfort"; var felt = Driving ? ride.Tick(dt) : null; if (felt != null) Feel(felt); if (late) { bar = Mathf.Clamp01(1 - rideT / expect); barText = "time"; } talkT -= dt; if (talkT <= 0) { talkT = Random.Range(11f, 18f); Chat(); } Extra(dt);
            if (kind == "drunk" && ride.comfort < .5f && !ran) { ran = true; fines += 40; Say(who, Pick(SICK)); Bad("Cleaning the back seat: $40"); } if (guest && (guest.Dead || guest.st != Ped.State.Ride)) { if (guest.Dead) { Lost("Your passenger is dead"); job.m.warns++; return; } }
            if (Stopped(to, 17)) Arrive();
        }
    }
    protected virtual void Extra(float dt) { }
    protected virtual void Call()
    {
        who = Somebody(out kind, .34f); if (kind == "" && G.night > .5f && Random.value < .16f) kind = "drunk"; late = kind == "" && Random.value < .2f; if (late) kind = "hurry"; var p = van.transform.position; from = p; bool ok = false; for (int i = 0; i < 30 && !ok; i++) if (World.RandomWalkNear(p, 70, 230, out int w, out float s)) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; if (World.Lake(q) || World.NearestEdge(q, 14, true, 5, out _, out _) < 0) continue; from = q; ok = true; } if (!ok) { wait = 3; return; }
        phase = 1; noFare = 0; talkT = 0; guest = null; ran = false; Mark("fare", who.name, from, "F", true); Sfx.Play(Sfx.Chime, .6f, 1.1f); JobUI.Pop(kind == "celebrity" ? $"Call: {who.name}, {who.job}" : $"Call: {who.name}", JobUI.BLUE);
    }
    void Board()
    {
        guest.Sit(van, 2); phase = 2; rideT = 0; meter = 0; talkT = 6; convo = 0; Unmark("fare"); float a = 280 + Lvl * 60, b = 650 + Lvl * 170; if (kind == "hurry") { a *= .9f; b *= .9f; } if (!JobTrips.Pick(from, a, b, out dest, out to) && !JobTrips.Pick(from, 120, 1400, out dest, out to)) { dest = "the hospital"; to = World.hospital; } JobDoors.Kerb(to, out to, out _); World.Route(van.transform.position, to, out float len); len = Mathf.Max(len, Dist(from, to)); expect = len / 11.5f + 28; Mark("drop", dest, to, "D", true); ride.Start(van); Say(who, kind == "hurry" ? Pick(HURRY) : kind == "celebrity" ? Pick(FAMOUSLINE) : kind == "rude" ? Pick(RUDELINE) : kind == "birthday" ? Pick(BIRTHDAY) : kind == "drunk" ? Pick(DRUNK) : kind == "ex" ? Pick(EX) : kind == "friend" || kind == "partner" ? Pick(FRIEND) : Pick(HELLO));
        if (kind == "rude") Friends.Later(14, () => { if (Jobs.shift == this && phase == 2 && kind == "rude") Choose("\"Are you lost? My grandmother drives better.\"", 14, ("\"Almost there.\"", () => { ride.comfort = Mathf.Min(1, ride.comfort + .06f); Good("You stay polite"); }), ("\"Then call your grandmother.\"", () => { Count(.3f, .4f); JobUI.Pop("That felt good. It will cost you the tip", JobUI.GOLD); kind = "angry"; }), ("Turn the radio up", () => { Sfx.Play(Sfx.Chime, .4f, .7f); ride.comfort = Mathf.Max(0, ride.comfort - .05f); })); }); if (kind == "birthday") Friends.Later(9, () => { if (Jobs.shift == this && phase == 2 && kind == "birthday") Choose("\"Sing with me! Come on!\"", 14, ("Sing along", () => { ride.comfort = Mathf.Min(1, ride.comfort + .15f); Say(who, "You are terrible! I love it!"); }), ("\"I have to watch the road.\"", () => { })); });
    }
    void Feel(string f) { if (kind == "celebrity") ride.comfort = Mathf.Max(0, ride.comfort - .05f); if (!G.hud.Speaking) Say(who, Pick(f == "brake" ? BRAKE : f == "bend" ? BEND : f == "bump" ? BUMP : f == "crash" ? CRASHED : BEND)); }
    public override void Bumped(Car c, Collision k) { if (phase >= 2 && ride.Crash(c, k)) { if (!G.hud.Speaking) Say(who, Pick(CRASHED)); JobUI.Pop("That scared them", JobUI.RED); } }
    protected virtual void Chat() { if (G.hud.Speaking || kind == "rude" || kind == "angry" || Choosing) return; if (kind == "hurry" && rideT > expect * .7f) { Say(who, Pick(HURRY)); return; } if (convo < 1 && Random.value < .55f) { convo++; Converse(RideTalk.Pick(false), 0); return; } if (Random.value < .7f) Say(who, Pick(CHAT)); }
    int convo;
    // a talk of several steps: their line, your answer (U, I or O while you drive), their answer, the next step
    void Converse(RideTalk.Convo c, int i)
    {
        if (c == null || i < 0 || i >= c.steps.Length || phase != 2 || Jobs.shift != this) return; if (Choosing || G.hud.Speaking) { Friends.Later(3, () => Converse(c, i)); return; } var st = c.steps[i]; RideTalk.Steps++;
        var o = new (string, System.Action)[st.replies.Length];
        for (int k = 0; k < o.Length; k++) { var r = st.replies[k]; o[k] = (r.say, () => { RideTalk.Answers++; ride.comfort = Mathf.Clamp01(ride.comfort + r.mood); if (r.mood >= .04f) Good("They liked that"); else if (r.mood < 0) JobUI.Pop("They did not like that", JobUI.RED); if (!string.IsNullOrEmpty(r.answer)) Say(who, r.answer); if (r.next >= 0) Friends.Later(string.IsNullOrEmpty(r.answer) ? 2 : 5, () => { if (Jobs.shift == this && phase == 2) Converse(c, r.next); }); }); }
        Choose($"\"{st.line}\"", 16, o);
    }
    protected virtual float Score() { float time = Mathf.Clamp01(1.25f - Mathf.Max(0, rideT - expect) / (expect * .8f)); return Mathf.Clamp01(.62f * ride.comfort + .38f * time - (kind == "hurry" && rideT > expect ? .35f : 0)); }
    void Arrive()
    {
        float q = Score(); int fare = Mathf.RoundToInt(8 + meter + Dist(from, to) * .03f); int tip = kind == "angry" ? 0 : Tip(q, kind == "celebrity" ? 130 : kind == "hurry" ? 60 : kind == "birthday" ? 45 : kind == "rude" ? 14 : 28); fares++; Unmark("drop"); phase = 0; wait = Random.Range(2f, 4.5f); var p = guest; guest = null;
        if (kind == "" && Random.value < .09f && fares > 1 && p && !p.Dead) { Runner(p, fare); return; }
        Task(q, fare, tip, $"Fare {dest}"); Say(who, q > .75f ? Pick(GOODBYE) : q > .45f ? Pick(OKBYE) : Pick(BADBYE)); Release(who, q > .6f ? 3 : -2); if (p) { p.Unseat(); people.Remove(p); Friends.Later(3, () => { if (p && !p.Dead) Send(p); }); people.Add(p); } if (kind == "celebrity" && q > .75f) { Feed.followers += 25; JobUI.Pop("They mention you online: +25 followers", JobUI.BLUE); }
    }
    protected void Lost(string why) { Bad(why); Count(.2f, .6f); Unmark("fare"); Unmark("drop"); if (guest) Send(guest); guest = null; phase = 0; wait = 4; }
    // out of the door and gone, without paying
    void Runner(Ped p, int fare)
    {
        p.Unseat(true); p.mind.from = van.transform.position; p.mind.Set(global::Job.Flee); p.mind.span = 40; Npcs.Bark(p, "Catch me if you can!"); chase = 22; guest = p; owed = fare; Bad("They run without paying! Catch them or let them go"); line = "Fare dodger"; Mark("run", "Fare dodger", p.transform.position, "!").ped = p;
    }
    int owed; protected new Friends.Mark Mark(string id, string name, Vector3 pos, string letter, bool goal = false) { base.Mark(id, name, pos, letter, goal); return Friends.markers.Find(m => m.id == "job." + id) ?? new Friends.Mark(); }
    void Chase(float dt)
    {
        chase -= dt; var p = guest; line = "Fare dodger"; sub = "Catch them: run up and press E. Or let them go."; bar = chase / 22; barText = "gone"; if (p && !p.Dead && OnFoot && Dist(p.transform.position, P.transform.position) < 2.1f) { Ask("<b>E</b>   Hold them"); if (EDown) { p.mind.Set(global::Job.Hands); Npcs.Bark(p, "All right, all right! Here!"); Task(.95f, owed * 2, 0, "Fare, with interest"); Done(); return; } } if (chase <= 0 || !p || p.Dead) { Count(.5f, .5f); JobUI.Pop("Gone. That one is on the house", JobUI.GOLD); Done(); } void Done() { chase = 0; Unmark("run"); if (p) Friends.Later(2, () => { if (p && !p.Dead) Send(p); }); guest = null; phase = 0; wait = 3; }
    }
    public override IEnumerator Demo(bool well)
    {
        yield return DriveTo(Place.car, Place.carYaw, false); for (int n = 0; n < 2 && Jobs.shift == this; n++)
        {
            wait = 0; yield return Wait(() => phase == 1, 5); if (phase != 1) yield break; JobDoors.Kerb(from, out var k, out float ky); yield return DriveTo(k, ky, false); yield return Wait(() => guest, 5); if (guest) { guest.transform.position = van.transform.TransformPoint(new Vector3(van.halfWidth + 2.4f, 0, -1)); guest.Freeze(); } yield return Wait(() => phase == 2, 12); if (phase != 2 && guest) { guest.transform.position = Ped.DoorAt(van, 2); yield return Wait(() => phase == 2, 6); } if (phase != 2) yield break; yield return Sec(.8f); if (!well) { ride.Shake(.6f); rideT = expect * 1.8f; Feel("crash"); } else rideT = expect * .5f; yield return Sec(1.2f); PickChoice(0); PutCar(van, to, van.transform.eulerAngles.y); yield return Wait(() => phase == 0 || chase > 0, 4); if (chase > 0) { chase = .01f; yield return Sec(.5f); } yield return Sec(1);
        }
    }
}
