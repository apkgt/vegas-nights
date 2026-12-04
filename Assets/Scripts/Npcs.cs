using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum Nature { Friendly, Shy, Proud, Hot, Funny, Romantic, Grumpy, Chill }

// Somebody: name, age, job, character, whom they like, what they think of you and what has happened between you. Made the first time
// you deal with them; the ones you know are remembered and saved.
[System.Serializable] public class Person
{
    public string id, name, job, bond; public bool female; public int age = 30, likes, seed, style = -1; public Nature nature; public Outfit look; public int relation, love, talks, gifts, insults, hits, robs, dates, kisses, favors, wave, scared, rejected; public bool named, known, number, friend, enemy, told, partner, dating, ex, dead, story, essential, avenger; public Gun gun = Gun.Pistol; public string town;
    // a life together: what you are to each other, quarrels (why, since when), debts, and dates on the calendar (hours, see Life.clock)
    public bool engaged, married, home, best, rival, asked; public int hugs, dances, argue, tries, debt, reminded, years, plan, day = -1; public float wed, argued, paid, saw, lent, expect, nice; public int[] given = new int[6]; [System.NonSerialized] public float healed, sweet; [System.NonSerialized] public bool athome;
    [System.NonSerialized] public Contact contact; [System.NonSerialized] public Ped ped; [System.NonSerialized] public Material mat; [System.NonSerialized] public float mood, textAt, nextAt, busyUntil, lastSeen, hang, hangGain; [System.NonSerialized] public bool helping, coming; [System.NonSerialized] public int shownR, shownL;
    public string model, skin; public bool shades;      // a body of its own (Resources/People/<model>, the colours of <skin>): the monkey bodyguards
    public string First { get { int i = name.IndexOf(' '); return i > 0 ? name.Substring(0, i) : name; } }
    public bool Alive => ped && !ped.Dead; public bool Close => friend || partner || dating;
}

