using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// One strange thing. uses: how often it works (keep: it stays yours); span: how long one use lasts; world: it changes time itself, so it is
// off while you play with others; foot: not from the driver's seat.
public class Odd
{
    public string id, name, text, stats, how; public int price, uses = 1, danger, seller; public bool small = true, keep, world, foot; public float span; public string[] reviews;
    public string Amount => keep ? "yours for good" : uses == 1 ? "works once" : $"works {uses} times";
}

// The strange things from Neap: what there is, what you have, what is running, and the few numbers the rest of the game asks for
// (how heavy you are, whether anybody can see you). What they look like in the world is in OddWorld, on the screen in HudOdd.
public static class Oddities
{
    static Game G => Game.I; static Player P => Game.I.player;
    public static readonly Odd[] ALL =
    {
        new Odd { id = "boots", name = "Featherfoot Boots", price = 3800, uses = 3, span = 180, danger = 1, seller = 1, foot = true, text = "Gravity signed a waiver. Jump like the moon is watching, land like a letter.", stats = "Low gravity, three minutes a pair", how = "Put them on and jump.", reviews = new[] { "tall_tina|5|I touched a traffic light. It said hello.", "gravity_gus|2|Bought them used. They remember things." } },
        new Odd { id = "jet", name = "Skyhook Two", price = 18500, keep = true, danger = 4, seller = 1, small = false, foot = true, text = "A jetpack. There was a Skyhook One. Do not ask about the Skyhook One.", stats = "Hold Space to fly. Forty seconds a tank, fills up on the ground", how = "Strap it on, hold Space.", reviews = new[] { "skyhook_one_owner|1|Roof. Gone. Roof gone.", "pigeon_77|5|Finally somebody else up here." } },
        new Odd { id = "cloak", name = "Nobody's Coat", price = 7500, uses = 4, span = 45, danger = 2, seller = 0, text = "Found on a hook in an empty room. Nobody wore it. Nobody sees you in it.", stats = "Unseen for 45 seconds, until you shoot", how = "Nobody sees you until you shoot.", reviews = new[] { "who_said_that|5|.", "coat_check_carl|4|Lost it. It was on me." } },
        new Odd { id = "drops", name = "Molasses Drops", price = 900, uses = 5, span = 12, world = true, danger = 2, seller = 2, text = "One drop in each eye. The world forgets to hurry for a while.", stats = "Everything slows down for 12 seconds", how = "The world runs slow.", reviews = new[] { "slow_moe|5|I finished a burger between two raindrops.", "eye_doctor|1|Why would you put that in there." } },
        new Odd { id = "jammer", name = "Static Box", price = 4200, uses = 3, span = 90, danger = 2, seller = 2, text = "A police scanner that talks back. They hear whale songs and look for you in the wrong street.", stats = "The police lose you for 90 seconds", how = "They only find you when they trip over you.", reviews = new[] { "unit_12|1|Who is playing whales on channel four.", "not_unit_12|5|Whales forever." } },
        new Odd { id = "papers", name = "A New You", price = 5500, uses = 1, danger = 2, seller = 0, text = "Mask, hair, passport, library card. You have always been called Desmond.", stats = "Your stars go as soon as you are out of sight", how = "Get out of sight and you are somebody else.", reviews = new[] { "desmond|5|Best decision I never made.", "also_desmond|4|We should form a club." } },
        new Odd { id = "night", name = "Pocket Night", price = 2600, uses = 4, world = true, danger = 2, seller = 0, text = "A little night in a velvet bag. Open it and the sky flips over.", stats = "Day becomes night, night becomes day", how = "The sky turns over.", reviews = new[] { "rooster_ron|1|I have crowed nine times today.", "insomniac_ida|5|Good night. And again." } },
        new Odd { id = "egg", name = "Warm Egg", price = 6400, uses = 1, danger = 3, seller = 0, small = false, foot = true, text = "It is warm. It was warm when they found it in the ice. Put it down somewhere soft and wait.", stats = "Hatches after two minutes. Follows you and lights the way", how = "Put it down and wait two minutes.", reviews = new[] { "new_mom_jen|5|She has his eyes. All of them.", "omelette_ollie|1|Do NOT." } },
        new Odd { id = "box", name = "DO NOT OPEN", price = 666, uses = 1, danger = 5, seller = 1, foot = true, text = "It says DO NOT OPEN on all six sides. And on the inside, somebody told us.", stats = "Twelve things can happen. Three are fine", how = "You were told not to.", reviews = new[] { "curious_cat|1|Opened it.", "curious_cats_widow|3|He opened it." } },
        new Odd { id = "printer", name = "Copycat Press", price = 4000, uses = 4, danger = 3, seller = 2, foot = true, small = false, text = "Prints money in your kitchen. The portraits look a bit surprised.", stats = "About twelve hundred a run. Sometimes somebody notices", how = "Put it down and look innocent.", reviews = new[] { "banker_bob|1|Please stop.", "surprised_portrait|5|Oh!" } },
        new Odd { id = "tow", name = "Tow Saucer", price = 9800, uses = 5, danger = 4, seller = 0, text = "A remote with one button. Something small and round picks up the next car and sets it down in front of you.", stats = "Brings you the next car through the air", how = "The next car is yours in a moment.", reviews = new[] { "parked_paul|1|I was IN it.", "lazy_larry|5|Never walked again." } },
        new Odd { id = "serum", name = "Candor No. 9", price = 750, uses = 3, danger = 1, seller = 0, foot = true, text = "Smells of peppermint and regret. One sniff and they tell you everything.", stats = "Somebody near you tells the truth", how = "Stand next to somebody.", reviews = new[] { "honest_abby|5|I told my boss. I have no boss now.", "her_boss|2|Rude. Correct, but rude." } },
        new Odd { id = "paint", name = "Living Paint", price = 2200, uses = 1, danger = 1, seller = 2, text = "It crawls over your car, glows and changes its mind. Keep it away from cats.", stats = "Your car runs through all the colours and glows", how = "Sit in the car first.", reviews = new[] { "my_cat_is_blue|3|My cat is blue. And green. And blue.", "disco_dave|5|My car has a better life than me." } },
        new Odd { id = "horn", name = "Zoo Horn", price = 640, keep = true, danger = 1, seller = 1, text = "Screw it on, press the horn and be a different animal every time.", stats = "Twelve animals, one horn", how = "Fits every car. Press H.", reviews = new[] { "walrus_wes|5|The walrus is accurate.", "actual_walrus|5|Agreed." } },
        new Odd { id = "holo", name = "Second Me", price = 5000, uses = 4, span = 25, danger = 2, seller = 2, foot = true, text = "A hologram of you that runs the other way, screams, and gets all the attention.", stats = "The police chase the other one for 25 seconds", how = "It runs where you look.", reviews = new[] { "me_too|5|He is better at being me.", "me|3|I know where he sleeps." } },
        new Odd { id = "gold", name = "Midas Skin", price = 24000, keep = true, danger = 1, seller = 2, text = "Your phone in real gold. Shops see it and lose their minds.", stats = "Five percent of everything you buy comes back", how = "Put it on. Shops pay you back.", reviews = new[] { "gold_digger_greg|5|My phone is worth more than me.", "pickpocket_pam|5|Where do you live?" } },
        new Odd { id = "ink", name = "Itchy Ink", price = 1800, keep = true, danger = 1, seller = 0, text = "An invisible tattoo. It itches and glows when somebody near you is lying about who they are.", stats = "Warns you of police and robbers among the couriers", how = "Always on. It itches when a deal is rotten.", reviews = new[] { "scratchy_sue|5|Itched my whole wedding. Should have listened.", "poker_pete|4|Cannot play cards any more." } },
        new Odd { id = "devil", name = "Dust Devil in a Jar", price = 1500, uses = 2, span = 18, danger = 4, seller = 1, text = "Caught near the old test site. It is angry about the jar.", stats = "A whirlwind that throws people and cars about", how = "Throw it and step back.", reviews = new[] { "mobile_home_moe|1|It is mobile now.", "kite_kid|5|Wheeeeee." } },
        new Odd { id = "door", name = "Half a Door", price = 3300, uses = 6, danger = 3, seller = 0, foot = true, text = "Half of a door. The other half is wherever you leave it.", stats = "First time: leaves a door here. Next time: you come back to it", how = "Leave it here, come back to it later.", reviews = new[] { "house_in_two|4|Saves a lot on taxis.", "draught_dora|2|There is a draught from somewhere salty." } },
        new Odd { id = "applause", name = "Bottled Applause", price = 450, uses = 3, danger = 1, seller = 1, foot = true, text = "Recorded at the only good show in town. Open it when you need to hear it.", stats = "Everybody near you claps. Your followers grow", how = "Open the bottle. Bow.", reviews = new[] { "shy_sheldon|5|I cried. They clapped at that too.", "mime_marcel|5|..." } },
        new Odd { id = "paper", name = "Tomorrow's Paper", price = 4500, uses = 1, danger = 2, seller = 0, text = "Still damp. The date is tomorrow. Page four knows which shares will jump.", stats = "One share goes up soon. You know which", how = "Read it, buy it, wait a minute.", reviews = new[] { "early_earl|5|Read my own obituary. Typo in my name.", "late_lou|1|Mine was from last Tuesday." } },
        new Odd { id = "magnet", name = "Greedy Magnet", price = 1900, uses = 2, span = 40, danger = 2, seller = 2, text = "It only likes money. Every loose dollar around comes flying.", stats = "Pulls in all cash nearby for 40 seconds", how = "Money comes to you.", reviews = new[] { "fountain_fay|5|Emptied three wishing wells. No regrets. No wishes.", "coin_collector|1|THIEF." } },
        new Odd { id = "bubble", name = "Soap Opera", price = 4800, uses = 2, span = 15, danger = 2, seller = 0, foot = true, text = "One drop and you stand in a soap bubble nothing gets through. It plays sad violins nobody else can hear.", stats = "Nothing can hurt you for 15 seconds", how = "Nothing gets in.", reviews = new[] { "bubble_boy_bill|5|Safest I ever felt. Cleanest too.", "violin_vera|4|The plot thickens." } },
    };
    // what people say when they cannot lie (recorded like the couriers' lines)
    public static readonly string[] SECRETS = { "I never learned to swim. I was a lifeguard for six years.", "I voted twice. For the same raccoon.", "My dog left me for my neighbour. He left me for my dog.", "I still have the library book. The library is gone.", "I told my boss I was sick. I was at his funeral rehearsal.", "I cry at car washes. Every time. The brushes are so kind.", "I bought my diploma. It says Doctor of Sandwiches.", "I am wearing my ex's socks. And his shoes. And his name.", "I faked the fire drill. I just wanted everybody to go outside.", "I once ate a whole wedding cake. Before the wedding.", "I have a key to a door I have never found.", "I laugh at all the jokes at work. I have never understood one.", "I talk to the slot machines. One of them answers.", "I do not know how to whistle. I just say the word whistle very high." };
    public static readonly string[] HONEST = { "Take this. It was never mine. Please take it.", "I owe somebody this. It might as well be you.", "I found this in a coat. The coat had an owner. Here.", "I was going to lose it on red anyway. Take it." };
    public static readonly string[] ADORE = { "I like you. Damn it. I really like you.", "I practised talking to you in the mirror. The mirror was better at it.", "You scare me a little. The good kind.", "I think about you more than about lunch. And I love lunch." };
    public static readonly string[] LOATHE = { "I cannot stand you. Wow, that feels great.", "Your face makes me want to move to another state.", "I only smile at you because my mother raised me.", "When you walk away, I feel lighter." };
    public static readonly string[] BRAVO = { "Bravo!", "Encore!", "Magnificent!", "I do not know why, but yes!", "That was beautiful!", "Again! Again!" };
    public static readonly string[] BOXED = { "Told you.", "Hello again.", "Boo.", "You opened it. Of course you opened it." };
    public static readonly (string name, int snd, float pitch)[] ZOO = { ("COW, WE THINK", 0, .42f), ("ANGRY GOOSE", 1, 1.9f), ("PIG", 2, .62f), ("PEACOCK", 3, 1.75f), ("WALRUS", 0, .30f), ("MONKEY", 3, 2.3f), ("DONKEY", 1, .7f), ("SEAL", 2, 1.5f), ("ELEPHANT", 4, .55f), ("CHICKEN, MAYBE", 1, 2.6f), ("SOMETHING WET", 5, .8f), ("TERRIBLE BIRD", 0, 1.8f) };

