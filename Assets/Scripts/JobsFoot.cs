using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The street cleaner: sweep up the litter, tie up the bags, scrub the walls. The street has its own ideas.
public class CleanShift : JobShift
{
    class Dirt { public Vector3 at, n; public float yaw, work; public int kind; public GameObject go; public bool done; public string text; }      // kind 0 litter, 1 bag, 2 paint on a wall
    static readonly string[] TAGS = { "KAKTUS WAS HERE", "EAT MORE SAND", "MOO", "LEFT IS RIGHT", "CALL MOM", "NO WATER NO CRY", "BIRDS LIE" };
    static readonly string[] LITTERER = { "What? It is only a cup.", "That is what you are here for, no?" };
    static readonly string[] SORRY = { "Oh. Right. Sorry. I will take it.", "You are right. My mother would be ashamed." };
    static readonly string[] RUDEBACK = { "Sweep it yourself, broom boy.", "I pay taxes, pal." };
    static readonly string[] PRAISE = { "Thank you for what you do.", "The street looks lovely today.", "Somebody should give you a medal." };
    static readonly string[] LOST = { "Excuse me, which way is Downtown?", "Is the Strip to the left or to the right?" };
    static readonly string[] OWNERLINE = { "Have you seen a wallet? Brown, with a picture of a goat?" };
    static readonly string[] GRATEFUL = { "All of it is still in there! Here, please, take this.", "There are honest people left!" };
    readonly List<Dirt> all = new List<Dirt>(); Dirt cur; float eventT = 14, walkT; Ped other; int eventKind; GameObject wall; public override float Far => 260; Vector3 mid;
    public override void Begin()
    {
        mid = Place.pos; int n = 10 + Lvl; for (int i = 0; i < 140 && all.Count < n; i++) { if (!World.RandomWalkNear(mid, 12, 120, out int w, out float s)) continue; var q = World.walks[w].Eval(s, out var tan); var o = World.FromRoad(q); q += o * Random.Range(-.6f, .9f); q.y = World.CURB; if (World.Lake(q) || World.OnRoad(q.x, q.z) || World.Built(q) || Props.Taken(q, .5f) || all.Exists(x => Dist(x.at, q) < 7)) continue; int kind = all.Count % 5 == 4 ? 1 : 0; Put(new Dirt { at = q, kind = kind, yaw = Random.Range(0, 360) }); }
        for (int i = 0; i < 30 && all.FindAll(x => x.kind == 2).Count < 3; i++) { var l = JobDoors.Find(mid, 10, 130, 1, 1); if (l.Count == 0) break; var d = l[0]; var side = Vector3.Cross(Vector3.up, d.nrm); var from = d.pos + Vector3.up * 1.3f + side * Random.Range(-2.2f, 2.2f); if (!Physics.Raycast(from, -d.nrm, out var h, 3.5f, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(h.normal.y) > .2f || all.Exists(x => Dist(x.at, h.point) < 9)) continue; Put(new Dirt { at = h.point, n = h.normal, kind = 2, text = Pick(TAGS) }); }
        planned = all.Count; if (planned < 3) { left = 0; return; } JobHands.On(P.body).Set(JobHands.P.Broom, JobProps.Broom()); Next();
    }
    void Put(Dirt d)
    {
        if (d.kind == 2) { var g = new GameObject("paint on the wall"); Thing(g); g.transform.SetPositionAndRotation(d.at + d.n * .03f, Quaternion.LookRotation(-d.n)); var t = RoomKind.Sign(g.transform, Vector3.zero, 2.2f, .5f, d.text, Color.HSVToRGB(Random.value, .8f, .9f)); t.transform.parent.localRotation = Quaternion.Euler(0, 0, Random.Range(-9f, 9f)); d.go = g; } else { d.go = Thing(d.kind == 1 ? JobProps.Bag(Random.Range(0, 3)) : JobProps.Litter(Random.Range(0, 5))); if (Physics.Raycast(d.at + Vector3.up * 1.5f, Vector3.down, out var h, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) d.at.y = h.point.y; d.go.transform.SetPositionAndRotation(d.at, Quaternion.Euler(0, d.yaw, 0)); } all.Add(d);
    }
    void Next() { Dirt b = null; float bd = 1e9f; foreach (var d in all) if (!d.done && Dist(d.at, P.transform.position) < bd) { bd = Dist(d.at, P.transform.position); b = d; } cur = b; if (b != null) Mark("dirt", b.kind == 2 ? "Paint on a wall" : b.kind == 1 ? "Rubbish bag" : "Litter", b.at, "*", true); else Unmark("dirt"); }
    public override void Tick(float dt)
    {
        if (cur == null || cur.done) Next(); if (cur == null) return; bar = left / span; barText = "time"; line = cur.kind == 2 ? "Scrub the wall" : cur.kind == 1 ? "Tie up the bag" : "Sweep it up"; sub = $"{all.FindAll(d => !d.done).Count} to go, the next {Dist(P.transform.position, cur.at):0} m away."; var h = JobHands.On(P.body); if (!P.InCar && !P.IsDown && h.Now == JobHands.P.None && OnFoot) h.Set(JobHands.P.Broom, JobProps.Broom()); Dirt near = null; float nd = 2.1f; foreach (var d in all) if (!d.done) { float q = Dist(P.transform.position, d.at); if (q < nd) { nd = q; near = d; } if (q < 18) JobUI.Tag(d.at + Vector3.up * (d.kind == 2 ? .7f : .8f), d.kind == 2 ? "wall" : d.kind == 1 ? "bag" : "litter", JobUI.SOFT, 15, 18); } h.work = 0;
        if (near != null && OnFoot && !Choosing) { float need = near.kind == 2 ? 2.8f : near.kind == 1 ? 1.1f : 1.6f; Ask(near.kind == 2 ? "Hold <b>E</b>   Scrub" : near.kind == 1 ? "Hold <b>E</b>   Tie it up" : "Hold <b>E</b>   Sweep"); if (EHeld) { near.work += dt; P.Hold(.1f); P.FaceTo(near.at, dt); if (near.kind == 2) { h.Set(JobHands.P.Reach); h.a = near.at + near.n * .06f + Vector3.up * (.15f + Mathf.Sin(Time.time * 8) * .18f) + Vector3.Cross(Vector3.up, near.n) * Mathf.Sin(Time.time * 5) * .3f; near.go.transform.localScale = Vector3.one * Mathf.Lerp(1, .55f, near.work / need); } else { h.work = 1; if (near.kind == 0) near.go.transform.localScale = Vector3.one * Mathf.Lerp(1, .25f, near.work / need); if (Time.frameCount % 16 == 0) { Sfx.At(Sfx.StepDirt, near.at, .35f, 1.2f, 15); Fx.Dust(near.at + Vector3.up * .1f, P.transform.forward * .3f, .25f, .12f); } } bar = near.work / need; barText = ""; if (near.work >= need) Done(near); } else if (near.kind == 2 && h.Now == JobHands.P.Reach) h.Set(JobHands.P.Broom, JobProps.Broom()); }
        eventT -= dt; Event(dt);
    }
    void Done(Dirt d) { d.done = true; if (d.kind == 1) Sfx.At(Sfx.Rattle, d.at, .4f, .7f, 12); if (d.kind != 1 && d.go) { things.Remove(d.go); Object.Destroy(d.go); } else if (d.go) d.go.transform.localScale = Vector3.one * 1.05f; if (d.kind == 2) JobHands.On(P.body).Set(JobHands.P.Broom, JobProps.Broom()); Task(.75f + .25f * Mathf.Clamp01(left / span + .4f), d.kind == 2 ? 26 : d.kind == 1 ? 16 : 13, 0, d.kind == 2 ? "Clean wall" : d.kind == 1 ? "Bag" : "Litter"); if (Random.value < .12f) foreach (var p in Ped.all) if (p && p.Free && Dist(p.transform.position, P.transform.position) < 9) { Npcs.Bark(p, Pick(PRAISE)); if (Random.value < .4f) { tips += 4; JobUI.Pop("Somebody gives you $4", JobUI.GREEN); } break; } }
    void Event(float dt)
    {
        if (other && (other.Dead || other.mind == null)) { other = null; } if (eventKind == 3 && other) { if (other.mind.job == global::Job.Scene) { other.Halt(); other.Turn(P.transform.position, dt); } if (Dist(other.transform.position, P.transform.position) < 2.4f && OnFoot && walletHad) { Ask("<b>E</b>   Give the wallet back"); if (EDown) { walletHad = false; Say(other.who, Pick(GRATEFUL)); Task(1, 0, 35, "Honest finder"); done--; Npcs.Know(other.who); Npcs.Like(other.who, 18); var p = other; other = null; Friends.Later(3, () => { if (p) Send(p); }); eventKind = 0; } } }
        if (eventT > 0 || Choosing || other) return; eventT = Random.Range(24f, 40f); float r = Random.value; if (r < .4f) { Ped b = null; foreach (var p in Ped.all) if (p && p.Free && Dist(p.transform.position, P.transform.position) < 12 && Dist(p.transform.position, P.transform.position) > 2) b = p; if (b == null) { eventT = 6; return; } var at = b.transform.position + b.transform.right * .6f; at.y = World.CURB; if (World.OnRoad(at.x, at.z)) return; Put(new Dirt { at = at, kind = 0, yaw = 0 }); planned++; Npcs.Bark(b, Pick(LITTERER)); Choose("They dropped it right in front of you.", 14, ("\"Excuse me, you lost something.\"", () => { if (Random.value < .6f) { Npcs.Bark(b, Pick(SORRY)); var d = all[all.Count - 1]; if (!d.done) { d.done = true; if (d.go) Object.Destroy(d.go); Task(1, 10, 0, "A lesson"); } } else Npcs.Bark(b, Pick(RUDEBACK)); }), ("Sweep and say nothing", () => Count(1, .2f)), ("Tell them what they are", () => { Npcs.Bark(b, "I will complain about you!"); Count(.4f, .4f); if (Random.value < .5f) { fines += 15; Bad("A complaint came in: $15"); } })); }
        else if (r < .7f) { var sp = World.spawn; bool left0 = Vector3.Dot(sp - P.transform.position, G.cam.transform.right) < 0; G.hud.Say("Tourist", LOST[1]); Choose("A tourist asks: is the Strip left or right of here?", 14, ("\"To the left.\"", () => Way(left0)), ("\"To the right.\"", () => Way(!left0)), ("\"No idea, I only sweep.\"", () => Count(.7f, .2f))); }
        else if (!walletHad && eventKind != 3) { JobUI.Pop("There is a wallet in the dirt", JobUI.GOLD); Choose("A wallet, $140 in it.", 16, ("Keep it safe for the owner", () => { walletHad = true; eventKind = 3; Friends.Later(8, OwnerComes); }), ("Take the money", () => { G.money += 140; Count(.4f, .6f); if (Random.value < .45f) { job.m.warns++; Bad("A camera saw you take it"); } }), ("Leave it there", () => Count(.8f, .2f))); }
    }
    bool walletHad; void Way(bool ok) { if (ok) { tips += 5; Good("That helped: +$5"); Count(1, .3f); } else { JobUI.Pop("They walk off the wrong way", JobUI.GOLD); Count(.4f, .3f); } }
    void OwnerComes() { if (Jobs.shift != this || !walletHad) return; if (!Npcs.HiddenAny(P.transform.position, 10, 45, out var pos, out float yaw)) { Friends.Later(6, OwnerComes); return; } var q = Somebody(out _, .2f); other = Bring(q, pos, yaw); Npcs.Bark(other, Pick(OWNERLINE)); other.mind.GoTo(P.transform.position, 2.2f, () => { if (other) other.mind.Set(global::Job.Scene); }, 2); Mark("owner", "Somebody looking for a wallet", pos, "?").ped = other; }
    protected new Friends.Mark Mark(string id, string name, Vector3 pos, string letter, bool goal = false) { base.Mark(id, name, pos, letter, goal); return Friends.markers.Find(m => m.id == "job." + id) ?? new Friends.Mark(); }
    public override void End() { int open = all.FindAll(d => !d.done).Count; if (open > 2) Count(.25f, open * .25f); Clean(); }
    public override IEnumerator Demo(bool well)
    {
        int n = 0; foreach (var d in all.ToArray()) { if (Jobs.shift != this || ++n > (well ? 99 : 3)) break; var v = d.kind == 2 ? d.n : Vector3.forward; Stand(d.at + v * .9f, Yaw(-v)); for (float w = 0; w < 3.4f && !d.done; w += Time.deltaTime) { Jobs.ctlHeld = true; if (Choosing) PickChoice(well ? 0 : 2); yield return null; if (!well && w > 1) break; } Jobs.ctlHeld = false; if (well && !d.done) Done(d); yield return null; } if (!well) { Count(.1f, 3); fines += 15; }
    }
}

// The night watch: go round, log in at the check points, look who is there, and stop whoever runs.
public class GuardShift : JobShift
{
    class Point { public Vector3 at; public JobDoor door; public bool done; public GameObject go; }
    static readonly string[] LOITER = { "I am only waiting for my brother. He is late. Two years.", "Is it forbidden to stand now?", "I lost my contact lens. And my car." };
    static readonly string[] GOING = { "All right, all right. I am going.", "Fine. Nice torch." };
    static readonly string[] DRUNKMAN = { "Are you the moon?", "Which one of you is the real guard?" };
    static readonly string[] THIEF = { "You never saw me!", "Catch me, torch boy!" };
    static readonly string[] CAUGHT = { "Okay! Okay! I give up!", "You run fast for a guard." };
    static readonly string[] BASE = { "All quiet? Keep walking.", "Base to patrol: coffee is on when you are done.", "Base to patrol: an alarm, somewhere near you. Run." };
    static readonly string[] FRIENDLINE = { "I brought you coffee. You look cold." };
    static readonly string[] EXLINE = { "Guarding things now? You never could keep anything." };
    readonly List<Point> pts = new List<Point>(); int cur, round; Light torch; Ped other; int ev; float evT = 12, t2, chase; Vector3 alarm; bool caught; public override float Far => 300; public override bool CanEnd => ev != 3;
    public override void Begin()
    {
        foreach (var d in JobDoors.Find(Place.pos, 18, 150, 6 + Lvl / 2, 22)) { var p = new Point { door = d }; p.at = d.pos; p.go = Thing(JobProps.Copy("check point", q => { q.Box("kit:PaintBlack", -.06f, .06f, 0, .2f, -.03f, .03f); q.Box("kit:PaintBlue", -.04f, .04f, .1f, .17f, -.034f, -.03f); q.Box("emit:warm", -.02f, .02f, .04f, .07f, -.034f, -.03f); })); var side = Vector3.Cross(Vector3.up, d.nrm); p.go.transform.SetPositionAndRotation(d.pos - d.nrm * 1.25f + side * 1.1f + Vector3.up * 1.2f, Quaternion.LookRotation(-d.nrm)); pts.Add(p); } if (pts.Count < 2) { left = 0; return; } var at = Place.pos; var sorted = new List<Point>(); while (pts.Count > 0) { Point b = null; foreach (var p in pts) if (b == null || Dist(p.at, at) < Dist(b.at, at)) b = p; pts.Remove(b); sorted.Add(b); at = b.at; } pts.AddRange(sorted); planned = pts.Count + 4 + Lvl / 2; var g = new GameObject("torch"); Thing(g); torch = g.AddComponent<Light>(); torch.type = LightType.Spot; torch.range = 26; torch.spotAngle = 48; torch.innerSpotAngle = 20; torch.intensity = 9; torch.color = new Color(1, .95f, .82f); torch.shadows = LightShadows.None; Aim(); G.hud.Say(job.boss, BASE[0]);
    }
    void Aim() { if (pts.Count == 0) return; if (cur >= pts.Count) { cur = 0; round++; foreach (var p in pts) p.done = false; } Mark("point", "Check point " + (cur + 1), pts[cur].at, (cur + 1).ToString(), ev == 0); }
    public override void Tick(float dt)
    {
        if (torch) { var b = P.body; torch.enabled = !P.InCar && G.night > .25f; torch.transform.SetPositionAndRotation(P.transform.position + Vector3.up * 1.15f + P.transform.right * .2f + P.transform.forward * .3f, Quaternion.LookRotation(Vector3.Lerp(P.transform.forward, G.cam.transform.forward, .6f) + Vector3.down * .12f)); } bar = -1; barText = null; evT -= dt; if (ev == 0 && evT <= 0 && !Choosing) Event();
        if (ev == 3) { Chase(dt); return; } if (ev == 4) { Alarm(dt); return; } var p0 = pts[cur]; line = $"Check point {cur + 1} of {pts.Count}"; sub = $"{p0.door.name}, {Dist(P.transform.position, p0.at):0} m"; if (OnFoot && Dist(P.transform.position, p0.at) < 2.4f) { Ask("<b>E</b>   Log in"); if (EDown) Log(p0); } Other(dt);
    }
    void Log(Point p) { p.done = true; Sfx.Play(Sfx.Chime, .5f, 2); BodyPose.On(P.body).Set(BodyPose.P.Give, .9f); Task(1, 16, 0, $"Check point {cur + 1}"); cur++; Aim(); }
    void Event()
    {
        float r = Random.value; evT = Random.Range(22f, 34f); if (r < .34f) { Vector3 pos; float yaw; if (!Npcs.HiddenAny(P.transform.position, 12, 45, out pos, out yaw)) { evT = 5; return; } var q = Somebody(out var kind, .35f); other = Bring(q, pos, yaw); ev = 1; t2 = 0; who = kind; Mark("who", "Somebody is standing there", pos, "?"); G.hud.Say(job.boss, "There is somebody at your block. Have a look."); } else if (r < .72f) { if (!Npcs.HiddenAny(P.transform.position, 14, 40, out var pos, out float yaw)) { evT = 5; return; } var q = Npcs.Roll(Random.value < .25f); q.look.shirt = Outfit.Hex("141416"); q.look.pants = Outfit.Hex("101014"); q.named = true; other = Bring(q, pos, yaw); ev = 3; chase = 34; caught = false; Npcs.Bark(other, Pick(THIEF)); other.mind.from = P.transform.position; other.mind.Set(global::Job.Flee); other.mind.span = 60; Mark("thief", "Thief", pos, "!"); G.hud.Say(job.boss, "Somebody is running from a broken door! Stop him!"); Sfx.Play(Sfx.Siren, .12f, 1.5f); } else { var l = JobDoors.Find(P.transform.position, 35, 130, 1, 1); if (l.Count == 0) { evT = 5; return; } ev = 4; alarm = l[0].pos; t2 = 0; Mark("alarm", "Alarm", alarm, "!", true); G.hud.Say(job.boss, BASE[2]); }
    }
    string who = "";
    void Other(float dt)
    {
        if (ev != 1) return; if (!other || other.Dead || other.mind == null) { ev = 0; Unmark("who"); return; } t2 += dt; if (other.mind.job == global::Job.Scene) { other.Halt(); if (Dist(other.transform.position, P.transform.position) < 9) other.Turn(P.transform.position, dt); } if (OnFoot && Dist(other.transform.position, P.transform.position) < 2.6f && !Choosing) { Ask("<b>E</b>   Speak to them"); if (EDown) Speak(); } if (t2 > 60) { Count(.4f, .6f); Over("who"); }
    }
    void Speak()
    {
        if (who == "friend" || who == "partner") { Say(other.who, Pick(FRIENDLINE)); G.health = Mathf.Min(100, G.health + 10); Task(1, 8, 0, "A visit"); Release(other.who, 6); Over("who"); return; } if (who == "ex") { Say(other.who, Pick(EXLINE)); Task(.8f, 8, 0, "A visit"); Over("who"); return; } bool drunk = Random.value < .4f; Npcs.Bark(other, drunk ? Pick(DRUNKMAN) : Pick(LOITER)); var o = other; Choose(drunk ? "They can hardly stand." : "They do not live here.", 16, ("Polite: \"I have to ask you to move on.\"", () => { Npcs.Bark(o, Pick(GOING)); Task(1, 14, 0, "Moved on"); Over("who"); }), ("Call them a cab", () => { Task(drunk ? 1 : .7f, 14, drunk ? 5 : 0, "Looked after"); Npcs.Like(o.who, 8); Over("who"); }), ("Shove them", () => { o.Knock(P.transform.forward * 2.5f, Vector3.zero); Count(.1f, 1); Bad("The cameras saw that"); job.m.warns++; Over("who"); }));
    }
    void Over(string mark) { Unmark(mark); if (other) { var p = other; Friends.Later(2.5f, () => { if (p) Send(p); }); } other = null; ev = 0; Aim(); }
    void Chase(float dt)
    {
        chase -= dt; if (!other || other.Dead) { ev = 0; Unmark("thief"); Aim(); return; } var m = Friends.markers.Find(x => x.id == "job.thief"); if (m != null) m.ped = other; line = caught ? "Hold him" : "Stop the thief"; sub = caught ? "The police are on their way." : $"{Dist(other.transform.position, P.transform.position):0} m. Run up and press E."; bar = caught ? 1 - t2 / 4 : chase / 34; barText = caught ? "police" : "gone"; if (caught) { t2 += dt; if (Dist(other.transform.position, P.transform.position) > 6) { caught = false; other.mind.from = P.transform.position; other.mind.Set(global::Job.Flee); other.mind.span = 40; } else if (t2 > 4) { Task(1, 55, 20, "Thief caught"); G.hud.Say(job.boss, "Good work. The police take it from here."); Over("thief"); } return; }
        if (other.mind != null && other.mind.job != global::Job.Flee && !other.Down) { other.mind.from = P.transform.position; other.mind.Set(global::Job.Flee); other.mind.span = 40; } if (OnFoot && Dist(other.transform.position, P.transform.position) < 2.2f) { Ask("<b>E</b>   Grab him"); if (EDown) Grab(); } if (chase <= 0 || Dist(other.transform.position, P.transform.position) > 140) { Task(.35f, 6, 0, "He got away"); Over("thief"); }
    }
    void Grab() { if (Random.value < .8f + Lvl * .03f) { caught = true; t2 = 0; Npcs.Bark(other, Pick(CAUGHT)); other.mind.Set(global::Job.Hands); BodyPose.On(P.body).Set(BodyPose.P.Give, 1.5f); Sfx.At(Sfx.Punch, other.transform.position, .4f, 1.2f, 15); } else { P.body.Hit(-P.transform.forward, .7f); other.mind.from = P.transform.position; JobUI.Pop("He slipped away", JobUI.RED); chase -= 3; } }
    void Alarm(float dt)
    {
        t2 += dt; float d = Dist(P.transform.position, alarm), lim = 26; line = "Alarm!"; sub = $"{d:0} m"; bar = 1 - t2 / (lim + 12); barText = "time"; if (d < 4 && OnFoot) { bool quick = t2 < lim; ev = 0; Unmark("alarm"); if (Random.value < .5f) { JobUI.Pop("Only a bird in the sensor", JobUI.GOLD); Task(quick ? 1 : .7f, 18, 0, "False alarm"); Aim(); } else { Choose("The door stands open a hand wide.", 16, ("Look inside, torch first", () => { bool safe = Random.value < .75f; if (safe) { JobUI.Pop("Empty. You lock it again", JobUI.GREEN); Task(1, 30, 0, "Secured a door"); } else { G.Hurt(8); G.hurtFlash = .4f; JobUI.Pop("Somebody ran you over and fled", JobUI.RED); Task(.75f, 26, 0, "Secured a door"); } Aim(); }), ("Lock it and report", () => { Task(.85f, 22, 0, "Reported"); Aim(); }), ("Walk on", () => { Count(.1f, 1); Bad("The door was open until morning"); Aim(); })); } return; } if (t2 > lim + 12) { ev = 0; Unmark("alarm"); Count(.2f, .8f); Bad("Too late at the alarm"); Aim(); }
    }
    public override IEnumerator Demo(bool well)
    {
        evT = 999; int n = well ? pts.Count : 2; for (int i = 0; i < n && Jobs.shift == this; i++) { Stand(pts[cur].at, pts[cur].door.yaw + 180); yield return Sec(.5f); Log(pts[cur]); } if (Jobs.shift != this) yield break; Vector3 pos; float yaw; if (Npcs.Beside(P.transform.position, 6, 12, out pos, out yaw, out _)) { var q = Npcs.Roll(false); q.named = true; other = Bring(q, pos, yaw); ev = 3; chase = well ? 30 : .4f; caught = false; other.mind.Set(global::Job.Scene); yield return Sec(.6f); if (well && other) { Stand(other.transform.position - other.transform.forward * 1.3f, other.transform.eulerAngles.y); for (int k = 0; k < 8 && !caught && ev == 3; k++) { Grab(); yield return null; if (other && !caught) Stand(other.transform.position - other.transform.forward * 1.3f, other.transform.eulerAngles.y); } for (float w = 0; w < 6 && ev == 3; w += Time.deltaTime) { if (other && Dist(other.transform.position, P.transform.position) > 4) Stand(other.transform.position + Vector3.right * 1.5f, 0); yield return null; } } else yield return Sec(1.2f); } ev = 4; alarm = P.transform.position; t2 = well ? 1 : 90; yield return Sec(.6f); PickChoice(well ? 1 : 2); yield return Sec(.5f); if (!well) Count(.1f, 3);
    }
}
