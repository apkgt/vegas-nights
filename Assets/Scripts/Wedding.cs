using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The Chapel of Quick Decisions: an arch of flowers in front of a house wall, a red carpet and two short benches. It is put up the first
// time somebody says yes to you, always at the same place. A wedding: be there in time, your friends are the guests, say something from
// the heart, and kiss.
public class Wedding
{
    public static Wedding now; public Person q; public int step, guestsCame; public float t; public string vow; readonly List<Ped> guests = new List<Ped>(); Ped officiant; bool scene, called; static Game G => Game.I; static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public static Vector3 altar, outward; static GameObject chapel; static bool searched, found;
    public static void Reset() { if (now != null) { Friends.Drop("wedding"); var w = now; now = null; w.Guests(false); } }

    // ------------------------------------------------------------------ where
    // a house wall beside a sidewalk with nothing in front of it, not far from the middle of town
    static bool Find()
    {
        if (searched) return found; searched = true; var rnd = new System.Random(4711); float best = 1e9f; for (int i = 0; i < 900; i++)
        {
            var W = World.walks[rnd.Next(World.walks.Count)]; var p = W.Eval((float)rnd.NextDouble() * W.len, out var tan); p.y = World.CURB; float far = Flat(p - World.spawn).magnitude; if (far < 160 || far > 1700 || far > best) continue;
            foreach (int s in new[] { 1, -1 })
            {
                var side = new Vector3(tan.z, 0, -tan.x) * s; if (!Physics.Raycast(p + Vector3.up * 1.6f, side, out var h, 14, Game.GroundMask, QueryTriggerInteraction.Ignore) || h.distance < 6.2f || Mathf.Abs(h.normal.y) > .1f) continue; var n = Flat(h.normal).normalized; if (Vector3.Dot(n, -side) < .94f) continue; var wall = new Vector3(h.point.x, p.y, h.point.z); var along = new Vector3(n.z, 0, -n.x); bool ok = true;
                foreach (float x in new[] { -2.6f, 2.6f }) foreach (float y in new[] { 1.2f, 3.4f }) if (!Physics.Raycast(wall + along * x + n * 3 + Vector3.up * y, -n, out var k, 3.6f, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(k.distance - 3) > .45f) ok = false; if (!ok) continue;
                if (Physics.CheckBox(wall + n * 3.2f + Vector3.up * 1.4f, new Vector3(2.9f, 1.1f, 2.7f), Quaternion.LookRotation(n), Game.GroundMask | 1 << Game.LProp, QueryTriggerInteraction.Ignore)) continue; foreach (float d in new[] { 1f, 3f, 5.5f }) { var g = wall + n * d; if (World.OnRoad(g.x, g.z) || World.Lake(g) || !Physics.Raycast(g + Vector3.up * 2, Vector3.down, out var f, 3, Game.GroundMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(f.point.y - p.y) > .35f) ok = false; } if (!ok) continue;
                foreach (var st in World.stores) if (Flat(st.pos - wall).magnitude < 14) ok = false; if (!ok) continue; best = far; found = true; altar = wall; outward = n;
            }
        }
        if (found) { if (Physics.Raycast(altar + outward * 2 + Vector3.up * 2, Vector3.down, out var h2, 4, Game.GroundMask, QueryTriggerInteraction.Ignore)) altar.y = h2.point.y; } else if (World.SnapToWalk(World.spawn + Vector3.forward * 200, 400, out int w, out float s2)) { altar = World.walks[w].Eval(s2, out var tan); altar.y = World.CURB; outward = new Vector3(tan.z, 0, -tan.x); found = true; } return found;
    }
    public static bool Site(out Vector3 at) { at = default; if (!Find()) return false; Build(); at = altar + outward * 5.4f; return true; }
    static void Build()
    {
        if (chapel) return; chapel = new GameObject("chapel"); chapel.transform.SetPositionAndRotation(altar, Quaternion.LookRotation(outward)); var T = chapel.transform; var keep = Random.state; Random.InitState(99); var white = Mats.Lit(new Color(.95f, .94f, .92f), .35f); Color[] petals = { new Color(1f, .62f, .74f), new Color(.98f, .93f, .9f), new Color(.93f, .3f, .45f), new Color(1f, .8f, .55f) };
        var a = new MB(); foreach (int s in new[] { -1, 1 }) { a.BoxC(new Vector3(s * 1.05f, 1.15f, .8f), new Vector3(.1f, 2.3f, .1f)); a.BoxC(new Vector3(s * 1.05f, .06f, .8f), new Vector3(.3f, .12f, .3f)); } for (int i = 0; i < 12; i++) { float u0 = i / 12f * Mathf.PI, u1 = (i + 1) / 12f * Mathf.PI; var p0 = new Vector3(-Mathf.Cos(u0) * 1.05f, 2.3f + Mathf.Sin(u0) * .7f, .8f); var p1 = new Vector3(-Mathf.Cos(u1) * 1.05f, 2.3f + Mathf.Sin(u1) * .7f, .8f); a.BoxR((p0 + p1) / 2, new Vector3(.09f, .09f, (p1 - p0).magnitude + .05f), Quaternion.LookRotation(p1 - p0, Vector3.forward)); }
        foreach (int s in new[] { -1, 1 }) for (int r = 0; r < 2; r++) { var c = new Vector3(s * 1.9f, 0, 3.6f + r * 1.15f); a.BoxC(c + Vector3.up * .44f, new Vector3(1.5f, .06f, .36f)); a.BoxC(c + new Vector3(-.65f, .21f, 0), new Vector3(.06f, .42f, .32f)); a.BoxC(c + new Vector3(.65f, .21f, 0), new Vector3(.06f, .42f, .32f)); } a.Build("arch and benches", white, T);
        for (int k = 0; k < petals.Length; k++) { var f = new MB(); for (int i = 0; i < 46; i++) { float u = Random.value * Mathf.PI; bool post = Random.value < .45f; var c = post ? new Vector3((Random.value < .5f ? -1 : 1) * 1.05f, Random.Range(.25f, 2.3f), .8f) : new Vector3(-Mathf.Cos(u) * 1.05f, 2.3f + Mathf.Sin(u) * .7f, .8f); c += Random.insideUnitSphere * .13f; f.BoxR(c, Vector3.one * Random.Range(.05f, .11f), Random.rotation); } foreach (int s in new[] { -1, 1 }) for (int i = 0; i < 5; i++) f.BoxR(new Vector3(s * 1.1f, .5f, 3.6f + (i % 2) * 1.15f) + Random.insideUnitSphere * .12f, Vector3.one * .07f, Random.rotation); f.Build("flowers", Mats.Lit(petals[k], .2f), T); }
        var l = new MB(); for (int i = 0; i < 60; i++) { float u = Random.value * Mathf.PI; var c = i % 2 == 0 ? new Vector3((Random.value < .5f ? -1 : 1) * 1.05f, Random.Range(.2f, 2.3f), .8f) : new Vector3(-Mathf.Cos(u) * 1.05f, 2.3f + Mathf.Sin(u) * .7f, .8f); l.BoxR(c + Random.insideUnitSphere * .15f, new Vector3(.09f, .02f, .05f), Random.rotation); } l.Build("leaves", Mats.Lit(new Color(.2f, .42f, .18f), .25f), T); var red = new MB(); red.BoxC(new Vector3(0, .012f, 3.4f), new Vector3(1.25f, .024f, 5.2f)); red.Build("carpet", Mats.Lit(new Color(.55f, .03f, .06f), .08f), T, false); Random.state = keep;
        foreach (int s in new[] { -1, 1 }) { var lg = new GameObject("light").AddComponent<Light>(); lg.transform.SetParent(T, false); lg.transform.localPosition = new Vector3(s * 1.4f, 2.6f, 2.6f); lg.type = LightType.Point; lg.range = 7; lg.intensity = 2.4f; lg.color = new Color(1, .82f, .6f); lg.shadows = LightShadows.None; }
        World.Sign("CHAPEL OF QUICK DECISIONS", World.NEON[0], altar + outward * .22f + Vector3.up * 3.75f, outward, 6.4f, .13f, true);
    }
    Vector3 At(float x, float z) => altar + new Vector3(outward.z, 0, -outward.x) * x + outward * z; static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

    // ------------------------------------------------------------------ the day
    public static bool Plan(Person q)
    {
        if (now != null || q == null || q.dead || q.enemy || !q.engaged || Friends.date != null || !Site(out var at)) return false; if (Friends.favor != null && Friends.favor.q == q) Friends.favor.Close(false); now = new Wedding { q = q }; Love.LetGo(q, null); Friends.Dismiss(q, null); Friends.Put("wedding", "Your wedding", at, Love.PINK, "♥", true); G.hud.Toast("YOUR WEDDING: GO TO THE CHAPEL OF QUICK DECISIONS", Love.PINK); if (q.contact != null) { var x = q; Friends.Later(14, () => { if (now != null && now.q == x && now.step == 0) Contacts.Receive(x.contact, Lines.Get("text.wed.come", x)); }); } Contacts.Changed(); return true;
    }
    static void Settle(Ped p, Vector3 at, float yaw, bool sit) { if (!p || p.Dead || p.Down) return; p.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0)); p.Lead().Set(Job.Scene); p.body.Locomote(0); if (sit) { var bp = BodyPose.On(p.body); bp.seat = .46f; bp.Set(BodyPose.P.Sit); } }
    // to their place: on foot if you can see them, otherwise they are simply there
    Ped Bring(Person x, Vector3 at, float yaw, bool sit)
    {
        Friends.crew.Remove(x); if (x.Alive && (x.ped.Down || x.ped.st == Ped.State.Ride)) return null; if (x.Alive && Flat(x.ped.transform.position - at).magnitude > 2.5f) { if (G.NpcSees(x.ped.transform.position)) { var p = x.ped; p.Lead().GoTo(at, 2.1f, () => Settle(p, at, yaw, sit), .5f); return p; } Object.Destroy(x.ped.gameObject); x.ped = null; } if (!x.Alive) Ped.SpawnPerson(x, at, yaw); Settle(x.ped, at, yaw, sit); return x.ped;
    }
    // everybody takes their place while nobody looks (or as you come round the corner)
    void Arrive()
    {
        float y = Yaw(-outward); foreach (var p in Ped.all.ToArray()) if (p && p.Free && Flat(p.transform.position - At(0, 3)).magnitude < 4.5f) p.Panic(At(0, 2)); var come = Npcs.people.FindAll(x => x != q && x.friend && !x.dead && !x.enemy && !x.story && x.relation >= 25 && !(x.Alive && x.ped.Down)); come.Sort((a, b) => (b.relation + (b.best ? 50 : 0)).CompareTo(a.relation + (a.best ? 50 : 0))); var seats = new[] { At(-1.5f, 3.6f), At(1.5f, 3.6f), At(-2.25f, 3.6f), At(2.25f, 3.6f), At(-1.5f, 4.75f), At(1.5f, 4.75f) }; int n = 0;
        foreach (var x in come) { if (n >= 5) break; var p = Bring(x, seats[n], y, true); if (p) { guests.Add(p); n++; } } guestsCame = n; while (n < 3) { var s = Npcs.Roll(Random.value < .5f); var p = Ped.SpawnPerson(s, seats[n++], y); p.mind.Set(Job.Scene); BodyPose.On(p.body).Set(BodyPose.P.Sit); guests.Add(p); }
        var o = Npcs.Roll(Random.value < .5f); o.look.shirt = new Color(.08f, .08f, .1f); o.look.pants = new Color(.07f, .07f, .08f); officiant = Ped.SpawnPerson(o, At(0, 1.15f), Yaw(outward)); officiant.mind.Set(Job.Scene); Bring(q, At(.55f, 2.2f), Yaw(-new Vector3(outward.z, 0, -outward.x)), false);
    }
    public void Tick(float dt)
    {
        t += dt; if (q.dead || !q.engaged) { Close(); return; } if (scene) return; if (G.wanted >= 2 || Aliens.Active) { if (step == 1) { Friends.Line(q.ped, "date.danger", true); Postpone(); } return; } float d = Flat(At(0, 4) - G.PlayerPos).magnitude;
        if (step == 0) { if (t > 600) { if (q.contact != null) Contacts.Receive(q.contact, Lines.Get("text.wed.late", q)); Npcs.Like(q, -12, -18); Life.Upset(q, 4, false); Close(); return; } if (d < 85 && !G.busy && (d > 34 || !G.NpcSees(At(0, 3)))) { step = 1; Arrive(); } else if (d < 14) { step = 1; Arrive(); } return; }
        if (!q.Alive || q.ped.Down || !officiant) { Postpone(); return; } if (d > 150) { Guests(false); step = 0; return; }
        if (d < 6.5f && !G.player.InCar && !G.player.IsDown && !G.menu && !Talk.Active && !G.hud.Talking && !Love.Busy && !called) { called = true; G.hud.Talk(q.name, Lines.Get("steady.wed.here", q), new List<(string, Action)> { ("I'm ready. Let's do this.", () => Begin()), ("Give me a minute.", () => Friends.Later(12, () => called = false)) }, () => Friends.Later(8, () => called = false)); }
    }
    public void Begin() { if (scene || now != this || !q.Alive || Love.Busy) return; scene = true; called = true; Npcs.Run(Run()); }
    void Postpone() { Npcs.Like(q, -2, -3); if (q.contact != null) { var x = q; Friends.Later(20, () => { if (x.engaged && !x.dead) Contacts.Receive(x.contact, Lines.Get("text.engaged", x)); }); } G.hud.Toast("THE WEDDING IS OFF FOR NOW", Love.PINK); Close(); }
    void Guests(bool happy) { foreach (var p in guests) if (p && !p.Dead) { Love.Rest(p.body); if (p.mind != null && p.mind.job == Job.Scene) { var x = p; p.mind.Set(Job.Stand); Friends.Later(happy ? Random.Range(9f, 16f) : .2f, () => { if (x && !x.Dead && x.mind != null && x.mind.job == Job.Stand && !(x.who != null && Friends.crew.Contains(x.who))) x.mind.Set(Job.Leave); }); } } guests.Clear(); if (officiant && !officiant.Dead) { var o = officiant; Friends.Later(happy ? 20 : .2f, () => { if (o && o.mind != null) o.mind.Set(Job.Leave); }); } officiant = null; }
    public void Close() { if (now == this) now = null; Friends.Drop("wedding"); Guests(false); if (q.Alive && q.ped.mind != null && q.ped.mind.job == Job.Scene && !Love.Busy) q.ped.mind.Set(Job.Leave); Contacts.Changed(); }

