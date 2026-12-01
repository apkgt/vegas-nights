using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Everything people say. One row per situation: "key: line | line | line". {n} their first name, {j} their job, {s} street, {d} district,
// {w} a place, {m} an amount, {f} somebody else's name. A line is not repeated until the others of its row have been used.
public static class Lines
{
    static Dictionary<string, string[]> bank; static readonly Dictionary<string, List<int>> used = new Dictionary<string, List<int>>();
    public static int Count { get { Load(); var h = new HashSet<string>(); foreach (var v in bank.Values) foreach (var l in v) h.Add(l); return h.Count; } }
    public static int Keys { get { Load(); return bank.Count; } }
    static void Load()
    {
        if (bank != null) return; bank = new Dictionary<string, string[]>();
        foreach (var raw in (TALK + FRIENDS + LOVE + STREET + TEXTS).Split('\n'))
        {
            var r = raw.Trim(); int c = r.IndexOf(':'); if (c <= 0 || r[0] == '#') continue; var a = r.Substring(c + 1).Split('|'); for (int i = 0; i < a.Length; i++) a[i] = a[i].Trim(); bank[r.Substring(0, c).Trim()] = a;
        }
    }
    public static bool Has(string key) { Load(); return bank.ContainsKey(key); }
    // a whole row in its own order, and every row whose name begins like this
    public static string[] Row(string key) { Load(); return bank.TryGetValue(key, out var a) ? a : new string[0]; }
    public static List<string> Starting(string with) { Load(); var l = new List<string>(); foreach (var k in bank.Keys) if (k.StartsWith(with, System.StringComparison.Ordinal)) l.Add(k); return l; }
    // the first of these keys that exists
    public static string First(params string[] keys) { foreach (var k in keys) if (Has(k)) return k; return keys[keys.Length - 1]; }
    public static string Get(string key, Person q = null, string w = null, string m = null, string f = null)
    {
        Load(); if (!bank.TryGetValue(key, out var a)) { Debug.LogWarning("[LINES] no line for " + key); return "..."; }
        if (!used.TryGetValue(key, out var u)) used[key] = u = new List<int>(); if (u.Count >= a.Length) { int last = u[u.Count - 1]; u.Clear(); if (a.Length > 1) u.Add(last); }
        int pick = Random.Range(0, a.Length); for (int i = 0; i < a.Length && u.Contains(pick); i++) pick = (pick + 1) % a.Length; u.Add(pick); return Fill(a[pick], q, w, m, f);
    }
    public static string Fill(string s, Person q, string w = null, string m = null, string f = null)
    {
        if (s.IndexOf('{') < 0) return s; var b = new StringBuilder(s); if (q != null) b.Replace("{n}", q.First).Replace("{j}", q.job); if (w != null) b.Replace("{w}", w); if (m != null) b.Replace("{m}", m); if (f != null) b.Replace("{f}", f);
        if (s.Contains("{s}") || s.Contains("{d}")) { string st = World.Location(Game.I.PlayerPos, out var dist); b.Replace("{s}", string.IsNullOrEmpty(st) ? "this street" : st).Replace("{d}", dist == "The Strip" ? "the Strip" : dist); }
        return b.ToString();
    }

