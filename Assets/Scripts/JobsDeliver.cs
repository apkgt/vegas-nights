using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Pizza: take the hot bags at the counter, bring each to its door before it is cold, do not shake them.
public class PizzaShift : DriveShift
{
    class Order { public JobDoor door; public Person who; public string kind; public Ped ped; public float heat = 1, mess, t; public int boxes = 1; public bool done; }
    static readonly string[] THANKS = { "Smells like heaven. Thank you!", "Still steaming. You are a hero.", "That was fast! Here, for you.", "Perfect. The kids are starving. All right, I am." };
    static readonly string[] LUKEWARM = { "Well, it is warm on one side.", "It took a while, huh?", "Okay. Thanks." };
    static readonly string[] COLD = { "This is cold. I could have frozen it myself.", "An hour for this?", "I am calling Mama Lava about you." };
    static readonly string[] MESS = { "Why is all the cheese in one corner?", "Did you play football with it?", "The box is upside down!" };
    static readonly string[] WRONG = { "I ordered it without olives. These are olives." };
    static readonly string[] BROKE = { "I, uh, forgot my wallet inside. And the key too." };
    static readonly string[] PARTY = { "Five pizzas! The party is saved!" };
    static readonly string[] EXLINE = { "You deliver pizza now. I knew it. Give it here." };
    static readonly string[] KNOWN = { "Hey! You brought it yourself? You are the best!" };
    static readonly string[] STARLINE = { "Nobody saw me eat this. Understood?" };
    static readonly string[] COOKS = { "Order up! Hot, hot, hot!", "Bag is on the counter. Run!", "Careful with the party one." };
    readonly List<Order> orders = new List<Order>(); int step, cur = -1, round; bool holding; Order inHand; protected override bool Busy => holding; Vector3 Counter => Place.Has("at pass") ? Place.P("at pass") : Place.board; List<Order> Open => orders.FindAll(o => !o.done);
    public override void Begin() { Vehicle(CarType.Sedan, new Color(.75f, .12f, .08f), "MAMA LAVA", new Color(1, .9f, .5f), (d, b) => { float y = b.max.y - .02f; d.Box("kit:PaintBlack", -.5f, .5f, y, y + .05f, -.35f, .15f); d.Box("kit:PaintRed", -.46f, .46f, y + .05f, y + .34f, -.2f, 0); d.Box("emit:warm", -.4f, .4f, y + .1f, y + .29f, -.206f, -.2f); d.Box("emit:warm", -.4f, .4f, y + .1f, y + .29f, 0, .006f); }); step = 0; round = 0; Unmark("car"); Mark("pass", "The counter", Counter, "P", true); }
    void Roll()
    {
        orders.Clear(); round++; int n = Mathf.Min(4, 2 + (Lvl + round) / 3); float far = 260 + Lvl * 60; foreach (var dr in JobDoors.Find(Place.pos, 90, far, n, 60)) { var q = Somebody(out var kind, .3f); if (kind == "" || kind == "rude" || kind == "birthday") { float r = Random.value; kind = r < .1f ? "wrong" : r < .18f ? "broke" : r < .3f ? "party" : kind == "birthday" ? "party" : ""; } orders.Add(new Order { door = dr, who = q, kind = kind, boxes = kind == "party" ? 5 : Random.Range(1, 3) }); }
    }
    public override void Tick(float dt)
    {
        if (!CarOk(dt)) return; bar = -1; barText = null; foreach (var o in orders) if (!o.done && step >= 1) { o.t += dt; o.heat = Mathf.Clamp01(1.08f - o.t / (130 + Dist(o.door.pos, Place.pos) * .12f)); }
        if (step == 0)
        {
            line = "Get the bags at the counter"; sub = "Mama Lava has them ready."; if (OnFoot && Dist(P.transform.position, Counter) < 1.9f) { Ask("<b>E</b>   Take the bags"); if (EDown) Take(); }
        }
        else if (step == 1)
        {
            line = "Put them into the car"; sub = $"{Open.Count} orders. Do not run with them."; Shake(dt); if (OnFoot && Dist(P.transform.position, van.transform.position) < 3.6f) { Ask("<b>E</b>   Put the bags in"); if (EDown) Load(); } else Mark("car", "Your car", van.transform.position, "C", true);
        }
        else Deliver(dt);
    }
    void Take() { Roll(); if (orders.Count == 0) { Bad("No orders right now"); left = 0; return; } step = 1; holding = true; JobHands.On(P.body).Set(JobHands.P.Low, JobProps.HotBag()); if (Place.mate) Npcs.Bark(Place.mate, Pick(COOKS)); Sfx.Play(Sfx.Click, .5f); Unmark("pass"); }
    void Load() { step = 2; holding = false; JobHands.Off(P.body); Sfx.At(Sfx.DoorOpen, van.transform.position, .8f, 1, 30); Sfx.At(Sfx.DoorClose, van.transform.position, .8f, 1, 30, .7f); Unmark("car"); cur = -1; Next(); for (int i = 0; i < orders.Count; i++) Mark("o" + i, $"{orders[i].who.name}, {orders[i].door.name}", orders[i].door.pos, (i + 1).ToString()); ride.Start(van); }
    void Next() { var l = Open; if (l.Count == 0) { cur = -1; return; } int best = -1; float bd = 1e9f; for (int i = 0; i < orders.Count; i++) if (!orders[i].done && Dist(orders[i].door.pos, P.transform.position) < bd) { bd = Dist(orders[i].door.pos, P.transform.position); best = i; } Aim(best); }
    void Aim(int i) { cur = i; if (i >= 0) Gps.Set(orders[i].door.pos); }
    void Shake(float dt) { if (P.Speed > 4.7f || P.IsDown) foreach (var o in orders) if (!o.done && (inHand == null || inHand == o)) o.mess = Mathf.Clamp01(o.mess + dt * .16f); }
    public override void Bumped(Car c, Collision k) { if (c != van || step < 2) return; float s = k.relativeVelocity.magnitude; if (s < 4) return; foreach (var o in orders) if (!o.done) o.mess = Mathf.Clamp01(o.mess + s * .018f); JobUI.Pop("The pizzas are flying through the car", JobUI.RED); }
    void Deliver(float dt)
    {
        if (cur < 0 || orders[cur].done) Next(); if (cur < 0) { Back(); return; } var o = orders[cur]; ride.Tick(dt); if (ride.comfort < 1) { float lost = 1 - ride.comfort; foreach (var x in orders) if (!x.done && x != inHand) x.mess = Mathf.Clamp01(x.mess + lost * .5f); ride.comfort = 1; }
        if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame && !Phone.IsOpen && !holding && Open.Count > 1) { int i = cur; do i = (i + 1) % orders.Count; while (orders[i].done); Aim(i); o = orders[cur]; } float d = Dist(P.transform.position, o.door.pos); line = $"{cur + 1}. {o.who.First}, {o.door.name}"; sub = ""; for (int i = 0; i < orders.Count; i++) if (!orders[i].done) sub += (sub == "" ? "" : "    ") + $"{i + 1}: {Mathf.RoundToInt(orders[i].heat * 100)}% hot{(orders[i].mess > .3f ? ", shaken" : "")}"; if (Open.Count > 1 && !holding) sub += "    N next"; bar = o.heat; barText = $"{d:0} m";
        // they come out and wait when you are close
        foreach (var x in orders) if (!x.done && !x.ped && Dist(P.transform.position, x.door.pos) < 85 && (Dist(P.transform.position, x.door.pos) > 30 || !G.NpcSees(x.door.pos))) x.ped = Bring(x.who, x.door.pos - x.door.nrm * .35f, x.door.yaw); foreach (var x in orders) if (x.ped && !x.done) { if (x.ped.Dead) { x.done = true; Count(.1f); Bad("Your customer is dead"); continue; } if (x.ped.mind != null && x.ped.mind.job == global::Job.Scene) { x.ped.Halt(); x.ped.Turn(P.transform.position, dt); } if (Dist(P.transform.position, x.door.pos) < 22 && x.t > 0 && Time.frameCount % 240 == 0) BodyPose.On(x.ped.body).Set(BodyPose.P.Wave, 2); }
        if (!holding) { if (OnFoot && d < 70 && Dist(P.transform.position, van.transform.position) < 3.4f) { Ask($"<b>E</b>   Take the bag for {o.who.First}"); if (EDown) Pickup(o); } return; }
        Shake(dt); JobUI.Tag(o.door.pos + Vector3.up * 2.2f, o.who.First, JobUI.GOLD); if (OnFoot && d < 2.4f && o.ped) { Ask("<b>E</b>   Hand it over"); if (EDown) Give(o); } else if (OnFoot && d < 2.4f) sub = "They are coming.";
    }
    void Pickup(Order o) { holding = true; inHand = o; JobHands.On(P.body).Set(JobHands.P.Low, JobProps.HotBag()); Sfx.At(Sfx.DoorOpen, van.transform.position, .8f, 1, 30); Sfx.At(Sfx.DoorClose, van.transform.position, .8f, 1, 30, .7f); }
    void Give(Order o)
    {
        holding = false; inHand = null; o.done = true; JobHands.Off(P.body); Unmark("o" + orders.IndexOf(o)); BodyPose.On(P.body).Set(BodyPose.P.Give, 1.1f); if (o.ped) BodyPose.On(o.ped.body).Set(BodyPose.P.Give, 1.2f); float q = Mathf.Clamp01(o.heat * .75f + .3f - o.mess * .55f); int pay = 16 + o.boxes * 5 + Mathf.RoundToInt(Dist(o.door.pos, Place.pos) * .03f); int tip = Tip(q, o.kind == "party" ? 48 : o.kind == "celebrity" ? 110 : o.kind == "ex" ? 4 : 24); string s = o.mess > .5f ? Pick(MESS) : q > .7f ? Pick(THANKS) : q > .4f ? Pick(LUKEWARM) : Pick(COLD);
        if (o.kind == "ex") s = Pick(EXLINE); else if (o.kind == "friend" || o.kind == "partner") s = Pick(KNOWN); else if (o.kind == "party" && q > .5f) s = Pick(PARTY); else if (o.kind == "celebrity" && q > .5f) s = Pick(STARLINE);
        if (o.kind == "wrong") { Say(o.who, Pick(WRONG)); var oo = o; Choose("\"I ordered it without olives.\"", 14, ("Say sorry, half price", () => { Task(q * .9f, pay / 2, 0, "Pizza"); Say(oo.who, "That is decent of you."); Go(oo); }), ("\"The slip says olives.\"", () => { bool right = Random.value < .5f; Task(right ? q : .25f, pay, 0, "Pizza"); Say(oo.who, right ? "Oh. It does. My bad." : "I am calling your boss."); Go(oo); }), ("Pick them off right there", () => { Task(.8f, pay, 6, "Pizza, hand-picked"); Say(oo.who, "That is strange, but thank you."); Go(oo); })); return; }
        if (o.kind == "broke") { Say(o.who, Pick(BROKE)); var oo = o; Choose("They cannot pay.", 14, ("Let them have it, pay it yourself ($15)", () => { if (G.money >= 15) G.money -= 15; Task(1, pay, 0, "Pizza, a good deed"); Say(oo.who, "You are an angel. I will not forget this."); Npcs.Like(oo.who, 12); Npcs.Know(oo.who); Go(oo); }), ("Take it back", () => { Task(.6f, 4, 0, "Pizza, returned"); Say(oo.who, "That is cold. Like the pizza."); Go(oo); }), ("Let them leave the phone as deposit", () => { Task(.75f, pay, 0, "Pizza"); Say(oo.who, "Fine, fine, I found the money."); Go(oo); })); return; }
        Say(o.who, s); Release(o.who, q > .6f ? 4 : -1); Task(q, pay, tip, $"Pizza for {o.who.First}"); Go(o);
    }
    void Go(Order o) { if (o.ped) { var p = o.ped; Friends.Later(4, () => { if (p) Send(p); }); } if (Open.Count == 0) step = 2; }
    void Back() { line = "Back to Mama Lava"; sub = left > 50 ? "The next round is waiting." : "Last round done."; if (left < 35) { left = 0; return; } Mark("pass", "The counter", Counter, "P", true); if (Dist(P.transform.position, Counter) < 24 || OnFoot && Dist(P.transform.position, Place.pos) < 16) step = 0; }
    public override IEnumerator Demo(bool well)
    {
        Stand(Counter, 0); yield return Sec(.5f); Take(); yield return Sec(.6f); if (orders.Count == 0) yield break; Stand(van.transform.position + van.transform.right * 2.2f, 0); yield return Sec(.6f); Load(); yield return Sec(.3f); int guard = 0;
        while (Open.Count > 0 && guard++ < 5 && Jobs.shift == this) { if (cur < 0 || orders[cur].done) Next(); if (cur < 0) break; var o = orders[cur]; JobDoors.Kerb(o.door.pos, out var k, out float y); yield return DriveTo(k, y, !well && guard == 1); if (!well) { o.heat = .1f; o.t = 400; o.mess = .9f; } P.ExitCar(true); yield return Sec(.3f); Pickup(o); Stand(o.door.pos + o.door.nrm * 1.2f, o.door.yaw + 180); yield return Wait(() => o.ped, 2); if (!o.ped) o.ped = Bring(o.who, o.door.pos, o.door.yaw); yield return Sec(.7f); Give(o); yield return Sec(.4f); PickChoice(well ? 0 : 1); yield return Sec(.5f); }
    }
}

