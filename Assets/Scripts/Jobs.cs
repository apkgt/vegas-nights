using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Work: who looks for people, applying, the interview, shifts with their hours, pay slips, your standing, promotions and being fired. Every
// kind of work is a JobShift of its own (JobsDrive, JobsDeliver, JobsStreet, JobsCounter, JobsHands); the places are in JobsPlaces, what the
// employers and customers say in JobsData.
public static partial class Jobs
{
    // what is remembered of a job
    [Serializable] public class Mem { public string id; public bool applied, hired; public int level = 1, shifts, atLevel, late, missed, warns, earned, tips, best, tasks; public float rating = 3, slot = -1, interview = -1, banned = -1, last = -99; }
    public class Job
    {
        public string id, title, employer, text, needs; public int pay; public bool perHour; public Vector3 pos; public string hours; public bool applied, hired; public int level; public float rating;
        // only for the work itself: the boss, opening hours, the length of a shift in hours (a game hour is a minute), where shifts start, names of the five steps, work clothes
        public string boss; public bool bossF; public Nature nature; public int seed; public float open = 8, close = 20, len = 4; public float[] starts; public string[] steps, tasks; public string shirt, pants, shoes = "15130f"; public Func<JobShift> make; public Func<string> need; public JobPlace place; public Person person; public Mem m; public Question[] ask; public Color color = Color.white; public string icon = "star"; public string[] hello;
        public string Rank => steps[Mathf.Clamp(m.level - 1, 0, steps.Length - 1)]; public float Mult => MULT[Mathf.Clamp(m.level - 1, 0, 4)]; public int Hourly => Mathf.RoundToInt(pay * Mult);
        public void Sync() { applied = m.applied; hired = m.hired; level = m.level; rating = m.rating; }
        public bool OpenAt(float h) => open < close ? h >= open && h < close : h >= open || h < close;
    }
    public struct Question { public string ask; public (string say, int worth)[] a; }
    public class Slip { public string job, rank; public float at, hours; public int wage, tasks, tips, bonus, fine, total, done; public float quality, before, after; public string note; public bool raise; }
    static readonly float[] MULT = { 1, 1.3f, 1.65f, 2.1f, 2.7f };

