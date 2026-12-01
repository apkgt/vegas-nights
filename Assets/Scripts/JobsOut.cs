using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Pressing on somebody's chest in time: a ring closes on a circle, Space when they meet.
public class JobRhythm
{
    public int hits, total, need; public float sum, t; const float BEAT = .6f; float last = -1; public bool Over => total >= need; public float Score => total > 0 ? Mathf.Clamp01(sum / total) : 0; public JobRhythm(int n) { need = n; }
    public void Draw(float dt, string title) { t += dt; float x = JobUI.W / 2, y = JobUI.H - 250, k = Mathf.Repeat(t, BEAT) / BEAT; JobUI.Box(x - 260, y - 130, 520, 270, JobUI.DARK); JobUI.Text(x - 240, y - 120, 480, 30, title, 24, JobUI.GOLD, TextAnchor.UpperCenter, false, true); JobUI.Disc(x, y, 92 - 40 * k + 4, new Color(1, 1, 1, .16f)); JobUI.Disc(x, y, 54, new Color(.85f, .25f, .25f, .9f)); JobUI.Text(x - 54, y - 54, 108, 108, "Space", 22, Color.white, TextAnchor.MiddleCenter, false, true); JobUI.Text(x - 240, y + 96, 480, 28, $"{total} of {need}", 20, JobUI.SOFT, TextAnchor.UpperCenter); if (JobUI.Over(x - 54, y - 54, 108, 108) && JobUI.Click || JobUI.Down(Key.Space)) Press(); }
    public void Press() { if (last >= 0 && t - last < BEAT * .4f) return; last = t; float e = Mathf.Abs(Mathf.Repeat(t + BEAT * .5f, BEAT) - BEAT * .5f) / (BEAT * .5f); total++; sum += Mathf.Clamp01(1.25f - e * 1.3f); if (e < .45f) hits++; Sfx.Play(Sfx.Punch, .35f, e < .45f ? 1 : .7f); }
}