    // ------------------------------------------------------------------ face to face
    const string TALK = @"
greet.friendly: Hey there! First time on {s}? | Well hello! You picked a good spot to stand. | Hi! Do I know you? You have one of those faces. | Hey! Can you believe this light? Like a postcard. | Oh, hi! Need directions, or just company? | Hello, hello! I'm {n}, by the way.
greet.shy: Oh. Um. Hi. | Sorry, was I in your way? | Hi... I was just, uh, standing here. | Oh! You're talking to me. Okay. Hello. | Hey. Sorry, crowds make me weird. | H-hi. Nice... pavement today.
greet.proud: Yes? I assume this is important. | I've got exactly one minute. Go ahead. | I don't usually stop for people. Consider yourself lucky. | Make it quick, I have a reservation. | Can I help you? Most people ask for my tailor. | You've got good taste, stopping me.
greet.hot: What. What do you want? | You got a problem or a question? | I'm having a day, so pick your words. | Yeah? Talk fast, I'm already annoyed. | Did you just bump into me, or are you about to? | I just lost two hundred bucks. This better be good. | What the hell do you want?
greet.funny: If you're selling timeshares, I already own three mistakes. | Hi! I'm off the clock, so the jokes are free. | Whoa, a person! I was about to talk to that palm tree. | You look like someone who knows where the cheap buffet is. | Careful, standing this close makes you two percent funnier. | Don't tell me. You're my long lost twin, and you got the looks.
greet.romantic: Hello, stranger. The city looks softer with you in it. | Hi. Do you believe in good timing? | Oh, hello. I was just thinking this place needs a slow song. | Hey you. Did the fountains send you? | Hi there. You walk like you've got a story. | I was waiting for something to happen. Hello.
greet.grumpy: What is it now. | If this is about parking, I don't care. | You're blocking my sun. | I came out here to be left alone. Great job. | Huh. Another one. | I've been on my feet since five. What? | What the hell is it now? | Make it quick, dammit.
greet.chill: Hey, what's good? | Yo. No rush, I got all day. | Hey. Enjoying the breeze? | Hey, friend. Easy does it. | You look like you could use a nap. Same. | All good? Nice and slow today.
greet.acq: Oh, it's you again. Hi! | Hey, we talked the other day, right? | I remember you. {n}, from before. | Look who it is. Small town, for a big city. | Hello again. Still walking everywhere? | Hey! I was just telling someone about you. Good things. Mostly.
greet.friend: There you are! I was getting bored. | Hey you! Come here, tell me everything. | My favorite troublemaker. What's up? | Finally, a friendly face on {s}. | Hey! Did you eat? You look like you didn't eat. | I was this close to calling you. | Look at you, still alive. I'm proud. | Hey, partner in crime. Not literally. Right? | You again! Best part of my day so far. | Good to see you. Really.
greet.partner: Hey, you. I missed that face. | Hi, gorgeous. Took you long enough. | There's my favorite person in this whole city. | I was hoping you'd turn up. | Come closer, I can't hear you over my heart. | Every neon sign in town and I only looked at you. | Hey. Did you sleep? Did you dream about me? | You always find me. I like that.
greet.enemy: You've got nerve, walking up to me. | Give me one reason not to swing. | I was hoping I'd see you. Not like this. | Talk. And keep your hands where I can see them. | You're the last person I want to see, and I've seen my landlord today. | Wrong street, pal. | You've got some damn nerve. | Get the fuck out of my face.
greet.hurt: Stay back! You hit me! | No. Not you. I still have the bruise. | I remember your fists. Keep them down. | Don't touch me. I'll scream. | You. Last time you put me on the ground.
greet.robbed: You took my money! Get away from me! | I have nothing left, you already took it. | Help! That's the one who robbed me! | You're going to rob me twice? Really? | I know your face. So do the police.
greet.saved: You helped me when nobody else did. I won't forget that. | My hero of the sidewalk! | If it weren't for you I'd be in the hospital.
greet.angry: Make it short. I'm still mad. | Oh, now you want to talk. | I haven't forgotten. | You owe me an apology, you know that? | Go to hell. | Oh, great. The asshole's back.
greet.wanted: Uh... aren't the police looking for you? | I saw your face on somebody's phone just now. | Please tell me those sirens aren't for you. | I don't want trouble. Are you trouble? | You look exactly like the description. | Keep walking, I never saw you. | Shit, you're all over the news.
greet.wanted3: Are you insane? Half the police are after you! | Don't stand next to me, I'm not bulletproof! | There's a helicopter! Because of you! | I'm leaving. You should too. | Nope. No, no, no.
greet.aliens: Did you SEE the sky? | Tell me you see it too. Tell me I'm not crazy. | My horoscope said new acquaintances. Not like this! | It's real. It's all real. My uncle was right. | Why are we talking? We should be running! | Is this a show? Please say it's a show. | Did you see that shit in the sky?
greet.bloody: You're bleeding. A lot. | Do you need a doctor? Or a priest? | What happened to you? | That is not ketchup. Is that ketchup? | You should sit down before you fall down.
greet.gun: Whoa, easy with that thing. | Is that loaded? Please say no. | I'd feel better if you put that away. | You always talk to people with a gun out? | Okay. Nobody move fast.
time.morning: Morning already? Vegas doesn't do mornings. | The sun is up and I still haven't slept. | Coffee first. Feelings later. | Quiet, isn't it? Only the street sweepers and us.
time.day: It's hot enough to fry an egg on a slot machine. | I've had four bottles of water and I'm still a raisin. | Stay in the shade, the sidewalk is cooking. | Everybody's at the pool except us geniuses.
time.evening: Best hour of the day, right here. | Watch, in a minute every sign lights up at once. | The sky is doing its show for free tonight. | Dinner time. The buffet lines are already criminal.
time.night: The night is young and so is my credit card. | You can't see the stars for the neon. | Everybody looks rich at this hour. | It's late. Don't follow anyone who calls you high roller. | This damn city never sleeps.
place.strip: Walk one block on the Strip and you've met every country. | Never buy water from a cooler on the Strip. Trust me. | I come for the fountains and stay because I lost my car. | Every tower here was built with somebody's rent money.
place.downtown: Downtown is the real Vegas. Louder, cheaper, better stories. | My granddad worked the old neon down here. | Downtown has the best burgers and the worst decisions. | They keep tearing things down, but the signs stay.
place.arts: The Arts District is where the money isn't. That's why I like it. | There's a mural around here of a coyote in a tuxedo. Find it. | Best coffee in town, and nobody's wearing a lanyard. | I almost bought a chair here once. Nine hundred dollars. For a chair.
place.paradise: Paradise. Great name for a place with this many parking lots. | The planes come in so low here you can read the tires. | Quiet streets, loud neighbors. That's Paradise. | I live around here. Don't ask which building.
place.west: West of the freeway it's all locals. Nobody here says viva. | You're off the tourist map now. | The mountains look close enough to walk to. They aren't. | West side sunsets. Free, and no line.
place.outside: What are you doing all the way out here? | Nothing but sand and bad phone signal. | Out here you can hear your own thoughts. Terrible. | People come out here to look at the sky. Or to hide things.
how: Can't complain. Well, I could, but nobody pays for it. | Busy day. I'm a {j}, so every day is a busy day. | Tired, hungry, and weirdly happy. | Better now that somebody asked. | Honestly? I needed five minutes of normal talk. | You know. Up a little, down a little. Mostly down. | Work, sleep, work. I'm a {j}, what do you expect. | Good! Somebody tipped me in casino chips today. | My feet hurt and my heart's fine. | Living the dream. Somebody else's, but still. | Tired as hell, but I'm alive.
job: Being a {j} in this town teaches you one thing: nobody tips on Mondays. | I'm a {j}. Yes, it pays. No, not enough. | You would not believe what a {j} sees after midnight. | Ten years as a {j}. I could write a book. Two, if I'm allowed to lie. | I became a {j} by accident. Best accident I ever had. | Want to know a secret? Every {j} in this city is faking it.
name: I'm {n}. | The name's {n}. | {n}. Nice to meet you. | Call me {n}. | People call me {n}. The ones I like.
rumour.car: Word is there's a red roadster nobody can account for, tucked away near {w}. Some kind of rocket thing. | My cousin swears he saw a red electric roadster hidden around {w}. | A guy at work says the fastest car in the state is gathering dust near {w}. | You like cars? Poke around {w}. Behind a building, they say. | Somebody parked a two hundred thousand dollar secret near {w}. | Red. Low. Silent. Around {w}. That's all I heard.
rumour.mart: The 24/7 on {w} leaves one person on the register all night. Just saying. | I used to work at the 24/7 on {w}. The till is full by evening and the camera's a dummy. | Nobody guards the mart on {w}. Not that you'd care, right? | The clerk at the 24/7 on {w} keeps a bat under the counter. But only one clerk.
rumour.shop: That clothes shop on {w} does its banking once a week. Think about that. | Threads on {w} keeps the cash in a shoe box. I bought shoes. I saw the box. | The shop on {w} had a break-in last month and still hasn't fixed the lock.
rumour.casino: {w} has loose slots near the door. They want people to see you win. | If you gamble, play blackjack at {w}. The slots eat you alive. | They carry the cash out of {w} in a plain bag. No joke. | Roulette at {w}: one zero. Better odds than my marriage.
rumour.cash: Somebody dropped a stack of cash near {w}. If it's still there, it isn't mine. | I saw money lying on the sidewalk by {w}. Looked like a trap, so I left it. | There's a bundle of bills glowing in the sun near {w}. Finders keepers. | Bachelor parties throw money around. Check near {w}.
rumour.paint: Hot car? The Paint & Go on {w} doesn't ask questions. New color, new life. | A fresh coat at Paint & Go on {w} and the cops can't find their own nose. | Police after somebody? They always end up at the Paint & Go on {w}.
rumour.guns: Silver State Arms, over on {w}. They also sell vests. Vests are smart. | If you want to feel safe, there's a gun shop on {w}. I feel safer indoors. | The gun shop on {w} stocks things I only saw in movies.
rumour.police: Cops only chase what they can see. Break their line of sight and stay gone. | One star they'll cuff you, two stars they'll shoot. That's the rule here. | They put road blocks up at three stars. Take the side streets. | Get under a roof when the helicopter comes. Works every time. Nearly.
rumour.fix: There's a hospital down on {w}. Expensive, but you leave in one piece. | Hot dogs at the mart on {w} fix anything short of a broken leg. | First aid kit from a 24/7, sixty bucks. Cheaper than an ambulance.
rumour.alien: They say if you push this city far enough, the army gives up and something else comes. | My neighbor keeps a bag packed for when the lights come back. | Six stars. That's when the sky answers. Old pilots talk about it. | Ever see green light over the desert? I did. I don't drive out there any more. | The soldiers out there pulled back once. They weren't scared of people. | There's a hum at night past the city limits. My dog hears it too.
rumour.alien.now: Aim for the big one! If the mothership falls, they leave! | They jump. One second there, next second behind you! | Get indoors, they can't pull you through a roof! | Their guns still work after they drop them, I saw it! | Don't stand under the saucers. Whatever you do.
rumour.none: I don't hear much. I wear headphones. | Nothing new. Which in this town is news. | Ask a taxi driver. They know everything and shut up about nothing. | If I knew something good, I'd be doing it. | Same old. Somebody won, everybody else paid for it.
compliment.friendly: Aw, you just made my day! | That's so nice! You're sweet. | Really? Thank you! I like your shoes too. | Stop it. No, don't stop.
compliment.shy: Oh. Wow. Thank you. I don't know what to do with my hands now. | You mean me? ...Thanks. | That's... really kind. | I'm going to think about that all week.
compliment.proud: I know. But it's nice that you noticed. | Finally, somebody with eyes. | Thank you. It takes work. | You have taste. I respect that.
compliment.hot: Huh. Okay. Thanks, I guess. | You want something? No? Then... thanks. | Nobody says that to me. Weird. Good weird. | Careful, I might start being nice.
compliment.funny: I'll put that on my resume. | Say it again, I want to record it. | My mother paid you, didn't she? | Finally, a review with five stars.
compliment.romantic: You say that like you mean it. | Oh, I'm keeping that one. | Words like that should come with a warning. | You noticed. People never notice.
compliment.grumpy: Yeah, well. Thanks. | Hmph. That's the first nice thing today. | I don't need it. But okay. | Fine. You're not the worst.
compliment.chill: Right back at you. | Appreciate it, friend. | Good energy. I like it. | That's kind. Keep it rolling.
flirt.good: Is that a line? Because it's working. | Keep talking like that and I'll miss my bus. On purpose. | You're trouble. I like trouble. | Well, now I have to find out if you're always like this. | Smooth. Did you practice in the mirror? | You're making me blush, and it's already a hundred degrees. | Careful. I fall for people who look at me like that. | I was having an ordinary day. Thank you for ruining it. | Say my name again. {n}. Go on. | Oh, you're good. Dangerously good.
flirt.shy: I... um... hi. Again. | You're doing that thing with your eyes. I can't think. | Nobody flirts with me. Are you sure? | I'm terrible at this. Please continue.
flirt.partner: You already got me, you know. | Still flirting after all this time. Never stop. | If you kept this up for years I wouldn't complain. | That smile should be illegal in Nevada. Nothing else is.
flirt.no: You're sweet, but you're not my type. Friends? | I'm flattered, but I'm not into that. No hard feelings. | Thanks, but my heart plays for another team. | I'd be lying if I said I felt that. Let's just talk. | Not looking for romance. From anybody, really.
flirt.early: Slow down, I don't even know your name. | Let's start with hello. | Bold. Buy me a coffee first. | Maybe if we knew each other a little better.
flirt.pushy: I said no. Please respect that. | That's enough. I'm leaving if you keep going. | You're not listening to me, and that's the problem. | No means no. Last time I say it. | Now you're just being rude.
flirt.angry: After what you did? Not a chance. | You must be joking. | I'd rather kiss a parking meter.
joke.tell: Why don't slot machines ever call back? They're one-armed. | I asked the dealer for a good hand. He waved. | Vegas buffet rule: you can't lose if you can't move. | My car's like the house. It always wins. The tow truck's money. | I came here with a forty-thousand dollar car. I left in a million-dollar bus. | What's a gambler's favorite dessert? Pie. Because it's half his odds. | The desert walks into a bar. Bartender says: long dry spell? | I bet on red. It was a traffic light. | A magician parked here and turned into a driveway. | I don't have a gambling problem. I have a winning problem. | My doctor said watch your drinking, so now I drink in front of a mirror. | The palm tree asked me for shade. I said that's your job.
joke.good: Ha! Okay, that got me. | That's terrible. Tell me another one. | I'm stealing that. | Hahaha! Stop, I have a stitch. | You're funny. Annoying, but funny. | Good one! I didn't see it coming. | I snorted. You made me snort in public. | Ha! Damn, that's good.
joke.bad: ...Is there more to it? | I don't get it. | My uncle tells that one. At funerals. | Wow. That was a lot of words. | Let's pretend that didn't happen. | That was so damn bad.
joke.proud: Amusing. In a small way. | I'm laughing on the inside. Deep inside. | I've paid for worse at a comedy club.
joke.grumpy: Funny. Now go away. | I almost smiled. Don't tell anybody. | Heard it. In nineteen ninety-eight.
joke.old: You told me that one already. | Same joke, same face. Come on. | Get new material.
insult.say: Did you get dressed in the dark? | You've got a face for radio. | I've met parking cones with more personality. | You talk like a slot machine: noisy and empty. | Somewhere a village is missing you. | You smell like a losing ticket.
insult.friendly: Wow. What did I do to you? | That's just mean. | I was being nice. I won't be again.
insult.shy: Oh... okay. Sorry I exist. | Why would you say that? | Please leave me alone.
insult.proud: Do you have any idea who you're talking to? | You'll regret that sentence. | I've dismissed better people than you. | Do you know who the hell I am?
insult.hot: Say that again. Say it again, I dare you! | Oh, it's going to be like that? | You just bought yourself a problem! | Say that again and I'll kick your ass! | Fuck you, pal!
insult.funny: That's the best you've got? I do worse to myself before breakfast. | Ouch. Minus two for style. | I'd answer, but I charge for shows. | Wow. Did your mom teach you that one, dumbass?
insult.romantic: You had such a nice face, too. | And here I thought we were having a moment. | That hurt more than it should.
insult.grumpy: Get lost. | Yeah? Look in a mirror sometime. | I've been insulted by professionals, kid. | Kiss my ass.
insult.chill: Not cool, man. Not cool. | Let's dial that back. | Bad vibes. I'm out. | Damn, dude. Relax.
insult.friend: Hey. That's not like you. | Okay, what's wrong? Because that stung. | Friends don't talk like that.
insult.fight: That's it, you asked for it! | Put your hands up, then! | I'm going to fold you like a beach chair! | That's it! I'm gonna kick your ass! | You son of a bitch!
threat.scared: Okay, okay! I'm going! | Please, I don't want any trouble! | Don't hurt me! | Easy! Easy! I'm leaving! | I have a family! And a cat! | Holy shit, okay, okay! | Don't hurt me, dammit, please!
threat.defy: You think you're the first one to try that? | Go ahead. There's a camera right behind you. | Big talk. Let's see it. | I've been threatened by my own mother. You're nothing. | You don't scare me, asshole. | Bring it on, you bastard.
threat.friend: You wouldn't. ...Would you? | That's not funny. We're supposed to be friends. | Wow. Okay. I see who you are now.
rob.give: Take it! Just take it! | Here, that's all I have on me! | Okay! Don't shoot! Here! | My wallet. Take it. Please. | Fine! I hope you choke on it! | It's tip money, you monster! Here! | Take it! Take the damn money! | Shit, fine, here! Just go!
rob.poor: I've got twenty bucks and a bus pass! | That's all. I lost the rest on red. | You should have come yesterday. I was rich yesterday. | I'm broke as hell, man!
rob.fight: Over my dead body! | I work two jobs for this money! No! | You picked the wrong wallet! | Like hell you are! | You picked the wrong person to rob, asshole!
rob.flee: HELP! Somebody help! | Police! POLICE! | No! Get away from me! | Oh, fuck this!
rob.friend: From ME? After everything? | Here. Take it. And lose my number.
money.thanks: Really? For me? Thank you! | That's lunch for a week. Bless you. | You don't have to... but I'm not saying no. | I'll pay you back! Probably! | You're a good one. | Wow. Nobody just gives money away here.
money.big: I... I don't know what to say. Thank you. | That's rent! Are you serious? | You just changed my whole month. | Is this a prank? It's real? Oh my. | Holy shit, seriously? Thank you!
money.odd: What do you want for it? | I don't take money from strangers. ...Okay, I do. | Is this stolen? Never mind, don't tell me. | Fine. But I don't owe you anything.
money.proud: I'm not a charity. But I'll accept it as a gift. | Keep your change. ...Well, if you insist.
money.broke: You can't even pay for your own coffee. Keep it.
gift.flowers: Flowers! They smell like somebody else's garden. I love them. | For me? I'll put them in my only glass. | You shouldn't have. But I'm glad you did.
gift.chocolate: Chocolate! In this heat! Quick, before it's soup. | You found my weakness. | I'm not sharing. Okay, one piece.
gift.tickets: Tickets? Front row? Are you kidding me? | I've wanted to see that show for a year! | You're coming with me, right?
gift.watch: This is... this is a real one. Wow. | I'm almost afraid to wear it. | Nobody ever gave me anything like this.
gift.again: You're spoiling me. | Another one? My apartment is only so big. | Careful, I could get used to this.
gift.no: I can't take that from you. | Keep it. You can't buy me. | No gifts. Not after what happened.
number.yes: Sure! Let me type it in for you. | I'd like that. Here, call me so I have yours. | Okay, but no calls before noon. | About time you asked! | Here you go. Use it wisely. | Take it. I mean it, call me. | Hell yes. Here's my number.
number.offer: You know what, take my number. We should hang out. | Here's my number. Call me when you're bored. | We get along. Put me in your phone. | I don't do this often. Here, my number.
number.no: Maybe when we know each other a bit better. | I don't give that to strangers. | Not yet. Ask me again sometime. | My phone's for people I trust. | Hm. Let's talk a little more first.
number.has: You already have it, silly. | Check your phone. I'm in there. | Again? Did you lose it?
bye: Take care! | See you around. | Stay out of the sun. | Good luck out there. | Nice talking to you. | Bye now. | Don't bet the car. | Easy does it.
bye.cold: Whatever. | Finally. | Right. Bye. | Don't come back.
bye.friend: Call me, okay? | Later! Stay out of trouble. | See you soon, yeah? | Text me when you get home. | Love you, bye. Not like that. Shut up. | Go on, I'll be around.
bye.partner: Don't stay away too long. | Miss me already? Good. | One more look. Okay, now you can go. | Dream of me. | Come back in one piece, please.
bye.enemy: Walk away. While you can. | This isn't over. | I'll be seeing you.
sorry.ok: Okay. Apology accepted. Don't do it again. | That took guts. We're good. | Fine. I can't stay mad at that face. | You're lucky I believe in second chances. | All right. Clean slate.
sorry.no: Sorry doesn't fix it. | Save it. | You don't get to say sorry and walk away. | Words. That's all you've got? | Not yet. Maybe not ever.
sorry.what: Sorry for what? We're fine. | You didn't do anything. Yet.
pay.ok: That covers it. We're even. | Money talks. Fine, we're done. | I'll take it. And I never want to see you again. | Okay. I'm out twenty minutes of anger and up {m}. Deal.
pay.no: You think you can buy me? | Keep your money. I want you to feel it. | Not enough. Not even close.
scare.ok: Okay! Okay, you win. I'm gone. | You're crazy! I'm not dying over this! | Fine. It's over. Just don't shoot.
scare.no: You don't scare me. | Go ahead, pull it. I dare you. | I've seen bigger. Come on! | Go scare somebody else, asshole.
refuse: Not now. I have to go. | I can't talk, sorry. | Leave me alone, please. | I'm late. | Let me get off the road first!
repeat: You already said that. | We've covered this. | You're going in circles. | Mm-hm. Anything new?
";

