using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// Yowl, the city's social app: people "yowl", others "howl" at it, and your followers are your pack. The city talks about what
// really happens (Bus events and a few things watched here), and reacts to what you post.
public static class Yowl
{
    public class Who { public string name, handle; public Color c; } static readonly Dictionary<string, Who> who = new Dictionary<string, Who>(); static readonly List<Who> all = new List<Who>(); public static string meName = "Rafe", meHandle = "rafeintown"; public static readonly Color ME = Hex("ff8f3f");
    class Mine { public Post p; public float age, target, gain, gave, next; public int left, score; public string cat; } static readonly List<Mine> mine = new List<Mine>(); class Due { public float t; public string cat, place, cash; public Post about; } static readonly List<Due> due = new List<Due>();
    public static int news; public static string lastBuzz; static float ambient, tickT, watchT, speedT, crashT, lastV; static int stars = -1, kills, step; static bool alien, rare, filled, wasBusy; static readonly Dictionary<string, float> cool = new Dictionary<string, float>(); static readonly Dictionary<string, List<int>> bags = new Dictionary<string, List<int>>(); static Game G => Game.I;

    // ------------------------------------------------------------------ the regulars
    static readonly string[] PEOPLE = { "Strip Ticker|stripticker|34d399", "Dusty Nickels|dustynickels|d9a441", "Marge on the Strip|margeonthestrip|f472b6", "Still Hot|stillhot|f97316", "Third Plate|thirdplate|65a30d", "Meter Running|meterrunning|eab308", "Neon Nadia|neonnadia|d946ef", "Tin Foil Terry|tinfoilterry|94a3b8", "Bride Tribe 14|bridetribe14|ec4899", "Keys Please|keysplease|3b82f6", "Grandma Dot|grandmadot|c4b5fd", "The Great Kyle|thegreatkyle|7c3aed", "Sandy Pete|sandypete|a16207", "Half Past News|halfpastnews|dc2626", "Strip Traffic|striptraffic|14b8a6", "Poolside Paula|poolsidepaula|22d3ee", "Jumpsuit Local 9|jumpsuitlocal9|e5e7eb", "Raoul Lifts|raoullifts|991b1b", "Night Shift Jo|nightshiftjo|7dd3fc", "Tow Truck Tina|towtina|fb923c", "Fold Again|foldagain|6b7280", "Captain Karaoke|captkaraoke|a3e635", "Block Watch Barb|blockwatchbarb|16a34a", "Where Is My Hotel|whereismyhotel|fda4af", "Chapel Chip|chapelchip|fef08a", "Scanner Sam|scannersam|475569", "Cactus Kid|cactuskid|34d399" };

