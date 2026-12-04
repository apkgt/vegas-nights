using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// THE MONKEY GANG: Bongo, a monkey in sunglasses who walks on two legs, and his two gang members. Talk to Bongo:
//   join the Monkey Gang (you look like a monkey from then on: fur, tail and all; you can leave again), or
//   open the secret monkey shop: the Banana Minigun, the Explosive Banana Glock, and a monkey bodyguard in a tuxedo and shades with an AK-47.
// Hurt one of them and the whole gang comes for you (and throws you out if you were in it).
public static class Monkeys
{
    static Game G => Game.I;
    public static Ped boss; public static readonly List<Ped> gang = new List<Ped>(); public static bool forceNear; public static int riots;
    public static bool Member => Save.data != null && Save.data.monkeyGang;
    public static bool Suit => Member || costume; public static bool costume;
    static float nextT = 30, relocT, barkT, deadT, riotT; static bool angry;
    public const int P_MINI = 18000, P_GLOCK = 9500, P_GUARD = 6000, P_AMMO = 400;
    public static readonly Color GOLD = new Color(1f, .85f, .2f), BROWN = new Color(.85f, .6f, .35f);
    static readonly string[] BARK = { "Ooh ooh ah ah!", "Banana check! ...still got it.", "Two legs, baby. Evolution!", "Who's got the bananas? WE got the bananas.", "Ooh! Ooh! Shiny car!", "I'm not monkeying around. Okay I am." };
    static readonly string[] FRIEND = { "Ooh ooh! Brother!", "Looking hairy, gang!", "Banana high-five!", "Monkey Gang for life!" };
    static readonly string[] NAMES = { "Coco", "Mango", "Peanut", "Kiwi", "Biscuit", "Taco" };