    // ------------------------------------------------------------------ the ceremony
    static string Officiant => "The officiant"; int picked;
    IEnumerator Pick(Love.Flag ok, string who, string line, Ped p, Action<float> each, params string[] labels) { picked = -1; var l = new List<(string, Action)>(); for (int i = 0; i < labels.Length; i++) { int k = i; l.Add((labels[i], () => picked = k)); } G.hud.Talk(who, line, l, () => { if (picked < 0) picked = 0; }); while (ok.on && picked < 0) { Love.Pulse(); if (!Love.Fine(p)) { ok.on = false; break; } G.player.Hold(.4f); p.body.Locomote(0); each(1); yield return null; } if (!ok.on && G.hud.Talking) G.hud.EndTalk(); }
    IEnumerator Run()
    {
        var pl = G.player; var p = q.ped; step = 2; Friends.Drop("wedding"); Love.Begin(p); var ok = new Love.Flag { on = true }; G.hud.NpcFade(1, .5f); pl.Hold(1.5f); yield return new WaitForSeconds(.6f); if (!Love.Fine(p)) { Undo(p); yield break; }
        var right = new Vector3(outward.z, 0, -outward.x); pl.Teleport(At(-.5f, 2.3f), Yaw(right)); p.transform.SetPositionAndRotation(At(.5f, 2.3f), Quaternion.Euler(0, Yaw(-right), 0)); if (officiant) officiant.transform.SetPositionAndRotation(At(0, 1.15f), Quaternion.Euler(0, Yaw(outward), 0)); Friends.crew.Remove(q); foreach (var c in Friends.crew.ToArray()) if (c.Alive && c != q && c.ped.mind != null && c.ped.st == Ped.State.Lead) c.ped.mind.waitHere = true; foreach (var g in guests) if (g && !g.Dead && g.mind != null && g.mind.job == Job.Go) { var d = g.mind.done; g.mind.done = null; d?.Invoke(); }
        var mid = At(0, 2.2f) + Vector3.up * 1.3f; var eyes = At(0, 1.15f) + Vector3.up * 1.5f; void Wide(float u) => Love.Cam(At(Mathf.Lerp(1.6f, .9f, u), 7.2f) + Vector3.up * 1.9f, At(0, 1.6f) + Vector3.up * 1.35f, 50); void Priest(float u) => Love.Cam(At(.15f, 3.9f) + Vector3.up * 1.62f, eyes, 40); void Them(float u) => Love.Cam(pl.transform.position - right * .75f + outward * .85f + Vector3.up * 1.55f, p.transform.position + Vector3.up * 1.48f, 42); void You(float u) => Love.Cam(p.transform.position + right * .75f + outward * .85f + Vector3.up * 1.55f, pl.transform.position + Vector3.up * 1.48f, 42); void Both(float u) => Love.Cam(At(0, 4.3f) + Vector3.up * 1.5f, mid, 42);
        G.hud.NpcFade(0, .8f); yield return Love.Beat(p, 1.6f, ok, Wide); if (officiant) BodyPose.On(officiant.body).Set(BodyPose.P.Chat, 5); yield return Love.Say(p, Officiant, Lines.Get("wed.open"), ok, Priest); yield return Love.Say(p, Officiant, Lines.Get("wed.you"), ok, Both);
        yield return Pick(ok, "You", "...", p, You, "From the heart.", "The plain truth.", "Make them laugh."); char tag = picked == 0 ? 'r' : picked == 1 ? 'h' : 'f'; vow = tag.ToString(); yield return Love.Say(p, "You", Lines.Get("me.vow." + tag), ok, You); bool well = Date.Taste(q).IndexOf(char.ToUpperInvariant(tag)) < 2; if (ok.on) { Npcs.Like(q, well ? 3 : 1, well ? 4 : 1); BodyPose.On(p.body).Set(BodyPose.P.Gasp, 1.6f); } yield return Love.Say(p, q.First, Lines.Get("steady.vow." + Npcs.Key(q), q), ok, Them);
        if (officiant) BodyPose.On(officiant.body).Set(BodyPose.P.Chat, 4); yield return Love.Say(p, Officiant, Lines.Get("wed.ask"), ok, Priest); yield return Pick(ok, Officiant, "Do you?", p, Both, "I do.", "... I can't."); if (ok.on && picked == 1) { yield return Love.Say(p, q.First, Lines.Get("wed.cold", q), ok, Them); Npcs.Like(q, -14, -25); Life.Upset(q, 4, false); Undo(p); yield break; }
        yield return Love.Say(p, "You", Lines.Get("me.ido"), ok, You); yield return Love.Say(p, q.First, Lines.Get("steady.ido", q), ok, Them); yield return Love.Say(p, Officiant, Lines.Get("wed.done"), ok, Priest);
        if (!ok.on) { Undo(p); yield break; }
        // the kiss, and paper in the air
        yield return Love.Come(p, .46f, 0, ok); if (ok.on) { int half = !q.female && pl.body.female ? 0 : 1; BodyPose.On(p.body).Set(BodyPose.P.Kiss, 0, pl.body, half); BodyPose.On(pl.body).Set(BodyPose.P.Kiss, 0, p.body, 1 - half); Confetti.Throw(At(0, 2.4f) + Vector3.up * 3.2f); foreach (var g in guests) if (g && !g.Dead) BodyPose.On(g.body).Set(Random.value < .6f ? BodyPose.P.Clap : BodyPose.P.Cheer); Sfx.Play(Sfx.Jackpot, .35f, 1.25f); int k = 0; float next = .4f; foreach (var g in guests) if (g && k < 3) { var x = g; Friends.Later(next, () => { if (x && !x.Dead) Npcs.Bark(x, Lines.Get("wed.guest"), new Color(1, .9f, .7f)); }); next += 1.5f; k++; } Love.Cheer(At(0, 4), 22, 2); yield return Love.Beat(p, 4.2f, ok, u => Love.Cam(At(Mathf.Lerp(1.9f, -1.2f, u), 4.6f) + Vector3.up * 1.6f, mid + Vector3.up * .1f, 44)); }
        Love.Rest(p.body); Love.Rest(pl.body); if (ok.on) yield return Love.Beat(p, .6f, ok, Wide);
        // married
        q.engaged = false; q.married = q.partner = q.dating = true; q.ex = false; q.wed = q.paid = q.nice = Life.clock; q.paid += 6; q.years = 0; q.kisses++; Npcs.Befriend(q); Npcs.Like(q, 15, 20); int gifts = 0; foreach (var g in guests) if (g && g.who != null && g.who.friend) gifts += 50 * Random.Range(2, 9); G.money += gifts; G.hud.Big("JUST MARRIED", Love.PINK, 4); if (gifts > 0) { Friends.Later(4, () => { G.hud.Toast($"WEDDING PRESENTS  +${gifts:N0}", new Color(.5f, 1, .6f)); Sfx.Play(Sfx.Cash, .7f); }); } Bus.Emit("wedding", Npcs.Card(q)); Life.Wrote(q, "post.wed"); var y = q; Friends.Later(Random.Range(60f, 120f), () => { if (y.married && !y.dead) Contacts.Receive(y.contact, Lines.Get("text.married", y)); });
        if (now == this) now = null; Guests(true); Love.End(p); if (Love.Fine(p)) { Friends.Join(q); p.mind.arriving = q.coming = false; G.hud.Say(q.First, Lines.Get("steady.married", q)); } foreach (var c in Friends.crew) if (c.Alive && c.ped.mind != null) c.ped.mind.waitHere = false; Friends.Jealous(q, p, .8f); Contacts.Changed();
    }
    void Undo(Ped p) { G.hud.NpcFade(0, .5f); if (G.hud.Talking) G.hud.EndTalk(); Love.End(p); Close(); if (p && p.mind != null && !p.Dead && !p.Down) p.mind.Set(Job.Leave); foreach (var c in Friends.crew) if (c.Alive && c.ped.mind != null) c.ped.mind.waitHere = false; }
}