    // ------------------------------------------------------------------ what they say. "handle: text" is somebody's own line; {street} {district} {place} {cash} {time} {n} are filled in
    static readonly Dictionary<string, string[]> SAY = new Dictionary<string, string[]>
    {
        { "ambient", new[] {
            "dustynickels: The slot machine and I agreed to see other people. I was back in nine minutes.", "margeonthestrip: Paid eleven dollars for a bottle of water. Having the receipt framed.", "stillhot: Forecast: hot. Later: hot. Weekend: you will never guess.", "thirdplate: Buffet review: the shrimp looked me in the eye. Two stars, for confidence.",
            "meterrunning: Passenger said follow that car. It was parked. Easiest fare of my life.", "neonnadia: Somebody fixed the flickering sign on {street}. I miss the flicker.", "tinfoilterry: Why are the pigeons on {street} all facing north? WHY.", "bridetribe14: We lost the bride. We found a bride. We are fairly sure it is the same bride.",
            "keysplease: Valet tip: if your car has a name, tell me the name. She worries.", "grandmadot: HELLO THIS IS DOT. HOW DO I MAKE THE LETTERS SMALL", "thegreatkyle: Tonight I will make a volunteer disappear. Last night's volunteer, please call me.", "sandypete: Saw a lizard doing push-ups. He saw me doing none. We both moved on.",
            "halfpastnews: Study: nine out of ten people on {street} are lost. The tenth is lying.", "striptraffic: {street}: slow. Cause: people looking at other people who are slow.", "poolsidepaula: Day four by the pool. I have become the pool.", "jumpsuitlocal9: Union reminder: sequins are a tool, not a toy. Stretch before you strut.",
            "raoullifts: Carried all the groceries in one trip. No witnesses. Telling you now.", "nightshiftjo: Shift so far: three sunburns, two stiletto injuries, one man glued to a statue.", "towtina: If the sign says no parking and you say just five minutes, I hear a dinner bell.", "foldagain: Folded two aces because the dealer looked sad. I am too kind for this game.",
            "captkaraoke: Sang the same ballad four times last night. They were all for you, bartender.", "blockwatchbarb: To whoever painted their mailbox Sunset Coral: we had a MEETING about this.", "whereismyhotel: My hotel had a fountain. They ALL have a fountain. Send help.", "chapelchip: Married eleven couples today. Nine of them on purpose.",
            "scannersam: Scanner just said never mind, it was only a goose. I need the full story.", "cactuskid: Hugged a cactus for a dare. Ask me how I am. Do not touch me.", "A street magician guessed my card. It was my credit card. Well played.", "{district}, {time}. Nobody is asleep and nobody is fine.", "The escalator on {street} is broken. It is now stairs. We are adapting.",
            "The exit of any casino is wherever you have given up looking.", "My parking garage has six levels of regret.", "The man dressed as a robot on {street} needs oil and possibly a hug.", "Found a chip in my shoe. Either I am lucky or I walk strangely.", "To whoever is honking on {street}: we all heard you. Nobody agrees with you.", "Ordered a small coffee. It came with a straw and a lifeguard.",
            "I have a system for roulette. The system is crying.", "My room has a view of another room. We wave now.", "Somebody proposed at the fountain. Somebody else said yes. Awkward.", "A pigeon stole my fry and looked back. This is its city.", "Tourist tip: the cheap parking is in your heart. All other parking is forty dollars.", "The sidewalk on {street} could fry an egg. I know because I dropped one.",
            "dustynickels: Update: the nickel machine remembers me. It sighed.", "thirdplate: They put a fourth fork on the table. I respect ambition.", "keysplease: A man tipped me with a live crab today. Best shift ever.", "stillhot: Tonight's low is a word we use very loosely.", "poolsidepaula: The lifeguard says I have to go home. I said I AM home, Brad.", "foldagain: Bluffed a man out of his watch. It was an hour slow. He bluffed me.", "chapelchip: Two grooms, one tiger costume, zero questions. I love this job.", "captkaraoke: Reminder that the key change is a promise, not a threat.",
            "thegreatkyle: The rabbit has asked for a raise. It is not a trick. He has a lawyer.", "grandmadot: I WON FORTY DOLLARS AND A HAT. WHICH ONE OF YOU TOOK THE HAT", "towtina: Towed a limousine today. It kept going. So long. It was so long.", "scannersam: Overheard: suspect is a goose again. Same goose.", "jumpsuitlocal9: We have merged with the pirate show. Meetings are louder now.", "sandypete: The desert called. It said: bring water, you fool.", "whereismyhotel: Found a hotel! It was not mine. Very nice bathrobe though.", "bridetribe14: Matching shirts arrived. They say Bird Tribe. We are leaning in." } },
        { "boom", new[] {
            "Big boom near {street}. My soup moved.", "That was either an explosion or a new show. Both seem over budget.", "halfpastnews: Explosion reported near {street}. Officials confirm that it was loud.", "The windows on {street} just did the wave.", "My car alarm, your car alarm, everybody's car alarm. A symphony.", "If that was a gender reveal, it's a crater.", "blockwatchbarb: Smoke over {district}. This violates quiet hours AND the colour code.", "I felt that one in my fillings.", "A hubcap just rolled past my table like it paid rent.",
            "nightshiftjo: Night just got interesting. Stay away from {street}, please.", "Dog is under the couch. I am next to the dog.", "grandmadot: WHO IS MOVING FURNITURE ON {street}", "scannersam: Scanner went quiet, then somebody just whispered wow.", "towtina: If it's still burning I charge extra.", "raoullifts: Dropped my weights when {street} exploded. New personal worst." } },
        { "police", new[] {
            "Sirens on {street} again. Somebody skipped the valet tip.", "scannersam: Suspect on {street}. Description: in a hurry.", "Two police cars just passed me like I was a painting.", "An officer asked if I saw anything. I saw so much. None of it useful.", "Cops on {street}. I stood very still in case they only see movement.", "My date ran when the sirens started. I have questions.", "keysplease: Somebody told the valet: keep it running. It was a police car. He kept it running.", "striptraffic: {street}: police activity. Please slow down, stare, and pretend you are not staring." } },
        { "chase", new[] {
            "There is a helicopter over {street} and for once it is not about me.", "Police chase through {district}! I have never seen a taxi reverse that fast.", "Somebody just drove through my lunch. Not past it. Through it.", "Road block on {street}. I brought chairs.", "Live from my balcony: chase on {street}, popcorn on the stove.", "The getaway driver used a turn signal. Raised right.", "So far: nine cruisers, one helicopter, zero parking spots.", "To the driver being chased down {street}: your left tail light is out.", "striptraffic: {street}: closed, open, closed, on fire, closed.",
            "halfpastnews: High speed pursuit in {district}. Our helicopter is stuck behind their helicopter.", "meterrunning: Passenger says follow that chase. Best meter night of the year.", "scannersam: They just called for EVERYBODY. Like, the bike unit too.", "towtina: Following the chase at a respectful distance. It's like trick-or-treating.", "Counted the sirens to fall asleep. Got to fourteen and bought a ticket instead." } },
        { "army", new[] {
            "There is a TANK on {street}. It took the carpool lane.", "The army is here. My landlord is still not here about the sink.", "Soldiers on {street}. Very polite. Very, very armed.", "towtina: Tank parked across two spots. I'm not towing that.", "margeonthestrip: We came for the buffet. This was not in the brochure.", "tinfoilterry: First the tanks. THEN the sky. Write this down.", "bridetribe14: Asked a soldier for a photo. He said no. Then he smiled. Then BOOM.", "chapelchip: Cancelled the 4 o'clock. Groom is in a tank. Long story." } },
        { "lost", new[] { "And just like that the sirens stopped. Either they lost them or found donuts.", "Whoever outran the cops in {district}: textbook. You also clipped my mirror.", "halfpastnews: Police have temporarily misplaced the suspect.", "Chase is over. The street smells like rubber and free entertainment.", "scannersam: Scanner, verbatim: well, shoot.", "They got away?! I had ten dollars on the cops. Never again." } },
        { "busted", new[] { "They got somebody on {street}. Hands up, shoelaces untied.", "Arrest on {street}. The crowd clapped. I clapped. I don't know why.", "scannersam: Suspect in custody. The goose remains at large.", "Saw an arrest on {street}. The perp asked for a better angle. Respect." } },
        { "hurt", new[] { "nightshiftjo: We've got one from {street}. Breathing, complaining. Good signs.", "Ambulance on {street}. Hope they're okay. Hope they have insurance.", "Somebody just lost an argument with {street}." } },
        { "rob", new[] {
            "Somebody robbed {place}! I was IN LINE.", "{place} just got hit for {cash}. My last paycheck got hit for more.", "Robbery at {place}. The clerk says they said thank you. Manners matter.", "Did anyone see which way they went from {place}? Asking for everyone.", "{place} is closed for a quick little crime scene.", "They took the cash from {place} and left the nachos. Amateurs.", "halfpastnews: {place} robbed. Police seek a person who looked like they were leaving.", "I had a coupon for {place}. This is what I get.", "scannersam: {cash} gone from {place}. Scanner sounds impressed.", "meterrunning: Somebody with a very heavy bag just offered me triple to leave {place}. I said quadruple." } },
        { "mug", new[] { "Somebody just got mugged on {street}. Keep your wallet in your sock.", "A guy on {street} lost {cash} and most of his dignity.", "Mugging on {street}. The mugger said please. Is this better or worse?", "margeonthestrip: Hold your bags on {street} tonight, sweethearts.", "The only thing in my wallet is a coupon. Try me, {street}." } },
        { "van", new[] { "Somebody hit the armoured van! There are twenties in the gutter on {street}.", "scannersam: Armoured van, {cash}, {street}. Scanner just went very loud.", "That van was armoured like my diet. Open in two minutes.", "It is raining small bills on {street}. I have an umbrella and NO shame." } },
        { "atm", new[] { "Somebody opened the cash machine on {street} without a card.", "The ATM on {street} gave out {cash}. I get a fee. Fair world.", "halfpastnews: Cash machine on {street} emptied. Nearby slot machines deny everything." } },
        { "bank", new[] { "They robbed {place}. The actual bank. With the actual vault.", "{cash} out of {place}. Somebody is buying a boat.", "halfpastnews: BANK ROBBERY at {place}. Witnesses describe everybody as tall.", "scannersam: Every unit to {place}. EVERY unit. Even the goose guy.", "My savings were in {place}. Both of my savings." } },
        { "alien", new[] {
            "THE SKY HAS A LID ON IT", "tinfoilterry: I TOLD YOU. I TOLD ALL OF YOU. I am so scared and so right.", "keysplease: Is that ship valet or self-park?", "The saucers are faster than the monorail. I'm only reporting facts.", "striptraffic: Little green light over {street}. Not the traffic light. That one is gone.", "One of them looked at me. I waved. It blinked, with its whole body, and was over there.", "thirdplate: Buffet is still open. Priorities, people.", "poolsidepaula: Dear visitors, we are from the pool. We come in peace. And floaties.", "grandmadot: THERE IS A DISH OVER MY HOUSE. NOT THE TV KIND",
            "Aliens in {district}. Rents finally coming down.", "If they take me, tell my plants I tried.", "blockwatchbarb: Unregistered spacecraft may not hover over the pool after 10 PM. There are RULES.", "jumpsuitlocal9: The union confirms: none of those are ours.", "thegreatkyle: I make coins disappear. They made a BUS disappear. I'm going home.", "Traffic update: up. All of it. Up.", "cactuskid: One of them hugged a cactus. I have never felt so seen.", "whereismyhotel: Asked a saucer for directions. It did not know either.", "dustynickels: Everybody ran out of the casino. All the machines are FREE. Pray for me.", "captkaraoke: They are humming. It's in B flat. I can work with B flat." } },
        { "alienwin", new[] { "SOMEBODY SHOT IT DOWN. SOMEBODY IN THIS CITY SHOT IT DOWN.", "The mothership is down. The street sweepers want a word.", "towtina: Free scrap in {district}. Bring a really big truck. I am the really big truck.", "Humans one, visitors nil. Drinks?", "halfpastnews: BREAKING: it broke.", "tinfoilterry: I would like to thank nobody, because NOBODY listened. But well shot." } },
        { "alienend", new[] { "They left. They didn't even tip.", "Sky's back. Everyone act normal.", "stillhot: And now the weather: sky. Just sky. Enjoy it.", "keysplease: They left without their ticket. I am keeping the spot." } },
        { "rare", new[] { "WAIT. Was that the red roadster with the rockets?!", "The ghost car is real. I saw it on {street}. It hissed at me.", "Somebody found the hidden roadster. I had a spreadsheet. I HAD A SPREADSHEET.", "keysplease: Whoever has the keys to that red roadster: I will be your valet for life.", "A red car just went past without a sound or a care in the world.", "That roadster JUMPED. Cars don't jump. I checked.", "meterrunning: Got overtaken by something red. Then by its noise. Then by my own doubts." } },
        { "crash", new[] { "Fender bender on {street}. Correction: fender ender.", "Somebody parked on {street} at sixty miles an hour.", "Crunch on {street}. Not the good kind.", "towtina: That corner on {street}, again. I'm buying it a nameplate.", "Insurance companies of {district}: good morning.", "The lamp post on {street} had the right of way.", "The car on {street} now has a different shape. Very modern.", "striptraffic: {street}: accident. Both drivers say it was the moon." } },
        { "kill", new[] { "Something awful just happened on {street}. Stay inside.", "Screaming on {street}, everybody running. Please be safe out there.", "Police tape on {street}. I'm taking the long way home.", "nightshiftjo: We're on our way to {street}. Make room, please.", "blockwatchbarb: Violence on {street}. Lock your doors. This is not a drill, Gary.", "{street} is not okay tonight. Hug somebody." } },
        { "jack", new[] { "My neighbour's car just left without my neighbour.", "Carjacking on {street}. They kept the playlist.", "If you see a car full of my stuff: that's my car. And my stuff.", "keysplease: That is NOT how valet works.", "scannersam: Stolen vehicle, {street}. Owner says the thief adjusted the mirrors first. Professional." } },
        { "speed", new[] { "Something just went down {street} at the speed of bad decisions.", "Was that a car or a rumour?", "My hat is in {district}. I am on {street}. A car did this.", "striptraffic: {street}: one vehicle moving in a different time zone.", "The radar sign on {street} just printed a question mark." } },
        { "photo", new[] { "Somebody on {street} is taking pictures like they're getting paid. Angles, darling.", "I photobombed a stranger on {street}. You're welcome, stranger.", "neonnadia: Saw a new photographer on {street}. Good stance. Bad shoes.", "Smile, {street}. There's a camera about.", "Was blinking in the only photo of me taken this year. Thanks, {street}." } },
        { "taxi", new[] { "meterrunning: Great passenger tonight. Nobody jumped out. Five stars.", "meterrunning: He said keep the change. It was exact change. Still, the gesture.", "Shared a light with a cab on {street}. The passenger looked like trouble with luggage." } },
        { "date", new[] { "Saw the cutest two near {street}. One of them has a getaway driver's haircut.", "chapelchip: Two lovebirds just walked past the chapel slowly. I waved. They ran.", "Love is real and it is blocking the sidewalk on {street}." } },
        { "mission", new[] { "Strange things going on in {district} tonight. I know nothing. I said nothing.", "scannersam: Something went down in {district}. Scanner says it went down WELL.", "Heard a car door, a whisper and a duffel bag on {street}. Classic." } },
        { "store", new[] { "Somebody bought half of {place}. The other half is nervous.", "Line at {place} moved fast today. Somebody paid in cash and did not count it." } },
        { "delivery", new[] { "Somebody just had a {place} brought to the kerb on {street}. I had to carry my own couch.", "keysplease: A {place} delivered to the door. Where is MY door, where is MY {place}?", "Two people met on {street}, one left with a {place}. City of love.", "Saw a delivery on {street} that was on time. I need to lie down.", "thirdplate: They deliver a {place} now? They will not even deliver my soup." } },
        { "tank", new[] { "One of those tanks has a very happy civilian in it.", "I don't think that tank is being driven by the army any more.", "keysplease: He handed me the keys to a TANK." } },
    };
    // ------------------------------------------------------------------ what they answer to your posts
    static readonly Dictionary<string, string[]> ANSWER = new Dictionary<string, string[]>
    {
        { "alien", new[] { "RUN", "Zoom in. The left one is WAVING.", "My cousin said swamp gas. My cousin is gone now.", "Ten out of ten, would be abducted.", "tinfoilterry: Finally. EVIDENCE. Saving this to four drives.", "Is it just me or are they kind of shiny?", "grandmadot: TELL IT I SAID HELLO", "Do they validate parking?", "How are you holding the camera this steady??", "keysplease: Not parking that.", "This is the best picture ever taken in this city." } },
        { "boom", new[] { "WHY are you standing so close", "The sky did not do anything to you.", "Great composition. Please leave.", "nightshiftjo: Back up. Further. Further.", "Is everybody okay?!", "That's my street. THAT'S MY STREET.", "halfpastnews: Can we use this? We pay in exposure.", "The lighting though.", "towtina: Dibs on what's left." } },
        { "police", new[] { "Is that because of you? Blink twice.", "scannersam: Heard you on the scanner. Love your work.", "Delete this before they see it.", "Officer on the left has great hair.", "Front row seats! Jealous.", "Asking for a friend: which way are they looking?", "You're either very brave or very guilty.", "The sirens really bring out your eyes." } },
        { "rare", new[] { "WHERE. WHERE IS THIS. WHERE.", "I have looked for that car for two years.", "keysplease: Please let me park it. Once. Gently.", "That paint! I need to sit down.", "Trade you my hatchback and my brother.", "Does it really hiss?", "Unreal. Literally unreal." } },
        { "place", new[] { "Great shot of {place}!", "I got married there. And divorced there.", "Never looked this good when I was in it.", "Love this town.", "neonnadia: Nice lines. Next time wait for the blue hour.", "thirdplate: The buffet in there is a solid second plate.", "Frame it.", "I can hear this picture.", "dustynickels: My money lives there now.", "Adding it to my list. It's a long list." } },
        { "people", new[] { "I'm in this and I do not like it.", "That's my uncle in the back.", "Everyone looks so lost. Beautiful.", "I was there! Third elbow from the left.", "People watching, elite level.", "The guy in the middle owes me money." } },
        { "selfie", new[] { "Looking good!", "New haircut?", "You look like somebody who knows a guy.", "margeonthestrip: So handsome! Are you eating enough?", "Great light, suspicious smile.", "Okay, cheekbones.", "The background is trying to steal the show.", "Teach me that face." } },
        { "car", new[] { "Is that yours? Whose is it?", "Nice wheels.", "raoullifts: I could lift that.", "Clean ride.", "Bet it drinks more than my uncle." } },
        { "plain", new[] { "Nice.", "Is that a wall?", "Deep.", "I'd hang this in a hallway.", "Not sure what I'm looking at. Howled anyway.", "First.", "grandmadot: LOVELY DEAR. WHAT IS IT", "Minimalist. Or thumb on the lens?", "Sure, why not." } },
        { "talk", new[] { "Same.", "Welcome to the desert.", "Big if true.", "I felt this.", "margeonthestrip: Sending love and sandwiches.", "Somebody give this person a microphone.", "Elaborate. No, don't." } },
    };
    static readonly string[] REPLY = { "Ha! Good one.", "Stay safe out there.", "I was there. Can confirm.", "This city, honestly.", "Who raised you?", "Meet me at the fountain." }, BACK = { "Ha! Somebody gets it.", "Finally, a reply that isn't my mother.", "You and me, we should yowl more.", "Noted, stranger.", "Following you now. Don't make it weird." };

