using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// People who come to a counter: in at the door, to their place, and out again.
public class JobGuest
{
    public Person who; public string kind = ""; public Ped ped; public int step, seat; public float t, patience = 1, total, mood = 1; public Vector3 at; public float yaw, sitH = -1; public bool leaving; Action there; float way; static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public bool There => step >= 2; public bool Gone => leaving && (!ped || way > 3 && Flat(ped.transform.position - at).magnitude > 6.5f);
    public static JobGuest Come(JobPlace p, Person q, string kind, Vector3 at, float yaw, float sit, Action then, float side = 0)
    {
        var g = new JobGuest { who = q, kind = kind, at = at, yaw = yaw, sitH = sit, there = then }; var r = p.body.t.right; r.y = 0; r.Normalize(); if (side == 0) side = Random.value < .5f ? -1 : 1; var from = p.Out; foreach (float d in new[] { 11f, 8f, 5f, -11f, -8f, 3f }) { var c = p.Out + r * (d * side); if (World.Built(c) || World.Lake(c) || World.OnRoad(c.x, c.z)) continue; from = c; if (!Game.I.NpcSees(c)) break; } from.y = World.CURB; g.ped = Ped.SpawnPerson(q, from, Mathf.Atan2(p.Out.x - from.x, p.Out.z - from.z) * Mathf.Rad2Deg); g.Go(p.Out, () => g.Go(p.In, () => g.Go(at, g.Arrive, sit > 0 ? .85f : .4f), .5f), .7f); return g;
    }
    void Go(Vector3 to, Action then, float near) { if (ped && !ped.Dead && ped.mind != null) ped.mind.GoTo(to, 1.45f, then, near); }
    void Arrive() { if (!ped || ped.mind == null) return; ped.mind.Set(global::Job.Scene); step = 1; t = 0; }
    public void Tick(float dt, JobPlace p)
    {
        if (!ped || ped.Dead) return; way += dt; if (leaving) return; if (step == 0) { if (way > 20) { ped.mind.Set(global::Job.Scene); ped.mind.Place(at, yaw); step = 1; t = 0; } return; } t += dt; ped.Halt();
        if (step == 1) { var to = at - ped.transform.position; to.y = 0; ped.transform.position += Vector3.ClampMagnitude(to, dt * 1.1f); ped.transform.rotation = Quaternion.RotateTowards(ped.transform.rotation, Quaternion.Euler(0, yaw, 0), 260 * dt); if (to.magnitude < .04f && Quaternion.Angle(ped.transform.rotation, Quaternion.Euler(0, yaw, 0)) < 4 || t > 2.5f) { ped.transform.SetPositionAndRotation(new Vector3(at.x, ped.transform.position.y, at.z), Quaternion.Euler(0, yaw, 0)); if (sitH > 0) { var bp = BodyPose.On(ped.body); bp.seat = sitH; bp.Set(BodyPose.P.Sit, 0, null, 1); } step = 2; t = 0; there?.Invoke(); } return; }
        ped.transform.rotation = Quaternion.Euler(0, yaw, 0); ped.mind.gaze = Game.I.PlayerPos + Vector3.up * 1.5f;
    }
    public void Leave(JobPlace p) { if (leaving) return; leaving = true; way = 0; if (!ped || ped.Dead || ped.mind == null) return; BodyPose.On(ped.body).Set(BodyPose.P.None); ped.mind.gaze = null; Go(p.In, () => Go(p.Out, () => { if (ped) ped.Resume(); }, .6f), .6f); }
    public void Say(string s) { if (ped) Npcs.Bark(ped, s); }
}