    // ------------------------------------------------------------------ friends, calls, favours, enemies
    const string FRIENDS = @"
call.friend: Hey! What's up? | Talk to me. | You called! I was just thinking about you. | Hello? Oh, it's you. Good. | {n} here. What do you need? | Speak of the devil! What's going on?
call.partner: Hi, you. I was hoping it was you. | Hey, love. Everything okay? | Finally. I've been staring at this phone.
call.angry: What do you want? | I only picked up to tell you I'm not picking up. | This better be an apology. | Don't you ever fucking call me again.
call.enemy: You've got some nerve calling me. | How did you get this number? | I'm coming for you. Was that all? | You've got some nerve calling me, asshole.
call.busy: Can't right now, I'm at work. Try me a bit later? | I'm in the middle of something. Give me a while. | Not now, my boss is looking. Later!
hang.yes: On my way! Stay where you are. | Give me a minute, I'm just around the corner. | Yes! I needed an excuse to leave. Coming! | Don't move, I'm coming to you. | Already got my shoes on.
hang.join: Sure, let's go! | Lead the way. | Why not, I've got nowhere to be. | Finally, some company. | Okay, but I choose where we eat.
hang.no: Not today. I need some time alone. | I'm not really in the mood to see you. | Ask me again tomorrow.
hang.here: Made it! Where are we going? | There you are. Lead the way. | Okay, I'm here. What's the plan? | Found you! I ran the last block. | So. Trouble or lunch?
hang.bye: That was fun. See you around! | I should get going. Call me! | My feet are done. Later! | Good times. Same again soon? | Okay, I've got work in the morning. Bye!
hang.walk: You walk fast. Are we late for something? | I could do this all day. Maybe not in these shoes. | See that guy? He's been losing at the same machine since spring. | Want to split something fried? | I used to know everybody on this street. | If we see a dog, we're stopping. | My landlord raised the rent again. I told him to raise the ceiling first. | Do you ever think about leaving this town? Me neither. | I had the strangest dream. You were a taxi. | Remember when this was just a parking lot? No? It was. | You know what I like about you? You never ask how my diet's going. | I bet you five dollars that couple gets married tonight. | Sometimes I pretend I'm a tourist. It's cheaper than therapy. | Left or right? I never know where we're going with you.
hang.car: Nice ride. Yours? Don't answer that. | Seat belt. I've seen you drive. | Can I pick the music? | Mind the curb! Oh, we're using the curb. | You drive like my grandmother. She was a getaway driver. | Windows down, please. I want to feel important. | That light was red. Very red. | If we hit anything, I was never here. | I love this city from a moving car. | Wake me when we get there. Kidding. I can't sleep with you driving.
hang.fast: Whoa! Slow down! | I can see my whole life! | This is amazing! Faster! | My stomach is still back at the last light! | Holy shit, yes! Faster!
hang.crash: Ow! My neck! | Watch the road! | That's coming out of your insurance! | Are you okay? Am I okay? | Holy shit, watch the road! | Are you trying to kill us, dammit?
hang.night: I love it when the signs come on. | Nights like this I never want to go home. | Everything looks better in neon. Even you. | Careful, this block gets weird after dark. | You hear that? Somebody just won big. | I could live on night air and fries.
hang.day: Shade. Walk in the shade, please. | How are you not melting? | The sun's trying to kill me personally. | I need a cold drink the size of a bucket.
hang.wait: Okay. I'll wait here. | Take your time. I'll people-watch. | I'll keep an eye out. | Don't be long, I'm bad at standing still.
hang.back: Ready when you are. | Finally. Let's go. | Good, I was talking to a pigeon.
hang.room: No room for me. I'll catch up with you! | That thing has no seat for me. Go on, I'll find you. | What, on the roof? I'll wait.
hang.left: Hey! Wait! You forgot me! | Seriously? You just drove off? | HEY! Hello? I'm still here!
hang.wanted: Uh, why are there sirens? | What did you DO? | I'm with you. But we talk about this later. | I can't go to jail, I have a cat! | Shit, cops! Drive! | Oh, we are so fucked.
hang.fight: Get down! | I've got your back! | Watch your left! | They're shooting at us! | Stay behind me! | On it! | Is this what hanging out with you is like? | Eat shit, you bastards! | I've got your back, dammit! | Take that, asshole!
hang.duck: I'm not built for this! | Nope, nope, nope! | Tell me when it's over!
hang.hurt: I'm hit! I'm hit! | Ow! That's going to leave a mark! | I'm okay! I think I'm okay! | Ah, shit! I'm hit! | Son of a bitch, that hurts!
hang.aim: Hey, point that somewhere else! | Not funny. Put it down. | That's me you're aiming at!
hang.hit: Ow! What was that for?! | Are you crazy? That's me! | Hit me again and we're done. | Nice fucking shot!
hang.kill: You... you killed them. | I didn't sign up for that. | We never talk about this. Ever. | Holy shit, you got him!
hang.swim: You swim. I'll wait where it's dry. | I'm not going in there. Do you know what's in there?
help.yes: Stay alive, I'm coming! | On my way, and I'm not coming empty-handed. | Hang on! Two minutes! | Nobody messes with my friends. Coming!
help.car: I'm taking the car. Keep your head down! | Wheels are rolling. Hold on! | Look for my car. I'll be the one speeding.
help.no: I'm sorry, I can't get into that. | I'd like to, but that sounds like police. | We're not that close. Sorry.
help.here: I'm here! Who are we fighting? | Cavalry's here! | Told you I'd come. Where are they?
help.done: Is that all of them? | Clear! I think. | My hands are shaking. Are you all right? | Okay. Drinks are on you. All of them.
help.leave: I need a doctor. I've got to go! | I'm done, I'm hurt. Sorry!
text.friend: Still alive? Just checking. | Saw a dog in sunglasses. Thought of you. | What are you up to? | I won forty bucks! Lost sixty. Good day. | Fountains are running late tonight. Come see. | I found a burger place. You're paying. | Work is endless. Save me. | Some guy on the Strip juggles fire for tips. Badly. | Do you own a ladder? No reason. | You're weirdly quiet today. | Remind me never to bet on a horse called Slowpoke. | Traffic is a parking lot again. Walk!
text.partner: Thinking of you. That's all. | Slept badly. Your fault. | Come find me tonight? | I told my sister about you. She wants photos. | The neon's on. You should be here. | What are you wearing? I hope it's shoes, it's hot out. | Miss you. There, I said it. | I keep smiling at strangers. Stop it. | Every song on the radio is about you today. | Dinner soon? I'll pretend I can cook.
text.miss: Haven't heard from you in a while. | Did I do something wrong? | You forgot about me, didn't you? | Hello? Anybody home?
text.grief: I heard about {f}. I can't believe it. | {f} is gone. I don't know what to say. | Were you there when it happened to {f}? | I can't stop thinking about {f}.
text.griefyou: They say you killed {f}. Tell me it isn't true. | I know what you did to {f}. Stay away from me.
text.left: So you just drove off. Nice. | I had to walk home. In these shoes. | Thanks for leaving me there.
text.hospital: Heard you're in the hospital. Rest up, okay? | They patched you up again? Please be careful. | I'd visit, but hospitals give me the creeps. Get well.
text.patched: I'm out of the hospital. Eleven stitches. You owe me dinner. | Still alive. Doctor says no more saving your life this week.
text.after: That was fun today. | Good to see you today! | My face hurts from laughing. Thanks. | You're all right, you know that?
text.thanks: Thank you again for today. Really. | You're the best. I owe you one. | I told everybody what you did for me.
favor.meet: Can you come and meet me at {w}? I'll explain when you're here. | Are you free? I'm at {w} and I need to talk to somebody. | Come to {w}, please. It's nothing bad. I think.
favor.meet.talk: Thanks for coming. I just had a rotten day and needed a friend. | You came! I got fired, then I got my job back, all before lunch. I had to tell someone. | I found this in the taxi I took. It's not mine, and I don't want it. You have it.
favor.ride: I'm stuck at {w}. Can you give me a ride? | My car died at {w}. Could you pick me up? | No taxis anywhere and I'm late. Pick me up at {w}?
favor.ride.in: You're a lifesaver. To {w}, please! | Thank you! I need to get to {w}, fast but alive. | {w}. And please don't hit anything.
favor.ride.done: We made it! Here, gas money. | Right on time. You're the best. | I'd still be standing there. Thank you.
favor.ride.car: Where's the car? I can't ride on your shoulders. | You came on foot? I asked for a ride!
favor.beat: Some creep won't leave me alone at {w}. Could you scare him off? Fists, not bullets. | There's a guy at {w} who keeps bothering me. Teach him some manners? | A loudmouth took my phone at {w}. Get it back for me? Just rough him up.
favor.beat.him: What, they sent you? Ha! | Mind your own business! | You want some too? Come on! | Who are you supposed to be, the cavalry?
favor.beat.done: He ran like a rabbit! Thank you! | You should have seen his face. I owe you. | I feel about ten feet taller. Thanks!
favor.beat.dead: I said scare him! Not... not that! | You KILLED him? I only wanted him to stop! | I can't look at you right now.
favor.yes: Thank you! I'll wait for you. | You're the best. I'm here. | Great! Hurry, okay?
favor.no: Oh. Okay. Another time, I guess. | All right. I'll manage. | Fine. No, it's fine.
favor.late: Never mind. I sorted it out myself. | You never came. Forget it. | I waited for ages. Thanks for nothing.
send.thanks: Wow, thank you! You didn't have to. | Money? For me? You're too good. | This saves my week. | I'll pay you back. Someday. Maybe.
send.gift: A courier just brought me something. You! | It arrived! I love it! | You sent that? I'm grinning at my phone.
insult.phone: Wow. Okay. Goodbye. | Did you call just to say that? | Say it to my face next time. | Wow. Fuck you too.
where.near: I'm close, near {w}. | Around {w}. Come say hi! | At {w}. People-watching.
where.far: Over in {w}. | I'm in {w}, if you want to swing by. | {w}. Long way from you.
foe.text: I know where you drink your coffee. | You hurt me. Now it's your turn. | Keep looking over your shoulder. | I've been asking around about you. | Sleep well. While you can. | You thought I'd forget. I don't forget. | See you soon. Sooner than you think. | Nice car. Shame if something happened to it. | You made a mistake the day you met me. | I've got friends too, you know. | You're a dead man, asshole. See you around. | Hope you sleep with one eye open, you bastard.
foe.avenge: You killed my {f}. I'm going to find you. | My {f} is dead because of you. | Remember the face you shot? That was my {f}. | You took my {f} from me. There's nowhere to hide. | I buried my {f} today. You're next.
foe.taunt: Remember me? | Found you! | Nowhere to run now! | This is for what you did! | I told you I'd come! | Look at me when I'm talking to you! | Not so tough now, huh? | You and me. Right here. | Today's your unlucky day! | I've been waiting for this all week! | I'm gonna kick your ass! | You're a dead man, asshole! | Remember me, you son of a bitch? | Time to pay, you bastard!
foe.taunt.car: There! Get them! | Run them down! | Don't let them get away! | End of the road, asshole!
foe.hurt: Argh! You'll pay for that! | Is that all? | Lucky shot! | I'm not done yet! | Ah, you son of a bitch! | Fuck! You're gonna pay for that!
foe.flee: Okay! Okay! I'm out! | This isn't over! | Forget it, it's not worth dying for! | You're insane! | Screw this shit, I'm out of here! | Shit, shit, shit!
foe.win: Stay down. | That's for everything. | Told you. | Next time I won't stop. | That's what you get, asshole.
foe.peace: Fine. We're done. | Don't make me regret this. | Even. Now get out of my sight. | Truce. But I'm watching you.
foe.offer: You want to talk? Talk fast. | Say something smart or I swing. | Last words? Make them good. | You've got five seconds to change my mind.
";

