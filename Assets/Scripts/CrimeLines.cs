using UnityEngine;

// What criminals, their victims and the officers say, what the news and the feed make of it.
public static class CrimeLines
{
    public static string Pick(string[] l) => l[Random.Range(0, l.Length)];
    // criminals
    public static readonly string[] HOLDUP = { "Nobody move! This is a robbery!", "Hands up! All of you! Now!", "Everybody on the damn floor!", "Don't be a hero. Open the till!", "You know what this is. Move!", "Money in the bag, and nobody gets hurt!" };
    public static readonly string[] FASTER = { "Faster! Come on, come on!", "Is that all? Bullshit. The other drawer!", "Stop shaking and fill the damn bag!", "Don't even look at that button!", "Hurry up or I swear to God...", "Keep those hands where I can see them!" };
    public static readonly string[] GOGO = { "We're done! Go, go, go!", "That's it, move!", "To the car! Run!", "Out! Everybody out!", "Time's up, we're leaving!" };
    public static readonly string[] COPS = { "Cops! Shit, cops!", "It's the police! Run!", "Who called the damn cops?", "Oh hell. Sirens.", "Split up! Split up!" };
    public static readonly string[] GIVEUP = { "Okay! Okay! Don't shoot!", "I'm done, I'm done! Look, hands!", "Don't shoot me, man! I give up!", "All right! You got me, damn it!", "I'm putting it down! Easy!" };
    public static readonly string[] CAUGHT = { "Get off me, asshole!", "Ow! My arm, damn it!", "I didn't do anything! ...Much.", "That wasn't even me!", "Okay, okay, you're fast. Congratulations." };
    public static readonly string[] ARRESTED = { "I want a lawyer. A good one.", "My mother is going to kill me.", "Careful with the jacket!", "You got the wrong guy. Again.", "This was his idea, I swear.", "So worth it. ...Not really." };
    public static readonly string[] JACK = { "Out of the car! Now!", "Get out! Get the hell out!", "Nice wheels. They're mine now. Out!", "Move it! Leave the keys!", "Hands off the wheel and out!" };
    public static readonly string[] MUG = { "Wallet. Phone. Now.", "Give me the bag and keep walking.", "Don't scream. Just hand it over.", "Bad luck, friend. Empty your pockets.", "Anything that shines. Come on." };
    public static readonly string[] SHOOT = { "Back off! Back off!", "You'll never take me!", "Eat this!", "Stay away from me!", "Come on then! Come on!" };
    public static readonly string[] HOSTAGE = { "Stay back or she gets it!", "One step and I shoot!", "Tell them to back off!", "I want a car! A fast one!" };
    public static readonly string[] BRAWL = { "Say that again!", "You spilled my drink, asshole!", "You cheated and you know it!", "I'll knock your teeth out!", "Come here, you big baby!", "Nobody talks about my sister!" };
    public static readonly string[] GANG = { "Wrong street, boys!", "This is our block!", "You were told to stay out!", "Light them up!" };
    public static readonly string[] DEAL = { "You got it?", "Count it. I'll wait.", "Nobody followed you, right?", "Beautiful. Pleasure doing business." };
    public static readonly string[] SHOO = { "Keep walking. You saw nothing.", "Wrong place, friend. Turn around.", "You lost? Get lost again." };
    public static readonly string[] SNEAK = { "All clear.", "Keep an eye out.", "Nobody's looking.", "Thirty seconds, tops." };
    public static readonly string[] THIEF = { "Nice and easy...", "Come on, start, you piece of junk...", "Who locks a car these days?", "Red wire. No. The other red wire." };
    public static readonly string[] OUTRUN = { "Yeah! Eat my dust!", "Hold on to something!", "They'll never catch us!", "Left! No, the other left!" };
    // victims and witnesses
    public static readonly string[] VICTIM = { "Please don't hurt me!", "Take it! Take everything!", "Oh God, oh God...", "Don't shoot, I have kids!", "Okay! Okay! Here!" };
    public static readonly string[] ROBBED = { "Help! I've been robbed!", "Stop him! Stop that guy!", "My bag! He took my bag!", "Somebody call the police!", "Thief! Stop, thief!" };
    public static readonly string[] MYCAR = { "Hey! That's my car!", "My car! He took my car!", "Come back here! I still owe money on that!", "Somebody stop him!" };
    public static readonly string[] POCKET = { "Wait... where's my wallet?", "My phone! That guy took my phone!", "Hey! You! Give it back!" };
    public static readonly string[] CLERK = { "Please, I just work here!", "Take it, it's not even my money!", "The safe is on a timer, I swear!", "I'm opening it, I'm opening it!" };
    public static readonly string[] CALL = { "Police? There's something going on here!", "Hello? Yes, right in front of me! Hurry!", "They've got guns! Send somebody!", "I'd like to report a crime. Right now!" };
    public static readonly string[] SAW = { "He went that way!", "Two of them, dressed in black!", "Did you see that? Holy shit!", "Same thing every week here." };
    // officers
    public static readonly string[] FREEZE = { "Police! Don't move!", "Drop it! Drop the gun!", "Hands! Show me your hands!", "Get down on the ground! Now!", "Stop right there!", "It's over! Give it up!" };
    public static readonly string[] KNEES = { "On your knees! Slowly!", "Turn around. Hands behind your back.", "Don't you move a muscle.", "Easy now. Nobody has to get hurt." };
    public static readonly string[] CUFF = { "You're under arrest.", "You have the right to remain very, very quiet.", "Anything you say will be laughed about later.", "Got him. One in custody." };
    public static readonly string[] RUNNER = { "He's running!", "Stop! Police! Stop!", "Suspect on foot!", "I hate it when they run!" };
    public static readonly string[] COVER = { "Shots fired! Shots fired!", "Get behind the car!", "Officer needs help!", "Cover me!" };
    public static readonly string[] MOVE = { "Nothing to see here. Move along.", "Stand back, please.", "Show's over, folks." };
    public static readonly string[] THANKS = { "Nice work. We'll take it from here.", "Good catch. Put that thing away now.", "You did our job. Don't make a habit of it.", "The city owes you one." };
    // dispatcher
    public static readonly string[] REASON = { "A WITNESS SAW IT", "SOMEBODY CALLED IT IN", "REPORTED BY A PASSER-BY" };
    // the feed: {0} what, {1} where
    public static readonly string[] POST_SAW = { "Just watched a {0} at {1}. My hands are still shaking.", "{0} at {1} right now. Stay away people!!", "Came for a coffee at {1}, got a {0}. Vegas, baby.", "Is it just me or is there a {0} every week at {1}?", "Saw the whole {0} at {1}. Nobody would believe me." };
    public static readonly string[] POST_CAUGHT = { "They got the guys from the {0} at {1}. Cuffs and all.", "Police 1, idiots 0. The {0} at {1} is over.", "Watched them put {2} in the back of a patrol car. Bye!" };
    public static readonly string[] POST_AWAY = { "And they just... drove off. After a {0} at {1}. Unreal.", "The {0} at {1}: nobody caught. Lock your doors." };
    public static readonly string[] NEWS_CAUGHT = { "Arrests after a {0} at {1}.", "{2} in custody after the {0} at {1}.", "Police end a {0} at {1}." };
    public static readonly string[] NEWS_AWAY = { "Suspects on the run after a {0} at {1}.", "No arrests yet after the {0} at {1}." };
    public static readonly string[] NEWS_HERO = { "Passer-by stops a {0} at {1} single-handed.", "Who is the stranger who ended the {0} at {1}?" };
    public static readonly string[] NEWS_DEAD = { "Shots fired: a {0} at {1} turns deadly." };
}
