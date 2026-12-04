using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// PARTY PETE: an old man in a navy hibiscus shirt, khaki shorts and a bucket hat, never without a beer. He drinks as he walks, walks like
// the sidewalk is a boat, and when the bottle is empty he throws it at whoever is closest (you too), then opens another one.
// He is an ordinary person otherwise: talk to him, have a beer with him, hear his stories, party with him. Hurt him and he is back later.
public static class PartyPete
{
    static Game G => Game.I;
    public static Ped pete; public static int thrown, hits, beers; public static bool forceNear; public static Func<Vector3?> placeHint;
    static float nextT = 25, relocT, sipT, throwT = -1, refillT, lineT, deadT, danceT, peelT; static Ped aimAt; static bool aimYou;
    public static bool On => pete && !pete.Dead;
    public static readonly Color PINK = new Color(1f, .45f, .7f);
    static readonly string[] BARK = { "WOOO! PARTY!", "Who wants a cold one?", "I'm not drunk, the street is wobbly!", "Back in '72 I partied with a bear!", "This shirt? It's a lifestyle.", "Hydration! *burp*", "Is it Friday? It's always Friday!", "My doctor says no beer. I got a new doctor!", "*hic* ...where was I going?", "I know karate! ...I forget which part." };
    static readonly string[] THROW = { "HEADS UP!", "Catch!", "RECYCLING!", "Empty! Next!", "That one's for you, buddy!", "Yeet!", "Oops! *hic*" };
    static readonly string[] STORY = {
        "1983. Me, a jet ski and a wedding I wasn't invited to. The bride still sends me a Christmas card. It says STAY AWAY.",
        "I once arm-wrestled a casino security guard for a free buffet. I lost the arm-wrestle. I won the buffet. Don't ask how.",
        "I was a roadie for a band called The Spicy Grandmas. We toured the whole state in a hot tub on wheels. Best year of my life.",
        "You see this hat? Got it off a fisherman who bet me I couldn't drink a beer upside down. I'm still a little dizzy, but I got the hat.",
        "A monkey stole my wallet once. I chased him for six blocks. Now we're best friends. He still has my wallet.",
        "I fell asleep on a float in the hotel pool and woke up in Mexico. Somehow. Had a great time. Came back on a donkey.",
        "I invented a dance called the Wobbly Walrus. Here, watch-- whoa! Okay that's the first move. The ground is the second move." };
    static readonly string[] SHIRT = { "Bought it in Honolulu in 1979. Washed it twice. Both times by accident: I fell in a pool.", "This shirt has seen things, kid. It saw a magician disappear. He's still gone.", "Every flower on this shirt is a party I survived." };