    // ------------------------------------------------------------------ romance
    const string LOVE = @"
ask.yes: I thought you'd never ask. | Yes. Yes, I'd like that. | A date? With you? Absolutely. | Okay. But you're choosing a good table. | I've been hoping you would ask that. | Sure! What do I wear? | Hell yeah, I'd love to.
ask.no: I like you, but not that way. Not yet. | That's sweet, but no. Let's stay friends. | I'm not ready for that. Can we just talk? | Maybe someday. Not today. | You're lovely, but I need more time.
ask.orient: I'm flattered, really, but you're not who I look for. Friends? | Honey, wrong team. But you've got great taste. | I don't date. At all. It's not you, I promise.
ask.angry: After how you treated me? No. | You must be kidding. | Ask me when I've forgotten. So, never. | Are you out of your damn mind?
ask.where: Where are you taking me? | Surprise me. Where to? | Okay, where shall we meet? | What did you have in mind?
ask.busy: One date at a time, okay?
date.wait: See you there. Don't be late! | I'll meet you there. I need ten minutes and a mirror. | Perfect. First one there picks the drinks.
date.hello: You came! You look great. | Hi. I got here early. I never get here early. | There you are. I was trying to look relaxed. | Wow. Okay. Hi. | I changed clothes three times. Don't laugh. | Right on time. I like that.
date.late: You're late. I've been counting cars. | I almost left. Almost.
date.casino: Let's see if you bring me luck. Win something for me! | I've never won anything. Change that. | One win and dinner tastes better. Go on!
date.win: You won! You actually won! | Jackpot eyes! I knew you were lucky. | That's my lucky charm right there!
date.lose: Well, the house needs it more than we do. | We lost! And I don't even care. | Unlucky in cards, you know what they say.
date.mart: Let's get something to eat and people-watch. You pick! | I'm starving. Get us something terrible and delicious. | A hot dog on the curb with you beats any restaurant.
date.mart.eat: Mm. Best bad food in the city. | You remembered I was hungry. | Sharing is romantic. Don't touch my half.
date.lake: Walk with me along the water? | Let's follow the shore. The lights look better from there. | Slowly, though. I like this part.
date.lake.walk: Look, the whole Strip upside down in the water. | I could stay here till the sun comes up. | When I was little I thought the fountains were whales. | It's quiet by the water. Even here. | My hand's cold. That's a hint. | I haven't thought about work for ten minutes. That's a record.
date.drive: Take me for a drive. Anywhere, just smooth. | Windows down, no plan. Let's go. | Show me your favorite road. And no crashing.
date.drive.talk: I love this. The lights just pour past. | You look good behind a wheel. | Turn it up, I know this song. | If we keep going we'll hit the desert. I wouldn't mind. | Left. No, right. No, I don't care. | My ex drove like a shopping cart. This is nice.
date.drive.fast: Are we being chased? Slow down! | My heart! Easy on the pedal! | Faster? Ha! Okay, faster! | Holy shit, this is fun!
date.crash: Whoa! Are you trying to kill us? | My coffee! My knees! | That was a car, you know. | Okay, that's enough. Let me out soon, please. | Holy shit! Are you okay?
date.walkaway: Where are you going? | Hey, wait for me. Or don't.
date.q.dream: If you could leave this town tomorrow, where would you go?
date.q.star: What's the best thing that ever happened to you here?
date.q.fear: Tell me something you've never told anybody.
date.q.eat: Important question. Sweet or salty?
date.q.city: Why did you come to this city, really?
date.q.rich: You win a million tonight. What's the first thing you do?
date.a.great: That's the best answer I've heard all year. | Oh. I like that. I like that a lot. | You're not what I expected. You're better. | I felt that. Right here.
date.a.ok: Fair enough. | Hm. I can live with that. | Cute. | I'll allow it.
date.a.bad: Oh. Okay. | Wow. That's... honest. | Maybe don't say that to people. | I'm going to pretend I didn't hear that.
date.good: I had such a good time. I don't want to go home. | Best night in a long while. Thank you. | You can do this again. Please do this again. | I'm going to be smiling all the way home.
date.ok: This was nice. Let's do it again sometime. | Thanks for tonight. I liked it. | Not bad. Not bad at all.
date.bad: I think I'm going to head home. | Well. That happened. | Let's... not rush the next one.
date.danger: What is going on?! I'm leaving! | Is this your idea of a date?! | Call me when nobody's shooting! | What the hell is going on?
date.noshow: I waited and waited. You never came. | I felt stupid standing there alone. | Forget the date. And maybe my number.
date.hit: Did you just... This date is OVER. | Don't you ever touch me like that again.
kiss.yes: I was wondering when you'd do that. | ...Wow. | Do that again sometime. Soon. | I can hear the fountains. Are the fountains on? | My knees are useless now. Thanks.
kiss.no: Not yet. Soon, maybe. | I'm not ready for that. Is that okay? | Slow down a little, okay? | Whoa. Hell no. Not yet.
kiss.early: Hey, we barely know each other. | Hold on. Let's not.
steady.ask: So... are we a thing now? I'd like us to be a thing.
steady.yes: Then it's official. I'm yours. | I was hoping you'd say that. Come here. | You and me. I like how that sounds.
steady.no: I care about you. But I'm not there yet. | Let's not put a label on it. Not yet.
steady.later: Okay. No pressure. I'm not going anywhere.
jealous.text: I saw you with {f}. Were you going to tell me? | Who is {f}? And why are people telling me about you two? | So it's me and {f} now? That's not how this works.
jealous.seen: Seriously? Right in front of me? | Who is THAT? | Wow. Don't let me interrupt. | So that's why you didn't answer my text. | Who the hell is that?
jealous.leave: I can't do this. We're over. | Enjoy your life with {f}. Goodbye. | I deserve better than half of you.
break.sad: Oh. I didn't see that coming. | I understand. It hurts, but I understand. | Okay. Please just go before I cry.
break.angry: You're dumping ME? Unbelievable. | Fine! I was about to do the same! | Lose my number. Lose my face. Goodbye. | Go to hell. We're done. | You're an asshole. Goodbye.
break.friend: Maybe it's better like this. Friends, one day? | You were good to me. Thank you for being honest.
ex: We had our time. Let's leave it there. | You and me? That ship sank.
# hugs, dances, presents, a home together, the ring, the chapel, quarrels
kiss.hug: Mm. I needed that. | Okay, you can let go. Not yet. | You give good hugs. | You smell like trouble. I like it.
kiss.hug.friend: Bring it in. | Aw, come here, you. | All right, all right. I missed you too. | Careful, you'll crack a rib.
kiss.hug.no: I'm not really a hugger. | Let's not do that. | Maybe buy me a coffee first.
kiss.hold: Your hand's warm. | Okay. Don't let go at the crosswalk. | I like this. Let's walk. | People are going to think we're in love. Good.
kiss.hold.end: Fine, I need that hand anyway. | Okay. I'll want it back, though.
kiss.hold.walk: We look like one of those couples. | Slow down. No reason. | I could walk like this all night. | Don't let go yet.
kiss.dance: Here? Right here? Okay. | You lead. I'll complain. | I haven't danced in years. | Everybody can see us. Don't stop.
kiss.dance.end: You stepped on my foot twice. I didn't mind. | Everybody's looking. Let them. | Again sometime. Soon. | That was the best song I never heard.
kiss.long: Wow. Okay. I forgot my own name. | I think the whole damn street clapped. | Give me a second. My knees. | Do that again in front of my ex.
flirt.love: I love you too. | Say it again. Slower. | Damn it, now I'm going to cry. | Love you too, you lunatic. | I know. I've known for a while.
flirt.love.soon: Oh. Wow. Can I get back to you on that? | That's big. I'm not there yet. | Slow down, heart. And you.
me.nice.look: You look like the reason they built all these lights. | Your eyes are doing that thing again. | I'd know that smile from across the street.
me.nice.heart: You're kinder than anybody in this town. | You make people feel safe. You know that? | You've got the biggest heart I know.
me.nice.work: Nobody works harder than you. | You're damn good at what you do. | I like how you never quit.
me.nice.fun: You make me laugh more than anybody. | You've got more fire than this whole street. | Everything's better when you're around.
compliment.best: Nobody ever said that to me. | You really see me, don't you? | I'm going to live on that for a week. | Okay. That one got me.
compliment.flat: Hm. Thanks, I guess. | That's nice. I think. | You could say that to anybody.
me.love: I love you. | I love you, you know that? | I'm crazy about you.
me.propose: Will you marry me? | I want to spend every bad day with you. Marry me? | I'm not good at this. Marry me.
me.movein: Move in with me. | My place has room for two. Come live with me.
me.sorry: I'm sorry. You're right. | I screwed up. I'm sorry.
me.ido: I do. | Hell yes, I do.
me.vow.r: Of all the lights in this city, I only ever followed yours. | I was lost here until I found you.
me.vow.h: I'm not perfect. But I'll come home to you, every time. | I promise to tell you the truth, even the ugly kind.
me.vow.f: I promise to let you win the arguments. Some of them. | I bet on you. Best bet I ever made.
gift.perfume: Mm. I'm going to smell expensive. | You picked this? It's perfect. | One drop and I own the room.
gift.teddy: He's ridiculous. I love him. | I'm a grown adult and I'm keeping this bear. | I'm naming him after you.
gift.great: How did you know? This is exactly me! | Okay, that's my favorite thing in the world. | You actually listen when I talk. | Get over here. I love it. | I'm going to be unbearable about this all week.
gift.meh: Oh. Thanks. It's something. | That's sweet. It's not really me. | I'll put it somewhere. | You kept the receipt, right?
gift.back: I got you something. Don't make it weird. | Saw this and thought of you. | Here. No reason. Just because. | Close your eyes. Okay, open.
greet.partner.wed: Hey, my better half. | There's my favorite spouse. I only have the one. | Did you miss me? Legally you have to. | Come here, you. I married you for a reason.
greet.best: There's my best friend in the whole damn city. | Finally! I've got so much to tell you. | My favorite bad influence.
steady.home.yes: Yes! I'm bringing my plants. And my pillow. | Move in? With you? I already packed. | Okay. But I get the left side. | Yes. God, yes. My landlord's a snake.
steady.home.no: It's too soon. Ask me later. | I like my own door. For now.
steady.home.none: Move in where? Your car? | Get us a home and ask me again.
steady.home.hello: You're home! | There you are. I kept dinner warm. Warmish. | Shoes off. I mopped. | Welcome home, you. | The house was too quiet without you.
steady.home.night: Shh. Come to bed. | It's late. You smell like smoke. Come here. | I couldn't sleep till I heard the door.
steady.home.morning: Morning. There's coffee. There was coffee. | You snore. I recorded it. | Stay. Five more minutes.
steady.home.heal: Hold still. This is going to sting. | You're a mess. Sit down. | One day you'll come home without holes in you. | There. Good as new. Nearly.
steady.home.well: You're not even scratched. Nice try. | You're fine. You just want attention.
steady.propose.look: What are you doing? Oh my God. | Did you drop something? Wait. Wait. | Why are you on one knee?
steady.propose.yes: Yes. Yes! Get up, you idiot. Yes! | Are you serious? Yes! A thousand times yes! | I was going to ask you. Damn it. Yes! | Yes. Now stand up before I start crying.
steady.propose.wait: I love you. But not yet. Ask me again. | Oh, honey. Give me a little more time. | Get up. Please. I'm not ready.
steady.propose.no: No. I'm sorry. No. | We're not there. We're not even close.
steady.propose.ring: With what ring, honey? | You're sweet. Come back with a ring.
steady.wed.plan: Let's do it today. Before I get scared. | A thirty minute chapel? That's so us. | Okay. Wear something without blood on it.
steady.wed.here: You came. I knew you'd come. I hoped. | I'm shaking. Are you shaking? | Last chance to run. Please don't run.
wed.open: Friends, two people are about to make the biggest bet of their lives. | Welcome to the Chapel of Quick Decisions. Phones off, hearts on. | We've got the place for twenty minutes, so let's fall in love.
wed.ask: For richer, for poorer, for whatever happens after midnight. Do you? | In good luck and in bad luck, on red and on black. Do you?
wed.you: Your turn. Say something from the heart.
wed.done: Then it's done. You're married. Kiss, before the next couple gets here! | By the power of a very short form, you're married!
wed.guest: Congratulations! | You clean up nice! | I give it fifty years. | There better be cake. | I'm so damn happy for you two.
wed.cold: You're not sure? Now? In front of everybody? | I knew it was too good to be true.
steady.vow.friendly: I promise to always save you the last bite. Most days.
steady.vow.shy: I'm not good in front of people. But I'm good in front of you.
steady.vow.proud: I only ever choose the best. I choose you.
steady.vow.hot: I'll fight with you and I'll fight for you. Mostly for you.
steady.vow.funny: I promise to laugh at your jokes. Even that one.
steady.vow.romantic: Every light in this city, and I'd still find you in the dark.
steady.vow.grumpy: I can't stand anybody. Except you. That's the vow.
steady.vow.chill: Easy does it. You and me. All the way.
steady.ido: I do. Obviously. | I do. I really do. | I do!
steady.married: We're married. Holy shit, we're married! | Hello, spouse. | Take me home. Or to a buffet. Whichever's closer.
argue.1: Oh, so you do remember where I am. | I've been talking to the plants. They answer. | You vanish for days and I'm supposed to smile?
argue.2: I saw how you looked at them. | So who was that? And don't say nobody.
argue.3: People get shot around you. I can't sleep! | I could have died back there! Do you get that?
argue.4: You forgot. You actually forgot. | I waited there like an idiot.
argue.5: You never listen. What did I just say? | Okay, it's about the damn dishes. | You're being an ass today.
argue.sorry.ok: Okay. Thank you for saying it. | Fine. I can't stay mad at that face. | Come here. I can't stand fighting with you.
argue.sorry.no: Sorry isn't enough this time. | You always say that. | Not good enough.
argue.explain.ok: Huh. Okay. I didn't think of it like that. | All right. You could have just told me.
argue.explain.no: That's not an explanation. That's a bedtime story. | Do I look stupid to you?
argue.angry: Overreacting? Watch me overreact! | Oh, go to hell! | You know what? I'm walking.
argue.gift: You think you can buy your way out? It's working. | Damn it. You remembered what I like. | That's cheating. Give it here.
argue.hug: I'm still mad. Don't let go. | Okay. Okay. I'm done yelling.
argue.call: We need to talk. And you know why. | I'm not mad. I'm extremely calm. Where are you? | Don't hey me. Not today.
argue.made: Are we good? We're good. | Let's never do that again. Until next time.
break.divorce: Half. I want half. | Keep the ring. Keep your damn excuses. | I loved you, you know. That's the worst part. | Fine. My lawyer's meaner than me.
day.good: Great day. A whole table tipped me in gold chips. | I got promoted! Sort of. A bigger broom. | I sang in the car and nobody saw. Great day.
day.ok: It was a day. It had hours in it. | Not bad. I found five bucks and lost six. | Busy. Better now.
day.bad: Terrible. Don't ask. Okay, ask. | My boss yelled, my shoe broke, I cried in the elevator. | I need a hug and a very large drink.
best.now: You know you're my best friend, right? Don't make it weird.
best.lend: Here. Pay me back when you can. | You'd do the same for me. | Take it. And eat something. | Don't tell my wallet.
best.lend.no: I already lent you some. Remember? | Not until you pay me back. | I'm broke too, pal.
best.back: Look at that. You actually paid me back! | We're square. | I'd forgotten about it. No, I hadn't.
best.look.yes: I'll watch the street. You watch the clerk. | Lookout. Got it. I whistle, you run. | Fine. But if it goes wrong, I was buying gum.
best.look.no: I'm not going to jail for you. | Rob something? No. Hell no.
best.look.go: Go. I've got the street. | All clear. Hurry up!
best.look.cops: Cops! Cops! Move your ass! | Blue lights! Two blocks! | Time's up, let's go!
best.look.done: Go, go, go! | Holy shit, we did it! | That's it! Run!
rival.hello: So you're the one. I expected taller. | You and me need to talk. | You don't deserve who you've got. I do. | I'm going to make this simple. Step aside.
rival.back.ok: Okay, okay. You win. I'm out. | Not worth the dental work. Fine.
rival.back.no: Make me. | Or what? You'll frown at me? | Not a chance, asshole.
rival.heart.ok: They laughed at me. Fine. You win. | Yeah, yeah. I heard them say your name.
rival.heart.no: Funny. That's not what I was told last night. | Let them choose, then. We'll see.
rival.drink.ok: You're buying? Damn it. You're all right. | I came here to be mad at you. This is annoying.
rival.drink.no: I don't drink with the competition.
rival.beaten: Okay! I'm done! Keep your happy ending! | You hit like a truck. We're done.
date.dinner: Candles and everything. Who are you? | I wore the good shoes. You'd better order dessert.
date.dinner.order: So. What are you having?
date.dinner.toast: What should we drink to?
date.dinner.bill: Here comes the bill. Oh. Oh wow.
date.dinner.paid: You didn't have to. I'm glad you did.
date.dinner.split: Halves? Very modern. Fine.
date.dinner.run: Are you serious? Run!
date.show: I love live shows. Somebody always falls. | Front row! We're going to get sweat on us.
date.show.act: Ladies and gentlemen, please hold on to your wallets! | For my next trick, I'll make my rent disappear. | Nothing up my sleeve. Nothing in my bank account. | I need a volunteer. You there! With the nice face!
date.show.end: Thank you! I'm here until somebody complains!
date.show.ask: They want a volunteer. Are you going up there?
date.show.up: You were terrible. I loved it. | They pulled a pigeon out of your jacket!
date.show.me: I got sawed in half and I feel great. | Did you see me up there? I'm a star!
date.show.sit: Good. I like it right here.
date.range: Loud noises and bad decisions. Perfect date. | Don't let me win. Unless you can.
date.range.turn: Your turn. Show me something.
date.range.hit: Right in the middle! | Nice shot! | Okay, that was hot.
date.range.miss: You missed the whole street. | The target feels very safe.
date.range.mine: Watch and learn. | Eat that, cardboard!
date.hills: Get me out of the city for an hour. | I want to see all of it from out there.
date.lake.hills: Look at that. The whole damn city in one hand. | It's so quiet. I can hear my own heart.
date.q.hills: What do you think about, out here?
date.wheel: Is it safe? Don't answer that. | I'm not scared. I'm holding your arm for you.
date.lake.wheel: My stomach's still on the ground. | Look, the cars are like beads.
date.q.top: This is the top. Say something good.
date.wheel.down: Can we go around again?
date.lake.fountain: They start soon. Come stand here. | I always come here when I'm sad. I'm not sad.
date.q.wish: Got a coin? Make a wish.
date.lake.show: Here it comes! | Look at that. Look at that! | It never gets old.
date.casino.more: Double or nothing? Come on!
date.casino.big: Ha! I told you! I told you!
date.casino.bust: Oops. Well. It was only money.
date.casino.keep: Smart. Boring, but smart.
best.call: You, me, trouble? I'm free right now. | I'm bored out of my mind. Can I come over? | Get ready, I'm coming to you. Okay?
plan.work: Double shift later. Pray for my feet. | I'm working tonight. Come and see me fall over.
plan.free: I've got the whole day off. Guess who I want to see. | Nothing planned. That's the plan.
plan.family: My family's in town. They have questions about you. | Lunch with my mother. If I scream, it's normal.
plan.gym: The gym. I sit in the sauna and call it cardio.
plan.friends: Out with my friends later. We're going to laugh too loud somewhere.
plan.none: I'm playing it by ear. My ear says noodles. | No idea yet. Surprise me.
steady.home.wake: Mm. What? Is the house on fire? | You woke me up. This better be love. | Five more minutes. Or come here.
";

