using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Easter eggs and funny moments in free roam:
//   twelve golden bananas hidden on the sidewalks (a reward each, a big one for all twelve),
//   banana peels that whoever steps on slips on (Pete and the monkeys drop them),
//   cheat codes typed on the keyboard: BANANAS, PARTYTIME, MONKEYMODE, WOOFWOOF, BEERRAIN, MOONJUMP,
//   and every few minutes something silly happens near you: a flash mob, a beer shower, a wheelie, a conga line.
public static class EasterEggs
{
    static Game G => Game.I;
    public const int GOLDEN = 12; public static readonly Color GOLD = new Color(1f, .82f, .2f);
    static readonly List<(GameObject go, float t)> peels = new List<(GameObject, float)>(); static readonly Dictionary<int, GameObject> golds = new Dictionary<int, GameObject>();
    static Vector3[] goldAt; static float scanT, funT = 200, rainT, jumpT, slipT; static string typed = ""; public static int slips, codes, funs; public static string lastFun, lastCode;
    static readonly string[] CODES = { "BANANAS", "PARTYTIME", "MONKEYMODE", "WOOFWOOF", "BEERRAIN", "MOONJUMP", "CHOPPER", "JETSET" };

    public static void Init()
    {
        foreach (var (go, _) in peels) if (go) Object.Destroy(go); peels.Clear(); foreach (var g in golds.Values) if (g) Object.Destroy(g); golds.Clear();
        goldAt = null; funT = Random.Range(180f, 300f); rainT = jumpT = 0; if (Oddities.moonJump > 0) Oddities.MoonJump(0); typed = ""; slips = codes = funs = 0;
    }
    public static int Found => Save.data != null ? Save.data.golden.Count : 0;
    public static Vector3 GoldAt(int i) { Places(); return goldAt != null && i < goldAt.Length ? goldAt[i] : Vector3.zero; }
    static void Places()
    {
        if (goldAt != null || World.walks.Count == 0) return; var rng = new System.Random(7177); goldAt = new Vector3[GOLDEN];
        for (int i = 0; i < GOLDEN; i++) { var w = World.walks[rng.Next(World.walks.Count)]; var p = w.Eval((float)rng.NextDouble() * w.len, out _); p.y = World.CURB + .45f; goldAt[i] = p; }
    }

    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return; Places(); var pp = G.PlayerPos;
        Codes(); Peels(dt, pp); Golden(dt, pp);
        if (rainT > 0) { rainT -= dt; if (Random.value < dt * 9) RainOne(pp); }
        if (jumpT > 0) { jumpT -= dt; if (jumpT <= 0) Oddities.MoonJump(0); }
        funT -= dt; if (funT <= 0) { funT = Random.Range(220f, 380f); if (!G.busy && !Story.Running && !G.player.InCar) Fun(Random.Range(0, 4)); }
    }

    // ------------------------------------------------------------------ banana peels
    public static void DropPeel(Vector3 at)
    {
        if (peels.Count >= 10) { var (o, _) = peels[0]; if (o) Object.Destroy(o); peels.RemoveAt(0); }
        if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var h, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) at = h.point; peels.Add((Bananas.Peel(at + Vector3.up * .01f, Random.Range(0, 360f)), Time.time));
    }
    static void Peels(float dt, Vector3 pp)
    {
        slipT -= dt;
        for (int i = peels.Count - 1; i >= 0; i--)
        {
            var (go, t) = peels[i]; if (!go || Time.time - t > 150) { if (go) Object.Destroy(go); peels.RemoveAt(i); continue; } var p = go.transform.position;
            if (slipT <= 0 && !G.player.InCar && !G.player.IsDown && G.player.Speed > 1.2f && Flat(pp - p) < .5f && Mathf.Abs(pp.y - p.y) < 1)
            {
                slipT = 2; slips++; G.player.Collapse(G.player.transform.forward * 3.2f + Vector3.up * 3.4f, false); G.hud.Toast("YOU SLIPPED ON A BANANA PEEL", GOLD); Egg("peel"); Object.Destroy(go); peels.RemoveAt(i); continue;
            }
            foreach (var q in Ped.all) { if (!q || q.Dead || q.Down || q.st != Ped.State.Walk || Flat(q.transform.position - p) > .45f) continue; q.Knock(q.transform.forward * 2.5f + Vector3.up * 2.6f, Random.insideUnitSphere * 3); slips++; Object.Destroy(go); peels.RemoveAt(i); break; }
        }
    }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    // ------------------------------------------------------------------ golden bananas
    static void Golden(float dt, Vector3 pp)
    {
        if (goldAt == null) return; scanT -= dt;
        if (scanT <= 0)
        {
            scanT = 1;
            for (int i = 0; i < GOLDEN; i++)
            {
                bool got = Save.data.golden.Contains(i), near = !got && (goldAt[i] - pp).sqrMagnitude < 160 * 160; golds.TryGetValue(i, out var go);
                if (near && !go) { go = new GameObject("golden banana " + i); go.transform.position = goldAt[i]; var b = Bananas.Banana(go.transform, Vector3.zero, Quaternion.Euler(0, 0, 30), .45f); foreach (var r in b.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = GoldMat(); var l = go.AddComponent<Light>(); l.color = GOLD; l.range = 4; l.intensity = 2.5f; golds[i] = go; }
                else if (!near && go) { Object.Destroy(go); golds.Remove(i); }
            }
        }
        foreach (var kv in golds)
        {
            var go = kv.Value; if (!go) continue; go.transform.rotation = Quaternion.Euler(0, Time.time * 90, 0); go.transform.position = goldAt[kv.Key] + Vector3.up * Mathf.Sin(Time.time * 2 + kv.Key) * .12f;
            if ((pp + Vector3.up * .9f - go.transform.position).sqrMagnitude < 1.7f * 1.7f && !G.player.InCar) { Take(kv.Key); break; }
        }
    }
    static Material goldM; static Material GoldMat() => goldM ? goldM : goldM = Mats.Emissive(new Color(1f, .78f, .2f), new Color(1.6f, 1.1f, .2f), .9f, 1);
    public static void Take(int i)
    {
        if (Save.data.golden.Contains(i)) return; Save.data.golden.Add(i); if (golds.TryGetValue(i, out var go)) { if (go) { for (int k = 0; k < 24; k++) Fx.Glow(go.transform.position, Random.onUnitSphere * 3, .1f, 1, GOLD * 3); Object.Destroy(go); } golds.Remove(i); }
        int n = Found; G.money += 2500; Sfx.Play(Sfx.Jackpot ? Sfx.Jackpot : Sfx.Cash, .7f);
        if (n >= GOLDEN) { G.money += 75000; G.hud.Big("ALL 12 GOLDEN BANANAS!", GOLD, 4.5f); G.hud.Toast("+$75,000  AND A GOLDEN BANANA MINIGUN", GOLD); Arsenal.Give(Gun.BananaMinigun, 960); Egg("golden.all"); }
        else { G.hud.Big($"GOLDEN BANANA  {n}/{GOLDEN}", GOLD, 2.5f); G.hud.Toast("+$2,500", GOLD); }
    }

    // ------------------------------------------------------------------ cheat codes (typed anywhere in free roam)
    static void Codes()
    {
        var kb = Keyboard.current; if (kb == null || G.menu || G.hud.Talking || Phone.IsOpen || Online.Typing) return;
        for (var k = Key.A; k <= Key.Z; k++) if (kb[k].wasPressedThisFrame) { typed += (char)('A' + (k - Key.A)); if (typed.Length > 12) typed = typed.Substring(typed.Length - 12); foreach (var c in CODES) if (typed.EndsWith(c)) { typed = ""; Cheat(c); return; } }
    }
    public static void Cheat(string c)
    {
        codes++; lastCode = c; Egg("code." + c); var pp = G.PlayerPos;
        switch (c)
        {
            case "BANANAS": Arsenal.Give(Gun.BananaMinigun, 480); Arsenal.Give(Gun.BananaGlock, 36); G.hud.Big("BANANA POWER", GOLD, 2.5f); break;
            case "PARTYTIME": if (!PartyPete.On) { PartyPete.forceNear = true; PartyPete.Spawn(); PartyPete.forceNear = false; } PartyPete.Party(); break;
            case "MONKEYMODE": Monkeys.costume = !Monkeys.costume; G.hud.Big(Monkeys.Suit ? "MONKEY MODE" : "HUMAN AGAIN", Monkeys.Suit ? Monkeys.BROWN : Color.white, 2.5f); break;
            case "WOOFWOOF": DogBiker.forceNear = true; if (!DogBiker.On) DogBiker.Spawn(); else DogBiker.Place(14, 40, false); DogBiker.forceNear = false; DogBiker.Wheelie(); G.hud.Big("WOOF WOOF", DogBiker.TAN, 2.5f); break;
            case "BEERRAIN": rainT = 10; G.hud.Big("IT'S RAINING BEER", PartyPete.PINK, 2.5f); break;
            case "CHOPPER": if (Flight.SpawnNear(Flight.Kind.Heli)) G.hud.Big("CHOPPER", new Color(.6f, .85f, 1f), 2.5f); break;
            case "JETSET": G.hud.Big("NICE TRY", new Color(.6f, .85f, 1f), 2f); G.hud.Toast("FIGHTER JETS ARE SOLD AT EASYGONE (PHONE)  -  $150,000,000", new Color(1f, .71f, .28f)); break;
            case "MOONJUMP": jumpT = 30; Oddities.MoonJump(30); G.hud.Big("MOON JUMP", new Color(.7f, .8f, 1), 2.5f); break;
        }
        Sfx.Play(Sfx.Chime ? Sfx.Chime : Sfx.Cash, .6f); Debug.Log("[EGG] code " + c);
    }
    static void RainOne(Vector3 pp)
    {
        var at = pp + new Vector3(Random.Range(-9f, 9f), 14, Random.Range(-9f, 9f)); var b = Drinks.Make(Drinks.BEER); b.transform.position = at; b.transform.rotation = Random.rotation; Drinks.Toss(b, Vector3.down * 4 + Random.insideUnitSphere);
    }

    // ------------------------------------------------------------------ something silly, every few minutes
    public static void Fun(int k)
    {
        funs++; var pp = G.PlayerPos;
        switch (k)
        {
            case 0: lastFun = "flash mob"; if (!PartyPete.On) { PartyPete.forceNear = true; PartyPete.Spawn(); PartyPete.forceNear = false; } PartyPete.Party(); G.hud.Toast("PARTY PETE STARTED A FLASH MOB", PartyPete.PINK); break;
            case 1: lastFun = "beer shower"; rainT = 7; G.hud.Toast("A BEER TRUCK HIT A BUMP SOMEWHERE ABOVE YOU", PartyPete.PINK); break;
            case 2: lastFun = "wheelie"; DogBiker.forceNear = true; if (!DogBiker.On) DogBiker.Spawn(); else DogBiker.Place(14, 40, false); DogBiker.forceNear = false; DogBiker.Wheelie(); G.hud.Toast("LOOK! A DOG IS DOING A WHEELIE", DogBiker.TAN); break;
            default:
                lastFun = "conga"; int n = 0; foreach (var q in Ped.all) { if (!q || !q.Free || (q.transform.position - pp).sqrMagnitude > 25 * 25 || n >= 8) continue; BodyPose.On(q.body).Set(BodyPose.P.Dance, Random.Range(7f, 10f)); n++; }
                G.hud.Toast(n > 0 ? "CONGA! EVERYBODY DANCE!" : "CONGA! ...nobody came.", GOLD); break;
        }
        Debug.Log("[EGG] fun " + lastFun);
    }
    public static void Rain(float t) { rainT = Mathf.Max(rainT, t); }
    public static void Egg(string id) { if (Save.data != null && !Save.data.eggs.Contains(id)) Save.data.eggs.Add(id); }
}