    // ------------------------------------------------------------------ what you have
    static readonly Dictionary<string, int> left = new Dictionary<string, int>(); public static float fuel = 1; public static Vector3? door; public static bool pet; public static string last = ""; public static int Used;
    public static Odd Of(string id) { foreach (var o in ALL) if (o.id == id) return o; return null; }
    public static int Left(string id) => left.TryGetValue(id, out int n) ? n : 0; public static bool Has(string id) => Left(id) > 0;
    public static void Get(Odd o) { if (o == null) return; left[o.id] = o.keep ? 1 : Left(o.id) + o.uses; G.hud.Toast(o.name.ToUpperInvariant(), PhoneUI.Hex("b98bff")); Sfx.Play(Sfx.Chime, .5f, .7f); if (o.id == "horn") { } Notify.Push(o.name, (o.id == "ink" || o.id == "horn" ? "" : "Hold Z to use it. ") + o.how, PhoneUI.Hex("b98bff")); }
    public static List<Odd> Mine { get { var l = new List<Odd>(); foreach (var o in ALL) if (Has(o.id)) l.Add(o); if (pet) l.Add(GLIM); return l; } }
    static readonly Odd GLIM = new Odd { id = "glim", name = "Glim", keep = true, how = "Wakes it up or lets it sleep.", text = "What came out of the egg." };
    static void Spend(Odd o) { if (o.keep) return; int n = Left(o.id) - 1; if (n <= 0) left.Remove(o.id); else left[o.id] = n; }

