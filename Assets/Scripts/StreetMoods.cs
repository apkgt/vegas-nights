using System.Collections.Generic;
using UnityEngine;

// Drivers with tempers. Sit at a green light with somebody behind you: a honk, a shout, a long honk, and then the driver behind gets
// out, walks up to your door, pulls you out of your car and onto the road, and goes back and drives on. Drivers stuck in a jam
// honk, and some of them say what they think about it. Rides have conversations of several steps (RideTalk, below).
public static class StreetMoods
{
    static Game G => Game.I;
    public static int Honks, PullOuts, Stepped, JamLines, JamHonks; public static bool PullOutOn = true; public static float GreenIdle => idleT; public static int MadStage => madStage;
    static float idleT, sayT, scanT, reT, madT; static int stage, madStage; static Car behind, madCar, madTarget; static Ped mad;
    static readonly Dictionary<Car, float> still = new Dictionary<Car, float>(); static readonly List<Car> gone = new List<Car>();
    static readonly string[] GREEN1 = { "Hey! It's green!", "Green means go, buddy!", "Hello? The light is green!", "Any day now!" };
    static readonly string[] GREEN2 = { "MOVE! It's GREEN!", "Are you asleep up there?", "Put the phone down and DRIVE!", "Unbelievable. Every single day." };
    static readonly string[] OUT = { "That's it. I'm getting out.", "Okay. You asked for it.", "Right. Stay there. I'm coming over." };
    static readonly string[] YANK = { "Out! Out of the car! Some of us have places to be!", "Get OUT! Go sleep on the sidewalk!", "You want to park? Park on the sidewalk!" };
    static readonly string[] GAVEUP = { "Oh, NOW you go. Unbelievable!", "Yeah, drive away! Coward!", "Finally! Thank you SO much!" };
    static readonly string[] AFTER = { "And stay out!", "Have a nice day!", "Learn to drive!" };
    static readonly string[] JAM = { "Come ON!", "Is there an accident up there or what?", "I'm going to be late. Again.", "Every day the same thing!", "Who taught these people to drive?", "I could walk faster than this.", "Unbelievable, this traffic.", "Move it, move it, move it!" };

