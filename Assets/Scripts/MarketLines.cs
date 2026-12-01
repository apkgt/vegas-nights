using System.Collections.Generic;
using UnityEngine;

// Who sells on Neap, what they say when they meet you, and what their customers think of it all.
public static partial class Market
{
    // how they come: on foot from a side street, by car, two of them with a crate, a nervous man in a lab coat, somebody in a cloak, two in black suits
    public enum Style { Walk, Car, Pair, Lab, Cloak, Suits }
    public class Seller { public string id, name, about; public bool female; public Style style; public MarketCase.Kind box; public Color c; public string[] hi, show, bye; public CarType car; public Color paint; public float stars; }
    static readonly string[] NIGHTHI = { "There you are, sugar. You look thinner than your order.", "Evening, darling. Were you followed? I was, but he was sweet.", "Come closer, dear. I do not bite until the second date.", "My hip hurts, so let us be quick about this crime." };
    static readonly string[] NIGHTSHOW = { "Careful, honey. The last man who dropped it is a smell now.", "I wrapped it in my good napkins. Keep them, they are stolen too.", "It hums at night. So do I. You get used to both.", "Do not shake it. Do not lick it. Somebody always licks it." };
    static readonly string[] NIGHTBYE = { "Lovely doing business. Now get the hell out of my sunshine.", "Kiss your mother for me. If she asks, I am dead.", "No refunds, sugar. My last refund is in the lake.", "Be a dear and forget my face. Everybody does." };
    static readonly string[] HANKHI = { "Psst. You the one with the money and the bad ideas?", "Act natural. No, not like that. Damn, you are terrible at it.", "I took three buses and a horse to get here. Do not ask.", "Is that your normal face, or are you a cop?" };
    static readonly string[] HANKSHOW = { "Feast your eyes. Not too long, it looks back.", "Fell off a truck. I was driving the truck.", "I tested it on my cousin. He is fine now. Mostly.", "It has half a manual. I ate the other half under pressure." };
    static readonly string[] HANKBYE = { "Pleasure. If it ticks, run. If it stops ticking, run faster.", "You never saw me. I barely see myself these days.", "That is rent and a burrito. Bless you, you criminal.", "Right. I am late for another felony." };
    static readonly string[] STATICHI = { "Hey. You are late. Or I am early. Time is a firmware problem.", "Nice phone. I was in it this morning. Change your password.", "Smile. I already looped every camera on this block.", "Cash, right? Cards make me sad and you traceable." };
    static readonly string[] STATICSHOW = { "Built it in my bathtub. The bathtub was not harmed. Much.", "If it blinks red, that is a feature. If it screams, call me.", "The battery lasts longer than my last three relationships.", "Do not plug it in at home. You like your home, right?" };
    static readonly string[] STATICBYE = { "Cool. Deleting you from my memory in three, two, who are you?", "Good doing crimes with you. Five stars or I drain your account.", "Later. Stay weird and stay offline.", "Thanks. Tell the pigeons I said hi. They work for me." };
    static readonly string[] CRUMBSHI = { "You the buyer? Hold on. Let me finish this damn sandwich.", "Quartermaster Crumbs, retired. They retired me. With lawyers.", "At ease. Got napkins? No? What kind of war is this?", "Stand up straight. You are about to own government property." };
    static readonly string[] CRUMBSSHOW = { "Signed out in triplicate, signed in never. Beautiful, is it not?", "The serial number says it is a lawn mower. Keep it that way.", "The loud end points away from you. You would be surprised.", "Cleaned and oiled. That might be mayonnaise." };
    static readonly string[] CRUMBSBYE = { "Dismissed. And wipe your prints off everything. Including me.", "Good soldier. If they catch you, you are a collector.", "Pleasure. Now I have a pie to interrogate.", "Do not point that at my car. I am still paying for it." };
    static readonly string[] BOLTHI = { "Where do you want it? And do not say over there, it weighs a ton.", "Mind your feet, handsome. This crate has no brakes.", "Dolly lifts, I talk. That is the whole company.", "We carried it three blocks because you live like a raccoon." };
    static readonly string[] BOLTSHOW = { "Pop the lid, Dolly. Look at that. Makes you want to cry and run.", "Big, loud and mean. Like our mother, but with a trigger.", "Assembly not required. Regret sold separately.", "Careful, it kicks. Dolly lost a tooth. The gun kept it." };
    static readonly string[] BOLTBYE = { "Tips are welcome. Fine. Be like that, you cheap bastard.", "Heavy things, light hearts. See you around.", "If anybody asks, we delivered a piano.", "Come on, Dolly. My back is filing for divorce." };
    static readonly string[] MAYBEHI = { "You came. Good. Or bad. I think good. Are we being watched?", "I left the lab through a window. It was the second floor.", "Please talk quietly. They have ears. Eleven, I counted.", "Are you the buyer? Say no if you are them. Oh God." };
    static readonly string[] MAYBESHOW = { "It was in the wreck. It was warm. It is still warm. Why is it warm?", "Do not press the soft part. I pressed the soft part once.", "We do not know what it does to the user. You will write to me, yes?", "It hums on a frequency only dogs and I can hear." };
    static readonly string[] MAYBEBYE = { "Thank you. I am moving to Iceland now. Or was it the moon?", "If your hair glows, that is normal. I decided it is normal.", "I was never here. I am not sure I am anywhere.", "Good luck. Statistically you will need all of it." };
    static readonly string[] QUIETHI = { "We are not here. You are not here. The object is here.", "Your moon is very small. We noticed. We said nothing.", "Do not be afraid. It is not personal. It is never personal.", "You ordered. We remember. We remember tomorrow also." };
    static readonly string[] QUIETSHOW = { "It was made before your oceans. The guarantee has expired.", "It likes you. This is not good news.", "Hold it gently. It is somebody's uncle.", "It ends arguments. And the table. And the room." };
    static readonly string[] QUIETBYE = { "The paper with faces is acceptable. We will eat it later.", "Look up sometimes. Wave. We are shy.", "We leave you your memories. Most of them.", "Goodbye, small warm thing." };
    static readonly string[] BLANKHI = { "Do not look at my colleague. He does not exist either.", "This conversation is not taking place. How is your knee?", "You have ninety seconds of my career. Use them.", "The street is empty because we asked it to be." };
    static readonly string[] BLANKSHOW = { "Nine people know about this. After today, eight and you.", "It cost four billion dollars. You get the family price.", "There is no manual. The manual is in prison.", "Officially this is a weather balloon. Officially it always is." };
    static readonly string[] BLANKBYE = { "The cash will be counted by somebody who cannot count.", "If you talk, we will send you a fruit basket. Eat nothing.", "We know where you sleep. The mattress is bad for you.", "Have a nice day. That part is classified too." };
    // anybody
    public static readonly string[] HOT = { "Too damn hot. Call me when you are alone.", "I can smell the doughnuts from here. I am gone.", "Sirens? Hell no. Another time.", "You brought the police? Unbelievable." };
    public static readonly string[] SCARED = { "Shit, shots! I am not paid enough for this!", "Hell no! I have kids! Somewhere!", "Nope! Nope, nope, nope!", "Damn it, not again! Run!" };
    public static readonly string[] YIELD = { "Easy! Take it! Take the damn thing!", "You are robbing me? Do you know who you are robbing?", "Okay, okay! My hands are up! So far up!", "You are going to regret this, asshole. But not right now. Here." };
    public static readonly string[] POOR = { "That is not enough. Do I look like a charity?", "You are short. Call me when you are rich.", "Is this a joke? My grandmother robs better than you pay.", "No cash, no toys. Those are the only two rules we have." };
    public static readonly string[] SULK = { "You drag me out here for nothing? Unbelievable.", "Fine. Waste somebody else's evening.", "I have other customers, you know. They are awful, but they pay.", "Hell with this. I am going home." };
    public static readonly string[] OUTSIDE = { "I am outside. I do not do living rooms.", "I am at the door. Come out and bring the money.", "I am not coming in there. Last time there was a dog." };
    public static readonly string[] COUNT = { "It is all there. I can smell it.", "Nice and crinkly. Pleasure.", "Good. I would count it, but I only got to fifth grade.", "Money first, regrets later. Here you go." };
    public static readonly string[] TRAPHI = { "You got the money? Let me see the money.", "Come here. Closer. Cash in your hand, friend.", "It is in the car. Pay first, then we walk over there." };
    public static readonly string[] REVEAL = { "Police! Hands where I can see them! Nobody be a hero!", "Surprise, asshole. You are under arrest!", "City police! Do not move one damn finger!" };
    public static readonly string[] WALLET = { "Change of plans. The cash. All of it, nice and slow.", "There is no gun, genius. Well, there is this one. Pay up.", "Funny thing about black markets. No receipts. Hand it over." };
    public static readonly string[] SMART = { "Good choice. You get to keep your teeth.", "See? That did not hurt. Much.", "Thanks for shopping with us, sucker." };
    public static readonly string[] WRONG = { "Wrong answer!", "Should have paid, asshole!", "Light him up!" };
    public static readonly string[] SQUADHI = { "Neap sends its regards!", "You robbed the wrong tide, pal!", "This is for the courier!" };
    public static readonly string[] RUNNER = { "Silver State Arms! Sign here. Kidding, just duck.", "Delivery! I ran the whole way. Tip me in respect.", "Here. No drone would fly in there, and it has standards.", "Your order. My knees say you are welcome." };
    public static readonly string[] CALL = { "The tide is out. Leave a wave after the tone.", "Nobody is here. Nobody was ever here. What do you want?", "Wrong number. Right person, though. Use the app." };
    public static string Pick(string[] a) => a[Random.Range(0, a.Length)];