// The lifeguard: watch the swimmers, whistle at the fools, swim out when somebody goes under, and bring them back to life.
public class LifeShift : JobShift
{
    class Swimmer { public Ped p; public Vector3 at; public float yaw, turn, speed, trouble = -1; public bool out1; }
    static readonly string[] HELP = { "Help! I cannot ... help!", "My leg! My leg!", "Over here! Please!" };
    static readonly string[] SAVED = { "I saw a light. It was a casino.", "You saved me. I do not know what to say.", "Never again after the buffet." };
    static readonly string[] BOTTLE = { "It is a lake, not your bathtub. Says who?", "I was only going to throw one." };
    static readonly string[] OBEY = { "Okay, okay, put the whistle away.", "Sorry, boss." };
    static readonly string[] DIZZY = { "Everything turns. Is that normal?" };
    static readonly string[] STARLINE = { "If my manager asks, I was diving." };
    static readonly string[] CALM = { "Nice day to not drown.", "Eyes on the water.", "Sunscreen, people!" };
    readonly List<Swimmer> all = new List<Swimmer>(); Vector3 look, side; float nextT = 9, t2; int ev; Swimmer bad; Ped other; JobRhythm cpr; Vector3 lay; float towT; public override float Far => 130; public override bool CanEnd => ev == 0;
    public override void Begin()
    {
        look = -Place.body.t.forward; look.y = 0; look.Normalize(); side = Vector3.Cross(Vector3.up, look); for (int i = 0; i < 60 && all.Count < 5; i++) { var q = Place.pos + look * Random.Range(9f, 34f) + side * Random.Range(-24f, 24f); q.y = 0; if (!World.Lake(q) || !World.Lake(q + look * 3) || all.Exists(s => Dist(s.at, q) < 5)) continue; var w = Npcs.Roll(Random.value < .5f); w.named = true; w.look.shirt = w.look.skin; w.look.pants = Color.HSVToRGB(Random.value, .7f, .7f); var p = Ped.SpawnPerson(w, q, Random.Range(0, 360)); p.mind.Set(global::Job.Scene); p.enabled = false; p.body.Swim = true; people.Add(p); all.Add(new Swimmer { p = p, at = q, yaw = Random.Range(0, 360), speed = Random.Range(.35f, .8f) }); } if (all.Count == 0) { left = 0; return; } line = "Watch the water"; G.hud.Say(job.boss, CALM[1]);
    }
    const float DEEP = -1.27f;
    public override void Tick(float dt)
    {
        bar = -1; barText = null; foreach (var s in all) Swim(s, dt); nextT -= dt; if (ev == 0) { line = "Watch the water"; sub = $"{all.FindAll(s => !s.out1).Count} people in the lake."; if (nextT <= 0 && left > 20) Event(); } else if (ev == 1) Rescue(dt); else if (ev == 2) Revive(dt); else if (ev == 3) Whistle(dt); else if (ev == 4) Dizzy(dt);
    }
    void Swim(Swimmer s, float dt)
    {
        if (!s.p || s.p.Dead || s.out1) return; var b = s.p.body; if (s == bad && ev == 1 && towing) { var to = P.transform.position - P.transform.forward * .95f; s.at = Vector3.Lerp(s.at, to, 1 - Mathf.Exp(-dt * 8)); s.yaw = P.transform.eulerAngles.y; b.Locomote(.4f); s.p.transform.SetPositionAndRotation(new Vector3(s.at.x, (P.Swimming ? DEEP + .12f : P.transform.position.y), s.at.z), Quaternion.Euler(0, s.yaw, 0)); return; }
        float sink = 0; if (s.trouble >= 0) { s.trouble += dt; sink = Mathf.Clamp01(s.trouble / 45) * .55f + Mathf.Sin(Time.time * 4) * .08f; b.Locomote(0); if (Time.frameCount % 160 == 0) { Npcs.Bark(s.p, Pick(HELP)); BodyPose.On(b).Set(BodyPose.P.Cheer, 2.2f); Fx.Splash(new Vector3(s.at.x, .05f, s.at.z), .5f); } } else { s.turn -= dt; if (s.turn < 0) { s.turn = Random.Range(2f, 6f); s.yaw += Random.Range(-50f, 50f); } var d = Dir(s.yaw); var n = s.at + d * (s.speed * dt + 2.2f); float far = Dist(s.at, Place.pos); if (!World.Lake(n) || far > 44) s.yaw = Mathf.MoveTowardsAngle(s.yaw, Yaw(Flat(Place.pos + look * 20 - s.at)), 120 * dt); else s.at += d * s.speed * dt; b.Locomote(s.speed); }
        s.p.transform.SetPositionAndRotation(new Vector3(s.at.x, DEEP - sink + Mathf.Sin(Time.time * 2 + s.yaw) * .03f, s.at.z), Quaternion.RotateTowards(s.p.transform.rotation, Quaternion.Euler(0, s.yaw, 0), 160 * dt));
    }
    void Event()
    {
        nextT = Random.Range(11f, 20f) - Lvl; float r = Random.value; var l = all.FindAll(s => !s.out1 && s.p && !s.p.Dead); if (r < .55f && l.Count > 0) { bad = Pick(l); bad.trouble = 0; ev = 1; t2 = 0; towing = false; Mark("help", "Somebody is drowning", bad.at, "!", true); Npcs.Bark(bad.p, Pick(HELP)); Sfx.Play(Sfx.ScreamW, .25f, 1.2f); JobUI.Pop("Somebody is in trouble. Swim!", JobUI.RED); return; }
        var at = Place.pos + side * Random.Range(-9f, 9f) - look * 1.5f; if (!Npcs.HiddenAny(Place.pos, 10, 45, out var pos, out float yaw) && !Npcs.Beside(Place.pos, 7, 14, out pos, out yaw, out _)) { nextT = 4; return; } var q = Somebody(out var kind, .3f); other = Bring(q, pos, yaw); bool fool = r < .8f; ev = fool ? 3 : 4; t2 = 0; other.mind.GoTo(at, 1.6f, () => { if (other) { other.mind.Set(global::Job.Scene); if (!fool) { var bp = BodyPose.On(other.body); bp.seat = .12f; bp.Set(BodyPose.P.Sit); Npcs.Bark(other, Pick(DIZZY)); } else Npcs.Bark(other, Pick(BOTTLE)); } }, .8f); Mark("who", fool ? "Somebody throws bottles into the lake" : "Somebody does not feel well", at, "?").ped = other;
    }
    protected new Friends.Mark Mark(string id, string name, Vector3 pos, string letter, bool goal = false) { base.Mark(id, name, pos, letter, goal); return Friends.markers.Find(m => m.id == "job." + id) ?? new Friends.Mark(); }
    bool towing;
    void Rescue(float dt)
    {
        var s = bad; if (s == null || !s.p || s.p.Dead) { ev = 0; Unmark("help"); return; } t2 += dt; float d = Dist(P.transform.position, s.at); if (!towing)
        {
            line = "Swim out"; sub = $"{d:0} m. Reach them before they go under."; bar = 1 - s.trouble / 48; barText = "air"; JobUI.Tag(new Vector3(s.at.x, 1.1f, s.at.z), "help", JobUI.RED, 18, 90); if (d < 2.6f && !P.InCar && !P.IsDown && (P.Swimming || d < 1.6f)) { Ask("<b>E</b>   Hold them"); if (EDown || Jobs.ctlHeld) Hold(); } if (s.trouble > 48) { Count(0, 1.4f); Bad("Your colleague had to jump in"); Gone(s); s.trouble = -1; ev = 0; Unmark("help"); }
        }
        else { towT += dt; line = "Bring them to the shore"; sub = $"{Dist(P.transform.position, Place.pos):0} m to your chair."; bar = 1 - towT / 60; barText = "time"; if (!P.Swimming && !World.Lake(P.transform.position)) { Ask("<b>E</b>   Lay them down"); if (EDown || Jobs.ctlHeld) Lay(); } if (towT > 60) { Count(.3f, 1); Gone(s); ev = 0; towing = false; Unmark("help"); } }
    }
    void Hold() { towing = true; towT = 0; Unmark("help"); Mark("help", "The shore", Place.pos, "S", true); BodyPose.On(bad.p.body).Set(BodyPose.P.None); JobUI.Pop("Got them. Back to the shore", JobUI.GREEN); }
    void Lay() { var s = bad; towing = false; ev = 2; t2 = 0; Unmark("help"); lay = P.transform.position + P.transform.forward * .9f; if (World.Lake(lay)) lay = P.transform.position - look * 1.4f; lay.y = P.transform.position.y; s.out1 = true; s.p.enabled = true; s.p.body.Swim = false; s.p.mind.Set(global::Job.Scene); s.p.mind.Place(lay, P.transform.eulerAngles.y + 180); var bp = BodyPose.On(s.p.body); bp.seat = .10f; bp.Set(BodyPose.P.Sit); cpr = s.trouble > 20 || Random.value < .5f ? new JobRhythm(10) : null; if (cpr == null) Choose("They breathe, but they are not here.", 16, ("On the side, keep them warm", () => Wake(1)), ("Slap them", () => Wake(.35f)), ("Give them a schnapps", () => Wake(.2f))); else JobUI.Swallow(); }
    void Revive(float dt) { var s = bad; t2 += dt; line = cpr != null ? "Press in time" : "What now?"; sub = cpr != null ? "Space when the ring meets the circle." : ""; P.Hold(.2f); P.FaceTo(lay, dt); if (s.p && s.p.mind != null && !s.p.Dead) s.p.Halt(); if (cpr != null) { var h = JobHands.On(P.body); h.Set(JobHands.P.Both); float a = Mathf.Abs(Mathf.Sin(t2 * 5)) * .08f; h.a = lay + Vector3.up * (.55f - a); h.b = h.a + P.transform.right * -.08f; cpr.Draw(dt, "Bring them back"); if (cpr.Over) Wake(cpr.Score); else if (t2 > 24) Wake(cpr.Score * .6f); } else if (!Choosing && t2 > 18) Wake(.4f); }
    void Wake(float q) { if (ev != 2) return; var s = bad; ev = 0; cpr = null; JobHands.Off(P.body); bool star = s.p && s.p.who != null && s.p.who.job != null && Array.IndexOf(Jobs.FAMOUS, s.p.who.job) >= 0; float air = Mathf.Clamp01(1.3f - s.trouble / 48); float all = q * .6f + air * .4f; Task(all, 70, Tip(all, star ? 150 : 40), "Life saved"); if (s.p) { BodyPose.On(s.p.body).Set(BodyPose.P.None); Npcs.Bark(s.p, Pick(star ? STARLINE : SAVED)); Npcs.Know(s.p.who); Npcs.Like(s.p.who, 14); if (all > .8f) Npcs.Befriend(s.p.who); } Gone(s); }
    void Gone(Swimmer s) { s.out1 = true; if (s.p) { var p = s.p; p.enabled = true; p.body.Swim = false; if (World.Lake(p.transform.position)) { var q = Place.pos - look * 2 + side * Random.Range(-3f, 3f); p.mind.Place(q, 0); } Friends.Later(4, () => { if (p) Send(p); }); } bad = null; }
    void Whistle(float dt) { if (!other || other.Dead || other.mind == null) { ev = 0; Unmark("who"); return; } t2 += dt; line = "Stop them"; sub = "Get close and blow the whistle."; bar = 1 - t2 / 45; barText = "patience"; if (other.mind.job == global::Job.Scene) { other.Halt(); if (Time.frameCount % 220 == 0) BodyPose.On(other.body).Set(BodyPose.P.Cheer, 1); } if (OnFoot && Dist(other.transform.position, P.transform.position) < 9) { Ask("<b>E</b>   Whistle"); if (EDown || Jobs.ctlHeld) Blow(); } if (t2 > 45) { Count(.3f, .6f); Bad("Glass in the water"); fines += 10; OtherGone(); } }
    void Blow() { Sfx.Play(Sfx.Hiss, .7f, 2.4f); Sfx.Play(Sfx.Chime, .5f, 2.6f); BodyPose.On(P.body).Set(BodyPose.P.Glass, 1); Npcs.Bark(other, Pick(OBEY)); Task(Mathf.Clamp01(1.2f - t2 / 45), 18, 0, "Whistled"); OtherGone(); }
    void Dizzy(float dt) { if (!other || other.Dead || other.mind == null) { ev = 0; Unmark("who"); return; } t2 += dt; line = "Look after them"; sub = "Somebody has had too much sun."; bar = 1 - t2 / 60; barText = "time"; if (other.mind.job == global::Job.Scene) other.Halt(); if (OnFoot && Dist(other.transform.position, P.transform.position) < 2.6f && !Choosing) { Ask("<b>E</b>   Look after them"); if (EDown || Jobs.ctlHeld) Choose("Hot, dry skin, confused.", 16, ("Shade, water, wet cloth", () => { Task(1, 24, 6, "Heat stroke"); Say(other.who, "Better. Much better."); OtherGone(); }), ("\"Jump into the lake!\"", () => { Task(.2f, 6, 0, "Heat stroke"); OtherGone(); }), ("A cold beer", () => { Task(.15f, 6, 0, "Heat stroke"); OtherGone(); })); } if (t2 > 60) { Count(.2f, .8f); Bad("They collapsed"); OtherGone(); } }
    void OtherGone() { ev = 0; Unmark("who"); if (other) { var p = other; BodyPose.On(p.body).Set(BodyPose.P.None); Friends.Later(3, () => { if (p) Send(p); }); } other = null; }
    public override void End() { foreach (var s in all) if (s.p && !s.out1) { people.Remove(s.p); if (s.p.who != null) s.p.who.ped = null; Object.Destroy(s.p.gameObject); } all.Clear(); G.player.sprintBoost = 0; Clean(); }
    public override IEnumerator Demo(bool well)
    {
        for (int n = 0; n < 2 && Jobs.shift == this; n++) { var l = all.FindAll(s => !s.out1 && s.p); if (l.Count == 0) yield break; bad = l[0]; bad.trouble = well ? 2 : 46; ev = 1; t2 = 0; towing = false; yield return Sec(well ? .8f : 3); if (!well) continue; Stand(new Vector3(bad.at.x, .05f, bad.at.z) + Vector3.right, 0); yield return Sec(.8f); if (ev == 1) Hold(); yield return Sec(1.2f); Stand(Place.pos - look * 1.5f, Yaw(look)); yield return Sec(.5f); if (ev == 1) Lay(); yield return Sec(.8f); if (cpr != null) { for (float w = 0; w < 11 && cpr != null; w += Time.deltaTime) { float k = Mathf.Repeat(cpr.t + .3f, .6f) - .3f; if (Mathf.Abs(k) < .03f) cpr.Press(); yield return null; } } else PickChoice(0); yield return Sec(1.2f); }
        if (!well) { Count(.1f, 1); }
    }
}