// Everybody you can deal with: makes them up, remembers them, saves them, lets them turn up in the streets again, and lets passers-by notice you.
public static class Npcs
{
    public static readonly List<Person> people = new List<Person>(); static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } static NpcHost host; static bool ready; static readonly List<Ped> tmp = new List<Ped>();
    public static bool always;      // the automated test: nobody is busy or undecided

    // ------------------------------------------------------------------ start, save and load
    public static void Init()
    {
        Wedding.Reset(); Talk.Reset(); Friends.Reset(); Love.Reset(); Life.Reset(); Chatter.Init(); foreach (var q in people) if (q.ped) Object.Destroy(q.ped.gameObject); people.Clear(); foreach (var p in Ped.all) if (p) { p.who = null; if (p.mind != null && !p.Dead) Object.Destroy(p.gameObject); } trail.Clear(); target = null; Aimed = null; lastHeat = 0; bloody = 0; aroundT = 30; always = false;
        if (!host) host = new GameObject("People").AddComponent<NpcHost>(); Save.writing -= Store; Save.writing += Store; Save.reading -= Restore; Save.reading += Restore; ready = true;
    }
    public static Coroutine Run(IEnumerator e) => host.StartCoroutine(e);
    public static void Store(SaveData d)
    {
        d.people.RemoveAll(s => !string.IsNullOrEmpty(s.data) && s.data.StartsWith("{\"id\"")); var keep = people.FindAll(q => q.known); keep.Sort((a, b) => Weight(b).CompareTo(Weight(a)));
        for (int i = 0; i < keep.Count && i < 60; i++) { var q = keep[i]; if (q.ped) q.town = World.Location(q.ped.transform.position, out _); d.people.Add(new SavedContact { id = q.id, name = q.name, female = q.female, relation = q.relation, love = q.love, data = JsonUtility.ToJson(q) }); }
        Life.Store(d);
    }
    static int Weight(Person q) => Mathf.Abs(q.relation) + q.love * 2 + (q.number ? 100 : 0) + (q.story ? 300 : 0) + (q.married ? 300 : 0) + (q.best ? 80 : 0) + (q.enemy ? 60 : 0) - (q.dead ? 250 : 0);
    public static void Restore(SaveData d)
    {
        Wedding.Reset(); foreach (var q in people) if (q.ped) Object.Destroy(q.ped.gameObject); people.Clear(); Friends.Reset(); Love.Reset(); Life.Reset(); Life.Restore(d);
        foreach (var s in d.people) { if (string.IsNullOrEmpty(s.data) || !s.data.StartsWith("{\"id\"")) continue; Person q = null; try { q = JsonUtility.FromJson<Person>(s.data); } catch (System.Exception x) { Debug.LogWarning("[PEOPLE] cannot read " + s.name + ": " + x.Message); } if (q == null || string.IsNullOrEmpty(q.id)) continue; q.relation = s.relation; q.love = s.love; if (q.given == null || q.given.Length < 6) q.given = new int[6]; q.nextAt = Time.time + Random.Range(90f, 220f); q.textAt = Time.time + Random.Range(80f, 260f); people.Add(q); if (q.number || q.story || q.enemy || q.rival) { Card(q); if (q.rival && !q.told) q.contact.hidden = true; } }
    }

    // ------------------------------------------------------------------ who they are
    const string WOMEN = "Marisol Delia Ines Yolanda Petra Noor Tamsin Odette Carmen Freya Lupita Anika Bettina Solange Mireya Juno Talia Rosalind Imani Keiko Larisa Winnie Paloma Greta Nadia Xiomara Esther Hana Ottilie Sabine Corinne Delphine Amara Vesna Lucinda Maribel Tova Simone Priya Adelaide Renata Celeste Dahlia Iris Magda Thandi Elodie Guadalupe Wren Philippa Soraya Beatriz Minh Violeta Ramona Ingrid Zaynab Cleo Fiorella Alma Joss Darlene Peggy Loretta Naomi Teodora Birgit Aiyana Kalea Monique Rhonda Saoirse Yuki Esme Fatima Gwen Helga Isolde Jacinda Katya Leilani Maeve Nerea Olive Pilar Quinn Roxane Sunniva Tess Uma Verity Willa Yara Zelda Bonnie Candela Dorothea Emilia Fern Galina Hazel Ivy Josefa";
    const string MEN = "Ramon Desmond Theo Luca Oskar Teo Emmett Rashid Anselm Dario Hollis Mateo Gideon Yusuf Cormac Benito Sanjay Wendell Lionel Takeshi Ignacio Jonas Orlando Percy Dmitri Amadou Felix Rufus Cesar Milan Harlan Tobias Enzo Kwame Leif Barnaby Rolando Silas Vikram Arturo Cedric Elio Fergus Gaspar Hamish Ivo Jorge Kiran Lamar Marek Nestor Otto Paulo Quentin Rocco Stefan Tariq Ulises Vance Wyatt Xavi Yannick Zane Alonzo Bastian Clyde Dashiell Eamon Franco Gus Hector Isamu Jasper Kofi Lorenzo Monty Nikolai Omar Pascal Rhys Santino Tadeo Umberto Virgil Walt Ezekiel Baxter Cassio Duncan Everett Fabian Grady Hank Idris Judd Kellan Linus Murray Norbert Olin Pim Reuben Solomon Tucker";
    const string LAST = "Varlo Quenby Okonjo Marsten Halvorsen Pellarin Teixeira Vantongeren Bracken Lindqvist Moreau Castellan Ibarra Whitlock Duvane Stavros Ferrante Nakagawa Brightwater Osei Kowalczyk Delacroix Redfern Salcedo Tamblyn Voss Yarrow Abernathy Boudreaux Calloway Dragomir Espinel Fairweather Gallardo Hartigan Isaksen Jaramillo Kessler Lozano Maddock Novak Ortega Pemberton Quiroga Rosario Sandoval Thackeray Underhill Villanueva Westbrook Ximenes Youngblood Zamora Ashdown Bellweather Corrigan Dunleavy Everhart Figueroa Greaves Hollander Ingleby Jansen Kirkbride Larkspur Merriweather Nightingale Oyelaran Pascoe Ravenel Sokolov Tennant Ursini Valdivia Winterbourne Yamada Zeller Arroyo Blackwood Cardenas Drummond Eastman Farrow Goldsmith Hawthorne Iverson Jepson Kincaid Lavigne Mbeki Northcott Ogilvie Prescott Ridley Suleiman Trevino Vandermeer Wainwright Yilmaz Zoric Alcott Bannerman Crowther Devlin Ellery Fontaine Garrity Hightower";
    const string JOBS = "blackjack dealer,cocktail server,valet,wedding chapel organist,taxi dispatcher,nurse,line cook,lounge singer,pool cleaner,limo driver,slot technician,hotel clerk,bartender,real estate agent,dog groomer,school bus driver,tattoo artist,paralegal,personal trainer,acrobat,stage carpenter,florist,night auditor,tour guide,show dancer,stand-up comic,mechanic,welder,drone pilot,baker,librarian,geologist,accountant,crane operator,club DJ,photographer,buffet chef,neon sign restorer,poker player,piano tuner,locksmith,street magician,dental assistant,costume designer,air traffic controller,hot dog vendor,teacher,electrician,massage therapist,croupier trainer,wig maker,sound engineer";
    static string[] women, men, last, jobs; static T Pick<T>(T[] a) => a[Random.Range(0, a.Length)]; static readonly HashSet<string> taken = new HashSet<string>();
    public static string NewName(bool female) { if (women == null) { women = WOMEN.Split(' '); men = MEN.Split(' '); last = LAST.Split(' '); jobs = JOBS.Split(','); } for (int i = 0; ; i++) { var n = Pick(female ? women : men) + " " + Pick(last); if (i > 40 || taken.Add(n)) return n; } }
    public static Person Roll(bool female)
    {
        var q = new Person { id = "p" + System.Guid.NewGuid().ToString("N").Substring(0, 10), female = female, name = NewName(female), nature = (Nature)Random.Range(0, 8), seed = Random.Range(int.MinValue, int.MaxValue) };
        q.age = Mathf.Clamp(Mathf.RoundToInt(21 + Mathf.Pow(Random.value, 1.35f) * 45), 21, 65); q.job = q.age > 58 && Random.value < .4f ? "retired " + Pick(new[] { "teacher", "dealer", "pilot", "showman", "plumber", "judge" }) : Pick(jobs);
        float o = Random.value; int same = female ? 2 : 1, other = female ? 1 : 2; q.likes = o < .64f ? other : o < .76f ? same : o < .95f ? 3 : 0; q.mood = Random.Range(-14f, 14f); q.gun = Random.value < .7f ? Gun.Pistol : Gun.Smg; q.textAt = Time.time + Random.Range(90f, 240f); q.look = Outfit.Random(); return q;
    }
    // the colours somebody is really wearing (crowds share a set of ready-made looks)
    static readonly Dictionary<Material, Outfit> looks = new Dictionary<Material, Outfit>();
    public static Outfit LookOf(HumanBody h)
    {
        if (h.mat && looks.TryGetValue(h.mat, out var o)) return o; for (int i = 0; i < 700; i++) { var m = PeopleLook.Pooled(h.variant, 0, out var q); looks[m] = q; if (m == h.mat) return q; } return Outfit.Random();
    }
    public static Person Of(Ped p)
    {
        if (!p) return null; if (p.who != null) return p.who; var q = Roll(p.body.female); q.look = LookOf(p.body); q.mat = looks.ContainsKey(p.body.mat) ? p.body.mat : null; q.seed = p.lookSeed; q.style = p.lookStyle; q.ped = p; p.who = q; if (p.harms + p.scares > 0) { q.hits = p.harms; q.relation = Mathf.Clamp(-18 * p.harms - 6 * p.scares, -60, 0); } return q;
    }
    public static void Know(Person q) { if (q.known) return; q.known = true; if (!people.Contains(q)) people.Add(q); if (people.Count > 110) { Person w = null; foreach (var x in people) if (!x.number && !x.enemy && !x.story && !x.Alive && (w == null || Weight(x) < Weight(w))) w = x; if (w != null) people.Remove(w); } }
    public static Person Get(string id) => people.Find(x => x.id == id);
    public static bool Near(Person q) => Friends.Near(q, 12, 60);
    public static bool Into(Person q) => (q.likes & (G.player.body.female ? 2 : 1)) != 0;
    public static Color Tint(Person q) { int h = 17; foreach (char c in q.name) h = h * 31 + c; return Color.HSVToRGB(Mathf.Repeat(h * .0137f, 1), .55f, .92f); }
    public static string Word(Person q) { switch (q.nature) { case Nature.Friendly: return "friendly"; case Nature.Shy: return "shy"; case Nature.Proud: return "proud"; case Nature.Hot: return "hot-headed"; case Nature.Funny: return "funny"; case Nature.Romantic: return "romantic"; case Nature.Grumpy: return "grumpy"; default: return "easy-going"; } }
    public static string Key(Person q) => q.nature.ToString().ToLowerInvariant();
    public static string MoodWord(Person q) => q.mood < -12 ? "upset" : q.mood < -4 ? "a bit down" : q.mood < 6 ? "fine" : q.mood < 15 ? "in a good mood" : "in high spirits";
    public static string Standing(Person q)
    {
        if (q.dead) return "Passed away"; if (q.enemy) return q.told ? "Wants you dead" : "Hates you"; if (q.ped && Friends.crew.Contains(q)) return q.coming ? $"On the way, {Hud.Dist(Flat(q.ped.transform.position - G.PlayerPos).magnitude)}" : "With you"; if (Friends.date != null && Friends.date.q == q) return "Waiting for your date"; if (Wedding.now != null && Wedding.now.q == q) return "Waiting at the chapel"; string cross = q.argue > 0 ? ", cross with you" : ""; if (q.married) return (q.female ? "Your wife" : "Your husband") + cross; if (q.engaged) return "Engaged to you" + cross; if (q.partner) return (q.female ? "Girlfriend" : "Boyfriend") + (q.home ? ", lives with you" : "") + cross; if (q.dating) return "Dating" + cross; if (q.rival) { var l = Get(q.bond); return l != null ? "After " + l.First : "Rival"; } if (q.best) return "Best friend";
        return q.relation >= 75 ? "Good friend" : q.relation >= 40 ? "Friend" : q.relation >= 12 ? "Acquaintance" : q.relation <= -30 ? "Can't stand you" : q.relation <= -10 ? "Angry with you" : q.friend ? "Friend" : "Knows you";
    }
    // Their entry in your phone.
    public static Contact Card(Person q)
    {
        Know(q); if (q.contact != null && Contacts.Get(q.id) == q.contact) return q.contact; var c = Contacts.Get(q.id); if (c == null) { c = new Contact { id = q.id, name = q.name, female = q.female, kind = q.story ? "story" : "person", color = Tint(q) }; c.hidden = q.enemy && !q.told && !q.number; Contacts.Add(c); }
        c.status ??= () => Standing(q); c.options ??= _ => Friends.Options(q); c.onCall ??= _ => Friends.Answer(q); c.relation = q.shownR = q.relation; c.love = q.shownL = q.love; c.dead = q.dead; q.contact = c; return c;
    }
    // the phone may change a contact's opinion too (photos): both always show the same
    static void Sync(Person q) { var c = q.contact; if (c == null) return; if (c.relation != q.shownR) q.relation = Mathf.Clamp(q.relation + c.relation - q.shownR, -100, 100); if (c.love != q.shownL) q.love = Mathf.Clamp(q.love + c.love - q.shownL, 0, 100); c.relation = q.shownR = q.relation; c.love = q.shownL = q.love; }
    // where that person really stands (photos), null: nowhere near
    public static Transform Locate(Contact c) { if (c == null) return null; var q = Get(c.id); return q != null && q.Alive ? q.ped.transform : null; }
    // Their opinion of you changes.
    public static void Like(Person q, int rel, int love = 0)
    {
        if (q == null || q.dead) return; Sync(q); if (rel > 0 && q.nature == Nature.Grumpy) rel = Mathf.Max(1, rel - 1); if (rel < 0 && q.nature == Nature.Chill) rel = Mathf.Min(-1, rel * 3 / 4); q.relation = Mathf.Clamp(q.relation + rel, -100, 100); if (love != 0) q.love = Mathf.Clamp(q.love + love, 0, 100); q.mood = Mathf.Clamp(q.mood + rel * .8f, -30, 30);
        if (!q.known && Mathf.Abs(q.relation) >= 14) Know(q); Sync2(q); if (q.friend && q.relation < 15) { q.friend = false; if (Friends.crew.Contains(q)) Friends.Dismiss(q, "bye.cold"); } if (q.partner && (q.love < 20 || q.relation < -5)) { bool wed = q.married; Life.Part(q, true); if (q.contact != null && !q.dead) Contacts.Receive(q.contact, Lines.Get(wed ? "text.divorce" : "break.sad", q)); }
    }
    static void Sync2(Person q) { if (q.contact == null) return; q.contact.relation = q.shownR = q.relation; q.contact.love = q.shownL = q.love; }
    public static bool Befriend(Person q)
    {
        bool first = !q.number; q.number = q.friend = q.named = true; q.enemy = false; var c = Card(q); c.hidden = false; if (first) { Bus.Emit("friend.new", c); Notify.Push(q.name, "added to your phone", c.color); } Contacts.Changed(); return first;
    }

    // ------------------------------------------------------------------ for the story
    // a story person: a contact, and a body that can be put somewhere. They are knocked out instead of killed.
    public static Contact Make(string id, string name, bool female, Outfit look, Nature nature = Nature.Friendly)
    {
        var q = Get(id); if (q == null) { q = Roll(female); q.id = id; q.relation = 30; q.known = true; people.Add(q); } q.name = name; q.female = female; q.look = look; q.mat = null; if (look.style >= 0) q.style = look.style; q.nature = nature; q.story = q.essential = q.named = q.number = true; var c = Card(q); c.kind = "story"; return c;
    }
    public static Contact Make(string id, string name, bool female, Outfit look, string personality) { var n = Nature.Friendly; string w = (personality ?? "").ToLowerInvariant(); if (w.Contains("easy")) n = Nature.Chill; foreach (Nature x in System.Enum.GetValues(typeof(Nature))) if (w.Contains(x.ToString().ToLowerInvariant())) n = x; return Make(id, name, female, look, n); }
    public static Ped Body(string id, Vector3 pos, float yaw)
    {
        var q = Get(id); if (q == null) return null; if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out var h, 9, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = h.point.y; if (q.Alive && q.ped.Down) { Object.Destroy(q.ped.gameObject); q.ped = null; } if (!q.Alive) Ped.SpawnPerson(q, pos, yaw); else { if (q.ped.st == Ped.State.Ride) q.ped.Unseat(); q.ped.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); q.ped.Lead(); } Friends.crew.Remove(q); q.ped.mind.Set(Job.Stand); q.ped.mind.yaw = yaw; return q.ped;
    }
    public static void RemoveBody(string id) { var q = Get(id); if (q == null) return; Friends.crew.Remove(q); if (q.ped) Object.Destroy(q.ped.gameObject); q.ped = null; }
    public static void WalkTo(string id, Vector3 pos, float speed = 1.5f, System.Action then = null) { var q = Get(id); if (q != null && q.Alive) q.ped.Lead().GoTo(pos, speed, then); }
    public static void FollowPlayer(string id) { var q = Get(id); if (q == null) return; if (!q.Alive && !Friends.Near(q, 25, 60)) return; Friends.Join(q); }
    public static void StopFollow(string id) { var q = Get(id); if (q == null) return; Friends.crew.Remove(q); Friends.fighters.Remove(q.ped); if (q.Alive) { if (q.ped.st == Ped.State.Ride) q.ped.Unseat(); q.ped.Holster(); q.ped.Lead().Set(Job.Stand); } }
    public static void Say(string id, string line) { var q = Get(id); G.hud.Say(q != null ? q.name : id, line); if (q != null && q.Alive && q.ped.mind != null) q.ped.mind.Pose.Set(BodyPose.P.Chat, 1.4f + line.Length * .03f); }

    // ------------------------------------------------------------------ every frame
    static float scanT, aroundT = 30, lastHeat, bloody, crimeT, dropT; public static Ped Aimed; public static Ped target; static readonly List<Vector3> trail = new List<Vector3>();
    public static bool Notable => G && (G.wanted > 0 || bloody > 0 || G.health < 40); public static float StareRange => Notable ? 13 : 6.5f; public static bool Bloody => bloody > 0 || G.health < 40;
    public static bool Drawn => !G.player.InCar && !G.player.IsDown && !G.player.Swimming && G.player.gun != Gun.Fists && !Combat.Def(G.player.gun).thrown;      // a gun in your hand
    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return; if (!ready) Init(); if (bloody > 0) bloody -= dt; var pl = G.player;
        // breadcrumbs: whoever follows you can always come the way you came
        if (pl.InCar) trail.Clear(); else if (!pl.IsDown) { var p = pl.transform.position; if (trail.Count > 0 && (trail[trail.Count - 1] - p).sqrMagnitude > 150) trail.Clear(); if (trail.Count == 0 || Flat(trail[trail.Count - 1] - p).sqrMagnitude > .64f) { trail.Add(p); if (trail.Count > 160) trail.RemoveAt(0); } }
        Aimed = FindAimed(); scanT -= dt; if (scanT <= 0) { scanT = .25f; Scan(); } Around(dt); Talk.Tick(dt); Friends.Tick(dt); Days(dt); FindTarget(); G.hud.NpcTick(dt);
        var k = Keyboard.current; if (k != null && k.yKey.wasPressedThisFrame && !G.menu && !G.paused && !G.busy && !Talk.Active && !G.hud.Talking) PressY();
    }
    // small talk and life together: if anything goes wrong in there, the rest of the game goes on
    static void Days(float dt) { try { Love.Tick(dt); } catch (System.Exception x) { Debug.LogException(x); } try { Life.Tick(dt); Wedding.now?.Tick(dt); } catch (System.Exception x) { Debug.LogException(x); } try { Chatter.Tick(dt); } catch (System.Exception x) { Debug.LogException(x); } }
    // the talk key: answer a call, stop a witness, talk to whoever you look at
    public static void PressY() { if (Friends.ringing != null) { Friends.PickUp(); return; } if (target) Talk.Start(target); }
    public static bool Crumb(Vector3 from, out Vector3 at) { int n = 0; for (int i = trail.Count - 1; i >= 0 && n < 46; i -= 1 + n / 8, n++) if (Flat(trail[i] - from).sqrMagnitude < 2500 && Ped.Open(from, trail[i])) { at = trail[i]; return true; } at = from; return false; }
    static Ped FindAimed()
    {
        var pl = G.player; if (!Drawn || !pl.Aiming) return null; if (pl.Target && !pl.Target.Dead && Flat(pl.Target.transform.position - G.PlayerPos).magnitude < 14) return pl.Target; Ped best = null; float ba = 8; var e = G.PlayerPos + Vector3.up * 1.4f; var d = pl.AimPoint - e; foreach (var p in Ped.all) { if (!p || p.Dead || p.st == Ped.State.Ride) continue; var v = p.Chest - e; float m = v.magnitude; if (m > 9 || m < .3f) continue; float a = Vector3.Angle(d, v); if (a < ba) { ba = a; best = p; } } return best;
    }
    // the person you are looking at, close enough to talk to
    static void FindTarget()
    {
        target = null; var pl = G.player; if (pl.InCar || pl.IsDown || G.busy || G.menu || Talk.Active || G.hud.Talking || pl.Swimming || pl.Speed > 4.5f) return; var pp = G.PlayerPos; var cf = Flat(G.cam.transform.forward).normalized; float best = 1e9f;
        foreach (var p in Ped.all) { if (!p || !p.Civilian || p.Dead || p.Down || p.st == Ped.State.Ride || p.st == Ped.State.Cross || p.st == Ped.State.Panic || p.st == Ped.State.Cower || p.mind != null && (p.mind.job == Job.Fight || p.mind.job == Job.Flee || p.mind.job == Job.Scene && !p.mind.asleep && !Jobs.IsBoss(p))) continue; var v = Flat(p.transform.position - pp); float d = v.magnitude; if (d > (p.mind != null && p.mind.Facing ? 9.5f : 2.5f) || Mathf.Abs(p.transform.position.y - pp.y) > 1.4f) continue; float a = d < .5f ? 0 : Vector3.Angle(cf, v); if (a > 48) continue; float s = d + a * .035f; if (s < best) { best = s; target = p; } }
    }
    public static string TargetLabel()
    {
        if (!target) return null; var q = target.who; string n = q == null || !q.named && !q.known ? null : q.First; if (target.mind != null && target.mind.asleep) return "<b>Y</b>  Wake " + (n ?? "them"); if (target.mind != null && target.mind.job == Job.Call) return "<b>Y</b>  Stop the call"; if (Drawn && G.player.Aiming && (q == null || !q.Close) && !(target.foe)) return "<b>Y</b>  Rob" + (n != null ? " " + n : ""); if (target.mind != null && target.mind.job == Job.Confront) return "<b>Y</b>  Talk " + (n ?? "them") + " out of it"; return "<b>Y</b>  Talk" + (n != null ? " to " + n : "");
    }

    // ------------------------------------------------------------------ passers-by notice you
    public static void Bark(Ped p, string line, Color? c = null) { if (p && !p.Dead) G.hud.NpcBark(p, line, c ?? Color.white); }
    // somebody who only reacts to something for a moment, and may react to something else (not a friend, not the story's people)
    static bool Passing(Ped a) => a.Civilian && a.mind != null && !a.foe && !(a.who != null && (a.who.Close || a.who.story || a.who.enemy)) && (a.mind.job == Job.Call || a.mind.job == Job.Film || a.mind.job == Job.Stand || a.mind.job == Job.Chat || a.mind.job == Job.Leave || a.mind.job == Job.Go && a.mind.onTick != null);
    static int Count(Job j) { int n = 0; foreach (var p in Ped.all) if (p && p.mind != null && p.mind.job == j) n++; return n; }
    public static bool Sees(Ped p, Vector3 at) => Vector3.Angle(p.transform.forward, Flat(at - p.transform.position)) < 115 && !Physics.Linecast(p.transform.position + Vector3.up * 1.6f, at + Vector3.up * 1.3f, Game.GroundMask, QueryTriggerInteraction.Ignore);
    static void Scan()
    {
        var pl = G.player; Vector3 pp = G.PlayerPos; bool foot = !pl.InCar && !pl.IsDown && !G.busy; if (crimeT > 0) crimeT -= .25f; if (G.heat > lastHeat + .7f && !Aliens.Active) Crime(pp, G.heat - lastHeat); lastHeat = G.heat;
        // somebody is looking down your barrel
        if (Aimed && foot) { var a = Aimed; if (a.Free || Passing(a)) { if (Flat(a.transform.position - pp).magnitude < 9) HandsUp(a); } else if (a.mind != null && a.mind.job == Job.Follow && Time.time > a.noticeT) { a.noticeT = Time.time + 9; Friends.Line(a, "hang.aim"); Like(a.who, -2); } }
        tmp.Clear(); foreach (var p in Ped.all) if (p && p.Civilian && !p.Dead && (p.transform.position - pp).sqrMagnitude < 30 * 30) tmp.Add(p);
        foreach (var p in tmp)
        {
            if (!p) continue; var v = Flat(p.transform.position - pp); float d = v.magnitude; if (p.who != null) p.who.lastSeen = Time.time; if (!p.Free || Time.time < p.noticeT) continue; float now = Time.time;
            if (Aliens.Active && d < 26 && Random.value < .035f) { p.noticeT = now + 20; Bark(p, Lines.Get("bark.alien")); if (Random.value < .3f && Count(Job.Film) < 2 && Aliens.ship) { var m = p.Lead(); m.Set(Job.Film); m.span = Random.Range(5f, 8f); m.lookAt2 = Aliens.ship.transform.position; } continue; }
            if (!foot) continue; bool known = p.who != null && p.who.known;
            if (d < .62f && pl.Speed > 3.6f) { p.noticeT = now + 6; Bark(p, Lines.Get("bark.bump")); if (p.who != null) Like(p.who, -1); continue; }
            if (Drawn && !pl.Aiming && d < 6 && Sees(p, pp) && !(known && p.who.Close)) { p.noticeT = now + Random.Range(10f, 22f); float r = Random.value; if (r < .3f) { Bark(p, Lines.Get("bark.gun")); p.Panic(pp); } else if (r < .62f) { Bark(p, Lines.Get("bark.gun")); Away(p, pp); } continue; }
            if (Notable && d < 13 && d > 1.5f && Random.value < .22f && Sees(p, pp))
            {
                p.noticeT = now + Random.Range(16f, 30f); float r = Random.value; if (known && p.who.Close) { Bark(p, Lines.Get(G.wanted > 0 ? "hang.wanted" : "greet.bloody", p.who)); continue; }
                if (G.wanted > 0 && r < .3f && Count(Job.Film) < 2 && d > 4) { var m = p.Lead(); m.Set(Job.Film); m.lookAt2 = null; m.span = Random.Range(6f, 9.5f); if (Random.value < .7f) Bark(p, Lines.Get("bark.film")); }
                else if (r < .75f) { var m = p.Lead(); m.Set(Job.Stand); m.span = Random.Range(2.2f, 4f); if (Random.value < .55f) Bark(p, Lines.Get("bark.stare")); } else Away(p, pp); continue;
            }
            if (d < 2.6f && d > .7f && Sees(p, pp) && Vector3.Dot(p.transform.forward, -v.normalized) > .35f && Vector3.Dot(Flat(G.cam.transform.forward).normalized, v.normalized) > .2f)
            {
                p.noticeT = now + Random.Range(25f, 50f); if (known) { bool angry = p.who.enemy || p.who.relation < -8; Bark(p, Lines.Get(angry ? "bark.angry" : p.who.partner || p.who.dating ? "bark.love" : p.who.friend ? "bark.hello" : "bark.hi", p.who)); if (!angry) Pose(p, BodyPose.P.Wave, 1.5f); if (angry) Away(p, pp); else if (p.who.Close) { var m = p.Lead(); m.Set(Job.Stand); m.span = 5; } }
                else if (Random.value < .2f) { Bark(p, Lines.Get("bark.hi")); if (Random.value < .5f) Pose(p, BodyPose.P.Wave, 1.3f); }
            }
        }
    }
    public static void Pose(Ped p, BodyPose.P pose, float sec) => BodyPose.On(p.body).Set(pose, sec); public static void Pose(Player p, BodyPose.P pose, float sec) { if (!p.InCar && !p.IsDown) BodyPose.On(p.body).Set(pose, sec); }
    // steps out of the way and walks on quicker
    static void Away(Ped p, Vector3 from) { var m = p.Lead(); m.from = from; var o = Flat(p.transform.position - from).normalized; var q = p.transform.position + o * 3.5f + Vector3.Cross(Vector3.up, o) * Random.Range(-1.5f, 1.5f); m.GoTo(q, 2.1f, () => Release(p), .5f); m.onTick = () => { if (m.t > 3.5f) { m.onTick = null; Release(p); } }; }
    public static void HandsUp(Ped p) { var m = p.Lead(); bool call = m.job == Job.Call; m.Set(Job.Hands); Bark(p, Lines.Get(call ? "bark.callstop" : "bark.hands", p.who)); if (p.who != null) Like(p.who, -6); else p.scares++; if (Time.time > p.noticeT) { p.noticeT = Time.time + 8; if (Witnesses(p) > 0) G.AddHeat(2.2f, "BRANDISHING A WEAPON"); } }
    public static int Witnesses(Ped but) { int n = 0; foreach (var p in Ped.all) if (p && p != but && p.Free && Flat(p.transform.position - G.PlayerPos).magnitude < 16 && Sees(p, G.PlayerPos)) n++; return n; }
    // a crime has happened: one or two of those who saw it go for their phones
    static void Crime(Vector3 at, float heat)
    {
        if (crimeT > 0 || G.wanted >= 2) return; int calls = Count(Job.Call), want = heat > 8 ? 2 : 1; if (calls >= 2) return; float chance = G.wanted > 0 ? .2f : .6f; foreach (var p in Ped.all) { if (want <= 0) break; if (!p || !p.Civilian || p.mind != null || p.Dead || p.Down || p.OnWalk < 0 || p.st == Ped.State.Cross || p.who != null && p.who.Close) continue; float d = Flat(p.transform.position - at).magnitude; if (d < 5 || d > 34 || Physics.Linecast(p.transform.position + Vector3.up * 1.6f, at + Vector3.up * 1.3f, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; if (Random.value > chance) { if (Random.value < .12f) Bark(p, Lines.Get("bark.pole")); continue; } CallPolice(p, at); want--; crimeT = 9; }
    }
    public static void CallPolice(Ped p, Vector3 from) { var m = p.Lead(); m.from = from; m.Set(Job.Call); p.noticeT = Time.time + 25; if (Time.time > callTip) { callTip = Time.time + 45; G.hud.Toast("A WITNESS IS CALLING THE POLICE", new Color(1, .6f, .45f)); } }
    static float callTip;
    public static void Called(Ped p) { Bark(p, Lines.Get("bark.calldone"), new Color(1, .6f, .5f)); Bus.Emit("crime", "witness"); if (G.wanted == 0) G.AddHeat(Mathf.Max(4, 10.6f - G.heat), "A WITNESS CALLED THE POLICE"); else G.AddHeat(6); lastHeat = G.heat; }
    public static void Filmed(Ped p) { if (Random.value < .6f) { string n = p.who != null ? p.who.name : NewName(p.body.female), h = "@" + n.Split(' ')[0].ToLowerInvariant() + Random.Range(10, 99); Feed.Add(new Post { author = n, handle = h, text = Lines.Get("post.film"), color = Color.HSVToRGB(Random.value, .5f, .9f), likes = Random.Range(3, 400) }); if (G.wanted > 0 && Random.value < .5f) Feed.followers += Random.Range(1, 5); } }
    // the reaction is over: back to what they were doing
    public static void Release(Ped p) { if (!p || p.Dead) return; if (p.who != null && Friends.crew.Contains(p.who)) { Friends.Join(p.who); return; } p.Resume(); }

    // ------------------------------------------------------------------ what you do to them
    public static void OnHarm(Ped p, float dmg, bool byPlayer, Ped by)
    {
        if (!byPlayer || p.Alien || p.cop || p.hp <= 0) return; if (Flat(p.transform.position - G.PlayerPos).magnitude < 5) bloody = 25; if (!p.Civilian) return; bool free = p.mind == null && !p.Down && dmg < 25 && !Drawn;
        // a stranger: they only become somebody if something comes of it (they swing back, or they will not forget)
        if (p.who == null) { p.harms++; if (free && Random.value < .12f) { var x = Of(p); x.nature = Nature.Hot; Know(x); Brawl(p); if (Random.value < .4f) Friends.Grudge(x, 0); } else if (Random.value < (dmg > 25 ? .16f : .06f)) { var x = Of(p); Know(x); Friends.Grudge(x, 0); } return; }
        var q = p.who; q.hits++; bool close = q.Close; Like(q, dmg > 25 ? -30 : -18, dmg > 25 ? -25 : -14);
        if (Friends.date != null && Friends.date.q == q) Friends.date.Hit(); if (free && (q.nature == Nature.Hot && Random.value < .6f || q.nature == Nature.Proud && Random.value < .25f)) { Know(q); Brawl(p); return; }
        if (close) return; if (Random.value < (dmg > 25 ? .4f : .16f) + (q.nature == Nature.Hot ? .2f : 0)) Friends.Grudge(q, 0);
    }
    // dragged out of their own car
    public static void Jacked(Ped p) { var G0 = G; if (!G0 || !G0.started || !G0.player || Flat(p.transform.position - G0.PlayerPos).magnitude > 8) return; p.harms++; Friends.Later(.6f, () => Bark(p, Lines.Get("bark.car"), new Color(1, .75f, .6f))); if (Random.value < .12f) { var q = Of(p); Know(q); Friends.Grudge(q, 0); } }
    // swings back
    public static void Brawl(Ped p) { var q = Of(p); var m = p.Lead(); p.gun = Gun.Fists; p.foe = true; m.Fight(null, true); Bark(p, Lines.Get("insult.fight", q), new Color(1, .7f, .6f)); }
    public static void OnDeath(Ped p, bool byPlayer)
    {
        if (p.Alien) return; if (byPlayer && Flat(p.transform.position - G.PlayerPos).magnitude < 6) bloody = 40; if (Talk.ped == p) Talk.Break(); Friends.fighters.Remove(p); var q = p.who; if (byPlayer && p.Civilian && !p.foe) Friends.Shocked(p); if (q != null) { q.dead = q.known; q.ped = p; if (byPlayer) Life.Killed(q); Friends.Died(q, byPlayer); if (q.contact != null) { q.contact.dead = true; Contacts.Changed(); } } if (byPlayer && p.Civilian && (q == null || !q.enemy && !p.foe) && Random.value < .14f) Friends.Avenger(q);
    }

    // ------------------------------------------------------------------ the people you know live here too
    public static bool Hidden(Vector3 around, float rmin, float rmax, out Vector3 pos, out float yaw)
    {
        pos = around; yaw = 0; for (int i = 0; i < 26; i++) { if (!World.RandomWalkNear(around, rmin, rmax, out int w, out float s)) continue; var q = World.walks[w].Eval(s, out var tan); q.y = World.CURB; float d = Flat(q - around).magnitude; if (d < rmin * .8f || d > rmax * 1.3f || G.NpcSees(q) && i < 24 || World.Lake(q)) continue; pos = q; yaw = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg; return true; } return false;
    }
    // Out of sight, and with a way to walk to `around` that is not too long: along the sidewalks (the shortest of a few), or straight
    // across open ground. Nowhere inside a building, nowhere behind water or a wall.
    static Vector3 noneAt; static float noneT, noneR;
    public static bool HiddenAny(Vector3 around, float rmin, float rmax, out Vector3 pos, out float yaw)
    {
        pos = around; yaw = 0; if (Time.time < noneT && noneR == rmin * 1000 + rmax && (noneAt - around).sqrMagnitude < 9) return false; var pl = G.player; float slack = pl.InCar && Flat(pl.car.transform.position - around).magnitude < 4 ? pl.car.halfLength + 1 : .5f, best = rmax * 1.7f + 20; int good = 0, none = 0, tried = 0; bool street = around.y < 2.5f, walks = street && World.SnapToWalk(around, 60, out int w1, out float s1) && World.OpenWay(Kerb(w1, s1), around, slack);
        for (int i = 0; street && i < 44 && good < 5 && none < 5 && tried < 18; i++)
        {
            if (!World.RandomWalkNear(around, rmin, rmax, out int w, out float s)) { none++; continue; } var q = World.walks[w].Eval(s, out var tan); q.y = World.CURB; float d = Flat(q - around).magnitude; if (d < rmin * .8f || d > rmax * 1.3f || World.Lake(q) || World.Built(q) || G.NpcSees(q)) continue;
            tried++; float L = walks ? World.FootWay(q, around, best, slack) : d < best && d < 41 && World.OpenWay(q, around, slack) ? d : -1; if (L < 0) continue; good++; best = L; pos = q; yaw = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg;
        }
        if (good > 0) return true;
        for (int i = 0; i < 60; i++) { float a = Random.value * 6.283f, r = Mathf.Lerp(Mathf.Min(rmin, 34), Mathf.Min(rmax, 40), Random.value * Random.value); if (!World.Floor(around + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r, around.y, 2.6f, out var g) || World.Built(g) || G.NpcSees(g) || !World.OpenWay(g, around, slack)) continue; pos = g; var v = Flat(around - g); yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; return true; }
        noneT = Time.time + 1.2f; noneAt = around; noneR = rmin * 1000 + rmax; return false;
    }
    static Vector3 Kerb(int w, float s) { var q = World.walks[w].Eval(s, out _); q.y = World.CURB; return q; }
    // close by and in the open, if possible where the camera does not look: for somebody who has to turn up now
    public static bool Beside(Vector3 at, float rmin, float rmax, out Vector3 pos, out float yaw, out bool seen)
    {
        pos = at; yaw = 0; seen = true; bool any = false; for (int i = 0; i < 48; i++) { var q = at + Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * Mathf.Lerp(rmin, rmax, i * 7 % 10 / 9f); if (!World.Floor(q, at.y, 1.5f, out var g) || Mathf.Abs(g.y - at.y) > 1 || !World.OpenWay(g, at)) continue; bool s = G.NpcSees(g); if (any && s) continue; any = true; pos = g; seen = s; var v = Flat(at - g); yaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; if (!s) return true; } return any;
    }
    static void Around(float dt)
    {
        dropT -= dt; if (dropT <= 0) { dropT = 1.5f; foreach (var q in people) { Sync(q); if (!q.ped) { q.ped = null; continue; } if (q.ped.Dead || q.ped.Down || q.ped.st == Ped.State.Ride) continue; float d = Flat(q.ped.transform.position - G.PlayerPos).magnitude; bool loose = q.ped.mind == null || q.ped.mind.job == Job.Leave || q.ped.mind.job == Job.Flee; if (loose && (d > 150 || d > 60 && q.ped.mind != null && q.ped.mind.job == Job.Leave) && !G.NpcSees(q.ped.transform.position)) { Object.Destroy(q.ped.gameObject); q.ped = null; } } }
        aroundT -= dt; if (aroundT > 0) return; aroundT = Random.Range(35f, 75f); if (G.busy || G.wanted >= 2 || Aliens.Active || Friends.date != null) return; int bodies = 0; foreach (var q in people) if (q.Alive) bodies++; if (bodies >= 3) return;
        Person pick = null; float tot = 0; foreach (var q in people) { if (q.dead || q.Alive || q.story || q.enemy || q.rival || Wedding.now != null && Wedding.now.q == q || Friends.Busy(q)) continue; float w = 1 + Mathf.Max(0, q.relation) * .06f + q.love * .05f; tot += w; if (Random.value * tot < w) pick = q; } if (pick == null || !Hidden(G.PlayerPos, 38, 105, out var pos, out float yaw)) return; Ped.SpawnPerson(pick, pos, yaw).Resume();
    }
}

// Runs the people's coroutines, and keeps your gun up while you hold somebody up.
[DefaultExecutionOrder(45)]
public class NpcHost : MonoBehaviour
{
    void LateUpdate() { var G = Game.I; if (!G || !G.player || !G.started || !Talk.Active || !Talk.holdup || !Talk.ped || G.player.InCar || G.player.IsDown) return; var a = G.player.armed; a.aiming = true; a.aimPoint = Talk.ped.Chest; }
}

public partial class Game { public bool NpcSees(Vector3 p) => cam && InView(p); public int NpcRoad(Vector3 p, float a, float b) => HiddenEdge(p, a, b); }
