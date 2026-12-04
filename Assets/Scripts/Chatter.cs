using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// What people around you say when nobody asks them: remarks, short conversations between two of them (standing face to face, or side by
// side while they walk), half of a telephone call, and what they make of you. Never more than two at a time, a line is not repeated until
// the others have been used, and it is quiet while you are in a menu, a conversation or a scene, and while anybody fights.
public static class Chatter
{
    class Conv { public Ped a, b; public string[] say; public int i, more; public float wait, age, hushed, till; public bool tel, walk, met; public Ped Speaker => b && i % 2 == 1 ? b : a; }
    class Card { public string id, tag; public string[] say; }
    static readonly List<Conv> live = new List<Conv>(); static readonly List<Ped> near = new List<Ped>(); static readonly HashSet<string> used = new HashSet<string>(); static readonly Dictionary<string, float> news = new Dictionary<string, float>(), cool = new Dictionary<string, float>(); static List<Card> singles, pairs, calls;
    static float next, reactT, fightT, dangerT, scanT, stillT, crouchT, airT, jumpT, hatT, areaT; static int jumps; static string hat, area = ""; static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public static bool off; public static int Said, Overlaps; public static string Last, LastKey; public static int Live => live.Count;      // off: nobody says anything (the automated tests of other parts)
    public static void Init() { foreach (var c in live) End(c); live.Clear(); news.Clear(); cool.Clear(); next = Time.time + 5; reactT = 0; jumps = 0; stillT = crouchT = airT = fightT = 0; hat = null; off = Gfx.testing; Said = Overlaps = 0; Last = LastKey = null; Bus.on -= OnBus; Bus.on += OnBus; }
    static void OnBus(string e, object a)
    {
        if (!G || !G.player) return; if (e == "robbed") { if (a is RobInfo r && r.kind != "mugging") news["rob"] = Time.time; } else if (e == "boom") { if (a is Vector3 v && (v - G.PlayerPos).sqrMagnitude < 260 * 260) news["boom"] = Time.time; } else if (e == "aliens.end") news["alien"] = Time.time; else if (e == "wedding") news["wed"] = Time.time;
    }

    // ------------------------------------------------------------------ when
    // in a home (or on its terrace), a store, a casino, a bank
    static bool indoors; static float doorT; static bool Inside => Homes.At != null || Room.At(G.PlayerPos) != null;
    public static bool Quiet => Hush; static bool Hush => off || !G.started || G.busy || G.menu || G.mapOpen || G.hud.Talking || Talk.Active || Friends.kissing || PhoneCall.Live || PhoneCam.On || G.rig.overrideOn || indoors || G.player.IsDown || G.wanted >= 2 || Aliens.Active || fightT > 0 || Robbery.job != null;
    public static void Tick(float dt)
    {
        if (G.wanted >= 2) news["cops"] = Time.time; Watch(dt); if (Hush) { for (int k = live.Count - 1; k >= 0; k--) End(live[k]); live.Clear(); next = Mathf.Max(next, Time.time + 3); return; }
        for (int k = live.Count - 1; k >= 0; k--) { var c = live[k]; if (Go(c, dt)) continue; live.RemoveAt(k); End(c); next = Mathf.Max(next, Time.time + Random.Range(4.5f, 9f)); }
        if (G.hud.Speaking) return; React(dt); if (Time.time < next || live.Count >= 2) return; next = Time.time + .8f; if (Start()) next = Time.time + Random.Range(7f, 14f);
    }
    // what the player is up to, and whether there is trouble
    static void Watch(float dt)
    {
        doorT -= dt; if (doorT <= 0 || !indoors && Homes.At != null) { doorT = .15f; indoors = Inside; } var pl = G.player; if (fightT > 0) fightT -= dt; if (G.hurtFlash > .05f || Time.time - pl.lastShot < 5) fightT = 7; dangerT -= dt; if (dangerT <= 0) { dangerT = .5f; foreach (var p in Ped.all) if (p && !p.Dead && p.mind != null && (p.mind.job == Job.Fight || p.mind.job == Job.Confront) && (p.transform.position - G.PlayerPos).sqrMagnitude < 40 * 40) { fightT = 6; break; } }
        stillT = !pl.InCar && pl.Speed < .25f ? stillT + dt : 0; crouchT = !pl.InCar && pl.crouching ? crouchT + dt : 0; if (jumpT > 0) { jumpT -= dt; if (jumpT <= 0) jumps = 0; } bool air = !pl.InCar && !pl.IsDown && !pl.Swimming && !pl.Grounded; if (air) airT += dt; else { if (airT > .2f && airT < 2) { jumps++; jumpT = 6; } airT = 0; }
        areaT -= dt; if (areaT <= 0) { areaT = 3; World.Location(G.PlayerPos, out area); } hatT -= dt; if (hatT > 0) return; hatT = 2.5f; hat = null; foreach (var r in pl.body.GetComponentsInChildren<Renderer>()) { if (!r.enabled) continue; string n = r.name; if (n.IndexOf("elmet") >= 0) hat = "helmet"; else if (hat == null && (n.IndexOf("Cap") >= 0 && n.IndexOf("Capsule") < 0 || n.IndexOf("Hat") >= 0)) hat = "cap"; }
    }