    public static readonly Seller[] SELLERS =
    {
        new Seller { id = "night", name = "Auntie Nightshade", about = "Sells what other aunties warn you about.", female = true, style = Style.Walk, box = MarketCase.Kind.Parcel, c = PhoneUI.Hex("d58bff"), hi = NIGHTHI, show = NIGHTSHOW, bye = NIGHTBYE, stars = 4.8f },
        new Seller { id = "hank", name = "Halfway Hank", about = "Everything half price, half working, half stolen.", style = Style.Walk, box = MarketCase.Kind.Duffel, c = PhoneUI.Hex("ff9d6b"), hi = HANKHI, show = HANKSHOW, bye = HANKBYE, stars = 3.9f },
        new Seller { id = "static", name = "Kid Static", about = "Seventeen, or three kids in a hoodie.", female = true, style = Style.Walk, box = MarketCase.Kind.Parcel, c = PhoneUI.Hex("5fd4ff"), hi = STATICHI, show = STATICSHOW, bye = STATICBYE, stars = 4.6f },
        new Seller { id = "crumbs", name = "Sergeant Crumbs", about = "Quartermaster. Lost three tanks and all his napkins.", style = Style.Car, box = MarketCase.Kind.Case, c = PhoneUI.Hex("e8b84a"), hi = CRUMBSHI, show = CRUMBSSHOW, bye = CRUMBSBYE, car = CarType.Pickup, paint = new Color(.20f, .21f, .13f), stars = 4.4f },
        new Seller { id = "bolt", name = "Dot Bolt", about = "Bolt Sisters Heavy Moving. No piano too loaded.", female = true, style = Style.Pair, box = MarketCase.Kind.Crate, c = PhoneUI.Hex("ff7a59"), hi = BOLTHI, show = BOLTSHOW, bye = BOLTBYE, car = CarType.Pickup, paint = new Color(.35f, .07f, .05f), stars = 4.7f },
        new Seller { id = "maybe", name = "Doctor Maybe", about = "Left the lab in a hurry. Took the interesting drawer.", style = Style.Lab, box = MarketCase.Kind.Lab, c = PhoneUI.Hex("7dffb0"), hi = MAYBEHI, show = MAYBESHOW, bye = MAYBEBYE, stars = 4.1f },
        new Seller { id = "quiet", name = "The Quiet One", about = "Not from here. Not from anywhere near here.", style = Style.Cloak, box = MarketCase.Kind.None, c = PhoneUI.Hex("4dffa6"), hi = QUIETHI, show = QUIETSHOW, bye = QUIETBYE, stars = 5f },
        new Seller { id = "blank", name = "Mister Blank", about = "Works for a building without windows.", style = Style.Suits, box = MarketCase.Kind.Brief, c = PhoneUI.Hex("ff5c5c"), hi = BLANKHI, show = BLANKSHOW, bye = BLANKBYE, car = CarType.Suv, paint = new Color(.012f, .012f, .014f), stars = 4.9f },
    };
    static Seller For(Shelf s, bool heavy, int n) => s == Shelf.Secret ? SELLERS[7] : s == Shelf.Alien ? SELLERS[n % 2 == 0 ? 5 : 6] : heavy ? SELLERS[4] : SELLERS[3];