    public static void Init()
    {
        Clear(); nextT = Random.Range(22f, 40f); riots = 0; angry = false; costume = false;
        Bus.on -= OnBus; Bus.on += OnBus;
    }
    static void Clear() { if (boss) Object.Destroy(boss.gameObject); boss = null; foreach (var m in gang) if (m) Object.Destroy(m.gameObject); gang.Clear(); }
    public static void Test() { forceNear = true; nextT = 0; }
    public static bool Blip(out Vector3 at) { at = boss && !boss.Dead ? boss.transform.position : Vector3.zero; return boss && !boss.Dead; }
    public static bool Is(Ped p) => p && (p == boss || gang.Contains(p));
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return;
        // the costume follows the membership (also right after a saved game is read)
        var pb = G.player.body; if (pb && (pb.Worn == "monkey") != Suit) pb.Wear(Suit ? "monkey" : null);
        if (Story.Running && Story.Current.who == "bongo") { if (boss && !angry && !G.NpcSees(boss.transform.position)) { Clear(); nextT = 30; } return; }
        if (!boss) { nextT -= dt; if (nextT <= 0) { if (G.busy || Gfx.testing && !forceNear) nextT = 10; else Spawn(); } return; }
        var pos = boss.transform.position; float dp = Flat(G.PlayerPos - pos);
        if (boss.Dead) { deadT += dt; if (deadT > 30 && !G.NpcSees(pos) || deadT > 100) { Clear(); nextT = Random.Range(90f, 160f); angry = false; } return; }
        for (int i = gang.Count - 1; i >= 0; i--) if (!gang[i] || gang[i].Dead && gang[i].DeadFor > 40) { if (gang[i]) Object.Destroy(gang[i].gameObject); gang.RemoveAt(i); }
        if (angry) { riotT -= dt; if (riotT <= 0 && (dp > 120 || G.player.IsDown)) Calm(); }
        relocT -= dt; if (relocT <= 0) { relocT = 4; if (dp > 320 && !angry && boss.mind == null && !G.NpcSees(pos)) { Clear(); nextT = 2; return; } }
        barkT -= dt;
        if (barkT <= 0 && dp < 15 && !G.hud.Talking && !angry)
        {
            barkT = Random.Range(8f, 16f); var who = gang.Count > 0 && Random.value < .5f ? gang[Random.Range(0, gang.Count)] : boss;
            if (who && !who.Dead) Npcs.Bark(who, Member || costume ? FRIEND[Random.Range(0, FRIEND.Length)] : BARK[Random.Range(0, BARK.Length)], BROWN);
        }
    }

    public static void Spawn()
    {
        float a = forceNear ? 8 : 50, b = forceNear ? 18 : 120; if (!Npcs.Hidden(G.PlayerPos, a, b, out var pos, out _) || !World.SnapToWalk(pos, 60, out int w, out float s)) { nextT = 6; return; }
        float dir = Random.value < .5f ? 1 : -1; boss = Walker("Bongo", w, s, dir, true); if (!boss) { nextT = 1e9f; return; }
        for (int i = 0; i < 2; i++) { float s2 = Mathf.Clamp(s - dir * (1.6f + i * 1.4f), 0, World.walks[w].len); var m = Walker(NAMES[Random.Range(0, NAMES.Length)], w, s2, dir, false); if (m) gang.Add(m); }
        deadT = 0; angry = false; barkT = 2; Debug.Log($"[MONKEY] Bongo and {gang.Count} more at {pos}");
    }
    static Ped Walker(string name, int w, float s, float dir, bool shades)
    {
        var at = World.walks[w].Eval(s, out var tan); at.y = World.CURB; var h = HumanBody.CreateCustom("monkey", at, Quaternion.LookRotation(tan * dir).eulerAngles.y, null, shades); if (!h) return null;
        var q = Npcs.Roll(false); q.name = name; q.named = true; q.known = name == "Bongo"; q.job = name == "Bongo" ? "boss of the Monkey Gang" : "Monkey Gang"; q.nature = Nature.Funny; q.gun = name == "Bongo" ? Gun.BananaGlock : Gun.Pistol;
        var p = Ped.SpawnWalker(h, q, w, s, dir, .95f); var st = MotionStyle.Draw(false, 30, 1); st.arms = 1.5f; st.hunch = 9; st.wide = .1f; st.sway = 2; p.Restyle(st); return p;
    }

    // ------------------------------------------------------------------ hurt one, fight them all
    static void OnBus(string e, object a)
    {
        if (e != "ped.hurt" || !(a is Ped p) || !Is(p) || !p.hurtByPlayer || angry) return;
        angry = true; riotT = 40; riots++;
        foreach (var m in All()) { if (!m || m.Dead) continue; m.foe = true; var g = m == boss ? Gun.BananaGlock : Gun.Pistol; if (m.gun != g) m.Arm(g); var mind = m.Lead(); mind.Fight(null, true); }
        if (Member) { Save.data.monkeyGang = false; G.hud.Big("KICKED OUT OF THE MONKEY GANG", new Color(1, .3f, .2f), 3); }
        else G.hud.Toast("THE MONKEY GANG IS COMING FOR YOU", new Color(1, .3f, .2f));
        Npcs.Bark(boss, "OOH OOH! GET 'EM!", new Color(1, .3f, .2f));
    }
    static IEnumerable<Ped> All() { if (boss) yield return boss; foreach (var m in gang) if (m) yield return m; }
    static void Calm() { angry = false; foreach (var m in All()) if (m && !m.Dead) { m.foe = false; if (m.mind != null && m.mind.job == Job.Fight) m.mind.Set(Job.Leave); } }

    // ------------------------------------------------------------------ talking (Talk.Start asks here first)
    public static bool Talk(Ped p)
    {
        if (!Is(p) || p.Dead || p.Down || angry) return false;
        if (p != boss) { Npcs.Bark(p, Member || costume ? "Ooh ooh! Brother! Talk to Bongo, he runs the shop." : "Ooh. Talk to Bongo. He's the boss. The one with the shades.", BROWN); return true; }
        Menu(Member ? "OOH OOH! My brother! What can Bongo do for you?" : "Ooh ooh ah ah! Two legs, nice shoes... you got potential, human."); return true;
    }
    static void Menu(string line)
    {
        var o = new List<(string, Action)>();
        if (!Member) o.Add(("Join the Monkey Gang", Join)); else o.Add(("Leave the Monkey Gang", Leave));
        o.Add(("Open the secret monkey shop", () => Shop("*looks left, looks right, opens a trench coat full of bananas* Welcome to the secret monkey shop.")));
        o.Add(("What is the Monkey Gang?", () => Menu("We walk on two legs, we eat bananas, and we run this town. Mostly the banana part.")));
        o.Add(("See you, Bongo", () => { Npcs.Bark(boss, "Stay bananas!", BROWN); global::Talk.Close(); }));
        global::Talk.Ask(boss, line, o);
    }
    static void Join()
    {
        global::Talk.Ask(boss, "To join, you gotta LOOK like a monkey. Fur, tail, the whole thing. You can quit any time. Deal?", new List<(string, Action)>
        {
            ("Deal! Make me a monkey", () =>
            {
                Save.data.monkeyGang = true; G.player.body.Wear("monkey"); G.hud.Big("WELCOME TO THE MONKEY GANG", GOLD, 3.5f); G.hud.Toast("YOU ARE A MONKEY NOW  -  25% OFF IN THE MONKEY SHOP", GOLD);
                for (int i = 0; i < 30; i++) Fx.Glow(G.PlayerPos + Vector3.up * 2, Random.onUnitSphere * 4 + Vector3.up * 2, .1f, 1.3f, GOLD * 3);
                foreach (var m in gang) if (m && !m.Dead) BodyPose.On(m.body).Set(BodyPose.P.Cheer, 3);
                Menu("OOH OOH AH AH! Look at you! Beautiful! Gang members get 25% off in the shop.");
            }),
            ("Not yet", () => Menu("The jungle can wait, my friend.")),
        });
    }
    static void Leave() { Save.data.monkeyGang = false; costume = false; G.player.body.Wear(null); G.hud.Toast("YOU LEFT THE MONKEY GANG"); Menu("Ooh... okay. The door is always open. It's a banana door."); }

    static int Price(int p) => Member || Save.data.done.Contains("war") ? p * 3 / 4 : p;
    static void Shop(string line)
    {
        var o = new List<(string, Action)>
        {
            ($"Banana Minigun  ${Price(P_MINI):N0}", () => BuyGun(Gun.BananaMinigun)),
            ($"Explosive Banana Glock  ${Price(P_GLOCK):N0}", () => BuyGun(Gun.BananaGlock)),
            ($"Monkey bodyguard: tuxedo, shades, AK-47  ${Price(P_GUARD):N0}", BuyGuard),
            ($"Banana ammo  ${Price(P_AMMO):N0}", BuyAmmo),
            ("Back", () => Menu("Anything else, friend?")),
        };
        global::Talk.Ask(boss, line, o);
    }
    static bool Pay(int price)
    {
        if (G.money < price) { Shop($"Ooh... you need ${price - G.money:N0} more. No credit. Monkeys don't trust banks."); return false; }
        G.money -= price; Sfx.Play(Sfx.Cash, .8f); return true;
    }
    static void BuyGun(Gun g)
    {
        if (!Pay(Price(g == Gun.BananaMinigun ? P_MINI : P_GLOCK))) return; Arsenal.Give(g, Arsenal.First(g)); G.player.Select(g);
        Shop(g == Gun.BananaMinigun ? "Six bananas, forty a second. Peel responsibly." : "Every banana goes BOOM. Do NOT eat the ammo.");
    }
    static void BuyAmmo()
    {
        bool m = Arsenal.Owned(Gun.BananaMinigun), gl = Arsenal.Owned(Gun.BananaGlock); if (!m && !gl) { Shop("You need a banana gun first, genius."); return; }
        if (!Pay(Price(P_AMMO))) return; if (m) Arsenal.Give(Gun.BananaMinigun, 480); if (gl) Arsenal.Give(Gun.BananaGlock, 36); Shop("Fresh bananas. Locked and loaded.");
    }
    static void BuyGuard()
    {
        int price = Price(P_GUARD); if (G.money < price) { Shop($"Ooh... you need ${price - G.money:N0} more."); return; }
        if (!StoreGuard.HireMonkey(price, out string why, out string name)) { Shop("Ooh... " + why); return; }
        Shop($"Meet {name}. Tuxedo, shades, AK-47. Doesn't talk much. Shoots a LOT. Eight minutes, then he goes home for bananas.");
    }
}
