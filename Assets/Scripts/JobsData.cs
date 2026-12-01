using System;
using System.Collections.Generic;
using UnityEngine;

// The jobs: who, where, when, what they ask at the interview, what the steps are called. All employers are made up.
public static partial class Jobs
{
    static Question Q(string ask, params (string say, int worth)[] a) => new Question { ask = ask, a = a };
    static float[] H(params float[] h) => h; static string[] S(params string[] s) => s;
    static Job Add(Job j) { j.m = new Mem { id = j.id }; j.perHour = true; j.seed = 400 + all.Count * 37; j.hours = $"{Clock(j.open)} to {Clock(j.close)}"; all.Add(j); return j; }
    static Color C(string h) => World.Hex(h);

    // what is asked everywhere
    static readonly Question[] GENERAL = {
        Q("Why do you want to work here?", ("Because I need the money and I show up.", 2), ("It is the best place in town.", 1), ("Somebody told me you do not ask questions.", -1)),
        Q("Where do you see yourself in five years?", ("Doing this, only better.", 2), ("In your chair.", 0), ("Alive, with a bit of luck.", 1)),
        Q("What is your biggest weakness?", ("I hate it when things are done badly.", 1), ("Mornings.", 0), ("I sometimes stay too long.", 2)),
        Q("Have you ever been in trouble?", ("Nothing I am proud of. That is behind me.", 2), ("Define trouble.", 0), ("Never. Not once. Ever.", 0)),
        Q("Can you work weekends?", ("Sure, if the shift plan is fair.", 2), ("If I must.", 1), ("Weekends are sacred.", -1)),
        Q("How do you deal with a colleague who does nothing?", ("I talk to them first, then to you.", 2), ("I do their work too.", 1), ("I do nothing too.", -1)) };
    static readonly string[] HIRING = { "Yes? Can I help you?", "We are looking for people, as you can see.", "You here for the job, or for the air conditioning?", "Morning. Or evening. I lose track.", "If you are selling something, the answer is no." };
    static readonly string[] LIKED = { "Good answer.", "That is what I like to hear.", "Right. Good.", "Now we are talking.", "Fair enough." };
    static readonly string[] MEH = { "Hm. All right.", "I have heard worse.", "Okay.", "We will see." };
    static readonly string[] DISLIKED = { "I see.", "That was not the answer I hoped for.", "Honest, at least.", "Hm. Interesting.", "Are you serious?" };
    static readonly string[] ACCEPT = { "Welcome to the team.", "You are in. Do not make me regret it.", "I have a good feeling about you. You start whenever you like.", "All right, you have got the job." };
    static readonly string[] REFUSE = { "I do not think this is for you. Come back when you have thought about it.", "No. Nothing personal.", "We will call you. Well, we will not.", "Sorry, I need somebody else for this." };
    static readonly string[] DUE = { "There you are. Ready to start?", "Right on time. Let us go.", "You are on the list for now. Ready?", "Good, you came. There is plenty to do." };
    static readonly string[] LATE = { "You are late. That comes off your pay.", "Do you own a clock?", "The others were on time.", "Late again? I am writing this down." };
    static readonly string[] MISSED = { "You were on the list and you did not come. That is not how this works.", "We waited for you. One more time and we need to talk.", "Where were you? I had to do your shift myself.", "You missed your shift. That goes into your file." };
    static readonly string[] FIREBAD = { "I have seen enough. You are fired.", "This is not working out. Hand in the shirt.", "I am letting you go. The customers asked me to." };
    static readonly string[] WANTED = { "Are those sirens for you? Get out of here.", "Not with the police behind you. Go.", "I do not want any trouble in here. Come back when it is quiet." };
    static readonly string[] BOSSCALL = { "I am busy. What is it?", "Yes? Make it short.", "If you are calling in sick, think again.", "Good that you call. We need people today." };
    public static readonly string[] MATES = { "Hey. First day?", "Do not let the boss see you stand around.", "Coffee is in the back. It is terrible.", "Nice shirt. Same as mine.", "Payday is the best day." };
    public static readonly string[] PALS = { "You here? I work here too! Small world.", "Surprise, colleague!" };
    public static readonly string[] FAMOUS = { "film star", "pop singer", "boxing champion", "television chef", "stage magician", "fashion model", "talk show host", "racing driver" };

