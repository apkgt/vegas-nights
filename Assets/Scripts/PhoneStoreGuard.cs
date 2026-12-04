using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Bodyguards by the hour (of this city: eight minutes), as many as you pay for: there is no limit. Up to NEAR walk and ride with you and fight
// whoever attacks you; the rest wait round the corner and step in when one falls. Whoever loses you finds you again; when the time is up they go.
public static class StoreGuard
{
    public const int PRICE = 1200, SECONDS = 480, NEAR = 30; static Game G => Game.I;
    class One { public Person q; public float left, gone, hitAt; public bool warned; public int hits; }
    class Bench { public int n; public float left; }
    static readonly List<One> team = new List<One>(); static readonly List<Bench> bench = new List<Bench>(); static readonly HashSet<Person> mine = new HashSet<Person>(); static float busyAt = -99, checkT, toldAt = -99, saidAt = -99;
    public static bool Is(Person q) => q != null && mine.Contains(q);
    public static int Waiting { get { int s = 0; foreach (var b in bench) s += b.n; return s; } }
    public static int Count => team.Count + Waiting; public static int Out => team.Count; public static bool Active => Count > 0; public static Person Who => team.Count > 0 ? team[0].q : null;
    public static string He => Count > 1 ? "They" : Who != null && Who.female ? "She" : "He";
    public static float Left { get { float m = 0; foreach (var o in team) m = Mathf.Max(m, o.left); foreach (var b in bench) m = Mathf.Max(m, b.left); return m; } }
    public static string LeftText => !Active ? "" : (Count > 1 ? $"{Count:N0} with you, " : "") + (Left < 60 ? Mathf.CeilToInt(Left) + " seconds left" : Mathf.CeilToInt(Left / 60) + " minutes left");
    public static string Line { get { if (!Active) return null; int with = 0; foreach (var o in team) if (Friends.crew.Contains(o.q) && !o.q.coming) with++; string c = $"{(int)Left / 60}:{(int)Left % 60:00}"; if (Count == 1 && Who != null) return $"{Who.First} is {(with == 1 ? "with you" : "on the way to you")}. {c} left."; int w = Waiting; return $"{Count:N0} bodyguards, {with} with you{(w > 0 ? $", {w:N0} waiting to step in" : "")}. Up to {c} left."; } }
    public static void Reset() { team.Clear(); bench.Clear(); mine.Clear(); busyAt = -99; }
    public static bool Hire(out string why) => Hire(1, out why);
    // n more of them; nobody counts how many you already have
    public static bool Hire(int n, out string why)
    {
        n = Mathf.Max(1, n); long cost = (long)PRICE * n;
        why = G.busy || G.player.IsDown ? "Not right now." : Friends.date != null ? "On a date? Be serious." : cost > int.MaxValue ? "That is more money than there is in this city." : G.money < Promo.Cash((int)cost) ? $"{n:N0} cost ${cost:N0}. You need ${cost - G.money:N0} more." : Aliens.Active ? "Nobody is paid enough for that thing in the sky." : null; if (why != null) return false;
        int now = Mathf.Min(n, Mathf.Max(0, NEAR - team.Count)), got = 0; var fresh = new List<One>();
        for (int i = 0; i < now; i++) { var o = Make(); if (!Fetch(o, 26, 75 + i * 2)) { Drop(o); break; } fresh.Add(o); team.Add(o); got++; }
        if (got == 0 && team.Count == 0) { why = "Nobody can get to you here. Try another street."; return false; }
        if (!Store.Pay((int)cost, n == 1 ? "Bodyguard: " + fresh[0].q.First : $"Bodyguards: {n:N0}", out why)) { foreach (var o in fresh) { team.Remove(o); mine.Remove(o.q); if (o.q.ped) Object.Destroy(o.q.ped.gameObject); Friends.crew.Remove(o.q); } return false; }
        int rest = n - got; if (rest > 0) bench.Add(new Bench { n = rest, left = SECONDS }); why = null;
        Store.Tell(n == 1 && got == 1 ? $"{fresh[0].q.First} is your bodyguard for the next eight minutes." : rest == 0 ? $"{n:N0} bodyguards are on their way. Eight minutes each." : got == 0 ? $"{n:N0} more bodyguards are waiting round the corner. They step in when one of yours falls." : $"{got} bodyguards are on their way and {rest:N0} more wait round the corner to step in. Eight minutes each.");
        return true;
    }
    // one from the secret monkey shop (Monkeys.cs): a monkey in a tuxedo and shades with an AK-47, paid in cash on the spot
    public static bool HireMonkey(int price, out string why, out string name)
    {
        name = null; why = G.busy || G.player.IsDown ? "Not right now." : Friends.date != null ? "On a date? Be serious." : Aliens.Active ? "Not even a monkey is paid enough for that." : G.money < price ? $"You need ${price - G.money:N0} more." : null; if (why != null) return false;
        var o = Make(true); if (!Fetch(o, 7, 20) && !Fetch(o, 20, 60)) { Drop(o); why = "No monkey can get to you here. Try another street."; return false; }
        G.money -= price; Sfx.Play(Sfx.Cash, .8f); team.Add(o); name = o.q.First; return true;
    }
    static readonly string[] MONKEYS = { "Coco Tuxedo", "Mister Bananas", "Kong Jr.", "Agent Peel", "Bubbles Banano", "Sir Swings" };
    static One Make(bool monkey = false)
    {
        var p = Npcs.Roll(!monkey && Random.value < .3f); p.nature = Random.value < .5f ? Nature.Chill : Nature.Proud; p.job = "bodyguard"; p.likes = 0; p.named = true; p.relation = 75; p.gun = Random.value < .5f ? Gun.Smg : Gun.Pistol; p.look.shirt = new Color(.045f, .047f, .055f); p.look.pants = new Color(.04f, .042f, .05f); p.look.shoes = new Color(.02f, .02f, .02f); p.look.sole = new Color(.03f, .03f, .03f); p.look.beard = Random.value < .4f ? .35f : 0;
        if (monkey) { p.model = "monkey"; p.skin = "monkey_tux"; p.shades = true; p.gun = Gun.Rifle; p.name = MONKEYS[Random.Range(0, MONKEYS.Length)]; p.job = "monkey bodyguard"; p.nature = Nature.Proud; }
        if (team.Count < 3) Npcs.Know(p); mine.Add(p); return new One { q = p, left = SECONDS };
    }
    static void Drop(One o) { mine.Remove(o.q); if (o.q.ped) Object.Destroy(o.q.ped.gameObject); Friends.crew.Remove(o.q); }
    // eight more minutes for every one of them, the ones waiting too
    public static bool Extend(out string why) { long cost = (long)PRICE * Count; why = !Active ? "Nobody to keep." : cost > int.MaxValue ? "That is more money than there is in this city." : null; if (why != null) return false; if (!Store.Pay((int)cost, $"Bodyguards: {Count:N0} x 8 minutes", out why)) return false; foreach (var o in team) { o.left += SECONDS; o.warned = false; } foreach (var b in bench) b.left += SECONDS; return true; }
    static bool Fetch(One o, float rmin, float rmax) { var q = o.q; if (!Friends.Near(q, rmin, rmax)) return false; q.ped.hp = 240; q.ped.Arm(q.gun); q.ped.Holster(); q.relation = 75; Friends.Join(q); o.gone = 0; return true; }
    static void End(One o, string say) { team.Remove(o); var p = o.q; if (p == null) return; mine.Remove(p); p.relation = Mathf.Min(p.relation, 34); if (say != null && Time.time - saidAt > 3 && p.Alive && (p.ped.transform.position - G.PlayerPos).sqrMagnitude < 30 * 30) { saidAt = Time.time; G.hud.Say(p.First, say); } Friends.Dismiss(p, null); }
    static void Tell(string s) { if (Time.time - toldAt < 6) return; toldAt = Time.time; Store.Tell(s); }
    public static void SendHome() { int n = Count; bench.Clear(); bool first = true; foreach (var o in team.ToArray()) { End(o, first ? (n > 1 ? "You heard the boss. Let's go." : "You sure? All right. Stay away from windows.") : null); first = false; } }
    public static void Tick(float dt)
    {
        if (Count == 0 || !G || !G.started) return; foreach (var o in team) o.left -= dt; for (int i = bench.Count - 1; i >= 0; i--) if ((bench[i].left -= dt) <= 0) bench.RemoveAt(i);
        if (G.busy) { busyAt = Time.time; foreach (var o in team) o.gone = 0; return; } bool check = (checkT -= dt) <= 0; if (check) checkT = .5f;
        foreach (var o in team.ToArray())
        {
            var q = o.q; if (q.dead) { team.Remove(o); mine.Remove(q); Tell(Waiting > 0 ? $"{q.First} took the last one for you. Somebody steps in." : $"{q.First} took the last one for you. The service sends flowers. You are welcome to pay for them."); continue; }
            if (o.left <= 0) { End(o, "That is my time. Try not to enjoy it."); if (Count == 0) Store.Tell("Your bodyguards have gone home."); continue; } if (o.left < 60 && !o.warned) { o.warned = true; Tell(Count > 1 ? "Your bodyguards leave in a minute. You can add eight more on the phone." : $"{q.First} leaves in a minute. You can add eight more on the phone."); }
            // shot by the one who pays: once is an accident
            if (q.Alive && q.ped.hurtByPlayer && q.ped.HurtAgo < .3f && Time.time > o.hitAt) { o.hitAt = Time.time + 2.5f; if (++o.hits >= 2) { End(o, "You pay me to get shot by other people. We are done."); Tell("A bodyguard quit. You know why."); continue; } }
            if (!check) continue; bool with = Friends.crew.Contains(q); if (with) { q.relation = Mathf.Max(q.relation, 75); if (q.Alive && !q.ped.Down && q.ped.hp < 120 && q.ped.HurtAgo > 12) q.ped.hp += 6; o.gone = 0; continue; }
            if (q.Alive && q.ped.mind != null && q.ped.mind.job == Job.Leave && Time.time - busyAt > 25 && o.gone < .1f && !G.player.InCar && (q.ped.transform.position - G.PlayerPos).sqrMagnitude < 200) { End(o, null); continue; }
            o.gone += .5f; if (o.gone < 9 || G.player.IsDown || Friends.date != null || G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 3) continue; if (q.Alive) { if (q.ped.Down || q.ped.mind != null && q.ped.mind.job == Job.Fight) continue; if ((q.ped.transform.position - G.PlayerPos).magnitude < 60 || G.NpcSees(q.ped.transform.position)) { if (q.ped.hp < 60) q.ped.hp = 120; Friends.Join(q); o.gone = 0; continue; } Object.Destroy(q.ped.gameObject); q.ped = null; } if (!Fetch(o, 26, 70)) o.gone = 5;
        }
        // one from the bench for every one who fell, quit or went home early
        if (check && bench.Count > 0 && team.Count < NEAR && !G.player.IsDown && Friends.date == null && !(G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 3))
        {
            var b = bench[0]; foreach (var x in bench) if (x.left > b.left) b = x; var o = Make(); o.left = b.left; if (Fetch(o, 26, 70)) { team.Add(o); if (--b.n <= 0) bench.Remove(b); } else Drop(o);
        }
    }
}
