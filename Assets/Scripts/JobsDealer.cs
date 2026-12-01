using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Blackjack from the dealer's side: deal, watch the hand signs, draw to sixteen, pay what is right, and see who cheats.
public class DealerShift : CounterShift
{
    class Seat { public JobGuest g; public int bet, bet0; public readonly List<int> hand = new List<int>(); public readonly List<GameObject> cards = new List<GameObject>(); public bool bust, done, stood; public int wins; public bool Live => g != null && g.There && !g.leaving && hand.Count > 0; }
    static readonly string[] WINLINE = { "Yes! Come to mama!", "Beautiful. Here, for you.", "I knew it. I felt it in my knee." };
    static readonly string[] LOSELINE = { "Of course.", "One more. Just one.", "The cards hate me.", "That was the rent." };
    static readonly string[] BJLINE = { "Blackjack! Look at that!", "Twenty-one! Drinks are on somebody else!" };
    static readonly string[] SLOWLINE = { "Are we playing or praying?", "Any time now." };
    static readonly string[] ERRORLINE = { "Hey! I did not ask for that.", "That is not how it works.", "Call the pit boss. This one cannot count." };
    static readonly string[] CAUGHT = { "All right, all right. You have good eyes.", "It just fell out of my sleeve!" };
    static readonly string[] ACCUSED = { "Me? I have never been so insulted!", "I will own this place by Monday!" };
    static readonly string[] EXDEAL = { "Hit me. You always did. With words." };
    static readonly string[] HIDEAL = { "Look who is dealing! Be nice to me." };
    static readonly string[] STARDEAL = { "Fifty a hand. And nobody says my name." };
    static readonly string[] BOSSLINE = { "Good eye. That one is banned.", "The house owes you one." };
    readonly Seat[] seats = { new Seat(), new Seat(), new Seat() }; readonly List<int> deck = new List<int>(), own = new List<int>(); readonly List<GameObject> ownCards = new List<GameObject>(); int state, turn, dealt, mistakes, cheat = -1, cheatKind; float stepT, slowT, nextT; bool hole, reveal, accuse; bool? want; int payTurn; float showT; string msg = "";
    static int Val(int c) { int r = c % 13; return r == 0 ? 11 : r >= 10 ? 10 : r + 1; } static string Name(int c) { string[] R = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" }; return R[c % 13]; } static readonly string[] SUIT = { "♠", "♥", "♦", "♣" };
    static int Total(List<int> h) { int s = 0, a = 0; foreach (int c in h) { int v = Val(c); s += v; if (v == 11) a++; } while (s > 21 && a > 0) { s -= 10; a--; } return s; } static bool Black(List<int> h) => h.Count == 2 && Total(h) == 21;
    public override bool CanEnd => state == 0 || !On;
    public override void Begin() { Set(Place.P("post"), Place.Yaw("post"), new Vector3(-.5f, 2.05f, -.3f), new Vector3(.08f, .75f, .95f)); fov = 50; enter = "Take over the table"; }
    public override void End() { Sweep(); foreach (var s in seats) { if (s.g != null && s.g.ped && !s.g.leaving) s.g.Leave(Place); s.g = null; } base.End(); }
    public override bool Own(Ped p) { foreach (var s in seats) if (s.g != null && s.g.ped == p) return true; return false; }
    protected override void Away(float dt) => People(dt);
    void Sweep() { foreach (var s in seats) { foreach (var c in s.cards) if (c) Object.Destroy(c); s.cards.Clear(); s.hand.Clear(); s.bust = s.done = s.stood = false; } foreach (var c in ownCards) if (c) Object.Destroy(c); ownCards.Clear(); own.Clear(); reveal = false; cheat = -1; accuse = false; }
    void People(float dt)
    {
        nextT -= dt; for (int i = 0; i < 3; i++) { var s = seats[i]; if (s.g != null) { s.g.Tick(dt, Place); if (s.g.Gone || !s.g.ped || s.g.ped.Dead) { if (s.g.ped && !s.g.ped.Dead) s.g.ped.Resume(); s.g = null; } } else if (nextT <= 0 && state == 0) { nextT = Random.Range(2f, 5f); var q = Somebody(out var kind, .26f); JobGuest g = null; g = JobGuest.Come(Place, q, kind, Place.P("seat", i), Place.Yaw("seat", i), .70f, () => { string t = kind == "ex" ? Pick(EXDEAL) : kind == "friend" || kind == "partner" ? Pick(HIDEAL) : kind == "celebrity" ? Pick(STARDEAL) : null; if (t != null) g.Say(t); }); s.g = g; s.wins = 0; } }
    }
    int Draw() { if (deck.Count < 20) { deck.Clear(); for (int i = 0; i < 52; i++) deck.Add(i); for (int i = 51; i > 0; i--) { int k = Random.Range(0, i + 1); int x = deck[i]; deck[i] = deck[k]; deck[k] = x; } } int c = deck[deck.Count - 1]; deck.RemoveAt(deck.Count - 1); return c; }
    GameObject Card(int c, Vector3 at, int n, bool face)
    {
        var o = JobProps.Copy(face ? "card" : "card back", d => { d.Box("kit:PaintWhite", -.05f, .05f, 0, .002f, -.07f, .07f); if (!face) { d.Box("kit:PaintRed", -.044f, .044f, .002f, .0026f, -.064f, .064f); d.Box("kit:PaintWhite", -.02f, .02f, .0026f, .003f, -.04f, .04f); } }); var q = Quaternion.Euler(0, yaw, 0); o.transform.SetPositionAndRotation(at + q * new Vector3(n * .062f, .002f + n * .003f, -n * .012f), q); if (face) { var f = new GameObject("face").transform; f.SetParent(o.transform, false); f.localPosition = new Vector3(0, .0035f, 0); f.localRotation = Quaternion.Euler(90, 0, 0); RoomKind.Sign(f, new Vector3(-.012f, .03f, 0), .08f, .06f, Name(c), c / 13 == 1 || c / 13 == 2 ? new Color(.8f, .05f, .08f) : new Color(.06f, .06f, .08f)); RoomKind.Sign(f, new Vector3(.008f, -.028f, 0), .08f, .06f, SUIT[c / 13], c / 13 == 1 || c / 13 == 2 ? new Color(.8f, .05f, .08f) : new Color(.06f, .06f, .08f)); }
        Sfx.At(Sfx.Click, at, .35f, 1.8f, 10); var h = JobHands.On(P.body); h.Set(JobHands.P.Reach); h.a = at + Vector3.up * .06f; return o;
    }
    protected override void Work(float dt)
    {
        People(dt); if (showT > 0) showT -= dt; int n = 0; foreach (var s in seats) if (s.g != null && s.g.There && !s.g.leaving) n++; slowT += dt; if (slowT > 11) { slowT = 0; foreach (var s in seats) if (s.Live) { s.g.Say(Pick(SLOWLINE)); break; } Count(.4f, .2f); } stepT -= dt; bar = Mathf.Clamp01(1 - slowT / 11); barText = "pace"; line = "Blackjack"; sub = $"{done} rounds, {mistakes} mistakes";
        Table(); if (accuse) { Accuse(); return; }
        if (state == 0) { if (n == 0) { msg = "Waiting for players"; slowT = 0; } else { msg = "Place your bets"; if (Key3("Deal", Key.Space, new Color(.2f, .6f, .3f, .9f))) Deal(); } if (stepT <= -1) JobHands.Off(P.body); }
        else if (state == 1) { msg = "Dealing"; slowT = 0; if (stepT <= 0) DealStep(); }
        else if (state == 2) { var s = seats[turn]; if (!s.Live || s.done) { NextPlayer(); return; } if (want == null) Wish(s); msg = $"{s.g.who.First}: " + (want.Value ? "taps the table" : "waves the hand"); Buttons("Give a card", "Next player", i => Serve(i == 0)); }
        else if (state == 3) { int t = Total(own); msg = $"You have {(Lvl < 4 ? t.ToString() : "to add up your cards")}"; Buttons("Draw a card", "Stand", i => House(i == 0)); }
        else if (state == 4) Pay();
        if (state >= 2 && JobUI.Button(JobUI.W - 260, JobUI.H - 132, 220, 46, "Call the pit boss", Key.P, new Color(.7f, .25f, .2f, .8f), true, 19)) accuse = true;
    }
    bool Key3(string s, Key k, Color c) => JobUI.Button(JobUI.W / 2 - 130, JobUI.H - 150, 260, 60, s, k, c);
    void Buttons(string a, string b, Action<int> f) { if (JobUI.Button(JobUI.W / 2 - 290, JobUI.H - 150, 280, 60, a, Key.Digit1, new Color(.2f, .6f, .3f, .9f))) f(0); else if (JobUI.Button(JobUI.W / 2 + 10, JobUI.H - 150, 280, 60, b, Key.Digit2, new Color(.25f, .4f, .7f, .9f))) f(1); }
    void Table()
    {
        JobUI.Box(JobUI.W / 2 - 330, 60, 660, 56, new Color(0, 0, 0, .6f)); JobUI.Text(JobUI.W / 2 - 330, 60, 660, 56, showT > 0 ? flash : msg, 27, showT > 0 ? flashC : JobUI.GOLD, TextAnchor.MiddleCenter, false, true); for (int i = 0; i < 3; i++) { var s = seats[i]; if (s.g == null || !s.g.There || !JobUI.At(Place.P("seat", i) + Vector3.up * 1.75f, out var p)) continue; bool me = state == 2 && turn == i || state == 4 && payTurn == i; JobUI.Box(p.x - 110, p.y - 46, 220, 78, me ? new Color(.5f, .36f, .05f, .85f) : new Color(0, 0, 0, .6f)); JobUI.Text(p.x - 100, p.y - 42, 200, 26, s.g.who.First, 20, Color.white, TextAnchor.UpperLeft, false, true, false); JobUI.Text(p.x - 100, p.y - 42, 200, 26, $"${s.bet}", 20, JobUI.GREEN, TextAnchor.UpperRight, false, true); if (s.hand.Count > 0) JobUI.Text(p.x - 100, p.y - 14, 200, 40, Hand(s.hand) + (Lvl < 4 ? $"   <b>{Total(s.hand)}</b>" : ""), 22, s.bust ? JobUI.RED : Color.white, TextAnchor.UpperLeft, false, false, false); }
        if (own.Count > 0 && JobUI.At(Place.P("own") + Vector3.up * .05f, out var o)) { string h = reveal ? Hand(own) : Hand(new List<int> { own[0] }) + "  ?"; JobUI.Box(o.x - 90, o.y + 46, 180, 40, new Color(0, 0, 0, .6f)); JobUI.Text(o.x - 90, o.y + 46, 180, 40, h + (reveal && Lvl < 4 ? $"   <b>{Total(own)}</b>" : ""), 22, JobUI.GOLD, TextAnchor.MiddleCenter, false, false, false); }
    }
    static string Hand(List<int> h) { string s = ""; foreach (int c in h) s += (s == "" ? "" : " ") + (c / 13 == 1 || c / 13 == 2 ? "<color=#ff7a7a>" : "<color=#ffffff>") + Name(c) + SUIT[c / 13] + "</color>"; return s; }
    string flash = ""; Color flashC; void Flash(string s, Color c) { flash = s; flashC = c; showT = 2.2f; }
    void Deal() { Sweep(); slowT = 0; int n = 0; foreach (var s in seats) if (s.g != null && s.g.There && !s.g.leaving) { n++; s.bet = s.bet0 = (s.g.kind == "celebrity" ? 50 : 5) * Random.Range(2, 5 + Lvl * 2); } if (n == 0) return; state = 1; dealt = 0; stepT = .2f; turn = 0; if (Random.value < .2f) { for (int k = 0; k < 8 && cheat < 0; k++) { int i = Random.Range(0, 3); if (seats[i].g != null && seats[i].g.There && seats[i].g.kind == "") { cheat = i; cheatKind = Random.Range(0, 2); } } } }
    void DealStep()
    {
        while (dealt < 8) { int i = dealt % 4; dealt++; if (i < 3) { var s = seats[i]; if (s.g == null || !s.g.There || s.g.leaving) continue; int c = Draw(); if (cheat == i && cheatKind == 1 && s.hand.Count == 1) { int o = -1; foreach (var x in seats) if (x != s && x.hand.Count > 0) o = x.hand[0]; if (o >= 0) c = o; else cheat = -1; } s.cards.Add(Card(c, Place.P("cards", i), s.hand.Count, true)); s.hand.Add(c); stepT = .34f; return; } else { int c = Draw(); ownCards.Add(Card(c, Place.P("own"), own.Count, own.Count == 0)); own.Add(c); stepT = .34f; return; } }
        JobHands.Off(P.body); if (cheat >= 0 && cheatKind == 0) { var s = seats[cheat]; s.bet += s.bet0 * 2; Sfx.Play(Sfx.Click, .5f, 1.4f); } state = 2; turn = -1; NextPlayer();
    }
    void NextPlayer() { want = null; slowT = 0; while (++turn < 3) { var s = seats[turn]; if (s.Live && !s.done) { if (Black(s.hand)) { s.done = true; s.g.Say(Pick(BJLINE)); continue; } return; } } bool any = false; foreach (var s in seats) if (s.Live && !s.bust) any = true; reveal = true; if (ownCards.Count > 1 && ownCards[1]) { Object.Destroy(ownCards[1]); ownCards[1] = Card(own[1], Place.P("own"), 1, true); } state = any ? 3 : 4; payTurn = -1; if (!any) NextPay(); }
    void Wish(Seat s) { int t = Total(s.hand), up = Val(own[0]); want = t < 12 || t < 17 && (up >= 7 ? Random.value < .85f : Random.value < .12f); if (s.g.ped) { BodyPose.On(s.g.ped.body).Set(want.Value ? BodyPose.P.Give : BodyPose.P.Wave, 1.4f); Friends.Later(1.5f, () => { if (s.g != null && s.g.ped && !s.g.leaving) { var bp = BodyPose.On(s.g.ped.body); bp.seat = .70f; bp.Set(BodyPose.P.Sit, 0, null, 1); } }); } }
    void Serve(bool card)
    {
        var s = seats[turn]; bool ok = want == card; if (!ok) { Mistake(s, card ? "They did not want a card" : "They wanted a card"); if (!card) { want = null; s.done = true; NextPlayer(); return; } } else Count(1, .25f); slowT = 0; if (!card) { s.done = s.stood = true; NextPlayer(); return; } int c = Draw(); s.cards.Add(Card(c, Place.P("cards", turn), s.hand.Count, true)); s.hand.Add(c); want = null; if (Total(s.hand) > 21) { s.bust = s.done = true; s.g.Say(Pick(LOSELINE)); Flash($"{s.g.who.First} is over: {Total(s.hand)}", JobUI.RED); NextPlayer(); } else if (Total(s.hand) == 21) { s.done = true; NextPlayer(); }
    }
    void House(bool card) { int t = Total(own); bool right = card == t < 17; slowT = 0; if (!right) { Mistake(null, t < 17 ? "The house draws to sixteen" : "The house stands on seventeen"); card = t < 17; } else Count(1, .25f); if (card) { int c = Draw(); ownCards.Add(Card(c, Place.P("own"), own.Count, true)); own.Add(c); if (Total(own) > 21) { Flash($"You are over: {Total(own)}", JobUI.GREEN); state = 4; payTurn = -1; NextPay(); } } else { state = 4; payTurn = -1; NextPay(); } }
    // what the house owes this player: -1 take the bet, 0 give it back, otherwise the winnings
    int Owed(Seat s) { if (s.bust) return -1; int p = Total(s.hand), d = Total(own); bool pb = Black(s.hand), db = Black(own); if (pb && db) return 0; if (pb) return Mathf.FloorToInt(s.bet * 1.5f); if (db || d <= 21 && d > p) return -1; return d > 21 || p > d ? s.bet : 0; }
    void NextPay() { slowT = 0; while (++payTurn < 3) { var s = seats[payTurn]; if (!s.Live) continue; if (s.bust) continue; return; } EndRound(); }
    void Pay() { if (payTurn < 0 || payTurn > 2 || !seats[payTurn].Live) { NextPay(); return; } var s = seats[payTurn]; msg = $"{s.g.who.First}, bet ${s.bet}"; int half = Mathf.FloorToInt(s.bet * 1.5f); string[] o = { "Take the bet", "Give it back", $"Pay ${s.bet}", $"Pay ${half}" }; for (int i = 0; i < 4; i++) if (JobUI.Button(JobUI.W / 2 - 480 + i * 244, JobUI.H - 150, 232, 60, o[i], Key.Digit1 + i, i == 0 ? new Color(.7f, .25f, .2f, .85f) : i == 1 ? new Color(.4f, .4f, .45f, .85f) : new Color(.2f, .6f, .3f, .85f))) { PayOut(i == 0 ? -1 : i == 1 ? 0 : i == 2 ? s.bet : half); return; } }
    public void PayOut(int give)
    {
        var s = seats[payTurn]; int owe = Owed(s); bool ok = give == owe || give == s.bet && owe == s.bet; if (ok) { Count(1, .5f); if (owe > 0) { s.wins++; int tip = Random.value < .45f + Lvl * .05f ? Mathf.Max(2, Mathf.RoundToInt(owe * Random.Range(.06f, .16f))) : 0; if (tip > 0) { tips += tip; JobUI.Pop($"Tip ${tip}", JobUI.GREEN); } s.g.Say(Pick(WINLINE)); if (s.g.ped) { BodyPose.On(s.g.ped.body).Set(BodyPose.P.Cheer, 1.2f); Friends.Later(1.3f, () => { if (s.g != null && s.g.ped && !s.g.leaving) { var bp = BodyPose.On(s.g.ped.body); bp.seat = .70f; bp.Set(BodyPose.P.Sit, 0, null, 1); } }); } } else if (owe < 0) s.g.Say(Pick(LOSELINE)); Sfx.Play(Sfx.Cash, .3f, 1.4f); }
        else { Mistake(s, owe < 0 ? "The house had won" : owe == 0 ? "That was a draw" : give > owe ? "Too much" : "Not enough"); if (give > owe) fines += Mathf.Min(30, Mathf.Max(3, (give - Mathf.Max(0, owe)) / 4)); }
        NextPay();
    }
    void Mistake(Seat s, string why) { mistakes++; Count(0, .7f); Bad(why); Flash(why, JobUI.RED); if (s != null) s.g.Say(Pick(ERRORLINE)); }
    void EndRound()
    {
        if (cheat >= 0) { Count(.15f, .7f); JobUI.Pop("The camera saw somebody cheat. You did not", JobUI.RED); } state = 0; stepT = 2; Task(Quality, 15 + Lvl * 3, 0, "Round"); foreach (var s in seats) if (s.g != null && s.g.There && Random.value < .16f + (s.wins > 3 ? .3f : 0)) { var g = s.g; Release(g.who); Friends.Later(1.5f, () => g.Leave(Place)); } nextT = Random.Range(2f, 6f); Friends.Later(2.4f, () => { if (Jobs.shift == this && state == 0) Sweep(); });
    }
    void Accuse() { float x = JobUI.W / 2 - 300, y = JobUI.H - 300; JobUI.Panel(x, y, 600, 210, "WHO CHEATS?", JobUI.RED); int k = 0; for (int i = 0; i < 3; i++) if (seats[i].Live) { if (JobUI.Button(x + 24 + k * 190, y + 80, 180, 54, seats[i].g.who.First, Key.Digit1 + k, JobUI.LIGHT)) { Point(i); return; } k++; } if (JobUI.Button(x + 200, y + 150, 200, 40, "Nobody", Key.X, JobUI.LIGHT, true, 20)) accuse = false; }
    public void Point(int i)
    {
        accuse = false; var s = seats[i]; slowT = 0; if (cheat == i) { cheat = -1; Task(1, 60, 0, "Caught a cheat"); s.g.Say(Pick(CAUGHT)); if (job.person != null && job.person.Alive) Npcs.Bark(job.person.ped, Pick(BOSSLINE)); Good("You caught a cheat"); s.bust = s.done = true; var g = s.g; Friends.Later(1.2f, () => g.Leave(Place)); if (state == 2 && turn == i) NextPlayer(); else if (state == 4 && payTurn == i) NextPay(); } else { Mistake(s, "That one is honest"); s.g.Say(Pick(ACCUSED)); }
    }
    public override IEnumerator Demo(bool well)
    {
        Stand(spot, yaw); yield return null; Enter(); yield return Sec(.3f); for (int n = 0; n < 2 && Jobs.shift == this; n++)
        {
            nextT = 0; yield return Wait(() => Array.Exists(seats, s => s.g != null && s.g.There), 26); foreach (var s in seats) if (s.g != null && s.g.step == 0 && s.g.ped) { s.g.ped.mind.Place(s.g.at, s.g.yaw); s.g.step = 1; } yield return Sec(3); if (!Array.Exists(seats, s => s.g != null && s.g.There)) yield break; Deal(); yield return Wait(() => state == 2 || state == 3 || state == 4, 6); if (well && cheat >= 0) { Point(cheat); yield return Sec(.4f); } for (int guard = 0; guard < 60 && state > 1 && Jobs.shift == this; guard++) { if (state == 2) { if (turn < 3 && seats[turn].Live && !seats[turn].done) { if (want == null) Wish(seats[turn]); Serve(well ? want.Value : !want.Value); } else NextPlayer(); } else if (state == 3) House(well ? Total(own) < 17 : Total(own) >= 17); else if (state == 4 && payTurn >= 0 && payTurn < 3) { int o = Owed(seats[payTurn]); PayOut(well ? o : o > 0 ? -1 : seats[payTurn].bet); } yield return Sec(.35f); } yield return Sec(1);
        }
        Leave();
    }
}
