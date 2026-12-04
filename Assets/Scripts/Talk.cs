using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

// Conversations, face to face. Who they are, what they think of you and what has happened decide what you can say and what comes back.
// Every topic can also be used from code: Talk.Start(ped); Talk.Do("compliment"); Talk.Break();
public static partial class Talk
{
    static Game G => Game.I; public static Ped ped; public static Person who; public static bool holdup; public static string Last, sub; public static bool Active => who != null; static int page; static bool ending, walker, caller, standoff, custom, quarrel; static Action after; static Vector3? mark; static Job backJob; static Action backDone; static float backSpan, lookT; static readonly Dictionary<string, (int n, float t)> used = new Dictionary<string, (int, float)>();
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; } public static Vector3? Mark => mark; public static bool Standoff => standoff;
    public static bool Quarrel => quarrel; public static void Reset() { who = null; ped = null; holdup = ending = custom = quarrel = false; after = null; used.Clear(); }

    // ------------------------------------------------------------------ beginning and end
    public static bool Start(Ped p)
    {
        if (Jobs.Greet(p)) return true; if (!Active && p && !G.player.InCar && !G.player.IsDown && !G.busy && (PartyPete.Talk(p) || Monkeys.Talk(p))) return true; if (Active || !p || p.Dead || p.Down || !p.Civilian || G.player.InCar || G.player.IsDown || G.busy || p.st == Ped.State.Ride) return false;
        if (p.st == Ped.State.Cross) { Npcs.Bark(p, "Let me get off the road first!"); return false; } if (p.st == Ped.State.Panic || p.st == Ped.State.Cower) { Npcs.Bark(p, Lines.Get("refuse")); return false; }
        var q = Npcs.Of(p); bool aim = Npcs.Drawn && G.player.Aiming; if (p.mind != null && p.mind.asleep) Life.Wake(p); if (Friends.kissing || p.mind != null && (p.mind.job == Job.Fight || p.mind.job == Job.Flee || p.mind.job == Job.Scene)) return false;
        // strangers do not stop for somebody half the police are after
        if (!q.Close && !q.enemy && !q.story && G.wanted >= 3 && !aim && p.mind == null) { Npcs.Bark(p, Lines.Get("greet.wanted3", q)); p.Panic(G.PlayerPos); return false; }
        Begin(p, q); standoff = backJob == Job.Confront; caller = backJob == Job.Call; quarrel = q.argue > 0 && Life.Dear(q) && !aim; holdup = (aim || backJob == Job.Hands) && !q.Close && !standoff && !caller && !q.story; if (holdup) p.mind.Pose.Set(BodyPose.P.Hands); q.talks++; if (q.talks > 1) Npcs.Know(q);
        Show(Opening(q)); return true;
    }
    // a conversation with its own answers (dates, favours): they stop and look at you, the answers do the rest
    public static bool Ask(Ped p, string line, List<(string label, Action act)> opts)
    {
        if (Active && ped == p) { custom = true; Last = line; Gesture(line); G.hud.Talk(Header(), line, opts, End); return true; } if (Active || !p || p.Dead || p.Down || G.player.InCar || G.busy || G.menu) return false; Begin(p, Npcs.Of(p)); custom = true; Last = line; Gesture(line); G.hud.Talk(Header(), line, opts, End); return true;
    }
    static void Begin(Ped p, Person q)
    {
        walker = p.mind == null || p.mind.onTick != null; var m = p.Lead(); backJob = walker ? Job.Leave : m.job; backDone = m.done; backSpan = m.span; m.Set(Job.Talk); who = q; ped = p; page = 0; sub = ""; ending = custom = standoff = caller = holdup = quarrel = false; after = null; mark = null; if (G.hud.Talking) G.hud.EndTalk(); lookT = 1.5f; G.player.Hold(.3f);
    }
    public static void Close() { if (!Active) return; if (G.hud.Talking) G.hud.EndTalk(); End(); }      // ends it the ordinary way: whatever was agreed happens
    public static void Break() { if (!Active) return; after = null; if (G.hud.Talking) G.hud.EndTalk(); End(); }
    static void End()
    {
        if (!Active) return; var p = ped; var a = after; bool gunpoint = holdup; after = null; who = null; ped = null; holdup = false;
        if (!p || p.Dead) return; var m = p.mind; if (m == null) { a?.Invoke(); return; } if (m.Pose.Now == BodyPose.P.Hands) m.Pose.Set(BodyPose.P.None);
        if (a != null) { a(); if (p && !p.Dead && p.mind != null && p.mind.job == Job.Talk && ped != p) Npcs.Release(p); return; } if (m.job != Job.Talk) return; if (gunpoint) { m.from = G.PlayerPos; m.Set(Job.Flee); m.span = 10; return; }
        if (standoff) { m.Fight(null, true); return; } if (caller) { m.Set(Job.Call); m.t = 3.2f; return; }
        if (walker || backJob == Job.Film || backJob == Job.Hands || backJob == Job.Chat || backJob == Job.Stand && backSpan < 900) { Npcs.Release(p); return; } m.Set(backJob); m.done = backDone; if (backJob == Job.Stand) m.span = backSpan;
    }
    public static void Tick(float dt)
    {
        if (!Active) return; var pl = G.player; if (!ped || ped.Dead || ped.Down || pl.IsDown || pl.InCar || G.busy || Flat(ped.transform.position - pl.transform.position).magnitude > (standoff ? 12 : 7) || G.hurtFlash > .4f || !G.hud.Talking) { Break(); return; }
        // face each other, the camera over your shoulder
        var v = Flat(ped.transform.position - pl.transform.position); pl.Hold(.25f); if (v.sqrMagnitude > .01f) { float y = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; pl.FaceTo(ped.transform.position, dt); if (lookT > 0) { lookT -= dt; G.rig.yaw = Mathf.LerpAngle(G.rig.yaw, y - 13, 1 - Mathf.Exp(-dt * 3.5f)); G.rig.pitch = Mathf.Lerp(G.rig.pitch, 7, 1 - Mathf.Exp(-dt * 3)); } }
        var k = Keyboard.current; if (k != null && k.escapeKey.wasPressedThisFrame) G.hud.EndTalk();
    }
    static void Gesture(string line) { if (ped && ped.mind != null && !holdup) ped.mind.Pose.Set(BodyPose.P.Chat, Mathf.Clamp(.9f + line.Length * .025f, 1, 3.4f)); }
    static string Header()
    {
        var q = who; if (!q.named && !q.known) return (q.female ? "Woman" : "Man") + $"   <size=19><color=#ffffffaa>{(q.age < 30 ? "twenties" : q.age < 40 ? "thirties" : q.age < 50 ? "forties" : q.age < 60 ? "fifties" : "sixties")}, {Npcs.MoodWord(q)}</color></size>";
        return q.name + $"   <size=19><color=#ffffffaa>{q.age}, {q.job}, {Npcs.Word(q)}, {Npcs.MoodWord(q)}  ·  {Npcs.Standing(q)}</color></size>";
    }

    // ------------------------------------------------------------------ the page of answers
    static void Show(string line)
    {
        Last = line; Gesture(line); var all = Options(); var o = new List<(string, Action)>(); if (all.Count <= 4) o = all; else { int pages = (all.Count + 2) / 3; page = (page + pages) % pages; for (int i = page * 3; i < all.Count && i < page * 3 + 3; i++) o.Add(all[i]); o.Add(("<color=#ffd27a>More ...</color>", () => { page++; Show(Last); })); }
        G.hud.Talk(Header(), line, o, End);
    }
    // what can be said right now (the automated test reads this too)
    public static List<string> Topics() { var l = new List<string>(); if (Active && !custom) foreach (var (_, t) in Choices()) l.Add(t); return l; }
    static List<(string, Action)> Options()
    {
        var o = new List<(string, Action)>(); foreach (var (label, topic) in Choices()) { string t = topic; o.Add((label, () => Choose(t))); } return o;
    }
    static readonly string[] NICE = { "I like your style.", "You have a great smile.", "You look like somebody worth knowing.", "That color suits you.", "You've got a good laugh.", "You seem like good company." }, WARM = { "Has anyone told you your eyes light up?", "I could get lost talking to you.", "The neon looks dull next to you.", "Are you always this charming?", "I hope this isn't the last time I see you." };
    static List<(string label, string topic)> Choices()
    {
        var q = who; var o = new List<(string, string)>(); void A(string l, string t) => o.Add((l, t)); int seed = q.talks + (q.name.Length);
        if (sub == "give") { if (G.money >= 20) A("Here's $20", "give20"); if (G.money >= 100) A("Here's $100", "give100"); foreach (var id in Life.GIFTS) { int have = Goods.Count(id), cost = Cost(id); if (have > 0) A(NAMES[System.Array.IndexOf(Life.GIFTS, id)] + (have > 1 ? $" (you have {have})" : " (you have one)"), "gift." + id); else if (cost > 0 && G.money >= cost) A(NAMES[System.Array.IndexOf(Life.GIFTS, id)] + $" (${cost})", "gift." + id); } A("Never mind", "back"); return o; }
        if (sub == "do") { Fun((l, t) => A(l, t)); return o; }
        if (sub == "date") { foreach (var (kind, label) in Date.KINDS) if (Date.Offered(kind)) A(label, "date." + kind); A("Never mind", "back"); return o; }
        if (sub == "nice") { A("Their looks", "nice.look"); A("Their kind heart", "nice.heart"); A("Their work", "nice.work"); A("Their spirit", "nice.fun"); A("Never mind", "back"); return o; }
        if (sub == "love") { A("Hug", "hug"); A("Kiss", "kiss"); if (q.partner || q.dating && q.love >= 50) A("A long kiss", "longkiss"); A("Dance with me", "dance"); A(Love.hand == q ? "Let go of their hand" : "Take their hand", "hold"); A("I love you.", "iloveyou"); A("Never mind", "back"); return o; }
        if (sub == "us") { if (q.dating && !q.partner && q.dates >= 2) A("Be my " + (q.female ? "girlfriend" : "boyfriend") + "?", "steady"); if (q.partner && !q.home) A("Move in with me.", "movein"); if (q.partner && !q.engaged && !q.married) A(Goods.Has("ring") ? "Get down on one knee" : "Will you marry me?", "propose"); if (q.engaged && Wedding.now == null) A("Let's get married today.", "wedding"); A(q.married ? "I want a divorce." : "I think we should break up.", "breakup"); A("Never mind", "back"); return o; }
        if (sub == "favor") { if (q.relation >= 60 && q.friend || q.best) A("I need your help in a fight", "help"); if (Life.CanWatch(q) && Life.lookout != q) A("Be my lookout", "look"); if (q.debt > 0) { if (G.money >= q.debt) A($"Here's the ${q.debt} I owe you", "payback"); } else if (q.relation >= 45) A("Can you lend me some money?", "lend"); if (G.health < 99 && (q.home || q.married || q.best || q.job == "nurse")) A("Can you patch me up?", "heal"); A("Never mind", "back"); return o; }
        if (quarrel) { A("I'm sorry. You're right.", "argue.sorry"); A("Let me explain.", "argue.explain"); if (Npcs.Into(q)) A("Come here.", "argue.hug"); foreach (var id in Life.GIFTS) if (Goods.Has(id)) { A("I brought you something. (" + id + ")", "argue.gift." + id); break; } A("You're overreacting.", "argue.angry"); A("Not now.", "bye"); return o; }
        if (caller) { A(Npcs.Drawn ? "Put the phone down. Now." : "Put that phone down!", "stopcall"); A("Please, let me explain.", "begcall"); if (G.money >= 50) A("Here's $50. You saw nothing.", "bribe"); A("Forget it.", "bye"); return o; }
        if (holdup) { A("Your money. Now!", "rob"); A("Get out of here!", "threat"); A("Sorry. Wrong person.", "sorry"); return o; }
        if (standoff) { A("I'm sorry. Really.", "sorry"); int pr = Price(q); if (G.money >= pr) A($"Take ${pr} and let's forget it.", "pay"); A(Npcs.Drawn ? "Back off, or I shoot." : "You don't want this fight.", "scare"); A("Bring it on.", "fightme"); return o; }
        if (mark.HasValue) A("Mark it on my map", "mark"); bool crew = Friends.crew.Contains(q), into = Npcs.Into(q);
        if (crew) { A(ped.mind.waitHere ? "Come with me" : "Wait here", ped.mind.waitHere ? "come" : "wait"); }
        bool dear = Life.Dear(q), known = q.talks > 1 || q.named; if (q.Close) A("How was your day?", "day"); else A(known ? "How are you doing?" : "Hi, how's it going?", "greet"); if (into && (dear || q.love >= 20)) A("A moment for two ...", "love"); else if (q.friend || q.relation >= 40) A("Hug", "hug"); if (into && (q.love >= 18 || q.dating || q.partner)) A(q.dating || q.partner ? "Let's go on a date ..." : "Would you go out with me?", "askout");
        if (!crew && (q.friend || q.relation >= 25)) A("Come hang out with me", "hang"); if (q.named) A("Pay a compliment ...", "nice"); else A(NICE[Mathf.Abs(seed) % NICE.Length], "compliment"); A("Tell a joke", "joke"); if (!standoff && !holdup) A("Do something ...", "do"); A(WARM[Mathf.Abs(seed) % WARM.Length], "flirt"); A("I've got something for you ...", "give"); A("Heard anything interesting?", "ask"); if (!q.number && !q.story) A("Can I have your number?", "number");
        if (q.Close && !q.story || q.debt > 0) A("I need a favor ...", "favor"); if (q.partner || q.dating) A("About us ...", "us"); if (crew) A("Let's split up", "split");
        if (q.relation < 0 || q.hits > 0 || q.robs > 0 || q.enemy) { A("I'm sorry about before", "sorry"); } if (q.enemy && G.money >= Price(q)) A($"Take ${Price(q)} and let's forget it", "pay"); A("Insult them", "insult"); A(Npcs.Drawn && !q.Close && !q.story ? "Your money, or else" : "Get lost, or else", Npcs.Drawn && !q.Close && !q.story ? "rob" : "threat"); A("Bye", "bye"); return o;
    }
    static readonly string[] PLANS = { "plan.work", "plan.free", "plan.family", "plan.gym", "plan.friends", "plan.none", "plan.none" };
    static readonly string[] NAMES = { "Flowers", "Chocolates", "Show tickets", "A watch", "Perfume", "A teddy bear" };
    // what can be had at the next corner if you do not carry it; the rest comes from the shops
    static int Cost(string id) => id == "flowers" ? 30 : id == "chocolate" ? 15 : 0;
    static int Price(Person q) => 150 + 100 * q.wave + (q.avenger ? 400 : 0) + q.robs * 80;
    static void Choose(string topic)
    {
        // what you say comes first, then how they take it
        string say = topic == "joke" ? "joke.tell" : topic == "insult" ? "insult.say" : topic.StartsWith("nice.") ? "me." + topic : topic == "iloveyou" ? "me.love" : topic == "movein" ? "me.movein" : topic == "argue.sorry" ? "me.sorry" : null; if (say != null) { string mine = Lines.Get(say); G.hud.Talk("You", mine, new List<(string, Action)> { ("...", () => Finish(Do(topic))) }, End); return; }
        Finish(Do(topic));
    }
    static void Finish(string line)
    {
        if (!Active) return; if (ending) { string n = who.named || who.known ? who.name : who.female ? "Woman" : "Man"; Gesture(line ?? ""); if (!string.IsNullOrEmpty(line)) G.hud.Say(n, line); if (G.hud.Talking) G.hud.EndTalk(); else End(); } else { if (sub == "") page = 0; Show(line); }
    }

    // ------------------------------------------------------------------ what comes back
    static int Uses(Person q, string topic) { string k = q.id + topic; int n = used.TryGetValue(k, out var u) && Time.time - u.t < 200 ? u.n : 0; used[k] = (n + 1, Time.time); return n; }
    static string Opening(Person q)
    {
        if (caller) return Lines.Get("bark.call", q); if (holdup) return Lines.Get("bark.hands", q); if (standoff) return Lines.Get("foe.offer", q); if (Aliens.Active) return Lines.Get("greet.aliens", q); if (q.enemy) return Lines.Get("greet.enemy", q);
        if (q.robs > 0 && q.relation < 5) return Lines.Get("greet.robbed", q); if (q.hits > 0 && q.relation < 0) return Lines.Get("greet.hurt", q); if (quarrel) return Lines.Get("argue." + q.argue, q); if (q.relation < -12) return Lines.Get("greet.angry", q); if (q.married && Random.value < .5f) return Lines.Get("greet.partner.wed", q); if (q.partner || q.dating) return Lines.Get("greet.partner", q); if (q.best && Random.value < .6f) return Lines.Get("greet.best", q); if (q.favors > 0 && q.friend && Random.value < .3f) return Lines.Get("greet.saved", q); if (q.friend) return Lines.Get("greet.friend", q);
        if (G.wanted > 0 && Random.value < .75f) return Lines.Get("greet.wanted", q); if (Npcs.Drawn && Random.value < .8f) return Lines.Get("greet.gun", q); if (Npcs.Bloody && Random.value < .7f) return Lines.Get("greet.bloody", q); if (q.known && q.named && q.talks > 1) return Lines.Get("greet.acq", q); if (q.mood < -12 && Random.value < .5f) return Lines.Get("greet.grumpy", q); return Lines.Get("greet." + Npcs.Key(q), q);
    }
    static string Small(Person q)
    {
        float h = G.timeOfDay, r = Random.value; World.Location(G.PlayerPos, out var d); if (r < .34f) return Lines.Get("how", q); if (r < .54f) return Lines.Get(h < 5 || h > 20.5f ? "time.night" : h < 10.5f ? "time.morning" : h < 17 ? "time.day" : "time.evening", q); if (r < .78f) return Lines.Get(d == "The Strip" ? "place.strip" : d == "Downtown" ? "place.downtown" : d == "Arts District" ? "place.arts" : d == "Paradise" ? "place.paradise" : d == "West Strip" ? "place.west" : "place.outside", q); return Lines.Get("job", q);
    }
    static int R(float v) => Mathf.RoundToInt(v);
    static void Leave() { ending = true; var p = ped; after = () => { if (p && p.mind != null) { p.mind.Set(Job.Leave); } }; }
    static void Run() { ending = true; var p = ped; after = () => { if (p && p.mind != null) { p.mind.from = G.PlayerPos; p.mind.Set(Job.Flee); p.mind.span = 10; } }; }
    static void Swing() { ending = true; var p = ped; after = () => { if (p && !p.Dead) Npcs.Brawl(p); }; }
    // Does it and returns the answer.
    public static string Do(string topic)
    {
        if (!Active) return null; var q = who; ending = false; string line = Reply(topic, q); if (Active && !ending && q.relation >= 40 && !q.number && !q.enemy && !q.story && !q.rival && topic != "insult" && topic != "threat") { Npcs.Befriend(q); line = Lines.Get("number.offer", q); } Last = line; return line;
    }
    static string Reply(string topic, Person q)
    {
        int n = Uses(q, topic); float k = n == 0 ? 1 : n == 1 ? .5f : 0; bool into = Npcs.Into(q), sure = Npcs.always; var N = q.nature; sub = ""; if (topic != "mark" && topic != "ask") mark = null;
        switch (topic)
        {
            case "back": return Last;
            case "mark": if (mark.HasValue) { Gps.Set(mark.Value); G.hud.Toast("MARKED ON YOUR MAP", Gps.COL); } mark = null; return Last;
            case "greet":
                if (!q.named) { q.named = true; Npcs.Like(q, N == Nature.Friendly ? 5 : N == Nature.Grumpy ? 1 : 3); return Lines.Get("name", q) + " " + Small(q); }
                if (n >= 3) { Npcs.Like(q, -1); return Lines.Get("repeat", q); } Npcs.Like(q, R((N == Nature.Friendly ? 4 : N == Nature.Shy || N == Nature.Grumpy ? 2 : 3) * k)); return Small(q);
            case "day":
                { if (q.asked) return n == 1 || q.plan >= PLANS.Length ? Small(q) : Lines.Get(PLANS[q.plan], q); q.asked = true; q.saw = Life.clock; Npcs.Like(q, N == Nature.Friendly || N == Nature.Romantic ? 4 : 2, Life.Dear(q) ? 2 : 0); bool bad = q.mood < -8; if (bad) q.mood += 8; return Lines.Get(bad ? "day.bad" : q.mood > 7 ? "day.good" : "day.ok", q); }
            case "love": case "us": case "favor": case "nice": sub = topic; return Last;
            case "nice.look": case "nice.heart": case "nice.work": case "nice.fun": return Praise(q, topic.Substring(5), n, into);
            case "hug":
                { if (q.argue > 0 || !(q.Close || q.relation >= 40 || into && q.love >= 15)) { Npcs.Like(q, -1); return Lines.Get("kiss.hug.no", q); } if (n >= 5) return Lines.Get("repeat", q); ending = true; var p = ped; after = () => Love.Hug(p); Life.Nice(q); return ""; }
            case "dance":
                { if (!into || !(Life.Dear(q) || q.love >= 30)) { Npcs.Like(q, 0, -1); return Lines.Get("kiss.no", q); } if (n >= 3) return Lines.Get("repeat", q); ending = true; var p = ped; after = () => Love.Dance(p); Life.Nice(q); return ""; }
            case "hold":
                { ending = true; if (Love.hand == q) { after = () => { var p2 = q.ped; if (p2 && p2.mind != null && p2.mind.job == Job.Talk) p2.mind.Set(Job.Follow); Love.LetGo(q, null); }; return Lines.Get("kiss.hold.end", q); } if (!into || !(Life.Dear(q) || q.love >= 30)) { ending = false; Npcs.Like(q, 0, -1); return Lines.Get("kiss.no", q); } after = () => Love.Hands(q); Life.Nice(q); if (n == 0) Npcs.Like(q, 1, 2); return Lines.Get("kiss.hold", q); }
            case "longkiss":
                { if (!into || !(q.partner || q.dating && q.love >= 50)) { q.rejected++; Npcs.Like(q, -2, -2); return Lines.Get("kiss.no", q); } if (n >= 3) return Lines.Get("repeat", q); ending = true; var p = ped; after = () => Love.Kiss(p, null, true); Life.Nice(q); return ""; }
            case "iloveyou": if (!into || q.love < 22) { Npcs.Like(q, -1, -1); return Lines.Get(into ? "kiss.early" : "flirt.no", q); } if (n >= 3) return Lines.Get("repeat", q); { bool back = q.love >= 50 && (q.partner || q.dating); Npcs.Like(q, n == 0 ? 2 : 0, n == 0 ? back ? 5 : 2 : 0); Life.Nice(q); return Lines.Get(back ? "flirt.love" : "flirt.love.soon", q); }
            case "movein": if (!Life.HasHome) return Lines.Get("steady.home.none", q); if (!q.partner || !sure && (q.love < 60 || q.argue > 0)) { Npcs.Like(q, 0, -1); return Lines.Get("steady.home.no", q); } Life.MoveIn(q); return Lines.Get("steady.home.yes", q);
            case "propose": if (q.engaged || q.married) return Lines.Get("flirt.partner", q); if (!Goods.Has("ring")) return Lines.Get("steady.propose.ring", q); { ending = true; var p = ped; after = () => Love.Propose(p); return ""; }
            case "wedding": if (!q.engaged || Wedding.now != null) return Last; if (Friends.date != null || !Wedding.Site(out _)) return Lines.Get("call.busy", q); ending = true; after = () => Wedding.Plan(q); return Lines.Get("steady.wed.plan", q);
            case "argue.sorry": case "argue.explain": case "argue.hug":
                { bool good = Life.Reason(q, topic.Substring(6), 0, out string l); if (!good) { if (q.tries >= 4) { Leave(); return Lines.Get("argue.angry", q); } return l; } quarrel = false; Life.MakeUp(q); if (into) { ending = true; var p = ped; after = () => Love.Hug(p, null, "argue.made"); } return l; }
            case "argue.angry": if (Life.Worse(q)) { Leave(); } return Lines.Get("argue.angry", q);
            case "look": if (!Life.CanWatch(q)) return Lines.Get("best.look.no", q); ending = true; after = () => { Friends.Join(q); Life.lookout = q; }; return Lines.Get("best.look.yes", q);
            case "lend": { Life.Lend(q, out string l); return l; }
            case "payback": { Life.PayBack(q, out string l); return l; }
            case "heal": { if (Life.Heal(q, out string l)) Npcs.Pose(ped, BodyPose.P.Give, 1.2f); return l; }
            case "ask": if (q.relation < -12) return Lines.Get("rumour.none", q); Npcs.Like(q, R(2 * k)); return Rumour(q);
            case "compliment":
                if (q.relation < -20) return Lines.Get("sorry.no", q); if (n >= 3) { Npcs.Like(q, -2); return Lines.Get("repeat", q); } Npcs.Like(q, R((N == Nature.Friendly || N == Nature.Romantic ? 6 : N == Nature.Proud ? 7 : N == Nature.Hot || N == Nature.Shy ? 4 : N == Nature.Grumpy ? 3 : 5) * k), into && n == 0 ? N == Nature.Romantic ? 3 : 2 : 0); return Lines.Get("compliment." + Npcs.Key(q), q);
            case "joke":
                { if (n >= 3) { Npcs.Like(q, -2); return Lines.Get("joke.old", q); } float ch = N == Nature.Funny ? .9f : N == Nature.Friendly ? .82f : N == Nature.Chill ? .76f : N == Nature.Romantic ? .68f : N == Nature.Shy ? .62f : N == Nature.Hot ? .55f : N == Nature.Proud ? .48f : .36f; ch += q.relation * .003f + q.mood * .006f; bool good = sure || Random.value < ch; Npcs.Like(q, good ? R(6 * (n < 2 ? 1 : .5f)) : -2, good && into && q.love > 10 ? 1 : 0); return Lines.Get(!good ? "joke.bad" : N == Nature.Proud ? "joke.proud" : N == Nature.Grumpy ? "joke.grumpy" : "joke.good", q); }
            case "flirt": return Flirt(q, n, into, sure);
            case "do": sub = "do"; return "Like what?";
            case string fun when fun.StartsWith("fun."): return DoFun(fun.Substring(4), q, n);
            case "give": sub = "give"; return q.Close ? "For me? What is it?" : "Oh? What is it?";
            case "give20": case "give100":
                {
                    int amt = topic == "give20" ? 20 : 100; if (G.money < amt) return Lines.Get("money.broke", q); G.money -= amt; Sfx.Play(Sfx.Cash, .6f); Npcs.Pose(G.player, BodyPose.P.Give, 1.2f); q.gifts++; bool odd = !q.known && q.relation < 10 && amt < 100; Npcs.Like(q, R((amt >= 100 ? 10 : N == Nature.Proud ? 2 : odd ? 3 : 5) * (n < 2 ? 1 : .4f))); return Lines.Get(amt >= 100 ? "money.big" : N == Nature.Proud ? "money.proud" : odd && Random.value < .5f ? "money.odd" : "money.thanks", q);
                }
            case "gift.flowers": case "gift.chocolate": case "gift.tickets": case "gift.watch": case "gift.perfume": case "gift.teddy": return Gift(q, topic.Substring(5), n, into);
            case "argue.gift.flowers": case "argue.gift.chocolate": case "argue.gift.tickets": case "argue.gift.watch": case "argue.gift.perfume": case "argue.gift.teddy":
                { string id = topic.Substring(11); if (!Goods.Has(id)) return Lines.Get("argue.sorry.no", q); int like = Life.Liking(q, id); Gift(q, id, 0, into); if (like < 0 && !sure && Random.value < .6f) { q.tries++; return Lines.Get("gift.meh", q); } quarrel = false; Life.MakeUp(q); ending = true; var p = ped; after = () => Love.Hug(p, null, "argue.made"); return Lines.Get("argue.gift", q); }
            case "number":
                if (q.number) return Lines.Get("number.has", q); if (q.relation < -5) { Npcs.Like(q, -1); return Lines.Get("number.no", q); } if (sure && q.relation >= 20 || q.relation >= 40 || into && q.love >= 20 && q.relation >= 18 || q.relation >= 30 && (N == Nature.Friendly || N == Nature.Chill || N == Nature.Funny) && n < 2) { Npcs.Befriend(q); if (q.relation < 40) Npcs.Like(q, 4); return Lines.Get("number.yes", q); } if (n > 0) Npcs.Like(q, -2); return Lines.Get("number.no", q);
            case "hang": if (q.relation < 25 && !q.friend) return Lines.Get("hang.no", q); if (Friends.Company >= 3) return "You've got enough company already."; ending = true; { var p = ped; after = () => Friends.Join(q); } return Lines.Get("hang.join", q);
            case "wait": ending = true; { var m = ped.mind; after = () => { m.waitHere = true; m.Set(Job.Follow); }; } return Lines.Get("hang.wait", q);
            case "come": ending = true; { var m = ped.mind; after = () => { m.waitHere = false; m.Set(Job.Follow); }; } return Lines.Get("hang.back", q);
            case "split": ending = true; after = () => Friends.Dismiss(q, null); return Lines.Get("hang.bye", q);
            case "help": if (!Friends.CanHelp(q)) return Lines.Get("help.no", q); ending = true; after = () => Friends.Help(q, false); return Lines.Get("hang.fight", q);
            case "askout":
                if (q.enemy || q.relation < -8) { Npcs.Like(q, -2); return Lines.Get("ask.angry", q); } if (!into) { q.rejected++; if (q.rejected >= 3) { Npcs.Like(q, -7, -8); Leave(); return Lines.Get("flirt.pushy", q); } Npcs.Like(q, q.rejected > 1 ? -4 : -1); return Lines.Get("ask.orient", q); } if (Friends.date != null) return Lines.Get("ask.busy", q); if (q.ex && q.love < 45) { Npcs.Like(q, -1); return Lines.Get("ex", q); }
                if (q.dating || q.partner || q.love >= 30 && q.relation >= 20) { sub = "date"; return Lines.Get("ask.yes", q) + " " + Lines.Get("ask.where", q); } q.rejected++; if (q.rejected >= 3) { Npcs.Like(q, -6, -6); return Lines.Get("flirt.pushy", q); } Npcs.Like(q, 0, -2); return Lines.Get("ask.no", q);
            case "date.casino": case "date.market": case "date.lake": case "date.drive": case "date.dinner": case "date.show": case "date.fountain": case "date.wheel": case "date.hills": case "date.range": { string kind = topic.Substring(5); if (!Friends.Plan(q, kind)) return Lines.Get("ask.no", q); ending = true; var p = ped; after = () => { if (p && p.mind != null && !Friends.crew.Contains(q)) p.mind.Set(Job.Leave); }; return Lines.Get("date.wait", q); }
            case "kiss":
                if (!into) { q.rejected++; Npcs.Like(q, -6, -4); return Lines.Get(q.rejected > 1 ? "flirt.pushy" : "flirt.no", q); } if (q.partner || q.dating && q.love >= 35 || q.love >= 55) { if (n >= 4) return Lines.Get("repeat", q); ending = true; var p = ped; after = () => Friends.Kiss(p, null); return ""; } q.rejected++; Npcs.Like(q, -3, -3); return Lines.Get(q.dating ? "kiss.no" : "kiss.early", q);
            case "steady": if (q.love >= 60 && q.dates >= 2) { Friends.Steady(q); return Lines.Get("steady.yes", q); } Npcs.Like(q, 0, -1); return Lines.Get("steady.no", q);
            case "breakup": { bool hot = N == Nature.Hot || N == Nature.Proud; string l = Friends.BreakUp(q, false); Leave(); return l; }
            case "sorry":
                {
                    if (q.relation >= 0 && q.hits == 0 && q.robs == 0 && !q.enemy) { if (holdup) { Run(); Npcs.Like(q, -8); return Lines.Get("threat.scared", q); } return Lines.Get("sorry.what", q); }
                    float ch = .55f + q.relation * .003f + (N == Nature.Chill ? .2f : N == Nature.Friendly ? .15f : N == Nature.Proud || N == Nature.Hot ? -.15f : 0) - q.hits * .05f - q.robs * .08f - (q.avenger ? .35f : 0) - n * .2f + q.scared * .1f; if (sure) ch = 1;
                    if (Random.value < ch) { q.hits = q.robs = q.insults = 0; if (q.enemy) { var p = ped; Friends.Peace(q); ending = true; after = () => { if (p && p.mind != null) { p.foe = false; p.mind.Set(Job.Leave); } }; return Lines.Get("sorry.ok", q); } Npcs.Like(q, q.relation < 0 ? Mathf.Min(16, 4 - q.relation) : 3); return Lines.Get("sorry.ok", q); }
                    Npcs.Like(q, 1); if (standoff) { ending = true; after = null; } return Lines.Get("sorry.no", q);
                }
            case "pay":
                {
                    int pr = Price(q); if (G.money < pr) return Lines.Get("pay.no", q); bool ok = sure || Random.value < (N == Nature.Proud ? .45f : q.avenger ? .5f : .85f); if (!ok) { if (standoff) ending = true; return Lines.Get("pay.no", q); } G.money -= pr; Sfx.Play(Sfx.Cash, .7f); { var p = ped; Friends.Peace(q); ending = true; after = () => { if (p && p.mind != null) { p.foe = false; p.mind.Set(Job.Leave); } }; } return Lines.Get("pay.ok", q, null, "$" + pr);
                }
            case "scare":
                {
                    bool gun = Npcs.Drawn, they = ped.gun != Gun.Fists && ped.armed; float ch = (gun ? .5f : .18f) + (they ? -.15f : .25f) + (N == Nature.Shy ? .25f : N == Nature.Hot ? -.2f : N == Nature.Proud ? -.12f : 0) - (q.avenger ? .25f : 0) + G.kills * .01f; if (sure || Random.value < ch) { var p = ped; Friends.ScaredOff(q); ending = true; after = () => { if (p && p.mind != null) { p.foe = false; p.Holster(); p.mind.from = G.PlayerPos; p.mind.Set(Job.Flee); p.mind.span = 12; } }; return Lines.Get("scare.ok", q); }
                    ending = true; return Lines.Get("scare.no", q);
                }
            case "fightme": ending = true; { var p = ped; after = () => { if (p && p.mind != null) p.mind.Fight(null, true); }; } return Lines.Get("insult.fight", q);
            case "insult":
                {
                    q.insults++; bool hot = N == Nature.Hot, proud = N == Nature.Proud; if (q.Close) { Npcs.Like(q, -9, -6); return Lines.Get("insult.friend", q); } Npcs.Like(q, N == Nature.Chill ? -7 : N == Nature.Funny ? -6 : hot ? -20 : proud ? -18 : -13, -6); string l = Lines.Get("insult." + Npcs.Key(q), q);
                    if (!Npcs.Drawn && Random.value < (hot ? .5f : proud ? .2f : N == Nature.Grumpy ? .12f : .03f)) { Npcs.Know(q); Swing(); if (Random.value < .3f) Friends.Grudge(q, 0); return Lines.Get("insult.fight", q); } if (q.insults >= 2 && Random.value < (hot || proud ? .4f : .15f)) Friends.Grudge(q, 0); if (q.relation < -18 || N == Nature.Shy) Leave(); return l;
                }
            case "threat":
                {
                    if (q.Close) { Npcs.Like(q, -20, -20); return Lines.Get("threat.friend", q); } Npcs.Like(q, -18, -12); bool gun = Npcs.Drawn; float ch = (gun ? .85f : .5f) + (N == Nature.Shy ? .3f : N == Nature.Hot ? -.4f : N == Nature.Proud ? -.25f : 0); if (Random.value < ch) { Run(); return Lines.Get("threat.scared", q); } if (N == Nature.Hot && !gun) { Swing(); return Lines.Get("insult.fight", q); } Leave(); if (Random.value < .2f) Friends.Grudge(q, 0); return Lines.Get("threat.defy", q);
                }
            case "rob": return Rob(q);
            case "stopcall": if (Npcs.Drawn || sure || Random.value < (N == Nature.Shy ? .85f : N == Nature.Hot || N == Nature.Proud ? .25f : .55f)) { Npcs.Like(q, -10); caller = false; Run(); return Lines.Get("bark.callstop", q); } return Lines.Get("threat.defy", q);
            case "begcall": if (sure || Random.value < .3f + (N == Nature.Friendly || N == Nature.Chill ? .3f : N == Nature.Grumpy || N == Nature.Proud ? -.12f : .1f) + q.relation * .005f) { caller = false; Leave(); return "Okay... okay. I didn't see anything. Just go."; } ending = true; return Lines.Get("sorry.no", q);
            case "bribe": if (G.money < 50) return Lines.Get("money.broke", q); if (sure || Random.value < (N == Nature.Proud ? .35f : .85f)) { G.money -= 50; Sfx.Play(Sfx.Cash, .6f); caller = false; Leave(); return Lines.Get("money.odd", q); } return Lines.Get("pay.no", q);
            default: ending = true; return Lines.Get(q.enemy ? "bye.enemy" : q.relation < -10 ? "bye.cold" : q.partner || q.dating ? "bye.partner" : q.friend ? "bye.friend" : "bye", q);
        }
    }
    static string Flirt(Person q, int n, bool into, bool sure)
    {
        if (q.enemy || q.relation < -8) { q.rejected++; Npcs.Like(q, -3, -3); return Lines.Get("flirt.angry", q); }
        if (!into) { q.rejected++; if (q.rejected >= 3) { Npcs.Like(q, -9, -8); Leave(); return Lines.Get("flirt.pushy", q); } Npcs.Like(q, q.rejected > 1 ? -5 : -1, -2); return Lines.Get(q.rejected > 1 ? "flirt.pushy" : "flirt.no", q); }
        if (q.ex && q.love < 35 && q.rejected++ < 3) return Lines.Get("ex", q); Friends.Jealous(q, ped, .4f); if (Life.Dear(q)) Life.Nice(q); if (q.partner || q.dating && q.love > 45) { if (n > 2) return Lines.Get("repeat", q); Npcs.Like(q, n == 0 ? 2 : 1, n == 0 ? 3 : 1); return Lines.Get("flirt.partner", q); }
        float ch = .42f + q.relation * .008f + q.love * .008f + (q.nature == Nature.Romantic ? .26f : q.nature == Nature.Funny ? .1f : q.nature == Nature.Grumpy ? -.12f : 0); if (n >= 2 || !sure && Random.value > ch) { q.rejected++; if (q.rejected >= 4) { Npcs.Like(q, -7, -6); return Lines.Get("flirt.pushy", q); } Npcs.Like(q, n >= 2 ? -2 : 0, -1); return Lines.Get("flirt.early", q); }
        q.rejected = 0; Npcs.Like(q, 2, (q.nature == Nature.Romantic ? 9 : q.nature == Nature.Shy ? 5 : 7) - n * 3); return Lines.Get(q.nature == Nature.Shy ? "flirt.shy" : "flirt.good", q);
    }
    // a compliment that fits: everybody likes to be seen for something else
    static string Praise(Person q, string what, int n, bool into)
    {
        if (q.relation < -20) return Lines.Get("sorry.no", q); if (n >= 2) { Npcs.Like(q, -1); return Lines.Get("repeat", q); } var N = q.nature; string best = N == Nature.Friendly || N == Nature.Shy ? "heart" : N == Nature.Proud || N == Nature.Grumpy ? "work" : N == Nature.Romantic ? "look" : "fun", worst = N == Nature.Friendly ? "work" : N == Nature.Shy ? "look" : N == Nature.Proud ? "fun" : N == Nature.Hot ? "heart" : N == Nature.Funny ? "work" : N == Nature.Romantic ? "work" : N == Nature.Grumpy ? "look" : "work";
        bool top = what == best, low = what == worst; float k = n == 0 ? 1 : .4f; Npcs.Like(q, R((top ? 8 : low ? 1 : 4) * k), into ? R((top ? 5 : low ? 0 : 2) * k) : 0); if (top) Life.Nice(q); return Lines.Get(top && n == 0 ? "compliment.best" : low ? "compliment.flat" : "compliment." + Npcs.Key(q), q);
    }
    // a present: yours, or bought round the corner. Everybody likes other things, and nobody needs the same thing five times
    static string Gift(Person q, string id, int n, bool into)
    {
        int k = System.Array.IndexOf(Life.GIFTS, id), cost = Cost(id); if (q.relation < -25) return Lines.Get("gift.no", q); if (!Goods.Take(id)) { if (cost == 0 || G.money < cost) return Lines.Get("money.broke", q); G.money -= cost; Sfx.Play(Sfx.Cash, .6f); }
        Npcs.Pose(G.player, BodyPose.P.Give, 1.2f); int like = Life.Liking(q, id), again = q.given[k]++; int g = new[] { 7, 6, 11, 17, 10, 8 }[k], lv = into ? new[] { 6, 4, 6, 9, 7, 4 }[k] : 0; float s = (like > 0 ? 1.7f : like < 0 ? .35f : 1) * (again > 3 ? .3f : again > 1 ? .6f : 1) * (n < 2 ? 1 : .5f); q.gifts++; Life.Nice(q); Npcs.Like(q, Mathf.Max(1, R(g * s)), R(lv * s)); return Lines.Get(like > 0 ? "gift.great" : like < 0 ? "gift.meh" : again > 1 ? "gift.again" : "gift." + id, q);
    }
    // a mugging: they hand it over, run, or fight
    static string Rob(Person q)
    {
        bool gun = Npcs.Drawn; var N = q.nature; var p = ped; q.robs++; Npcs.Know(q); if (q.Close) { Npcs.Like(q, -60, -60); Take(q, Random.Range(20, 90)); Friends.Grudge(q, 0); Run(); return Lines.Get("rob.friend", q); }
        Npcs.Like(q, -38, -20); bool seen = Npcs.Witnesses(p) > 0; float r = Npcs.always ? 0 : Random.value, give = gun ? N == Nature.Hot ? .45f : N == Nature.Proud ? .55f : .78f : .4f; if (seen) G.AddHeat(5, "MUGGING"); if (Random.value < .3f) Friends.Grudge(q, 0);
        if (r < give) { int amt = Random.Range(20, 181); Take(q, amt); ending = true; after = () => { if (!p || p.mind == null) return; p.mind.from = G.PlayerPos; if (Random.value < .6f && !Npcs.always) Npcs.CallPolice(p, G.PlayerPos); else { p.mind.Set(Job.Flee); p.mind.span = 12; } }; return Lines.Get(amt < 45 && Random.value < .6f ? "rob.poor" : "rob.give", q); }
        if (r > .9f && (N == Nature.Hot || N == Nature.Proud || !gun)) { ending = true; bool armed = Random.value < .25f; after = () => { if (!p || p.mind == null) return; if (armed) p.Arm(Gun.Pistol); Npcs.Brawl(p); if (armed) p.gun = Gun.Pistol; }; return Lines.Get("rob.fight", q); }
        ending = true; after = () => { if (p && p.mind != null) { p.mind.from = G.PlayerPos; if (Random.value < .5f) Npcs.CallPolice(p, G.PlayerPos); else { p.mind.Set(Job.Flee); p.mind.span = 12; } } }; Places.Scream(p, false); return Lines.Get("rob.flee", q);
    }
    static void Take(Person q, int amt)
    {
        G.money += amt; Sfx.Play(Sfx.Cash, .8f); G.hud.Toast($"+${amt}", new Color(.5f, 1, .6f)); if (ped && ped.mind != null) ped.mind.Pose.Set(BodyPose.P.Give, 1.1f); Bus.Emit("robbed", new RobInfo { place = q.named ? q.name : "a passer-by", kind = "mugging", amount = amt, pos = G.PlayerPos, clean = Npcs.Witnesses(ped) == 0 }); Bus.Emit("crime", "mugging");
    }
    // what they have heard, with a place you can put on the map
    static string Where(Vector3 p) { string st = World.Location(p, out var d); string dd = d == "The Strip" ? "the Strip" : d; return string.IsNullOrEmpty(st) ? dd : st + (d == "Clark County" ? "" : " in " + dd); }
    static string Rumour(Person q)
    {
        mark = null; if (Aliens.Active) return Lines.Get("rumour.alien.now", q); float r = Random.value; if (Npcs.always) r = .05f; var pp = G.PlayerPos; StoreSpot Near(StoreKind k) { StoreSpot b = null; float bd = 3200; foreach (var s in World.stores) if (s.kind == k) { float d = Flat(s.pos - pp).magnitude; if (d < bd && d > 25) { bd = d; b = s; } } return b; }
        string At(StoreSpot s, string key, bool name = false) { if (s == null) return Lines.Get("rumour.none", q); mark = s.pos; return Lines.Get(key, q, name ? Title(s.name) : Street(s.pos)); }
        if (r < .24f && RareCar.Rumour(out var c, out _, out bool exact) && !exact) { mark = c; return Lines.Get("rumour.car", q, Where(c)); }
        if (r < .34f) return At(Near(StoreKind.Mart), "rumour.mart"); if (r < .41f) return At(Near(StoreKind.Clothes), "rumour.shop"); if (r < .52f) return At(Near(StoreKind.Casino), "rumour.casino", true); if (r < .60f) { Pickup b = null; float bd = 700; foreach (var pk in G.pickups) if (pk.active) { float d = Flat(pk.pos - pp).magnitude; if (d < bd) { bd = d; b = pk; } } if (b != null) { mark = b.pos; return Lines.Get("rumour.cash", q, Street(b.pos)); } }
        if (r < .68f) return At(Near(StoreKind.Paint), "rumour.paint"); if (r < .74f) return At(Near(StoreKind.Guns), "rumour.guns"); if (r < .84f) return Lines.Get("rumour.police", q); if (r < .89f) { mark = World.hospital; return Lines.Get("rumour.fix", q, Street(World.hospital)); } if (r < .96f) return Lines.Get("rumour.alien", q); return Lines.Get("rumour.none", q);
    }
    public static string Street(Vector3 p) { string st = World.Location(p, out var d); return string.IsNullOrEmpty(st) ? d == "The Strip" ? "the Strip" : d : st; }
    public static string Title(string s) { var w = s.ToLowerInvariant().Split(' '); for (int i = 0; i < w.Length; i++) if (w[i].Length > 0) w[i] = char.ToUpperInvariant(w[i][0]) + w[i].Substring(1); return string.Join(" ", w); }
}