    // ------------------------------------------------------------------ the street around you
    const string STREET = @"
me.steal: Get out of the damn car! | Out! Now! Move your ass! | Sorry, pal. I need this more than you. | Thanks for the ride, sucker! | Get the hell out!
me.hurt: Ah, shit! | Son of a bitch, that hurt! | Is that all you got, asshole? | Damn it! | Fuck, that stings!
me.kill: Stay down, asshole. | You should have walked away. | Damn. That was close. | Don't mess with me. | Anybody else want some?
me.wanted: Oh, shit. Cops. | Here we go again. | You'll never catch me, assholes! | Well, fuck. | Time to run.
me.three: A helicopter? Are you kidding me? | Holy shit, that's a lot of cops. | They really want me bad.
me.five: The army? What the hell did I do? | Tanks. They brought fucking tanks.
me.six: What the hell is that thing? | Aliens. Of course it's fucking aliens. | You have got to be kidding me.
me.alien: Go back to your own planet, you ugly bastards! | Take that, spaceman! | Eat lead, you green son of a bitch! | One less freak from space.
me.rich: Look at all this fucking money! | We're rich, baby! | Time to get the hell out of here.
me.fly: Holy shit, it flies! | A billion PSI, baby! | Woo! Hell yeah! | This is fucking awesome!
me.crash: Shit! My car! | Damn it! | Whoa, whoa, whoa! | That's gonna cost me.
me.reload: Reloading! | Shit, I'm empty! | Hold on, reloading!
me.boom: Holy shit! | Now that's an explosion. | Boom, baby! | Damn, that was loud!
me.free: Lost them. Damn, I'm good. | That was way too close. | Too slow, assholes.
me.found: Oh, hello there. Holy shit, you're real. | There you are, beautiful.
me.cab: Take me somewhere fun. | Nice ride, man.
bark.hi: Hey. | Morning. Or whatever it is. | Hi there. | Nice day, huh? | Howdy. | How's it going? | 'Scuse me. | Hello!
bark.hello: Hey! Good to see you! | Look who it is! | Hi! Call me later! | There's my friend!
bark.love: Hey, you. | There you are, beautiful day. | I was just thinking about you!
bark.angry: Oh, great. You. | Keep walking. | Don't even look at me. | You again? Go to hell! | Get lost, asshole.
bark.gun: Is that a gun? | Oh no. Nope. | Easy, easy! | Don't shoot! | I'm leaving! | He's got... okay, bye! | Please put that down. | Not today! | Oh shit, he's got a gun! | Holy shit, run! | What the fuck, he's got a gun! | Oh, hell no!
bark.stare: Is that...? | Wait, I know that face. | Wasn't that on the news? | Don't look. Don't look. Okay, look. | Somebody's in trouble. | Are you bleeding? | That's a lot of blood. | Those sirens are for you, aren't they? | What the hell are you looking at? | Take a damn picture.
bark.film: I'm filming this! | This is going online! | Got it all on video! | My followers won't believe it! | Smile for the camera! | Worldwide, baby!
bark.call: I'm calling the police! | Yes, police? There's somebody on {s}... | Hello, 911? Come quick! | They're right here on {s}! | I saw everything! I'm calling it in! | Emergency? Yes. {s}. Hurry! | Yeah, police? Some asshole is going crazy out here! | Get the cops down here, this guy's a damn maniac!
bark.callstop: Okay, okay! I'm hanging up! | No call! See? No call! | Phone's down! Don't hurt me! | I didn't say anything! | Okay, shit, I'm hanging up!
bark.calldone: They're on their way! | Police are coming, you hear? | They know what you look like!
bark.hands: Don't shoot! Please! | Take whatever you want! | My hands are up! Look! | I've got kids! | Okay, okay, okay! | Okay, okay! Don't shoot, dammit! | Shit, shit, okay! My hands are up! | Don't fucking shoot, please!
bark.car: My car! | Hey! That's MINE! | I'm still paying for that! | Come back here with my car! | My groceries are in there! | What the hell, man! | Watch the damn road! | Are you fucking blind? | Nice driving, asshole! | Holy shit, slow down!
bark.bump: Hey, watch it! | Ow! Eyes up! | Excuse you! | Wide sidewalk, you know. | Careful! | Do you mind? | Watch it, asshole! | What the hell is your problem? | Move your ass! | Use your damn eyes! | Get the fuck off me!
bark.alien: They're here! They're actually here! | Run! RUN! | What IS that thing? | Is it looking at us? | This can't be happening! | I knew it! I KNEW it! | What the fuck is that? | Holy shit, aliens! | Nope. Hell no. I'm out.
bark.pole: Somebody stop this person! | Did you see that? | Call somebody! | Oh my goodness! | Nice parking, dumbass! | Holy shit, did you see that?
post.film: You won't BELIEVE what I just saw on {s} | Some maniac on {s}, caught the whole thing | Sirens everywhere on {s}. Vegas never disappoints | Standing on {s} with my phone out and my heart in my shoes
post.friend: Best afternoon with my favorite troublemaker | Somebody made me laugh until it hurt today | Long walk, good company, bad shoes | Found the greatest burger in town. Not telling where
post.love: Smiling at my phone like a fool | Tonight was perfect. That's it. That's the post | The fountains were on. So was my heart
# remarks of passers-by (say.<topic>), short conversations of two (x.<topic>.<n>: the lines in turn), half of a telephone call (tel.<n>), and what they say about you (you.<what>)
say.heat: It's so hot the pigeons are walking. | They say it's a dry heat. So is a damn toaster. | Somebody find me a fridge and close the door. | I'm sweating in places I didn't know I had. | Even my sunscreen wants shade. | I paid nine dollars for ice and I'd do it again. | A hundred and eight degrees. How is that a number for weather? | My flip-flops melted. Both of them.
say.money: I was up four hundred. Was. | The machine ate my rent and played me a little song. | I'm never gambling again. Anybody got a dollar? | I won twelve bucks! Drinks are on somebody else. | House always wins. I should've bought a house. | I had a system. The system had other plans. | One more spin, I said. That was Tuesday. | My kids are going to a very cheap college. | I broke even. Emotionally, I'm down a grand. | My wallet's so light it could fly home without me.
say.food: I ate so much at that buffet they asked me to sign something. | Four dollar shrimp. What could go wrong. Everything went wrong. | I'd fight a man for a decent taco right now. | Who puts gold on a burger? It tastes like a damn coin. | I smell donuts. Nobody talk to me. | The menu had no prices. I left through the kitchen. | I've had coffee for breakfast, lunch and personality. | I'm on a diet. It's called being broke.
say.work: Eleven hours on my feet and somebody tipped me a coupon. | My boss says we're a family. That explains the yelling. | I quit today. They didn't notice. I'm back tomorrow. | My shift ended an hour ago. Nobody told my feet. | They gave me a raise. Thirty cents. I'm buying a gumball. | Customer's always right, my ass. | I wore the big chicken suit for nine hours. Ask me how I am. | I'm not late. I'm fashionably about to be fired.
say.phone: Two percent battery. I'm basically living in the wild. | I dropped my phone in the fountain. It made a wish. | My ex liked a photo from six years ago. What the hell does that mean? | No signal. Great. Now I have to look at people. | Autocorrect just got me dumped. | If this group chat buzzes one more time, I'm leaving the country. | Forty missed calls and they're all selling timeshares.
say.date: Three dates this week and all three of them sold me insurance. | The profile said six foot. The profile lied in inches. | Married at noon, single by dinner. That's a personal best. | I texted first. Why did I text first? Damn it. | We split the bill and then we split up. | I'm not single. I'm between disasters. | Somebody proposed on the escalator. The answer came at the top.
say.traffic: That light's been red since I was young. | I parked on level five. There is no level five any more. | If one more car honks at me, I'm honking back. | Valet lost my keys. I lost my damn mind. | Nobody in this town has ever used a turn signal. | They towed me. I was in it. | Two hours in traffic. I named the guy behind me.
say.tourist: We've been walking an hour and the hotel's still right there! | I bought a hat the size of a bathtub. Now I have to wear it. | Somebody sold me a map of a different city. | Four hundred photos and my thumb's in all of them. | Which way is the ocean? Don't laugh at me. | Eleven casinos and one hospital. Great trip.
say.alien: You see that light? That's not a plane. Planes blink. | The pigeons are too damn calm. They know something. | My neighbor hasn't blinked since June. I'm just saying. | I met a guy who met an alien. It wanted directions. | Why do all the elevators skip thirteen? Who's on thirteen? | They're listening through the slot machines. Hi, guys. | The moon looked at me funny.
say.pets: My dog got a hotel suite. I got the couch. | My cat looks at me like I owe rent. | I walk a chihuahua for a rich lady. It tips better than her. | Somebody lost a tortoise. How do you lose a tortoise? | My goldfish has seen things.
say.music: I've had that slot machine tune in my head for a week. | That guy on the corner plays one song. Just the one. | My neighbor bought drums. I bought earplugs. It's a war now. | I sang karaoke so bad they gave me a refund. | Who the hell plays bagpipes in the desert?
say.life: I'm forty-one and I still don't know how taxes work. | My horoscope said stay home. My horoscope was right. | I could really use a nap and a lawyer. | My landlord says the ceiling is decorative. | I joined a gym. I go there for the vending machine. | Today I learned I can't limbo. | I told my therapist about this town. Now she's got a therapist. | Who designed these shoes? A medieval king? | I got a tattoo last night. It's a ham. | I need a drink with a tiny umbrella and no questions. | If I win the lottery, I'm buying silence. | I forgot what I came out here for. It'll come to me. It won't. | I swear that statue moved. | My back hurts, my feet hurt, my feelings are pending.
say.morning: The sun's up. Great. Now everybody can see my outfit. | Is it still last night? It feels like last night. | I haven't been to bed. I've seen the bed. We waved. | Breakfast at six, regret at seven.
say.evening: Look at that sky. Somebody spilled a cocktail on it. | Here come the lights. Best part of the day and it's free. | Sun's going down, prices are going up.
say.night: Middle of the night and there's a line for pancakes. I love this damn city. | Nothing good happens after midnight. So let's go! | I can't tell if I'm drunk or just tired. Both. It's both. | Every sign on this street is winking at me. | Walk fast, look broke. That's how you do nights here. | I should go home. I should've gone home at ten.
say.strip: The Strip's four miles long and my feet are in every one of them. | A guy in a gladiator skirt just asked me for five bucks. | Don't take the flyers. Never take the damn flyers. | Eleven dollars for water. Robbery with a bendy straw.
say.downtown: Downtown smells like popcorn and bad ideas. I love it. | Cheaper drinks, stranger people. That's downtown. | I got married on this block. Twice.
say.arts: That mural's either a horse or my uncle. | Four hundred bucks for a painting of a chair. No chair. | I came for coffee and left with a damn ukulele.
say.paradise: Another plane. You could touch that one. | Whoever named this place Paradise never parked here. | The pool's closed again. Something about a raccoon.
say.west: No tourists. Just sprinklers, and people yelling at sprinklers. | I moved out here for the quiet. Then came the leaf blowers. | You can see the mountains from here. That's all I've got. It's nice.
say.news.rob: Did you hear? Somebody robbed a place right around here. | Armed robbery, and I was buying gum. Story of my life. | The cops asked me what I saw. I saw the floor. I was on the floor. | If I had the guts I'd rob something too. I can't even return a shirt.
say.news.boom: What the hell blew up? My ears are still ringing. | That was no firework. My fillings moved. | I heard a boom and lost my ice cream. I want justice.
say.news.alien: So we're all just going to act normal after the damn spaceship? | I looked right at it. It looked right back. | They took my neighbor's car. Not my neighbor. Just the car.
say.news.cops: I counted nine police cars. Nine. For one asshole. | That chase went right past me. Best free show in town. | Sirens all day. Whoever they want, just give them up already.
say.news.wed: Somebody just got married back there. I give it a year. | I love weddings. Free cake and somebody always falls.
x.heat.1: Is it hot, or is it me? | It's a hundred and eight. | So it's both.
x.heat.2: Why are you wearing a sweater? | It's cold inside. | You're insane.
x.heat.3: I'd kill for some rain. | It rained in March. | That was a sprinkler.
x.money.1: How much did you lose? | I don't lose. I invest in carpets. | So all of it.
x.money.2: I won! I finally won! | How much? | Eight dollars. Don't look at me like that.
x.money.3: Lend me twenty? | You still owe me forty. | Then you're used to it.
x.money.4: I've got a system. Always bet on red. | And how's that going? | I walked here. From the airport.
x.money.5: The machine's due. I can feel it. | You said that yesterday. | And yesterday I was early.
x.food.1: Where do you want to eat? | I don't care. Anywhere. | Burgers? | Not there.
x.food.2: I'm starving. | We ate an hour ago. | That was a snack with a salad.
x.food.3: The shrimp looked at me. | Shrimp don't look. | This one knew my name.
x.food.4: How was the buffet? | I need to sit down for a year.
x.food.5: Who ate my fries? | What fries? | You've got ketchup on your damn chin.
x.work.1: How's the new job? | I got yelled at by a magician. | What for? | I looked in the hat.
x.work.2: You're off early. | I'm off forever. | Oh, shit. | Nah. It's a vacation with no money.
x.work.3: My boss called me a star. | Really? | He said I'm far away and not very bright.
x.phone.1: Why didn't you answer? | My phone died. | You posted a sandwich. | It died after the sandwich.
x.phone.2: Take a picture of me. And get the tower in. | It doesn't fit. | Then move the tower.
x.phone.3: Is that a new phone? | The old one went swimming. | In the fountain? | In the fountain.
x.date.1: So how was the date? | There were tears. | At the movie? | At the menu.
x.date.2: Are you two back together? | For the weekend. We had a coupon.
x.date.3: I think I'm in love. | With who? | Didn't get a name. Nice hat, though.
x.date.4: Did you call? | It's only been two days. | Call! | You said wait three! | I was wrong, damn it!
x.date.5: You got married? When? | I'm not sure. There's a photo. | Who's that? | No idea. We look happy.
x.traffic.1: Where did you park? | In the garage. | Which garage? | The one with cars.
x.traffic.2: Don't cross here. | It's fine. | They drive like maniacs. | It's a rental. They don't care. Run.
x.traffic.3: You drove? | Twenty minutes. | You live on this street. | I couldn't find a spot.
x.tourist.1: Is that the real tower? | It's half size. | So half price? | Double.
x.tourist.2: Did we walk past this already? | Twice. | Where's the hotel? | Behind us. It's always been behind us.
x.tourist.3: What do you want to see? | The fountains. | We saw the fountains. | I blinked.
x.alien.1: Look up. What is that? | A plane. | It stopped. | It's a slow plane.
x.alien.2: They're already here, you know. | Who? | The guy at the gym. No neck. Think about it.
x.alien.3: My cousin works out at the base. | What base? | Exactly.
x.alien.4: I got abducted once. | What was it like? | Long wait. Bad magazines.
x.pets.1: Your dog's staring at me. | He does that. | Since the parking lot? | You smell like ham.
x.pets.2: How's the cat? | He runs the place now. I pay the rent.
x.music.1: What's that song? | That's a car alarm. | It's kind of catchy.
x.music.2: I've got two tickets for tonight. | Who's playing? | Some guy with a saw. | I'm busy.
x.life.1: You look terrible. | Thanks. I slept in a fountain. | On purpose? | At first.
x.life.2: What day is it? | Tuesday. | It was Tuesday yesterday. | It's been a long damn Tuesday.
x.life.3: New tattoo? | It says courage. | It says cabbage. | Son of a bitch.
x.life.4: You owe me an apology. | What for? | I forgot. But I'm still mad.
x.life.5: Did you lock the door? | I locked the door. | You didn't lock the door. | I didn't lock the door.
x.life.6: I'm starting a new life. | When? | After lunch.
x.life.7: Don't look now. | Where? | I said don't look! | Then why the hell did you say it?
x.life.8: I've decided to be nicer to people. | Since when? | Since my lawyer said so.
x.life.9: My knee says it's going to rain. | It's the desert. | It's a stupid knee.
x.life.10: Guess who I saw. | Who? | You're supposed to guess. | Fine. Nobody. You saw nobody.
x.life.11: You're walking too fast. | You're walking too slow. | We've been friends too long.
x.life.12: Does this look good on me? | Is that a trick? | You've got two seconds. | It's the lighting.
x.night.1: One more bar. | You said that at the last bar. | And it was a good idea then, too.
x.night.2: I can't feel my legs. | You've been sitting on them. | Oh. Good.
x.morning.1: You're up early. | I'm up late. | Shit, is it morning?
x.strip.1: How far is it? | Two blocks. | You said that two blocks ago.
x.strip.2: That guy's painted silver. | It's a statue. | It just sneezed.
x.downtown.1: Remember this place? | We got thrown out of this place. | Good times.
x.arts.1: What is it? | It's art. | It's a traffic cone. | It's nine thousand dollars.
x.news.rob.1: Did you hear about the robbery? | I was in there. | Are you okay? | I got a free hot dog out of it.
x.news.rob.2: They walked in with a gun and everything. | Did they catch anybody? | In this town? Please.
x.news.boom.1: Did you feel that? | Feel it? I dropped my drink. | Somebody could be hurt. | It was a twelve dollar drink.
x.news.alien.1: So. Aliens. | Yep. | You want to talk about it? | Nope.
x.news.alien.2: I told you! Didn't I tell you? | You said raccoons. | Space raccoons.
x.news.cops.1: What was with all the police? | Some lunatic. | Dangerous? | Drove through a hot dog stand. I'd say so.
x.news.cops.2: Did they get the guy? | Lost him. | Damn. I had five bucks on him.
x.news.wed.1: Did you see the wedding? | I cried. | You don't even know them. | That's why I could enjoy it.
tel.1: No, Mom. I'm eating. Yes, vegetables. | Mom, a cherry on a slot machine is a fruit. | I love you too. Don't tell Dad how much.
tel.2: I'm standing right where you said. | The big sign. No, the other big sign. | They're all big signs!
tel.3: I can't talk, I'm in a meeting. | That noise? That's the meeting. | Okay, I won. I won the meeting.
tel.4: Listen to me. Do not open the suitcase. | You opened it, didn't you? | Put the ferret back.
tel.5: So I said, no, you're the asshole. | And then the judge says, sit down. | Long story short, I'm walking now.
tel.6: Yes, I'd like to cancel the gym. | No, I don't want to talk to a coach. | You know what? Keep the damn money.
tel.7: Honey, I'm on my way. | Ten minutes. Fifteen. | Don't wait up. Also, what's our address?
tel.8: Is that a good surprise or a bad surprise? | How bad? | Does it still have wheels?
tel.9: I told you, the wedding's off. | Because I married somebody else. | At our wedding. Yes. I know.
tel.10: You'll never guess who I'm looking at. | No. Shorter. | Okay, it's just some guy. But he looks famous.
tel.11: I left it in the cab. | My phone. I left my phone in the cab. | Don't you laugh at me.
tel.12: I'm not yelling! This is my outdoor voice! | Well, I'm outdoors! | Hello? Hung up on me. Nice.
you.near: Can I help you? | You're standing very close, pal. | I charge for hugs. | Is there a line here? | Personal space. Look it up. | You lost? You look lost. | Okay, this is weird now. | What the hell are you staring at?
you.listen: This is a private conversation. | Do you mind? We're talking here. | Hey, nosy. Keep walking. | You want a chair? Some popcorn? | Get your own damn gossip.
you.jump: What are you, a kangaroo? | Save it for the trampoline. | Did you lose a bet? | Somebody had too much sugar. | Sit down, you're making me tired.
you.crouch: Did you drop something? | What are you doing down there? | Are we hiding? Who are we hiding from? | I can see you, you know. | Great. Another damn ninja. | You look like a very big squirrel.
you.run: Whoa! Where's the fire? | Slow down, speedy! | Somebody's late. | This isn't a racetrack! | You'll break something. Probably you.
you.fast: Slow the hell down! | Are you crazy? | This is a street, you maniac! | Nice driving, you psycho! | You almost killed me, asshole! | I felt that in my teeth!
you.roadster: Holy shit, is that the roadster? | That's the one! That's the ghost car! | What does that thing run on, magic? | I'd sell a kidney for that car. | Do the thing! Do the rocket thing!
you.car: Nice ride! | What'd that cost you? A house? | That's a damn fine car. | Can I sit in it? Just for a minute?
you.wreck: Is your car supposed to smoke like that? | I think your car's on fire. Just a thought. | Did you park it with a hammer?
you.tank: Is that a damn tank? | Where do you even park that? | Okay. That's a tank. I'm going home.
you.horn: All right, I heard you! | Honk one more time. I dare you.
you.cap: Nice cap. | Did that hat come with a personality? | I had a hat like that. It got stolen. Wait a minute.
you.helmet: What's with the helmet? Expecting meteors? | Love the helmet. Where's the motorcycle? | Take that bucket off, you look ridiculous.
you.gun: Uh, is that thing real? | You planning to hunt pigeons? | You can't just walk around with that! | Whoa. I was never here. | That's a big gun for a small problem.
you.bloody: You okay? You look like a crime scene. | Dude, you're leaking. | You need a hospital. Or a hose. | Is that your blood or somebody else's?
you.swim: You know people spit in that, right? | Hey! No swimming! I think. | How's the water, genius?
you.suit: Look at you. Who died? | Nice suit. What'd it cost, a kidney?
you.gold: That shirt needs a volume knob. | Are you in a show? You look like a show.
you.pink: Love the pink. Bold. | That's the pinkest thing I've seen all day.
you.red: Nice track suit. Late for the getaway? | You look like a very fast tomato.
you.pool: Pool's that way. | You look like a popsicle. In a good way.
you.phone: Put the phone down and look where you're going. | Everybody's on the damn phone.
you.hands: Aww, look at you two. | Get a room! I'm kidding. Hold hands forever. | They're holding hands. I'm going to be sick. Cute, though.
bark.cheer: They said yes! | Aww, look at that! | Kiss! Kiss! Kiss! | Congratulations! | Good for you two! | I'm not crying. You're crying.
";