    // ------------------------------------------------------------------ starting over
    public static void Reset()
    {
        if (all.Count == 0) foreach (var s in PEOPLE) { var f = s.Split('|'); var w = new Who { name = f[0], handle = f[1], c = Hex(f[2]) }; all.Add(w); who[w.handle] = w; }
        mine.Clear(); due.Clear(); cool.Clear(); bags.Clear(); news = 0; lastBuzz = null; ambient = 25; stars = -1; alien = rare = filled = wasBusy = false; kills = -1; lastV = 0; crashT = speedT = 0; step = Mathf.Max(step, 0);
    }
    public static void Seen() { news = 0; }
    static string Street(out string district) { string s = World.Location(G.PlayerPos, out district); return string.IsNullOrEmpty(s) ? district == "Clark County" ? "the desert road" : "the back street" : s; }
    static string Fill(string s, string place, string cash)
    {
        if (s.IndexOf('{') < 0) return s; string st = Street(out var d); return s.Replace("{street}", st).Replace("{district}", d).Replace("{place}", string.IsNullOrEmpty(place) ? "the corner store" : place).Replace("{cash}", string.IsNullOrEmpty(cash) ? "a pile of cash" : cash).Replace("{time}", Clock(G.timeOfDay)).Replace("{n}", G.wanted.ToString());
    }
    // a bag of lines that is emptied before anything comes twice
    static string Draw(string key, string[] lines) { if (!bags.TryGetValue(key, out var b)) bags[key] = b = new List<int>(); if (b.Count == 0) for (int i = 0; i < lines.Length; i++) b.Add(i); int k = UnityEngine.Random.Range(0, b.Count); var s = lines[b[k]]; b.RemoveAt(k); return s; }
    static Who Speaker(ref string s, string not = null)
    {
        int i = s.IndexOf(": ", StringComparison.Ordinal); if (i > 0 && i < 18 && who.TryGetValue(s.Substring(0, i), out var w)) { s = s.Substring(i + 2); return w; } for (int t = 0; t < 6; t++) { w = all[UnityEngine.Random.Range(0, all.Count)]; if (w.handle != not && w.handle != "grandmadot" && w.handle != "striptraffic" && w.handle != "halfpastnews") return w; } return all[0];
    }
    static Post Say(string cat, string place = null, string cash = null)
    {
        if (!SAY.TryGetValue(cat, out var lines)) return null; string s = Draw(cat, lines); var w = Speaker(ref s); bool big = cat != "ambient"; var p = new Post { author = w.name, handle = w.handle, color = w.c, text = Fill(s, place, cash), likes = (int)(UnityEngine.Random.Range(2, 60) * (cat.StartsWith("alien") ? 18 : big ? 4 : 1)) }; Feed.Add(p);
        if (UnityEngine.Random.value < (big ? .6f : .25f)) { var t = REPLY[UnityEngine.Random.Range(0, 4)]; var r = all[UnityEngine.Random.Range(0, all.Count)]; if (r != w) p.comments.Add((r.name, t)); } return p;
    }
    // business news
    public static Post Wire(string line) { if (!who.TryGetValue("stripticker", out var w)) w = all.Count > 0 ? all[0] : new Who { name = "Strip Ticker", handle = "stripticker", c = Hex("34d399") }; return Feed.Add(new Post { author = w.name, handle = w.handle, color = w.c, text = line, likes = UnityEngine.Random.Range(8, 240) }); }
    // several people talk about the same thing over the next while
    static void Talk(string cat, float wait, int n, string place = null, string cash = null)
    {
        if (cool.TryGetValue(cat, out float until) && Time.time < until) return; cool[cat] = Time.time + wait; float t = UnityEngine.Random.Range(1.5f, 4f); for (int i = 0; i < n && due.Count < 14; i++) { due.Add(new Due { t = t, cat = cat, place = place, cash = cash }); t += UnityEngine.Random.Range(4f, 16f); }
    }
    public static void OnBus(string e, object a)
    {
        switch (e)
        {
            case "boom": Talk("boom", 22, 2); break; case "stars": if (a is int s) Stars(s); break; case "aliens.begin": Talk("alien", 20, 6); break; case "aliens.end": Talk(a is bool b && b ? "alienwin" : "alienend", 30, 4); break; case "rare.found": Talk("rare", 60, 3); break;
            case "robbed": { var r = a as RobInfo; string kd = r?.kind ?? ""; Talk(kd == "mugging" ? "mug" : SAY.ContainsKey(kd) && (kd == "van" || kd == "atm" || kd == "bank") ? kd : "rob", 15, kd == "mugging" ? 1 : 3, PhoneWallet.Nice(r?.place), r != null && r.amount > 0 ? "$" + r.amount.ToString("N0") : null); break; }
            case "ped.killed": if (!(a is Ped dead && dead && dead.Alien)) Talk("kill", 40, 2); break; case "photo": if (UnityEngine.Random.value < .5f) Talk("photo", 70, 1); break; case "taxi.done": Talk("taxi", 60, 1); break; case "date.done": Talk("date", 60, 1); break; case "mission.done": Talk("mission", 60, 2); break; case "store.bought": if (Shops.open != null && UnityEngine.Random.value < .3f) Talk("store", 120, 1, PhoneWallet.Nice(Shops.open.name)); break; case "store.delivered": if (UnityEngine.Random.value < .6f) Talk("delivery", 90, 1, a as string); break;
            case "crime": { var c = (a as string ?? "").ToUpperInvariant(); if (c.Contains("JACK") || c.Contains("STOLEN")) Talk("jack", 40, 1); break; } case "car.entered": if (a is Car car && car && car.ai && !car.owned) Talk("jack", 60, 1); break;
        }
    }
    static void Stars(int n)
    {
        int old = stars; stars = n; if (old < 0 || n == old) return; if (n > old) { if (n >= 6) Talk("alien", 20, 5); else if (n >= 5) Talk("army", 30, 3); else if (n >= 3) Talk("chase", 24, 3); else Talk("police", 28, 1); } else if (n == 0 && !G.busy && old < 6) Talk("lost", 20, old >= 3 ? 2 : 1);
    }