    // ------------------------------------------------------------------ what: a deck of cards, each one once
    static void Load()
    {
        if (singles != null) return; singles = new List<Card>(); pairs = new List<Card>(); calls = new List<Card>(); foreach (var k in Lines.Starting("say.")) { var row = Lines.Row(k); for (int i = 0; i < row.Length; i++) singles.Add(new Card { id = k + "#" + i, tag = k.Substring(4), say = new[] { row[i] } }); }
        foreach (var k in Lines.Starting("x.")) pairs.Add(new Card { id = k, tag = k.Substring(2, k.LastIndexOf('.') - 2), say = Lines.Row(k) }); foreach (var k in Lines.Starting("tel.")) calls.Add(new Card { id = k, tag = "", say = Lines.Row(k) });
    }
    public static int Lot { get { Load(); int n = 0; foreach (var d in new[] { singles, pairs, calls }) foreach (var c in d) n += c.say.Length; return n; } }
    static bool Fresh(string n) => news.TryGetValue(n, out float t) && Time.time - t < 300 && Time.time - t > 6;
    static bool Fits(string tag)
    {
        float h = G.timeOfDay; switch (tag)
        {
            case "heat": return h > 9.5f && h < 18.5f; case "morning": return h > 4.5f && h < 9.5f; case "evening": return h > 17 && h < 20.5f; case "night": return h > 20.5f || h < 4.5f;
            case "strip": return area == "The Strip"; case "downtown": return area == "Downtown"; case "arts": return area == "Arts District"; case "paradise": return area == "Paradise"; case "west": return area == "West Strip";
        }
        return !tag.StartsWith("news.") || Fresh(tag.Substring(5));
    }
    static float Weight(string tag) { switch (tag) { case "heat": case "morning": case "evening": case "night": case "strip": case "downtown": case "arts": case "paradise": case "west": return 1.7f; } return tag.StartsWith("news.") ? 6 : 1; }
    static string[] Draw(List<Card> deck)
    {
        Card pick = null; for (int round = 0; round < 2 && pick == null; round++) { float tot = 0; foreach (var c in deck) { if (used.Contains(c.id) || !Fits(c.tag)) continue; float w = Weight(c.tag); tot += w; if (Random.value * tot < w) pick = c; } if (pick == null) foreach (var c in deck) if (Fits(c.tag)) used.Remove(c.id); }
        if (pick == null) return null; used.Add(pick.id); LastKey = pick.id; return pick.say;
    }