    static void Define()
    {
        all.Clear();
        Add(new Job { id = "cab", title = "Cab driver", employer = "Dust Devil Cabs", boss = "Otis Maddock", nature = Nature.Grumpy, pay = 32, open = 0, close = 24, len = 4, starts = H(6, 12, 18, 23), color = C("ffd24a"), icon = "car", shirt = "e0b83a", pants = "22262e", text = "Drive our cabs, keep the fares, keep them alive.", needs = "no stars, a calm right foot", steps = S("Trainee driver", "Driver", "Senior driver", "Night captain", "Fleet boss"),
            tasks = S("Pick people up, drive them where they want to go. Softly: the tip sits in the back.", "Now you get the long fares too.", "People ask for you by name. Do not disappoint them.", "Celebrities and businessmen. Wear clean shoes.", "You are the fleet now. Show them how it is done."), hello = S("Cab is washed. Keep it like that.", "Busy night. Keys are in it.", "No eating in the car. I can smell it."), make = () => new CabShift(), ask = new[] {
            Q("The customer says: faster! What do you do?", ("I find a shorter way, not a faster one.", 2), ("I put my foot down.", -1), ("I turn the radio up.", 0)),
            Q("Somebody leaves a wallet on the back seat.", ("I bring it back, every time.", 2), ("I hand it in here.", 2), ("Finders keepers.", -2)),
            Q("What is the best way from the Strip to Downtown?", ("Depends on the hour. Not the Boulevard on a Friday.", 2), ("Straight up the Boulevard.", 1), ("I have a phone for that.", 0)) } });
        Add(new Job { id = "pizza", title = "Pizza delivery", employer = "Mama Lava", boss = "Delia Ferrante", bossF = true, nature = Nature.Hot, pay = 28, open = 10, close = 2, len = 4, starts = H(11, 17, 20), color = C("ff6a3d"), icon = "box", shirt = "b3261e", pants = "2a2a30", text = "Hot pizza, cold city. Bring one to the other before it is the other way round.", needs = "no stars, a sense of direction", steps = S("Runner", "Driver", "Hot wheels", "Route boss", "Lava legend"),
            tasks = S("Take the bags at the counter, bring them out while they are hot.", "Three orders at a time now.", "Party orders. Do not drop them.", "The far addresses too. Plan your round.", "Everything, everywhere, steaming."), hello = S("Orders are piling up. Move!", "Two bags on the counter. Go, go.", "You eat one slice, you buy the pizza."), make = () => new PizzaShift(), ask = new[] {
            Q("You have three orders. Which one first?", ("The one that is on the way to the others.", 2), ("The one that ordered first.", 1), ("The one that tips best.", 0)),
            Q("The box opens and the cheese is on the lid.", ("I call, I say sorry, I bring a new one.", 2), ("I fix it with a finger.", -2), ("I tell them it is a special.", 0)),
            Q("How fast do you drive with a pizza on the seat?", ("Smooth. Not fast.", 2), ("As fast as it takes.", 0), ("Pizza does not mind corners.", -1)) } });
        Add(new Job { id = "parcel", title = "Parcel driver", employer = "Tumbleweed Parcel", boss = "Wendell Pascoe", nature = Nature.Friendly, pay = 34, open = 6, close = 22, len = 4, starts = H(7, 12, 17), color = C("c98b4b"), icon = "box", shirt = "6b4a2a", pants = "4a3624", text = "Eight doors, eight parcels, the right one at each.", needs = "no stars, arms", steps = S("Helper", "Parcel driver", "Route driver", "Express driver", "Depot lead"),
            tasks = S("Take the parcel with the right label, carry it to the door. Fragile means fragile.", "Signatures. Ring and wait.", "Heavier ones, longer routes.", "Express: against the clock.", "Show the new ones how it is done."), hello = S("Van is loaded. Eight stops.", "Read the labels. Twice.", "The one with the red sticker is a vase. Think of a vase."), make = () => new ParcelShift(), ask = new[] {
            Q("Nobody opens. What do you do with the parcel?", ("I ask next door and leave a note.", 2), ("I put it where nobody sees it.", 1), ("I throw it over the fence.", -2)),
            Q("The label is torn off.", ("Back to the depot with it.", 2), ("I open it to see whose it is.", -1), ("I guess.", -1)),
            Q("There is a dog behind the gate.", ("I ring and wait at the gate.", 2), ("I run.", 1), ("Dogs love me. Usually.", 1)) } });
        Add(new Job { id = "bar", title = "Bartender", employer = "The Crooked Straw", boss = "Yolanda Quenby", bossF = true, nature = Nature.Funny, pay = 30, open = 14, close = 4, len = 4, starts = H(15, 19, 22), color = C("ff5fa2"), icon = "glass", shirt = "17171a", pants = "1b1b1f", text = "Mix what they ask for before they forget what it was.", needs = "no stars, dark or white clothes help", steps = S("Barback", "Bartender", "Mixologist", "Head of the bar", "House legend"),
            tasks = S("Four drinks on the card. Read it, pour it, serve it.", "Now with shaker and ice.", "The long card. They like it exact.", "Two guests at once, and no mistakes.", "They come from other cities to see you pour."), hello = S("The ice is in, the fools are coming.", "Smile. It is free and it pays.", "No drinking while you are behind it. Much."), make = () => new BarShift(), ask = new[] {
            Q("A guest has had enough and wants one more.", ("Water, and I call a cab.", 2), ("One last small one.", 0), ("His money, his problem.", -2)),
            Q("Somebody says the drink is wrong. It is not.", ("I make a new one and smile.", 2), ("I explain the recipe.", 1), ("I drink it myself.", 0)),
            Q("What goes into a drink first?", ("The ice. Always the ice.", 2), ("The strong stuff.", 1), ("The bill.", 1)) } });
        Add(new Job { id = "till", title = "Cashier", employer = "Quail Corner Market", boss = "Ines Kowalczyk", bossF = true, nature = Nature.Friendly, pay = 27, open = 7, close = 23, len = 4, starts = H(8, 13, 18), color = C("7fd08a"), icon = "bag", shirt = "3f7d4e", pants = "2a2e34", text = "Scan it, weigh it, give the right change, say have a nice day.", needs = "no fresh crimes, good with numbers", steps = S("Trainee", "Cashier", "Senior cashier", "Shift leader", "Store manager"),
            tasks = S("Scan everything, take the money, give the right change.", "Fruit by weight. Coupons too.", "Check the papers when they buy alcohol.", "Longer queues. Keep smiling.", "The store is yours until closing."), hello = S("Till two is open. Go.", "Count your drawer. Twice.", "If they argue about the coupon, they get the coupon."), make = () => new TillShift(), ask = new[] {
            Q("Seven dollars sixty. They give you ten. What do you give back?", ("Two forty.", 3), ("Three forty.", -2), ("Two sixty.", -2)),
            Q("The drawer is ten dollars short in the evening.", ("I tell you before you find it.", 2), ("I put ten of my own in.", 1), ("Must have been the other shift.", -1)),
            Q("Somebody points a gun at your till.", ("I give him the money. It is only money.", 2), ("I am faster than I look.", -1), ("I call for you.", 0)) } });
        Add(new Job { id = "dealer", title = "Blackjack dealer", employer = "The Paper Ace", boss = "Cedric Delacroix", nature = Nature.Proud, pay = 36, open = 12, close = 6, len = 4, starts = H(14, 19, 23), color = C("3fbf8a"), icon = "card", shirt = "12181a", pants = "121214", text = "Blackjack from the other side of the table. You never win, but you get paid.", needs = "no stars, dark or white clothes, good with numbers", steps = S("Shill", "Dealer", "Senior dealer", "Pit dealer", "Table master"),
            tasks = S("Deal, draw to sixteen, stand on seventeen, pay what is right.", "Blackjack pays three to two. Do it in your head.", "Eyes open: some of them bring their own cards.", "High rollers. Every mistake is expensive.", "The best table in the house is yours."), hello = S("Cuffs up, hands where the camera sees them.", "The table is open.", "No jokes with table three."), make = () => new DealerShift(), need = () => Smart ? null : "dark or white clothes are expected here", ask = new[] {
            Q("You hold sixteen. What does the dealer do?", ("Draws a card.", 3), ("Stands.", -1), ("Asks the players.", -1)),
            Q("A player slips a card up his sleeve.", ("I stop the game and call the pit boss.", 2), ("I take him outside.", -1), ("I look the other way.", -2)),
            Q("Blackjack, the bet was forty. What do you pay?", ("Sixty.", 3), ("Eighty.", -1), ("Forty.", 0)) } });
        Add(new Job { id = "photo", title = "Photographer", employer = "The Daily Dune", boss = "Rosalind Voss", bossF = true, nature = Nature.Hot, pay = 30, open = 7, close = 22, len = 5, starts = H(8, 13, 18), color = C("9ad1ff"), icon = "camera", shirt = "58606b", pants = "2f3a44", text = "We need pictures, not excuses. Phone camera is fine, shaking is not.", needs = "no stars, a phone", steps = S("Stringer", "Photographer", "Staff photographer", "Picture editor", "Front page name"),
            tasks = S("Three pictures by the deadline. Get close, get it sharp.", "Some assignments move.", "The front page wants more than one thing in the picture.", "Faster, better, closer.", "You pick the front page."), hello = S("The front page is empty. Fill it.", "Deadline was yesterday.", "Bring me something nobody else has."), make = () => new PhotoShift(), ask = new[] {
            Q("A celebrity says: no pictures.", ("Then no picture. There is always another way.", 1), ("One from far away, nothing private.", 2), ("I climb the wall.", -1)),
            Q("What makes a good front page?", ("One thing, big, that everybody understands.", 2), ("Blood.", -1), ("A nice sunset.", 1)),
            Q("Do you change pictures afterwards?", ("Light, yes. The truth, no.", 2), ("If it looks better.", -1), ("What picture?", 0)) } });
        More();
    }
}