    public static void Init() { if (mad) Object.Destroy(mad.gameObject); mad = null; madCar = madTarget = behind = null; madStage = stage = 0; idleT = 0; still.Clear(); Honks = PullOuts = Stepped = JamLines = JamHonks = 0; }
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player || G.paused) return; sayT -= dt;
        if (madStage > 0) Mad(dt); else Green(dt);
        if ((scanT -= dt) <= 0) { scanT = 1; Jams(1); }
    }
    static string Pick(string[] a) => a[Random.Range(0, a.Length)];
    static float D(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    static bool Shout(string who, string line, Vector3 at, bool force = false)
    {
        if (!force && (sayT > 0 || G.hud.Talking) || (at - G.PlayerPos).sqrMagnitude > 45 * 45) return false; sayT = 3.5f; G.hud.Say(who, line, 2.6f); return true;
    }

    // ------------------------------------------------------------------ a green light, and you are not moving
    public static bool AtGreen(Car c)
    {
        var p = c.transform.position; int e = World.NearestEdge(p, 7, true, 5, out float t, out _); if (e < 0) return false; var E = World.edges[e];
        if (Vector3.Dot(c.transform.forward, E.dir) < .75f) { if (E.rev < 0) return false; E = World.edges[E.rev]; t = E.len - t; if (Vector3.Dot(c.transform.forward, E.dir) < .75f) return false; }
        return E.sig >= 0 && E.len - t < 30 && World.Signal(E) == 0;
    }
    public static bool CarAhead(Car c)
    {
        var f = c.transform.forward; var r = c.transform.right; foreach (var o in Car.all) { if (!o || o == c) continue; var d = o.transform.position - c.transform.position; float a = Vector3.Dot(d, f); if (a > 1 && a < 12 && Mathf.Abs(Vector3.Dot(d, r)) < 2.2f) return true; }
        foreach (var s in Semis.all) if (s) { var d = s.transform.position - c.transform.position; float a = Vector3.Dot(d, f); if (a > 1 && a < 18 && Mathf.Abs(Vector3.Dot(d, r)) < 2.4f) return true; }
        return false;
    }
    public static Car Behind(Car c)
    {
        Car best = null; float bd = 15; var f = c.transform.forward; var r = c.transform.right;
        foreach (var o in Car.all)
        {
            if (!o || o == c || !o.ai || o.ai.mode != CarAI.Mode.Traffic || o.ai.parked || o.police || !o.driver || o.dead || Mathf.Abs(o.Speed) > 1.5f) continue;
            var d = c.transform.position - o.transform.position; float a = Vector3.Dot(d, f); if (a > 3 && a < bd && Mathf.Abs(Vector3.Dot(d, r)) < 2.2f && Vector3.Dot(o.transform.forward, f) > .8f) { bd = a; best = o; }
        }
        return best;
    }
    static void Green(float dt)
    {
        var pl = G.player; var c = pl.Driving ? pl.car : null; Car b = null;
        if (c && Mathf.Abs(c.Speed) < 1 && G.wanted == 0 && !G.hud.Talking && !c.police && AtGreen(c) && !CarAhead(c)) b = Behind(c);
        if (!b) { idleT = Mathf.Max(0, idleT - dt * 3); if (idleT <= 0) { stage = 0; behind = null; } return; }
        if (b != behind) { behind = b; if (stage > 1) stage = 1; }
        idleT += dt;
        if (stage == 0 && idleT > 2.5f) { stage = 1; b.ai.Honk(); Honks++; Shout("DRIVER BEHIND", Pick(GREEN1), b.transform.position); }
        else if (stage == 1 && idleT > 5.5f) { stage = 2; b.ai.Honk(); Honks++; Shout("DRIVER BEHIND", Pick(GREEN2), b.transform.position, true); }
        else if (stage == 2 && idleT > 7.5f) { stage = 3; b.ai.Honk(); Honks++; }
        else if (stage == 3 && idleT > 10f && PullOutOn) { stage = 4; GetOut(b, c); }
    }
    // the driver behind gets out (the body in the seat becomes a person on foot) and walks to your door
    public static void GetOut(Car b, Car target)
    {
        if (!b || !target || madStage > 0) return; var d = b.driver; bool fem = d ? d.female : Random.value < .4f; var at = Ped.DoorAt(b, 0);
        if (Physics.Raycast(at + Vector3.up * 2, Vector3.down, out var h, 6, Game.GroundMask, QueryTriggerInteraction.Ignore)) at.y = h.point.y; else at.y = b.transform.position.y - .4f;
        if (d) Object.Destroy(d.gameObject); b.driver = null; if (b.ai) b.ai.parked = true;
        mad = Ped.SpawnPerson(Npcs.Roll(fem), at, b.transform.eulerAngles.y - 90); madCar = b; madTarget = target; madStage = 1; madT = 0; reT = 0; Stepped++;
        Sfx.At(Sfx.DoorOpen, at, .8f, 1, 40); Sfx.At(Sfx.DoorClose, at, .9f, 1, 40, .55f); Shout("DRIVER BEHIND", Pick(OUT), at, true);
        Debug.Log($"[MOODS] the driver behind got out at {at}");
    }
    static void Mad(float dt)
    {
        madT += dt; reT -= dt; var pl = G.player;
        if (!mad || mad.Dead || mad.st == Ped.State.Panic || mad.st == Ped.State.Cower || mad.st == Ped.State.Knocked || mad.st == Ped.State.GetUp || !madCar) { Abandon(); return; }
        if (madStage == 1)
        {
            // still sitting there? then the door; otherwise give up and shout after them
            bool sitting = pl.Driving && pl.car == madTarget && madTarget && Mathf.Abs(madTarget.Speed) < 2.5f;
            if (!sitting) { madStage = 3; madT = 0; reT = 0; Npcs.Bark(mad, Pick(GAVEUP), new Color(1, .75f, .6f)); Shout("ANGRY DRIVER", Pick(GAVEUP), mad.transform.position, true); return; }
            var door = Ped.DoorAt(madTarget, 0); if (reT <= 0) { reT = 1; mad.mind.GoTo(door, 3.4f, null, 1.0f); }
            if (D(mad.transform.position, door) < 1.7f || madT > 16) Yank();
        }
        else if (madStage == 2) { if (madT > 1.8f) { madStage = 3; madT = 0; reT = 0; Npcs.Bark(mad, Pick(AFTER), new Color(1, .75f, .6f)); } else mad.Turn(G.player.transform.position, dt); }
        else if (madStage == 3)
        {
            var door = Ped.DoorAt(madCar, 0); if (reT <= 0) { reT = 1; mad.mind.GoTo(door, 2.4f, null, 1.0f); }
            if (D(mad.transform.position, door) < 1.6f || madT > 30)
            {
                // back in and away: the person on foot is the driver again
                mad.Sit(madCar, 0); madCar.driver = mad.body; if (madCar.ai) madCar.ai.parked = false; Debug.Log("[MOODS] the angry driver is back in their car");
                mad = null; madCar = madTarget = null; madStage = 0; stage = 0; idleT = 0; behind = null;
            }
        }
    }
    static void Yank()
    {
        var pl = G.player; var c = madTarget; string line = Pick(YANK); Npcs.Bark(mad, line, new Color(1, .7f, .6f)); Shout("ANGRY DRIVER", line, mad.transform.position, true);
        if (pl.Driving && pl.car == c)
        {
            pl.ExitCar(true);
            if (!pl.InCar) { var push = pl.transform.position - mad.transform.position; push.y = 0; if (push.sqrMagnitude < .01f) push = -c.transform.right; pl.Collapse(push.normalized * 3.4f + Vector3.up * 1.1f, false); Sfx.At(Sfx.Punch, pl.transform.position, .7f, .8f, 30); G.rig.shake = Mathf.Max(G.rig.shake, .25f); PullOuts++; Debug.Log("[MOODS] pulled the player out at a green light"); }
        }
        madStage = 2; madT = 0;
    }
    static void Abandon() { if (madCar && madCar.ai && mad && !mad.Dead) madCar.ai.parked = false; mad = null; madCar = madTarget = null; madStage = 0; stage = 0; idleT = 0; behind = null; }

    // ------------------------------------------------------------------ jams: honks and words
    static void Jams(float dt)
    {
        var pp = G.PlayerPos; gone.Clear(); foreach (var kv in still) if (!kv.Key || (kv.Key.transform.position - pp).sqrMagnitude > 90 * 90) gone.Add(kv.Key); foreach (var k in gone) still.Remove(k);
        foreach (var c in Car.all)
        {
            if (!c || !c.ai || c.ai.mode != CarAI.Mode.Traffic || c.ai.parked || c.dead || c == G.player.car || !c.driver) continue; if ((c.transform.position - pp).sqrMagnitude > 70 * 70) continue;
            bool red = c.ai.edge >= 0 && c.ai.edge < World.edges.Count && World.edges[c.ai.edge].sig >= 0 && World.Signal(World.edges[c.ai.edge]) != 0; bool stuck = Mathf.Abs(c.Speed) < .5f && !c.ai.waiting && !red; still.TryGetValue(c, out float t); t = stuck ? t + dt : 0; still[c] = t;
            if (t > 9 && Random.value < .16f) { c.ai.Honk(); JamHonks++; if (Random.value < .4f && Shout("DRIVER", Pick(JAM), c.transform.position)) JamLines++; }
        }
    }
}