    // ------------------------------------------------------------------ who
    static bool Taken(Ped p) { foreach (var c in live) if (c.a == p || c.b == p) return true; return false; }
    static void Collect(float lo, float hi)
    {
        near.Clear(); var pp = G.PlayerPos; foreach (var p in Ped.all) { if (!p || !p.Free || Time.time < p.chatAt || Taken(p)) continue; var v = p.transform.position - pp; if (Mathf.Abs(v.y) > 4) continue; v.y = 0; float d = v.magnitude; if (d < lo || d > hi || d > 7 && !G.NpcSees(p.transform.position)) continue; near.Add(p); }
    }
    static bool Start()
    {
        bool car = G.player.InCar; if (car && G.player.car.rb.linearVelocity.magnitude > 4) return false; Collect(3.2f, 16.5f); if (near.Count == 0) return false; Load(); float r = Random.value; if (near.Count > 1 && r < .62f && Pair()) return true; return r > .84f && Phone() || Single();
    }
    static bool Single() { var say = Draw(singles); if (say == null) return false; live.Add(new Conv { a = near[Random.Range(0, near.Count)], say = say }); return true; }
    static bool Phone() { var p = near[Random.Range(0, near.Count)]; if (p.st != Ped.State.Walk && p.st != Ped.State.Idle) return false; var say = Draw(calls); if (say == null) return false; live.Add(new Conv { a = p, say = say, tel = true, wait = 1.1f }); Pose(p, BodyPose.P.Call, 9); return true; }
    static bool Pair()
    {
        Ped a = null, b = null; float best = 1e9f; bool walk = false; for (int i = 0; i < near.Count; i++) for (int j = i + 1; j < near.Count; j++) { var p = near[i]; var q = near[j]; var v = q.transform.position - p.transform.position; if (Mathf.Abs(v.y) > .7f) continue; v.y = 0; float d = v.magnitude; bool w = p.SameWay(q); if (d > (w ? 4.5f : 6.5f)) continue; float s = d - (w ? 3 : 0) + Random.value * 2; if (s < best) { best = s; a = p; b = q; walk = w; } }
        return a && (walk || Ped.Open(a.transform.position, b.transform.position)) && Meet(a, b, walk);
    }
    // two people start a conversation (the automated test calls this too)
    public static bool Meet(Ped a, Ped b, bool walk)
    {
        Load(); if (live.Count >= 2) return false; var say = Draw(pairs); if (say == null) return false; if (Random.value < .5f) { var x = a; a = b; b = x; } var c = new Conv { a = a, b = b, say = say, walk = walk, met = walk, wait = .2f }; live.Add(c);
        if (walk) { a.chatMate = b; b.chatMate = a; } else { var m = a.Lead(); m.Set(Job.Chat); m.mate = b; m = b.Lead(); m.Set(Job.Chat); m.mate = a; } return true;
    }
    static void Pose(Ped p, BodyPose.P pose, float sec) => BodyPose.On(p.body).Set(pose, sec);