// Paramedic trainee: drive the ambulance, look, decide what to do first, and bring those who need it to the hospital.
public class MedicShift : DriveShift
{
    class Case { public string name, look; public (string q, string[] a)[] steps; public bool hospital, cpr; }      // the first answer is right
    static (string, string[]) S(string q, params string[] a) => (q, a);
    static readonly Case[] CASES = {
        new Case { name = "Heat stroke", look = "Hot, dry skin, confused, has sat in the sun for hours.", hospital = true, steps = new[] { S("First?", "Into the shade", "Slap the cheeks", "A strong coffee"), S("Then?", "Cool with wet cloths", "A thick blanket", "Let them walk it off"), S("To drink?", "Small sips of water", "A cold beer", "Salt") } },
        new Case { name = "Deep cut", look = "Broken bottle, a deep cut in the arm, bleeding.", steps = new[] { S("First?", "Press on it with a clean cloth", "Wash it in the fountain", "Pour whisky on it"), S("Then?", "Hold the arm up", "Let it hang down", "Shake it"), S("And then?", "A firm bandage", "A plaster with a duck", "Leave it open") } },
        new Case { name = "Fainted", look = "Pale, sweaty, fell over in the queue, awake again.", steps = new[] { S("First?", "Lay them flat, legs up", "Stand them up", "Shake them"), S("Check?", "Pulse and breathing", "Their wallet", "The time"), S("And then?", "Sit up slowly, water", "Run a little", "A cigarette") } },
        new Case { name = "Ankle", look = "Fell off high heels. The ankle is thick and blue.", steps = new[] { S("First?", "Take the weight off it", "Ask them to jump", "Pull"), S("Then?", "Cool it", "Heat it", "Rub it hard"), S("And then?", "Bandage, leg up", "Tight shoe on", "Dance") } },
        new Case { name = "Not breathing", look = "Does not answer. Does not breathe.", hospital = true, cpr = true, steps = new[] { S("First?", "Check breathing, call for help", "Wait a while", "Give water") } },
        new Case { name = "Bee sting", look = "Swollen lips, breathes with a whistle, stung by a bee.", hospital = true, steps = new[] { S("First?", "The allergy pen from their bag", "Squeeze the sting", "Honey"), S("Then?", "Sit them upright", "Flat on the belly", "On their feet"), S("And then?", "Call ahead to the hospital", "Tell a joke", "Look for the bee") } },
        new Case { name = "Choking", look = "Hands at the throat, cannot speak. A hot dog is missing half.", steps = new[] { S("First?", "Five blows on the back", "Water", "Wait"), S("It is still stuck.", "Pull up under the ribs", "Push it down", "Turn them upside down"), S("It is out. And now?", "Let them breathe, stay", "Give it back", "Leave") } },
        new Case { name = "Drunk", look = "Smells of everything, snores on the pavement.", steps = new[] { S("First?", "Can you wake them?", "Take a selfie", "More to drink"), S("Then?", "On the side", "On the back", "On a horse"), S("And then?", "Keep warm, stay", "Cold shower", "Go home") } } };
    static readonly string[] THANKS = { "Thank you. You have kind hands.", "I thought that was it.", "Is my hat all right?" };
    static readonly string[] CROWD = { "Over here! Quick!", "They just fell over!", "I called you an hour ago! Well, a minute." };
    static readonly string[] INBACK = { "Are we there yet?", "Softly, please. Everything hurts.", "I can see my house from here." };
    static readonly string[] EXMED = { "Oh no. Is there another ambulance?" };
    static readonly string[] DOCTOR = { "We take it from here. Good work.", "Put it on the list. Next." };
    Case c; Person who; string kind = ""; Ped patient, witness; int step, at, errors; Vector3 spot; float wait = 2, t2, lim, barkT; readonly int[] mix = { 0, 1, 2 }; JobRhythm cpr; protected override bool Busy => step >= 2; Vector3 hosp; int lastCase = -1;
    public override void Begin() { Vehicle(CarType.Ambulance, new Color(.95f, .95f, .95f), null, Color.white, null); JobDoors.Kerb(World.hospital, out hosp, out _); line = "Get into the ambulance"; sub = "It stands near the post."; }
    public override void Tick(float dt)
    {
        if (!CarOk(dt)) return; bar = -1; barText = null; barkT -= dt; if (step == 0) { line = Driving || done > 0 ? "Waiting for a call" : "Get into the ambulance"; wait -= dt; if (wait <= 0 && (Driving || done > 0)) Call(); return; } t2 += dt;
        if (step == 1)
        {
            float d = Dist(P.transform.position, spot); line = "Emergency"; sub = $"{JobDoors.Address(spot)}, {d:0} m"; bar = 1 - t2 / lim; barText = "time"; if (!patient && d < 90 && (d > 25 || !G.NpcSees(spot))) { patient = Bring(who, spot, Random.Range(0, 360)); var bp = BodyPose.On(patient.body); bp.seat = .10f; bp.Set(BodyPose.P.Sit); var q = Npcs.Roll(Random.value < .5f); q.named = true; witness = Bring(q, spot + Dir(Random.Range(0, 360)) * 1.7f, 0); } if (patient && patient.mind != null) patient.Halt(); if (witness && witness.mind != null && witness.mind.job == global::Job.Scene) { witness.Halt(); witness.Turn(d < 30 ? P.transform.position : spot, dt); if (d < 45 && barkT <= 0) { barkT = 8; Npcs.Bark(witness, Pick(CROWD)); BodyPose.On(witness.body).Set(BodyPose.P.Wave, 2); } } if (patient && patient.Dead || t2 > lim + 40) { Count(.05f, 1.2f); Bad("You came too late"); Over(); return; } if (patient && OnFoot && Dist(P.transform.position, patient.transform.position) < 2.5f) { Ask("<b>E</b>   Help"); if (EDown) Treat(); }
        }
        else if (step == 2) { if (station == null) { step = 1; return; } if (G.busy || P.IsDown) { Close(); step = 1; return; } P.Hold(.2f); if (patient) { P.FaceTo(patient.transform.position, dt); patient.Halt(); } line = c.name; sub = ""; if (cpr != null) { var h = JobHands.On(P.body); h.Set(JobHands.P.Both); float a = Mathf.Abs(Mathf.Sin(t2 * 5)) * .08f; h.a = spot + Vector3.up * (.5f - a); h.b = h.a - P.transform.right * .08f; cpr.Draw(dt, "Press in time"); if (cpr.Over) { if (cpr.Score < .55f) errors += 2; cpr = null; JobHands.Off(P.body); Treated(); } } else Ask3(); }
        else if (step == 3) { line = "They get in"; sub = "Open the door for them."; if (patient && patient.st == Ped.State.Ride) { step = 4; t2 = 0; World.Route(van.transform.position, hosp, out float len); lim = Mathf.Max(40, len / 12 + 26); ride.Start(van); Mark("call", "The hospital", hosp, "H", true); } else if (t2 > 12 && patient) patient.Sit(van, 2); }
        else if (step == 4) { float d = Dist(van.transform.position, hosp); line = "To the hospital"; sub = $"{d:0} m. Quick, but softly."; ride.Tick(dt); bar = Mathf.Min(ride.comfort, 1 - Mathf.Max(0, t2 - lim * .4f) / lim); barText = "patient"; if (barkT <= 0) { barkT = Random.Range(12f, 20f); if (!G.hud.Speaking) Say(who, kind == "ex" ? Pick(EXMED) : Pick(INBACK)); } if (Stopped(hosp, 18)) Hospital(); }
    }
    void Call() { int k; do k = Random.Range(0, CASES.Length); while (k == lastCase); lastCase = k; c = CASES[k]; who = Somebody(out kind, .3f); var l = JobDoors.Find(van.transform.position, 110, 330 + Lvl * 50, 1, 1); if (l.Count == 0) { wait = 3; return; } spot = l[0].pos + l[0].nrm * .3f; step = 1; t2 = 0; World.Route(van.transform.position, spot, out float len); lim = Mathf.Max(45, len / 12 + 24); van.SetSiren(true); Mark("call", "Emergency", spot, "+", true); JobUI.Pop("Call: " + (Lvl > 1 ? c.name.ToLower() : "somebody needs help"), JobUI.BLUE); errors = 0; cpr = null; }
    void Treat() { step = 2; at = 0; station = this; G.SetMenu(true); JobUI.Swallow(); van.SetSiren(false); Shuffle(); if (witness) Npcs.Pose(witness, BodyPose.P.Gasp, 2); }
    void Shuffle() { for (int i = 2; i > 0; i--) { int k = Random.Range(0, i + 1); int x = mix[i]; mix[i] = mix[k]; mix[k] = x; } }
    void Ask3() { var s = c.steps[at]; float w = 860, x = (JobUI.W - w) / 2, y = JobUI.H - 400; JobUI.Panel(x, y, w, 330, c.look, JobUI.RED); JobUI.Text(x + 30, y + 78, w - 60, 34, s.q, 26, Color.white, TextAnchor.UpperLeft, false, true); for (int i = 0; i < 3; i++) if (JobUI.Button(x + 30, y + 126 + i * 64, w - 60, 56, s.a[mix[i]], Key.Digit1 + i, JobUI.LIGHT)) { Choose3(mix[i]); return; } }
    public void Choose3(int k) { if (k != 0) { errors++; Bad("That makes it worse"); } else { Sfx.Play(Sfx.Chime, .4f, 1.5f); Count(1, .2f); var h = JobHands.On(P.body); h.Set(JobHands.P.Reach); h.a = spot + Vector3.up * .6f; Friends.Later(.8f, () => { if (Jobs.shift == this && cpr == null) JobHands.Off(P.body); }); } at++; Shuffle(); if (at >= c.steps.Length) { if (c.cpr && cpr == null) { cpr = new JobRhythm(12); t2 = 0; } else Treated(); } }
    void Close() { station = null; G.SetMenu(false); JobHands.Off(P.body); }
    void Treated() { Close(); float q = Mathf.Clamp01(1 - errors * .28f); if (patient) BodyPose.On(patient.body).Set(BodyPose.P.None); if (c.hospital && patient) { step = 3; t2 = 0; Task(q, 30, 0, c.name); var p = patient; p.mind.GoTo(Ped.DoorAt(van, 2), 1.3f, () => { if (p && van) p.Sit(van, 2); }, .9f); return; } Task(q, 42, Tip(q, kind == "celebrity" ? 90 : 14), c.name); Say(who, kind == "ex" ? Pick(EXMED) : Pick(THANKS)); Release(who, q > .6f ? 10 : -2); if (q > .8f && patient) { Npcs.Know(who); Npcs.Like(who, 10); } Over(); }
    void Hospital() { float q = Mathf.Clamp01(ride.comfort * .5f + .5f * Mathf.Clamp01(1.3f - t2 / lim)); Task(q, 34, Tip(q, kind == "celebrity" ? 120 : 20), "To the hospital"); G.hud.Say("Doctor", Pick(DOCTOR)); Release(who, 8); if (patient) patient.Unseat(); Over(); }
    void Over() { if (van) van.SetSiren(false); Unmark("call"); foreach (var p in new[] { patient, witness }) if (p) { var x = p; Friends.Later(4, () => { if (x) Send(x); }); } patient = witness = null; step = 0; wait = Random.Range(3f, 6f); }
    public override void Bumped(Car x, Collision k) { if (step == 4) ride.Crash(x, k); }
    public override void End() { if (station != null) Close(); if (van) van.SetSiren(false); base.End(); }
    public override IEnumerator Demo(bool well)
    {
        yield return DriveTo(Place.car, Place.carYaw, false); for (int n = 0; n < (well ? 2 : 1) && Jobs.shift == this; n++) { wait = 0; yield return Wait(() => step == 1, 5); if (step != 1) yield break; JobDoors.Kerb(spot, out var k, out float y); yield return DriveTo(k, y, !well); P.ExitCar(true); yield return Wait(() => patient, 4); if (!patient) { patient = Bring(who, spot, 0); } Stand(spot + Dir(40) * 1.4f, 220); yield return Sec(.5f); Treat(); yield return Sec(1); for (int i = 0; i < 4 && step == 2 && cpr == null; i++) { Choose3(well ? 0 : 1); yield return Sec(.4f); } for (float w = 0; w < 12 && cpr != null; w += Time.deltaTime) { float q = Mathf.Repeat(cpr.t + .3f, .6f) - .3f; if (Mathf.Abs(q) < .03f || !well && Random.value < .1f) cpr.Press(); yield return null; } yield return Wait(() => step == 4 || step == 0, 14); if (step == 4) { P.EnterCar(van); yield return null; if (!well) ride.Shake(.8f); PutCar(van, hosp, van.transform.eulerAngles.y); yield return Wait(() => step == 0, 5); } yield return Sec(.8f); }
    }
}