// Bits of coloured paper that float down.
public class Confetti : MonoBehaviour
{
    const int N = 34; static readonly Color[] COLS = { new Color(1, .35f, .5f), new Color(1, .85f, .3f), new Color(.4f, .8f, 1), new Color(.6f, 1, .55f), new Color(1, .95f, .9f) }; static Material[] mats; Vector3[] pos = new Vector3[N], vel = new Vector3[N], spin = new Vector3[N]; float[] turn = new float[N]; Vector3[] v = new Vector3[N * 4]; Mesh mesh; float age, ground;
    public static void Throw(Vector3 at)
    {
        if (mats == null) { mats = new Material[COLS.Length]; for (int i = 0; i < mats.Length; i++) mats[i] = Mats.Double(COLS[i]); } for (int c = 0; c < COLS.Length; c++) { var go = new GameObject("confetti"); var f = go.AddComponent<Confetti>(); f.ground = at.y - 3.2f; var tri = new int[N * 6]; for (int i = 0; i < N; i++) { f.pos[i] = at + new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(-.3f, 1.4f), Random.Range(-1.6f, 1.6f)); f.vel[i] = Random.insideUnitSphere * 1.2f; f.spin[i] = Random.onUnitSphere; f.turn[i] = Random.Range(120f, 480f); int k = i * 4; tri[i * 6] = k; tri[i * 6 + 1] = k + 1; tri[i * 6 + 2] = k + 2; tri[i * 6 + 3] = k; tri[i * 6 + 4] = k + 2; tri[i * 6 + 5] = k + 3; } f.mesh = new Mesh { name = "confetti" }; f.Place(); f.mesh.triangles = tri; f.mesh.RecalculateNormals(); f.mesh.bounds = new Bounds(at, Vector3.one * 14); go.AddComponent<MeshFilter>().sharedMesh = f.mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mats[c]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
    }
    void Place() { for (int i = 0; i < N; i++) { var q = Quaternion.AngleAxis(age * turn[i], spin[i]); Vector3 a = q * new Vector3(.028f, 0, 0), b = q * new Vector3(0, 0, .018f); int k = i * 4; v[k] = pos[i] - a - b; v[k + 1] = pos[i] - a + b; v[k + 2] = pos[i] + a + b; v[k + 3] = pos[i] + a - b; } mesh.vertices = v; }
    void Update() { float dt = Time.deltaTime; age += dt; if (age > 14) { Destroy(gameObject); return; } for (int i = 0; i < N; i++) { if (pos[i].y <= ground + .02f) continue; vel[i] = Vector3.Lerp(vel[i], new Vector3(Mathf.Sin(age * 2 + i) * .4f, -.95f, Mathf.Cos(age * 1.7f + i * 2) * .4f), dt * 2.4f); pos[i] += vel[i] * dt; if (pos[i].y < ground + .02f) { pos[i].y = ground + .02f; turn[i] = 0; } } Place(); }
    void OnDestroy() { if (mesh) Destroy(mesh); }
}