    // ------------------------------------------------------------------ every frame
    public static void Tick(float dt)
    {
        if (all.Count == 0) Reset(); if (!filled) { filled = true; rare = RareCar.found; alien = Aliens.Active; kills = G.kills; wasBusy = G.busy; if (Feed.posts.Count == 0) { var l = new List<Post>(); for (int i = 0; i < 12; i++) { var p = Say("ambient"); if (p != null) l.Add(p); } for (int i = 0; i < l.Count; i++) l[i].hour = Mathf.Repeat(G.timeOfDay - (l.Count - 1 - i) * .43f - .1f, 24); } }
        for (int i = due.Count - 1; i >= 0; i--) { var d = due[i]; d.t -= dt; if (d.t > 0) continue; due.RemoveAt(i); if (d.about != null) { d.about.comments.Add((all[UnityEngine.Random.Range(0, all.Count)].name, d.cat)); if (d.about.mine) news++; Feed.Changed(); if (Phone.IsOpen) Dirty(); } else Say(d.cat, d.place, d.cash); }
        ambient -= dt; if (ambient <= 0) { ambient = UnityEngine.Random.Range(45f, 75f); if (due.Count < 3) { Say(G.wanted >= 3 && UnityEngine.Random.value < .6f ? "chase" : Aliens.Active ? "alien" : "ambient"); } }
        watchT -= dt; if (watchT <= 0) { watchT = .15f; Watch(); } tickT -= dt; if (tickT <= 0) { tickT = .6f; React(.6f); }
    }
    // things nobody announces
    static void Watch()
    {
        if (G.wanted != stars) Stars(G.wanted); if (Aliens.Active != alien) { alien = Aliens.Active; if (alien) Talk("alien", 20, 6); } if (RareCar.found != rare) { rare = RareCar.found; if (rare) Talk("rare", 60, 3); } if (kills < 0) kills = G.kills; if (G.kills != kills) { if (G.kills > kills && !Aliens.Active) Talk("kill", 40, 2); kills = G.kills; }
        if (G.busy != wasBusy) { wasBusy = G.busy; if (G.busy) Talk(G.health <= 0 ? "hurt" : Aliens.Active ? "alien" : "busted", 20, 1); }
        var p = G.player; if (p.Driving && p.car && p.car.rb) { float v = p.car.rb.linearVelocity.magnitude; if (lastV - v > 8.5f && Time.time > crashT) { crashT = Time.time + 25; Talk("crash", 25, 1); } if (v > 52 && Time.time > speedT) { speedT = Time.time + 70; Talk("speed", 70, 1); } if (p.car.tracked) Talk("tank", 240, 1); lastV = v; } else lastV = 0;
    }