// The bar: read the card, right glass, ice, pour each bottle to the mark, shake or not, garnish, serve.
public class BarShift : CounterShift
{
    public class Drink { public string name, garnish; public bool ice, shake; public (int b, float cl)[] mix; public float All { get { float s = 0; foreach (var m in mix) s += m.cl; return s; } } }
    static readonly string[] BOTTLES = { "Gin", "Rum", "Agave", "Bitter", "Lime", "Syrup", "Cream", "Soda" }; static readonly Color[] TINT = { new Color(.75f, .9f, .95f), new Color(.75f, .42f, .16f), new Color(.95f, .82f, .4f), new Color(.75f, .12f, .16f), new Color(.65f, .9f, .3f), new Color(.95f, .6f, .75f), new Color(.95f, .92f, .84f), new Color(.6f, .78f, .95f) };
    static Drink D(string n, bool ice, bool shake, string g, params (int, float)[] m) => new Drink { name = n, ice = ice, shake = shake, garnish = g, mix = m };
    static readonly Drink[] CARD = { D("Dust Devil", true, false, "mint", (1, 4), (4, 2), (7, 8)), D("Last Dollar", true, false, "", (1, 5), (3, 2)), D("Desert Rain", true, false, "lemon", (0, 4), (4, 2), (7, 8)), D("Neon Sunset", false, true, "lemon", (2, 4), (4, 2), (5, 2)), D("Velvet Jackpot", false, true, "", (1, 4), (6, 4), (5, 2)), D("Cactus Kiss", true, true, "mint", (0, 4), (3, 2), (5, 1), (7, 6)), D("Broken Bank", false, true, "lemon", (2, 5), (4, 3), (5, 1)), D("High Noon", true, false, "lemon", (2, 4), (3, 2), (4, 1), (7, 6)), D("Pink Saguaro", true, true, "mint", (0, 3), (5, 3), (6, 2), (4, 1)) };
    static readonly string[] CHEERS = { "That is exactly right. Cheers!", "Oh, that is good.", "You have done this before.", "Mm. One more of those later." };
    static readonly string[] MEHLINE = { "It is wet, I will give it that.", "Not what I had last time.", "Hm. Okay." };
    static readonly string[] YUCK = { "What is this? Dishwater?", "I think you forgot the drink in my drink.", "I am not paying for that." };
    static readonly string[] WAITED = { "Forget it. I am dying of thirst here.", "I have waited long enough. Bye." };
    static readonly string[] EXBAR = { "Pour. Do not talk.", "You look good behind a bar. Far away, I mean." };
    static readonly string[] FRIENDBAR = { "Surprise! I had to see this.", "Make it a good one. I am telling everybody." };
    static readonly string[] BIRTHDAYBAR = { "It is my birthday and nobody came. Make it strong." };
    static readonly string[] STARBAR = { "Something in the corner, quietly. And no selfies." };
    static readonly string[] RUDEBAR = { "Hey! You! Faster!", "Is the owner here? No? Pity." };
    readonly List<JobGuest> guests = new List<JobGuest>(); readonly Dictionary<JobGuest, Drink> order = new Dictionary<JobGuest, Drink>(); JobGuest cur; readonly float[] cl = new float[8]; bool ice; float shake; string garnish = ""; float nextT = 1.5f, pourT; int served, pouring = -1, rounds; AudioSource pourSnd; GameObject glass; readonly Dictionary<JobGuest, int> had = new Dictionary<JobGuest, int>(); public int ctlPour = -1;
    int Most => Lvl >= 4 ? 3 : 2; public override bool CanEnd => cur == null || !On;
    public override void Begin() { Set(Place.P("post"), Place.Yaw("post"), new Vector3(.36f, 2.18f, -.42f), new Vector3(.02f, .88f, 1.5f)); fov = 57; enter = "Go behind the bar"; }
    public override void End() { if (glass) Object.Destroy(glass); foreach (var g in guests) { if (g.ped && !g.leaving) g.Leave(Place); } guests.Clear(); base.End(); }
    protected override void Away(float dt) { People(dt); foreach (var g in guests) if (g.There && !g.leaving) g.patience -= dt * .02f; }
    public override bool Own(Ped p) { foreach (var g in guests) if (g.ped == p) return true; return false; }
    void People(float dt)
    {
        nextT -= dt; int n = 0; foreach (var g in guests) if (!g.leaving) n++; if (nextT <= 0 && n < Most && left > 25) { nextT = Random.Range(5f, 11f) - Lvl * .6f; int seat = -1; for (int i = 0; i < 12 && seat < 0; i++) { int s = Random.Range(0, 4); if (!guests.Exists(x => x.seat == s && !x.Gone)) seat = s; } if (seat >= 0) { var q = Somebody(out var kind, .3f); int ss = seat; JobGuest g = null; g = JobGuest.Come(Place, q, kind, Place.P("stool", ss), Place.Yaw("stool", ss), .70f, () => Order(g)); g.seat = ss; guests.Add(g); } }
        foreach (var g in guests) g.Tick(dt, Place); for (int i = guests.Count - 1; i >= 0; i--) { var g = guests[i]; if (g.Gone || !g.ped || g.ped.Dead) { if (g.ped && !g.ped.Dead) g.ped.Resume(); if (cur == g) cur = null; order.Remove(g); guests.RemoveAt(i); } }
    }
    void Order(JobGuest g)
    {
        var d = CARD[Random.Range(0, Mathf.Min(CARD.Length, 3 + Lvl * 2))]; order[g] = d; g.patience = 1; string s = g.kind == "ex" ? Pick(EXBAR) : g.kind == "friend" || g.kind == "partner" ? Pick(FRIENDBAR) : g.kind == "birthday" ? Pick(BIRTHDAYBAR) : g.kind == "celebrity" ? Pick(STARBAR) : g.kind == "rude" ? Pick(RUDEBAR) : $"One {d.name}, please."; g.Say(s); if (cur == null) cur = g; had.TryGetValue(g, out int h); had[g] = h + 1;
    }
    protected override void Work(float dt)
    {
        People(dt); foreach (var g in guests) if (order.ContainsKey(g) && !g.leaving) { g.patience -= dt / (g.kind == "rude" ? 34 : 52 - Lvl * 2); if (g.patience <= 0) { g.Say(Pick(WAITED)); Count(.1f); Bad($"{g.who.First} left thirsty"); order.Remove(g); g.Leave(Place); if (cur == g) { cur = null; Empty(); } } } if (cur == null || !order.ContainsKey(cur)) { cur = null; foreach (var g in guests) if (order.ContainsKey(g)) { cur = g; break; } }
        line = cur != null ? $"{cur.who.First}: {order[cur].name}" : guests.Count > 0 ? "Somebody is coming" : "Quiet for a moment"; sub = $"{served} served"; bar = cur != null ? cur.patience : -1; barText = "patience"; Draw(dt);
    }
    void Draw(float dt)
    {
        // the orders
        float cx = 520; foreach (var g in guests) { if (!order.TryGetValue(g, out var d)) continue; bool on = g == cur; float x = cx, y = 60, w = 330; JobUI.Box(x, y, w, 232, on ? new Color(.95f, .92f, .84f, .97f) : new Color(.8f, .78f, .72f, .8f)); var ink = new Color(.13f, .1f, .09f); JobUI.Text(x + 18, y + 12, w - 36, 34, d.name, 30, ink, TextAnchor.UpperLeft, true, false, false); JobUI.Text(x + 18, y + 14, w - 36, 28, g.who.First, 19, new Color(.4f, .3f, .25f), TextAnchor.UpperRight); for (int i = 0; i < d.mix.Length; i++) JobUI.Text(x + 18, y + 52 + i * 27, w - 36, 26, $"{BOTTLES[d.mix[i].b]}   <b>{d.mix[i].cl:0} cl</b>", 21, ink); JobUI.Text(x + 18, y + 164, w - 36, 26, (d.ice ? "ice" : "no ice") + (d.shake ? ", shaken" : ", not shaken") + (d.garnish != "" ? ", " + d.garnish : ""), 20, new Color(.5f, .1f, .12f), TextAnchor.UpperLeft, false, true); JobUI.Bar(x + 18, y + 204, w - 36, 12, g.patience, g.patience > .5f ? new Color(.2f, .6f, .25f) : new Color(.85f, .4f, .1f)); if (!on && JobUI.Over(x, y, w, 232) && JobUI.Click) { cur = g; Empty(); } cx += w + 18; }
        if (cur == null) { if (glass) { Object.Destroy(glass); glass = null; } Pour(-1, dt); return; } var dr = order[cur]; if (!glass) { glass = JobProps.Glass("kit:GlassFrost"); glass.transform.position = L(.1f, 1.11f, .62f); Sfx.Play(Sfx.Click, .4f, 1.6f); }
        // the glass with the marks
        float gx = JobUI.W / 2 + 330, gy = JobUI.H - 360, gw = 130, gh = 250; JobUI.Box(gx - 14, gy - 14, gw + 28, gh + 28, new Color(0, 0, 0, .55f)); JobUI.Box(gx, gy, gw, gh, new Color(1, 1, 1, .12f), false); float tot = 0; foreach (float c in cl) tot += c; float per = gh / 18f, yy = gy + gh; for (int i = 0; i < 8; i++) if (cl[i] > .02f) { float hh = cl[i] * per; yy -= hh; JobUI.Box(gx + 2, yy, gw - 4, hh, TINT[i], false); if (cl[i] > .9f) JobUI.Text(gx, yy, gw, hh, BOTTLES[i], 15, new Color(.1f, .1f, .1f, .8f), TextAnchor.MiddleCenter, false, false, false); } if (ice) for (int i = 0; i < 3; i++) JobUI.Box(gx + 14 + i * 36, gy + gh - 46 - i % 2 * 22, 30, 30, new Color(.9f, .97f, 1, .6f)); if (garnish != "") JobUI.Disc(gx + gw - 10, gy + 6, 16, garnish == "mint" ? new Color(.3f, .7f, .3f) : new Color(.98f, .9f, .3f)); JobUI.Text(gx - 20, gy + gh + 18, gw + 40, 26, $"{tot:0.0} cl", 20, Color.white, TextAnchor.UpperCenter);
        // bottles
        float bx = JobUI.W / 2 - 560, by = JobUI.H - 360; int want = ctlPour; JobUI.Box(bx - 20, by - 20, 850, 290, new Color(0, 0, 0, .55f)); for (int i = 0; i < 8; i++) { float x = bx + i % 4 * 205, y = by + i / 4 * 92; bool over = JobUI.Over(x, y, 195, 80); JobUI.Box(x, y, 195, 80, pouring == i ? new Color(1, 1, 1, .3f) : over ? new Color(1, 1, 1, .2f) : JobUI.LIGHT); JobUI.Box(x + 12, y + 12, 22, 56, TINT[i]); JobUI.Text(x + 46, y + 10, 140, 30, $"<b>{i + 1}</b>  {BOTTLES[i]}", 23, Color.white); JobUI.Text(x + 46, y + 42, 140, 26, cl[i] > .02f ? $"{cl[i]:0.0} cl" : "hold", 18, cl[i] > .02f ? JobUI.GOLD : JobUI.SOFT); if (over && JobUI.Held) want = i; var kb = Keyboard.current; if (kb != null && kb[Key.Digit1 + i].isPressed) want = i; } Pour(want, dt);
        float ay = by + 196; if (JobUI.Button(bx, ay, 120, 46, ice ? "Ice: yes" : "Ice", Key.I, ice ? new Color(.5f, .8f, 1, .5f) : JobUI.LIGHT)) { ice = !ice; Sfx.Play(Sfx.Click, .6f, 1.9f); } if (JobUI.Button(bx + 130, ay, 130, 46, "Lemon", Key.L, garnish == "lemon" ? new Color(.98f, .9f, .3f, .5f) : JobUI.LIGHT)) garnish = garnish == "lemon" ? "" : "lemon"; if (JobUI.Button(bx + 270, ay, 120, 46, "Mint", Key.M, garnish == "mint" ? new Color(.3f, .7f, .3f, .6f) : JobUI.LIGHT)) garnish = garnish == "mint" ? "" : "mint";
        float sx = bx + 400; bool so = JobUI.Over(sx, ay, 150, 46), sk = Keyboard.current != null && Keyboard.current.sKey.isPressed; JobUI.Box(sx, ay, 150, 46, shake >= 1 ? new Color(.45f, 1, .6f, .4f) : JobUI.LIGHT); JobUI.Bar(sx + 8, ay + 38, 134, 4, shake, JobUI.GOLD); JobUI.Text(sx, ay, 150, 42, shake >= 1 ? "Shaken" : "<b>S</b>  Shake", 22, Color.white, TextAnchor.MiddleCenter); if ((so && JobUI.Held || sk) && tot > 1) { shake = Mathf.Min(1.5f, shake + dt * .8f); var hm = JobHands.On(P.body); hm.Set(JobHands.P.Both); float a = Time.time * 26; hm.a = L(.16f + Mathf.Sin(a) * .06f, 1.42f + Mathf.Cos(a) * .05f, .42f); hm.b = L(-.02f + Mathf.Sin(a) * .06f, 1.36f + Mathf.Cos(a) * .05f, .42f); if (Time.frameCount % 14 == 0) Sfx.Play(Sfx.Rattle, .25f, 1.8f); } else if (pouring < 0 && JobHands.On(P.body).Now == JobHands.P.Both) JobHands.Off(P.body);
        if (JobUI.Button(bx + 560, ay, 110, 46, "Away", Key.X, JobUI.LIGHT)) Empty(); if (JobUI.Button(bx + 680, ay, 130, 46, "Serve", Key.Enter, new Color(.2f, .6f, .3f, .9f), tot > 1)) Serve();
    }
    void Pour(int b, float dt)
    {
        if (b < 0 || cur == null) { if (pouring >= 0) { pouring = -1; JobHands.Off(P.body); } pourT = 0; return; } float tot = 0; foreach (float c in cl) tot += c; if (tot >= 17.9f) return; if (pouring != b) { pouring = b; var col = TINT[b]; var bo = JobProps.Copy("bottle" + b, d => { string m = new[] { "kit:GlassFrost", "kit:Bronze", "kit:PaintYellow", "kit:PaintRed", "kit:PaintGreen", "kit:PaintOrange", "kit:PaintWhite", "kit:PaintBlue" }[b]; d.Lathe(m, 0, -.24f, 0, 12, 0, 0, .036f, 0, .037f, .17f, .013f, .22f, .013f, .28f, 0, .28f); }); var h = JobHands.On(P.body); h.Set(JobHands.P.Reach, bo); Sfx.Play(Sfx.Click, .3f, 1.3f); } pourT += dt; JobHands.On(P.body).a = L(.16f, 1.34f, .58f); cl[b] += dt * (b == 7 ? 4.2f : 2.4f); if (Time.frameCount % 22 == 0) Sfx.At(Sfx.Splash, L(.1f, 1.1f, .6f), .12f, 2.2f, 8);
    }
    void Empty() { for (int i = 0; i < 8; i++) cl[i] = 0; ice = false; shake = 0; garnish = ""; }
    public float Judge(Drink d) { float err = 0; for (int i = 0; i < 8; i++) { float want = 0; foreach (var m in d.mix) if (m.b == i) want = m.cl; float e = Mathf.Max(0, Mathf.Abs(cl[i] - want) - .35f); err += want > 0 ? Mathf.Min(1, e / want) / d.mix.Length : Mathf.Min(.6f, cl[i] * .15f); } float q = 1 - err * .9f; if (ice != d.ice) q -= .18f; if (shake >= 1 != d.shake) q -= .2f; if (garnish != d.garnish) q -= .12f; return Mathf.Clamp01(q); }
    void Serve()
    {
        if (cur == null || !order.TryGetValue(cur, out var d)) return; var g = cur; float q = Judge(d); served++; order.Remove(g); cur = null; if (glass) { Object.Destroy(glass); glass = null; } JobHands.Off(P.body); BodyPose.On(P.body).Set(BodyPose.P.Give, 1); if (g.ped) Friends.Later(.6f, () => { if (g.ped && !g.leaving) { var bp = BodyPose.On(g.ped.body); bp.seat = .70f; bp.Set(BodyPose.P.Sit, 0, null, 2); } }); Empty(); float time = Mathf.Clamp01(.45f + g.patience); float all = q * .75f + time * .25f; g.Say(q > .8f ? Pick(CHEERS) : q > .5f ? Pick(MEHLINE) : Pick(YUCK)); int pay = q < .35f ? 0 : 14 + Mathf.RoundToInt(d.All); Task(all, pay, q < .5f ? 0 : Tip(all, g.kind == "celebrity" ? 90 : g.kind == "birthday" ? 26 : g.kind == "rude" ? 5 : 16), d.name); Release(g.who, q > .7f ? 3 : -1); After(g, q);
    }
    void After(JobGuest g, float q)
    {
        rounds++; had.TryGetValue(g, out int h); if (q < .35f) { Friends.Later(2.5f, () => g.Leave(Place)); return; }
        if (h >= 3 && Random.value < .7f) { Friends.Later(4, () => { if (Jobs.shift != this || g.leaving) return; g.Say("Another one. Make it a double. No, a triple."); Choose($"{g.who.First} has had enough.", 14, ("Water, and I call you a cab", () => { Task(.95f, 10, 5, "Looked after a guest"); g.Say("You are probably right. Thank you."); g.Leave(Place); }), ("Pour it", () => { Count(.3f, .6f); Bad("The boss saw that"); if (g.ped) { g.ped.Knock(g.ped.transform.forward * -.5f, Vector3.zero); } Friends.Later(6, () => g.Leave(Place)); }), ("\"Home with you.\"", () => { Count(.7f, .4f); g.Leave(Place); })); }); return; }
        if (rounds % 6 == 4 && guests.FindAll(x => !x.leaving && x.There).Count >= 2) { var o = guests.Find(x => x != g && !x.leaving && x.There); Friends.Later(3, () => { if (Jobs.shift != this || o == null || o.leaving || g.leaving) return; g.Say("What are you looking at?"); o.Say("At your face. It is a lot."); Choose("They are about to fight.", 12, ("A round of water on the house", () => { Task(.95f, 12, 12, "Calmed them down"); g.Say("Sorry. Long week."); }), ("\"Out. Both of you.\"", () => { Count(.6f, .5f); g.Leave(Place); o.Leave(Place); order.Remove(o); if (cur == o) cur = null; }), ("Let them", () => { Count(.1f, .8f); Bad("Broken glass, everywhere"); fines += 35; Sfx.Play(Sfx.GlassBreak, .8f); g.Leave(Place); o.Leave(Place); order.Remove(o); if (cur == o) cur = null; })); }); return; }
        if (q > .85f && g.kind == "" && Random.value < .12f && Npcs.Into(g.who)) { Friends.Later(3, () => { if (Jobs.shift != this || g.leaving) return; g.Say("You are good at this. Here, my number."); Npcs.Know(g.who); Npcs.Like(g.who, 14, 8); Npcs.Befriend(g.who); }); }
        if (Random.value < .45f && left > 60) Friends.Later(Random.Range(9f, 16f), () => { if (Jobs.shift == this && !g.leaving && g.ped) Order(g); }); else Friends.Later(Random.Range(6f, 11f), () => g.Leave(Place));
    }
    public override IEnumerator Demo(bool well)
    {
        Stand(spot, yaw); yield return null; Enter(); yield return Sec(.4f); for (int n = 0; n < 2 && Jobs.shift == this; n++)
        {
            nextT = 0; yield return Wait(() => guests.Count > 0, 4); if (guests.Count == 0) yield break; yield return Wait(() => cur != null, 26); if (cur == null) { var g = guests[0]; if (g.ped) g.ped.mind.Place(g.at, g.yaw); g.step = 2; Order(g); yield return Sec(.3f); } if (cur == null) yield break; var d = order[cur]; if (well) { foreach (var m in d.mix) { for (float w = 0; cl[m.b] < m.cl && w < 4; w += Time.deltaTime) { ctlPour = m.b; yield return null; } ctlPour = -1; yield return null; } ice = d.ice; shake = d.shake ? 1 : 0; garnish = d.garnish; } else { cl[7] = 14; ice = !d.ice; } yield return Sec(.4f); Serve(); yield return Sec(1.2f); PickChoice(0);
        }
        Leave();
    }
}

