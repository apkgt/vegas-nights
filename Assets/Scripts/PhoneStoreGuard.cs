using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// A bodyguard by the hour (of this city: eight minutes). He is one of your company like a friend: walks and rides with you and fights
// whoever attacks you. When he loses you he finds you again; when the time is up he says goodbye.
public static class StoreGuard
{
    public const int PRICE = 1200, SECONDS = 480; static Game G => Game.I; static Person q; static float left, gone, hitAt, busyAt = -99, checkT; static bool warned; static int hits;
    public static bool Active => q != null; public static string He => q != null && q.female ? "She" : "He"; public static Person Who => q; public static float Left => left; static string Clock => $"{(int)left / 60}:{(int)left % 60:00}"; public static string LeftText => left < 60 ? Mathf.CeilToInt(left) + " seconds left" : Mathf.CeilToInt(left / 60) + " minutes left";
    public static string Line => q == null ? null : $"{q.First} is {(Friends.crew.Contains(q) ? q.coming ? "on the way to you" : "with you" : "looking for you")}. {Clock} left.";
    public static void Reset() { q = null; left = gone = hitAt = 0; hits = 0; busyAt = -99; warned = false; }
    public static bool Hire(out string why)
    {
        if (q != null) { if (!Store.Pay(PRICE, "Bodyguard: " + q.First, out why)) return false; left += SECONDS; warned = false; return true; }
        why = G.busy || G.player.IsDown ? "Not right now." : Friends.date != null ? "On a date? Be serious." : Friends.crew.Count >= 3 ? "You have enough people with you." : G.money < PRICE ? $"You need ${PRICE - G.money:N0} more." : Aliens.Active ? "Nobody is paid enough for that thing in the sky." : null; if (why != null) return false;
        var p = Npcs.Roll(Random.value < .3f); p.nature = Random.value < .5f ? Nature.Chill : Nature.Proud; p.job = "bodyguard"; p.likes = 0; p.named = true; p.relation = 75; p.gun = Random.value < .5f ? Gun.Smg : Gun.Pistol; p.look.shirt = new Color(.045f, .047f, .055f); p.look.pants = new Color(.04f, .042f, .05f); p.look.shoes = new Color(.02f, .02f, .02f); p.look.sole = new Color(.03f, .03f, .03f); p.look.beard = Random.value < .4f ? .35f : 0;
        q = p; if (!Fetch(26, 75)) { q = null; why = "Nobody can get to you here. Try another street."; return false; } if (!Store.Pay(PRICE, "Bodyguard: " + p.First, out why)) { Object.Destroy(p.ped.gameObject); Friends.crew.Remove(p); q = null; return false; } Npcs.Know(p); left = SECONDS; gone = 0; hits = 0; warned = false; Store.Tell($"{p.First} is your bodyguard for the next eight minutes."); return true;
    }
    // a body out of sight, armed, one of your company
    static bool Fetch(float rmin, float rmax) { if (!Friends.Near(q, rmin, rmax)) return false; q.ped.hp = 240; q.ped.Arm(q.gun); q.ped.Holster(); q.relation = 75; Friends.Join(q); gone = 0; return true; }
    static void End(string say) { var p = q; q = null; if (p == null) return; p.relation = Mathf.Min(p.relation, 34); if (say != null && p.Alive && (p.ped.transform.position - G.PlayerPos).sqrMagnitude < 30 * 30) G.hud.Say(p.First, say); Friends.Dismiss(p, null); }
    public static void SendHome() { if (q != null) End("You sure? All right. Stay away from windows."); }
    public static void Tick(float dt)
    {
        if (q == null || !G || !G.started) return; left -= dt; if (G.busy) { busyAt = Time.time; gone = 0; return; } if (q.dead) { var n = q.First; q = null; Store.Tell($"{n} took the last one for you. The service sends flowers. You are welcome to pay for them."); return; }
        if (left <= 0) { End("That is my time. You are on your own. Try not to enjoy it."); Store.Tell("Your bodyguard has gone home."); return; } if (left < 60 && !warned) { warned = true; Store.Tell($"{q.First} leaves in a minute. You can add eight more on the phone."); }
        // shot by the one who pays: once is an accident
        if (q.Alive && q.ped.hurtByPlayer && q.ped.HurtAgo < .3f && Time.time > hitAt) { hitAt = Time.time + 2.5f; if (++hits >= 2) { End("You pay me to get shot by other people. We are done."); Store.Tell("Your bodyguard quit. You know why."); return; } }
        checkT -= dt; if (checkT > 0) return; checkT = .5f; bool with = Friends.crew.Contains(q); if (with) { q.relation = Mathf.Max(q.relation, 75); if (q.Alive && !q.ped.Down && q.ped.hp < 120 && q.ped.HurtAgo > 12) q.ped.hp += 6; gone = 0; return; }
        // you told him to go (a hospital visit does not count)
        if (q.Alive && q.ped.mind != null && q.ped.mind.job == Job.Leave && Time.time - busyAt > 25 && gone < .1f && !G.player.InCar && (q.ped.transform.position - G.PlayerPos).sqrMagnitude < 200) { End(null); Store.Tell("Your bodyguard took the hint."); return; }
        gone += .5f; if (gone < 9 || G.player.IsDown || Friends.crew.Count >= 3 || Friends.date != null || G.player.InCar && G.player.car.rb.linearVelocity.magnitude > 3) return; if (q.Alive) { if (q.ped.Down || q.ped.mind != null && q.ped.mind.job == Job.Fight) return; if ((q.ped.transform.position - G.PlayerPos).magnitude < 60 || G.NpcSees(q.ped.transform.position)) { if (q.ped.hp < 60) q.ped.hp = 120; Friends.Join(q); gone = 0; return; } Object.Destroy(q.ped.gameObject); q.ped = null; } if (!Fetch(26, 70)) gone = 5;
    }
}