// The building site: carry sacks and planks, and show the crane where to go.
public class BuildShift : JobShift
{
    static readonly string[] SHOUT = { "Lift with your legs!", "Faster! The concrete is getting old!", "That one goes over there. No, there." };
    static readonly string[] CRANEMAN = { "I see you. Show me.", "Slowly now.", "I cannot see a thing up here. You are my eyes." };
    static readonly string[] WELL = { "Like a feather. Beautiful.", "You have good hands." };
    static readonly string[] CLANG = { "Hey! That was a column!", "You want to pay for that?" };
    static readonly string[] WATCH = { "Watch out! Above you!" };
    GameObject load, rope, frame; float lx, ly, vx, vy, sway, swayV, tx, t2, boom = 22; int sig, step, left0, piece, hits; bool holding, plank; Vector3 from, to; float delay; int want; public override float Far => 34; public override bool CanEnd => step != 2; Transform T => Place.body.t; const float Z = 10.2f, TOP = 16.9f; static readonly float[] COLS = { -7.02f, -3.83f, -.63f };
    public override void Begin() { step = 0; NextCarry(); planned = 0; }
    void NextCarry() { step = 1; left0 = 3 + Lvl / 2; piece = 0; NextPiece(); }
    void NextPiece() { plank = piece % 3 == 2; from = Place.P(plank ? "planks" : "bags"); to = Place.P("drop", Random.Range(0, Place.Count("drop"))); Mark("goal", plank ? "Planks" : "Sacks", from, plank ? "P" : "S"); }
    public override void Tick(float dt)
    {
        bar = -1; barText = null; boom -= dt; if (step == 1) Carry(dt); else if (step == 2) Crane(dt); if (boom < 0 && step == 1 && !Choosing) { boom = Random.Range(40f, 70f); G.hud.Say(job.person != null ? job.boss : "Foreman", WATCH[0]); Sfx.Play(Sfx.Clang, .7f, .6f); bool leftSafe = Random.value < .5f; Choose(leftSafe ? "A beam comes down on your RIGHT!" : "A beam comes down on your LEFT!", 3.2f, ("Jump left", () => Jump(leftSafe)), ("Jump right", () => Jump(!leftSafe))); Friends.Later(3.4f, () => { if (Jobs.shift == this && !jumped) Jump(false); jumped = false; }); }
    }
    bool jumped; void Jump(bool ok) { jumped = true; if (ok) { Good("Close! Nothing happened"); Count(1, .3f); } else { G.Hurt(12); G.hurtFlash = .5f; P.body.Hit(Vector3.back, 1); Bad("It grazed your shoulder"); Sfx.Play(Sfx.CrashSmall, .7f); } }
    void Carry(float dt)
    {
        line = holding ? "Carry it over" : plank ? "Take a plank" : "Take a sack"; sub = $"{left0 - piece} more, then the crane."; bar = left / span; barText = "time"; if (!OnFoot) return; if (!holding) { JobUI.Tag(from + Vector3.up * 1.2f, plank ? "planks" : "sacks", JobUI.GOLD, 17, 30); if (Dist(P.transform.position, from) < 1.9f) { Ask("<b>E</b>   Lift"); if (EDown) Lift(); } return; }
        JobUI.Tag(to + Vector3.up * 1.2f, "here", JobUI.GREEN, 17, 30); if (P.IsDown || P.Speed > 5.2f) { t2 += dt; if (t2 > 1.1f) { Bad("You dropped it"); Count(.3f, .4f); JobHands.Off(P.body); holding = false; t2 = 0; return; } } else t2 = 0; if (Dist(P.transform.position, to) < 1.7f) { Ask("<b>E</b>   Put it down"); if (EDown) Put(); }
    }
    void Lift() { holding = true; t2 = 0; JobHands.On(P.body).Set(plank ? JobHands.P.Shoulder : JobHands.P.Box, plank ? JobProps.Beam() : JobProps.Sack()); Mark("goal", "Put it here", to, "X"); if (Random.value < .3f && job.person != null && job.person.Alive) Npcs.Bark(job.person.ped, Pick(SHOUT)); }
    void Put() { var o = JobHands.On(P.body).Let(); JobHands.Off(P.body); if (o) { Thing(o); o.transform.SetPositionAndRotation(to + new Vector3(Random.Range(-.3f, .3f), .02f + piece * .03f, Random.Range(-.3f, .3f)), Quaternion.Euler(0, Random.Range(0, 180), 0)); } holding = false; Sfx.At(Sfx.StepDirt, to, .6f, .6f, 20); piece++; Task(1, 15, 0, plank ? "Plank" : "Sack"); if (piece >= left0) ToCrane(); else NextPiece(); }
    void ToCrane()
    {
        step = 2; hits = 0; delay = 0; sig = want = 0; vx = vy = sway = swayV = 0; lx = .9f; ly = .5f; tx = Random.value < .5f ? -5.42f : -2.23f; t2 = 0; if (!load) { load = Thing(JobProps.Copy("crane load", d => { d.Box("wood:oak", -.7f, .7f, 0, .1f, -.5f, .5f); for (int i = 0; i < 4; i++) for (int k = 0; k < 3; k++) d.Box(i % 2 == 0 ? "kit:Brick" : "kit:PaintOrange", -.64f + k * .43f, -.24f + k * .43f, .1f + i * .13f, .22f + i * .13f, -.45f, .45f); foreach (int s in new[] { -1, 1 }) d.Rod("kit:SteelDark", new Vector3(s * .66f, .05f, 0), new Vector3(0, 1.4f, 0), .012f); })); rope = Thing(JobProps.Copy("crane rope", d => d.Box("kit:PaintBlack", -.015f, .015f, 0, 1, -.015f, .015f))); frame = Thing(JobProps.Copy("crane frame", d => { foreach (int s in new[] { -1, 1 }) { d.Box("kit:PaintYellow", -.85f, .85f, 0, .02f, s * .62f - .04f, s * .62f + .04f); d.Box("kit:PaintYellow", s * .82f - .04f, s * .82f + .04f, 0, .02f, -.62f, .62f); } })); } frame.transform.SetPositionAndRotation(T.TransformPoint(new Vector3(tx, 3.37f, Z)), T.rotation); Pose(); Mark("goal", "Crane signals", Place.P("signal"), "C"); Say(job.person, Pick(CRANEMAN)); Sfx.Play(Sfx.Rattle, .4f, .6f);
    }
    void Pose() { var p = T.TransformPoint(new Vector3(lx + sway, ly, Z)); load.transform.SetPositionAndRotation(p, T.rotation); var top = T.TransformPoint(new Vector3(lx, TOP, Z)); var hook = p + Vector3.up * 1.4f; rope.transform.SetPositionAndRotation(hook, Quaternion.LookRotation(T.forward, (top - hook).normalized)); rope.transform.localScale = new Vector3(1, (top - hook).magnitude, 1); }
    void Crane(float dt)
    {
        bool on = station != null; line = "Signal the crane"; sub = on ? "Arrow keys: up, down, left, right. Space: stop. Let it down on the yellow frame." : "Go to the signal spot."; if (!on) { Physic(dt); JobUI.Tag(Place.P("signal") + Vector3.up * 1.4f, "signals", JobUI.GOLD, 17, 30); if (OnFoot && Dist(P.transform.position, Place.P("signal")) < 1.8f) { Ask("<b>E</b>   Give signals"); if (EDown) Enter(); } return; }
        if (G.busy || P.IsDown) { Leave(); return; } t2 += dt; bar = Mathf.Clamp01(1 - t2 / 55); barText = "time"; P.Hold(.2f); G.rig.overrideOn = true; var a = T.TransformPoint(new Vector3(-1.2f, 3.4f, -.4f)); var b = T.TransformPoint(new Vector3(-2.6f, 3.8f, Z)); G.rig.ovPos = Vector3.Lerp(G.rig.ovPos, a, 1 - Mathf.Exp(-dt * 5)); G.rig.ovLook = Vector3.Lerp(G.rig.ovLook, b, 1 - Mathf.Exp(-dt * 5)); G.rig.ovFov = 62; P.FaceTo(T.TransformPoint(new Vector3(-1.2f, 0, Z)), dt); Key[] K = { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow }; string[] L = { "Up", "Down", "Left", "Right" }; float x = JobUI.W / 2 - 310, y = JobUI.H - 130; for (int i = 0; i < 4; i++) if (JobUI.Button(x + i * 124, y, 116, 56, L[i], K[i], sig == i + 1 ? new Color(1, .8f, .3f, .7f) : JobUI.LIGHT, true, 21)) Show(i + 1); if (JobUI.Button(x + 496, y, 124, 56, "Stop", Key.Space, new Color(.7f, .25f, .2f, .8f), true, 21)) Show(0); if (JobUI.Button(x + 180, y - 70, 260, 54, "Set it down", Key.Enter, new Color(.2f, .6f, .3f, .9f), ly < 3.62f && Mathf.Abs(lx - tx) < 1)) { Land(); return; } if (JobUI.At(T.TransformPoint(new Vector3(tx, 3.5f, Z)), out var fp)) JobUI.Text(fp.x - 60, fp.y - 60, 120, 30, "v", 26, JobUI.GOLD, TextAnchor.MiddleCenter, false, true); Physic(dt); if (t2 > 80) Land();
    }
    public void Show(int s) { if (sig == s) return; sig = s; delay = .28f; var h = JobHands.On(P.body); h.sig = s == 0 ? 5 : s; h.Set(JobHands.P.Signal); Sfx.Play(Sfx.Click, .4f, 1.2f); }
    void Physic(float dt)
    {
        if (!load) return; if (delay > 0) { delay -= dt; if (delay <= 0) want = sig; } float gx = want == 3 ? -1.6f : want == 4 ? 1.6f : 0, gy = want == 1 ? 1.8f : want == 2 ? -1.5f : 0; float ax = Mathf.MoveTowards(vx, gx, dt * 2.2f) - vx; vx += ax; vy = Mathf.MoveTowards(vy, gy, dt * 3); swayV += (-sway * 5 - swayV * .7f) * dt - ax * .75f; sway += swayV * dt; sway = Mathf.Clamp(sway, -.8f, .8f); float ox = lx, oy = ly; lx = Mathf.Clamp(lx + vx * dt, -9.6f, 1.1f); ly = Mathf.Clamp(ly + vy * dt, .5f, 14); bool slab = lx + sway > -8.3f && lx + sway < .6f; if (slab && ly < 3.4f) { if (oy >= 3.39f) { ly = 3.4f; vy = 0; } else { lx = ox; vx = 0; Hit(); } } if (ly < 5.1f && slab) foreach (float c in COLS) if (Mathf.Abs(lx + sway - c) < .9f) { if (Mathf.Abs(ox - c) >= Mathf.Abs(lx - c) || oy >= 5.1f) { lx = ox; ly = Mathf.Max(oy, ly); vx = vy = 0; swayV *= -.5f; Hit(); } break; } Pose();
    }
    float hitT; void Hit() { if (Time.time < hitT) return; hitT = Time.time + 1.2f; hits++; Sfx.At(Sfx.Clang, load.transform.position, .9f, .7f, 60); Bad("Clang"); Say(job.person, Pick(CLANG)); }
    void Enter() { station = this; G.SetMenu(true); JobUI.Swallow(); P.Teleport(Place.P("signal") + Vector3.up * .03f, T.eulerAngles.y); G.rig.ovPos = G.cam.transform.position; G.rig.ovLook = G.cam.transform.position + G.cam.transform.forward * 5; Show(0); Unmark("goal"); }
    void Leave() { station = null; G.rig.overrideOn = false; G.SetMenu(false); JobHands.Off(P.body); }
    void Land() { float off = Mathf.Abs(lx + sway - tx); float q = Mathf.Clamp01(1.15f - off * .7f - hits * .16f - Mathf.Max(0, t2 - 45) * .02f); if (t2 > 79) q = .15f; Leave(); Sfx.At(Sfx.CrashSmall, load.transform.position, .6f, .6f, 60); Task(q, 60, 0, "Crane load"); if (q > .7f) Say(job.person, Pick(WELL)); if (load) { things.Remove(load); Object.Destroy(load); things.Remove(rope); Object.Destroy(rope); things.Remove(frame); Object.Destroy(frame); load = rope = frame = null; } if (left < 30) left = 0; NextCarry(); }
    public override void End() { if (station != null) Leave(); Clean(); }
    public override IEnumerator Demo(bool well)
    {
        for (int i = 0; i < (well ? left0 : 1) && step == 1 && Jobs.shift == this; i++) { Stand(from + T.forward * -.6f, 0); yield return Sec(.35f); Lift(); yield return Sec(.5f); Stand(to + Vector3.right * .8f, -90); yield return Sec(.4f); if (Choosing) PickChoice(0); if (holding) Put(); yield return Sec(.2f); } if (step == 1) ToCrane(); Stand(Place.P("signal"), T.eulerAngles.y); yield return Sec(.5f); Enter(); yield return Sec(.6f); if (!well) { hits = 4; t2 = 70; lx = tx + .95f; ly = 3.45f; yield return Sec(.8f); Land(); yield return Sec(.6f); yield break; }
        Show(1); for (float w = 0; w < 8 && ly < 6.4f; w += Time.deltaTime) yield return null; Show(0); yield return Sec(.8f); Show(3); for (float w = 0; w < 8 && lx > tx + .55f; w += Time.deltaTime) yield return null; Show(0); yield return Sec(3); Show(lx > tx ? 3 : 4); for (float w = 0; w < 2 && Mathf.Abs(lx - tx) > .22f; w += Time.deltaTime) yield return null; Show(0); yield return Sec(2); Show(2); for (float w = 0; w < 6 && ly > 3.45f; w += Time.deltaTime) yield return null; Show(0); yield return Sec(.5f); if (step == 2) Land(); yield return Sec(.6f);
    }
}