    // ------------------------------------------------------------------ what is running
    public class Run { public Odd odd; public float t, span; public Color c; } public static readonly List<Run> runs = new List<Run>(); public static Run On(string id) { foreach (var r in runs) if (r.odd.id == id) return r; return null; }
    static void Begin(Odd o, Color c) { var r = On(o.id); if (r != null) { r.t = 0; r.span = o.span; return; } runs.Add(new Run { odd = o, span = o.span, c = c }); }
    public static void Stop(string id) { var r = On(id); if (r == null) return; runs.Remove(r); Ended(id); Numbers(); }
    static void Ended(string id)
    {
        switch (id) { case "boots": OddBoots.Off(); break; case "cloak": OddCloak.Off(); Sfx.Play(Sfx.AirOff, .5f, 1.3f); break; case "drops": Slow(false); break; case "holo": OddHolo.End(); break; case "bubble": OddBubble.End(); break; case "jammer": Sfx.Play(Sfx.Hiss, .4f, 1.6f); break; }
    }
    // asked for by the player's legs, the police and the story of who saw what
    public static float Weight { get; private set; } = 1; public static float Leap { get; private set; } = 1; public static float FallSafe { get; private set; }
    static bool cloaked, decoy, jam; static float jamT; static bool jamBlind; public static float boxFloat; public static float itch; public static bool jet; public static bool Thrust { get; private set; }
    public static bool Hidden => cloaked || decoy; public static Vector3? Decoy => decoy ? OddHolo.At : (Vector3?)null;
    public static float moonJump; public static void MoonJump(float t) { moonJump = t; Numbers(); }      // the MOONJUMP cheat (EasterEggs): seconds of low gravity left
    static void Numbers() { bool low = On("boots") != null || boxFloat > 0 || moonJump > 0; Weight = low ? .22f : 1; Leap = low ? 1.3f : 1; FallSafe = low ? 60 : jet ? 24 : 0; cloaked = On("cloak") != null; decoy = On("holo") != null && OddHolo.Alive; jam = On("jammer") != null; }
    // nobody can report where you are
    public static bool Blind { get { if (cloaked || decoy) return true; if (!jam) return false; if (Time.time > jamT) { jamT = Time.time + .3f; jamBlind = true; var p = G.PlayerPos; foreach (var c in G.cops) if (c && !c.Dead && (c.transform.position - p).sqrMagnitude < 15 * 15) jamBlind = false; foreach (var c in G.police) if (c && !c.dead && (c.transform.position - p).sqrMagnitude < 13 * 13) jamBlind = false; } return jamBlind; } }
    public static float Heat(float h) => cloaked ? 0 : jam ? h * .5f : h;
    // the tattoo: somebody who comes to you is not who they say
    public static bool Itch(float dist) { if (!Has("ink") || dist > 45) return false; if (itch <= 0) { G.hud.Toast("YOUR TATTOO ITCHES", new Color(1, .35f, .3f)); Sfx.Play(Sfx.Charge, .35f, 1.6f); } itch = 5; return true; }