    // ------------------------------------------------------------------ saying it
    // how long a line takes: the recording if there is one, otherwise as long as it takes to read
    public static float Length(Ped p, string l) { var c = Options.Voices ? Voice.Find(PeopleLook.Female(p.body.variant) ? "f" : "m", l) : null; return c ? c.length / .93f : 1.1f + l.Length * .06f; }
    static float Speak(Ped p, string l) { Npcs.Bark(p, l); Said++; Last = l; return Length(p, l); }
    // carries on; false: it is over
    static bool Go(Conv c, float dt)
    {
        c.age += dt; if (!c.a || c.a.Dead || c.a.Down || !ReferenceEquals(c.b, null) && (!c.b || c.b.Dead || c.b.Down)) return false; float far = Flat(c.a.transform.position - G.PlayerPos).magnitude; if (far > 30 || far < 7 && Npcs.Drawn) return false; bool two = c.b;
        if (!two || c.walk) { if (!c.a.Free || two && !c.b.Free) return false; } else { if (c.a.mind == null || c.b.mind == null || c.a.mind.job != Job.Chat || c.b.mind.job != Job.Chat) return false; if (!c.met) { if (Flat(c.a.transform.position - c.b.transform.position).magnitude < 1.7f) { c.met = true; c.wait = .35f; } else return c.age < 7; } }
        if (c.walk && two) { c.b.Beside(c.a); c.a.chatEnd = c.b.chatEnd = Time.time + .5f; } c.wait -= dt; if (c.wait > 0) return true;
        if (c.i >= c.say.Length) { if (two && c.more < 2 && Random.value < .3f) { var s = Draw(pairs); if (s != null) { c.more++; c.say = s; c.i = 0; c.wait = Random.Range(1f, 2f); if (Random.value < .5f) { var x = c.a; c.a = c.b; c.b = x; } return true; } } if (two && !c.walk && Random.value < .5f) Pose(c.a, BodyPose.P.Wave, 1.1f); return false; }
        if (G.hud.Speaking) { c.wait = .4f; c.hushed += .4f; return c.hushed < 5; }      // somebody has something more important to say
        var p = c.Speaker; string l = c.say[c.i++]; if (Time.time < c.till - .05f) Overlaps++; p.noticeT = Mathf.Max(p.noticeT, Time.time + 2.5f); float t = Speak(p, l); c.till = Time.time + t; c.wait = t + (c.i >= c.say.Length ? .6f : c.tel ? Random.Range(1.4f, 2.6f) : Random.Range(.15f, .4f)); if (c.tel) Pose(p, BodyPose.P.Call, c.wait + .6f); else if (two || Random.value < .5f) Pose(p, BodyPose.P.Chat, Mathf.Min(t, 2.6f)); return true;
    }
    static void End(Conv c)
    {
        foreach (var p in new[] { c.a, c.b }) { if (!p) continue; p.chatAt = Time.time + Random.Range(26f, 60f); p.chatMate = null; if (p.Dead) continue; if (p.mind != null && p.mind.job == Job.Chat) Npcs.Release(p); else if (c.tel) { var bp = p.GetComponent<BodyPose>(); if (bp && bp.Now == BodyPose.P.Call && !(p.mind != null && p.mind.job == Job.Call)) bp.Set(BodyPose.P.None); } }
    }