    public static void Init() { if (pete) Object.Destroy(pete.gameObject); pete = null; nextT = Random.Range(18f, 35f); thrown = hits = beers = 0; aimAt = null; throwT = -1; }
    public static void Test() { forceNear = true; nextT = 0; }
    public static bool Blip(out Vector3 at) { at = On ? pete.transform.position : Vector3.zero; return On; }
    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.started) return;
        if (Story.Running && Story.Current.who == "pete") { if (pete && !G.NpcSees(pete.transform.position)) { Object.Destroy(pete.gameObject); pete = null; nextT = 30; } return; }
        if (!pete) { nextT -= dt; if (nextT <= 0) { if (G.busy || Gfx.testing && !forceNear) nextT = 10; else Spawn(); } return; }
        var pos = pete.transform.position; float dp = Flat(G.PlayerPos - pos);
        if (pete.Dead) { deadT += dt; if (deadT > 25 && !G.NpcSees(pos) || deadT > 90) { Object.Destroy(pete.gameObject); pete = null; nextT = Random.Range(60f, 120f); } return; }
        // far away: he stumbles back into your part of town, never in sight
        relocT -= dt; if (relocT <= 0) { relocT = 4; if (dp > 300 && pete.mind == null && !G.NpcSees(pos) && Place(70, 140, out int w, out float s)) { pete.SetPath(w, s, Random.value < .5f ? 1 : -1); pete.body.Moved(); } }
        if (pete.Down || pete.st == Ped.State.Ride) return;
        Beer(dt);
        if (danceT > 0) { danceT -= dt; if (danceT <= 0 && pete.mind == null) BodyPose.On(pete.body).Set(BodyPose.P.None); }
        lineT -= dt; if (lineT <= 0 && dp < 16 && !G.hud.Talking && aimAt == null) { lineT = Random.Range(9f, 18f); Npcs.Bark(pete, BARK[Random.Range(0, BARK.Length)]); }
        peelT -= dt; if (peelT <= 0) { peelT = Random.Range(40f, 80f); if (dp < 40) EasterEggs.DropPeel(pos + pete.transform.forward * -.6f); }
    }

    static bool Place(float a, float b, out int w, out float s)
    {
        w = -1; s = 0; var hint = placeHint?.Invoke(); Vector3 pos; float yaw;
        if (hint.HasValue) pos = hint.Value; else if (!Npcs.Hidden(G.PlayerPos, a, b, out pos, out yaw)) return false;
        return World.SnapToWalk(pos, 60, out w, out s);
    }
    public static void Spawn()
    {
        float a = forceNear ? 9 : 55, b = forceNear ? 20 : 120;
        if (!Place(a, b, out int w, out float s)) { nextT = 6; return; }
        var at = World.walks[w].Eval(s, out var tan); at.y = World.CURB;
        var h = HumanBody.CreateCustom("pete", at, Quaternion.LookRotation(tan).eulerAngles.y); if (!h) { nextT = 1e9f; return; }
        var q = Npcs.Roll(false); q.name = "Party Pete"; q.named = true; q.known = true; q.age = 71; q.job = "retired party animal"; q.nature = Nature.Funny;
        pete = Ped.SpawnWalker(h, q, w, s, Random.value < .5f ? 1 : -1, .62f);
        var st = MotionStyle.Draw(false, 71); st.walk = "WalkSlow"; st.sway = 4.5f; st.hunch = 5; st.tilt = 6; st.arms = .6f; st.wide = .08f; st.pace = .8f; pete.Restyle(st); pete.speedK = h.Likes * .55f;
        pete.gameObject.AddComponent<DrunkSway>().k = 1;
        var bp = BodyPose.On(h); bp.bottle = true; bp.drinkKind = Drinks.BEER; bp.manualSip = true; bp.sipRate = 6; bp.Set(BodyPose.P.Cup);
        deadT = 0; throwT = -1; aimAt = null; sipT = 1; lineT = 3; peelT = Random.Range(20f, 50f);
        Debug.Log($"[PETE] Party Pete at {at}");
    }

    // drinks all the time; an empty bottle gets thrown at the closest person, then he opens another
    static void Beer(float dt)
    {
        var bp = BodyPose.On(pete.body); bool walker = pete.mind == null;
        if (refillT > 0) { refillT -= dt; if (refillT <= 0) { bp.bottle = true; bp.Set(BodyPose.P.Cup); beers++; } return; }
        if (throwT >= 0) { throwT += dt; if (aimAt || aimYou) { var to = aimYou ? G.PlayerPos : aimAt.transform.position; bp.at = to + Vector3.up * 1.2f; } if (throwT > .45f) Throw(bp); return; }
        if (walker && bp.Now != BodyPose.P.Cup && danceT <= 0) bp.Set(BodyPose.P.Cup);
        var b = bp.Held ? bp.Held.GetComponent<Bottle>() : null; if (!b) return;
        if (!b.Empty) { sipT -= dt; if (sipT <= 0 && !bp.Sipping) { bp.Sip(); sipT = Random.Range(.6f, 2.2f); } return; }
        if (bp.Sipping) return;
        // who gets it: you, if you are close; else the closest person
        var pp = pete.transform.position; aimYou = false; aimAt = null; float best = 13;
        if (!G.busy && !G.player.InCar && !G.player.IsDown && Flat(G.PlayerPos - pp) < 12 && Random.value < .6f) aimYou = true;
        else foreach (var q in Ped.all) { if (!q || q == pete || q.Dead || q.Down || q.st == Ped.State.Ride || !q.enabled) continue; float d = Flat(q.transform.position - pp); if (d < best && d > 1.2f) { best = d; aimAt = q; } }
        if (!aimYou && !aimAt && Flat(G.PlayerPos - pp) < 12 && !G.player.InCar) aimYou = true;
        throwT = 0; bp.Set(BodyPose.P.Point, .6f);
    }
    static void Throw(BodyPose bp)
    {
        throwT = -1; var b = bp.Held ? bp.Held.GetComponent<Bottle>() : null; bp.Drop(); bp.bottle = false; bp.Set(BodyPose.P.None); refillT = Random.Range(1.6f, 2.6f);
        if (!b) return; thrown++; var from = b.transform.position;
        Vector3 to; Transform tgt = null;
        if (aimYou) { to = G.PlayerPos + Vector3.up * 1.25f + G.player.transform.forward * G.player.Speed * .35f; }
        else if (aimAt) { to = aimAt.Center; tgt = aimAt.transform; }
        else to = pete.transform.position + pete.transform.forward * 6;
        float T = Mathf.Clamp(Vector3.Distance(from, to) / 12f, .3f, 1.1f); var d = to - from; var v = new Vector3(d.x / T, (d.y + .5f * 9.81f * T * T) / T, d.z / T);
        v += Random.insideUnitSphere * .35f; Drinks.Toss(b, v);
        var hit = b.gameObject.AddComponent<BeerHit>(); hit.you = aimYou; hit.target = aimAt; hit.by = pete;
        Npcs.Bark(pete, THROW[Random.Range(0, THROW.Length)]);
    }
    public static void Hit(bool you, Ped target)
    {
        hits++;
        if (you) { G.Hurt(4); G.hud.Toast("PARTY PETE HIT YOU WITH A BEER BOTTLE", PINK); return; }
        if (target && !target.Dead) { target.Punched(6, (target.transform.position - (pete ? pete.transform.position : target.transform.position)).normalized, false); Npcs.Bark(target, Random.value < .5f ? "OW! Pete, come ON!" : "Not again, Pete!"); }
    }

    // ------------------------------------------------------------------ talking (Talk.Start asks here first)
    public static bool Talk(Ped p)
    {
        if (!p || p != pete || p.Dead || p.Down) return false;
        Menu("Heyyy, it's my favorite person! Who are you again? Doesn't matter! Have a beer!"); return true;
    }
    static void Menu(string line)
    {
        var o = new List<(string, Action)>
        {
            ("Have a beer with Pete", () => { var bp = BodyPose.On(G.player.body); bp.drinkKind = Drinks.BEER; Drinks.GivePlayer(); Next("Atta boy! Hold C to drink! To the good life! *CLINK*"); }),
            ("Tell me a story", () => Next(STORY[Random.Range(0, STORY.Length)])),
            ("Nice shirt", () => Next(SHIRT[Random.Range(0, SHIRT.Length)])),
            ("Let's party!", () => { Party(); global::Talk.Close(); }),
            ("Stop throwing bottles at people!", () => Next(Random.value < .5f ? "Throwing? I'm RECYCLING. Aggressively." : "They're gifts! Glass gifts! At high speed!")),
            ("Bye, Pete", () => { Npcs.Bark(pete, "Stay thirsty, buddy!"); global::Talk.Close(); }),
        };
        global::Talk.Ask(pete, line, o);
    }
    static void Next(string line) { if (On) Menu(line); }
    public static void Party()
    {
        if (!On) return; danceT = 9; BodyPose.On(pete.body).Set(BodyPose.P.Dance, 9); G.hud.Big("PARTY TIME", PINK, 2.5f); Sfx.Play(Sfx.Cash, .4f);
        int n = 0; foreach (var q in Ped.all) { if (!q || q == pete || q.Dead || q.Down || !q.Free || n >= 6) continue; if ((q.transform.position - pete.transform.position).sqrMagnitude > 14 * 14) continue; BodyPose.On(q.body).Set(BodyPose.P.Dance, Random.Range(6f, 9f)); n++; }
        for (int i = 0; i < 24; i++) Fx.Glow(pete.transform.position + Vector3.up * 2.2f, Random.onUnitSphere * 4 + Vector3.up * 3, .12f, 1.2f, Color.HSVToRGB(Random.value, .8f, 1) * 3);
    }
}