    // ------------------------------------------------------------------ using them
    public static string Why(Odd o)
    {
        if (o == null || !(o == GLIM ? pet : Has(o.id))) return "You have none."; if (G.busy || P.IsDown) return "Not like this."; if (o.foot && P.InCar) return "Get out first."; if (P.Swimming && o.id != "gold") return "Not while you swim."; if (o.world && Online.On) return "Time belongs to everybody here."; if (o.world && Story.Running) return "Not in the middle of a job.";
        bool inn = Homes.Indoors; switch (o.id) { case "jet": return inn ? "Not under a roof." : null; case "night": return skyT > 0 ? "It is turning already." : null; case "egg": return pet ? "You have one already." : OddEgg.one ? "One is enough for now." : inn ? "It wants to be outside." : null; case "box": return inn ? "Not in here. Really." : null; case "printer": return OddPrinter.one ? "It is still printing." : null; case "tow": return OddTow.one ? "It is on its way." : P.InCar ? "Get out first." : !MarketDrone.Sky(G.PlayerPos) ? "It needs the sky above you." : G.wanted >= 4 ? "It is too shy for this." : OddTow.Find() == null ? "No car worth taking." : null; case "serum": return Near() == null ? "Nobody is near enough." : null; case "paint": return MyCar() == null ? "Sit in a car first." : null; case "devil": return inn ? "Not in here. Really." : null; case "door": return inn ? "Not from in here." : G.wanted >= 3 ? "The door is shy. Lose the police first." : Story.Running ? "Not in the middle of a job." : door.HasValue && MarketWorld.D2(door.Value, G.PlayerPos) < 12 ? "The other half is right here." : null; case "papers": return G.wanted == 0 ? "Nobody is looking for the old you." : face > 0 ? "You are changing already." : null; case "ink": return "It works by itself."; case "horn": return "It is on. Press H in a car."; case "holo": return G.wanted == 0 && !Gfx.testing ? "Nobody is after you." : null; case "paper": return tipT > 0 ? "Wait for the last one first." : null; } return null;
    }
    public static bool Use(string id, out string why)
    {
        var o = id == "glim" ? GLIM : Of(id); why = o == null ? "Nothing happens." : Why(o); if (why != null) { Sfx.Play(Sfx.Dry, .4f); return false; } last = id; Used++; var vio = PhoneUI.Hex("b98bff"); if (!P.InCar && id != "jet" && id != "gold" && id != "glim") BodyPose.On(P.body).Set(BodyPose.P.Give, .7f);
        switch (id)
        {
            case "boots": Spend(o); Begin(o, new Color(.6f, .9f, 1)); OddBoots.Start(); Say("YOU WEIGH ALMOST NOTHING"); Sfx.Play(Sfx.Charge, .5f, 1.3f); break;
            case "jet": jet = !jet; if (jet) { OddJet.Start(); Say("HOLD SPACE TO FLY"); } else OddJet.Off(); Sfx.Play(Sfx.Clang, .4f, jet ? 1 : .8f); break;
            case "cloak": Spend(o); Begin(o, new Color(.6f, .75f, .85f)); OddCloak.Start(); Say("NOBODY SEES YOU"); Sfx.Play(Sfx.AirOff, .6f, .8f); break;
            case "drops": Spend(o); Begin(o, new Color(1, .75f, .35f)); Slow(true); Say("THE WORLD FORGETS TO HURRY"); Sfx.Play(Sfx.Rumble, .5f, .6f); break;
            case "jammer": Spend(o); Begin(o, new Color(.5f, .7f, 1)); Say("THE POLICE HEAR WHALES"); Sfx.Play(Sfx.Hiss, .6f, 1.2f); Sfx.Play(Sfx.Throb, .5f, .7f); break;
            case "papers": Spend(o); face = 120; NewFace(); Say("OUT OF SIGHT, AND YOU ARE SOMEBODY ELSE"); break;
            case "night": Spend(o); skyT = 4; Say(G.night > .5f ? "GOOD MORNING" : "GOOD NIGHT"); Sfx.Play(Sfx.WindGust, .8f, .6f); break;
            case "egg": Spend(o); OddEgg.Put(G.PlayerPos + P.transform.forward * 1.1f); Say("KEEP IT WARM. TWO MINUTES."); break;
            case "box": Spend(o); OpenBox(boxNext >= 0 ? boxNext : Random.Range(0, BOXES)); boxNext = -1; break;
            case "printer": Spend(o); OddPrinter.Put(G.PlayerPos + P.transform.forward * 1.2f); break;
            case "tow": Spend(o); OddTow.Call(); Say("SOMETHING ROUND IS COMING"); break;
            case "serum": Spend(o); Truth(Near()); break;
            case "paint": Spend(o); OddPaint.On(MyCar()); Say("IT IS ALIVE"); Sfx.Play(Sfx.Hiss, .6f, .9f); break;
            case "holo": Spend(o); Begin(o, new Color(.5f, 1, .9f)); OddHolo.Start(); Numbers(); Say("THERE YOU GO"); break;
            case "gold": gold = !gold; PhoneBody.Gild(gold); Say(gold ? "SOLID GOLD" : "BACK TO BLACK"); Sfx.Play(Sfx.Jackpot, .5f, 1.2f); break;
            case "devil": Spend(o); OddDevil.Let(G.PlayerPos + Quaternion.Euler(0, G.rig.yaw, 0) * Vector3.forward * 5); break;
            case "door": if (!door.HasValue) { door = G.PlayerPos; OddDoor.Leave(G.PlayerPos + P.transform.forward * 1.3f, P.transform.eulerAngles.y); Say("ONE HALF IS HERE NOW"); } else { Spend(o); OddDoor.Through(door.Value); door = null; } break;
            case "applause": Spend(o); Applause(); break;
            case "paper": Spend(o); Paper(); break;
            case "magnet": Spend(o); Begin(o, new Color(1, .85f, .3f)); Say("IT SMELLS MONEY"); Sfx.Play(Sfx.Charge, .5f, .8f); break;
            case "bubble": Spend(o); Begin(o, new Color(.8f, .9f, 1)); OddBubble.Start(); Say("NOTHING GETS IN"); break;
            case "glim": OddGlim.Toggle(); break;
        }
        Numbers(); if (Phone.IsOpen) PhoneUI.Dirty(); Bus.Emit("odd.used", id); return true;
    }
    // one word under the picture of something you keep
    public static string State(string id) => id == "jet" ? jet ? "on" : $"{Mathf.RoundToInt(fuel * 100)} %" : id == "gold" ? gold ? "on" : "off" : id == "glim" ? OddGlim.one ? "awake" : "asleep" : "always on";
    static void Say(string s) => G.hud.Toast(s, PhoneUI.Hex("cbb0ff"));

