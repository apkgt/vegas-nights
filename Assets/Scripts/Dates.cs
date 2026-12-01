using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Dates with a scene of their own: dinner, a show, the shooting range, the hills outside town, the big wheel, the fountains, and one more
// bet at the casino. Table, stage and targets are put up for the evening and cleared away afterwards.
public partial class Date
{
    public static readonly (string kind, string label)[] KINDS = { ("dinner", "Dinner for two ($80)"), ("show", "A show at the casino ($60)"), ("casino", "Let's gamble together"), ("fountain", "Watch the fountains"), ("wheel", "The big wheel ($30)"), ("lake", "A walk by the lake"), ("hills", "A drive out of town"), ("range", "The shooting range ($40)"), ("market", "Something to eat at the market"), ("drive", "A drive around town") };
    public static float jetShift;      // Game.UpdateFountains adds this to the clock, so the fountains start for you
    static bool IsStaged(string k) => k == "dinner" || k == "show" || k == "range" || k == "wheel" || k == "fountain"; bool Staged => IsStaged(kind); bool ByCar => kind == "drive" || kind == "hills"; public bool Scene { get; private set; } Vector3 view; bool doubled, doubling, gone;
    // what kind of answer they like best, second and least: romantic, honest, funny
    public static string Taste(Person q) => q.nature == Nature.Romantic ? "RHF" : q.nature == Nature.Friendly ? "HRF" : q.nature == Nature.Shy ? "RHF" : q.nature == Nature.Proud ? "RFH" : q.nature == Nature.Hot ? "FRH" : q.nature == Nature.Funny ? "FHR" : q.nature == Nature.Grumpy ? "HFR" : "FHR";
    public static bool Favourite(Person q, string kind)
    {
        string s; switch (q.nature) { case Nature.Friendly: s = "market dinner show"; break; case Nature.Shy: s = "lake wheel fountain"; break; case Nature.Proud: s = "dinner show"; break; case Nature.Hot: s = "range casino drive"; break; case Nature.Funny: s = "show casino wheel"; break; case Nature.Romantic: s = "fountain wheel hills lake dinner"; break; case Nature.Grumpy: s = "market range hills"; break; default: s = "drive hills lake"; break; } return s.Contains(kind);
    }
    public static bool Offered(string kind) => kind == "wheel" ? World.ferris : kind == "fountain" ? World.jets.Count > 0 : kind != "range" || World.stores.Exists(s => s.kind == StoreKind.Guns);
    static Vector3 Jets { get { var c = Vector3.zero; foreach (var j in World.jets) c += j.position; return World.jets.Count > 0 ? c / World.jets.Count : c; } } static bool Playing { get { foreach (var j in World.jets) if (j && j.gameObject.activeSelf) return true; return false; } }
    static bool PlaceMore(string kind, out Vector3 at, out string name)
    {
        var pp = Game.I.PlayerPos; at = pp; name = ""; if (!Offered(kind)) return false; if (kind == "wheel") { var b = World.ferris.position; b.y = 0; name = "the big wheel"; if (!World.SnapToWalk(b, 220, out int w, out float s)) return false; at = World.walks[w].Eval(s, out _); at.y = World.CURB; return true; }
        if (kind == "fountain")
        {
            // the shore closest to the jets that people can walk to (round the lake it may be 400 m to the next sidewalk)
            var c = Jets; c.y = 0; name = "the fountains"; float best = 150; bool any = false; foreach (var p in World.LakeShore(c, 4.5f, 300, 4)) { float d = Flat(p - c).magnitude; if (d > best || !Aliens.Ground(p, 0, out var g) || g.y > 1.5f || World.Lake(g) || World.OnRoad(g.x, g.z) || !Walkable(g) || Physics.Linecast(g + Vector3.up * 1.6f, c + Vector3.up * 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; best = d; at = g; any = true; }
            return any || Place("lake", out at, out _);
        }
        var st = Nearest(kind == "range" ? StoreKind.Guns : StoreKind.Casino, 10); if (st == null) return false; at = Meeting(st); name = Talk.Title(st.name); return true;
    }
    // from the next sidewalk to here the ground is open: no wall, no water
    static bool Walkable(Vector3 g) { if (!World.SnapToWalk(g, 48, out int w, out float s)) return false; var k = World.walks[w].Eval(s, out _); k.y = World.CURB; return World.OpenWay(k, g); }
    // the nearest store of a kind; one without a sidewalk (a back yard), or a gun store without room to shoot, only if the next is far away
    static StoreSpot Nearest(StoreKind k, float least)
    {
        var pp = Game.I.PlayerPos; var l = new List<(float d, StoreSpot s)>(); foreach (var s in World.stores) if (s.kind == k) { float d = Flat(s.pos - pp).magnitude; if (d > least && d < 6000) l.Add((d, s)); } l.Sort((x, y) => x.d.CompareTo(y.d)); StoreSpot best = null; float bc = 1e9f;
        for (int i = 0; i < l.Count && i < 8 && l[i].d < bc; i++) { float c = l[i].d + (World.SnapToWalk(l[i].s.pos, 40, out _, out _) ? 0 : 900) + (k == StoreKind.Guns && Lane(l[i].s, out _, out _) < 5 ? 600 : 0); if (c < bc) { bc = c; best = l[i].s; } } return best;
    }
    // which way a store faces
    static Vector3 Facing(StoreSpot s) { var p = Robbery.PlaceOf(s); if (p != null && p.room != null) return Flat(p.room.Out).normalized; if (World.NearestWall(s.pos, 12, 2.5f, out _, out var n, out _)) return Flat(n).normalized; return -World.FromRoad(s.pos); }
    // where to meet in front of it: a few steps along the sidewalk, or on open ground before the door, never in the doorway itself
    static Vector3 Meeting(StoreSpot s)
    {
        if (World.SnapToWalk(s.pos, 40, out int w, out float k)) { var W = World.walks[w]; foreach (float off in new[] { 6f, -6f, 4f, -4f, 9f, -9f, 0f }) { if (k + off < 0 || k + off > W.len) continue; var q = W.Eval(k + off, out _); if (World.Floor(q, World.CURB, 1.4f, out var f) && !World.Built(f)) return f; } var z = W.Eval(k, out _); z.y = World.CURB; return z; }
        var n = Facing(s); var r = new Vector3(n.z, 0, -n.x); foreach (float away in new[] { 4f, 3f, 5.5f, 7f, 2.2f }) foreach (float x in new[] { 2.2f, -2.2f, 3.6f, -3.6f, 0f }) if (World.Floor(s.pos + n * away + r * x, s.pos.y, 1.4f, out var g) && Mathf.Abs(g.y - s.pos.y) < .8f && World.OpenWay(g, s.pos + n * 1.2f)) return g; return s.pos + n * 1.5f;
    }
    // room to shoot in front of a gun store, along the house front: how far, which way it faces, which way to shoot
    static float Lane(StoreSpot st, out Vector3 n, out Vector3 a)
    {
        n = Facing(st); a = new Vector3(n.z, 0, -n.x); var o = st.pos + n * .9f + Vector3.up * 1.2f; float Far(Vector3 v) => Physics.Raycast(o, v, out var h, 13, Game.GroundMask | 1 << Game.LProp, QueryTriggerInteraction.Ignore) ? h.distance : 13; float p = Far(a), m = Far(-a); if (m > p) { a = -a; p = m; } return p;
    }
    // the end of a road on the edge of town, with the whole valley in front of you
    static bool Viewpoint(Vector3 from, out Vector3 v)
    {
        v = from; float best = 1e9f; foreach (var e in World.edges) { if (!e.traffic || e.cls > 5) continue; var p = e.pb; float ox = Mathf.Abs(p.x) - World.BX, oz = Mathf.Abs(p.z) - World.BZ; if (Mathf.Max(ox, oz) < -45) continue; var o = ox > oz ? new Vector3(Mathf.Sign(p.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(p.z)); var q = new Vector3(p.x, 0, p.z) + o * (60 - Mathf.Max(ox, oz)); float d = Flat(q - from).magnitude; if (d < 350 || d >= best) continue; if (!Physics.Raycast(new Vector3(q.x, 220, q.z), Vector3.down, out var h, 400, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.normal.y < .8f) continue; best = d; v = h.point; } return best < 1e8f;
    }

    // ------------------------------------------------------------------ how a staged date runs
    Love.Flag ok; GameObject set; int picked; readonly List<Ped> extras = new List<Ped>(); Vector3 back; float backYaw;
    static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    // some free, level ground close by, as wide as the scene needs
    static void Room(Vector3 around, float half, out Vector3 c, out float yaw)
    {
        yaw = World.SnapToWalk(around, 30, out int w, out float s) && World.walks[w].Eval(s, out var tan) != default ? Yaw(tan) : 0; c = around; for (int i = 0; i < 110; i++)
        {
            var p = around + Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (Mathf.Sqrt(i) * 1.5f); if (!Aliens.Ground(p, Mathf.Max(0, around.y), out var g) || Mathf.Abs(g.y - around.y) > .5f || World.OnRoad(g.x, g.z)) continue; var rot = Quaternion.Euler(0, yaw, 0); if (Physics.CheckBox(g + Vector3.up * 1.3f, new Vector3(half, .95f, half), rot, Game.GroundMask | 1 << Game.LProp | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) continue; bool good = true;
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) { var k = g + rot * new Vector3(x * half, 0, z * half); if (!Physics.Raycast(k + Vector3.up * 1.2f, Vector3.down, out var h, 2, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(h.point.y - g.y) > .16f || World.OnRoad(k.x, k.z) || World.Lake(k)) good = false; } foreach (var st in World.stores) if (Flat(st.pos - g).magnitude < st.radius + half) good = false; if (good) { c = g; return; }
        }
    }
    // passers-by are elsewhere when the lights come on
    static void Clear(Vector3 c, float r) { foreach (var p in Ped.all.ToArray()) if (p && p.Free && Flat(p.transform.position - c).magnitude < r) { if (World.RandomWalkNear(c, 45, 130, out int w, out float s)) p.SetPath(w, s, UnityEngine.Random.value < .5f ? 1 : -1); } }
    IEnumerator Dark(float to, float sec = .55f) { G.hud.NpcFade(to, sec); for (float u = 0; u < sec + .12f; u += Time.deltaTime) { Love.Pulse(); G.player.Hold(.4f); yield return null; } }
    void Watch(Action<float> cam, float u) { if (Over) ok.on = false; cam?.Invoke(u); }
    IEnumerator Wait(float s, Action<float> cam) { yield return Love.Beat(P, s, ok, u => Watch(cam, u)); }
    IEnumerator Speak(string who, string line, Action<float> cam) { yield return Love.Say(P, who, line, ok, u => Watch(cam, Mathf.Clamp01(u / 4))); }
    IEnumerator They(string key, Action<float> cam) { yield return Speak(q.First, Lines.Get(key, q), cam); }
    // they ask, you choose
    IEnumerator Ask(string key, Action<float> cam, params string[] labels)
    {
        picked = -1; var l = new List<(string, Action)>(); for (int i = 0; i < labels.Length; i++) { int k = i; l.Add((labels[i], () => picked = k)); } G.hud.Talk(q.name, Lines.Get(key, q), l, () => { if (picked < 0) picked = labels.Length - 1; }); for (float u = 0; ok.on && picked < 0; u += Time.deltaTime) { Love.Pulse(); if (!Love.Fine(P)) { ok.on = false; break; } G.player.Hold(.4f); P.body.Locomote(0); Watch(cam, Mathf.Clamp01(u / 6)); yield return null; } if (!ok.on && G.hud.Talking) G.hud.EndTalk();
    }
    // R romantic, H honest, F funny: how they take it
    IEnumerator Answer(char tag, Action<float> cam) { int r = Rate(tag); score += r == 0 ? 4 : r == 1 ? 2 : -2; yield return They(r == 0 ? "date.a.great" : r == 1 ? "date.a.ok" : "date.a.bad", cam); }
    IEnumerator Stage(Func<IEnumerator> play)
    {
        Scene = true; ok = new Love.Flag { on = true }; Love.Begin(P); back = G.player.transform.position; backYaw = G.player.transform.eulerAngles.y; yield return Dark(1); if (Over || !Love.Fine(P)) ok.on = false; if (ok.on) yield return play(); yield return Dark(1, .4f);
        // everything as it was (unless a new game has begun meanwhile)
        var p = q.ped; if (!gone && !G.busy && !G.player.IsDown && !G.player.InCar) { G.player.Teleport(back, backYaw); if (p && !p.Dead && !p.Down) { p.transform.position = back + Quaternion.Euler(0, backYaw, 0) * Vector3.right * 1.1f; p.body.Locomote(0); } } G.player.armed.aiming = false; if (G.player.armed.Held != G.player.gun) G.player.armed.Equip(G.player.gun); if (p) p.Holster(); foreach (var x in extras) if (x) Object.Destroy(x.gameObject); extras.Clear(); if (set) Object.Destroy(set); Love.End(p); G.hud.NpcFade(0, .7f); Scene = false; if (Over) yield break; if (!ok.on && G.hurtFlash > .2f) { Friends.Line(p, "date.danger", true); Finish(false, true); yield break; } Next();
    }
    // the scene broke off: back to the ground, everything cleared away
    public void Rescue() { Scene = false; if (!G.busy && !G.player.InCar && !G.player.IsDown) G.player.Teleport(back, backYaw); foreach (var x in extras) if (x) Object.Destroy(x.gameObject); extras.Clear(); if (set) Object.Destroy(set); if (ok != null) ok.on = false; Finish(false, true); }
    void Put(Vector3 you, float yaw, Vector3 them, float yaw2) { G.player.Teleport(you, yaw); P.transform.SetPositionAndRotation(them, Quaternion.Euler(0, yaw2, 0)); P.body.Locomote(0); }
    static void Sit(HumanBody b, int part, float seat = .46f) { var bp = BodyPose.On(b); bp.seat = seat; bp.Set(BodyPose.P.Sit, 0, null, part); }
    Ped Extra(bool female, Vector3 at, float yaw, Color? shirt = null) { var x = Npcs.Roll(female); if (shirt.HasValue) x.look.shirt = shirt.Value; var p = Ped.SpawnPerson(x, at, yaw); p.mind.Set(Job.Scene); extras.Add(p); return p; }
    static Light Lamp(Transform t, Vector3 at, Color c, float power, float range, bool spot = false) { var l = new GameObject("lamp").AddComponent<Light>(); l.transform.SetParent(t, false); l.transform.position = at; l.type = spot ? LightType.Spot : LightType.Point; l.spotAngle = 38; l.color = c; l.intensity = power; l.range = range; l.shadows = LightShadows.None; return l; }
    static void Chair(MB m, Vector3 c, Vector3 f) { var q = Quaternion.LookRotation(f); m.BoxR(c + Vector3.up * .44f, new Vector3(.44f, .04f, .42f), q); m.BoxR(c + Vector3.up * .72f - f * .21f, new Vector3(.42f, .42f, .035f), q); foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) m.BoxR(c + q * new Vector3(x * .19f, .21f, z * .18f), new Vector3(.035f, .42f, .035f), q); }
    bool Pay(int cost) { if (G.money < cost) return false; G.money -= cost; Sfx.Play(Sfx.Cash, .6f); return true; }

    // ------------------------------------------------------------------ dinner
    IEnumerator Dinner()
    {
        Room(at, 1.5f, out var c, out float y); var d = Quaternion.Euler(0, y, 0) * Vector3.forward; var r = Vector3.Cross(Vector3.up, d); Clear(c, 3); back = c - d * 2.1f; backYaw = y; set = new GameObject("dinner"); var wood = new MB(); Chair(wood, c - d * .82f, d); Chair(wood, c + d * .82f, -d); wood.Cyl(c, .24f, .20f, .03f, 20); wood.Cyl(c, .035f, .035f, .72f, 10); wood.Build("chairs", Mats.Lit(new Color(.16f, .09f, .06f), .4f), set.transform); var cloth = new MB(); cloth.Cyl(c + Vector3.up * .60f, .475f, .44f, .15f, 28); cloth.Build("cloth", Mats.Lit(new Color(.95f, .94f, .9f), .15f), set.transform); var pl8 = new MB(); foreach (int s in new[] { -1, 1 }) { pl8.Cyl(c + d * s * .24f + Vector3.up * .752f, .10f, .13f, .014f, 22); pl8.Cyl(c + d * s * .27f + r * s * .2f + Vector3.up * .752f, .03f, .03f, .07f, 12); } pl8.Cyl(c + Vector3.up * .75f, .022f, .022f, .13f, 10); pl8.Build("plates", Mats.Lit(new Color(.93f, .93f, .92f), .8f), set.transform); var fl = new MB(); fl.Cyl(c + Vector3.up * .885f, .009f, .001f, .035f, 8, false); fl.Build("flame", Mats.Unlit(new Color(3f, 1.7f, .5f)), set.transform, false); var lamp = Lamp(set.transform, c + Vector3.up * 1.15f, new Color(1, .68f, .36f), .6f, 3.4f);
        Put(c - d * .80f, y, c + d * .80f, y + 180); Sit(G.player.body, 1); Sit(P.body, 1); float t0 = Time.time; var mid = c + Vector3.up; void Side(float u) { lamp.intensity = .5f + Mathf.PerlinNoise(Time.time * 5, 0) * .2f; Love.Cam(c + r * Mathf.Lerp(2.6f, 2.1f, Mathf.Clamp01((Time.time - t0) / 40)) + Vector3.up * 1.35f, mid, 44); } void Them(float u) { lamp.intensity = .5f + Mathf.PerlinNoise(Time.time * 5, 0) * .2f; Love.Cam(c - d * .5f + r * .72f + Vector3.up * 1.34f, c + d * .75f + Vector3.up * 1.08f, 42); } Side(0);
        yield return Dark(0); yield return Wait(1.1f, Side); yield return They("date.dinner", Them); yield return Ask("date.dinner.order", Them, "Whatever you're having.", "A steak. I never change.", "The cheapest thing, with ketchup."); if (!ok.on) yield break; yield return Answer("RHF"[picked], Them);
        yield return Ask("date.dinner.toast", Side, "To us.", "To people who tell the truth.", "To the house losing for once."); if (!ok.on) yield break; BodyPose.On(G.player.body).part = 2; BodyPose.On(P.body).part = 2; Sfx.Play(Sfx.Chime, .25f, 2.2f); yield return Answer("RHF"[picked], Side); if (ok.on) yield return Wait(1.4f, Side); BodyPose.On(G.player.body).part = 1; if (P) BodyPose.On(P.body).part = 1;
        yield return Ask("date.dinner.bill", Them, "I'll get it. ($80)", "Let's split it. ($40)", "Run for it!"); if (!ok.on) yield break; var N = q.nature; if (picked == 0 && Pay(80)) { score += N == Nature.Proud || N == Nature.Romantic || N == Nature.Grumpy ? 5 : 3; yield return They("date.dinner.paid", Them); } else if (picked != 2 && Pay(40)) { score += N == Nature.Chill || N == Nature.Hot || N == Nature.Shy ? 2 : -1; yield return They("date.dinner.split", Them); } else { score += N == Nature.Hot || N == Nature.Funny || N == Nature.Chill ? 6 : N == Nature.Proud || N == Nature.Shy ? -6 : -2; yield return They("date.dinner.run", Them); G.hud.Toast("YOU LEFT WITHOUT PAYING", COL); }
    }

    // ------------------------------------------------------------------ a show
    IEnumerator Show()
    {
        Room(at, 2.6f, out var c, out float y); var d = Quaternion.Euler(0, y, 0) * Vector3.forward; var r = Vector3.Cross(Vector3.up, d); Clear(c, 5); back = c - d * 2.6f; backYaw = y; bool front = Goods.Take("tickets"); if (front) { score += 3; G.hud.Toast("FRONT ROW, THANKS TO YOUR TICKETS", COL); } else if (!Pay(60)) { score -= 3; G.hud.Toast("YOU WATCH FROM BEHIND THE ROPE", COL); }
        set = new GameObject("show"); var m = new MB(); m.BoxR(c + d * 2.1f + Vector3.up * .09f, new Vector3(3.2f, .18f, 1.9f), Quaternion.Euler(0, y, 0)); m.Build("stage", Mats.Lit(new Color(.12f, .05f, .07f), .5f), set.transform); var cur = new MB(); for (int i = 0; i < 12; i++) cur.Cyl(c + d * 3.05f + r * (i - 5.5f) * .27f, .13f, .13f, 2.5f, 8, true); cur.Build("curtain", Mats.Lit(new Color(.45f, .03f, .07f), .25f), set.transform); var ch = new MB(); Chair(ch, c - d * 1.3f - r * .42f, d); Chair(ch, c - d * 1.3f + r * .42f, d); foreach (int s in new[] { -1, 1 }) { Chair(ch, c - d * 1.3f + r * s * 1.35f, d); Chair(ch, c - d * 2.1f + r * s * .95f, d); } ch.Build("chairs", Mats.Lit(new Color(.2f, .2f, .22f), .4f), set.transform); var star = c + d * 2.1f + Vector3.up * .18f; var spot = Lamp(set.transform, star - d * 2.6f + Vector3.up * 4.2f, Color.white, 26, 12, true); spot.transform.LookAt(star + Vector3.up); Lamp(set.transform, star + Vector3.up * 2.2f - d * .8f, new Color(1, .75f, .5f), 1.6f, 5);
        var act = Extra(UnityEngine.Random.value < .5f, star, y + 180, new Color(.85f, .65f, .13f)); foreach (int s in new[] { -1, 1 }) { var a = Extra(s > 0, c - d * 1.28f + r * s * 1.35f, y); Sit(a.body, 0); a = Extra(s < 0, c - d * 2.08f + r * s * .95f, y); Sit(a.body, 0); } Put(c - d * 1.28f - r * .42f, y, c - d * 1.28f + r * .42f, y); Sit(G.player.body, 0); Sit(P.body, 0); string name = "The Amazing Somebody";
        void Tint() { spot.color = Color.HSVToRGB(Mathf.Repeat(Time.time * .13f, 1), .35f, 1); if (act) act.body.Locomote(0); foreach (var x in extras) if (x && x.body) x.body.Locomote(0); } float t0 = Time.time; void Wide(float u) { Tint(); Love.Cam(c - d * 3.4f + r * Mathf.Lerp(1.0f, .3f, Mathf.Clamp01((Time.time - t0) / 40)) + Vector3.up * 1.85f, star + Vector3.up * 1.1f, 50); } void Star(float u) { Tint(); Love.Cam(c - d * .6f + r * .5f + Vector3.up * 1.5f, star + Vector3.up * 1.35f, 42); } void Them(float u) { Tint(); Love.Cam(c + d * .35f + r * .25f + Vector3.up * 1.25f, c - d * 1.3f + Vector3.up * 1.0f, 46); } void Do(BodyPose.P p, float s) { if (act && !act.Dead) BodyPose.On(act.body).Set(p, s); }
        Wide(0); yield return Dark(0); Do(BodyPose.P.Cheer, 1.6f); yield return Wait(1.3f, Wide); yield return They("date.show", Them); Do(BodyPose.P.Chat, 4); yield return Speak(name, Lines.Get("date.show.act"), Star); for (int i = 0; i < 14; i++) Fx.Glow(star + Vector3.up * 1.2f + UnityEngine.Random.insideUnitSphere * .5f, UnityEngine.Random.insideUnitSphere * 1.5f + Vector3.up, .12f, 1.2f, Color.HSVToRGB(UnityEngine.Random.value, .5f, 1)); Sfx.Play(Sfx.Chime, .4f, 1.6f); Do(BodyPose.P.Cheer, 1.5f); yield return Wait(1.2f, Star); Do(BodyPose.P.Chat, 4); yield return Speak(name, Lines.Get("date.show.act"), Star);
        yield return Ask("date.show.ask", Them, "I'm staying right here with you.", "You go. They'll love you.", "Watch me. I'm going up."); if (!ok.on) yield break; int way = picked; int rate = Rate("RHF"[way]); score += rate == 0 ? 5 : rate == 1 ? 3 : 0;
        if (way == 0) yield return They("date.show.sit", Them);
        else { yield return Dark(1, .35f); if (ok.on) { var side = star + r * 1.0f; if (way == 2) { G.player.Teleport(side, y + 180); Love.Rest(G.player.body); BodyPose.On(G.player.body).Set(BodyPose.P.Cheer); } else { P.transform.SetPositionAndRotation(side, Quaternion.Euler(0, y + 180, 0)); Love.Rest(P.body); BodyPose.On(P.body).Set(BodyPose.P.Cheer); } } yield return Dark(0, .35f); Do(BodyPose.P.Cheer, 3); Confetti.Throw(star + Vector3.up * 3.2f); Sfx.Play(Sfx.Jackpot, .3f, 1.2f); foreach (var x in extras) if (x && x != act) BodyPose.On(x.body).Set(BodyPose.P.Clap, 4); yield return Wait(3f, Wide); if (ok.on) { yield return Dark(1, .35f); Put(c - d * 1.28f - r * .42f, y, c - d * 1.28f + r * .42f, y); Sit(G.player.body, 0); Sit(P.body, 0); yield return Dark(0, .35f); } yield return They(way == 2 ? "date.show.up" : "date.show.me", Them); }
        Do(BodyPose.P.Wave, 3); foreach (var x in extras) if (x && x != act) BodyPose.On(x.body).Set(BodyPose.P.Clap, 4); yield return Speak(name, Lines.Get("date.show.end"), Wide); yield return Wait(1, Wide);
    }

    // ------------------------------------------------------------------ the shooting range beside the gun store: nobody calls the police here
    IEnumerator Range()
    {
        StoreSpot st = null; float bd = 1e9f; foreach (var s in World.stores) if (s.kind == StoreKind.Guns && Flat(s.pos - at).magnitude < bd) { bd = Flat(s.pos - at).magnitude; st = s; } if (!Pay(40)) { score -= 2; G.hud.Toast("THE OWNER LETS YOU SHOOT FOR FREE, THIS ONCE", COL); } float far = Mathf.Clamp(Lane(st, out var n, out var a) - .6f, 4, 10); var o = st.pos + n * .5f; Clear(o + a * far * .5f, far * .6f + 1.5f); back = o - a * 1.2f; backYaw = Yaw(a);
        set = new GameObject("range"); var post = new MB(); var card = new MB(); var red = new MB(); var aim = new Vector3[2]; for (int i = 0; i < 2; i++) { var t = o + a * far + n * (i * 1.1f - .2f); aim[i] = t + Vector3.up * 1.35f - a * .03f; var q0 = Quaternion.LookRotation(a); post.BoxR(t + Vector3.up * .5f, new Vector3(.06f, 1, .06f), q0); card.BoxR(t + Vector3.up * 1.35f, new Vector3(.56f, .8f, .02f), q0); foreach (float rr in new[] { .20f, .12f, .05f }) red.Ring(aim[i] + a * .015f, n, Vector3.up, rr, .018f, 24); } post.Build("posts", Mats.Lit(new Color(.3f, .22f, .15f), .2f), set.transform); card.Build("cards", Mats.Lit(new Color(.9f, .86f, .74f), .1f), set.transform); red.Build("rings", Mats.Lit(new Color(.75f, .08f, .06f), .2f), set.transform, false);
        var you = o + n * .9f; var them = o - n * .2f; Put(you, Yaw(a), them, Yaw(a)); var pa = G.player.armed; pa.Equip(Gun.Pistol); P.Arm(Gun.Pistol); var ta = P.armed; bool mine = false, theirs = false; void Guns() { pa.aiming = mine; pa.aimPoint = aim[1]; if (ta) { ta.aiming = theirs; ta.aimPoint = aim[0]; } } var side = -n; if (Physics.Raycast(o + Vector3.up * 1.4f, side, 2.2f, Game.GroundMask, QueryTriggerInteraction.Ignore)) side = n; void Two(float u) { Guns(); Love.Cam(o - a * 2.5f + n * .35f + Vector3.up * 1.9f, o + a * far * .6f + n * .35f + Vector3.up * 1.2f, 46, o + Vector3.up * 1.5f); } void Face(float u) { Guns(); Love.Cam(o + a * 1.9f + n * 1.5f + Vector3.up * 1.6f, o + n * .35f + Vector3.up * 1.35f, 46); } void Card(float u) { Guns(); Love.Cam(o + a * (far - 2.6f) + n * 1.4f + Vector3.up * 1.6f, o + a * far + n * .35f + Vector3.up * 1.3f, 46); }
        void Bang(Armed g, Vector3 t, bool hit) { var f = (t - g.MuzzlePos).normalized; Fx.Muzzle(g.MuzzlePos, f, .8f); Sfx.At(Sfx.ShotPistol, g.MuzzlePos, .7f, UnityEngine.Random.Range(.96f, 1.05f), 90); g.Kick(1); var at2 = t + (n * UnityEngine.Random.Range(-.1f, .1f) + Vector3.up * UnityEngine.Random.Range(-.14f, .14f)) * (hit ? 1 : 4); if (hit) { var hole = new MB(); hole.BoxR(at2 - a * .012f, new Vector3(.022f, .022f, .004f), Quaternion.LookRotation(a)); hole.Build("hole", holeMat ? holeMat : holeMat = Mats.Lit(new Color(.02f, .02f, .02f), .05f), set.transform, false); } Fx.Dust(at2, -f * .5f, hit ? .12f : .3f, .4f); }
        Two(0); yield return Dark(0); yield return They("date.range", Face); var N = q.nature;
        for (int round = 0; round < 2 && ok.on; round++)
        {
            theirs = true; yield return Wait(.9f, Two); if (!ok.on) break; bool theirHit = UnityEngine.Random.value < .7f; for (int i = 0; i < 2 && ok.on; i++) { Bang(ta, aim[0], theirHit); yield return Wait(.55f, Two); } theirs = false; if (theirHit) yield return They("date.range.mine", Face);
            yield return Ask("date.range.turn", Face, "Slow and steady.", "From the hip.", "Miss on purpose."); if (!ok.on) break; int w = picked; bool hit = w == 0 ? UnityEngine.Random.value < .9f : w == 1 && UnityEngine.Random.value < .55f; mine = true; yield return Wait(w == 1 ? .45f : 1f, Two); if (!ok.on) break; Bang(pa, aim[1], hit); yield return Wait(.6f, Card); mine = false;
            bool bold = N == Nature.Hot || N == Nature.Funny || N == Nature.Chill || N == Nature.Proud, vain = N == Nature.Proud || N == Nature.Hot || N == Nature.Shy || N == Nature.Romantic; score += w == 2 ? vain ? 3 : -1 : hit ? w == 1 ? bold ? 4 : 2 : 2 : -1; yield return They(hit ? "date.range.hit" : "date.range.miss", Face);
        }
        mine = theirs = false; if (ok.on) { score += 2; yield return Wait(.8f, Two); }
    }
    static Material holeMat;

    // ------------------------------------------------------------------ the big wheel: up in the cabin that is lowest right now; the wheel goes round faster for you
    IEnumerator Wheel()
    {
        if (!Pay(30)) score -= 2; var w = World.ferris; var local = Vector3.down * 77.5f; float low = 2; for (int i = 0; i < 28; i++) { float a = i * Mathf.PI * 2 / 28; var v = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)); float h = w.TransformDirection(v).y; if (h < low) { low = h; local = v * 77.5f; } } back = G.player.transform.position; var dir = new Vector3(Mathf.Sign(World.spawn.x - w.position.x), 0, 0); var rot = Quaternion.LookRotation(dir); set = new GameObject("cabin"); var f = new MB(); f.BoxC(new Vector3(0, -.05f, 0), new Vector3(3.4f, .1f, 3)); f.BoxC(new Vector3(0, .22f, -.75f), new Vector3(2, .44f, .46f)); f.BoxC(new Vector3(0, .72f, -1f), new Vector3(2, .55f, .06f)); f.Build("floor", Mats.Lit(new Color(.18f, .19f, .22f), .4f), set.transform); var rail = new MB(); rail.BoxC(new Vector3(0, 1, 1.45f), new Vector3(3.4f, .05f, .05f)); foreach (int s in new[] { -1, 1 }) { rail.BoxC(new Vector3(s * 1.68f, 1, 0), new Vector3(.05f, .05f, 3)); rail.BoxC(new Vector3(s * 1.68f, .5f, 1.45f), new Vector3(.05f, 1, .05f)); } rail.Build("rail", Mats.Lit(new Color(.8f, .8f, .78f), .7f, .6f), set.transform); Lamp(set.transform, Vector3.zero, new Color(1, .8f, .6f), .7f, 4).transform.localPosition = new Vector3(0, 2.2f, 0);
        float speed = 0; var pl = G.player; Sit(pl.body, 0, .44f); Sit(P.body, 0, .44f);
        void Ride() { float dt = Time.deltaTime; w.Rotate(Vector3.right, speed * dt, Space.Self); set.transform.SetPositionAndRotation(w.TransformPoint(local) - Vector3.up * 1.5f, rot); if (pl.cc.enabled) pl.cc.enabled = false; pl.transform.SetPositionAndRotation(set.transform.TransformPoint(new Vector3(-.42f, 0, -.62f)), rot); if (P) P.transform.SetPositionAndRotation(set.transform.TransformPoint(new Vector3(.42f, 0, -.62f)), rot); }
        float Height() => w.TransformDirection(local).normalized.y; Vector3 T(float x, float y, float z) => set.transform.TransformPoint(new Vector3(x, y, z)); void Out(float u) { Ride(); Love.Cam(T(.25f, 1.5f, -2.6f), T(0, 1.15f, 12), 54); } void Us(float u) { Ride(); Love.Cam(T(Mathf.Lerp(1.1f, .6f, u), 1.35f, 1.15f), T(0, 1.02f, -.6f), 50); }
        Ride(); Out(0); yield return Dark(0); speed = 4; yield return They("date.wheel", Us); float guard = 0; speed = 7; while (ok.on && Height() < .2f && guard < 24) { guard += .5f; yield return Wait(.5f, Out); } yield return They("date.lake.wheel", Us); while (ok.on && Height() < .985f && guard < 50) { guard += .25f; yield return Wait(.25f, Out); } speed = -.9f; yield return Wait(1.5f, Out);
        yield return Ask("date.q.top", Us, "It's nothing next to you.", "I'm scared of heights. Hold me.", "I can see my parole officer from here."); if (ok.on) { speed = 2; yield return Answer("RHF"[picked], Us); } if (ok.on) { score += 3; yield return Wait(4, Out); yield return They("date.wheel.down", Us); }
        yield return Dark(1); if (P) Love.Rest(P.body); Love.Rest(pl.body);
    }

    // ------------------------------------------------------------------ the fountains
    IEnumerator Fountain()
    {
        var c = Jets; var d = Flat(c - at).normalized; var r = Vector3.Cross(Vector3.up, d); var you = at - r * .36f; var them = at + r * .36f; back = at - d * .4f; backYaw = Yaw(d); set = new GameObject("fountain date"); jetShift = Mathf.Repeat(136 - Time.time, 150); Put(you, Yaw(d), them, Yaw(d)); BodyPose.On(G.player.body).Set(BodyPose.P.Hold, 0, P.body); BodyPose.On(P.body).Set(BodyPose.P.Hold, 0, G.player.body); var mid = at + Vector3.up * 1.35f; float t0 = Time.time; void View(float u) => Love.Cam(at - d * Mathf.Lerp(3.3f, 2.6f, Mathf.Clamp01((Time.time - t0) / 40)) + r * .5f + Vector3.up * 1.7f, at + d * 30 + Vector3.up * 5.5f, 50, at + Vector3.up * 1.5f); void Us(float u) => Love.Cam(at + d * 1.5f + r * .7f + Vector3.up * 1.5f, mid, 46);
        Us(0); yield return Dark(0); yield return They("date.lake.fountain", Us); yield return Ask("date.q.wish", Us, "I wished for more days like this.", "I wished for next month's rent.", "I wished for a bigger coin."); if (!ok.on) yield break; BodyPose.On(G.player.body).Set(BodyPose.P.Give, .9f); Sfx.At(Sfx.Splash, at + d * 4, .25f, 1.8f, 30); Fx.Water(at + d * 4 + Vector3.up * .1f, Vector3.up * 1.2f, .25f); yield return Answer("RHF"[picked], Us); BodyPose.On(G.player.body).Set(BodyPose.P.Hold, 0, P.body);
        float w = 0; while (ok.on && !Playing && w < 22) { w += .5f; yield return Wait(.5f, View); } if (ok.on && Playing) { yield return Wait(3, View); yield return They("date.lake.show", View); score += 5; yield return Wait(8, View); } else if (ok.on) { score += 1; yield return Wait(1, View); }
    }

    // ------------------------------------------------------------------ out of town
    void HillsTick(float dt, Vector3 pp)
    {
        if (Scene) return; var pl = G.player; bool with = q.Alive && P.st == Ped.State.Ride && pl.car && P.rideCar == pl.car; float dv = Flat(view - pp).magnitude; if (dv < 34 && (with ? pl.car.rb.linearVelocity.magnitude < 2.5f : !pl.InCar && q.Alive && Flat(P.transform.position - pp).magnitude < 9)) { Friends.Drop("date"); Npcs.Run(Hills()); return; }
        if (!with) { stillT += dt; if (stillT > 150) { Friends.Line(P, "date.walkaway", true); score -= 5; Next(); } return; } stillT = 0; float v = pl.car.rb.linearVelocity.magnitude; driven += v * dt; lineT -= dt; fastT -= dt; if (v > 36 && fastT <= 0) { fastT = 18; Friends.Line(P, "date.drive.fast", true); score += q.nature == Nature.Hot || q.nature == Nature.Funny ? 1.5f : q.nature == Nature.Shy || q.nature == Nature.Grumpy ? -2 : 0; } else if (lineT <= 0 && v > 5) { lineT = Random(18, 30); Friends.Line(P, "date.drive.talk"); } if (t > 600) { score -= 3; Next(); }
    }
    IEnumerator Hills()
    {
        if (G.player.InCar) { G.hud.NpcFade(1, .5f); G.player.Hold(1.4f); yield return new WaitForSeconds(.6f); if (Over || !q.Alive) { G.hud.NpcFade(0, .5f); yield break; } if (P.st == Ped.State.Ride) P.Unseat(true); G.player.ExitCar(true); Friends.Join(q); yield return null; } if (Over || !q.Alive) { G.hud.NpcFade(0, .5f); yield break; } yield return Stage(Overlook);
    }
    IEnumerator Overlook()
    {
        var d = Flat(World.spawn - view).normalized; var r = Vector3.Cross(Vector3.up, d); Vector3 G0(Vector3 p) => Physics.Raycast(p + Vector3.up * 30, Vector3.down, out var h, 80, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point : p; var c = G0(view); Put(G0(c - r * .36f) + Vector3.up * .03f, Yaw(d), G0(c + r * .36f), Yaw(d)); BodyPose.On(G.player.body).Set(BodyPose.P.Hold, 0, P.body); BodyPose.On(P.body).Set(BodyPose.P.Hold, 0, G.player.body); float t0 = Time.time; void View(float u) => Love.Cam(c - d * Mathf.Lerp(3.8f, 2.9f, Mathf.Clamp01((Time.time - t0) / 30)) + r * .4f + Vector3.up * 1.95f, c + d * 60 + Vector3.up * 6, 46, c + Vector3.up * 1.5f); void Us(float u) => Love.Cam(c + d * 1.5f + r * .8f + Vector3.up * 1.5f, c + Vector3.up * 1.4f, 46);
        View(0); yield return Dark(0); yield return Wait(2, View); yield return They("date.lake.hills", View); yield return Ask("date.q.hills", Us, "You, mostly.", "Whether I'm a good person.", "How far a golf cart would roll from here."); if (!ok.on) yield break; yield return Answer("RHF"[picked], Us); if (ok.on) { score += 5; yield return Wait(3, View); }
    }

    // ------------------------------------------------------------------ one more bet
    IEnumerator Double()
    {
        doubled = doubling = true; float w = 0; while (!Over && w < 12 && (G.hud.Speaking || G.hud.Talking || G.menu || Talk.Active || !q.Alive || Flat(P.transform.position - G.PlayerPos).magnitude > 5)) { w += Time.deltaTime; yield return null; } if (Over) yield break; if (w >= 12 || G.player.InCar || G.money < 100) { doubling = false; Next(); yield break; }
        bool done = false; void End(string key, float s) { score += s; G.hud.Say(q.First, Lines.Get(key, q)); done = true; } bool asked2 = Talk.Ask(P, Lines.Get("date.casino.more", q), new List<(string, Action)> { ("All in! ($100)", () => { if (UnityEngine.Random.value < .48f) { G.money += 100; Sfx.Play(Sfx.Jackpot, .6f); End("date.casino.big", 5); } else { G.money -= 100; End("date.casino.bust", q.nature == Nature.Hot || q.nature == Nature.Funny || q.nature == Nature.Chill ? 3 : 0); } }), ("Let's keep what we have.", () => End("date.casino.keep", q.nature == Nature.Shy || q.nature == Nature.Grumpy || q.nature == Nature.Friendly ? 3 : -1)) }); if (asked2) while (!Over && Talk.Active && !done) yield return null; doubling = false; if (!Over) Next();
    }
}