    // ------------------------------------------------------------------ written, not spoken: text messages and posts
    const string TEXTS = @"
# text messages and posts: read, not spoken
text.home: The plant is drinking. I think. Come home soon. | I'm on our couch. It misses you. I don't. Okay, I do. | Dinner's at eight. Or whenever you stop running. | Somebody rang the bell and left. Was that you? | I moved your stuff. You'll never find it. | Our place is too quiet. Bring noise. | The neighbors are fighting about a lamp again. Best show in town.
text.home.late: It's late. Are you alive? | I left the light on for you. | Bed's cold. Hurry.
text.movedin: I'm all moved in! I took the good shelf. | Keys work. I live here now. WE live here now.
text.engaged: I keep looking at my hand. | I told everybody. Everybody. The mailman cried. | So when do we do it? The chapel has openings all day. It's that kind of chapel.
text.wed.come: I'm at the chapel. White dress code is a suggestion. You coming? | Everybody's here. All we need is you.
text.wed.late: You didn't come. I stood there. In front of everybody.
text.married: Hello, spouse. Just checking how it feels to type that. | I wrote both our names on the mailbox. It didn't fit. I wrote smaller. | Married people text each other about milk. So: milk?
text.anniv: One more day married to you. Still not sorry. | Happy anniversary! Yes, I count days. Yes, you should too. | Look at the date. LOOK AT THE DATE. Happy anniversary, you.
text.anniv.forgot: Nothing? No flower, no kiss, not even a text? Wow.
text.money: Got a bonus! I put some in our account. Don't blow it. Okay, blow a little. | Sold my old bike. Half is yours, spouse. | I won at cards and thought of you. Check the account.
text.plan.work: Working late tonight. Pray for my feet. | Double shift. If I don't answer, I'm asleep on a stack of towels.
text.plan.free: Day off! I plan to do nothing, loudly. | I'm free all day. That's a hint the size of a billboard.
text.plan.family: Seeing my family today. If I scream, it's normal. | My sister's in town. She has questions about you.
text.plan.gym: Gym today. I'm going to sit in the sauna and call it cardio.
text.plan.friends: Out with my friends tonight. We're going to laugh too loud somewhere.
text.mood.good: I'm in such a good mood I tipped a parking meter. | Today is a good day. No reason. Maybe you.
text.mood.bad: Bad day. Send help or noodles. | Today can kiss my ass. How's yours?
text.present: I left you something. Check your pockets. | A little present. You'll know what it's for. | Saw it, bought it, it's yours now.
text.argue.1: Haven't heard from you in forever. Do I still exist? | Nice of you to disappear. We need to talk.
text.argue.2: I saw that. We need to talk. | So we flirt with strangers now? Good to know. We need to talk.
text.argue.3: I can't stop thinking about what you did. We need to talk. | You scared me today. We need to talk.
text.argue.4: You forgot about me. We need to talk.
text.argue.5: I'm mad and I'm not even sure why. Come talk to me.
text.made: Okay. We're good. Don't do it again. | I'm not mad any more. Come home.
text.divorce: My lawyer will call you. Don't call me. | I took the plants. Goodbye. | It's over. I mean it this time.
text.best: You, me, trouble? | Best friend check. Still alive? | I told a stranger a story about you today. They didn't believe it. | I'm bored. Come rob my boredom. | If you need a lookout for anything, I have a whistle. Just saying.
text.best.now: You know you're my best friend, right? Don't make it weird.
text.debt: Hey. About that money. No rush. Some rush. | Remember the cash I lent you? I do.
text.debt.mad: I lent you money as a friend. Are we still friends? | You never paid me back. I feel stupid.
text.rival: Enjoy {f} while you can. | {f} laughed at my joke today. Just so you know. | You're out running around. I'm right here with {f}. | Guess who carried {f}'s groceries. | May the best one win. That's me.
text.rival.quit: Fine. {f} is all yours. | I'm done. {f} only ever talks about you anyway.
text.rival.told: Somebody called {f} keeps bringing me coffee. Should I be worried? | {f} asked me out. I said I have you. | Do you know somebody called {f}? They know you.
text.miss.you: I was just thinking about you! | Miss you too. Come find me. | Say it again in person.
text.love.you: I love you too. | Love you more. | You always text that at the right time.
post.wed: We got married today in under thirty minutes. Best half hour of my life | Said yes. Said I do. Said pass the cake
post.engaged: I SAID YES | There's a ring on my hand and I keep bumping into things
";
}
