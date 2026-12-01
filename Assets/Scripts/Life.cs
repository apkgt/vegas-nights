using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The days of the people close to you: moods and plans, presents, a home together, money and anniversaries when you are married, quarrels
// and how they end, best friends who lend you money and keep a lookout, and rivals who want the same person as you. A game day is 24 hours.
public static class Life
{
    static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } public static float clock; public static int Day => (int)(clock / 24); static float stepT, homeT, rivalT, lookT, copT; static readonly Color PINK = new Color(1f, .45f, .65f), GREEN = new Color(.5f, 1, .6f), RED = new Color(1f, .5f, .45f);
    public static readonly string[] GIFTS = { "flowers", "chocolate", "tickets", "watch", "perfume", "teddy" };
    public static void Reset() { clock = 0; stepT = homeT = lookT = copT = 0; rivalT = 240; lookout = null; watching = null; visitor = null; greetT.Clear(); }

    // ------------------------------------------------------------------ the calendar is saved with the people
    public static void Store(SaveData d) { d.people.RemoveAll(s => s.id == "people.clock"); d.people.Add(new SavedContact { id = "people.clock", name = "", data = "clock " + clock.ToString("R", CultureInfo.InvariantCulture) }); }
    public static void Restore(SaveData d) { var s = d.people.Find(x => x.id == "people.clock"); clock = s != null && !string.IsNullOrEmpty(s.data) && s.data.StartsWith("clock ") && float.TryParse(s.data.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out float c) ? c : 0; }

    public static void Tick(float dt)
    {
        clock += dt / 60f; Look(dt); Visit(dt); stepT -= dt; if (stepT > 0) return; stepT = 1.5f; foreach (var q in Npcs.people.ToArray()) if (!q.dead && !q.enemy && !q.story) One(q); homeT -= 1.5f; Home(); Rivals();
    }
    // somebody you are with, or nearly
    public static bool Dear(Person q) => q.partner || q.dating && q.love >= 35; static void Text(Person q, string key, string f = null) { if (q.contact != null && !q.dead) Contacts.Receive(q.contact, Lines.Get(key, q, null, null, f)); }
    public static void Wrote(Person q, string key) => Feed.Add(new Post { author = q.name, handle = "@" + q.First.ToLowerInvariant() + Mathf.Abs(q.seed % 90), text = Lines.Get(key, q), color = Npcs.Tint(q), likes = Random.Range(40, 900) });
    static void One(Person q)
    {
        if (q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 20) q.saw = clock; bool love = Dear(q); if ((love || q.friend) && q.day != Day) NewDay(q, love);
        if (love)
        {
            if (q.saw <= 0) q.saw = clock; if (q.argue == 0 && clock - q.saw > 34 && Random.value < .03f) { q.saw = clock - 12; Upset(q, 1); }
            // a quarrel nobody ends: they give in, or they go
            if (q.argue > 0 && clock - q.argued > 42) { if (q.love < 36) { bool m = q.married; Part(q, true); Text(q, m ? "text.divorce" : "break.sad"); } else { q.argue = 0; Npcs.Like(q, -4, -5); Text(q, "text.made"); } }
        }
        if (q.married && !q.partner) q.married = false; if (q.married) Married(q); if (q.home && !q.partner) q.home = false;
        if (!q.best && q.friend && !love && q.number && q.relation >= 80 && (q.favors > 0 || q.talks >= 6 || q.hugs > 2)) { int n = 0; foreach (var x in Npcs.people) if (x.best && !x.dead) n++; if (n < 2) { q.best = true; Text(q, "text.best.now"); G.hud.Toast($"{q.First.ToUpper()} IS YOUR BEST FRIEND", new Color(.45f, .85f, 1f)); Contacts.Changed(); } } else if (q.best && (q.relation < 55 || !q.friend)) q.best = false;
        if (q.debt > 0) { if (q.reminded == 0 && clock - q.lent > 40) { q.reminded = 1; Text(q, "text.debt"); } else if (q.reminded == 1 && clock - q.lent > 90) { q.reminded = 2; Text(q, "text.debt.mad"); Npcs.Like(q, -12); } }
    }
    // a new day: a mood, a plan, now and then something for you
    static void NewDay(Person q, bool love)
    {
        bool first = q.day < 0; q.day = Day; q.asked = false; q.mood = Mathf.Clamp(q.mood * .3f + Random.Range(-15f, 15f) + (q.argue > 0 ? -8 : 0) + (q.home ? 3 : 0), -30, 30); q.plan = Random.Range(0, 7); if (first) return; if (q.plan == 0 && !q.married) q.busyUntil = Time.time + Random.Range(120f, 320f);
        if ((love || q.best) && Random.value < .6f) { string k = q.plan < PLANS.Length && Random.value < .6f ? PLANS[q.plan] : q.mood < -8 ? "text.mood.bad" : q.mood > 8 ? "text.mood.good" : null; if (k != null) Friends.Later(Random.Range(15f, 240f), () => { if (Dear(q) || q.best) Text(q, k); }); }
        if (q.argue == 0 && (love && q.love > 45 && Random.value < .35f || q.best && Random.value < .15f)) Friends.Later(Random.Range(60f, 420f), () => { if (!q.dead && q.argue == 0 && (Dear(q) || q.best)) Present(q); });
    }
    static readonly string[] PLANS = { "text.plan.work", "text.plan.free", "text.plan.family", "text.plan.gym", "text.plan.friends" };
    // something from them for you: handed over if they are with you, otherwise left for you
    public static string Present(Person q)
    {
        float r = Random.value; string id = r < .36f ? "medkit" : r < .6f ? "armor" : r < .85f ? "chocolate" : "tickets", what = id == "medkit" ? "a first aid kit" : id == "armor" ? "a vest" : id == "tickets" ? "show tickets" : "chocolates"; Goods.Add(id); if (q.Alive && q.ped.mind != null && !q.ped.Down && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 5 && !G.player.InCar && !Talk.Active) { q.ped.mind.Pose.Set(BodyPose.P.Give, 1.5f); Friends.Line(q.ped, "gift.back", true); } else Text(q, "text.present"); Notify.Push(q.First, "gave you " + what, PINK); return id;
    }

    // ------------------------------------------------------------------ married
    static void Married(Person q)
    {
        if (clock > q.paid) { if (q.argue == 0 && q.love > 40) { int amt = 50 * Random.Range(3, 13); G.money += amt; Sfx.Play(Sfx.Cash, .5f); Text(q, "text.money"); Notify.Push(q.First, $"put ${amt} in your account", GREEN); } q.paid = clock + Random.Range(11f, 23f); }
        int d = (int)((clock - q.wed) / 24); if (d > q.years && (d == 1 || d == 3 || d % 7 == 0)) { q.years = d; Text(q, "text.anniv"); q.expect = clock + 20; } if (q.expect > 0 && clock > q.expect) { bool kind = q.nice > q.expect - 21; q.expect = 0; if (!kind && Random.value < .6f) { Text(q, "text.anniv.forgot"); Upset(q, 4, false); } else if (kind) Npcs.Like(q, 5, 6); }
    }
    // you did something nice: it counts for anniversaries
    public static void Nice(Person q) => q.nice = clock;
    // the end of a romance, an engagement or a marriage (theirs: they leave you). Returns what a divorce cost
    public static int Part(Person q, bool theirs)
    {
        bool m = q.married; q.partner = q.dating = q.engaged = q.married = q.home = false; q.ex = true; q.argue = 0; Love.LetGo(q, null); if (Wedding.now != null && Wedding.now.q == q) Wedding.now.Close(); if (Friends.date != null && Friends.date.q == q) Friends.date.Finish(false, true); if (Friends.crew.Contains(q)) Friends.Dismiss(q, null); int cost = 0; if (m) { cost = Mathf.Clamp(G.money / 4, 0, 50000); G.money -= cost; G.hud.Toast($"DIVORCED   -${cost:N0}", RED); Bus.Emit("divorce", Npcs.Card(q)); } Contacts.Changed(); return cost;
    }

    // ------------------------------------------------------------------ quarrels: 1 neglected, 2 jealous, 3 danger, 4 forgotten, 5 just a bad day
    public static void Upset(Person q, int why, bool tell = true)
    {
        if (q == null || q.dead || q.enemy || q.argue > 0 || !Dear(q)) return; q.argue = why; q.argued = clock; q.tries = 0; q.mood = Mathf.Min(q.mood, -14); Npcs.Like(q, -3, -3); if (!tell || q.contact == null) return;
        bool near = q.Alive && Flat(q.ped.transform.position - G.PlayerPos).magnitude < 12; if (near) return; if (Friends.ringer != null && Random.value < .4f) Friends.Later(Random.Range(5f, 12f), () => { if (q.argue > 0 && !q.dead) Friends.ringer(Npcs.Card(q), Lines.Get("argue.call", q), Answers(q), () => Text(q, "text.argue." + q.argue)); }); else Friends.Later(Random.Range(6f, 20f), () => { if (q.argue > 0) Text(q, "text.argue." + q.argue); });
    }
    // what you can say on the phone to somebody who is cross
    public static List<(string label, Action act)> Answers(Person q) => new List<(string, Action)> { ("I'm sorry. Really.", () => Sorry(q)), ("Let's talk face to face.", () => { if (!Friends.HangOut(q, false)) Friends.Say(q, "call.busy"); else Friends.Say(q, "hang.yes"); }), ("Not now.", () => { Npcs.Like(q, -2, -3); Friends.Say(q, "insult.phone"); }) };
    static void Sorry(Person q) { bool ok = Reason(q, "sorry", .12f, out string l); if (PhoneCall.Live || q.contact == null) G.hud.Say(q.name, l); else Contacts.Receive(q.contact, l); if (ok) MakeUp(q); }
    // does it work? Every nature has its own way of making up
    static float Chance(Person q, string how)
    {
        var n = q.nature; float c = how == "sorry" ? n == Nature.Friendly || n == Nature.Chill ? .8f : n == Nature.Shy || n == Nature.Romantic ? .65f : n == Nature.Proud || n == Nature.Hot ? .35f : .5f : how == "explain" ? n == Nature.Proud || n == Nature.Grumpy ? .7f : n == Nature.Hot ? .2f : .45f : n == Nature.Romantic || n == Nature.Shy || n == Nature.Hot ? .75f : n == Nature.Proud ? .3f : .5f; return c + (q.love - 50) * .004f - q.tries * .12f - (q.argue == 3 ? .1f : 0);
    }
    public static bool Reason(Person q, string how, float less, out string line) { bool ok = Npcs.always || Random.value < Chance(q, how) - less; q.tries++; line = Lines.Get(how == "hug" ? ok ? "argue.hug" : "argue.sorry.no" : $"argue.{how}.{(ok ? "ok" : "no")}", q); if (!ok) Npcs.Like(q, -1, -2); return ok; }
    public static void MakeUp(Person q) { if (q.argue == 0) return; q.argue = 0; q.mood = Mathf.Max(q.mood, 8); Nice(q); Npcs.Like(q, 5, 6); G.hud.Toast($"YOU AND {q.First.ToUpper()} MADE UP", PINK); Contacts.Changed(); }
    // it got worse. True: they have had enough of you for today
    public static bool Worse(Person q) { q.tries += 2; Npcs.Like(q, -5, -9); if (q.love < 24) { Part(q, true); return true; } return q.tries >= 4; }

    // ------------------------------------------------------------------ what a present is worth to whom
    public static int Liking(Person q, string id)
    {
        string best, bad; switch (q.nature) { case Nature.Friendly: best = "teddy chocolate"; bad = "watch"; break; case Nature.Shy: best = "teddy flowers"; bad = "tickets"; break; case Nature.Proud: best = "watch perfume"; bad = "teddy"; break; case Nature.Hot: best = "tickets perfume"; bad = "teddy"; break; case Nature.Funny: best = "tickets teddy"; bad = "watch"; break; case Nature.Romantic: best = "flowers perfume"; bad = ""; break; case Nature.Grumpy: best = "chocolate watch"; bad = "perfume"; break; default: best = "tickets chocolate"; bad = "watch"; break; }
        return best.Contains(id) ? 1 : bad == id ? -1 : 0;
    }

    // ------------------------------------------------------------------ a home together
    public static Vector3? doorAt;      // the test puts a door somewhere
    public static Func<string, (Vector3 pos, float yaw)?> Mark;      // homes may say where things are in the one you are in: "bed", "sofa", "in"
    static readonly Dictionary<string, float> greetT = new Dictionary<string, float>(); public static bool Door(out Vector3 at) { if (doorAt.HasValue) { at = doorAt.Value; return true; } var h = Homes.Main; at = h != null ? h.door : default; return h != null; }
    public static bool HasHome => doorAt.HasValue || Homes.Main != null; public static Person Mate => Npcs.people.Find(q => q.home && q.partner && !q.dead);
    public static bool MoveIn(Person q) { if (!HasHome || !q.partner) return false; foreach (var x in Npcs.people) x.home = false; q.home = true; Npcs.Befriend(q); Npcs.Like(q, 8, 10); G.hud.Toast($"{q.First.ToUpper()} MOVES IN WITH YOU", PINK); Sfx.Play(Sfx.Chime, .6f, 1.2f); Friends.Later(Random.Range(60f, 120f), () => { if (q.home) Text(q, "text.movedin"); }); Contacts.Changed(); return true; }
    // early, late or night shift: everybody works at some time of the day
    public static bool Asleep(Person q) { float h = G.timeOfDay; return Mathf.Abs(q.seed) % 3 == 2 ? h > 5 && h < 12 : h > 23.6f || h < 6.8f; }
    public static bool AtHome(Person q) { if (!q.home || Friends.Busy(q) || Wedding.now != null && Wedding.now.q == q) return false; if (Npcs.always) return true; float h = G.timeOfDay; int s = Mathf.Abs(q.seed) % 3; return !(s == 0 ? h > 9 && h < 16.5f : s == 1 ? h > 14 && h < 21.5f : h > 20.5f || h < 3.5f); }
    static bool Roomy(Vector3 p, float y, out Vector3 at) { at = p; if (!Physics.Raycast(new Vector3(p.x, y + 1.3f, p.z), Vector3.down, out var h, 2.2f, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(h.point.y - y) > .4f) return false; at = h.point; return !Physics.CheckCapsule(at + Vector3.up * .5f, at + Vector3.up * 1.6f, .3f, Game.GroundMask | 1 << Game.LProp | 1 << Game.LCar, QueryTriggerInteraction.Ignore); }
    static bool Spot(Vector3 door, bool inside, out Vector3 at, out float yaw)
    {
        yaw = 0; at = door; var pp = G.PlayerPos; if (inside && Mark != null) { var m = Mark(Random.value < .6f ? "sofa" : "in"); if (m.HasValue && Mathf.Abs(m.Value.pos.y - pp.y) < 3) { at = m.Value.pos; yaw = m.Value.yaw; return true; } }
        var c = inside ? pp : door; for (int i = 0; i < 24; i++) { float a = i * 137.5f, r = inside ? 1.8f + i * .06f : .9f + i * .07f; var q = c + Quaternion.Euler(0, a, 0) * Vector3.forward * r; if (!Roomy(q, c.y, out at) || World.OnRoad(at.x, at.z) && !inside || inside && !Ped.Open(pp, at)) continue; var v = Flat(pp - at); yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; return true; } return false;
    }
    static void Home()
    {
        var q = Mate; if (q == null || !Door(out var door)) return; float d = Flat(door - G.PlayerPos).magnitude; bool inside = Homes.Inside && !doorAt.HasValue, near = d < 42 || inside; if (G.busy || G.wanted >= 2 || Aliens.Active || Story.Running && G.hud.Speaking) return;
        if (near && !q.Alive && AtHome(q)) { if (inside && Asleep(q) && Mark != null) { var bed = Mark("bed"); if (bed.HasValue) { Lie(q, bed.Value.pos, bed.Value.yaw); return; } } if ((inside || d > 9 || Npcs.always) && Spot(door, inside, out var at, out float yaw) && (inside || !G.NpcSees(at) || d > 26 || Npcs.always)) { Ped.SpawnPerson(q, at, yaw); q.ped.mind.Set(Job.Stand); q.ped.mind.yaw = yaw; q.athome = true; } return; }
        if (!q.athome || !q.Alive) return; if (q.ped.mind != null && q.ped.mind.asleep) { if (!Asleep(q) || !inside && d > 40) { if (!inside) { Object.Destroy(q.ped.gameObject); q.ped = null; q.athome = false; } else Wake(q.ped); } return; } if (Friends.crew.Contains(q) || q.ped.mind == null || q.ped.mind.job != Job.Stand && q.ped.mind.job != Job.Talk && q.ped.mind.job != Job.Scene) { q.athome = false; return; }
        float dp = Flat(q.ped.transform.position - G.PlayerPos).magnitude; if (dp > 60 && !G.NpcSees(q.ped.transform.position)) { Object.Destroy(q.ped.gameObject); q.ped = null; q.athome = false; return; }
        if (dp < 4.6f && !G.player.InCar && !Talk.Active && !G.hud.Talking && !G.hud.Speaking && (!greetT.TryGetValue(q.id, out float g) || Time.time - g > 260)) { greetT[q.id] = Time.time; float h = G.timeOfDay; Npcs.Pose(q.ped, BodyPose.P.Wave, 1.4f); Friends.Line(q.ped, q.argue > 0 ? "argue." + q.argue : h > 22.5f || h < 4 ? "steady.home.night" : h > 5 && h < 10.5f ? "steady.home.morning" : "steady.home.hello", true); if (q.argue == 0) Npcs.Like(q, 1, 1); }
    }
    // asleep on the far half of the bed (the mark of a bed is where you would get in, looking at it; the pillows are on its left)
    static void Lie(Person q, Vector3 at, float yaw)
    {
        Vector3 f = Quaternion.Euler(0, yaw, 0) * Vector3.forward, r = Quaternion.Euler(0, yaw, 0) * Vector3.right; Ped.SpawnPerson(q, at, yaw); var m = q.ped.mind; m.Set(Job.Scene); m.asleep = true; q.ped.body.Locomote(0); q.ped.transform.SetPositionAndRotation(at + f * 1.9f + r * .62f + Vector3.up * .66f, Quaternion.LookRotation(Vector3.up, -r)); bedAt = at; bedYaw = yaw; q.athome = true;
    }
    static Vector3 bedAt; static float bedYaw;
    public static void Wake(Ped p) { if (!p || p.mind == null || !p.mind.asleep) return; p.transform.SetPositionAndRotation(bedAt, Quaternion.Euler(0, bedYaw + 180, 0)); p.mind.Set(Job.Stand); p.mind.yaw = bedYaw + 180; if (p.who != null) greetT[p.who.id] = Time.time; Friends.Line(p, "steady.home.wake", true); }
    // they look after your wounds (at home, or your spouse anywhere). False: not needed, or too soon
    public static bool Heal(Person q, out string line) { if (G.health >= 99) { line = Lines.Get("steady.home.well", q); return false; } if (Time.time < q.healed) { line = Lines.Get("refuse", q); return false; } q.healed = Time.time + 150; G.health = 100; Sfx.Play(Sfx.Chime, .4f, 1.1f); Npcs.Like(q, 1, 1); line = Lines.Get("steady.home.heal", q); return true; }

    // ------------------------------------------------------------------ best friends
    public static bool Lend(Person q, out string line) { if (q.debt > 0) { line = Lines.Get("best.lend.no", q); return false; } if (!(q.best || q.married || q.relation >= 70 || Npcs.always) || q.relation < 45) { line = Lines.Get("best.lend.no", q); return false; } int amt = q.married ? 1500 : q.best ? 1000 : 300; q.debt = amt; q.lent = clock; q.reminded = 0; G.money += amt; Sfx.Play(Sfx.Cash, .7f); G.hud.Toast($"+${amt:N0}", GREEN); Npcs.Like(q, -2); line = Lines.Get("best.lend", q); return true; }
    public static bool PayBack(Person q, out string line) { if (q.debt <= 0 || G.money < q.debt) { line = Lines.Get("money.broke", q); return false; } G.money -= q.debt; Sfx.Play(Sfx.Cash, .6f); Npcs.Like(q, q.reminded > 0 ? 4 : 8); q.debt = 0; line = Lines.Get("best.back", q); return true; }
    // a friend who watches the street while you are inside: calls to the police take longer, and you hear it when they come
    public static Person lookout, watching; public static bool CanWatch(Person q) => q.best || q.relation >= 75 && q.nature != Nature.Shy || q.married && q.nature == Nature.Hot || Npcs.always;
    static void Look(float dt)
    {
        if (lookout != null && (lookout.dead || !Friends.crew.Contains(lookout))) lookout = null; var job = Robbery.job; lookT -= dt; if (lookT > 0) return; lookT = .5f;
        if (watching != null) { var w = watching; if (job == null || !w.Alive || w.ped.Down) { watching = null; if (w.Alive && !w.ped.Down && w.ped.mind != null) { w.ped.mind.waitHere = false; if (Friends.crew.Contains(w)) { Friends.Line(w.ped, "best.look.done", true); Npcs.Like(w, 3); } } return; } Robbery.Hasten(job.place, -.3f); copT -= .5f; if (copT <= 0) foreach (var p in Ped.all) if (p && p.cop && !p.Dead && !p.Alien && Flat(p.transform.position - job.place.pos).magnitude < 75) { copT = 22; G.hud.Say(w.First, Lines.Get("best.look.cops", w)); break; } return; }
        if (job == null) return; Person pick = lookout; if (pick == null) foreach (var q in Friends.crew) if (q.best && q.Alive) pick = q; if (pick == null || !pick.Alive || pick.ped.mind == null || pick.ped.st == Ped.State.Ride || pick.ped.mind.job != Job.Follow) return; watching = pick; copT = 6; pick.ped.mind.waitHere = true; Friends.Line(pick.ped, "best.look.go", true);
    }

    // ------------------------------------------------------------------ rivals
    public static Person Rival => Npcs.people.Find(q => q.rival && !q.dead && !q.enemy);
    public static Person MakeRival(Person love)
    {
        bool f = (love.likes & 2) != 0 && ((love.likes & 1) == 0 || Random.value < .5f); var r = Npcs.Roll(f); r.age = Mathf.Clamp(love.age + Random.Range(-5, 6), 21, 65); r.likes = love.female ? 2 : 1; r.rival = r.named = true; r.bond = love.id; r.relation = -20; Npcs.Know(r); r.textAt = Time.time + Random.Range(20f, 60f); r.nextAt = r.textAt + Random.Range(90f, 220f); Npcs.Card(r).hidden = true; return r;
    }
    static void Rivals()
    {
        var r = Rival; if (r == null) { rivalT -= 1.5f; if (rivalT > 0 || Npcs.always) return; rivalT = Random.Range(500f, 900f); if (Story.Running) return; foreach (var q in Npcs.people) if (Dear(q) && q.love >= 45 && !q.dead && q.argue == 0 && Random.value < .6f) { MakeRival(q); return; } return; }
        var l = Npcs.Get(r.bond); if (l == null || l.dead || !Dear(l)) { r.rival = false; return; }
        if (!r.told && Time.time > r.textAt) { r.told = true; var c = Npcs.Card(r); c.hidden = false; Text(r, "text.rival", l.First); Friends.Later(Random.Range(20f, 45f), () => { if (r.rival) Text(l, "text.rival.told", r.First); }); r.textAt = Time.time + Random.Range(160f, 280f); Contacts.Changed(); return; }
        if (r.told && Time.time > r.textAt && !l.married) { r.textAt = Time.time + Random.Range(160f, 280f); Npcs.Like(l, 0, -1); if (Random.value < .5f) Text(r, "text.rival", l.First); }
        bool calm = !Story.Running && G.wanted == 0 && !Aliens.Active && !G.busy && !G.menu && !Talk.Active && !G.hud.Talking && !Friends.kissing && Friends.date == null && Wedding.now == null && !G.player.InCar && Robbery.job == null; if (r.told && calm && Time.time > r.nextAt && Random.value < .2f) { if (!Show(r)) r.nextAt = Time.time + 30; }
    }
    // they come up to you, whatever gets in between (a crash they run from, a call you are on), for a minute and a half
    static Person visitor; static float visitT;
    public static bool Show(Person r)
    {
        if (r.Alive && (r.ped.Down || r.ped.st == Ped.State.Ride) || !Friends.Near(r, 18, 42)) return false; r.nextAt = Time.time + Random.Range(260f, 420f); visitor = r; visitT = 0; Walk(r); return true;
    }
    static void Walk(Person r) { var m = r.ped.Lead(); m.GoTo(G.PlayerPos, 2f, () => Face(r), 2.2f); m.onTick = () => { }; }      // onTick: somebody passing by, who goes on his way when the talk is over
    static void Visit(float dt)
    {
        var r = visitor; if (r == null) return; visitT += dt; if (!r.rival || r.dead || !r.Alive || visitT > 90 || G.player.InCar && visitT > 8 || Robbery.job != null || G.wanted >= 2) { visitor = null; if (r.Alive && r.ped.mind != null && (r.ped.mind.job == Job.Go || r.ped.mind.job == Job.Stand)) Npcs.Release(r.ped); return; }
        var p = r.ped; if (p.Down || Talk.ped == p || G.busy) return; var m = p.mind; if (m != null && m.job != Job.Go && m.job != Job.Stand && m.job != Job.Leave) return; if (m == null || m.job == Job.Leave) { Walk(r); return; }
        float d = Flat(p.transform.position - G.PlayerPos).magnitude; if (m.job == Job.Stand) { if (d > 4) Walk(r); else Face(r); return; } m.goal = G.PlayerPos; m.speed = d > 14 ? 3f : 1.9f; m.Late(G.PlayerPos, dt, 8);
    }
    static void Face(Person r)
    {
        var l = Npcs.Get(r.bond); if (!r.rival || l == null || !r.Alive) return; var m = r.ped.mind; if (G.player.InCar || G.hud.Talking || Talk.Active || G.menu || Friends.kissing) { if (m.job != Job.Stand) { m.Set(Job.Stand); m.span = 60; } return; } string n = l.First;
        if (Talk.Ask(r.ped, Lines.Get("rival.hello", r), new List<(string, Action)> { ("Back off. Now.", () => Answer(r, "back")), ($"Let {n} decide.", () => Answer(r, "heart")), ("Let's settle this.", () => Answer(r, "fight")), ("Let me buy you a drink. ($20)", () => Answer(r, "drink")) })) visitor = null; else if (m.job != Job.Stand) { m.Set(Job.Stand); m.span = 60; }
    }
    public static bool Answer(Person r, string how)
    {
        var l = Npcs.Get(r.bond); if (l == null) { r.rival = false; return true; } var n = r.nature; bool ok = false;
        if (how == "fight") { if (r.Alive) { var p = r.ped; Friends.Later(.25f, () => { if (p && !p.Dead) Npcs.Brawl(p); }); } return false; }
        if (how == "back") ok = Npcs.always || Random.value < .3f + G.kills * .01f + (Npcs.Drawn ? .3f : 0) + (n == Nature.Shy ? .3f : n == Nature.Hot || n == Nature.Proud ? -.2f : 0); else if (how == "heart") { ok = Npcs.always || l.love >= 55 && l.argue == 0; Npcs.Like(l, ok ? 2 : 0, ok ? 4 : -5); } else { if (G.money >= 20) { G.money -= 20; ok = Npcs.always || Random.value < (n == Nature.Friendly || n == Nature.Chill || n == Nature.Funny ? .75f : n == Nature.Shy || n == Nature.Romantic ? .5f : .2f); } if (ok) { r.rival = false; r.relation = 28; Npcs.Befriend(r); } }
        G.hud.Say(r.First, Lines.Get($"rival.{how}.{(ok ? "ok" : "no")}", r)); if (ok) Quit(r, how != "drink"); else r.nextAt = Time.time + Random.Range(200f, 320f); return ok;
    }
    static void Quit(Person r, bool text) { r.rival = false; r.nextAt = Time.time + 9999; var l = Npcs.Get(r.bond); if (l != null) { Npcs.Like(l, 2, 3); if (text) Friends.Later(Random.Range(20f, 40f), () => Text(r, "text.rival.quit", l.First)); } G.hud.Toast("ONE RIVAL LESS", PINK); Contacts.Changed(); }
    // knocked about: they have had enough
    public static void Beaten(Person r) { if (!r.rival) return; if (r.Alive) Friends.Line(r.ped, "rival.beaten", true); Quit(r, false); }
    public static void Killed(Person r) { if (!r.rival) return; r.rival = false; var l = Npcs.Get(r.bond); if (l == null || l.dead) return; Npcs.Like(l, -18, -20); Friends.Later(Random.Range(20f, 45f), () => { if (Dear(l)) Upset(l, 3); }); }
}