// Parcels: eight doors. At the van you pick the parcel with the right label, carry it over (gently, if it is fragile), ring, get a signature.
public class ParcelShift : DriveShift
{
    class Drop { public JobDoor door; public Person who; public string last; public int kind, num; public bool fragile, sign, home = true, done; public Ped ped; public float care = 1; public string odd = ""; }
    static readonly string[] RECEIVE = { "Oh, finally! Thank you.", "Is it big? It is big. Wonderful.", "I have waited all week for this.", "Where do I sign? There? Done.", "You people are faster than the mail." };
    static readonly string[] WRONGONE = { "That is not my name on it.", "This is for somebody called something else.", "I did not order a lamp for goats." };
    static readonly string[] BROKENONE = { "It rattles. It did not rattle before, I suppose.", "I hear glass. A lot of it." };
    static readonly string[] EXGET = { "You again. Put it down and go." };
    static readonly string[] KNOWNGET = { "No way, you? Nice uniform!" };
    static readonly string[] NEIGHBOUR = { "For next door? Sure, give it to me.", "They are never home. I will take it." };
    readonly List<Drop> drops = new List<Drop>(); int cur; bool picking, carrying; Drop inHand; readonly List<Drop> cards = new List<Drop>(); float ringT = -1; GameObject box; JobDoor? next; protected override bool Busy => carrying; int wrong;
    Vector3 Rear => van.transform.position - van.transform.forward * (van.halfLength + .75f);
    public override void Begin()
    {
        Vehicle(CarType.Suv, new Color(.28f, .2f, .13f), null, Color.white, (d, b) => JobCar.Box(d, b, "paint:5a4230", "kit:PaintYellow", b.max.y + .42f, b.center.z + .25f)); var bb = JobCar.Size(van); foreach (int s in new[] { -1, 1 }) JobCar.Sign(van, new Vector3(s * (bb.extents.x + .07f), bb.max.y + .02f, bb.center.z - .85f), 1.9f, .26f, "TUMBLEWEED", new Color(1, .84f, .35f), s < 0 ? 90 : -90); JobCar.Sign(van, new Vector3(0, bb.max.y - .05f, bb.min.z - .09f), 1.2f, .2f, "PARCEL", new Color(1, .84f, .35f), 0);
        var at = Place.pos; var used = new HashSet<string>(); for (int i = 0; i < 8; i++) { var l = JobDoors.Find(at, i == 0 ? 60 : 24, i == 0 ? 220 : 120 + Lvl * 15, 1, 5); if (l.Count == 0) l = JobDoors.Find(at, 15, 320, 1, 5); if (l.Count == 0) break; var dr = l[0]; bool dup = false; foreach (var x in drops) if (Dist(x.door.pos, dr.pos) < 14) dup = true; if (dup && i > 0) { at = dr.pos + dr.nrm * 30; i--; if (used.Count > 40) break; used.Add("x" + used.Count); continue; } var q = Somebody(out var kind, .18f); drops.Add(new Drop { door = dr, who = q, last = q.name.Substring(q.name.IndexOf(' ') + 1), num = Num(dr.name), kind = Random.Range(0, 6), fragile = Random.value < .3f, sign = Random.value < .25f + Lvl * .08f, home = Random.value > .22f, odd = kind }); at = dr.pos; }
        planned = drops.Count; if (planned == 0) { left = 0; return; } Aim();
    }
    static int Num(string s) { int i = s.IndexOf(' '); return i > 0 && int.TryParse(s.Substring(0, i), out int n) ? n : 100; }
    void Aim() { while (cur < drops.Count && drops[cur].done) cur++; if (cur < drops.Count) Mark("door", $"{drops[cur].last}, {drops[cur].door.name}", drops[cur].door.pos, (cur + 1).ToString(), true); else Unmark("door"); }
    public override void Tick(float dt)
    {
        if (picking) { Picker(dt); return; } if (!CarOk(dt)) return; if (cur >= drops.Count) return; var d = drops[cur]; float far = Dist(P.transform.position, d.door.pos); line = $"{d.last}, {d.door.name}"; sub = (d.sign ? "Signature needed. " : "") + $"{far:0} m"; bar = left / span; barText = "time";
        if (!d.ped && d.home && far < 80 && (far > 26 || !G.NpcSees(d.door.pos)) && (d.sign || d.odd != "")) { d.ped = Bring(d.who, d.door.pos - d.door.nrm * .4f, d.door.yaw); } if (d.ped && d.ped.mind != null && d.ped.mind.job == global::Job.Scene && !d.ped.Dead) { d.ped.Halt(); if (far < 14) d.ped.Turn(P.transform.position, dt); }
        if (!carrying) { if (OnFoot && van && Dist(P.transform.position, Rear) < 1.9f) { Ask("<b>E</b>   Open the back"); if (EDown) OpenBack(); } else if (OnFoot && far < 60) sub += "   The parcels are in the back of the van."; return; }
        Carry(dt); JobUI.Tag(d.door.pos + Vector3.up * 2.25f, d.door.name, JobUI.GOLD); if (next.HasValue) { Neighbour(); return; } if (!OnFoot || far > 2.2f) { if (OnFoot && Dist(P.transform.position, Rear) < 1.7f) { Ask("<b>E</b>   Put it back"); if (EDown) { carrying = false; inHand = null; JobHands.Off(P.body); } } ringT = -1; return; }
        if (ringT < 0) { Ask(d.sign || d.ped ? "<b>E</b>   Ring" : "<b>E</b>   Put it at the door"); if (EDown) Ring(d); } else { ringT += dt; sub = "Waiting at the door ..."; if (ringT > 2.4f && d.ped == null) Nobody(d); else if (d.ped && ringT > .8f) HandOver(d); }
    }
    void Carry(float dt) { var d = inHand; if (d == null) return; if (d.fragile && P.Speed > 4.6f) { d.care = Mathf.Clamp01(d.care - dt * .35f); if (d.care < .99f && Time.frameCount % 50 == 0) JobUI.Pop("Fragile! Do not run", JobUI.RED); } if (P.IsDown) { d.care = d.fragile ? 0 : d.care - .4f; carrying = false; } if (d.fragile) sub += "   FRAGILE"; }
    void OpenBack()
    {
        picking = true; station = this; cards.Clear(); var d = drops[cur]; cards.Add(d); var rest = drops.FindAll(x => !x.done && x != d); while (cards.Count < 3 && rest.Count > 0) { var x = Pick(rest); rest.Remove(x); cards.Add(x); } cards.Add(new Drop { last = Like(d.last), num = d.num + (Random.value < .5f ? 9 : -9), kind = d.kind, door = d.door, who = d.who }); for (int i = cards.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); var x = cards[i]; cards[i] = cards[k]; cards[k] = x; } G.SetMenu(true); JobUI.Swallow(); Sfx.At(Sfx.DoorOpen, van.transform.position, .9f, .8f, 30);
    }
    static string Like(string s) { if (s.Length < 4) return s + "o"; int i = Random.Range(1, s.Length - 2); return s.Substring(0, i) + s[i + 1] + s[i] + s.Substring(i + 2); }
    void Picker(float dt)
    {
        if (G.busy || P.IsDown) { ClosePick(); return; } var d = drops[cur]; float w = 1000, x = (JobUI.W - w) / 2, y = JobUI.H / 2 - 190; JobUI.Panel(x, y, w, 380, "IN THE BACK", job.color); JobUI.Text(x + 30, y + 66, w - 60, 34, $"Next on the list:   <b>{d.last.ToUpper()}, {d.door.name}</b>", 26, Color.white); JobUI.Text(x + 30, y + 22, w - 60, 30, "Which one is it?", 22, JobUI.SOFT, TextAnchor.UpperRight);
        for (int i = 0; i < cards.Count; i++) { var c = cards[i]; float bx = x + 30 + i * 238; JobUI.Box(bx, y + 120, 222, 160, new Color(.72f, .55f, .36f, 1)); JobUI.Box(bx + 96, y + 120, 30, 160, new Color(.82f, .72f, .5f, 1), false); JobUI.Box(bx + 22, y + 150, 178, 92, new Color(.95f, .94f, .9f, 1), false); JobUI.Text(bx + 30, y + 156, 170, 30, c.last.ToUpper(), 22, new Color(.1f, .1f, .12f), TextAnchor.UpperLeft, false, true, false); JobUI.Text(bx + 30, y + 186, 170, 30, Street(c), 18, new Color(.1f, .1f, .12f), TextAnchor.UpperLeft, false, false, false); for (int b = 0; b < 22; b++) JobUI.Box(bx + 30 + b * 7, y + 216, b % 3 == 0 ? 5 : 2, 20, new Color(.1f, .1f, .12f), false); if (c.fragile) JobUI.Text(bx + 22, y + 246, 178, 26, "FRAGILE", 20, new Color(.8f, .1f, .08f), TextAnchor.MiddleCenter, true); if (JobUI.Button(bx, y + 296, 222, 46, "Take it", Key.Digit1 + i, JobUI.LIGHT)) { Grab(c); return; } }
        if (JobUI.Button(x + w - 170, y + 338, 150, 34, "Close", Key.Backspace, new Color(1, 1, 1, .05f), true, 18)) ClosePick();
    }
    static string Street(Drop c) { string s = c.door.name; int i = s.IndexOf(' '); return c.num + (i > 0 ? s.Substring(i) : ""); }
    void ClosePick() { picking = false; station = null; G.SetMenu(false); if (van) Sfx.At(Sfx.DoorClose, van.transform.position, .9f, .85f, 30); }
    void Grab(Drop c) { ClosePick(); inHand = c; carrying = true; ringT = -1; JobHands.On(P.body).Set(JobHands.P.Box, JobProps.Parcel(c.kind)); if (c.fragile) JobUI.Pop("Fragile: walk, do not run", JobUI.GOLD); }
    void Ring(Drop d) { Sfx.Play(Sfx.Chime, .6f, 1.35f); if (inHand != d) { WrongParcel(d); return; } if (!d.sign && d.ped == null) { PutDown(d); return; } ringT = 0; }
    void WrongParcel(Drop d) { wrong++; Count(.15f); Bad("That is the wrong parcel"); if (d.ped) Say(d.who, Pick(WRONGONE)); ringT = -1; }
    void PutDown(Drop d) { var o = JobHands.On(P.body).Let(); if (o) { Thing(o); o.transform.SetPositionAndRotation(d.door.pos - d.door.nrm * .55f, Quaternion.LookRotation(d.door.nrm)); } Finish(d, 1, 0); }
    void HandOver(Drop d) { JobHands.Off(P.body); BodyPose.On(P.body).Set(BodyPose.P.Give, 1.2f); if (d.ped) { BodyPose.On(d.ped.body).Set(BodyPose.P.Give, 1.3f); Say(d.who, d.care < .6f ? Pick(BROKENONE) : d.odd == "ex" ? Pick(EXGET) : d.odd == "friend" || d.odd == "partner" ? Pick(KNOWNGET) : Pick(RECEIVE)); var p = d.ped; Friends.Later(4, () => { if (p) Send(p); }); Release(d.who, 3); } Finish(d, 1, Tip(d.care, d.odd == "celebrity" ? 60 : 10)); }
    void Nobody(Drop d) { ringT = -1; var dd = d; Choose("Nobody opens.", 20, ("Leave it at the door", () => { PutDown2(dd); }), ("Try next door", () => { var l = JobDoors.Find(dd.door.pos, 9, 40, 1, 8); if (l.Count == 0) { PutDown2(dd); return; } next = l[0]; Mark("door", "Next door", l[0].pos, "N", true); }), ("Take it back to the depot", () => { JobHands.Off(P.body); Finish(dd, .7f, 0); })); }
    void PutDown2(Drop d) { var o = JobHands.On(P.body).Let(); if (o) { Thing(o); o.transform.SetPositionAndRotation(d.door.pos - d.door.nrm * .55f, Quaternion.LookRotation(d.door.nrm)); } if (d.sign) Bad("It needed a signature"); Finish(d, d.sign ? .35f : .8f, 0); }
    void Neighbour() { var n = next.Value; line = "Next door"; sub = $"{n.name}, {Dist(P.transform.position, n.pos):0} m"; JobUI.Tag(n.pos + Vector3.up * 2.2f, "Next door", JobUI.GOLD); if (OnFoot && Dist(P.transform.position, n.pos) < 2.2f) { Ask("<b>E</b>   Ring"); if (EDown) { Sfx.Play(Sfx.Chime, .6f, 1.35f); next = null; JobHands.Off(P.body); G.hud.Say("Neighbour", Pick(NEIGHBOUR)); BodyPose.On(P.body).Set(BodyPose.P.Give, 1.2f); Finish(drops[cur], .95f, 0); } } }
    void Finish(Drop d, float q, int tip) { if (d.done) return; d.done = true; carrying = false; inHand = null; ringT = -1; next = null; if (d.fragile && d.care < .6f) { fines += 25; Bad("Broken: $25"); } float quick = Mathf.Clamp01(left / Mathf.Max(1, span) + .55f); Task(q * Mathf.Lerp(.35f, 1, d.care) * Mathf.Lerp(.8f, 1, quick), 24 + (d.sign ? 6 : 0) + (d.fragile ? 5 : 0), tip, d.last); cur++; Aim(); if (cur >= drops.Count && wrong == 0 && left > 0) { tips += 20; Good("All parcels out, no mistake: +$20"); } }
    public override void End() { if (picking) ClosePick(); int open = drops.FindAll(x => !x.done).Count; if (open > 0 && drops.Count > 0) for (int i = 0; i < open; i++) Count(.1f, .6f); base.End(); }
    public override float Quality => drops.Count == 0 ? .6f : weight > 0 ? good / Mathf.Max(weight, drops.Count * .75f) : 0;
    public override IEnumerator Demo(bool well)
    {
        yield return DriveTo(Place.car, Place.carYaw, false); int guard = 0; while (cur < drops.Count && guard++ < (well ? 8 : 4) && Jobs.shift == this) { var d = drops[cur]; JobDoors.Kerb(d.door.pos, out var k, out float y); yield return DriveTo(k, y, !well && guard == 1); P.ExitCar(true); yield return Sec(.25f); Stand(Rear, van.transform.eulerAngles.y); yield return Sec(.25f); OpenBack(); yield return Sec(.5f); Grab(well ? d : cards.Find(c => c != d) ?? d); yield return Sec(.3f); Stand(d.door.pos + d.door.nrm * .8f, d.door.yaw + 180); yield return Sec(.3f); if (!well) { Ring(d); yield return Sec(.3f); inHand = d; d.care = .2f; } Ring(d); yield return Wait(() => d.done || Choosing, 5); PickChoice(0); yield return Wait(() => d.done, 2); }
    }
}