    // ------------------------------------------------------------------ reviews: who | stars | what
    static readonly Dictionary<string, string[]> REVIEWS = new Dictionary<string, string[]>
    {
        ["g.Launcher"] = new[] { "mom_of_nine|5|Great for parking disputes.", "gary (the other gary)|3|Broke my garage. And my neighbour's garage. And my neighbour." },
        ["g.Plasma"] = new[] { "abducted_twice|5|Brings back memories. Not good ones.", "toaster_in_tub|4|Makes excellent toast at forty metres." },
        ["g.Sniper"] = new[] { "left_hand_lou|5|Shot an engine block. The block moved out.", "birdwatcher_ed|2|There are no birds left. I feel bad." },
        ["g.Minigun"] = new[] { "quiet_neighbour|5|My neighbours moved. All of them.", "third_twin|4|Ate my savings at two thousand rounds a minute. Worth it." },
        ["g.Mgl"] = new[] { "golf_dad|5|Finally a club that reaches the green. The green is gone.", "notacop77|4|Hello fellow criminals. What is your address?" },
        ["g.Flamer"] = new[] { "chef_ramona|5|Crispy outside. Crispy inside. Crispy chef.", "pine_tree|1|Please stop." },
        ["g.Sticky"] = new[] { "handyman_hal|4|Sticks to everything, including me for an hour.", "office_worker_3|5|Best retirement party we ever had." },
        ["g.Rail"] = new[] { "wall_fan|1|I liked that wall. And the six walls behind it.", "dr_nobody|5|A straight line is a beautiful thing." },
        ["g.Emp"] = new[] { "no_more_mondays|5|Turned off the office. The whole street, actually.", "kevin_in_lift|1|I was in the lift. I am still in the lift." },
        ["g.Freeze"] = new[] { "desert_widow|5|Cheaper than air conditioning. My husband agrees. He has no choice.", "ice_cream_bob|4|Brain freeze is not a joke any more." },
        ["g.Orbital"] = new[] { "flat_lawn_larry|5|My lawn is very flat now. And glass.", "space_accountant|2|Forty million per shot and no loyalty card." },
        ["g.Vapor"] = new[] { "neat_freak_nell|5|No mess. Just a little dust. I vacuum on Sundays.", "ash_wednesday|3|Sneezed on my ex. That was him." },
        ["g.Gravity"] = new[] { "reach_issues|5|I have not stood up to get the remote in weeks.", "flying_dutch_oven|4|Threw a bus. Missed my bus." },
        ["g.Singularity"] = new[] { "sock_drawer|5|Now I know where the socks went.", "event_horizon_hal|1|Lost my dog, my couch and Tuesday." },
        ["a.bulwark"] = new[] { "slow_steve|4|I cannot run. I do not need to.", "stairs_hater|3|Nobody told me it does not bend at stairs." },
        ["a.rampart"] = new[] { "left_arm_only|5|My left arm looks amazing now.", "umbrella_guy|4|Also keeps off rain. And mothers-in-law." },
        ["a.exo"] = new[] { "jar_opener|5|Opened the pickles. And the door. And the car.", "dance_dad|4|I broke the dance floor. With my feet. On purpose." },
        ["a.halo"] = new[] { "bee_keeper_beth|5|Not one sting since.", "static_hair_sam|3|My cat will not sit on me any more. She flies." },
    };
    static readonly string[] Anybody = { "user deleted himself|4|It arrived. I left.", "mr_hands|5|Five stars, four fingers.", "confused_carl|2|I ordered a lamp.", "the_real_bandit|5|Fast, friendly, felonious.", "grandma_voltage|5|Better than the knitting club.", "wet_socks|3|Came at night. Smelled like thunder.", "probably_fine|4|My doctor says it is not supposed to glow.", "judge_retired|5|I would convict me." };
    public static List<(string who, int stars, string text)> Reviews(Ware w)
    {
        var l = new List<(string, int, string)>(); void Add(string s) { var f = s.Split('|'); l.Add((f[0], f[1][0] - '0', f[2])); } if (w.odd != null && w.odd.reviews != null) foreach (var s in w.odd.reviews) Add(s); else if (REVIEWS.TryGetValue(w.key, out var r)) foreach (var s in r) Add(s); int h = 7; foreach (char c in w.key) h = h * 31 + c; Add(Anybody[(h & 0x7fffffff) % Anybody.Length]); return l;
    }
}