    // ------------------------------------------------------------------ one by one
    static float skyT, face, tipT, slowOn; static string tipId; static bool gold; public static bool Gold => gold; public static int boxNext = -1; public const int BOXES = 12;
    static void Slow(bool on) { slowOn = on ? 1 : 0; if (!on && !G.paused && !G.mapOpen && !G.busy) Time.timeScale = 1; Time.fixedDeltaTime = on ? .35f / 90f : 1f / 90f; }
    static readonly string[] Hairs = { "1a1110", "b89778", "8a1c1c", "d6c48d", "4e2a1a", "2f4a66" }, Shirts = { "2ec4b6", "e76f51", "606c38", "5e548e", "dcdcd8", "9b2226" };
    static void NewFace() { var o = P.outfit; o.hair = PhoneUI.Hex(Hairs[Random.Range(0, Hairs.Length)]); o.shirt = PhoneUI.Hex(Shirts[Random.Range(0, Shirts.Length)]); o.beard = Random.value < .5f ? .85f : 0; P.outfit = o; P.body.SetOutfit(o); Fx.Light(G.PlayerPos + Vector3.up * 1.5f, Color.white, 4, 5, .25f); Sfx.Play(Sfx.Wheel, .5f, 1.2f); }
    public static Ped Near() { Ped best = null; float bd = 3.4f; foreach (var p in Ped.all) { if (!p || p.Dead || p.Down || p.Alien || p.st == Ped.State.Ride || p.cop || p.foe) continue; float d = MarketWorld.D2(p.transform.position, G.PlayerPos); if (Mathf.Abs(p.transform.position.y - G.PlayerPos.y) > 2) continue; var v = p.transform.position - P.transform.position; v.y = 0; if (Vector3.Dot(v.normalized, P.transform.forward) < -.2f) d += 1.2f; if (d < bd) { bd = d; best = p; } } return best; }
    static Car MyCar() { if (P.InCar && P.Driving && !P.car.Remote) return P.car; Car best = null; float bd = 7; foreach (var c in Car.all) if (c && c.owned && !c.dead && !c.display && !c.Remote) { float d = MarketWorld.D2(c.transform.position, G.PlayerPos); if (d < bd) { bd = d; best = c; } } return best; }
    static void Truth(Ped p)
    {
        if (!p) return; for (int i = 0; i < 10; i++) Fx.Glow(p.transform.position + Vector3.up * 1.6f + Random.insideUnitSphere * .25f, Vector3.up * .3f, .06f, .8f, new Color(.5f, 1, .7f)); var q = p.who; bool known = q != null && (q.known || q.friend || q.partner || q.dating || q.enemy); string line; float r = Random.value;
        if (known && r < .7f) { bool nice = q.relation + q.love >= 10; line = nice ? ADORE[Random.Range(0, ADORE.Length)] : q.relation < -10 ? LOATHE[Random.Range(0, LOATHE.Length)] : SECRETS[Random.Range(0, SECRETS.Length)]; Notify.Push(q.name, $"{char.ToUpper(Npcs.Word(q)[0]) + Npcs.Word(q).Substring(1)}. Likes you: {q.relation}. Heart: {q.love}. Right now {Npcs.MoodWord(q)}.", Npcs.Tint(q)); }
        else if (r > .55f) { int n = Random.Range(4, 41) * 10; line = HONEST[Random.Range(0, HONEST.Length)]; G.money += n; PhoneWallet.Note("The truth", n); Sfx.Play(Sfx.Cash, .6f); G.hud.Toast("+$" + n, new Color(.5f, 1, .6f)); BodyPose.On(p.body).Set(BodyPose.P.Give, 1.4f); }
        else line = SECRETS[Random.Range(0, SECRETS.Length)];
        Npcs.Bark(p, line, new Color(.75f, 1, .85f)); p.body.Talk(1.5f + line.Length * .04f); if (p.mind == null && (p.st == Ped.State.Walk || p.st == Ped.State.Idle)) ServiceGawker.On(p, G.PlayerPos + Vector3.up * 1.5f, 4.5f, false);
    }
    static void Applause()
    {
        int n = 0; foreach (var p in Ped.all) { if (!p || p.Dead || p.Down || p.cop || p.Alien || p.mind != null || p.st != Ped.State.Walk && p.st != Ped.State.Idle || MarketWorld.D2(p.transform.position, G.PlayerPos) > 26) continue; n++; ServiceGawker.On(p, G.PlayerPos + Vector3.up * 1.4f, Random.Range(6.5f, 8.5f), false); BodyPose.On(p.body).Set(Random.value < .25f ? BodyPose.P.Cheer : BodyPose.P.Clap, Random.Range(5.5f, 7.5f)); if (n <= 4) Npcs.Bark(p, BRAVO[Random.Range(0, BRAVO.Length)], new Color(1, .9f, .6f)); if (n >= 24) break; }
        Feed.followers += 5 + n * 2; Feed.Changed(); Sfx.Play(Sfx.Murmur, .9f, 1.3f); Sfx.Play(Sfx.Jackpot, .35f, 1.1f); BodyPose.On(P.body).Set(BodyPose.P.Cheer, 2.6f); for (int i = 0; i < 24; i++) Fx.Glow(G.PlayerPos + new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(1.5f, 3.4f), Random.Range(-1.6f, 1.6f)), Vector3.down * .4f, .08f, 1.6f, Color.HSVToRGB(Random.value, .7f, 1)); Say(n == 0 ? "ONE MAN CLAPS. FAR AWAY." : $"{n} PEOPLE LOVE YOU   +{5 + n * 2} FOLLOWERS");
    }
    static void Paper() { var b = Shares.all[Random.Range(0, Shares.all.Count)]; tipId = b.id; tipT = 75; Notify.Push("Tomorrow's Paper, page four", $"{b.name} goes up in about a minute. Nobody else has read it yet.", b.c); Say("PAGE FOUR: " + b.name.ToUpperInvariant()); Sfx.Play(Sfx.Chime, .5f, 1.1f); }
    // what is in the box
    static void OpenBox(int n)
    {
        var at = G.PlayerPos + P.transform.forward * .9f + Vector3.up; var box = new GameObject("do not open"); MarketProps.OddModel("box", box.transform); box.transform.SetPositionAndRotation(G.PlayerPos + P.transform.forward * .8f + Vector3.up * .02f, P.transform.rotation); Object.Destroy(box, 4); Sfx.Play(Sfx.Pump, .8f, .8f); G.hud.Say("The box", BOXED[Random.Range(0, BOXED.Length)]);
        switch (n)
        {
            case 0: { int m = Random.Range(8, 31) * 100; G.money += m; PhoneWallet.Note("The box", m); Sfx.Play(Sfx.Jackpot, .7f); Say($"CONFETTI. REAL CONFETTI.  +${m:N0}"); for (int i = 0; i < 12; i++) { var c = MarketProps.Cash(); var to = at + Random.insideUnitSphere * 2.2f; MarketFly.Go(c, () => at, () => to, Random.Range(.8f, 1.5f), null, 1.6f, .6f); } break; }
            case 1: Say("IT SCREAMED. LOUDER THAN YOU."); Sfx.At(Sfx.ScreamW, at, 1, .6f, 120); Sfx.Play(Sfx.CrowdHorror, .8f); G.PanicAround(at, 40); break;
            case 2: Say("SOOT. SO MUCH SOOT."); Fx.Explosion(at + P.transform.forward * 1.2f, 1.6f); P.Collapse(-P.transform.forward * 5 + Vector3.up * 4, false); G.Hurt(4); break;
            case 3: left["box"] = Left("box") + 2; Say("TWO MORE BOXES. OF COURSE."); break;
            case 4: { var g = Gun.Grenade; foreach (var it in Arsenal.ALL) if (Arsenal.Owned(it.gun) && Random.value < .35f) g = it.gun; var i2 = Arsenal.Of(g); if (i2 != null) Arsenal.Give(g, i2.pack); else P.Give(g, 3); Say("SOMEBODY PACKED YOU LUNCH. IT IS BULLETS."); break; }
            case 5: Say("MUSIC. EVERYBODY DANCES."); Sfx.Play(Sfx.Jackpot, .6f, .8f); { int k = 0; foreach (var p in Ped.all) if (p && !p.Dead && !p.Down && !p.cop && !p.Alien && (p.st == Ped.State.Walk || p.st == Ped.State.Idle) && MarketWorld.D2(p.transform.position, at) < 28 && k++ < 24) { ServiceGawker.On(p, at, 14, false); BodyPose.On(p.body).Set(BodyPose.P.Dance, 13); } BodyPose.On(P.body).Set(BodyPose.P.Dance, 3); } break;
            case 6: G.AddWanted(1, "IT WAS POLICE PROPERTY"); break;
            case 7: G.health = 100; G.hurtFlash = 0; if (Armor.Of("vest") != null && !Armor.Has("plate") && !Armor.Has("bulwark") && !Armor.Has("exo")) Armor.Give("vest"); Say("A HUG AND A VEST"); Sfx.Play(Sfx.Chime, .6f, 1.3f); break;
            case 8: Say("FIREWORKS"); OddFireworks.Go(at); break;
            case 9: boxFloat = 25; Say("GRAVITY LEFT THE ROOM"); Sfx.Play(Sfx.Charge, .6f, .7f); break;
            case 10: Say("A SMALL ANGRY MAN"); { var p = Modules.Goon(ServiceCrew.Floor(G.PlayerPos + P.transform.forward * 1.8f), Gun.Fists, 70); if (p) Npcs.Bark(p, "Who opened my box?", new Color(1, .6f, .5f)); } break;
            default: Say("A NOTE: I TOLD YOU SO. YOUR HANDWRITING."); G.money += 666; PhoneWallet.Note("The box", 666); Sfx.Play(Sfx.Cash, .6f); break;
        }
        Numbers();
    }

    // ------------------------------------------------------------------ the jetpack and the boots: called by the player's legs every frame, after gravity
    public static bool ctlThrust;      // the automated test holds Space
    public static void Fly(ref Vector3 v, bool grounded, float dt)
    {
        Thrust = false; if (!jet || dt <= 0) return; var k = Keyboard.current; bool want = ctlThrust || k != null && k.spaceKey.isPressed && !Phone.Takes(Key.Space) && !P.Aiming;
        if (want && fuel > 0)
        {
            Thrust = true; if (grounded && v.y < 3.6f) v.y = 3.6f; fuel = Mathf.Max(0, fuel - dt / 38f); float roof = G.PlayerPos.y - World.GroundH(G.PlayerPos.x, G.PlayerPos.z); v.y = Mathf.MoveTowards(v.y, roof > 170 ? -1 : 8.5f, 42 * dt); float yaw = G.rig.yaw * Mathf.Deg2Rad; Vector3 fw = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)), rt = new Vector3(fw.z, 0, -fw.x), d = P.ctlMove; if (k != null) { d += fw * ((k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0)) + rt * ((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0)); } d.y = 0; if (d.sqrMagnitude > .01f) { var h = new Vector3(v.x, 0, v.z); h = Vector3.MoveTowards(h, d.normalized * 17, 20 * dt); v.x = h.x; v.z = h.z; } if (fuel <= 0) { Say("THE TANK IS EMPTY"); Sfx.Play(Sfx.AirOff, .6f, .8f); }
            return;
        }
        // the last metres are soft
        if (!grounded && v.y < -7.5f && Physics.Raycast(G.PlayerPos + Vector3.up * .3f, Vector3.down, Mathf.Clamp(-v.y * .45f, 3, 14), Game.GroundMask, QueryTriggerInteraction.Ignore)) { v.y = Mathf.MoveTowards(v.y, -6.5f, 70 * dt); Thrust = true; }
        if (grounded) fuel = Mathf.Min(1, fuel + dt / 55f);
    }

    // ------------------------------------------------------------------ every frame
    static float shotAt; static int starsAt; static float hornT; static int zoo = -1; static Car hornCar;
    public static void Tick(float dt)
    {
        if (!G || !G.started || !G.player) return; OddHost.Ensure(); float u = Time.unscaledDeltaTime; for (int i = runs.Count - 1; i >= 0; i--) { if (i >= runs.Count) continue; var r = runs[i]; r.t += r.odd.id == "drops" ? (G.paused ? 0 : u) : dt; if (r.t >= r.span) { runs.RemoveAt(i); Ended(r.odd.id); } }
        if (G.busy || P.IsDown && G.health <= 0) { while (runs.Count > 0) { var r = runs[runs.Count - 1]; runs.RemoveAt(runs.Count - 1); Ended(r.odd.id); } if (jet) { jet = false; OddJet.Off(); } boxFloat = 0; }
        var sl = On("drops"); if (sl != null) { if (Online.On) Stop("drops"); else if (!G.paused && !G.mapOpen && !G.busy) Time.timeScale = .35f; }
        var cl = On("cloak"); if (cl != null) { if (cl.t < .1f) { shotAt = P.lastShot; starsAt = G.wanted; } if (P.lastShot > shotAt) { Say("THEY SEE YOU NOW"); Stop("cloak"); } }
        if (face > 0) { face -= dt; if (G.wanted == 0) face = 0; else if (G.SinceSeen > 2.8f) { face = 0; G.ClearWanted(); Say("NOBODY KNOWS THIS FACE"); Sfx.Play(Sfx.Chime, .6f, 1.2f); } else if (face <= 0) Say("THE MASK FELL OFF"); }
        if (skyT > 0) { float q = Mathf.Min(dt, skyT); skyT -= q; if (!Online.Guest) G.timeOfDay = Mathf.Repeat(G.timeOfDay + 3 * q, 24); }
        if (boxFloat > 0) { boxFloat -= dt; if (boxFloat <= 0) Say("IT IS BACK"); }
        if (tipT > 0) { tipT -= dt; if (tipT <= 0) { var b = Shares.Get(tipId); if (b != null) { float by = Random.Range(.10f, .20f); Shares.Tip(b, by, "Page four was right. " + b.name + " jumps."); Say($"{b.name.ToUpperInvariant()}  +{b.Change * 100:0}%"); } } }
        if (itch > 0) itch -= dt; if (On("magnet") != null) Magnet(dt); if (Has("horn")) Horn(); if (pet) OddGlim.Keep(); if (jet && P.InCar) { } Numbers();
    }
    static void Magnet(float dt) { var pp = G.PlayerPos; foreach (var pk in G.pickups) { if (!pk.active) continue; float d = MarketWorld.D2(pk.pos, pp); if (d > 170) continue; pk.pos = Vector3.MoveTowards(pk.pos, pp, dt * Mathf.Lerp(26, 12, d / 170)); if (pk.go) { pk.go.transform.position = pk.pos + Vector3.up * (d > 5 ? 1.2f : 0); if (Random.value < dt * 20) Fx.Glow(pk.pos + Vector3.up * 1.4f, Vector3.up * .3f, .12f, .5f, new Color(.6f, 1, .5f)); } } }
    static void Horn()
    {
        var k = Keyboard.current; if (!P.Driving || k == null || G.menu || G.paused || Phone.Takes(Key.H) || !k.hKey.wasPressedThisFrame) return; Zoo();
    }
    // Does the horn belong to the zoo? (Game mutes the ordinary one.)
    public static bool ZooHorn => Has("horn");
    public static void Zoo() { if (Time.time < hornT) return; hornT = Time.time + .5f; int n = Random.Range(0, ZOO.Length); if (n == zoo) n = (n + 1) % ZOO.Length; zoo = n; var (name, s, pitch) = ZOO[n]; AudioClip[] c = { Sfx.AlienCall, Sfx.ScreamW, Sfx.Grunt, Sfx.ScreamM, Sfx.Honk, Sfx.Swim }; var at = P.InCar ? P.car.transform.position + Vector3.up : G.PlayerPos + Vector3.up; Sfx.At(c[s], at, 1, pitch, 130); Sfx.At(c[s], at, .7f, pitch * .5f, 130, .06f); G.hud.Toast(name, new Color(1, .85f, .5f)); foreach (var p in Ped.all) if (p && !p.Dead && p.st == Ped.State.Walk && MarketWorld.D2(p.transform.position, at) < 12 && Random.value < .4f) { if (Random.value < .5f) p.Panic(at); else ServiceGawker.On(p, at, 3, true); } }

    // ------------------------------------------------------------------ starting, saving
    public static void Init()
    {
        if (G && slowOn > 0) Slow(false); runs.Clear(); left.Clear(); fuel = 1; door = null; pet = false; jet = false; gold = false; last = ""; Used = 0; skyT = face = tipT = boxFloat = itch = 0; boxNext = -1; ctlThrust = false; OddCloak.Off(); OddBoots.Off(); OddJet.Off(); OddHolo.End(); OddBubble.End(); OddGlim.Away(); OddEgg.Away(); OddDoor.Away(); OddTow.Away(); OddPrinter.Away(); PhoneBody.Gild(false); Numbers();
    }
    // the automated test does not wait for the morning
    public static void Hurry() { if (tipT > 0) tipT = .05f; if (OddEgg.one) OddEgg.one.t = OddEgg.NEED - .5f; foreach (var r in runs) r.t = Mathf.Max(r.t, r.span - .6f); }
    static readonly CultureInfo IC = CultureInfo.InvariantCulture; static string F(float f) => f.ToString("0.##", IC);
    public static void Write(SaveData d) { foreach (var k in left) d.market.Add($"odd|{k.Key}|{k.Value}"); d.market.Add($"oddx|{F(fuel)}|{(pet ? 1 : 0)}|{(gold ? 1 : 0)}|{(door.HasValue ? F(door.Value.x) + ";" + F(door.Value.y) + ";" + F(door.Value.z) : "")}"); if (OddEgg.one) d.market.Add("odd|egg|1"); }
    public static void Read(SaveData d)
    {
        left.Clear(); runs.Clear(); foreach (var s in d.market)
        {
            var f = s.Split('|'); if (f[0] == "odd" && f.Length > 2 && Of(f[1]) != null && int.TryParse(f[2], out int n) && n > 0) left[f[1]] = Left(f[1]) + n;
            else if (f[0] == "oddx" && f.Length > 4) { if (float.TryParse(f[1], NumberStyles.Float, IC, out float q)) fuel = Mathf.Clamp01(q); pet = f[2] == "1"; gold = f[3] == "1" && Has("gold"); var c = f[4].Split(';'); if (c.Length == 3 && float.TryParse(c[0], NumberStyles.Float, IC, out float x) && float.TryParse(c[1], NumberStyles.Float, IC, out float y) && float.TryParse(c[2], NumberStyles.Float, IC, out float z)) { door = new Vector3(x, y, z); OddDoor.Leave(door.Value, 0); } PhoneBody.Gild(gold); }
        }
        Numbers();
    }
}