    // ------------------------------------------------------------------ what they make of you
    static Ped Some(float lo, float hi)
    {
        Ped best = null; float bs = 1e9f; var pp = G.PlayerPos; foreach (var p in Ped.all) { if (!p || !p.Free || Time.time < p.chatAt || Time.time < p.noticeT || Taken(p)) continue; var v = p.transform.position - pp; if (Mathf.Abs(v.y) > 4) continue; v.y = 0; float d = v.magnitude; if (d < lo || d > hi || d + Random.value > bs || !Npcs.Sees(p, pp)) continue; bs = d + Random.value; best = p; } return best;
    }
    static bool You(Ped p, string key, float again, float chance = 1)
    {
        if (!p || cool.TryGetValue(key, out float t) && Time.time < t) return false; if (Random.value > chance) { cool[key] = Time.time + 1; return false; } cool[key] = Time.time + again * Random.Range(.85f, 1.4f); reactT = Time.time + Random.Range(2.5f, 4.5f); next = Mathf.Max(next, Time.time + 3); p.chatAt = Time.time + 14; p.noticeT = Mathf.Max(p.noticeT, Time.time + 3); Speak(p, Lines.Get(key)); LastKey = key; return true;
    }
    static void React(float dt)
    {
        scanT -= dt; if (scanT > 0) return; scanT = .2f; if (Time.time < reactT) return; var pl = G.player; var k = Keyboard.current; Ped p;
        if (pl.InCar)
        {
            var c = pl.car; float v = c.rb.linearVelocity.magnitude; if (v > 22) { if (p = Some(0, 11)) You(p, "you.fast", 5, .7f); return; } if (v > 9 || !(p = Some(1, 13))) return;
            if (c.tracked) You(p, "you.tank", 20); else if (c.rare && !c.fly) You(p, "you.roadster", 12, .6f); else if (c.burning || c.health < 40) You(p, "you.wreck", 18, .6f); else if (k != null && k.hKey.isPressed && v < 4) You(p, "you.horn", 9, .5f); else if (c.type == CarType.Sport) You(p, "you.car", 30, .25f); return;
        }
        if (Npcs.Bloody && (p = Some(1, 8)) && You(p, "you.bloody", 14, .4f) || Npcs.Drawn && !pl.Aiming && (p = Some(5.5f, 12)) && You(p, "you.gun", 10, .4f) || pl.Swimming && (p = Some(0, 18)) && You(p, "you.swim", 15, .5f)) return;
        if (jumps >= 3 && (p = Some(0, 9)) && You(p, "you.jump", 9)) { jumps = 0; return; } if (crouchT > 1.4f && (p = Some(0, 7)) && You(p, "you.crouch", 11, .6f) || pl.Speed > 4.6f && (p = Some(0, 2.7f)) && You(p, "you.run", 8, .5f)) return;
        if (stillT > 3) { p = Beside(out bool talk); if (p && You(p, talk ? "you.listen" : "you.near", 9)) { if (talk) foreach (var c in live) if (c.a == p || c.b == p) { c.till = Time.time + Length(p, Last); c.wait = Mathf.Max(c.wait, Length(p, Last) + .5f); } stillT = 0; return; } }
        if (Love.hand != null && (p = Some(1.5f, 6)) && p.who != Love.hand && You(p, "you.hands", 35, .3f) || hat != null && (p = Some(1, 6)) && You(p, "you." + hat, 55, .15f) || global::Phone.IsOpen && pl.Speed > 1 && (p = Some(0, 2.4f)) && You(p, "you.phone", 40, .4f)) return;
        var look = Dress(); if (look != null && (p = Some(1, 6)) && You(p, "you." + look, 70, .12f)) return;
    }
    // who you are standing next to for too long: people who talk to each other mind it most
    static Ped Beside(out bool talk)
    {
        talk = false; var pp = G.PlayerPos; foreach (var c in live) if (c.b && !c.walk && c.met && Time.time > c.till) { if (Flat(c.a.transform.position - pp).magnitude < 2.2f) { talk = true; return c.a; } if (Flat(c.b.transform.position - pp).magnitude < 2.2f) { talk = true; return c.b; } } var p = Some(.3f, 1.7f); return p && p.st == Ped.State.Idle ? p : null;
    }
    // the player's shirt: the more striking ones of the clothes shop
    static string Dress()
    {
        var s = G.player.outfit.shirt; bool Is(float r, float g, float b) => Mathf.Abs(s.r - r / 255f) + Mathf.Abs(s.g - g / 255f) + Mathf.Abs(s.b - b / 255f) < .07f; return Is(21, 21, 23) ? "suit" : Is(217, 165, 32) ? "gold" : Is(255, 63, 142) ? "pink" : Is(179, 18, 30) ? "red" : Is(55, 198, 192) ? "pool" : null;
    }
}

// Two people side by side on the sidewalk.
public partial class Ped
{
    internal float chatAt, chatEnd; internal Ped chatMate;
    internal bool SameWay(Ped o) => path >= 0 && path == o.path && dir == o.dir && st == State.Walk && o.st == State.Walk && Mathf.Abs(s - o.s) < 4.5f;
    internal void Beside(Ped o) { if (!SameWay(o)) return; speed = Mathf.Clamp(o.speed + (o.s - s) * dir * .6f, .7f, 2.05f); if (Mathf.Abs(lane - o.lane) < .8f) { bool left = o.lane > lane; lane = left ? -.45f : .45f; o.lane = -lane; } }
}