    // ------------------------------------------------------------------ what a picture is worth
    static readonly (string key, int pts, string cat)[] VALUE = { ("mothership", 100, "alien"), ("saucer", 88, "alien"), ("alien", 84, "alien"), ("explosion", 62, "boom"), ("police chase", 58, "police"), ("rare roadster", 56, "rare"), ("tank", 50, "police"), ("burning", 44, "boom"), ("army", 42, "police"), ("soldier", 42, "police"), ("SWAT", 40, "police"), ("crime scene", 38, "police"), ("helicopter", 34, "police"), ("fire", 34, "boom"), ("police", 24, "police"), ("giant sphere", 30, "place"), ("big wheel", 26, "place"), ("fountain show", 28, "place"), ("tower", 22, "place"), ("pyramid", 24, "place"), ("sports car", 14, "car"), ("sunset", 14, "place"), ("crowd", 14, "people"), ("ambulance", 12, "car"), ("city lights", 8, "place"), ("selfie", 8, "selfie"), ("people", 6, "people"), ("person", 5, "people"), ("taxi", 5, "car"), ("car", 4, "car") };
    static bool IsPlace(string s) { foreach (var st in World.stores) if (string.Equals(st.name, s, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    static (int pts, string cat) Worth(string s) { foreach (var v in VALUE) if (s.IndexOf(v.key, StringComparison.OrdinalIgnoreCase) >= 0) return (v.pts, v.cat); if (IsPlace(s)) return (18, "place"); foreach (var c in Contacts.all) if (c.name == s) return (10, "people"); return (2, "plain"); }
    public static int Score(PhotoInfo p) { if (p == null) return 2; int best = 2, sum = 0; foreach (var s in p.subjects) { int v = Worth(s).pts; best = Mathf.Max(best, v); sum += v; } return best + Mathf.Min(40, (sum - best) / 4); }
    static string Category(PhotoInfo p, out string subject) { subject = null; if (p == null) return "talk"; int best = -1; string cat = "plain"; foreach (var s in p.subjects) { var (v, c) = Worth(s); if (v > best) { best = v; cat = c; subject = s; } } if (p.selfie && best < 20) return "selfie"; return cat; }
    static readonly Dictionary<string, string[]> CAPTION = new Dictionary<string, string[]>
    {
        { "alien", new[] { "We are not alone and they have terrible parking.", "Do they take reservations?", "Somebody tell Terry he was right." } }, { "boom", new[] { "Everything is fine on {street}.", "This is why I don't park on {street}.", "Hot take from {district}." } }, { "police", new[] { "Not guilty. Today.", "Free concert on {street}. Mostly sirens.", "They seem to know me." } },
        { "rare", new[] { "Found the unicorn.", "It's real. It hisses. It's mine.", "Nobody touch it. Nobody breathe on it." } }, { "place", new[] { "{x}, looking expensive.", "Me and {x}, a love story.", "{x} at {time}. No filter, no plan." } }, { "people", new[] { "Nobody here knows where they are going.", "People of {street}, I see you.", "My kind of crowd. Loud and lost." } },
        { "car", new[] { "Four wheels and a bad idea.", "It followed me home. Can I keep it?", "Dream big, park crooked." } }, { "selfie", new[] { "New city, same face.", "Lighting by {district}.", "Yes, this is my good side. Both are." } }, { "plain", new[] { "A picture of {street}. You're welcome.", "Art. Probably.", "I had to show somebody." } },
        { "talk", new[] { "Just woke up. The city is still here.", "Feeling lucky. Send help.", "{district} at {time}. I could get used to this.", "Who else is out on {street} tonight?", "Broke, but with excellent views." } },
    };
    static string Article(string s) => string.IsNullOrEmpty(s) ? "this" : IsPlace(s) || char.IsUpper(s[0]) ? PhoneWallet.Nice(s) : char.ToUpperInvariant(s[0]) + s.Substring(1);
    // five things to write under a picture, the first ones about what is on it
    public static List<string> Captions(PhotoInfo p)
    {
        var l = new List<string>(); string cat = Category(p, out var x); void Add(string s) { var a = Article(x); s = Fill(s.StartsWith("{x}") ? a + s.Substring(3) : s.Replace("{x}", IsPlace(x ?? "") ? a : x ?? "this"), null, null); if (!l.Contains(s)) l.Add(s); } foreach (var s in CAPTION[cat]) Add(s); if (p != null) { if (p.selfie && cat != "selfie") Add("Me, {x}, and a very good zoom.".Replace("{x}", x ?? "the view")); foreach (var s in CAPTION["plain"]) { if (l.Count >= 5) break; Add(s); } if (!string.IsNullOrEmpty(p.place) && l.Count >= 5) l[4] = "Greetings from " + p.place + "."; } while (l.Count > 5) l.RemoveAt(l.Count - 1); return l;
    }

    // ------------------------------------------------------------------ your posts
    public static Post Publish(PhotoInfo p, string text)
    {
        var post = new Post { author = meName, handle = meHandle, color = ME, text = text, photo = p?.tex, mine = true }; int score = p == null ? 5 : Score(p); string cat = Category(p, out _); int again = 0; if (p != null) foreach (var o in Feed.posts) if (o.mine && o.photo == p.tex) again++; score = Mathf.Max(1, score / (1 + again * 3));
        float reach = 1 + Mathf.Sqrt(Mathf.Max(0, Feed.followers)) / 3f; float target = Mathf.Max(2, score * UnityEngine.Random.Range(.75f, 1.35f) * reach); mine.Add(new Mine { p = post, target = target, gain = score < 5 ? UnityEngine.Random.value : target * UnityEngine.Random.Range(.10f, .20f), left = Mathf.Min(9, 1 + score / 11 + (UnityEngine.Random.value < .5f ? 1 : 0)), next = UnityEngine.Random.Range(3f, 8f), score = score, cat = cat }); Feed.Add(post); Phone.Beep(PhoneArt.Whoosh, .4f, 1.25f); return post;
    }
    static readonly int[] STEPS = { 25, 50, 100, 250, 500, 1000, 2500, 5000, 10000, 25000, 50000, 100000, 1000000 };
    static void React(float dt)
    {
        bool any = false;
        for (int i = mine.Count - 1; i >= 0; i--)
        {
            var m = mine[i]; m.age += dt; int want = (int)(m.target * (1 - Mathf.Exp(-m.age / 24f))) + (m.p.liked ? 1 : 0); if (want > m.p.likes) { m.p.likes = want; any = true; }
            float f = m.gain * (1 - Mathf.Exp(-m.age / 30f)); int add = (int)(f - m.gave); if (add > 0) { m.gave += add; Follow(add); any = true; }
            m.next -= dt; if (m.left > 0 && m.next <= 0) { m.left--; m.next = UnityEngine.Random.Range(4f, 13f); Comment(m); any = true; }
            if (m.age > 150) mine.RemoveAt(i);
        }
        // a little life in what the others said
        if (Feed.posts.Count > 0 && UnityEngine.Random.value < .35f) { var p = Feed.posts[UnityEngine.Random.Range(0, Mathf.Min(8, Feed.posts.Count))]; if (!p.mine) { p.likes += UnityEngine.Random.Range(1, 4); any = true; } } if (any) { Feed.Changed(); if (Phone.IsOpen && (Phone.Page is YowlPage || Phone.Page is PostPage)) Dirty(); }
    }
    static void Follow(int n) { int old = Feed.followers; Feed.followers += n; foreach (int s in STEPS) if (old < s && Feed.followers >= s) { lastBuzz = $"Your pack is now {s:N0} strong."; news++; Notify.Push("Yowl", lastBuzz, Hex("ff7a4d")); break; } }
    static void Comment(Mine m)
    {
        if (!ANSWER.TryGetValue(m.cat, out var l)) l = ANSWER["plain"]; string s = Draw("a." + m.cat, l), name; Contact friend = null; if (UnityEngine.Random.value < .3f) { int k = 0; foreach (var c in Contacts.all) if (!c.hidden && !c.dead && !HomePage.Service(c) && c.relation >= 10 && UnityEngine.Random.Range(0, ++k) == 0) friend = c; }
        if (friend != null && s.IndexOf(": ", StringComparison.Ordinal) < 0) name = friend.name; else name = Speaker(ref s).name; s = s.Replace("{place}", "this place"); m.p.comments.Add((name, s)); news++; lastBuzz = $"{name}: {s}"; if (m.p.comments.Count == 1 || m.score > 40 && m.p.comments.Count == 4) Notify.Push("Yowl", lastBuzz, Hex("ff7a4d")); else if (Phone.IsOpen) Phone.Beep(PhoneArt.Pop, .18f);
    }
    public static void Like(Post p) { p.liked = !p.liked; p.likes = Mathf.Max(0, p.likes + (p.liked ? 1 : -1)); if (p.liked) { Phone.Beep(PhoneArt.Pop, .35f, 1.1f); if (!p.mine && UnityEngine.Random.value < .14f) { Follow(1); lastBuzz = p.author + " joined your pack."; news++; } } Feed.Changed(); Dirty(); }
    public static void Answer(Post p, string text) { p.comments.Add((meName, text)); if (!p.mine && UnityEngine.Random.value < .6f) due.Add(new Due { t = UnityEngine.Random.Range(3f, 8f), cat = BACK[UnityEngine.Random.Range(0, BACK.Length)], about = p }); Phone.Beep(PhoneArt.Whoosh, .3f, 1.3f); Feed.Changed(); Dirty(); }
    public static string[] Replies(Post p) { int k = (p.text ?? "").Length % 3; return new[] { REPLY[k], REPLY[k + 3], REPLY[(k + 2) % 6] }; }

    // ------------------------------------------------------------------ one post, as it looks in every list
    public static readonly Color HOT = Hex("ff7a4d"), PAGE = Hex("140d16"), CARDY = Hex("21162a"); public static string Count(int n) => n < 1000 ? n.ToString() : n < 100000 ? (n / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k" : n / 1000 + "k";
    public static float Card(Post p, float y, bool full, Action open, string key)
    {
        float tw = W - 40, th = string.IsNullOrEmpty(p.text) ? 0 : Tall(p.text, 17, tw), ph = p.photo ? full ? 330 : 230 : 0, h = 58 + th + (th > 0 ? 10 : 0) + (ph > 0 ? ph + 10 : 0) + 34;
        if (Near(y, h))
        {
            Box(8, y, W - 16, h, CARDY, 18); Avatar(p.author, p.color, 38, y + 30, 40); Txt(p.author, 66, y + 12, 168, 17, INK, true); Txt("@" + p.handle, 66, y + 33, 168, 14, DIM); Right(Ago(p.hour), W - 22, y + 14, 60, 14, FAINT); float q = y + 58; if (th > 0) { Para(p.text, 20, q, tw, 17, INK); q += th + 10; }
            if (ph > 0) { Pic(p.photo, 14, q, W - 28, ph); q += ph + 10; } Ico("paw", 31, q + 11, 21, p.liked ? HOT : DIM); Txt(Count(p.likes), 47, q + 2, 60, 15, p.liked ? HOT : DIM, true); Ico("bubble", 115, q + 12, 18, DIM); Txt(p.comments.Count.ToString(), 131, q + 2, 50, 15, DIM, true); if (p.mine) Right("your yowl", W - 22, q + 3, 100, 13, HOT);
        }
        if (open != null) Item(key, 8, y, W - 16, h, 18, open); return h;
    }
}

// Feed, writing something, and your own den.
public class YowlPage : PhonePage
{
    int tab; readonly List<Post> shown = new List<Post>(); static int ids; readonly Dictionary<Post, string> keys = new Dictionary<Post, string>(); public YowlPage(int tab = 0) { this.tab = tab; Snap(); } public override float Bottom => TABS; public override Color Back => Yowl.PAGE; public override Color Accent => Yowl.HOT;
    void Snap() { shown.Clear(); foreach (var p in Feed.posts) { if (shown.Count >= 60) break; shown.Add(p); } }
    string Key(Post p) { if (!keys.TryGetValue(p, out var k)) keys[p] = k = "y" + ids++; return k; }
    void Go(int t) { tab = t; sel = 0; selKey = null; scroll = scrollTo = 0; fresh = true; Snap(); Yowl.Seen(); Dirty(); }
    public override bool Side(int d) { int t = Mathf.Clamp(tab + d, 0, 2); if (t == tab) return false; Phone.Tap(); Go(t); return true; }
    public override void Draw()
    {
        Fixed(true); if (tab != 1) { Txt("YOWL", 20, 46, 160, 29, Yowl.HOT, true); Ico("coyote", 36 + Width("YOWL", 29, true), 62, 26, Yowl.HOT); } else Txt("New yowl", 20, 48, 200, 25, INK, true); Right(Yowl.Count(Feed.followers) + " in your pack", W - 18, 57, 130, 14, DIM); Fixed(false); float y = 2;
        if (tab == 0)
        {
            int newer = 0; foreach (var p in Feed.posts) { if (shown.Count > 0 && p == shown[0]) break; newer++; } if (newer > 0) { if (scroll < 8 && sel == 0) { Snap(); selKey = null; } else { Button("new", newer == 1 ? "1 new yowl" : newer + " new yowls", 66, y, W - 132, 40, Yowl.HOT, () => { Snap(); selKey = null; sel = 0; scrollTo = 0; }); y += 48; } }
            foreach (var p in shown) { var pp = p; y += Yowl.Card(p, y, false, () => Phone.Push(new PostPage(pp)), Key(p)) + 10; }
        }
        else if (tab == 1)
        {
            var l = PhoneCam.photos; Button("text", "Just words", 14, y, W - 28, 50, Yowl.CARDY, () => Phone.Push(new ComposePage(null)), "bubble"); y += 58; Button("cam", "Take a photo", 14, y, W - 28, 50, Yowl.CARDY, () => Phone.Launch("camera"), "camera"); y += 66; if (l.Count > 0) { Txt("YOUR PHOTOS", 20, y, 200, 13, FAINT, true); y += 24; } for (int i = 0; i < l.Count; i++) { int k = i; float x = 6 + i % 3 * 101, yy = y + i / 3 * 101; Box(x, yy, 98, 98, Yowl.CARDY, 8); if (l[i].tex && Near(yy, 98)) Pic(l[i].tex, x + 2, yy + 2, 94, 94); Item("g" + (l[i].file ?? i.ToString()), x, yy, 98, 98, 8, () => Phone.Push(new ComposePage(l[k]))); } y += (l.Count + 2) / 3 * 101;
        }
        else
        {
            Item("me", 8, y, W - 16, 96, 18, () => Go(1)); Avatar(Yowl.meName, Yowl.ME, 58, y + 46, 76); int n = 0, likes = 0; foreach (var p in Feed.posts) if (p.mine) { n++; likes += p.likes; } Txt(Yowl.meName, 108, y + 16, 180, 22, INK, true); Txt("@" + Yowl.meHandle, 108, y + 44, 180, 15, DIM); y += 98; Stat("Yowls", n, 56); Stat("Pack", Feed.followers, W / 2); Stat("Howls", likes, W - 56); void Stat(string a, int v, float cx) { Mid(Yowl.Count(v), cx - 50, y, 100, 22, INK, true); Mid(a, cx - 50, y + 27, 100, 14, DIM); } y += 62;
            if (n == 0) { Para("Nothing here yet. Post a photo and let the desert hear you.", 28, y + 10, W - 56, 16, DIM, false, TextAnchor.UpperCenter); y += 70; Button("first", "Write your first yowl", 40, y, W - 80, 50, Yowl.HOT, () => Go(1)); y += 60; } foreach (var p in Feed.posts) if (p.mine) { var pp = p; y += Yowl.Card(p, y, false, () => Phone.Push(new PostPage(pp)), Key(p)) + 10; }
        }
        contentH = y + 8; Tabs("t", new[] { ("feed", "Feed"), ("plus", "New"), ("coyote", "Den") }, tab, Yowl.HOT, Go, 2, tab == 2 ? 0 : Yowl.news);
    }
}

// One post with its answers.
public class PostPage : PhonePage
{
    readonly Post p; bool asking; public PostPage(Post p) { this.p = p; } public override Color Back => Yowl.PAGE; public override Color Accent => Yowl.HOT;
    public override void Draw()
    {
        Header(p.mine ? "Your yowl" : "Yowl", null, "back"); float y = 2; y += Yowl.Card(p, y, true, null, null) + 12; Button("like", p.liked ? "Howled" : "Howl", 14, y, 138, 50, p.liked ? Yowl.HOT : Yowl.CARDY, () => Yowl.Like(p), "paw"); Button("reply", "Answer", W - 152, y, 138, 50, asking ? Hex("3a2848") : Yowl.CARDY, () => { asking = !asking; }, "bubble"); y += 62;
        if (asking) { int i = 0; foreach (var s in Yowl.Replies(p)) { var t = s; Button("r" + i++, t, 22, y, W - 44, 44, Hex("3a2848"), () => { asking = false; selKey = "like"; Yowl.Answer(p, t); }); y += 50; } y += 8; }
        if (p.comments.Count == 0) { Mid("No answers yet", 16, y + 4, W - 32, 15, FAINT); y += 34; }
        for (int i = p.comments.Count - 1; i >= 0; i--) { var (w, s) = p.comments[i]; float h = Tall(s, 16, W - 96); if (Near(y, h + 40)) { Avatar(w, Tint(w), 34, y + 20, 32); Txt(w, 60, y + 2, 220, 14, DIM, true); Para(s, 60, y + 21, W - 96, 16, INK); } y += h + 36; }
        contentH = y + 10;
    }
    public static Color Tint(string s) { uint h = 5; foreach (char c in s) h = h * 31 + c; return Color.HSVToRGB(h % 360 / 360f, .55f, .85f); }
}

// Choose the words, then send it out.
public class ComposePage : PhonePage
{
    readonly PhotoInfo photo; readonly List<string> caps; public ComposePage(PhotoInfo p) { photo = p; caps = Yowl.Captions(p); } public override Color Back => Yowl.PAGE; public override Color Accent => Yowl.HOT;
    public override bool Digit(char c) { int i = c - '1'; if (i < 0 || i >= caps.Count) return false; Send(caps[i]); return true; }
    void Send(string s) { var p = Yowl.Publish(photo, s); Phone.Swap(new PostPage(p), 1); }
    public override void Draw()
    {
        Header("New yowl", null, "back"); float y = 4; if (photo != null && photo.tex) { Box(W / 2 - 92, y, 184, 244, Yowl.CARDY, 16); Pic(photo.tex, W / 2 - 88, y + 4, 176, 236); y += 254; if (photo.subjects.Count > 0) y += Para(string.Join("  ·  ", photo.subjects), 24, y, W - 48, 14, DIM, false, TextAnchor.UpperCenter) + 10; }
        Txt("CHOOSE YOUR WORDS", 20, y, 220, 13, FAINT, true); y += 24; for (int i = 0; i < caps.Count; i++) { var s = caps[i]; float h = Tall(s, 17, W - 72) + 26; Box(12, y, W - 24, h, Yowl.CARDY, 16); Txt((i + 1).ToString(), 26, y + 12, 20, 17, Yowl.HOT, true); Para(s, 48, y + 12, W - 72, 17, INK); Item("c" + i, 12, y, W - 24, h, 16, () => Send(s)); y += h + 8; } contentH = y + 8;
    }
}