// Conversations of several steps for rides: the passenger (or the cab driver) says something, you pick an answer, they answer
// that, and the talk goes on from where your answer took it. Each answer changes the mood of the ride.
public static class RideTalk
{
    public class Reply { public string say, answer; public float mood; public int next; }
    public class Step { public string line; public Reply[] replies; }
    public class Convo { public string topic; public Step[] steps; }
    public static int Started, Steps, Answers;
    static Reply R(string say, float mood, int next, string answer = null) => new Reply { say = say, mood = mood, next = next, answer = answer };
    static Step S(string line, params Reply[] r) => new Step { line = line, replies = r };
    static Convo C(string topic, params Step[] s) => new Convo { topic = topic, steps = s };

    // passengers in your cab
    public static readonly Convo[] FARES =
    {
        C("rent", S("Can I tell you something? I just lost my rent at the tables. All of it.", R("\"Ouch. How much?\"", .04f, 1), R("\"Everybody loses here. That's the business.\"", .01f, 1, "\"Yeah. Doesn't help.\""), R("\"Maybe don't gamble the rent.\"", -.06f, 2, "\"Wow. Thanks. Very helpful.\"")),
                  S("Eight hundred dollars. Do I tell my sister? She lent me half of it.", R("\"Tell her tonight. It only gets worse.\"", .06f, 2, "\"You're right. Ugh. You're right.\""), R("\"Win it back first, then tell her.\"", -.02f, 2, "\"That's what I said last time...\"")),
                  S("Different question. Anywhere open that sells pancakes at this hour?", R("\"The diner by the motel. Best in town.\"", .05f, -1, "\"Pancakes. My saviour. Thank you.\""), R("\"No idea. I just drive.\"", -.01f, -1, "\"Fair enough.\""))),
        C("first", S("First time in the city! What should I see?", R("\"The fountains at night. Free and beautiful.\"", .05f, 1), R("\"The desert. Drive out at sunrise.\"", .05f, 1), R("\"The inside of your hotel room. Sleep.\"", -.02f, 1, "\"Boring! I didn't fly here to sleep.\"")),
                   S("And where do locals eat? Not the tourist places.", R("\"The taco truck by the gas station. Trust me.\"", .06f, 2, "\"Writing that down.\""), R("\"Locals eat at the buffet like everyone.\"", 0, 2, "\"Really? Huh.\"")),
                   S("You're a good guide. Do you do tours?", R("\"For the right tip, I do everything.\"", .04f, -1, "\"Ha! Noted.\""), R("\"Just driving, sorry.\"", .01f, -1, "\"Your loss. I'd have paid.\""))),
        C("lights", S("Don't laugh. Last week I saw lights over the desert. Moving in a triangle.", R("\"I've seen them too.\"", .06f, 1, "\"I KNEW it. I knew I wasn't crazy.\""), R("\"Probably planes from the airport.\"", -.01f, 1, "\"Planes don't stop in the air, my friend.\""), R("\"How much had you had to drink?\"", -.05f, -1, "\"...Just drive.\"")),
                    S("My cousin says the government knows. Do you think they know?", R("\"They know everything.\"", .04f, 2, "\"Exactly what I said.\""), R("\"The government can't find its own keys.\"", .05f, 2, "\"Ha! True, true.\"")),
                    S("If they ever land, I'm going up to say hello. Somebody should be polite.", R("\"Bring cookies.\"", .05f, -1, "\"Cookies! Universal language. Brilliant.\""), R("\"I'll be driving the other way.\"", .02f, -1, "\"Coward. Smart coward.\""))),
        C("wedding", S("We're getting married. Tonight. Nobody knows, not even our parents.", R("\"Congratulations!\"", .06f, 1, "\"Thank you! I'm shaking!\""), R("\"Tonight? Are you sure about this?\"", -.01f, 1, "\"No! Yes! I think so!\"")),
                     S("Should I tell my mother before or after?", R("\"After. Then she can't stop you.\"", .04f, 2, "\"Devious. I like it.\""), R("\"Before. She'll find out anyway.\"", .03f, 2, "\"She does always find out...\"")),
                     S("Hey... would you be our witness? It takes ten minutes.", R("\"Sure, why not.\"", .08f, -1, "\"Really?! Best driver in the world!\""), R("\"Can't, I'm working.\"", 0, -1, "\"Of course. Worth a try!\""))),
        C("interview", S("Job interview in the morning. Casino floor manager. I'm terrified.", R("\"You'll be fine. Just be yourself.\"", .04f, 1, "\"Myself is the problem.\""), R("\"What's the worst that can happen?\"", .02f, 1, "\"They laugh me out of the building?\"")),
                       S("Can I practise on you? 'Why do you want this job?' ...See? I freeze.", R("\"Say you love people and hate cheaters.\"", .06f, 2, "\"Love people, hate cheaters. Okay. Okay!\""), R("\"Say it's the money. Honesty works.\"", .01f, 2, "\"Bold. Maybe too bold.\"")),
                       S("If I get it, I'm taking your cab every day.", R("\"Deal. You get a discount.\"", .05f, -1, "\"We'll shake on it later. Eyes on the road!\""), R("\"Ask for me by name.\"", .03f, -1, "\"I will. Wait... what's your name?\""))),
        C("band", S("Can you put some music on? Anything but country.", R("Turn the radio up", .03f, 1, "\"Oh, I love this one.\""), R("\"My cab, my music.\"", -.04f, 1, "\"Fine. Fine. Your cab.\"")),
                  S("I used to sing in a band, you know. We almost had a record deal.", R("\"What happened?\"", .05f, 2), R("\"Almost. Story of this town.\"", .02f, 2, "\"Ha. Isn't it.\"")),
                  S("The drummer married the producer's daughter and moved to Florida. True story.", R("\"Sing me something.\"", .06f, -1, "\"Hm hm hmmm... no. Out of practice. Next ride.\""), R("\"Classic drummer.\"", .04f, -1, "\"Right?! Thank you!\""))),
    };
    // the cab driver, when you take a taxi
    public static readonly Convo[] CABBIE =
    {
        C("why", S("Can I ask you something? Why does everybody come here?", R("To get rich.", 0, 1, "Ha. Nobody gets rich. Except the buildings."), R("To forget something.", 0, 1, "That I understand."), R("I live here.", 0, 1, "A local! Rare as rain.")),
                 S("My daughter wants me to stop driving. Says it's dangerous. Is it dangerous?", R("Depends who's on the road.", 0, 2, "People like you, you mean? I'm joking. Mostly."), R("Not with you driving.", 0, 2, "That's what I tell her!")),
                 S("So here's my plan: two more years, then a little boat on the lake.", R("Sounds perfect.", 0, -1, "It will be. No traffic on a lake."), R("You'll miss the road.", 0, -1, "Maybe. Don't tell my daughter."))),
        C("parrot", S("Strangest fare I ever had: a man in a gold suit with a parrot. Want to hear?", R("Go on.", 0, 1), R("Maybe later.", 0, -1, "Your loss. It's a great story.")),
                    S("He paid me to drive in circles for an hour. The parrot kept saying 'left, left'.", R("Did you go left?", 0, 2, "Every time. You don't argue with a parrot."), R("That's not true.", 0, 2, "Swear on my cab.")),
                    S("Next morning I see him on the news. Biggest jackpot of the year.", R("The parrot was lucky.", 0, -1, "That's what I said! Should've kept the parrot."), R("Did he tip you?", 0, -1, "A sunflower seed. One."))),
        C("green", S("This traffic. You in a hurry?", R("Yes, very.", 0, 1, "Then hold on. I know a road."), R("No, take your time.", 0, 1, "A patient person. Beautiful.")),
                   S("You know why it's slow? People sit at green lights looking at their phones.", R("Honk at them.", 0, 2, "I do. Some people get out and want to fight."), R("Same everywhere.", 0, 2, "Not like here. Here it's an art.")),
                   S("Once a guy behind me got out and pulled the driver in front right out of the car. At a green light!", R("Did you stop him?", 0, -1, "Me? I drove around. The meter was running."), R("Good for him.", 0, -1, "Ha! Don't say that too loud."))),
    };
    static int lastFare = -1, lastCab = -1;
    public static Convo Pick(bool cabbie) { var a = cabbie ? CABBIE : FARES; int last = cabbie ? lastCab : lastFare; int i = Random.Range(0, a.Length); if (i == last && a.Length > 1) i = (i + 1) % a.Length; if (cabbie) lastCab = i; else lastFare = i; Started++; return a[i]; }

    // in a taxi the player is a passenger, so the talk window can stay open while the cab drives
    public static void RunTaxi(string who, Convo c, int i, System.Func<bool> still)
    {
        var G = Game.I; if (c == null || i < 0 || i >= c.steps.Length || !still()) return; if (G.hud.Talking) { Friends.Later(3, () => RunTaxi(who, c, i, still)); return; }
        var st = c.steps[i]; Steps++; var o = new List<(string, System.Action)>();
        foreach (var r in st.replies) { var q = r; o.Add((q.say, () => { Answers++; if (!string.IsNullOrEmpty(q.answer)) G.hud.Say(who, q.answer); if (q.next >= 0) Friends.Later(string.IsNullOrEmpty(q.answer) ? 1.5f : 4.5f, () => RunTaxi(who, c, q.next, still)); })); }
        G.hud.Talk(who, st.line, o);
    }
}
