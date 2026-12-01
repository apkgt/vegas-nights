using UnityEngine;

// More things to do with people: little games, favours, tricks and kindnesses.
public static partial class Talk
{
    static void Fun(System.Action<string, string> A)
    {
        A("High five!", "fun.five"); A("Selfie?", "fun.selfie"); if (G.money >= 50) { A("Arm wrestle for $50", "fun.arm"); A("Coin flip for $50", "fun.coin"); } if (G.money >= 25) A("Lunch is on me ($25)", "fun.lunch"); A("Rock, paper, scissors", "fun.rps"); A("Tell a scary story", "fun.scary"); A("Look, up there!", "fun.look"); A("Can you spare some change?", "fun.beg"); A("Want an autograph?", "fun.sign"); A("Dare you to scream", "fun.dare"); A("Show me your best dance", "fun.dance"); A("Never mind", "back");
    }
    static string Say(params string[] l) => l[Random.Range(0, l.Length)];
    static string DoFun(string t, Person q, int n)
    {
        if (q.enemy || q.relation < -20) return Say("Get away from me.", "Not with you."); if (n >= 3) return Say("Enough for one day.", "You already asked me that."); bool hot = q.nature == Nature.Hot || q.nature == Nature.Grumpy, shy = q.nature == Nature.Shy; void Me(BodyPose.P p, float s) => Npcs.Pose(G.player, p, s); void They(BodyPose.P p, float s) { if (ped && ped.mind != null) ped.mind.Pose.Set(p, s); }
        void Cash(int m) { G.money += m; Sfx.Play(Sfx.Cash, .7f); G.hud.Toast((m < 0 ? "-$" : "+$") + Mathf.Abs(m), m < 0 ? new Color(1, .5f, .45f) : new Color(.5f, 1, .6f)); }
        switch (t)
        {
            case "five": Me(BodyPose.P.Give, .8f); They(BodyPose.P.Give, .8f); Sfx.Play(Sfx.Punch, .35f, 1.6f); Npcs.Like(q, hot ? 1 : 4); return hot ? "Fine. There." : Say("Yeah! Up high!", "Ha, nice one!", "Too slow! Just kidding.");
            case "selfie": if (shy && q.relation < 10 && Random.value < .5f) return Say("No pictures, please.", "I don't like cameras."); Fx.Light(G.PlayerPos + Vector3.up * 1.7f + G.player.transform.forward * .6f, Color.white, 14, 5, .1f); Sfx.Play(Sfx.Click, .8f, 1.5f); They(BodyPose.P.Chat, 1.2f); Npcs.Like(q, 4); return Say("Tag me in that!", "Did I blink?", "Okay, one more. No, that was good.");
            case "arm": { bool win = Random.value < (hot ? .4f : shy ? .65f : .5f); Me(BodyPose.P.Give, 1.5f); They(BodyPose.P.Give, 1.5f); Cash(win ? 50 : -50); Npcs.Like(q, win ? -1 : 4); return win ? Say("Okay, okay, you win. Ouch.", "My arm! Fine, take it.") : Say("Ha! Pay up.", "You need a gym."); }
            case "coin": { bool win = Random.value < .5f; Cash(win ? 50 : -50); Npcs.Like(q, win ? 0 : 3); return win ? Say("Heads. You win, damn.", "Lucky you.") : Say("Tails. That's mine.", "House always wins."); }
            case "rps": { int r = Random.Range(0, 3); Npcs.Like(q, 2); return r == 0 ? Say("Rock beats scissors. I win!", "Paper covers rock. Got you.") : r == 1 ? Say("You win this time.", "Scissors? How did you know?") : Say("A draw. Again?", "Same thing! Great minds."); }
            case "lunch": G.money -= 25; Sfx.Play(Sfx.Cash, .6f); G.hud.Toast("-$25", new Color(1, .5f, .45f)); Npcs.Like(q, 9, Npcs.Into(q) ? 3 : 0); They(BodyPose.P.Give, 1.1f); return Say("You're the best, I'm starving.", "Really? Thank you so much!", "I owe you one.");
            case "scary": if (shy || Random.value < .3f) { Npcs.Like(q, -2); Run(); return Say("Stop it! I'm leaving!", "Nope. Nope. Bye!"); } Npcs.Like(q, 3); return hot ? "That's the dumbest thing I ever heard." : Say("I won't sleep tonight.", "Okay, that gave me chills.");
            case "look": if (Random.value < .55f) { Npcs.Like(q, -1); int got = Random.Range(5, 40); if (Random.value < .5f) { Cash(got); return Say("Where? I don't see anything.", "What? A bird? A plane?"); } q.robs++; G.AddHeat(Npcs.Witnesses(ped) > 0 ? 3 : 0, "PICKPOCKET"); Run(); return Say("Hey, that's my wallet! Help!", "Thief!"); } return Say("Nice try.", "That's the oldest trick there is.");
            case "beg": if (q.relation > 5 && Random.value < .6f || Random.value < .25f) { Cash(Random.Range(1, 15)); They(BodyPose.P.Give, 1); return Say("Here, it's all I have.", "Get yourself something warm."); } return hot ? "Get a job." : Say("Sorry, no cash on me.", "You wear nicer shoes than me.");
            case "sign": Me(BodyPose.P.Give, 1.2f); Npcs.Like(q, 2); return q.relation > 10 ? Say("I'm framing this!", "My sister won't believe it.") : Say("Who are you again?", "Uh, sure. Thanks?");
            case "dare": if (shy) return "Absolutely not."; Places.Scream(ped, false); Npcs.Like(q, 3); return Say("AAAAH! How was that?", "WOOO! Vegas!");
            case "dance": They(BodyPose.P.Chat, 2.5f); Npcs.Like(q, hot ? -1 : 4); return hot ? "I don't dance." : Say("Watch this. Yeah!", "I've still got it.", "Okay, now you.");
        }
        return "Hm?";
    }
}
