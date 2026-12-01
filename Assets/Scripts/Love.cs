using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Moments for two: a hug, a kiss, a slow dance, hand in hand, going down on one knee. Each is a short scene: they come up to you, the
// poses are made by BodyPose, the camera moves to your side, and it ends at once when anything dangerous happens.
public static class Love
{
    static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; } public static readonly Color PINK = new Color(1f, .45f, .65f); public class Flag { public bool on; } public static bool Busy { get => Friends.kissing; set => Friends.kissing = value; }
    public static void Reset() { hand = null; handT = 0; kneeling = null; if (G && G.player) G.player.stroll = 0; SlowSong.Stop(); SlowSong.Warm(); }

    // ------------------------------------------------------------------ how a scene works
    // both of them are free, close by and unharmed
    public static bool Fine(Ped p) => p && !p.Dead && !p.Down && p.mind != null && G.started && !G.busy && !G.player.IsDown && !G.player.InCar && G.hurtFlash < .35f;
    static float pulse; static Ped last; public static void Pulse() => pulse = Time.time;
    public static void Begin(Ped p) { Busy = true; Pulse(); last = p; G.player.Hold(.4f); LetGo(p.who, null); var m = p.Lead(); m.onTick = null; m.Set(Job.Scene); }
    public static void End(Ped p)
    {
        Busy = false; G.rig.overrideOn = false; G.rig.ovFov = 60; Rest(G.player.body); if (!p) return; Rest(p.body); var q = p.who; if (p.mind == null || p.mind.job != Job.Scene || p.Down || p.Dead) return; if (q != null && Friends.crew.Contains(q)) Friends.Join(q); else { p.mind.Set(Job.Stand); p.mind.span = q != null && q.athome ? 9999 : 8; }
    }
    public static void Rest(HumanBody b) { var bp = b ? b.GetComponent<BodyPose>() : null; if (bp) bp.Set(BodyPose.P.None); }
    // they come up to you: how close, and how far to your right
    public static IEnumerator Come(Ped p, float gap, float side, Flag ok)
    {
        ok.on = false; var pl = G.player; var pp = pl.transform.position; var dir = Flat(p.transform.position - pp); if (dir.magnitude < .1f) dir = pl.transform.forward; dir.Normalize(); var spot = pp + dir * gap + Vector3.Cross(Vector3.up, dir) * side;
        for (float t = 0; t < 5; t += Time.deltaTime)
        {
            Pulse(); if (!Fine(p)) yield break; float dt = Time.deltaTime; var d = Flat(spot - p.transform.position); if (d.magnitude > .03f) { p.transform.position = Vector3.MoveTowards(p.transform.position, new Vector3(spot.x, p.transform.position.y, spot.z), 1.15f * dt); p.body.Locomote(1.15f); } else p.body.Locomote(0); p.Turn(pp, dt * 2); pl.Hold(.4f); pl.FaceTo(p.transform.position, dt); if (t > .9f && d.magnitude < .05f) { ok.on = true; yield break; } yield return null;
        }
    }
    // some time passes in the scene; stops when something gets in the way
    public static IEnumerator Beat(Ped p, float seconds, Flag ok, Action<float> each = null) { for (float t = 0; t < seconds && ok.on; t += Time.deltaTime) { Pulse(); if (!Fine(p)) { ok.on = false; break; } G.player.Hold(.4f); p.body.Locomote(0); each?.Invoke(t / seconds); yield return null; } }
    // a line is said, and the scene waits for it
    public static IEnumerator Say(Ped p, string who, string line, Flag ok, Action<float> each = null) { if (!ok.on) yield break; G.hud.Say(who, line); float t = 0; while (ok.on && (t < .3f || G.hud.Speaking) && t < 9) { t += Time.deltaTime; Pulse(); if (!Fine(p)) { ok.on = false; break; } G.player.Hold(.4f); p.body.Locomote(0); each?.Invoke(t); yield return null; } }
    public static void Cam(Vector3 pos, Vector3 look, float fov = 48, Vector3? anchor = null) { var o = anchor ?? look; var v = pos - o; if (v.magnitude < 8 && v.magnitude > .2f && Physics.SphereCast(o, .16f, v.normalized, out var h, v.magnitude, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos = o + v.normalized * Mathf.Max(.55f, h.distance - .05f); var r = G.rig; r.overrideOn = true; r.ovPos = pos; r.ovLook = look; r.ovFov = fov; }
    // the side of the two with more room for the camera
    public static Vector3 Side(Vector3 mid, Vector3 dir, float far) { var s = Vector3.Cross(Vector3.up, dir); float A(Vector3 v) => Physics.Raycast(mid, v, out var h, far, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.distance : far; return A(s) >= A(-s) ? s : -s; }
    static Vector3 Dir(Ped p) { var d = Flat(p.transform.position - G.player.transform.position); return d.magnitude < .05f ? G.player.transform.forward : d.normalized; }
    // a step back when it is over, so nobody stands on anybody's toes
    static IEnumerator Back(Ped p, float gap) { var pp = G.player.transform.position; var d = Dir(p); var to = pp + d * gap; for (float t = 0; t < .9f; t += Time.deltaTime) { if (!Fine(p)) yield break; G.player.Hold(.2f); var f = Flat(to - p.transform.position); if (f.magnitude < .03f) break; p.transform.position = Vector3.MoveTowards(p.transform.position, new Vector3(to.x, p.transform.position.y, to.z), .8f * Time.deltaTime); p.body.Locomote(-.8f); yield return null; } if (p) p.body.Locomote(0); }
    static bool Can(Ped p) => !Busy && p && !p.Dead && !p.Down && !G.player.InCar && !G.player.IsDown && !G.busy;

    // ------------------------------------------------------------------ hug
    public static void Hug(Ped p, Action done = null, string key = null) { if (!Can(p)) { done?.Invoke(); return; } Npcs.Run(HugRun(p, done, key)); }
    static IEnumerator HugRun(Ped p, Action done, string key)
    {
        Begin(p); var ok = new Flag(); yield return Come(p, .37f, .09f, ok); if (ok.on) yield return Embrace(p, ok, 3f); bool good = ok.on; var q = p ? p.who : null; if (good) yield return Back(p, .9f); End(p);
        if (good && q != null) { q.hugs++; bool into = Npcs.Into(q); Npcs.Like(q, q.hugs % 4 == 1 ? 4 : 1, into && (q.love > 10 || q.dating || q.partner) ? q.hugs % 3 == 1 ? 3 : 1 : 0); q.mood = Mathf.Min(30, q.mood + 6); G.hud.Say(q.First, Lines.Get(key ?? (q.partner || q.dating ? "kiss.hug" : "kiss.hug.friend"), q)); } done?.Invoke();
    }
    static IEnumerator Embrace(Ped p, Flag ok, float seconds)
    {
        var pl = G.player; var dir = Dir(p); var mid = pl.transform.position + dir * .2f + Vector3.up * 1.38f; var sd = Side(mid, dir, 2); BodyPose.On(p.body).Set(BodyPose.P.Hug, 0, pl.body); BodyPose.On(pl.body).Set(BodyPose.P.Hug, 0, p.body);
        yield return Beat(p, seconds, ok, t => Cam(mid + Quaternion.AngleAxis(Mathf.Lerp(-18, 14, t), Vector3.up) * sd * 1.5f + Vector3.up * .12f, mid)); Rest(pl.body); if (p) Rest(p.body); if (ok.on) yield return Beat(p, .4f, ok);
    }

    // ------------------------------------------------------------------ kiss
    public static void Kiss(Ped p, Action done, bool longer = false) { if (!Can(p)) { done?.Invoke(); return; } Npcs.Run(KissRun(p, done, longer)); }
    static IEnumerator KissRun(Ped p, Action done, bool longer)
    {
        var pl = G.player; var q = p.who; Begin(p); var ok = new Flag(); yield return Come(p, longer ? .46f : .50f, 0, ok);
        if (ok.on)
        {
            var pp = pl.transform.position; var dir = Dir(p); var mid = pp + dir * .25f + Vector3.up * 1.52f; var sd = Side(mid, dir, 2.1f); float len = longer ? 5f : 2.1f, dark = longer ? 4f : 1.1f; int half = q != null && !q.female && pl.body.female ? 0 : 1;
            if (longer) { BodyPose.On(p.body).Set(BodyPose.P.Kiss, 0, pl.body, half); BodyPose.On(pl.body).Set(BodyPose.P.Kiss, 0, p.body, 1 - half); } else { BodyPose.On(p.body).Set(BodyPose.P.Lean); BodyPose.On(pl.body).Set(BodyPose.P.Lean); }
            yield return Beat(p, len, ok, t => { if (longer) Cam(mid + Quaternion.AngleAxis(Mathf.Lerp(-32, 34, t), Vector3.up) * sd * 1.5f + Vector3.up * .08f, mid); else Cam(mid + sd * Mathf.Lerp(1.55f, 1.3f, t) - dir * .25f + Vector3.up * .1f, mid, 60); if (t * len > dark) G.hud.NpcFade(1, .8f); });
            if (ok.on) { pl.Hold(1.6f); yield return new WaitForSeconds(.9f); if (Fine(p)) { p.transform.position = pp + dir * .95f; p.body.Locomote(0); } } G.rig.overrideOn = false; G.hud.NpcFade(0, .9f); Rest(pl.body); if (p) Rest(p.body); yield return new WaitForSeconds(.5f);
        }
        bool good = ok.on && p && !p.Dead; if (good && q != null) { q.kisses++; q.rejected = 0; Npcs.Like(q, 3, longer ? 8 : 6); if (!q.dating && q.love >= 40) q.dating = true; } End(p); if (good && q != null) { G.hud.Say(q.First, Lines.Get(longer ? "kiss.long" : "kiss.yes", q)); Friends.Jealous(q, p, .35f); } done?.Invoke();
    }

    // ------------------------------------------------------------------ slow dance
    public static float turned;      // how far the last dance went round, for the test
    public static void Dance(Ped p, Action done = null) { if (!Can(p)) { done?.Invoke(); return; } Npcs.Run(DanceRun(p, done)); }
    static IEnumerator DanceRun(Ped p, Action done)
    {
        var pl = G.player; var q = p.who; Begin(p); var ok = new Flag(); if (q != null) G.hud.Say(q.First, Lines.Get("kiss.dance", q)); yield return Come(p, .50f, 0, ok); turned = 0;
        if (ok.on)
        {
            var dir = Dir(p); var c = pl.transform.position + dir * .25f; int lead = pl.body.female && q != null && !q.female ? 1 : 0; BodyPose.On(pl.body).Set(BodyPose.P.Dance, 0, p.body, lead); BodyPose.On(p.body).Set(BodyPose.P.Dance, 0, pl.body, 1 - lead); var song = SlowSong.Play(c + Vector3.up); float a0 = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, look = a0 + 78; var mid = c + Vector3.up * 1.28f;
            yield return Beat(p, 11, ok, t =>
            {
                float dt = Time.deltaTime; turned += 17 * dt; look -= 9 * dt; var d = Quaternion.Euler(0, a0 + turned, 0) * Vector3.forward; pl.Nudge(c - d * .25f, dt * .5f); pl.FaceTo(p.transform.position, dt); var np = c + d * .25f; np.y = p.transform.position.y; p.transform.position = np; p.transform.rotation = Quaternion.LookRotation(Flat(pl.transform.position - np) + Vector3.forward * 1e-4f); Cam(mid + Quaternion.Euler(0, look, 0) * Vector3.forward * 2.0f + Vector3.up * .12f, mid, 46);
            });
            SlowSong.Stop(); Rest(pl.body); if (p) Rest(p.body); if (ok.on) { yield return Beat(p, .5f, ok); yield return Back(p, .9f); }
        }
        bool good = ok.on && q != null; End(p); if (good) { q.dances++; Npcs.Like(q, 4, Npcs.Into(q) ? q.dances % 3 == 1 ? 7 : 3 : 0); G.hud.Say(q.First, Lines.Get("kiss.dance.end", q)); Friends.Jealous(q, p, .25f); } done?.Invoke();
    }

    // ------------------------------------------------------------------ hand in hand
    public static Person hand; static float handT;
    public static bool Hands(Person q)
    {
        if (q == null || !q.Alive || q.ped.Down || G.player.InCar) return false; Friends.Join(q); if (!Friends.crew.Contains(q)) return false; var m = q.ped.mind; m.arriving = q.coming = false; m.side = m.hand = true; m.waitHere = false; if (hand != null && hand != q) LetGo(hand, null); hand = q; handT = Random.Range(12f, 20f); if (G.player.gun != Gun.Fists) G.player.Select(Gun.Fists); return true;
    }
    public static void LetGo(Person q, string key) { if (q == null) return; if (q.Alive && q.ped.mind != null) q.ped.mind.hand = false; if (hand == q) { hand = null; G.player.stroll = 0; } if (key != null && q.Alive) Friends.Line(q.ped, key, true); }
    public static void Tick(float dt)
    {
        if (Busy && Time.time - pulse > 6) Unstick(); var pl = G.player; if (hand == null) { pl.stroll = 0; return; } var q = hand; if (pl.InCar || Homes.At != null || !q.Alive || !Friends.crew.Contains(q) || q.ped.st == Ped.State.Ride || q.ped.mind == null || !q.ped.mind.hand || pl.IsDown || G.busy) { LetGo(q, null); return; }
        bool on = !Busy && q.ped.mind.job == Job.Follow && !q.ped.mind.waitHere && Flat(q.ped.transform.position - pl.transform.position).magnitude < 1.25f; pl.stroll = on ? 1.5f : 0; if (!on) return;
        BodyPose.On(q.ped.body).Set(BodyPose.P.Hold, .25f, pl.body); BodyPose.On(pl.body).Set(BodyPose.P.Hold, .25f, q.ped.body); if (pl.Speed > .5f) handT -= dt; if (handT <= 0 && !G.hud.Speaking) { handT = Random.Range(24f, 40f); Friends.Line(q.ped, "kiss.hold.walk"); Npcs.Like(q, 1, Npcs.Into(q) ? 1 : 0); }
    }

    // a scene got stuck somewhere: everybody is free again
    static void Unstick()
    {
        Debug.LogWarning("[LOVE] a scene got stuck"); var pl = G.player; SlowSong.Stop(); kneeling = null; if (G.hud.Talking && !Talk.Active) G.hud.EndTalk(); if (Friends.date != null && Friends.date.Scene) Friends.date.Rescue(); if (Wedding.now != null && Wedding.now.step >= 2) Wedding.now.Close(); if (!pl.cc.enabled && !pl.InCar && !pl.IsDown) pl.cc.enabled = true; End(last); G.hud.NpcFade(0, .4f);
    }

    // ------------------------------------------------------------------ the question
    static Person kneeling; public static bool Kneeling => kneeling != null;
    public static bool Ready(Person q) => q.partner && q.love >= 75 && q.relation >= 30 && q.argue == 0;
    public static void Propose(Ped p, Action done = null) { if (!Can(p) || p.who == null) { done?.Invoke(); return; } Npcs.Run(ProposeRun(p, done)); }
    static IEnumerator ProposeRun(Ped p, Action done)
    {
        var pl = G.player; var q = p.who; Begin(p); kneeling = q; var ok = new Flag(); yield return Come(p, 1.0f, 0, ok); bool yes = false;
        if (ok.on)
        {
            var dir = Dir(p); var mid = pl.transform.position + dir * .5f + Vector3.up * 1.05f; var sd = Side(mid, dir, 3); var wide = mid + sd * 2.5f + Vector3.up * .25f; var close = mid + dir * -.75f + sd * .55f + Vector3.up * .25f; var face = p.transform.position + Vector3.up * 1.5f; void Wide(float t) => Cam(Vector3.Lerp(wide, wide - sd * .3f, Mathf.Clamp01(t)), mid, 46); void Near(float t) => Cam(close, face, 42);
            BodyPose.On(pl.body).Set(BodyPose.P.Kneel); yield return Beat(p, 1.5f, ok, Wide); if (ok.on) BodyPose.On(p.body).Set(BodyPose.P.Gasp); yield return Say(p, q.First, Lines.Get("steady.propose.look", q), ok, Near); yield return Say(p, "You", Lines.Get("me.propose"), ok, Wide);
            yes = ok.on && Goods.Has("ring") && (Npcs.always || Ready(q)); if (ok.on) { yield return Beat(p, .9f, ok, Near); BodyPose.On(p.body).Set(BodyPose.P.None); yield return Say(p, q.First, Lines.Get(yes ? "steady.propose.yes" : q.love >= 55 && q.partner ? "steady.propose.wait" : "steady.propose.no", q), ok, Near); }
            if (p) Rest(p.body); Rest(pl.body); if (ok.on) yield return Beat(p, .7f, ok, Wide);
            if (yes) { Goods.Take("ring"); q.engaged = true; Cheer(p.transform.position, 18); yield return Come(p, .37f, .09f, ok); if (ok.on) yield return Embrace(p, ok, 2.6f); if (ok.on) yield return Back(p, .9f); }
        }
        kneeling = null; End(p); if (yes) { Npcs.Like(q, 12, 15); G.hud.Big("ENGAGED", PINK, 3); Sfx.Play(Sfx.Chime, .7f, 1.2f); Bus.Emit("engaged", Npcs.Card(q)); Life.Wrote(q, "post.engaged"); var x = q; Friends.Later(Random.Range(30f, 60f), () => { if (x.engaged && !x.dead) Contacts.Receive(x.contact, Lines.Get("text.engaged", x)); }); Contacts.Changed(); } else if (ok.on) { Npcs.Like(q, q.love >= 55 ? 0 : -4, q.love >= 55 ? -1 : -6); } done?.Invoke();
    }
    // whoever stands near claps and calls out
    public static void Cheer(Vector3 at, float r, int calls = 3)
    {
        int n = 0; foreach (var p in Ped.all) { if (!p || !p.Free || Flat(p.transform.position - at).magnitude > r) continue; var x = p; float d = Random.Range(.1f, 1.6f); Friends.Later(d, () => { if (!x || !x.Free) return; BodyPose.On(x.body).Set(Random.value < .6f ? BodyPose.P.Clap : BodyPose.P.Cheer, Random.Range(2f, 3.5f)); }); if (n++ < calls) Friends.Later(d + .3f + n * .7f, () => { if (x && x.Free) Npcs.Bark(x, Lines.Get("bark.cheer"), new Color(1, .9f, .7f)); }); }
    }
}

// A slow little tune for dancing: broken chords and a few long notes, made of sine waves the first time it is needed.
public static class SlowSong
{
    static AudioClip clip; static AudioSource src; const int RATE = 22050; const float BEAT = .42f;
    static void Note(float[] b, float at, float len, float midi, float vol)
    {
        float f = 440 * Mathf.Pow(2, (midi - 69) / 12f); int a = (int)(at * RATE), n = (int)(len * RATE); for (int i = 0; i < n; i++) { float t = i / (float)RATE, e = Mathf.Min(1, t * 60) * Mathf.Exp(-t * 2.1f) * Mathf.Clamp01((len - t) * 12); b[(a + i) % b.Length] += vol * e * (Mathf.Sin(6.2832f * f * t) + .32f * Mathf.Sin(12.5664f * f * t) + .10f * Mathf.Sin(18.85f * f * t)); }
    }
    static System.Threading.Tasks.Task<float[]> job; public static void Warm() { if (job == null) job = System.Threading.Tasks.Task.Run(Make); }      // worked out on the side, so nothing stutters
    static float[] Make()
    {
        // four bars of six: C, A minor, F, G; a melody on top
        int[][] chords = { new[] { 48, 55, 64, 71, 64, 55 }, new[] { 45, 52, 60, 67, 60, 52 }, new[] { 41, 48, 57, 64, 57, 48 }, new[] { 43, 50, 59, 65, 59, 50 }, new[] { 48, 55, 64, 71, 64, 55 }, new[] { 40, 52, 59, 67, 59, 52 }, new[] { 41, 48, 57, 64, 60, 57 }, new[] { 43, 50, 59, 65, 62, 59 } };
        (int at, int len, int note)[] tune = { (0, 4, 76), (4, 2, 74), (6, 5, 72), (12, 3, 69), (15, 3, 72), (18, 6, 74), (24, 4, 79), (28, 2, 76), (30, 5, 74), (36, 3, 72), (39, 3, 69), (42, 6, 71) }; var b = new float[(int)(chords.Length * 6 * BEAT * RATE)];
        for (int c = 0; c < chords.Length; c++) for (int i = 0; i < 6; i++) Note(b, (c * 6 + i) * BEAT, BEAT * 3.4f, chords[c][i], i == 0 ? .17f : .10f); foreach (var (at, len, note) in tune) Note(b, at * BEAT, len * BEAT + .6f, note, .16f); float m = .01f; foreach (float v in b) m = Mathf.Max(m, Mathf.Abs(v)); for (int i = 0; i < b.Length; i++) b[i] *= .8f / m; return b;
    }
    public static AudioSource Play(Vector3 at) { if (!clip) { Warm(); var b = job.Result; clip = AudioClip.Create("slow song", b.Length, 1, RATE, false); clip.SetData(b, 0); } if (!src) { src = new GameObject("slow song").AddComponent<AudioSource>(); src.playOnAwake = false; src.loop = true; src.spatialBlend = .25f; src.minDistance = 4; src.maxDistance = 40; } src.transform.position = at; src.clip = clip; src.volume = .42f; src.Play(); return src; }
    public static void Stop() { if (src) src.Stop(); }
}