    static readonly List<Job> all = new List<Job>(); public static IReadOnlyList<Job> All => all; static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } public static Job Get(string id) => all.Find(j => j.id == id);
    public static Job Working => shift != null ? shift.job : null; public static JobShift shift; public static readonly List<Slip> slips = new List<Slip>(); public static int total, totalTips, shiftsDone, freelance; public static bool always;      // always: the automated test; nobody is moody, nothing is closed
    public static float Now { get; private set; } static float lastHour = -1, crimeAt = -99, tellT, farT, heatT; public static readonly Color COL = new Color(.45f, .92f, .72f), GOLD = new Color(1, .82f, .48f), RED = new Color(1, .5f, .45f);

    // ------------------------------------------------------------------ a game starts, save and load
    public static void Init()
    {
        if (all.Count == 0) { Define(); JobPlaces.Build(all); }
        Stop(null); JobPlaces.Clear(); foreach (var j in all) { j.m = new Mem { id = j.id }; j.Sync(); } slips.Clear(); total = totalTips = shiftsDone = freelance = 0; Now = 24; lastHour = -1; crimeAt = -99; prompt = null; TakesE = false; talkTo = null; always = false; slipT = 0; showing = null;
        Save.writing -= Write; Save.writing += Write; Save.reading -= Read; Save.reading += Read; Bus.on -= OnBus; Bus.on += OnBus; Car.bump -= Bump; Car.bump += Bump;
    }
    // (SaveData.work: a list of lines)
    static readonly System.Reflection.FieldInfo field = typeof(SaveData).GetField("work"); static List<string> Lines(SaveData d) => field?.GetValue(d) as List<string>;
    public static void Write(SaveData d)
    {
        var l = Lines(d); if (l == null) return; l.Clear(); l.Add(FormattableString.Invariant($"clock {Now:0.000} {total} {totalTips} {shiftsDone} {freelance}")); foreach (var j in all) if (j.m.applied || j.m.hired || j.m.shifts > 0 || j.m.banned > 0) l.Add("job " + JsonUtility.ToJson(j.m)); for (int i = Mathf.Max(0, slips.Count - 12); i < slips.Count; i++) l.Add("slip " + JsonUtility.ToJson(new SlipData(slips[i])));
    }
    public static void Read(SaveData d)
    {
        Stop(null); foreach (var j in all) j.m = new Mem { id = j.id }; slips.Clear(); total = totalTips = shiftsDone = freelance = 0; Now = 24; var l = Lines(d); if (l != null) foreach (var s in l) try
                {
                    if (s.StartsWith("clock ")) { var a = s.Split(' '); Now = float.Parse(a[1], CultureInfo.InvariantCulture); total = int.Parse(a[2]); totalTips = int.Parse(a[3]); shiftsDone = int.Parse(a[4]); if (a.Length > 5) freelance = int.Parse(a[5]); } else if (s.StartsWith("job ")) { var m = JsonUtility.FromJson<Mem>(s.Substring(4)); var j = Get(m.id); if (j != null) j.m = m; } else if (s.StartsWith("slip ")) slips.Add(JsonUtility.FromJson<SlipData>(s.Substring(5)).Make());
                }
                catch (Exception x) { Debug.LogWarning("[JOBS] cannot read " + s + ": " + x.Message); }
        lastHour = -1; foreach (var j in all) { j.Sync(); if (j.m.hired) Card(j); }
    }
    [Serializable] class SlipData { public string j, r, n; public float a, h, q; public int w, t, p, b, f, s, d; public SlipData(Slip x) { j = x.job; r = x.rank; n = x.note; a = x.at; h = x.hours; q = x.quality; w = x.wage; t = x.tasks; p = x.tips; b = x.bonus; f = x.fine; s = x.total; d = x.done; } public Slip Make() => new Slip { job = j, rank = r, note = n, at = a, hours = h, quality = q, wage = w, tasks = t, tips = p, bonus = b, fine = f, total = s, done = d }; }

    // ------------------------------------------------------------------ the clock: hours of the game, whatever makes them pass (sleeping too)
    static void Time1() { float h = G.timeOfDay; if (lastHour >= 0) { float d = Mathf.Repeat(h - lastHour, 24); if (d < 23.5f) Now += d; } else Now = Mathf.Floor(Now / 24) * 24 + h < Now - .01f ? Mathf.Floor(Now / 24) * 24 + 24 + h : Mathf.Floor(Now / 24) * 24 + h; lastHour = h; }
    public static string Clock(float h) { h = Mathf.Repeat(h, 24); int a = (int)h, m = (int)((h - a) * 60 + .5f); if (m == 60) { a = (a + 1) % 24; m = 0; } return $"{a:00}:{m:00}"; }
    static float NextSlot(Job j, float after) { float best = 1e9f; for (int d = 0; d < 3; d++) foreach (float s in j.starts) { float t = (Mathf.Floor(Now / 24) + d) * 24 + s; if (t > after && t < best) best = t; } return best; }

    // ------------------------------------------------------------------ what others ask
    public static string Status(Job j)
    {
        var m = j.m; if (shift != null && shift.job == j) return "working now"; if (m.hired) return m.slot > 0 ? "hired, next shift " + Clock(m.slot) : "hired, come any time " + j.hours; if (m.banned > Now) return "they do not want to see you before " + Clock(m.banned); if (m.interview > 0) return "interview at " + Clock(m.interview); string n = Need(j); return n ?? (m.applied ? "they are waiting for you" : "looking for people");
    }
    public static void Guide(Job j) { if (j == null) return; Gps.Set(j.pos); G.hud.Toast(j.employer.ToUpper() + " IS ON YOUR GPS", COL); }
    public static int Skill(string name) { foreach (var n in new[] { "Computers", "Pc" }) { var f = typeof(Jobs).Assembly.GetType(n)?.GetMethod("Skill", new[] { typeof(string) }); if (f != null) try { return Convert.ToInt32(f.Invoke(null, new object[] { name })); } catch { return -1; } } return -1; }      // -1: there is no such thing yet
    public static bool Fresh => G.wanted > 0 || Now - crimeAt < 4; public static bool Bloody => Npcs.Bloody; static float Grade(string id) { var j = Get(id); return j != null && j.m.shifts > 0 ? j.m.rating : 0; }
    // what is missing for this job, null: nothing
    static string Need(Job j) { if (always) return null; if (G.wanted > 0) return "not while the police are after you"; if (Fresh) return "you are in the news: come back when it is quiet"; return j.need?.Invoke(); }
    public static bool OwnsCar { get { foreach (var c in Car.all) if (c && c.owned && !c.dead) return true; return false; } }
    public static bool Smart { get { var s = G.player.outfit.shirt; float lo = Mathf.Min(s.r, Mathf.Min(s.g, s.b)), hi = Mathf.Max(s.r, Mathf.Max(s.g, s.b)); return hi < .22f || lo > .62f && hi - lo < .16f; } }      // dark or light, nothing loud
    public static void Pay(int dollars, string why)
    {
        if (dollars <= 0) return; G.money += dollars; total += dollars; freelance += dollars; slips.Add(new Slip { job = why, rank = "freelance", at = Now, tasks = dollars, total = dollars, done = 1, quality = -1 }); Trim(); Sfx.Play(Sfx.Cash, .6f); Notify.Push("Payment", $"+${dollars:N0}  {why}", GOLD); if (Phone.IsOpen) PhoneUI.Dirty();
    }
    static void Trim() { while (slips.Count > 40) slips.RemoveAt(0); }

    // ------------------------------------------------------------------ applying
    public static bool Apply(Job j, out string answer)
    {
        var m = j.m; if (m.hired) { answer = "You work here already."; return false; } if (m.banned > Now && !always) { answer = $"We talked about this. Not before {Clock(m.banned)}."; return false; } string n = Need(j); if (n != null) { answer = "Sorry: " + n + "."; return false; } if (m.interview > 0 && Now < m.interview + 1.5f) { answer = $"You have an interview at {Clock(m.interview)}. Do not be late."; return false; }
        m.applied = true; float at = Now + 2.5f; float h = Mathf.Repeat(at, 24); if (!always && !j.OpenAt(h)) at = NextOpen(j); m.interview = Mathf.Ceil(at * 4) / 4; j.Sync(); answer = $"Thank you. Interview at {Clock(m.interview)}, at {j.employer}. Ask for {j.boss}."; Card(j); Notify.Push(j.employer, $"Interview at {Clock(m.interview)} with {j.boss}", j.color); Bus.Emit("job.applied", j.id); Changed(); return true;
    }
    static float NextOpen(Job j) { for (float t = Mathf.Ceil(Now); t < Now + 30; t += .5f) if (j.OpenAt(Mathf.Repeat(t, 24)) && t > Now + 2) return t + .5f; return Now + 3; }
    static void Changed() { Contacts.Changed(); if (Phone.IsOpen) PhoneUI.Dirty(); }
    public static void Quit(Job j) { if (j == null || !j.m.hired) return; if (shift != null && shift.job == j) Stop("You quit"); j.m.hired = j.m.applied = false; j.m.slot = -1; j.m.banned = Now + 3; j.Sync(); G.hud.Toast("YOU QUIT: " + j.title.ToUpper(), RED); Bus.Emit("job.quit", j.id); Changed(); }
    public static void Fire(Job j, string why)
    {
        if (!j.m.hired) return; if (shift != null && shift.job == j) Stop("Fired"); j.m.hired = j.m.applied = false; j.m.slot = -1; j.m.level = Mathf.Max(1, j.m.level - 1); j.m.atLevel = 0; j.m.rating = Mathf.Min(j.m.rating, 2); j.m.warns = j.m.missed = 0; j.m.banned = Now + 18; j.Sync(); G.hud.Big("FIRED", RED, 3); var c = Card(j); Contacts.Receive(c, why); Bus.Emit("job.fired", j.id); Changed();
    }
    static void Warn(Job j, string why) { j.m.warns++; j.m.rating = Mathf.Max(0, j.m.rating - .4f); j.Sync(); if (j.m.warns >= 3) { Fire(j, why + " That was the third time. You are fired."); return; } Contacts.Receive(Card(j), why + " Do not let it happen again."); }
    // the boss in your phone
    public static Contact Card(Job j)
    {
        var c = Contacts.Get("job." + j.id); if (c == null) { c = new Contact { id = "job." + j.id, name = j.boss, kind = "service", female = j.bossF, color = j.color, relation = 5 }; Contacts.Add(c); } c.hidden = false; c.status = () => j.employer + ": " + Status(j); c.onCall = _ => G.hud.Say(j.boss, j.m.hired ? Pick(BOSSCALL) : "Who is this? If it is about the job, come by."); c.options = _ => PhoneOptions(j); return c;
    }
    static List<(string label, Action act)> PhoneOptions(Job j)
    {
        var o = new List<(string, Action)>(); void A(string l, Action a) => o.Add((l, () => { a(); Changed(); })); if (!j.m.hired) { A("I would like to work for you", () => { Apply(j, out var s); G.hud.Say(j.boss, s); }); A("Where are you?", () => Guide(j)); return o; }
        if (j.m.slot < 0) { float t = NextSlot(j, Now + 1.5f); A($"Put me down for {Clock(t)}", () => { SignUp(j, t); G.hud.Say(j.boss, "You are on the list. Do not be late."); }); } else { A($"I cannot come at {Clock(j.m.slot)}", () => G.hud.Say(j.boss, Cancel(j))); } A("Show me the way", () => Guide(j)); A("I quit", () => { Quit(j); G.hud.Say(j.boss, "Fine. Leave the shirt."); }); return o;
    }
    public static float NextShift(Job j) => NextSlot(j, Now + 1.5f);
    public static string Cancel(Job j) { bool early = j.m.slot - Now > 2; j.m.slot = -1; if (!early) { j.m.rating = Mathf.Max(0, j.m.rating - .15f); j.Sync(); } Changed(); return early ? "Thanks for telling me in time." : "Now you tell me?"; }
    public static void SignUp(Job j, float at) { j.m.slot = at; G.hud.Toast($"{j.title.ToUpper()}: SHIFT AT {Clock(at)}", COL); Changed(); }
    public static string Pick(string[] a) => a[Random.Range(0, a.Length)];

    // ------------------------------------------------------------------ talking to the boss (Y); true: that was the boss
    public static Job talkTo;
    public static bool IsBoss(Ped p) { if (!p) return false; foreach (var x in all) if (x.person != null && x.person.ped == p) return true; return false; }
    public static bool Greet(Ped p)
    {
        if (shift != null && (shift.Boss(p) || shift.Own(p))) return true; Job j = null; foreach (var x in all) if (x.person != null && x.person.ped == p && p) j = x; if (j == null) return false; if (Talk.Active || G.player.InCar || G.player.IsDown || G.busy || G.menu) return true; Desk(j, null); return true;
    }
    static bool Ask(Job j, string line, List<(string label, Action act)> o) { talkTo = j; return j.person != null && j.person.Alive && Talk.Ask(j.person.ped, line, o); }
    static List<(string label, Action act)> L(params (string, Action)[] a) => new List<(string, Action)>(a);
    static void Desk(Job j, string line)
    {
        var m = j.m; if (shift != null && shift.job == j) { Ask(j, line ?? "Shouldn't you be working?", L(("Right. Back to it.", null), ("I have to stop for today.", () => Finish(true)))); return; } if (shift != null) { Ask(j, "You smell of another job. Finish that one first.", L(("Sorry.", null))); return; }
        if (G.wanted > 0) { Ask(j, Pick(WANTED), L(("I was never here.", null))); if (m.hired && Time.time > heatT) { heatT = Time.time + 60; Warn(j, "The police were at your heels when you came in."); } return; }
        if (m.hired)
        {
            bool due = m.slot > 0 && Now > m.slot - 1.2f; float next = NextSlot(j, Now + 1.5f); var o = new List<(string, Action)> { ("I'm here to work.", () => Clock(j)) }; if (m.slot < 0) o.Add(($"Put me down for {Clock(next)}.", () => { SignUp(j, next); G.hud.Say(j.boss, "You are on the list."); })); else o.Add(("When is my shift?", () => Desk(j, $"{Clock(m.slot)}. It is {Clock(G.timeOfDay)} now."))); o.Add(("How am I doing?", () => Desk(j, Opinion(j)))); o.Add(("More ...", () => Ask(j, "What is it?", L(("I want more responsibility.", () => Raise(j)), ("What do I have to do again?", () => Desk(j, Duties(j))), ("I quit.", () => { G.hud.Say(j.boss, "Fine. Leave the shirt."); Quit(j); }), ("Nothing.", null))))); Ask(j, line ?? (Bloody ? "Is that blood? Wash before you touch anything." : due ? Pick(DUE) : j.hello != null ? Pick(j.hello) : "Hello again."), o); return;
        }
        if (m.interview > 0 && Now > m.interview - 1.2f && Now < m.interview + 1.5f) { Ask(j, Now > m.interview + .35f ? $"You are late. We said {Clock(m.interview)}. Sit down." : "You are here for the interview. Good. Ready?", L(("Ready.", () => Interview(j, Now > m.interview + .35f ? -1 : 0)), ("Give me a moment.", null))); return; }
        Ask(j, line ?? Pick(HIRING), L(("I'm here about the job.", () => Walkin(j)), ("What is it about?", () => Desk(j, j.text)), ("Just looking.", null)));
    }
    static string Duties(Job j) => j.tasks[Mathf.Clamp(j.m.level - 1, 0, j.tasks.Length - 1)];
    static string Opinion(Job j) { float r = j.m.rating; string s = r < 1.6f ? "Honestly? I am looking for somebody else." : r < 2.6f ? "You could try harder." : r < 3.4f ? "You are all right." : r < 4.2f ? "I am happy with you." : "Best I have. Do not tell the others."; return $"{s} {j.Rank}, {r:0.0} stars, {j.m.shifts} shifts."; }
    // in person, without an appointment: if the boss has time, at once
    static void Walkin(Job j)
    {
        if (j.m.banned > Now && !always) { Ask(j, $"No. Not before {Clock(j.m.banned)}.", L(("All right.", null))); return; } string n = Need(j); if (n != null) { Ask(j, "Sorry: " + n + ".", L(("I understand.", null))); return; } if (Bloody && !always) { Ask(j, "Not like this. Wash your hands. And your face. And that shirt.", L(("Right.", null))); return; } j.m.applied = true; j.Sync(); Ask(j, "I have five minutes right now. A few questions?", L(("Go ahead.", () => Interview(j, 0)), ("Later.", () => { Apply(j, out var s); G.hud.Say(j.boss, s); })));
    }
    // three questions; every answer is worth something, a good one to this boss more than to another
    static int score, asked; static readonly List<Question> left = new List<Question>(); public static int Score => score; public static int BestAnswer { get { int b = 0; if (cur.a != null) for (int i = 0; i < cur.a.Length; i++) if (cur.a[i].worth > cur.a[b].worth) b = i; return b; } } static Question cur;
    public static bool Asking => cur.a != null && Talk.Active && asked > 0; public static int WorstAnswer { get { int b = 0; if (cur.a != null) for (int i = 0; i < cur.a.Length; i++) if (cur.a[i].worth < cur.a[b].worth) b = i; return b; } } public static void StartInterview(Job j) { j.m.applied = true; Interview(j, 0); } public static void Skip(float hours) { Now += hours; }
    static void Interview(Job j, int start) { score = start; asked = 0; left.Clear(); left.AddRange(j.ask); var g = new List<Question>(GENERAL); left.Add(g[Random.Range(0, g.Count)]); for (int i = left.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); var x = left[i]; left[i] = left[k]; left[k] = x; } if (!Smart && j.nature == Nature.Proud) score--; Next(j, null); }
    static void Next(Job j, string react)
    {
        if (asked >= Mathf.Min(4, 3 + (j.ask.Length > 3 ? 1 : 0)) || left.Count == 0) { Verdict(j, react); return; } cur = left[0]; left.RemoveAt(0); asked++; var o = new List<(string, Action)>(); foreach (var (say, worth) in cur.a) { int w = worth; o.Add((say, () => { score += w; Next(j, w >= 2 ? Pick(LIKED) : w >= 1 ? Pick(MEH) : Pick(DISLIKED)); })); } if (!Ask(j, (react != null ? react + " " : "") + cur.ask, o)) talkTo = null;
    }
    // a course on the computer counts for something
    static bool Skilled(Job j) { string[] n = j.id == "photo" ? new[] { "photo", "design", "pictures" } : j.id == "till" || j.id == "dealer" || j.id == "waiter" ? new[] { "maths", "numbers", "bookkeeping", "office" } : j.id == "fix" ? new[] { "mechanic", "repair", "engineering" } : j.id == "medic" || j.id == "life" ? new[] { "first aid", "firstaid", "health" } : j.id == "limo" || j.id == "guard" ? new[] { "languages", "security", "writing" } : new string[0]; foreach (var x in n) if (Skill(x) > 0) return true; return false; }
    static void Verdict(Job j, string react)
    {
        cur = default; if (Skilled(j)) score += 2; bool ok = score >= asked + (j.nature == Nature.Proud || j.nature == Nature.Grumpy ? 1 : 0) || always && score > 0; j.m.interview = -1; if (!ok) { j.m.applied = false; j.m.banned = Now + 8; j.Sync(); Changed(); Ask(j, Pick(REFUSE), L(("Your loss.", null), ("Thanks for your time.", null))); Bus.Emit("job.refused", j.id); return; }
        Hire(j); Ask(j, Pick(ACCEPT) + $" {j.Rank}, ${j.Hourly} an hour plus tips.", L(("I can start right now.", () => Clock(j)), ($"Put me down for {Clock(NextSlot(j, Now + 1.5f))}.", () => SignUp(j, NextSlot(j, Now + 1.5f))), ("I'll come by when I have time.", null)));
    }
    public static void Hire(Job j) { var m = j.m; m.hired = m.applied = true; m.interview = -1; m.slot = -1; m.rating = Mathf.Clamp(m.rating, 2.8f, 5); m.warns = m.missed = 0; j.Sync(); G.hud.Big("YOU ARE HIRED", COL, 3); Sfx.Play(Sfx.Chime, .7f, 1.2f); Card(j); Bus.Emit("job.hired", j.id); Changed(); }
    // what it takes to go up
    static readonly int[] NEEDS = { 2, 3, 4, 5 }; static readonly float[] STARS = { 3.3f, 3.7f, 4.1f, 4.4f };
    static bool Ripe(Job j) => j.m.level < 5 && j.m.atLevel >= NEEDS[j.m.level - 1] && j.m.rating >= STARS[j.m.level - 1];
    static void Raise(Job j) { if (Ripe(j)) { Promote(j); Desk(j, $"I was going to say the same. You are {j.Rank.ToLower()} now. {Duties(j)}"); return; } if (j.m.level >= 5) { Desk(j, "There is nothing above you but me. Do not get ideas."); return; } int s = Mathf.Max(0, NEEDS[j.m.level - 1] - j.m.atLevel); Desk(j, s > 0 ? $"Show me {s} more good shift{(s == 1 ? "" : "s")} first." : $"I need to see at least {STARS[j.m.level - 1]:0.0} stars. You have {j.m.rating:0.0}."); }
    public static void Promote(Job j) { j.m.level = Mathf.Min(5, j.m.level + 1); j.m.atLevel = 0; j.Sync(); G.hud.Big("PROMOTED", GOLD, 3); G.hud.Toast($"{j.Rank.ToUpper()}  ${j.Hourly} AN HOUR", GOLD); Sfx.Play(Sfx.Jackpot, .5f); Bus.Emit("job.promoted", j.id); Changed(); }

    // ------------------------------------------------------------------ a shift
    static bool scheduled; static float lateBy; static Outfit? own; public static float Lateness => lateBy;
    static void Clock(Job j)
    {
        if (j.person == null || !j.person.Alive) return; string n = Refuse(j); if (n != null) { Ask(j, n, L(("All right.", null))); return; } Begin(j);
    }
    static string Refuse(Job j)
    {
        if (always) return null; if (Story.Running) return "You look like you have something else on your mind. Come back later."; if (Aliens.Active) return "There is a thing in the sky. We are closed."; if (Bloody) return "Not like this. Clean yourself up first."; if (!j.OpenAt(G.timeOfDay) && !(j.m.slot > 0 && Now > j.m.slot - 1.2f)) return $"We are closed. Come between {j.hours}."; if (Now - j.m.last < .6f) return "You just finished. Have a glass of water first."; if (Friends.date != null || Wedding.now != null) return "You have somebody waiting for you. Go."; if (Robbery.job != null) return "Not now."; return null;
    }
    public static void Begin(Job j)
    {
        if (shift != null || j == null) return; if (Talk.Active) Talk.Close(); var m = j.m; scheduled = m.slot > 0 && Now > m.slot - 1.2f && Now < m.slot + 1.6f; lateBy = scheduled ? Mathf.Max(0, Now - m.slot - .3f) : 0; if (scheduled) m.slot = -1; shift = j.make(); shift.job = j; shift.span = shift.left = j.len * 60; own = G.player.outfit; G.player.Select(Gun.Fists); if (lateBy > .05f) { m.late++; shift.fines += Mathf.RoundToInt(20 * lateBy + 10); G.hud.Say(j.boss, Pick(LATE)); }
        foreach (var q in Friends.crew.ToArray()) Friends.Dismiss(q, null); Npcs.Run(Change(j, true)); try { shift.Begin(); } catch (Exception x) { Debug.LogException(x); Stop("Something went wrong"); return; } G.hud.Toast($"SHIFT STARTED: {j.Rank.ToUpper()}", COL); Sfx.Play(Sfx.Chime, .5f, 1.5f); Bus.Emit("job.begin", j.id); Changed();
    }
    static System.Collections.IEnumerator Change(Job j, bool on)
    {
        if (!Gfx.testing) { G.hud.NpcFade(1, .25f); for (float t = 0; t < .35f; t += Time.deltaTime) { G.player.Hold(.2f); yield return null; } } if (on && shift != null && shift.job == j) { var o = G.player.outfit; if (j.shirt != null) o.shirt = Outfit.Hex(j.shirt); if (j.pants != null) o.pants = Outfit.Hex(j.pants); o.shoes = Outfit.Hex(j.shoes); G.player.outfit = o; G.player.body.SetOutfit(o); } else if (!on && own.HasValue) { var k = own.Value; own = null; G.player.outfit = k; G.player.body.SetOutfit(k); } G.hud.NpcFade(0, .35f); yield break;
    }
    // the end of the shift: what you get for it. early: you went before it was over
    public static Slip Finish(bool early)
    {
        var s = shift; if (s == null) return null; var j = s.job; var m = j.m; float part = Mathf.Clamp01(1 - Mathf.Max(0, s.left) / Mathf.Max(1, s.span)); if (!early || s.planned > 0 && s.done >= s.planned) part = 1; float q = Mathf.Clamp01(s.Quality); if (early && part < .9f) q *= .55f + .5f * part; q = Mathf.Clamp01(q - lateBy * .08f);
        var x = new Slip { job = j.title, rank = j.Rank, at = Now, hours = j.len * part, quality = q, before = m.rating, done = s.done, wage = Mathf.RoundToInt(j.Hourly * j.len * part), tasks = Mathf.RoundToInt(s.earned * j.Mult), tips = s.tips, fine = s.fines, note = s.note }; if (q > .86f && !early) x.bonus = Mathf.RoundToInt((x.wage + x.tasks) * .15f); if (scheduled && lateBy <= 0) x.bonus += Mathf.RoundToInt(x.wage * .1f); x.total = Mathf.Max(0, x.wage + x.tasks + x.tips + x.bonus - x.fine);
        G.money += x.total; total += x.total; totalTips += x.tips; shiftsDone++; m.earned += x.total; m.tips += x.tips; m.best = Mathf.Max(m.best, x.total); m.shifts++; m.atLevel++; m.tasks += s.done; m.last = Now; m.rating = Mathf.Clamp(Mathf.Lerp(m.rating, .6f + 4.4f * q, .34f), 0, 5); x.after = m.rating; j.Sync(); slips.Add(x); Trim(); Stop(null); showing = x; slipT = 14; if (x.total > 0) Sfx.Play(Sfx.Cash, .8f); Bus.Emit("job.done", j.id);
        if (m.rating < 1.45f && m.shifts >= 2) Fire(j, Pick(FIREBAD)); else if (Ripe(j)) { x.raise = true; Friends.Later(2.5f, () => { if (j.m.hired && Ripe(j)) Promote(j); }); } G.HomeSave(); Changed(); return x;
    }
    // breaks off without pay
    public static void Stop(string why) { var s = shift; if (s == null) return; shift = null; try { s.End(); } catch (Exception x) { Debug.LogException(x); } JobPlaces.Goal(null); if (own.HasValue && G && G.player) Npcs.Run(Change(s.job, false)); JobHands.Off(G && G.player ? G.player.body : null); prompt = null; TakesE = false; if (why != null) G.hud.Toast(why.ToUpper(), RED); Changed(); }

    // ------------------------------------------------------------------ every frame
    public static string prompt; public static bool TakesE { get; private set; } public static bool EDown { get; private set; } public static bool EHeld { get; private set; } public static bool ctlE, ctlHeld; static float slipT, outT, quitT; static Slip showing;
    static readonly List<Ped> mine = new List<Ped>(); public static Slip Showing => showing;
    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started || all.Count == 0) return; Time1(); var k = Keyboard.current; bool free = !G.menu && !G.mapOpen && !G.hud.Talking && !G.busy && !G.player.IsDown && !PhoneCam.On; EDown = ctlE || free && k != null && k.eKey.wasPressedThisFrame && !Phone.Takes(Key.E); EHeld = ctlHeld || free && k != null && k.eKey.isPressed && !Phone.Takes(Key.E); ctlE = false; prompt = null; TakesE = false;
        if (G.wanted > 0) crimeAt = Now; JobPlaces.Tick(dt); Slots();
        JobUI.Begin(); try { if (shift != null) Run(dt, k); else if (showing == null) Boards(); Panel(dt, k); } catch (Exception x) { Debug.LogException(x); if (shift != null && ++broken > 20) { broken = 0; Stop("The shift is over"); } } JobUI.End();
    }
    static int broken; static JobShift bloodOf;
    // shifts that were not taken, interviews that were missed, reminders
    static void Slots()
    {
        if (Time.time < tellT) return; tellT = Time.time + 1; foreach (var j in all)
        {
            var m = j.m; if (m.interview > 0 && Now > m.interview + 1.5f) { m.interview = -1; m.applied = false; j.Sync(); Contacts.Receive(Card(j), "You did not come to the interview. Apply again if you still want it."); Changed(); } if (!m.hired || m.slot < 0 || shift != null && shift.job == j) continue;
            if (Now > m.slot + 1.6f) { m.slot = -1; m.missed++; m.rating = Mathf.Max(0, m.rating - .5f); j.Sync(); if (m.missed >= 3) Fire(j, "Third shift you did not turn up for. Do not come back."); else Contacts.Receive(Card(j), Pick(MISSED)); Changed(); } else if (Now > m.slot - 1 && told != j.id + m.slot) { told = j.id + m.slot; Notify.Push(j.employer, $"Your shift starts at {Clock(m.slot)}", j.color); }
        }
    }
    static string told;
    static void Run(float dt, Keyboard k)
    {
        var s = shift; var j = s.job; if (G.busy) { Finish(true); Warn(j, "You were taken away in the middle of a shift."); return; } if (Story.Running) { Finish(true); return; } if (!j.m.hired) { Stop(null); return; }
        // the police: the clock stops, and too much of it is the end of the shift
        if (G.wanted > 0) { heatT += dt; s.paused = true; if (G.wanted >= 3 || heatT > 75) { heatT = 0; Finish(true); Warn(j, "You brought the police to work."); return; } } else { s.paused = false; heatT = 0; } if (Aliens.Active) { Finish(true); return; }
        if (!s.paused) { s.left -= dt; s.t += dt; s.Tick(dt); if (shift != s) return; s.ChoiceTick(dt); if (shift != s) return; }
        if (s.station == null) { quitT = k != null && k.backspaceKey.isPressed && !Phone.IsOpen && !G.menu && !G.hud.Talking ? quitT + dt : 0; if (quitT > 1.4f) { quitT = 0; Finish(true); return; } }
        // blood on the work clothes
        if (Bloody && !s.paused && s != bloodOf) { bloodOf = s; s.Stain(); }
        // away from a place one works at
        if (s.Far > 0 && Flat(G.PlayerPos - j.pos).magnitude > s.Far) { outT += dt; if (outT > 3) prompt = $"Go back to work   {Mathf.CeilToInt(Mathf.Max(0, 25 - outT))}"; if (outT > 25) { outT = 0; Finish(true); Warn(j, "You walked off in the middle of a shift."); return; } } else outT = 0;
        if (s.left <= 0 && s.CanEnd) Finish(false); else if (s.planned > 0 && s.done >= s.planned && s.CanEnd) Finish(false);
    }
    // the notice boards at the places, and the boss standing there
    static void Boards()
    {
        if (G.player.InCar || G.menu || G.hud.Talking || Talk.Active || Story.Running && G.hud.Speaking) return; var p = G.player.transform.position; foreach (var j in all) { if (j.place == null || Flat(j.place.board - p).sqrMagnitude > 2.6f || Mathf.Abs(j.place.board.y - p.y) > 2) continue; prompt = $"<b>E</b>   {(j.m.hired ? "Work" : "Help wanted")}: {j.title}"; TakesE = true; if (EDown) Notice(j); return; }
    }
    public static void Notice(Job j)
    {
        bool boss = j.person != null && j.person.Alive; var o = new List<(string, Action)>(); if (!j.m.hired) o.Add(("Apply", () => { Apply(j, out var s); G.hud.Talk(j.employer, s, L(("Fine.", null), ("Remind me where that is.", () => Guide(j)))); })); else o.Add((j.m.slot < 0 ? $"Sign up for {Clock(NextSlot(j, Now + 1.5f))}" : $"My shift: {Clock(j.m.slot)}", () => { if (j.m.slot < 0) SignUp(j, NextSlot(j, Now + 1.5f)); })); if (boss) o.Add(("Ask for the boss", () => { if (!j.person.Alive) return; var d = j.person.ped.transform.position - G.PlayerPos; d.y = 0; if (d.magnitude < 3.2f) Desk(j, null); else G.hud.Toast($"{j.boss.ToUpper()} IS INSIDE: WALK UP AND PRESS Y", COL); })); o.Add(("Leave", null)); G.hud.Talk((j.m.hired ? "WORK: " : "HELP WANTED: ") + j.title, $"{j.employer}. {j.text} ${j.Hourly} an hour plus tips, {j.hours}. {(string.IsNullOrEmpty(j.needs) ? "" : "Needed: " + j.needs + ".")}", o);
    }
    static void Bump(Car c, Collision k) { if (shift != null && G && G.player) try { shift.Bumped(c, k); } catch (Exception x) { Debug.LogException(x); } }
    static void OnBus(string e, object a)
    {
        if (e == "crime" || e == "robbed") crimeAt = Now; if (shift == null) { if (e == "robbed" && a is RobInfo r) foreach (var j in all) if (j.m.hired && Flat(r.pos - j.pos).magnitude < 14) Fire(j, "You robbed the place you work at. Seriously?"); return; }
        if (e == "ped.hurt" && a is Ped p && p.hurtByPlayer) { var j = shift.job; if (p.who != null && p.who == j.person) { Fire(j, "You hit me. ME."); return; } if (shift.Own(p)) { shift.fines += 40; shift.Bad("You do not hit people at work"); Warn(j, "You attacked somebody during your shift."); return; } } shift?.Heard(e, a);
    }
}