// The till: pull everything over the scanner, weigh the fruit, look at the papers, take the money and give the right change out of the drawer.
public class TillShift : CounterShift
{
    class Item { public string name; public float price; public int kind; public bool done, fruit, strong; public GameObject go; }      // kind: how it looks on the belt
    static readonly (string n, float p, int k)[] GOODS = { ("Milk", 2.35f, 0), ("Bread", 3.10f, 1), ("Soup can", 1.45f, 2), ("Cereal", 4.60f, 1), ("Cat food", .95f, 2), ("Soap", 2.20f, 3), ("Chips", 2.75f, 4), ("Coffee", 6.40f, 1), ("Batteries", 5.15f, 3), ("Beans", 1.15f, 2), ("Cookies", 3.35f, 4), ("Light bulb", 4.05f, 3), ("Postcard", .75f, 5), ("Sunscreen", 7.90f, 3) };
    static readonly (string n, float p)[] FRUIT = { ("Apples", 1.80f), ("Bananas", 1.20f), ("Limes", 2.40f), ("Tomatoes", 1.95f) };
    static readonly string[] BYE = { "Thanks. Have a nice day!", "That was quick. Bye!", "Keep smiling.", "See you next week." };
    static readonly string[] SLOW = { "I have ice cream in here, you know.", "Is there another till?", "Take your time. I only have one life." };
    static readonly string[] WRONGCHANGE = { "That is not right. Count again.", "You are short-changing me!", "Oh, too much. I will not complain." };
    static readonly string[] COUPON = { "I have a coupon. It is only a year old." };
    static readonly string[] ROBBER = { "Hand in my pocket, see? Open the drawer.", "Quiet. The money. All of it." };
    static readonly string[] EXTILL = { "Paper bag. And no small talk." };
    static readonly string[] HITILL = { "You work here now? I only came for milk. All right, and for you." };
    static readonly string[] RUDETILL = { "Do not squash my bread. I am watching you." };
    static readonly string[] STARTILL = { "Yes, it is me. Yes, I eat cereal." };
    static readonly float[] DRAWER = { 20, 10, 5, 1, .25f, .10f, .05f }; static readonly string[] DNAME = { "$20", "$10", "$5", "$1", "25c", "10c", "5c" };
    JobGuest cur; readonly List<JobGuest> queue = new List<JobGuest>(); readonly List<Item> items = new List<Item>(); int phase, scanned, weigh = -1, asked; float total, given, change, nextT = 1; readonly int[] tray = new int[7]; int dayB, yearB; bool minor, coupon, robbed; float robT; readonly float[] opts = new float[4]; float showT; string beep = "";
    public override bool CanEnd => cur == null || !On; float Change => Mathf.Round((given - total) * 20) / 20f; float Tray { get { float s = 0; for (int i = 0; i < 7; i++) s += tray[i] * DRAWER[i]; return s; } }
    public override void Begin() { Set(Place.P("post"), Place.Yaw("post"), new Vector3(-.55f, 1.98f, -.42f), new Vector3(.2f, .92f, 1.0f)); fov = 52; enter = "Open the till"; }
    public override void End() { Sweep(); foreach (var g in queue) if (g.ped && !g.leaving) g.Leave(Place); if (cur != null && cur.ped && !cur.leaving) cur.Leave(Place); queue.Clear(); cur = null; base.End(); }
    public override bool Own(Ped p) { if (cur != null && cur.ped == p) return true; foreach (var g in queue) if (g.ped == p) return true; return false; }
    void Sweep() { foreach (var i in items) if (i.go) Object.Destroy(i.go); items.Clear(); }
    protected override void Away(float dt) { People(dt); if (cur != null) cur.patience -= dt * .03f; }
    readonly List<JobGuest> gone = new List<JobGuest>();
    void People(float dt)
    {
        nextT -= dt; if (nextT <= 0 && queue.Count < 1 + (Lvl + 1) / 2 && left > 20) { nextT = Random.Range(6f, 12f); var q = Somebody(out var kind, .28f); JobGuest g = null; g = JobGuest.Come(Place, q, kind, queue.Count == 0 && cur == null ? Place.P("guest") : Place.P("queue", Mathf.Min(queue.Count, 1)), Place.Yaw("guest"), -1, () => { }); queue.Add(g); }
        foreach (var g in queue) g.Tick(dt, Place); if (cur != null) cur.Tick(dt, Place); for (int i = gone.Count - 1; i >= 0; i--) if (gone[i].Gone || !gone[i].ped) { if (gone[i].ped && !gone[i].ped.Dead) gone[i].ped.Resume(); gone.RemoveAt(i); }
        for (int i = queue.Count - 1; i >= 0; i--) { if (!queue[i].ped || queue[i].ped.Dead) { queue.RemoveAt(i); continue; } if (queue[i].There) queue[i].patience -= dt * .012f; }
        if (cur == null && queue.Count > 0 && queue[0].There) { cur = queue[0]; queue.RemoveAt(0); if ((cur.at - Place.P("guest")).magnitude > .4f) { cur.at = Place.P("guest"); cur.step = 1; cur.t = 0; } Start(); }
        for (int i = 0; i < queue.Count; i++) { var at = Place.P("queue", Mathf.Min(i, 1)); if (queue[i].There && (queue[i].at - at).magnitude > .4f && cur != null) { queue[i].at = at; queue[i].step = 1; queue[i].t = 0; } }
    }
    void Start()
    {
        Sweep(); phase = 0; scanned = 0; total = 0; weigh = -1; coupon = false; given = 0; robbed = false; for (int i = 0; i < 7; i++) tray[i] = 0; cur.patience = 1; if (done >= 2 && Random.value < .09f && cur.kind == "") { phase = 9; robT = 0; cur.Say(Pick(ROBBER)); BodyPose.On(cur.ped.body).Set(BodyPose.P.Give, 60); Choose("He wants the drawer.", 14, ("Open it and stay calm", () => Robbed(0)), ("Step on the silent alarm", () => Robbed(1)), ("\"You don't have to do this.\"", () => Robbed(2))); Mark("post", "Robbery", spot, "!"); return; }
        int n = Random.Range(3, 5 + Lvl); for (int i = 0; i < n; i++) { var x = new Item(); float r = Random.value; if (r < .2f + (Lvl > 1 ? .08f : 0)) { int f = Random.Range(0, FRUIT.Length); x.name = FRUIT[f].n; x.fruit = true; x.kind = 10 + f; } else if (r < .32f && Lvl >= 2 && !items.Exists(q => q.strong)) { x.name = "Six-pack"; x.price = 8.45f; x.kind = 6; x.strong = true; } else { var g = GOODS[Random.Range(0, GOODS.Length)]; x.name = g.n; x.price = g.p; x.kind = g.k; } items.Add(x); Place3(x, i); } coupon = cur.kind == "rude" || Random.value < .1f; string s = cur.kind == "ex" ? Pick(EXTILL) : cur.kind == "friend" || cur.kind == "partner" ? Pick(HITILL) : cur.kind == "rude" ? Pick(RUDETILL) : cur.kind == "celebrity" ? Pick(STARTILL) : null; if (s != null) cur.Say(s); minor = false;
    }
    void Place3(Item x, int i)
    {
        int k = x.kind; x.go = JobProps.Copy("item" + k, d => { switch (k) { case 0: d.Box("kit:PaintWhite", -.05f, .05f, 0, .22f, -.05f, .05f); d.Box("kit:PaintBlue", -.051f, .051f, .05f, .13f, -.051f, .051f); break; case 1: d.Box("kit:PaintOrange", -.07f, .07f, 0, .24f, -.04f, .04f); d.Box("kit:PaintWhite", -.05f, .05f, .07f, .17f, -.042f, .042f); break; case 2: d.Cyl("kit:PaintRed", 0, 0, 0, .04f, .04f, .11f, 16); d.Cyl("kit:Alu", 0, .11f, 0, .038f, .038f, .004f, 16); break; case 3: d.Box("kit:PaintGreen", -.05f, .05f, 0, .12f, -.035f, .035f); break; case 4: d.Soft("kit:PaintYellow", 0, .09f, 0, .16f, .2f, .08f, .04f); break; case 5: d.Box("kit:Paper", -.06f, .06f, 0, .008f, -.04f, .04f); break; case 6: d.Box("kit:Cardboard", -.12f, .12f, 0, .1f, -.08f, .08f); for (int q = 0; q < 6; q++) d.Cyl("kit:Bronze", -.08f + q % 3 * .08f, .02f, -.04f + q / 3 * .08f, .03f, .012f, .2f, 10); break; default: string m = k == 10 ? "kit:PaintRed" : k == 11 ? "kit:PaintYellow" : k == 12 ? "kit:PaintGreen" : "kit:PaintOrange"; for (int q = 0; q < 5; q++) d.Ball(m, Mathf.Cos(q * 1.26f) * .05f, .04f + (q == 4 ? .05f : 0), Mathf.Sin(q * 1.26f) * .05f, .042f, 9); break; } }); x.go.transform.position = Place.P("belt") + Quaternion.Euler(0, yaw, 0) * new Vector3(-.55f + i % 5 * .26f, 0, -.16f + i / 5 * .26f); x.go.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360), 0);
    }
    protected override void Work(float dt)
    {
        People(dt); if (cur == null || !cur.ped) { if (cur != null) { cur = null; Sweep(); } line = "Nobody at your till"; sub = queue.Count > 0 ? "Somebody is coming." : "Enjoy it."; bar = -1; return; } if (phase < 9) cur.patience -= dt / (cur.kind == "rude" ? 40 : 62); if (cur.patience < .35f && cur.patience > .34f) cur.Say(Pick(SLOW)); line = cur.who.First; sub = phase == 0 ? "Scan everything on the belt." : phase == 1 ? "Take the money." : phase == 2 ? "Give the change." : phase == 9 ? "Stay calm." : ""; bar = Mathf.Max(0, cur.patience); barText = "patience"; if (showT > 0) showT -= dt; Register(); if (phase == 0) Scan(dt); else if (phase == 1) Money(); else if (phase == 2) Drawer(); else if (phase == 9) { robT += dt; if (robT > 15) Robbed(0); }
    }
    void Register() { float x = JobUI.W / 2 + 320, y = 70; JobUI.Box(x, y, 360, 150, new Color(.03f, .08f, .05f, .95f)); JobUI.Text(x + 20, y + 12, 320, 30, showT > 0 ? beep : phase == 0 ? $"{scanned} of {items.Count}" : "TOTAL", 24, new Color(.5f, 1, .6f)); JobUI.Text(x + 20, y + 42, 320, 70, $"${total:0.00}", 58, new Color(.5f, 1, .6f), TextAnchor.UpperRight, true); if (given > 0) JobUI.Text(x + 20, y + 112, 320, 30, $"GIVEN ${given:0.00}", 24, new Color(.5f, 1, .6f), TextAnchor.UpperRight); }
    void Scan(float dt)
    {
        if (weigh >= 0) { Weigh(); return; } if (asked == 1) { Papers(); return; } float w = 170, x0 = JobUI.W / 2 - Mathf.Min(items.Count, 6) * (w + 12) / 2, y0 = JobUI.H - 300; for (int i = 0; i < items.Count; i++) { var it = items[i]; float x = x0 + i % 6 * (w + 12), y = y0 + i / 6 * 112; if (it.done) { JobUI.Box(x, y, w, 100, new Color(0, 0, 0, .3f)); JobUI.Text(x, y, w, 100, it.name, 20, new Color(1, 1, 1, .3f), TextAnchor.MiddleCenter); continue; } bool over = JobUI.Over(x, y, w, 100); JobUI.Box(x, y, w, 100, over ? new Color(1, 1, 1, .3f) : new Color(0, 0, 0, .6f)); JobUI.Text(x, y + 6, w, 56, it.name, 23, Color.white, TextAnchor.MiddleCenter, false, true); JobUI.Text(x, y + 60, w, 30, (i < 9 ? $"<b>{i + 1}</b>   " : "") + (it.fruit ? "weigh" : it.strong ? "papers" : "scan"), 18, JobUI.SOFT, TextAnchor.MiddleCenter); if (over && JobUI.Click || i < 9 && JobUI.Down(Key.Digit1 + i)) { Do(i); return; } }
    }
    public void Do(int i)
    {
        var it = items[i]; if (it.done || phase != 0) return; Show(it, true); if (it.fruit) { weigh = i; it.price = 0; float kg = Mathf.Round(Random.Range(.4f, 1.9f) * 10) / 10f; it.price = kg; return; } if (it.strong && asked == 0) { asked = 1; weigh = -1; yearB = Random.Range(0, 100) < 45 ? 18 + Random.Range(0, 3) : Random.Range(21, 34); minor = yearB < 21; if (cur.who.age > 34) { yearB = cur.who.age; minor = false; } return; }
        if (!it.strong && Random.value < .12f) { beep = "TURN IT"; showT = .8f; Sfx.Play(Sfx.Dry, .5f, .8f); return; } Ring(it);
    }
    void Ring(Item it) { it.done = true; scanned++; total += it.price; beep = $"{it.name.ToUpper()} ${it.price:0.00}"; showT = 1.2f; Sfx.Play(Sfx.Chime, .35f, 2.2f); if (it.go) { it.go.transform.position = Place.P("scan") + Quaternion.Euler(0, yaw, 0) * new Vector3(.25f + scanned % 3 * .12f, 0, .05f + scanned / 3 * .12f); } asked = 0; if (scanned >= items.Count) { total = Mathf.Round(total * 20) / 20f; if (coupon) { coupon = false; cur.Say(Pick(COUPON)); Choose("The coupon ran out last year. One dollar.", 14, ("Take it anyway", () => { total = Mathf.Max(.5f, total - 1); cur.patience = Mathf.Min(1, cur.patience + .3f); Count(.8f, .3f); Pay(); }), ("\"Sorry, it has expired.\"", () => { if (Random.value < .5f) { cur.Say("Outrageous. I will write to somebody."); cur.patience -= .2f; } Count(.9f, .3f); Pay(); })); phase = 3; return; } Pay(); } }
    void Show(Item it, bool reach) { var h = JobHands.On(P.body); h.Set(JobHands.P.Reach); h.a = Place.P("scan") + Vector3.up * .1f; if (it.go) it.go.transform.position = Place.P("scan"); Friends.Later(.7f, () => { if (Jobs.shift == this && h && h.Now == JobHands.P.Reach) JobHands.Off(P.body); }); }
    void Weigh() { var it = items[weigh]; float x = JobUI.W / 2 - 330, y = JobUI.H - 300; JobUI.Panel(x, y, 660, 210, $"{it.price:0.0} KG ON THE SCALE", JobUI.GOLD); JobUI.Text(x + 30, y + 64, 600, 30, "What is it?", 22, JobUI.SOFT); for (int i = 0; i < 4; i++) if (JobUI.Button(x + 24 + i * 154, y + 108, 146, 70, $"{FRUIT[i].n}\n${FRUIT[i].p:0.00}/kg", Key.Digit1 + i, JobUI.LIGHT, true, 19)) { PickFruit(i); return; } }
    public void PickFruit(int i) { if (weigh < 0) return; var it = items[weigh]; bool right = FRUIT[i].n == it.name; float kg = it.price; it.price = Mathf.Round(kg * FRUIT[i].p * 20) / 20f; weigh = -1; if (!right) { Count(.2f, .4f); Bad($"Those are {it.name.ToLower()}"); } Ring(it); }
    void Papers() { float x = JobUI.W / 2 - 330, y = JobUI.H - 330; JobUI.Panel(x, y, 660, 250, "MAY I SEE YOUR PAPERS?", JobUI.GOLD); JobUI.Box(x + 40, y + 76, 340, 150, new Color(.85f, .9f, .95f, 1)); var ink = new Color(.1f, .12f, .2f); JobUI.Box(x + 54, y + 92, 84, 110, new Color(.6f, .66f, .72f, 1), false); JobUI.Disc(x + 96, y + 130, 22, new Color(.45f, .5f, .56f)); JobUI.Box(x + 66, y + 158, 60, 40, new Color(.45f, .5f, .56f)); JobUI.Text(x + 152, y + 92, 220, 26, cur.who.name, 20, ink, TextAnchor.UpperLeft, false, true); JobUI.Text(x + 152, y + 122, 220, 26, $"Age on file: {yearB}", 20, ink); JobUI.Text(x + 152, y + 152, 220, 26, "State of Nevada", 18, ink); JobUI.Text(x + 400, y + 80, 230, 50, "Alcohol from 21 years on.", 19, JobUI.SOFT); if (JobUI.Button(x + 400, y + 130, 230, 44, "Sell it", Key.Digit1, new Color(.2f, .6f, .3f, .8f))) Sell(true); else if (JobUI.Button(x + 400, y + 182, 230, 44, "\"Sorry, no.\"", Key.Digit2, new Color(.7f, .25f, .2f, .8f))) Sell(false); }
    public void Sell(bool yes) { if (asked != 1) return; asked = 2; var it = items.Find(q => q.strong && !q.done); if (it == null) return; bool right = yes != minor; Count(right ? 1 : 0, right ? .4f : 1); if (!right) Bad(yes ? "Too young! That could cost the licence" : "They were old enough"); else Good(yes ? "Papers are fine" : "Well spotted"); if (yes) Ring(it); else { it.price = 0; it.name = "No sale"; Ring(it); } }
    void Pay() { phase = 1; float r = Random.value; if (r < .22f) given = -1; else { float up = r < .5f ? Mathf.Ceil(total / 5) * 5 : r < .8f ? Mathf.Ceil(total / 10) * 10 : Mathf.Ceil(total / 20) * 20; if (up - total < .01f) up += 5; given = up; } if (cur.ped) BodyPose.On(cur.ped.body).Set(BodyPose.P.Give, 4); }
    void Money() { float x = JobUI.W / 2 - 300, y = JobUI.H - 260; if (given < 0) { JobUI.Panel(x, y, 600, 160, "BY CARD", JobUI.BLUE); if (JobUI.Button(x + 160, y + 80, 280, 54, "Hold out the terminal", Key.Enter, new Color(.2f, .6f, .3f, .9f))) { given = 0; Done(1); } } else { JobUI.Panel(x, y, 600, 160, $"THEY GIVE YOU ${given:0}", JobUI.GOLD); if (JobUI.Button(x + 160, y + 80, 280, 54, "Open the drawer", Key.Enter, new Color(.2f, .6f, .3f, .9f))) { phase = 2; Sfx.Play(Sfx.Cash, .6f); } } }
    void Drawer()
    {
        float x = JobUI.W / 2 - 520, y = JobUI.H - 330; JobUI.Box(x, y, 1040, 250, new Color(.1f, .09f, .08f, .95f)); JobUI.Text(x + 24, y + 12, 600, 30, $"The change for ${given:0.00}", 24, JobUI.GOLD, TextAnchor.UpperLeft, false, true); JobUI.Text(x + 24, y + 12, 992, 30, $"In your hand: ${Tray:0.00}", 24, Color.white, TextAnchor.UpperRight, false, true);
        for (int i = 0; i < 7; i++) { float bx = x + 24 + i * 142; bool note = i < 4; JobUI.Box(bx, y + 56, 134, 120, new Color(.2f, .17f, .14f, 1)); var c = i == 0 ? new Color(.55f, .72f, .52f) : i == 1 ? new Color(.82f, .66f, .42f) : i == 2 ? new Color(.62f, .56f, .74f) : i == 3 ? new Color(.66f, .7f, .62f) : new Color(.78f, .78f, .8f); if (note) { for (int k = 2; k >= 0; k--) JobUI.Box(bx + 12 + k * 3, y + 70 + k * 4, 104, 50, c, false); JobUI.Text(bx + 12, y + 70, 104, 50, DNAME[i], 28, new Color(.1f, .14f, .1f), TextAnchor.MiddleCenter, true); } else { JobUI.Disc(bx + 66, y + 96, 34 - (i - 4) * 4, c); JobUI.Text(bx, y + 70, 134, 52, DNAME[i], 24, new Color(.15f, .15f, .18f), TextAnchor.MiddleCenter, true); } JobUI.Text(bx, y + 136, 134, 34, tray[i] > 0 ? $"x {tray[i]}" : $"<b>{i + 1}</b>", 22, tray[i] > 0 ? JobUI.GOLD : JobUI.SOFT, TextAnchor.MiddleCenter); if (JobUI.Over(bx, y + 56, 134, 120) && JobUI.Click || JobUI.Down(Key.Digit1 + i)) { tray[i]++; Sfx.Play(Sfx.Click, .5f, note ? 1 : 1.7f); } }
        if (JobUI.Button(x + 24, y + 190, 220, 46, "Put it back", Key.X, JobUI.LIGHT)) for (int i = 0; i < 7; i++) tray[i] = 0; if (JobUI.Button(x + 776, y + 190, 240, 46, "Hand it over", Key.Enter, new Color(.2f, .6f, .3f, .9f))) Hand();
    }
    public void Hand() { float diff = Tray - Change; BodyPose.On(P.body).Set(BodyPose.P.Give, 1.2f); if (Mathf.Abs(diff) < .03f) { Done(1); return; } cur.Say(diff > 0 ? WRONGCHANGE[2] : Pick(new[] { WRONGCHANGE[0], WRONGCHANGE[1] })); if (diff > 0) { fines += Mathf.CeilToInt(diff); Bad($"${diff:0.00} too much, out of your pay"); Done(.35f); } else { Bad("Not enough change"); cur.patience -= .25f; Count(.3f, .5f); for (int i = 0; i < 7; i++) tray[i] = 0; } }
    void Done(float q) { var g = cur; float all = q * .7f + Mathf.Clamp01(g.patience + .25f) * .3f; Task(all, 10 + items.Count * 2, g.kind == "celebrity" && all > .7f ? 20 : all > .85f && Random.value < .25f ? Random.Range(1, 6) : 0, $"{items.Count} items"); g.Say(Pick(BYE)); Release(g.who, all > .6f ? 2 : -1); Sweep(); g.Leave(Place); gone.Add(g); cur = null; phase = 0; JobHands.Off(P.body); }
    void Robbed(int how)
    {
        if (robbed || cur == null) return; robbed = true; var g = cur; if (how == 0) { JobUI.Pop("He takes the money and runs", JobUI.GOLD); Task(.85f, 15, 0, "Stayed calm"); Sfx.Play(Sfx.Cash, .5f, .8f); } else if (how == 1) { if (Random.value < .72f) { Sfx.Play(Sfx.Siren, .25f); g.Say("What was that? I am out of here!"); Task(1, 60, 0, "Silent alarm"); Bus.Emit("job.robbery", "stopped"); } else { g.Say("I saw that!"); G.Hurt(14); G.hurtFlash = .5f; Task(.6f, 30, 0, "He hit you and ran"); } } else { if (Random.value < .55f) { g.Say("You are right. I need a job, not a drawer."); Task(1, 70, 0, "Talked him out of it"); Npcs.Know(g.who); Npcs.Like(g.who, 22); Npcs.Befriend(g.who); } else { g.Say("Shut up and open it!"); Task(.7f, 10, 0, "He got the money"); } }
        BodyPose.On(g.ped.body).Set(BodyPose.P.None); g.Leave(Place); gone.Add(g); cur = null; phase = 0; Unmark("post");
    }
    public override IEnumerator Demo(bool well)
    {
        Stand(spot, yaw); yield return null; Enter(); yield return Sec(.3f); for (int n = 0; n < 2 && Jobs.shift == this; n++)
        {
            nextT = 0; yield return Wait(() => cur != null, 28); if (cur == null && queue.Count > 0) { var g = queue[0]; if (g.ped) g.ped.mind.Place(g.at, g.yaw); g.step = 2; yield return Wait(() => cur != null, 2); } if (cur == null) yield break; yield return Sec(.4f); if (phase == 9) { PickChoice(0); yield return Sec(.5f); continue; } for (int guard = 0; guard < 60 && phase == 0 && cur != null; guard++) { if (weigh >= 0) { int f = Array.FindIndex(FRUIT, q => q.n == items[weigh].name); PickFruit(well ? f : (f + 1) % 4); } else if (asked == 1) Sell(well ? !minor : minor); else { int i = items.FindIndex(q => !q.done); if (i < 0) break; Do(i); } yield return Sec(.1f); } PickChoice(0); yield return Wait(() => phase != 0 && phase != 3 || cur == null, 2); if (cur == null) continue; yield return Sec(.3f); if (given < 0) { given = 0; Done(1); } else { phase = 2; yield return Sec(.5f); if (well) { float rest = Change; for (int i = 0; i < 7; i++) while (rest > DRAWER[i] - .02f) { tray[i]++; rest -= DRAWER[i]; } } else tray[0] += 2; yield return Sec(.5f); Hand(); } yield return Sec(1);
        }
        Leave();
    }
}