// a thrown beer bottle that is meant for somebody: it hits whoever it was thrown at when it gets there
public class BeerHit : MonoBehaviour
{
    public bool you; public Ped target, by; float t;
    void FixedUpdate()
    {
        t += Time.fixedDeltaTime; if (t > 3) { Destroy(this); return; }
        var p = transform.position + transform.up * .1f; Vector3 c; var G = Game.I;
        if (you) { if (!G || !G.player) return; c = G.PlayerPos + Vector3.up * 1.1f; } else if (target && !target.Dead) c = target.Center; else { Destroy(this); return; }
        if ((p - c).sqrMagnitude > .55f * .55f) return;
        Fx.Glass(new Bounds(p, Vector3.one * .25f), Vector3.up * .3f, Vector3.zero); Sfx.At(Sfx.GlassBreak, p, .8f, Random.Range(1.1f, 1.35f), 40); Drinks.Broken++;
        PartyPete.Hit(you, target); Destroy(gameObject);
    }
}

// walks like the sidewalk is moving: the body rolls and the head lolls (on top of whatever the legs do)
[DefaultExecutionOrder(2000)]
public class DrunkSway : MonoBehaviour
{
    public float k = 1; HumanBody h; Transform spine, chest, head, hips; float seed;
    void Start() { h = GetComponent<HumanBody>(); seed = Random.value * 100; if (!h) return; hips = h.Bone("hips"); spine = h.Bone("spine"); chest = h.Bone("chest"); head = h.Bone("head"); }
    void LateUpdate()
    {
        if (!h || h.Lod > 2 || k <= 0) return; float t = Time.time + seed; var f = transform.forward; var r = transform.right;
        float roll = (Mathf.Sin(t * 1.7f) * 6 + (Mathf.PerlinNoise(t * .45f, seed) - .5f) * 14) * k, pitch = (Mathf.Sin(t * 1.1f + 1) * 3 + 4) * k;
        if (hips) hips.rotation = Quaternion.AngleAxis(roll * .35f, f) * hips.rotation;
        if (spine) spine.rotation = Quaternion.AngleAxis(roll * .4f, f) * Quaternion.AngleAxis(pitch * .5f, r) * spine.rotation;
        if (chest) chest.rotation = Quaternion.AngleAxis(roll * .3f, f) * chest.rotation;
        if (head) head.rotation = Quaternion.AngleAxis(-roll * .9f + Mathf.Sin(t * 2.3f) * 5 * k, f) * Quaternion.AngleAxis(Mathf.Sin(t * .9f) * 6 * k, r) * head.rotation;
    }
}

public partial class Ped
{
    // somebody with a model of their own who walks the sidewalks like anybody else (Party Pete, the monkeys)
    public static Ped SpawnWalker(HumanBody h, Person q, int path, float s, float dir, float pace = 1)
    {
        var pd = h.gameObject.AddComponent<Ped>(); pd.body = h; pd.Setup(); pd.speed = h.Likes * pace; pd.who = q; if (q != null) q.ped = pd; pd.SetPath(path, s, dir); return pd;
    }
    // drifts from one side of the sidewalk to the other (-1..1)
    internal void Weave(float to) { laneTo = Mathf.Clamp(to, -.95f, .95f); }
    public float speedK { get => speed; set => speed = value; }
}
